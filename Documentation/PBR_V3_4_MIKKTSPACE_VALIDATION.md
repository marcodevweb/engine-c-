# Universal PBR V3.4 — Validação MikkTSpace e Tangentes 3D

## Melhorias Implementadas (`MeshTangentGenerator.cs`)
- Cálculo de peso angular por vértice (`ComputeCornerAngleWeight`) para suavização correta em malhas com triângulos de áreas/ângulos variados.
- Acumuladores de tangente e bitangente separados por orientação de UV (*handedness*), evitando cancelamento em *UV mirrored seams*.
- `GltfMeshImporter.cs`: preservação de tangentes autorais importadas de arquivos glTF/GLB e inversão correta de *handedness* quando há escala negativa.

## Validação
- DebugView `Debug_Tangents` (`1920x1080`) validado na cena `23_Objects_3D_PBR` com esferas PBR exibindo base TBN contínua e sem inversões abruptas.
- Testes automatizados em `Tests/Engine.Tests/V34TerrainMaterialLayerTests.cs` e suíte `Engine.Tests` (106/106 aprovados).
