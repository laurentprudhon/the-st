using System.Collections.Immutable;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>One lowered statement: where it sits, its source line, its words (the report's unit).</summary>
public sealed record StatementLayout(string Function, uint FunctionEntry, uint Address, int Line, string Text,
                                     ImmutableArray<ushort> Words);

/// <summary>One placed data declaration: its name, address, byte length and source line.</summary>
public sealed record DataRegion(string Name, uint Address, int Length, int Line);

/// <summary>
/// One function-local label's binding: the address the compiler binds the label to (the address of
/// the next statement that emits bytes, or the function's end for a trailing label). A label emits
/// no bytes, so the layout's statement list does not carry it.
/// </summary>
public sealed record LabelBinding(string Function, uint FunctionEntry, string Name, uint Address);

/// <summary>The compiler's output: the rebuilt segments, the image, the layout and the derived fixups.</summary>
public sealed class CompileResult
{
    public ReverseCException? Error { get; set; }
    public bool Ok => Error is null;
    public byte[] Header { get; set; } = [];
    public byte[] Text { get; set; } = [];
    public byte[] Data { get; set; } = [];
    public byte[] Symbols { get; set; } = [];
    public byte[] RelocationStream { get; set; } = [];
    public byte[] Prg { get; set; } = [];
    public ImmutableArray<uint> Fixups { get; set; } = ImmutableArray<uint>.Empty;
    public ImmutableArray<StatementLayout> Statements { get; set; } = ImmutableArray<StatementLayout>.Empty;
    public ImmutableArray<DataRegion> DataRegions { get; set; } = ImmutableArray<DataRegion>.Empty;
    public ImmutableArray<LabelBinding> LocalLabels { get; set; } = ImmutableArray<LabelBinding>.Empty;
}

/// <summary>
/// The compiler: C → bytes in two passes. Layout binds every declaration, function entry and label to
/// its address (statements are laid out sequentially from their function's <c>@</c> address; a local
/// declaration is a binding and emits no bytes; every byte of TEXT and DATA must be covered once);
/// lowering turns each statement into its instruction bytes through S3's encoder and relocates every
/// longword at a slot of the manifest's relocation set (the original PRG's offsets from TEXT's
/// start), ordered by position. A placed declaration with no initialiser is a view: its bytes are the
/// manifest's original image bytes. The header fields and load base come from the manifest and are
/// copied into the rebuilt PRG. No optimisation in either direction.
/// </summary>
public static class Compiler
{
    sealed record Pending(uint FunctionEntry, string Function, uint Address, int Line, RStmt Statement, int Length);

    sealed record DataPiece(string Name, uint Address, byte[] Bytes, int Line, List<uint> Fixups);

    public static CompileResult Compile(ProjectDocument project)
    {
        var result = new CompileResult();
        try
        {
            CompileCore(project, result);
        }
        catch (ReverseCException exception)
        {
            result.Error = exception;
        }

        return result;
    }

    static void CompileCore(ProjectDocument project, CompileResult result)
    {
        Manifest manifest = project.Manifest;
        RTranslationUnit unit = Parser.ParseProject(project.Declarations, project.Statements);
        uint loadBase = manifest.LoadBase;
        uint execStart = manifest.ImageStart;
        HashSet<uint> relocationSlots = manifest.IsRom ? new HashSet<uint>() : manifest.Relocations.ToHashSet();

        // ---- structs --------------------------------------------------------------------------
        var structSizes = new Dictionary<string, int>(StringComparer.Ordinal);
        var structFields = new Dictionary<string, RStruct>(StringComparer.Ordinal);
        foreach (RStruct structure in unit.Structs)
        {
            if (structSizes.ContainsKey(structure.Name))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, 0,
                    $"struct '{structure.Name}' is declared twice");
            }

            int size = 0;
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (RField field in structure.Fields)
            {
                if (!fieldNames.Add(field.Name))
                {
                    throw new ReverseCException("compile", Parser.DeclarationsFile, 0,
                        $"struct '{structure.Name}' declares field '{field.Name}' twice");
                }

                int bytes = StructuredBytes(field.Type, structSizes, Parser.DeclarationsFile, 0);
                size += bytes * Math.Max(1, field.ArrayLength);
            }

            structSizes[structure.Name] = size;
            structFields[structure.Name] = structure;
        }

        // ---- symbols: data names, functions and global labels first; function-local labels in the layout pass
        var symbols = new Dictionary<string, uint>(StringComparer.Ordinal);
        var dataDecls = new List<RDataDecl>();
        foreach (RDataDecl declaration in unit.Data)
        {
            if (declaration.IsMachineObject)
            {
                continue;
            }

            if (declaration.Address is not { } address)
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                    $"declaration '{declaration.Name}' has no '@ address'");
            }

            if (!symbols.TryAdd(declaration.Name, address))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                    $"'{declaration.Name}' is declared twice");
            }

            dataDecls.Add(declaration);
        }

        foreach (RFunction function in unit.Functions)
        {
            if (!symbols.TryAdd(function.Name, function.Address))
            {
                throw new ReverseCException("compile", Parser.StatementsFile, function.Line,
                    $"'{function.Name}' is declared twice (function names, labels, data names, constants and structs share one namespace)");
            }
        }

        foreach (RGlobalLabel globalLabel in unit.Labels)
        {
            if (!symbols.TryAdd(globalLabel.Name, globalLabel.Address))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, globalLabel.Line,
                    $"label '{globalLabel.Name}' is declared twice");
            }
        }

        foreach (REnum enumeration in unit.Enums)
        {
            if (symbols.ContainsKey(enumeration.Name) || structSizes.ContainsKey(enumeration.Name))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, 0,
                    $"enum '{enumeration.Name}' collides with another declaration");
            }
        }

        foreach (RConst constant in unit.Consts)
        {
            if (symbols.ContainsKey(constant.Name) || structSizes.ContainsKey(constant.Name))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, 0,
                    $"constant '{constant.Name}' collides with another declaration");
            }
        }

        // ---- the environment: constants (with their declared widths), structs, symbols -----------
        var env = new LowerEnv
        {
            LoadBase = loadBase,
            ImageStart = execStart,
            RelocationSlots = relocationSlots,
            IsKnownName = name => symbols.ContainsKey(name)
        };
        foreach (RConst constant in unit.Consts)
        {
            env.Consts[constant.Name] = constant.Value;
            int width = constant.Type.Size;
            if (width > 0)
            {
                env.ConstWidths[constant.Name] = width;
            }
        }

        foreach ((string name, int size) in structSizes)
        {
            env.StructSizes[name] = size;
        }

        foreach ((string name, RStruct structure) in structFields)
        {
            env.Structs[name] = structure;
        }

        foreach (RDataDecl declaration in dataDecls)
        {
            Lowerer.DeclareGlobal(declaration, env);
        }

        // ---- layout pass 1: addresses from the statements' own lengths (label placeholders are near) ----
        var pending = new List<Pending>();
        var functionsOrdered = unit.Functions.OrderBy(f => f.Address).ThenBy(f => f.Line).ToList();
        var labelsByFunction = new List<Dictionary<string, uint>>();
        var labelBindings = new List<LabelBinding>();
        foreach (RFunction function in functionsOrdered)
        {
            Lowerer.BindFunctionScope(function, env);
            var localLabels = new Dictionary<string, uint>(StringComparer.Ordinal);
            labelsByFunction.Add(localLabels);
            env.Symbols = name =>
            {
                if (localLabels.TryGetValue(name, out uint local))
                {
                    return local;
                }

                if (symbols.TryGetValue(name, out uint global))
                {
                    return global;
                }

                return unchecked(env.Address + 4);
            };

            uint pc = function.Address;
            foreach (RStmt item in Flatten(function.Body))
            {
                if (item is RLabel label)
                {
                    if (!localLabels.TryAdd(label.Name, pc))
                    {
                        throw new ReverseCException("compile", Parser.StatementsFile, label.Line,
                            $"label '{label.Name}' is declared twice");
                    }

                    labelBindings.Add(new LabelBinding(function.Name, function.Address, label.Name, pc));

                    // A label is also a symbol for data initializers (the old notation's sub_XXXXXXXX:
                    // names are referenced by relocated pointers); a name reused in another function
                    // resolves locally there, the first occurrence stays the global one.
                    symbols.TryAdd(label.Name, pc);
                    continue;
                }

                if (item is RLocalDecl local)
                {
                    env.Line = local.Line;
                    Lowerer.DeclareLocal(local.Declaration, env);
                    continue;
                }

                env.Address = pc;
                env.Line = item.Line;
                // pass 1 measures only: a slot's displacement does not change any instruction's
                // length, so the stack-pointer offset is neutral here and decided by the CFG after
                // this pass (#724).
                env.StackDelta = 0;
                env.StackDeltaKnown = true;
                var measure = new LowerOutcome();
                Lowerer.LowerInto(item, env, measure);
                if (measure.Length == 0)
                {
                    throw new ReverseCException("compile", Parser.StatementsFile, item.Line,
                        "the statement lowers to no instruction");
                }

                pending.Add(new Pending(function.Address, function.Name, pc, item.Line, item, measure.Length));
                pc = unchecked(pc + (uint)measure.Length);
            }
        }

        // ---- data: bytes, place, validate the typed initializers (after pass 1: an initializer may
        // name any symbol, a label included); a placed declaration without an initialiser is a view
        // whose bytes are the manifest's original image ---------------------------------------------
        byte[] originalImage = manifest.IsRom ? manifest.OriginalText
            : Concat(manifest.OriginalText, manifest.OriginalData);
        var pieces = new List<DataPiece>();
        var pieceFixups = new List<uint>();
        var execStartForData = manifest.ImageStart;
        foreach (RDataDecl declaration in dataDecls)
        {
            if (declaration.Extern)
            {
                continue;
            }

            uint address = declaration.Address!.Value;
            if (declaration.Init is null)
            {
                DataPiece view = ViewPiece(declaration, address, execStartForData, originalImage, structSizes,
                    relocationSlots, manifest.IsRom);
                pieces.Add(view);
                pieceFixups.AddRange(view.Fixups);
                continue;
            }

            var fixups = new List<uint>();
            DataPiece piece = SerializeData(declaration, address, loadBase, execStartForData, relocationSlots,
                structSizes, structFields, unit, symbols, fixups);
            pieces.Add(piece);
            pieceFixups.AddRange(fixups);
        }

        // ---- stack deltas of the frameless functions by the emitted CFG (#724) -----------------
        // A slot declared at the offset the emitter computed must lower back to the operand the image
        // holds. That offset is relative to the run head along the branch the statement is reached
        // by, not a walk down the listing (a block after an rts would carry the wrong delta). With
        // every label bound each statement is lowered once to get its instructions (a slot
        // displacement changes no length, so this measure is the emitter's run in order), the CFG
        // table is computed over the function, and the final lowering below reads it.
        int[] statementDelta = new int[pending.Count];
        bool[] statementDeltaKnown = new bool[pending.Count];
        Func<string, uint?> SymbolsFor(Dictionary<string, uint> localLabels) => name =>
        {
            if (localLabels.TryGetValue(name, out uint local))
            {
                return local;
            }

            if (symbols.TryGetValue(name, out uint global))
            {
                return global;
            }

            throw new ReverseCException("compile", Parser.StatementsFile, env.Line, $"unknown label or symbol '{name}'");
        };

        static bool IsContinuationName(string name)
        {
            const string marker = "_cont";
            int at = name.LastIndexOf(marker, StringComparison.Ordinal);
            if (at <= 0)
            {
                return false;
            }

            int tail = at + marker.Length;
            if (tail == name.Length)
            {
                return true;
            }

            if (name[tail] != '_' || tail + 1 == name.Length)
            {
                return false;
            }

            for (int i = tail + 1; i < name.Length; i++)
            {
                if (name[i] is < '0' or > '9')
                {
                    return false;
                }
            }

            return true;
        }

        {
            // Every function's statements are lowered once with all labels bound to get the
            // instructions the delta table runs over: a slot displacement changes no instruction's
            // length, so this measure is the emitter's run in order. The table is the whole-image
            // fixpoint across the functions (#729) — a continuation's head is its base, every other
            // function is its own frame, a framed one (LINK) carries no offset — and each statement
            // reads its function's head-relative delta.
            var functionInstructions = new List<IReadOnlyList<Instruction>>(functionsOrdered.Count);
            var functionStatements = new List<List<int>>(functionsOrdered.Count);
            var functionFirstPending = new List<int>(functionsOrdered.Count);
            int pendingCursor = 0;
            for (int functionIndex = 0; functionIndex < functionsOrdered.Count; functionIndex++)
            {
                RFunction function = functionsOrdered[functionIndex];
                Lowerer.BindFunctionScope(function, env);
                env.Symbols = SymbolsFor(labelsByFunction[functionIndex]);
                var instructions = new List<Instruction>();
                var statementInstruction = new List<int>();
                functionFirstPending.Add(pendingCursor);
                foreach (RStmt item in Flatten(function.Body))
                {
                    if (item is RLabel)
                    {
                        continue;
                    }

                    if (item is RLocalDecl local)
                    {
                        env.Line = local.Line;
                        Lowerer.DeclareLocal(local.Declaration, env);
                        continue;
                    }

                    Pending record = pending[pendingCursor++];
                    statementInstruction.Add(instructions.Count);
                    env.Address = record.Address;
                    env.Line = record.Line;
                    env.StackDelta = 0;
                    env.StackDeltaKnown = true;
                    var measure = new LowerOutcome();
                    Lowerer.LowerInto(record.Statement, env, measure);
                    instructions.AddRange(measure.Instructions);
                }

                functionInstructions.Add(instructions);
                functionStatements.Add(statementInstruction);
            }

            var functionFramed = new bool[functionsOrdered.Count];
            var functionContinuation = new bool[functionsOrdered.Count];
            var functionBefore = new int[functionsOrdered.Count][];
            var functionKnown = new bool[functionsOrdered.Count][];
            for (int functionIndex = 0; functionIndex < functionsOrdered.Count; functionIndex++)
            {
                IReadOnlyList<Instruction> instructions = functionInstructions[functionIndex];
                functionFramed[functionIndex] = instructions.Any(instruction =>
                    instruction.Family == M68000.Family.Link && instruction.Operands.Length == 1 &&
                    instruction.Operands[0].Kind == OperandKind.AddressRegister);
                functionContinuation[functionIndex] = IsContinuationName(functionsOrdered[functionIndex].Name);
                functionBefore[functionIndex] = new int[instructions.Count];
                functionKnown[functionIndex] = new bool[instructions.Count];
            }

            SpDeltaFlow.ComputeAcross(functionInstructions, functionFramed, functionContinuation,
                functionBefore, functionKnown);

            for (int functionIndex = 0; functionIndex < functionsOrdered.Count; functionIndex++)
            {
                int firstPending = functionFirstPending[functionIndex];
                List<int> statementInstruction = functionStatements[functionIndex];
                for (int index = 0; index < statementInstruction.Count; index++)
                {
                    statementDelta[firstPending + index] = functionBefore[functionIndex][statementInstruction[index]];
                    statementDeltaKnown[firstPending + index] = functionKnown[functionIndex][statementInstruction[index]];
                }
            }
        }

        // ---- layout pass 2: lower with every label bound (bindings replayed per function) ---------
        int executableLength = manifest.Tsize + manifest.Dsize;
        var image = new byte[executableLength];
        var covered = new string?[executableLength];
        var allFixups = new List<uint>(pieceFixups);
        var layouts = new List<StatementLayout>();

        foreach (DataPiece piece in pieces)
        {
            Place(image, covered, execStart, piece.Address, piece.Bytes.Length,
                $"data '{piece.Name}'", Parser.DeclarationsFile, piece.Line);
            Array.Copy(piece.Bytes, 0, image, (int)(piece.Address - execStart), piece.Bytes.Length);
        }

        int pendingIndex = 0;
        for (int functionIndex = 0; functionIndex < functionsOrdered.Count; functionIndex++)
        {
            RFunction function = functionsOrdered[functionIndex];
            Lowerer.BindFunctionScope(function, env);
            env.Symbols = SymbolsFor(labelsByFunction[functionIndex]);

            foreach (RStmt item in Flatten(function.Body))
            {
                if (item is RLabel)
                {
                    continue;
                }

                if (item is RLocalDecl local)
                {
                    env.Line = local.Line;
                    Lowerer.DeclareLocal(local.Declaration, env);
                    continue;
                }

                int recordIndex = pendingIndex++;
                Pending record = pending[recordIndex];
                env.Address = record.Address;
                env.Line = record.Line;
                env.StackDelta = statementDelta[recordIndex];
                env.StackDeltaKnown = statementDeltaKnown[recordIndex];
                var outcome = new LowerOutcome();
                Lowerer.LowerInto(record.Statement, env, outcome);
                if (outcome.Length != record.Length)
                {
                    throw new ReverseCException("compile", Parser.StatementsFile, record.Line,
                        $"internal: the statement measured {record.Length} bytes and lowered to {outcome.Length}");
                }

                byte[] words = new byte[outcome.Length];
                for (int i = 0; i < outcome.Words.Count; i++)
                {
                    words[i * 2] = (byte)(outcome.Words[i] >> 8);
                    words[i * 2 + 1] = (byte)(outcome.Words[i] & 0xFF);
                }

                Place(image, covered, execStart, record.Address, words.Length,
                    $"statement '{Renderer.Render(record.Statement)}'", Parser.StatementsFile, record.Line);
                Array.Copy(words, 0, image, (int)(record.Address - execStart), words.Length);
                allFixups.AddRange(outcome.Relocations.Select(relocation => relocation.FileOffset));
                layouts.Add(new StatementLayout(record.Function, record.FunctionEntry, record.Address, record.Line,
                    Renderer.Render(record.Statement), outcome.Words.ToImmutableArray()));
            }
        }

        // ---- coverage: every byte of TEXT and DATA is a statement's or a declaration's -----------
        for (int i = 0; i < executableLength; i++)
        {
            if (covered[i] is null)
            {
                throw new ReverseCException("compile", Parser.StatementsFile, 0,
                    $"no statement or data declaration covers address 0x{unchecked(execStart + (uint)i):X8}");
            }
        }

        // ---- the rebuilt segments -----------------------------------------------------------------
        // A ROM has no header, no symbols and no relocation stream: the rebuilt image is the bytes
        // the statements and data declarations cover (manifest.ExecutableLength == image length).
        byte[] header = manifest.IsRom ? [] : WriteHeader(manifest);
        byte[] text = image[..manifest.Tsize];
        byte[] data = manifest.Tsize < image.Length ? image[manifest.Tsize..] : [];

        uint[] fixupsSorted = allFixups.Distinct().OrderBy(value => value).ToArray();
        if (!manifest.IsRom && manifest.AbsFlag != 0 && fixupsSorted.Length > 0)
        {
            throw new ReverseCException("compile", Parser.StatementsFile, 0,
                "absflag is nonzero (no relocation stream) but the code has absolute references into the image");
        }

        byte[] relocationStream;
        if (manifest.IsRom)
        {
            relocationStream = [];
            fixupsSorted = [];
        }
        else
        {
            relocationStream = RelocationStream.Encode(fixupsSorted, out string? streamError);
            if (streamError is not null)
            {
                throw new ReverseCException("compile", Parser.StatementsFile, 0, streamError);
            }
        }

        result.Header = header;
        result.Text = text;
        result.Data = data;
        result.Symbols = manifest.IsRom ? [] : manifest.OriginalSymbols;
        result.RelocationStream = relocationStream;
        result.Fixups = fixupsSorted.ToImmutableArray();
        result.Statements = layouts.ToImmutableArray();
        result.DataRegions = pieces.Select(piece => new DataRegion(piece.Name, piece.Address, piece.Bytes.Length, piece.Line))
            .OrderBy(region => region.Address).ToImmutableArray();
        result.LocalLabels = labelBindings.ToImmutableArray();

        if (manifest.IsRom)
        {
            result.Prg = (byte[])text.Clone();
        }
        else
        {
            var prg = new List<byte>(header.Length + text.Length + data.Length + manifest.OriginalSymbols.Length + relocationStream.Length);
            prg.AddRange(header);
            prg.AddRange(text);
            prg.AddRange(data);
            prg.AddRange(manifest.OriginalSymbols);
            prg.AddRange(relocationStream);
            result.Prg = prg.ToArray();
        }
    }

    static IEnumerable<RStmt> Flatten(ImmutableArray<RStmt> statements)
    {
        foreach (RStmt statement in statements)
        {
            if (statement is RBlock block)
            {
                foreach (RStmt inner in Flatten(block.Statements))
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

    static byte[] Concat(byte[] first, byte[] second)
    {
        byte[] result = new byte[first.Length + second.Length];
        Array.Copy(first, 0, result, 0, first.Length);
        Array.Copy(second, 0, result, first.Length, second.Length);
        return result;
    }

    static void Place(byte[] image, string?[] covered, uint execStart, uint address, int length, string owner,
                      string file, int line)
    {
        var execEnd = execStart + (uint)image.Length;
        if (address < execStart || unchecked(address + (uint)length) > execEnd)
        {
            throw new ReverseCException("compile", file, line,
                $"{owner} at 0x{address:X8}..0x{unchecked(address + (uint)length):X8} is outside TEXT+DATA (0x{execStart:X8}..0x{execEnd:X8})");
        }

        for (int i = 0; i < length; i++)
        {
            int at = (int)(address - execStart) + i;
            if (covered[at] is { } previous)
            {
                throw new ReverseCException("compile", file, line,
                    $"{owner} overlaps {previous} at address 0x{unchecked(address + (uint)i):X8}");
            }

            covered[at] = owner;
        }
    }

    static int StructuredBytes(ReverseCType type, Dictionary<string, int> structSizes, string file, int line)
    {
        if (type.Kind == ReverseCTypeKind.Struct)
        {
            if (!structSizes.TryGetValue(type.StructName!, out int size))
            {
                throw new ReverseCException("compile", file, line, $"unknown struct '{type.StructName}'");
            }

            return size;
        }

        if (type.Kind == ReverseCTypeKind.Void)
        {
            throw new ReverseCException("compile", file, line, "a field cannot be void");
        }

        return type.Size;
    }

    static byte[] TerminatorBytes(long value, int width)
    {
        uint masked = width switch
        {
            1 => (uint)(value & 0xFF),
            2 => (uint)(value & 0xFFFF),
            _ => unchecked((uint)value)
        };
        var bytes = new byte[width];
        for (int i = 0; i < width; i++)
        {
            bytes[i] = (byte)(masked >> (8 * (width - 1 - i)));
        }

        return bytes;
    }

    static string FormatTerminator(long value, int width)
    {
        string suffix = width switch { 1 => "b", 2 => "w", _ => "l" };
        string format = width switch { 1 => "X2", 2 => "X4", _ => "X8" };
        uint masked = width == 1 ? (uint)(value & 0xFF) : width == 2 ? (uint)(value & 0xFFFF) : unchecked((uint)value);
        return "0x" + masked.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>The extent of a <c>[until S]</c> view: the scan runs at element stride and ends right after the matching field.</summary>
    static int ScanUntil(byte[] image, uint execStart, uint address, int stride, long terminator, int width,
        string name, int line)
    {
        byte[] wanted = TerminatorBytes(terminator, width);
        long start = (long)address - execStart;
        long limit = image.Length;
        for (long slot = 0; ; slot++)
        {
            long at = start + slot * stride;
            if (at < 0 || at + width > limit)
            {
                break;
            }

            bool match = true;
            for (int i = 0; i < width; i++)
            {
                if (image[at + i] != wanted[i])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                long extent = slot * stride + width;
                if (extent > int.MaxValue)
                {
                    break;
                }

                return (int)extent;
            }
        }

        throw new ReverseCException("compile", Parser.DeclarationsFile, line,
            $"the terminator {FormatTerminator(terminator, width)} is not in the data at 0x{address:X8} before the end of the image");
    }

    static DataPiece ViewPiece(RDataDecl declaration, uint address, uint execStart, byte[] originalImage,
        Dictionary<string, int> structSizes, HashSet<uint> relocationSlots, bool isRom)
    {
        var execEnd = execStart + (uint)originalImage.Length;
        if (address < execStart || address >= execEnd)
        {
            throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                $"declaration '{declaration.Name}' at 0x{address:X8} is outside TEXT+DATA (0x{execStart:X8}..0x{execEnd:X8})");
        }

        int element = StructuredBytes(declaration.Type, structSizes, Parser.DeclarationsFile, declaration.Line);
        int extent = declaration.IsUntil
            ? ScanUntil(originalImage, execStart, address, element, declaration.UntilValue, declaration.UntilWidth,
                declaration.Name, declaration.Line)
            : element * Math.Max(1, declaration.ArrayLength);

        if (unchecked(address + (uint)extent) > execEnd)
        {
            throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                $"declaration '{declaration.Name}' at 0x{address:X8}..0x{unchecked(address + (uint)extent):X8} is outside TEXT+DATA (0x{execStart:X8}..0x{execEnd:X8})");
        }

        var bytes = new byte[extent];
        Array.Copy(originalImage, (int)(address - execStart), bytes, 0, extent);
        var fixups = new List<uint>();
        if (!isRom)
        {
            long from = (long)address - execStart;
            long to = from + extent;
            foreach (uint slot in relocationSlots.OrderBy(value => value))
            {
                if (slot >= from && slot + 4 <= to)
                {
                    fixups.Add(slot);
                }
            }
        }

        return new DataPiece(declaration.Name, address, bytes, declaration.Line, fixups);
    }

    static byte[] WriteHeader(Manifest manifest)
    {
        byte[] header = new byte[PrgFile.HeaderLength];
        WriteU16(header, 0, 0x601A);
        WriteU32(header, 2, (uint)manifest.Tsize);
        WriteU32(header, 6, (uint)manifest.Dsize);
        WriteU32(header, 10, (uint)manifest.Bsize);
        WriteU32(header, 14, (uint)manifest.Ssize);
        WriteU32(header, 18, manifest.Reserved);
        WriteU32(header, 22, manifest.Flags);
        WriteU16(header, 26, (ushort)manifest.AbsFlag);
        return header;
    }

    static void WriteU16(byte[] buffer, int at, ushort value)
    {
        buffer[at] = (byte)(value >> 8);
        buffer[at + 1] = (byte)value;
    }

    static void WriteU32(byte[] buffer, int at, uint value)
    {
        buffer[at] = (byte)(value >> 24);
        buffer[at + 1] = (byte)(value >> 16);
        buffer[at + 2] = (byte)(value >> 8);
        buffer[at + 3] = (byte)value;
    }

    // ---- data serialization ----------------------------------------------------------------------

    static LowerEnv DataEnv(RDataDecl declaration, uint loadBase, uint execStart, HashSet<uint> relocationSlots,
        Dictionary<string, int> structSizes, RTranslationUnit unit, Dictionary<string, uint> symbols)
    {
        var env = new LowerEnv
        {
            LoadBase = loadBase,
            ImageStart = execStart,
            RelocationSlots = relocationSlots,
            File = Parser.DeclarationsFile,
            Line = declaration.Line,
            Symbols = name => symbols.TryGetValue(name, out uint value) ? value : null
        };
        foreach (RConst constant in unit.Consts)
        {
            env.Consts[constant.Name] = constant.Value;
            if (constant.Type.Size > 0)
            {
                env.ConstWidths[constant.Name] = constant.Type.Size;
            }
        }

        foreach ((string name, int size) in structSizes)
        {
            env.StructSizes[name] = size;
        }

        return env;
    }

    static DataPiece SerializeData(RDataDecl declaration, uint address, uint loadBase, uint execStart,
        HashSet<uint> relocationSlots, Dictionary<string, int> structSizes, Dictionary<string, RStruct> structFields,
        RTranslationUnit unit, Dictionary<string, uint> symbols, List<uint> fixups)
    {
        LowerEnv env = DataEnv(declaration, loadBase, execStart, relocationSlots, structSizes, unit, symbols);

        if (declaration.IsUntil)
        {
            return SerializeUntilData(declaration, address, loadBase, execStart, structSizes, structFields, env);
        }

        int total = DataBytes(declaration.Type, declaration.ArrayLength, declaration.Init!, structSizes, structFields,
            Parser.DeclarationsFile, declaration.Line);
        byte[] bytes = new byte[total];
        int offset = 0;
        WriteInit(bytes, ref offset, declaration.Type, declaration.ArrayLength, declaration.Init!, address,
            declaration.Name, env, fixups, loadBase, execStart, structFields);
        if (offset != total)
        {
            throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                $"declaration '{declaration.Name}' initializer wrote {offset} bytes, its type is {total} bytes");
        }

        return new DataPiece(declaration.Name, address, bytes, declaration.Line, new List<uint>(fixups));
    }

    static DataPiece SerializeUntilData(RDataDecl declaration, uint address, uint loadBase, uint execStart,
        Dictionary<string, int> structSizes, Dictionary<string, RStruct> structFields, LowerEnv env)
    {
        if (declaration.Init is not RInitList list)
        {
            throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                $"a [until …] declaration '{declaration.Name}' takes a list initializer or a view");
        }

        int stride = StructuredBytes(declaration.Type, structSizes, Parser.DeclarationsFile, declaration.Line);
        byte[] wanted = TerminatorBytes(declaration.UntilValue, declaration.UntilWidth);
        var bytes = new List<byte>();
        var fixups = new List<uint>();
        bool found = false;
        uint declarationSlot = unchecked(address - execStart);

        for (int i = 0; i < list.Items.Length; i++)
        {
            byte[] element = new byte[stride];
            var elementFixups = new List<uint>();
            int offset = 0;
            uint elementAddress = unchecked(address + (uint)bytes.Count);
            WriteInit(element, ref offset, declaration.Type, 0, list.Items[i], elementAddress, declaration.Name,
                env, elementFixups, loadBase, execStart, structFields);
            if (offset != stride)
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                    $"declaration '{declaration.Name}' element {i} wrote {offset} bytes, its type is {stride} bytes");
            }

            bool match = true;
            for (int k = 0; k < declaration.UntilWidth; k++)
            {
                if (element[k] != wanted[k])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                for (int k = 0; k < declaration.UntilWidth; k++)
                {
                    bytes.Add(element[k]);
                }

                foreach (uint fixup in elementFixups)
                {
                    long relative = (long)fixup - declarationSlot;
                    if (relative >= 0 && relative + 4 <= bytes.Count)
                    {
                        fixups.Add(fixup);
                    }
                }

                found = true;
                break;
            }

            bytes.AddRange(element);
            fixups.AddRange(elementFixups);
        }

        if (!found)
        {
            throw new ReverseCException("compile", Parser.DeclarationsFile, declaration.Line,
                $"the terminator {FormatTerminator(declaration.UntilValue, declaration.UntilWidth)} is not in the data at 0x{address:X8} before the end of the image");
        }

        return new DataPiece(declaration.Name, address, bytes.ToArray(), declaration.Line, fixups);
    }

    static int DataBytes(ReverseCType type, int arrayLength, RInit init, Dictionary<string, int> structSizes,
                         Dictionary<string, RStruct> structFields, string file, int line)
    {
        if (arrayLength > 0)
        {
            int element = StructuredBytes(type, structSizes, file, line);
            if (init is not RInitList list || list.Items.Length != arrayLength)
            {
                throw new ReverseCException("compile", file, line,
                    $"the array initializer needs exactly {arrayLength} elements");
            }

            if (type.Kind == ReverseCTypeKind.Struct)
            {
                int total = 0;
                foreach (RInit item in list.Items)
                {
                    total += DataBytes(type, 0, item, structSizes, structFields, file, line);
                }

                return total;
            }

            return element * arrayLength;
        }

        if (type.Kind == ReverseCTypeKind.Struct)
        {
            if (!structFields.TryGetValue(type.StructName!, out RStruct? structure))
            {
                throw new ReverseCException("compile", file, line, $"unknown struct '{type.StructName}'");
            }

            if (init is not RInitList list || list.Items.Length != structure.Fields.Length)
            {
                throw new ReverseCException("compile", file, line,
                    $"a '{structure.Name}' initializer needs exactly {structure.Fields.Length} field value(s)");
            }

            int total = 0;
            for (int i = 0; i < structure.Fields.Length; i++)
            {
                RField field = structure.Fields[i];
                total += DataBytes(field.Type, field.ArrayLength, list.Items[i], structSizes, structFields, file, line);
            }

            return total;
        }

        if (init is not RInitExpr)
        {
            throw new ReverseCException("compile", file, line, "a scalar initializer is one expression");
        }

        int bytes = StructuredBytes(type, structSizes, file, line);
        if (bytes is not (1 or 2 or 4))
        {
            throw new ReverseCException("compile", file, line, $"type '{type.Render()}' is {bytes} bytes — not 1, 2 or 4");
        }

        return bytes;
    }

    static void WriteInit(byte[] buffer, ref int offset, ReverseCType type, int arrayLength, RInit init, uint runtimeAddress,
        string name, LowerEnv env, List<uint> fixups, uint loadBase, uint execStart,
        Dictionary<string, RStruct> structFields)
    {
        if (arrayLength > 0)
        {
            var list = (RInitList)init;
            if (type.Kind == ReverseCTypeKind.Struct)
            {
                for (int i = 0; i < arrayLength; i++)
                {
                    WriteInit(buffer, ref offset, type, 0, list.Items[i], runtimeAddress, name, env,
                        fixups, loadBase, execStart, structFields);
                }

                return;
            }

            int element = type.Kind == ReverseCTypeKind.Pointer ? 4 : type.Size;
            for (int i = 0; i < arrayLength; i++)
            {
                WriteScalar(buffer, ref offset, element, ((RInitExpr)list.Items[i]).Value, env,
                    unchecked(runtimeAddress + (uint)offset), fixups, loadBase, execStart);
            }

            return;
        }

        if (type.Kind == ReverseCTypeKind.Struct)
        {
            var list = (RInitList)init;
            RStruct structure = structFields[type.StructName!];
            for (int i = 0; i < structure.Fields.Length; i++)
            {
                RField field = structure.Fields[i];
                WriteInit(buffer, ref offset, field.Type, field.ArrayLength, list.Items[i], runtimeAddress, name, env,
                    fixups, loadBase, execStart, structFields);
            }

            return;
        }

        int bytes = type.Kind == ReverseCTypeKind.Pointer ? 4 : type.Size;
        WriteScalar(buffer, ref offset, bytes, ((RInitExpr)init).Value, env,
            unchecked(runtimeAddress + (uint)offset), fixups, loadBase, execStart);
    }

    static void WriteScalar(byte[] buffer, ref int offset, int bytes, RExpr valueExpr, LowerEnv env, uint runtimeAddress,
                            List<uint> fixups, uint loadBase, uint execStart)
    {
        if (!Lowerer.TryEvaluate(valueExpr, env, out long value))
        {
            throw new ReverseCException("compile", env.File, env.Line,
                $"an initializer value is a constant or a declared symbol/constant: {Renderer.Expr(valueExpr)}");
        }

        if (bytes == 4)
        {
            uint word = unchecked((uint)value);
            uint slot = unchecked(runtimeAddress - execStart);
            if (env.RelocationSlots.Contains(slot))
            {
                // A relocated longword holds target − textBase; its offset counts from TEXT's start
                // (GEMDOS's rule), so execStart is the base of both. A longword at no original slot
                // stays as written.
                fixups.Add(slot);
                word = unchecked(word - execStart);
            }

            buffer[offset] = (byte)(word >> 24);
            buffer[offset + 1] = (byte)(word >> 16);
            buffer[offset + 2] = (byte)(word >> 8);
            buffer[offset + 3] = (byte)word;
            offset += 4;
            return;
        }

        if (bytes == 2)
        {
            ushort half = (ushort)(value & 0xFFFF);
            buffer[offset] = (byte)(half >> 8);
            buffer[offset + 1] = (byte)half;
            offset += 2;
            return;
        }

        buffer[offset] = (byte)(value & 0xFF);
        offset += 1;
    }
}
