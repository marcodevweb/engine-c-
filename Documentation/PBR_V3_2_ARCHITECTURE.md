# Universal PBR V3.2 — Arquitetura do Pipeline de Materiais

## 1. Visão Geral em Camadas
A arquitetura V3.2 separa explicitamente identificação física do material, síntese derivada versionada, upload/streaming GPU em DirectX 12, composição multi-camada em HLSL, controles reativos do editor e telemetria real em `4096×4096`:

1. **Classificação e Perfis Físicos (`src/Engine.Assets/PbrMaterialProfiles.cs`)**
   - `PbrMaterialClassifier` cobre `15+` categorias (`Soil`, `Sand`, `Gravel`, `Rock`, `Grass`, `Mud`, `Asphalt`, `Concrete`, `Brick`, `Wood`, `Metal`, `Glass`, `Ceramic`, `Fabric`, `Plastic` + especializações).
   - Cada categoria define `PhysicalScaleMeters`, `MesoScaleMeters`, `MacroScaleMeters`, `MultiLayerDefaultStrength`, `HeightBlendDefaultStrength`, `AntiTilingQuality`, `PreserveUvOrientation` e `IsGeological`.
   - Materiais direcionais/UV autorais (`Wood`, `Brick`, `Asphalt`, `Ceramic`, `Fabric`, `Glass`) mantêm `PreserveUvOrientation = true` e `RandomRotation = false`.
   - `PbrMaterialDocumentMigration.CurrentSchemaVersion = 4` migra documentos antigos de forma idempotente preservando ajustes manuais existentes.

2. **Síntese Multiescala Correlacionada (`src/Engine.Assets/PbrMaterialSynthesis.cs`)**
   - **Microescala**: preservação integral dos mapas originais `4K` (`BaseColor`, `NormalDX`, `Roughness`, `AmbientOcclusion`, `Height`).
   - **Mesoescala (`MesoModulation.png`, `MesoNormal.png`)**: `PeriodicFbm` + `PeriodicRidgedFbm` com *domain warping* contínuo geram bolsas de concentração de cascalho (`gravelConcentration`) e canais de sedimentos compactados (`sedimentMask`), correlacionando canais `R` (modulação de albedo), `G` (delta de rugosidade), `B` (altura/máscara de cascalho) e gradiente normal contínuo sem costuras nas bordas (`Mod(x ± 1, 512)`).
   - **Macroescala (`RegionalModulation.png`, `MacroModulation.png`)**: distribuição contínua em espaço do mundo para zonas de sedimento, solo compactado e afloramento rochoso.
   - **Proveniência explícita (`MapProvenance`)**: diferencia `"original_4k"` / `"original_source"`, `"derived_from_source_height_and_synthesis"` e `"procedural_geological_synthesis"` (ou `"procedural_directional_wear"` / `"procedural_subtle_variation"`).

3. **Processamento e Cache Versionado (`src/Engine.Assets/PbrMaterialProcessing.cs` & `AssetStoreService.cs`)**
   - Identifica `NormalDX` vs `NormalGL`, atribui espaços de cor (`BaseColor`/`Emissive` em `sRGB`; mapas de dados em `Linear`), chaveia cache por `ProcessingVersion = 2` + categoria + SHA-256 dos mapas fonte e expõe `ReprocessInstalledMaterial(...)`.

4. **Camadas PBR e Amostragem Compartilhada (`Shaders/PbrMaterialSampling.hlsli`, `PbrStochasticSampling.hlsli`, `PbrLit.hlsl`)**
   - `SampleHexStochasticPBR_Quality` implementa níveis `0` (Desligado), `1` (Rápido 2-tap), `2` (Equilibrado 3-tap) e `3` (Alto Contraste com restauração de variância ±2,65σ) mantendo derivadas `SampleGrad` consistentes para todos os mapas.
   - Composição multi-camada geológica combina `Ground079S` primário com camadas físicas de **Cascalho**, **Sedimentos / Terra Fina** e **Rocha / Afloramento Mineral** (projeção triplanar independente e paletas/rugosidades próprias) usando `HeightBlendWeight`, inclinação (`1 - N.y`), altitude normalizada (`gTerrainHeightRange`), curvatura/crista (`WorldRidgedFbm`) e peso de pintura manual.
   - `SamplePbrSurfaceStandard` permite reutilização do caminho PBR em objetos 3D via `LitObjectCB.gUseSharedPbrMaterial` mantendo UVs autorais.

5. **DirectX 12 e Bridge/UI (`D3D12GpuResources.cs`, `D3D12Renderer.cs`, `TerrainEditorController.cs`, `TerrainLandscapeInspector.tsx`)**
   - `LitFrameCbData` expandido para `1280` bytes (alinhamento múltiplo de `256` validado por `PbrConstantBufferLayoutTests`) e `LitObjectCbData` (`256` bytes) com `UseSharedPbrMaterial`.
   - `TerrainEditorController` persiste alterações de tuning e presets (`Realistic`, `Ultra`, `High`, `Medium`, `GTX 1650 Optimized`) atomicamente no arquivo `*.material.json`.
