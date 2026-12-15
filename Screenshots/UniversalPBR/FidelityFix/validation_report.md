# Relatório de validação — Universal PBR Fidelity Fix

Data: 2026-12-14
GPU: NVIDIA GeForce GTX 1650

## Alterações verificadas

- Corrigido o pareamento dos canais do weight map com os slots de materiais secundários: G material primário, B/A/R secundários 1/2/3.
- Removido o limite implícito que mantinha peso do material primário durante a pintura manual; intensidades continuam reservadas à distribuição automática.
- A resolução de GPU dos materiais secundários agora respeita a resolução registrada no documento do material (1K/2K/4K), com fallback de 2K para documentos sem resolução explícita.
- Asset Store seleciona a resolução nativa declarada pelo asset.
- Incluído um modo temporário `Material Original` no painel para desligar sínteses procedurais durante a inspeção sem gravar alterações no asset.
- O runner de validação deixou de escrever peso simultâneo nos canais G e A para a captura de uma única camada.

## Verificações

- Release x64: `dotnet build Engine.sln -c Release -p:Platform=x64 --no-restore` — sucesso, avisos preexistentes de WindowsBase e nullable.
- Testes: `dotnet test Tests/Engine.Tests/Engine.Tests.csproj -c Release --no-restore` — 114 aprovados.
- Shader: compilado com DXC SM 6.0 — sucesso. A engine também executou o renderer D3D12 na captura.
- TypeScript: `npx tsc -b --pretty false` — sucesso.
- Vite: `npm run build` falha ao interpretar `index.html` (o erro reporta código C# em linhas inexistentes no arquivo de 391 bytes; caminho do projeto contém `#`). O bundle web não foi produzido nesta tentativa.
- Capturas: 23 pares e 22 imagens de debug, todas PNGs nativas 1920×1080, em `Screenshots/UniversalPBR/FidelityFix/`.

## Benchmark do renderer

Medições curtas: 120 quadros, uma repetição, sem VSync salvo o cenário nomeado. Não equivalem a benchmark final de várias repetições.

| Resolução | Terreno/cenário | FPS médio | 1% low | Frame ms | CPU ms | GPU ms |
|---|---|---:|---:|---:|---:|---:|
| 1280×720 | 2×2 km, multilayer | 93.37 | 53.27 | 10.710 | 10.682 | 10.572 |
| 1280×720 | 4×4 km, multilayer | 46.56 | 38.30 | 21.476 | 21.446 | 21.365 |
| 1920×1080 | 2×2 km, multilayer | 46.19 | 39.65 | 21.650 | 21.650 | 21.040 |
| 1920×1080 | 4×4 km, multilayer | 21.87 | 20.32 | 45.730 | 45.660 | 44.900 |
| 1920×1080 | 4×4 km, multilayer + iluminação completa | 15.97 | 15.10 | 62.620 | 62.580 | 61.730 |

VRAM do runner: base 386,924,560 bytes; materiais secundários 201,588,832 bytes; orçamento reportado 2,888,302,592 bytes.

## Limitações visuais observadas

A captura próxima ainda apresenta estiramento/desfoque na encosta e uma crista geométrica evidente no terreno sintético de validação. Em média distância a textura preserva mais detalhe, mas a diferença Before/After do runner atual não isola uma comparação binária da correção do shader: ele alterna multilayer desligado/ligado. Portanto, estas imagens são capturas reais do renderer, mas não comprovam a aprovação visual da fidelidade original.

A meta de 30 FPS em Full HD não foi atingida no cenário 4×4 km (21.87 FPS sem iluminação completa; 15.97 FPS com iluminação completa). O benchmark final de múltiplas repetições e a comparação visual isolada continuam pendentes.

## Arquivos de captura

- Near: `After/01_Dist_0.25m_1920x1080.png`
- Medium: `After/07_Dist_25m_1920x1080.png`
- Far: `After/11_Dist_500m_1920x1080.png`
- Galeria: `Comparisons/index.html`
- Benchmarks: `../V3_4/Benchmarks/pbr_v34_benchmark_1280x720.json` e `pbr_v34_benchmark_1920x1080.json`
