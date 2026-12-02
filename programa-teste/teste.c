/*
 * Programa de teste do simulador RISC-V (Grupo 4, instrução especial POPCNT).
 *
 * Compilado para RV32I puro; a extensão Zbb só é liberada para o cpop. Cada teste
 * escreve uma linha na tela (10 linhas x 40 colunas) terminando em OK ou FALHOU.
 * A tela é montada na RAM e copiada para a VRAM com sw (ver simulador.h).
 * O temporizador do simulador gera interrupções; o tratador fica em 0x01000.
 *
 * Não há extensão M (multiplicação e divisão), então o código evita * e / com
 * valores variáveis. Para recompilar: python compilar.py
 */

#include <stdint.h>
#include "simulador.h"

/*
 * noinline e as entradas em variáveis volatile impedem o compilador de
 * calcular os testes durante a compilação: assim o simulador executa tudo.
 */
#define TESTE __attribute__((noinline))
static volatile int dez = 10;

/* Ponto de entrada: o simulador começa no endereço 0. O sp já vem no topo da RAM. */
__asm__(
    ".section .text.inicio, \"ax\"\n"
    ".globl _start\n"
    "_start:\n"
    "    call main\n"
    "    ebreak\n");

/* ---------------- interrupção ---------------- */

static volatile int interrupcoes = 0;  /* do temporizador */
static volatile int teclas = 0;        /* do teclado (se alguém apertar a tecla) */

/*
 * Rotina de tratamento. Lê no registrador de causa quem pediu, atende e
 * apaga a causa (escrevendo 1 nos bits atendidos).
 */
TRATADOR void tratador(void)
{
    static const char giro[4] = { '|', '/', '-', '\\' };
    uint32_t causa = CAUSA;
    if (causa & CAUSA_TEMPORIZADOR) {
        interrupcoes++;
        tela.c[LINHAS * COLUNAS - 1] = giro[interrupcoes & 3]; /* canto da tela */
        VRAM[LINHAS * COLUNAS / 4 - 1] = tela.p[LINHAS * COLUNAS / 4 - 1];
    }
    if (causa & CAUSA_TECLADO) {
        teclas++;
        (void)TECLADO_DADO; /* ler a tecla apaga o aviso do teclado */
    }
    CAUSA = causa;
}

/* ---------------- placar ---------------- */

static int aprovados = 0;
static int total = 0;
static int linha_atual = 1;

/* Mostra "N nome = valor" e OK/FALHOU no fim da linha. */
static void resultado(const char *nome, int valor, int esperado)
{
    total++;
    char *p = posicao(linha_atual, 0);
    p = escrever_numero(p, total);
    *p++ = ' ';
    p = escrever(p, nome);
    p = escrever(p, " = ");
    escrever_numero(p, valor);

    int ok = (valor == esperado);
    if (ok) aprovados++;
    escrever(posicao(linha_atual, COLUNAS - 7), ok ? "     OK" : " FALHOU");
    linha_atual++;
    mostrar();
}

/* ---------------- testes ---------------- */

/* 1. Laço e soma */
TESTE static int soma_ate(int n)
{
    /* volatile: sem isso o compilador troca o laço pela fórmula n(n+1)/2,
       que precisa de multiplicação (não temos a extensão M) */
    volatile int s = 0;
    for (int i = 1; i <= n; i++) s += i;
    return s;
}

/* 2. Vetor na memória (lw/sw): ordena com bubble sort */
int vetor[8] = { 42, 7, 19, 3, 25, 11, 30, 1 };

TESTE static int ordenar_e_conferir(void)
{
    for (int i = 0; i < 8; i++)
        for (int j = 0; j < 7 - i; j++)
            if (vetor[j] > vetor[j + 1]) {
                int t = vetor[j];
                vetor[j] = vetor[j + 1];
                vetor[j + 1] = t;
            }
    for (int i = 0; i < 7; i++)
        if (vetor[i] > vetor[i + 1]) return 0;
    return vetor[0] + vetor[7];           /* menor + maior = 1 + 42 */
}

/* 3. Chamada recursiva (jal/jalr e pilha) */
TESTE static int fib(int n)
{
    return n < 2 ? n : fib(n - 1) + fib(n - 2);
}

/* 4. POPCNT: a instrução especial do grupo (cpop da extensão Zbb) */
TESTE static int popcnt(uint32_t x)
{
    /* O resto do programa é RV32I puro. Só aqui o montador libera a extensão Zbb
       para aceitar o cpop (codificação 0110000 00010 rs1 001 rd 0010011). */
    int n;
    __asm__(".option push\n"
            ".option arch, +zbb\n"
            "cpop %0, %1\n"
            ".option pop"
            : "=r"(n) : "r"(x));
    return n;
}

uint32_t valores[6] = { 0x0, 0x1, 0xF0F0, 0xFFFFFFFF, 0x80000001, 0x12345678 };

/* Contagem feita em software, para comparar com o cpop */
TESTE static int popcnt_software(uint32_t x)
{
    int n = 0;
    while (x) { n += x & 1; x >>= 1; }
    return n;
}

TESTE static int testar_popcnt(void)
{
    int soma = 0;
    for (int k = 0; k < 6; k++) {
        if (popcnt(valores[k]) != popcnt_software(valores[k])) return -1;
        soma += popcnt(valores[k]);
    }
    return soma;                          /* 0 + 1 + 8 + 32 + 2 + 13 = 56 */
}

/* 5. Bytes (lb/sb): copia uma frase e conta as vogais */
char frase[] = "organizacao de computadores";
static char copia[32];

TESTE static int contar_vogais(void)
{
    int i = 0;
    while (frase[i]) { copia[i] = frase[i]; i++; }
    copia[i] = 0;

    int vogais = 0;
    for (i = 0; copia[i]; i++) {
        char c = copia[i];
        if (c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u') vogais++;
    }
    return vogais;                        /* o,a,i,a,a,o,e,o,u,a,o,e = 12 */
}

/* 6. Interrupção: espera o tratador rodar pelo menos mais uma vez */
TESTE static int esperar_interrupcao(void)
{
    int antes = interrupcoes;
    for (int espera = 0; espera < 100000; espera++)
        if (interrupcoes != antes) return 1;
    return 0;
}

int main(void)
{
    for (int l = 0; l < LINHAS; l++) limpar_linha(l);
    escrever(posicao(0, 0), "TESTE RISC-V  GRUPO 4  POPCNT");
    mostrar();

    resultado("soma 1..10", soma_ate(dez), 55);
    resultado("vetor ordenado", ordenar_e_conferir(), 43);
    resultado("fib(10)", fib(dez), 55);
    resultado("popcnt", testar_popcnt(), 56);
    resultado("vogais", contar_vogais(), 12);
    resultado("interrupcao", esperar_interrupcao(), 1);

    char *p = escrever(posicao(linha_atual + 1, 0), "APROVADOS: ");
    p = escrever_numero(p, aprovados);
    *p++ = '/';
    escrever_numero(p, total);
    mostrar();

    return aprovados == total ? 0 : 1;   /* o valor fica em a0 */
}
