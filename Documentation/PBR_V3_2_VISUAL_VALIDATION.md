# Universal PBR V3.2 — Validação Visual e Técnica (1920×1080 Offscreen)

## 1. Condições Controladas da Captura
- **Resolução real renderizada pela GPU**: `1920×1080` via alvo offscreen dedicado (sem resize do SwapChain).
- **Material avaliado**: `Terra` (`AmbientCG Ground079S` original `4096×4096`, `NormalDX`, `Roughness`, `AO`, `Height`).
- **Iluminação base da série de distâncias**: `Sun` em elevação `55°`, azimute `135°`, `95.000 lux`, exposição manual `EV100 = 14.2`, sem nuvens/neblina para isolar o transporte luminoso do material.
- **Galeria HTML comparativa**: [Screenshots/UniversalPBR/V3_2/Comparisons/index.html](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Screenshots/UniversalPBR/V3_2/Comparisons/index.html)

---

## 2. Análise das Capturas Inspecionadas

| Vista / Distância | Arquivo (`V3_2/`) | Observação Visual Real |
|---|---|---|
| **0,25 m & 0,50 m** | `After/Terra-0.25m-1920x1080.png`, `After/Terra-0.50m-1920x1080.png` | Grânulos originais do `Ground079S` extremamente nítidos, relevo consistente por POM e RNM sem brilho plástico/molhado e sem distorções. |
| **5 m** | `After/Terra-5m-1920x1080.png` | Detalhes granulares no primeiro plano com transição limpa para média distância, zero costuras de células hex. |
| **25 m & 100 m (planície central)** | `After/Terra-25m-1920x1080.png`, `After/Terra-100m-1920x1080.png` | Superfície contínua sem tiling repetitivo nem manchas circulares. Na planície central plana (`altNorm` baixa e `slope = 0`), a filtragem anisotrópica subpixel dos grânulos de cascalho fino ainda resulta em visual relativamente calmo/arenoso. |
| **2000 m (visão geral 2×2 km)** | `After/Terra-2000m-1920x1080.png` | **Avanço estrutural claro vs. V3.1**: enquanto a V3.1 era bege uniforme em todo o mapa a 2 km, a V3.2 exibe distribuição geológica contínua de estratos rochosos escuros e áreas sedimentares claras ao longo das cadeias de colinas e vales, com zero buracos de cobertura. |
| **Cobertura 2000 m** | `DebugFar/Terra-Coverage-2000m.png` | Máscara verde sólida com **0 pontos escuros** e silhueta externa limpa (preservado da V3.1). |
| **Encostas / Iluminação (Noon, SideLighting, Sunset, Neutral)** | `TechniqueComparison/Terra-Slopes-*.png`, `Terra-SideLighting-*.png`, `Terra-Sunset-*.png`, `Terra-NeutralLighting-*.png` | Resposta coerente do BRDF e da iluminação atmosférica por elevação/azimute solar, sem estouro especular artificial; vista `SculptedTerrain` revela leves ondulações diagonais herdadas da amostragem procedural/malha de altura em colinas suaves. |
| **Máscaras Multi-Camada (25 m)** | `Debug/Terra-MaterialMultiLayerMask-25m.png` | Na planície central plana a 25 m, a exposição de rocha (`B`) é nula (correto para terreno plano) e sedimentos (`G`) atuam suavemente, ativando camadas mais fortes nas encostas e cristas. |

---

## 3. Veredito Visual V3.2
- **Aprovado em cobertura geométrica, anti-tiling sem costura, preservação 4K de perto, resposta física sob diferentes ângulos solares e variação geológica em relevo/longa distância (2 km)**.
- **Ressalva honesta**: sem texturas dedicadas de um segundo/terceiro pacote PBR (ex.: rocha autoral 4K separada) e em áreas totalmente planas de `25–100 m`, o contraste intermediário continua moderado para não falsificar rochas gigantes sobre uma foto única de cascalho fino.
