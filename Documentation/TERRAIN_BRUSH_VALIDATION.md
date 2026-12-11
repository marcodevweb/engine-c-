# Relatório de Validação — Precisão do Pincel e Formações Naturais (`TERRAIN_BRUSH_VALIDATION.md`)

## 1. Testes Unitários (`dotnet test "Engine.sln" -c Release -m:1 --no-restore`)

- **Resultado**: **47/47 aprovados, 0 falhas, 0 ignorados** (`Engine.Tests.dll`, duração `1 s`).
- Casos adicionados nesta etapa:
  - `Raycast_NineViewportRegions_HasSubPixelReprojectionError_OnFlatElevatedAndOffsetTerrain`: valida todas as 9 regiões (`0.12`, `0.50`, `0.88` em X e Y) sobre terreno plano, relevo elevado e terreno deslocado (`(320, 25, -180)`), verificando erro de reprojeção `< 1.0 px` e elevação exatamente no ponto de interseção.
  - `SculptIntensity_FiveSecondsAt30_60_120Fps_ProducesEquivalentElevation`: simula 5 segundos contínuos a `30`, `60` e `120 FPS`, confirmando elevação equivalente (`~30 m` com divergência `< 2%`).
  - `NaturalBrushProfiles_SmoothBroadHillGaussian_ProduceRoundedDomeWithoutSpike`: valida monotonicidade e continuidade dos perfis `Smooth`, `Gaussian`, `BroadHill`, `Mountain` e `Plateau`.

## 2. Validação nas 9 Regiões da Viewport ao Vivo (`validate_terrain_refinement.mjs`)

Executada sobre terreno plano `2 × 2 km` (`513 × 513`), com janela normal e maximizada:

| Região | Janela Normal (World XZ / Erro) | Janela Maximizada (Chunk / Erro) |
| --- | --- | --- |
| Superior Esquerda (`0.20, 0.42`) | `(-175.59, -79.31)` • `0.0271 px` | `Chunk (3,3)` • `0.0712 px` |
| Superior Centro (`0.50, 0.42`) | `(0.00, -79.31)` • `0.0015 px` | `Chunk (4,3)` • `0.0057 px` |
| Superior Direita (`0.80, 0.42`) | `(175.59, -79.31)` • `0.0271 px` | `Chunk (4,3)` • `0.0712 px` |
| Centro Esquerda (`0.20, 0.58`) | `(-115.26, 54.88)` • `0.0164 px` | `Chunk (3,4)` • `0.0530 px` |
| Centro (`0.50, 0.58`) | `(0.00, 54.88)` • `0.0041 px` | `Chunk (4,4)` • `0.0090 px` |
| Centro Direita (`0.80, 0.58`) | `(115.26, 54.88)` • `0.0164 px` | `Chunk (4,4)` • `0.0529 px` |
| Inferior Esquerda (`0.20, 0.78`) | `(-80.63, 131.90)` • `0.0201 px` | `Chunk (3,4)` • `0.0582 px` |
| Inferior Centro (`0.50, 0.78`) | `(0.00, 131.90)` • `0.0132 px` | `Chunk (4,4)` • `0.0291 px` |
| Inferior Direita (`0.80, 0.78`) | `(80.63, 131.90)` • `0.0201 px` | `Chunk (4,4)` • `0.0583 px` |

## 3. Validação Visual das Formações Naturais e Vídeo

Todas as capturas e o vídeo de validação foram salvos em [Screenshots/TerrainSculptingRefinement/](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/):

- **Antes (terreno plano)**: [01_antes_terreno_plano.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/01_antes_terreno_plano.png)
- **Diagnóstico de Raycast e Erro Sub-Pixel (`0.06 px`)**: [02_raycast_debug_precisao.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/02_raycast_debug_precisao.png)
- **Depois (colina arredondada, montanha ampla, cadeia de colinas, platô, vale e encosta suavizada)**: [03_depois_formacoes_naturais.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/03_depois_formacoes_naturais.png) e [04_angulo_lateral_colinas_vales.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/04_angulo_lateral_colinas_vales.png)
- **Vídeo completo (`17,6 s`, `220` quadros, `58.5–67.1 FPS` durante escultura)**: [video_terrain_refinement.mp4](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/TerrainSculptingRefinement/video_terrain_refinement.mp4)

## 4. Limitações Conhecidas Restantes

- O raycaster assume rotação/escala padrão de terreno (`Rotation = 0`, `Scale = 1`); terrenos com rotação arbitrária no `Transform` ainda não transformam o raio para o espaço local rotacionado antes da marcha no heightfield.
- Presets personalizados salvos pelo usuário são mantidos em memória durante a sessão do editor (não persistidos em arquivo global entre execuções separadas).
- Em terrenos muito extensos (`4 × 4 km`) com baixa resolução (`257 × 257`), o espaçamento por vértice (`~15.6 m`) limita detalhes menores que o passo da grade; o editor exibe aviso automático quando o raio do pincel é inferior a `1,5×` o espaçamento.
