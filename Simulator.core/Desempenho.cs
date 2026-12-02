using System.Diagnostics;
using System.Text;

namespace Simulador.Core;

/// <summary>Números de uma execução, para comparar configurações.</summary>
public sealed record ResultadoExecucao(
    string Configuracao,
    bool Pipeline,
    bool ComCache,
    bool Terminou,
    long Ciclos,
    long Instrucoes,
    double TempoHardwareMicros,
    long LeiturasBarramento,
    long EscritasBarramento,
    double? TaxaDeAcerto,
    long? FalhasCache,
    long InterrupcoesAtendidas,
    double TempoRealMs,
    int A0,
    string Tela)
{
    public double Cpi => Instrucoes == 0 ? 0 : (double)Ciclos / Instrucoes;
    public double Mips => TempoRealMs <= 0 ? 0 : Instrucoes / (TempoRealMs * 1000);
}

/// <summary>
/// Medição de desempenho (extra: performance).
///
/// Dois tipos de tempo aparecem aqui, e não podem ser confundidos:
///  - tempo real: quanto o simulador leva no computador onde roda (é o que conta no benchmark do professor);
///  - tempo do hardware simulado: ciclos x duração do ciclo. É aqui que o pipeline ganha do ciclo único.
///
/// Para o tempo do hardware foram usados os tempos por etapa do exemplo didático do livro
/// Patterson e Hennessy (busca 200 ps, leitura de registradores 100 ps, ULA 200 ps,
/// memória de dados 200 ps, escrita no registrador 100 ps). São valores de exemplo, não medidos.
/// No ciclo único o ciclo precisa caber a instrução mais lenta (o lw passa por todas as etapas):
/// 800 ps. No pipeline o ciclo é o do estágio mais lento: 200 ps.
/// O modelo não inclui o atraso das falhas de cache.
/// </summary>
public static class Desempenho
{
    public const int PsBusca = 200, PsLeituraRegistradores = 100, PsUla = 200, PsMemoria = 200, PsEscritaRegistrador = 100;
    public const int PeriodoCicloUnicoPs = PsBusca + PsLeituraRegistradores + PsUla + PsMemoria + PsEscritaRegistrador;
    public const int PeriodoPipelinePs = 200;

    public static int PeriodoPs(ConfiguracaoComputador c) => c.Pipeline ? PeriodoPipelinePs : PeriodoCicloUnicoPs;

    /// <summary>Configurações usadas pelo --comparar.</summary>
    public static IReadOnlyList<ConfiguracaoComputador> ConfiguracoesPadrao() =>
    [
        new() { Pipeline = false },
        new() { Pipeline = false, Cache = ConfiguracaoCache.Direta },
        new() { Pipeline = false, Cache = ConfiguracaoCache.QuatroVias },
        new() { Pipeline = false, Cache = ConfiguracaoCache.QuatroVias with { Politica = PoliticaSubstituicao.Fifo } },
        new() { Pipeline = false, Cache = ConfiguracaoCache.Associativa },
        new() { Pipeline = true },
        new() { Pipeline = true, PrevisaoDeDesvio = true },
        new() { Pipeline = true, PrevisaoDeDesvio = true, Cache = ConfiguracaoCache.QuatroVias },
    ];

    /// <summary>Roda o programa uma vez, sem tela e sem rastreio, e mede.</summary>
    public static ResultadoExecucao Medir(int[] programa, ConfiguracaoComputador config, int intervaloIrq,
                                          IEnumerable<(long instrucao, char tecla)>? teclas = null, long limite = 100_000_000)
    {
        var c = new Computador(0, config) { IntervaloInterrupcao = intervaloIrq };
        c.Carregar(0, programa);
        foreach (var (i, t) in teclas ?? []) c.AgendarTecla(i, t);

        var relogio = Stopwatch.StartNew();
        bool terminou = c.Executar(limite);
        relogio.Stop();

        return new ResultadoExecucao(
            config.NomeCurto,
            config.Pipeline,
            config.Cache is not null,
            terminou,
            c.Cpu.Ciclos,
            c.Cpu.InstrucoesExecutadas,
            c.Cpu.Ciclos * (double)PeriodoPs(config) / 1e6,
            c.Barramento.Leituras,
            c.Barramento.Escritas,
            c.Mmu?.TaxaDeAcerto,
            c.Mmu?.Falhas,
            c.Cpu.InterrupcoesAtendidas,
            relogio.Elapsed.TotalMilliseconds,
            c.Cpu[10],
            new Video(c.Memoria, 1).Renderizar());
    }

    /// <summary>Tabela de texto com uma linha por configuração.</summary>
    public static string Tabela(IReadOnlyList<ResultadoExecucao> resultados)
    {
        var sb = new StringBuilder();
        string cab = $"{"Configuração",-38} {"Ciclos",10} {"Instr.",10} {"CPI",5} {"Tempo HW",11} {"Barramento",11} {"Acertos",8} {"Real",9}";
        sb.AppendLine(cab);
        sb.AppendLine(new string('-', cab.Length));
        foreach (var r in resultados)
        {
            string acerto = r.TaxaDeAcerto is double t ? $"{t:P1}" : "-";
            sb.AppendLine($"{r.Configuracao,-38} {r.Ciclos,10} {r.Instrucoes,10} {r.Cpi,5:F2} {r.TempoHardwareMicros,8:F1} µs {r.LeiturasBarramento + r.EscritasBarramento,11} {acerto,8} {r.TempoRealMs,6:F1} ms");
        }
        var baseCU = resultados.FirstOrDefault(r => !r.Pipeline && !r.ComCache);
        sb.AppendLine();
        foreach (var pl in resultados.Where(r => r.Pipeline && !r.ComCache))
            if (baseCU is not null && pl.TempoHardwareMicros > 0)
                sb.AppendLine(
                    $"{pl.Configuracao} x ciclo único (tempo do hardware): {baseCU.TempoHardwareMicros / pl.TempoHardwareMicros:F2} vezes mais rápido " +
                    $"(ciclo de {PeriodoPipelinePs} ps contra {PeriodoCicloUnicoPs} ps, CPI {pl.Cpi:F2} contra {1.0:F2}).");
        sb.Append("Tempo HW = ciclos x período do ciclo (valores didáticos, sem atraso de falha de cache). Barramento = leituras + escritas. Real = tempo do simulador neste PC.");
        return sb.ToString();
    }
}
