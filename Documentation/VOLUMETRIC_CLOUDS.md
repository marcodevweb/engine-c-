# Nuvens Volumétricas — Engine C# (Fase 3)

## Visão Geral

O `VolumetricCloudSystem` (`D3D12VolumetricCloudSystem` + `Shaders/CloudCommon.hlsli` + `Shaders/VolumetricClouds.hlsl`) renderiza nuvens volumétricas tridimensionais reais por *ray marching* na GPU em DirectX 12, integradas ao sistema de atmosfera esférica existente (`PLANET_RADIUS_KM = 6360 km`).

## Texturas Procedurais Geradas via Compute Shaders (`Shaders/CloudNoiseGen.hlsl`)

As texturas são geradas uma única vez na inicialização ou quando `Seed` / `WeatherPreset` mudam, mantendo custo zero por frame:

| Recurso | Resolução | Formato | Canais / Conteúdo | VRAM |
|---|---|---|---|---|
| `CloudBaseShape3D` | `128 × 128 × 128` | `R8G8B8A8_UNorm` | `R`: Perlin-Worley FBM, `GBA`: Worley FBM multi-oitava | 8,0 MB |
| `CloudDetail3D` | `32 × 32 × 32` | `R8G8B8A8_UNorm` | `RGB`: Worley FBM de alta frequência para erosão de bordas | 0,125 MB |
| `CloudWeatherMap2D` | `512 × 512` | `R8G8B8A8_UNorm` | `R`: Cobertura, `G`: Tipo de nuvem, `B`: Umidade, `A`: Altitude | 1,0 MB |
| `CloudCurlNoise2D` | `128 × 128` | `R8G8B8A8_UNorm` | Campo vetorial Curl 2D para turbulência orgânica | 0,064 MB |
| `CloudBlueNoise2D` | `64 × 64` | `R8G8B8A8_UNorm` | Dithering quase-aleatório (R2 + IGN) anti-banding | 0,016 MB |

## Modelagem de Densidade e Tipos de Nuvens

- **Interseção Analítica**: `IntersectCloudShell()` calcula interseção exata raio-esfera entre `BaseAltitudeMeters` (padrão `1400 m`) e `TopAltitudeMeters` (padrão `4200 m`), limitada pela profundidade reconstruída da cena (`gPrepassDepth`).
- **Tipos Disponíveis (`CloudType`)**:
  - `Cumulus`: Base plana densa com topo arredondado em couve-flor.
  - `Stratocumulus`: Camada intermediária agrupada com cobertura ampla.
  - `Stratus`: Camada baixa contínua e uniforme.
  - `Cumulonimbus`: Torres verticais altas (até `6200 m+` no preset `Cumulus Altos`).
- **Otimizações do Ray Marching**:
  - *Blue Noise Jitter* no deslocamento inicial `tEnter + blueNoise * baseStep`.
  - *Empty Space Skipping*: avanço dobrado (`dt *= 2`) através de checagem grosseira (`SampleCloudDensityCoarse`) e recuo de meio passo ao encontrar borda.
  - *Adaptive Step Size*: aumento progressivo do passo em longas distâncias.
  - *Early Ray Termination*: encerramento imediato quando `transmittance < 0,01`.
