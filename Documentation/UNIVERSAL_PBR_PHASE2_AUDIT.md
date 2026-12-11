# Universal PBR — Fase 2 (estado técnico)

## O que já chega à GPU

- O shader `PbrLit.hlsl` já executa Cook–Torrance com GGX, Smith/Schlick, Fresnel Schlick, energia difusa reduzida por metalness, IBL aproximado do céu e iluminação indireta por SH/probes/SSGI.
- Terrenos pintados usam Base Color sRGB, Normal linear, Roughness/AO/Height lineares, amostragem hexagonal stochastic, variação em múltiplas escalas, filtragem de normal/roughness e POM adaptativo por distância.
- Nesta fase, Metallic, Emissive, Clear Coat e Clear Coat Roughness passaram pelo upload da camada de terreno e têm SRVs D3D12 dedicados. Canais ausentes são substituídos por fallbacks neutros inicializados; trocar para um material sem um mapa não reutiliza o mapa do material anterior.
- Mapas compactados aceitam resoluções distintas via reamostragem para o tamanho de referência antes de gerar os mipmaps.
- A captura nativa existente lê a backbuffer após tone mapping e salva PNG para thumbnails. Ela continua limitada ao tamanho do viewport e não é um renderer offscreen de resolução arbitrária.

## O que ainda não está integrado

- Os SRVs PBR adicionais são consumidos na camada de terreno. Materiais de meshes/objetos ainda usam parâmetros escalares; não há tabela por material de texturas no heap nem importação de objeto/submeshes com bindings PBR universais.
- Opacity e Transmission não têm pipeline de transparência/transmissão. Anisotropy, thickness e glossiness são preservados pelo Asset Store, mas não são avaliados pelo shader de terreno.
- Clear Coat recebe lobe direto GGX no terreno; não há IBL separado de clear coat nem thickness/refração.
- Não há streaming de texturas, orçamento/LRU de memória, compressão BC7/BC4 geral ou pré-filtragem GGX de cubemap. A normal pode usar BC5; as demais texturas usam formatos não comprimidos no upload atual.
- A captura de thumbnail existente não fornece as 12 distâncias, os quatro enquadramentos aéreos nem pares comparativos. Não foram inventadas medidas de FPS, VRAM ou imagens 1080p.

## Validação executada nesta etapa

- `dxc` compilou `VSMain` e `PSMain` do `PbrLit.hlsl`.
- `dotnet test Engine.sln -c Release -p:Platform=x64 --no-restore -m:1`: 59 aprovados.
- Frontend Vite compilado; bundle principal de 741,57 kB gzip 209,21 kB (aviso de chunk > 500 kB).
- `dotnet publish` Release `win-x64` concluiu em execução serial e os arquivos publicados foram copiados para a raiz.
- `Engine.exe --material-validation` abriu a cena; log confirma GPU GTX 1650 e cena de validação de material carregada. A inspeção da janela e a série de screenshots não foram concluídas nesta etapa.
