# Landscape Editor — Visão Geral

O **Landscape Editor** da **Engine C#** oferece um ambiente completo e nativo em C# (.NET 8), DirectX 12, HLSL e React/TypeScript para criação, visualização e escultura em tempo real de terrenos tridimensionais baseados em *heightmap* em precisão `float`.

## Principais Capacidades
- **Terrenos em Chunks Editáveis**: subdivisão padrão de `64×64` *quads* (`65×65` vértices) por chunk em `TerrainData` e `TerrainChunk`, suportando resoluções de `9×9` até `4097×4097` (16,78M vértices).
- **Quatro Modos no Editor**:
  - `Selecionar`: navegação e manipulação geral de entidades.
  - `Esculpir`: ativa o painel de 12 ferramentas na viewport, preview tridimensional do pincel conformado ao relevo, *raycasting* real e máquina de estados anti-conflito de mouse.
  - `Pintar Materiais`: arquitetura base preparada para futura etapa de *Layer Blending* PBR, sem controles fictícios.
  - `Configurações`: dimensões (`Largura`, `Comprimento`), altura mínima/máxima, resolução, escala LOD e material quadriculado PBR.
- **12 Ferramentas de Escultura**: `Elevar`, `Rebaixar`, `Suavizar`, `Aplanar`, `Rampa`, `Ruído / Montanhas`, `Erosão Térmica`, `Erosão Hidráulica`, `Terraceamento`, `Restaurar`, `Selecionar Região` e `Carimbo Geológico`.
- **Histórico com Patches Reversíveis (`TerrainHistory`)**: `Ctrl+Z`, `Ctrl+Y` e painel **Histórico do Terreno** com salto direto entre operações.
- **Integração Gráfica Nativa DX12**: atualização parcial apenas de *chunks* modificados (*dirty regions*), Cascaded Shadow Maps, fog volumétrico seguindo o relevo em tempo real (`128×128 R32_Float`) e 12 modos de visualização de depuração no `PbrLit.hlsl`.

## Arquivos Principais
- `src/Engine.Terrain/`: núcleo matemático, *heightmap*, ruído, pincéis, chunks, raycasting, histórico e escultura.
- `src/Engine.Editor.Bridge/TerrainEditorController.cs`: máquina de estados de entrada, preview 3D e sincronização com DX12 e React.
- `src/Engine.Graphics.D3D12/D3D12Renderer.cs` & `Shaders/PbrLit.hlsl`: pipeline wireframe, frustum culling, shaders de debug e streaming em lote para a GPU.
- `src/EditorFrontend/src/components/TerrainLandscapeInspector.tsx`: interface completa em PT-BR (100% português).
