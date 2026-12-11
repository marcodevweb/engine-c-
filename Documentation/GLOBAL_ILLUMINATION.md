# Iluminação Global (GI) e IBL — Engine C#

## Solução Híbrida Compatível com GTX 1650 (Sem Hardware RTX)

A iluminação indireta é composta por múltiplos níveis integrados sem dupla contabilização:

1. **Irradiância do Céu (Sky Irradiance SH L2 + IBL Especular)**:
   - O shader `CS_SkyIrradianceSH` projeta a `SkyViewLUT` em **9 coeficientes de Harmônicos Esféricos L2** atualizados automaticamente com a posição do sol e parâmetros atmosféricos.
   - Reflexões especulares indiretas amostram a `SkyViewLUT` ao longo do vetor refletido $R$ atenuadas pela rugosidade (*roughness*).
2. **Sondas de Luz (Light Probes SH L2)**:
   - Grade 3D de sondas gerada via ray casting BVH em CPU (`LightingBaker`) e armazenada em `StructuredBuffer<ProbeGpuStruct>`.
   - Interpolação espacial por ponderação inversa da distância em `PbrLit.hlsl`.
3. **SSGI (Screen Space Global Illumination)**:
   - *Ray marching* em espaço de tela contra `gPrepassDepth` e o quadro HDR anterior (`gPrevHdrColor`) para capturar rebotes de cor locais (*color bleeding*), combinado com o piso de irradiância do céu/sondas para evitar perda de luz fora da tela.

## Modos Disponíveis

- **Desligado (`Off`)**
- **Irradiância do Céu (`SkyIrradiance`)**
- **Sondas Pré-Calculadas (`BakedProbes`)**
- **SSGI (`Ssgi`)**
- **Híbrido (`Hybrid`)**: combina lightmaps/sondas + irradiância do céu + SSGI limitado, evitando dupla contagem.
