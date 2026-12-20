#if DEBUG
// ============================================================================================
// check-palette — #185: a pixel's colour is the palette at that pixel's own instant.
//
// The machine emits a pixel every four ticks and samples `$FF8240–$FF825F` **at each one**
// (design/video.md §4's table: "the value applies from the next emitted pixel"). Until #185 the
// paint sampled them once per sixteen-pixel chunk, so a colour store that landed inside a chunk
// moved to the chunk's edge — `research/palette-per-scanline.md` §4: a Spectrum 512 picture, whose
// palette changes four times inside a chunk, could not be shown at all.
//
// The rows below are the paint's, not the bus's, and each says which shape it uses:
//
//   1. a write at pixel offset 4 of a known chunk, **injected at that pixel's instant** (a paint
//      test: it skips the decode and the bus cycle, and it is the only shape that can put a store
//      on an exact tick). The committed picture must carry 4 px of the old colour, then 12 of the
//      new, on that row alone.
//   2. the same claim **through the bus**: a bare-metal 68000 program stores `$FF824E` after a
//      counted delay. The store's exact pixel is the CPU's business, so this row claims the shape
//      the per-chunk paint cannot produce — one transition, inside a chunk — and reports where.
//   3. the class: a Spectrum-512 raster — one palette write every four pixels, 80 a line, 199
//      lines — injected, and compared pixel by pixel against the design's own arithmetic
//      (63 680 assertions, the first mismatch named).
//
// Nothing here boots an image, and no row writes a pixel: every expectation is recomputed from
// the design's sentences, never read from the model's own helpers.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class PaletteChecks
{
    /// <summary>One raster frame: 313 lines of 2 048 ticks — the picture's grid.</summary>
    const long RasterFrame = Video.FrameTicks;

    /// <summary>First face row that shows field line <paramref name="line"/> (313 lines over 758 rows, design §6.3).</summary>
    static int FaceRow(int line) => (int)Math.Ceiling((line * 758.0 / 313.0) - 0.5);

    /// <summary>The window's picture: 320 low-res pixels, each written twice across.</summary>
    const int WindowPixels = 320;

    /// <summary>The colour every bench paints: the bitmap's three low planes are set, the top one clear.</summary>
    const int PaintedColour = 7;

    /// <summary>Its register: `$FF8240` + 2 × 7.</summary>
    const uint PaintedRegister = 0xFF8240 + (2 * PaintedColour);

    /// <summary>`$0777` — the word the machine starts colour 7 with: all three channels at 7/8.</summary>
    const ushort PaleWord = 0x0777;

    /// <summary>`$0700` — red only, a value no pixel can confuse with the pale one.</summary>
    const ushort RedWord = 0x0700;

    /// <summary>
    /// The bus row's counted delay (#467 re-measure, on the four-clock bus: a `dbra` iteration is
    /// 10 clocks = 40 ticks — the 2-clock idle, a 4-clock target read and a 4-clock closing read —
    /// and the program's fixed cost 488 ticks): 20 274 iterations plus one `nop` (16 ticks) put
    /// the store at tick 811 464 — the second raster frame, line 83, 58 px in (10 px into chunk
    /// 3). The window opens at line 63, tick 224.
    /// </summary>
    const int BusDelay = 20_274;

    /// <summary>
    /// A `nop` after the loop shifts the store 4 px; #467's faster bus trimmed the fixed cost by
    /// 16 ticks, and the one nop puts the store back at pixel 58 of row 20 (10 px into chunk 3).
    /// </summary>
    const int BusNops = 1;

    /// <summary>A Spectrum 512 picture's height: 320 × 199, the line below it blank.</summary>
    const int ClassLines = 199;

    /// <summary>Its palette's places: 320 pixels ÷ 4.</summary>
    const int WritesPerLine = WindowPixels / 4;

    static int _failures;

    internal static int Run(string? spectrum = null)
    {
        _failures = 0;

        if (spectrum is not null)
        {
            return RunConformance(spectrum);
        }

        Console.WriteLine("check-palette — #185: a pixel's colour is the palette at that pixel's instant");
        Console.WriteLine();

        AWriteInsideTheChunkSplitsIt();
        AWriteThroughTheBusSplitsIt();
        ASpectrum512Raster();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "palette PASS" : $"palette FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. The row that proves the paint (no guest, no bus): a store at pixel 4 of a chunk.
    // =========================================================================================
    static void AWriteInsideTheChunkSplitsIt()
    {
        Console.WriteLine("A write at pixel 4 of a chunk — 4 px of the old colour, then 12 of the new");

        const int line = SystemControlUnit.FirstActiveLine + 60;   // #408: the window starts at line 63
        const int group = 12;
        const int offset = 4;

        var bench = new Bench();

        // frame 0 is painted and committed with the pale palette; the picture the row reads is
        // frame 1, so the store lands in the frame under test rather than in a discarded one
        bench.Run(RasterFrame);

        long at = bench.LineStart(frame: 1, line) + SystemControlUnit.DeAssertOffset
                  + ((long)group * SystemControlUnit.GroupTicks) + (offset * 4);

        bench.Run(at);
        bench.Palette(at, PaintedColour, RedWord);
        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.FrameFirstTick == RasterFrame,
            "the picture handed out is the frame this row painted into",
            $"FrameFirstTick = {machine.Video.FrameFirstTick} (expected {RasterFrame})");

        // #408 re-base: design §5 — the palette journal and the pending-group hold are gone; the
        // emission reads the latch at the pixel's own tick, so a mid-chunk store lands where its
        // instant falls, with nothing replayed and nothing dropped
        Check(machine.Video.PaletteWritesReplayed == 0 && machine.Video.PaletteWritesDropped == 0,
            "no palette journal and no pending hold — the emission reads the latch at the pixel's own tick",
            $"{machine.Video.PaletteWritesReplayed} write(s) replayed, {machine.Video.PaletteWritesDropped} dropped in the run");

        int before = (group * 16) + offset;
        int displayRow = line - SystemControlUnit.FirstActiveLine;
        int rowAt = FaceRow(line) * Video.ColourColumns;
        ushort pale = Pixel(PaleWord);
        ushort red = Pixel(RedWord);

        int wrong = 0;
        int firstPixel = -1;
        ushort firstExpected = 0, firstObserved = 0;

        for (int pixel = 0; pixel < WindowPixels; pixel++)
        {
            ushort expected = pixel < before ? pale : red;
            ushort observed = frame[rowAt + Video.LeftBorderColumns + (pixel * 2)];

            if (observed != expected)
            {
                wrong++;

                if (firstPixel < 0)
                {
                    firstPixel = pixel;
                    firstExpected = expected;
                    firstObserved = observed;
                }
            }
        }

        Check(wrong == 0,
            "row 60 carries the old colour for 4 px of the chunk and the new one for 12 — and nothing else",
            wrong == 0
                ? $"320 pixels: {before} pale (${pale:X4}), {WindowPixels - before} red (${red:X4}) — "
                  + $"the store at pixel {before} of the row, pixel {offset} of chunk {group}"
                : $"{wrong} of {WindowPixels} differ — first at pixel {firstPixel}: ${firstObserved:X4} "
                  + $"where ${firstExpected:X4} is expected (a per-chunk paint shows 16 of one colour here)");

        // the chunk's own count, so the split is 4/12 and not, say, 19/1 by accident of the edges
        int oldInChunk = 0;
        int first = group * 16;

        for (int pixel = first; pixel < first + 16; pixel++)
        {
            if (frame[rowAt + Video.LeftBorderColumns + (pixel * 2)] == pale)
            {
                oldInChunk++;
            }
        }

        Check(oldInChunk == offset,
            "the chunk the store lands in holds exactly 4 pixels of the old colour",
            $"{oldInChunk} of 16 (expected {offset})");

        // the write is a latch: the rows below the store's carry the new colour whole
        int rowsWrong = 0;
        string firstRow = string.Empty;

        for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
        {
            ushort expected = row <= displayRow ? pale : red;
            int observed = frame[(FaceRow(SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns) + Video.LeftBorderColumns];

            if (observed != expected)
            {
                rowsWrong++;

                if (firstRow.Length == 0)
                {
                    firstRow = $"row {row} = ${observed:X4} where ${expected:X4} is expected";
                }
            }
        }

        Check(rowsWrong == 0,
            "the rows above the store carry the old colour and those below carry the new — the latch",
            rowsWrong == 0
                ? $"rows 0–{displayRow - 1} pale, rows {displayRow}–{SystemControlUnit.ActiveLines - 1} red "
                  + $"(row {displayRow} from pixel {before})"
                : $"{rowsWrong} row(s) wrong — {firstRow}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The same claim through the bus: a 68000 program stores the register after a delay.
    // =========================================================================================
    static void AWriteThroughTheBusSplitsIt()
    {
        Console.WriteLine("A write through the bus — the store splits the chunk it lands inside");

        // the delay is the program's own: the CPU's `dbra` is 10 clocks, so ~20 000 of them put the
        // store a little past the top of the second raster frame. Where it lands exactly is the CPU's
        // business — the corpus owns that — so this row reports the pixel it drew and asserts the
        // shape, not a tick.
        var bench = new Bench(delay: BusDelay, nops: BusNops);
        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.FrameFirstTick == RasterFrame,
            "the program's store landed in the frame under test, and that frame is the one handed out",
            $"FrameFirstTick = {machine.Video.FrameFirstTick} (expected {RasterFrame})");

        ushort pale = Pixel(PaleWord);
        ushort red = Pixel(RedWord);

        // one transition, and where
        int transitions = 0;
        int splitRow = -1;
        int splitPixel = -1;

        for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
        {
            int at = FaceRow(SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns;
            ushort previous = frame[at + Video.LeftBorderColumns];

            for (int pixel = 1; pixel < WindowPixels; pixel++)
            {
                ushort observed = frame[at + Video.LeftBorderColumns + (pixel * 2)];

                if (observed != previous)
                {
                    transitions++;

                    if (splitRow < 0)
                    {
                        splitRow = row;
                        splitPixel = pixel;
                    }
                }

                previous = observed;
            }
        }

        Check(transitions == 1,
            "the committed picture carries exactly one colour transition — one store, drawn once",
            transitions == 1
                ? $"at row {splitRow}, pixel {splitPixel}"
                : transitions == 0
                    ? "no transition: the store never reached the frame under test"
                    : $"{transitions} transitions");

        Check(splitRow >= 0 && splitPixel > 0 && (splitPixel % 16) != 0,
            "and it sits inside a chunk — the shape a paint that samples per chunk can never draw",
            splitRow < 0
                ? "no transition at all"
                : $"pixel {splitPixel} of row {splitRow}: {splitPixel % 16} px into chunk {splitPixel / 16}");

        // the colours either side, row by row: pale above the store's row, red below it, and on the
        // store's row pale up to the split and red after it
        int wrong = 0;
        string firstWrong = string.Empty;

        for (int row = 0; row < SystemControlUnit.ActiveLines && splitRow >= 0; row++)
        {
            int at = FaceRow(SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns;

            for (int pixel = 0; pixel < WindowPixels; pixel++)
            {
                ushort expected = row < splitRow ? pale : row > splitRow ? red : pixel < splitPixel ? pale : red;
                ushort observed = frame[at + Video.LeftBorderColumns + (pixel * 2)];

                if (observed != expected)
                {
                    wrong++;

                    if (firstWrong.Length == 0)
                    {
                        firstWrong = $"row {row}, pixel {pixel}: ${observed:X4} where ${expected:X4} is expected";
                    }
                }
            }
        }

        Check(wrong == 0 && splitRow >= 0,
            "the picture is the old colour above the store and the new one below — the latch, drawn once",
            splitRow < 0 ? "no split to check" : wrong == 0 ? "63 680 pixels, one split" : $"{wrong} pixel(s) — {firstWrong}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The class: a palette write every four pixels, 80 a line, 199 lines — the Spectrum 512
    //    raster. The expectation is arithmetic: the pixel's colour index *is* the step number.
    // =========================================================================================
    static void ASpectrum512Raster()
    {
        Console.WriteLine("A Spectrum 512 raster — 80 writes a line, 199 lines, every pixel compared");

        var bench = new Bench();

        // frame 0 settles the machine and is discarded; frame 1 is the raster this row paints
        bench.Run(RasterFrame);

        long writes = 0;

        for (int line = 0; line < ClassLines; line++)
        {
            long start = bench.LineStart(frame: 1, SystemControlUnit.FirstActiveLine + line)
                         + SystemControlUnit.DeAssertOffset;

            for (int step = 0; step < WritesPerLine; step++)
            {
                long at = start + (step * 16);      // 4 px × 4 ticks: one place a bus cycle
                bench.Run(at);
                bench.Palette(at, PaintedColour, StepWord(step));
                writes++;
            }
        }

        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.FrameFirstTick == RasterFrame,
            "the raster is the frame handed out",
            $"FrameFirstTick = {machine.Video.FrameFirstTick} (expected {RasterFrame})");

        int compared = 0;
        int wrong = 0;
        int firstRow = -1, firstPixel = -1;
        ushort firstExpected = 0, firstObserved = 0;

        for (int row = 0; row < ClassLines; row++)
        {
            int at = FaceRow(SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns;

            for (int pixel = 0; pixel < WindowPixels; pixel++)
            {
                int step = pixel / 4;                       // the write in force at this pixel
                ushort expected = Pixel(StepWord(step));
                ushort observed = frame[at + Video.LeftBorderColumns + (pixel * 2)];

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
            "every pixel of the raster is the colour its own instant found — 4 px a step, 80 steps a line",
            wrong == 0
                ? $"{Program.Number(compared)} pixels compared (320 × 199), {Program.Number(writes)} writes replayed"
                : $"{Program.Number(wrong)} of {Program.Number(compared)} differ — first at row {firstRow}, "
                  + $"pixel {firstPixel}: ${firstObserved:X4} where ${firstExpected:X4} is expected");

        // the run lengths, so a picture that is right by accident of a uniform value says so
        int runs = 1;
        int firstAt = (FaceRow(SystemControlUnit.FirstActiveLine) * Video.ColourColumns) + Video.LeftBorderColumns;
        ushort previous = frame[firstAt];

        for (int pixel = 1; pixel < WindowPixels; pixel++)
        {
            ushort observed = frame[firstAt + (pixel * 2)];

            if (observed != previous)
            {
                runs++;
                previous = observed;
            }
        }

        Check(runs == WritesPerLine,
            "row 0 carries 80 four-pixel runs — 20 colour blocks a line was the old model's ceiling",
            $"row 0: {runs} run(s) of colour, {WritesPerLine} expected (320 px ÷ 4)");

        Check(machine.Video.PaletteWritesDropped == 0,
            "the journal held the whole raster: no write was dropped for want of a place",
            $"{machine.Video.PaletteWritesDropped} dropped of {Program.Number(writes)} writes, "
            + $"capacity {128} a line");

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. The conformance row (research/palette-per-scanline.md §5.3, route 1): a picture encoded by
    //    `scripts/make-spect512.py` — the fixture is the oracle, and the machine has to draw it.
    // =========================================================================================
    static int RunConformance(string dir)
    {
        Console.WriteLine($"The conformance row — {dir}: the encoder's picture, drawn by the machine");
        Console.WriteLine();

        byte[] bitmap = File.ReadAllBytes(Path.Combine(dir, "bitmap.bin"));
        (int Width, int Height, byte[] Raster) picture = ReadPpm(Path.Combine(dir, "expected.ppm"));
        (int Line, int Pixel, ushort Word)[] writes = ReadPalette(Path.Combine(dir, "palette.txt"));

        var bench = new Bench(bitmap: bitmap);

        // frame 0 settles the machine; the raster is painted into frame 1
        bench.Run(RasterFrame);

        foreach ((int line, int pixel, ushort word) in writes)
        {
            long at = bench.LineStart(frame: 1, SystemControlUnit.FirstActiveLine + line)
                      + SystemControlUnit.DeAssertOffset + (pixel * 4);

            bench.Run(at);
            bench.Palette(at, PaintedColour, word);
        }

        bench.Run(2 * RasterFrame);

        TheST.Machine.Machine machine = bench.Machine;
        ReadOnlySpan<ushort> frame = machine.Video.Frame;

        Check(machine.Video.FrameFirstTick == RasterFrame,
            "the raster is the frame handed out",
            $"FrameFirstTick = {machine.Video.FrameFirstTick} (expected {RasterFrame})");

        int compared = 0;
        int wrong = 0;
        int firstX = -1, firstY = -1;
        int firstExpected = 0, firstObserved = 0;

        var emulated = new byte[picture.Width * picture.Height * 3];

        for (int row = 0; row < picture.Height; row++)
        {
            int at = FaceRow(SystemControlUnit.FirstActiveLine + row) * Video.ColourColumns;

            for (int pixel = 0; pixel < picture.Width; pixel++)
            {
                ushort observed = frame[at + Video.LeftBorderColumns + (pixel * 2)];

                // the frame holds 0RGB: four bits a channel, the rotation already done at the pixel
                emulated[(((row * picture.Width) + pixel) * 3)] = (byte)(((observed >> 8) & 0x0F) * 17);
                emulated[((((row * picture.Width) + pixel) * 3) + 1)] = (byte)(((observed >> 4) & 0x0F) * 17);
                emulated[((((row * picture.Width) + pixel) * 3) + 2)] = (byte)((observed & 0x0F) * 17);

                int source = ((row * picture.Width) + pixel) * 3;
                int expected = (picture.Raster[source] << 16) | (picture.Raster[source + 1] << 8) | picture.Raster[source + 2];
                int drawn = (emulated[source] << 16) | (emulated[source + 1] << 8) | emulated[source + 2];

                compared++;

                if (expected != drawn)
                {
                    wrong++;

                    if (firstX < 0)
                    {
                        firstX = pixel;
                        firstY = row;
                        firstExpected = expected;
                        firstObserved = drawn;
                    }
                }
            }
        }

        Check(wrong == 0,
            "every pixel of the encoded picture is the pixel the machine draws — the encoder is the oracle",
            wrong == 0
                ? $"{Program.Number(compared)} pixels compared, {Program.Number(writes.Length)} writes replayed, "
                  + $"{machine.Video.PaletteWritesDropped} dropped"
                : $"{Program.Number(wrong)} of {Program.Number(compared)} differ — first at ({firstX}, {firstY}): "
                  + $"#{firstObserved:X6} where #{firstExpected:X6} is expected");

        File.WriteAllBytes(Path.Combine(dir, "emulated.ppm"), Ppm(picture.Width, picture.Height, emulated));
        Console.WriteLine($"   ..    wrote {Path.Combine(dir, "emulated.ppm")} — the machine's own picture");

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "conformance PASS" : $"conformance FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>The smallest P6 reader: a magic, three numbers and a raster, no comments.</summary>
    static (int Width, int Height, byte[] Raster) ReadPpm(string path)
    {
        byte[] blob = File.ReadAllBytes(path);

        if (blob.Length < 2 || blob[0] != (byte)'P' || blob[1] != (byte)'6')
        {
            throw new InvalidDataException($"{path}: not a P6 PPM");
        }

        var numbers = new int[3];
        int at = 2;

        for (int number = 0; number < numbers.Length; number++)
        {
            while (at < blob.Length && char.IsWhiteSpace((char)blob[at]))
            {
                at++;
            }

            if (at < blob.Length && blob[at] == (byte)'#')
            {
                while (at < blob.Length && blob[at] != (byte)'\n')
                {
                    at++;
                }

                number--;
                continue;
            }

            int value = 0;

            while (at < blob.Length && blob[at] >= (byte)'0' && blob[at] <= (byte)'9')
            {
                value = (value * 10) + (blob[at] - '0');
                at++;
            }

            numbers[number] = value;
        }

        at++;       // the single whitespace after the maximum value
        var raster = new byte[numbers[0] * numbers[1] * 3];
        Array.Copy(blob, at, raster, 0, raster.Length);
        return (numbers[0], numbers[1], raster);
    }

    static byte[] Ppm(int width, int height, byte[] raster)
    {
        byte[] header = System.Text.Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n");
        var blob = new byte[header.Length + raster.Length];
        header.CopyTo(blob, 0);
        raster.CopyTo(blob, header.Length);
        return blob;
    }

    /// <summary>`"line pixel word"`, the encoder's schedule: one palette write every four pixels.</summary>
    static (int Line, int Pixel, ushort Word)[] ReadPalette(string path)
    {
        var writes = new List<(int, int, ushort)>();

        foreach (string line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            writes.Add((
                int.Parse(parts[0]),
                int.Parse(parts[1]),
                ushort.Parse(parts[2], System.Globalization.NumberStyles.HexNumber)));
        }

        return writes.ToArray();
    }

    // =========================================================================================
    // The design's own arithmetic. Never the model's helper: an expectation taken from the thing
    // under test cannot fail.
    // =========================================================================================

    /// <summary>
    /// The pixel the design's rotation gives for a palette word: the register nibble `0 3 2 1`
    /// encodes the weights `1 8 4 2`, so emitting it as RGB is one left rotation of the nibble
    /// (video.md §4). Written from the sentence.
    /// </summary>
    static ushort Pixel(ushort word)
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

    /// <summary>
    /// The word the raster's step <paramref name="step"/> writes: every step a distinct 12-bit
    /// colour, so a picture that lags one step or holds one step reads as a mismatch and not as a
    /// plausible picture. #350 decision 5 masks the palette latch to $0FFF; a 16-bit word here
    /// would lose its top nibble and repeat steps.
    /// </summary>
    static ushort StepWord(int step) =>
        (ushort)(((step & 0x0F) << 8) | (((step >> 4) & 0x0F) << 4) | (step & 0x0F));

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
    /// The machine, the reset vectors through the ROM, and a program at <c>$0100</c> that seeds the
    /// palette, points the Shifter at a uniform three-plane bitmap and stops — or, for the bus row,
    /// delays and stores one palette word first. The bitmap is colour 7 everywhere: the one register
    /// the rows move.
    /// </summary>
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public Bench(int delay = 0, int nops = 0, byte[]? bitmap = null)
        {
            Machine = new TheST.Machine.Machine();

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);

            const uint baseAddress = 0x000F0000;

            MoveB((byte)((baseAddress >> 16) & 0xFF), 0xFF8201);    // A23–A16
            MoveB((byte)((baseAddress >> 8) & 0xFF), 0xFF8203);     // A15–A8
            MoveB((byte)(baseAddress & 0xFF), 0xFF820D);            // A7–A0

            if (delay > 0)
            {
                // the store the bus row reads: a counted delay, then `$FF824E` takes the red word.
                // The program's clock is the CPU's — 10 clocks a `dbra` — so the loop's count is
                // where the transition lands; the row reports the pixel rather than assuming one.
                _code.Add(0x303C);                                  // move.w #delay,d0
                _code.Add((ushort)delay);
                _code.Add(0x51C8);                                  // loop: dbra d0,loop
                _code.Add(0xFFFE);

                for (int nop = 0; nop < nops; nop++)
                {
                    _code.Add(0x4E71);                              // nop, 4 clocks: one pixel each 4 ticks
                }

                MoveW(RedWord, PaintedRegister);
            }

            _code.Add(0x4E72);                                      // stop #$2700
            _code.Add(0x2700);

            if (bitmap is null)
            {
                Seed(baseAddress);
            }
            else
            {
                bitmap.CopyTo(Machine.Ram.MachineBytes[(int)baseAddress..]);
            }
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

        /// <summary>The instant a raster frame's line starts at.</summary>
        public long LineStart(int frame, int line) => (frame * RasterFrame) + (line * SystemControlUnit.LineTicks);

        /// <summary>One palette latch, at the instant the caller says the bus cycle completes.</summary>
        public void Palette(long instant, int index, ushort value) =>
            Machine.Video.RegisterPalette(instant, index, value, true);

        /// <summary>The window's bitmap: 200 lines of colour 7, four interleaved planes.</summary>
        void Seed(uint baseAddress)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;

            for (int row = 0; row < SystemControlUnit.ActiveLines; row++)
            {
                int line = (int)baseAddress + (row * 160);

                for (int group = 0; group < 20; group++)
                {
                    for (int plane = 0; plane < 3; plane++)         // colour 7: planes 0, 1, 2
                    {
                        ram[line + (group * 8) + (plane * 2)] = 0xFF;
                        ram[line + (group * 8) + (plane * 2) + 1] = 0xFF;
                    }

                    // plane 3 stays clear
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
