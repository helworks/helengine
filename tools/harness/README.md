# Capacidade e streaming na harness

Execute os exemplos a partir de `helengine/tools/harness` com Python 3.11 ou superior e os repositórios das plataformas ao lado de `helengine`. A preparação sempre grava arquivos novos. O diretório de saída deve existir.

## Cartucho de 2 GiB

```powershell
py -3.11 -B media.py prepare n64 base.z64 grande.z64 --size 2GiB --payload cena.bin
py -3.11 -B media.py inspect grande.z64
py -3.11 -B media.py plan n64 grande.z64 --cart-read 4
```

A saída tem 2.147.483.648 bytes lógicos. Os primeiros 64 MiB ficam reservados para o programa e os dados originais. Sem `--payload-offset`, o empacotador coloca os dados no último endereço par que comporta o arquivo. O relatório JSON fornece o deslocamento, o tamanho e o SHA-256 da região. Para fixar o início do segundo banco, use `--payload-offset 0x04000000`.

O jogo acessa os dados por `Nintendo64ExperimentalCartridge`, com leituras por endereço, banco ou região. O núcleo Linux modificado usa a metade superior dos endereços do barramento PI para DMA estendido. Isso exige o host e o núcleo atualizados. Para montar mais de uma região, veja `helengine-n64/docs/ExperimentalCartridge.md`. A integração fica em `helengine-n64/tools/harness/emulator/README.md`.

## ISO e arquivos de instalação

```powershell
py -3.11 -B media.py prepare xbox game.iso teste.iso --iso-size 8GiB --payload cena.bin
py -3.11 -B media.py stream cena.bin stream.dat --size 5GiB --payload-offset 4GiB
py -3.11 -B media.py inspect teste.iso
```

O primeiro comando expande ISO9660 ou XISO com setores de 2.048 bytes. A extensão precisa caber no formato da imagem. A ferramenta atualiza os descritores de volume ISO9660 quando presentes e preserva o diretório XDVDFS. A região acrescentada tem acesso bruto por `payload_lba` e `payload_bytes`. Ela não cria um arquivo no diretório do disco. Imagens UDF, particionadas e trilhas BIN/CUE não aceitam esse procedimento.

O segundo comando cria um arquivo esparso para leitura normal pelo sistema de arquivos. Coloque-o na árvore de instalação ou no volume de teste e leia a partir de `payload_offset`. Essa opção atende jogos executados por XEX ou SELF e permite testar offsets acima de 4 GiB se o sistema de arquivos e a API convidada suportarem esse intervalo.

`inspect` aceita arquivos de todas as plataformas, um diretório de instalação ou um CUE de faixa única. Informa `artifact_bytes` e `allocated_bytes` no host, e separa o tamanho da ISO da contagem de bytes declarada no volume ISO9660. Em árvores, os valores são somas por entrada. Os números não representam espaço livre ou capacidade do HDD emulado. Copiar arquivos esparsos com uma ferramenta que materializa os intervalos vazios pode consumir todo o tamanho lógico.

## Controles de I/O

```powershell
py -3.11 -B media.py plan xbox teste.iso --dvd-read 4 --dvd-seek 2 --hdd-read 2 --hdd-write 3
py -3.11 -B media.py plan x360 helengine.xex --hdd-read 8
py -3.11 -B media.py plan ps3 helengine_ps3.self --bd-read 4 --bd-seek 2 --hdd-write 2
py -3.11 -B media.py plan ps1 helengine_ps1.cue --cd-read 4 --card-read 2
```

Cada multiplicador aceita inteiros de 1 a 16. Os valores omitidos ficam em 1×. Compare cada ensaio com a mesma imagem, build e configuração de CPU e RAM. O comando `plan` só calcula o perfil.

| Alvo | Dispositivos | Guia no repositório da plataforma |
| --- | --- | --- |
| N64 | Leitura PI de cartucho | `tools/harness/emulator/README.md` |
| Xbox | DVD, busca, leitura e escrita do HDD | `tools/harness/XEMU_IO.md` |
| Xbox 360 | DVD, busca, leitura e escrita do HDD | `tools/harness/README.md` |
| PS3 | Blu-ray, busca, leitura e escrita do HDD | `tools/harness/README.md` |
| PS1 | CD, busca, leitura e escrita do cartão | `tools/harness/hardware-profiles/ps1/README.md` |

No Xbox, Xbox 360 e PS3, 1× aplica um limite experimental definido no adaptador. Os multiplicadores diminuem a espera no host. Use `--bypass` sozinho para medir a execução sem essa espera. Conteúdo já carregado em RAM não produz tráfego de armazenamento. Xenia classifica um XEX instalado como HDD. Os perfis de N64 e PS1 alteram temporizadores do console emulado.

## Execução e evidência

Para N64, Xbox, Xbox 360 e PS3, compile primeiro os adaptadores conforme o guia de cada plataforma. Em seguida, use um produtor que inicie uma única geração, herde o ambiente e encerre ao final do ensaio. O exemplo abaixo usa variáveis PowerShell com os caminhos do produtor e da mídia.

```powershell
py -3.11 -B media.py run n64 $rom --cart-read 4 -- $produtor '{media}'
py -3.11 -B media.py run xbox $iso --dvd-read 4 --io-log $novoLog -- $produtor '{media}'
```

Os argumentos depois de `--` são passados diretamente ao processo. O marcador literal `{media}` é substituído pelo caminho absoluto. O comando exige um único registro `HELWORKS_IO` no stderr ou em um novo arquivo de log por geração. O processo precisa enviar o identificador aleatório recebido em `HELWORKS_IO_RUN_ID` junto com plataforma, modo, fatores e tamanho mapeado do cartucho. O controlador confere o SHA-256 do arquivo de entrada antes e depois da execução. Para XEX e SELF esse hash cobre somente o executável. O registro confirma a ativação, sem atestar o desempenho. Use o produtor de benchmarks para medir o tráfego. Os perfis experimentais ficam fora do ranking.

O PS1 usa a confirmação de geração do MCP no próprio `experiment.py` de `helengine-ps1/tools/harness/hardware-profiles`. Use as mesmas opções de velocidade nesse script.

## Testes

Aponte `HELWORKS_SWEET_TEMP`, `TEMP`, `TMP` e `TMPDIR` para a pasta concedida pelo Sweet Storage. Rode `py -3.11 -B -m unittest discover -s .`. O teste de 2 GiB requer o empacotador do repositório irmão `helengine-n64`. Os testes de I/O integrados aos fontes dos emuladores ficam em cada repositório de plataforma.
