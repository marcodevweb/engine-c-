# Relatório Técnico — Refinamento da Escultura Natural e Desempenho (`TERRAIN_SCULPTING_REFINEMENT.md`)

## 1. Causa das Elevações Pontiagudas / Cilíndricas

A análise visual das capturas anteriores (por exemplo, `sculpt_fps_30plus_frame.png`) mostrou duas causas principais para o aspecto artificial/pontiagudo:

1. **Platô interno constante (`innerRadius = 1 - Falloff`) + falloff curto (`0.55`)**: com `Falloff = 0.55`, os `45%` centrais do pincel recebiam exatamente `weight = 1.0`, extrudando um cilindro de topo achatado com degrau abrupto na transição.
2. **Aplicação duplicada no loop de eventos do mouse (`HandlePointerMove` + `TickContinuousHold`)**: mover o mouse disparava `ContinueStroke(..., 1/60)` a cada `WM_MOUSEMOVE` (taxa de polling do mouse) *além* de `TickContinuousHold`, multiplicando a taxa de elevação de forma dependente de FPS/polling e gerando cristas irregulares.
3. **Esticamento vertical do material quadriculado em encostas íngremes**: a projeção apenas no plano `XZ` alongava os quadrados nas paredes das colinas.

## 2. Algoritmos Corrigidos e Novos Recursos

- **Perfis de Influência Naturais (`TerrainBrush.cs`)**:
  - **Smooth (Padrão)**: Quintic Smoothstep (`1 - t³ * (t * (6t - 15) + 10)`), com derivada nula no topo e nas bordas.
  - **Gaussian**: curva gaussiana normalizada com base contínua em `t = 1`.
  - **Broad Hill**: cúpula ampla (`cos(t * π/2)^1.35`).
  - **Mountain**: perfil montanhoso contínuo (`(1 - t²)^1.85 * (0.65 + 0.35 * (1 - t))`).
  - **Plateau**: topo plano central suave com descida quíntica nas bordas.
  - **Linear**, **Hard**, **Spherical**, **Tip** e **CustomCurve** preservados.
- **Presets Configuráveis (`TerrainEditorController.cs` + `TerrainLandscapeInspector.tsx`)**:
  - **Colina Natural** *(padrão ativo ao abrir modo Esculpir)*: Raio `40 m`, Intensidade `30%`, Falloff `85%`, Perfil `Smooth`, `24 m/s`, Suavização Automática `22%`.
  - **Montanha Suave**: Raio `100 m`, Intensidade `45%`, Falloff `80%`, Perfil `BroadHill`, `32 m/s`, Suavização Automática `25%`.
  - **Pequenas Irregularidades**: Raio `5 m`, Intensidade `15%`, Falloff `90%`, Perfil `Gaussian`, `12 m/s`.
  - **Escultura Precisa**: Raio `2 m`, Intensidade `10%`, Falloff `60%`, Perfil `Linear`, `10 m/s`.
  - Suporte para salvar presets personalizados via UI (`landscape.savePreset`).
- **Suavização Automática Opcional (`TerrainSculptSystem.ApplyAutoSmoothRegion`)**:
  - Passagem gaussiana 3×3 localizada exclusivamente na sub-faixa de linhas alteradas (`Array.Copy` parcial, sem copiar o heightfield inteiro), com preservação configurável de altura (`85%`) e detalhes (`35%`).
- **Independência de FPS e Taxa de Polling (`TerrainEditorController.cs`)**:
  - Guarda `_sculptedThisFrame` garantindo **no máximo uma aplicação por quadro renderizado** usando `deltaTime` real, além de distribuição de `subDt = dt / steps` em `ContinueStroke`.
  - Validado por teste unitário de 5 segundos em `30`, `60` e `120 FPS` com divergência inferior a `2%` (`~30 m` em todos).
- **Quadriculado Triplanar (`Shaders/PbrLit.hlsl`)**:
  - Mistura `XZ`, `XY` e `YZ` ponderada por `pow(abs(Normal), 4)` sob controle do checkbox `Quadriculado Triplanar` no inspetor, eliminando esticamentos em encostas íngremes.
- **Aviso de Resolução insuficiente**: o inspetor e o HUD alertam quando `RadiusMeters < 1.5 × Step`.

## 3. Arquivos Modificados

- **Terrain Core**: [TerrainTypes.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainTypes.cs), [TerrainBrush.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainBrush.cs), [TerrainRaycaster.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainRaycaster.cs), [TerrainSculptSystem.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainSculptSystem.cs), [TerrainChunk.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Terrain/TerrainChunk.cs).
- **Bridge & Host**: [BridgeProtocol.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor.Bridge/BridgeProtocol.cs), [ViewportGizmoController.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor.Bridge/ViewportGizmoController.cs), [TerrainEditorController.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor.Bridge/TerrainEditorController.cs), [EditorEngineController.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor.Bridge/EditorEngineController.cs), [MainForm.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Editor/MainForm.cs).
- **Graphics & Shaders**: [RenderTypes.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics/RenderTypes.cs), [SceneModels.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Scene/SceneModels.cs), [D3D12GpuResources.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics.D3D12/D3D12GpuResources.cs), [D3D12Renderer.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/Engine.Graphics.D3D12/D3D12Renderer.cs), [PbrLit.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Shaders/PbrLit.hlsl).
- **Frontend React**: [engine.ts](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/types/engine.ts), [useEngineStore.ts](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/store/useEngineStore.ts), [EditorShell.tsx](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/components/EditorShell.tsx), [TerrainLandscapeInspector.tsx](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/src/EditorFrontend/src/components/TerrainLandscapeInspector.tsx).
- **Testes e Validação**: [Phase6LandscapeEditorTests.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Tests/Engine.Tests/Phase6LandscapeEditorTests.cs), [BridgeAndCameraTests.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Tests/Engine.Tests/BridgeAndCameraTests.cs), [validate_terrain_refinement.mjs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Scripts/validate_terrain_refinement.mjs).

## 4. Desempenho Medido (NVIDIA GeForce GTX 1650)

- **Antes das otimizações de pipeline** (quando `_chunksNeedRefresh` reconstruía todos os chunks e cada upload chamava `WaitForGpu()`): quedas abaixo de `30 FPS` durante traços contínuos em edição interativa.
- **Depois** (medido durante escultura ativa + captura simultânea de vídeo em `1424×892` no script [validate_terrain_refinement.mjs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c#/Scripts/validate_terrain_refinement.mjs)):
  - **Mínimo**: **`58.5 FPS`**
  - **Média**: **`62.4 FPS`**
  - **Máximo**: **`67.1 FPS`** (acima de **`87 FPS`** em preview de câmera/idle com `GPU 4.2 ms`).
