# Asset Store & Landscape Material Painting

## 1. Asset Store (`src/Engine.Assets/`)
- **Biblioteca Central**: `AssetStore/` (`Catalog/`, `Packages/`, `Metadata/`, `Thumbnails/`, `Previews/`, `Cache/`, `Database/`).
- **Primeiro Material Real**: **Terra** (`ground079s`), importado de `C:\Users\Cliente Xpert\Downloads\Ground079S_4K-JPG (1).zip`.
  - Mapas detectados: `Color`, `NormalDX`, `NormalGL`, `Roughness`, `AmbientOcclusion`, `Displacement`.
  - Miniatura e galeria PBR geradas localmente em `Thumbnails/` e `Previews/`.
  - Instalação atômica em `<Projeto>/Assets/Materials/Ground/Terra/` nas resoluções `1K`, `2K` e `4K`.
- **Interface React (`AssetStoreModal.tsx`)**: acessível pelo menu **Ferramentas** (`Loja de Assets`, `Biblioteca de Assets`, `Gerenciador de Materiais`, `Gerenciador de Instalações`), com 23 categorias, pesquisa, filtros, ordenação, favoritos e página de detalhes.

## 2. Landscape Material Painting (`src/Engine.Terrain/` & `Shaders/PbrLit.hlsl`)
- **Sistema de Pintura**: `TerrainPaintSystem`, `TerrainPaintMask` (weight maps normalizados e persistência binária `"ENGWM001"` em `WeightMaps/<id>.weights`), `TerrainPaintHistory` (Undo/Redo por patch).
- **11 Ferramentas**: `Paint`, `Erase`, `Smooth`, `Fill`, `Replace`, `SlopeMask`, `AltitudeMask`, `Procedural`, `Eyedropper`, `Restore`, `Stamp`.
- **Shader PBR (`PbrLit.hlsl`)**:
  - Descritores `t10` (Weight Map), `t11` (Albedo sRGB), `t12` (Normal), `t13` (Roughness/AO/Height) e sampler anisotrópico `s3`.
  - **Anti-Tiling**: amostragem estocástica determinística + variação Macro e Micro.
  - **Triplanar Mapping**: mistura automática em encostas íngremes.
  - **POM**: Parallax Occlusion Mapping próximo à câmera.
  - **16 Debug Views**: `MaterialBaseColor`..`MaterialComplexity` (`gDebugView == 68..83`).
  - **Preset GTX 1650 (`Equilibrado`)**: `StochasticBlend = 0.75`, `MacroVariation = 0.40`, `MicroVariation = 0.25`, `POM = desativado` por padrão para manter 4 GB VRAM seguros.
