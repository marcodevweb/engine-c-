# Universal PBR V3.2 — Limitações Remanescentes e Pendências Conhecidas

1. **Dependência de um único pacote físico fonte (`Ground079S`)**:
   - Embora o sistema multi-camada V3.2 gere camadas fisicamente diferenciadas (cascalho, sedimentos e afloramento rochoso triplanar com rugosidade, altura e relevo próprio), todas derivam ainda dos mapas residentes do slot `Layer1` + mapas sintetizados `Derived/` (`512²`), sem um segundo conjunto independente de texturas `4K` de rocha autoral carregado em paralelo (`Texture2DArray` multi-slot). Isso limita o contraste geomorfológico em áreas totalmente planas de `25–100 m`.
2. **Integração em Objetos 3D (Meshes/Submeshes)**:
   - O caminho compartilhado `SamplePbrSurfaceStandard` em `Shaders/PbrMaterialSampling.hlsli` e `LitObjectCB.gUseSharedPbrMaterial` já está ativo no shader e no `LitObjectCbData`, mas atualmente os primitivos padrões criados no editor usam materiais escalares (`UseSharedPbrMaterial = false`) até que materiais individuais da Asset Store sejam atribuídos por entidade/submesh no Scene Inspector.
3. **Mensagens Pré-existentes na `ID3D12InfoQueue` (`ENGINE_DX12_DEBUG=1`)**:
   - Os passes legados de LUT atmosférica (`TransmittanceLUT`, `MultiScatterLUT`, `SkyViewLUT`) e descriptor tables compartilhadas do renderer ainda registram avisos `CreateResourceStateIgnored` e erros `DataStaticWhileSetAtExecuteDescriptorInvalidDataChange` / `InvalidSubresourceState` por usarem Root Signatures sem `DescriptorsVolatile | DataVolatile` explícitos e estados iniciais de buffer fora de `COMMON`. Nenhuma violação veio das texturas PBR `t10..t20`.
4. **Streaming Dinâmico de Múltiplos Materiais Simultâneos**:
   - `D3D12TerrainMaterialResources` substitui atomicamente os recursos do slot ativo ao trocar o material, mantendo a VRAM baixa (~`369 MB` para o `Terra 4K`), mas ainda não implementa streaming LRU com múltiplos pacotes `4K` simultâneos na GPU para múltiplas camadas pintadas de materiais totalmente distintos.
5. **Reprodução dos Testes e Benchmarks**:
   - Testes unitários: `dotnet test "Engine.sln" -c Release -m:1 --no-restore` (`87` testes).
   - Benchmark PBR real: `Engine.exe --benchmark-pbr --resolution 1920x1080`.
   - Capturas visuais 1080p: `Engine.exe --capture-material-distance-series Screenshots\UniversalPBR\V3_2\After --resolution 1920x1080`.
