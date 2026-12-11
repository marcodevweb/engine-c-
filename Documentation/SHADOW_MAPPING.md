# Mapeamento de Sombras em Cascatas (CSM) — Engine C#

## Implementação (`CascadeShadowHelper` + `ShadowDepth.hlsl` + `PbrLit.hlsl`)

Para suportar terrenos de grande escala (até vários quilômetros) sem serrilhado próximo à câmera ou *shadow shimmering*:

- **Até 4 Cascatas Configuráveis** (`1..4`) armazenadas em `Texture2DArray` (`D32_Float`, resoluções de `512` a `4096`).
- **Divisão Híbrida Logarítmica + Uniforme**: parâmetro `CascadeSplitLambda` ($\lambda \in [0, 1]$, padrão $0{,}65$).
- **Estabilização por Esfera Envolvente + Texel Snapping**: o centro e o raio de cada fatia do frustum são quantizados em texels da projeção ortográfica da luz, eliminando vibração das bordas durante movimento da câmera.
- **Mitigação de Artefatos**:
  - *Slope-scaled depth bias* via rasterizador (`SlopeScaledDepthBias = 1.6`) + bias adaptativo no pixel shader.
  - *Normal bias* ao longo da normal da superfície proporcional à cascata.
  - Transição suave entre bordas de cascatas (`blendZone`) e desvanecimento gradual na distância máxima (`ShadowDistance`).
- **Filtragem**:
  - **PCF 3×3** com `SamplerComparisonState` (`ComparisonFunction.LessEqual`).
  - **PCSS** opcional com busca de bloqueadores (*blocker search*) e raio variável de penumbra.
