using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Analysis.Session;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One unresolved citation: the guide file, its class, the token and the reason.</summary>
public sealed record CitationGap(string File, string Kind, string Token, string Reason);

/// <summary>What one project contributed to the vocabularies (counts and bases, never a host path).</summary>
public sealed record CitationProject(
    string Name,
    int Functions,
    int Declarations,
    int Arrays,
    int ArraysKept,
    int ArraysSkipped,
    uint LoadBase,
    uint ImageStart,
    int ImageLength);

/// <summary>The citation check's verdict: the four counts and the unresolved rows.</summary>
public sealed record CitationReport(
    int GuideFiles,
    int AddressTokens,
    int Pairs,
    int Mentions,
    ImmutableArray<CitationGap> Gaps,
    ImmutableArray<CitationProject> Projects,
    int StoreNames,
    int Ledgers,
    int MeasuredPcs)
{
    public int Unresolved => Gaps.Length;

    public bool Clean => Gaps.IsEmpty;
}

/// <summary>One function's quoted block, copied from the project's statements text verbatim.</summary>
public sealed record CitationExcerpt(string Name, uint Address, int Lines, string Fenced);

/// <summary>
/// <c>check-citations</c> and <c>excerpt</c> (#517): a markdown guide's citations resolved against
/// the reverse C of the decompiled projects, a session store and the measured PCs of run ledgers.
///
/// <para><b>The three classes are kept apart.</b> An <b>address token</b> is <c>0x</c> and five or
/// more hex digits (a shorter token is a 16-bit constant, not an address); it resolves when the C
/// texts carry the value, or it lies inside a declared array's range, or it is a measured PC of a
/// ledger, or it is a project's base. A <b><c>name</c> 0xADDR pair</b> resolves when the name is in
/// some vocabulary and the address agrees. A <b>symbol mention</b> is a backticked lowercase
/// identifier containing <c>_</c>; it resolves when the name exists in some vocabulary or the C
/// texts carry the identifier. A mention and a pair of the same name count apart.</para>
///
/// <para><b>Two thresholds, both stated and both graded on both sides</b> (<see cref="AddressHexDigits"/>,
/// <see cref="BlobSpanPercent"/>). A declared array that spans more than nine tenths of its project's
/// image is the whole-image data blob a file decompiled as one piece carries; its range is skipped,
/// because a range that covers everything resolves every address and grades nothing.</para>
/// </summary>
public static class GuideCitations
{
    /// <summary>An address token is <c>0x</c> plus at least this many hex digits; a shorter token is a 16-bit constant.</summary>
    public const int AddressHexDigits = 5;

    /// <summary>A declared array covering more than this share of its project's image is the whole-image blob; its range resolves nothing.</summary>
    public const int BlobSpanPercent = 90;

    const string HexToken = @"0x([0-9A-Fa-f]+)";

    static readonly Regex FunctionPattern = new(@"^[A-Za-z_]\w*\s*\*?\s+(\w+)\([^)]*\)\s*(?:uses\s*\([^)]*\)\s*)?@\s*0x([0-9A-Fa-f]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    static readonly Regex BlockHeadPattern = new(@"^[A-Za-z_]\w*\s*\*?\s+(\w+)\([^)]*\)\s*(?:uses\s*\([^)]*\)\s*)?@\s*0x([0-9A-Fa-f]+)\s*\{\s*$", RegexOptions.CultureInvariant);
    static readonly Regex BlockClosePattern = new(@"^\}\s*$", RegexOptions.CultureInvariant);
    static readonly Regex HexValuePattern = new(HexToken, RegexOptions.CultureInvariant);
    static readonly Regex IdentifierPattern = new(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant);

    static readonly Regex GuideAddressPattern = new(@"0x([0-9A-Fa-f]{5,})(?![0-9A-Za-z])", RegexOptions.CultureInvariant);
    static readonly Regex GuidePairPattern = new(@"`([A-Za-z_][A-Za-z0-9_]*)`\s*0x([0-9A-Fa-f]{5,})(?![0-9A-Za-z])", RegexOptions.CultureInvariant);
    static readonly Regex GuideMentionPattern = new(@"`([a-z][a-z0-9_]*)`", RegexOptions.CultureInvariant);

    sealed class Vocabulary
    {
        public Dictionary<string, List<uint>> Names { get; } = new(StringComparer.Ordinal);

        public HashSet<uint> Tokens { get; } = [];

        public List<(uint Lo, uint Hi)> Ranges { get; } = [];

        public HashSet<string> Identifiers { get; } = new(StringComparer.Ordinal);

        public HashSet<uint> Bases { get; } = [];

        public HashSet<uint> Measured { get; } = [];

        public void AddName(string name, uint address)
        {
            if (!Names.TryGetValue(name, out List<uint>? addresses))
            {
                addresses = [];
                Names[name] = addresses;
            }

            if (!addresses.Contains(address))
            {
                addresses.Add(address);
            }
        }

        public bool ResolvesAddress(uint value)
        {
            if (Tokens.Contains(value) || Measured.Contains(value) || Bases.Contains(value))
            {
                return true;
            }

            foreach ((uint lo, uint hi) in Ranges)
            {
                if (value >= lo && value < hi)
                {
                    return true;
                }
            }

            return false;
        }

        public bool ResolvesMention(string symbol) => Names.ContainsKey(symbol) || Identifiers.Contains(symbol);
    }

    /// <summary>
    /// Check every <c>*.md</c> of <paramref name="guideDirectory"/> (sorted by file name) against the
    /// vocabularies built from the projects, the session store document and the run ledgers.
    /// </summary>
    public static CitationReport Check(
        string guideDirectory,
        IReadOnlyList<string> projects,
        string? storePath,
        IReadOnlyList<string> ledgerPaths)
    {
        if (!Directory.Exists(guideDirectory))
        {
            throw new DirectoryNotFoundException($"guide directory not found: {guideDirectory}");
        }

        var vocabulary = new Vocabulary();
        var projectRows = ImmutableArray.CreateBuilder<CitationProject>();

        foreach (string projectPath in projects)
        {
            ProjectDocument document = ProjectDocument.Open(projectPath);
            Manifest manifest = document.Manifest;
            int imageLength = manifest.IsRom ? manifest.OriginalText.Length : manifest.ExecutableLength;

            int functions = 0;
            foreach (Match match in FunctionPattern.Matches(document.Statements))
            {
                if (TryHex(match.Groups[2].Value, out uint address))
                {
                    vocabulary.AddName(match.Groups[1].Value, address);
                    functions++;
                }
            }

            int declarations = 0;
            int arrays = 0;
            int arraysKept = 0;
            int arraysSkipped = 0;

            // The declaration vocabulary is read through the compiler's own parser (v2: typed scalars,
            // structs, enums, arrays and [until S] views — the same shapes the compiler compiles).
            byte[] image = manifest.IsRom
                ? manifest.OriginalText
                : [.. manifest.OriginalText, .. manifest.OriginalData];
            RTranslationUnit unit = Parser.ParseProject(document.Declarations, string.Empty);
            var structSizes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (RStruct structure in unit.Structs)
            {
                int size = 0;
                foreach (RField field in structure.Fields)
                {
                    size += DeclarationElementSize(field.Type, structSizes) * Math.Max(1, field.ArrayLength);
                }

                structSizes[structure.Name] = size;
            }

            foreach (RDataDecl declaration in unit.Data)
            {
                if (declaration.IsMachineObject || declaration.Place is not { Kind: RPlacementKind.Absolute } placement ||
                    declaration.Address is not { } address)
                {
                    continue;
                }

                vocabulary.AddName(declaration.Name, address);
                declarations++;
                bool isArray = declaration.ArrayLength > 0 || declaration.IsUntil;
                if (!isArray)
                {
                    continue;
                }

                arrays++;
                int element = DeclarationElementSize(declaration.Type, structSizes);
                int extent = -1;
                if (element > 0)
                {
                    extent = declaration.IsUntil
                        ? ScanUntil(image, manifest.ImageStart, address, element, declaration.UntilValue, declaration.UntilWidth)
                        : element * Math.Max(1, declaration.ArrayLength);
                }

                if (extent <= 0 || (imageLength > 0 && (long)extent * 100 > (long)imageLength * BlobSpanPercent))
                {
                    arraysSkipped++;
                    continue;
                }

                arraysKept++;
                vocabulary.Ranges.Add((address, unchecked(address + (uint)extent)));
            }

            foreach (RGlobalLabel label in unit.Labels)
            {
                vocabulary.AddName(label.Name, label.Address);
            }

            AddCText(vocabulary, document.Statements);
            AddCText(vocabulary, document.Declarations);

            vocabulary.Bases.Add(manifest.LoadBase);
            vocabulary.Bases.Add(manifest.ImageStart);

            projectRows.Add(new CitationProject(
                ProjectName(projectPath),
                functions,
                declarations,
                arrays,
                arraysKept,
                arraysSkipped,
                manifest.LoadBase,
                manifest.ImageStart,
                imageLength));
        }

        int storeNames = 0;
        if (storePath is not null)
        {
            SessionDocument store = SessionStore.Parse(File.ReadAllText(storePath));
            foreach (SessionName name in store.Names)
            {
                if (TryHex(name.Address, out uint address))
                {
                    vocabulary.AddName(name.Name, address);
                    storeNames++;
                }
            }
        }

        int ledgers = 0;
        foreach (string ledgerPath in ledgerPaths)
        {
            AddLedgerPcs(vocabulary, ledgerPath);
            ledgers++;
        }

        string[] files = Directory.GetFiles(guideDirectory, "*.md");
        Array.Sort(files, (left, right) => string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));

        int addressTokens = 0;
        int pairs = 0;
        int mentions = 0;
        var gaps = ImmutableArray.CreateBuilder<CitationGap>();

        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            string name = Path.GetFileName(file);

            foreach (Match match in GuidePairPattern.Matches(text))
            {
                pairs++;
                string symbol = match.Groups[1].Value;
                string hex = match.Groups[2].Value;
                if (!TryHex(hex, out uint token))
                {
                    continue;
                }

                if (!vocabulary.Names.TryGetValue(symbol, out List<uint>? addresses))
                {
                    gaps.Add(new CitationGap(name, "pair", $"`{symbol}` 0x{hex}", $"name `{symbol}` is not in any vocabulary"));
                }
                else if (addresses.Count > 1)
                {
                    gaps.Add(new CitationGap(name, "pair", $"`{symbol}` 0x{hex}",
                        $"`{symbol}` resolves to {addresses.Count} addresses ({string.Join(", ", addresses.Select(HexText))})"));
                }
                else if (addresses[0] != token)
                {
                    gaps.Add(new CitationGap(name, "pair", $"`{symbol}` 0x{hex}",
                        $"`{symbol}` 0x{hex} but the vocabulary places it at 0x{addresses[0].ToString("X", CultureInfo.InvariantCulture)}"));
                }
            }

            foreach (Match match in GuideAddressPattern.Matches(text))
            {
                addressTokens++;
                string hex = match.Groups[1].Value;
                if (!TryHex(hex, out uint value) || !vocabulary.ResolvesAddress(value))
                {
                    gaps.Add(new CitationGap(name, "address", $"0x{hex}", $"address 0x{hex} resolves nowhere"));
                }
            }

            foreach (Match match in GuideMentionPattern.Matches(text))
            {
                string symbol = match.Groups[1].Value;
                if (!symbol.Contains('_', StringComparison.Ordinal))
                {
                    continue;
                }

                if (vocabulary.ResolvesMention(symbol))
                {
                    mentions++;
                }
                else
                {
                    gaps.Add(new CitationGap(name, "symbol", $"`{symbol}`", $"symbol `{symbol}` is not in any vocabulary"));
                }
            }
        }

        return new CitationReport(
            files.Length,
            addressTokens,
            pairs,
            mentions,
            gaps.ToImmutable(),
            projectRows.ToImmutable(),
            storeNames,
            ledgers,
            vocabulary.Measured.Count);
    }

    /// <summary>
    /// Copy one function's block out of the project's <c>Statements</c> text verbatim — from its
    /// <c>name(...) @ 0xADDR {</c> line to its closing brace at column 0 — fenced as a markdown guide
    /// embeds it. Never re-renders from the model; an unknown or ambiguous name is refused by name.
    /// </summary>
    public static CitationExcerpt Excerpt(string projectPath, string function)
    {
        if (string.IsNullOrEmpty(function))
        {
            throw new ArgumentException("excerpt needs a function name");
        }

        ProjectDocument document = ProjectDocument.Open(projectPath);
        string[] lines = document.Statements.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

        var blocks = new List<(uint Address, int Start, int End)>();
        for (int index = 0; index < lines.Length; index++)
        {
            Match head = BlockHeadPattern.Match(lines[index]);
            if (!head.Success || !string.Equals(head.Groups[1].Value, function, StringComparison.Ordinal))
            {
                continue;
            }

            int end = -1;
            for (int scan = index + 1; scan < lines.Length; scan++)
            {
                if (BlockClosePattern.IsMatch(lines[scan]))
                {
                    end = scan;
                    break;
                }
            }

            if (end < 0)
            {
                throw new InvalidOperationException($"the function '{function}' at {lines[index].Trim()} has no closing brace at column 0");
            }

            uint.TryParse(head.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address);
            blocks.Add((address, index, end));
            index = end;
        }

        if (blocks.Count == 0)
        {
            throw new ArgumentException($"excerpt: no function named '{function}' in the project's statements");
        }

        if (blocks.Count > 1)
        {
            string addresses = string.Join(", ", blocks.Select(block => "0x" + block.Address.ToString("X8", CultureInfo.InvariantCulture)));
            throw new ArgumentException($"excerpt: the name '{function}' is ambiguous — {blocks.Count} functions carry it ({addresses})");
        }

        (uint blockAddress, int start, int endLine) = blocks[0];
        string block = string.Join("\n", lines[start..(endLine + 1)]);
        string fenced = "```c\n" + block + "\n```";
        return new CitationExcerpt(function, blockAddress, endLine - start + 1, fenced);
    }

    static int DeclarationElementSize(ReverseCType type, Dictionary<string, int> structSizes) => type.Kind switch
    {
        ReverseCTypeKind.Struct => structSizes.TryGetValue(type.StructName!, out int size) ? size : 0,
        ReverseCTypeKind.Pointer => 4,
        ReverseCTypeKind.Enum => type.Underlying?.Size ?? 0,
        _ => type.Size
    };

    /// <summary>The extent of a <c>[until S]</c> declaration: the byte scan the compiler performs, answered -1 when S is not found.</summary>
    static int ScanUntil(byte[] image, uint execStart, uint address, int stride, long terminator, int width)
    {
        if (width <= 0 || stride <= 0 || address < execStart)
        {
            return -1;
        }

        var wanted = new byte[width];
        uint masked = width switch
        {
            1 => (uint)(terminator & 0xFF),
            2 => (uint)(terminator & 0xFFFF),
            _ => unchecked((uint)terminator)
        };
        for (int i = 0; i < width; i++)
        {
            wanted[i] = (byte)(masked >> (8 * (width - 1 - i)));
        }

        long start = (long)address - execStart;
        for (long slot = 0; ; slot++)
        {
            long at = start + slot * stride;
            if (at < 0 || at + width > image.Length)
            {
                return -1;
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
                return extent > int.MaxValue ? -1 : (int)extent;
            }
        }
    }

    static void AddCText(Vocabulary vocabulary, string text)
    {
        foreach (Match match in HexValuePattern.Matches(text))
        {
            string hex = match.Groups[1].Value;
            if (hex.Length >= 3 && TryHex(hex, out uint value))
            {
                vocabulary.Tokens.Add(value);
            }
        }

        foreach (Match match in IdentifierPattern.Matches(text))
        {
            vocabulary.Identifiers.Add(match.Value);
        }
    }

    static void AddLedgerPcs(Vocabulary vocabulary, string ledgerPath)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(ledgerPath));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (root.TryGetProperty("ledger", out JsonElement ledger) && ledger.ValueKind == JsonValueKind.Object)
        {
            AddPc(vocabulary, ledger, "bytes", "readingPc");
            AddPc(vocabulary, ledger, "reads", "pc");
            AddPc(vocabulary, ledger, "vectors", "pc");
        }

        if (root.TryGetProperty("map", out JsonElement map) && map.ValueKind == JsonValueKind.Object)
        {
            AddPc(vocabulary, map, "handlers", "pc");
        }
    }

    static void AddPc(Vocabulary vocabulary, JsonElement parent, string arrayName, string property)
    {
        if (!parent.TryGetProperty(arrayName, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement row in array.EnumerateArray())
        {
            if (row.ValueKind == JsonValueKind.Object &&
                row.TryGetProperty(property, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String &&
                TryHex(value.GetString() ?? string.Empty, out uint pc))
            {
                vocabulary.Measured.Add(pc);
            }
        }
    }

    static bool TryHex(string text, out uint value)
    {
        string digits = text.Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith('$'))
        {
            digits = digits[1..];
        }

        return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    static string HexText(uint value) => "0x" + value.ToString("X", CultureInfo.InvariantCulture);

    static string ProjectName(string path)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return Path.GetFileName(trimmed);
    }
}
