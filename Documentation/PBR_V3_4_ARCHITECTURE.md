# Universal PBR V3.4 — Arquitetura

## Visão Geral
A versão **Universal PBR V3.4** evolui o sistema de materiais da engine de um modelo baseado em camada única (`Ground079S 4K` + variação estatística) para uma arquitetura física multicamada em espaço de mundo (`world-space`), com distribuição geológica, *height blending*, composição de normais em *world-space*, gerenciamento explícito de VRAM para GTX 1650 (4 GB) e *frame pacing* determinístico com VSync.

## Pilares Arquiteturais
1. **Camadas PBR Independentes (`Engine.Terrain`)**:
   - `TerrainMaterialLayer`: definição de camada com identidade, referências PBR, escala física (m), pesos manuais/automáticos, *height blend*, faixa de altitude/inclinação, curvatura, anti-tiling e triplanar.
   - `TerrainMaterialLayerStack`: pilha ordenada (até 5 camadas ativas: 1 base `t10..t15` + 4 secundárias `t21..t32`) com serialização *sidecar* (`terrain_layers.json`) e migração automática de projetos legados.
   - `TerrainMaterialBlendSettings`: parâmetros globais de transição, contraste de altura e *culling* (`MinLayerContribution`).
   - `TerrainMaterialDistribution`: cálculo de mapa de curvatura em CPU/GPU a partir do heightmap.

2. **Pipeline D3D12 & Recursos GPU (`Engine.Graphics.D3D12`)**:
   - `D3D12TerrainMultiLayerPool`: pool dedicado nos slots `512..524` do heap principal (`DescriptorCount = 576`), com limite de 2K para camadas secundárias, cache BC5 e *fallbacks* 1×1.
   - `TerrainLayersCbData` (`b3`, 512 bytes): parâmetros de distribuição e mistura por camada enviados ao `PbrLit.hlsl`.
   - `D3D12ObjectMaterialLibrary`: biblioteca de materiais para objetos 3D com deduplicação por *fingerprint* e rastreamento de VRAM.
   - `D3D12SwapChain`: `SwapChainFlags.FrameLatencyWaitableObject`, `MaximumFrameLatency = 2` e `WaitForNextFrameReady()`.

3. **Shaders HLSL (`Shaders/`)**:
   - `TerrainMaterialDistribution.hlsli`: distribuição geológica determinística em *world-space* (altitude, inclinação, curvatura, FBM/Ridged/Cellular/Domain Warping).
   - `PbrMaterialSampling.hlsli`: `ComputeHeightBlendWeights4/5`, `BlendWorldNormalsNormalized` e `ComputeSpecularOcclusion`.
   - `PbrStochasticSampling.hlsli`: `SampleLayerHexStochasticPBR` com derivadas uniformes por quad.
   - `PbrLit.hlsl`: integração de `b3` e `t21..t33`, *culling* de camadas abaixo de `gMinLayerContribution` e DebugViews `117..129`.
