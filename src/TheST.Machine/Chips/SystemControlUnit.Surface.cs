// ============================================================================================
// SystemControlUnit.Surface.cs — the chip's edge: the pads outside, and the register block as the
// two nets it is (design/system-control-unit.md §8, study §3.5, #133).
//
// PADS. §8's crossing list is the surface, one member per signal, and its "never" list is the
// boundary: the slot decisions, the owner equation, the 8-phase counter, the DRAM address latch,
// the refresh counter, the fetch buffer's occupancy, the per-word fetch addresses and the counters'
// progress have no pad here, because none of them ever leaves the package. A member named for one of
// those is the layer leak this file exists to prevent.
//
// A pad is a *level* the engine's wires carry, never a view of the chip's insides — so a reader of
// `Pads` reads the same records the machine's other chips do. A strobe is the one exception and it
// is stated in the member: a record is a pulse, and what the ring still holds afterwards is not the
// pin's state (ADR 0008 §6).
//
// REGISTERS. The state is `RLC` cells read through `SAB` sense bits — 21 latches, 87 read cells, two
// port pairs per bit — and every software-visible register has a *write* net and a *read* net drawn
// separately: `WVIDBHB` beside `RVIDBHB`, `WCONFIGB` beside `RCONFIGB`, `WSFB*`/`RSFB*` (sheets 3, 4,
// 12, 15). A register therefore answers a load because the design gives it a read net, never because
// a model chose to mirror it — which is the whole of the ticket's first block, and the answer to the
// study's §7 q9 (`$FF8001` is `RCONFIG`/`WCONFIG`, not a mirror).
//
// The byte store stays: the two ports are a slot's *timing*, which the chip already owns, and the
// array is the *state*. A two-port register-bank type was offered and refused by the owner
// (2026-11-29), and this file is the decision's single home.
//
// TWO LAYERS (#340). This file is layer 1 only: the chip's register contract (the nets and the
// state). It answers a byte and cannot see a bus cycle's size or lane, nor whether layer 2 — the
// bus decode in `SystemControlUnit.cs` (`AccessIo`/`AccessShifterOrDma`) — routes an address here
// at all. Every `R…`/`W…` net added in this file must also be routed in layer 2; a register
// present only here answers the idle image on the bus while `check-scu-registers` stays green
// (exactly how `$FF8207`/`$FF8209` hid: read nets here, no switch cases there). The bus-cycle
// mapping, the lane law and the oracle backing live in `SystemControlUnit.cs`'s bus-section
// comment and `design/system-control-unit.md` §18; `check-io-widths` grades the bus path through
// `Machine`, while `check-scu-registers` grades this contract alone. Add both.
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    // ---- the register block -----------------------------------------------------------------
    // $FF8000-$FF9FFF, byte indexed. The decode hands the block an address inside that window and
    // nothing above it; the two scalars ($FF8001's config and the overlay flag) are the only state
    // the block keeps outside the array.

    /// <summary>
    /// The idle image: what a load of an address the design gives no read net leaves on the bus. It
    /// is the floating data lanes, not a register's value — nothing drives them, and 0xFF is what the
    /// machine reads everywhere else that has no device.
    /// #350 decision 2 (2026-12-15): this ONE global `$FF` image stands for every hole, including
    /// Hatari STE's `IoMem_VoidRead_00` video holes (`$FF820B`, `$FF8262–63`, `$FF8266–7F`) where
    /// Hatari answers `$00` (`ioMem.c:896–908`, `ioMemTabSTE.c:98,121,124`). The oracles disagree:
    /// Hatari's general void handler is `$FF` (`ioMem.c:876–888`), Steem defaults `$FFFF`
    /// (`ior.cpp:51–60`), and Steem's STE unused video ranges mix `$00`/`$FE`. The drawings give
    /// those addresses no read net, so the real floating value is unrecorded; the owner kept the
    /// single declared law rather than carving special holes. Named divergence D3
    /// (`io-widths-divergences.tsv`), not a probe. Separately, `$FF8262`/`$FF8263` are the
    /// Shifter register array's latches (partition-audit: `$FF8263` uncertain), also D3 where
    /// Hatari STE voids them.
    /// </summary>
    public const byte NoReadImage = 0xFF;

    /// <summary>
    /// The STE's void-zero video locations: `$FF820B`, `$FF8262/$FF8263` and `$FF8266–$FF827F`.
    /// Both oracles answer `$00` and drop stores there — Hatari STE `IoMem_VoidRead_00` /
    /// `IoMem_VoidWrite` (`ioMemTabSTE.c:98,121,124`; `ioMem.c:896–908`), Steem's STE unused video
    /// ranges (`ior.cpp:105–130,140–160`, no `shifter_reg` latch for `$FF8262/63`). They are not
    /// read nets (the 19-entry census must not move), so the law lives in `ReadRegister` /
    /// `WriteRegister` beside `HasReadNet` and is shared by the bus path and layer-1 tests (#387).
    /// The even holes `$FF8200/02/04/06/08/0C/0E` keep the global `$FF` idle image.
    /// </summary>
    public static bool IsVoidZero(uint address) =>
        address == 0xFF820B
        || address is >= 0xFF8262 and <= 0xFF8263
        || address is >= 0xFF8266 and <= 0xFF827F;

    /// <summary>
    /// The block's **read** nets, by the names study §3.5 reads off the drawings. Every one of these
    /// has an `R…` twin on a sheet; every other address in the window has none, and a load of it must
    /// leave the idle image. The list is this file's `NoRead` set, written as its complement.
    ///
    /// <para>
    /// The STE's video base is `$FF8201`/`$FF8203`/`$FF820D` (high/middle/low, A23–A0), and its
    /// video counter is `$FF8205`/`$FF8207`/`$FF8209` (high/middle/low; all three read the running
    /// address and are writable on the STE). `HeldAt` answers the counter at all three counter
    /// addresses: at those addresses the state *is* the counter. This is the STE map both oracles
    /// and EmuTOS use, corrected in #341 (the earlier model had `$FF8205` as base low and `$FF820D`
    /// as a line-offset latch).
    /// </para>
    /// </summary>
    public static bool HasReadNet(uint address) => address switch
    {
        0xFF8001 => true,   // RCONFIG    — the MMU's bank sizes and address mapping (sheet 3)
        0xFF8201 => true,   // RVIDBHB    — video base, high byte (sheet 4)
        0xFF8203 => true,   // RVIDBHM    — video base, middle byte (sheet 12)
        0xFF8205 => true,   // video counter, high byte (STE; sheet 15 / #341)
        0xFF8207 => true,   // video counter, middle byte (sheet 15)
        0xFF8209 => true,   // video counter, low byte (sheet 15)
        0xFF820A => true,   // SYNCSEL    — the sync selector's stored bit (sheet 29, study §5.6)
        0xFF820D => true,   // RVIDBHL    — video base, low byte (STE; sheet 15 / #341)
        0xFF820F => true,   // RLOCH      — line width, high byte (sheet 15)

        // the sound channel's own block (the April 1988 memo's map, #135): `SCNTL`, the frame's
        // base and top — all R/W — and the counter's read-only triple, which answers the running
        // address rather than a latch
        0xFF8901 => true,   // SCNTL      — sound control: bit 0 playing, bit 1 repeat
        0xFF8903 => true,   // frame base, high byte
        0xFF8905 => true,   // frame base, middle byte
        0xFF8907 => true,   // frame base, low byte
        0xFF8909 => true,   // the counter, high byte (no write net)
        0xFF890B => true,   // the counter, middle byte (no write net)
        0xFF890D => true,   // the counter, low byte (no write net)
        0xFF890F => true,   // frame top, high byte
        0xFF8911 => true,   // frame top, middle byte
        0xFF8913 => true,   // frame top, low byte
        _ => false,
    };

    /// <summary>
    /// The block's **write** nets. On the STE the video counter triple `$FF8205/07/09` is writable
    /// (both oracles and EmuTOS agree; #341), while the sound counter triple `$FF8909/0B/0D` is the
    /// read-only one — the April 1988 memo marks it "read only" because it answers the running sound
    /// address (#135), and a store there changes nothing. The base's high/middle writes also reset
    /// the base-low register `$FF820D` on STE (Hatari `Video_ScreenBase_WriteByte`; #341).
    ///
    /// <para>
    /// Every other address the decode accepts is latched, whether or not the design draws a write net
    /// for that combination: the array *is* the decode's cell bank, and a store the decoder reaches
    /// with no register behind it latches into a cell nothing reads back. That is the same
    /// asymmetry — no write net drawn, no read net either — seen from the other side.
    /// </para>
    /// </summary>
    public static bool HasWriteNet(uint address) => address is not (
        0xFF8909 or 0xFF890B or 0xFF890D);                 // the sound counter's read-only triple

    /// <summary>
    /// The byte the block holds at an address, whatever the nets say. The state, for a reader who
    /// needs to tell "the store did not latch it" from "the store latched it and nothing reads it" —
    /// the witness's register fold is this over the whole array.
    /// </summary>
    public byte HeldAt(uint address) => address switch
    {
        0xFF8001 => _memConfig,

        // the counter triple has no cell in the array: what the block holds at those three addresses
        // is the video counter's own bytes, high/middle/low on the STE (#341). #391: all three are
        // the same snapshot at the chip's clock (VideoAddressAt(Clock)).
        0xFF8205 => (byte)((VideoAddressAt(Clock) >> 16) & 0xFF),
        0xFF8207 => (byte)((VideoAddressAt(Clock) >> 8) & 0xFF),
        0xFF8209 => (byte)(VideoAddressAt(Clock) & 0xFF),

        // the sound counter's triple is the same shape one page along: "the current value of the
        // sound address counter" (the memo), so the state at those addresses *is* the counter
        0xFF8909 => (byte)((_soundAddress >> 16) & 0xFF),
        0xFF890B => (byte)((_soundAddress >> 8) & 0xFF),
        0xFF890D => (byte)(_soundAddress & 0xFF),

        _ => _regs[address - 0xFF8000],
    };

    /// <summary>
    /// A load's answer: the register's byte when the design gives the address a read net, and the
    /// idle image when it does not. This is the one place the decision lives — a block that answered
    /// `_regs[i]` for everything would pass every digest and prove nothing (the wiring's defect, and
    /// the reason `check-scu-registers` exists).
    /// </summary>
    public byte ReadRegister(uint address) =>
        IsVoidZero(address) ? (byte)0x00
        : address == 0xFF820A ? (byte)(0xFC | HeldAt(address))
        : HasReadNet(address) ? HeldAt(address)
        : NoReadImage;

    /// <summary>
    /// A store's effect. `RCONFIG` keeps four bits — the design decodes the bank-size field and no
    /// more (sheet 3, study §5.5) — and the sync selector's first store releases the overlay at
    /// address zero, which is why the flag is written here rather than in the caller. The store's own
    /// <paramref name="instant"/> is kept for the sync selector: an asserting `/RESET` clears the cell
    /// only if no store came after it (#101) — a caller outside the simulation passes the instant it
    /// means, because the chip's clock is its last wake's, not the host's.
    /// </summary>
    public void WriteRegister(uint address, byte value, long instant)
    {
        if (IsVoidZero(address))
        {
            return;   // STE void-zero location: the store is dropped, no state (#387)
        }

        if (address == 0xFF8001)
        {
            _memConfig = (byte)(value & 0x0F);
            return;
        }

        // The STE video counter is writable: a store replaces the addressed byte of the counter at
        // this instant, masked to 22 bits and re-anchoring the line base (#391; Hatari
        // Video_ScreenCounter_WriteByte, Steem mmu.cpp:760-775; EmuTOS / Steem agree #341).
        if (address is 0xFF8205 or 0xFF8207 or 0xFF8209)
        {
            int shift = address == 0xFF8205 ? 16 : address == 0xFF8207 ? 8 : 0;
            WriteVideoCounter(shift, value, instant);
            return;
        }

        if (address is 0xFF8201 or 0xFF8203)
        {
            // On STE, writing the base's high or middle byte resets base-low `$FF820D` to zero
            // (Hatari `Video_ScreenBase_WriteByte`; #341). #388: the high byte keeps six bits on
            // a <= 4 MiB machine (Hatari `DMA_MaskAddressHigh()` `$3F`, m68000.c:958–975; Steem
            // iow.cpp:955–980); the middle byte stays full.
            _regs[address - 0xFF8000] = address == 0xFF8201 ? (byte)(value & 0x3F) : value;
            _regs[0x20D] = 0;
            return;
        }

        _regs[address - 0xFF8000] = value;

        if (address == 0xFF820A)
        {
            _romAtZero = false;    // the first sync-mode store releases the overlay at address zero
            _syncStoredAt = instant;
        }
    }

    /// <summary>The store at this chip's clock — the bus path's shape.</summary>
    public void WriteRegister(uint address, byte value) => WriteRegister(address, value, Clock);

    // ---- the pads (§8's crossing list, and nothing from its "never" list) --------------------

    /// <summary>
    /// The signals `design/system-control-unit.md` §8 lists as crossing the package boundary, plus
    /// the four nets study §3.7 names behind the ones that are not obvious. Directions are the
    /// design's: an output is a level this chip drives, an input one it samples.
    /// </summary>
    public sealed class Pins
    {
        readonly SystemControlUnit _scu;

        internal Pins(SystemControlUnit scu) => _scu = scu;

        /// <summary>A level on a wire, at the chip's own clock.</summary>
        bool Level(Channel wire) => (_scu.Engine.ValueAt(wire, _scu.Clock) & 0xFFFF) != 0;

        /// <summary>The newest value a wire carries at the chip's clock.</summary>
        ushort Held(Channel wire) => (ushort)(_scu.Engine.ValueAt(wire, _scu.Clock) & 0xFFFF);

        /// <summary>
        /// A strobe: true only in the phase the chip stamped it in. A record is a pulse, and the value
        /// the wire's ring still carries afterwards is the last pulse's, not the pin's state.
        /// </summary>
        bool Strobe(Channel wire)
        {
            ValueLog log = _scu.Engine.Log(wire);
            int at = log.IndexAtOrBefore(_scu.Clock);
            return at >= 0 && log[at].Instant == _scu.Clock;
        }

        // ---- the video stream ----------------------------------------------------------------

        /// <summary>
        /// <c>DCYC</c> — the word-load strobe, one per four-word group, appended as the group's single
        /// record. `SNDEN` takes the inverted form of the same enable, which is why the blanking rule
        /// needs no second gate (sheet 21, study §5.2). The STE Shifter calls this net <c>LOAD</c>.
        /// </summary>
        public bool DCYC => Strobe(Wires.Group);

        /// <summary>
        /// `SLOAD` — the refill answer, one word per granted slot. **Driven since #135**: `SoundSlot`
        /// asserts it at the slot's +2 phase (`SoundLoadStrobe`, sheet 21's `NA3(ADDRSELB, TIME1,
        /// SNDEN)`) whenever the address path grants the sound counter a word. The *requester* is
        /// still nobody's here — `SREQ` has no driver on this machine — so on every run the boot
        /// makes, the pulse never happens; `check-sound-boundary` is where it does.
        /// </summary>
        public bool SLOAD => Strobe(Wires.SoundLoad);

        /// <summary>
        /// `SREQ` — Sound's refill request (design §5's table, the one input in the internal half that
        /// this chip answers rather than computes). A level, sampled: it names the `SADSEL` term of
        /// sheet 23's table, so the internal slot is sound's while it is high outside the window.
        /// **Its consumer is built and its driver is not**: #135's slot service fetches one word per
        /// granted slot while this stands (with `SCNTL`'s enable), and the requester, the four-word
        /// FIFO and the byte split are U401's (`research/gst-shifter-implementation.md` §3.7).
        /// </summary>
        public bool SREQ => Level(Wires.SoundRequest);

        /// <summary>The display window: a level, 200 records a frame, two subscribers (Video, Timer B).</summary>
        public bool DE => Level(Wires.De);

        /// <summary>Composite blanking: a level, 313 records a frame.</summary>
        public bool BLANK => Level(Wires.Blank);

        // ---- the interrupt request and its combiner ------------------------------------------

        /// <summary>The resolved three-lane request, <c>max(MFP 6, VBL 4, HBL 2)</c>.</summary>
        public bool IPL0 => (Held(Wires.Ipl) & 0x1) != 0;
        public bool IPL1 => (Held(Wires.Ipl) & 0x2) != 0;
        public bool IPL2 => (Held(Wires.Ipl) & 0x4) != 0;

        /// <summary>The MFP's single line in — the combiner's level-6 input (sheet 28).</summary>
        public bool MFPINT => Level(Wires.Irq);

        /// <summary>The vertical compare's latch: the frame's own request, level 4 here.</summary>
        public bool VINT => _scu._vbl;

        /// <summary>The horizontal compare's latch: the line's, level 2 here.</summary>
        public bool HINT => _scu._hbl;

        /// <summary>
        /// `DISKINT` — the DMA controller's interrupt, a combiner input on sheet 28. It has no driver
        /// in this machine: U300's completion reaches the MFP's `GPIP5`, not this encoder, and that
        /// line is the one `chips-silicon.md` §4.3 measures as not landable yet.
        /// </summary>
        public bool DISKINT => false;

        /// <summary>`HDINT` — the hard disk's interrupt: no ACSI device on this machine.</summary>
        public bool HDINT => false;

        /// <summary>
        /// `FDINT` — the floppy controller's completion, the crossing U300 raises. **Active low**:
        /// `Disk.Interrupt` writes 0 for asserted and 1 for released (the same convention
        /// `Wires.FloppyDone` carries), so the pad inverts. The polarity is a finding rather than a
        /// style: this pad read the raw level until #135's `check-ipl` drove the line and found it
        /// answering "not asserted" at the instant the controller asserted — nothing had ever read
        /// it, so nothing had ever seen it wrong.
        /// </summary>
        public bool FDINT => !Level(Wires.FloppyDone);

        /// <summary>
        /// `DINT` — the disk DMA's own end-of-transfer interrupt. U300 raises `RDY` and the burst is
        /// this chip's (§14); the interrupt term itself is not driven, so the pad is silent.
        /// </summary>
        public bool DINT => false;

        /// <summary>`BINT` — the Blitter's interrupt, pin 60 of the board symbol, unexplained (§3.7). No Blitter.</summary>
        public bool BINT => Level(Wires.BlitterDone);

        /// <summary>`EINT3`, `EINT5`, `EINT7` — the external interrupt pads: nothing on the 1040STE drives them.</summary>
        public bool EINT3 => false;
        public bool EINT5 => false;
        public bool EINT7 => false;

        // ---- sync and the two scroll nets ----------------------------------------------------

        /// <summary>
        /// `INTERLACE` — the field-parity output of the vertical block behind `$FF820A` bit 0, the
        /// internal/external sync selector; **not** a display mode. Tied inactive here: no ST or STE
        /// interlaces, and the study records the tie-off as right for the reason not the fate
        /// (§5.6). The selector's own byte is the block's register.
        /// </summary>
        public bool INTERLACE => false;

        /// <summary>
        /// `NOSCROLL`/`SCRSEL` (sheets 10, 29) — the STE's hard-scroll mode pair. The model keeps
        /// `$FF8260` in the Shifter's store, so this chip has no copy of the bit to sample: the pads
        /// answer false, and the split is a finding on the ticket rather than a level to invent.
        /// </summary>
        public bool NOSCROLL => false;
        public bool SCRSEL => false;

        /// <summary>
        /// `OVERLAP` (sheet 2) — the `$FF820A` overlap bit of the sync block. Recorded as a fidelity
        /// gap and not modelled: neither the reconstruction nor a vendored emulator has an overscan
        /// stretch (design §4, consequence 4).
        /// </summary>
        public bool OVERLAP => false;

        // ---- the acknowledge, the select and the relay --------------------------------------

        /// <summary><c>DTACK</c>: the answer's flip-flop (sheet 8) — a pulse in the phase it answers in.</summary>
        public bool DTACK => Strobe(Wires.Answer) && (Held(Wires.Answer) & 0x0001) != 0;

        /// <summary><c>BERR</c>: the decode's comparison chain (sheet 11) — the same pulse, the other lane.</summary>
        public bool BERR => Strobe(Wires.Answer) && (Held(Wires.Answer) & 0x0002) != 0;

        /// <summary>
        /// `CS` — the shifter's region select. The decode produces it and this chip answers the
        /// access directly; no subscriber exists, so no record carries the pad. Named, unwired.
        /// </summary>
        public bool CS => Strobe(Wires.ShifterSelect);

        /// <summary>`MFPCS` — one record per MFP access: the crossing that wakes the timer chip.</summary>
        public bool MFPCS => Strobe(Wires.MfpSelect);

        /// <summary>`SNDCS` — the sound page's select. As <see cref="CS"/>: decoded, no record.</summary>
        public bool SNDCS => Strobe(Wires.SoundSelect);

        /// <summary>`FCS` — U300's select. As <see cref="CS"/>: decoded, no record.</summary>
        public bool FCS => Strobe(Wires.DiskSelect);

        /// <summary>`N6850` — the keyboard ACIA's select. As <see cref="CS"/>: decoded, no record.</summary>
        public bool N6850 => Strobe(Wires.ControllersSelect);

        /// <summary>
        /// `JOYWE`/`JOYWL` — the two joypad write strobes of the controller port. The port's registers
        /// are the pad block's (`design/crossings.md`), and this machine's controllers answer through
        /// their own decode: the pads are silent.
        /// </summary>
        public bool JOYWE => false;
        public bool JOYWL => false;

        /// <summary>
        /// `RDY` — U300's request for one sixteen-byte burst (pin 38, **active low**): a level from
        /// the DMA controller, which is what wakes this chip to take the bus (#163). Asserted is
        /// `RDY = 0`, which is how the controller writes it, so the pad inverts the wire's level.
        /// </summary>
        public bool RDY => !Level(Wires.DiskReady);

        /// <summary>
        /// `BR` — the request out to the CPU — **driven on `RDY`'s behalf** (#163). The relay from
        /// `RDY` to `BR` is the System Control Unit's own job (`crossings.md` §5: "the relay adds no
        /// wake"): this chip is already awake when the burst's request arrives, so pulling the net
        /// costs a record and not a second resume. The pad reads this chip's own entry in the net's
        /// resolver — the driver's state, never a copy of the level.
        /// </summary>
        public bool BR => _scu._machine.Grant.Br.AssertedBy(_scu.Id);

        /// <summary>
        /// `BGI` (pin 28) — the grant **in**, relayed by `U101`'s `BGO` 37 on `XBLTBG` (#163). It is
        /// the relay's pad this chip samples, not the CPU's net: a blitter that is the master
        /// consumes the grant, so a disk burst waits for the relay rather than for the CPU.
        /// </summary>
        public bool BGI => _scu._machine.Blitter.Pads.BGO;

        /// <summary>
        /// `BGACK` (pin 26) — this chip's acknowledge, out for the whole burst and wired-OR with the
        /// Blitter's on the CPU's net (`U101.BGKI` 40 taps it on the way past). The pad reads this
        /// chip's own entry in the resolver.
        /// </summary>
        public bool BGACK => _scu._machine.Grant.Bgack.AssertedBy(_scu.Id);

        // ---- the test pair, kept as the labelled unknown §3.7 asks for ----------------------

        /// <summary>
        /// `TEST` (pin 74) and `ITESTB`: a test-mode pair whose behaviour no document in the archive
        /// states — and which the board answers anyway, since `TEST` is tied inactive on the 1040STE
        /// (§5.7). A labelled `unknown`, not a guess.
        /// </summary>
        public bool TEST => false;
        public bool ITEST => false;
    }

    /// <summary>
    /// The pads (ADR 0015 §1–§2 applied to a part without microcode). A nested type is a *place*,
    /// reached through this accessor — named <c>Pads</c> because C# will not let a member and a
    /// nested type carry one name (CS0102), and because the die calls this edge block the pads:
    /// <c>scu.Pads.DE</c>, <c>scu.Pads.DCYC</c>.
    /// </summary>
    public Pins Pads { get; }
}
