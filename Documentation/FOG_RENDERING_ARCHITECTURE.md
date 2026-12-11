# Arquitetura de Renderização Volumétrica — Fase 5 Refinada (`Engine C#`)

## Fluxo Unificado DirectX 12 (`Froxel Pipeline`)

Toda a névoa global, névoa rasteira, volumes locais SDF, névoas por altura/camadas e God Rays compartilham o mesmo pipeline de froxels gerenciado por `D3D12VolumetricLightingSystem` e `D3D12VolumetricFogSystem`:

```text
[CPU: ViewportGizmoController.BuildGpuFogVolumes]
   -> Culling de volumes invisíveis ou 100% transparentes
   -> Upload de até 64 GpuFogVolumeData (320 bytes/vol -> StructuredBuffer t7)
        |
        v
[Pass 1: CS_VolumetricInjectAndLight (VolumetricInjection.hlsl)]
   -> Reconstrução exponencial de worldPos com Blue Noise jitter
   -> EvaluateAllFogVolumes (FogVolumes.hlsli: Domain Warp 3D + SDF orgânico + BlendMode)
   -> Amostragem de CSM (t0) + CloudShadowMap (t1) + TransmittanceLUT (t2) + SkySH (t3)
   -> In-scattering solar + múltiplo espalhamento + irradiância do céu + reprojection TAA
        |
        v
[Pass 2: CS_VolumetricIntegrate (VolumetricIntegration.hlsl)]
   -> Acumulação analítica front-to-back Beer-Lambert (gVolEnabled || gVolFogVolumeCount > 0)
        |
        v
[Pass 3: PSMain (VolumetricComposite.hlsl)]
   -> Amostragem bilateral consciente de profundidade (gFroxelIntegrated)
   -> + Far-field Atmospheric Light Shafts
   -> Composição HDR linear contínua: SceneHDR * effectiveTrans + totalScatter
        |
        v
[Pass 4 (Opcional Editor): DrawEditorOverlays (EditorOverlayLines.hlsl)]
   -> Desenhado no BackBuffer somente fora de capturas de miniatura
```

## Organização de Arquivos Principais

- **C# DX12**: [D3D12VolumetricLightingSystem.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Graphics.D3D12/D3D12VolumetricLightingSystem.cs), [D3D12VolumetricFogSystem.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Graphics.D3D12/D3D12VolumetricFogSystem.cs), [D3D12Renderer.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Graphics.D3D12/D3D12Renderer.cs)
- **HLSL SM 5.0**: [FogVolumes.hlsli](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/FogVolumes.hlsli), [VolumetricCommon.hlsli](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricCommon.hlsli), [VolumetricInjection.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricInjection.hlsl), [VolumetricIntegration.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricIntegration.hlsl), [VolumetricComposite.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricComposite.hlsl)
- **Scene, Gizmos e UI**: [SceneModels.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Scene/SceneModels.cs), [ViewportGizmoController.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Editor.Bridge/ViewportGizmoController.cs), [FogVolumeInspector.tsx](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/EditorFrontend/src/components/FogVolumeInspector.tsx)
