using System.Buffers.Binary;

namespace Simulador.Core;

/// <summary>
/// Memória do simulador com o mapa do projeto:
/// 0x00000-0x7FFFF RAM | 0x80000-0x8FFFF VRAM | 0x90000-0x9FBFF reservado | 0x9FC00-0x9FFFF E/S
/// </summary>
public class Memory
{
    public const int RamInicio = 0x00000;
    public const int RamFim = 0x7FFFF;
    public const int VramInicio = 0x80000;
    public const int VramFim = 0x8FFFF;
    public const int ReservadoInicio = 0x90000;
    public const int ReservadoFim = 0x9FBFF;
    public const int EsInicio = 0x9FC00;
    public const int EsFim = 0x9FFFF;
    public const int Tamanho = EsFim + 1; // 0xA0000 bytes = 640 KB

    private readonly byte[] _bytes = new byte[Tamanho];

    public int LerPalavra(int endereco)
    {
        Verificar(endereco, 4);
        return BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(endereco, 4));
    }

    public void EscreverPalavra(int endereco, int valor)
    {
        VerificarEscrita(endereco, 4);
        BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(endereco, 4), valor);
    }

    /// <summary>Lê 2 bytes (meia palavra), sem sinal. O endereço precisa ser par.</summary>
    public int LerMeiaPalavra(int endereco)
    {
        Verificar(endereco, 2);
        return BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(endereco, 2));
    }

    public void EscreverMeiaPalavra(int endereco, int valor)
    {
        VerificarEscrita(endereco, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(endereco, 2), (ushort)valor);
    }

    public byte LerByte(int endereco)
    {
        Verificar(endereco, 1);
        return _bytes[endereco];
    }

    public void EscreverByte(int endereco, int valor)
    {
        VerificarEscrita(endereco, 1);
        _bytes[endereco] = (byte)valor;
    }

    public static string Regiao(int endereco) => endereco switch
    {
        >= RamInicio and <= RamFim => "RAM",
        >= VramInicio and <= VramFim => "VRAM",
        >= ReservadoInicio and <= ReservadoFim => "RESERVADO",
        >= EsInicio and <= EsFim => "E/S",
        _ => "FORA DA MEMÓRIA"
    };

    /// <summary>
    /// A mesma checagem que a memória faz, para quem atende acessos antes dela
    /// (a cache e os dispositivos de E/S): o endereço existe e está alinhado?
    /// </summary>
    public static void VerificarAcesso(int endereco, int tamanho) => Verificar(endereco, tamanho);

    /// <summary>Confere se os bytes existem e se o endereço é múltiplo do tamanho (1, 2 ou 4).</summary>
    private static void Verificar(int endereco, int tamanho)
    {
        if (endereco < 0 || endereco + tamanho - 1 >= Tamanho)
            throw new SimuladorException($"Endereço fora da memória: 0x{endereco:X}");
        if ((endereco & (tamanho - 1)) != 0)
            throw new SimuladorException($"Acesso desalinhado: 0x{endereco:X} (acesso de {tamanho} bytes precisa de endereço múltiplo de {tamanho})");
    }

    private static void VerificarEscrita(int endereco, int tamanho)
    {
        Verificar(endereco, tamanho);
        if (endereco >= ReservadoInicio && endereco <= ReservadoFim)
            throw new SimuladorException($"Escrita na área reservada: 0x{endereco:X5}");
    }
}

public class SimuladorException(string mensagem) : Exception(mensagem);
