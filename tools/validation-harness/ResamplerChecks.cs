// ============================================================================================
// check-resampler — #184: the host seam. The committed block resampled to the device's rate, and a
// slow host's overrun dropped, resynchronised and counted.
//
// The block is 250 000 entries a second of machine time (one entry a PSG tick, both rasters), 16-bit
// signed stereo interleaved. `BlockResampler` (TheST.Emulator/Audio) converts it with Hatari's own
// expression — `FreqRatio = ((int64_t)rate << 32) / nAudioFrequency`, `hatari/src/sound.c` — and the
// rows below are that sentence and the drop's:
//
//   1. the ratio: 250 000 ÷ 44 100 is 5.6689 entries an output sample, in 32.32; a 5 008-entry block
//      produces 884 samples (⌊5 007 × 2³² ÷ step⌋ + 1), and 48 000 Hz produces 962.
//   2. a DC block stays DC — the interpolation is the wire where the signal does not move.
//   3. a ramp interpolates linearly: output j sits at entry position j × step and reads 5 × that.
//   4. the drop: a host that takes nothing for two frames makes the second block overrun; the
//      backlog is dropped, the cursor resynchronised, and the event counted and named — never a
//      silent gap, and never a block played a frame late.
//   5. a host keeping pace never drops — the same five frames drain one block a frame.
//
// No machine, no clock, no image: this is the Emulator's own type, and every expectation is
// recomputed here from the literals rather than asked of the model.
// ============================================================================================

using TheST.Emulator.Audio;

namespace TheST.Harness;

internal static class ResamplerChecks
{
    static int _failures;

    const int BlockRate = 250_000;

    /// <summary>The colour raster's block: 5 008 entries of 641 024 ÷ 128 (#184).</summary>
    const int ColourEntries = 5_008;

    /// <summary>The SM124's: 3 507 entries of 448 896 ÷ 128.</summary>
    const int MonoEntries = 3_507;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-resampler — #184: the host seam, its ratio and its counted drop");
        Console.WriteLine();

        TheRatio();
        ConstantIsTheWire();
        ARampInterpolates();
        ASlowHostDrops();
        AHostInStepNeverDrops();
        BothRasters();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "resampler PASS — 250 000 Hz to the device's rate, and a slow host's drop counted"
            : $"resampler FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the ratio --------------------------------------------------------------------------

    static void TheRatio()
    {
        Console.WriteLine("the ratio — Hatari's `FreqRatio`, 250 000 ÷ the device's rate in 32.32");

        (int Host, long Step, int Expected)[] rates =
        [
            (44_100, ((long)BlockRate << 32) / 44_100, 884),
            (48_000, ((long)BlockRate << 32) / 48_000, 962),
        ];

        foreach ((int host, long step, int expected) in rates)
        {
            var resampler = new BlockResampler(host);
            short[] block = Dc(ColourEntries, 1_234);

            resampler.Push(0, block, ColourEntries);

            long computed = (((long)(ColourEntries - 1)) << 32) / step + 1;

            Check(resampler.Produced == expected && computed == expected,
                $"{host:N0} Hz: a {ColourEntries:N0}-entry block is {expected:N0} output samples at {step / 4_294_967_296.0:N4} entries each",
                $"Produced {resampler.Produced:N0}; ⌊{ColourEntries - 1:N0} × 2³² ÷ (⌊250 000 × 2³² ÷ {host:N0}⌋ = {step:N0})⌋ + 1 = " +
                $"{computed:N0} (5.6689 entries a sample at 44 100 Hz)");
        }

        Console.WriteLine();
    }

    // ---- 2. a constant block --------------------------------------------------------------------

    static void ConstantIsTheWire()
    {
        Console.WriteLine("a DC block — the interpolation is the wire where the signal does not move");

        var resampler = new BlockResampler(44_100);
        short[] block = Dc(ColourEntries, -7_654);

        resampler.Push(0, block, ColourEntries);

        short[] output = new short[2];
        bool constant = resampler.Pending > 0;
        int first = -1;

        for (int index = 0; index < resampler.Pending; index++)
        {
            resampler.Read(output);

            constant &= output[0] == -7_654 && output[1] == -7_654;

            if (first < 0)
            {
                first = output[0];
            }
        }

        Check(constant,
            "a constant −7 654 both channels resamples to −7 654 on every output sample",
            $"{resampler.Pending:N0} sample(s) read, the first {first}, every one equal on both channels");

        Console.WriteLine();
    }

    // ---- 3. a ramp -----------------------------------------------------------------------------

    static void ARampInterpolates()
    {
        Console.WriteLine("a ramp — output j sits at entry position j × step, and reads 5 × that");

        var resampler = new BlockResampler(44_100);
        short[] block = new short[ColourEntries * 2];

        for (int index = 0; index < ColourEntries; index++)
        {
            block[index * 2] = (short)(5 * index);
            block[(index * 2) + 1] = (short)(5 * index);
        }

        long step = ((long)BlockRate << 32) / 44_100;
        resampler.Push(0, block, ColourEntries);

        short[] output = new short[2];
        bool linear = resampler.Pending > 0;
        int worst = 0;
        long position = 0;

        for (int index = 0; index < resampler.Pending; index++)
        {
            resampler.Read(output);

            long expected = (5 * position) >> 32;
            int delta = (int)Math.Abs(output[0] - expected);

            worst = Math.Max(worst, delta);
            linear &= delta <= 1;

            position += step;
        }

        Check(linear,
            "every interpolated sample is the ramp's value at its own position, within the 32.32 truncation",
            $"{resampler.Pending:N0} sample(s), the worst deviation {worst} of one unit " +
            $"(entry 0 → 0, entry {ColourEntries - 1:N0} → {5 * (ColourEntries - 1):N0})");

        Console.WriteLine();
    }

    // ---- 4. the drop ---------------------------------------------------------------------------

    static void ASlowHostDrops()
    {
        Console.WriteLine("a slow host — the block that overruns is dropped, resynchronised and counted");

        var resampler = new BlockResampler(44_100);
        short[] block = Dc(ColourEntries, 1_000);

        long firstSamples = 884;

        resampler.Push(0, block, ColourEntries);
        resampler.Push(641_024, block, ColourEntries);

        Check(resampler.Drops == 1 && resampler.DroppedSamples == firstSamples
              && resampler.Pending is 883 or 884,
            "two frames with nothing consumed: the second block overran once and the ring holds only it",
            $"{resampler.Drops:N0} drop(s), {resampler.Pending:N0} sample(s) pending " +
            $"({resampler.DroppedSamples:N0} dropped — the first block's 884 — and the second's own 883, " +
            $"one fewer because the phase carried through its first entry), the sentence: \"{resampler.LastDrop}\"");

        Check(resampler.LastDropTick == 641_024 && resampler.LastDrop is not null
              && resampler.LastDrop.Contains("resynchronised", StringComparison.Ordinal)
              && resampler.LastDrop.Contains("884", StringComparison.Ordinal),
            "and the event is named: the block's tick, the count and the resync are in its sentence",
            $"LastDropTick {resampler.LastDropTick:N0} — \"{resampler.LastDrop}\"");

        // The host catches up: the ring drains, and nothing more is dropped while it keeps pace.
        long drained = resampler.Pending;
        resampler.Consume(resampler.Pending);

        long produced = resampler.Produced;

        resampler.Push(1_282_048, block, ColourEntries);

        Check(resampler.Drops == 1 && resampler.Pending is 883 or 884 && resampler.Consumed == drained,
            "a host that drains the ring loses nothing further — the next block is 883 or 884 samples again",
            $"pending {resampler.Pending:N0}, drops {resampler.Drops:N0}, consumed {resampler.Consumed:N0} of " +
            $"{produced:N0} produced; the count alternates by one because the 32.32 phase carries");

        Console.WriteLine();
    }

    // ---- 5. a host in step ---------------------------------------------------------------------

    static void AHostInStepNeverDrops()
    {
        Console.WriteLine("a host in step — five frames, one block a frame, and not one drop");

        var resampler = new BlockResampler(48_000);
        short[] block = Dc(ColourEntries, 300);

        for (int frame = 0; frame < 5; frame++)
        {
            resampler.Push(frame * 641_024, block, ColourEntries);
            resampler.Consume(resampler.Pending);
        }

        Check(resampler.Drops == 0 && resampler.Consumed == resampler.Produced
              && Math.Abs(resampler.Produced - (5 * 962)) <= 5,
            "five 5 008-entry blocks at 48 000 Hz: 4 808 samples, all taken, no overrun",
            $"produced {resampler.Produced:N0} (5 × 5 008 entries ÷ 5.2083 = 4 807.7 samples, so a block is 961 or 962 and " +
            $"five are 4 808; 5 × 962 = {5 * 962:N0} is the ceiling), consumed {resampler.Consumed:N0}, " +
            $"pending {resampler.Pending:N0}, {resampler.Drops:N0} drop(s), LastDrop {(resampler.LastDrop is null ? "null" : resampler.LastDrop)}");

        Console.WriteLine();
    }

    // ---- 6. both rasters -----------------------------------------------------------------------

    static void BothRasters()
    {
        Console.WriteLine("both rasters — the block's count is the raster's, and the resampler never reads past it");

        var resampler = new BlockResampler(44_100);
        short[] block = Dc(ColourEntries, 900);

        long colour = (((long)(ColourEntries - 1)) << 32) / (((long)BlockRate << 32) / 44_100) + 1;
        long mono = (((long)(MonoEntries - 1)) << 32) / (((long)BlockRate << 32) / 44_100) + 1;

        resampler.Push(0, block, ColourEntries);
        long colourProduced = resampler.Produced;

        resampler.Consume(resampler.Pending);
        resampler.Push(641_024, block, MonoEntries);

        long monoProduced = resampler.Produced - colourProduced;

        Check(colourProduced == colour && Math.Abs(monoProduced - mono) <= 1,
            $"5 008 entries give {colour:N0} samples at 44 100 Hz and the SM124's 3 507 give {mono:N0} ± 1",
            $"{colourProduced:N0} after the colour block, {monoProduced:N0} after the mono one " +
            $"(⌊5 007 × 2³² ÷ step⌋ + 1 and ⌊3 506 × 2³² ÷ step⌋ + 1; the header carries the count — " +
            $"nothing here assumes a frame's length)");

        Console.WriteLine();
    }

    // ---- the block's own shapes ----------------------------------------------------------------

    static short[] Dc(int entries, short value)
    {
        short[] block = new short[entries * BlockResampler.ChannelCount];

        for (int index = 0; index < block.Length; index++)
        {
            block[index] = value;
        }

        return block;
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
