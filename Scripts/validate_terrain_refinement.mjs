import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const sequencePs1 = path.join(repoRoot, 'Scripts', 'capture_sequence.ps1')
const ffmpegPath = 'C:\\Program Files\\DownloadHelper CoApp\\ffmpeg.exe'
const outDir = path.join(repoRoot, 'Screenshots', 'TerrainSculptingRefinement')

fs.mkdirSync(outDir, { recursive: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, filename) {
  const out = path.join(outDir, filename)
  execFileSync(
    'powershell',
    ['-ExecutionPolicy', 'Bypass', '-File', capturePs1, '-OutputPath', out, '-ProcessId', String(pid)],
    { stdio: 'inherit' }
  )
}

async function connectCdp(retries = 240) {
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
        const id = 'ref7-' + Math.random().toString(36).slice(2)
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

async function readTelemetryFps(page) {
  return page.evaluate(() => {
    const txt = document.body.innerText
    const m = txt.match(/([\d.]+)\s+FPS\s+\(GPU\s+([\d.]+)\s+ms\)/)
    if (m) return { fps: parseFloat(m[1]), gpuMs: parseFloat(m[2]) }
    return null
  })
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(2500)

    // Exit sculpt mode temporarily so scene.deleteEntity removes the prebuilt terrain cleanly
    await callBridge(page, 'landscape.setMode', { mode: 'select' })
    const stateRes = await callBridge(page, 'scene.getState')
    const entities = stateRes?.scene?.entities ?? stateRes?.entities ?? []
    const oldTerrain = entities.find((e) => e.kind === 'terrain')
    if (oldTerrain) {
      await callBridge(page, 'scene.deleteEntity', { entityId: oldTerrain.id })
    }
    await callBridge(page, 'terrain.create', {
      name: 'Terreno Esculpido Validação',
      widthMeters: 2000,
      lengthMeters: 2000,
      resolution: 513,
      maxHeightMeters: 500,
      materialName: 'Quadriculado Procedural',
      tileSizeMeters: 8,
    })
    await sleep(900)

    await callBridge(page, 'landscape.setMode', { mode: 'sculpt' })
    await callBridge(page, 'landscape.applyPreset', { presetId: 'colina_natural' })
    await callBridge(page, 'landscape.updateBrush', { showRaycastDebug: true })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 115, z: 260 }, yaw: -90, pitch: -24 })
    await sleep(900)

    // 1. Antes (terreno plano + preset Colina Natural + Raycast Debug ativo)
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.5, normY: 0.58, left: false, right: false })
    await sleep(400)
    captureWindow(proc.pid, '01_antes_terreno_plano.png')

    // 2. Teste das 9 regiões da viewport (janela normal e maximizada)
    const regions = [
      ['sup_esq', 0.20, 0.42],
      ['sup_ctr', 0.50, 0.42],
      ['sup_dir', 0.80, 0.42],
      ['ctr_esq', 0.20, 0.58],
      ['ctr', 0.50, 0.58],
      ['ctr_dir', 0.80, 0.58],
      ['inf_esq', 0.20, 0.78],
      ['inf_ctr', 0.50, 0.78],
      ['inf_dir', 0.80, 0.78],
    ]

    console.log('--- 9-REGION PICKING ACCURACY (NORMAL WINDOW) ---')
    for (const [name, nx, ny] of regions) {
      const st = await callBridge(page, 'landscape.pointer', { action: 'move', normX: nx, normY: ny, left: false, right: false })
      const lh = st.lastHit
      console.log(
        `  [${name}] valid=${lh.isValid} world=(${lh.worldPosition.x.toFixed(2)}, ${lh.worldPosition.y.toFixed(2)}, ${lh.worldPosition.z.toFixed(2)}) grid=(${lh.gridX.toFixed(2)}, ${lh.gridZ.toFixed(2)}) reprojErr=${lh.reprojectionErrorPx.toFixed(4)}px`
      )
      if (!lh.isValid || lh.reprojectionErrorPx >= 1.0) {
        throw new Error(`Region ${name} failed precision: valid=${lh.isValid}, err=${lh.reprojectionErrorPx}`)
      }
    }

    await callBridge(page, 'window.toggleMaximize')
    await sleep(900)
    console.log('--- 9-REGION PICKING ACCURACY (MAXIMIZED WINDOW) ---')
    for (const [name, nx, ny] of regions) {
      const st = await callBridge(page, 'landscape.pointer', { action: 'move', normX: nx, normY: ny, left: false, right: false })
      const lh = st.lastHit
      console.log(`  [${name}] reprojErr=${lh.reprojectionErrorPx.toFixed(4)}px chunk=(${lh.chunkX},${lh.chunkZ})`)
      if (!lh.isValid || lh.reprojectionErrorPx >= 1.0) {
        throw new Error(`Maximized region ${name} failed precision: err=${lh.reprojectionErrorPx}`)
      }
    }
    captureWindow(proc.pid, '02_raycast_debug_precisao.png')

    // Turn off debug ray line for clean natural sculpting visuals & start video capture (~17.6s = 220 frames @ 80ms)
    await callBridge(page, 'landscape.updateBrush', { showRaycastDebug: false })
    const seqDir = path.join(outDir, '_seq_frames')
    fs.rmSync(seqDir, { recursive: true, force: true })
    fs.mkdirSync(seqDir, { recursive: true })

    const seqChild = spawn(
      'powershell',
      ['-ExecutionPolicy', 'Bypass', '-File', sequencePs1, '-OutDir', seqDir, '-Prefix', 'ref', '-ProcessId', String(proc.pid), '-FrameCount', '220', '-IntervalMs', '80'],
      { stdio: 'ignore' }
    )

    const fpsSamples = []
    const recordSample = async (tag) => {
      const t = await readTelemetryFps(page)
      if (t) fpsSamples.push({ tag, fps: t.fps, gpuMs: t.gpuMs })
    }

    await sleep(500)
    // 3. Esculpir exclusivamente com ferramentas naturais:
    // (a) Colina arredondada com Colina Natural
    await callBridge(page, 'landscape.applyPreset', { presetId: 'colina_natural' })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.34, normY: 0.58, left: true, right: false, isLeftButton: true })
    for (let i = 0; i < 6; i++) {
      await sleep(180)
      await recordSample('colina_hold')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.34, normY: 0.58, left: false, right: false, isLeftButton: true })

    // (b) Montanha ampla com Montanha Suave
    await callBridge(page, 'landscape.applyPreset', { presetId: 'montanha_suave' })
    await callBridge(page, 'landscape.updateBrush', { strength: 0.55, raiseSpeedMps: 38 })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.64, normY: 0.52, left: true, right: false, isLeftButton: true })
    for (let i = 0; i < 7; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.64 + i * 0.008, normY: 0.52 - i * 0.005, left: true, right: false })
      await sleep(180)
      await recordSample('montanha_drag')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.69, normY: 0.49, left: false, right: false, isLeftButton: true })

    // (c) Sequência contínua de colinas suaves
    await callBridge(page, 'landscape.applyPreset', { presetId: 'colina_natural' })
    await callBridge(page, 'landscape.updateBrush', { radiusMeters: 48, strength: 0.45, raiseSpeedMps: 30 })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.25, normY: 0.66, left: true, right: false, isLeftButton: true })
    for (let i = 1; i <= 12; i++) {
      const nx = 0.25 + i * 0.022
      const ny = 0.66 - Math.sin(i * 0.45) * 0.05
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: nx, normY: ny, left: true, right: false })
      await sleep(160)
      await recordSample('cadeia_colinas')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.51, normY: 0.66, left: false, right: false, isLeftButton: true })

    // (d) Planície elevada (Plateau)
    await callBridge(page, 'landscape.updateBrush', { radiusMeters: 55, strength: 0.48, falloff: 0.82, falloffProfile: 'plateau', raiseSpeedMps: 26 })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.48, normY: 0.46, left: true, right: false, isLeftButton: true })
    for (let i = 0; i < 5; i++) {
      await sleep(180)
      await recordSample('planicie_plateau')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.48, normY: 0.46, left: false, right: false, isLeftButton: true })

    // (e) Vale suave e depressão (Esquerdo + Direito simultâneo)
    await callBridge(page, 'landscape.updateBrush', { radiusMeters: 38, strength: 0.40, falloff: 0.85, falloffProfile: 'smooth', raiseSpeedMps: 24 })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.42, normY: 0.60, left: false, right: true, isLeftButton: false })
    await sleep(80)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.42, normY: 0.60, left: true, right: true, isLeftButton: true })
    for (let i = 1; i <= 8; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.42 + i * 0.015, normY: 0.60 + i * 0.008, left: true, right: true })
      await sleep(170)
      await recordSample('vale_rebaixar')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.54, normY: 0.66, left: false, right: true, isLeftButton: true })
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.54, normY: 0.66, left: false, right: false, isLeftButton: false })

    // (f) Encosta suavizada (Smooth)
    await callBridge(page, 'landscape.setTool', { tool: 'smooth' })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.60, normY: 0.55, left: true, right: false, isLeftButton: true })
    for (let i = 1; i <= 6; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.60 + i * 0.012, normY: 0.55 - i * 0.006, left: true, right: false })
      await sleep(160)
      await recordSample('encosta_suave')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.67, normY: 0.51, left: false, right: false, isLeftButton: true })

    // Undo / Redo + movimento de câmera
    await callBridge(page, 'landscape.undo')
    await sleep(600)
    await callBridge(page, 'landscape.redo')
    await sleep(600)
    await callBridge(page, 'landscape.setTool', { tool: 'sculpt' })
    await callBridge(page, 'landscape.applyPreset', { presetId: 'colina_natural' })

    for (let i = 0; i < 6; i++) {
      await callBridge(page, 'camera.setPose', { position: { x: -45 + i * 18, y: 95, z: 245 - i * 10 }, yaw: -82 - i * 2.5, pitch: -21 })
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.50, normY: 0.55, left: false, right: false })
      await sleep(220)
    }

    await new Promise((resolve) => seqChild.on('exit', resolve))

    captureWindow(proc.pid, '03_depois_formacoes_naturais.png')
    await callBridge(page, 'camera.setPose', { position: { x: 115, y: 78, z: 185 }, yaw: -116, pitch: -19 })
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.48, normY: 0.56, left: false, right: false })
    await sleep(600)
    captureWindow(proc.pid, '04_angulo_lateral_colinas_vales.png')

    if (fs.existsSync(ffmpegPath)) {
      const mp4Out = path.join(outDir, 'video_terrain_refinement.mp4')
      execFileSync(ffmpegPath, [
        '-y',
        '-framerate', '12.5',
        '-i', path.join(seqDir, 'ref_%04d.png'),
        '-c:v', 'libx264',
        '-pix_fmt', 'yuv420p',
        '-crf', '20',
        mp4Out,
      ], { stdio: 'inherit' })
    }
    fs.rmSync(seqDir, { recursive: true, force: true })

    const fpsList = fpsSamples.map((s) => s.fps)
    const minFps = Math.min(...fpsList)
    const avgFps = fpsList.reduce((a, b) => a + b, 0) / Math.max(fpsList.length, 1)
    const maxFps = Math.max(...fpsList)
    console.log(`REFINEMENT SCULPTING FPS (${fpsSamples.length} samples): Min=${minFps.toFixed(1)} | Avg=${avgFps.toFixed(1)} | Max=${maxFps.toFixed(1)}`)
    console.log('Terrain sculpting refinement validation PASSED!')
  } finally {
    if (browser) await browser.close().catch(() => {})
    proc.kill('SIGTERM')
  }
}

run().catch((err) => {
  console.error(err)
  process.exit(1)
})
