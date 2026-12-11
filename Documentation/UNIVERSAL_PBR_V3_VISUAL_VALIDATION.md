# Universal PBR V3 — visual validation

## Captures

The final images were captured by the published Release executable through the DirectX 12 renderer and GPU readback. The capture mode sets a deterministic camera pose for each distance, uses 1920×1080 output, hides grid and editor overlays during the capture, and retains the validation scene's lighting and material. Baseline images are the prior Phase 3.2 captures. Matching distances are compared in `Screenshots/UniversalPBR/V3/Comparisons/`; the new 200 m capture has an exact baseline match, while the new 250 m distance has no exact 250 m baseline in that older set.

The run includes 0.5, 1, 2, 5, 10, 25, 50, 100, 200, 250, 500, 1000, and 2000 m, aerial, first-person, grazing-angle, material debug, 100 m geometry debug, 2 km geometry/depth/shadow debug, and all normal mip diagnostics. PNG dimensions are 1920×1080.

## Observations

- Close-range captures show granular Base Color/normal variation and preserve the source material's tan color identity.
- At 25 m and beyond, the surface becomes much smoother; the far-distance images do not demonstrate persistent pebble-scale details. The multiscale changes reduce obvious large tiling but do not yet meet the user's realism acceptance condition.
- The 2 km before/after comparison exposed jagged outer silhouettes. Holding outer chunks at LOD0 made the captured perimeter visibly straighter without changing source height samples.
- The 2 km depth and normal diagnostics still show small black coverage speckles across the visible surface. Because they occur in depth/coverage diagnostics, they are not confirmed as a material-color or shadow-only problem. Root cause is unresolved.
- The renderer's native capture still resizes the swapchain for capture, then reads the backbuffer and writes PNG. A dedicated offscreen color/depth target independent of the editor viewport is not implemented.
- No moving-camera sequence/video, dedicated steep-slope terrain, controlled sun-angle matrix, or full equal-exposure benchmark A/B was completed.

## Approval state

Visual validation remains open. The code, GPU captures, and benchmark establish real progress, but they do not support marking the complete V3 plan or material-quality acceptance as done. The remaining geometry speckles, persistent medium/far softness, dedicated offscreen capture, and mesh/material universality need further work.

## Revalidação de bordas e LOD — 2026-12-11

src/Engine.Terrain/TerrainChunk.cs agora omite skirts nos quatro limites externos do terreno e as emite somente em fronteiras internas. O seletor calcula os LODs desejados em duas etapas e relaxa chunks vizinhos para que a diferença adjacente não exceda um nível. Isso reduz os degraus abruptos de densidade; não elimina os pontos sem cobertura observados em 2 km, cuja origem ainda precisa ser isolada.

A captura Release foi repetida na GTX 1650. As comparações usam novamente os mesmos arquivos de baseline e a série atual de 1920×1080. A silhueta deixou de ter as grandes extensões triangulares das skirts; pequenas irregularidades ainda acompanham a amostragem de altura na borda. A imagem de 25 m conserva grão de cor, mas não mantém relevo aparente forte; a de 2 km continua com pontos escuros no depth debug.

## Medições atuais

Medição terrain benchmark, cena de 2×2 km, NVIDIA GeForce GTX 1650 (VRAM dedicada detectada: 3935 MB):

| Resolução | FPS em movimento | 1% low idle | Frame | GPU | CPU | VRAM usada |
|---|---:|---:|---:|---:|---:|---:|
| 1280×720 | 59,5 | 46,6 | 16,84 ms | 8,73 ms | 10,68 ms | 220 MB |
| 1920×1080 | 58,2 | 52,0 | 16,34 ms | 17,83 ms | 12,55 ms | 315 MB |

São medições do runner de terreno e não uma matriz de custo isolando Anti-Tiling, Meso/Macro, POM ou shader. O 1% low é calculado na etapa idle; GPU/CPU frametimes são médias de scopes separados e não devem ser somados. Os JSONs completos preservam os casos adicionais e memória do processo.

A suíte completa passou com 68/68 testes após o balanceamento. scripts/publish.ps1 publicou o Release x64 novamente. A engine também foi inicializada com o material de validação para inspeção.
