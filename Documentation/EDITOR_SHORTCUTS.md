# Atalhos do Editor e Controles da Viewport

Todos os atalhos e gestos descritos abaixo correspondem exatamente ao tratamento de entrada em `MainForm.cs`, `EditorCameraController.cs` e `TerrainEditorController.cs`.

## 1. Câmera e Navegação Geral

| Atalho / Gesto | Ação |
| --- | --- |
| `Botão Direito (RMB) + arrastar` | Rotacionar câmera livremente (quando não estiver rebaixando com dois botões) |
| `Roda do Mouse` | Zoom para frente/trás (aproxima ou afasta na direção da câmera) |
| `Botão do Meio (MMB) + arrastar` | Pan lateral e vertical da câmera |
| `W / A / S / D` | Mover câmera para frente, esquerda, trás e direita |
| `Q / E` | Descer / subir câmera na vertical |
| `Shift` (durante `WASD/QE`) | Aceleração rápida da câmera (`3×`) |
| `Ctrl` (durante `WASD/QE`) | Movimento de precisão lento (`0.25×`) |
| `F` | Focar câmera na entidade selecionada |

## 2. Seleção, Gizmos e Histórico

| Atalho | Ação |
| --- | --- |
| `1` | Modo Selecionar (`Select`) |
| `2` | Modo Mover (`Translate`) |
| `3` | Modo Rotacionar (`Rotate`) |
| `4` | Modo Escalar (`Scale`) |
| `Ctrl + Z` | Desfazer (prioriza histórico de escultura de terreno no modo Esculpir) |
| `Ctrl + Y` ou `Ctrl + Shift + Z` | Refazer |
| `Ctrl + S` | Salvar projeto, cenas, heightmaps e atualizar miniatura da viewport |

## 3. Modo Esculpir (`Landscape / Terreno -> Esculpir`)

| Atalho / Gesto | Ação |
| --- | --- |
| `Botão Esquerdo (LMB)` | Aplicar ferramenta ativa sobre o terreno (com traço contínuo ao arrastar) |
| `LMB + RMB` (simultâneos) | **Rebaixar** o terreno imediatamente e suspender a rotação da câmera |
| `Shift + LMB` | Suavização temporária (`Smooth`) sem trocar a ferramenta selecionada |
| `Alt + Roda do Mouse` | Aumentar ou diminuir o raio do pincel em metros |
| `Ctrl + Roda do Mouse` | Aumentar ou diminuir a intensidade do pincel |
| `[` e `]` | Diminuir / aumentar rapidamente o raio do pincel |
| `Delete` | Restaurar a área selecionada para o heightmap original (ou deletar entidade fora do modo Esculpir) |
| `Esc` | Cancelar traço/rampa/seleção em andamento ou sair do modo Esculpir |

> **Observação**: Ao soltar `LMB` ou `RMB` durante um rebaixamento simultâneo, a máquina de estados em `TerrainEditorController` encerra o rebaixamento sem saltar bruscamente a câmera.
