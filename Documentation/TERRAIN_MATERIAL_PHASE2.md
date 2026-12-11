# Fase 2 — Refinamento Fotorrealista do Material de Terreno (Terra / Ground079S)

## 1. Visão Geral e Objetivo

A Fase 2 do sistema de materiais PBR de terreno eleva o realismo em média e longa distância, elimina o reflexo especular excessivo ("solo molhado") observado em ângulos rasantes, corrige a iluminação indireta das sombras e reduz o consumo de VRAM na **NVIDIA GeForce GTX 1650 (3935 MB)** mantendo a resolução original **4K (4096×4096, 13 mipmaps)** da textura `Terra` (`Ground079S`).

Todas as melhorias preservam integralmente o editor React + TypeScript, Asset Store, pintura por weight maps, escultura, Undo/Redo, autosave, atmosfera física, sol, nuvens volumétricas, névoa volumétrica, God Rays, CSM, GTAO/SSAO e pós-processamento HDR.

## 2. Principais Implementações da Fase 2

### 2.1 Compressão BC5_UNorm para Normal Maps 4K + Cache Persistente
- Implementado compressor nativo em C# em `src/Engine.Graphics/Bc5BlockEncoder.cs` (`Bc5BlockEncoder.CompressRgbaToBc5`), armazenando apenas os canais `X` e `Y` em blocos 4×4 de 16 bytes (dois blocos BC4 de 8 bytes).
- Em `src/Engine.Graphics.D3D12/D3D12TerrainMaterialResources.cs` (`UploadNormalBc5WithCache`), os 13 níveis de mipmap de `NormalDX` são renormalizados em CPU (mantendo comprimentos médios para filtragem Toksvig de roughness), comprimidos em `Format.BC5_UNorm` e gravados em cache persistente em `AssetStore/Cache/Compressed/*.bc5cache`.
- Em `Shaders/PbrLit.hlsl`, `DecodeBc5Normal` reconstrói o componente `Z` no espaço tangente com precisão (`z = sqrt(saturate(1.0f - dot(xy, xy)))`).
- **Redução medida de VRAM das texturas do terreno**: de **`269.484.028` bytes (~257,0 MiB)** na Fase 1 para **`202.375.192` bytes (~193,0 MiB)** na Fase 2 (`-67.108.836` bytes / ~64 MiB economizados no `NormalDX` 4096×4096 com 13 mips).

### 2.2 Correção do Reflexo Especular ("Solo Molhado")
- Remapeamento físico da faixa do `Roughness.png` (`min = 0,388`, `max = 0,816`, `avg = 0,518`) para `[gLayer1RoughnessMin .. gLayer1RoughnessMax]` (`0,68 .. 0,95` padrão para terra seca), preservando a variação original do mapa.
- Specular Anti-Aliasing via variância das normais em screen-space (`ddx(worldLayerN)` e `ddy(worldLayerN)`).
- Calibração dielétrica `F0 = 0.08 * gLayer1SpecularStrength` aplicada ao solo pintado e convolução da reflexão IBL (`gSkyViewLUT`) pela rugosidade (`roughness^2`) no caminho `PbrLit.hlsl`.
- Detalhes completos em [TERRAIN_SPECULAR_DIAGNOSTICS.md](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Documentation/TERRAIN_SPECULAR_DIAGNOSTICS.md).

### 2.3 Macro Material Hierárquico, Terrain Material Synthesis e Macro Normal Mapping
- Síntese procedural world-space em três escalas (`3–15 m`, `15–60 m`, `60–250 m`) via `EvaluateMacroMaterialSynthesis` em `Shaders/PbrLit.hlsl`, combinando FBM com domain warping, Ridged FBM, Cellular Noise 2D e máscaras de declive, altitude, sedimentos e erosão.
- Macro Normal Mapping com derivadas analíticas (`TerrainValueNoise2DGrad` e `WorldFbmGrad2`) + rotações não-ortogonais combinadas via Reoriented Normal Mapping (`BlendRNM`), evitando blocos geométricos em vista aérea e de média/longa distância.
- Detalhes completos em [MACRO_MATERIAL_SYSTEM.md](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Documentation/MACRO_MATERIAL_SYSTEM.md).

### 2.4 Terrain Material LOD 2.0
- Classificação contínua `matLod` em `[0, 4]` considerando distância da câmera, ângulo rasante (`NdotV`), magnitude das derivadas projetadas (`ddx`/`ddy`) e `gLayer1MaterialLodBias`, com corte progressivo de POM, Micro Scale, Hex Stochastic 3-tap e Triplanar em longas distâncias.
- Detalhes completos em [TERRAIN_MATERIAL_LOD_V2.md](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Documentation/TERRAIN_MATERIAL_LOD_V2.md).

### 2.5 Cena Exclusiva de Validação de Materiais PBR e Correção de Culling/Iluminação
- Criado o modo `--material-validation` / `OpenMaterialValidationScene()` em `src/Engine.Editor.Bridge/EditorEngineController.cs`: remove primitivos (`EntityKind.Primitive`) como a Caixa de Cornell, colunas e esferas do centro `(0,0,0)`, gera relevo geológico suave 2×2 km e aplica o material `Terra` 4K em todo o terreno.
- Corrigido o desaparecimento de chunks em `1000 m` atualizando `SetCameraPose` com `SyncRenderablesLocked()` e expandindo a margem de frustum culling em `src/Engine.Terrain/TerrainChunk.cs` (`-32.0f`).
- Corrigida a iluminação indireta excessivamente escura em `Shaders/AtmosphereLuts.hlsl` (`CS_SkyIrradianceSH`) adicionando albedo de rebote terrestre no hemisfério inferior.
- Detalhes em [TERRAIN_LIGHTING_DIAGNOSTICS.md](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Documentation/TERRAIN_LIGHTING_DIAGNOSTICS.md).

## 3. Controles Expostos no Inspector (React)

Em `src/EditorFrontend/src/components/TerrainLandscapeInspector.tsx`, sincronizados com o constant buffer `LitFrameCB` (alinhado a 1024 bytes em `src/Engine.Graphics.D3D12/D3D12GpuResources.cs`):

1. `macroMaterialStrength` — Força do Macro Material (`0.00 .. 1.20`)
2. `macroColorContrast` — Contraste Cor Macro (`0.50 .. 2.00`)
3. `macroNormalStrength` — Macro Normal Mapping (`0.00 .. 1.50`)
4. `sedimentVariation` — Variação de Sedimentos (`0.00 .. 1.20`)
5. `erosionVariation` — Variação de Erosão/Drenagem (`0.00 .. 1.20`)
6. `mediumDetailStrength` — Força de Detalhe Médio (`0.00 .. 1.20`)
7. `distanceContrastPreservation` — Preservação Contraste Distância (`0.00 .. 1.20`)
8. `roughnessMin` — Roughness Mínimo (Remap) (`0.10 .. 0.95`)
9. `roughnessMax` — Roughness Máximo (Remap) (`0.20 .. 1.00`)
10. `specularStrength` — Força Especular (Dielétrico) (`0.00 .. 1.00`)
11. `normalVarianceStrength` — Variância Normal (Specular AA) (`0.00 .. 1.50`)
12. `materialLodBias` — Viés de LOD do Material (`-2.0 .. +2.0`)

## 4. Verificação Automatizada e Visual

- Compilação HLSL via `fxc.exe /T ps_5_0 /E PSMain /O3`: `exit=0`, aproximadamente `3891` instruction slots.
- Suíte de testes (`dotnet test "Engine.sln" -c Release -m:1`): **50 aprovados, 0 falhas** (incluindo `Bc5BlockEncoder_Compresses4x4Blocks_To4xSmallerThanRgba8`).
- Capturas visuais comparativas (`Before/`, `After/`, `Distances/`, `Angles/`, `DebugViews/`, `LightingCornell/`, `Performance/`) salvas em `Screenshots/TerrainMaterialPhase2/`.
