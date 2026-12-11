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
        const id = 'fps-' + Math.random().toString(36).slice(2)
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

    await callBridge(page, 'window.toggleMaximize')
    await sleep(900)

    // Modo Esculpir com parâmetros padrão otimizados (Raio 32m, Força 75%, Velocidade 42 m/s)
    await callBridge(page, 'landscape.setMode', { mode: 'sculpt' })
    await callBridge(page, 'landscape.setTool', { tool: 'sculpt' })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 65, z: 135 }, yaw: -90, pitch: -24 })
    await sleep(800)

    const initialBrushState = await callBridge(page, 'landscape.getState')
    console.log(
      `Default brush -> radius=${initialBrushState.brush.radiusMeters}m, strength=${initialBrushState.brush.strength}, raiseSpeedMps=${initialBrushState.brush.raiseSpeedMps} m/s`
    )

    // Mede altura inicial no ponto de elevação
    await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.44, normY: 0.56, left: false, right: false })
    await sleep(300)
    const beforeState = await callBridge(page, 'landscape.getState')
    const startY = beforeState.hitWorldPos?.y ?? 0

    // Inicia gravação de sequência para vídeo (~14.4s = 180 frames @ 80ms)
    const seqDir = path.join(outDir, '_fps_video_frames')
    fs.rmSync(seqDir, { recursive: true, force: true })
    fs.mkdirSync(seqDir, { recursive: true })

    const seqChild = spawn(
      'powershell',
      ['-ExecutionPolicy', 'Bypass', '-File', sequencePs1, '-OutDir', seqDir, '-Prefix', 'fps', '-ProcessId', String(proc.pid), '-FrameCount', '180', '-IntervalMs', '80'],
      { stdio: 'ignore' }
    )

    const samples = []
    async function sampleFps(label) {
      const t = await readTelemetryFps(page)
      if (t) {
        samples.push({ label, fps: t.fps, gpuMs: t.gpuMs })
      }
    }

    await sleep(500)
    await sampleFps('idle')

    // Fase A: Elevar mantendo pressionado (1.6s no mesmo ponto para medir velocidade de elevação real)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.44, normY: 0.56, left: true, right: false, isLeftButton: true })
    for (let i = 0; i < 8; i++) {
      await sleep(200)
      await sampleFps('raise_hold')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.44, normY: 0.56, left: false, right: false, isLeftButton: true })

    const afterHoldState = await callBridge(page, 'landscape.getState')
    const afterHoldY = afterHoldState.hitWorldPos?.y ?? 0
    console.log(`Raise hold elevation (1.6s): startY=${startY.toFixed(2)}m -> endY=${afterHoldY.toFixed(2)}m (delta=+${(afterHoldY - startY).toFixed(2)}m)`)

    // Captura frame durante elevação rápida concluída
    captureWindow(proc.pid, 'sculpt_fps_30plus_frame.png')

    // Fase B: Traço contínuo arrastando com botão esquerdo (3.2s)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.38, normY: 0.58, left: true, right: false, isLeftButton: true })
    for (let i = 1; i <= 16; i++) {
      const nx = 0.38 + i * 0.014
      const ny = 0.58 - Math.sin(i * 0.35) * 0.05
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: nx, normY: ny, left: true, right: false })
      await sleep(200)
      await sampleFps('raise_drag')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.60, normY: 0.54, left: false, right: false, isLeftButton: true })
    await sleep(300)

    // Fase C: Rebaixar contínuo com dois botões (Esquerdo + Direito) e arraste (3.2s)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.62, normY: 0.58, left: false, right: true, isLeftButton: false })
    await sleep(100)
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.62, normY: 0.58, left: true, right: true, isLeftButton: true })
    for (let i = 1; i <= 16; i++) {
      const nx = 0.62 - i * 0.012
      const ny = 0.58 + (i % 3 - 1) * 0.012
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: nx, normY: ny, left: true, right: true })
      await sleep(200)
      await sampleFps('lower_drag')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.42, normY: 0.58, left: false, right: true, isLeftButton: true })
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.42, normY: 0.58, left: false, right: false, isLeftButton: false })

    // Fase D: Suavizar arrastando (2.0s)
    await callBridge(page, 'landscape.setTool', { tool: 'smooth' })
    await callBridge(page, 'landscape.pointer', { action: 'down', normX: 0.45, normY: 0.55, left: true, right: false, isLeftButton: true })
    for (let i = 1; i <= 10; i++) {
      await callBridge(page, 'landscape.pointer', { action: 'move', normX: 0.45 + i * 0.012, normY: 0.55 - i * 0.004, left: true, right: false })
      await sleep(200)
      await sampleFps('smooth_drag')
    }
    await callBridge(page, 'landscape.pointer', { action: 'up', normX: 0.57, normY: 0.51, left: false, right: false, isLeftButton: true })

    await new Promise((resolve) => seqChild.on('exit', resolve))

    if (fs.existsSync(ffmpegPath)) {
      const mp4Out = path.join(outDir, 'video_sculpt_fps_30plus.mp4')
      execFileSync(ffmpegPath, [
        '-y',
        '-framerate', '12.5',
        '-i', path.join(seqDir, 'fps_%04d.png'),
        '-c:v', 'libx264',
        '-pix_fmt', 'yuv420p',
        '-crf', '20',
        mp4Out,
      ], { stdio: 'inherit' })
    }
    fs.rmSync(seqDir, { recursive: true, force: true })

    const sculptSamples = samples.filter((s) => s.label !== 'idle')
    const fpsVals = sculptSamples.map((s) => s.fps)
    const minFps = Math.min(...fpsVals)
    const maxFps = Math.max(...fpsVals)
    const avgFps = fpsVals.reduce((a, b) => a + b, 0) / Math.max(fpsVals.length, 1)
    const avgGpu = sculptSamples.reduce((a, b) => a + b.gpuMs, 0) / Math.max(sculptSamples.length, 1)

    console.log(`SCULPTING FPS SUMMARY (${sculptSamples.length} samples):`)
    console.log(`  Min FPS: ${minFps.toFixed(1)} | Avg FPS: ${avgFps.toFixed(1)} | Max FPS: ${maxFps.toFixed(1)} | Avg GPU: ${avgGpu.toFixed(2)} ms`)
    console.log(`  Per-sample FPS: ${sculptSamples.map((s) => `${s.label}:${s.fps.toFixed(1)}`).join(', ')}`)

    if (minFps < 30.0) {
      throw new Error(`Active sculpting FPS dropped below 30 FPS! minFps=${minFps.toFixed(1)}`)
    }
    console.log('Sculpting FPS >= 30 constant validation PASSED!')
  } finally {
    if (browser) await browser.close().catch(() => {})
    proc.kill('SIGTERM')
  }
}

run().catch((err) => {
  console.error(err)
  process.exit(1)
})
