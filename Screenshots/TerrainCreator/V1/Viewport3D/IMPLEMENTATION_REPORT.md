# Terrain Creator V1 — relatório de validação

Data da execução: 13 de dezembro de 2026. Branch: `codex/terrain-creator-v1-progress`.

## Implementado

- Downloads da biblioteca de heightmaps com tratamento do formulário de confirmação do Google Drive, IDs de arquivo previamente verificados, cookies e validação da resposta antes de aceitar o arquivo.
- Detecção de heightmap por nome sem confundir height com diffuse/albedo/color, thumbnail, normal, roughness, metallic ou máscara.
- Leitura de metadados raster para PNG, EXR, TIFF e JPEG; manifesto de instalação schema v2 inclui resolução, canais, profundidade e função dos mapas.
- Importador de heightmap com limite de leitura aumentado para até 70 milhões de pixels (permite o mapa EXR de 8192² na resolução alvo do importer).
- Presets de importação individuais para os 11 terrenos da biblioteca.
- Prévia 3D temporária no renderer DX12 com restauração do estado da cena/câmera e sem criar entidade no projeto.
- Exportação em lote de capturas PNG do renderer nativo, sem overlays, grade ou gizmos, e galeria HTML comparativa.

## Capturas reais

Pasta: `Screenshots/TerrainCreator/V1/Viewport3D/`. A galeria `index.html` contém 20 PNGs de 1920×1080 e metadados por quadro: vistas aérea e oblíqua dos 10 mapas que puderam ser decodificados/importados. Renderer/GPU informados pelo engine: NVIDIA GeForce GTX 1650, DirectX 12.

As entradas testadas cobrem Mountain Range 8K, Rocky Peaks, Rugged Rivers, Grand Mountain, Canyon River, Rocky Land Rivers, Dark Alien, Great Lakes, Ridge e Rolling Hills. Os mapas foram importados para malhas de validação de 1025². Os arquivos de origem e mapas complementares continuam na instalação local; os pacotes grandes são excluídos do Git para evitar commit de dezenas de gigabytes e limites de tamanho do GitHub.

O heightmap Landscape 16K (16384², 268.435.456 amostras) foi baixado e identificado como heightmap separado do diffuse, porém não pode ser decodificado/importado neste fluxo: supera o limite atual de 70 milhões de pixels e a memória prática disponível nesta máquina. Não há captura/render dele.

## Benchmarks GTX 1650

Execução curta, 120 quadros medidos por caso, 1 repetição; os JSONs completos estão em `Screenshots/UniversalPBR/V3_4/Benchmarks/`. Incluem FPS, 1% low, frametime médio/p95/p99 e frametime CPU/GPU. VRAM contabilizada para as texturas PBR do cenário: 386.924.560 bytes no layer base + 201.588.832 bytes nos layers secundários (4 layers); orçamento informado: 2.888.302.592 bytes. Isso não equivale ao uso total de VRAM do sistema.

| Resolução / terreno | Caso | FPS médio | 1% low | Frame time | CPU | GPU |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 1280×720, 2×2 km | Original | 80,01 | 46,80 | 12,50 ms | 12,39 ms | 12,11 ms |
| 1280×720, 2×2 km | Multi-layer | 35,72 | 16,84 | 28,00 ms | 27,95 ms | 27,87 ms |
| 1280×720, 2×2 km | Multi-layer + iluminação | 27,12 | 20,46 | 36,88 ms | 36,82 ms | 36,66 ms |
| 1920×1080, 2×2 km | Original | 66,82 | 28,44 | 14,96 ms | 14,75 ms | 14,43 ms |
| 1920×1080, 2×2 km | Multi-layer | 40,18 | 24,85 | 24,89 ms | 24,83 ms | 24,37 ms |
| 1920×1080, 2×2 km | Multi-layer + iluminação | 26,19 | 19,04 | 38,18 ms | 38,20 ms | 37,62 ms |
| 1920×1080, 4×4 km | Multi-layer | 20,52 | 17,90 | 48,73 ms | 48,77 ms | 48,12 ms |
| 1920×1080, 4×4 km | Multi-layer + iluminação | 13,97 | 8,86 | 71,59 ms | 71,49 ms | 70,98 ms |

As metas de 60 FPS em 720p e 30 FPS em 1080p não são atingidas nos casos PBR multi-layer/iluminação mais pesados; em 4×4 km o desempenho é ainda menor. Esses valores são da cena sintética deste benchmark e não uma medição de uso representativo do editor com todos os projetos.

## Validação e limitações

- `dotnet test Tests/Engine.Tests/Engine.Tests.csproj -c Release --no-restore -p:Platform=x64`: 111 aprovados, 0 falhos.
- `dotnet build src/Engine.Editor/Engine.Editor.csproj -c Release --no-restore -p:Platform=x64`: concluído; permanece aviso MSB3277 de referências WindowsBase/WebView2.
- `npm run build` no frontend: TypeScript e Vite concluídos; bundle JavaScript 768 KB (aviso de chunk >500 KB).
- Compilação/uso do shader confirmados pelas capturas DX12. A inspeção visual ainda mostra padrão fino/repetição perceptível e sombras muito fechadas em algumas encostas. A fase não deve ser considerada visualmente aprovada enquanto esses problemas do material forem corrigidos.
- A prévia limita o decode direto a 70 milhões de pixels; 16K precisa de streaming/tile decode para ser viável. O sistema mantém o asset e o manifesto disponíveis para implementação futura.
- O teste visual da ação “Prévia 3D” no modal do editor ainda depende da inicialização do Engine.exe Release atualizado; as capturas em lote pelo renderer DX12 foram validadas separadamente.
