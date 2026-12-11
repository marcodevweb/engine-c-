import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'GodRaysRefinement')

fs.mkdirSync(outDir, { recursive: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, filename) {
  const out = path.join(outDir, filename)
  execFileSync('powershell', ['-ExecutionPolicy', 'Bypass', '-File', capturePs1, '-OutputPath', out, '-ProcessId', String(pid)], {
    stdio: 'inherit',
  })
}

async function connectCdp(retries = 45) {
  for (let i = 0; i < retries; i++) {
    try {
      const browser = await chromium.connectOverCDP('http://127.0.0.1:9222')
      const contexts = browser.contexts()
      if (contexts.length > 0 && contexts[0].pages().length > 0) {
        const page = contexts[0].pages()[0]
        await page.waitForSelector('text=Hierarquia', { timeout: 15000 })
        return { browser, page }
      }
      await browser.close()
    } catch {
      await sleep(400)
    }
  }
  throw new Error('Failed to connect to WebView2 CDP on port 9222')
}

async function callBridge(page, type, payload = {}) {
  return page.evaluate(
    async ({ type, payload }) => {
      return await new Promise((resolve, reject) => {
        const id = 'ref4-' + Math.random().toString(36).slice(2)
        const onMsg = (e) => {
          const d = e.data
          if (d && d.id === id) {
            window.chrome.webview.removeEventListener('message', onMsg)
            if (d.ok) resolve(d.data)
            else reject(new Error(d.error || 'Bridge error'))
          }
        }
        window.chrome.webview.addEventListener('message', onMsg)
        window.chrome.webview.postMessage(JSON.stringify({ id, type, payload }))
        setTimeout(() => reject(new Error('Timeout ' + type)), 15000)
      })
    },
    { type, payload },
  )
}

async function getState(page) {
  const res = await callBridge(page, 'scene.getState')
  return res.scene ?? res
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  const { browser, page } = await connectCdp()
  await sleep(1800)

  await page.locator('aside').first().locator('text=Iluminação Volumétrica').click()
  await sleep(500)

  // Fixed exposure & camera looking toward cumulus cloud opening + portico
  let st = await getState(page)
  await callBridge(page, 'environment.applyVolumetricPreset', { volumetricPreset: 'realisticCloudGodRays' })
  st = await getState(page)
  await callBridge(page, 'environment.update', {
    sun: { ...st.environment.sun, elevationDegrees: 19, azimuthDegrees: 162, temperatureKelvin: 5750 },
    postProcessing: { ...st.environment.postProcessing, exposureMode: 'manual', manualEv100: 14.2, bloomEnabled: true, bloomIntensity: 0.12, bloomThreshold: 2.6 },
    volumetricClouds: { ...st.environment.volumetricClouds, coverage: 0.62, shadowDistanceMeters: 5000, shadowIntensity: 0.80 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 4, y: 6.5, z: 22 }, yaw: -72, pitch: 11 })
  await sleep(1100)

  // 02. Iluminacao volumetrica ativada (Realistic Cloud God Rays)
  captureWindow(proc.pid, '02_volumetrico_ativado_realistic_god_rays.png')

  // 01. Iluminacao volumetrica desativada
  st = await getState(page)
  await callBridge(page, 'environment.update', {
    volumetricLighting: { ...st.environment.volumetricLighting, enabled: false },
  })
  await sleep(800)
  captureWindow(proc.pid, '01_volumetrico_desativado.png')

  // 03. Cloud Shadow Sampling desativado (re-enable volumetric, turn off cloud shadows)
  await callBridge(page, 'environment.update', {
    volumetricLighting: { ...st.environment.volumetricLighting, enabled: true, cloudShadowsEnabled: false },
  })
  await sleep(800)
  captureWindow(proc.pid, '03_cloud_shadow_sampling_desativado.png')

  // 04. Cloud Shadow Sampling ativado
  await callBridge(page, 'environment.update', {
    volumetricLighting: { ...st.environment.volumetricLighting, enabled: true, cloudShadowsEnabled: true },
  })
  await sleep(900)
  captureWindow(proc.pid, '04_cloud_shadow_sampling_ativado.png')

  // 05. Bloom desativado
  st = await getState(page)
  await callBridge(page, 'environment.update', {
    postProcessing: { ...st.environment.postProcessing, bloomEnabled: false },
  })
  await sleep(700)
  captureWindow(proc.pid, '05_bloom_desativado.png')

  // 06. Bloom ativado
  await callBridge(page, 'environment.update', {
    postProcessing: { ...st.environment.postProcessing, bloomEnabled: true, bloomIntensity: 0.14 },
  })
  await sleep(700)
  captureWindow(proc.pid, '06_bloom_ativado.png')

  // 07. Near-Field isolado & 08. Far-Field isolado & 09. God Rays Only
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'nearFieldScattering')
  await sleep(700)
  captureWindow(proc.pid, '07_near_field_isolado.png')

  await page.selectOption('select[aria-label="Modo de Visualização"]', 'farFieldScattering')
  await sleep(700)
  captureWindow(proc.pid, '08_far_field_isolado.png')

  await page.selectOption('select[aria-label="Modo de Visualização"]', 'godRaysOnly')
  await sleep(700)
  captureWindow(proc.pid, '09_god_rays_only.png')

  // 12. Cloud Shadow Map, 13. Atmospheric Halo Only, 14. Bloom Only, 15. Volumetric Shadows
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'cloudShadowMap')
  await sleep(700)
  captureWindow(proc.pid, '12_debug_cloud_shadow_map.png')

  await page.selectOption('select[aria-label="Modo de Visualização"]', 'atmosphericHaloOnly')
  await sleep(700)
  captureWindow(proc.pid, '13_debug_atmospheric_halo_only.png')

  await page.selectOption('select[aria-label="Modo de Visualização"]', 'bloomOnly')
  await sleep(700)
  captureWindow(proc.pid, '14_debug_bloom_only.png')

  await page.selectOption('select[aria-label="Modo de Visualização"]', 'volumetricShadows')
  await sleep(700)
  captureWindow(proc.pid, '15_debug_volumetric_shadows.png')

  // Back to Lit for Portico Shafts & Natural Sunset
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'lit')

  // 10. Colunas/Portico bloqueando luz solar com feixes passando pelas frestas
  st = await getState(page)
  await callBridge(page, 'environment.update', {
    sun: { ...st.environment.sun, elevationDegrees: 22, azimuthDegrees: 168, temperatureKelvin: 5750 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 16, y: 5.5, z: 12 }, yaw: -86, pitch: 8 })
  await sleep(900)
  captureWindow(proc.pid, '10_colunas_portico_feixes.png')

  // 11. Por do sol natural (sem laranja artificial excessivo)
  await callBridge(page, 'environment.applyVolumetricPreset', { volumetricPreset: 'goldenHour' })
  st = await getState(page)
  await callBridge(page, 'environment.update', {
    sun: { ...st.environment.sun, elevationDegrees: 8.5, azimuthDegrees: 156, temperatureKelvin: 5400 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: -24, y: 14, z: 38 }, yaw: -56, pitch: 5 })
  await sleep(1000)
  captureWindow(proc.pid, '11_por_do_sol_natural.png')

  await browser.close()
  proc.kill()
  console.log('God Rays refinement visual validation completed!')
}

run().catch((err) => {
  console.error(err)
  process.exit(1)
})
