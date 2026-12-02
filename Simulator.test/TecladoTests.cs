using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Extra: interrupção externa via teclado, registrador de causa e dispositivos no barramento.</summary>
public class TecladoTests
{
    [Fact]
    public void TeclaComumFicaGuardadaSemPedirInterrupcao()
    {
        var bus = new Bus(new Memory());
        var teclado = new Teclado(bus);
        bus.Conectar(teclado);

        teclado.Pressionar('x');

        Assert.False(bus.Irq);
        Assert.Equal(1, bus.Ler(Teclado.EnderecoStatus, 4));
        Assert.Equal('x', bus.Ler(Teclado.EnderecoDado, 4));
        Assert.Equal(0, bus.Ler(Teclado.EnderecoStatus, 4)); // ler o dado apaga o aviso
    }

    [Fact]
    public void TeclaDeInterrupcaoLevantaAIrqEMarcaACausa()
    {
        var bus = new Bus(new Memory());
        var teclado = new Teclado(bus) { TeclaDeInterrupcao = 'k' };
        bus.Conectar(teclado);

        teclado.Pressionar('K'); // maiúscula vale igual

        Assert.True(bus.Irq);
        Assert.Equal(Bus.FonteTeclado, bus.Causas);
        Assert.Equal(Bus.FonteTeclado, bus.Ler(Bus.EnderecoCausa, 4));
        Assert.Equal(1, teclado.InterrupcoesPedidas);
    }

    [Fact]
    public void EscreverUmNaCausaApagaSoAquelaFonte()
    {
        var bus = new Bus(new Memory());
        bus.PedirInterrupcao(Bus.FonteTemporizador);
        bus.PedirInterrupcao(Bus.FonteTeclado);
        Assert.Equal(3, bus.Causas);

        bus.Escrever(Bus.EnderecoCausa, Bus.FonteTeclado, 4);

        Assert.Equal(Bus.FonteTemporizador, bus.Causas);
    }

    [Fact]
    public void CpuAceitarBaixaALinhaMasACausaFica()
    {
        var bus = new Bus(new Memory());
        bus.PedirInterrupcao(Bus.FonteTeclado);
        bus.LimparInterrupcao();

        Assert.False(bus.Irq);
        Assert.Equal(Bus.FonteTeclado, bus.Causas); // o tratador ainda precisa saber quem pediu
    }

    [Fact]
    public void DispositivoForaDaAreaDeEsOuSobrepostoDaErro()
    {
        var bus = new Bus(new Memory());
        bus.Conectar(new Teclado(bus));
        Assert.Throws<ArgumentException>(() => bus.Conectar(new Teclado(bus)));
    }

    [Fact]
    public void RestoDaAreaDeEsContinuaSendoMemoria()
    {
        var bus = new Bus(new Memory());
        bus.Escrever(0x9FD00, 1234, 4);
        Assert.Equal(1234, bus.Ler(0x9FD00, 4));
    }

    /// <summary>
    /// Programa em Assembly: laço que conta em a0 até 1000. O tratador lê a causa e a tecla,
    /// guarda a tecla em s2, soma 1 em s1 e apaga a causa.
    /// </summary>
    private static int[] ProgramaComTratador() => new Montador()
        .Lui(S0, 0x9F)                // s0 = 0x9F000
        .Addi(S0, S0, 0x7FF)          // s0 = 0x9F7FF
        .Addi(S0, S0, 0x401)          // s0 = 0x9FC00 (área de E/S)
        .Addi(T0, Zero, 1000)
        .Rotulo("laco")
        .Addi(A0, A0, 1)
        .Bne(A0, T0, "laco")
        .Ebreak()
        .Ate(Cpu.EnderecoTratador)
        .Lw(T1, 0, S0)                // causa
        .Lw(S2, 0x10, S0)             // TECLADO_DADO (0x9FC10)
        .Addi(S1, S1, 1)
        .Sw(T1, 0, S0)                // escreve 1 nos bits atendidos: apaga a causa
        .Mret()
        .Montar();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TeclaAgendadaInterrompeOProgramaQueContinuaCerto(bool pipeline)
    {
        var c = new Computador(0, new ConfiguracaoComputador { Pipeline = pipeline });
        c.Carregar(0, ProgramaComTratador());
        c.AgendarTecla(300, 'a');     // tecla comum: não interrompe
        c.AgendarTecla(500, 'i');     // tecla de interrupção

        Assert.True(c.Executar(100_000));
        Assert.Equal(1000, c.Cpu[A0]); // o laço terminou certo
        Assert.Equal(1, c.Cpu[S1]);    // o tratador rodou uma vez
        Assert.Equal('i', c.Cpu[S2]);  // e leu a tecla
        Assert.Equal(0, c.Barramento.Causas);
    }

    [Fact]
    public void ProgramaDoTecladoEmCContaAsInterrupcoesETerminaComQ()
    {
        var c = new Computador(0);
        c.Carregar(0, Computador.LerHexTexto(ProgramaTeclado.Hex));
        c.AgendarTecla(20_000, 'i');
        c.AgendarTecla(50_000, 'x');  // lida por polling
        c.AgendarTecla(90_000, 'i');
        c.AgendarTecla(150_000, 'q'); // polling: encerra

        Assert.True(c.Executar(10_000_000));
        string tela = new Video(c.Memoria, 1).Renderizar();
        Assert.Equal(2, c.Cpu[A0]);                         // main devolve quantas interrupções de teclado houve
        Assert.Equal(2, c.Cpu.InterrupcoesAtendidas);
        Assert.Contains("FIM (q). interrupcoes de teclado: 2", tela);
        Assert.Contains("polling: x", tela);
    }
}
