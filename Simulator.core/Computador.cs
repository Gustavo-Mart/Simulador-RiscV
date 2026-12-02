using System.Globalization;

namespace Simulador.Core;

/// <summary>Como montar o computador: qual processador, com ou sem cache, qual tecla interrompe.</summary>
public sealed record ConfiguracaoComputador
{
    /// <summary>true = processador pipeline de 5 estágios; false = ciclo único.</summary>
    public bool Pipeline { get; init; }
    /// <summary>Só no pipeline: previsão dinâmica de desvios (BTB com contador de 2 bits).</summary>
    public bool PrevisaoDeDesvio { get; init; }
    /// <summary>null = sem cache (a CPU fala direto com o barramento).</summary>
    public ConfiguracaoCache? Cache { get; init; }
    public char TeclaDeInterrupcao { get; init; } = 'i';

    public string Descricao =>
        $"{(Pipeline ? "pipeline 5 estágios" + (PrevisaoDeDesvio ? " com previsão de desvio" : "") : "ciclo único")}, "
        + (Cache is null ? "sem cache" : $"cache {Cache.Descricao}");

    /// <summary>Nome curto para tabelas: "pipeline, cache 4 vias LRU".</summary>
    public string NomeCurto =>
        $"{(Pipeline ? (PrevisaoDeDesvio ? "pipeline + previsão" : "pipeline") : "ciclo único")}, " + (Cache is null ? "sem cache" : $"cache {Cache.NomeCurto}");
}

/// <summary>
/// Junta as peças do computador: CPU, MMU com cache (opcional), barramento, memória,
/// teclado, temporizador e vídeo. Também carrega programas e controla a execução.
/// </summary>
public class Computador
{
    public Memory Memoria { get; } = new();
    public Bus Barramento { get; }
    public IProcessador Cpu { get; }
    /// <summary>Controlador da cache. null quando o computador não tem cache.</summary>
    public Mmu? Mmu { get; }
    public Teclado Teclado { get; }
    public Video Video { get; }
    public ConfiguracaoComputador Configuracao { get; }

    /// <summary>
    /// Temporizador: pede uma interrupção a cada N instruções (0 desliga).
    /// Faz o papel de um dispositivo de E/S que avisa a CPU pelo barramento.
    /// </summary>
    public int IntervaloInterrupcao { get; set; }

    public long InterrupcoesPedidas { get; private set; }

    /// <summary>
    /// De onde vêm as teclas de verdade (o console). É consultada a cada IntervaloTeclado ciclos,
    /// porque perguntar ao sistema operacional em toda instrução deixaria a simulação lenta.
    /// </summary>
    public Func<char?>? FonteTeclado { get; set; }
    public int IntervaloTeclado { get; set; } = 4096;

    private readonly List<(long instrucao, char tecla)> _agenda = new();
    private int _proximaTecla;

    /// <param name="intervaloVideo">de quantos em quantos ciclos a tela é conferida (0 desliga)</param>
    public Computador(int intervaloVideo, ConfiguracaoComputador? configuracao = null)
    {
        Configuracao = configuracao ?? new ConfiguracaoComputador();
        Barramento = new Bus(Memoria);
        Teclado = new Teclado(Barramento) { TeclaDeInterrupcao = Configuracao.TeclaDeInterrupcao };
        Barramento.Conectar(Teclado);
        if (Configuracao.Cache is { } cache) Mmu = new Mmu(Barramento, cache);
        IPortaMemoria porta = Mmu is null ? Barramento : Mmu;
        Cpu = Configuracao.Pipeline ? new CpuPipeline(Barramento, porta, Configuracao.PrevisaoDeDesvio) : new Cpu(Barramento, porta);
        Video = new Video(Memoria, intervaloVideo);
    }

    /// <summary>
    /// Copia o programa para a memória a partir do endereço indicado.
    /// Faz o papel do carregador: grava direto na memória, sem passar pelo barramento,
    /// para os contadores do barramento mostrarem só o que o programa fez.
    /// </summary>
    public void Carregar(int endereco, int[] codigo)
    {
        Mmu?.Invalidar(); // nada antigo pode ficar na cache
        for (int k = 0; k < codigo.Length; k++)
            Memoria.EscreverPalavra(endereco + 4 * k, codigo[k]);
    }

    /// <summary>Simula uma tecla apertada quando o programa tiver completado tantas instruções.</summary>
    public void AgendarTecla(long instrucao, char tecla)
    {
        _agenda.Add((instrucao, tecla));
        _agenda.Sort((x, y) => x.instrucao.CompareTo(y.instrucao));
    }

    /// <summary>Lê uma palavra como o programa veria (sem efeito na cache nem nos contadores).</summary>
    public int LerMemoria(int endereco)
    {
        Memory.VerificarAcesso(endereco, 4);
        return Mmu is not null && Mmu.TentarEspiar(endereco, out int naCache) ? naCache : Memoria.LerPalavra(endereco);
    }

    /// <summary>Escreve uma palavra por fora do programa (modo interativo), sem deixar cópia velha na cache.</summary>
    public void EscreverMemoria(int endereco, int valor)
    {
        Mmu?.Invalidar();
        Memoria.EscreverPalavra(endereco, valor);
    }

    /// <summary>Lê um arquivo .hex: uma instrução de 32 bits em hexadecimal por linha.</summary>
    public static int[] LerHex(string caminho) => LerHexTexto(File.ReadAllText(caminho));

    /// <summary>
    /// Converte o texto de um .hex em palavras para a memória. Aceita "00500293" ou "0x00500293";
    /// linhas vazias e comentários (depois de # ou //) são ignorados.
    /// Uma linha "@01000" pula para esse endereço e preenche o espaço no meio com zeros
    /// (é assim que o programa em C coloca o tratador de interrupção em 0x01000).
    /// </summary>
    public static int[] LerHexTexto(string texto)
    {
        var codigo = new List<int>();
        string[] linhas = texto.Split('\n');
        for (int n = 0; n < linhas.Length; n++)
        {
            string linha = linhas[n];
            int comentario = linha.IndexOf('#');
            if (comentario >= 0) linha = linha[..comentario];
            comentario = linha.IndexOf("//", StringComparison.Ordinal);
            if (comentario >= 0) linha = linha[..comentario];

            linha = linha.Trim();
            if (linha.Length == 0) continue;
            if (linha.StartsWith('@'))
            {
                if (!int.TryParse(linha[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int destino)
                    || destino % 4 != 0 || destino < codigo.Count * 4)
                    throw new SimuladorException($"Linha {n + 1} do .hex tem um endereço inválido: \"{linhas[n].Trim()}\"");
                while (codigo.Count * 4 < destino) codigo.Add(0);
                continue;
            }
            if (linha.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) linha = linha[2..];

            if (linha.Length > 8 || !uint.TryParse(linha, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint valor))
                throw new SimuladorException($"Linha {n + 1} do .hex não é uma instrução válida: \"{linhas[n].Trim()}\"");

            codigo.Add((int)valor);
        }
        return codigo.ToArray();
    }

    /// <summary>
    /// Um ciclo de clock do computador inteiro: a CPU anda um ciclo, o temporizador e o teclado
    /// podem pedir interrupção, e o vídeo confere a VRAM. Devolve a tela quando ela mudar.
    /// </summary>
    public string? Passo()
    {
        long antes = Cpu.InstrucoesExecutadas;
        Cpu.Passo();
        long agora = Cpu.InstrucoesExecutadas;

        if (agora != antes)
        {
            // O temporizador levanta a linha IRQ; a CPU confere no fim do próximo ciclo.
            if (IntervaloInterrupcao > 0 && !Cpu.Parada && agora % IntervaloInterrupcao == 0)
            {
                Barramento.PedirInterrupcao(Bus.FonteTemporizador);
                InterrupcoesPedidas++;
            }
            while (_proximaTecla < _agenda.Count && _agenda[_proximaTecla].instrucao <= agora)
                Teclado.Pressionar(_agenda[_proximaTecla++].tecla);
        }

        if (FonteTeclado is not null && Cpu.Ciclos % IntervaloTeclado == 0 && FonteTeclado() is char tecla)
            Teclado.Pressionar(tecla);

        return Video.TalvezAtualizar(Cpu.Ciclos, Cpu.InstrucoesExecutadas);
    }

    /// <summary>
    /// Executa até ecall/ebreak ou até atingir o limite de ciclos (no ciclo único, ciclo = instrução).
    /// Devolve true se o programa terminou sozinho.
    /// </summary>
    /// <param name="aoExecutar">chamado com a descrição de cada ciclo (null para não mostrar)</param>
    /// <param name="aoAtualizarTela">chamado com a tela sempre que o vídeo atualizar</param>
    public bool Executar(long limite, Action<string>? aoExecutar = null, Action<string>? aoAtualizarTela = null)
    {
        Cpu.Rastrear = aoExecutar is not null;
        while (!Cpu.Parada && Cpu.Ciclos < limite)
        {
            string? tela = Passo();
            aoExecutar?.Invoke(Cpu.UltimaDescricao);
            if (tela is not null) aoAtualizarTela?.Invoke(tela);
        }

        // Write-back: o que ficou sujo na cache volta para a memória no fim.
        Mmu?.Esvaziar();

        // Tela final: aparece se mudou desde a última vez que foi mostrada,
        // mesmo que o número de ciclos não seja múltiplo do intervalo.
        string? final = Video.TalvezAtualizar(Cpu.Ciclos, Cpu.InstrucoesExecutadas, ignorarIntervalo: true);
        if (final is not null) aoAtualizarTela?.Invoke(final);

        return Cpu.Parada;
    }
}
