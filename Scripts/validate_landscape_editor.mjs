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
const outDir = path.join(repoRoot, 'Screenshots', 'LandscapeEditor')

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
        const id = 'land6-' + Math.random().toString(36).slice(2)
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

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(2500)

    // Maximize window slightly so top HUD doesn't wrap tightly
    await callBridge(page, 'window.toggleMaximize')
    await sleep(900)

    // 1. Vista geral 2x2 km no modo Esculpir ativo
    await callBridge(page, 'landscape.setMode', { mode: 'sculpt' })
    await callBridge(page, 'landscape.setTool', { tool: 'sculpt' })
    await callBridge(page, 'landscape.updateBrush', { radiusMeters: 36, strength: 0.85, raiseSpeedMps: 26 })
    await callBridge(page, 'camera.setPose', { position: { x: -24, y: 46, z: 84 }, yaw: -76, pitch: -16 })
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.52, normY: 0.56, left: false, right: false })
    await sleep(900)
    captureWindow(proc.pid, '01_terreno_validacao_sculpt.png')

    // 2. Preview 3D do pincel acompanhando relevo
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.62, normY: 0.60, left: false, right: false })
    await sleep(500)
    captureWindow(proc.pid, '02_pincel_preview_hud.png')

    // 3. Elevar terreno (LMB drag contínuo real)
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 58, z: 125 }, yaw: -90, pitch: -24 })
    await sleep(400)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.42, normY: 0.58, left: true, right: false, isLeftButton: true })
    await sleep(450)
    for (let i = 1; i <= 5; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.42 + i * 0.025, normY: 0.58 - i * 0.015, left: true, right: false })
      await sleep(160)
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.545, normY: 0.505, left: false, right: false, isLeftButton: true })
    await sleep(500)
    captureWindow(proc.pid, '03_elevar_terreno.png')

    // 4. Rebaixar simultâneo com Esquerdo + Direito (suspende rotação da câmera)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.60, normY: 0.58, left: false, right: true, isLeftButton: false })
    await sleep(120)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.60, normY: 0.58, left: true, right: true, isLeftButton: true })
    await sleep(550)
    for (let i = 1; i <= 4; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.60 + i * 0.02, normY: 0.58, left: true, right: true })
      await sleep(180)
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.68, normY: 0.58, left: false, right: true, isLeftButton: true })
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.68, normY: 0.58, left: false, right: false, isLeftButton: false })
    await sleep(500)
    captureWindow(proc.pid, '04_rebaixar_dois_botoes.png')

    // 5. Suavizar
    await callBridge(page, 'landscape.setTool', { tool: 'smooth' })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.45, normY: 0.56, left: true, right: false, isLeftButton: true })
    await sleep(450)
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.50, normY: 0.53, left: true, right: false })
    await sleep(300)
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.50, normY: 0.53, left: false, right: false, isLeftButton: true })
    await sleep(500)
    captureWindow(proc.pid, '05_suavizar_terreno.png')

    // 6. Debug views principais do terreno
    const debugShots = [
      ['terrainHeightmap', '06_debug_heightmap.png'],
      ['terrainWireframe', '07_debug_wireframe.png'],
      ['terrainNormals', '08_debug_normals.png'],
      ['terrainSlope', '09_debug_slope.png'],
      ['terrainChunks', '10_debug_chunks.png'],
      ['terrainLod', '11_debug_lod.png'],
      ['terrainBrushInfluence', '12_debug_brush_influence.png'],
      ['terrainDirtyRegions', '13_debug_dirty_regions.png'],
    ]
    for (const [mode, fname] of debugShots) {
      await callBridge(page, 'environment.setDebugView', { debugView: mode })
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.50, normY: 0.56, left: false, right: false })
      await sleep(600)
      captureWindow(proc.pid, fname)
    }
    await callBridge(page, 'environment.setDebugView', { debugView: 'lit' })
    await callBridge(page, 'landscape.setTool', { tool: 'sculpt' })
    await sleep(500)

    // 7. Erosão Hidráulica Global assíncrona no terreno de validação
    await callBridge(page, 'landscape.erosionStart', { onlySelected: false })
    await sleep(3500)
    captureWindow(proc.pid, '14_apos_erosao_hidraulica.png')

    // 8. Vídeo real de escultura ao vivo (>= 19s): Elevar, Esquerdo+Direito Rebaixar, Redimensionar Pincel, Suavizar, Undo/Redo, Câmera
    const seqDir = path.join(outDir, '_video_frames')
    fs.rmSync(seqDir, { recursive: true, force: true })
    fs.mkdirSync(seqDir, { recursive: true })

    const seqChild = spawn(
      'powershell',
      ['-ExecutionPolicy', 'Bypass', '-File', sequencePs1, '-OutDir', seqDir, '-Prefix', 'land', '-ProcessId', String(proc.pid), '-FrameCount', '240', '-IntervalMs', '80'],
      { stdio: 'ignore' }
    )

    await sleep(600)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.44, normY: 0.56, left: true, right: false, isLeftButton: true })
    for (let i = 1; i <= 8; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.44 + i * 0.014, normY: 0.56 - i * 0.008, left: true, right: false })
      await sleep(220)
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.55, normY: 0.50, left: false, right: false, isLeftButton: true })
    await sleep(500)

    await callBridge(page, 'landscape.updateBrush', { radiusMeters: 58 })
    await sleep(600)

    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.58, normY: 0.58, left: false, right: true, isLeftButton: false })
    await sleep(120)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.58, normY: 0.58, left: true, right: true, isLeftButton: true })
    for (let i = 1; i <= 8; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.58 + i * 0.012, normY: 0.58, left: true, right: true })
      await sleep(220)
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.67, normY: 0.58, left: false, right: true, isLeftButton: true })
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.67, normY: 0.58, left: false, right: false, isLeftButton: false })
    await sleep(600)

    await callBridge(page, 'landscape.undo')
    await sleep(1100)
    await callBridge(page, 'landscape.redo')
    await sleep(1100)

    for (let i = 0; i < 12; i++) {
      await callBridge(page, 'camera.setPose', { position: { x: -24 + i * 3.5, y: 46 + i * 1.2, z: 84 - i * 2 }, yaw: -76 - i * 1.2, pitch: -16 })
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.50, normY: 0.56, left: false, right: false })
      await sleep(240)
    }

    await new Promise((resolve) => seqChild.on('exit', resolve))

    if (fs.existsSync(ffmpegPath)) {
      const mp4Out = path.join(outDir, 'video_landscape_editor.mp4')
      execFileSync(ffmpegPath, [
        '-y',
        '-framerate', '12.5',
        '-i', path.join(seqDir, 'land_%04d.png'),
        '-c:v', 'libx264',
        '-pix_fmt', 'yuv420p',
        '-crf', '20',
        mp4Out,
      ], { stdio: 'inherit' })
    }
    fs.rmSync(seqDir, { recursive: true, force: true })

    console.log('Landscape Editor visual validation completed successfully!')
  } finally {
    if (browser) await browser.close().catch(() => {})
    proc.kill('SIGTERM')
  }
}

run().catch((err) => {
  console.error(err)
  process.exit(1)
})
