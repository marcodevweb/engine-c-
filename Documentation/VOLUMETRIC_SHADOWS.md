# Sombras Volumétricas — Engine C# (Fase 4)

## Fontes de Oclusão Integradas

O passe `CS_VolumetricInject` (`Shaders/VolumetricInjection.hlsl`) combina duas fontes de visibilidade física no mesmo volume de froxels, evitando dupla absorção ou duplicação da luz solar direta:

1. **Cloud Shadow Maps (`gCloudShadowMap`)**:
   - Mapeia a posição 3D do froxel ao longo do raio solar até a base média da camada de nuvens em `SampleVolumetricCloudShadow()`.
   - Retorna a transmitância contínua `[0..1]` gerada pelo `D3D12VolumetricCloudSystem` na Fase 3, mantendo os feixes solares sincronizados com o deslocamento real das nuvens pelo vento sem rodar ray marching completo por froxel.

2. **Cascaded Shadow Maps (`gShadowMap` + `gShadowDataCB`)**:
   - Seleciona automaticamente a cascata CSM correspondente à distância do froxel em relação à câmera em `SampleVolumetricObjectShadow()`.
   - Realiza comparação de profundidade (`SampleCmpLevelZero` / `cmpSampler`) para detectar oclusão atrás de terrenos, colunas, paredes, pórticos, veículos e futuras edificações ou árvores.
   - **Suavização Anti-Stairstepping**: aplica deslocamento horizontal jitterizado (`±0,55 m`) combinado ao *Blue Noise* temporal quando `ShadowFiltering` está ativo, eliminando serrilhados da resolução finita da grade de froxels e tornando as sombras atrás de colunas suaves após a acumulação temporal.

---

## Controles e Parâmetros (`VolumetricLightingSettings`)

| Parâmetro | Padrão (`GTX 1650`) | Função |
|---|---|---|
| `CloudShadowsEnabled` | `true` | Habilita oclusão pelos Cloud Shadow Maps na geração de feixes entre nuvens |
| `ObjectShadowsEnabled` | `true` | Habilita oclusão pelas 4 cascatas CSM na atmosfera |
| `VolumetricShadowStrength` | `0,96` | Intensidade de atenuação das sombras dentro do volume (`0` a `1`) |
| `ShadowFilteringEnabled` | `true` | Ativa dithering espacial sub-froxel para bordas suaves nas cascatas |

---

## Diagnóstico Visual

Os seguintes modos em **Modo de Visualização** inspecionam exclusivamente o estágio de sombras volumétricas (armazenado em `FroxelDebug`):
- `Volumétrico: Oclusão Nuvens` (`DebugViewMode.VolumetricCloudOcclusion`): exibe apenas a transmitância das nuvens.
- `Volumétrico: Oclusão Objetos` (`DebugViewMode.VolumetricObjectOcclusion`): exibe apenas o bloqueio das cascatas CSM no frustum.
- `Volumétrico: Sombras Combinadas` (`DebugViewMode.VolumetricShadows`): exibe o produto final aplicado à fonte solar `Sun`.
