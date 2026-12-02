namespace Simulador.Core;

public enum AluOp
{
    Add, Sub, Sll, Slt, Sltu, Xor, Srl, Sra, Or, And, Cpop,
    // Extensão M (multiplicação e divisão): não é pedida no enunciado, mas deixa o
    // simulador rodar programas compilados com * e /, como pode ser o benchmark.
    Mul, Mulh, Mulhsu, Mulhu, Div, Divu, Rem, Remu
}

/// <summary>Unidade Lógica e Aritmética.</summary>
public static class Alu
{
    public static int Executar(AluOp op, int a, int b)
    {
        int shamt = b & 0x1F; // deslocamento usa só os 5 bits menores
        return op switch
        {
            AluOp.Add => a + b,
            AluOp.Sub => a - b,
            AluOp.Sll => a << shamt,
            AluOp.Slt => a < b ? 1 : 0,               // com sinal
            AluOp.Sltu => (uint)a < (uint)b ? 1 : 0,   // sem sinal
            AluOp.Xor => a ^ b,
            AluOp.Srl => a >>> shamt,                 // lógico: entra 0
            AluOp.Sra => a >> shamt,                  // aritmético: repete o sinal
            AluOp.Or => a | b,
            AluOp.And => a & b,
            AluOp.Cpop => ContarUns(a),               // POPCNT (grupo 4): b não é usado

            AluOp.Mul => a * b,                                         // 32 bits de baixo
            AluOp.Mulh => (int)(((long)a * b) >> 32),                    // 32 de cima, com sinal x com sinal
            AluOp.Mulhsu => (int)(((long)a * (long)(uint)b) >> 32),      // com sinal x sem sinal
            AluOp.Mulhu => (int)(((ulong)(uint)a * (uint)b) >> 32),      // sem sinal x sem sinal
            // Divisão por zero não para o processador no RISC-V: o resultado é definido.
            AluOp.Div => b == 0 ? -1 : (a == int.MinValue && b == -1) ? int.MinValue : a / b,
            AluOp.Divu => b == 0 ? -1 : (int)((uint)a / (uint)b),
            AluOp.Rem => b == 0 ? a : (a == int.MinValue && b == -1) ? 0 : a % b,
            AluOp.Remu => b == 0 ? a : (int)((uint)a % (uint)b),
            _ => throw new ArgumentOutOfRangeException(nameof(op))
        };
    }

    public static bool Zero(int resultado) => resultado == 0;

    /// <summary>Conta quantos bits valem 1 no valor (POPCNT, chamada de cpop no RISC-V).</summary>
    public static int ContarUns(int valor)
    {
        uint v = (uint)valor; // sem sinal: o deslocamento traz zeros pela esquerda
        int uns = 0;
        while (v != 0)
        {
            uns += (int)(v & 1); // soma o bit menos significativo
            v >>= 1;             // e descarta esse bit
        }
        return uns;
    }
}
