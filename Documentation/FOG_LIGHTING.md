# Iluminação Física da Névoa e Integração com God Rays

## Integração Compartilhada em Froxels

Em `Shaders/VolumetricInjection.hlsl`, cada célula froxel soma a contribuição da atmosfera/God Rays base (`baseSigmaS`) e a contribuição avaliada de `EvaluateAllFogVolumes` (`fogRes.SigmaS`, `fogRes.AlbedoWeighted`, `fogRes.Emissive`):

- **Fonte Solar Única (`Sun`)**: utiliza exatamente `gVolSunColor`, direção do sol e transmitância atmosférica `gTransmittanceLUT` do sistema atmosférico.
- **Função de Fase Dual-Lobe**: quando `AffectGodRays` está ativo e `gVolGodRaysEnabled != 0`, a névoa utiliza `DualPhaseVolumetric(cosTheta, fogRes.AnisotropyWeighted)` para produzir feixes direcionais coerentes (forward/back scattering); caso contrário, interpola suavemente para fase isotrópica `1 / (4π)`.
- **Múltiplo Espalhamento e Céu Indireto**: `fogMulti` e `fogSky` (`EvalVolSkyAmbient`) garantem que regiões na sombra não fiquem totalmente pretas.
- **Sombras Volumétricas (`ReceiveObjectShadows`, `ReceiveCloudShadows`)**: cada volume consulta o mesmo `SampleVolumetricObjectShadow` (Cascaded Shadow Maps) e `SampleVolumetricCloudShadow` (Cloud Shadow Map) do pipeline da Fase 4, respeitando `ShadowStrength`.
- **Emissão Artística Opcional**: `EmissiveIntensity` inicia em `0,0` (desativada por padrão). A névoa física não emite luz própria, permitindo efeitos estilizados somente quando habilitado manualmente.

## Cores sRGB -> Linear e HDR Composition

As cores configuradas em `FogVolumeInspector.tsx` (RGB `0..255`, HSV, HEX `#RRGGBB` e paleta de cores recentes) são convertidas de sRGB para espaço linear em `TerrainComponentData.ParseHexColor`, aplicadas no albedo volumétrico em HDR (`R16G16B16A16_FLOAT`) e submetidas à composição linear + ACES tone mapping sem dupla contabilização atmosférica.
