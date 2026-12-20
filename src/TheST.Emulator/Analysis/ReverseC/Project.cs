using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The project manifest: the original PRG's load base, its header fields (magic, tsize, dsize, bsize,
/// ssize, reserved, flags, absflag), the entry (base + 28), the original relocation set (offsets from
/// TEXT's start) and the original bytes the gate compares against: header, TEXT, DATA, symbols and
/// relocation stream. The compiler copies the base and header fields into the rebuilt PRG and
/// relocates the longwords at the relocation set's slots; the original bytes let the gate name the
/// first differing statement, its address, its source line and the expected and actual words.
/// </summary>
public sealed record Manifest(
    uint LoadBase,
    uint Entry,
    int Tsize,
    int Dsize,
    int Bsize,
    int Ssize,
    uint Reserved,
    uint Flags,
    int AbsFlag,
    ImmutableArray<uint> Relocations,
    byte[] HeaderBytes,
    byte[] OriginalText,
    byte[] OriginalData,
    byte[] OriginalSymbols,
    byte[] OriginalRelocations)
{
    /// <summary>
    /// <c>"prg"</c> or <c>"rom"</c>. A PRG manifest carries the 28-byte GEMDOS header, TEXT, DATA, the
    /// symbol bytes and the relocation stream from its own load base (<see cref="ImageStart"/> is
    /// <c>LoadBase + 28</c>). A ROM manifest carries the image whole (<c>OriginalText</c>, no header,
    /// no DATA, no symbols, no relocation stream): the ROM's first 28 bytes are its own start-up
    /// code and vectors, decompiled like any other byte, and the whole 262 144-byte image is what the
    /// gate compares (<see cref="ImageStart"/> is <c>LoadBase</c>).
    /// </summary>
    public string Kind { get; init; } = "prg";

    public bool IsRom => Kind == "rom";

    public int ExecutableLength => Tsize + Dsize;

    /// <summary>Where the executable image starts in the address space: base + 28 for a PRG, base for a ROM.</summary>
    public uint ImageStart => IsRom ? LoadBase : unchecked(LoadBase + PrgFile.HeaderLength);

    public void Write(JsonOut json)
    {
        json.BeginObject("manifest");
        json.Prop("schema", ProjectDocument.Schema);
        if (IsRom)
        {
            json.Prop("kind", "rom");
            json.Prop("loadBase", LoadBase).Prop("entry", Entry).Prop("imageLength", OriginalText.Length);
            json.BeginObject("original");
            json.Prop("image", Convert.ToHexString(OriginalText).ToLowerInvariant());
            json.EndObject();
            json.EndObject();
            return;
        }

        json.Prop("kind", "prg");
        json.Prop("loadBase", LoadBase).Prop("entry", Entry);
        json.BeginObject("header");
        json.Prop("magic", "0x601A")
            .Prop("tsize", Tsize).Prop("dsize", Dsize).Prop("bsize", Bsize).Prop("ssize", Ssize)
            .Prop("reserved", Reserved).Prop("flags", Flags).Prop("absFlag", AbsFlag);
        json.EndObject();
        json.BeginArray("relocations");
        foreach (uint fixup in Relocations)
        {
            json.Value(fixup);
        }

        json.EndArray();
        json.BeginObject("original");
        json.Prop("header", Convert.ToHexString(HeaderBytes).ToLowerInvariant())
            .Prop("text", Convert.ToHexString(OriginalText).ToLowerInvariant())
            .Prop("data", Convert.ToHexString(OriginalData).ToLowerInvariant())
            .Prop("symbols", Convert.ToHexString(OriginalSymbols).ToLowerInvariant())
            .Prop("relocations", Convert.ToHexString(OriginalRelocations).ToLowerInvariant());
        json.EndObject();
        json.EndObject();
    }

    public static Manifest Read(JsonElement element)
    {
        string kind = element.TryGetProperty("kind", out JsonElement kindElement) && kindElement.ValueKind == JsonValueKind.String
            ? kindElement.GetString() ?? "prg"
            : "prg";
        if (kind == "rom")
        {
            byte[] image = FromHex(element.GetProperty("original").GetProperty("image").GetString()!);
            int declared = element.TryGetProperty("imageLength", out JsonElement lengthElement)
                ? lengthElement.GetInt32()
                : image.Length;
            if (declared != image.Length)
            {
                throw new ReverseCException("manifest", "project.json", 0,
                    $"the ROM manifest declares {declared} image bytes but carries {image.Length}");
            }

            return new Manifest(
                element.GetProperty("loadBase").GetUInt32(),
                element.GetProperty("entry").GetUInt32(),
                image.Length, 0, 0, 0, 0, 0, 0,
                ImmutableArray<uint>.Empty,
                [], image, [], [], [])
            {
                Kind = "rom"
            };
        }

        JsonElement header = element.GetProperty("header");
        var relocations = ImmutableArray.CreateBuilder<uint>();
        foreach (JsonElement item in element.GetProperty("relocations").EnumerateArray())
        {
            relocations.Add(item.GetUInt32());
        }

        JsonElement original = element.GetProperty("original");
        byte[] headerBytes = FromHex(original.GetProperty("header").GetString()!);
        byte[] text = FromHex(original.GetProperty("text").GetString()!);
        byte[] data = FromHex(original.GetProperty("data").GetString()!);
        byte[] symbols = FromHex(original.GetProperty("symbols").GetString()!);
        byte[] relocBytes = FromHex(original.GetProperty("relocations").GetString()!);

        return new Manifest(
            element.GetProperty("loadBase").GetUInt32(),
            element.GetProperty("entry").GetUInt32(),
            header.GetProperty("tsize").GetInt32(),
            header.GetProperty("dsize").GetInt32(),
            header.GetProperty("bsize").GetInt32(),
            header.GetProperty("ssize").GetInt32(),
            header.GetProperty("reserved").GetUInt32(),
            header.GetProperty("flags").GetUInt32(),
            header.GetProperty("absFlag").GetInt32(),
            relocations.ToImmutable(),
            headerBytes,
            text,
            data,
            symbols,
            relocBytes);
    }

    /// <summary>The manifest of a ROM image: the whole image is TEXT, no header, no DATA, no symbols, no relocations.</summary>
    public static Manifest FromRom(byte[] image, uint loadBase)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new Manifest(
            loadBase,
            loadBase,
            image.Length,
            0,
            0,
            0,
            0,
            0,
            0,
            ImmutableArray<uint>.Empty,
            [],
            image,
            [],
            [],
            [])
        {
            Kind = "rom"
        };
    }

    public static Manifest FromPrg(PrgFile prg, uint loadBase)
    {
        PrgHeader header = prg.Header ?? throw new InvalidOperationException("the file is not a GEMDOS program");
        byte[] headerBytes = prg.Bytes.Length >= PrgFile.HeaderLength
            ? prg.Bytes[..PrgFile.HeaderLength]
            : new byte[PrgFile.HeaderLength].Select((_, index) => index < prg.Bytes.Length ? prg.Bytes[index] : (byte)0).ToArray();
        return new Manifest(
            loadBase,
            prg.EntryAddress(loadBase),
            header.Tsize,
            header.Dsize,
            header.Bsize,
            header.Ssize,
            header.Reserved,
            header.Flags,
            header.AbsFlag,
            prg.Fixups,
            headerBytes,
            prg.Text,
            prg.Data,
            prg.SymbolBytes,
            prg.RelocationStream);
    }

    public static byte[] FromHex(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        return Convert.FromHexString(text);
    }
}

/// <summary>One family's statement census: how many instructions the decompiler emitted, by tier.</summary>
public sealed record FamilyCensus(M68000.Family Family, int Total, int Tier1, int Tier2, int Tier3 = 0);

/// <summary>One sugar class in the census: how many tier-3 statements and how many instructions they cover.</summary>
public sealed record SugarClassCensus(SugarClass Class, int Statements, int Instructions);

/// <summary>The census over a decompiled sample: totals and the count of each tier per family.</summary>
public sealed record Census(int Instructions, int Tier1, int Tier2, int Tier3, ImmutableArray<FamilyCensus> Families)
{
    public static readonly Census Empty = new(0, 0, 0, 0, ImmutableArray<FamilyCensus>.Empty);

    /// <summary>
    /// The tier-3 sugar classes that were emitted (empty when the decompiler emitted no sugars):
    /// the class, how many sugar statements it emitted and how many instructions they cover.
    /// </summary>
    public ImmutableArray<SugarClassCensus> SugarClasses { get; init; } = ImmutableArray<SugarClassCensus>.Empty;

    /// <summary>Statement lines emitted (a tier-3 sugar is one statement over several instructions).</summary>
    public int Statements { get; init; }

    /// <summary>Recovered function entries placed in the project (a label or a function head inside a run counts).</summary>
    public int Functions { get; init; }

    /// <summary>Bytes emitted as placed data declarations (the complement of the code).</summary>
    public int DataBytes { get; init; }

    /// <summary>Symbol-table rows in the image whose name was adopted by a recovered function entry or data piece.</summary>
    public int SymbolsResolved { get; init; }

    /// <summary>Symbol-table rows whose address lies inside the image (ROM rows only; RAM sysvars excluded).</summary>
    public int SymbolsInImage { get; init; }

    /// <summary>CFG bytes neither code nor data (listed with address and reason by the cfg verb).</summary>
    public int UnknownBytes { get; init; }

    /// <summary>Bytes covered by the project's instructions (CodeBytes + DataBytes = the image length).</summary>
    public int CodeBytes { get; init; }

    public void Write(JsonOut json, string name = "census")
    {
        json.BeginObject(name);
        json.Prop("instructions", Instructions).Prop("tier1", Tier1).Prop("tier2", Tier2).Prop("tier3", Tier3)
            .Prop("statements", Statements).Prop("functions", Functions).Prop("dataBytes", DataBytes)
            .Prop("symbolsResolved", SymbolsResolved).Prop("symbolsInImage", SymbolsInImage)
            .Prop("codeBytes", CodeBytes).Prop("unknownBytes", UnknownBytes);
        json.BeginArray("sugarClasses");
        foreach (SugarClassCensus sugarClass in SugarClasses)
        {
            json.BeginObject();
            json.Prop("class", sugarClass.Class.ToString())
                .Prop("statements", sugarClass.Statements).Prop("instructions", sugarClass.Instructions);
            json.EndObject();
        }

        json.EndArray();
        json.BeginArray("families");
        foreach (FamilyCensus family in Families)
        {
            json.BeginObject();
            json.Prop("family", family.Family.ToString())
                .Prop("total", family.Total).Prop("tier1", family.Tier1).Prop("tier2", family.Tier2)
                .Prop("tier3", family.Tier3);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
    }
}

/// <summary>One decompiled project: manifest + declaration text + statement text + census.</summary>
public sealed record ProjectDocument(Manifest Manifest, string Declarations, string Statements, Census? Census)
{
    public const string Schema = "the-st/reversec/1";

    public static ProjectDocument FromJson(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("manifest", out JsonElement manifest) ||
            !root.TryGetProperty("declarations", out JsonElement declarations) ||
            !root.TryGetProperty("statements", out JsonElement statements))
        {
            throw new ReverseCException("project", "project.json", 0,
                "the project document needs 'manifest', 'declarations' and 'statements'");
        }

        return new ProjectDocument(
            Manifest.Read(manifest),
            declarations.GetString() ?? string.Empty,
            statements.GetString() ?? string.Empty,
            null);
    }

    /// <summary>
    /// Read a project from a JSON file, or from a directory: the decompiled project's own shape
    /// (<c>decl/declarations.c</c> + <c>src/statements.c</c> under a <c>project.json</c>, design §7.3),
    /// the flat shape (<c>declarations.c</c> + <c>statements.c</c> beside <c>project.json</c>), or a
    /// single project document.
    /// </summary>
    public static ProjectDocument Open(string path)
    {
        if (Directory.Exists(path))
        {
            string manifestPath = Path.Combine(path, "project.json");
            if (!File.Exists(manifestPath))
            {
                throw new ReverseCException("project", "project.json", 0, "the project directory has no project.json");
            }

            string declarationsPath = Path.Combine(path, "decl", "declarations.c");
            string statementsPath = Path.Combine(path, "src", "statements.c");
            if (!File.Exists(declarationsPath) || !File.Exists(statementsPath))
            {
                declarationsPath = Path.Combine(path, "declarations.c");
                statementsPath = Path.Combine(path, "statements.c");
            }

            if (File.Exists(declarationsPath) && File.Exists(statementsPath))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifestPath));
                JsonElement root = document.RootElement;
                JsonElement manifest = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("manifest", out JsonElement wrapped)
                    ? wrapped
                    : root;
                return new ProjectDocument(
                    Manifest.Read(manifest),
                    File.ReadAllText(declarationsPath),
                    File.ReadAllText(statementsPath),
                    null);
            }

            return FromJson(File.ReadAllText(manifestPath));
        }

        return FromJson(File.ReadAllText(path));
    }

    public void Write(JsonOut json)
    {
        Manifest.Write(json);
        json.Prop("declarations", Declarations);
        json.Prop("statements", Statements);
        if (Census is not null)
        {
            Census.Write(json);
        }
    }
}

/// <summary>The rebuilt relocation stream: the DRI byte encoding of a sorted fixup list (the 1-byte skip is used for gaps above 254).</summary>
public static class RelocationStream
{
    public static byte[] Encode(IEnumerable<uint> fixupOffsets, out string? error)
    {
        error = null;
        List<uint> sorted = fixupOffsets.Distinct().OrderBy(value => value).ToList();
        if (sorted.Count == 0)
        {
            return [0, 0, 0, 0];
        }

        var bytes = new List<byte>();
        uint first = sorted[0];
        bytes.Add((byte)(first >> 24));
        bytes.Add((byte)(first >> 16));
        bytes.Add((byte)(first >> 8));
        bytes.Add((byte)first);
        uint cursor = first;
        for (int index = 1; index < sorted.Count; index++)
        {
            long delta = sorted[index] - cursor;
            if (delta <= 0)
            {
                error = $"relocation offset ${sorted[index]:X8} is not after ${cursor:X8}";
                return [];
            }

            if ((delta & 1) != 0)
            {
                error = $"relocation delta {delta} is odd (the stream adds even bytes only)";
                return [];
            }

            long remainder = delta;
            while (remainder > 254)
            {
                bytes.Add(1);
                remainder -= 254;
            }

            if (remainder == 0)
            {
                error = $"relocation delta {delta} is a multiple of 254 above 254 and cannot be encoded";
                return [];
            }

            bytes.Add((byte)remainder);
            cursor = sorted[index];
        }

        bytes.Add(0);
        return bytes.ToArray();
    }
}
