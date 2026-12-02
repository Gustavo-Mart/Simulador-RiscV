using Simulador.Core;

namespace Simulador.Tests;

/// <summary>Testes da etapa 4: leitura de .hex, tela da VRAM e execução completa.</summary>
public class ComputadorTests
{
    [Fact]
    public void LeHexComComentariosELinhasVazias()
    {
        string texto = """
            # comentário de linha inteira
            00500293        # addi t0, zero, 5

            0x006283B3      // add t2, t0, t1
            00100073
            """;
        int[] codigo = Computador.LerHexTexto(texto);
        Assert.Equal(new[] { 0x00500293, 0x006283B3, 0x00100073 }, codigo);
    }

    [Fact]
    public void HexInvalidoDizALinha()
    {
        var erro = Assert.Throws<SimuladorException>(() => Computador.LerHexTexto("00500293\nXYZ\n"));
        Assert.Contains("Linha 2", erro.Message);
    }

    [Fact]
    public void TelaMostraOTextoDaVram()
    {
        var mem = new Memory();
        mem.EscreverPalavra(Memory.VramInicio, 0x2141_4C4F);                  // "OLA!"
        mem.EscreverPalavra(Memory.VramInicio + Video.Colunas, 0x0000_4B4F);  // "OK" na linha 1
        var video = new Video(mem, 10);

        string[] linhas = video.Renderizar().Split('\n');

        Assert.Equal(Video.Linhas, linhas.Length);
        Assert.Equal("OLA!", linhas[0].TrimEnd());
        Assert.Equal("OK", linhas[1].TrimEnd());   // o byte 0 virou espaço
        Assert.Equal(Video.Colunas, linhas[0].Length);
    }

    [Fact]
    public void TelaRespeitaOIntervaloESoRepeteQuandoMuda()
    {
        var mem = new Memory();
        var video = new Video(mem, 10);

        Assert.Null(video.TalvezAtualizar(5));      // não é múltiplo de 10
        Assert.NotNull(video.TalvezAtualizar(10));  // primeira vez: mostra
        Assert.Null(video.TalvezAtualizar(20));     // nada mudou: não repete

        mem.EscreverPalavra(Memory.VramInicio, 0x41);  // 'A'
        Assert.NotNull(video.TalvezAtualizar(30));  // mudou: mostra de novo
    }

    [Fact]
    public void VideoDesligadoNuncaMostra()
    {
        var video = new Video(new Memory(), 0);
        Assert.Null(video.TalvezAtualizar(0));
        Assert.Null(video.TalvezAtualizar(100, ignorarIntervalo: true));
    }

    [Fact]
    public void ProgramaDemoRodaAteOFim()
    {
        var pc = new Computador(intervaloVideo: 50);
        pc.Carregar(0, Computador.LerHexTexto(ProgramaDemo.Hex));
        var telas = new List<string>();

        bool terminou = pc.Executar(100_000, aoAtualizarTela: telas.Add);

        Assert.True(terminou);
        Assert.Equal(ProgramaDemo.SomaEsperada, pc.Cpu[Montador.A0]);
        Assert.Equal(ProgramaDemo.PopcntEsperado, pc.Cpu[Montador.A1]);

        string[] tela = pc.Video.Renderizar().Split('\n');
        Assert.Equal("SIMULADOR RISC-V", tela[0].TrimEnd());
        Assert.Equal("GRUPO 4 - POPCNT", tela[1].TrimEnd());
        Assert.Equal(new string('#', Video.Colunas), tela[3]);
        Assert.Equal("SOMA DE 1 A 10: 55", tela[5].TrimEnd());
        Assert.Equal("POPCNT DA SOMA: 5", tela[6].TrimEnd());
        Assert.Equal("FIM.", tela[8].TrimEnd());

        Assert.True(telas.Count > 3);  // a tela foi atualizada várias vezes durante a execução
    }

    [Fact]
    public void LimiteParaUmLacoInfinito()
    {
        var pc = new Computador(intervaloVideo: 0);
        pc.Carregar(0, new Montador().Rotulo("x").Beq(Montador.Zero, Montador.Zero, "x").Montar());

        bool terminou = pc.Executar(1000);

        Assert.False(terminou);
        Assert.Equal(1000, pc.Cpu.InstrucoesExecutadas);
    }

    [Fact]
    public void CarregarNaoContaNoBarramento()
    {
        var pc = new Computador(intervaloVideo: 0);
        pc.Carregar(0, new Montador().Addi(Montador.T0, Montador.Zero, 1).Ebreak().Montar());
        Assert.Equal(0, pc.Barramento.Escritas);

        pc.Executar(10);
        Assert.Equal(2, pc.Barramento.Leituras);   // só as duas buscas de instrução
    }
}
