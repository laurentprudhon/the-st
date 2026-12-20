using System.Collections.Immutable;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>One lowered statement: where it sits, its source line, its words (the report's unit).</summary>
public sealed record StatementLayout(string Function, uint FunctionEntry, uint Address, int Line, string Text,
                                     ImmutableArray<ushort> Words);

/// <summary>One placed data declaration: its name, address, byte length and source line.</summary>
public sealed record DataRegion(string Name, uint Address, int Length, int Line);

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
}

/// <summary>
/// The compiler: C → bytes in two passes. Layout binds every declaration, function entry and label to
/// its address (statements are laid out sequentially from their function's <c>@</c> address; every
/// byte of TEXT and DATA must be covered once); lowering turns each statement into its instruction
/// bytes through S3's encoder and relocates every longword at a slot of the manifest's relocation
/// set (the original PRG's offsets from TEXT's start), ordered by position. The header fields and
/// load base come from the manifest and are copied into the rebuilt PRG. No optimisation in either
/// direction.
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

        // ---- symbols: data names and function entries first, labels in the layout pass ---------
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

        foreach (RConst constant in unit.Consts)
        {
            if (symbols.ContainsKey(constant.Name) || structSizes.ContainsKey(constant.Name))
            {
                throw new ReverseCException("compile", Parser.DeclarationsFile, 0,
                    $"constant '{constant.Name}' collides with another declaration");
            }
        }

        // ---- layout pass 1: addresses from the statements' own lengths (label placeholders are near) ----
        var env = new LowerEnv
        {
            LoadBase = loadBase,
            ImageStart = execStart,
            RelocationSlots = relocationSlots
        };
        foreach (RConst constant in unit.Consts)
        {
            env.Consts[constant.Name] = constant.Value;
        }

        foreach ((string name, int size) in structSizes)
        {
            env.StructSizes[name] = size;
        }

        LowerEnv? current = env;
        env.Symbols = name => symbols.TryGetValue(name, out uint value) ? value : unchecked(current!.Address + 4);

        var pending = new List<Pending>();
        var functionEnds = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (RFunction function in unit.Functions.OrderBy(f => f.Address).ThenBy(f => f.Line))
        {
            uint pc = function.Address;
            foreach (RStmt item in Flatten(function.Body))
            {
                if (item is RLabel label)
                {
                    if (!symbols.TryAdd(label.Name, pc))
                    {
                        throw new ReverseCException("compile", Parser.StatementsFile, label.Line,
                            $"label '{label.Name}' is declared twice");
                    }

                    continue;
                }

                current!.Address = pc;
                current.Line = item.Line;
                var measure = new LowerOutcome();
                Lowerer.LowerInto(item, current, measure);
                if (measure.Length == 0)
                {
                    throw new ReverseCException("compile", Parser.StatementsFile, item.Line,
                        "the statement lowers to no instruction");
                }

                pending.Add(new Pending(function.Address, function.Name, pc, item.Line, item, measure.Length));
                pc = unchecked(pc + (uint)measure.Length);
            }

            functionEnds[function.Name] = pc;
        }

        // ---- data: bytes, place, validate the typed initializers (after pass 1: an initializer may
        // name any symbol, a label included) -------------------------------------------------------
        var pieces = new List<DataPiece>();
        var pieceFixups = new List<uint>();
        var execStartForData = manifest.ImageStart;
        foreach (RDataDecl declaration in dataDecls)
        {
            if (declaration.Extern || declaration.Init is null)
            {
                continue;
            }

            uint address = declaration.Address!.Value;
            var fixups = new List<uint>();
            DataPiece piece = SerializeData(declaration, address, loadBase, execStartForData, relocationSlots,
                structSizes, structFields, unit, symbols, fixups);
            pieces.Add(piece);
            pieceFixups.AddRange(fixups);
        }

        // ---- layout pass 2: lower with every label bound -----------------------------------------
        env.Symbols = name =>
        {
            if (symbols.TryGetValue(name, out uint value))
            {
                return value;
            }

            throw new ReverseCException("compile", Parser.StatementsFile, current!.Line, $"unknown label or symbol '{name}'");
        };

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

        foreach (Pending item in pending.OrderBy(p => p.Address))
        {
            current!.Address = item.Address;
            current.Line = item.Line;
            var outcome = new LowerOutcome();
            Lowerer.LowerInto(item.Statement, current, outcome);
            if (outcome.Length != item.Length)
            {
                throw new ReverseCException("compile", Parser.StatementsFile, item.Line,
                    $"internal: the statement measured {item.Length} bytes and lowered to {outcome.Length}");
            }

            byte[] words = new byte[outcome.Length];
            for (int i = 0; i < outcome.Words.Count; i++)
            {
                words[i * 2] = (byte)(outcome.Words[i] >> 8);
                words[i * 2 + 1] = (byte)(outcome.Words[i] & 0xFF);
            }

            Place(image, covered, execStart, item.Address, words.Length, $"statement '{Renderer.Render(item.Statement)}'",
                Parser.StatementsFile, item.Line);
            Array.Copy(words, 0, image, (int)(item.Address - execStart), words.Length);
            allFixups.AddRange(outcome.Relocations.Select(relocation => relocation.FileOffset));
            layouts.Add(new StatementLayout(item.Function, item.FunctionEntry, item.Address, item.Line,
                Renderer.Render(item.Statement), outcome.Words.ToImmutableArray()));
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

    static DataPiece SerializeData(RDataDecl declaration, uint address, uint loadBase, uint execStart,
        HashSet<uint> relocationSlots, Dictionary<string, int> structSizes, Dictionary<string, RStruct> structFields,
        RTranslationUnit unit, Dictionary<string, uint> symbols, List<uint> fixups)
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
        }

        foreach ((string name, int size) in structSizes)
        {
            env.StructSizes[name] = size;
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

        var pieceFixups = new List<uint>();
        foreach (uint fixup in fixups)
        {
            pieceFixups.Add(fixup);
        }

        return new DataPiece(declaration.Name, address, bytes, declaration.Line, pieceFixups);
    }

    static int DataBytes(ReverseCType type, int arrayLength, RInit init, Dictionary<string, int> structSizes,
                         Dictionary<string, RStruct> structFields, string file, int line)
    {
        if (arrayLength > 0)
        {
            int element = StructuredBytes(type, structSizes, file, line);
            if (type.Kind is ReverseCTypeKind.Struct or ReverseCTypeKind.Void)
            {
                throw new ReverseCException("compile", file, line, "an array's element type must be a scalar or a pointer");
            }

            if (init is not RInitList list || list.Items.Length != arrayLength)
            {
                throw new ReverseCException("compile", file, line,
                    $"the array initializer needs exactly {arrayLength} elements");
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
                "an initializer value is a constant or a declared symbol/constant");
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
