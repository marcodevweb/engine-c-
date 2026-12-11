# Iluminação Volumétrica das Nuvens — Engine C# (Fase 3)

## Integração com Sol e Atmosfera

As nuvens utilizam diretamente a entidade `Sol` e as LUTs atmosféricas (`gTransmittanceLUT`, `gSkyViewLUT`, `gSkySH`):

- **Transmitância Solar**: A radiância direta solar que atinge a camada de nuvens é atenuada pela `gTransmittanceLUT` na altitude média da camada, assumindo automaticamente cores quentes no amanhecer/entardecer e branco neutro ao meio-dia.
- **Lei de Beer-Lambert**: Atenuação por passo $\Delta T = e^{-\sigma_e \cdot \Delta t}$, com $\sigma_e = \rho \cdot (\text{Extinction} + \text{Absorption})$.
- **Função de Fase Dual-Lobe Henyey-Greenstein (`DualLobePhase`)**: Combina espalhamento frontal ($g^+ \approx 0,78$) e retro-espalhamento ($g^- \approx -0,25$) com pico direcional para produzir *Silver Lining* físico ao olhar na direção do Sol.
- **Auto-Sombreamento (`MarchLightRay`)**: Marcha secundária adaptativa na direção solar (2 a 16 passos em cone amostral de 6 direções) integrando a densidade rumo ao Sol.
- **Aproximação de Múltiplo Espalhamento + Efeito Beer-Powder**: Soma duas oitavas secundárias com extinção reduzida (`0,24×` e `0,045×`) e resposta *powder* nas bordas densas para evitar nuvens cinzentas chapadas ou brancas sem profundidade.
- **Iluminação Ambiente do Céu & Perspectiva Aérea**: Amostra a irradiância esférica (`gSkySH`) para preencher regiões sombreadas com azul natural do céu e aplica neblina atmosférica distante sobre a radiância acumulada conforme a distância média até a nuvem.
