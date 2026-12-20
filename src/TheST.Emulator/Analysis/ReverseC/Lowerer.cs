using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>Where a statement is being lowered: its address, the manifest's base, and the name tables.</summary>
public sealed class LowerEnv
{
    public uint Address { get; set; }
    public uint LoadBase { get; set; }
    public uint ImageStart { get; set; }

    /// <summary>
    /// The original PRG's relocation offsets (counted from TEXT's start, GEMDOS's rule): the longword
    /// slots the compiler relocates. The value range cannot decide it — a real PRG relocates a pointer
    /// past the loaded image, and a no-relocation PRG stores an in-image absolute constant — so the
    /// slot set the manifest carries is the rule.
    /// </summary>
    public HashSet<uint> RelocationSlots { get; set; } = [];

    public string File { get; set; } = Parser.StatementsFile;
    public int Line { get; set; }
    public Dictionary<string, long> Consts { get; set; } = new();
    public Dictionary<string, int> StructSizes { get; set; } = new();

    /// <summary>Labels, functions and placed data names to addresses; a null answer is an unknown name.</summary>
    public Func<string, uint?> Symbols { get; set; } = _ => null;

    public LowerEnv Clone() => new()
    {
        Address = Address,
        LoadBase = LoadBase,
        ImageStart = ImageStart,
        RelocationSlots = new HashSet<uint>(RelocationSlots),
        File = File,
        Line = Line,
        Symbols = Symbols,
        Consts = new Dictionary<string, long>(Consts),
        StructSizes = new Dictionary<string, int>(StructSizes)
    };
}

/// <summary>What one statement lowered to: its instructions, words, and relocation sites (file offset + runtime address).</summary>
public sealed class LowerOutcome
{
    public List<Instruction> Instructions { get; } = [];
    public List<ushort> Words { get; } = [];
    public List<(uint FileOffset, uint Value)> Relocations { get; } = [];

    public int Length => Words.Count * 2;
}

/// <summary>The answer for one statement lowered on its own (no project around it): words or a named refusal.</summary>
public sealed record SingleLowerResult(bool Lowered, ImmutableArray<ushort> Words, string? Error);

/// <summary>
/// The notation compiler's core: tier-1 operator statements, tier-2 mnemonic intrinsics and tier-3
/// sugars, each lowered through S3's <see cref="InstructionEncoder"/> to one instruction (or the one
/// fixed pattern a sugar names). No optimisation: the size the types pin, the variant the intrinsic
/// names. Every refusal is a named <see cref="ReverseCException"/> at the statement's line.
/// </summary>
public static class Lowerer
{
    // =========================================================================================
    // public entry points
    // =========================================================================================

    /// <summary>Lower one statement on its own — the round-trip sweep's door.</summary>
    public static SingleLowerResult LowerStatementText(string statementText, uint address,
                                                       IReadOnlyDictionary<string, uint>? symbols = null,
                                                       uint loadBase = 0)
    {
        try
        {
            RStmt statement = Parser.ParseSingleStatement(statementText);
            var env = new LowerEnv
            {
                Address = address,
                LoadBase = loadBase,
                File = Parser.StatementsFile,
                Line = statement.Line,
                Symbols = name => symbols is not null && symbols.TryGetValue(name, out uint value) ? value : null
            };
            var outcome = new LowerOutcome();
            LowerInto(statement, env, outcome);
            return new SingleLowerResult(true, outcome.Words.ToImmutableArray(), null);
        }
        catch (ReverseCException exception)
        {
            return new SingleLowerResult(false, ImmutableArray<ushort>.Empty, exception.Message);
        }
    }

    // =========================================================================================
    // dispatch
    // =========================================================================================

    internal static void LowerInto(RStmt statement, LowerEnv env, LowerOutcome outcome)
    {
        switch (statement)
        {
            case RAssign assign:
                LowerAssign(assign, env, outcome);
                break;
            case ROpAssign opAssign:
                LowerOpAssign(opAssign, env, outcome);
                break;
            case RIncDec incDec:
                LowerIncDec(incDec, env, outcome);
                break;
            case RCallStmt call:
                if (SugarRegistry.TryFind(call.Name, out SugarEntry sugar))
                {
                    LowerSugarCall(sugar, call.Args, env, outcome);
                }
                else
                {
                    LowerIntrinsic(call.Name, call.Args, env, outcome);
                }

                break;
            case RGoto or RIf or RWhile or RDoWhile or RFor:
                LowerSugar(statement, env, outcome);
                break;
            case RBlock block:
            {
                // A block is lowered statement by statement, each at the address the previous one ended at
                // (the sugar bodies arrive as blocks).
                LowerEnv sub = env.Clone();
                uint pc = env.Address;
                foreach (RStmt inner in block.Statements)
                {
                    sub.Address = pc;
                    sub.Line = inner.Line;
                    var part = new LowerOutcome();
                    LowerInto(inner, sub, part);
                    Append(outcome, part);
                    pc = unchecked(pc + (uint)part.Length);
                }

                break;
            }
            case RLabel:
                Fail(env, "a label cannot sit inside a statement lowered on its own");
                break;
            default:
                Fail(env, "unknown statement");
                break;
        }
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    static void Fail(LowerEnv env, string message)
    {
        throw new ReverseCException("compile", env.File, env.Line, message);
    }

    static LowerOutcome LowerAt(RStmt statement, uint address, LowerEnv env)
    {
        LowerEnv sub = env.Clone();
        sub.Address = address;
        var outcome = new LowerOutcome();
        LowerInto(statement, sub, outcome);
        return outcome;
    }

    static void Append(LowerOutcome target, LowerOutcome part)
    {
        target.Instructions.AddRange(part.Instructions);
        target.Words.AddRange(part.Words);
        target.Relocations.AddRange(part.Relocations);
    }

    static string SizeName(int sizeCode) => sizeCode switch { 0 => "byte", 1 => "word", 2 => "long", _ => "?" };

    static int SizeCodeOfBytes(int bytes) => bytes switch { 1 => 0, 2 => 1, 4 => 2, _ => -1 };

    static int BytesOfSizeCode(int sizeCode) => sizeCode switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };

    static int ExtWords(Operand operand) => operand.Kind switch
    {
        OperandKind.AbsoluteLong => 2,
        OperandKind.Displacement or OperandKind.Indexed or OperandKind.AbsoluteShort
            or OperandKind.PcDisplacement or OperandKind.PcIndexed => 1,
        OperandKind.Immediate => operand.Size == 2 ? 2 : 1,
        _ => 0
    };

    // =========================================================================================
    // emission (through the S3 encoder; the manifest's relocation slots are the relocated longwords)
    // =========================================================================================

    static void Emit(LowerOutcome outcome, Instruction instruction, LowerEnv env)
    {
        EncodeResult result = InstructionEncoder.Encode(instruction);
        if (!result.Encoded)
        {
            Fail(env, $"the encoder refuses: {result.Refusal}");
        }

        ushort[] words = result.Words.ToArray();
        foreach ((int wordIndex, uint value) in RelocationSlots(instruction))
        {
            // The relocation set is the original PRG's own (the manifest carries its offsets from
            // TEXT's start): a longword at a slot the original relocated is stored as target −
            // textBase and reported as a fixup; a longword elsewhere is stored as written, even when
            // its value names an address inside the loaded image.
            uint fileOffset = unchecked(instruction.Address - env.ImageStart + (uint)(wordIndex * 2));
            if (env.RelocationSlots.Contains(fileOffset))
            {
                uint stored = unchecked(value - env.ImageStart);
                words[wordIndex] = (ushort)(stored >> 16);
                words[wordIndex + 1] = (ushort)(stored & 0xFFFF);
                outcome.Relocations.Add((fileOffset, value));
            }
        }

        outcome.Instructions.Add(instruction);
        outcome.Words.AddRange(words);
    }

    static IEnumerable<(int WordIndex, uint Value)> RelocationSlots(Instruction instruction)
    {
        int word = 1;
        if (instruction.Family == M68000.Family.Movem)
        {
            word += 1;
        }

        foreach (Operand operand in instruction.Operands)
        {
            switch (operand.Kind)
            {
                case OperandKind.AbsoluteLong:
                    yield return (word, operand.Value);
                    word += 2;
                    break;
                case OperandKind.Immediate:
                {
                    // Moveq, Addq and Subq carry their immediate in the opcode word itself: no extension.
                    int count = instruction.Family is M68000.Family.Moveq or M68000.Family.Addq or M68000.Family.Subq
                        ? 0
                        : operand.Size == 2 ? 2 : 1;
                    if (count == 2)
                    {
                        yield return (word, operand.Value);
                    }

                    word += count;
                    break;
                }
                case OperandKind.Displacement:
                case OperandKind.Indexed:
                case OperandKind.AbsoluteShort:
                case OperandKind.PcDisplacement:
                case OperandKind.PcIndexed:
                    word += 1;
                    break;
            }
        }
    }

    static Instruction Instr(M68000.Family family, int size, uint address, params Operand[] operands) => new()
    {
        Family = family,
        Size = size,
        Address = address,
        Operands = operands.ToImmutableArray()
    };

    // =========================================================================================
    // expressions → operands and addresses
    // =========================================================================================

    internal sealed record Resolved(Operand Operand, int Bytes, ReverseCType? Type, bool Memory, bool Register,
                                    int AliasSizeCode);

    /// <summary>Evaluate a constant or symbol expression (an initializer value) against the environment.</summary>
    internal static bool TryEvaluate(RExpr expr, LowerEnv env, out long value) => TryEvalValue(expr, env, true, out value);

    static bool TryEvalValue(RExpr expr, LowerEnv env, bool allowSymbols, out long value)
    {
        value = 0;
        switch (expr)
        {
            case RNumber number:
                value = number.Value;
                return true;
            case RIdent ident:
                if (env.Consts.TryGetValue(ident.Name, out long constant))
                {
                    value = constant;
                    return true;
                }

                if (allowSymbols)
                {
                    uint? symbol = env.Symbols(ident.Name);
                    if (symbol is { } address)
                    {
                        value = address;
                        return true;
                    }
                }

                return false;
            case RUnary unary:
                if (!TryEvalValue(unary.Operand, env, allowSymbols, out long operand))
                {
                    return false;
                }

                value = unary.Op switch { '-' => -operand, '+' => operand, '~' => ~operand, _ => 0 };
                return unary.Op is '-' or '+' or '~';
            case RBinary binary:
            {
                if (!TryEvalValue(binary.Left, env, allowSymbols, out long left) ||
                    !TryEvalValue(binary.Right, env, allowSymbols, out long right))
                {
                    return false;
                }

                switch (binary.Op)
                {
                    case '+': value = left + right; return true;
                    case '-': value = left - right; return true;
                    case '*': value = left * right; return true;
                    case '/': if (right == 0) return false; value = left / right; return true;
                    case '%': if (right == 0) return false; value = left % right; return true;
                    case '&': value = left & right; return true;
                    case '|': value = left | right; return true;
                    case '^': value = left ^ right; return true;
                    case 'L': value = left << (int)right; return true;
                    case 'R': value = left >> (int)right; return true;
                    default: return false;
                }
            }
            default:
                return false;
        }
    }

    static uint Mask(long value, int sizeCode) => sizeCode switch
    {
        0 => (uint)(value & 0xFF),
        1 => (uint)(value & 0xFFFF),
        _ => unchecked((uint)value)
    };

    static bool AnRegister(string name, out int register)
    {
        register = 0;
        return MachineObjects.TryParseRegister(name, out OperandKind kind, out register, out _, out _) &&
               kind == OperandKind.AddressRegister;
    }

    static Operand ClassifyAbsolute(uint value)
    {
        bool signExtends = value <= 0x0000_7FFF || value >= 0xFFFF_8000;
        return signExtends
            ? new Operand(OperandKind.AbsoluteShort, Value: value & 0xFFFF, EffectiveAddress: value)
            : new Operand(OperandKind.AbsoluteLong, Value: value, EffectiveAddress: value & 0x00FF_FFFF);
    }

    static void FlattenSum(RExpr expr, int sign, List<(int Sign, RExpr Expr)> terms)
    {
        if (expr is RBinary binary && (binary.Op == '+' || binary.Op == '-'))
        {
            FlattenSum(binary.Left, sign, terms);
            FlattenSum(binary.Right, binary.Op == '-' ? -sign : sign, terms);
            return;
        }

        terms.Add((sign, expr));
    }

    /// <summary>
    /// Resolve an address expression to an effective-address operand: a base register form
    /// (<c>aN</c>, <c>aN + d</c>, <c>aN + idx</c>, <c>aN + idx + d</c>, <c>aN++</c>, <c>--aN</c>), a
    /// pc-relative form (<c>pc + target</c>, <c>pc + idx + target</c>), an absolute address (the
    /// number, a declared symbol, or <c>abs_l(…)</c> for the long form), or the post/pre forms.
    /// </summary>
    static Operand ResolveAddress(RExpr expr, LowerEnv env, int wordOffset)
    {
        if (expr is RCall call && call.Name == "abs_l" && call.Args.Length == 1)
        {
            if (!TryEvalValue(call.Args[0], env, true, out long longValue))
            {
                Fail(env, "abs_l needs a constant or declared symbol address");
            }

            uint value = unchecked((uint)longValue);
            return new Operand(OperandKind.AbsoluteLong, Value: value, EffectiveAddress: value & 0x00FF_FFFF);
        }

        if (expr is RIdent ident)
        {
            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out _, out _) &&
                kind == OperandKind.AddressRegister)
            {
                return new Operand(OperandKind.AddressIndirect, Register: register);
            }

            if (TryEvalValue(ident, env, true, out long value))
            {
                return ClassifyAbsolute(unchecked((uint)value));
            }

            Fail(env, $"'{ident.Name}' is neither a register, a constant nor a declared symbol");
        }

        // A bare constant (or a constant sum) is an absolute address.
        if (expr is RNumber || expr is RCall || expr is RUnary)
        {
            if (TryEvalValue(expr, env, true, out long constantValue))
            {
                return ClassifyAbsolute(unchecked((uint)constantValue));
            }
        }

        if (expr is RPostOp post && post.Delta == 1 && post.Target is RIdent postId && AnRegister(postId.Name, out int postReg))
        {
            return new Operand(OperandKind.PostIncrement, Register: postReg);
        }

        if (expr is RPreDec pre && pre.Target is RIdent preId && AnRegister(preId.Name, out int preReg))
        {
            return new Operand(OperandKind.PreDecrement, Register: preReg);
        }

        if (expr is RBinary binary && (binary.Op == '+' || binary.Op == '-'))
        {
            var terms = new List<(int Sign, RExpr Expr)>();
            FlattenSum(expr, 1, terms);
            int baseReg = -1;
            bool hasPc = false;
            bool hasIndex = false;
            int indexReg = 0;
            bool indexAddr = false;
            bool indexLong = false;
            long constant = 0;
            bool hasConstant = false;

            foreach ((int sign, RExpr term) in terms)
            {
                int s = sign;
                RExpr t = term;
                while (t is RUnary unary && (unary.Op == '-' || unary.Op == '+'))
                {
                    if (unary.Op == '-')
                    {
                        s = -s;
                    }

                    t = unary.Operand;
                }

                if (t is RIdent ti)
                {
                    if (ti.Name == "pc")
                    {
                        if (s < 0 || hasPc)
                        {
                            Fail(env, "pc may appear once, with a plus sign");
                        }

                        hasPc = true;
                        continue;
                    }

                    if (AnRegister(ti.Name, out int an))
                    {
                        if (s < 0 || baseReg >= 0)
                        {
                            Fail(env, "an address expression takes one base register, with a plus sign");
                        }

                        baseReg = an;
                        continue;
                    }

                    if (MachineObjects.TryParseIndex(ti.Name, out int indexRegister, out bool indexAddress, out bool indexIsLong))
                    {
                        if (s < 0 || hasIndex)
                        {
                            Fail(env, "an address expression takes one index register, with a plus sign");
                        }

                        hasIndex = true;
                        indexReg = indexRegister;
                        indexAddr = indexAddress;
                        indexLong = indexIsLong;
                        continue;
                    }
                }

                if (!TryEvalValue(t, env, true, out long termValue))
                {
                    Fail(env, "unsupported term in an address expression");
                }

                constant += s * termValue;
                hasConstant = true;
            }

            if (hasPc)
            {
                if (!hasConstant)
                {
                    Fail(env, "pc needs a target address");
                }

                uint target = unchecked((uint)constant);
                uint extensionAddress = unchecked(env.Address + (uint)(2 * wordOffset));
                long displacement = unchecked((long)target - extensionAddress);
                if (hasIndex)
                {
                    if (displacement < sbyte.MinValue || displacement > sbyte.MaxValue)
                    {
                        Fail(env, $"the pc-indexed displacement {displacement} is outside -128..127");
                    }

                    return new Operand(OperandKind.PcIndexed, Displacement: (short)displacement,
                        IndexRegister: indexReg, IndexAddress: indexAddr, IndexLong: indexLong, EffectiveAddress: target);
                }

                if (displacement < short.MinValue || displacement > short.MaxValue)
                {
                    Fail(env, $"the pc displacement {displacement} is outside -32768..32767");
                }

                return new Operand(OperandKind.PcDisplacement, Displacement: (short)displacement, EffectiveAddress: target);
            }

            if (baseReg >= 0)
            {
                if (hasIndex)
                {
                    long displacement = hasConstant ? constant : 0;
                    if (displacement < sbyte.MinValue || displacement > sbyte.MaxValue)
                    {
                        Fail(env, $"the indexed displacement {displacement} is outside -128..127");
                    }

                    return new Operand(OperandKind.Indexed, Register: baseReg, Displacement: (short)displacement,
                        IndexRegister: indexReg, IndexAddress: indexAddr, IndexLong: indexLong);
                }

                if (hasConstant)
                {
                    if (constant < short.MinValue || constant > short.MaxValue)
                    {
                        Fail(env, $"the displacement {constant} is outside -32768..32767");
                    }

                    return new Operand(OperandKind.Displacement, Register: baseReg, Displacement: (short)constant);
                }

                return new Operand(OperandKind.AddressIndirect, Register: baseReg);
            }

            if (hasIndex)
            {
                Fail(env, "an index register needs a base register or pc");
            }

            if (hasConstant)
            {
                return ClassifyAbsolute(unchecked((uint)constant));
            }

            Fail(env, "an empty address expression");
        }

        Fail(env, "not an address expression: expected a register, a sum with a base register or pc, a constant, a symbol or abs_l(...)");
        return null!;
    }

    /// <summary>Resolve one operand expression. <paramref name="sizeCode"/> pins the register alias and the immediate width (-1: unpinned); <paramref name="eaSizeCode"/> pins a memory operand's cast width (-1: any).</summary>
    static Resolved ResolveOperand(RExpr expr, int sizeCode, int eaSizeCode, LowerEnv env, int wordOffset)
    {
        if (expr is RIdent ident)
        {
            if (MachineObjects.IsFlag(ident.Name))
            {
                Fail(env, $"'{ident.Name}' is a flag, not an operand");
            }

            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int aliasSize, out ReverseCType type))
            {
                if (kind == OperandKind.DataRegister && sizeCode >= 0 && aliasSize >= 0 && aliasSize != sizeCode)
                {
                    Fail(env, $"register '{ident.Name}' is {SizeName(aliasSize)}, the statement is {SizeName(sizeCode)}");
                }

                return new Resolved(new Operand(kind, Register: register),
                    Bytes: kind == OperandKind.DataRegister ? BytesOfSizeCode(aliasSize) : kind == OperandKind.AddressRegister ? 4 : 2,
                    type, Memory: false, Register: true, AliasSizeCode: aliasSize);
            }

            if (!TryEvalValue(expr, env, false, out long identValue))
            {
                Fail(env, $"'{ident.Name}' is not a register, a constant or a non-constant expression");
            }

            int immediateSize = sizeCode >= 0 ? sizeCode : 1;
            return new Resolved(new Operand(OperandKind.Immediate, Value: Mask(identValue, immediateSize), Size: immediateSize),
                BytesOfSizeCode(immediateSize), null, Memory: false, Register: false, AliasSizeCode: immediateSize);
        }

        if (expr is RDeref deref)
        {
            ReverseCType pointee = deref.Type.Pointee!;
            int bytes = TypeBytes(pointee, env);
            if (bytes is not (1 or 2 or 4))
            {
                Fail(env, $"operand type '{pointee.Render()}' is {bytes} bytes — not a byte, word or long");
            }

            if (eaSizeCode >= 0 && bytes != BytesOfSizeCode(eaSizeCode))
            {
                Fail(env, $"operand type '{pointee.Render()}' is {bytes} byte(s), the statement's size is {SizeName(eaSizeCode)}");
            }

            Operand operand = ResolveAddress(deref.Address, env, wordOffset);
            int sizeCodeOfBytes = SizeCodeOfBytes(bytes);
            return new Resolved(operand, bytes, pointee, Memory: true, Register: false, AliasSizeCode: sizeCodeOfBytes);
        }

        if (TryEvalValue(expr, env, false, out long constant))
        {
            int immediateSize = sizeCode >= 0 ? sizeCode : 1;
            return new Resolved(new Operand(OperandKind.Immediate, Value: Mask(constant, immediateSize), Size: immediateSize),
                BytesOfSizeCode(immediateSize), null, Memory: false, Register: false, AliasSizeCode: immediateSize);
        }

        Fail(env, "not an operand expression: expected a register, a dereferenced lvalue or a constant");
        return null!;
    }

    static int TypeBytes(ReverseCType type, LowerEnv env)
    {
        if (type.Kind == ReverseCTypeKind.Void)
        {
            return 0;
        }

        if (type.Kind == ReverseCTypeKind.Struct)
        {
            if (!env.StructSizes.TryGetValue(type.StructName!, out int size))
            {
                throw new ReverseCException("compile", env.File, env.Line, $"unknown struct '{type.StructName}'");
            }

            return size;
        }

        return type.Size;
    }

    // =========================================================================================
    // targets (assignment, op-assignment, inc/dec)
    // =========================================================================================

    sealed record Target(Operand Operand, int SizeCode, int Bytes, bool IsDataReg, bool IsAddrReg, bool IsMemory,
                        bool Signed, string TypeText);

    static Target ClassifyTarget(RExpr expr, LowerEnv env, int wordOffset)
    {
        if (expr is RIdent ident)
        {
            if (MachineObjects.IsFlag(ident.Name))
            {
                Fail(env, $"'{ident.Name}' is a flag, not an assignment target");
            }

            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int aliasSize, out ReverseCType type))
            {
                if (kind == OperandKind.DataRegister)
                {
                    return new Target(new Operand(kind, Register: register), aliasSize, BytesOfSizeCode(aliasSize),
                        IsDataReg: true, IsAddrReg: false, IsMemory: false, type.Signed, ident.Name);
                }

                if (kind == OperandKind.AddressRegister)
                {
                    return new Target(new Operand(kind, Register: register), 2, 4, IsDataReg: false, IsAddrReg: true,
                        IsMemory: false, false, ident.Name);
                }

                Fail(env, $"'{ident.Name}' is not an assignment target");
            }

            Fail(env, $"'{ident.Name}' is not an assignment target");
        }

        if (expr is RDeref deref)
        {
            ReverseCType pointee = deref.Type.Pointee!;
            int bytes = TypeBytes(pointee, env);
            if (bytes is not (1 or 2 or 4))
            {
                Fail(env, $"target type '{pointee.Render()}' is {bytes} bytes — not a byte, word or long");
            }

            Operand operand = ResolveAddress(deref.Address, env, wordOffset);
            return new Target(operand, SizeCodeOfBytes(bytes), bytes, IsDataReg: false, IsAddrReg: false, IsMemory: true,
                pointee.Signed, pointee.Render());
        }

        Fail(env, "not an assignment target: expected a register alias or a dereferenced lvalue");
        return null!;
    }

    // =========================================================================================
    // tier 1 — operators
    // =========================================================================================

    static void LowerAssign(RAssign assign, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        Target target = ClassifyTarget(assign.Target, env, 1);
        bool constant = TryEvalValue(assign.Value, env, false, out long c);

        if (target.IsDataReg)
        {
            int s = target.SizeCode;
            if (constant)
            {
                if (c >= sbyte.MinValue && c <= sbyte.MaxValue)
                {
                    var operands = new[]
                    {
                        new Operand(OperandKind.Immediate, Value: (uint)(c & 0xFF), Size: 1),
                        target.Operand
                    };
                    Emit(outcome, Instr(M68000.Family.Moveq, 2, address, operands), env);
                    return;
                }

                Emit(outcome, Instr(M68000.Family.Move, s, address,
                    new Operand(OperandKind.Immediate, Value: Mask(c, s), Size: s), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(assign.Value, s, s, env, 1);
            if (source.Register && source.Operand.Kind == OperandKind.AddressRegister && s == 0)
            {
                Fail(env, "move.b cannot read an address register");
            }

            if (!source.Register && !source.Memory)
            {
                Fail(env, "a move's source is a register, a memory lvalue or a constant");
            }

            Emit(outcome, Instr(M68000.Family.Move, s, address, source.Operand, target.Operand), env);
            return;
        }

        if (target.IsAddrReg)
        {
            if (constant)
            {
                Emit(outcome, Instr(M68000.Family.Movea, 2, address,
                    new Operand(OperandKind.Immediate, Value: Mask(c, 2), Size: 2), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(assign.Value, 2, 2, env, 1);
            if (source.Register && source.Operand.Kind == OperandKind.DataRegister && source.AliasSizeCode != 2)
            {
                Fail(env, $"to move '{source.Type?.Render() ?? "that"}' into an address register use the movea_w intrinsic");
            }

            if (!source.Register && !source.Memory)
            {
                Fail(env, "a movea's source is a register, a memory lvalue or a constant");
            }

            Emit(outcome, Instr(M68000.Family.Movea, 2, address, source.Operand, target.Operand), env);
            return;
        }

        // memory destination
        {
            int s = target.SizeCode;
            if (constant)
            {
                Emit(outcome, Instr(M68000.Family.Move, s, address,
                    new Operand(OperandKind.Immediate, Value: Mask(c, s), Size: s), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(assign.Value, s, s, env, 1);
            if (source.Memory || !source.Register)
            {
                Fail(env, "a move into memory needs a register source");
            }

            if (source.Operand.Kind == OperandKind.AddressRegister && s == 0)
            {
                Fail(env, "move.b cannot read an address register");
            }

            Emit(outcome, Instr(M68000.Family.Move, s, address, source.Operand, target.Operand), env);
        }
    }

    static Operand Immediate(long value, int sizeCode) =>
        new(OperandKind.Immediate, Value: Mask(value, sizeCode), Size: sizeCode);

    static void LowerOpAssign(ROpAssign opAssign, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        string op = opAssign.Op;
        Target target = ClassifyTarget(opAssign.Target, env, 1);

        if (op is "<<=" or ">>=")
        {
            LowerShift(op, target, opAssign.Value, env, outcome);
            return;
        }

        if (target.IsAddrReg)
        {
            if (op is not ("+=" or "-="))
            {
                Fail(env, $"'{op}' does not apply to an address register");
            }

            bool add = op == "+=";
            if (TryEvalValue(opAssign.Value, env, false, out long c))
            {
                if (c < 1 || c > 8)
                {
                    Fail(env, $"{course(add)} on an address register takes a constant in 1..8 (adda has no immediate form)");
                }

                Emit(outcome, Instr(add ? M68000.Family.Addq : M68000.Family.Subq, 2, address,
                    new Operand(OperandKind.Immediate, Value: (uint)c, Size: 1), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(opAssign.Value, 2, 2, env, 1);
            ValidateSourceForAlu(source, add ? M68000.Family.Add : M68000.Family.Sub, 2, env);
            Emit(outcome, Instr(add ? M68000.Family.Adda : M68000.Family.Suba, 2, address, source.Operand, target.Operand), env);
            return;
        }

        if (target.IsDataReg)
        {
            int s = target.SizeCode;
            if (TryEvalValue(opAssign.Value, env, false, out long c))
            {
                switch (op)
                {
                    case "+=" or "-=":
                    {
                        bool add = op == "+=";
                        if (c >= 1 && c <= 8)
                        {
                            Emit(outcome, Instr(add ? M68000.Family.Addq : M68000.Family.Subq, s, address,
                                new Operand(OperandKind.Immediate, Value: (uint)c, Size: 1), target.Operand), env);
                        }
                        else
                        {
                            Emit(outcome, Instr(add ? M68000.Family.Addi : M68000.Family.Subi, s, address,
                                Immediate(c, s), target.Operand), env);
                        }

                        return;
                    }
                    case "&=" or "|=" or "^=":
                    {
                        M68000.Family family = op == "&=" ? M68000.Family.Andi : op == "|=" ? M68000.Family.Ori : M68000.Family.Eori;
                        Emit(outcome, Instr(family, s, address, Immediate(c, s), target.Operand), env);
                        return;
                    }
                }
            }

            Resolved source = ResolveOperand(opAssign.Value, s, s, env, 1);
            M68000.Family opFamily = op switch
            {
                "+=" => M68000.Family.Add,
                "-=" => M68000.Family.Sub,
                "&=" => M68000.Family.And,
                "|=" => M68000.Family.Or,
                "^=" => M68000.Family.Eor,
                _ => throw new ReverseCException("compile", env.File, env.Line, $"unknown operator '{op}'")
            };
            ValidateSourceForAlu(source, opFamily, s, env);
            if (op == "^=" && source.Operand.Kind != OperandKind.DataRegister)
            {
                Fail(env, "eor's source is a data register");
            }

            Emit(outcome, Instr(opFamily, s, address, source.Operand, target.Operand), env);
            return;
        }

        // memory destination
        {
            int s = target.SizeCode;
            if (TryEvalValue(opAssign.Value, env, false, out long c))
            {
                switch (op)
                {
                    case "+=" or "-=":
                    {
                        bool add = op == "+=";
                        if (c >= 1 && c <= 8)
                        {
                            Emit(outcome, Instr(add ? M68000.Family.Addq : M68000.Family.Subq, s, address,
                                new Operand(OperandKind.Immediate, Value: (uint)c, Size: 1), target.Operand), env);
                        }
                        else
                        {
                            Emit(outcome, Instr(add ? M68000.Family.Addi : M68000.Family.Subi, s, address,
                                Immediate(c, s), target.Operand), env);
                        }

                        return;
                    }
                    case "&=" or "|=" or "^=":
                    {
                        M68000.Family family = op == "&=" ? M68000.Family.Andi : op == "|=" ? M68000.Family.Ori : M68000.Family.Eori;
                        Emit(outcome, Instr(family, s, address, Immediate(c, s), target.Operand), env);
                        return;
                    }
                }
            }

            Resolved source = ResolveOperand(opAssign.Value, s, s, env, 1);
            if (source.Operand.Kind != OperandKind.DataRegister)
            {
                Fail(env, "a memory destination takes a data register source");
            }

            M68000.Family opsFamily = op switch
            {
                "+=" => M68000.Family.Add,
                "-=" => M68000.Family.Sub,
                "&=" => M68000.Family.And,
                "|=" => M68000.Family.Or,
                "^=" => M68000.Family.Eor,
                _ => throw new ReverseCException("compile", env.File, env.Line, $"unknown operator '{op}'")
            };
            // The decoder's family table is the authority on which effective addresses each line
            // accepts (it answers byte memory-destination forms on this part); the lowering follows it.
            Emit(outcome, Instr(opsFamily, s, address, source.Operand, target.Operand), env);
        }
    }

    static string course(bool add) => add ? "an add" : "a subtract";

    static void ValidateSourceForAlu(Resolved source, M68000.Family family, int sizeCode, LowerEnv env)
    {
        if (source.Operand.Kind == OperandKind.AddressRegister)
        {
            bool allowed = family is M68000.Family.Add or M68000.Family.Sub or M68000.Family.Adda or M68000.Family.Suba
                or M68000.Family.Cmp or M68000.Family.Cmpa;
            if (!allowed || sizeCode == 0)
            {
                Fail(env, $"{family.ToString().ToLowerInvariant()}.{SizeName(sizeCode)} cannot read an address register");
            }
        }

        if (source.Operand.Kind is OperandKind.StatusRegister or OperandKind.ConditionCodeRegister)
        {
            Fail(env, "sr/ccr is not an arithmetic operand");
        }
    }

    static void LowerShift(string op, Target target, RExpr value, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        bool left = op == "<<=";

        if (target.IsAddrReg)
        {
            Fail(env, $"'{op}' does not apply to an address register");
        }

        if (target.IsMemory)
        {
            if (target.Bytes != 2)
            {
                Fail(env, "a memory shift is word-sized only");
            }

            if (!TryEvalValue(value, env, false, out long bits) || bits != 1)
            {
                Fail(env, "a memory shift has count 1 only");
            }

            M68000.Family shiftFamily = (left, target.Signed) switch
            {
                (true, true) => M68000.Family.Asl,
                (false, true) => M68000.Family.Asr,
                (true, false) => M68000.Family.Lsl,
                (false, false) => M68000.Family.Lsr
            };
            Emit(outcome, Instr(shiftFamily, 1, address, target.Operand), env);
            return;
        }

        int s = target.SizeCode;
        M68000.Family family = (left, target.Signed) switch
        {
            (true, true) => M68000.Family.Asl,
            (false, true) => M68000.Family.Asr,
            (true, false) => M68000.Family.Lsl,
            (false, false) => M68000.Family.Lsr
        };

        if (TryEvalValue(value, env, false, out long count))
        {
            if (count < 1 || count > 8)
            {
                Fail(env, $"shift count {count} is outside 1..8 (or use a data register)");
            }

            Emit(outcome, Instr(family, s, address,
                new Operand(OperandKind.Immediate, Value: (uint)count, Size: 1), target.Operand), env);
            return;
        }

        Resolved source = ResolveOperand(value, -1, -1, env, 1);
        if (source.Operand.Kind != OperandKind.DataRegister)
        {
            Fail(env, "a variable shift count is a data register alias");
        }

        Emit(outcome, Instr(family, s, address, source.Operand, target.Operand), env);
    }

    static void LowerIncDec(RIncDec incDec, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        Target target = ClassifyTarget(incDec.Target, env, 1);
        bool add = incDec.Delta > 0;
        int s = target.IsAddrReg ? 2 : target.SizeCode;
        Emit(outcome, Instr(add ? M68000.Family.Addq : M68000.Family.Subq, s, address,
            new Operand(OperandKind.Immediate, Value: 1, Size: 1), target.Operand), env);
    }

    // =========================================================================================
    // tier 3 — sugars (word-form branches, fixed patterns)
    // =========================================================================================

    static uint LabelAddress(string name, LowerEnv env)
    {
        uint? address = env.Symbols(name);
        if (address is null)
        {
            Fail(env, $"unknown label or symbol '{name}'");
        }

        return address!.Value;
    }

    static int ConditionOf(RExpr expr, LowerEnv env)
    {
        if (expr is RIdent ident && Conditions.TryParse(ident.Name, out int condition))
        {
            return condition;
        }

        Fail(env, "a sugar's condition is one of t/f/hi/ls/cc/cs/ne/eq/vc/vs/pl/mi/ge/lt/gt/le");
        return 0;
    }

    static uint TargetAddress(RExpr expr, LowerEnv env)
    {
        if (expr is RIdent ident)
        {
            return LabelAddress(ident.Name, env);
        }

        if (TryEvalValue(expr, env, true, out long value))
        {
            return unchecked((uint)value);
        }

        Fail(env, "a branch target is a label, a symbol or a constant address");
        return 0;
    }

    static int EmitBranch(int condition, uint address, uint target, LowerEnv env, LowerOutcome outcome)
    {
        long displacement = unchecked((long)target - (address + 2));
        if (displacement < short.MinValue || displacement > short.MaxValue)
        {
            Fail(env, "the branch displacement does not fit the word form");
        }

        ushort opcode = condition < 0 ? (ushort)0x6000 : unchecked((ushort)(0x6000 | (condition << 8)));
        ushort word = unchecked((ushort)(short)displacement);
        var instruction = new Instruction
        {
            Address = address,
            Family = condition < 0 ? M68000.Family.Bra : M68000.Family.Bcc,
            Size = 1,
            Condition = condition < 0 ? 0 : condition,
            BranchWord = true,
            Target = target,
            Words = ImmutableArray.Create(opcode, word)
        };
        outcome.Instructions.Add(instruction);
        outcome.Words.Add(opcode);
        outcome.Words.Add(word);
        return 4;
    }

    static void LowerSugar(RStmt statement, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        switch (statement)
        {
            case RGoto go:
                EmitBranch(-1, address, LabelAddress(go.Label, env), env, outcome);
                return;

            case RIf ifs:
            {
                int condition = ConditionOf(ifs.Condition, env);
                if (ifs.Else is null && ifs.Then is RGoto thenGo)
                {
                    EmitBranch(condition, address, LabelAddress(thenGo.Label, env), env, outcome);
                    return;
                }

                if (ifs.Else is null)
                {
                    LowerOutcome thenOutcome = LowerAt(ifs.Then, address + 4, env);
                    uint end = address + 4 + (uint)thenOutcome.Length;
                    EmitBranch(Conditions.Invert(condition), address, end, env, outcome);
                    Append(outcome, thenOutcome);
                    return;
                }

                if (ifs.Then is RGoto thenLabel)
                {
                    if (ifs.Else is RGoto elseLabel)
                    {
                        EmitBranch(condition, address, LabelAddress(thenLabel.Label, env), env, outcome);
                        EmitBranch(-1, address + 4, LabelAddress(elseLabel.Label, env), env, outcome);
                        return;
                    }

                    LowerOutcome elseOutcome = LowerAt(ifs.Else, address + 8, env);
                    uint end = address + 8 + (uint)elseOutcome.Length;
                    EmitBranch(condition, address, LabelAddress(thenLabel.Label, env), env, outcome);
                    EmitBranch(-1, address + 4, end, env, outcome);
                    Append(outcome, elseOutcome);
                    return;
                }

                LowerOutcome thenBody = LowerAt(ifs.Then, address + 4, env);
                uint branchAddress = address + 4 + (uint)thenBody.Length;
                if (ifs.Else is RGoto elseGo)
                {
                    uint elseTarget = LabelAddress(elseGo.Label, env);
                    EmitBranch(Conditions.Invert(condition), address, elseTarget, env, outcome);
                    Append(outcome, thenBody);
                    EmitBranch(-1, branchAddress, elseTarget, env, outcome);
                    return;
                }

                LowerOutcome elseBody = LowerAt(ifs.Else, branchAddress + 4, env);
                uint finish = branchAddress + 4 + (uint)elseBody.Length;
                EmitBranch(Conditions.Invert(condition), address, branchAddress + 4, env, outcome);
                Append(outcome, thenBody);
                EmitBranch(-1, branchAddress, finish, env, outcome);
                Append(outcome, elseBody);
                return;
            }

            case RWhile whiles:
            {
                int condition = ConditionOf(whiles.Condition, env);
                LowerOutcome body = LowerAt(whiles.Body, address + 4, env);
                uint end = address + 8 + (uint)body.Length;
                EmitBranch(Conditions.Invert(condition), address, end, env, outcome);
                Append(outcome, body);
                EmitBranch(-1, address + 4 + (uint)body.Length, address, env, outcome);
                return;
            }

            case RDoWhile doWhile:
            {
                int condition = ConditionOf(doWhile.Condition, env);
                LowerOutcome body = LowerAt(doWhile.Body, address, env);
                Append(outcome, body);
                EmitBranch(condition, address + (uint)body.Length, address, env, outcome);
                return;
            }

            case RFor forLoop:
            {
                int condition = ConditionOf(forLoop.Condition, env);
                uint pc = address;
                if (forLoop.Init is not null)
                {
                    LowerOutcome init = LowerAt(forLoop.Init, pc, env);
                    Append(outcome, init);
                    pc += (uint)init.Length;
                }

                uint top = pc;
                LowerOutcome body = LowerAt(forLoop.Body, top + 4, env);
                LowerOutcome? step = forLoop.Step is null ? null : LowerAt(forLoop.Step, top + 4 + (uint)body.Length, env);
                int stepLength = step?.Length ?? 0;
                uint end = top + 8 + (uint)body.Length + (uint)stepLength;
                EmitBranch(Conditions.Invert(condition), top, end, env, outcome);
                Append(outcome, body);
                if (step is not null)
                {
                    Append(outcome, step);
                }

                EmitBranch(-1, end - 4, top, env, outcome);
                return;
            }
        }

        Fail(env, "not a sugar");
    }

    // =========================================================================================
    // tier 3 — catalogue-keyed sugars: TOS calls and machine idioms, one fixed lowering each
    // =========================================================================================

    static void EmitStep(LowerOutcome outcome, LowerEnv env, ref uint at, Instruction instruction)
    {
        LowerEnv step = env.Clone();
        step.Address = at;
        int before = outcome.Words.Count;
        Emit(outcome, instruction, step);
        at = unchecked(at + (uint)((outcome.Words.Count - before) * 2));
    }

    static Operand AddressOperand(uint address, AddressEncoding encoding)
    {
        uint word = address & 0xFFFF;
        switch (encoding)
        {
            case AddressEncoding.Long:
                return new Operand(OperandKind.AbsoluteLong, Value: address & 0x00FF_FFFF, EffectiveAddress: address & 0x00FF_FFFF);
            case AddressEncoding.Long28:
            {
                uint extended = SugarRegistry.LongForm(address, 28);
                return new Operand(OperandKind.AbsoluteLong, Value: extended, EffectiveAddress: extended & 0x00FF_FFFF);
            }

            case AddressEncoding.Long32:
            {
                uint extended = SugarRegistry.LongForm(address, 32);
                return new Operand(OperandKind.AbsoluteLong, Value: extended, EffectiveAddress: extended & 0x00FF_FFFF);
            }

            default:
                return new Operand(OperandKind.AbsoluteShort, Value: word,
                    EffectiveAddress: unchecked((uint)(int)(short)word) & 0x00FF_FFFF);
        }
    }

    /// <summary>An argument expression for a sugar slot: a symbol or constant evaluates to an immediate, anything else resolves as an operand.</summary>
    static Resolved ResolveSugarArgument(RExpr expr, int sizeCode, LowerEnv env, int wordOffset)
    {
        bool register = expr is RIdent ident &&
                        MachineObjects.TryParseRegister(ident.Name, out _, out _, out _, out _);
        if (!register && expr is not RDeref && TryEvalValue(expr, env, true, out long value))
        {
            return new Resolved(
                new Operand(OperandKind.Immediate, Value: Mask(value, sizeCode), Size: sizeCode),
                BytesOfSizeCode(sizeCode),
                null,
                Memory: false,
                Register: false,
                AliasSizeCode: sizeCode);
        }

        return ResolveOperand(expr, sizeCode, sizeCode, env, wordOffset);
    }

    static int SugarConst(RExpr expr, int min, int max, string name, string what, LowerEnv env)
    {
        int value = ConstArgument(expr, env, name);
        if (value < min || value > max)
        {
            Fail(env, $"{name}: {what} {value} is outside {min}..{max}");
        }

        return value;
    }

    static void LowerSugarCall(SugarEntry entry, ImmutableArray<RExpr> args, LowerEnv env, LowerOutcome outcome)
    {
        if (!entry.Fixed)
        {
            Fail(env, $"sugar '{entry.Name}' has no fixed lowering: {entry.Refusal}");
        }

        Need(args, entry.Args.Length, entry.Name, env);

        switch (entry.Idiom)
        {
            case SugarIdiom.PushSelectorTrap:
            case SugarIdiom.PackedSelectorPea:
            case SugarIdiom.PackedArgumentsPea:
                LowerOsCall(entry, args, env, outcome);
                return;

            case SugarIdiom.PsgSelect:
            {
                int reg = SugarConst(args[0], 0, 15, entry.Name, "PSG register index", env);
                Emit(outcome, Instr(M68000.Family.Move, 0, env.Address,
                    Immediate(reg, 0), AddressOperand(entry.Address, entry.Encoding)), env);
                return;
            }

            case SugarIdiom.PsgWrite:
            {
                int reg = SugarConst(args[0], 0, 15, entry.Name, "PSG register index", env);
                uint at = env.Address;
                EmitStep(outcome, env, ref at, Instr(M68000.Family.Move, 0, at,
                    Immediate(reg, 0), AddressOperand(entry.Address, entry.Encoding)));
                Resolved value = ResolveSugarArgument(args[1], 0, env, 1);
                if (value.Register && value.Operand.Kind == OperandKind.AddressRegister)
                {
                    Fail(env, "move.b cannot read an address register");
                }

                EmitStep(outcome, env, ref at, Instr(M68000.Family.Move, 0, at, value.Operand,
                    AddressOperand(entry.Address2, entry.Encoding)));
                return;
            }

            case SugarIdiom.PaletteSet:
            {
                int index = SugarConst(args[0], 0, 15, entry.Name, "palette index", env);
                Resolved word = ResolveSugarArgument(args[1], 1, env, 1);
                Emit(outcome, Instr(M68000.Family.Move, 1, env.Address, word.Operand,
                    AddressOperand(unchecked(entry.Address + (uint)(2 * index)), entry.Encoding)), env);
                return;
            }

            case SugarIdiom.PaletteAdd:
            {
                int index = SugarConst(args[0], 0, 15, entry.Name, "palette index", env);
                int word = SugarConst(args[1], 0, 0xFFFF, entry.Name, "palette word", env) & 0xFFFF;
                Emit(outcome, Instr(M68000.Family.Addi, 1, env.Address, Immediate(word, 1),
                    AddressOperand(unchecked(entry.Address + (uint)(2 * index)), entry.Encoding)), env);
                return;
            }

            case SugarIdiom.ShifterMode:
            {
                int mode = SugarConst(args[0], 0, 3, entry.Name, "shifter mode", env);
                Emit(outcome, Instr(M68000.Family.Move, 0, env.Address, Immediate(mode, 0),
                    AddressOperand(entry.Address, entry.Encoding)), env);
                return;
            }

            case SugarIdiom.ShifterModeClr:
                Emit(outcome, Instr(M68000.Family.Clr, 0, env.Address,
                    AddressOperand(entry.Address, entry.Encoding)), env);
                return;

            case SugarIdiom.MfpEnable:
            case SugarIdiom.MfpAck:
            {
                int source = SugarConst(args[0], 0, 15, entry.Name, "MFP source", env);
                if (HardwareRegisters.MfpSource(source) is null)
                {
                    Fail(env, $"{entry.Name}: the catalogue has no MFP source {source}");
                }

                uint address = source >= 8 ? entry.Address2 : entry.Address;
                int bit = 1 << (source & 7);
                int value = entry.Idiom == SugarIdiom.MfpEnable ? bit : (0xFF ^ bit) & 0xFF;
                Emit(outcome, Instr(M68000.Family.Move, 0, env.Address, Immediate(value, 0),
                    AddressOperand(address, entry.Encoding)), env);
                return;
            }

            case SugarIdiom.MfpEnableBset:
            case SugarIdiom.MfpAckBclr:
            {
                int source = SugarConst(args[0], 0, 15, entry.Name, "MFP source", env);
                if (HardwareRegisters.MfpSource(source) is null)
                {
                    Fail(env, $"{entry.Name}: the catalogue has no MFP source {source}");
                }

                uint address = source >= 8 ? entry.Address2 : entry.Address;
                int bit = source & 7;
                M68000.Family family = entry.Idiom == SugarIdiom.MfpEnableBset ? M68000.Family.Bset : M68000.Family.Bclr;
                Emit(outcome, Instr(family, 0, env.Address,
                    new Operand(OperandKind.Immediate, Value: (uint)bit, Size: 1),
                    AddressOperand(address, entry.Encoding)), env);
                return;
            }

            case SugarIdiom.VectorInstall:
            {
                int slot = ConstArgument(args[0], env, entry.Name);
                uint address = unchecked((uint)slot);
                if (!LowMemoryMap.Rows.Any(row => row.IsVector && row.Address == address))
                {
                    Fail(env, entry.Name + ": slot 0x" + address.ToString("X6", CultureInfo.InvariantCulture) +
                               " is not a catalogue vector row (LowMemoryMap)");
                }

                Resolved handler = ResolveSugarArgument(args[1], 2, env, 1);
                Emit(outcome, Instr(M68000.Family.Move, 2, env.Address, handler.Operand,
                    AddressOperand(address, entry.Encoding)), env);
                return;
            }

            default:
                Fail(env, $"sugar '{entry.Name}' has no fixed lowering");
                return;
        }
    }

    static void EmitOsPush(SugarEntry entry, RExpr arg, int sizeCode, LowerEnv env, LowerOutcome outcome, ref uint at)
    {
        if (arg is RCall call && call.Name == "pea")
        {
            if (call.Args.Length != 1 || sizeCode != 2)
            {
                Fail(env, $"{entry.Name}: pea(...) wraps one long address argument");
            }

            LowerEnv step = env.Clone();
            step.Address = at;
            Operand address = ResolveAddress(call.Args[0], step, 1);
            CheckControlEa(address, step, "pea");
            EmitStep(outcome, env, ref at, Instr(M68000.Family.Pea, 2, at, address));
            return;
        }

        if (arg is RCall zero && zero.Name == "clr")
        {
            if (zero.Args.Length != 0)
            {
                Fail(env, $"{entry.Name}: clr() takes no argument");
            }

            EmitStep(outcome, env, ref at, Instr(M68000.Family.Clr, sizeCode, at,
                new Operand(OperandKind.PreDecrement, Register: 7)));
            return;
        }

        LowerEnv pushEnv = env.Clone();
        pushEnv.Address = at;
        Resolved source = ResolveSugarArgument(arg, sizeCode, pushEnv, 1);
        EmitStep(outcome, env, ref at, Instr(M68000.Family.Move, sizeCode, at, source.Operand,
            new Operand(OperandKind.PreDecrement, Register: 7)));
    }

    static void EmitPackedPea(SugarEntry entry, int high, int low, LowerEnv env, LowerOutcome outcome, ref uint at)
    {
        // PEA abs.l pushes the long: its high word lands at sp+0, its low word at sp+2.
        uint packed = unchecked(((uint)(high & 0xFFFF) << 16) | (uint)(low & 0xFFFF));
        var operand = new Operand(OperandKind.AbsoluteLong, Value: packed, EffectiveAddress: packed & 0x00FF_FFFF);
        EmitStep(outcome, env, ref at, Instr(M68000.Family.Pea, 2, at, operand));
    }

    static int PackedWord(SugarEntry entry, RExpr arg, int index, LowerEnv env)
    {
        int value = SugarConst(arg, 0, 0xFFFF, entry.Name, $"packed word argument {entry.Args[index].Name}", env);
        return value & 0xFFFF;
    }

    static void LowerOsCall(SugarEntry entry, ImmutableArray<RExpr> args, LowerEnv env, LowerOutcome outcome)
    {
        uint at = env.Address;
        int total = 2;
        foreach (SugarArgument argument in entry.Args)
        {
            total += argument.Size;
        }

        // The caller pushes arguments right-to-left, then the selector word last (EmuTOS bindings:
        // include/bdosbind.h trap1, biosbind.h/xbiosbind.h move.w %op,-(sp)). The argument's own
        // expression pins the push instruction: move.{w,l}, pea(address) or clr().
        // The packed-Pea BIOS/XBIOS forms share one Pea long between two word slots:
        //   PackedSelectorPea:  pea((selector << 16) | arg0) — remaining arguments pushed before it,
        //                       no separate selector push (the Pea supplies the selector word).
        //   PackedArgumentsPea: pea((arg0 << 16) | arg1) — remaining arguments before it, then the
        //                       normal move.w #selector,-(sp).
        int firstNormalArgument; // arguments [firstNormalArgument .. n-1] use EmitOsPush
        bool selectorPush;
        switch (entry.Idiom)
        {
            case SugarIdiom.PackedSelectorPea:
                firstNormalArgument = 1;
                selectorPush = false;
                break;
            case SugarIdiom.PackedArgumentsPea:
                firstNormalArgument = 2;
                selectorPush = true;
                break;
            default:
                firstNormalArgument = 0;
                selectorPush = true;
                break;
        }

        for (int i = entry.Args.Length - 1; i >= firstNormalArgument; i--)
        {
            int sizeCode = entry.Args[i].Size == 4 ? 2 : 1;
            EmitOsPush(entry, args[i], sizeCode, env, outcome, ref at);
        }

        switch (entry.Idiom)
        {
            case SugarIdiom.PackedSelectorPea:
            {
                int word0 = PackedWord(entry, args[0], 0, env);
                EmitPackedPea(entry, entry.Selector, word0, env, outcome, ref at);
                break;
            }

            case SugarIdiom.PackedArgumentsPea:
            {
                int word0 = PackedWord(entry, args[0], 0, env);
                int word1 = PackedWord(entry, args[1], 1, env);
                EmitPackedPea(entry, word0, word1, env, outcome, ref at);
                break;
            }
        }

        if (selectorPush)
        {
            EmitStep(outcome, env, ref at, Instr(M68000.Family.Move, 1, at,
                new Operand(OperandKind.Immediate, Value: (uint)(entry.Selector & 0xFFFF), Size: 1),
                new Operand(OperandKind.PreDecrement, Register: 7)));
        }

        var trap = new Instruction
        {
            Address = at,
            Family = M68000.Family.Trap,
            TrapVector = entry.Trap,
            Operands = ImmutableArray<Operand>.Empty
        };
        EmitStep(outcome, env, ref at, trap);

        var sp = new Operand(OperandKind.AddressRegister, Register: 7);
        switch (entry.Cleanup)
        {
            case OsCleanupStyle.NoAdjust:
                return;

            case OsCleanupStyle.AddaW when total > 8:
                EmitStep(outcome, env, ref at, Instr(M68000.Family.Adda, 1, at,
                    new Operand(OperandKind.Immediate, Value: (uint)total, Size: 1), sp));
                return;

            case OsCleanupStyle.AddaL when total > 8:
                EmitStep(outcome, env, ref at, Instr(M68000.Family.Adda, 2, at,
                    new Operand(OperandKind.Immediate, Value: (uint)total, Size: 2), sp));
                return;

            case OsCleanupStyle.AddqW when total <= 8:
                EmitStep(outcome, env, ref at, Instr(M68000.Family.Addq, 1, at,
                    new Operand(OperandKind.Immediate, Value: (uint)total, Size: 1), sp));
                return;

            default:
                if (total <= 8)
                {
                    EmitStep(outcome, env, ref at, Instr(M68000.Family.Addq, 2, at,
                        new Operand(OperandKind.Immediate, Value: (uint)total, Size: 1), sp));
                }
                else
                {
                    EmitStep(outcome, env, ref at, Instr(M68000.Family.Lea, 2, at,
                        new Operand(OperandKind.Displacement, Register: 7, Displacement: (short)total), sp));
                }

                return;
        }
    }

    // =========================================================================================
    // tier 2 — mnemonic intrinsics
    // =========================================================================================

    static readonly string[] ShiftStems = ["asl", "asr", "lsl", "lsr", "rol", "ror", "roxl", "roxr"];

    static (string Stem, int SizeCode) SplitSize(string name)
    {
        if (name.EndsWith("_b", StringComparison.Ordinal))
        {
            return (name[..^2], 0);
        }

        if (name.EndsWith("_w", StringComparison.Ordinal))
        {
            return (name[..^2], 1);
        }

        if (name.EndsWith("_l", StringComparison.Ordinal))
        {
            return (name[..^2], 2);
        }

        return (name, -1);
    }

    static void Need(ImmutableArray<RExpr> args, int count, string name, LowerEnv env)
    {
        if (args.Length != count)
        {
            Fail(env, $"{name} takes {count} argument(s), got {args.Length}");
        }
    }

    static int ConstArgument(RExpr expr, LowerEnv env, string name)
    {
        if (!TryEvalValue(expr, env, false, out long value))
        {
            Fail(env, $"{name} needs a constant here");
        }

        return unchecked((int)value);
    }

    static int AddressRegisterArgument(RExpr expr, LowerEnv env, string name)
    {
        if (expr is RIdent ident && AnRegister(ident.Name, out int register))
        {
            return register;
        }

        Fail(env, $"{name} needs an address register (a0..a6 or sp)");
        return 0;
    }

    static (int Register, int SizeCode) DataRegisterArgument(RExpr expr, LowerEnv env, string name)
    {
        if (expr is RIdent ident &&
            MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int sizeCode, out _) &&
            kind == OperandKind.DataRegister)
        {
            return (register, sizeCode);
        }

        Fail(env, $"{name} needs a data register alias (d0l..d7l, d0w.., d0b..)");
        return (0, 0);
    }

    static Operand ExgRegister(RExpr expr, LowerEnv env, string name)
    {
        if (expr is RIdent ident &&
            MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int sizeCode, out _) &&
            kind is OperandKind.DataRegister or OperandKind.AddressRegister &&
            (kind == OperandKind.AddressRegister || sizeCode == 2))
        {
            return new Operand(kind, Register: register);
        }

        Fail(env, "exg takes two registers (dNl and/or aN)");
        return null!;
    }

    static (Operand A, Resolved RA, Operand B, Resolved RB) ResolveTwo(RExpr first, RExpr second, int sizeCode,
        int eaSizeFirst, int eaSizeSecond, int prefixWords, LowerEnv env)
    {
        int wordOffset = 1 + prefixWords;
        Resolved a = ResolveOperand(first, sizeCode, eaSizeFirst, env, wordOffset);
        wordOffset += ExtWords(a.Operand);
        Resolved b = ResolveOperand(second, sizeCode, eaSizeSecond, env, wordOffset);
        return (a.Operand, a, b.Operand, b);
    }

    static void LowerIntrinsic(string name, ImmutableArray<RExpr> args, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;

        // ---- no-argument instructions ---------------------------------------------------------
        switch (name)
        {
            case "nop": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Nop, 1, address), env); return;
            case "reset": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Reset, 1, address), env); return;
            case "rts": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Rts, 1, address), env); return;
            case "rtr": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Rtr, 1, address), env); return;
            case "rte": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Rte, 1, address), env); return;
            case "trapv": Need(args, 0, name, env); Emit(outcome, Instr(M68000.Family.Trapv, 1, address), env); return;
            case "illegal":
                Fail(env, "illegal has no spelling: the encoding is not an instruction (vector 4)");
                return;
            case "trap":
            {
                if (args.Length != 1)
                {
                    Fail(env, "trap takes a vector (the selector is a pushed word, not a trap argument)");
                }

                int vector = ConstArgument(args[0], env, name);
                if (vector < 0 || vector > 15)
                {
                    Fail(env, $"trap vector {vector} is outside 0..15");
                }

                var instruction = new Instruction
                {
                    Address = address,
                    Family = M68000.Family.Trap,
                    TrapVector = vector,
                    Operands = ImmutableArray<Operand>.Empty
                };
                Emit(outcome, instruction, env);
                return;
            }
            case "stop":
            {
                Need(args, 1, name, env);
                int immediate = ConstArgument(args[0], env, name) & 0xFFFF;
                Emit(outcome, Instr(M68000.Family.Stop, 1, address, new Operand(OperandKind.Immediate, Value: (uint)immediate, Size: 1)), env);
                return;
            }
        }

        // ---- branches --------------------------------------------------------------------------
        if (name.StartsWith("bra_", StringComparison.Ordinal) || name.StartsWith("bsr_", StringComparison.Ordinal))
        {
            bool wordForm = name.EndsWith("_w", StringComparison.Ordinal);
            bool shortForm = name.EndsWith("_s", StringComparison.Ordinal);
            if (!wordForm && !shortForm)
            {
                Fail(env, $"'{name}' names a branch form: bra_s/bra_w/bsr_s/bsr_w");
            }

            Need(args, 1, name, env);
            uint target = TargetAddress(args[0], env);
            M68000.Family family = name.StartsWith("bra", StringComparison.Ordinal) ? M68000.Family.Bra : M68000.Family.Bsr;
            var instruction = new Instruction
            {
                Address = address,
                Family = family,
                Size = wordForm ? 1 : 0,
                Condition = family == M68000.Family.Bsr ? 1 : 0,
                BranchWord = wordForm,
                Target = target,
                Operands = ImmutableArray<Operand>.Empty
            };
            Emit(outcome, instruction, env);
            return;
        }

        if (name.Length >= 5 && name[0] == 'b' && name.EndsWith("_s", StringComparison.Ordinal) ||
            name.Length >= 5 && name[0] == 'b' && name.EndsWith("_w", StringComparison.Ordinal))
        {
            string middle = name[1..^2];
            if (Conditions.TryParse(middle, out int condition))
            {
                Need(args, 1, name, env);
                bool wordForm = name.EndsWith("_w", StringComparison.Ordinal);
                var instruction = new Instruction
                {
                    Address = address,
                    Family = M68000.Family.Bcc,
                    Size = wordForm ? 1 : 0,
                    Condition = condition,
                    BranchWord = wordForm,
                    Target = TargetAddress(args[0], env),
                    Operands = ImmutableArray<Operand>.Empty
                };
                Emit(outcome, instruction, env);
                return;
            }
        }

        if (name.Length >= 3 && name.StartsWith("db", StringComparison.Ordinal) &&
            Conditions.TryParse(name[2..], out int dbCondition))
        {
            Need(args, 2, name, env);
            (int register, _) = DataRegisterArgument(args[0], env, name);
            var instruction = new Instruction
            {
                Address = address,
                Family = M68000.Family.Dbcc,
                Size = 1,
                Condition = dbCondition,
                BranchWord = true,
                Target = TargetAddress(args[1], env),
                Operands = ImmutableArray.Create(new Operand(OperandKind.DataRegister, Register: register))
            };
            Emit(outcome, instruction, env);
            return;
        }

        if (name.Length is 2 or 3 && name[0] == 's' && Conditions.TryParse(name[1..], out int setCondition))
        {
            Need(args, 1, name, env);
            Resolved ea = ResolveOperand(args[0], 0, 0, env, 1);
            if (!ea.Memory && ea.Operand.Kind != OperandKind.DataRegister)
            {
                Fail(env, $"{name} takes a data register or a byte memory lvalue");
            }

            var instruction = new Instruction
            {
                Address = address,
                Family = M68000.Family.Scc,
                Size = 0,
                Condition = setCondition,
                Operands = ImmutableArray.Create(ea.Operand)
            };
            Emit(outcome, instruction, env);
            return;
        }

        // ---- address, move and exchange intrinsics ----------------------------------------------
        switch (name)
        {
            case "lea":
            {
                Need(args, 2, name, env);
                Operand source = ResolveAddress(args[0], env, 1);
                CheckControlEa(source, env, name);
                int an = AddressRegisterArgument(args[1], env, name);
                Emit(outcome, Instr(M68000.Family.Lea, 2, address, source, new Operand(OperandKind.AddressRegister, Register: an)), env);
                return;
            }
            case "pea":
            {
                Need(args, 1, name, env);
                Operand source = ResolveAddress(args[0], env, 1);
                CheckControlEa(source, env, name);
                Emit(outcome, Instr(M68000.Family.Pea, 2, address, source), env);
                return;
            }
            case "jmp":
            case "jsr":
            {
                Need(args, 1, name, env);
                Operand source = ResolveAddress(args[0], env, 1);
                CheckControlEa(source, env, name);
                Emit(outcome, Instr(name == "jmp" ? M68000.Family.Jmp : M68000.Family.Jsr, 2, address, source), env);
                return;
            }
            case "link":
            {
                Need(args, 2, name, env);
                int an = AddressRegisterArgument(args[0], env, name);
                int displacement = ConstArgument(args[1], env, name);
                if (displacement < short.MinValue || displacement > short.MaxValue)
                {
                    Fail(env, $"link displacement {displacement} is outside -32768..32767");
                }

                Emit(outcome, Instr(M68000.Family.Link, 2, address,
                    new Operand(OperandKind.AddressRegister, Register: an, Displacement: (short)displacement)), env);
                return;
            }
            case "unlk":
            {
                Need(args, 1, name, env);
                int an = AddressRegisterArgument(args[0], env, name);
                Emit(outcome, Instr(M68000.Family.Unlk, 2, address, new Operand(OperandKind.AddressRegister, Register: an)), env);
                return;
            }
            case "swap":
            {
                Need(args, 1, name, env);
                (int register, int sizeCode) = DataRegisterArgument(args[0], env, name);
                if (sizeCode != 2)
                {
                    Fail(env, "swap takes a long alias (dNl)");
                }

                Emit(outcome, Instr(M68000.Family.Swap, 1, address, new Operand(OperandKind.DataRegister, Register: register)), env);
                return;
            }
            case "exg":
            {
                Need(args, 2, name, env);
                Operand first = ExgRegister(args[0], env, name);
                Operand second = ExgRegister(args[1], env, name);
                Emit(outcome, Instr(M68000.Family.Exg, 2, address, first, second), env);
                return;
            }
            case "move_to_usp":
            case "move_from_usp":
            {
                Need(args, 1, name, env);
                int an = AddressRegisterArgument(args[0], env, name);
                var areg = new Operand(OperandKind.AddressRegister, Register: an);
                var usp = new Operand(OperandKind.UserStackPointer);
                Emit(outcome, Instr(M68000.Family.MoveUsp, 2, address,
                    name == "move_to_usp" ? [areg, usp] : [usp, areg]), env);
                return;
            }
            case "move_from_sr":
            {
                Need(args, 1, name, env);
                Resolved ea = ResolveOperand(args[0], 1, 1, env, 1);
                Emit(outcome, Instr(M68000.Family.MoveFromSr, 1, address, new Operand(OperandKind.StatusRegister), ea.Operand), env);
                return;
            }
            case "move_to_sr":
            case "move_to_ccr":
            {
                Need(args, 1, name, env);
                Resolved ea = ResolveOperand(args[0], 1, 1, env, 1);

                Emit(outcome, Instr(name == "move_to_sr" ? M68000.Family.MoveToSr : M68000.Family.MoveToCcr, 1, address,
                    ea.Operand, new Operand(name == "move_to_sr" ? OperandKind.StatusRegister : OperandKind.ConditionCodeRegister)), env);
                return;
            }
        }

        // ---- movem, movep ----------------------------------------------------------------------
        if (name.StartsWith("movem_", StringComparison.Ordinal))
        {
            string rest = name["movem_".Length..];
            if (rest is "w_to" or "l_to" or "w_from" or "l_from")
            {
                Need(args, 2, name, env);
                int sizeCode = rest[0] == 'l' ? 2 : 1;
                int mask = ConstArgument(args[0], env, name);
                Resolved ea = ResolveOperand(args[1], sizeCode, sizeCode, env, 2);
                if (!ea.Memory)
                {
                    Fail(env, $"{name} takes a memory lvalue as its effective address");
                }

                var instruction = new Instruction
                {
                    Address = address,
                    Family = M68000.Family.Movem,
                    Size = sizeCode,
                    RegisterMask = (ushort)(mask & 0xFFFF),
                    MovemToRegs = rest.EndsWith("_to", StringComparison.Ordinal),
                    Operands = ImmutableArray.Create(ea.Operand)
                };
                Emit(outcome, instruction, env);
                return;
            }
        }

        if (name.StartsWith("movep_", StringComparison.Ordinal))
        {
            string rest = name["movep_".Length..];
            if (rest is "w" or "l")
            {
                Need(args, 2, name, env);
                int sizeCode = rest == "l" ? 2 : 1;
                (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], sizeCode, sizeCode, sizeCode, 0, env);
                bool toMemory = ra.Operand.Kind == OperandKind.DataRegister;
                if (toMemory && !(rb.Operand.Kind == OperandKind.Displacement) || !toMemory && !(ra.Operand.Kind == OperandKind.Displacement))
                {
                    Fail(env, $"{name} needs a data register and a displacement(aN) operand");
                }

                Emit(outcome, Instr(M68000.Family.Movep, sizeCode, address, a, b), env);
                return;
            }
        }

        // ---- bit operations ---------------------------------------------------------------------
        if (name is "btst" or "bchg" or "bclr" or "bset")
        {
            Need(args, 2, name, env);
            M68000.Family family = name switch
            {
                "btst" => M68000.Family.Btst,
                "bchg" => M68000.Family.Bchg,
                "bclr" => M68000.Family.Bclr,
                _ => M68000.Family.Bset
            };
            Operand bit;
            if (args[0] is RIdent bitIdent && MachineObjects.TryParseRegister(bitIdent.Name, out OperandKind bitKind, out int bitRegister, out _, out _) && bitKind == OperandKind.DataRegister)
            {
                bit = new Operand(OperandKind.DataRegister, Register: bitRegister);
            }
            else
            {
                bit = new Operand(OperandKind.Immediate, Value: (uint)(ConstArgument(args[0], env, name) & 0xFFFF), Size: 1);
            }

            int wordOffset = 1 + ExtWords(bit);
            Resolved ea;
            if (args[1] is RIdent eaIdent && MachineObjects.TryParseRegister(eaIdent.Name, out OperandKind eaKind, out int eaRegister, out int eaSize, out _) && eaKind == OperandKind.DataRegister)
            {
                if (eaSize != 2)
                {
                    Fail(env, $"{name} on a data register takes the long alias (dNl)");
                }

                ea = new Resolved(new Operand(OperandKind.DataRegister, Register: eaRegister), 4, ReverseCType.U32, false, true, 2);
            }
            else
            {
                // The decoder's table decides which effective addresses a bit operation accepts (including
                // the immediate encoding the part itself answers); the lowering follows it.
                ea = ResolveOperand(args[1], -1, 0, env, wordOffset);
                if (ea.Operand.Kind == OperandKind.AddressRegister)
                {
                    Fail(env, $"{name} cannot take an address register");
                }
            }

            Emit(outcome, Instr(family, 0, address, bit, ea.Operand), env);
            return;
        }

        // ---- sized families ----------------------------------------------------------------------
        (string stem, int size) = SplitSize(name);

        if (stem is "ext")
        {
            Need(args, 1, name, env);
            if (size is not (1 or 2))
            {
                Fail(env, "ext is ext_w or ext_l");
            }

            (int register, int aliasSize) = DataRegisterArgument(args[0], env, name);
            if (aliasSize != size)
            {
                Fail(env, $"{name} takes the {SizeName(size)} alias");
            }

            Emit(outcome, Instr(M68000.Family.Ext, size, address, new Operand(OperandKind.DataRegister, Register: register)), env);
            return;
        }

        if (stem is "abcd" or "sbcd")
        {
            if (size >= 0)
            {
                Fail(env, $"{stem} takes no size suffix");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], 0, 0, 0, 0, env);
            bool registerPair = ra.Register && rb.Register && ra.Operand.Kind == OperandKind.DataRegister && rb.Operand.Kind == OperandKind.DataRegister;
            bool memoryPair = ra.Memory && rb.Memory && ra.Operand.Kind == OperandKind.PreDecrement && rb.Operand.Kind == OperandKind.PreDecrement;
            if (!registerPair && !memoryPair)
            {
                Fail(env, $"{stem} takes two data registers or two pre-decrement operands");
            }

            Emit(outcome, Instr(stem == "abcd" ? M68000.Family.Abcd : M68000.Family.Sbcd, 0, address, a, b), env);
            return;
        }

        if (stem is "nbcd" or "tas")
        {
            if (size >= 0)
            {
                Fail(env, $"{stem} takes no size suffix");
            }

            Need(args, 1, name, env);
            Resolved ea = ResolveOperand(args[0], 0, 0, env, 1);
            if (!ea.Memory && ea.Operand.Kind != OperandKind.DataRegister)
            {
                Fail(env, $"{stem} takes a data register or a byte memory lvalue");
            }

            Emit(outcome, Instr(stem == "nbcd" ? M68000.Family.Nbcd : M68000.Family.Tas, 0, address, ea.Operand), env);
            return;
        }

        if (stem is "moveq")
        {
            if (size >= 0)
            {
                Fail(env, "moveq takes no size suffix");
            }

            Need(args, 2, name, env);
            int value = ConstArgument(args[0], env, name);
            if (value < sbyte.MinValue || value > byte.MaxValue)
            {
                Fail(env, $"moveq's immediate {value} does not fit a byte");
            }

            (int register, _) = DataRegisterArgument(args[1], env, name);
            Emit(outcome, Instr(M68000.Family.Moveq, 2, address,
                new Operand(OperandKind.Immediate, Value: (uint)(value & 0xFF), Size: 1),
                new Operand(OperandKind.DataRegister, Register: register)), env);
            return;
        }

        if (stem is "move" or "movea")
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            Need(args, 2, name, env);
            if (stem == "movea" && size == 0)
            {
                Fail(env, "movea has no byte form");
            }

            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], size, size, size, 0, env);
            if (stem == "movea")
            {
                if (b.Kind != OperandKind.AddressRegister)
                {
                    Fail(env, "movea's destination is an address register");
                }
            }
            else if (b.Kind == OperandKind.AddressRegister)
            {
                Fail(env, "move's destination cannot be an address register (use movea)");
            }

            Emit(outcome, Instr(stem == "movea" ? M68000.Family.Movea : M68000.Family.Move, size, address, a, b), env);
            return;
        }

        if (stem is "add" or "sub" or "and" or "or" or "eor" or "cmp")
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], size, size, size, 0, env);
            M68000.Family family = stem switch
            {
                "add" => M68000.Family.Add,
                "sub" => M68000.Family.Sub,
                "and" => M68000.Family.And,
                "or" => M68000.Family.Or,
                "eor" => M68000.Family.Eor,
                _ => M68000.Family.Cmp
            };
            if (stem == "cmp")
            {
                if (b.Kind != OperandKind.DataRegister)
                {
                    Fail(env, "cmp's destination is a data register");
                }
            }
            else if (stem == "eor")
            {
                if (a.Kind != OperandKind.DataRegister)
                {
                    Fail(env, "eor's source is a data register");
                }

                if (b.Kind == OperandKind.AddressRegister)
                {
                    Fail(env, "eor's destination cannot be an address register");
                }
            }
            else
            {
                if (b.Kind == OperandKind.AddressRegister)
                {
                    Fail(env, $"{stem} cannot target an address register (use adda/suba or '+=' on aN)");
                }

                if (b.Kind != OperandKind.DataRegister)
                {
                    if (a.Kind != OperandKind.DataRegister)
                    {
                        Fail(env, "a memory destination takes a data register source");
                    }
                }
                else
                {
                    ValidateSourceForAlu(ra, family, size, env);
                }
            }

            Emit(outcome, Instr(family, size, address, a, b), env);
            return;
        }

        if (stem is "adda" or "suba" or "cmpa")
        {
            if (size is not (1 or 2))
            {
                Fail(env, $"{stem} is adda_w/suba_w/cmpa_w or _l");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], size, size, size, 0, env);
            if (b.Kind != OperandKind.AddressRegister)
            {
                Fail(env, $"{stem}'s destination is an address register");
            }

            ValidateSourceForAlu(ra, stem switch { "adda" => M68000.Family.Adda, "suba" => M68000.Family.Suba, _ => M68000.Family.Cmpa }, size, env);
            Emit(outcome, Instr(stem switch { "adda" => M68000.Family.Adda, "suba" => M68000.Family.Suba, _ => M68000.Family.Cmpa }, size, address, a, b), env);
            return;
        }

        if (stem is "addi" or "subi" or "cmpi" or "andi" or "ori" or "eori")
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            Need(args, 2, name, env);
            M68000.Family family = stem switch
            {
                "addi" => M68000.Family.Addi,
                "subi" => M68000.Family.Subi,
                "cmpi" => M68000.Family.Cmpi,
                "andi" => M68000.Family.Andi,
                "ori" => M68000.Family.Ori,
                _ => M68000.Family.Eori
            };

            if (args[1] is RIdent statusIdent && statusIdent.Name is "sr" or "ccr")
            {
                if (family is not (M68000.Family.Andi or M68000.Family.Ori or M68000.Family.Eori))
                {
                    Fail(env, $"{stem} cannot target sr/ccr");
                }

                int immediate = ConstArgument(args[0], env, name) & 0xFFFF;
                Emit(outcome, Instr(family, 1, address,
                    new Operand(OperandKind.Immediate, Value: (uint)immediate, Size: 1),
                    new Operand(statusIdent.Name == "sr" ? OperandKind.StatusRegister : OperandKind.ConditionCodeRegister)), env);
                return;
            }

            Resolved imm = ResolveOperand(args[0], size, -1, env, 1);
            if (imm.Operand.Kind != OperandKind.Immediate)
            {
                Fail(env, $"{stem}'s first operand is an immediate");
            }

            int wordOffset = 1 + ExtWords(imm.Operand);
            Resolved dst = ResolveOperand(args[1], size, size, env, wordOffset);
            if (dst.Operand.Kind is OperandKind.AddressRegister)
            {
                Fail(env, $"{stem} cannot target an address register");
            }

            Emit(outcome, Instr(family, size, address, imm.Operand, dst.Operand), env);
            return;
        }

        if (stem is "addq" or "subq")
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            Need(args, 2, name, env);
            int count = ConstArgument(args[0], env, name);
            if (count < 1 || count > 8)
            {
                Fail(env, $"quick value {count} is outside 1..8");
            }

            Resolved dst = ResolveOperand(args[1], size, size, env, 1);
            if (dst.Operand.Kind == OperandKind.AddressRegister && size == 0)
            {
                Fail(env, "addq/subq on an address register is word or long only");
            }

            if (dst.Operand.Kind == OperandKind.Immediate || dst.Operand.Kind is OperandKind.StatusRegister or OperandKind.ConditionCodeRegister)
            {
                Fail(env, $"{stem} takes a data register, address register or memory destination");
            }

            Emit(outcome, Instr(stem == "addq" ? M68000.Family.Addq : M68000.Family.Subq, size, address,
                new Operand(OperandKind.Immediate, Value: (uint)count, Size: 1), dst.Operand), env);
            return;
        }

        if (stem is "addx" or "subx")
        {
            // The decoder's table answers the long size field on these lines as well (its predicate
            // tests bit 8 and bits 5-4 only); the lowering follows the decoder.
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w or _l)");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], size, size, size, 0, env);
            bool registerPair = ra.Register && rb.Register && ra.Operand.Kind == OperandKind.DataRegister && rb.Operand.Kind == OperandKind.DataRegister;
            bool memoryPair = ra.Memory && rb.Memory && ra.Operand.Kind == OperandKind.PreDecrement && rb.Operand.Kind == OperandKind.PreDecrement;
            if (!registerPair && !memoryPair)
            {
                Fail(env, $"{stem} takes two data registers or two pre-decrement operands");
            }

            Emit(outcome, Instr(stem == "addx" ? M68000.Family.Addx : M68000.Family.Subx, size, address, a, b), env);
            return;
        }

        if (stem is "cmpm")
        {
            if (size < 0)
            {
                Fail(env, "cmpm needs a size suffix (_b, _w, _l)");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], size, size, size, 0, env);
            if (a.Kind != OperandKind.PostIncrement || b.Kind != OperandKind.PostIncrement)
            {
                Fail(env, "cmpm takes two post-increment operands");
            }

            Emit(outcome, Instr(M68000.Family.Cmpm, size, address, a, b), env);
            return;
        }

        if (stem is "neg" or "negx" or "not" or "clr" or "tst")
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            Need(args, 1, name, env);
            Resolved ea = ResolveOperand(args[0], size, size, env, 1);
            if (ea.Operand.Kind == OperandKind.AddressRegister)
            {
                Fail(env, $"{stem} cannot take an address register");
            }

            M68000.Family family = stem switch
            {
                "neg" => M68000.Family.Neg,
                "negx" => M68000.Family.Negx,
                "not" => M68000.Family.Not,
                "clr" => M68000.Family.Clr,
                _ => M68000.Family.Tst
            };
            Emit(outcome, Instr(family, size, address, ea.Operand), env);
            return;
        }

        if (stem is "mulu" or "muls" or "divu" or "divs" or "chk")
        {
            if (size != 1)
            {
                Fail(env, $"{stem} is the word form (_w) only");
            }

            Need(args, 2, name, env);
            (Operand a, Resolved ra, Operand b, Resolved rb) = ResolveTwo(args[0], args[1], 1, 1, 1, 0, env);
            if (b.Kind != OperandKind.DataRegister)
            {
                Fail(env, $"{stem}'s destination is a data register");
            }

            M68000.Family family = stem switch
            {
                "mulu" => M68000.Family.Mulu,
                "muls" => M68000.Family.Muls,
                "divu" => M68000.Family.Divu,
                "divs" => M68000.Family.Divs,
                _ => M68000.Family.Chk
            };
            Emit(outcome, Instr(family, 1, address, a, b), env);
            return;
        }

        if (ShiftStems.Contains(stem))
        {
            if (size < 0)
            {
                Fail(env, $"{stem} needs a size suffix (_b, _w, _l)");
            }

            M68000.Family family = stem switch
            {
                "asl" => M68000.Family.Asl,
                "asr" => M68000.Family.Asr,
                "lsl" => M68000.Family.Lsl,
                "lsr" => M68000.Family.Lsr,
                "rol" => M68000.Family.Rol,
                "ror" => M68000.Family.Ror,
                "roxl" => M68000.Family.Roxl,
                _ => M68000.Family.Roxr
            };

            if (args.Length == 1)
            {
                if (size != 1)
                {
                    Fail(env, "a memory shift is the word form (asl_w(ea), lsr_w(ea), …)");
                }

                Resolved ea = ResolveOperand(args[0], 1, 1, env, 1);
                if (!ea.Memory)
                {
                    Fail(env, $"{name}(ea) is the memory form: one word-sized memory lvalue");
                }

                var memoryInstruction = new Instruction
                {
                    Address = address,
                    Family = family,
                    Size = 1,
                    Operands = ImmutableArray.Create(ea.Operand)
                };
                Emit(outcome, memoryInstruction, env);
                return;
            }

            Need(args, 2, name, env);
            Operand count;
            if (TryEvalValue(args[0], env, false, out long countValue))
            {
                if (countValue < 1 || countValue > 8)
                {
                    Fail(env, $"shift count {countValue} is outside 1..8");
                }

                count = new Operand(OperandKind.Immediate, Value: (uint)countValue, Size: 1);
            }
            else
            {
                (int countRegister, _) = DataRegisterArgument(args[0], env, name);
                count = new Operand(OperandKind.DataRegister, Register: countRegister);
            }

            (int register, int aliasSize) = DataRegisterArgument(args[1], env, name);
            if (aliasSize != size)
            {
                Fail(env, $"{name}'s destination takes the {SizeName(size)} alias");
            }

            Emit(outcome, Instr(family, size, address, count, new Operand(OperandKind.DataRegister, Register: register)), env);
            return;
        }

        Fail(env, $"unknown intrinsic '{name}'");
    }

    static void CheckControlEa(Operand operand, LowerEnv env, string name)
    {
        if (operand.Kind is OperandKind.DataRegister or OperandKind.AddressRegister or OperandKind.PostIncrement
            or OperandKind.Immediate or OperandKind.StatusRegister or OperandKind.ConditionCodeRegister
            or OperandKind.UserStackPointer)
        {
            Fail(env, $"{name}'s operand is not a control addressing mode: {operand.Kind}");
        }
    }
}
