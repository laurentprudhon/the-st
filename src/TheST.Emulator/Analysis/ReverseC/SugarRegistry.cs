using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Annotations;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>Which family of tier-3 sugars an entry belongs to: a TOS call or a machine idiom.</summary>
public enum SugarClass
{
    OsCall,
    MachineIdiom
}

/// <summary>How a machine idiom encodes its hardware address: sign-extended 16-bit word, 24-bit long, or sign-extended 32-bit long.</summary>
public enum AddressEncoding
{
    /// <summary><c>abs.w</c>: the 16-bit address word, sign-extended by the 68000 to <c>$FFFFxxxx</c> (the dominant real-world form).</summary>
    Word,

    /// <summary><c>abs.l</c> holding the zero-extended 24-bit address <c>$00FFxxxx</c> (the catalogue's canonical hardware address).</summary>
    Long,

    /// <summary><c>abs.l</c> holding the 28-bit sign-extended address <c>$0FFFxxxx</c>.</summary>
    Long28,

    /// <summary><c>abs.l</c> holding the 32-bit sign-extended address <c>$FFFFxxxx</c> (what a compiler emits for <c>$FFFFxxxx.l</c>).</summary>
    Long32
}

/// <summary>The stack adjust a pushed-selector sugar ends with (the variants real-world call sites were found in).</summary>
public enum OsCleanupStyle
{
    /// <summary><c>addq.l #N,sp</c> for N 1..8, <c>lea N(sp),sp</c> above 8 (the EmuTOS inline bindings).</summary>
    Default,

    /// <summary><c>addq.l #N,sp</c> for N 1..8, <c>adda.w #N,sp</c> above 8 (the Personal Pascal style).</summary>
    AddaW,

    /// <summary><c>addq.l #N,sp</c> for N 1..8, <c>adda.l #N,sp</c> above 8 (the Pure C / DRI style).</summary>
    AddaL,

    /// <summary><c>addq.w #N,sp</c> for N 1..8, <c>lea N(sp),sp</c> above 8.</summary>
    AddqW,

    /// <summary>No adjust instruction: the frame's epilogue (<c>unlk</c> / the return path) restores sp.</summary>
    NoAdjust
}

/// <summary>The fixed pattern a sugar lowers to — the registry's own vocabulary, one pattern per value.</summary>
public enum SugarIdiom
{
    /// <summary>No fixed lowering: the entry is a named refusal (AES/VDI blocks vary per call).</summary>
    None,

    /// <summary>
    /// Arguments pushed right-to-left, selector word pushed last, <c>trap #n</c>, stack adjust. Each argument
    /// expression pins its own push instruction: <c>move.{w,l} expr,-(sp)</c>; <c>pea(address)</c> pushes an
    /// address via PEA; <c>clr()</c> pushes zero via CLR.
    /// </summary>
    PushSelectorTrap,

    /// <summary>
    /// Packed-Pea form of a pushed-selector call: the first word argument and the selector share one
    /// <c>pea $((selector &lt;&lt; 16) | arg0)</c> long (selector high, argument low); any further arguments
    /// are pushed right-to-left before it, then <c>trap #n</c>, stack adjust. No separate selector push.
    /// </summary>
    PackedSelectorPea,

    /// <summary>
    /// Packed-Pea form of a pushed-selector call: the first two word arguments share one
    /// <c>pea $((arg0 &lt;&lt; 16) | arg1)</c> long (arg0 high, arg1 low); any further arguments are pushed
    /// right-to-left before it, then <c>move.w #selector,-(sp)</c>, <c>trap #n</c>, stack adjust.
    /// </summary>
    PackedArgumentsPea,

    /// <summary><c>move.b #reg,address</c> — the YM2149 register select.</summary>
    PsgSelect,

    /// <summary><c>move.b #reg,address</c> ; <c>move.b value,address2</c> — select then data.</summary>
    PsgWrite,

    /// <summary><c>move.w word,address + 2*index</c> — palette register 0..15.</summary>
    PaletteSet,

    /// <summary><c>addi.w #word,address + 2*index</c> — add to a palette register.</summary>
    PaletteAdd,

    /// <summary><c>move.b #mode,address</c> — the shifter resolution mode latch.</summary>
    ShifterMode,

    /// <summary><c>clr.b address</c> — the shifter mode cleared to low resolution (mode 0).</summary>
    ShifterModeClr,

    /// <summary><c>move.b #(1&lt;&lt;bit),address</c> — one MFP source's interrupt enable.</summary>
    MfpEnable,

    /// <summary><c>bset.b #bit,address</c> — one MFP source's interrupt enable read-modify-write.</summary>
    MfpEnableBset,

    /// <summary><c>move.b #~(1&lt;&lt;bit),address</c> — one MFP source's in-service acknowledge.</summary>
    MfpAck,

    /// <summary><c>bclr.b #bit,address</c> — one MFP source's in-service acknowledge read-modify-write.</summary>
    MfpAckBclr,

    /// <summary><c>move.l handler,vectorSlot</c> — an interrupt vector subscribe (abs slot, from the vector table).</summary>
    VectorInstall
}

/// <summary>One sugar argument as the registry names it: its name and width in bytes (1 byte, 2 word, 4 long).</summary>
public sealed record SugarArgument(string Name, int Size);

/// <summary>
/// One sugar registry row: a named semantic item keyed by its catalogue row. <see cref="Refusal"/>
/// is empty when the sugar has one fixed lowering; a non-empty refusal says why the sugar is a
/// named compile error instead (the catalogue row is missing, or the bytes vary per call).
/// </summary>
public sealed record SugarEntry(
    string Name,
    SugarClass Class,
    SugarIdiom Idiom,
    string Signature,
    string Catalogue,
    string Lowering,
    ImmutableArray<SugarArgument> Args,
    string Refusal)
{
    /// <summary>True when the sugar has one fixed lowering.</summary>
    public bool Fixed => Idiom != SugarIdiom.None;

    /// <summary>The trap vector of an OS-call entry (1, 13 or 14; 2 for the refused AES/VDI rows).</summary>
    public int Trap { get; init; }

    /// <summary>The selector of an OS-call entry (the pushed word; AES/VDI: the entry opcode / function code).</summary>
    public int Selector { get; init; }

    /// <summary>The stack adjust of an OS-call entry (one of the real-world variants).</summary>
    public OsCleanupStyle Cleanup { get; init; } = OsCleanupStyle.Default;

    /// <summary>The canonical hardware address of a machine idiom (PSG select, palette base, shifter mode, ISRB, IERB).</summary>
    public uint Address { get; init; }

    /// <summary>The second canonical hardware address where the idiom has two registers (PSG data, ISRA, IERA).</summary>
    public uint Address2 { get; init; }

    /// <summary>How the address operand is encoded (base abs.w, <c>_l</c> 24-bit, <c>_l28</c> 28-bit, <c>_l32</c> 32-bit abs.l).</summary>
    public AddressEncoding Encoding { get; init; } = AddressEncoding.Word;
}

/// <summary>
/// The tier-3 sugar registry: the catalogue's OS calls and machine idioms, each with one fixed
/// lowering and a refusal when the catalogue has no fixed pattern for it. The registry is keyed by
/// the catalogue row (<see cref="TrapTable"/>, <see cref="HardwareRegisters"/>,
/// <see cref="LowMemoryMap"/>) — names, signatures and argument bindings come from the rows, not
/// from a second list. The compiler lowers an entry (<see cref="Lowerer"/>) and the decompiler
/// matches one only when its bytes are exactly the lowering (<c>Decompiler.TryMatchSugar</c>).
/// </summary>
public static class SugarRegistry
{
    static readonly OsCleanupStyle[] CleanupStyles =
        [OsCleanupStyle.Default, OsCleanupStyle.AddaW, OsCleanupStyle.AddaL, OsCleanupStyle.AddqW, OsCleanupStyle.NoAdjust];

    public static readonly ImmutableArray<SugarEntry> Entries = Build();

    static readonly Dictionary<string, SugarEntry> ByName =
        Entries.GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

    static readonly Dictionary<string, ImmutableArray<SugarEntry>> OsVariants = BuildOsVariants();

    static readonly Dictionary<string, ImmutableArray<SugarEntry>> PackedVariants = BuildPackedVariants();

    public static int Count => Entries.Length;

    public static bool TryFind(string name, out SugarEntry entry) => ByName.TryGetValue(name, out entry!);

    public static SugarEntry? Find(string name) => ByName.TryGetValue(name, out SugarEntry? entry) ? entry : null;

    public static ImmutableArray<SugarEntry> OfClass(SugarClass sugarClass) =>
        Entries.Where(entry => entry.Class == sugarClass).ToImmutableArray();

    /// <summary>The five fixed-lowering variants of a pushed-selector trap row, keyed by its base sugar name.</summary>
    public static ImmutableArray<SugarEntry> OsCallVariants(string baseName) =>
        OsVariants.TryGetValue(baseName, out ImmutableArray<SugarEntry> variants) ? variants : ImmutableArray<SugarEntry>.Empty;

    /// <summary>The packed-Pea variants of a pushed-selector trap row (BIOS/XBIOS), keyed by its base sugar name.</summary>
    public static ImmutableArray<SugarEntry> PackedOsCallVariants(string baseName) =>
        PackedVariants.TryGetValue(baseName, out ImmutableArray<SugarEntry> variants) ? variants : ImmutableArray<SugarEntry>.Empty;

    /// <summary>True when a BIOS/XBIOS row's first argument is a word and the packed selector+arg0 Pea form exists.</summary>
    public static bool HasPackedSelectorVariant(TrapRow row) =>
        row.Trap is 13 or 14 && row.StackArguments.Length >= 1 && row.StackArguments[0].Size == 2;

    /// <summary>True when a BIOS/XBIOS row's first two arguments are words and the packed arg0+arg1 Pea form exists.</summary>
    public static bool HasPackedArgumentsVariant(TrapRow row) =>
        row.Trap is 13 or 14 && row.StackArguments.Length >= 2 &&
        row.StackArguments[0].Size == 2 && row.StackArguments[1].Size == 2;

    /// <summary>The base name of a pushed-selector trap row's sugar (family_row), without a clean-up suffix.</summary>
    public static string OsCallName(TrapRow row) => row.Family.ToLowerInvariant() + "_" + row.Name.ToLowerInvariant();

    static Dictionary<string, ImmutableArray<SugarEntry>> BuildOsVariants()
    {
        var map = new Dictionary<string, ImmutableArray<SugarEntry>>(StringComparer.Ordinal);
        foreach (TrapRow row in TrapTable.Rows)
        {
            if (row.Trap is not (1 or 13 or 14))
            {
                continue;
            }

            string baseName = OsCallName(row);
            map[baseName] = CleanupStyles
                .Select(style => ByName[baseName + CleanupSuffix(style)])
                .ToImmutableArray();
        }

        return map;
    }

    static Dictionary<string, ImmutableArray<SugarEntry>> BuildPackedVariants()
    {
        var map = new Dictionary<string, ImmutableArray<SugarEntry>>(StringComparer.Ordinal);
        foreach (TrapRow row in TrapTable.Rows)
        {
            if (row.Trap is not (13 or 14))
            {
                continue;
            }

            string baseName = OsCallName(row);
            var variants = new List<SugarEntry>();
            if (HasPackedSelectorVariant(row))
            {
                foreach (OsCleanupStyle style in CleanupStyles)
                {
                    variants.Add(ByName[baseName + "_selpack" + CleanupSuffix(style)]);
                }
            }

            if (HasPackedArgumentsVariant(row))
            {
                foreach (OsCleanupStyle style in CleanupStyles)
                {
                    variants.Add(ByName[baseName + "_pack" + CleanupSuffix(style)]);
                }
            }

            if (variants.Count > 0)
            {
                map[baseName] = variants.ToImmutableArray();
            }
        }

        return map;
    }

    static string CleanupSuffix(OsCleanupStyle style) => style switch
    {
        OsCleanupStyle.AddaW => "_addaw",
        OsCleanupStyle.AddaL => "_addal",
        OsCleanupStyle.AddqW => "_addqw",
        OsCleanupStyle.NoAdjust => "_noadj",
        _ => string.Empty
    };

    static string RowCatalogue(HardwareRegisterRow? row, uint address) =>
        row is null
            ? "missing hardware row $" + address.ToString("X8", CultureInfo.InvariantCulture)
            : "HardwareRegisters $" + address.ToString("X8", CultureInfo.InvariantCulture) + " \"" + row.Name + "\" (" + row.Provenance + ")";

    static string SelectorText(TrapRow row) => row.Family == "XBIOS"
        ? row.Selector.ToString(CultureInfo.InvariantCulture)
        : "0x" + row.Selector.ToString("X2", CultureInfo.InvariantCulture);

    static string CleanupText(OsCleanupStyle style) => style switch
    {
        OsCleanupStyle.AddaW => "addq.l #N,sp for N 1..8, adda.w #N,sp above 8",
        OsCleanupStyle.AddaL => "addq.l #N,sp for N 1..8, adda.l #N,sp above 8",
        OsCleanupStyle.AddqW => "addq.w #N,sp for N 1..8, lea N(sp),sp above 8",
        OsCleanupStyle.NoAdjust => "no stack adjust (the frame's epilogue restores sp)",
        _ => "addq.l #N,sp for N 1..8, lea N(sp),sp above 8"
    };

    static string AddressText(AddressEncoding encoding, uint address) => encoding switch
    {
        AddressEncoding.Long => "abs.l($" + (address & 0x00FF_FFFF).ToString("X8", CultureInfo.InvariantCulture) + ")",
        AddressEncoding.Long28 => "abs.l($" + LongForm(address, 28).ToString("X8", CultureInfo.InvariantCulture) + ")",
        AddressEncoding.Long32 => "abs.l($" + LongForm(address, 32).ToString("X8", CultureInfo.InvariantCulture) + ")",
        _ => "abs.w($" + (address & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture) + ")"
    };

    /// <summary>The 24-bit canonical address sign-extended to <paramref name="bits"/> bits (28: 0x0FFFxxxx, 32: 0xFFFFxxxx).</summary>
    internal static uint LongForm(uint address, int bits)
    {
        uint canonical = address & 0x00FF_FFFF;
        if ((canonical & 0x0080_0000) == 0)
        {
            return canonical;
        }

        return bits == 28 ? canonical | 0x0F00_0000 : canonical | 0xFF00_0000;
    }

    static string EncodingSuffix(AddressEncoding encoding) => encoding switch
    {
        AddressEncoding.Long => "_l",
        AddressEncoding.Long28 => "_l28",
        AddressEncoding.Long32 => "_l32",
        _ => string.Empty
    };

    static ImmutableArray<SugarEntry> Build()
    {
        var entries = ImmutableArray.CreateBuilder<SugarEntry>();

        // ---- OS calls: one entry per catalogue trap row and stack-adjust variant, keyed by the row ---------
        foreach (TrapRow row in TrapTable.Rows)
        {
            string baseName = OsCallName(row);
            bool pushed = row.Trap is 1 or 13 or 14;
            ImmutableArray<SugarArgument> args = row.StackArguments
                .Select(argument => new SugarArgument(argument.Name, argument.Size))
                .ToImmutableArray();
            string catalogue = "TrapTable trap #" + row.Trap.ToString(CultureInfo.InvariantCulture) + " " + row.Family +
                               " selector " + SelectorText(row) + " (" + row.Name + "); " + row.Provenance;

            if (!pushed)
            {
                entries.Add(new SugarEntry(
                    baseName,
                    SugarClass.OsCall,
                    SugarIdiom.None,
                    row.Signature,
                    catalogue,
                    "none",
                    args,
                    "the AES/VDI call arguments live in the AESPB/VDIPB block and vary per call " +
                    "(d0.w is the entry opcode 200/201/115; the function code is control[0]/contrl[0]) — keep the raw statements")
                {
                    Trap = row.Trap,
                    Selector = row.Selector
                });
                continue;
            }

            foreach (OsCleanupStyle style in CleanupStyles)
            {
                string lowering =
                    "push each argument right-to-left (move.{w,l} <expr>,-(sp); pea(<address>) pushes via pea; " +
                    "clr() pushes zero via clr.{w,l}); move.w #selector,-(sp); trap #" +
                    row.Trap.ToString(CultureInfo.InvariantCulture) + "; " + CleanupText(style);
                entries.Add(new SugarEntry(
                    baseName + CleanupSuffix(style),
                    SugarClass.OsCall,
                    SugarIdiom.PushSelectorTrap,
                    row.Signature,
                    catalogue,
                    lowering,
                    args,
                    string.Empty)
                {
                    Trap = row.Trap,
                    Selector = row.Selector,
                    Cleanup = style
                });
            }

            // ---- packed-Pea BIOS/XBIOS call forms: one Pea long carries two word slots -------------
            // (1) selector + arg0: pea $((selector << 16) | arg0) — the selector high, the argument low;
            //     any further arguments are pushed right-to-left before the pea.
            // (2) arg0 + arg1: pea $((arg0 << 16) | arg1); move.w #selector,-(sp) — the two arguments high
            //     and low, the selector pushed separately; any further arguments before the pea.
            if (HasPackedSelectorVariant(row))
            {
                foreach (OsCleanupStyle style in CleanupStyles)
                {
                    string arg0 = row.StackArguments[0].Name;
                    string rest = row.StackArguments.Length > 1
                        ? "the remaining arguments (" + string.Join(", ", row.StackArguments.Skip(1).Select(argument => argument.Name)) + ") pushed right-to-left before it; "
                        : string.Empty;
                    string packedLowering =
                        "pea $((selector << 16) | " + arg0 + ") — selector 0x" +
                        row.Selector.ToString("X4", CultureInfo.InvariantCulture) + " high, " + arg0 + " low; " + rest +
                        "trap #" + row.Trap.ToString(CultureInfo.InvariantCulture) + "; " + CleanupText(style) +
                        " (packed-Pea call: no separate selector push)";
                    entries.Add(new SugarEntry(
                        baseName + "_selpack" + CleanupSuffix(style),
                        SugarClass.OsCall,
                        SugarIdiom.PackedSelectorPea,
                        row.Signature,
                        catalogue + "; packed-Pea form: one pea carries selector+" + arg0,
                        packedLowering,
                        args,
                        string.Empty)
                    {
                        Trap = row.Trap,
                        Selector = row.Selector,
                        Cleanup = style
                    });
                }
            }

            if (HasPackedArgumentsVariant(row))
            {
                foreach (OsCleanupStyle style in CleanupStyles)
                {
                    string arg0 = row.StackArguments[0].Name;
                    string arg1 = row.StackArguments[1].Name;
                    string rest = row.StackArguments.Length > 2
                        ? "the remaining arguments (" + string.Join(", ", row.StackArguments.Skip(2).Select(argument => argument.Name)) + ") pushed right-to-left before it; "
                        : string.Empty;
                    string packedLowering =
                        "pea $(((" + arg0 + " & 0xFFFF) << 16) | (" + arg1 + " & 0xFFFF)); " + rest +
                        "move.w #selector,-(sp); trap #" + row.Trap.ToString(CultureInfo.InvariantCulture) + "; " +
                        CleanupText(style) + " (packed-Pea call: one pea carries " + arg0 + "+" + arg1 + ")";
                    entries.Add(new SugarEntry(
                        baseName + "_pack" + CleanupSuffix(style),
                        SugarClass.OsCall,
                        SugarIdiom.PackedArgumentsPea,
                        row.Signature,
                        catalogue + "; packed-Pea form: one pea carries " + arg0 + "+" + arg1,
                        packedLowering,
                        args,
                        string.Empty)
                    {
                        Trap = row.Trap,
                        Selector = row.Selector,
                        Cleanup = style
                    });
                }
            }
        }

        // ---- machine idioms: each keyed by its catalogue hardware row / vector row ----------------------
        // Every machine idiom is registered twice: the base name encodes its address abs.w (the
        // 68000 short absolute, which reaches the $FFFFxxxx hardware space by sign extension) and
        // the `_l` variant encodes the same address abs.l.
        void Pair(string name, string signature, SugarIdiom idiom, string refusal,
                  Func<AddressEncoding, string> catalogue, Func<AddressEncoding, string> lowering, uint address, uint address2,
                  params SugarArgument[] args)
        {
            foreach (AddressEncoding encoding in new[] { AddressEncoding.Word, AddressEncoding.Long, AddressEncoding.Long28, AddressEncoding.Long32 })
            {
                entries.Add(new SugarEntry(
                    name + EncodingSuffix(encoding),
                    SugarClass.MachineIdiom,
                    idiom,
                    signature,
                    catalogue(encoding),
                    lowering(encoding),
                    args.ToImmutableArray(),
                    refusal)
                {
                    Encoding = encoding,
                    Address = address,
                    Address2 = address2
                });
            }
        }

        HardwareRegisterRow? psgSelect = HardwareRegisters.Find(0xFF8800);
        HardwareRegisterRow? psgData = HardwareRegisters.Find(0xFF8802);
        bool psgKnown = psgSelect is not null && HardwareRegisters.PsgRegisters.Length == 16;
        Pair(
            "psg_select", "void psg_select(u8 reg)",
            psgKnown ? SugarIdiom.PsgSelect : SugarIdiom.None,
            psgKnown ? string.Empty : "the catalogue has no PSG register select row ($FF8800) and 16-register table",
            _ => psgKnown
                ? RowCatalogue(psgSelect, 0xFF8800) + "; YM2149 register set PsgRegisters ($00-$0F)"
                : RowCatalogue(psgSelect, 0xFF8800),
            encoding => psgKnown
                ? "move.b #reg," + AddressText(encoding, 0xFF8800) + " — reg constant $00..$0F (the YM2149 register set)"
                : "none",
            0xFF8800, 0, new SugarArgument("reg", 1));

        bool psgWriteKnown = psgKnown && psgData is not null;
        Pair(
            "psg_write", "void psg_write(u8 reg, u8 value)",
            psgWriteKnown ? SugarIdiom.PsgWrite : SugarIdiom.None,
            psgWriteKnown ? string.Empty : "the catalogue has no PSG select/data row ($FF8800/$FF8802)",
            _ => psgWriteKnown
                ? RowCatalogue(psgSelect, 0xFF8800) + "; " + RowCatalogue(psgData, 0xFF8802) +
                  "; YM2149 register set PsgRegisters ($00-$0F)"
                : RowCatalogue(psgData, 0xFF8802),
            encoding => psgWriteKnown
                ? "move.b #reg," + AddressText(encoding, 0xFF8800) + "; move.b value," +
                  AddressText(encoding, 0xFF8802) + " — reg constant $00..$0F; value a byte immediate, register or memory operand"
                : "none",
            0xFF8800, 0xFF8802, new SugarArgument("reg", 1), new SugarArgument("value", 1));

        HardwareRegisterRow? palette = HardwareRegisters.Find(0xFF8240);
        bool paletteKnown = palette is not null && palette.Start == 0xFF8240 && palette.End >= 0xFF825E;
        Pair(
            "palette_set", "void palette_set(u8 index, u16 word)",
            paletteKnown ? SugarIdiom.PaletteSet : SugarIdiom.None,
            paletteKnown ? string.Empty : "the catalogue has no palette register row ($FF8240..$FF825E)",
            _ => paletteKnown
                ? RowCatalogue(palette, 0xFF8240) + "; index 0..15 at $FF8240+2*index"
                : RowCatalogue(palette, 0xFF8240),
            encoding => paletteKnown
                ? "move.w word," + AddressText(encoding, 0xFF8240) + "+2*index — index constant 0..15; word a word immediate, register or memory operand"
                : "none",
            0xFF8240, 0, new SugarArgument("index", 1), new SugarArgument("word", 2));

        Pair(
            "palette_add", "void palette_add(u8 index, u16 word)",
            paletteKnown ? SugarIdiom.PaletteAdd : SugarIdiom.None,
            paletteKnown ? string.Empty : "the catalogue has no palette register row ($FF8240..$FF825E)",
            _ => paletteKnown
                ? RowCatalogue(palette, 0xFF8240) + "; index 0..15 at $FF8240+2*index"
                : RowCatalogue(palette, 0xFF8240),
            encoding => paletteKnown
                ? "addi.w #word," + AddressText(encoding, 0xFF8240) + "+2*index — index and word constants ($0000..$FFFF)"
                : "none",
            0xFF8240, 0, new SugarArgument("index", 1), new SugarArgument("word", 2));

        HardwareRegisterRow? shifterMode = HardwareRegisters.Find(0xFF8260);
        bool shifterKnown = shifterMode is not null && shifterMode.Start == 0xFF8260;
        Pair(
            "shifter_mode", "void shifter_mode(u8 mode)",
            shifterKnown ? SugarIdiom.ShifterMode : SugarIdiom.None,
            shifterKnown ? string.Empty : "the catalogue has no shifter mode row ($FF8260)",
            _ => shifterKnown
                ? RowCatalogue(shifterMode, 0xFF8260) + "; $00 low, $01 medium, $02 high, $03 stopped"
                : RowCatalogue(shifterMode, 0xFF8260),
            encoding => shifterKnown
                ? "move.b #mode," + AddressText(encoding, 0xFF8260) + " — mode constant $00..$03"
                : "none",
            0xFF8260, 0, new SugarArgument("mode", 1));

        Pair(
            "shifter_mode_clr", "void shifter_mode_clr(void)",
            shifterKnown ? SugarIdiom.ShifterModeClr : SugarIdiom.None,
            shifterKnown ? string.Empty : "the catalogue has no shifter mode row ($FF8260)",
            _ => RowCatalogue(shifterMode, 0xFF8260),
            encoding => shifterKnown
                ? "clr.b " + AddressText(encoding, 0xFF8260) + " — the compiler's clear for mode 0"
                : "none",
            0xFF8260, 0);

        HardwareRegisterRow? ierb = HardwareRegisters.Find(0xFFFA09);
        HardwareRegisterRow? iera = HardwareRegisters.Find(0xFFFA07);
        bool mfpEnableKnown = ierb is not null && iera is not null && HardwareRegisters.MfpSources.Length == 16;
        string mfpEnableCatalogue = mfpEnableKnown
            ? RowCatalogue(ierb, 0xFFFA09) + "; " + RowCatalogue(iera, 0xFFFA07) + "; MfpSources sources 0..15"
            : RowCatalogue(ierb, 0xFFFA09);
        Pair(
            "mfp_enable", "void mfp_enable(u8 source)",
            mfpEnableKnown ? SugarIdiom.MfpEnable : SugarIdiom.None,
            mfpEnableKnown ? string.Empty : "the catalogue has no MFP IERA/IERB rows or 16-source table",
            _ => mfpEnableCatalogue,
            encoding => mfpEnableKnown
                ? "move.b #(1<<bit)," + AddressText(encoding, 0xFFFA09) + " for sources 0..7, " +
                  AddressText(encoding, 0xFFFA07) + " for sources 8..15 — source constant 0..15"
                : "none",
            0xFFFA09, 0xFFFA07, new SugarArgument("source", 1));

        Pair(
            "mfp_enable_bset", "void mfp_enable_bset(u8 source)",
            mfpEnableKnown ? SugarIdiom.MfpEnableBset : SugarIdiom.None,
            mfpEnableKnown ? string.Empty : "the catalogue has no MFP IERA/IERB rows or 16-source table",
            _ => mfpEnableCatalogue,
            encoding => mfpEnableKnown
                ? "bset.b #bit," + AddressText(encoding, 0xFFFA09) + " for sources 0..7, " +
                  AddressText(encoding, 0xFFFA07) + " for sources 8..15 — source constant 0..15"
                : "none",
            0xFFFA09, 0xFFFA07, new SugarArgument("source", 1));

        HardwareRegisterRow? isrb = HardwareRegisters.Find(0xFFFA11);
        HardwareRegisterRow? isra = HardwareRegisters.Find(0xFFFA0F);
        bool mfpAckKnown = isrb is not null && isra is not null && HardwareRegisters.MfpSources.Length == 16;
        string mfpAckCatalogue = mfpAckKnown
            ? RowCatalogue(isrb, 0xFFFA11) + "; " + RowCatalogue(isra, 0xFFFA0F) + "; MfpSources sources 0..15"
            : RowCatalogue(isrb, 0xFFFA11);
        Pair(
            "mfp_ack", "void mfp_ack(u8 source)",
            mfpAckKnown ? SugarIdiom.MfpAck : SugarIdiom.None,
            mfpAckKnown ? string.Empty : "the catalogue has no MFP ISRA/ISRB rows or 16-source table",
            _ => mfpAckCatalogue,
            encoding => mfpAckKnown
                ? "move.b #~(1<<bit)," + AddressText(encoding, 0xFFFA11) + " for sources 0..7, " +
                  AddressText(encoding, 0xFFFA0F) + " for sources 8..15 — source constant 0..15"
                : "none",
            0xFFFA11, 0xFFFA0F, new SugarArgument("source", 1));

        Pair(
            "mfp_ack_bclr", "void mfp_ack_bclr(u8 source)",
            mfpAckKnown ? SugarIdiom.MfpAckBclr : SugarIdiom.None,
            mfpAckKnown ? string.Empty : "the catalogue has no MFP ISRA/ISRB rows or 16-source table",
            _ => mfpAckCatalogue,
            encoding => mfpAckKnown
                ? "bclr.b #bit," + AddressText(encoding, 0xFFFA11) + " for sources 0..7, " +
                  AddressText(encoding, 0xFFFA0F) + " for sources 8..15 — source constant 0..15"
                : "none",
            0xFFFA11, 0xFFFA0F, new SugarArgument("source", 1));

        bool vectorKnown = LowMemoryMap.Rows.Any(row => row.IsVector);
        LowMemoryRow? vblVector = LowMemoryMap.Rows.FirstOrDefault(row => row.IsVector && row.Address == 0x70);
        string vectorCatalogue = vectorKnown
            ? "LowMemoryMap vector rows (IsVector); e.g. $" +
              (vblVector is null ? "0070 missing" : "0070 \"" + vblVector.Name + "\" (" + vblVector.Provenance + ")")
            : "missing vector rows in LowMemoryMap";
        Pair(
            "vector_install", "void vector_install(u16 slot, u32 handler)",
            vectorKnown ? SugarIdiom.VectorInstall : SugarIdiom.None,
            vectorKnown ? string.Empty : "the catalogue has no vector rows in LowMemoryMap",
            _ => vectorCatalogue,
            encoding => vectorKnown
                ? "move.l handler," + AddressText(encoding, 0) + " — slot a catalogue vector row ($000..$3FF), " +
                  "handler a long immediate, symbol, register or memory operand"
                : "none",
            0x70, 0, new SugarArgument("slot", 2), new SugarArgument("handler", 4));

        return entries.ToImmutable();
    }
}
