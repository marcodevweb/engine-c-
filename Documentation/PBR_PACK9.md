# Nove materiais de terreno CC0

Na raiz do checkout execute `python Scripts/restore-pack9.py` uma vez antes de iniciar a loja. As partes contêm os mapas 4K originais selecionados de cada fonte. O script confere o SHA-256. Para gerar as capturas novamente, execute a versão Release do editor com `--pack9` a partir da raiz em uma máquina DX12. Para iniciar na loja use `--asset-store`.

Cada JSON em Metadata/pack9_* identifica a página original e os tamanhos dos arquivos. Licenças [ambientCG](https://docs.ambientcg.com/license/) e [Poly Haven](https://polyhaven.com/license), CC0. O AO de Granite002A foi calculado por inclinações de horizonte a partir do displacement com bordas periódicas. As escalas de Granite002A, Rock064 e Ground094C são estimativas. As demais usam as dimensões das fontes.

O lote preenche uma camada por material. A câmera olha para o centro do terreno com distância nominal de 0,5/5/50/250/1000 m. A miniatura corresponde ao recorte central da vista plana mais próxima. As métricas usam 120 frames da última vista montanhosa por material sem VSync e registram apenas a memória estimada dos recursos de material. Não medem a cena do usuário nem o custo de uma pilha de nove materiais simultâneos.
