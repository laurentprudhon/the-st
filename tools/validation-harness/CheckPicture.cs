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
