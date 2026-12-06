#if DEBUG
// ============================================================================================
// check-sound, the requester's rows — #158: SREQ, the four-word FIFO, the sample clock, the byte
// split and the held latches (`design/sound-path.md` §4, §6.1).
//
// **Every expectation below is the design's arithmetic, recomputed here** — never the chip's own
// helper, and never an instant the harness picked:
//
//   1. `SREQ` is a level — "not full" — and one four-word grant fills the FIFO, so it deasserts
//      (`shifter.h:56`, `DIGITAL_SOUND_BUFFER_LEN = 4`; Hatari's eight bytes, `dmaSnd.c:117`)
//   2. the sample clock is `SCLK` ÷ 160/320/640/1 280 = 50/25/12.5/6.25 kHz, so a 20.000 ms frame
//      is 1 000/500/250/125 samples exactly (ADR 0001's idealised timebase)
//   3. the byte split: high byte first, the two `74F374`s, and mono's two samples a word
//   4. an underrun or a frame end holds the last byte — a DC level, not silence (§4.4)
//   5. D2: the System Control Unit's counter advances N × 1 000 words over N frames, no drift
//
// **The bus carries the programming, so the instants are the chip's.** A write staged at tick *t*
// reaches the register file a couple of dozen ticks later, so no row asserts an absolute instant:
// the rows assert the counts, the periods between records the machine itself printed, and the
// conservation the FIFO must satisfy (`words latched == drained + held`).
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class RequesterChecks
{
    static int _failures;

    // one frame's worth of slots, and an address space no frame end will reach: 8 192 bytes = 4 096
    // words, while three frames of the top rate fetch 3 000
    const uint Base = 0x000400;
    const uint LongTop = Base + 0x2000;

    // the enable is staged early in line 0's blanking; the divider starts at the edge it lands on
    const long EnableAt = 1_000;

    /// <summary>The design's depth, written here as a literal: an assertion that read the model's own constant could not fail.</summary>
    const int Depth = 4;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("the requester — #158: `SREQ`, the four-word FIFO, the divider, the split and the held latches");
        Console.WriteLine();

        TheLevel();
        TheDivider();
        TheSplit();
        TheUnderrun();
        TheCounterHasNoDrift();

        Console.WriteLine();
        return _failures;
    }

    // ---- 1. SREQ, the grant and the FIFO's conservation ---------------------------------------

    static void TheLevel()
    {
        Console.WriteLine("`SREQ` — a level, one four-word grant, and the drain that raises it again");

        var bench = new Bench();
        bench.Mode(900, 3);
        bench.Program(100, Base, LongTop);
        bench.Enable(EnableAt);
        bench.RunTo(EnableAt + 400);      // the bus write lands at the System Control Unit's own instant

        Check(Sound.FifoDepth == Depth && bench.Sound.FifoOccupancy == Depth && !bench.Sound.SoundRequest
              && bench.Sound.WordsLatched == Depth,
            "one grant fills the FIFO — four words, then `SREQ` deasserts",
            $"{bench.Sound.WordsLatched} word(s) latched, {bench.Sound.FifoOccupancy} held, " +
            $"`SREQ` {bench.Sound.SoundRequest} (a {Depth}-word FIFO, `design/sound-path.md` §4.1)");

        var strobes = bench.Engine.Log(Wires.SoundLoad);
        bool consecutive = strobes.Count == Depth;

        for (int index = 1; index < strobes.Count; index++)
        {
            consecutive &= strobes[index].Instant - strobes[index - 1].Instant == 16;
        }

        Check(consecutive,
            "the four words are back to back — one a 16-tick bus cycle, the grant's own windows",
            $"{strobes.Count} `SLOAD` record(s), " +
            (strobes.Count > 1 ? $"{strobes[1].Instant - strobes[0].Instant} tick(s) apart" : "none to space"));

        bench.RunTo(EnableAt + 1_400);
        ValueLog requests = bench.Engine.Log(Wires.SoundRequest);

        Check(requests.Count >= 3 && requests[2].Instant - requests[0].Instant == bench.Sound.SampleTicks,
            "the FIFO's first drain comes one sample period after the enable, and raises `SREQ` again",
            $"{requests.Count} level record(s): rise {requests[0].Instant}, fall {requests[1].Instant}, " +
            $"rise {requests[2].Instant} = {requests[2].Instant - requests[0].Instant} ticks " +
            $"(the divider's {bench.Sound.SampleTicks})");

        Check(bench.Sound.WordsLatched == bench.Sound.SamplesDrained - bench.Sound.Underruns
                  + bench.Sound.FifoOccupancy && bench.Sound.SlotOverruns == 0,
            "every word latched is either still held or has been drained — nothing lost, nothing doubled",
            $"{bench.Sound.WordsLatched} latched = {bench.Sound.SamplesDrained} drained " +
            $"- {bench.Sound.Underruns} underrun(s) + {bench.Sound.FifoOccupancy} held; " +
            $"{bench.Sound.SlotOverruns} grant(s) into a full FIFO");

        Console.WriteLine();
    }

    // ---- 2. the divider's four rates -----------------------------------------------------------

    static void TheDivider()
    {
        Console.WriteLine("the divider — `SAMPMOD` ÷ 160/320/640/1 280, and a frame's count at each");

        // The VBL frame is 641 024 ticks (`Ticks.Frame`), not the 640 000 the model used to carry, so a
        // frame's sample count is no longer round: 641 024 ÷ 640 is 1 001.6. **Five** frames are exact at
        // every rate — 641 024 × 5 = 3 205 120, which is 5 008 / 2 504 / 1 252 / 626 periods — and that is
        // what the divider is held to; the per-frame count is the hardware's own 1 001-or-1 002, printed.
        (int Code, int Hertz, long Ticks, long PerFive)[] rates =
        [
            (3, 50_000, 640, 5_008),
            (2, 25_000, 1_280, 2_504),
            (1, 12_500, 2_560, 1_252),
            (0, 6_250, 5_120, 626),
        ];

        foreach ((int code, int hertz, long ticks, long perFive) in rates)
        {
            var bench = new Bench();
            bench.Mode(900, code);
            bench.Program(100, Base, LongTop);
            bench.Enable(EnableAt);

            // five frames, plus 500 ticks of slack for the answer's own latency: the count is the
            // frames', and the slack cannot buy a sample (the period is at least 640)
            bench.RunTo(EnableAt + (5 * 641_024) + 500);

            Check(bench.Sound.SampleTicks == ticks && bench.Sound.SamplesDrained == perFive
                  && bench.Sound.Underruns == 0,
                $"code {code} is {hertz / 1000.0:N2} kHz — {ticks} ticks a sample, {perFive:N0} over 5 frames ({perFive / 5.0:N1} a frame)",
                $"SamplesDrained {bench.Sound.SamplesDrained}, SampleTicks {bench.Sound.SampleTicks}, " +
                $"{bench.Sound.Underruns} underrun(s) over five 20.032 ms frames " +
                $"(32 000 000 ÷ {hertz} = {32_000_000L / hertz}; 5 × 641 024 ÷ {ticks} = {5 * 641_024 / ticks})");
        }
        Console.WriteLine();
    }

    // ---- 3. the byte split ---------------------------------------------------------------------

    static void TheSplit()
    {
        Console.WriteLine("the byte split — high byte first, the two latches, and mono's two samples a word");

        var stereo = new Bench();
        stereo.Poke(Base, 0x1234);
        stereo.Poke(Base + 2, 0x5678);
        stereo.Mode(900, 3);
        stereo.Program(100, Base, LongTop);
        stereo.Enable(EnableAt);
        stereo.RunTo(EnableAt + 640 + 200);

        Check(stereo.Sound.LeftLatch == 0x12 && stereo.Sound.RightLatch == 0x34,
            "stereo: the word `$1234` leaves as `$12` on the left latch and `$34` on the right",
            $"left ${stereo.Sound.LeftLatch:X2}, right ${stereo.Sound.RightLatch:X2} " +
            $"({stereo.Sound.SamplesDrained} sample(s), {stereo.Sound.WordsLatched} word(s) latched)");

        var mono = new Bench();
        mono.Poke(Base, 0x1234);
        mono.Poke(Base + 2, 0x5678);
        mono.Mode(900, 0x80 | 3);          // mono at the top rate
        mono.Program(100, Base, LongTop);
        mono.Enable(EnableAt);
        mono.RunTo(EnableAt + 640 + 200);

        byte first = mono.Sound.LeftLatch;
        mono.RunTo(EnableAt + (2 * 640) + 200);
        byte second = mono.Sound.LeftLatch;

        Check(mono.Sound.Mono && first == 0x12 && second == 0x34
              && mono.Sound.SamplesDrained == 2 && mono.Sound.WordsLatched > 0,
            "mono: one word carries two samples — `$12` then `$34`, one sample each, both latches equal",
            $"samples ${first:X2} then ${second:X2}, {mono.Sound.SamplesDrained} sample(s) over " +
            $"{mono.Sound.WordsLatched} word(s) latched ({mono.Sound.SampleTicks} ticks a sample)");

        Check(mono.Sound.LeftLatch == mono.Sound.RightLatch,
            "and both converters see the same byte — mono is one sample on both channels",
            $"left ${mono.Sound.LeftLatch:X2} = right ${mono.Sound.RightLatch:X2}");
        Console.WriteLine();
    }

    // ---- 4. the held latches -------------------------------------------------------------------

    static void TheUnderrun()
    {
        Console.WriteLine("an underrun holds the last byte — a DC level, not silence — and the reset clears it");

        var bench = new Bench();
        bench.Poke(Base, 0x00AB);
        bench.Poke(Base + 2, 0x00CD);
        bench.Mode(900, 3);
        bench.Program(100, Base, Base + 4);        // a two-word, one-shot frame: `$00AB`, then `$00CD`
        bench.Enable(EnableAt, repeat: false);
        bench.RunTo(EnableAt + (3 * 640));         // both words played out after the frame's end

        byte heldRight = bench.Sound.RightLatch;
        long drained = bench.Sound.SamplesDrained;

        bench.RunTo(EnableAt + (3 * 640) + 10_000);

        Check(heldRight == 0xCD && bench.Sound.RightLatch == heldRight && bench.Sound.LeftLatch == (byte)0x00,
            "after the frame's last word the latches hold it — the level stays, it does not fall to zero",
            $"right ${bench.Sound.RightLatch:X2} (held from ${heldRight:X2}), left ${bench.Sound.LeftLatch:X2}, " +
            $"{bench.Sound.Underruns} underrun(s) after a two-word frame");

        Check(!bench.Sound.Playing && bench.Sound.FifoOccupancy == 0 && bench.Sound.SamplesDrained == drained,
            "and a one-shot frame's end stops the sample clock once its tail has played — asking for nothing more",
            $"playing {bench.Sound.Playing}, SCNTL {bench.Scu.SoundControl:X2}, " +
            $"{bench.Sound.FifoOccupancy} word(s) left, {drained} sample(s) played");

        long afterStop = bench.Sound.SamplesDrained;
        bench.RunTo(EnableAt + (3 * 640) + 30_000);

        Check(bench.Sound.SamplesDrained == afterStop,
            "a stopped channel drains nothing — its clock is the enable's, not the machine's",
            $"{bench.Sound.SamplesDrained} sample(s), unchanged over 10 000 ticks");

        bench.Sound.Reset(EnableAt + 30_000);

        Check(bench.Sound.LeftLatch == 0 && bench.Sound.RightLatch == 0 && bench.Sound.FifoOccupancy == 0
              && !bench.Sound.Playing && bench.Sound.SampleMode == 0,
            "the reset clears both latches to 0 — silence before the first sample — and empties the FIFO",
            $"left ${bench.Sound.LeftLatch:X2}, right ${bench.Sound.RightLatch:X2}, " +
            $"{bench.Sound.FifoOccupancy} word(s) held, SREQ {bench.Sound.SoundRequest}");
        Console.WriteLine();
    }

    // ---- 5. D2 — the counter and the sample clock agree -----------------------------------------

    static void TheCounterHasNoDrift()
    {
        Console.WriteLine("D2 — the System Control Unit's counter advances 5 008 words over 5 frames — 1 001.6 a frame, no drift");

        var bench = new Bench();
        bench.Mode(900, 3);
        bench.Program(100, Base, LongTop);
        bench.Enable(EnableAt);

        long previous = 0;

        long perFrameLow = long.MaxValue;
        long perFrameHigh = 0;

        for (int frame = 1; frame <= 5; frame++)
        {
            bench.RunTo(EnableAt + (frame * 641_024) + 500);

            long samples = bench.Sound.SamplesDrained;
            long fetched = bench.Scu.SoundFetches;
            uint counter = bench.Scu.SoundAddress;

            perFrameLow = Math.Min(perFrameLow, samples - previous);
            perFrameHigh = Math.Max(perFrameHigh, samples - previous);

            Check((samples - previous) is 1_001 or 1_002 && bench.Sound.Underruns == 0,
                $"frame {frame} of the five took {(samples - previous):N0} sample(s) — 640-ticks a sample against 641 024 is 1 001.6",
                $"{samples:N0} sample(s) so far, {samples - previous:N0} in this frame, " +
                $"{bench.Sound.Underruns} underrun(s)");

            // The frame is (LongTop − Base) / 2 words long and the counter reloads at its top, so five
            // frames' worth of fetches wrap: the counter is the *current* frame's position, not a total.
            long frameWords = (LongTop - Base) / 2;

            Check(counter - Base == 2 * (fetched % frameWords) && fetched == samples + bench.Sound.FifoOccupancy,
                $"and the counter walks 2 bytes a fetch, reloading at the frame's top — ${counter:X6} after {frame} frame(s), the FIFO's {bench.Sound.FifoOccupancy} word(s) of lookahead the only gap",
                $"counter ${counter:X6} = base ${Base:X6} + 2 × ({fetched} mod {frameWords}); " +
                $"{samples:N0} drained + {bench.Sound.FifoOccupancy} held");

            previous = samples;
        }

        Check(bench.Sound.SamplesDrained == 5_008 && perFrameLow == 1_001 && perFrameHigh == 1_002,
            "and five frames are exact — 5 008 words, 1 001.6 a frame: the fraction never accumulates",
            $"{bench.Sound.SamplesDrained:N0} sample(s) over five frames; the frames alternate {perFrameLow} and " +
            $"{perFrameHigh} (641 024 ÷ 640 = 1 001.6, and 5 × 641 024 = 3 205 120 = 5 008 × 640)");

        Check(bench.Sound.RequestEdges <= (2 * bench.Sound.SamplesDrained) + 8,
            "the level carries at most two records a sample — a refill's fall and the drain's rise, never a per-tick edge",
            $"{bench.Sound.RequestEdges:N0} edge(s) over {bench.Sound.SamplesDrained:N0} sample(s) " +
            "(a full FIFO takes one word per drain and deasserts at once, so the level chatters at the " +
            "sample clock — and only there)");

        Check(bench.Sound.FifoOccupancy <= Depth && bench.Sound.SlotOverruns == 0,
            "the FIFO's occupancy never grows — N frames leave it where they found it",
            $"{bench.Sound.FifoOccupancy} word(s) held after five frames, " +
            $"{bench.Sound.SlotOverruns} grant(s) into a full FIFO");
        Console.WriteLine();
    }

    // ---- the bench -----------------------------------------------------------------------------

    /// <summary>
    /// One machine with the System Control Unit and the requester launched, a bus driver and a script
    /// staged before the run — the driver walks a live enumerator, so a step added after `Launch`
    /// never runs at all.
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
            Machine.SystemControlUnit.Launch();
            Machine.Sound.Launch();
        }

        internal MachineModel Machine { get; }

        internal Engine Engine => Machine.Engine;

        internal Sound Sound => Machine.Sound;

        internal SystemControlUnit Scu => Machine.SystemControlUnit;

        internal void Write(long at, uint address, int value) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, (ushort)value));

        /// <summary>`SCNTL` with the enable and, per the row, the repeat bit.</summary>
        internal void Enable(long at, bool repeat = true) => Write(at, 0xFF8901, repeat ? 0x03 : 0x01);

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

        /// <summary>A word in the frame's memory — the byte the split will be judged on.</summary>
        internal void Poke(uint address, int word)
        {
            Machine.Ram.MachineBytes[(int)(address & 0xFFFFF)] = (byte)(word >> 8);
            Machine.Ram.MachineBytes[(int)((address + 1) & 0xFFFFF)] = (byte)word;
        }

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }
    }

    // ---- the verdict --------------------------------------------------------------------------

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
