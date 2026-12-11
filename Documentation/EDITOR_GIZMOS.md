# Gizmos 3D, Ray Picking e Edição Visual na Viewport

## Arquitetura Nativa C# + DirectX 12

Toda a lógica de interseção, seleção e manipulação 3D reside em `src/Engine.Editor.Bridge/ViewportGizmoController.cs` integrada a `MainForm.cs` (DirectComposition/WebView2) e `D3D12VolumetricFogSystem.cs` (`Shaders/EditorOverlayLines.hlsl`).

- **Separação de Captura**: os overlays (`EditorOverlayLines.hlsl`) são renderizados sobre o `BackBuffer` **somente** quando `_pendingThumbnails.IsEmpty && settings.ShowEditorOverlays`, garantindo miniaturas `ProjectPreview.png` limpas sem gizmos ou linhas auxiliares.
- **Prioridade da Câmera**: enquanto o botão direito (`RMB`) ou roda do mouse estiverem em uso para olhar/mover/zoom, a navegação tem prioridade absoluta; WASD/QE permanecem intactos e atalhos `1`..`4` / `Esc` operam somente quando fora de campos de texto.

## Gizmos Disponíveis (`GizmoMode` & `GizmoSpace`)

1. **`Select` (`1`)**: apenas seleção direta por *ray picking* (AABB orientada por espaço local) — funciona inclusive quando `TransparencyPercent = 100%` ou sobre os limites auxiliares.
2. **`Translate` (`2`)**: eixos X (vermelho), Y (verde), Z (azul) + manipuladores planares (XY/XZ/YZ). Arrastar o eixo Y ajusta a altitude da névoa em tempo real.
3. **`Rotate` (`3`)**: anéis de rotação 3D nos três eixos com atualização da orientação local/global.
4. **`Scale` (`4`)**: alças com cubos nas extremidades nos três eixos para redimensionar `WidthMeters`, `HeightMeters` e `LengthMeters`.

## Recursos Adicionais de Edição

- **Espaço Global / Local**: alterna os eixos dos gizmos entre mundo e orientação do volume (`GizmoSpace.World` / `Local`).
- **Snap Configurável**: `PositionSnapMeters` (`1,0 m`), `RotationSnapDegrees` (`15°`), `ScaleSnap` (`0,25 m`).
- **Undo / Redo Agrupado por Arraste**: um único snapshot é empurrado no início do clique do gizmo (`BeginGizmoDrag`), evitando centenas de entradas no histórico durante o movimento contínuo do mouse.
- **Visualização de Limites (`ShowFogBounds`)**: exibe caixas delimitadoras, anéis elipsoidais/esféricos/cilíndricos/cápsulas e destaque dourado no volume selecionado.
- **Multiseleção (`Ctrl+Clique`) e Edição em Lote**: `scene.updateEntitiesBatch` propaga propriedades alteradas no `FogVolumeInspector` simultaneamente para todos os volumes selecionados.
