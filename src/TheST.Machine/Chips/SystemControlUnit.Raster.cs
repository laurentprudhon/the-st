// ============================================================================================
// SystemControlUnit.Raster.cs — the GSTMCU's live raster (design/beam-raster.md §4, #404).
//
// The rule (§2): at each instant the beam is at a position. Every horizontal and vertical test is
// evaluated at ITS cycle of the line it belongs to, against the latches as they stand at that
// cycle; there is no per-line snapshot and no field snapshot. A store at cycle c is visible to
// every test at cycles > c and to none before it.
//
// The horizontal table (§4.2, the community STE model's, transcribed once here):
//     0   if 71 Hz  PRELOAD = TRUE (ends after 1 word, cycle 4)
//     24  if 60 Hz  BLANK = FALSE
//     28  if 50 Hz  BLANK = FALSE
//     36  if 60 Hz  PRELOAD = TRUE (ends after 4 words, cycle 52 -> H = TRUE)
//     40  if 50 Hz  PRELOAD = TRUE (ends after 4 words, cycle 56 -> H = TRUE)
//     56  if 50/60  LINE = 512 if 50 Hz else 508
//     164 if 71 Hz  H = FALSE
//     184 if 71 Hz  BLANK = TRUE
//     372 if 60 Hz  H = FALSE
//     376 if 50 Hz  H = FALSE
//     448 if not 71 Hz BLANK = TRUE
//     LINE-52 if not 71 Hz HSYNC = TRUE, H = FALSE
//     LINE-12 if not 71 Hz HSYNC = FALSE
//
// The vertical table (§4.3, tested at cycle 502 of the line; the line counter is 0-based from the
// field's origin, the wrap):
//     34  if 60 Hz V = TRUE        66  (hi-res) V = TRUE
//     63  if 50 Hz V = TRUE        466 (hi-res) V = FALSE, VBLANK = TRUE
//     234 if 60 Hz V = FALSE
//     263 if 50 Hz V = FALSE
//     258 if 60 Hz VBLANK = TRUE
//     308 if 50 Hz VBLANK = TRUE
//     field wrap: the vertical counter steps at each line's end and the field ends when the
//     matching wrap value is reached (313/50 Hz, 263/60 Hz, 501 hi-res).
//
// The field's line count is emergent: nothing decides it except which wrap test matches. The
// 50/60 Hz number is the SYNC latch ($FF820A bit 1: 1 = 50 Hz, 0 = 60 Hz), whose value lags a
// write by one CPU clock (§4.2: "a store at cycle c is visible to every test after its cycle and
// to none before it"); the 71 Hz timing is the GSTMCU's own timing latch ($FF8260's bits, mde1
// high = high res).
//
// The fetch (§4.5): a display line (V true) fetches its words on a 4-CPU-clock grid led by
// PRELOAD.  Colour 50 Hz: words at cycles 44, 48, ... (80 words, 160 bytes; PRELOAD's four words
// at 44..56 are the first group, ending at H's rise at 56); 60 Hz: 40..356 (80); high res: 4,
// 8, ... (40 words, 80 bytes; PRELOAD's one word at 4).  Each fourth word completes a group (the
// four-at-one-instant fold: four MD records and one Group record); the Shifter advances its
// pipeline at the derived per-word instants G-48, G-32, G-16, G (Video).
// The video address counter (VA) advances two bytes per fetched word and continues across the
// field: a line's start address is the previous display line's end plus $FF820F's extra words
// (§4.5, #390), and the frame wrap reloads it from the software base.  A window kept open past
// its nominal close (a border trick) keeps fetching until H falls.
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    // ---- the geometry of the three timing machines (design/beam-raster.md §4) -----------------

    /// <summary>The GSTMCU's 71 Hz timing: 224 CPU clocks = 896 ticks a line, 501 lines.</summary>
    public const int HiResLineTicks = 896;

    /// <summary>The 50 Hz colour line: 512 CPU clocks.</summary>
    public const int Line50Clocks = 512;

    /// <summary>The 60 Hz colour line: 508 CPU clocks.</summary>
    public const int Line60Clocks = 508;

    /// <summary>The 71 Hz line: 224 CPU clocks.</summary>
    public const int Line71Clocks = 224;

    /// <summary>The vertical tests' cycle on a colour line (§4.3).</summary>
    public const int VerticalTestCycle = 502;

    /// <summary>The vertical tests' cycle on a high-res (71 Hz) line — a declared reading (the 224-clock line has no cycle 502).</summary>
    public const int HiResVerticalTestCycle = 220;

    /// <summary>
    /// The counter's second reload, three lines before the field's end: Hatari's
    /// `RESTART_VIDEO_COUNTER_CYCLE_STE` (60 on the STE timing table; 56 on the STF's) at HBL 310
    /// (50 Hz) or 260 (60 Hz) — the VBL's reload at the wrap is the first (#492).
    /// </summary>
    public const int ReloadCycle = 60;

    /// <summary>
    /// One raster's nominal numbers for the latches as they stand — a *description* of the timing
    /// machine in force, never the field's length (that is emergent). Kept the shape the readers
    /// (<c>RasterNow.Lines</c>, <c>FirstActive</c>, <c>Groups</c>, …) already ask for.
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
        public readonly int LineBytes = lineBytes;

        public int FirstBlank => FirstActive + Active;
        public int DisplayTicks => Groups * GroupTicks;
    }

    /// <summary>The 50 Hz colour raster: 313 lines of 2 048 ticks, 200 active from line 63, window cycles 56..376.</summary>
    public static readonly Raster Colour50 =
        new(LineTicks, 313, 63, ActiveLines, GroupsPerLine, GroupTicks, 56 * 4, LineBytes);

    /// <summary>The 60 Hz colour raster: 263 lines of 2 032 ticks, 200 active from line 34, window cycles 52..372.</summary>
    public static readonly Raster Colour60 =
        new(Line60Clocks * CycleClockTicks, 263, 34, ActiveLines, GroupsPerLine, GroupTicks, 52 * 4, LineBytes);

    /// <summary>The 71 Hz (high-res) raster: 501 lines of 896 ticks, 400 active from line 66, window cycles 4..164.</summary>
    public static readonly Raster HiRes71 =
        new(HiResLineTicks, MonoLines, MonoFirstActive, MonoActive, MonoGroups, MonoGroupTicks, MonoDeAssert, MonoLineBytes);

    // ---- the latches --------------------------------------------------------------------------

    /// <summary>The GSTMCU's own timing latch (`mde1/mde0`, its copy of `$FF8260`): bit 1 = 71 Hz timing.</summary>
    byte _mde;

    /// <summary>The effective SYNC latch's FREQ bit (`$FF820A` bit 1): true = 50 Hz.</summary>
    bool _freq50;

    /// <summary>When the pending FREQ takes effect: a store's FREQ lags its RES by one CPU clock (4 ticks).</summary>
    long _freqEffectiveAt = long.MaxValue;
    bool _freqPending50;

    /// <summary>The timing latch in force at an instant — a store is visible from its own instant.</summary>
    public byte TimingLatch => _mde;

    /// <summary>True while the timing latch names high res (mde1 set: values 2 and 3).</summary>
    bool HiResAt(long instant) => (_mde & 2) != 0;

    /// <summary>True while the effective SYNC latch names 50 Hz at an instant.</summary>
    bool Freq50At(long instant) => instant >= _freqEffectiveAt ? _freqPending50 : _freq50;

    /// <summary>The timing latch's store: `$FF8260` reaches the GSTMCU (bit 1 = 71 Hz).</summary>
    public void TimingLatchWrite(byte value) => TimingLatchWrite(value, Clock);

    /// <summary>The timing latch's store at an instant — /RESET clears it unless a later store won.</summary>
    public void TimingLatchWrite(byte value, long instant)
    {
        _mde = (byte)(value & 0x03);
        _timingStoredAt = instant;
    }

    /// <summary>The SYNC latch's store: FREQ takes effect one CPU clock later than RES.</summary>
    public void SyncLatchWrite(byte value, long instant)
    {
        _freqPending50 = (value & 0x02) != 0;
        _freqEffectiveAt = instant + 4;
    }

    /// <summary>
    /// The nominal raster for the latches in force at this chip's clock: the three rows of the
    /// timing table. A reader asking "how long is a line / how many lines is a field" gets the
    /// timing machine's own description — the field in flight may differ when a trick changed it.
    /// </summary>
    public Raster RasterNow
    {
        get
        {
            if ((_mde & 2) != 0)
            {
                return HiRes71;
            }

            return Freq50At(Clock) ? Colour50 : Colour60;
        }
    }

    /// <summary>The eight CPU clocks' worth of ticks: one cycle is four ticks (125 ns).</summary>
    public const int CycleClockTicks = 4;

    // ---- the live state -----------------------------------------------------------------------

    // (`_line`, `_lineStart`, `_frameStart`, `_groupIndex`, `_de`, `_blank` and the interrupt latches
    //  are declared in SystemControlUnit.cs; this file adds the live raster's own state.)
    /// <summary>The current line's length in ticks (512/508/224 CPU clocks × 4).</summary>
    long _lineTicks;

    bool _h;
    bool _v;
    bool _vblank;
    bool _vsync;
    bool _hsync;

    // PRELOAD and the fetch stream (words are fetched on a 16-tick grid; every fourth completes a
    // group, and the group instant is the only wake the scheduler needs: the Shifter derives the
    // four per-word instants from it, and the video counter is arithmetic on the same grid)
    bool _preload;
    long _preloadEndAt = -1;
    bool _groupActive;
    long _groupNextTick = -1;
    long _firstWordTick = -1;
    int _wordsCap;
    int _baseWords;
    long _nominalCloseTick = -1;
    bool _extraWords;
    long _extraStartTick = -1;

    /// <summary>The line's fixed horizontal test instants (sorted), and the next one to evaluate.</summary>
    readonly long[] _lineTestTicks = new long[13];
    int _testIdx;
    bool _hsyncRiseDone;
    bool _hsyncFallDone;

    /// <summary>The line's starting video address (VA): the counter's reload/continuation value.</summary>
    uint _vaLineStart;
    uint _fieldVaOffset;

    /// <summary>
    /// The video base the counter reloads at the frame (#492): `$FF8201`/`$FF8203`/`$FF820D` are
    /// sampled at the frame's reload, not at each line — a base store mid-field is invisible until
    /// the next frame (study §5.3: the value written is invisible until the next frame boundary).
    /// </summary>
    uint _frameVaBase;

    /// <summary>
    /// A counter store the chip holds until the line closes (#492): a `$FF8205`/`$FF8207`/
    /// `$FF8209` store inside the active display (or in its right border) does not move the
    /// running address until the line ends — the line's own fetch carries on from the old value
    /// and the next line starts shifted by this delta (Hatari `VideoCounterDelayedOffset`).
    /// </summary>
    long _vaPendingDelta;
    long _reloadAt = -1;

    // the line history (LineAt answers the line containing an instant — no divided modulo)
    readonly long[] _histStart = new long[1024];
    readonly long[] _histTicks = new long[1024];
    readonly int[] _histLine = new int[1024];
    int _histHead;

    /// <summary>Words one display line fetches at its nominal window: 80 colour, 40 high-res.</summary>
    static int BaseWordsFor(bool hiRes) => hiRes ? MonoGroups * 4 : GroupsPerLine * 4;

    /// <summary>The line the beam is on at an instant: the line whose [StartTick, StartTick+Ticks) holds it.</summary>
    public int LineAt(long instant)
    {
        for (int k = 1; k <= 1024; k++)
        {
            int slot = (_histHead - k) & 1023;
            long start = _histStart[slot];
            long ticks = _histTicks[slot];
            if (ticks > 0 && instant >= start && instant < start + ticks)
            {
                return _histLine[slot];
            }
        }

        return instant >= _lineStart ? _line : 0;
    }

    /// <summary>The line's current geometry for the Shifter: the vertical counter, the line's start and its ticks.</summary>
    public (int Line, long Start, long Ticks) LineGeometry => (_line, _lineStart, _lineTicks);

    /// <summary>
    /// The design's reader (§4.6): the geometry of the line an instant belongs to — the current line
    /// while it runs, a closed one from the history. The Shifter asks here instead of reading the
    /// GSTMCU's fields.
    /// </summary>
    public (int Line, long Start, long Ticks) LineGeometryAt(long instant)
    {
        if (instant >= _lineStart)
        {
            return (_line, _lineStart, _lineTicks);
        }

        for (int k = 1; k <= 1024; k++)
        {
            int slot = (_histHead - k) & 1023;
            long start = _histStart[slot];
            long ticks = _histTicks[slot];
            if (ticks > 0 && instant >= start && instant < start + ticks)
            {
                return (_histLine[slot], start, ticks);
            }
        }

        return (_line, _lineStart, _lineTicks);
    }

    /// <summary>True while the GSTMCU's horizontal display window term H is high.</summary>
    public bool HorizontalActive => _h;

    /// <summary>True while the vertical window term V is high.</summary>
    public bool VerticalActive => _v;

    /// <summary>
    /// True while the vertical blanking window term (`VBLANK`, sheets 29/30) is high: set at line
    /// 308 (50 Hz) / 258 (60 Hz), released at line 25 / 16 (#538, Hatari's check lines 24 / 15).
    /// </summary>
    public bool VerticalBlanked => _vblank;

    /// <summary>True while composite blanking is asserted.</summary>
    public bool Blanking => _blank;

    /// <summary>True while PRELOAD is running (design §4.2).</summary>
    public bool PreloadActive => _preload;

    /// <summary>The line's first word instant and its count — the Shifter's derived fetch grid.</summary>
    public (long FirstWordTick, int BaseWords) LineWords => (_firstWordTick, _baseWords);

    /// <summary>The instant the current line's nominal window closes (the H=FALSE test's tick).</summary>
    public long NominalCloseTick => _nominalCloseTick;

    // ---- the video address counter (`VA`) ----------------------------------------------------

    /// <summary>The video counter at the chip's clock (24 bits).</summary>
    public uint VideoAddress => VideoAddressAt(Clock);

    /// <summary>
    /// `VA` at an instant: two bytes per word fetched on the line, from the line's starting address.
    /// The fetch grid is the line's own (word k at FirstWordTick + 16k, k &lt; the line's word cap);
    /// the word belongs to its own instant (floor at the word's tick).
    /// </summary>
    public uint VideoAddressAt(long instant)
    {
        int words = WordsAt(instant);
        uint address = (_vaLineStart + (uint)(2 * words)) & 0xFFFFFF;
        if (_vaPendingDelta != 0)
        {
            address = (uint)(((long)address + _vaPendingDelta) & 0xFFFFFF);
        }

        return address;
    }

    /// <summary>Words the line's fetch grid has issued by an instant (capped by the window's close).</summary>
    int WordsAt(long instant)
    {
        if (_firstWordTick < 0 || instant < _firstWordTick)
        {
            return 0;
        }

        long n = ((instant - _firstWordTick) / CycleTicks) + 1;
        return (int)Math.Clamp(n, 0, _wordsCap);
    }

    /// <summary>
    /// A store to the STE counter triple `$FF8205`/`$FF8207`/`$FF8209` (#391, #492): replace the
    /// addressed byte of the counter and mask to 22 bits. Before the line's fetch window opens
    /// (or on a line that never fetches) the counter moves at once and the shift persists across
    /// the field; inside the display — or in its right border — the chip delays it to the line's
    /// close: the current line's fetch carries on from the old address, the next line starts from
    /// the written value and the shift persists until the frame's reload. A read answers the
    /// delayed value. (Hatari `Video_ScreenCounter_WriteByte`/`ReadByte`: immediate in the left
    /// border and outside active lines, `VideoCounterDelayedOffset` inside; the counter reloads
    /// from the base registers at the frame's reload.)
    /// </summary>
    void WriteVideoCounter(int shift, byte value, long instant)
    {
        uint current = VideoAddressAt(instant);
        uint written = ((current & ~(0xFFu << shift)) | ((uint)value << shift)) & 0x3FFFFE;
        int words = WordsAt(instant);
        if (_firstWordTick < 0 || instant < _firstWordTick)
        {
            _vaLineStart = (written - (uint)(2 * words)) & 0xFFFFFF;
            _fieldVaOffset = (_vaLineStart - _frameVaBase) & 0xFFFFFF;
            _vaPendingDelta = 0;
        }
        else
        {
            uint raw = (_vaLineStart + (uint)(2 * words)) & 0xFFFFFF;
            _vaPendingDelta = (long)written - (long)raw;
        }
    }

    /// <summary>
    /// The `FRAME` pulse: the counter takes the base latches and its line offset starts again.
    /// Read twice a field — at the wrap (the VBL line, #492's first reload) and three lines before
    /// the field's end (line 310 / 260 cycle 60, Hatari's intermediate HBL — #492's second).
    /// </summary>
    void ReloadVideoCounter()
    {
        _frameVaBase = VideoBase & 0xFFFFFE;
        _fieldVaOffset = 0;
        _vaPendingDelta = 0;
        _vaLineStart = _frameVaBase;
    }

    /// <summary>The software's video base: `$FF8201`/`$FF8203`/`$FF820D` (A23–A16, A15–A8, A7–A0).</summary>
    public uint VideoBase =>
        ((uint)_regs[0x201] << 16)
        | ((uint)_regs[0x203] << 8)
        | (uint)(_regs[0x20D] & 0xFE);

    // ---- the tests ----------------------------------------------------------------------------

    /// <summary>The fixed horizontal test cycles (CPU clocks into the line).</summary>
    static readonly int[] TestClocks = [0, 24, 28, 36, 40, 56, 164, 184, 220, 372, 376, 448, 502];

    /// <summary>Horizontal tests for colour (cycle 56's LINE store and the LINE-52/LINE-12 edges).</summary>
    long TestTick(int cycle) => _lineStart + ((long)cycle * CycleClockTicks);

    /// <summary>The HSYNC rise/fall cycles: LINE−52 and LINE−12 (the current line's length).</summary>
    long HsyncRiseTick => _lineStart + _lineTicks - (52L * CycleClockTicks);
    long HsyncFallTick => _lineStart + _lineTicks - (12L * CycleClockTicks);

    long VerticalTestTick(bool hi) =>
        _lineStart + ((long)(hi ? HiResVerticalTestCycle : VerticalTestCycle) * CycleClockTicks);

    /// <summary>
    /// The next instant this chip's own raster has an opinion about: a horizontal or vertical test,
    /// PRELOAD's end, a word, the HSYNC edges, the line's end — and (as before) the burst's word
    /// cycle, HBL's release, the sound interrupt's release and the sound slot.
    /// </summary>
    long NextEvent()
    {
        long next = _lineStart + _lineTicks;
        long clock = Clock;

        if (_bgack && _burstAt >= clock && _burstAt < next)
        {
            next = _burstAt;
        }

        if (_hbl && _hblReleaseAt >= clock && _hblReleaseAt < next)
        {
            next = _hblReleaseAt;
        }

        if (_sintReleaseAt >= clock && _sintReleaseAt < next)
        {
            next = _sintReleaseAt;
        }

        if (SoundSlotIsOwed())
        {
            long slot = SoundSlotAt();
            if (slot >= clock && slot < next)
            {
                next = slot;
            }
        }

        // the fixed horizontal tests not yet evaluated on this line (sorted, one pointer)
        if (_testIdx < _lineTestTicks.Length)
        {
            long t = _lineTestTicks[_testIdx];
            if (t >= clock && t < next)
            {
                next = t;
            }
        }

        // the HSYNC edges, on the line's own length (which cycle 56 may still change)
        if (!_hsyncRiseDone)
        {
            long rise = HsyncRiseTick;
            if (rise >= clock && rise < next)
            {
                next = rise;
            }
        }

        if (!_hsyncFallDone)
        {
            long fall = HsyncFallTick;
            if (fall >= clock && fall < next)
            {
                next = fall;
            }
        }

        if (_preloadEndAt >= clock && _preloadEndAt < next)
        {
            next = _preloadEndAt;
        }

        if (_reloadAt >= clock && _reloadAt < next)
        {
            next = _reloadAt;
        }

        if (_groupActive && _groupNextTick >= clock && _groupNextTick < next)
        {
            next = _groupNextTick;
        }

        return next;
    }

    /// <summary>Evaluate every horizontal test whose cycle is this instant.</summary>
    void RunTests(long instant)
    {
        // the counter's second reload: a field event inside the line (Hatari's intermediate HBL),
        // before the fixed tests of that instant — the counter the tests read is the reloaded one.
        // #538: Hatari sets the VSYNC signal at the same intermediate HBL, in colour only.
        if (_reloadAt >= 0 && instant >= _reloadAt)
        {
            _reloadAt = -1;
            RaiseVsync(instant);
            ReloadVideoCounter();
        }

        // ---- the fixed cycle tests (each at its own stored instant) -----------------------------
        while (_testIdx < _lineTestTicks.Length && _lineTestTicks[_testIdx] <= instant)
        {
            int cycle = TestClocks[_testIdx];
            long at = _lineTestTicks[_testIdx];
            _testIdx++;
            bool hi = HiResAt(at);

            switch (cycle)
            {
                case 0:
                    if (hi)
                    {
                        StartPreload(at, words: 1, firstWordClock: 4);
                    }

                    break;

                case 24:
                    if (!hi && !Freq50At(instant))
                    {
                        SetBlank(false, at);
                    }

                    break;

                case 28:
                    if (!hi && Freq50At(instant))
                    {
                        SetBlank(false, at);
                    }

                    break;

                case 36:
                    if (!hi && !Freq50At(instant))
                    {
                        StartPreload(at, words: 4, firstWordClock: 40);
                    }

                    break;

                case 40:
                    if (!hi && Freq50At(instant))
                    {
                        StartPreload(at, words: 4, firstWordClock: 44);
                    }

                    break;

                case 56:
                    if (!hi)
                    {
                        // LINE = 512 if 50 Hz else 508 — the line's length is decided here, not at its start
                        _lineTicks = (long)(Freq50At(instant) ? Line50Clocks : Line60Clocks) * CycleClockTicks;
                    }
                    else if (at - _lineStart < HiResLineTicks)
                    {
                        // the latch turned high-res during this line (a store before cycle 56): the
                        // line takes the high-res length from here, never below the clock it is at
                        _lineTicks = HiResLineTicks;
                    }

                    break;

                case 164:
                    if (hi)
                    {
                        SetH(false, at);
                    }

                    if (_nominalCloseTick == at && _h)
                    {
                        WindowStayedOpen(at);
                    }

                    break;

                case 184:
                    if (hi)
                    {
                        SetBlank(true, at);
                    }

                    break;

                case 372:
                    if (!hi && !Freq50At(instant))
                    {
                        SetH(false, at);
                    }

                    if (_nominalCloseTick == at && _h)
                    {
                        WindowStayedOpen(at);
                    }

                    break;

                case 376:
                    if (!hi && Freq50At(instant))
                    {
                        SetH(false, at);
                    }

                    if (_nominalCloseTick == at && _h)
                    {
                        WindowStayedOpen(at);
                    }

                    break;

                case 220:
                    if (hi)
                    {
                        RunVerticalTests(at);
                    }

                    break;

                case 502:
                    if (!hi)
                    {
                        RunVerticalTests(at);
                    }

                    break;

                case 448:
                    if (!hi)
                    {
                        SetBlank(true, at);
                    }

                    break;
            }
        }

        // ---- the HSYNC edges (LINE−52, LINE−12) ------------------------------------------------
        if (!_hsyncRiseDone && instant == HsyncRiseTick)
        {
            _hsyncRiseDone = true;
            bool hi = HiResAt(instant);
            if (!hi)
            {
                SetH(false, instant);
            }

            if (!_hsync)
            {
                _hsync = true;
                Write(instant, Wires.Hsync, 0x0001, 0x0001);
            }
        }

        if (!_hsyncFallDone && instant == HsyncFallTick)
        {
            _hsyncFallDone = true;
            if (_hsync)
            {
                _hsync = false;
                Write(instant, Wires.Hsync, 0x0001, 0x0000);
            }
        }
    }

    /// <summary>
    /// The vertical machine at cycle 502 of the line (cycle 220 in high res) — design §4.3's compares,
    /// at the line's own cycle, against the line that begins after the compare (so the table's line 63
    /// is the first line whose <c>DE</c> opens: the geometry of design §6.6, Display = lines 63…263).
    /// A write between cycle 502 and the line's end therefore reaches the wrap test alone — the
    /// bottom-border trick's order.
    /// </summary>
    void RunVerticalTests(long instant)
    {
        int next = _line + 1;

        if (HiResAt(instant))
        {
            if (next == MonoFirstActive)
            {
                SetV(true, instant);
            }
            else if (next == MonoFirstActive + MonoActive)
            {
                SetV(false, instant);
                VerticalBlank(instant);
            }

            return;
        }

        bool fifty = Freq50At(instant);

        if (next == 34 && !fifty)
        {
            SetV(true, instant);
        }
        else if (next == 63 && fifty)
        {
            SetV(true, instant);
        }

        if (next == 234 && !fifty)
        {
            SetV(false, instant);
        }
        else if (next == 263 && fifty)
        {
            SetV(false, instant);
        }

        if ((next == 258 && !fifty) || (next == 308 && fifty))
        {
            VerticalBlank(instant);
        }

        // #538: VBLANK's release — Hatari's check lines 15 / 24, the first line the term is OFF
        // 16 (60 Hz) / 25 (50 Hz); the test instant is cycle 502 of the line before it
        if ((next == 16 && !fifty) || (next == 25 && fifty))
        {
            _vblank = false;
        }
    }

    /// <summary>
    /// VBLANK = TRUE: the field's blanking begins (the VBL request waits for the wrap). In colour
    /// the VSYNC signal is not raised here but at the field's second reload (#538: Hatari's
    /// intermediate HBL, "same place where video counter is reloaded"); the high-res field has no
    /// intermediate reload and keeps raising it with VBLANK.
    /// </summary>
    void VerticalBlank(long instant)
    {
        if (!_vblank)
        {
            _vblank = true;
        }

        SetBlank(true, instant);

        if (HiResAt(instant))
        {
            RaiseVsync(instant);
        }
    }

    /// <summary>The VSYNC wire goes high; the fall is written at the field's wrap (#538).</summary>
    void RaiseVsync(long instant)
    {
        if (!_vsync)
        {
            _vsync = true;
            Write(instant, Wires.Vsync, 0x0001, 0x0001);
        }
    }

    void SetBlank(bool level, long instant)
    {
        if (_blank == level)
        {
            return;
        }

        _blank = level;
        Write(instant, Wires.Blank, 0x0001, (ushort)(level ? 1 : 0));
        BlankRecords++;
        _machine.Tube?.BlankEdge(instant, level);
    }

    void SetH(bool level, long instant)
    {
        _h = level;

        if (!level && _firstWordTick >= 0 && !_extraWords && instant < _lineStart + _lineTicks)
        {
            // the window closed early: the fetch stops with it (words already issued stay issued)
            int issued = WordsAt(instant);
            if (issued < _wordsCap)
            {
                _wordsCap = issued;
            }

            if (_groupActive && instant < _groupNextTick)
            {
                _groupActive = false;
                _groupNextTick = -1;
            }
        }
        else if (!level && _extraWords && _firstWordTick >= 0)
        {
            int issued = WordsAt(instant);
            if (issued < _wordsCap)
            {
                _wordsCap = issued;
            }
        }

        UpdateDe(instant);
    }

    void SetV(bool level, long instant)
    {
        _v = level;
        UpdateDe(instant);
    }

    /// <summary>The window term: <c>DE = H ∧ V</c> (§2). Each edge is one record.</summary>
    void UpdateDe(long instant)
    {
        bool de = _h && _v && !_vblank;
        if (de == _de)
        {
            return;
        }

        _de = de;
        Write(instant, Wires.De, 0x0001, (ushort)(de ? 1 : 0));
        DeRecords++;
        _machine.Tube?.DeEdge(instant, de);   // the monitor's DE pin; the Shifter reads the wire level
    }

    /// <summary>
    /// PRELOAD starts at a cycle, issues one word per 4 CPU clocks while it runs, and ends after one
    /// word in high res or four words otherwise; H goes TRUE as it ends (§4.2).
    /// </summary>
    void StartPreload(long instant, int words, int firstWordClock)
    {
        int startClock = (int)((instant - _lineStart) / CycleClockTicks);
        int endClock = startClock + (4 * words);

        _preload = true;
        _preloadEndAt = _lineStart + ((long)endClock * CycleClockTicks);

        // $FF8265's prefetch buys one extra group a line (#389): the groups stay on the same
        // 64-tick grid and the line fetches four more words.
        int prefetchWords = (_machine.Video.PrefetchAt(instant) ? 4 : 0);

        if (words == 1)
        {
            _baseWords = BaseWordsFor(hiRes: true) + prefetchWords;
            _nominalCloseTick = TestTick(164);
        }
        else
        {
            _baseWords = BaseWordsFor(hiRes: false) + prefetchWords;
            _nominalCloseTick = Freq50At(instant) ? TestTick(376) : TestTick(372);
        }

        // the fetch grid: one word per 4 CPU clocks from the first word, every fourth completing a
        // group; a blanking line (V false) fetches nothing — the MMU has no display to feed and VA
        // does not move
        if (_v && !_groupActive)
        {
            _firstWordTick = _lineStart + ((long)firstWordClock * CycleClockTicks);
            _wordsCap = _baseWords;
            _groupActive = true;
            _groupNextTick = _firstWordTick + (3 * CycleTicks);
        }
    }

    /// <summary>
    /// The window stayed open through its nominal close (a border trick): the fetch and the
    /// pixel stream keep running on the same 4-clock grid until H falls.
    /// </summary>
    void WindowStayedOpen(long instant)
    {
        if (_extraWords)
        {
            return;
        }

        _extraWords = true;
        _extraStartTick = instant + CycleTicks;
        _wordsCap = Math.Max(_wordsCap, _baseWords + 600);

        // the grid continues: the next four words complete a group 64 ticks later
        if (_v && _groupActive == false)
        {
            _groupActive = true;
            _groupNextTick = instant + (4 * CycleTicks);
        }
    }

    /// <summary>One completed group of four words on the bus; the next four are due 64 ticks on.</summary>
    void FetchGroup(long instant)
    {
        DeliverGroup(instant);
        _groupIndex++;

        int baseCount = _baseWords / 4;
        int delivered = _groupIndex;

        if (delivered < baseCount || (_extraWords && _h && _v))
        {
            _groupNextTick = instant + GroupTicks;
            return;
        }

        _groupActive = false;
        _groupNextTick = -1;
    }

    /// <summary>
    /// One group delivery: the four words the fetch buffer accumulated go out on `MD0–MD15`, and
    /// one `DCYC`+`LOAD` record announces them (ADR 0011 §4). The fold stays in the log; the
    /// Shifter advances at the derived per-word instants.
    /// </summary>
    void DeliverGroup(long instant)
    {
        int first = _groupIndex * 4;
        for (int word = 0; word < 4; word++)
        {
            uint address = (_vaLineStart + (uint)(2 * (first + word))) & 0xFFFFFE;
            ushort value = ReadVideoMemory(address);
            Write(instant, Wires.Md, 0xFFFF, value);
        }

        Write(instant, Wires.Group, 0xFFFF, (ushort)(_groupIndex | ((_line & 0xFF) << 8)));
        GroupDeliveries++;
    }

    /// <summary>
    /// The line's address step, in bytes: the normal line's fetch width plus `$FF820F`'s count of
    /// extra words skipped, one word (2 bytes) each (#390). Applied when a fetching line ends.
    /// </summary>
    int LineWidthBytes() =>
        (_baseWords * 2) + (2 * _regs[0x20F]);

    void BeginRasterLine(long instant)
    {
        _h = false;
        _hsync = false;
        // #538: `_vsync` is not a per-line flag — it holds the field's assertion until the wrap
        // writes the fall (`EndRasterLine`); clearing it here swallowed the off-write
        _preload = false;
        _preloadEndAt = -1;
        _groupActive = false;
        _groupNextTick = -1;
        _firstWordTick = -1;
        _wordsCap = 0;
        _baseWords = BaseWordsFor(HiResAt(instant));
        _extraWords = false;
        _extraStartTick = -1;
        _nominalCloseTick = -1;
        _groupIndex = 0;
        _testIdx = 0;
        _hsyncRiseDone = false;
        _hsyncFallDone = false;
        _lineTicks = HiResAt(instant) ? HiResLineTicks : LineTicks;
        // the video base is not a per-line read: `$FF8201`/`$FF8203`/`$FF820D` are latches the
        // counter reads only at the `FRAME` pulse, the field's wrap (`research/
        // gstmcu-silicon-implementation.md` §5.3 and §5.5 step 4: the value written is invisible
        // until the next frame boundary; the write nets `WVIDBH*` have no other reader, #492).
        // `EndRasterLine`'s wrap block is that reload — nothing samples the base here.
        _vaLineStart = (_frameVaBase + _fieldVaOffset) & 0xFFFFFF;

        // #492: the field's second reload (Hatari's intermediate HBL: `RestartVideoCounter` at HBL
        // 310 cycle 60 for 50 Hz, 260 cycle 60 for 60 Hz — `RESTART_VIDEO_COUNTER_LINE_50HZ` is
        // `SCANLINES_PER_FRAME_50HZ-3`, and Hatari runs it "only in low/med res")
        _reloadAt = -1;
        if (!HiResAt(instant))
        {
            bool f50 = Freq50At(instant);
            if ((f50 && _line == 310) || (!f50 && _line == 260))
            {
                _reloadAt = instant + ((long)ReloadCycle * CycleClockTicks);
            }
        }

        for (int i = 0; i < TestClocks.Length; i++)
        {
            _lineTestTicks[i] = instant + ((long)TestClocks[i] * CycleClockTicks);
        }

        int slot = _histHead & 1023;
        _histStart[slot] = instant;
        _histTicks[slot] = 0;
        _histLine[slot] = _line;
        _histHead++;
    }

    /// <summary>The line's close: the tube's line ends, the vertical counter steps, the field may wrap.</summary>
    void EndRasterLine(long instant)
    {
        // the horizontal window can never span a line boundary: H falls with the line
        if (_h)
        {
            SetH(false, instant);
        }

        // close the line's history entry so LineAt can answer for it
        int slot = (_histHead - 1) & 1023;
        _histTicks[slot] = instant - _lineStart;

        _groupActive = false;
        _groupNextTick = -1;

        // the address step: the fetched bytes of this line (one word per 500 ns slot, wider windows
        // fetch more), then $FF820F's extra words when the line fetched; the field's offset is the
        // sum, and every line's start reloads the frame's base + that sum (the frame reload samples
        // the base registers and zeroes the offset — #492)
        int issued = WordsAt(instant);
        if (issued > 0 && _firstWordTick >= 0)
        {
            _fieldVaOffset += (uint)(2 * issued) + (uint)(2 * _regs[0x20F]);
        }

        if (_vaPendingDelta != 0)
        {
            // a counter store held back during the display lands here (#492): the next line
            // starts from the written address and the shift persists until the frame's reload
            uint next = (uint)(((long)_frameVaBase + _fieldVaOffset + _vaPendingDelta) & 0xFFFFFF);
            _fieldVaOffset = (next - _frameVaBase) & 0xFFFFFF;
            _vaPendingDelta = 0;
        }

        _line++;

        bool hi = HiResAt(instant);
        bool wrap = hi
            ? _line >= MonoLines
            : Freq50At(instant) ? _line >= 313 : _line >= 263;

        if (!wrap && _line >= 1024)
        {
            wrap = true;   // the table's unwritten corner: bounded by the tube's MaxFieldLines
        }

        if (wrap)
        {
            _line = 0;
            _frameStart = instant;
            ReloadVideoCounter();
            _v = false;
            if (hi)
            {
                // #538: in colour VBLANK spans the wrap — Hatari releases it at line 25 (50 Hz)
                // / 16 (60 Hz) of the next field; hi-res has no release test (it is raised at
                // line 466 and cleared here)
                _vblank = false;
            }

            _vbl = true;
            VblRecords++;
            RecomputeIpl(instant);
            if (_vsync)
            {
                _vsync = false;
                Write(instant, Wires.Vsync, 0x0001, 0x0000);
            }

            Frames++;
            SealField(instant);
        }


        _lineStart = instant;
    }
}
