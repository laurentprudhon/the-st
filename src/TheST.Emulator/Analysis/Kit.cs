using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Analysis.Session;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;

namespace TheST.Emulator.Analysis;

/// <summary>
/// The agent kit's remaining verbs (#431 S6, <c>design/analysis-toolchain.md</c> §7): <c>run</c> (the
/// machine's loading phases from the sector ledger, with dumps at breakpoints), <c>session</c> (the
/// session store: show, lint, merge — the evidence rule of §5.6) and <c>init</c> (the decompiled
/// project's shape of §7.3, with its one-command <c>verify</c>).
/// </summary>
public static partial class Cli
{
    // =========================================================================================
    // run <image> [--rom <file>] [--frames N] [--until <ticks>] [--break <descriptor>] [--dump <addr>:<len>]...
    // =========================================================================================

    static JsonOut RunVerb(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "run needs a disk image: run <image> [--rom <file>] [--frames N] [--until <ticks>] [--break <descriptor>] [--dump <addr>:<len>]...");
        }

        string imagePath = arguments[0];
        string romPath = "roms/emutos-1.4/etos256uk.img";
        int? frames = null;
        long? until = null;
        string? breakDescriptor = null;
        var dumps = new List<(uint Address, int Length)>();
        for (int index = 1; index < arguments.Count; index++)
        {
            string option = arguments[index];
            switch (option)
            {
                case "--rom":
                    romPath = Next(arguments, ref index, "--rom");
                    break;
                case "--frames":
                {
                    string text = Next(arguments, ref index, "--frames");
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count <= 0)
                    {
                        throw new ArgumentException($"--frames '{text}' is not a positive frame count");
                    }

                    frames = count;
                    break;
                }

                case "--until":
                {
                    string text = Next(arguments, ref index, "--until");
                    if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long instant) || instant <= 0)
                    {
                        throw new ArgumentException($"--until '{text}' is not a positive machine instant");
                    }

                    until = instant;
                    break;
                }

                case "--break":
                    breakDescriptor = Next(arguments, ref index, "--break");
                    break;
                case "--dump":
                    dumps.Add(ParseDumpSpec(Next(arguments, ref index, "--dump")));
                    break;
                default:
                    throw new ArgumentException(
                        $"unknown run option '{option}'; run <image> [--rom <file>] [--frames N] [--until <ticks>] [--break <descriptor>] [--dump <addr>:<len>]...");
            }
        }

        if (!File.Exists(romPath))
        {
            throw new FileNotFoundException($"no ROM image at {romPath}; pass --rom <file>");
        }

        int frameCount = frames ?? 800;
        long endInstant = until ?? checked(frameCount * TheST.Machine.Ticks.Frame);

        byte[] rom = File.ReadAllBytes(romPath);
        LoadedImage loaded = DiskImageLoader.Open(imagePath);
        VolumeReport volumeReport = Volume.Open(loaded).Report;

        var machine = new TheST.Machine.Machine(TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);
        machine.Disk.Drive(0).Insert(loaded.Media, 0);
        machine.Start();
        var debugger = new MachineDebugger(machine.Engine, machine.View);

        if (breakDescriptor is not null)
        {
            if (!CommandSet.TryParseBreakDescriptor(machine, breakDescriptor, out global::TheST.Machine.BreakCondition? armed, out string? refusal))
            {
                throw new ArgumentException(refusal);
            }

            debugger.StopWhen = armed;
        }

        long stopped = debugger.RunTo(endInstant);
        bool paused = machine.Engine.Paused;

        var phases = debugger.Disk.Phases;
        var ledger = debugger.Disk.Ledger;

        uint screenBase = 0;
        bool screenBaseRead = true;
        try
        {
            screenBase = debugger.Memory.ScreenBase;
        }
        catch (ArgumentOutOfRangeException)
        {
            screenBaseRead = false;
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "run");
        json.BeginObject("image");
        json.Prop("name", Path.GetFileName(imagePath))
            .Prop("format", volumeReport.Format.ToString().ToLowerInvariant());
        json.EndObject();
        json.Prop("frames", frameCount).Prop("until", endInstant).Prop("reached", stopped);
        json.BeginObject("stopped");
        if (breakDescriptor is null)
        {
            json.PropNull("condition");
        }
        else
        {
            json.Prop("condition", breakDescriptor);
        }

        json.Prop("paused", paused);
        json.EndObject();

        json.Prop("sectorReads", ledger.Rows.Length);
        json.BeginArray("phases");
        foreach (PhaseRow phase in phases)
        {
            json.BeginObject();
            json.Prop("phase", phase.Phase).Prop("pc", Hex(phase.Pc)).Prop("drive", phase.Drive)
                .Prop("dmaStart", Hex(phase.DmaStart)).Prop("dmaEnd", Hex(phase.DmaEnd))
                .Prop("length", phase.Length).Prop("reads", phase.Reads)
                .Prop("firstInstant", phase.FirstInstant).Prop("lastInstant", phase.LastInstant);
            json.BeginArray("tracks");
            foreach (int track in phase.Tracks)
            {
                json.Value(track);
            }

            json.EndArray();
            json.BeginArray("sides");
            foreach (int side in phase.Sides)
            {
                json.Value(side);
            }

            json.EndArray();
            json.BeginArray("sectors");
            foreach (int sector in phase.Sectors)
            {
                json.Value(sector);
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();

        json.BeginObject("video");
        json.Prop("mode", debugger.Video.Mode switch
        {
            ScreenMode.Medium => "medium",
            ScreenMode.Mono => "mono",
            _ => "low"
        });
        if (screenBaseRead)
        {
            json.Prop("screenBase", Hex(screenBase));
        }
        else
        {
            json.PropNull("screenBase");
        }

        json.BeginArray("palette");
        foreach (ushort colour in debugger.Video.Palettes)
        {
            json.Value(colour.ToString("X4", CultureInfo.InvariantCulture));
        }

        json.EndArray();
        json.EndObject();

        json.BeginArray("dumps");
        foreach ((uint address, int length) in dumps)
        {
            byte[] bytes = debugger.Memory.Dump(address, length);
            json.BeginObject();
            json.Prop("at", stopped).Prop("address", Hex(address)).Prop("length", length)
                .Prop("bytes", Convert.ToHexString(bytes).ToLowerInvariant())
                .Prop("ascii", debugger.Memory.Ascii(address, length));
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static (uint Address, int Length) ParseDumpSpec(string text)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == text.Length - 1)
        {
            throw new ArgumentException($"--dump '{text}' is not '<addr>:<len>'");
        }

        uint address = ParseAddress(text[..colon]);
        if (!int.TryParse(text[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int length) ||
            length < 1 || length > 65_536)
        {
            throw new ArgumentException($"--dump '{text}': length is not a count in 1…65536");
        }

        return (address, length);
    }

    static JsonOut StoreLintVerb(string storeDirectory)
    {
        string analyses = Path.Combine(storeDirectory, "analyses");
        string[] files = Directory.Exists(analyses)
            ? Directory.GetFiles(analyses, "*.json").OrderBy(path => path, StringComparer.Ordinal).ToArray()
            : [];
        int total = 0;
        int accepted = 0;
        var flagged = new List<(string Document, SessionFlag Flag)>();
        foreach (string file in files)
        {
            SessionDocument document = SessionStore.Parse(File.ReadAllText(file));
            SessionLint verdict = SessionStore.Lint(document);
            total += document.Names.Length;
            accepted += document.Names.Length - verdict.Flagged.Length;
            foreach (SessionFlag flag in verdict.Flagged)
            {
                flagged.Add((document.Id, flag));
            }
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "session").Prop("action", "store-lint")
            .Prop("documents", files.Length).Prop("names", total).Prop("accepted", accepted)
            .Prop("clean", flagged.Count == 0);
        json.BeginArray("flagged");
        foreach ((string document, SessionFlag flag) in flagged)
        {
            json.BeginObject();
            json.Prop("document", document).Prop("address", flag.Address).Prop("name", flag.Name).Prop("reason", flag.Reason);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    // =========================================================================================
    // session <image> [--store <dir>] [--lint] [--merge <file>]
    // =========================================================================================

    static JsonOut SessionVerb(List<string> arguments)
    {
        bool lint = false;
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            // Store-wide lint: session --store <dir> --lint (no image) checks every analysis in the store.
            string? directory = null;
            for (int index = 0; index < arguments.Count; index++)
            {
                switch (arguments[index])
                {
                    case "--store":
                        directory = Next(arguments, ref index, "--store");
                        break;
                    case "--lint":
                        lint = true;
                        break;
                    default:
                        throw new ArgumentException($"unknown session option '{arguments[index]}'; session <image> [--store <dir>] [--lint] [--merge <file>] or session --store <dir> --lint");
                }
            }

            if (!lint || directory is null)
            {
                throw new ArgumentException("session needs an image: session <image> [--store <dir>] [--lint] [--merge <file>], or session --store <dir> --lint for the whole store");
            }

            return StoreLintVerb(directory);
        }

        string imagePath = arguments[0];
        string storeDirectory = Path.Combine(AppContext.BaseDirectory, "store");
        string? mergePath = null;
        var derives = new List<string>();
        for (int index = 1; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--store":
                    storeDirectory = Next(arguments, ref index, "--store");
                    break;
                case "--lint":
                    lint = true;
                    break;
                case "--merge":
                    mergePath = Next(arguments, ref index, "--merge");
                    break;
                case "--derive":
                    derives.Add(Next(arguments, ref index, "--derive"));
                    break;
                default:
                    throw new ArgumentException($"unknown session option '{arguments[index]}'; session <image> [--store <dir>] [--lint] [--merge <file>] [--derive <file>]...");
            }
        }

        if (lint && mergePath is not null)
        {
            throw new ArgumentException("session takes --lint or --merge <file>, not both");
        }

        if (derives.Count > 0 && (lint || mergePath is not null))
        {
            throw new ArgumentException("session takes --derive <file> with the image alone (no --lint, no --merge)");
        }

        byte[] bytes = File.ReadAllBytes(imagePath);
        string id = SessionStore.IdOf(bytes);
        string sha256 = SessionStore.Sha256Of(bytes);
        LoadedImage loaded = DiskImageLoader.Open(imagePath);
        string format = Volume.Open(loaded).Report.Format.ToString().ToLowerInvariant();

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "session");

        if (lint)
        {
            SessionDocument document = SessionStore.Load(storeDirectory, id, sha256, format, out bool present);
            SessionLint verdict = SessionStore.Lint(document);
            json.Prop("action", "lint");
            WriteSessionImage(json, document);
            json.Prop("present", present).Prop("names", document.Names.Length)
                .Prop("accepted", document.Names.Length - verdict.Flagged.Length)
                .Prop("clean", verdict.Clean);
            json.BeginArray("flagged");
            foreach (SessionFlag flag in verdict.Flagged)
            {
                json.BeginObject();
                json.Prop("address", flag.Address).Prop("name", flag.Name).Prop("reason", flag.Reason);
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
            return json;
        }

        if (derives.Count > 0)
        {
            // --derive <file>...: the images this one produced — their content ids, recorded in this
            // document so a project decompiled from one of them lands its names here (#606).
            SessionDocument document = SessionStore.Load(storeDirectory, id, sha256, format, out bool present);
            var added = new List<SessionDerived>();
            foreach (string derivePath in derives)
            {
                if (!File.Exists(derivePath))
                {
                    throw new FileNotFoundException($"derive: no file at '{Path.GetFileName(derivePath)}'");
                }

                byte[] derivedBytes = File.ReadAllBytes(derivePath);
                string derivedId = SessionStore.IdOf(derivedBytes);
                string derivedSha256 = SessionStore.Sha256Of(derivedBytes);
                if (string.Equals(derivedSha256, sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"derive: '{Path.GetFileName(derivePath)}' is the session's own image");
                }

                SessionDerived? known = document.Derived.FirstOrDefault(item =>
                    string.Equals(item.Id, derivedId, StringComparison.OrdinalIgnoreCase));
                if (known is not null)
                {
                    if (!string.Equals(known.Sha256, derivedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ArgumentException($"derive: image {derivedId} is already listed with sha256 {known.Sha256}");
                    }

                    continue;
                }

                var row = new SessionDerived(derivedId, derivedSha256, derivedBytes.Length);
                document = document with { Derived = [.. document.Derived, row] };
                added.Add(row);
            }

            if (added.Count > 0)
            {
                SessionLint verdict = SessionStore.Lint(document);
                if (!verdict.Clean)
                {
                    throw new ReverseCException("derive", "store", 0,
                        "the store lint flags the derived row: " + string.Join("; ", verdict.Flagged.Select(flag => flag.Name + ": " + flag.Reason)));
                }

                SessionStore.Save(storeDirectory, document);
            }

            json.Prop("action", "derive").Prop("present", present);
            WriteSessionImage(json, document);
            json.BeginArray("derived");
            foreach (SessionDerived row in document.Derived)
            {
                json.BeginObject();
                json.Prop("id", row.Id).Prop("sha256", row.Sha256).Prop("bytes", row.Bytes);
                json.EndObject();
            }

            json.EndArray();
            json.Prop("added", added.Count);
            json.EndObject();
            return json;
        }

        if (mergePath is not null)
        {
            SessionDocument into = SessionStore.Load(storeDirectory, id, sha256, format, out bool present);
            SessionDocument other = SessionStore.Parse(File.ReadAllText(mergePath));
            if (!string.Equals(other.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"merge: '{Path.GetFileName(mergePath)}' is the analysis of image {other.Id}, not {id}");
            }

            SessionDocument merged = SessionStore.Merge(into, other, out SessionMerge report);
            SessionStore.Save(storeDirectory, merged);
            json.Prop("action", "merge");
            WriteSessionImage(json, merged);
            json.Prop("present", present).Prop("names", merged.Names.Length)
                .Prop("added", report.Added.Length).Prop("kept", report.Kept.Length)
                .Prop("conflicts", report.Conflicts.Length);
            json.BeginArray("conflicting");
            foreach ((SessionName existing, SessionName proposed) in report.Conflicts)
            {
                json.BeginObject();
                json.Prop("address", proposed.Address)
                    .Prop("existing", existing.Name).Prop("proposed", proposed.Name);
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
            return json;
        }

        {
            SessionDocument document = SessionStore.Load(storeDirectory, id, sha256, format, out bool present);
            json.Prop("action", "show").Prop("present", present);
            WriteSessionImage(json, document);
            json.BeginObject("document");
            json.BeginArray("names");
            foreach (SessionName name in document.Names)
            {
                json.BeginObject();
                json.Prop("address", name.Address).Prop("name", name.Name)
                    .Prop("kind", name.Kind).Prop("evidence", name.Evidence);
                json.EndObject();
            }

            json.EndArray();
            json.BeginArray("comments");
            WriteSessionNotes(json, document.Comments);
            json.BeginArray("labels");
            WriteSessionNotes(json, document.Labels);
            json.BeginArray("findings");
            foreach (SessionFinding finding in document.Findings)
            {
                json.BeginObject();
                json.Prop("title", finding.Title).Prop("detail", finding.Detail);
                json.EndObject();
            }

            json.EndArray();
            json.BeginArray("notes");
            foreach (string note in document.Notes)
            {
                json.Value(note);
            }

            json.EndArray();
            json.BeginArray("phases");
            foreach (string phase in document.Phases)
            {
                json.Value(phase);
            }

            json.EndArray();
            json.EndObject();
            json.EndObject();
            return json;
        }
    }

    static void WriteSessionImage(JsonOut json, SessionDocument document)
    {
        json.BeginObject("image");
        json.Prop("id", document.Id).Prop("sha256", document.Sha256).Prop("format", document.Format);
        json.EndObject();
    }

    static void WriteSessionNotes(JsonOut json, ImmutableArray<SessionNote> notes)
    {
        foreach (SessionNote note in notes)
        {
            json.BeginObject();
            json.Prop("address", note.Address).Prop("text", note.Text);
            json.EndObject();
        }

        json.EndArray();
    }

    // =========================================================================================
    // init <dir> --prg <file> [--base <addr>] [--disks <image>]... [--skill-source <dir>]
    // =========================================================================================

    static JsonOut InitVerb(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "init needs a directory: init <dir> --prg <file> | --rom <file> --base <addr> [--symbols <sym>] [--src <src>] [--no-sugars] [--disks <image>]... [--skill-source <dir>]");
        }

        string directory = arguments[0];
        string? prgPath = null;
        string? romPath = null;
        string? symbolsPath = null;
        string? sourcePath = null;
        uint loadBase = 0;
        bool baseGiven = false;
        bool emitSugars = true;
        ReverseC.Notation notation = ReverseC.Notation.V2;
        string skillSource = Path.Combine(".hermes", "skills", "the-st-disk-analysis");
        var disks = new List<string>();
        for (int index = 1; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--prg":
                    prgPath = Next(arguments, ref index, "--prg");
                    break;
                case "--rom":
                    romPath = Next(arguments, ref index, "--rom");
                    break;
                case "--symbols":
                    symbolsPath = Next(arguments, ref index, "--symbols");
                    break;
                case "--src":
                    sourcePath = Next(arguments, ref index, "--src");
                    break;
                case "--base":
                    loadBase = ParseAddress(Next(arguments, ref index, "--base"));
                    baseGiven = true;
                    break;
                case "--no-sugars":
                    emitSugars = false;
                    break;
                case "--notation":
                    notation = ParseNotation(Next(arguments, ref index, "--notation"));
                    break;
                case "--disks":
                    disks.Add(Next(arguments, ref index, "--disks"));
                    break;
                case "--skill-source":
                    skillSource = Next(arguments, ref index, "--skill-source");
                    break;
                default:
                    throw new ArgumentException(
                        $"unknown init option '{arguments[index]}'; init <dir> --prg <file> | --rom <file> --base <addr> [--symbols <sym>] [--src <src>] [--no-sugars] [--disks <image>]... [--skill-source <dir>]");
            }
        }

        if ((prgPath is null) == (romPath is null))
        {
            throw new ArgumentException("init needs exactly one of --prg <file> (a GEMDOS program) or --rom <file> (a ROM image)");
        }

        if (romPath is not null && !baseGiven)
        {
            throw new ArgumentException("init --rom needs --base <addr> (the image's load address, e.g. 0x00E00000)");
        }

        if (prgPath is not null && (symbolsPath is not null || sourcePath is not null))
        {
            throw new ArgumentException("init --symbols names a ROM image; a PRG's names come from its relocations");
        }

        if (File.Exists(Path.Combine(directory, "project.json")))
        {
            throw new InvalidOperationException($"init: '{Path.GetFileName(directory)}' already holds a project (project.json exists)");
        }

        if (!Directory.Exists(skillSource))
        {
            throw new DirectoryNotFoundException(
                $"init: no skill at '{skillSource}'; run from the-st's root or pass --skill-source <dir>");
        }

        string inputPath = (prgPath ?? romPath)!;
        bool isRom = romPath is not null;
        byte[] inputBytes = File.ReadAllBytes(inputPath);
        DecompiledProject decompiled;
        if (isRom)
        {
            if (symbolsPath is not null && !File.Exists(symbolsPath))
            {
                throw new FileNotFoundException($"symbol file not found: {symbolsPath}");
            }

            if (sourcePath is not null && !File.Exists(sourcePath))
            {
                throw new FileNotFoundException($"source map not found: {sourcePath}");
            }

            SymbolTable? symbols = symbolsPath is null ? null : SymbolTable.LoadFile(symbolsPath, sourcePath);
            decompiled = Decompiler.DecompileRom(inputBytes, loadBase, symbols, emitSugars, notation);
        }
        else
        {
            decompiled = Decompiler.Decompile(inputBytes, loadBase, emitSugars, notation);
        }

        string inputKind = isRom ? "rom" : "prg";

        foreach (string sub in new[] { "disks", "decl", "src", "assets", "analysis", "skills" })
        {
            Directory.CreateDirectory(Path.Combine(directory, sub));
        }

        // decl/: machine.h is the machine's own objects block; declarations.c is what the compiler reads
        // (that block, then every placed datum).
        File.WriteAllText(Path.Combine(directory, "decl", "machine.h"), MachineObjects.Header());
        File.WriteAllText(Path.Combine(directory, "decl", "declarations.c"), decompiled.Declarations);
        File.WriteAllText(Path.Combine(directory, "src", "statements.c"), decompiled.Statements);

        // project.json: the manifest (original bytes; header fields and relocation set for a PRG, the
        // whole image for a ROM) and the input's identity.
        var project = new JsonOut();
        project.BeginObject();
        project.Prop("schema", "the-st/project/1");
        project.BeginObject(inputKind);
        project.Prop("name", Path.GetFileName(inputPath))
            .Prop("sha256", AnalysisHash.Sha256Hex(inputBytes))
            .Prop("bytes", inputBytes.Length)
            .Prop("base", Hex(loadBase));
        project.EndObject();
        decompiled.Manifest.Write(project);
        project.EndObject();
        File.WriteAllText(Path.Combine(directory, "project.json"), project.ToString() + "\n");

        // verify: one command, compile --verify over this directory; the gate every change passes.
        string verifyPath = Path.Combine(directory, "verify");
        File.WriteAllText(verifyPath,
            "#!/bin/sh\n" +
            "# verify — one command: compile --verify this decompiled project.\n" +
            "# Needs the-st's analysis-cli on PATH (or ANALYSIS_CLI set to its path).\n" +
            "set -e\n" +
            "here=$(cd \"$(dirname \"$0\")\" && pwd)\n" +
            "exec \"${ANALYSIS_CLI:-analysis-cli}\" compile --verify \"$here\"\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(verifyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                            UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                                            UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }

        // skills/: the the-st-disk-analysis skill copied, never vendored code.
        string skillTarget = Path.Combine(directory, "skills", "the-st-disk-analysis");
        if (Directory.Exists(skillTarget))
        {
            Directory.Delete(skillTarget, recursive: true);
        }

        CopyTree(skillSource, skillTarget);

        foreach (string disk in disks)
        {
            if (!File.Exists(disk))
            {
                throw new FileNotFoundException($"init: no disk image at '{Path.GetFileName(disk)}'");
            }

            File.Copy(disk, Path.Combine(directory, "disks", Path.GetFileName(disk)), overwrite: true);
        }

        RoundTripReport verify = RoundTrip.Verify(ProjectDocument.Open(directory));

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "init");
        json.BeginObject(inputKind);
        json.Prop("name", Path.GetFileName(inputPath))
            .Prop("sha256", AnalysisHash.Sha256Hex(inputBytes))
            .Prop("bytes", inputBytes.Length)
            .Prop("base", Hex(loadBase));
        json.EndObject();
        decompiled.Census.Write(json);
        WriteVerify(json, verify);
        json.EndObject();
        return json;
    }

    static void WriteVerify(JsonOut json, RoundTripReport report)
    {
        json.BeginObject("verify");
        json.Prop("equal", report.Equal);
        if (report.CompileError is { } error)
        {
            json.Prop("error", error.Locate());
        }

        json.EndObject();
    }

    static void CopyTree(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
