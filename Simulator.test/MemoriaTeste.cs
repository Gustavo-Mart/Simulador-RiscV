using Simulador.Core;

namespace Simulador.Tests;

public class MemoriaTests
{
    [Fact]
    public void EscreveELeUmaPalavra()
    {
        var bus = new Bus(new Memory());
        bus.Escrever(0x2000, -123456);
        Assert.Equal(-123456, bus.Ler(0x2000));
    }

    [Fact]
    public void GuardaEmLittleEndian()
    {
        var mem = new Memory();
        mem.EscreverPalavra(0x100, 0x41424344);
        Assert.Equal(0x44, mem.LerByte(0x100)); // byte menor no menor endereço
    }

    [Fact]
    public void BloqueiaAreaReservada()
    {
        var mem = new Memory();
        Assert.Throws<SimuladorException>(() => mem.EscreverPalavra(0x90000, 1));
    }

    [Fact]
    public void BloqueiaAcessoDesalinhado()
    {
        var mem = new Memory();
        Assert.Throws<SimuladorException>(() => mem.LerPalavra(0x102));
    }

    [Theory]
    [InlineData(0x7FFFC, "RAM")]
    [InlineData(0x80000, "VRAM")]
    [InlineData(0x90000, "RESERVADO")]
    [InlineData(0x9FC00, "E/S")]
    public void IdentificaRegiao(int endereco, string esperado)
    {
        Assert.Equal(esperado, Memory.Regiao(endereco));
    }
}