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

/// <summary>The citation check's verdict: the four counts, the fenced code blocks and the unresolved rows.</summary>
public sealed record CitationReport(
    int GuideFiles,
    int AddressTokens,
    int Pairs,
    int Mentions,
    ImmutableArray<CitationGap> Gaps,
    ImmutableArray<CitationProject> Projects,
    int StoreNames,
    int Ledgers,
    int MeasuredPcs,
    int CodeBlocks,
    int CodeFragments)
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

    /// <summary>The trailing instruction listing the emitter writes on a statement line: <c>  // 0xADDR  listing[ ; annotation]</c>.</summary>
    static readonly Regex ListingTailPattern = new(@"  // 0x[0-9A-Fa-f]{8}  .*$", RegexOptions.CultureInvariant);

    /// <summary>The book form of one statement line: the same line with its trailing listing comment dropped.</summary>
    public static string BookLine(string line) => ListingTailPattern.Replace(line, string.Empty);

    /// <summary>One function's block as the statements text spells it: its head line through its closing brace.</summary>
    internal sealed record FunctionBlock(string Name, uint Address, string[] Lines);

    /// <summary>Every function block of a project, in statements order, parsed once.</summary>
    internal static List<FunctionBlock> FunctionBlocks(ProjectDocument document)
    {
        string[] lines = document.Statements.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var blocks = new List<FunctionBlock>();
        for (int index = 0; index < lines.Length; index++)
        {
            Match head = BlockHeadPattern.Match(lines[index]);
            if (!head.Success)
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
                throw new InvalidOperationException($"the function '{head.Groups[1].Value}' at {lines[index].Trim()} has no closing brace at column 0");
            }

            uint.TryParse(head.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address);
            blocks.Add(new FunctionBlock(head.Groups[1].Value, address, lines[index..(end + 1)]));
            index = end;
        }

        return blocks;
    }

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
        var blocksByProject = new List<List<FunctionBlock>>();

        foreach (string projectPath in projects)
        {
            ProjectDocument document = ProjectDocument.Open(projectPath);
            blocksByProject.Add(FunctionBlocks(document));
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
        int codeBlocks = 0;
        int codeFragments = 0;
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

            ScanCodeBlocks(name, text, blocksByProject, gaps, ref codeBlocks, ref codeFragments);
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
            vocabulary.Measured.Count,
            codeBlocks,
            codeFragments);
    }

    /// <summary>
    /// Grade every fenced <c>```c</c> block of one chapter against the statements text: a block that
    /// opens with a function head must be that function's block in the book form (<c>excerpt --book</c>,
    /// the trailing instruction listing dropped); any other block must be a line-for-line slice of some
    /// function's book form. A block that is neither is an <c>excerpt</c> gap.
    /// </summary>
    static void ScanCodeBlocks(
        string name,
        string text,
        List<List<FunctionBlock>> blocksByProject,
        ImmutableArray<CitationGap>.Builder gaps,
        ref int codeBlocks,
        ref int codeFragments)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            if (!string.Equals(lines[index].TrimEnd(), "```c", StringComparison.Ordinal))
            {
                continue;
            }

            int close = -1;
            for (int scan = index + 1; scan < lines.Length; scan++)
            {
                if (lines[scan].StartsWith("```", StringComparison.Ordinal))
                {
                    close = scan;
                    break;
                }
            }

            if (close < 0)
            {
                break;
            }

            string[] block = lines[(index + 1)..close];
            codeBlocks++;
            Match head = block.Length > 0 ? BlockHeadPattern.Match(block[0]) : Match.Empty;
            if (head.Success)
            {
                string function = head.Groups[1].Value;
                uint.TryParse(head.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address);
                string token = $"{function} @ 0x{address.ToString("X8", CultureInfo.InvariantCulture)}";
                FunctionBlock? found = null;
                foreach (List<FunctionBlock> list in blocksByProject)
                {
                    found = list.Find(candidate => candidate.Name == function && candidate.Address == address);
                    if (found is not null)
                    {
                        break;
                    }
                }

                if (found is null)
                {
                    gaps.Add(new CitationGap(name, "excerpt", token, $"no project function carries the head '{token}'"));
                }
                else
                {
                    string[] book = found.Lines.Select(BookLine).ToArray();
                    int varying = FirstDifference(book, block);
                    if (varying == -2)
                    {
                        gaps.Add(new CitationGap(name, "excerpt", token,
                            $"the excerpt of '{token}' has {block.Length} lines against the function's {book.Length}"));
                    }
                    else if (varying >= 0)
                    {
                        gaps.Add(new CitationGap(name, "excerpt", token,
                            $"the excerpt of '{token}' differs from the statements at its line {varying + 1}: '{block[varying].Trim()}'"));
                    }
                }
            }
            else
            {
                codeFragments++;
                bool slice = false;
                foreach (List<FunctionBlock> list in blocksByProject)
                {
                    foreach (FunctionBlock candidate in list)
                    {
                        string[] book = candidate.Lines.Select(BookLine).ToArray();
                        for (int start = 0; !slice && start + block.Length <= book.Length; start++)
                        {
                            slice = FirstDifference(book[start..(start + block.Length)], block) == -1;
                        }

                        if (slice)
                        {
                            break;
                        }
                    }

                    if (slice)
                    {
                        break;
                    }
                }

                if (!slice)
                {
                    gaps.Add(new CitationGap(name, "excerpt", block.Length > 0 ? block[0].Trim() : "(an empty fence)",
                        "the excerpt is not a line-for-line slice of any function's statements"));
                }
            }

            index = close;
        }
    }

    /// <summary>-1 equal, -2 lengths differ, else the index of the first differing line.</summary>
    static int FirstDifference(string[] left, string[] right)
    {
        if (left.Length != right.Length)
        {
            return -2;
        }

        for (int index = 0; index < left.Length; index++)
        {
            if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Copy one function's block out of the project's <c>Statements</c> text verbatim — from its
    /// <c>name(...) @ 0xADDR {</c> line to its closing brace at column 0 — fenced as a markdown guide
    /// embeds it. Never re-renders from the model; an unknown or ambiguous name is refused by name.
    /// The book form (<paramref name="book"/>) drops only each statement line's trailing instruction
    /// listing (<c>  // 0xADDR  listing[ ; annotation]</c>); <paramref name="first"/>..<paramref name="last"/>
    /// print lines of that block (1-based, inclusive) and are what a fragment fence quotes.
    /// </summary>
    public static CitationExcerpt Excerpt(string projectPath, string function, bool book = false, int first = 0, int last = 0)
    {
        if (string.IsNullOrEmpty(function))
        {
            throw new ArgumentException("excerpt needs a function name");
        }

        ProjectDocument document = ProjectDocument.Open(projectPath);
        List<FunctionBlock> blocks = FunctionBlocks(document).FindAll(block => block.Name == function);

        if (blocks.Count == 0)
        {
            throw new ArgumentException($"excerpt: no function named '{function}' in the project's statements");
        }

        if (blocks.Count > 1)
        {
            string addresses = string.Join(", ", blocks.Select(block => "0x" + block.Address.ToString("X8", CultureInfo.InvariantCulture)));
            throw new ArgumentException($"excerpt: the name '{function}' is ambiguous — {blocks.Count} functions carry it ({addresses})");
        }

        FunctionBlock chosen = blocks[0];
        string[] lines = chosen.Lines;
        if (book)
        {
            lines = lines.Select(BookLine).ToArray();
        }

        if (first != 0 || last != 0)
        {
            if (first < 1 || last < first || last > lines.Length)
            {
                throw new ArgumentException(
                    $"excerpt: the range {first}..{last} is outside the block's {lines.Length} lines (1-based, first <= last)");
            }

            lines = lines[(first - 1)..last];
        }

        string block = string.Join("\n", lines);
        string fenced = "```c\n" + block + "\n```";
        return new CitationExcerpt(function, chosen.Address, lines.Length, fenced);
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
