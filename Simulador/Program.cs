using System.Diagnostics;
using System.Text;
using Simulador.Core;

// Simulador RISC-V (RV32I + POPCNT) - aplicativo de console.
// As opções estão em Simulator.core/Opcoes.cs; "Simulador --ajuda" mostra todas.

Console.OutputEncoding = Encoding.UTF8; // acentos certos no terminal do Windows

Opcoes opcoes;
try
{
    opcoes = Opcoes.Ler(args);
}
catch (ArgumentException e)
{
    Console.WriteLine(e.Message);
    Console.WriteLine("Use --ajuda para ver as opções.");
    return 1;
}
if (opcoes.Ajuda)
{
    Console.WriteLine(Opcoes.TextoAjuda);
    return 0;
}

// 1. Escolher o programa e os valores padrão de cada um
int[] programa;
string nomePrograma;
int irqPadrao = 0, videoPadrao = 50;
long limitePadrao = 50_000_000;
try
{
    if (opcoes.Arquivo is not null)
    {
        programa = Computador.LerHex(opcoes.Arquivo);
        nomePrograma = opcoes.Arquivo;
    }
    else if (opcoes.Demo)
    {
        programa = Computador.LerHexTexto(ProgramaDemo.Hex);
        nomePrograma = "programa de demonstração (Assembly montado à mão)";
    }
    else if (opcoes.ProgramaTeclado)
    {
        programa = Computador.LerHexTexto(ProgramaTeclado.Hex);
        nomePrograma = "demonstração do teclado (programa-teste/teclado.c)";
        irqPadrao = ProgramaTeclado.IntervaloInterrupcao;
        videoPadrao = 20_000;
        limitePadrao = long.MaxValue; // roda até apertar q
    }
    else
    {
        programa = Computador.LerHexTexto(ProgramaTeste.Hex);
        nomePrograma = "programa de teste (programa-teste/teste.c)";
        irqPadrao = ProgramaTeste.IntervaloInterrupcao;
        videoPadrao = 500;
    }
}
catch (Exception e) when (e is SimuladorException or IOException)
{
    Console.WriteLine($"ERRO ao carregar o programa: {e.Message}");
    return 1;
}

int irq = opcoes.Irq ?? irqPadrao;
long limite = opcoes.Limite ?? limitePadrao;
var config = opcoes.Configuracao;

Computador Montar(int video)
{
    var c = new Computador(video, config) { IntervaloInterrupcao = irq };
    c.Carregar(0, programa);
    foreach (var (i, t) in opcoes.Teclas) c.AgendarTecla(i, t);
    return c;
}

// 2a. Comparar configurações
if (opcoes.Comparar)
{
    Console.WriteLine($"Comparando configurações com o {nomePrograma}...");
    Console.WriteLine();
    var resultados = Desempenho.ConfiguracoesPadrao()
        .Select(cfg => Desempenho.Medir(programa, cfg with { TeclaDeInterrupcao = opcoes.Tecla }, irq, opcoes.Teclas,
                                        limite == long.MaxValue ? 100_000_000 : limite))
        .ToList();
    Console.WriteLine(Desempenho.Tabela(resultados));
    if (resultados.Select(r => r.A0).Distinct().Count() > 1)
        Console.WriteLine("ATENÇÃO: o valor final de a0 mudou entre as configurações.");
    return 0;
}

// 2b. Medir o tempo
if (opcoes.Bench)
{
    Desempenho.Medir(programa, config, irq, opcoes.Teclas, 1_000_000); // aquece o JIT do .NET
    var r = Desempenho.Medir(programa, config, irq, opcoes.Teclas, limite == long.MaxValue ? 100_000_000 : limite);
    Console.WriteLine($"Programa: {nomePrograma}");
    Console.WriteLine($"Hardware: {config.Descricao}");
    Console.WriteLine(r.Terminou ? "Terminou com ebreak." : "Parou no limite de ciclos.");
    Console.WriteLine($"Instruções: {r.Instrucoes}   ciclos: {r.Ciclos}   CPI: {r.Cpi:F2}");
    Console.WriteLine($"Tempo real do simulador: {r.TempoRealMs:F1} ms ({r.Mips:F1} milhões de instruções por segundo)");
    Console.WriteLine($"Tempo do hardware simulado: {r.TempoHardwareMicros:F1} µs (ciclo de {Desempenho.PeriodoPs(config)} ps)");
    Console.WriteLine($"Barramento: {r.LeiturasBarramento} leituras, {r.EscritasBarramento} escritas");
    if (r.TaxaDeAcerto is double t) Console.WriteLine($"Cache: {t:P1} de acertos, {r.FalhasCache} falhas");
    Console.WriteLine($"a0 no fim: {r.A0}");
    return 0;
}

// 2c. Modo interativo
if (opcoes.Interativo)
{
    var depurador = new Depurador(() => Montar(0));
    bool limpar = !Console.IsOutputRedirected;
    while (!depurador.Sair)
    {
        if (limpar) Console.Clear();
        Console.WriteLine(depurador.Painel());
        Console.Write("> ");
        string? linha = Console.ReadLine();
        if (linha is null) break; // fim da entrada (ex.: comandos vindos de um arquivo)
        if (!limpar) Console.WriteLine(linha);
        depurador.Executar(linha);
    }
    return 0;
}

// 2d. Execução normal
bool telaFixa = (opcoes.TelaFixa || opcoes.ProgramaTeclado) && !Console.IsOutputRedirected;
var computador = Montar(opcoes.Video ?? videoPadrao);

Console.WriteLine($"Programa: {nomePrograma} ({programa.Length} palavras a partir de 0x00000)");
Console.WriteLine($"Hardware: {config.Descricao}");
if (irq > 0)
    Console.WriteLine($"Temporizador: interrupção a cada {irq} instruções (tratador em 0x{Cpu.EnderecoTratador:X5}).");
if (opcoes.ProgramaTeclado || opcoes.Teclas.Count > 0)
    Console.WriteLine($"Teclado em 0x{Teclado.EnderecoDado:X5}: a tecla '{opcoes.Tecla}' pede interrupção.");

// Teclas de verdade, quando há alguém no terminal.
if (!Console.IsInputRedirected && (opcoes.ProgramaTeclado || opcoes.Teclas.Count == 0))
    computador.FonteTeclado = () => Console.KeyAvailable ? Console.ReadKey(intercept: true).KeyChar : null;
Console.WriteLine();

int origemTela = telaFixa ? Console.CursorTop : 0;
var desdeUltimaTela = Stopwatch.StartNew();
var relogio = Stopwatch.StartNew();
try
{
    bool terminou = computador.Executar(
        limite,
        aoExecutar: opcoes.Passo ? Console.WriteLine : null,
        aoAtualizarTela: tela =>
        {
            if (!telaFixa)
            {
                Console.WriteLine(tela);
                Console.WriteLine();
                return;
            }
            // Tela fixa: redesenha no mesmo lugar, no máximo 20 vezes por segundo.
            if (desdeUltimaTela.ElapsedMilliseconds < 50 && !computador.Cpu.Parada) return;
            desdeUltimaTela.Restart();
            Console.SetCursorPosition(0, origemTela);
            Console.WriteLine(tela);
        });
    relogio.Stop();
    if (telaFixa) Console.WriteLine();

    Console.WriteLine(terminou
        ? "Programa terminou (ecall/ebreak)."
        : $"Limite de {limite} ciclos atingido sem ecall/ebreak.");
}
catch (SimuladorException e)
{
    relogio.Stop();
    Console.WriteLine();
    Console.WriteLine($"ERRO durante a execução, perto do PC 0x{computador.Cpu.Pc:X5}: {e.Message}");
}

// 3. Relatório final
MostrarRelatorio(computador, relogio.Elapsed);
return 0;

static void MostrarRelatorio(Computador c, TimeSpan tempo)
{
    var cpu = c.Cpu;
    Console.WriteLine();
    Console.WriteLine($"Instruções executadas: {cpu.InstrucoesExecutadas}");
    if (cpu is CpuPipeline p)
    {
        Console.WriteLine($"Ciclos: {p.Ciclos}   CPI: {p.Cpi:F2}   bolhas de load-use: {p.BolhasLoadUse}   " +
                          $"desvios tomados: {p.DesviosTomados}   instruções descartadas: {p.InstrucoesDescartadas}");
        double cicloUnico = cpu.InstrucoesExecutadas * (double)Desempenho.PeriodoCicloUnicoPs;
        double pipeline = p.Ciclos * (double)Desempenho.PeriodoPipelinePs;
        Console.WriteLine($"Tempo do hardware: {pipeline / 1e6:F1} µs no pipeline contra {cicloUnico / 1e6:F1} µs no ciclo único " +
                          $"({cicloUnico / pipeline:F2} vezes mais rápido; ciclo de {Desempenho.PeriodoPipelinePs} ps contra {Desempenho.PeriodoCicloUnicoPs} ps)");
    }
    Console.WriteLine($"Barramento: {c.Barramento.Leituras} leituras, {c.Barramento.Escritas} escritas");
    if (c.Mmu is { } m)
        Console.WriteLine($"Cache ({m.Configuracao.Descricao}): {m.Acessos} acessos, {m.TaxaDeAcerto:P1} de acertos, " +
                          $"{m.Falhas} falhas, {m.EscritasDeVolta} escritas de volta");
    if (c.IntervaloInterrupcao > 0 || c.Teclado.InterrupcoesPedidas > 0)
        Console.WriteLine($"Interrupções: {c.InterrupcoesPedidas} do temporizador e {c.Teclado.InterrupcoesPedidas} do teclado pedidas, " +
                          $"{cpu.InterrupcoesAtendidas} atendidas");
    Console.WriteLine($"Tempo real: {tempo.TotalMilliseconds:F0} ms");
    Console.WriteLine($"PC final: 0x{cpu.Pc:X5}");
    Console.WriteLine();
    Console.WriteLine("Registradores:");
    for (int r = 0; r < 32; r++)
    {
        string nome = $"x{r} ({Cpu.Nomes[r]})";
        Console.Write($"  {nome,-10} = 0x{cpu[r]:X8} {cpu[r],11}");
        if (r % 2 == 1) Console.WriteLine();
    }
}
