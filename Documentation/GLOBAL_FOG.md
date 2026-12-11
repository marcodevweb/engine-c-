# Névoa Global, Cobertura de Terreno e Camadas (`Global & Layered Fog`)

## Tipos Globais e em Camadas

- **Névoa Global (`FogVolumeKind.Global`)**: cobre grandes extensões (`4000 × 4000 × 180 m`) mantendo iluminação solar, contraste do céu azul e God Rays equilibrados sem saturação artificial.
- **Névoa por Altura (`FogVolumeKind.Height`)**: atenuação exponencial vertical controlada por `BaseHeightMeters`, `MinAltitudeMeters`, `MaxAltitudeMeters` e `HeightFalloff`.
- **Névoa em Camadas (`FogVolumeKind.Layered`)**: camadas horizontais configuráveis com `LayerThicknessMeters`, `BottomFade` e `TopFade`, permitindo empilhar névoas baixas de vale e camadas intermediárias independentes.

## Modos de Cobertura de Terreno (`FogCoverageMode`)

No inspetor `FogVolumeInspector.tsx` (seção *Altura e Terreno*), o botão **`Cobrir todo o terreno`** aciona o comando `fog.coverTerrain`:
- **`WholeWorld` (Mundo Inteiro)**: expande a área horizontal mínima para `4000 × 4000 m`.
- **`SelectedTerrain` (Terreno Selecionado)**: localiza a entidade `Terrain` alvo (`TargetTerrainId` ou terreno principal ativo), lê `WidthMeters` e `LengthMeters`, centraliza `Transform.Position.XZ` sobre o terreno e soma `2 × CoverageMarginMeters` nas duas dimensões horizontais (`FogVolumeComponentData.CoverTerrain`).
- **`CustomRegion` (Região Personalizada)**: preserva dimensões e posição editadas livremente pelo usuário ou via Gizmos 3D.
