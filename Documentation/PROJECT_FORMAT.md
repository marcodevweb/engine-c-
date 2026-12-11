# Formato de Projetos e Persistência

## Estrutura de Diretórios de um Projeto

```text
MeuGame/
├── MeuGame.engineproject
├── Assets/
│   ├── Models/
│   ├── Materials/
│   ├── Textures/
│   ├── Audio/
│   └── Shaders/
├── Scenes/
│   └── Main.scene.json
├── Settings/
│   ├── ProjectSettings.json
│   └── EditorSettings.json
├── Cache/
├── Autosaves/
├── Thumbnails/
│   └── ProjectPreview.png
└── Logs/
```

## Metadados `.engineproject`

Armazenado em JSON versionado (`formatVersion: 1`):
- `id`: identificador único (`GUID`).
- `name`: nome do projeto.
- `formatVersion`, `engineVersionCreated`.
- `createdUtc`, `lastModifiedUtc`.
- `mainSceneRelativePath`: `"Scenes/Main.scene.json"`.
- `thumbnailRelativePath`: `"Thumbnails/ProjectPreview.png"`.
- `settings`: configurações de VSync, FPS alvo e cena ativa.

## Escrita Atômica e Recuperação

`AtomicFileWriter.WriteAllTextAtomic` grava primeiro em um arquivo `.tmp` com `FileOptions.WriteThrough` (flush físico em disco) e substitui o alvo via `File.Replace`, mantendo um `.bak` atualizado.

Em `SceneSerializer.LoadSceneWithRecovery`:
1. Tenta desserializar `Scenes/Main.scene.json`.
2. Caso esteja corrompido ou ausente, recupera automaticamente de `Main.scene.json.bak`.
3. Se o `.bak` também falhar, recupera do snapshot mais recente em `Autosaves/*.autosave.json`.

## Política de Autosave

- **Debounce**: 900 ms após qualquer edição na cena, terreno, material, câmera ou layout.
- **Periódico**: a cada 45 segundos se houver alterações pendentes.
- **Manual / Eventos críticos**: `Ctrl + S`, botão Salvar, criação de terreno, retorno ao Project Browser e fechamento do aplicativo.
