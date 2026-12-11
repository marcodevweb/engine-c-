# Universal PBR V3.4 — Alterações por Arquivo

## C# — Engine.Terrain
- `src/Engine.Terrain/TerrainMaterialLayer.cs` (novo)
- `src/Engine.Terrain/TerrainMaterialBlendSettings.cs` (novo)
- `src/Engine.Terrain/TerrainMaterialLayerStack.cs` (novo)
- `src/Engine.Terrain/TerrainMaterialDistribution.cs` (novo)
- `src/Engine.Terrain/TerrainPaintSystem.cs` (atualizado: persistência sidecar e `MoveLayer`)

## C# — Engine.Assets & Engine.Graphics
- `src/Engine.Assets/PbrMaterialProfiles.cs` (`CurrentSchemaVersion = 5`, perfis de sedimentos/terra fina)
- `src/Engine.Graphics/RenderTypes.cs` (presets `Cinematic`/`Custom`, `DebugViewMode` `117..129`, `TerrainLayerGpuDescriptor`, `TerrainVramDiagnostics`)
- `src/Engine.Graphics/IViewportRenderer.cs` (métodos de sincronização multicamada e VRAM)
- `src/Engine.Graphics/MeshTangentGenerator.cs` (`ComputeCornerAngleWeight`, acumuladores separados por orientação de UV)
- `src/Engine.Scene/SceneModels.cs` (metadados de camadas no terreno)

## C# — Engine.Graphics.D3D12
- `src/Engine.Graphics.D3D12/D3D12ObjectMaterialLibrary.cs` (novo: deduplicação por fingerprint e VRAM tracking)
- `src/Engine.Graphics.D3D12/D3D12GpuResources.cs` (`TerrainLayersCbData` `b3`, 512 bytes)
- `src/Engine.Graphics.D3D12/D3D12TerrainMaterialResources.cs` (`D3D12TerrainMultiLayerPool`, slots `512..524`, `t21..t33`)
- `src/Engine.Graphics.D3D12/D3D12SwapChain.cs` (`FrameLatencyWaitableObject`, `MaximumFrameLatency = 2`, `WaitForNextFrameReady`)
- `src/Engine.Graphics.D3D12/D3D12Renderer.cs` (`DescriptorCount = 576`, root params 5 & 6, `_frameStagingScratch`, `QueryLocalVramUsageMb` com throttle)

## HLSL — Shaders
- `Shaders/TerrainMaterialDistribution.hlsli` (novo)
- `Shaders/PbrMaterialSampling.hlsli` (`ComputeHeightBlendWeights4/5`, `BlendWorldNormalsNormalized`, `ComputeSpecularOcclusion`)
- `Shaders/PbrStochasticSampling.hlsli` (`SampleLayerHexStochasticPBR`)
- `Shaders/PbrLit.hlsl` (`b3`, `t21..t33`, derivadas fora de branches divergentes, DebugViews `117..129`)

## Bridge, Frontend & Testes
- `src/Engine.Editor.Bridge/TerrainEditorController.cs` e `EditorEngineController.cs`
- `src/EditorFrontend/src/types/engine.ts` e `src/EditorFrontend/src/components/TerrainLandscapeInspector.tsx`
- `src/Engine.Editor/PbrV34ValidationRunner.cs` (novo) e `src/Engine.Editor/Program.cs`
- `Tests/Engine.Tests/V34TerrainMaterialLayerTests.cs` (novo)
