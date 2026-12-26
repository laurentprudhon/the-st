namespace TheST.Machine.Chips;

/// <summary>The monitor plugged onto the RGB/sync pins (design/beam-raster.md §6.2).</summary>
public enum TubeKind
{
    /// <summary>SC1224 class: 15 kHz, 1024 × 758 face cells, 2 ticks a column, 216 × 160 mm.</summary>
    Colour,

    /// <summary>SM124: 28 µs line, 896 × 555 face cells, 1 tick a column, 210 × 130 mm.</summary>
    Mono
}

/// <summary>A <c>DE</c>-high span of a line, in ticks from the line's start (design §7).</summary>
public readonly record struct DeSpan(int StartTick, int Ticks);

/// <summary>A plane-mode span of a line, in ticks from the line's start (design §7.1).</summary>
public readonly record struct ModeSpan(int StartTick, int Ticks, VideoMode Mode);

/// <summary>One swept line of a captured beam field (design §7).</summary>
public sealed class BeamLine
{
    /// <summary>Line index since the field's VSYNC, 0-based.</summary>
    public int Number { get; init; }

    /// <summary>Machine instant of the line's first tick.</summary>
    public long StartTick { get; init; }

    /// <summary>The line's duration in 32 MHz ticks (2048/2032/896, or what the tests made it).</summary>
    public int Ticks { get; init; }

    /// <summary>Into the field's arena; <c>Signal = arena[SignalOffset .. SignalOffset + Ticks)</c>.</summary>
    public int SignalOffset { get; init; }

    /// <summary>Display-window LOADs on this line (0 when the window never opened).</summary>
    public int WordsFetched { get; init; }

    /// <summary>The DE-high spans on this line (0, 1, 2, …).</summary>
    public ReadOnlyMemory<DeSpan> Window { get; init; }

    /// <summary>The plane-mode spans, coalesced, tiling [0, Ticks).</summary>
    public ReadOnlyMemory<ModeSpan> Modes { get; init; }
}

/// <summary>The debug artifact: the per-tick beam structure behind one sealed field (design §7).</summary>
public sealed class BeamField
{
    /// <summary>The field's origin: the VSYNC wrap's instant.</summary>
    public long FirstTick { get; init; }

    /// <summary>Sum of the lines' ticks.</summary>
    public int DurationTicks { get; init; }

    /// <summary>Lines swept from one wrap to the next; the count is emergent.</summary>
    public BeamLine[] Lines { get; init; } = [];

    /// <summary>One 0RGB word per tick on the RGB pins (0 = blank).</summary>
    public ReadOnlyMemory<ushort> Signal { get; init; }

    /// <summary>True only after the wrap.</summary>
    public bool Sealed { get; init; }

    /// <summary>See design §6.3.</summary>
    public bool Overflowed { get; init; }
}

/// <summary>
/// The committed face of the simulated tube: the machine's display output (design §6.1). One
/// rectangle per monitor type — 1024 × 758 colour, 896 × 555 mono — whatever the field's modes or
/// line count. The pixels are the tube's own face buffer (read-only view); the Emulator copies it.
/// </summary>
public sealed class TubePicture
{
    public int Width { get; init; }
    public int Height { get; init; }
    public ReadOnlyMemory<ushort> Pixels { get; init; }

    /// <summary>The completed field's origin (its VSYNC wrap).</summary>
    public long FirstTick { get; init; }

    /// <summary>Completed fields count.</summary>
    public long Fields { get; init; }

    /// <summary>A real tube of this type would roll / lose lock (design §6.2).</summary>
    public bool OutOfRange { get; init; }
}

/// <summary>
/// The simulated tube — the monitor plugged onto the RGB/sync pins, part of the machine
/// (design/beam-raster.md §6, #406). The GSTMCU opens and closes its lines, the Shifter writes the
/// cells at its own ticks, and at every VSYNC wrap the tube projects the field it swept into its
/// face: vertical by time within the field, horizontal by tick within the tube's reference sweep.
/// The always-same rectangle is the machine's display output; the per-tick sweep is kept in a
/// preallocated buffer (no per-tick allocation) and copied out as a <see cref="BeamField"/> only
/// when <see cref="Capture"/> is on.
/// </summary>
public sealed class Tube
{
    // ---- the two tubes' face grids (design §6.2) ---------------------------------------------
    public const int ColourWidth = 1024;
    public const int ColourHeight = 758;
    public const int ColourReferenceSweep = 2048;

    public const int MonoWidth = 896;
    public const int MonoHeight = 555;
    public const int MonoReferenceSweep = 896;

    /// <summary>Bounds of the sweep buffer (design §6.3): 2 048 ticks a line, 1 024 lines, 1 048 576 cells.</summary>
    public const int MaxLineTicks = 2048;
    public const int MaxFieldLines = 1024;
    public const int MaxFieldTicks = 1_048_576;

    const int MaxDeSpans = 8;
    const int MaxModeSpans = 24;
    const int MaxBlankSpans = 8;
    const int MaxBorderEdges = 64;

    readonly ushort[] _arena = new ushort[MaxFieldTicks];

    /// <summary>Bit 15 of a cell marks it painted; 0RGB uses bits 0–11, so the flag rides in the cell and the second array is gone (G8).</summary>
    const ushort PaintedBit = 0x8000;

    /// <summary>The colour bits of a cell (0RGB).</summary>
    const ushort ColourMask = 0x0FFF;

    readonly long[] _lineStart = new long[MaxFieldLines];
    readonly int[] _lineTicks = new int[MaxFieldLines];
    readonly int[] _lineOffset = new int[MaxFieldLines];
    readonly int[] _lineWords = new int[MaxFieldLines];

    readonly int[] _deStart = new int[MaxFieldLines * MaxDeSpans];
    readonly int[] _deTicks = new int[MaxFieldLines * MaxDeSpans];
    readonly int[] _deCount = new int[MaxFieldLines];

    readonly int[] _blankStart = new int[MaxFieldLines * MaxBlankSpans];
    readonly int[] _blankTicks = new int[MaxFieldLines * MaxBlankSpans];
    readonly int[] _blankCount = new int[MaxFieldLines];

    readonly int[] _modeStart = new int[MaxFieldLines * MaxModeSpans];
    readonly int[] _modeTicks = new int[MaxFieldLines * MaxModeSpans];
    readonly byte[] _modeValue = new byte[MaxFieldLines * MaxModeSpans];
    readonly int[] _modeCount = new int[MaxFieldLines];

    readonly int[] _borderAt = new int[MaxFieldLines * MaxBorderEdges];
    readonly byte[] _borderRed = new byte[MaxFieldLines * MaxBorderEdges];
    readonly byte[] _borderGreen = new byte[MaxFieldLines * MaxBorderEdges];
    readonly byte[] _borderBlue = new byte[MaxFieldLines * MaxBorderEdges];
    readonly int[] _borderCount = new int[MaxFieldLines];

    readonly ushort[] _face;

    int _lineCount;
    int _arenaUsed;
    long _fieldFirstTick;
    long _committedFirstTick = -1;
    long _fields;
    bool _committedOutOfRange;
    bool _overflowed;

    // the line being swept
    int _cur;
    long _curStart;
    int _curOffset;
    int _curTicks;
    int _paintedMin = int.MaxValue;
    int _paintedMax = -1;
    bool _deOpen;
    int _deOpenAt;
    int _deLine;
    bool _blankOpen;
    int _blankOpenAt;
    int _blankLine;

    // the state a CRT carries across a line boundary (a border colour and a plane mode do not
    // reset when the line does): each line opens with the value the previous one ended with
    ushort _carryBorder;
    VideoMode _carryMode = VideoMode.Low;

    /// <summary>ROWS and columns per face cell are the tube's constants; the host only zooms.</summary>
    public Tube(Monitor monitor)
    {
        Monitor = monitor;
        IsMono = monitor == Monitor.Mono;
        Width = IsMono ? MonoWidth : ColourWidth;
        Height = IsMono ? MonoHeight : ColourHeight;
        ReferenceSweep = IsMono ? MonoReferenceSweep : ColourReferenceSweep;
        _face = new ushort[Width * Height];
    }

    public Monitor Monitor { get; }
    public bool IsMono { get; }
    public int Width { get; }
    public int Height { get; }
    public int ReferenceSweep { get; }

    /// <summary>Whether the per-tick beam field is copied out at each wrap (the debug capture, off by default).</summary>
    public bool Capture { get; set; }

    /// <summary>Fields that exceeded the sweep buffer's bounds (design §6.3) — a counter, never silent.</summary>
    public long OverflowedFields { get; private set; }

    /// <summary>Fields that rolled the tube out of range — a counter for the instruments.</summary>
    public long OutOfRangeFields { get; private set; }

    /// <summary>The latest captured beam field (only when <see cref="Capture"/> is on).</summary>
    public BeamField? Beam { get; private set; }

    /// <summary>The machine's display output: the latest committed face (design §6.1).</summary>
    public TubePicture Picture => new()
    {
        Width = Width,
        Height = Height,
        Pixels = _face.AsMemory(0, Width * Height),
        FirstTick = _committedFirstTick,
        Fields = _fields,
        OutOfRange = _committedOutOfRange
    };

    /// <summary>True once at least one field has been committed.</summary>
    public bool HasPicture => _committedFirstTick >= 0;

    /// <summary>The face buffer, for the machine's own instruments.</summary>
    public ReadOnlySpan<ushort> Face => _face;

    public void Reset()
    {
        Array.Clear(_arena, 0, Math.Min(_arenaUsed, MaxFieldTicks));
        _lineCount = 0;
        _arenaUsed = 0;
        _fieldFirstTick = 0;
        _committedFirstTick = -1;
        _fields = 0;
        _committedOutOfRange = false;
        _overflowed = false;
        Beam = null;
        _carryBorder = 0;
        _carryMode = VideoMode.Low;
    }

    /// <summary>A line begins: its record opens in the sweep buffer.</summary>
    public void BeginLine(int lineNumber, long startTick)
    {
        if (_lineCount >= MaxFieldLines)
        {
            _overflowed = true;
            _cur = -1;
            _curStart = startTick;
            _curOffset = 0;
            _curTicks = 0;
            return;
        }

        int line = _lineCount++;
        if (line == 0)
        {
            _fieldFirstTick = startTick;
        }

        _lineStart[line] = startTick;
        _lineTicks[line] = 0;
        _lineOffset[line] = _arenaUsed;
        _lineWords[line] = 0;
        _deCount[line] = 0;
        _blankCount[line] = 0;
        _modeCount[line] = 0;
        _borderCount[line] = 0;

        // clear the line's cells (the arena is reused from the field before)
        int clear = Math.Min(MaxLineTicks, MaxFieldTicks - _arenaUsed);
        if (clear > 0)
        {
            _arena.AsSpan(_arenaUsed, clear).Clear();
        }

        _arenaUsed = Math.Min(_arenaUsed + MaxLineTicks, MaxFieldTicks);

        // the border colour and plane mode carry over: the line opens with the value the previous
        // one ended on (a CRT does not reset its beam colour at the line pulse)
        int borderBase = (line * MaxBorderEdges);
        _borderAt[borderBase] = 0;
        _borderRed[borderBase] = (byte)(_carryBorder >> 8);
        _borderGreen[borderBase] = (byte)(_carryBorder >> 4);
        _borderBlue[borderBase] = (byte)_carryBorder;
        _borderCount[line] = 1;

        int modeBase = (line * MaxModeSpans);
        _modeStart[modeBase] = 0;
        _modeTicks[modeBase] = 0;
        _modeValue[modeBase] = (byte)_carryMode;
        _modeCount[line] = 1;

        _cur = line;
        _curStart = startTick;
        _curOffset = _lineOffset[line];
        _curTicks = 0;
        _paintedMin = int.MaxValue;
        _paintedMax = -1;
        _deOpen = false;
        _blankOpen = false;
    }

    /// <summary>The current line's index and how many ticks it has run so far.</summary>
    public int CurrentLine => _cur;
    public long CurrentLineStart => _curStart;

    /// <summary>Absolute tick → line-relative tick (clamped into the line's buffer).</summary>
    int Rel(long instant) => (int)Math.Max(0, Math.Min(MaxLineTicks, instant - _curStart));

    /// <summary>
    /// The line an instant belongs to: every pin value is filed by the instant it carries (a late
    /// call for a line the sweep has already closed still lands in that line's cells).
    /// </summary>
    int LineOf(long instant)
    {
        if (_lineCount == 0)
        {
            return -1;
        }

        int last = _lineCount - 1;
        if (instant >= _lineStart[last])
        {
            return last;
        }

        for (int i = last - 1; i >= 0; i--)
        {
            if (instant >= _lineStart[i])
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>A tick of a line, clamped into its buffer.</summary>
    int Rel(int line, long instant) =>
        (int)Math.Max(0, Math.Min(MaxLineTicks, instant - _lineStart[line]));

    /// <summary>A <c>DE</c> edge: the window's span list, filed by the instant the pin carried it.</summary>
    public void DeEdge(long instant, bool high)
    {
        int line = LineOf(instant);
        if (line < 0)
        {
            return;
        }

        int at = Rel(line, instant);
        if (high)
        {
            if (!_deOpen)
            {
                _deOpen = true;
                _deLine = line;
                _deOpenAt = at;
            }
        }
        else if (_deOpen && _deLine == line)
        {
            _deOpen = false;
            int count = _deCount[line];
            if (count < MaxDeSpans && at > _deOpenAt)
            {
                int index = (line * MaxDeSpans) + count;
                _deStart[index] = _deOpenAt;
                _deTicks[index] = at - _deOpenAt;
                _deCount[line] = count + 1;
            }
        }
    }

    /// <summary>The blanking level's edges: cells during BLANK are 0 (design §7.1).</summary>
    public void BlankEdge(long instant, bool high)
    {
        int line = LineOf(instant);
        if (line < 0)
        {
            return;
        }

        int at = Rel(line, instant);
        if (high)
        {
            if (!_blankOpen)
            {
                _blankOpen = true;
                _blankLine = line;
                _blankOpenAt = at;
            }
        }
        else if (_blankOpen && _blankLine == line)
        {
            _blankOpen = false;
            int count = _blankCount[line];
            if (count < MaxBlankSpans && at > _blankOpenAt)
            {
                int index = (line * MaxBlankSpans) + count;
                _blankStart[index] = _blankOpenAt;
                _blankTicks[index] = at - _blankOpenAt;
                _blankCount[line] = count + 1;
            }
        }
    }

    /// <summary>The border colour's edges (palette 0's then-current value; 0 in mono).</summary>
    public void BorderEdge(long instant, ushort rgb)
    {
        _carryBorder = rgb;
        int line = LineOf(instant);
        if (line < 0)
        {
            return;
        }

        int at = Rel(line, instant);
        int count = _borderCount[line];
        int baseIndex = line * MaxBorderEdges;
        int last = baseIndex + Math.Max(0, count - 1);

        // the tick the table's last edge carries rewritten: the tick-0 base slot *is* the carried
        // colour, so a store at the line's start updates that edge and a store after it appends
        // beside it — overwriting the base would leave the line's first ticks reading the zeroed
        // slot after it (the whole unpainted border black for the line)
        if (count > 0 && _borderAt[last] == at)
        {
            _borderRed[last] = (byte)(rgb >> 8);
            _borderGreen[last] = (byte)(rgb >> 4);
            _borderBlue[last] = (byte)rgb;
            return;
        }

        if (count >= MaxBorderEdges)
        {
            // a line with more border writes than the table holds: the newest wins from its tick
            _borderRed[last] = (byte)(rgb >> 8);
            _borderGreen[last] = (byte)(rgb >> 4);
            _borderBlue[last] = (byte)rgb;
            return;
        }

        int index = baseIndex + count;
        _borderAt[index] = at;
        _borderRed[index] = (byte)(rgb >> 8);
        _borderGreen[index] = (byte)(rgb >> 4);
        _borderBlue[index] = (byte)rgb;
        _borderCount[line] = count + 1;
    }

    /// <summary>A plane-mode edge: the Shifter's law changed at this instant (design §7.1).</summary>
    public void ModeEdge(long instant, VideoMode mode)
    {
        _carryMode = mode;
        int line = LineOf(instant);
        if (line < 0)
        {
            return;
        }

        int at = Rel(line, instant);
        int count = _modeCount[line];
        int baseIndex = line * MaxModeSpans;

        if (count > 0 && (VideoMode)_modeValue[baseIndex + count - 1] == mode)
        {
            return;
        }

        if (count >= MaxModeSpans)
        {
            return;
        }

        if (count > 0)
        {
            int last = baseIndex + count - 1;
            _modeTicks[last] = Math.Max(0, at - _modeStart[last]);
        }

        _modeStart[baseIndex + count] = at;
        _modeTicks[baseIndex + count] = 0;
        _modeValue[baseIndex + count] = (byte)mode;
        _modeCount[line] = count + 1;
    }

    /// <summary>One emitted pixel: <c>pixelTicks</c> equal cells from this instant (design §6.3).</summary>
    public void Paint(long instant, ushort rgb, int pixelTicks)
    {
        // the sweep's own line is the overwhelmingly common case (design §6.3: the Shifter paints
        // at its own pixel tick while the line is in flight): no line lookup, no clamping
        if (_cur >= 0 && instant >= _curStart && instant - _curStart < MaxLineTicks)
        {
            int fastTick = (int)(instant - _curStart);
            int fastLimit = _curTicks > 0 ? _curTicks : MaxLineTicks;
            int fastEnd = fastTick + pixelTicks;
            if (fastEnd > fastLimit)
            {
                fastEnd = fastLimit;
            }

            if (fastEnd > fastTick)
            {
                int dst = _curOffset + fastTick;
                ushort[] a = _arena;
                int count = fastEnd - fastTick;
                ushort mark = (ushort)(rgb | PaintedBit);

                if (count == 4)
                {
                    a[dst] = mark;
                    a[dst + 1] = mark;
                    a[dst + 2] = mark;
                    a[dst + 3] = mark;
                }
                else if (count == 2)
                {
                    a[dst] = mark;
                    a[dst + 1] = mark;
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        a[dst + i] = mark;
                    }
                }

                if (fastTick < _paintedMin)
                {
                    _paintedMin = fastTick;
                }

                if (fastEnd > _paintedMax)
                {
                    _paintedMax = fastEnd;
                }
            }

            return;
        }

        int line = LineOf(instant);
        if (line < 0)
        {
            return;
        }

        int tick = Rel(line, instant);

        int limit = line == _cur && _curTicks > 0 ? _curTicks : MaxLineTicks;
        int end = tick + pixelTicks;
        if (end > limit)
        {
            end = limit;
        }

        if (end > MaxLineTicks)
        {
            end = MaxLineTicks;
        }

        int at = _lineOffset[line] + tick;
        ushort[] arena = _arena;
        ushort slowMark = (ushort)(rgb | PaintedBit);

        for (int t = tick; t < end; t++, at++)
        {
            arena[at] = slowMark;
        }

        if (end > tick && line == _cur)
        {
            if (tick < _paintedMin)
            {
                _paintedMin = tick;
            }

            if (end > _paintedMax)
            {
                _paintedMax = end;
            }
        }
    }

    /// <summary>
    /// A run of same-size emitted pixels adjacent in tick (design §6.3's cells, batched — G8): the
    /// run lays <c>colours[i]</c> over <c>pixelTicks</c> cells each from <paramref name="instant"/>.
    /// One placement check for the whole run, then a tight loop of cell stores; a pixel overhanging
    /// the line is clamped the way <see cref="Paint"/> clamps it, and a run that is not on the
    /// sweep's own line falls back to the per-pixel path (late filing by instant, design §5).
    /// </summary>
    public void PaintGroup(long instant, ushort[] colours, int count, int pixelTicks)
    {
        if (count <= 0 || pixelTicks <= 0)
        {
            return;
        }

        if (_cur >= 0 && instant >= _curStart && pixelTicks > 0)
        {
            int start = (int)(instant - _curStart);
            if (start < MaxLineTicks)
            {
                int limit = _curTicks > 0 ? _curTicks : MaxLineTicks;
                int end = start + (count * pixelTicks);
                if (end > limit)
                {
                    end = limit;
                }

                if (end > start)
                {
                    ushort[] a = _arena;
                    int dst = _curOffset + start;
                    int stop = _curOffset + end;
                    int i = 0;
                    int n = end - start;
                    int whole = pixelTicks == 4 ? (n >> 2) : (pixelTicks == 2 ? (n >> 1) : 0);

                    if (pixelTicks == 4)
                    {
                        // four cells of one pixel as a single 64-bit store (the flag rides in the cell)
                        ref ushort cells = ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(a);
                        for (int k = 0; k < whole; k++, i++, dst += 4)
                        {
                            ulong word = (ulong)(colours[i] | PaintedBit) * 0x0001_0001_0001_0001UL;
                            System.Runtime.CompilerServices.Unsafe.WriteUnaligned(
                                ref System.Runtime.CompilerServices.Unsafe.As<ushort, byte>(
                                    ref System.Runtime.CompilerServices.Unsafe.Add(ref cells, dst)),
                                word);
                        }
                    }
                    else if (pixelTicks == 2)
                    {
                        for (int k = 0; k < whole; k++, i++, dst += 2)
                        {
                            uint pair = (uint)(colours[i] | PaintedBit) * 0x0001_0001U;
                            System.Runtime.InteropServices.MemoryMarshal.Cast<ushort, uint>(a.AsSpan(dst, 2))[0] = pair;
                        }
                    }

                    while (dst < stop && i < count)
                    {
                        ushort mark = (ushort)(colours[i++] | PaintedBit);
                        int pxEnd = dst + pixelTicks;
                        int clampEnd = pxEnd > stop ? stop : pxEnd;
                        for (int t = dst; t < clampEnd; t++)
                        {
                            a[t] = mark;
                        }

                        dst = pxEnd;
                    }

                    if (start < _paintedMin)
                    {
                        _paintedMin = start;
                    }

                    int done = end < start + (count * pixelTicks) ? end : start + (count * pixelTicks);
                    if (done > _paintedMax)
                    {
                        _paintedMax = done;
                    }
                }

                return;
            }
        }

        for (int i = 0; i < count; i++)
        {
            Paint(instant + ((long)i * pixelTicks), colours[i], pixelTicks);
        }
    }

    /// <summary>How many words the GSTMCU fetched on the current line (for the captured line).</summary>
    public void NoteWords(int words)
    {
        if (_cur >= 0)
        {
            _lineWords[_cur] = words;
        }
    }

    /// <summary>
    /// The line's close: its ticks are known, the mode spans are closed, and every cell the Shifter
    /// did not paint takes the border colour (or 0 in BLANK).
    /// </summary>
    public void EndLine(long instant, int words)
    {
        if (_cur < 0)
        {
            return;
        }

        int ticks = (int)Math.Clamp(instant - _curStart, 0, MaxLineTicks);
        _curTicks = ticks;
        _lineTicks[_cur] = ticks;
        _lineWords[_cur] = words;

        if (_deOpen && _deLine == _cur)
        {
            _deOpen = false;
            int count = _deCount[_cur];
            if (count < MaxDeSpans && ticks > _deOpenAt)
            {
                int index = (_cur * MaxDeSpans) + count;
                _deStart[index] = _deOpenAt;
                _deTicks[index] = ticks - _deOpenAt;
                _deCount[_cur] = count + 1;
            }
        }

        if (_blankOpen && _blankLine == _cur)
        {
            _blankOpen = false;
            int count = _blankCount[_cur];
            if (count < MaxBlankSpans && ticks > _blankOpenAt)
            {
                int index = (_cur * MaxBlankSpans) + count;
                _blankStart[index] = _blankOpenAt;
                _blankTicks[index] = ticks - _blankOpenAt;
                _blankCount[_cur] = count + 1;
            }
        }

        // close the mode spans so they tile [0, Ticks)
        int modes = _modeCount[_cur];
        if (modes > 0)
        {
            int baseMode = _cur * MaxModeSpans;
            for (int i = 0; i < modes; i++)
            {
                int start = _modeStart[baseMode + i];
                if (i == modes - 1)
                {
                    _modeTicks[baseMode + i] = Math.Max(0, ticks - start);
                }
                else if (_modeTicks[baseMode + i] == 0 && i + 1 < modes)
                {
                    _modeTicks[baseMode + i] = Math.Max(0, _modeStart[baseMode + i + 1] - start);
                }
            }

            // a span left open from tick 0 must start at 0
            if (_modeStart[baseMode] != 0)
            {
                _modeStart[baseMode] = 0;
                _modeTicks[baseMode] = Math.Max(0, _modeTicks[baseMode]);
            }
        }

        FillUnpainted(ticks);
    }

    bool InBlank(int line, int tick)
    {
        int count = _blankCount[line];
        int baseIndex = line * MaxBlankSpans;
        for (int i = 0; i < count; i++)
        {
            int start = _blankStart[baseIndex + i];
            if (tick >= start && tick < start + _blankTicks[baseIndex + i])
            {
                return true;
            }
        }

        return false;
    }

    ushort BorderAt(int line, int tick)
    {
        int count = _borderCount[line];
        int baseIndex = line * MaxBorderEdges;
        ushort value = 0;
        for (int i = 0; i < count; i++)
        {
            if (_borderAt[baseIndex + i] <= tick)
            {
                value = (ushort)((_borderRed[baseIndex + i] << 8) | (_borderGreen[baseIndex + i] << 4) | _borderBlue[baseIndex + i]);
            }
            else
            {
                break;
            }
        }

        return value;
    }

    void FillUnpainted(int ticks)
    {
        int line = _cur;
        int offset = _curOffset;
        ushort[] arena = _arena;
        int pmin = _paintedMin;
        int pmax = _paintedMax;
        int scan = 0;

        int bc = _blankCount[line];
        int bb = line * MaxBlankSpans;
        int rc = _borderCount[line];
        int rb = line * MaxBorderEdges;

        while (scan < ticks)
        {
            int next = ticks;
            bool inBlank = false;

            for (int i = 0; i < bc; i++)
            {
                int start = _blankStart[bb + i];
                int end = start + _blankTicks[bb + i];
                if (scan >= start && scan < end)
                {
                    inBlank = true;
                    if (end < next)
                    {
                        next = end;
                    }
                }
                else if (start > scan && start < next)
                {
                    next = start;
                }
            }

            ushort colour = 0;
            for (int i = 0; i < rc; i++)
            {
                int at = _borderAt[rb + i];
                if (at <= scan)
                {
                    colour = (ushort)((_borderRed[rb + i] << 8) | (_borderGreen[rb + i] << 4) | _borderBlue[rb + i]);
                }
                else
                {
                    if (at < next)
                    {
                        next = at;
                    }

                    break;
                }
            }

            ushort fill = inBlank ? (ushort)0 : colour;
            int length = next - scan;

            if (pmax < 0 || scan >= pmax || next <= pmin)
            {
                // no emitted pixel in this stretch: a span fill, not a per-cell walk
                if (fill == 0)
                {
                    arena.AsSpan(offset + scan, length).Clear();
                }
                else
                {
                    arena.AsSpan(offset + scan, length).Fill(fill);
                }
            }
            else
            {
                for (int t = scan; t < next; t++)
                {
                    if ((arena[offset + t] & PaintedBit) == 0)
                    {
                        arena[offset + t] = fill;
                    }
                }
            }

            scan = next;
        }
    }

    /// <summary>
    /// The field wrapped: project the swept lines into the face (design §6.3) and commit it as the
    /// picture. A field that overflowed the sweep buffer keeps the previous picture and counts.
    /// </summary>
    public void SealField(long wrapInstant)
    {
        int lines = _lineCount;
        int duration = (int)Math.Clamp(wrapInstant - _fieldFirstTick, 0, int.MaxValue);

        bool overflow = _overflowed || _arenaUsed >= MaxFieldTicks;
        _overflowed = false;

        if (overflow || lines == 0 || duration <= 0)
        {
            if (overflow)
            {
                OverflowedFields++;
            }

            ClearField();
            return;
        }

        // OutOfRange (design §6.2): the two tubes' own nominal envelopes
        bool outOfRange;
        if (IsMono)
        {
            outOfRange = lines != 501;
            for (int i = 0; !outOfRange && i < lines; i++)
            {
                outOfRange = _lineTicks[i] != 896 && _lineTicks[i] != 0;
            }
        }
        else
        {
            outOfRange = lines != 263 && lines != 313;
            for (int i = 0; !outOfRange && i < lines; i++)
            {
                int t = _lineTicks[i];
                outOfRange = t != 0 && t != 2032 && t != 2048;
            }
        }

        if (Capture)
        {
            CaptureField(duration, overflow);
        }

        Project(lines, duration);

        _committedFirstTick = _fieldFirstTick;
        _committedOutOfRange = outOfRange;
        _fields++;
        if (outOfRange)
        {
            OutOfRangeFields++;
        }

        ClearField();
    }

    void ClearField()
    {
        // each line's cells are cleared again when its slot is reused (BeginLine), so the field's
        // end only has to rewind the counters — no second pass over the 641 024-tick buffer (G8)
        _lineCount = 0;
        _arenaUsed = 0;
        _cur = -1;
        _deOpen = false;
        _blankOpen = false;
    }

    readonly ushort[] _row = new ushort[ColourWidth];


    void Project(int lines, int duration)
    {
        int width = Width;
        int height = Height;
        long fieldStart = _fieldFirstTick;
        Span<ushort> face = _face;
        ushort[] row = _row;
        ushort[] arena = _arena;

        int line = 0;
        int rowLine = -1;
        for (int y = 0; y < height; y++)
        {
            long t = fieldStart + (((2L * y) + 1) * duration) / (2L * height);

            while (line < lines && t >= _lineStart[line] + Math.Max(1, _lineTicks[line]))
            {
                line++;
            }

            Span<ushort> destination = face.Slice(y * width, width);

            if (line >= lines || t < _lineStart[line] || _lineTicks[line] <= 0)
            {
                destination.Clear();
                continue;
            }

            if (line != rowLine)
            {
                rowLine = line;
                int ticks = _lineTicks[line];
                int offset = _lineOffset[line];

                if (!IsMono)
                {
                    // 2 ticks a column: tick = 2x + 1
                    int full = Math.Min(width, (ticks - 1) / 2);
                    if (full < 0)
                    {
                        full = 0;
                    }

                    int j = offset + 1;
                    int x = 0;
                    for (; x + 3 < full; x += 4, j += 8)
                    {
                        row[x] = (ushort)(arena[j] & ColourMask);
                        row[x + 1] = (ushort)(arena[j + 2] & ColourMask);
                        row[x + 2] = (ushort)(arena[j + 4] & ColourMask);
                        row[x + 3] = (ushort)(arena[j + 6] & ColourMask);
                    }

                    for (; x < full; x++)
                    {
                        row[x] = (ushort)(arena[offset + (2 * x) + 1] & ColourMask);
                    }

                    for (int x2 = full; x2 < width; x2++)
                    {
                        row[x] = 0;
                    }
                }
                else
                {
                    // 1 tick a column: tick = x
                    int full = Math.Min(width, ticks);
                    for (int x = 0; x < full; x++)
                    {
                        row[x] = (ushort)(arena[offset + x] & ColourMask);
                    }

                    row.AsSpan(full, width - full).Clear();
                }
            }

            row.AsSpan(0, width).CopyTo(destination);
        }
    }

    void CaptureField(int duration, bool overflow)
    {
        int lines = _lineCount;
        int used = Math.Min(_arenaUsed, MaxFieldTicks);
        var signal = new ushort[used];
        for (int i = 0; i < used; i++)
        {
            signal[i] = (ushort)(_arena[i] & ColourMask);
        }

        var array = new BeamLine[lines];
        for (int i = 0; i < lines; i++)
        {
            int deCount = _deCount[i];
            var de = new DeSpan[deCount];
            int deBase = i * MaxDeSpans;
            for (int k = 0; k < deCount; k++)
            {
                de[k] = new DeSpan(_deStart[deBase + k], _deTicks[deBase + k]);
            }

            int modeCount = _modeCount[i];
            var modes = new ModeSpan[modeCount];
            int modeBase = i * MaxModeSpans;
            for (int k = 0; k < modeCount; k++)
            {
                modes[k] = new ModeSpan(_modeStart[modeBase + k], _modeTicks[modeBase + k], (VideoMode)_modeValue[modeBase + k]);
            }

            array[i] = new BeamLine
            {
                Number = i,
                StartTick = _lineStart[i],
                Ticks = _lineTicks[i],
                SignalOffset = _lineOffset[i],
                WordsFetched = _lineWords[i],
                Window = de,
                Modes = modes
            };
        }

        Beam = new BeamField
        {
            FirstTick = _fieldFirstTick,
            DurationTicks = duration,
            Lines = array,
            Signal = signal,
            Sealed = true,
            Overflowed = overflow
        };
    }
}
