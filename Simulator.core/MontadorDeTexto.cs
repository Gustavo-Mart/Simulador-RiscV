using System.Globalization;

namespace Simulador.Core;

/// <summary>
/// Monta UMA instrução escrita em Assembly, na mesma forma que o Desmontador escreve.
/// Serve para o modo interativo trocar uma instrução carregada na memória
/// (comando "a 0x10 addi a0, a0, 1").
///
///   add a0, a1, a2        addi a0, a0, -1       lw a0, 8(sp)        sw a0, 8(sp)
///   beq t0, t1, +16       jal ra, -40           lui a0, 0x80        cpop a0, a1
///
/// Desvios e jal levam o deslocamento em bytes, relativo à própria instrução.
/// Também aceita: nop, mv rd, rs, j deslocamento, ret, li rd, imm (até 12 bits).
/// </summary>
public static class MontadorDeTexto
{
    private static readonly Dictionary<string, (int f7, int f3)> TipoR = new()
    {
        ["add"] = (0, 0), ["sub"] = (0x20, 0), ["sll"] = (0, 1), ["slt"] = (0, 2), ["sltu"] = (0, 3),
        ["xor"] = (0, 4), ["srl"] = (0, 5), ["sra"] = (0x20, 5), ["or"] = (0, 6), ["and"] = (0, 7),
        ["mul"] = (1, 0), ["mulh"] = (1, 1), ["mulhsu"] = (1, 2), ["mulhu"] = (1, 3),
        ["div"] = (1, 4), ["divu"] = (1, 5), ["rem"] = (1, 6), ["remu"] = (1, 7),
    };
    private static readonly Dictionary<string, int> TipoI = new()
    {
        ["addi"] = 0, ["slti"] = 2, ["sltiu"] = 3, ["xori"] = 4, ["ori"] = 6, ["andi"] = 7,
    };
    private static readonly Dictionary<string, (int f3, int f7)> Deslocamentos = new()
    {
        ["slli"] = (1, 0), ["srli"] = (5, 0), ["srai"] = (5, 0x20),
    };
    private static readonly Dictionary<string, int> Loads = new() { ["lb"] = 0, ["lh"] = 1, ["lw"] = 2, ["lbu"] = 4, ["lhu"] = 5 };
    private static readonly Dictionary<string, int> Stores = new() { ["sb"] = 0, ["sh"] = 1, ["sw"] = 2 };
    private static readonly Dictionary<string, int> Desvios = new()
    {
        ["beq"] = 0, ["bne"] = 1, ["blt"] = 4, ["bge"] = 5, ["bltu"] = 6, ["bgeu"] = 7,
    };

    public static int Montar(string texto)
    {
        string linha = texto;
        int comentario = linha.IndexOf('#');
        if (comentario >= 0) linha = linha[..comentario];
        linha = linha.Trim().ToLowerInvariant();
        if (linha.Length == 0) throw Erro(texto, "linha vazia");

        int espaco = linha.IndexOfAny([' ', '\t']);
        string nome = espaco < 0 ? linha : linha[..espaco];
        string[] ops = espaco < 0 ? [] : linha[(espaco + 1)..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        void quantos(int n)
        {
            if (ops.Length != n) throw Erro(texto, $"{nome} precisa de {n} operando(s)");
        }

        if (TipoR.TryGetValue(nome, out var r))
        {
            quantos(3);
            return R(r.f7, Reg(ops[2]), Reg(ops[1]), r.f3, Reg(ops[0]));
        }
        if (TipoI.TryGetValue(nome, out int f3i))
        {
            quantos(3);
            return I(Imediato(ops[2], -2048, 2047), Reg(ops[1]), f3i, Reg(ops[0]), Cpu.OpI);
        }
        if (Deslocamentos.TryGetValue(nome, out var sh))
        {
            quantos(3);
            return I(sh.f7 << 5 | Imediato(ops[2], 0, 31), Reg(ops[1]), sh.f3, Reg(ops[0]), Cpu.OpI);
        }
        if (Loads.TryGetValue(nome, out int f3l))
        {
            quantos(2);
            var (imm, rs1) = Endereco(ops[1]);
            return I(imm, rs1, f3l, Reg(ops[0]), Cpu.OpLoad);
        }
        if (Stores.TryGetValue(nome, out int f3s))
        {
            quantos(2);
            var (imm, rs1) = Endereco(ops[1]);
            return S(imm, Reg(ops[0]), rs1, f3s);
        }
        if (Desvios.TryGetValue(nome, out int f3b))
        {
            quantos(3);
            return B(Par(Imediato(ops[2], -4096, 4094)), Reg(ops[1]), Reg(ops[0]), f3b);
        }

        switch (nome)
        {
            case "cpop":
                quantos(2);
                return I(Cpu.Funct7Zbb << 5 | Cpu.Rs2Cpop, Reg(ops[1]), 0b001, Reg(ops[0]), Cpu.OpI);
            case "lui":
            case "auipc":
                quantos(2);
                return (Imediato(ops[1], 0, 0xFFFFF) << 12) | Reg(ops[0]) << 7 | (nome == "lui" ? Cpu.OpLui : Cpu.OpAuipc);
            case "jal":
                if (ops.Length == 1) return J(Par(Imediato(ops[0], -(1 << 20), (1 << 20) - 2)), 1);
                quantos(2);
                return J(Par(Imediato(ops[1], -(1 << 20), (1 << 20) - 2)), Reg(ops[0]));
            case "jalr":
                if (ops.Length == 1) return I(0, Reg(ops[0]), 0, 1, Cpu.OpJalr);
                quantos(2);
                {
                    var (imm, rs1) = Endereco(ops[1]);
                    return I(imm, rs1, 0, Reg(ops[0]), Cpu.OpJalr);
                }
            case "ecall": quantos(0); return Cpu.InstEcall;
            case "ebreak": quantos(0); return Cpu.InstEbreak;
            case "mret": quantos(0); return Cpu.InstMret;
            // pseudo-instruções
            case "nop": quantos(0); return I(0, 0, 0, 0, Cpu.OpI);
            case "mv": quantos(2); return I(0, Reg(ops[1]), 0, Reg(ops[0]), Cpu.OpI);
            case "li": quantos(2); return I(Imediato(ops[1], -2048, 2047), 0, 0, Reg(ops[0]), Cpu.OpI);
            case "j": quantos(1); return J(Par(Imediato(ops[0], -(1 << 20), (1 << 20) - 2)), 0);
            case "ret": quantos(0); return I(0, 1, 0, 0, Cpu.OpJalr);
        }
        throw Erro(texto, $"instrução desconhecida \"{nome}\"");

        int Reg(string s)
        {
            s = s.Trim();
            if (s == "fp") return 8;
            int i = Array.IndexOf(Cpu.Nomes, s);
            if (i >= 0) return i;
            if (s.StartsWith('x') && int.TryParse(s[1..], out int n) && n is >= 0 and < 32) return n;
            throw Erro(texto, $"registrador inválido \"{s}\"");
        }

        int Imediato(string s, int min, int max)
        {
            if (!TentarNumero(s, out long v) || v < min || v > max)
                throw Erro(texto, $"valor \"{s}\" fora da faixa {min} a {max}");
            return (int)v;
        }

        int Par(int v) => v % 2 == 0 ? v : throw Erro(texto, "o deslocamento de desvio precisa ser par");

        (int imm, int rs1) Endereco(string s)
        {
            int abre = s.IndexOf('('), fecha = s.IndexOf(')');
            if (abre < 0 || fecha < abre) throw Erro(texto, $"esperava deslocamento(registrador), veio \"{s}\"");
            string d = s[..abre].Trim();
            return (d.Length == 0 ? 0 : Imediato(d, -2048, 2047), Reg(s[(abre + 1)..fecha]));
        }
    }

    /// <summary>Lê 123, -5, +16 ou 0x1F (hexadecimal com 0x).</summary>
    public static bool TentarNumero(string s, out long valor)
    {
        s = s.Trim();
        bool negativo = s.StartsWith('-');
        if (negativo || s.StartsWith('+')) s = s[1..];
        bool ok = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? long.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out valor)
            : long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out valor);
        if (negativo) valor = -valor;
        return ok;
    }

    private static SimuladorException Erro(string texto, string motivo) => new($"Não consegui montar \"{texto.Trim()}\": {motivo}");

    private static int R(int f7, int rs2, int rs1, int f3, int rd) => f7 << 25 | rs2 << 20 | rs1 << 15 | f3 << 12 | rd << 7 | Cpu.OpR;
    private static int I(int imm, int rs1, int f3, int rd, int opcode) => (imm & 0xFFF) << 20 | rs1 << 15 | f3 << 12 | rd << 7 | opcode;
    private static int S(int imm, int rs2, int rs1, int f3) =>
        ((imm >> 5) & 0x7F) << 25 | rs2 << 20 | rs1 << 15 | f3 << 12 | (imm & 0x1F) << 7 | Cpu.OpStore;
    private static int B(int imm, int rs2, int rs1, int f3) =>
        ((imm >> 12) & 1) << 31 | ((imm >> 5) & 0x3F) << 25 | rs2 << 20 | rs1 << 15 | f3 << 12
        | ((imm >> 1) & 0xF) << 8 | ((imm >> 11) & 1) << 7 | Cpu.OpBranch;
    private static int J(int imm, int rd) =>
        ((imm >> 20) & 1) << 31 | ((imm >> 1) & 0x3FF) << 21 | ((imm >> 11) & 1) << 20 | ((imm >> 12) & 0xFF) << 12 | rd << 7 | Cpu.OpJal;
}
