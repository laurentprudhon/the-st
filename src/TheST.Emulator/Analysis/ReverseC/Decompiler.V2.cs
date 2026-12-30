using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

public static partial class Decompiler
{
    // =========================================================================================
    // v2 notation: the statement candidates and their shared operand expressions
    // =========================================================================================

    static int SizeCodeBytes(int sizeCode) => sizeCode switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };

    static bool IsOperatorFamily(M68000.Family family) =>
        LoweringTable.Row(family)?.Tier == LoweringTier.Operator;

    static string V2ScalarType(int bytes, bool signed) => bytes switch
    {
        1 => signed ? "s8" : "u8",
        2 => signed ? "s16" : "u16",
        _ => signed ? "s32" : "u32"
    };

    static ReverseCType V2ScalarTypeValue(int bytes, bool signed) => bytes switch
    {
        1 => signed ? ReverseCType.S8 : ReverseCType.U8,
        2 => signed ? ReverseCType.S16 : ReverseCType.U16,
        _ => signed ? ReverseCType.S32 : ReverseCType.U32
    };

    static long ImmediateValue(Operand operand, int sizeCode)
    {
        long mask = sizeCode == 0 ? 0xFFL : sizeCode == 1 ? 0xFFFFL : 0xFFFF_FFFFL;
        return operand.Value & mask;
    }

    static string RelationFor(int condition)
    {
        if (condition < 0)
        {
            return "==";
        }

        return Conditions.Name(condition) switch
        {
            "eq" => "==",
            "ne" => "!=",
            "ge" => ">=",
            "lt" => "<",
            "gt" => ">",
            "le" => "<=",
            _ => "=="
        };
    }

    /// <summary>The operands the v2 candidate builder resolves against declarations: absolute pieces and stack slots by name.</summary>
    sealed class V2Builder
    {
        public NameTable? Names;
        public Dictionary<uint, (string Name, int Width)> Memory = new();
        public Dictionary<(int Register, int Offset), (string Name, int Width)> Stack = new();

        /// <summary>
        /// Frameless functions (#604): the named sp-relative argument slots, keyed by their entry-relative
        /// offset, and the stack-pointer offset at the statement being rendered. The displacement the
        /// original instruction holds is the entry offset minus <see cref="SpDelta"/>.
        /// </summary>
        public Dictionary<int, (string Name, int Width)> SpSlots = new();
        public int SpDelta;
        public bool SpDeltaKnown = true;

        /// <summary>
        /// The function's declared register-alias locals (#595), keyed by data register: a register used at
        /// exactly one width in the function gains one declaration and its mentions spell that name.
        /// </summary>
        public Dictionary<int, (string Name, int Width)> RegisterNames = new();

        public bool TryRegisterName(int register, int width, out string name)
        {
            if (RegisterNames.TryGetValue(register, out (string Name, int Width) named) && named.Width == width)
            {
                name = named.Name;
                return true;
            }

            name = string.Empty;
            return false;
        }

        public string RegisterName(int register, int sizeCode) =>
            TryRegisterName(register, SizeCodeBytes(sizeCode), out string named)
                ? named
                : Alias(register, sizeCode);

        public string RegisterNameOrBare(int register, int sizeCode, bool bare)
        {
            if (TryRegisterName(register, SizeCodeBytes(sizeCode), out string named))
            {
                return named;
            }

            return bare
                ? "d" + register.ToString(CultureInfo.InvariantCulture)
                : Alias(register, sizeCode);
        }

        public int NextCondition = -1;

        public bool TryMemoryName(Operand operand, int sizeCode, out RExpr expression)
        {
            expression = null!;
            int bytes = SizeCodeBytes(sizeCode);
            if (bytes <= 0)
            {
                return false;
            }

            if (AbsoluteAddress(operand) is { } address &&
                Memory.TryGetValue(address, out (string Name, int Width) declared) && declared.Width == bytes)
            {
                expression = new RIdent(declared.Name);
                return true;
            }

            if (operand.Kind == OperandKind.Displacement &&
                Stack.TryGetValue((operand.Register, operand.Displacement), out (string Name, int Width) slot) &&
                slot.Width == bytes)
            {
                expression = new RIdent(slot.Name);
                return true;
            }

            if (operand.Kind == OperandKind.Displacement && operand.Register == 7 && SpDeltaKnown &&
                SpSlots.TryGetValue(operand.Displacement + SpDelta, out (string Name, int Width) spSlot) &&
                spSlot.Width == bytes)
            {
                expression = new RIdent(spSlot.Name);
                return true;
            }

            return false;
        }

        public RExpr Mem(Operand operand, int sizeCode) =>
            TryMemoryName(operand, sizeCode, out RExpr declared) ? declared : MemoryExpr(operand, sizeCode, Names, this);

        public RExpr Reg(Operand operand, int sizeCode, bool bare) =>
            new RIdent(RegisterNameOrBare(operand.Register, sizeCode, bare));

        public RExpr Arg(Operand operand, int aliasSize)
        {
            switch (operand.Kind)
            {
                case OperandKind.DataRegister:
                    return new RIdent(RegisterName(operand.Register, aliasSize));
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
                        return Mem(operand, aliasSize);
                    }

                    throw new ReverseCException("reversec", "decompile", 0, $"operand kind {operand.Kind} has no expression form");
            }
        }

        public RExpr? PushOperand(Operand operand, int sizeCode)
        {
            switch (operand.Kind)
            {
                case OperandKind.AddressRegister:
                    return new RIdent(AddrName(operand.Register));
                case OperandKind.DataRegister:
                    return new RIdent(RegisterName(operand.Register, sizeCode));
                default:
                    return IsMemory(operand.Kind) ? Mem(operand, sizeCode) : null;
            }
        }
    }

    static V2Builder StandaloneBuilder(NameTable? names) => new() { Names = names };

    /// <summary>Render one instruction in the v2 notation (the sweep's and the table's door: no declarations stand).</summary>
    static (string Text, int Tier) RenderStatementV2(Instruction instruction, NameTable? names)
    {
        V2Builder builder = StandaloneBuilder(names);
        foreach ((RStmt candidate, int tier) in V2Candidates(instruction, builder))
        {
            if (Matches(candidate, instruction, names))
            {
                return (Renderer.Render(candidate), tier);
            }
        }

        if (TryOperator(instruction, names, out RStmt operatorStatement) && Matches(operatorStatement, instruction, names))
        {
            return (Renderer.Render(operatorStatement), 1);
        }

        RStmt intrinsic = BuildIntrinsic(instruction, names);
        if (!Matches(intrinsic, instruction, names))
        {
            throw new ReverseCException("reversec", "decompile", 0,
                $"no v2 spelling of family {instruction.Family} reproduces the bytes at 0x{Hex8(instruction.Address)}: '{Renderer.Render(intrinsic)}'");
        }

        return (Renderer.Render(intrinsic), 2);
    }

    /// <summary>One instruction's v2 candidate statements, in preference order (operator form first, intrinsic forms after).</summary>
    static List<(RStmt Statement, int Tier)> V2Candidates(Instruction instruction, V2Builder b)
    {
        var list = new List<(RStmt, int)>();
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        int opTier = IsOperatorFamily(instruction.Family) ? 1 : 2;
        void Add(RStmt statement, int tier) => list.Add((statement, tier));

        switch (instruction.Family)
        {
            case M68000.Family.Move when ops.Length == 2:
            {
                bool dstPreDecSp = ops[1].Kind == OperandKind.PreDecrement && ops[1].Register == 7 && s is 1 or 2;
                if (dstPreDecSp && ops[0].Kind != OperandKind.Immediate && b.PushOperand(ops[0], s) is { } pushArg)
                {
                    Add(Call("push", pushArg), opTier);
                }

                bool srcPostIncSp = ops[0].Kind == OperandKind.PostIncrement && ops[0].Register == 7 && s is 1 or 2;
                if (srcPostIncSp)
                {
                    RExpr popTarget = ops[1].Kind == OperandKind.DataRegister ? b.Reg(ops[1], s, false) : b.Mem(ops[1], s);
                    Add(Call("pop", popTarget), opTier);
                }

                if (!(IsMemory(ops[1].Kind) && IsMemory(ops[0].Kind)))
                {
                    bool dstMemory = IsMemory(ops[1].Kind);
                    RExpr dst = ops[1].Kind == OperandKind.DataRegister ? b.Reg(ops[1], s, true) : b.Mem(ops[1], s);
                    RExpr? src = ops[0].Kind switch
                    {
                        OperandKind.Immediate => new RNumber(ImmediateValue(ops[0], s), SizeCodeBytes(s)),
                        OperandKind.DataRegister => b.Reg(ops[0], s, dstMemory),
                        OperandKind.AddressRegister => new RIdent(AddrName(ops[0].Register)),
                        _ => IsMemory(ops[0].Kind) ? b.Mem(ops[0], s) : null
                    };
                    if (src is not null)
                    {
                        Add(new RAssign(dst, src), opTier);
                        if (!dstMemory && ops[0].Kind == OperandKind.DataRegister)
                        {
                            Add(new RAssign(b.Reg(ops[1], s, false), b.Reg(ops[0], s, false)), opTier);
                        }
                    }
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Moveq when ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister:
            {
                Add(new RAssign(b.Reg(ops[1], 2, true), SignedByte(ops[0].Value)), opTier);
                Add(new RAssign(b.Reg(ops[1], 2, false), SignedByte(ops[0].Value)), opTier);
                break;
            }
            case M68000.Family.Movea when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            {
                RExpr dst = new RIdent(AddrName(ops[1].Register));
                switch (ops[0].Kind)
                {
                    case OperandKind.Immediate when s == 1:
                        Add(new RAssign(dst, new RNumber(ImmediateValue(ops[0], 1), 2)), opTier);
                        break;
                    case OperandKind.Immediate:
                        Add(new RAssign(dst, Number(ops[0].Value)), opTier);
                        Add(new RAssign(dst, new RNumber(ops[0].Value, 4)), opTier);
                        break;
                    case OperandKind.DataRegister:
                        Add(new RAssign(dst, b.Reg(ops[0], s, false)), opTier);
                        Add(new RAssign(dst, b.Reg(ops[0], s, true)), opTier);
                        break;
                    default:
                        if (IsMemory(ops[0].Kind))
                        {
                            Add(new RAssign(dst, b.Mem(ops[0], s)), opTier);
                        }

                        break;
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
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
                if (ops[1].Kind == OperandKind.DataRegister)
                {
                    RExpr target = b.Reg(ops[1], s, true);
                    RExpr? source = ops[0].Kind switch
                    {
                        OperandKind.Immediate => new RNumber(ImmediateValue(ops[0], s), SizeCodeBytes(s)),
                        OperandKind.DataRegister => b.Reg(ops[0], s, false),
                        _ => IsMemory(ops[0].Kind) ? b.Mem(ops[0], s) : null
                    };
                    if (source is not null)
                    {
                        Add(new ROpAssign(op, target, source), opTier);
                        Add(new ROpAssign(op, b.Reg(ops[1], s, false), source), opTier);
                    }
                }
                else if (IsMemory(ops[1].Kind) && ops[0].Kind == OperandKind.DataRegister)
                {
                    RExpr target = b.Mem(ops[1], s);
                    Add(new ROpAssign(op, target, b.Reg(ops[0], s, true)), opTier);
                    Add(new ROpAssign(op, target, b.Reg(ops[0], s, false)), opTier);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Adda when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            case M68000.Family.Suba when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            {
                string op = instruction.Family == M68000.Family.Adda ? "+=" : "-=";
                RExpr target = new RIdent(AddrName(ops[1].Register));
                if (ops[0].Kind == OperandKind.DataRegister)
                {
                    Add(new ROpAssign(op, target, b.Reg(ops[0], s, false)), opTier);
                    Add(new ROpAssign(op, target, b.Reg(ops[0], s, true)), opTier);
                }
                else if (IsMemory(ops[0].Kind))
                {
                    Add(new ROpAssign(op, target, b.Mem(ops[0], s)), opTier);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Addi when ops.Length == 2:
            case M68000.Family.Subi when ops.Length == 2:
            case M68000.Family.Andi when ops.Length == 2:
            case M68000.Family.Ori when ops.Length == 2:
            case M68000.Family.Eori when ops.Length == 2:
            {
                if (ops[0].Kind == OperandKind.Immediate && ops[1].Kind == OperandKind.ConditionCodeRegister &&
                    instruction.Family is M68000.Family.Ori or M68000.Family.Andi && ops[1].Size <= 1)
                {
                    uint mask = ops[0].Value & 0xFF;
                    uint moved = instruction.Family == M68000.Family.Ori ? mask : (~mask) & 0xFF;
                    if (moved != 0 && (moved & (moved - 1)) == 0 && moved <= 0x10)
                    {
                        int bit = 0;
                        while ((moved >> bit) > 1)
                        {
                            bit++;
                        }

                        string flag = bit switch { 0 => "c", 1 => "v", 2 => "z", 3 => "n", _ => "x" };
                        int value = instruction.Family == M68000.Family.Ori ? 1 : 0;
                        Add(new RAssign(new RMember(new RIdent("sr"), flag), Number(value)), opTier);
                    }
                }

                if (ops[0].Kind == OperandKind.Immediate)
                {
                    string op = instruction.Family switch
                    {
                        M68000.Family.Addi => "+=",
                        M68000.Family.Subi => "-=",
                        M68000.Family.Andi => "&=",
                        M68000.Family.Ori => "|=",
                        _ => "^="
                    };
                    if (ops[1].Kind == OperandKind.DataRegister)
                    {
                        Add(new ROpAssign(op, b.Reg(ops[1], s, false), Number(ImmediateValue(ops[0], s))), opTier);
                    }
                    else if (IsMemory(ops[1].Kind))
                    {
                        Add(new ROpAssign(op, b.Mem(ops[1], s), Number(ImmediateValue(ops[0], s))), opTier);
                    }
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Addq when ops.Length == 2:
            case M68000.Family.Subq when ops.Length == 2:
            {
                if (ops[0].Kind == OperandKind.Immediate)
                {
                    bool add = instruction.Family == M68000.Family.Addq;
                    RExpr? target = ops[1].Kind == OperandKind.DataRegister
                        ? b.Reg(ops[1], s, false)
                        : ops[1].Kind == OperandKind.AddressRegister
                            ? new RIdent(AddrName(ops[1].Register))
                            : IsMemory(ops[1].Kind) ? b.Mem(ops[1], s) : null;
                    if (target is not null)
                    {
                        if (ops[0].Value == 1)
                        {
                            Add(new RIncDec(target, add ? 1 : -1), opTier);
                        }
                        else
                        {
                            Add(new ROpAssign(add ? "+=" : "-=", target, Number(ops[0].Value)), opTier);
                        }
                    }
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Lsl when s >= 0:
            case M68000.Family.Lsr when s >= 0:
            case M68000.Family.Asl when s >= 0:
            case M68000.Family.Asr when s >= 0:
            {
                bool left = instruction.Family is M68000.Family.Lsl or M68000.Family.Asl;
                bool signed = instruction.Family is M68000.Family.Asl or M68000.Family.Asr;
                string op = left ? "<<=" : ">>=";
                if (ops.Length == 1 && IsMemory(ops[0].Kind))
                {
                    RExpr target = b.TryMemoryName(ops[0], 1, out RExpr declared)
                        ? declared
                        : new RDeref(ReverseCType.Pointer(signed ? ReverseCType.S16 : ReverseCType.U16), AddrExpr(ops[0], b.Names, b));
                    Add(new ROpAssign(op, target, Number(1)), opTier);
                }
                else if (ops.Length == 2 && ops[1].Kind == OperandKind.DataRegister)
                {
                    RExpr count = ops[0].Kind == OperandKind.Immediate
                        ? Number(ops[0].Value)
                        : new RIdent(b.RegisterName(ops[0].Register, 2));
                    Add(new ROpAssign(op, b.Reg(ops[1], s, false), count), opTier);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Cmp when ops.Length == 2:
            {
                // The left operand is the destination the 68000 subtracts from.
                RExpr left = ops[1].Kind == OperandKind.DataRegister ? b.Reg(ops[1], s, false) : b.Mem(ops[1], s);
                RExpr? right = ops[0].Kind switch
                {
                    OperandKind.DataRegister => b.Reg(ops[0], s, false),
                    OperandKind.Immediate => new RNumber(ImmediateValue(ops[0], s), SizeCodeBytes(s)),
                    _ => IsMemory(ops[0].Kind) ? b.Mem(ops[0], s) : null
                };
                if (right is not null)
                {
                    Add(new RAssign(new RIdent("sr"), new RRelation(RelationFor(b.NextCondition), left, right)), 2);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Cmpi when ops.Length == 2:
            {
                RExpr left = ops[1].Kind == OperandKind.DataRegister ? b.Reg(ops[1], s, false) : b.Mem(ops[1], s);
                RExpr right = new RNumber(ImmediateValue(ops[0], s), SizeCodeBytes(s));
                Add(new RAssign(new RIdent("sr"), new RRelation(RelationFor(b.NextCondition), left, right)), 2);
                // bare register left when the typed literal carries the width
                if (ops[1].Kind == OperandKind.DataRegister)
                {
                    Add(new RAssign(new RIdent("sr"), new RRelation(RelationFor(b.NextCondition), b.Reg(ops[1], s, true), right)), 2);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Cmpa when ops.Length == 2 && ops[1].Kind == OperandKind.AddressRegister:
            {
                RExpr left = new RIdent(AddrName(ops[1].Register));
                RExpr? right = ops[0].Kind switch
                {
                    OperandKind.AddressRegister => new RIdent(AddrName(ops[0].Register)),
                    OperandKind.DataRegister => b.Reg(ops[0], s, false),
                    OperandKind.Immediate => new RNumber(ImmediateValue(ops[0], s), SizeCodeBytes(s)),
                    _ => IsMemory(ops[0].Kind) ? b.Mem(ops[0], s) : null
                };
                if (right is not null)
                {
                    Add(new RAssign(new RIdent("sr"), new RRelation(RelationFor(b.NextCondition), left, right)), 2);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Tst when ops.Length == 1:
            {
                RExpr? operand = ops[0].Kind == OperandKind.DataRegister
                    ? b.Reg(ops[0], s, false)
                    : IsMemory(ops[0].Kind) ? b.Mem(ops[0], s) : null;
                if (operand is not null)
                {
                    Add(new RAssign(new RIdent("sr"), new RCall("test", ImmutableArray.Create(operand))), 2);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Scc when ops.Length == 1:
            {
                RExpr? target = ops[0].Kind == OperandKind.DataRegister
                    ? b.Reg(ops[0], 0, false)
                    : IsMemory(ops[0].Kind) ? b.Mem(ops[0], 0) : null;
                if (target is not null)
                {
                    Add(new RAssign(target, new RMember(new RIdent("sr"), Conditions.Name(instruction.Condition))), 2);
                }

                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Bcc when instruction.Target is { } branchTarget:
            {
                string condition = Conditions.Name(instruction.Condition);
                Add(new RIf(new RMember(new RIdent("sr"), condition), new RGoto(V2Label(branchTarget, b.Names), !instruction.BranchWord)), 2);
                break;
            }
            case M68000.Family.Bra when instruction.Target is { } braTarget:
            {
                Add(new RGoto(V2Label(braTarget, b.Names), !instruction.BranchWord), 2);
                break;
            }
            case M68000.Family.Dbcc when instruction.Target is { } dbTarget && ops.Length >= 1 && ops[0].Kind == OperandKind.DataRegister:
            {
                Add(Call("dbranch", new RIdent(b.RegisterName(ops[0].Register, 1)),
                    new RMember(new RIdent("sr"), Conditions.Name(instruction.Condition)),
                    new RIdent(V2Label(dbTarget, b.Names))), 2);
                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Link when ops.Length == 1 && ops[0].Kind == OperandKind.AddressRegister:
            {
                Add(Call("enter_frame", new RIdent(AddrName(ops[0].Register)), Number(ops[0].Displacement)), 2);
                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            case M68000.Family.Unlk when ops.Length == 1 && ops[0].Kind == OperandKind.AddressRegister:
            {
                Add(Call("leave_frame", new RIdent(AddrName(ops[0].Register))), 2);
                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
            default:
            {
                Add(BuildIntrinsicV2(instruction, b), 2);
                break;
            }
        }

        return list;
    }

    /// <summary>A branch target as a v2 label name: the named address, or <c>L_xxxxxxxx</c> when no name table came with it.</summary>
    static string V2Label(uint target, NameTable? names)
    {
        string? name = names?.Name(target);
        return name ?? "L_" + Hex8(target);
    }

    /// <summary>The tier-2 intrinsic spelling with the v2 operand expressions (declared names where they stand).</summary>
    static RStmt BuildIntrinsicV2(Instruction instruction, V2Builder b)
    {
        ImmutableArray<Operand> ops = instruction.Operands;
        int s = instruction.Size;
        string t = SizeToken(s);
        NameTable? names = b.Names;

        RExpr Arg(Operand operand, int aliasSize) => b.Arg(operand, aliasSize);
        RExpr RegisterArg(Operand operand, int aliasSize) => operand.Kind == OperandKind.AddressRegister
            ? new RIdent(AddrName(operand.Register))
            : new RIdent(b.RegisterName(operand.Register, aliasSize));

        switch (instruction.Family)
        {
            case M68000.Family.Move:
                return Call("move_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Movea:
                return Call("movea_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Moveq:
                return Call("moveq", SignedByte(ops[0].Value), RegisterArg(ops[1], 2));
            case M68000.Family.Movem:
            {
                string name = "movem_" + (s == 2 ? "l" : "w") + (instruction.MovemToRegs ? "_to" : "_from");
                return Call(name, Number(instruction.RegisterMask), Arg(ops[0], s));
            }
            case M68000.Family.Movep:
                return Call("movep_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Lea:
                return Call("lea", AddrExpr(ops[0], names, b), new RIdent(AddrName(ops[1].Register)));
            case M68000.Family.Pea:
                return Call("pea", AddrExpr(ops[0], names, b));
            case M68000.Family.Exg:
                return Call("exg", RegisterArg(ops[0], 2), RegisterArg(ops[1], 2));
            case M68000.Family.Swap:
                return Call("swap", RegisterArg(ops[0], 2));
            case M68000.Family.Link:
                return Call("link", new RIdent(AddrName(ops[0].Register)), Number(ops[0].Displacement));
            case M68000.Family.Unlk:
                return Call("unlk", new RIdent(AddrName(ops[0].Register)));
            case M68000.Family.MoveFromSr:
                return Call("move_from_sr", Arg(ops[1], 1));
            case M68000.Family.MoveToSr:
                return Call("move_to_sr", Arg(ops[0], 1));
            case M68000.Family.MoveToCcr:
                return Call("move_to_ccr", Arg(ops[0], 1));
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
                RExpr imm = Arg(ops[0], s);
                RExpr dst = ops[1].Kind switch
                {
                    OperandKind.StatusRegister => new RIdent("sr"),
                    OperandKind.ConditionCodeRegister => new RIdent("ccr"),
                    _ => Arg(ops[1], s)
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
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Adda:
            case M68000.Family.Suba:
            case M68000.Family.Cmpa:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Addq:
            case M68000.Family.Subq:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t,
                    Number(ops[0].Value), Arg(ops[1], s));
            case M68000.Family.Cmpm:
                return Call("cmpm_" + t, Arg(ops[0], s), Arg(ops[1], s));
            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Clr:
            case M68000.Family.Tst:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_" + t, Arg(ops[0], s));
            case M68000.Family.Ext:
                return Call("ext_" + (s == 2 ? "l" : "w"), RegisterArg(ops[0], s));
            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            case M68000.Family.Chk:
                return Call(instruction.Family.ToString().ToLowerInvariant() + "_w", Arg(ops[0], 1), RegisterArg(ops[1], 1));
            case M68000.Family.Abcd:
            case M68000.Family.Sbcd:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0), Arg(ops[1], 0));
            case M68000.Family.Nbcd:
            case M68000.Family.Tas:
                return Call(instruction.Family.ToString().ToLowerInvariant(), Arg(ops[0], 0));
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
                    return Call(name, Arg(ops[0], 1));
                }

                RExpr count = ops[0].Kind == OperandKind.Immediate ? Number(ops[0].Value) : RegisterArg(ops[0], 2);
                return Call(name, count, RegisterArg(ops[1], s));
            }
            case M68000.Family.Btst:
            case M68000.Family.Bchg:
            case M68000.Family.Bclr:
            case M68000.Family.Bset:
            {
                RExpr bit = ops[0].Kind == OperandKind.Immediate ? Number(ops[0].Value) : RegisterArg(ops[0], 2);
                RExpr ea = ops[1].Kind == OperandKind.DataRegister ? RegisterArg(ops[1], 2) : Arg(ops[1], 0);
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
                return Call("db" + Conditions.Name(instruction.Condition), new RIdent(b.RegisterName(ops[0].Register, 1)),
                    BranchTarget(instruction.Target ?? 0, names));
            case M68000.Family.Scc:
                return Call("s" + Conditions.Name(instruction.Condition), Arg(ops[0], 0));
            case M68000.Family.Jmp:
                return Call("jmp", AddrExpr(ops[0], names, b));
            case M68000.Family.Jsr:
                return Call("jsr", AddrExpr(ops[0], names, b));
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
                return Call("trap", Number(instruction.TrapVector));
            case M68000.Family.Stop:
                return Call("stop", Number(ops[0].Value & 0xFFFF));
        }

        throw new ReverseCException("reversec", "decompile", 0, $"family {instruction.Family} has no intrinsic spelling");
    }

    // =========================================================================================
    // the v2 project: typed views, named labels, signatures, locals, canonical statements
    // =========================================================================================

    sealed record V2DataDecl(uint Address, int Length, string Kind, string Name, int Width, bool Signed, uint Value,
        string? TypeText = null, ReverseCType? DeclType = null, int ArrayLength = 0, string? Comment = null);

    static string RenderPlacement(RPlacement place) => place.Kind switch
    {
        RPlacementKind.Absolute => "0x" + place.Address.ToString("X8", CultureInfo.InvariantCulture),
        RPlacementKind.DataRegister => "d" + place.Register.ToString(CultureInfo.InvariantCulture),
        RPlacementKind.AddressRegister => place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture),
        RPlacementKind.StackSlot => (place.Register == 7 ? "sp" : "a" + place.Register.ToString(CultureInfo.InvariantCulture)) +
                                    (place.Offset >= 0 ? " + " : " - ") + Math.Abs(place.Offset).ToString(CultureInfo.InvariantCulture),
        RPlacementKind.Flag => "sr." + (place.Flag ?? "flag"),
        _ => "?"
    };

    static string RenderLocalDecl(RDataDecl declaration) =>
        declaration.Type.Render() + " " + declaration.Name +
        (declaration.ArrayLength > 0 ? "[" + declaration.ArrayLength.ToString(CultureInfo.InvariantCulture) + "]" : string.Empty) +
        " @ " + RenderPlacement(declaration.Place ?? new RPlacement(RPlacementKind.Absolute)) + ";";

    static bool V2IsCall(Instruction instruction) => instruction.Family is M68000.Family.Jsr or M68000.Family.Bsr;

    static bool V2WritesDataRegisterZero(Instruction instruction, out int size)
    {
        size = instruction.Size;
        ImmutableArray<Operand> ops = instruction.Operands;
        bool Dest(Operand operand) => operand.Kind == OperandKind.DataRegister && operand.Register == 0;
        switch (instruction.Family)
        {
            case M68000.Family.Move:
            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Eor:
            case M68000.Family.Addq:
            case M68000.Family.Subq:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
            case M68000.Family.Mulu:
            case M68000.Family.Muls:
            case M68000.Family.Divu:
            case M68000.Family.Divs:
            case M68000.Family.Chk:
                return ops.Length >= 2 && Dest(ops[1]);
            case M68000.Family.Moveq:
                size = 2;
                return ops.Length >= 2 && Dest(ops[1]);
            case M68000.Family.Ext:
            case M68000.Family.Swap:
            case M68000.Family.Clr:
            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Scc:
                return ops.Length >= 1 && Dest(ops[0]);
            case M68000.Family.Asl:
            case M68000.Family.Asr:
            case M68000.Family.Lsl:
            case M68000.Family.Lsr:
            case M68000.Family.Rol:
            case M68000.Family.Ror:
            case M68000.Family.Roxl:
            case M68000.Family.Roxr:
                return ops.Length == 2 && Dest(ops[1]);
            case M68000.Family.Movem:
                return instruction.MovemToRegs && (instruction.RegisterMask & 1) != 0;
            case M68000.Family.Exg:
                return ops.Any(Dest);
            default:
                return false;
        }
    }

    static ReverseCType? V2ResultType(List<Instruction> run)
    {
        for (int i = run.Count - 1; i >= 0; i--)
        {
            Instruction instruction = run[i];
            if (V2IsCall(instruction))
            {
                return null;
            }

            if (V2WritesDataRegisterZero(instruction, out int size))
            {
                return SizeCodeBytes(size) switch
                {
                    1 => ReverseCType.U8,
                    2 => ReverseCType.U16,
                    _ => ReverseCType.U32
                };
            }
        }

        return null;
    }

    static (bool Read, bool Write) V2StackAccess(Instruction instruction, int operandIndex)
    {
        ImmutableArray<Operand> ops = instruction.Operands;
        switch (instruction.Family)
        {
            case M68000.Family.Move:
                return operandIndex == 1 ? (false, true) : (true, false);
            case M68000.Family.Movea:
                return (true, false);
            case M68000.Family.Add:
            case M68000.Family.Sub:
            case M68000.Family.And:
            case M68000.Family.Or:
            case M68000.Family.Eor:
            case M68000.Family.Addq:
            case M68000.Family.Subq:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            case M68000.Family.Andi:
            case M68000.Family.Ori:
            case M68000.Family.Eori:
                return operandIndex == 1 ? (true, true) : (true, false);
            case M68000.Family.Clr:
            case M68000.Family.Scc:
                return (false, true);
            case M68000.Family.Neg:
            case M68000.Family.Negx:
            case M68000.Family.Not:
            case M68000.Family.Tas:
                return (true, true);
            case M68000.Family.Asl:
            case M68000.Family.Asr:
            case M68000.Family.Lsl:
            case M68000.Family.Lsr:
            case M68000.Family.Rol:
            case M68000.Family.Ror:
            case M68000.Family.Roxl:
            case M68000.Family.Roxr:
                return ops.Length == 1 ? (true, true) : (true, false);
            case M68000.Family.Bset:
            case M68000.Family.Bclr:
            case M68000.Family.Bchg:
                return operandIndex == 1 ? (true, true) : (true, false);
            case M68000.Family.Movem:
                return instruction.MovemToRegs ? (true, false) : (false, true);
            default:
                return (true, false);
        }
    }

    static DecompiledProject BuildProjectV2(Manifest manifest, Cfg cfg, byte[] image, uint execStart,
        Instruction[] instructions, HashSet<uint> fixupAddresses, SymbolTable? symbols, bool emitSugars)
    {
        int execLength = image.Length;
        uint execEnd = unchecked(execStart + (uint)execLength);
        bool romData = EmutosRomData.Matches(image, manifest.LoadBase);
        var instructionByAddress = new Dictionary<uint, Instruction>();
        foreach (Instruction instruction in instructions)
        {
            instructionByAddress[instruction.Address] = instruction;
        }

        var functionEntries = new HashSet<uint>(
            cfg.Functions.Select(function => function.Entry).Where(instructionByAddress.ContainsKey));
        foreach (JumpTable table in cfg.JumpTables)
        {
            foreach (uint target in table.Targets)
            {
                if (instructionByAddress.ContainsKey(target))
                {
                    functionEntries.Add(target);
                }
            }
        }

        // ---- runs --------------------------------------------------------------------------
        var runs = new List<List<Instruction>>();
        foreach (Instruction instruction in instructions)
        {
            bool startsFunction = manifest.IsRom && functionEntries.Contains(instruction.Address);
            if (!startsFunction && runs.Count > 0 && runs[^1][^1].EndAddress == instruction.Address)
            {
                runs[^1].Add(instruction);
            }
            else
            {
                runs.Add([instruction]);
            }
        }

        // ---- run ownership (#622) ----------------------------------------------------------
        // A run whose head is not a function entry starts after a gap (a table or an unknown span)
        // and is the continuation of the function that branches into it — at its head or at a label
        // inside it, directly or through other continuations. A run reached from more than one
        // function (a shared tail) has no single owner and keeps its positional run_ name.
        var runHeads = new uint[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            runHeads[i] = runs[i][0].Address;
        }

        int RunContaining(uint address)
        {
            int low = 0, high = runs.Count - 1, found = -1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (runHeads[mid] <= address)
                {
                    found = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return found >= 0 && address < runs[found][^1].EndAddress ? found : -1;
        }

        var runReferencedBy = new List<int>[runs.Count];
        for (int i = 0; i < runs.Count; i++)
        {
            runReferencedBy[i] = [];
        }

        for (int i = 0; i < runs.Count; i++)
        {
            foreach (Instruction instruction in runs[i])
            {
                uint? target = instruction.Family is M68000.Family.Bcc or M68000.Family.Bra or
                    M68000.Family.Bsr or M68000.Family.Dbcc
                    ? instruction.Target
                    : instruction.Family == M68000.Family.Jmp && instruction.Operands.Length == 1 &&
                      instruction.Operands[0].Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong &&
                      AbsoluteAddress(instruction.Operands[0]) is { } jumpTarget
                        ? jumpTarget
                        : null;
                if (target is not { } address)
                {
                    continue;
                }

                int destination = RunContaining(address);
                if (destination >= 0 && destination != i)
                {
                    runReferencedBy[destination].Add(i);
                }
            }
        }

        var runOwner = new Dictionary<int, int>();
        for (int i = 0; i < runs.Count; i++)
        {
            if (functionEntries.Contains(runHeads[i]))
            {
                continue;
            }

            var owners = new HashSet<int>();
            var seen = new HashSet<int>();
            var pending = new Stack<int>(runReferencedBy[i]);
            while (pending.Count > 0)
            {
                int from = pending.Pop();
                if (!seen.Add(from))
                {
                    continue;
                }

                if (functionEntries.Contains(runHeads[from]))
                {
                    owners.Add(from);
                }
                else
                {
                    foreach (int earlier in runReferencedBy[from])
                    {
                        pending.Push(earlier);
                    }
                }
            }

            if (owners.Count == 1)
            {
                runOwner[i] = owners.Min();
            }
        }

        // ---- names -------------------------------------------------------------------------
        var symbolFunctionNames = new Dictionary<uint, string>();
        var symbolDataNames = new Dictionary<uint, string>();
        int symbolsInImage = 0;
        if (symbols is not null)
        {
            foreach (SymbolEntry entry in symbols.Entries)
            {
                if (entry.Address < execStart || (long)entry.Address + 2 > (long)execEnd)
                {
                    continue;
                }

                symbolsInImage++;
                if (!IsCandidateName(entry.Name))
                {
                    continue;
                }

                if (entry.Type == "T" && !symbolFunctionNames.ContainsKey(entry.Address))
                {
                    symbolFunctionNames[entry.Address] = entry.Name;
                }

                if (entry.Type == "D" && !symbolDataNames.ContainsKey(entry.Address))
                {
                    symbolDataNames[entry.Address] = entry.Name;
                }
            }
        }

        var names = new NameTable { HardwareNames = true };
        var usedNames = new HashSet<string>(StringComparer.Ordinal);

        string DeclareName(uint address, string desired)
        {
            if (names.Name(address) is { } existing)
            {
                return existing;
            }

            string candidate = desired;
            int suffix = 2;
            while (!usedNames.Add(candidate))
            {
                candidate = desired + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            names.Add(address, candidate);
            return candidate;
        }

        string EntryDesiredName(uint head) =>
            symbolFunctionNames.TryGetValue(head, out string? symbolName)
                ? symbolName
                : romData && EmutosSourceNames.TryFunctionName(head, out string? sourceFunction)
                    ? sourceFunction
                    : "sub_" + Hex8(head);

        // the function entries first: a continuation takes the name of the function that owns it
        for (int i = 0; i < runs.Count; i++)
        {
            if (functionEntries.Contains(runHeads[i]))
            {
                DeclareName(runHeads[i], EntryDesiredName(runHeads[i]));
            }
        }

        for (int i = 0; i < runs.Count; i++)
        {
            if (functionEntries.Contains(runHeads[i]))
            {
                continue;
            }

            string desired = runOwner.TryGetValue(i, out int owner) && names.Name(runHeads[owner]) is { } ownerName
                ? ownerName + "_cont"
                : "run_" + Hex8(runHeads[i]);
            DeclareName(runHeads[i], desired);
        }

        foreach (uint entry in functionEntries.OrderBy(value => value))
        {
            if (instructionByAddress.ContainsKey(entry))
            {
                DeclareName(entry, symbolFunctionNames.TryGetValue(entry, out string? symbolName)
                    ? symbolName
                    : romData && EmutosSourceNames.TryFunctionName(entry, out string? sourceEntryName)
                        ? sourceEntryName
                        : "sub_" + Hex8(entry));
            }
        }

        var externalTargets = new SortedSet<uint>();
        var globalLabelAddresses = new SortedSet<uint>();
        foreach (Instruction instruction in instructions)
        {
            if (instruction.Family is not (M68000.Family.Bcc or M68000.Family.Bra or M68000.Family.Bsr or M68000.Family.Dbcc) ||
                instruction.Target is not { } target)
            {
                continue;
            }

            if (instructionByAddress.ContainsKey(target))
            {
                DeclareName(target, "L_" + Hex8(target));
            }
            else
            {
                externalTargets.Add(target);
            }
        }

        // ---- code mask, data intervals -----------------------------------------------------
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

        var intervals = new List<(int Start, int End)>();
        for (int at = 0; at < execLength;)
        {
            if (isCode[at])
            {
                at++;
                continue;
            }

            int start = at;
            while (at < execLength && !isCode[at])
            {
                at++;
            }

            intervals.Add((start, at));
        }

        var fixupSlots = new SortedSet<uint>();
        foreach (uint fixup in fixupAddresses.OrderBy(value => value))
        {
            if (fixup < execStart || unchecked(fixup + 4) > execEnd)
            {
                continue;
            }

            int offset = (int)(fixup - execStart);
            bool clean = true;
            for (int i = 0; i < 4; i++)
            {
                if (isCode[offset + i])
                {
                    clean = false;
                    break;
                }
            }

            if (clean)
            {
                fixupSlots.Add(fixup);
            }
        }

        // ---- memory-access declarations: a typed scalar where every access agrees on the width ----
        var requests = new List<(uint Address, int Width, bool Signed)>();
        foreach (Instruction instruction in instructions)
        {
            if (instruction.Family is M68000.Family.Jmp or M68000.Family.Jsr or M68000.Family.Bsr or M68000.Family.Bcc
                or M68000.Family.Bra or M68000.Family.Dbcc or M68000.Family.Lea or M68000.Family.Pea
                or M68000.Family.Movem or M68000.Family.Movep)
            {
                continue;
            }

            int width = instruction.Size is 0 or 1 or 2 ? SizeCodeBytes(instruction.Size) : 0;
            if (width == 0)
            {
                continue;
            }

            bool signed = instruction.Family is M68000.Family.Asl or M68000.Family.Asr &&
                          instruction.Operands.Length == 1 && IsMemory(instruction.Operands[0].Kind);
            foreach (Operand operand in instruction.Operands)
            {
                if (operand.Kind is not (OperandKind.AbsoluteShort or OperandKind.AbsoluteLong))
                {
                    continue;
                }

                if (AbsoluteAddress(operand) is not { } address || address < execStart ||
                    (long)address + width > (long)execEnd)
                {
                    continue;
                }

                int offset = (int)(address - execStart);
                bool fits = true;
                for (int i = 0; i < width; i++)
                {
                    if (isCode[offset + i])
                    {
                        fits = false;
                        break;
                    }
                }

                if (fits)
                {
                    requests.Add((address, width, signed));
                }
            }
        }

        requests.Sort((left, right) =>
        {
            int byAddress = left.Address.CompareTo(right.Address);
            if (byAddress != 0)
            {
                return byAddress;
            }

            int byWidth = right.Width.CompareTo(left.Width);
            return byWidth != 0 ? byWidth : left.Signed.CompareTo(right.Signed);
        });

        var accepted = new List<(uint Address, int Width, bool Signed)>();
        bool OverlapsAccepted(uint address, int width)
        {
            foreach ((uint otherAddress, int otherWidth, bool _) in accepted)
            {
                if (address < unchecked(otherAddress + (uint)otherWidth) && otherAddress < unchecked(address + (uint)width))
                {
                    return true;
                }
            }

            return false;
        }

        bool OverlapsFixup(uint address, int width, out bool exactSlot)
        {
            exactSlot = false;
            foreach (uint slot in fixupSlots)
            {
                if (address == slot && width == 4)
                {
                    exactSlot = true;
                    return false;
                }

                if (address < unchecked(slot + 4) && slot < unchecked(address + (uint)width))
                {
                    return true;
                }
            }

            return false;
        }

        foreach ((uint address, int width, bool signed) in requests)
        {
            if (OverlapsAccepted(address, width) || OverlapsFixup(address, width, out bool exactSlot))
            {
                continue;
            }

            if (romData && EmutosRomData.Overlaps(address, width))
            {
                continue;
            }

            if (!exactSlot)
            {
                accepted.Add((address, width, signed));
            }
        }

        // ---- the declaration partition of every data interval --------------------------------
        var memoryBuilder = new Dictionary<uint, (string Name, int Width)>();
        var dataDecls = new List<V2DataDecl>();
        var symbolBoundaries = new SortedSet<uint>();
        foreach (uint address in symbolDataNames.Keys)
        {
            symbolBoundaries.Add(address);
        }

        string DataDesiredName(uint address) =>
            symbolDataNames.TryGetValue(address, out string? symbolName) ? symbolName : "d_" + Hex8(address);

        foreach ((int start, int end) in intervals)
        {
            int cursor = start;
            while (cursor < end)
            {
                uint address = unchecked(execStart + (uint)cursor);
                if (romData && EmutosRomData.At(address) is { } romObject)
                {
                    string typedName = DeclareName(address, romObject.Name);
                    dataDecls.Add(new V2DataDecl(address, romObject.Length, "typed", typedName, 0, false, 0,
                        romObject.TypeText, romObject.Type, romObject.ArrayLength, romObject.Comment));
                    cursor += romObject.Length;
                    continue;
                }

                if (fixupSlots.Contains(address) && cursor + 4 <= end)
                {
                    string name = DeclareName(address, DataDesiredName(address));
                    uint value = ReadLong(image, cursor);
                    dataDecls.Add(new V2DataDecl(address, 4, "fixup", name, 4, false, value));
                    memoryBuilder[address] = (name, 4);
                    cursor += 4;
                    continue;
                }

                (uint Address, int Width, bool Signed) access = accepted.FirstOrDefault(item => item.Address == address);
                if (access.Width > 0 && cursor + access.Width <= end)
                {
                    string name = DeclareName(address, DataDesiredName(address));
                    dataDecls.Add(new V2DataDecl(address, access.Width, "scalar", name, access.Width, access.Signed, 0));
                    memoryBuilder[address] = (name, access.Width);
                    cursor += access.Width;
                    continue;
                }

                int next = end;
                foreach (uint boundary in fixupSlots)
                {
                    if (boundary <= address)
                    {
                        continue;
                    }

                    int offset = (int)(boundary - execStart);
                    if (offset < end)
                    {
                        next = Math.Min(next, offset);
                        break;
                    }
                }

                foreach ((uint Address, int Width, bool _) item in accepted)
                {
                    if (item.Address <= address)
                    {
                        continue;
                    }

                    int offset = (int)(item.Address - execStart);
                    if (offset < end)
                    {
                        next = Math.Min(next, offset);
                    }

                    break;
                }

                foreach (uint boundary in symbolBoundaries)
                {
                    if (boundary <= address)
                    {
                        continue;
                    }

                    int offset = (int)(boundary - execStart);
                    if (offset < end)
                    {
                        next = Math.Min(next, offset);
                        break;
                    }
                }

                int length = next - cursor;
                if (romData)
                {
                    int reserved = (int)(EmutosRomData.NextAfter(address, end, execStart) - execStart);
                    next = Math.Min(next, reserved);
                    length = next - cursor;
                }

                string viewName = DeclareName(address, DataDesiredName(address));
                dataDecls.Add(new V2DataDecl(address, length, "view", viewName, 1, false, 0));
                cursor = next;
            }
        }

        dataDecls.Sort((left, right) => left.Address.CompareTo(right.Address));

        foreach (uint target in externalTargets)
        {
            // A branch target outside the decoded code: if a declaration already names the address
            // the branch uses that name; otherwise it is a top-level label declaration.
            if (names.Name(target) is null)
            {
                DeclareName(target, "L_" + Hex8(target));
                globalLabelAddresses.Add(target);
            }
        }

        // ---- declarations text ------------------------------------------------------------------
        var declarationsText = new StringBuilder();
        declarationsText.Append(MachineObjects.Header());
        if (romData)
        {
            declarationsText.Append(EmutosRomData.StructText);
            declarationsText.Append(EmutosRomData.CommandStructText);
            declarationsText.Append(EmutosRomData.NatFeatCookieStructText);
            declarationsText.Append(EmutosRomData.GemMupbStructText);
            declarationsText.Append(EmutosSourceNames.VocabularyText);
        }

        declarationsText.Append("// placed data — a declaration without '=' is a view (the image's bytes at its extent);\n");
        declarationsText.Append("// a u32 with '=' spells a relocated longword (an original relocation slot): the address the code runs with.\n");
        foreach (uint labelAddress in globalLabelAddresses)
        {
            declarationsText.Append("label ").Append(names.Name(labelAddress)).Append(" @ 0x")
                .Append(Hex8(labelAddress)).Append(";\n");
        }

        foreach (V2DataDecl declaration in dataDecls)
        {
            declarationsText.Append(declaration.Kind switch
            {
                "fixup" => "u32 " + declaration.Name + " @ 0x" + Hex8(declaration.Address) + " = " +
                            FixupValueText(declaration.Value, declaration.Address, names) + ";\n",
                "scalar" => V2ScalarType(declaration.Width, declaration.Signed) + " " + declaration.Name + " @ 0x" +
                            Hex8(declaration.Address) + ";\n",
                "typed" => (declaration.TypeText ?? "u8") + " " + declaration.Name +
                           (declaration.ArrayLength > 0 ? "[" + declaration.ArrayLength.ToString(CultureInfo.InvariantCulture) + "]" : string.Empty) +
                           " @ 0x" + Hex8(declaration.Address) + ";" +
                           (declaration.Comment is null ? string.Empty : "  // " + declaration.Comment) + "\n",
                _ => "u8 " + declaration.Name + "[" + declaration.Length.ToString(CultureInfo.InvariantCulture) + "] @ 0x" +
                     Hex8(declaration.Address) + ";\n"
            });
        }

        string declarations = declarationsText.ToString();

        // ---- the verification environment: the same globals the compiler will bind --------------
        var env = new LowerEnv
        {
            LoadBase = manifest.LoadBase,
            ImageStart = execStart,
            File = Parser.DeclarationsFile,
            IsKnownName = name => names.Address(name) is not null
        };
        MachineVocabulary.ApplyConstants(env);
        if (romData)
        {
            EmutosSourceNames.ApplyConstants(env);
            foreach ((string structName, int structSize) in EmutosRomData.Structs)
            {
                env.StructSizes[structName] = structSize;
                env.Structs[structName] = new RStruct(structName, ImmutableArray<RField>.Empty);
            }
        }

        foreach (V2DataDecl declaration in dataDecls)
        {
            ReverseCType type = declaration.Kind switch
            {
                "fixup" => ReverseCType.U32,
                "scalar" => V2ScalarTypeValue(declaration.Width, declaration.Signed),
                "typed" => declaration.DeclType ?? ReverseCType.U8,
                _ => ReverseCType.U8
            };
            var dataDecl = new RDataDecl(declaration.Name, type,
                declaration.Kind == "view" ? declaration.Length : declaration.ArrayLength,
                declaration.Address, declaration.Kind == "fixup" ? new RInitExpr(Number(declaration.Value)) : null,
                false, 1, new RPlacement(RPlacementKind.Absolute, Address: declaration.Address));
            Lowerer.DeclareGlobal(dataDecl, env);
        }

        var useableNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (V2DataDecl declaration in dataDecls)
        {
            useableNames.Add(declaration.Name);
        }

        foreach (List<Instruction> run in runs)
        {
            useableNames.Add(names.Name(run[0].Address)!);
        }

        foreach (uint labelAddress in globalLabelAddresses)
        {
            useableNames.Add(names.Name(labelAddress)!);
        }

        env.IsKnownName = name => names.Address(name) is not null || useableNames.Contains(name);
        env.Symbols = name => names.Address(name);

        bool IsSafeSlotName(string candidate) =>
            candidate.Length > 0 && !usedNames.Contains(candidate) && !useableNames.Contains(candidate) &&
            names.Address(candidate) is null &&
            !MachineObjects.TryParseRegister(candidate, out _, out _, out _, out _);

        // ---- the statements ---------------------------------------------------------------------
        var statementsText = new StringBuilder();
        statementsText.Append("// the reversible C of the program at base 0x").Append(Hex8(manifest.LoadBase))
            .Append(" — one statement per instruction; renames and types are free, the round trip decides.\n");
        statementsText.Append("// The machine's objects are declared in declarations.c. Tier 1 is the operator form (the\n");
        statementsText.Append("// compiler's lowering of it is the exact bytes); tier 2 is the mnemonic intrinsic; tier 3 is a\n");
        statementsText.Append("// catalogue sugar (an OS call or a machine idiom) the bytes match exactly.\n");

        var familyCounts = new Dictionary<M68000.Family, (int Total, int Tier1, int Tier2, int Tier3)>();
        var sugarStatements = new Dictionary<SugarClass, int>();
        var sugarInstructions = new Dictionary<SugarClass, int>();
        int totalInstructions = 0, tier1 = 0, tier2 = 0, tier3 = 0, statementCount = 0;
        int statementLine = 10;

        (int Register, int Displacement) FrameOfRun(List<Instruction> run)
        {
            foreach (Instruction instruction in run)
            {
                if (instruction.Family == M68000.Family.Link && instruction.Operands.Length == 1 &&
                    instruction.Operands[0].Kind == OperandKind.AddressRegister)
                {
                    return (instruction.Operands[0].Register, instruction.Operands[0].Displacement);
                }
            }

            return (-1, 0);
        }

        // ---- the stack-pointer offset across the runs (#729) --------------------------------------
        // Frameless functions (#604) carry the stack-pointer offset from their head at every
        // instruction (#724): the run's own edges — the branch target and the fall-through — not a
        // linear walk, so an argument read off sp after pushes keeps one entry-relative slot, and a
        // block reached by a branch after an rts starts at the delta that branch carries. Across a
        // run's boundary (#729) the whole-image fixpoint below carries the offset to a block whose
        // only entries come from another run: a shared tail or a same-group branch keeps the
        // caller's offset, a branch to a continuation's head fixes that continuation's base, and
        // every value is stored head-relative (value minus the run's base). Where the fixpoint has
        // no value the run's own in-run table stands. A framed run (LINK a6) carries no
        // stack-pointer offset and is excluded on both sides.
        var runFramed = new bool[runs.Count];
        var runContinuation = new bool[runs.Count];
        var runDeltaBefore = new int[runs.Count][];
        var runDeltaKnown = new bool[runs.Count][];
        for (int runIndex = 0; runIndex < runs.Count; runIndex++)
        {
            runFramed[runIndex] = FrameOfRun(runs[runIndex]).Register >= 0;
            runContinuation[runIndex] = runOwner.ContainsKey(runIndex);
            runDeltaBefore[runIndex] = new int[runs[runIndex].Count];
            runDeltaKnown[runIndex] = new bool[runs[runIndex].Count];
        }

        SpDeltaFlow.ComputeAcross(runs, runFramed, runContinuation, runDeltaBefore, runDeltaKnown);

        for (int runIndex = 0; runIndex < runs.Count; runIndex++)
        {
            List<Instruction> run = runs[runIndex];
            uint head = run[0].Address;
            string functionName = names.Name(head)!;

            // ---- frame, stack slots and parameters -------------------------------------------
            (int frameRegister, int frameDisplacement) = FrameOfRun(run);

            // The run's head-relative stack-pointer offsets: the cross-run fixpoint's table, with
            // the in-run result wherever it has no value (framed runs keep none: they are a6-relative).
            int[] spDeltaBefore = runDeltaBefore[runIndex];
            bool[] spDeltaKnown = runDeltaKnown[runIndex];

            var slotWidths = new Dictionary<int, HashSet<int>>();
            var slotRead = new HashSet<int>();
            var slotWrite = new HashSet<int>();
            var slotSigned = new HashSet<int>();
            var slotFirst = new Dictionary<int, int>();
            if (frameRegister >= 0)
            {
                for (int position = 0; position < run.Count; position++)
                {
                    Instruction instruction = run[position];
                    int width = instruction.Size is 0 or 1 or 2 ? SizeCodeBytes(instruction.Size) : 0;
                    if (width == 0)
                    {
                        continue;
                    }

                    for (int k = 0; k < instruction.Operands.Length; k++)
                    {
                        Operand operand = instruction.Operands[k];
                        if (operand.Kind != OperandKind.Displacement || operand.Register != frameRegister)
                        {
                            continue;
                        }

                        int offset = operand.Displacement;
                        bool argument = offset >= 8;
                        bool frameLocal = offset < 0 && offset >= frameDisplacement && offset + width <= 0;
                        if (!argument && !frameLocal)
                        {
                            continue;
                        }

                        if (!slotWidths.TryGetValue(offset, out HashSet<int>? widths))
                        {
                            widths = [];
                            slotWidths[offset] = widths;
                            slotFirst[offset] = position;
                        }

                        widths.Add(width);
                        if (!slotFirst.ContainsKey(offset))
                        {
                            slotFirst[offset] = position;
                        }

                        (bool read, bool write) = V2StackAccess(instruction, k);
                        if (read)
                        {
                            slotRead.Add(offset);
                        }

                        if (write)
                        {
                            slotWrite.Add(offset);
                        }

                        if (instruction.Family is M68000.Family.Asl or M68000.Family.Asr && width == 2)
                        {
                            slotSigned.Add(offset);
                        }
                    }
                }
            }

            else
            {
                for (int position = 0; position < run.Count; position++)
                {
                    if (!spDeltaKnown[position])
                    {
                        continue;
                    }

                    Instruction instruction = run[position];
                    int width = instruction.Size is 0 or 1 or 2 ? SizeCodeBytes(instruction.Size) : 0;
                    if (width == 0)
                    {
                        continue;
                    }

                    for (int k = 0; k < instruction.Operands.Length; k++)
                    {
                        Operand operand = instruction.Operands[k];
                        if (operand.Kind != OperandKind.Displacement || operand.Register != 7)
                        {
                            continue;
                        }

                        int offset = operand.Displacement + spDeltaBefore[position];
                        if (offset < 4)
                        {
                            continue;
                        }

                        if (!slotWidths.TryGetValue(offset, out HashSet<int>? widths))
                        {
                            widths = [];
                            slotWidths[offset] = widths;
                            slotFirst[offset] = position;
                        }

                        widths.Add(width);
                        if (!slotFirst.ContainsKey(offset))
                        {
                            slotFirst[offset] = position;
                        }

                        (bool read, bool write) = V2StackAccess(instruction, k);
                        if (read)
                        {
                            slotRead.Add(offset);
                        }

                        if (write)
                        {
                            slotWrite.Add(offset);
                        }

                        if (instruction.Family is M68000.Family.Asl or M68000.Family.Asr && width == 2)
                        {
                            slotSigned.Add(offset);
                        }
                    }
                }
            }

            var stackNames = new Dictionary<(int Register, int Offset), (string Name, int Width)>();
            var builderSpSlots = new Dictionary<int, (string Name, int Width)>();
            var sourceSlotNames = new HashSet<string>(StringComparer.Ordinal);
            var sourceSlotRanges = new List<(int Start, int End)>();
            var viewedParameters = new HashSet<string>(StringComparer.Ordinal);
            var parameters = ImmutableArray.CreateBuilder<RParam>();
            var localDecls = new List<(int Position, RDataDecl Declaration)>();
            foreach (int offset in slotWidths.Keys.OrderBy(value => value))
            {
                if (sourceSlotRanges.Any(range => offset > range.Start && offset < range.End))
                {
                    // A sub-word access inside a named source parameter (a tail call writing its
                    // own outgoing arguments over the parameter area) stays raw: the parameter
                    // cannot carry a second name.
                    continue;
                }

                HashSet<int> widths = slotWidths[offset];
                int slotRegister = frameRegister >= 0 ? frameRegister : 7;
                bool signed = slotSigned.Contains(offset);
                int width;
                string name;
                if (widths.Count != 1)
                {
                    // Mixed-width accesses at one slot: a source parameter still owns the width it
                    // declares (a tail-call argument written over it keeps the other width raw).
                    int chosenWidth = 0;
                    string sourceName = string.Empty;
                    if (romData && !(frameRegister >= 0 && offset < 8))
                    {
                        int entryOffset = frameRegister >= 0 ? offset - 4 : offset;
                        foreach (int candidateWidth in widths.OrderBy(value => value))
                        {
                            if (EmutosSourceNames.TryParameter(head, entryOffset, candidateWidth, out string candidateName) &&
                                IsSafeSlotName(candidateName) && sourceSlotNames.Add(candidateName))
                            {
                                chosenWidth = candidateWidth;
                                sourceName = candidateName;
                                break;
                            }
                        }
                    }

                    if (chosenWidth == 0)
                    {
                        continue;
                    }

                    width = chosenWidth;
                    name = sourceName;
                    sourceSlotRanges.Add((offset, offset + width));
                }
                else
                {
                    width = widths.First();
                    if (frameRegister >= 0 && offset < 8)
                    {
                        string localName = "local_" + (-offset).ToString("x2", CultureInfo.InvariantCulture);
                        var localPlace = new RPlacement(RPlacementKind.StackSlot, Register: slotRegister, Offset: offset);
                        stackNames[(slotRegister, offset)] = (localName, width);
                        var localDeclaration = new RDataDecl(localName, V2ScalarTypeValue(width, signed), 0, null, null, false, 0, localPlace);
                        localDecls.Add((slotFirst[offset], localDeclaration));
                        continue;
                    }

                    name = "arg_" + offset.ToString("x2", CultureInfo.InvariantCulture);
                    if (romData)
                    {
                        int entryOffset = frameRegister >= 0 ? offset - 4 : offset;
                        if (EmutosSourceNames.TryParameter(head, entryOffset, width, out string sourceName) &&
                            IsSafeSlotName(sourceName) && sourceSlotNames.Add(sourceName))
                        {
                            name = sourceName;
                            sourceSlotRanges.Add((offset, offset + width));
                        }
                        else if (EmutosSourceNames.TryParameterView(head, entryOffset, out EmutosParameter viewed) &&
                                 entryOffset + width <= viewed.Offset + (viewed.Width == 1 ? 2 : viewed.Width) &&
                                 IsSafeSlotName(viewed.Name))
                        {
                            // A byte view inside a source parameter: declare the parameter at its own
                            // offset and width in the head and name the byte slot <param>_b<k> (#624).
                            string derivedName = viewed.Name + "_b" +
                                (entryOffset - viewed.Offset).ToString(CultureInfo.InvariantCulture);
                            bool knownParameter = viewedParameters.Contains(viewed.Name);
                            if (IsSafeSlotName(derivedName) && !sourceSlotNames.Contains(derivedName) &&
                                (knownParameter ||
                                 (sourceSlotNames.Add(viewed.Name) && viewedParameters.Add(viewed.Name))))
                            {
                                sourceSlotNames.Add(derivedName);
                                if (!knownParameter)
                                {
                                    int paramOffset = frameRegister >= 0 ? viewed.Offset + 4 : viewed.Offset;
                                    parameters.Add(new RParam("in", viewed.Name, V2ScalarTypeValue(viewed.Width, false),
                                        new RPlacement(RPlacementKind.StackSlot, Register: slotRegister, Offset: paramOffset), 0));
                                }

                                name = derivedName;
                            }
                        }
                    }
                }

                ReverseCType type = V2ScalarTypeValue(width, signed);

                var place = new RPlacement(RPlacementKind.StackSlot, Register: slotRegister, Offset: offset);
                if (frameRegister >= 0)
                {
                    stackNames[(slotRegister, offset)] = (name, width);
                }
                else
                {
                    builderSpSlots[offset] = (name, width);
                }

                if (slotWrite.Contains(offset))
                {
                    string mode = slotRead.Contains(offset) ? "inout" : "out";
                    parameters.Add(new RParam(mode, name, type, place, 0));
                }
                else
                {
                    var declaration = new RDataDecl(name, type, 0, null, null, false, 0, place);
                    localDecls.Add((slotFirst[offset], declaration));
                }
            }

            ReverseCType? resultType = V2ResultType(run);
            var headStatements = new List<RStmt>();
            if (frameRegister >= 0)
            {
                headStatements.Add(Call("enter_frame", new RIdent(AddrName(frameRegister)), Number(frameDisplacement)));
            }

            var function = new RFunction(functionName, head, headStatements.ToImmutableArray(), 0,
                resultType ?? ReverseCType.Void, parameters.ToImmutableArray(), ImmutableArray<string>.Empty, false);
            Lowerer.BindFunctionScope(function, env);

            var rawChoices = new Dictionary<int, V2StatementChoice>();
            Dictionary<int, V2StatementChoice> finalChoices = new Dictionary<int, V2StatementChoice>();
            List<(int Position, RDataDecl Declaration)> finalDeclarations = [];
            var registerFirst = new Dictionary<int, int>();

            V2Builder MakeBuilder(Dictionary<int, (string Name, int Width)> registerNames)
            {
                var made = new V2Builder
                {
                    Names = names,
                    Stack = stackNames,
                    SpSlots = builderSpSlots,
                    RegisterNames = registerNames
                };
                foreach (KeyValuePair<uint, (string Name, int Width)> pair in memoryBuilder)
                {
                    made.Memory[pair.Key] = pair.Value;
                }

                return made;
            }

            (bool Ok, string Text, int Tier, int Covered, SugarEntry? Sugar) ChooseAt(
                int position, V2Builder chooseBuilder, LowerEnv chooseEnv)
            {
                Instruction instruction = run[position];
                if (emitSugars && TryMatchSugar(run, position, names, out RStmt sugar, out SugarEntry matched, out int span))
                {
                    string rawSugar = Renderer.Render(sugar);
                    string sugarText = RewriteRegisterAliases(rawSugar, chooseBuilder.RegisterNames);
                    if (!string.Equals(sugarText, rawSugar, StringComparison.Ordinal))
                    {
                        try
                        {
                            RStmt parsed = Parser.ParseSingleStatement(sugarText);
                            if (!LowerSpanMatchesV2(parsed, run, position, span, chooseEnv))
                            {
                                return (false, string.Empty, 3, span, matched);
                            }
                        }
                        catch (ReverseCException)
                        {
                            return (false, string.Empty, 3, span, matched);
                        }
                    }

                    if (HasRawRegisterMention(sugarText, chooseBuilder.RegisterNames))
                    {
                        return (false, string.Empty, 3, span, matched);
                    }

                    return (true, sugarText, 3, span, matched);
                }

                chooseBuilder.NextCondition = position + 1 < run.Count &&
                    run[position + 1].Family is M68000.Family.Bcc or M68000.Family.Scc or M68000.Family.Dbcc
                        ? run[position + 1].Condition
                        : -1;
                chooseEnv.Address = instruction.Address;
                string? chosen = null;
                int chosenTier = 2;
                foreach ((RStmt candidate, int candidateTier) in V2Candidates(instruction, chooseBuilder))
                {
                    if (LowerMatchesV2(candidate, instruction, chooseEnv))
                    {
                        chosen = Renderer.Render(candidate);
                        chosenTier = candidateTier;
                        break;
                    }
                }

                if (chosen is not null && romData && TryRewriteLiterals(instruction.Address, chosen, out string rewritten))
                {
                    try
                    {
                        RStmt parsed = Parser.ParseSingleStatement(rewritten);
                        if (LowerMatchesV2(parsed, instruction, chooseEnv))
                        {
                            chosen = rewritten;
                        }
                    }
                    catch (ReverseCException)
                    {
                    }
                }

                if (chosen is null)
                {
                    RStmt fallback;
                    if (TryOperator(instruction, names, out RStmt operatorStatement) && LowerMatchesV2(operatorStatement, instruction, chooseEnv))
                    {
                        fallback = operatorStatement;
                        chosenTier = 1;
                    }
                    else
                    {
                        fallback = BuildIntrinsic(instruction, names);
                        if (!LowerMatchesV2(fallback, instruction, chooseEnv))
                        {
                            if (chooseBuilder.RegisterNames.Count > 0)
                            {
                                return (false, string.Empty, 2, 1, null);
                            }

                            throw new ReverseCException("reversec", "decompile", 0,
                                $"no v2 spelling of family {instruction.Family} reproduces the bytes at 0x{Hex8(instruction.Address)}");
                        }

                        chosenTier = 2;
                    }

                    chosen = Renderer.Render(fallback);
                }

                if (HasRawRegisterMention(chosen, chooseBuilder.RegisterNames))
                {
                    return (false, string.Empty, chosenTier, 1, null);
                }

                return (true, chosen, chosenTier, 1, null);
            }

            List<(int Position, RDataDecl Declaration)> BuildDeclarations(
                Dictionary<int, (string Name, int Width)> registerNames)
            {
                var declarations = new List<(int Position, RDataDecl Declaration)>(localDecls);
                foreach (KeyValuePair<int, (string Name, int Width)> pair in registerNames)
                {
                    var place = new RPlacement(RPlacementKind.DataRegister, Register: pair.Key);
                    declarations.Add((registerFirst[pair.Key],
                        new RDataDecl(pair.Value.Name, V2ScalarTypeValue(pair.Value.Width, false), 0, null, null, false, 0, place)));
                }

                declarations.Sort((left, right) =>
                {
                    int byPosition = left.Position.CompareTo(right.Position);
                    return byPosition != 0 ? byPosition : string.CompareOrdinal(left.Declaration.Name, right.Declaration.Name);
                });
                return declarations;
            }

            Dictionary<int, V2StatementChoice> Simulate(
                Dictionary<int, (string Name, int Width)> registerNames,
                List<(int Position, RDataDecl Declaration)> declarations,
                out List<int> failedRegisters)
            {
                failedRegisters = [];
                var choices = new Dictionary<int, V2StatementChoice>();
                LowerEnv simEnv = env.Clone();
                Lowerer.BindFunctionScope(function, simEnv);
                V2Builder simBuilder = MakeBuilder(registerNames);
                int cursor = 0;
                int line = 0;
                for (int position = 0; position < run.Count;)
                {
                    while (cursor < declarations.Count && declarations[cursor].Position <= position)
                    {
                        RDataDecl declaration = declarations[cursor].Declaration;
                        if (declarations[cursor].Position == position)
                        {
                            line++;
                            simEnv.Line = line;
                            Lowerer.DeclareLocal(declaration, simEnv);
                        }

                        cursor++;
                    }

                    Instruction instruction = run[position];
                    simBuilder.SpDelta = spDeltaBefore[position];
                    simBuilder.SpDeltaKnown = spDeltaKnown[position];
                    simEnv.StackDelta = spDeltaBefore[position];
                    simEnv.StackDeltaKnown = spDeltaKnown[position];
                    simEnv.Line = line + 1;
                    (bool Ok, string Text, int Tier, int Covered, SugarEntry? Sugar) attempt = ChooseAt(position, simBuilder, simEnv);
                    if (!attempt.Ok)
                    {
                        var mentioned = new List<int>();
                        foreach (Match match in V2RegisterMention.Matches(rawChoices[position].Text))
                        {
                            int register = match.Groups[1].Value[0] - '0';
                            if (registerNames.ContainsKey(register) && !mentioned.Contains(register))
                            {
                                mentioned.Add(register);
                            }
                        }

                        var culprits = new List<int>();
                        foreach (int register in mentioned)
                        {
                            V2Builder probeBuilder = MakeBuilder(new Dictionary<int, (string Name, int Width)>
                            {
                                [register] = registerNames[register]
                            });
                            if (!ChooseAt(position, probeBuilder, simEnv).Ok)
                            {
                                culprits.Add(register);
                            }
                        }

                        if (culprits.Count == 0)
                        {
                            culprits = mentioned;
                        }

                        failedRegisters = culprits;
                        return choices;
                    }

                    choices[position] = new V2StatementChoice(true, attempt.Text, attempt.Tier, attempt.Covered, attempt.Sugar);
                    line++;
                    if (instruction.Address != head && names.Name(instruction.Address) is not null)
                    {
                        line++;
                    }

                    position += attempt.Covered;
                }

                return choices;
            }

            // ---- register-alias locals (#595): mention widths first, on the raw statements ----
            var emptyRegisters = new Dictionary<int, (string Name, int Width)>();
            var stackDeclarations = BuildDeclarations(emptyRegisters);
            rawChoices = Simulate(emptyRegisters, stackDeclarations, out List<int> rawFailures);
            if (rawFailures.Count > 0)
            {
                throw new ReverseCException("reversec", "decompile", 0,
                    $"raw statement emission failed at 0x{Hex8(run[rawFailures[0]].Address)}");
            }

            var mentionWidths = new Dictionary<int, HashSet<int>>();
            var mentionUnknown = new HashSet<int>();
            foreach (KeyValuePair<int, V2StatementChoice> pair in rawChoices.OrderBy(entry => entry.Key))
            {
                int position = pair.Key;
                int? listingWidth = V2ListingWidth(run[position]);
                foreach (Match mention in V2RegisterMention.Matches(pair.Value.Text))
                {
                    int register = mention.Groups[1].Value[0] - '0';
                    int width = 0;
                    if (mention.Groups[2].Success)
                    {
                        width = mention.Groups[2].Value switch { "b" => 1, "w" => 2, _ => 4 };
                    }
                    else if (listingWidth is { } known)
                    {
                        width = known;
                    }

                    if (width == 0)
                    {
                        mentionUnknown.Add(register);
                        continue;
                    }

                    if (!mentionWidths.TryGetValue(register, out HashSet<int>? widths))
                    {
                        widths = [];
                        mentionWidths[register] = widths;
                    }

                    widths.Add(width);
                    if (!registerFirst.ContainsKey(register) || registerFirst[register] > position)
                    {
                        registerFirst[register] = position;
                    }
                }
            }

            var registerNames = new Dictionary<int, (string Name, int Width)>();
            bool SafeRegisterName(string candidate)
            {
                if (!IsSafeSlotName(candidate) || env.Consts.ContainsKey(candidate) || env.StructSizes.ContainsKey(candidate) ||
                    sourceSlotNames.Contains(candidate) || viewedParameters.Contains(candidate))
                {
                    return false;
                }

                foreach ((int Position, RDataDecl Declaration) declaration in localDecls)
                {
                    if (declaration.Declaration.Name == candidate)
                    {
                        return false;
                    }
                }

                foreach (RParam parameter in parameters)
                {
                    if (parameter.Name == candidate)
                    {
                        return false;
                    }
                }

                foreach ((string Name, int Width) named in registerNames.Values)
                {
                    if (named.Name == candidate)
                    {
                        return false;
                    }
                }

                foreach ((string Name, int Width) slot in builderSpSlots.Values)
                {
                    if (slot.Name == candidate)
                    {
                        return false;
                    }
                }

                return true;
            }

            foreach (int register in Enumerable.Range(0, 8))
            {
                if (!mentionWidths.TryGetValue(register, out HashSet<int>? widths) || mentionUnknown.Contains(register) ||
                    widths.Count != 1)
                {
                    continue;
                }

                string baseName = "reg_d" + register.ToString(CultureInfo.InvariantCulture);
                string name = baseName;
                int suffixNumber = 2;
                while (!SafeRegisterName(name))
                {
                    name = baseName + "_" + suffixNumber.ToString(CultureInfo.InvariantCulture);
                    suffixNumber++;
                }

                registerNames[register] = (name, widths.First());
            }

            finalChoices = rawChoices;
            finalDeclarations = stackDeclarations;
            while (registerNames.Count > 0)
            {
                List<(int Position, RDataDecl Declaration)> candidateDeclarations = BuildDeclarations(registerNames);
                Dictionary<int, V2StatementChoice> simulated = Simulate(registerNames, candidateDeclarations, out List<int> failedRegisters);
                if (failedRegisters.Count == 0)
                {
                    finalChoices = simulated;
                    finalDeclarations = candidateDeclarations;
                    break;
                }

                foreach (int failed in failedRegisters)
                {
                    registerNames.Remove(failed);
                }
            }

            var bodyText = new StringBuilder();
            var uses = new SortedSet<string>(StringComparer.Ordinal);
            int localCursor = 0;

            void EmitLocalsDue(int position)
            {
                while (localCursor < finalDeclarations.Count && finalDeclarations[localCursor].Position <= position)
                {
                    RDataDecl declaration = finalDeclarations[localCursor].Declaration;
                    if (finalDeclarations[localCursor].Position == position)
                    {
                        bodyText.Append("  ").Append(RenderLocalDecl(declaration)).Append('\n');
                        statementLine++;
                        env.Line = statementLine;
                        Lowerer.DeclareLocal(declaration, env);
                    }

                    localCursor++;
                }
            }

            for (int position = 0; position < run.Count;)
            {
                EmitLocalsDue(position);
                Instruction instruction = run[position];
                env.StackDelta = spDeltaBefore[position];
                env.StackDeltaKnown = spDeltaKnown[position];
                string? label = instruction.Address == head ? null : names.Name(instruction.Address);
                if (label is not null)
                {
                    bodyText.Append(label).Append(":\n");
                    statementLine++;
                }

                V2StatementChoice choice = finalChoices[position];
                int covered = choice.Covered;
                int tier = choice.Tier;
                string text = choice.Text;
                SugarEntry? sugarEntry = choice.Sugar;
                if (tier != 3)
                {
                    foreach (Match identifier in Regex.Matches(text, @"[A-Za-z_][A-Za-z0-9_]*"))
                    {
                        if (useableNames.Contains(identifier.Value))
                        {
                            uses.Add(identifier.Value);
                        }
                    }
                }

                bodyText.Append("  ").Append(text).Append("  // 0x").Append(Hex8(instruction.Address))
                    .Append("  ").Append(instruction.Text);
                for (int k = 0; k < covered; k++)
                {
                    AppendAnnotations(bodyText, run[position + k]);
                }

                bodyText.Append('\n');
                statementLine++;
                statementCount++;
                if (tier == 3 && sugarEntry is not null)
                {
                    sugarStatements[sugarEntry.Class] = sugarStatements.TryGetValue(sugarEntry.Class, out int statements)
                        ? statements + 1
                        : 1;
                    sugarInstructions[sugarEntry.Class] = sugarInstructions.TryGetValue(sugarEntry.Class, out int coveredCount)
                        ? coveredCount + covered
                        : covered;
                }

                for (int k = 0; k < covered; k++)
                {
                    Instruction coveredInstruction = run[position + k];
                    totalInstructions++;
                    if (tier == 1)
                    {
                        tier1++;
                    }
                    else if (tier == 2)
                    {
                        tier2++;
                    }
                    else
                    {
                        tier3++;
                    }

                    familyCounts.TryGetValue(coveredInstruction.Family, out (int Total, int Tier1, int Tier2, int Tier3) counts);
                    counts.Total++;
                    if (tier == 1)
                    {
                        counts.Tier1++;
                    }
                    else if (tier == 2)
                    {
                        counts.Tier2++;
                    }
                    else
                    {
                        counts.Tier3++;
                    }

                    familyCounts[coveredInstruction.Family] = counts;
                }

                position += covered;
            }

            string parameterText = string.Join(", ", parameters.Select(parameter =>
                $"{parameter.Mode} {parameter.Type.Render()} {parameter.Name} @ {RenderPlacement(parameter.Place)}"));
            string usesText = uses.Count > 0 ? " uses(" + string.Join(", ", uses) + ")" : string.Empty;
            string resultText = (resultType ?? ReverseCType.Void).Render();
            statementsText.Append('\n');
            statementsText.Append(resultText).Append(' ').Append(functionName).Append('(').Append(parameterText).Append(')')
                .Append(usesText).Append(" @ 0x").Append(Hex8(head)).Append(" {\n");
            statementLine++;
            statementsText.Append(bodyText);
            statementsText.Append("}\n");
            statementLine++;
        }

        var families = familyCounts
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new FamilyCensus(pair.Key, pair.Value.Total, pair.Value.Tier1, pair.Value.Tier2, pair.Value.Tier3))
            .ToImmutableArray();
        var sugarClasses = sugarStatements
            .OrderBy(pair => (int)pair.Key)
            .Select(pair => new SugarClassCensus(pair.Key, pair.Value, sugarInstructions[pair.Key]))
            .ToImmutableArray();

        int dataBytes = dataDecls.Sum(declaration => declaration.Length);
        int symbolsResolved = 0;
        if (symbols is not null)
        {
            var dataAddresses = new HashSet<uint>(dataDecls.Select(declaration => declaration.Address));
            foreach (SymbolEntry entry in symbols.Entries)
            {
                if (entry.Address < execStart || (long)entry.Address + 2 > (long)execEnd ||
                    !IsCandidateName(entry.Name))
                {
                    continue;
                }

                if ((functionEntries.Contains(entry.Address) || dataAddresses.Contains(entry.Address)) &&
                    names.Name(entry.Address) == entry.Name)
                {
                    symbolsResolved++;
                }
            }
        }

        var census = new Census(totalInstructions, tier1, tier2, tier3, families)
        {
            SugarClasses = sugarClasses,
            Statements = statementCount,
            Functions = functionEntries.Count,
            DataBytes = dataBytes,
            SymbolsResolved = symbolsResolved,
            SymbolsInImage = symbolsInImage,
            UnknownBytes = cfg.Coverage.UnknownBytes,
            CodeBytes = execLength - dataBytes
        };

        return new DecompiledProject
        {
            Manifest = manifest,
            Declarations = declarations,
            Statements = statementsText.ToString(),
            Census = census
        };
    }

    static string FixupValueText(uint value, uint ownAddress, NameTable? names)
    {
        string? name = names?.Name(value);
        if (name is not null && value != ownAddress && value != 0)
        {
            return name;
        }

        return "0x" + Hex8(value);
    }

    static bool TryRewriteLiterals(uint address, string text, out string rewritten)
    {
        bool changed = false;
        rewritten = Regex.Replace(text, @"\b0x([0-9A-Fa-f]+)([bwl]?)\b", match =>
        {
            string suffix = match.Groups[2].Value;
            int width = suffix.Length == 0 ? 0 : suffix[0] switch { 'b' => 1, 'w' => 2, _ => 4 };
            if (width == 0 ||
                !uint.TryParse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                return match.Value;
            }

            foreach (EmutosLiteral literal in EmutosSourceNames.Literals)
            {
                if (literal.Value == value && literal.Width == width)
                {
                    changed = true;
                    return literal.Identifier;
                }
            }

            foreach (EmutosLiteral literal in EmutosSourceNames.AddressLiterals)
            {
                if (literal.Address == address && literal.Value == value && literal.Width == width)
                {
                    changed = true;
                    return literal.Identifier;
                }
            }

            return match.Value;
        });

        if (TryRewriteSysvarAddresses(rewritten, out string addressed))
        {
            rewritten = addressed;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// The TOS low-memory system variables (<c>tosvars.ld</c>, #625) and the Line-A block
    /// (<c>bios/lineavars.S</c>, #636): an absolute low address spelled by its source name in the address
    /// contexts the notation has — a cast dereference (<c>*(u32*)0x042A</c>), <c>abs_l(0x…)</c>,
    /// <c>pea(0x…)</c>, <c>lea(0x…, aN)</c>, <c>jsr(0x…)</c> and <c>jmp(0x…)</c>. A hex number in a value
    /// position (a movem mask, a comparison constant) is left alone: the name is an address, not the
    /// number. The candidate is only proposed here; the caller re-parses it and keeps it only when the
    /// compiler's lowering reproduces the instruction's exact words.
    /// </summary>
    internal static bool TryRewriteSysvarAddresses(string text, out string rewritten)
    {
        bool changed = false;

        string result = Regex.Replace(text, @"\b(abs_l|pea|jsr|jmp)\(\s*0x([0-9A-Fa-f]+)\s*\)", match =>
        {
            if (SysvarName(match.Groups[2].Value, out string name))
            {
                changed = true;
                return match.Groups[1].Value + "(" + name + ")";
            }

            return match.Value;
        });

        result = Regex.Replace(result, @"\blea\(\s*0x([0-9A-Fa-f]+)\s*,", match =>
        {
            if (SysvarName(match.Groups[1].Value, out string name))
            {
                changed = true;
                return "lea(" + name + ",";
            }

            return match.Value;
        });

        result = Regex.Replace(result, @"(\*\(\s*u(?:8|16|32)\s*\*\s*\)\s*)0x([0-9A-Fa-f]+)\b", match =>
        {
            if (SysvarName(match.Groups[2].Value, out string name))
            {
                changed = true;
                return match.Groups[1].Value + name;
            }

            return match.Value;
        });

        rewritten = result;
        return changed;
    }

    static bool SysvarName(string hex, out string name)
    {
        if (uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value) &&
            (EmutosSourceNames.TrySysvar(value, out string found) || EmutosSourceNames.TryLineAVar(value, out found)))
        {
            name = found;
            return true;
        }

        name = string.Empty;
        return false;
    }

    sealed record V2StatementChoice(bool Ok, string Text, int Tier, int Covered, SugarEntry? Sugar);

    static readonly Regex V2RegisterMention = new(@"\bd([0-7])([bwl])?\b", RegexOptions.Compiled);

    /// <summary>The listing mnemonic's own width: its size suffix, <c>moveq</c> long, <c>dbcc</c>/<c>swap</c> word.</summary>
    static int? V2ListingWidth(Instruction instruction)
    {
        Match match = Regex.Match(instruction.Text, @"^([a-z_0-9]+)(?:\.([bwl]))?");
        if (!match.Success)
        {
            return null;
        }

        if (match.Groups[2].Success)
        {
            return match.Groups[2].Value switch { "b" => 1, "w" => 2, _ => 4 };
        }

        string mnemonic = match.Groups[1].Value;
        if (mnemonic == "moveq")
        {
            return 4;
        }

        return mnemonic.StartsWith("db", StringComparison.Ordinal) || mnemonic == "swap" ? 2 : null;
    }

    /// <summary>Spell every declared register alias in a rendered statement text by its local name (#595).</summary>
    static string RewriteRegisterAliases(string text, Dictionary<int, (string Name, int Width)> registerNames)
    {
        if (registerNames.Count == 0)
        {
            return text;
        }

        return V2RegisterMention.Replace(text, match =>
        {
            int register = match.Groups[1].Value[0] - '0';
            if (!registerNames.TryGetValue(register, out (string Name, int Width) named))
            {
                return match.Value;
            }

            if (match.Groups[2].Success)
            {
                int width = match.Groups[2].Value switch { "b" => 1, "w" => 2, _ => 4 };
                if (width != named.Width)
                {
                    return match.Value;
                }
            }

            return named.Name;
        });
    }

    /// <summary>Whether a rendered statement still spells a declared register by its raw alias.</summary>
    static bool HasRawRegisterMention(string text, Dictionary<int, (string Name, int Width)> registerNames)
    {
        if (registerNames.Count == 0)
        {
            return false;
        }

        foreach (Match match in V2RegisterMention.Matches(text))
        {
            if (registerNames.ContainsKey(match.Groups[1].Value[0] - '0'))
            {
                return true;
            }
        }

        return false;
    }

    static bool LowerSpanMatchesV2(RStmt statement, List<Instruction> run, int index, int count, LowerEnv env)
    {
        try
        {
            var outcome = new LowerOutcome();
            Lowerer.LowerInto(statement, env, outcome);
            int expected = 0;
            for (int k = 0; k < count; k++)
            {
                expected += run[index + k].Words.Length;
            }

            if (outcome.Words.Count != expected)
            {
                return false;
            }

            int at = 0;
            for (int k = 0; k < count; k++)
            {
                foreach (ushort word in run[index + k].Words)
                {
                    if (outcome.Words[at] != word)
                    {
                        return false;
                    }

                    at++;
                }
            }

            return true;
        }
        catch (ReverseCException)
        {
            return false;
        }
    }

    static bool LowerMatchesV2(RStmt statement, Instruction instruction, LowerEnv env)
    {
        try
        {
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
}
