# Sistema de Pincéis e Preview 3D (`TerrainBrush`)

## Parâmetros e Perfis
Implementado em `src/Engine.Terrain/TerrainBrush.cs` e `TerrainBrushSettings`:
- **Formatos**: `Circle` (Circular), `Square` (Quadrado), `Ellipse` (Elipse), `AlphaBrush` (Máscara PNG importada via `TerrainAlphaMask.LoadFromPng` com amostragem bilinear) e `PatternBrush` (Padrão).
- **Perfis de Queda (*Falloff*)**: `Linear`, `Smooth` (Hermite), `Spherical`, `Gaussian`, `Tip`, `Hard` e `CustomCurve` (interpolação por pontos).
- **Transformações**: `RadiusMeters` (`1–300 m`), `Strength`, `Falloff`, `Smoothness`, `Spacing`, `RotationDegrees`, `HorizontalScale`, `VerticalScale` e `InvertMask`.

## Preview Tridimensional na Viewport
Em `TerrainEditorController.AppendOverlayLines`, o contorno do pincel acompanha ponto a ponto a altura real do terreno (`TerrainHeightmap.SampleHeight`) + deslocamento anti-Z-fighting (`+0.22 m`), renderizando:
- Anel/quadrado externo representando o raio total.
- Anel intermediário e anel interno representando a região de maior intensidade (`1 - Falloff`).
- Cruz central e vetor de direção na normal da superfície.
- Esquema de cores por ferramenta:
  - **Azul**: Elevar (`Sculpt`)
  - **Vermelho**: Rebaixar (`Lower` / `Esq+Dir`)
  - **Verde**: Suavizar (`Smooth` / `Shift+Esq`)
  - **Amarelo**: Aplanar / Terracear
  - **Roxo**: Erosões / Ruído / Carimbo
  - **Laranja**: Rampa / Seleção
- Durante a captura de miniaturas de projeto (`_pendingThumbnails`), `D3D12Renderer` oculta automaticamente os *overlays* e o preview do pincel.
