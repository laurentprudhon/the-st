using System.Collections.Immutable;
using System.Text;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>One data object the EmuTOS 1.4 UK ROM image carries at a known address, with its typed declaration.</summary>
public sealed record EmutosRomDataObject(
    uint Address,
    int Length,
    string Name,
    string TypeText,
    ReverseCType Type,
    int ArrayLength,
    string Comment);

/// <summary>
/// The data objects the EmuTOS 1.4 (UK, 256 KB) ROM image carries at known addresses although its
/// symbol table spells them <c>T</c> (the whole ROM is one text section): the three font headers
/// (<c>include/fonthdr.h</c>, <c>bios/fnt_st_*.c</c>), the two character-offset word tables
/// (<c>bios/fnt_off_*.c</c>) and the version string (<c>"1.4\0"</c> at $00E16754).
/// </summary>
/// <remarks>
/// The decompiler consults this table only when the image is that ROM (its base, length and the
/// three font names and version bytes at their addresses are the signature): those symbols stop
/// seeding code (they were decoded as bogus two-instruction "functions") and are declared as
/// <c>struct FontHead</c> / <c>u16[258]</c> / <c>u8[4]</c> views instead.
/// </remarks>
public static class EmutosRomData
{
    public const uint ImageBase = 0x00E00000;
    public const int ImageLength = 262144;

    public const string FontHeadName = "FontHead";

    /// <summary>The EmuTOS font header (<c>roms/emutos-1.4/src/include/fonthdr.h</c>), 90 bytes packed.</summary>
    public const string StructText =
        "// EmuTOS's own font header (roms/emutos-1.4/src/include/fonthdr.h), 90 bytes packed\n" +
        "struct FontHead {\n" +
        "  s16 font_id;            // +0x00\n" +
        "  s16 point;              // +0x02\n" +
        "  u8 name[32];            // +0x04  e.g. \"6x6 system font\"\n" +
        "  u16 first_ade;          // +0x24\n" +
        "  u16 last_ade;           // +0x26\n" +
        "  u16 top;                // +0x28\n" +
        "  u16 ascent;             // +0x2A\n" +
        "  u16 half;               // +0x2C\n" +
        "  u16 descent;            // +0x2E\n" +
        "  u16 bottom;             // +0x30\n" +
        "  u16 max_char_width;     // +0x32\n" +
        "  u16 max_cell_width;     // +0x34\n" +
        "  u16 left_offset;        // +0x36\n" +
        "  u16 right_offset;       // +0x38\n" +
        "  u16 thicken;            // +0x3A\n" +
        "  u16 ul_size;            // +0x3C\n" +
        "  u16 lighten;            // +0x3E\n" +
        "  u16 skew;               // +0x40\n" +
        "  u16 flags;              // +0x42  F_DEFAULT 1, F_HORZ_OFF 2, F_STDFORM 4, F_MONOSPACE 8\n" +
        "  u8* hor_table;          // +0x44  null for the system fonts\n" +
        "  u16* off_table;         // +0x48  the character offset table\n" +
        "  u16* dat_table;         // +0x4C  the glyph raster data\n" +
        "  u16 form_width;         // +0x50\n" +
        "  u16 form_height;        // +0x52\n" +
        "  u32 next_font;          // +0x54  Fonthead *, null at the end of the list\n" +
        "  u16 reserved;           // +0x58  Atari-reserved\n" +
        "};\n";

    public static readonly ImmutableArray<EmutosRomDataObject> Objects =
    [
        new(0x00E145B8, 516, "_off_6x6_table", "u16", ReverseCType.U16, 258,
            "258 words: the 6x6 font's character offset table (bios/fnt_off_6x6.c:14)"),
        new(0x00E147BC, 516, "_off_8x8_table", "u16", ReverseCType.U16, 258,
            "258 words: the 8x8 font's character offset table (bios/fnt_off_8x8.c:14)"),
        new(0x00E149C0, 90, "_fnt_st_6x6", "struct FontHead", ReverseCType.StructOf(FontHeadName), 0,
            "the 6x6 system font header (bios/fnt_st_6x6.c:90 const Fonthead fnt_st_6x6)"),
        new(0x00E14E9C, 90, "_fnt_st_8x8", "struct FontHead", ReverseCType.StructOf(FontHeadName), 0,
            "the 8x8 system font header (bios/fnt_st_8x8.c)"),
        new(0x00E156F8, 90, "_fnt_st_8x16", "struct FontHead", ReverseCType.StructOf(FontHeadName), 0,
            "the 8x16 system font header (bios/fnt_st_8x16.c)"),
        new(0x00E16754, 4, "_version", "u8", ReverseCType.U8, 4,
            "the version string bytes: \"1.4\\0\""),
    ];

    static readonly HashSet<uint> DataSymbolAddresses = Objects.Select(item => item.Address).ToHashSet();

    /// <summary>Whether a symbol-table <c>T</c> address is one of the ROM's known data objects.</summary>
    public static bool IsDataSymbol(uint address) => DataSymbolAddresses.Contains(address);

    /// <summary>Whether the image is the EmuTOS 1.4 UK 256 KB ROM this table describes.</summary>
    public static bool Matches(byte[] image, uint loadBase)
    {
        if (loadBase != ImageBase || image.Length != ImageLength)
        {
            return false;
        }

        return HasAscii(image, 0x149C4, "6x6 system font") &&
               HasAscii(image, 0x14EA0, "8x8 system font") &&
               HasAscii(image, 0x156FC, "8x16 system font") &&
               HasAscii(image, 0x16754, "1.4\0");
    }

    static bool HasAscii(byte[] image, int offset, string text)
    {
        if (offset < 0 || offset + text.Length > image.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (image[offset + i] != (byte)text[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether an access at this address overlaps a reserved object (so no scalar claims it).</summary>
    public static bool Overlaps(uint address, int width)
    {
        foreach (EmutosRomDataObject item in Objects)
        {
            if (address < item.Address + (uint)item.Length && item.Address < address + (uint)width)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The object starting at this address, if any (an <c>out</c> box for the emitter's partition loop).</summary>
    public static EmutosRomDataObject? At(uint address)
    {
        foreach (EmutosRomDataObject item in Objects)
        {
            if (item.Address == address)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>The next reserved object address after <paramref name="address"/>, or the end of the interval.</summary>
    public static uint NextAfter(uint address, int intervalEnd, uint execStart)
    {
        foreach (EmutosRomDataObject item in Objects)
        {
            if (item.Address > address)
            {
                int offset = (int)(item.Address - execStart);
                if (offset < intervalEnd)
                {
                    return item.Address;
                }
            }
        }

        return unchecked(execStart + (uint)intervalEnd);
    }
}
