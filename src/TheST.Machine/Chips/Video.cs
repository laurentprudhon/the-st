namespace TheST.Machine.Chips;

/// <summary>
/// The two rasters a Shifter drives, and the reason one screen value cannot serve both: the colour
/// raster is 840 × 284 (PAL, 15 kHz, 50 Hz) and the SM124's is 640 × 400 (its own ~71 Hz raster), so a
/// mono machine does **not** receive the colour picture at another size (`design/video.md` §5, §10.4).
/// </summary>
public enum VideoRaster
{
    /// <summary>Low and medium res: the 840 × 284 PAL colour raster, palette applied.</summary>
    Colour,

    /// <summary>High res: the 640 × 400 SM124 raster, palette bypassed, border always black.</summary>
    Mono
}

/// <summary>
/// The Video chip (design/video.md, ADR 0012): the shifter, the palette, the pixel counter and — the
/// reason it is a real chip and not a stub — the two committed screens it writes a chunk at a time.
///
/// Its work is driven by the System Control Unit's group delivery (one chunk per group in low res),
/// by the window's edges and by the beam: one wake per line row lays that row's border in the colour 0
/// in force, and each group delivery paints the sixteen pixels the window asked for. It takes no
/// <c>nextDeadline</c>: every iteration is ended by a subscription or by the line's own date, which is
/// exactly the shape ADR 0008 §5 asks for.
/// </summary>
public sealed class Video : Chip
{
    /// <summary>The PAL colour raster, borders included: 840 × 284, 16-bit 0RGB.</summary>
    public const int ColourColumns = 840;
    public const int ColourRows = 284;

    /// <summary>The SM124 raster: 640 × 400.</summary>
    public const int MonoColumns = 640;
    public const int MonoRows = 400;

    /// <summary>Where the display area starts inside the colour buffer: 100 low-res pixels of border.</summary>
    public const int LeftBorderColumns = 100;

    /// <summary>
    /// The raster's frame is now the machine's: 313 lines of 2 048 ticks = 641 024 ticks = `Ticks.Frame`,
    /// the GSTMCU's vertical-sync period (`research/gstmcu-silicon-implementation.md` §5.3). Until #173 the
    /// picture completed on this grid while the block completed on ADR 0001's 640 000-tick idealisation,
    /// and the two drifted one frame every 626; #173 made one grid of them, so a picture's stamp and a
    /// block's stamp are the same frame for ever.
    /// </summary>
    public const long FrameTicks = Ticks.Frame;

    /// <summary>A low-res group's span: sixteen pixels, each two columns at the 16 MHz reference.</summary>
    const int GroupColumns = 32;

    /// <summary>The window's fetched picture: 320 low-res pixels, 640 columns.</summary>
    const int PictureColumns = 640;

    readonly Machine _machine;
    readonly ValueLog _groupLog;
    readonly ValueLog _deLog;
    readonly ValueLog _mdLog;

    readonly ushort[] _colour = new ushort[ColourColumns * ColourRows];
    readonly ushort[] _mono = new ushort[MonoColumns * MonoRows];

    // ---- the committed picture (ADR 0012, ADR 0018 §1) — Video's state, as Sound's block is -------
    // `_colour` is the raster in flight: the beam writes it row by row, so a reader at an arbitrary
    // instant gets a half-painted picture. The **completed** picture is copied here at the last group
    // of the last active line — once a frame, 477 120 bytes — and a host reads that, exactly as it
    // reads Sound's published block. Without it the "one frame snapshot" of ADR 0018 cannot exist: the
    // host's 640 000-tick boundary falls inside the display window on 400 of the raster's 626 frames
    // (check-view's frame rows measure it), and a snapshot copied then would be torn.

    /// <summary>The last completed picture, 0RGB — the value a host paints.</summary>
    readonly ushort[] _frame = new ushort[ColourColumns * ColourRows];

    /// <summary>The committed picture's first machine tick — −1 before the first picture completes.</summary>
    long _frameStamp = -1;

    /// <summary>The sixteen latches, in the part's own order — `0 3 2 1` for the weights `1 8 4 2`.</summary>
    readonly ushort[] _palette = new ushort[16];

    /// <summary>
    /// `$FF8260` … `$FF8265`, byte indexed (<c>offset &amp; 0x3F</c>). Six registers: the bound covers
    /// the two fine-scroll registers, whose stores used to fall off the end of a 0x24 array.
    /// </summary>
    readonly byte[] _shifter = new byte[0x26];

    readonly ushort[] _words = new ushort[4];

    long _groupSeq = long.MinValue;
    int _row = -1;

    // ---- reported, never gated -----------------------------------------------------------
    public long ChunkWrites { get; private set; }
    public long GroupWrites { get; private set; }

    /// <summary>Display lines whose window delivered its last group — 200 a frame.</summary>
    public long LineCompletions { get; private set; }

    public long FrameCompletions { get; private set; }
    public long LineAnchors { get; private set; }

    public Video(Engine engine, int id, Machine machine)
        : base(engine, id, "Video")
    {
        _machine = machine;
        _groupLog = engine.Log(Wires.Group);
        _deLog = engine.Log(Wires.De);
        _mdLog = engine.Log(Wires.Md);

        // mono is paper white on black by default
        Array.Fill(_palette, (ushort)0x0777);
        _palette[0] = 0;
    }

    /// <summary>The colour raster, 0RGB — what a host paints.</summary>
    public ReadOnlySpan<ushort> ColourScreen => _colour;

    /// <summary>
    /// The raster the Shifter is driving — `$FF8260`'s two low bits: `10` is high res (the SM124's
    /// 640 × 400), and low (`00`) and medium (`01`) both go to the 840 × 284 colour raster. The mode
    /// **selects** which buffer a chunk lands in (`design/video.md` §5); the model paints the colour
    /// one, and mono's raster — its own document clock and 400 lines — is §10.4's open point.
    /// </summary>
    public VideoRaster Raster => (_shifter[0] & 0x03) == 0x02 ? VideoRaster.Mono : VideoRaster.Colour;

    /// <summary>
    /// The last **completed** picture, 0RGB: 840 × 284 words, copied whole at the raster frame's end.
    /// This is the screen half of the Emulator's frame snapshot (ADR 0018 §1); <see cref="ColourScreen"/>
    /// stays the instrument for what the beam has painted so far, which is what <c>check-video</c> reads.
    /// It is the **colour** raster's picture: a mono machine has its own raster and its own timing, and
    /// the model paints none of it (<see cref="Raster"/>, `design/video.md` §10.4).
    /// </summary>
    public ReadOnlySpan<ushort> Frame => _frame;

    /// <summary>The committed picture's first machine tick on the raster's 641 024-tick grid; −1 until the first completes.</summary>
    public long FrameFirstTick => _frameStamp;

    public ReadOnlySpan<ushort> MonoScreen => _mono;

    /// <summary>
    /// `$FF8265 ≠ 0`: the shifter asks the controller for the group in advance — four `LOAD`s issued
    /// before `DE` opens, one extra group a line (design/video.md §6; the study's `PRELOAD`,
    /// research/gst-shifter-implementation.md §4.2). The count is the System Control Unit's, so this is
    /// the bit it reads when it schedules — the same no-wire path `$FF8260`'s direction takes.
    /// </summary>
    public bool Prefetch => (_shifter[0x25] & 0x0F) != 0;

    /// <summary>How far the prefetch moves the line's first `LOAD` back: one group, or none.</summary>
    public int PrefetchGroups => Prefetch ? 1 : 0;

    /// <summary>
    /// The pixel counter's phase at the window's edge — what decides whether the window's first and
    /// last reload happen. The counter is enabled at `DE`'s edges; a fine-scroll offset that reaches
    /// the shift path without a prefetch leaves it out of step with the group boundary, the reload
    /// control misses the edge reloads, and their sixteen pixels are palette colour 0 (design/video.md
    /// §3, §6; the study's "every other 16 pixels background" is the same missed reload).
    /// </summary>
    public int PixelPhase => Prefetch ? 0 : _shifter[0x24] & 0x0F;

    /// <summary>The fine-scroll offset the part holds, 0–15 px — a value, applied in the shift path (payload).</summary>
    public int PixelOffset => _shifter[0x24] & 0x0F;

    public void Launch()
    {
        _ = Run();
    }

    async SimTask Run()
    {
        while (true)
        {
            ValueLog groups = _groupLog;
            int index = groups.IndexAfter(_groupSeq);

            if (index < 0 || index >= groups.Count)
            {
                await WaitFor(long.MaxValue, Wires.Group, _groupSeq);
                continue;
            }

            Record delivery = groups[index];
            _groupSeq = delivery.Seq;

            if (_deLog.ValueAt(delivery.Instant) == 0)
            {
                continue;   // a group outside the window paints nothing
            }

            PaintGroup(delivery.Instant, delivery.Seq);
        }
    }

    /// <summary>
    /// The border a row carries, laid at the row's first delivery and before its pixels, so a mid-frame
    /// `$FF8240` write recolours the surround line by line. A display row's ends are two spans; the
    /// frame's two border bands have no delivery of their own, so the top 39 rows are written when the
    /// beam reaches the first display line and the bottom 45 when it leaves the last — between them the
    /// frame's 284 rows all carry palette colour 0 outside the window (design/video.md §5).
    /// </summary>
    void RowStart(int line)
    {
        FillBorder(line, 0, LeftBorderColumns);
        FillBorder(line, LeftBorderColumns + PictureColumns, ColourColumns);

        if (line == Chips.SystemControlUnit.FirstActiveLine)
        {
            FillBand(0, line);
        }
        else if (line == Chips.SystemControlUnit.FirstActiveLine + Chips.SystemControlUnit.ActiveLines - 1)
        {
            FillBand(line + 1, ColourRows);
        }
    }

    void FillBand(int firstRow, int lastRow)
    {
        for (int row = firstRow; row < lastRow; row++)
        {
            FillBorder(row, 0, ColourColumns);
        }
    }

    /// <summary>
    /// One group delivery = one chunk: four words shifted out as sixteen pixels, each resolved through
    /// the palette and written twice across (a low-res pixel is 2 columns at the 16 MHz reference).
    ///
    /// The chunk's column is arithmetic on the instant — column = (instant − `DE`'s release) ÷ a group
    /// — never a running accumulator, so the window's edges are where the beam says they are. The
    /// prefetch's twenty-first group is delivered as the window closes and paints nothing; the window
    /// carries twenty. When the pixel counter missed its edge reloads (<see cref="PixelPhase"/>), the window's
    /// first and last group are the ones that never load: their columns keep the border colour the row
    /// was filled with, which is the "starts sixteen pixels late and ends sixteen short" row.
    /// </summary>
    void PaintGroup(long instant, long groupSeq)
    {
        int line = _machine.SystemControlUnitLineAt(instant);
        if (line >= ColourRows)
        {
            return;
        }

        if (line != _row)
        {
            _row = line;
            RowStart(line);

            // the anchor's payload stays the row inside the display (line 39 is row 0): a record's
            // payload is a member of the stream, so it moves the boot pair and the counter's own
            // carried value is a question for the owner, not a quiet edit here.
            Anchor(Channels.Slot(0, "pixel counter"), (ushort)(line - Chips.SystemControlUnit.FirstActiveLine));
            LineAnchors++;
        }

        long lineStart = instant - (instant % Chips.SystemControlUnit.LineTicks);
        int group = (int)((instant - lineStart - Chips.SystemControlUnit.DeAssertOffset) / Chips.SystemControlUnit.GroupTicks);
        if (group < 0 || group >= Chips.SystemControlUnit.GroupsPerLine)
        {
            return;   // the prefetch's twenty-first group closes the window; the window carries twenty
        }

        if (group == Chips.SystemControlUnit.GroupsPerLine - 1)
        {
            LineCompletions++;

            if (line == Chips.SystemControlUnit.FirstActiveLine + Chips.SystemControlUnit.ActiveLines - 1)
            {
                FrameCompletions++;
            }
        }

        // The picture turns over at the last group of the last active line — where `FrameCompletions`
        // counts it — and every row of the raster then carries this frame's colour. But this group's
        // sixteen pixels are painted *below*, and two early returns (a missed edge reload, an empty
        // `MD` ring) leave them at palette colour 0; so the commit is taken after the paint, or on
        // whichever return came first. That order is the whole point: a picture committed before its
        // last group would be one group — 32 columns of the last display line — behind.
        bool lastOfPicture = line == Chips.SystemControlUnit.FirstActiveLine + Chips.SystemControlUnit.ActiveLines - 1
                             && group == Chips.SystemControlUnit.GroupsPerLine - 1;

        if (PixelPhase != 0 && (group == 0 || group == Chips.SystemControlUnit.GroupsPerLine - 1))
        {
            if (lastOfPicture)
            {
                CommitPicture(instant);
            }

            return;   // a reload the counter missed: the sixteen pixels stay palette colour 0
        }

        // the four words the System Control Unit put on MD0–MD15 for this group. **Anchored to the
        // group record's sequence, not to its instant**: MD is the data bus, and every bus read a
        // CPU performs writes a record on it too, so "the last four records at this instant" is the
        // fetch's four only when nothing else read the bus in the same 500 ns. The System Control
        // Unit writes the four words and then the group record, in one step, so the four records
        // immediately before this one are always the fetch's — whatever shares the instant.
        ValueLog md = _mdLog;
        int last = md.IndexBefore(groupSeq);
        int first = last - 3;
        if (first < 0)
        {
            if (lastOfPicture)
            {
                CommitPicture(instant);
            }
            return;
        }

        for (int word = 0; word < 4; word++)
        {
            _words[word] = md[first + word].Value;
        }

        int column = LeftBorderColumns + (group * GroupColumns);
        for (int pixel = 0; pixel < 16; pixel++)
        {
            int bit = 15 - pixel;
            int colour =
                ((_words[0] >> bit) & 1) |
                (((_words[1] >> bit) & 1) << 1) |
                (((_words[2] >> bit) & 1) << 2) |
                (((_words[3] >> bit) & 1) << 3);

            ushort rgb = Rotate(_palette[colour]);
            _colour[(line * ColourColumns) + column + (pixel * 2)] = rgb;
            _colour[(line * ColourColumns) + column + (pixel * 2) + 1] = rgb;
        }

        ChunkWrites++;
        GroupWrites++;

        if (lastOfPicture)
        {
            CommitPicture(instant);
        }
    }

    /// <summary>
    /// The last group of the last active line is painted: every row of the raster carries this frame's
    /// colour, so the picture is whole and <see cref="Frame"/> becomes it. The stamp is the raster
    /// frame's **first** tick — <c>instant − instant % 641 024</c> — the counterpart of the block's
    /// <c>BlockFirstTick</c>, and the reason the two grids can be compared at all.
    /// </summary>
    void CommitPicture(long instant)
    {
        _colour.AsSpan().CopyTo(_frame);
        _frameStamp = instant - (instant % FrameTicks);
    }

    void FillBorder(int row, int from, int to)
    {
        // one span fill, not a loop: the two bands are 70 560 words a frame, and a scalar fill there
        // is a measurable share of G8's 11 ms budget (the vectorised `Fill` is the store path a
        // frame-rate instrument can afford)
        int end = Math.Min(to, ColourColumns);
        if (end > from)
        {
            _colour.AsSpan((row * ColourColumns) + from, end - from).Fill(Rotate(_palette[0]));
        }
    }

    /// <summary>
    /// The part's register order rotated into the 0RGB word the screen holds. Atari's register table
    /// gives a channel's four bits as `0 3 2 1` encoding the weights `1 8 4 2`: the field's most
    /// significant bit carries weight 1 and its next bit weight 8, one left rotation of the nibble with
    /// the low bit dropped in above the old most significant one. So `$0777` is 14/15 red and full red
    /// is `$0F00` (research/gst-shifter-implementation.md §3.6).
    /// </summary>
    static ushort Rotate(ushort word) =>
        (ushort)((RotateNibble(word >> 12) << 12)
                 | (RotateNibble((word >> 8) & 0x0F) << 8)
                 | (RotateNibble((word >> 4) & 0x0F) << 4)
                 | RotateNibble(word & 0x0F));

    static int RotateNibble(int nibble) => ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01);

    // ---- the register file ----------------------------------------------------------------

    /// <summary>
    /// The palette latches: sixteen words, stored in the part's own order and answered back exactly as
    /// written, because a load is the latch (design/video.md §4). The rotation into RGB happens at the
    /// pixel (<see cref="Rotate"/>), never here. A byte write arrives already duplicated into both
    /// halves — the 68000 puts the byte on both halves of the bus and the latch takes the word — which
    /// is the System Control Unit's size-and-lane fact, not this chip's.
    /// </summary>
    public ushort RegisterPalette(int index, ushort value, bool isWrite)
    {
        if (index < 0 || index >= 16)
        {
            return 0;
        }

        if (isWrite)
        {
            _palette[index] = value;
            Anchor(Channels.Slot(1, "palette"), value);
        }

        return _palette[index];
    }

    /// <summary>
    /// The Shifter's own registers. <c>$FF8260</c>/<c>$FF8261</c> are the mode and the plane mode;
    /// <c>$FF8264</c> and <c>$FF8265</c> hold the pixel offset (0–15) and the prefetch bit, and they
    /// read back what was written — the bound this array now carries.
    /// </summary>
    public ushort RegisterShifter(int offset, ushort value, bool isWrite)
    {
        int index = offset & 0x3F;
        if (index < 0 || index >= _shifter.Length)
        {
            return 0;
        }

        if (isWrite)
        {
            _shifter[index] = (byte)(value & 0xFF);
            Anchor(Channels.Slot(2, "shifter"), (ushort)((index << 8) | (value & 0xFF)));
            return _shifter[index];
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
