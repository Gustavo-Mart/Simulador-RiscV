namespace Simulador.Core;

public enum PoliticaSubstituicao
{
    /// <summary>Menos recentemente usada: sai a linha que está há mais tempo sem acesso.</summary>
    Lru,
    /// <summary>Primeira a entrar, primeira a sair: sai a linha que chegou primeiro.</summary>
    Fifo
}

/// <summary>
/// Configuração da cache. Vias = quantas linhas cada conjunto tem:
/// 1 = mapeamento direto; igual a Linhas = totalmente associativa; entre os dois = associativa por conjunto.
/// </summary>
public sealed record ConfiguracaoCache(
    int Linhas = 256,
    int BytesPorBloco = 16,
    int Vias = 1,
    PoliticaSubstituicao Politica = PoliticaSubstituicao.Lru)
{
    public int Conjuntos => Linhas / Vias;

    public string Mapeamento =>
        Vias == 1 ? "mapeamento direto"
        : Vias == Linhas ? "totalmente associativa"
        : $"associativa por conjunto, {Vias} vias";

    public string Descricao =>
        $"{Linhas} linhas de {BytesPorBloco} bytes, {Mapeamento}" + (Vias > 1 ? $", {Politica.ToString().ToUpper()}" : "");

    public string NomeCurto =>
        (Vias == 1 ? "direta" : Vias == Linhas ? "associativa" : $"{Vias} vias")
        + (Vias > 1 ? " " + Politica.ToString().ToUpper() : "")
        + (Linhas != 256 || BytesPorBloco != 16 ? $" ({Linhas}x{BytesPorBloco} B)" : "");

    public static ConfiguracaoCache Direta => new();
    public static ConfiguracaoCache QuatroVias => new(Vias: 4);
    public static ConfiguracaoCache Associativa => new(Vias: 256);

    public void Validar()
    {
        static bool potencia(int n) => n > 0 && (n & (n - 1)) == 0;
        if (!potencia(Linhas) || !potencia(BytesPorBloco) || !potencia(Vias))
            throw new ArgumentException("Linhas, bytes por bloco e vias precisam ser potências de 2");
        if (BytesPorBloco < 4) throw new ArgumentException("O bloco precisa ter pelo menos 4 bytes (uma palavra)");
        if (Vias > Linhas) throw new ArgumentException("Não pode haver mais vias do que linhas");
    }
}

/// <summary>Uma linha da cache: um bloco copiado da memória e as informações de controle.</summary>
public sealed class LinhaCache(int bytesPorBloco)
{
    public bool Valida;
    /// <summary>Foi alterada na cache e ainda não voltou para a memória (write-back).</summary>
    public bool Suja;
    public int Tag;
    public readonly byte[] Dados = new byte[bytesPorBloco];
    /// <summary>Último acesso (para o LRU).</summary>
    public long UltimoUso;
    /// <summary>Quando o bloco entrou (para o FIFO).</summary>
    public long Chegada;
}

/// <summary>A memória cache em si: 256 linhas organizadas em conjuntos. Quem decide o que entra e sai é a MMU.</summary>
public sealed class Cache
{
    public ConfiguracaoCache Configuracao { get; }
    /// <summary>[conjunto][via]</summary>
    public LinhaCache[][] Conjuntos { get; }

    public Cache(ConfiguracaoCache configuracao)
    {
        configuracao.Validar();
        Configuracao = configuracao;
        Conjuntos = new LinhaCache[configuracao.Conjuntos][];
        for (int c = 0; c < Conjuntos.Length; c++)
        {
            Conjuntos[c] = new LinhaCache[configuracao.Vias];
            for (int v = 0; v < configuracao.Vias; v++) Conjuntos[c][v] = new LinhaCache(configuracao.BytesPorBloco);
        }
    }

    public IEnumerable<LinhaCache> Todas => Conjuntos.SelectMany(c => c);
}

/// <summary>
/// MMU, o módulo de controle de memória pedido no enunciado: fica entre a CPU e o barramento,
/// procura cada acesso na cache e, numa falha, escolhe a linha que sai (política de substituição),
/// devolve à memória o que estava sujo e traz o bloco novo pelo barramento.
///
/// Escrita: write-back com write-allocate (a escrita fica na cache e só vai para a memória
/// quando a linha sai ou quando Esvaziar() é chamado).
/// VRAM e E/S não passam pela cache: a tela e os dispositivos precisam ver cada escrita na hora.
/// </summary>
public sealed class Mmu : IPortaMemoria
{
    private readonly Bus _bus;
    private readonly int _deslocamentoBloco;   // log2(bytes por bloco)
    private readonly int _mascaraConjunto;      // conjuntos - 1
    private readonly int _bitsConjunto;         // log2(conjuntos)
    private long _relogio;

    public Cache Cache { get; }
    public ConfiguracaoCache Configuracao => Cache.Configuracao;

    public long Acessos => Acertos + Falhas;
    public long Acertos { get; private set; }
    public long Falhas { get; private set; }
    public long AcertosBusca { get; private set; }
    public long FalhasBusca { get; private set; }
    /// <summary>Linhas válidas que precisaram sair para dar lugar a outro bloco.</summary>
    public long Substituicoes { get; private set; }
    /// <summary>Blocos sujos que voltaram para a memória.</summary>
    public long EscritasDeVolta { get; private set; }
    /// <summary>Acessos à VRAM e à E/S, que vão direto ao barramento.</summary>
    public long AcessosSemCache { get; private set; }

    public double TaxaDeAcerto => Acessos == 0 ? 0 : (double)Acertos / Acessos;

    public Mmu(Bus bus, ConfiguracaoCache configuracao)
    {
        _bus = bus;
        Cache = new Cache(configuracao);
        _deslocamentoBloco = Log2(configuracao.BytesPorBloco);
        _bitsConjunto = Log2(configuracao.Conjuntos);
        _mascaraConjunto = configuracao.Conjuntos - 1;
    }

    /// <summary>A cache só guarda a RAM. VRAM, área reservada e E/S vão direto ao barramento.</summary>
    public static bool Cacheavel(int endereco) => endereco >= Memory.RamInicio && endereco <= Memory.RamFim;

    public int BuscarInstrucao(int endereco) => LerInterno(endereco, 4, busca: true);

    public int Ler(int endereco, int tamanho) => LerInterno(endereco, tamanho, busca: false);

    private int LerInterno(int endereco, int tamanho, bool busca)
    {
        if (!Cacheavel(endereco))
        {
            AcessosSemCache++;
            return _bus.Ler(endereco, tamanho);
        }
        Memory.VerificarAcesso(endereco, tamanho);
        LinhaCache linha = Localizar(endereco, busca);
        int pos = endereco & (Configuracao.BytesPorBloco - 1);
        int valor = 0;
        for (int k = tamanho - 1; k >= 0; k--) valor = (valor << 8) | linha.Dados[pos + k]; // little-endian
        return valor;
    }

    public void Escrever(int endereco, int valor, int tamanho)
    {
        if (!Cacheavel(endereco))
        {
            AcessosSemCache++;
            _bus.Escrever(endereco, valor, tamanho);
            return;
        }
        Memory.VerificarAcesso(endereco, tamanho);
        LinhaCache linha = Localizar(endereco, busca: false);
        int pos = endereco & (Configuracao.BytesPorBloco - 1);
        for (int k = 0; k < tamanho; k++) linha.Dados[pos + k] = (byte)(valor >>> 8 * k);
        linha.Suja = true;
    }

    /// <summary>Divide o endereço em tag | conjunto | deslocamento.</summary>
    public (int tag, int conjunto, int deslocamento) Dividir(int endereco)
    {
        int bloco = endereco >>> _deslocamentoBloco;
        return (bloco >>> _bitsConjunto, bloco & _mascaraConjunto, endereco & (Configuracao.BytesPorBloco - 1));
    }

    /// <summary>Acha a linha do endereço. Numa falha, escolhe a vítima, devolve se estiver suja e traz o bloco.</summary>
    private LinhaCache Localizar(int endereco, bool busca)
    {
        var (tag, conjunto, _) = Dividir(endereco);
        LinhaCache[] vias = Cache.Conjuntos[conjunto];
        _relogio++;

        foreach (var l in vias)
            if (l.Valida && l.Tag == tag)
            {
                Acertos++;
                if (busca) AcertosBusca++;
                l.UltimoUso = _relogio;
                return l;
            }

        Falhas++;
        if (busca) FalhasBusca++;
        LinhaCache vitima = EscolherVitima(vias);
        if (vitima.Valida)
        {
            Substituicoes++;
            if (vitima.Suja) EscreverDeVolta(vitima, conjunto);
        }

        int inicio = (endereco >>> _deslocamentoBloco) << _deslocamentoBloco;
        for (int k = 0; k < Configuracao.BytesPorBloco; k += 4)
        {
            int palavra = _bus.Ler(inicio + k, 4); // o bloco vem pelo barramento, palavra por palavra
            for (int j = 0; j < 4; j++) vitima.Dados[k + j] = (byte)(palavra >>> 8 * j);
        }
        vitima.Valida = true;
        vitima.Suja = false;
        vitima.Tag = tag;
        vitima.Chegada = vitima.UltimoUso = _relogio;
        return vitima;
    }

    /// <summary>Política de substituição: primeiro uma linha vazia; se não houver, LRU ou FIFO.</summary>
    private LinhaCache EscolherVitima(LinhaCache[] vias)
    {
        LinhaCache escolhida = vias[0];
        foreach (var l in vias)
        {
            if (!l.Valida) return l;
            long criterio = Configuracao.Politica == PoliticaSubstituicao.Lru ? l.UltimoUso : l.Chegada;
            long atual = Configuracao.Politica == PoliticaSubstituicao.Lru ? escolhida.UltimoUso : escolhida.Chegada;
            if (criterio < atual) escolhida = l;
        }
        return escolhida;
    }

    private void EscreverDeVolta(LinhaCache linha, int conjunto)
    {
        int inicio = ((linha.Tag << _bitsConjunto) | conjunto) << _deslocamentoBloco;
        for (int k = 0; k < Configuracao.BytesPorBloco; k += 4)
        {
            int palavra = linha.Dados[k] | linha.Dados[k + 1] << 8 | linha.Dados[k + 2] << 16 | linha.Dados[k + 3] << 24;
            _bus.Escrever(inicio + k, palavra, 4);
        }
        linha.Suja = false;
        EscritasDeVolta++;
    }

    /// <summary>
    /// Lê uma palavra do jeito que o programa veria, sem contar acesso nem trazer bloco:
    /// se o bloco está na cache, vem de lá (pode estar mais novo que a memória).
    /// </summary>
    public bool TentarEspiar(int endereco, out int palavra)
    {
        palavra = 0;
        if (!Cacheavel(endereco)) return false;
        var (tag, conjunto, pos) = Dividir(endereco);
        foreach (var l in Cache.Conjuntos[conjunto])
            if (l.Valida && l.Tag == tag)
            {
                palavra = l.Dados[pos] | l.Dados[pos + 1] << 8 | l.Dados[pos + 2] << 16 | l.Dados[pos + 3] << 24;
                return true;
            }
        return false;
    }

    /// <summary>Devolve à memória todas as linhas sujas (no fim do programa, ou antes de mexer na memória por fora).</summary>
    public void Esvaziar()
    {
        for (int c = 0; c < Cache.Conjuntos.Length; c++)
            foreach (var l in Cache.Conjuntos[c])
                if (l.Valida && l.Suja) EscreverDeVolta(l, c);
    }

    /// <summary>Esvazia e marca todas as linhas como inválidas (a próxima leitura vem da memória).</summary>
    public void Invalidar()
    {
        Esvaziar();
        foreach (var l in Cache.Todas) l.Valida = false;
    }

    private static int Log2(int n) => System.Numerics.BitOperations.Log2((uint)n);
}
