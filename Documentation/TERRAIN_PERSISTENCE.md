# Persistência, Importação e Exportação de Heightmaps

A persistência do sistema de terrenos combina armazenamento binário de precisão `float32` em arquivo dedicado com escrita atômica e intercâmbio sem perdas em formatos `PNG 16-bit` e `RAW (R16)`.

## 1. Formato Binário Nativo (`.heightmap`)

Implementado em `TerrainHeightmap.SaveBinary` e `TerrainHeightmap.LoadBinary` (`src/Engine.Terrain/TerrainHeightmap.cs`):

- **Identificador mágico**: `"ENGHM001"` (8 bytes ASCII).
- **Cabeçalho**:
  - `Resolution` (`Int32`)
  - `WidthMeters` (`Single`)
  - `LengthMeters` (`Single`)
  - `MinHeightMeters` (`Single`)
  - `MaxHeightMeters` (`Single`)
  - `includeOriginal` (`Int32`, `0` ou `1`)
- **Corpo**:
  - `Heights` completo em IEEE 754 `float32` (`Resolution * Resolution * 4` bytes).
  - `OriginalHeights` opcional (`Resolution * Resolution * 4` bytes) utilizado pela ferramenta `Restore` para recuperar o relevo base mesmo após reabrir o projeto.
- **Escrita atômica**: grava primeiro em `<arquivo>.tmp` com `FileStream` exclusivo e substitui o destino via `File.Move(tempPath, filePath, overwrite: true)`, evitando corrupção em quedas de energia ou fechamento inesperado.

## 2. Integração com Projeto e Autosave

Em `TerrainEditorController.SaveAllTerrains` (`src/Engine.Editor.Bridge/TerrainEditorController.cs`):

- Cada entidade `EntityKind.Terrain` salva seu mapa em `Heightmaps/<entityId>.heightmap` dentro do diretório do projeto.
- Os metadados são vinculados em `TerrainComponentData` (`src/Engine.Scene/SceneModels.cs`):
  - `HeightmapRelativePath` e `OriginalHeightmapRelativePath`
  - `MinHeightMeters`, `MaxHeightMeters`, `ChunkSizeQuads` (`64`), `LodScreenErrorScale`
  - `Resolution`, `WidthMeters`, `LengthMeters`
- Ao carregar o projeto (`EnsureTerrainData`), caso `HeightmapRelativePath` exista no disco, o heightfield e o backup `OriginalHeights` são restaurados automaticamente na posição `WorldOffset` da entidade e sincronizados com a GPU e com o volume de névoa.

## 3. Importação e Exportação (16-bit PNG e RAW/R16)

Disponível via `TerrainHeightmap` e comandos `landscape.*` no editor:

- **Exportação `RAW 16-bit` (`ExportRaw16`)**:
  - Normaliza `Heights` pelo intervalo `[minRangeMeters, maxRangeMeters]` para `0..65535` em `uint16` *little-endian* (`BinaryPrimitives.WriteUInt16LittleEndian`).
- **Importação `RAW 16-bit` (`ImportRaw16`)**:
  - Lê grades quadradas `srcSize x srcSize` (`srcSize >= 9`) com suporte a `flipY` e `invert`, realizando reamostragem bilinear para a resolução atual do terreno.
- **Exportação `PNG 16-bit` (`ExportPng16`)**:
  - Gera arquivo PNG escala de cinza de 16 bits (`Png16Codec.WriteGray16Png`) preservando a faixa vertical configurada sem banda de 8 bits.
- **Importação `PNG` (`ImportPng`)**:
  - Decodifica PNG via `Png16Codec.ReadGrayNormalizedPng`, com opções `flipY`, `invert` e `normalize` (reajuste automático pelo mínimo/máximo da imagem), aplicando reamostragem bilinear via `ApplyResampledSource`.
