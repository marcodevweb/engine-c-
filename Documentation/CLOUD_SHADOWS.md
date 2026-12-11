# Sombras das Nuvens no Terreno — Engine C# (Fase 3)

## Arquitetura do Cloud Shadow Map (`Shaders/CloudShadowMap.hlsl`)

- **Passagem Dedicada (`CS_CloudShadowMap`)**: Gera uma textura `R16_Float` (resoluções `256²`, `512²` padrão ou `1024²`) representando a transmitância das nuvens projetada na direção solar sobre a região `[-ShadowDistanceMeters, +ShadowDistanceMeters]`.
- **Estabilização Anti-Cintilação**: A origem da janela de sombras no plano XZ é travada em múltiplos discretos (`floor(CameraPos.xz / 16.0) * 16.0`) tanto no compute shader quanto em `PbrLit.hlsl`, eliminando tremor sub-texel durante o movimento da câmera.
- **Atualização Amortizada (`ShadowUpdateRate`)**: Executada a cada $N$ frames (ex.: `2` no preset `GTX 1650 Otimizado`, `1` no `Ultra`, `4` no `Baixo`), mantendo o custo em **~0,13 ms** em 1080p.
- **Integração no Shading (`Shaders/PbrLit.hlsl`)**: Multiplica exclusivamente a iluminação direta solar (`directLighting`), preservando intacta a irradiância indireta do céu (`SkySH`), as sondas (`Probes`), o `GTAO` e o `SSGI`. O terreno também recebe uma atenuação sutil da irradiância difusa proporcional à cobertura global de nuvens para coerência atmosférica.
