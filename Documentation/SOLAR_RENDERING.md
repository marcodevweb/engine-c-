# Renderização Solar Aprimorada e Bloom HDR — Engine C# (Fase 3)

## Disco Solar Fisicamente Baseado (`Shaders/SkyPass.hlsl`)

Em vez de um círculo chapado ou malha 3D amarela, o disco solar faz parte integral do passe atmosférico em HDR (`R16G16B16A16_Float`):

- **Diâmetro Angular Real**: `0,53°` calibrado proporcionalmente ao campo de visão da câmera.
- **Antialiasing Subpixel**: Suavização baseada em derivada de tela (`fwidth(angle)`), eliminando serrilhado na borda do disco em qualquer FOV.
- **Escurecimento de Borda (*Solar Limb Darkening*)**: Perfil espectral dependente do canal (azul cai mais rápido que vermelho próximo ao limbo solar), conferindo centro intenso branco-dourado e borda ligeiramente mais âmbar.
- **Halo Atmosférico Mie**: Auréola contínua calculada via função de fase Henyey-Greenstein e queda exponencial dupla sobre a transmitância atmosférica, sem degraus ou anéis de *banding*.
- **Oclusão Contínua por Nuvens (`Shaders/CloudComposite.hlsl`)**: Como o Sol é renderizado no buffer HDR antes da composição volumétrica (`finalHdr = baseHdr * transmittance + cloudRadiance`), nuvens finas atenuam parcialmente o Sol enquanto nuvens densas o bloqueiam conforme a transmitância real do volume.

## Bloom HDR Conservador de Energia (`Shaders/HdrBloom.hlsl` & `D3D12BloomSystem.cs`)

1. **Prefilter**: Extração HDR com joelho suave (`BloomThreshold = 1,35`) e limitação de picos extremos anti-firefly.
2. **Downsample 13-tap (Jimenez)**: Cadeia de 5 mips em resolução reduzida.
3. **Upsample Tent Filter 3×3**: Reconstrução aditiva ponderada com controle de raio (`BloomRadius`), combinada antes da exposição e Tone Mapping ACES/Neutral Filmic em `ToneMap.hlsl` em **~0,28 ms** em 1080p.
