#if DEBUG
// ============================================================================================
// check-sound, the block's rows — #160: the committed 250 kHz stereo block, its stamp, the
// PSG/DMA/LMC mix and the run grain (`design/sound-path.md` §2, §5.3, §6; ADR 0018).
//
// **Every expectation below is the design's arithmetic, recomputed here** — never the chip's own
// helper, and never a number read back out of the thing under test:
//
//   1. the grid: 641 024 ÷ 128 = 5 008 entries in the VBL frame, 16-bit signed stereo interleaved, and
//      the stamp is the frame's own first tick (two frames differ by exactly 641 024)
//   2. the PSG's mix: the YM2149's measured 16-level by 3-voice table, normalised to 32 767 for three
//      voices at 15 (#424; Hatari's `volumetable_original`, `sound.c:209-212, 774-786`) — a
//      disabled mixer bit holds the source high (the YM's OR), a level of 0 is silence; the rows
//      transcribe a handful of tuples and the compression of the sum (three singles at 15 add to
//      3 × 17 344 = 52 032 where the measured three-voice table reads 32 767)
//   3. the DMA's mix: a signed byte × 48 — Hatari's `-((256*3/4)/4)/4` with the low-pass's gain 4
//      (`dmaSnd.c:567, 1325-1338`), negated; #424 corrected the byte × 192 the model carried
//      (4× too loud) — held for the divider's period — 639 ÷ 128 = 5 entries at 50 kHz, 40 at 6.25 kHz
//   4. the LMC: volume 2 dB a step from −80 with −1.0 dB absolute, faders, the selector's gate on
//      the PSG only, the two-register mute, and the two 6.8 nF shelves at the measured frequencies
//   5. the run grain: one jump and 5 008 single steps leave the same counters and the same block;
//      the block is state, so a frame of it appends no record
//
// The instants are the chip's: a bus write staged at tick *t* lands a couple of dozen ticks later,
// so no row asserts an absolute instant the harness picked — the rows assert counts, spacings and
// the register state the mix is fed.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class BlockChecks
{
    static int _failures;

    /// <summary>The block's grid, written here as a literal: 128 ticks the entry — 250 kHz.</summary>
    const int EntryTicks = 128;

    /// <summary>
    /// One frame on the machine's 32 MHz timebase, as a literal: 313 lines of 2 048 = 641 024 ticks, the
    /// GSTMCU's VBL period (`research/gstmcu-silicon-implementation.md` §5.3, the owner's 2026-12-06 ruling).
    /// </summary>
    const long FrameTicks = 641_024;

    /// <summary>The mix's units, recomputed here — never asked of the model's constants.</summary>
    /// <summary>One DAC byte's level in the block's units: Hatari's byte × 48 (#424).</summary>
    const int DmaByte = 48;

    /// <summary>One PSG voice at level 15 in the measured table: 34 469 of 65 119 normalised to 32 767.</summary>
    const int VoiceFull = 17344;

    /// <summary>
    /// The YM2149's measured three-voice table at a handful of register levels — transcribed from
    /// the vendor (`hatari/src/includes/ym2149_fixed_vol.h`, Paulo Simoes 2012, through
    /// `sound.c:505-535`'s interpolation and `:700-742, 774-786`'s normalisation to 32 767), never
    /// asked of the model. `(A, B, C, Sample)`: the channels' fixed four-bit levels and the block's
    /// unipolar level for them held high, before the LMC's −1.0 dB (`ZeroDb`).
    /// </summary>
    static readonly (int A, int B, int C, int Sample)[] MeasuredTuples =
    [
        (0, 0, 0, 0),
        (2, 0, 0, 126),
        (11, 0, 0, 3549),
        (15, 0, 0, 17344),
        (15, 15, 0, 27864),
        (12, 12, 12, 13363),
        (14, 14, 14, 25144),
        (15, 15, 15, 32767),
    ];

    /// <summary>The datasheet's 0 dB setting: −1.0 dB absolute (`design/sound-path.md` §5.3).</summary>
    static readonly double ZeroDb = Math.Pow(10.0, -1.0 / 20.0);

    const uint Base = 0x000400;
    const uint LongTop = Base + 0x2000;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("the committed block — #160: the grid and the stamp, the PSG/DMA/LMC mix, and the run grain");
        Console.WriteLine();

        TheGrid();
        ThePsgMix();
        TheDmaMix();
        TheStaleBurstWake();
        TheLmcMix();
        TheRunGrain();

        Console.WriteLine();
        return _failures;
    }

    // ---- 1. the grid and the stamp ---------------------------------------------------------------

    static void TheGrid()
    {
        Console.WriteLine("the grid and the stamp — 5 008 entries in the VBL frame, the first tick and the count");

        Check(FrameTicks / EntryTicks == 5_008 && Sound.BlockEntries == 5_008,
            "641 024 ÷ 128 is exactly 5 008 entries — the grid is the PSG's tick inside the silicon's frame",
            $"{FrameTicks:N0} ticks ÷ {EntryTicks} = {FrameTicks / EntryTicks:N0} entries, `Sound.BlockEntries` {Sound.BlockEntries}");

        var bench = new Bench();
        bench.RunTo(FrameTicks + 500);

        Check(bench.Sound.BlockCount == 5_008 && bench.Sound.Block.Length == 10_016,
            "a completed block is 5 008 entries of 16-bit signed stereo interleaved — 20 032 bytes",
            $"{bench.Sound.Block.Length / 2} entries, {bench.Sound.Block.Length} samples fanned 2 a entry, " +
            $"count {bench.Sound.BlockCount}");

        Check(bench.Sound.BlockFirstTick == 0,
            "its stamp is the frame's first tick — the block and the screen share one frame snapshot",
            $"first tick {bench.Sound.BlockFirstTick}, {bench.Sound.BlockCompletions} block(s) completed");

        long first = bench.Sound.BlockFirstTick;
        bench.RunTo((2 * FrameTicks) + 500);
        long second = bench.Sound.BlockFirstTick;

        Check(second - first == FrameTicks && second == FrameTicks,
            "two frames' stamps differ by exactly one frame — 641 024 ticks",
            $"{first} → {second}, {second - first} tick(s) apart");

        bool silence = true;

        foreach (short sample in bench.Sound.Block)
        {
            silence &= sample == 0;
        }

        Check(silence,
            "and a machine that never sounds still turns the block over: silence is zeros, not a stale frame",
            $"{bench.Sound.BlockCompletions} block(s) completed, every sample 0");

        Check(bench.Sound.BlockEntriesFilled == 0,
            "a silent chip fills its frame in one run at the boundary — no per-entry schedule, no wake a 4 µs",
            $"{bench.Sound.BlockEntriesFilled} of {Sound.BlockEntries} entries filled just past the boundary, " +
            $"{bench.Sound.BlockCompletions} block(s) published and the next one still empty");
        Console.WriteLine();
    }

    // ---- 2. the PSG's mix -------------------------------------------------------------------------

    static void ThePsgMix()
    {
        Console.WriteLine("the PSG's mix — the measured YM2149 three-voice table a channel's level, gated by the mixer and the selector");

        // R7 = $3F: every mixer bit set, so no source toggles and the channels hold their level —
        // the YM's equation ORs a disabled source to 1 (`design/sound-path.md` §3.2). The tuple's
        // expected sample is the measured table's own number (`MeasuredTuples`), never this model's
        // helper and never the linear arithmetic the block used before #424.
        foreach ((int a, int b, int c, int level) in MeasuredTuples)
        {
            var bench = new Bench();
            bench.Microwire(1, 40, 20, 6, 6);
            bench.Register(3_000, 0x07, 0x3F);
            bench.Register(3_100, 0x08, a);
            bench.Register(3_200, 0x09, b);
            bench.Register(3_300, 0x0A, c);
            bench.RunTo(4 * FrameTicks);

            short held = bench.Sound.Block[^2];
            double expected = level * ZeroDb;

            Check(Math.Abs(held - expected) <= 2,
                $"levels {a}/{b}/{c} held high read the measured table's {level:N0}, through the LMC's −1.0 dB",
                $"block holds {held}, {level} × 10^(−1/20) = {expected:N1}" +
                (a == 15 && b == 15 && c == 15
                    ? " — three single voices at 15 add to 3 × 17 344 = 52 032; the measured sum reads 32 767"
                    : string.Empty));
        }

        var envelope = new Bench();
        envelope.Microwire(1, 40, 20, 6, 6);
        envelope.Register(3_000, 0x0B, 0x01);       // EP = 1: one step a 4 µs tick
        envelope.Register(3_010, 0x0C, 0x00);
        envelope.Register(3_020, 0x0D, 0x0B);       // `\---`: decay once, then hold high
        envelope.Register(3_030, 0x07, 0x3F);
        envelope.Register(3_040, 0x08, 0x10);       // channel A takes the envelope's five bits
        envelope.RunTo(4 * FrameTicks);

        short shaped = envelope.Sound.Block[^2];
        double held31 = 17344 * ZeroDb;

        Check(Math.Abs(shaped - held31) <= 2,
            "the envelope at its held position is its five-bit index in the measured table — 31 reads 17 344, as level 15's five-bit code does, through the LMC's −1.0 dB",
            $"block holds {shaped}, 17 344 × 10^(−1/20) = {held31:N1} " +
            $"(position ${envelope.Sound.EnvelopePosition} of the 32…95 loop, level ${envelope.Sound.EnvelopeLevel})");

        var muted = new Bench();
        muted.Microwire(1, 40, 20, 6, 6);
        muted.Register(3_000, 0x07, 0x38);      // tone A enabled: the square toggles at 15.6 kHz
        muted.Register(3_100, 0x00, 0x08);      // TP A = 8
        muted.Register(3_200, 0x08, 0x00);      // and its level is 0
        muted.RunTo(4 * FrameTicks);

        bool zero = true;

        foreach (short sample in muted.Sound.Block)
        {
            zero &= sample == 0;
        }

        Check(zero,
            "and a channel at level 0 contributes nothing — a live toggling square at level 0 is exactly 0",
            $"every sample 0 with the tone running at TP 8 and `R8` = 0 " +
            $"({muted.Sound.ToneToggles(0)} toggle(s) behind it)");
        Console.WriteLine();
    }

    // ---- 3. the DMA's mix --------------------------------------------------------------------------

    static void TheDmaMix()
    {
        Console.WriteLine("the DMA's mix — the latched bytes, held for the divider's period, stereo and mono");

        // The divider's period is a rational (#184): 639.16 ticks at the top rate is 4.993 entries of
        // the block's 128-tick grid, so a held byte's run is the floor or the ceiling of that and the
        // **span** is what is exact — n samples hold a byte for n × period ticks, whatever the entries
        // round to. A row that asserted one run length would be asserting the idealised 8 MHz's 5.0.
        (int Mode, int Hertz, long Ticks)[] rates =
        [
            (3, 50_066, 639),
            (2, 25_033, 1_278),
            (1, 12_517, 2_556),
            (0, 6_258, 5_113),
        ];

        foreach ((int mode, int hertz, long ticks) in rates)
        {
            var bench = Dma(mode);
            int[] changes = Changes(bench.Sound.Block, 0, Sound.BlockEntries);

            int floor = (int)(ticks / EntryTicks);
            bool spacing = changes.Length >= 4;

            for (int index = 1; index < changes.Length && spacing; index++)
            {
                int run = changes[index] - changes[index - 1];

                spacing = run == floor || run == floor + 1;
            }

            long span = changes.Length >= 2 ? changes[^1] - changes[0] : 0;
            long periods = changes.Length - 1;
            bool exactSpan = periods > 0 && Math.Abs(span - (periods * (ticks / (double)EntryTicks))) <= 1;

            Check(spacing && exactSpan,
                $"code {mode} is {hertz:N0} Hz — a word's byte held for {ticks:N0} ticks, i.e. {ticks / (double)EntryTicks:N3} " +
                $"entries: runs of {floor} and {floor + 1}",
                $"{changes.Length} change(s) in the frame, the runs {Spacing(changes)} entries long; " +
                $"{periods:N0} sample(s) span {span} entries = {periods * (ticks / (double)EntryTicks):N1} — the mean is the period, " +
                $"and no run can be the {ticks / EntryTicks}.0 the idealised 8 MHz gave " +
                $"({bench.Sound.SamplesDrained} sample(s) drained over {bench.Sound.WordsLatched} word(s))");
        }

        var stereo = Dma(3);
        int[] stereoChanges = Changes(stereo.Sound.Block, 0, Sound.BlockEntries);
        int first = stereoChanges.Length > 0 ? stereoChanges[0] : -1;

        double expectLeft = -(((sbyte)0x12) * DmaByte) * ZeroDb;
        double expectRight = -(((sbyte)0x34) * DmaByte) * ZeroDb;

        short left = first >= 0 ? stereo.Sound.Block[first * 2] : (short)0;
        short right = first >= 0 ? stereo.Sound.Block[(first * 2) + 1] : (short)0;

        Check(first > 0 && Math.Abs(left - expectLeft) <= 2 && Math.Abs(right - expectRight) <= 2,
            "stereo: the word's high byte is the left channel and its low byte the right, negated at byte × 48",
            $"entry {first} holds left {left}, right {right}; expected {expectLeft:N1} / {expectRight:N1} " +
            "(−b × 48 × 10^(−1/20): 3/4 of a PSG voice, the STE's half-scale table and the DMA low-pass's /4 — Hatari's T3 level and polarity)");

        var mono = Dma(0x80 | 3);
        int[] monoChanges = Changes(mono.Sound.Block, 0, Sound.BlockEntries);
        bool same = true;

        for (int index = 0; index < Sound.BlockEntries; index++)
        {
            same &= mono.Sound.Block[index * 2] == mono.Sound.Block[(index * 2) + 1];
        }

        short high = monoChanges.Length > 0 ? mono.Sound.Block[monoChanges[0] * 2] : (short)0;
        short low = monoChanges.Length > 1 ? mono.Sound.Block[monoChanges[1] * 2] : (short)0;

        Check(same && monoChanges.Length >= 2 && monoChanges[1] - monoChanges[0] == 5
              && Math.Abs(high - expectLeft) <= 2 && Math.Abs(low - expectRight) <= 2,
            "mono: one byte a sample on both channels — `$12` then `$34`, one word's halves in a row",
            monoChanges.Length < 2
                ? $"{monoChanges.Length} change(s) in the frame — the published block carries no sample " +
                  $"(count {mono.Sound.BlockCount}, {mono.Sound.BlockCompletions} block(s) completed)"
                : $"entry {monoChanges[0]} holds {high} and entry {monoChanges[1]} {low}, " +
                  $"{monoChanges[1] - monoChanges[0]} entries apart (the divider's 5); both converters equal at " +
                  $"every entry: {same} ({mono.Sound.WordsLatched} word(s) latched for {mono.Sound.SamplesDrained} sample(s))");

        // The scale in one known byte (#424): a full-scale byte alone, and the number the old
        // byte × 192 read beside it — the /4 the DMA low-pass's gain 4 completes (`dmaSnd.c:567`).
        short known = DmaOnly(volume: 40, selector: 0);
        double expectKnown = -(((sbyte)0x7F) * DmaByte) * ZeroDb;

        Check(Math.Abs(known - expectKnown) <= 2,
            "a full-scale byte alone reads byte × 48 through the LMC — the scale #424 corrected from byte × 192",
            $"block holds {known} for `$7F`: 127 × 48 × 10^(−1/20) = {expectKnown:N1}; " +
            $"the old 127 × 192 × 10^(−1/20) read {-(((sbyte)0x7F) * 192) * ZeroDb:N1} (4×)");
        Console.WriteLine();
    }

    /// <summary>The check's four words played at a rate, one frame run; the block read is frame 0's.</summary>
    static Bench Dma(int mode)
    {
        var bench = new Bench();
        bench.Microwire(0, 40, 20, 6, 6);       // the selector `OPEN`: nothing passes but the DMA
        bench.Poke(Base, 0x1234);
        bench.Poke(Base + 2, 0x5678);
        bench.Poke(Base + 4, 0x9ABC);
        bench.Poke(Base + 6, 0xDEF0);
        bench.Mode(2_000, mode);
        bench.Program(2_100, Base, LongTop);
        bench.Enable(2_500);
        bench.RunTo(FrameTicks);
        return bench;
    }

    // ---- 3b. the stale burst cursor (#434) ---------------------------------------------------------

    /// <summary>
    /// #434: the SCU's wake loop with sound enabled and a burst's `RDY` record still in the ring.
    /// `_rdySeq` and `_grantSeq` are only advanced by `ConsumeGrantChain`, whose first line returns
    /// while no FIFO is published; `HasRecordAfter` ignores Instant, so a stale cursor keeps the
    /// awaiter completed and the loop spins synchronously at one instant (Engine.Run never returns,
    /// MachineHost's gate stays held). The frame runs on a worker with a wall timeout because the
    /// failing shape hangs instead of printing a red row.
    /// </summary>
    static void TheStaleBurstWake()
    {
        Console.WriteLine("the stale burst cursor — #434: sound on with no burst in flight, RDY behind the ring");

        var bench = new Bench();
        bench.Microwire(0, 40, 20, 6, 6);
        bench.Poke(Base, 0x1234);
        bench.Poke(Base + 2, 0x5678);
        bench.Mode(2_000, 3);
        bench.Program(2_100, Base, LongTop);

        // One RDY edge left in the ring while the SCU holds no FIFO: its cursor never moved
        // (`ConsumeGrantChain` returns early), so `HasRecordAfter(_rdySeq)` is already true. The
        // live dump's own pair: `_rdySeq` 709 326 182, newest RDY Seq 709 326 203, `_burstFifo` null.
        bench.Engine.Write(bench.Machine.SystemControlUnit, 0, Wires.DiskReady, 0xFFFF, 0x0001);

        bench.Enable(2_500);

        bool finished = Task.Run(() => bench.RunTo(FrameTicks)).Wait(TimeSpan.FromSeconds(2));
        long machineTime = bench.Engine.MachineTime;
        long wakeLoops = bench.Machine.SystemControlUnit.WakeLoops;
        long events = bench.Machine.SystemControlUnit.Events;

        Check(finished && machineTime == FrameTicks && wakeLoops > 0 && events > 0,
            "the frame completes with sound on and no burst in flight — the stale RDY cursor cannot complete the await",
            finished
                ? $"MachineTime {machineTime:N0} of {FrameTicks:N0}, WakeLoops {wakeLoops:N0}, Events {events:N0}, " +
                  $"{bench.Engine.Log(Wires.DiskReady).Count} RDY record(s)"
                : $"no return within 2 s — the SCU spun on its stale RDY cursor " +
                  $"(WakeLoops {wakeLoops:N0}, MachineTime {machineTime:N0} of {FrameTicks:N0})");
        Console.WriteLine();
    }

    // ---- 4. the LMC's mix --------------------------------------------------------------------------

    static void TheLmcMix()
    {
        Console.WriteLine("the LMC's mix — the volume ladder, the selector's gate, the mute and the 6.8 nF shelves");

        short loud = Level(volume: 40);
        short quiet = Level(volume: 20);

        Check(Math.Abs(loud - (VoiceFull * ZeroDb)) <= 2
              && Math.Abs(quiet - (VoiceFull * Math.Pow(10.0, -41.0 / 20.0))) <= 2
              && Math.Abs(((double)loud / quiet) - 100.0) < 1.0,
            "code 40 (0 dB) against code 20 (−40 dB) is a factor of 100 in amplitude — 20 steps of 2 dB",
            $"{loud} against {quiet}, ratio {(double)loud / quiet:N1}; the ladder's own values " +
            $"{VoiceFull * ZeroDb:N1} and {VoiceFull * Math.Pow(10.0, -41.0 / 20.0):N1} (one voice at level 15 = 17 344)");

        var mute = new Bench();
        mute.Microwire(0, 0, 0, 6, 6);              // selector `OPEN`, volume −80: the datasheet's mute
        mute.Register(3_000, 0x07, 0x3F);
        mute.Register(3_200, 0x08, 15);
        mute.RunTo(4 * FrameTicks);

        Check(mute.Sound.LmcMuted && mute.Sound.Block[^2] == 0,
            "volume −80 with the selector `OPEN` is 100 dB on the PSG — and the PSG's path is cut, not attenuated",
            $"muted {mute.Sound.LmcMuted}, block {mute.Sound.Block[^2]}, selector {mute.Sound.LmcInput}");

        var cut = new Bench();
        cut.Microwire(2, 40, 20, 6, 6);             // selector INPUT2 at 0 dB
        cut.Register(3_000, 0x07, 0x3F);
        cut.Register(3_200, 0x08, 15);
        cut.RunTo(4 * FrameTicks);

        Check(!cut.Sound.LmcPsgPasses && cut.Sound.Block[^2] == 0,
            "and `INPUT2` cuts the PSG at full volume — Atari's own way to silence it",
            $"selector {cut.Sound.LmcInput}, block {cut.Sound.Block[^2]} with the volume at 0 dB");

        short dma = DmaOnly(volume: 0, selector: 0);

        Check(dma != 0,
            "the mute is the PSG's recipe, not the DMA's — the DAC path stays at the volume's 80 dB",
            $"the DMA's own sample at volume −80 is {dma} (127 × 48 × 10^(−81/20) = " +
            $"{-(((sbyte)0x7F) * DmaByte) * Math.Pow(10.0, -81.0 / 20.0):N1})");

        // The two front faders are the two channels': right front is function 4, left front 5.
        var faders = new Bench();
        faders.Microwire(1, 40, 20, 6, 6, leftFader: 10);
        faders.Register(3_000, 0x07, 0x3F);
        faders.Register(3_200, 0x08, 15);
        faders.RunTo(4 * FrameTicks);

        short near = faders.Sound.Block[^2];
        short far = faders.Sound.Block[^1];
        double leftDb = VoiceFull * Math.Pow(10.0, -21.0 / 20.0);

        Check(Math.Abs(near - leftDb) <= 2 && Math.Abs(far - (VoiceFull * ZeroDb)) <= 2,
            "the front faders are the channels': left at −20 dB reads a tenth of right at 0 dB",
            $"left {near} (function 5 at code 10, expected {leftDb:N1}), " +
            $"right {far} (function 4 at code 20, expected {VoiceFull * ZeroDb:N1})");

        // The low shelf's asymptote: +12 dB at DC is exactly ×4 — the boost, recomputed from the
        // 2 dB ladder, not read from the model's coefficient.
        var bass = new Bench();
        bass.Microwire(1, 40, 20, 12, 6);
        bass.Register(3_000, 0x07, 0x3F);
        bass.Register(3_200, 0x08, 11);
        bass.RunTo(8 * FrameTicks);

        double level = 3549 * ZeroDb;                  // 3 162.8: level 11's measured entry through the LMC's volume
        double measured = 20.0 * Math.Log10(bass.Sound.Block[^2] / level);

        Check(Math.Abs(measured - 12.0) < 0.3,
            "bass at +12 dB lifts a DC level by 4 — the low shelf's own asymptote, 10^(12/20)",
            $"block {bass.Sound.Block[^2]} for an input of {level:N1}: {measured:N2} dB against the shelf's 12.00 " +
            "(the residue is the Q16 filter's rounding bias through a pole at 0.9964)");

        ToneAt(5_000, 25, -6.5);
        ToneAt(12_500, 10, -2.0);
        Console.WriteLine();
    }

    /// <summary>One DC PSG level through the LMC at a given master volume; the block's settled sample.</summary>
    static short Level(int volume)
    {
        var bench = new Bench();
        bench.Microwire(1, volume, 20, 6, 6);
        bench.Register(3_000, 0x07, 0x3F);
        bench.Register(3_200, 0x08, 15);
        bench.RunTo(4 * FrameTicks);
        return bench.Sound.Block[^2];
    }

    /// <summary>The DMA's byte alone, through the LMC at the given volume and selector.</summary>
    static short DmaOnly(int volume, int selector)
    {
        var bench = new Bench();
        bench.Microwire(selector, volume, 20, 6, 6);
        bench.Poke(Base, 0x007F);
        bench.Mode(2_000, 3);
        bench.Program(2_100, Base, LongTop);
        bench.Enable(2_500);
        bench.RunTo(FrameTicks);

        // the first entry the byte makes, on the right channel — the word's low byte is the DMA's
        int[] changes = Changes(bench.Sound.Block, 1, Sound.BlockEntries);
        return changes.Length > 0 ? bench.Sound.Block[(changes[0] * 2) + 1] : (short)0;
    }

    /// <summary>
    /// A PSG square at <paramref name="hertz"/> — TP <paramref name="period"/> is 2 MHz ÷ (16 × TP) —
    /// through the treble shelf at +12 dB against the flat run, measured on the fundamental's bin.
    /// The ratio is the shelf's own response: the two runs share the same input, so the input's
    /// spectrum cancels out of the measurement.
    /// </summary>
    static void ToneAt(int hertz, int period, double expectedDb)
    {
        double flat = Square(hertz, period, treble: 6);
        double boosted = Square(hertz, period, treble: 12);
        double measured = 20.0 * Math.Log10(boosted / flat);
        double expected = TrebleResponse(12.0, hertz);

        Check(Math.Abs(measured - expected) < 0.6,
            $"at {hertz:N0} Hz the +12 dB treble shelf measures {measured:N1} dB — the 6.8 nF corner's own response",
            $"boosted/flat amplitude {boosted:N1} / {flat:N1} at bin {hertz / 50}: " +
            $"{measured:N1} dB measured, {expected:N1} dB from the shelf's transfer function " +
            $"(corner 10 176.1 Hz, {expectedDb:N1} dB of the ±12)");
    }

    /// <summary>The fundamental's amplitude of one frame of a PSG square, through the tone at a code.</summary>
    static double Square(int hertz, int period, int treble)
    {
        var bench = new Bench();
        bench.Microwire(1, 40, 20, 6, treble);
        bench.Register(3_000, 0x07, 0x38);          // tone A enabled, every noise source disabled
        bench.Register(3_100, 0x00, period & 0xFF);
        bench.Register(3_110, 0x01, (period >> 8) & 0x0F);
        // Level 11 (its measured entry 3 549, a ±1 775 swing): level 15's ±8 672 swing through the
        // +12 dB shelf would cross the block's 16-bit clamp, and a clipped ratio is no shelf response.
        bench.Register(3_200, 0x08, 0x0B);
        bench.RunTo(4 * FrameTicks);
        return Fundamental(bench.Sound.Block, 0, hertz / 50, Sound.BlockEntries);
    }

    /// <summary>
    /// The amplitude of one DFT bin of the frame — one cycle of the bin is a whole frame, so a
    /// frequency that is a multiple of 50 Hz lands on it exactly and no window is needed.
    /// </summary>
    static double Fundamental(ReadOnlySpan<short> block, int channel, int bin, int entries)
    {
        double real = 0.0;
        double imaginary = 0.0;

        for (int index = 0; index < entries; index++)
        {
            double angle = -2.0 * Math.PI * bin * index / entries;
            double value = block[(index * 2) + channel];

            real += value * Math.Cos(angle);
            imaginary += value * Math.Sin(angle);
        }

        return 2.0 * Math.Sqrt((real * real) + (imaginary * imaginary)) / entries;
    }

    /// <summary>
    /// The high shelf's magnitude response at <paramref name="hertz"/>, from the design's own shape:
    /// Hatari's first-order section, the board's 10 176.1 Hz inflection corner, the 2 dB ladder's gain.
    /// Recomputed here rather than read from the model, so a wrong coefficient cannot pass.
    /// </summary>
    static double TrebleResponse(double gainDb, double hertz)
    {
        const double Corner = 10_176.1;
        const double Rate = 250_000.0;

        double magnitude = Math.Pow(10.0, gainDb / 20.0);
        double t = Math.Tan(Math.PI * Corner / Rate);
        double a1 = (t - 1.0) / (t + 1.0);
        double b0 = 1.0 + (((1.0 - a1) * (magnitude - 1.0)) / 2.0);
        double b1 = a1 + (((a1 - 1.0) * (magnitude - 1.0)) / 2.0);

        double w = 2.0 * Math.PI * hertz / Rate;
        double cos = Math.Cos(w);
        double sin = Math.Sin(w);

        double nr = b0 + (b1 * cos);
        double ni = -b1 * sin;
        double dr = 1.0 + (a1 * cos);
        double di = -a1 * sin;

        return 20.0 * Math.Log10(Math.Sqrt((nr * nr) + (ni * ni)) / Math.Sqrt((dr * dr) + (di * di)));
    }

    // ---- 5. the run grain --------------------------------------------------------------------------

    static void TheRunGrain()
    {
        Console.WriteLine("the run grain — one jump against single steps, the mid-frame write, and no record");

        // The bulk path and the step path, held against each other: a silent chip (the bulk path) run
        // in one jump against the same script stepped entry by entry.
        long end = 3 * FrameTicks + (17 * EntryTicks);

        var jump = QuietBench();
        jump.Launch();
        jump.Engine.Run(end);
        jump.Sound.AdvanceTo(end);

        var steps = QuietBench();
        steps.Launch();

        for (long instant = EntryTicks; instant <= end; instant += EntryTicks)
        {
            steps.Engine.Run(instant);
            steps.Sound.AdvanceTo(instant);
        }

        Check(jump.Sound.ToneToggles(0) == steps.Sound.ToneToggles(0)
              && jump.Sound.NoiseShifts == steps.Sound.NoiseShifts
              && jump.Sound.EnvelopePosition == steps.Sound.EnvelopePosition
              && jump.Sound.NoiseRegister == steps.Sound.NoiseRegister,
            "one 1 920 017-tick jump and 15 000 single steps leave the same counters — the division is the counter",
            $"toggles {jump.Sound.ToneToggles(0)} / {steps.Sound.ToneToggles(0)}, noise shifts " +
            $"{jump.Sound.NoiseShifts} / {steps.Sound.NoiseShifts}, envelope position " +
            $"{jump.Sound.EnvelopePosition} / {steps.Sound.EnvelopePosition}");

        // And with the mix live: the same block whichever way the clock is delivered.
        var oneGo = LiveBench();
        oneGo.Launch();
        oneGo.Engine.Run(3 * FrameTicks);
        oneGo.Sound.AdvanceTo(3 * FrameTicks);

        var piecewise = LiveBench();
        piecewise.Launch();

        for (long instant = EntryTicks; instant <= 3 * FrameTicks; instant += 4_096)
        {
            piecewise.Engine.Run(instant);
            piecewise.Sound.AdvanceTo(instant);
        }

        piecewise.Engine.Run(3 * FrameTicks);
        piecewise.Sound.AdvanceTo(3 * FrameTicks);

        Check(SameBlock(oneGo.Sound.Block, piecewise.Sound.Block, Sound.BlockEntries),
            "and a live mix is the same block stepped in 4 096-tick pieces — the fill is arithmetic, not a schedule",
            $"{Differing(oneGo.Sound.Block, piecewise.Sound.Block, Sound.BlockEntries)} of {Sound.BlockEntries} " +
            "entries differ between the one-jump and the piecewise run");

        // The run fills as the clock moves: with the sample clock waking the chip, half a frame in,
        // half the entries are there.
        var live = new Bench();
        live.Microwire(0, 40, 20, 6, 6);
        live.Poke(Base, 0x1234);
        live.Mode(2_000, 3);
        live.Program(2_100, Base, LongTop);
        live.Enable(2_500);
        live.RunTo(FrameTicks + (FrameTicks / 2));

        Check(live.Sound.BlockEntriesFilled is > 2_400 and <= 2_508,
            "a sounding chip has half its frame filled at half past the boundary — the run, not a schedule of entries",
            $"{live.Sound.BlockEntriesFilled} of {Sound.BlockEntries} entries filled at {FrameTicks + (FrameTicks / 2)} " +
            $"({(FrameTicks + (FrameTicks / 2)) / EntryTicks - Sound.BlockEntries} entries into the frame)");

        // A mid-frame register write lands on the entry it happened at, never before it.
        var written = new Bench();
        written.Microwire(1, 40, 20, 6, 6);
        written.Register(3_000, 0x07, 0x3F);
        written.Register(3_000, 0x08, 0x00);
        written.Register(FrameTicks + 320_000, 0x08, 15);
        written.RunTo(2 * FrameTicks);

        int change = Changes(written.Sound.Block, 0, Sound.BlockEntries).FirstOrDefault(-1);
        int at = (int)(320_000 / EntryTicks);

        Check(change > 0 && Math.Abs(change - at) <= 4 && written.Sound.Block[^2] != 0,
            "a mid-frame `R8` write reaches the block at its own entry — the fill never runs past a write",
            $"the block changes at entry {change} (the write at tick 320 000 is entry {at}), " +
            $"settling at {written.Sound.Block[^2]}");

        // The block is state: a frame of it appends no record on either of the channels the chip writes.
        var quiet = new Bench();
        quiet.Microwire(1, 40, 20, 6, 6);
        quiet.Register(3_000, 0x07, 0x3F);
        quiet.Register(3_200, 0x08, 15);
        quiet.RunTo(FrameTicks);
        int requests = quiet.Engine.Log(Wires.SoundRequest).Count;
        int microwire = quiet.Engine.Log(Sound.MicrowireLog).Count;
        long filled = quiet.Sound.BlockCompletions;

        quiet.RunTo(3 * FrameTicks);

        Check(quiet.Engine.Log(Wires.SoundRequest).Count == requests
              && quiet.Engine.Log(Sound.MicrowireLog).Count == microwire
              && quiet.Sound.BlockCompletions == filled + 2,
            "two frames of block — 10 016 entries — append no record: the block is state, like Video's screen",
            $"`SREQ` records {requests} → {quiet.Engine.Log(Wires.SoundRequest).Count}, " +
            $"Microwire {microwire} → {quiet.Engine.Log(Sound.MicrowireLog).Count}, " +
            $"blocks {filled} → {quiet.Sound.BlockCompletions}");
        Console.WriteLine();
    }

    // ---- the check's own helpers -------------------------------------------------------------------

    static int[] Changes(ReadOnlySpan<short> block, int channel, int entries)
    {
        var changes = new List<int>();

        for (int index = 1; index < entries; index++)
        {
            if (block[(index * 2) + channel] != block[((index - 1) * 2) + channel])
            {
                changes.Add(index);
            }
        }

        return [.. changes];
    }

    static string Spacing(int[] changes)
    {
        var text = new System.Text.StringBuilder();

        for (int index = 1; index < changes.Length && index <= 4; index++)
        {
            text.Append(index == 1 ? $"{changes[0]}" : $", {changes[index - 1] - changes[index - 2]}");
        }

        return text.ToString();
    }

    static bool SameBlock(ReadOnlySpan<short> left, ReadOnlySpan<short> right, int entries) =>
        Differing(left, right, entries) == 0;

    static int Differing(ReadOnlySpan<short> left, ReadOnlySpan<short> right, int entries)
    {
        int differing = 0;

        for (int index = 0; index < entries * 2; index++)
        {
            if (left[index] != right[index])
            {
                differing++;
            }
        }

        return differing;
    }

    /// <summary>A silent machine whose counters still run — the bulk path's own script.</summary>
    static Bench QuietBench()
    {
        var bench = new Bench();
        bench.Register(3_000, 0x00, 0x1C);          // TP A = 284, but the level stays 0: the chip is quiet
        bench.Register(3_010, 0x01, 0x01);
        bench.Register(3_020, 0x0B, 0x01);          // EP = 1
        bench.Register(3_030, 0x0D, 0x08);          // `\\\\`
        bench.Register(3_040, 0x06, 0x03);          // NP = 3
        return bench;
    }

    /// <summary>A machine with one channel sounding — the step path's own script.</summary>
    static Bench LiveBench()
    {
        var bench = new Bench();
        bench.Microwire(1, 40, 20, 6, 6);
        bench.Register(2_000, 0x07, 0x38);          // tone A on, the noise sources off
        bench.Register(2_100, 0x00, 0x08);          // TP A = 8: a 15.6 kHz square
        bench.Register(2_200, 0x08, 0x0F);
        return bench;
    }

    // ---- the bench ---------------------------------------------------------------------------------

    /// <summary>
    /// One machine with the System Control Unit and Sound launched, a bus driver and a script staged
    /// before the run — the driver walks a live enumerator, so a step added after `Launch` never runs.
    /// </summary>
    sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal Bench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
            // #408 re-base: after /RESET the field is the 60 Hz one (263 × 2 032 = 534 416 ticks);
            // these rows assert the 50 Hz field (313 × 2 048 = 641 024, 5 008 entries), so they
            // select it as software does, before the machine starts.
            Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
            Machine.SystemControlUnit.Launch();
            Machine.Sound.Launch();
        }

        internal MachineModel Machine { get; }

        internal Engine Engine => Machine.Engine;

        internal Sound Sound => Machine.Sound;

        internal void Write(long at, uint address, int value) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, (ushort)value));

        /// <summary>`SCNTL`, with the repeat bit: the requester's channel.</summary>
        internal void Enable(long at, bool repeat = false) => Write(at, 0xFF8901, repeat ? 0x03 : 0x01);

        /// <summary>`SAMPMOD`'s byte — the rate in bits 0–1, mono in bit 7.</summary>
        internal void Mode(long at, int mode) => Write(at, 0xFF8921, mode);

        /// <summary>The six stores a frame needs: base high/mid/low, then top high/mid/low.</summary>
        internal void Program(long at, uint baseAddress, uint topAddress)
        {
            Write(at, 0xFF8903, (int)((baseAddress >> 16) & 0xFF));
            Write(at + 1, 0xFF8905, (int)((baseAddress >> 8) & 0xFF));
            Write(at + 2, 0xFF8907, (int)(baseAddress & 0xFE));
            Write(at + 3, 0xFF890F, (int)((topAddress >> 16) & 0xFF));
            Write(at + 4, 0xFF8911, (int)((topAddress >> 8) & 0xFF));
            Write(at + 5, 0xFF8913, (int)(topAddress & 0xFE));
        }

        /// <summary>One PSG register: the select, then the data one tick later — both are byte stores.</summary>
        internal void Register(long at, int register, int value)
        {
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, 0xFF8800, (ushort)register, Byte: true));
            _steps.Add(new WorkloadDriver.Step(at + 1, WorkloadDriver.StepKind.Write, 0xFF8802, (ushort)value, Byte: true));
        }

        /// <summary>A word in the DMA's frame — the byte the split will be judged on.</summary>
        internal void Poke(uint address, int word)
        {
            Machine.Ram.MachineBytes[(int)(address & 0xFFFFF)] = (byte)(word >> 8);
            Machine.Ram.MachineBytes[(int)((address + 1) & 0xFFFFF)] = (byte)word;
        }

        /// <summary>
        /// The LMC's five wired settings as Microwire frames: the mask first (an idle link), then one
        /// frame a function, 700 ticks apart — the latch is at 352, so nothing overlaps. The two front
        /// faders are separate functions (4 right, 5 left) and default to the same code.
        /// </summary>
        internal void Microwire(int selector, int volume, int fader, int bass, int treble, int? leftFader = null)
        {
            Write(100, 0xFF8924, 0x0FFE);

            long at = 200;

            (int Function, int Value)[] frames =
            [
                (0, selector),
                (3, volume),
                (4, fader),
                (5, leftFader ?? fader),
                (1, bass),
                (2, treble),
            ];

            foreach ((int function, int value) in frames)
            {
                // TOS's own shape (`dmasound.c:157`): the command in bits 11..1 and the stop bit in bit 0,
                // which the mask clears — a word written as the bare command is one bit short of the LMC (#291).
                Write(at, 0xFF8922, (((2 << 9) | (function << 6) | value) << 1) | 0x0001);
                at += 700;
            }
        }

        /// <summary>Starts the driver's script without running the clock — a row that drives `AdvanceTo` itself.</summary>
        internal void Launch()
        {
            if (_launched)
            {
                return;
            }

            _driver.Launch();
            _launched = true;
        }

        internal void RunTo(long instant)
        {
            Launch();
            Machine.Engine.Run(instant);
        }
    }

    // ---- the verdict -------------------------------------------------------------------------------

    static void Check(bool condition, string what, string detail)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what} — {detail}");
    }
}
#endif
