# Performance — Refinamento de Névoa Volumétrica (`Benchmarks\VolumetricFog\phase5_benchmark.json`)

## Hardware e Configuração

- **Hardware**: Dell G15 5510 — Intel Core i5-10500H, **NVIDIA GeForce GTX 1650 (`3935 MB` VRAM)**, Windows 11 x64
- **Cenário de Validação**: Terreno 1×1 km + Caixa de Cornell + Colunas + Pórtico Leste + Esferas PBR + Nuvens Volumétricas Cumulus + God Rays Froxel (`43.748` triângulos, `34` draw calls, `VSync = false`, 120 frames medidos por caso após 20 frames de aquecimento).

---

## Comparativo: Implementação Anterior (Fase 5 Inicial) vs Nova Implementação Refinada

| Resolução | Cenário | FPS Antes | FPS Depois | GPU ms (Depois) | Injeção Volumétrica | VRAM |
|---|---|---:|---:|---:|---:|---:|
| **702×494** | Base sem Névoa | 203,2 | **172,0** | 2,91 ms | — | 135 MB |
| **702×494** | 5 Volumes Locais Mistos | 214,9 | **141,8** | 3,55 ms | 0,481 ms | 135 MB |
| **702×494** | GTX 1650 Otimizado | 218,6 | **114,5** | 4,90 ms | 1,452 ms | 135 MB |
| **1280×720** | Base sem Névoa | 181,0 | **129,0** | 5,53 ms | — | 183 MB |
| **1280×720** | 5 Volumes Locais Mistos | 164,4 | **153,9** | 6,46 ms | 0,522 ms | 183 MB |
| **1280×720** | GTX 1650 Otimizado | 136,9 | **89,7** | 8,42 ms | 1,489 ms | 183 MB |
| **1920×1080** | Base sem Névoa | 102,8 | **75,6** | 10,30 ms | — | 275 MB |
| **1920×1080** | 1 Volume Local | 95,3 | **82,2** | 11,79 ms | 0,219 ms | 275 MB |
| **1920×1080** | 5 Volumes Locais Mistos | 93,9 | **85,0** | 11,69 ms | 0,544 ms | 275 MB |
| **1920×1080** | 20 Volumes Locais | 85,9 | **77,2** | 12,78 ms | 1,632 ms | 275 MB |
| **1920×1080** | 50 Volumes Locais (Stress) | 72,3 | **66,1** | 15,09 ms | 3,924 ms | 275 MB |
| **1920×1080** | **GTX 1650 Otimizado** | **76,9** | **65,2** | **15,26 ms** | **1,542 ms** | **275 MB** |

*(Observação: o acréscimo de ~`0,69 ms` no passe `Volumétrico Injeção` em 1080p vem das 4 amostras de Domain Warping 3D + Detail Noise + SDF orgânico em `FogVolumes.hlsli`; o consumo de VRAM e RAM permaneceu em **275 MB VRAM** e **45–96 MB RAM** em 1080p, sem alocação de novas texturas 3D).*

## Tabela Completa em 1920 × 1080 (Nova Implementação — `phase5_benchmark.json`)

| Caso / Preset | FPS Médio | 1% Low | Frametime Total | GPU | CPU | RAM | VRAM | Injeção | Integração | Composição |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Base sem Névoa (0 volumes) | 75,6 | 24,7 | 13,232 ms | 10,30 ms | 2,03 ms | 50 MB | 275 MB | — | — | — |
| Névoa Global | 61,6 | 14,8 | 16,244 ms | 12,32 ms | 3,25 ms | 49 MB | 275 MB | 1,220 ms | 0,054 ms | 0,759 ms |
| 1 Volume Local | 82,2 | 53,2 | 12,167 ms | 11,79 ms | 3,53 ms | 51 MB | 275 MB | 0,219 ms | 0,058 ms | 0,823 ms |
| 5 Volumes Locais Mistos | 85,0 | 54,0 | 11,763 ms | 11,69 ms | 2,98 ms | 38 MB | 275 MB | 0,544 ms | 0,058 ms | 0,776 ms |
| 20 Volumes Locais | 77,2 | 61,0 | 12,955 ms | 12,78 ms | 4,61 ms | 39 MB | 275 MB | 1,632 ms | 0,059 ms | 0,783 ms |
| 50 Volumes Locais | 66,1 | 53,6 | 15,136 ms | 15,09 ms | 7,80 ms | 40 MB | 275 MB | 3,924 ms | 0,059 ms | 0,779 ms |
| Volumes Sobrepostos Coloridos | 84,5 | 51,5 | 11,838 ms | 11,61 ms | 4,64 ms | 41 MB | 275 MB | 0,418 ms | 0,059 ms | 0,781 ms |
| Névoa + God Rays | 65,0 | 33,7 | 15,395 ms | 15,19 ms | 6,01 ms | 44 MB | 275 MB | 1,408 ms | 0,057 ms | 3,203 ms |
| Névoa + Sombras Sol/Nuvens | 64,0 | 32,9 | 15,622 ms | 15,18 ms | 3,85 ms | 44 MB | 275 MB | 1,458 ms | 0,056 ms | 3,198 ms |
| Qualidade: Low | 71,3 | 44,1 | 14,021 ms | 14,03 ms | 4,15 ms | 44 MB | 264 MB | 0,653 ms | 0,025 ms | 2,828 ms |
| Qualidade: Medium | 65,3 | 42,9 | 15,314 ms | 15,23 ms | 8,07 ms | 44 MB | 275 MB | 1,522 ms | 0,055 ms | 3,160 ms |
| Qualidade: High | 61,3 | 52,3 | 16,324 ms | 16,33 ms | 9,68 ms | 45 MB | 285 MB | 2,457 ms | 0,105 ms | 3,217 ms |
| Qualidade: Ultra | 47,8 | 39,0 | 20,926 ms | 20,90 ms | 14,50 ms | 44 MB | 357 MB | 6,769 ms | 0,368 ms | 3,216 ms |
| **Qualidade: GTX 1650 Otimizado** | **65,2** | **51,3** | **15,332 ms** | **15,26 ms** | **8,35 ms** | **45 MB** | **275 MB** | **1,542 ms** | **0,056 ms** | **3,148 ms** |
