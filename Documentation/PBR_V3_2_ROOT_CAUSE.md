# Universal PBR V3.2 — Causas Raízes Identificadas e Corrigidas

## 1. Buffer Copy Limit em `D3D12Renderer.AllocCb<T>` (`src/Engine.Graphics.D3D12/D3D12Renderer.cs`)
- **Sintoma observado**: Ao expandir `LitFrameCbData` de `1024` para `1280` bytes, `RenderFrame()` lançou `ArgumentOutOfRangeException (Parameter 'sourceBytesToCopy')` e deixou o `ID3D12CommandAllocator` sem reset em frames subsequentes (`E_FAIL`).
- **Causa raiz**: `AllocCb<T>` na linha `1251` possuía o limite fixo `1024` como tamanho de destino em `Buffer.MemoryCopy(pSrc, _cbMapped + offset, 1024, sizeof(T))`, mesmo quando `cbCursor` reservava espaço alinhado a 256 bytes em um ring buffer de `16384` bytes.
- **Correção**: Uso de `int alignedSize = (sizeof(T) + 255) & ~255;` como capacidade de destino e avanço do cursor.

## 2. Persistência de Configurações do Material e Detecção Falsa de Instalação (`TerrainEditorController.cs` & `EditorEngineController.cs`)
- **Causa raiz A**: `TerrainEditorController.ApplyMaterialTuning(...)` atualizava apenas `_layer1Tuning` em memória sem gravar de volta em `*.material.json`; ao reabrir o projeto ou a cena de validação, ajustes do Inspector eram perdidos.
- **Correção A**: Rastreamento de `_layer1MaterialDocumentPath` e escrita atômica via `PersistLayer1Tuning(...)` integrada a `MarkDirtyLocked()`.
- **Causa raiz B**: `EditorEngineController.OpenMaterialValidationScene()` e `BenchmarkRunner` verificavam apenas `Directory.Exists(.../Textures)` ou nomes fixos `NormalDX.png`; quando `Textures/Derived/` existia sem `BaseColor.png` ou quando o mapa se chamava `Normal.png` (caso do `Ground079S`), a cena/benchmark podia rodar sem texturas `4K` reais (`materialResolution: 0x0`, VRAM `226 MB` em vez de `589 MB`).
- **Correção B**: Verificação explícita da existência de `BaseColor.png`/`.jpg`, resolução dinâmica via `doc.Textures`, validação obrigatória de `GetTerrainMaterialDiagnostics()` (`AlbedoWidth > 0 && NormalWidth > 0`) e acionamento automático de `PbrMaterialProcessing.EnsureInstalledMaterialProcessed(...)`.

## 3. Regra `.gitignore` Ocultando `src/EditorFrontend/`
- **Causa raiz**: A linha `EditorFrontend/` sem barra inicial em `.gitignore` ignorava não apenas a pasta de saída publicada na raiz (`/EditorFrontend/`), mas também o código-fonte em `src/EditorFrontend/`.
- **Correção**: Alteração para `/EditorFrontend/` e exclusão explícita de `Backups/` para manter todo o código-fonte TypeScript/TSX versionado sem incluir artefatos compilados.

## 4. Síntese Puramente Tonal vs. Estruturas Multicamada
- **Causa raiz**: Na V3.1, `MesoModulation` / `RegionalModulation` / `MacroModulation` aplicavam apenas variações tonais suaves em torno de `0.5` sem camadas físicas diferenciadas para cascalho, sedimentos e rocha exposta em encostas, e o preset padrão `"GTX 1650 Otimizado"` zerava `DetailNormalStrength` e reduzia `MediumDetailStrength` para `0.22`.
- **Correção**: Síntese `ProcessingVersion = 2` correlacionada + composição multi-camada com `HeightBlendWeight` no shader + calibração equilibrada dos presets.

## 5. Mensagens Pré-existentes de `ID3D12InfoQueue` (`ENGINE_DX12_DEBUG=1`)
- **Diagnóstico real observado em `Logs/engine_20261211_120830.log`**:
  - Com a anexação explícita de `ID3D12InfoQueue` em `D3D12DeviceContext`, não houve **nenhum** erro nos recursos PBR `t10..t20` do sistema de materiais;
  - Foram detectados erros pré-existentes de execução no pipeline legado de atmosfera e render targets (`DataStaticWhileSetAtExecuteDescriptorInvalidDataChange` em `TransmittanceLUT`/`MultiScatterLUT`/`SkyViewLUT` durante `Dispatch` e `InvalidSubresourceState` em descriptor tables sem `DescriptorsVolatile | DataVolatile`), além de `4` avisos `CreateResourceStateIgnored`. Esses pontos foram preservados sem reescrever o sistema atmosférico fora do escopo V3.2 e documentados em `PBR_V3_2_REMAINING_LIMITATIONS.md`.
