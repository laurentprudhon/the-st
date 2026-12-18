#if DEBUG
// ============================================================================================
// check-video — #130: the Shifter's five open behaviours and the register bound, through the bus.
//
// **Why a 68000 program and not a direct call.** Every row here is a claim about the *decode* as
// much as about the part: `$FF8240`'s byte lane, `$FF8264`/`$FF8265` reaching a register at all, the
// group count the System Control Unit schedules. A bench that called `Video.RegisterPalette` with
// the index it meant to test would skip the System Control Unit's size-and-lane decode — the two
// places this ticket's defects lived (a byte write stored in one lane; a store falling off the end
// of a 0x24 array). So the bench pokes a small program into RAM, hands the CPU the reset vectors
// through the ROM, and reads the chips' committed state afterwards (`CheckDisk`'s shape).
//
// **Nothing in the gate could see a pixel before this check** (`grep -rn 'ColourScreen' tools/` was
// empty): G5 counts groups, G6 reads the boot's symbols, and M1 is the owner's eyes. The screen is
// the chip's state, so the rows below assert it directly.
//
// The expectations are the design's, never the implementation's:
//
//   $0707 after `move.b #7,$FF8240`      the 68000 puts the byte on both halves of the bus and the
//                                        palette latch takes the word (design/video.md §4, S2)
//   $0E0E for a stored $0707             the register nibble is `0 3 2 1` for the weights `1 8 4 2`,
//                                        rotated into RGB at the pixel (§4; study §3.6: `$0777` is
//                                        14/15 red, `$0F00` is full)
//   284 rows of palette colour 0         the border is written, not cleared, on every visible row
//                                        (§5); the last 29 lines are blanking and are not rows
//   20 groups a line, 4 000 a frame      G5's rate; a non-zero `$FF8265` buys the twenty-first and
//   21 / 4 200 with the prefetch         the frame's 4 200 (§6)
//   16 px of palette 0 at each edge      `$FF8264` alone: the pixel counter's missed edge reloads
//                                        (§3, §6 — "every other 16 pixels background")
//
// Oracle, as a reading and not a run (`hatari/src/ioMemTabSTE.c`, `video.c`): Hatari labels
// `$FF8264` "(no prefetch)" and `$FF8265` the prefetching register, which is design/video.md §6's
// assignment; with `$FF8264` it writes colour 0 into the first 16 pixels and shifts the rest of the
// line right. **One deliberate divergence**: Hatari completes the line's last 16 pixels from the
// end-of-line fetch (the next line's first words); this model writes palette colour 0 there, which
// is the book's "starts sixteen pixels late and ends it sixteen short" row and the study's
// unloaded words at *both* `DE` edges. The shift between the two edges is payload and is not
// modelled, so neither end can be more than the border's colour 0.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class VideoChecks
{
    /// <summary>One machine frame: 313 lines of 2 048 ticks (design/video.md §5, ADR 0001).</summary>
    const long Frame = SystemControlUnit.LinesPerFrame * (long)SystemControlUnit.LineTicks;

    /// <summary>The SM124's raster frame: 501 lines of 896 ticks — its own grid, not the machine's.</summary>
    const long MonoFrame = SystemControlUnit.MonoLines * (long)SystemControlUnit.MonoLineTicks;

    /// <summary>The byte the program writes into colour 0's register, and the word it must read back.</summary>
    const ushort ColourZeroWord = 0x0707;

    /// <summary>
    /// Its pixel: `$0707` puts the byte's nibble in the red and blue fields and leaves green at zero,
    /// and each rotated nibble `7` becomes `E` (14/15) — so the screen holds `$0E0E`, not `$0EE0`.
    /// </summary>
    const ushort ColourZeroPixel = 0x0E0E;

    /// <summary>The base the pattern is seeded at, and the word that makes a pixel colour 1.</summary>
    const uint PatternBase = 0x020000;

    /// <summary>First colour face row showing field line <paramref name="line"/> (313 lines over 758 rows).</summary>
    static int ColourFaceRow(int line) => (int)Math.Ceiling((line * 758.0 / 313.0) - 0.5);

    /// <summary>The field line a colour face row shows (design §6.3: vertical is time in the field).</summary>
    static int ColourLineOfFaceRow(int y) => ((2 * y) + 1) * 313 / (2 * 758);

    static int MonoFaceRow(int line) => (int)Math.Ceiling((line * 555.0 / 501.0) - 0.5);

    static int MonoLineOfFaceRow(int y) => ((2 * y) + 1) * 501 / (2 * 555);

    /// <summary>#408: a mid-line-0 mode switch makes the SM124's first field 450 048 ticks (2 048 + 500 × 896),
    /// so its face stretches that field's lines and the second seal (at 898 944) is the first nominal field —
    /// runs that read the SM124's face go past it.</summary>
    const long MonoSeal = (2 * MonoFrame) + 4_096;

    /// <summary>The instant of the first SM124 seal (the 450 048-tick field).</summary>
    const long FirstMonoSeal = MonoFrame + 2_048;

    /// <summary>Colour 1 is left at the constructor's `$0777`; its pixel is the rotation, `$0EEE`.</summary>
    const ushort WhitePixel = 0x0EEE;

    static int _failures;

    /// <summary>
    /// The SM124's raster (#180): the mode register picks the geometry, and the numbers are Atari's —
    /// the SM124 service manual MT-9 (483-303A) p.9, corroborated by MT-21 (483-351A) p.10: 501 lines
    /// of 224 clocks, 400 active from line 66, 34 blank and the one-line sync interval after it. A
    /// colour machine reads the five figures it always did, so the two rasters are checked side by side
    /// rather than one replacing the other.
    /// </summary>
    static void TheMonoRaster()
    {
        Console.WriteLine();
        Console.WriteLine("The SM124 — $FF8260 = 2 gives 501 lines of 28 µs, 400 of them active from line 66");

        var mono = new TheST.Machine.Machine(TheST.Machine.Monitor.Mono);
        mono.Video.RegisterShifter(Video.ModeRegister, 0x02, true);          // $FF8260 low bits = 10: high res
        mono.SystemControlUnit.TimingLatchWrite(0x02);                       // a bus store to $FF8260 reaches the GSTMCU too

        var colour = new TheST.Machine.Machine();
        colour.Video.RegisterShifter(Video.ModeRegister, 0x00, true);        // low res: the colour raster

        Check(mono.Video.Raster == VideoRaster.Mono && colour.Video.Raster == VideoRaster.Colour,
            "the timing latch the same store wrote picks the raster — 10 is the SM124's 28 µs line",
            $"mono reads {mono.Video.Raster}, colour reads {colour.Video.Raster}");

        Check(SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive + 34 + 1 == SystemControlUnit.MonoLines,
            "66 above, 400 active, 34 below and the one-line sync interval are the 501 lines",
            $"{SystemControlUnit.MonoFirstActive} + {SystemControlUnit.MonoActive} + 34 + 1 = " +
            $"{SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive + 34 + 1} of {SystemControlUnit.MonoLines}");

        Check(SystemControlUnit.MonoLineTicks * 501 == 448_896
              && SystemControlUnit.MonoLineTicks == 224 * 4
              && SystemControlUnit.MonoGroups == 10
              && SystemControlUnit.MonoGroupTicks == 64
              && SystemControlUnit.MonoGroups * SystemControlUnit.MonoGroupTicks == 640,
            "a line is 224 clocks (896 master ticks) and carries ten groups of four words — the window's 640 ticks",
            $"{SystemControlUnit.MonoLineTicks} ticks a line, {SystemControlUnit.MonoGroups} groups of " +
            $"{SystemControlUnit.MonoGroupTicks}; {SystemControlUnit.MonoLineTicks * 501:N0} ticks a frame");

        Check(SystemControlUnit.MonoActive * SystemControlUnit.MonoGroups == 4_000
              && SystemControlUnit.ActiveLines * SystemControlUnit.GroupsPerLine == 4_000,
            "400 mono lines × 10 groups and 200 colour lines × 20 are the same 4 000 deliveries a frame",
            $"{SystemControlUnit.MonoActive * SystemControlUnit.MonoGroups:N0} = " +
            $"{SystemControlUnit.ActiveLines * SystemControlUnit.GroupsPerLine:N0} — the group is the buffer's " +
            "depth, and the resolution only decides how many pixels a word buys");

        Check(SystemControlUnit.MonoLineBytes == 80
              && SystemControlUnit.MonoLineBytes * 8 == Video.MonoPictureColumns
              && SystemControlUnit.MonoGroups * 4 * 2 == SystemControlUnit.MonoLineBytes,
            "a mono line fetches 40 words — the window's 640 pixels at one bit each, 80 bytes from line to line",
            $"{SystemControlUnit.MonoLineBytes} bytes = {Video.MonoPictureColumns} pixels ÷ 8 = " +
            $"{SystemControlUnit.MonoGroups} groups × 4 words × 2 bytes");

        // #408 re-base: the SM124's face is the tube's rectangle — 896 cells a row (1 tick each, the
        // 224-clock line), 555 rows for the 501 lines: the 640 × 400 picture at column 16, rows 73–515
        // (the face rows of field lines 66–465), 39 rows below the last picture row.
        Check(Video.MonoColumns == 224 * 4
              && Video.MonoPictureColumn == SystemControlUnit.MonoDeAssert
              && Video.MonoPictureRow == MonoFaceRow(SystemControlUnit.MonoFirstActive)
              && Video.MonoRows - MonoFaceRow(SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive) == 39,
            "the SM124's face is 896 × 555 — the 640 × 400 picture at column 16, rows 73–515, and the border around it",
            $"{Video.MonoColumns} = 224 clocks × 4; face {Video.MonoColumns} × {Video.MonoRows}; picture ${Video.MonoPictureColumn}…" +
            $"{Video.MonoPictureColumn + Video.MonoPictureColumns - 1} and rows {Video.MonoPictureRow}…" +
            $"{MonoFaceRow(SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive) - 1}, then {Video.MonoRows - MonoFaceRow(SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive)} rows below");

        // #408: the line walk is the raster's own live state — start each counter and run a field
        mono.SystemControlUnit.Launch();
        mono.Engine.Run((SystemControlUnit.MonoLineTicks * 501L) + 10);
        colour.SystemControlUnit.SyncLatchWrite(0x02, 0);
        colour.SystemControlUnit.Launch();
        colour.Engine.Run((2_048L * 313) + 10);

        Check(mono.SystemControlUnit.LineAt(SystemControlUnit.MonoLineTicks - 1) == 0
              && mono.SystemControlUnit.LineAt(SystemControlUnit.MonoLineTicks) == 1
              && mono.SystemControlUnit.LineAt(SystemControlUnit.MonoLineTicks * 501L) == 0,
            "and the counter walks 501 mono lines — the frame closes where the manual's does",
            $"line at {SystemControlUnit.MonoLineTicks - 1} ticks is 0, at {SystemControlUnit.MonoLineTicks} is " +
            $"{mono.SystemControlUnit.LineAt(SystemControlUnit.MonoLineTicks)}, and the 502nd line is " +
            $"{mono.SystemControlUnit.LineAt(SystemControlUnit.MonoLineTicks * 501L)} again");

        Check(colour.SystemControlUnit.LineAt(2_048) == 1
              && colour.SystemControlUnit.LineAt(2_048L * 313) == 0,
            "the colour machine still walks 313 lines of 2 048 ticks — #173's frame, untouched",
            $"line at 2 048 ticks is {colour.SystemControlUnit.LineAt(2_048)}, the 314th line is " +
            $"{colour.SystemControlUnit.LineAt(2_048L * 313)}");
    }

    // =========================================================================================
    // 6. The SM124's picture (#180): one group is four fetched words shifted out as sixty-four
    //    pixels, one bit each, most significant bit first — black or white, palette bypassed, colour
    //    0's bit 0 inverting. The buffer is 640 × 400 and carries the picture only: in monochrome the
    //    border is black by rule, so there is no border row to fill and nothing outside the window.
    // =========================================================================================
    static void TheMonoPaint()
    {
        Console.WriteLine();
        Console.WriteLine("The SM124's picture — a group is 64 pixels, one bit each, black or white, no palette");

        // The four words of every group: word 0 lights pixels 0 and 15 (bit 15 and bit 0), word 1
        // pixel 16, word 2 pixel 47, word 3 pixels 48 and 63. A wrong bit order, a wrong word order or
        // a wrong column loses at least one of them — six witnesses on one row.
        var bench = new Bench(monitor: TheST.Machine.Monitor.Mono)
            .MonoPattern((group, word) => (ushort)(word switch
            {
                0 => 0x8001,   // bit 15 → pixel 0, bit 0 → pixel 15
                1 => 0x8000,   // pixel 16
                2 => 0x0001,   // pixel 47
                _ => 0x8001,   // pixels 48 and 63
            }))
            .MoveB(0x02, 0xFF8260)      // `$FF8260` = 2: high res, the SM124's raster
            .MoveB(0x02, 0xFF8201)      // video base = $020000, where the pattern is
            .MoveB(0x00, 0xFF8203)
            .MoveB(0x00, 0xFF820D)
            .Stop();
        bench.Run(MonoSeal);

        TheST.Machine.Machine machine = bench.Machine;

        Check(MonoAt(machine, 0, 0) == Video.MonoWhite
              && MonoAt(machine, 0, 15) == Video.MonoWhite
              && MonoAt(machine, 0, 16) == Video.MonoWhite
              && MonoAt(machine, 0, 47) == Video.MonoWhite
              && MonoAt(machine, 0, 48) == Video.MonoWhite
              && MonoAt(machine, 0, 63) == Video.MonoWhite
              && MonoAt(machine, 0, 1) == Video.MonoBlack
              && MonoAt(machine, 0, 17) == Video.MonoBlack,
            "one group is four fetched words and sixty-four pixels, most significant bit first",
            $"row 0: pixels 0, 15, 16, 47, 48, 63 read ${Video.MonoWhite:X4}, pixels 1 and 17 ${Video.MonoBlack:X4} " +
            "(stored $8001 $8000 $0001 $8001)");

        int white = 0;
        int wrongColour = 0;

        for (int row = 0; row < Video.MonoPictureRows; row++)
        {
            for (int column = 0; column < Video.MonoPictureColumns; column++)
            {
                ushort pixel = MonoAt(machine, row, column);
                if (pixel == Video.MonoWhite)
                {
                    white++;
                }
                else if (pixel != Video.MonoBlack)
                {
                    wrongColour++;
                }
            }
        }

        // An unpainted row would stay at the buffer's initial black and lose its sixty; a row painted
        // with the wrong stride would lose them too. Sixty a row × 400 is the count that only 400
        // painted rows can produce (the pattern is the same in every group, so each of the ten
        // groups contributes the same six).
        int expectedWhite = Video.MonoPictureRows * SystemControlUnit.MonoGroups * 6;

        Check(white == expectedWhite && wrongColour == 0,
            "all four hundred picture rows are painted: sixty white pixels each, 24 000 in the 640 × 400 window",
            $"{white} white words of {Video.MonoPictureRows * Video.MonoPictureColumns:N0} picture pixels, " +
            $"{wrongColour} of any other colour (10 groups × 6 × {Video.MonoPictureRows} = {expectedWhite:N0}); " +
            "unpainted or mis-strided rows lose theirs");

        // The border: every word of the raster that is not the picture must be colour 0's mono value —
        // black here, because `$FF8240` is the constructor's 0 and the inverse bit is clear. That is
        // 736 × 501 − 640 × 400 = 112 736 words, the vertical blanking's 101 rows and the two
        // horizontal stretches (16 before `DE`, 80 after the picture).
        int borderWords = 0;
        int strayBorder = 0;
        int pictureRows = 0;

        for (int row = 0; row < Video.MonoRows; row++)
        {
            int line = MonoLineOfFaceRow(row);
            bool inPictureRows = line >= SystemControlUnit.MonoFirstActive
                                 && line < SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive;
            if (inPictureRows)
            {
                pictureRows++;
            }

            for (int column = 0; column < Video.MonoColumns; column++)
            {
                bool inPicture = inPictureRows
                                 && column >= Video.MonoPictureColumn
                                 && column < Video.MonoPictureColumn + Video.MonoPictureColumns;
                if (inPicture)
                {
                    continue;
                }

                borderWords++;
                if (MonoRasterAt(machine, row, column) != Video.MonoBlack)
                {
                    strayBorder++;
                }
            }
        }

        int expectedBorder = (Video.MonoColumns * Video.MonoRows) - (Video.MonoPictureColumns * pictureRows);

        Check(borderWords == expectedBorder && strayBorder == 0,
            "the face is 896 × 555 with the picture at column 16, rows 73–515 — and the border is colour 0 on every other cell",
            $"{borderWords:N0} border words ({Video.MonoColumns} × {Video.MonoRows} − 640 × {pictureRows} = {expectedBorder:N0}), " +
            $"{strayBorder} not ${Video.MonoBlack:X4}: the blanking rows and 16 / 240 columns either side of the window");

        // The group's column is arithmetic: 64 columns a group, ten groups a line. Every even group's
        // four words are $FFFF and every odd group's are zero, so a row is ten 64-column runs.
        var runs = new Bench(monitor: TheST.Machine.Monitor.Mono)
            .MonoPattern((group, word) => (ushort)((group & 1) == 0 ? 0xFFFF : 0x0000))
            .MoveB(0x02, 0xFF8260)
            .MoveB(0x02, 0xFF8201)
            .MoveB(0x00, 0xFF8203)
            .MoveB(0x00, 0xFF820D)
            .Stop();
        runs.Run(MonoSeal);

        int wrongRun = -1;

        for (int group = 0; group < SystemControlUnit.MonoGroups && wrongRun < 0; group++)
        {
            ushort expected = (group & 1) == 0 ? Video.MonoWhite : Video.MonoBlack;

            for (int pixel = 0; pixel < 64; pixel++)
            {
                if (MonoAt(runs.Machine, 0, (group * 64) + pixel) != expected)
                {
                    wrongRun = group;
                    break;
                }
            }
        }

        Check(wrongRun < 0 && MonoAt(runs.Machine, 0, 63) == Video.MonoWhite
              && MonoAt(runs.Machine, 0, 64) == Video.MonoBlack
              && MonoAt(runs.Machine, 0, 639) == Video.MonoBlack,
            "a group lands at 64 × its index — ten runs of $FFFF/$0000 across the 640 columns",
            wrongRun < 0
                ? "columns 0–63 white, 64–127 black, … 576–639 black; 64 columns a group, 10 groups"
                : $"group {wrongRun} carries another colour");

        // The palette is bypassed and colour 0's bit 0 inverts. `$FF8240` = $0F01 has bit 0 set (the
        // inverse latch) and $0F00 in its colour bits; `$FF8242` = $0F00 would be red in colour. The
        // picture must be black where the fetched bit is 1 and white where it is 0, and nothing in it
        // may carry the palette's red.
        var invert = new Bench(monitor: TheST.Machine.Monitor.Mono)
            .MonoPattern((group, word) => (ushort)((group & 1) == 0 ? 0xFFFF : 0x0000))
            .MoveW(0x0F01, 0xFF8240)    // colour 0: bit 0 set → inverse video
            .MoveW(0x0F00, 0xFF8242)    // colour 1: red, which the mono tube must never show
            .MoveB(0x02, 0xFF8260)
            .MoveB(0x02, 0xFF8201)
            .MoveB(0x00, 0xFF8203)
            .MoveB(0x00, 0xFF820D)
            .Stop();
        invert.Run(MonoSeal);

        int paletteColours = 0;
        for (int index = 0; index < invert.Machine.Video.MonoScreen.Length; index++)
        {
            if (invert.Machine.Video.MonoScreen[index] is not (Video.MonoBlack or Video.MonoWhite))
            {
                paletteColours++;
            }
        }

        // ... and the border does **not** flip: Atari's sentence is "in monochrome mode the border color
        // is always black", so bit 0 inverts the fetched pixels and nothing else. Row 0 of the raster is
        // the top blanking band and the 16-pixel stretch is the left one, both still black here.
        Check(MonoAt(invert.Machine, 0, 0) == Video.MonoBlack
              && MonoAt(invert.Machine, 0, 64) == Video.MonoWhite
              && MonoRasterAt(invert.Machine, 0, 0) == Video.MonoBlack
              && MonoRasterAt(invert.Machine, Video.MonoPictureRow, 0) == Video.MonoBlack
              && paletteColours == 0,
            "colour 0's bit 0 inverts the picture and leaves the border black, and no pixel is a palette entry",
            $"an all-ones group reads ${Video.MonoBlack:X4} and an all-zeros one ${Video.MonoWhite:X4} with " +
            $"$FF8240 = $0F01; border row 0 and the 16-pixel stretch read ${Video.MonoBlack:X4}; " +
            $"{paletteColours} pixel(s) carry another colour");

        // The frame's own numbers: 400 lines × 10 groups = 4 000 deliveries, one picture committed on
        // the mono grid (448 896), 400 line completions — and the colour buffer untouched.
        var raster = new Bench(monitor: TheST.Machine.Monitor.Mono)
            .MoveB(0x02, 0xFF8260)
            .Stop();
        // #408: the mode switch lands mid-line 0, so the first field is 450 048 ticks — its seal is
        // the first committed picture; the next field (a nominal 448 896) is the one measured
        raster.Run(FirstMonoSeal);

        TheST.Machine.Machine mono = raster.Machine;
        long before = mono.SystemControlUnit.GroupDeliveries;
        long picturesAtFirstFrame = mono.Video.MonoFrameCompletions;
        long stamp = mono.Video.FrameFirstTick;
        raster.Run(FirstMonoSeal + MonoFrame + 2_048);
        long deliveries = mono.SystemControlUnit.GroupDeliveries - before;

        Check(deliveries == 4_000 && picturesAtFirstFrame == 1 && stamp == 0,
            "a mono field is 4 000 deliveries and one picture stamped 0 on its own 448 896-tick grid",
            $"{Program.Number(deliveries)} deliveries in the next mono field, {picturesAtFirstFrame} picture " +
            $"in the first, stamped {stamp}");

        Check(mono.Video.MonoScreen.Length == Video.MonoColumns * Video.MonoRows
              && mono.Video.ColourScreen.Length == Video.MonoColumns * Video.MonoRows,
            "the mono machine's picture is the SM124's face alone — 896 × 555, no colour tube in the machine",
            $"{mono.Video.MonoScreen.Length:N0} words, {Video.MonoColumns} × {Video.MonoRows}");
    }

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-video — #130: the bound, the palette, the border, the 21st group, the counter");
        Console.WriteLine();

        TheRegisterBound();
        TheRotationAtThePixel();
        TheBorderOnEveryRow();
        TheTwentyFirstGroup();
        TheCounterAtTheWindowEdges();
        TheMonoRaster();
        TheMonoPaint();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "video PASS" : $"video FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. The bound and the byte write: `$FF8264`/`$FF8265` land and read back; a byte write to
    //    `$FF8240` reaches the latch as `$0707`.
    // =========================================================================================
    static void TheRegisterBound()
    {
        Console.WriteLine("The bound — the two scroll registers store and read back, and a palette byte duplicates");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8240)      // colour 0's register, one byte
            .LoadW(0xFF8240, 0)         // D0 — the latch
            .MoveB(0x03, 0xFF8264)      // the fine scroll, no prefetch
            .LoadB(0xFF8264, 1)         // D1
            .MoveB(0x09, 0xFF8265)      // the prefetch
            .LoadB(0xFF8265, 2)         // D2
            .MoveB(0x00, 0xFF8265)      // back to an unscrolled frame for the rows below
            .MoveB(0x00, 0xFF8264)
            .Stop();
        bench.Run(3 * Frame);

        Check(bench.Machine.Cpu.D0 == ColourZeroWord,
            "a byte write to $FF8240 reads back $0707 — the byte duplicated into both halves",
            $"D0 = ${bench.Machine.Cpu.D0:X4} (expected ${ColourZeroWord:X4})");

        Check(bench.Machine.Video.RegisterPalette(bench.Machine.Video.Clock, 0, 0, false) == ColourZeroWord,
            "and the latch holds the word, not the bus byte",
            $"palette[0] = ${bench.Machine.Video.RegisterPalette(bench.Machine.Video.Clock, 0, 0, false):X4}");

        Check(bench.Machine.Cpu.D1 == 0x0003 && bench.Machine.Cpu.D2 == 0x0009,
            "$FF8264 and $FF8265 store and read back — the array covers the bound",
            $"D1 = ${bench.Machine.Cpu.D1:X2} (wrote 03), D2 = ${bench.Machine.Cpu.D2:X2} (wrote 09)");

        Check(bench.Machine.Video.RegisterShifter(0x24, 0, false) == 0
              && bench.Machine.Video.RegisterShifter(0x25, 0, false) == 0,
            "and the program's own zero writes landed too, so the frame below is unscrolled",
            $"$FF8264 = ${bench.Machine.Video.RegisterShifter(0x24, 0, false):X2}, "
            + $"$FF8265 = ${bench.Machine.Video.RegisterShifter(0x25, 0, false):X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The rotation: the pixel emitted for the stored word is the register order rotated into RGB.
    // =========================================================================================
    static void TheRotationAtThePixel()
    {
        Console.WriteLine("The rotation — the stored word is the part's order, the pixel is the rotated RGB");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8240)      // colour 0 = $0707, the border's colour
            .Stop();
        bench.Run(Frame);

        TheST.Machine.Machine machine = bench.Machine;

        Check(machine.Video.RegisterPalette(machine.Video.Clock, 0, 0, false) == ColourZeroWord,
            "the latch still reads back what was written (the anchor's word, not the pixel's)",
            $"palette[0] = ${machine.Video.RegisterPalette(machine.Video.Clock, 0, 0, false):X4}");

        // #408: the border sits inside the display — face column 60 is tick 121 of an active line,
        // after blanking releases (tick 112) and before DE opens (tick 224)
        int borderRow = ColourFaceRow(SystemControlUnit.FirstActiveLine);
        ushort border = Pixel(machine, borderRow, 60);
        Check(border == ColourZeroPixel,
            "the border pixel is the rotation of $0707 — red and blue at 14/15, green zero",
            $"row {borderRow}, column 60 = ${border:X4} (expected ${ColourZeroPixel:X4}; stored $0707 rotated)");

        ushort white = machine.Video.RegisterPalette(machine.Video.Clock, 7, 0, false);
        Check(white == 0x0777,
            "an untouched colour stays $0777 in the latch — the constructor's paper white, unrotated",
            $"palette[7] = ${white:X4} (rotated at the pixel, never stored rotated)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The border on all 284 rows — the two bands have no delivery of their own, so the check is
    //    the buffer's, never a screenshot (palette 0 is non-zero here, or the row proves nothing).
    // =========================================================================================
    static void TheBorderOnEveryRow()
    {
        Console.WriteLine("The border — palette colour 0 in every border cell of the face, black in the blanking");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8240)      // colour 0 = $0707, so a painted border is $0E0E, not black
            .Stop();
        bench.Run(2 * Frame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> screen = machine.Video.ColourScreen;

        // #408 re-base: the face's blanking and border cells. The horizontal beam is blank for ticks
        // 0–111 (columns 0–55) and 1 792–2 047 (columns 896–1 023) on EVERY line; between them the
        // pins carry palette colour 0 (columns 56–111 left of the window, 752–895 right of it) — the
        // vertical blanking's lines show that border too, its window never opening (design §6.3).
        int wrongBorder = 0;
        int wrongBlank = 0;
        string firstBorder = string.Empty;
        string firstBlank = string.Empty;

        for (int row = 0; row < Video.ColourRows; row++)
        {
            for (int column = 0; column < Video.ColourColumns; column++)
            {
                ushort word = screen[(row * Video.ColourColumns) + column];
                int line = ColourLineOfFaceRow(row);
                bool active = line >= SystemControlUnit.FirstActiveLine
                              && line < SystemControlUnit.FirstActiveLine + SystemControlUnit.ActiveLines;
                bool isWindow = active && column >= Video.LeftBorderColumns && column < 752;
                bool isBlank = column < 56 || column >= 896;

                if (isWindow)
                {
                    continue;
                }
                else if (isBlank)
                {
                    if (word != 0)
                    {
                        wrongBlank++;
                        if (firstBlank.Length == 0)
                        {
                            firstBlank = $"row {row} column {column} = ${word:X4}";
                        }
                    }
                }
                else if (word != ColourZeroPixel)
                {
                    wrongBorder++;
                    if (firstBorder.Length == 0)
                    {
                        firstBorder = $"row {row} column {column} = ${word:X4}";
                    }
                }
            }
        }

        Check(wrongBorder == 0,
            "every cell of the face that is neither blank nor the window is palette colour 0 — the border, and the lines the window never opens on",
            wrongBorder == 0
                ? $"all border cells ${ColourZeroPixel:X4} (columns 56–111 and 752–895, the display lines' and the vertical blanking's)"
                : $"{wrongBorder} border cell(s) carry another colour — {firstBorder}");

        Check(wrongBlank == 0,
            "the horizontal blanking is black on every line — the 56 columns left and the 128 right",
            wrongBlank == 0
                ? "all blanking cells $0000"
                : $"{wrongBlank} blanking cell(s) are not $0000 — {firstBlank}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. The twenty-first group — the count `$FF8265` buys, per line and per frame. G5's 4 000 is
    //    the unscrolled case and stays exact.
    // =========================================================================================
    static void TheTwentyFirstGroup()
    {
        Console.WriteLine("The 21st group — $FF8265 ≠ 0 makes a line 21 deliveries and a frame 4 200");

        var plain = new Bench();
        plain.MoveB(0x00, 0xFF8265).Stop();
        long plainLine = DeliveriesOnALine(plain, 100);

        Check(plainLine == 20,
            "with $FF8265 = 0 a line delivers 20 groups",
            $"{plainLine} deliveries on line 100 (expected 20)");

        long plainFrame = DeliveriesInAFrame(plain);
        Check(plainFrame == 4_000,
            "and a frame 4 000 — G5's own number",
            $"{Program.Number(plainFrame)} deliveries in the frame after the first (expected 4 000)");

        var scrolled = new Bench();
        scrolled.MoveB(0x01, 0xFF8265).Stop();
        long scrolledLine = DeliveriesOnALine(scrolled, 100);

        Check(scrolledLine == 21,
            "with $FF8265 = 1 a line delivers 21 groups",
            $"{scrolledLine} deliveries on line 100 (expected 21)");

        long scrolledFrame = DeliveriesInAFrame(scrolled);
        Check(scrolledFrame == 4_200,
            "and a frame 4 200 — the scrolled rate the book's deep dive prints",
            $"{Program.Number(scrolledFrame)} deliveries in the frame after the first (expected 4 200)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 5. The counter at the window's edges — `$FF8264` alone loses the window's first and last
    //    group; the pixels there are the border's colour, and nothing else moves.
    // =========================================================================================
    static void TheCounterAtTheWindowEdges()
    {
        Console.WriteLine("The pixel counter — $FF8264 alone starts the line 16 px late and ends it 16 short");

        var plain = new Bench(pattern: true);
        plain
            .MoveW(0x0000, 0xFF8240)    // colour 0 = black, the border
            .MoveB(0x02, 0xFF8201)      // video base = $020000, where the pattern is
            .MoveB(0x00, 0xFF8203)
            .MoveB(0x00, 0xFF820D)
            .Stop();
        plain.Run(2 * Frame);              // #408: a committed field — the face is the picture

        TheST.Machine.Machine unshifted = plain.Machine;
        int line = SystemControlUnit.FirstActiveLine;
        int faceRow = ColourFaceRow(line);

        Check(WindowHolds(unshifted, faceRow, WhitePixel) == 640,
            "an unscrolled line has its whole window in the fetched colour — the rotation at the pixel",
            $"{WindowHolds(unshifted, faceRow, WhitePixel)} of 640 window columns are ${WhitePixel:X4} "
            + $"(colour 1 is the constructor's $0777, whose pixel is $0EEE)");

        var shifted = new Bench(pattern: true);
        shifted
            .MoveW(0x0000, 0xFF8240)
            .MoveB(0x02, 0xFF8201)
            .MoveB(0x00, 0xFF8203)
            .MoveB(0x00, 0xFF820D)
            .MoveB(0x00, 0xFF8265)      // prefetch off first: both scroll addresses share HSCROLL (#389)
            .MoveB(0x03, 0xFF8264)      // the fine scroll 3, written last so it survives, no prefetch
            .Stop();
        shifted.Run(2 * Frame);

        TheST.Machine.Machine scrolled = shifted.Machine;

        Check(WindowHolds(scrolled, faceRow, WhitePixel) == 640 - 64,
            "with $FF8264 = 3 the window's first and last sixteen pixels are not fetched",
            $"{WindowHolds(scrolled, faceRow, WhitePixel)} of 640 window columns are ${WhitePixel:X4} "
            + $"(expected {640 - 64}: the two edge groups are 32 columns each)");

        Check(Span(scrolled, faceRow, Video.LeftBorderColumns, 32, 0x0000)
              && Span(scrolled, faceRow, Video.LeftBorderColumns + 640 - 32, 32, 0x0000),
            "the lost pixels are palette colour 0 — the line starts 16 px late and ends 16 short",
            $"columns 112–143 = ${Pixel(scrolled, faceRow, Video.LeftBorderColumns):X4}…, "
            + $"720–751 = ${Pixel(scrolled, faceRow, Video.LeftBorderColumns + 640 - 32):X4}… (colour 0 is $0000 here)");

        Check(Span(scrolled, faceRow, Video.LeftBorderColumns + 32, 32, WhitePixel),
            "and the group after it is fetched — the unloaded word is the edge's, not the line's",
            $"columns 144–175 = ${Pixel(scrolled, faceRow, Video.LeftBorderColumns + 32):X4} (expected ${WhitePixel:X4})");

        Console.WriteLine();
    }

    // ---- the instruments ---------------------------------------------------------------------

    /// <summary>Groups delivered on one active line: a snapshot at its start, one line later.</summary>
    static long DeliveriesOnALine(Bench bench, int line)
    {
        long start = line * (long)SystemControlUnit.LineTicks;
        bench.Run(start);

        long before = bench.Machine.SystemControlUnit.GroupDeliveries;
        bench.Run(start + SystemControlUnit.LineTicks);
        return bench.Machine.SystemControlUnit.GroupDeliveries - before;
    }

    /// <summary>Groups delivered in one whole machine frame, the first one excluded (the program runs in it).</summary>
    static long DeliveriesInAFrame(Bench bench)
    {
        bench.Run(Frame);
        long before = bench.Machine.SystemControlUnit.GroupDeliveries;
        bench.Run(2 * Frame);
        return bench.Machine.SystemControlUnit.GroupDeliveries - before;
    }

    /// <summary>How many of the window's 640 columns carry <paramref name="colour"/>.</summary>
    static int WindowHolds(TheST.Machine.Machine machine, int row, ushort colour)
    {
        ReadOnlySpan<ushort> screen = machine.Video.ColourScreen;
        int count = 0;

        for (int column = Video.LeftBorderColumns; column < Video.LeftBorderColumns + 640; column++)
        {
            if (screen[(row * Video.ColourColumns) + column] == colour)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A span of one row is one colour, whole.</summary>
    static bool Span(TheST.Machine.Machine machine, int row, int from, int count, ushort colour)
    {
        ReadOnlySpan<ushort> screen = machine.Video.ColourScreen;

        for (int column = from; column < from + count; column++)
        {
            if (screen[(row * Video.ColourColumns) + column] != colour)
            {
                return false;
            }
        }

        return true;
    }

    static bool RowIs(ReadOnlySpan<ushort> screen, int row, ushort colour)
    {
        for (int column = 0; column < Video.ColourColumns; column++)
        {
            if (screen[(row * Video.ColourColumns) + column] != colour)
            {
                return false;
            }
        }

        return true;
    }

    static ushort Pixel(TheST.Machine.Machine machine, int row, int column) =>
        machine.Video.ColourScreen[(row * Video.ColourColumns) + column];

    /// <summary>
    /// One pixel of the SM124's **picture**, in picture coordinates (0, 0 is the first pixel the Shifter
    /// paints): the raster's border is not addressable through this accessor, which is the point — a row
    /// that reads a picture pixel cannot silently read a border word.
    /// </summary>
    static ushort MonoAt(TheST.Machine.Machine machine, int row, int column) =>
        machine.Video.MonoScreen[(MonoFaceRow(SystemControlUnit.MonoFirstActive + row) * Video.MonoColumns)
                                 + column + Video.MonoPictureColumn];

    /// <summary>One word of the raster itself, border included (row 0 is the first blanking line).</summary>
    static ushort MonoRasterAt(TheST.Machine.Machine machine, int row, int column) =>
        machine.Video.MonoScreen[(row * Video.MonoColumns) + column];

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    /// <summary>
    /// The machine, the reset vectors through the ROM, a program at <c>$0100</c> and — for the
    /// counter's row — one line of picture seeded where the window will fetch it: plane 0's word of
    /// every group is <c>$FFFF</c> and the other three are zero, so every pixel is colour 1.
    /// </summary>
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public Bench(bool pattern = false, TheST.Machine.Monitor monitor = TheST.Machine.Monitor.Colour)
        {
            Machine = new TheST.Machine.Machine(monitor);

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);

            if (pattern)
            {
                Span<byte> ram = Machine.Ram.MachineBytes;

                // 80 groups: four words each, only the first carrying plane 0
                for (int group = 0; group < 80; group++)
                {
                    int at = (int)PatternBase + (group * 8);
                    ram[at] = 0xFF;
                    ram[at + 1] = 0xFF;
                }
            }
        }

        public TheST.Machine.Machine Machine { get; }

        /// <summary>
        /// The high-res screen's words at <see cref="PatternBase"/>: the four words of every group of
        /// every display row, written from the caller's function of (group, word). A synthetic screen
        /// the fetch reads as 40 words a line — so a wrong stride or a wrong word order lands eight
        /// bytes of somebody else's pattern in the picture, not a plausible one.
        /// </summary>
        public Bench MonoPattern(Func<int, int, ushort> word)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;

            for (int row = 0; row < Video.MonoRows; row++)
            {
                for (int group = 0; group < SystemControlUnit.MonoGroups; group++)
                {
                    for (int index = 0; index < 4; index++)
                    {
                        int at = (int)PatternBase
                                 + (row * SystemControlUnit.MonoLineBytes)
                                 + ((group * 4 + index) * 2);
                        ushort value = word(group, index);
                        ram[at] = (byte)(value >> 8);
                        ram[at + 1] = (byte)value;
                    }
                }
            }

            return this;
        }

        public Bench MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);                 // move.w #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Bench MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);                 // move.b #imm,(xxx).L
            _code.Add((ushort)(value & 0xFF));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        /// <summary><c>move.w (xxx).L,dN</c> — the read side.</summary>
        public Bench LoadW(uint address, int register)
        {
            _code.Add((ushort)(0x3039 + (register << 9)));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        /// <summary><c>move.b (xxx).L,dN</c>.</summary>
        public Bench LoadB(uint address, int register)
        {
            _code.Add((ushort)(0x1039 + (register << 9)));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Bench Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
            return this;
        }

        /// <summary>Starts the machine and runs to <paramref name="until"/>.</summary>
        public void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            if (!_started)
            {
                _started = true;
                // #408 re-base: after /RESET the sync latch is 60 Hz; these benches assert the 50 Hz
                // colour geometry (2 048-tick lines, active from line 63), so they select it as
                // software does, before the machine starts.
                Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }

        static void Put(byte[] image, int at, uint value)
        {
            image[at] = (byte)(value >> 24);
            image[at + 1] = (byte)(value >> 16);
            image[at + 2] = (byte)(value >> 8);
            image[at + 3] = (byte)value;
        }
    }
}
#endif
