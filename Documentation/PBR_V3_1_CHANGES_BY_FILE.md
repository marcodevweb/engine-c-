# Universal PBR V3.1 — Mudanças por Arquivo

Lista de arquivos modificados/criados na auditoria direcionada V3.1 (em relação ao checkpoint `4ce79c00194588cb050a3302eabec53c3dbb8626`):

## 1. Geometria de Terreno e Cobertura
- **[TerrainChunk.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainChunk.cs)**
  - Corrigidas as 4 flags `flipWinding` das skirts internas em `BuildMesh` para alinhar as normais geométricas ao sentido CCW voltado para fora (`CullMode.Back`, `FrontCounterClockwise = true`):
    - `StartZ > 0`: `true`
    - `EndZ < res - 1`: `false`
    - `StartX > 0`: `false`
    - `EndX < res - 1`: `true`
  - Atenuado o `skirtDrop` nos cantos adjacentes às bordas externas do terreno para `0.05f`, preservando a contagem de triângulos (`8448` nos chunks de canto) sem agulhas na silhueta inferior.
- **[TerrainCoverageAuditTests.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Tests/Engine.Tests/TerrainCoverageAuditTests.cs)** *(novo)*
  - Suíte com `3` testes unitários validando índices `< vertices.Count`, ausência de triângulos degenerados, coincidência exata de coordenadas nas fronteiras em LOD igual e orientação externa RH-CCW das normais das skirts.

## 2. Shaders HLSL (`Shaders/`)
- **[PbrMaterialSampling.hlsli](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Shaders/PbrMaterialSampling.hlsli)**
  - Separadas as funções `BlendSurfaceCrossfade(a, b, w)` (interpolação de superfícies distintas) e `ComposeDetailNormal(baseNormalTS, detailNormalTS, strength)` (composição RNM em espaço tangente para normais de detalhe), mantendo `BlendPbrSurface` como alias de compatibilidade.
- **[PbrLit.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Shaders/PbrLit.hlsl)**
  - Movido o cálculo de `terrainMicroUv` e suas derivadas `ddx`/`ddy` para antes dos ramos divergentes por material.
  - Movida a variância de normal em screen-space (`ddx(N)`, `ddy(N)`) para fora dos ramos condicionais após o blending.
  - Consultadas as dimensões reais de `gLayer1MesoNormal` (`GetDimensions`) para calcular `mesoFootprintLod` próprio e atenuar a normal de mesoescala via `gLayer1MesoNormalMaxDist` e `ComposeDetailNormal`.
  - Ligados os campos do CBV `gLayer1MesoAlbedoAmplitude`, `gLayer1RegionalAlbedoAmplitude` e `gLayer1MesoNormalMaxDist`.
  - Adicionados os modos de debug `110` (`Coverage`), `111` (`MaterialPhysicalAlbedo`), `112` (`MaterialMesoFactor`), `113` (`MaterialRegionalFactor`), `114` (`MaterialMacroFactor`) e `115` (`DepthLinearized`).
  - Validado com `fxc.exe /T ps_5_0 /E PSMain /O3 /I "Shaders" /nologo "Shaders\PbrLit.hlsl"` (`exit 0`, `4929 instruction slots`).

## 3. Pipeline de Materiais, Renderer DirectX 12 e Bridge
- **[AssetStoreModels.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Assets/AssetStoreModels.cs)**, **[PbrMaterialSynthesis.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Assets/PbrMaterialSynthesis.cs)** e **[PbrMaterialProcessing.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Assets/PbrMaterialProcessing.cs)**
  - Adicionado metadado `Provenance = "procedural_approximation"` em `PbrMaterialDerivedMetadata`.
  - Adicionados parâmetros `MesoNormalMaxDistanceMeters` (`160f`), `MesoAlbedoAmplitude` (`0.14f`) e `RegionalAlbedoAmplitude` (`0.11f`) em `PbrMaterialTuning`.
- **[RenderTypes.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics/RenderTypes.cs)**
  - Adicionados valores `Coverage` (`110`), `MaterialPhysicalAlbedo` (`111`), `MaterialMesoFactor` (`112`), `MaterialRegionalFactor` (`113`), `MaterialMacroFactor` (`114`) e `DepthLinearized` (`115`) em `DebugViewMode`.
  - Adicionadas propriedades `Layer1MesoNormalMaxDist`, `Layer1MesoAlbedoAmplitude` e `Layer1RegionalAlbedoAmplitude` em `RenderSettings`.
- **[D3D12GpuResources.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics.D3D12/D3D12GpuResources.cs)** e **[PbrConstantBufferLayoutTests.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Tests/Engine.Tests/PbrConstantBufferLayoutTests.cs)**
  - Substituídos `_padPhase2A`, `_padPhase2B` e `_padMaterialStats` (`948`, `952`, `956`) pelos campos `Layer1MesoAlbedoAmplitude`, `Layer1RegionalAlbedoAmplitude` e `Layer1MesoNormalMaxDist` dentro de `LitFrameCbData` (`1024 B`, `Layer1MaterialMeanBaseColor` mantido em `960`), com validação explícita de `Marshal.OffsetOf` em teste unitário.
- **[D3D12Renderer.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics.D3D12/D3D12Renderer.cs)**
  - Implementado alvo offscreen `_offscreenCaptureColor` (RTV slot 4) em `EnsureOffscreenCaptureTarget` para capturas `1920x1080` sem redimensionar o `_swapChain` da UI (`swapChainWidth: 702`, `swapChainHeight: 494`).
  - Implementada exportação de metadados `.meta.json` via `TryWriteCaptureMetadata` para cada PNG capturado.
  - Sincronizados os parâmetros de banda/meso normal no CBV do frame.
- **[TerrainEditorController.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor.Bridge/TerrainEditorController.cs)**
  - Integrado sincronismo dos controles de banda meso/regional e distância máxima de meso normal entre frontend e `RenderSettings`.
- **[MainForm.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor/MainForm.cs)**
  - Adicionados os modos `Coverage`, `DepthLinearized`, `MaterialPhysicalAlbedo`, `MaterialMesoFactor`, `MaterialRegionalFactor` e `MaterialMacroFactor` à automação `CaptureMaterialDistanceSeriesAsync`.

## 4. Interface do Editor (`EditorFrontend/`)
- **[TerrainLandscapeInspector.tsx](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/components/TerrainLandscapeInspector.tsx)**
  - Adicionados sliders conectados para `Distância Máx. Meso Normal (m)`, `Amplitude Banda Meso` e `Amplitude Banda Regional`, validados com `npx tsc --noEmit -p .` (`exit 0`).

## 5. Artefatos de Validação e Comparação
- `Screenshots/UniversalPBR/V3_1/{Before,After,Debug,Debug100m,DebugAerial,DebugFar,MipmapDiagnostics,Aerial,TechniqueComparison,Comparisons,Performance}/`
- `Documentation/PBR_V3_1_*.md`
