using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Emulator.Analysis.Annotations;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The machine's hardware names as the notation's own vocabulary: every concrete hardware register,
/// every interrupt vector and the value sets the S7 catalogue gives them, emitted as enums in the
/// machine block (<see cref="MachineObjects.Header"/>) so any reversible-C program can say
/// <c>HW_MFP_IERA</c> or <c>VEC_VBL</c> where it would otherwise write a hex address.
/// </summary>
/// <remarks>
/// The source of truth is the tree's own annotation catalogue
/// (<see cref="HardwareRegisters"/> and <see cref="LowMemoryMap"/>) — the same tables the annotator
/// and <c>library registers|vectors</c> read — never an EmuTOS header: EmuTOS is GPL-2, its headers
/// are C for TOS and not the reversible notation, and reversible C is one language for one machine
/// (the-st), whose machine objects (like <c>d0l</c> and <c>sp</c>) are declared by the notation.
/// The values are the addresses the 68000 computes: a hardware register at $FF8604 sign-extends
/// from its abs.w encoding to $FFFF8604 (the same 24-bit cell the machine's decode sees), so the
/// enum value reproduces the instruction's own words. Nothing here is stored or placed: an enum
/// changes no data and no instruction, only the spelling of the name and its declared width.
/// </remarks>
public static class MachineVocabulary
{
    /// <summary>One enumerator: its identifier, value and the underlying width in bytes.</summary>
    public sealed record Entry(string EnumName, string Name, uint Value, int Width, string Note);

    static readonly Lazy<ImmutableArray<Entry>> LazyEntries = new(BuildEntries);
    static readonly Lazy<string> LazyDeclarations = new(RenderDeclarations);
    static readonly Lazy<Dictionary<uint, string>> LazyRegisters = new(BuildRegisterIndex);
    static readonly Lazy<Dictionary<uint, string>> LazyVectors = new(BuildVectorIndex);

    /// <summary>Every enumerator of the vocabulary, in declaration order.</summary>
    public static ImmutableArray<Entry> Entries => LazyEntries.Value;

    /// <summary>The generated declarations text (the enum block) the machine header appends.</summary>
    public static string Declarations() => LazyDeclarations.Value;

    /// <summary>The enumerator naming a hardware register address ($FFFFxxxx or its 24-bit canonical form), if any.</summary>
    public static bool TryRegisterName(uint address, out string name)
    {
        uint canonical = address & 0x00FF_FFFF;
        return LazyRegisters.Value.TryGetValue(canonical, out name!);
    }

    /// <summary>The enumerator naming an interrupt vector slot address, if any.</summary>
    public static bool TryVectorName(uint address, out string name) => LazyVectors.Value.TryGetValue(address & 0xFFFF, out name!);

    /// <summary>Bind every enumerator as a typed constant of its underlying width for the compiler's verifier.</summary>
    public static void ApplyConstants(LowerEnv env)
    {
        foreach (Entry entry in Entries)
        {
            env.Consts[entry.Name] = entry.Value;
            env.ConstWidths[entry.Name] = entry.Width;
        }
    }

    /// <summary>The 32-bit address the 68000 computes for a catalogue address in the $FFxxxx page.</summary>
    static uint AddressValue(uint canonical) => 0xFFFF_0000u | (canonical & 0xFFFFu);

    static ImmutableArray<Entry> BuildEntries()
    {
        var entries = new List<Entry>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var registerAddresses = new HashSet<uint>();

        void Add(string enumName, string name, uint value, int width, string note)
        {
            string unique = name;
            int suffix = 2;
            while (!names.Add(unique))
            {
                unique = name + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            entries.Add(new Entry(enumName, unique, value, width, note));
        }

        // ---- the hardware registers ($FFxxxx page) ----------------------------------------------
        foreach (HardwareRegisterRow row in HardwareRegisters.Rows)
        {
            string family = Slug(row.Family);
            string label = Slug(row.Name, row.Family);
            string name = family.Length > 0 ? "HW_" + family + "_" + label : "HW_" + label;
            uint address = AddressValue(row.Start);
            if (!registerAddresses.Add(row.Start & 0x00FF_FFFF))
            {
                continue;
            }

            Add("MachineRegister", name, address, 4, row.Name + (row.Start != row.End ? $" (first register of the range, ${row.Start & 0xFFFF:X4}-${row.End & 0xFFFF:X4})" : string.Empty));
        }

        // the palette's 16 words and the blitter's 16 halftone words are one row each in the catalogue
        // and one register each on the die
        for (int i = 0; i < 16; i++)
        {
            uint palette = AddressValue(0xFF8240 + (uint)(2 * i));
            registerAddresses.Add(0xFF8240 + (uint)(2 * i));
            Add("MachineRegister", "HW_SHIFTER_PALETTE_" + i.ToString(CultureInfo.InvariantCulture), palette, 4, "palette register " + i.ToString(CultureInfo.InvariantCulture));
            uint halftone = AddressValue(0xFF8A00 + (uint)(2 * i));
            registerAddresses.Add(0xFF8A00 + (uint)(2 * i));
            Add("MachineRegister", "HW_BLITTER_HALFTONE_" + i.ToString(CultureInfo.InvariantCulture), halftone, 4, "blitter halftone word " + i.ToString(CultureInfo.InvariantCulture));
        }

        // ---- the interrupt vectors ($000-$3FF slots) ---------------------------------------------
        var vectorAddresses = new HashSet<uint>();
        foreach (LowMemoryRow row in LowMemoryMap.Rows)
        {
            if (!row.IsVector || !vectorAddresses.Add(row.Address))
            {
                continue;
            }

            string label = Slug(row.Name, "vector");
            Add("MachineVector", "VEC_" + label, row.Address, 2, row.Name);
        }

        // ---- the value sets the catalogue gives --------------------------------------------------
        foreach (PsgRegisterRow row in HardwareRegisters.PsgRegisters)
        {
            string label = Slug(row.Name);
            Add("MachinePsgRegister", "PSG_" + label, (uint)row.Index, 1, row.Name);
        }

        foreach (MfpSourceRow row in HardwareRegisters.MfpSources)
        {
            string label = Slug(row.Name);
            Add("MachineMfpSource", "MFP_SOURCE_" + row.Source.ToString(CultureInfo.InvariantCulture) + "_" + label, (uint)row.Source, 1, row.Name);
        }

        foreach (MfpRegisterRow row in HardwareRegisters.MfpRegisters)
        {
            Add("MachineMfpRegister", "MFP_OFF_" + Slug(row.Name), (uint)row.Offset, 1, row.Name);
        }

        (string, uint)[] shifterModes =
        [
            ("SHIFTER_MODE_LOW", 0),    // 320x200, 16 colours
            ("SHIFTER_MODE_MEDIUM", 1), // 640x200, 4 colours
            ("SHIFTER_MODE_HIGH", 2),   // 640x400, 2 colours
            ("SHIFTER_MODE_STOPPED", 3),
        ];
        foreach ((string name, uint value) in shifterModes)
        {
            Add("MachineShifterMode", name, value, 1, "video resolution mode ($FF8260 bits 1-0)");
        }

        Add("MachineVideoSync", "VIDEO_SYNC_60HZ", 0x00, 1, "video sync mode FREQ bit clear ($FF820A)");
        Add("MachineVideoSync", "VIDEO_SYNC_50HZ", 0x02, 1, "video sync mode FREQ bit set ($FF820A)");

        (string, uint)[] timerControl =
        [
            ("MFP_TIMER_STOPPED", 0),
            ("MFP_TIMER_DIV4", 1),
            ("MFP_TIMER_DIV10", 2),
            ("MFP_TIMER_DIV16", 3),
            ("MFP_TIMER_DIV50", 4),
            ("MFP_TIMER_DIV64", 5),
            ("MFP_TIMER_DIV100", 6),
            ("MFP_TIMER_DIV200", 7),
            ("MFP_TIMER_EVENT_COUNT", 8),
        ];
        foreach ((string name, uint value) in timerControl)
        {
            Add("MachineMfpTimer", name, value, 1, "MFP timer control field (TACR/TBCR bits 3-0, TCDCR prescaler)");
        }

        (string, uint)[] dmaRates =
        [
            ("DMA_RATE_6258HZ", 0),
            ("DMA_RATE_12517HZ", 1),
            ("DMA_RATE_25033HZ", 2),
            ("DMA_RATE_50066HZ", 3),
        ];
        foreach ((string name, uint value) in dmaRates)
        {
            Add("MachineDmaRate", name, value, 1, "STE DMA sound sample rate (SAMPMOD bits 1-0)");
        }

        Add("MachineDmaRate", "DMA_MONO", 0x80, 1, "STE DMA sound mono flag (SAMPMOD bit 7)");

        // ACIA MC6850 control word: clock select (bits 0-1) and the receive-interrupt enable (bit 7)
        Add("MachineAciaControl", "ACIA_CLOCK_DIV1", 0x00, 1, "ACIA control bits 1-0: clock /1");
        Add("MachineAciaControl", "ACIA_CLOCK_DIV16", 0x01, 1, "ACIA control bits 1-0: clock /16");
        Add("MachineAciaControl", "ACIA_CLOCK_DIV64", 0x02, 1, "ACIA control bits 1-0: clock /64 (7 812.5 baud, IKBD)");
        Add("MachineAciaControl", "ACIA_MASTER_RESET", 0x03, 1, "ACIA control bits 1-0: master reset");
        Add("MachineAciaControl", "ACIA_RXINT_ENABLE", 0x80, 1, "ACIA control bit 7: receive interrupt enabled (RIE)");

        // MFP GPIP channel bits ($FFFA01), from the catalogue's GPIP legend
        Add("MachineMfpGpip", "GPIP0_CENTRONICS_BUSY", 0x01, 1, "GPIP bit 0: Centronics busy (tied inactive-high)");
        Add("MachineMfpGpip", "GPIP1_RS232_DCD", 0x02, 1, "GPIP bit 1: RS-232 DCD");
        Add("MachineMfpGpip", "GPIP2_RS232_CTS", 0x04, 1, "GPIP bit 2: RS-232 CTS");
        Add("MachineMfpGpip", "GPIP4_ACIA_IRQ", 0x10, 1, "GPIP bit 4: keyboard/MIDI ACIAs IRQ (wired-OR)");
        Add("MachineMfpGpip", "GPIP5_FDINT_DINT", 0x20, 1, "GPIP bit 5: floppy/disk DMA interrupt");
        Add("MachineMfpGpip", "GPIP6_RS232_RI", 0x40, 1, "GPIP bit 6: RS-232 ring indicator");
        Add("MachineMfpGpip", "GPIP7_SINT", 0x80, 1, "GPIP bit 7: STE sound frame end (SINT XOR MONOMON)");

        (string, uint)[] blitterControl =
        [
            ("BLITTER_BUSY", 0x80),
            ("BLITTER_HOG", 0x40),
            ("BLITTER_SMUDGE", 0x20),
        ];
        foreach ((string name, uint value) in blitterControl)
        {
            Add("MachineBlitterControl", name, value, 1, "blitter control byte ($FF8A3C) bit");
        }

        Add("MachineBlitterControl", "BLITTER_FXSR", 0x80, 1, "blitter control 2 ($FF8A3D) bit 7: FXSR");
        Add("MachineBlitterControl", "BLITTER_NFSR", 0x40, 1, "blitter control 2 ($FF8A3D) bit 6: NFSR");

        Add("MachineMfpVr", "MFP_VR_DEFAULT_BASE", 0x40, 1, "MFP VR default vector base (EmuTOS mfp_init)");
        Add("MachineMfpVr", "MFP_VR_SOFTWARE_EOI", 0x08, 1, "MFP VR bit 3: software end-of-interrupt mode");

        Add("MachineTrapNumber", "TRAP_GEMDOS", 1, 1, "GEMDOS (trap #1)");
        Add("MachineTrapNumber", "TRAP_AES_VDI", 2, 1, "GEM/AES/VDI (trap #2)");
        Add("MachineTrapNumber", "TRAP_BIOS", 13, 1, "BIOS (trap #13)");
        Add("MachineTrapNumber", "TRAP_XBIOS", 14, 1, "XBIOS (trap #14)");

        return entries.ToImmutableArray();
    }

    /// <summary>A C identifier token from a catalogue name, upper-case, with an optional leading family word dropped.</summary>
    static string Slug(string text, string dropLeading = "")
    {
        string trimmed = text.Trim();
        if (dropLeading.Length > 0 &&
            trimmed.StartsWith(dropLeading, StringComparison.OrdinalIgnoreCase) &&
            trimmed.Length > dropLeading.Length && !char.IsLetterOrDigit(trimmed[dropLeading.Length]))
        {
            trimmed = trimmed[dropLeading.Length..];
        }

        var builder = new StringBuilder();
        bool pendingUnderscore = false;
        foreach (char c in trimmed)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                if (pendingUnderscore && builder.Length > 0)
                {
                    builder.Append('_');
                }

                pendingUnderscore = false;
                builder.Append(char.ToUpperInvariant(c));
            }
            else
            {
                pendingUnderscore = true;
            }
        }

        return builder.ToString();
    }

    static Dictionary<uint, string> BuildRegisterIndex()
    {
        var index = new Dictionary<uint, string>();
        // First pass: one name per address (a range row and its first cell share an address).
        foreach (Entry entry in Entries)
        {
            if (entry.EnumName != "MachineRegister")
            {
                continue;
            }

            uint canonical = entry.Value & 0x00FF_FFFF;
            index.TryAdd(canonical, entry.Name);
        }

        // Second pass: the palette word / halftone word names are the cell's own names and win.
        foreach (Entry entry in Entries)
        {
            if (entry.EnumName == "MachineRegister" &&
                (entry.Name.StartsWith("HW_SHIFTER_PALETTE_", StringComparison.Ordinal) ||
                 entry.Name.StartsWith("HW_BLITTER_HALFTONE_", StringComparison.Ordinal)))
            {
                index[entry.Value & 0x00FF_FFFF] = entry.Name;
            }
        }

        return index;
    }

    static Dictionary<uint, string> BuildVectorIndex()
    {
        var index = new Dictionary<uint, string>();
        foreach (Entry entry in Entries)
        {
            if (entry.EnumName != "MachineVector")
            {
                continue;
            }

            index.TryAdd(entry.Value, entry.Name);
        }

        return index;
    }

    static string RenderDeclarations()
    {
        var builder = new StringBuilder();
        builder.Append("// the machine's hardware names — every hardware register, every interrupt vector and the\n");
        builder.Append("// value sets the S7 catalogue gives them (Analysis/Annotations/HardwareRegisters.cs,\n");
        builder.Append("// VectorTable.cs). Declared by the notation, never stored: reusable by any program.\n");
        var groups = new List<string>();
        foreach (Entry entry in Entries)
        {
            if (groups.Count == 0 || groups[^1] != entry.EnumName)
            {
                groups.Add(entry.EnumName);
            }
        }

        foreach (string enumName in groups)
        {
            ImmutableArray<Entry> members = Entries.Where(entry => entry.EnumName == enumName).ToImmutableArray();
            int width = members[0].Width;
            string underlying = width switch { 1 => "u8", 2 => "u16", _ => "u32" };
            builder.Append("enum ").Append(enumName).Append(" : ").Append(underlying).Append(" {\n");
            foreach (Entry entry in members)
            {
                builder.Append("  ").Append(entry.Name).Append(" = 0x")
                    .Append(entry.Value.ToString(width == 4 ? "X8" : width == 2 ? "X4" : "X2", CultureInfo.InvariantCulture))
                    .Append(",  // ").Append(entry.Note).Append('\n');
            }

            builder.Append("};\n");
        }

        return builder.ToString();
    }
}
