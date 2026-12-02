namespace Simulador.Core;

/// <summary>
/// O que o computador espera de um processador. Há dois: a CPU de ciclo único (Cpu)
/// e a de pipeline (CpuPipeline), que executam o mesmo conjunto de instruções.
/// </summary>
public interface IProcessador
{
    string Nome { get; }
    int Pc { get; }
    bool Parada { get; }
    /// <summary>Instruções completadas (no pipeline: as que passaram pelo estágio WB).</summary>
    long InstrucoesExecutadas { get; }
    /// <summary>Ciclos de clock. No ciclo único é igual ao número de instruções.</summary>
    long Ciclos { get; }
    string UltimaDescricao { get; }
    /// <summary>Se false, não monta o texto de cada instrução (fica bem mais rápido).</summary>
    bool Rastrear { get; set; }
    int Epc { get; }
    bool TratandoInterrupcao { get; }
    long InterrupcoesAtendidas { get; }
    int this[int registrador] { get; }
    void DefinirRegistrador(int registrador, int valor);
    void DefinirPc(int pc);
    void Reset(int pcInicial);
    /// <summary>Avança um ciclo de clock.</summary>
    void Passo();
}

/// <summary>
/// CPU RV32I de ciclo único. Cada Passo() executa uma instrução inteira:
/// busca → decodificação → execução → acesso à memória → armazenamento.
/// No fim do ciclo a CPU olha a linha de interrupção do barramento.
/// </summary>
public class Cpu : IProcessador
{
    // Opcodes (bits [6:0])
    public const int OpR = 0b0110011;
    public const int OpI = 0b0010011;
    public const int OpLoad = 0b0000011;
    public const int OpStore = 0b0100011;
    public const int OpBranch = 0b1100011;
    public const int OpLui = 0b0110111;
    public const int OpAuipc = 0b0010111;
    public const int OpJal = 0b1101111;
    public const int OpJalr = 0b1100111;
    public const int OpSystem = 0b1110011;

    public const int InstEcall = 0x00000073;
    public const int InstEbreak = 0x00100073;
    public const int InstMret = 0x30200073;

    // Instrução especial do grupo 4: POPCNT, que na extensão Zbb se chama cpop.
    // Codificação oficial: opcode OpI, funct3 001, funct7 0110000 e o campo rs2 = 00010.
    public const int Funct7Zbb = 0b0110000;
    public const int Rs2Cpop = 0b00010;

    /// <summary>funct7 das instruções da extensão M (multiplicação e divisão).</summary>
    public const int Funct7M = 0b0000001;

    /// <summary>Endereço fixo da rotina de tratamento de interrupção.</summary>
    public const int EnderecoTratador = 0x01000;

    public static readonly string[] Nomes =
    {
        "zero","ra","sp","gp","tp","t0","t1","t2","s0","s1","a0","a1","a2","a3","a4","a5",
        "a6","a7","s2","s3","s4","s5","s6","s7","s8","s9","s10","s11","t3","t4","t5","t6"
    };

    private readonly Bus _bus;
    private readonly IPortaMemoria _mem; // o barramento, ou a MMU quando há cache
    private readonly int[] _x = new int[32]; // banco de registradores

    public string Nome => "ciclo único";
    public int Pc { get; private set; }
    public bool Parada { get; private set; }
    public long InstrucoesExecutadas { get; private set; }
    public long Ciclos => InstrucoesExecutadas;
    public string UltimaDescricao { get; private set; } = "";
    public bool Rastrear { get; set; } = true;
    public Bus Barramento => _bus;

    /// <summary>Endereço de retorno guardado quando a interrupção é aceita (o mepc do RISC-V).</summary>
    public int Epc { get; private set; }

    /// <summary>true enquanto a rotina de tratamento roda. Nesse tempo novas interrupções esperam.</summary>
    public bool TratandoInterrupcao { get; private set; }

    public long InterrupcoesAtendidas { get; private set; }

    /// <param name="porta">por onde ler e escrever: null usa o barramento direto (sem cache)</param>
    public Cpu(Bus bus, IPortaMemoria? porta = null)
    {
        _bus = bus;
        _mem = porta ?? bus;
        Reset(0);
    }

    public void Reset(int pcInicial)
    {
        Array.Clear(_x);
        Pc = pcInicial;
        _x[2] = Memory.RamFim - 15; // sp no topo da RAM
        Parada = false;
        InstrucoesExecutadas = 0;
        Epc = 0;
        TratandoInterrupcao = false;
        InterrupcoesAtendidas = 0;
    }

    public int this[int registrador] => _x[registrador];

    /// <summary>Usado pelo modo interativo para alterar um registrador (x0 continua zero).</summary>
    public void DefinirRegistrador(int registrador, int valor) => EscreverReg(registrador, valor);

    public void DefinirPc(int pc)
    {
        Pc = pc;
        Parada = false;
    }

    public void Passo()
    {
        if (Parada) return;

        // 1. BUSCA
        int inst = _mem.BuscarInstrucao(Pc);
        int proximoPc = Pc + 4;

        // 2. DECODIFICAÇÃO
        int opcode = inst & 0x7F;
        int rd = (inst >>> 7) & 0x1F;
        int funct3 = (inst >>> 12) & 0x7;
        int rs1 = (inst >>> 15) & 0x1F;
        int rs2 = (inst >>> 20) & 0x1F;
        int funct7 = (inst >>> 25) & 0x7F;
        int a = _x[rs1];
        int b = _x[rs2];
        string? d = null; // texto da instrução: só montado quando Rastrear é true

        // 3, 4 e 5. EXECUÇÃO, ACESSO À MEMÓRIA E ARMAZENAMENTO
        switch (opcode)
        {
            case OpR:
                {
                    AluOp op = (funct7, funct3) switch
                    {
                        (0, 0b000) => AluOp.Add,
                        (0b0100000, 0b000) => AluOp.Sub,
                        (0, 0b001) => AluOp.Sll,
                        (0, 0b010) => AluOp.Slt,
                        (0, 0b011) => AluOp.Sltu,
                        (0, 0b100) => AluOp.Xor,
                        (0, 0b101) => AluOp.Srl,
                        (0b0100000, 0b101) => AluOp.Sra,
                        (0, 0b110) => AluOp.Or,
                        (0, 0b111) => AluOp.And,
                        // extensão M: funct7 = 0000001
                        (Funct7M, 0b000) => AluOp.Mul,
                        (Funct7M, 0b001) => AluOp.Mulh,
                        (Funct7M, 0b010) => AluOp.Mulhsu,
                        (Funct7M, 0b011) => AluOp.Mulhu,
                        (Funct7M, 0b100) => AluOp.Div,
                        (Funct7M, 0b101) => AluOp.Divu,
                        (Funct7M, 0b110) => AluOp.Rem,
                        (Funct7M, 0b111) => AluOp.Remu,
                        _ => throw new SimuladorException($"Instrução tipo R desconhecida 0x{inst:X8} em PC=0x{Pc:X5}")
                    };
                    EscreverReg(rd, Alu.Executar(op, a, b));
                    if (Rastrear) d = $"{op.ToString().ToLower()} {Nomes[rd]}, {Nomes[rs1]}, {Nomes[rs2]}";
                    break;
                }
            case OpI when funct3 == 0b001 && funct7 == Funct7Zbb: // clz, ctz e cpop (Zbb)
                {
                    // Tem o mesmo funct3 do slli: precisa vir antes do case OpI.
                    if (rs2 != Rs2Cpop) // só o cpop (POPCNT) está implementado
                        throw new SimuladorException($"Instrução Zbb não implementada 0x{inst:X8} em PC=0x{Pc:X5}");
                    EscreverReg(rd, Alu.Executar(AluOp.Cpop, a, 0));
                    if (Rastrear) d = $"cpop {Nomes[rd]}, {Nomes[rs1]}  (POPCNT)";
                    break;
                }
            case OpI:
                {
                    int imm = ImediatoI(inst);
                    (AluOp op, string nome) = funct3 switch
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
                    if (funct3 is 0b001 or 0b101) imm &= 0x1F; // shamt
                    EscreverReg(rd, Alu.Executar(op, a, imm));
                    if (Rastrear) d = $"{nome} {Nomes[rd]}, {Nomes[rs1]}, {imm}";
                    break;
                }
            case OpLoad:
                {
                    int imm = ImediatoI(inst);
                    int endereco = Alu.Executar(AluOp.Add, a, imm); // ULA calcula o endereço
                    (int valor, string nome) = funct3 switch
                    {
                        // lb e lh estendem o sinal: o cast para sbyte/short repete o bit de cima
                        0b000 => ((int)(sbyte)_mem.Ler(endereco, 1), "lb"),
                        0b001 => ((int)(short)_mem.Ler(endereco, 2), "lh"),
                        0b010 => (_mem.Ler(endereco, 4), "lw"),
                        0b100 => (_mem.Ler(endereco, 1), "lbu"),   // sem sinal: completa com zeros
                        0b101 => (_mem.Ler(endereco, 2), "lhu"),
                        _ => throw new SimuladorException($"Load inválido 0x{inst:X8} em PC=0x{Pc:X5}")
                    };
                    EscreverReg(rd, valor);
                    if (Rastrear) d = $"{nome} {Nomes[rd]}, {imm}({Nomes[rs1]})  [0x{endereco:X5}]";
                    break;
                }
            case OpStore:
                {
                    int imm = ImediatoS(inst);
                    int endereco = Alu.Executar(AluOp.Add, a, imm);
                    (int tamanho, string nome) = funct3 switch
                    {
                        0b000 => (1, "sb"),
                        0b001 => (2, "sh"),
                        0b010 => (4, "sw"),
                        _ => throw new SimuladorException($"Store inválido 0x{inst:X8} em PC=0x{Pc:X5}")
                    };
                    _mem.Escrever(endereco, b, tamanho); // escreve pelo barramento (ou pela cache)
                    if (Rastrear) d = $"{nome} {Nomes[rs2]}, {imm}({Nomes[rs1]})  [0x{endereco:X5}]";
                    break;
                }
            case OpBranch:
                {
                    int imm = ImediatoB(inst);
                    // A ULA compara: beq/bne olham a flag Zero da subtração,
                    // blt/bge usam slt e bltu/bgeu usam sltu.
                    (bool tomar, string nome) = funct3 switch
                    {
                        0b000 => (Alu.Zero(Alu.Executar(AluOp.Sub, a, b)), "beq"),
                        0b001 => (!Alu.Zero(Alu.Executar(AluOp.Sub, a, b)), "bne"),
                        0b100 => (Alu.Executar(AluOp.Slt, a, b) == 1, "blt"),
                        0b101 => (Alu.Executar(AluOp.Slt, a, b) == 0, "bge"),
                        0b110 => (Alu.Executar(AluOp.Sltu, a, b) == 1, "bltu"),
                        0b111 => (Alu.Executar(AluOp.Sltu, a, b) == 0, "bgeu"),
                        _ => throw new SimuladorException($"Desvio inválido 0x{inst:X8} em PC=0x{Pc:X5}")
                    };
                    if (tomar) proximoPc = Pc + imm;
                    if (Rastrear) d = $"{nome} {Nomes[rs1]}, {Nomes[rs2]}, {imm}  ({(tomar ? "tomado" : "não tomado")})";
                    break;
                }
            case OpLui: // rd = imediato nos 20 bits de cima
                {
                    int imm = ImediatoU(inst);
                    EscreverReg(rd, imm);
                    if (Rastrear) d = $"lui {Nomes[rd]}, 0x{imm >>> 12:X}";
                    break;
                }
            case OpAuipc: // rd = PC + imediato nos 20 bits de cima
                {
                    int imm = ImediatoU(inst);
                    EscreverReg(rd, Alu.Executar(AluOp.Add, Pc, imm));
                    if (Rastrear) d = $"auipc {Nomes[rd]}, 0x{imm >>> 12:X}";
                    break;
                }
            case OpJal: // salta e guarda o endereço de volta em rd
                {
                    int imm = ImediatoJ(inst);
                    EscreverReg(rd, Pc + 4);
                    proximoPc = Pc + imm;
                    if (Rastrear) d = $"jal {Nomes[rd]}, {imm}  [0x{proximoPc:X5}]";
                    break;
                }
            case OpJalr when funct3 == 0b000: // salta para rs1 + imm (retorno de função usa jalr zero, 0(ra))
                {
                    int imm = ImediatoI(inst);
                    proximoPc = Alu.Executar(AluOp.Add, a, imm) & ~1; // o bit 0 do destino é zerado
                    EscreverReg(rd, Pc + 4);                          // depois de ler a, porque rd pode ser igual a rs1
                    if (Rastrear) d = $"jalr {Nomes[rd]}, {imm}({Nomes[rs1]})  [0x{proximoPc:X5}]";
                    break;
                }
            case OpSystem when inst is InstEcall or InstEbreak:
                Parada = true;
                proximoPc = Pc;
                d = "ebreak/ecall (fim do programa)";
                break;

            case OpSystem when inst == InstMret: // fim da rotina de interrupção
                if (!TratandoInterrupcao)
                    throw new SimuladorException($"mret fora de uma interrupção em PC=0x{Pc:X5}");
                proximoPc = Epc;
                TratandoInterrupcao = false;
                if (Rastrear) d = $"mret (volta para 0x{Epc:X5})";
                break;

            default:
                throw new SimuladorException($"Instrução desconhecida 0x{inst:X8} em PC=0x{Pc:X5}");
        }

        if (Rastrear) UltimaDescricao = $"0x{Pc:X5}: {inst:X8}  {d}";
        Pc = proximoPc;
        InstrucoesExecutadas++;

        // 6. INTERRUPÇÃO: só entre uma instrução e outra, nunca no meio.
        if (_bus.Irq && !TratandoInterrupcao && !Parada)
        {
            Epc = Pc;                 // onde o programa deve continuar depois
            TratandoInterrupcao = true;
            _bus.LimparInterrupcao(); // a CPU avisa que aceitou
            Pc = EnderecoTratador;
            InterrupcoesAtendidas++;
            if (Rastrear) UltimaDescricao += $"  >> interrupção aceita: epc=0x{Epc:X5}, desvia para 0x{EnderecoTratador:X5}";
        }
    }

    // ---- Imediatos com extensão de sinal (>> em int repete o bit de sinal) ----

    /// <summary>Tipo I: bits [31:20].</summary>
    public static int ImediatoI(int i) => i >> 20;

    /// <summary>Tipo S: [31:25] e [11:7] juntos.</summary>
    public static int ImediatoS(int i) => ((i >> 25) << 5) | ((i >>> 7) & 0x1F);

    /// <summary>Tipo B: bits embaralhados, o bit 0 é sempre 0 (desvio de 2 em 2 bytes).</summary>
    public static int ImediatoB(int i) =>
          ((i >> 31) << 12)             // imm[12]   vem do bit 31 (com sinal)
        | (((i >>> 7) & 0x1) << 11)     // imm[11]   vem do bit 7
        | (((i >>> 25) & 0x3F) << 5)    // imm[10:5] vem dos bits 30:25
        | (((i >>> 8) & 0xF) << 1);     // imm[4:1]  vem dos bits 11:8

    /// <summary>Tipo U: os bits [31:12] já estão no lugar, só zera os 12 de baixo.</summary>
    public static int ImediatoU(int i) => i & unchecked((int)0xFFFFF000);

    /// <summary>Tipo J: também embaralhado, alcance de ±1 MB, bit 0 sempre 0.</summary>
    public static int ImediatoJ(int i) =>
          ((i >> 31) << 20)             // imm[20]    vem do bit 31 (com sinal)
        | (((i >>> 12) & 0xFF) << 12)   // imm[19:12] vem dos bits 19:12
        | (((i >>> 20) & 0x1) << 11)    // imm[11]    vem do bit 20
        | (((i >>> 21) & 0x3FF) << 1);  // imm[10:1]  vem dos bits 30:21

    private void EscreverReg(int rd, int valor)
    {
        if (rd != 0) _x[rd] = valor; // x0 é sempre zero
    }
}
