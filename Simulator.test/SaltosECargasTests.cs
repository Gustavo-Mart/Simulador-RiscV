using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Instruções que programas compilados de C usam: lui, auipc, jal, jalr e loads/stores de 1 e 2 bytes.</summary>
public class SaltosECargasTests
{
    [Fact]
    public void LuiColocaOImediatoNosBitsDeCima()
    {
        var cpu = new Montador()
            .Lui(A0, 0x12345)
            .Addi(A0, A0, 0x678)    // lui + addi monta uma constante de 32 bits
            .Lui(A1, 0xFFFFF)       // bit de cima ligado: o valor fica negativo
            .Ebreak()
            .Rodar();

        Assert.Equal(0x12345678, cpu[A0]);
        Assert.Equal(unchecked((int)0xFFFFF000), cpu[A1]);
    }

    [Fact]
    public void AuipcSomaComOPcDaPropriaInstrucao()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, 1)      // PC 0
            .Auipc(A0, 0x1)         // PC 4: a0 = 4 + 0x1000
            .Auipc(A1, 0)           // PC 8: a1 = 8
            .Ebreak()
            .Rodar();

        Assert.Equal(0x1004, cpu[A0]);
        Assert.Equal(8, cpu[A1]);
    }

    [Fact]
    public void JalEJalrFazemChamadaERetornoDeFuncao()
    {
        var cpu = new Montador()
            .Addi(A0, Zero, 5)
            .Jal(Ra, "dobro")       // PC 4: chama a função, ra = 8
            .Addi(A1, A0, 1)        // PC 8: continua aqui depois do retorno
            .Ebreak()
            .Rotulo("dobro")
            .Add(A0, A0, A0)
            .Jalr(Zero, 0, Ra)      // ret
            .Ebreak()
            .Rodar();

        Assert.Equal(10, cpu[A0]);
        Assert.Equal(11, cpu[A1]);
        Assert.Equal(8, cpu[Ra]);
    }

    [Fact]
    public void JalParaTrasFazLaco()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, 3)
            .Rotulo("laco")
            .Addi(A0, A0, 2)
            .Addi(T0, T0, -1)
            .Beq(T0, Zero, "fim")
            .Jal(Zero, "laco")      // salto com deslocamento negativo
            .Rotulo("fim")
            .Ebreak()
            .Rodar();

        Assert.Equal(6, cpu[A0]);
    }

    [Fact]
    public void JalrZeraOBit0EFuncionaComRdIgualARs1()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, 13)     // 13 = 0b1101: o bit 0 é descartado, destino 12
            .Jalr(T0, 0, T0)        // PC 4: t0 recebe 8 depois de usar o valor antigo
            .Addi(A0, Zero, 99)     // PC 8: pulada
            .Addi(A1, Zero, 7)      // PC 12
            .Ebreak()
            .Rodar();

        Assert.Equal(8, cpu[T0]);
        Assert.Equal(0, cpu[A0]);
        Assert.Equal(7, cpu[A1]);
    }

    [Fact]
    public void ImediatoJDecodificaPositivoENegativo()
    {
        Assert.Equal(2048, Cpu.ImediatoJ(CodificarJ(2048, A0)));
        Assert.Equal(-4, Cpu.ImediatoJ(CodificarJ(-4, A0)));
        Assert.Equal(0xFFFFE, Cpu.ImediatoJ(CodificarJ(0xFFFFE, A0)));
    }

    [Fact]
    public void LbEstendeOSinalELbuNao()
    {
        var cpu = new Montador()
            .Lui(S0, 0x1)           // s0 = 0x1000, uma área livre da RAM
            .Addi(T0, Zero, 0x80)
            .Sb(T0, 0, S0)
            .Lb(A0, 0, S0)
            .Lbu(A1, 0, S0)
            .Ebreak()
            .Rodar();

        Assert.Equal(-128, cpu[A0]);
        Assert.Equal(128, cpu[A1]);
    }

    [Fact]
    public void LhEstendeOSinalELhuNao()
    {
        var cpu = new Montador()
            .Lui(S0, 0x1)
            .Addi(T0, Zero, -1)     // 0xFFFFFFFF
            .Sh(T0, 2, S0)          // grava só 0xFFFF
            .Lh(A0, 2, S0)
            .Lhu(A1, 2, S0)
            .Lw(A2, 0, S0)          // a palavra inteira: só os 2 bytes de cima mudaram
            .Ebreak()
            .Rodar();

        Assert.Equal(-1, cpu[A0]);
        Assert.Equal(0xFFFF, cpu[A1]);
        Assert.Equal(unchecked((int)0xFFFF0000), cpu[A2]);
    }

    [Fact]
    public void SbMudaSoUmByte()
    {
        var cpu = new Montador()
            .Lui(S0, 0x1)
            .Addi(T0, Zero, 0x11)
            .Sw(T0, 0, S0)          // 0x00000011
            .Addi(T1, Zero, 0x7F)
            .Sb(T1, 2, S0)          // byte 2 vira 0x7F
            .Lw(A0, 0, S0)
            .Ebreak()
            .Rodar();

        Assert.Equal(0x007F0011, cpu[A0]);
    }

    [Fact]
    public void LhDesalinhadoDaErro()
    {
        var m = new Montador()
            .Lui(S0, 0x1)
            .Lh(A0, 1, S0)          // endereço ímpar
            .Ebreak();
        Assert.Throws<SimuladorException>(() => m.Rodar());
    }

    [Fact]
    public void SbNaVramEscreveUmCaractere()
    {
        var bus = new Bus(new Memory());
        int[] codigo = new Montador()
            .Lui(S0, 0x80)          // s0 = 0x80000, início da VRAM
            .Addi(T0, Zero, 'A')
            .Sb(T0, 3, S0)
            .Ebreak()
            .Montar();
        for (int k = 0; k < codigo.Length; k++) bus.Escrever(4 * k, codigo[k]);
        var cpu = new Cpu(bus);
        while (!cpu.Parada) cpu.Passo();

        Assert.Equal((byte)'A', bus.Memoria.LerByte(0x80003));
        Assert.Equal(0, bus.Memoria.LerByte(0x80002));
    }
}
