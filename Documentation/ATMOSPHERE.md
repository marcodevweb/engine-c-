# Sistema de Céu Atmosférico — Engine C# (Fase 2)

## Visão Geral

O céu da engine é renderizado de forma 100% procedural e fisicamente baseada em DirectX 12 (`Shaders/AtmosphereCommon.hlsli`, `Shaders/AtmosphereLuts.hlsl` e `Shaders/SkyPass.hlsl`), inspirado nas formulações de **Sébastien Hillaire (2020)** e **Eric Bruneton (2017)**.

## Fenômenos Modelados

- **Espalhamento Rayleigh**: espalhamento molecular dependente de $\lambda^{-4}$, responsável pelo azul natural do zênite e tons alaranjados quando o sol se aproxima do horizonte.
- **Espalhamento e Absorção Mie**: partículas/aerossóis com função de fase Henyey-Greenstein / Cornette-Shanks configurável (`g`), gerando o halo luminoso ao redor do disco solar.
- **Absorção por Ozônio**: banda de absorção em alta altitude (~25 km) preservando o azul profundo em ângulos baixos do sol.
- **Densidade Exponencial por Altitude**: escala atmosférica configurável em quilômetros ($R_{\text{planeta}} = 6360\,\text{km}$).
- **Disco Solar Físico**: diâmetro angular padrão de $0{,}53^\circ$ com escurecimento de limbo (*limb darkening*) e atenuação espectral pela `TransmittanceLUT`.
- **Perspectiva Aérea**: atenuação e *in-scattering* atmosférico proporcionais à distância sobre terrenos e objetos.

## LUTs por Compute Shaders (`Shaders/AtmosphereLuts.hlsl`)

1. `CS_TransmittanceLUT` (`256 × 64`, `R16G16B16A16_FLOAT`)
2. `CS_MultiScatterLUT` (`32 × 32`, `R16G16B16A16_FLOAT`)
3. `CS_SkyViewLUT` (`192 × 108`, `R16G16B16A16_FLOAT`, parametrização não-linear concentrada no horizonte)
4. `CS_SkyIrradianceSH` (`RWStructuredBuffer<float4>` de 9 coeficientes SH L2 integrados da cúpula)

**Otimização**: As 4 LUTs são recalculadas **somente quando os parâmetros atmosféricos ou a posição/intensidade/temperatura do sol mudam** (`D3D12AtmosphereSystem.NeedsUpdate`), evitando custo por frame quando a cena está estática.
