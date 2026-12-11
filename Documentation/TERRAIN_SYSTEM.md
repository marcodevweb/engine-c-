# Sistema de Terrenos — Engine C#

## Convenção de Coordenadas

- **Sistema**: Right-Handed Y-Up (`+X` direita, `+Y` vertical/altura, `-Z` frente).
- **Escala**: `1 unidade = 1 metro`.
- **Origem**: terreno centrado em `(0, 0, 0)` no plano `XZ`.

## Geração de Malha (`TerrainGenerator`)

- Gera uma grade regular `Resolution × Resolution` vértices no formato `VertexPositionNormalUv` (32 bytes/vértice: `float3 Position`, `float3 Normal`, `float2 TexCoord`).
- Índices `uint32` com winding counter-clockwise para culling de costas (`CullMode.Back`) compatível com normal `+Y`.
- Presets disponíveis: `100 × 100 m`, `500 × 500 m`, `1 × 1 km`, `2 × 2 km`, `4 × 4 km` e personalizado (`10 m` a `16.000 m`).
- Resoluções suportadas: `33`, `65`, `129`, `257`, `513` e `1025` (limite seguro de `1.100.000` vértices para proteção de VRAM em GPUs de 4 GB).

## Evolução Arquitetural Futura

A separação entre `TerrainComponentData` (metadados persistidos) e `TerrainGenerator` / `D3D12MeshResource` prepara diretamente o caminho para:
1. Armazenamento de heightmap (`float[]` ou textura R16/R32F) sobre a mesma grade `Resolution × Resolution`.
2. Divisão em *Terrain Chunks* (ex.: blocos `65 × 65`) com *Frustum Culling* e *LOD* por distância.
3. Escultura com pincéis (raise/lower/smooth/flatten) e *splatmap painting* multi-camada PBR.
4. *World streaming* assíncrono em background.
