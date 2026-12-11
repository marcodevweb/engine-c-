# Arquitetura de Renderização Baseada em Froxels — Engine C# (Fase 4)

## Por Que Froxel Grid em Vez de Ray Marching Fullscreen?

A Engine C# adotou uma **Froxel Grid 3D alinhada ao frustum** (inspirada na técnica de Sébastien Hillaire para o motor Frostbite), pois:
- Executa a avaliação cara de sombras CSM, Cloud Shadow Map e ruído 3D apenas uma vez por célula (`texel` volumétrico), desacoplando o custo da resolução final do monitor (1080p vs 1440p/4K).
- Garante oclusão exata com objetos opacos e suporta naturalmente futuras **Point Lights** e **Spot Lights** volumétricas no mesmo passe de injeção.
- Consome **~1,045 ms** totais em GPU em **1920 × 1080** no preset **GTX 1650 Otimizado**, mantendo o orçamento bem abaixo do alvo de 2–4 ms.

---

## Resoluções por Predefinição (`VolumetricQualityPreset`)

| Predefinição | Froxel Grid (`X × Y × Z`) | Memória 3D Aproximada (`RGBA16F` × 4 volumes) | Filtragem / Temporal |
|---|---|---:|---|
| **Baixo (Low)** | `80 × 45 × 48` | ~5,3 MB VRAM | Opcional |
| **Médio (Medium)** | `120 × 68 × 64` | ~15,9 MB VRAM | Reprojeção Temporal ativa |
| **GTX 1650 Otimizado** | `120 × 68 × 64` | ~15,9 MB VRAM | Temporal + Dither CSM + Bilateral Upsample |
| **Alto (High)** | `160 × 90 × 64` | ~28,1 MB VRAM | Alta filtragem |
| **Ultra** | `240 × 135 × 96` | ~94,9 MB VRAM | Máxima precisão logarítmica |

*Observação*: Ao alterar ao vivo a predefinição de qualidade na viewport, o `D3D12VolumetricLightingSystem` aguarda a sincronização da fence de GPU (`WaitForGpuIdle`) antes de realocar as texturas 3D (`FroxelScatA`, `FroxelScatB`, `FroxelDebug`, `FroxelIntegrated`), garantindo troca segura sem erro DX12 de descriptor ou `DEVICE_HUNG`.

---

## Mapeamento Logarítmico de Profundidade (`Shaders/VolumetricCommon.hlsli`)

Para concentrar precisão perto da câmera (onde pilares, árvores e construções geram sombras nítidas) sem sacrificar grandes distâncias (até `750–1500 m`):

$$
d(w) = z_{\text{near}} \cdot \left(\frac{z_{\text{far}}}{z_{\text{near}}}\right)^w, \qquad w = \frac{\text{slice} + 0.5}{N_z}
$$

- `SliceToLinearDepth(sliceIndex, maxDistance)` mapeia o índice inteiro de fatia para profundidade linear em metros.
- `LinearDepthToSlice(linearDepth, maxDistance)` inverte exatamente o cálculo na composição (`PS_VolumetricComposite`) para amostrar trilinearmente o volume `FroxelIntegrated` na profundidade reconstruída do pixel.

---

## Reprojeção Temporal 3D

- Dois volumes ping-pong (`FroxelScatA` e `FroxelScatB`, `R16G16B16A16_Float`) alternam leitura/escrita por frame (`historyReadIndex`).
- Para cada froxel no frame atual, sua posição mundial `worldPos` é projetada pela `gVolPrevViewProj` do frame anterior e convertida em UVW histórico `prevUVW`.
- **Rejeição de histórico & Neighborhood Clamping**: amostras fora do frustum anterior (`prevUVW` fora de `[0, 1]`), variações bruscas de câmera ou parâmetros (`historyValid == 0`) descartam o histórico automaticamente; o valor histórico válido sofre *clamp* na vizinhança local `3×3` e blending ponderado por `gVolTemporalBlend` (padrão `0,86`), eliminando *ghosting* e *trailing* em movimentos rápidos de câmera (validado em `TemporalMotionFrames/motion_00..09.png`).
