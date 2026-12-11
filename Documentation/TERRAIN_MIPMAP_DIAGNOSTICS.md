# TERRAIN MIPMAP DIAGNOSTICS — Cadeia de Mips, sRGB, Normal e Toksvig

## 1. Inspeção de Entrada e GPU
Em `src/Engine.Graphics.D3D12/D3D12TerrainMaterialResources.cs`:
- **Base Color (`t11`, slot 141)**: carregado em `Format.R8G8B8A8_UNorm_SRgb`, dimensões reais `4096×4096`, **13 mip levels** (`4096 -> 2048 -> ... -> 1`).
- **Normal Map (`t12`, slot 142)**: carregado em `Format.R8G8B8A8_UNorm` (espaço linear), `4096×4096`, **13 mip levels**.
- **Packed Roughness / AO / Height (`t13`, slot 143)**: empacotado em `Format.R8G8B8A8_UNorm` (espaço linear; `R=Roughness`, `G=AO`, `B=Height`), `4096×4096`, **13 mip levels**.
- **Weight Map (`t10`, slot 140)**: `512×512`, `Format.R8G8B8A8_UNorm`, desacoplado da resolução 4K das texturas PBR.

## 2. Correções Aplicadas na Geração de Mipmaps
1. **Remoção do corte em 10 mips**: geração da cadeia integral até `1×1` (13 níveis para 4K).
2. **Box filter sRGB -> Linear -> sRGB (`MipKind.SrgbColor`)**: uso da LUT exata IEC 61966-2-1 (`SrgbToLinearLut`) antes da média 2×2 e re-encoding para sRGB no mip seguinte, eliminando escurecimento progressivo ao longe.
3. **Normal Map Mip Renormalization (`MipKind.NormalMap`)**: decodificação para `[-1, 1]`, soma dos 4 vetores filhos, registro do comprimento médio `len = length(avg)` por texel/mip em `normalLengthsPerMip[m]`, e renormalização unitária.
4. **Toksvig / Variance Roughness Filtering (`MipKind.PackedRoughAoHeight`)**: utilização de `normalLengthsPerMip[m]` para alargar o lóbulo especular quando micro-normais são filtradas à distância (`r_eff = sqrt(min(1, r^2 + clamp((1 - len)/max(len, 0.08) * 0.42, 0, 0.55)))`), evitando brilho plástico e cintilação especular.

## 3. Samplers Hardware D3D12 e Derivatives
- Registrados 4 samplers estáticos em `D3D12Renderer.cs` (`_litRootSig`):
  - `s3`: `Filter.Anisotropic`, `Wrap`, `MaxAnisotropy = 2`
  - `s4`: `Filter.Anisotropic`, `Wrap`, `MaxAnisotropy = 4`
  - `s5`: `Filter.Anisotropic`, `Wrap`, `MaxAnisotropy = 8`
  - `s6`: `Filter.Anisotropic`, `Wrap`, `MaxAnisotropy = 16`
- No shader `Shaders/PbrLit.hlsl`, `SampleTerrainAnisoGrad` escala `(ddx, ddy)` por `exp2(clamp(gLayer1MipBias, -1.0f, 1.0f))` **antes** das transformações estocásticas, mantendo mips nítidos e estáveis em ângulos rasantes.
- Diagnosticável em tempo real pelas Debug Views `MaterialMipLevels`, `MaterialTextureLod` e `MaterialTextureDerivatives`.
