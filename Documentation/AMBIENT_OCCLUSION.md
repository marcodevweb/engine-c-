# Oclusão Ambiental (SSAO e GTAO) — Engine C#

## Implementação (`Shaders/AmbientOcclusion.hlsl`)

- **Prepass de Entrada**: utiliza `SceneDepth` (`D32_Float`) para reconstrução de posição em *view space* e `NormalBuffer` (`R16G16B16A16_Float`).
- **Modos Suportados**:
  - **Desligado (`Off`)**: limpa o buffer AO para `1.0` sem custo de amostragem.
  - **SSAO (`Ssao`)**: 12 amostras em hemisfério orientado pela normal com *Interleaved Gradient Noise* e *range check*.
  - **GTAO (`Gtao`)**: algoritmo *Ground-Truth Ambient Occlusion* baseado em horizontes (inspirado no **XeGTAO**), integrando ângulos de horizonte em 3 fatias × 4 passos por lado com visibilidade analítica ponderada pela normal projetada.
- **Filtro Bilateral (`PS_AoBlur`)**: suavização 5×5 sensível à profundidade (*edge-aware*), eliminando ruído sem borrar cantos ou criar halos escuros em planos abertos.
- **Aplicação Física**: a oclusão ambiental atenua **somente a iluminação indireta (GI + IBL)**, preservando a iluminação solar direta intacta.
- **Meia Resolução**: ativada por padrão no preset **GTX 1650 Otimizado** (~1,21 ms em 1920×1080).
