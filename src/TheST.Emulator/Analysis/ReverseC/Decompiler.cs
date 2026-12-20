using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>The output of a decompilation: the manifest, the two C texts and the tier census.</summary>
public sealed class DecompiledProject
{
    public Manifest Manifest { get; init; } = null!;
    public string Declarations { get; init; } = string.Empty;
    public string Statements { get; init; } = string.Empty;
    public Census Census { get; init; } = Census.Empty;
}

/// <summary>Names bound to addresses (address names, labels, function entries and data declarations).</summary>
public sealed class NameTable
{
    readonly Dictionary<uint, string> _byAddress = new();
    readonly Dictionary<string, uint> _byName = new(StringComparer.Ordinal);

    public string? Name(uint address) => _byAddress.TryGetValue(address, out string? name) ? name : null;

    public uint? Address(string name) => _byName.TryGetValue(name, out uint address) ? address : null;

    public bool ContainsAddress(uint address) => _byAddress.ContainsKey(address);

    public void Add(uint address, string name)
    {
        if (_byAddress.ContainsKey(address))
        {
            return;
        }

        _byAddress[address] = name;
        _byName[name] = address;
    }
}

/// <summary>
/// The decompiler: bytes → C. One statement per instruction, from <see cref="ControlFlow"/>'s
/// recovered code: a tier-1 operator statement when the compiler's deterministic lowering of it is
/// the exact bytes, otherwise the tier-2 mnemonic intrinsic; labels at branch targets and recovered
/// function entries; functions at their addresses (a contiguous run of decoded code is one placed
/// body); data blobs for every byte of TEXT and DATA the code does not cover, split at relocation
/// sites so the typed longwords carry the references the compiler turns back into relocations.
/// Nothing is dropped and nothing is a placeholder.
/// </summary>
public static class Decompiler
{
    public static DecompiledProject Decompile(byte[] prgBytes, uint loadBase)
    {
        PrgFile prg = PrgFile.Parse(prgBytes);
        if (prg.Verdict != PrgVerdict.Prg || prg.Header is not { } header)
        {
            throw new ReverseCException("decompile", "prg", 0, "the file is not a GEMDOS program ($601A header expected)");
        }

        Manifest manifest = Manifest.FromPrg(prg, loadBase);
        PrgRelocatedImage relocated = prg.ApplyRelocations(loadBase);
        uint execStart = unchecked(loadBase + PrgFile.HeaderLength);
        int execLength = prg.ExecutableLength;
        byte[] image = new byte[execLength];
        Array.Copy(relocated.Bytes, PrgFile.HeaderLength, image, 0, execLength);

        List<uint> seeds = ControlFlow.RelocatedSeeds(prg, relocated, loadBase);
        Cfg cfg = ControlFlow.Build(image, execStart, execStart, null, seeds);

        Instruction[] instructions = cfg.Instructions.OrderBy(instruction => instruction.Address).ToArray();
        var instructionByAddress = new Dictionary<uint, Instruction>();
        foreach (Instruction instruction in instructions)
        {
            instructionByAddress[instruction.Address] = instruction;
        }

        var functionEntries = new HashSet<uint>(cfg.Functions.Select(function => function.Entry));
        foreach (JumpTable table in cfg.JumpTables)
        {
            foreach (uint target in table.Targets)
            {
                functionEntries.Add(target);
            }
        }

        // ---- relocated pointers: a pointer's value is a code address only when a bounded trial decode
        // from it ends at a terminator; otherwise the address holds data, and a run that falls into it
        // ends there (the study's "trial decodes of code pointers read from the data") ----------------
        HashSet<uint> dataTargets = DataPointerTargets(prg, relocated, execStart, image);

        // ---- runs: maximal contiguous sequences of decoded instructions ----------------------
        var runs = new List<List<Instruction>>();
        foreach (Instruction instruction in instructions)
        {
            if (runs.Count > 0 && runs[^1][^1].EndAddress == instruction.Address)
            {
                runs[^1].Add(instruction);
            }
            else
            {
                runs.Add([instruction]);
            }
        }

        foreach (List<Instruction> run in runs)
        {
            int cut = run.FindIndex(instruction => dataTargets.Contains(instruction.Address));
            if (cut >= 0)
            {
                run.RemoveRange(cut, run.Count - cut);
            }
        }

        runs.RemoveAll(run => run.Count == 0);
        instructions = runs.SelectMany(run => run).ToArray();
        instructionByAddress.Clear();
        foreach (Instruction instruction in instructions)
        {
            instructionByAddress[instruction.Address] = instruction;
        }

        // ---- names --------------------------------------------------------------------------
        var names = new NameTable();
        foreach (List<Instruction> run in runs)
        {
            uint head = run[0].Address;
            names.Add(head, (functionEntries.Contains(head) ? "sub_" : "L_") + Hex8(head));
        }

        foreach (uint entry in functionEntries.OrderBy(value => value))
        {
            if (instructionByAddress.ContainsKey(entry))
            {
                names.Add(entry, "sub_" + Hex8(entry));
            }
        }

        foreach (Instruction instruction in instructions)
        {
            if (instruction.Target is { } target && instructionByAddress.ContainsKey(target))
            {
                names.Add(target, "L_" + Hex8(target));
            }
        }

        // ---- data: the complement of the instruction bytes, split at relocation sites --------
        bool[] isCode = new bool[execLength];
        foreach (Instruction instruction in instructions)
        {
            for (int i = 0; i < instruction.Length; i++)
            {
                long at = (long)instruction.Address - execStart + i;
                if (at >= 0 && at < execLength)
                {
                    isCode[at] = true;
                }
            }
        }

        var fixupAddresses = new HashSet<uint>();
        foreach (uint fixup in prg.Fixups)
        {
            // Relocation offsets count from the start of TEXT (GEMDOS's rule).
            fixupAddresses.Add(unchecked(execStart + fixup));
        }

        var dataDecls = new List<(uint Address, string Text, int Length)>();
        int index = 0;
        while (index < execLength)
        {
            if (isCode[index])
            {
                index++;
                continue;
            }

            int start = index;
            while (index < execLength && !isCode[index])
            {
                index++;
            }

            int end = index;
            int cursor = start;
            while (cursor < end)
            {
                uint address = unchecked(execStart + (uint)cursor);
                if (fixupAddresses.Contains(address) && cursor + 4 <= end)
                {
                    uint value = ReadLong(image, cursor);
                    string name = "d_" + Hex8(address);
                    names.Add(address, name);
                    dataDecls.Add((address, $"u32 {name} @ 0x{Hex8(address)} = 0x{Hex8(value)};\n", 4));
                    cursor += 4;
                    continue;
                }

                int pieceStart = cursor;
                while (cursor < end &&
                       !(fixupAddresses.Contains(unchecked(execStart + (uint)cursor)) && cursor + 4 <= end))
                {
                    cursor++;
                }

                int length = cursor - pieceStart;
                uint pieceAddress = unchecked(execStart + (uint)pieceStart);
                string pieceName = "d_" + Hex8(pieceAddress);
                names.Add(pieceAddress, pieceName);
                dataDecls.Add((pieceAddress, RenderByteArray(pieceName, pieceAddress, image, pieceStart, length), length));
            }
        }

        dataDecls.Sort((a, b) => a.Address.CompareTo(b.Address));

        // ---- render the statements ------------------------------------------------------------
        var statementsText = new StringBuilder();
        statementsText.Append("// the reversible C of the program at base 0x").Append(Hex8(loadBase))
            .Append(" — one statement per instruction; renames and types are free, the round trip decides.\n");
        statementsText.Append("// The machine's objects are declared in declarations.c. Tier 1 is the operator form (the\n");
        statementsText.Append("// compiler's lowering of it is the exact bytes); tier 2 is the mnemonic intrinsic.\n");

        var familyCounts = new Dictionary<M68000.Family, (int Total, int Tier1, int Tier2)>();
        int totalInstructions = 0, tier1 = 0, tier2 = 0;

        foreach (List<Instruction> run in runs)
        {
            uint head = run[0].Address;
            string functionName = names.Name(head)!;
            statementsText.Append('\n');
            statementsText.Append("void ").Append(functionName).Append("(void) @ 0x").Append(Hex8(head)).Append(" {\n");
            foreach (Instruction instruction in run)
            {
                string? label = instruction.Address == head ? null : names.Name(instruction.Address);
                if (label is not null)
                {
                    statementsText.Append(label).Append(":\n");
                }

                (string text, int tier) = RenderStatement(instruction, names);
                statementsText.Append("  ").Append(text).Append("  // 0x").Append(Hex8(instruction.Address))
                    .Append("  ").Append(instruction.Text).Append('\n');
                totalInstructions++;
                if (tier == 1)
                {
                    tier1++;
                }
                else
                {
                    tier2++;
                }

                familyCounts.TryGetValue(instruction.Family, out (int Total, int Tier1, int Tier2) counts);
                counts.Total++;
                if (tier == 1)
                {
                    counts.Tier1++;
                }
                else
                {
                    counts.Tier2++;
                }

                familyCounts[instruction.Family] = counts;
            }

            statementsText.Append("}\n");
        }

        // ---- declarations text ------------------------------------------------------------------
        var declarationsText = new StringBuilder();
        declarationsText.Append(MachineObjects.Header());
        declarationsText.Append("// placed data — every byte of TEXT and DATA the code does not cover; a relocated longword is a u32\n");
        declarationsText.Append("// whose value names an address inside the loaded image.\n");
        foreach ((uint _, string text, int _) in dataDecls)
        {
            declarationsText.Append(text);
        }

        var families = familyCounts
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new FamilyCensus(pair.Key, pair.Value.Total, pair.Value.Tier1, pair.Value.Tier2))
            .ToImmutableArray();
        var census = new Census(totalInstructions, tier1, tier2, 0, families);

        return new DecompiledProject
        {
            Manifest = manifest,
            Declarations = declarationsText.ToString(),
            Statements = statementsText.ToString(),
            Census = census
        };
    }

    /// <summary>
    /// The addresses a relocated pointer's value names that do not trial-decode to a terminator: a
    /// pointer into the image is a code address only if a bounded decode from it reaches <c>rts</c>,
    /// <c>rte</c>, <c>rtr</c>, <c>jmp</c> or <c>bra</c> with every word canonical; anything else — a
    /// string, a table, a zero word — is data, and the straight-line walk stops where it reaches it.
    /// </summary>
    static HashSet<uint> DataPointerTargets(PrgFile prg, PrgRelocatedImage relocated, uint execStart, byte[] image)
    {
        var targets = new HashSet<uint>();
        uint execEnd = unchecked(execStart + (uint)image.Length);
        foreach (uint fixup in prg.Fixups)
        {
            long at = (long)fixup + PrgFile.HeaderLength;
            if (at + 4 > relocated.Bytes.Length)
            {
                continue;
            }

            int index = (int)at;
            uint value = ((uint)relocated.Bytes[index] << 24) | ((uint)relocated.Bytes[index + 1] << 16) |
                         ((uint)relocated.Bytes[index + 2] << 8) | relocated.Bytes[index + 3];
            if (value < execStart || value >= execEnd)
            {
                continue;
            }

            if (!TrialDecodesToTerminator(image, execStart, value))
            {
                targets.Add(value);
            }
        }

        return targets;
    }

    /// <summary>A bounded linear trial decode from <paramref name="start"/>: code only if it ends at a terminator.</summary>
    static bool TrialDecodesToTerminator(byte[] image, uint baseAddress, uint start)
    {
        uint end = unchecked(baseAddress + (uint)image.Length);
        uint address = start;
        Instruction? previous = null;
        for (int step = 0; step < 1024; step++)
        {
            Instruction? instruction = InstructionReader.Read(image, baseAddress, address, previous);
            if (instruction is null || instruction.Family == M68000.Family.Illegal ||
                !InstructionReader.EncodesExactly(instruction, image, baseAddress))
            {
                return false;
            }

            switch (instruction.Family)
            {
                case M68000.Family.Rts:
                case M68000.Family.Rte:
                case M68000.Family.Rtr:
                case M68000.Family.Jmp:
                case M68000.Family.Bra:
                    return true;
            }

            previous = instruction;
            if (instruction.EndAddress <= address || instruction.EndAddress >= end)
            {
                return false;
            }

            address = instruction.EndAddress;
        }

        return false;
    }

    static string RenderByteArray(string name, uint address, byte[] image, int start, int length)
    {
        var builder = new StringBuilder();
        builder.Append("u8 ").Append(name).Append('[').Append(length.ToString(CultureInfo.InvariantCulture)).Append("] @ 0x")
            .Append(Hex8(address)).Append(" = {");
        for (int i = 0; i < length; i++)
        {
            if (i % 12 == 0)
            {
                builder.Append("\n  ");
            }
            else
            {
                builder.Append(' ');
            }

            builder.Append("0x").Append(image[start + i].ToString("X2", CultureInfo.InvariantCulture)).Append(',');
        }

        builder.Append("\n};\n");
        return builder.ToString();
    }

    static uint ReadLong(byte[] image, int offset) =>
        ((uint)image[offset] << 24) | ((uint)image[offset + 1] << 16) | ((uint)image[offset + 2] << 8) | image[offset + 3];

    // =========================================================================================
    // rendering one instruction to its statement
    // =========================================================================================

    /// <summary>Render one instruction as its canonical statement and say which tier it is (1 operator, 2 intrinsic).</summary>
    public static (string Text, int Tier) RenderStatement(Instruction instruction, NameTable? names = null)
    {
        if (instruction.Family == M68000.Family.Illegal)
        {
            throw new ReverseCException("reversec", "decompile", 0, "illegal has no spelling: the encoding is not an instruction");
        }

        if (TryOperator(instruction, names, out RStmt operatorStatement))
        {
            return (Renderer.Render(operatorStatement), 1);
        }

        RStmt intrinsic = BuildIntrinsic(instruction, names);
        if (!Matches(intrinsic, instruction, names))
        {
            throw new ReverseCException("reversec", "decompile", 0,
                $"no spelling of family {instruction.Family} reproduces the bytes at 0x{Hex8(instruction.Address)}: '{Renderer.Render(intrinsic)}'");
        }

        return (Renderer.Render(intrinsic), 2);
    }

    /// <summary>The address a rendered <c>L_xxxxxxxx</c> label name stands for (the sweep's convention).</summary>
    public static uint? AddressFromLabelName(string name)
    {
        if (name.StartsWith("L_", StringComparison.Ordinal) && name.Length == 10 &&
            uint.TryParse(name.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address))
        {
            return address;
        }

        return null;
    }

    static string Hex8(uint value) => value.ToString("X8", CultureInfo.InvariantCulture);

    static string SizeToken(int sizeCode) => sizeCode switch { 0 => "b", 1 => "w", 2 => "l", _ => "b" };

    static string Alias(int register, int sizeCode) =>
        "d" + register.ToString(CultureInfo.InvariantCulture) + SizeToken(sizeCode);

    static string AddrName(int register) => register == 7 ? "sp" : "a" + register.ToString(CultureInfo.InvariantCulture);

    static string IndexToken(int register, bool address, bool isLong) =>
        (address ? "a" : "d") + register.ToString(CultureInfo.InvariantCulture) + (isLong ? "l" : "w");

    static bool SignExtends16(uint value) => value <= 0x0000_7FFF || value >= 0xFFFF_8000;

    static uint AbsShortValue(Operand operand) => unchecked((uint)(int)(short)operand.Value);

    static RNumber Number(long value) => new(value);

    static RNumber SignedByte(uint raw) => new(unchecked((sbyte)(raw & 0xFF)));

    // ---- building RExpr for operands and addresses -------------------------------------------

    static RExpr Sum(RExpr left, RExpr right) => new RBinary('+', left, right);

    static RExpr AddDisplacement(RExpr baseExpr, int displacement)
    {
        if (displacement == 0)
        {
            return baseExpr;
        }

        return displacement < 0
            ? new RBinary('-', baseExpr, Number(-displacement))
            : new RBinary('+', baseExpr, Number(displacement));
    }

    static RExpr TargetValue(uint target, NameTable? names)
    {
        string? name = names?.Name(target);
        return name is not null ? new RIdent(name) : Number(target);
    }

    static RExpr LongAddress(uint value, NameTable? names)
    {
        string? name = names?.Name(value);
        if (name is not null)
        {
            return SignExtends16(value) ? new RCall("abs_l", ImmutableArray.Create<RExpr>(new RIdent(name))) : new RIdent(name);
        }

        return SignExtends16(value)
            ? new RCall("abs_l", ImmutableArray.Create<RExpr>(Number(value)))
            : Number(value);
    }

    static RExpr AddrExpr(Operand operand, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.PostIncrement:
                return new RPostOp(new RIdent(AddrName(operand.Register)), 1);
            case OperandKind.PreDecrement:
                return new RPreDec(new RIdent(AddrName(operand.Register)));
            case OperandKind.AddressIndirect:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.Displacement:
            {
                // The zero displacement is still the displacement mode: "a0 + 0", never the bare "(a0)".
                RExpr baseRegister = new RIdent(AddrName(operand.Register));
                if (operand.Displacement < 0)
                {
                    return new RBinary('-', baseRegister, Number(-operand.Displacement));
                }

                return new RBinary('+', baseRegister, Number(operand.Displacement));
            }
            case OperandKind.Indexed:
            {
                RExpr expr = Sum(new RIdent(AddrName(operand.Register)),
                    new RIdent(IndexToken(operand.IndexRegister, operand.IndexAddress, operand.IndexLong)));
                return AddDisplacement(expr, operand.Displacement);
            }
            case OperandKind.AbsoluteShort:
                return Number(AbsShortValue(operand));
            case OperandKind.AbsoluteLong:
                return LongAddress(operand.Value, names);
            case OperandKind.PcDisplacement:
                return Sum(new RIdent("pc"), TargetValue(operand.EffectiveAddress, names));
            case OperandKind.PcIndexed:
            {
                RExpr expr = Sum(new RIdent("pc"),
                    new RIdent(IndexToken(operand.IndexRegister, operand.IndexAddress, operand.IndexLong)));
                return Sum(expr, TargetValue(operand.EffectiveAddress, names));
            }
            default:
                throw new ReverseCException("reversec", "decompile", 0,
                    $"operand kind {operand.Kind} is not an address expression");
        }
    }

    static bool IsMemory(OperandKind kind) => kind is OperandKind.AddressIndirect or OperandKind.PostIncrement
        or OperandKind.PreDecrement or OperandKind.Displacement or OperandKind.Indexed or OperandKind.AbsoluteShort
        or OperandKind.AbsoluteLong or OperandKind.PcDisplacement or OperandKind.PcIndexed;

    static ReverseCType CastType(int sizeCode) => sizeCode switch
    {
        0 => ReverseCType.U8,
        1 => ReverseCType.U16,
        _ => ReverseCType.U32
    };

    static RExpr MemoryExpr(Operand operand, int sizeCode, NameTable? names) =>
        new RDeref(ReverseCType.Pointer(CastType(sizeCode)), AddrExpr(operand, names));

    /// <summary>The operand as the expression an intrinsic argument or an operator's side reads.</summary>
    static RExpr OperandExpression(Operand operand, int aliasSize, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, aliasSize));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.StatusRegister:
                return new RIdent("sr");
            case OperandKind.ConditionCodeRegister:
                return new RIdent("ccr");
            case OperandKind.Immediate:
                return Number(operand.Value & (operand.Size == 0 ? 0xFFL : operand.Size == 1 ? 0xFFFFL : 0xFFFF_FFFFL));
            default:
                if (IsMemory(operand.Kind))
                {
                    return MemoryExpr(operand, aliasSize, names);
                }

                throw new ReverseCException("reversec", "decompile", 0, $"operand kind {operand.Kind} has no expression form");
        }
    }

    static RExpr? TargetExpression(Operand operand, int sizeCode, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, sizeCode));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            default:
                return IsMemory(operand.Kind) ? MemoryExpr(operand, sizeCode, names) : null;
        }
    }

    static RExpr? ValueExpression(Operand operand, int sizeCode, NameTable? names)
    {
        switch (operand.Kind)
        {
            case OperandKind.DataRegister:
                return new RIdent(Alias(operand.Register, sizeCode));
            case OperandKind.AddressRegister:
                return new RIdent(AddrName(operand.Register));
            case OperandKind.Immediate:
                return Number(operand.Value & (operand.Size == 0 ? 0xFFL : operand.Size == 1 ? 0xFFFFL : 0xFFFF_FFFFL));
            default:
                return IsMemory(operand.Kind) ? MemoryExpr(operand, sizeCode, names) : null;
        }
    }

    // ---- the operator (tier-1) candidates -----------------------------------------------------

    static bool TryOperator(Instruction instruction, NameTable? names, out RStmt statement)
    {
        statement = null!;
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        RStmt? candidate = null;

        switch (instruction.Family)
        {
            case M68000.Family.Move when ops.Length == 2:
            {
                RExpr? dst = TargetExpression(ops[1], s, names);
                RExpr? src = ValueExpression(ops[0], s, names);
                if (dst is not null && src is not null)
                {
                    candidate = new RAssign(dst, src);
                }

                break;
            }
            case M68000.Family.Movea when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            {
                RExpr? src = ValueExpression(ops[0], s, names);
                if (src is not null)
                {
                    candidate = new RAssign(new RIdent(AddrName(ops[1].Register)), src);
                }

                break;
            }
            case M68000.Family.Moveq when ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister:
                candidate = new RAssign(new RIdent(Alias(ops[1].Register, 2)), SignedByte(ops[0].Value));
                break;

            case M68000.Family.Add when ops.Length == 2:
            case M68000.Family.Sub when ops.Length == 2:
            case M68000.Family.And when ops.Length == 2:
            case M68000.Family.Or when ops.Length == 2:
            case M68000.Family.Eor when ops.Length == 2:
            {
                string op = instruction.Family switch
                {
                    M68000.Family.Add => "+=",
                    M68000.Family.Sub => "-=",
                    M68000.Family.And => "&=",
                    M68000.Family.Or => "|=",
                    _ => "^="
                };
                RExpr? dst = TargetExpression(ops[1], s, names);
                RExpr? src = rvalue(ops[0], names);
                if (dst is not null && src is not null)
                {
                    candidate = new ROpAssign(op, dst, src);
                }

                break;
            }
            case M68000.Family.Adda when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister && s == 2:
            case M68000.Family.Suba when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister && s == 2:
            {
                RExpr? src = rvalue(ops[0], names);
                if (src is not null)
                {
                    candidate = new ROpAssign(instruction.Family == M68000.Family.Adda ? "+=" : "-=",
                        new RIdent(AddrName(ops[1].Register)), src);
                }

                break;
            }
            case M68000.Family.Addi when ops.Length == 2:
            case M68000.Family.Subi when ops.Length == 2:
            case M68000.Family.Andi when ops.Length == 2:
            case M68000.Family.Ori when ops.Length == 2:
            case M68000.Family.Eori when ops.Length == 2:
            {
                if (ops[0].Kind != OperandKind.Immediate)
                {
                    break;
                }

                string op = instruction.Family switch
                {
                    M68000.Family.Addi => "+=",
                    M68000.Family.Subi => "-=",
                    M68000.Family.Andi => "&=",
                    M68000.Family.Ori => "|=",
                    _ => "^="
                };
                RExpr? dst = TargetExpression(ops[1], s, names);
                if (dst is not null)
                {
                    candidate = new ROpAssign(op, dst, Number(ops[0].Value));
                }

                break;
            }
            case M68000.Family.Addq when ops.Length == 2:
            case M68000.Family.Subq when ops.Length == 2:
            {
                if (ops[0].Kind != OperandKind.Immediate)
                {
                    break;
                }

                RExpr? dst = TargetExpression(ops[1], s, names);
                if (dst is null)
                {
                    break;
                }

                int delta = instruction.Family == M68000.Family.Addq ? 1 : -1;
                candidate = ops[0].Value == 1
                    ? new RIncDec(dst, delta)
                    : new ROpAssign(delta > 0 ? "+=" : "-=", dst, Number(ops[0].Value));
                break;
            }
            case M68000.Family.Lsl when s >= 0:
            case M68000.Family.Lsr when s >= 0:
            case M68000.Family.Asl when s >= 0:
            case M68000.Family.Asr when s >= 0:
            {
                bool left = instruction.Family is M68000.Family.Lsl or M68000.Family.Asl;
                string op = left ? "<<=" : ">>=";
                if (ops.Length == 1 && IsMemory(ops[0].Kind))
                {
                    ReverseCType cast = instruction.Family is M68000.Family.Asl or M68000.Family.Asr
                        ? ReverseCType.S16 : ReverseCType.U16;
                    candidate = new ROpAssign(op, new RDeref(ReverseCType.Pointer(cast), AddrExpr(ops[0], names)), Number(1));
                }
                else if (ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister)
                {
                    RExpr count = ops[0].Kind == OperandKind.Immediate
                        ? Number(ops[0].Value)
                        : new RIdent(Alias(ops[0].Register, 2));
                    candidate = new ROpAssign(op, new RIdent(Alias(ops[1].Register, s)), count);
                }

                break;
            }
        }

        if (candidate is null || !Matches(candidate, instruction, names))
        {
            return false;
        }

        statement = candidate;
        return true;

        RExpr? rvalue(Operand operand, NameTable? resolver) => operand.Kind switch
        {
            OperandKind.DataRegister or OperandKind.AddressRegister or OperandKind.Immediate => ValueExpression(operand, s, resolver),
            _ => IsMemory(operand.Kind) ? MemoryExpr(operand, s, resolver) : null
        };
    }

    static bool Matches(RStmt statement, Instruction instruction, NameTable? names)
    {
        try
        {
            var env = new LowerEnv
            {
                Address = instruction.Address,
                Symbols = name => names?.Address(name) ?? AddressFromLabelName(name)
            };
            var outcome = new LowerOutcome();
            Lowerer.LowerInto(statement, env, outcome);
            if (outcome.Words.Count != instruction.Words.Length)
            {
                return false;
            }

            for (int i = 0; i < outcome.Words.Count; i++)
            {
                if (outcome.Words[i] != instruction.Words[i])
                {
                    return false;
                }
            }

            return true;
        }
        catch (ReverseCException)
        {
            return false;
        }
    }

    // ---- the tier-2 intrinsic spelling ---------------------------------------------------------

    static RStmt Call(string name, params RExpr[] args) => new RCallStmt(name, args.ToImmutableArray());

    static RExpr Arg(Operand operand, int aliasSize, NameTable? names) => OperandExpression(operand, aliasSize, names);

    static RExpr RegisterArg(Operand operand, int aliasSize) => operand.Kind == OperandKind.AddressRegister
        ? new RIdent(AddrName(operand.Register))
        : new RIdent(Alias(operand.Register, aliasSize));

    static RStmt BuildIntrinsic(Instruction instruction, NameTable? names)
    {
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        string t = SizeToken(s);

        switch (instruction.Family)
        {
            case M68000.Family.Move:
                return Call("move_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Movea:
                return Call("movea_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Moveq:
                return Call("moveq", SignedByte(ops[0].Value), RegisterArg(ops[1], 2));
            case M68000.Family.Movem:
            {
                string name = "movem_" + (s == 2 ? "l" : "w") + (instruction.MovemToRegs ? "_to" : "_from");
                return Call(name, Number(instruction.RegisterMask), Arg(ops[0], s, names));
            }
            case M68000.Family.Movep:
                return Call("movep_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Lea:
                return Call("lea", AddrExpr(ops[0], names), new RIdent(AddrName(ops[1].Register)));
            case M68000.Family.Pea:
                return Call("pea", AddrExpr(ops[0], names));
            case M68000.Family.Exg:
                return Call("exg", RegisterArg(ops[0], 2), RegisterArg(ops[1], 2));
            case M68000.Family.Swap:
                return Call("swap", RegisterArg(ops[0], 2));
            case M68000.Family.Link:
                return Call("link", new RIdent(AddrName(ops[0].Register)), Number(ops[0].Displacement));
            case M68000.Family.Unlk:
                return Call("unlk", new RIdent(AddrName(ops[0].Register)));
            case M68000.Family.MoveFromSr:
                return Call("move_from_sr", Arg(ops[1], 1, names));
            case M68000.Family.MoveToSr:
                return Call("move_to_sr", Arg(ops[0], 1, names));
            case M68000.Family.MoveToCcr:
                return Call("move_to_ccr", Arg(ops[0], 1, names));
            case M68000.Family.MoveUsp:
            {
                bool toUsp = ops[1].Kind == OperandKind.UserStackPointer;
                Operand areg = toUsp ? ops[0] : ops[1];
                return Call(toUsp ? "move_to_usp" : "move_from_usp", new RIdent(AddrName(areg.Register)));
            }
            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Cmpi:
            {
                string name = instruction.Family.ToString().ToLowerInvariant() + "_" + t;
                RExpr imm = Arg(ops[0], s, names);
                RExpr dst = ops[1].Kind switch
                {
                    OperandKind.StatusRegister => new RIdent("sr"),
                    OperandKind.ConditionCodeRegister => new RIdent("ccr"),
                    _ => Arg(ops[1], s, names)
                };
                return Call(name, imm, dst);
            }
            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Cmp:
            case M68000.Family.Eor:
            case M68000.Family.Addx:
            case M68000.Family.Subx:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Adda:
            case M68000.Family.Suba:
            case M68000.Family.Cmpa:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Addq:
            case M68000.Family.Subq:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t,
                    Number(ops[0].Value), Arg(ops[1], s, names));
            case M68000.Family.Cmpm:
                return Call("cmpm_" + t, Arg(ops[0], s, names), Arg(ops[1], s, names));
            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s, names));
            case M68000.Family.Ext:
                return Call("ext_" + (s == 2 ? "l" : "w"), RegisterArg(ops[0], s));
            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            case M68000.Family.Chk:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_w", Arg(ops[0], 1, names), RegisterArg(ops[1], 1));
            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0, names), Arg(ops[1], 0, names));
            case M68000.Family.Nbcd:
            case M68000.Family.Tas:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0, names));
            case M68000.Family.Asl:
            case M68000.Family.Asr:
            case M68000.Family.Lsl:
            case M68000.Family.Lsr:
            case M68000.Family.Rol:
            case M68000.Family.Ror:
            case M68000.Family.Roxl:
            case M68000.Family.Roxr:
            {
                string name = instruction.Family.ToString().ToLowerInvariant() + "_" + t;
                if (ops.Length == 1)
                {
                    return Call(name, Arg(ops[0], 1, names));
                }

                RExpr count = ops[0].Kind == OperandKind.Immediate
                    ? Number(ops[0].Value)
                    : RegisterArg(ops[0], 2);
                return Call(name, count, RegisterArg(ops[1], s));
            }
            case M68000.Family.Btst:
            case M68000.Family.Bchg:
            case M68000.Family.Bclr:
            case M68000.Family.Bset:
            {
                RExpr bit = ops[0].Kind == OperandKind.Immediate ? Number(ops[0].Value) : RegisterArg(ops[0], 2);
                RExpr ea = ops[1].Kind == OperandKind.DataRegister ? RegisterArg(ops[1], 2) : Arg(ops[1], 0, names);
                return Call(instruction.Family.ToString().ToLowerInvariant(), bit, ea);
            }
            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Bsr:
            {
                string mnemonic = instruction.Family switch
                {
                    M68000.Family.Bra => "bra",
                    M68000.Family.Bsr => "bsr",
                    _ => "b" + Conditions.Name(instruction.Condition)
                };
                string suffix = instruction.BranchWord ? "_w" : "_s";
                return Call(mnemonic + suffix, BranchTarget(instruction.Target ?? 0, names));
            }
            case M68000.Family.Dbcc:
                return Call("db" + Conditions.Name(instruction.Condition), new RIdent(Alias(ops[0].Register, 1)),
                    BranchTarget(instruction.Target ?? 0, names));
            case M68000.Family.Scc:
                return Call("s" + Conditions.Name(instruction.Condition), Arg(ops[0], 0, names));
            case M68000.Family.Jmp:
                return Call("jmp", AddrExpr(ops[0], names));
            case M68000.Family.Jsr:
                return Call("jsr", AddrExpr(ops[0], names));
            case M68000.Family.Rts:
                return Call("rts");
            case M68000.Family.Rtr:
                return Call("rtr");
            case M68000.Family.Rte:
                return Call("rte");
            case M68000.Family.Nop:
                return Call("nop");
            case M68000.Family.Reset:
                return Call("reset");
            case M68000.Family.Trapv:
                return Call("trapv");
            case M68000.Family.Trap:
                return instruction.InlineSelector is { } selector
                    ? Call("trap", Number(instruction.TrapVector), Number(selector & 0xFFFF))
                    : Call("trap", Number(instruction.TrapVector));
            case M68000.Family.Stop:
                return Call("stop", Number(ops[0].Value & 0xFFFF));
        }

        throw new ReverseCException("reversec", "decompile", 0, $"family {instruction.Family} has no intrinsic spelling");
    }

    static RExpr BranchTarget(uint target, NameTable? names)
    {
        if (names is not null)
        {
            string? name = names.Name(target);
            return name is not null ? new RIdent(name) : Number(target);
        }

        return new RIdent("L_" + Hex8(target));
    }
}

/// <summary>The one renderer of the notation's AST back to its text.</summary>
public static class Renderer
{
    public static string Render(RStmt statement) => statement switch
    {
        RAssign assign => $"{Expr(assign.Target)} = {Expr(assign.Value)};",
        ROpAssign op => $"{Expr(op.Target)} {op.Op} {Expr(op.Value)};",
        RIncDec inc => $"{(inc.Target is RIdent ? Expr(inc.Target) : "(" + Expr(inc.Target) + ")")}{(inc.Delta > 0 ? "++" : "--")};",
        RCallStmt call => $"{call.Name}({string.Join(", ", call.Args.Select(Expr))});",
        RLabel label => $"{label.Name}:",
        RGoto go => $"goto {go.Label};",
        RIf ifs => $"if ({Expr(ifs.Condition)}) {Render(ifs.Then)}" + (ifs.Else is null ? string.Empty : $" else {Render(ifs.Else)}"),
        RWhile whiles => $"while ({Expr(whiles.Condition)}) {Render(whiles.Body)}",
        RDoWhile doWhile => $"do {Render(doWhile.Body)} while ({Expr(doWhile.Condition)});",
        RFor forLoop => $"for ({forLoop.Init}) ({Expr(forLoop.Condition)}) {forLoop.Step} {Render(forLoop.Body)}",
        RBlock block => "{ " + string.Join(" ", block.Statements.Select(Render)) + " }",
        _ => "/* unknown statement */"
    };

    public static string Expr(RExpr expr) => expr switch
    {
        RNumber number => Number(number.Value),
        RIdent ident => ident.Name,
        RUnary unary => unary.Op == '-' ? "-" + Expr(unary.Operand) : unary.Op + Expr(unary.Operand),
        RBinary binary => $"{Expr(binary.Left)} {Operator(binary.Op)} {Atom(binary.Right)}",
        RCall call => $"{call.Name}({string.Join(", ", call.Args.Select(Expr))})",
        RDeref deref => $"*({deref.Type.Render()}){Atom(deref.Address)}",
        RPostOp post => $"{Expr(post.Target)}{(post.Delta > 0 ? "++" : "--")}",
        RPreDec pre => "--" + Expr(pre.Target),
        _ => throw new InvalidOperationException("unknown expression")
    };

    static string Atom(RExpr expr) => expr switch
    {
        RBinary or RUnary or RPostOp or RPreDec => "(" + Expr(expr) + ")",
        _ => Expr(expr)
    };

    public static string Number(long value)
    {
        if (value >= 0 && value < 10)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        if (value >= 0)
        {
            uint v = unchecked((uint)value);
            string format = v <= 0xFF ? "X2" : v <= 0xFFFF ? "X4" : "X8";
            return "0x" + v.ToString(format, CultureInfo.InvariantCulture);
        }

        return "-" + Number(-value);
    }

    static string Operator(char op) => op switch
    {
        'L' => "<<",
        'R' => ">>",
        _ => op.ToString()
    };
}
