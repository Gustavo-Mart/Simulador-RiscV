using Simulador.Core;

namespace Simulador.Tests;

/// <summary>Gera instruções RV32I em binário para os testes.</summary>
public class Montador
{
    public const int Zero = 0, Ra = 1, Sp = 2, T0 = 5, T1 = 6, T2 = 7, S0 = 8, S1 = 9,
                     A0 = 10, A1 = 11, A2 = 12, A3 = 13, A4 = 14, A5 = 15, A6 = 16, A7 = 17,
                     S2 = 18, S3 = 19, S4 = 20, T3 = 28, T4 = 29;

    /// <summary>Quantas instruções já foram escritas (para calcular endereços nos testes).</summary>
    public int Tamanho => _codigo.Count;

    /// <summary>Acrescenta uma palavra qualquer (dados, ou uma instrução inválida de propósito).</summary>
    public Montador Palavra(int valor) { _codigo.Add(valor); return this; }

    private readonly List<int> _codigo = new();
    private readonly Dictionary<string, int> _rotulos = new();
    // Desvios (B) e saltos (J) cujo rótulo ainda não foi visto. Para o jal, rs1 guarda o rd.
    private readonly List<(int indice, string rotulo, int f3, int rs1, int rs2, bool salto)> _pendentes = new();

    // ---------- formatos ----------

    private Montador R(int f7, int rs2, int rs1, int f3, int rd)
    {
        _codigo.Add(f7 << 25 | rs2 << 20 | rs1 << 15 | f3 << 12 | rd << 7 | Cpu.OpR);
        return this;
    }

    private Montador I(int imm, int rs1, int f3, int rd, int opcode = Cpu.OpI)
    {
        _codigo.Add((imm & 0xFFF) << 20 | rs1 << 15 | f3 << 12 | rd << 7 | opcode);
        return this;
    }

    private Montador S(int imm, int rs2, int rs1, int f3)
    {
        _codigo.Add(((imm >> 5) & 0x7F) << 25 | rs2 << 20 | rs1 << 15 | f3 << 12
                    | (imm & 0x1F) << 7 | Cpu.OpStore);
        return this;
    }

    /// <summary>Codifica um desvio tipo B com deslocamento em bytes.</summary>
    public static int CodificarB(int imm, int rs2, int rs1, int f3) =>
          ((imm >> 12) & 0x1) << 31
        | ((imm >> 5) & 0x3F) << 25
        | rs2 << 20 | rs1 << 15 | f3 << 12
        | ((imm >> 1) & 0xF) << 8
        | ((imm >> 11) & 0x1) << 7
        | Cpu.OpBranch;

    // O deslocamento só é conhecido no final, quando todos os rótulos existem.
    private Montador B(int rs1, int rs2, int f3, string rotulo)
    {
        _pendentes.Add((_codigo.Count, rotulo, f3, rs1, rs2, false));
        _codigo.Add(0); // lugar reservado, preenchido no Montar()
        return this;
    }

    private Montador U(int imm20, int rd, int opcode)
    {
        _codigo.Add((imm20 & 0xFFFFF) << 12 | rd << 7 | opcode);
        return this;
    }

    /// <summary>Codifica um salto tipo J com deslocamento em bytes.</summary>
    public static int CodificarJ(int imm, int rd) =>
          ((imm >> 20) & 0x1) << 31
        | ((imm >> 1) & 0x3FF) << 21
        | ((imm >> 11) & 0x1) << 20
        | ((imm >> 12) & 0xFF) << 12
        | rd << 7
        | Cpu.OpJal;

    // ---------- tipo R ----------
    public Montador Add(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b000, rd);
    public Montador Sub(int rd, int rs1, int rs2)  => R(0b0100000, rs2, rs1, 0b000, rd);
    public Montador Sll(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b001, rd);
    public Montador Slt(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b010, rd);
    public Montador Sltu(int rd, int rs1, int rs2) => R(0, rs2, rs1, 0b011, rd);
    public Montador Xor(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b100, rd);
    public Montador Srl(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b101, rd);
    public Montador Sra(int rd, int rs1, int rs2)  => R(0b0100000, rs2, rs1, 0b101, rd);
    public Montador Or(int rd, int rs1, int rs2)   => R(0, rs2, rs1, 0b110, rd);
    public Montador And(int rd, int rs1, int rs2)  => R(0, rs2, rs1, 0b111, rd);

    // ---------- extensão M (multiplicação e divisão) ----------
    public Montador Mul(int rd, int rs1, int rs2)    => R(Cpu.Funct7M, rs2, rs1, 0b000, rd);
    public Montador Mulh(int rd, int rs1, int rs2)   => R(Cpu.Funct7M, rs2, rs1, 0b001, rd);
    public Montador Mulhsu(int rd, int rs1, int rs2) => R(Cpu.Funct7M, rs2, rs1, 0b010, rd);
    public Montador Mulhu(int rd, int rs1, int rs2)  => R(Cpu.Funct7M, rs2, rs1, 0b011, rd);
    public Montador Div(int rd, int rs1, int rs2)    => R(Cpu.Funct7M, rs2, rs1, 0b100, rd);
    public Montador Divu(int rd, int rs1, int rs2)   => R(Cpu.Funct7M, rs2, rs1, 0b101, rd);
    public Montador Rem(int rd, int rs1, int rs2)    => R(Cpu.Funct7M, rs2, rs1, 0b110, rd);
    public Montador Remu(int rd, int rs1, int rs2)   => R(Cpu.Funct7M, rs2, rs1, 0b111, rd);

    // ---------- tipo I ----------
    public Montador Addi(int rd, int rs1, int imm)  => I(imm, rs1, 0b000, rd);
    public Montador Slti(int rd, int rs1, int imm)  => I(imm, rs1, 0b010, rd);
    public Montador Sltiu(int rd, int rs1, int imm) => I(imm, rs1, 0b011, rd);
    public Montador Xori(int rd, int rs1, int imm)  => I(imm, rs1, 0b100, rd);
    public Montador Ori(int rd, int rs1, int imm)   => I(imm, rs1, 0b110, rd);
    public Montador Andi(int rd, int rs1, int imm)  => I(imm, rs1, 0b111, rd);
    public Montador Slli(int rd, int rs1, int sh)   => I(sh, rs1, 0b001, rd);
    public Montador Srli(int rd, int rs1, int sh)   => I(sh, rs1, 0b101, rd);
    public Montador Srai(int rd, int rs1, int sh)   => I(0x400 | sh, rs1, 0b101, rd);

    // ---------- instrução especial do grupo 4 ----------
    /// <summary>cpop rd, rs1: POPCNT, conta os bits 1 de rs1 (extensão Zbb).</summary>
    public Montador Cpop(int rd, int rs1) => I(Cpu.Funct7Zbb << 5 | Cpu.Rs2Cpop, rs1, 0b001, rd);

    // ---------- memória ----------
    /// <summary>lw rd, imm(rs1)</summary>
    public Montador Lw(int rd, int imm, int rs1) => I(imm, rs1, 0b010, rd, Cpu.OpLoad);
    /// <summary>sw rs2, imm(rs1)</summary>
    public Montador Sw(int rs2, int imm, int rs1) => S(imm, rs2, rs1, 0b010);
    public Montador Lb(int rd, int imm, int rs1)  => I(imm, rs1, 0b000, rd, Cpu.OpLoad);
    public Montador Lh(int rd, int imm, int rs1)  => I(imm, rs1, 0b001, rd, Cpu.OpLoad);
    public Montador Lbu(int rd, int imm, int rs1) => I(imm, rs1, 0b100, rd, Cpu.OpLoad);
    public Montador Lhu(int rd, int imm, int rs1) => I(imm, rs1, 0b101, rd, Cpu.OpLoad);
    public Montador Sb(int rs2, int imm, int rs1) => S(imm, rs2, rs1, 0b000);
    public Montador Sh(int rs2, int imm, int rs1) => S(imm, rs2, rs1, 0b001);

    // ---------- tipo U e saltos ----------
    /// <summary>lui rd, imm20: coloca imm20 nos 20 bits de cima de rd.</summary>
    public Montador Lui(int rd, int imm20)   => U(imm20, rd, Cpu.OpLui);
    public Montador Auipc(int rd, int imm20) => U(imm20, rd, Cpu.OpAuipc);
    /// <summary>jalr rd, imm(rs1)</summary>
    public Montador Jalr(int rd, int imm, int rs1) => I(imm, rs1, 0b000, rd, Cpu.OpJalr);
    /// <summary>jal rd, rótulo</summary>
    public Montador Jal(int rd, string rotulo)
    {
        _pendentes.Add((_codigo.Count, rotulo, 0, rd, 0, true));
        _codigo.Add(0);
        return this;
    }

    // ---------- desvios ----------
    public Montador Beq(int rs1, int rs2, string rotulo)  => B(rs1, rs2, 0b000, rotulo);
    public Montador Bne(int rs1, int rs2, string rotulo)  => B(rs1, rs2, 0b001, rotulo);
    public Montador Blt(int rs1, int rs2, string rotulo)  => B(rs1, rs2, 0b100, rotulo);
    public Montador Bge(int rs1, int rs2, string rotulo)  => B(rs1, rs2, 0b101, rotulo);
    public Montador Bltu(int rs1, int rs2, string rotulo) => B(rs1, rs2, 0b110, rotulo);
    public Montador Bgeu(int rs1, int rs2, string rotulo) => B(rs1, rs2, 0b111, rotulo);

    /// <summary>Marca a posição atual com um nome, para os desvios.</summary>
    public Montador Rotulo(string nome)
    {
        if (!_rotulos.TryAdd(nome, _codigo.Count * 4))
            throw new ArgumentException($"Rótulo repetido: {nome}");
        return this;
    }

    public Montador Ebreak() { _codigo.Add(Cpu.InstEbreak); return this; }
    public Montador Mret() { _codigo.Add(Cpu.InstMret); return this; }

    /// <summary>Completa com zeros até o endereço indicado (por exemplo, o tratador em 0x01000).</summary>
    public Montador Ate(int endereco)
    {
        if (endereco < _codigo.Count * 4) throw new ArgumentException($"O código já passou de 0x{endereco:X}");
        while (_codigo.Count * 4 < endereco) _codigo.Add(0);
        return this;
    }

    public int[] Montar()
    {
        int[] codigo = _codigo.ToArray();
        foreach (var (indice, rotulo, f3, rs1, rs2, salto) in _pendentes)
        {
            if (!_rotulos.TryGetValue(rotulo, out int destino))
                throw new ArgumentException($"Rótulo não existe: {rotulo}");
            int deslocamento = destino - indice * 4; // relativo ao PC do desvio
            codigo[indice] = salto ? CodificarJ(deslocamento, rs1) : CodificarB(deslocamento, rs2, rs1, f3);
        }
        return codigo;
    }

    /// <summary>Carrega o programa na memória a partir do endereço 0 e roda até o ebreak.</summary>
    public Cpu Rodar(int limite = 10_000)
    {
        var bus = new Bus(new Memory());
        int[] codigo = Montar();
        for (int k = 0; k < codigo.Length; k++) bus.Escrever(4 * k, codigo[k]);
        var cpu = new Cpu(bus);
        while (!cpu.Parada && cpu.InstrucoesExecutadas < limite) cpu.Passo();
        return cpu;
    }
}
