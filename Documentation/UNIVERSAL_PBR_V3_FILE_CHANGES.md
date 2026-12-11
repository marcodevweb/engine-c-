# Universal PBR V3 — changed files

## Source changes

- `src/Engine.Assets/AssetStoreModels.cs` — PBR statistics and derived-map metadata.
- `src/Engine.Assets/PbrMaterialAnalyzer.cs` — source map statistics and hashes.
- `src/Engine.Assets/PbrMaterialProcessing.cs` — idempotent processing/cache for installed materials.
- `src/Engine.Assets/PbrMaterialSynthesis.cs` — deterministic periodic, neutral derived material maps.
- `src/Engine.Assets/PbrMaterialProfiles.cs` — material-category profiles and per-category tuning.
- `src/Engine.Assets/AssetStoreService.cs` — invokes material analysis/derived-map processing on installation.
- `src/Engine.Editor.Bridge/TerrainEditorController.cs` — processes already installed materials and supplies derived maps/statistics to terrain rendering.
- `src/Engine.Graphics/RenderTypes.cs` and `IViewportRenderer.cs` — material state, diagnostics, and texture upload parameters.
- `src/Engine.Graphics/PbrNormalMipChain.cs` — normal mip filtering and odd-size coverage handling.
- `src/Engine.Graphics.D3D12/D3D12GpuResources.cs` — explicit material constant-buffer layout and padding.
- `src/Engine.Graphics.D3D12/D3D12TerrainMaterialResources.cs` — map upload, packing, mip generation, and derived SRVs.
- `src/Engine.Graphics.D3D12/D3D12Renderer.cs` — descriptor, CB, PBR resource, and render-state integration.
- `src/Engine.Terrain/TerrainChunk.cs` — preserve full source height sampling on the outer silhouette; interior chunks keep distance LOD.
- `src/Engine.Editor/MainForm.cs` — automated 200 m and 2 km material debug captures.
- `Shaders/PbrLit.hlsl` — LOD separation, multiscale/stochastic material composition, physical map use, triplanar/POM paths, and readable diagnostic outputs.
- `Shaders/PbrMaterialSampling.hlsli`, `PbrMultiscale.hlsli`, `PbrStochasticSampling.hlsli` — shared terrain sampling helpers.
- `Tests/Engine.Tests/PbrConstantBufferLayoutTests.cs` — CB layout regression test.
- `Tests/Engine.Tests/PbrMaterialProcessingTests.cs` — material analysis, processing, and cache tests.
- `Tests/Engine.Tests/PbrNormalMipChainTests.cs` — normal mip behavior tests.
- `Tests/Engine.Tests/Phase6LandscapeEditorTests.cs` — boundary LOD regression test.

## Generated validation artifacts

`Screenshots/UniversalPBR/V3/` contains real renderer captures, before/after comparison images, debug views, categorized distance captures, benchmark JSON, and the local HTML gallery. `Runtime/PbrV3Publish/` is the staging publish. Root-level Release binaries were replaced only after publishing; the old root binaries are backed up in `Backups/PbrV3_Snapshot_20261210_2135/RootBinaries-BeforePublish/`.

The repository had existing unrelated dirty/cache files before this task. Generated WebView caches, older phase captures, and existing project state are not represented as source changes in this list.

- src/Engine.Terrain/TerrainChunk.cs — não gera skirts externas na borda do mundo e limita saltos de LOD entre chunks adjacentes a um nível.
- Tests/Engine.Tests/Phase6LandscapeEditorTests.cs — valida ausência de skirts externas, LOD de contorno e balanceamento entre vizinhos.
