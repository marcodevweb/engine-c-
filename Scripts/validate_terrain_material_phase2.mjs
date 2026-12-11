import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const rootOut = path.join(repoRoot, 'Screenshots', 'TerrainMaterialPhase2')

const folders = [
  'Before',
  'After',
  'Distances',
  'Angles',
  'LightingCornell',
  'DebugViews',
  'Performance',
]
for (const f of folders) {
  fs.mkdirSync(path.join(rootOut, f), { recursive: true })
}

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, folder, filename) {
  const out = path.join(rootOut, folder, filename)
  execFileSync(
    'powershell',
    ['-ExecutionPolicy', 'Bypass', '-File', capturePs1, '-OutputPath', out, '-ProcessId', String(pid)],
    { stdio: 'pipe' }
  )
}

async function connectCdp(retries = 420) {
  for (let i = 0; i < retries; i++) {
    try {
      const browser = await chromium.connectOverCDP('http://127.0.0.1:9222')
      const contexts = browser.contexts()
      if (contexts.length > 0 && contexts[0].pages().length > 0) {
        const page = contexts[0].pages()[0]
        await page.waitForSelector('text=Hierarquia', { timeout: 20000 })
        return { browser, page }
      }
      await browser.close()
    } catch {
      await sleep(500)
    }
  }
  throw new Error('Failed to connect to WebView2 CDP on port 9222')
}

async function callBridge(page, type, payload = {}) {
  return page.evaluate(
    async ({ type, payload }) => {
      return await new Promise((resolve, reject) => {
        const id = 'p2-' + Math.random().toString(36).slice(2)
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
        setTimeout(() => reject(new Error('Timeout ' + type)), 25000)
      })
    },
    { type, payload }
  )
}

async function sampleTelemetry(page, durationMs = 2800) {
  return page.evaluate(async (ms) => {
    const samples = []
    const onMsg = (e) => {
      const d = e.data
      if (d && d.event === 'engine.telemetry' && d.data) {
        samples.push(d.data)
      }
    }
    window.chrome.webview.addEventListener('message', onMsg)
    await new Promise((r) => setTimeout(r, ms))
    window.chrome.webview.removeEventListener('message', onMsg)
    if (samples.length === 0) return null
    const avg = (fn) => samples.reduce((a, b) => a + fn(b), 0) / samples.length
    const last = samples[samples.length - 1]
    return {
      count: samples.length,
      fpsAvg: Number(avg((s) => s.fps || 0).toFixed(2)),
      onePercentLowAvg: Number(avg((s) => s.onePercentLowFps || 0).toFixed(2)),
      gpuMsAvg: Number(avg((s) => s.gpuFrameTimeMs || 0).toFixed(3)),
      cpuMsAvg: Number(avg((s) => s.cpuFrameTimeMs || 0).toFixed(3)),
      frameMsAvg: Number(avg((s) => s.frameTimeMs || 0).toFixed(3)),
      ramMb: last.processRamMb,
      vramUsedMb: last.vramUsedMb,
      dedicatedVramMb: last.dedicatedVramMb,
      gpuName: last.gpuName,
      viewportWidth: last.viewportWidth,
      viewportHeight: last.viewportHeight,
    }
  }, durationMs)
}

const phase1BaselineTuning = {
  antiTilingEnabled: false,
  stochasticBlend: 0,
  randomRotation: false,
  macroVariationEnabled: false,
  macroVariationStrength: 0,
  microVariationEnabled: false,
  microVariationStrength: 0,
  detailNormalStrength: 0,
  parallaxStrength: 0,
  pomSamples: 0,
  pomSelfShadow: false,
  triplanarEnabled: false,
  mipBias: 0.45,
  anisotropicLevel: 2,
  physicalSizeMeters: 4.0,
  nearFadeEndMeters: 500.0,
  mediumFadeEndMeters: 1000.0,
  slopeVariationStrength: 0,
  contrastPreservation: 0,
  domainWarpStrength: 0,
  macroMaterialStrength: 0,
  macroColorContrast: 1.0,
  macroNormalStrength: 0,
  sedimentVariation: 0,
  erosionVariation: 0,
  mediumDetailStrength: 0,
  distanceContrastPreservation: 0,
  roughnessMin: 0.35,
  roughnessMax: 0.85,
  specularStrength: 0.5,
  normalVarianceStrength: 0,
  materialLodBias: 0,
}

async function lockLargeViewport(page) {
  await callBridge(page, 'editor.maximizeForBenchmark', {})
  await sleep(700)
  // Hide side & bottom panels in DOM so ResizeObserver sends viewport.setRect >= 1280x720 at a single locked resolution
  const domRect = await page.evaluate(() => {
    document.querySelectorAll('aside, section').forEach((el) => {
      el.style.display = 'none'
    })
    document.querySelectorAll('.cursor-ew-resize, .cursor-ns-resize').forEach((el) => {
      el.style.display = 'none'
    })
    window.dispatchEvent(new Event('resize'))
    const el = document.querySelector('[data-viewport]') || document.querySelector('.flex-1.relative.overflow-hidden')
    const r = el ? el.getBoundingClientRect() : null
    return { innerW: window.innerWidth, innerH: window.innerHeight, dpr: window.devicePixelRatio || 1, r }
  })
  console.log('LOCKED_DOM_RECT', JSON.stringify(domRect))
  await sleep(1500)
  let check = null
  for (let i = 0; i < 6; i++) {
    check = await sampleTelemetry(page, 1800)
    if (check && check.viewportWidth > 0) break
    await sleep(800)
  }
  console.log('LOCKED_VIEWPORT_TELEMETRY', JSON.stringify(check))
  if (!check || check.viewportWidth < 1280 || check.viewportHeight < 720) {
    throw new Error(`Locked viewport below 1280x720: ${JSON.stringify(check)}`)
  }
}

async function runMaterialValidation(benchOnly = false) {
  const proc = spawn(exePath, ['--cdp', '--material-validation'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const cdp = await connectCdp()
    browser = cdp.browser
    const page = cdp.page
    await sleep(3000)
    await lockLargeViewport(page)
    await callBridge(page, 'landscape.setMode', { mode: 'Select' })
    await sleep(800)

    const diag = await callBridge(page, 'material.getDiagnostics', {})

    if (!benchOnly) {
      // Before vs After identical poses at 5m, 35m, 180m pointing at origin (0,0,0)
      const comparePoses = [
        ['01_5m.png', { x: 0, y: 2.5, z: 4.33 }, -90, -30],
        ['02_35m.png', { x: 0, y: 15.5, z: 31.4 }, -90, -26],
        ['03_180m.png', { x: 0, y: 65, z: 167.8 }, -90, -21],
      ]

      await callBridge(page, 'material.updateTuning', phase1BaselineTuning)
      for (const [fn, pos, yaw, pitch] of comparePoses) {
        await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
        await sleep(700)
        captureWindow(proc.pid, 'Before', fn)
      }

      await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
      for (const [fn, pos, yaw, pitch] of comparePoses) {
        await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
        await sleep(700)
        captureWindow(proc.pid, 'After', fn)
      }

      // Same ground point (0,0,0) across exact Euclidean distances: 0.5m .. 1000m
      const exactDistances = [
        ['01_0_5m.png', 0.5, 38],
        ['02_1m.png', 1.0, 34],
        ['03_2m.png', 2.0, 32],
        ['04_5m.png', 5.0, 28],
        ['05_10m.png', 10.0, 26],
        ['06_25m.png', 25.0, 24],
        ['07_50m.png', 50.0, 22],
        ['08_100m.png', 100.0, 20],
        ['09_200m.png', 200.0, 18],
        ['10_500m.png', 500.0, 18],
        ['11_1000m.png', 1000.0, 20],
      ]
      for (const [fn, d, pitchDeg] of exactDistances) {
        const rad = (pitchDeg * Math.PI) / 180
        const pos = { x: 0, y: Math.sin(rad) * d, z: Math.cos(rad) * d }
        await callBridge(page, 'camera.setPose', { position: pos, yaw: -90, pitch: -pitchDeg })
        await sleep(650)
        captureWindow(proc.pid, 'Distances', fn)
      }

      // Camera angles: grazing, vertical, character eye perspective
      const anglePoses = [
        ['01_rasante_specular_check.png', { x: 0, y: 1.1, z: 7.5 }, -90, -8],
        ['02_vertical_nadir.png', { x: 0, y: 180, z: 2 }, -90, -88],
        ['03_personagem_1_75m.png', { x: 0, y: 1.75, z: 12 }, -90, -10],
      ]
      for (const [fn, pos, yaw, pitch] of anglePoses) {
        await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
        await sleep(650)
        captureWindow(proc.pid, 'Angles', fn)
      }

      // Key Phase 2 Debug Views
      await callBridge(page, 'camera.setPose', { position: { x: 0, y: 18, z: 32 }, yaw: -90, pitch: -26 })
      for (const dm of ['MaterialBaseColor', 'MaterialRoughness', 'MaterialNormalMap', 'MaterialMacroScale', 'MaterialPomDepth', 'MaterialMipLevels']) {
        await callBridge(page, 'environment.setDebugView', { debugView: dm })
        await sleep(450)
        captureWindow(proc.pid, 'DebugViews', `${dm}.png`)
      }
      await callBridge(page, 'environment.setDebugView', { debugView: 'Lit' })
    }

    // Warm-up + Controlled Single-Resolution Benchmarks (>= 1280x720, re-locked to maximized 1920x899)
    await lockLargeViewport(page)
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 20, z: 38 }, yaw: -90, pitch: -24 })
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await sleep(2500) // Warm-up GPU

    const benchCases = [
      ['01_Baseline_Sem_Refinamento', () => callBridge(page, 'material.updateTuning', phase1BaselineTuning)],
      ['02_Specular_AA_RoughnessRemap', () => callBridge(page, 'material.updateTuning', { ...phase1BaselineTuning, anisotropicLevel: 8, mipBias: 0, roughnessMin: 0.68, roughnessMax: 0.95, specularStrength: 0.3, normalVarianceStrength: 0.75 })],
      ['03_Macro_Material_Synthesis', () => callBridge(page, 'material.updateTuning', { ...phase1BaselineTuning, anisotropicLevel: 8, mipBias: 0, macroMaterialStrength: 0.75, macroColorContrast: 1.24, macroNormalStrength: 0.58, sedimentVariation: 0.55, erosionVariation: 0.5 })],
      ['04_Preset_Baixo', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Baixo' })],
      ['05_Preset_Medio', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Médio' })],
      ['06_Preset_GTX1650_Otimizado', () => callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })],
      ['07_Preset_Alto', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Alto' })],
      ['08_Preset_Ultra', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Ultra' })],
    ]

    const benchResults = []
    for (const [label, applyFn] of benchCases) {
      await applyFn()
      await callBridge(page, 'camera.setPose', { position: { x: 0, y: 20, z: 38 }, yaw: -90, pitch: -24 })
      await sleep(900)
      let t = await sampleTelemetry(page, 2800)
      if (!t || t.viewportWidth < 1280 || t.viewportHeight < 720) {
        await lockLargeViewport(page)
        await sleep(600)
        t = await sampleTelemetry(page, 2800)
      }
      if (!t || t.viewportWidth < 1280 || t.viewportHeight < 720) {
        throw new Error(`Benchmark ${label} viewport fell below 1280x720: ${JSON.stringify(t)}`)
      }
      benchResults.push({ label, telemetry: t })
    }
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 20, z: 38 }, yaw: -90, pitch: -24 })
    await sleep(600)
    captureWindow(proc.pid, 'Performance', 'gtx1650_hud_hd.png')

    fs.writeFileSync(
      path.join(rootOut, 'Performance', 'benchmark_results_phase2.json'),
      JSON.stringify({ diagnostics: diag, results: benchResults }, null, 2),
      'utf8'
    )
    console.log('PHASE2_MATERIAL_VALIDATION_OK', JSON.stringify({ diag, count: benchResults.length }))
  } finally {
    try { await browser?.close() } catch {}
    try { proc.kill() } catch {}
  }
}

async function runLightingCornellValidation() {
  await sleep(1000)
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const cdp = await connectCdp()
    browser = cdp.browser
    const page = cdp.page
    await sleep(2500)
    await lockLargeViewport(page)
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 6.5, z: 24 }, yaw: -90, pitch: -10 })
    await sleep(900)
    captureWindow(proc.pid, 'LightingCornell', '01_cornell_indirect_shadows_after.png')
    await callBridge(page, 'environment.setDebugView', { debugView: 'IndirectLighting' })
    await sleep(500)
    captureWindow(proc.pid, 'LightingCornell', '02_cornell_gi_indirect_only.png')
    await callBridge(page, 'environment.setDebugView', { debugView: 'DirectLighting' })
    await sleep(500)
    captureWindow(proc.pid, 'LightingCornell', '03_cornell_direct_only.png')
  } finally {
    try { await browser?.close() } catch {}
    try { proc.kill() } catch {}
  }
}

const benchOnly = process.argv.includes('--bench-only')
runMaterialValidation(benchOnly)
  .then(() => (benchOnly ? Promise.resolve() : runLightingCornellValidation()))
  .catch((err) => {
    console.error(err)
    process.exit(1)
  })
