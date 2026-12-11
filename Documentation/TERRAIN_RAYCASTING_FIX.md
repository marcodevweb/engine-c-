# Relatório Técnico — Correção do Raycasting e Alinhamento do Pincel (`TERRAIN_RAYCASTING_FIX.md`)

## 1. Causas Reais Identificadas para o Deslocamento do Pincel

Durante a auditoria completa da cadeia de entrada → projeção → altura (`MainForm` → `EditorShell` → `ViewportGizmoController` → `TerrainRaycaster` → `TerrainEditorController`), foram identificados **cinco fatores concretos** que provocavam divergência entre o clique visual e a região modificada:

1. **Imprecisão numérica no unproject de raio próximo ao Far Plane (`ViewportGizmoController.cs`)**:
   - `BuildRayFromScreen` reconstruía o raio transformando apenas um ponto no plano distante `ndcZ = 1.0` (`FarPlane = 15000 m`), sujeito a perda de precisão em `float32` pelo condicionamento `Far / Near = 60.000×` e usando `MathF.Abs(farClip.W)`.
   - **Correção**: reconstrução via unproject de dois planos próximos — `nearClip = (ndcX, ndcY, 0.0f, 1.0f)` (`nearPlane`) e `midClip = (ndcX, ndcY, 0.98f, 1.0f)` (`~12 m`) — com divisão assinada por `W` e normalização entre `nearWorld` e `midWorld`.
2. **Sincronização de Viewport Rect e DPI (`EditorShell.tsx` + `MainForm.cs` + `EditorEngineController.cs`)**:
   - `EditorShell.tsx` arredondava `getBoundingClientRect()` (`Math.round`) antes de aplicar o `devicePixelRatio` e dependia apenas do `ResizeObserver` do elemento central.
   - `MainForm.SetViewportRect` enfileirava `_renderer.Resize(pxW, pxH)`, mas `_lastViewportW` / `_lastViewportH` só eram atualizados no ciclo seguinte de `UpdateCameraAndSync`.
   - **Correção**: envio de coordenadas exatas em ponto flutuante com `dpr: window.devicePixelRatio || 1` em [EditorShell.tsx](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/components/EditorShell.tsx), disparo de `syncRect` em resize de painéis/janela e atualização imediata de `_controller.UpdateViewportDimensions(pxW, pxH)` em [MainForm.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor/MainForm.cs).
3. **Salto adaptativo excessivo no ray-march sobre cristas (`TerrainRaycaster.cs`)**:
   - O passo adaptativo `Math.Clamp(diff * 0.35f, cellStep, cellStep * 12f)` podia saltar até dezenas de metros sobre encostas íngremes e atingir o lado oposto ou um vale posterior.
   - **Correção**: `RaycastTerrainHit` usa passo conservador (`cellStep = clamp(min(StepX, StepZ) * 0.35, 0.25, 2.5)` dentro do intervalo de altura do chunk) com refinamento binário de `12` passos e seleção estrita da interseção válida mais próxima da câmera (`bestT`), além de atualizar `UpdateAllBounds()` quando `WorldOffset` muda.
4. **Estrutura única compartilhada `TerrainBrushHit` (`TerrainTypes.cs`, `TerrainEditorController.cs`)**:
   - Preview 3D, diagnóstico no HUD e aplicação da escultura agora consomem exatamente o mesmo `_lastHit` (`TerrainBrushHit` com `WorldPosition`, `LocalPosition`, `GridX/GridZ`, `ChunkX/ChunkZ`, `Distance`, `MouseLocalX/Y`, `NdcX/Y` e `ReprojectionErrorPx`).
5. **Rastreamento ao vivo de altura ao segurar o botão parado (`TickContinuousHold`)**:
   - Ao segurar o botão esquerdo sem mover o mouse, `HitWorldPos.Y` e `Normal` permaneciam congelados na altura antiga; agora são reamostrados ao vivo acompanhando a elevação.

## 2. Erro de Posicionamento Medido (Antes vs. Depois)

- **Antes**: divergência visível entre ponto clicado/preview em telas com deslocamento de painéis/DPI ou saltos em encostas e atraso de `HitWorldPos.Y` durante elevação parada (`deltaY` reportado como `0.00 m` em `1.6 s` de hold antes do ajuste).
- **Depois (validado ao vivo em [validate_terrain_refinement.mjs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Scripts/validate_terrain_refinement.mjs) via reprojeção `ProjectWorldToScreen`)**:
  - **Janela Normal — 9 regiões da viewport (`sup_esq` a `inf_dir`)**: erro mínimo **`0.0015 px`** (centro superior) e erro máximo **`0.0271 px`** (cantos superiores).
  - **Janela Maximizada — 9 regiões da viewport**: erro mínimo **`0.0057 px`** e erro máximo **`0.0712 px`** (todos bem abaixo do limite `< 1.0 px`).
  - **Teste unitário automatizado (`Raycast_NineViewportRegions_HasSubPixelReprojectionError_OnFlatElevatedAndOffsetTerrain`)**: aprovado para terreno plano, terreno com relevo montanhoso (`48 m`) e terreno deslocado da origem (`(320, 25, -180)`).
