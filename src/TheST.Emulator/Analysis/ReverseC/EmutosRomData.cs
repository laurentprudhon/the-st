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
        "};\n" +
        "// EmuTOS's UK keyboard layout record (roms/emutos-1.4/src/bios/ikbd.h), 30 bytes\n" +
        "// (seven pointers, then the feature word): _get_keytbl returns the address of _keytbl_uk.\n" +
        "struct KeyTbl {\n" +
        "  u32 norm;               // +0x00  const UBYTE *norm:  128-entry scancode -> ASCII, unshifted\n" +
        "  u32 shft;               // +0x04  const UBYTE *shft:  shifted\n" +
        "  u32 caps;               // +0x08  const UBYTE *caps:  caps lock\n" +
        "  u32 altnorm;            // +0x0C  alternate layout (empty in the UK layout)\n" +
        "  u32 altshft;            // +0x10\n" +
        "  u32 altcaps;            // +0x14\n" +
        "  u32 dead;               // +0x18  const UBYTE * const *dead: dead-key tables (null here)\n" +
        "  u16 features;           // +0x1C  WORD features (DUAL_KEYBOARD 0x0001; 0 here)\n" +
        "};\n";

    /// <summary>The struct types the EmuTOS declarations carry, with their byte sizes.</summary>
    public static readonly ImmutableArray<(string Name, int Size)> Structs =
    [
        (FontHeadName, 90),
        (KeyTblName, 30),
    ];

    public const string KeyTblName = "KeyTbl";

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
        new(0x00E0173E, 2, "bios_ent", "u16", ReverseCType.U16, 0,
            "12 = the number of BIOS commands (bios/bios.c:1262 const UWORD bios_ent = ARRAY_SIZE(bios_vecs))"),
        new(0x00E01740, 48, "bios_vecs", "u32", ReverseCType.U32, 12,
            "the 12 BIOS command vectors (bios/bios.c:1247 const PFLONG bios_vecs[]: getmpb, bconstat, bconin, bconout, lrwabs, setexc, tickcal, getbpb, bcostat, mediach, drvmap, kbshift)"),
        new(0x00E0183A, 2, "xbios_ent", "u16", ReverseCType.U16, 0,
            "142 = the number of XBIOS commands (bios/xbios.c:1517 const UWORD xbios_ent = ARRAY_SIZE(xbios_vecs))"),
        new(0x00E0183C, 568, "xbios_vecs", "u32", ReverseCType.U32, 142,
            "the 142 XBIOS command vectors (bios/xbios.c:1285 const PFLONG xbios_vecs[]: Initmous, ssbrk, physbase, logbase, getrez, setscreen, setpalette, setcolor, floprd, ...)"),
        new(0x00E03F2E, 30, "_keytbl_uk", "struct KeyTbl", ReverseCType.StructOf(KeyTblName), 0,
            "the UK keyboard layout record (bios/keyb_uk.h:84 static const struct keytbl keytbl_uk; _get_keytbl returns its address)"),
        new(0x00E03F4C, 128, "_keytbl_uk_norm", "u8", ReverseCType.U8, 128,
            "128-entry scancode -> ASCII table, unshifted (bios/keyb_uk.h:17 keytbl_uk_norm)"),
        new(0x00E03FCC, 128, "_keytbl_uk_shft", "u8", ReverseCType.U8, 128,
            "128-entry scancode -> ASCII table, shifted (bios/keyb_uk.h keytbl_uk_shft)"),
        new(0x00E0404C, 128, "_keytbl_uk_caps", "u8", ReverseCType.U8, 128,
            "128-entry scancode -> ASCII table, caps lock (bios/keyb_uk.h keytbl_uk_caps)"),
        new(0x00E040CC, 1, "_keytbl_uk_altnorm", "u8", ReverseCType.U8, 1,
            "alternate layout table, empty in the UK layout (bios/keyb_uk.h:72)"),
        new(0x00E040CD, 1, "_keytbl_uk_altshft", "u8", ReverseCType.U8, 1,
            "alternate layout table, empty in the UK layout (bios/keyb_uk.h:76)"),
        new(0x00E040CE, 1, "_keytbl_uk_altcaps", "u8", ReverseCType.U8, 1,
            "alternate layout table, empty in the UK layout (bios/keyb_uk.h:80)"),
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
