using System.Collections.Immutable;
using System.Globalization;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>
/// The operand reader over bytes: it consumes the opcode and its actual extension words through
/// <see cref="M68000.Decode.TryDecode"/> (the single decoder), builds structured operands and
/// renders concrete text. No placeholder ever appears: an absolute operand prints its address.
/// </summary>
public static class InstructionReader
{
    public static readonly string[] Conditions =
    [
        "t", "f", "hi", "ls", "cc", "cs", "ne", "eq", "vc", "vs", "pl", "mi", "ge", "lt", "gt", "le"
    ];

    /// <summary>
    /// Whether the instruction's own canonical encoding — the words <see cref="InstructionEncoder.Encode"/>
    /// produces from its family, size and operands — is byte for byte the image's words at its address.
    /// A decoded form whose canonical re-encoding differs (an ignored high byte in a byte immediate, a
    /// "don't care" field carrying something else) is not code for a reversible listing: the bytes are data.
    /// </summary>
    public static bool EncodesExactly(Instruction instruction, byte[] image, uint baseAddress)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentNullException.ThrowIfNull(image);
        EncodeResult encoded = InstructionEncoder.Encode(instruction);
        if (!encoded.Encoded)
        {
            return false;
        }

        long offset = (long)instruction.Address - baseAddress;
        if (offset < 0 || offset + instruction.Length > image.Length ||
            encoded.Words.Length * 2 != instruction.Length)
        {
            return false;
        }

        int at = (int)offset;
        for (int index = 0; index < encoded.Words.Length; index++)
        {
            ushort word = (ushort)((image[at + (index * 2)] << 8) | image[at + (index * 2) + 1]);
            if (word != encoded.Words[index])
            {
                return false;
            }
        }

        return true;
    }

    public static Instruction? Read(byte[] image, uint baseAddress, uint address, Instruction? previous = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (address < baseAddress)
        {
            return null;
        }

        long offset = (long)address - baseAddress;
        if (offset < 0 || offset % 2 != 0 || offset + 2 > image.Length)
        {
            return null;
        }

        ushort opcode = (ushort)((image[offset] << 8) | image[offset + 1]);
        M68000.Decode.TryDecode(opcode, out M68000.Decoded decoded);
        var reader = new Reader(image, baseAddress, address, opcode);

        try
        {
            Instruction instruction = ReadInstruction(reader, opcode, decoded, previous);
            if (reader.Overflow)
            {
                return null;
            }

            return instruction;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    static Instruction ReadInstruction(Reader reader, ushort opcode, M68000.Decoded decoded,
                                       Instruction? previous)
    {
        M68000.Family family = decoded.Family;
        int size = decoded.Size;
        int opmode = (opcode >> 6) & 7;
        int condition = (opcode >> 8) & 0xF;
        uint address = reader.Address;

        Instruction Make(ImmutableArray<Operand> operands, string text, int? inline = null,
                         bool branchWord = false, uint? target = null, int? trap = null,
                         int cond = 0, ushort mask = 0, int? useSize = null, int? trapVector = null,
                         bool movemToRegs = false) =>
            new()
            {
                Address = address,
                Words = reader.Words.ToImmutableArray(),
                Family = family,
                Size = useSize ?? size,
                Operands = operands,
                Text = text,
                Condition = cond,
                TrapVector = trapVector ?? 0,
                InlineSelector = inline,
                BranchWord = branchWord,
                Target = target,
                RegisterMask = mask,
                MovemToRegs = movemToRegs
            };

        switch (family)
        {
            case M68000.Family.Move:
            case M68000.Family.Movea:
            {
                int moveSize = ((opcode >> 12) & 3) switch { 1 => 0, 3 => 1, _ => 2 };
                string sizeToken = SizeToken(moveSize);
                int srcMode = (opcode >> 3) & 7;
                int srcReg = opcode & 7;
                int dstMode = (opcode >> 6) & 7;
                int dstReg = (opcode >> 9) & 7;
                Operand src = ReadEa(reader, srcMode, srcReg, moveSize);
                Operand dst = ReadEa(reader, dstMode, dstReg, moveSize);
                string mnemonic = family == M68000.Family.Movea ? "movea" : "move";
                string text = $"{mnemonic}{sizeToken} {FormatOperand(src)},{FormatOperand(dst)}";
                uint? target = dst.EffectiveAddress != 0 && IsAddressKind(dst.Kind) ? dst.EffectiveAddress : null;
                return Make(ImmutableArray.Create(src, dst), text, target: target, useSize: moveSize);
            }

            case M68000.Family.Moveq:
            {
                byte value = (byte)(opcode & 0xFF);
                int reg = (opcode >> 9) & 7;
                var immediate = new Operand(OperandKind.Immediate, Value: value, Size: 0);
                var destination = new Operand(OperandKind.DataRegister, Register: reg);
                return Make(ImmutableArray.Create(immediate, destination),
                    $"moveq #${value.ToString("X2", CultureInfo.InvariantCulture)},d{reg}", useSize: 2);
            }

            case M68000.Family.Lea:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                int an = (opcode >> 9) & 7;
                Operand src = ReadEa(reader, mode, reg, 2);
                var destination = new Operand(OperandKind.AddressRegister, Register: an);
                uint? target = IsAddressKind(src.Kind) ? src.EffectiveAddress : null;
                return Make(ImmutableArray.Create(src, destination),
                    $"lea {FormatOperand(src)},a{an}", target: target, useSize: 2);
            }

            case M68000.Family.Pea:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand src = ReadEa(reader, mode, reg, 2);
                uint? target = IsAddressKind(src.Kind) ? src.EffectiveAddress : null;
                return Make(ImmutableArray.Create(src), $"pea {FormatOperand(src)}", target: target, useSize: 2);
            }

            case M68000.Family.Movem:
            {
                // MOVEM's direction bit is bit 10 (0100 1D00 1S MMM RRR): D=1 is memory → registers.
                bool toRegs = (opcode & 0x0400) != 0;
                bool longSize = (opcode & 0x0040) != 0;
                int movemSize = longSize ? 2 : 1;
                string suffix = longSize ? ".l" : ".w";
                ushort rawMask = reader.NextWord();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand ea = ReadEa(reader, mode, reg, movemSize);
                // Logical mask (bit = the register) except the pre-decrement destination, whose stored
                // list is reversed (bit 0 is A7 and the bits run the other way).
                ushort mask = mode == 4 && !toRegs ? ReverseMask(rawMask) : rawMask;
                string list = MovemList(mask);
                string text = toRegs ? $"movem{suffix} {FormatOperand(ea)},{list}" : $"movem{suffix} {list},{FormatOperand(ea)}";
                return Make(ImmutableArray.Create(ea), text, mask: mask, useSize: movemSize, movemToRegs: toRegs);
            }

            case M68000.Family.Exg:
            {
                int mode = (opcode >> 3) & 0x1F;
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                Operand a;
                Operand b;
                string text;
                switch (mode)
                {
                    case 0x09:
                        a = new Operand(OperandKind.AddressRegister, Register: rx);
                        b = new Operand(OperandKind.AddressRegister, Register: ry);
                        text = $"exg.l a{rx},a{ry}";
                        break;
                    case 0x11:
                        a = new Operand(OperandKind.DataRegister, Register: rx);
                        b = new Operand(OperandKind.AddressRegister, Register: ry);
                        text = $"exg.l d{rx},a{ry}";
                        break;
                    default:
                        a = new Operand(OperandKind.DataRegister, Register: rx);
                        b = new Operand(OperandKind.DataRegister, Register: ry);
                        text = $"exg.l d{rx},d{ry}";
                        break;
                }

                return Make(ImmutableArray.Create(a, b), text, useSize: 2);
            }

            case M68000.Family.Swap:
            {
                int reg = opcode & 7;
                return Make(ImmutableArray.Create(new Operand(OperandKind.DataRegister, Register: reg)),
                    $"swap d{reg}", useSize: 1);
            }

            case M68000.Family.Link:
            {
                short displacement = (short)reader.NextWord();
                int reg = opcode & 7;
                return Make(ImmutableArray.Create(new Operand(OperandKind.AddressRegister, Register: reg,
                        Displacement: displacement)),
                    $"link a{reg},#{displacement.ToString(CultureInfo.InvariantCulture)}", useSize: 2);
            }

            case M68000.Family.Unlk:
                return Make(ImmutableArray.Create(new Operand(OperandKind.AddressRegister, Register: opcode & 7)),
                    $"unlk a{opcode & 7}", useSize: 2);

            case M68000.Family.MoveUsp:
            {
                int reg = opcode & 7;
                bool toUsp = (opcode & 0x0008) == 0;
                Operand a = new(OperandKind.AddressRegister, Register: reg);
                Operand usp = new(OperandKind.UserStackPointer);
                return toUsp
                    ? Make(ImmutableArray.Create(a, usp), $"move.l a{reg},usp", useSize: 2)
                    : Make(ImmutableArray.Create(usp, a), $"move.l usp,a{reg}", useSize: 2);
            }

            case M68000.Family.MoveFromSr:
            case M68000.Family.MoveToSr:
            case M68000.Family.MoveToCcr:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand ea = ReadEa(reader, mode, reg, 1);
                if (family == M68000.Family.MoveFromSr)
                {
                    var sr = new Operand(OperandKind.StatusRegister);
                    return Make(ImmutableArray.Create(sr, ea), $"move.w sr,{FormatOperand(ea)}", useSize: 1);
                }

                var status = new Operand(family == M68000.Family.MoveToSr
                    ? OperandKind.StatusRegister : OperandKind.ConditionCodeRegister);
                string name = family == M68000.Family.MoveToSr ? "sr" : "ccr";
                return Make(ImmutableArray.Create(ea, status), $"move.w {FormatOperand(ea)},{name}", useSize: 1);
            }

            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Cmpi:
            {
                string name = family.ToString().ToLowerInvariant();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;

                // ORI/ANDI/EORI to CCR/SR: the mode is 7/reg 4 and the size field names CCR (0) or SR (1).
                if (family is M68000.Family.Ori or M68000.Family.Andi or M68000.Family.Eori &&
                    mode == 7 && reg == 4 && (size == 0 || size == 1) && (opcode & 0x00BF) == 0x003C)
                {
                    ushort imm = reader.NextWord();
                    var immediate = new Operand(OperandKind.Immediate, Value: imm, Size: 1);
                    var status = new Operand(size == 0 ? OperandKind.ConditionCodeRegister : OperandKind.StatusRegister);
                    string target = size == 0 ? "ccr" : "sr";
                    return Make(ImmutableArray.Create(immediate, status),
                        $"{name}.w {FormatOperand(immediate)},{target}", useSize: 1);
                }

                Operand immediateValue = ReadImmediate(reader, size);
                Operand destination = ReadEa(reader, mode, reg, size);
                return Make(ImmutableArray.Create(immediateValue, destination),
                    $"{name}{SizeToken(size)} {FormatOperand(immediateValue)},{FormatOperand(destination)}");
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
                int dn = (opcode >> 9) & 7;
                if (family == M68000.Family.Cmp)
                {
                    Operand source = ReadEa(reader, mode, reg, size);
                    var destination = new Operand(OperandKind.DataRegister, Register: dn);
                    return Make(ImmutableArray.Create(source, destination),
                        $"cmp{SizeToken(size)} {FormatOperand(source)},d{dn}", useSize: size);
                }

                if (family == M68000.Family.Eor)
                {
                    Operand destination = ReadEa(reader, mode, reg, size);
                    var source = new Operand(OperandKind.DataRegister, Register: dn);
                    return Make(ImmutableArray.Create(source, destination),
                        $"eor{SizeToken(size)} d{dn},{FormatOperand(destination)}", useSize: size);
                }

                bool toMemory = opmode >= 4;
                if (toMemory)
                {
                    Operand destination = ReadEa(reader, mode, reg, size);
                    var source = new Operand(OperandKind.DataRegister, Register: dn);
                    return Make(ImmutableArray.Create(source, destination),
                        $"{name}{SizeToken(size)} d{dn},{FormatOperand(destination)}", useSize: size);
                }
                else
                {
                    Operand source = ReadEa(reader, mode, reg, size);
                    var destination = new Operand(OperandKind.DataRegister, Register: dn);
                    return Make(ImmutableArray.Create(source, destination),
                        $"{name}{SizeToken(size)} {FormatOperand(source)},d{dn}", useSize: size);
                }
            }

            case M68000.Family.Adda:
            case M68000.Family.Suba:
            case M68000.Family.Cmpa:
            {
                string name = family.ToString().ToLowerInvariant();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                int dn = (opcode >> 9) & 7;
                Operand source = ReadEa(reader, mode, reg, size);
                var destination = new Operand(OperandKind.AddressRegister, Register: dn);
                return Make(ImmutableArray.Create(source, destination),
                    $"{name}{SizeToken(size)} {FormatOperand(source)},{RegisterA(dn)}", useSize: size);
            }

            case M68000.Family.Cmpm:
            {
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                var source = new Operand(OperandKind.PostIncrement, Register: ry);
                var destination = new Operand(OperandKind.PostIncrement, Register: rx);
                return Make(ImmutableArray.Create(source, destination),
                    $"cmpm{SizeToken(size)} {FormatOperand(source)},{FormatOperand(destination)}", useSize: size);
            }

            case M68000.Family.Addq:
            case M68000.Family.Subq:
            {
                string name = family == M68000.Family.Addq ? "addq" : "subq";
                int data = (opcode >> 9) & 7;
                int value = data == 0 ? 8 : data;
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                var immediate = new Operand(OperandKind.Immediate, Value: (uint)value, Size: 1);
                if (mode == 1)
                {
                    // An addq/subq to an address register keeps the decoded size: the decoder answers
                    // both the word (01) and the long (10) fields for it, so neither is rewritten here.
                    var destination = new Operand(OperandKind.AddressRegister, Register: reg);
                    return Make(ImmutableArray.Create(immediate, destination),
                        $"{name}{SizeToken(size)} #{value},{RegisterA(reg)}", useSize: size);
                }

                Operand ea = ReadEa(reader, mode, reg, size);
                return Make(ImmutableArray.Create(immediate, ea),
                    $"{name}{SizeToken(size)} #{value.ToString(CultureInfo.InvariantCulture)},{FormatOperand(ea)}");
            }

            case M68000.Family.Addx:
            case M68000.Family.Subx:
            {
                string name = family.ToString().ToLowerInvariant();
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                bool memory = (opcode & 8) != 0;
                if (memory)
                {
                    var source = new Operand(OperandKind.PreDecrement, Register: ry);
                    var destination = new Operand(OperandKind.PreDecrement, Register: rx);
                    return Make(ImmutableArray.Create(source, destination),
                        $"{name}{SizeToken(size)} {FormatOperand(source)},{FormatOperand(destination)}");
                }

                var s = new Operand(OperandKind.DataRegister, Register: ry);
                var d = new Operand(OperandKind.DataRegister, Register: rx);
                return Make(ImmutableArray.Create(s, d), $"{name}{SizeToken(size)} d{ry},d{rx}");
            }

            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
            {
                string name = family.ToString().ToLowerInvariant();
                int rx = (opcode >> 9) & 7;
                int ry = opcode & 7;
                bool memory = (opcode & 8) != 0;
                if (memory)
                {
                    var source = new Operand(OperandKind.PreDecrement, Register: ry);
                    var destination = new Operand(OperandKind.PreDecrement, Register: rx);
                    return Make(ImmutableArray.Create(source, destination),
                        $"{name}.b {FormatOperand(source)},{FormatOperand(destination)}", useSize: 0);
                }

                var s = new Operand(OperandKind.DataRegister, Register: ry);
                var d = new Operand(OperandKind.DataRegister, Register: rx);
                return Make(ImmutableArray.Create(s, d), $"{name}.b d{ry},d{rx}", useSize: 0);
            }

            case M68000.Family.Nbcd:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand ea = ReadEa(reader, mode, reg, 0);
                return Make(ImmutableArray.Create(ea), $"nbcd.b {FormatOperand(ea)}", useSize: 0);
            }

            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
            case M68000.Family.Tas:
            {
                string name = family.ToString().ToLowerInvariant();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                int operandSize = family == M68000.Family.Tas ? 0 : size;
                Operand ea = ReadEa(reader, mode, reg, operandSize);
                return Make(ImmutableArray.Create(ea), $"{name}{SizeToken(operandSize)} {FormatOperand(ea)}",
                    useSize: operandSize);
            }

            case M68000.Family.Ext:
            {
                int reg = opcode & 7;
                int mode = (opcode >> 6) & 7;
                string text = mode == 2 ? $"ext.w d{reg}" : $"ext.l d{reg}";
                int extSize = mode == 2 ? 1 : 2;
                return Make(ImmutableArray.Create(new Operand(OperandKind.DataRegister, Register: reg)),
                    text, useSize: extSize);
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
                bool memory = ((opcode >> 6) & 3) == 3;
                if (memory)
                {
                    int mode = (opcode >> 3) & 7;
                    int reg = opcode & 7;
                    Operand ea = ReadEa(reader, mode, reg, 1);
                    return Make(ImmutableArray.Create(ea), $"{name}.w {FormatOperand(ea)}", useSize: 1);
                }

                int count = (opcode >> 9) & 7;
                bool byRegister = (opcode & 0x20) != 0;
                int regIndex = opcode & 7;
                Operand amount;
                string amountText;
                if (byRegister)
                {
                    amount = new Operand(OperandKind.DataRegister, Register: count);
                    amountText = $"d{count}";
                }
                else
                {
                    int countValue = count == 0 ? 8 : count;
                    amount = new Operand(OperandKind.Immediate, Value: (uint)countValue, Size: 1);
                    amountText = $"#{countValue.ToString(CultureInfo.InvariantCulture)}";
                }

                var destination = new Operand(OperandKind.DataRegister, Register: regIndex);
                return Make(ImmutableArray.Create(amount, destination),
                    $"{name}{SizeToken(size)} {amountText},d{regIndex}");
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
                string suffix = mode == 0 ? ".l" : ".b";
                Operand bit;
                string bitText;
                if (dynamic)
                {
                    int dn = (opcode >> 9) & 7;
                    bit = new Operand(OperandKind.DataRegister, Register: dn);
                    bitText = $"d{dn}";
                }
                else
                {
                    ushort number = reader.NextWord();
                    bit = new Operand(OperandKind.Immediate, Value: number, Size: 1);
                    bitText = $"#{number.ToString(CultureInfo.InvariantCulture)}";
                }

                Operand ea = ReadEa(reader, mode, reg, mode == 0 ? 2 : 0);
                return Make(ImmutableArray.Create(bit, ea), $"{name}{suffix} {bitText},{FormatOperand(ea)}");
            }

            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Bsr:
            {
                string mnemonic = family switch
                {
                    M68000.Family.Bra => "bra",
                    M68000.Family.Bsr => "bsr",
                    _ => "b" + Conditions[condition]
                };
                int disp8 = (sbyte)(opcode & 0xFF);
                bool word = disp8 == 0;
                short displacement = word ? (short)reader.NextWord() : (short)disp8;
                uint target = unchecked((uint)(address + 2 + displacement));
                string suffix = word ? ".w" : ".s";
                return Make(ImmutableArray<Operand>.Empty,
                    $"{mnemonic}{suffix} {Addr(target)}", branchWord: word, target: target, cond: condition);
            }

            case M68000.Family.Dbcc:
            {
                short displacement = (short)reader.NextWord();
                uint target = unchecked((uint)(address + 2 + displacement));
                int reg = opcode & 7;
                return Make(ImmutableArray.Create(new Operand(OperandKind.DataRegister, Register: reg)),
                    $"db{Conditions[condition]} d{reg},{Addr(target)}", branchWord: true, target: target,
                    cond: condition);
            }

            case M68000.Family.Scc:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand ea = ReadEa(reader, mode, reg, 0);
                return Make(ImmutableArray.Create(ea), $"s{Conditions[condition]}.b {FormatOperand(ea)}",
                    cond: condition, useSize: 0);
            }

            case M68000.Family.Jmp:
            case M68000.Family.Jsr:
            {
                string name = family == M68000.Family.Jmp ? "jmp" : "jsr";
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                Operand ea = ReadEa(reader, mode, reg, 2);
                uint? target = IsAddressKind(ea.Kind) ? ea.EffectiveAddress : null;
                return Make(ImmutableArray.Create(ea), $"{name} {FormatOperand(ea)}", target: target, useSize: 2);
            }

            case M68000.Family.Rts:
                return Make(ImmutableArray<Operand>.Empty, "rts");
            case M68000.Family.Rtr:
                return Make(ImmutableArray<Operand>.Empty, "rtr");
            case M68000.Family.Rte:
                return Make(ImmutableArray<Operand>.Empty, "rte");
            case M68000.Family.Nop:
                return Make(ImmutableArray<Operand>.Empty, "nop");
            case M68000.Family.Reset:
                return Make(ImmutableArray<Operand>.Empty, "reset");
            case M68000.Family.Trapv:
                return Make(ImmutableArray<Operand>.Empty, "trapv");
            case M68000.Family.Illegal:
                return Make(ImmutableArray<Operand>.Empty, "illegal");

            case M68000.Family.Trap:
            {
                int trap = opcode & 0xF;
                int? inline = null;
                string text;
                if (trap is 13 or 14 && !PushesWordSelector(previous) && reader.HasNextWord)
                {
                    inline = reader.NextWord();
                    text = $"trap #{trap} ${inline.Value.ToString("X4", CultureInfo.InvariantCulture)}";
                }
                else
                {
                    text = $"trap #{trap}";
                }

                return Make(ImmutableArray<Operand>.Empty, text, inline: inline, trapVector: trap);
            }

            case M68000.Family.Stop:
            {
                ushort immediate = reader.NextWord();
                var operand = new Operand(OperandKind.Immediate, Value: immediate, Size: 1);
                return Make(ImmutableArray.Create(operand), $"stop {FormatOperand(operand)}", useSize: 1);
            }

            case M68000.Family.Chk:
            {
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                int dn = (opcode >> 9) & 7;
                Operand ea = ReadEa(reader, mode, reg, 1);
                return Make(ImmutableArray.Create(ea, new Operand(OperandKind.DataRegister, Register: dn)),
                    $"chk.w {FormatOperand(ea)},d{dn}", useSize: 1);
            }

            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            {
                string name = family.ToString().ToLowerInvariant();
                int mode = (opcode >> 3) & 7;
                int reg = opcode & 7;
                int dn = (opcode >> 9) & 7;
                Operand ea = ReadEa(reader, mode, reg, 1);
                return Make(ImmutableArray.Create(ea, new Operand(OperandKind.DataRegister, Register: dn)),
                    $"{name}.w {FormatOperand(ea)},d{dn}", useSize: 1);
            }

            case M68000.Family.Movep:
            {
                bool toMemory = (opcode & 0x0080) != 0;
                bool longSize = (opcode & 0x0040) != 0;
                string suffix = longSize ? ".l" : ".w";
                int dn = (opcode >> 9) & 7;
                short displacement = (short)reader.NextWord();
                int an = opcode & 7;
                var memory = new Operand(OperandKind.Displacement, Register: an, Displacement: displacement);
                var data = new Operand(OperandKind.DataRegister, Register: dn);
                return toMemory
                    ? Make(ImmutableArray.Create(data, memory),
                        $"movep{suffix} d{dn},{displacement.ToString(CultureInfo.InvariantCulture)}(a{an})",
                        useSize: longSize ? 2 : 1)
                    : Make(ImmutableArray.Create(memory, data),
                        $"movep{suffix} {displacement.ToString(CultureInfo.InvariantCulture)}(a{an}),d{dn}",
                        useSize: longSize ? 2 : 1);
            }
        }

        return Make(ImmutableArray<Operand>.Empty,
            $"dc.w ${opcode.ToString("X4", CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// Whether the previous instruction pushed the selector (or, in a packed call, a long whose high
    /// word is the selector) onto the stack: the pushed-selector convention, so the word after a
    /// trap #13/#14 is the next instruction, never an inline selector. A Pa/Pea, a Clr to -(sp) and
    /// any move to -(sp) all mean the caller used the stack.
    /// </summary>
    public static bool PushesWordSelector(Instruction? previous)
    {
        if (previous is null)
        {
            return false;
        }

        if (previous.Family == M68000.Family.Pea)
        {
            return true;
        }

        if (previous.Family == M68000.Family.Clr)
        {
            return previous.Operands.Length == 1 && previous.Operands[0].Kind == OperandKind.PreDecrement &&
                   previous.Operands[0].Register == 7;
        }

        if (previous.Family is not (M68000.Family.Move or M68000.Family.Movea))
        {
            return false;
        }

        return previous.Operands.Length >= 2 &&
               previous.Operands[1].Kind == OperandKind.PreDecrement &&
               previous.Operands[1].Register == 7;
    }

    /// <summary>
    /// The selector a pushed-selector call put on the stack, when it is statically known: the word
    /// immediate (word push), the high word of a packed long push (Pea abs.l or Move.l #imm) or 0
    /// for a cleared word. Null for a computed or register value (the annotator stays silent).
    /// </summary>
    public static int? PushedSelector(Instruction previous)
    {
        if (previous.Family == M68000.Family.Pea)
        {
            if (previous.Operands.Length == 1 && previous.Operands[0].Kind == OperandKind.AbsoluteLong)
            {
                return (int)((previous.Operands[0].Value >> 16) & 0xFFFF);
            }

            return null;
        }

        if (previous.Family == M68000.Family.Clr)
        {
            return 0;
        }

        if (previous.Operands.Length < 2 || previous.Operands[0].Kind != OperandKind.Immediate ||
            previous.Operands[1].Kind != OperandKind.PreDecrement || previous.Operands[1].Register != 7)
        {
            return null;
        }

        uint value = previous.Operands[0].Value;
        return previous.Size == 2 ? (int)((value >> 16) & 0xFFFF) : (int)(value & 0xFFFF);
    }

    static bool IsAddressKind(OperandKind kind) => kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong
        or OperandKind.PcDisplacement or OperandKind.PcIndexed;

    static Operand ReadImmediate(Reader reader, int size)
    {
        switch (size)
        {
            case 0:
                return new Operand(OperandKind.Immediate, Value: (uint)(reader.NextWord() & 0xFF), Size: 0);
            case 1:
                return new Operand(OperandKind.Immediate, Value: reader.NextWord(), Size: 1);
            default:
            {
                uint high = reader.NextWord();
                uint low = reader.NextWord();
                return new Operand(OperandKind.Immediate, Value: (high << 16) | low, Size: 2);
            }
        }
    }

    static Operand ReadEa(Reader reader, int mode, int reg, int size)
    {
        switch (mode)
        {
            case 0:
                return new Operand(OperandKind.DataRegister, Register: reg);
            case 1:
                return new Operand(OperandKind.AddressRegister, Register: reg);
            case 2:
                return new Operand(OperandKind.AddressIndirect, Register: reg);
            case 3:
                return new Operand(OperandKind.PostIncrement, Register: reg);
            case 4:
                return new Operand(OperandKind.PreDecrement, Register: reg);
            case 5:
                return new Operand(OperandKind.Displacement, Register: reg, Displacement: (short)reader.NextWord());
            case 6:
            {
                ushort ext = reader.NextWord();
                return new Operand(OperandKind.Indexed, Register: reg,
                    Displacement: (short)(sbyte)(ext & 0xFF),
                    IndexRegister: (ext >> 12) & 7,
                    IndexAddress: (ext & 0x8000) != 0,
                    IndexLong: (ext & 0x0800) != 0);
            }

            case 7:
                switch (reg)
                {
                    case 0:
                    {
                        ushort raw = reader.NextWord();
                        uint signExtended = unchecked((uint)(int)(short)raw);
                        return new Operand(OperandKind.AbsoluteShort, Value: raw,
                            EffectiveAddress: signExtended & 0x00FF_FFFF);
                    }

                    case 1:
                    {
                        uint high = reader.NextWord();
                        uint low = reader.NextWord();
                        uint value = (high << 16) | low;
                        uint canonical = value & 0x00FF_FFFF;
                        if ((canonical & 0x0080_0000) != 0)
                        {
                            canonical |= 0xFF00_0000;
                        }

                        return new Operand(OperandKind.AbsoluteLong, Value: value,
                            EffectiveAddress: canonical);
                    }

                    case 2:
                    {
                        // The PC a displacement is relative to is the address of its own extension word.
                        uint extAddress = reader.NextWordAddress;
                        short displacement = (short)reader.NextWord();
                        return new Operand(OperandKind.PcDisplacement, Displacement: displacement,
                            EffectiveAddress: unchecked((uint)(extAddress + displacement)));
                    }

                    case 3:
                    {
                        uint extAddress = reader.NextWordAddress;
                        ushort ext = reader.NextWord();
                        short displacement = (sbyte)(ext & 0xFF);
                        return new Operand(OperandKind.PcIndexed, Displacement: displacement,
                            IndexRegister: (ext >> 12) & 7,
                            IndexAddress: (ext & 0x8000) != 0,
                            IndexLong: (ext & 0x0800) != 0,
                            EffectiveAddress: unchecked((uint)(extAddress + displacement)));
                    }

                    case 4:
                        return ReadImmediate(reader, size);
                }

                break;
        }

        return new Operand(OperandKind.Immediate, Size: size);
    }

    public static string FormatOperand(Operand operand)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return $"d{operand.Register}";
            case OperandKind.AddressRegister:
                return operand.Register == 7 ? "sp" : $"a{operand.Register}";
            case OperandKind.AddressIndirect:
                return $"({RegisterA(operand.Register)})";
            case OperandKind.PostIncrement:
                return $"({RegisterA(operand.Register)})+";
            case OperandKind.PreDecrement:
                return $"-({RegisterA(operand.Register)})";
            case OperandKind.Displacement:
                return $"{operand.Displacement.ToString(CultureInfo.InvariantCulture)}({RegisterA(operand.Register)})";
            case OperandKind.Indexed:
                return $"{operand.Displacement.ToString(CultureInfo.InvariantCulture)}({RegisterA(operand.Register)}," +
                       $"{IndexText(operand)})";
            case OperandKind.AbsoluteShort:
            case OperandKind.AbsoluteLong:
                return Addr(operand.EffectiveAddress);
            case OperandKind.PcDisplacement:
                return $"{Addr(operand.EffectiveAddress)}(pc)";
            case OperandKind.PcIndexed:
                return $"{Addr(operand.EffectiveAddress)}(pc,{IndexText(operand)})";
            case OperandKind.Immediate:
                return operand.Size switch
                {
                    0 => "#$" + (operand.Value & 0xFF).ToString("X2", CultureInfo.InvariantCulture),
                    1 => "#$" + (operand.Value & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture),
                    _ => "#$" + operand.Value.ToString("X8", CultureInfo.InvariantCulture)
                };
            case OperandKind.StatusRegister:
                return "sr";
            case OperandKind.ConditionCodeRegister:
                return "ccr";
            case OperandKind.UserStackPointer:
                return "usp";
        }

        return "?";
    }

    public static string Addr(uint value) => "$" + (value & 0xFFFF_FFFF).ToString("X8", CultureInfo.InvariantCulture);

    static string RegisterA(int register) => register == 7 ? "sp" : $"a{register}";

    static string IndexText(Operand operand)
    {
        string reg = operand.IndexAddress ? $"a{operand.IndexRegister}" : $"d{operand.IndexRegister}";
        return $"{reg}.{(operand.IndexLong ? "l" : "w")}";
    }

    static string SizeToken(int size) => size switch { 0 => ".b", 1 => ".w", 2 => ".l", _ => ".b" };

    /// <summary>The pre-decrement list is stored reversed: bit 0 is A7 and the bits run the other way.</summary>
    internal static ushort ReverseMask(ushort mask)
    {
        ushort reversed = 0;
        for (int bit = 0; bit < 16; bit++)
        {
            if ((mask & (1 << bit)) != 0)
            {
                reversed |= (ushort)(1 << (15 - bit));
            }
        }

        return reversed;
    }

    static string MovemList(ushort mask)
    {
        var names = new List<string>();
        for (int bit = 0; bit < 16; bit++)
        {
            if ((mask & (1 << bit)) == 0)
            {
                continue;
            }

            names.Add(bit < 8 ? $"d{bit}" : bit == 15 ? "a7" : $"a{bit - 8}");
        }

        return string.Join("/", names);
    }

    sealed class Reader
    {
        readonly byte[] _image;
        readonly uint _baseAddress;
        readonly uint _address;
        int _wordIndex = 1;

        public Reader(byte[] image, uint baseAddress, uint address, ushort opcode)
        {
            _image = image;
            _baseAddress = baseAddress;
            _address = address;
            Words = new List<ushort>(5) { opcode };
        }

        public uint Address => _address;

        /// <summary>The address of the next extension word the reader will consume (the PC-relative base).</summary>
        public uint NextWordAddress => unchecked(_address + (uint)(_wordIndex * 2));

        public List<ushort> Words { get; }
        public bool Overflow { get; private set; }

        public bool HasNextWord => !Overflow && OffsetFor(_wordIndex) is long offset &&
                                   offset >= 0 && offset + 2 <= _image.Length;

        long? OffsetFor(int index)
        {
            long offset = (long)_address + (index * 2) - _baseAddress;
            return offset;
        }

        public ushort NextWord()
        {
            if (Overflow)
            {
                return 0;
            }

            long? offset = OffsetFor(_wordIndex);
            if (offset is null || offset < 0 || offset + 2 > _image.Length)
            {
                Overflow = true;
                return 0;
            }

            int at = (int)offset.Value;
            ushort word = (ushort)((_image[at] << 8) | _image[at + 1]);
            _wordIndex++;
            if (Words.Count < 12)
            {
                Words.Add(word);
            }

            return word;
        }
    }
}
