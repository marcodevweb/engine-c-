# Universal PBR V3.4 — Limitações Remanescentes

1. **D3D12 Debug Layer (`StaticDescriptorInvalidDescriptorChange`)**:
   - Durante a captura `22_Full_Atmosphere_1920x1080.png` com `ENGINE_DX12_DEBUG=1`, a `D3D12InfoQueue` registrou `Execution/StaticDescriptorInvalidDescriptorChange` em `ID3D12Device::CreateShaderResourceView` porque um descritor vinculado como `STATIC` ainda estava em execução na `MainGraphicsQueue`.
2. **Desempenho em 1080p com Cena Completa na GTX 1650**:
   - Em 1920×1080 (`D_FullScene_Atmo_Clouds_Fog` 2×2 km), a média é `22,93 FPS` (43,617 ms) devido ao *fill-rate* da GTX 1650 4 GB; para 60 FPS constantes recomenda-se 1280×720 (`58,09 FPS` / `60,20 FPS` com VSync) ou preset `GTX 1650 Otimizado`.
3. **DebugView `Debug_Layer0Weight`**:
   - Na cena onde `gLayerCount == 0` ou `Layer 0` tem peso nulo, a máscara de diagnóstico exibe preto sólido.
