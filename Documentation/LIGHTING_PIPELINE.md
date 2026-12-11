# Pipeline de Iluminação HDR e PBR — Engine C# (Fase 2)

## Arquitetura do Pipeline (`D3D12Renderer`)

A engine adota um pipeline **Forward+ Híbrido com Prepass de Profundidade e Normais** em espaço linear HDR (`R16G16B16A16_FLOAT`):

1. **Atualização da Cena e Culling**
2. **Atualização de LUTs Atmosféricas** (sob demanda via compute shaders)
3. **Shadow Pass (`ShadowDepth.hlsl`)**: até 4 cascatas (`Texture2DArray`, `D32_Float`)
4. **Prepass Depth + Normal (`NormalDepthPrepass.hlsl`)**: gera `SceneDepth` (`D32_Float`) e `NormalBuffer` (`R16G16B16A16_Float`)
5. **Oclusão Ambiental (`AmbientOcclusion.hlsl`)**: `Off`, `SSAO` ou `GTAO` + filtro bilateral
6. **Iluminação HDR PBR (`PbrLit.hlsl`)**: Cook-Torrance BRDF + CSM + IBL + Probes + Lightmaps + SSGI + Perspectiva Aérea + 14 Modos de Depuração
7. **Céu Atmosférico (`SkyPass.hlsl`)**: cúpula procedural + disco solar físico de $0{,}53^\circ$
8. **Grade de Referência (`ReferenceGrid.hlsl`)**
9. **Exposição Automática por Histograma (`AutoExposure.hlsl`)** + **Tone Mapping (`ToneMap.hlsl`)**: EV100 manual ou automático, balanço de branco (Kelvin/Matiz), **ACES Fílmico** ou **Fílmico Neutro**, e conversão linear → sRGB.

## Unidades Físicas e Calibração

- `1 unidade HDR = 1000 lux / cd/m²` (seguro dentro do intervalo `FP16`).
- O sol padrão de meio-dia possui $95.000\,\text{lx}$ a $5800\,\text{K}$ e a exposição padrão é $\text{EV}_{100} = 14{,}2$ (referência *Sunny-16*):
  $$\text{exposure} = \frac{1000}{1{,}2 \cdot 2^{\text{EV}_{100}}}$$
- Todas as medições de tempo por etapa utilizam `ID3D12QueryHeap(QueryHeapType.Timestamp)` reais na GPU.
