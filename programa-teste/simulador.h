/*
 * Endereços do simulador e funções de tela usadas pelos programas em C.
 *
 * A tela é escrita primeiro numa cópia na RAM (tela.c) e depois copiada para a
 * VRAM por mostrar(), uma palavra de 4 caracteres por vez. Assim toda escrita
 * na VRAM é feita com sw (store word), como o enunciado pede.
 */
#ifndef SIMULADOR_H
#define SIMULADOR_H

#include <stdint.h>

#define COLUNAS 40
#define LINHAS  10

/* VRAM: 1 byte por caractere, lida pelo simulador a cada N ciclos */
#define VRAM ((volatile uint32_t *)0x80000)

/* Área de E/S (0x9FC00 a 0x9FFFF) */
#define CAUSA          (*(volatile uint32_t *)0x9FC00) /* quem pediu interrupção; escrever 1 apaga */
#define TECLADO_DADO   (*(volatile uint32_t *)0x9FC10) /* última tecla (ler apaga o aviso) */
#define TECLADO_STATUS (*(volatile uint32_t *)0x9FC14) /* 1 = tecla nova */

#define CAUSA_TEMPORIZADOR 1
#define CAUSA_TECLADO      2

/* Rotina de tratamento: o compilador salva os registradores e termina com mret;
   o link.ld coloca a seção .tratador no endereço 0x01000. */
#define TRATADOR __attribute__((interrupt("machine"), section(".tratador")))

/* Cópia da tela na RAM. A union garante o alinhamento de 4 bytes para copiar com sw. */
static union {
    char c[LINHAS * COLUNAS];
    uint32_t p[LINHAS * COLUNAS / 4];
} tela;

/* Copia a tela inteira para a VRAM: 100 sw. */
static void mostrar(void)
{
    for (int k = 0; k < LINHAS * COLUNAS / 4; k++)
        VRAM[k] = tela.p[k];
}

/* Endereço do caractere na linha e coluna (40 = 32 + 8: sem multiplicação). */
static char *posicao(int linha, int coluna)
{
    return &tela.c[(linha << 5) + (linha << 3) + coluna];
}

/* Escreve o texto e devolve onde ele terminou. */
static char *escrever(char *p, const char *s)
{
    while (*s) *p++ = *s++;
    return p;
}

/* Escreve o número em decimal. Sem divisão: subtrai potências de 10. */
static char *escrever_numero(char *p, int n)
{
    static const int potencias[] = { 1000000000, 100000000, 10000000, 1000000,
                                     100000, 10000, 1000, 100, 10, 1 };
    if (n < 0) { *p++ = '-'; n = -n; }
    int comecou = 0;
    for (int k = 0; k < 10; k++) {
        char digito = '0';
        while (n >= potencias[k]) { n -= potencias[k]; digito++; }
        if (digito != '0' || comecou || k == 9) { *p++ = digito; comecou = 1; }
    }
    return p;
}

/* Apaga uma linha da cópia da tela. */
static void limpar_linha(int linha)
{
    char *p = posicao(linha, 0);
    for (int k = 0; k < COLUNAS; k++) p[k] = ' ';
}

#endif
