# TERRAIN POM — Parallax Occlusion Mapping Adaptativo

## 1. Implementação (`ComputeAdaptivePOM` em `Shaders/PbrLit.hlsl`)
Utiliza o canal `B` (Height) da textura empacotada `t13` (`gLayer1PackedRaoH`) e uma base ortonormal tangente real construída a partir da normal geométrica do terreno (`T_world`, `B_world`, `N`) para transformar `V` e `L` para tangent space.

### Características implementadas
- **Amostragem adaptativa ao ângulo de visão**: varia entre `0.45 * PomSamples` (perpendicular) e `PomSamples` (ângulo rasante, até `64` amostras no shader).
- **Fade por distância**: atenua suavemente nos últimos 35% de `gLayer1PomMaxDistMeters` (`smoothstep(0.65 * maxDist, maxDist, camDist)`), zerando o custo além do alcance configurado.
- **Refinamento por interpolação linear**: interpola o cruzamento entre a camada anterior e a atual (`prevUv * weight + curUv * (1 - weight)`), eliminando degraus visíveis em ângulos baixos.
- **Self-Shadowing opcional (`gLayer1PomSelfShadow`)**: realiza 4 passos adicionais ao longo de `L_ts` quando `camDist < 0.7 * maxDist`, adicionando micro-sombras entre pedras e grãos (`NearDistance/01_dist_0_5m.png` e `POM/03_pom_48_selfshadow.png`).

## 2. Presets Calibrados
| Preset | Amostras POM | Profundidade (`ParallaxStrength`) | Alcance Máx. | Self-Shadow |
|---|---:|---:|---:|---|
| Baixo | 0 | 0,000 | — | Não |
| Médio | 0 | 0,000 | — | Não |
| GTX 1650 Otimizado | 16 | 0,030 | 28 m | Sim |
| Alto | 28 | 0,035 | 36 m | Sim |
| Ultra | 48 | 0,042 | 48 m | Sim |
