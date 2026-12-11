import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'TesteTodasNevoas')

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
        const id = 'allfogs-' + Math.random().toString(36).slice(2)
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

async function deleteEntity(page, entityId) {
  await callBridge(page, 'scene.deleteEntity', { entityId })
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(1800)

    // Ocultar volumes iniciais de validação e ocultar arames/gizmos para inspeção pura das névoas
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'select', showFogBounds: false })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 10, z: 28 }, yaw: -90, pitch: -10 })

    let st = await getState(page)
    for (const ent of st.entities.filter((e) => e.kind === 'fogVolume')) {
      await callBridge(page, 'scene.updateEntity', { entityId: ent.id, visible: false })
    }
    await sleep(900)

    // 00. Referência sem nenhuma névoa ativa
    captureWindow(proc.pid, '00_sem_nevoa_referencia.png')

    // 01-05. Testar todos os 5 Tipos (FogVolumeKind)
    const kindTests = [
      { kind: 'global', file: '01_tipo_global.png', customize: (f) => ({ ...f, density: 0.012, intensity: 1.4, transparencyPercent: 8 }) },
      { kind: 'ground', file: '02_tipo_rasteira_ground.png', customize: (f) => ({ ...f, widthMeters: 160, lengthMeters: 160, heightMeters: 7.5, layerThicknessMeters: 7.5, density: 0.055, intensity: 1.35, transparencyPercent: 8 }) },
      { kind: 'local', file: '03_tipo_local.png', customize: (f) => ({ ...f, widthMeters: 22, lengthMeters: 22, heightMeters: 10, density: 0.065, intensity: 1.45, transparencyPercent: 5 }) },
      { kind: 'height', file: '04_tipo_altura_height.png', customize: (f) => ({ ...f, widthMeters: 180, lengthMeters: 180, heightMeters: 24, baseHeightMeters: 0, heightFalloff: 0.14, density: 0.036, intensity: 1.35, transparencyPercent: 8 }) },
      { kind: 'layered', file: '05_tipo_camadas_layered.png', customize: (f) => ({ ...f, widthMeters: 180, lengthMeters: 180, heightMeters: 14, baseHeightMeters: 2.5, layerThicknessMeters: 9, density: 0.048, intensity: 1.4, transparencyPercent: 8 }) },
    ]

    for (const t of kindTests) {
      await callBridge(page, 'fog.create', { kind: t.kind, shape: 'box', coverTerrain: false })
      st = await getState(page)
      const ent = st.entities.find((e) => e.id === st.selectedEntityId)
      const pos = t.kind === 'local' ? { x: 0, y: 4, z: 4 } : { x: 0, y: 0, z: 0 }
      await callBridge(page, 'scene.updateEntity', {
        entityId: ent.id,
        transform: { ...ent.transform, position: pos },
        fogVolume: { ...t.customize(ent.fogVolume), showBounds: false },
      })
      await sleep(800)
      captureWindow(proc.pid, t.file)
      await deleteEntity(page, ent.id)
      await sleep(300)
    }

    // 06-10. Testar todos os 5 Formatos Locais (FogVolumeShape) isolados
    const shapeTests = [
      { shape: 'box', file: '06_forma_caixa.png', dims: { widthMeters: 16, lengthMeters: 16, heightMeters: 10 } },
      { shape: 'sphere', file: '07_forma_esfera.png', dims: { widthMeters: 16, lengthMeters: 16, heightMeters: 12 } },
      { shape: 'ellipsoid', file: '08_forma_elipsoide.png', dims: { widthMeters: 22, lengthMeters: 14, heightMeters: 7 } },
      { shape: 'cylinder', file: '09_forma_cilindro.png', dims: { widthMeters: 16, lengthMeters: 16, heightMeters: 11 } },
      { shape: 'capsule', file: '10_forma_capsula.png', dims: { widthMeters: 12, lengthMeters: 12, heightMeters: 14 } },
    ]

    for (const s of shapeTests) {
      await callBridge(page, 'fog.create', { kind: 'local', shape: s.shape, coverTerrain: false })
      st = await getState(page)
      const ent = st.entities.find((e) => e.id === st.selectedEntityId)
      await callBridge(page, 'scene.updateEntity', {
        entityId: ent.id,
        transform: { ...ent.transform, position: { x: 0, y: 4.5, z: 4 } },
        fogVolume: {
          ...ent.fogVolume,
          ...s.dims,
          density: 0.085,
          intensity: 1.5,
          transparencyPercent: 5,
          edgeSoftness: 0.28,
          showBounds: false,
        },
      })
      await sleep(800)
      captureWindow(proc.pid, s.file)
      await deleteEntity(page, ent.id)
      await sleep(300)
    }

    // 11-19. Testar todas as 9 Predefinições (FogPreset)
    await callBridge(page, 'fog.create', { kind: 'local', shape: 'box', coverTerrain: false })
    st = await getState(page)
    const presetEnt = st.entities.find((e) => e.id === st.selectedEntityId)

    const presets = [
      ['softGroundFog', '11_preset_softGroundFog.png'],
      ['morningMist', '12_preset_morningMist.png'],
      ['forestFog', '13_preset_forestFog.png'],
      ['riverFog', '14_preset_riverFog.png'],
      ['mountainFog', '15_preset_mountainFog.png'],
      ['denseFog', '16_preset_denseFog.png'],
      ['roadFog', '17_preset_roadFog.png'],
      ['nightFog', '18_preset_nightFog.png'],
      ['coloredFog', '19_preset_coloredFog.png'],
    ]

    for (const [preset, file] of presets) {
      await callBridge(page, 'fog.applyPreset', { entityId: presetEnt.id, preset })
      st = await getState(page)
      const cur = st.entities.find((e) => e.id === presetEnt.id)
      await callBridge(page, 'scene.updateEntity', {
        entityId: presetEnt.id,
        transform: { ...cur.transform, position: { x: 0, y: 3, z: 4 } },
        fogVolume: {
          ...cur.fogVolume,
          widthMeters: 42,
          lengthMeters: 42,
          heightMeters: 12,
          showBounds: false,
        },
      })
      await sleep(750)
      captureWindow(proc.pid, file)
    }

    console.log('Captured all 20 fog screenshots successfully!')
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
