# Reconstrução Temporal das Nuvens — Engine C# (Fase 3)

## Objetivo

Permitir renderização em **Meia Resolução (`1/2`)** ou **Um Quarto (`1/4`)** mantendo silhuetas nítidas, sem ruído do *Blue Noise* e acima de **60 FPS** na GTX 1650 (`Shaders/CloudTemporal.hlsl`).

## Funcionamento (`CS_CloudTemporalReproject`)

1. **Reprojeção por Matriz Anterior (`gCloudPrevViewProj`)**: Projeta o raio da câmera na camada atmosférica média até o espaço de tela do frame anterior para localizar o texel correspondente no buffer ping-pong `CloudHistoryA` / `CloudHistoryB`.
2. **Neighborhood Clamping (AABB 3×3)**: Calcula os limites mínimo e máximo de radiância e transmitância na vizinhança `3×3` do frame atual, restringindo o histórico reprojetado a esses limites para eliminar *ghosting* e rastros durante rotações rápidas da câmera.
3. **Detecção de Rejeição e Desoclusão**: Mede a divergência entre o histórico bruto e o histórico restrito (`rejection = saturate(diff * 2,2)`), reduzindo dinamicamente o peso temporal de `0,84` (câmera estável) para `0,25` (movimento rápido ou corte de câmera).
4. **Reset Automático em Cortes de Câmera**: Saltos espaciais maiores que `150 m` em um único frame ou mudança de resolução/semente invalidam o histórico (`gCloudHistoryValid = 0`).
5. **Custo Medido na GPU**: `0,05 ms` em 720p e `0,117 ms` em 1080p no preset `GTX 1650 Otimizado`.
