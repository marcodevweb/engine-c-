# Universal PBR V3.2 — Benchmark Real (Terra 4K, DirectX 12, GTX 1650)

## 1. Configuração Real Executada
- **Hardware**: NVIDIA GeForce GTX 1650 (`3935 MB` VRAM dedicada)
- **Runner dedicado**: `Engine.exe --benchmark-pbr --resolution <WxH>` (`src/Engine.Editor/BenchmarkRunner.cs`)
- **Material carregado na GPU**: **`Terra` (`Ground079S`) em resolução real `4096×4096`** (`Albedo 4096×4096`, `Normal BC5 4096×4096`, `Packed Rough/AO/Height 4096×4096`, `369 MB` de VRAM de material, `IsCheckerboard = false`, `HasPaintedPbrLayer = true`).
- **Arquivos JSON**:
  - [pbr_benchmark_1280x720.json](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/UniversalPBR/V3_2/Benchmarks/pbr_benchmark_1280x720.json)
  - [pbr_benchmark_1920x1080.json](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/UniversalPBR/V3_2/Benchmarks/pbr_benchmark_1920x1080.json)

---

## 2. Resultados Reais — 1280×720 (`pbr_benchmark_1280x720.json`)

### Terreno 2 × 2 km (`1025`, `86` draw calls estático / `7` movimento, `324.352` tris)
| Técnica / Cenário | FPS Médio | FPS Mín | 1% Low | FrameTime (ms) | P95 / P99 (ms) | GPU (ms) | CPU (ms) | VRAM (MB) |
|---|---:|---:|---:|---:|---|---:|---:|---:|
| `PBR Convencional` *(1º passe, aquecimento frio)* | `80.4` | `8.9` | `8.9` | `12.43` | `16.98` / `112.39` | `1.47` | `1.49` | `589` |
| `PBR + Anti-Tiling (Hex)` | `117.1` | `45.8` | `45.8` | `8.54` | `10.75` / `21.83` | `1.53` | `1.28` | `589` |
| `PBR + Multiescala` | `115.7` | `71.3` | `71.3` | `8.64` | `11.14` / `14.03` | `1.53` | `1.16` | `589` |
| `PBR + Triplanar` | `158.0` | `110.2` | `110.2` | `6.33` | `8.40` / `9.07` | `1.53` | `0.75` | `589` |
| `PBR + POM` | `142.7` | `65.2` | `65.2` | `7.01` | `9.94` / `15.34` | `1.43` | `1.15` | `589` |
| `PBR + Multi-Camadas` | `165.8` | `84.2` | `84.2` | `6.03` | `9.26` / `11.88` | `1.40` | `0.76` | `589` |
| `PBR Completo (Estático, VSync Off)` | **`185.5`** | `139.6` | `139.6` | `5.39` | `6.19` / `7.16` | `1.41` | `0.81` | `589` |
| `PBR Completo (Movimento, VSync Off)` | **`184.1`** | `128.5` | `128.5` | `5.43` | `7.01` / `7.78` | `0.68` | `0.62` | `589` |
| `PBR Completo (Estático, VSync On)` | **`60.2`** | `51.7` | `51.7` | `16.61` | `17.54` / `19.36` | `1.59` | `12.64` | `589` |

### Terreno 4 × 4 km (`2049`, `280` draw calls estático, `534.464` tris)
| Técnica / Cenário | FPS Médio | FPS Mín | 1% Low | FrameTime (ms) | P95 / P99 (ms) | GPU (ms) | CPU (ms) | VRAM (MB) |
|---|---:|---:|---:|---:|---|---:|---:|---:|
| `PBR Convencional` *(1º passe, cache frio)* | `141.6` | `11.8` | `11.8` | `7.06` | `6.74` / `85.03` | `1.72` | `1.02` | `622` |
| `PBR + Anti-Tiling (Hex)` | `173.0` | `109.7` | `109.7` | `5.78` | `7.16` / `9.12` | `1.82` | `1.03` | `622` |
| `PBR + Multiescala` | `162.3` | `103.0` | `103.0` | `6.16` | `8.37` / `9.70` | `1.83` | `1.22` | `622` |
| `PBR + Triplanar` | `172.0` | `146.8` | `146.8` | `5.81` | `6.60` / `6.81` | `1.82` | `1.02` | `622` |
| `PBR + POM` | `159.6` | `113.3` | `113.3` | `6.26` | `7.78` / `8.82` | `1.83` | `1.04` | `622` |
| `PBR + Multi-Camadas` | `179.0` | `125.5` | `125.5` | `5.59` | `6.48` / `7.97` | `1.88` | `0.94` | `622` |
| `PBR Completo (Estático, VSync Off)` | **`179.1`** | `140.6` | `140.6` | `5.58` | `6.32` / `7.11` | `1.88` | `0.96` | `622` |
| `PBR Completo (Movimento, VSync Off)` | **`181.1`** | `135.7` | `135.7` | `5.52` | `6.58` / `7.37` | `0.68` | `0.73` | `622` |
| `PBR Completo (Estático, VSync On)` | **`60.2`** | `53.9` | `53.9` | `16.62` | `17.60` / `18.56` | `2.04` | `11.89` | `622` |

---

## 3. Resultados Reais — 1920×1080 (`pbr_benchmark_1920x1080.json`)

### Terreno 2 × 2 km (`1025`, `86` draw calls estático, `324.352` tris)
| Técnica / Cenário | FPS Médio | FPS Mín | 1% Low | FrameTime (ms) | P95 / P99 (ms) | GPU (ms) | CPU (ms) | VRAM (MB) |
|---|---:|---:|---:|---:|---|---:|---:|---:|
| `PBR Convencional` | `121.9` | `97.5` | `97.5` | `8.20` | `9.93` / `10.26` | `1.70` | `1.20` | `683` |
| `PBR + Anti-Tiling (Hex)` | `128.4` | `100.2` | `100.2` | `7.79` | `9.63` / `9.98` | `1.80` | `1.04` | `683` |
| `PBR + Multiescala` | `127.5` | `93.8` | `93.8` | `7.84` | `10.00` / `10.67` | `1.80` | `1.11` | `683` |
| `PBR + Triplanar` | `137.7` | `87.5` | `87.5` | `7.26` | `9.62` / `11.43` | `1.80` | `0.93` | `683` |
| `PBR + POM` | `143.9` | `102.7` | `102.7` | `6.95` | `8.38` / `9.74` | `1.80` | `0.90` | `683` |
| `PBR + Multi-Camadas` | `143.3` | `59.5` | `59.5` | `6.98` | `8.99` / `16.80` | `1.85` | `0.94` | `683` |
| `PBR Completo (Estático, VSync Off)` | **`148.0`** | `96.7` | `96.7` | `6.76` | `8.63` / `10.34` | `1.87` | `1.06` | `683` |
| `PBR Completo (Movimento, VSync Off)` | **`150.6`** | `77.6` | `77.6` | `6.64` | `8.51` / `12.89` | `1.04` | `0.76` | `683` |
| `PBR Completo (Estático, VSync On)` | **`60.2`** | `55.9` | `55.9` | `16.62` | `17.41` / `17.88` | `1.91` | `12.66` | `683` |

### Terreno 4 × 4 km (`2049`, `280` draw calls estático, `534.464` tris)
| Técnica / Cenário | FPS Médio | FPS Mín | 1% Low | FrameTime (ms) | P95 / P99 (ms) | GPU (ms) | CPU (ms) | VRAM (MB) |
|---|---:|---:|---:|---:|---|---:|---:|---:|
| `PBR Convencional` | `126.4` | `12.3` | `12.3` | `7.91` | `9.83` / `81.04` | `2.19` | `1.36` | `716` |
| `PBR + Anti-Tiling (Hex)` | `149.8` | `81.8` | `81.8` | `6.68` | `9.07` / `12.22` | `2.39` | `1.51` | `716` |
| `PBR + Multiescala` | `157.3` | `119.7` | `119.7` | `6.36` | `7.66` / `8.36` | `2.40` | `1.51` | `716` |
| `PBR + Triplanar` | `157.6` | `117.0` | `117.0` | `6.35` | `8.18` / `8.55` | `2.40` | `1.59` | `716` |
| `PBR + POM` | `152.5` | `96.3` | `96.3` | `6.56` | `8.49` / `10.38` | `2.40` | `1.46` | `716` |
| `PBR + Multi-Camadas` | `138.1` | `96.9` | `96.9` | `7.24` | `9.78` / `10.32` | `2.52` | `1.58` | `716` |
| `PBR Completo (Estático, VSync Off)` | **`150.4`** | `107.6` | `107.6` | `6.65` | `8.66` / `9.30` | `2.56` | `1.51` | `716` |
| `PBR Completo (Movimento, VSync Off)` | **`120.5`** | `76.1` | `76.1` | `8.30` | `11.75` / `13.14` | `1.04` | `0.91` | `717` |
| `PBR Completo (Estático, VSync On)` | **`60.2`** | `55.5` | `55.5` | `16.62` | `17.60` / `18.02` | `2.69` | `12.80` | `717` |

**Observações metodológicas**:
- O benchmark PBR roda sem nuvens/neblina volumétrica para isolar o custo do material 4K (`~1.70 -> 1.87 ms` GPU em `2×2 km`, `~2.19 -> 2.56 ms` GPU em `4×4 km` a `1080p`), superando amplamente a meta de `30 FPS` e atingindo `~148–150 FPS` (sem VSync) e `60.2 FPS` (com VSync) na GTX 1650 (`683–717 MB` de VRAM total).
- Picos de P99 no primeiro caso (`PBR Convencional`) refletem residência inicial de recursos/caches na GPU na troca de terreno.
