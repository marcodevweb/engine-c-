# Sistema de Névoa Volumétrica Global e Local — Fase 5 (`Engine C#`)

## Arquitetura Unificada

A Fase 5 integra o **`VolumetricFogSystem`** diretamente ao pipeline de froxels DirectX 12 existente (`D3D12VolumetricLightingSystem` + `D3D12VolumetricFogSystem`), sem criar um segundo pipeline redundante nem recorrer a billboards 2D ou filtros de tela inteira.

1. **Separação de Dados e Renderização**:
   - **Entidades e Componentes**: `EntityKind.FogVolume` e `FogVolumeComponentData` em `src/Engine.Scene/SceneModels.cs`.
   - **Empacotamento GPU**: `GpuFogVolumeData` (`320` bytes alinhados em `Pack = 4`) em `src/Engine.Graphics/RenderTypes.cs`.
   - **Upload e Overlays DX12**: `D3D12VolumetricFogSystem` em `src/Engine.Graphics.D3D12/D3D12VolumetricFogSystem.cs` mantém o `StructuredBuffer<GpuFogVolume>` (até `64` volumes ordenados e filtrados por distância na CPU, SRV slot `132`) e o buffer de linhas auxiliares do editor (`EditorOverlayLines.hlsl`, desenhado no BackBuffer antes do `Present`, omitido durante capturas de miniatura).
   - **Avaliação Unificada em Froxels**: `Shaders/FogVolumes.hlsli` avalia todos os volumes ativos dentro do compute shader `Shaders/VolumetricInjection.hlsl` (`register(t7)`) e compartilha o meio participante com o `CS_VolumetricIntegrate` e `Shaders/VolumetricComposite.hlsl`.

## Tipos Suportados

- **Névoa Global (`FogVolumeKind.Global`)**: cobertura ampla (`4000×4000×180 m` por padrão) com decaimento por altitude.
- **Névoa Rasteira (`FogVolumeKind.Ground`)**: rente à superfície, acompanhando o terreno (`TerrainFollowing = true`) e concentrando-se em depressões.
- **Volume Local (`FogVolumeKind.Local`)**: instância delimitada no espaço 3D (`Caixa`, `Esfera`, `Elipsoide`, `Cilindro`, `Cápsula`) com bordas suaves via SDF.
- **Névoa por Altura (`FogVolumeKind.Height`)**: densidade controlada exponencialmente entre `MinAltitudeMeters` e `MaxAltitudeMeters`.
- **Névoa em Camadas (`FogVolumeKind.Layered`)**: camadas horizontais independentes com `LayerThicknessMeters`, `BottomFade` e `TopFade`.

## Lei de Beer-Lambert e Transparência Física

A transparência artística (`0%` a `100%`) multiplica de forma consistente tanto o coeficiente de extinção quanto o espalhamento físico (`Opacity = clamp(1 - TransparencyPercent / 100, 0, 1)`). Volumes com `TransparencyPercent >= 99,99%` são ignorados no upload para a GPU para custo zero de processamento, preservando contornos e *ray picking* no editor.

$$T = \exp\left(-\int \sigma_t(x)\,dx\right)$$

## Mesclagem de Múltiplos Volumes (`FogBlendMode`)

- **`Additive`**: soma fisicamente densidade, espalhamento ponderado e emissão de volumes sobrepostos.
- **`Maximum`**: preserva o perfil de densidade dominante nas regiões de intersecção.
- **`Override`**: ordena por `Priority`, permitindo que volumes prioritários substituam gradualmente volumes abaixo na pilha.

## Predefinições (`FogPreset`)

O inspetor oferece 10 predefinições em português (`FogVolumeComponentData.ApplyPreset`): `Névoa Rasteira Suave`, `Névoa Matinal`, `Neblina de Floresta`, `Névoa de Rio e Lago`, `Neblina de Montanha`, `Neblina Densa / Cerração`, `Neblina de Estrada`, `Neblina Noturna`, `Névoa Colorida` e `Personalizado`.

## Visualizações de Debug na Viewport

`DebugViewMode` inclui `12` modos dedicados (`FogDensity` até `VolumeCountPerTile`): Densidade Volumétrica, Extinção/Opacidade, Transmitância, Espalhamento e God Rays, Albedo, Máscara SDF, Sobreposição de Volumes, Terrain Following, Ruído 3D, Direção do Vento, Grade Froxel e Volumes Ativos por Raio.
