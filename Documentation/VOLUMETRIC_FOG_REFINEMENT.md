# Refinamento Gráfico — Névoa Volumétrica Baseada em Implementações Open Source (`Engine C#`)

## 1. Diagnóstico das Causas da Implementação Anterior

Antes da refatoração, a inspeção direta dos shaders e do pipeline DX12 identificou **6 problemas estruturais** responsáveis pela aparência uniforme, escura/homogênea e com contornos geométricos ocasionais:

1. **`CS_VolumetricIntegrate` bloqueado quando God Rays base estavam desativados** ([VolumetricIntegration.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricIntegration.hlsl)):
   - A condição `if (gVolEnabled > 0.5f)` ignorava voxels de `FogVolume` caso o sistema base de `VolumetricLighting` estivesse desligado. Corrigido para `if (gVolEnabled > 0.5f || gVolFogVolumeCount > 0)`.
2. **Ruído simples sem Domain Warping e com onda periódica `sin*cos`** ([FogVolumes.hlsli](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/FogVolumes.hlsli)):
   - O cálculo de densidade usava apenas uma amostra `uvwBase` + termo trigonométrico `sin(x)*cos(z)`, gerando regiões homogêneas ou padrões levemente repetitivos.
3. **Contorno SDF externo visível e topo plano em névoa rasteira**:
   - A modulação por ruído era multiplicada somente após o cálculo do SDF, deixando o contorno geométrico externo da caixa/esfera/camada visível sob certos ângulos e produzindo um topo horizontal uniforme.
4. **Iluminação volumétrica sem autoextinção direcional interna e fase conservadora**:
   - Volumes espessos recebiam pouca diferenciação luminosa entre a face/topo voltado para o Sol e as regiões sombreadas internas.
5. **Corte artificial de transmitância no encontro com o céu (`isSky`)** ([VolumetricComposite.hlsl](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/Shaders/VolumetricComposite.hlsl)):
   - `lerp(1.0f, totalTrans, 0.25f)` descartava `75%` da extinção próxima diante de pixels de céu no horizonte, criando degrau entre terreno e horizonte.
6. **Ausência de `LinearWrap` (`s2`) no `CompositeRootSig`** ([D3D12VolumetricLightingSystem.cs](file:///C:/Users/Cliente%20Xpert/Downloads/engine%20c%23/src/Engine.Graphics.D3D12/D3D12VolumetricLightingSystem.cs)):
   - As visualizações de diagnóstico da Fase 5 em `VolumetricComposite.hlsl` reutilizavam `gLinearClamp` para coordenadas contínuas em world space.

---

## 2. Soluções Aplicadas

- **3D Domain Warping + Anisotropia de Camada Rasteira**: deslocamento em duas etapas usando a textura 3D `BaseShapeNoise` em coordenadas contínuas de world space (`0 MB` extra de VRAM), com esticamento horizontal para lençóis de névoa rasteira e erosão orgânica direta sobre as distâncias SDF (`Box`, `Sphere`, `Ellipsoid`, `Cylinder`, `Capsule`).
- **Erosão Orgânica do Topo da Névoa Rasteira**: `perturbedThickness = LayerThickness + heightJitter` e decaimento exponencial modulado por ruído eliminam superfícies horizontais rígidas.
- **Iluminação Física Calibrada**: fase dual-lobe Henyey-Greenstein adaptada do EveryRay/Frostbite, segunda oitava de múltiplo espalhamento, autoextinção solar aproximada pela profundidade óptica local (`solarSelfTrans`), céu indireto via SH (`EvalVolSkyAmbient`) e oclusão unificada via CSM + Cloud Shadow Map.
- **Composição HDR Contínua**: aplicação completa de `nearVol.a` diante do terreno e horizonte (`nearVol.a * lerp(1.0f, farVol.a, 0.35f)` no céu), antes do Bloom e do ACES Tone Mapping.
- **9 Presets Calibrados + Reset Individual no Inspector**: `Névoa Rasteira Cinematográfica`, `Névoa Matinal Realista`, `Névoa de Floresta`, `Névoa de Rio`, `Névoa de Montanha`, `Névoa Densa`, `Névoa de Estrada`, `Névoa Noturna` e `Névoa Colorida`, com botões individuais de restauração nos sliders e tooltips explicativos.
