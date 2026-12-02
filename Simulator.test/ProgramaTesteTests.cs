using Simulador.Core;

namespace Simulador.Tests;

/// <summary>Roda o programa de teste em C (programa-teste/teste.c) do começo ao fim.</summary>
public class ProgramaTesteTests
{
    private static Computador Rodar(int intervaloIrq)
    {
        var c = new Computador(0) { IntervaloInterrupcao = intervaloIrq };
        c.Carregar(0, Computador.LerHexTexto(ProgramaTeste.Hex));
        Assert.True(c.Executar(2_000_000)); // terminou com ebreak
        return c;
    }

    [Fact]
    public void TodosOsTestesPassamComInterrupcao()
    {
        var c = Rodar(ProgramaTeste.IntervaloInterrupcao);
        string tela = new Video(c.Memoria, 1).Renderizar();

        Assert.Equal(0, c.Cpu[10]);                  // main devolve 0 em a0 quando tudo passou
        Assert.Contains("APROVADOS: 6/6", tela);
        Assert.False(tela.Contains("FALHOU"));
        Assert.True(c.Cpu.InterrupcoesAtendidas > 0);
    }

    [Fact]
    public void SemInterrupcaoOTesteSeisFalha()
    {
        var c = Rodar(0);
        string tela = new Video(c.Memoria, 1).Renderizar();

        Assert.Equal(1, c.Cpu[10]);
        Assert.Contains("APROVADOS: 5/6", tela);
        Assert.Equal(0, c.Cpu.InterrupcoesAtendidas);
    }

    [Fact]
    public void ATelaSoEEscritaComSw()
    {
        // O enunciado pede a VRAM carregada com store word: o programa monta a tela na RAM
        // e copia para a VRAM palavra por palavra.
        var c = new Computador(0) { IntervaloInterrupcao = ProgramaTeste.IntervaloInterrupcao };
        c.Carregar(0, Computador.LerHexTexto(ProgramaTeste.Hex));
        var escritasNaVram = new Dictionary<string, int>();
        c.Executar(2_000_000, aoExecutar: d =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(d, @"\s(s[bhw]) .*\[0x(8[0-9A-F]{4})\]");
            if (m.Success) escritasNaVram[m.Groups[1].Value] = escritasNaVram.GetValueOrDefault(m.Groups[1].Value) + 1;
        });
        Assert.True(escritasNaVram.GetValueOrDefault("sw") > 100);
        Assert.False(escritasNaVram.ContainsKey("sb"));
        Assert.False(escritasNaVram.ContainsKey("sh"));
    }

    [Fact]
    public void TratadorEstaNoEnderecoFixo()
    {
        int[] codigo = Computador.LerHexTexto(ProgramaTeste.Hex);
        Assert.True(codigo.Length * 4 > Cpu.EnderecoTratador);
        Assert.True(codigo[Cpu.EnderecoTratador / 4] != 0);
    }

    [Fact]
    public void HexComArrobaPulaParaOEndereco()
    {
        int[] codigo = Computador.LerHexTexto("00000013\n@00010\n00100073\n");
        Assert.Equal(new[] { 0x13, 0, 0, 0, 0x00100073 }, codigo);
    }

    [Fact]
    public void ArrobaParaTrasDaErro()
    {
        var erro = Assert.Throws<SimuladorException>(() => Computador.LerHexTexto("00000013\n00000013\n@00004\n"));
        Assert.Contains("Linha 3", erro.Message);
    }
}
