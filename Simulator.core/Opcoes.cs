namespace Simulador.Core;

/// <summary>Opções da linha de comando do aplicativo (ficam aqui para os testes conferirem a leitura).</summary>
public sealed class Opcoes
{
    public string? Arquivo { get; private set; }
    public bool Demo { get; private set; }
    public bool ProgramaTeclado { get; private set; }
    public bool Passo { get; private set; }
    public int? Video { get; private set; }
    public int? Irq { get; private set; }
    public long? Limite { get; private set; }
    public bool Pipeline { get; private set; }
    public bool Previsao { get; private set; }
    public ConfiguracaoCache? Cache { get; private set; }
    public char Tecla { get; private set; } = 'i';
    public List<(long instrucao, char tecla)> Teclas { get; } = new();
    public bool Interativo { get; private set; }
    public bool Bench { get; private set; }
    public bool Comparar { get; private set; }
    public bool TelaFixa { get; private set; }
    public bool Ajuda { get; private set; }

    public bool ProgramaDeTeste => Arquivo is null && !Demo && !ProgramaTeclado;

    public ConfiguracaoComputador Configuracao => new() { Pipeline = Pipeline, PrevisaoDeDesvio = Previsao, Cache = Cache, TeclaDeInterrupcao = Tecla };

    public const string TextoAjuda =
        "Uso: Simulador [programa.hex | --demo | --teclado] [opções]\n" +
        "\n" +
        "Programa (padrão: o programa de teste em C):\n" +
        "  programa.hex        carrega um programa (uma palavra hexadecimal por linha)\n" +
        "  --demo              programa de demonstração montado à mão\n" +
        "  --teclado           demonstração da interrupção de teclado (aperte i; q sai)\n" +
        "\n" +
        "Execução:\n" +
        "  --passo             mostra cada ciclo executado\n" +
        "  --video=N           confere a tela a cada N ciclos (0 desliga)\n" +
        "  --irq=N             o temporizador pede interrupção a cada N instruções (0 desliga)\n" +
        "  --limite=N          para depois de N ciclos\n" +
        "  --tela-fixa         redesenha a tela sempre no mesmo lugar do terminal\n" +
        "\n" +
        "Hardware (extras):\n" +
        "  --pipeline          processador pipeline de 5 estágios (padrão: ciclo único)\n" +
        "  --previsao          pipeline com previsão de desvio (tabela de destinos + contador de 2 bits)\n" +
        "  --cache[=TIPO]      liga a cache de 256 linhas; TIPO: direta, 2vias, 4vias (padrão), 8vias, associativa\n" +
        "  --substituicao=P    política da cache: lru (padrão) ou fifo\n" +
        "  --bloco=N           bytes por linha da cache (padrão 16)\n" +
        "  --linhas=N          linhas da cache (padrão 256)\n" +
        "  --tecla=C           tecla que pede interrupção (padrão i)\n" +
        "  --teclas=C@N,...    aperta a tecla C quando o programa completar N instruções\n" +
        "\n" +
        "Modos:\n" +
        "  --interativo        painel com passo a passo, pontos de parada e edição de memória\n" +
        "  --bench             mede o tempo de execução (sem tela)\n" +
        "  --comparar          roda o programa em várias configurações e mostra uma tabela\n" +
        "  --ajuda             mostra este texto";

    /// <summary>Lê os argumentos. Lança ArgumentException com a mensagem para o usuário.</summary>
    public static Opcoes Ler(string[] args)
    {
        var o = new Opcoes();
        int vias = 4, bloco = 16, linhas = 256;
        var politica = PoliticaSubstituicao.Lru;
        bool cache = false, associativa = false;

        foreach (string arg in args)
        {
            string nome = arg, valor = "";
            int igual = arg.IndexOf('=');
            if (arg.StartsWith("--") && igual > 0)
            {
                nome = arg[..igual];
                valor = arg[(igual + 1)..];
            }

            switch (nome)
            {
                case "--passo": o.Passo = true; break;
                case "--demo": o.Demo = true; break;
                case "--teclado": o.ProgramaTeclado = true; break;
                case "--pipeline": o.Pipeline = true; break;
                case "--previsao": o.Previsao = o.Pipeline = true; break;
                case "--interativo": o.Interativo = true; break;
                case "--bench": o.Bench = true; break;
                case "--comparar": o.Comparar = true; break;
                case "--tela-fixa": o.TelaFixa = true; break;
                case "--ajuda" or "-h" or "--help": o.Ajuda = true; break;
                case "--video": o.Video = Inteiro(arg, valor, 0); break;
                case "--irq": o.Irq = Inteiro(arg, valor, 0); break;
                case "--limite": o.Limite = Inteiro(arg, valor, 1); break;
                case "--bloco": bloco = Inteiro(arg, valor, 4); cache = true; break;
                case "--linhas": linhas = Inteiro(arg, valor, 1); cache = true; break;
                case "--tecla":
                    if (valor.Length != 1) throw new ArgumentException($"Use --tecla=C com um caractere só: {arg}");
                    o.Tecla = valor[0];
                    break;
                case "--teclas":
                    foreach (string item in valor.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        int arroba = item.IndexOf('@');
                        if (arroba != 1 || !long.TryParse(item[2..], out long quando) || quando < 0)
                            throw new ArgumentException($"Use --teclas=C@N,... (ex.: --teclas=i@5000,q@20000): {item}");
                        o.Teclas.Add((quando, item[0]));
                    }
                    break;
                case "--substituicao":
                    politica = valor.ToLowerInvariant() switch
                    {
                        "lru" => PoliticaSubstituicao.Lru,
                        "fifo" => PoliticaSubstituicao.Fifo,
                        _ => throw new ArgumentException($"Política desconhecida: {valor} (use lru ou fifo)")
                    };
                    cache = true;
                    break;
                case "--cache":
                    cache = true;
                    switch (valor.ToLowerInvariant())
                    {
                        case "" or "4vias" or "conjunto": vias = 4; break;
                        case "direta" or "1via": vias = 1; break;
                        case "2vias": vias = 2; break;
                        case "8vias": vias = 8; break;
                        case "associativa" or "total": associativa = true; break;
                        default: throw new ArgumentException($"Tipo de cache desconhecido: {valor} (direta, 2vias, 4vias, 8vias, associativa)");
                    }
                    break;
                default:
                    if (arg.StartsWith("--")) throw new ArgumentException($"Opção desconhecida ou valor inválido: {arg}");
                    o.Arquivo = arg;
                    break;
            }
        }

        if (cache)
        {
            var c = new ConfiguracaoCache(linhas, bloco, associativa ? linhas : Math.Min(vias, linhas), politica);
            c.Validar();
            o.Cache = c;
        }
        int programas = (o.Arquivo is null ? 0 : 1) + (o.Demo ? 1 : 0) + (o.ProgramaTeclado ? 1 : 0);
        if (programas > 1) throw new ArgumentException("Escolha um programa só: arquivo .hex, --demo ou --teclado");
        if (o.Interativo && (o.Bench || o.Comparar)) throw new ArgumentException("--interativo não combina com --bench ou --comparar");
        return o;
    }

    private static int Inteiro(string arg, string valor, int minimo)
    {
        if (!int.TryParse(valor, out int n) || n < minimo)
            throw new ArgumentException($"Valor inválido em {arg} (precisa ser um número inteiro maior ou igual a {minimo})");
        return n;
    }
}
