using System.Text;

namespace Simulador.Core;

/// <summary>
/// Processador RV32I com pipeline de 5 estágios (extra: processador pipeline).
///
///   IF  busca a instrução no PC
///   ID  decodifica e lê os registradores (detecta o conflito de load-use e insere bolha)
///   EX  ULA, decide desvios e saltos (adiantamento de dados vindo de MEM e de WB)
///   MEM loads e stores
///   WB  escreve no registrador; aqui a instrução é considerada completa
///
/// Cada Passo() é UM ciclo de clock: até 5 instruções andam juntas, cada uma num estágio.
/// Desvios e saltos são resolvidos no EX. Sem previsão, o IF sempre busca PC + 4 ("não tomado"):
/// se o desvio é tomado, as duas instruções buscadas atrás dele são descartadas (2 ciclos perdidos).
/// Com previsão de desvio ligada, o IF consulta uma tabela de destinos (BTB) com um contador de
/// 2 bits por desvio e já busca no destino previsto; só perde os 2 ciclos quando a previsão erra.
///
/// Interrupção precisa: quando a linha IRQ está levantada, as instruções em IF e ID são
/// descartadas, as de EX, MEM e WB terminam, e o Epc aponta para a primeira descartada.
/// </summary>
public class CpuPipeline : IProcessador
{
    /// <summary>Conteúdo de um registrador de pipeline (IF/ID, ID/EX, EX/MEM ou MEM/WB).</summary>
    public sealed class Etapa
    {
        public static readonly Etapa Bolha = new() { Valida = false };

        public bool Valida = true;
        public int Pc;
        public int Codigo;
        public InstrucaoDecodificada? Inst;  // preenchido no ID
        public string? Erro;                 // busca falhou ou instrução inválida: só vira erro se chegar ao EX
        public int A, B;                     // valores dos registradores (lidos no ID, corrigidos no EX)
        public int Resultado;                // EX: resultado da ULA ou endereço; MEM: valor que vai para rd
        public int ValorStore;
        public int ProximoPrevisto;          // endereço que o IF buscou depois desta instrução

        public TipoInstrucao Tipo => Inst?.Tipo ?? TipoInstrucao.Invalida;
        public bool EscreveReg => Valida && Inst is { EscreveReg: true } && Inst.Rd != 0;
        public bool EhEbreak => Valida && Tipo == TipoInstrucao.Ebreak;
        public string Texto => !Valida ? "(bolha)" : Erro is not null && Inst is null ? "(busca inválida)" : Desmontador.Desmontar(Codigo);
    }

    private readonly Bus _bus;
    private readonly IPortaMemoria _mem;
    private readonly int[] _x = new int[32];

    private Etapa _ifid = Etapa.Bolha, _idex = Etapa.Bolha, _exmem = Etapa.Bolha, _memwb = Etapa.Bolha;
    private bool _parando; // um ebreak já foi decodificado: para de buscar e espera ele chegar no WB
    // Cada código decodificado uma vez só: o resultado não muda, e o laço fica mais rápido.
    private readonly Dictionary<int, InstrucaoDecodificada> _decodificadas = new();

    public string Nome => PrevisaoDeDesvio ? "pipeline 5 estágios com previsão de desvio" : "pipeline 5 estágios";
    public int Pc { get; private set; }
    public bool Parada { get; private set; }
    public long InstrucoesExecutadas { get; private set; }
    public long Ciclos { get; private set; }
    public string UltimaDescricao { get; private set; } = "";
    public bool Rastrear { get; set; } = true;
    public int Epc { get; private set; }
    public bool TratandoInterrupcao { get; private set; }
    public long InterrupcoesAtendidas { get; private set; }

    /// <summary>Ciclos em que o ID ficou parado esperando um load (conflito load-use).</summary>
    public long BolhasLoadUse { get; private set; }
    /// <summary>Vezes em que o caminho buscado estava errado (desvio tomado sem previsão, ou previsão errada): cada uma descarta 2 instruções.</summary>
    public long DesviosTomados { get; private set; }
    public long InstrucoesDescartadas { get; private set; }
    /// <summary>Quantas vezes um valor foi adiantado de MEM ou WB para o EX.</summary>
    public long Adiantamentos { get; private set; }

    public double Cpi => InstrucoesExecutadas == 0 ? 0 : (double)Ciclos / InstrucoesExecutadas;

    /// <summary>Liga a previsão dinâmica de desvios (BTB com contador de 2 bits).</summary>
    public bool PrevisaoDeDesvio { get; }
    public long PrevisoesCertas { get; private set; }
    public long PrevisoesErradas { get; private set; }

    // Tabela de destinos de desvio (Branch Target Buffer): 64 entradas, indexadas pelo PC.
    private const int EntradasBtb = 64;
    private readonly int[] _btbPc = new int[EntradasBtb];
    private readonly int[] _btbAlvo = new int[EntradasBtb];
    private readonly int[] _btbContador = new int[EntradasBtb]; // 0 e 1: prevê não tomado; 2 e 3: tomado

    public CpuPipeline(Bus bus, IPortaMemoria? porta = null, bool previsaoDeDesvio = false)
    {
        _bus = bus;
        _mem = porta ?? bus;
        PrevisaoDeDesvio = previsaoDeDesvio;
        Reset(0);
    }

    public void Reset(int pcInicial)
    {
        Array.Clear(_x);
        _x[2] = Memory.RamFim - 15;
        Pc = pcInicial;
        _ifid = _idex = _exmem = _memwb = Etapa.Bolha;
        _parando = false;
        Parada = false;
        InstrucoesExecutadas = Ciclos = 0;
        Epc = 0;
        TratandoInterrupcao = false;
        InterrupcoesAtendidas = BolhasLoadUse = DesviosTomados = InstrucoesDescartadas = Adiantamentos = 0;
        PrevisoesCertas = PrevisoesErradas = 0;
        Array.Fill(_btbPc, -1);
        Array.Clear(_btbContador);
    }

    public int this[int registrador] => _x[registrador];

    public void DefinirRegistrador(int registrador, int valor)
    {
        if (registrador != 0) _x[registrador] = valor;
    }

    /// <summary>Muda o PC e esvazia o pipeline (o que estava no meio do caminho é descartado).</summary>
    public void DefinirPc(int pc)
    {
        _ifid = _idex = _exmem = _memwb = Etapa.Bolha;
        _parando = false;
        Parada = false;
        Pc = pc;
    }

    /// <summary>O que está em cada estágio agora (para o modo interativo e o rastreio).</summary>
    public IReadOnlyList<(string estagio, Etapa etapa)> Estagios =>
        [("IF", new Etapa { Pc = Pc, Valida = !_parando && !Parada, Codigo = 0 }), ("ID", _ifid), ("EX", _idex), ("MEM", _exmem), ("WB", _memwb)];

    public void Passo()
    {
        if (Parada) return;
        Ciclos++;
        string? eventos = null;

        // ---- WB: escreve no banco de registradores (na primeira metade do ciclo) ----
        var wb = _memwb;
        if (wb.Valida)
        {
            if (wb.EscreveReg) _x[wb.Inst!.Rd] = wb.Resultado;
            InstrucoesExecutadas++;
            if (wb.EhEbreak)
            {
                Parada = true;
                Pc = wb.Pc; // como no ciclo único: o PC fica em cima do ebreak
            }
        }

        // ---- MEM: loads e stores ----
        var mem = _exmem;
        Etapa novoMemWb = mem;
        if (mem.Valida)
        {
            var i = mem.Inst!;
            if (i.Tipo == TipoInstrucao.Load)
            {
                int v = _mem.Ler(mem.Resultado, i.Tamanho);
                if (i.ComSinal) v = i.Tamanho == 1 ? (sbyte)v : i.Tamanho == 2 ? (short)v : v;
                novoMemWb = Copiar(mem);
                novoMemWb.Resultado = v;
            }
            else if (i.Tipo == TipoInstrucao.Store)
                _mem.Escrever(mem.Resultado, mem.ValorStore, i.Tamanho);
        }

        // ---- EX: ULA, adiantamento, desvios ----
        var ex = _idex;
        Etapa novoExMem = Etapa.Bolha;
        int? redirecionar = null;
        if (ex.Valida)
        {
            if (ex.Erro is not null) throw new SimuladorException(ex.Erro);
            var i = ex.Inst!;
            int a = i.UsaRs1 ? Adiantar(i.Rs1, ex.A) : 0;
            int b = i.UsaRs2 ? Adiantar(i.Rs2, ex.B) : 0;
            var r = Copiar(ex);
            r.A = a;
            r.B = b;
            switch (i.Tipo)
            {
                case TipoInstrucao.Alu: r.Resultado = Alu.Executar(i.Op, a, b); break;
                case TipoInstrucao.AluImediato: r.Resultado = Alu.Executar(i.Op, a, i.Imm); break;
                case TipoInstrucao.Load: r.Resultado = a + i.Imm; break;
                case TipoInstrucao.Store: r.Resultado = a + i.Imm; r.ValorStore = b; break;
                case TipoInstrucao.Lui: r.Resultado = i.Imm; break;
                case TipoInstrucao.Auipc: r.Resultado = ex.Pc + i.Imm; break;
                case TipoInstrucao.Desvio:
                    bool tomar = i.Funct3 switch
                    {
                        0b000 => a == b,
                        0b001 => a != b,
                        0b100 => a < b,
                        0b101 => a >= b,
                        0b110 => (uint)a < (uint)b,
                        _ => (uint)a >= (uint)b
                    };
                    if (tomar) redirecionar = ex.Pc + i.Imm;
                    break;
                case TipoInstrucao.Jal:
                    r.Resultado = ex.Pc + 4;
                    redirecionar = ex.Pc + i.Imm;
                    break;
                case TipoInstrucao.Jalr:
                    r.Resultado = ex.Pc + 4;
                    redirecionar = (a + i.Imm) & ~1;
                    break;
                case TipoInstrucao.Mret:
                    if (!TratandoInterrupcao)
                        throw new SimuladorException($"mret fora de uma interrupção em PC=0x{ex.Pc:X5}");
                    TratandoInterrupcao = false;
                    redirecionar = Epc;
                    break;
            }
            novoExMem = r;
        }

        // O IF já buscou o que vem depois desta instrução (PC + 4, ou o destino previsto).
        // Se o caminho certo é outro, o que está em IF e ID é descartado.
        int? corrigir = null;
        if (ex.Valida)
        {
            int proximoReal = redirecionar ?? ex.Pc + 4;
            if (PrevisaoDeDesvio && ex.Tipo is TipoInstrucao.Desvio or TipoInstrucao.Jal or TipoInstrucao.Jalr)
            {
                AtualizarBtb(ex.Pc, redirecionar is not null, proximoReal);
                if (proximoReal == ex.ProximoPrevisto) PrevisoesCertas++; else PrevisoesErradas++;
            }
            if (proximoReal != ex.ProximoPrevisto) corrigir = proximoReal;
        }

        // ---- ID e IF ----
        Etapa novoIdEx, novoIfId;
        if (corrigir is int alvo)
        {
            // Caminho errado: o que estava em ID e o que seria buscado agora são descartados.
            if (_ifid.Valida) InstrucoesDescartadas++;
            InstrucoesDescartadas++; // a busca deste ciclo
            DesviosTomados++;
            novoIdEx = Etapa.Bolha;
            novoIfId = Etapa.Bolha;
            Pc = alvo;
            if (Rastrear) eventos += $" | {(PrevisaoDeDesvio ? "previsão errada, " : "")}desvio para 0x{alvo:X5}: 2 descartadas";
        }
        else if (_parando)
        {
            novoIdEx = Etapa.Bolha; // ebreak à frente: nada novo entra no pipeline
            novoIfId = _ifid;
        }
        else
        {
            var id = _ifid;
            if (!id.Valida)
                novoIdEx = Etapa.Bolha;
            else if (id.Erro is not null)
                novoIdEx = id; // o erro só aparece se essa instrução chegar ao EX
            else
            {
                if (!_decodificadas.TryGetValue(id.Codigo, out var i))
                    _decodificadas[id.Codigo] = i = Decodificador.Decodificar(id.Codigo);
                novoIdEx = new Etapa { Pc = id.Pc, Codigo = id.Codigo, Inst = i, ProximoPrevisto = id.ProximoPrevisto };
                if (!i.Valida) novoIdEx.Erro = $"Instrução desconhecida 0x{id.Codigo:X8} em PC=0x{id.Pc:X5}";
            }

            // Conflito load-use: a instrução em EX é um load e esta precisa do valor dele.
            // O valor só sai do MEM no fim do próximo ciclo, então o ID espera um ciclo.
            bool bolha = novoIdEx.Valida && novoIdEx.Inst is { } nova && ex.Valida && ex.Tipo == TipoInstrucao.Load
                && ex.Inst!.Rd != 0
                && ((nova.UsaRs1 && nova.Rs1 == ex.Inst.Rd) || (nova.UsaRs2 && nova.Rs2 == ex.Inst.Rd));
            if (bolha)
            {
                BolhasLoadUse++;
                novoIdEx = Etapa.Bolha;
                novoIfId = _ifid; // a instrução fica no ID e a busca não anda
                if (Rastrear) eventos += " | bolha (load-use)";
            }
            else
            {
                if (novoIdEx.Valida && novoIdEx.Inst is { } d)
                {
                    novoIdEx.A = _x[d.Rs1]; // o WB já escreveu neste ciclo
                    novoIdEx.B = _x[d.Rs2];
                }
                novoIfId = Buscar();
            }
        }

        // ---- Interrupção: no fim do ciclo, descartando o que ainda não executou (IF e ID) ----
        bool ebreakNaFrente = novoExMem.EhEbreak || novoMemWb.EhEbreak;
        if (_bus.Irq && !TratandoInterrupcao && !Parada && !ebreakNaFrente)
        {
            int epc = novoIdEx.Valida ? novoIdEx.Pc : novoIfId.Valida ? novoIfId.Pc : Pc;
            if (novoIdEx.Valida) InstrucoesDescartadas++;
            if (novoIfId.Valida) InstrucoesDescartadas++;
            novoIdEx = Etapa.Bolha;
            novoIfId = Etapa.Bolha;
            Epc = epc;
            TratandoInterrupcao = true;
            _bus.LimparInterrupcao();
            Pc = Cpu.EnderecoTratador;
            InterrupcoesAtendidas++;
            if (Rastrear) eventos += $" | interrupção aceita: epc=0x{epc:X5}, desvia para 0x{Cpu.EnderecoTratador:X5}";
        }

        if (Rastrear)
            UltimaDescricao = $"ciclo {Ciclos,6}: IF {Texto(novoIfId)} | ID {Texto(_ifid)} | EX {Texto(_idex)} | MEM {Texto(_exmem)} | WB {Texto(_memwb)}{eventos}";

        _memwb = novoMemWb;
        _exmem = novoExMem;
        _idex = novoIdEx;
        _ifid = novoIfId;
        _parando = novoIdEx.EhEbreak || novoExMem.EhEbreak || novoMemWb.EhEbreak;
    }

    private static string Texto(Etapa e) => e.Valida ? $"0x{e.Pc:X5} {e.Texto}" : "--";

    /// <summary>IF: busca a instrução no PC. Um erro na busca só para a simulação se a instrução chegar ao EX.</summary>
    private Etapa Buscar()
    {
        var e = new Etapa { Pc = Pc };
        try
        {
            e.Codigo = _mem.BuscarInstrucao(Pc);
        }
        catch (SimuladorException erro)
        {
            e.Erro = $"Busca inválida em PC=0x{Pc:X5}: {erro.Message}";
        }
        e.ProximoPrevisto = Pc + 4;
        if (PrevisaoDeDesvio)
        {
            int k = (Pc >>> 2) & (EntradasBtb - 1);
            if (_btbPc[k] == Pc && _btbContador[k] >= 2) e.ProximoPrevisto = _btbAlvo[k];
        }
        Pc = e.ProximoPrevisto;
        return e;
    }

    /// <summary>Contador de 2 bits: sobe quando o desvio é tomado, desce quando não é (fica entre 0 e 3).</summary>
    private void AtualizarBtb(int pc, bool tomado, int alvo)
    {
        int k = (pc >>> 2) & (EntradasBtb - 1);
        if (_btbPc[k] != pc)
        {
            if (!tomado) return; // só guarda desvios que já foram tomados alguma vez
            _btbPc[k] = pc;
            _btbContador[k] = 2;
        }
        else
            _btbContador[k] = Math.Clamp(_btbContador[k] + (tomado ? 1 : -1), 0, 3);
        if (tomado) _btbAlvo[k] = alvo;
    }

    /// <summary>
    /// Adiantamento (forwarding): se uma instrução mais nova que ainda não chegou ao WB vai escrever
    /// no registrador, usa o valor dela em vez do que foi lido no ID. A mais recente (EX/MEM) tem prioridade.
    /// </summary>
    private int Adiantar(int reg, int valorLido)
    {
        if (reg == 0) return 0;
        if (_exmem.EscreveReg && _exmem.Inst!.Rd == reg)
        {
            if (_exmem.Tipo == TipoInstrucao.Load)
                throw new InvalidOperationException("Conflito load-use sem bolha (erro do simulador)");
            Adiantamentos++;
            return _exmem.Resultado;
        }
        if (_memwb.EscreveReg && _memwb.Inst!.Rd == reg)
        {
            Adiantamentos++;
            return _memwb.Resultado;
        }
        return valorLido;
    }

    private static Etapa Copiar(Etapa e) => new()
    {
        Pc = e.Pc, Codigo = e.Codigo, Inst = e.Inst, Erro = e.Erro,
        A = e.A, B = e.B, Resultado = e.Resultado, ValorStore = e.ValorStore, ProximoPrevisto = e.ProximoPrevisto
    };
}
