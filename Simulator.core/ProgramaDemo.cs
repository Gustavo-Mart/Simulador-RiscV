namespace Simulador.Core;

/// <summary>
/// Programa de demonstração, usado quando o simulador roda sem arquivo .hex.
/// Escreve textos na VRAM, soma de 1 a 10 com um laço, usa o POPCNT (instrução do grupo 4),
/// desenha uma barra de progresso e mostra os resultados em decimal na tela.
/// Cada linha: código da instrução em hexadecimal, endereço e o Assembly correspondente.
/// </summary>
public static class ProgramaDemo
{
    public const string Hex = """
        # Prepara: s1 aponta para o início da VRAM
        00100493  # 000          addi s1, zero, 1
        01349493  # 004          slli s1, s1, 19      # s1 = 0x80000

        # Linhas 0 e 1: títulos (cada palavra = 4 caracteres, montada com addi/slli/ori)
        05500293  # 008          addi t0, zero, 0x55   # 'U'
        00829293  # 00C          slli t0, t0, 8
        04D2E293  # 010          ori  t0, t0, 0x4D   # 'M'
        00829293  # 014          slli t0, t0, 8
        0492E293  # 018          ori  t0, t0, 0x49   # 'I'
        00829293  # 01C          slli t0, t0, 8
        0532E293  # 020          ori  t0, t0, 0x53   # 'S'
        0054A023  # 024          sw   t0, 0(s1)     # escreve "SIMU"
        04F00293  # 028          addi t0, zero, 0x4F   # 'O'
        00829293  # 02C          slli t0, t0, 8
        0442E293  # 030          ori  t0, t0, 0x44   # 'D'
        00829293  # 034          slli t0, t0, 8
        0412E293  # 038          ori  t0, t0, 0x41   # 'A'
        00829293  # 03C          slli t0, t0, 8
        04C2E293  # 040          ori  t0, t0, 0x4C   # 'L'
        0054A223  # 044          sw   t0, 4(s1)     # escreve "LADO"
        04900293  # 048          addi t0, zero, 0x49   # 'I'
        00829293  # 04C          slli t0, t0, 8
        0522E293  # 050          ori  t0, t0, 0x52   # 'R'
        00829293  # 054          slli t0, t0, 8
        0202E293  # 058          ori  t0, t0, 0x20   # ' '
        00829293  # 05C          slli t0, t0, 8
        0522E293  # 060          ori  t0, t0, 0x52   # 'R'
        0054A423  # 064          sw   t0, 8(s1)     # escreve "R RI"
        05600293  # 068          addi t0, zero, 0x56   # 'V'
        00829293  # 06C          slli t0, t0, 8
        02D2E293  # 070          ori  t0, t0, 0x2D   # '-'
        00829293  # 074          slli t0, t0, 8
        0432E293  # 078          ori  t0, t0, 0x43   # 'C'
        00829293  # 07C          slli t0, t0, 8
        0532E293  # 080          ori  t0, t0, 0x53   # 'S'
        0054A623  # 084          sw   t0, 12(s1)     # escreve "SC-V"
        05000293  # 088          addi t0, zero, 0x50   # 'P'
        00829293  # 08C          slli t0, t0, 8
        0552E293  # 090          ori  t0, t0, 0x55   # 'U'
        00829293  # 094          slli t0, t0, 8
        0522E293  # 098          ori  t0, t0, 0x52   # 'R'
        00829293  # 09C          slli t0, t0, 8
        0472E293  # 0A0          ori  t0, t0, 0x47   # 'G'
        0254A423  # 0A4          sw   t0, 40(s1)     # escreve "GRUP"
        02000293  # 0A8          addi t0, zero, 0x20   # ' '
        00829293  # 0AC          slli t0, t0, 8
        0342E293  # 0B0          ori  t0, t0, 0x34   # '4'
        00829293  # 0B4          slli t0, t0, 8
        0202E293  # 0B8          ori  t0, t0, 0x20   # ' '
        00829293  # 0BC          slli t0, t0, 8
        04F2E293  # 0C0          ori  t0, t0, 0x4F   # 'O'
        0254A623  # 0C4          sw   t0, 44(s1)     # escreve "O 4 "
        04F00293  # 0C8          addi t0, zero, 0x4F   # 'O'
        00829293  # 0CC          slli t0, t0, 8
        0502E293  # 0D0          ori  t0, t0, 0x50   # 'P'
        00829293  # 0D4          slli t0, t0, 8
        0202E293  # 0D8          ori  t0, t0, 0x20   # ' '
        00829293  # 0DC          slli t0, t0, 8
        02D2E293  # 0E0          ori  t0, t0, 0x2D   # '-'
        0254A823  # 0E4          sw   t0, 48(s1)     # escreve "- PO"
        05400293  # 0E8          addi t0, zero, 0x54   # 'T'
        00829293  # 0EC          slli t0, t0, 8
        04E2E293  # 0F0          ori  t0, t0, 0x4E   # 'N'
        00829293  # 0F4          slli t0, t0, 8
        0432E293  # 0F8          ori  t0, t0, 0x43   # 'C'
        00829293  # 0FC          slli t0, t0, 8
        0502E293  # 100          ori  t0, t0, 0x50   # 'P'
        0254AA23  # 104          sw   t0, 52(s1)     # escreve "PCNT"

        # Soma de 1 a 10 em a0, com laço e desvio para trás
        00000513  # 108          addi a0, zero, 0     # soma = 0
        00100313  # 10C          addi t1, zero, 1     # i = 1
        00B00393  # 110          addi t2, zero, 11    # limite
        00650533  # 114  soma:   add  a0, a0, t1      # soma += i
        00130313  # 118          addi t1, t1, 1       # i++
        FE734CE3  # 11C          blt  t1, t2, soma    # repete enquanto i < 11

        # Instrução especial do grupo 4: a1 = quantidade de bits 1 da soma
        60251593  # 120          cpop a1, a0          # POPCNT(55) = 5

        # Linha 3: barra de progresso, 10 blocos "####" com uma espera entre eles
        02300613  # 124          addi a2, zero, 0x23   # '#'
        00861613  # 128          slli a2, a2, 8
        02366613  # 12C          ori  a2, a2, 0x23   # '#'
        00861613  # 130          slli a2, a2, 8
        02366613  # 134          ori  a2, a2, 0x23   # '#'
        00861613  # 138          slli a2, a2, 8
        02366613  # 13C          ori  a2, a2, 0x23   # '#'
        07848693  # 140          addi a3, s1, 120     # a3 = início da linha 3
        00A00713  # 144          addi a4, zero, 10    # 10 blocos
        00F00813  # 148          addi a6, zero, 15    # tamanho da espera
        00C6A023  # 14C  barra:  sw   a2, 0(a3)       # desenha um bloco
        00468693  # 150          addi a3, a3, 4
        00000793  # 154          addi a5, zero, 0
        00178793  # 158  espera: addi a5, a5, 1
        FF07CEE3  # 15C          blt  a5, a6, espera  # gasta instruções para a tela mostrar a barra crescendo
        FFF70713  # 160          addi a4, a4, -1
        FE0714E3  # 164          bne  a4, zero, barra

        # Linha 5: "SOMA DE 1 A 10: " e o valor da soma em decimal
        04100293  # 168          addi t0, zero, 0x41   # 'A'
        00829293  # 16C          slli t0, t0, 8
        04D2E293  # 170          ori  t0, t0, 0x4D   # 'M'
        00829293  # 174          slli t0, t0, 8
        04F2E293  # 178          ori  t0, t0, 0x4F   # 'O'
        00829293  # 17C          slli t0, t0, 8
        0532E293  # 180          ori  t0, t0, 0x53   # 'S'
        0C54A423  # 184          sw   t0, 200(s1)     # escreve "SOMA"
        02000293  # 188          addi t0, zero, 0x20   # ' '
        00829293  # 18C          slli t0, t0, 8
        0452E293  # 190          ori  t0, t0, 0x45   # 'E'
        00829293  # 194          slli t0, t0, 8
        0442E293  # 198          ori  t0, t0, 0x44   # 'D'
        00829293  # 19C          slli t0, t0, 8
        0202E293  # 1A0          ori  t0, t0, 0x20   # ' '
        0C54A623  # 1A4          sw   t0, 204(s1)     # escreve " DE "
        02000293  # 1A8          addi t0, zero, 0x20   # ' '
        00829293  # 1AC          slli t0, t0, 8
        0412E293  # 1B0          ori  t0, t0, 0x41   # 'A'
        00829293  # 1B4          slli t0, t0, 8
        0202E293  # 1B8          ori  t0, t0, 0x20   # ' '
        00829293  # 1BC          slli t0, t0, 8
        0312E293  # 1C0          ori  t0, t0, 0x31   # '1'
        0C54A823  # 1C4          sw   t0, 208(s1)     # escreve "1 A "
        02000293  # 1C8          addi t0, zero, 0x20   # ' '
        00829293  # 1CC          slli t0, t0, 8
        03A2E293  # 1D0          ori  t0, t0, 0x3A   # ':'
        00829293  # 1D4          slli t0, t0, 8
        0302E293  # 1D8          ori  t0, t0, 0x30   # '0'
        00829293  # 1DC          slli t0, t0, 8
        0312E293  # 1E0          ori  t0, t0, 0x31   # '1'
        0C54AA23  # 1E4          sw   t0, 212(s1)     # escreve "10: "
        00050913  # 1E8          addi s2, a0, 0       # s2 = soma (vai virar as unidades)
        00000993  # 1EC          addi s3, zero, 0     # s3 = dezenas
        00A00893  # 1F0          addi a7, zero, 10
        01194863  # 1F4  dezena: blt  s2, a7, achou   # sem divisão no RV32I: subtrai 10 até sobrar menos de 10
        FF690913  # 1F8          addi s2, s2, -10
        00198993  # 1FC          addi s3, s3, 1
        FE000AE3  # 200          beq  zero, zero, dezena  # desvio sempre tomado (o simulador não tem jal)
        03098993  # 204  achou:  addi s3, s3, 48      # '0' + dezenas
        03090913  # 208          addi s2, s2, 48      # '0' + unidades
        00891913  # 20C          slli s2, s2, 8
        01396933  # 210          or   s2, s2, s3      # os dois dígitos nos bytes de baixo
        02000893  # 214          addi a7, zero, 32
        00889893  # 218          slli a7, a7, 8
        0208E893  # 21C          ori  a7, a7, 32
        01089893  # 220          slli a7, a7, 16      # a7 = 0x20200000 (dois espaços em cima)
        01196933  # 224          or   s2, s2, a7
        0D24AC23  # 228          sw   s2, 216(s1)     # "55  "

        # Linha 6: "POPCNT DA SOMA: " e o resultado do cpop
        04300293  # 22C          addi t0, zero, 0x43   # 'C'
        00829293  # 230          slli t0, t0, 8
        0502E293  # 234          ori  t0, t0, 0x50   # 'P'
        00829293  # 238          slli t0, t0, 8
        04F2E293  # 23C          ori  t0, t0, 0x4F   # 'O'
        00829293  # 240          slli t0, t0, 8
        0502E293  # 244          ori  t0, t0, 0x50   # 'P'
        0E54A823  # 248          sw   t0, 240(s1)     # escreve "POPC"
        04400293  # 24C          addi t0, zero, 0x44   # 'D'
        00829293  # 250          slli t0, t0, 8
        0202E293  # 254          ori  t0, t0, 0x20   # ' '
        00829293  # 258          slli t0, t0, 8
        0542E293  # 25C          ori  t0, t0, 0x54   # 'T'
        00829293  # 260          slli t0, t0, 8
        04E2E293  # 264          ori  t0, t0, 0x4E   # 'N'
        0E54AA23  # 268          sw   t0, 244(s1)     # escreve "NT D"
        04F00293  # 26C          addi t0, zero, 0x4F   # 'O'
        00829293  # 270          slli t0, t0, 8
        0532E293  # 274          ori  t0, t0, 0x53   # 'S'
        00829293  # 278          slli t0, t0, 8
        0202E293  # 27C          ori  t0, t0, 0x20   # ' '
        00829293  # 280          slli t0, t0, 8
        0412E293  # 284          ori  t0, t0, 0x41   # 'A'
        0E54AC23  # 288          sw   t0, 248(s1)     # escreve "A SO"
        02000293  # 28C          addi t0, zero, 0x20   # ' '
        00829293  # 290          slli t0, t0, 8
        03A2E293  # 294          ori  t0, t0, 0x3A   # ':'
        00829293  # 298          slli t0, t0, 8
        0412E293  # 29C          ori  t0, t0, 0x41   # 'A'
        00829293  # 2A0          slli t0, t0, 8
        04D2E293  # 2A4          ori  t0, t0, 0x4D   # 'M'
        0E54AE23  # 2A8          sw   t0, 252(s1)     # escreve "MA: "
        02000893  # 2AC          addi a7, zero, 32
        00889893  # 2B0          slli a7, a7, 8
        0208E893  # 2B4          ori  a7, a7, 32
        00889893  # 2B8          slli a7, a7, 8
        0208E893  # 2BC          ori  a7, a7, 32
        00889893  # 2C0          slli a7, a7, 8       # a7 = 0x20202000 (três espaços em cima)
        03058913  # 2C4          addi s2, a1, 48      # '0' + resultado do POPCNT
        01196933  # 2C8          or   s2, s2, a7
        1124A023  # 2CC          sw   s2, 256(s1)     # "5   "

        # Linha 8: fim
        02E00293  # 2D0          addi t0, zero, 0x2E   # '.'
        00829293  # 2D4          slli t0, t0, 8
        04D2E293  # 2D8          ori  t0, t0, 0x4D   # 'M'
        00829293  # 2DC          slli t0, t0, 8
        0492E293  # 2E0          ori  t0, t0, 0x49   # 'I'
        00829293  # 2E4          slli t0, t0, 8
        0462E293  # 2E8          ori  t0, t0, 0x46   # 'F'
        1454A023  # 2EC          sw   t0, 320(s1)     # escreve "FIM."
        00100073  # 2F0          ebreak
        """;

    /// <summary>Valores esperados no fim: a0 = soma, a1 = POPCNT da soma.</summary>
    public const int SomaEsperada = 55;
    public const int PopcntEsperado = 5;
}
