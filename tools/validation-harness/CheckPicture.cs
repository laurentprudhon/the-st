#if DEBUG
// ============================================================================================
// check-picture — #178 phase 1: the paint is the screen, or the instrument is a rumour.
//
// `boot --frame-out` hands out `Video.Frame`, and #165's gate compares that image across two
// trees. Nothing in the gate had ever checked that the image is the screen: the model's base
// latches lost `A16` for months and every frame it handed out came from 64 K below the desktop,
// and no row saw it because `check-video` builds its own screens and never reads the boot's
// (the lot's `check-video` rows 74 → this check is separate for that reason:
// a count that moves for a stated reason is a measurement, one that moves silently reads as a
// regression).
//
// So this check has no opinion to defend. It writes a known four-plane pattern into RAM at a
// base, points the Shifter at it through `$FF8201/03/05` — the bus, not a setter — runs two
// raster frames and compares every one of the window's 640 columns, pixel by pixel, against the
// RAM bit it comes from. The expectation is the design's own arithmetic, recomputed here:
//
//   a line is 160 bytes, plane p starts at p × 40, a word is sixteen pixels, bit 15 − (x % 16)
//   the register nibble is `0 3 2 1` for the weights `1 8 4 2`: one left rotation (video.md §4)
//   each logical pixel is written twice (`_colour`[column + pixel × 2] and `+ 1`)
//
// Two bases, and the second is the point: `$000F0000` has `A16` set (the high latch's low bit),
// which is exactly the bit `$FF8201` lost; `$000F8020` puts the low byte in the middle of a
// group. A red row on an unfixed tree is the row's own reason for existing.
// ============================================================================================

using TheST.Emulator.Host;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class PictureChecks
{
    /// <summary>One raster frame: 313 lines of 2 048 ticks (the picture's grid, not the machine's).</summary>
    const long RasterFrame = Video.FrameTicks;

    /// <summary>The window's picture: 320 low-res pixels, each written twice.</summary>
    const int PictureColumns = 640;

    /// <summary>The medium window's picture: 640 pixels, one column each at the 16 MHz reference.</summary>
    const int MediumPictureColumns = 640;

    /// <summary>The four rows whose pattern is one plane only — the plane order, in one line each.</summary>
    const int PlaneRows = 4;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-picture — #178: the painted picture is the screen, column by column");
        Console.WriteLine();

        ThePaintIsTheScreen(0x000F0000, "A16 set, low byte 00");
        ThePaintIsTheScreen(0x000F8020, "A16 set, low byte in the middle of a group");
        TheMediumPaintIsTheScreen(0x000F0000);
        TheMediumPaletteSplitsInsideAGroup();
        TheMediumModeReachesTheHost();
        TheMonoPaintIsTheScreen(0x000F0000);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "picture PASS" : $"picture FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // The tube face's grid (design §6.3): the face is the tube's rectangle, the field's lines are
    // stretched over its height (vertical is time within the field), and a face column is the
    // tick at its centre in the tube's own reference sweep (colour 2 ticks a column, mono 1).
    // =========================================================================================
    /// <summary>First face row that shows field line <paramref name="line"/> (313 lines over 758 rows).</summary>
    static int ColourFaceRowOfLine(int line) => (int)Math.Ceiling((line * 758.0 / 313.0) - 0.5);

    /// <summary>The field line a colour face row shows: the swept line holding the row's centre time.</summary>
    static int ColourLineOfFaceRow(int y) => ((2 * y) + 1) * 313 / (2 * 758);

    static int MonoFaceRowOfLine(int line) => (int)Math.Ceiling((line * 555.0 / 501.0) - 0.5);

    static int MonoLineOfFaceRow(int y) => ((2 * y) + 1) * 501 / (2 * 555);

    // =========================================================================================
    // The row: a pattern in RAM, the Shifter pointed at it, and every window column compared to
    // the bit it comes from.
    // =========================================================================================
    static void ThePaintIsTheScreen(uint baseAddress, string why)
    {
        Console.WriteLine($"The paint — base ${baseAddress:X6} ({why})");

        var bench = new Bench(baseAddress);
        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        // the committed picture is the raster's own copy, taken at the last active line's last
        // group: a run that stopped early would hand out the *previous* frame, and every
        // comparison below would be against the wrong raster (the picture-instrument trap)
        long expectedStamp = RasterFrame;
        Check(machine.Video.FrameFirstTick == expectedStamp,
            "the picture handed out is the frame this run painted — its stamp is the second raster frame",
            $"FrameFirstTick = {machine.Video.FrameFirstTick} (expected {expectedStamp})");

        // #177's witness, asserted in the run the picture is compared in, not in another: the base
        // the Shifter fetches from is the base the guest wrote, bit for bit
        Check(machine.SystemControlUnit.VideoBase == baseAddress,
            "the Shifter's base is the base written — all three latches, `A16` included",
            $"VideoBase = ${machine.SystemControlUnit.VideoBase:X6} (wrote ${baseAddress:X6})");

        int compared = 0;
        int wrong = 0;
        int firstRow = -1, firstPixel = -1;
        ushort firstExpected = 0, firstObserved = 0;
        int doubled = 0;

        // #408 re-base: every face row that shows a field line inside the window — the field's
        // lines repeat over the face's height (758 rows for 313 lines), so the comparison walks
        // the face, not the line table
        for (int y = 0; y < Video.ColourRows; y++)
        {
            int row = ColourLineOfFaceRow(y) - SystemControlUnit.FirstActiveLine;
            if (row < 0 || row >= SystemControlUnit.ActiveLines)
            {
                continue;
            }

            for (int pixel = 0; pixel < 320; pixel++)
            {
                int colour = PatternColour(row, pixel);
                ushort expected = Pixel(colour);
                int column = Video.LeftBorderColumns + (pixel * 2);
                int at = (y * Video.ColourColumns) + column;
                ushort observed = frame[at];

                compared++;

                if (observed != expected)
                {
                    wrong++;

                    if (firstRow < 0)
                    {
                        firstRow = row;
                        firstPixel = pixel;
                        firstExpected = expected;
                        firstObserved = observed;
                    }
                }

                if (frame[at + 1] != observed)
                {
                    doubled++;
                }
            }
        }

        Check(wrong == 0,
            "every window pixel of the committed picture is the RAM bit it comes from",
            wrong == 0
                ? $"{Program.Number(compared)} pixels compared: every face row of 200 lines × 320, plane order and all"
                : $"{Program.Number(wrong)} of {Program.Number(compared)} differ — first at row {firstRow}, "
                  + $"pixel {firstPixel}: ${firstObserved:X4} where ${firstExpected:X4} is the rotation of "
                  + $"palette[{PatternColour(firstRow, firstPixel)}]");

        // the border: every face cell outside the window — the top and bottom blanking (lines outside
        // 63..262) and the two stretches either side (columns 0..111 and 752..1023) — is palette 0
        int borderWords = 0;
        int stray = 0;
        int strayAt = -1;
        ushort strayWord = 0;

        for (int y = 0; y < Video.ColourRows; y++)
        {
            int row = ColourLineOfFaceRow(y) - SystemControlUnit.FirstActiveLine;
            bool active = row >= 0 && row < SystemControlUnit.ActiveLines;

            for (int column = 0; column < Video.ColourColumns; column++)
            {
                if (active && column >= Video.LeftBorderColumns
                    && column < Video.LeftBorderColumns + 640)
                {
                    continue;
                }

                borderWords++;
                ushort word = frame[(y * Video.ColourColumns) + column];
                if (word != 0)
                {
                    stray++;
                    if (strayAt < 0)
                    {
                        strayAt = (y * Video.ColourColumns) + column;
                        strayWord = word;
                    }
                }
            }
        }

        Check(stray == 0,
            "the border is palette 0 on every face cell outside the window — the line blanking and the two stretches either side",
            stray == 0
                ? $"{Program.Number(borderWords)} border words, all $0000: rows of lines 0–62 and 263–312, plus 112 and 272 columns either side"
                : $"{Program.Number(stray)} border word(s) of {Program.Number(borderWords)} are not $0000 — first ${strayWord:X4} at face offset {strayAt}");

        Check(doubled == 0,
            "each logical pixel is written twice — the low-res pixel is two columns at 16 MHz",
            doubled == 0
                ? "640 window columns, one value in each pair"
                : $"{doubled} pair(s) differ between column 2x and 2x + 1");

        // The plane order, row by row: one plane only, so a swap names itself (the mixed pattern's
        // mismatch count says *that* something moved; these four rows say *which plane*)
        int planesWrong = 0;
        string firstPlane = string.Empty;

        foreach (int y in FaceRowsOfLine(SystemControlUnit.FirstActiveLine, PlaneRows, Video.ColourRows, ColourLineOfFaceRow))
        {
            int plane = ColourLineOfFaceRow(y) - SystemControlUnit.FirstActiveLine;
            int at = (y * Video.ColourColumns) + Video.LeftBorderColumns;
            ushort expected = Pixel(1 << plane);

            for (int pixel = 0; pixel < 320; pixel++)
            {
                if (frame[at + (pixel * 2)] != expected)
                {
                    planesWrong++;

                    if (firstPlane.Length == 0)
                    {
                        firstPlane = $"row {plane}, pixel {pixel} = ${frame[at + (pixel * 2)]:X4} "
                                     + $"where plane {plane} alone gives ${expected:X4}";
                    }

                    break;
                }
            }
        }

        Check(planesWrong == 0,
            "a row whose pattern is one plane reads that plane — the four bits land where §4 puts them",
            planesWrong == 0
                ? $"rows 0–3: plane p alone is {string.Join(", ", Enumerable.Range(0, 4).Select(p => $"${p:X1}→${Pixel(1 << p):X4}"))}"
                : $"{planesWrong} row(s) wrong — {firstPlane}");

        Console.WriteLine();
    }

    // =========================================================================================
    // #302's rows: the medium-res screen. The law they grade is the study's (§3.3, §4.1) — the
    // group is four words in every mode, and in medium those four words are two plane-pairs wired
    // into two 32-bit chains, so a group covers 32 pixels, one column each, at two ticks a pixel.
    // The low-res rows above stay the doubled law beside them (16 pixels, 2 columns, 4 ticks): one
    // buffer, two wirings, and the check must not compute both from "16 px × 2 columns".
    // =========================================================================================
    static void TheMediumPaintIsTheScreen(uint baseAddress)
    {
        Console.WriteLine($"The medium paint — base ${baseAddress:X6}, 640 × 200 against the screen's own bytes");

        var bench = new MediumBench(baseAddress);
        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.Raster == VideoRaster.Colour && machine.Video.FrameFirstTick == RasterFrame,
            "the picture handed out is the colour tube's second field — its 1024 × 758 face, mode `01`",
            $"raster {machine.Video.Raster}, {frame.Length:N0} words, stamped {machine.Video.FrameFirstTick} (expected {RasterFrame})");

        int compared = 0;
        int wrong = 0;
        int firstRow = -1, firstPixel = -1;
        ushort firstExpected = 0, firstObserved = 0;

        for (int y = 0; y < Video.ColourRows; y++)
        {
            int row = ColourLineOfFaceRow(y) - SystemControlUnit.FirstActiveLine;
            if (row < 0 || row >= SystemControlUnit.ActiveLines)
            {
                continue;
            }

            int rowAt = y * Video.ColourColumns;

            for (int pixel = 0; pixel < MediumPictureColumns; pixel++)
            {
                int colour = MediumColour(row, pixel);
                ushort expected = Pixel(colour);
                ushort observed = frame[rowAt + Video.LeftBorderColumns + pixel];

                compared++;

                if (observed != expected)
                {
                    wrong++;

                    if (firstRow < 0)
                    {
                        firstRow = row;
                        firstPixel = pixel;
                        firstExpected = expected;
                        firstObserved = observed;
                    }
                }
            }
        }

        Check(wrong == 0,
            "every window pixel of the committed picture is the RAM bit it comes from — one column a pixel",
            wrong == 0
                ? $"{Program.Number(compared)} pixels compared: every face row of 200 lines × 640, two planes and the two plane-pairs a group"
                : $"{Program.Number(wrong)} of {Program.Number(compared)} differ — first at row {firstRow}, "
                  + $"pixel {firstPixel}: ${firstObserved:X4} where ${firstExpected:X4} is the index the two planes spell");

        // the plane order, row by row: rows 0 and 1 carry one plane each, so a swap names itself
        int planesWrong = 0;
        string firstPlane = string.Empty;

        foreach (int y in FaceRowsOfLine(SystemControlUnit.FirstActiveLine, 2, Video.ColourRows, ColourLineOfFaceRow))
        {
            int plane = ColourLineOfFaceRow(y) - SystemControlUnit.FirstActiveLine;
            int at = (y * Video.ColourColumns) + Video.LeftBorderColumns;
            ushort expected = Pixel(1 << plane);

            for (int pixel = 0; pixel < MediumPictureColumns; pixel++)
            {
                if (frame[at + pixel] != expected)
                {
                    planesWrong++;

                    if (firstPlane.Length == 0)
                    {
                        firstPlane = $"row {plane}, pixel {pixel} = ${frame[at + pixel]:X4} "
                                     + $"where plane {plane} alone gives ${expected:X4}";
                    }

                    break;
                }
            }
        }

        Check(planesWrong == 0,
            "a row whose pattern is one plane reads that plane — the index's low two bits are planes 0 and 1",
            planesWrong == 0
                ? $"rows 0–1: plane p alone is ${Pixel(1 << 0):X4} and ${Pixel(1 << 1):X4}"
                : $"{planesWrong} row(s) wrong — {firstPlane}");

        // the count the pixel row rests on: four words a group and one chunk write each, so a frame
        // is 4 000 deliveries of 32 pixels — 128 000, the number the row above compares
        Check(machine.Video.GroupWrites == 8_000 && machine.Video.ChunkWrites == 8_000,
            "two frames delivered 4 000 groups each and painted one chunk each — 32 pixels a chunk",
            $"{machine.Video.GroupWrites} groups, {machine.Video.ChunkWrites} chunk writes "
            + $"({machine.Video.GroupWrites * 32:N0} window pixels over two frames)");

        Console.WriteLine();
    }

    /// <summary>
    /// #302's second row — the palette journal's pixel grid in medium. A medium pixel is <b>two</b>
    /// ticks, so a store's own instant is `delivery + 2·p`, not `delivery + 4·p`; the × 4 cursor puts
    /// every write inside a group at twice its true column, which reads as a colour seam at the
    /// group's tail rather than as an exception. Two stores land inside one group and the three spans
    /// they leave are read back column by column.
    /// </summary>
    static void TheMediumPaletteSplitsInsideAGroup()
    {
        const int line = SystemControlUnit.FirstActiveLine + 60;   // #408: the window starts at line 63
        const int group = 7;
        const int firstPixel = 8;
        const int secondPixel = 20;

        const ushort oldWord = 0x0111;
        const ushort secondWord = 0x0070;
        const ushort thirdWord = 0x0A00;

        Console.WriteLine($"A colour written twice inside one medium group — line {line}, group {group}, "
                          + $"pixels {firstPixel} and {secondPixel}");

        var bench = new MediumBench(0x000F0000, mixed: false);

        // frames 0 and 1 are painted and discarded; the picture read below is frame 2's
        bench.Run(2 * RasterFrame);

        long delivery = bench.LineStart(2, line) + SystemControlUnit.DeAssertOffset
                        + ((long)group * SystemControlUnit.GroupTicks);

        bench.Run(delivery + (firstPixel * 2));
        bench.Palette(delivery + (firstPixel * 2), 1, secondWord);
        bench.Run(delivery + (secondPixel * 2));
        bench.Palette(delivery + (secondPixel * 2), 1, thirdWord);
        bench.Run(3 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;
        // #408 re-base: the line's first face row holds the same cells as every other row of the line
        int rowAt = ColourFaceRowOfLine(line) * Video.ColourColumns;
        int at = rowAt + Video.LeftBorderColumns + (group * 32);

        int wrong = 0;
        int first = -1;
        ushort expectedFirst = 0, observedFirst = 0;

        for (int pixel = 0; pixel < 32; pixel++)
        {
            ushort expected = Rotate(pixel < firstPixel ? oldWord
                : pixel < secondPixel ? secondWord
                : thirdWord);
            ushort observed = frame[at + pixel];

            if (observed != expected)
            {
                wrong++;

                if (first < 0)
                {
                    first = pixel;
                    expectedFirst = expected;
                    observedFirst = observed;
                }
            }
        }

        Check(wrong == 0,
            "the group splits 8 / 12 / 12 at the two stores' own pixel instants — a 2-tick pixel, not 4",
            wrong == 0
                ? $"pixels 0–{firstPixel - 1} ${Rotate(oldWord):X4}, {firstPixel}–{secondPixel - 1} ${Rotate(secondWord):X4}, "
                  + $"{secondPixel}–31 ${Rotate(thirdWord):X4} (a × 4 cursor would split 8 / 2 / 22)"
                : $"{wrong} of 32 differ — first at pixel {first}: ${observedFirst:X4} where ${expectedFirst:X4} is expected");

        // the latch, seen past the group: the next group of the row carries the last store whole
        int nextGroup = 0;

        for (int pixel = 0; pixel < 32; pixel++)
        {
            if (frame[at + 32 + pixel] != Rotate(thirdWord))
            {
                nextGroup++;
            }
        }

        Check(nextGroup == 0,
            "the group after the writes carries the last colour whole — the store is a latch, not a seam",
            nextGroup == 0 ? "group 8: 32 pixels of the last colour" : $"{nextGroup} of 32 lift the previous colour");

        Console.WriteLine();
    }

    /// <summary>
    /// #302's third row — the mode reaches the host. The paint's law changed, so the projection a
    /// reader checks it against is the one that must say "medium": the guest's `$FF8260 = 01` goes
    /// through the bus to the Shifter, and `MachineHost.Mode` reads it as the 640 × 200 picture whose
    /// pixel is 1 × 2.4215 host pixels on the colour tube's Display rectangle (design/host-layer.md §5).
    /// </summary>
    static void TheMediumModeReachesTheHost()
    {
        Console.WriteLine("The mode the guest wrote is the host's mode — `$FF8260` = 01 through the bus");

        var rom = new byte[0x40000];
        Put(rom, 0x0000, 0x0007F000);      // SSP
        Put(rom, 0x0004, 0x00FC0100);      // PC — the program below, in the ROM's own window

        // the program, byte for byte: `13 FC 0001 FFFF 8260` is `move.b #1,($FFFF8260).L`, then
        // `4E72 2700` is `stop #$2700`
        byte[] program = [0x13, 0xFC, 0x00, 0x01, 0xFF, 0xFF, 0x82, 0x60, 0x4E, 0x72, 0x27, 0x00];
        program.CopyTo(rom, 0x100);

        using var host = new MachineHost();
        host.PowerOn(rom, FrameMonitor.Colour);
        host.Tick();

        FrameMode mode = host.Mode;
        PointerScale scale = PointerScale.Of(mode, FrameMonitor.Colour, 2);

        Check(mode == FrameMode.Medium
              && FrameModes.NameOf(mode) == "medium"
              && FrameModes.ResolutionOf(mode) == "640 × 200"
              && Math.Abs(scale.X - 2) < 1e-9 && Math.Abs(scale.Y - 4.843) < 1e-9,
            "the mode the bus wrote is the host's mode — medium, 640 × 200, a 1 × 2.4215-cell pixel",
            $"host mode {mode}, \"{FrameModes.NameOf(mode)}\", \"{FrameModes.ResolutionOf(mode)}\", "
            + $"pointer {scale.X} × {scale.Y} at Z 2");

        Console.WriteLine();
    }

    // =========================================================================================
    // The pattern, and the design's own decoder. Never the model's helper: an expectation taken
    // from the thing under test cannot fail.
    // =========================================================================================

    /// <summary>
    /// Row 0–3: one plane only. Rows 4–199: a value that varies every pixel, so a 16-pixel shift
    /// and a plane swap both change the answer. Deterministic, no table, no language seed.
    /// </summary>
    static int PatternColour(int row, int pixel) =>
        row < PlaneRows ? 1 << row : ((pixel * 0x21) + (row * 0x0D) + ((pixel >> 3) * 0x59)) & 0x0F;

    /// <summary>
    /// The medium row's pattern: four colours, changing every pixel, so a one-pixel shift, a
    /// half-group stride between the two plane-pairs and a plane swap all change the answer. Rows 0
    /// and 1 carry one plane each, so the index's two bits name themselves; every other row mixes
    /// them (colour 0's pixel is the border's colour by construction, so the row leans on the other
    /// three).
    /// </summary>
    static int MediumColour(int row, int pixel) =>
        row < 2 ? 1 << row : ((pixel * 0x05) + (row * 0x11) + (pixel >> 4)) & 0x03;

    /// <summary>
    /// The pixel the design's rotation gives for a palette word: the register nibble `0 3 2 1`
    /// encodes the weights `1 8 4 2`, so emitting it as RGB is one left rotation of the nibble
    /// (video.md §4, study §3.6). The check's own arithmetic, written from the sentence.
    /// </summary>
    static ushort Rotate(ushort word)
    {
        int value = 0;

        for (int nibble = 0; nibble < 4; nibble++)
        {
            int stored = (word >> (nibble * 4)) & 0x0F;
            int rotated = ((stored << 1) & 0x0F) | ((stored >> 3) & 0x01);
            value |= rotated << (nibble * 4);
        }

        return (ushort)value;
    }

    /// <summary>The palette word colour <paramref name="colour"/> is seeded with, and its pixel.</summary>
    static ushort PaletteWord(int colour) => (ushort)(colour * 0x0111);

    // =========================================================================================
    // #180's row: the SM124's picture, every one of its 256 000 pixels against the RAM bit it
    // comes from — and the border around it, which the screen knows nothing about. The colour rows
    // above prove the plane layout; this one proves the 1-bit one — 80 bytes a line, bit 15 −
    // (x % 16) of each of a group's four words, the picture at column 16 / row 66 of a 736 × 501
    // raster, and no doubling.
    // =========================================================================================
    static void TheMonoPaintIsTheScreen(uint baseAddress)
    {
        Console.WriteLine($"The SM124's paint — base ${baseAddress:X6}, 640 × 400 against the screen's own bytes");

        var bench = new MonoBench(baseAddress);
        // #408: MonoBench switches $FF8260 mid-line 0, so the first field is 2 048 + 500 × 896 ticks
        // long and the second seal lands at 450 048 + 448 896 — the run goes past it
        bench.Run((2 * Video.MonoFrameTicks) + 4_096);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.Raster == VideoRaster.Mono && frame.Length == Video.MonoColumns * Video.MonoRows,
            "the committed picture handed out is the SM124's 896 × 555 face, not the colour buffer at another size",
            $"raster {machine.Video.Raster}, {frame.Length:N0} words, stamped {machine.Video.FrameFirstTick}");

        int wrong = 0;
        int comparedMono = 0;
        int firstRow = -1, firstColumn = -1;
        ushort firstExpected = 0, firstObserved = 0;

        // #408 re-base: the SM124's face is the tube's rectangle — 896 × 555 for its 501 lines, one
        // tick a column, the window at column 16 (DE opens 16 ticks into a high-res line)
        for (int y = 0; y < Video.MonoRows; y++)
        {
            int row = MonoLineOfFaceRow(y) - SystemControlUnit.MonoFirstActive;
            if (row < 0 || row >= SystemControlUnit.MonoActive)
            {
                continue;
            }

            for (int column = 0; column < Video.MonoPictureColumns; column++)
            {
                bool on = MonoBit(bench.Machine, baseAddress, row, column);
                ushort expected = on ? Video.MonoWhite : Video.MonoBlack;
                ushort observed = frame[(y * Video.MonoColumns) + column + SystemControlUnit.MonoDeAssert];
                comparedMono++;

                if (observed != expected)
                {
                    wrong++;

                    if (firstRow < 0)
                    {
                        firstRow = row;
                        firstColumn = column;
                        firstExpected = expected;
                        firstObserved = observed;
                    }
                }
            }
        }

        Check(wrong == 0,
            "every pixel of the SM124's picture is the screen's own bit — 80 bytes a line, most significant bit first",
            wrong == 0
                ? $"{Program.Number(comparedMono)} pixels compared: every face row of the 400 lines × 640, one bit each"
                : $"{Program.Number(wrong)} differ — first at row {firstRow}, column {firstColumn}: "
                  + $"${firstObserved:X4} where ${firstExpected:X4} is the screen's bit");

        // The two sentinel rows: the polarity named in one line each, so an inverted latch is a
        // sentence and not a mismatch count.
        Check(PictureRowHolds(frame, 0, Video.MonoWhite) && PictureRowHolds(frame, 1, Video.MonoBlack),
            "picture row 0 is $FF and row 1 is $00 in the screen — white is a set bit, and the latch is off",
            $"picture row 0 all ${Video.MonoWhite:X4}: {PictureRowHolds(frame, 0, Video.MonoWhite)}; " +
            $"picture row 1 all ${Video.MonoBlack:X4}: {PictureRowHolds(frame, 1, Video.MonoBlack)}");

        // And the border, which the screen's RAM knows nothing about: the 101 blanking rows and the two
        // horizontal stretches must be colour 0's mono value (black — `$FF8240` = $0000 here), on every
        // row, so a frame that skipped its border shows up as a stray count rather than as a hunch.
        int borderWords = 0;
        int stray = 0;
        ushort strayWord = 0;
        int strayAt = -1;

        for (int y = 0; y < Video.MonoRows; y++)
        {
            int line = MonoLineOfFaceRow(y);
            bool inPictureRows = line >= SystemControlUnit.MonoFirstActive
                                 && line < SystemControlUnit.MonoFirstActive + SystemControlUnit.MonoActive;

            for (int column = 0; column < Video.MonoColumns; column++)
            {
                if (inPictureRows
                    && column >= SystemControlUnit.MonoDeAssert
                    && column < SystemControlUnit.MonoDeAssert + Video.MonoPictureColumns)
                {
                    continue;
                }

                borderWords++;
                ushort word = frame[(y * Video.MonoColumns) + column];

                if (word != Video.MonoBlack)
                {
                    stray++;

                    if (strayAt < 0)
                    {
                        strayAt = (y * Video.MonoColumns) + column;
                        strayWord = word;
                    }
                }
            }
        }

        Check(stray == 0,
            "the border is colour 0 on every face cell outside the window — the blanking and the two stretches either side",
            stray == 0
                ? $"{Program.Number(borderWords)} border words, all ${Video.MonoBlack:X4}: the rows of lines 0–65 and 466–500, plus 16 and 240 columns either side"
                : $"{Program.Number(stray)} border word(s) of {Program.Number(borderWords)} are not ${Video.MonoBlack:X4} — first ${strayWord:X4} at raster offset {strayAt}");

        Console.WriteLine();
    }

    /// <summary>The screen's bit for one pixel: 80 bytes a line, MSB first inside the byte.</summary>
    static bool MonoBit(TheST.Machine.Machine machine, uint baseAddress, int row, int column) =>
        ((machine.Ram.MachineBytes[(int)baseAddress + (row * 80) + (column >> 3)] >> (7 - (column & 7))) & 1) != 0;

    /// <summary>Every face row that shows one of <paramref name="count"/> field lines from <paramref name="firstLine"/>.</summary>
    static IEnumerable<int> FaceRowsOfLine(int firstLine, int count, int faceRows, Func<int, int> lineOfRow)
    {
        for (int y = 0; y < faceRows; y++)
        {
            int line = lineOfRow(y);
            if (line >= firstLine && line < firstLine + count)
            {
                yield return y;
            }
        }
    }

    /// <summary>Every face row of one picture line holds one colour across the window.</summary>
    static bool PictureRowHolds(ReadOnlySpan<ushort> frame, int pictureRow, ushort colour)
    {
        int line = SystemControlUnit.MonoFirstActive + pictureRow;

        for (int y = MonoFaceRowOfLine(line); y < MonoFaceRowOfLine(line + 1); y++)
        {
            int at = (y * Video.MonoColumns) + SystemControlUnit.MonoDeAssert;

            for (int column = 0; column < Video.MonoPictureColumns; column++)
            {
                if (frame[at + column] != colour)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The mono machine the row needs: the SM124 at start-up, `$FF8260` = 2 through the bus, a colour
    /// 0 of `$0000` (so the inverse latch is off and a bit is a white pixel), the Shifter pointed at
    /// the base, and 400 lines of 80 bytes seeded — row 0 `$FF`, row 1 `$00`, the rest a pattern that
    /// changes every byte so a one-byte shift lands somebody else's bits.
    /// </summary>
    sealed class MonoBench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public MonoBench(uint baseAddress)
        {
            Machine = new TheST.Machine.Machine(TheST.Machine.Monitor.Mono);

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);

            MoveW(0x0000, 0xFF8240);                                // colour 0: bit 0 clear, no inverse
            MoveB(0x02, 0xFF8260);                                  // `$FF8260` = 2: high res
            MoveB((byte)((baseAddress >> 16) & 0xFF), 0xFF8201);
            MoveB((byte)((baseAddress >> 8) & 0xFF), 0xFF8203);
            MoveB((byte)(baseAddress & 0xFF), 0xFF820D);
            _code.Add(0x4E72);
            _code.Add(0x2700);

            Span<byte> ram = Machine.Ram.MachineBytes;
            ram.Slice((int)baseAddress, 80).Fill(0xFF);          // row 0: every bit set
            ram.Slice((int)baseAddress + 80, 80).Fill(0x00);     // row 1: none

            for (int row = 2; row < Video.MonoPictureRows; row++)
            {
                for (int index = 0; index < 80; index++)
                {
                    ram[(int)baseAddress + (row * 80) + index] = (byte)((row * 0x0D) + (index * 0x21));
                }
            }
        }

        public TheST.Machine.Machine Machine { get; }

        void MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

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

    /// <summary>
    /// The medium machine the rows need: `$FF8260` = 1 through the bus, four palette colours, the
    /// Shifter pointed at the base, and two hundred lines of the medium layout. The layout is the
    /// part's: a group is four words and the four are two plane-pairs — plane 0 and plane 1 of pixels
    /// 32g…32g+15, then of 32g+16…32g+31 — so sixteen medium pixels are four bytes, not the eight a
    /// low-res line gives them (`research/gst-shifter-implementation.md` §4.1; Steem's med-res
    /// scanline reads the same two-word pair a sixteen-pixel raster).
    /// </summary>
    sealed class MediumBench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public MediumBench(uint baseAddress, bool mixed = true)
        {
            Machine = new TheST.Machine.Machine();

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);

            // four colours, through the bus: $0111 steps, so no two channels' nibbles are equal
            for (int colour = 0; colour < 4; colour++)
            {
                MoveW((ushort)(colour * 0x0111), (uint)(0xFF8240 + (colour * 2)));
            }

            MoveB(0x01, 0xFF8260);                                  // `$FF8260` = 1: medium
            MoveB((byte)((baseAddress >> 16) & 0xFF), 0xFF8201);    // A23–A16
            MoveB((byte)((baseAddress >> 8) & 0xFF), 0xFF8203);     // A15–A8
            MoveB((byte)(baseAddress & 0xFF), 0xFF820D);            // A7–A0
            _code.Add(0x4E72);                                      // stop #$2700
            _code.Add(0x2700);

            Seed(baseAddress, mixed);
        }

        public TheST.Machine.Machine Machine { get; }

        /// <summary>The instant a raster frame's line starts at.</summary>
        public long LineStart(int frame, int line) => (frame * RasterFrame) + (line * SystemControlUnit.LineTicks);

        /// <summary>One palette latch, at the instant the caller says the bus cycle completes.</summary>
        public void Palette(long instant, int index, ushort value) =>
            Machine.Video.RegisterPalette(instant, index, value, true);

        void MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        /// <summary>Two hundred lines of the medium layout — 160 bytes a line, four bytes a sixteen-pixel pair.</summary>
        void Seed(uint baseAddress, bool mixed)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;

            for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
            {
                int line = (int)baseAddress + (row * 160);

                for (int pixel = 0; pixel < MediumPictureColumns; pixel++)
                {
                    int colour = mixed ? MediumColour(row, pixel) : 1;
                    int group = pixel / 32;
                    int pair = (pixel % 32) / 16;
                    int bit = 15 - (pixel % 16);

                    for (int plane = 0; plane < 2; plane++)
                    {
                        if (((colour >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        int at = line + (group * 8) + (pair * 4) + (plane * 2);
                        int lane = bit >= 8 ? at : at + 1;      // big-endian: the high byte first
                        ram[lane] |= (byte)(1 << (bit % 8));
                    }
                }
            }
        }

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
    }

    static ushort Pixel(int colour) => Rotate(PaletteWord(colour));

    /// <summary>One 32-bit big-endian word into a ROM image — the benches' reset vectors.</summary>
    static void Put(byte[] image, int at, uint value)
    {
        image[at] = (byte)(value >> 24);
        image[at + 1] = (byte)(value >> 16);
        image[at + 2] = (byte)(value >> 8);
        image[at + 3] = (byte)value;
    }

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
    /// The machine, the reset vectors through the ROM, a program at <c>$0100</c> that seeds the
    /// palette and points the Shifter at the pattern's base, and the pattern itself in RAM.
    /// </summary>
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public Bench(uint baseAddress)
        {
            Machine = new TheST.Machine.Machine();

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);

            // sixteen distinct palette words, written through the bus: colour 0 is $0000 so a
            // mis-painted pixel cannot hide behind the border's colour
            for (int colour = 0; colour < 16; colour++)
            {
                MoveW(PaletteWord(colour), (uint)(0xFF8240 + (colour * 2)));
            }

            MoveB((byte)((baseAddress >> 16) & 0xFF), 0xFF8201);    // A23–A16
            MoveB((byte)((baseAddress >> 8) & 0xFF), 0xFF8203);     // A15–A8
            MoveB((byte)(baseAddress & 0xFF), 0xFF820D);            // A7–A0
            _code.Add(0x4E72);                                      // stop #$2700
            _code.Add(0x2700);

            Seed(baseAddress);
        }

        void MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        public TheST.Machine.Machine Machine { get; }

        /// <summary>Two hundred lines of four interleaved planes, at the base the Shifter is given.</summary>
        void Seed(uint baseAddress)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;

            for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
            {
                int line = (int)baseAddress + (row * 160);

                for (int pixel = 0; pixel < 320; pixel++)
                {
                    int colour = PatternColour(row, pixel);

                    for (int plane = 0; plane < 4; plane++)
                    {
                        if (((colour >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        // the ST's low-res layout: the four plane words of a 16-pixel group are
                        // consecutive — base + line × 160 + group × 8 + plane × 2 (which is why the
                        // System Control Unit's fetch walks the line with a +2 step)
                        int at = line + ((pixel / 16) * 8) + (plane * 2);
                        int bit = 15 - (pixel % 16);
                        int lane = bit >= 8 ? at : at + 1;      // big-endian: the high byte first
                        ram[lane] |= (byte)(1 << (bit % 8));
                    }
                }
            }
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
