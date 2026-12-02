"""
Compila programas em C (ou Assembly) para o simulador.

Sem argumentos, compila os dois programas que vêm embutidos no simulador:
  teste.c   -> teste.hex,   teste.lst   e ../Simulator.core/ProgramaTeste.cs
  teclado.c -> teclado.hex, teclado.lst e ../Simulator.core/ProgramaTeclado.cs

Com um arquivo, compila só ele (útil para o benchmark do professor):
  python compilar.py bench.c          -> bench.hex e bench.lst
  python compilar.py bench.c --m      -> o mesmo, liberando multiplicação e divisão (extensão M)

O programa precisa ter um _start no começo (veja teste.c) e terminar com ebreak.
O .lst (listagem em Assembly) só é gerado se o llvm-objdump estiver instalado.

Precisa do compilador zig, que traz um clang capaz de gerar RISC-V:
  pip install ziglang
"""
import os
import shutil
import struct
import subprocess
import sys

PASTA = os.path.dirname(os.path.abspath(__file__))
NUCLEO = os.path.join(PASTA, "..", "Simulator.core")
ZIG = [sys.executable, "-m", "ziglang"]

# Programas embutidos: (fonte, classe C#, intervalo padrão do temporizador, descrição)
EMBUTIDOS = [
    ("teste.c", "ProgramaTeste", 500, "Programa de teste escrito em C (programa-teste/teste.c) e compilado para RV32I."),
    ("teclado.c", "ProgramaTeclado", 0, "Demonstração da interrupção de teclado (programa-teste/teclado.c)."),
]


def flags(com_m):
    # RV32I puro (sem C). Com --m, também a extensão M. O cpop é liberado só dentro da função popcnt.
    return [
        "-target", "riscv32-freestanding-none",
        "-mcpu=generic_rv32" + ("+m" if com_m else ""),
        "-Os", "-g",              # -g só mantém os nomes das funções para a listagem
        "-ffreestanding", "-nostdlib", "-fno-builtin",
        "-mno-relax",
        "-T", os.path.join(PASTA, "link.ld"),
    ]


def rodar(comando):
    print(" ".join(comando))
    subprocess.run(comando, cwd=PASTA, check=True)


def para_hex(binario):
    """Uma palavra de 32 bits por linha. Sequências longas de zeros viram uma linha @endereço."""
    binario += b"\0" * (-len(binario) % 4)
    palavras = struct.unpack(f"<{len(binario) // 4}I", binario)
    linhas = []
    k = 0
    while k < len(palavras):
        fim = k
        while fim < len(palavras) and palavras[fim] == 0:
            fim += 1
        if fim - k >= 8 and fim < len(palavras):
            linhas.append(f"@{fim * 4:05X}")
            k = fim
            continue
        linhas.append(f"{palavras[k]:08X}")
        k += 1
    return linhas


def compilar(fonte, com_m=False):
    """Compila e devolve as linhas do .hex. Gera <nome>.hex e, se der, <nome>.lst ao lado da fonte."""
    base = os.path.splitext(os.path.abspath(fonte))[0]
    elf, binario = base + ".elf", base + ".bin"
    rodar(ZIG + ["cc", *flags(com_m), "-o", elf, os.path.abspath(fonte)])
    rodar(ZIG + ["objcopy", "-O", "binary", elf, binario])
    with open(binario, "rb") as f:
        linhas = para_hex(f.read())

    cabecalho = [
        f"# {os.path.basename(fonte)} compilado para o simulador (gerado por compilar.py)",
        "# Uma palavra de 32 bits por linha, a partir do endereço 0x00000.",
        "# @endereço pula para esse endereço (o espaço no meio fica com zeros).",
    ]
    with open(base + ".hex", "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(cabecalho + linhas) + "\n")

    llvm_objdump = shutil.which("llvm-objdump")
    if llvm_objdump:
        lst = subprocess.run([llvm_objdump, "-d", "--mattr=+zbb,+m", "--no-show-raw-insn", "-M", "no-aliases", elf],
                             capture_output=True, text=True, check=True).stdout
        lst = lst.replace(elf, os.path.basename(elf))
        llvm_nm = shutil.which("llvm-nm")
        if llvm_nm:
            simbolos = subprocess.run([llvm_nm, "-n", elf], capture_output=True, text=True, check=True).stdout
            lst += "\nEndereços das funções e variáveis (llvm-nm):\n" + "".join(
                linha + "\n" for linha in simbolos.splitlines() if not linha.split()[-1].startswith(".L"))
        with open(base + ".lst", "w", encoding="utf-8", newline="\n") as f:
            f.write(lst)

    os.remove(binario)
    os.remove(elf)
    print(f"Pronto: {len(linhas)} linhas em {os.path.basename(base)}.hex")
    return linhas


def escrever_cs(classe, descricao, intervalo, linhas):
    with open(os.path.join(NUCLEO, classe + ".cs"), "w", encoding="utf-8-sig", newline="\r\n") as f:
        f.write("namespace Simulador.Core;\n\n")
        f.write("/// <summary>\n")
        f.write(f"/// {descricao}\n")
        f.write("/// Arquivo gerado por programa-teste/compilar.py: não editar à mão.\n")
        f.write("/// </summary>\n")
        f.write(f"public static class {classe}\n{{\n")
        f.write("    /// <summary>De quantas em quantas instruções o temporizador pede interrupção (0 = desligado).</summary>\n")
        f.write(f"    public const int IntervaloInterrupcao = {intervalo};\n\n")
        f.write('    public const string Hex = """\n')
        for linha in linhas:
            f.write(f"        {linha}\n")
        f.write('        """;\n}\n')


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    com_m = "--m" in sys.argv
    if args:
        for fonte in args:
            compilar(fonte, com_m)
        return
    for fonte, classe, intervalo, descricao in EMBUTIDOS:
        linhas = compilar(os.path.join(PASTA, fonte))
        escrever_cs(classe, descricao, intervalo, linhas)


if __name__ == "__main__":
    main()
