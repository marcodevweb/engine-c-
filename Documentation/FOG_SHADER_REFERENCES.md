# Referências de Shaders e Repositórios Open Source Analisados

Todos os repositórios abaixo foram clonados localmente para inspeção em `ThirdParty/References/` (excluídos do versionamento do engine via `.gitignore`). Nenhuma engine externa foi vinculada em tempo de execução.

---

## 1. EveryRay Rendering Engine — **MIT License**
- **Repositório**: https://github.com/steaklive/EveryRay-Rendering-Engine
- **Arquivos reais inspecionados**:
  - `content/shaders/VolumetricFog/VolumetricFog.hlsli`
  - `content/shaders/VolumetricFog/VolumetricFogMain.hlsl`
  - `content/shaders/VolumetricFog/VolumetricFogComposite.hlsl`
  - `source/EveryRay_Core/ER_VolumetricFog.cpp` / `.h`
- **O que existe e foi aproveitado (HLSL/DX12)**:
  - Pipeline compute de dois passes (`CSInjection` + `CSAccumulation`), reconstrução de posição exponencial em froxels com jitter por Blue Noise (`GetWorldPosFromVoxelID`), integração analítica Beer-Lambert por fatia (`Seb Hillaire / Frostbite slice transmittance`), função de fase Henyey-Greenstein e composição linear contínua `inputColor * scatteredLight.a + scatteredLight.rgb`.

## 2. VolumeFog (`wyzwzz/VolumeFog`) — **MIT License**
- **Repositório**: https://github.com/wyzwzz/VolumeFog
- **Arquivos reais inspecionados**:
  - `assets/glsl/FillVolumeMedia.comp`
  - `assets/glsl/CalcFroxel.comp`
  - `assets/glsl/Accumulate.comp`
  - `assets/glsl/TAA.comp`
- **O que existe e foi adaptado para HLSL/C#**:
  - Separação entre meio global de terreno e volumes locais delimitados (`FillVolumeMedia.comp` -> `EvaluateAllFogVolumes` / `StructuredBuffer`), avaliação por célula dos froxels, reprojeção temporal em frustum anterior com clamping de vizinhança (`Accumulate.comp` -> `VolumetricInjection.hlsl`). Não foi adicionada nenhuma dependência OpenGL.

## 3. Godot Engine (`godotengine/godot` + `godot-demo-projects`) — **MIT License**
- **Repositório**: https://github.com/godotengine/godot (e exemplo `3d/volumetric_fog` em `godot-demo-projects`)
- **Arquivos reais inspecionados**:
  - `servers/rendering/renderer_rd/shaders/environment/volumetric_fog.glsl`
  - `servers/rendering/renderer_rd/shaders/environment/volumetric_fog_process.glsl`
- **O que existe e foi adaptado para HLSL**:
  - Funções matemáticas de SDF normalizados contínuos (`Box`, `Ellipsoid` aproximação `k0*(k0-1)/k1`, `Cylinder`, mais `Sphere` e `Capsule`), atenuação suave nas bordas com `smoothstep`, parametrização de profundidade exponencial em froxels e atenuação por altura para névoa rasteira/local.

## 4. Godot Volume Fog Controller (`vladyna/godot-volume-fog`) — **MIT License**
- **Repositório**: https://github.com/vladyna/godot-volume-fog
- **Arquivos reais inspecionados**:
  - `scripts/VolumetricFogController.cs`
  - `shaders/volumentric_fog.gdshader`
- **O que existe e foi adaptado conceitualmente**:
  - Controle C# orientado a parâmetros expostos e modulação procedural de densidade por ruído com advecção temporal e gradiente vertical (`UVW.y * falloff`).

## 5. Flax Engine (`FlaxEngine/FlaxEngine`) — **Flax Engine EULA (NÃO copiado)**
- **Repositório**: https://github.com/FlaxEngine/FlaxEngine
- **Arquivos listados**: `LICENSE.md`, `Source/Shaders/Lighting/VolumetricFog.hlsl`, `VolumetricFog.shader`, `ExponentialHeightFog.hlsl`
- **Decisão de conformidade de licença**: como o arquivo `LICENSE.md` é regido pela *Flax Engine End User License Agreement* (não sendo MIT/Apache/BSD), **nenhum trecho de código shader ou C++ do FlaxEngine foi copiado ou adaptado**. Todas as implementações em C# e HLSL foram baseadas exclusivamente nas referências **MIT** listadas acima (`EveryRay`, `VolumeFog`, `Godot`, `godot-volume-fog`) e nas publicações abertas SIGGRAPH (Hillaire/Frostbite).
