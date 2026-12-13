# Terrain Creator V1 — implementação e validação

## Escopo real

O editor oferece criação de terreno vazio, importação de heightmap local e navegação/instalação de heightmaps do catálogo Motion Forge Pictures. Os fluxos usam o sistema de terreno, bridge, seleção e persistência já existentes. A resolução final do terreno é quadrada e sujeita aos limites do `TerrainGenerator`; fontes retangulares são reamostradas para essa grade.

O painel mostra uma planta esquemática e estimativas de área, vértices, triângulos, chunks e RAM. Não há preview 3D DX12 offscreen no diálogo. As miniaturas são imagens remotas oficiais, não renderizações da engine.

## Importação local

| Formato | Implementação atual |
| --- | --- |
| PNG | Grayscale, gray-alpha, RGB ou RGBA; 8/16 bits por canal. RGB vira luminância Rec. 709. Reamostragem bilinear. Limite de 512 MiB e 64 MP. |
| RAW/R16 | Inteiro unsigned 16-bit, dimensões explícitas, little ou big endian, flip vertical e inversão. A quantidade de bytes precisa corresponder exatamente às dimensões. |
| TIFF/TIF | Grayscale ou RGB, uint16 ou float32 IEEE, até quatro canais, leitura por scanline. O canal R/primeiro sample é usado; `MINISWHITE` de 16-bit é invertido. Layout planar separado não faz parte do fluxo validado. |
| OpenEXR | Leitura via TinyEXR.NET 1.3.0; HALF/FLOAT decodificados pelo pacote e canais R/G/B/A selecionáveis na bridge. Limite de 64 MP após a decodificação. |

Para PNG, RAW, TIFF e EXR, o editor fornece intervalo físico em metros, orientação/inversão quando aplicável e reamostragem para a resolução da malha. TIFF/EXR têm opção de normalizar o mínimo/máximo finito ao intervalo físico. Com normalização desativada, valores float são interpretados em metros e limitados ao intervalo; uint16 TIFF continua representado em 0..1. Valores não finitos de TIFF/EXR são substituídos pelo mínimo finito. O canal EXR padrão é R.

Os decoders de TIFF e EXR são dependências externas declaradas em `Engine.Terrain.csproj`: BitMiracle.LibTiff.NET 2.4.660 e TinyEXR.NET 1.3.0. A API de conveniência do TinyEXR converte a imagem para RGBA float; isso aumenta memória em relação ao tamanho comprimido do arquivo. O teste usa `ThirdParty/References/Terrain3D/.../hill1.exr`, presente no checkout atual.

## Catálogo e instalação

`Assets/TerrainLibrary/catalog.json` registra 11 heightmaps oficiais, URLs da página original e downloads, resolução, formatos, autoria declarada, mapas complementares e recomendações. Há também duas entradas informativas de pacotes Blender pré-configurados; o motor não executa nem importa `.blend`.

O serviço `TerrainLibraryService` apresenta o catálogo, baixa um item explicitamente escolhido, reporta progresso e aceita cancelamento. Baixa apenas por URL HTTPS oficial Motion Forge; valida ZIP contra path traversal, limita download a 8 GiB e extração a 8 GiB (2 GiB por entrada), localiza um arquivo de heightmap reconhecido e instala numa pasta temporária antes de mover para `Installed/<id>`. Arquivos HTML devolvidos por páginas de confirmação são rejeitados; o estado instalado vem do arquivo e manifesto em disco.

Validação de rede efetuada durante esta implementação: o pacote Rolling Hills (download 4960) foi realmente baixado, extraído e identificado como PNG de 257×257 pixels. A biblioteca registra a resolução anunciada de 1025×1025, portanto essa discrepância de resolução real/metadata precisa ser tratada como limitação do pacote e não como resolução efetivamente verificada. Outros links testados responderam com HTML de visualização/confirmação do Google Drive, que o serviço rejeitou com erro claro. Não há autenticação/automação de consentimento Google Drive, checksum publicado ou cache persistente do ZIP. Os dois Blender packages estão no JSON informativo, mas não são itens instaláveis do catálogo de heightmaps.

O catálogo atribui CC0 conforme o texto da página Motion Forge, que escreve “CCO 1.0 Universal”; a UI/documentação trata isso como CC0, mas a atribuição não foi verificada por licença separada para cada arquivo.

## Bridge, cena e persistência

- `terrain.create`: fluxo existente para terreno vazio.
- `terrain.pickHeightmap`: diálogo nativo permite PNG, RAW, R16, TIF/TIFF e EXR.
- `terrain.importCreate`: importa, valida a faixa e cria terreno usando caminho/persistência normais. TIFF/EXR recebem canal e normalização quando aplicáveis.
- `terrainLibrary.list`, `terrainLibrary.download`, `terrainLibrary.cancel`: catálogo, download e cancelamento com evento de progresso.
- A persistência do heightfield usa o mecanismo existente `Heightmaps/<entityId>.heightmap`; a seleção e sincronização da malha/chunks seguem os controladores atuais.

O importador não traz os mapas auxiliares de cor, normal, roughness, máscaras de rio ou material do mesmo pacote. Esses arquivos permanecem disponíveis na instalação, mas associar automaticamente um conjunto completo ao material ainda é trabalho futuro. Não altera o renderer nem produz preview/captura GPU.

## Arquivos principais

- `src/EditorFrontend/src/components/CreateTerrainModal.tsx`: diálogo, tabs, pesquisa, resoluções, formatos, catálogo e progresso.
- `src/EditorFrontend/src/store/useEngineStore.ts`: chamadas da bridge e estado do modal.
- `src/Engine.Editor.Bridge/EditorEngineController.cs`: picker, importação e comandos do catálogo.
- `src/Engine.Editor.Bridge/TerrainEditorController.cs`: integração da substituição do heightfield com o sistema de terreno/persistência.
- `src/Engine.Assets/TerrainLibraryService.cs`: catálogo, download, cancelamento, limites e extração segura.
- `Assets/TerrainLibrary/catalog.json`: metadados da fonte e entradas oficiais.
- `src/Engine.Terrain/TerrainHeightmap.cs`: decodificação PNG/RAW/TIFF/EXR e amostragem/resampling.
- `Tests/Engine.Tests/Phase6LandscapeEditorTests.cs`: teste de EXR real, criação de TIFF uint16, PNG e RAW.
- `Tests/Engine.Tests/TerrainLibraryServiceTests.cs`: conteúdo e URLs do catálogo.
- `Documentation/TERRAIN_CREATOR_V1.md`: escopo, comportamento validado e limitações.

## Validação executada nesta fase

- **Causa raiz do build Vite:** o caminho de checkout contém `#` (`engine c#`). A resolução de URLs/imports do Vite trata esse caractere como fragmento e gerava referências incorretas a `index.html`/artefatos antigos. O script `Scripts/build-frontend.ps1` agora cria um mapeamento `subst` temporário para compilar sob uma letra sem `#`; o `outDir` continua sendo `src/EditorFrontend/dist` e a entrada continua sendo o `index.html` fonte.
- **Causa raiz do teste de PNG bloqueado:** testes paralelos de controllers geravam thumbnails com nomes fixos na mesma pasta global de previews. Um teste lia enquanto outro regenerava o arquivo. `AssetStoreService` serializa a geração compartilhada com lock; o teste não foi desativado.
- Build Release da engine/editor efetuado anteriormente, incluindo dependências TIFF/EXR.
- Testes focados: importação TIFF uint16 sintética e importação do fixture OpenEXR real passaram (2/2). O fixture e sua licença MIT estão em `Tests/Engine.Tests/TestAssets`, sem depender do diretório de referências ignorado.
- Suíte completa após as alterações atuais: 111 aprovados, 0 falhas.
- Build de produção do frontend passou usando unidade temporária com `subst`, pois `#` no caminho nativo do checkout fazia Vite interpretar o restante do caminho como fragmento de URL.
- `Scripts/publish.ps1` publicou `Engine.exe` Release win-x64 e o bundle Vite atual para `EditorFrontend/`. O editor foi reaberto e a tela Biblioteca mostrou os 11 cards oficiais usando a GTX 1650 e DirectX 12.
- Não foram capturados frames de GPU nem medidos FPS, frametime ou VRAM: essa entrega adiciona criação/importação de heightmaps e biblioteca, não modifica material/renderizador e não valida aparência PBR.
- **V1 segue incompleta:** não há preview 3D independente com render target DX12; não há presets artísticos completos por mapa/material, importação de mapas complementares, preview/visualização de heightmap original, controles de câmera/wireframe, cache persistente do arquivo compactado, nem integração com pintura/camadas PBR para os assets Motion Forge. Os links de download que terminam em página Google Drive HTML não podem ser instalados pelo downloader atual. Por isso não foram baixados/importados os cinco terrenos solicitados e não foram gerados as capturas/galeria/benchmarks da especificação. Nenhum dos resultados ausentes é inferido a partir de testes ou screenshots da interface.
