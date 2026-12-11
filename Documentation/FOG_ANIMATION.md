# Animação Volumétrica, Ruído Procedural 3D e Vento

## Ruído Procedural 3D Sem Custo Extra de VRAM

Para respeitar o orçamento de 4 GB de VRAM da GTX 1650, `FogVolumes.hlsli` reutiliza a textura procedural 3D `BaseShapeNoise` (`t8` no Injection / `t9` no Composite) com mipmapping e coordenadas contínuas em *world space* somadas a deslocamentos por `NoiseSeed`:

- **FBM Multi-Canal**: combina canais Perlin-Worley (`0.55*r + 0.30*g + 0.15*b`) em `uvwBase = (worldPos - flowOffset + seedShift) * NoiseScale`.
- **Detail Noise e Turbulência**: `DetailScale`, `DetailStrength` e `Turbulence` modulam erosões orgânicas evitando aparência de nuvem sólida ou blocos repetitivos.
- **Zero Regeneração por Frame**: a textura 3D não é regenerada durante a animação da névoa.

## Modos de Movimento (`FogMovementMode`)

Todos os deslocamentos temporais ocorrem no domínio procedural/shader usando tempo real em segundos independente do FPS:

1. **`InternalFlow` (Fluxo Interno)**: apenas as coordenadas de ruído deslocam-se na direção do vento (`WindSpeedMps`, `WindDirectionDegrees`, `VerticalMovement`); o volume permanece fixo na área configurada no editor.
2. **`VolumeDrift` (Deriva do Volume)**: desloca o centro de avaliação na GPU ciclicamente dentro de `MaxDriftDistanceMeters` (`LoopMovement`), **sem jamais alterar `Transform.Position` persistido no `.scene.json` ou acionar falsamente o autosave**.
3. **`Combined` (Combinado)**: une deriva limitada do volume e fluxo interno turbulento de detalhes.
4. **`UseGlobalWind` e `AnimationPaused`**: permite sincronizar automaticamente velocidade/direção com o vento atmosférico global ou pausar a animação individualmente no Inspector.
