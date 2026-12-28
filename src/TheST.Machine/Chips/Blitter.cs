// ============================================================================================
// Chips/Blitter.cs — U101, the ST Blitter: **the register file, the loop and the window** (#164).
//
// WHAT IT IS. A bus master that copies words: one loop iteration per **bus access**, a sixteen-row
// truth table plus a four-way halftone merge, a 31-stage skew remainder, three end masks the *guest*
// computes, and a seven-bit window counter of its own `AS` edges. The pads and the grant relay are
// #163's and did not move: `BGI` 28 in, `BGO` 37 out, `BGACK` 29 out, `BGKI` 40 in, and the request
// on `BR` 30 wired-OR with the System Control Unit's. **Re-inventing the handshake here is the one
// way to redden `check-bus` and `check-arbitration` at once**, so this file drives the nets and
// nothing else — the CPU's own machine (ADR 0019 §4) decides every grant.
//
// WHAT IT IS NOT, and why. There is **no decode**: `$FF8A00–$FF8A3F` keeps faulting in the System
// Control Unit, because EmuTOS *finds* the blitter by that bus error and the AES then uses a
// blitter it must use (`design/blitter.md` §8). The flip is #165 and its witness is the owner's
// eyes. `Register` below is the harness's own entry point, never a path a guest can reach — the
// gap between "the chip has a register file" and "a guest can write it" is deliberate.
//
// THE ARITHMETIC, in one paragraph. A destination word costs **4 clocks when nothing is read (a
// fill), 8 when one operand is read, 12 when both are**, and an access is 4 clocks — 16 ticks of
// the 32 MHz timebase — so a word is one, two or three accesses and a 16-word line is 64, 128 or
// 192 clocks (`design/blitter.md` §4; the study's §4.2 corrected the brief's `4N + 8`, which is a
// fill's cost and half the truth of a copy). The loop suspends once per access and never computes a
// region (ADR 0019 §5).
//
// THE READ SET IS DERIVED, NOT DECLARED. The source is read iff the operation's own row of the
// table names it **and** the HOP merge needs it; the destination is read iff the operation's row
// depends on it, or the end mask is not `$FFFF`, or `NFSR` suppresses the line's last source read.
// One table, so the value and the clock cost cannot disagree — the two-truths bug the ticket's
// falsifier names.
//
// THE WINDOW IS THE CHIP'S OWN COUNTER (ADR 0019 §6; `stBlitter.sv`'s `tmoCntr`). Seven bits,
// counting **every `AS` falling edge the bus sees from the instant `BUSY` is set** — the CPU's
// accesses inside the four-clock start latency included, which is B1's 63-of-64 without a special
// case. At 64 the chip gives the bus back and waits for the counter to wrap, i.e. for the other
// master's own 64 accesses: that is the manual's "each will get 64 bus cycles while the other is
// halted", and it is why a *polling* guest resumes a shared blit and a halted one does not. `HOG`
// gates the timeout only, so the disk still pre-empts at an access boundary.
//
// THE DISCRETE BOARD IS THIS MODEL'S BOARD. The later CA4003290 revision folds the function into
// `U400`; that machine exists, this model is not it (`design/blitter.md` §1), and the sentence is
// here so the question does not return in six months.
//
// WHAT IS DELIBERATELY NOT MODELLED: no line mode (`SMUDGE` + `X COUNT = 1` is the line case), no
// mask arithmetic (the guest computes the masks, the chip merges), no priority (politeness on `BR`
// is the whole rule), and no bus-error behaviour — a faulted master cycle answers 0 and stores
// nothing, B8 stays open (`design/emulator-limitations.md`).
// ============================================================================================

namespace TheST.Machine.Chips;

/// <summary>
/// The Blitter (<c>U101</c>, <c>C101643</c>): the register file (<c>$FF8A00</c>–<c>$FF8A3D</c>,
/// 31 words, the first sixteen the halftone RAM), the operation loop at one bus access a resume,
/// the window's 64-access counter, and the interrupt pin, which *is* <c>BUSY</c> as a level.
/// </summary>
public sealed partial class Blitter : Chip, IBlitterView
{
    /// <summary>Clocks one bus access holds the bus: 4 at 8 MHz (`design/blitter.md` §4).</summary>
    public const int ClocksPerAccess = 4;

    /// <summary>Oscillator ticks of one access — 16, the bus cycle's own quantum (ADR 0019 §5).</summary>
    public const int AccessTicks = ClocksPerAccess * 4;

    /// <summary>The window: 64 counted `AS` edges (`tmoCntr`'s bit 6, ADR 0019 §6).</summary>
    public const int WindowAccesses = 64;

    /// <summary>`$FF8A00`–`$FF8A3D` is 31 word locations (`research/blitter-implementation.md` §3.3).</summary>
    public const int RegisterWords = 31;

    readonly BusGrant _grant;
    readonly SystemControlUnit _memory;
    readonly IGpipPins? _gpip;
    readonly ValueLog _commandLog;
    readonly ValueLog _busLog;

    public Blitter(Engine engine, int id, BusGrant grant, SystemControlUnit memory, IGpipPins? gpip = null)
        : base(engine, id, "Blitter")
    {
        _grant = grant;
        _memory = memory;
        _gpip = gpip;
        Pads = new Pins(this);
        _commandLog = engine.Log(Channels.BlitterCommand);
        _busLog = engine.Log(Wires.Bus);
    }

    public Pins Pads { get; }

    // =========================================================================================
    // The register file: one storage per register (`design/blitter.md` §3).
    //
    // The counts *are* the counters and the addresses *are* the address adder's register, which is
    // why a read mid-blit answers the remaining count and the current pointer, and why `BUSY` 0 → 1
    // resumes from the same word with no reload. `$FF8A3A` and `$FF8A3C` are one word each holding
    // two byte registers — the RTL's read mux puts `HOP` in bits 9–8 and `OP` in 3–0,
    // `BUSY`/`HOG`/`SMUDGE`/line in 15–8 and `FXSR`/`NFSR`/`SKEW` in 7–0 (`stBlitter.sv`, `ioOut`).
    // =========================================================================================

    /// <summary>`$FF8A00`–`$FF8A1E`: 16 words, a read port and a write port on the die, so a mid-blit write changes the pattern in use.</summary>
    readonly ushort[] _halftone = new ushort[16];

    ushort _sourceXIncrement;      // $FF8A20 — 15-bit signed at use, bit 0 not wired
    ushort _sourceYIncrement;      // $FF8A22
    uint _sourceAddress;           // $FF8A24/$26 — the adder's register (`BLTADD`), 23 bits, word addresses
    ushort _endMask1;              // $FF8A28 — a line's first write
    ushort _endMask2;              // $FF8A2A — the words between
    ushort _endMask3;              // $FF8A2C — a line's last write
    ushort _destXIncrement;        // $FF8A2E
    ushort _destYIncrement;        // $FF8A30
    uint _destAddress;             // $FF8A32/$34

    /// <summary>`$FF8A36` — the counter itself; a written `0` latches 65 536 (`design/blitter.md` §2).</summary>
    int _xCount;

    /// <summary>The reload `X COUNT` latches, compared against to find a line's first word.</summary>
    int _xStart;

    /// <summary>`$FF8A38` — the counter itself, in lines.</summary>
    int _yCount;

    byte _hop;                     // $FF8A3A bits 1–0
    byte _lop;                     // $FF8A3A bits 3–0

    /// <summary>`$FF8A3C` bits 7–4: `BUSY` 7, `HOG` 6, `SMUDGE` 5, bit 4 unwired. The live byte's low nibble is <see cref="_lineNumber"/>.</summary>
    byte _control;

    /// <summary>The halftone line number, stepped once per destination line and wrapping at 16.</summary>
    int _lineNumber;

    /// <summary>`$FF8A3D`: `FXSR` 7, `NFSR` 6, `SKEW` 0–3 (bits 5–4 have no latch).</summary>
    byte _skewByte;

    public bool Busy => (_control & 0x80) != 0;

    public bool Hog => (_control & 0x40) != 0;

    public bool Smudge => (_control & 0x20) != 0;

    public bool Fxsr => (_skewByte & 0x80) != 0;

    public bool Nfsr => (_skewByte & 0x40) != 0;

    public int Skew => _skewByte & 0x0F;

    // ---- reported, never gated ---------------------------------------------------------------

    /// <summary>Bus accesses performed — the loop's own count, one per resume.</summary>
    public long Accesses { get; private set; }

    /// <summary>Of those, the source reads (the HOP merge's need, `FXSR`'s extra one included).</summary>
    public long SourceReads { get; private set; }

    /// <summary>Of those, the destination reads (the LOP's dependence, a mask, or `NFSR`'s exchange).</summary>
    public long DestinationReads { get; private set; }

    /// <summary>Of those, the destination writes — one per word, the loop's unit.</summary>
    public long Writes { get; private set; }

    /// <summary>Transfers started (`BUSY` 0 → 1 on a transfer that still had lines to write).</summary>
    public long Transfers { get; private set; }

    /// <summary>Grants taken off `BGI` and acknowledged on `BGACK` — one per window.</summary>
    public long Grants { get; private set; }

    /// <summary>Windows given back at the counter's 64: the shared mode's turns.</summary>
    public long Yields { get; private set; }

    /// <summary>The window's counter, live (`tmoCntr`, 7 bits — ADR 0019 §6 puts it on the surface).</summary>
    public int AsEdges => _edges;

    /// <summary>When the transfer's first access happened, or −1.</summary>
    public long FirstAccessAt { get; private set; } = -1;

    /// <summary>When it last performed an access, or −1.</summary>
    public long LastAccessAt { get; private set; } = -1;

    /// <summary>When the last transfer released the bus, or −1 — the timetable's end.</summary>
    public long CompletedAt { get; private set; } = -1;

    // =========================================================================================
    // The loop's state
    // =========================================================================================

    bool _armed;                   // a transfer exists: started, possibly paused, not completed
    bool _paused;                  // `BUSY` was written 0 with the transfer in flight
    bool _requesting;              // this chip's `BR` is driven
    bool _owning;                  // this chip holds `BGACK` — it is the master
    bool _transferDone;            // the last line's last write happened; the release is owed
    long _requestAt = -1;          // when `BR` may go up (4 clocks after the start write)
    long _takeAt = -1;             // when `BGACK` goes up (4 clocks after the grant)
    long _accessAt = -1;           // the next access's instant, or the boundary after the last one

    // the window (ADR 0019 §6): 7 bits of `AS` falling edges, from the `BUSY` write to the last access
    int _edges;
    long _busSeq = long.MinValue;

    // the word in flight — it survives a release, which is why a window may fall inside a word
    bool _wordStarted;
    bool _haveSource;
    bool _haveDestination;
    bool _needSource;
    bool _needDestination;
    bool _fxsrDue;
    ushort _endMask;
    ushort _destination;
    uint _remainder;               // the 32-bit skew remainder (`skewRegs`, 31 stages and an output tap)

    /// <summary>
    /// The last word the chip put on, or took from, the data bus — the die's `dbusLatch`/`bltOut`
    /// (`stBlitter.sv`: `dbusLatch &lt;= dmaInput` at the closed cycle). It is what fills the half of the
    /// remainder a suppressed read would have filled (`#262`).
    /// </summary>
    ushort _busWord;

    long _commandSeq = long.MinValue;

    // =========================================================================================
    // The register file's doors — the harness's entry points (the decode is #165's)
    // =========================================================================================

    /// <summary>
    /// Every access that came through the door (#165): one per call, read or write, whoever calls it.
    /// In a boot it is the guest's count — the proof that a bus cycle reached the chip at all, which no
    /// engine counter can give; in a check it also counts the harness's own rows.
    /// </summary>
    public long RegisterAccesses { get; private set; }

    /// <summary>
    /// One access to the block, answered at the bus cycle's instant. <paramref name="offset"/> is the
    /// byte offset from <c>$FF8A00</c> **with the byte's lane already in bit 0** (the bus has no `A0`:
    /// the lane rides in the control word and is put back before the decode), and
    /// <paramref name="size"/> is 1 for a word and 0 for a byte.
    /// <para>
    /// **The strobes are the decode** (`stBlitter.sv`: `wrWordSel = !LDSn &amp; !UDSn`): a word write
    /// lands both halves of its location, a **byte write lands only on the four byte fields** —
    /// `$3A` `HOP`, `$3B` `OP`, `$3C` the control byte, `$3D` `FXSR`/`NFSR`/`SKEW` — and a byte write
    /// to a word register is dropped, because the die's select needs both strobes. A **byte read is
    /// answered**: the read mux drives the whole word for either strobe (`csRdSel`), so the CPU takes
    /// the lane it asked for and `tas $FF8A3C` — EmuTOS's own wait loop, `vdi_raster.c` — reads the
    /// live status byte.
    /// </para>
    /// <para>
    /// **The decode stays shut.** The System Control Unit still faults `$FF8A00–$FF8A3F` before a
    /// guest could reach this, so no boot path leads here and the pair cannot move (#165 flips it).
    /// </para>
    /// </summary>
    public ushort Register(int offset, ushort value, bool isWrite, int size, long instant)
    {
        RegisterAccesses++;

        if (offset < 0 || offset > 0x3F)
        {
            return 0;
        }

        int location = offset & 0x3E;            // the word the lane belongs to

        if (location > 0x3C)
        {
            return 0;                            // `$3E`/`$3F`: in the window, not registers (`4'hF` → 0)
        }

        if (!isWrite)
        {
            // the mux answers the word; the CPU keeps its own lane off it
            return ReadRegister(location);
        }

        if (size != 0)
        {
            WriteRegister(location, value, instant);
            return 0;
        }

        // a byte write: the data strobe picks the lane and only the byte fields have a latch
        byte data = (byte)((offset & 1) == 0 ? value >> 8 : value);

        switch (offset)
        {
            case 0x3A:
                _hop = (byte)(data & 0x3);
                return 0;
            case 0x3B:
                _lop = (byte)(data & 0xF);
                return 0;
            case 0x3C:
                _control = (byte)(data & 0xE0);       // bit 4 unwired
                _lineNumber = data & 0x0F;
                Write(instant, Channels.BlitterCommand, 0xFFFF, _control);
                return 0;
            case 0x3D:
                _skewByte = (byte)(data & 0xCF);      // bits 5–4 have no latch
                return 0;
            default:
                return 0;                             // the word registers are word-only
        }
    }

    ushort ReadRegister(int offset)
    {
        if (offset <= 0x1E)
        {
            return _halftone[offset >> 1];
        }

        return offset switch
        {
            0x20 => (ushort)(_sourceXIncrement & 0xFFFE),
            0x22 => (ushort)(_sourceYIncrement & 0xFFFE),
            0x24 => (ushort)(_sourceAddress >> 16),
            0x26 => (ushort)(_sourceAddress & 0xFFFE),
            0x28 => _endMask1,
            0x2A => _endMask2,
            0x2C => _endMask3,
            0x2E => (ushort)(_destXIncrement & 0xFFFE),
            0x30 => (ushort)(_destYIncrement & 0xFFFE),
            0x32 => (ushort)(_destAddress >> 16),
            0x34 => (ushort)(_destAddress & 0xFFFE),
            0x36 => (ushort)(_xCount & 0xFFFF),          // what is left, not what was written
            0x38 => (ushort)(_yCount & 0xFFFF),
            0x3A => (ushort)((_hop << 8) | _lop),
            0x3C => (ushort)((((_control & 0xF0) | (_lineNumber & 0x0F)) << 8) | _skewByte),
            _ => 0,
        };
    }

    void WriteRegister(int offset, ushort value, long instant)
    {
        switch (offset)
        {
            case <= 0x1E:
                _halftone[offset >> 1] = value;                        // dual-ported: live to a blit
                return;

            case 0x20:
                _sourceXIncrement = (ushort)(value & 0xFFFE);          // bit 0 not wired
                return;

            case 0x22:
                _sourceYIncrement = (ushort)(value & 0xFFFE);
                return;

            case 0x24:
                _sourceAddress = (_sourceAddress & 0x00FFFF) | ((uint)(value & 0x00FF) << 16);
                return;

            case 0x26:
                _sourceAddress = (_sourceAddress & 0xFF0000) | (uint)(value & 0xFFFE);
                return;

            case 0x28:
                _endMask1 = value;
                return;

            case 0x2A:
                _endMask2 = value;
                return;

            case 0x2C:
                _endMask3 = value;
                return;

            case 0x2E:
                _destXIncrement = (ushort)(value & 0xFFFE);
                return;

            case 0x30:
                _destYIncrement = (ushort)(value & 0xFFFE);
                return;

            case 0x32:
                _destAddress = (_destAddress & 0x00FFFF) | ((uint)(value & 0x00FF) << 16);
                return;

            case 0x34:
                _destAddress = (_destAddress & 0xFF0000) | (uint)(value & 0xFFFE);
                return;

            case 0x36:
                _xStart = value == 0 ? 1 << 16 : value;                // 0 designates 65 536
                _xCount = _xStart;
                return;

            case 0x38:
                _yCount = value == 0 ? 1 << 16 : value;
                return;

            case 0x3A:
                _hop = (byte)((value >> 8) & 0x3);
                _lop = (byte)(value & 0xF);
                return;

            default:                                                       // $3C: the control word
                _control = (byte)((value >> 8) & 0xE0);                     // bit 4 unwired
                _lineNumber = (value >> 8) & 0x0F;
                _skewByte = (byte)(value & 0xCF);                           // bits 5–4 have no latch
                Write(instant, Channels.BlitterCommand, 0xFFFF, _control);
                return;
        }
    }

    // =========================================================================================
    // The coroutine: request, take, access, release — one access a resume (ADR 0019 §5)
    // =========================================================================================

    public void Launch() => _ = Run();

    async SimTask Run()
    {
        while (true)
        {
            // An idle part has **no window open** (`Start` re-anchors the cursor at the `BUSY`
            // write), so a cursor left over from the last transfer is not a reader falling behind
            // the ring — it is a number the next `Start` overwrites. Draining with it first asks
            // the log for a seq the ring dropped 300 000 records ago (#165, assertion 8 on a boot
            // that blits: cursor 137 589 565 against the window's 137 891 210).
            if (!_armed)
            {
                _busSeq = LastSeq(Wires.Bus);
            }

            DrainBusEdges();
            DrainControl();

            if (!Busy)
            {
                // Idle: the part waits for a control write and nothing else. One subscription while
                // no transfer exists is exact — only `$FF8A3C` can start it (`design/blitter.md` §3),
                // so the wake could not fire and costs the boot's 1 400 frames nothing.
                await WaitFor(long.MaxValue, Channels.BlitterCommand, _commandSeq);
                continue;
            }

            if (_owning)
            {
                if (Clock < _accessAt)
                {
                    await WaitBusy(_accessAt, Wires.Bus, _busSeq);
                    continue;
                }

                if (_transferDone)
                {
                    Release(Clock);
                    continue;
                }

                // the window: 64 counted edges — and `HOG` gates the timeout only (ADR 0019 §6)
                if (!Hog && _edges >= WindowAccesses)
                {
                    Yield(Clock);
                    continue;
                }

                PerformAccess(Clock);
                continue;
            }

            if (_edges >= WindowAccesses && !Hog)
            {
                // Given back: the counter wraps after the other master's own 64 accesses, and only a
                // bus record can move it. A halted guest therefore stalls a shared blit — which is
                // why the manual's restart loop polls `BUSY`, and why a HOG blit completes behind a STOP.
                await WaitBusy(long.MaxValue, Wires.Bus, _busSeq);
                continue;
            }

            if (!_requesting)
            {
                if (Clock < _requestAt)
                {
                    await WaitBusy(_requestAt, Wires.Bus, _busSeq);
                    continue;
                }

                // politeness, not priority (ADR 0019 §3): ask only while `BR` is free — the net's
                // level with this chip's own driver out of it is the other requester's. The cursor is
                // taken **before** the level is read, or a release that lands in between is missed
                // and the chip waits for an edge that already happened.
                long busySeq = LastSeq(Wires.Br);
                if (_grant.Br.Level)
                {
                    await WaitBusy(long.MaxValue, Wires.Br, busySeq);
                    continue;
                }

                Request(Clock);
                continue;
            }

            if (_takeAt >= 0)
            {
                if (Clock < _takeAt)
                {
                    await WaitBusy(_takeAt, Wires.Bg, LastSeq(Wires.Bg));
                    continue;
                }
            }
            else
            {
                // the same ordering rule on the grant: the cursor first, then the level
                long grantSeq = LastSeq(Wires.Bg);
                if (Pads.BGI)
                {
                    // "takes the bus 4 clocks after the grant" (`design/blitter.md` §6)
                    _takeAt = Clock + AccessTicks;
                    continue;
                }

                await WaitBusy(long.MaxValue, Wires.Bg, grantSeq);
                continue;
            }

            Take(Clock);
        }
    }

    /// <summary>
    /// The busy loop's wait: a computed date, one wire — **and the control log**. The log has to be
    /// in every one of them: a chip that is merely waiting on a date cannot be woken by a bus write
    /// (`references/engine-seams.md`), and a mid-blit `BUSY` 0 that landed only at the next access
    /// would be a write dated before this chip's own clock (assertion 7), not a pause.
    /// </summary>
    WaitForAwaiter WaitBusy(long instant, Channel wire, long seq) =>
        WaitFor(instant, wire, seq, Channels.BlitterCommand, _commandSeq, default, 0, default, 0);

    /// <summary>
    /// Every `AS` falling edge the bus has seen since the last look. An exchange begins with the
    /// address-high lane on `Wires.Bus` (mask <c>0xFF00</c>) — the System Control Unit's own reading
    /// of a cycle's start — and the chip's own accesses are counted where they happen, so the counter
    /// is one number over both masters, exactly as `tmoCntr` is on the die.
    /// </summary>
    void DrainBusEdges()
    {
        ValueLog log = _busLog;
        int at = log.IndexAfter(_busSeq);
        if (at < 0 && log.Count > 0)
        {
            _busSeq = log[^1].Seq;      // the ring trimmed: a record nobody can act on is dropped
            return;
        }

        for (; at >= 0 && at < log.Count; at++)
        {
            Record record = log[at];
            _busSeq = record.Seq;

            if (record.Instant > Clock)
            {
                break;
            }

            if (record.Mask == 0xFF00)
            {
                _edges = (_edges + 1) & 0x7F;
            }
        }
    }

    /// <summary>
    /// Applies every control write the log holds, at its own instant. The write path stores the byte
    /// synchronously — a register file is answered on the bus cycle's instant — so this only reacts
    /// to the edge it made: start/resume arming the window, `0` stopping the transfer while its state
    /// stays put (`design/blitter.md` §3, §5).
    /// </summary>
    void DrainControl()
    {
        int at = _commandLog.IndexAfter(_commandSeq);
        if (at < 0 && _commandLog.Count > 0)
        {
            _commandSeq = _commandLog[^1].Seq;
            return;
        }

        for (; at >= 0 && at < _commandLog.Count; at++)
        {
            Record record = _commandLog[at];
            _commandSeq = record.Seq;

            if (record.Instant > Clock)
            {
                break;
            }

            ControlWrite(Clock);   // the chip's own instant: a write is never backdated
        }
    }

    void ControlWrite(long instant)
    {
        if (Busy)
        {
            if (_armed && !_paused)
            {
                return;                       // HOG/SMUDGE/line written mid-blit: live, no bus move
            }

            if (_yCount == 0)
            {
                // A start with nothing left to write completes at once and clears the control
                // (`Hatari blitter.c:1433`): BUSY and HOG both fall, the transfer never asks the bus.
                _control &= 0x20;
                IntLine(instant, asserted: false);
                return;
            }

            Start(instant);
            return;
        }

        if (_armed && !_paused)
        {
            Pause(instant);
        }
    }

    /// <summary>
    /// `BUSY` written 1: the window opens (a 7-bit counter from zero), the request is armed four
    /// clocks out, and the interrupt line's level follows `BUSY` down (`design/blitter.md` §5, §7).
    /// A resume after a pause arms the same way and the word in flight continues — the state is the
    /// chip's, never a reload's.
    /// </summary>
    void Start(long instant)
    {
        if (!_armed)
        {
            Transfers++;
            _armed = true;
            FirstAccessAt = -1;
            LastAccessAt = -1;
        }

        _paused = false;
        _edges = 0;
        _busSeq = LastSeq(Wires.Bus);
        _requesting = false;
        _owning = false;
        _takeAt = -1;
        _requestAt = instant + AccessTicks;
        IntLine(instant, asserted: true);
    }

    /// <summary>
    /// `BUSY` written 0 mid-blit: the bus goes back and the transfer waits. **The counters, the
    /// pointers, the remainder and the word in flight all survive**, which is what makes the manual's
    /// restart loop a `tas` and not a reload (`design/blitter.md` §3).
    /// </summary>
    void Pause(long instant)
    {
        _paused = true;
        _edges = 0;
        ReleaseBus(instant);
        IntLine(instant, asserted: false);
    }

    void Request(long instant)
    {
        _requesting = true;
        _takeAt = -1;
        _grant.Br.Drive(this, instant, true);
    }

    /// <summary>
    /// The grant's edge: the chip becomes the master four clocks later (<see cref="_takeAt"/>),
    /// acknowledging on `BGACK` — which also stops the relay (`BGO` = `BGI` &amp; !`BGACK`, #163's
    /// pass-through) and takes the grant away from `U400`.
    /// </summary>
    void Take(long instant)
    {
        _owning = true;
        _takeAt = -1;
        _accessAt = instant;
        Grants++;
        _grant.Bgack.Drive(this, instant, true);
    }

    /// <summary>
    /// The window's timeout: the acknowledge falls, then the request with it — the manual's order,
    /// `G` negated only after `A` (ADR 0019 §4) — and the transfer waits for the counter to wrap.
    /// </summary>
    void Yield(long instant)
    {
        Yields++;
        ReleaseBus(instant);
    }

    void ReleaseBus(long instant)
    {
        _requesting = false;
        _owning = false;
        _takeAt = -1;
        _grant.Bgack.Drive(this, instant, false);
        _grant.Br.Drive(this, instant, false);
    }

    void Release(long instant)
    {
        ReleaseBus(instant);

        _armed = false;
        _paused = false;
        _transferDone = false;
        _wordStarted = false;
        _edges = 0;
        _busSeq = LastSeq(Wires.Bus);
        _control &= 0x20;                 // BUSY and HOG fall together (`stBlitter.sv`: XYZ)
        CompletedAt = instant;
        IntLine(instant, asserted: false);
    }

    /// <summary>
    /// `INT` 41 is `BUSY` duplicated as a level (`design/blitter.md` §7): low while the transfer runs,
    /// released when `Y COUNT` expires. It reaches the MFP's `GPIP3` through `XBLTINT` and `U400.60`,
    /// so it is driven as a **pin level** — a level cannot interrupt twice, and the MFP's `AER` owns
    /// the edge (`research/blitter-implementation.md` §4.5).
    /// </summary>
    void IntLine(long instant, bool asserted) => _gpip?.DrivePin(3, !asserted, instant);

    // =========================================================================================
    // One access — the loop's iteration (`design/blitter.md` §4)
    // =========================================================================================

    void PerformAccess(long instant)
    {
        if (!_wordStarted)
        {
            BeginWord();
        }

        if (_fxsrDue)
        {
            _fxsrDue = false;
            FetchSource(instant, extra: true);
            SourceReads++;
        }
        else if (_needSource && !_haveSource)
        {
            FetchSource(instant, extra: false);
            _haveSource = true;
            SourceReads++;
        }
        else if (_needDestination && !_haveDestination)
        {
            _destination = ReadWord(instant, _destAddress);
            _haveDestination = true;
            DestinationReads++;
        }
        else
        {
            // `NFSR`'s suppressed word still moves the shifter (the RTL's `nfsrCycle = bltActive &
            // writeCycle & Nfsr & XC1`), and the operand below is taken from the shifted window: the
            // half a source read would have filled comes from the bus latch instead. Without the
            // shift the line's last word repeats the previous word's window, and a guest that leans
            // on the corner draws it as a band one `SKEW` wide in its own raster — `#262`'s AES icon
            // through U101, 4 pixels at the cell's left edge, where the same click drawn by the CPU
            // path is single.
            // `NFSR`'s corner at `x_count == 1` is Hatari's, by the owner's ruling of 2026-12-28 ("we
            // follow the Hatari model until proven wrong when the silicon implementation research +
            // deep internet search return no answer on implementation design"): its block
            // (`blitter.c:762-766`) shifts the remainder and fills it from the last bus word —
            // without reading the bus — before the LOP, and again after the write (`:782-786`). The
            // gate is the register's `x_count == 1`, so it is the last word of a longer line (whose
            // source read was suppressed by `x_count == 2`) and the only word of a one-word line.
            // At `SKEW 0` this reproduces Zietz's hardware capture (`blitemu.c`, `test_out.txt`);
            // at `SKEW ≠ 0` no hardware observation exists, so it is Hatari's model, not the chip's
            // (`design/blitter.md` §8.1's second divergence — where the six words of #262's
            // three-word line are unchanged under it, because Hatari's corner produces the same
            // window there).
            if (Nfsr && _xCount == 1)
            {
                LoadSource(_busWord);
            }

            ushort operand = Merge();
            ushort merged = Logic[_lop].Apply(operand, _destination);
            ushort value = _endMask == 0xFFFF
                ? merged
                : (ushort)((merged & _endMask) | (_destination & ~_endMask));

            WriteWord(instant, _destAddress, value);
            Writes++;
            if (Nfsr && _xCount == 1)
            {
                LoadSource(_busWord);        // the word just written: Hatari's second shift (:782-786)
            }
            FinishWord();
        }

        Accesses++;
        _edges = (_edges + 1) & 0x7F;          // this access is one `AS` falling edge too

        if (FirstAccessAt < 0)
        {
            FirstAccessAt = instant;
        }

        LastAccessAt = instant;
        _accessAt = instant + AccessTicks;
    }

    ushort Skewed => (ushort)(_remainder >> Skew);

    /// <summary>
    /// A word's flags, taken once when its first access is due so the accesses that follow — and a
    /// release between them — read one answer. The end mask is selected by **position**: the first
    /// write, the last, the ones between; `X COUNT = 1` makes the first write the only one
    /// (`design/blitter.md` §4).
    /// </summary>
    void BeginWord()
    {
        bool first = _xCount == _xStart;
        _endMask = first || _xStart == 1
            ? _endMask1
            : _xCount == 1
                ? _endMask3
                : _endMask2;

        LogicOp op = Logic[_lop];

        // the HOP merge's own need: bit 1 names the source, and a halftone read under SMUDGE is
        // addressed by the skewed source's low nibble, so it needs the source too (RTL `noHopSrc`)
        bool readsSource = op.ReadsSource && ((_hop & 2) != 0 || (_hop == 1 && Smudge));

        // `NFSR` suppresses the line's last source read — and only a line with a word before its
        // last has one to suppress (`skipNextSrc` is the write cycle of the word at `XC2`). The
        // manual's exchange is conditional on that suppression: "if the read is suppressed, the
        // [destination] read is performed ... regardless of the corresponding ENDMASK".
        bool suppressed = Nfsr && _xCount == 1 && _xStart >= 2 && readsSource;

        _needSource = readsSource && !suppressed;
        _needDestination = op.ReadsDestination || _endMask != 0xFFFF || suppressed;

        // `FXSR` repeats the line's first read — "a read will only be performed if it is required"
        // (B11: the study's "even when not needed" is corrected by Hatari `blitter.c:732` and the manual)
        _fxsrDue = first && Fxsr && readsSource;

        _destination = 0;
        _haveSource = false;
        _haveDestination = false;
        _wordStarted = true;
    }

    /// <summary>
    /// A source read: the 32-bit remainder shifts and takes the word, and the pointer steps **at the
    /// read** — by the X increment, or by Y on the line's last read (`XC1 | XC2 &amp; NFSR`), and
    /// always by X for `FXSR`'s extra one (`stBlitter.sv`'s `bltCounters.isX`).
    /// </summary>
    void FetchSource(long instant, bool extra)
    {
        ushort word = ReadWord(instant, _sourceAddress);
        LoadSource(word);

        // `FXSR`'s extra read takes the X increment and never the line's Y (`bltCounters.isX`;
        // Hatari `blitter.c:736`; fixed on main as c8ec30c0, #686 — this branch carried the same
        // line): the VDI's 8 px screen shift (X -2, Y -8, skew 8) then read four words left of
        // the frame's own word and the text line came out as a dotted band.
        bool lastOfLine = !extra && (_xCount == 1 || (_xCount == 2 && Nfsr));
        _sourceAddress = Step(_sourceAddress, lastOfLine ? _sourceYIncrement : _sourceXIncrement);
    }

    /// <summary>
    /// Hatari's `Blitter_SourceShift` + `Blitter_SourceFetch` (`blitter.c:532-553`): the 32-bit
    /// remainder takes a word into the half its increment fills — the high half when the source X
    /// increment is negative — and the operand is the remainder shifted right by `SKEW`. On a
    /// one-word line with `NFSR` the word is the bus latch, not a read (`Blitter_SourceFetch(true)`).
    /// </summary>
    void LoadSource(ushort word)
    {
        bool reversed = (short)_sourceXIncrement < 0;
        _remainder = reversed ? _remainder >> 16 : _remainder << 16;
        _remainder |= reversed ? (uint)word << 16 : word;
    }

    /// <summary>
    /// The word is written and the counters move: the destination pointer by X, or by Y when the line
    /// ends; `X COUNT` reloads and `Y COUNT` steps; the halftone line steps under `dstY`'s sign. When
    /// `Y COUNT` reaches zero the transfer is done and the release is owed at the next boundary.
    /// </summary>
    void FinishWord()
    {
        bool lastWordOfLine = _xCount == 1;
        _destAddress = Step(_destAddress, lastWordOfLine ? _destYIncrement : _destXIncrement);

        if (lastWordOfLine)
        {
            _yCount--;
            _xCount = _xStart;
            _lineNumber = (short)_destYIncrement < 0 ? (_lineNumber + 15) & 0x0F : (_lineNumber + 1) & 0x0F;

            if (_yCount == 0)
            {
                _transferDone = true;
            }
        }
        else
        {
            _xCount--;
        }

        _wordStarted = false;
        _haveSource = false;
        _haveDestination = false;
    }

    /// <summary>The adder's own step: a 15-bit signed increment into a 23-bit register, word addresses only.</summary>
    static uint Step(uint address, ushort increment) =>
        (uint)((int)address + (short)increment) & 0x00FFFFFE;

    ushort ReadWord(long instant, uint address)
    {
        ushort word = _memory.MasterWordCycle(instant, address, false, 0);
        _busWord = word;
        return word;
    }

    void WriteWord(long instant, uint address, ushort value)
    {
        _busWord = value;
        _memory.MasterWordCycle(instant, address, true, value);
    }

    long LastSeq(Channel wire)
    {
        ValueLog log = Engine.Log(wire);
        return log.Count > 0 ? log[^1].Seq : long.MinValue;
    }

    // =========================================================================================
    // The die's two tables (`BITBLT`, sheet 7): sixteen operations and the four-way merge
    // =========================================================================================

    /// <summary>
    /// One row of the die's truth table: what it answers for the two operands, **and the two flags
    /// its clock cost is derived from**. The flags are Hatari's declared columns row for row
    /// (`blitter.c:697`) and the derivation of `stBlitter.sv`'s `haveRmDest`; the table itself is the
    /// manual's (`design/blitter.md` §4), transcribed once.
    /// </summary>
    readonly record struct LogicOp(Func<ushort, ushort, ushort> Apply, bool ReadsSource, bool ReadsDestination);

    static readonly LogicOp[] Logic =
    [
        new((s, d) => 0x0000, false, false),                       // 0  0
        new((s, d) => (ushort)(s & d), true, true),                // 1  S ∧ D
        new((s, d) => (ushort)(s & ~d), true, true),               // 2  S ∧ ¬D
        new((s, d) => s, true, false),                             // 3  S
        new((s, d) => (ushort)(~s & d), true, true),               // 4  ¬S ∧ D
        new((s, d) => d, false, true),                             // 5  D
        new((s, d) => (ushort)(s ^ d), true, true),                // 6  S ⊕ D
        new((s, d) => (ushort)(s | d), true, true),                // 7  S ∨ D
        new((s, d) => (ushort)~(s | d), true, true),               // 8  ¬(S ∨ D)
        new((s, d) => (ushort)~(s ^ d), true, true),               // 9  ¬(S ⊕ D)
        new((s, d) => (ushort)~d, false, true),                    // A  ¬D
        new((s, d) => (ushort)(s | ~d), true, true),               // B  S ∨ ¬D
        new((s, d) => (ushort)~s, true, false),                    // C  ¬S
        new((s, d) => (ushort)(~s | d), true, true),               // D  ¬S ∨ D
        new((s, d) => (ushort)~(s & d), true, true),               // E  ¬(S ∧ D)
        new((s, d) => (ushort)0xFFFF, false, false),               // F  1
    ];

    /// <summary>
    /// `HOP` — the four-way pre-merge of the destination operand's source side (`design/blitter.md`
    /// §4): `0` all ones, `1` the halftone word, `2` the skewed source, `3` source AND halftone.
    /// `SMUDGE` renames the pattern's line to the skewed source's low nibble — a RAM read, not a bus
    /// one (`research/blitter-implementation.md` §3.6), and "the halftone operation is still valid".
    /// </summary>
    ushort Merge()
    {
        ushort pattern = Smudge ? _halftone[Skewed & 0x0F] : _halftone[_lineNumber & 0x0F];

        return _hop switch
        {
            0 => 0xFFFF,
            1 => pattern,
            2 => Skewed,
            _ => (ushort)(Skewed & pattern),
        };
    }

    // =========================================================================================
    // The pads (a pad is a level the engine's wires carry — never a view of the chip's insides)
    // =========================================================================================

    /// <summary>
    /// The chip's edge: five pads of the grant chain and the interrupt's own, so a reader reads the
    /// same records the machine's other chips do (ADR 0015 §2).
    /// </summary>
    public sealed class Pins
    {
        readonly Blitter _chip;

        internal Pins(Blitter chip) => _chip = chip;

        BusGrant Grant => _chip._grant;

        /// <summary>
        /// `BR` (pad 30) — the chip's own request out, wired-OR with the System Control Unit's. Up
        /// from four clocks after a start write until the window's end or its 64th counted edge.
        /// </summary>
        public bool BR => Grant.Br.AssertedBy(_chip.Id);

        /// <summary>`BGI` (pad 28) — the CPU's grant, in, on `XCPUBG`.</summary>
        public bool BGI => Grant.Bg.Level;

        /// <summary>
        /// `BGO` (pad 37) — the grant **relayed**, out, on `XBLTBG` to the System Control Unit.
        /// Combinational: the grant passes while this chip is not the master; a master consumes it.
        /// </summary>
        public bool BGO => BGI && !BGACK;

        /// <summary>`BGACK` (pad 29) — this chip's own acknowledge, out to the CPU, held for the window it owns.</summary>
        public bool BGACK => Grant.Bgack.AssertedBy(_chip.Id);

        /// <summary>
        /// `BGKI` (pad 40) — the acknowledge coming **back** from the System Control Unit
        /// (`U400.26`), in. The same net this chip drives, so it reads the net's level: that is what
        /// makes the relay's acknowledge path a tap rather than a second wire.
        /// </summary>
        public bool BGKI => Grant.Bgack.Level;

        /// <summary>
        /// `INT` (pad 41) — `BUSY` duplicated as a level (`design/blitter.md` §7). A level cannot
        /// interrupt twice; the MFP's `AER` applies the edge.
        /// </summary>
        public bool INT => _chip.Busy;
    }
}
