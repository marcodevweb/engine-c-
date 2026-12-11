# Sistema de Chunks, LOD e Culling (`TerrainChunk`)

Para suportar terrenos extensos (até `4097×4097` amostras) em tempo real na GTX 1650 (4 GB VRAM), a malha contínua foi substituída por uma grade de chunks gerenciada por `TerrainData`.

## Organização em Chunks
- Tamanho padrão do chunk: `64×64` *quads* (`65×65` vértices no LOD 0).
- Um terreno `513×513` gera `8×8 = 64` chunks; um `1025×1025` gera `16×16 = 256` chunks; um `2049×2049` gera `32×32 = 1024` chunks.
- Cada chunk possui AABB própria (`BoundsMin`, `BoundsMax`) recalculada apenas quando tocado por uma operação de escultura (`MarkDirty`).

## Níveis de Detalhe (LOD 0..3) e Prevenção de Fissuras
- **LOD 0**: passo `1` (malha completa) para chunks próximos.
- **LOD 1**: passo `2` (redução de 4× nos triângulos).
- **LOD 2**: passo `4` (redução de 16× nos triângulos).
- **LOD 3**: passo `8` (redução de 64× nos triângulos) para o horizonte distante.
- **Edge Skirts**: cada borda dos 4 lados do chunk projeta uma saia vertical descendente (`max(StepX * step * 2.5, 3.0) m`), eliminando frestas e *T-junctions* na transição entre chunks com LODs diferentes.

## Culling e Streaming para DirectX 12
- `TerrainData.ExtractFrustumPlanes(viewProj)` extrai os 6 planos do frusto e `TerrainChunk.IntersectsFrustum` descarta chunks fora do campo de visão antes da submissão ao `D3D12Renderer`.
- `D3D12Renderer` utiliza `MaxRenderablesPerFrame = 2048` e `MaxMeshUploadsPerFrame = 64` com descarte seguro de recursos antigos após sincronização da fence de frame (`WaitForGpu()`), evitando estouros de alocação WDDM/TDR em carregamentos de 1.024+ chunks.
