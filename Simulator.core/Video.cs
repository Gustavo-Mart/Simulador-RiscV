using System.Text;

namespace Simulador.Core;

/// <summary>
/// Saída de vídeo da E/S programada.
/// O programa RISC-V escreve caracteres ASCII na VRAM com sw (4 caracteres por palavra,
/// o primeiro no byte menos significativo). De tempos em tempos o simulador lê a VRAM
/// e mostra o texto como uma tela de Linhas x Colunas.
/// </summary>
public class Video(Memory memoria, int intervalo)
{
    public const int Colunas = 40;
    public const int Linhas = 10;

    /// <summary>De quantas em quantas instruções a tela é conferida (0 desliga a tela).</summary>
    public int Intervalo { get; } = intervalo;
    public bool Ativo => Intervalo > 0;

    /// <summary>Se true, só devolve a tela quando o conteúdo mudou (para não encher o terminal).</summary>
    public bool SoQuandoMudar { get; init; } = true;

    private string _ultimaTela = "";

    /// <summary>Lê a VRAM e devolve o texto da tela (bytes que não são caracteres viram espaço).</summary>
    public string Renderizar()
    {
        var sb = new StringBuilder();
        for (int linha = 0; linha < Linhas; linha++)
        {
            for (int coluna = 0; coluna < Colunas; coluna++)
            {
                byte ch = memoria.LerByte(Memory.VramInicio + linha * Colunas + coluna);
                sb.Append(ch >= 32 && ch < 127 ? (char)ch : ' ');
            }
            if (linha < Linhas - 1) sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Chamado depois de cada instrução. Devolve a tela com moldura quando for a hora
    /// de atualizar, ou null quando não for.
    /// </summary>
    /// <param name="ignorarIntervalo">true no fim do programa, para mostrar a última tela</param>
    public string? TalvezAtualizar(long instrucoesExecutadas, bool ignorarIntervalo = false) =>
        TalvezAtualizar(instrucoesExecutadas, instrucoesExecutadas, ignorarIntervalo);

    /// <summary>
    /// Versão usada pelo computador: o intervalo conta ciclos de clock (no pipeline,
    /// ciclo e instrução não são a mesma coisa) e o título mostra as instruções completadas.
    /// </summary>
    public string? TalvezAtualizar(long ciclos, long instrucoesExecutadas, bool ignorarIntervalo = false)
    {
        if (!Ativo) return null;
        if (!ignorarIntervalo && ciclos % Intervalo != 0) return null;

        string tela = Renderizar();
        if (SoQuandoMudar && tela == _ultimaTela) return null;

        _ultimaTela = tela;
        return ComMoldura(tela, instrucoesExecutadas);
    }

    private static string ComMoldura(string tela, long instrucoes)
    {
        string borda = "+" + new string('-', Colunas) + "+";
        var sb = new StringBuilder();
        sb.Append(borda).Append($"  VRAM após {instrucoes} instruções\n");
        foreach (string linha in tela.Split('\n'))
            sb.Append('|').Append(linha).Append("|\n");
        sb.Append(borda);
        return sb.ToString();
    }
}
