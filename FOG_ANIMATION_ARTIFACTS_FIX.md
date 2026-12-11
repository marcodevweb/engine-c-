# Correção de Artefatos Quadriculados na Animação da Névoa Volumétrica

**Engine:** Engine C# (DirectX 12 + Vortice.Windows + HLSL SM 5.0 + React/TypeScript)  
**GPU de Validação:** NVIDIA GeForce GTX 1650 (3.935 MB VRAM)  
**Checkpoint Git Anterior:** tag `phase5-pre-fog-anim-fix` (`b2508df`)

---

## 1. Diagnóstico da Causa Raiz

A inspeção dos shaders volumétricos e das Debug Views isolou **quatro causas combinadas** responsáveis pelos pequenos quadrados/blocos móveis durante a animação da névoa:

1. **Grade Froxel sem Jitter XY (`Shaders/VolumetricInjection.hlsl`)**:
   - Na predefinição anterior `GTX 1650 Otimizado` (`120×68×64`, ~10×9 px por célula em `1200×632`), `CS_VolumetricInjectAndLight` amostrava sempre no centro fixo XY de cada froxel (`(tid.xy + 0.5) / dims.xy`), aplicando jitter apenas no eixo Z.
2. **Aliasing de Ruído 3D Celular de Alta Frequência (`Shaders/FogVolumes.hlsli`)**:
   - A textura `gBaseShapeNoise` (`128³`) armazena Worley FBM celular de alta frequência nos canais `.g/.b/.a` (períodos 6, 12 e 20). Quando advectado pelo vento e amostrado em centros fixos de froxels, o sinal excedia o limite de Nyquist da grade volumétrica, convertendo bolsões móveis de ruído em quadrados discretos.
3. **Reprojeção Temporal Cega ao Movimento da Névoa (`Shaders/VolumetricInjection.hlsl`)**:
   - A reprojeção anterior usava `blend = lerp(0.90, 0.10, rejection)` com janela larga (`[0.58 * atual, 1.55 * atual]`) e ignorava a variação de extinção/densidade (`abs(history.a - currentVoxel.a)`), retendo células antigas de histórico como blocos atrasados conforme a névoa se deslocava.
4. **Integração Pontual sem Filtro Espacial 3D e Upsampling sem Bilateral Depth-Aware (`VolumetricIntegration.hlsl` / `VolumetricComposite.hlsl`)**:
   - `CS_VolumetricIntegrate` lia um único froxel pontual (`.Load`) e `SampleFroxelBilateral` aplicava apenas uma cruz fixa de 5 taps sem pesos de profundidade nem dithering de fatia Z, evidenciando bandas de Mach $C^0$ nos limites retangulares da grade (confirmado visualmente em `11_debug_upsampling.png`).

---

## 2. Shaders e Arquivos Modificados

| Arquivo | Correção Aplicada |
|---|---|
| `Shaders/FogVolumes.hlsli` | Amostragem contínua em world space (`gLinearWrap`), filtragem passa-baixa anti-aliasing dual-tap ajustável (`gVolNoise3DRes` 64³ vs 128³) e atenuação progressiva de detalhe por distância (`distDetailAtten`) evitando aliasing Nyquist. |
| `Shaders/VolumetricInjection.hlsl` | Blue Noise jitter 3D descorrelacionado em X, Y e Z (reprojetando com `centerUv` não-jittered); advecção contínua de ruído; reprojeção temporal ciente de movimento penalizando deltas de extinção (`densityDelta`) e radiância (`radDelta`) com clamp apertado `[0.70, 1.38]`. |
| `Shaders/VolumetricIntegration.hlsl` | Pré-filtro espacial 3D isotrópico de 11 taps (gaussiano 3×3 XY + Z antes da integração Beer-Lambert front-to-back), controlado por `gVolIntegrationQuality` e `gVolSpatialSmoothing`. |
| `Shaders/VolumetricComposite.hlsl` | `SampleFroxelBilateral` aprimorado com dither Blue Noise sub-slice + filtro bilateral depth-aware de 9 taps ponderado por profundidade linear (`exp(-diff / sigma)`), além das Debug Views `FogAnimatedNoise` (52) e `VolumetricUpsampling` (53). |
| `Shaders/VolumetricCommon.hlsli` & `D3D12GpuResources.cs` | Adicionados `gVolSpatialSmoothing`, `gVolInterpolationQuality`, `gVolIntegrationQuality` e `gVolNoise3DRes` mantendo layout exato de 1024 bytes do `VolumetricCB`. |
| `src/Engine.Graphics/RenderTypes.cs` | Novas propriedades persistidas em `VolumetricLightingSettings` e predefinições atualizadas (`GTX 1650 Otimizado`: `160×90×64`, suavização `0.72`, interpolação depth-aware `2`). |
| `src/Engine.Graphics.D3D12/D3D12VolumetricLightingSystem.cs` & `D3D12Renderer.cs` | Suporte expandido até `320×180×128` sem stalls de `WaitForGpu()`. |
| `src/EditorFrontend/src/components/EnvironmentInspectors.tsx` & `FogVolumeInspector.tsx` | Nova seção recolhível **Qualidade Volumétrica Avançada** (100% PT-BR) com todos os controles funcionais + botão **Restaurar Padrões**. |
| `Tests/Engine.Tests/Phase4VolumetricLightingTests.cs` | Atualização e cobertura das predefinições e serialização dos novos parâmetros anti-artefatos. |

---

## 3. Comparação de Configurações (Antes vs Depois)

| Parâmetro (`GTX 1650 Otimizado`) | Antes | Depois |
|---|---|---|
| Grade Froxel (`W × H × Z`) | `120 × 68 × 64` | **`160 × 90 × 64`** |
| Jitter Blue Noise | Apenas eixo Z | **3D (X, Y e Z)** + sub-slice composite |
| Filtro Espacial 3D na Integração | Desativado (`0`) | **Ativado (11-tap isotrópico, `0.72`)** |
| Upsampling Bilateral | Cruz 5-tap sem peso de profundidade | **Depth-Aware 9-tap Gaussiano + Dither** |
| Peso Temporal (`TemporalBlend`) | `0.85` (sem delta de densidade) | **`0.74` + rejeição por delta de extinção** |
| Ruído 3D | Worley de alta frequência sem atenuação | **Perlin-FBM contínuo band-limited (`128³`)** |

---

## 4. Benchmarks Reais na NVIDIA GeForce GTX 1650 (DirectX 12, VSync OFF)

Fonte: `Benchmarks/VolumetricFog/fog_animation_benchmark.json` (120 frames medidos por caso, cena de validação com névoa rasteira animada + 3 volumes locais + God Rays + sombras CSM/Nuvens).

| Resolução Viewport | Configuração | FPS Médio | GPU (ms) | Injeção (ms) | Integração (ms) | Composição (ms) | VRAM (MB) |
|---|---|---|---|---|---|---|---|
| `1200×632` | `120×64×64` Sem Filtro / Antigo | `123.1 FPS` | `6.74 ms` | `0.569` | `0.054` | `1.109` | `162 MB` |
| `1200×632` | `120×64×64` Com Correções | `138.2 FPS` | `7.15 ms` | `0.581` | `0.103` | `1.288` | `162 MB` |
| `1200×632` | **`160×90×64` GTX 1650 Otimizado** | **`132.2 FPS`** | **`7.72 ms`** | `1.017` | `0.208` | `1.292` | `175 MB` |
| `1200×632` | `160×90×64` Temporal OFF | `120.1 FPS` | `7.35 ms` | `0.976` | `0.210` | `1.006` | `175 MB` |
| `1200×632` | `160×90×64` Ruído 64³ | `130.4 FPS` | `7.39 ms` | `1.038` | `0.206` | `1.001` | `175 MB` |
| `1200×632` | `160×90×96` High | `127.0 FPS` | `7.94 ms` | `1.444` | `0.330` | `1.005` | `188 MB` |
| `1200×632` | `240×135×96` Ultra | `99.8 FPS` | `9.91 ms` | `2.961` | `0.773` | `1.004` | `247 MB` |
| `1200×632` | `320×180×128` Máximo | `46.7 FPS` | `15.74 ms` | `7.185` | `2.079` | `1.116` | `359 MB` |
| `1280×720` | **`160×90×64` GTX 1650 Otimizado** | **`117.7 FPS`** | **`8.15 ms`** | `1.016` | `0.208` | `1.213` | `191 MB` |
| `1920×1080` | **`160×90×64` GTX 1650 Otimizado** | **`67.5 FPS`** | **`14.00 ms`** | `1.018` | `0.207` | `2.718` | `285 MB` |

No editor interativo em tempo real (VSync ligado, janela `1424×892`), a engine manteve **60–66 FPS (`6.8–7.3 ms` GPU)**.

---

## 5. Validação Visual e Animação (>= 15 segundos)

Todos os testes automatizados (`Scripts/test.ps1`: **36/36 xUnit aprovados**) e a bateria visual (`Scripts/validate_fog_animation.mjs`) foram executados e inspecionados em `Screenshots/FogAnimationRefinement/`:

- **Vídeo de Validação Contínua (18,0 s / 270 frames @ 15 fps):**
  - `Screenshots/FogAnimationRefinement/video_animacao_nevoa_18s.mp4` cobrindo: câmera parada + névoa parada (`0–4s`), câmera parada + névoa em movimento (`4–9s`), câmera em movimento + névoa parada (`9–13s`) e câmera + névoa em movimento (`13–18s`).
- **Sequências Consecutivas & Comparações:**
  - `seq_frame_01_f95.png` .. `seq_frame_06_f230.png`: neblina contínua atravessando colunas sem blocos quadriculados nem rastros temporais.
  - `13_sem_correcao_froxel_antigo.png` vs `15_temporal_on_gtx1650_otimizado.png` e `14_temporal_off_com_filtro_3d.png`.
  - `16_nevoa_proxima_camera.png`, `17_nevoa_distante.png`, `18_nevoa_local_em_movimento.png`.
- **Debug Views Verificadas:**
  - `02_debug_fog_density.png` (`FogDensity`)
  - `03_debug_noise_3d.png` (`FogNoiseDensity`)
  - `04_debug_animated_noise.png` (`FogAnimatedNoise`)
  - `05_debug_froxel_grid.png` (`FroxelGridDebug`)
  - `06_debug_raw_vol_lighting.png` (`FroxelLighting`)
  - `07_debug_integrated_scattering.png` (`VolumetricScattering`)
  - `08_debug_transmittance.png` (`VolumetricTransmittance`)
  - `09_debug_temporal_history.png` (`VolumetricTemporalHistory`)
  - `10_debug_history_rejection.png` (`VolumetricHistoryRejection`)
  - `11_debug_upsampling.png` (`VolumetricUpsampling`)
  - `12_debug_final_composite.png` (`Lit`)

---

## 6. Limitações Remanescentes Conhecidas

- Resoluções muito acima de `240×135×96` (como `320×180×128`) reduzem a taxa na GTX 1650 para `~46.7 FPS` (`15.74 ms` GPU); recomenda-se manter `GTX 1650 Otimizado` (`160×90×64`).
- Se o usuário reduzir manualmente `SpatialSmoothing` para `0` e desativar `HighQualityUpsampling` / `JitterEnabled`, a estrutura da grade froxel volta a aparecer em movimentos rápidos (comportamento esperado dos toggles avançados).
