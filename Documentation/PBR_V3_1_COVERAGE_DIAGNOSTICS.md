# Universal PBR V3.1 — Diagnóstico de Cobertura Geométrica (2 km)

## 1. Evidência Antes da Correção (Baseline V3)
- **Resolução inspecionada**: `1920x1080`
- **Arquivos de referência (`Screenshots/UniversalPBR/V3_1/Before/`)**:
  - `Terra-Depth-2000m.png`
  - `Terra-Normals-2000m.png`
  - `Terra-TerrainWireframe-2000m.png`
- **Região auditada**: caixa interior `(x = 550..1350, y = 600..850)` do terreno `2x2 km` visto a `2000 m`.
- **Contagem de pixels sem cobertura (cor de clear `RGB(0, 1, 1)`)**: **`9` pixels internos** coincidentes 1:1 entre `Depth` e `Normals`:
  1. `(1242, 604)`
  2. `(678, 627)`
  3. `(876, 666)`
  4. `(898, 668)`
  5. `(1111, 676)`
  6. `(837, 768)`
  7. `(626, 776)`
  8. `(556, 777)`
  9. `(583, 777)`

Esses 9 pixels apareciam diretamente na escrita de profundidade (`_prepassPso`) e no passe de iluminação/normais (`_litPso`), confirmando que **não se tratava de artefato de linearização do debug de profundidade**, mas de perda real de cobertura na rasterização de triângulos ao longo de emendas entre chunks com transição de LOD.

---

## 2. Causa Técnica Verificada
Em `src/Engine.Terrain/TerrainChunk.cs`:
- Os pipelines gráficos da engine operam com `FrontCounterClockwise = true` e `CullMode.Back` (mão direita, CCW voltado para a câmera).
- As quatro chamadas a `AddSkirtEdge` para as bordas internas (`StartZ > 0`, `EndZ < res - 1`, `StartX > 0`, `EndX < res - 1`) possuíam `flipWinding` invertido. Em consequência:
  - As normais das faces das skirts apontavam para o interior do chunk;
  - Vistas de fora através de uma fenda entre chunks de LOD diferentes (`LOD diff <= 1`), todas as skirts internas eram descartadas pelo backface culling.
- Adicionalmente, nas pontas adjacentes às bordas externas do terreno, o rebaixamento integral (`skirtDrop >= 9.75 m`) produzia projeções/agulhas abaixo da silhueta inferior externa do mapa.

---

## 3. Correção Implementada e Testes Automatizados
1. **Topologia e winding em `src/Engine.Terrain/TerrainChunk.cs`**:
   - Corrigidas as 4 flags `flipWinding`:
     - `StartZ > 0`: `true`
     - `EndZ < res - 1`: `false`
     - `StartX > 0`: `false`
     - `EndX < res - 1`: `true`
   - Rebaixamento `skirtDrop` atenuado para `0.05f` nos cantos de borda mundial externa, preservando `8448` triângulos por chunk de canto.
2. **Testes unitários adicionados (`Tests/Engine.Tests/TerrainCoverageAuditTests.cs`)**:
   - Verificação de índices válidos (`< vertices.Count`), ausência de triângulos degenerados, coincidência exata de coordenadas nas bordas compartilhadas em LOD igual e orientação externa (RH-CCW) das normais de todas as skirts.
   - `TerrainCoverageAuditTests`: `3/3` aprovados.
   - `Phase6LandscapeEditorTests.TerrainMesh_DoesNotExtendCrackSkirtsPastWorldBoundary`: aprovado.

---

## 4. Evidência Pós-Correção na GPU (2000 m, 1920x1080)
- **Arquivos verificados (`Screenshots/UniversalPBR/V3_1/DebugFar/`)**:
  - `Terra-Depth-2000m.png` (`.meta.json`: `drawCalls: 65`, `triangleCount: 294144`, `swapChainWidth: 702`, `swapChainHeight: 494`, `internalWidth: 1920`, `internalHeight: 1080`, `ev100: 14.2`)
  - `Terra-Normals-2000m.png`
  - `Terra-Coverage-2000m.png` (`DebugViewMode.Coverage = 110`)
- **Contagem de pixels escuros `RGB(0, 1, 1)` na mesma caixa `(550..1350, 600..850)`**:
  - **Depth 2000 m**: **`0`** pixels escuros (região preenchida com `RGB(187, 187, 187)`).
  - **Normals 2000 m**: **`0`** pixels escuros (`RGB(129, 187, 143)` / `RGB(151, 187, 131)`).
  - **Coverage 2000 m**: **`0`** pixels escuros (máscara verde sólida `RGB(72, 181, 114)`).
- **Silhueta inferior a 2000 m**: inspecionada visualmente em `Terra-Depth-2000m.png` e `Terra-Coverage-2000m.png`; borda contínua sem agulhas nos cantos.
