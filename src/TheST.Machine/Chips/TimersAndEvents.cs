namespace TheST.Machine.Chips;

/// <summary>
/// The Timers and events chip — the MFP (design/timers-and-events.md, ADR 0013). Four counters on the
/// 2.4576 MHz crystal, the event selector over sixteen sources, and one <c>IRQ</c> line into the System
/// Control Unit.
///
/// Its wakes are the counters' expiries (dates it computes itself), the register selects it answers (a
/// subscription on <c>MFPCS</c>) and its event inputs that have a driver — <c>DE</c>, which Timer B
/// counts. An input is an arm, never a cursor it advances itself (#50).
/// </summary>
public sealed class TimersAndEvents : Chip
{
    readonly Machine _machine;
    readonly SystemControlUnit _scu;

    readonly byte[] _r = new byte[0x40];      // the byte register file, index = low address byte

    // counters
    long _cExpiry = long.MaxValue;
    long _dExpiry = long.MaxValue;    // Timer D arms nothing while the USART is a stub (ADR 0013, #63)
    long _cRemainder;
    long _bRemainder;
    int _cCounter;
    int _dCounter;
    int _bCounter;

    // the counters as the last bus cycle saw them — the DS latch (see `CaptureCounters`)
    int _bLatch;
    int _cLatch;
    int _dLatch;

    // the edge detector's previous state: `GPIP ⊕ AER` over the pins that were inputs
    ushort _xorPrev;
    ushort _xorInputs;

    // the event selector
    ushort _pending;      // IPRA in the high byte, IPRB in the low byte
    ushort _enabled;      // IERA/IERB
    ushort _masked;       // IMRA/IMRB
    ushort _inService;    // ISRA/ISRB

    bool _irqAsserted;
    long _selectSeq = long.MinValue;

    // ---- reported, never gated -----------------------------------------------------------
    public long TimerCExpiries { get; private set; }
    public long TimerBExpiries { get; private set; }
    public long IrqAssertions { get; private set; }
    public long ExecutedAcknowledges { get; private set; }
    public long StaleAcknowledges { get; private set; }
    public long RegisterWrites { get; private set; }
    public long DeCounts { get; private set; }

    public TimersAndEvents(Engine engine, int id, Machine machine, SystemControlUnit scu)
        : base(engine, id, "TimersAndEvents")
    {
        _machine = machine;
        _scu = scu;
        Reset();
    }

    public void Reset()
    {
        Array.Clear(_r);
        _r[0x05] = 0x00;      // DDR: all inputs
        _r[0x01] = 0xFB;      // GPIP: the tied lines read inactive-high
        _r[0x03] = 0x00;      // AER
        _pending = 0;
        _enabled = 0;
        _masked = 0;
        _inService = 0;
        _irqAsserted = false;
        _cExpiry = long.MaxValue;
        _dExpiry = long.MaxValue;
        _bExpiry = long.MaxValue;
        _bCounter = 0;
        _bLatch = 0;
        _cLatch = 0;
        _dLatch = 0;
        _xorPrev = (ushort)(_r[0x01] ^ _r[0x03]);
        _xorInputs = (ushort)(~_r[0x05] & 0xFF);
    }

    public void Launch()
    {
        _ = Run();
    }

    async ValueTask Run()
    {
        while (true)
        {
            ValueLog select = Engine.Log(Wires.MfpSelect);
            int index = select.IndexAfter(_selectSeq);

            if (index >= 0 && index < select.Count && select[index].Instant <= Clock)
            {
                _selectSeq = select[index].Seq;
            }

            if (Clock >= _bExpiry)
            {
                ExpireTimerB();
            }

            if (Clock >= _cExpiry)
            {
                ExpireTimerC();
            }

            CountEventRecords();

            // nextDeadline is the minimum over the counters that can assert a pending bit — A, B and C
            // (design §2 and §8). Timer D is arithmetic by ruling (ADR 0013 §4), so it is not here.
            await WaitFor(Math.Min(_bExpiry, Math.Min(_cExpiry, _dExpiry)), Wires.MfpSelect, _selectSeq, Wires.De, _deSeq);
        }
    }

    // Both cursors are sequence numbers, never indices: a ring discards records from the oldest end,
    // so an index saved across a suspension names a different record — or no record at all — once the
    // head has moved (it threw IndexOutOfRange on the DE log).
    long _deSeq = long.MinValue;
    long _sintSeq = long.MinValue;

    /// <summary>
    /// Counts the event records the chip woke for: <c>DE</c> (Timer B's input, <c>TBI</c>) and
    /// <c>SINT</c> (source 15).
    ///
    /// <para>
    /// <c>DE</c> is an **arm** of this chip's wake (<see cref="Run"/>), because the catalogue says so
    /// (<c>crossings.md</c> §2, second subscriber, class 1) and because the alternative lost counts
    /// silently: read as a cursor advanced only when the chip is awake, a stopped timer let it sit for
    /// frames while the beam kept writing 400 <c>DE</c> records, and the scan then restarted at the
    /// window's oldest record instead of answering "nothing" (#43's assertion 8 found it, #50 removed
    /// the need for the deeper window it had been given). The cursor stays, because it is what makes
    /// the count once per assert edge: a wake can find the record that fired it already counted.
    /// </para>
    ///
    /// <para>
    /// <c>SINT</c> is still read this way, and legitimately: Sound is a stub, so the wire has no
    /// driver and no records, and arming it would register a subscription on every resume to wake
    /// nothing. It becomes an arm — the same three-line change — the day Sound drives frame ends, and
    /// until then assertion 8 is what says if a cursor fell behind.
    /// </para>
    /// </summary>
    void CountEventRecords()
    {
        ValueLog de = Engine.Log(Wires.De);
        for (int index = de.IndexAfter(_deSeq); index >= 0 && index < de.Count; index = de.IndexAfter(_deSeq))
        {
            Record record = de[index];
            if (record.Instant > Clock)
            {
                break;
            }

            if ((record.Value & 0x0001) != 0)
            {
                CountDe(record.Instant);
            }

            _deSeq = record.Seq;
        }

        ValueLog sint = Engine.Log(Wires.SoundFrameEnd);
        for (int index = sint.IndexAfter(_sintSeq); index >= 0 && index < sint.Count; index = sint.IndexAfter(_sintSeq))
        {
            Record record = sint[index];
            if (record.Instant > Clock)
            {
                break;
            }

            SignalCompletion(15, record.Instant);
            _sintSeq = record.Seq;
        }
    }

    void ApplySelect(ushort encoded)
    {
        int address = encoded & 0x3F;
        if (address == 0x3F)
        {
            return;   // a read select: nothing changes
        }
    }

    // ---- the register file ----------------------------------------------------------------
    /// <summary>
    /// One byte register access. <paramref name="offset"/> is the address's low byte
    /// (<c>$FFFA00</c> + offset); every register is at an odd address and the even ones alias.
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
        int index = offset & 0x3F;
        byte data = (byte)(value & 0xFF);

        CaptureCounters();

        if (!isWrite)
        {
            return ReadRegister(index);
        }

        RegisterWrites++;
        Anchor(Channels.Slot(0, "register"), (ushort)((index << 8) | data));

        switch (index)
        {
            case 0x01:   // GPIP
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

            case 0x07:   // IERA — clears the pending bits it disables
                _r[0x07] = data;
                _enabled = (ushort)((_enabled & 0x00FF) | (data << 8));
                _pending = (ushort)(_pending & (ushort)~((data ^ 0xFF) << 8));
                UpdateIrq(instant);
                return 0;

            case 0x09:   // IERB
                _r[0x09] = data;
                _enabled = (ushort)((_enabled & 0xFF00) | data);
                _pending &= (ushort)(0xFF00 | (data ^ 0xFF));
                UpdateIrq(instant);
                return 0;

            case 0x0B:   // IPRA: value = old & written
                _r[0x0B] = (byte)(_r[0x0B] & data);
                _pending = (ushort)((_pending & 0x00FF) | (_r[0x0B] << 8));
                UpdateIrq(instant);
                return 0;

            case 0x0D:   // IPRB
                _r[0x0D] = (byte)(_r[0x0D] & data);
                _pending = (ushort)((_pending & 0xFF00) | _r[0x0D]);
                UpdateIrq(instant);
                return 0;

            case 0x0F:   // ISRA
                _r[0x0F] = (byte)(_r[0x0F] & data);
                _inService = (ushort)((_inService & 0x00FF) | (_r[0x0F] << 8));
                UpdateIrq(instant);
                return 0;

            case 0x11:   // ISRB
                _r[0x11] = (byte)(_r[0x11] & data);
                _inService = (ushort)((_inService & 0xFF00) | _r[0x11]);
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
                return 0;

            case 0x19:   // TACR
            case 0x1B:   // TBCR
            case 0x1D:   // TCDCR
                _r[index] = data;
                RestartCounters(instant);
                return 0;

            case 0x1F:   // TADR
            case 0x21:   // TBDR
            case 0x23:   // TCDR
            case 0x25:   // TDDR
                // A data write while the timer runs "is not loaded into the timer until the timer
                // counts through 01 (hexadecimal)" (MC68901): it is *armed*, never applied. The
                // reload happens at the roll-over and re-reads the register there — `ExpireTimerC`,
                // `CountDe` — so the write takes effect where the datasheet puts it, on the period
                // that follows, without the model having to remember what the period "would" be.
                _r[index] = data;
                return 0;

            case 0x29:   // UCR
            case 0x27:   // SCR
                _r[index] = data;
                return 0;

            case 0x2F:   // UDR — accepted and discarded
                _r[index] = data;
                return 0;
        }

        if (index >= 0x31 && index <= 0x3F)
        {
            _r[index - 0x30] = data;    // the block is mirrored at $FFFA30
        }

        return 0;
    }

    /// <summary>
    /// The counters as the bus cycle sees them: "the value of the counter which was captured on the
    /// last low-to-high transition of the `DS` pin" (MC68901). One <see cref="Register"/> call is one
    /// `DS` cycle — the System Control Unit performs the access inside the CPU's exchange — so the
    /// capture is taken here, at the start of the call, and a read answers it. It is *not* taken by
    /// <see cref="RegisterFileAnswers"/>: that method is the witness's sampler, and a sampler that
    /// moved the latch would change the value it is measuring.
    /// </summary>
    void CaptureCounters()
    {
        _bLatch = _bCounter;
        _cLatch = _cCounter;
        _dLatch = _dCounter;
    }

    ushort ReadRegister(int index)
    {
        switch (index)
        {
            case 0x01: return _r[0x01];
            case 0x03: return _r[0x03];
            case 0x05: return _r[0x05];
            case 0x07:
            case 0x09:
            case 0x0B:
            case 0x0D:
            case 0x0F:
            case 0x11:
            case 0x13:
            case 0x15:
            case 0x17:
                return _r[index];
            case 0x19:
            case 0x1B:
            case 0x1D:
                return _r[index];
            case 0x1F: return (byte)_cCounter;   // Timer A's live counter
            case 0x21: return (byte)_bLatch;
            case 0x23: return (byte)_cLatch;
            case 0x25: return (byte)_dLatch;
            case 0x2B: return 0x00;              // RSR: no received byte, no overrun
            case 0x2D: return 0x80;              // TSR: transmitter empty
            case 0x2F: return 0x00;              // UDR
        }

        if (index >= 0x31 && index <= 0x3F)
        {
            return _r[index - 0x30];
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

    void RestartCounters(long instant)
    {
        // Every deadline below starts at the write's instant, never at the chip's own clock: the System
        // Control Unit performs the write inside the CPU's cycle, so this chip may not have run yet at
        // that instant. Restarting the 200 Hz tick from a stale clock shifts the whole machine's tick.

        // Timer C: interval mode on its own prescaler (the OS's 200 Hz tick)
        int cField = (_r[0x1D] >> 4) & 0x07;
        int cDivider = Divider(cField);
        int cData = _r[0x23] == 0 ? 256 : _r[0x23];
        _cCounter = cData;

        if (cDivider != 0)
        {
            _cRemainder = 0;
            long ticks = MfpClock.TicksFor((long)cData * cDivider, ref _cRemainder);
            _cExpiry = instant + Math.Max(1, ticks);
        }
        else
        {
            _cExpiry = long.MaxValue;
        }

        // Timer D is arithmetic only while the USART is a stub: it counts, nothing observes it, and its
        // only output is the baud clock of a USART that answers "idle" (ADR 0013 §4 and §5). So it does
        // not arm a wake (ticket #63, 2026-11-15, the owner's re-bless): the counter is still loaded here,
        // so a read of TDDR answers what this write programmed, and a write to TCDCR/TDDR still restarts
        // it — it just produces no instant, no anchor and no wake. Six thousand expiries a frame for a log
        // nothing reads was 5.4 % of the frame. Reversal is additive and exactly one line: arm
        // `_dExpiry` from `dData × dDivider` again and put `ExpireTimerD` back on the chip's deadline.
        int dData = _r[0x25] == 0 ? 256 : _r[0x25];
        _dCounter = dData;
        _dExpiry = long.MaxValue;

        // Timer B: an event counter on DE while its mode bit is set, otherwise interval
        if ((_r[0x1B] & 0x08) != 0)
        {
            // The counter counts `DE` records; no date. Clearing it is not tidiness: the stale date a
            // previous interval write armed would otherwise fire once, at an instant nobody programmed,
            // now that B is one of the deadlines `Run()` waits on.
            _bCounter = _r[0x21] == 0 ? 256 : _r[0x21];
            _bExpiry = long.MaxValue;
        }
        else
        {
            int bDivider = Divider(_r[0x1B] & 0x07);
            int bData = _r[0x21] == 0 ? 256 : _r[0x21];
            _bCounter = bData;
            if (bDivider != 0)
            {
                _bRemainder = 0;
                long ticks = MfpClock.TicksFor((long)bData * bDivider, ref _bRemainder);
                _bExpiry = instant + Math.Max(1, ticks);
            }
            else
            {
                _bExpiry = long.MaxValue;
            }
        }
    }

    long _bExpiry = long.MaxValue;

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

        int bDivider = Divider(_r[0x1B] & 0x07);
        if (bDivider == 0)
        {
            _bExpiry = long.MaxValue;   // stopped between the arm and the expiry: nothing to re-arm
            return;
        }

        _bCounter = _r[0x21] == 0 ? 256 : _r[0x21];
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
        _cCounter = _r[0x23] == 0 ? 256 : _r[0x23];
        long ticks = MfpClock.TicksFor((long)_cCounter * cDivider, ref _cRemainder);
        _cExpiry = Clock + Math.Max(1, ticks);
    }

    /// <summary>A <c>DE</c> record: Timer B's event input (crossings.md §2, one count per active line).</summary>
    public void CountDe(long instant)
    {
        DeCounts++;

        if ((_r[0x1B] & 0x08) == 0)
        {
            return;
        }

        _bCounter--;
        if (_bCounter <= 0)
        {
            _bCounter = _r[0x21] == 0 ? 256 : _r[0x21];
            TimerBExpiries++;
            Anchor(Channels.Slot(3, "timer B"), (ushort)instant);
            SetPending(8, instant);
        }
    }

    public void SignalCompletion(int source, long instant)
    {
        Anchor(Channels.Slot(4, "event"), (ushort)((source << 8) | 1));
        SetPending(source, instant);
    }

    // ---- the event selector ---------------------------------------------------------------

    void SetPending(int source, long instant)
    {
        int bit = source >= 8 ? source - 8 : source;
        ushort set = (ushort)(source >= 8 ? (1 << (8 + bit)) : (1 << bit));
        if ((_pending & set) != 0)
        {
            return;
        }

        _pending |= set;

        // the pending registers read back what is pending: a handler reads IPRB to find out why it was
        // entered, and a write to an IPR clears only the bits it names ("old & written")
        _r[0x0B] = (byte)(_pending >> 8);
        _r[0x0D] = (byte)_pending;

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
        _r[0x0B] = (byte)(_pending >> 8);
        _r[0x0D] = (byte)_pending;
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
            _r[0x0F] = (byte)(_inService >> 8);
            _r[0x11] = (byte)_inService;
        }

        ExecutedAcknowledges++;
        Anchor(Channels.Slot(6, "acknowledge"), (ushort)((source << 8) | vector));
        UpdateIrq(instant);
        return true;
    }

    /// <summary>The GPIP line levels — sampled by a read, never a wake.</summary>
    public byte Gpip => _r[0x01];

    // ---- the witness's window (#132) -------------------------------------------------------
    /// <summary>
    /// The chip's counters as one value, for the per-wake trace. The three expiries are here because
    /// a wake's <c>nextDeadline</c> is only their minimum: a change that moves Timer B's date while
    /// Timer C's is earlier moves nothing the engine can see, and that is exactly the kind of fact
    /// this instrument exists to make visible. <c>CRemainder</c> is the 625/48 carry in 1/48 tick —
    /// printed because a rounding change and a behaviour change would otherwise read the same.
    /// </summary>
    public readonly record struct TraceSample(
        int TimerB, int TimerC, int TimerD, long CExpiry, long DExpiry, long BExpiry, long CRemainder,
        ushort Pending, ushort Enabled, ushort Masked, ushort InService, bool Irq);

    public TraceSample Sample() =>
        new(_bCounter, _cCounter, _dCounter, _cExpiry, _dExpiry, _bExpiry, _cRemainder,
            _pending, _enabled, _masked, _inService, _irqAsserted);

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
    /// One model choice, because the datasheet is silent: a pin that *becomes* an input on a `DDR`
    /// write has no previous XOR to fall from — it was an output a moment ago — so the model takes its
    /// previous state to be its state at that write and a `DDR` write cannot fire. (The alternative,
    /// carrying the XOR from while the pin was an output, fires seven of the eight on the tied lines'
    /// idle image; `design/timers-and-events.md` §7 records the choice.)
    /// </para>
    /// </summary>
    void EvaluateEdges(long instant)
    {
        ushort level = (ushort)(_r[0x01] & 0xFF);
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
