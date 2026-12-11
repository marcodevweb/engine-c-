# Arquitetura do Sistema — Engine C#

## Princípio de Separação

A engine separa estritamente o **motor gráfico/domínio em C#** da **interface de usuário em React/TypeScript**:

- **C# (.NET 8)** é a fonte única de verdade para GPU DirectX 12, câmera, input, geração de terreno, cena, entidades, projeto, serialização atômica, autosave, Content Browser e captura de miniatura.
- **React + TypeScript + Zustand** é responsável exclusivamente pela camada visual do editor, enviando comandos tipados via bridge JSON e exibindo telemetria enviada pela engine.

## Estrutura de Módulos (`src/`)

| Módulo | Responsabilidade |
|---|---|
| `Engine.Core` | Versionamento, resolução de caminhos (`EnginePaths`) e logging estruturado (`EngineLogger`). |
| `Engine.Mathematics` | Sistema de coordenadas Right-Handed Y-Up (1 unidade = 1 metro) e matrizes DX12. |
| `Engine.Graphics` | Contratos independentes de API (`IViewportRenderer`, `MeshData`, `RenderTelemetry`, `TerrainMaterialParams`). |
| `Engine.Graphics.D3D12` | Dispositivo DX12 com seleção preferencial NVIDIA, SwapChain para composição, buffers, shaders HLSL, render loop e readback PNG. |
| `Engine.Scene` | Modelo de cena (`SceneDocument`, `SceneEntity`, `TransformData`, `TerrainComponentData`, `SceneCameraState`). |
| `Engine.Terrain` | Validação, estimativa de memória/triângulos e geração de malhas planas em metros (`TerrainGenerator`). |
| `Engine.Input` | Estado de teclado/mouse (`InputState`) e controlador de câmera livre (`EditorCameraController`). |
| `Engine.Assets` | Listagem e `FileSystemWatcher` para a pasta `Assets/` do projeto (`ContentBrowserService`). |
| `Engine.Serialization` | Escrita atômica (`.tmp` + `.bak`), serialização JSON tipada e recuperação de autosaves. |
| `Engine.ProjectSystem` | Catálogo de recentes, validação estrita de pastas/nomes e ciclo de vida `.engineproject`. |
| `Engine.Editor.Bridge` | Protocolo JSON bidirecional e orquestrador `EditorEngineController`. |
| `Engine.Editor` | Aplicativo nativo WinForms x64, árvore visual **DirectComposition** (DX12 abaixo, WebView2 transparente acima), roteamento de input e `BenchmarkRunner`. |
| `EditorFrontend` | Aplicação React 19 + TypeScript + Tailwind + Zustand + Radix UI + Motion. |

## Composição Nativa Sem Airspace

Em vez de um `HWND` filho (que causaria problemas de z-order/airspace sobre menus e modais), `Engine.Editor` utiliza:
1. `IDXGIFactory4.CreateSwapChainForComposition` para o back buffer DirectX 12.
2. `IDCompositionDevice` + árvore visual com `viewportVisual` (inferior, recortado para a área central da viewport) e `webviewVisual` (superior, com `DefaultBackgroundColor = Color.Transparent`).
3. `CoreWebView2CompositionController` encaminhando mouse, cursor e foco de forma unificada.
