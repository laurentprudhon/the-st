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

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class PictureChecks
{
    /// <summary>One raster frame: 313 lines of 2 048 ticks (the picture's grid, not the machine's).</summary>
    const long RasterFrame = Video.FrameTicks;

    /// <summary>The window's picture: 320 low-res pixels, each written twice.</summary>
    const int PictureColumns = 640;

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
        TheMonoPaintIsTheScreen(0x000F0000);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "picture PASS" : $"picture FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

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

        for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
        {
            for (int pixel = 0; pixel < 320; pixel++)
            {
                int colour = PatternColour(row, pixel);
                ushort expected = Pixel(colour);
                int column = Video.LeftBorderColumns + (pixel * 2);
                int at = ((SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns) + column;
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
                ? $"{Program.Number(compared)} pixels compared: 200 rows × 320, plane order and all"
                : $"{Program.Number(wrong)} of {Program.Number(compared)} differ — first at row {firstRow}, "
                  + $"pixel {firstPixel}: ${firstObserved:X4} where ${firstExpected:X4} is the rotation of "
                  + $"palette[{PatternColour(firstRow, firstPixel)}]");

        Check(doubled == 0,
            "each logical pixel is written twice — the low-res pixel is two columns at 16 MHz",
            doubled == 0
                ? "640 window columns, one value in each pair"
                : $"{doubled} pair(s) differ between column 2x and 2x + 1");

        // The plane order, row by row: one plane only, so a swap names itself (the mixed pattern's
        // mismatch count says *that* something moved; these four rows say *which plane*)
        int planesWrong = 0;
        string firstPlane = string.Empty;

        for (int plane = 0; plane < PlaneRows; plane++)
        {
            int at = ((SystemControlUnit.FirstActiveLine + plane) * Video.ColourColumns) + Video.LeftBorderColumns;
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
        bench.Run(2 * Video.MonoFrameTicks);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.Raster == VideoRaster.Mono && frame.Length == Video.MonoColumns * Video.MonoRows,
            "the committed picture handed out is the SM124's 736 × 501 raster, not the colour buffer at another size",
            $"raster {machine.Video.Raster}, {frame.Length:N0} words, stamped {machine.Video.FrameFirstTick}");

        int wrong = 0;
        int firstRow = -1, firstColumn = -1;
        ushort firstExpected = 0, firstObserved = 0;

        for (int row = 0; row < Video.MonoPictureRows; row++)
        {
            for (int column = 0; column < Video.MonoPictureColumns; column++)
            {
                bool on = MonoBit(bench.Machine, baseAddress, row, column);
                ushort expected = on ? Video.MonoWhite : Video.MonoBlack;
                ushort observed = frame[((row + Video.MonoPictureRow) * Video.MonoColumns) + column + Video.MonoPictureColumn];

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
                ? $"{Program.Number(Video.MonoPictureRows * Video.MonoPictureColumns)} pixels compared: 400 rows × 640, one bit each"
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

        for (int row = 0; row < Video.MonoRows; row++)
        {
            bool inPictureRows = row >= Video.MonoPictureRow && row < Video.MonoPictureRow + Video.MonoPictureRows;

            for (int column = 0; column < Video.MonoColumns; column++)
            {
                if (inPictureRows
                    && column >= Video.MonoPictureColumn
                    && column < Video.MonoPictureColumn + Video.MonoPictureColumns)
                {
                    continue;
                }

                borderWords++;
                ushort word = frame[(row * Video.MonoColumns) + column];

                if (word != Video.MonoBlack)
                {
                    stray++;

                    if (strayAt < 0)
                    {
                        strayAt = (row * Video.MonoColumns) + column;
                        strayWord = word;
                    }
                }
            }
        }

        Check(stray == 0,
            "the border is colour 0 on every one of the 501 rows — the blanking and the two stretches either side",
            stray == 0
                ? $"{Program.Number(borderWords)} border words, all ${Video.MonoBlack:X4}: rows 0–65 and 466–500, plus 16 and 80 columns either side"
                : $"{Program.Number(stray)} border word(s) of {Program.Number(borderWords)} are not ${Video.MonoBlack:X4} — first ${strayWord:X4} at raster offset {strayAt}");

        Console.WriteLine();
    }

    /// <summary>The screen's bit for one pixel: 80 bytes a line, MSB first inside the byte.</summary>
    static bool MonoBit(TheST.Machine.Machine machine, uint baseAddress, int row, int column) =>
        ((machine.Ram.MachineBytes[(int)baseAddress + (row * 80) + (column >> 3)] >> (7 - (column & 7))) & 1) != 0;

    /// <summary>One picture row of the committed raster, in picture coordinates, holds one colour.</summary>
    static bool PictureRowHolds(ReadOnlySpan<ushort> frame, int row, ushort colour)
    {
        int at = (row + Video.MonoPictureRow) * Video.MonoColumns;

        for (int column = 0; column < Video.MonoPictureColumns; column++)
        {
            if (frame[at + column + Video.MonoPictureColumn] != colour)
            {
                return false;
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
            MoveB((byte)(baseAddress & 0xFF), 0xFF8205);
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

    static ushort Pixel(int colour) => Rotate(PaletteWord(colour));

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
            MoveB((byte)(baseAddress & 0xFF), 0xFF8205);            // A7–A0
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
