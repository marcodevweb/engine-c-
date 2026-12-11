# Sistema Avançado de Macro Material e Terrain Material Synthesis

## 1. Motivação Técnica

Mesmo com texturas PBR 4K e Hex Stochastic Anti-Tiling sem distorção de mipmaps, qualquer textura de solo de `~4×4 m` perde variação macroscópica acima de `15–50 m`, tendendo a convergir visualmente para uma cor média uniforme. Para reproduzir terrenos de mundo aberto (2×2 km), implementou-se a função `EvaluateMacroMaterialSynthesis` em `Shaders/PbrLit.hlsl`, totalmente ancorada em coordenadas do mundo (`worldPosXZ`, `worldY`, `worldN`) — sem ampliação artificial dos pedregulhos 4K.

## 2. Arquitetura Hierárquica em Três Escalas Espaciais

Todas as coordenadas recebem primeiramente um deslocamento orgânico (`warpOffset` com escala de `95 m` proporcional a `gLayer1DomainWarpStrength`) para eliminar alinhamento perceptível aos eixos:

1. **Escala Intermediária (`3 a 15 metros`)**:
   - Combina `WorldFbmWarped(wp / 8.5f, 0.25f)` com `WorldCellular2D(wp / 4.2f)`.
   - Representa placas de solo compactado e concentração irregular de agregados/pedriscos em média distância, controlada por `gLayer1MediumDetailStrength`.
2. **Escala Regional (`15 a 60 metros`)**:
   - Combina `WorldFbmWarped(wp / 32.0f, gLayer1DomainWarpStrength)` com `WorldRidgedFbm(float2(wp.x * 0.032f + regSed * 0.6f, wp.y * 0.022f))`.
   - Gera depósitos suaves de sedimentos (`sedimentMask`) e sulcos de drenagem/escoamento (`flowDrain`).
3. **Macroescala Geológica (`60 a 250 metros`)**:
   - Avalia `WorldFbmWarped(wp / max(gLayer1MacroScaleMeters * 2.2f, 65.0f), gLayer1DomainWarpStrength)`, máscara de erosão dependente da inclinação (`erosionMask = saturate(flowDrain * (0.35f + slope * 1.8f)) * gLayer1ErosionVariation`), acúmulo em áreas planas (`sedimentMask`) e variação altitudinal (`altNorm`).
   - Modula temperatura cromática entre solo quente sedimentado (`warmSoil`), solo seco neutro (`coolDry`) e encosta erodida (`erodedRock`), mantendo `totalMul` dentro de `[0,72 .. 1,32]` para evitar manchas artificiais tipo camuflagem.

## 3. Macro Normal Mapping Analítico via RNM

Durante os testes visuais da Fase 2, observou-se que derivadas por diferenças finitas com ganho alto geravam sombreamento escuro em grade quadrada sob sol rasante (`ValueNoise` em `10–34 m`). O cálculo foi substituído por:

- **Derivadas analíticas exatas de Hermite cúbico** (`TerrainValueNoise2DGrad` e `WorldFbmGrad2`), eliminando 6 avaliações redundantes de ruído por pixel (reduzindo o shader de `4523` para `3891` slots e a compilação FXC de `26,00 s` para `5,11 s`).
- **Domain warp dedicado + rotações não-ortogonais** (`0,8 / 0,6` a `11 m` e `0,5 / -0,866` a `37 m`) com rotação inversa exata dos gradientes.
- **Perturbação física suave**: escala `* 2.4f` limitada a `[-0,18 .. +0,18]` (~10° máximo de ondulação macroscópica entre `8 m` e `850 m`), combinada à normal tangente das texturas 4K usando Reoriented Normal Mapping (`BlendRNM`).

## 4. Transição com Preservação de Contraste (`5 a 50 m`)

Na transição entre `Near Scale` e `Medium Scale`, o shader evita o desbotamento por média linear utilizando realce local de contraste centrado na média do solo (`nearMean = float3(0.24, 0.19, 0.13)`) ponderado por `gLayer1DistContrastPreservation`, além de pesos exponenciais em `SampleHexStochasticPBR` (`power = lerp(1.0, 4.5, gLayer1ContrastPreservation)`).
