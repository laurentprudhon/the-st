using System.Collections.Immutable;
using System.Globalization;
using TheST.Machine;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Debugger;

/// <summary>One instruction as the debugger shows it: its address, the words it is made of and its text.</summary>
public readonly record struct DecodedInstruction(uint Address, ImmutableArray<ushort> Words, string Text)
{
    /// <summary>The instruction's words as spaced hex — the text's companion.</summary>
    public string Hex => string.Join(" ", Words.Select(word => word.ToString("X4", CultureInfo.InvariantCulture)));

    /// <summary>One line: address, words, text.</summary>
    public override string ToString() =>
        $"{Address.ToString("X6", CultureInfo.InvariantCulture)}: {Hex,-14} {Text}";
}

/// <summary>
/// The debugger's small 68000 text formatter — <see cref="CpuView.NextInstruction"/>'s text.
///
/// <para>It is a formatter over the machine's own graded decode (<see cref="M68000.Decode.TryDecode"/>),
/// never a second decoder: the family, size and operands are the decode's; this file only spells the
/// family's syntax, reads the extension words through the machine view's side-effect-free memory map
/// and prints them. The full annotated listing (labels, traps, symbols, re-encode gate) is Layer 2's
/// analysis pipeline (design/analysis-toolchain.md §4.2, S3); this is the debugger's next-instruction
/// line, deliberately small.</para>
/// </summary>
public static class InstructionText
{
    static readonly string[] Conditions =
    [
        "t", "f", "hi", "ls", "cc", "cs", "ne", "eq", "vc", "vs", "pl", "mi", "ge", "lt", "gt", "le"
    ];

    /// <summary>Format the instruction at <paramref name="address"/> as the live memory holds it.</summary>
    public static DecodedInstruction Format(MachineView view, uint address)
    {
        ArgumentNullException.ThrowIfNull(view);
        ushort opcode = view.ReadWord(address);
        var reader = new Reader(view, address, opcode);
        string text = Format(reader, opcode, address);
        return new DecodedInstruction(address, reader.Words.ToImmutableArray(), text);
    }

    static string Format(Reader reader, ushort opcode, uint address)
    {
        M68000.Decode.TryDecode(opcode, out M68000.Decoded decoded);
        M68000.Family family = decoded.Family;
        string size = Size(decoded.Size);
        int opmode = (opcode >> 6) & 7;
        int line = opcode >> 12;
        int cond = (opcode >> 8) & 0xF;

        switch (family)
        {
            case M68000.Family.Move:
            case M68000.Family.Movea:
            {
                // line 1/2/3: size in bits 13-12, source EA bits 5-0, destination mode 8-6 / register 11-9
                string moveSize = ((opcode >> 12) & 3) switch { 1 => "b", 3 => "w", _ => "l" };
                int srcMode = (opcode >> 3) & 7;
                int srcReg = opcode & 7;
                int dstMode = (opcode >> 6) & 7;
                int dstReg = (opcode >> 9) & 7;
                string src = Ea(reader, srcMode, srcReg, moveSize);
                string dst = Ea(reader, dstMode, dstReg, moveSize);
                string mnemonic = family == M68000.Family.Movea ? "movea" : "move";
                return $"{mnemonic}.{moveSize} {src},{dst}";
            }

            case M68000.Family.Moveq:
                return $"moveq #${(opcode & 0xFF).ToString("X2", CultureInfo.InvariantCulture)},d{((opcode >> 9) & 7)}";

            case M68000.Family.Lea:
            {
                string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, "l");
                return $"lea {ea},a{(opcode >> 9) & 7}";
            }

            case M68000.Family.Pea:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                return $"pea {Ea(reader, mode, reg, "l")}";
            }

            case M68000.Family.Movem:
                return FormatMovem(reader, opcode);

            case M68000.Family.Exg:
            {
                int mode = (opcode >> 3) & 0x1F;
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                return mode switch
                {
                    0x08 => $"exg.l d{rx},d{ry}",
                    0x09 => $"exg.l a{rx},a{ry}",
                    0x11 => $"exg.l d{rx},a{ry}",
                    _ => $"exg.l d{rx},d{ry}"
                };
            }

            case M68000.Family.Swap:
                return $"swap d{opcode & 7}";

            case M68000.Family.Link:
            {
                short disp = (short)reader.NextWord();
                return $"link a{opcode & 7},#{disp.ToString(CultureInfo.InvariantCulture)}";
            }

            case M68000.Family.Unlk:
                return $"unlk a{opcode & 7}";

            case M68000.Family.MoveUsp:
            case M68000.Family.MoveFromSr:
            case M68000.Family.MoveToSr:
            case M68000.Family.MoveToCcr:
            {
                if (family == M68000.Family.MoveUsp)
                {
                    return (opcode & 0x0040) != 0
                        ? $"move.l a{opcode & 7},usp"
                        : $"move.l usp,a{opcode & 7}";
                }

                string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, "w");
                return family switch
                {
                    M68000.Family.MoveToSr => $"move.w {ea},sr",
                    M68000.Family.MoveFromSr => $"move.w sr,{ea}",
                    _ => $"move.w {ea},ccr"
                };
            }

            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Cmpi:
            {
                string name = family.ToString().ToLowerInvariant();
                string imm = Immediate(reader, decoded.Size);
                string dst = Ea(reader, (opcode >> 3) & 7, opcode & 7, size);
                return $"{name}{sizeToken(decoded.Size)} {imm},{dst}";
            }

            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Cmp:
            case M68000.Family.Eor:
            {
                string name = family.ToString().ToLowerInvariant();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                bool toMemory = opmode >= 4 && family != M68000.Family.Cmp;
                if (family == M68000.Family.Cmp)
                {
                    // CMP <ea>,Dn
                    return $"cmp{sizeToken(decoded.Size)} {Ea(reader, mode, reg, size)},d{(opcode >> 9) & 7}";
                }

                if (family == M68000.Family.Eor)
                {
                    // EOR Dn,<ea>
                    return $"eor{sizeToken(decoded.Size)} d{(opcode >> 9) & 7},{Ea(reader, mode, reg, size)}";
                }

                if (toMemory)
                {
                    return $"{name}{sizeToken(decoded.Size)} d{(opcode >> 9) & 7},{Ea(reader, mode, reg, size)}";
                }

                return $"{name}{sizeToken(decoded.Size)} {Ea(reader, mode, reg, size)},d{(opcode >> 9) & 7}";
            }

            case M68000.Family.Addq:
            case M68000.Family.Subq:
            {
                string name = family == M68000.Family.Addq ? "addq" : "subq";
                int data = (opcode >> 9) & 7;
                if (data == 0) data = 8;
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                if (mode == 1)
                {
                    return $"{name}.l #{data},a{reg}";
                }

                return $"{name}{sizeToken(decoded.Size)} #{data},{Ea(reader, mode, reg, size)}";
            }

            case M68000.Family.Addx:
            case M68000.Family.Subx:
            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
            case M68000.Family.Nbcd:
            {
                string name = family.ToString().ToLowerInvariant();
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                bool memory = (opcode & 8) != 0;
                if (family == M68000.Family.Nbcd)
                {
                    return $"nbcd{sizeToken(decoded.Size)} {Ea(reader, (opcode >> 3) & 7, opcode & 7, size)}";
                }

                if (memory)
                {
                    string a = family is M68000.Family.Abcd or M68000.Family.Sbcd ? "-(a" + ry + "),-(a" + rx + ")" : "-(a" + ry + "),-(a" + rx + ")";
                    return $"{name}{sizeToken(decoded.Size)} {a}";
                }

                return $"{name}{sizeToken(decoded.Size)} d{ry},d{rx}";
            }

            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
            case M68000.Family.Tas:
            {
                string name = family.ToString().ToLowerInvariant();
                return $"{name}{sizeToken(decoded.Size)} {Ea(reader, (opcode >> 3) & 7, opcode & 7, size)}";
            }

            case M68000.Family.Ext:
            {
                int reg = opcode & 7;
                int mode = (opcode >> 6) & 7;
                return mode == 2 ? $"ext.w d{reg}" : $"ext.l d{reg}";
            }

            case M68000.Family.Asl:
            case M68000.Family.Asr:
            case M68000.Family.Lsl:
            case M68000.Family.Lsr:
            case M68000.Family.Rol:
            case M68000.Family.Ror:
            case M68000.Family.Roxl:
            case M68000.Family.Roxr:
            {
                string name = family.ToString().ToLowerInvariant();
                bool left = family is M68000.Family.Asl or M68000.Family.Lsl or M68000.Family.Rol or M68000.Family.Roxl;
                bool memory = ((opcode >> 7) & 3) == 1 && ((opcode >> 3) & 7) == 0 && ((opcode >> 6) & 3) == 3;
                if (memory)
                {
                    string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, "w");
                    return $"{name}.w {ea}";
                }

                int count = (opcode >> 9) & 7;
                bool byRegister = (opcode & 0x20) != 0;
                string amount = byRegister ? $"d{count}" : $"#{(count == 0 ? 8 : count)}";
                return $"{name}{sizeToken(decoded.Size)} {amount},d{opcode & 7}";
            }

            case M68000.Family.Btst:
            case M68000.Family.Bchg:
            case M68000.Family.Bclr:
            case M68000.Family.Bset:
            {
                string name = family.ToString().ToLowerInvariant();
                bool dynamic = (opcode & 0x0100) != 0;
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                string ea = Ea(reader, mode, reg, mode == 0 ? "l" : "b");
                string suffix = mode == 0 ? ".l" : ".b";
                if (dynamic)
                {
                    return $"{name}{suffix} d{(opcode >> 9) & 7},{ea}";
                }

                ushort bit = reader.NextWord();
                return $"{name}{suffix} #{bit.ToString(CultureInfo.InvariantCulture)},{ea}";
            }

            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Bsr:
            {
                string mnemonic = family switch
                {
                    M68000.Family.Bra => "bra",
                    M68000.Family.Bsr => "bsr",
                    _ => "b" + Conditions[cond]
                };
                int disp8 = (sbyte)(opcode & 0xFF);
                if (disp8 == 0)
                {
                    short disp = (short)reader.NextWord();
                    uint target = unchecked((uint)(address + 2 + disp));
                    return $"{mnemonic}.w ${target.ToString("X6", CultureInfo.InvariantCulture)}";
                }

                uint shortTarget = unchecked((uint)(address + 2 + disp8));
                return $"{mnemonic}.s ${shortTarget.ToString("X6", CultureInfo.InvariantCulture)}";
            }

            case M68000.Family.Dbcc:
            {
                short disp = (short)reader.NextWord();
                uint target = unchecked((uint)(address + 2 + disp));
                return $"db{Conditions[cond]} d{opcode & 7},${target.ToString("X6", CultureInfo.InvariantCulture)}";
            }

            case M68000.Family.Scc:
            {
                string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, "b");
                return $"s{Conditions[cond]}.b {ea}";
            }

            case M68000.Family.Jmp:
            case M68000.Family.Jsr:
            {
                string name = family == M68000.Family.Jmp ? "jmp" : "jsr";
                return $"{name} {Ea(reader, (opcode >> 3) & 7, opcode & 7, "l")}";
            }

            case M68000.Family.Rts:
                return "rts";
            case M68000.Family.Rtr:
                return "rtr";
            case M68000.Family.Rte:
                return "rte";
            case M68000.Family.Nop:
                return "nop";
            case M68000.Family.Reset:
                return "reset";
            case M68000.Family.Illegal:
                return "illegal";
            case M68000.Family.Trapv:
                return "trapv";
            case M68000.Family.Trap:
                return $"trap #{opcode & 0xF}";
            case M68000.Family.Stop:
            {
                ushort imm = reader.NextWord();
                return $"stop #${imm.ToString("X4", CultureInfo.InvariantCulture)}";
            }

            case M68000.Family.Chk:
            {
                string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, "w");
                return $"chk.w {ea},d{(opcode >> 9) & 7}";
            }

            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            {
                string name = family.ToString().ToLowerInvariant();
                string ea = Ea(reader, (opcode >> 3) & 7, opcode & 7, size);
                return $"{name}{sizeToken(decoded.Size)} {ea},d{(opcode >> 9) & 7}";
            }

            case M68000.Family.Movep:
                return FormatMovep(reader, opcode);
        }

        // The formatter is the debugger's line, not the full listing: a word it does not spell is
        // shown as its own encoding rather than as a guessed mnemonic.
        return $"dc.w ${opcode.ToString("X4", CultureInfo.InvariantCulture)}";
    }

    static string FormatMovem(Reader reader, ushort opcode)
    {
        bool toRegs = (opcode & 0x0800) != 0;
        bool longSize = (opcode & 0x0040) != 0;
        string size = longSize ? ".l" : ".w";
        int mode = (opcode >> 3) & 7;
        int reg = opcode & 7;
        ushort mask = reader.NextWord();
        string list = MovemList(mask, toRegs);
        string ea = Ea(reader, mode, reg, size);
        return toRegs ? $"movem{size} {ea},{list}" : $"movem{size} {list},{ea}";
    }

    static string FormatMovep(Reader reader, ushort opcode)
    {
        bool toMemory = (opcode & 0x0100) != 0;
        bool longSize = (opcode & 0x0040) != 0;
        string size = longSize ? ".l" : ".w";
        int reg = (opcode >> 9) & 7;
        short disp = (short)reader.NextWord();
        return toMemory
            ? $"movep{size} d{reg},{disp}(a{opcode & 7})"
            : $"movep{size} {disp}(a{opcode & 7}),d{reg}";
    }

    static string MovemList(ushort mask, bool toRegs)
    {
        // The mask's bit order is the encoding's: reversed (bit 0 = a7) for a register-list destination.
        var names = new List<string>();
        for (int bit = 0; bit < 16; bit++)
        {
            int index = 15 - bit;
            if ((mask & (1 << bit)) == 0)
            {
                continue;
            }

            if (toRegs)
            {
                names.Add(index >= 8 ? $"a{index - 8}" : $"d{index}");
            }
            else
            {
                names.Add(index < 8 ? $"d{index}" : $"a{index - 8}");
            }
        }

        return string.Join("/", names);
    }

    static string Size(int size) => size switch { 0 => "b", 1 => "w", 2 => "l", _ => "b" };

    static string sizeToken(int size) => size switch { 0 => ".b", 1 => ".w", 2 => ".l", _ => ".b" };

    static string Immediate(Reader reader, int size)
    {
        switch (size)
        {
            case 0:
                return "#$" + (reader.NextWord() & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
            case 1:
                return "#$" + reader.NextWord().ToString("X4", CultureInfo.InvariantCulture);
            default:
            {
                uint high = reader.NextWord();
                uint low = reader.NextWord();
                return "#$" + ((high << 16) | low).ToString("X8", CultureInfo.InvariantCulture);
            }
        }
    }

    static string Ea(Reader reader, int mode, int reg, string size)
    {
        switch (mode)
        {
            case 0:
                return $"d{reg}";
            case 1:
                return reg == 7 ? "sp" : $"a{reg}";
            case 2:
                return $"({(reg == 7 ? "sp" : $"a{reg}")})";
            case 3:
                return $"({(reg == 7 ? "sp" : $"a{reg}")})+";
            case 4:
                return $"-({(reg == 7 ? "sp" : $"a{reg}")})";
            case 5:
            {
                short disp = (short)reader.NextWord();
                return $"{disp.ToString(CultureInfo.InvariantCulture)}({(reg == 7 ? "sp" : $"a{reg}")})";
            }
            case 6:
            {
                ushort ext = reader.NextWord();
                short disp = (sbyte)(ext & 0xFF);
                int index = (ext >> 12) & 7;
                string indexReg = (ext & 0x8000) != 0 ? $"a{index}" : $"d{index}";
                string indexSize = (ext & 0x0800) != 0 ? "l" : "w";
                return $"{disp.ToString(CultureInfo.InvariantCulture)}({(reg == 7 ? "sp" : $"a{reg}")},{indexReg}.{indexSize})";
            }
            case 7:
                switch (reg)
                {
                    case 0:
                    {
                        short disp = (short)reader.NextWord();
                        return "$" + ((uint)(int)disp).ToString("X6", CultureInfo.InvariantCulture);
                    }
                    case 1:
                    {
                        uint high = reader.NextWord();
                        uint low = reader.NextWord();
                        return "$" + (((high << 16) | low) & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
                    }
                    case 2:
                    {
                        short disp = (short)reader.NextWord();
                        return $"{disp.ToString(CultureInfo.InvariantCulture)}(pc)";
                    }
                    case 3:
                    {
                        ushort ext = reader.NextWord();
                        short disp = (sbyte)(ext & 0xFF);
                        int index = (ext >> 12) & 7;
                        string indexReg = (ext & 0x8000) != 0 ? $"a{index}" : $"d{index}";
                        string indexSize = (ext & 0x0800) != 0 ? "l" : "w";
                        return $"{disp.ToString(CultureInfo.InvariantCulture)}(pc,{indexReg}.{indexSize})";
                    }
                    case 4:
                    {
                        switch (size)
                        {
                            case "b":
                                return "#$" + (reader.NextWord() & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
                            case "w":
                                return "#$" + reader.NextWord().ToString("X4", CultureInfo.InvariantCulture);
                            default:
                            {
                                uint high = reader.NextWord();
                                uint low = reader.NextWord();
                                return "#$" + ((high << 16) | low).ToString("X8", CultureInfo.InvariantCulture);
                            }
                        }
                    }
                }

                break;
        }

        return $"<ea {mode}/{reg}>";
    }

    // A class, not a struct: `Ea` takes the reader by value, and a struct copy reads every
    // extension word from the same index — `move.b #imm,abs.W` printed the immediate as its
    // target's word (#699). One reference keeps the read cursor shared by both operands.
    sealed class Reader
    {
        readonly MachineView _view;
        readonly uint _base;
        int _index;

        public Reader(MachineView view, uint address, ushort opcode)
        {
            _view = view;
            _base = address;
            _index = 1;
            Words = new List<ushort>(5) { opcode };
        }

        public List<ushort> Words { get; }

        public ushort NextWord()
        {
            ushort word = _view.ReadWord(_base + (uint)(_index * 2));
            _index++;
            if (Words.Count < 5)
            {
                Words.Add(word);
            }

            return word;
        }
    }
}
