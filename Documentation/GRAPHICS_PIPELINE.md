# Pipeline Gráfico DirectX 12

## Inicialização DXGI e Seleção de GPU

1. `D3D12DeviceContext` cria `IDXGIFactory4` / `IDXGIFactory6` e enumera adaptadores via `GpuPreference.HighPerformance`.
2. Cada adaptador hardware recebe pontuação priorizando **NVIDIA (`VendorId = 0x10DE`)** e VRAM dedicada (ex.: NVIDIA GeForce GTX 1650 4 GB acima da Intel UHD integrada).
3. Cria `ID3D12Device` (Feature Level `12_0` com fallback `11_0`) e `ID3D12CommandQueue` (`Direct`).

## SwapChain e Buffering

- **Triple Buffering** (`BufferCount = 3`) com `SwapEffect.FlipDiscard` e formato `B8G8R8A8_UNorm`.
- Criado via `CreateSwapChainForComposition` para integração direta ao compositor DWM via `IDCompositionVisual`.
- Depth/Stencil Buffer `D32_Float` recriado automaticamente após `WaitForGpu()` durante redimensionamento da viewport.

## Shaders HLSL (`Shaders/`)

- `TerrainChecker.hlsl` (`vs_5_0` / `ps_5_0`):
  - Matrizes `row_major float4x4` em `cbuffer FrameConstants (b0)` e `TerrainMaterialConstants (b1)`.
  - Quadriculado procedural em coordenadas de mundo (`WorldPos.xz / gTileSizeMeters`) com filtragem analítica via `ddx`/`ddy` (anti-aliasing sem texturas externas).
  - Linhas secundárias e principais configuráveis por `gLineIntensity`, iluminação direcional solar + ambiente hemisférico e neblina atmosférica sutil de profundidade.
- `ReferenceGrid.hlsl` (`vs_5_0` / `ps_5_0`):
  - Grid de referência no plano `Y = 0` com eixos `X` (vermelho) e `Z` (azul) e atenuação radial por distância.

## Captura Real de Miniatura (GPU Readback)

1. Ao salvar ou criar terreno, `D3D12ThumbnailCapture` solicita `GetCopyableFootprints` do back buffer atual.
2. Copia o frame renderizado da viewport (`CopyTextureRegion`) para um recurso `D3D12_HEAP_TYPE_READBACK`.
3. Sincroniza via `ID3D12Fence`, reamostra para `640 × 360` com filtragem bicúbica e grava atomicamente em `Thumbnails/ProjectPreview.png`.
4. Como o SwapChain já possui exatamente as dimensões da área da viewport, a miniatura captura **apenas a cena 3D**, sem UI.
