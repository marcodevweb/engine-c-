import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const outDir = path.join(repoRoot, 'Screenshots', 'LightingPhase2')

fs.mkdirSync(outDir, { recursive: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, filename) {
  const out = path.join(outDir, filename)
  execFileSync('powershell', ['-ExecutionPolicy', 'Bypass', '-File', capturePs1, '-OutputPath', out, '-ProcessId', String(pid)], {
    stdio: 'inherit',
  })
}

async function connectCdp(retries = 40) {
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
        const id = 'val-' + Math.random().toString(36).slice(2)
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
        setTimeout(() => reject(new Error('Timeout ' + type)), 15000)
      })
    },
    { type, payload },
  )
}

async function run() {
  const proc = spawn(exePath, ['--cdp', '--validation-scene'], { cwd: repoRoot, stdio: 'ignore' })
  const { browser, page } = await connectCdp()
  await sleep(1400)

  // 04. Terreno + Cena de Validação Iluminada (visão padrão)
  captureWindow(proc.pid, '04_terreno_iluminado.png')

  // 13. Inspetor do Sol (já selecionado na Cena de Validação)
  captureWindow(proc.pid, '13_inspetor_sol.png')

  // 12. Inspetor de Atmosfera do Céu
  await page.click('text=Atmosfera do Céu')
  await sleep(500)
  captureWindow(proc.pid, '12_inspetor_atmosfera.png')

  // 09. Cascatas de Sombra (Debug View)
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'shadowCascades')
  await sleep(600)
  captureWindow(proc.pid, '09_cascatas_sombra.png')

  // Voltar para Iluminado
  await page.selectOption('select[aria-label="Modo de Visualização"]', 'lit')
  await sleep(500)

  // 07a vs 07b: AO Off vs GTAO
  await page.click('text=Luz do Céu')
  await sleep(300)
  const aoSelect = page.locator('aside select').nth(1)
  await aoSelect.selectOption('off')
  await sleep(500)
  captureWindow(proc.pid, '07a_sem_ao.png')

  await aoSelect.selectOption('gtao')
  await sleep(500)
  captureWindow(proc.pid, '07b_com_gtao.png')

  // 08a vs 08b: GI Off vs Híbrido
  const giSelect = page.locator('aside select').nth(0)
  await giSelect.selectOption('off')
  await sleep(500)
  captureWindow(proc.pid, '08a_sem_gi.png')

  await giSelect.selectOption('hybrid')
  await sleep(500)
  captureWindow(proc.pid, '08b_com_gi_hibrido.png')

  // Executar Bake real via Bridge (256x256, 16 amostras/texel, 2 rebotes)
  await callBridge(page, 'lighting.bakeStart', {
    lightmapResolution: 256,
    texelsPerMeter: 4,
    samplesPerTexel: 16,
    bounceCount: 2,
    maxRayDistance: 120,
    denoising: true,
  })
  await sleep(3000)

  // 10. Baked Lighting
  await page.locator('aside').first().locator('text=Sol').click()
  await sleep(400)
  const inspector = page.locator('aside').nth(1)
  const lightingModeSel = inspector.locator('select').nth(0)
  await lightingModeSel.selectOption('baked')
  await sleep(700)
  captureWindow(proc.pid, '10_baked_lighting.png')

  // 11. Mixed Lighting
  await lightingModeSel.selectOption('mixed')
  await sleep(700)
  captureWindow(proc.pid, '11_mixed_lighting.png')

  // Voltar para Realtime
  await lightingModeSel.selectOption('realtime')
  await sleep(400)

  // 05. Sombras Próximas (focar perto da Cornell Box / colunas)
  await callBridge(page, 'camera.setPose', { position: { x: -4.5, y: 3.2, z: 10.5 }, yaw: -85, pitch: -16 })
  await sleep(700)
  captureWindow(proc.pid, '05_sombras_proximas.png')

  // 06. Sombras Distantes
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 24, z: 48 }, yaw: -90, pitch: -18 })
  await sleep(700)
  captureWindow(proc.pid, '06_sombras_distantes.png')

  // 01, 02, 03: Céu Horizonte, Zênite, Disco Solar
  const sunElevInput = inspector.locator('input[type="number"]').nth(0)
  await sunElevInput.fill('14')
  await sunElevInput.dispatchEvent('change')
  const sunAzInput = inspector.locator('input[type="number"]').nth(1)
  await sunAzInput.fill('180')
  await sunAzInput.dispatchEvent('change')
  await sleep(600)

  // 01. Céu olhando para o horizonte
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 12, z: 60 }, yaw: -45, pitch: 4 })
  await sleep(700)
  captureWindow(proc.pid, '01_ceu_horizonte.png')

  // 03. Disco solar visível (olhando diretamente para azimute 180 -> -Z, elevação 14°)
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 14, z: 60 }, yaw: -90, pitch: 13 })
  await sleep(700)
  captureWindow(proc.pid, '03_disco_solar.png')

  // 02. Céu olhando para o zênite
  await sunElevInput.fill('58')
  await sunElevInput.dispatchEvent('change')
  await callBridge(page, 'camera.setPose', { position: { x: 0, y: 14, z: 60 }, yaw: -90, pitch: 68 })
  await sleep(700)
  captureWindow(proc.pid, '02_ceu_zenite.png')

  // 14. Janela Configurações de Iluminação
  await page.click('button:has-text("Ambiente")')
  await sleep(250)
  await page.click('text=Configurações de Iluminação...')
  await sleep(500)
  captureWindow(proc.pid, '14_configuracoes_iluminacao.png')

  console.log('Phase 2 visual validation completed!')
  await browser.close().catch(() => {})
  proc.kill()
}

run().catch((err) => {
  console.error('Phase 2 validation failed:', err)
  process.exit(1)
})
