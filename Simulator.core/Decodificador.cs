namespace Simulador.Core;

public enum TipoInstrucao { Invalida, Alu, AluImediato, Load, Store, Desvio, Lui, Auipc, Jal, Jalr, Ebreak, Mret }

/// <summary>Uma instrução já separada em campos. É o que sai da etapa de decodificação.</summary>
public sealed class InstrucaoDecodificada
{
    public int Codigo { get; init; }
    public TipoInstrucao Tipo { get; set; } = TipoInstrucao.Invalida;
    public string Nome { get; set; } = "";
    public int Rd { get; init; }
    public int Rs1 { get; init; }
    public int Rs2 { get; init; }
    public int Funct3 { get; init; }
    public int Imm { get; set; }
    public AluOp Op { get; set; }
    /// <summary>Loads e stores: 1, 2 ou 4 bytes.</summary>
    public int Tamanho { get; set; }
    /// <summary>Loads: true em lb e lh (estendem o sinal).</summary>
    public bool ComSinal { get; set; }
    public bool UsaRs1 { get; set; }
    public bool UsaRs2 { get; set; }
    public bool EscreveReg { get; set; }

    public bool Valida => Tipo != TipoInstrucao.Invalida;
}

/// <summary>
/// Decodificação compartilhada: separa os campos de uma instrução de 32 bits e diz o que ela faz.
/// Usada pelo processador pipeline, pelo desmontador e pelo modo interativo. A CPU de ciclo único
/// decodifica dentro do próprio Passo() (é o código explicado nas notas), e os testes conferem
/// que as duas decodificações dão o mesmo resultado.
/// </summary>
public static class Decodificador
{
    public static InstrucaoDecodificada Decodificar(int inst)
    {
        int opcode = inst & 0x7F;
        int funct3 = (inst >>> 12) & 0x7;
        int funct7 = (inst >>> 25) & 0x7F;
        var d = new InstrucaoDecodificada
        {
            Codigo = inst,
            Rd = (inst >>> 7) & 0x1F,
            Funct3 = funct3,
            Rs1 = (inst >>> 15) & 0x1F,
            Rs2 = (inst >>> 20) & 0x1F,
        };

        switch (opcode)
        {
            case Cpu.OpR:
                {
                    (AluOp op, string nome)? r = (funct7, funct3) switch
                    {
                        (0, 0b000) => (AluOp.Add, "add"),
                        (0b0100000, 0b000) => (AluOp.Sub, "sub"),
                        (0, 0b001) => (AluOp.Sll, "sll"),
                        (0, 0b010) => (AluOp.Slt, "slt"),
                        (0, 0b011) => (AluOp.Sltu, "sltu"),
                        (0, 0b100) => (AluOp.Xor, "xor"),
                        (0, 0b101) => (AluOp.Srl, "srl"),
                        (0b0100000, 0b101) => (AluOp.Sra, "sra"),
                        (0, 0b110) => (AluOp.Or, "or"),
                        (0, 0b111) => (AluOp.And, "and"),
                        (Cpu.Funct7M, 0b000) => (AluOp.Mul, "mul"),
                        (Cpu.Funct7M, 0b001) => (AluOp.Mulh, "mulh"),
                        (Cpu.Funct7M, 0b010) => (AluOp.Mulhsu, "mulhsu"),
                        (Cpu.Funct7M, 0b011) => (AluOp.Mulhu, "mulhu"),
                        (Cpu.Funct7M, 0b100) => (AluOp.Div, "div"),
                        (Cpu.Funct7M, 0b101) => (AluOp.Divu, "divu"),
                        (Cpu.Funct7M, 0b110) => (AluOp.Rem, "rem"),
                        (Cpu.Funct7M, 0b111) => (AluOp.Remu, "remu"),
                        _ => null
                    };
                    if (r is null) break;
                    (d.Op, d.Nome) = r.Value;
                    d.Tipo = TipoInstrucao.Alu;
                    d.UsaRs1 = d.UsaRs2 = d.EscreveReg = true;
                    break;
                }
            case Cpu.OpI when funct3 == 0b001 && funct7 == Cpu.Funct7Zbb:
                if (d.Rs2 != Cpu.Rs2Cpop) break; // do Zbb, só o cpop existe aqui
                d.Tipo = TipoInstrucao.AluImediato;
                d.Op = AluOp.Cpop;
                d.Nome = "cpop";
                d.UsaRs1 = d.EscreveReg = true;
                break;
            case Cpu.OpI:
                {
                    d.Imm = Cpu.ImediatoI(inst);
                    (d.Op, d.Nome) = funct3 switch
                    {
                        0b000 => (AluOp.Add, "addi"),
                        0b010 => (AluOp.Slt, "slti"),
                        0b011 => (AluOp.Sltu, "sltiu"),
                        0b100 => (AluOp.Xor, "xori"),
                        0b110 => (AluOp.Or, "ori"),
                        0b111 => (AluOp.And, "andi"),
                        0b001 => (AluOp.Sll, "slli"),
                        _ => funct7 == 0b0100000 ? (AluOp.Sra, "srai") : (AluOp.Srl, "srli")
                    };
                    if (funct3 is 0b001 or 0b101) d.Imm &= 0x1F;
                    d.Tipo = TipoInstrucao.AluImediato;
                    d.UsaRs1 = d.EscreveReg = true;
                    break;
                }
            case Cpu.OpLoad:
                {
                    (int tamanho, bool sinal, string nome)? l = funct3 switch
                    {
                        0b000 => (1, true, "lb"),
                        0b001 => (2, true, "lh"),
                        0b010 => (4, true, "lw"),
                        0b100 => (1, false, "lbu"),
                        0b101 => (2, false, "lhu"),
                        _ => null
                    };
                    if (l is null) break;
                    (d.Tamanho, d.ComSinal, d.Nome) = l.Value;
                    d.Imm = Cpu.ImediatoI(inst);
                    d.Tipo = TipoInstrucao.Load;
                    d.UsaRs1 = d.EscreveReg = true;
                    break;
                }
            case Cpu.OpStore:
                {
                    (int tamanho, string nome)? s = funct3 switch
                    {
                        0b000 => (1, "sb"),
                        0b001 => (2, "sh"),
                        0b010 => (4, "sw"),
                        _ => null
                    };
                    if (s is null) break;
                    (d.Tamanho, d.Nome) = s.Value;
                    d.Imm = Cpu.ImediatoS(inst);
                    d.Tipo = TipoInstrucao.Store;
                    d.UsaRs1 = d.UsaRs2 = true;
                    break;
                }
            case Cpu.OpBranch:
                {
                    string? nome = funct3 switch
                    {
                        0b000 => "beq", 0b001 => "bne", 0b100 => "blt",
                        0b101 => "bge", 0b110 => "bltu", 0b111 => "bgeu",
                        _ => null
                    };
                    if (nome is null) break;
                    d.Nome = nome;
                    d.Imm = Cpu.ImediatoB(inst);
                    d.Tipo = TipoInstrucao.Desvio;
                    d.UsaRs1 = d.UsaRs2 = true;
                    break;
                }
            case Cpu.OpLui:
                d.Tipo = TipoInstrucao.Lui; d.Nome = "lui"; d.Imm = Cpu.ImediatoU(inst); d.EscreveReg = true;
                break;
            case Cpu.OpAuipc:
                d.Tipo = TipoInstrucao.Auipc; d.Nome = "auipc"; d.Imm = Cpu.ImediatoU(inst); d.EscreveReg = true;
                break;
            case Cpu.OpJal:
                d.Tipo = TipoInstrucao.Jal; d.Nome = "jal"; d.Imm = Cpu.ImediatoJ(inst); d.EscreveReg = true;
                break;
            case Cpu.OpJalr when funct3 == 0b000:
                d.Tipo = TipoInstrucao.Jalr; d.Nome = "jalr"; d.Imm = Cpu.ImediatoI(inst);
                d.UsaRs1 = d.EscreveReg = true;
                break;
            case Cpu.OpSystem when inst is Cpu.InstEcall or Cpu.InstEbreak:
                d.Tipo = TipoInstrucao.Ebreak; d.Nome = inst == Cpu.InstEcall ? "ecall" : "ebreak";
                break;
            case Cpu.OpSystem when inst == Cpu.InstMret:
                d.Tipo = TipoInstrucao.Mret; d.Nome = "mret";
                break;
        }
        return d;
    }
}

/// <summary>Transforma o código de máquina de volta em Assembly legível.</summary>
public static class Desmontador
{
    /// <param name="pc">endereço da instrução; quando informado, desvios e jal mostram também o destino</param>
    public static string Desmontar(int inst, int? pc = null)
    {
        var d = Decodificador.Decodificar(inst);
        string r(int n) => Cpu.Nomes[n];
        string rel(int imm) => (imm >= 0 ? "+" : "") + imm + (pc is int p ? $"   # 0x{p + imm:X5}" : "");
        return d.Tipo switch
        {
            TipoInstrucao.Alu => $"{d.Nome} {r(d.Rd)}, {r(d.Rs1)}, {r(d.Rs2)}",
            TipoInstrucao.AluImediato when d.Op == AluOp.Cpop => $"cpop {r(d.Rd)}, {r(d.Rs1)}",
            TipoInstrucao.AluImediato => $"{d.Nome} {r(d.Rd)}, {r(d.Rs1)}, {d.Imm}",
            TipoInstrucao.Load => $"{d.Nome} {r(d.Rd)}, {d.Imm}({r(d.Rs1)})",
            TipoInstrucao.Store => $"{d.Nome} {r(d.Rs2)}, {d.Imm}({r(d.Rs1)})",
            TipoInstrucao.Desvio => $"{d.Nome} {r(d.Rs1)}, {r(d.Rs2)}, {rel(d.Imm)}",
            TipoInstrucao.Lui or TipoInstrucao.Auipc => $"{d.Nome} {r(d.Rd)}, 0x{d.Imm >>> 12:X}",
            TipoInstrucao.Jal => $"jal {r(d.Rd)}, {rel(d.Imm)}",
            TipoInstrucao.Jalr => $"jalr {r(d.Rd)}, {d.Imm}({r(d.Rs1)})",
            TipoInstrucao.Ebreak or TipoInstrucao.Mret => d.Nome,
            _ => $".word 0x{inst:X8}"
        };
    }
}
