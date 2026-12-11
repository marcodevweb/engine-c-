# Modo Acompanhar Terreno (`Terrain Following`) e Altura

## Como Funciona

Para evitar consultas de colisão por froxel ou raycasts dispendiosos na GPU, a altura de referência do terreno (`gVolTerrainBaseY`) é passada no `VolumetricCB` e combinada em `Shaders/FogVolumes.hlsli` com o perfil vertical do volume (`TerrainFollowing`, `BaseHeightMeters`, `HeightOffsetMeters`, `LayerThicknessMeters`, `HeightFalloff`).

## Controles e Efeito Físico

- **`TerrainFollowing`**: ativa a avaliação relativa ao nível local do terreno (`relGround = worldPos.y - (terrainHeightY + BaseHeight + HeightOffset)`).
- **`HeightOffsetMeters`**: permite posicionar névoa rente ao chão (`0 m`), a alguns centímetros do solo, na altura dos joelhos (`0,6 m`), cintura (`1,2 m`) ou acima de estruturas.
- **`LayerThicknessMeters` e `HeightFalloff`**: definem espessura e curva exponencial de dissipação acima do solo, além de corte suave abaixo da superfície (`smoothstep(-1.5, 0.15, relGround)`), evitando que névoa rasteira vaze de forma artificial através do terreno.
- **`TerrainReliefInfluence` / `DepressionConcentration` / `ElevationDissipation`**: preparam a equação para acúmulo mais denso em vales e depressões e dissipação em cristas quando houver mapas de elevação irregulares.

## Validação Visual

Capturado em `Screenshots/VolumetricFog/03_nevoa_rasteira_terreno.png` e diagnosticado pelo modo `TerrainFollowingDebug` (`DebugViewMode = 47`).
