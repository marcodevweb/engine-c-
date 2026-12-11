import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'VolumetricClouds')
const motionDir = path.join(outDir, 'TemporalMotionFrames')

fs.mkdirSync(outDir, { recursive: true })
fs.mkdirSync(motionDir, { recursive: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, filename, dir = outDir) {
  const out = path.join(dir, filename)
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
        const id = 'val3-' + Math.random().toString(36).slice(2)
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

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  const { browser, page } = await connectCdp()
  await sleep(1600)

  // 12. Inspector do Sol (ja selecionado na cena inicial ou selecionavel)
  await page.locator('aside').first().locator('text=Sol').click()
  await sleep(500)
  captureWindow(proc.pid, '12_inspetor_sol.png')

  // 11. Inspector das Nuvens Volumetricas + 01. Ceu azul com Cumulus
  await page.locator('aside').first().locator('text=Nuvens Volumétricas').click()
  await sleep(500)
  captureWindow(proc.pid, '11_inspetor_nuvens.png')

  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 45 }, yaw: -90, pitch: 12 })
  await sleep(900)
  captureWindow(proc.pid, '01_ceu_azul_cumulus.png')

  // 02. Nuvens densas proximas ao horizonte (MostlyCloudy)
  await callBridge(page, 'environment.applyWeatherPreset', { weatherPreset: 'mostlyCloudy' })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 15, z: 60 }, yaw: -50, pitch: 5 })
  await sleep(1000)
  captureWindow(proc.pid, '02_nuvens_densas_horizonte.png')

  // 03. Nuvens olhando diretamente para cima
  await callBridge(page, 'environment.applyWeatherPreset', { weatherPreset: 'partlyCloudy' })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 15, z: 60 }, yaw: -90, pitch: 76 })
  await sleep(1000)
  captureWindow(proc.pid, '03_nuvens_olhando_cima.png')

  // 04. Nuvens iluminadas lateralmente (sol a 24 deg, azimute perpendicular)
  const resState = await callBridge(page, 'scene.getState')
  const envState = (resState.scene ?? resState).environment
  await callBridge(page, 'environment.update', {
    sun: { ...envState.sun, elevationDegrees: 24, azimuthDegrees: 95 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 15, z: 50 }, yaw: -90, pitch: 15 })
  await sleep(1000)
  captureWindow(proc.pid, '04_nuvens_iluminadas_lateralmente.png')

  // 05. Sol em ceu limpo (ClearSky, elevacao 15 deg, azimute 180 -> olhando para -Z)
  await callBridge(page, 'environment.applyWeatherPreset', { weatherPreset: 'clearSky' })
  const r2 = await callBridge(page, 'scene.getState')
  const st2 = r2.scene ?? r2
  await callBridge(page, 'environment.update', {
    sun: { ...st2.environment.sun, elevationDegrees: 15, azimuthDegrees: 180 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 55 }, yaw: -90, pitch: 14 })
  await sleep(900)
  captureWindow(proc.pid, '05_sol_ceu_limpo.png')

  // 06. Sol parcialmente encoberto & 08. Silver Lining
  await callBridge(page, 'environment.applyWeatherPreset', { weatherPreset: 'partlyCloudy' })
  const r3 = await callBridge(page, 'scene.getState')
  const st3 = r3.scene ?? r3
  await callBridge(page, 'environment.update', {
    sun: { ...st3.environment.sun, elevationDegrees: 18, azimuthDegrees: 180 },
    volumetricClouds: { ...st3.environment.volumetricClouds, coverage: 0.56, silverLining: 0.95 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 55 }, yaw: -90, pitch: 17 })
  await sleep(1000)
  captureWindow(proc.pid, '06_sol_parcialmente_encoberto.png')
  captureWindow(proc.pid, '08_silver_lining.png')

  // 07. Sol atras de uma nuvem densa (Overcast / alta cobertura)
  const r4 = await callBridge(page, 'scene.getState')
  const st4 = r4.scene ?? r4
  await callBridge(page, 'environment.update', {
    volumetricClouds: { ...st4.environment.volumetricClouds, enabled: true, coverage: 0.86, density: 0.075 },
  })
  await sleep(1000)
  captureWindow(proc.pid, '07_sol_atras_nuvem_densa.png')

  // 09. Sombras das nuvens sobre o terreno (vista elevada sobre o terreno quadriculado)
  await callBridge(page, 'environment.applyWeatherPreset', { weatherPreset: 'partlyCloudy' })
  const r5 = await callBridge(page, 'scene.getState')
  const st5 = r5.scene ?? r5
  await callBridge(page, 'environment.update', {
    sun: { ...st5.environment.sun, elevationDegrees: 42, azimuthDegrees: 142 },
    volumetricClouds: { ...st5.environment.volumetricClouds, enabled: true, coverage: 0.62, cloudShadowsEnabled: true, shadowIntensity: 0.88 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 260, z: 420 }, yaw: -90, pitch: -28 })
  await sleep(1100)
  captureWindow(proc.pid, '09_sombras_nuvens_terreno.png')

  // 10. Comparacao de presets
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 15, z: 45 }, yaw: -90, pitch: 14 })
  for (const [q, file] of [
    ['low', '10a_preset_baixo.png'],
    ['medium', '10b_preset_medio.png'],
    ['gtx1650Optimized', '10c_preset_gtx1650.png'],
    ['ultra', '10d_preset_ultra.png'],
  ]) {
    await callBridge(page, 'environment.applyCloudQualityPreset', { qualityPreset: q })
    await sleep(900)
    captureWindow(proc.pid, file)
  }

  // Voltar ao GTX 1650 Optimized e capturar sequencia de movimento da camera (estabilidade temporal)
  await callBridge(page, 'environment.applyCloudQualityPreset', { qualityPreset: 'gtx1650Optimized' })
  for (let i = 0; i < 10; i++) {
    const yaw = -105 + i * 3.5
    const pitch = 10 + Math.sin(i * 0.5) * 4
    await callBridge(page, 'camera.setPose', { position: { x: i * 4, y: 14, z: 45 }, yaw, pitch })
    await sleep(180)
    captureWindow(proc.pid, `motion_${String(i).padStart(2, '0')}.png`, motionDir)
  }

  console.log('Phase 3 visual validation completed!')
  await browser.close().catch(() => {})
  proc.kill()
}

run().catch((err) => {
  console.error('Phase 3 validation failed:', err)
  process.exit(1)
})
