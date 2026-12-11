# Universal PBR V3 — material pipeline

1. Asset Store install or project terrain load locates the material document and original texture files.
2. `PbrMaterialAnalyzer` measures linear Base Color mean/deviation, roughness and height percentiles, normal variance, edge continuity, dimensions, and source hashes where the source maps exist.
3. `PbrMaterialProcessing` reuses derived artifacts when source hashes and processing version match; otherwise it writes derived maps and metadata beside the material without rewriting original source maps.
4. `PbrMaterialProfiles` migrates or assigns quality and category settings while preserving user data and material identity.
5. `TerrainEditorController.SyncPaintToRenderer` submits original and derived maps as one material layer.
6. `D3D12TerrainMaterialResources` uploads textures, builds mip chains, chooses the current format path, packs scalar maps, and writes descriptors.
7. `PbrLit.hlsl` calculates world UVs and derivatives before divergent material branches, obtains actual texture dimensions with `GetDimensions`, calculates footprint LOD separately from material scale weights, and samples with anisotropic gradients.
8. Stochastic transforms are shared across matching PBR maps. Near detail, meso/regional/macro modulation, triplanar slope blending, normal composition, POM, physical roughness, lighting, and tone mapping follow in the terrain pixel shader.

## Map semantics

- Base Color: sRGB source, converted to linear by the SRV before material grading.
- Normal: linear tangent-space normal, BC5 or RGBA fallback; mip vectors are filtered and normalized, with Toksvig variance.
- Roughness/AO/Height: linear channels packed into one RGBA resource. Roughness is preserved from the source and adjusted by profile scalars; AO multiplies the existing AO path; Height feeds parallax/displacement logic.
- Metallic/Clear Coat/Clear Coat Roughness: linear packed maps with scalar fallbacks.
- Emissive: sRGB SRV and the existing emissive contribution.
- Derived maps: low-amplitude, periodic, neutral modulation textures for material category and long-scale variation. They are synthesized helpers, not authored geological layers or physical measurements.

## Present limits

The universal Asset Store processing path is implemented, but full rendering support is not universal across all object types. The new map sampling path is connected to painted terrain layers. Arbitrary model meshes, multiple material submeshes, opacity/transmission passes, BC7 Base Color, BC4 scalar compression, streaming/residency, and the requested universal shared surface structure are not implemented by this change. Do not infer support for those features from UI/model fields or metadata.
