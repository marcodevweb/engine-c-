import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'VolumetricFogRefinement')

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
        const id = 'ref5-' + Math.random().toString(36).slice(2)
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

async function hideAllFogs(page) {
  const st = await getState(page)
  for (const ent of st.entities.filter((e) => e.kind === 'fogVolume')) {
    await callBridge(page, 'scene.updateEntity', { entityId: ent.id, visible: false })
  }
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  let browser
  try {
    const conn = await connectCdp()
    browser = conn.browser
    const page = conn.page
    await sleep(1800)

    // Sem linhas de gizmo na frente durante inspeção visual pura
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'select', showFogBounds: false })
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 10, z: 28 }, yaw: -90, pitch: -10 })

    // 01. Cena de validação completa refinada (Depois)
    await sleep(900)
    captureWindow(proc.pid, '01_depois_cena_validacao_padrao.png')

    // Isolar volumes individuais para comparação direta Antes vs Depois
    await hideAllFogs(page)

    // 02. Névoa Rasteira Cinematográfica (comparável a 00_antes_rasteira.png)
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-ground', visible: true })
    await sleep(900)
    captureWindow(proc.pid, '02_depois_nevoa_rasteira_dia.png')

    // 03. Névoa Rasteira ao Pôr do Sol (iluminação física quente sem falso branco)
    let st = await getState(page)
    await callBridge(page, 'environment.update', {
      sun: { ...st.environment.sun, elevationDegrees: 7.5, azimuthDegrees: 155, temperatureKelvin: 5400 },
    })
    await sleep(900)
    captureWindow(proc.pid, '03_nevoa_rasteira_por_do_sol.png')

    // Restaurar sol meio-dia / dia
    st = await getState(page)
    await callBridge(page, 'environment.update', {
      sun: { ...st.environment.sun, elevationDegrees: 22, azimuthDegrees: 148, temperatureKelvin: 5750 },
    })

    // 04. Névoa Global
    await hideAllFogs(page)
    await callBridge(page, 'fog.create', { kind: 'global', shape: 'box', coverTerrain: false })
    st = await getState(page)
    let gEnt = st.entities.find((e) => e.id === st.selectedEntityId)
    await callBridge(page, 'scene.updateEntity', {
      entityId: gEnt.id,
      fogVolume: { ...gEnt.fogVolume, density: 0.015, intensity: 1.25, noiseStrength: 0.65, showBounds: false },
    })
    await sleep(800)
    captureWindow(proc.pid, '04_nevoa_global_refinada.png')
    await callBridge(page, 'scene.deleteEntity', { entityId: gEnt.id })

    // 05. Volume Local sem bordas duras (comparável a 00_antes_local.png)
    await callBridge(page, 'fog.create', { kind: 'local', shape: 'box', coverTerrain: false })
    st = await getState(page)
    let lEnt = st.entities.find((e) => e.id === st.selectedEntityId)
    await callBridge(page, 'scene.updateEntity', {
      entityId: lEnt.id,
      transform: { ...lEnt.transform, position: { x: 0, y: 4, z: 4 } },
      fogVolume: {
        ...lEnt.fogVolume,
        widthMeters: 22,
        lengthMeters: 22,
        heightMeters: 10,
        density: 0.068,
        intensity: 1.35,
        transparencyPercent: 5,
        noiseStrength: 0.76,
        turbulence: 0.58,
        edgeSoftness: 0.56,
        showBounds: false,
      },
    })
    await sleep(800)
    captureWindow(proc.pid, '05_depois_local_caixa_organica.png')

    // 06. Esfera Orgânica
    await callBridge(page, 'scene.updateEntity', {
      entityId: lEnt.id,
      fogVolume: { ...lEnt.fogVolume, shape: 'sphere', widthMeters: 18, lengthMeters: 18, heightMeters: 12, showBounds: false },
    })
    await sleep(750)
    captureWindow(proc.pid, '06_local_esfera_organica.png')

    // 07. Névoa Densa (comparável a 00_antes_densa.png)
    await callBridge(page, 'fog.applyPreset', { entityId: lEnt.id, preset: 'denseFog' })
    st = await getState(page)
    lEnt = st.entities.find((e) => e.id === lEnt.id)
    await callBridge(page, 'scene.updateEntity', {
      entityId: lEnt.id,
      fogVolume: { ...lEnt.fogVolume, widthMeters: 44, lengthMeters: 44, heightMeters: 12, showBounds: false },
    })
    await sleep(800)
    captureWindow(proc.pid, '07_depois_nevoa_densa.png')

    // 08. Névoa Transparente (55%) vs Colorida
    await callBridge(page, 'scene.updateEntity', {
      entityId: lEnt.id,
      fogVolume: { ...lEnt.fogVolume, transparencyPercent: 55, showBounds: false },
    })
    await sleep(700)
    captureWindow(proc.pid, '08_nevoa_transparente_55.png')

    await callBridge(page, 'fog.applyPreset', { entityId: lEnt.id, preset: 'coloredFog' })
    st = await getState(page)
    lEnt = st.entities.find((e) => e.id === lEnt.id)
    await callBridge(page, 'scene.updateEntity', {
      entityId: lEnt.id,
      fogVolume: { ...lEnt.fogVolume, widthMeters: 30, lengthMeters: 30, heightMeters: 11, density: 0.062, transparencyPercent: 12, showBounds: false },
    })
    await sleep(750)
    captureWindow(proc.pid, '09_nevoa_colorida_refinada.png')
    await callBridge(page, 'scene.deleteEntity', { entityId: lEnt.id })

    // 10. Volumes Sobrepostos + Acompanhando Terreno
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-ground', visible: true })
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-overlap-cool', visible: true })
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-overlap-warm', visible: true })
    await callBridge(page, 'camera.setPose', { position: { x: -11, y: 6.5, z: 20 }, yaw: -92, pitch: -10 })
    await sleep(800)
    captureWindow(proc.pid, '10_volumes_sobrepostos_terreno.png')

    // 11. God Rays + Sombras atravessando a névoa no Pórtico Leste
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-box-east', visible: true })
    await callBridge(page, 'camera.setPose', { position: { x: 16, y: 5.5, z: 12 }, yaw: -86, pitch: 8 })
    await sleep(900)
    captureWindow(proc.pid, '11_god_rays_sombras_na_nevoa.png')

    // 12. Debug Views Principais
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 10, z: 28 }, yaw: -90, pitch: -10 })
    for (const [view, fname] of [
      ['fogDensity', '12a_debug_fog_density.png'],
      ['fogNoiseDensity', '12b_debug_fog_noise.png'],
      ['fogTransmittance', '12c_debug_fog_transmittance.png'],
      ['fogScattering', '12d_debug_fog_scattering.png'],
      ['terrainFollowingDebug', '12e_debug_terrain_following.png'],
      ['froxelGridDebug', '12f_debug_froxel_grid.png'],
    ]) {
      await page.selectOption('select[aria-label="Modo de Visualização"]', view)
      await sleep(700)
      captureWindow(proc.pid, fname)
    }
    await page.selectOption('select[aria-label="Modo de Visualização"]', 'lit')

    // 13. Sequência de movimento (4 frames mostrando advecção orgânica pelo vento)
    await callBridge(page, 'scene.updateEntity', { entityId: 'val-fog-ground', visible: true })
    await sleep(500)
    for (let i = 0; i < 4; i++) {
      captureWindow(proc.pid, `13_movimento_frame_${i}.png`)
      await sleep(1100)
    }

    console.log('Phase 5 Volumetric Fog Refinement validation completed!')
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
