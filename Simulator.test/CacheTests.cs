using Simulador.Core;
using static Simulador.Tests.Montador;

namespace Simulador.Tests;

/// <summary>Extra: memória cache de 256 linhas entre a CPU e o barramento, controlada pela MMU.</summary>
public class CacheTests
{
    private static (Mmu mmu, Bus bus) Nova(ConfiguracaoCache config)
    {
        var bus = new Bus(new Memory());
        return (new Mmu(bus, config), bus);
    }

    [Fact]
    public void ConfiguracaoPadraoTem256LinhasDe16Bytes()
    {
        var (mmu, _) = Nova(ConfiguracaoCache.Direta);
        Assert.Equal(256, mmu.Cache.Todas.Count());
        Assert.Equal(256, mmu.Cache.Conjuntos.Length);        // direta: um conjunto por linha
        Assert.Equal(64, new Cache(ConfiguracaoCache.QuatroVias).Conjuntos.Length);
        Assert.Single(new Cache(ConfiguracaoCache.Associativa).Conjuntos);
    }

    [Fact]
    public void EnderecoSeDivideEmTagConjuntoEDeslocamento()
    {
        var (mmu, _) = Nova(ConfiguracaoCache.Direta); // 16 bytes: 4 bits; 256 conjuntos: 8 bits
        var (tag, conjunto, deslocamento) = mmu.Dividir(0x12345);
        Assert.Equal(0x12345 & 0xF, deslocamento);
        Assert.Equal((0x12345 >> 4) & 0xFF, conjunto);
        Assert.Equal(0x12345 >> 12, tag);
    }

    [Fact]
    public void PrimeiraLeituraDoBlocoFalhaEAsOutrasAcertam()
    {
        var (mmu, bus) = Nova(ConfiguracaoCache.Direta);
        bus.Memoria.EscreverPalavra(0x100, 11);
        bus.Memoria.EscreverPalavra(0x10C, 44);

        Assert.Equal(11, mmu.Ler(0x100, 4));  // falha: traz o bloco 0x100-0x10F
        Assert.Equal(44, mmu.Ler(0x10C, 4));  // acerto
        Assert.Equal(0, mmu.Ler(0x104, 4));   // acerto

        Assert.Equal(1, mmu.Falhas);
        Assert.Equal(2, mmu.Acertos);
        Assert.Equal(4, bus.Leituras);        // o bloco veio em 4 palavras pelo barramento
    }

    [Fact]
    public void MapeamentoDiretoSofreComConflitoEQuatroViasNao()
    {
        // 0x0000 e 0x1000 caem no mesmo conjunto da cache direta (diferem só na tag).
        var (direta, _) = Nova(ConfiguracaoCache.Direta);
        var (quatro, _) = Nova(ConfiguracaoCache.QuatroVias);
        for (int k = 0; k < 10; k++)
        {
            direta.Ler(0x0000, 4); direta.Ler(0x1000, 4);
            quatro.Ler(0x0000, 4); quatro.Ler(0x1000, 4);
        }
        Assert.Equal(20, direta.Falhas);  // um expulsa o outro toda vez
        Assert.Equal(2, quatro.Falhas);   // cada um na sua via
    }

    [Fact]
    public void LruEFifoEscolhemVitimasDiferentes()
    {
        // 2 vias, mesmo conjunto: A B A C A. No LRU, C expulsa B (A foi usado há pouco).
        // No FIFO, C expulsa A (chegou primeiro), e o último A falha.
        int A = 0x0000, B = 0x0800, C = 0x1000; // 128 conjuntos de 16 bytes: mesmo conjunto
        var (lru, _) = Nova(new ConfiguracaoCache(Vias: 2, Politica: PoliticaSubstituicao.Lru));
        var (fifo, _) = Nova(new ConfiguracaoCache(Vias: 2, Politica: PoliticaSubstituicao.Fifo));
        foreach (int e in new[] { A, B, A, C, A })
        {
            lru.Ler(e, 4);
            fifo.Ler(e, 4);
        }
        Assert.Equal(2, lru.Acertos);
        Assert.Equal(1, fifo.Acertos);
    }

    [Fact]
    public void WriteBackSoGravaNaMemoriaQuandoALinhaSai()
    {
        var (mmu, bus) = Nova(ConfiguracaoCache.Direta);
        mmu.Escrever(0x200, 0x1234, 4);
        Assert.Equal(0, bus.Memoria.LerPalavra(0x200));       // ainda só na cache
        Assert.Equal(0x1234, mmu.Ler(0x200, 4));

        mmu.Ler(0x1200, 4);                                   // mesmo conjunto: expulsa a linha suja

        Assert.Equal(0x1234, bus.Memoria.LerPalavra(0x200));
        Assert.Equal(1, mmu.EscritasDeVolta);
    }

    [Fact]
    public void EsvaziarDevolveAsLinhasSujas()
    {
        var (mmu, bus) = Nova(ConfiguracaoCache.QuatroVias);
        mmu.Escrever(0x300, 7, 1);
        mmu.Escrever(0x302, 0x0909, 2);
        mmu.Esvaziar();
        Assert.Equal(0x09090007, bus.Memoria.LerPalavra(0x300));
    }

    [Fact]
    public void VramEEsNaoPassamPelaCache()
    {
        var (mmu, bus) = Nova(ConfiguracaoCache.Direta);
        mmu.Escrever(Memory.VramInicio, 0x41, 4);
        Assert.Equal(0x41, bus.Memoria.LerPalavra(Memory.VramInicio)); // na hora, para a tela ver
        Assert.Equal(0, mmu.Acessos);
        Assert.Equal(1, mmu.AcessosSemCache);
    }

    [Fact]
    public void AcessoDesalinhadoNaCacheTambemDaErro()
    {
        var (mmu, _) = Nova(ConfiguracaoCache.Direta);
        Assert.Throws<SimuladorException>(() => mmu.Ler(0x102, 4));
        Assert.Throws<SimuladorException>(() => mmu.Escrever(0x101, 1, 2));
    }

    [Fact]
    public void LeituraDeByteEMeiaPalavraVemSemSinal()
    {
        var (mmu, bus) = Nova(ConfiguracaoCache.Direta);
        bus.Memoria.EscreverPalavra(0x40, unchecked((int)0x80FF7F01));
        Assert.Equal(0x01, mmu.Ler(0x40, 1));
        Assert.Equal(0xFF, mmu.Ler(0x42, 1));
        Assert.Equal(0x80FF, mmu.Ler(0x42, 2));
    }

    [Fact]
    public void ConfiguracaoInvalidaDaErro()
    {
        Assert.Throws<ArgumentException>(() => new Cache(new ConfiguracaoCache(Linhas: 200)));
        Assert.Throws<ArgumentException>(() => new Cache(new ConfiguracaoCache(BytesPorBloco: 2)));
    }

    public static IEnumerable<object[]> Configuracoes() =>
    [
        [ConfiguracaoCache.Direta],
        [ConfiguracaoCache.QuatroVias],
        [ConfiguracaoCache.QuatroVias with { Politica = PoliticaSubstituicao.Fifo }],
        [ConfiguracaoCache.Associativa],
        [new ConfiguracaoCache(Linhas: 16, BytesPorBloco: 4, Vias: 2)], // bem pequena: muita substituição
    ];

    [Theory]
    [MemberData(nameof(Configuracoes))]
    public void ProgramaDeTesteDaOMesmoResultadoComCache(ConfiguracaoCache config)
    {
        int[] programa = Computador.LerHexTexto(ProgramaTeste.Hex);
        var sem = new Computador(0) { IntervaloInterrupcao = 0 };
        var com = new Computador(0, new ConfiguracaoComputador { Cache = config }) { IntervaloInterrupcao = 0 };
        sem.Carregar(0, programa);
        com.Carregar(0, programa);

        Assert.True(sem.Executar(2_000_000));
        Assert.True(com.Executar(2_000_000)); // o Executar esvazia a cache no fim

        for (int r = 0; r < 32; r++) Assert.Equal(sem.Cpu[r], com.Cpu[r]);
        for (int e = 0; e < Memory.ReservadoInicio; e += 4)
            Assert.Equal(sem.Memoria.LerPalavra(e), com.Memoria.LerPalavra(e));
        Assert.True(com.Mmu!.Acessos > 0);
    }

    [Fact]
    public void CacheDiminuiOTrafegoNoBarramento()
    {
        int[] programa = Computador.LerHexTexto(ProgramaTeste.Hex);
        var sem = new Computador(0) { IntervaloInterrupcao = ProgramaTeste.IntervaloInterrupcao };
        var com = new Computador(0, new ConfiguracaoComputador { Cache = ConfiguracaoCache.QuatroVias })
            { IntervaloInterrupcao = ProgramaTeste.IntervaloInterrupcao };
        sem.Carregar(0, programa);
        com.Carregar(0, programa);
        sem.Executar(2_000_000);
        com.Executar(2_000_000);

        long trafegoSem = sem.Barramento.Leituras + sem.Barramento.Escritas;
        long trafegoCom = com.Barramento.Leituras + com.Barramento.Escritas;
        Assert.True(trafegoCom * 4 < trafegoSem, $"com cache {trafegoCom}, sem cache {trafegoSem}");
        Assert.True(com.Mmu!.TaxaDeAcerto > 0.95, $"acertos: {com.Mmu.TaxaDeAcerto}");
    }

    [Fact]
    public void CpuComCacheExecutaLoadsEStores()
    {
        var c = new Computador(0, new ConfiguracaoComputador { Cache = ConfiguracaoCache.Direta });
        c.Carregar(0, new Montador()
            .Lui(S0, 0x2)
            .Addi(T0, Zero, -5)
            .Sw(T0, 0, S0)
            .Sb(T0, 5, S0)
            .Lw(A0, 0, S0)
            .Lbu(A1, 5, S0)
            .Lb(A2, 5, S0)
            .Ebreak()
            .Montar());
        Assert.True(c.Executar(100));
        Assert.Equal(-5, c.Cpu[A0]);
        Assert.Equal(0xFB, c.Cpu[A1]);
        Assert.Equal(-5, c.Cpu[A2]);
        Assert.Equal(-5, c.Memoria.LerPalavra(0x2000)); // escrito de volta no fim
    }
}
