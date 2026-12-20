using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Debugger;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>An 8-bit-per-channel colour, expanded from a 12-bit palette word for display or PNG.</summary>
public readonly record struct Rgb24(byte R, byte G, byte B)
{
    /// <summary>The colour as <c>#rrggbb</c> with lower-case hex digits.</summary>
    public string Hex =>
        "#" + R.ToString("x2", CultureInfo.InvariantCulture)
            + G.ToString("x2", CultureInfo.InvariantCulture)
            + B.ToString("x2", CultureInfo.InvariantCulture);
}

/// <summary>
/// One palette entry: the ST <c>$0RGB</c> word (three bits per channel: R in bits 8–10, G in 4–6,
/// B in 0–2) beside the STE 12-bit word (four bits per channel: R in bits 8–11, G in 4–7, B in 0–3),
/// and the 8-bit RGB each expands to.
///
/// <para><b>One teachable rule: the machine holds the ST word and paints the rotated STE word.</b>
/// The Shifter's latch stores the word the guest wrote (<c>TheST.Machine.Chips.Video</c>: each
/// quarter of the register is rotated left one bit on its way to the pins — the STE's 12-bit format
/// shifts every old 3-bit palette). So the committed tube face carries the STE word's nibbles: a
/// fresh <c>$0777</c> latch paints <c>$0EEE</c>. <see cref="Colour"/> therefore expands the STE 12-bit
/// word (nibble × 17, the same expansion the frame wire uses); <see cref="StColour"/> expands the
/// 3-bit ST fields (v × 255 / 7) for a reader asking for the ST word's own full-scale colour.</para>
/// </summary>
public readonly record struct PaletteEntry(ushort St0Rgb, ushort Ste12Bit)
{
    /// <summary>The red channel of the ST <c>$0RGB</c> word, 0–7.</summary>
    public int StRed => (St0Rgb >> 8) & 0x07;

    /// <summary>The green channel of the ST <c>$0RGB</c> word, 0–7.</summary>
    public int StGreen => (St0Rgb >> 4) & 0x07;

    /// <summary>The blue channel of the ST <c>$0RGB</c> word, 0–7.</summary>
    public int StBlue => St0Rgb & 0x07;

    /// <summary>The red channel of the STE 12-bit word, 0–15.</summary>
    public int SteRed => (Ste12Bit >> 8) & 0x0F;

    /// <summary>The green channel of the STE 12-bit word, 0–15.</summary>
    public int SteGreen => (Ste12Bit >> 4) & 0x0F;

    /// <summary>The blue channel of the STE 12-bit word, 0–15.</summary>
    public int SteBlue => Ste12Bit & 0x0F;

    /// <summary>The colour the machine paints for this entry — the STE 12-bit word expanded by nibble × 17.</summary>
    public Rgb24 Colour => ExpandSte(Ste12Bit);

    /// <summary>The ST <c>$0RGB</c> word's own colour — each 3-bit channel expanded to 8 bits (v × 255 / 7).</summary>
    public Rgb24 StColour => ExpandSt(St0Rgb);

    /// <summary>The STE 12-bit expansion: each 4-bit channel times 17 (the frame wire's own arithmetic).</summary>
    public static Rgb24 ExpandSte(ushort word) =>
        new((byte)(((word >> 8) & 0x0F) * 17), (byte)(((word >> 4) & 0x0F) * 17), (byte)((word & 0x0F) * 17));

    /// <summary>The ST 3-bit expansion: each channel replicated to 8 bits (v × 255 / 7).</summary>
    public static Rgb24 ExpandSt(ushort word) =>
        new(Expand3((word >> 8) & 0x07), Expand3((word >> 4) & 0x07), Expand3(word & 0x07));

    static byte Expand3(int value) => (byte)(((value << 5) | (value << 2) | (value >> 1)) & 0xFF);

    /// <summary>The machine's own 0RGB rotation: each 4-bit nibble rotated left one bit.</summary>
    public static ushort Rotate(ushort word) =>
        (ushort)((RotateNibble((word >> 12) & 0x0F) << 12)
                 | (RotateNibble((word >> 8) & 0x0F) << 8)
                 | (RotateNibble((word >> 4) & 0x0F) << 4)
                 | RotateNibble(word & 0x0F));

    /// <summary>The inverse of <see cref="Rotate"/>: each nibble rotated right one bit.</summary>
    public static ushort Unrotate(ushort word) =>
        (ushort)((UnrotateNibble((word >> 12) & 0x0F) << 12)
                 | (UnrotateNibble((word >> 8) & 0x0F) << 8)
                 | (UnrotateNibble((word >> 4) & 0x0F) << 4)
                 | UnrotateNibble(word & 0x0F));

    static int RotateNibble(int nibble) => ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01);

    static int UnrotateNibble(int nibble) => ((nibble >> 1) & 0x0F) | ((nibble & 0x01) << 3);
}

/// <summary>
/// A decoded palette: the entries' ST <c>$0RGB</c> and STE 12-bit words side by side, and which word
/// the colour is rendered from (<see cref="Encoding"/>). The machine's latches give ST words; a
/// picture file carrying 12-bit words gives STE words.
/// </summary>
public sealed class Palette
{
    /// <summary>Which word the source carried.</summary>
    public enum WordFormat
    {
        /// <summary>The Shifter's ST <c>$0RGB</c> word (three bits per channel).</summary>
        St0Rgb,

        /// <summary>The STE 12-bit word (four bits per channel).</summary>
        Ste12Bit,
    }

    readonly ImmutableArray<PaletteEntry> _entries;

    Palette(ImmutableArray<PaletteEntry> entries, WordFormat format)
    {
        _entries = entries;
        Encoding = format;
    }

    /// <summary>The word format the palette was read from.</summary>
    public WordFormat Encoding { get; }

    /// <summary>The entries, in index order.</summary>
    public ImmutableArray<PaletteEntry> Entries => _entries;

    /// <summary>The number of entries.</summary>
    public int Count => _entries.Length;

    /// <summary>One entry by colour index.</summary>
    public PaletteEntry this[int index] => _entries[index];

    /// <summary>The 8-bit colour of one entry — the STE 12-bit expansion (what the machine paints).</summary>
    public Rgb24 Colour(int index) => _entries[index].Colour;

    /// <summary>
    /// Build a palette from the Shifter's latches as <see cref="VideoView.Palette"/> answers them:
    /// the stored ST <c>$0RGB</c> words; the STE 12-bit word is the machine's own rotation of each.
    /// </summary>
    public static Palette FromLatches(IEnumerable<ushort> latches)
    {
        var entries = ImmutableArray.CreateBuilder<PaletteEntry>();
        foreach (ushort latch in latches)
        {
            entries.Add(new PaletteEntry(
                St0Rgb: (ushort)(latch & 0x0777),
                Ste12Bit: (ushort)(PaletteEntry.Rotate(latch) & 0x0FFF)));
        }

        return new Palette(entries.ToImmutable(), WordFormat.St0Rgb);
    }

    /// <summary>Build a palette from ST <c>$0RGB</c> words (the latch's own encoding).</summary>
    public static Palette FromStWords(IEnumerable<ushort> words)
    {
        var entries = ImmutableArray.CreateBuilder<PaletteEntry>();
        foreach (ushort word in words)
        {
            entries.Add(new PaletteEntry(
                St0Rgb: (ushort)(word & 0x0777),
                Ste12Bit: (ushort)(PaletteEntry.Rotate(word) & 0x0FFF)));
        }

        return new Palette(entries.ToImmutable(), WordFormat.St0Rgb);
    }

    /// <summary>Build a palette from STE 12-bit words (four bits per channel, no rotation applied).</summary>
    public static Palette FromSteWords(IEnumerable<ushort> words)
    {
        var entries = ImmutableArray.CreateBuilder<PaletteEntry>();
        foreach (ushort word in words)
        {
            ushort masked = (ushort)(word & 0x0FFF);
            entries.Add(new PaletteEntry(
                St0Rgb: (ushort)(PaletteEntry.Unrotate(masked) & 0x0777),
                Ste12Bit: masked));
        }

        return new Palette(entries.ToImmutable(), WordFormat.Ste12Bit);
    }

    /// <summary>The ST <c>$0RGB</c> words, as the machine's latches hold them.</summary>
    public ImmutableArray<ushort> StWords()
    {
        var words = ImmutableArray.CreateBuilder<ushort>(_entries.Length);
        foreach (PaletteEntry entry in _entries)
        {
            words.Add(entry.St0Rgb);
        }

        return words.ToImmutable();
    }

    /// <summary>The STE 12-bit words, as the tube face paints them.</summary>
    public ImmutableArray<ushort> SteWords()
    {
        var words = ImmutableArray.CreateBuilder<ushort>(_entries.Length);
        foreach (PaletteEntry entry in _entries)
        {
            words.Add(entry.Ste12Bit);
        }

        return words.ToImmutable();
    }

    /// <summary>
    /// The machine's 16 palette latches: index 0 black, the rest the reset word <c>$0777</c> —
    /// <c>Video</c>'s own constructor defaults, restated here for an offline fixture.
    /// </summary>
    public static Palette MachineDefault16()
    {
        var words = new ushort[16];
        Array.Fill(words, (ushort)0x0777);
        words[0] = 0x0000;
        return FromStWords(words);
    }
}
