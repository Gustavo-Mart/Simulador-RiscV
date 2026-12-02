using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Testes da instrução especial do grupo 4: POPCNT (cpop na extensão Zbb).</summary>
public class PopcntTests
{
    [Fact]
    public void CodificacaoBateComOZbb()
    {
        // cpop a0, t0: funct7 0110000, rs2 00010, rs1 t0, funct3 001, rd a0, opcode 0010011
        int[] c = new Montador().Cpop(A0, T0).Montar();
        Assert.Equal(0x60229513, c[0]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0xFF, 8)]
    [InlineData(0x12345678, 13)]
    [InlineData(-1, 32)]                // 0xFFFFFFFF: todos os bits ligados
    [InlineData(int.MinValue, 1)]       // 0x80000000: só o bit de sinal
    [InlineData(-20, 29)]               // 0xFFFFFFEC
    public void UlaContaOsBitsUm(int valor, int esperado)
    {
        Assert.Equal(esperado, Alu.Executar(AluOp.Cpop, valor, 0));
    }

    [Fact]
    public void CpopNaCpu()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, -1)            // 0xFFFFFFFF
            .Addi(T1, Zero, 0xFF)
            .Addi(T2, Zero, -20)
            .Cpop(A0, T0)
            .Cpop(A1, T1)
            .Cpop(A2, T2)
            .Cpop(A3, Zero)
            .Cpop(Zero, T0)                // x0 continua zero
            .Slli(A4, T1, 2)               // mesmo funct3 do cpop: não pode confundir
            .Ebreak().Rodar();

        Assert.Equal(32, cpu[A0]);
        Assert.Equal(8, cpu[A1]);
        Assert.Equal(29, cpu[A2]);
        Assert.Equal(0, cpu[A3]);
        Assert.Equal(0, cpu[Zero]);
        Assert.Equal(0xFF << 2, cpu[A4]);
    }

    [Fact]
    public void OutrasInstrucoesZbbDaoErro()
    {
        var bus = new Bus(new Memory());
        bus.Escrever(0, 0x60029513); // clz a0, t0 (rs2 = 00000): não implementada
        var cpu = new Cpu(bus);
        Assert.Throws<SimuladorException>(() => cpu.Passo());
    }
}
