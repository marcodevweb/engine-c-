# Universal PBR V3 — multiscale

The terrain shader now keeps four concepts separate: source-texture footprint LOD, feature complexity LOD, near/meso/regional scale weights, and POM visibility. Texture filtering continues to use derivatives and anisotropic `SampleGrad`; there is no negative mip bias or forced mip 0 to create artificial sharpness. `GetDimensions` supplies the active Base Color dimensions. POM fades with projected footprint and camera range.

Near detail retains the source tile, micro-normal contribution, POM, and stochastic samples. Meso, regional, and macro scales sample the generated maps in world space. Scale transitions are smooth and macro maps do not reuse a large copy of the 4K source texture. Triplanar sampling applies to the terrain PBR map set with axis-aware normal reconstruction and slope blending.

The initial distance weights in HLSL are 8–35 m near, then 100–400 m regional, with macro contribution extending toward 2 km. These are starting values and not a visual-quality certification. Current captures show visible grain at close range and substantially smoother material at 25 m and beyond. The requested categories and material-specific frequencies still need authored test assets and motion validation.

The outer terrain chunk ring now stays at source heightmap resolution to avoid long coarse-Lod teeth at the world silhouette. This preserves sampled terrain heights; it does not repair interior LOD stitching. The 2 km depth debug still contains small coverage holes/speckles, and those remain unresolved.
