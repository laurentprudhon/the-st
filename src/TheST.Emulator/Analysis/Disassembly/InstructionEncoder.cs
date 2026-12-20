using System.Collections.Immutable;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>The encoder's answer: the words, or a named refusal and why.</summary>
public sealed record EncodeResult(ImmutableArray<ushort> Words, string? Refusal)
{
    public bool Encoded => Refusal is null && !Words.IsDefaultOrEmpty;

    public static EncodeResult Ok(params ushort[] words) => new(words.ToImmutableArray(), null);
    public static EncodeResult Ok(ImmutableArray<ushort> words) => new(words, null);
    public static EncodeResult Refused(string reason) => new(ImmutableArray<ushort>.Empty, reason);
}

/// <summary>
/// The instruction encoder: the inverse of <see cref="InstructionReader"/> for the forms the
/// listing emits. It is data-driven by family, size and effective-address shape (the vocabulary
/// S4's compiler will extend), and every form it cannot encode is a named refusal rather than a
/// silent truncation.
/// </summary>
public static class InstructionEncoder
{
    public static EncodeResult Encode(Instruction instruction)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        if (instruction.Family == M68000.Family.Illegal)
        {
            return EncodeResult.Refused("opcode is not a 68000 instruction: family Illegal is refused");
        }

        ImmutableArray<Operand> ops = instruction.Operands;
        int size = instruction.Size;

        switch (instruction.Family)
        {
            case M68000.Family.Move:
            case M68000.Family.Movea:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused("move needs two operands");
                }

                Operand src = ops[0];
                Operand dst = ops[1];
                if (src.Kind is OperandKind.StatusRegister or OperandKind.ConditionCodeRegister or OperandKind.UserStackPointer)
                {
                    return EncodeResult.Refused($"move source cannot be {src.Kind}");
                }

                if (instruction.Family == M68000.Family.Movea && dst.Kind != OperandKind.AddressRegister)
                {
                    return EncodeResult.Refused("movea destination must be an address register");
                }

                if (instruction.Family == M68000.Family.Move &&
                    dst.Kind is OperandKind.AddressRegister or OperandKind.Immediate or OperandKind.PcDisplacement or OperandKind.PcIndexed)
                {
                    return EncodeResult.Refused($"move destination cannot be {dst.Kind}");
                }

                if (size == 0 && src.Kind == OperandKind.AddressRegister)
                {
                    return EncodeResult.Refused("move.b source cannot be an address register");
                }

                if (!TryEncodeEa(src, size, out int srcMode, out int srcReg, out ushort[] srcExt, out string? srcError))
                {
                    return EncodeResult.Refused(srcError!);
                }

                if (!TryEncodeEa(dst, size, out int dstMode, out int dstReg, out ushort[] dstExt, out string? dstError))
                {
                    return EncodeResult.Refused(dstError!);
                }

                int line = size == 0 ? 1 : size == 1 ? 3 : 2;
                ushort opcode = (ushort)((line << 12) | (dstReg << 9) | (dstMode << 6) | (srcMode << 3) | srcReg);
                return Build(opcode, srcExt, dstExt);
            }

            case M68000.Family.Moveq:
            {
                if (ops.Length != 2 || ops[0].Kind != OperandKind.Immediate || ops[1].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused("moveq takes an immediate and a data register");
                }

                ushort opcode = (ushort)(0x7000 | ((ops[1].Register & 7) << 9) | (int)(ops[0].Value & 0xFF));
                return EncodeResult.Ok(opcode);
            }

            case M68000.Family.Lea:
            case M68000.Family.Pea:
            {
                int expected = instruction.Family == M68000.Family.Lea ? 2 : 1;
                if (ops.Length != expected)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs {expected} operand(s)");
                }

                Operand src = ops[0];
                if (src.Kind is OperandKind.DataRegister or OperandKind.AddressRegister or OperandKind.PostIncrement
                    or OperandKind.Immediate or OperandKind.StatusRegister or OperandKind.ConditionCodeRegister
                    or OperandKind.UserStackPointer)
                {
                    return EncodeResult.Refused($"{instruction.Family} source is not a control addressing mode: {src.Kind}");
                }

                if (!TryEncodeEa(src, 2, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opcode = instruction.Family == M68000.Family.Lea
                    ? (ushort)(0x41C0 | ((ops[1].Register & 7) << 9) | (mode << 3) | reg)
                    : (ushort)(0x4840 | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Movem:
            {
                if (ops.Length != 1)
                {
                    return EncodeResult.Refused("movem needs one effective-address operand");
                }

                if (!TryEncodeEa(ops[0], size, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                bool longSize = size == 2;
                // The pre-decrement destination stores its list reversed (bit 0 is A7).
                ushort mask = mode == 4 && !instruction.MovemToRegs
                    ? InstructionReader.ReverseMask(instruction.RegisterMask)
                    : instruction.RegisterMask;
                ushort opcode = (ushort)(0x4880 | (instruction.MovemToRegs ? 0x0400 : 0x0000) |
                                         (longSize ? 0x0040 : 0x0000) | (mode << 3) | reg);
                return Build(opcode, [mask], ext);
            }

            case M68000.Family.Exg:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused("exg needs two operands");
                }

                int rx = ops[0].Register;
                int ry = ops[1].Register;
                ushort baseOpcode = ops[0].Kind switch
                {
                    OperandKind.DataRegister when ops[1].Kind == OperandKind.DataRegister => 0xC140,
                    OperandKind.AddressRegister when ops[1].Kind == OperandKind.AddressRegister => 0xC148,
                    OperandKind.DataRegister when ops[1].Kind == OperandKind.AddressRegister => 0xC188,
                    _ => 0
                };
                if (baseOpcode == 0)
                {
                    return EncodeResult.Refused($"exg operand combination {ops[0].Kind},{ops[1].Kind} is not encodable");
                }

                return EncodeResult.Ok((ushort)(baseOpcode | ((rx & 7) << 9) | (ry & 7)));
            }

            case M68000.Family.Swap:
                return ops.Length == 1 && ops[0].Kind == OperandKind.DataRegister
                    ? EncodeResult.Ok((ushort)(0x4840 | (ops[0].Register & 7)))
                    : EncodeResult.Refused("swap needs one data register");

            case M68000.Family.Link:
                return ops.Length == 1
                    ? EncodeResult.Ok((ushort)(0x4E50 | (ops[0].Register & 7)), unchecked((ushort)ops[0].Displacement))
                    : EncodeResult.Refused("link needs one address register");

            case M68000.Family.Unlk:
                return ops.Length == 1
                    ? EncodeResult.Ok((ushort)(0x4E58 | (ops[0].Register & 7)))
                    : EncodeResult.Refused("unlk needs one address register");

            case M68000.Family.MoveUsp:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused("move usp needs two operands");
                }

                bool toUsp = ops[1].Kind == OperandKind.UserStackPointer;
                Operand an = toUsp ? ops[0] : ops[1];
                if (an.Kind != OperandKind.AddressRegister)
                {
                    return EncodeResult.Refused("move usp needs an address register");
                }

                ushort opcode = (ushort)(0x4E60 | (toUsp ? 0x0000 : 0x0008) | (an.Register & 7));
                return EncodeResult.Ok(opcode);
            }

            case M68000.Family.MoveFromSr:
            case M68000.Family.MoveToSr:
            case M68000.Family.MoveToCcr:
            {
                Operand ea = instruction.Family == M68000.Family.MoveFromSr ? ops[1] : ops[0];
                if (!TryEncodeEa(ea, 1, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort baseOpcode = instruction.Family switch
                {
                    M68000.Family.MoveFromSr => 0x40C0,
                    M68000.Family.MoveToCcr => 0x44C0,
                    _ => 0x46C0
                };
                return Build((ushort)(baseOpcode | (mode << 3) | reg), ext);
            }

            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Cmpi:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs two operands");
                }

                // ORI/ANDI/EORI to CCR/SR: the operand is the status pseudo-register.
                if (ops[1].Kind is OperandKind.ConditionCodeRegister or OperandKind.StatusRegister)
                {
                    if (instruction.Family is not (M68000.Family.Ori or M68000.Family.Andi or M68000.Family.Eori))
                    {
                        return EncodeResult.Refused($"{instruction.Family} cannot target CCR/SR");
                    }

                    ushort baseOpcode = instruction.Family switch
                    {
                        M68000.Family.Ori => 0x003C,
                        M68000.Family.Andi => 0x023C,
                        _ => 0x0A3C
                    };
                    ushort statusOpcode = (ushort)(baseOpcode | (ops[1].Kind == OperandKind.StatusRegister ? 0x0040 : 0));
                    return EncodeResult.Ok(statusOpcode, (ushort)(ops[0].Value & 0xFFFF));
                }

                Operand imm = ops[0];
                Operand dst = ops[1];
                if (imm.Kind != OperandKind.Immediate)
                {
                    return EncodeResult.Refused($"{instruction.Family}'s first operand must be an immediate");
                }

                if (!TryEncodeEa(dst, size, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opBase = instruction.Family switch
                {
                    M68000.Family.Ori => 0x0000,
                    M68000.Family.Andi => 0x0200,
                    M68000.Family.Subi => 0x0400,
                    M68000.Family.Addi => 0x0600,
                    M68000.Family.Eori => 0x0A00,
                    _ => 0x0C00
                };
                ushort opcode = (ushort)(opBase | (size << 6) | (mode << 3) | reg);
                ushort[] immediateWords = ImmediateWords(imm.Value, size);
                return Build(opcode, immediateWords, ext);
            }

            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Cmp:
            case M68000.Family.Eor:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs two operands");
                }

                ushort line = instruction.Family switch
                {
                    M68000.Family.Or => 0x8000,
                    M68000.Family.Sub => 0x9000,
                    M68000.Family.Cmp => 0xB000,
                    M68000.Family.And => 0xC000,
                    _ => 0xD000
                };

                if (instruction.Family == M68000.Family.Eor)
                {
                    Operand source = ops[0];
                    Operand dest = ops[1];
                    if (source.Kind != OperandKind.DataRegister)
                    {
                        return EncodeResult.Refused("eor source must be a data register");
                    }

                    if (!TryEncodeEa(dest, size, out int mode, out int reg, out ushort[] ext, out string? error))
                    {
                        return EncodeResult.Refused(error!);
                    }

                    ushort opcode = (ushort)(0xB100 | ((source.Register & 7) << 9) | (size << 6) | (mode << 3) | reg);
                    return Build(opcode, ext);
                }

                if (instruction.Family == M68000.Family.Cmp)
                {
                    Operand source = ops[0];
                    Operand dest = ops[1];
                    if (dest.Kind != OperandKind.DataRegister)
                    {
                        return EncodeResult.Refused("cmp destination must be a data register");
                    }

                    if (!TryEncodeEa(source, size, out int mode, out int reg, out ushort[] ext, out string? error))
                    {
                        return EncodeResult.Refused(error!);
                    }

                    ushort opcode = (ushort)(line | ((dest.Register & 7) << 9) | (size << 6) | (mode << 3) | reg);
                    return Build(opcode, ext);
                }

                bool toMemory = ops[0].Kind == OperandKind.DataRegister &&
                                ops[1].Kind != OperandKind.DataRegister;
                if (toMemory)
                {
                    Operand source = ops[0];
                    Operand dest = ops[1];
                    if (!TryEncodeEa(dest, size, out int mode, out int reg, out ushort[] ext, out string? error))
                    {
                        return EncodeResult.Refused(error!);
                    }

                    ushort opcode = (ushort)(line | ((source.Register & 7) << 9) | 0x0100 | (size << 6) | (mode << 3) | reg);
                    return Build(opcode, ext);
                }
                else
                {
                    Operand source = ops[0];
                    Operand dest = ops[1];
                    if (dest.Kind != OperandKind.DataRegister)
                    {
                        return EncodeResult.Refused($"{instruction.Family} destination must be a data register or memory");
                    }

                    if (!TryEncodeEa(source, size, out int mode, out int reg, out ushort[] ext, out string? error))
                    {
                        return EncodeResult.Refused(error!);
                    }

                    ushort opcode = (ushort)(line | ((dest.Register & 7) << 9) | (size << 6) | (mode << 3) | reg);
                    return Build(opcode, ext);
                }
            }

            case M68000.Family.Adda:
            case M68000.Family.Suba:
            case M68000.Family.Cmpa:
            {
                if (ops.Length != 2 || ops[1].Kind != OperandKind.AddressRegister)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs a source and an address register");
                }

                if (size is not (1 or 2))
                {
                    return EncodeResult.Refused($"{instruction.Family} is word or long only");
                }

                if (!TryEncodeEa(ops[0], size, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opBase = instruction.Family switch
                {
                    M68000.Family.Suba => 0x9000,
                    M68000.Family.Cmpa => 0xB000,
                    _ => 0xD000
                };
                ushort opcode = (ushort)(opBase | ((ops[1].Register & 7) << 9) | (size == 2 ? 0x0100 : 0x0000) |
                                         0x00C0 | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Cmpm:
            {
                if (ops.Length != 2 || ops[0].Kind != OperandKind.PostIncrement ||
                    ops[1].Kind != OperandKind.PostIncrement || size > 2)
                {
                    return EncodeResult.Refused("cmpm needs two post-increment operands and a byte/word/long size");
                }

                ushort opcode = (ushort)(0xB108 | ((ops[1].Register & 7) << 9) | (size << 6) |
                                         (ops[0].Register & 7));
                return EncodeResult.Ok(opcode);
            }

            case M68000.Family.Addq:
            case M68000.Family.Subq:
            {
                if (ops.Length != 2 || ops[0].Kind != OperandKind.Immediate)
                {
                    return EncodeResult.Refused($"{instruction.Family} takes a quick immediate and an operand");
                }

                int value = (int)ops[0].Value;
                if (value < 1 || value > 8)
                {
                    return EncodeResult.Refused($"quick value {value} is outside 1..8");
                }

                int data = value == 8 ? 0 : value;
                Operand dest = ops[1];
                if (!TryEncodeEa(dest, size, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                if (mode == 1 && size == 0)
                {
                    return EncodeResult.Refused("quick add/sub to an address register is word or long only");
                }

                ushort opcode = (ushort)(0x5000 | (data << 9) | (instruction.Family == M68000.Family.Subq ? 0x0100 : 0) |
                                         (size << 6) | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Addx:
            case M68000.Family.Subx:
            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs two operands");
                }

                bool memory = ops[0].Kind == OperandKind.PreDecrement;
                int rx = ops[1].Register;
                int ry = ops[0].Register;
                if (instruction.Family is M68000.Family.Abcd or M68000.Family.Sbcd)
                {
                    ushort baseOpcode = instruction.Family == M68000.Family.Abcd ? (ushort)0xC100 : (ushort)0x8100;
                    ushort opcode = (ushort)(baseOpcode | ((rx & 7) << 9) | (memory ? 0x0008 : 0) | (ry & 7));
                    return EncodeResult.Ok(opcode);
                }
                else
                {
                    ushort baseOpcode = instruction.Family == M68000.Family.Addx ? (ushort)0xD100 : (ushort)0x9100;
                    ushort opcode = (ushort)(baseOpcode | ((rx & 7) << 9) | (size << 6) | (memory ? 0x0008 : 0) | (ry & 7));
                    return EncodeResult.Ok(opcode);
                }
            }

            case M68000.Family.Nbcd:
            {
                if (ops.Length != 1)
                {
                    return EncodeResult.Refused("nbcd needs one effective-address operand");
                }

                if (!TryEncodeEa(ops[0], 0, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                return Build((ushort)(0x4800 | (mode << 3) | reg), ext);
            }

            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
            case M68000.Family.Tas:
            {
                if (ops.Length != 1)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs one operand");
                }

                if (!TryEncodeEa(ops[0], size, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opcode;
                if (instruction.Family == M68000.Family.Tas)
                {
                    opcode = (ushort)(0x4AC0 | (mode << 3) | reg);
                }
                else
                {
                    ushort opBase = instruction.Family switch
                    {
                        M68000.Family.Negx => 0x4000,
                        M68000.Family.Clr => 0x4200,
                        M68000.Family.Neg => 0x4400,
                        M68000.Family.Not => 0x4600,
                        _ => 0x4A00
                    };
                    opcode = (ushort)(opBase | (size << 6) | (mode << 3) | reg);
                }

                return Build(opcode, ext);
            }

            case M68000.Family.Ext:
            {
                if (ops.Length != 1 || ops[0].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused("ext needs one data register");
                }

                ushort opcode = (ushort)((size == 2 ? 0x48C0 : 0x4880) | (ops[0].Register & 7));
                return EncodeResult.Ok(opcode);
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
                int kind = instruction.Family switch
                {
                    M68000.Family.Asl or M68000.Family.Asr => 0,
                    M68000.Family.Lsl or M68000.Family.Lsr => 1,
                    M68000.Family.Roxl or M68000.Family.Roxr => 2,
                    _ => 3
                };
                bool left = instruction.Family is M68000.Family.Asl or M68000.Family.Lsl or M68000.Family.Rol or M68000.Family.Roxl;

                if (ops.Length == 1)
                {
                    if (!TryEncodeEa(ops[0], 1, out int mode, out int reg, out ushort[] ext, out string? error))
                    {
                        return EncodeResult.Refused(error!);
                    }

                    ushort opcode = (ushort)(0xE0C0 | (kind << 9) | (left ? 0x0100 : 0) | (mode << 3) | reg);
                    return Build(opcode, ext);
                }

                if (ops.Length != 2 || ops[1].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs one register destination");
                }

                int regIndex = ops[1].Register;
                bool byRegister = ops[0].Kind == OperandKind.DataRegister;
                int count = byRegister ? ops[0].Register : (int)ops[0].Value;
                if (!byRegister && (count < 1 || count > 8))
                {
                    return EncodeResult.Refused($"shift count {count} is outside 1..8");
                }

                int encodedCount = count == 8 ? 0 : count;
                ushort regOpcode = (ushort)(0xE000 | ((encodedCount & 7) << 9) | (left ? 0x0100 : 0) |
                                            (size << 6) | (kind << 3) | (byRegister ? 0x0020 : 0) | (regIndex & 7));
                return EncodeResult.Ok(regOpcode);
            }

            case M68000.Family.Btst:
            case M68000.Family.Bchg:
            case M68000.Family.Bclr:
            case M68000.Family.Bset:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs a bit and an operand");
                }

                int operation = instruction.Family switch
                {
                    M68000.Family.Btst => 0,
                    M68000.Family.Bchg => 1,
                    M68000.Family.Bclr => 2,
                    _ => 3
                };

                Operand bit = ops[0];
                Operand ea = ops[1];
                bool dynamic = bit.Kind == OperandKind.DataRegister;
                ushort bitWord = 0;
                int dn = 0;
                if (dynamic)
                {
                    dn = bit.Register;
                }
                else if (bit.Kind == OperandKind.Immediate)
                {
                    bitWord = (ushort)(bit.Value & 0xFFFF);
                }
                else
                {
                    return EncodeResult.Refused("bit operand must be a data register or an immediate");
                }

                int eaSize = ea.Kind == OperandKind.DataRegister ? 2 : 0;
                if (!TryEncodeEa(ea, eaSize, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opcode = dynamic
                    ? (ushort)(0x0100 | ((dn & 7) << 9) | (operation << 6) | (mode << 3) | reg)
                    : (ushort)(0x0800 | (operation << 6) | (mode << 3) | reg);
                return dynamic
                    ? Build(opcode, ext)
                    : Build(opcode, [bitWord], ext);
            }

            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Bsr:
            {
                if (instruction.Target is not { } target)
                {
                    return EncodeResult.Refused("branch has no concrete target");
                }

                int condition = instruction.Family switch
                {
                    M68000.Family.Bra => 0,
                    M68000.Family.Bsr => 1,
                    _ => instruction.Condition
                };
                long displacement = (long)target - (instruction.Address + 2);
                if (instruction.BranchWord)
                {
                    if (displacement < short.MinValue || displacement > short.MaxValue)
                    {
                        return EncodeResult.Refused("branch displacement does not fit the word form");
                    }

                    return EncodeResult.Ok((ushort)(0x6000 | (condition << 8)),
                        unchecked((ushort)(short)displacement));
                }

                if (displacement < sbyte.MinValue || displacement > sbyte.MaxValue || displacement == 0)
                {
                    return EncodeResult.Refused("branch displacement does not fit the short form");
                }

                return EncodeResult.Ok((ushort)(0x6000 | (condition << 8) | ((byte)(sbyte)displacement & 0xFF)));
            }

            case M68000.Family.Dbcc:
            {
                if (instruction.Target is not { } target || ops.Length != 1 || ops[0].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused("dbcc needs a counter register and a concrete target");
                }

                long displacement = (long)target - (instruction.Address + 2);
                if (displacement < short.MinValue || displacement > short.MaxValue)
                {
                    return EncodeResult.Refused("dbcc displacement does not fit the word form");
                }

                ushort opcode = (ushort)(0x50C8 | ((instruction.Condition & 0xF) << 8) | (ops[0].Register & 7));
                return EncodeResult.Ok(opcode, unchecked((ushort)(short)displacement));
            }

            case M68000.Family.Scc:
            {
                if (ops.Length != 1)
                {
                    return EncodeResult.Refused("scc needs one operand");
                }

                if (!TryEncodeEa(ops[0], 0, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opcode = (ushort)(0x50C0 | ((instruction.Condition & 0xF) << 8) | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Jmp:
            case M68000.Family.Jsr:
            {
                if (ops.Length != 1)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs one operand");
                }

                if (!TryEncodeEa(ops[0], 2, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort baseOpcode = instruction.Family == M68000.Family.Jmp ? (ushort)0x4EC0 : (ushort)0x4E80;
                return Build((ushort)(baseOpcode | (mode << 3) | reg), ext);
            }

            case M68000.Family.Rts:
                return EncodeResult.Ok(0x4E75);
            case M68000.Family.Rtr:
                return EncodeResult.Ok(0x4E77);
            case M68000.Family.Rte:
                return EncodeResult.Ok(0x4E73);
            case M68000.Family.Nop:
                return EncodeResult.Ok(0x4E71);
            case M68000.Family.Reset:
                return EncodeResult.Ok(0x4E70);
            case M68000.Family.Trapv:
                return EncodeResult.Ok(0x4E76);

            case M68000.Family.Trap:
            {
                if (instruction.TrapVector < 0 || instruction.TrapVector > 15)
                {
                    return EncodeResult.Refused($"trap vector {instruction.TrapVector} is outside 0..15");
                }

                ushort opcode = (ushort)(0x4E40 | instruction.TrapVector);
                return instruction.InlineSelector is { } selector
                    ? EncodeResult.Ok(opcode, (ushort)(selector & 0xFFFF))
                    : EncodeResult.Ok(opcode);
            }

            case M68000.Family.Stop:
            {
                if (ops.Length != 1 || ops[0].Kind != OperandKind.Immediate)
                {
                    return EncodeResult.Refused("stop needs an immediate");
                }

                return EncodeResult.Ok(0x4E72, (ushort)(ops[0].Value & 0xFFFF));
            }

            case M68000.Family.Chk:
            {
                if (ops.Length != 2 || ops[1].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused("chk needs an effective address and a data register");
                }

                if (!TryEncodeEa(ops[0], 1, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort opcode = (ushort)(0x4180 | ((ops[1].Register & 7) << 9) | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            {
                if (ops.Length != 2 || ops[1].Kind != OperandKind.DataRegister)
                {
                    return EncodeResult.Refused($"{instruction.Family} needs an effective address and a data register");
                }

                if (!TryEncodeEa(ops[0], 1, out int mode, out int reg, out ushort[] ext, out string? error))
                {
                    return EncodeResult.Refused(error!);
                }

                ushort baseOpcode = instruction.Family switch
                {
                    M68000.Family.Divu => 0x80C0,
                    M68000.Family.Divs => 0x81C0,
                    M68000.Family.Mulu => 0xC0C0,
                    _ => 0xC1C0
                };
                ushort opcode = (ushort)(baseOpcode | ((ops[1].Register & 7) << 9) | (mode << 3) | reg);
                return Build(opcode, ext);
            }

            case M68000.Family.Movep:
            {
                if (ops.Length != 2)
                {
                    return EncodeResult.Refused("movep needs two operands");
                }

                bool toMemory = ops[0].Kind == OperandKind.DataRegister;
                Operand data = toMemory ? ops[0] : ops[1];
                Operand memory = toMemory ? ops[1] : ops[0];
                if (data.Kind != OperandKind.DataRegister || memory.Kind != OperandKind.Displacement)
                {
                    return EncodeResult.Refused("movep needs a data register and a displacement(An) operand");
                }

                ushort opcode = (ushort)(0x0108 | ((data.Register & 7) << 9) |
                                         (toMemory ? 0x0080 : 0) | (size == 2 ? 0x0040 : 0) |
                                         (memory.Register & 7));
                return EncodeResult.Ok(opcode, unchecked((ushort)memory.Displacement));
            }
        }

        return EncodeResult.Refused($"family {instruction.Family} is not supported by the encoder");
    }

    static EncodeResult Build(ushort opcode, params ushort[][] parts)
    {
        var words = new List<ushort> { opcode };
        foreach (ushort[] part in parts)
        {
            words.AddRange(part);
        }

        return EncodeResult.Ok(words.ToImmutableArray());
    }

    static ushort[] ImmediateWords(uint value, int size) => size switch
    {
        0 => [(ushort)(value & 0xFF)],
        1 => [(ushort)(value & 0xFFFF)],
        _ => [(ushort)(value >> 16), (ushort)value]
    };

    static bool TryEncodeEa(Operand operand, int size, out int mode, out int reg, out ushort[] ext, out string? error)
    {
        mode = 0;
        reg = 0;
        ext = [];
        error = null;

        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                mode = 0;
                reg = operand.Register & 7;
                return true;
            case OperandKind.AddressRegister:
                mode = 1;
                reg = operand.Register & 7;
                return true;
            case OperandKind.AddressIndirect:
                mode = 2;
                reg = operand.Register & 7;
                return true;
            case OperandKind.PostIncrement:
                mode = 3;
                reg = operand.Register & 7;
                return true;
            case OperandKind.PreDecrement:
                mode = 4;
                reg = operand.Register & 7;
                return true;
            case OperandKind.Displacement:
                mode = 5;
                reg = operand.Register & 7;
                ext = [unchecked((ushort)operand.Displacement)];
                return true;
            case OperandKind.Indexed:
                mode = 6;
                reg = operand.Register & 7;
                ext = [BriefExtension(operand)];
                return true;
            case OperandKind.AbsoluteShort:
                mode = 7;
                reg = 0;
                ext = [(ushort)(operand.Value & 0xFFFF)];
                return true;
            case OperandKind.AbsoluteLong:
                mode = 7;
                reg = 1;
                ext = [(ushort)(operand.Value >> 16), (ushort)operand.Value];
                return true;
            case OperandKind.PcDisplacement:
                mode = 7;
                reg = 2;
                ext = [unchecked((ushort)operand.Displacement)];
                return true;
            case OperandKind.PcIndexed:
                mode = 7;
                reg = 3;
                ext = [BriefExtension(operand)];
                return true;
            case OperandKind.Immediate:
                mode = 7;
                reg = 4;
                ext = ImmediateWords(operand.Value, operand.Size == 0 && size == 0 ? 0 : operand.Size != 0 ? operand.Size : size);
                return true;
        }

        error = $"operand kind {operand.Kind} is not an effective address";
        return false;
    }

    static ushort BriefExtension(Operand operand)
    {
        int word = ((operand.IndexRegister & 7) << 12) |
                   (operand.IndexAddress ? 0x8000 : 0) |
                   (operand.IndexLong ? 0x0800 : 0) |
                   ((byte)(sbyte)operand.Displacement & 0xFF);
        return (ushort)word;
    }
}
