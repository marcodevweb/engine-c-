import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const modeArg = process.argv.includes('--after') ? 'after' : 'before'
const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const captureSeqPs1 = path.join(repoRoot, 'Scripts', 'capture_sequence.ps1')
const measurePs1 = path.join(repoRoot, 'Scripts', 'measure_flicker.ps1')
const baseOut = path.join(repoRoot, 'Screenshots', 'FogTemporalStability')
const runDir = path.join(baseOut, modeArg === 'after' ? 'DiagnosticAfter' : 'DiagnosticBefore')
const outJson = path.join(baseOut, modeArg === 'after' ? 'diagnostic_after.json' : 'diagnostic_before.json')

fs.mkdirSync(runDir, { recursive: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

async function connectCdp(retries = 120) {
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
        const id = 'diag-' + Math.random().toString(36).slice(2)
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
        setTimeout(() => reject(new Error('Timeout ' + type)), 20000)
      })
    },
    { type, payload }
  )
}

async function getState(page) {
  const res = await callBridge(page, 'scene.getState')
  return res.scene ?? res
}

function captureBurst(pid, subFolder) {
  const dir = path.join(runDir, subFolder)
  fs.mkdirSync(dir, { recursive: true })
  execFileSync(
    'powershell',
    [
      '-ExecutionPolicy',
      'Bypass',
      '-File',
      captureSeqPs1,
      '-OutDir',
      dir,
      '-Prefix',
      'f',
      '-ProcessId',
      String(pid),
      '-FrameCount',
      '10',
      '-IntervalMs',
      '75',
    ],
    { stdio: 'inherit' }
  )
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(2000)

    // Câmera fixa, sem gizmos, apenas 1 volume de névoa (val-fog-ground)
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'select', showFogBounds: false })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 8.5, z: 25 }, yaw: -90, pitch: -9 })

    let st = await getState(page)
    for (const ent of st.entities.filter((e) => e.kind === 'fogVolume')) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: ent.id,
        visible: ent.id === 'val-fog-ground',
      })
    }

    const baseEnv = JSON.parse(JSON.stringify(st.environment))
    const baseFog = JSON.parse(JSON.stringify(st.entities.find((e) => e.id === 'val-fog-ground').fogVolume))

    async function applyBaseline(overrides = {}) {
      const env = JSON.parse(JSON.stringify(baseEnv))
      env.postProcessing.exposureMode = overrides.exposureMode ?? 'manual'
      env.postProcessing.manualEv100 = 14.2
      env.sun.elevationDegrees = 22
      env.sun.azimuthDegrees = 148
      env.volumetricClouds.temporalReprojection = overrides.cloudTemporal ?? true
      env.volumetricLighting.temporalReprojection = overrides.volTemporal ?? true
      env.volumetricLighting.jitterEnabled = overrides.jitter ?? true
      env.volumetricLighting.objectShadowsEnabled = overrides.objShadows ?? true
      env.volumetricLighting.cloudShadowsEnabled = overrides.cloudShadows ?? true

      await callBridge(page, 'environment.update', env)

      const fog = {
        ...baseFog,
        density: 0.055,
        intensity: 1.4,
        noiseEnabled: overrides.noiseEnabled ?? true,
        noiseStrength: overrides.noiseEnabled === false ? 0.0 : 0.78,
        detailStrength: overrides.detailStrength ?? 0.45,
        turbulence: overrides.turbulence ?? 0.65,
        animationEnabled: overrides.animEnabled ?? true,
        animationPaused: overrides.animPaused ?? false,
        windSpeedMps: overrides.windSpeed ?? 5.5,
        showBounds: false,
      }
      await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-ground', visible: true, fogVolume: fog })
      await sleep(750)
    }

    const tests = [
      ['01_estatica', { animEnabled: false, animPaused: true, windSpeed: 0 }],
      ['02_anim_sem_temporal', { volTemporal: false }],
      ['03_anim_sem_jitter', { jitter: false }],
      ['04_anim_sem_sombras_vol', { objShadows: false }],
      ['05_anim_sem_cloud_shadows', { cloudShadows: false }],
      ['06_anim_sem_detalhes', { detailStrength: 0.0 }],
      ['07_anim_sem_turbulencia', { turbulence: 0.0 }],
      ['08_anim_sem_temporal_nuvens', { cloudTemporal: false }],
      ['09_anim_exposicao_manual_baseline', {}],
      ['10_densidade_constante_sem_ruido', { noiseEnabled: false, detailStrength: 0.0, turbulence: 0.0 }],
    ]

    for (const [name, cfg] of tests) {
      await applyBaseline(cfg)
      captureBurst(proc.pid, name)
    }

    execFileSync(
      'powershell',
      ['-ExecutionPolicy', 'Bypass', '-File', measurePs1, '-InputDir', runDir, '-OutJson', outJson],
      { stdio: 'inherit' }
    )
  } finally {
    if (browser) await browser.close().catch(() => {})
    try {
      proc.kill()
    } catch {}
  }
}

run().catch((err) => {
  console.error(err)
  process.exit(1)
})
