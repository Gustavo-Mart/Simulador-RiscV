namespace Simulador.Core;

/// <summary>
/// Por onde a CPU lê e escreve. Sem cache, quem atende é o próprio barramento;
/// com cache, é a MMU, que fica entre a CPU e o barramento.
/// </summary>
public interface IPortaMemoria
{
    /// <summary>Busca de instrução (4 bytes). Separada para a cache contar buscas e dados à parte.</summary>
    int BuscarInstrucao(int endereco);
    /// <summary>Lê 1, 2 ou 4 bytes. Para 1 e 2 bytes o valor volta sem sinal.</summary>
    int Ler(int endereco, int tamanho);
    /// <summary>Escreve os 1, 2 ou 4 bytes de baixo de valor.</summary>
    void Escrever(int endereco, int valor, int tamanho);
}

/// <summary>
/// Dispositivo de E/S mapeado em memória: atende uma faixa de endereços dentro da área de E/S
/// (0x9FC00 a 0x9FFFF). O barramento manda para ele as leituras e escritas dessa faixa.
/// </summary>
public interface IDispositivo
{
    string Nome { get; }
    int Inicio { get; }
    int Fim { get; }
    int Ler(int endereco, int tamanho);
    void Escrever(int endereco, int valor, int tamanho);
}

/// <summary>
/// Barramento: endereços (32 bits), dados (32 bits) e controle (leitura/escrita + IRQ).
/// A CPU só acessa a memória passando por aqui. Endereços da área de E/S que pertencem
/// a um dispositivo vão para o dispositivo; o resto vai para a memória.
/// </summary>
public class Bus(Memory memoria) : IPortaMemoria
{
    public enum Controle { Nenhum, Leitura, Escrita }

    // Fontes de interrupção: cada uma é um bit do registrador de causa.
    public const int FonteTemporizador = 1 << 0;
    public const int FonteTeclado = 1 << 1;

    /// <summary>
    /// Registrador de causa da interrupção, no primeiro endereço da área de E/S.
    /// Leitura: quais fontes pediram interrupção (um bit por fonte).
    /// Escrita: cada bit 1 apaga a fonte correspondente ("escreva 1 para limpar").
    /// </summary>
    public const int EnderecoCausa = Memory.EsInicio; // 0x9FC00

    public Memory Memoria { get; } = memoria;

    public int Enderecos { get; private set; }
    public int Dados { get; private set; }
    public Controle SinalControle { get; private set; } = Controle.Nenhum;

    /// <summary>Linha de pedido de interrupção.</summary>
    public bool Irq { get; private set; }

    /// <summary>Fontes que pediram interrupção e ainda não foram apagadas pelo programa.</summary>
    public int Causas { get; private set; }

    public long Leituras { get; private set; }
    public long Escritas { get; private set; }

    private readonly List<IDispositivo> _dispositivos = new();
    public IReadOnlyList<IDispositivo> Dispositivos => _dispositivos;

    /// <summary>Liga um dispositivo numa faixa livre da área de E/S.</summary>
    public void Conectar(IDispositivo dispositivo)
    {
        if (dispositivo.Inicio < Memory.EsInicio || dispositivo.Fim > Memory.EsFim || dispositivo.Inicio > dispositivo.Fim)
            throw new ArgumentException($"{dispositivo.Nome}: a faixa precisa ficar dentro da área de E/S");
        bool sobrepoe(int ini, int fim) => dispositivo.Inicio <= fim && ini <= dispositivo.Fim;
        if (sobrepoe(EnderecoCausa, EnderecoCausa + 3) || _dispositivos.Any(d => sobrepoe(d.Inicio, d.Fim)))
            throw new ArgumentException($"{dispositivo.Nome}: a faixa já está em uso");
        _dispositivos.Add(dispositivo);
    }

    /// <summary>Busca de instrução: uma leitura de 4 bytes.</summary>
    public int BuscarInstrucao(int endereco) => Ler(endereco, 4);

    /// <summary>Lê uma palavra (4 bytes).</summary>
    public int Ler(int endereco) => Ler(endereco, 4);

    /// <summary>Lê 1, 2 ou 4 bytes. Para 1 e 2 bytes o valor volta sem sinal (a CPU estende se precisar).</summary>
    public int Ler(int endereco, int tamanho)
    {
        Enderecos = endereco;
        SinalControle = Controle.Leitura;
        Dados = endereco >= Memory.EsInicio && endereco <= Memory.EsFim
            ? LerEs(endereco, tamanho)
            : tamanho switch
            {
                4 => Memoria.LerPalavra(endereco),
                2 => Memoria.LerMeiaPalavra(endereco),
                1 => Memoria.LerByte(endereco),
                _ => throw new ArgumentOutOfRangeException(nameof(tamanho))
            };
        Leituras++;
        return Dados;
    }

    /// <summary>Escreve uma palavra (4 bytes).</summary>
    public void Escrever(int endereco, int valor) => Escrever(endereco, valor, 4);

    /// <summary>Escreve 1, 2 ou 4 bytes (os bytes de baixo de valor).</summary>
    public void Escrever(int endereco, int valor, int tamanho)
    {
        Enderecos = endereco;
        Dados = valor;
        SinalControle = Controle.Escrita;
        if (endereco >= Memory.EsInicio && endereco <= Memory.EsFim)
            EscreverEs(endereco, valor, tamanho);
        else
            switch (tamanho)
            {
                case 4: Memoria.EscreverPalavra(endereco, valor); break;
                case 2: Memoria.EscreverMeiaPalavra(endereco, valor); break;
                case 1: Memoria.EscreverByte(endereco, valor); break;
                default: throw new ArgumentOutOfRangeException(nameof(tamanho));
            }
        Escritas++;
    }

    /// <summary>Um dispositivo levanta a linha de pedido de interrupção e marca a sua fonte.</summary>
    public void PedirInterrupcao(int fonte = FonteTemporizador)
    {
        Causas |= fonte;
        Irq = true;
    }

    /// <summary>
    /// A CPU baixa a linha quando aceita a interrupção. As causas continuam marcadas
    /// até o tratador apagar, para ele saber quem pediu.
    /// </summary>
    public void LimparInterrupcao() => Irq = false;

    // ---- área de E/S ----

    private int LerEs(int endereco, int tamanho)
    {
        Memory.VerificarAcesso(endereco, tamanho);
        if (endereco >= EnderecoCausa && endereco <= EnderecoCausa + 3)
            return Recortar(Causas, endereco - EnderecoCausa, tamanho);
        foreach (var d in _dispositivos)
            if (endereco >= d.Inicio && endereco <= d.Fim)
                return d.Ler(endereco, tamanho);
        return tamanho switch
        {
            4 => Memoria.LerPalavra(endereco),
            2 => Memoria.LerMeiaPalavra(endereco),
            _ => Memoria.LerByte(endereco)
        };
    }

    private void EscreverEs(int endereco, int valor, int tamanho)
    {
        Memory.VerificarAcesso(endereco, tamanho);
        if (endereco >= EnderecoCausa && endereco <= EnderecoCausa + 3)
        {
            int bits = Recortar(valor, 0, tamanho) << 8 * (endereco - EnderecoCausa);
            Causas &= ~bits; // escreva 1 para limpar
            return;
        }
        foreach (var d in _dispositivos)
            if (endereco >= d.Inicio && endereco <= d.Fim)
            {
                d.Escrever(endereco, valor, tamanho);
                return;
            }
        switch (tamanho)
        {
            case 4: Memoria.EscreverPalavra(endereco, valor); break;
            case 2: Memoria.EscreverMeiaPalavra(endereco, valor); break;
            default: Memoria.EscreverByte(endereco, valor); break;
        }
    }

    /// <summary>Pega 1, 2 ou 4 bytes de um registrador de 32 bits, a partir do byte deslocamento.</summary>
    internal static int Recortar(int registrador, int deslocamento, int tamanho)
    {
        int v = registrador >>> 8 * deslocamento;
        return tamanho switch { 1 => v & 0xFF, 2 => v & 0xFFFF, _ => v };
    }
}
