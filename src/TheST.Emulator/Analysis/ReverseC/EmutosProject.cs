using System.Collections.Immutable;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// One statement of the reversible C project placed at its address: the line of the project's
/// statements file it sits on, its function's name and entry, its source text and its byte length.
/// </summary>
public sealed record EmutosStatement(uint Address, int Length, int Line, string Function, uint FunctionEntry, string Text);

/// <summary>
/// The reversible C project as the debugger's index: the PC looks up the placed statement at its
/// address and gets the TOS function's name and the statement's line in <c>src/statements.c</c>.
/// Built from the project document through the compiler's own layout (one pass, no optimisation) and
/// checked to be a bijection: every statement has its own address and its own line, so address and
/// line name each other (<see cref="At"/> / <see cref="AtLine"/>).
/// </summary>
public sealed class EmutosProject
{
    readonly Dictionary<uint, EmutosStatement> _byAddress;
    readonly Dictionary<int, EmutosStatement> _byLine;

    EmutosProject(ImmutableArray<EmutosStatement> statements, string sourceSha256, int imageBytes)
    {
        Statements = statements;
        SourceSha256 = sourceSha256;
        ImageBytes = imageBytes;
        _byAddress = new Dictionary<uint, EmutosStatement>();
        _byLine = new Dictionary<int, EmutosStatement>();
        foreach (EmutosStatement statement in statements)
        {
            _byAddress[statement.Address] = statement;
            _byLine[statement.Line] = statement;
        }
    }

    public ImmutableArray<EmutosStatement> Statements { get; }

    /// <summary>The SHA-256 of the image the project is the reversible C of (the ROM's own hash).</summary>
    public string SourceSha256 { get; }

    public int ImageBytes { get; }

    /// <summary>Whether address and line name each other over every statement (one of each).</summary>
    public bool IsBijection => _byAddress.Count == Statements.Length && _byLine.Count == Statements.Length;

    public EmutosStatement? At(uint address) => _byAddress.TryGetValue(address, out EmutosStatement? statement) ? statement : null;

    public EmutosStatement? AtLine(int line) => _byLine.TryGetValue(line, out EmutosStatement? statement) ? statement : null;

    /// <summary>
    /// The statement at <paramref name="address"/>, or the statement whose instruction's bytes contain
    /// it — the CPU's view's PC is the prefetch adder, which can sit a word into an instruction.
    /// Statements never overlap, so the containing statement is unique; null outside every statement.
    /// </summary>
    public EmutosStatement? Containing(uint address)
    {
        if (At(address) is { } exact)
        {
            return exact;
        }

        int low = 0, high = Statements.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            EmutosStatement statement = Statements[middle];
            if (address < statement.Address)
            {
                high = middle - 1;
            }
            else if (address >= unchecked(statement.Address + (uint)statement.Length))
            {
                low = middle + 1;
            }
            else
            {
                return statement;
            }
        }

        return null;
    }

    /// <summary>Build the index from a project document: compile it (the gate's own compiler) and index its layout.</summary>
    public static EmutosProject FromProject(ProjectDocument project)
    {
        ArgumentNullException.ThrowIfNull(project);
        CompileResult compiled = Compiler.Compile(project);
        if (!compiled.Ok)
        {
            throw compiled.Error ?? new ReverseCException("project", "statements.c", 0, "the project did not compile");
        }

        return FromCompiled(compiled, project.Manifest);
    }

    public static EmutosProject FromCompiled(CompileResult compiled, Manifest manifest)
    {
        ArgumentNullException.ThrowIfNull(compiled);
        ArgumentNullException.ThrowIfNull(manifest);
        var statements = ImmutableArray.CreateBuilder<EmutosStatement>(compiled.Statements.Length);
        var addresses = new HashSet<uint>();
        var lines = new HashSet<int>();
        foreach (StatementLayout layout in compiled.Statements)
        {
            if (!addresses.Add(layout.Address))
            {
                throw new ReverseCException("project", "statements.c", layout.Line,
                    $"address 0x{layout.Address:X8} carries two statements");
            }

            if (!lines.Add(layout.Line))
            {
                throw new ReverseCException("project", "statements.c", layout.Line,
                    $"line {layout.Line} carries two statements");
            }

            statements.Add(new EmutosStatement(layout.Address, layout.Words.Length * 2, layout.Line,
                layout.Function, layout.FunctionEntry, layout.Text));
        }

        byte[] image = manifest.IsRom
            ? manifest.OriginalText
            : [.. manifest.OriginalText, .. manifest.OriginalData];
        return new EmutosProject(statements.ToImmutable(), AnalysisHash.Sha256Hex(image), image.Length);
    }
}

/// <summary>
/// The shipped EmuTOS reversible C project: the gzip-compressed project document embedded in the
/// Emulator assembly (generated by <c>scripts/build-emutos-reversec.sh</c>, regenerated by
/// analysis-cli's <c>init --rom</c> / <c>decompile</c>, never hand-edited). Loaded lazily on the
/// first debug question; a build without the resource answers <see langword="null"/> rather than
/// failing.
/// </summary>
public static class EmutosShipped
{
    public const string ResourceName = "TheST.Emulator.emutos-1.4-reversec.json.gz";

    static readonly Lazy<EmutosProject?> LazyShipped = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The shipped project, or null when the build carries no resource or it did not load.</summary>
    public static EmutosProject? ShippedProject => LazyShipped.Value;

    /// <summary>Why the shipped project did not load, or null (the reason is a short sentence, no host path).</summary>
    public static string? LoadError { get; private set; }

    static EmutosProject? Load()
    {
        try
        {
            Assembly assembly = typeof(EmutosShipped).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                return null;
            }

            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            string json = reader.ReadToEnd();
            return EmutosProject.FromProject(ProjectDocument.FromJson(json));
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or ReverseCException
                                            or FormatException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            LoadError = failure.Message;
            return null;
        }
    }
}
