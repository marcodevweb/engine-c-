# Height Fog Fisicamente Baseado — Engine C# (Fase 4)

## Formulação Exponencial por Altitude

O sistema de *Height Fog* opera integrado diretamente no mesmo passe de injeção de froxels (`Shaders/VolumetricInjection.hlsl`) que os God Rays, compartilhando a mesma grade logarítmica 3D e evitando qualquer duplicação da dispersão atmosférica já calculada no *Sky Atmosphere* e na *Aerial Perspective* (`Shaders/AerialPerspective.hlsl`):

$$
\rho(y) = \rho_0 \cdot \exp\Big(-\max(0,\; y - y_{\text{base}}) \cdot k_{\text{falloff}}\Big) \cdot \text{distanceFade}(d)
$$

Onde:
- $\rho_0$ (`FogDensity`): densidade óptica base ao nível do terreno (padrão limpo `0,00095` em `NaturalDaylight`; `0,0028` em `CloudBreak`; até `0,024+` em `DenseFog`).
- $y_{\text{base}}$ (`FogBaseHeightMeters`): altitude de referência em metros (padrão `0,0 m`).
- $k_{\text{falloff}}$ (`FogHeightFalloff`): taxa de decaimento exponencial com a altura (`0,035–0,065 m^-1`), concentrando aerossóis próximos ao solo sem encobrir o céu superior.
- `HeightFogMaxDistance`: distância limite (`550–1200 m`) com transição suave para evitar bordas abruptas no horizonte.

---

## Ruído Procedural Opcional de Densidade

Quando `DensityNoiseEnabled` é ativado (`VolumetricLightingInspector -> Ruído de Densidade`):
- Reutiliza a textura procedural 3D `CloudBaseShape3D` já carregada na GPU (custo adicional de VRAM **0 MB**), evitando alocações extras na GTX 1650.
- Modula sutilmente a densidade espacial com escala configurável (`NoiseScale`), força (`NoiseStrength`), velocidade (`NoiseSpeed`) e direção do vento (`WindDirectionX/Z`).
- Permanece desativado ou extremamente sutil (`NoiseStrength <= 0,25`) nas predefinições padrão para manter aparência atmosférica natural em vez de fumaça artificial.

---

## Separação Entre Iluminação Solar e Luz do Céu

- A iluminação direta solar recebida pela neblina passa pelas sombras volumétricas (Nuvens + CSM) e pela fase de Henyey-Greenstein.
- A contribuição indireta do céu é avaliada a partir do **Sky Irradiance SH** existente (`gSkySh`), controlada por `AmbientContribution`, preservando contraste e detalhes em áreas sombreadas próximas ao solo sem achatar a cena.
- Quando `GodRaysEnabled == false`, o *Height Fog* continua funcionando normalmente com espalhamento isotrópico atenuado.
