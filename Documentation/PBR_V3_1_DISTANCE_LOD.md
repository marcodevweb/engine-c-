# Universal PBR V3.1 — Bandas de Distância, LOD e Aparência Visual

## 1. Arquitetura das Bandas de Escala (`PbrLit.hlsl` & `PbrMaterialSynthesis.cs`)
- **Microescala (0,5 m – 10 m)**: mapas originais 4K do material `Ground079S` (`BaseColor`, `NormalDX`, `Roughness`, `AmbientOcclusion`, `Height`) sem alteração dos assets fonte, com amostragem estocástica contínua via `SampleGrad` e derivadas `ddx`/`ddy(terrainMicroUv)` computadas fora de ramos divergentes.
- **Mesoescala (`MesoModulation` & `gLayer1MesoNormal`)**:
  - `mesoFootprintLod` passou a ser calculado a partir das dimensões reais de `gLayer1MesoNormal` (`GetDimensions`), evitando que o aumento do footprint do mapa 4K base apague a normal de mesoescala cedo demais.
  - Composição da normal de mesoescala via `ComposeDetailNormal` (RNM) com alcance configurável por `Layer1MesoNormalMaxDist` (padrão `160 m`).
  - Amplitude do albedo meso configurável via `Layer1MesoAlbedoAmplitude` (padrão `0.14`).
- **Regional / Macro (`RegionalModulation`, `MacroModulation`)**:
  - Amplitude regional configurável via `Layer1RegionalAlbedoAmplitude` (padrão `0.11`).
  - Metadados derivados marcados com `Provenance = "procedural_approximation"` em `PbrMaterialDerivedMetadata`.

---

## 2. Observações Visuais Honestas por Distância (1920x1080 Reais)

| Distância / Vista | Arquivo (`Screenshots/UniversalPBR/V3_1/`) | Observação Técnica e Visual |
|---|---|---|
| **0,50 m** | `After/Terra-0.50m-1920x1080.png` | Grânulos e micro-relevo do `Ground079S` nítidos e bem definidos, transição contínua para o fundo sem costuras de tiling. |
| **5 m** | `After/Terra-5m-1920x1080.png` | Grânulos visíveis no primeiro plano com filtragem anisotrópica progressiva para média distância, sem serrilhado temporal aparente. |
| **25 m** | `After/Terra-25m-1920x1080.png` | Superfície contínua e sem tiling artificial, porém **visivelmente lisa/bege uniforme**: em 25 m os grânulos de 1–3 cm ficam abaixo de 1 pixel e a modulação `PeriodicFbm` `512x512` (`0.14` / `0.11`) produz contraste baixo. |
| **100 m** | `After/Terra-100m-1920x1080.png` | Aparência uniforme compatível com filtragem subpixel de material único de cascalho fino; ausência de macroestruturas geológicas distintas neste estágio de material único. |
| **2000 m** | `After/Terra-2000m-1920x1080.png`, `DebugFar/Terra-Depth-2000m.png`, `DebugFar/Terra-Coverage-2000m.png` | Cobertura 100% fechada (**0 pixels escuros** vs 9 no baseline V3); silhueta inferior sem agulhas nos cantos externos. |
| **Aérea & Rasante** | `Aerial/Terra-Aerial-1920x1080.png`, `TechniqueComparison/Terra-Grazing-1920x1080.png` | Vista aérea mostra relevo contínuo até a borda mundial; vista rasante mostra gradiente limpo do horizonte atmosférico sem buracos de cobertura. |

---

## 3. Vistas de Diagnóstico (`Debug/`, 25 m)
- `Terra-MaterialPhysicalAlbedo-25m.png`: albedos físicos do `Ground079S` preservados sem luz, marrom-terra consistente e sem costuras de célula estocástica.
- `Terra-MaterialNormalVariance-25m.png`: gradiente limpo de variância das normais em primeiro plano, diminuindo naturalmente com a distância.
- `Terra-MaterialMesoStructure-25m.png`: estrutura amplificada (`8x` ao redor de `0.5`) revela padrões espaciais de baixa frequência e transição de bandas do shader.
- `Terra-MaterialMesoFactor-25m.png`, `Terra-MaterialRegionalFactor-25m.png`, `Terra-MaterialMacroFactor-25m.png`: na visualização direta (`* 4.0f` através de tone mapping HDR), apresentam aspecto cinza quase plano próximo a `~0.50` porque as amplitudes de modulação estatística (`0.14` / `0.11`) são sutis ao redor de `1.0` (sem amplificação de contraste como nos modos `106..108`).
- `Terra-DepthLinearized-25m.png`: gradiente contínuo sem pontos escuros.

---

## 4. Limitações Remanescentes Documentadas
1. **Material único plano de cascalho fino**: sem uma segunda camada física (ex.: rocha em encostas, grama ou sedimento diferenciado por máscara) ou textura macro dedicada autoral, distâncias de 25–100 m permanecem visualmente contidas/homogêneas por física real de filtragem, evitando inventar pedras artificiais gigantes.
2. **Representação estatística (`procedural_approximation`)**: `MesoModulation`/`RegionalModulation`/`MacroModulation` em `512x512` funcionam como modulação tonal estatística suave, não substituindo macroestruturas geológicas ou blending multi-camada real.
