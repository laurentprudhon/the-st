using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One hardware register family row: an address range, its name, width, direction, value-field semantics, source link, reset value and provenance.</summary>
/// <remarks>
/// Every row is sourced from the machine's own chip implementations (<c>src/TheST.Machine/Chips</c>) and the
/// per-chip design notes (<c>design/video.md</c>, <c>design/timers-and-events.md</c>,
/// <c>design/disk-path.md</c>, <c>design/input-path.md</c>, <c>design/sound-path.md</c>,
/// <c>design/blitter.md</c>). A field that the implementation does not carry is left empty, never
/// invented. <see cref="Notes"/> keeps the original provenance note; <see cref="Provenance"/> names
/// the file and symbol the facts come from.
/// </remarks>
public sealed record HardwareRegisterRow(
    uint Start,
    uint End,
    string Name,
    int WidthBits,
    string Notes,
    string Family = "",
    string Direction = "",
    string Fields = "",
    string Source = "",
    string Reset = "",
    string Provenance = "");

/// <summary>One YM2149 register: the index written to the PSG select port and the meaning of its byte.</summary>
public sealed record PsgRegisterRow(int Index, string Name, string Fields);

/// <summary>One MFP 68901 interrupt source: its channel bit, its registers, the board line, the producer, the vector and its slot.</summary>
public sealed record MfpSourceRow(
    int Source,
    string Register,
    string Bit,
    string Name,
    string Line,
    string Producer,
    string Enable,
    string Ack,
    int Vector,
    uint VectorSlot);

/// <summary>One MFP 68901 register (odd addresses of $FFFA01–$FFFA2F).</summary>
public sealed record MfpRegisterRow(int Offset, string Name, string Direction, string Fields, string Reset, string Provenance);

/// <summary>The ST/STE hardware register vocabulary: pure data and lookup, no logic.</summary>
public static class HardwareRegisters
{
    // ST hardware lives in the 24-bit $FFxxxx space; the 68000 encodes $FFFF8800 as 00FF8800.
    static uint Canon(uint address) => address & 0x00FF_FFFF;

    public static readonly ImmutableArray<HardwareRegisterRow> Rows = Build();

    public static readonly ImmutableArray<PsgRegisterRow> PsgRegisters = BuildPsgRegisters();

    public static readonly ImmutableArray<MfpSourceRow> MfpSources = BuildMfpSources();

    public static readonly ImmutableArray<MfpRegisterRow> MfpRegisters = BuildMfpRegisters();

    /// <summary>The narrowest row whose range holds the address (a specific register wins over its family range).</summary>
    public static HardwareRegisterRow? Find(uint address)
    {
        uint canonical = Canon(address);
        HardwareRegisterRow? best = null;
        uint bestSpan = uint.MaxValue;
        foreach (HardwareRegisterRow row in Rows)
        {
            if (canonical >= row.Start && canonical <= row.End)
            {
                uint span = row.End - row.Start;
                if (best is null || span < bestSpan)
                {
                    best = row;
                    bestSpan = span;
                }
            }
        }

        return best;
    }

    public static PsgRegisterRow? PsgRegister(int index)
    {
        foreach (PsgRegisterRow row in PsgRegisters)
        {
            if (row.Index == (index & 0xFF))
            {
                return row;
            }
        }

        return null;
    }

    public static MfpSourceRow? MfpSource(int source)
    {
        foreach (MfpSourceRow row in MfpSources)
        {
            if (row.Source == (source & 0x0F))
            {
                return row;
            }
        }

        return null;
    }

    public static MfpRegisterRow? MfpRegister(int offset)
    {
        int index = offset & 0x3F;
        foreach (MfpRegisterRow row in MfpRegisters)
        {
            if (row.Offset == index)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>The default vector slot of an MFP source: vector 64+n at $100 + 4n (VR high nibble $40, EmuTOS mfp_init).</summary>
    public static uint VectorSlot(int source) => (uint)(0x100 + (4 * (source & 0x0F)));

    /// <summary>The MFP sources whose IER/IMR bit is set by a constant write to IERA/IERB/IMRA/IMRB.</summary>
    public static ImmutableArray<MfpSourceRow> MfpSourcesEnabled(uint address, uint value)
    {
        uint canonical = Canon(address);
        bool high = canonical is 0xFFFA07 or 0xFFFA13;
        bool low = canonical is 0xFFFA09 or 0xFFFA15;
        if (!high && !low)
        {
            return ImmutableArray<MfpSourceRow>.Empty;
        }

        var enabled = ImmutableArray.CreateBuilder<MfpSourceRow>();
        foreach (MfpSourceRow source in MfpSources)
        {
            int sourceBit = source.Source >= 8 ? source.Source - 8 : source.Source;
            bool inHigh = source.Source >= 8;
            if ((high && !inHigh) || (low && inHigh))
            {
                continue;
            }

            if (((value >> sourceBit) & 1) != 0)
            {
                enabled.Add(source);
            }
        }

        return enabled.ToImmutable();
    }

    /// <summary>The MFP sources whose IPR/ISR bit is cleared by a constant write (the write rule is value = old & written).</summary>
    public static ImmutableArray<MfpSourceRow> MfpSourcesCleared(uint address, uint value)
    {
        uint canonical = Canon(address);
        bool high = canonical is 0xFFFA0B or 0xFFFA0F;
        bool low = canonical is 0xFFFA0D or 0xFFFA11;
        if (!high && !low)
        {
            return ImmutableArray<MfpSourceRow>.Empty;
        }

        var cleared = ImmutableArray.CreateBuilder<MfpSourceRow>();
        foreach (MfpSourceRow source in MfpSources)
        {
            int sourceBit = source.Source >= 8 ? source.Source - 8 : source.Source;
            bool inHigh = source.Source >= 8;
            if ((high && !inHigh) || (low && inHigh))
            {
                continue;
            }

            if (((value >> sourceBit) & 1) == 0)
            {
                cleared.Add(source);
            }
        }

        return cleared.ToImmutable();
    }

    /// <summary>
    /// The meaning of a constant value written to a register: the field decode of the row the address
    /// names. Null when the address is not a register or the value has no field table.
    /// </summary>
    public static string? DecodeValue(uint address, uint value)
    {
        uint a = Canon(address);
        if (a == 0xFF8800)
        {
            int index = (int)(value & 0xFF);
            PsgRegisterRow? register = PsgRegister(index);
            return register is not null
                ? $"PSG register ${index:X2} = {register.Name}: {register.Fields}"
                : $"PSG select ${index:X2} is outside the YM2149 register set ($00-$0F)";
        }

        if (a >= 0xFF8240 && a <= 0xFF825E)
        {
            int index = (int)((a - 0xFF8240) / 2);
            ushort word = (ushort)(value & 0x0FFF);
            int r = (word >> 8) & 0x07;
            int g = (word >> 4) & 0x07;
            int b = word & 0x07;
            ushort painted = (ushort)((RotateNibble((word >> 8) & 0x0F) << 8)
                                      | (RotateNibble((word >> 4) & 0x0F) << 4)
                                      | RotateNibble(word & 0x0F));
            return $"palette {index}: ${word:X4} ST $0RGB = R{r} G{g} B{b}; the Shifter paints ${painted:X4} (R{(painted >> 8) & 0x0F} G{(painted >> 4) & 0x0F} B{painted & 0x0F}, STE nibbles)";
        }

        if (a is 0xFF8260 or 0xFF8261)
        {
            return (value & 0x03) switch
            {
                0 => "shifter mode 00 = 320x200, 16 colours (4 planes, low res)",
                1 => "shifter mode 01 = 640x200, 4 colours (2 planes, medium res)",
                2 => "shifter mode 10 = 640x400, 2 colours (1 plane, mono)",
                _ => "shifter mode 11 = stopped (GLUE times as high res)"
            };
        }

        if (a == 0xFF820A)
        {
            bool fifty = (value & 0x02) != 0;
            return $"sync {(fifty ? "$02" : "$00")}: {(fifty ? "50 Hz" : "60 Hz")} (FREQ bit 1); bit 0 stored and ignored (genlock)";
        }

        if (a == 0xFF820F)
        {
            return $"line width: {value & 0xFF} extra word(s) skipped per line = {(value & 0xFF) * 2} byte(s) added to the line stride";
        }

        if (a >= 0xFFFA00 && a <= 0xFFFA3F)
        {
            return DecodeMfp((int)((a - 0xFFFA00) & 0x3F), value);
        }

        if (a is 0xFF8606 or 0xFF860A or 0xFF860C or 0xFF860E)
        {
            return DecodeDmaMode(value);
        }

        if (a == 0xFF8901)
        {
            return $"SCNTL: bit 0 enable = {(value & 1) != 0}, bit 1 repeat at frame end = {(value & 2) != 0}";
        }

        if (a is 0xFF8920 or 0xFF8921)
        {
            int rate = (int)(value & 0x03);
            string[] rates = ["6 258 Hz", "12 517 Hz", "25 033 Hz", "50 066 Hz"];
            return $"SAMPMOD: rate {rate} = {rates[rate]}, {((value & 0x80) != 0 ? "mono" : "stereo")}; bits 2-3 do not exist";
        }

        if (a is 0xFFFC00 or 0xFFFC01 or 0xFFFC04 or 0xFFFC05)
        {
            if ((a & 1) == 0)
            {
                return "ACIA address is even: $FFFC00/$FFFC04 are the control (write) / status (read) registers on the high lane";
            }

            return DecodeAciaControl(value);
        }

        if (a == 0xFF8A3A)
        {
            return $"HOP: halftone operation {value & 0x03}";
        }

        if (a == 0xFF8A3B)
        {
            return $"LOP: logic operation {value & 0x0F}";
        }

        if (a == 0xFF8A3C)
        {
            var text = new StringBuilder();
            text.Append($"blitter control: {((value & 0x80) != 0 ? "BUSY=1 (start)" : "BUSY=0 (stop)")}");
            text.Append($", HOG={(value & 0x40) != 0}, SMUDGE={(value & 0x20) != 0}, line number {value & 0x0F}");
            return text.ToString();
        }

        if (a == 0xFF8A3D)
        {
            return $"blitter control 2: FXSR={(value & 0x80) != 0}, NFSR={(value & 0x40) != 0}, SKEW {value & 0x0F}";
        }

        return null;
    }

    static int RotateNibble(int nibble) => (((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01));

    static string DecodeMfp(int offset, uint value)
    {
        int index = (offset | 1) & 0x3F;
        byte data = (byte)(value & 0xFF);
        switch (index)
        {
            case 0x01:
                return DescribeBits("GPIP", data, 8, "GPIP0 BUSY, GPIP1 DCD, GPIP2 CTS, GPIP3, GPIP4 ACIAs IRQ, GPIP5 FDINT+DINT, GPIP6 RI, GPIP7 SINT XOR MONOMON");
            case 0x03:
                return DescribeBits("AER", data, 8, "GPIP0..7 edge select (1 = count the transition whose new level equals the bit)");
            case 0x05:
                return DescribeBits("DDR", data, 8, "GPIP0..7 direction (1 = output; 0 = input at reset)");
            case 0x07:
                return DescribeSources("IERA", data, true, "enables");
            case 0x09:
                return DescribeSources("IERB", data, false, "enables");
            case 0x0B:
                return DescribeSources("IPRA", data, true, "clears pending (write 0 clears; write 1 leaves) for");
            case 0x0D:
                return DescribeSources("IPRB", data, false, "clears pending (write 0 clears; write 1 leaves) for");
            case 0x0F:
                return DescribeSources("ISRA", data, true, "clears in-service (write 0 acks; write 1 leaves) for");
            case 0x11:
                return DescribeSources("ISRB", data, false, "clears in-service (write 0 acks; write 1 leaves) for");
            case 0x13:
                return DescribeSources("IMRA", data, true, "unmasks (IMR is a second enable, not a mask, both IER and IMR must be set) for");
            case 0x15:
                return DescribeSources("IMRB", data, false, "unmasks (IMR is a second enable, not a mask, both IER and IMR must be set) for");
            case 0x17:
                return $"VR: vector base ${(data & 0xF0):X2} (source n -> vector {(data & 0xF0) + 0}+n), S bit 3 = {(data & 0x08) != 0} (software EOI); bits 0-2 unused";
            case 0x19:
                return $"TACR ${data & 0x0F:X}: {TimerControlField(data & 0x0F)}";
            case 0x1B:
                return $"TBCR ${data & 0x0F:X}: {TimerControlField(data & 0x0F)}";
            case 0x1D:
                return $"TCDCR: Timer C ${(data >> 4) & 0x07:X} = {TimerControlField((data >> 4) & 0x07)}, Timer D ${data & 0x07:X} = {TimerControlField(data & 0x07)}";
            case 0x1F:
                return $"TADR: reload value {data} (0 = 256)";
            case 0x21:
                return $"TBDR: reload value {data} (0 = 256)";
            case 0x23:
                return $"TCDR: reload value {data} (0 = 256)";
            case 0x25:
                return $"TDDR: reload value {data} (0 = 256)";
            case 0x27:
            case 0x29:
            case 0x2B:
            case 0x2D:
            case 0x2F:
                return $"USART stub register ${index:X2}: stored, never sets a pending bit (design/timers-and-events.md section 7)";
            default:
                return $"unassigned MFP register ${index:X2}";
        }
    }

    static string DescribeSources(string register, byte data, bool high, string verb)
    {
        var names = new StringBuilder();
        for (int bit = 0; bit < 8; bit++)
        {
            int source = high ? 8 + bit : bit;
            MfpSourceRow? row = MfpSource(source);
            string meaning;
            if (verb.StartsWith("enables", StringComparison.Ordinal) || verb.StartsWith("unmasks", StringComparison.Ordinal))
            {
                if (((data >> bit) & 1) == 0)
                {
                    continue;
                }

                meaning = row is not null ? row.Name : "?";
            }
            else
            {
                if (((data >> bit) & 1) != 0)
                {
                    continue;
                }

                meaning = row is not null ? row.Name : "?";
            }

            if (names.Length > 0)
            {
                names.Append(", ");
            }

            names.Append(source).Append(' ').Append(meaning);
            if (row is not null && verb.StartsWith("enables", StringComparison.Ordinal))
            {
                names.Append(" -> vector $").Append(row.VectorSlot.ToString("X3", CultureInfo.InvariantCulture));
            }
        }

        return names.Length == 0
            ? $"{register} ${data:X2}: {verb} none"
            : $"{register} ${data:X2}: {verb} {names}";
    }

    static string DescribeBits(string register, byte data, int count, string legend)
    {
        var set = new StringBuilder();
        for (int bit = 0; bit < count; bit++)
        {
            if (((data >> bit) & 1) != 0)
            {
                if (set.Length > 0)
                {
                    set.Append(',');
                }

                set.Append('b').Append(bit);
            }
        }

        return $"{register} ${data:X2}: bits set [{(set.Length == 0 ? "none" : set.ToString())}]; {legend}";
    }

    static string TimerControlField(int field)
    {
        if (field == 0)
        {
            return "stopped (0)";
        }

        if (field == 8)
        {
            return "event count (8; counts the DE/Timer B edges)";
        }

        int prescaler = field & 0x07;
        string divider = prescaler switch
        {
            1 => "/4",
            2 => "/10",
            3 => "/16",
            4 => "/50",
            5 => "/64",
            6 => "/100",
            7 => "/200",
            _ => "stopped"
        };
        string folded = field > 8 ? " (fields 9-15 fold to delay mode on the low three bits)" : string.Empty;
        return $"delay mode prescaler ${prescaler:X} = {divider}{folded}";
    }

    static string DecodeDmaMode(uint value)
    {
        var text = new StringBuilder();
        text.Append($"DMA mode: CA1(FDC A0)={(value & 0x0002) != 0}, CA2(FDC A1)={(value & 0x0004) != 0}");
        text.Append($", {((value & 0x0008) != 0 ? "HDC=1 (ACSI port)" : "FDC=0 (WD1772 behind the window)")}");
        text.Append($", $FF8604={((value & 0x0010) != 0 ? "sector count" : "device window")}");
        text.Append($", gate DRQ to FDC={(value & 0x0080) != 0}, direction={((value & 0x0100) != 0 ? "memory -> device (write)" : "device -> memory (read)")}");
        return text.ToString();
    }

    static string DecodeAciaControl(uint value)
    {
        byte data = (byte)(value & 0xFF);
        int field = data & 0x03;
        string clock = field switch
        {
            0 => "/1",
            1 => "/16",
            2 => "/64",
            _ => "master reset"
        };
        string word = ((data >> 2) & 0x07) switch
        {
            0 => "7 bits, even parity, 2 stop",
            1 => "7 bits, odd parity, 2 stop",
            2 => "7 bits, even parity, 1 stop",
            3 => "7 bits, odd parity, 1 stop",
            4 => "8 bits, no parity, 2 stop",
            5 => "8 bits, no parity, 1 stop",
            6 => "8 bits, even parity, 1 stop",
            _ => "8 bits, odd parity, 1 stop"
        };
        string transmit = ((data >> 5) & 0x03) switch
        {
            0 => "RTS low, TxINT off (RLTID)",
            1 => "RTS low, TxINT on (RLTIE)",
            2 => "RTS high, TxINT off (RHTID)",
            _ => "RTS low, TxINT off, send break (RLTIDSB)"
        };
        string receive = ((data >> 7) & 1) != 0 ? "RxINT enabled (RIE)" : "RxINT disabled (RID)";
        return $"ACIA control ${data:X2}: clock {clock}; {word}; {transmit}; {receive}";
    }

    static ImmutableArray<PsgRegisterRow> BuildPsgRegisters() =>
    [
        new(0x00, "R0 channel A tone period fine", "8 bits, low half of the 12-bit channel A period (fT = 2 MHz / (16 x TP))"),
        new(0x01, "R1 channel A tone period coarse", "low 4 bits, high half of the channel A period"),
        new(0x02, "R2 channel B tone period fine", "8 bits, low half of the channel B period"),
        new(0x03, "R3 channel B tone period coarse", "low 4 bits, high half of the channel B period"),
        new(0x04, "R4 channel C tone period fine", "8 bits, low half of the channel C period"),
        new(0x05, "R5 channel C tone period coarse", "low 4 bits, high half of the channel C period"),
        new(0x06, "R6 noise period", "low 5 bits, fN = 2 MHz / (16 x NP); 17-stage LFSR, taps 17 and 14"),
        new(0x07, "R7 mixer and port directions", "bits 0-2 tone enable per channel A/B/C (0 = enabled), bits 3-5 noise enable per channel A/B/C (0 = enabled), bit 6 port A direction (0 = input), bit 7 port B direction (0 = input)"),
        new(0x08, "R8 channel A level", "bit 4 mode: 0 = fixed 4-bit level (bits 0-3), 1 = envelope output"),
        new(0x09, "R9 channel B level", "bit 4 mode: 0 = fixed 4-bit level (bits 0-3), 1 = envelope output"),
        new(0x0A, "R10 channel C level", "bit 4 mode: 0 = fixed 4-bit level (bits 0-3), 1 = envelope output"),
        new(0x0B, "R11 envelope period fine", "8 bits, low half of the 16-bit envelope period (fE = 2 MHz / (256 x EP))"),
        new(0x0C, "R12 envelope period coarse", "8 bits, high half of the envelope period"),
        new(0x0D, "R13 envelope shape", "bits 3-0: CONT (b3), ATT (b2), ALT (b1), HOLD (b0)"),
        new(0x0E, "R14 port A data", "8-bit latch; bits 0-7: IOA0 floppy side select (active low), IOA1/IOA2 drive 0/1 selects, IOA3/IOA4 RTS/DTR, IOA5 printer STROBE, IOA6 GPO, IOA7 unconnected"),
        new(0x0F, "R15 port B data", "8-bit latch: Centronics data bus (printer reads PortB)")
    ];

    static ImmutableArray<MfpSourceRow> BuildMfpSources() =>
    [
        // design/timers-and-events.md section 4 (source table) and section 7 (GPIP channel map); EmuTOS mfp.c enable_mfp_interrupt
        new(15, "IPRA", "IPRA 7", "SINT (STE sound frame end)", "SINT", "System Control Unit / Sound", "IERA bit 7 + IMRA bit 7", "IACK, or ISRA bit 7 write 0", 79, 0x13C),
        new(14, "IPRA", "IPRA 6", "RS-232 ring indicator", "GPIP6 (RI)", "tied inactive-high", "IERA bit 6 + IMRA bit 6", "IACK, or ISRA bit 6 write 0", 78, 0x138),
        new(13, "IPRA", "IPRA 5", "Timer A", "TAI (Timer A)", "its own counter (Timer A)", "IERA bit 5 + IMRA bit 5", "IACK, or ISRA bit 5 write 0", 77, 0x134),
        new(12, "IPRA", "IPRA 4", "USART receive buffer full", "USART", "stub, never sets", "IERA bit 4 + IMRA bit 4", "IACK, or ISRA bit 4 write 0", 76, 0x130),
        new(11, "IPRA", "IPRA 3", "USART receive error", "USART", "stub, never sets", "IERA bit 3 + IMRA bit 3", "IACK, or ISRA bit 3 write 0", 75, 0x12C),
        new(10, "IPRA", "IPRA 2", "USART transmit buffer empty", "USART", "stub, never sets", "IERA bit 2 + IMRA bit 2", "IACK, or ISRA bit 2 write 0", 74, 0x128),
        new(9, "IPRA", "IPRA 1", "USART transmit error", "USART", "stub, never sets", "IERA bit 1 + IMRA bit 1", "IACK, or ISRA bit 1 write 0", 73, 0x124),
        new(8, "IPRA", "IPRA 0", "Timer B", "DE (Timer B)", "its own counter (Timer B counts DE edges)", "IERA bit 0 + IMRA bit 0", "IACK, or ISRA bit 0 write 0", 72, 0x120),
        new(7, "IPRB", "IPRB 7", "FDINT + DINT (floppy / disk DMA)", "GPIP5 (FDINT)", "Disk (WD1772 INTRQ through the GSTMCU NOR)", "IERB bit 7 + IMRB bit 7", "IACK, or ISRB bit 7 write 0", 71, 0x11C),
        new(6, "IPRB", "IPRB 6", "keyboard/MIDI ACIA", "GPIP4 (N6850)", "Controllers (keyboard and MIDI ACIAs, wired-OR)", "IERB bit 6 + IMRB bit 6", "IACK, or ISRB bit 6 write 0", 70, 0x118),
        new(5, "IPRB", "IPRB 5", "Timer C", "Timer C", "its own counter (200 Hz tick)", "IERB bit 5 + IMRB bit 5", "IACK, or ISRB bit 5 write 0", 69, 0x114),
        new(4, "IPRB", "IPRB 4", "Timer D", "Timer D", "arithmetic only (USART baud rate stub)", "IERB bit 4 + IMRB bit 4", "IACK, or ISRB bit 4 write 0", 68, 0x110),
        new(3, "IPRB", "IPRB 3", "BINT (blitter done)", "BINT", "Blitter", "IERB bit 3 + IMRB bit 3", "IACK, or ISRB bit 3 write 0", 67, 0x10C),
        new(2, "IPRB", "IPRB 2", "RS-232 CTS", "GPIP2 (CTS)", "tied inactive-high", "IERB bit 2 + IMRB bit 2", "IACK, or ISRB bit 2 write 0", 66, 0x108),
        new(1, "IPRB", "IPRB 1", "RS-232 DCD", "GPIP1 (DCD)", "tied inactive-high", "IERB bit 1 + IMRB bit 1", "IACK, or ISRB bit 1 write 0", 65, 0x104),
        new(0, "IPRB", "IPRB 0", "Centronics busy", "GPIP0 (BUSY)", "tied inactive-high", "IERB bit 0 + IMRB bit 0", "IACK, or ISRB bit 0 write 0", 64, 0x100)
    ];

    static ImmutableArray<MfpRegisterRow> BuildMfpRegisters() =>
    [
        new(0x01, "GPIP", "read/write", "data register latch where DDR says output, input buffer level where input; GPIP0 BUSY, GPIP1 DCD, GPIP2 CTS, GPIP3, GPIP4 ACIAs IRQ, GPIP5 FDINT+DINT, GPIP6 RI, GPIP7 SINT XOR MONOMON", "0x00 latch (pins at rest $FB)", "src/TheST.Machine/Chips/TimersAndEvents.cs TimersAndEvents.Register/ReadRegister"),
        new(0x03, "AER", "read/write", "GPIP0..7 edge select: a channel's pending bit sets when the new level equals its AER bit (GPIP XOR AER falls)", "0x00", "TimersAndEvents.cs Register (case 0x03)"),
        new(0x05, "DDR", "read/write", "GPIP0..7 direction: 1 = output, 0 = input", "0x00 (all inputs)", "TimersAndEvents.cs Register (case 0x05)"),
        new(0x07, "IERA", "read/write", "interrupt enable, sources 8-15 (bit n = source n+8); writing 0 clears that pending bit", "0x00", "TimersAndEvents.cs Register (case 0x07); design/timers-and-events.md section 6"),
        new(0x09, "IERB", "read/write", "interrupt enable, sources 0-7 (bit n = source n); writing 0 clears that pending bit", "0x00", "TimersAndEvents.cs Register (case 0x09)"),
        new(0x0B, "IPRA", "read/write", "interrupt pending, sources 8-15; write value = old & written (write 0 clears, write 1 leaves)", "0x00", "TimersAndEvents.cs Register (case 0x0B)"),
        new(0x0D, "IPRB", "read/write", "interrupt pending, sources 0-7; write value = old & written (write 0 clears, write 1 leaves)", "0x00", "TimersAndEvents.cs Register (case 0x0D)"),
        new(0x0F, "ISRA", "read/write", "in-service, sources 8-15; write value = old & written (write 0 acks, write 1 leaves)", "0x00", "TimersAndEvents.cs Register (case 0x0F)"),
        new(0x11, "ISRB", "read/write", "in-service, sources 0-7; write value = old & written (write 0 acks, write 1 leaves)", "0x00", "TimersAndEvents.cs Register (case 0x11)"),
        new(0x13, "IMRA", "read/write", "interrupt mask A, sources 8-15; a second enable (IRQ = pending AND IER AND IMR), not a mask", "0x00", "TimersAndEvents.cs Connected()/Register (case 0x13)"),
        new(0x15, "IMRB", "read/write", "interrupt mask B, sources 0-7; a second enable (IRQ = pending AND IER AND IMR), not a mask", "0x00", "TimersAndEvents.cs Connected()/Register (case 0x15)"),
        new(0x17, "VR", "read/write", "high nibble = vector base (default $40 in EmuTOS mfp_init; vector byte = (VR & 0xF0) + selected source n), bit 3 = S (1 = software EOI, 0 = clearing it clears all in-service bits), bits 0-2 unused", "0x00 (/RESET)", "TimersAndEvents.cs Register (case 0x17), TryVector; bios/mfp.c mfp_init"),
        new(0x19, "TACR", "read/write", "low nibble = Timer A control: 0 stopped, 1 /4, 2 /10, 3 /16, 4 /50, 5 /64, 6 /100, 7 /200, 8 event count, 9-15 fold to delay mode on the low three bits", "0x00", "TimersAndEvents.cs Register (case 0x19), Divider/DelayDivider"),
        new(0x1B, "TBCR", "read/write", "low nibble = Timer B control, same encoding as TACR", "0x00", "TimersAndEvents.cs Register (case 0x1B)"),
        new(0x1D, "TCDCR", "read/write", "bits 6-4 = Timer C prescaler (0 stopped, 1 /4, 2 /10, 3 /16, 4 /50, 5 /64, 6 /100, 7 /200), bits 2-0 = Timer D prescaler (same encoding), bits 7 and 3 unused", "0x00", "TimersAndEvents.cs Register (case 0x1D)"),
        new(0x1F, "TADR", "read/write", "Timer A data/reload: 8-bit count, 0 = 256; a write while the timer runs is armed until the next expiry; a read returns the live main counter captured at the DS edge", "0x00", "TimersAndEvents.cs Register (case 0x1F), LoadStoppedCounter"),
        new(0x21, "TBDR", "read/write", "Timer B data/reload: 8-bit count, 0 = 256; armed while running", "0x00", "TimersAndEvents.cs Register (case 0x21)"),
        new(0x23, "TCDR", "read/write", "Timer C data/reload: 8-bit count, 0 = 256; armed while running", "0x00", "TimersAndEvents.cs Register (case 0x23)"),
        new(0x25, "TDDR", "read/write", "Timer D data/reload: 8-bit count, 0 = 256; Timer D is arithmetic only on this machine", "0x00", "TimersAndEvents.cs Register (case 0x25)"),
        new(0x27, "SCR", "read/write", "USART synchronous character register (stub)", "0x00", "TimersAndEvents.cs Register (case 0x27)"),
        new(0x29, "UCR", "read/write", "USART control register (stub)", "0x00", "TimersAndEvents.cs Register (case 0x29)"),
        new(0x2B, "RSR", "read/write", "USART receive status register (stub)", "0x00", "TimersAndEvents.cs Register"),
        new(0x2D, "TSR", "read/write", "USART transmit status register (stub)", "0x00", "TimersAndEvents.cs Register"),
        new(0x2F, "UDR", "read/write", "USART data register (stub: accepted and discarded)", "0x00", "TimersAndEvents.cs Register (case 0x2F)")
    ];

    static ImmutableArray<HardwareRegisterRow> Build() =>
    [
        // ---- System Control Unit: memory configuration -------------------------------------------
        new(0xFF8001, 0xFF8001, "Memory configuration (RCONFIG)", 8, "GSTMCU RCONFIG", "SCU", "read/write",
            "bits 3-2: bank size code (00 = 128 KB, 01 = 512 KB, 10 = 2 MB, 11 undecoded); bits 1-0 stored but unused (both banks share the size on the GSTMCU); low nibble stored (& 0x0F)",
            "", "0x00 (/RESET)", "src/TheST.Machine/Chips/SystemControlUnit.cs MmuBankBytes/TranslateRam; SystemControlUnit.Surface.cs HasReadNet/HeldAt"),

        // ---- Shifter / GSTMCU video registers ----------------------------------------------------
        new(0xFF8201, 0xFF8201, "Video base address high", 8, "shifter [175]", "shifter", "read/write",
            "bits 5-0: A23-A18 of the video base (stored & 0x3F); a write to high or middle resets base low ($FF820D = 0)",
            "", "0x00", "SystemControlUnit.Surface.cs WriteRegister/HasReadNet (RVIDBHB)"),
        new(0xFF8203, 0xFF8203, "Video base address middle", 8, "shifter [175]", "shifter", "read/write",
            "bits 7-0: A17-A10 of the video base; a write resets base low ($FF820D = 0)",
            "", "0x00", "SystemControlUnit.Surface.cs WriteRegister/HasReadNet (RVIDBHM)"),
        new(0xFF8205, 0xFF8205, "Video address counter high (STE)", 8, "shifter [175]", "shifter", "read/write",
            "running video address A23-A16 (a snapshot at the chip clock); a write replaces that byte of the counter (masked to 22 bits) and re-anchors the line base",
            "", "0x00", "SystemControlUnit.Surface.cs HeldAt/HasReadNet (video counter high, #341); Video.cs WriteVideoCounter"),
        new(0xFF8207, 0xFF8207, "Video address counter middle (STE)", 8, "shifter [175]", "shifter", "read/write",
            "running video address A15-A8; a write replaces that byte and re-anchors the line base",
            "", "0x00", "SystemControlUnit.Surface.cs HeldAt/HasReadNet"),
        new(0xFF8209, 0xFF8209, "Video address counter low (STE)", 8, "shifter [175]", "shifter", "read/write",
            "running video address A7-A0; a write replaces that byte and re-anchors the line base",
            "", "0x00", "SystemControlUnit.Surface.cs HeldAt/HasReadNet"),
        new(0xFF820A, 0xFF820A, "Video sync mode", 8, "shifter [175]", "shifter", "read/write",
            "bit 1 FREQ (0 = 60 Hz, 1 = 50 Hz; takes effect one CPU clock after the write); bit 0 stored (genlock, ignored); bits 2-7 read high ($FC | stored)",
            "", "0x00 = 60 Hz (/RESET)", "SystemControlUnit.Raster.cs SyncLatchWrite; SystemControlUnit.Surface.cs ReadRegister"),
        new(0xFF820B, 0xFF820B, "Video void-zero byte", 8, "STE void-zero location", "shifter", "read (void)",
            "reads $00; stores ignored", "", "0x00", "SystemControlUnit.Surface.cs IsVoidZero"),
        new(0xFF820D, 0xFF820D, "Video base address low (STE)", 8, "shifter [175]", "shifter", "read/write",
            "bits 7-1: A9-A2 of the video base (word aligned); reset to 0 by a write to $FF8201 or $FF8203",
            "", "0x00", "SystemControlUnit.Surface.cs WriteRegister/HasReadNet (RVIDBHL, #341)"),
        new(0xFF820F, 0xFF820F, "Video line width", 8, "STE shifter [175]", "shifter", "read/write",
            "count of extra words skipped per line: line stride = normal fetch width + 2 x value bytes (#390)",
            "", "0x00", "SystemControlUnit.Raster.cs LineWidthBytes; SystemControlUnit.Surface.cs HasReadNet (RLOCH)"),
        new(0xFF8240, 0xFF825E, "Palette registers (16 words)", 16, "shifter palette [175]", "shifter", "read/write",
            "16 words, index = (address - $FF8240)/2; each word ST $0RGB (R bits 8-10, G 4-6, B 0-2) stored masked to 12 bits ($0FFF); the paint is the Shifter's rotation (each nibble rotate left one) as the STE 12-bit word (R bits 8-11, G 4-7, B 0-3); applies from the next emitted pixel; a byte write duplicates to both halves first",
            "", "0x0000 (cleared at /RESET)", "src/TheST.Machine/Chips/Video.cs RegisterPalette/Rotate; design/video.md section 4"),
        new(0xFF8260, 0xFF8260, "Video resolution mode", 8, "shifter + GSTMCU timing latch", "shifter", "read/write",
            "bits 1-0: 00 = 320x200 16 colours (4 planes, low), 01 = 640x200 4 colours (2 planes, medium), 10 = 640x400 2 colours (1 plane, mono), 11 = stopped; one write reaches both the SCU timing latch (mde1/mde0) and the Shifter plane latch (shmode); read-back masked to bits 0-1",
            "", "0x00 in the SCU timing latch; the Shifter plane latch survives a warm reset at 2", "SystemControlUnit.Surface.cs WriteRegister/TimingLatchWrite; Video.cs RegisterShifter (index 0x20)"),
        new(0xFF8261, 0xFF8261, "Video plane mode (Shifter only)", 8, "shifter plane latch", "shifter", "read/write",
            "bits 1-0: plane mode latched by the Shifter alone (lets the two chips disagree); read-back masked to bits 0-1",
            "", "0x02 (Shifter has no reset pin; survives /RESET)", "Video.cs RegisterShifter (index 0x21); design/beam-raster.md section 1"),
        new(0xFF8262, 0xFF8263, "Video void-zero bytes", 8, "STE void-zero locations", "shifter", "read (void)",
            "reads $00; stores ignored", "", "0x00", "SystemControlUnit.Surface.cs IsVoidZero (#387)"),
        new(0xFF8264, 0xFF8264, "Horizontal scroll (raw cell)", 8, "shifter scroll latch", "shifter", "read/write",
            "bits 3-0: HSCROLL (value & 0x0F), shared with $FF8265; $FF8264's own cell reads back raw",
            "", "0x00", "Video.cs RegisterShifter (index 0x24); design/video.md section 4"),
        new(0xFF8265, 0xFF8265, "Horizontal scroll (effective)", 8, "shifter scroll latch", "shifter", "read/write",
            "bits 3-0: effective HSCROLL (value & 0x0F), shared with $FF8264; a write also asks the SCU for the prefetch group; read-back returns the effective masked value",
            "", "0x00", "Video.cs RegisterShifter (index 0x25); design/video.md section 4 (#389)"),
        new(0xFF8266, 0xFF827F, "Video void-zero range (STE)", 8, "STE void-zero locations", "shifter", "read (void)",
            "reads $00; stores ignored (no separate STE shadow palette registers in the model: the 12-bit palette is the $FF8240-$FF825E latches)",
            "", "0x00", "SystemControlUnit.Surface.cs IsVoidZero (#387)"),

        // ---- PSG YM2149 --------------------------------------------------------------------------
        new(0xFF8800, 0xFF8800, "PSG register select", 8, "YM2149 [175]", "PSG", "read/write",
            "value = register index $00-$0F (see the PSG register table); values $10-$FF are stored but no register answers; odd bytes $FF8801/$FF8803 are void aliases (read $FF, store ignored); the pair repeats every 4 bytes across $FF8800-$FF88FF; a read answers the read latch (last data write or selected register), not the select",
            "", "0x00 select", "src/TheST.Machine/Chips/Sound.cs; design/sound-path.md section 3.1-3.4"),
        new(0xFF8802, 0xFF8802, "PSG data", 8, "YM2149 [175]", "PSG", "read/write",
            "write changes the selected register ($00-$0F; ignored above $0F); read floats $FF (a read at $FF8800 answers the latch instead)",
            "", "0x00 (all registers except R14 = $FF)", "Sound.cs; design/sound-path.md section 3.4"),
        new(0xFF8801, 0xFF8803, "PSG void alias bytes", 8, "YM2149 odd byte alias", "PSG", "read (void)",
            "reads $FF; stores ignored", "", "", "SystemControlUnit.cs AccessIo PSG page (#370)"),

        // ---- MFD / DMA controller (U300) and the GSTMCU's DMA counter -----------------------------
        new(0xFF8604, 0xFF8605, "MFD/DMA data / sector count", 16, "DMA [149]", "FDC/DMA", "read/write",
            "word access only (byte access bus-errors); mode bit 4 = 0: device window reaching the FDC register named by mode bits CA2:CA1 (bit 1 = FDC A0, bit 2 = FDC A1), or the empty ACSI port when mode bit 3 (HDC) = 1; mode bit 4 = 1: 8-bit sector count (write loads it, read returns the last window value), decremented once per 512 bytes and stopping the transfer at zero",
            "", "0x0000", "src/TheST.Machine/Chips/Disk.cs Register/RegisterZero; design/disk-path.md section 4"),
        new(0xFF8606, 0xFF8607, "MFD/DMA control / status", 16, "DMA [149]", "FDC/DMA", "read/write",
            "write: mode word (bit 1 CA1 = FDC A0, bit 2 CA2 = FDC A1, bit 3 HDC 1 = ACSI port / 0 = FDC, bit 4 $FF8604 is sector count, bit 7 gate DRQ to FDC, bit 8 direction 1 = memory to device; toggling bit 8 resets FIFOs and count); read: status word (bit 0 no error, bit 1 count not zero, bit 2 data request, bits 3-15 last device-window value)",
            "", "0x0000", "Disk.cs RegisterOne/Status; design/disk-path.md section 4"),
        new(0xFF8600, 0xFF860F, "MFD/DMA page (A1 aliases)", 8, "DMA [149]", "FDC/DMA", "read/write",
            "only A1 decodes: offsets with A1 = 0 alias $FF8604 ($FF8600/$FF8608/$FF860C), A1 = 1 alias $FF8606 ($FF8602/$FF860A/$FF860E); $FF8609/0B/0D are the GSTMCU DMA address counter; word access only",
            "", "", "SystemControlUnit.cs AccessIo ($FF8604-$FF860E); Disk.cs Register"),
        new(0xFF8609, 0xFF8609, "MFD/DMA address counter high", 8, "DMA [149]", "FDC/DMA", "read/write",
            "24-bit DMA pointer byte A23-A16; software writes low to mid to high; only 22 bits reach the DRAM decode (value & 0x3FFFFE)",
            "", "0x000000", "SystemControlUnit.cs Counter; design/system-control-unit.md section 14"),
        new(0xFF860B, 0xFF860B, "MFD/DMA address counter middle", 8, "DMA [149]", "FDC/DMA", "read/write",
            "24-bit DMA pointer byte A15-A8", "", "0x00", "SystemControlUnit.cs Counter"),
        new(0xFF860D, 0xFF860D, "MFD/DMA address counter low", 8, "DMA [149]", "FDC/DMA", "read/write",
            "24-bit DMA pointer byte A7-A0 (bit 0 not stored: & 0x3FFFFE)", "", "0x00", "SystemControlUnit.cs Counter"),

        // ---- MFP 68901 (odd addresses; even byte access faults) ----------------------------------
        new(0xFFFA00, 0xFFFA3F, "MFP 68901 registers", 8, "MFP [175]", "MFP", "read/write",
            "every register sits at an odd address (A1-A5 on RS1-RS5); an even-address byte access bus-errors; a word cycle at the even base reaches the odd register with the high byte floating $FF; $FFFA30-$FFFA3F mirrors $FFFA00-$FFFA0F (model alias)",
            "", "whole register file cleared by /RESET", "src/TheST.Machine/Chips/TimersAndEvents.cs Register; SystemControlUnit.cs AccessIo ($FFFA00 window)"),
        new(0xFFFA01, 0xFFFA01, "MFP GPIP", 8, "MFP [175]", "MFP", "read/write", "see MFP register table", "", "0x00 latch", "TimersAndEvents.cs Register (0x01)"),
        new(0xFFFA03, 0xFFFA03, "MFP AER", 8, "MFP [175]", "MFP", "read/write", "see MFP register table", "", "0x00", "TimersAndEvents.cs Register (0x03)"),
        new(0xFFFA05, 0xFFFA05, "MFP DDR", 8, "MFP [175]", "MFP", "read/write", "see MFP register table", "", "0x00", "TimersAndEvents.cs Register (0x05)"),
        new(0xFFFA07, 0xFFFA07, "MFP IERA", 8, "MFP [175]", "MFP", "read/write", "interrupt enable sources 8-15 (bit n = source n+8); writing 0 clears that pending bit; enabling a source subscribes its vector (default slot $100+4n)", "", "0x00", "TimersAndEvents.cs Register (0x07)"),
        new(0xFFFA09, 0xFFFA09, "MFP IERB", 8, "MFP [175]", "MFP", "read/write", "interrupt enable sources 0-7 (bit n = source n); writing 0 clears that pending bit; enabling a source subscribes its vector (default slot $100+4n)", "", "0x00", "TimersAndEvents.cs Register (0x09)"),
        new(0xFFFA0B, 0xFFFA0B, "MFP IPRA", 8, "MFP [175]", "MFP", "read/write", "interrupt pending sources 8-15; write value = old AND written", "", "0x00", "TimersAndEvents.cs Register (0x0B)"),
        new(0xFFFA0D, 0xFFFA0D, "MFP IPRB", 8, "MFP [175]", "MFP", "read/write", "interrupt pending sources 0-7; write value = old AND written", "", "0x00", "TimersAndEvents.cs Register (0x0D)"),
        new(0xFFFA0F, 0xFFFA0F, "MFP ISRA", 8, "MFP [175]", "MFP", "read/write", "in-service sources 8-15; write value = old AND written (write 0 acknowledges)", "", "0x00", "TimersAndEvents.cs Register (0x0F)"),
        new(0xFFFA11, 0xFFFA11, "MFP ISRB", 8, "MFP [175]", "MFP", "read/write", "in-service sources 0-7; write value = old AND written (write 0 acknowledges)", "", "0x00", "TimersAndEvents.cs Register (0x11)"),
        new(0xFFFA13, 0xFFFA13, "MFP IMRA", 8, "MFP [175]", "MFP", "read/write", "interrupt mask A sources 8-15; second enable (IRQ = pending AND IER AND IMR)", "", "0x00", "TimersAndEvents.cs Register (0x13)"),
        new(0xFFFA15, 0xFFFA15, "MFP IMRB", 8, "MFP [175]", "MFP", "read/write", "interrupt mask B sources 0-7; second enable (IRQ = pending AND IER AND IMR)", "", "0x00", "TimersAndEvents.cs Register (0x15)"),
        new(0xFFFA17, 0xFFFA17, "MFP VR", 8, "MFP [175]", "MFP", "read/write", "vector base bits 7-4 (default $40 in EmuTOS mfp_init; vector = base + selected source), bit 3 S = software EOI mode (clearing S clears in-service)", "", "0x00", "TimersAndEvents.cs Register (0x17)/TryVector; bios/mfp.c"),
        new(0xFFFA19, 0xFFFA19, "MFP TACR", 8, "MFP [175]", "MFP", "read/write", "Timer A control bits 3-0 (0 stopped, 1 /4, 2 /10, 3 /16, 4 /50, 5 /64, 6 /100, 7 /200, 8 event count, 9-15 delay on low three bits)", "", "0x00", "TimersAndEvents.cs Register (0x19)"),
        new(0xFFFA1B, 0xFFFA1B, "MFP TBCR", 8, "MFP [175]", "MFP", "read/write", "Timer B control bits 3-0, same encoding as TACR", "", "0x00", "TimersAndEvents.cs Register (0x1B)"),
        new(0xFFFA1D, 0xFFFA1D, "MFP TCDCR", 8, "MFP [175]", "MFP", "read/write", "bits 6-4 Timer C prescaler, bits 2-0 Timer D prescaler (0 stopped, 1 /4, 2 /10, 3 /16, 4 /50, 5 /64, 6 /100, 7 /200)", "", "0x00", "TimersAndEvents.cs Register (0x1D)"),
        new(0xFFFA1F, 0xFFFA1F, "MFP TADR", 8, "MFP [175]", "MFP", "read/write", "Timer A reload/counter (0 = 256); write while running is armed until the next expiry", "", "0x00", "TimersAndEvents.cs Register (0x1F)"),
        new(0xFFFA21, 0xFFFA21, "MFP TBDR", 8, "MFP [175]", "MFP", "read/write", "Timer B reload/counter (0 = 256)", "", "0x00", "TimersAndEvents.cs Register (0x21)"),
        new(0xFFFA23, 0xFFFA23, "MFP TCDR", 8, "MFP [175]", "MFP", "read/write", "Timer C reload/counter (0 = 256)", "", "0x00", "TimersAndEvents.cs Register (0x23)"),
        new(0xFFFA25, 0xFFFA25, "MFP TDDR", 8, "MFP [175]", "MFP", "read/write", "Timer D reload/counter (0 = 256)", "", "0x00", "TimersAndEvents.cs Register (0x25)"),
        new(0xFFFA27, 0xFFFA27, "MFP SCR", 8, "MFP [175]", "MFP", "read/write", "USART synchronous character register (stub)", "", "0x00", "TimersAndEvents.cs Register (0x27)"),
        new(0xFFFA29, 0xFFFA29, "MFP UCR", 8, "MFP [175]", "MFP", "read/write", "USART control register (stub)", "", "0x00", "TimersAndEvents.cs Register (0x29)"),
        new(0xFFFA2B, 0xFFFA2B, "MFP RSR", 8, "MFP [175]", "MFP", "read/write", "USART receive status register (stub)", "", "0x00", "TimersAndEvents.cs Register"),
        new(0xFFFA2D, 0xFFFA2D, "MFP TSR", 8, "MFP [175]", "MFP", "read/write", "USART transmit status register (stub)", "", "0x00", "TimersAndEvents.cs Register"),
        new(0xFFFA2F, 0xFFFA2F, "MFP UDR", 8, "MFP [175]", "MFP", "read/write", "USART data register (stub: accepted and discarded)", "", "0x00", "TimersAndEvents.cs Register (0x2F)"),

        // ---- Blitter (U101) ----------------------------------------------------------------------
        new(0xFF8A00, 0xFF8A1E, "Blitter halftone RAM (16 words)", 16, "blitter [165]", "blitter", "read/write", "16 words, 256 bits, dual-ported (a mid-blit write changes the pattern in use)", "", "0x0000", "src/TheST.Machine/Chips/Blitter.cs; design/blitter.md section 2"),
        new(0xFF8A20, 0xFF8A20, "Blitter source X increment", 16, "blitter [165]", "blitter", "read/write", "15-bit sign-extended at use; bit 0 forced 0 (& 0xFFFE)", "", "0x0000", "Blitter.cs Register (0x20)"),
        new(0xFF8A22, 0xFF8A22, "Blitter source Y increment", 16, "blitter [165]", "blitter", "read/write", "15-bit sign-extended at use; bit 0 forced 0", "", "0x0000", "Blitter.cs Register (0x22)"),
        new(0xFF8A24, 0xFF8A24, "Blitter source address", 16, "blitter [165]", "blitter", "read/write", "low 16 bits of the source address register (bit 0 forced 0); read mid-blit answers the current pointer", "", "0x0000", "Blitter.cs Register (0x24)"),
        new(0xFF8A28, 0xFF8A28, "Blitter end mask 1", 16, "blitter [165]", "blitter", "read/write", "first line end mask", "", "0xFFFF", "Blitter.cs"),
        new(0xFF8A2A, 0xFF8A2A, "Blitter end mask 2", 16, "blitter [165]", "blitter", "read/write", "second line end mask", "", "0xFFFF", "Blitter.cs"),
        new(0xFF8A2C, 0xFF8A2C, "Blitter end mask 3", 16, "blitter [165]", "blitter", "read/write", "third line end mask", "", "0xFFFF", "Blitter.cs"),
        new(0xFF8A2E, 0xFF8A2E, "Blitter destination X increment", 16, "blitter [165]", "blitter", "read/write", "15-bit sign-extended at use; bit 0 forced 0", "", "0x0000", "Blitter.cs Register (0x2E)"),
        new(0xFF8A30, 0xFF8A30, "Blitter destination Y increment", 16, "blitter [165]", "blitter", "read/write", "15-bit sign-extended at use; bit 0 forced 0", "", "0x0000", "Blitter.cs Register (0x30)"),
        new(0xFF8A32, 0xFF8A32, "Blitter destination address", 16, "blitter [165]", "blitter", "read/write", "low 16 bits of the destination address register (bit 0 forced 0)", "", "0x0000", "Blitter.cs Register (0x32)"),
        new(0xFF8A36, 0xFF8A36, "Blitter words per line (X COUNT)", 16, "blitter [165]", "blitter", "read/write", "the counter itself: a read answers what is left", "", "0x0000", "Blitter.cs Register (0x36)"),
        new(0xFF8A38, 0xFF8A38, "Blitter lines per block (Y COUNT)", 16, "blitter [165]", "blitter", "read/write", "the counter itself", "", "0x0000", "Blitter.cs Register (0x38)"),
        new(0xFF8A3A, 0xFF8A3A, "Blitter halftone op (HOP)", 8, "blitter [165]", "blitter", "read/write", "byte field, bits 1-0: halftone operation", "", "0x00", "Blitter.cs; design/blitter.md section 2"),
        new(0xFF8A3B, 0xFF8A3B, "Blitter logic op (LOP)", 8, "blitter [165]", "blitter", "read/write", "byte field, bits 3-0: logic operation", "", "0x00", "Blitter.cs"),
        new(0xFF8A3C, 0xFF8A3C, "Blitter control (BUSY/HOG/SMUDGE/line)", 8, "blitter [165]", "blitter", "read/write", "bit 7 BUSY (1 = run/resume), bit 6 HOG, bit 5 SMUDGE, bits 3-0 line number; read returns the live byte (including the line number)", "", "0x00", "Blitter.cs; design/blitter.md section 2"),
        new(0xFF8A3D, 0xFF8A3D, "Blitter control 2 (FXSR/NFSR/SKEW)", 8, "blitter [165]", "blitter", "read/write", "bit 7 FXSR, bit 6 NFSR, bits 3-0 SKEW", "", "0x00", "Blitter.cs"),
        new(0xFF8A3E, 0xFF8A3F, "Blitter not a register", 8, "blitter last select", "blitter", "read (void)", "the die's last select answers zero; not a register", "", "0x00", "Blitter.cs"),

        // ---- STE DMA sound and microwire ---------------------------------------------------------
        new(0xFF8900, 0xFF893F, "STE DMA sound / microwire block", 8, "STE DMA [149]", "DMA sound", "read/write",
            "U401 window $FF8900-$FF893F: $FF8901 SCNTL, $FF8903/05/07 frame base, $FF8909/0B/0D counter (read only), $FF890F/11/13 frame top, $FF8920/21 SAMPMOD, $FF8922 microwire data, $FF8924 microwire mask; every other byte inside the window reads $FF and ignores stores; $FF8940-$FF89FF bus-errors",
            "SINT -> MFP source 15 (IPRA bit 7), vector 79 ($13C)", "0x00 (channel off)", "src/TheST.Machine/Chips/SystemControlUnit.Sound.cs; design/sound-path.md section 7"),
        new(0xFF8940, 0xFF89FF, "STE DMA sound outside the window", 8, "STE void fault range", "DMA sound", "none (bus fault)",
            "reads and writes bus-error (#374: EmuTOS probes $FF8941 to detect a Falcon sound chip)", "", "", "SystemControlUnit.Sound.cs; design/sound-path.md section 7"),
        new(0xFF8901, 0xFF8901, "STE DMA sound control (SCNTL)", 8, "STE DMA [149]", "DMA sound", "read/write",
            "word base $FF8900 (word read high $00 low SCNTL, byte write at the even base ignored); bit 0 enable/playing (0 = off at reset), bit 1 repeat at frame end; read-back & 0x03",
            "SINT -> MFP source 15 (IPRA bit 7), vector 79 ($13C)", "0x00", "SystemControlUnit.Sound.cs SoundControl/AccessSoundChannel"),
        new(0xFF8903, 0xFF8903, "STE DMA sound frame base high", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 5-0: A23-A18 (stored & 0x3F)", "", "0x00", "SystemControlUnit.Sound.cs StoreSoundRegisterByte"),
        new(0xFF8905, 0xFF8905, "STE DMA sound frame base middle", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 7-0: A17-A10", "", "0x00", "SystemControlUnit.Sound.cs"),
        new(0xFF8907, 0xFF8907, "STE DMA sound frame base low", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 7-1: A9-A2 (bit 0 forced 0, & 0xFE)", "", "0x00", "SystemControlUnit.Sound.cs"),
        new(0xFF8909, 0xFF8909, "STE DMA sound counter high", 8, "STE DMA [149]", "DMA sound", "read", "read only: running sound address A23-A16 while playing, the frame base while stopped", "", "base", "SystemControlUnit.Sound.cs ReadSoundRegisterByte/SoundCountValue"),
        new(0xFF890B, 0xFF890B, "STE DMA sound counter middle", 8, "STE DMA [149]", "DMA sound", "read", "read only: running sound address A15-A8", "", "base", "SystemControlUnit.Sound.cs"),
        new(0xFF890D, 0xFF890D, "STE DMA sound counter low", 8, "STE DMA [149]", "DMA sound", "read", "read only: running sound address A7-A0", "", "base", "SystemControlUnit.Sound.cs"),
        new(0xFF890F, 0xFF890F, "STE DMA sound frame top high", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 5-0: A23-A18 (stored & 0x3F)", "", "0x00", "SystemControlUnit.Sound.cs"),
        new(0xFF8911, 0xFF8911, "STE DMA sound frame top middle", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 7-0: A17-A10", "", "0x00", "SystemControlUnit.Sound.cs"),
        new(0xFF8913, 0xFF8913, "STE DMA sound frame top low", 8, "STE DMA [149]", "DMA sound", "read/write", "bits 7-1: A9-A2 (bit 0 forced 0)", "", "0x00", "SystemControlUnit.Sound.cs"),
        new(0xFF8920, 0xFF8921, "SAMPMOD (sample mode)", 16, "STE DMA [149]", "DMA sound", "read/write",
            "bits 1-0: DMA sample rate (00 = 6 258 Hz, 01 = 12 517 Hz, 10 = 25 033 Hz, 11 = 50 066 Hz); bit 7: mono (1) / stereo (0); bits 2-3 do not exist (stored & 0x83); a word register on U401: a byte write duplicates to both halves (byte * 0x0101), the high byte $FF8920 reads $00",
            "", "0x00 (6 258 Hz, stereo)", "src/TheST.Machine/Chips/Sound.cs SampleMode/Rate; design/sound-path.md section 5.2 (#375)"),
        new(0xFF8922, 0xFF8922, "Microwire data", 16, "STE DMA [149]", "DMA sound", "read/write",
            "write starts a 16-bit transfer at 1 Mbit/s (ignored while a transfer runs); read-back = the shift register MSB-first (word << bits shifted, 0 at completion); the LMC1992 frame is the last 11 bits shifted out (bits 11..1 of the word with mask $0FFE; bit 0 = ENABLE stop bit)",
            "", "0x0000", "SystemControlUnit.Sound.cs; design/sound-path.md section 5.1"),
        new(0xFF8924, 0xFF8924, "Microwire mask", 16, "STE DMA [149]", "DMA sound", "read/write",
            "16-bit clock mask that rotates with the shift; a write during a transfer aborts it; read-back shows the remaining mask (software polls it for zero to wait for completion)",
            "", "0x0000", "SystemControlUnit.Sound.cs; design/sound-path.md section 5.1"),

        // ---- ACIAs (keyboard and MIDI) -----------------------------------------------------------
        new(0xFFFC00, 0xFFFC00, "IKBD ACIA control/status", 8, "ACIA [175]", "ACIA", "read/write",
            "MC6850 U201 at 7 812.5 baud (500 kHz / 64): write = control (bits 0-1 clock 00 /1, 01 /16, 10 /64, 11 master reset; bits 2-4 word select; bits 5-6 transmitter RTS/TxINT; bit 7 RxINT enable), read = status (bit 0 RDRF, 1 TDRE, 2 DCD, 3 CTS, 4 FE, 5 OVRN, 6 PE, 7 IRQ); the odd address $FFFC01 mirrors $FFFC00; word cycle uses the high byte",
            "IRQ -> MFP GPIP4 -> source 6 (IPRB bit 6), vector 70 ($118)", "0x00 control; status $02 (TDRE) after master reset", "src/TheST.Machine/Chips/Acia6850.cs; Controllers.cs; design/input-path.md section 2; bios/acia.h"),
        new(0xFFFC02, 0xFFFC02, "IKBD ACIA data", 8, "ACIA [175]", "ACIA", "read/write",
            "read = receive register (clears RDRF/OVRN); write = transmit register (TDRE returns one bit time later); $FFFC03 mirrors $FFFC02",
            "IRQ -> MFP GPIP4 -> source 6 (IPRB bit 6), vector 70 ($118)", "", "Acia6850.cs; Controllers.cs"),
        new(0xFFFC04, 0xFFFC04, "MIDI ACIA control/status", 8, "ACIA [175]", "ACIA", "read/write",
            "MC6850 U200, same part as the keyboard ACIA, 31 250 baud (500 kHz / 16, programmer's /16): write = control, read = status; $FFFC05 mirrors $FFFC04; the peer never transmits so its IRQ cannot rise",
            "IRQ wired-OR with the keyboard ACIA into MFP GPIP4 -> source 6, vector 70 ($118)", "0x00 control; status $02 after master reset", "Acia6850.cs (two instances); design/input-path.md section 2"),
        new(0xFFFC06, 0xFFFC06, "MIDI ACIA data", 8, "ACIA [175]", "ACIA", "read/write",
            "read = receive register; write = transmit register; TXD reaches nobody (no peer); $FFFC07 mirrors $FFFC06",
            "", "", "Acia6850.cs; design/input-path.md section 2"),

        // ---- Port block (joypads, pads, light pen) ----------------------------------------------
        new(0xFF9200, 0xFF9222, "Port block (joypads, pads, light pen)", 16, "port block", "Controllers", "read",
            "empty port: joypad/pad words $FF9200/$FF9202/$FF9220/$FF9222 read $FFFF, pad analog cells $FF9211/13/15/17 read $24, light pen $FF9220/$FF9222 read $0000, gap cells read $FF; stores ignored",
            "", "", "src/TheST.Machine/Chips/Controllers.cs PortBlock/PortAnswer; design/input-path.md section 8"),

        // ---- RTC (absent on the 1040STE) ---------------------------------------------------------
        new(0xFFFC21, 0xFFFC3F, "RTC (absent on the 1040STE)", 8, "RTC range (not fitted)", "RTC", "none (bus fault)",
            "no RTC chip or battery on the 1040STE: the GSTMCU decode draws RTCCS/RTCRD/RTCWR but nothing answers, so an access bus-errors; $FFFC21-$FFFC3F",
            "", "", "SystemControlUnit.cs AccessIo (D8, $FFFC21-$FFFC3F); research/schematic-evidence.md section 6")
    ];
}
