# Diagnóstico de Iluminação do Terreno (Sombras Indiretas e Culling)

## 1. Sombras Indiretas Excessivamente Escuras

### Causas encontradas
1. Em `src/Engine.Graphics.D3D12/D3D12Renderer.cs` (linha ~1206), a iluminância solar enviada à atmosfera é `SunIlluminance = sunColorIntensity * 0.22f`, o que deixa o céu (fonte de irradiância difusa) relativamente fraco frente ao sol direto.
2. Em `Shaders/AtmosphereLuts.hlsl` (`CS_SkyIrradianceSH`), o hemisfério inferior contribuía com radiância zero — não havia rebote do solo. Áreas em sombra só recebiam luz do céu superior.

### Correção aplicada
- `CS_SkyIrradianceSH` agora mistura um rebote terrestre com albedo `(0.26, 0.21, 0.16)` (solo seco) nas direções abaixo do horizonte e aplica calibração `* 2.2` ao SH:
  ```hlsl
  float3 rad = lerp(skySample, groundBounce, saturate(-d.y * 2.5f)) * 2.2f * weight;
  ```
- O fator `0.22` em `D3D12Renderer.cs` **não foi alterado** (alterá-lo mudaria o brilho do céu, nuvens e God Rays já validados nas fases anteriores). A compensação foi feita apenas na irradiância SH.
- Não foi adicionada luz ambiente branca constante.

### Validação
- Cena isolada `--validation-scene` (Caixa de Cornell): [01_cornell_indirect_shadows_after.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/LightingCornell/01_cornell_indirect_shadows_after.png), [02_cornell_gi_indirect_only.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/LightingCornell/02_cornell_gi_indirect_only.png) e `03_cornell_direct_only.png`.
- Observação honesta: na vista "somente indireta" a cena ainda é escura no geral (o céu está a `0.22×` do sol). As sombras projetadas no terreno, porém, mostram detalhe legível em vez de preto puro.

## 2. Chunks Desaparecendo em 1000 m

### Causa
`EditorEngineController.SetCameraPose` atualizava a câmera sem chamar `SyncRenderablesLocked()`, mantendo o frustum culling da pose anterior.

### Correção
- `SetCameraPose` agora chama `SyncRenderablesLocked()`.
- Margem de culling em `src/Engine.Terrain/TerrainChunk.cs` (`IntersectsFrustum`) ampliada de `-2.0f` para `-32.0f` (evita cortes de chunks com relevo alto na borda do frustum).

### Validação
- [11_1000m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Distances/11_1000m.png) e [10_500m.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Distances/10_500m.png): terreno completo, sem buracos.

## 3. Cena de Validação Exclusiva de Materiais

`--material-validation` remove primitivos (Caixa de Cornell, colunas, esferas) para que nada obstrua o ponto `(0,0,0)` usado nas capturas por distância, e gera relevo suave: planície aberta até `150 m` do centro e colinas/vales suaves além disso (sem picos).
