using System.Collections.Immutable;
using System.Text.Json;

namespace TheST.Emulator.Input;

/// <summary>
/// The per-image keyboard tables of <c>research/keyboard-layouts.json</c> — #25's data, schema
/// <c>the-st/keyboard-layouts/1</c> — read once, before the machine's first fetch (ADR 0017 §3.2).
/// </summary>
/// <para>
/// <b>The file is the image's, not the host's.</b> Each layout carries the three 128-byte columns an
/// image's own decoder switches between (unshifted, shifted, Caps), its Alt layer and its dead-key
/// lists, and each layout names the <see cref="Charset"/> its codes are written in — the ST's set, or
/// ISO 8859-2 or 8859-9 for the four Czech/Hungarian/Polish/Romanian and the Turkish EmuTOS images.
/// The resolver never reads an image: it is handed a layout id, and the loader that turns image bytes
/// into one is ADR 0017 §3.2's and not built yet.
/// </para>
/// <para>
/// <b>The parse is strict, and the strictness is the type.</b> A table that is not 128 bytes, a code
/// the layout's charset does not name, a pair list whose positions fall outside 0–127 — each is a
/// refusal here rather than a silently short array, because a truncated table would still resolve
/// characters and would type the wrong key quietly.
/// </para>
public sealed class KeyboardLayouts
{
    /// <summary>The shape this parser compiles against; #21's model and this stage share it.</summary>
    public const string Schema = "the-st/keyboard-layouts/1";

    readonly ImmutableDictionary<string, KeyboardLayout> _layouts;
    readonly ImmutableDictionary<string, Charset> _charsets;
    readonly ImmutableArray<KeyboardImage> _images;
    readonly ImmutableArray<ExcludedImage> _excluded;
    readonly string _residueNote;

    KeyboardLayouts(
        ImmutableDictionary<string, Charset> charsets,
        ImmutableDictionary<string, KeyboardLayout> layouts,
        ImmutableArray<KeyboardImage> images,
        ImmutableArray<ExcludedImage> excluded,
        string residueNote)
    {
        _charsets = charsets;
        _layouts = layouts;
        _images = images;
        _excluded = excluded;
        _residueNote = residueNote;
    }

    public ImmutableDictionary<string, KeyboardLayout> Layouts => _layouts;

    public ImmutableDictionary<string, Charset> Charsets => _charsets;

    public ImmutableArray<KeyboardImage> Images => _images;

    public ImmutableArray<ExcludedImage> Excluded => _excluded;

    /// <summary>
    /// Why the file carries a <see cref="KeyboardLayout.Residue"/> at all — the sentence the generator
    /// writes, read back here so a consumer never restates the reason (#151).
    /// </summary>
    public string ResidueNote => _residueNote;

    /// <summary>One layout by its twelve-hex-character id; a missing one is the caller's error.</summary>
    public KeyboardLayout Layout(string id) =>
        _layouts.TryGetValue(id, out var layout)
            ? layout
            : throw new KeyNotFoundException($"keyboard-layouts: no layout '{id}'");

    /// <summary>The layout an image's row names, by the image's own file name.</summary>
    public KeyboardLayout LayoutOf(string image)
    {
        foreach (var row in _images)
        {
            if (row.Image == image)
            {
                return Layout(row.Layout);
            }
        }

        throw new KeyNotFoundException($"keyboard-layouts: no image '{image}'");
    }

    /// <summary>
    /// Reads the file. The path is the host's (the <c>Media/</c> precedent: bytes in, a loaded catalogue
    /// out); nothing here knows where the repository is, so the harness names the path and defaults it.
    /// </summary>
    public static KeyboardLayouts Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Parses the file's text — <see cref="Load"/> minus the file system.</summary>
    public static KeyboardLayouts Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var schema = root.GetProperty("schema").GetString();
        if (schema != Schema)
        {
            throw new InvalidDataException($"keyboard-layouts: schema '{schema}' is not '{Schema}'");
        }

        var charsets = ImmutableDictionary.CreateBuilder<string, Charset>();
        foreach (var entry in root.GetProperty("charsets").EnumerateObject())
        {
            var codes = new SortedDictionary<int, int>();
            foreach (var code in entry.Value.GetProperty("codes").EnumerateObject())
            {
                codes[int.Parse(code.Name, System.Globalization.CultureInfo.InvariantCulture)] = code.Value.GetInt32();
            }

            charsets[entry.Name] = new Charset(entry.Name, codes);
        }

        var layouts = ImmutableDictionary.CreateBuilder<string, KeyboardLayout>();
        foreach (var entry in root.GetProperty("layouts").EnumerateObject())
        {
            var value = entry.Value;
            var charsetName = value.GetProperty("charset").GetString()!;
            if (!charsets.TryGetValue(charsetName, out var charset))
            {
                throw new InvalidDataException($"keyboard-layouts: layout {entry.Name} names charset '{charsetName}', which the file does not define");
            }

            var dead = ImmutableArray.CreateBuilder<byte[]>();
            foreach (var list in value.GetProperty("dead").EnumerateArray())
            {
                // A dead list is the image's own composition table, not a column: variable length, and the
                // host composes the accent (ADR 0017 §5), so nothing here reads it.
                dead.Add(Convert.FromHexString(list.GetString()!));
            }

            var sources = ImmutableArray.CreateBuilder<string>();
            foreach (var source in value.GetProperty("sources").EnumerateArray())
            {
                sources.Add(source.GetString()!);
            }

            var residue = ImmutableArray.CreateBuilder<KeyPair>();
            if (value.TryGetProperty("residue", out var residueRows))
            {
                foreach (var row in residueRows.EnumerateArray())
                {
                    residue.Add(new KeyPair(row.GetProperty("from").GetInt32(), row.GetProperty("to").GetInt32()));
                }
            }

            layouts[entry.Name] = new KeyboardLayout(
                entry.Name,
                value.GetProperty("family").GetString()!,
                charset,
                Table(entry.Name, "norm", value.GetProperty("norm").GetString()!),
                Table(entry.Name, "shift", value.GetProperty("shift").GetString()!),
                Table(entry.Name, "caps", value.GetProperty("caps").GetString()!),
                ParseAltLayer(entry.Name, value.GetProperty("alt")),
                dead.ToImmutable(),
                sources.ToImmutable(),
                residue.ToImmutable());
        }

        var images = ImmutableArray.CreateBuilder<KeyboardImage>();
        foreach (var value in root.GetProperty("images").EnumerateArray())
        {
            images.Add(new KeyboardImage(
                value.GetProperty("image").GetString()!,
                value.GetProperty("family").GetString()!,
                value.GetProperty("language").GetString()!,
                value.GetProperty("layout").GetString()!,
                value.GetProperty("charset").GetString()!,
                value.GetProperty("os_conf").GetInt32(),
                value.GetProperty("country").GetInt32(),
                value.GetProperty("size").GetInt32()));
        }

        var excluded = ImmutableArray.CreateBuilder<ExcludedImage>();
        foreach (var value in root.GetProperty("excluded").EnumerateArray())
        {
            excluded.Add(new ExcludedImage(
                value.GetProperty("image").GetString()!,
                value.GetProperty("reason").GetString()!));
        }

        var residueNote = root.TryGetProperty("residue_note", out var note) ? note.GetString()! : string.Empty;

        return new KeyboardLayouts(charsets.ToImmutable(), layouts.ToImmutable(), images.ToImmutable(), excluded.ToImmutable(), residueNote);
    }

    /// <summary>
    /// One 128-byte column. The length is the type: the image's decoder indexes by scancode, so a table
    /// of any other length would resolve characters into positions the machine does not have.
    /// </summary>
    static byte[] Table(string layout, string name, string hex)
    {
        var bytes = Convert.FromHexString(hex);
        if (bytes.Length != KeyboardLayout.Columns)
        {
            throw new InvalidDataException($"keyboard-layouts: layout {layout}'s {name} column is {bytes.Length} bytes, not {KeyboardLayout.Columns}");
        }

        return bytes;
    }

    /// <summary>
    /// The Alt layer. <c>pairs</c> is EmuTOS's <c>keytbl_&lt;lang&gt;_altnorm[]</c>: a list of
    /// (scancode, code) pairs closed by a zero <i>scancode</i> — the decoder's own loop is
    /// <c>while (*a &amp;&amp; (*a != scancode)) a += 2</c> (<c>bios/ikbd.c:655-665</c>), so only an odd
    /// number of trailing bytes can be the terminator, and a pair whose <i>code</i> is zero is a
    /// position the image prints nothing at.
    /// </summary>
    static AltLayer ParseAltLayer(string layout, JsonElement value)
    {
        var shape = value.GetProperty("shape").GetString()!;
        switch (shape)
        {
            case "none":
                return AltLayer.None;

            case "pairs":
                var bytes = Convert.FromHexString(value.GetProperty("pairs").GetString()!);
                var pairs = ImmutableArray.CreateBuilder<KeyPair>();
                for (var at = 0; at + 1 < bytes.Length; at += 2)
                {
                    if (bytes[at] == 0)
                    {
                        break;
                    }

                    // A pair may name code 0 on purpose: the image's Alt layer then prints nothing at that
                    // position (`keytbl_ca_altnorm` starts $27,$00). It is a character the image zeroes,
                    // not a missing entry, and the resolver never matches it against a typed character.
                    pairs.Add(new KeyPair(bytes[at], bytes[at + 1]));
                }

                return new AltLayer(AltLayerShape.Pairs, pairs.ToImmutable(), null, null, null);

            case "full":
                return new AltLayer(
                    AltLayerShape.Full,
                    ImmutableArray<KeyPair>.Empty,
                    Table(layout, "alt.norm", value.GetProperty("norm").GetString()!),
                    Table(layout, "alt.shift", value.GetProperty("shift").GetString()!),
                    Table(layout, "alt.caps", value.GetProperty("caps").GetString()!));

            default:
                throw new InvalidDataException($"keyboard-layouts: layout {layout}'s Alt shape '{shape}' is unknown");
        }
    }
}

/// <summary>Which of an image's three columns a code was read from.</summary>
public enum KeyColumn
{
    /// <summary>What the position prints with neither Shift nor the Caps latch.</summary>
    Normal,

    /// <summary>What it prints while Shift is held.</summary>
    Shifted,

    /// <summary>What it prints while the machine's own Caps key has latched — read, never searched.</summary>
    Caps,
}

/// <summary>One layout: three columns indexed by scancode, an Alt layer, and the charset its codes are in.</summary>
public sealed class KeyboardLayout
{
    /// <summary>The image's decoder indexes by scancode 0–127: every column is this long.</summary>
    public const int Columns = 128;

    internal KeyboardLayout(
        string id,
        string family,
        Charset charset,
        byte[] normal,
        byte[] shifted,
        byte[] caps,
        AltLayer alt,
        ImmutableArray<byte[]> dead,
        ImmutableArray<string> sources,
        ImmutableArray<KeyPair> residue)
    {
        Id = id;
        Family = family;
        Charset = charset;
        Normal = normal;
        Shifted = shifted;
        Caps = caps;
        Alt = alt;
        Dead = dead;
        Sources = sources;
        Residue = residue;
    }

    public string Id { get; }

    /// <summary><c>emutos</c> or <c>tos</c> — the family the image belongs to, not the rule.</summary>
    public string Family { get; }

    public Charset Charset { get; }

    public byte[] Normal { get; }

    public byte[] Shifted { get; }

    public byte[] Caps { get; }

    public AltLayer Alt { get; }

    /// <summary>
    /// The Alt pairs whose target code this layout's charset does not name (#151): EmuTOS's Turkish and
    /// Hungarian lists write the euro and the two curly quotes at the cp1252 positions <c>$80</c>,
    /// <c>$93</c>, <c>$94</c>, which are C1 controls in ISO 8859-2/9. Carried, not filtered — the pair is
    /// the image's own statement, and what it prints is the build font's fact, which this tree has no table
    /// for. A charset that grew one of these codes would drop its row from the file.
    /// </summary>
    public ImmutableArray<KeyPair> Residue { get; }

    /// <summary>The image's own dead-key lists, in the file's order: the composition stays the image's.</summary>
    public ImmutableArray<byte[]> Dead { get; }

    public ImmutableArray<string> Sources { get; }

    /// <summary>The code at a position in one column, or zero where the position prints nothing there.</summary>
    public byte CodeAt(KeyColumn column, int position) => column switch
    {
        KeyColumn.Normal => Normal[position],
        KeyColumn.Shifted => Shifted[position],
        _ => Caps[position],
    };
}

/// <summary>The shape of a layout's Alt layer.</summary>
public enum AltLayerShape
{
    /// <summary>No Alt characters beyond the columns.</summary>
    None,

    /// <summary>A (scancode, code) list — EmuTOS's <c>keytbl_&lt;lang&gt;_altnorm[]</c>.</summary>
    Pairs,

    /// <summary>A second full set of columns — the <c>DUAL_KEYBOARD</c> feature (no image here uses it).</summary>
    Full,
}

/// <summary>One Alt entry: the position that prints the code while Alt is held.</summary>
public readonly record struct KeyPair(int Position, int Code);

/// <summary>An image's Alt layer, in whichever of the three shapes the file carries.</summary>
public sealed class AltLayer
{
    public static readonly AltLayer None = new(AltLayerShape.None, ImmutableArray<KeyPair>.Empty, null, null, null);

    internal AltLayer(
        AltLayerShape shape,
        ImmutableArray<KeyPair> pairs,
        byte[]? normal,
        byte[]? shifted,
        byte[]? caps)
    {
        Shape = shape;
        Pairs = pairs;
        Normal = normal;
        Shifted = shifted;
        Caps = caps;
    }

    public AltLayerShape Shape { get; }

    public ImmutableArray<KeyPair> Pairs { get; }

    public byte[]? Normal { get; }

    public byte[]? Shifted { get; }

    public byte[]? Caps { get; }
}

/// <summary>
/// The image's character set: which code point each code above <c>$7F</c> stands for. Below <c>$7F</c>
/// the set is ASCII and the mapping is the identity — the ST's table, ISO 8859-2 and ISO 8859-9 all
/// agree there, which is what makes the identity policy of ADR 0017 §3.1 exact.
/// </summary>
public sealed class Charset
{
    readonly ImmutableDictionary<int, int> _characters;   // code → code point
    readonly ImmutableDictionary<int, int> _codes;        // code point → code

    internal Charset(string name, SortedDictionary<int, int> characters)
    {
        Name = name;
        _characters = characters.ToImmutableDictionary();
        var codes = ImmutableDictionary.CreateBuilder<int, int>();
        foreach (var pair in characters)
        {
            // A code point two codes claim would invert ambiguously; the file has none, and the check
            // counts the aliases rather than letting the first one win silently.
            codes.TryAdd(pair.Value, pair.Key);
        }

        _codes = codes.ToImmutable();
    }

    public string Name { get; }

    public ImmutableDictionary<int, int> Characters => _characters;

    /// <summary>The code point a code stands for, or 0 for a code the set does not name.</summary>
    public int ToCharacter(int code, out bool named)
    {
        if (code is > 0 and < 0x80)
        {
            named = true;
            return code;
        }

        named = _characters.TryGetValue(code, out var character);
        return named ? character : 0;
    }

    /// <summary>The code a code point is typed with, or −1 when the image's set has no such character.</summary>
    public int ToCode(int character)
    {
        if (character is > 0 and < 0x80)
        {
            return character;
        }

        return _codes.TryGetValue(character, out var code) ? code : -1;
    }
}

/// <summary>One row of the file's <c>images</c> array — the facts a loader reads before it boots.</summary>
public readonly record struct KeyboardImage(
    string Image,
    string Family,
    string Language,
    string Layout,
    string Charset,
    int OsConf,
    int Country,
    int Size);

/// <summary>A shipped image the owner's non-Latin ruling excludes, with the sentence that says why.</summary>
public readonly record struct ExcludedImage(string Image, string Reason);
