using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Extra: modo interativo (o depurador recebe comandos e devolve texto).</summary>
public class DepuradorTests
{
    private static int[] Laco => new Montador()
        .Addi(T0, Zero, 5)           // 0x00
        .Rotulo("laco")
        .Addi(A0, A0, 2)             // 0x04
        .Addi(T0, T0, -1)            // 0x08
        .Bne(T0, Zero, "laco")       // 0x0C
        .Ebreak()                    // 0x10
        .Montar();

    private static Depurador Novo(bool pipeline = false, int[]? programa = null) => new(() =>
    {
        var c = new Computador(0, new ConfiguracaoComputador { Pipeline = pipeline, Cache = pipeline ? ConfiguracaoCache.Direta : null });
        c.Carregar(0, programa ?? Laco);
        return c;
    });

    [Fact]
    public void EnterAndaUmCicloEPAndaVarios()
    {
        var d = Novo();
        string r = d.Executar("");
        Assert.Contains("addi t0, zero, 5", r);
        Assert.Equal(1, d.Computador.Cpu.Ciclos);
        d.Executar("p 3");
        Assert.Equal(4, d.Computador.Cpu.Ciclos);
        Assert.Equal(2, d.Computador.Cpu[A0]);
    }

    [Fact]
    public void ContinuarRodaAteOFim()
    {
        var d = Novo();
        Assert.Contains("terminou", d.Executar("c"));
        Assert.Equal(10, d.Computador.Cpu[A0]);
        Assert.Contains("já terminou", d.Executar("p"));
    }

    [Fact]
    public void PontoDeParadaInterrompeOContinuar()
    {
        var d = Novo();
        d.Executar("b 8");
        Assert.Contains("0x00008", d.Executar("c"));
        Assert.Equal(8, d.Computador.Cpu.Pc);
        Assert.Equal(2, d.Computador.Cpu[A0]);   // parou antes de executar o endereço 8
        d.Executar("c");                          // a próxima volta para no mesmo lugar
        Assert.Equal(4, d.Computador.Cpu[A0]);
        d.Executar("b 8");                        // desliga
        d.Executar("c");
        Assert.True(d.Computador.Cpu.Parada);
    }

    [Fact]
    public void AlterarRegistradorMudaOResultado()
    {
        var d = Novo();
        d.Executar("p");                // t0 = 5
        d.Executar("r t0 2");           // agora o laço dá só 2 voltas
        d.Executar("c");
        Assert.Equal(4, d.Computador.Cpu[A0]);
        Assert.Contains("nada mudou", d.Executar("r zero 9"));
    }

    [Fact]
    public void TrocarAInstrucaoCarregadaMudaOPrograma()
    {
        var d = Novo();
        Assert.Contains("addi a0, a0, 7", d.Executar("a 4 addi a0, a0, 7"));
        d.Executar("c");
        Assert.Equal(35, d.Computador.Cpu[A0]); // 5 voltas de 7
    }

    [Fact]
    public void EscreverEMostrarMemoria()
    {
        var d = Novo();
        d.Executar("w 2000 0x12345678");
        Assert.Contains("12345678", d.Executar("m 2000 4"));
        Assert.Equal(0x12345678, d.Computador.LerMemoria(0x2000));
    }

    [Fact]
    public void TeclaEIrqLevantamALinhaDeInterrupcao()
    {
        var d = Novo();
        Assert.Contains("pediu interrupção", d.Executar("t i"));
        Assert.True(d.Computador.Barramento.Irq);
        Assert.Contains("sem interrupção", d.Executar("t x"));
        d.Executar("irq");
        Assert.Equal(Bus.FonteTeclado | Bus.FonteTemporizador, d.Computador.Barramento.Causas);
    }

    [Fact]
    public void ResetRecarregaOPrograma()
    {
        var d = Novo();
        d.Executar("c");
        d.Executar("reset");
        Assert.Equal(0, d.Computador.Cpu.Ciclos);
        Assert.Equal(0, d.Computador.Cpu[A0]);
    }

    [Fact]
    public void ComandoErradoNaoQuebraODepurador()
    {
        var d = Novo();
        Assert.StartsWith("ERRO", d.Executar("r a0"));
        Assert.StartsWith("ERRO", d.Executar("m zz"));
        Assert.StartsWith("ERRO", d.Executar("a 4 xyz"));
        Assert.Contains("desconhecido", d.Executar("voa"));
        d.Executar("q");
        Assert.True(d.Sair);
    }

    [Fact]
    public void PainelMostraRegistradoresProgramaETela()
    {
        var d = Novo();
        d.Executar("p 2");
        string painel = d.Painel();
        Assert.Contains("REGISTRADORES", painel);
        Assert.Contains("PROGRAMA", painel);
        Assert.Contains("TELA (VRAM 0x80000)", painel);
        Assert.Contains("addi a0, a0, 2", painel);
        Assert.Contains("Sem cache", painel);
    }

    [Fact]
    public void PainelDoPipelineMostraOsEstagiosEACache()
    {
        var d = Novo(pipeline: true);
        d.Executar("p 4");
        string painel = d.Painel();
        Assert.Contains("PIPELINE", painel);
        Assert.Contains("[EX]", painel);
        Assert.Contains("[ID]", painel);
        Assert.Contains("acertos", painel);
        d.Executar("c");
        Assert.Equal(10, d.Computador.Cpu[A0]);
    }
}
