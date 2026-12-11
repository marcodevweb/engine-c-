import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'VolumetricLighting')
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
        const id = 'val4-' + Math.random().toString(36).slice(2)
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
  await sleep(1800)

  // 11. Inspector de Iluminacao Volumetrica
  await page.locator('aside').first().locator('text=Iluminação Volumétrica').click()
  await sleep(600)
  captureWindow(proc.pid, '11_inspetor_volumetrico.png')

  // Pose olhando em direcao as nuvens e portico com frestas (azimute ~148, elevacao 22)
  const r0 = await callBridge(page, 'scene.getState')
  const st0 = r0.scene ?? r0
  await callBridge(page, 'environment.update', {
    sun: { ...st0.environment.sun, elevationDegrees: 22, azimuthDegrees: 148 },
    volumetricLighting: { ...st0.environment.volumetricLighting, fogDensity: 0.0028, scatteringIntensity: 1.05 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 4, y: 6.5, z: 22 }, yaw: -62, pitch: 10 })
  await sleep(900)

  // 02. Ceu com God Rays ativados + 03. Raios atravessando nuvens
  captureWindow(proc.pid, '02_god_rays_ativados.png')
  captureWindow(proc.pid, '03_raios_atravessando_nuvens.png')

  // 01. Ceu com God Rays desativados
  const r1 = await callBridge(page, 'scene.getState')
  const st1 = r1.scene ?? r1
  await callBridge(page, 'environment.update', {
    volumetricLighting: { ...st1.environment.volumetricLighting, godRaysEnabled: false },
  })
  await sleep(800)
  captureWindow(proc.pid, '01_god_rays_desativados.png')

  // Reativar God Rays
  await callBridge(page, 'environment.update', {
    volumetricLighting: { ...st1.environment.volumetricLighting, godRaysEnabled: true },
  })

  // 04. Raios bloqueados por objetos e atravessando aberturas do portico
  await callBridge(page, 'environment.update', {
    sun: { ...st1.environment.sun, elevationDegrees: 22, azimuthDegrees: 168 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 16, y: 5.5, z: 12 }, yaw: -86, pitch: 8 })
  await sleep(1000)
  captureWindow(proc.pid, '04_raios_bloqueados_objetos.png')

  // 05. Sol parcialmente encoberto com feixes solares
  await callBridge(page, 'environment.update', {
    sun: { ...st1.environment.sun, elevationDegrees: 17, azimuthDegrees: 180 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 10, z: 42 }, yaw: -90, pitch: 14 })
  await sleep(1000)
  captureWindow(proc.pid, '05_sol_parcialmente_encoberto.png')

  // 06. Iluminacao volumetrica proxima ao terreno (Height Fog)
  await callBridge(page, 'camera.setPose', { position: { x: -8, y: 2.8, z: 26 }, yaw: -75, pitch: 2 })
  await sleep(900)
  captureWindow(proc.pid, '06_iluminacao_proxima_terreno.png')

  // 07. Diferentes angulos & 08. Elevacao solar baixa (Golden Hour)
  await callBridge(page, 'environment.applyVolumetricPreset', { volumetricPreset: 'goldenHour' })
  await callBridge(page, 'environment.update', {
    sun: { ...st1.environment.sun, elevationDegrees: 9, azimuthDegrees: 158, temperatureKelvin: 3600 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: -24, y: 14, z: 38 }, yaw: -56, pitch: 5 })
  await sleep(1000)
  captureWindow(proc.pid, '07_angulo_lateral_e_elevacao_baixa.png')

  // Restaurar CloudBreak para Debug Views & Presets
  await callBridge(page, 'environment.applyVolumetricPreset', { volumetricPreset: 'cloudBreak' })
  await callBridge(page, 'environment.update', {
    sun: { ...st1.environment.sun, elevationDegrees: 22, azimuthDegrees: 148, temperatureKelvin: 5750 },
  })
  await callBridge(page, 'camera.setPose', { position: { x: 8, y: 6.5, z: 22 }, yaw: -66, pitch: 10 })
  await sleep(800)

  // 09. Debug View de Densidade Froxels
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'froxelDensity')
  await sleep(700)
  captureWindow(proc.pid, '09_debug_densidade_froxels.png')

  // 10. Debug View de Sombras Volumetricas Combinadas
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'volumetricShadows')
  await sleep(700)
  captureWindow(proc.pid, '10_debug_sombras_volumetricas.png')

  // Voltar a Iluminado (Padrao)
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'lit')
  await sleep(600)

  // 12. Preset GTX 1650 Otimizado vs 13. Preset Ultra
  await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'gtx1650Optimized' })
  await sleep(900)
  captureWindow(proc.pid, '12_preset_gtx1650_otimizado.png')

  await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'ultra' })
  await sleep(1000)
  captureWindow(proc.pid, '13_preset_ultra.png')

  // Restaurar GTX 1650 Otimizado e capturar 10 frames de movimento de camera + nuvens
  await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'gtx1650Optimized' })
  for (let i = 0; i < 10; i++) {
    await callBridge(page, 'camera.setPose', { position: { x: 2 + i * 2.5, y: 6.5, z: 22 }, yaw: -62 - i * 1.8, pitch: 10 + Math.sin(i * 0.5) * 3 })
    await sleep(220)
    captureWindow(proc.pid, `motion_${String(i).padStart(2, '0')}.png`, motionDir)
  }

  console.log('Phase 4 visual validation completed!')
  await browser.close().catch(() => {})
  proc.kill()
}

run().catch((err) => {
  console.error('Phase 4 validation failed:', err)
  process.exit(1)
})
