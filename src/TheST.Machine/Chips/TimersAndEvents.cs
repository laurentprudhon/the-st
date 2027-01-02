namespace TheST.Machine.Chips;

/// <summary>
/// The Timers and events chip — the MFP (design/timers-and-events.md, ADR 0013). Four counters on the
/// 2.4576 MHz crystal, the event selector over sixteen sources, the eight port lines behind a data
/// direction register, and one <c>IRQ</c> line into the System Control Unit.
///
/// Its wakes are the counters' expiries (dates it computes itself), the delayed <c>TAI</c> transition
/// (one date, 128 ticks behind the <c>SINT</c> record that caused it), the register selects it answers
/// (a subscription on <c>MFPCS</c>) and its event inputs that have a driver — <c>DE</c>, which Timer B
/// counts, and <c>SINT</c> / <c>FDINT</c>, which drive <c>GPIP7</c> and <c>GPIP5</c>. An input with a
/// driver is an arm, never a cursor it advances itself (#50).
/// </summary>
public sealed partial class TimersAndEvents : Chip, IGpipPins, ITimersView
{
    readonly Machine _machine;
    readonly ValueLog _selectLog;
    readonly ValueLog _deLog;
    readonly ValueLog _sintLog;
    readonly ValueLog _xsintLog;
    long _xsintSeq;
    readonly ValueLog _fdintLog;
    readonly SystemControlUnit _scu;

    /// <summary>`MONOMON`, the monitor-detect level the host chose at start-up (see <see cref="TheST.Machine.Monitor"/>).</summary>
    readonly bool _monoMonitor;

    /// <summary>
    /// The input buffers' image before any wire moves a line: every unused line released high, and
    /// `GPIP7` at its own rest — **high on the colour tube, low on the SM124**, because `MONOMON` is
    /// pin 15 of the monitor socket and a mono monitor grounds it (Hatari's `MFP_Main_Compute_GPIP7`:
    /// "Color monitor : set bit 7 / Monochrome monitor : clear bit 7"). This is the level TOS reads
    /// when it asks which tube is plugged in, and #180's first build got it wrong in the only place
    /// that mattered: the rest stayed `$FB` on a mono machine, so an idle boot answered "colour".
    /// </summary>
    readonly byte _restAtPowerOn;

    readonly byte[] _r = new byte[0x40];      // the byte register file, index = low address byte

    // counters
    long _aExpiry = long.MaxValue;
    long _bExpiry = long.MaxValue;
    long _cExpiry = long.MaxValue;
    long _dExpiry = long.MaxValue;
    long _aRemainder;
    long _bRemainder;
    long _cRemainder;
    long _dRemainder;
    int _aCounter;
    int _bCounter;
    int _cCounter;
    int _dCounter;

    // The delayed `TAI` transition. `SINT` reaches `TAI` through the 74LS164 eight shifts later, so an
    // edge is a date of its own in the deadline minimum, never a lazy check at the next wake — and the
    // part's own depth is eight stages, so up to eight transitions are in flight at once.
    readonly List<(long Due, bool Level)> _tai = [];
    bool _aTaiLevel;

    // the counters as the last bus cycle saw them — the DS latch (see `CaptureCounters`)
    int _aLatch;
    int _bLatch;
    int _cLatch;
    int _dLatch;

    // the edge detector's previous state: `GPIP ⊕ AER` over the pins that were inputs
    ushort _xorPrev;
    ushort _xorInputs;

    /// <summary>
    /// The input buffers: the level each of the eight lines carries, written by the drivers
    /// (<see cref="DrivePin"/>) and by nothing else. The datasheet's other half of the port — the
    /// data register's latch is <c>_r[0x01]</c>, and "a write to the data register does not change an
    /// input buffer" is exactly this field's existence (#140).
    /// </summary>
    byte _inputs;

    // the event selector
    ushort _pending;      // IPRA in the high byte, IPRB in the low byte
    ushort _enabled;      // IERA/IERB
    ushort _masked;       // IMRA/IMRB
    ushort _inService;    // ISRA/ISRB

    bool _irqAsserted;
    long _selectSeq = long.MinValue;

    readonly ValueLog _resetLog;
    long _resetSeq = long.MinValue;

    // ---- reported, never gated -----------------------------------------------------------
    public long TimerAExpiries { get; private set; }
    public long TimerCExpiries { get; private set; }
    public long TimerBExpiries { get; private set; }
    public long TimerDExpiries { get; private set; }
    public long IrqAssertions { get; private set; }
    public long ExecutedAcknowledges { get; private set; }
    public long StaleAcknowledges { get; private set; }
    public long RegisterWrites { get; private set; }
    public long DeCounts { get; private set; }
    public long TaiEdges { get; private set; }

    /// <summary>How many times the part's `/RESET` input has cleared it since power-on (#101).</summary>
    public long Resets { get; private set; }

    public TimersAndEvents(Engine engine, int id, Machine machine, SystemControlUnit scu)
        : base(engine, id, "TimersAndEvents")
    {
        _machine = machine;
        _monoMonitor = machine.Monitor == Monitor.Mono;
        _restAtPowerOn = _monoMonitor ? (byte)(LinesAtRest & ~0x80) : LinesAtRest;
        _selectLog = engine.Log(Wires.MfpSelect);
        _deLog = engine.Log(Wires.De);
        _sintLog = engine.Log(Wires.SoundFrameEnd);
        _xsintLog = engine.Log(Wires.SoundActive);
        _fdintLog = engine.Log(Wires.FloppyDone);
        _resetLog = engine.Log(Wires.Reset);
        _scu = scu;
        Reset();
    }

    /// <summary>
    /// The part at power-on: the register file cleared, and the two things that are not registers —
    /// the input buffers and the <c>TAI</c> line — seeded with the board's rest levels, because no
    /// driver has written a record yet.
    /// </summary>
    public void Reset()
    {
        ResetRegisters();
        UpdateIrq(Clock);           // the cold reset drops the line too when a scenario resets a live part
        _inputs = _restAtPowerOn;   // the input buffers: the lines' levels at rest (see `_restAtPowerOn`)
        _aTaiLevel = false;         // the wire carries no record yet, so the line is at rest
    }

    /// <summary>
    /// What the part's <c>/RESET</c> input clears (#101): the whole register file (so <c>DDR</c> = 0
    /// makes every line an input and <c>VR</c> = 0, as the datasheet's reset does), the interrupt
    /// state, the four deadlines and the delayed <c>TAI</c> transition. The **pins keep their
    /// levels**: <c>_inputs</c> and <c>_aTaiLevel</c> are not registers, and a warm reset does not
    /// move the board's lines. The record cursors are the engine's, not this chip's (ADR 0008 §2), so
    /// a reset here re-reads nothing that was already applied.
    /// </summary>
    public void ResetRegisters()
    {
        Array.Clear(_r);
        _r[0x05] = 0x00;      // DDR: all inputs
        _r[0x01] = 0x00;      // GPIP: the data register's latch — nothing written yet
        _r[0x03] = 0x00;      // AER
        _pending = 0;
        _enabled = 0;
        _masked = 0;
        _inService = 0;
        // `_irqAsserted` is the published `IRQ` line's latch, not a register: `UpdateIrq` owns it and
        // tells the System Control Unit when the level drops (`SetMfpInterrupt(false, …)`). Clearing it
        // here would make `UpdateIrq`'s first line (`asserted == _irqAsserted`, both false) return
        // without a word, leaving the SCU's MFPINT level at 6 with nothing pending — the stale level-6
        // acknowledge that halts the CPU at the next unmask (#440; Hatari's `MFP_Reset` sets IRQ=0).
        _aExpiry = long.MaxValue;
        _bExpiry = long.MaxValue;
        _cExpiry = long.MaxValue;
        _dExpiry = long.MaxValue;
        _dRemainder = 0;
        _tai.Clear();
        _aCounter = 0;
        _bCounter = 0;
        _cCounter = 0;
        _dCounter = 0;
        _aLatch = 0;
        _bLatch = 0;
        _cLatch = 0;
        _dLatch = 0;
        _xorPrev = (ushort)((LineLevels() ^ (_r[0x03] & ~_r[0x05])) & ~_r[0x05]);
        _xorInputs = (ushort)(~_r[0x05] & 0xFF);
    }

    /// <summary>
    /// The eight lines' levels at rest, before any driver has moved one: bits 0 (`BUSY`), 1 (`DCD`), 2
    /// (`CTS`) and 6 (`RI`) are tied on this board and their sources are never selected
    /// (`design/timers-and-events.md` §7), bit 2 reads low because `CTS` is active low — the image Steem's
    /// reset carries, whose `AER` bit 2 is set "because CTS goes the other way" — and bit 7 is `XSINT` at
    /// the display's rest level.
    ///
    /// <para>
    /// **The image is a model choice, and it now decides the machine's monitor.** EmuTOS's test is
    /// `*gpip & 0x80` (`bios/screen.c`'s `shifter_get_monitor_type`): bit 7 set is a colour monitor, and
    /// with this image the pin answers that — so the machine runs the colour path and the desktop is the
    /// colour one. Before #140 the read answered the *data register*, which `mfp_init` had just zeroed,
    /// so the boot took the mono path; that was the port's fabricated half deciding a display mode.
    /// #137 measured what the multiplexer costs when the devices behind `GPIP5` cannot retire an honest
    /// probe (1 600 frames without a desktop, a 4-second retry loop at `e02fe4`); #140 landed the device
    /// answers first and then the port, and `design/timers-and-events.md` §7 carries both.
    /// </para>
    /// </summary>
    const byte LinesAtRest = 0xFB;

    public void Launch()
    {
        _ = Run();
    }

    async SimTask Run()
    {
        while (true)
        {
            ApplyReset();

            ValueLog select = _selectLog;
            int index = select.IndexAfter(_selectSeq);

            if (index >= 0 && index < select.Count && select[index].Instant <= Clock)
            {
                _selectSeq = select[index].Seq;
            }

            if (_tai.Count > 0 && Clock >= _tai[0].Due)
            {
                ApplyTaiEdge();
            }

            if (Clock >= _aExpiry)
            {
                ExpireTimerA();
            }

            if (Clock >= _bExpiry)
            {
                ExpireTimerB();
            }

            if (Clock >= _cExpiry)
            {
                ExpireTimerC();
            }

            if (Clock >= _dExpiry && TimerDEnabled)
            {
                ExpireTimerD();
            }

            ApplyInputs();

            // nextDeadline is the minimum over A, B and C, over D while source 4 is enabled, and
            // over the delayed TAI transition, which is a date this chip armed from a record and
            // therefore belongs in the wait (design §10.1: the 4 µs is *before* TAI).
            await WaitFor(
                NextDeadline(),
                Wires.MfpSelect, _selectSeq,
                Wires.De, _deSeq,
                Wires.SoundFrameEnd, _sintSeq,
                Wires.SoundActive, _xsintSeq,
                Wires.FloppyDone, _fdintSeq,
                Wires.Reset, _resetSeq);
        }
    }

    /// <summary>
    /// Takes every `/RESET` record at or before this chip's clock (#101). The instruction's hold is a
    /// *level* for 124 clocks, so the part acts on the asserting edge — and the edge is read off the
    /// wire at this chip's own clock, never off the record's carried value: a chip woken inside the
    /// hold finds the line low, and one woken on the release finds it high and does not clear. The
    /// cursor keeps a record from being applied twice, and the reset touches only this part's own
    /// state — the engine's clock, its armed wakes and its date are not the chip's to clear
    /// (ADR 0008 §2).
    /// </summary>
    void ApplyReset()
    {
        for (int index = _resetLog.IndexAfter(_resetSeq); index >= 0 && index < _resetLog.Count; index = _resetLog.IndexAfter(_resetSeq))
        {
            Record record = _resetLog[index];

            if (record.Instant > Clock)
            {
                break;
            }

            _resetSeq = record.Seq;

            if ((Engine.ValueAt(Wires.Reset, Clock) & 1) != 0)
            {
                ResetRegisters();

                // The line the part may have been holding at the edge is retracted here: with
                // `IPRA`/`IPRB` cleared nothing is selected, so this publishes the deassert record
                // and tells the System Control Unit, at the edge's own instant.
                UpdateIrq(record.Instant);
                Resets++;
            }
        }
    }

    /// <summary>
    /// The dates this chip can wake on: A's delayed edge (its interval expiry), B's, C's and, only
    /// while source 4 is enabled, D's. One expression, because a deadline that is computed and not
    /// awaited is #136's bug; and D's is gated on the enable bit because a disabled channel latches
    /// nothing (SetPending's rule) and a live TDDR read needs no date (design §2, §8; #738).
    /// </summary>
    long NextDeadline()
    {
        long deadline = Math.Min(Math.Min(NextTaiEdge, _aExpiry), Math.Min(_bExpiry, _cExpiry));
        return TimerDEnabled ? Math.Min(deadline, _dExpiry) : deadline;
    }

    /// <summary>Source 4's enable — IERB bit 4 (<c>IPRB</c> bit 4).</summary>
    bool TimerDEnabled => (_enabled & 0x0010) != 0;

    /// <summary>The next delayed `TAI` transition's due instant — the shift register's first stage.</summary>
    long NextTaiEdge => _tai.Count > 0 ? _tai[0].Due : long.MaxValue;

    long _deSeq = long.MinValue;
    long _sintSeq = long.MinValue;
    long _fdintSeq = long.MinValue;

    /// <summary>
    /// Takes every input record at or before this chip's clock and lets it move the line it drives:
    /// <c>DE</c> counts Timer B, <c>SINT</c> moves <c>GPIP7</c> (through the 74LS86 with mono fixed
    /// high, so the pin is the line's inverse) and arms the delayed <c>TAI</c> transition, and
    /// <c>FDINT</c> moves <c>GPIP5</c>.
    ///
    /// <para>
    /// All four are **arms** of this chip's wake (<see cref="Run"/>), because the catalogue says so
    /// (<c>crossings.md</c> §2) and because the alternative lost counts silently: read as a cursor
    /// advanced only when the chip is awake, a stopped timer let it sit for frames while the beam kept
    /// writing 400 <c>DE</c> records, and the scan then restarted at the window's oldest record instead
    /// of answering "nothing" (#43's assertion 8 found it, #50 removed the need for the deeper window it
    /// had been given). The cursor stays, because it is what makes the count once per record: a wake can
    /// find the record that fired it already applied.
    /// </para>
    /// </summary>
    void ApplyInputs()
    {
        ValueLog de = _deLog;
        for (int index = de.IndexAfter(_deSeq); index >= 0 && index < de.Count; index = de.IndexAfter(_deSeq))
        {
            Record record = de[index];
            if (record.Instant > Clock)
            {
                break;
            }

            // Datasheet §6.1.3: TBI's active edge is selected by AER bit 3 — GPIP3 defines the
            // active edge for TBI — so a DE record counts when its level equals that bit: bit3=1
            // counts the asserting (start-of-line) record, bit3=0 the releasing (end-of-line) one
            // (Hatari MFP_ActiveEdge_WriteByte / Video_AddInterruptTimerB, Steem ComputeNextTimerB).
            bool asserting = (record.Value & 0x0001) != 0;
            if (asserting == ((_r[0x03] & 0x08) != 0))
            {
                CountDe(record.Instant);
            }

            _deSeq = record.Seq;
        }

        ValueLog sint = _sintLog;
        for (int index = sint.IndexAfter(_sintSeq); index >= 0 && index < sint.Count; index = sint.IndexAfter(_sintSeq))
        {
            Record record = sint[index];
            if (record.Instant > Clock)
            {
                break;
            }

            if (SintTransition((record.Value & 0x0001) != 0, record.Instant))
            {
                AnchorPort(7);
            }

            _sintSeq = record.Seq;
        }

        // `XSINT` (`Wires.SoundActive`) is the DMA sound channel's active line: high while it plays,
        // low at a frame end and while idle or stopped. `U209D` XORs it with `MONOMON` into `GPIP7`,
        // which is how TOS's VBL monitor check reads the tube while DMA sound is playing (#758).
        ValueLog xsint = _xsintLog;
        for (int index = xsint.IndexAfter(_xsintSeq); index >= 0 && index < xsint.Count; index = xsint.IndexAfter(_xsintSeq))
        {
            Record record = xsint[index];
            if (record.Instant > Clock)
            {
                break;
            }

            bool active = (record.Value & 0x0001) != 0;
            if (DrivePin(7, active ^ !_monoMonitor, record.Instant))
            {
                AnchorPort(7);
            }

            _xsintSeq = record.Seq;
        }

        // `FDINT` is the WD1772's `INTRQ` (pin 28) through the GSTMCU's NOR, and the wire carries the
        // *line's* level — active low, `0` = a completion is pending — because that is what the MFP's
        // `I05` samples (`Disk.Interrupt` writes it that way). The board shares the line with the
        // ACSI port's `_IRQ`: `*DISKINT` = NOR(FDINT, HDINT), so `GPIP5` is low while *either* device
        // asserts. On this machine the ACSI face has no device on it (`Disk.AcsiAccesses` counts the
        // probes), so `HDINT` idles high and the pin is the floppy's alone. Wiring the floppy's half
        // needed #140's two halves under it: the FDC refusing what it cannot do on an empty drive,
        // and the ACSI probe reaching the port instead of the FDC — without them a floppy interrupt
        // during the probe was read as a hard-disk answer nothing could retire.
        ValueLog fdint = _fdintLog;
        for (int index = fdint.IndexAfter(_fdintSeq); index >= 0 && index < fdint.Count; index = fdint.IndexAfter(_fdintSeq))
        {
            Record record = fdint[index];
            if (record.Instant > Clock)
            {
                break;
            }

            if (DrivePin(5, (record.Value & 0x0001) != 0, record.Instant))
            {
                AnchorPort(5);
            }

            _fdintSeq = record.Seq;
        }
    }

    /// <summary>
    /// One <c>SINT</c> record moves two lines, because the board splits the one signal: <c>GPIP7</c>
    /// carries `SINT XOR MONOMON` through `U209D` — `MONOMON` is the machine's start-up input
    /// (<see cref="Monitor"/>), so on the colour tube the pin follows the line and on the SM124 it is
    /// the line's inverse — and <c>TAI</c> carries the line itself,
    /// eight shifts of the 74LS164 later (`U900` pin 13, `Q7`: 8 × 500 ns at `CLK2` = 4 µs =
    /// <see cref="TaiDelay"/> master ticks). The delayed edge is a **date**, not a lazy check: the delay
    /// is before `TAI`, so it belongs in the chip's deadline, and a chip that is asleep for 4 µs must
    /// still count.
    ///
    /// <para>
    /// The wire's value is the line's level, active low (`0` = a frame end is happening), the same
    /// convention <c>FDINT</c> uses on this tree. A second transition inside the 4 µs window replaces
    /// the first, because the 74LS164 is modelled as the one constant the study gives it
    /// (`research/standard-parts-implementation.md` §7) rather than as eight stages of state; the
    /// datasheet's own bound is that the input may change once every four timer clocks
    /// (~52 master ticks), and nothing on this board comes within three orders of magnitude.
    /// </para>
    /// </summary>
    bool SintTransition(bool level, long instant)
    {
        // The 480 ns `SINT` pulse only reaches `TAI`, through the 74LS164. The board's `GPIP7` XOR
        // takes the DMA sound channel's *active* level (`Wires.SoundActive`, driven by Sound), not
        // this pulse — Hatari's `DmaSnd_Update_XSINT_Line` and TOS 1.62's own VBL monitor check
        // (SCNTL bit 0 inversion) both say so (#758).
        if (level == _aTaiLevel)
        {
            return false;   // no transition on TAI: the shift register needs a level change
        }

        _aTaiLevel = level;

        // Eight stages, so eight transitions in flight: a ninth inside the 4 µs window is the one the
        // part loses (the datasheet's own bound is four timer clocks between changes, ~52 ticks).
        if (_tai.Count == TaiStages)
        {
            _tai.RemoveAt(0);
        }

        _tai.Add((instant + TaiDelay, level));
        return false;
    }

    /// <summary>The 74LS164's depth: eight stages, `Q0`–`Q7` (`U900` pin 13 is `Q7`).</summary>
    const int TaiStages = 8;

    /// <summary>
    /// The anchor `design/timers-and-events.md` §8 asks for — "every external level change, the instant
    /// a pending bit moves with no write to blame". Stamped with this chip's own clock (ADR 0008 §6), so
    /// it belongs to the wake that applied the record and never to a caller outside the chip.
    /// </summary>
    void AnchorPort(int bit) =>
        Anchor(Channels.Slot(4, "port"), (ushort)((LineLevels() << 8) | bit));

    /// <summary>Eight shifts at 2 MHz on the 32 MHz master: 8 × 32 × 500 ns = 128 ticks (design §10.1).</summary>
    const long TaiDelay = 128;

    /// <summary>
    /// One delayed <c>TAI</c> transition. The datasheet gives three things at once: the count pulse is
    /// "the active transition as defined by the associated Interrupt Channel's edge bit" — `AER` bit 4,
    /// because `TAI`'s channel is `I4` — the main counter decrements, and "the interrupt channel
    /// associated with the input (`I3` for `TBI` or `I4` for `TAI`) is allowed to function normally".
    /// That last clause is the documented cross-talk: the same transition sets the keyboard ACIA's
    /// channel 6 as well as Timer A's 13, and both come from one place here.
    /// </summary>
    void ApplyTaiEdge()
    {
        while (_tai.Count > 0 && _tai[0].Due <= Clock)
        {
            bool level = _tai[0].Level;
            _tai.RemoveAt(0);
            ApplyTaiTransition(level);
        }
    }

    /// <summary>One transition of `TAI`, the edge the shift register finally presents.</summary>
    void ApplyTaiTransition(bool level)
    {
        // Not in event count mode: TAI is not a timer input at all (the pulse-width modes are a ruling,
        // design §10) — and the port is where that bit lives, which is why the gate is `TACR`'s own.
        if (!IsEventField(_r[0x19] & 0x0F))
        {
            return;
        }

        // AER bit 4 selects the edge that counts, exactly as it selects I4's: the active transition is
        // the one whose new level equals the edge bit.
        if (level != (((_r[0x03] >> 4) & 0x01) != 0))
        {
            return;
        }

        TaiEdges++;                          // one count pulse, both of its effects in one place
        SetPending(GpipChannel(4), Clock);   // I4, the keyboard ACIA's channel 6
        CountTimerA(Clock);
    }

    /// <summary>
    /// One count pulse: the counter decrements and, counting through 01, reloads from `TADR` and sets
    /// source 13 (`IPRA` bit 5) — the shape <see cref="CountDe"/> has for Timer B, on slot 2 and source
    /// 13. The reload reads the register file *here*, which is what makes a data write against a
    /// running timer armed rather than applied (MC68901; design §6).
    /// </summary>
    void CountTimerA(long instant)
    {
        _aCounter--;
        if (_aCounter > 0)
        {
            return;
        }

        _aCounter = CountFromData(_r[0x1F]);
        TimerAExpiries++;
        Anchor(Channels.Slot(2, "timer A"), (ushort)instant);
        SetPending(13, instant);
    }

    /// <summary>
    /// A line changes level. The one entry every driver uses — the wires map into it, and the port's own
    /// tests drive it directly — so a pin change and a register write can never be confused again: "a
    /// write to the data register does not change an input buffer" (MC68901), and <see cref="Register"/>
    /// therefore re-evaluates without moving a pin.
    /// </summary>
    /// <returns>True when the line moved — a driver repeating its own level is not a transition, and
    /// the edge detector only sees the ones that are.</returns>
    public bool DrivePin(int bit, bool level, long instant)
    {
        byte mask = (byte)(1 << bit);

        // An output's bit is the data register's: the part drives the pin and a driver loses.
        if ((_r[0x05] & mask) != 0)
        {
            return false;
        }

        bool was = (_inputs & mask) != 0;
        _inputs = level ? (byte)(_inputs | mask) : (byte)(_inputs & ~mask);

        if (was == level)
        {
            return false;
        }

        EvaluateEdges(instant);
        return true;
    }

    void ApplySelect(ushort encoded)
    {
        int address = encoded & 0x3F;
        if (address == 0x3F)
        {
            return;   // a read select: nothing changes
        }
    }

    /// <summary>
    /// The level every line carries, and the datasheet's own multiplexer: the data register's bit for
    /// a pin <c>DDR</c> calls an output, the input buffer's level for the rest. "When the <c>GPIP</c>
    /// is read, data will be passed directly from the bits of the data register for pins which are
    /// defined as outputs" (MC68901), and "a write to the data register does not change an input
    /// buffer" — the sentence this model could not keep while one byte was both.
    /// </summary>
    /// <para>
    /// <b>The two halves are now two fields.</b> <c>_r[0x01]</c> is the latch a software write
    /// stores (<see cref="Register"/>), <c>_inputs</c> is the buffer a driver moves
    /// (<see cref="DrivePin"/>), and this line is the mux between them, sampled by every read and by
    /// the edge detector. The port therefore has the read-modify-write corner <c>#137</c> kept (a
    /// program reads the levels, writes them back, and <c>DDR</c> then drives them) *and* the
    /// datasheet's narrower statement — writing <c>$FF</c> to <c>GPIP</c> moves no input line.
    /// <c>#140</c> landed the second half once the two devices behind <c>GPIP5</c> could each retire
    /// what a poll waits for; the measurement that stopped it in <c>#137</c> is now the boot's
    /// <c>waits=</c> with no floppy retry loop in it.
    /// </para>
    byte LineLevels() => (byte)((_r[0x01] & _r[0x05]) | (_inputs & ~_r[0x05]));

    // ---- the register file ----------------------------------------------------------------
    /// <summary>
    /// One byte register access. <paramref name="offset"/> is the address's low byte
    /// (<c>$FFFA00</c> + offset); every register is at an odd address, because `RS1–RS5` carry `A1–A5`
    /// and `DS` is the lower strobe — the even lane is not the MFP's and the decode refuses it
    /// (`SystemControlUnit.AccessIo`, the decision #130's row 5 asked for).
    ///
    /// <para>
    /// <paramref name="instant"/> is the bus cycle's instant, never the chip's own clock: the System
    /// Control Unit answers an MFP cycle inside the CPU's exchange (a class-2 leaf), so this chip may
    /// still be suspended at an older instant when its register file changes. Stamping a counter's
    /// new deadline, or the <c>IRQ</c> it raises, with a stale clock would backdate a record and
    /// restart the 200 Hz tick from the wrong instant.
    /// </para>
    /// </summary>
    public ushort Register(int offset, ushort value, bool isWrite, long instant)
    {
        // D8 — the block at $FFFA30 is the model's own choice, stated as one (design §7): the board
        // does not decode it, the second MFP a TT carries sits at $FFFA80, and Hatari/Steem have no
        // mirror here. It is an *alias*, not a copy — the same register answers, so the port's
        // read-multiplexer answers there too — and it is kept because nothing in the corpus reaches
        // it and removing it would change no golden. Named divergence in io-widths-divergences.tsv.
        int addressed = offset & 0x3F;
        int index = addressed >= 0x31 && addressed <= 0x3F ? addressed - 0x30 : addressed;
        byte data = (byte)(value & 0xFF);

        CaptureCounters(instant, index);

        if (!isWrite)
        {
            return ReadRegister(index);
        }

        RegisterWrites++;
        Anchor(Channels.Slot(0, "register"), (ushort)((addressed << 8) | data));

        switch (index)
        {
            case 0x01:   // GPIP — the data register's latch; the pins move only where `DDR` says output
                _r[0x01] = data;
                EvaluateEdges(instant);
                return 0;

            case 0x03:   // AER
                _r[0x03] = data;
                EvaluateEdges(instant);
                return 0;

            case 0x05:   // DDR
                _r[0x05] = data;
                EvaluateEdges(instant);
                return 0;

            case 0x07:   // IERA — a zero bit clears the pending bit it disables
                _r[0x07] = data;
                _enabled = (ushort)((_enabled & 0x00FF) | (data << 8));
                _pending &= (ushort)(0x00FF | (data << 8));
                UpdateIrq(instant);
                return 0;

            case 0x09:   // IERB — same rule, low byte (datasheet §4.3.1; both oracles: IPR &= IER)
                // Enabling source 4 from disabled: roll Timer D's arithmetic phase up to now first,
                // so the date the wake list takes is the next real expiry from where the counter is.
                if ((data & 0x0010) != 0)
                {
                    CatchUpTimerD(instant);
                }

                _r[0x09] = data;
                _enabled = (ushort)((_enabled & 0xFF00) | data);
                _pending &= (ushort)(0xFF00 | data);
                UpdateIrq(instant);
                return 0;

            case 0x0B:   // IPRA: value = old & written (high byte of pending)
                _pending = (ushort)((_pending & 0x00FF) | (((_pending >> 8) & data) << 8));
                UpdateIrq(instant);
                return 0;

            case 0x0D:   // IPRB: value = old & written (low byte of pending)
                _pending = (ushort)((_pending & 0xFF00) | ((_pending & 0xFF) & data));
                UpdateIrq(instant);
                return 0;

            case 0x0F:   // ISRA: value = old & written (high byte of in-service)
                _inService = (ushort)((_inService & 0x00FF) | (((_inService >> 8) & data) << 8));
                UpdateIrq(instant);
                return 0;

            case 0x11:   // ISRB: value = old & written (low byte of in-service)
                _inService = (ushort)((_inService & 0xFF00) | ((_inService & 0xFF) & data));
                UpdateIrq(instant);
                return 0;

            case 0x13:   // IMRA
                _r[0x13] = data;
                _masked = (ushort)((_masked & 0x00FF) | (data << 8));
                UpdateIrq(instant);
                return 0;

            case 0x15:   // IMRB
                _r[0x15] = data;
                _masked = (ushort)((_masked & 0xFF00) | data);
                UpdateIrq(instant);
                return 0;

            case 0x17:   // VR
                _r[0x17] = data;
                if ((data & 0x08) == 0)
                {
                    // Datasheet §4.3.4: an in-service bit "is cleared whenever ... the S bit of the
                    // vector register is cleared". Chosen law: any write with S=0 clears ISRA/ISRB
                    // and re-evaluates IRQ (Steem iow.cpp:1660-1672; Hatari acts only on a 1→0
                    // transition, and clearing an already-zero S bit is harmless either way).
                    _inService = 0;
                    UpdateIrq(instant);
                }
                return 0;

            case 0x19:   // TACR — low nibble only: bits 7-5 read zero, bit 4 is RESET TAO (not retained)
                {
                    int oldField = _r[0x19] & 0x0F;
                    int newField = data & 0x0F;
                    _r[0x19] = (byte)newField;
                    if (oldField != newField)
                    {
                        UpdateTimerA(instant, oldField, newField);
                        UpdateIrq(instant);
                    }
                    return 0;
                }

            case 0x1B:   // TBCR — same mask and semantics as TACR
                {
                    int oldField = _r[0x1B] & 0x0F;
                    int newField = data & 0x0F;
                    _r[0x1B] = (byte)newField;
                    if (oldField != newField)
                    {
                        UpdateTimerB(instant, oldField, newField);
                        UpdateIrq(instant);
                    }
                    return 0;
                }

            case 0x1D:   // TCDCR — bits 7 and 3 unused (read zero); C is bits 6-4, D is bits 2-0
                {
                    CatchUpTimerD(instant);   // a disabled D's phase, before its control changes
                    int oldC = (_r[0x1D] >> 4) & 0x07;
                    int oldD = _r[0x1D] & 0x07;
                    _r[0x1D] = (byte)(data & 0x77);
                    int newC = (_r[0x1D] >> 4) & 0x07;
                    int newD = _r[0x1D] & 0x07;
                    if (oldC != newC || oldD != newD)
                    {
                        if (oldC != newC)
                        {
                            UpdateTimerC(instant, oldC, newC);
                        }

                        if (oldD != newD)
                        {
                            UpdateTimerD(instant, oldD, newD);
                        }

                        UpdateIrq(instant);
                    }
                    return 0;
                }

            case 0x1F:   // TADR
            case 0x21:   // TBDR
            case 0x23:   // TCDR
            case 0x25:   // TDDR
                // A data write while the timer runs "is not loaded into the timer until the timer
                // counts through 01 (hexadecimal)" (MC68901): it is *armed*, never applied. The
                // reload happens at the roll-over and re-reads the register there — `ExpireTimerC`,
                // `CountDe` — so the write takes effect where the datasheet puts it, on the period
                // that follows, without the model having to remember what the period "would" be.
                //
                // **A write while the timer is stopped loads the counter at once**, and the datasheet's
                // arming rule does not reach that case: with no prescaler the counter has no roll-over
                // to re-read the register at. TOS 1.62's own `settimer` is the witness —
                // `settim1` (`bios/chardev.S:879`) writes the timer's data register, reads it back and
                // branches to itself while the two differ, so a read answering the stale counter is a
                // boot that never leaves that loop (measured: TOS 1.62 at `$E038D6`, `tcdcr 00`,
                // `tcdr 00`, 3 million MFP writes and no desktop by frame 1 400). Hatari's four
                // handlers carry the same four conditions (`mfp.c`, `MFP_Timer*Data_WriteByte`).
                _r[index] = data;
                LoadStoppedCounter(index, data);
                return 0;

            case 0x29:   // UCR
            case 0x27:   // SCR
                _r[index] = data;
                return 0;

            case 0x2F:   // UDR — accepted and discarded
                _r[index] = data;
                return 0;
        }

        return 0;
    }

    /// <summary>
    /// A data-register write with the timer stopped loads that timer's counter immediately, and the
    /// read-back answers what was written. The four conditions are the four control registers' own
    /// "running" bits, one per timer: A and B are stopped when the whole control byte is zero, C when
    /// its three prescaler bits are (`TCDCR &amp; 0x70`), D when its three are (`TCDCR &amp; 0x07`).
    /// </summary>
    void LoadStoppedCounter(int index, byte data)
    {
        switch (index)
        {
            case 0x1F when (_r[0x19] & 0x0F) == 0:
                _aCounter = data;
                _aLatch = data;
                break;
            case 0x21 when (_r[0x1B] & 0x0F) == 0:
                _bCounter = data;
                _bLatch = data;
                break;
            case 0x23 when (_r[0x1D] & 0x70) == 0:
                _cCounter = data;
                _cLatch = data;
                break;
            case 0x25 when (_r[0x1D] & 0x07) == 0:
                _dCounter = data;
                _dLatch = data;
                break;
        }
    }

    /// <summary>
    /// The counters as this bus cycle's `DS` edge sees them: "the value of the counter which was
    /// captured on the last low-to-high transition of the `DS` pin" (MC68901 §6.2.1). The captured
    /// value is the **live main counter**, computed from the timer's deadline and divider at the bus
    /// cycle's own instant (datasheet §6.2.1; Hatari `MFP_ReadTimer_AB/CD` with `MFP_CYCLE_TO_REG`,
    /// Steem `CalcTimerCounter`) — not the reload value, which only changes at roll-over. One
    /// <see cref="Register"/> call is one `DS` cycle — the System Control Unit performs the access
    /// inside the CPU's exchange — so the capture is taken here, at the start of the call, and a read
    /// answers it. It is *not* taken by <see cref="RegisterFileAnswers"/>: that method is the
    /// witness's sampler, and a sampler that moved the latch would change the value it is measuring.
    /// </summary>
    void CaptureCounters(long instant, int index)
    {
        // Event-count timers change only on counted edges, and a stopped timer reads the main counter
        // its stop preserved. Timer D's latch is only ever observed by a TDDR read, so a disabled
        // Timer D is rolled to the access's own instant only on that register's DS edge — no other
        // MFP access pays its arithmetic (#738).
        _aLatch = LiveCounter(_aExpiry, instant, _aCounter, DelayDivider(_r[0x19] & 0x0F), IsEventField(_r[0x19] & 0x0F), _r[0x1F]);
        _bLatch = LiveCounter(_bExpiry, instant, _bCounter, DelayDivider(_r[0x1B] & 0x0F), IsEventField(_r[0x1B] & 0x0F), _r[0x21]);
        _cLatch = LiveCounter(_cExpiry, instant, _cCounter, Divider((_r[0x1D] >> 4) & 0x07), false, _r[0x23]);
        if (index == 0x25)
        {
            CatchUpTimerD(instant);
            _dLatch = LiveCounter(_dExpiry, instant, _dCounter, Divider(_r[0x1D] & 0x07), false, _r[0x25]);
        }
    }

    /// <summary>
    /// The remaining count a delay-mode timer carries at <paramref name="instant"/>: the ticks left
    /// to its deadline divided by the ticks one count takes (625/48 × divider), rounded up so a
    /// count in progress still reads one — the datasheet's main counter at the DS edge. An expiry
    /// that has already passed answers the reload value the roll-over put in the counter.
    /// </summary>
    static int LiveCounter(long expiry, long instant, int counter, int divider, bool eventMode, byte data)
    {
        if (eventMode || divider == 0 || expiry == long.MaxValue)
        {
            return counter;
        }

        long remaining = expiry - instant;
        if (remaining <= 0)
        {
            return data == 0 ? 256 : data;
        }

        long perCount = 625L * divider;   // ticks × 48 per main-counter count
        long counts = ((remaining * 48) + perCount - 1) / perCount;
        return (int)Math.Clamp(counts, 1, Math.Max(1, counter));
    }

    /// <summary>
    /// The register file's answer to a read. One register is not a store: a timer data register answers its
    /// counter as the last `DS` transition captured it (<see cref="CaptureCounters"/>).
    ///
    /// <para>
    /// **`GPIP`'s read is the multiplexer** (<see cref="LineLevels"/>): the data register's latch where
    /// `DDR` says output, the input buffer where it says input. The two halves were one byte until
    /// `#140`, and the reason was measured rather than assumed: answering the pins made EmuTOS's
    /// `timeout_gpip` (`bios/mfp.c`) wait on the FDC's real `INTRQ`, and the two devices behind
    /// `GPIP5` could not retire it — 1 600 frames without a desktop, against 602. The device answers
    /// landed first (`#140`: the FDC refuses on an empty drive, the ACSI probe reaches the port), and
    /// the pin followed them.
    /// </para>
    /// </summary>
    ushort ReadRegister(int index)
    {
        switch (index)
        {
            case 0x01: return LineLevels();
            case 0x03: return _r[0x03];
            case 0x05: return _r[0x05];
            case 0x07:
            case 0x09:
            case 0x13:
            case 0x15:
            case 0x17:
                return _r[index];
            case 0x0B: return (byte)(_pending >> 8);    // IPRA — derived from the one pending word
            case 0x0D: return (byte)_pending;           // IPRB
            case 0x0F: return (byte)(_inService >> 8);  // ISRA — derived from the one in-service word
            case 0x11: return (byte)_inService;         // ISRB
            case 0x19:
            case 0x1B:
            case 0x1D:
                return _r[index];
            case 0x1F: return (byte)_aLatch;   // Timer A's own counter — the lie #136 left standing
            case 0x21: return (byte)_bLatch;
            case 0x23: return (byte)_cLatch;
            case 0x25: return (byte)_dLatch;
            case 0x2B: return 0x00;              // RSR: no received byte, no overrun
            case 0x2D: return 0x80;              // TSR: transmitter empty
            case 0x2F: return 0x00;              // UDR
        }

        return _r[index];
    }

    // ---- the counters ---------------------------------------------------------------------

    static int Divider(int field) => field switch
    {
        0 => 0,       // stopped
        1 => 4,
        2 => 10,
        3 => 16,
        4 => 50,
        5 => 64,
        6 => 100,
        7 => 200,
        _ => 0,
    };

    static int CountFromData(byte data) => data == 0 ? 256 : data;

    /// <summary>
    /// Whether a timer control field selects event-count mode: exact 8 only. Both oracles model only
    /// exactly 0x08 as event count and fold the pulse-width controls 9–15 into delay mode using the
    /// low three bits as the divider (Hatari MFP_StartTimer_AB clears bit 3 when TimerControl &gt; 8;
    /// Steem masks the field with MFP_TIMER_DELAY_MASK = 7); true pulse-width measurement remains
    /// not modelled (design §10.7).
    /// </summary>
    static bool IsEventField(int field) => field == 0x08;

    /// <summary>The prescaler divider for a delay-mode control field: the three low bits, 0 stopped.</summary>
    static int DelayDivider(int field) => field == 0 ? 0 : Divider(field & 0x07);

    /// <summary>Arms a delay-mode timer from <paramref name="count"/> main-counter counts.</summary>
    static long ArmDelay(long instant, int count, int divider, ref long remainder)
    {
        remainder = 0;
        long ticks = MfpClock.TicksFor((long)count * divider, ref remainder);
        return instant + Math.Max(1, ticks);
    }

    // ---- per-timer control writes (datasheet §6.2.2; Hatari mfp.c:3176/3238-3330, Steem mfp.cpp:153) ----

    /// <summary>
    /// A TACR field changed. An unchanged write never reaches here (do nothing). A stop captures the
    /// live main counter and drops the prescaler residual (datasheet §6.2.2); a start from stopped
    /// continues from that preserved counter; a change while running is the model's clean restart
    /// from the data register (design §10.8). Timer B/C/D are untouched.
    /// </summary>
    void UpdateTimerA(long instant, int oldField, int newField)
    {
        bool wasEvent = IsEventField(oldField);
        bool isEvent = IsEventField(newField);

        if (newField == 0)
        {
            if (!wasEvent && oldField != 0)
            {
                _aCounter = LiveCounter(_aExpiry, instant, _aCounter, DelayDivider(oldField), false, _r[0x1F]);
                _aRemainder = 0;   // residual prescaler count is lost on stop
            }

            _aExpiry = long.MaxValue;
            return;
        }

        if (isEvent)
        {
            _aCounter = CountFromData(_r[0x1F]);
            _aExpiry = long.MaxValue;
            _aRemainder = 0;
            _tai.Clear();   // a delayed TAI edge from the mode just left must not fire into this one
            return;
        }

        if (oldField == 0)
        {
            _aCounter = _aCounter == 0 ? 256 : _aCounter;
        }
        else
        {
            _aCounter = CountFromData(_r[0x1F]);
            if (wasEvent)
            {
                _tai.Clear();
            }
        }

        _aExpiry = ArmDelay(instant, _aCounter, DelayDivider(newField), ref _aRemainder);
    }

    /// <summary>Timer B's control change — the same law as <see cref="UpdateTimerA"/>.</summary>
    void UpdateTimerB(long instant, int oldField, int newField)
    {
        bool wasEvent = IsEventField(oldField);
        bool isEvent = IsEventField(newField);

        if (newField == 0)
        {
            if (!wasEvent && oldField != 0)
            {
                _bCounter = LiveCounter(_bExpiry, instant, _bCounter, DelayDivider(oldField), false, _r[0x21]);
                _bRemainder = 0;
            }

            _bExpiry = long.MaxValue;
            return;
        }

        if (isEvent)
        {
            _bCounter = CountFromData(_r[0x21]);
            _bExpiry = long.MaxValue;
            _bRemainder = 0;
            return;
        }

        if (oldField == 0)
        {
            _bCounter = _bCounter == 0 ? 256 : _bCounter;
        }
        else
        {
            _bCounter = CountFromData(_r[0x21]);
        }

        _bExpiry = ArmDelay(instant, _bCounter, DelayDivider(newField), ref _bRemainder);
    }

    /// <summary>Timer C's control change — prescaler only, no event mode.</summary>
    void UpdateTimerC(long instant, int oldField, int newField)
    {
        if (newField == 0)
        {
            if (oldField != 0)
            {
                _cCounter = LiveCounter(_cExpiry, instant, _cCounter, Divider(oldField), false, _r[0x23]);
                _cRemainder = 0;
            }

            _cExpiry = long.MaxValue;
            return;
        }

        _cCounter = oldField == 0 ? (_cCounter == 0 ? 256 : _cCounter) : CountFromData(_r[0x23]);
        _cExpiry = ArmDelay(instant, _cCounter, Divider(newField), ref _cRemainder);
    }

    /// <summary>Timer D's control change — prescaler only, the same law as <see cref="UpdateTimerC"/>.</summary>
    void UpdateTimerD(long instant, int oldField, int newField)
    {
        if (newField == 0)
        {
            if (oldField != 0)
            {
                _dCounter = LiveCounter(_dExpiry, instant, _dCounter, Divider(oldField), false, _r[0x25]);
                _dRemainder = 0;
            }

            _dExpiry = long.MaxValue;
            return;
        }

        _dCounter = oldField == 0 ? (_dCounter == 0 ? 256 : _dCounter) : CountFromData(_r[0x25]);
        _dExpiry = ArmDelay(instant, _dCounter, Divider(newField), ref _dRemainder);
    }

    /// <summary>
    /// Timer A's interval expiry — Timer B's shape on slot 2 and source 13 (`IPRA` bit 5): the counter
    /// that expired is anchored, the pending bit is set, and the next period is armed from the data
    /// register with the 625/48 carry kept (design §3, §8).
    ///
    /// <para>
    /// This board runs A in event count mode (TOS never uses the timer at all), so the row is the mode
    /// table's promise rather than the boot's: a program that writes `TACR = 0x01` clocks Timer A from
    /// the prescaler, and a period computed but never awaited is #136's bug for the third time.
    /// </para>
    /// </summary>
    void ExpireTimerA()
    {
        TimerAExpiries++;
        Anchor(Channels.Slot(2, "timer A"), (ushort)_aCounter);
        SetPending(13, Clock);

        int aDivider = DelayDivider(_r[0x19] & 0x0F);
        if (aDivider == 0)
        {
            _aExpiry = long.MaxValue;   // stopped between the arm and the expiry: nothing to re-arm
            return;
        }

        _aCounter = CountFromData(_r[0x1F]);
        long ticks = MfpClock.TicksFor((long)_aCounter * aDivider, ref _aRemainder);
        _aExpiry = Clock + Math.Max(1, ticks);
    }

    /// <summary>
    /// Timer B's own expiry — the same three steps as Timer C's, on source 8 and slot 3 (the slot the
    /// `DE` count path already uses): the counter that expired is anchored, the pending bit is set, and
    /// the next period is armed from the data register with the 625/48 carry kept.
    ///
    /// <para>
    /// It exists because `nextDeadline` is "the minimum over the counters that can assert a pending bit
    /// — A, B and C" (§2, §8): a register file whose `TBCR` mode table is the datasheet's, and whose
    /// `TADR…TDDR` writes branch on bit 3, cannot compute a period and then never await it.
    /// </para>
    /// </summary>
    void ExpireTimerB()
    {
        TimerBExpiries++;
        Anchor(Channels.Slot(3, "timer B"), (ushort)_bCounter);
        SetPending(8, Clock);

        int bDivider = DelayDivider(_r[0x1B] & 0x0F);
        if (bDivider == 0)
        {
            _bExpiry = long.MaxValue;   // stopped between the arm and the expiry: nothing to re-arm
            return;
        }

        _bCounter = CountFromData(_r[0x21]);
        long ticks = MfpClock.TicksFor((long)_bCounter * bDivider, ref _bRemainder);
        _bExpiry = Clock + Math.Max(1, ticks);
    }

    void ExpireTimerC()
    {
        TimerCExpiries++;
        Anchor(Channels.Slot(1, "timer C"), (ushort)_cCounter);
        SetPending(5, Clock);

        // The roll-over is where an armed data write takes effect: the counter reloads from the
        // register file, so the period that follows is whatever TCDR holds *now* — the datasheet's
        // "loaded into the timer until the timer counts through 01".
        int cDivider = Divider((_r[0x1D] >> 4) & 0x07);
        _cCounter = CountFromData(_r[0x23]);
        long ticks = MfpClock.TicksFor((long)_cCounter * cDivider, ref _cRemainder);
        _cExpiry = Clock + Math.Max(1, ticks);
    }

    /// <summary>
    /// A Timer D interval expiry — Timer C's shape on source 4 (`IPRB` bit 4) and channel `timer D`.
    /// Reached only while source 4 is enabled (a date exists only then), so this is the one place an
    /// expiry is an event: counted, anchored, and offered to the pending bit.
    /// </summary>
    void ExpireTimerD()
    {
        TimerDExpiries++;
        Anchor(Channels.TimerD, (ushort)_dCounter);
        SetPending(4, Clock);

        int dDivider = Divider(_r[0x1D] & 0x07);
        if (dDivider == 0)
        {
            _dExpiry = long.MaxValue;   // stopped between the arm and the expiry: nothing to re-arm
            return;
        }

        _dCounter = CountFromData(_r[0x25]);
        long ticks = MfpClock.TicksFor((long)_dCounter * dDivider, ref _dRemainder);
        _dExpiry = Clock + Math.Max(1, ticks);
    }

    /// <summary>
    /// A disabled Timer D's rollovers, rolled forward arithmetically to <paramref name="instant"/>.
    /// No anchor, no pending, no wake, no `TimerDExpiries` entry: source 4 latches nothing while
    /// disabled (SetPending's rule) and enabling it later cannot resurrect a past expiry, so the
    /// counter's phase is the only thing that has to stay exact — and it is what the next `TDDR`
    /// read and the next enable see. Closed form, so a quiet timer costing thousands of rollovers a
    /// frame costs one division at the access instead of thousands of wakes (#738).
    /// </summary>
    void CatchUpTimerD(long instant)
    {
        if (TimerDEnabled || _dExpiry == long.MaxValue || instant < _dExpiry)
        {
            return;
        }

        int dDivider = Divider(_r[0x1D] & 0x07);
        if (dDivider == 0)
        {
            _dExpiry = long.MaxValue;
            return;
        }

        // The period that ends at _dExpiry used _dCounter; every later one reloads from TDDR, which
        // no write has changed since the last catch-up (Register captures before it stores).
        int nextCount = CountFromData(_r[0x25]);
        long clocksPerPeriod = (long)nextCount * dDivider;
        long scaledPerPeriod = clocksPerPeriod * MfpClock.TicksNumerator;

        long elapsed = instant - _dExpiry;
        long rem = _dRemainder;
        // m = largest n with floor((n*P + rem)/48) <= elapsed (P = scaledPerPeriod); then the whole
        // periods that passed after the due expiry have advanced the phase by that many periods.
        long m = ((elapsed + 1) * MfpClock.TicksDenominator - 1 - rem) / scaledPerPeriod;
        if (m < 0)
        {
            m = 0;
        }

        long scaled = m * scaledPerPeriod + rem;
        long whole = scaled / MfpClock.TicksDenominator;
        _dRemainder = scaled % MfpClock.TicksDenominator;
        _dCounter = nextCount;

        long ticks = MfpClock.TicksFor(clocksPerPeriod, ref _dRemainder);
        _dExpiry = _dExpiry + whole + Math.Max(1, ticks);
    }

    /// <summary>A <c>DE</c> record: Timer B's event input (crossings.md §2, one count per active line).</summary>
    public void CountDe(long instant)
    {
        DeCounts++;

        if (!IsEventField(_r[0x1B] & 0x0F))
        {
            return;
        }

        _bCounter--;
        if (_bCounter <= 0)
        {
            _bCounter = CountFromData(_r[0x21]);
            TimerBExpiries++;
            Anchor(Channels.Slot(3, "timer B"), (ushort)instant);
            SetPending(8, instant);
        }
    }

    // ---- the event selector ---------------------------------------------------------------

    void SetPending(int source, long instant)
    {
        int bit = source >= 8 ? source - 8 : source;
        ushort set = (ushort)(source >= 8 ? (1 << (8 + bit)) : (1 << bit));

        // Datasheet §4.3.1: "a disabled channel is completely inactive; interrupts received on the
        // channel are ignored by the MFP". Both oracles set the pending bit only inside the channel's
        // enable test (Hatari MFP_InputOnChannel, Steem GetInterrupt), so an event on a disabled
        // channel is not latched and cannot be resurrected by a later IER write.
        if ((_enabled & set) == 0)
        {
            return;
        }

        if ((_pending & set) != 0)
        {
            return;
        }

        _pending |= set;

        if (!_irqAsserted && (Connected() & set) != 0)
        {
            Anchor(Channels.Slot(5, "IRQ"), (ushort)source);
        }

        UpdateIrq(instant);
    }

    void ClearPending(int source)
    {
        int bit = source >= 8 ? source - 8 : source;
        ushort clear = (ushort)(source >= 8 ? (1 << (8 + bit)) : (1 << bit));
        _pending &= (ushort)~clear;
    }

    /// <summary>
    /// pending ∧ IER ∧ IMR — the candidates, before the in-service filter.
    ///
    /// <para>
    /// <b>IMR is a second enable, not a mask</b>, whatever its name suggests. Two independent
    /// witnesses: EmuTOS's <c>enable_mfp_interrupt</c> sets <i>both</i> the IER and the IMR bit
    /// (<c>mfp-&gt;ierb |= mask; mfp-&gt;imrb |= mask;</c>), and Hatari's <c>MFP_UpdateIRQ</c> tests
    /// <c>(IPRA &amp; IMRA) | (IPRB &amp; IMRB)</c> before asking which source is selected. Requiring the
    /// IMR bit to be <i>clear</i> — which is what this chip did until the boot stopped here — makes
    /// every interrupt the ROM enables permanently invisible: Timer C expired four times a frame and
    /// <c>IRQ</c> never once went low, so <c>hz_200</c> stayed 0 and the BIOS's ACSI wait loop in
    /// <c>acsi_begin()</c> spun on <c>hz_200 &lt; next_acsi_time</c> forever.
    /// </para>
    /// </summary>
    ushort Connected() => (ushort)(_pending & _enabled & _masked);

    /// <summary>
    /// The selected source: the highest-numbered candidate with no source numbered at or above it in
    /// service. The number <i>is</i> the priority, so no table is written down.
    /// </summary>
    int Selected()
    {
        ushort candidates = Connected();
        if (candidates == 0)
        {
            return -1;
        }

        for (int source = 15; source >= 0; source--)
        {
            int bit = source >= 8 ? source - 8 : source;
            ushort mask = (ushort)(source >= 8 ? (1 << (8 + bit)) : (1 << bit));
            if ((candidates & mask) == 0)
            {
                continue;
            }

            bool blocked = false;
            for (int other = source; other <= 15; other++)
            {
                int otherBit = other >= 8 ? other - 8 : other;
                ushort otherMask = (ushort)(other >= 8 ? (1 << (8 + otherBit)) : (1 << otherBit));
                if ((_inService & otherMask) != 0)
                {
                    blocked = true;
                    break;
                }
            }

            if (!blocked)
            {
                return source;
            }
        }

        return -1;
    }

    void UpdateIrq(long instant)
    {
        bool asserted = Selected() >= 0;
        if (asserted == _irqAsserted)
        {
            return;
        }

        _irqAsserted = asserted;
        if (asserted)
        {
            IrqAssertions++;
        }

        Write(instant, Wires.Irq, 0x0001, (ushort)(asserted ? 0 : 1));   // active low
        _scu.SetMfpInterrupt(asserted, instant);
    }

    /// <summary>
    /// The acknowledge instant: the vector byte names the source selected <i>now</i>; pending clears and
    /// in-service is set here, never at <c>RTE</c> (ADR 0013).
    /// </summary>
    public bool TryVector(long instant, out byte vector)
    {
        int source = Selected();
        if (source < 0)
        {
            StaleAcknowledges++;
            vector = 24;
            return false;
        }

        vector = (byte)((_r[0x17] & 0xF0) + source);
        ClearPending(source);

        if ((_r[0x17] & 0x08) != 0)
        {
            int bit = source >= 8 ? source - 8 : source;
            _inService |= (ushort)(source >= 8 ? (1 << (8 + bit)) : (1 << bit));
        }

        ExecutedAcknowledges++;
        Anchor(Channels.Slot(6, "acknowledge"), (ushort)((source << 8) | vector));
        UpdateIrq(instant);
        return true;
    }

    /// <summary>The GPIP line levels — the multiplexer's answer, sampled, never a wake.</summary>
    public byte Gpip => LineLevels();

    // ---- the witness's window (#132) -------------------------------------------------------
    /// <summary>
    /// The chip's counters as one value, for the per-wake trace. The expiries are here because a wake's
    /// <c>nextDeadline</c> is only their minimum: a change that moves one timer's date while another's is
    /// earlier moves nothing the engine can see, and that is exactly the kind of fact this instrument
    /// exists to make visible. <c>ARemainder</c> and <c>CRemainder</c> are the 625/48 carries in 1/48
    /// tick — printed because a rounding change and a behaviour change would otherwise read the same.
    /// <c>Pins</c> and <c>Latch</c> are the port's two halves, and <c>AEdge</c> the delayed transition the
    /// 74LS164 has in flight.
    /// </summary>
    public readonly record struct TraceSample(
        int TimerA, int TimerB, int TimerC, int TimerD,
        long AExpiry, long AEdge, long CExpiry, long DExpiry, long BExpiry, long ARemainder, long CRemainder,
        byte Lines, ushort Pending, ushort Enabled, ushort Masked, ushort InService, bool Irq);

    public TraceSample Sample() =>
        new(_aCounter, _bCounter, _cCounter, _dCounter,
            _aExpiry, NextTaiEdge, _cExpiry, TimerDEnabled ? _dExpiry : long.MaxValue, _bExpiry, _aRemainder, _cRemainder,
            LineLevels(), _pending, _enabled, _masked, _inService, _irqAsserted);

    /// <summary>
    /// The register file's answers at an instant: what a read of each of the 64 addresses would answer,
    /// taken from the chip's own read path and appended to no log. This is the one register file small
    /// enough to print whole, so the grid prints it whole — 128 hex characters a sample.
    /// </summary>
    public string RegisterFileAnswers()
    {
        Span<byte> file = stackalloc byte[0x40];
        for (int index = 0; index < file.Length; index++)
        {
            file[index] = (byte)ReadRegister(index);
        }

        return Convert.ToHexString(file).ToLowerInvariant();
    }

    /// <summary>The same answers, folded — the grid's comparable word, beside the hex.</summary>
    public ulong RegistersFold()
    {
        ulong fold = TraceFold.Offset;
        for (int index = 0; index < 0x40; index++)
        {
            fold = TraceFold.Mix(fold, (byte)ReadRegister(index));
        }

        return fold;
    }

    /// <summary>
    /// The datasheet's channel map: `GPIP` bit *n* is source *n* only for *n* ≤ 3 — the port's pins
    /// are wired to the sources they serve, not numbered in order. The eight entries are the table
    /// itself, not a rule: channels 0–3 are `GPIP0`–`3`, then `GPIP4`→6, `GPIP5`→7, `GPIP6`→14 and
    /// `GPIP7`→15, because the four USART channels take 9–12 and the timer channels 4, 5, 8 and 13.
    ///
    /// <para>
    /// The board behind each entry (`research/standard-parts-implementation.md` §3.1): `GPIP4` is the
    /// two ACIAs' `IRQ` tied together, `GPIP5` is `FDINT`+`HDINT` on one line, `GPIP6` is RS-232 `RI`,
    /// and `GPIP7` is `SINT` XOR `MONOMON` through a real 74LS86 (`U209D`). Named for what the
    /// datasheet calls it so #137 can call it for the event-count cross-talk: the same transition that
    /// counts for Timer A also drives `I4`, the keyboard ACIA's channel 6.
    /// </para>
    /// </summary>
    static int GpipChannel(int bit) => bit switch
    {
        0 => 0,
        1 => 1,
        2 => 2,
        3 => 3,
        4 => 6,
        5 => 7,
        6 => 14,
        _ => 15,
    };

    /// <summary>
    /// The edge detector, one XOR per input pin: "an exclusive-OR gate whose inputs are the edge bit
    /// and the input buffer" (MC68901). The interrupt is therefore the XOR's **falling** edge — the pin
    /// reaching the level its `AER` bit programs — and never the equality itself. Two consequences the
    /// datasheet states: a write that changes nothing produces no transition, and a write to `AER`
    /// itself "may cause an interrupt-producing transition" because it moves one of the gate's inputs
    /// (with the pin low, `AER` 1 → 0 is a fall on every channel whose edge bit it lowers).
    ///
    /// <para>
    /// **The input buffer is the pin, not the data register.** Before #137 `GPIP`'s data register stood
    /// in for both, so a `GPIP` write moved inputs and fired edges the silicon cannot produce: "a write
    /// to the data register does not change an input buffer". The level compared here is
    /// <see cref="LineLevels"/>, the register whose input bits a driver writes (<see cref="DrivePin"/>).
    /// </para>
    ///
    /// <para>
    /// One model choice, because the datasheet is silent: a pin that *becomes* an input on a `DDR`
    /// write has no previous XOR to fall from — it was an output a moment ago — so the model takes its
    /// previous state to be its state at that write and a `DDR` write cannot fire. (The alternative,
    /// carrying the XOR from while the pin was an output, fires seven of the eight on the tied lines'
    /// idle image; `design/timers-and-events.md` §7 records the choice.)
    /// </para>
    /// </summary>
    void EvaluateEdges(long instant)
    {
        ushort level = LineLevels();
        ushort aer = (ushort)(_r[0x03] & 0xFF);
        ushort ddr = (ushort)(_r[0x05] & 0xFF);
        ushort inputs = (ushort)(~ddr & 0xFF);
        ushort now = (ushort)((level ^ aer) & inputs);

        for (int bit = 0; bit < 8; bit++)
        {
            int mask = 1 << bit;
            if ((inputs & mask) == 0 || (_xorInputs & mask) == 0)
            {
                continue;
            }

            if ((_xorPrev & mask) != 0 && (now & mask) == 0)
            {
                SetPending(GpipChannel(bit), instant);
            }
        }

        _xorPrev = now;
        _xorInputs = inputs;
    }
}
