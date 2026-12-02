/* Mapa do programa de teste na memória do simulador */
ENTRY(_start)

SECTIONS
{
    /* O simulador começa a executar no endereço 0 */
    .text 0x00000 : {
        KEEP(*(.text.inicio))
        *(.text .text.*)
    }

    /* Rotina de tratamento de interrupção: endereço fixo da CPU (Cpu.EnderecoTratador) */
    .tratador 0x01000 : {
        KEEP(*(.tratador))
    }

    .rodata : { *(.rodata .rodata.* .srodata .srodata.*) }
    .data   : { *(.data .data.* .sdata .sdata.*) }
    .bss    : { *(.bss .bss.* .sbss .sbss.* COMMON) }

    /DISCARD/ : { *(.comment) *(.riscv.attributes) *(.note*) *(.eh_frame*) }
}
