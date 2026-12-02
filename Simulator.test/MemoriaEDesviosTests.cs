using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

public class MemoriaEDesviosTests
{
    [Fact]
    public void CodificacaoSwEBeqBateComORiscV()
    {
        int[] c = new Montador()
            .Sw(T0, 4, Sp)                 // sw  t0, 4(sp)
            .Beq(T0, T1, "pula")           // beq t0, t1, +8
            .Addi(Zero, Zero, 0)
            .Rotulo("pula")
            .Montar();
        Assert.Equal(0x00512223, c[0]);
        Assert.Equal(0x00628463, c[1]);
    }

    [Fact]
    public void SwELw()
    {
        var cpu = new Montador()
            .Addi(S0, Zero, 0x400)         // s0 = 0x400 (endereço base)
            .Addi(T0, Zero, -1234)
            .Sw(T0, 8, S0)                 // mem[0x408] = -1234
            .Lw(A0, 8, S0)                 // a0 = mem[0x408]
            .Addi(T1, Zero, 0x4B)          // monta 0x4B4F ("OK" em ASCII)
            .Slli(T1, T1, 8)
            .Ori(T1, T1, 0x4F)
            .Sw(T1, -4, S0)                // deslocamento negativo: mem[0x3FC]
            .Lw(A1, -4, S0)
            .Ebreak().Rodar();

        Assert.Equal(-1234, cpu[A0]);
        Assert.Equal(0x4B4F, cpu[A1]);
        // little-endian: o byte menos significativo fica no menor endereço
        Assert.Equal(0x4F, cpu.Barramento.Memoria.LerByte(0x3FC)); // 'O'
        Assert.Equal(0x4B, cpu.Barramento.Memoria.LerByte(0x3FD)); // 'K'
    }

    [Fact]
    public void EscreveNaVram()
    {
        var cpu = new Montador()
            .Addi(S1, Zero, 1).Slli(S1, S1, 19)   // s1 = 0x80000 (início da VRAM)
            .Addi(T0, Zero, 0x4B).Slli(T0, T0, 8).Ori(T0, T0, 0x4F)
            .Sw(T0, 0, S1)
            .Ebreak().Rodar();

        Assert.Equal('O', (char)cpu.Barramento.Memoria.LerByte(0x80000));
        Assert.Equal('K', (char)cpu.Barramento.Memoria.LerByte(0x80001));
    }

    [Fact]
    public void DesviosTomados()
    {
        // cada desvio tomado pula um "addi a0, a0, 1"; se algum falhar, a0 fica > 0
        var cpu = new Montador()
            .Addi(T0, Zero, -1).Addi(T1, Zero, 1)
            .Beq(T0, T0, "d1").Addi(A0, A0, 1).Rotulo("d1")
            .Bne(T0, T1, "d2").Addi(A0, A0, 1).Rotulo("d2")
            .Blt(T0, T1, "d3").Addi(A0, A0, 1).Rotulo("d3")    // -1 < 1 com sinal
            .Bge(T1, T0, "d4").Addi(A0, A0, 1).Rotulo("d4")
            .Bltu(T1, T0, "d5").Addi(A0, A0, 1).Rotulo("d5")   // 1 < 0xFFFFFFFF sem sinal
            .Bgeu(T0, T1, "d6").Addi(A0, A0, 1).Rotulo("d6")
            .Ebreak().Rodar();

        Assert.Equal(0, cpu[A0]);
    }

    [Fact]
    public void DesviosNaoTomados()
    {
        // cada desvio NÃO tomado deixa o "addi a1, a1, 1" executar
        var cpu = new Montador()
            .Addi(T0, Zero, -1).Addi(T1, Zero, 1)
            .Beq(T0, T1, "n1").Addi(A1, A1, 1).Rotulo("n1")
            .Bne(T0, T0, "n2").Addi(A1, A1, 1).Rotulo("n2")
            .Blt(T1, T0, "n3").Addi(A1, A1, 1).Rotulo("n3")
            .Bge(T0, T1, "n4").Addi(A1, A1, 1).Rotulo("n4")
            .Bltu(T0, T1, "n5").Addi(A1, A1, 1).Rotulo("n5")
            .Bgeu(T1, T0, "n6").Addi(A1, A1, 1).Rotulo("n6")
            .Ebreak().Rodar();

        Assert.Equal(6, cpu[A1]);
    }

    [Fact]
    public void LacoSoma1Ate10()
    {
        // a0 = 1 + 2 + ... + 10, usando um desvio para trás
        var cpu = new Montador()
            .Addi(A0, Zero, 0)             // soma = 0
            .Addi(T0, Zero, 1)             // i = 1
            .Addi(T1, Zero, 11)            // limite
            .Rotulo("laco")
            .Add(A0, A0, T0)               // soma += i
            .Addi(T0, T0, 1)               // i++
            .Blt(T0, T1, "laco")           // se i < 11, volta
            .Ebreak().Rodar();

        Assert.Equal(55, cpu[A0]);
        Assert.Equal(34, cpu.InstrucoesExecutadas); // 3 + 10 voltas x 3 + ebreak
    }

    [Fact]
    public void LwDesalinhadoDaErro()
    {
        var m = new Montador().Addi(S0, Zero, 0x402).Lw(A0, 0, S0).Ebreak();
        Assert.Throws<SimuladorException>(() => m.Rodar());
    }
}
