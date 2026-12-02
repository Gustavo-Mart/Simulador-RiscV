using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

public class CpuTests
{
    [Fact]
    public void CodificacaoBateComORiscV()
    {
        // valores conferidos com a codificação oficial do RISC-V
        int[] c = new Montador().Addi(T0, Zero, 5).Add(T2, T0, T1).Sub(T1, T0, T1).Montar();
        Assert.Equal(0x00500293, c[0]); // addi t0, zero, 5
        Assert.Equal(0x006283B3, c[1]); // add  t2, t0, t1
        Assert.Equal(0x40628333, c[2]); // sub  t1, t0, t1
    }

    [Fact]
    public void InstrucoesTipoR()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, -20).Addi(T1, Zero, 3)
            .Add(A0, T0, T1).Sub(A1, T0, T1).Sll(A2, T1, T1)
            .Slt(A3, T0, T1).Sltu(A4, T0, T1).Xor(A5, T0, T1)
            .Srl(A6, T0, T1).Sra(A7, T0, T1).Or(S2, T0, T1).And(S3, T0, T1)
            .Ebreak().Rodar();

        Assert.Equal(-17, cpu[A0]);
        Assert.Equal(-23, cpu[A1]);
        Assert.Equal(24, cpu[A2]);
        Assert.Equal(1, cpu[A3]);          // -20 < 3 com sinal
        Assert.Equal(0, cpu[A4]);          // sem sinal, -20 vira um número enorme
        Assert.Equal(-20 ^ 3, cpu[A5]);
        Assert.Equal(-20 >>> 3, cpu[A6]);
        Assert.Equal(-20 >> 3, cpu[A7]);
        Assert.Equal(-20 | 3, cpu[S2]);
        Assert.Equal(-20 & 3, cpu[S3]);
    }

    [Fact]
    public void InstrucoesTipoI()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, -20)
            .Addi(A0, T0, 100).Slti(A1, T0, -5).Sltiu(A2, T0, 5)
            .Xori(A3, T0, 0xFF).Ori(A4, T0, 7).Andi(A5, T0, 0xF0)
            .Slli(A6, T0, 4).Srli(A7, T0, 28).Srai(S2, T0, 2)
            .Addi(Zero, Zero, 99) // x0 não pode mudar
            .Ebreak().Rodar();

        Assert.Equal(80, cpu[A0]);
        Assert.Equal(1, cpu[A1]);
        Assert.Equal(0, cpu[A2]);
        Assert.Equal(-20 ^ 0xFF, cpu[A3]);
        Assert.Equal(-20 | 7, cpu[A4]);
        Assert.Equal(-20 & 0xF0, cpu[A5]);
        Assert.Equal(-20 << 4, cpu[A6]);
        Assert.Equal(-20 >>> 28, cpu[A7]);
        Assert.Equal(-20 >> 2, cpu[S2]);
        Assert.Equal(0, cpu[Zero]);
    }

    [Fact]
    public void InstrucaoDesconhecidaDaErro()
    {
        var bus = new Bus(new Memory());
        bus.Escrever(0, 0x0000007F); // opcode inválido
        var cpu = new Cpu(bus);
        Assert.Throws<SimuladorException>(() => cpu.Passo());
    }
}