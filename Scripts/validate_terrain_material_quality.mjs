import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const rootOut = path.join(repoRoot, 'Screenshots', 'TerrainMaterialQuality')

const folders = [
  'Before',
  'After',
  'NearDistance',
  'MediumDistance',
  'LongDistance',
  'AntiTiling',
  'POM',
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

async function connectCdp(retries = 260) {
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
        const id = 'tmq-' + Math.random().toString(36).slice(2)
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

async function sampleTelemetry(page, durationMs = 2200) {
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

const baselineTuning = {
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
  saturation: 1.0,
  contrast: 1.0,
}

async function main() {
  const proc = spawn(exePath, ['--cdp', '--material-validation'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const cdp = await connectCdp()
    browser = cdp.browser
    const page = cdp.page
    await sleep(3500)

    const diag = await callBridge(page, 'material.getDiagnostics', {})
    const paintState = await callBridge(page, 'landscape.setMode', { mode: 'Paint' })
    await sleep(1200)

    // 1. BEFORE (Baseline without Multi-Scale, Anti-Tiling, DetailNormal, POM, Triplanar, Aniso 2x)
    await callBridge(page, 'material.updateTuning', baselineTuning)
    const beforeAfterPoses = [
      ['01_perto_5m.png', { x: 0, y: 3.5, z: 3.5 }, -90, -32],
      ['02_media_35m.png', { x: 0, y: 18, z: 30 }, -90, -26],
      ['03_longe_180m.png', { x: 0, y: 65, z: 165 }, -90, -18],
    ]
    for (const [fn, pos, yaw, pitch] of beforeAfterPoses) {
      await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
      await sleep(700)
      captureWindow(proc.pid, 'Before', fn)
    }

    // 2. AFTER (GTX 1650 Otimizado + Ultra)
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await sleep(800)
    for (const [fn, pos, yaw, pitch] of beforeAfterPoses) {
      await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
      await sleep(700)
      captureWindow(proc.pid, 'After', `gtx1650_${fn}`)
    }
    await callBridge(page, 'material.applyQualityPreset', { preset: 'Ultra' })
    await sleep(700)
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 3.5, z: 3.5 }, yaw: -90, pitch: -32 })
    await sleep(700)
    captureWindow(proc.pid, 'After', 'ultra_01_perto_5m.png')

    // Set default GTX 1650 Otimizado for distance series
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await sleep(600)

    // 3. Distance sweeps: 0.5m, 1m, 2m, 5m | 10m, 25m, 50m, 100m | 200m, 500m, 1000m
    const nearDists = [
      ['01_dist_0_5m.png', { x: 85, y: 0.45, z: 35 }, -90, -52],
      ['02_dist_1m.png', { x: 85, y: 0.85, z: 35.5 }, -90, -42],
      ['03_dist_2m.png', { x: 85, y: 1.5, z: 36.5 }, -90, -35],
      ['04_dist_5m.png', { x: 85, y: 3.6, z: 38.5 }, -90, -30],
    ]
    for (const [fn, pos, yaw, pitch] of nearDists) {
      await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
      await sleep(550)
      captureWindow(proc.pid, 'NearDistance', fn)
    }

    const medDists = [
      ['01_dist_10m.png', { x: 0, y: 6.5, z: 8 }, -90, -28],
      ['02_dist_25m.png', { x: 0, y: 14, z: 21 }, -90, -24],
      ['03_dist_50m.png', { x: 0, y: 26, z: 43 }, -90, -22],
      ['04_dist_100m.png', { x: 0, y: 48, z: 88 }, -90, -20],
    ]
    for (const [fn, pos, yaw, pitch] of medDists) {
      await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
      await sleep(550)
      captureWindow(proc.pid, 'MediumDistance', fn)
    }

    const longDists = [
      ['01_dist_200m.png', { x: 0, y: 85, z: 180 }, -90, -18],
      ['02_dist_500m.png', { x: 0, y: 190, z: 450 }, -90, -16],
      ['03_dist_1000m.png', { x: 0, y: 360, z: 880 }, -90, -18],
    ]
    for (const [fn, pos, yaw, pitch] of longDists) {
      await callBridge(page, 'camera.setPose', { position: pos, yaw, pitch })
      await sleep(550)
      captureWindow(proc.pid, 'LongDistance', fn)
    }

    // 4. Anti-Tiling comparison
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 34, z: 58 }, yaw: -90, pitch: -28 })
    await callBridge(page, 'material.updateTuning', { ...baselineTuning, anisotropicLevel: 8, antiTilingEnabled: false, stochasticBlend: 0, macroVariationEnabled: false })
    await sleep(600)
    captureWindow(proc.pid, 'AntiTiling', '01_antitiling_desligado.png')
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await sleep(600)
    captureWindow(proc.pid, 'AntiTiling', '02_antitiling_hex_multiscale.png')

    // 5. POM comparison at grazing close angle on sunlit open terrain
    await callBridge(page, 'camera.setPose', { position: { x: 85, y: 0.85, z: 36 }, yaw: -90, pitch: -24 })
    await callBridge(page, 'material.applyQualityPreset', { preset: 'Médio' }) // POM OFF
    await sleep(600)
    captureWindow(proc.pid, 'POM', '01_pom_desligado.png')
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' }) // POM 16x + SelfShadow
    await sleep(600)
    captureWindow(proc.pid, 'POM', '02_pom_16_selfshadow.png')
    await callBridge(page, 'material.applyQualityPreset', { preset: 'Ultra' }) // POM 48x + SelfShadow
    await sleep(600)
    captureWindow(proc.pid, 'POM', '03_pom_48_selfshadow.png')

    // 6. Debug Views
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 18 }, yaw: -90, pitch: -28 })
    const debugModes = [
      'MaterialBaseColor',
      'MaterialNormalMap',
      'MaterialDetailNormal',
      'MaterialRoughness',
      'MaterialAo',
      'MaterialHeight',
      'MaterialMipLevels',
      'MaterialTextureLod',
      'MaterialNearScale',
      'MaterialMediumScale',
      'MaterialMacroScale',
      'MaterialStochasticTiles',
      'MaterialTextureDerivatives',
      'MaterialTriplanarWeights',
      'MaterialPomDepth',
      'MaterialLayerWeights',
      'MaterialComplexity',
    ]
    for (const dm of debugModes) {
      await callBridge(page, 'environment.setDebugView', { debugView: dm })
      await sleep(450)
      captureWindow(proc.pid, 'DebugViews', `${dm}.png`)
    }
    await callBridge(page, 'environment.setDebugView', { debugView: 'Lit' })

    // 7. Individual Technique & Preset Benchmarks on fixed viewport & camera
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 14, z: 22 }, yaw: -90, pitch: -26 })
    await sleep(1000)

    const benchCases = [
      ['01_Original_Baseline', () => callBridge(page, 'material.updateTuning', baselineTuning)],
      ['02_Mipmaps_Corrigidos', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0 })],
      ['03_Anisotropic_16x', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 16 })],
      ['04_MultiScale', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, nearFadeEndMeters: 45, mediumFadeEndMeters: 220 })],
      ['05_Hex_AntiTiling', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, antiTilingEnabled: true, stochasticBlend: 0.8, randomRotation: true, contrastPreservation: 0.8 })],
      ['06_Macro_Variation', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, macroVariationEnabled: true, macroVariationStrength: 0.3, domainWarpStrength: 0.35 })],
      ['07_Detail_Normal_RNM', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, microVariationEnabled: true, microVariationStrength: 0.2, detailNormalStrength: 0.55 })],
      ['08_POM_Adaptativo_16', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, parallaxStrength: 0.03, pomSamples: 16, pomMaxDistanceMeters: 28, pomSelfShadow: true })],
      ['09_Triplanar_Encostas', () => callBridge(page, 'material.updateTuning', { ...baselineTuning, mipBias: 0.0, anisotropicLevel: 8, triplanarEnabled: true })],
      ['10_Preset_Baixo', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Baixo' })],
      ['11_Preset_Medio', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Médio' })],
      ['12_Preset_GTX1650_Otimizado', () => callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })],
      ['13_Preset_Alto', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Alto' })],
      ['14_Preset_Ultra', () => callBridge(page, 'material.applyQualityPreset', { preset: 'Ultra' })],
    ]

    const benchResults = []
    for (const [label, applyFn] of benchCases) {
      await applyFn()
      await sleep(700)
      const t = await sampleTelemetry(page, 2200)
      benchResults.push({ label, telemetry: t })
    }
    captureWindow(proc.pid, 'Performance', 'benchmark_hud_ultra.png')
    await callBridge(page, 'material.applyQualityPreset', { preset: 'GTX 1650 Otimizado' })
    await sleep(600)
    captureWindow(proc.pid, 'Performance', 'benchmark_hud_gtx1650.png')

    const finalDiag = await callBridge(page, 'material.getDiagnostics', {})
    fs.writeFileSync(
      path.join(rootOut, 'Performance', 'benchmark_results.json'),
      JSON.stringify({ diagnostics: finalDiag, results: benchResults }, null, 2),
      'utf8'
    )
    console.log('VALIDATION_SUCCESS', JSON.stringify({ diagnostics: finalDiag, benchmarkCount: benchResults.length }))
  } finally {
    try { await browser?.close() } catch {}
    try { proc.kill() } catch {}
  }
}

main().catch((err) => {
  console.error(err)
  process.exit(1)
})
