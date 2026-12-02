using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Interrupção: aceitar entre instruções, desviar para 0x01000, guardar o retorno e voltar com mret.</summary>
public class InterrupcaoTests
{
    /// <summary>
    /// Programa principal: soma 1 em a0 num laço até a0 chegar a 20.
    /// Tratador (0x01000): soma 1 em s1 (conta as interrupções) e volta com mret.
    /// </summary>
    private static Cpu Preparar(out Bus bus)
    {
        int[] codigo = new Montador()
            .Addi(T0, Zero, 20)
            .Rotulo("laco")
            .Addi(A0, A0, 1)
            .Bne(A0, T0, "laco")
            .Ebreak()
            .Ate(Cpu.EnderecoTratador)
            .Addi(S1, S1, 1)
            .Mret()
            .Montar();
        bus = new Bus(new Memory());
        for (int k = 0; k < codigo.Length; k++) bus.Escrever(4 * k, codigo[k]);
        return new Cpu(bus);
    }

    [Fact]
    public void SemPedidoNaoDesvia()
    {
        var cpu = Preparar(out _);
        while (!cpu.Parada) cpu.Passo();

        Assert.Equal(20, cpu[A0]);
        Assert.Equal(0, cpu[S1]);
        Assert.Equal(0, cpu.InterrupcoesAtendidas);
    }

    [Fact]
    public void AceitaNoFimDaInstrucaoEGuardaORetorno()
    {
        var cpu = Preparar(out var bus);
        cpu.Passo();                 // addi t0 (PC 0)
        bus.PedirInterrupcao();
        cpu.Passo();                 // addi a0 (PC 4) termina, depois a CPU aceita

        Assert.Equal(1, cpu[A0]);    // a instrução em andamento terminou
        Assert.Equal(Cpu.EnderecoTratador, cpu.Pc);
        Assert.Equal(8, cpu.Epc);    // voltaria para o bne
        Assert.True(cpu.TratandoInterrupcao);
        Assert.False(bus.Irq);       // a CPU baixou a linha ao aceitar
        Assert.Contains("interrupção aceita", cpu.UltimaDescricao);
    }

    [Fact]
    public void MretVoltaEOProgramaTerminaCerto()
    {
        var cpu = Preparar(out var bus);
        for (int k = 0; k < 5; k++) cpu.Passo();
        bus.PedirInterrupcao();
        while (!cpu.Parada) cpu.Passo();

        Assert.Equal(20, cpu[A0]);   // o laço não perdeu nenhuma volta
        Assert.Equal(1, cpu[S1]);    // o tratador rodou uma vez
        Assert.Equal(1, cpu.InterrupcoesAtendidas);
        Assert.False(cpu.TratandoInterrupcao);
    }

    [Fact]
    public void PedidoDuranteOTratadorEsperaOMret()
    {
        var cpu = Preparar(out var bus);
        bus.PedirInterrupcao();
        cpu.Passo();                              // aceita e vai para 0x01000
        bus.PedirInterrupcao();                   // novo pedido no meio do tratador
        cpu.Passo();                              // addi s1: não aceita, ainda tratando
        Assert.Equal(Cpu.EnderecoTratador + 4, cpu.Pc);
        Assert.True(bus.Irq);                     // o pedido continua pendente

        cpu.Passo();                              // mret: volta e aceita o pendente
        Assert.Equal(Cpu.EnderecoTratador, cpu.Pc);
        Assert.Equal(2, cpu.InterrupcoesAtendidas);
    }

    [Fact]
    public void MretForaDeInterrupcaoDaErro()
    {
        var m = new Montador().Mret();
        Assert.Throws<SimuladorException>(() => m.Rodar());
    }

    [Fact]
    public void TemporizadorDoComputadorPedeACadaNInstrucoes()
    {
        int[] codigo = new Montador()
            .Addi(T0, Zero, 100)
            .Rotulo("laco")
            .Addi(A0, A0, 1)
            .Bne(A0, T0, "laco")
            .Ebreak()
            .Ate(Cpu.EnderecoTratador)
            .Addi(S1, S1, 1)
            .Mret()
            .Montar();
        var c = new Computador(0) { IntervaloInterrupcao = 50 };
        c.Carregar(0, codigo);

        Assert.True(c.Executar(10_000));
        Assert.Equal(100, c.Cpu[A0]);
        Assert.True(c.InterrupcoesPedidas >= 4);
        Assert.Equal(c.Cpu.InterrupcoesAtendidas, (long)c.Cpu[S1]);
        Assert.True(c.Cpu.InterrupcoesAtendidas >= 4);
    }
}
