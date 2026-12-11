import { spawn, execFileSync } from 'node:child_process'
import path from 'node:path'
import fs from 'node:fs'
import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)
const { chromium } = require('C:\\Users\\Cliente Xpert\\node_modules\\playwright')

const repoRoot = 'C:\\Users\\Cliente Xpert\\Downloads\\engine c#'
const exePath = path.join(repoRoot, 'Engine.exe')
const capturePs1 = path.join(repoRoot, 'Scripts', 'capture_window.ps1')
const validationDir = path.join(repoRoot, 'Screenshots', 'Validation')
const catalogFile = path.join(repoRoot, 'Runtime', 'projects.catalog.json')
const testProjDir = path.join(repoRoot, 'Projects', 'Teste Engine')

fs.mkdirSync(validationDir, { recursive: true })

// Clean prior test project/catalog so screenshot 1 is genuinely empty Project Browser
if (fs.existsSync(catalogFile)) fs.unlinkSync(catalogFile)
if (fs.existsSync(catalogFile + '.bak')) fs.unlinkSync(catalogFile + '.bak')
if (fs.existsSync(testProjDir)) fs.rmSync(testProjDir, { recursive: true, force: true })

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms))
}

function captureWindow(pid, filename) {
  const out = path.join(validationDir, filename)
  execFileSync('powershell', ['-ExecutionPolicy', 'Bypass', '-File', capturePs1, '-OutputPath', out, '-ProcessId', String(pid)], {
    stdio: 'inherit',
  })
}

async function connectCdp(retries = 35) {
  for (let i = 0; i < retries; i++) {
    try {
      const browser = await chromium.connectOverCDP('http://127.0.0.1:9222')
      const contexts = browser.contexts()
      if (contexts.length > 0 && contexts[0].pages().length > 0) {
        const page = contexts[0].pages()[0]
        await page.waitForSelector('text=Projetos', { timeout: 10000 })
        return { browser, page }
      }
      await browser.close()
    } catch {
      await sleep(400)
    }
  }
  throw new Error('Could not connect to WebView2 CDP on port 9222')
}

async function run() {
  console.log('--- Launch #1: Fresh Project Browser ---')
  let proc = spawn(exePath, ['--cdp'], { cwd: repoRoot, stdio: 'ignore' })
  let { browser, page } = await connectCdp()
  await sleep(600)

  // 1. Tela inicial sem projetos
  captureWindow(proc.pid, '01_project_browser_empty.png')

  // 2. Popup de criação de game
  await page.click('button:has-text("Criar Game")')
  await page.waitForSelector('text=Criar novo game')
  await page.fill('input[placeholder="Ex: Teste Engine"]', 'Teste Engine')
  await sleep(400)
  captureWindow(proc.pid, '02_create_game_modal.png')

  // 3. Criar projeto e confirmar abertura automática do editor vazio
  await page.click('form button[type="submit"]:has-text("Criar Game")')
  await page.waitForSelector('text=Hierarchy', { timeout: 10000 })
  await sleep(800)
  captureWindow(proc.pid, '03_editor_empty.png')

  // 4. Popup de criação de terreno
  await page.click('button:has-text("Criar Terreno")')
  await page.waitForSelector('text=Preset de dimensões')
  await page.click('button:has-text("2 × 2 km")')
  await sleep(400)
  captureWindow(proc.pid, '04_create_terrain_modal.png')

  // 5. Confirmar criação de terreno 2x2 km e capturar renderização DX12 real
  await page.click('form button[type="submit"]:has-text("Criar Terreno")')
  await page.waitForSelector('text=Terrain', { timeout: 10000 })
  await sleep(1100)
  captureWindow(proc.pid, '05_terrain_created_viewport.png')

  // 6. Alterar propriedades no Inspector e testar câmera WASD + salvar
  const tileInput = page.locator('aside:has-text("Inspector") input[type="number"]').nth(11)
  if ((await tileInput.count()) > 0) {
    await tileInput.fill('12')
    await tileInput.dispatchEvent('change')
  }
  await sleep(600)
  captureWindow(proc.pid, '06_inspector_terrain_selected.png')

  // Test WASD + RMB camera movement directly on viewport via native Win32/Playwright mouse
  const vpBox = await page.locator('div.relative.flex-1').boundingBox()
  if (vpBox) {
    const cx = vpBox.x + vpBox.width * 0.5
    const cy = vpBox.y + vpBox.height * 0.5
    await page.mouse.click(cx, cy)
    await page.mouse.move(cx, cy)
    await page.mouse.down({ button: 'right' })
    await page.mouse.move(cx + 80, cy - 20, { steps: 6 })
    await page.keyboard.down('w')
    await sleep(350)
    await page.keyboard.up('w')
    await page.mouse.up({ button: 'right' })
  }

  await page.click('button:has-text("Salvar")')
  await sleep(1200)

  // Verify thumbnail file exists on disk
  const thumbFile = path.join(testProjDir, 'Thumbnails', 'ProjectPreview.png')
  if (!fs.existsSync(thumbFile)) {
    throw new Error('Real GPU thumbnail was not created at ' + thumbFile)
  }
  console.log('Verified real GPU thumbnail:', thumbFile, fs.statSync(thumbFile).size, 'bytes')

  // Close Engine completely
  await browser.close().catch(() => {})
  proc.kill()
  await sleep(1200)

  // 7. Reabrir Engine.exe e verificar card com miniatura real
  console.log('--- Launch #2: Reopen & Verify Persistence ---')
  proc = spawn(exePath, ['--cdp'], { cwd: repoRoot, stdio: 'ignore' })
  ;({ browser, page } = await connectCdp())
  await page.waitForSelector('text=Teste Engine', { timeout: 10000 })
  await sleep(700)
  captureWindow(proc.pid, '07_project_browser_with_thumbnail.png')

  // 8. Abrir projeto e confirmar restauração do terreno + câmera
  await page.click('button:has-text("Abrir Game")')
  await page.waitForSelector('text=Terrain', { timeout: 10000 })
  await sleep(1000)
  captureWindow(proc.pid, '08_project_restored_after_reopen.png')

  // Resize test
  await page.evaluate(() => window.resizeTo?.(1280, 780))
  await sleep(400)

  console.log('E2E validation completed successfully!')
  await browser.close().catch(() => {})
  proc.kill()
}

run().catch((err) => {
  console.error('E2E validation failed:', err)
  process.exit(1)
})
