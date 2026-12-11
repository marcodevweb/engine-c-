# TERRAIN MATERIAL QUALITY — Diagnóstico e Upgrade PBR AAA

## 1. Diagnóstico do Material Original (`Terra` / `Ground079S`)
- **Pacote de origem**: `C:\Users\Cliente Xpert\Downloads\Ground079S_4K-JPG (1).zip` (CC0 1.0 Universal, AmbientCG).
- **Resolução instalada e carregada na GPU**:
  - `BaseColor.png` (`t11`): `4096×4096`, `R8G8B8A8_UNorm_SRgb`, **13 mip levels**.
  - `Normal.png` (`t12`): `4096×4096`, `R8G8B8A8_UNorm`, **13 mip levels**.
  - `Roughness.png` + `AmbientOcclusion.png` + `Height.png` empacotados em `t13` (`Roughness=R, AO=G, Height=B`): `4096×4096`, `R8G8B8A8_UNorm`, **13 mip levels**.
  - `WeightMap` (`t10`): `512×512` (`R=Layer0, G=Layer1, B=Layer2, A=Layer3`).
  - **VRAM total medida para o material + mips**: `269.484.028 bytes` (~257,0 MB); VRAM total do processo na GTX 1650: `382 – 403 MB` de `3.935 MB` dedicados.

### Causas reais do desfoque original
1. **Canal incorreto do Weight Map + Layout CB**: o shader lia `wSample.r` em vez de `wSample.g`, invertendo a máscara da camada pintada.
2. **Stochastic Anti-Tiling com média 4-tap + regular (5 taps)**: fazia média bilinear de células vizinhas sem rotação exata de derivadas e sem preservação de contraste, anulando as normais e borrando os grãos de terra mesmo de perto.
3. **Mipmaps truncados e sem linearização/Toksvig**: cadeia truncada em 10 níveis (`D3D12TerrainMaterialResources.cs`), média de bytes em sRGB (escurecendo mips) e ausência de renormalização de Normal Map + filtro Toksvig de Roughness.
4. **Escala única em mundo 2×2 km**: escala fixa de `4 m` caía para os últimos mipmaps já aos 60–100 m, produzindo superfície marrom uniforme ao longe.
5. **Triplanar parcial e POM básico**: Triplanar era aplicado apenas ao albedo, e POM não possuía busca adaptativa, fade nem auto-sombreamento.

## 2. Soluções Implementadas
- **Mipmaps completos (13 níveis)**: downsampling sRGB↔Linear exato para `BaseColor`, renormalização de vetores normais por mip e filtragem **Toksvig** para preservar roughness em média e longa distância.
- **Multi-Scale Terrain Texturing (4 escalas)**: `Micro` (0,40 m), `Near` (2–4 m), `Medium` (12–14 m) e `Macro` (48–115 m com FBM + Domain Warping + variação por declive).
- **Hex Stochastic Anti-Tiling (3 taps)**: lattice triangular/hexagonal com rotação determinística exata das derivadas `(ddx, ddy)` via `SampleGrad`, preservação de contraste configurável e desrotação coerente das normais tangenciais.
- **Detail Normal Mapping (RNM)**: Reoriented Normal Mapping (`BlendRNM`) combinando normais principais e micro-normais perto da câmera.
- **POM Adaptativo**: ray marching adaptativo ao ângulo de visão, interpolação linear entre passos e self-shadowing opcional.
- **Triplanar completo seletivo**: aplicado em encostas íngremes cobrindo Albedo, Normal e `Rough/AO/Height`.
- **Filtragem Anisotrópica em hardware D3D12**: samplers dedicados em `s3..s6` (`2×`, `4×`, `8×`, `16×`) + `MipBias` (`-1.0` a `+1.0`).

## 3. Capturas de Validação
Organizadas em `Screenshots/TerrainMaterialQuality/`:
- `Before/` vs `After/` (`0.5m`, `5m`, `35m`, `180m`)
- `NearDistance/` (`0.5m`, `1m`, `2m`, `5m`)
- `MediumDistance/` (`10m`, `25m`, `50m`, `100m`)
- `LongDistance/` (`200m`, `500m`, `1000m`)
- `AntiTiling/`, `POM/`, `DebugViews/` (17 modos PBR/Material), `Performance/`
