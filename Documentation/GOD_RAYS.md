# God Rays Fisicamente Baseados — Engine C# (Fase 4)

## Princípio Físico (Sem Radial Blur Screen-Space)

Os raios crepusculares (*God Rays* / *Light Shafts*) **não** utilizam pós-processamento 2D radial nem sprites/billboards. Eles emergem diretamente do transporte de luz em meio participante resolvido em 3D dentro do frustum (`Shaders/VolumetricInjection.hlsl` + `Shaders/VolumetricIntegration.hlsl`):

$$
\sigma_e = \sigma_s + \sigma_a, \qquad T(\Delta z) = \exp(-\sigma_e \cdot \Delta z)
$$

Para cada froxel reconstruído em posição 3D de mundo `worldPos`:

1. Calcula-se a transmitância combinada até o Sol:
   - **Nuvens**: projeção oblíqua do raio solar contra `gCloudShadowMap` em `SampleVolumetricCloudShadow()` retornando cobertura e bordas de *silver lining*.
   - **Objetos / Terreno**: amostragem das 4 cascatas estabilizadas (`gShadowMap` + `gShadowDataCB`) com dithering XY sub-froxel (`±0.55 m` no plano horizontal) em `SampleVolumetricObjectShadow()`, eliminando degraus nas bordas de pilares, edificações e relevo.
2. Avalia-se a função de fase **Henyey-Greenstein Dual-Lobe** (`DualPhaseVolumetric()`): combina lobo frontal forte (`g = Anisotropy`, padrão `0,65–0,74`) com retroespalhamento suave (`g_back = -0,25`, peso `0,18`).
3. Quando `GodRaysEnabled == false`, o termo direcional anisotrópico é substituído por espalhamento isotrópico atenuado `(1 / 4π) * 0,22 * 0,35` apenas para preservar o *Height Fog* sem feixes direcionais.
4. Na composição (`Shaders/VolumetricComposite.hlsl`), sobre o fundo do céu (`isSkyPixel == true`), o termo aditivo é moderado (`0,65×` e transmitância mínima de céu) para preservar o azul profundo da atmosfera superior e evitar lavamento ao redor do Sol.

---

## Interação com Nuvens, Sol e Objetos

- **Raios atravessando nuvens**: aberturas no `CloudWeatherMap` e variações de densidade das nuvens modulam o `CloudShadowMap`, criando colunas alternadas de luz e sombra atmosférica sincronizadas com a velocidade do vento das nuvens.
- **Raios atravessando estruturas**: o pórtico com três pilares (`Pilar Fresta Leste 1..3` e `Viga Superior Pórtico`) na cena de validação bloqueia a luz direta solar e gera feixes volumétricos nítidos pelas frestas verticais, validados visualmente nas capturas `04_raios_bloqueados_objetos.png` e `10_debug_sombras_volumetricas.png`.
- **Oclusão por profundidade**: a leitura bilateral de `gPrepassDepth` na composição trava a integração exatamente no slice de profundidade da superfície opaca visível, impedindo vazamento de luz através de paredes ou colunas.

---

## Modos de Diagnóstico Relacionados

No seletor **Modo de Visualização** da viewport (`DebugViewMode`):
- `Volumétrico: Somente God Rays` — isola exclusivamente a radiância direcional espalhada.
- `Volumétrico: Sombras Combinadas` — exibe em escala de cinza o fator final de visibilidade `CloudShadow * ObjectShadow` dentro do volume.
- `Volumétrico: Oclusão Nuvens` / `Volumétrico: Oclusão Objetos` — isola separadamente o bloqueio de nuvens ou CSM.
