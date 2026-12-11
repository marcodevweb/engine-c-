# Universal PBR V3 — anti-tiling

The terrain path retains deterministic world/material-seed stochastic sampling and a triangular/hexagonal blend. UV derivatives are computed before material branches and supplied to `SampleGrad` paths. PBR companions use the same cells, hash, rotations, offsets, blend weights, and gradients so the normal, roughness, AO/height, metallic/coat, coat roughness, and emissive maps stay spatially aligned.

The implementation includes a variance-restoration approximation based on source material mean/statistics and a bounded contrast-preserving blend. It is not exact histogram-preserving blending. Material-specific profiles enable or suppress the technique by category; the renderer does not auto-apply it to arbitrary UV-authored mesh assets because those meshes are not wired to this terrain shader path.

At larger distances, the material transitions into generated periodic helper maps and lower-frequency modulation instead of multiplying the full 4K tile into giant pseudo-detail. The helper synthesis currently uses deterministic periodic multifrequency noise and source statistics. It does not synthesize validated stone clusters, sediment directions, mineral deposits, or erosion fields from semantic masks. Debug views expose stochastic cells and meso/regional/macro structure; the debug outputs are deliberately amplified under HDR tone mapping and must not be mistaken for final material intensity.

Still unvalidated: moving-camera shimmer across a continuous fly-through, comparative timing of stochastic on/off, exact histogram preservation, and performance by material feature toggle.
