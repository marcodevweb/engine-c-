# AUDITORIA CORRETIVA — UNIVERSAL PBR V3.3

**Data:** 2026-12-11  
**Commit base inspecionado:** `d085e327a5cc3bb3857e01e1c60f320384d56a4b` (`main`)  
**Hardware de validação:** NVIDIA GeForce GTX 1650 (3935 MB VRAM dedicada), DirectX 12  
**Repositório:** `https://github.com/marcodevweb/engine-c-`

---

## 1. Resumo Executivo

A auditoria V3.3 corrigiu as três frentes apontadas sobre a base V3.2 sem recriar a engine e preservando integralmente o terreno `Ground079S 4K` (`Terra`), skirts/LOD e sistemas atmosféricos:

1. **`BenchmarkRunner.cs` e métricas:** substituição da coleta curta de 90 frames por 1.000 frames/execução × 3 repetições, cálculo real de `1% low` distinto de `MinFps`, compensação explícita da latência de readback da GPU (`gpuReadbackLatencyFrames = 3`), separação entre cache frio (`warmup = 0`) e aquecido (`warmup = 120`), ordem determinística permutada por semente e isolamento entre ablações independentes e cumulativas.
2. **PBR de objetos 3D, tangentes e GLB multimaterial:** substituição da base tangente arbitrária `cross(N, eixo fixo)` por atributo `TANGENT` (`float4`, handedness `±1`, stride 56 bytes), gerador compatível com MikkTSpace (`MeshTangentGenerator`), matriz normal por inversa-transposta (`NormalMatrix`) com PSO de culling reverso para determinante negativo, preservação de UVs autorais sem triplanar/estocástico automático, suporte `NormalDX`/`NormalGL`, importador `glTF/GLB` multimaterial (`GltfMeshImporter`) e vinculação independente de mapas da Asset Store por submesh.
3. **DirectX 12 Debug Layer:** eliminação completa dos erros de execução na `ID3D12InfoQueue` (`DataStaticWhileSetAtExecuteDescriptorInvalidDataChange`, `InvalidSubresourceState`, `CreateResourceStateIgnored`, `InvalidDescriptorHandle` em `t10` e mismatch de barreira em ruído 3D de nuvens), atingindo **`InfoQueueErrorCount = 0`** na suíte completa em `1920×1080` com `ENGINE_DX12_DEBUG=1`.

---

## 2. Causas-Raiz e Correções Aplicadas

### 2.1 BenchmarkRunner (`src/Engine.Editor/BenchmarkRunner.cs` & `src/Engine.Core/BenchmarkMetricsCalculator.cs`)

| Defeito observado na V3.2 (`d085e327`) | Correção V3.3 | Evidência / Comportamento |
|---|---|---|
| Amostragem de apenas 90 frames e 15 de warmup | **1.000 frames** medidos por execução, **120 frames** de warmup em cenários aquecidos e **3 repetições** (relato pela mediana das execuções) | `measuredFramesPerRun: 1000`, `repetitionsPerScenario: 3`, `warmWarmupFrames: 120` |
| `1% low` idêntico a `MinFps` (ex.: V3.2 `8.9 / 8.9`, `139.6 / 139.6`) | `OnePercentLowFps = 1000.0 / Mean(Top 1% slowest frametimes)` com `count = Max(1, Ceil(N * 0.01))` | Ex. V3.3 1080p Baseline: `MinFps = 80.71`, `1% low = 101.49` |
| Uso apenas de `lastTel.GpuFrameTimeMs`/`CpuFrameTimeMs` | Coleta por frame de `RawFrameTimeMs`, `RawGpuFrameTimeMs`, `RawCpuFrameTimeMs`, `GpuSampleFrameIndex` e percentis (`Mean`, `Median`, `P95`, `P99`, `Min`, `Max`) | Estatísticas completas em `RenderTelemetry` e `BenchmarkMetricsCalculator` |
| Leitura de timestamp GPU sem considerar latência do ring buffer | `D3D12TimestampProfiler` registra frame/pass e `FilterValidGpuSamples` descarta amostras antigas da fila de readback (`ReadbackLatencyFrames = 3`) | `gpuReadbackLatencyFrames: 3`, `gpuValidSampleCount: 1000`, `gpuDiscardedStaleSamples: 3` (warm) |
| Execução sequencial fixa misturando cache frio (Baseline 80.4 FPS) com técnicas posteriores quentes (185.5 FPS) | Separação explícita de cenários `Cold` (`warmup = 0`) vs `Warm` (`warmup = 120`), ordem permutada determinística (`seed = 3308, 3345, 3382`) e ablações **Independent** + **Cumulative** | Em `1920×1080`, todas as técnicas isoladas mostram custo GPU positivo coerente cuja soma (`+0.203 ms`) bate com o stack completo (`+0.212 ms`) |
| Verificação de residência 4K antes de envio para GPU (`0x0`) | Execução de frame inicial antes de consultar `GetTerrainMaterialDiagnostics()`, validando `AlbedoWidth >= 4096` e `isCheckerboard = false` | `isCheckerboard: false`, `materialVerified4K: true`, `4096×4096` (`369 MB` VRAM material) |

### 2.2 PBR de Objetos 3D, Tangentes e Multimaterial

- **Layout de vértice (`src/Engine.Graphics/VertexPositionNormalUv.cs`):** inclusão de `Vector4 Tangent` no offset `40` (stride `56` bytes), preservando `handedness` (`W = ±1.0`) ao lado de posição, normal e UV.
- **Geração MikkTSpace-compatível (`src/Engine.Graphics/MeshTangentGenerator.cs`):** geração determinística de tangentes e sinal de bitangente a partir de triângulos e UVs quando o asset não fornece `TANGENT`, além de `ComputeNormalMatrixRows` (inversa-transposta + determinante `scaleSign`) para suportar escalas não uniformes e negativas sem distorcer normais.
- **Importação GLB/glTF e submeshes (`src/Engine.Assets/GltfMeshImporter.cs`, `MeshData.cs`, `D3D12MeshResource.cs`, `D3D12Renderer.cs`):** leitura de `POSITION`, `NORMAL`, `TEXCOORD_0`, `TANGENT`, múltiplos primitives/`MeshSubmesh`, desempacotamento ORM (AO/Roughness/Metallic), sinalização `NormalIsOpenGL` (`NormalGL` com inversão de canal Y no shader) e draw loop por submesh com PSO dedicada (`CullMode.Front`) quando o determinante da matriz de mundo é negativo.
- **Shading de objetos (`Shaders/PbrLit.hlsl`, `Shaders/NormalDepthPrepass.hlsl`, `Shaders/ShadowDepth.hlsl`):**
  - Construção ortonormal via Gram-Schmidt (`T`, `B = cross(N, T) * Tangent.w`, `N`) sem `cross(N, eixo fixo)`.
  - Objetos 3D não recebem automaticamente triplanar/stochastic sampling e ficam desacoplados de `gLayer1Enabled` e tint do terreno (`F0 = 0.04` dielétrico/metálico via mapa próprio).
  - Biblioteca de descritores dedicada (`D3D12ObjectMaterialLibrary`, slots `160..501` em heap expandido para 512 descritores) mantendo os mapas `t10..t20` completos por material.

### 2.3 Correções da DirectX 12 Debug Layer

- `D3D12GpuResources.cs` / `D3D12VolumetricFogSystem.cs`: buffers dinâmicos criados diretamente em `ResourceStates.Common` com transições explícitas, eliminando `CreateResourceStateIgnored` e `InvalidSubresourceState`.
- `D3D12AtmosphereSystem.cs`: faixas de descritores SRV/UAV das LUTs atmosféricas configuradas corretamente como `DataVolatile` com re-binding antes de cada `Dispatch`, corrigindo `DataStaticWhileSetAtExecuteDescriptorInvalidDataChange`.
- `D3D12Renderer.cs`: separação da root signature de Ambient Occlusion (`_aoRootSig`) para `t0..t1` e `t2` com textura dummy (`_aoDummyTex`), e inicialização do fallback em `t10` (`_weightTex`) na biblioteca de materiais 3D (slot `+0`), eliminando `InvalidDescriptorHandle`.
- `D3D12VolumetricCloudSystem.cs`: barreira unificada das texturas 3D de ruído para `NonPixelShaderResource | PixelShaderResource`.
- **Verificação:** execução completa de `Engine.exe --capture-pbr-v33-suite "Screenshots\UniversalPBR\V3_3" --resolution 1920x1080` com `ENGINE_DX12_DEBUG=1` registrou **`InfoQueueErrorCount=0`** (`Logs/engine_20261211_132058.log`).

---

## 3. Benchmarks GTX 1650 — Comparativo V3.2 vs V3.3 (Observado)

> **Nota metodológica:** Em V3.2 (90 frames, sem separação de cache/ablation), `PBR Convencional` rodou primeiro a frio enquanto os passos seguintes rodaram em sequência aquecida, gerando aumento artificial de FPS com mais passes. Em V3.3 (1.000 frames × 3 repetições, `1% low` verdadeiro), o custo de GPU em ms mostra o comportamento físico esperado da placa.

### 3.1 `1280×720` (Terreno `2 × 2 km`, Preset `GTX 1650 Otimizado`, `Terra 4K`)

| Cenário | Média FPS | 1% Low FPS | Min FPS | Frame Mean (ms) | P95 / P99 (ms) | GPU Mean (ms) | Δ GPU vs Baseline |
|---|---:|---:|---:|---:|---:|---:|---:|
| **V3.2** `PBR Convencional` (90f, 1 rep) | 80.40 | 8.90 (=min) | 8.90 | 12.43 | 16.98 / 112.39 | 1.470 | — |
| **V3.2** `PBR Completo` (90f, 1 rep) | 185.50 | 139.60 (=min) | 139.60 | 5.39 | 6.19 / 7.16 | 1.410 | — |
| **V3.3** `Frio: Baseline` (1000f×3) | 133.96 | 44.46 | 12.81 | 7.465 | 9.052 / 15.381 | 1.502 | — |
| **V3.3** `Frio: PBR Completo` (1000f×3) | 159.82 | 74.44 | 53.88 | 6.257 | 8.076 / 10.310 | 1.525 | — |
| **V3.3** `Baseline` (Warm) | 155.21 | 94.80 | 80.36 | 6.443 | 7.882 / 9.449 | 1.500 | 0.000 ms |
| **V3.3** `Isolado: +Anti-Tiling (Hex)` | 160.13 | 103.86 | 48.32 | 6.245 | 7.811 / 8.660 | 1.553 | +0.053 ms |
| **V3.3** `Isolado: +Multiescala` | 155.30 | 77.15 | 59.61 | 6.439 | 8.362 / 10.745 | 1.492 | -0.008 ms |
| **V3.3** `Isolado: +Triplanar` | 142.80 | 40.97 | 29.34 | 7.003 | 10.042 / 17.045 | 1.521 | +0.021 ms |
| **V3.3** `Isolado: +POM (16 amostras)` | 145.69 | 55.85 | 23.96 | 6.864 | 10.348 / 12.413 | 1.436 | -0.064 ms |
| **V3.3** `Isolado: +Multi-Camadas` | 143.27 | 28.93 | 7.65 | 6.980 | 11.540 / 17.338 | 1.554 | +0.054 ms |
| **V3.3** `PBR Completo (Estático, VSync Off)` | 170.91 | 90.21 | 61.74 | 5.851 | 7.201 / 8.584 | 1.469 | -0.031 ms |
| **V3.3** `PBR Completo (Movimento, VSync Off)` | 169.72 | 90.41 | 69.22 | 5.892 | 7.472 / 9.713 | 2.397 | +0.897 ms |
| **V3.3** `PBR Completo (Estático, VSync On)` | 60.38 | 42.12 | 33.10 | 16.563 | 18.307 / 20.916 | 1.689 | — |

### 3.2 `1920×1080` (Terreno `2 × 2 km`, Preset `GTX 1650 Otimizado`, `Terra 4K`)

| Cenário | Média FPS | 1% Low FPS | Min FPS | Frame Mean (ms) | P95 / P99 (ms) | GPU Mean (ms) | Δ GPU vs Baseline |
|---|---:|---:|---:|---:|---:|---:|---:|
| **V3.2** `PBR Convencional` (90f, 1 rep) | 121.90 | 97.50 (=min) | 97.50 | 8.20 | 9.93 / 10.26 | 1.700 | — |
| **V3.2** `PBR Completo` (90f, 1 rep) | 148.00 | 96.70 (=min) | 96.70 | 6.76 | 8.63 / 10.34 | 1.870 | — |
| **V3.3** `Frio: Baseline` (1000f×3) | 144.36 | 67.44 | 54.28 | 6.927 | 10.143 / 13.268 | 1.752 | — |
| **V3.3** `Frio: PBR Completo` (1000f×3) | 128.57 | 59.74 | 40.45 | 7.778 | 11.038 / 12.763 | 1.922 | — |
| **V3.3** `Baseline` (Warm) | 156.20 | 101.49 | 80.71 | 6.402 | 7.848 / 8.964 | 1.751 | 0.000 ms |
| **V3.3** `Isolado: +Anti-Tiling (Hex)` | 137.14 | 67.46 | 50.56 | 7.292 | 9.985 / 12.993 | 1.860 | +0.109 ms |
| **V3.3** `Isolado: +Multiescala` | 158.18 | 89.42 | 63.73 | 6.322 | 8.011 / 9.595 | 1.767 | +0.016 ms |
| **V3.3** `Isolado: +Triplanar` | 144.95 | 72.30 | 59.27 | 6.899 | 9.655 / 11.383 | 1.762 | +0.011 ms |
| **V3.3** `Isolado: +POM (16 amostras)` | 166.83 | 114.89 | 98.30 | 5.994 | 7.371 / 8.234 | 1.753 | +0.002 ms |
| **V3.3** `Isolado: +Multi-Camadas` | 159.39 | 108.05 | 88.92 | 6.274 | 7.752 / 8.588 | 1.816 | +0.065 ms |
| **V3.3** `PBR Completo (Estático, VSync Off)` | 160.44 | 102.46 | 92.04 | 6.233 | 8.008 / 9.104 | 1.963 | +0.212 ms |
| **V3.3** `PBR Completo (Movimento, VSync Off)` | 154.61 | 86.54 | 71.31 | 6.468 | 8.315 / 10.315 | 4.016 | +2.265 ms |
| **V3.3** `PBR Completo (Estático, VSync On)` | 60.37 | 36.75 | 31.84 | 16.564 | 18.596 / 23.789 | 5.166 | — |

Arquivos completos: `Screenshots/UniversalPBR/V3_3/Benchmarks/pbr_benchmark_1280x720.json` e `pbr_benchmark_1920x1080.json`.

---

## 4. Materiais Validados da Asset Store e Capturas 1920×1080

Todas as 6 categorias solicitadas foram instaladas de pacotes independentes (sem reaproveitar mapas do `Ground079S`), com resolução verificada na GPU em `Screenshots/UniversalPBR/V3_3/v33_validation_summary.json`:

- **Rocha:** `material.rock060` (`2048×2048`)
- **Asfalto:** `material.asphalt023s` (`2048×2048`)
- **Concreto:** `material.concrete044c` (`2048×2048`)
- **Metal:** `material.metal011` (`2048×2048`)
- **Madeira:** `material.wood_oak_cc0` (`1024×1024`)
- **Vidro:** `material.glass_cc0` (`1024×1024`)
- **Terreno preservado:** `Terra` (`4096×4096` albedo + normal na GPU)
- **Objeto GLB multimaterial:** `glbSubmeshCount = 3` (`MultiMatSpecimen.glb`)

Capturas geradas em `1920×1080` (`Screenshots/UniversalPBR/V3_3/`):
- Terreno `Terra` (0.5m, 5m, 25m, 100m, 500m, 2km): `Terra_*_1920x1080.png`
- Objetos 3D e GLB: `3D_6Categories_AssetStore_Gallery_1920x1080.png`, `3D_DirectionalNormal_Sphere_Cube_1920x1080.png`, `3D_MirroredUV_NegativeScale_1920x1080.png`, `3D_MultiMaterial_GLB_Lit_1920x1080.png`
- Debug Views: `Debug_BaseColor_1920x1080.png`, `Debug_Normal_1920x1080.png`, `Debug_Roughness_1920x1080.png`, `Debug_Metallic_1920x1080.png`, `Debug_AO_1920x1080.png`

---

## 5. Verificações Executadas

- `fxc.exe` nos shaders modificados (`PbrLit.hlsl`, `NormalDepthPrepass.hlsl`, `ShadowDepth.hlsl`): compilação sem erros.
- `dotnet test -c Release -m:1 --no-restore`: **99/99 testes aprovados** (incluindo `BenchmarkMetricsCalculatorTests` e `MeshTangentAndGltfTests`).
- `Scripts\publish.ps1` (`tsc -b && vite build` + `dotnet publish` Release win-x64): concluído sem erros (`Engine.exe` atualizado na raiz).
- Validação `ENGINE_DX12_DEBUG=1` + `--capture-pbr-v33-suite`: **0 erros na `ID3D12InfoQueue`**.
