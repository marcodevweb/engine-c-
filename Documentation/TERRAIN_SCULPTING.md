# Sistema de Escultura de Terrenos (`TerrainSculptSystem`)

Todas as ferramentas de escultura operam sobre `TerrainHeightmap.Heights` em metros, de forma independente de FPS (`deltaTime`), com interpolação contínua ao longo do traço (`Spacing`) e respeito automático à máscara de seleção quando ativa.

## Ferramentas Implementadas

1. **Elevar (`Sculpt`)**: aumenta a cota conforme `RaiseSpeedMps * Strength * dt * brushWeight`.
2. **Rebaixar (`Lower`)**: reduz a cota (permitindo vales e depressões negativas até `MinHeightMeters`). Atalho simultâneo obrigatório: segurar **Botão Esquerdo + Botão Direito** suspende imediatamente a rotação da câmera e executa rebaixamento contínuo.
3. **Suavizar (`Smooth`)**: aplica filtro espacial Gaussiano com kernel `3×3`, `5×5` ou `7×7`, múltiplas iterações (`1..5`), preservação de detalhes (`SmoothDetailPreservation`) e preservação bilateral de encostas (`SmoothEdgePreservation`). Atalho rápido: **Shift + Botão Esquerdo**.
4. **Aplanar (`Flatten`)**: nivela para o alvo (`FirstClick`, `RegionAverage`, `ManualHeight` ou `Eyedropper`) nos modos `Both`, `RaiseOnly` ou `LowerOnly`.
5. **Criar Rampa (`Ramp`)**: define ponto inicial e ponto final por dois cliques na superfície e interpola uma rampa linear com atenuação lateral suavizada (`RampWidthMeters`, `RampSoftness`).
6. **Ruído / Montanhas (`Noise`)**: aplica variação orgânica contínua em espaço de mundo (`Perlin`, `Simplex`, `Fbm`, `Ridged`, `Cellular`, `DomainWarp`) com semente, frequência, amplitude, oitavas, lacunaridade, ganho, distorção e ângulo.
7. **Erosão Térmica (`ThermalErosion`)**: redistribui material em declives acima de `ErosionCriticalSlopeDeg` ponderado pela dureza do solo.
8. **Erosão Hidráulica (`HydraulicErosion`)**: simulação por gotas em pincel localizado ou execução global/seleção assíncrona com progresso em tempo real e cancelamento via `CancellationToken`.
9. **Terraceamento (`Terrace`)**: cria degraus e platôs configuráveis (`TerraceStepHeightMeters`, `TerraceSoftness`, `TerraceSlope`).
10. **Restaurar (`Restore`)**: interpola suavemente de volta para `OriginalHeights`, nível `Zero` ou `CustomHeight`.
11. **Selecionar Região (`Select`)**: pintura de seleção por pincel ou arrasto retangular/circular, com suporte a inverter, limpar, copiar, colar, elevar/rebaixar e restaurar seleção.
12. **Carimbo Geológico (`Stamp`)**: aplica formações prontas (`MountainPeak`, `Ridge`, `Crater`, `Mesa`, `Dune`, `Canyon`).
