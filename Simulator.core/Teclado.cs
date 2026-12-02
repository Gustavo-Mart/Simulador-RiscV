namespace Simulador.Core;

/// <summary>
/// Teclado mapeado em memória (extra: interrupção externa via teclado).
///
///   0x9FC10  DADO    código ASCII da última tecla (ler apaga o aviso de tecla nova)
///   0x9FC14  STATUS  1 = chegou tecla nova que o programa ainda não leu
///
/// Toda tecla fica guardada em DADO, e o programa pode consultar por E/S programada.
/// Só a tecla de interrupção (padrão: i) levanta a linha IRQ do barramento.
/// </summary>
public class Teclado(Bus bus) : IDispositivo
{
    public const int EnderecoDado = 0x9FC10;
    public const int EnderecoStatus = 0x9FC14;

    public string Nome => "Teclado";
    public int Inicio => EnderecoDado;
    public int Fim => EnderecoStatus + 3;

    /// <summary>A tecla que pede interrupção (maiúscula e minúscula valem igual).</summary>
    public char TeclaDeInterrupcao { get; set; } = 'i';

    public int UltimaTecla { get; private set; }
    public bool TemTeclaNova { get; private set; }
    public long TeclasRecebidas { get; private set; }
    public long InterrupcoesPedidas { get; private set; }

    /// <summary>Uma tecla foi apertada (pelo console, por agendamento ou pelo modo interativo).</summary>
    public void Pressionar(char tecla)
    {
        if (tecla == '\0') return; // setas e outras teclas sem caractere
        UltimaTecla = tecla & 0xFF;
        TemTeclaNova = true;
        TeclasRecebidas++;
        if (char.ToLowerInvariant(tecla) == char.ToLowerInvariant(TeclaDeInterrupcao))
        {
            bus.PedirInterrupcao(Bus.FonteTeclado);
            InterrupcoesPedidas++;
        }
    }

    public int Ler(int endereco, int tamanho)
    {
        if (endereco >= EnderecoStatus)
            return Bus.Recortar(TemTeclaNova ? 1 : 0, endereco - EnderecoStatus, tamanho);
        TemTeclaNova = false; // o programa leu a tecla
        return Bus.Recortar(UltimaTecla, endereco - EnderecoDado, tamanho);
    }

    /// <summary>Escrever no STATUS apaga o aviso de tecla nova; escrever em DADO não faz nada.</summary>
    public void Escrever(int endereco, int valor, int tamanho)
    {
        if (endereco >= EnderecoStatus) TemTeclaNova = false;
    }
}
