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

    /// <summary>The declared width (bytes) of each constant: an enumerator's underlying width or a typed const.</summary>
    public Dictionary<string, int> ConstWidths { get; set; } = new();

    public Dictionary<string, int> StructSizes { get; set; } = new();
    public Dictionary<string, RStruct> Structs { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The function's current bindings (parameters and the local declarations seen so far).</summary>
    public Dictionary<string, Binding> Bindings { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The unit's typed global variables (placed data declarations); each function's scope starts from these.</summary>
    public Dictionary<string, Binding> GlobalBindings { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The frame an <c>enter_frame(An, d)</c> established, for the stack-slot check (-1: no frame).</summary>
    public int FrameRegister { get; set; } = -1;
    public int FrameDisplacement { get; set; }

    /// <summary>
    /// The running stack-pointer offset from the function entry (0 at entry, negative after pushes),
    /// and whether it is known at this line. An <c>@ sp ± k</c> slot is entry-relative (#604): at a
    /// line where sp has moved by <see cref="StackDelta"/>, a slot declared at offset k is the
    /// <c>(k - StackDelta, sp)</c> operand. An instruction whose sp effect is not statically known
    /// (a computed stack adjustment, an <c>unlk</c>) makes the offset unknown for the rest of the
    /// body, and a use of an sp-relative slot there is a named refusal.
    /// </summary>
    public int StackDelta { get; set; }
    public bool StackDeltaKnown { get; set; } = true;

    /// <summary>Labels, functions and placed data names to addresses; a null answer is an unknown name.</summary>
    public Func<string, uint?> Symbols { get; set; } = _ => null;

    /// <summary>Whether a name is a declared symbol (data, function, global label) — strict even in pass 1.</summary>
    public Func<string, bool>? IsKnownName { get; set; }

    public LowerEnv Clone() => new()
    {
        Address = Address,
        LoadBase = LoadBase,
        ImageStart = ImageStart,
        RelocationSlots = new HashSet<uint>(RelocationSlots),
        File = File,
        Line = Line,
        Symbols = Symbols,
        IsKnownName = IsKnownName,
        Consts = new Dictionary<string, long>(Consts),
        ConstWidths = new Dictionary<string, int>(ConstWidths),
        StructSizes = new Dictionary<string, int>(StructSizes),
        Structs = new Dictionary<string, RStruct>(Structs, StringComparer.Ordinal),
        Bindings = new Dictionary<string, Binding>(Bindings, StringComparer.Ordinal),
        GlobalBindings = new Dictionary<string, Binding>(GlobalBindings, StringComparer.Ordinal),
        FrameRegister = FrameRegister,
        FrameDisplacement = FrameDisplacement,
        StackDelta = StackDelta,
        StackDeltaKnown = StackDeltaKnown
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
    // v2 function scope: parameters, locals and the frame check (design §5.5.3–§5.5.6)
    // =========================================================================================

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    static void FailAt(LowerEnv env, int line, string message)
    {
        throw new ReverseCException("compile", env.File, line, message);
    }

    static string RegisterNameOf(int register) => register == 7 ? "sp" : "a" + register.ToString(CultureInfo.InvariantCulture);

    static string LocationText(RPlacement place) => place.Kind switch
    {
        RPlacementKind.Absolute => "0x" + place.Address.ToString("X8", CultureInfo.InvariantCulture),
        RPlacementKind.DataRegister => "d" + place.Register.ToString(CultureInfo.InvariantCulture),
        RPlacementKind.AddressRegister => RegisterNameOf(place.Register),
        RPlacementKind.StackSlot => RegisterNameOf(place.Register) + (place.Offset >= 0 ? " + " : " - ") +
                                    Math.Abs(place.Offset).ToString(CultureInfo.InvariantCulture),
        RPlacementKind.Flag => "sr." + (place.Flag ?? "flag"),
        _ => "?"
    };

    static bool SameLocation(RPlacement a, RPlacement b)
    {
        if (a.Kind != b.Kind)
        {
            return false;
        }

        return a.Kind switch
        {
            RPlacementKind.Absolute => a.Address == b.Address,
            RPlacementKind.DataRegister => a.Register == b.Register,
            RPlacementKind.AddressRegister => a.Register == b.Register,
            RPlacementKind.StackSlot => a.Register == b.Register && a.Offset == b.Offset,
            RPlacementKind.Flag => a.Flag == b.Flag,
            _ => false
        };
    }

    static Binding MakeBinding(string name, ReverseCType type, RPlacement place, int arrayLength, bool isUntil,
        int line, bool isParameter, string mode, LowerEnv env, bool isGlobal = false)
    {
        int elementBytes = TypeBytes(type, env);
        if (type.Kind == ReverseCTypeKind.Void)
        {
            FailAt(env, line, $"'{name}' cannot be void");
        }

        if (elementBytes is not (1 or 2 or 4))
        {
            if (place.Kind is RPlacementKind.DataRegister or RPlacementKind.AddressRegister)
            {
                FailAt(env, line, $"'{name}' is '{type.Render()}' ({elementBytes} bytes); a register holds 1, 2 or 4 bytes");
            }

            if (elementBytes <= 0)
            {
                FailAt(env, line, $"'{name}' has no size ('{type.Render()}')");
            }
        }

        bool isArray = arrayLength > 0 || isUntil;
        int total = isArray ? elementBytes * Math.Max(1, arrayLength) : elementBytes;

        switch (place.Kind)
        {
            case RPlacementKind.DataRegister:
                if (isArray)
                {
                    FailAt(env, line, $"a register placement cannot be an array ('{name}')");
                }

                if (type.Kind == ReverseCTypeKind.Struct || type.Kind == ReverseCTypeKind.Enum)
                {
                    if (type.Kind == ReverseCTypeKind.Struct)
                    {
                        FailAt(env, line, $"a struct cannot live in a data register ('{name}')");
                    }
                }

                if (elementBytes is not (1 or 2 or 4))
                {
                    FailAt(env, line, $"'{name}' is {elementBytes} bytes; a data register holds 1, 2 or 4 bytes");
                }

                if (place.RegisterAliasSize > 0 && place.RegisterAliasSize != elementBytes)
                {
                    FailAt(env, line,
                        $"the placement alias is {place.RegisterAliasSize} byte(s), '{name}' is {elementBytes} byte(s) ({type.Render()})");
                }

                break;

            case RPlacementKind.AddressRegister:
                if (isArray)
                {
                    FailAt(env, line, $"a register placement cannot be an array ('{name}')");
                }

                if (elementBytes != 4)
                {
                    FailAt(env, line, "an address register holds an address; declare a pointer or u32");
                }

                break;

            case RPlacementKind.StackSlot:
            {
                long low = place.Offset;
                long high = low + total;
                if (place.Offset < 0)
                {
                    if (env.FrameRegister != place.Register)
                    {
                        FailAt(env, line,
                            $"stack slot {LocationText(place)} of '{name}' is below the frame pointer but the function has no enter_frame({RegisterNameOf(place.Register)}, …) frame");
                    }

                    if (low < env.FrameDisplacement || high > 0)
                    {
                        FailAt(env, line,
                            $"stack slot {LocationText(place)} of '{name}' ({total} byte(s)) is outside the frame " +
                            $"{RegisterNameOf(env.FrameRegister)} {env.FrameDisplacement}..0");
                    }
                }
                else if (place.Register == 7 && place.Offset < 4)
                {
                    FailAt(env, line,
                        $"stack slot {LocationText(place)} of '{name}' overlaps the return address frame; an sp-relative slot is an argument at sp + 4 or above (entry-relative)");
                }

                break;
            }

            case RPlacementKind.Flag:
                if (!isParameter)
                {
                    FailAt(env, line, $"flag '{name}' is only a function parameter (out bool {name} @ sr.<bit>)");
                }

                if (type.Kind != ReverseCTypeKind.Bool)
                {
                    FailAt(env, line, $"a flag output is bool, '{name}' is '{type.Render()}'");
                }

                if (place.Flag is not ("c" or "v" or "z" or "n" or "x"))
                {
                    FailAt(env, line, $"flag '{place.Flag}' does not exist: the flags are sr.c, sr.v, sr.z, sr.n, sr.x");
                }

                if (isArray)
                {
                    FailAt(env, line, $"a flag output cannot be an array ('{name}')");
                }

                elementBytes = 1;
                break;
        }

        return new Binding
        {
            Name = name,
            Type = type,
            Place = place,
            IsArray = isArray,
            ArrayCount = arrayLength,
            ElementBytes = elementBytes,
            Signed = type.Signed,
            IsParameter = isParameter,
            IsGlobal = isGlobal,
            Mode = mode,
            Line = line
        };
    }

    /// <summary>Register a top-level placed declaration as a typed global variable (parameters and locals shadow it).</summary>
    public static void DeclareGlobal(RDataDecl declaration, LowerEnv env)
    {
        if (declaration.Place is null || declaration.Place.Kind != RPlacementKind.Absolute)
        {
            return;
        }

        Binding binding = MakeBinding(declaration.Name, declaration.Type, declaration.Place, declaration.ArrayLength,
            declaration.IsUntil, declaration.Line, isParameter: false, mode: "global", env, isGlobal: true);
        env.GlobalBindings[binding.Name] = binding;
    }

    /// <summary>A function-local declaration in the statement stream: validates and binds it, emits nothing.</summary>
    public static void DeclareLocal(RDataDecl declaration, LowerEnv env)
    {
        if (declaration.Place is null)
        {
            FailAt(env, declaration.Line, $"local declaration '{declaration.Name}' needs a placement");
        }

        if (declaration.IsUntil)
        {
            FailAt(env, declaration.Line, "a local array needs an explicit count ([until …] reads the image)");
        }

        int line = declaration.Line;
        Binding binding = MakeBinding(declaration.Name, declaration.Type, declaration.Place!, declaration.ArrayLength,
            declaration.IsUntil, line, isParameter: false, mode: "local", env);
        if (binding.Place.Kind == RPlacementKind.Flag)
        {
            FailAt(env, line, $"flag '{binding.Name}' is only a function parameter (out bool {binding.Name} @ sr.<bit>)");
        }

        ValidateByteView(binding, env);

        if (env.Bindings.TryGetValue(binding.Name, out Binding? sameName))
        {
            if (sameName.IsParameter)
            {
                FailAt(env, line, $"'{binding.Name}' is already a parameter");
            }

            env.Bindings.Remove(binding.Name);
        }

        foreach (Binding existing in env.Bindings.Values.ToList())
        {
            if (!SameLocation(existing.Place, binding.Place) || existing.IsGlobal)
            {
                continue;
            }

            if (existing.IsParameter)
            {
                FailAt(env, line,
                    $"two bindings of one location: parameter '{existing.Name}' and local '{binding.Name}' both use {LocationText(binding.Place)}");
            }

            bool registerAlias = binding.Place.Kind is RPlacementKind.DataRegister or RPlacementKind.AddressRegister;
            if (!registerAlias)
            {
                FailAt(env, line,
                    $"two bindings of one location: '{existing.Name}' and '{binding.Name}' both use {LocationText(binding.Place)}");
            }

            // A register alias declared again replaces the previous alias for all following lines.
            env.Bindings.Remove(existing.Name);
        }

        env.Bindings[binding.Name] = binding;
    }

    /// <summary>The bytes a stack parameter occupies: a 1-byte parameter is passed in a 2-byte promoted slot.</summary>
    static int ParameterSlotBytes(Binding parameter) => parameter.ElementBytes == 1 ? 2 : parameter.ElementBytes;

    /// <summary>
    /// A local named <c>&lt;param&gt;_b&lt;k&gt;</c> is a byte view of the parameter <c>param</c>
    /// and must sit k bytes into that parameter's slot, fitting inside it; the same name outside the
    /// parameter's bytes is refused (§5.5.3). A local with any other name may still reuse the
    /// parameter area (the tail-call slot of #614).
    /// </summary>
    static void ValidateByteView(Binding binding, LowerEnv env)
    {
        if (binding.IsParameter || binding.Place.Kind != RPlacementKind.StackSlot)
        {
            return;
        }

        int marker = binding.Name.LastIndexOf("_b", StringComparison.Ordinal);
        if (marker <= 0 ||
            !int.TryParse(binding.Name[(marker + 2)..], NumberStyles.None, CultureInfo.InvariantCulture, out int ordinal) ||
            !env.Bindings.TryGetValue(binding.Name[..marker], out Binding? named) || !named.IsParameter ||
            named.Place.Kind != RPlacementKind.StackSlot)
        {
            return;
        }

        int bytes = ParameterSlotBytes(named);
        int total = binding.ElementBytes * Math.Max(1, binding.IsArray ? binding.ArrayCount : 1);
        if (named.Place.Register != binding.Place.Register || ordinal <= 0 ||
            binding.Place.Offset != named.Place.Offset + ordinal ||
            binding.Place.Offset + total > named.Place.Offset + bytes)
        {
            FailAt(env, binding.Line,
                $"'{binding.Name}' is a byte view of parameter '{named.Name}' but does not fit its bytes ({LocationText(named.Place)} + {bytes})");
        }
    }

    static IEnumerable<RStmt> FlattenStatements(ImmutableArray<RStmt> statements)
    {
        if (statements.IsDefaultOrEmpty)
        {
            yield break;
        }

        foreach (RStmt statement in statements)
        {
            if (statement is RBlock block)
            {
                foreach (RStmt inner in FlattenStatements(block.Statements))
                {
                    yield return inner;
                }
            }
            else
            {
                yield return statement;
            }
        }
    }

    static bool NameResolvable(string name, LowerEnv env)
    {
        if (env.IsKnownName is not null)
        {
            if (env.IsKnownName(name))
            {
                return true;
            }
        }
        else if (env.Symbols(name) is not null)
        {
            return true;
        }

        return env.Consts.ContainsKey(name) || env.StructSizes.ContainsKey(name) ||
               MachineObjects.TryParseRegister(name, out _, out _, out _, out _);
    }

    /// <summary>Reset the function's binding scope: parameters bound, frame pre-scanned, uses and result checked.</summary>
    public static void BindFunctionScope(RFunction function, LowerEnv env)
    {
        env.Bindings.Clear();
        foreach (KeyValuePair<string, Binding> global in env.GlobalBindings)
        {
            env.Bindings[global.Key] = global.Value;
        }

        env.FrameRegister = -1;
        env.FrameDisplacement = 0;
        env.StackDelta = 0;
        env.StackDeltaKnown = true;

        foreach (RStmt statement in FlattenStatements(function.Body))
        {
            if (statement is RCallStmt { Name: "enter_frame" } call && call.Args.Length == 2 &&
                call.Args[0] is RIdent frameIdent)
            {
                int reg = -1;
                if (AnRegister(frameIdent.Name, out int rawRegister))
                {
                    reg = rawRegister;
                }

                if (reg >= 0 && TryEvalValue(call.Args[1], env, false, out long displacement))
                {
                    env.FrameRegister = reg;
                    env.FrameDisplacement = (int)displacement;
                    break;
                }
            }
        }

        foreach (RParam parameter in function.Params.IsDefault ? ImmutableArray<RParam>.Empty : function.Params)
        {
            Binding binding = MakeBinding(parameter.Name, parameter.Type, parameter.Place, 0, false, parameter.Line,
                isParameter: true, parameter.Mode, env);
            if (parameter.Type.Kind == ReverseCTypeKind.Void)
            {
                FailAt(env, parameter.Line, $"parameter '{parameter.Name}' cannot be void");
            }

            foreach (Binding existing in env.Bindings.Values)
            {
                if (existing.IsGlobal)
                {
                    continue;
                }

                if (existing.Name == binding.Name)
                {
                    FailAt(env, parameter.Line, $"parameter '{parameter.Name}' is declared twice");
                }

                if (SameLocation(existing.Place, binding.Place))
                {
                    FailAt(env, parameter.Line,
                        $"two bindings of one location: '{existing.Name}' and '{parameter.Name}' both use {LocationText(binding.Place)}");
                }
            }

            env.Bindings[binding.Name] = binding;
        }

        if (function.Tbd)
        {
            return;
        }

        if (function.ResultType is not null && function.ResultType.Kind != ReverseCTypeKind.Void)
        {
            int resultBytes = TypeBytes(function.ResultType, env);
            if (resultBytes is not (1 or 2 or 4))
            {
                FailAt(env, function.Line,
                    $"the result type '{function.ResultType.Render()}' is {resultBytes} bytes; the result is in d0 (1, 2 or 4 bytes)");
            }
        }

        foreach (string name in function.Uses.IsDefault ? ImmutableArray<string>.Empty : function.Uses)
        {
            if (!NameResolvable(name, env))
            {
                FailAt(env, function.Line, $"uses names unknown symbol '{name}'");
            }
        }
    }

    // =========================================================================================
    // v2 statement spellings: enter_frame, leave_frame, push, pop, dbranch (design §5.5.4–§5.5.5)
    // =========================================================================================

    static int ResolveAddressRegister(RExpr expr, LowerEnv env, string name)
    {
        if (expr is RIdent ident)
        {
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding) &&
                binding.Place.Kind == RPlacementKind.AddressRegister)
            {
                return binding.Place.Register;
            }

            if (AnRegister(ident.Name, out int register))
            {
                return register;
            }
        }

        Fail(env, $"{name} needs an address register (a0..a6 or sp)");
        return 0;
    }

    static void LowerV2Call(string name, ImmutableArray<RExpr> args, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        switch (name)
        {
            case "enter_frame":
            {
                Need(args, 2, name, env);
                int an = ResolveAddressRegister(args[0], env, name);
                int displacement = ConstArgument(args[1], env, name);
                if (displacement < short.MinValue || displacement > short.MaxValue)
                {
                    Fail(env, $"link displacement {displacement} is outside -32768..32767");
                }

                Emit(outcome, Instr(M68000.Family.Link, 2, address,
                    new Operand(OperandKind.AddressRegister, Register: an, Displacement: (short)displacement)), env);
                return;
            }

            case "leave_frame":
            {
                Need(args, 1, name, env);
                int an = ResolveAddressRegister(args[0], env, name);
                Emit(outcome, Instr(M68000.Family.Unlk, 2, address, new Operand(OperandKind.AddressRegister, Register: an)), env);
                return;
            }

            case "push":
            {
                Need(args, 1, name, env);
                int width = WidthOf(args[0], env);
                if (width == 0)
                {
                    Fail(env, "push's operand has no width: declare it or write d0w");
                }

                if (width is not (1 or 2 or 4))
                {
                    Fail(env, $"push's operand is {width} bytes — not a byte, word or long");
                }

                int s = SizeCodeOfBytes(width);
                Resolved source = ResolveOperand(args[0], s, s, env, 1);
                if (source.Operand.Kind == OperandKind.AddressRegister && s == 0)
                {
                    Fail(env, "move.b cannot read an address register");
                }

                if (!source.Register && !source.Memory && source.Operand.Kind != OperandKind.Immediate)
                {
                    Fail(env, "push's operand is a register, a memory lvalue or a constant");
                }

                Emit(outcome, Instr(M68000.Family.Move, s, address, source.Operand,
                    new Operand(OperandKind.PreDecrement, Register: 7)), env);
                return;
            }

            case "pop":
            {
                Need(args, 1, name, env);
                Target target = ClassifyTarget(args[0], env, 1);
                if (target.IsAddrReg)
                {
                    Emit(outcome, Instr(M68000.Family.Movea, 2, address,
                        new Operand(OperandKind.PostIncrement, Register: 7), target.Operand), env);
                    return;
                }

                if (target.Bytes <= 0)
                {
                    Fail(env, "pop's target has no width");
                }

                int s = target.SizeCode >= 0 ? target.SizeCode : SizeCodeOfBytes(target.Bytes);
                Emit(outcome, Instr(M68000.Family.Move, s, address,
                    new Operand(OperandKind.PostIncrement, Register: 7), target.Operand), env);
                return;
            }

            case "dbranch":
            {
                Need(args, 3, name, env);
                (int register, int sizeCode) = DataRegisterArgument(args[0], env, name);
                if (sizeCode != 1)
                {
                    Fail(env, "dbranch's counter is a 16-bit register alias (d0w or a declared word variable)");
                }

                int condition = ConditionOf(args[1], env);
                uint target = TargetAddress(args[2], env);
                var instruction = new Instruction
                {
                    Address = address,
                    Family = M68000.Family.Dbcc,
                    Size = 1,
                    Condition = condition,
                    BranchWord = true,
                    Target = target,
                    Operands = ImmutableArray.Create(new Operand(OperandKind.DataRegister, Register: register))
                };
                Emit(outcome, instruction, env);
                return;
            }
        }

        Fail(env, $"unknown v2 call '{name}'");
    }

    // =========================================================================================
    // dispatch
    // =========================================================================================

    // =========================================================================================
    // the stack-pointer offset (#604): framework-less functions name their arguments off sp
    // =========================================================================================

    static int StackOperandBytes(int sizeCode) => sizeCode switch { 2 => 4, _ => 2 };

    static int PopCount16(int mask)
    {
        int count = 0;
        for (int bit = 0; bit < 16; bit++)
        {
            if ((mask & (1 << bit)) != 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// The net change (bytes) one instruction makes to sp, or null when it cannot be known statically
    /// (a computed adjustment, a load into an address register, an <c>unlk</c>). A call, trap, branch
    /// or return is 0 at a statement boundary: the callee restores its own frame before returning.
    /// </summary>
    public static int? StackDeltaChange(Instruction instruction)
    {
        switch (instruction.Family)
        {
            case M68000.Family.Link:
                return -4;
            case M68000.Family.Pea:
                return -4;
            case M68000.Family.Unlk:
            case M68000.Family.Rte:
                return null;
            case M68000.Family.MoveToSr:
            case M68000.Family.MoveFromSr:
            case M68000.Family.MoveToCcr:
            case M68000.Family.MoveUsp:
            case M68000.Family.Trap:
            case M68000.Family.Trapv:
            case M68000.Family.Chk:
            case M68000.Family.Rts:
            case M68000.Family.Rtr:
            case M68000.Family.Jmp:
            case M68000.Family.Jsr:
            case M68000.Family.Bsr:
            case M68000.Family.Bcc:
            case M68000.Family.Bra:
            case M68000.Family.Dbcc:
            case M68000.Family.Stop:
            case M68000.Family.Nop:
            case M68000.Family.Reset:
            case M68000.Family.Illegal:
                return 0;
            case M68000.Family.Movem:
            {
                if (instruction.Operands.Length != 1)
                {
                    return null;
                }

                Operand ea = instruction.Operands[0];
                int bytes = instruction.Size == 2 ? 4 : 2;
                int count = PopCount16(instruction.RegisterMask);
                if (instruction.MovemToRegs)
                {
                    if (ea.Register != 7)
                    {
                        return 0;
                    }

                    if (ea.Kind == OperandKind.PostIncrement)
                    {
                        // a7 in the list loads the stack pointer from the stack: the offset is lost.
                        return (instruction.RegisterMask & 0x8000) != 0 ? null : count * bytes;
                    }

                    return 0;
                }

                if (ea.Register != 7)
                {
                    return 0;
                }

                if (ea.Kind == OperandKind.PreDecrement)
                {
                    return -(count * bytes);
                }

                if (ea.Kind == OperandKind.PostIncrement)
                {
                    return count * bytes;
                }

                return 0;
            }
        }

        int stackBytes = StackOperandBytes(instruction.Size);
        int delta = 0;
        bool writesRegister = false;
        foreach (Operand operand in instruction.Operands)
        {
            if (operand.Kind == OperandKind.PreDecrement && operand.Register == 7)
            {
                delta -= stackBytes;
            }
            else if (operand.Kind == OperandKind.PostIncrement && operand.Register == 7)
            {
                delta += stackBytes;
            }
            else if (operand.Kind == OperandKind.AddressRegister && operand.Register == 7)
            {
                writesRegister = true;
            }
        }

        if (!writesRegister)
        {
            return delta;
        }

        Operand destination = instruction.Operands.Length > 0 ? instruction.Operands[^1] : null!;
        switch (instruction.Family)
        {
            case M68000.Family.Addq:
            case M68000.Family.Subq:
            case M68000.Family.Addi:
            case M68000.Family.Subi:
            {
                if (destination is null || destination.Kind != OperandKind.AddressRegister || destination.Register != 7 ||
                    instruction.Operands.Length < 2 || instruction.Operands[0].Kind != OperandKind.Immediate)
                {
                    return null;
                }

                long value = instruction.Size == 1 ? (short)(instruction.Operands[0].Value & 0xFFFF) : instruction.Operands[0].Value;
                bool subtract = instruction.Family is M68000.Family.Subq or M68000.Family.Subi;
                return delta + (int)(subtract ? -value : value);
            }

            case M68000.Family.Lea:
            {
                if (destination is null || destination.Kind != OperandKind.AddressRegister || destination.Register != 7 ||
                    instruction.Operands.Length < 2)
                {
                    return null;
                }

                Operand source = instruction.Operands[0];
                if (source.Kind == OperandKind.Displacement && source.Register == 7)
                {
                    return delta + source.Displacement;
                }

                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Advance <see cref="LowerEnv.StackDelta"/> over one lowered statement's words (decoded back with
    /// the one decoder); an unknown change leaves the offset unknown for the following lines.
    /// </summary>
    public static void AdvanceStackDelta(LowerEnv env, IReadOnlyList<ushort> words, uint address)
    {
        if (!env.StackDeltaKnown || words.Count == 0)
        {
            return;
        }

        byte[] bytes = new byte[words.Count * 2];
        for (int i = 0; i < words.Count; i++)
        {
            bytes[i * 2] = (byte)(words[i] >> 8);
            bytes[i * 2 + 1] = (byte)words[i];
        }

        uint pc = address;
        int at = 0;
        while (at < words.Count)
        {
            Instruction? instruction = InstructionReader.Read(bytes, address, pc);
            if (instruction is null || instruction.Words.Length == 0)
            {
                env.StackDeltaKnown = false;
                return;
            }

            int? change = StackDeltaChange(instruction);
            if (change is null)
            {
                env.StackDeltaKnown = false;
                return;
            }

            env.StackDelta += change.Value;
            at += instruction.Words.Length;
            pc += (uint)instruction.Length;
        }
    }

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
                if (call.Name is "enter_frame" or "leave_frame" or "push" or "pop" or "dbranch")
                {
                    LowerV2Call(call.Name, call.Args, env, outcome);
                }
                else if (SugarRegistry.TryFind(call.Name, out SugarEntry sugar))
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
            case RLocalDecl local:
                DeclareLocal(local.Declaration, env);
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
                    AdvanceStackDelta(sub, part.Words, pc);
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
                                    int AliasSizeCode, bool Signed = false);

    /// <summary>A resolved memory lvalue: its operand, type and the field it names (for width errors).</summary>
    internal sealed record MemRef(Operand Operand, ReverseCType Type, int Bytes, bool Signed, string Name,
                                  bool IsField, string? StructName);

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

                if (env.Bindings.TryGetValue(ident.Name, out Binding? bound))
                {
                    if (allowSymbols && bound.Place.Kind == RPlacementKind.Absolute)
                    {
                        value = bound.Place.Address;
                        return true;
                    }

                    // A register or stack variable is neither a constant nor a symbol: never ask
                    // env.Symbols for it (the compiler's resolver throws on an unknown name).
                    return false;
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
            case RCast cast:
                return TryEvalValue(cast.Value, env, allowSymbols, out value);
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

    // =========================================================================================
    // v2 declarations, bindings and typed operands (design §5.5)
    // =========================================================================================

    static char SizeLetter(int bytes) => bytes switch { 1 => 'b', 2 => 'w', 4 => 'l', _ => '?' };

    static int LiteralWidthOf(RExpr expr, LowerEnv env) => expr switch
    {
        RNumber number => number.Width,
        RUnary { Op: '-' or '+' } unary => LiteralWidthOf(unary.Operand, env),
        RCast cast => TypeBytes(cast.Type, env),
        _ => 0
    };

    static bool IsTypedValue(RExpr expr, LowerEnv env)
    {
        if (LiteralWidthOf(expr, env) > 0)
        {
            return true;
        }

        return expr is RIdent ident && env.ConstWidths.ContainsKey(ident.Name);
    }

    static void CheckLiteralFits(RExpr expr, long value, int width, LowerEnv env)
    {
        if (width <= 0)
        {
            return;
        }

        long min = -(1L << (width * 8 - 1));
        long max = (1L << (width * 8)) - 1;
        if (value < min || value > max)
        {
            Fail(env, $"{value}{SizeLetter(width)} does not fit {width * 8} bits");
        }
    }

    /// <summary>
    /// An object that is not a scalar operand: an array or a struct. Its bare name in a value
    /// position names its own address (4 bytes), never a memory read — the memory lvalue is the
    /// indexed or dereferenced spelling.
    /// </summary>
    static bool IsAddressObject(Binding binding) => binding.IsArray || binding.ElementBytes is not (1 or 2 or 4);

    static int WidthOf(RExpr expr, LowerEnv env)
    {
        switch (expr)
        {
            case RNumber number:
                return number.Width;
            case RUnary { Op: '-' or '+' } unary:
                return WidthOf(unary.Operand, env);
            case RCast cast:
                return TypeBytes(cast.Type, env);
            case RIdent ident:
            {
                if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
                {
                    return IsAddressObject(binding) ? 4 : binding.ElementBytes;
                }

                if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out _, out int aliasSize, out _))
                {
                    if (kind == OperandKind.DataRegister)
                    {
                        return aliasSize >= 0 ? BytesOfSizeCode(aliasSize) : 0;
                    }

                    if (kind == OperandKind.AddressRegister)
                    {
                        return 4;
                    }

                    return 0;
                }

                if (MachineObjects.TryParseBareRegister(ident.Name, out _))
                {
                    return 0;
                }

                if (env.ConstWidths.TryGetValue(ident.Name, out int constWidth))
                {
                    return constWidth;
                }

                return 0;
            }
            case RDeref deref:
                return TypeBytes(deref.Type.Pointee!, env);
            case RMember member:
            {
                if (member.Base is RIdent { Name: "sr" })
                {
                    return 0;
                }

                (_, _, RField field) = FieldAccess(member, env);
                return field.ArrayLength > 0 ? 0 : TypeBytes(field.Type, env);
            }
            case RArrow arrow:
            {
                (_, _, RField field) = FieldAccess(arrow, env);
                return field.ArrayLength > 0 ? 0 : TypeBytes(field.Type, env);
            }
            case RIndex index:
                return TypeBytes(ArrayElementInfo(index, env, out _, out _), env);
            default:
                return 0;
        }
    }

    static void ResolveBindingLocation(Binding binding, LowerEnv env, out Operand operand, out bool memory,
                                       out bool register, out bool dataRegister, out bool addressRegister)
    {
        operand = null!;
        memory = register = dataRegister = addressRegister = false;
        RPlacement place = binding.Place;
        switch (place.Kind)
        {
            case RPlacementKind.Absolute:
                operand = ClassifyAbsolute(place.Address);
                memory = true;
                break;
            case RPlacementKind.StackSlot:
            {
                int displacement = place.Offset;
                if (place.Register == 7)
                {
                    if (!env.StackDeltaKnown)
                    {
                        Fail(env, $"'{binding.Name}' is an sp-relative slot but the stack pointer's offset from the function entry is not known at this line");
                    }

                    displacement = place.Offset - env.StackDelta;
                }

                operand = new Operand(OperandKind.Displacement, Register: place.Register, Displacement: (short)displacement);
                memory = true;
                break;
            }
            case RPlacementKind.DataRegister:
                operand = new Operand(OperandKind.DataRegister, Register: place.Register);
                register = dataRegister = true;
                break;
            case RPlacementKind.AddressRegister:
                operand = new Operand(OperandKind.AddressRegister, Register: place.Register);
                register = addressRegister = true;
                break;
            case RPlacementKind.Flag:
                Fail(env, $"'{binding.Name}' is a flag, not an operand");
                break;
        }
    }

    static ReverseCType FailType(LowerEnv env, RExpr expr)
    {
        Fail(env, "this expression has no declared type");
        return null!;
    }

    static RStruct StructDef(ReverseCType type, LowerEnv env)
    {
        if (type.Kind != ReverseCTypeKind.Struct)
        {
            Fail(env, $"a field access needs a struct, found '{type.Render()}'");
        }

        if (!env.Structs.TryGetValue(type.StructName!, out RStruct? structure))
        {
            throw new ReverseCException("compile", env.File, env.Line, $"unknown struct '{type.StructName}'");
        }

        return structure;
    }

    static RField FieldDef(RStruct structure, string field, LowerEnv env, out int offset)
    {
        offset = 0;
        foreach (RField candidate in structure.Fields)
        {
            if (candidate.Name == field)
            {
                return candidate;
            }

            offset += TypeBytes(candidate.Type, env) * Math.Max(1, candidate.ArrayLength);
        }

        Fail(env, $"field '{field}' is not in 'struct {structure.Name}'");
        return null!;
    }

    static (RStruct Structure, int Offset, RField Field) FieldAccess(RExpr expr, LowerEnv env)
    {
        if (expr is RMember member)
        {
            if (member.Base is RIdent { Name: "sr" })
            {
                Fail(env, $"sr.{member.Field} is not a struct field");
            }

            ReverseCType baseType = TypeOfExpr(member.Base, env) ?? FailType(env, member.Base);
            RStruct structure = StructDef(baseType, env);
            RField field = FieldDef(structure, member.Field, env, out int offset);
            return (structure, offset, field);
        }

        if (expr is RArrow arrow)
        {
            ReverseCType baseType = TypeOfExpr(arrow.Base, env) ?? FailType(env, arrow.Base);
            if (baseType.Kind != ReverseCTypeKind.Pointer || baseType.Pointee is null ||
                baseType.Pointee.Kind != ReverseCTypeKind.Struct)
            {
                Fail(env, $"'->' needs a pointer to a struct, found '{baseType.Render()}'");
            }

            RStruct structure = StructDef(baseType.Pointee, env);
            RField field = FieldDef(structure, arrow.Field, env, out int offset);
            return (structure, offset, field);
        }

        Fail(env, "not a field access");
        return default;
    }

    static ReverseCType? TypeOfExpr(RExpr expr, LowerEnv env)
    {
        switch (expr)
        {
            case RIdent ident:
                if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
                {
                    return binding.IsArray ? null : binding.Type;
                }

                if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out _, out _, out ReverseCType regType) &&
                    kind is OperandKind.DataRegister or OperandKind.AddressRegister)
                {
                    return regType;
                }

                return null;
            case RDeref deref:
                return deref.Type.Pointee;
            case RCast cast:
                return cast.Type;
            case RMember member:
            {
                if (member.Base is RIdent { Name: "sr" })
                {
                    return null;
                }

                ReverseCType? baseType = TypeOfExpr(member.Base, env);
                if (baseType is null || baseType.Kind != ReverseCTypeKind.Struct)
                {
                    return null;
                }

                RStruct structure = StructDef(baseType, env);
                return FieldDef(structure, member.Field, env, out _).Type;
            }
            case RArrow arrow:
            {
                ReverseCType? baseType = TypeOfExpr(arrow.Base, env);
                if (baseType is null || baseType.Kind != ReverseCTypeKind.Pointer || baseType.Pointee is null ||
                    baseType.Pointee.Kind != ReverseCTypeKind.Struct)
                {
                    return null;
                }

                RStruct structure = StructDef(baseType.Pointee, env);
                return FieldDef(structure, arrow.Field, env, out _).Type;
            }
            case RIndex index:
                return ArrayElementInfo(index, env, out _, out _);
            default:
                return null;
        }
    }

    static ReverseCType ArrayElementInfo(RIndex index, LowerEnv env, out int stride, out int count)
    {
        stride = 0;
        count = 0;
        RExpr b = index.Base;
        if (b is RIdent id && env.Bindings.TryGetValue(id.Name, out Binding? binding))
        {
            if (binding.IsArray)
            {
                stride = binding.ElementBytes;
                count = binding.ArrayCount;
                return binding.Type;
            }

            if (binding.Type.Kind == ReverseCTypeKind.Pointer)
            {
                stride = TypeBytes(binding.Type.Pointee!, env);
                return binding.Type.Pointee!;
            }

            Fail(env, $"'{id.Name}' is not an array or a pointer");
            return null!;
        }

        if (b is RMember or RArrow)
        {
            (_, _, RField field) = FieldAccess(b, env);
            if (field.ArrayLength > 0)
            {
                stride = TypeBytes(field.Type, env);
                count = field.ArrayLength;
                return field.Type;
            }

            if (field.Type.Kind == ReverseCTypeKind.Pointer)
            {
                stride = TypeBytes(field.Type.Pointee!, env);
                return field.Type.Pointee!;
            }

            Fail(env, "the indexed field is neither an array nor a pointer");
            return null!;
        }

        ReverseCType? baseType = TypeOfExpr(b, env);
        if (baseType is not null && baseType.Kind == ReverseCTypeKind.Pointer)
        {
            stride = TypeBytes(baseType.Pointee!, env);
            return baseType.Pointee!;
        }

        Fail(env, "an index needs an array or a pointer");
        return null!;
    }

    static Operand AddOffset(Operand operand, int offset, LowerEnv env)
    {
        switch (operand.Kind)
        {
            case OperandKind.AbsoluteShort:
            case OperandKind.AbsoluteLong:
                return ClassifyAbsolute(unchecked(operand.EffectiveAddress + (uint)offset));
            case OperandKind.Displacement:
            {
                long d = operand.Displacement + (long)offset;
                if (d < short.MinValue || d > short.MaxValue)
                {
                    Fail(env, $"the displacement {d} is outside -32768..32767");
                }

                return operand with { Displacement = (short)d };
            }
            case OperandKind.AddressIndirect:
            {
                if (offset == 0)
                {
                    return operand;
                }

                if (offset < short.MinValue || offset > short.MaxValue)
                {
                    Fail(env, $"the displacement {offset} is outside -32768..32767");
                }

                return new Operand(OperandKind.Displacement, Register: operand.Register, Displacement: (short)offset);
            }
            case OperandKind.Indexed:
            {
                long d = operand.Displacement + (long)offset;
                if (d < sbyte.MinValue || d > sbyte.MaxValue)
                {
                    Fail(env, $"the indexed displacement {d} is outside -128..127");
                }

                return operand with { Displacement = (short)d };
            }
            case OperandKind.AddressRegister:
            {
                if (offset == 0)
                {
                    return new Operand(OperandKind.AddressIndirect, Register: operand.Register);
                }

                if (offset < short.MinValue || offset > short.MaxValue)
                {
                    Fail(env, $"the displacement {offset} is outside -32768..32767");
                }

                return new Operand(OperandKind.Displacement, Register: operand.Register, Displacement: (short)offset);
            }
            default:
                Fail(env, $"cannot add an offset to operand kind {operand.Kind}");
                return null!;
        }
    }

    static Operand ResolveStructBaseOperand(RExpr expr, LowerEnv env, int wordOffset)
    {
        if (expr is RIdent ident && env.Bindings.TryGetValue(ident.Name, out Binding? binding))
        {
            if (binding.Type.Kind != ReverseCTypeKind.Struct)
            {
                Fail(env, $"'{ident.Name}' is not a struct");
            }

            if (binding.Place.Kind is RPlacementKind.DataRegister or RPlacementKind.AddressRegister or RPlacementKind.Flag)
            {
                Fail(env, $"a struct cannot live in a register ('{ident.Name}')");
            }

            ResolveBindingLocation(binding, env, out Operand op, out _, out _, out _, out _);
            return op;
        }

        if (expr is RIndex indexElement)
        {
            // A placed struct array's element is a struct base: `entities[1].x` folds the element's
            // constant index into the absolute address before the field's offset is added.
            ReverseCType element = ArrayElementInfo(indexElement, env, out _, out _);
            if (element.Kind != ReverseCTypeKind.Struct)
            {
                Fail(env, $"'{element.Render()}' is not a struct");
            }

            return ResolveIndexedOperand(indexElement, env, wordOffset, out _, out _, out _);
        }

        if (expr is RMember or RArrow)
        {
            MemRef inner = ResolveMemoryAccess(expr, env, wordOffset);
            if (inner.Type.Kind != ReverseCTypeKind.Struct)
            {
                Fail(env, $"'{inner.Name}' is not a struct");
            }

            return inner.Operand;
        }

        Fail(env, "field access on a non-memory struct");
        return null!;
    }

    static Operand ResolvePointerRegister(RExpr expr, LowerEnv env)
    {
        if (expr is RIdent ident && env.Bindings.TryGetValue(ident.Name, out Binding? binding))
        {
            if (binding.Type.Kind != ReverseCTypeKind.Pointer)
            {
                Fail(env, $"'{ident.Name}' is not a pointer");
            }

            if (binding.Place.Kind == RPlacementKind.AddressRegister)
            {
                return new Operand(OperandKind.AddressRegister, Register: binding.Place.Register);
            }

            Fail(env, $"the pointer '{ident.Name}' is not held in an address register; '->' reads through a register");
        }

        if (expr is RMember or RArrow or RIndex)
        {
            Fail(env, "chained pointer access is two instructions; put the pointer in an address register first");
        }

        Fail(env, "'->' needs a pointer held in an address register");
        return null!;
    }

    static Operand ResolveFieldOperand(RExpr expr, LowerEnv env, int wordOffset, out RStruct structure,
                                       out ReverseCType fieldType, out int arrayLength)
    {
        (structure, int offset, RField field) = FieldAccess(expr, env);
        fieldType = field.Type;
        arrayLength = field.ArrayLength;
        Operand baseOperand = expr is RMember member
            ? ResolveStructBaseOperand(member.Base, env, wordOffset)
            : ResolvePointerRegister(((RArrow)expr).Base, env);
        return AddOffset(baseOperand, offset, env);
    }

    static (int Register, bool Address, bool IsLong) FailIndexWidth(Binding binding, LowerEnv env)
    {
        Fail(env, $"the index '{binding.Name}' is {binding.ElementBytes} byte(s); an index is word or long");
        return default;
    }

    static (int Register, bool Address, bool IsLong) ResolveIndexRegister(RExpr expr, LowerEnv env)
    {
        if (expr is RIdent id)
        {
            if (env.Bindings.TryGetValue(id.Name, out Binding? binding))
            {
                if (binding.Place.Kind == RPlacementKind.DataRegister)
                {
                    return binding.ElementBytes switch
                    {
                        2 => (binding.Place.Register, false, false),
                        4 => (binding.Place.Register, false, true),
                        _ => FailIndexWidth(binding, env)
                    };
                }

                if (binding.Place.Kind == RPlacementKind.AddressRegister)
                {
                    return (binding.Place.Register, true, true);
                }

                Fail(env, $"the index '{id.Name}' is not held in a register");
            }

            if (MachineObjects.TryParseIndex(id.Name, out int reg, out bool addr, out bool isLong))
            {
                return (reg, addr, isLong);
            }

            if (MachineObjects.TryParseBareRegister(id.Name, out int bare))
            {
                Fail(env, $"the index '{id.Name}' has no width; write d{bare}w or d{bare}l");
            }
        }

        Fail(env, "an index is a constant or a register (d0w/d0l or a word/long variable in a register)");
        return default;
    }

    static MemRef ResolveMemoryAccess(RExpr expr, LowerEnv env, int wordOffset)
    {
        if (expr is RDeref deref)
        {
            ReverseCType pointee = deref.Type.Pointee!;
            int derefBytes = TypeBytes(pointee, env);
            if (derefBytes is not (1 or 2 or 4))
            {
                Fail(env, $"operand type '{pointee.Render()}' is {derefBytes} bytes — not a byte, word or long");
            }

            Operand derefOperand = ResolveAddress(deref.Address, env, wordOffset);
            return new MemRef(derefOperand, pointee, derefBytes, pointee.Signed, "the dereference", false, null);
        }

        if (expr is RMember or RArrow)
        {
            Operand fieldOperand = ResolveFieldOperand(expr, env, wordOffset, out RStruct structure,
                out ReverseCType fieldType, out int arrayLength);
            string fieldName = expr is RMember m ? m.Field : ((RArrow)expr).Field;
            if (arrayLength > 0)
            {
                Fail(env, $"array field '{fieldName}' needs an index");
            }

            int bytes = TypeBytes(fieldType, env);
            if (bytes is not (1 or 2 or 4))
            {
                Fail(env, $"field '{fieldName}' of 'struct {structure.Name}' is {bytes} bytes — not a byte, word or long");
            }

            return new MemRef(fieldOperand, fieldType, bytes, fieldType.Signed, fieldName, true, structure.Name);
        }

        if (expr is RIndex index)
        {
            Operand elementOperand = ResolveIndexedOperand(index, env, wordOffset, out ReverseCType elementType,
                out _, out _);
            int elementBytes = TypeBytes(elementType, env);
            if (elementBytes is not (1 or 2 or 4))
            {
                Fail(env, $"element type '{elementType.Render()}' is {elementBytes} bytes — not a byte, word or long");
            }

            return new MemRef(elementOperand, elementType, elementBytes, elementType.Signed, "array element", false, null);
        }

        Fail(env, "not a memory operand");
        return null!;
    }

    /// <summary>The element operand of one indexed access: a constant index folds into the base address, a register index only for a byte array.</summary>
    static Operand ResolveIndexedOperand(RIndex index, LowerEnv env, int wordOffset, out ReverseCType elementType,
        out int stride, out int count)
    {
        {
            elementType = ArrayElementInfo(index, env, out stride, out count);
            RExpr b = index.Base;
            Operand baseOperand;
            if (b is RIdent id && env.Bindings.TryGetValue(id.Name, out Binding? binding))
            {
                if (binding.IsArray)
                {
                    ResolveBindingLocation(binding, env, out baseOperand, out bool memory, out _, out _, out _);
                    if (!memory)
                    {
                        Fail(env, $"the array binding '{id.Name}' must live in memory");
                    }
                }
                else if (binding.Type.Kind == ReverseCTypeKind.Pointer)
                {
                    if (binding.Place.Kind == RPlacementKind.AddressRegister)
                    {
                        baseOperand = new Operand(OperandKind.AddressRegister, Register: binding.Place.Register);
                    }
                    else
                    {
                        Fail(env, $"the pointer '{id.Name}' is not held in an address register; index a pointer in a register");
                        baseOperand = null!;
                    }
                }
                else
                {
                    Fail(env, $"'{id.Name}' is not an array or a pointer");
                    baseOperand = null!;
                }
            }
            else if (b is RMember or RArrow)
            {
                (_, _, RField field) = FieldAccess(b, env);
                if (field.ArrayLength > 0)
                {
                    baseOperand = ResolveFieldOperand(b, env, wordOffset, out _, out _, out _);
                }
                else
                {
                    Fail(env, "chained pointer access is two instructions; put the pointer in an address register first");
                    baseOperand = null!;
                }
            }
            else
            {
                Fail(env, "an index needs a named array or a pointer in an address register");
                baseOperand = null!;
            }

            Operand elementOperand;
            if (TryEvalValue(index.Index, env, false, out long indexValue))
            {
                if (indexValue < 0)
                {
                    Fail(env, $"index {indexValue} is negative");
                }

                if (count > 0 && indexValue >= count)
                {
                    Fail(env, $"index {indexValue} is outside the array (0..{count - 1})");
                }

                long offset = indexValue * stride;
                if (offset > int.MaxValue)
                {
                    Fail(env, "index offset is too large");
                }

                elementOperand = AddOffset(baseOperand, (int)offset, env);
            }
            else
            {
                if (stride != 1)
                {
                    Fail(env, "the 68000 has no scaled index; write *(u16*)(p + byte_index)");
                }

                (int indexReg, bool indexAddr, bool indexLong) = ResolveIndexRegister(index.Index, env);
                int baseReg;
                int baseDisp;
                switch (baseOperand.Kind)
                {
                    case OperandKind.AddressRegister:
                        baseReg = baseOperand.Register;
                        baseDisp = 0;
                        break;
                    case OperandKind.AddressIndirect:
                        baseReg = baseOperand.Register;
                        baseDisp = 0;
                        break;
                    case OperandKind.Displacement:
                        baseReg = baseOperand.Register;
                        baseDisp = baseOperand.Displacement;
                        break;
                    default:
                        Fail(env, "a global array indexed by a register needs a base address register; write *(u8*)(name + byte_index)");
                        baseReg = 0;
                        baseDisp = 0;
                        break;
                }

                if (baseDisp < sbyte.MinValue || baseDisp > sbyte.MaxValue)
                {
                    Fail(env, $"the indexed displacement {baseDisp} is outside -128..127");
                }

                elementOperand = new Operand(OperandKind.Indexed, Register: baseReg, Displacement: (short)baseDisp,
                    IndexRegister: indexReg, IndexAddress: indexAddr, IndexLong: indexLong);
            }

            return elementOperand;
        }
    }

    static void FailOperandWidth(LowerEnv env, MemRef reference, int sizeCode)
    {
        if (reference.IsField && reference.StructName is not null)
        {
            Fail(env, $"width mismatch: field '{reference.Name}' of 'struct {reference.StructName}' is {reference.Bytes} bytes, the statement is {SizeName(sizeCode)}");
        }

        Fail(env, $"width mismatch: {reference.Name} is {reference.Bytes} bytes ({reference.Type.Render()}), the statement is {SizeName(sizeCode)}");
    }

    static string ValueDisplayName(RExpr expr) => expr switch
    {
        RIdent ident => ident.Name,
        RNumber number => number.Value.ToString(CultureInfo.InvariantCulture),
        RUnary unary => unary.Op + ValueDisplayName(unary.Operand),
        RMember member => member.Field,
        RArrow arrow => arrow.Field,
        RDeref => "the dereference",
        _ => "the value"
    };

    static string ValueTypeText(RExpr expr, LowerEnv env)
    {
        if (expr is RIdent id && env.Bindings.TryGetValue(id.Name, out Binding? binding))
        {
            return binding.TypeText;
        }

        if (expr is RIdent ri && MachineObjects.TryParseRegister(ri.Name, out OperandKind kind, out _, out _, out ReverseCType regType) &&
            kind == OperandKind.DataRegister)
        {
            return regType.Render();
        }

        int width = WidthOf(expr, env);
        return width switch { 1 => "u8", 2 => "u16", 4 => "u32", _ => "untyped" };
    }

    static void FailTargetWidth(LowerEnv env, Target target, RExpr value, int valueWidth)
    {
        if (target.IsField && target.StructName is not null)
        {
            int statementSize = valueWidth > 0 ? valueWidth : target.Bytes;
            Fail(env, $"width mismatch: field '{target.Name}' of 'struct {target.StructName}' is {target.Bytes} bytes, the statement is {SizeName(SizeCodeOfBytes(statementSize))}");
        }

        if (value is RMember or RArrow)
        {
            (RStruct structure, int _, RField field) = FieldAccess(value, env);
            int fieldBytes = TypeBytes(field.Type, env);
            int statementBytes = target.Bytes > 0 ? target.Bytes : valueWidth;
            Fail(env, $"width mismatch: field '{field.Name}' of 'struct {structure.Name}' is {fieldBytes} bytes, the statement is {SizeName(SizeCodeOfBytes(statementBytes))}");
        }

        string valueName = ValueDisplayName(value);
        string valueType = ValueTypeText(value, env);
        int statement = target.Bytes > 0 ? target.Bytes : valueWidth;
        if (target.IsRawAlias && target.IsDataReg && target.Name.Length >= 2)
        {
            string bare = target.Name[..2];
            Fail(env, $"width mismatch: '{valueName}' is {valueWidth} bytes ({valueType}), '{bare}' is written {SizeName(SizeCodeOfBytes(statement))} ({target.Name}); write the statement at the value's width or cast the lvalue");
        }

        Fail(env, $"width mismatch: '{valueName}' is {valueWidth} bytes ({valueType}), '{target.Name}' is {target.Bytes} bytes ({target.TypeText})");
    }

    static bool IsRawAddressRegister(RExpr expr, LowerEnv env) =>
        expr is RIdent id && !env.Bindings.ContainsKey(id.Name) &&
        MachineObjects.TryParseRegister(id.Name, out OperandKind kind, out _, out _, out _) &&
        kind == OperandKind.AddressRegister;

    static bool IsRawDataAlias(RExpr expr, LowerEnv env) =>
        expr is RIdent id && !env.Bindings.ContainsKey(id.Name) &&
        MachineObjects.TryParseRegister(id.Name, out OperandKind kind, out _, out int aliasSize, out _) &&
        kind == OperandKind.DataRegister && aliasSize >= 0;

    static bool IsV2TypedSource(RExpr expr, LowerEnv env)
    {
        switch (expr)
        {
            case RIdent ident:
                return env.Bindings.ContainsKey(ident.Name) || env.ConstWidths.ContainsKey(ident.Name);
            case RNumber number:
                return number.Width > 0;
            case RUnary unary:
                return LiteralWidthOf(unary, env) > 0;
            case RMember or RArrow or RIndex or RCast:
                return true;
            default:
                return false;
        }
    }

    static int DetermineSize(Target target, int valueWidth, RExpr value, LowerEnv env)
    {
        bool targetHasWidth = target.Bytes > 0;
        if (targetHasWidth && valueWidth > 0)
        {
            if (target.Bytes != valueWidth)
            {
                if (IsRawAddressRegister(value, env) && valueWidth == 4 && target.SizeCode is 1 or 2)
                {
                    return target.SizeCode;
                }

                FailTargetWidth(env, target, value, valueWidth);
            }

            return target.SizeCode >= 0 ? target.SizeCode : SizeCodeOfBytes(target.Bytes);
        }

        if (targetHasWidth)
        {
            return target.SizeCode;
        }

        if (valueWidth > 0)
        {
            return SizeCodeOfBytes(valueWidth);
        }

        Fail(env, $"'d{target.Register}' has no width: declare it or write d{target.Register}w");
        return 2;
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
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
            {
                if (binding.IsArray || binding.Place.Kind == RPlacementKind.Absolute)
                {
                    if (binding.Place.Kind == RPlacementKind.Absolute)
                    {
                        return ClassifyAbsolute(binding.Place.Address);
                    }

                    Fail(env, $"array '{ident.Name}' must live in memory");
                }

                if (binding.Place.Kind == RPlacementKind.AddressRegister)
                {
                    return new Operand(OperandKind.AddressIndirect, Register: binding.Place.Register);
                }

                if (binding.Place.Kind == RPlacementKind.StackSlot)
                {
                    int displacement = binding.Place.Offset;
                    if (binding.Place.Register == 7)
                    {
                        if (!env.StackDeltaKnown)
                        {
                            Fail(env, $"'{ident.Name}' is an sp-relative slot but the stack pointer's offset from the function entry is not known at this line");
                        }

                        displacement = binding.Place.Offset - env.StackDelta;
                    }

                    return new Operand(OperandKind.Displacement, Register: binding.Place.Register,
                        Displacement: (short)displacement);
                }

                Fail(env, $"'{ident.Name}' is not an address expression");
            }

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

        // A placed struct field or array element names its own address: `lea(entities[1].type, a0)`
        // and `*(u8*)entities[1].home_x` (the byte view of a word field) both take the operand the
        // field or element resolves to.
        if (expr is RMember or RArrow)
        {
            return ResolveFieldOperand(expr, env, wordOffset, out _, out _, out _);
        }

        if (expr is RIndex indexExpr)
        {
            return ResolveIndexedOperand(indexExpr, env, wordOffset, out _, out _, out _);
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
            Operand? addressTerm = null;
            string? structBaseName = null;
            int structBaseSize = 0;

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

                    if (env.Bindings.TryGetValue(ti.Name, out Binding? termBinding))
                    {
                        if (termBinding.Place.Kind == RPlacementKind.AddressRegister)
                        {
                            if (s < 0 || baseReg >= 0)
                            {
                                Fail(env, "an address expression takes one base register, with a plus sign");
                            }

                            baseReg = termBinding.Place.Register;
                            if (termBinding.Type.Kind == ReverseCTypeKind.Pointer &&
                                termBinding.Type.Pointee is { Kind: ReverseCTypeKind.Struct } pointee &&
                                env.StructSizes.TryGetValue(pointee.StructName!, out int baseStructureSize))
                            {
                                structBaseName = pointee.StructName;
                                structBaseSize = baseStructureSize;
                            }

                            continue;
                        }

                        if (termBinding.Place.Kind == RPlacementKind.DataRegister && termBinding.ElementBytes is 2 or 4)
                        {
                            if (s < 0 || hasIndex)
                            {
                                Fail(env, "an address expression takes one index register, with a plus sign");
                            }

                            hasIndex = true;
                            indexReg = termBinding.Place.Register;
                            indexAddr = false;
                            indexLong = termBinding.ElementBytes == 4;
                            continue;
                        }

                        if (termBinding.Place.Kind == RPlacementKind.Absolute)
                        {
                            constant += s * (long)termBinding.Place.Address;
                            hasConstant = true;
                            continue;
                        }

                        Fail(env, $"unsupported term '{ti.Name}' in an address expression");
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

                // A struct field or array element is an address term of its own: resolve it through
                // the same top-level resolver an address uses (`entity_array[1].y` folds the
                // element's index and the field's offset), and fold the rest of the sum's constant
                // displacement into the operand it produces (`entity_array[1].y + 1`).
                if (t is RMember or RArrow or RIndex)
                {
                    if (s < 0 || addressTerm is not null)
                    {
                        Fail(env, "an address expression takes one field or element term, with a plus sign");
                    }

                    addressTerm = t is RMember or RArrow
                        ? ResolveFieldOperand(t, env, wordOffset, out _, out _, out _)
                        : ResolveIndexedOperand((RIndex)t, env, wordOffset, out _, out _, out _);
                    continue;
                }

                if (!TryEvalValue(t, env, true, out long termValue))
                {
                    Fail(env, "unsupported term in an address expression");
                }

                constant += s * termValue;
                hasConstant = true;
            }

            if (addressTerm is not null)
            {
                if (hasPc || hasIndex || baseReg >= 0)
                {
                    Fail(env, "a field or element address term takes only a constant displacement (no base register, index or pc)");
                }

                long fieldDisplacement = hasConstant ? constant : 0;
                if (fieldDisplacement < int.MinValue || fieldDisplacement > int.MaxValue)
                {
                    Fail(env, $"the field displacement {fieldDisplacement} is too large");
                }

                return AddOffset(addressTerm, (int)fieldDisplacement, env);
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
                if (structBaseName is not null && hasConstant && !hasIndex &&
                    (constant < 0 || constant >= structBaseSize))
                {
                    string rendered = constant < 0
                        ? "-0x" + (-constant).ToString("X", System.Globalization.CultureInfo.InvariantCulture)
                        : "+0x" + constant.ToString("X", System.Globalization.CultureInfo.InvariantCulture);
                    Fail(env, $"offset {rendered} of 'struct {structBaseName}' is outside the struct ({structBaseSize} bytes)");
                }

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

    /// <summary>
    /// A right-hand side that names a constant absolute address: a declared array or struct (a
    /// non-scalar object) at an absolute placement, a member or an element whose address folds to
    /// an absolute address (`entity_array[9].type`), or a declared label/symbol with no binding.
    /// A scalar variable keeps its memory read, and a pointer field or stack slot names no
    /// constant address — those return false.
    /// </summary>
    static bool TryNamedAddress(RExpr expr, LowerEnv env, int wordOffset, out uint address)
    {
        address = 0;
        switch (expr)
        {
            case RIdent ident:
            {
                if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
                {
                    if (!IsAddressObject(binding) || binding.Place.Kind != RPlacementKind.Absolute)
                    {
                        return false;
                    }

                    address = binding.Place.Address;
                    return true;
                }

                if (MachineObjects.TryParseRegister(ident.Name, out _, out _, out _, out _) ||
                    MachineObjects.TryParseBareRegister(ident.Name, out _) || MachineObjects.IsFlag(ident.Name))
                {
                    return false;
                }

                uint? symbol = env.Symbols(ident.Name);
                if (symbol is { } value)
                {
                    address = value;
                    return true;
                }

                return false;
            }
            case RMember or RArrow or RIndex:
            {
                Operand operand = ResolveAddress(expr, env, wordOffset);
                if (operand.Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong)
                {
                    address = operand.EffectiveAddress;
                    return true;
                }

                return false;
            }
            default:
                return false;
        }
    }

    /// <summary>Resolve one operand expression. <paramref name="sizeCode"/> pins the register alias and the immediate width (-1: unpinned); <paramref name="eaSizeCode"/> pins a memory operand's cast width (-1: any).</summary>
    static Resolved ResolveOperand(RExpr expr, int sizeCode, int eaSizeCode, LowerEnv env, int wordOffset)
    {
        if (expr is RIdent ident)
        {
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
            {
                if (IsAddressObject(binding))
                {
                    // An array or a struct has no scalar value: its bare name in a value position
                    // names its own address, as a long immediate. A stack slot has no constant
                    // address and is refused by name.
                    if (binding.Place.Kind != RPlacementKind.Absolute)
                    {
                        Fail(env, $"'{ident.Name}' has no address value: it lives at {LocationText(binding.Place)}, not at an absolute address");
                    }

                    if (sizeCode >= 0 && sizeCode != 2)
                    {
                        Fail(env, $"width mismatch: the address of '{ident.Name}' is 4 bytes, the statement is {SizeName(sizeCode)}");
                    }

                    return new Resolved(new Operand(OperandKind.Immediate, Value: binding.Place.Address, Size: 2),
                        4, ReverseCType.U32, Memory: false, Register: false, AliasSizeCode: 2);
                }

                ResolveBindingLocation(binding, env, out Operand boundOperand, out bool boundMemory,
                    out bool boundRegister, out _, out _);
                if (sizeCode >= 0 && binding.ElementBytes != BytesOfSizeCode(sizeCode))
                {
                    Fail(env, $"width mismatch: '{ident.Name}' is {binding.ElementBytes} bytes ({binding.TypeText}), the statement is {SizeName(sizeCode)}");
                }

                if (boundMemory && eaSizeCode >= 0 && binding.ElementBytes != BytesOfSizeCode(eaSizeCode))
                {
                    Fail(env, $"width mismatch: '{ident.Name}' is {binding.ElementBytes} bytes ({binding.TypeText}), the statement is {SizeName(eaSizeCode)}");
                }

                return new Resolved(boundOperand, binding.ElementBytes, binding.Type, boundMemory, boundRegister,
                    SizeCodeOfBytes(binding.ElementBytes), binding.Signed);
            }

            if (MachineObjects.IsFlag(ident.Name))
            {
                Fail(env, $"'{ident.Name}' is a flag, not an operand; a flag is written sr.{ident.Name}");
            }

            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int aliasSize, out ReverseCType type))
            {
                if (kind == OperandKind.DataRegister && sizeCode >= 0 && aliasSize >= 0 && aliasSize != sizeCode)
                {
                    Fail(env, $"register '{ident.Name}' is {SizeName(aliasSize)}, the statement is {SizeName(sizeCode)}");
                }

                return new Resolved(new Operand(kind, Register: register),
                    Bytes: kind == OperandKind.DataRegister ? BytesOfSizeCode(aliasSize) : kind == OperandKind.AddressRegister ? 4 : 2,
                    type, Memory: false, Register: true, AliasSizeCode: aliasSize, Signed: type.Signed);
            }

            if (MachineObjects.TryParseBareRegister(ident.Name, out int bareRegister))
            {
                int bytes = sizeCode >= 0 ? BytesOfSizeCode(sizeCode) : 0;
                return new Resolved(new Operand(OperandKind.DataRegister, Register: bareRegister), bytes, null,
                    Memory: false, Register: true, AliasSizeCode: -1);
            }

            if (!TryEvalValue(expr, env, false, out long identValue))
            {
                Fail(env, $"'{ident.Name}' is not a register, a constant or a non-constant expression");
            }

            int constWidth = env.ConstWidths.TryGetValue(ident.Name, out int typedConst) ? typedConst : 0;
            if (sizeCode >= 0 && constWidth > 0 && constWidth != BytesOfSizeCode(sizeCode))
            {
                Fail(env, $"width mismatch: '{ident.Name}' is {constWidth} bytes, the statement is {SizeName(sizeCode)}");
            }

            int immediateSize = constWidth > 0 ? SizeCodeOfBytes(constWidth) : sizeCode >= 0 ? sizeCode : 1;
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

            if (sizeCode >= 0 && bytes != BytesOfSizeCode(sizeCode))
            {
                Fail(env, $"operand type '{pointee.Render()}' is {bytes} byte(s), the statement's size is {SizeName(sizeCode)}");
            }

            if (eaSizeCode >= 0 && bytes != BytesOfSizeCode(eaSizeCode))
            {
                Fail(env, $"operand type '{pointee.Render()}' is {bytes} byte(s), the statement's size is {SizeName(eaSizeCode)}");
            }

            Operand operand = ResolveAddress(deref.Address, env, wordOffset);
            int sizeCodeOfBytes = SizeCodeOfBytes(bytes);
            return new Resolved(operand, bytes, pointee, Memory: true, Register: false, AliasSizeCode: sizeCodeOfBytes,
                Signed: pointee.Signed);
        }

        if (expr is RMember or RArrow or RIndex)
        {
            if (expr is RMember member && member.Base is RIdent { Name: "sr" })
            {
                Fail(env, $"'sr.{member.Field}' is a condition, not an operand");
            }

            MemRef reference = ResolveMemoryAccess(expr, env, wordOffset);
            if (sizeCode >= 0 && reference.Bytes != BytesOfSizeCode(sizeCode))
            {
                FailOperandWidth(env, reference, sizeCode);
            }

            if (eaSizeCode >= 0 && reference.Bytes != BytesOfSizeCode(eaSizeCode))
            {
                FailOperandWidth(env, reference, eaSizeCode);
            }

            return new Resolved(reference.Operand, reference.Bytes, reference.Type, Memory: true, Register: false,
                AliasSizeCode: SizeCodeOfBytes(reference.Bytes), Signed: reference.Signed);
        }

        if (expr is RCast cast)
        {
            int castBytes = TypeBytes(cast.Type, env);
            if (castBytes is not (1 or 2 or 4))
            {
                Fail(env, $"cast type '{cast.Type.Render()}' is {castBytes} bytes — not a byte, word or long");
            }

            int castSizeCode = SizeCodeOfBytes(castBytes);
            if (TryEvalValue(cast.Value, env, false, out long castValue))
            {
                return new Resolved(new Operand(OperandKind.Immediate, Value: Mask(castValue, castSizeCode), Size: castSizeCode),
                    castBytes, cast.Type, Memory: false, Register: false, AliasSizeCode: castSizeCode, Signed: cast.Type.Signed);
            }

            Resolved inner = ResolveOperand(cast.Value, castSizeCode, castSizeCode, env, wordOffset);
            if (inner.Bytes != castBytes)
            {
                Fail(env, $"width mismatch: the cast says {castBytes} bytes ({cast.Type.Render()}), the declaration is {inner.Bytes} bytes");
            }

            return inner with { Bytes = castBytes, Type = cast.Type, Signed = cast.Type.Signed };
        }

        if (TryEvalValue(expr, env, false, out long constant))
        {
            int typedWidth = LiteralWidthOf(expr, env);
            if (sizeCode >= 0 && typedWidth > 0 && typedWidth != BytesOfSizeCode(sizeCode))
            {
                Fail(env, $"width mismatch: the literal is {typedWidth} bytes, the statement is {SizeName(sizeCode)}");
            }

            if (typedWidth > 0)
            {
                CheckLiteralFits(expr, constant, typedWidth, env);
            }

            int immediateSize = typedWidth > 0 ? SizeCodeOfBytes(typedWidth) : sizeCode >= 0 ? sizeCode : 1;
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
                         bool Signed, string TypeText, string Name = "", ReverseCType? Type = null,
                         bool IsRawAlias = false, bool IsBareRegister = false, int Register = 0,
                         bool IsField = false, string? StructName = null);

    static Target ClassifyTarget(RExpr expr, LowerEnv env, int wordOffset)
    {
        if (expr is RIdent ident)
        {
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding))
            {
                if (binding.IsArray)
                {
                    Fail(env, $"array '{ident.Name}' needs an index");
                }

                if (binding.Place.Kind == RPlacementKind.Flag)
                {
                    Fail(env, $"flag '{ident.Name}' is set by sr.<flag>, not assigned");
                }

                ResolveBindingLocation(binding, env, out Operand boundOperand, out bool boundMemory,
                    out bool boundRegister, out bool dataRegister, out bool addressRegister);
                return new Target(boundOperand, SizeCodeOfBytes(binding.ElementBytes), binding.ElementBytes,
                    IsDataReg: dataRegister, IsAddrReg: addressRegister, IsMemory: boundMemory, binding.Signed,
                    binding.TypeText, ident.Name, binding.Type, IsRawAlias: false, IsBareRegister: false,
                    Register: binding.Place.Register);
            }

            if (MachineObjects.IsFlag(ident.Name))
            {
                Fail(env, $"'{ident.Name}' is a flag, not an assignment target; a flag is written sr.{ident.Name}");
            }

            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int aliasSize, out ReverseCType type))
            {
                if (kind == OperandKind.DataRegister)
                {
                    return new Target(new Operand(kind, Register: register), aliasSize, BytesOfSizeCode(aliasSize),
                        IsDataReg: true, IsAddrReg: false, IsMemory: false, type.Signed, type.Render(), ident.Name, type,
                        IsRawAlias: true, Register: register);
                }

                if (kind == OperandKind.AddressRegister)
                {
                    return new Target(new Operand(kind, Register: register), 2, 4, IsDataReg: false, IsAddrReg: true,
                        IsMemory: false, false, ReverseCType.U32.Render(), ident.Name, ReverseCType.U32,
                        IsRawAlias: true, Register: register);
                }

                Fail(env, $"'{ident.Name}' is not an assignment target");
            }

            if (MachineObjects.TryParseBareRegister(ident.Name, out int bare))
            {
                return new Target(new Operand(OperandKind.DataRegister, Register: bare), -1, 0,
                    IsDataReg: true, IsAddrReg: false, IsMemory: false, false, "untyped", ident.Name, null,
                    IsRawAlias: false, IsBareRegister: true, Register: bare);
            }

            Fail(env, $"'{ident.Name}' is not an assignment target");
            return null!;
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
                pointee.Signed, pointee.Render(), Type: pointee);
        }

        if (expr is RMember or RArrow or RIndex)
        {
            if (expr is RMember member && member.Base is RIdent { Name: "sr" })
            {
                Fail(env, $"sr.{member.Field} is not an assignment target");
            }

            MemRef reference = ResolveMemoryAccess(expr, env, wordOffset);
            if (reference.Bytes is not (1 or 2 or 4))
            {
                Fail(env, $"target type '{reference.Type.Render()}' is {reference.Bytes} bytes — not a byte, word or long");
            }

            string name = reference.IsField ? reference.Name : "array element";
            return new Target(reference.Operand, SizeCodeOfBytes(reference.Bytes), reference.Bytes, false, false, true,
                reference.Signed, reference.Type.Render(), name, reference.Type, IsField: reference.IsField,
                StructName: reference.StructName);
        }

        Fail(env, "not an assignment target: expected a register alias, a declared variable or a dereferenced lvalue");
        return null!;
    }

    // =========================================================================================
    // tier 1 — operators
    // =========================================================================================

    static void LowerAssign(RAssign assign, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;

        if (assign.Target is RMember { Base: RIdent { Name: "sr" } } flagTarget)
        {
            LowerFlagAssign(flagTarget.Field, assign.Value, env, outcome);
            return;
        }

        if (assign.Value is RMember { Base: RIdent { Name: "sr" } } condition)
        {
            LowerSccAssign(assign.Target, condition.Field, env, outcome);
            return;
        }

        if (assign.Target is RIdent { Name: "sr" })
        {
            LowerSrAssign(assign.Value, env, outcome);
            return;
        }

        Target target = ClassifyTarget(assign.Target, env, 1);
        bool constant = TryEvalValue(assign.Value, env, false, out long c);
        int valueWidth = WidthOf(assign.Value, env);
        bool typedValue = IsTypedValue(assign.Value, env);

        if (target.IsDataReg)
        {
            if (target.IsRawAlias)
            {
                Fail(env, $"old spelling '{target.Name} = …' (#669): the v2 notation writes the destination register bare ('{target.Name[..2]} = …') and carries the width on the value side or in a declaration");
            }

            if (constant && !typedValue)
            {
                // An untyped constant on a register target: the raw alias keeps today's moveq rule;
                // a bare register or a declared width-4 variable takes moveq when it fits a signed
                // byte; a declared 1/2-byte variable takes the sized move (moveq writes all 32 bits).
                bool moveqAllowed = target.IsRawAlias || target.IsBareRegister ||
                                    (target.Type is not null && target.Bytes == 4);
                if (moveqAllowed)
                {
                    if (c >= sbyte.MinValue && c <= sbyte.MaxValue)
                    {
                        Emit(outcome, Instr(M68000.Family.Moveq, 2, address,
                            new Operand(OperandKind.Immediate, Value: (uint)(c & 0xFF), Size: 1), target.Operand), env);
                        return;
                    }

                    int longSize = target.SizeCode >= 0 ? target.SizeCode : 2;
                    Emit(outcome, Instr(M68000.Family.Move, longSize, address, Immediate(c, longSize), target.Operand), env);
                    return;
                }

                int sizedSize = target.SizeCode >= 0 ? target.SizeCode : 2;
                Emit(outcome, Instr(M68000.Family.Move, sizedSize, address, Immediate(c, sizedSize), target.Operand), env);
                return;
            }

            int s = DetermineSize(target, valueWidth, assign.Value, env);
            if (constant)
            {
                if (valueWidth > 0)
                {
                    CheckLiteralFits(assign.Value, c, valueWidth, env);
                }

                Emit(outcome, Instr(M68000.Family.Move, s, address, Immediate(c, s), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(assign.Value, s, s, env, 1);
            if (source.Register && source.Operand.Kind == OperandKind.AddressRegister && s == 0)
            {
                Fail(env, "move.b cannot read an address register");
            }

            if (!source.Register && !source.Memory && source.Operand.Kind != OperandKind.Immediate)
            {
                Fail(env, "a move's source is a register, a memory lvalue or a constant");
            }

            Emit(outcome, Instr(M68000.Family.Move, s, address, source.Operand, target.Operand), env);
            return;
        }

        if (target.IsAddrReg)
        {
            if (IsRawAddressRegister(assign.Value, env))
            {
                Fail(env, $"old spelling '{target.Name} = {ValueDisplayName(assign.Value)}' (#669): the v2 spelling is movea_l({ValueDisplayName(assign.Value)}, {target.Name})");
            }

            if (constant)
            {
                int literalWidth = typedValue ? valueWidth : 4;
                if (literalWidth == 1)
                {
                    Fail(env, "width mismatch: an address register holds an address (4 bytes), the value is a byte");
                }

                int addrSize = literalWidth == 2 ? 1 : 2;
                Emit(outcome, Instr(M68000.Family.Movea, addrSize, address, Immediate(c, addrSize), target.Operand), env);
                return;
            }

            if (valueWidth == 1)
            {
                Fail(env, "width mismatch: an address register holds an address (4 bytes), the value is a byte");
            }

            if (valueWidth == 2 && !IsV2TypedSource(assign.Value, env))
            {
                Fail(env, $"old spelling '{target.Name} = {ValueDisplayName(assign.Value)}' (#669): the word movea is movea_w({ValueDisplayName(assign.Value)}, {target.Name}); a typed literal or a declared width moves with the operator");
            }

            // The word form of movea is inferred from a declared width (a binding, field, element
            // or typed literal); a raw alias or cast deref is refused above (#669).
            int moveaSize = valueWidth == 2 && IsV2TypedSource(assign.Value, env) ? 1 : 2;
            Resolved source = ResolveOperand(assign.Value, moveaSize, moveaSize, env, 1);
            if (!source.Register && !source.Memory && source.Operand.Kind != OperandKind.Immediate)
            {
                Fail(env, "a movea's source is a register, a memory lvalue or a constant");
            }

            Emit(outcome, Instr(M68000.Family.Movea, moveaSize, address, source.Operand, target.Operand), env);
            return;
        }

        // memory destination
        {
            int s = target.SizeCode;
            if (s < 0)
            {
                Fail(env, "the destination has no width");
            }

            if (assign.Target is RDeref && IsRawDataAlias(assign.Value, env))
            {
                Fail(env, $"old spelling '{ValueDisplayName(assign.Value)}' as the source of a raw cast lvalue (#669): the target already carries the width; write the bare register '{((RIdent)assign.Value).Name[..2]}'");
            }

            if (assign.Target is RDeref && constant && !typedValue)
            {
                Fail(env, "old spelling: a raw cast lvalue takes a typed literal (#669) — write 5b, 5w, 0x00010001l, or declare the object");
            }

            if (valueWidth > 0 && valueWidth != target.Bytes)
            {
                if (!(IsRawAddressRegister(assign.Value, env) && valueWidth == 4 && target.SizeCode is 1 or 2))
                {
                    FailTargetWidth(env, target, assign.Value, valueWidth);
                }
            }

            if (constant)
            {
                if (valueWidth > 0)
                {
                    CheckLiteralFits(assign.Value, c, valueWidth, env);
                }

                Emit(outcome, Instr(M68000.Family.Move, s, address, Immediate(c, s), target.Operand), env);
                return;
            }

            Resolved source = ResolveOperand(assign.Value, s, s, env, 1);
            if (source.Memory || !(source.Register || source.Operand.Kind == OperandKind.Immediate))
            {
                Fail(env, "a move into memory needs a register source or an immediate");
            }

            if (source.Operand.Kind == OperandKind.AddressRegister && s == 0)
            {
                Fail(env, "move.b cannot read an address register");
            }

            Emit(outcome, Instr(M68000.Family.Move, s, address, source.Operand, target.Operand), env);
        }
    }

    static int ResolveConditionName(string name, LowerEnv env)
    {
        if (name == "x")
        {
            Fail(env, "'sr.x' has no branch condition");
        }

        if (!Conditions.TryParseUser(name, out int condition))
        {
            Fail(env, $"unknown condition 'sr.{name}'");
        }

        return condition;
    }

    static void LowerFlagAssign(string flag, RExpr value, LowerEnv env, LowerOutcome outcome)
    {
        if (flag is not ("c" or "v" or "z" or "n" or "x"))
        {
            Fail(env, $"sr.{flag} is not a flag: the flags are sr.c, sr.v, sr.z, sr.n, sr.x");
        }

        if (!TryEvalValue(value, env, false, out long flagValue) || flagValue is not (0 or 1))
        {
            Fail(env, $"sr.{flag} takes 0 or 1");
        }

        int bit = flag switch { "c" => 0, "v" => 1, "z" => 2, "n" => 3, _ => 4 };
        int immediate = flagValue == 1 ? 1 << bit : 0xFF ^ (1 << bit);
        M68000.Family family = flagValue == 1 ? M68000.Family.Ori : M68000.Family.Andi;
        Emit(outcome, Instr(family, 1, env.Address,
            new Operand(OperandKind.Immediate, Value: (uint)(immediate & 0xFFFF), Size: 1),
            new Operand(OperandKind.ConditionCodeRegister)), env);
    }

    static void LowerSccAssign(RExpr targetExpr, string conditionName, LowerEnv env, LowerOutcome outcome)
    {
        int condition = ResolveConditionName(conditionName, env);
        Target target = ClassifyTarget(targetExpr, env, 1);
        int width = target.IsAddrReg ? 4 : target.Bytes;
        if (width != 1)
        {
            string description = width == 0 ? "untyped" : $"{width} bytes";
            Fail(env, $"scc's target is a byte (a u8 variable or a byte register), '{target.Name}' is {description}");
        }

        if (target.Operand.Kind == OperandKind.AddressRegister)
        {
            Fail(env, "scc cannot take an address register");
        }

        var instruction = new Instruction
        {
            Address = env.Address,
            Family = M68000.Family.Scc,
            Size = 0,
            Condition = condition,
            Operands = ImmutableArray.Create(target.Operand)
        };
        Emit(outcome, instruction, env);
    }

    static bool IsConstantExpr(RExpr expr, LowerEnv env) => TryEvalValue(expr, env, false, out _);

    static void LowerSrAssign(RExpr value, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        if (value is RCall { Name: "test" } call)
        {
            if (call.Args.Length != 1)
            {
                Fail(env, "test takes one operand");
            }

            RExpr operandExpr = call.Args[0];
            int width = WidthOf(operandExpr, env);
            if (width == 0)
            {
                if (operandExpr is RIdent id && MachineObjects.TryParseBareRegister(id.Name, out int bare))
                {
                    Fail(env, $"'d{bare}' has no width: declare it or write d{bare}w");
                }

                Fail(env, "test's operand has no width");
            }

            int s = SizeCodeOfBytes(width);
            Resolved operand = ResolveOperand(operandExpr, s, s, env, 1);
            if (!(operand.Memory || operand.Register) || operand.Operand.Kind == OperandKind.AddressRegister ||
                operand.Operand.Kind == OperandKind.Immediate)
            {
                Fail(env, "tst cannot take an address register or an immediate");
            }

            Emit(outcome, Instr(M68000.Family.Tst, s, address, operand.Operand), env);
            return;
        }

        if (value is RRelation relation)
        {
            LowerCompare(relation, env, outcome);
            return;
        }

        Fail(env, "sr is written by a comparison: 'sr = a <op> b;' or 'sr = test(a);'");
    }

    static void LowerCompare(RRelation relation, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        if (IsConstantExpr(relation.Left, env))
        {
            Fail(env, "compare a constant on the right: write 'index > 3', not '3 < index'");
        }

        Target left = ClassifyTarget(relation.Left, env, 1);
        int valueWidth = WidthOf(relation.Right, env);
        bool constantRight = TryEvalValue(relation.Right, env, false, out long rightValue);
        bool addressDestination = left.IsAddrReg;
        int s;

        if (addressDestination)
        {
            // An address comparison's bound is an address: a name that folds to a constant
            // absolute address (a placed array/struct, `entity_array[9].type`, a label) is the
            // long immediate of cmpa.l — never a memory compare whose width the member's field
            // happened to pick.
            if (TryNamedAddress(relation.Right, env, 1, out uint boundAddress))
            {
                Emit(outcome, Instr(M68000.Family.Cmpa, 2, address, Immediate(boundAddress, 2), left.Operand), env);
                return;
            }

            if (valueWidth == 1)
            {
                Fail(env, "width mismatch: cmpa has no byte form");
            }

            s = valueWidth == 2 ? 1 : 2;
        }
        else
        {
            int leftWidth = left.Bytes;
            if (leftWidth > 0 && valueWidth > 0)
            {
                if (leftWidth != valueWidth)
                {
                    if (IsRawAddressRegister(relation.Right, env) && valueWidth == 4 && leftWidth is 2 or 4)
                    {
                        s = SizeCodeOfBytes(leftWidth);
                        goto sizeDetermined;
                    }

                    FailTargetWidth(env, left, relation.Right, valueWidth);
                }

                s = SizeCodeOfBytes(leftWidth);
            }
            else if (leftWidth > 0)
            {
                s = SizeCodeOfBytes(leftWidth);
            }
            else if (valueWidth > 0)
            {
                s = SizeCodeOfBytes(valueWidth);
            }
            else
            {
                string name = left.IsBareRegister ? $"d{left.Register}" : left.Name;
                Fail(env, $"width mismatch: '{name}' has no width: declare it or write {name}w");
                s = 1;
            }
        }

    sizeDetermined:
        if (addressDestination)
        {
            if (constantRight)
            {
                if (valueWidth > 0)
                {
                    CheckLiteralFits(relation.Right, rightValue, valueWidth, env);
                }

                Emit(outcome, Instr(M68000.Family.Cmpa, s, address, Immediate(rightValue, s), left.Operand), env);
                return;
            }

            Resolved compareSource = ResolveOperand(relation.Right, s, s, env, 1);
            ValidateSourceForAlu(compareSource, M68000.Family.Cmpa, s, env);
            Emit(outcome, Instr(M68000.Family.Cmpa, s, address, compareSource.Operand, left.Operand), env);
            return;
        }

        if (constantRight)
        {
            if (!(left.IsMemory || left.IsDataReg))
            {
                Fail(env, "cmp destination is a data register or an address register (cmpa); compare a memory operand with a constant or load it into a register");
            }

            if (valueWidth > 0)
            {
                CheckLiteralFits(relation.Right, rightValue, valueWidth, env);
            }

            Emit(outcome, Instr(M68000.Family.Cmpi, s, address, Immediate(rightValue, s), left.Operand), env);
            return;
        }

        if (!left.IsDataReg)
        {
            Fail(env, "cmp destination is a data register or an address register (cmpa); compare a memory operand with a constant or load it into a register");
        }

        Resolved source = ResolveOperand(relation.Right, s, s, env, 1);
        if (source.Operand.Kind == OperandKind.Immediate)
        {
            Emit(outcome, Instr(M68000.Family.Cmpi, s, address, source.Operand, left.Operand), env);
            return;
        }

        ValidateSourceForAlu(source, M68000.Family.Cmp, s, env);
        Emit(outcome, Instr(M68000.Family.Cmp, s, address, source.Operand, left.Operand), env);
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
            if (IsRawAddressRegister(opAssign.Value, env))
            {
                Fail(env, $"old spelling '{target.Name} {op} {ValueDisplayName(opAssign.Value)}' (#669): the v2 spelling is {(add ? "adda_l" : "suba_l")}({ValueDisplayName(opAssign.Value)}, {target.Name})");
            }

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

            Resolved source;
            int addaWidth = WidthOf(opAssign.Value, env);
            if (addaWidth == 1)
            {
                Fail(env, "width mismatch: adda/suba has no byte form");
            }

            if (addaWidth == 2 && !IsV2TypedSource(opAssign.Value, env))
            {
                Fail(env, $"old spelling '{target.Name} {op} {ValueDisplayName(opAssign.Value)}' (#669): word adda/suba has no operator form; write {(add ? "adda_w" : "suba_w")}({ValueDisplayName(opAssign.Value)}, {target.Name})");
            }

            int addaSize = addaWidth == 2 && IsV2TypedSource(opAssign.Value, env) ? 1 : 2;
            source = ResolveOperand(opAssign.Value, addaSize, addaSize, env, 1);
            M68000.Family addaFamily = add ? M68000.Family.Adda : M68000.Family.Suba;
            ValidateSourceForAlu(source, addaFamily, addaSize, env);
            Emit(outcome, Instr(addaFamily, addaSize, address, source.Operand, target.Operand), env);
            return;
        }

        if (target.IsDataReg)
        {
            int s = target.SizeCode >= 0 ? target.SizeCode : 2;
            if (IsRawAddressRegister(opAssign.Value, env))
            {
                string intrinsic = op switch { "+=" => "add", "-=" => "sub", "&=" => "and", "|=" => "or", "^=" => "eor", _ => "add" };
                Fail(env, $"old spelling '{target.Name} {op} {ValueDisplayName(opAssign.Value)}' (#669): the v2 spelling for an address-register source is the {intrinsic}_w/{intrinsic}_l intrinsic");
            }

            if (target.IsRawAlias && WidthOf(opAssign.Value, env) > 0)
            {
                Fail(env, $"old spelling '{target.Name} {op} …' (#669): the v2 notation writes the destination register bare ('{target.Name[..2]} {op} …') when the value carries the width");
            }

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

            s = DetermineSize(target, WidthOf(opAssign.Value, env), opAssign.Value, env);
            Resolved source = ResolveOperand(opAssign.Value, s, s, env, 1);
            if (source.Operand.Kind == OperandKind.Immediate)
            {
                M68000.Family immediateFamily = op switch
                {
                    "+=" => M68000.Family.Addi,
                    "-=" => M68000.Family.Subi,
                    "&=" => M68000.Family.Andi,
                    "|=" => M68000.Family.Ori,
                    "^=" => M68000.Family.Eori,
                    _ => throw new ReverseCException("compile", env.File, env.Line, $"unknown operator '{op}'")
                };
                Emit(outcome, Instr(immediateFamily, s, address, source.Operand, target.Operand), env);
                return;
            }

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
            int memoryValueWidth = WidthOf(opAssign.Value, env);
            if (opAssign.Target is RDeref && IsRawDataAlias(opAssign.Value, env))
            {
                Fail(env, $"old spelling '{ValueDisplayName(opAssign.Value)}' as the source of a raw cast lvalue (#669): the target already carries the width; write the bare register '{((RIdent)opAssign.Value).Name[..2]}'");
            }

            if (memoryValueWidth > 0 && memoryValueWidth != target.Bytes)
            {
                FailTargetWidth(env, target, opAssign.Value, memoryValueWidth);
            }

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

        int s = target.SizeCode >= 0 ? target.SizeCode : 2;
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

        int countRegister = -1;
        if (value is RIdent countIdent)
        {
            if (env.Bindings.TryGetValue(countIdent.Name, out Binding? countBinding) &&
                countBinding.Place.Kind == RPlacementKind.DataRegister)
            {
                countRegister = countBinding.Place.Register;
            }
            else if (MachineObjects.TryParseBareRegister(countIdent.Name, out int bareCount))
            {
                countRegister = bareCount;
            }
            else if (MachineObjects.TryParseRegister(countIdent.Name, out OperandKind countKind, out int parsedRegister, out _, out _) &&
                     countKind == OperandKind.DataRegister)
            {
                countRegister = parsedRegister;
            }
        }

        if (countRegister < 0)
        {
            Resolved source = ResolveOperand(value, -1, -1, env, 1);
            if (source.Operand.Kind != OperandKind.DataRegister)
            {
                Fail(env, "a variable shift count is a data register alias");
            }

            countRegister = source.Operand.Register;
        }

        Emit(outcome, Instr(family, s, address, new Operand(OperandKind.DataRegister, Register: countRegister), target.Operand), env);
    }

    static void LowerIncDec(RIncDec incDec, LowerEnv env, LowerOutcome outcome)
    {
        uint address = env.Address;
        Target target = ClassifyTarget(incDec.Target, env, 1);
        bool add = incDec.Delta > 0;
        int s = target.IsAddrReg ? 2 : target.SizeCode >= 0 ? target.SizeCode : 2;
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

        if (expr is RMember { Base: RIdent { Name: "sr" } } member)
        {
            return ResolveConditionName(member.Field, env);
        }

        Fail(env, "a sugar's condition is one of t/f/hi/ls/cc/cs/ne/eq/vc/vs/pl/mi/ge/lt/gt/le or sr.<cc>");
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

    static int EmitBranch(int condition, uint address, uint target, LowerEnv env, LowerOutcome outcome, bool shortForm = false)
    {
        if (shortForm)
        {
            long shortDisplacement = unchecked((long)target - (address + 2));
            if (shortDisplacement < sbyte.MinValue || shortDisplacement > sbyte.MaxValue)
            {
                Fail(env, "the branch displacement does not fit the short form");
            }

            if (shortDisplacement == 0)
            {
                Fail(env, "a zero displacement does not encode as a short branch (it is the word form)");
            }

            ushort shortOpcode = unchecked((ushort)(0x6000 | (condition < 0 ? 0 : condition << 8) |
                                                    ((byte)(sbyte)shortDisplacement & 0xFF)));
            var shortInstruction = new Instruction
            {
                Address = address,
                Family = condition < 0 ? M68000.Family.Bra : M68000.Family.Bcc,
                Size = 0,
                Condition = condition < 0 ? 0 : condition,
                BranchWord = false,
                Target = target,
                Words = ImmutableArray.Create(shortOpcode)
            };
            outcome.Instructions.Add(shortInstruction);
            outcome.Words.Add(shortOpcode);
            return 2;
        }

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
                EmitBranch(-1, address, LabelAddress(go.Label, env), env, outcome, go.Short);
                return;

            case RIf ifs:
            {
                int condition = ConditionOf(ifs.Condition, env);
                if (ifs.Else is null && ifs.Then is RGoto thenGo)
                {
                    EmitBranch(condition, address, LabelAddress(thenGo.Label, env), env, outcome, thenGo.Short);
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
        if (expr is RIdent ident)
        {
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding) &&
                binding.Place.Kind == RPlacementKind.AddressRegister)
            {
                return binding.Place.Register;
            }

            if (AnRegister(ident.Name, out int register))
            {
                return register;
            }
        }

        Fail(env, $"{name} needs an address register (a0..a6 or sp)");
        return 0;
    }

    static (int Register, int SizeCode) DataRegisterArgument(RExpr expr, LowerEnv env, string name)
    {
        if (expr is RIdent ident)
        {
            if (env.Bindings.TryGetValue(ident.Name, out Binding? binding) &&
                binding.Place.Kind == RPlacementKind.DataRegister)
            {
                return (binding.Place.Register, SizeCodeOfBytes(binding.ElementBytes));
            }

            if (MachineObjects.TryParseRegister(ident.Name, out OperandKind kind, out int register, out int sizeCode, out _) &&
                kind == OperandKind.DataRegister)
            {
                return (register, sizeCode);
            }

            if (MachineObjects.TryParseBareRegister(ident.Name, out int bare))
            {
                return (bare, -1);
            }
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

            if (name.StartsWith("bra_", StringComparison.Ordinal))
            {
                Fail(env, $"old spelling '{name}' (#669): the v2 notation writes {(wordForm ? "goto target" : "goto.s target")}");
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
                Fail(env, $"old spelling '{name}' (#669): the v2 notation writes if (sr.{Conditions.Name(condition)}) goto{(name.EndsWith("_w", StringComparison.Ordinal) ? string.Empty : ".s")} target");
            }
        }

        if (name.Length >= 3 && name.StartsWith("db", StringComparison.Ordinal) &&
            Conditions.TryParse(name[2..], out int dbCondition))
        {
            Fail(env, $"old spelling '{name}' (#669): the v2 notation writes dbranch(d0w, sr.{Conditions.Name(dbCondition)}, target)");
        }

        if (name.Length is 2 or 3 && name[0] == 's' && Conditions.TryParse(name[1..], out int setCondition))
        {
            Fail(env, $"old spelling '{name}' (#669): the v2 notation writes target = sr.{Conditions.Name(setCondition)}");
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
                Fail(env, "old spelling 'link(An, disp)' (#669): the v2 notation writes enter_frame(An, disp)");
                return;
            case "unlk":
                Fail(env, "old spelling 'unlk(An)' (#669): the v2 notation writes leave_frame(An)");
                return;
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
                if (ea.Operand.Kind == OperandKind.Immediate)
                {
                    Fail(env, "move_from_sr's target is a word memory lvalue or a data register");
                }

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
                if (a.Kind != OperandKind.Immediate &&
                    !(a.Kind == OperandKind.AddressRegister && size != 0))
                {
                    Fail(env, $"old spelling '{name}' (#669): a comparison against a register or memory is 'sr = ...'; cmp_* is the #imm or address-register form");
                }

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

            if (stem == "cmpa" && !(size == 1 && a.Kind == OperandKind.AddressRegister && b.Kind == OperandKind.AddressRegister))
            {
                Fail(env, $"old spelling '{name}' (#669): write sr = <relation>; cmpa_w(aN, aM) is only the word address-to-address row");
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

            if (stem == "cmpi")
            {
                Fail(env, $"old spelling '{name}' (#669): the v2 notation writes sr = <relation> (for example sr = d0w >= 5)");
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

            if (stem == "tst")
            {
                Fail(env, $"old spelling '{name}' (#669): the v2 notation writes sr = test(operand)");
            }

            Need(args, 1, name, env);
            Resolved ea = ResolveOperand(args[0], size, size, env, 1);
            if (ea.Operand.Kind == OperandKind.AddressRegister)
            {
                Fail(env, $"{stem} cannot take an address register");
            }

            if (ea.Operand.Kind == OperandKind.Immediate)
            {
                Fail(env, $"{stem} cannot take an immediate");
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
