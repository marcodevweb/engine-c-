# Benchmark da Fase 2 — Material de Terreno na GTX 1650

## 1. Auditoria do Benchmark da Fase 1 (anomalia de resolução)

O arquivo `Screenshots/TerrainMaterialQuality/Performance/benchmark_results.json` (Fase 1) **não é comparável entre linhas**:

- Casos `01` a `06` rodaram com viewport **702×494** (VRAM 403 MB).
- Casos `07` a `14` rodaram com viewport **250×250** (VRAM 382 MB), porque o layout da janela mudou durante o teste.

Por isso, na Fase 1, presets mais pesados pareciam mais rápidos que o baseline. Esses números não devem ser usados para conclusões.

O mesmo problema se repetiu numa execução intermediária da Fase 2 (casos 03–08 caíram para 250×250). O script `Scripts/validate_terrain_material_phase2.mjs` foi corrigido para **validar `>= 1280×720` em cada caso** e abortar se a resolução cair.

## 2. Configuração do Teste (Fase 2)

| Item | Valor |
|---|---|
| GPU | NVIDIA GeForce GTX 1650 (3935 MB VRAM dedicada) |
| Resolução da viewport (saída = interna) | **1920×899** em todos os 8 casos |
| Render scale | 1.0 (sem upscaling) |
| Câmera | `(0, 20, 38)`, yaw -90°, pitch -24° |
| Cena | `--material-validation` (Terra 4K, 5 volumes de névoa, nuvens, God Rays ativos) |
| Aquecimento | 2,5 s antes do 1º caso; 0,9 s após cada troca |
| Amostragem | 2,8 s de telemetria `engine.telemetry` (~21–22 amostras) por caso |
| Comando | `node Scripts\validate_terrain_material_phase2.mjs --bench-only` |

## 3. Resultados (`Screenshots/TerrainMaterialPhase2/Performance/benchmark_results_phase2.json`)

| Caso | FPS médio | 1% low | GPU ms | CPU ms | VRAM (MB) | RAM (MB) |
|---|---|---|---|---|---|---|
| 01 Baseline (sem refinamento) | 61,30 | 44,91 | 13,27 | 6,66 | 460 | 124 |
| 02 Specular AA + Roughness Remap | 56,10 | 39,65 | 13,78 | 2,86 | 460 | 112 |
| 03 Macro Material Synthesis | 64,58 | 38,94 | 14,74 | 4,44 | 460 | 67 |
| 04 Preset Baixo | 65,03 | 36,32 | 15,65 | 7,38 | 460 | 72 |
| 05 Preset Médio | 45,30 | 23,81 | 16,15 | 3,42 | 460 | 69 |
| 06 Preset GTX 1650 Otimizado | 42,75 | 25,01 | 16,49 | 3,20 | 460 | 68 |
| 07 Preset Alto | 46,35 | 23,58 | 16,69 | 3,36 | 460 | 74 |
| 08 Preset Ultra | 49,88 | 27,84 | 17,20 | 3,31 | 460 | 72 |

## 4. Leitura Honesta dos Números

- **GPU ms é a métrica mais confiável aqui**: cresce de forma consistente de 13,27 ms (baseline) para 17,20 ms (Ultra). O custo total dos refinamentos de material na GPU é de **~2,2 a 3,9 ms** a 1920×899.
- **O FPS médio é ruidoso** nesta medição: os casos 01–04 ficam travados perto de ~60–65 FPS (limitados pelo ritmo de apresentação/composição), enquanto 05–08 caem para 43–50 FPS. A ordem 06 < 07 < 08 em FPS não é fisicamente esperada e indica variação de medição (sessões curtas de 2,8 s); o GPU ms de 06 (16,49) < 07 (16,69) < 08 (17,20) está na ordem correta.
- O preset **GTX 1650 Otimizado ficou em ~43 FPS médio / 25 FPS 1% low a 1920×899**, abaixo de 60 FPS. Nessa resolução, presets "Baixo" ou o caso 03 (só Macro Material) mantêm ~65 FPS.
- RAM do processo diminuiu ao longo da sessão (124 → ~70 MB) por coleta de lixo após o carregamento; não reflete custo dos presets.
- Nenhuma textura foi reduzida silenciosamente: todos os casos usam 4096×4096 com 13 mips.

## 5. VRAM e Compressão

| Item | Fase 1 | Fase 2 |
|---|---|---|
| Estimativa VRAM das texturas do material (`estimatedVramBytes`) | 269.484.028 B (~257,0 MiB) | **202.375.192 B (~193,0 MiB)** |
| Normal map 4096² + 13 mips | RGBA8 (~85,3 MiB) | **BC5_UNorm (~21,3 MiB)** |
| Economia | — | **~64 MiB** |

- `BaseColor` e o pacote `Roughness/AO/Height` continuam em RGBA8. Próximos passos possíveis (não implementados nesta fase):
  - **BC7** para `BaseColor` (sRGB) — ~4× menor, exige encoder de maior qualidade.
  - **BC4/BC5** para roughness/AO/height separados ou empacotados — também ~4×.
- O consumo total de VRAM reportado pelo processo foi **460 MB de 3935 MB**.

## 6. Capturas

- HUD da medição: [gtx1650_hud_hd.png](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Screenshots/TerrainMaterialPhase2/Performance/gtx1650_hud_hd.png) (nota: esta captura foi tirada após a janela ser restaurada pelo script de captura, por isso exibe 1423×761).
