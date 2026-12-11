# Universal PBR V3.4 — Benchmark na NVIDIA GeForce GTX 1650

Metodologia: **1.000 frames** por execução, **3 repetições** por cenário (mediana reportada), sem `ENGINE_DX12_DEBUG`.

## 1280×720 (`pbr_v34_benchmark_1280x720.json`)

| Terreno | Cenário | VSync | FPS Médio | 1% Low (FPS) | Frame (ms) | P95 (ms) | P99 (ms) | GPU (ms) |
|---|---|---|---|---|---|---|---|---|
| 2×2 km | `A_Ground079S_Original` | Off | 166,03 | 40,99 | 6,023 | 11,214 | 13,471 | 5,572 |
| 2×2 km | `B_V34_MultiLayer` | Off | 69,98 | 54,18 | 14,289 | 16,237 | 17,883 | 14,191 |
| 2×2 km | `C_V34_MultiLayer_FullLighting` | Off | 51,74 | 43,57 | 19,326 | 21,672 | 22,541 | 19,225 |
| 2×2 km | `D_FullScene_Atmo_Clouds_Fog` | Off | 58,09 | 40,79 | 17,216 | 18,985 | 20,558 | 17,119 |
| 2×2 km | `VSync_FramePacing_MultiLayer` | On | 60,20 | 52,76 | 16,610 | 17,750 | 18,324 | 15,637 |
| 4×4 km | `A_Ground079S_Original` | Off | 188,64 | 50,70 | 5,301 | 9,811 | 15,155 | 5,113 |
| 4×4 km | `B_V34_MultiLayer` | Off | 115,13 | 74,66 | 8,686 | 10,742 | 11,755 | 8,583 |
| 4×4 km | `C_V34_MultiLayer_FullLighting` | Off | 81,68 | 46,14 | 12,243 | 14,421 | 16,646 | 12,139 |
| 4×4 km | `D_FullScene_Atmo_Clouds_Fog` | Off | 71,44 | 28,79 | 13,997 | 16,425 | 23,220 | 13,802 |
| 4×4 km | `VSync_FramePacing_MultiLayer` | On | 59,46 | 29,23 | 16,817 | 25,388 | 26,932 | 15,580 |

## 1920×1080 (`pbr_v34_benchmark_1920x1080.json`)

| Terreno | Cenário | VSync | FPS Médio | 1% Low (FPS) | Frame (ms) | P95 (ms) | P99 (ms) | GPU (ms) |
|---|---|---|---|---|---|---|---|---|
| 2×2 km | `A_Ground079S_Original` | Off | 113,08 | 40,86 | 8,843 | 11,982 | 17,802 | 8,585 |
| 2×2 km | `B_V34_MultiLayer` | Off | 60,09 | 45,27 | 16,641 | 18,558 | 19,278 | 16,443 |
| 2×2 km | `C_V34_MultiLayer_FullLighting` | Off | 32,31 | 18,06 | 30,946 | 46,680 | 48,073 | 30,715 |
| 2×2 km | `D_FullScene_Atmo_Clouds_Fog` | Off | 22,93 | 19,25 | 43,617 | 49,816 | 51,274 | 43,406 |
| 2×2 km | `VSync_FramePacing_MultiLayer` | On | 38,79 | 19,28 | 25,782 | 28,839 | 40,578 | 25,597 |
| 4×4 km | `A_Ground079S_Original` | Off | 50,02 | 35,88 | 19,992 | 22,676 | 25,394 | 19,802 |
| 4×4 km | `B_V34_MultiLayer` | Off | 31,58 | 28,13 | 31,664 | 33,187 | 34,382 | 31,468 |
| 4×4 km | `C_V34_MultiLayer_FullLighting` | Off | 40,22 | 33,12 | 24,862 | 27,777 | 29,340 | 24,661 |
| 4×4 km | `D_FullScene_Atmo_Clouds_Fog` | Off | 36,63 | 29,96 | 27,300 | 30,150 | 31,819 | 27,103 |
| 4×4 km | `VSync_FramePacing_MultiLayer` | On | 40,67 | 32,25 | 24,586 | 26,921 | 29,413 | 24,385 |

## Uso de VRAM
- `layer0VramBytes`: 386.924.560 bytes (~369,0 MB)
- `secondaryLayersVramBytes`: 201.588.832 bytes (~192,2 MB, 4 camadas secundárias ativas em 2K)
- `vramBudgetBytes`: 2.888.302.592 bytes (~2.754,5 MB)
