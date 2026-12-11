# MULTISCALE TERRAIN RENDERING — Micro, Near, Medium, Macro & Anti-Tiling

## 1. Arquitetura em 4 Escalas Espaciais
Implementada no `PSMain` de `Shaders/PbrLit.hlsl` com coordenadas ancoradas em world space (`input.WorldPos.xz - gTerrainWorldRectXZ.xy`) e transições suaves via `smoothstep`:

1. **Micro Scale (`gLayer1MicroScaleMeters`, padrão `0,40 m`)**
   - Ativa até `gLayer1MicroMaxDist` (padrão `10 m`), com atenuação suave entre `45%` e `100%` da distância máxima (desligada automaticamente além desse raio para economia de ALU na GTX 1650).
   - Aplica **Detail Normal Mapping** via **Reoriented Normal Mapping (`BlendRNM`)** + variação fina de luminância e roughness sobre grãos e pedrinhas.

2. **Near Scale (`gLayer1PhysicalSizeMeters`, padrão `4,0 m`)**
   - Escala principal próxima à câmera até `gLayer1NearFadeEnd` (`45 m` GTX 1650 / `60 m` Ultra).
   - Amostrada com **Hex Stochastic Anti-Tiling (`SampleHexStochasticPBR`)**: grade triangular simplex de 3 vértices determinísticos em world space, rotação exata das derivadas `(ddxUv, ddyUv)` por vértice, expoente de contraste (`lerp(1.0, 4.5, gLayer1ContrastPreservation)`) e compensação de variância, mais rotação inversa das normais tangenciais para manter a iluminação fisicamente coerente.

3. **Medium Scale (`gLayer1MediumScaleMeters`, padrão `12–14 m`)**
   - Entra suavemente na faixa intermediária (`NearFadeEnd * 0.35 .. MediumFadeEnd * 1.30`, ex. `15 m – 280 m`), evitando o aspecto liso/borrado quando a escala próxima atinge mips altos.

4. **Macro Scale (`gLayer1MacroScaleMeters`, padrão `48 m` e `2,4×` secundário)**
   - FBM de 3 oitavas com **Domain Warping** em world space (`WorldFbmWarped`), sem ruído branco nem padrões circulares.
   - Modula tonalidade quente/fria do solo, variação de roughness e escurecimento/desgaste por declive (`gLayer1SlopeVariation`), mantendo o terreno de `2×2 km` visualmente rico de `100 m` até `1 km+`.

## 2. Triplanar Seletivo em Encostas
- Calculado quando `gLayer1TriplanarEnabled != 0` e `1 - N.y > 0.25`.
- Projeta os planos X, Y e Z ponderados por `pow(abs(N), gLayer1TriplanarSharpness)` sobre **Albedo, Normal e Roughness/AO/Height** simultaneamente, evitando esticamento e costuras em montanhas.
