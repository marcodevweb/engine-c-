# Universal PBR V3.4 — Frame Pacing e Estabilidade com VSync

## Correções Implementadas
1. **`D3D12SwapChain.cs`**:
   - Criação da *swap chain* com `SwapChainFlags.FrameLatencyWaitableObject`.
   - `MaximumFrameLatency = 2`.
   - `WaitForNextFrameReady()` aguardado antes da gravação do frame quando VSync está ativo, com `CloseHandle` adequado no `Dispose`.
2. **`D3D12Renderer.cs`**:
   - Reutilização de `_frameStagingScratch` eliminando alocações por frame no caminho de renderização.
   - `Environment.WorkingSet` e *throttle* em `QueryLocalVramUsageMb` para evitar *stalls* de telemetria.

## Resultados Medidos (GTX 1650, `VSync_FramePacing_MultiLayer`, 1.000 frames × 3 repetições)
- **1280×720 (2×2 km)**: `60,20 FPS` médio (mediana), `1% Low: 52,76 FPS`, `FrameTime: 16,610 ms`, `P95: 17,750 ms`, `P99: 18,324 ms`.
- **1280×720 (4×4 km)**: `59,46 FPS` médio (mediana), `FrameTime: 16,817 ms`.
- **1920×1080 (2×2 km)**: `38,79 FPS` médio (mediana), `FrameTime: 25,782 ms` (limitado por *fill-rate* em 1080p na GTX 1650).
- **1920×1080 (4×4 km)**: `40,67 FPS` médio (mediana), `FrameTime: 24,586 ms`.
