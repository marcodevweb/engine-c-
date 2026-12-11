# Diagnóstico e Correção do Reflexo Especular ("Solo Molhado")

## 1. Diagnóstico do Problema Original

Nas capturas da Fase 1 (`Screenshots/TerrainMaterialQuality/` e comparativo `Before/` da Fase 2), o material `Terra` (`Ground079S`) apresentava brilho especular concentrado semelhante a solo úmido/molhado, especialmente em ângulos rasantes voltados para o sol (`Before/01_5m.png`, `Before/02_35m.png` e `Before/03_180m.png`).

A inspeção pixel a pixel dos arquivos originais instalados em `Projects/Teste Engine/Assets/Materials/Ground/Terra/Textures/` e do shader `Shaders/PbrLit.hlsl` identificou quatro causas reais:

1. **Faixa baixa no arquivo `Roughness.png` (`4096×4096`)**:
   - Medição direta nos texels de `Roughness.png`: valor mínimo `99` (`0,388`), máximo `208` (`0,816`) e média **`0,518`**.
   - Valores próximos a `0,39–0,52` em uma BRDF GGX correspondem fisicamente a asfalto úmido ou argila molhada, gerando lóbulos especulares fechados e intensos sob luz solar terrestre (`IntensityLux = 95000`).
2. **Reflexo IBL sem convolução pela rugosidade (`gSkyViewLUT`)**:
   - O termo especular de ambiente (`skySpecEnv`) amostrava `gSkyViewLUT` diretamente na direção de reflexão `R = reflect(-V, N)` sem atenuar pelo alargamento do cone GGX em superfícies muito rugosas (`roughness > 0,7`). Em ângulo rasante (`FresnelSchlickRoughness`), o halo solar brilhante do `gSkyViewLUT` se projetava diretamente sobre o solo.
3. **Ausência de Specular Anti-Aliasing em distância intermediária**:
   - Mesmo com renormalização dos mipmaps de `NormalDX` e filtragem Toksvig no carregamento, a variação angular em sub-pixel provocada por inclinações do terreno e macro normais ainda concentrava energia especular em picos de pixel sem incremento de variância em screen-space.
4. **F0 dielétrico fixo em `0,04` (`4%`) sem calibragem por camada**:
   - Solo seco poroso e particulado possui reflectância efetiva menor na microescala do que uma superfície dielétrica lisa contínua de `F0 = 0,04`.

## 2. Solução Implementada em `Shaders/PbrLit.hlsl`

### 2.1 Remapeamento Físico de Roughness (`RoughnessMin` / `RoughnessMax`)
Em vez de sobrescrever o mapa por uma constante fixa (o que destruiria o micro-contraste entre grãos minerais e poeira), o shader normaliza a faixa natural do `Ground079S` (`[0,35 .. 0,85]`) e a remapeia para `[gLayer1RoughnessMin .. gLayer1RoughnessMax]` (padrão `0,68 .. 0,95` nos presets de terra seca):

```hlsl
float rNormalized = saturate((texRaoH.r - 0.35f) / 0.50f);
float remappedRough = lerp(gLayer1RoughnessMin, max(gLayer1RoughnessMax, gLayer1RoughnessMin + 0.02f), rNormalized);
```

Com isso, regiões originalmente menos rugosas do mapa permanecem proporcionalmente mais definidas (`~0,68–0,74`) e zonas empoeiradas atingem `~0,90–0,95`, preservando variação real para futuros materiais (rocha úmida, lama ou metal) que podem usar outros limites.

### 2.2 Specular Anti-Aliasing (Kaplanyan–Hill Screen-Space Normal Variance)
As derivadas parciais da normal em world space são acumuladas na rugosidade quadrática:

```hlsl
float3 nDdx = ddx(worldLayerN);
float3 nDdy = ddy(worldLayerN);
float normalVar = saturate(dot(nDdx, nDdx) + dot(nDdy, nDdy)) * gLayer1NormalVariance;
float baseRough = remappedRough * gLayer1RoughnessMult + macroRoughOffset;
layer1Roughness = clamp(sqrt(saturate(baseRough * baseRough + normalVar)), 0.18f, 1.0f);
```

### 2.3 Calibração Dielétrica `F0` e Convolução IBL
- `F0` do terreno pintado passa a ser modulada por `SpecularStrength` (`0,30` padrão, equivalendo a `F0 = 0,024` para terra seca porosa):
  ```hlsl
  float3 terrainDielectricF0 = (0.08f * gLayer1SpecularStrength).xxx;
  float3 baseDielectricF0 = lerp(float3(0.04f, 0.04f, 0.04f), terrainDielectricF0, layer1Weight);
  ```
- O termo `skySpecEnv` mistura a amostra direcional do `gSkyViewLUT` com a irradiância difusa hemisférica (`skyDiffuse * 0.45f`) conforme `roughness^2`, atenuada por `pow(saturate(1.05f - roughness), 1.55f)`.

## 3. Validação Visual

- Comparativo direto em ângulo rasante (`y = 1,1 m`, `pitch = -8°`): [01_rasante_specular_check.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Angles/01_rasante_specular_check.png) confirma resposta de solo seco sem mancha especular espelhada ao olhar contra o sol.
- Comparativo antes/depois em `5 m`, `35 m` e `180 m`: [Before/01_5m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Before/01_5m.png) vs [After/01_5m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/After/01_5m.png) e [Before/03_180m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Before/03_180m.png) vs [After/03_180m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/After/03_180m.png).
- Mapa de rugosidade final inspecionado em `DebugViews/MaterialRoughness.png`.
