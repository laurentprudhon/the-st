namespace TheST.Machine;

/// <summary>
/// The machine's wires, numbered once in <c>design/crossings.md</c>'s catalogue order (ADR 0004: an id
/// is the machine, a name is documentation). Id 0 stays the synthetic fixture's, so a real wire can
/// never be confused with it.
/// </summary>
public static class Wires
{
    static ushort _next = 1;

    static Channel Make(string name) => new(ChannelKind.Wire, _next++, name);

    /// <summary>The CPU's bus assertion: address high, address low, control — three records, one wire.</summary>
    public static readonly Channel Bus = Make("bus");

    /// <summary>The System Control Unit's answer: the data lanes, then <c>DTACK</c>/<c>BERR</c>.</summary>
    public static readonly Channel Answer = Make("answer");

    /// <summary>One record per video group delivery — <c>DCYC</c>+<c>LOAD</c> (4 000/frame).</summary>
    public static readonly Channel Group = Make("group");

    /// <summary>The four words of a group on <c>MD0–MD15</c>: payload only, sampled, never subscribed.</summary>
    public static readonly Channel Md = Make("MD");

    /// <summary>The display window: 200 records a frame, two subscribers (Video, Timer B).</summary>
    public static readonly Channel De = Make("DE");

    /// <summary>Blanking: 313 records a frame, a level Video reads.</summary>
    public static readonly Channel Blank = Make("BLANK");

    public static readonly Channel Hsync = Make("HSYNC");
    public static readonly Channel Vsync = Make("VSYNC");

    /// <summary>One three-lane record per resolved level change: <c>max(MFP 6, VBL 4, HBL 2)</c>.</summary>
    public static readonly Channel Ipl = Make("IPL");

    /// <summary>The MFP's one line into the System Control Unit.</summary>
    public static readonly Channel Irq = Make("IRQ");

    /// <summary>The CPU's interrupt acknowledge (class 2).</summary>
    public static readonly Channel Iack = Make("IACK");

    /// <summary>
    /// <c>/RESET</c>: the wire the CPU's instruction holds for 124 clocks and that a peripheral can be
    /// woken inside (one record per edge, <c>rset2</c>/<c>rset5</c>, #92's ruling) — **two drivers, one
    /// level**: the CPU's own drive, and the reset network the host's button pulls (a part on this
    /// model's board since #239, `ResetNetwork`). The level is the OR of the two lanes; the record says
    /// which driver moved it, and the power-on pull writes none.
    /// </summary>
    public static readonly Channel Reset = Make("RESET");

    /// <summary>The vector byte a device puts on <c>D0–D7</c> at the acknowledge.</summary>
    public static readonly Channel VectorByte = Make("vector");

    public static readonly Channel ShifterSelect = Make("CS shifter");
    public static readonly Channel MfpSelect = Make("MFPCS");
    public static readonly Channel SoundSelect = Make("SNDCS");
    public static readonly Channel DiskSelect = Make("FCS");
    public static readonly Channel ControllersSelect = Make("N6850");

    /// <summary>Completions into Timers and events: <c>SINT</c>, <c>FDINT</c>/<c>DINT</c>, <c>BINT</c>.</summary>
    public static readonly Channel SoundFrameEnd = Make("SINT");

    /// <summary>
    /// The DMA sound channel's active line (<c>XSINT</c>) into the MFP's <c>GPIP7</c>: high while the
    /// channel plays, low at a frame end and while it is idle or stopped (Hatari
    /// <c>dmaSnd.c</c> <c>DmaSnd_Update_XSINT_Line</c>; <c>#758</c>). It is the line the board XORs
    /// with <c>MONOMON</c> at <c>U209D</c>, so TOS's VBL monitor check reads
    /// <c>SCNTL</c> bit 0 and inverts its answer while DMA sound is playing. It is not the 480 ns
    /// <c>SINT</c> frame-end pulse (<see cref="SoundFrameEnd"/>), which only reaches <c>TAI</c>.
    /// </summary>
    public static readonly Channel SoundActive = Make("XSINT");
    public static readonly Channel FloppyDone = Make("FDINT");
    public static readonly Channel BlitterDone = Make("BINT");

    /// <summary>
    /// The floppy controller's <c>DRQ</c> (pin 27) into the DMA controller: a level over a sector's data
    /// field — asserted on its first byte, released on its first CRC byte — never one record a byte
    /// (`design/crossings.md` §4, `design/disk-path.md` §4).
    /// </summary>
    public static readonly Channel FloppyRequest = Make("FDRQ");

    /// <summary>
    /// <c>RDY</c> (U300 pin 38, active low) into the GSTMCU: one assertion per sixteen-byte burst, 4 µs
    /// long (`research/dma-controller-implementation.md` §4.2, §7.4).
    /// </summary>
    public static readonly Channel DiskReady = Make("RDY");

    /// <summary>Sound's refill request and the System Control Unit's answer (a stub asserts neither).</summary>
    public static readonly Channel SoundRequest = Make("SREQ");
    public static readonly Channel SoundLoad = Make("SLOAD");

    // ---- the bus's grant chain (ADR 0019 §2, `design/crossings.md` §5; #163) ------------------
    // **Appended, not placed beside `Bus` where the catalogue lists them.** An id is the machine
    // (ADR 0004) and the digest folds it: declaring a channel in the middle of this file renumbers
    // every channel after it, so every golden in the repo moves for a change that is not a
    // behaviour. The catalogue's order stays documentation; the fold's stability is not negotiable.

    /// <summary>
    /// `BR` (the CPU's pad 10, `U400.29`, `U101.30`) — the request, **wired-OR from two drivers**:
    /// the System Control Unit on `RDY`'s behalf and the Blitter. A level, so two drivers pull one
    /// value; who pulled it is <see cref="BusGrant"/>'s per-driver table, not a second copy here.
    /// </summary>
    public static readonly Channel Br = Make("BR");

    /// <summary>
    /// `BG` — the CPU's grant, point to point on the first segment (`XCPUBG`, CPU → `U101.BGI` 28).
    /// The second segment (`XBLTBG`, `U101.BGO` 37 → `U400.BGI` 28) is the relay's own output pad and
    /// carries **no record**: the relay is combinational and adds no wake (`crossings.md` §5).
    /// </summary>
    public static readonly Channel Bg = Make("BG");

    /// <summary>
    /// `BGACK` (the CPU's pad 12, `U101.29`, `U400.26`) — the new master's acknowledge, **wired-OR
    /// from two drivers**, passed through the relay's `BGKI` 40 pad. Two masters acknowledging at one
    /// instant is a reported conflict (ADR 0007), never an arbitration; the conflict rides bit 15 of
    /// the record's value so the trace names it.
    /// </summary>
    public static readonly Channel Bgack = Make("BGACK");
}
