# Auto Landscape Material V1

## Status

This implementation connects the existing terrain material stack to a reusable automatic distribution path. It uses the current terrain PBR shader and independent PBR maps for each layer. It does not introduce a separate renderer or replace the existing terrain system.

The three local packages were inspected from their MaterialX, USD and texture files. Ground085 and Ground037 are soil/ground surfaces; Rock060 is rock. Each contains Base Color, DirectX and OpenGL normal maps, Roughness, Ambient Occlusion and Displacement. No Metallic or Opacity maps were present, so the importer uses its existing non-metallic/opaque defaults. There is no grass material in these three archives. Their embedded files did not establish a verifiable author or license; the store entry says to verify the source license instead of asserting one.

The ZIPs and extracted source maps live at `Assets/AutoLandscape/SourcePackages/` on the development machine and are ignored by Git due to their size. The store imports them into its existing root catalog when the editor starts. Central packages preserve 4K source data; applying a material to a game project installs the existing processed 2K preset to control project size and runtime memory. The asset IDs are `material.ground085`, `material.ground037`, and `material.rock060`.

## Distribution

`TerrainEditorController` uploads each secondary material's independent PBR texture set and passes the layer parameters to `PbrLit.hlsl`. `TerrainMaterialDistribution.ApplyPresetDistribution` applies preset thresholds to the eligible secondary layers. The shader evaluates the distribution in world space from geometric terrain normals, height, curvature, regional FBM/domain-warped variation, and each layer's seed. The slope transition width and regional noise scale are sent through the reserved portion of the existing 512-byte terrain constant buffer. The byte size remains 512, enforced by an existing layout test.

Presets are `PaisagemNatural`, `MontanhasRochosas`, `ColinasVerdes`, `ValeNatural`, and `TerrenoArido`. The profile keeps the primary material as fallback and assigns automatic masks to eligible soil, grass, and rock secondary layers already present in the project. This allows other installed materials in those categories to participate; the current UI does not yet provide a general material picker or per-layer altitude editor.

Slope/altitude/curvature weights are smooth and normalized by the shader's material blending path. Manual weight maps remain in the existing paint system, and manual paint priority is preserved. Sculpt changes mark the small 256×256 curvature lookup dirty; the renderer refreshes that lookup on its next paint sync. The shader evaluates geometric normals and world position, so slope masks remain valid while editing and do not depend on material normal maps or screen-space derivatives.

## UI and persistence

The Terrain Creator exposes an optional post-create application and preset selector for empty and imported terrain flows. The terrain paint inspector exposes activation, preset, seed, noise amount, regional scale and slope transition width. Applying the feature installs the local materials into the active project when needed, adds the layers, updates the renderer and writes the existing weight map plus `.stack.json` and `.auto.json` sidecars. Earlier projects without sidecars continue to load through their existing layer defaults.

The engine supports a primary terrain material and up to four independent secondary texture slots. The supplied preset therefore uses the current layer capacity; a larger material stack requires renderer/resource changes and is not part of this implementation.

## Verification and limits

Automated coverage checks preset layer selection, seed, sidecar persistence, layer-stack metadata and the D3D12 constant-buffer layout. The engine test suite passed 112 tests before the final shader/settings wiring; rerun results are recorded in the delivery report.

The automatic masks execute in the native terrain shader, but a complete visual sign-off still requires a live D3D12 capture of an imported mountainous terrain using these packages. No GPU capture, camera-matched before/after set, full debug-mask suite, incremental per-chunk curvature update, or GTX 1650 benchmark is claimed by this document. The curvature lookup is refreshed at 256×256 on terrain change, rather than incrementally updating only affected tiles. No grass-specific coverage can be produced until a grass PBR asset is supplied.

