namespace TheST.Machine.Chips;

/// <summary>
/// The two rasters a Shifter drives, and the reason one screen value cannot serve both: the colour
/// raster is 840 × 284 (PAL, 15 kHz, 50 Hz) and the SM124's is 736 × 501 (its own ~71 Hz raster — the
/// 640 × 400 picture inside the blanking's border), so a
/// mono machine does **not** receive the colour picture at another size (`design/video.md` §5, §10.4).
/// </summary>
public enum VideoRaster
{
    /// <summary>Low and medium res: the 840 × 284 PAL colour raster, palette applied.</summary>
    Colour,

    /// <summary>High res: the SM124's 736 × 501 raster — the 640 × 400 picture inside a black border, palette bypassed.</summary>
    Mono
}

/// <summary>
/// The three modes `$FF8260`'s low bits name, which is one value more than the Raster carries: low and
/// medium res share the 840 × 284 colour raster but they are two different pictures — 320 × 200 and
/// 640 × 200 — and their emulated pixel is not the same shape on the host's screen (ADR 0017 §3.4's
/// 2026-12-10 amendment: 2Z × 2Z for low, Z × 2Z for medium, Z × Z for mono). A reader that needs the
/// pointer's scale therefore cannot read <see cref="Video.Raster"/>, which collapses the two.
/// </summary>
public enum VideoMode
{
    /// <summary>`00` — 320 × 200 in 16 colours; every emulated pixel is 2 × 2 emulated pixels of the host's.</summary>
    Low,

    /// <summary>`01` — 640 × 200 in 4 colours; its own 0.46 : 1 cell, so Z × 2Z.</summary>
    Medium,

    /// <summary>`10` — the SM124's 640 × 400, Z × Z.</summary>
    Mono
}

/// <summary>
/// The Video chip (design/video.md, ADR 0012): the shifter, the palette, the pixel counter and — the
/// reason it is a real chip and not a stub — the two committed screens it writes a chunk at a time.
///
/// Its work is driven by the System Control Unit's group delivery (four words a group, every mode),
/// by the window's edges and by the beam: one wake per line row lays that row's border in the colour 0
/// in force, and each group delivery fills the shift path — the reload paints the mode's own pixels,
/// sixteen in low res, thirty-two in medium, sixty-four in mono. It takes no
/// <c>nextDeadline</c>: every iteration is ended by a subscription or by the line's own date, which is
/// exactly the shape ADR 0008 §5 asks for.
/// </summary>
public sealed class Video : Chip
{
    /// <summary>The PAL colour raster, borders included: 840 × 284, 16-bit 0RGB.</summary>
    public const int ColourColumns = 840;
    public const int ColourRows = 284;

    /// <summary>
    /// The SM124's raster: **736 × 501** — the picture's 640 × 400 at column 16, row 66, and the border
    /// the Shifter emits outside its window. The width is `*BLANK`'s window in high res, in ticks at
    /// one pixel each: **asserted at clock 184** (`research/gst-shifter-implementation.md` §4.2, the
    /// community GLUE model) and **released at clock 0, which is declared, not read** — the study
    /// leaves the mono release unstated, and any value inside clocks 0–3 gives the same picture a wider
    /// window than `DE`, which is the only thing the edge can be. 184 clocks × 4 = 736 ticks.
    /// </summary>
    public const int MonoColumns = 736;
    public const int MonoRows = 501;

    /// <summary>The picture inside that raster: 640 × 400, at the display window — column 16 (`DE` at clock 4), row 66.</summary>
    public const int MonoPictureColumns = 640;
    public const int MonoPictureRows = 400;
    public const int MonoPictureColumn = 16;
    public const int MonoPictureRow = 66;

    /// <summary>
    /// The SM124's two pixel values: paper white and black, 0RGB, palette bypassed. The tube has no
    /// other colour to show, and the inverse latch swaps these two — never a palette entry.
    /// </summary>
    public const ushort MonoWhite = 0x0FFF;
    public const ushort MonoBlack = 0x0000;

    /// <summary>
    /// The SM124 raster's frame: 501 lines of 896 ticks = 448 896, its own constant and not the
    /// machine frame's 641 024 (`design/video.md` §10.4; #184 owns the sound block's raster).
    /// </summary>
    public const long MonoFrameTicks = 448_896;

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

    /// <summary>
    /// A group's span in the colour buffer: 32 columns at the 16 MHz reference — sixteen low-res
    /// pixels at two columns each, or thirty-two medium pixels at one. Mode-independent on purpose:
    /// the group is four words whatever the mode, and the buffer's geometry is the raster's.
    /// </summary>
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

    /// <summary>
    /// The SM124's committed picture: 736 × 501 of black and white, copied at the last group of the
    /// last active mono line. Its own buffer, because the two rasters complete on 448 896 and 641 024
    /// ticks and a shared buffer would need a relabelled size — the fabrication `Frame` exists to
    /// prevent (`design/video.md` §5, §10.4).
    /// </summary>
    readonly ushort[] _monoFrame = new ushort[MonoColumns * MonoRows];

    /// <summary>The committed picture's first machine tick — −1 before the first picture completes.</summary>
    long _frameStamp = -1;

    /// <summary>The committed SM124 picture's first tick on its own 448 896-tick grid; −1 until the first.</summary>
    long _monoStamp = -1;

    /// <summary>The sixteen latches, in the part's own order — `0 3 2 1` for the weights `1 8 4 2`.</summary>
    readonly ushort[] _palette = new ushort[16];

    // ---- the palette's own journal (design/video.md §3's correction of 2026-12-06) ----------------
    // The part emits a pixel every four ticks and samples the sixteen latches *at each one*: a colour
    // store applies "from the next emitted pixel" (§4's table). The paint of a chunk therefore needs
    // the palette as it stood at each of its sixteen pixel instants, and those instants are in the
    // future when the group is delivered — so the chip journals its own writes, oldest first, and the
    // paint replays the entries that fall inside the chunk it is painting one delivery later.

    /// <summary>
    /// A line's palette places: `DisplayTicks` ÷ `CycleTicks` = 80 bus cycles, and the references' own
    /// bound is the line's 128 cycles (`hatari/src/spec512.c:12-18`: *"we have just 512/4=128 places
    /// where palette writes can take place"*). An entry is one write; a line with more places than this
    /// drops its oldest entry and counts it (`PaletteWritesDropped`).
    /// </summary>
    const int PaletteJournalCapacity = 128;

    readonly long[] _journalInstant = new long[PaletteJournalCapacity];
    readonly byte[] _journalIndex = new byte[PaletteJournalCapacity];
    readonly ushort[] _journalValue = new ushort[PaletteJournalCapacity];

    /// <summary>The journal's next append, as a monotone count — the ring indexes it modulo capacity.</summary>
    long _journalHead;

    /// <summary>The first entry the paint has not consumed; everything older is already in `_painted`.</summary>
    long _journalCursor;

    /// <summary>
    /// The sixteen words as of the last pixel painted — the palette a chunk starts from. Seeded from the
    /// latches when `DE` opens on a row, so a write in the left border is that row's (its first pixel is
    /// the first emitted pixel after it) without a special case.
    /// </summary>
    readonly ushort[] _painted = new ushort[16];

    // ---- the chunk held one delivery back ---------------------------------------------- 
    long _pendingInstant = -1;
    int _pendingLine = -1;
    int _pendingColumn;
    bool _pendingHeld;

    /// <summary>
    /// `$FF8260` … `$FF8265`, byte indexed (<c>offset &amp; 0x3F</c>). Six registers: the bound covers
    /// the two fine-scroll registers, whose stores used to fall off the end of a 0x24 array.
    /// </summary>
    readonly byte[] _shifter = new byte[0x26];

    /// <summary>
    /// The effective HSCROLL latch, 0–15, shared by `$FF8264` and `$FF8265` (#389). A write to
    /// either address stores `value &amp; 0x0F` here (Hatari `HWScrollCount`, video.c:5870-5950;
    /// Steem `shifter_hscroll`, shifter.cpp:465-485); `$FF8264` keeps its own raw byte cell for
    /// readback while `$FF8265` reads this effective value. There is no reset pin on the Shifter,
    /// so only power-on initialises it to zero.
    /// </summary>
    byte _hscroll;

    // ---- the shifter's own state (research/gst-shifter-implementation.md §3.3–§3.4) --------------
    // A group is a property of the buffer's depth, not of the display mode: the System Control Unit
    // delivers one word per display window, every fourth word the buffer is copied into the shift
    // path, and the mode decides only how many pixels those four words buy — and how the same 64-bit
    // transfer is wired. So the state below is the part's, and the mode's numbers are read off it
    // (`PixelsPerGroup`, `PixelTicks`) rather than the other way round.

    /// <summary>
    /// The sixteen-cell × four-row word buffer — the study's <b>IR</b>: each `LOAD` pushes one word in
    /// at the top and discards the oldest, so after a group it holds that group's four words, oldest
    /// at 0 (§3.3).
    /// </summary>
    readonly ushort[] _ir = new ushort[4];

    /// <summary>
    /// The four-stage `LOAD` shift register: a `1` enters on each load, so four loads fill it — the
    /// reload's first condition (§3.4).
    /// </summary>
    int _loadStages;

    /// <summary>
    /// Pixel clocks since the last reload, saturating at the counter's wrap of sixteen — the reload's
    /// second condition: "four loads **and** sixteen pixel clocks" (§3.4). A delivered group spans
    /// 16, 32 or 64 clocks, so the counter has always wrapped by the time the fourth word lands, and
    /// that is exactly why the same four words buy 16, 32 or 64 pixels. It is free-running at
    /// power-on, hence the initial sixteen rather than zero.
    /// </summary>
    int _pixelsSinceReload = 16;

    /// <summary>
    /// The shift path — the study's <b>RR</b>: the four rows the last reload transferred, held until
    /// the chunk's pixels are painted (the paint runs one delivery late, <see cref="FlushGroup"/>).
    /// </summary>
    readonly ushort[] _rr = new ushort[4];

    /// <summary>The mode the held chunk was delivered in — its law is the one that was in force.</summary>
    VideoMode _pendingMode = VideoMode.Low;

    long _groupSeq = long.MinValue;

    int _row = -1;
    int _monoRow = -1;

    // ---- reported, never gated -----------------------------------------------------------
    public long ChunkWrites { get; private set; }
    public long GroupWrites { get; private set; }

    /// <summary>Palette writes the paint replayed from the journal — 0 on a tree that samples per chunk.</summary>
    public long PaletteWritesReplayed { get; private set; }

    /// <summary>Palette writes a line could not hold: more than its 128 places before the paint consumed them.</summary>
    public long PaletteWritesDropped { get; private set; }

    /// <summary>Display lines whose window delivered its last group — 200 a colour frame, 400 a mono one.</summary>
    public long LineCompletions { get; private set; }

    /// <summary>Pictures the colour raster has completed.</summary>
    public long ColourFrameCompletions { get; private set; }

    /// <summary>Pictures the SM124 raster has completed — its own count, on its own 448 896-tick grid.</summary>
    public long MonoFrameCompletions { get; private set; }

    /// <summary>
    /// Pictures completed on the raster the Shifter is driving right now: the colour count in low and
    /// medium res, the SM124's in high res. Same rule as <see cref="Frame"/> — a count belongs to the
    /// buffer it counts.
    /// </summary>
    public long FrameCompletions => Raster == VideoRaster.Mono ? MonoFrameCompletions : ColourFrameCompletions;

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
    /// 736 × 501 raster), and low (`00`) and medium (`01`) both go to the 840 × 284 colour raster. The mode
    /// **selects** which buffer a chunk lands in (`design/video.md` §5): a group is painted into
    /// `_colour` or `_mono` by this value, never relabelled from one to the other.
    /// <para>
    /// **Read at <see cref="ModeRegister"/>, not at 0**: the System Control Unit's decode hands this
    /// part the byte's offset inside the `$FF8000` window, so `$FF8260` is byte `$20` of the block —
    /// reading `_shifter[0]` there made the mode unreachable from the bus, and a mono boot's TOS write
    /// left the machine on the colour raster (#180's check found it).
    /// </para>
    /// </summary>
    public VideoRaster Raster => (_shifter[ModeRegister] & 0x03) == 0x02 ? VideoRaster.Mono : VideoRaster.Colour;

    /// <summary>
    /// The mode `$FF8260`'s low bits name, as three values rather than the raster's two: `00` low, `01`
    /// medium, `10` high res. `11` is <b>not a mode the machine defines</b> — the chip's own latch holds
    /// any byte, and the raster already answers colour for it — so it is read as low, the picture the
    /// raster would paint.
    /// <para>
    /// The host's reader is <c>MachineHost.Mode</c>: the pointer's scale needs this bit and cannot take it
    /// from <see cref="Raster"/> (ADR 0017 §3.4's amendment). It is read live, at the register, for the
    /// same reason the raster is: the guest may write `$FF8260` at any VBL.
    /// </para>
    /// </summary>
    public VideoMode Mode => (_shifter[ModeRegister] & 0x03) switch
    {
        0x01 => VideoMode.Medium,
        0x02 => VideoMode.Mono,
        _ => VideoMode.Low
    };

    /// <summary>
    /// `$FF8260`'s place in the Shifter's register block: the offset the decode passes
    /// (`address − $FF8000`), and the only byte the mode is held in. A test that writes the mode
    /// directly writes here, so it cannot pass on a latch the bus never reaches.
    /// </summary>
    public const int ModeRegister = 0x20;

    /// <summary>
    /// The last **completed** picture of the raster the Shifter is driving: 840 × 284 colour words in
    /// low and medium res, 736 × 501 black-and-white words in high res. This is the screen half of
    /// the Emulator's frame snapshot (ADR 0018 §1); <see cref="ColourScreen"/>/<see cref="MonoScreen"/>
    /// stay the instruments for what the beam has painted so far, which is what <c>check-video</c>
    /// reads. Each raster keeps its own buffer and its own stamp: a mono picture is 736 × 501 of a
    /// 448 896-tick raster and is never the colour picture at another size (`design/video.md` §10.4).
    /// </summary>
    public ReadOnlySpan<ushort> Frame => Raster == VideoRaster.Mono ? _monoFrame : _frame;

    /// <summary>
    /// The committed picture's first machine tick, on its raster's own grid: 641 024 in colour,
    /// 448 896 in high res; −1 until the first picture of that raster completes.
    /// </summary>
    public long FrameFirstTick => Raster == VideoRaster.Mono ? _monoStamp : _frameStamp;

    /// <summary>The SM124's raster in flight, 736 × 501 — the beam's buffer, one pixel a bit, border included.</summary>
    public ReadOnlySpan<ushort> MonoScreen => _mono;

    /// <summary>
    /// `$FF8265 ≠ 0`: the shifter asks the controller for the group in advance — four `LOAD`s issued
    /// before `DE` opens, one extra group a line (design/video.md §6; the study's `PRELOAD`,
    /// research/gst-shifter-implementation.md §4.2). The count is the System Control Unit's, so this is
    /// the bit it reads when it schedules — the same no-wire path `$FF8260`'s direction takes.
    /// #389: the prefetch flag follows the last `$FF8265` write; a `$FF8264` write updates the
    /// shared HSCROLL value but does not clear it.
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
    public int PixelPhase => Prefetch ? 0 : _hscroll & 0x0F;

    /// <summary>The fine-scroll offset the part holds, 0–15 px (#389: the shared HSCROLL latch written by either `$FF8264` or `$FF8265`).</summary>
    public int PixelOffset => _hscroll & 0x0F;

    // ---- the mode's law, read off the part's own structure (study §3.3–§3.5) ---------------------

    /// <summary>
    /// The clock mux's ladder (§3.5): the pixel clock is the only thing in the machine that changes
    /// rate with the display mode — 8, 16 or 32 MHz, which is 4, 2 or 1 master ticks a pixel.
    /// </summary>
    static int PixelTicks(VideoMode mode) => mode switch
    {
        VideoMode.Medium => 2,
        VideoMode.Mono => 1,
        _ => 4
    };

    /// <summary>
    /// How the mode wires the same four-word transfer into chains (§3.3): four independent 16-bit
    /// shifts in low res (a 4-bit index), two 32-bit ones in medium (2 bits), one 64-bit one in mono
    /// (1 bit). "The bits that no longer line up are masked away by the palette stage" — the index
    /// width *is* that mask: a chain per plane, so medium reads words 0–1 and then 2–3, not four
    /// planes at once.
    /// </summary>
    static int Chains(VideoMode mode) => mode switch
    {
        VideoMode.Medium => 2,
        VideoMode.Mono => 1,
        _ => 4
    };

    /// <summary>
    /// The pixels those four words buy: sixteen per chain-word, and the four words are shared out
    /// between the chains — 16 in low res, 32 in medium, 64 in mono (§4.1's table).
    /// </summary>
    static int PixelsPerGroup(VideoMode mode) => 16 * (4 / Chains(mode));

    /// <summary>
    /// One `LOAD`: the word enters the buffer at the top, the oldest falls out (§3.3), and a `1` walks
    /// into the load register (§3.4).
    /// </summary>
    void Load(ushort word)
    {
        _ir[0] = _ir[1];
        _ir[1] = _ir[2];
        _ir[2] = _ir[3];
        _ir[3] = word;

        _loadStages = ((_loadStages << 1) | 1) & 0x0F;
    }

    /// <summary>Four loads **and** sixteen pixel clocks: both of the reload control's conditions (§3.4).</summary>
    bool ReloadDue => _loadStages == 0x0F && _pixelsSinceReload >= 16;

    /// <summary>
    /// The reload: the four buffered words are transferred into the shift path — always four words,
    /// 64 bits, whatever the mode (§3.3: "always after every 4 LOAD pulses, regardless of the
    /// resolution") — and the load register and the counter start again.
    /// </summary>
    void Reload()
    {
        Array.Copy(_ir, _rr, 4);
        _loadStages = 0;
        _pixelsSinceReload = 0;
    }

    /// <summary>
    /// The Shifter has **no reset pin** (<c>research/gst-shifter-implementation.md</c> §8: its only reset
    /// condition is <c>LOAD</c> and <c>CS</c> asserted together), so the board's <c>/RESET</c> never
    /// reaches this package and <c>$FF8260</c> keeps what the guest wrote — see the System Control Unit's
    /// <c>ClearSyncSelect</c> for the register the edge does clear, and
    /// <c>design/emulator-limitations.md</c> §5.1 for the row.
    /// </summary>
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
    /// One group delivery. The chunk it *describes* is painted one delivery later: its pixels are
    /// emitted at the mode's own clock from this instant (four ticks a pixel in low res, two in
    /// medium), so at this instant their palette is still in the future (`design/video.md` §3's
    /// correction of 2026-12-06). Holding the chunk one delivery back is what makes each pixel's own
    /// colour readable; the committed picture is exact either way, and the only observer of the ~2 µs
    /// lag is a host reading the live raster mid-frame.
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
        if (Raster == VideoRaster.Mono)
        {
            FlushGroup();   // a chunk held from a colour line is painted before the raster changes
            PaintMonoGroup(instant, groupSeq);
            return;
        }

        int line = _machine.SystemControlUnitLineAt(instant);
        if (line >= ColourRows)
        {
            return;
        }

        if (line != _row)
        {
            FlushGroup();      // the row that ends carries its last chunk before its palette is replaced
            _row = line;
            RowStart(line);
            BeginPalette();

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
                ColourFrameCompletions++;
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

        // the chunk the previous delivery held: its sixteen pixel instants have all passed now
        FlushGroup();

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
            Load(md[first + word].Value);
        }

        // four loads and sixteen pixel clocks: the reload. Its absence is a group that did not become
        // pixels — the words stay in the buffer and the shift path keeps running out (§3.4). Under the
        // System Control Unit's cadence this cannot happen (a group spans 16, 32 or 64 clocks); it is
        // modelled because the AND is what decides, not a constant.
        if (!ReloadDue)
        {
            if (lastOfPicture)
            {
                CommitPicture(instant);
            }

            return;
        }

        Reload();

        _pendingInstant = instant;
        _pendingLine = line;
        _pendingColumn = LeftBorderColumns + (group * GroupColumns);
        _pendingMode = Mode;
        _pendingHeld = true;

        if (lastOfPicture)
        {
            FlushGroup();      // the picture's last chunk is painted before the picture is whole
            CommitPicture(instant);
        }
    }

    /// <summary>
    /// Paints the chunk the last delivery held: the pixels of one reload, emitted at the mode's own
    /// clock, each taking the palette word its own instant finds. The index is the four plane bits,
    /// narrowed to as many as the mode has chains — four in low res, two in medium — which is the
    /// palette stage's own mask over the four shift rows (study §3.3, §4.3).
    /// The journal is replayed as a cursor, so a chunk with no write in it — the whole of a GEM
    /// desktop, and every line of it — costs one comparison and then the loop the per-chunk paint
    /// always ran.
    /// </summary>
    void FlushGroup()
    {
        if (!_pendingHeld)
        {
            return;
        }

        _pendingHeld = false;

        // the mode the chunk was delivered in: the law is the one that was in force, not whatever the
        // guest may have written since
        VideoMode mode = _pendingMode;
        int chains = Chains(mode);
        int pixels = PixelsPerGroup(mode);
        int pixelTicks = PixelTicks(mode);
        int columnStep = GroupColumns / pixels;   // two columns a pixel in low res, one in medium

        int at = (_pendingLine * ColourColumns) + _pendingColumn;
        ushort[] rows = _rr;
        ushort[] painted = _painted;
        long held = _pendingInstant;
        bool replay = _journalCursor != _journalHead;

        // One law, walked a chain-word at a time: the group's pixels are `4 / chains` halves of
        // sixteen, each half read out of the four rows at one bit position. The rows are hoisted out
        // of the pixel loop and the wrap keeps every read inside them; `index` is the palette stage's
        // own narrowing (study §3.3 — "the bits that no longer line up are masked away"), so a medium
        // half never lets the second plane-pair's rows contribute to its index.
        int halves = 4 / chains;
        int index = chains == 4 ? 0x0F : 0x03;

        for (int half = 0; half < halves; half++)
        {
            int word = half * chains;

            ushort w0 = rows[word];
            ushort w1 = rows[(word + 1) & 3];
            ushort w2 = rows[(word + 2) & 3];
            ushort w3 = rows[(word + 3) & 3];

            int pixel = half * 16;
            int column = at + (pixel * columnStep);

            for (int bit = 15; bit >= 0; bit--, pixel++, column += columnStep)
            {
                if (replay)
                {
                    // every write whose instant is at or before this pixel's has applied to it — the
                    // value "applies from the next emitted pixel" (§4's table), so a write that lands
                    // exactly on a pixel instant is that pixel's
                    long pixelInstant = held + (pixel * pixelTicks);
                    while (_journalCursor < _journalHead)
                    {
                        int slot = (int)(_journalCursor % PaletteJournalCapacity);
                        if (_journalInstant[slot] > pixelInstant)
                        {
                            break;
                        }

                        painted[_journalIndex[slot]] = _journalValue[slot];
                        _journalCursor++;
                        PaletteWritesReplayed++;
                    }
                }

                int colour = (((w0 >> bit) & 1)
                              | (((w1 >> bit) & 1) << 1)
                              | (((w2 >> bit) & 1) << 2)
                              | (((w3 >> bit) & 1) << 3)) & index;

                ushort rgb = Rotate(painted[colour]);
                _colour[column] = rgb;

                if (columnStep == 2)
                {
                    _colour[column + 1] = rgb;   // a low-res pixel is two columns at the reference
                }
            }
        }

        // the pixel counter ran the chunk's clocks; saturating at its wrap of sixteen is what the
        // reload's second condition reads
        _pixelsSinceReload = Math.Min(16, _pixelsSinceReload + pixels);

        ChunkWrites++;
        GroupWrites++;
    }

    /// <summary>
    /// The palette a row's first pixel finds: the latches as they stand when the row's first group is
    /// delivered — which is every write before its first pixel instant, the left border included. Older
    /// journal entries are already reflected there, so the cursor drops them; newer ones stay for the
    /// paint to replay, group by group.
    /// </summary>
    void BeginPalette()
    {
        Array.Copy(_palette, _painted, 16);
        _journalCursor = _journalHead;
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

    /// <summary>
    /// One group in high res: the four words the System Control Unit fetched are **one 64-bit shift**,
    /// so a group is sixty-four pixels, one bit each, most significant bit first — word 0 carries
    /// pixels 0–15 and word 3 the last sixteen (`research/gst-shifter-implementation.md` §3.3, §4.1:
    /// the IR→RR transfer is always four words, whatever the resolution).
    /// <para>
    /// **The buffer is the raster, not the picture**: 736 × 501, the 640 × 400 picture at column 16
    /// and row 66, and the border `*BLANK` frames it with — the region outside the display window,
    /// painted colour 0's mono value, on every row, at each row's first group. So a program that
    /// narrows `DE` shows the border where the beam is not painting, instead of leaving last frame's
    /// pixels standing. The palette is bypassed: a pixel is white or black, **colour 0's bit 0 selects
    /// inverse video for those pixels**, and the border stays black — the same latch `RegisterPalette(0, …)`
    /// holds (study §6 item 9), not a palette lookup, plus Atari's sentence that the mono border is
    /// always black.
    /// </para>
    /// <para>
    /// The geometry is the System Control Unit's own (<see cref="SystemControlUnit.RasterNow"/>): the
    /// line's 896 ticks, the window's `DE` at clock 4, the ten groups of 64. One source for both chips
    /// is what stops a second copy of those numbers drifting from the counter that schedules the
    /// deliveries.
    /// </para>
    /// </summary>
    void PaintMonoGroup(long instant, long groupSeq)
    {
        SystemControlUnit.Raster geometry = _machine.SystemControlUnit.RasterNow;
        (int line, long lineStart) = _machine.SystemControlUnit.LineNow;
        int pictureRow = line - geometry.FirstActive;
        if (pictureRow < 0 || pictureRow >= MonoPictureRows)
        {
            // a blanking line: the two border bands are filled once a frame, at the window's first row
            return;
        }

        int group = (int)((instant - lineStart - geometry.DeAssert) / geometry.GroupTicks);
        if (group < 0 || group >= geometry.Groups)
        {
            return;   // a prefetch's extra group closes the window; the window carries ten
        }

        int pixels = MonoPictureColumns / geometry.Groups;   // sixty-four, one bit a pixel
        int row = MonoPictureRow + pictureRow;
        bool lastOfPicture = line == geometry.FirstActive + geometry.Active - 1
                             && group == geometry.Groups - 1;

        if (group == geometry.Groups - 1)
        {
            LineCompletions++;

            if (lastOfPicture)
            {
                MonoFrameCompletions++;
            }
        }

        // the row's own anchor, at the group that opens it, carrying the row inside the display as
        // its payload — the colour path's instrument, on the mono raster's rows
        if (group == 0 && pictureRow != _monoRow)
        {
            _monoRow = pictureRow;
            MonoRowStart(row);

            if (pictureRow == 0)
            {
                MonoBorderBands();
            }

            Anchor(Channels.Slot(0, "pixel counter"), (ushort)pictureRow);
            LineAnchors++;
        }

        // the group's four words, anchored to the group record's sequence and not to its instant:
        // `MD` is the data bus and a CPU read in the same 500 ns would otherwise be taken for a fetch
        // word (the colour path's own trap, `ValueLog.IndexBefore(groupSeq)`).
        ValueLog md = _mdLog;
        int last = md.IndexBefore(groupSeq);
        int first = last - 3;
        if (first < 0)
        {
            if (lastOfPicture)
            {
                CommitMonoPicture();
            }

            return;
        }

        for (int word = 0; word < 4; word++)
        {
            Load(md[first + word].Value);
        }

        if (!ReloadDue)
        {
            if (lastOfPicture)
            {
                CommitMonoPicture();
            }

            return;
        }

        Reload();

        // one 64-bit chain in high res: word `pixel / 16`, bit 15 − (pixel % 16), and the index is
        // its single low bit — the palette stage's mask over the four rows (study §3.3, §4.3)
        bool inverse = (_palette[0] & 1) != 0;
        int column = MonoPictureColumn + (group * pixels);
        ushort[] rows = _rr;

        for (int pixel = 0; pixel < pixels; pixel++)
        {
            int bit = 15 - (pixel & 15);
            bool on = ((rows[pixel >> 4] >> bit) & 1) != 0;
            _mono[(row * MonoColumns) + column + pixel] = (on ^ inverse) ? MonoWhite : MonoBlack;
        }

        _pixelsSinceReload = Math.Min(16, _pixelsSinceReload + pixels);

        ChunkWrites++;
        GroupWrites++;

        if (lastOfPicture)
        {
            CommitMonoPicture();
        }
    }

    /// <summary>
    /// The border's pixel: **always black**, whatever the palette holds. Atari's *Engineering Hardware
    /// Specification*: "Palette color 0 is also used to assign a border color while in a multi-plane
    /// mode. **In monochrome mode the border color is always black.**" — so colour 0's bit 0 inverts the
    /// fetched pixels and nothing else, which is why a TOS screen is white with black text and a black
    /// surround while `$FF8240` reads `$0FFF` (`design/video.md` §5).
    /// </summary>
    const ushort MonoBorder = MonoBlack;

    /// <summary>
    /// One display row's two border stretches — the 16 ticks before `DE` and the 80 after the picture
    /// (`*BLANK` asserted at clock 184). Both as span fills: a scalar loop over the raster's frame is a
    /// measurable share of the frame budget.
    /// </summary>
    void MonoRowStart(int row)
    {
        const ushort border = MonoBorder;
        int at = row * MonoColumns;
        _mono.AsSpan(at, MonoPictureColumn).Fill(border);
        _mono.AsSpan(at + MonoPictureColumn + MonoPictureColumns,
                    MonoColumns - MonoPictureColumn - MonoPictureColumns).Fill(border);
    }

    /// <summary>
    /// The blanking above and below the window: rows 0–65 and 466–500 of the raster, where the beam is
    /// in vertical blanking and the tube shows its border. Filled at the window's first row, the way the
    /// colour path fills its 39 + 45 rows (`design/video.md` §5).
    /// </summary>
    void MonoBorderBands()
    {
        const ushort border = MonoBorder;
        _mono.AsSpan(0, MonoPictureRow * MonoColumns).Fill(border);
        _mono.AsSpan((MonoPictureRow + MonoPictureRows) * MonoColumns,
                     (MonoRows - MonoPictureRow - MonoPictureRows) * MonoColumns).Fill(border);
    }

    /// <summary>
    /// The SM124's picture turns over at its own raster's end: 400 rows painted, copied whole to
    /// <see cref="Frame"/>, stamped with the tick the frame in flight began at — the counter's own
    /// origin, which is a multiple of 448 896 on a machine that boots mono and the first VBL's line 0
    /// on one whose TOS wrote `$FF8260` mid-run (`SystemControlUnit.FrameStart`).
    /// </summary>
    void CommitMonoPicture()
    {
        _mono.AsSpan().CopyTo(_monoFrame);
        _monoStamp = _machine.SystemControlUnit.FrameStart;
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
    /// The palette latches: sixteen words, stored in the part's own order and answered back masked
    /// to the 12 bits the 1040STE defines (#350 decision 5; the rotation into RGB happens at the
    /// pixel, <see cref="Rotate"/>, never here). The SCU duplicates a byte write into both halves
    /// before this call (`$07` -> `$0707`), which is the System Control Unit's size-and-lane fact,
    /// not this chip's; the mask is applied after that duplication. Hatari masks STE writes/reads to
    /// `$FFF`; no die-level probe exists and ST's 9-bit view is not modelled.
    ///
    /// <para>
    /// <paramref name="instant"/> is the write's own bus cycle — the System Control Unit performs the
    /// cycle, so it knows when the latch would load and hands it over, exactly as it does for the MFP's
    /// counters and the keyboard's registers. The write is journalled at that instant, because the chip
    /// samples the latches at each emitted pixel and the paint is one delivery behind the group it
    /// paints (<see cref="FlushGroup"/>). A read changes no colour and is not journalled.
    /// </para>
    /// </summary>
    public ushort RegisterPalette(long instant, int index, ushort value, bool isWrite)
    {
        if (index < 0 || index >= 16)
        {
            return 0;
        }

        if (isWrite)
        {
            // #350 decision 5 (2026-12-15): the 1040STE palette is 12 bits (R 11–8, G 7–4, B 3–0),
            // so storage, the journal and the read-back are masked to `$0FFF`; the SCU duplicates
            // a byte into both halves before this call (`$07` -> `$0707`, still in range). Both
            // oracles mask STE palette writes (`hatari/src/video.c:5402–5426`, `$FFF`; ST `$777`),
            // and the paint already consumed only 12 bits. No die-level probe has been made; the
            // mask is the ruled STE law (a `$FFFF` write reads back `$0FFF`, not `$FFFF` — the STe
            // detection probe's expected answer). ST's 9-bit `$777` view is not modelled.
            value = (ushort)(value & 0x0FFF);
            _palette[index] = value;
            JournalPalette(instant, index, value);
            Anchor(Channels.Slot(1, "palette"), value);
        }

        return (ushort)(_palette[index] & 0x0FFF);
    }

    /// <summary>
    /// Appends one palette write to the line's journal. The array is a ring over the ship's own count of
    /// a line's places; a line that carries more writes than it has places loses its **oldest unconsumed**
    /// one and says so in <see cref="PaletteWritesDropped"/> — a paint that quietly dropped a colour
    /// would read as a rendering difference, which is the one thing this journal exists to make visible.
    /// </summary>
    void JournalPalette(long instant, int index, ushort value)
    {
        if (_journalHead - _journalCursor >= PaletteJournalCapacity)
        {
            _journalCursor++;
            PaletteWritesDropped++;
        }

        int slot = (int)(_journalHead % PaletteJournalCapacity);
        _journalInstant[slot] = instant;
        _journalIndex[slot] = (byte)index;
        _journalValue[slot] = value;
        _journalHead++;
    }

    /// <summary>
    /// The Shifter's own registers. <c>$FF8260</c>/<c>$FF8261</c> are the mode and the plane mode;
    /// <c>$FF8264</c> and <c>$FF8265</c> hold the shared HSCROLL offset (0–15) and the prefetch
    /// flag. #389: a write to either scroll address stores <c>value &amp; 0x0F</c> in the shared
    /// latch; <c>$FF8264</c>'s own byte cell reads back raw while <c>$FF8265</c> reads the
    /// effective masked value (Hatari's cell/effective split). #350 decision 4: the mode pair
    /// keeps the full latched byte but its read-back is masked to bits 0–1 (see below).
    /// </summary>
    public ushort RegisterShifter(int offset, ushort value, bool isWrite)
    {
        int index = offset & 0x3F;
        if (index < 0 || index >= _shifter.Length)
        {
            return 0;
        }

        // #387 — $FF8262/$FF8263 are STE void-zero locations (no Shifter latch, no state):
        // read $00, ignore stores. The SCU decode intercepts them too; this keeps the chip's own
        // contract consistent for a direct caller.
        if (index is 0x22 or 0x23)
        {
            return 0;
        }

        if (isWrite)
        {
            _shifter[index] = (byte)(value & 0xFF);

            // #389 — both $FF8264 and $FF8265 write the one shared HSCROLL value, masked to the
            // low four bits. $FF8265's stored byte keeps the raw value so the prefetch flag still
            // follows the last $FF8265 write; a $FF8264 write does not clear it.
            if (index is 0x24 or 0x25)
            {
                _hscroll = (byte)(value & 0x0F);
            }

            Anchor(Channels.Slot(2, "shifter"), (ushort)((index << 8) | (value & 0xFF)));
            return _shifter[index];
        }

        // #389 — $FF8265 reads the effective shared HSCROLL value (masked to $0F); $FF8264 keeps
        // its raw byte cell (Hatari Video_HorScroll_Read_8265 / Read_8264, video.c:5842-5848).
        if (index == 0x25)
        {
            return (ushort)(_hscroll & 0x0F);
        }

        // #350 decision 4 (2026-12-15): $FF8260 (GLUE timing mode, index 0x20) and $FF8261
        // (Shifter plane mode, 0x21) store the whole written byte, but a read-back answers only
        // bits 0–1: Hatari STE `Video_Res_ReadByte` masks `$FF8260/61` with 0x03
        // (`hatari/src/video.c:5310–5327`); only the low two bits select Raster/Mode here too.
        // Mode value 3 remains declared approximate (design/video.md §4).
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
