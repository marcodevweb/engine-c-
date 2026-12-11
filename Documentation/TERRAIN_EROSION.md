# Erosão Térmica e Hidráulica do Terreno

O sistema de erosão de `Engine.Terrain` (`TerrainSculptSystem.cs`) oferece simulação física de intemperismo térmico e transporte hidráulico de sedimentos tanto por pincel localizado quanto por execução global assíncrona.

## 1. Erosão Térmica (`TerrainSculptTool.ThermalErosion`)

Implementada em `ApplyThermalErosionDab`:

- Calcula o talude crítico a partir de `ErosionCriticalSlopeDeg` (`10°` a `75°`, padrão `32°`):
  - `tanTalus = tan(ErosionCriticalSlopeDeg)`
  - `talusX = tanTalus * StepX`, `talusZ = tanTalus * StepZ`
- Para cada amostra dentro do raio do pincel (respeitando `SelectionMask` quando ativa), avalia os 4 vizinhos cardinais (`±X`, `±Z`) e identifica o vizinho com maior excesso acima do ângulo de repouso (`diff - talus > 0.01 m`).
- Transfere material do ponto mais alto para o vizinho inferior usando taxa controlada por `(1 - ErosionHardness * 0.8) * Strength * max(dt * 12, 0.3)` (limitada entre `0.05` e `0.5`, multiplicando `0.45 * maxExcess * w`).
- Atualiza `Heights`, registra amostras originais em `TerrainHistory`, acumula fluxo em `ErosionFlow` e marca apenas a `TerrainDirtyRegion` afetada.

## 2. Erosão Hidráulica (`TerrainSculptTool.HydraulicErosion`)

Implementada por simulação baseada em gotas (`SimulateHydraulicDroplets`):

- **Modo pincel (`ApplyHydraulicErosionDab`)**: executa `clamp(ErosionIterations / 40, 80, 600)` gotas por aplicação filtradas pelo peso `EvaluateWeight` (`>= 0.05`).
- **Modo global assíncrono (`RunHydraulicErosionAsync`)**: executa em `Task.Run` de `1.000` a `120.000` gotas sobre o heightfield completo (ou apenas dentro de `SelectionMask` quando `onlySelected` estiver ativo e houver seleção), reportando progresso via `IProgress<float>` e permitindo cancelamento cooperativo com `CancellationToken` (desfazendo o histórico caso cancelado antes do commit).

### Dinâmica de cada gota
- Até `42` passos por gota (`maxSteps = 42`), amostragem bilinear contínua de altura e gradiente `(gradX, gradZ)`.
- Direção inercial controlada por `inertia = 0.08`, velocidade inicial `1.0`, gravidade `4.0` e inclinação mínima `minSlope = 0.01`.
- **Capacidade de transporte**: `max(-deltaH, minSlope) * speed * water * ErosionSedimentCapacity`.
- **Deposição**: ocorre quando `sediment > capacity` ou `deltaH > 0`, distribuindo sedimentos bilinearmente entre as 4 amostras vizinhas conforme `ErosionDeposition`.
- **Erosão**: ocorre quando há capacidade excedente, escavando o solo conforme `ErosionHardness` e `Strength`.
- **Evaporação**: `water *= (1 - ErosionEvaporation)`, encerrando a gota quando `water < 0.02`.

## 3. Parâmetros em `TerrainBrushSettings`

| Propriedade | Padrão | Função |
| --- | --- | --- |
| `ErosionIterations` | `15000` | Número de gotas (global) ou base para pincel (`1000..120000`) |
| `ErosionRain` | `1.0` | Volume inicial de água por gota (`0.2..3.0`) |
| `ErosionEvaporation` | `0.025` | Taxa de evaporação por passo (`0.005..0.25`) |
| `ErosionSedimentCapacity` | `4.0` | Capacidade máxima de carga de sedimento (`0.5..16.0`) |
| `ErosionDeposition` | `0.32` | Taxa de deposição quando excede capacidade (`0.05..0.85`) |
| `ErosionCriticalSlopeDeg` | `32` | Ângulo crítico de talude na erosão térmica (`10°..75°`) |
| `ErosionHardness` | `0.30` | Resistência da rocha/solo à remoção |
| `ErosionScale` | `1.0` | Fator de escala de referência |

## 4. Visualização e Diagnóstico

Durante a erosão térmica e hidráulica, `TerrainHeightmap.ErosionFlow` registra o acúmulo de escoamento e sedimentação (`0..10`), visualizável em tempo real na viewport pelo modo `DebugViewMode.TerrainErosionFlow` (`Shaders/PbrLit.hlsl`).
