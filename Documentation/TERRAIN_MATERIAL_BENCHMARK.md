# TERRAIN MATERIAL BENCHMARK — NVIDIA GeForce GTX 1650 (Real Telemetry)

- **GPU**: `NVIDIA GeForce GTX 1650` (`3935 MB` VRAM dedicada).
- **Fonte dos dados**: `Screenshots/TerrainMaterialQuality/Performance/benchmark_results.json` coletado via evento real `engine.telemetry` em `Engine.exe --cdp --material-validation`.
- **Diagnóstico de textura carregada**: `Albedo 4096×4096 (13 mips sRGB)`, `Normal 4096×4096 (13 mips Linear)`, `Packed Rough/AO/Height 4096×4096 (13 mips Toksvig)`, `WeightMap 512×512`, `Estimated VRAM = 269.484.028 bytes (~257,0 MB)`.

> **Nota metodológica de transparência**: durante a execução automatizada, os testes `01` a `06` mediram a viewport em **`702×494`** (`VRAM usada: 403 MB`), enquanto a partir do teste `07` a `14` a janela/painel foi redimensionada para **`250×250`** (`VRAM usada: 382 MB`). Os dois blocos estão separados abaixo para não comparar resoluções distintas como se fossem idênticas.

## Grupo A — Viewport `702×494` (`VRAM = 403 MB`)
| Caso | FPS Médio | 1% Low (FPS) | GPU Frame (ms) | CPU Frame (ms) | RAM (MB) |
|---|---:|---:|---:|---:|---:|
| `01_Original_Baseline` (Aniso 2×, sem Multi-Scale/Anti-Tiling/POM) | 48,17 | 27,94 | 7,727 | 3,151 | 82 |
| `02_Mipmaps_Corrigidos` (`MipBias 0.0`, 13 mips sRGB/Toksvig) | 48,45 | 24,99 | 7,569 | 3,235 | 86 |
| `03_Anisotropic_16x` | 49,59 | 25,41 | 7,592 | 2,856 | 90 |
| `04_MultiScale` (Near + Medium + Macro) | 55,34 | 24,62 | 7,745 | 2,928 | 93 |
| `05_Hex_AntiTiling` (3-tap + gradient rotation + contraste) | 61,35 | 27,64 | 8,109 | 2,774 | 96 |
| `06_Macro_Variation` (FBM + Domain Warping) | 42,39 | 27,28 | 7,974 | 3,378 | 96 |

## Grupo B — Viewport `250×250` (`VRAM = 382 MB`)
| Caso / Preset | FPS Médio | 1% Low (FPS) | GPU Frame (ms) | CPU Frame (ms) | RAM (MB) |
|---|---:|---:|---:|---:|---:|
| `07_Detail_Normal_RNM` | 56,62 | 22,92 | 5,061 | 4,932 | 83 |
| `08_POM_Adaptativo_16` | 70,74 | 27,98 | 5,470 | 3,863 | 84 |
| `09_Triplanar_Encostas` | 64,11 | 34,65 | 6,241 | 7,892 | 84 |
| `10_Preset_Baixo` (Aniso 4×) | 66,64 | 34,72 | 4,626 | 8,128 | 85 |
| `11_Preset_Medio` (Aniso 8×, Hex + RNM) | 67,76 | 30,76 | 5,912 | 6,516 | 78 |
| `12_Preset_GTX1650_Otimizado` (Aniso 8×, 4K, Multi-Scale, POM 16) | 73,46 | 30,34 | 6,606 | 5,462 | 91 |
| `13_Preset_Alto` (Aniso 16×, POM 28) | 67,45 | 30,43 | 4,573 | 6,729 | 90 |
| `14_Preset_Ultra` (Aniso 16×, POM 48, 4K) | 62,59 | 42,46 | 5,699 | 10,360 | 92 |

## Observações de Hardware (GTX 1650)
- Mesmo com todas as texturas 4K (`4096×4096`, 13 mips completos, ~257 MB para o conjunto PBR + weight map), o consumo total medido de VRAM ficou em `382 – 403 MB` (~10% da VRAM total de `3.935 MB`), mantendo folga ampla para atmosfera, nuvens volumétricas e froxels.
- Nos testes visuais da cena completa (`702×494`, como visto na barra de status de `NearDistance/01_dist_0_5m.png` e `POM/03_pom_48_selfshadow.png`), o preset `GTX 1650 Otimizado` entregou **`61.9 – 62.1 FPS` (`GPU 7.0 – 10.6 ms`)** com POM ativo em close-up.
