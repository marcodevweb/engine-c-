# Licenças e Atribuições de Terceiros

Este projeto é uma engine gráfica própria e independente em C#, DirectX 12, HLSL e React/TypeScript, construída utilizando apenas bibliotecas de baixo nível e referências técnicas de código aberto compatíveis. Nenhuma engine comercial ou externa é vinculada como dependência de execução.

## 1. Referências Algorítmicas Utilizadas no Sistema de Terrenos (Fase 6)

Os arquivos clonados em `ThirdParty/References/` serviram exclusivamente como referência técnica e/ou adaptação algorítmica sob licença MIT:

### Auburn / FastNoiseLite
- **Repositório**: `ThirdParty/References/FastNoiseLite` (`https://github.com/Auburn/FastNoiseLite`)
- **Licença**: MIT License
- **Copyright**: `Copyright(c) 2020 Jordan Peck (jordan.me2@gmail.com)`, `Copyright(c) 2020 Contributors`
- **Uso no projeto**: Base conceitual e adaptação para C# das funções determinísticas de ruído procedural (`Perlin`, `Simplex`, `Fbm`, `Ridged`, `Cellular` e `DomainWarp`) em `src/Engine.Terrain/TerrainNoise.cs`.

### TokisanGames / Terrain3D
- **Repositório**: `ThirdParty/References/Terrain3D` (`https://github.com/TokisanGames/Terrain3D`)
- **Licença**: MIT License
- **Copyright**: `Copyright (c) 2023-2026 Cory Petkovsek, Roope Palmroos, and Contributors.`
- **Uso no projeto**: Referência arquitetural para organização em chunks, seleção de LOD por distância, saias de emenda entre níveis de detalhe (*edge skirts*) e fluxo de atualização parcial por região suja em `src/Engine.Terrain/TerrainChunk.cs`.

## 2. Stack Principal da Engine e do Editor

- **DirectX 12 / DXGI / DirectComposition (.NET 8)**: bindings via `Vortice.Windows` / `Vortice.Direct3D12` (MIT).
- **WebView2**: `Microsoft.Web.WebView2` (Microsoft WebView2 SDK License).
- **Frontend (`src/EditorFrontend`)**: React, TypeScript, Vite, Zustand, Tailwind CSS, Lucide React e Radix UI (MIT).

## 3. Aviso de Licença MIT (Terceiros)

As adaptações inspiradas em `FastNoiseLite` e `Terrain3D` preservam os respectivos avisos de copyright e condições permissivas da licença MIT reproduzidos nos arquivos `ThirdParty/References/FastNoiseLite/LICENSE` e `ThirdParty/References/Terrain3D/LICENSE.txt`.
