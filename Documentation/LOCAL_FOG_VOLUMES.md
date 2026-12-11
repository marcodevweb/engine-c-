# Volumes Locais de Névoa (`Local Fog Volumes`)

## Formatos Geométricos com SDF Suave

Todos os cinco formatos definidos em `FogVolumeShape` são avaliados em espaço local inverso (`InvWorld`) em `Shaders/FogVolumes.hlsli` com `smoothstep` contínuo para evitar arestas geométricas rígidas:

1. **`Box` (Caixa)**: SDF por eixos independentes (`hEdge = max(EdgeSoftness, HorizontalFalloff)`, `vEdge = max(EdgeSoftness, VerticalFalloff)`).
2. **`Sphere` (Esfera)**: distância radial isotrópica ao centro normalizada pelo menor semi-eixo (`rEdge = max(EdgeSoftness, RadialFalloff)`).
3. **`Ellipsoid` (Elipsoide)**: distância elipsoidal nos três eixos `HalfExtents` independentes (`length(localP / HalfExtents)`).
4. **`Cylinder` (Cilindro)**: cilindro vertical no eixo Y combinando atenuação radial em `XZ` e atenuação vertical em `Y`.
5. **`Capsule` (Cápsula)**: segmento vertical com semi-eixos hemisféricos calculado via distância ponto-a-segmento.

## Controles de Dissipação e Borda

Cada volume local possui controles independentes persistidos no `.scene.json`:
- `EdgeSoftness`, `HorizontalFalloff`, `VerticalFalloff`, `RadialFalloff`
- `BottomFade` e `TopFade` dentro da altura normalizada `[0..1]` do volume
- `FadeDistanceMeters` e `MaxRenderDistanceMeters` (culling progressivo distante)
- `WidthMeters`, `LengthMeters`, `HeightMeters` + `Transform.Scale`

## Criação Interativa na Viewport

Pelo botão **`+ Criar Névoa`** ou menu `+` da Hierarquia, o usuário pode:
1. Criar instantaneamente (`Global`, `Rasteira`, `Local Caixa/Esfera/Elipsoide/Cilindro/Cápsula`, `Em Camadas`).
2. **Posicionamento por Clique (`ClickPlace`)**: exibe preview 3D acompanhando o raio do mouse sobre o terreno; clique posiciona, seleciona, abre `FogVolumeInspector` e ativa os gizmos. `Esc` cancela.
3. **Definição de Área (`AreaDrag`)**: clique e arraste sobre o terreno define largura e comprimento em tempo real em metros (`PreviewWidthMeters × PreviewHeightMeters × PreviewLengthMeters`), criando o volume ao soltar o botão.
