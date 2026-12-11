# Universal PBR V3.4 — Camadas de Material do Terreno

## Estrutura de Dados (`src/Engine.Terrain/`)
- **`TerrainMaterialLayer.cs`**:
  - `LayerId`, `DisplayName`, `AssetId`, `MaterialDirectory`
  - `PhysicalScaleMeters`, `Weight` (pintura manual), `AutoDistributionWeight`
  - `HeightBlendContrast`, `MinAltitudeMeters`, `MaxAltitudeMeters`, `MinSlopeDegrees`, `MaxSlopeDegrees`, `CurvatureInfluence`, `RegionalVariation`
  - `EnableAntiTiling`, `EnableTriplanar`, `Priority`
- **`TerrainMaterialLayerStack.cs`**:
  - Gerencia até 5 camadas ativas (`Layer 0` base + `Layers 1..4` secundárias).
  - Reordenação (`MoveLayer`), atualização individual e persistência *sidecar* preservando projetos existentes.
- **`TerrainMaterialBlendSettings.cs`**:
  - `GlobalHeightBlendContrast`, `MinLayerContribution`, `TriplanarSharpness`, `CurvatureStrength`.
- **`TerrainMaterialDistribution.cs`**:
  - Geração do mapa de curvatura (`t33`) a partir do heightmap real do terreno.

## Presets no Editor (`TerrainLandscapeInspector.tsx`)
- `Cinematic`, `Ultra`, `High`, `GTX 1650 Otimizado`, `Custom`.
- Controles por camada: escala física, peso manual, distribuição automática, contraste de height blend, altitude, inclinação, curvatura, anti-tiling, triplanar e DebugViews (`117..129`).
