# Universal PBR V3.1 — Benchmark, Complexidade de Shader e Validação DX12

## 1. Ambiente de Hardware e Execução
- **GPU**: NVIDIA GeForce GTX 1650 (`3935 MB` VRAM dedicada)
- **API Gráfica**: DirectX 12 (`Vortice.Windows`)
- **Predefinição avaliada pelo `BenchmarkRunner.RunTerrainBenchmark`**: `GraphicsPreset.Gtx1650Optimized`, medição estacionária de `300` frames por caso.
- **Arquivos JSON gerados e preservados**:
  - `Screenshots/UniversalPBR/V3_1/Performance/terrain_benchmark_1280x720.json`
  - `Screenshots/UniversalPBR/V3_1/Performance/terrain_benchmark_1920x1080.json`

> [!NOTE]
> **Escopo exato do benchmark**: `BenchmarkRunner.RunTerrainBenchmark` (`src/Engine.Editor/BenchmarkRunner.cs`, linhas 500–657) renderiza terreno com material quadriculado (`IsCheckerboard = true`) para medir escalabilidade de geometria, LOD, chunks e frame times de CPU/GPU em paralelo (escopos separados — **não somados**). Ablação isolada por técnica dentro do shader PBR (`Terra` 4K) não possui runner próprio separado no `BenchmarkRunner`; por isso, os custos abaixo refletem o runner oficial existente somado à contagem estática de slots compilados do `PbrLit.hlsl`.

---

## 2. Resultados Medidos — 1280×720 (`terrain_benchmark_1280x720.json`)

| Terreno | Resolução / Chunks | FPS Idle | FPS 1% Low | Esculpir / Suavizar / Câmera (FPS) | FrameTime (ms) | GPU (ms) | CPU (ms) | RAM (MB) | VRAM (MB) |
|---|---|---:|---:|---|---:|---:|---:|---:|---:|
| `500 × 500 m` | `257` / `16` | `60.5` | `52.1` | `34.3` / `91.4` / `60.6` | `16.58` | `7.64` | `11.51` | `190` | `193` |
| `1 × 1 km` | `513` / `64` | `60.8` | `56.8` | `59.9` / `60.4` / `60.3` | `16.63` | `8.2` | `12.88` | `224` | `202` |
| `2 × 2 km` | `1025` / `256` | `61.5` | `57` | `60` / `60.1` / `59.8` | `16.6` | `8.67` | `12.94` | `265` | `221` |
| `4 × 4 km` | `2049` / `1024` | `61.3` | `56.8` | `60` / `60.2` / `53.6` | `16.61` | `9.17` | `12.99` | `348` | `255` |

---

## 3. Resultados Medidos — 1920×1080 (`terrain_benchmark_1920x1080.json`)

| Terreno | Resolução / Chunks | FPS Idle | FPS 1% Low | Esculpir / Suavizar / Câmera (FPS) | FrameTime (ms) | GPU (ms) | CPU (ms) | RAM (MB) | VRAM (MB) |
|---|---|---:|---:|---|---:|---:|---:|---:|---:|
| `500 × 500 m` | `257` / `16` | `60.9` | `57` | `59.8` / `60.6` / `60.4` | `16.61` | `14.98` | `12.72` | `222` | `288` |
| `1 × 1 km` | `513` / `64` | `61` | `53.6` | `59.9` / `60.3` / `60.3` | `16.57` | `16.52` | `12.64` | `248` | `297` |
| `2 × 2 km` | `1025` / `256` | `61.4` | `51.2` | `59.4` / `60.8` / `59.8` | `16.33` | `11.56` | `12.11` | `320` | `315` |
| `4 × 4 km` | `2049` / `1024` | `61` | `51.6` | `58.5` / `59.8` / `48.4` | `16.36` | `11.98` | `12.13` | `349` | `349` |

*Observação de telemetria*: GPU e CPU são medidos de forma concorrente por frame (em milissegundos paralelos); não devem ser somados linearmente nem usados para extrapolar FPS em cenas com shaders PBR completos de múltiplos materiais.

---

## 4. Compilação HLSL e Contagem de Instruções
- **Shader**: `Shaders/PbrLit.hlsl` (`PSMain`, target `ps_5_0`, `/O3`)
- **Resultado do compilador (`fxc.exe`)**: `exit 0`, **`4929 instruction slots`**.

---

## 5. Validação com DirectX 12 Debug Layer
- **Comando executado**: `$env:ENGINE_DX12_DEBUG = "1"` com `Engine.exe --capture-material-validation Screenshots\UniversalPBR\V3_1\Performance\dx12_debug_smoke.png --resolution 1280x720`
- **Código de saída**: `0`
- **Log inspecionado**: `Logs/engine_20261211_110302.log`
- **Resultado**: `[D3D12] D3D12 Debug Layer enabled.` registrado com criação de SwapChain (`1422x853`), compilação/inicialização de todos os sistemas (`Atmosphere`, `VolumetricCloudSystem`, `VolumetricLightingSystem`, `VolumetricFogSystem`) e captura `1280x720` concluída sem nenhum `ERROR`, `WARNING`, `CORRUPTION` ou `Exception` no log da engine. *(Nota: mensagens nativas de InfoQueue sem polling explícito vão apenas ao debugger nativo quando anexado).*
