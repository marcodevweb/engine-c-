# Sistema de Iluminação Volumétrica — Engine C# (Fase 4)

## Visão Geral

O `VolumetricLightingSystem` (`D3D12VolumetricLightingSystem` + `Shaders/VolumetricCommon.hlsli` + `Shaders/VolumetricInjection.hlsl` + `Shaders/VolumetricIntegration.hlsl` + `Shaders/VolumetricComposite.hlsl`) implementa transporte radiativo fisicamente baseado em uma grade 3D alinhada ao frustum (**Froxel Grid**) em DirectX 12, unificando:

- **God Rays (Raios Crepusculares)** fisicamente acoplados ao disco solar (`Sun`), nuvens volumétricas e sombras de objetos;
- **Height Fog** exponencial acoplado ao sistema de espalhamento atmosférico sem duplicar dispersão do céu;
- **Sombras Volumétricas Combinadas** via reamostragem dos **Cloud Shadow Maps** e **Cascaded Shadow Maps (CSM)** existentes;
- **Reprojeção Temporal 3D** com clamping de vizinhança para suavizar amostragem estocástica na GTX 1650.

O sistema sincroniza automaticamente com a entidade única `Sun` (`Direção Solar`, `Elevação`, `Azimute`, `Intensidade Lux`, `Temperatura Kelvin`, `Transmitância Atmosférica`), sem fontes solares paralelas ou filtros artificiais de pós-processamento.

---

## Fluxo no Pipeline HDR (14 Passes DX12)

1. `Sombras das Nuvens` (`CloudShadowMap` 512×512 atualizado por cadência);
2. `Sombras CSM` (4 cascatas estabilizadas com texel snapping);
3. `Prepass Depth/Normal` (para reconstrução espacial e bilateral depth-aware);
4. `Oclusão Ambiental` (SSAO / XeGTAO);
5. `Iluminação HDR PBR` + GI Híbrida + Light Probes;
6. `Céu Atmosférico` + Disco Solar Físico;
7. `Nuvens Raymarch` + `Nuvens Temporal` + `Composição Nuvens`;
8. **`Volumétrico Injeção`** (`CS_VolumetricInject`): calcula extinção ($\sigma_t$), espalhamento ($\sigma_s$), fase de Henyey-Greenstein e oclusões por nuvens/objetos por froxel, além de reprojeção temporal;
9. **`Volumétrico Integração`** (`CS_VolumetricIntegrate`): integra front-to-back pela Lei de Beer-Lambert (`T = exp(-opticalDepth)`) gerando radiância acumulada + transmitância;
10. **`Composição Volumétrica`** (`PS_VolumetricComposite`): compõe `FinalColor = SceneColor * VolumeTransmittance + VolumeScattering` no buffer HDR linear antes do Bloom, respeitando `gPrepassDepth` para evitar vazamento através de superfícies opacas;
11. `Bloom HDR` -> `Tone Mapping HDR` (ACES Filmic + EV100).

---

## Predefinições Atmosféricas (`VolumetricLightingPreset`)

| Predefinição | Foco Físico |
|---|---|
| `NaturalDaylight` (**Luz do Dia Natural**) | Atmosfera limpa com altura de neblina baixa (`FogDensity = 0.00095`), God Rays discretos |
| `CloudBreak` (**Raios entre Nuvens**) | Ideal para validação de feixes solares (`FogDensity = 0.0028`, `ScatteringIntensity = 1.05`, `Anisotropy = 0.74`) |
| `MorningAtmosphere` (**Atmosfera Matinal**) | Maior umidade próxima ao solo, espalhamento mais amplo |
| `GoldenHour` (**Hora Dourada**) | Elevação baixa com dispersão intensa e tons âmbar acoplados à temperatura solar |
| `ForestLightShafts` (**Raios na Floresta**) | Anisotropia alta e filtragem fina de CSM para frestas estreitas |
| `DenseFog` (**Neblina Densa**) | Alta densidade óptica próxima ao terreno para baixa visibilidade controlada |

---

## Integração com o Editor e Persistência

- Entidade automática `Iluminação Volumétrica` dentro de `Ambiente` na **Hierarquia**, garantida sem duplicação pelo `SceneEnvironmentHelper`.
- Inspetor completo `VolumetricLightingInspector` em **100% Português (BR)** dividido em 6 seções recolhíveis (`Geral`, `Espalhamento Físico`, `Neblina de Altitude (Height Fog)`, `Sombras Volumétricas`, `Ruído de Densidade` e `Desempenho Froxels`), além da aba dedicada **Volumétricos (God Rays)** em **Configurações de Iluminação**.
- Persistência atômica completa via `SceneSerializer` (`.scene.json` e autosaves), preservando compatibilidade com cenas criadas nas Fases 1, 2 e 3.
