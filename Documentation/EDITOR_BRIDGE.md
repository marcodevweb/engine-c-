# Editor Bridge (React ↔ C#)

## Protocolo JSON Bidirecional

A comunicação ocorre via `window.chrome.webview.postMessage` (React → C#) e `CoreWebView2.PostWebMessageAsJson` (C# → React).

### Requisição (React → C#)

```json
{
  "id": "uuid",
  "type": "terrain.create",
  "payload": {
    "name": "Terrain",
    "widthMeters": 2000,
    "lengthMeters": 2000,
    "resolution": 129,
    "maxHeightMeters": 120,
    "materialName": "Checkerboard Procedural",
    "tileSizeMeters": 8
  }
}
```

### Resposta (C# → React)

```json
{
  "id": "uuid",
  "type": "terrain.create",
  "ok": true,
  "data": { ... },
  "error": null
}
```

### Eventos Assíncronos (C# → React)

- `engine.telemetry` (~8 Hz): FPS, frameTimeMs, resolução da viewport, GPU, VRAM, RAM do processo, draw calls, triângulos, posição/velocidade da câmera e estado de salvamento.
- `project.saveStatus`: atualizações imediatas de estado (`dirty`, `saving`, `saved`, `error`).
- `assets.changed`: emitido pelo `FileSystemWatcher` quando há alterações na pasta `Assets/`.
- `project.thumbnailUpdated`: emitido após captura assíncrona da miniatura na GPU.

## Bloqueio Seguro de Input

- `viewport.setRect`: informa a posição e dimensão exata do recorte transparente no React (`ResizeObserver`) para posicionamento do visual DirectComposition e redimensionamento do SwapChain.
- `viewport.setUiBlocking`: suspende interação de câmera na viewport enquanto modais estão abertos.
- `input.setTextActive`: ativado por `focusin`/`focusout` em `input`/`textarea`/`select`, impedindo que digitar mova a câmera com `WASD/QE/F`.
