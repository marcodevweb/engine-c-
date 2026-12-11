# Correção Definitiva — Temporal Flickering na Névoa Volumétrica

**Engine:** Engine C# (DirectX 12 + Vortice.Windows + HLSL SM 5.0 + React/TypeScript)  
**GPU de Validação:** NVIDIA GeForce GTX 1650 (3.935 MB VRAM)  
**Checkpoint Git Anterior:** tag `phase5-pre-temporal-flicker-fix` (`d6b578d`)

---

## 1. Causa Real da Cintilação (Diagnóstico Isolado em 10 Testes)

Os 10 testes isolados em `Scripts/diagnose_fog_flicker.mjs` (câmera fixa, exposição manual fixa `EV100 = 14.2`, apenas 1 volume de névoa `val-fog-ground`, medindo luminância quadro a quadro exclusivamente no interior 3D da viewport via `Scripts/measure_flicker.ps1`) identificaram exatamente onde a cintilação ocorria:

1. **Causa Principal — Jitter dependente de `gVolFrameIndex` no passe pós-temporal `VolumetricComposite.hlsl`**:
   - Tanto `SampleFroxelBilateral` quanto `EvaluateFarFieldLightShafts` deslocavam as coordenadas de Blue Noise usando `(uint)gVolFrameIndex` diretamente sobre o render target HDR final, sem nenhum passe temporal posterior.
   - Isso fazia até mesmo a **névoa 100% estática (`01_estatica`)** piscar a 60 Hz (`MAE = 0,6828`, `4,604%` dos pixels variando > 3 níveis de luminância por frame, com picos de `33,49`).
2. **Causa Secundária — Loop destrutivo Jitter × Rejeição Temporal em `VolumetricInjection.hlsl`**:
   - O jitter aleatório por frame (`±0,36` froxel XY, `±0,425` Z + `ditherOffset` nas sombras CSM) deslocava as amostras por frame através de bordas de sombra (`04_anim_sem_sombras_vol`) e gradientes do terreno.
   - Essa variação induzida pelo jitter disparava `motionRejection` perto de `1.0`, reduzindo o peso temporal para `0,06` e descartando o histórico em vez de estabilizá-lo, além de gerar oscilação residual mesmo quando reduzido a um ciclo `Halton-8` (testado intermediariamente com `0,4032` MAE em `01_estatica`).
3. **Resolução Final na Injeção**:
   - A substituição do jitter temporal em `VolumetricInjection.hlsl` por **estratificação espacial estática de Blue Noise apenas no eixo Z** (suavizada espacialmente pelo filtro 3D isotrópico de 11 taps em `VolumetricIntegration.hlsl`), somada à remoção completa de `gVolFrameIndex` em `VolumetricComposite.hlsl` e à compensação de velocidade do vento na reprojeção temporal (`gVolDominantFogVel * gVolDeltaTime`), eliminou a cintilação tanto com temporal ON quanto OFF.

---

## 2. Comparação dos 10 Testes Isolados (Antes vs Depois)

Fonte: `Screenshots/FogTemporalStability/diagnostic_before.json` e `diagnostic_after.json` (10 frames PNG sem compressão por teste, ROI 3D `680×330` px livre de HUD).

| Teste Isolado | MAE Antes | MAE Depois | Redução MAE | % Pixels Δ>3 Antes | % Pixels Δ>3 Depois |
|---|---|---|---|---|---|
| `01_estatica` (Névoa completamente estática) | `0,6828` | **`0,1092`** | **-84,0%** | `4,604%` | **`0,909%`** |
| `02_anim_sem_temporal` (Sem Reprojeção Temporal) | `0,8346` | **`0,1942`** | **-76,7%** | `6,053%` | **`0,956%`** |
| `03_anim_sem_jitter` (Sem Blue Noise Jitter) | `0,1890` | **`0,1949`** | — | `0,956%` | **`0,973%`** |
| `04_anim_sem_sombras_vol` (Sem Sombras CSM) | `0,7726` | **`0,2940`** | **-61,9%** | `3,970%` | **`0,970%`** |
| `05_anim_sem_cloud_shadows` (Sem Cloud Shadows) | `0,6584` | **`0,1775`** | **-73,0%** | `4,520%` | **`0,791%`** |
| `06_anim_sem_detalhes` (Sem Ruído de Detalhes) | `0,7460` | **`0,1892`** | **-74,6%** | `5,125%` | **`0,934%`** |
| `07_anim_sem_turbulencia` (Sem Turbulência) | `0,7001` | **`0,1845`** | **-73,6%** | `4,540%` | **`1,084%`** |
| `08_anim_sem_temporal_nuvens` (Sem TAA Nuvens) | `0,9558` | **`0,4842`** | **-49,3%** | `6,955%` | **`3,525%`** |
| `09_anim_exposicao_manual_baseline` (Animada Fixa) | `0,7211` | **`0,1861`** | **-74,2%** | `5,037%` | **`0,884%`** |
| `10_densidade_constante_sem_ruido` (Constante) | `0,7428` | **`0,1207`** | **-83,7%** | `5,111%` | **`0,933%`** |

*(Nota: o piso residual de `~0,11–0,19` MAE decorre do movimento natural contínuo das nuvens e da advecção física suave da própria névoa no cenário animado, sem flashes ou cintilação.)*

---

## 3. Shaders e Arquivos Corrigidos

- **`Shaders/VolumetricComposite.hlsl`**: removido `gVolFrameIndex` de `SampleFroxelBilateral` e `EvaluateFarFieldLightShafts` (dither espacial estático); adicionadas as Debug Views `VolumetricHistoryWeight` (`54`) e `VolumetricFrameDifference` (`55`).
- **`Shaders/VolumetricInjection.hlsl`**: estratificação espacial estática de Blue Noise apenas em Z (eliminando oscilação entre frames); remoção do `ditherOffset` nas sombras CSM; reprojeção temporal compensada por `gVolDominantFogVel * gVolDeltaTime`; clamp suave `[0.55, 1.65]` com rejeição progressiva (`smoothstep(0.35, 1.35, densityDelta)`); proteção contra `NaN`/`Inf` (`isfinite`).
- **`Shaders/VolumetricIntegration.hlsl`**: proteção contra `NaN`/`Inf` na integração exponencial Beer-Lambert e filtro espacial 3D de 11 taps.
- **`Shaders/VolumetricCommon.hlsli`**, **`src/Engine.Graphics.D3D12/D3D12GpuResources.cs`**, **`D3D12VolumetricLightingSystem.cs`**, **`D3D12Renderer.cs`**: passagem de `DominantFogVelocity` e `DeltaTime` no `VolumetricCB` (1024 bytes) e suporte opcional a `ENGINE_DX12_DEBUG=1`.
- **`src/Engine.Graphics/RenderTypes.cs`**, **`src/EditorFrontend/src/types/engine.ts`**, **`EditorShell.tsx`**: adição dos modos `VolumetricHistoryWeight` e `VolumetricFrameDifference`.

---

## 4. Benchmarks GTX 1650 e Custo por Passe (GPU Timestamp Queries)

Fonte: `Benchmarks/VolumetricFog/fog_animation_benchmark.json` (DirectX 12, VSync OFF, GTX 1650 3.935 MB):

| Resolução | Predefinição | FPS Médio | GPU (ms) | Injeção (ms) | Integração (ms) | Composição (ms) | VRAM |
|---|---|---|---|---|---|---|---|
| `1200×632` | `160×90×64` GTX 1650 Otimizado | **`142,8 FPS`** | **`7,04 ms`** | `0,933 ms` | `0,208 ms` | `0,898 ms` | `175 MB` |
| `1280×720` | `160×90×64` GTX 1650 Otimizado | **`128,2 FPS`** | **`7,86 ms`** | `0,931 ms` | `0,211 ms` | `1,115 ms` | `191 MB` |
| `1920×1080` | `160×90×64` GTX 1650 Otimizado | **`71,7 FPS`** | **`13,64 ms`** | `0,930 ms` | `0,215 ms` | `2,508 ms` | `285 MB` |

No editor em tempo real (`1424×892`, VSync ligado): **60,6–62 FPS (`6,4–7,0 ms` GPU)**.

---

## 5. Validação por Vídeos (>= 20s) e Frames Sem Compressão

Arquivos gerados e verificados em `Screenshots/FogTemporalStability/`:
- `video_01_estatica_e_animada_22s.mp4` (**22,0 s**, 330 frames @ 15 fps — câmera parada + névoa estática -> câmera parada + névoa animada).
- `video_02_camera_movimento_godrays_24s.mp4` (**24,0 s**, 360 frames @ 15 fps — câmera em movimento + névoa parada -> câmera + névoa em movimento + God Rays + sombras + próxima/distante/rasteira).
- `UncompressedSequence/uncomp_0001..0010.png` (10 frames PNG consecutivos sem compressão).
- Todas as 11 Debug Views: `01_debug_raw_density.png` .. `11_debug_final_composite.png` (incluindo `07_debug_history_weight.png` e `09_debug_frame_difference.png`).

---

## 6. Limitações Remanescentes

- A visualização `VolumetricFrameDifference` (`55`) mede a diferença de luminância no espaço dos froxels (`CS_VolumetricInjectAndLight`); variações de nuvens no céu de fundo (`VolumetricClouds`) continuam governadas pelo seu próprio passe temporal (`CloudTemporal.hlsl`).
- A compensação de advecção temporal usa a velocidade dominante do volume de névoa animado ativo; caso haja múltiplos volumes locais soprando em direções opostas simultaneamente, o filtro de clamping `[0.55, 1.65]` evita ghosting sem compensação por vetor individual.
