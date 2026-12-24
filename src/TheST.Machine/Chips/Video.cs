namespace TheST.Machine.Chips;

/// <summary>
/// The raster family a timing machine belongs to (kept for the readers that name it): the colour
/// raster (50/60 Hz) or the high-res (71 Hz) one. It is read off the GSTMCU's timing latch, which
/// is the timing machine's; the pixels come from the Shifter's own plane latch.
/// </summary>
public enum VideoRaster
{
    /// <summary>Low and medium res timing: the 15 kHz colour raster.</summary>
    Colour,

    /// <summary>High-res timing: the 71 Hz raster.</summary>
    Mono
}

/// <summary>
/// The Shifter's plane modes, read from its own plane latch (<c>shmode</c>): 0 low, 1 medium, 2
/// mono (high res). <see cref="Video.PlaneMode"/> adds the stopped value 3.
/// </summary>
public enum VideoMode
{
    /// <summary>`00` — 320 × 200 in 16 colours; 4 ticks a pixel.</summary>
    Low,

    /// <summary>`01` — 640 × 200 in 4 colours; 2 ticks a pixel.</summary>
    Medium,

    /// <summary>`10` — the SM124's 640 × 400; 1 tick a pixel.</summary>
    Mono
}

/// <summary>
/// The Video chip — the GST Shifter (design/beam-raster.md §5, #405): the plane latch, the palette
/// latches, the IR/RR pipeline, the pixel clock mux and the RGB pins.
///
/// <b>The plane latch</b> is the Shifter's own: the last write to <c>$FF8260</c> or <c>$FF8261</c>,
/// low two bits. <c>$FF8260</c>'s bits also reach the GSTMCU's timing latch (SystemControlUnit);
/// <c>$FF8261</c> reaches this chip only. Values: 0 low (4 planes, 4 tick/pixel), 1 medium (2
/// planes, 2 tick/pixel), 2 mono (1 plane, 1 tick/pixel, inverse bit from colour 0's bit 0, border
/// black), 3 <b>stopped</b> — the clock mux outputs nothing.
///
/// <b>The pipeline</b> (research/gst-shifter-implementation.md §3.3–§3.5): LOAD pushes a word into
/// the 4-word IR and a 1 into the 4-stage load register; the pixel clock advances a 4-bit pixel
/// counter that wraps at 16; at a wrap with four loads present, IR → RR reloads (all four words,
/// 64 bits, whatever the mode). Emission reads RR at each pixel clock (chains by mode: four 16-bit
/// chains in low, two 32-bit in medium, one 64-bit in mono), samples the palette at that pixel's
/// own tick, and paints the tube's cells (4/2/1 equal cells). A missed reload shifts out palette 0.
///
/// <b>Lazily, exactly:</b> words arrive on the GSTMCU's derived 16-tick grid (four per group record:
/// G−48, G−32, G−16, G) and pixels are emitted at the pixel clock's own ticks. Every state change
/// that can move the pins — a palette write, a plane-latch write, a DE edge, a line's end — first
/// advances the pixel clock to its own instant, so the latches are always read at the pixel's tick
/// and no journal or held chunk is needed.
/// </summary>
public sealed partial class Video : Chip, IVideoView
{
    /// <summary>The SM124's two pixel values: paper white and black, 0RGB, palette bypassed.</summary>
    public const ushort MonoWhite = 0x0FFF;
    public const ushort MonoBlack = 0x0000;

    readonly Machine _machine;
    readonly ValueLog _groupLog;
    readonly ValueLog _mdLog;

    /// <summary>Palette latches, in the part's own 12-bit order (rotation happens at the pixel).</summary>
    readonly ushort[] _palette = new ushort[16];

    /// <summary>The palette latch pre-rotated for the pins (the per-pixel emission reads this, not the latch: G8).</summary>
    readonly ushort[] _palRgb = new ushort[16];

    /// <summary>`$FF8260` … `$FF8265`, byte indexed (<c>offset &amp; 0x3F</c>).</summary>
    readonly byte[] _shifter = new byte[0x26];

    /// <summary>The shared 4-bit HSCROLL latch written by either `$FF8264` or `$FF8265` (#389).</summary>
    byte _hscroll;

    /// <summary>The prefetch flag: the last `$FF8265` write's low nibble is non-zero.</summary>
    bool _prefetch;

    // #538: a scroll write after DE opened on a display line is held for the next line (Hatari's
    // Video_HorScroll_Write: "the new values will be used for line n+1"); the pair takes effect at
    // the line's boundary stored in _hscrollFrom.
    byte _pendingHscroll;
    bool _pendingPrefetch;
    long _hscrollFrom = long.MinValue;

    /// <summary>The Shifter's own plane latch (`shmode`): the last `$FF8260` or `$FF8261` write, low two bits.</summary>
    byte _shmode;

    // ---- the pipeline (research/gst-shifter-implementation.md §3.3–§3.5) -----------------------
    readonly ushort[] _ir = new ushort[4];
    readonly ushort[] _rr = new ushort[4];
    int _loadStages;
    int _pixelCounter;
    int _pixelBit;
    long _nextPixelTick;
    bool _clockRunning;
    bool _launched;

    // ---- the line in flight (the Shifter's own reading of the beam, design §4.6's reader) ------
    long _lineStartTick;
    int _emitShift;
    int _lineNumber = -1;
    int _lineTicks;

    // the DE level read from the wire log (design/crossings.md §2: a level read, no subscription):
    // the Shifter consumes the De records as its pixel clock advances and paints only where DE is high
    ValueLog? _deLog;
    long _deSeq = long.MinValue;
    int _deIndex = -1;
    bool _deLevel;

    // ---- counters, reported never gated -------------------------------------------------------
    public long PixelsEmitted { get; private set; }
    public long Reloads { get; private set; }
    public long MissedReloads { get; private set; }
    public long WordLoads { get; private set; }
    public long StoppedTicks { get; private set; }

    /// <summary>Group records the Shifter has processed (four words each).</summary>
    public long GroupsProcessed { get; private set; }

    long _groupSeq = long.MinValue;

    // ---- the paint run: same-size emitted pixels adjacent in tick, handed to the tube in batches ---
    // (design §6.3's cells): the Shifter resolves a pixel's colour at its own tick and appends it;
    // a full run (16 pixels — one reload's worth) or a break in adjacency flushes it as one
    // Tube.PaintGroup call. Late flushing is safe: cells are disjoint per tick, and a run that is
    // filed after its line closed is placed by instant (the tube's own late-filing rule).
    const int MaxRun = 16;
    readonly ushort[] _run = new ushort[MaxRun];
    long _runStart;
    int _runCount;

    void FlushRun()
    {
        int n = _runCount;
        if (n == 0)
        {
            return;
        }

        _runCount = 0;
        _machine.Tube?.PaintGroup(_runStart, _run, n, 4);
    }

    /// <summary>Hand a pending paint run and held block to the tube now (the GSTMCU calls this before a field seals).</summary>
    public void FlushPendingPaint()
    {
        FlushRun();
        if (_heldStart >= 0)
        {
            FlushHeld(_heldStart + 64);
        }
    }

    void AppendRun(long tick, ushort rgb)
    {
        if (_runCount > 0 && _runStart + ((long)_runCount * 4) != tick)
        {
            FlushRun();
        }

        if (_runCount == 0)
        {
            _runStart = tick;
        }

        _run[_runCount++] = rgb;
        if (_runCount == MaxRun)
        {
            FlushRun();
        }
    }

    // ---- the held block: the steady low-res window's path (G8) ------------------------------------
    // When a group record finds the pipeline at a reload boundary on its own instant, with DE high
    // across the sixteen pixels and no DE edge inside them, the reload and its sixteen resolved
    // colours are taken here in one step; the cells are painted lazily when the pixel clock next
    // moves (a register store or the next group), so a palette or mode write inside the span still
    // splits the block at its own instant as the general path does.
    long _heldStart = -1;
    readonly ushort[] _held = new ushort[16];

    /// <summary>
    /// The held block's pixels with tick before <paramref name="before"/> are painted now (or not,
    /// where DE is low at their pin tick), and the counters are moved as the general path would.
    /// A partial release hands the rest of the reload to the general path (bit = n, counter =
    /// (15 + n) &amp; 15); a full release leaves the state the block already set.
    /// </summary>
    void FlushHeld(long before)
    {
        if (_heldStart < 0)
        {
            return;
        }

        long start = _heldStart;
        long upto = before < start + 64 ? before : start + 64;
        int n = upto > start ? (int)((upto - 1 - start) / 4) + 1 : 0;
        if (n > 16)
        {
            n = 16;
        }

        if (n > 0)
        {
            ApplyDeUpTo(start);
            if (_deLevel && NextDeInstant() > start + (4L * (n - 1)))
            {
                _machine.Tube?.PaintGroup(start, _held, n, 4);
                PixelsEmitted += n;
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    long pin = start + (4L * i);
                    ApplyDeUpTo(pin);
                    if (_deLevel)
                    {
                        _machine.Tube?.Paint(pin, _held[i], 4);
                        PixelsEmitted++;
                    }
                }
            }
        }

        if (n >= 16)
        {
            _heldStart = -1;
            return;
        }

        _heldStart = -1;
        _nextPixelTick = start + (4L * n);
        _pixelCounter = (15 + n) & 15;
        _pixelBit = n;
    }

    /// <summary>
    /// One reload's sixteen low-res window pixels in one step: the group's four words load, the
    /// reload fires at the wrap pixel, the sixteen colours resolve, and the state stands ready at
    /// the next group instant. Returns false — nothing touched — when the state is not at that
    /// boundary (the general path runs).
    /// </summary>
    bool TryEmitLowBlock(long g, ValueLog md, int first)
    {
        if (!_launched || !_clockRunning || Stopped || Mode != VideoMode.Low || _emitShift != 0)
        {
            return false;
        }

        if (_heldStart >= 0)
        {
            FlushHeld(g);
        }

        // the pending group is the one before this record's: its wrap pixel stands at _nextPixelTick,
        // its four words are staged in IR (0xF) and its pixels are all still to be emitted
        long pending = _nextPixelTick;
        if (pending + 64 != g || _pixelCounter != 15 || _loadStages != 0xF || _pixelBit < 16)
        {
            return false;
        }

        ApplyDeUpTo(pending);
        if (!_deLevel || NextDeInstant() <= pending + 60)
        {
            return false;
        }

        // the reload at the pending wrap pixel, then this group's four words load for the next one
        ushort[] rr = _rr;
        rr[0] = _ir[0];
        rr[1] = _ir[1];
        rr[2] = _ir[2];
        rr[3] = _ir[3];
        _loadStages = 0;
        Reloads++;

        ushort[] pal = _palRgb;
        ushort[] held = _held;
        for (int j = 0; j < 16; j++)
        {
            int b = 15 - j;
            int idx = ((rr[0] >> b) & 1)
                      | (((rr[1] >> b) & 1) << 1)
                      | (((rr[2] >> b) & 1) << 2)
                      | (((rr[3] >> b) & 1) << 3);
            held[j] = pal[idx];
        }

        _heldStart = pending;
        _pixelCounter = 15;
        _pixelBit = 16;
        _nextPixelTick = pending + 64;

        Load(md[first].Value);
        Load(md[first + 1].Value);
        Load(md[first + 2].Value);
        Load(md[first + 3].Value);

        return true;
    }



    // ---- the picture, as the checks and the Emulator see it: the tube's face (design §6.2) ---------
    public const int ColourColumns = 1024;
    public const int ColourRows = 758;
    public const int MonoColumns = 896;
    public const int MonoRows = 555;
    public const int MonoPictureColumns = 640;
    public const int MonoPictureRows = 400;
    public const int MonoPictureColumn = 16;   // #408: the SM124 face is 1 tick a column; DE opens at tick 16
    public const int MonoPictureRow = 73;      // #408: face row of field line 66 (555 rows over 501 lines)
    public const long MonoFrameTicks = 448_896;
    public const int LeftBorderColumns = 112;
    public const long FrameTicks = 641_024;

    /// <summary>The tube picture's face: the last field the tube committed.</summary>
    public ReadOnlySpan<ushort> Frame => _machine.Tube is { } tube ? tube.Face : default;

    /// <summary>The instant the committed picture's field began (its VSYNC commit).</summary>
    public long FrameFirstTick => _machine.Tube?.Picture.FirstTick ?? 0;

    public long FrameCompletions => _machine.Tube?.Picture.Fields ?? 0;
    public long ColourFrameCompletions => Raster == VideoRaster.Colour ? FrameCompletions : 0;
    public long MonoFrameCompletions => Raster == VideoRaster.Mono ? FrameCompletions : 0;
    public long LineCompletions => _machine.SystemControlUnit.LineEnds;
    public ReadOnlySpan<ushort> ColourScreen => Frame;
    public ReadOnlySpan<ushort> MonoScreen => Frame;
    public long GroupWrites => GroupsProcessed;
    public long ChunkWrites => GroupsProcessed;
    public long PaletteWritesReplayed { get; private set; }
    public long PaletteWritesDropped { get; private set; }
    public int PrefetchGroups => Prefetch ? 1 : 0;
    public int PixelPhase => PixelPhaseAt(Clock);
    public int PixelPhaseAt(long instant) => PrefetchAt(instant) ? 0 : ScrollAt(instant) & 0x0F;

    public Video(Engine engine, int id, Machine machine)
        : base(engine, id, "Video")
    {
        _machine = machine;
        _groupLog = engine.Log(Wires.Group);
        _mdLog = engine.Log(Wires.Md);
        _deLog = engine.Log(Wires.De);

        Array.Fill(_palette, (ushort)0x0777);
        _palette[0] = 0;
        for (int i = 0; i < 16; i++)
        {
            _palRgb[i] = Rotate(_palette[i]);
        }
    }

    /// <summary>The Shifter's plane latch: the last write to `$FF8260` or `$FF8261`, low two bits.</summary>
    public int PlaneLatch => _shmode & 0x03;

    /// <summary>
    /// The plane mode the pins are wired for: 0 low, 1 medium, 2 mono, 3 stopped. The host's pointer
    /// scale reads this live (ADR 0017 §3.4); value 3 is not a display mode and answers low, the way
    /// the old model read it.
    /// </summary>
    public VideoMode Mode => (_shmode & 0x03) switch
    {
        0x01 => VideoMode.Medium,
        0x02 => VideoMode.Mono,
        _ => VideoMode.Low
    };

    /// <summary>True while the plane latch holds the stopped value 3 (the clock mux outputs nothing).</summary>
    public bool Stopped => (_shmode & 0x03) == 0x03;

    /// <summary>The timing family the GSTMCU's timing latch names (for the readers that ask "raster").</summary>
    public VideoRaster Raster => (_machine.SystemControlUnit.TimingLatch & 2) != 0 ? VideoRaster.Mono : VideoRaster.Colour;

    /// <summary>`$FF8260`'s place in the Shifter's block.</summary>
    public const int ModeRegister = 0x20;

    /// <summary>The prefetch flag: the last `$FF8265` write's low nibble is non-zero (`$FF8265 ≠ 0`).</summary>
    public bool Prefetch => PrefetchAt(Clock);

    /// <summary>The fine-scroll offset the shared latch holds, 0–15 px.</summary>
    public int PixelOffset => ScrollAt(Clock) & 0x0F;

    // ---- the scroll latch at an instant (#538) -------------------------------------------------

    /// <summary>
    /// The shared 4-bit HSCROLL latch as of an instant: a write made after `DE` opened on a display
    /// line is held for the next line (Hatari's `Video_HorScroll_Write`: before `HDE_On` on the
    /// line, or on a line with no display, the value changes at once; else line n+1).
    /// </summary>
    public byte ScrollAt(long instant)
    {
        Materialize(instant);
        return _hscroll;
    }

    /// <summary>The prefetch flag as of an instant (held with the scroll latch).</summary>
    public bool PrefetchAt(long instant)
    {
        Materialize(instant);
        return _prefetch;
    }

    void Materialize(long instant)
    {
        if (_hscrollFrom != long.MinValue && instant >= _hscrollFrom)
        {
            _hscroll = _pendingHscroll;
            _prefetch = _pendingPrefetch;
            _hscrollFrom = long.MinValue;
        }
    }

    /// <summary>
    /// The instant a scroll write lands at: the write instant when it is at or before `DE` opens
    /// on a line with a display (or on a line with none), else the end of the line it fell in.
    /// </summary>
    long ScrollLatchAt(long instant)
    {
        SystemControlUnit scu = _machine.SystemControlUnit;
        if (!scu.VerticalActive)
        {
            return instant;
        }

        (int _, long start, long ticks) = scu.LineGeometryAt(instant);
        long deOn = start + DeOnOffset(ticks);
        return instant <= deOn ? instant : start + ticks;
    }

    /// <summary>The tick into a line at which `DE` opens: 56 clocks (50 Hz), 52 (60 Hz), 4 (high res).</summary>
    static long DeOnOffset(long ticks) =>
        ticks == SystemControlUnit.MonoLineTicks ? SystemControlUnit.MonoDeAssert
        : ticks >= SystemControlUnit.LineTicks ? SystemControlUnit.DeAssertOffset
        : SystemControlUnit.DeAssertOffset - 16;

    /// <summary>Whether the debug capture of the per-tick beam field is on (design §7; off by default).</summary>
    public bool CaptureBeam
    {
        get => _machine.Tube?.Capture ?? false;
        set
        {
            if (_machine.Tube is { } tube)
            {
                tube.Capture = value;
            }
        }
    }

    /// <summary>A palette latch's stored 12-bit value.</summary>
    public ushort Palette(int index) => _palette[index & 15];

    /// <summary>The mode's clock mux ladder: 4, 2 or 1 ticks a pixel (8/16/32 MHz).</summary>
    public static int PixelTicks(VideoMode mode) => mode switch
    {
        VideoMode.Medium => 2,
        VideoMode.Mono => 1,
        _ => 4
    };

    /// <summary>The part's register order rotated into the 0RGB word the pins carry.</summary>
    public static ushort Rotate(ushort word) =>
        (ushort)((RotateNibble(word >> 12) << 12)
                 | (RotateNibble((word >> 8) & 0x0F) << 8)
                 | (RotateNibble((word >> 4) & 0x0F) << 4)
                 | RotateNibble(word & 0x0F));

    static int RotateNibble(int nibble) => ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01);

    /// <summary>The pins' border colour: palette 0 rotated in colour, always black in mono (Atari's specification).</summary>
    ushort BorderColour() => Mode == VideoMode.Mono ? MonoBlack : _palRgb[0];

    public void Launch()
    {
        // the pixel counter's power-on phase: its wraps fall where the group instants do — at
        // ticks ≡ 32 (mod 64) in low res (7), at multiples of 32 in medium (15), of 16 in mono (15)
        _pixelCounter = Mode == VideoMode.Low ? 7 : 15;
        _nextPixelTick = 0;
        _clockRunning = true;
        _launched = true;
        _lineNumber = -1;
        _lineStartTick = 0;
        _emitShift = 0;
        _lineTicks = 0;
        _deSeq = long.MinValue;
        _deIndex = -1;
        _deLevel = false;
        _runCount = 0;
        _heldStart = -1;
        _ = Run();
    }

    /// <summary>
    /// The Shifter's one live wake: the group record (LOAD/DCYC). It also arms its own dates for
    /// the line boundary — read through the design's line-geometry reader, never pulled from the
    /// GSTMCU's fields (design §4.6, §5) — so it closes each line itself before the tube does.
    /// </summary>
    async SimTask Run()
    {
        while (true)
        {
            AdoptLine();
            DrainGroupsBefore(long.MaxValue);

            SystemControlUnit scu = _machine.SystemControlUnit;
            (int line, long start, long ticks) = scu.LineGeometryAt(Clock);
            long end = start + ticks;

            if (Clock >= end)
            {
                // the line is over at the chip's clock: close it and wait for the next group record
                // (the next line's first delivery is its first LOAD window; nothing paints before it)
                DrainGroupsBefore(Clock);
                AdvancePixelClockBefore(Clock);
                await WaitFor(long.MaxValue, Wires.Group, _groupSeq);
                continue;
            }

            // when to look again: the line's end, and once after cycle 56 (the LINE test that decides
            // a colour line's length — a prediction before it may be 16 ticks too long)
            long check = start + 256;
            long wake = Clock < check && check < end ? check : end;
            await WaitFor(wake, Wires.Group, _groupSeq);
        }
    }

    /// <summary>
    /// Read the current line through the GSTMCU's reader and adopt it when it changed: its start,
    /// its length (an 896-tick line carries its first group across the boundary — the 48-tick
    /// cross-line carry of design §5) — the Shifter's own per-line state, no call from the SCU.
    /// </summary>
    void AdoptLine()
    {
        if (!_launched)
        {
            return;
        }

        (int line, long start, long ticks) = _machine.SystemControlUnit.LineGeometryAt(Clock);
        if (line == _lineNumber && start == _lineStartTick && ticks == _lineTicks)
        {
            return;
        }

        _lineNumber = line;
        _lineStartTick = start;
        _lineTicks = (int)ticks;
        FlushRun();
        if (_heldStart >= 0)
        {
            FlushHeld(_heldStart + 64);
        }
        _emitShift = ticks == SystemControlUnit.HiResLineTicks ? 48 : 0;

        // the pixel counter's phase belongs to the line: a wrap must fall on the line's first
        // group instant (the 16-tick word cadence's first fold — tick 64 in high res, 224 on a
        // 2 048-tick line, 208 on a 2 032-tick one). A mode change mid-line leaves the counter on
        // the old clock's phase; the next line's adopt re-phases it (design §5: the law runs
        // inside the timing machine's window and line length).
        int pt = PixelTicks(Mode);
        long firstGroup = ticks == SystemControlUnit.MonoLineTicks ? 64
            : ticks >= SystemControlUnit.LineTicks ? SystemControlUnit.DeAssertOffset
            : SystemControlUnit.DeAssertOffset - 16;

        // the pixel grid itself is snapped back onto the line's own phase (a stop or a mode change can
        // leave the clock off the grid: the pixels of the next line sit on ticks ≡ line start (mod pt))
        long target = start + firstGroup;
        long delta = (((target - _nextPixelTick) % pt) + pt) % pt;
        _nextPixelTick += delta;

        long k = (target - _nextPixelTick) / pt;
        int km = (int)(((k % 16) + 16) % 16);
        _pixelCounter = ((15 - km) % 16 + 16) % 16;
    }

    // ---- the DE level from the wire log -------------------------------------------------------

    /// <summary>
    /// Consume every <c>DE</c> record up to a pin instant; the level holds until the next edge.
    /// The record carrying <c>_deSeq</c> sits at <c>_deIndex</c> while that still holds (a ring trim
    /// shifts indexes and the sequence check notices); the log's own <c>IndexAfter</c> scans from the
    /// tail, and this runs at every emitted stretch (G8).
    /// </summary>
    void ApplyDeUpTo(long pinInstant)
    {
        ValueLog? log = _deLog;
        if (log is null || log.Count == 0)
        {
            return;
        }

        int index;
        int cached = _deIndex;
        if (cached >= 0 && cached < log.Count && log[cached].Seq == _deSeq)
        {
            index = cached + 1;
        }
        else
        {
            index = log.IndexAfter(_deSeq);
            if (index < 0)
            {
                // the ring trimmed past the cursor: the newest record is the level from here on
                if (_deSeq != long.MinValue && log[^1].Seq > _deSeq)
                {
                    _deSeq = log[^1].Seq;
                    _deLevel = log[^1].Value != 0;
                    _deIndex = log.Count - 1;
                }

                return;
            }
        }

        while (index < log.Count)
        {
            Record record = log[index];
            if (record.Instant > pinInstant)
            {
                break;
            }

            _deSeq = record.Seq;
            _deLevel = record.Value != 0;
            _deIndex = index;
            index++;
        }
    }

    /// <summary>The instant of the next unconsumed <c>DE</c> record (the end of a constant stretch).</summary>
    long NextDeInstant()
    {
        ValueLog? log = _deLog;
        if (log is null || log.Count == 0)
        {
            return long.MaxValue;
        }

        int next;
        int cached = _deIndex;
        if (cached >= 0 && cached < log.Count && log[cached].Seq == _deSeq)
        {
            next = cached + 1;
        }
        else
        {
            next = log.IndexAfter(_deSeq);
            if (next < 0)
            {
                return long.MaxValue;
            }
        }

        return next < log.Count ? log[next].Instant : long.MaxValue;
    }

    // ---- the pipeline's advance ---------------------------------------------------------------

    /// <summary>Emit the pixels whose ticks fall before <paramref name="instant"/>.</summary>
    void AdvancePixelClockBefore(long instant)
    {
        if (_heldStart >= 0)
        {
            FlushHeld(instant);
        }

        if (!_clockRunning || _nextPixelTick >= instant)
        {
            return;
        }

        int pt = PixelTicks(Mode);

        while (_nextPixelTick < instant)
        {
            // the DE level at the pixel's pin tick (machine tick less the cross-line carry)
            long pin = _nextPixelTick - _emitShift;
            ApplyDeUpTo(pin);

            if (!Stopped && !_deLevel && _loadStages == 0)
            {
                // No window and no load pending: nothing paints and no reload can fire — fast-forward
                // to the next DE edge (the level can change there) or to the requested instant.
                long limit = instant;
                long nextDe = NextDeInstant();
                if (nextDe != long.MaxValue)
                {
                    long boundary = nextDe + _emitShift;
                    if (boundary > _nextPixelTick && boundary < limit)
                    {
                        limit = boundary;
                    }
                }

                long steps = ((limit - 1 - _nextPixelTick) / pt) + 1;
                if (steps < 1)
                {
                    steps = 1;
                }

                _pixelCounter = (int)((_pixelCounter + steps) & 15);
                _pixelBit = (int)Math.Min(_pixelBit + steps, 1 << 24);
                _nextPixelTick += steps * pt;
                continue;
            }

            if (!Stopped && Mode == VideoMode.Low && _deLevel && _emitShift == 0)
            {
                // the common window path: low res, 4 ticks a pixel, the window constant across the
                // stretch (bounded by the next DE record) — a tight loop, the latches read live.
                // The bulk loop carries EmitOne's per-pixel rules exactly (reload at the counter's
                // wrap when stages are 0xF, the missed reload when the bits ran out), so it needs no
                // particular load stage to start from — the window itself is the gate (G8: 64 000
                // pixels a frame on the desktop take this path)
                long limit = instant;
                long nextDe = NextDeInstant();
                if (nextDe != long.MaxValue && nextDe < limit)
                {
                    limit = nextDe;
                }

                if (limit > _nextPixelTick)
                {
                    EmitLowBulk(limit);
                }

                continue;
            }

            EmitOne();
        }
    }

    /// <summary>
    /// The palette colours of <paramref name="count"/> consecutive low-res pixels from
    /// <paramref name="bit"/> in the current RR (design §5), read from the pre-rotated palette
    /// table. (A Vector128 gather was tried and measured neutral: the per-batch cost is the cell
    /// stores, not the bit gather — the scalar loop stays.)
    /// </summary>
    static void LowColours(ushort[] rr, ushort[] pal, int bit, int count, ushort[] dest, int offset)
    {
        for (int i = 0; i < count; i++)
        {
            int b = 15 - (bit + i);
            int idx = ((rr[0] >> b) & 1)
                      | (((rr[1] >> b) & 1) << 1)
                      | (((rr[2] >> b) & 1) << 2)
                      | (((rr[3] >> b) & 1) << 3);
            dest[offset + i] = pal[idx];
        }
    }

    /// <summary>Low res inside the window: emit 4-tick pixels up to <paramref name="limit"/>.</summary>
    void EmitLowBulk(long limit)
    {
        // the bulk emitter keeps the pipeline's fields in locals across the loop — the desktop
        // window is 64 000 pixels a frame and G8's budget is 0.3 ms over the parent
        ushort[] rr = _rr;
        ushort[] ir = _ir;
        ushort[] pal = _palRgb;
        Tube? tube = _machine.Tube;
        long tick = _nextPixelTick;
        int counter = _pixelCounter;
        int bit = _pixelBit;
        int stages = _loadStages;
        long emitted = 0;

        while (tick < limit)
        {
            // a run of pixels that stay inside this RR (before the wrap pixel, whose reload is the
            // scalar branch's business) and inside the stretch: gathered in one vector and appended
            // to the tube's run, which paints up to sixteen at a time (proposals A and B)
            int room = (int)((limit - tick) >> 2);
            int run = 15 - counter;
            int bitsLeft = 16 - bit;
            if (run > bitsLeft)
            {
                run = bitsLeft;
            }

            if (run > room)
            {
                run = room;
            }

            if (run >= 2 && tube is not null)
            {
                if (_runCount + run > MaxRun)
                {
                    FlushRun();
                }

                if (_runCount == 0)
                {
                    _runStart = tick;
                }
                else if (_runStart + ((long)_runCount * 4) != tick)
                {
                    FlushRun();
                    _runStart = tick;
                }

                int take = MaxRun - _runCount;
                if (take > run)
                {
                    take = run;
                }

                LowColours(rr, pal, bit, take, _run, _runCount);
                _runCount += take;
                counter += take;
                bit += take;
                tick += 4 * take;
                emitted += take;
                if (_runCount == MaxRun)
                {
                    FlushRun();
                }

                continue;
            }

            if (counter == 15)
            {
                if (stages == 0xF)
                {
                    rr[0] = ir[0];
                    rr[1] = ir[1];
                    rr[2] = ir[2];
                    rr[3] = ir[3];
                    stages = 0;
                    bit = 0;
                    Reloads++;
                }
                else if (bit >= BitsPerReload)
                {
                    // the RR was exhausted and the four loads are not there: a missed reload shifts
                    // out palette 0's pixels (design §5)
                    MissedReloads++;
                    rr[0] = 0;
                    rr[1] = 0;
                    rr[2] = 0;
                    rr[3] = 0;
                    bit = 0;
                }

                counter = 0;
            }
            else
            {
                counter++;
            }

            int rgb;
            if (bit < 16)
            {
                int b = 15 - bit;
                rgb = ((rr[0] >> b) & 1)
                      | (((rr[1] >> b) & 1) << 1)
                      | (((rr[2] >> b) & 1) << 2)
                      | (((rr[3] >> b) & 1) << 3);
            }
            else
            {
                rgb = 0;
            }

            bit++;
            if (tube is not null)
            {
                AppendRun(tick, pal[rgb]);
            }

            tick += 4;
            emitted++;
        }

        _pixelCounter = counter;
        _pixelBit = bit;
        _loadStages = stages;
        _nextPixelTick = tick;
        PixelsEmitted += emitted;
    }

    /// <summary>One pixel clock: reload if due at the counter's wrap, then emit from RR.</summary>
    void EmitOne()
    {
        FlushRun();

        if (Stopped)
        {
            _clockRunning = false;
            return;
        }

        VideoMode mode = Mode;

        int pt = PixelTicks(mode);
        long tick = _nextPixelTick;

        if (_pixelCounter == 15)
        {
            if (_loadStages == 0xF)
            {
                Array.Copy(_ir, _rr, 4);
                _loadStages = 0;
                _pixelBit = 0;
                Reloads++;
            }
            // (the wrap's own increment below takes the counter 15 → 0; a reload does not touch it)
            else if (_pixelBit >= BitsPerReload)
            {
                // the RR was exhausted and the four loads are not there: a missed reload shifts
                // out palette 0's pixels (design §5)
                MissedReloads++;
                _rr[0] = 0;
                _rr[1] = 0;
                _rr[2] = 0;
                _rr[3] = 0;
                _pixelBit = 0;
            }
        }

        _pixelCounter = (_pixelCounter + 1) & 15;

        ushort rgb;
        if (mode == VideoMode.Mono)
        {
            bool on = MonoBit(_pixelBit);
            bool inverse = (_palette[0] & 1) != 0;
            rgb = (on ^ inverse) ? MonoWhite : MonoBlack;
        }
        else
        {
            rgb = _palRgb[ColourIndex(mode, _pixelBit)];
        }

        _pixelBit++;

        // the pins carry a pixel only while DE is high (mono's binary output is gated by the window;
        // colour's border is filled by the tube): the level is the one read from the wire log at the
        // pixel's own pin tick
        if (_deLevel && _machine.Tube is { } tube)
        {
            tube.Paint(tick - _emitShift, rgb, pt);
        }

        _nextPixelTick = tick + pt;
        PixelsEmitted++;
    }

    /// <summary>The palette index the RR bits select for pixel <paramref name="p"/> of the current RR.</summary>
    int ColourIndex(VideoMode mode, int p)
    {
        if (mode == VideoMode.Medium)
        {
            if (p >= 32)
            {
                return 0;
            }

            int half = p >> 4;
            int bit = 15 - (p & 15);
            int i0 = (_rr[half * 2] >> bit) & 1;
            int i1 = (_rr[(half * 2) + 1] >> bit) & 1;
            return i0 | (i1 << 1);
        }

        if (p >= 16)
        {
            return 0;
        }

        int b = 15 - p;
        return ((_rr[0] >> b) & 1)
               | (((_rr[1] >> b) & 1) << 1)
               | (((_rr[2] >> b) & 1) << 2)
               | (((_rr[3] >> b) & 1) << 3);
    }

    /// <summary>The bits one reload's four words carry to the pixel stream: 16 low, 32 medium, 64 mono.</summary>
    int BitsPerReload => Mode switch
    {
        VideoMode.Medium => 32,
        VideoMode.Mono => 64,
        _ => 16
    };

    bool MonoBit(int p)
    {
        if (p >= 64)
        {
            return false;
        }

        return ((_rr[p >> 4] >> (15 - (p & 15))) & 1) != 0;
    }

    /// <summary>One LOAD: the word enters IR at the top, the oldest falls out, and a 1 walks into the load register.</summary>
    void Load(ushort word)
    {
        _ir[0] = _ir[1];
        _ir[1] = _ir[2];
        _ir[2] = _ir[3];
        _ir[3] = word;
        _loadStages = ((_loadStages << 1) | 1) & 0x0F;
        WordLoads++;
    }

    /// <summary>
    /// One group record: the four words it folded (the MD records immediately before it, by
    /// sequence) are loaded at the derived per-word instants G−48, G−32, G−16, G, the pixel clock
    /// running between them; at G the pixel clock's own tick is emitted too (the reload's tick).
    /// </summary>
    void ProcessGroup(Record record)
    {
        _groupSeq = record.Seq;
        long g = record.Instant;
        int groupIndex = record.Value & 0xFF;

        ValueLog md = _mdLog;
        int last = md.IndexBefore(record.Seq);
        int first = last - 3;

        if (first < 0)
        {
            AdvancePixelClockBefore(g);
            return;   // the fold's words are gone from the ring: nothing to load
        }

        // #389: with a fine-scroll phase (`$FF8264` non-zero and no `$FF8265` prefetch) the pixel
        // counter misses the reloads of the line's two edge groups — index 0 and the last — so those
        // four words are never loaded; the first and last sixteen pixels come from a missed reload.
        bool edgeGroup = PixelPhaseAt(g) != 0 && (groupIndex == 0 || groupIndex == 19);

        if (!edgeGroup && TryEmitLowBlock(g, md, first))
        {
            GroupsProcessed++;
            return;
        }

        if (edgeGroup)
        {
            AdvancePixelClockBefore(g);
        }
        else
        {
            // The loads enter IR at the derived instants G-48, G-32, G-16, G; IR is read only at a
            // counter wrap (the reload), and a wrap pixel at tick W must see every load with an
            // instant at or before W (and none after it). So the clock runs in one stretch at a
            // time: to the next wrap pixel, taking on the way the loads whose instant has come; to
            // the group's tick when no wrap pixel stands before it (G8: stretch = up to a whole
            // reload's 16 pixels, not the four-pixel steps between word instants).
            int word = 0;
            int pt = PixelTicks(Mode);
            while (word < 4)
            {
                long tw = g - 48 + (16 * word);
                long wrapTick = NextWrapTick(pt);
                if (wrapTick >= 0 && wrapTick < tw && wrapTick < g)
                {
                    AdvancePixelClockBefore(wrapTick + 1);
                    continue;
                }

                Load(md[first + word].Value);
                word++;
                if (wrapTick < 0 || wrapTick >= g)
                {
                    // no wrap pixel stands before the group's tick: the rest load now, in order
                    while (word < 4)
                    {
                        Load(md[first + word].Value);
                        word++;
                    }

                    break;
                }
            }
        }

        // The pixel at the group's own tick is not emitted here but when the clock moves past it
        // (`g`, not `g + 1`): a register store landing on that instant (a palette write at a pixel
        // boundary) must be seen by the pixel at its own tick (design §5).
        AdvancePixelClockBefore(g);
        GroupsProcessed++;
    }

    /// <summary>
    /// The tick of the next pixel whose start finds the pixel counter at 15 (the wrap pixel, where
    /// a reload can fire), given the clock state now and a constant pixel size; −1 when the clock
    /// is not running (nothing is emitted, so no boundary matters).
    /// </summary>
    long NextWrapTick(int pt)
    {
        if (!_launched || !_clockRunning || Stopped)
        {
            return -1;
        }

        int steps = (15 - _pixelCounter) & 15;
        return _nextPixelTick + ((long)steps * pt);
    }

    /// <summary>Process every group record appended so far whose instant is before <paramref name="instant"/>.</summary>
    void DrainGroupsBefore(long instant)
    {
        ValueLog groups = _groupLog;
        int index = groups.IndexAfter(_groupSeq);

        if (index < 0 && groups.Count > 0 && _groupSeq != long.MinValue)
        {
            _groupSeq = groups[^1].Seq;   // the ring trimmed past us
            return;
        }

        for (; index >= 0 && index < groups.Count; index++)
        {
            Record record = groups[index];
            if (record.Instant >= instant)
            {
                break;
            }

            ProcessGroup(record);
        }
    }

    // ---- the Shifter's own line and window state (no call from the GSTMCU) -----------------------

    // ---- the register file --------------------------------------------------------------------

    /// <summary>
    /// The palette latches (12 bits, #350 decision 5). A write is applied at its own bus-cycle
    /// instant; the pixel clock is advanced to that instant first, so every pixel before it keeps
    /// the colour that was in force at its own tick and every pixel from it on reads the new latch.
    /// </summary>
    public ushort RegisterPalette(long instant, int index, ushort value, bool isWrite)
    {
        if (index < 0 || index >= 16)
        {
            return 0;
        }

        if (isWrite)
        {
            if (_launched)
            {
                AdvancePixelClockBefore(instant);
            }

            value = (ushort)(value & 0x0FFF);
            _palette[index] = value;
            _palRgb[index] = Rotate(value);

            if (index == 0)
            {
                _machine.Tube?.BorderEdge(instant, BorderColour());
            }

            Anchor(Channels.Slot(1, "palette"), value);
        }

        return (ushort)(_palette[index] & 0x0FFF);
    }

    /// <summary>
    /// The Shifter's own registers. <c>$FF8260</c>/<c>$FF8261</c> write the plane latch (last wins,
    /// §5); each address keeps its own readback cell masked to bits 0–1 (Q4: the cells can differ).
    /// <c>$FF8264</c>/<c>$FF8265</c> share the 4-bit HSCROLL latch (#389).
    /// </summary>
    public ushort RegisterShifter(int offset, ushort value, bool isWrite, long instant = -1)
    {
        int index = offset & 0x3F;
        if (index < 0 || index >= _shifter.Length)
        {
            return 0;
        }

        if (index is 0x22 or 0x23)
        {
            return 0;
        }

        if (isWrite)
        {
            if (instant < 0)
            {
                instant = Clock;
            }

            bool plane = index is 0x20 or 0x21;

            if (plane)
            {
                VideoMode before = Mode;
                bool wasStopped = Stopped;

                if (_launched)
                {
                    AdvancePixelClockBefore(instant);
                }

                _shifter[index] = (byte)(value & 0xFF);
                _shmode = (byte)(value & 0x03);

                bool nowStopped = Stopped;
                if (nowStopped && !wasStopped)
                {
                    _clockRunning = false;
                }
                else if (!nowStopped && wasStopped)
                {
                    if (_launched)
                    {
                        _clockRunning = true;
                        if (_nextPixelTick < instant)
                        {
                            _nextPixelTick = instant;
                        }
                    }
                }

                if (Mode != before || nowStopped != wasStopped)
                {
                    _machine.Tube?.ModeEdge(instant, Mode);

                    // the border is palette 0's then-current value (black in mono): a plane change
                    // changes what colour 0 renders as (design §5), so the border edge moves with it
                    _machine.Tube?.BorderEdge(instant, BorderColour());
                }
            }
            else
            {
                _shifter[index] = (byte)(value & 0xFF);
                if (index is 0x24 or 0x25)
                {
                    // #538: the latch changes at once when written at or before DE opens on the
                    // line (or on a line with no display); a write after DE opened is held for
                    // the next line and applied at that line's boundary
                    byte scroll = (byte)(value & 0x0F);
                    Materialize(instant);
                    // a `$FF8264` write leaves the prefetch flag alone — the pair it carries is the
                    // one already pending, when a write of this line is still waiting for the boundary
                    bool prefetch = index == 0x25 ? scroll != 0
                        : _hscrollFrom != long.MinValue ? _pendingPrefetch : _prefetch;
                    long at = ScrollLatchAt(instant);
                    if (at <= instant)
                    {
                        _hscroll = scroll;
                        _prefetch = prefetch;
                        _hscrollFrom = long.MinValue;
                    }
                    else
                    {
                        _pendingHscroll = scroll;
                        _pendingPrefetch = prefetch;
                        _hscrollFrom = at;
                    }
                }
            }

            Anchor(Channels.Slot(2, "shifter"), (ushort)((index << 8) | (value & 0xFF)));
            return _shifter[index];
        }

        if (index == 0x25)
        {
            return (ushort)(ScrollAt(Clock) & 0x0F);
        }

        if (index == ModeRegister || index == ModeRegister + 1)
        {
            return (ushort)(_shifter[index] & 0x03);
        }

        return _shifter[index];
    }

    /// <summary>Keep the video base the System Control Unit decodes; the Shifter does not read it.</summary>
    public void RegisterBase(uint address, ushort value)
    {
        _ = address;
        _ = value;
    }
}
