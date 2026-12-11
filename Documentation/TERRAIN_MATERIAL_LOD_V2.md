# Terrain Material LOD 2.0

## 1. Cálculo do Nível de Detalhe (`Shaders/PbrLit.hlsl`)

O LOD do material não usa apenas distância euclidiana. Ele combina:

- **Distância da câmera** (`camDist * 0.12`);
- **Ângulo de visão** (`angleFactor = lerp(1.35, 1.0, saturate(dot(N, V)))` — superfícies rasantes sobem de LOD mais cedo);
- **Cobertura projetada / derivadas** (`derivMag = max(length(ddx(uv)), length(ddy(uv))) * 180`);
- **Viés do usuário** (`gLayer1MaterialLodBias`, slider `-2.0 .. +2.0` no Inspector).

```hlsl
float derivMag = max(length(nearDdx), length(nearDdy)) * 180.0f;
float angleFactor = lerp(1.35f, 1.0f, saturate(dot(N, V)));
float matLod = clamp(log2(max(1.0f, camDist * 0.12f * angleFactor + derivMag)) + gLayer1MaterialLodBias, 0.0f, 4.0f);
```

O valor é contínuo (`0.0 .. 4.0`), e os recursos são desligados com transições suaves (`smoothstep`) para evitar popping.

## 2. Recursos por Nível

| LOD | Faixa `matLod` | Recursos ativos |
|---|---|---|
| 0 — Muito próximo | `< 1.4` | PBR original 4K, POM adaptativo, Detail Normal (RNM), Micro Scale, roughness completa |
| 1 — Próximo | `< 1.55` | PBR original, POM (cortado acima de `1.55`), Normal Mapping |
| 2 — Médio | `< 2.85` | Hex Stochastic 3-tap (blend reduzido entre `2.2` e `2.85`), Medium Scale, Macro Color, Macro Normal, variação de roughness |
| 3 — Distante | `< 3.4` | Amostragem simples (1 tap), Triplanar em encostas (cortado acima de `3.4`), Macro Material, erosão/sedimentos |
| 4 — Horizonte | `≥ 3.4` | Amostragem simples, Macro Color regional, perspectiva aérea atmosférica |

Limites adicionais por distância física:
- POM: `camDist < PomMaxDistanceMeters` (28 m no preset GTX 1650 Otimizado).
- Micro Scale: fade até `MicroMaxDist`.
- Macro Normal: fade de entrada `8–40 m` e de saída `260–850 m`.

## 3. Efeito no Custo

Os recursos mais caros (POM com até 64 passos, 3 taps estocásticos × 3 texturas, triplanar com 6 amostras extras) só executam na fração da tela que realmente se beneficia deles. A medição de desempenho por preset está em [TERRAIN_PHASE2_BENCHMARK.md](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Documentation/TERRAIN_PHASE2_BENCHMARK.md). Não foi feita uma medição isolada "LOD 2.0 ligado vs. desligado"; portanto, nenhum ganho percentual específico é afirmado aqui.
