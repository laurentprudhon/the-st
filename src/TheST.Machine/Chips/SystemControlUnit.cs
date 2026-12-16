using TheST.Stores;

namespace TheST.Machine.Chips;

/// <summary>
/// The System Control Unit (design/system-control-unit.md, ADR 0011, ADR 0014): the 8-phase slot
/// counter, the owner equation, the 4-word video fetch buffer, <c>DE</c>/<c>BLANK</c>, the chip-select
/// decode with <c>BERR</c>, <c>DTACK</c> and the <c>IPL0–IPL2</c> arbitration, plus the two stores.
///
/// Its two wake sources are its own counters (a line every 2 048 ticks, a group every 64 during the
/// window) and the bus (the CPU's assertion, a subscription). That is what the engine's several-wakes
/// rule exists for: a chip whose timeline is its own must still answer whoever writes to it.
/// </summary>
public sealed partial class SystemControlUnit : Chip
{
    // ---- the slot grid (design/system-control-unit.md §3) -----------------------------------
    /// <summary>One bus cycle: 16 ticks (500 ns) — one internal slot, then one external slot.</summary>
    public const int CycleTicks = 16;

    /// <summary>One slot: 8 ticks (250 ns).</summary>
    public const int SlotTicks = 8;

    /// <summary>The population: 2 banks × 512 × 512 × 16 bits = 1 MB (ADR 0014 §2).</summary>
    public const uint RamSize = 0x100000;

    /// <summary>One PAL line.</summary>
    public const int LineTicks = (int)Ticks.Line;

    /// <summary>Lines a frame's counter keeps (ADR 0001: 312.5 rounded up).</summary>
    public const int LinesPerFrame = Ticks.LinesPerFrameRounded;

    // ---- the display window (design/video.md §3) ------------------------------------------
    /// <summary>
    /// Ticks into the line at which <c>DE</c> is asserted: three windows and one slot — 28 pixel clocks
    /// of two ticks each (video.md §3). The offset is a comparison against the line's phase, not a
    /// schedule: the window opens when this chip's own clock says so, and the arithmetic is the phase
    /// grid's rather than a literal.
    /// </summary>
    public const int DeAssertOffset = (3 * CycleTicks) + SlotTicks;

    /// <summary>The display area: 320 low-res pixels at 4 ticks each.</summary>
    public const int DisplayTicks = 320 * 4;

    /// <summary>One group is four words, i.e. four bus cycles.</summary>
    public const int GroupTicks = 4 * CycleTicks;

    /// <summary>The first vertically active line, and how many there are (video.md §5).</summary>
    public const int FirstActiveLine = 39;
    public const int ActiveLines = 200;

    /// <summary>Groups delivered on an active line: 1 280 dry ticks ÷ 64 — twenty, before the prefetch's extra one.</summary>
    public const int GroupsPerLine = DisplayTicks / GroupTicks;

    /// <summary>
    /// The groups a line asks for: twenty, plus the one `$FF8265`'s prefetch buys (video.md §6) — 21
    /// deliveries a line and 4 200 a frame, against G5's 4 000 for the unscrolled boot.
    /// </summary>
    int GroupsThisLine => RasterNow.Groups + PrefetchGroups;

    /// <summary>The extra group the prefetch asks for, read off Video's own bit when this chip schedules.</summary>
    int PrefetchGroups => _machine.Video.PrefetchGroups;

    /// <summary>
    /// The raster the machine is driving now: `$FF8260`'s bits 1–0 pick it (`10` is the SM124's), and
    /// the choice is read at each scheduling decision rather than latched — the same no-wire path the
    /// prefetch bit takes, because the mode register is the Shifter's and this chip only reads it.
    /// <para>
    /// **Public since #180, and it is the one source of the geometry**: Video paints a mono group at
    /// the line and column this raster's own numbers put it at, so the 896-tick line, the 10 groups of
    /// 64 and the `DE` at clock 4 exist once in the tree. A second copy of those four numbers in
    /// `Video` is the bug this accessor exists to prevent.
    /// </para>
    /// </summary>
    public Raster RasterNow => _machine.Video.Raster == VideoRaster.Mono ? Raster.Mono : Raster.Colour;

    /// <summary>
    /// The instant a line's group number <paramref name="index"/> is delivered at: one every 64 ticks
    /// from `DE`'s release. A prefetch's line delivers twenty-one, the last of them at the instant the
    /// window closes — the count `$FF8265` buys, not the early `LOAD`'s instant: `DE` opens 56 ticks
    /// into the line, so a group cannot be issued a whole 64 ticks before it inside the same line, and
    /// the value's other half (the shift) is payload anyway (design/video.md §6).
    /// </summary>
    long GroupInstant(long lineStart, int index) =>
        lineStart + RasterNow.DeAssert + ((long)index * RasterNow.GroupTicks);

    /// <summary>Vertical blanking starts here; <c>VBL</c> is asserted for 20 lines.</summary>
    public const int FirstBlankLine = FirstActiveLine + ActiveLines;

    /// <summary>
    /// One raster's numbers, so the chip can drive either tube's: the colour raster ADR 0001 and #173
    /// fixed (313 lines of 64 µs, 200 active from line 39, 20 groups of 64 ticks), and the SM124's
    /// (`design/video.md` §10.4): **501 lines of 28 µs, 400 active from line 66, 10 groups of four
    /// words — 64 ticks, 64 pixels — `DE` open from clock 4 to 163** (`research/memory-bus-slots.md`
    /// §1, `research/gst-shifter-implementation.md` §4.1: the IR→RR transfer is always four words and
    /// the group is the buffer's depth, so a mono line is 10 groups and a colour one 20; both give
    /// 4 000 deliveries a frame).
    /// The 66/400/34 split is Atari's own — the SM124 service manual MT-9 (483-303A) p.9's timing
    /// chart, corroborated by MT-21 (483-351A) p.10 — and line 0 here is the VSYNC line, which is what
    /// the chart's first interval counts from. Neither reference emulator has these constants: Hatari
    /// reverses the blanking (34 above, 67 below) and Steem is five or six lines out (61/40).
    /// </summary>
    public readonly struct Raster(
        int lineTicks, int lines, int firstActive, int active, int groups, int groupTicks, int deAssert, int lineBytes)
    {
        public readonly int LineTicks = lineTicks;
        public readonly int Lines = lines;
        public readonly int FirstActive = firstActive;
        public readonly int Active = active;
        public readonly int Groups = groups;
        public readonly int GroupTicks = groupTicks;
        public readonly int DeAssert = deAssert;

        /// <summary>
        /// The address step from one line's start to the next's: the words a line fetches, in bytes —
        /// 80 words a colour line (160 bytes) and 40 a mono one (80 bytes).
        /// </summary>
        public readonly int LineBytes = lineBytes;

        public int FirstBlank => FirstActive + Active;

        /// <summary>`DE`'s span: a group's length times the groups the window carries.</summary>
        public int DisplayTicks => Groups * GroupTicks;

        /// <summary>The colour raster: 313 lines of 2 048 ticks, 200 active from line 39, 20 groups of 64.</summary>
        public static readonly Raster Colour =
            new(SystemControlUnit.LineTicks, SystemControlUnit.LinesPerFrame, SystemControlUnit.FirstActiveLine,
                SystemControlUnit.ActiveLines, SystemControlUnit.GroupsPerLine, SystemControlUnit.GroupTicks,
                SystemControlUnit.DeAssertOffset, SystemControlUnit.LineBytes);

        /// <summary>The SM124's: 501 lines of 896 ticks (224 clocks), 400 active from line 66, 10 groups of 64.</summary>
        public static readonly Raster Mono =
            new(MonoLineTicks, MonoLines, MonoFirstActive, MonoActive, MonoGroups, MonoGroupTicks, MonoDeAssert,
                MonoLineBytes);
    }

    /// <summary>
    /// How long `VSYNC` stays asserted, in lines: the model's own figure, 19, unchanged by #180. The
    /// SM124's service manual prints a *one-line sync interval* in its chart, which is the sync's
    /// position in the 501-line field rather than a pulse width, and no source this repository has
    /// states the width in high res — so the colour raster's 19 is carried into mono and recorded as a
    /// declared value rather than a reading.
    /// </summary>
    const int VsyncLines = 19;

    /// <summary>The SM124's line: 224 CPU clocks = 28 µs = 896 master ticks (`research/memory-bus-slots.md` §1).</summary>
    public const int MonoLineTicks = 224 * 4;

    /// <summary>501 lines a frame: 66 blank + 400 active + 34 blank + the one-line sync interval (MT-9 p.9).</summary>
    public const int MonoLines = 501;

    /// <summary>The window's first line, counted from VSYNC: the service manual's 66-line interval.</summary>
    public const int MonoFirstActive = 66;

    public const int MonoActive = 400;

    /// <summary>
    /// Ten groups a line — four words each, 64 pixels — not forty: the IR→RR transfer is always four
    /// words, so the group is the buffer's depth and the resolution only decides how many pixels a
    /// word buys (`research/gst-shifter-implementation.md` §3.3, §4.1). 10 × 64 ticks is the window's
    /// 640, and 400 lines × 10 = 200 × 20 = 4 000 deliveries a frame in either mode.
    /// </summary>
    public const int MonoGroups = 10;

    /// <summary>64 master ticks a group = four bus cycles = 2 µs, the same grid colour uses.</summary>
    public const int MonoGroupTicks = 64;

    /// <summary>`DE` opens at clock 4: four clocks after the line's start, 16 master ticks.</summary>
    public const int MonoDeAssert = 4 * 4;

    /// <summary>The line-to-line step in high res: 40 words, 80 bytes — 640 pixels at one bit each.</summary>
    public const int MonoLineBytes = 80;

    /// <summary>The colour raster's own step: 80 words, 160 bytes a line.</summary>
    public const int LineBytes = 160;

    const int Registers = 0;

    readonly Ram _ram;
    readonly ValueLog _busLog;
    readonly ValueLog _readyLog;
    readonly ValueLog _grantLog;
    readonly ValueLog _resetLog;
    readonly Rom _rom;
    readonly Machine _machine;

    // the counter
    int _line;
    long _lineStart;

    /// <summary>Where the frame in flight began: line 0's start, carried so a picture's stamp is the counter's.</summary>
    long _frameStart;
    int _groupIndex;

    // the beam
    bool _de;
    bool _blank;
    bool _vbl;
    bool _hbl;
    long _hblReleaseAt = -1;

    // the register file
    readonly byte[] _regs = new byte[0x2000];   // $FF8000-$FF9FFF, byte indexed
    bool _romAtZero = true;
    byte _memConfig = 0x04;                     // 1 MB: bank0 = 512K → code 1 at bits [3:2]

    /// <summary>
    /// When <c>SYNCSEL</c> was last stored: the instant <see cref="ApplyReset"/> compares an asserting
    /// edge against — a store made inside the hold is newer than the edge and wins (#101).
    /// </summary>
    long _syncStoredAt = long.MinValue;

    /// <summary>The cursor over the <c>/RESET</c> records this chip has applied (#101).</summary>
    long _resetSeq = long.MinValue;

    // ---- the DMA counter and its direction (design/system-control-unit.md §14) ---------------
    // U400's own register, sheet 16: DMAH/DMAM/DMAL at $FF8609/$FF860B/$FF860D, 22 bits implemented.
    // The direction is latched off the same $FF8606 store U300 reads — one register decoded twice
    // ($FF8260's precedent), which is how the direction reaches this chip with no wire between them.
    uint _dmaAddress;
    bool _dmaWrite;

    /// <summary>The DMA pointer this chip performs the burst from — 22 bits, masked on write.</summary>
    public uint DmaAddress => _dmaAddress;

    /// <summary>The direction latch: true = memory → device, the `$FF8606` bit 8 the two chips share.</summary>
    public bool DmaWrite => _dmaWrite;

    /// <summary>Bursts this chip has performed for the disk controller — one per ownership change.</summary>
    public long DiskBursts { get; private set; }

    // ---- the burst's bus exchange (ADR 0019 §1–§3, §5; design/system-control-unit.md §14) ----
    // **One bus cycle per resume, eight per burst.** ADR 0019 §5 retires the computed region: a
    // master computes at most one bus cycle in one resume, so a burst is eight wakes and not one
    // loop, and no other chip's scheduled event can land inside a region this one is computing.
    // The *chain* costs six records per burst (three to acquire, three to release) and nothing per
    // word — the eight cycles are this chip's own timetable, which is what "the relay adds no wake"
    // means (`crossings.md` §5).

    /// <summary>The words one burst carries: eight, because U300's FIFO is sixteen bytes.</summary>
    public const int BurstWords = 8;

    /// <summary>One word's bus cycle — the same eight phases and sixteen ticks an access is.</summary>
    public const int BurstCycleTicks = CycleTicks;

    bool _burstWanted;      // the request, latched from RDY's assertion and held for the exchange
    bool _bgack;            // this chip's own entry in the acknowledge net's resolver
    int _burstWord;         // the word the next cycle carries, 0..BurstWords
    long _burstAt = -1;     // the next word cycle's instant, or -1
    byte[]? _burstFifo;     // U300's sixteen bytes: filled by the controller, drained (or filled) here
    long _rdySeq = long.MinValue;
    long _grantSeq = long.MinValue;

    /// <summary>Word cycles this chip has performed — eight a burst, the witness that they are eight.</summary>
    public long BurstCycles { get; private set; }

    /// <summary>Grants taken off `U101`'s relay — the bursts that became a real transfer.</summary>
    public long BurstGrants { get; private set; }

    /// <summary>The request's own state, for the harness: a burst is in flight between the two.</summary>
    public bool BurstInFlight => _bgack;

    // the bus
    long _assertionInstant = -1;
    long _answerInstant = -1;
    long _assertionSeq = -1;
    long _busSeenSeq = long.MinValue;

    // interrupts
    int _mfpLevel;
    int _resolvedLevel;

    public SystemControlUnit(Engine engine, int id, Machine machine, Ram ram, Rom rom)
        : base(engine, id, "SystemControlUnit")
    {
        _machine = machine;
        _ram = ram;
        _busLog = engine.Log(Wires.Bus);
        _readyLog = engine.Log(Wires.DiskReady);
        _grantLog = engine.Log(Wires.Bg);
        _resetLog = engine.Log(Wires.Reset);
        _rom = rom;
        Pads = new Pins(this);
        Reset();
    }

    // ---- counters, for the harness and the assertions --------------------------------------
    public long GroupDeliveries { get; private set; }
    public long DeRecords { get; private set; }
    public long DeFirings { get; private set; }
    public long LineAnchors { get; private set; }
    public long RefreshAnchors { get; private set; }
    public long VblRecords { get; private set; }
    public long HblRecords { get; private set; }
    public long BlankRecords { get; private set; }
    public long BusAnswers { get; private set; }
    public long BusFaults { get; private set; }

    public long RegisterWrites { get; private set; }
    public long Frames { get; private set; }

    public int CurrentLine => _line;
    public int CurrentGroupIndex => _groupIndex;
    public bool DisplayWindowOpen => _de;

    // ---- the witness's window (#132) -------------------------------------------------------
    /// <summary>
    /// The chip's counters as one value, for the per-wake trace. Fields, never register accesses: a
    /// bus access <i>is</i> a wake (the CPU's own 38 002 a frame), so a trace that read $FF8201
    /// through the address window would be measuring itself.
    /// </summary>
    public readonly record struct TraceSample(
        int Line, long LineStart, int Group, bool De, bool Blank, bool Vbl, bool Hbl,
        int ResolvedLevel, int MemConfig, bool RomAtZero);

    public TraceSample Sample() =>
        new(_line, _lineStart, _groupIndex, _de, _blank, _vbl, _hbl, _resolvedLevel, _memConfig, _romAtZero);

    /// <summary>
    /// The register file's answers at an instant, folded: the 8 KB byte store the decode reads
    /// $FF8000–$FF9FFF out of, plus the two scalars <c>$FF8001</c> answers from. The grid samples this
    /// at a fixed instant; 8 KB of hex a sample is not a trace, and the fold is what a divergence
    /// needs — the check names the line, and the golden's neighbour shows the values around it.
    /// </summary>
    public ulong RegistersFold()
    {
        ulong fold = TraceFold.Offset;
        foreach (byte value in _regs)
        {
            fold = TraceFold.Mix(fold, value);
        }

        fold = TraceFold.Mix(fold, _memConfig);
        return TraceFold.Mix(fold, (ulong)(_romAtZero ? 1 : 0));
    }

    /// <summary>The line the beam is on at an instant — the piece of state Video needs from here.</summary>
    public int LineAt(long instant) => (int)((instant / RasterNow.LineTicks) % RasterNow.Lines);

    /// <summary>
    /// The counter's own position, as it stands right now: the line it is on and the tick that line
    /// began at. <see cref="LineAt"/> is arithmetic on the absolute tick grid and is the instrument for
    /// a raster that has never changed; a mid-frame `$FF8260` write leaves the counter with its own
    /// origin (the reload happens on the write, `design/video.md` §10.4), so a consumer that re-derives
    /// `instant % LineTicks` lands in the neighbouring line. Video's mono paint asks here instead —
    /// #180's first mono boot never completed a picture because it did not.
    /// </summary>
    public (int Line, long Start) LineNow => (_line, _lineStart);

    /// <summary>
    /// The tick the raster frame in flight began at — line 0's start, set at each wrap of the counter.
    /// The mono picture is stamped with this rather than with `instant % 448 896`, because a machine
    /// whose raster began mid-run (TOS writing `$FF8260` at the first VBL) has no frame boundary on
    /// the absolute grid; on a machine that boots mono the two are the same tick.
    /// </summary>
    public long FrameStart => _frameStart;

    public void Launch()
    {
        _ = Run();
    }

    async SimTask Run()
    {
        BeginLine(0);

        while (true)
        {
            WakeLoops++;
            ConsumeBusRecords();
            ConsumeGrantChain();
            ApplyReset();

            // the request's cursor is only worth moving while the channel plays: a stopped channel's
            // requester asks for nothing, and this chip wakes 38 002 times a frame — a wire lookup
            // and a ring search on every one of them costs G8 a fifth of its budget for a log that
            // is empty on every run this machine makes today
            if (SoundEnabled)
            {
                ConsumeSoundRequest();
            }

            long due = NextEvent();
            while (due <= Clock)
            {
                HandleEvent(Clock);
                due = NextEvent();
            }

            if (_answerInstant >= 0 && Clock >= _answerInstant)
            {
                // The cycle is answered at the instant this chip is actually awake, never at the
                // earliest slot it could have been: a record stamped before the batch being drained
                // is backdated, and the resume it fires lands in the past and never runs.
                PerformBusCycle(Clock);
                _answerInstant = -1;
                _assertionInstant = -1;
                _assertionSeq = -1;
            }

            long wakeAt = _answerInstant >= 0 && _answerInstant < due ? _answerInstant : due;

            // the transfer's two wires are watched only while a FIFO is published (see `ArmBurst`)
            if (_burstFifo is null && !SoundEnabled)
            {
                await WaitFor(wakeAt, Wires.Bus, _busSeenSeq);
                continue;
            }

            if (SoundEnabled)
            {
                await WaitFor(
                    wakeAt,
                    Wires.Bus, _busSeenSeq,
                    Wires.DiskReady, _rdySeq,
                    Wires.Bg, _grantSeq,
                    Wires.SoundRequest, _sreqSeq);
            }
            else
            {
                await WaitFor(
                    wakeAt,
                    Wires.Bus, _busSeenSeq,
                    Wires.DiskReady, _rdySeq,
                    Wires.Bg, _grantSeq,
                    default, 0);
            }
        }
    }

    /// <summary>
    /// The board's <c>/RESET</c> reaches this package — `design/board-inventory.md` §4.7 draws the 555's
    /// net to <c>U400</c>, and the reconstruction names that leg <c>LRESB</c>, "the local reset from the
    /// board" (`research/gstmcu-silicon-implementation.md` §5.7) — and the one register the edge clears
    /// here is <c>SYNCSEL</c> (<c>$FF820A</c>), the register the reference's <c>Video_Reset_Glue</c> writes
    /// to 0 because Hatari keeps the GLUE and the Shifter in one file (#101).
    ///
    /// <para>
    /// **A latch held transparent while the line is low** (§5.7's own words) is what the row models: the
    /// asserting edge clears the cell, and a store made *inside* the hold — while the latch is transparent
    /// — is what the cell holds when the line goes high again, so it survives. That is why the clear is
    /// compared against the store's own instant rather than applied blindly at the first wake.
    /// </para>
    ///
    /// <para>
    /// **Applied at the first wake at or after the edge, and nothing is subscribed.** This chip's hot loop
    /// wakes ~38 002 times a frame, and a sixth wire on its wait costs the run 1.32 ms a frame on the
    /// desktop window — measured, and the reason the wire is not there. The register's every observer is a
    /// wake (a guest's read is a bus record, answered after this method has run), so the answer is the same
    /// at every instant that can be observed and the loop pays one comparison per wake instead of a
    /// subscription.
    /// </para>
    ///
    /// <para>
    /// **The Shifter's mode register is deliberately not cleared.** That part has no reset pin at all
    /// (`research/gst-shifter-implementation.md` §8: its only reset condition is <c>LOAD</c> and <c>CS</c>
    /// asserted together), so <c>$FF8260</c> keeps what the guest wrote until the guest writes again — the
    /// reference's second write is the same one-file artefact as the first.
    /// </para>
    /// </summary>
    void ApplyReset()
    {
        if (!_resetLog.HasRecordAfter(_resetSeq))
        {
            return;   // one comparison per wake: this chip wakes ~38 002 times a frame (#101)
        }

        for (int index = _resetLog.IndexAfter(_resetSeq); index >= 0 && index < _resetLog.Count; index = _resetLog.IndexAfter(_resetSeq))
        {
            Record record = _resetLog[index];

            if (record.Instant > Clock)
            {
                break;   // the edge is still in the future
            }

            _resetSeq = record.Seq;

            // the clear belongs to the asserting edge, not to this wake: a treated-as-level part that the
            // chip was asleep for still had its latch held low, so the edge is what matters — and a store
            // after the edge is newer than it and wins (the latch is transparent while the line is low)
            if ((record.Value & 1) != 0 && _syncStoredAt <= record.Instant)
            {
                _regs[0xFF820A - 0xFF8000] = 0x00;
            }
        }
    }

    /// <summary>
    /// Reads every bus record appended since the last look. A record on the address-high lane begins an
    /// exchange; the release lane ends one, so the two can never be confused.
    /// </summary>
    void ConsumeBusRecords()
    {
        ValueLog bus = _busLog;

        for (int index = bus.IndexAfter(_busSeenSeq); index >= 0 && index < bus.Count; index++)
        {
            Record record = bus[index];

            if (record.Mask == 0xFF00 && _answerInstant < 0)
            {
                _assertionInstant = record.Instant;

                // The exchange's four records are held by sequence number, never by index: retention
                // discards records from the oldest end, so an index captured now and used at the next
                // external slot names a different record once anything was trimmed in between (the
                // first symptom was a dead bus: three cycles started, no answer, the CPU suspended).
                _assertionSeq = record.Seq;
                _answerInstant = AckStrobe(record.Instant);
            }

            _busSeenSeq = record.Seq;
        }
    }

    /// <summary>
    /// The sound request's last record seen. A cursor and not a count: the subscription is what
    /// wakes this chip when the level moves, and the cursor is what makes each record act once.
    /// </summary>
    long _sreqSeq = long.MinValue;

    /// <summary>
    /// Drains `SREQ`'s records up to this chip's clock. The level itself is read from the wire
    /// (`Pads.SREQ`, sampled at the chip's own clock); this scan only keeps the subscription's
    /// cursor honest, so a record already applied can never fire the awaiter a second time.
    /// </summary>
    void ConsumeSoundRequest()
    {
        ValueLog request = Engine.Log(Wires.SoundRequest);

        for (int index = request.IndexAfter(_sreqSeq); index >= 0 && index < request.Count; index++)
        {
            Record record = request[index];
            if (record.Instant > Clock)
            {
                break;
            }

            _sreqSeq = record.Seq;
        }
    }

    /// <summary>
    /// Whether the address path owes this channel a refill slot: an internal slot outside the
    /// display window while the request stands (`SADSEL = ~HDE1 &amp; SREQ`, sheet 20) **and** the
    /// channel plays. The second term is the requester's, not the select's: a stopped channel's
    /// FIFO asks for nothing, so a standing request with `SCNTL`'s enable clear must not make this
    /// chip wake every window for a word nothing wants.
    /// </summary>
    bool SoundSlotIsOwed() => SoundEnabled && !_de && Pads.SREQ;

    /// <summary>
    /// Every instant the chip's own counters have an opinion about: the <c>DE</c> edges of the window,
    /// the group boundaries inside it, the end of the line, and the <c>HBL</c> pulse's release.
    /// </summary>
    long NextEvent()
    {
        long lineStart = _lineStart;
        long next = lineStart + RasterNow.LineTicks;

        // the burst's next word cycle is this chip's own date — one bus cycle per resume (ADR 0019 §5)
        if (_bgack && _burstAt >= Clock && _burstAt < next)
        {
            next = _burstAt;
        }

        if (_hbl && _hblReleaseAt >= Clock && _hblReleaseAt < next)
        {
            next = _hblReleaseAt;
        }

        // the sound channel's own two dates: the pulse's release, and the refill slot the address
        // path grants this chip while `SREQ` stands outside the window and the channel plays
        if (_sintReleaseAt >= Clock && _sintReleaseAt < next)
        {
            next = _sintReleaseAt;
        }

        if (SoundSlotIsOwed())
        {
            long slot = SoundSlotAt();
            if (slot < next)
            {
                next = slot;
            }
        }

        bool active = _line >= RasterNow.FirstActive && _line < RasterNow.FirstActive + RasterNow.Active;
        if (!active)
        {
            return next;
        }

        long deAssert = lineStart + RasterNow.DeAssert;
        long deRelease = deAssert + RasterNow.DisplayTicks;

        // the next group: the twentieth at `DE`'s close, and with a prefetch the twenty-first there too
        if (_groupIndex < GroupsThisLine)
        {
            long group = GroupInstant(lineStart, _groupIndex);
            if (group >= Clock && group < next)
            {
                next = group;
            }
        }

        if (!_de)
        {
            // the window has not opened yet on this line, or has already closed: either way the
            // remaining event is the window's own edge
            return Clock <= deAssert ? Math.Min(next, deAssert) : next;
        }

        if (deRelease >= Clock && deRelease < next)
        {
            next = deRelease;
        }

        return next;
    }

    public long Events { get; private set; }
    public long WakeLoops { get; private set; }

    void HandleEvent(long instant)
    {
        Events++;

        // a word cycle, or the release once the eighth has been performed — the burst's own date
        if (_bgack && instant == _burstAt)
        {
            if (_burstWord < BurstWords)
            {
                BurstCycle(instant);
            }
            else
            {
                EndBurst(instant);
            }

            return;
        }

        if (_hbl && _hblReleaseAt == instant)
        {
            _hbl = false;
            _hblReleaseAt = -1;
            RecomputeIpl(instant);
            return;
        }

        if (_sintReleaseAt >= 0 && instant == _sintReleaseAt)
        {
            ReleaseSoundInterrupt(instant);
            return;
        }

        if (SoundSlotIsOwed() && instant == SoundSlotAt())
        {
            SoundSlot(instant);
            return;
        }

        long lineStart = _lineStart;
        bool active = _line >= RasterNow.FirstActive && _line < RasterNow.FirstActive + RasterNow.Active;

        if (active && !_de && instant == lineStart + RasterNow.DeAssert)
        {
            _de = true;
            Write(instant, Wires.De, 0x0001, 0x0001);
            DeRecords++;
        }

        // the window's first group is due at this same instant
        if (active && _groupIndex < GroupsThisLine && instant == GroupInstant(lineStart, _groupIndex))
        {
            DeliverGroup(instant);
            // a prefetch's twenty-first group is delivered at the instant the window closes, so the
            // release is due in this same wake — after it, in this order
        }

        if (active && _de && _groupIndex >= GroupsThisLine && instant == lineStart + RasterNow.DeAssert + RasterNow.DisplayTicks)
        {
            _de = false;
            Write(instant, Wires.De, 0x0001, 0x0000);
            DeRecords++;
            return;
        }

        if (instant >= lineStart + RasterNow.LineTicks)
        {
            EndLine(instant);
            return;
        }
    }

    void BeginLine(long instant)
    {
        Anchor(Channels.Slot(Registers, "line"), (ushort)_line);
        LineAnchors++;

        if (_line == 0)
        {
            if (_vbl)
            {
                _vbl = false;
                RecomputeIpl(instant);
            }

            if (_blank)
            {
                _blank = false;
                Write(instant, Wires.Blank, 0x0001, 0x0000);
                BlankRecords++;
            }

            Write(instant, Wires.Vsync, 0x0001, 0x0001);
            Write(instant, Wires.Vsync, 0x0001, 0x0000);
        }

        _groupIndex = 0;
        _de = false;

        // The two counters whose clock is the line's, each where the design puts it: the video
        // address reloads from the base plus this line's offset (`FRAME`'s pulse and `WLOC*`, §5.3),
        // and the refresh walk is arithmetic on the 2 µs tap, anchored one expiry in four (§12).
        // The sound counter's clock is not the line's and never was: it is the granted slot, served
        // by `SoundSlot` while the channel plays (#135).
        BeginVideoLine();
        AdvanceRefresh(instant);

        // The refresh row is anchored once in four lines — the cadence the witness was built around, 78
        // records a frame — because the owner kept the records: "not many records a frame, i revert my
        // ruling, keep the memory refresh records", and then asked that the record carry the counter's
        // own value rather than the four-line index it used to carry (2026-11-30). So the payload is
        // `_refreshRow`, the ten-stage chain's `RA9`…`RA0` — the value that enters the address arithmetic
        // — and the store is charged the row it stands at. The ruling of 2026-11-29 that removed the
        // anchor is withdrawn; design §9/§12 and ADR 0011 §5 stand, with the payload now real.
        if (_line % 4 == 0)
        {
            RefreshAnchors++;
            Anchor(Channels.Slot(Registers + 1, "refresh"), (ushort)_refreshRow);
            _ram.Refresh((int)(_refreshRow & 0x1FF));
        }
    }

    void EndLine(long instant)
    {
        long lineEnd = _lineStart + RasterNow.LineTicks;

        _hbl = true;
        _hblReleaseAt = lineEnd + 32;
        HblRecords++;
        Write(lineEnd, Wires.Hsync, 0x0001, 0x0001);
        Write(lineEnd, Wires.Hsync, 0x0001, 0x0000);

        if (_line == RasterNow.FirstBlank - 1)
        {
            _vbl = true;
            _blank = true;
            VblRecords++;
            Write(lineEnd, Wires.Blank, 0x0001, 0x0001);
            BlankRecords++;
            Write(lineEnd, Wires.Vsync, 0x0001, 0x0001);
        }

        if (_line == RasterNow.FirstBlank + VsyncLines)
        {
            Write(lineEnd, Wires.Vsync, 0x0001, 0x0000);
        }

        RecomputeIpl(instant);

        _line++;
        _lineStart = lineEnd;

        if (_line >= RasterNow.Lines)
        {
            _line = 0;
            _frameStart = lineEnd;
            Frames++;
        }

        BeginLine(lineEnd);
    }

    /// <summary>
    /// One group delivery: the four words the fetch buffer has accumulated go out on <c>MD0–MD15</c>,
    /// and one <c>DCYC</c>+<c>LOAD</c> record announces them (ADR 0011 §4).
    /// </summary>
    void DeliverGroup(long instant)
    {
        for (int word = 0; word < 4; word++)
        {
            // #391 — the group's four words are its own slots in the line's fetch stride, derived
            // from the line base; the counter is the same arithmetic at a read instant, never a
            // second field advanced here.
            uint address = (_lineBase + (uint)(2 * ((4 * _groupIndex) + word))) & 0xFFFFFF;
            ushort value = ReadVideoMemory(address);
            Write(instant, Wires.Md, 0xFFFF, value);
        }

        Write(instant, Wires.Group, 0xFFFF, (ushort)(_groupIndex | (_line << 8)));
        GroupDeliveries++;
        _groupIndex++;
    }

    /// <summary>
    /// The line-to-line address step, in bytes (#390): the normal line's fetch width — 80 bytes in
    /// the mono raster (40 words), 160 in colour low/medium (80 words) — plus `$FF820F`'s count of
    /// extra words skipped, one word (2 bytes) each. `$FF820F` is a word offset, never a mode code:
    /// values 3..255 are ordinary word counts (Hatari `pVideoRaster += LineWidth * 2`,
    /// video.c:3810-3854,4238-4245; Steem `vc += LINEWID * 2`, mmu.cpp:640-665; archive
    /// ste-hardware-overview.md 6.5). Only the line-to-line fetch stride; raster timing and the
    /// display window are untouched.
    /// </summary>
    int LineWidthBytes() =>
        (_machine.Video.Raster == VideoRaster.Mono ? MonoLineBytes : LineBytes) + (2 * _regs[0x20F]);

    /// <summary>
    /// One fetched word: the address the ten muxes put on `MAD` (the video counter, `VA`), read from
    /// whichever store the decode reaches. A word is sixteen bits on an even address, so bit 0 never
    /// leaves the counter's arithmetic.
    /// </summary>
    ushort ReadVideoMemory(uint address) => ReadMemory(address & 0xFFFFE);

    // ---- the bus --------------------------------------------------------------------------
    //
    // THE BUS CYCLE AT THIS BOUNDARY (#340; design/system-control-unit.md §18)
    //
    // The 68000 has no A0 on the address bus: A1–A23 carry the even address, and UDS/LDS name the
    // byte lane (M68000.Pins.cs: "a word asserts both"; D15–D8 = even byte, D7–D0 = odd byte).
    // A cycle arrives here as four records — [0xFF00] A1–A23 high, [0xFFFE] the even address
    // (`busAddress & 0xFFFE`), [0xFFFF] the control word (RW=0x0100, size=0x0010 word, low nibble
    // odd=0x01, FC=bits 12–14), [0xFFFF] the data word (M68000.Bus.cs BeginCycle/EndCycle). A long
    // is two word cycles, high word first (M68000.ReadLongAsync/WriteLongAsync); this protocol's
    // size bit is only byte (0) or word (1).
    //
    // The mapping at the SCU boundary:
    //   byte, even address : size=0, odd=0, UDS only -> D15–D8. The SCU reconstructs the even
    //                        byte address; the chip's even byte is the one reached.
    //   byte, odd address  : size=0, odd=1, LDS only -> D7–D0. The SCU reconstructs `address | 1`;
    //                        the chip's odd byte is the one reached.
    //   word               : size=1, both strobes -> D15–D8 = even byte, D7–D0 = odd byte. A word
    //                        register takes both strobes; a block of byte registers sees TWO byte
    //                        accesses (address high byte `writeValue >> 8`, address+1 low byte
    //                        `writeValue & 0xFF`); a word read composes `(high << 8) | low`.
    //
    // The CPU-facing wire value is normalized to the LOW lane by the 68000 model: a byte write is
    // sent as 0x00xx and a byte read returns (byte)answer (M68000.WriteByteAsync/ReadByteAsync;
    // M68000.Bus.cs BeginCycle/EndCycle). That normalization is an emulator convention, not a pin.
    // The SCU is therefore the boundary that puts the byte back: PerformBusCycle folds the control
    // word's odd bit into the address (`| (lane & 1)`), a byte read of a word-returning chip read
    // mux selects the lane it asked for (even = high half, odd = low half — the Blitter branch),
    // and a word cycle is split into its two byte lanes (`LaneByte`, Shifter pairs, PSG, ACIA).
    // Getting this wrong is #330 (`tas $FF8A3C` read the SKEW byte at `$FF8A3D`) and #340's 12
    // parent failures; every proof row drives this bus, not a chip method.
    //
    // TWO-LAYER BOOKKEEPING. Layer 1 is the chip's register contract: `SystemControlUnit.Surface.cs`
    // (`HasReadNet`/`HasWriteNet`, `ReadRegister`/`WriteRegister`/`HeldAt`) and the other chips'
    // `Register`/`Page`/`RegisterShifter` methods. It holds state and answers a byte; it cannot see
    // the cycle's size or lane. Layer 2 is the decode in `AccessIo` / `AccessShifterOrDma` below,
    // which routes every address to its chip call and applies the lane rule. The schematic is one
    // net list; the code is two lists. A register can exist in layer 1 and be missing from layer 2:
    // `$FF8207`/`$FF8209` had read nets and answered at `ReadRegister`, while the bus switch had no
    // cases and the guest got the idle image `$FF` — every chip-level row stayed green. So a new
    // register is added in BOTH layers and graded in both: `check-scu-registers` grades layer 1,
    // `check-io-widths` grades layer 2 through `Machine` (CPU bus -> SCU -> chip).
    //
    // Oracles: Hatari `ioMem.c:20–32` (word/long decomposed into per-byte handler calls),
    // `IoMem_bget` (:442; SIZE_BYTE, one handler), `IoMem_wget` (:495; calls idx, then idx+1 when
    // the handlers differ, returns IoMem_ReadWord), `IoMem_wput`/`IoMem_lput` (:>660/:782; writes
    // decomposed the same way); `ioMemTabST.c:49–158` and `ioMemTabSTE.c:94–254` give the per-address
    // widths and handlers (SIZE_BYTE vs SIZE_WORD; the four blitter byte rows 3A–3D, MFP odd bytes
    // only, ACIA even bytes, PSG even/odd bytes, video sync/pairs). Steem SSE `ior.cpp:51` `io_read`
    // builds the 16-bit answer from `hibyte`/`lobyte`, `:71` derives `lds`/`uds` from `BUS_MASK`,
    // `:629` assembles the blitter word (`LineNumber|…` high, `Skew|NFSR|FXSR` low), `:855` requires
    // `lds` for the MFP (an even byte faults), `:1094` `io_read_b` picks odd -> `d8[LO]`, even ->
    // `d8[HI]`; `iow.cpp:63` derives write strobes and `:1832` `io_write_b` duplicates the byte into
    // both halves (`udb.d8[LO]=udb.d8[HI]=io_src_b`), which is why a byte store reaches a 16-bit
    // register as `value * 0x0101`.
    //
    // DECISIONS (#350, 2026-12-15) — the five width/lane rulings and what remains uncertain.
    // 1 U300 word-only: a BYTE access to $FF8604/06 and their A1 aliases 08/0A/0C/0E now faults
    //   (`BERR`), matching Hatari SIZE_WORD + FDC bus-error handlers and Steem's word-mask check.
    //   The die study leaves U300 with D0–D15 and A1 only (no byte strobes, no BERR pin) and calls
    //   the byte-access fault "documented" rather than measuring it; U400's decode is assumed to
    //   raise BERR. This is a ruled model law, not a measured silicon fact.
    // 2 Idle image: the block keeps ONE global no-read-net image, `$FF` (#133), for every hole,
    //   including Hatari STE's IoMem_VoidRead_00 video holes ($FF820B, $FF8262–63, $FF8266–7F).
    //   The oracles disagree (Hatari's general void handler is $FF; Steem's STE unused ranges mix
    //   $00/$FE), and no read net exists in the drawings; the global law stands, divergence named.
    // 3 PSG data port: a read at $FF8802 (and its odd aliases) answers $FF; the selected-register
    //   read-back remains at $FF8800 because EmuTOS Giaccess/port-A reads $FF8800 and both oracles
    //   agree there. Datasheet read-mode wording (data port) still leaves the die unprobed.
    // 4 Shifter read-back: $FF8260/61 store the full latched byte but read back masked to bits 0–1
    //   (Hatari STE's Video_Res_ReadByte); only the low two bits select the mode. $FF820A's unused
    //   bits 2–7 still read as stored here (oracles force them high) and $FF8262/63 remain modelled
    //   latches (Hatari STE voids them) — not ruled, kept as named divergences.
    // 5 Palette: the 1040STE palette is 12 bits; storage and read-back are `value & 0x0FFF` (byte
    //   stores still duplicate to $xx xx before masking). Hatari masks STE writes/reads; the paint
    //   already used 12 bits. No die-level probe exists; both oracles and the paint agree.
    // Where a ruling changed layer 2 the proof row is in check-io-widths; design/system-control-unit.md
    // §19 records the rationale and every uncertainty. Remaining notes: the #340 record §2.3
    // (historical) and check-io-widths's named divergences (4 after #350).
    //
    // RESIDUAL DIVERGENCES (#348, tools/validation-harness/io-widths-divergences.tsv) — the model
    // laws below stand without being silicon measurements; the sites carry the rationale:
    //   D2  $FF820A read-back (stored byte; oracles force unused bits high)
    //   D3  idle/void no-read-net family, and $FF8262/63 latched vs Hatari void
    //   D6  odd PSG/ACIA aliases and $FF8900's byte-as-SCNTL convenience
    //   D8  $FF9000, port-block gaps, $FFFA30 mirror and the absent RTC range

    void PerformBusCycle(long instant)
    {
        ValueLog log = _busLog;
        int at = log.IndexAt(_assertionSeq);
        if (at < 0 || at + 3 >= log.Count)
        {
            return;
        }

        ushort addressHigh = log[at].Value;
        ushort addressLow = log[at + 1].Value;
        ushort control = log[at + 2].Value;
        ushort writeData = log[at + 3].Value;

        // the address bus carries the even address; A0 never reaches it, so a byte access announces
        // its lane in the control word and the chip must put it back to reach the register it named
        int size = (control >> 4) & 0x1;
        int lane = control & 0xF;

        // A24-A31 are not on the bus: a 68000 hands the chips $FFFF8001 for a short absolute address
        // and the chip decodes $FF8001. Without the mask every "$FFxxxx" comparison in the decode is
        // false, and the whole I/O page reads as nothing at all.
        uint address = (((uint)addressHigh << 16) | addressLow | (uint)(size == 0 ? (lane & 1) : 0)) & 0x00FFFFFF;
        bool isWrite = (control & 0x0100) != 0;
        bool isCpuSpace = ((control >> 12) & 0x7) == 7;

        _busAddress = address;   // the muxes' `A` lanes on an external slot: the bus pin's value

        ushort data = isWrite ? writeData : (ushort)0;
        bool faulted = false;
        bool vectorProvided = false;

        if (isCpuSpace)
        {
            // the acknowledge: the MFP supplies its vector byte, everything else autovectors
            int level = (int)((address >> 1) & 0x7);

            // the acknowledge is what clears a level request the System Control Unit raised itself
            if (level == 4 && _vbl)
            {
                _vbl = false;
                RecomputeIpl(Clock);
            }
            else if (level == 2 && _hbl)
            {
                _hbl = false;
                _hblReleaseAt = -1;
                RecomputeIpl(Clock);
            }

            if (level == 6 && _machine.Timers.TryVector(instant, out byte vector))
            {
                data = vector;
                vectorProvided = true;
            }
            else if (level == 6)
            {
                faulted = true;   // a stale acknowledge is a bus error → spurious vector 24
            }

            if (faulted)
            {
                BusFaults++;
                Write(instant, Wires.Answer, 0x0002, 0x0002);
            }
            else
            {
                BusAnswers++;
                Write(instant, Wires.Md, 0xFFFF, data);
                Write(instant, Wires.Answer, 0x0007, (ushort)(vectorProvided ? 0x0005 : 0x0001));
            }

            return;
        }

        Access(instant, address, size, isWrite, lane, data, ref data, ref faulted);

        if (faulted)
        {
            BusFaults++;
            Write(instant, Wires.Answer, 0x0002, 0x0002);
        }
        else
        {
            BusAnswers++;
            if (!isWrite)
            {
                Write(instant, Wires.Md, 0xFFFF, data);
            }

            Write(instant, Wires.Answer, 0x0001, 0x0001);
        }
    }

    /// <summary>
    /// One word cycle performed **by a granted master** on the bus (`design/blitter.md` §4–§5): the
    /// master drives the address, this chip's decode times the cycle and the store answers — the ten
    /// muxes pass the bus address on an external slot, so there is one decode, not two (sheet 23).
    /// <para>
    /// **No record.** A master's payload is not a crossing — the disk burst's eight words are not
    /// records either (`design/crossings.md` §4); what the instruments fold is the ownership change
    /// around the loop, not the words inside it. A cycle the decode faults answers 0 and stores
    /// nothing: the `BERR` path is B8 and stays open (`design/emulator-limitations.md`).
    /// </para>
    /// </summary>
    public ushort MasterWordCycle(long instant, uint address, bool isWrite, ushort writeValue)
    {
        uint bus = address & 0x00FFFFFE;      // A0 never reaches the bus; the part takes word addresses
        _busAddress = bus;                    // the muxes' `A` lanes: the master's own address (sheet 19)

        ushort data = isWrite ? writeValue : (ushort)0;
        bool faulted = false;

        Access(instant, bus, 1, isWrite, 0, writeValue, ref data, ref faulted);
        return faulted ? (ushort)0 : data;
    }

    void Access(long instant, uint address, int size, bool isWrite, int lane, ushort writeValue, ref ushort data, ref bool faulted)
    {
        if (address < 0x400000)
        {
            if (_romAtZero && address < 8 && !isWrite)
            {
                // the reset vectors are read from the ROM the GLUE maps over address zero; every other
                // low address is RAM, which is what lets the startup install its early handlers there
                AccessRom(address, size, isWrite, lane, ref data);
                return;
            }

            // the GSTMCU's MMU decides which physical cell a logical address reaches; past the two
            // banks' logical total there is no RAM on this machine at all, which is a bus error
            int physical = TranslateRam(address);
            if (physical < 0)
            {
                faulted = true;
                return;
            }

            AccessRam(physical, size, isWrite, lane, writeValue, ref data);
            return;
        }

        if (address >= 0xE00000 && address < 0xE40000)
        {
            AccessRom(address - 0xE00000, size, isWrite, lane, ref data);   // the 256K image at $E00000
            return;
        }

        // the I/O page comes first: the ROM's second window starts at $FC0000 and would otherwise
        // swallow every register access from $FF8000 up, silenty reading ROM bytes instead
        if (address >= 0xFF8000)
        {
            AccessIo(instant, address, size, isWrite, lane, writeValue, ref data, ref faulted);
            return;
        }

        if (address >= 0xFC0000)
        {
            AccessRom(address - 0xFC0000, size, isWrite, lane, ref data);   // and at $FC0000
            return;
        }

        if (address >= 0xFA0000 && address < 0xFC0000)
        {
            data = 0xFFFF;   // no cartridge in the port: reads float high, nothing faults
            return;
        }

        faulted = true;
    }

    // ---- the MMU's decode ------------------------------------------------------------------
    // A logical bank size comes from $FF8001 (bits 3-2 for bank 0; the GSTMCU gives both banks the
    // same size, which is Hatari's STMemory_MMU_ConfToBank on an STE), the population is two 512 KB
    // banks, and each bank cell is reached by the address bits the DRAMs actually have. This is
    // STMemory_MMU_Translate_Addr_STE ported: with a 512 KB bank $40008 and $8 are different cells,
    // with a 128 KB bank they are the same one — and that difference is exactly what EmuTOS's pattern
    // test in bios/memory.S reads to size the machine.
    const int RamBankBytes = 512 * 1024;

    static int MmuBankBytes(int code) => code switch
    {
        0 => 128 * 1024,
        1 => 512 * 1024,
        2 => 2 * 1024 * 1024,
        _ => 0,                                  // 3 is not a size the GSTMCU decodes
    };

    /// <summary>The physical byte a logical address reaches, or -1 if the MMU does not decode it.</summary>
    int TranslateRam(uint address)
    {
        // the MMU decodes the 4 MB below the I/O page and nothing above it
        if (address >= 0x400000) return -1;

        int logicalBank = MmuBankBytes((_memConfig >> 2) & 0x3);
        if (logicalBank == 0) logicalBank = 128 * 1024;   // an undecoded config still answers the low bank
        int total = 2 * logicalBank;

        if (address < logicalBank) return (int)(address & (RamBankBytes - 1));
        if (address < total) return RamBankBytes + (int)((address - logicalBank) & (RamBankBytes - 1));

        // Below 4 MB the strobes still come out, so a logical address past the configured banks aliases
        // onto the population by the bits the DRAMs have — which is what lets EmuTOS's early stack sit
        // at $602E0206 while the machine still reports a 1 MB configuration.
        return (int)(address & (2 * RamBankBytes - 1));
    }

    void AccessRam(int physical, int size, bool isWrite, int lane, ushort writeValue, ref ushort data)
    {
        // RAS0/RAS1 pick the bank, then the word's 18 remaining bits are 9 row bits (latched on RAS)
        // and 9 column bits (latched on CAS). Splitting them one bit off makes bit 9 belong to both,
        // and then a 512 KB bank wraps every 256 KB — which reads as "the RAM is half its size".
        int bank = physical >> 19;
        int word = (physical >> 1) & 0x3FFFF;
        int row = (word >> 9) & 0x1FF;
        int column = word & 0x1FF;

        if (size == 0)
        {
            if (isWrite) _ram.WriteByte(bank, row, column, (Lane)lane, (byte)writeValue);
            else data = _ram.ReadByte(bank, row, column, (Lane)lane);
            return;
        }

        if (isWrite) _ram.Write(bank, row, column, writeValue);
        else data = _ram.Read(bank, row, column);
    }

    void AccessRom(uint offset, int size, bool isWrite, int lane, ref ushort data)
    {
        if (isWrite)
        {
            return;   // the ROM is read-only: the write is accepted and does nothing
        }

        int word = (int)((offset & 0x3FFFE) >> 1);
        data = size == 0 ? _rom.ReadByte(word, (Lane)lane) : _rom.Read(word);
    }

    // =========================================================================================
    // The disk DMA counter and the burst it addresses (`design/system-control-unit.md` §14). The
    // counter is this chip's — sheet 16's DMAH/DMAM/DMAL — and the cycles are this chip's too: U300
    // drives data and asks on RDY, the memory controller addresses and times the eight words.
    // =========================================================================================

    /// <summary>
    /// One access to the 24-bit pointer: high byte at <c>$FF8609</c>, mid at <c>$FF860B</c>, low at
    /// <c>$FF860D</c>. Software writes low → mid → high (Atari's guide; Hatari's ripple-carry note
    /// lives on the low byte) and only 22 bits reach the DRAM decode.
    /// </summary>
    void Counter(uint address, int size, bool isWrite, ushort writeValue, ref ushort data)
    {
        int shift = address switch
        {
            0xFF8609 => 16,
            0xFF860B => 8,
            _ => 0
        };

        if (isWrite)
        {
            _dmaAddress = (_dmaAddress & ~(0xFFu << shift)) | (((uint)writeValue & 0xFF) << shift);
            _dmaAddress &= 0x3FFFFF;
            RegisterWrites++;
            return;
        }

        _ = size;      // a byte access is the only one the 68000 can make to these three odd addresses
        data = (ushort)((_dmaAddress >> shift) & 0xFF);
    }

    /// <summary>
    /// The FIFO the burst moves, **published once per transfer** by the controller. The *direction*
    /// is not passed — it is this chip's own latch, off the same `$FF8606` store the controller reads
    /// (§14's one register decoded twice), which is exactly the board's wiring: there is no direction
    /// wire between the two packages.
    /// <para>
    /// It is also the exact guard on this chip's two extra wakes. `RDY` and `BG` are registered only
    /// while a FIFO is published, because nothing else can move them: `RDY` is written only inside a
    /// transfer's block loop, and `BG` is granted only to a request already up. With no transfer in
    /// flight the subscription could not fire, so not arming it changes no state, no output and no
    /// later sample — the same argument as #162's guard on the BUS CONTROL unit — and it keeps this
    /// chip's 24 700 wakes a frame at the cost they had before the chain existed (`G8`).
    /// </para>
    /// </summary>
    public void ArmBurst(byte[] fifo) => _burstFifo = fifo;

    /// <summary>The transfer is over: the controller withdraws the FIFO and the two wakes with it.</summary>
    public void DisarmBurst() => _burstFifo = null;

    /// <summary>
    /// The two wires of the grant chain this chip listens to, drained to its own clock: `RDY`'s
    /// edges (the request) and `BG`'s (the grant, relayed by `U101`). A cursor per wire, and an
    /// absent record leaves the cursor where it is — the subscription is what wakes this chip.
    /// </summary>
    void ConsumeGrantChain()
    {
        if (_burstFifo is null)
        {
            return;          // no transfer in flight: neither wire can have moved
        }

        ValueLog ready = _readyLog;
        int at = ready.IndexAfter(_rdySeq);
        if (at < 0 && ready.Count > 0)
        {
            _rdySeq = ready[^1].Seq;      // the ring trimmed: a record nobody can act on is dropped
        }

        for (; at >= 0 && at < ready.Count; at++)
        {
            Record record = ready[at];
            _rdySeq = record.Seq;
            if (record.Instant <= Clock)
            {
                ServeReady(Clock, (record.Value & 0x0001) == 0);
            }
        }

        ValueLog grant = _grantLog;
        at = grant.IndexAfter(_grantSeq);
        if (at < 0 && grant.Count > 0)
        {
            _grantSeq = grant[^1].Seq;
        }

        for (; at >= 0 && at < grant.Count; at++)
        {
            Record record = grant[at];
            _grantSeq = record.Seq;
            if (record.Instant <= Clock)
            {
                ServeGrant(Clock);
            }
        }
    }

    /// <summary>
    /// `RDY`'s own edge: the burst asks for the bus. **The relay is here** — this chip pulls `BR`
    /// on `RDY`'s behalf and adds no wake of its own, because it is already awake for the record.
    /// The request is latched: a level held for the whole burst asks once, not once per wake.
    /// </summary>
    void ServeReady(long instant, bool asserted)
    {
        if (!asserted || _burstWanted || _bgack || _burstFifo is null)
        {
            return;
        }

        _burstWanted = true;
        _machine.Grant.Br.Drive(this, instant, true);
    }

    /// <summary>
    /// The grant's edge — through the relay, so this chip samples its own `BGI` pad and not the
    /// CPU's net (a blitter that is the master consumes the grant). Taking it asserts `BGACK` for
    /// the whole burst and opens the first of the eight word cycles.
    /// </summary>
    void ServeGrant(long instant)
    {
        if (!_burstWanted || _bgack || !Pads.BGI)
        {
            return;
        }

        _bgack = true;
        BurstGrants++;
        _machine.Grant.Bgack.Drive(this, instant, true);

        _burstWord = 0;
        _burstAt = instant;
    }

    /// <summary>
    /// One word cycle: **one resume, one access** (ADR 0019 §5). The address is this chip's own
    /// counter, and the counter moves one word per cycle — the sixteen bytes are the burst's span,
    /// never an arithmetic step at its end. The data goes through the FIFO the two packages share,
    /// which on the board is `MD0–MD15`: a burst's word is not a record (six records a burst is the
    /// chain, and the payload of a DMA cycle is not a crossing).
    /// <b>Terminal count does not touch the pointer</b>: it stops advancing and the next operation
    /// rewrites it (§4.4).
    /// </summary>
    void BurstCycle(long instant)
    {
        int at = (int)(_dmaAddress & 0x3FFFFF);
        int physical = TranslateRam((uint)at);
        int first = _burstWord * 2;

        if (_burstFifo is { } fifo)
        {
            if (_dmaWrite)
            {
                // memory → device: the cycle reads the word and the controller takes the bytes
                ushort word = 0;
                if (physical >= 0)
                {
                    AccessRam(physical, 1, false, 0, 0, ref word);
                }

                fifo[first] = (byte)(word >> 8);
                fifo[first + 1] = (byte)word;
            }
            else
            {
                // device → memory: the controller's bytes are the word this cycle stores
                ushort word = (ushort)((fifo[first] << 8) | fifo[first + 1]);
                if (physical >= 0)
                {
                    AccessRam(physical, 1, true, 0, word, ref word);
                }
            }
        }

        _busAddress = (uint)at;          // the muxes' `A` lanes: the granted master's address, this slot
        _dmaAddress = (uint)((at + 2) & 0x3FFFFF);
        BurstCycles++;
        _burstWord++;
        _burstAt = instant + BurstCycleTicks;
    }

    /// <summary>
    /// The release handshake, in the order the design draws it: the acknowledge falls first and the
    /// request with it (`G` is negated only after `A`, §5.3 — and a requester that dropped `BR`
    /// first would let the CPU grant a bus nobody wants). Two records, and the CPU's own unit is
    /// what returns the part to `top` when it sees the second.
    /// </summary>
    void EndBurst(long instant)
    {
        _bgack = false;
        _burstWanted = false;
        _burstAt = -1;
        DiskBursts++;

        _machine.Grant.Bgack.Drive(this, instant, false);
        _machine.Grant.Br.Drive(this, instant, false);
    }


    void AccessIo(long instant, uint address, int size, bool isWrite, int lane, ushort writeValue, ref ushort data, ref bool faulted)
    {
        // ---- the Blitter (U101): $FF8A00–$FF8A3F, the window (§8) ---------------------------
        // The flip (#165): the block answered, so the guest can reach the engine. The decode is the
        // die's own — sixteen word selects over A1–A5, the last of them ($3E/$3F) answering zero — and
        // it lives in the chip because the strobes are the decode: `wrWordSel` needs both of a word
        // register's strobes, the four byte fields take theirs, and the read mux drives the whole word
        // for either (`design/blitter.md` §2). `address` already carries the byte's lane (`Access` puts
        // `| (lane & 1)` back before the decode), and `instant` is the wake the cycle is answered at.
        // Nothing faults here any more; a fault is EmuTOS's old blitter-detection answer and the
        // desktop is the witness that the AES's own path now completes (design/blitter.md §8).
        if (address >= 0xFF8A00 && address <= 0xFF8A3F)
        {
            // A byte write reaches the part with its byte on **both** halves of the bus (the 68000 puts
            // it there and `UDS`/`LDS` pick the half), so the decode forms the duplicated word before
            // the lane is taken — the same rule the palette's latch states (`AccessShifterOrDma`).
            ushort value = size == 0 ? (ushort)((writeValue & 0xFF) * 0x0101) : writeValue;
            ushort word = _machine.Blitter.Register((int)(address - 0xFF8A00), value, isWrite, size, instant);
            if (!isWrite && size == 0)
            {
                // The die's read mux drives the whole word for either strobe (`csRdSel`), so a byte
                // load takes the lane it asked for: even (D15-D8) is the high half — `$FF8A3C`'s
                // status byte — and odd is the low half (`$FF8A3D`'s skew byte). The CPU reads a
                // byte from the low lane, as every store normalizes it, so the SCU picks the lane:
                // without this, `tas $FF8A3C` (EmuTOS's blitter wait) read the SKEW byte, whose
                // FXSR bit reads as BUSY and loops for ever after any FXSR blit.
                word = (address & 1) == 0 ? (ushort)(word >> 8) : (ushort)(word & 0xFF);
            }
            data = word;
            return;
        }

        // ---- the MFP: $FFFA01–$FFFA3F, odd bytes ------------------------------------------
        if (address >= 0xFFFA00 && address <= 0xFFFA3F)
        {
            // #130's row 5, decided here rather than in the chip: `RS1–RS5` are `A1–A5`, so every one of
            // the MFP's registers sits at an odd address, and `DS` is tied to the **lower** data strobe.
            // The even byte of the window therefore selects no register and the part does not answer it:
            // the cycle gets no `DTACK` and the System Control Unit reports a bus fault. Hatari's own
            // decode agrees by omission (ioMemTabST.c lists $fffa01…$fffa3f only, and the unassigned
            // bytes take its `IoMem_BusErrorEvenRead`), and this is the one place the decision can live:
            // the register file is handed `address & 0x3F` and cannot tell the lanes apart.
            // **A word cycle is not that case (#340)**: it asserts both strobes, so LDS reaches the MFP
            // and the select (A1–A5, with no A0) names the odd register beside the even address; the
            // low byte is the register and the high byte floats ($FF). Both oracles agree (Hatari's
            // wget calls the handler at the odd byte, Steem ior.cpp:855 checks `lds`).
            if ((address & 1) == 0 && size == 0)
            {
                faulted = true;
                return;
            }

            // The select is a crossing, not a function call (crossings.md: MFPCS, one record per
            // access): the record is what wakes the chip, which then re-arms its counters' deadlines.
            // Without it a chip suspended on an old deadline never learns that software just
            // programmed a new one — which is how the 200 Hz tick stayed dead while TCDCR/TCDR read
            // back 0x51/192 and IERA/IMRA both said Timer C was enabled and unmasked.
            int index = (int)(address - 0xFFFA00) & 0x3F;
            int register = (index | 1) & 0x3F;   // A1–A5 with no A0: a word answers the odd register

            ushort answer = _machine.Timers.Register(register, writeValue, isWrite, instant);
            data = isWrite || size == 0 ? answer : (ushort)(0xFF00 | (answer & 0xFF));
            Write(instant, Wires.MfpSelect, 0xFFFF, (ushort)((register << 8) | (isWrite ? 0x80 : 0x00)));
            return;
        }

        // ---- the keyboard ACIA and MIDI: Controllers ---------------------------------------
        if (address >= 0xFFFC00 && address <= 0xFFFC07)
        {
            if (size != 0)
            {
                // The two ACIAs sit at even addresses, wired to D15–D8; a word cycle takes the
                // high byte for the even register and does not strobe the byte-only odd alias
                // (Hatari's `IoMemTable_STE` $FFFC00/$FFFC02 rows plus the void odd bytes).
                int even = (int)((address & 0xFFFE) - 0xFFFC00);
                ushort answer = _machine.Controllers.Register(even, (ushort)(writeValue >> 8), isWrite, instant);
                data = isWrite ? (ushort)0 : (ushort)(((answer & 0xFF) << 8) | 0x00FF);
            }
            else
            {
                data = _machine.Controllers.Register((int)(address - 0xFFFC00), writeValue, isWrite, instant);
            }

            return;
        }

        // ---- the sound channel's own registers (the memo's map: $FF8901, $FF8903–13) ------
        // `$FF8900–$FF89FF` used to fall through to the block's flat array (a latch nothing read
        // back). The memo's ten addresses are the channel's now; the rest of the page keeps the
        // block's behaviour, because the memo's map does not name it and no software in the corpus
        // reads it.
        if (AccessSoundChannel(instant, address, isWrite, ref data, writeValue))
        {
            return;
        }

        if (address < 0xFF9000)
        {
            AccessShifterOrDma(instant, address, size, isWrite, lane, writeValue, ref data, ref faulted);
            return;
        }

        // ---- the port block: the joypads, the pads and the pen — Controllers -------------------
        // $FF9200–$FF9217 is the joypad and pads block and $FF9220/$FF9222 the light pen's; they are
        // Controllers' (design/subsystems-spec.md §1, partition-audit's address row, and
        // design/input-path.md §8's correction). The range used to be routed to Sound under a
        // "Microwire" label written before the 2026-11-11 ruling that moved Microwire to
        // $FF8922/$FF8924, and $FF9220/$FF9222 decoded nowhere at all. Nothing in the corpus drives
        // either block, and the chip answers the empty port: no pad, no pen (§8's scope ruling).
        // D8 — the model routes the whole window to Controllers.PortBlock: the 2026-12-01 scope
        // ruling ("keyboard, mouse, joysticks, not pads and pen") makes unassigned cells answer the
        // empty-port idle $FF, while Hatari STE voids the gap cells and Steem joy.c returns Illegal.
        // Nothing in the corpus reads them; the divergence stays named (design/input-path.md §8).
        if ((address >= 0xFF9200 && address <= 0xFF9217) || (address >= 0xFF9220 && address <= 0xFF9222))
        {
            data = _machine.Controllers.PortBlock(address, size, writeValue, isWrite, out bool portFault);
            faulted = portFault;
            return;
        }

        // ---- Microwire and DMA sound: Sound -------------------------------------------------
        if (address >= 0xFF8900 && address <= 0xFF89FF)
        {
            data = _machine.Sound.Page((int)(address & 0xFF), writeValue, isWrite, instant);
            return;
        }

        // D8 — addresses no block claims fault: $FF9000-$FF9001 (no select on the GSTMCU decode
        // sheets; Hatari STE voids it) and the absent RTC range $FFFC21-$FFFC3F. The 1040STE has no
        // RTC chip or battery (research/schematic-evidence.md §6; partition-audit finding 4
        // withdrawn); the GSTMCU decode draws RTCCS/RTCRD/RTCWR space but nothing on this board
        // answers, so the bus takes a fault (Hatari STE voids the RTC). The port block's own gap
        // cells are answered above, not here. No corpus path reaches them; D8 names the family.
        faulted = true;
    }

    void AccessShifterOrDma(long instant, uint address, int size, bool isWrite, int lane, ushort writeValue, ref ushort data, ref bool faulted)
    {
        int index = (int)(address - 0xFF8000);

        // #387 — the two forbidden video gaps fault every access, read and write. Both oracles
        // agree: Hatari STE has no ioMemTabSTE entry there (ioMemTabSTE.c:102-103,118-124,
        // default bus-error region ioMem.c:117-134) and Steem returns BERR for $10-$3F and
        // ad_byte > $7E (ior.cpp:286-288,296-298). A word cycle at an even address in a gap has
        // both bytes in the gap and faults too; the word block below stays valid at $FF820E.
        if ((address >= 0xFF8210 && address <= 0xFF823F)
            || (address >= 0xFF8280 && address <= 0xFF82FF))
        {
            faulted = true;
            return;
        }

        // #387 — STE void-zero locations ($FF820B, $FF8262/63, $FF8266-$FF827F): read $00 and
        // ignore stores. Intercepted ahead of the palette/Shifter/word-block branches; a word
        // access is void only when both its bytes are (the $FF820A/$FF820B pair composes the
        // stored sync byte with a zero low byte, so it stays in the word block).
        if (IsVoidZero(address) && (size == 0 || IsVoidZero(address + 1)))
        {
            if (!isWrite)
            {
                data = 0x0000;
            }

            return;
        }

        if (address >= 0xFF8240 && address <= 0xFF825F)
        {
            // #388 — a byte load takes the lane the CPU asked for: even = high half, odd = low
            // half, normalised to the low-lane byte the 68000 model carries (Hatari video.c:
            // 5479-5500 + IoMem_bget; Steem ior.cpp:90-130,1094 io_read_b). Word loads answer
            // the full word and byte writes keep the 16-bit duplication below.
            if (size == 0 && !isWrite)
            {
                ushort answer = _machine.Video.RegisterPalette(instant, (int)((address - 0xFF8240) >> 1), 0, false);
                data = (address & 1) == 0 ? (ushort)((answer >> 8) & 0xFF) : (ushort)(answer & 0xFF);
                return;
            }

            // a byte write reaches a 16-bit register: the 68000 puts the byte on both halves of the
            // bus and the palette's latch takes the word, so `move.b #7,$FF8240` reads back
            // `$0707` (design/video.md §4, S2). The size lives here and only here — Video is handed
            // the word the latch would hold, which is what its anchor records. #350 decision 5:
            // the 1040STE's palette stores and reads back 12 bits (`& 0x0FFF`), so the High byte's
            // top nibble is dropped in Video.RegisterPalette after this byte duplication; the
            // paint already used 12 bits, and a byte store of $07 still gives $0707.
            ushort value = size == 0 ? (ushort)((writeValue & 0xFF) * 0x0101) : writeValue;
            data = _machine.Video.RegisterPalette(instant, (int)((address - 0xFF8240) >> 1), value, isWrite);
            return;
        }

        // `$FF8000–$FF823F` has no word register: a word cycle spans two byte addresses, the even
        // byte on D15–D8 (the high half) and the odd byte on D7–D0 (the low half) — the 68000 has
        // no A0 and asserts both strobes. #340's lane sweep: `move.w` to the block therefore
        // reaches BOTH byte lanes (the oracles' per-byte decomposition), not one of them.
        if (size != 0 && address >= 0xFF8000 && address < 0xFF8240)
        {
            byte high = LaneByte(instant, address, isWrite, (byte)(writeValue >> 8));
            byte low = LaneByte(instant, address + 1, isWrite, (byte)writeValue);
            data = isWrite ? (ushort)0 : (ushort)((high << 8) | low);
            return;
        }

        if (address >= 0xFF8260 && address <= 0xFF8265)
        {
            if (size == 0)
            {
                // #350 decision 4: Video stores the full latched byte but masks the read-back of
                // the mode pair ($FF8260/61) to bits 0–1; the scroll pair ($FF8264/65) still reads
                // back as written. $FF820A keeps its stored read-back (unused bits low; oracles
                // force them high — D2). D3 — $FF8262/$FF8263 have no confirmed function (the
                // partition audit marks $FF8263 one uncertain line in Hatari's scroll path); the
                // Shifter's register array keeps them as latches while Hatari STE voids them. Both
                // are named divergences, not ruled here.
                data = _machine.Video.RegisterShifter(index, (ushort)(writeValue & 0xFF), isWrite);
            }
            else
            {
                // The Shifter's two pairs — mode (860/861) and scroll (864/865) — are two byte
                // registers on the two strobes; a word write lands both and a word read answers
                // both halves (Hatari's SIZE_BYTE rows at 60/61 and 64/65 with IoMem_WriteWord).
                // The read-back mask for 60/61 is Video's (decision 4), so a word read composes
                // the masked mode byte above and the plane-mode byte below.
                int even = (int)((address & 0xFFFE) - 0xFF8000);
                if (isWrite)
                {
                    _machine.Video.RegisterShifter(even, (ushort)(writeValue >> 8), true);
                    _machine.Video.RegisterShifter(even + 1, (ushort)(writeValue & 0xFF), true);
                }
                else
                {
                    byte high = (byte)_machine.Video.RegisterShifter(even, 0, false);
                    byte low = (byte)_machine.Video.RegisterShifter(even + 1, 0, false);
                    data = (ushort)((high << 8) | low);
                }
            }

            if (isWrite) RegisterWrites++;
            return;
        }

        switch (address)
        {
            case 0xFF8001:
                // RCONFIG / WCONFIG: the MMU's bank sizes (sheet 3). Four bits reach the array's
                // decode, and a load answers the latch — no word-lane mirroring, because the field
                // is the byte and nothing reads a word out of it.
                if (isWrite)
                {
                    WriteRegister(address, (byte)(writeValue & 0xFF));
                }
                else
                {
                    data = ReadRegister(address);
                }

                return;

            case 0xFF8201:
            case 0xFF8203:
            case 0xFF8205:
            case 0xFF8207:
            case 0xFF8209:
            case 0xFF820A:
                // D2 — the sync selector reads back the stored byte. The die study draws the
                // SYNCSEL latch and its read net (sheet 29, study §5.6) with no pull-up evidence on
                // unused bits 2-7; Hatari/Steem OR bits 2-7 high as an implementation convention.
                // The 2026-11-21 ruling stores bit 0 and ignores interlace/genlock (design/video.md),
                // and #350 decision 4 masked only the Shifter mode pair. Named divergence, not a probe.
            case 0xFF820D:
            case 0xFF820F:
            {
                // The video base and the counter's read nets, the sync selector (`SYNCSEL`) and the
                // line width (`LINEWID`) — the block's read nets that the decode also reaches as a
                // window. A word load mirrors the byte into both lanes, which is the 8-bit register
                // on a 16-bit bus. The counter pair has no write net, so a store there changes
                // nothing and is not counted as a register write.
                if (isWrite)
                {
                    WriteRegister(address, (byte)(writeValue & 0xFF));
                    if (SystemControlUnit.HasWriteNet(address))
                    {
                        RegisterWrites++;
                    }
                }
                else
                {
                    byte held = ReadRegister(address);
                    data = size == 0 ? held : (ushort)(held | (held << 8));
                }

                return;
            }

            case 0xFF8604:
            case 0xFF8606:
            case 0xFF8608:
            case 0xFF860A:
            case 0xFF860C:
            case 0xFF860E:
                // #350 decision 1: U300 is word-only. Both oracles bus-error a byte access to
                // $FF8604/06 and their A1 aliases 08/0A/0C/0E (Hatari SIZE_WORD rows +
                // FDC_DiskController*/FDC_Dma* handlers calling M68000_BusError on SIZE_BYTE;
                // Steem ior.cpp:286–288 requiring the word mask); the die study's §4.6/§5.8 calls
                // this documented. U300 itself has D0–D15 and A1 only — no byte strobes, no BERR
                // pin — so the fault is assumed to be U400's decode, not a measured silicon fact.
                if (size == 0)
                {
                    faulted = true;
                    return;
                }

                // Two packages, one store: U300 keeps the mode word, this chip keeps the direction
                // (`design/disk-path.md` §4's correction of 2026-11-29, the $FF8260 precedent).
                if (isWrite && (address == 0xFF8606 || address == 0xFF860E))
                {
                    _dmaWrite = (writeValue & 0x0100) != 0;
                }

                data = _machine.Disk.Register((int)(address & 0x0F), writeValue, isWrite, instant);
                return;

            case 0xFF8609:
            case 0xFF860B:
            case 0xFF860D:
                // The 24-bit DMA pointer is this chip's (sheet 16, DMAH/DMAM/DMAL): high at $09,
                // mid at $0B, low at $0D — so software writes it low → mid → high, and only 22 bits
                // are implemented (writing $41 to the high byte is $01).
                Counter(address, size, isWrite, writeValue, ref data);
                return;
        }

        if (address >= 0xFF8800 && address <= 0xFF88FF)
        {
            // D6 — the odd addresses $FF8801/$FF8803 mirror the PSG ports one byte above. The
            // chip seam selects the port by bit 1 and ignores bit 0 (the byte lane), so an odd
            // address resolves to the same register; this is the model's design choice, while both
            // oracles list the odd bytes as void. #350 decision 3 ruled the $FF8802 data-port read
            // ($FF), not the mirror. $FF8900's byte-as-SCNTL convenience is the same family
            // (SystemControlUnit.Sound.cs). Named divergence.
            // A word cycle at an even PSG port address uses the high byte: the PSG is wired to
            // D15–D8 at its even addresses, and the odd address beside it is the byte-only shadow
            // (a word cycle ignores it — Hatari's `PSG_ff8801_WriteByte` guards on SIZE_BYTE; a
            // word read answers the port on the high lane and the floating low lane as $FF).
            // #350 decision 3: Sound's data-port READ now answers $FF (Hatari psg.c:531–535;
            // Steem ior.cpp:437–467; both oracles float $FF8802), while the selected-register
            // read-back stays at $FF8800 (EmuTOS Giaccess/port-A shadow; Hatari psg.c:510–514).
            // So a word read at $FF8802 is $FFFF and a byte read is $FF; a word read at $FF8800
            // still hosts the selected register in its high lane (`$22FF`). Datasheet read-mode
            // wording names the data port, leaving the die unprobed — a ruled family law.
            if (size != 0)
            {
                ushort answer = _machine.Sound.Register(index & 0xFF, (ushort)(writeValue >> 8), isWrite, instant);
                data = isWrite ? (ushort)0 : (ushort)(((answer & 0xFF) << 8) | 0x00FF);
            }
            else
            {
                // The PSG's own clock answers the cycle: its counters are advanced to this instant
                // before the register is read or written, so a readback reflects the state the
                // access found.
                data = _machine.Sound.Register(index & 0xFF, writeValue, isWrite, instant);
            }

            // Port A is the board's select lines, not the sound chip's business: the drives see them
            // the instant the PSG's port changes (`design/disk-path.md` §4, #125).
            if (isWrite)
            {
                _machine.Disk.ApplyBoard(instant);
            }

            return;
        }

        // ---- the SNDCS page's remaining registers: Sound's -----------------------------------
        // `$FF8920`/`$FF8921` SAMPMOD and the Microwire latches at `$FF8922`/`$FF8924` are Sound's
        // (`design/sound-path.md` §7), and the design's own partition row puts them behind this
        // chip's `SNDCS` decode. They used to fall into the block's catch-all latch below — the
        // array answering a store with its own byte — which is why `Sound.Page` had never been
        // reached by anything: a page that decodes nowhere answers everything, and no check could
        // see it (#158).
        if (address >= 0xFF8920 && address <= 0xFF892F)
        {
            // The SNDCS decode is **five registers wide**, not sixteen: SAMPMOD's word at $FF8920/
            // $FF8921, the Microwire's word at $FF8922/$FF8923 and its mask at $FF8924/$FF8925. A read
            // past them answers no net and is a bus error — #158 fixed this shape for $FF8920 itself
            // (it decoded nowhere and answered the array instead), and #291 is the same defect one
            // register too wide: `$FF8941` answered a byte, so EmuTOS's Falcon probe succeeded and an
            // STE build of TOS decided this machine had no Microwire.
            if (!isWrite && address > 0xFF8925)
            {
                faulted = true;
                return;
            }

            data = _machine.Sound.Page(index & 0xFF, writeValue, isWrite, instant);
            return;
        }

        // ---- the DMA sound block's empty addresses: a read with no net is a bus error (#291) ----
        // `$FF8900–$FF89FF` is Sound's page, and only eleven of its bytes have a read net: the
        // channel's ten (SCNTL, the frame's base and top, the counter's read-only triple — reached
        // above, by `AccessSoundChannel`) and SAMPMOD/the Microwire (reached just above). Everything
        // else in the window is a hole on the die, and a **read** of a hole gets no `DTACK`: the
        // System Control Unit reports a bus fault and the guest takes a bus error. A **store** keeps
        // the array's behaviour (the cell latches and nothing reads it back) — the asymmetry the
        // `HasReadNet`/`HasWriteNet` pair already describes, and the half no software in the corpus
        // depends on.
        //
        // **A word access inside the ten registers is not a hole** (#294): the span is a range of
        // addresses, so an access whose own bytes land inside it answers. The case that broke the
        // STE's own OS is a **word** read of `$FF8900`: `clr.w $FF8900` is a read-modify-write on the
        // 68000, so TOS 1.62's boot reads SCNTL before it clears it (`bios/startup.S:536`) — measured
        // `R ff8900 size 1 pc e002f6` on the first TOS 1.62 boot after #291 landed, then an exception
        // storm and `HALT` at frame 277 with `nvbls 1056`. `AccessSoundChannel` switches on the ten
        // *byte* addresses (`$FF8901`, `$FF8903`…), so a word access at an even base reaches no case
        // and landed on the hole rule. A single byte of a decoded range is still #291's hole — that is
        // the row `check-ste-identity` grades — and `$FF8941`, the Falcon's probe, is outside the range
        // and still faults.
        if (!isWrite && address >= 0xFF8900 && address <= 0xFF89FF)
        {
            uint last = address + (size == 0 ? 0u : 1u);
            bool decoded = (address >= 0xFF8900 && last <= 0xFF8901)
                || (address >= 0xFF8920 && last <= 0xFF8925);
            if (!decoded)
            {
                faulted = true;
                return;
            }
        }

        if (address >= 0xFF8000 && address < 0xFF9000)
        {
            if (isWrite)
            {
                // A store the decoder reaches with no register behind it: the cell bank latches the
                // byte and no read net answers it back (`HasReadNet`'s complement).
                WriteRegister(address, (byte)(writeValue & 0xFF));
            }
            else
            {
                data = NoReadImage;
            }

            return;
        }

        faulted = true;
    }

    /// <summary>
    /// One byte lane of a word access to the SCU's byte-register block (`$FF8000–$FF823F`): a
    /// store lands the byte the 68000 puts on that lane (or, on the read side, the byte the block
    /// drives there); a load of an address with no read net leaves the idle image. A word cycle
    /// asserts both strobes and the 68000 has no `A0`, so both lanes are reached at once.
    /// </summary>
    byte LaneByte(long instant, uint address, bool isWrite, byte written)
    {
        if (isWrite)
        {
            WriteRegister(address, written, instant);
            if (address is 0xFF8001 or 0xFF8201 or 0xFF8203 or 0xFF8205 or 0xFF820A or 0xFF820D or 0xFF820F)
            {
                RegisterWrites++;
            }

            return 0;
        }

        return ReadRegister(address);
    }

    // ---- interrupts -----------------------------------------------------------------------

    /// <summary>
    /// Timers and events asserts or releases <c>IRQ</c>: level 6, nothing else. The instant is the
    /// MFP's — the chip that drove the line — never this chip's own clock: the System Control Unit may
    /// still be suspended at an older instant when the MFP asserts, and an <c>IPL</c> record stamped
    /// there is a record dated before the batch being drained, which resumes the CPU in the past.
    /// </summary>
    public void SetMfpInterrupt(bool asserted, long instant)
    {
        int level = asserted ? 6 : 0;
        if (level == _mfpLevel)
        {
            return;
        }

        _mfpLevel = level;
        RecomputeIpl(instant);
    }

    /// <summary>What the CPU sees on <c>IPL0–IPL2</c> at an instant.</summary>
    public int ResolvedLevelAt(long instant) => Engine.ValueAt(Wires.Ipl, instant) & 0x7;

    // ---- the two stores, for the host ----------------------------------------------------
    public Ram Ram => _ram;
    public Rom Rom => _rom;

    public void Reset()
    {
        Array.Clear(_regs);
        _memConfig = 0x04;
        _romAtZero = true;
        _mfpLevel = 0;
        _resolvedLevel = 0;
        _line = 0;
        _lineStart = 0;
        _frameStart = 0;
        _groupIndex = 0;
        _de = false;
        _blank = false;
        _vbl = false;
        _hbl = false;
        _hblReleaseAt = -1;
        _lineBase = 0;
        _soundAddress = 0;
        _soundFrameBase = 0;
        _soundFrameTop = 0;
        _sintReleaseAt = -1;
        _soundWindow = -1;
        _refreshRow = 0;
        _busAddress = 0;
    }

    ushort ReadMemory(uint address)
    {
        if (address >= 0xE00000 && address < 0xE40000)
        {
            return _rom.Read((int)((address - 0xE00000) >> 1));
        }

        if (address >= 0xFC0000)
        {
            return _rom.Read((int)((address & 0x3FFFE) >> 1));
        }

        if ((_romAtZero && address < 8) || address >= 0x800000)
        {
            return _rom.Read((int)((address & 0x3FFFE) >> 1));
        }

        int physical = TranslateRam(address);
        if (physical < 0) return 0xFFFF;   // nothing drives the bus there

        int bank = physical >> 19;
        int word = (physical >> 1) & 0x3FFFF;
        return _ram.Read(bank, (word >> 9) & 0x1FF, word & 0x1FF);
    }

}
