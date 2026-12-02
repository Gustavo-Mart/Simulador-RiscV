using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Extra: processador pipeline de 5 estágios (com e sem previsão de desvio).</summary>
public class PipelineTests
{
    private static CpuPipeline Rodar(int[] codigo, bool previsao = false) => RodarComBus(codigo, previsao).cpu;

    private static (CpuPipeline cpu, Bus bus) RodarComBus(int[] codigo, bool previsao = false)
    {
        var bus = new Bus(new Memory());
        for (int k = 0; k < codigo.Length; k++) bus.Escrever(4 * k, codigo[k]);
        var cpu = new CpuPipeline(bus, previsaoDeDesvio: previsao);
        while (!cpu.Parada && cpu.Ciclos < 100_000) cpu.Passo();
        Assert.True(cpu.Parada, "o programa não chegou ao ebreak");
        return (cpu, bus);
    }

    [Fact]
    public void SemConflitosCadaInstrucaoCustaUmCicloMaisOEnchimento()
    {
        var cpu = Rodar(new Montador()
            .Addi(T0, Zero, 1).Addi(T1, Zero, 2).Addi(T2, Zero, 3).Addi(A0, Zero, 4).Addi(A1, Zero, 5)
            .Ebreak().Montar());
        Assert.Equal(6, cpu.InstrucoesExecutadas);
        Assert.Equal(6 + 4, cpu.Ciclos); // 4 ciclos para o primeiro chegar ao WB
        Assert.Equal(5, cpu[A1]);
    }

    [Fact]
    public void AdiantamentoEvitaBolhaEntreInstrucoesDependentes()
    {
        var cpu = Rodar(new Montador()
            .Addi(T0, Zero, 1)
            .Addi(T0, T0, 1)  // precisa do t0 que ainda está no MEM: adiantado
            .Add(T0, T0, T0)  // e de novo
            .Addi(A0, T0, 0)
            .Ebreak().Montar());
        Assert.Equal(4, cpu[A0]);
        Assert.Equal(5 + 4, cpu.Ciclos); // nenhuma bolha
        Assert.True(cpu.Adiantamentos >= 3);
    }

    [Fact]
    public void LoadSeguidoDeUsoCustaUmaBolha()
    {
        var cpu = Rodar(new Montador()
            .Lui(S0, 0x2)
            .Addi(T0, Zero, 42)
            .Sw(T0, 0, S0)
            .Lw(T1, 0, S0)
            .Addi(A0, T1, 1)  // usa o t1 logo em seguida: o valor só sai do MEM no ciclo seguinte
            .Ebreak().Montar());
        Assert.Equal(43, cpu[A0]);
        Assert.Equal(1, cpu.BolhasLoadUse);
        Assert.Equal(6 + 4 + 1, cpu.Ciclos);
    }

    [Fact]
    public void DesvioTomadoDescartaDuasInstrucoes()
    {
        var cpu = Rodar(new Montador()
            .Beq(Zero, Zero, "pula")
            .Addi(A0, Zero, 99)   // caminho errado: buscada e descartada
            .Addi(A1, Zero, 99)   // caminho errado
            .Rotulo("pula")
            .Addi(A2, Zero, 7)
            .Ebreak().Montar());
        Assert.Equal(0, cpu[A0]);
        Assert.Equal(0, cpu[A1]);
        Assert.Equal(7, cpu[A2]);
        Assert.Equal(1, cpu.DesviosTomados);
        Assert.Equal(3 + 4 + 2, cpu.Ciclos);
    }

    [Fact]
    public void PrevisaoDeDesvioReduzOsCiclosDeUmLaco()
    {
        int[] laco = new Montador()
            .Addi(T0, Zero, 100)
            .Rotulo("laco")
            .Addi(A0, A0, 3)
            .Addi(T0, T0, -1)
            .Bne(T0, Zero, "laco")
            .Ebreak().Montar();
        var sem = Rodar(laco);
        var com = Rodar(laco, previsao: true);

        Assert.Equal(300, sem[A0]);
        Assert.Equal(300, com[A0]);
        Assert.Equal(99, sem.DesviosTomados);          // todo desvio tomado custa 2 ciclos
        Assert.True(com.PrevisoesErradas <= 3);         // a tabela aprende o laço
        Assert.True(com.Ciclos < sem.Ciclos - 150, $"com previsão {com.Ciclos}, sem {sem.Ciclos}");
    }

    [Fact]
    public void InstrucaoInvalidaNoCaminhoErradoNaoParaOSimulador()
    {
        var cpu = Rodar(new Montador()
            .Beq(Zero, Zero, "pula")
            .Palavra(unchecked((int)0xFFFFFFFF)) // lixo: é buscado, mas descartado antes do EX
            .Rotulo("pula")
            .Addi(A0, Zero, 1)
            .Ebreak().Montar());
        Assert.Equal(1, cpu[A0]);
    }

    [Fact]
    public void InstrucaoInvalidaNoCaminhoCertoDaErro()
    {
        int[] codigo = new Montador().Addi(A0, Zero, 1).Palavra(unchecked((int)0xFFFFFFFF)).Ebreak().Montar();
        Assert.Throws<SimuladorException>(() => Rodar(codigo));
    }

    [Fact]
    public void NadaDepoisDoEbreakEscreveNaMemoria()
    {
        var (cpu, bus) = RodarComBus(new Montador()
            .Lui(S0, 0x2)
            .Addi(T0, Zero, 5)
            .Ebreak()
            .Sw(T0, 0, S0)  // já foi buscado quando o ebreak passou pelo ID, mas não pode executar
            .Montar());
        Assert.Equal(0, bus.Memoria.LerPalavra(0x2000));
        Assert.Equal(8, cpu.Pc); // o PC fica em cima do ebreak, como no ciclo único
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InterrupcaoNoPipelineVoltaParaOLugarCerto(bool previsao)
    {
        int[] codigo = new Montador()
            .Addi(T0, Zero, 200)
            .Rotulo("laco")
            .Addi(A0, A0, 1)
            .Bne(A0, T0, "laco")
            .Ebreak()
            .Ate(Cpu.EnderecoTratador)
            .Addi(S1, S1, 1)
            .Mret()
            .Montar();
        var c = new Computador(0, new ConfiguracaoComputador { Pipeline = true, PrevisaoDeDesvio = previsao })
            { IntervaloInterrupcao = 37 };
        c.Carregar(0, codigo);

        Assert.True(c.Executar(100_000));
        Assert.Equal(200, c.Cpu[A0]);                         // nenhuma volta perdida ou repetida
        Assert.True(c.Cpu.InterrupcoesAtendidas >= 5);
        Assert.Equal(c.Cpu.InterrupcoesAtendidas, (long)c.Cpu[S1]);
    }

    [Fact]
    public void MretForaDeInterrupcaoDaErroNoPipeline()
    {
        Assert.Throws<SimuladorException>(() => Rodar(new Montador().Mret().Ebreak().Montar()));
    }

    // ---------- comparação com o ciclo único ----------

    public static IEnumerable<object[]> Configuracoes() =>
    [
        [new ConfiguracaoComputador { Pipeline = true }],
        [new ConfiguracaoComputador { Pipeline = true, PrevisaoDeDesvio = true }],
        [new ConfiguracaoComputador { Pipeline = true, PrevisaoDeDesvio = true, Cache = new ConfiguracaoCache(Linhas: 16, BytesPorBloco: 8, Vias: 2) }],
    ];

    [Theory]
    [MemberData(nameof(Configuracoes))]
    public void ProgramasAleatoriosDaoOMesmoResultadoQueOCicloUnico(ConfiguracaoComputador config)
    {
        for (int semente = 1; semente <= 150; semente++)
        {
            int[] programa = GeradorDeProgramas.Gerar(semente, 60);
            var referencia = Executar(programa, new ConfiguracaoComputador());
            var pipeline = Executar(programa, config);
            for (int r = 0; r < 32; r++)
                Assert.True(referencia.Cpu[r] == pipeline.Cpu[r], $"semente {semente}: x{r} = {pipeline.Cpu[r]} no pipeline, {referencia.Cpu[r]} no ciclo único");
            for (int e = GeradorDeProgramas.Dados; e < GeradorDeProgramas.Dados + 256; e += 4)
                Assert.True(referencia.Memoria.LerPalavra(e) == pipeline.Memoria.LerPalavra(e), $"semente {semente}: memória 0x{e:X}");
            Assert.Equal(referencia.Cpu.InstrucoesExecutadas, pipeline.Cpu.InstrucoesExecutadas);
        }
    }

    [Theory]
    [MemberData(nameof(Configuracoes))]
    public void ProgramaDeTesteEDemoDaoOMesmoResultado(ConfiguracaoComputador config)
    {
        foreach (string hex in new[] { ProgramaTeste.Hex, ProgramaDemo.Hex })
        {
            int[] programa = Computador.LerHexTexto(hex);
            var referencia = Executar(programa, new ConfiguracaoComputador());
            var pipeline = Executar(programa, config);
            for (int r = 0; r < 32; r++) Assert.Equal(referencia.Cpu[r], pipeline.Cpu[r]);
            for (int e = 0; e < Memory.ReservadoInicio; e += 4)
                Assert.Equal(referencia.Memoria.LerPalavra(e), pipeline.Memoria.LerPalavra(e));
        }
    }

    [Fact]
    public void ProgramaDeTesteComInterrupcaoPassaNoPipeline()
    {
        var c = new Computador(0, new ConfiguracaoComputador { Pipeline = true, PrevisaoDeDesvio = true })
            { IntervaloInterrupcao = ProgramaTeste.IntervaloInterrupcao };
        c.Carregar(0, Computador.LerHexTexto(ProgramaTeste.Hex));
        Assert.True(c.Executar(2_000_000));
        Assert.Equal(0, c.Cpu[A0]);
        Assert.Contains("APROVADOS: 6/6", new Video(c.Memoria, 1).Renderizar());
    }

    [Fact]
    public void PipelineGanhaNoTempoDoHardware()
    {
        int[] programa = Computador.LerHexTexto(ProgramaTeste.Hex);
        var cu = Desempenho.Medir(programa, new ConfiguracaoComputador(), ProgramaTeste.IntervaloInterrupcao);
        var pl = Desempenho.Medir(programa, new ConfiguracaoComputador { Pipeline = true }, ProgramaTeste.IntervaloInterrupcao);
        var pr = Desempenho.Medir(programa, new ConfiguracaoComputador { Pipeline = true, PrevisaoDeDesvio = true }, ProgramaTeste.IntervaloInterrupcao);

        Assert.Equal(cu.Instrucoes, pl.Instrucoes);
        Assert.True(pl.Cpi > 1 && pl.Cpi < 2, $"CPI {pl.Cpi}");
        Assert.True(pr.Cpi < pl.Cpi);
        Assert.True(cu.TempoHardwareMicros > 2 * pl.TempoHardwareMicros);
        Assert.True(cu.TempoHardwareMicros > 3 * pr.TempoHardwareMicros);
    }

    private static Computador Executar(int[] programa, ConfiguracaoComputador config)
    {
        var c = new Computador(0, config);
        c.Carregar(0, programa);
        Assert.True(c.Executar(5_000_000));
        return c;
    }
}

/// <summary>
/// Gera programas aleatórios (sempre os mesmos para a mesma semente) com contas, loads, stores,
/// desvios, laço, chamada de função e muita dependência entre instruções, para comparar
/// o pipeline com o ciclo único.
/// </summary>
public static class GeradorDeProgramas
{
    public const int Dados = 0x2000;
    private static readonly int[] Regs = { T0, T1, T2, A0, A1, A2, A3, A4, A5, S1, S2, S3 };

    public static int[] Gerar(int semente, int tamanho)
    {
        var rnd = new Random(semente);
        var m = new Montador().Lui(S0, Dados >> 12);
        foreach (int r in Regs) m.Addi(r, Zero, rnd.Next(-2048, 2048));
        int rot = 0;
        int reg() => Regs[rnd.Next(Regs.Length)];

        void conta()
        {
            int rd = reg(), a = reg(), b = reg();
            switch (rnd.Next(17))
            {
                case 0: m.Add(rd, a, b); break;
                case 1: m.Sub(rd, a, b); break;
                case 2: m.Xor(rd, a, b); break;
                case 3: m.Or(rd, a, b); break;
                case 4: m.And(rd, a, b); break;
                case 5: m.Sll(rd, a, b); break;
                case 6: m.Sra(rd, a, b); break;
                case 7: m.Sltu(rd, a, b); break;
                case 8: m.Mul(rd, a, b); break;
                case 9: m.Div(rd, a, b); break;
                case 10: m.Remu(rd, a, b); break;
                case 11: m.Addi(rd, a, rnd.Next(-2048, 2048)); break;
                case 12: m.Xori(rd, a, rnd.Next(-2048, 2048)); break;
                case 13: m.Srai(rd, a, rnd.Next(32)); break;
                case 14: m.Slti(rd, a, rnd.Next(-2048, 2048)); break;
                case 15: m.Cpop(rd, a); break;
                default: m.Lui(rd, rnd.Next(0x100000)); break;
            }
        }

        for (int k = 0; k < tamanho; k++)
        {
            int rd = reg(), a = reg();
            switch (rnd.Next(12))
            {
                case <= 3: conta(); break;
                case 4: m.Lw(rd, 4 * rnd.Next(64), S0); break;
                case 5:
                    switch (rnd.Next(4))
                    {
                        case 0: m.Lb(rd, rnd.Next(256), S0); break;
                        case 1: m.Lbu(rd, rnd.Next(256), S0); break;
                        case 2: m.Lh(rd, 2 * rnd.Next(128), S0); break;
                        default: m.Lhu(rd, 2 * rnd.Next(128), S0); break;
                    }
                    break;
                case 6:
                    switch (rnd.Next(3))
                    {
                        case 0: m.Sw(a, 4 * rnd.Next(64), S0); break;
                        case 1: m.Sh(a, 2 * rnd.Next(128), S0); break;
                        default: m.Sb(a, rnd.Next(256), S0); break;
                    }
                    break;
                case 7: // load seguido de uso: conflito load-use
                    m.Lw(rd, 4 * rnd.Next(64), S0).Add(reg(), rd, a);
                    break;
                case 8: // desvio para a frente
                    {
                        string alvo = $"r{rot++}";
                        int b = reg();
                        switch (rnd.Next(6))
                        {
                            case 0: m.Beq(a, b, alvo); break;
                            case 1: m.Bne(a, b, alvo); break;
                            case 2: m.Blt(a, b, alvo); break;
                            case 3: m.Bge(a, b, alvo); break;
                            case 4: m.Bltu(a, b, alvo); break;
                            default: m.Bgeu(a, b, alvo); break;
                        }
                        for (int j = rnd.Next(1, 4); j > 0; j--) conta();
                        m.Rotulo(alvo);
                        break;
                    }
                case 9: // laço curto com contador em t3
                    {
                        string laco = $"r{rot++}";
                        m.Addi(T3, Zero, rnd.Next(1, 6)).Rotulo(laco);
                        for (int j = rnd.Next(1, 4); j > 0; j--) conta();
                        m.Addi(T3, T3, -1).Bne(T3, Zero, laco);
                        break;
                    }
                case 10: // chamada de função (jal) e retorno (jalr)
                    m.Jal(Ra, "funcao");
                    break;
                default: // salto para a frente com jal e auipc
                    {
                        string alvo = $"r{rot++}";
                        m.Auipc(rd, rnd.Next(16)).Jal(Zero, alvo);
                        conta();
                        m.Rotulo(alvo);
                        break;
                    }
            }
        }
        m.Ebreak();
        m.Rotulo("funcao");
        m.Addi(T4, T4, 1).Add(A5, A5, T4).Jalr(Zero, 0, Ra);
        return m.Montar();
    }
}
