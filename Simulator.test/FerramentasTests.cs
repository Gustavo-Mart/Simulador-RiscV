using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Extensão M, desmontador, montador de texto e leitura das opções.</summary>
public class FerramentasTests
{
    // ---------- extensão M ----------

    [Theory]
    [InlineData(AluOp.Mul, 7, -3, -21)]
    [InlineData(AluOp.Mul, 0x10000, 0x10000, 0)]                 // estoura: ficam os 32 bits de baixo
    [InlineData(AluOp.Mulh, 0x10000, 0x10000, 1)]                // os 32 bits de cima
    [InlineData(AluOp.Mulh, -1, -1, 0)]
    [InlineData(AluOp.Mulhu, -1, -1, -2)]                        // 0xFFFFFFFF x 0xFFFFFFFF
    [InlineData(AluOp.Mulhsu, -1, -1, -1)]
    [InlineData(AluOp.Div, -7, 2, -3)]                           // arredonda para zero
    [InlineData(AluOp.Div, 5, 0, -1)]                            // divisão por zero: -1
    [InlineData(AluOp.Div, int.MinValue, -1, int.MinValue)]      // estouro
    [InlineData(AluOp.Divu, -1, 2, 0x7FFFFFFF)]
    [InlineData(AluOp.Divu, 5, 0, -1)]
    [InlineData(AluOp.Rem, -7, 2, -1)]                           // o sinal segue o dividendo
    [InlineData(AluOp.Rem, 5, 0, 5)]                             // resto por zero: o próprio dividendo
    [InlineData(AluOp.Rem, int.MinValue, -1, 0)]
    [InlineData(AluOp.Remu, -1, 10, 5)]                          // 4294967295 % 10
    public void ExtensaoMSegueAEspecificacao(AluOp op, int a, int b, int esperado)
    {
        Assert.Equal(esperado, Alu.Executar(op, a, b));
    }

    [Fact]
    public void CpuExecutaMulEDiv()
    {
        var cpu = new Montador()
            .Addi(T0, Zero, 12)
            .Addi(T1, Zero, -5)
            .Mul(A0, T0, T1)
            .Div(A1, A0, T0)
            .Rem(A2, T0, T1)
            .Ebreak()
            .Rodar();
        Assert.Equal(-60, cpu[A0]);
        Assert.Equal(-5, cpu[A1]);
        Assert.Equal(2, cpu[A2]);
    }

    [Fact]
    public void TipoRComFunct7DesconhecidoDaErro()
    {
        int invalida = 0b0000010 << 25 | T1 << 20 | T0 << 15 | A0 << 7 | Cpu.OpR;
        var m = new Montador().Palavra(invalida).Ebreak();
        Assert.Throws<SimuladorException>(() => m.Rodar());
    }

    // ---------- desmontador e montador de texto ----------

    [Theory]
    [InlineData("add a0, a1, a2")]
    [InlineData("sub t0, t1, t2")]
    [InlineData("mulhu s2, s3, a7")]
    [InlineData("addi a0, a0, -1")]
    [InlineData("slti t0, zero, 2047")]
    [InlineData("srai a1, a1, 31")]
    [InlineData("slli a1, a1, 3")]
    [InlineData("cpop a0, t0")]
    [InlineData("lw ra, 12(sp)")]
    [InlineData("lbu a1, -2(a0)")]
    [InlineData("sh a0, 6(s0)")]
    [InlineData("sb t1, 399(a1)")]
    [InlineData("beq t0, t1, +16")]
    [InlineData("bgeu a0, zero, -8")]
    [InlineData("jal ra, +40")]
    [InlineData("jal zero, -2048")]
    [InlineData("jalr zero, 0(ra)")]
    [InlineData("lui a0, 0x80")]
    [InlineData("auipc ra, 0x0")]
    [InlineData("ebreak")]
    [InlineData("ecall")]
    [InlineData("mret")]
    public void MontarEDesmontarVoltamAoMesmoTexto(string texto)
    {
        Assert.Equal(texto, Desmontador.Desmontar(MontadorDeTexto.Montar(texto)));
    }

    [Fact]
    public void MontadorDeTextoGeraOMesmoCodigoQueOMontadorDosTestes()
    {
        int[] esperado = new Montador()
            .Addi(A0, Zero, 5).Lw(T0, 8, Sp).Sw(T0, -4, S0).Cpop(A1, T0).Lui(S0, 0x80).Jalr(Zero, 0, Ra).Ebreak()
            .Montar();
        string[] textos = ["addi a0, zero, 5", "lw t0, 8(sp)", "sw t0, -4(s0)", "cpop a1, t0", "lui s0, 0x80", "ret", "ebreak"];
        Assert.Equal(esperado, textos.Select(MontadorDeTexto.Montar).ToArray());
    }

    [Fact]
    public void DesmontadorMostraODestinoDoDesvioQuandoSabeOPc()
    {
        int beq = MontadorDeTexto.Montar("beq t0, t1, +16");
        Assert.Equal("beq t0, t1, +16   # 0x00050", Desmontador.Desmontar(beq, 0x40));
        Assert.Equal(".word 0xFFFFFFFF", Desmontador.Desmontar(-1));
    }

    [Theory]
    [InlineData("addi a0, a0, 5000")]   // imediato grande demais
    [InlineData("add a0, a1")]          // falta operando
    [InlineData("lw a0, a1")]           // falta o (registrador)
    [InlineData("beq t0, t1, 3")]       // deslocamento ímpar
    [InlineData("xyz a0, a1, a2")]      // instrução que não existe
    [InlineData("add a0, a1, x32")]     // registrador que não existe
    public void TextoInvalidoDaErro(string texto)
    {
        Assert.Throws<SimuladorException>(() => MontadorDeTexto.Montar(texto));
    }

    [Fact]
    public void DecodificadorReconheceCadaFamilia()
    {
        Assert.Equal(TipoInstrucao.Alu, Decodificador.Decodificar(MontadorDeTexto.Montar("mul a0, a1, a2")).Tipo);
        Assert.Equal(TipoInstrucao.Load, Decodificador.Decodificar(MontadorDeTexto.Montar("lh a0, 2(a1)")).Tipo);
        Assert.Equal(TipoInstrucao.Invalida, Decodificador.Decodificar(0).Tipo);
        var cpop = Decodificador.Decodificar(MontadorDeTexto.Montar("cpop a0, a1"));
        Assert.Equal(AluOp.Cpop, cpop.Op);
        Assert.False(cpop.UsaRs2); // o campo rs2 do cpop é parte do código, não um registrador
    }

    // ---------- opções da linha de comando ----------

    [Fact]
    public void OpcoesPadraoRodamOProgramaDeTeste()
    {
        var o = Opcoes.Ler([]);
        Assert.True(o.ProgramaDeTeste);
        Assert.False(o.Pipeline);
        Assert.Null(o.Cache);
        Assert.Equal('i', o.Tecla);
    }

    [Fact]
    public void OpcoesDeHardwareMontamAConfiguracao()
    {
        var o = Opcoes.Ler(["--previsao", "--cache=2vias", "--substituicao=fifo", "--bloco=32", "--tecla=k", "--teclas=k@100,q@500", "--irq=0"]);
        var c = o.Configuracao;
        Assert.True(c.Pipeline);
        Assert.True(c.PrevisaoDeDesvio);
        Assert.Equal(new ConfiguracaoCache(256, 32, 2, PoliticaSubstituicao.Fifo), c.Cache);
        Assert.Equal('k', c.TeclaDeInterrupcao);
        Assert.Equal(new List<(long, char)> { (100, 'k'), (500, 'q') }, o.Teclas);
        Assert.Equal(0, o.Irq);
    }

    [Fact]
    public void CacheAssociativaUsaTodasAsLinhasComoVias()
    {
        Assert.Equal(256, Opcoes.Ler(["--cache=associativa"]).Cache!.Vias);
        Assert.Equal(1, Opcoes.Ler(["--cache=direta"]).Cache!.Vias);
        Assert.Equal(4, Opcoes.Ler(["--cache"]).Cache!.Vias);
    }

    [Theory]
    [InlineData("--nada")]
    [InlineData("--cache=7vias")]
    [InlineData("--video=-1")]
    [InlineData("--teclas=abc")]
    [InlineData("--linhas=100")]
    public void OpcaoInvalidaDaErro(string arg)
    {
        Assert.Throws<ArgumentException>(() => Opcoes.Ler([arg]));
    }

    [Fact]
    public void DoisProgramasAoMesmoTempoDaErro()
    {
        Assert.Throws<ArgumentException>(() => Opcoes.Ler(["--demo", "--teclado"]));
    }
}
