using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Emulator.Media;

namespace TheST.Emulator.Analysis;

/// <summary>
/// The analysis verbs and their one-object JSON envelope, callable in-process by the harness
/// (<c>Cli.Run(args, writer)</c>) and from <c>tools/analysis-cli</c>'s Program.cs. Single object on
/// stdout, exit 0 or 1, stable key order, no timestamps, no absolute host paths in a payload.
/// The asset and input-map verbs live beside their libraries (<c>Assets/AssetsCli.cs</c>,
/// <c>Inputs/KeysCli.cs</c>).
/// </summary>
public static partial class Cli
{
    public static int Run(string[] args, TextWriter stdout)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);

        if (args.Length == 0)
        {
            return Error(stdout, "no verb given; expected survey, files, extract, prg, depack, disasm, cfg, decompile, compile, assets, keys, run, session, init, library, probe, sound-record, trace-diff, trace-spans, ram-diff, rebuild, check-citations, excerpt, guide, rename or retype", "args");
        }

        string verb = args[0];
        var arguments = args[1..].ToList();
        string? outFile = null;
        // extract and depack own their --out: a directory for extract, the decoded PRG for depack;
        // guide owns its --out too — build's page (#565), maps' output directory (#564).
        if (verb != "extract" && verb != "depack" && verb != "guide")
        {
            for (int i = 0; i < arguments.Count; i++)
            {
                if (arguments[i] == "--out" && i + 1 < arguments.Count)
                {
                    outFile = arguments[i + 1];
                    arguments.RemoveAt(i);
                    arguments.RemoveAt(i);
                    break;
                }
            }
        }

        try
        {
            JsonOut json = verb switch
            {
                "survey" => Survey(arguments),
                "files" => Files(arguments),
                "extract" => Extract(arguments),
                "prg" => Prg(arguments),
                "depack" => DepackVerb(arguments),
                "disasm" => Disasm(arguments),
                "cfg" => CfgVerb(arguments),
                "decompile" => DecompileVerb(arguments),
                "compile" => CompileVerb(arguments),
                "assets" => AssetsVerb(arguments),
                "keys" => KeysVerb(arguments),
                "run" => RunVerb(arguments),
                "session" => SessionVerb(arguments),
                "init" => InitVerb(arguments),
                "library" => LibraryVerb(arguments),
                "probe" => ProbeVerb(arguments),
                "sound-record" => SoundRecordVerb(arguments),
                "trace-diff" => TraceDiffVerb(arguments),
                "trace-spans" => TraceSpansVerb(arguments),
                "ram-diff" => RamDiffVerb(arguments),
                "rebuild" => RebuildVerb(arguments),
                "check-citations" => CheckCitationsVerb(arguments),
                "excerpt" => ExcerptVerb(arguments),
                "guide" => GuideVerb(arguments),
                "rename" => RenameVerb(arguments),
                "retype" => RetypeVerb(arguments),
                _ => throw new ArgumentException($"unknown verb '{verb}'")
            };

            int exitCode = 0;
            if ((verb == "compile" || verb == "rebuild") &&
                (json.ToString().Contains("\"equal\":false", StringComparison.Ordinal) ||
                 json.ToString().Contains("\"ok\":false", StringComparison.Ordinal)))
            {
                // A round-trip diff, a compile refusal and a rebuild whose bytes moved are failed verifies: exit 1.
                exitCode = 1;
            }
            else if (verb == "session" && json.ToString().Contains("\"clean\":false", StringComparison.Ordinal))
            {
                exitCode = 1;
            }
            else if (verb == "check-citations" && json.ToString().Contains("\"clean\":false", StringComparison.Ordinal))
            {
                // A guide with an unresolved citation is a failed check: exit 1, the payload still on stdout.
                exitCode = 1;
            }
            else if (verb == "guide" && json.ToString().Contains("\"clean\":false", StringComparison.Ordinal))
            {
                // #565: a guide build with unresolved issues, or a page that fails a guide check rule: exit 1.
                exitCode = 1;
            }
            else if (verb == "keys" && json.ToString().Contains("\"ok\":false", StringComparison.Ordinal))
            {
                // #519: an --expect condition that never held is a failed run (the payload says
                // ok:false): exit 1, the payload still on stdout.
                exitCode = 1;
            }

            string payload = json.ToString();
            if (outFile is not null)
            {
                File.WriteAllText(outFile, payload + "\n");
                var small = new JsonOut();
                small.BeginObject();
                small.Prop("ok", exitCode == 0).Prop("verb", verb).Prop("outBytes", payload.Length).EndObject();
                stdout.WriteLine(small.ToString());
                return exitCode == 0 ? 0 : 1;
            }

            stdout.WriteLine(payload);
            return exitCode;
        }
        catch (ReverseC.ReverseCException exception)
        {
            return Error(stdout, exception.Locate(), verb);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        {
            return Error(stdout, exception.Message, verb);
        }
    }

    static int Error(TextWriter stdout, string message, string where)
    {
        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", false).Prop("error", message).Prop("where", where).EndObject();
        stdout.WriteLine(json.ToString());
        return 1;
    }

    // =========================================================================================
    // survey / files / extract
    // =========================================================================================

    static JsonOut Survey(List<string> arguments)
    {
        RequirePositional(arguments, 1, "survey <image>");
        string path = arguments[0];
        LoadedImage loaded = DiskImageLoader.Open(path);
        Volume volume = Volume.Open(loaded);
        VolumeReport report = volume.Report;
        byte[] logical = DiskImageLoader.LogicalImage(loaded);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "survey");
        json.Prop("format", report.Format.ToString().ToLowerInvariant());
        json.BeginObject("geometry");
        json.Prop("tracks", report.Geometry.Tracks).Prop("sides", report.Geometry.Sides)
            .Prop("sectorsPerTrack", report.Geometry.SectorsPerTrack)
            .Prop("bytesPerSector", report.Geometry.BytesPerSector)
            .Prop("trackLength", report.Geometry.TrackLength)
            .Prop("firstTrack", report.Geometry.FirstTrack)
            .Prop("lastTrack", report.Geometry.LastTrack)
            .Prop("highDensity", report.Geometry.HighDensity);
        json.EndObject();

        if (report.Bpb is { } bpb)
        {
            json.BeginObject("bpb");
            json.Prop("bytesPerSector", bpb.BytesPerSector)
                .Prop("sectorsPerCluster", bpb.SectorsPerCluster)
                .Prop("reservedSectors", bpb.ReservedSectors)
                .Prop("fatCount", bpb.FatCount)
                .Prop("rootEntries", bpb.RootEntries)
                .Prop("totalSectors", bpb.TotalSectors)
                .Prop("mediaDescriptor", bpb.MediaDescriptor)
                .Prop("sectorsPerFat", bpb.SectorsPerFat)
                .Prop("sectorsPerTrack", bpb.SectorsPerTrack)
                .Prop("heads", bpb.Heads)
                .Prop("hiddenSectors", bpb.HiddenSectors)
                .Prop("totalSectors32", bpb.TotalSectors32)
                .Prop("driveNumber", bpb.DriveNumber)
                .Prop("signature", bpb.Signature)
                .Prop("volumeId", bpb.VolumeId)
                .Prop("volumeLabel", bpb.VolumeLabel)
                .Prop("fileSystem", bpb.FileSystem);
            json.EndObject();
        }
        else
        {
            json.PropNull("bpb");
        }

        json.Prop("bpbAgrees", report.BpbAgrees);
        if (report.VolumeLabel is { } label)
        {
            json.Prop("volumeLabel", label);
        }
        else
        {
            json.PropNull("volumeLabel");
        }

        json.BeginObject("boot");
        json.Prop("present", report.BootSectorPresent)
            .Prop("size", report.BootSector.Length)
            .Prop("checksum", report.BootChecksum)
            .Prop("checksumHex", report.BootChecksum.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("bootable", report.Bootable)
            .Prop("bytesHex", Convert.ToHexString(report.BootSector.ToArray()).ToLowerInvariant());
        json.EndObject();

        json.BeginObject("fat");
        json.Prop("count", report.FatCount)
            .Prop("sectorsPerFat", report.SectorsPerFat)
            .Prop("copiesAgree", report.FatCopiesAgree);
        if (report.FatCopyMismatchOffset is { } mismatch)
        {
            json.Prop("mismatchOffset", mismatch);
        }
        else
        {
            json.PropNull("mismatchOffset");
        }

        json.Prop("usedClusters", report.UsedClusters)
            .Prop("freeClusters", report.FreeClusters)
            .Prop("badClusters", report.BadClusters);
        json.EndObject();

        json.BeginObject("root");
        json.Prop("offsetBytes", report.RootOffsetBytes)
            .Prop("declaredEntries", report.RootEntriesDeclared)
            .Prop("foundEntries", report.RootEntriesFound)
            .Prop("deletedEntries", report.DeletedEntries)
            .Prop("volumeLabelEntries", report.VolumeLabelEntries);
        json.EndObject();

        json.BeginArray("flags");
        foreach (string flag in report.Flags)
        {
            json.Value(flag);
        }

        json.EndArray();

        json.BeginArray("diagnostics");
        foreach (VolumeDiagnostic diagnostic in report.Diagnostics)
        {
            json.BeginObject();
            json.Prop("kind", diagnostic.Kind.ToString()).Prop("path", diagnostic.Path)
                .Prop("detail", diagnostic.Detail).EndObject();
        }

        json.EndArray();

        json.BeginArray("entropy");
        var geometry = report.Geometry;
        int trackBytes = geometry.SectorsPerTrack * geometry.BytesPerSector;
        for (int track = 0; track < geometry.Tracks; track++)
        {
            for (int side = 0; side < geometry.Sides; side++)
            {
                int offset = ((track * geometry.Sides) + side) * trackBytes;
                json.BeginObject();
                json.Prop("track", track + geometry.FirstTrack).Prop("side", side)
                    .Prop("bits", Entropy(logical, offset, trackBytes));
                json.EndObject();
            }
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static double Entropy(byte[] bytes, int offset, int length)
    {
        int count = Math.Min(length, Math.Max(0, bytes.Length - offset));
        if (count <= 0)
        {
            return 0;
        }

        Span<int> histogram = stackalloc int[256];
        for (int i = 0; i < count; i++)
        {
            histogram[bytes[offset + i]]++;
        }

        double entropy = 0;
        for (int i = 0; i < 256; i++)
        {
            if (histogram[i] == 0)
            {
                continue;
            }

            double p = histogram[i] / (double)count;
            entropy -= p * Math.Log2(p);
        }

        return Math.Round(entropy, 4);
    }

    static JsonOut Files(List<string> arguments)
    {
        RequirePositional(arguments, 1, "files <image>");
        LoadedImage loaded = DiskImageLoader.Open(arguments[0]);
        Volume volume = Volume.Open(loaded);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "files");
        if (volume.Report.VolumeLabel is { } label)
        {
            json.Prop("volumeLabel", label);
        }
        else
        {
            json.PropNull("volumeLabel");
        }

        json.BeginArray("files");
        WriteFiles(json, volume.Files);
        json.EndArray();
        WriteDiagnostics(json, volume.Report.Diagnostics);
        json.EndObject();
        return json;
    }

    static void WriteFiles(JsonOut json, ImmutableArray<VolumeFile> files)
    {
        foreach (VolumeFile file in files)
        {
            json.BeginObject();
            json.Prop("path", file.Path).Prop("name", file.Name)
                .Prop("attributes", (int)file.Attributes)
                .Prop("firstCluster", file.FirstCluster)
                .Prop("size", file.Size)
                .Prop("isDirectory", file.IsDirectory)
                .Prop("isVolumeLabel", file.IsVolumeLabel);
            json.BeginArray("chain");
            foreach (int cluster in file.Chain)
            {
                json.Value(cluster);
            }

            json.EndArray();
            json.BeginArray("children");
            WriteFiles(json, file.Children);
            json.EndArray();
            json.EndObject();
        }
    }

    static void WriteDiagnostics(JsonOut json, ImmutableArray<VolumeDiagnostic> diagnostics)
    {
        json.BeginArray("diagnostics");
        foreach (VolumeDiagnostic diagnostic in diagnostics)
        {
            json.BeginObject();
            json.Prop("kind", diagnostic.Kind.ToString()).Prop("path", diagnostic.Path)
                .Prop("detail", diagnostic.Detail).EndObject();
        }

        json.EndArray();
    }

    static JsonOut Extract(List<string> arguments)
    {
        RequirePositional(arguments, 1, "extract <image> --file <path|all> --out <dir>");
        string path = arguments[0];
        string? file = null;
        string? directory = null;
        for (int i = 1; i < arguments.Count; i++)
        {
            if (arguments[i] == "--file" && i + 1 < arguments.Count)
            {
                file = arguments[++i];
            }
            else if (arguments[i] == "--out" && i + 1 < arguments.Count)
            {
                directory = arguments[++i];
            }
            else
            {
                throw new ArgumentException($"unknown extract argument '{arguments[i]}'");
            }
        }

        if (file is null || directory is null)
        {
            throw new ArgumentException("extract needs --file <path|all> and --out <dir>");
        }

        LoadedImage loaded = DiskImageLoader.Open(path);
        Volume volume = Volume.Open(loaded);
        ImmutableArray<string> written = string.Equals(file, "all", StringComparison.OrdinalIgnoreCase)
            ? volume.ExtractAll(directory)
            : volume.ExtractTo(directory, file);

        long bytes = 0;
        foreach (string relative in written)
        {
            bytes += volume.ReadFile(relative).Length;
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "extract").Prop("count", written.Length).Prop("bytes", bytes);
        json.BeginArray("written");
        foreach (string relative in written)
        {
            json.Value(relative);
        }

        json.EndArray();
        WriteDiagnostics(json, volume.Report.Diagnostics);
        json.EndObject();
        return json;
    }

    // =========================================================================================
    // prg
    // =========================================================================================

    static JsonOut Prg(List<string> arguments)
    {
        RequirePositional(arguments, 1, "prg <file>");
        byte[] bytes = File.ReadAllBytes(arguments[0]);
        PrgFile prg = PrgFile.Parse(bytes);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "prg");
        json.Prop("verdict", VerdictName(prg.Verdict));
        json.Prop("magic", prg.ObservedMagic.ToString("X4", CultureInfo.InvariantCulture));

        if (prg.Header is { } header)
        {
            json.BeginObject("header");
            json.Prop("textSize", header.Tsize).Prop("dataSize", header.Dsize)
                .Prop("bssSize", header.Bsize).Prop("symbolSize", header.Ssize)
                .Prop("reserved", header.Reserved).Prop("flags", header.Flags)
                .Prop("absFlag", header.AbsFlag).EndObject();

            json.BeginObject("segments");
            json.BeginObject("text").Prop("offset", PrgFile.HeaderLength).Prop("size", prg.Text.Length)
                .Prop("sha256", AnalysisHash.Sha256Hex(prg.Text)).EndObject();
            json.BeginObject("data").Prop("offset", (int)prg.DataOffset).Prop("size", prg.Data.Length)
                .Prop("sha256", AnalysisHash.Sha256Hex(prg.Data)).EndObject();
            json.BeginObject("bss").Prop("size", header.Bsize).EndObject();
            json.BeginObject("symbols").Prop("offset", (int)prg.SymbolsOffset)
                .Prop("size", header.Ssize).Prop("count", prg.Symbols.Length).EndObject();
            json.BeginObject("relocation").Prop("offset", (int)prg.RelocationOffsetFromHeader)
                .Prop("size", prg.RelocationStream.Length).EndObject();
            json.EndObject();
        }
        else
        {
            json.PropNull("header");
            json.PropNull("segments");
        }

        json.BeginArray("symbols");
        foreach (PrgSymbol symbol in prg.Symbols)
        {
            json.BeginObject();
            json.Prop("name", symbol.Name).Prop("type", (int)symbol.Type)
                .Prop("value", symbol.Value).Prop("section", symbol.Section.ToString().ToLowerInvariant());
            json.EndObject();
        }

        json.EndArray();

        json.BeginObject("relocations");
        json.Prop("absent", prg.RelocationsAbsent)
            .Prop("count", prg.Fixups.Length);
        json.BeginArray("fixups");
        foreach (uint fixup in prg.Fixups)
        {
            json.Value(fixup);
        }

        json.EndArray();
        json.EndObject();

        json.BeginArray("errors");
        foreach (PrgError error in prg.Errors)
        {
            json.BeginObject();
            json.Prop("kind", error.Kind).Prop("detail", error.Detail).EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static string VerdictName(PrgVerdict verdict) => verdict switch
    {
        PrgVerdict.Prg => "prg",
        PrgVerdict.NotPrg => "not-prg",
        _ => "short"
    };

    // =========================================================================================
    // disasm / cfg
    // =========================================================================================

    static JsonOut Disasm(List<string> arguments)
    {
        var parsed = ParseProgramArguments(arguments, "disasm <prg|bin> [--entry <addr>] [--base <addr>] [--symbols <sym|src>] [--json|--text]");
        bool textMode = parsed.TextMode;
        Cfg cfg = BuildCfg(parsed);
        Listing listing = TheST.Emulator.Analysis.Disassembly.Disassembly.FromInstructions(cfg.Instructions);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "disasm");
        json.Prop("format", textMode ? "text" : "json");
        json.Prop("base", Hex(parsed.BaseAddress));
        json.Prop("entry", Hex(parsed.EntryAddress));
        json.Prop("text", listing.Text);
        json.BeginArray("rows");
        foreach (Instruction instruction in listing.Rows)
        {
            json.BeginObject();
            json.Prop("address", Hex(instruction.Address));
            json.BeginArray("words");
            foreach (ushort word in instruction.Words)
            {
                json.Value(word.ToString("X4", CultureInfo.InvariantCulture));
            }

            json.EndArray();
            json.Prop("text", instruction.Text);
            json.Prop("family", instruction.Family.ToString());
            json.Prop("size", SizeToken(instruction.Size));
            if (instruction.Target is { } target)
            {
                json.Prop("target", Hex(target));
            }
            else
            {
                json.PropNull("target");
            }

            WriteAnnotations(json, instruction.Annotations);
            json.BeginArray("anchors");
            foreach (ListingAnnotation annotation in instruction.Annotations)
            {
                if (annotation.Kind == AnnotationKind.Symbol)
                {
                    json.Value(annotation.Name);
                }
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static JsonOut CfgVerb(List<string> arguments)
    {
        var parsed = ParseProgramArguments(arguments, "cfg <prg|bin> [--entry <addr>] [--base <addr>]");
        Cfg cfg = BuildCfg(parsed);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "cfg");
        json.Prop("base", Hex(parsed.BaseAddress));
        json.Prop("entry", Hex(parsed.EntryAddress));

        json.BeginArray("functions");
        foreach (CfgFunction function in cfg.Functions)
        {
            json.BeginObject();
            json.Prop("entry", Hex(function.Entry));
            json.BeginArray("blocks");
            foreach (uint block in function.Blocks)
            {
                json.Value(Hex(block));
            }

            json.EndArray();
            json.BeginArray("callees");
            foreach (uint callee in function.Callees)
            {
                json.Value(Hex(callee));
            }

            json.EndArray();
            json.BeginArray("strings");
            foreach (StringReference reference in function.Strings)
            {
                json.BeginObject();
                json.Prop("address", Hex(reference.Address)).Prop("text", reference.Text).EndObject();
            }

            json.EndArray();
            WriteAnnotations(json, function.Annotations);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("blocks");
        foreach (BasicBlock block in cfg.Blocks)
        {
            json.BeginObject();
            json.Prop("address", Hex(block.Address)).Prop("endAddress", Hex(block.EndAddress))
                .Prop("instructions", block.InstructionCount).Prop("terminator", block.Terminator).EndObject();
        }

        json.EndArray();

        json.BeginArray("edges");
        foreach (CfgEdge edge in cfg.Edges)
        {
            json.BeginObject();
            json.Prop("from", Hex(edge.From)).Prop("kind", EdgeKindName(edge.Kind));
            if (edge.To is { } to)
            {
                json.Prop("to", Hex(to));
            }
            else
            {
                json.PropNull("to");
            }

            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("jumpTables");
        foreach (JumpTable table in cfg.JumpTables)
        {
            json.BeginObject();
            json.Prop("address", Hex(table.Address)).Prop("entryWidth", table.EntryWidth)
                .Prop("entryCount", table.EntryCount);
            json.BeginArray("targets");
            foreach (uint target in table.Targets)
            {
                json.Value(Hex(target));
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();

        json.BeginObject("coverage");
        json.Prop("totalBytes", cfg.Coverage.TotalBytes).Prop("codeBytes", cfg.Coverage.CodeBytes)
            .Prop("dataBytes", cfg.Coverage.DataBytes).Prop("unknownBytes", cfg.Coverage.UnknownBytes)
            .EndObject();

        json.BeginArray("unknownRanges");
        foreach (CfgUnknownRange range in cfg.UnknownRanges)
        {
            json.BeginObject();
            json.Prop("address", Hex(range.Address))
                .Prop("endAddress", Hex(unchecked(range.Address + (uint)range.Bytes)))
                .Prop("bytes", range.Bytes).Prop("reason", range.Reason);
            json.EndObject();
        }

        json.EndArray();

        json.EndObject();
        return json;
    }

    // =========================================================================================
    // decompile / compile (#429, the reversible C)
    // =========================================================================================

    static ReverseC.Notation ParseNotation(string value) => value switch
    {
        "old" => ReverseC.Notation.Old,
        "v2" => ReverseC.Notation.V2,
        _ => throw new ArgumentException($"unknown notation '{value}': write old or v2")
    };

    static JsonOut DecompileVerb(List<string> arguments)
    {
        RequirePositional(arguments, 1,
            "decompile <prg|rom> [--base <addr>] [--symbols <sym>] [--src <src>] [--no-sugars] [--notation old|v2]");
        string path = arguments[0];
        uint loadBase = 0;
        uint? baseGiven = null;
        bool emitSugars = true;
        ReverseC.Notation notation = ReverseC.Notation.V2;
        string? symbolsPath = null;
        string? sourcePath = null;
        for (int i = 1; i < arguments.Count; i++)
        {
            if (arguments[i] == "--base")
            {
                loadBase = ParseAddress(Next(arguments, ref i, "--base"));
                baseGiven = loadBase;
            }
            else if (arguments[i] == "--symbols")
            {
                symbolsPath = Next(arguments, ref i, "--symbols");
                if (!File.Exists(symbolsPath))
                {
                    throw new FileNotFoundException($"symbol file not found: {symbolsPath}");
                }
            }
            else if (arguments[i] == "--src")
            {
                sourcePath = Next(arguments, ref i, "--src");
                if (!File.Exists(sourcePath))
                {
                    throw new FileNotFoundException($"source map not found: {sourcePath}");
                }
            }
            else if (arguments[i] == "--no-sugars")
            {
                emitSugars = false;
            }
            else if (arguments[i] == "--notation")
            {
                notation = ParseNotation(Next(arguments, ref i, "--notation"));
            }
            else
            {
                throw new ArgumentException(
                    $"unknown option '{arguments[i]}'; decompile <prg|rom> [--base <addr>] [--symbols <sym>] [--src <src>] [--no-sugars] [--notation old|v2]");
            }
        }

        byte[] bytes = File.ReadAllBytes(path);
        bool looksPrg = bytes.Length >= 2 && bytes[0] == 0x60 && bytes[1] == 0x1A;
        ReverseC.DecompiledProject decompiled;
        if (looksPrg)
        {
            if (symbolsPath is not null || sourcePath is not null)
            {
                throw new ArgumentException("decompile --symbols names a ROM image; a PRG's names come from its relocations");
            }

            decompiled = ReverseC.Decompiler.Decompile(bytes, loadBase, emitSugars, notation);
        }
        else
        {
            if (baseGiven is null)
            {
                throw new ArgumentException("decompile <rom> needs --base <addr> (the image's load address, e.g. 0x00E00000)");
            }

            SymbolTable? symbols = symbolsPath is null ? null : SymbolTable.LoadFile(symbolsPath, sourcePath);
            decompiled = ReverseC.Decompiler.DecompileRom(bytes, loadBase, symbols, emitSugars, notation);
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "decompile").Prop("schema", ReverseC.ProjectDocument.Schema);
        var document = new ReverseC.ProjectDocument(decompiled.Manifest, decompiled.Declarations, decompiled.Statements,
            decompiled.Census);
        document.Write(json);
        json.EndObject();
        return json;
    }

    static JsonOut CompileVerb(List<string> arguments)
    {
        if (arguments.Count < 2 || arguments[0] != "--verify")
        {
            throw new ArgumentException("compile needs --verify <project>");
        }

        ReverseC.ProjectDocument project = ReverseC.ProjectDocument.Open(arguments[1]);
        ReverseC.RoundTripReport report = ReverseC.RoundTrip.Verify(project);

        var json = new JsonOut();
        json.BeginObject();
        if (report.CompileError is { } error)
        {
            json.Prop("ok", false).Prop("verb", "compile").Prop("verify", true)
                .Prop("error", error.Locate()).Prop("where", "compile");
            json.EndObject();
            return json;
        }

        if (report.Equal)
        {
            json.Prop("ok", true).Prop("verb", "compile").Prop("verify", true);
        }
        else
        {
            string detail = report.First is { } first
                ? $"round trip differs: {first.Segment} at {(first.Address is { } address ? Hex(address) : $"file offset 0x{first.FileOffset:X}")}" +
                  (first.Line > 0 ? $" (line {first.Line})" : string.Empty) + $": expected {first.Expected}, actual {first.Actual}"
                : "round trip differs";
            json.Prop("ok", false).Prop("verb", "compile").Prop("verify", true)
                .Prop("error", detail).Prop("where", "verify");
        }

        report.Write(json);
        ReverseC.CompileResult compiled = report.Compiled!;
        json.BeginObject("rebuilt");
        json.Prop("textSha256", AnalysisHash.Sha256Hex(compiled.Text))
            .Prop("dataSha256", AnalysisHash.Sha256Hex(compiled.Data))
            .Prop("relocationsSha256", AnalysisHash.Sha256Hex(compiled.RelocationStream))
            .Prop("headerSha256", AnalysisHash.Sha256Hex(compiled.Header))
            .Prop("prgSha256", AnalysisHash.Sha256Hex(compiled.Prg));
        if (project.Manifest.IsRom)
        {
            json.Prop("romSha256", AnalysisHash.Sha256Hex(compiled.Prg));
        }

        json.EndObject();
        json.EndObject();
        return json;
    }

    // =========================================================================================
    // library (#442 S7): the Atari ST standard library — TOS calls, chip registers, vectors
    // =========================================================================================

    static JsonOut LibraryVerb(List<string> arguments)
    {
        string section = "calls";
        string? family = null;
        int index = 0;
        if (index < arguments.Count && !arguments[index].StartsWith("--", StringComparison.Ordinal))
        {
            section = arguments[index++].ToLowerInvariant();
        }

        while (index < arguments.Count)
        {
            if (arguments[index] == "--family" && index + 1 < arguments.Count)
            {
                family = arguments[++index];
            }
            else
            {
                throw new ArgumentException($"unknown option '{arguments[index]}'; library [calls|registers|vectors] [--family <F>]");
            }

            index++;
        }

        if (section is not ("calls" or "registers" or "vectors"))
        {
            throw new ArgumentException($"unknown library section '{section}'; expected calls, registers or vectors");
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "library").Prop("section", section);
        if (family is not null)
        {
            json.Prop("family", family);
        }
        else
        {
            json.PropNull("family");
        }

        if (section == "calls")
        {
            var selected = new List<TrapRow>();
            foreach (TrapRow row in TrapTable.Rows)
            {
                if (family is null || string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase))
                {
                    selected.Add(row);
                }
            }

            json.Prop("count", selected.Count);
            json.BeginArray("rows");
            foreach (TrapRow row in selected)
            {
                json.BeginObject();
                json.Prop("trap", row.Trap).Prop("family", row.Family).Prop("selector", row.Selector)
                    .Prop("selectorText", row.Trap == 14
                        ? row.Selector.ToString(CultureInfo.InvariantCulture)
                        : "0x" + row.Selector.ToString("X2", CultureInfo.InvariantCulture))
                    .Prop("name", row.Name).Prop("notes", row.Notes)
                    .Prop("signature", row.Signature).Prop("arguments", row.Arguments)
                    .Prop("result", row.Result).Prop("clobbers", row.Clobbers)
                    .Prop("provenance", row.Provenance);
                json.EndObject();
            }

            json.EndArray();
            json.BeginArray("conventions");
            foreach (TrapConvention convention in TrapTable.Conventions)
            {
                json.BeginObject();
                json.Prop("trap", convention.Trap).Prop("family", convention.Family)
                    .Prop("selector", convention.Selector).Prop("arguments", convention.Arguments)
                    .Prop("result", convention.Result).Prop("clobbers", convention.Clobbers)
                    .Prop("provenance", convention.Provenance);
                json.EndObject();
            }

            json.EndArray();
        }
        else if (section == "registers")
        {
            var selected = new List<HardwareRegisterRow>();
            foreach (HardwareRegisterRow row in HardwareRegisters.Rows)
            {
                if (family is null || string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase))
                {
                    selected.Add(row);
                }
            }

            json.Prop("count", selected.Count);
            json.BeginArray("rows");
            foreach (HardwareRegisterRow row in selected)
            {
                json.BeginObject();
                json.Prop("start", Addr(row.Start)).Prop("end", Addr(row.End))
                    .Prop("name", row.Name).Prop("family", row.Family).Prop("widthBits", row.WidthBits)
                    .Prop("direction", row.Direction).Prop("fields", row.Fields)
                    .Prop("source", row.Source).Prop("reset", row.Reset)
                    .Prop("notes", row.Notes).Prop("provenance", row.Provenance);
                json.EndObject();
            }

            json.EndArray();
            json.BeginArray("psgRegisters");
            foreach (PsgRegisterRow row in HardwareRegisters.PsgRegisters)
            {
                json.BeginObject();
                json.Prop("index", row.Index).Prop("name", row.Name).Prop("fields", row.Fields);
                json.EndObject();
            }

            json.EndArray();
            json.BeginArray("mfpSources");
            foreach (MfpSourceRow row in HardwareRegisters.MfpSources)
            {
                json.BeginObject();
                json.Prop("source", row.Source).Prop("register", row.Register).Prop("bit", row.Bit)
                    .Prop("name", row.Name).Prop("line", row.Line).Prop("producer", row.Producer)
                    .Prop("enable", row.Enable).Prop("ack", row.Ack).Prop("vector", row.Vector)
                    .Prop("vectorSlot", Addr(row.VectorSlot));
                json.EndObject();
            }

            json.EndArray();
        }
        else
        {
            var selected = new List<LowMemoryRow>();
            foreach (LowMemoryRow row in LowMemoryMap.Rows)
            {
                if (family is null || string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase))
                {
                    selected.Add(row);
                }
            }

            json.Prop("count", selected.Count);
            json.BeginArray("rows");
            foreach (LowMemoryRow row in selected)
            {
                json.BeginObject();
                json.Prop("address", Addr(row.Address)).Prop("name", row.Name).Prop("isVector", row.IsVector)
                    .Prop("family", row.Family).Prop("notes", row.Notes)
                    .Prop("source", row.Source).Prop("enable", row.Enable)
                    .Prop("ack", row.Ack).Prop("handler", row.Handler)
                    .Prop("provenance", row.Provenance);
                json.EndObject();
            }

            json.EndArray();
            json.Prop("handlerConvention", LowMemoryMap.HandlerConvention);
        }

        json.EndObject();
        return json;
    }

    static string Addr(uint value) => value.ToString("X6", CultureInfo.InvariantCulture);

    static void WriteAnnotations(JsonOut json, ImmutableArray<ListingAnnotation> annotations)
    {
        json.BeginArray("annotations");
        foreach (ListingAnnotation annotation in annotations)
        {
            json.BeginObject();
            json.Prop("kind", annotation.Kind.ToString().ToLowerInvariant()).Prop("name", annotation.Name);
            if (annotation.Detail is { Length: > 0 } detail)
            {
                json.Prop("detail", detail);
            }
            else
            {
                json.PropNull("detail");
            }

            json.EndObject();
        }

        json.EndArray();
    }

    sealed class ProgramArguments
    {
        public string Path = string.Empty;
        public uint? Base;
        public uint? Entry;
        public string? SymbolsPath;
        public bool TextMode;
        public uint BaseAddress;
        public uint EntryAddress;
    }

    static ProgramArguments ParseProgramArguments(List<string> arguments, string usage)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(usage);
        }

        var parsed = new ProgramArguments { Path = arguments[0] };
        for (int i = 1; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            switch (argument)
            {
                case "--base":
                    parsed.Base = ParseAddress(Next(arguments, ref i, "--base"));
                    break;
                case "--entry":
                    parsed.Entry = ParseAddress(Next(arguments, ref i, "--entry"));
                    break;
                case "--symbols":
                    parsed.SymbolsPath = Next(arguments, ref i, "--symbols");
                    if (!File.Exists(parsed.SymbolsPath))
                    {
                        throw new FileNotFoundException($"symbol file not found: {parsed.SymbolsPath}");
                    }

                    break;
                case "--json":
                    parsed.TextMode = false;
                    break;
                case "--text":
                    parsed.TextMode = true;
                    break;
                default:
                    throw new ArgumentException($"unknown option '{argument}'; {usage}");
            }
        }

        return parsed;
    }

    static Cfg BuildCfg(ProgramArguments parsed)
    {
        byte[] bytes = File.ReadAllBytes(parsed.Path);
        SymbolTable? symbols = parsed.SymbolsPath is null ? null : SymbolTable.LoadFile(parsed.SymbolsPath);
        bool looksPrg = bytes.Length >= 2 && bytes[0] == 0x60 && bytes[1] == 0x1A;
        if (looksPrg)
        {
            PrgFile prg = PrgFile.Parse(bytes);
            if (prg.Verdict != PrgVerdict.Prg)
            {
                throw new ArgumentException("the file begins $601A but is shorter than a PRG header");
            }

            uint loadBase = parsed.Base ?? 0;
            uint entry = parsed.Entry ?? prg.EntryAddress(loadBase);
            parsed.BaseAddress = loadBase;
            parsed.EntryAddress = entry;
            PrgRelocatedImage relocated = prg.ApplyRelocations(loadBase);
            // The CFG is built from the code seeds the shared pointer gate accepts: a relocated
            // pointer into data is not a function (the decompiler reads the same gate).
            (List<uint> codeSeeds, _) = ControlFlow.RelocatedPointerTargets(prg, relocated, loadBase);
            List<uint> seeds = codeSeeds;
            return ControlFlow.Build(relocated.Bytes, loadBase, entry, symbols, seeds);
        }
        else
        {
            uint baseAddress = parsed.Base ?? 0;
            uint entry = parsed.Entry ?? baseAddress;
            parsed.BaseAddress = baseAddress;
            parsed.EntryAddress = entry;
            // A raw image (a ROM): the symbol table's own text addresses inside the image are code
            // seeds — RAM sysvars below the base never seed anything.
            var seeds = new List<uint>();
            if (symbols is not null)
            {
                foreach (SymbolEntry entryRow in symbols.Entries)
                {
                    if (entryRow.Type == "T" && entryRow.Address >= baseAddress &&
                        (long)entryRow.Address + 2 <= (long)baseAddress + bytes.Length &&
                        ((entryRow.Address - baseAddress) & 1) == 0)
                    {
                        seeds.Add(entryRow.Address);
                    }
                }
            }

            return ControlFlow.Build(bytes, baseAddress, entry, symbols, seeds);
        }
    }

    static string Next(List<string> arguments, ref int index, string option)
    {
        if (index + 1 >= arguments.Count)
        {
            throw new ArgumentException($"{option} needs a value");
        }

        return arguments[++index];
    }

    static uint ParseAddress(string text)
    {
        string value = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        if (!uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address))
        {
            throw new ArgumentException($"'{text}' is not a hexadecimal address");
        }

        return address;
    }

    static string Hex(uint value) => value.ToString("X8", CultureInfo.InvariantCulture);

    static string SizeToken(int size) => size switch { 0 => "b", 1 => "w", 2 => "l", _ => "b" };

    static string EdgeKindName(CfgEdgeKind kind) => kind switch
    {
        CfgEdgeKind.Fallthrough => "fallthrough",
        CfgEdgeKind.BranchTaken => "branch-taken",
        CfgEdgeKind.BranchNotTaken => "branch-not-taken",
        CfgEdgeKind.Call => "call",
        CfgEdgeKind.Return => "return",
        _ => "jump-table"
    };

    static void RequirePositional(List<string> arguments, int count, string usage)
    {
        if (arguments.Count < count || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(usage);
        }
    }
}
