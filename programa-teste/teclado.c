/*
 * Demonstração da interrupção externa via teclado (ponto extra).
 *
 * O programa fica num laço contando. Duas formas de receber teclas aparecem juntas:
 *  - a tecla i pede INTERRUPÇÃO: a CPU para o laço, roda o tratador em 0x01000,
 *    que lê a tecla e conta, e volta para o laço exatamente de onde saiu;
 *  - as outras teclas são lidas por POLLING (E/S programada): o laço consulta o
 *    registrador de status do teclado a cada volta. A tecla q encerra.
 *
 * Rodar: Simulador --teclado   (ou --teclado --pipeline, --cache, ...)
 */

#include <stdint.h>
#include "simulador.h"

__asm__(
    ".section .text.inicio, \"ax\"\n"
    ".globl _start\n"
    "_start:\n"
    "    call main\n"
    "    ebreak\n");

static volatile int interrupcoes_teclado = 0;
static volatile char tecla_interrupcao = ' ';
static volatile int interrupcoes_temporizador = 0;

TRATADOR void tratador(void)
{
    uint32_t causa = CAUSA;
    if (causa & CAUSA_TECLADO) {
        tecla_interrupcao = (char)TECLADO_DADO; /* ler a tecla apaga o aviso */
        interrupcoes_teclado++;
        /* Mostra na hora, de dentro do tratador. */
        limpar_linha(6);
        char *p = escrever(posicao(6, 0), ">> INTERRUPCAO de teclado #");
        escrever_numero(p, interrupcoes_teclado);
        mostrar();
    }
    if (causa & CAUSA_TEMPORIZADOR) interrupcoes_temporizador++;
    CAUSA = causa; /* escreve 1 nos bits atendidos para apagar */
}

int main(void)
{
    for (int l = 0; l < LINHAS; l++) limpar_linha(l);
    escrever(posicao(0, 0), "DEMO: INTERRUPCAO DE TECLADO");
    escrever(posicao(1, 0), "i = interrupcao (tratador em 0x01000)");
    escrever(posicao(2, 0), "outra tecla = lida por polling");
    escrever(posicao(3, 0), "q = sair");
    mostrar();

    int contador = 0;
    char tecla_polling = ' ';
    for (;;) {
        contador++;

        /* Polling: o programa pergunta ao teclado se chegou tecla. */
        if (TECLADO_STATUS) {
            char c = (char)TECLADO_DADO;
            if (c == 'q' || c == 'Q') break;
            if (c != 'i' && c != 'I') tecla_polling = c;
        }

        /* A cada 4096 voltas, atualiza o painel. */
        if ((contador & 0xFFF) == 0) {
            limpar_linha(5);
            char *p = escrever(posicao(5, 0), "contador: ");
            escrever_numero(p, contador);

            limpar_linha(7);
            p = escrever(posicao(7, 0), "interrupcoes: ");
            p = escrever_numero(p, interrupcoes_teclado);
            p = escrever(p, "  polling: ");
            *p = tecla_polling;
            mostrar();
        }
    }

    limpar_linha(9);
    char *p = escrever(posicao(9, 0), "FIM (q). interrupcoes de teclado: ");
    escrever_numero(p, interrupcoes_teclado);
    mostrar();
    return interrupcoes_teclado; /* fica em a0 */
}
