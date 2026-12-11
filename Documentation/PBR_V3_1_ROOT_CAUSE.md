# Universal PBR V3.1 — Causa Raiz das Falhas e Diagnóstico Técnico

## 1. Referência de Revisão
- **Repositório público de referência (`main`)**: `b9461ceb2c075f779b7cd1dfa741fba75acfa2bc`
- **Commit local V3 observado antes da auditoria**: `5f6d4543f852bdbe97ce58e3e9b00a6cd7302967` (com trabalho V3 local em andamento)
- **Checkpoint Git pré-auditoria V3.1**: `4ce79c00194588cb050a3302eabec53c3dbb8626`
- **Backup de código e configuração antes da V3.1**: `Backups/V3_1_Before/`

---

## 2. Causas Raízes Identificadas

### A. Pontos Escuros em 2 km (Falha Real de Cobertura Geométrica nas Skirts Internas)
1. **Winding invertido em todas as 4 skirts internas (`src/Engine.Terrain/TerrainChunk.cs`)**:
   - Os PSOs do renderer (`_prepassPso` e `_litPso`) utilizam rasterização com `FrontCounterClockwise = true` e `CullMode.Back`.
   - Na implementação V3, `BuildMesh` gerava skirts internas com booleanos `flipWinding` invertidos nos quatro lados (`StartZ > 0`, `EndZ < res - 1`, `StartX > 0`, `EndX < res - 1`).
   - Como consequência, as normais geométricas das skirts apontavam para **dentro** do chunk em vez de apontar para **fora**, fazendo com que `CullMode.Back` descartasse todas as skirts nas costuras entre chunks de LODs diferentes.
   - Isso expunha pixels de fundo `RGB(0, 1, 1)` idênticos 1:1 nos passes de `Depth` e `Normals` a 2000 m (`9` pixels internos confirmados em `Screenshots/UniversalPBR/V3_1/Before/Terra-Depth-2000m.png` e `Terra-Normals-2000m.png`).
2. **Protrusão nos cantos das bordas externas (`skirtDrop`)**:
   - Skirts internas adjacentes às bordas externas do terreno aplicavam o `skirtDrop` integral (`>= 9.75 m`) até o vértice da borda externa, gerando pequenos picos/agulhas abaixo da silhueta inferior externa do terreno a 2 km.
   - A atenuação do `skirtDrop` para `0.05f` nos cantos externos preservou exatamente `8448` triângulos para chunks de canto e eliminou os artefatos na silhueta inferior.

### B. Derivadas em Ramos Divergentes e Composição de Normais (`Shaders/PbrLit.hlsl` & `Shaders/PbrMaterialSampling.hlsli`)
1. **Derivadas em fluxo divergente**:
   - `ddx`/`ddy` usados para `terrainMicroUv` e variância de normal em screen-space (`ddx(N)`, `ddy(N)`) estavam posicionados dentro de ramificações condicionais por material/camada pintada no pixel shader.
   - Em quads 2×2 na GPU, derivadas dentro de fluxo divergente ficam indefinidas/contaminadas nas bordas de máscara/branch. Elas foram movidas para antes/fora dos ramos divergentes.
2. **Normal blending vs. sobreposição de detalhe (RNM)**:
   - `BlendPbrSurface` em `Shaders/PbrMaterialSampling.hlsli` utilizava `normalize(lerp(a.NormalTS, b.NormalTS, w))`, inadequado para compor normais de detalhe sobre normal base.
   - Foram separados `BlendSurfaceCrossfade` (interpolação entre materiais distintos) e `ComposeDetailNormal` (Reoriented Normal Mapping em espaço tangente).
3. **`mesoFootprintLod` acoplado ao mapa 4K base**:
   - A normal de mesoescala (`gLayer1MesoNormal`, mapa `512x512`) era atenuada com base no `textureFootprintLOD` calculado sobre a textura base 4K de microescala, fazendo a normal de mesoescala desaparecer prematuramente quando o footprint de microescala crescia em médias distâncias.
   - O shader passou a consultar `gLayer1MesoNormal.GetDimensions(...)` para calcular `mesoFootprintLod` próprio e controlar seu alcance por `gLayer1MesoNormalMaxDist` (padrão `160 m`).

### C. Aparência Lisa/Uniforme em 25–100 m (Limitação Física de Material Único + Síntese Estatística)
1. O material `Ground079S` (`Terra`) representa solo fino com grânulos de ~1–3 cm; a 25–100 m, a filtragem anisotrópica correta (`SampleGrad` + cadeia de mipmaps completa) reduz esses grânulos a nível subpixel (~mips 3–5).
2. A síntese procedural atual (`src/Engine.Assets/PbrMaterialSynthesis.cs`, texturas `512x512` `PeriodicFbm`) aplica modulação estatística suave (`MesoAlbedoAmplitude = 0.14`, `RegionalAlbedoAmplitude = 0.11`) e variação de cor por macroescala, preservando a identidade física do `Ground079S` sem inventar rochas grandes artificiais.
3. Em contrapartida, como esperado e observado honestamente nas capturas `After/Terra-25m-1920x1080.png` e `After/Terra-100m-1920x1080.png`, um terreno plano com apenas um material de cascalho fino sem macroestruturas geológicas ou segunda camada física continua visualmente uniforme nessas distâncias intermediárias.

### D. Captura Offline vs. Resize do SwapChain
- Anteriormente, capturas em `1920x1080` redimensionavam o `_swapChain`, alterando a proporção/viewport do editor ativo.
- Em V3.1, `D3D12Renderer` passou a alocar `_offscreenCaptureColor` (RTV slot 4) em `EnsureOffscreenCaptureTarget` e exportar metadados em arquivos `.meta.json`, mantendo `_swapChain` intacto (`swapChainWidth: 702`, `swapChainHeight: 494`) durante capturas em `1920x1080`.
