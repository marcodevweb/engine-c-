import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const captureSeqPs1 = path.join(repoRoot, 'Scripts', 'capture_sequence.ps1')
const ffmpegPath = 'C:\\Program Files\\DownloadHelper CoApp\\ffmpeg.exe'
const outDir = path.join(repoRoot, 'Screenshots', 'FogTemporalStability')
const v1Frames = path.join(outDir, '_v1_frames')
const v2Frames = path.join(outDir, '_v2_frames')
const uncompDir = path.join(outDir, 'UncompressedSequence')

fs.mkdirSync(outDir, { recursive: true })
fs.mkdirSync(v1Frames, { recursive: true })
fs.mkdirSync(v2Frames, { recursive: true })
fs.mkdirSync(uncompDir, { recursive: true })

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
        const id = 'ts-' + Math.random().toString(36).slice(2)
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

function encodeVideo(framesFolder, outMp4) {
  if (!fs.existsSync(ffmpegPath)) {
    console.warn('ffmpeg missing:', ffmpegPath)
    return
  }
  execFileSync(
    ffmpegPath,
    [
      '-y',
      '-framerate',
      '15',
      '-i',
      path.join(framesFolder, 'seq_%04d.png'),
      '-c:v',
      'libx264',
      '-pix_fmt',
      'yuv420p',
      '-crf',
      '17',
      '-vf',
      'pad=ceil(iw/2)*2:ceil(ih/2)*2',
      outMp4,
    ],
    { stdio: 'inherit' }
  )
}

function cleanDir(dir) {
  if (!fs.existsSync(dir)) return
  for (const f of fs.readdirSync(dir)) fs.unlinkSync(path.join(dir, f))
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(2000)

    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'select', showFogBounds: false })
    await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'gtx1650Optimized' })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 8.5, z: 25 }, yaw: -90, pitch: -9 })

    let st = await getState(page)
    const gf = st.entities.find((e) => e.id === 'val-fog-ground')
    if (gf?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        visible: true,
        fogVolume: {
          ...gf.fogVolume,
          density: 0.055,
          intensity: 1.4,
          noiseStrength: 0.78,
          detailStrength: 0.45,
          turbulence: 0.65,
          animationEnabled: true,
          animationPaused: false,
          windSpeedMps: 5.5,
          showBounds: false,
        },
      })
    }
    await sleep(900)

    // 1. Capturar todas as 11 Debug Views obrigatórias de Estabilidade Temporal
    const debugViews = [
      ['fogDensity', '01_debug_raw_density.png'],
      ['fogAnimatedNoise', '02_debug_animated_density.png'],
      ['volumetricScattering', '03_debug_raw_scattering.png'],
      ['volumetricTransmittance', '04_debug_raw_transmittance.png'],
      ['froxelLighting', '05_debug_raw_vol_lighting.png'],
      ['volumetricTemporalHistory', '06_debug_temporal_history.png'],
      ['volumetricHistoryWeight', '07_debug_history_weight.png'],
      ['volumetricHistoryRejection', '08_debug_history_rejection.png'],
      ['volumetricFrameDifference', '09_debug_frame_difference.png'],
      ['volumetricShadows', '10_debug_shadow_visibility.png'],
      ['lit', '11_debug_final_composite.png'],
    ]
    for (const [mode, file] of debugViews) {
      await callBridge(page, 'environment.setDebugView', { debugView: mode })
      await sleep(400)
      captureWindow(proc.pid, file)
    }

    // 2. Sequência consecutiva de 10 frames PNG sem compressão de vídeo (névoa animada estável)
    cleanDir(uncompDir)
    execFileSync(
      'powershell',
      [
        '-ExecutionPolicy',
        'Bypass',
        '-File',
        captureSeqPs1,
        '-OutDir',
        uncompDir,
        '-Prefix',
        'uncomp',
        '-ProcessId',
        String(proc.pid),
        '-FrameCount',
        '10',
        '-IntervalMs',
        '70',
      ],
      { stdio: 'inherit' }
    )

    // 3. Vídeo 1 (>= 22s, 330 frames @ 15fps): Câmera parada + névoa parada (0..10s) -> Câmera parada + névoa animada (10..22s)
    cleanDir(v1Frames)
    st = await getState(page)
    await callBridge(page, 'scene.updateEntity', {
      entityId: 'val-fog-ground',
      fogVolume: { ...st.entities.find((e) => e.id === 'val-fog-ground').fogVolume, animationPaused: true, windSpeedMps: 0 },
    })
    await sleep(500)

    const seq1 = spawn(
      'powershell',
      [
        '-ExecutionPolicy',
        'Bypass',
        '-File',
        captureSeqPs1,
        '-OutDir',
        v1Frames,
        '-Prefix',
        'seq',
        '-ProcessId',
        String(proc.pid),
        '-FrameCount',
        '330',
        '-IntervalMs',
        '66',
      ],
      { stdio: 'inherit' }
    )
    await sleep(10000)
    st = await getState(page)
    await callBridge(page, 'scene.updateEntity', {
      entityId: 'val-fog-ground',
      fogVolume: { ...st.entities.find((e) => e.id === 'val-fog-ground').fogVolume, animationPaused: false, windSpeedMps: 6.2 },
    })
    await new Promise((resolve) => seq1.on('exit', resolve))
    encodeVideo(v1Frames, path.join(outDir, 'video_01_estatica_e_animada_22s.mp4'))
    cleanDir(v1Frames)
    fs.rmdirSync(v1Frames)

    // 4. Vídeo 2 (>= 24s, 360 frames @ 15fps): Câmera em movimento + névoa parada (0..6s) -> Câmera + névoa em movimento + God Rays + sombras + próxima/distante/rasteira (6..24s)
    cleanDir(v2Frames)
    st = await getState(page)
    await callBridge(page, 'scene.updateEntity', {
      entityId: 'val-fog-ground',
      fogVolume: { ...st.entities.find((e) => e.id === 'val-fog-ground').fogVolume, animationPaused: true, windSpeedMps: 0 },
    })
    await callBridge(page, 'camera.setPose', { position: { x: -8, y: 8.5, z: 25 }, yaw: -96, pitch: -9 })
    await sleep(400)

    const seq2 = spawn(
      'powershell',
      [
        '-ExecutionPolicy',
        'Bypass',
        '-File',
        captureSeqPs1,
        '-OutDir',
        v2Frames,
        '-Prefix',
        'seq',
        '-ProcessId',
        String(proc.pid),
        '-FrameCount',
        '360',
        '-IntervalMs',
        '66',
      ],
      { stdio: 'inherit' }
    )

    // 0..6s: Câmera em movimento + névoa parada
    for (let k = 0; k < 24; k++) {
      const t = k / 23
      await callBridge(page, 'camera.setPose', { position: { x: -8 + t * 16, y: 8.5, z: 25 }, yaw: -96 + t * 12, pitch: -9 })
      await sleep(240)
    }

    // 6..14s: Câmera + névoa em movimento + God Rays + Sombras
    st = await getState(page)
    await callBridge(page, 'scene.updateEntity', {
      entityId: 'val-fog-ground',
      fogVolume: { ...st.entities.find((e) => e.id === 'val-fog-ground').fogVolume, animationPaused: false, windSpeedMps: 6.5 },
    })
    for (let k = 0; k < 28; k++) {
      const t = k / 27
      await callBridge(page, 'camera.setPose', { position: { x: 8 - t * 14, y: 8.5 - t * 3.0, z: 25 - t * 10 }, yaw: -84 - t * 12, pitch: -9 + t * 3 })
      await sleep(270)
    }

    // 14..19s: Névoa próxima à câmera -> rasteira baixa
    for (let k = 0; k < 16; k++) {
      const t = k / 15
      await callBridge(page, 'camera.setPose', { position: { x: -6 + t * 6, y: 3.2, z: 12 }, yaw: -92 + t * 4, pitch: -5 })
      await sleep(280)
    }

    // 19..24s: Névoa distante vista de cima
    for (let k = 0; k < 16; k++) {
      const t = k / 15
      await callBridge(page, 'camera.setPose', { position: { x: 0, y: 3.2 + t * 22.8, z: 12 + t * 52 }, yaw: -90, pitch: -5 - t * 11 })
      await sleep(280)
    }

    await new Promise((resolve) => seq2.on('exit', resolve))
    encodeVideo(v2Frames, path.join(outDir, 'video_02_camera_movimento_godrays_24s.mp4'))
    cleanDir(v2Frames)
    fs.rmdirSync(v2Frames)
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
