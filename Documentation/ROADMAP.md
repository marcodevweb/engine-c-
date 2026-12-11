# Roadmap de Evolução Futura (Pós-Fase 1)

Este documento descreve como integrar os sistemas planejados para as próximas fases sem quebrar a arquitetura da Fase 1.

## 1. Física (BepuPhysics 2 ou JoltPhysicsSharp)
- Adicionar projeto `src/Engine.Physics/` referenciando `BepuPhysics` ou `JoltPhysicsSharp` (ambas compatíveis com .NET 8 x64).
- Criar `PhysicsWorldSystem` executado em *fixed timestep* (`1/60s`) sincronizando `TransformData` das entidades da `Engine.Scene`.
- Gerar *Heightfield Collider* diretamente a partir da malha/heightmap do `TerrainComponentData`.

## 2. Carros Dirigíveis
- Implementar veículo com *raycast suspension* (4 rodas) ou *VehicleConstraint* do Jolt/Bepu sobre o heightfield do terreno.
- Adicionar modo *Play / Simulate* na barra superior do editor com câmera de perseguição alternável.

## 3. Importação de Modelos GLTF / GLB
- Adicionar `SharpGLTF.Core` em `Engine.Assets` para ler malhas, normais, UVs, hierarquia de nós e texturas embutidas.
- Converter primitivos em `MeshData` e enviar ao `D3D12Renderer.UploadOrUpdateMesh`.

## 4. Materiais PBR, Sombras e Iluminação Avançada
- Estender `VertexPositionNormalUv` com `Tangent` (`float4`) e `Shaders/PBR.hlsl` (Metallic/Roughness GGX + IBL).
- Adicionar *Shadow Map Pass* (`D32_Float` `2048×2048` ou *Cascaded Shadow Maps* de 3 cascatas para terrenos de km) no `D3D12Renderer`.
- Implementar *Texture2D SRV Descriptor Heap* para texturas albedo, normal e roughness.

## 5. Céu Procedural, Nuvens Volumétricas, Oceano e Vegetação
- **Céu Procedural**: *full-screen sky pass* com Rayleigh/Mie scattering usando `gSunDir` do `FrameConstants`.
- **Nuvens Volumétricas**: raymarching em *half-resolution* com ruído Worley/Perlin 3D e reprojection temporal (otimizado para 4 GB VRAM).
- **Oceano**: malha adaptativa com soma de ondas Gerstner em Vertex Shader e Fresnel/especular solar.
- **Vegetação**: `DrawIndexedInstanced` com *frustum culling* por chunk e LODs/impostors para manter >60 FPS na GTX 1650.

## 6. World Streaming, Componentes, Gizmos e Editor de Materiais
- **Sistema de Componentes**: evoluir `SceneEntity` para lista tipada `List<IComponent>` mantendo compatibilidade por `FormatVersion`.
- **Gizmos de Transformação**: renderizar alças 3D (translação/rotação/escala) em pass dedicado com `ray-plane` / `ray-axis` picking.
- **Editor de Materiais**: grafo nodal em React serializado em JSON compilando parâmetros ou variantes HLSL no backend C#.
