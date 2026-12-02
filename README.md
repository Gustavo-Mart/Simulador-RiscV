# Simulador RISC-V (RV32I + POPCNT)

Trabalho final de Organização de Computadores (UniSantos), Grupo 4.

Simulador de um computador com CPU RISC-V de 32 bits (conjunto RV32I), barramento,
memória, vídeo por E/S programada e interrupção. A instrução especial do grupo é o
**POPCNT**, que conta quantos bits valem 1 em um registrador. No RISC-V ela existe na
extensão Zbb com o nome `cpop`.

Além do que o enunciado pede, o projeto tem os cinco itens de pontuação extra:

| Extra | O que foi feito | Como ver |
|---|---|---|
| Memória cache (+2) | cache de 256 linhas entre a CPU e o barramento, com MMU, mapeamento direto, por conjunto ou totalmente associativo, substituição LRU ou FIFO, write-back | `--cache` |
| Interrupção de teclado (+1) | teclado mapeado em memória; a tecla `i` pede interrupção, o tratador em 0x01000 atende e devolve o fluxo | `--teclado` |
| Interatividade (+2) | painel no terminal com passo a passo, pontos de parada, edição de registradores, memória e instruções | `--interativo` |
| Performance (+2) | medição de tempo, comparação de configurações e suporte a programas compilados com `*` e `/` (extensão M) | `--bench`, `--comparar` |
| Pipeline (+3) | processador de 5 estágios com adiantamento, bolha de load-use, descarte em desvio e previsão de desvio | `--pipeline`, `--previsao` |

## Como rodar

Precisa do .NET 10 SDK.

```
dotnet build
dotnet run --project Simulador
```

Sem argumentos o simulador roda o programa de teste escrito em C (pasta `programa-teste`).
A tela final fica assim:

```
+----------------------------------------+  VRAM após 13576 instruções
|TESTE RISC-V  GRUPO 4  POPCNT           |
|1 soma 1..10 = 55                     OK|
|2 vetor ordenado = 43                 OK|
|3 fib(10) = 55                        OK|
|4 popcnt = 56                         OK|
|5 vogais = 12                         OK|
|6 interrupcao = 1                     OK|
|                                        |
|APROVADOS: 6/6                          |
|                                       \|
+----------------------------------------+
```

O caractere no canto de baixo gira a cada interrupção do temporizador.

### Opções

`dotnet run --project Simulador -- --ajuda` mostra todas. As principais:

| Opção | O que faz |
|---|---|
| `arquivo.hex` | carrega um programa (uma palavra hexadecimal por linha) |
| `--demo` | programa de demonstração montado à mão |
| `--teclado` | demonstração da interrupção de teclado (aperte `i`; outras teclas são lidas por polling; `q` sai) |
| `--passo` | mostra cada ciclo executado (no pipeline, o que está em cada estágio) |
| `--video=N` | confere a tela a cada N ciclos (0 desliga) |
| `--irq=N` | o temporizador pede interrupção a cada N instruções (0 desliga) |
| `--limite=N` | para depois de N ciclos |
| `--pipeline` | processador pipeline de 5 estágios |
| `--previsao` | pipeline com previsão de desvio |
| `--cache[=TIPO]` | liga a cache: `direta`, `2vias`, `4vias` (padrão), `8vias` ou `associativa` |
| `--substituicao=P` | `lru` (padrão) ou `fifo` |
| `--bloco=N`, `--linhas=N` | tamanho do bloco (padrão 16 bytes) e número de linhas (padrão 256) |
| `--tecla=C` | tecla que pede interrupção (padrão `i`) |
| `--teclas=C@N,...` | aperta a tecla C quando o programa completar N instruções (para demonstrar sem digitar) |
| `--interativo` | modo interativo |
| `--bench` | mede o tempo de execução |
| `--comparar` | roda o programa em várias configurações e mostra uma tabela |

Exemplos:

```
dotnet run --project Simulador -- --passo
dotnet run --project Simulador -- --irq=0                  (o teste 6 falha: sem interrupção)
dotnet run --project Simulador -- --pipeline --cache --passo
dotnet run --project Simulador -- --teclado
dotnet run --project Simulador -- --interativo --previsao --cache
dotnet run --project Simulador -c Release -- --comparar
dotnet run --project Simulador -- exemplos/demo.hex
```

## Testes

```
dotnet test
```

São 174 testes (xUnit, contando cada caso dos testes com vários dados): memória, ULA, cada família
de instruções, POPCNT, interrupção, teclado, cache, pipeline, modo interativo, leitura de opções
e os programas em C do começo ao fim. Os testes do pipeline comparam 450 programas aleatórios
com a CPU de ciclo único: registradores e memória precisam sair iguais.

## Organização

```
Simulator.core/        o computador
  Memory.cs            memória de 640 KB com o mapa abaixo
  Bus.cs               barramento: endereço, dados, controle, linha IRQ, registrador de causa e dispositivos de E/S
  Teclado.cs           teclado mapeado em memória (extra)
  Alu.cs               ULA, incluindo o POPCNT e a extensão M
  Cpu.cs               CPU de ciclo único
  CpuPipeline.cs       CPU pipeline de 5 estágios (extra)
  Decodificador.cs     decodificação compartilhada e desmontador
  Cache.cs             cache e MMU (extra)
  Video.cs             lê a VRAM e desenha a tela de 10 x 40 caracteres
  Computador.cs        liga as peças, carrega o programa, temporizador
  Depurador.cs         modo interativo (extra)
  MontadorDeTexto.cs   monta uma instrução escrita em Assembly (usado no modo interativo)
  Desempenho.cs        medição e comparação de configurações (extra)
  Opcoes.cs            opções da linha de comando
  ProgramaDemo.cs      programa de demonstração (montado à mão)
  ProgramaTeste.cs     programa de teste em C já compilado (gerado pelo compilar.py)
  ProgramaTeclado.cs   demonstração do teclado já compilada (gerado pelo compilar.py)
Simulador/             aplicativo de console
Simulator.test/        testes e um montador simples usado por eles (Montador.cs)
programa-teste/        teste.c, teclado.c, simulador.h, link.ld, compilar.py e os .hex e .lst gerados
exemplos/              demo.hex
```

## Mapa de memória

| Endereço | Região |
|---|---|
| 0x00000 a 0x7FFFF | RAM (programa, dados e pilha) |
| 0x80000 a 0x8FFFF | VRAM (a tela usa os primeiros 400 bytes, 1 byte por caractere ASCII) |
| 0x90000 a 0x9FBFF | reservado (escrita bloqueada) |
| 0x9FC00 a 0x9FFFF | E/S |

Na área de E/S:

| Endereço | Registrador |
|---|---|
| 0x9FC00 | causa da interrupção: bit 0 = temporizador, bit 1 = teclado. Escrever 1 num bit apaga aquela causa |
| 0x9FC10 | teclado, DADO: código ASCII da última tecla (ler apaga o aviso de tecla nova) |
| 0x9FC14 | teclado, STATUS: 1 = chegou tecla nova |

A memória é little-endian. Acessos de 2 e 4 bytes precisam de endereço alinhado.
O programa começa no endereço 0 e o `sp` começa em 0x7FFF0.

## Instruções implementadas

| Família | Instruções |
|---|---|
| Tipo R | add, sub, sll, slt, sltu, xor, srl, sra, or, and |
| Tipo I | addi, slti, sltiu, xori, ori, andi, slli, srli, srai |
| Memória | lb, lh, lw, lbu, lhu, sb, sh, sw |
| Desvios | beq, bne, blt, bge, bltu, bgeu |
| Tipo U e saltos | lui, auipc, jal, jalr |
| Sistema | ecall e ebreak (encerram o programa), mret (volta da interrupção) |
| Especial do grupo | cpop (POPCNT), codificação `0110000 00010 rs1 001 rd 0010011` |
| Extensão M | mul, mulh, mulhsu, mulhu, div, divu, rem, remu |

A extensão M não é pedida no enunciado. Ela está aqui para o simulador rodar o benchmark do
professor mesmo que ele tenha sido compilado com multiplicação e divisão. Não há instruções
comprimidas (extensão C).

## Interrupção

1. Um dispositivo levanta a linha IRQ do barramento e marca o seu bit no registrador de causa.
   Há dois: o temporizador (a cada N instruções, `--irq=N`) e o teclado (tecla `i`).
2. No fim de cada instrução a CPU confere a linha. Se ela estiver levantada e a CPU
   não estiver tratando outra interrupção, ela guarda o endereço de retorno no `Epc`,
   baixa a linha e desvia para o tratador em **0x01000**.
3. O tratador lê o registrador de causa para saber quem pediu, atende, escreve 1 nos bits
   atendidos e termina com `mret`, que volta para o endereço guardado.
4. Um pedido que chega durante o tratador fica pendente até o `mret`.

Um programa que não tenha código em 0x01000 não deve ser rodado com `--irq`.

## Cache e MMU

A cache fica entre a CPU e o barramento. A MMU recebe cada acesso da CPU, procura o bloco na
cache e, numa falha, escolhe a linha que sai, devolve à memória o que estava alterado e traz o
bloco novo pelo barramento.

- 256 linhas de 16 bytes (os dois valores podem mudar com `--linhas` e `--bloco`).
- Mapeamento: direto (1 via), associativo por conjunto (2, 4 ou 8 vias) ou totalmente associativo.
- Substituição: LRU (sai a linha usada há mais tempo) ou FIFO (sai a que chegou primeiro).
- Escrita: write-back com write-allocate. No fim do programa as linhas alteradas voltam para a memória.
- VRAM e E/S não passam pela cache, para a tela e os dispositivos verem cada escrita na hora.

## Pipeline

Cinco estágios: IF (busca), ID (decodificação e leitura dos registradores), EX (ULA e desvios),
MEM (loads e stores) e WB (escrita no registrador).

- **Adiantamento**: um resultado que ainda está em MEM ou WB vai direto para o EX.
- **Load-use**: se a instrução precisa do valor de um load que acabou de passar, o ID espera um ciclo (uma bolha).
- **Desvios**: resolvidos no EX. Sem previsão, todo desvio tomado descarta as 2 instruções buscadas atrás dele.
  Com `--previsao`, uma tabela de 64 destinos com contador de 2 bits faz o IF já buscar no destino previsto.
- **Interrupção precisa**: as instruções em IF e ID são descartadas, as de EX, MEM e WB terminam, e o
  `Epc` aponta para a primeira descartada.

Resultado no programa de teste (números da opção `--comparar`):

| Configuração | Ciclos | Instruções | CPI | Tempo do hardware |
|---|---|---|---|---|
| ciclo único | 13576 | 13576 | 1,00 | 10,9 µs |
| pipeline | 19870 | 13576 | 1,46 | 4,0 µs (2,7 vezes mais rápido) |
| pipeline com previsão | 15583 | 13576 | 1,15 | 3,1 µs (3,5 vezes mais rápido) |

O tempo do hardware é ciclos x duração do ciclo. A duração usa os tempos por etapa do exemplo
didático do livro de Patterson e Hennessy (busca 200 ps, leitura de registradores 100 ps,
ULA 200 ps, memória 200 ps, escrita 100 ps): 800 ps no ciclo único e 200 ps no pipeline.
São valores de exemplo, não medidos, e o modelo não conta o atraso das falhas de cache.
No tempo real do PC, o simulador do pipeline é mais lento, porque faz mais trabalho por ciclo.

## Performance e o benchmark do professor

Quando o professor disponibilizar o benchmark:

1. Se vier em C, compilar com `python programa-teste/compilar.py bench.c` (ou `--m` para liberar
   multiplicação e divisão). Se vier como .hex, usar direto.
2. Rodar em modo Release: `dotnet run --project Simulador -c Release -- bench.hex --bench --cache`.
3. `--comparar` mostra ciclos, acertos de cache e tempo de cada configuração.

O programa precisa começar no endereço 0 e terminar com `ebreak` (o `_start` do `teste.c` mostra como).

## Programas em C

`programa-teste/teste.c` roda seis testes: laço e soma, ordenação de vetor na memória,
recursão (fib), POPCNT comparado com a contagem em software, cópia de bytes e
interrupção. Cada um escreve uma linha na tela com OK ou FALHOU. A tela é montada numa
cópia na RAM e copiada para a VRAM com `sw`, uma palavra de 4 caracteres por vez.

`programa-teste/teclado.c` é a demonstração do teclado: um laço que conta, com a tecla `i`
atendida por interrupção e as outras lidas por polling.

Para recompilar depois de mudar um deles:

```
pip install ziglang
cd programa-teste
python compilar.py
```

O `compilar.py` usa o clang que vem com o zig para gerar RV32I, converte o binário em
`.hex` e reescreve `Simulator.core/ProgramaTeste.cs` e `ProgramaTeclado.cs`. Se o `llvm-objdump`
estiver instalado ele também gera as listagens `.lst`. O `link.ld` coloca o código no
endereço 0 e o tratador de interrupção em 0x01000.

## Formato do .hex

Uma palavra de 32 bits em hexadecimal por linha (`00500293` ou `0x00500293`).
Comentários começam com `#` ou `//`. Uma linha `@01000` pula para esse endereço e
preenche o espaço no meio com zeros.
