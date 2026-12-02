using System.Text;

namespace Simulador.Core;

/// <summary>
/// Modo interativo (extra: interface/interatividade). Mostra o estado do computador num painel
/// e aceita comandos: andar ciclo a ciclo, continuar até um ponto de parada, alterar registradores,
/// posições de memória e instruções carregadas, apertar teclas e pedir interrupções.
///
/// A classe não usa o console: recebe a linha digitada e devolve texto. Quem lê o teclado
/// e desenha na tela é o Program.cs. Assim os testes conseguem usar o depurador.
/// </summary>
public sealed class Depurador
{
    private readonly Func<Computador> _criar;
    private readonly SortedSet<int> _pontosDeParada = new();
    private Computador _c;

    public Computador Computador => _c;
    public bool Sair { get; private set; }
    public string Mensagem { get; private set; } = "Digite ? para ver os comandos. Enter sozinho anda um ciclo.";
    /// <summary>Quantos ciclos o comando "c" roda, no máximo, antes de devolver o controle.</summary>
    public long LimiteContinuar { get; set; } = 50_000_000;
    public IReadOnlyCollection<int> PontosDeParada => _pontosDeParada;

    public const string Ajuda =
        "Comandos (endereços em hexadecimal; valores em decimal ou 0x...):\n" +
        "  Enter / p [n]     anda 1 (ou n) ciclos de clock\n" +
        "  c                 continua até o ebreak ou um ponto de parada\n" +
        "  b END             liga/desliga ponto de parada no endereço\n" +
        "  r REG VALOR       altera um registrador (ex.: r a0 10, r x5 0xFF)\n" +
        "  pc END            muda o PC\n" +
        "  m END [n]         mostra n palavras da memória (padrão 8)\n" +
        "  w END VALOR       escreve uma palavra na memória\n" +
        "  a END INSTRUÇÃO   troca a instrução no endereço (ex.: a 1c addi a0, a0, 5)\n" +
        "  d [END] [n]       desmonta n instruções\n" +
        "  t TECLA           aperta uma tecla no teclado simulado\n" +
        "  irq               o temporizador pede uma interrupção agora\n" +
        "  cache             detalhes da cache\n" +
        "  reset             recarrega o programa e zera tudo\n" +
        "  q                 sai";

    public Depurador(Func<Computador> criar)
    {
        _criar = criar;
        _c = criar();
        _c.Cpu.Rastrear = true;
    }

    /// <summary>Executa um comando e devolve a resposta (que também fica em Mensagem).</summary>
    public string Executar(string linha)
    {
        try
        {
            Mensagem = Interpretar(linha.Trim());
        }
        catch (Exception e) when (e is SimuladorException or FormatException or ArgumentException)
        {
            Mensagem = "ERRO: " + e.Message;
        }
        return Mensagem;
    }

    private string Interpretar(string linha)
    {
        string[] partes = linha.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string cmd = partes.Length == 0 ? "p" : partes[0].ToLowerInvariant();
        string resto = partes.Length > 1 ? partes[1] : "";
        string[] args = resto.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        switch (cmd)
        {
            case "p":
                return Andar(args.Length > 0 ? (int)Valor(args[0]) : 1);
            case "c":
                return Continuar();
            case "b":
                if (args.Length == 0)
                    return _pontosDeParada.Count == 0 ? "Nenhum ponto de parada." : "Pontos de parada: " + string.Join(", ", _pontosDeParada.Select(p => $"0x{p:X5}"));
                {
                    int e = EnderecoDe(args[0]);
                    return _pontosDeParada.Remove(e) ? $"Ponto de parada em 0x{e:X5} removido." : Adicionar(e);
                }
            case "r":
                Exigir(args, 2);
                {
                    int reg = Registrador(args[0]);
                    int v = (int)Valor(args[1]);
                    _c.Cpu.DefinirRegistrador(reg, v);
                    return reg == 0 ? "x0 vale sempre zero: nada mudou." : $"x{reg} ({Cpu.Nomes[reg]}) = 0x{v:X8} ({v})";
                }
            case "pc":
                Exigir(args, 1);
                _c.Cpu.DefinirPc(EnderecoDe(args[0]));
                return $"PC = 0x{_c.Cpu.Pc:X5}" + (_c.Cpu is CpuPipeline ? " (pipeline esvaziado)" : "");
            case "m":
                Exigir(args, 1);
                return Memoria(EnderecoDe(args[0]), args.Length > 1 ? (int)Valor(args[1]) : 8);
            case "w":
                Exigir(args, 2);
                {
                    int e = EnderecoDe(args[0]);
                    int v = (int)Valor(args[1]);
                    _c.EscreverMemoria(e, v);
                    return $"Memória[0x{e:X5}] = 0x{v:X8}";
                }
            case "a":
                {
                    string[] p = resto.Split(' ', 2, StringSplitOptions.TrimEntries);
                    if (p.Length < 2) throw new ArgumentException("use: a ENDEREÇO INSTRUÇÃO");
                    int e = EnderecoDe(p[0]);
                    int codigo = MontadorDeTexto.Montar(p[1]);
                    _c.EscreverMemoria(e, codigo);
                    return $"0x{e:X5}: {codigo:X8}  {Desmontador.Desmontar(codigo, e)}" +
                           (_c.Cpu is CpuPipeline ? "\n(se essa instrução já foi buscada pelo pipeline, a versão antiga ainda passa)" : "");
                }
            case "d":
                {
                    int e = args.Length > 0 ? EnderecoDe(args[0]) : _c.Cpu.Pc;
                    int n = args.Length > 1 ? (int)Valor(args[1]) : 10;
                    var sb = new StringBuilder();
                    for (int k = 0; k < n; k++, e += 4)
                    {
                        int codigo = _c.LerMemoria(e);
                        sb.Append($"0x{e:X5}: {codigo:X8}  {Desmontador.Desmontar(codigo, e)}\n");
                    }
                    return sb.ToString().TrimEnd();
                }
            case "t":
                Exigir(args, 1);
                _c.Teclado.Pressionar(args[0][0]);
                return $"Tecla '{args[0][0]}' apertada" +
                       (char.ToLowerInvariant(args[0][0]) == char.ToLowerInvariant(_c.Teclado.TeclaDeInterrupcao) ? ": pediu interrupção." : ": guardada no registrador do teclado (sem interrupção).");
            case "irq":
                _c.Barramento.PedirInterrupcao(Bus.FonteTemporizador);
                return "Linha IRQ levantada (fonte: temporizador). A CPU confere no fim do próximo ciclo.";
            case "cache":
                return InfoCache(detalhada: true);
            case "reset":
                _c = _criar();
                _c.Cpu.Rastrear = true;
                return "Programa recarregado.";
            case "q":
            case "sair":
                Sair = true;
                return "Até mais.";
            case "?":
            case "ajuda":
                return Ajuda;
            default:
                return $"Comando desconhecido: {cmd}. Digite ? para ver os comandos.";
        }
    }

    private string Adicionar(int e)
    {
        _pontosDeParada.Add(e);
        return $"Ponto de parada em 0x{e:X5}.";
    }

    private string Andar(int n)
    {
        if (_c.Cpu.Parada) return "O programa já terminou. Use reset para recomeçar.";
        string ultima = "";
        for (int k = 0; k < n && !_c.Cpu.Parada; k++)
        {
            _c.Passo();
            ultima = _c.Cpu.UltimaDescricao;
        }
        return n == 1 ? ultima : $"{n} ciclos. Último: {ultima}";
    }

    private string Continuar()
    {
        if (_c.Cpu.Parada) return "O programa já terminou. Use reset para recomeçar.";
        _c.Cpu.Rastrear = false; // rodar sem montar texto é bem mais rápido
        long inicio = _c.Cpu.Ciclos;
        try
        {
            _c.Passo(); // sai do ponto de parada atual
            while (!_c.Cpu.Parada && _c.Cpu.Ciclos - inicio < LimiteContinuar)
            {
                if (_pontosDeParada.Contains(_c.Cpu.Pc))
                    return $"Parou no ponto de parada 0x{_c.Cpu.Pc:X5} depois de {_c.Cpu.Ciclos - inicio} ciclos.";
                _c.Passo();
            }
        }
        finally
        {
            _c.Cpu.Rastrear = true;
        }
        if (_c.Cpu.Parada)
        {
            _c.Mmu?.Esvaziar();
            return $"Programa terminou (ebreak) depois de {_c.Cpu.Ciclos - inicio} ciclos.";
        }
        return $"Parou depois de {LimiteContinuar} ciclos sem chegar ao fim. Digite c de novo para continuar.";
    }

    private string Memoria(int inicio, int n)
    {
        var sb = new StringBuilder();
        for (int k = 0; k < n; k++)
        {
            int e = inicio + 4 * k;
            if (k % 4 == 0) sb.Append(k == 0 ? "" : "\n").Append($"0x{e:X5}:");
            sb.Append($" {_c.LerMemoria(e):X8}");
        }
        return sb.ToString();
    }

    private string InfoCache(bool detalhada)
    {
        if (_c.Mmu is not { } m) return "Sem cache (rode com --cache para ligar).";
        string resumo = $"Cache: {m.Acessos} acessos, {m.Acertos} acertos ({m.TaxaDeAcerto:P1}), {m.Falhas} falhas";
        if (!detalhada) return resumo;
        int validas = m.Cache.Todas.Count(l => l.Valida), sujas = m.Cache.Todas.Count(l => l.Suja);
        return $"{m.Configuracao.Descricao}\n{resumo}\n" +
               $"Buscas de instrução: {m.AcertosBusca} acertos, {m.FalhasBusca} falhas\n" +
               $"Substituições: {m.Substituicoes}, escritas de volta: {m.EscritasDeVolta}, acessos sem cache (VRAM/E/S): {m.AcessosSemCache}\n" +
               $"Linhas válidas: {validas} de {m.Configuracao.Linhas}, sujas: {sujas}";
    }

    // ---------- painel ----------

    /// <summary>O painel inteiro, pronto para imprimir (cerca de 100 colunas por 36 linhas).</summary>
    public string Painel()
    {
        var cpu = _c.Cpu;
        var sb = new StringBuilder();
        string titulo = $"SIMULADOR RISC-V  |  {_c.Configuracao.NomeCurto}  |  ciclo {cpu.Ciclos}  |  instruções {cpu.InstrucoesExecutadas}  |  PC 0x{cpu.Pc:X5}";
        if (cpu.Parada) titulo += "  |  TERMINOU";
        sb.AppendLine(titulo);
        sb.AppendLine(new string('=', Math.Max(100, titulo.Length)));

        // Registradores (esquerda) e programa + pipeline (direita)
        var esquerda = new List<string> { "REGISTRADORES" };
        for (int r = 0; r < 16; r++)
            esquerda.Add($"{Reg(r)}  {Reg(r + 16)}");

        var direita = new List<string> { "PROGRAMA" };
        direita.AddRange(Programa());
        if (cpu is CpuPipeline p)
        {
            direita.Add("");
            direita.Add($"PIPELINE  (CPI {p.Cpi:F2}, bolhas {p.BolhasLoadUse}, desvios tomados {p.DesviosTomados})");
            foreach (var (estagio, etapa) in p.Estagios)
                direita.Add(estagio == "IF"
                    ? $"  IF   0x{etapa.Pc:X5}  {(etapa.Valida ? "busca" : "(parado)")}"
                    : $"  {estagio,-4} {(etapa.Valida ? $"0x{etapa.Pc:X5}  {etapa.Texto}" : "--")}");
        }
        Juntar(sb, esquerda, direita, 46);
        sb.AppendLine();

        // Tela (esquerda) e estado dos dispositivos (direita)
        var tela = new List<string> { "TELA (VRAM 0x80000)", "+" + new string('-', Video.Colunas) + "+" };
        tela.AddRange(_c.Video.Renderizar().Split('\n').Select(l => "|" + l + "|"));
        tela.Add("+" + new string('-', Video.Colunas) + "+");

        var estado = new List<string>
        {
            "INTERRUPÇÕES",
            $"  linha IRQ: {(_c.Barramento.Irq ? "levantada" : "baixa")}   causas: {Causas()}",
            $"  atendidas: {cpu.InterrupcoesAtendidas}   tratando agora: {(cpu.TratandoInterrupcao ? $"sim (volta para 0x{cpu.Epc:X5})" : "não")}",
            $"  temporizador: {(_c.IntervaloInterrupcao > 0 ? $"a cada {_c.IntervaloInterrupcao} instruções" : "desligado")}",
            "TECLADO (0x9FC10)",
            $"  tecla de interrupção: '{_c.Teclado.TeclaDeInterrupcao}'   última: {(_c.Teclado.UltimaTecla == 0 ? "nenhuma" : $"'{(char)_c.Teclado.UltimaTecla}'")}",
            "MEMÓRIA",
            $"  barramento: {_c.Barramento.Leituras} leituras, {_c.Barramento.Escritas} escritas",
            "  " + InfoCache(detalhada: false),
            "PONTOS DE PARADA",
            "  " + (_pontosDeParada.Count == 0 ? "nenhum" : string.Join(" ", _pontosDeParada.Select(e => $"0x{e:X5}"))),
        };
        Juntar(sb, tela, estado, 46);
        sb.AppendLine(new string('-', 100));
        sb.AppendLine(Mensagem);
        sb.Append("[Enter] passo  [p n] n passos  [c] continuar  [b END] parada  [r REG V]  [m END]  [w END V]  [a END INSTR]  [t TECLA]  [irq]  [?]  [q]");
        return sb.ToString();
    }

    private string Reg(int r) => $"{$"x{r}",-3} {Cpu.Nomes[r],-4} {_c.Cpu[r]:X8}";

    private string Causas()
    {
        int c = _c.Barramento.Causas;
        if (c == 0) return "nenhuma";
        var nomes = new List<string>();
        if ((c & Bus.FonteTemporizador) != 0) nomes.Add("temporizador");
        if ((c & Bus.FonteTeclado) != 0) nomes.Add("teclado");
        return string.Join(" + ", nomes);
    }

    /// <summary>Instruções em volta do PC, com marcas de PC, ponto de parada e estágio do pipeline.</summary>
    private IEnumerable<string> Programa()
    {
        var marcas = new Dictionary<int, string>();
        if (_c.Cpu is CpuPipeline p)
        {
            foreach (var (estagio, etapa) in p.Estagios)
                if (etapa.Valida)
                    marcas[etapa.Pc] = marcas.TryGetValue(etapa.Pc, out var m) ? m + "," + estagio : estagio;
        }
        int pc = _c.Cpu.Pc;
        int inicio = Math.Max(0, pc - 4 * 4);
        for (int e = inicio; e < inicio + 4 * 12; e += 4)
        {
            if (e > Memory.EsFim - 3) break;
            int codigo = _c.LerMemoria(e);
            string marca = marcas.TryGetValue(e, out var m) ? $"[{m}]" : e == pc ? ">" : "";
            string parada = _pontosDeParada.Contains(e) ? "*" : " ";
            yield return $"{marca,-9}{parada}0x{e:X5}  {codigo:X8}  {Desmontador.Desmontar(codigo)}";
        }
    }

    private static void Juntar(StringBuilder sb, List<string> esquerda, List<string> direita, int largura)
    {
        int n = Math.Max(esquerda.Count, direita.Count);
        for (int i = 0; i < n; i++)
        {
            string a = i < esquerda.Count ? esquerda[i] : "";
            string b = i < direita.Count ? direita[i] : "";
            sb.AppendLine(a.PadRight(largura) + b);
        }
    }

    // ---------- leitura de números e registradores ----------

    private static void Exigir(string[] args, int n)
    {
        if (args.Length < n) throw new ArgumentException($"faltam valores ({n} esperado(s)). Digite ? para ver os comandos.");
    }

    /// <summary>Endereço em hexadecimal, com ou sem 0x.</summary>
    public static int EnderecoDe(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out int e) || e < 0 || e > Memory.EsFim)
            throw new FormatException($"endereço inválido: {s}");
        return e;
    }

    /// <summary>Valor em decimal (pode ser negativo) ou hexadecimal com 0x.</summary>
    public static long Valor(string s)
    {
        if (!MontadorDeTexto.TentarNumero(s, out long v) || v < int.MinValue || v > uint.MaxValue)
            throw new FormatException($"valor inválido: {s}");
        return v; // 0xFFFFFFFF vira -1 quando convertido para int
    }

    private static int Registrador(string s)
    {
        s = s.Trim().ToLowerInvariant();
        int i = Array.IndexOf(Cpu.Nomes, s);
        if (i >= 0) return i;
        if (s.StartsWith('x') && int.TryParse(s[1..], out int n) && n is >= 0 and < 32) return n;
        throw new FormatException($"registrador inválido: {s}");
    }
}
