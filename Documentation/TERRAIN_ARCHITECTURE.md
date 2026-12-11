# Arquitetura do Sistema de Terrenos (`Engine.Terrain`)

A arquitetura separa estritamente os dados do heightfield, renderização por chunks, raycasting, escultura, histórico e persistência.

## Módulos e Classes Principais

| Classe | Arquivo | Responsabilidade |
| :--- | :--- | :--- |
| `TerrainHeightmap` | `src/Engine.Terrain/TerrainHeightmap.cs` | Grade `float[]` (`Heights`, `OriginalHeights`, `SelectionMask`, `ErosionFlow`), interpolação bilinear, normais, declividade e codec PNG 16-bit / RAW / binário `ENGHM001`. |
| `TerrainChunk` & `TerrainData` | `src/Engine.Terrain/TerrainChunk.cs` | Divisão em grade de chunks (`64×64` quads), cálculo de AABBs por chunk, seleção de LOD `0..3`, saias (*edge skirts*), culling de frustum e coleta incremental de chunks sujos (`CollectChunkUpdates`). |
| `TerrainSculptSystem` | `src/Engine.Terrain/TerrainSculptSystem.cs` | Execução das 12 ferramentas de escultura, interpolação de traços por espaçamento e delta time, erosão térmica/hidráulica e relevo procedural. |
| `TerrainBrush` | `src/Engine.Terrain/TerrainBrush.cs` | Avaliação de peso do pincel (5 formatos, 7 perfis de *falloff*, curvas personalizadas, máscaras PNG alpha e 6 carimbos). |
| `TerrainRaycaster` | `src/Engine.Terrain/TerrainRaycaster.cs` | Interseção raio-AABBs dos chunks ordenada por `tEnter`, marcha adaptativa e refinamento binário de 10 passos. |
| `TerrainHistory` & `TerrainUndoCommand` | `src/Engine.Terrain/TerrainUndoCommand.cs` | Armazenamento compacto de *patches* retangulares antes/depois (limite de 128 MB / 120 operações). |
| `TerrainNoise` | `src/Engine.Terrain/TerrainNoise.cs` | Avaliadores Perlin, Simplex, FBM, Ridged, Cellular e Domain Warp baseados em Auburn FastNoiseLite (MIT). |
| `TerrainEditorController` | `src/Engine.Editor.Bridge/TerrainEditorController.cs` | Controlador do editor, ray picking em tela, máquina de estados do mouse (incluindo Botão Esq+Dir), preview 3D e sincronização com a GPU DX12. |

## Fluxo de Atualização em Tempo Real
1. Entrada na viewport (`MainForm.cs` ou `EditorEngineController.cs`) gera raio 3D (`ViewportGizmoController.BuildRayFromScreen`).
2. `TerrainRaycaster.RaycastTerrain` retorna coordenada exata na superfície deformada.
3. `TerrainSculptSystem` altera apenas as amostras dentro do raio e chama `TerrainData.MarkDirty`, expandindo ±1 amostra para recomposição contínua de normais entre chunks adjacentes e atualizando imediatamente as AABBs.
4. `TerrainData.CollectChunkUpdates` reconstrói apenas os chunks marcados como *dirty* ou com troca de LOD e envia ao `D3D12Renderer` via lote limitado (`MaxMeshUploadsPerFrame = 64`), sincronizando também a textura `128×128 R32_Float` para que a névoa rasteira acompanhe o novo relevo.
