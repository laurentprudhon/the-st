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
/// The data <c>T</c>-spelled symbols of the EmuTOS 1.4 (UK, 256 KB) ROM image at known addresses
/// (the whole ROM is one text section): the named data objects the source carries (the three font
/// headers, the two character-offset word tables, the version string, the NatFeat cookie, the
/// GEM_MUPB record, the dispatch and help tables, …), declared as typed views instead of being
/// decoded as bogus "functions", and the data-only sites (<see cref="DataOnlyAddresses"/>) whose
/// bytes stay <c>d_</c> views and never seed code.
/// </summary>
/// <remarks>
/// The decompiler consults this table only when the image is that ROM (its base, length and the
/// three font names and version bytes at their addresses are the signature): a <c>T</c> row at
/// one of these addresses stops seeding code (<see cref="IsDataSymbol"/>).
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
        (CommandName, 20),
        (NatFeatCookieName, 12),
        (GemMupbName, 12),
    ];

    public const string KeyTblName = "KeyTbl";
    public const string CommandName = "Command";
    public const string NatFeatCookieName = "NatFeatCookie";
    public const string GemMupbName = "GemMupb";

    /// <summary>EmuTOS's native-feature cookie (<c>bios/natfeat.h:16</c>), 12 bytes packed.</summary>
    public const string NatFeatCookieStructText =
        "// EmuTOS's native-feature cookie (roms/emutos-1.4/src/bios/natfeat.h:16 NatFeatCookie), 12 bytes\n" +
        "struct NatFeatCookie {\n" +
        "  u32 magic;              // +0x00  0x20021021 (bios/natfeat.S:73-76)\n" +
        "  u32 nfID;               // +0x04  long (*nfID)(const char *): the 0x7300 rts stub\n" +
        "  u32 nfCall;             // +0x08  long (*nfCall)(long, ...): the 0x7301 rts stub\n" +
        "};\n";

    /// <summary>EmuTOS's GEM memory usage parameters block (<c>include/biosdefs.h:39</c> <c>GEM_MUPB</c>), 12 bytes packed.</summary>
    public const string GemMupbStructText =
        "// EmuTOS's GEM memory usage parameters block (roms/emutos-1.4/src/include/biosdefs.h:39 GEM_MUPB), 12 bytes\n" +
        "struct GemMupb {\n" +
        "  u32 gm_magic;           // +0x00  GEM_MUPB_MAGIC 0x87654321 (include/biosdefs.h:36)\n" +
        "  u32 gm_end;             // +0x04  UBYTE *gm_end: end of the static ST-RAM used by the OS (_end_os_stram)\n" +
        "  u32 gm_init;            // +0x08  PRG_ENTRY *gm_init: start address of the main UI (ui_start)\n" +
        "};\n";

    /// <summary>EmuCON2's command table row (<c>cli/cmdint.c:15</c> <c>COMMAND</c>), 20 bytes packed.</summary>
    public const string CommandStructText =
        "// EmuCON2's builtin command table row (cli/cmdint.c:15 typedef struct { ... } COMMAND), 20 bytes\n" +
        "struct Command {\n" +
        "  u32 name;               // +0x00  const char *name\n" +
        "  u32 synonym;            // +0x04  const char *synonym\n" +
        "  u16 minargs;            // +0x08  WORD minargs\n" +
        "  u16 maxargs;            // +0x0A  WORD maxargs\n" +
        "  u32 func;               // +0x0C  FUNC *func\n" +
        "  u32 help;               // +0x10  const char * const *help\n" +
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
        // #622 item 5: the data the EmuTOS 1.4 source names that the symbol table does not
        // (static arrays, header words, dispatch and help tables), each verified against the source.
        new(0x00E00004, 4, "reseth", "u32", ReverseCType.U32, 0,
            "the OS header's reset handler word, _main (bios/startup.S:82 reseth: .dc.l _main)"),
        new(0x00E00014, 4, "os_magic", "u32", ReverseCType.U32, 0,
            "the OS header's GEM_MUPB word, _ui_mupb (bios/startup.S:94 os_magic: .dc.l _ui_mupb)"),
        new(0x00E02C70, 32, "bconstat_init", "u32", ReverseCType.U32, 8,
            "the eight bconstat() handlers by device number: char_dummy, bconstat1, bconstat2, bconstat3, char_dummy x4 (bios/chardev.c:30 static LONG (* const bconstat_init[8])(void))"),
        new(0x00E02C90, 32, "bconin_init", "u32", ReverseCType.U32, 8,
            "the eight bconin() handlers by device number: bconin0, bconin1, bconin2, bconin3, char_dummy x4 (bios/chardev.c:34)"),
        new(0x00E02CB0, 32, "bcostat_init", "u32", ReverseCType.U32, 8,
            "the eight bcostat() handlers by device number: bcostat0, bcostat1, bcostat2, bcostat4, bcostat3, char_dummy x3 (bios/chardev.c:38)"),
        new(0x00E02CD0, 32, "bconout_init", "u32", ReverseCType.U32, 8,
            "the eight bconout() handlers by device number: bconout0..bconout5, charout_dummy x2 (bios/chardev.c:43)"),
        new(0x00E0A552, 12, "_natfeat_cookie", "struct NatFeatCookie", ReverseCType.StructOf(NatFeatCookieName), 0,
            "the NatFeat cookie record: magic 0x20021021, nfID and nfCall (the 0x7300 / 0x7301 rts stubs) (bios/natfeat.S:73-76 _natfeat_cookie: .dc.l 0x20021021 / nfID / nfCall; bios/natfeat.h:16 NatFeatCookie)"),
        new(0x00E3EC2C, 12, "_ui_mupb", "struct GemMupb", ReverseCType.StructOf(GemMupbName), 0,
            "the GEM memory usage parameters block: gm_magic 0x87654321 (GEM_MUPB_MAGIC), gm_end 0x0001007C (_end_os_stram), gm_init 0x00E1EAA8 (_ui_start) (bios/endrom.c:26 const GEM_MUPB ui_mupb; include/biosdefs.h:36 GEM_MUPB_MAGIC; the OS header's os_magic points here)"),
        new(0x00E14A1A, 1152, "fnt_st_6x6_dat_table", "u16", ReverseCType.U16, 576,
            "the 6x6 font's glyph raster: 576 words equal bios/fnt_st_6x6.c:14 static const UWORD dat_table[576]; the 2 bytes after it are the next object's first word"),
        new(0x00E14EF6, 2048, "fnt_st_8x8_dat_table", "u16", ReverseCType.U16, 1024,
            "the 8x8 font's glyph raster: 1 024 words equal bios/fnt_st_8x8.c:14 dat_table[]; the 2 bytes after it are the next object's first word"),
        new(0x00E15752, 4096, "fnt_st_8x16_dat_table", "u16", ReverseCType.U16, 2048,
            "the 8x16 font's glyph raster: 2 048 words equal bios/fnt_st_8x16.c:14 dat_table[]; the 2 bytes after it are the next object's first word"),
        new(0x00E1DF7C, 16, "solo_tab", "u32", ReverseCType.U32, 4,
            "the four solo-fringe routines: f0_left, f0_right, f0_right, f0_left (vdi/vdi_blit.S:1019-1024 solo_tab)"),
        new(0x00E1DF8C, 128, "frag_tab", "u32", ReverseCType.U32, 32,
            "the sixteen fringe/fill routine pairs (vdi/vdi_blit.S:1031-1052 frag_tab: 16 .dc.l pairs)"),
        new(0x00E1E09A, 64, "log_op", "u32", ReverseCType.U32, 16,
            "the sixteen logical-operation routines mode_00..mode_15 (vdi/vdi_blit.S:1127-1129 log_op)"),
        new(0x00E3DC1A, 440, "cmdtable", "struct Command", ReverseCType.StructOf(CommandName), 22,
            "the EmuCON2 builtin command table: 21 commands and the end marker, 22 x 20 bytes (cli/cmdint.c:140 LOCAL const COMMAND cmdtable[])"),
        new(0x00E3DE5A, 16, "help_edit", "u32", ReverseCType.U32, 4,
            "help_edit[]: 3 string addresses and the NULL terminator (cli/cmdint.c:131)"),
        new(0x00E3DEA0, 12, "help_cat", "u32", ReverseCType.U32, 3,
            "help_cat[]: 2 string addresses and the NULL terminator (cli/cmdint.c:72)"),
        new(0x00E3DEF4, 16, "help_cd", "u32", ReverseCType.U32, 4,
            "help_cd[]: 3 string addresses and the NULL terminator (cli/cmdint.c:74)"),
        new(0x00E3DF86, 20, "help_chmod", "u32", ReverseCType.U32, 5,
            "help_chmod[]: 4 string addresses and the NULL terminator (cli/cmdint.c:77)"),
        new(0x00E3DFA8, 12, "help_cls", "u32", ReverseCType.U32, 3,
            "help_cls[]: 2 string addresses and the NULL terminator (cli/cmdint.c:81)"),
        new(0x00E3E030, 20, "help_cp", "u32", ReverseCType.U32, 5,
            "help_cp[]: 4 string addresses and the NULL terminator (cli/cmdint.c:83)"),
        new(0x00E3E096, 16, "help_echo", "u32", ReverseCType.U32, 4,
            "help_echo[]: 3 string addresses and the NULL terminator (cli/cmdint.c:87)"),
        new(0x00E3E0B4, 12, "help_exit", "u32", ReverseCType.U32, 3,
            "help_exit[]: 2 string addresses and the NULL terminator (cli/cmdint.c:90)"),
        new(0x00E3E146, 20, "help_help", "u32", ReverseCType.U32, 5,
            "help_help[]: 4 string addresses and the NULL terminator (cli/cmdint.c:92)"),
        new(0x00E3E1AA, 16, "help_ls", "u32", ReverseCType.U32, 4,
            "help_ls[]: 3 string addresses and the NULL terminator (cli/cmdint.c:96)"),
        new(0x00E3E1D2, 12, "help_mkdir", "u32", ReverseCType.U32, 3,
            "help_mkdir[]: 2 string addresses and the NULL terminator (cli/cmdint.c:99)"),
        new(0x00E3E278, 20, "help_mode", "u32", ReverseCType.U32, 5,
            "help_mode[]: 4 string addresses and the NULL terminator (cli/cmdint.c:101)"),
        new(0x00E3E2D4, 16, "help_more", "u32", ReverseCType.U32, 4,
            "help_more[]: 3 string addresses and the NULL terminator (cli/cmdint.c:105)"),
        new(0x00E3E336, 16, "help_mv", "u32", ReverseCType.U32, 4,
            "help_mv[]: 3 string addresses and the NULL terminator (cli/cmdint.c:108)"),
        new(0x00E3E39A, 16, "help_path", "u32", ReverseCType.U32, 4,
            "help_path[]: 3 string addresses and the NULL terminator (cli/cmdint.c:111)"),
        new(0x00E3E3CE, 12, "help_pwd", "u32", ReverseCType.U32, 3,
            "help_pwd[]: 2 string addresses and the NULL terminator (cli/cmdint.c:114)"),
        new(0x00E3E40C, 12, "help_ren", "u32", ReverseCType.U32, 3,
            "help_ren[]: 2 string addresses and the NULL terminator (cli/cmdint.c:116)"),
        new(0x00E3E46E, 16, "help_rm", "u32", ReverseCType.U32, 4,
            "help_rm[]: 3 string addresses and the NULL terminator (cli/cmdint.c:118)"),
        new(0x00E3E496, 12, "help_rmdir", "u32", ReverseCType.U32, 3,
            "help_rmdir[]: 2 string addresses and the NULL terminator (cli/cmdint.c:121)"),
        new(0x00E3E4D4, 12, "help_show", "u32", ReverseCType.U32, 3,
            "help_show[]: 2 string addresses and the NULL terminator (cli/cmdint.c:123)"),
        new(0x00E3E4F8, 12, "help_version", "u32", ReverseCType.U32, 3,
            "help_version[]: 2 string addresses and the NULL terminator (cli/cmdint.c:125)"),
        new(0x00E3E532, 12, "help_wrap", "u32", ReverseCType.U32, 3,
            "help_wrap[]: 2 string addresses and the NULL terminator (cli/cmdint.c:127)"),
    ];

    static readonly HashSet<uint> DataSymbolAddresses = Objects.Select(item => item.Address).ToHashSet();

    /// <summary>
    /// The <c>T</c> rows that sit on data and are not named source objects: no declaration takes
    /// their bytes (they stay <c>d_</c> views, or the <c>D</c> row's name) but they never seed
    /// code (#714).
    /// </summary>
    public static readonly ImmutableArray<uint> DataOnlyAddresses =
    [
        0x00E08C98, // 2 bytes: the string literal " " that initinfo.c:66/94/160 passes to cprintf
        0x00E0A580, // 56 bytes: the NatFeat name table NF_NAME\0NF_STDERR\0XHDI\0NF_SHUTDOWN\0BOOTSTRAP\0NF_CONFIG\0\0 (bios/natfeats.c:37-42)
        0x00E3AC28, // 2 bytes: the empty text word the built-in icon blocks share (icon_rs_iconblk[0].ib_ptext; the generated desk resource)
        0x00E3E540, // 76 bytes: the cli/cmdparse.c message literals "more than one redirection\0no filename for redirection\0error in quoted field\0" (cmdparse.c:29/62/68); the cmdparse.o T marker sits on them
        0x00E3EC38, // the zero tail after __etext to the 256 KB image end (emutos.ld:127 __etext = . after .text/.rodata; __data/__edata sit here too)
    ];

    /// <summary>Whether a symbol-table <c>T</c> address holds data, not code: a named source object or a data-only site.</summary>
    public static bool IsDataSymbol(uint address) =>
        DataSymbolAddresses.Contains(address) || DataOnlyAddresses.Contains(address);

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
