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
const outDir = path.join(repoRoot, 'Screenshots', 'FogAnimationRefinement')
const framesDir = path.join(outDir, '_video_frames')

fs.mkdirSync(outDir, { recursive: true })
fs.mkdirSync(framesDir, { recursive: true })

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
        const id = 'anim-' + Math.random().toString(36).slice(2)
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

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(2000)

    // 1. Validar UI: abrir entidade Iluminação Volumétrica e expandir "Qualidade Volumétrica Avançada"
    const volNode = page.locator('text=Iluminação Volumétrica').first()
    await volNode.click()
    await sleep(300)
    const advBtn = page.locator('button:has-text("Qualidade Volumétrica Avançada")').first()
    await advBtn.scrollIntoViewIfNeeded()
    await advBtn.click()
    await sleep(400)
    captureWindow(proc.pid, '01_ui_qualidade_volumetrica_avancada.png')

    // Garantir padrão GTX 1650 Otimizado (160x90x64, smoothing 0.72, interp 2)
    await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'gtx1650Optimized' })
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'select', showFogBounds: false })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 8.5, z: 26 }, yaw: -90, pitch: -9 })

    // Configurar névoa rasteira animada nítida para inspeção de animação
    let st = await getState(page)
    const groundFog = st.entities.find((e) => e.id === 'val-fog-ground')
    if (groundFog?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        visible: true,
        fogVolume: {
          ...groundFog.fogVolume,
          density: 0.055,
          intensity: 1.4,
          noiseStrength: 0.75,
          turbulence: 0.65,
          animationEnabled: true,
          animationPaused: false,
          windSpeedMps: 6.5,
          showBounds: false,
        },
      })
    }
    await sleep(900)

    // 2. Capturar todas as 11 Debug Views obrigatórias
    const debugViews = [
      ['fogDensity', '02_debug_fog_density.png'],
      ['fogNoiseDensity', '03_debug_noise_3d.png'],
      ['fogAnimatedNoise', '04_debug_animated_noise.png'],
      ['froxelGridDebug', '05_debug_froxel_grid.png'],
      ['froxelLighting', '06_debug_raw_vol_lighting.png'],
      ['volumetricScattering', '07_debug_integrated_scattering.png'],
      ['volumetricTransmittance', '08_debug_transmittance.png'],
      ['volumetricTemporalHistory', '09_debug_temporal_history.png'],
      ['volumetricHistoryRejection', '10_debug_history_rejection.png'],
      ['volumetricUpsampling', '11_debug_upsampling.png'],
      ['lit', '12_debug_final_composite.png'],
    ]
    for (const [mode, file] of debugViews) {
      await callBridge(page, 'environment.setDebugView', { debugView: mode })
      await sleep(350)
      captureWindow(proc.pid, file)
    }

    // 3. Comparar Antes (sem filtro 3D + 120x64x64) vs Depois (GTX 1650 Otimizado 160x90x64) e Temporal OFF vs ON
    st = await getState(page)
    await callBridge(page, 'environment.update', {
      volumetricLighting: {
        ...st.environment.volumetricLighting,
        froxelWidth: 120,
        froxelHeight: 64,
        depthSlices: 64,
        integrationQuality: 0,
        interpolationQuality: 1,
        spatialSmoothing: 0.0,
        jitterEnabled: false,
        temporalReprojection: true,
      },
    })
    await sleep(600)
    captureWindow(proc.pid, '13_sem_correcao_froxel_antigo.png')

    await callBridge(page, 'environment.applyVolumetricQualityPreset', { qualityPreset: 'gtx1650Optimized' })
    st = await getState(page)
    await callBridge(page, 'environment.update', {
      volumetricLighting: { ...st.environment.volumetricLighting, temporalReprojection: false },
    })
    await sleep(600)
    captureWindow(proc.pid, '14_temporal_off_com_filtro_3d.png')

    await callBridge(page, 'environment.update', {
      volumetricLighting: { ...st.environment.volumetricLighting, temporalReprojection: true },
    })
    await sleep(600)
    captureWindow(proc.pid, '15_temporal_on_gtx1650_otimizado.png')

    // 4. Névoa próxima, distante e local em movimento
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 3.2, z: 12 }, yaw: -90, pitch: -4 })
    await sleep(650)
    captureWindow(proc.pid, '16_nevoa_proxima_camera.png')

    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 26, z: 68 }, yaw: -90, pitch: -16 })
    await sleep(650)
    captureWindow(proc.pid, '17_nevoa_distante.png')

    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 7.5, z: 22 }, yaw: -90, pitch: -8 })
    st = await getState(page)
    const localEnt = st.entities.find((e) => e.id === 'val-fog-local-box' || (e.kind === 'fogVolume' && e.fogVolume?.kind === 'local'))
    if (localEnt?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: localEnt.id,
        visible: true,
        fogVolume: {
          ...localEnt.fogVolume,
          density: 0.085,
          intensity: 1.5,
          animationEnabled: true,
          animationPaused: false,
          windSpeedMps: 5.5,
          showBounds: false,
        },
      })
    }
    await sleep(650)
    captureWindow(proc.pid, '18_nevoa_local_em_movimento.png')

    // 5. Capturar vídeo real >= 16 segundos (270 frames @ ~15 FPS) cobrindo os 4 cenários de movimento
    for (const f of fs.readdirSync(framesDir)) {
      fs.unlinkSync(path.join(framesDir, f))
    }

    // Estágio A (0..4s): Câmera parada + Névoa parada
    st = await getState(page)
    const gf2 = st.entities.find((e) => e.id === 'val-fog-ground')
    if (gf2?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        fogVolume: { ...gf2.fogVolume, animationPaused: true, windSpeedMps: 0.0 },
      })
    }
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 8.5, z: 25 }, yaw: -90, pitch: -9 })
    await sleep(400)

    const seqProc = spawn(
      'powershell',
      [
        '-ExecutionPolicy',
        'Bypass',
        '-File',
        captureSeqPs1,
        '-OutDir',
        framesDir,
        '-Prefix',
        'seq',
        '-ProcessId',
        String(proc.pid),
        '-FrameCount',
        '270',
        '-IntervalMs',
        '66',
      ],
      { stdio: 'inherit' }
    )

    // 0 -> 4s: Câmera parada + névoa parada
    await sleep(4000)

    // Estágio B (4..9s): Câmera parada + névoa em movimento (vento 6.8 m/s)
    st = await getState(page)
    const gfB = st.entities.find((e) => e.id === 'val-fog-ground')
    if (gfB?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        fogVolume: { ...gfB.fogVolume, animationPaused: false, windSpeedMps: 6.8 },
      })
    }
    await sleep(5000)

    // Estágio C (9..13s): Câmera em movimento + névoa parada
    st = await getState(page)
    const gfC = st.entities.find((e) => e.id === 'val-fog-ground')
    if (gfC?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        fogVolume: { ...gfC.fogVolume, animationPaused: true, windSpeedMps: 0.0 },
      })
    }
    for (let k = 0; k < 20; k++) {
      const t = k / 19
      await callBridge(page, 'camera.setPose', {
        position: { x: -8 + t * 16, y: 8.5 + Math.sin(t * Math.PI) * 2.0, z: 25 - t * 4 },
        yaw: -90 - 10 + t * 20,
        pitch: -9,
      })
      await sleep(190)
    }

    // Estágio D (13..18.5s): Câmera em movimento + névoa em movimento
    st = await getState(page)
    const gfD = st.entities.find((e) => e.id === 'val-fog-ground')
    if (gfD?.fogVolume) {
      await callBridge(page, 'scene.updateEntity', {
        entityId: 'val-fog-ground',
        fogVolume: { ...gfD.fogVolume, animationPaused: false, windSpeedMps: 7.5 },
      })
    }
    for (let k = 0; k < 25; k++) {
      const t = k / 24
      await callBridge(page, 'camera.setPose', {
        position: { x: 8 - t * 12, y: 8.5 - t * 1.5, z: 21 + t * 5 },
        yaw: -80 - t * 18,
        pitch: -9,
      })
      await sleep(200)
    }

    await new Promise((resolve) => seqProc.on('exit', resolve))

    // Preservar 6 frames consecutivos da fase em movimento para inspeção direta
    const inspectIndices = [95, 100, 105, 220, 225, 230]
    inspectIndices.forEach((idx, i) => {
      const src = path.join(framesDir, `seq_${String(idx).padStart(4, '0')}.png`)
      const dst = path.join(outDir, `seq_frame_0${i + 1}_f${idx}.png`)
      if (fs.existsSync(src)) fs.copyFileSync(src, dst)
    })

    // Codificar vídeo MP4 (>= 15 segundos) com ffmpeg
    const videoOut = path.join(outDir, 'video_animacao_nevoa_18s.mp4')
    if (fs.existsSync(ffmpegPath)) {
      execFileSync(
        ffmpegPath,
        [
          '-y',
          '-framerate',
          '15',
          '-i',
          path.join(framesDir, 'seq_%04d.png'),
          '-c:v',
          'libx264',
          '-pix_fmt',
          'yuv420p',
          '-crf',
          '18',
          '-vf',
          'pad=ceil(iw/2)*2:ceil(ih/2)*2',
          videoOut,
        ],
        { stdio: 'inherit' }
      )
      console.log('Generated video:', videoOut)
    } else {
      console.warn('ffmpeg not found at', ffmpegPath)
    }

    // Limpar frames temporários mantendo os 6 frames chave e o MP4
    for (const f of fs.readdirSync(framesDir)) {
      fs.unlinkSync(path.join(framesDir, f))
    }
    fs.rmdirSync(framesDir)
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
