# Iluminação Pré-Calculada e Mista (Baked & Mixed Lighting)

## Sistema de Baking Assíncrono (`Engine.Lighting`)

Implementado em `BvhAccelerator.cs`, `LightingBaker.cs` e `LightingPersistence.cs` sem travar a interface do editor:

- **Aceleração BVH**: constrói árvore BVH sobre todos os triângulos estáticos (`IsStatic = true`).
- **Atlas de Lightmap UV2**: empacota tiles por objeto estático com padding configurável (`LightmapResolution` de 128 a 1024, `TexelsPerMeter`, `SamplesPerTexel`, `BounceCount` de 1 a 4, `MaxRayDistance`).
- **Path Tracing Multi-Bounce + Denoising**: calcula rebotes indiretos com amostragem de hemisfério ponderada por cosseno e filtro espacial opcional.
- **Sondas de Luz (Probes)**: gera grade L2 SH para iluminar objetos dinâmicos.
- **Persistência em Projeto**: salva em `Assets/Lighting/` (`LightingData.json`, `Lightmaps/LightmapAtlas.hdrbin`, `LightProbes/Probes.json`).
- **Detecção de Alterações**: alterações na posição solar ou geometria marcam `BakedLighting.IsDirty = true` e alertam na aba **Iluminação Pré-Calculada**.

## Modos de Iluminação (`LightingMode`)

- **Tempo Real (`Realtime`)**: luz direta solar e sombras dinâmicas + GI em tempo real.
- **Pré-Calculada (`Baked`)**: utiliza o atlas de lightmap pré-calculado para objetos estáticos + sondas.
- **Mista (`Mixed`)**: combina luz solar direta e sombras em tempo real com iluminação indireta pré-calculada nos lightmaps (sem duplicar luz direta) e sondas para objetos dinâmicos.
