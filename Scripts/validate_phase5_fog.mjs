import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import os from 'node:os'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'VolumetricFog')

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
        const id = 'fog5-' + Math.random().toString(36).slice(2)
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
    await sleep(1800)

    // 01. Cena de validação padrão (Fase 5 já integrada com névoa rasteira, caixa leste, esfera oeste e volumes sobrepostos)
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 32 }, yaw: -90, pitch: -11 })
    await sleep(900)
    captureWindow(proc.pid, '01_cena_validacao_padrao.png')

    // 02. Criar Névoa Global + abrir Inspector de Névoa
    await callBridge(page, 'fog.create', { kind: 'global', shape: 'box', coverTerrain: false })
    await sleep(800)
    captureWindow(proc.pid, '02_nevoa_global_e_inspector.png')
    // Desfazer global temporária para manter visibilidade limpa nas próximas capturas
    await callBridge(page, 'scene.undo')
    await sleep(500)

    // 03. Névoa Rasteira selecionada + Cobrir todo o terreno
    await page.locator('aside').first().locator('text=Névoa Rasteira Natural').click()
    await sleep(500)
    await callBridge(page, 'camera.setPose', { position: { x: -16, y: 8, z: 26 }, yaw: -75, pitch: -9 })
    await sleep(700)
    captureWindow(proc.pid, '03_nevoa_rasteira_terreno.png')

    // 04. Formatos Locais: adicionar Cilindro e Cápsula visíveis ao lado de Esfera e Elipsoide
    await callBridge(page, 'fog.create', { kind: 'local', shape: 'cylinder', coverTerrain: false })
    let st = await getState(page)
    let cyl = st.entities.find((e) => e.id === st.selectedEntityId)
    await callBridge(page, 'scene.updateEntity', {
      entityId: cyl.id,
      transform: { ...cyl.transform, position: { x: 6, y: 1.5, z: -2 } },
      fogVolume: { ...cyl.fogVolume, colorHex: '#A7F3D0', density: 0.045, transparencyPercent: 10 },
    })

    await callBridge(page, 'fog.create', { kind: 'local', shape: 'capsule', coverTerrain: false })
    st = await getState(page)
    let cap = st.entities.find((e) => e.id === st.selectedEntityId)
    await callBridge(page, 'scene.updateEntity', {
      entityId: cap.id,
      transform: { ...cap.transform, position: { x: -3, y: 2.5, z: -2 } },
      fogVolume: { ...cap.fogVolume, colorHex: '#DDD6FE', density: 0.048, transparencyPercent: 10 },
    })
    await callBridge(page, 'camera.setPose', { position: { x: 2, y: 9, z: 22 }, yaw: -90, pitch: -12 })
    await sleep(900)
    captureWindow(proc.pid, '04_formatos_locais_5_formas.png')

    // 05. Volumes sobrepostos coloridos (Azulado + Âmbar)
    await page.locator('aside').first().locator('text=Névoa Sobreposta Âmbar').click()
    await callBridge(page, 'camera.setPose', { position: { x: -11, y: 6.5, z: 20 }, yaw: -92, pitch: -10 })
    await sleep(800)
    captureWindow(proc.pid, '05_volumes_sobrepostos_coloridos.png')

    // 06. Transparência 100% vs Densa + Emissão Artística opcional
    st = await getState(page)
    const warmFog = st.entities.find((e) => e.id === 'val-fog-overlap-warm')
    await callBridge(page, 'scene.updateEntity', {
      entityId: warmFog.id,
      fogVolume: { ...warmFog.fogVolume, transparencyPercent: 100 },
    })
    await sleep(600)
    captureWindow(proc.pid, '06a_volume_100_porcento_transparente.png')
    await callBridge(page, 'scene.updateEntity', {
      entityId: warmFog.id,
      fogVolume: { ...warmFog.fogVolume, transparencyPercent: 5, density: 0.065, preset: 'denseFog' },
    })
    await sleep(600)
    captureWindow(proc.pid, '06b_volume_denso.png')

    // 07. God Rays atravessando névoa e pórtico leste
    await page.locator('aside').first().locator('text=Névoa Local Caixa (Fresta Leste)').click()
    await callBridge(page, 'camera.setPose', { position: { x: 16, y: 5.5, z: 12 }, yaw: -86, pitch: 8 })
    await sleep(900)
    captureWindow(proc.pid, '07_god_rays_atravessando_nevoa.png')

    // 08. Gizmos 3D (Mover, Rotacionar, Escalar + Limites)
    await callBridge(page, 'camera.setPose', { position: { x: 2, y: 9, z: 22 }, yaw: -90, pitch: -12 })
    await page.locator('aside').first().locator('text=Névoa Sobreposta Âmbar').click()
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'translate', showFogBounds: true })
    await sleep(500)
    captureWindow(proc.pid, '08a_gizmo_mover.png')
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'rotate', showFogBounds: true })
    await sleep(500)
    captureWindow(proc.pid, '08b_gizmo_rotacionar.png')
    await callBridge(page, 'editor.setGizmo', { gizmoMode: 'scale', showFogBounds: true })
    await sleep(500)
    captureWindow(proc.pid, '08c_gizmo_escalar.png')

    // 09. Banner de Criação / Posicionamento na Viewport
    await callBridge(page, 'fog.setPlacementMode', { mode: 'areaDrag', kind: 'local', shape: 'box' })
    await sleep(500)
    captureWindow(proc.pid, '09_modo_definir_area_viewport.png')
    await callBridge(page, 'fog.setPlacementMode', { mode: 'none' })

    // 10-13. Modos de Debug da Fase 5
    await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 32 }, yaw: -90, pitch: -11 })
    for (const [view, fname] of [
      ['fogDensity', '10_debug_fog_density.png'],
      ['fogTransmittance', '11_debug_fog_transmittance.png'],
      ['fogScattering', '12_debug_fog_scattering_god_rays.png'],
      ['volumeCountPerTile', '13_debug_volume_count_per_tile.png'],
    ]) {
      await page.selectOption('select[aria-label="Modo de Visualização"]', view)
      await sleep(700)
      captureWindow(proc.pid, fname)
    }
    await page.selectOption('select[aria-label="Modo de Visualização"]', 'lit')
    await sleep(500)

    // 14-15. Frames de Movimento Temporal por Vento (t0 vs t1)
    await callBridge(page, 'camera.setPose', { position: { x: -12, y: 7, z: 22 }, yaw: -90, pitch: -10 })
    await sleep(500)
    captureWindow(proc.pid, '14_movimento_vento_t0.png')
    await sleep(3200)
    captureWindow(proc.pid, '15_movimento_vento_t1.png')

    // 16. Teste E2E Real de Persistência em Projeto Isolado (Criar -> Editar Névoa -> Salvar -> Reabrir -> Verificar -> Limpar)
    const tmpProjRoot = path.join(os.tmpdir(), 'EnginePhase5E2E_' + Date.now())
    fs.mkdirSync(tmpProjRoot, { recursive: true })
    try {
      const proj = await callBridge(page, 'projects.create', { name: 'JogoNevoaE2E', location: tmpProjRoot })
      await callBridge(page, 'fog.create', { kind: 'local', shape: 'sphere', coverTerrain: false })
      let ps = await getState(page)
      const createdFog = ps.entities.find((e) => e.id === ps.selectedEntityId)
      if (!createdFog || createdFog.kind !== 'fogVolume') {
        throw new Error('Falha ao criar fogVolume no teste E2E')
      }
      await callBridge(page, 'scene.updateEntity', {
        entityId: createdFog.id,
        fogVolume: { ...createdFog.fogVolume, colorHex: '#38BDF8', density: 0.044 },
      })
      await callBridge(page, 'scene.save')
      await sleep(600)

      // Voltar ao launcher e reabrir o projeto salvo
      await callBridge(page, 'projects.returnToBrowser')
      await sleep(500)
      const reopened = await callBridge(page, 'projects.open', { projectFilePath: proj.project.projectFilePath })
      const reopenedEntities = reopened.scene?.entities ?? []
      const restoredFog = reopenedEntities.find((e) => e.id === createdFog.id)
      if (!restoredFog || restoredFog.fogVolume?.colorHex?.toUpperCase() !== '#38BDF8') {
        throw new Error('Persistência de névoa após reabrir projeto falhou')
      }
      await callBridge(page, 'projects.removeRecent', { projectFilePath: proj.project.projectFilePath })
      console.log('E2E project persistence check PASSED cleanly!')
    } finally {
      fs.rmSync(tmpProjRoot, { recursive: true, force: true })
    }

    console.log('Phase 5 Volumetric Fog visual & E2E validation completed!')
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
