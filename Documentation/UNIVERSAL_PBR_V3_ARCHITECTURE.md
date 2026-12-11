# Universal PBR V3 — architecture and status

## Scope implemented

This change adds an asset analysis/processing path and extends the terrain material path in the existing renderer. Installed project materials are analyzed when the terrain painting controller first loads them; new Asset Store installations use the same processing service. Original texture maps remain untouched. Generated maps and statistics live under `Textures/Derived` and are keyed/cached by source hashes and a processing version.

The runtime path is: installed material document → analyzer → cached derived maps/statistics → `TerrainEditorController` → `IViewportRenderer.UploadTerrainLayerPbrTextures` → `D3D12TerrainMaterialResources` upload/mip generation → SRVs t17–t20 → `PbrLit.hlsl` terrain material sampling → existing HDR lighting and tone mapping.

The terrain render path keeps its existing DirectX 12 command queue, frame allocators, command list, fences, and pass order. The PBR additions are uploaded with the existing resource upload command list and retired through its frame-deferred staging list. Constant buffer layout is mirrored between HLSL and C# and covered by offset/size regression tests.

## Data and GPU layout

- The 4K Base Color source remains 4096×4096 and is uploaded as `R8G8B8A8_UNorm_SRgb` with a generated mip chain.
- Normal data is uploaded as BC5 when dimensions permit, otherwise linear RGBA8; normal mips are renormalized and variance is filtered by the existing Toksvig path.
- Roughness, AO, and height are packed into linear RGBA8; Metallic/Clear Coat and Clear Coat Roughness use separate packed linear resources. Emissive uses sRGB RGBA8.
- Four derived maps use linear RGBA8 and descriptors 147–150 (shader registers t17–t20). The PBR root descriptor table beginning at heap slot 140 spans t10–t20.
- The C# frame constant buffer has explicit padding before three-component material statistics; a layout test guards the offsets and total 256-byte aligned allocation.

## Features actually consumed

Terrain PBR consumes Base Color, normal, packed roughness/AO/height, metallic/coat, coat roughness, emissive, weight maps, stochastic PBR samples, the derived meso/regional/macro maps, adaptive POM, and triplanar projections. The system is not yet a shared `PbrSurfaceSample` implementation for arbitrary mesh submeshes. Material texture loading and the new multiscale blending are currently wired through terrain painting.

## Validation state

Release tests pass 67/67. Runtime shader compilation and clean 1920×1080 GPU captures completed on the NVIDIA GeForce GTX 1650. The capture command still temporarily resizes the swapchain; it does not yet use the dedicated offscreen target requested in the plan. See the visual validation report for the unresolved far-distance depth speckles and other pending checks.
