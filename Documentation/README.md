# Engine C# — Fase 1

Motor gráfico nativo para Windows escrito em **C# (.NET 8)** com renderização **DirectX 12** (`Vortice.Windows`) e interface de editor profissional em **React + TypeScript** hospedada sobre **WebView2 + DirectComposition**.

## Como executar

- Dê um duplo clique em `Engine.exe` na raiz do diretório, ou
- Execute `Iniciar Engine.bat`.

Não é necessário iniciar servidores Vite/npm ou abrir navegador manualmente.

## Requisitos do sistema

- Windows 10/11 x64
- .NET 8 Desktop Runtime (`Microsoft.WindowsDesktop.App 8.x`)
- Microsoft Edge WebView2 Runtime
- GPU compatível com DirectX 12 (Feature Level 11_0+; GPU NVIDIA dedicada selecionada com prioridade)

## Fluxo básico de uso

1. **Project Browser**: Visualize projetos recentes ou clique em **+ Criar Game** para escolher nome e pasta no computador.
2. **Editor Principal**: Após criar ou abrir um projeto, utilize **+ Criar Terreno** na viewport para gerar uma malha 3D real em metros com material quadriculado procedural.
3. **Navegação na Viewport**:
   - `Botão direito + Mouse`: rotacionar visão (free look)
   - `W / A / S / D`: mover câmera
   - `Q / E`: descer / subir
   - `Shift` / `Ctrl`: aumentar / diminuir velocidade
   - `Scroll`: ajustar velocidade base da câmera
   - `Alt + Botão esquerdo`: orbitar entidade selecionada
   - `Botão central`: pan lateral/vertical
   - `F`: enquadrar entidade selecionada
   - `Ctrl + S`: salvar manualmente (além de autosave contínuo)

## Scripts disponíveis em `Scripts/`

- `build.ps1`: compila o frontend React e a solução `.sln` em Release x64.
- `publish.ps1`: gera os binários de produção e publica `Engine.exe` na raiz.
- `test.ps1`: executa a suíte de testes xUnit em `Tests/Engine.Tests`.
- `benchmark.ps1`: executa benchmark real DirectX 12 (`Engine.exe --benchmark`) e salva resultados em `Benchmarks/benchmark_results.json`.
- `clean.ps1`: limpa pastas temporárias `bin/`, `obj/` e staging.
