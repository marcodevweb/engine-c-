# Performance e Benchmarks — Engine C# (Fases 2, 3, 4 e 5)

## Hardware de Referência

- **Notebook**: Dell G15 5510 (Intel Core i5-10500H, NVIDIA GeForce GTX 1650 3935 MB VRAM, Windows 11 x64)
- **API Gráfica**: DirectX 12 (`Vortice.Direct3D12` 3.8.3)
- **Build**: Release x64 (`.NET 8`)

---

## Benchmarks Reais Fase 5 — Névoa Volumétrica Global e Local (`Benchmarks/VolumetricFog/phase5_benchmark.json`)

Cenário de Validação (`43.748` triângulos, `34` draw calls, Terreno 1×1 km + Caixa de Cornell + Colunas/Pórtico + Esferas PBR + Nuvens Volumétricas Cumulus + God Rays Froxel), 20 frames de aquecimento + 120 frames medidos por caso com `VSync = false`:

### 1920 × 1080 (Full HD — Hardware GTX 1650)
| Caso / Predefinição | FPS Médio | 1% Low | Frametime Total | GPU | VRAM | Injeção | Integração | Composição |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Base sem Névoa (`0` volumes) | 102,8 | 82,0 | 9,725 ms | 9,85 ms | 275 MB | — | — | — |
| Névoa Global (`1` volume) | 91,8 | 75,8 | 10,896 ms | 10,73 ms | 275 MB | 0,623 ms | 0,055 ms | 0,501 ms |
| 1 Volume Local | 95,3 | 78,9 | 10,495 ms | 10,58 ms | 275 MB | 0,172 ms | 0,057 ms | 0,530 ms |
| 5 Volumes Locais Mistos | 93,9 | 78,1 | 10,655 ms | 10,62 ms | 275 MB | 0,405 ms | 0,057 ms | 0,510 ms |
| 20 Volumes Locais | 85,9 | 68,6 | 11,635 ms | 11,58 ms | 275 MB | 1,434 ms | 0,057 ms | 0,508 ms |
| 50 Volumes Locais (Stress) | 72,3 | 63,8 | 13,841 ms | 13,43 ms | 275 MB | 3,398 ms | 0,057 ms | 0,494 ms |
| Volumes Sobrepostos Coloridos | 94,1 | 73,2 | 10,628 ms | 10,59 ms | 275 MB | 0,337 ms | 0,056 ms | 0,518 ms |
| Névoa + God Rays | 77,2 | 55,2 | 12,948 ms | 12,87 ms | 275 MB | 0,752 ms | 0,055 ms | 2,283 ms |
| Névoa + Sombras Sol/Nuvens | 77,4 | 66,8 | 12,920 ms | 12,83 ms | 275 MB | 0,802 ms | 0,054 ms | 2,260 ms |
| Qualidade: Low | 83,0 | 68,2 | 12,048 ms | 12,05 ms | 264 MB | 0,338 ms | 0,022 ms | 1,886 ms |
| Qualidade: Medium | 76,8 | 66,6 | 13,021 ms | 12,98 ms | 275 MB | 0,856 ms | 0,055 ms | 2,284 ms |
| Qualidade: High | 73,3 | 64,8 | 13,647 ms | 13,60 ms | 285 MB | 1,450 ms | 0,104 ms | 2,271 ms |
| Qualidade: Ultra | 59,0 | 52,8 | 16,942 ms | 16,88 ms | 357 MB | 4,458 ms | 0,376 ms | 2,285 ms |
| **Qualidade: GTX 1650 Otimizado** | **76,9** | **66,7** | **13,001 ms** | **13,00 ms** | **275 MB** | **0,853 ms** | **0,057 ms** | **2,299 ms** |

### 1280 × 720 (HD)
| Caso / Predefinição | FPS Médio | 1% Low | Frametime Total | GPU | VRAM | Injeção | Integração | Composição |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Base sem Névoa (`0` volumes) | 181,0 | 118,9 | 5,525 ms | 5,35 ms | 185 MB | — | — | — |
| Névoa Global | 159,3 | 129,2 | 6,276 ms | 6,36 ms | 185 MB | 0,623 ms | 0,055 ms | 0,227 ms |
| 1 Volume Local | 171,6 | 133,0 | 5,826 ms | 5,88 ms | 185 MB | 0,164 ms | 0,055 ms | 0,229 ms |
| 5 Volumes Locais Mistos | 164,4 | 123,2 | 6,082 ms | 6,12 ms | 185 MB | 0,391 ms | 0,057 ms | 0,228 ms |
| 20 Volumes Locais | 141,3 | 101,7 | 7,078 ms | 7,11 ms | 185 MB | 1,399 ms | 0,057 ms | 0,229 ms |
| 50 Volumes Locais | 110,3 | 89,7 | 9,065 ms | 9,07 ms | 185 MB | 3,396 ms | 0,057 ms | 0,226 ms |
| Volumes Sobrepostos Coloridos | 167,1 | 123,3 | 5,984 ms | 6,09 ms | 185 MB | 0,331 ms | 0,056 ms | 0,233 ms |
| Névoa + God Rays | 139,3 | 114,9 | 7,181 ms | 7,21 ms | 185 MB | 0,739 ms | 0,053 ms | 0,976 ms |
| Qualidade: Low | 151,4 | 105,3 | 6,606 ms | 6,68 ms | 174 MB | 0,340 ms | 0,021 ms | 0,819 ms |
| Qualidade: Ultra | 90,0 | 74,0 | 11,114 ms | 11,15 ms | 267 MB | 4,357 ms | 0,369 ms | 0,985 ms |
| **Qualidade: GTX 1650 Otimizado** | **136,9** | **114,5** | **7,307 ms** | **7,35 ms** | **185 MB** | **0,846 ms** | **0,054 ms** | **0,984 ms** |

### 702 × 494 (Viewport do Editor Embutida)
- **Base sem Névoa**: `203,2 FPS` (`2,94 ms` GPU, `152 MB` VRAM)
- **5 Volumes Locais Mistos**: `214,9 FPS` (`3,45 ms` GPU; Injeção `0,369 ms`)
- **50 Volumes Locais**: `153,3 FPS` (`6,30 ms` GPU; Injeção `3,256 ms`)
- **Qualidade: GTX 1650 Otimizado (5 Locais + Global + God Rays)**: `218,6 FPS` (`4,24 ms` GPU, `152 MB` VRAM)

**Otimizações Críticas na GTX 1650**:
- `BuildGpuFogVolumes` omite volumes ocultos e volumes `100%` transparentes (`TransparencyPercent >= 99,99%`), garantindo custo `0` de GPU.
- `D3D12VolumetricFogSystem` aplica culling por distância e ordena volumes antes do upload para o `StructuredBuffer` de 64 entradas (`20 KB` em GPU).
- Reutilização da textura 3D `BaseShapeNoise` existente com `0 MB` adicionais de textura 3D de ruído para névoa.

---

## Histórico Comparativo — Fase 4 (`Benchmarks/VolumetricLighting/phase4_benchmark.json`)
- Em **1920 × 1080 (`GTX 1650 Otimizado`)**: `93,9 FPS` (`10,60 ms` GPU, `283 MB` VRAM, Volumétrico `1,045 ms`).
- Em **1280 × 720 (`GTX 1650 Otimizado`)**: `170,2 FPS` (`5,86 ms` GPU, `181 MB` VRAM, Volumétrico `0,732 ms`).

## Histórico Comparativo — Fases 2 e 3
- **Fase 3 (`Benchmarks/VolumetricClouds/phase3_benchmark.json`)**: `98,1 FPS` em 1080p (`10,22 ms` GPU, `266 MB` VRAM).
- **Fase 2 (`Benchmarks/phase2_benchmark.json`)**: `133,2 FPS` em 1080p (`4,69 ms` GPU).
