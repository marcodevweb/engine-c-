# Desempenho, Chunks e Orçamento de Memória (GTX 1650)

Os benchmarks oficiais do sistema de terrenos foram executados diretamente no binário nativo (`Engine.exe --benchmark-terrain`) com salvamento em `Benchmarks/LandscapeEditor/terrain_benchmark.json`.

## 1. Ambiente de Hardware Medido

- **GPU**: `NVIDIA GeForce GTX 1650` (`3935 MB` de VRAM dedicada)
- **Resoluções avaliadas**: `257` (`500 × 500 m`), `513` (`1 × 1 km`), `1025` (`2 × 2 km`) e `2049` (`4 × 4 km`)
- **Chunking**: `64 × 64` quads por chunk, atualização apenas de chunks afetados (`TerrainDirtyRegion`), LOD `0..3` baseado em distância e *frustum culling* por AABB.

## 2. Resultados Medidos (`terrain_benchmark.json`)

| Cenário | Resolução | Chunks | Build Inicial (ms) | Update Sculpt (ms) | Update Smooth (ms) | Raycast Médio (ms) | Save / Load Binário (ms) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `500 × 500 m` | `257` | `16` | `9.1` | `1.266` | `2.048` | `0.0147` | `5.39 / 10.36` |
| `1 × 1 km` | `513` | `64` | `5.19` | `0.83` | `2.078` | `0.0076` | `5.94 / 8.87` |
| `2 × 2 km` | `1025` | `256` | `7.74` | `1.393` | `2.522` | `0.0114` | `10.13 / 12.46` |
| `4 × 4 km` | `2049` | `1024` | `22.87` | `2.61` | `3.974` | `0.0071` | `25.79 / 32.55` |

### Taxas de Quadros, Tempos de Frame e Uso de Memória

| Cenário | Idle (FPS) | Esculpindo (FPS) | Suavizando (FPS) | Mov. Câmera (FPS) | Frame / GPU / CPU (ms) | RAM Processo (MB) | VRAM Usada (MB) | RAM Heightmap (MB) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `500 × 500 m` | `66.9` | `49.6` | `50.8` | `83.9` | `21.3 / 5.93 / 18.86` | `166` | `191` | `1` |
| `1 × 1 km` | `65.4` | `53.6` | `51.9` | `74.2` | `16.95 / 6.25 / 12.47` | `194` | `195` | `4` |
| `2 × 2 km` | `70.5` | `50.9` | `49.0` | `55.1` | `20.74 / 6.56 / 13.17` | `240` | `202` | `16` |
| `4 × 4 km` | `60.8` | `46.5` | `44.5` | `43.6` | `25.3 / 6.72 / 14.82` | `324` | `213` | `64` |

## 3. Otimizações Aplicadas para 4 GB VRAM e 8 GB RAM

- **Streaming de chunks em GPU (`D3D12Renderer.cs`)**: limite de `MaxMeshUploadsPerFrame = 64` e `MaxRenderablesPerFrame = 2048` evita travamentos ao abrir terrenos de `256` ou `1024` chunks e impede estouro do pool de constantes dinâmicas.
- **Descarte adiado seguro de Vertex/Index Buffers (`D3D12MeshResource.cs`)**: buffers antigos substituídos durante a edição em tempo real são mantidos em fila até o `WaitForGpu()` do fim do frame, eliminando *DEVICE_REMOVED* durante traços contínuos.
- **Histórico em patches diferenciais (`TerrainHistory`)**: armazena apenas as amostras alteradas (com limite de `128 MB` / `120` operações) em vez de clonar o heightfield inteiro a cada pincelada.
- **Saída limpa abaixo do teto de hardware**: mesmo no cenário `4 × 4 km` (`2049 × 2049`, `1024` chunks), o processo consome `324 MB` de RAM total e `213 MB` de VRAM, mantendo tempo de GPU de `6.72 ms`.
