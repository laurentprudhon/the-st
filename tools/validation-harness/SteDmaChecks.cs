// ============================================================================================
// check-assets, section 9 — #450: the STE DMA sound capture (`design/analysis-toolchain.md` §6).
//
// A literal bare-machine 68000 program programs the DMA sound path and plays a literal sample
// buffer: the frame base and top ($FF8903/05/07, $FF890F/11/13), SAMPMOD ($FF8921), SCNTL
// ($FF8901), the Microwire mask and command frames ($FF8922–$FF8925) with one transfer aborted
// by a mask write, then STOP. The assertions:
//
//   1. the capture's programmed-state rows equal the literal script — register, value, order;
//   2. the blocks are the Sound chip's own: completed blocks with their FirstTick, Count and
//      Frames; the last one equals the chip's BlockFirstTick/BlockCount/BlockCompletions;
//   3. the first block's samples equal the machine's own committed FrameBlock from the
//      FrameSnapshotProjection.Of path (a control run at one frame), and the last equals the
//      main run's own snapshot;
//   4. the first block's first non-silent entry is the literal buffer's first word (0x12/0x34)
//      at byte × 48 through the LMC's −1.0 dB — the literal bytes are what is sounding;
//   5. SLOAD: one record per granted slot (equal to SoundFetches and WordsLatched + SlotOverruns),
//      the first words the literal buffer's own, the fifth wrapping to the first (the repeat loop);
//   6. SREQ: one record per level edge (equal to Sound.RequestEdges), starting high, alternating;
//   7. the block cut: every record's Block is the completed-block stamp that contains its instant;
//   8. the LMC1992: the five Microwire command words equal the literal frames, the chip's transfer
//      and abort counters match (5 transfers, 1 abort), four frames latch and the volume is 40.
//
// Every expectation is a literal here; nothing is read back from the capture and asserted against
// itself except the two identities the ticket asks for (capture vs the chip's committed block, and
// the records' block index vs the stamps' spans).
// ============================================================================================

using TheST.Emulator.Analysis.Assets;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;
using MachineSound = TheST.Machine.Chips.Sound;

namespace TheST.Harness;

internal static class SteDmaChecks
{
    static int _failures;

    /// <summary>The machine's PAL field as a literal: 313 × 2 048 = 641 024 ticks (the raster the block follows).</summary>
    const long FrameTicks = 313 * 2_048;

    /// <summary>One entry's ticks (the block's 250 kHz grid), as a literal.</summary>
    const long EntryTicks = 128;

    /// <summary>The literal sample buffer the 68000 program writes at $000400: two words of bytes.</summary>
    static readonly ushort[] Buffer = [0x1234, 0x5678, 0x9ABC, 0xDEF0];

    const uint BufferAddress = 0x000400;

    /// <summary>The top is the buffer's end — the frame is exactly the four literal words, so the loop repeats them.</summary>
    const uint BufferTop = 0x000408;

    /// <summary>The LMC1992's frames, as TOS writes them: the command in bits 11..1, the stop bit in bit 0.</summary>
    const ushort FrameSelector = 0x0801;   // device 2, function 0 (input), data 0 (OPEN)
    const ushort FrameVolume = 0x09D1;     // function 3, data 40 (0 dB)
    const ushort FrameRightFader = 0x0A29; // function 4, data 20 (0 dB)
    const ushort FrameLeftFader = 0x0AA9;  // function 5, data 20 (0 dB)

    const ushort MaskWord = 0x0FFE;        // U401's mask register: bit 0 is the stop bit, cleared

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("9. the STE DMA sound capture — a literal program's programmed state, blocks, SREQ/SLOAD and LMC commands");

        var program = new SteDmaProgram();
        var recorder = new SteDmaRecorder(program.Machine);
        program.Start();
        recorder.RunTo(3 * FrameTicks);
        SteDmaCapture capture = recorder.Capture();
        MachineModel machine = program.Machine;

        ProgrammedState(capture);
        Blocks(capture, machine);
        FirstBlockIsTheMachines(capture, machine);
        LiteralBuffer(capture);
        Loads(capture, machine);
        Requests(capture, machine);
        BlockCut(capture);
        BlockCutIsTheChipsOwn();
        Mixer(capture, machine);
        SlotIsNotShared();

        Console.WriteLine();
        return _failures;
    }

    // ---- 1. the programmed-state rows ------------------------------------------------------------

    static void ProgrammedState(SteDmaCapture capture)
    {
        // The literal script, in order: mask; base high/mid/low; top high/mid/low; SAMPMOD; the
        // aborted volume frame; the mask write that aborts it; selector, volume, right fader,
        // left fader; SCNTL.
        (uint Register, ushort Value)[] expected =
        [
            (0xFF8924, MaskWord),
            (0xFF8903, 0x0000), (0xFF8905, 0x0004), (0xFF8907, 0x0000),
            (0xFF890F, 0x0000), (0xFF8911, 0x0004), (0xFF8913, 0x0008),
            (0xFF8920, 0x0003),
            (0xFF8922, FrameVolume),
            (0xFF8924, MaskWord),
            (0xFF8922, FrameSelector),
            (0xFF8922, FrameVolume),
            (0xFF8922, FrameRightFader),
            (0xFF8922, FrameLeftFader),
            (0xFF8901, 0x0003),
        ];

        bool same = capture.Writes.Length == expected.Length;
        int firstWrong = -1;

        for (int index = 0; index < expected.Length && same; index++)
        {
            SteDmaWrite write = capture.Writes[index];
            if (write.Register != expected[index].Register || write.Value != expected[index].Value)
            {
                same = false;
                firstWrong = index;
            }
        }

        Check(same,
            $"the programmed-state rows equal the literal script — {expected.Length} bus writes, register and value, in order",
            same
                ? $"{capture.Writes.Length} write(s): " +
                  string.Join(" ", capture.Writes.Select(w => $"{w.Register:X4}={w.Value:X4}"))
                : firstWrong >= 0
                    ? $"write {firstWrong}: ${capture.Writes[firstWrong].Register:X4}=${capture.Writes[firstWrong].Value:X4} " +
                      $"vs expected ${expected[firstWrong].Register:X4}=${expected[firstWrong].Value:X4}"
                    : $"captured {capture.Writes.Length} writes, expected {expected.Length}");

        bool blockZero = capture.Writes.All(write => write.Block == 0);

        Check(blockZero && capture.Writes.Length > 0,
            "every scripted write lands in block 0 — the program runs and settles inside the first frame",
            $"{capture.Writes.Length} write(s), block(s) {string.Join(", ", capture.Writes.Select(w => w.Block).Distinct())}; " +
            $"last write at tick {capture.Writes[^1].Instant}");
    }

    // ---- 2. the blocks are the chip's --------------------------------------------------------------

    static void Blocks(SteDmaCapture capture, MachineModel machine)
    {
        bool three = capture.Blocks.Length == 3;

        bool stamps = three
            && capture.Blocks[0].FirstTick == 0 && capture.Blocks[0].Count == 5_008 && capture.Blocks[0].Frames == 1
            && capture.Blocks[1].FirstTick == FrameTicks && capture.Blocks[1].Count == 5_008 && capture.Blocks[1].Frames == 2
            && capture.Blocks[2].FirstTick == 2 * FrameTicks && capture.Blocks[2].Count == 5_008 && capture.Blocks[2].Frames == 3;

        Check(stamps,
            "three completed blocks, cut at the Sound chip's own stamps — FirstTick f × 641 024, 5 008 entries, Frames 1..3",
            string.Join(", ", capture.Blocks.Select(b =>
                $"block {capture.BlockOf(b.FirstTick)}: tick {b.FirstTick}, {b.Count} entries, Frames {b.Frames}, {b.Samples.Length} samples")));

        MachineSound sound = machine.Sound;
        bool chip = three && capture.Blocks[^1].FirstTick == sound.BlockFirstTick
            && capture.Blocks[^1].Count == sound.BlockCount
            && capture.Blocks[^1].Frames == sound.BlockCompletions;

        Check(chip,
            "the last captured block is the Sound chip's own — BlockFirstTick, BlockCount and BlockCompletions agree",
            three
                ? $"capture tick {capture.Blocks[^1].FirstTick} / count {capture.Blocks[^1].Count} / frames {capture.Blocks[^1].Frames} " +
                  $"vs chip {sound.BlockFirstTick} / {sound.BlockCount} / {sound.BlockCompletions}"
                : $"{capture.Blocks.Length} block(s) captured");
    }

    // ---- 3. the first block is the machine's committed FrameBlock ---------------------------------

    static void FirstBlockIsTheMachines(SteDmaCapture capture, MachineModel machine)
    {
        // An identical control run stopped just past the first frame: its last committed block is
        // block 0, read through FrameSnapshotProjection.Of — the machine's own published block.
        var control = new SteDmaProgram();
        control.Start();
        control.Machine.Engine.Run(FrameTicks + 500);

        FrameSnapshot? snapshot = FrameSnapshotProjection.Of(control.Machine.Video, control.Machine.Sound, control.Machine.Tube);
        FrameBlock? committed = snapshot?.Block;

        bool same = committed is { } block && capture.Blocks.Length > 0
            && capture.Blocks[0].Count == block.Count
            && capture.Blocks[0].FirstTick == block.FirstTick
            && capture.Blocks[0].Frames == block.Frames
            && capture.Blocks[0].Samples.AsSpan().SequenceEqual(block.Samples.AsSpan());

        Check(same,
            "the first captured block equals the machine's committed FrameBlock from FrameSnapshotProjection.Of — count, stamp, frames, samples",
            committed is { } c && capture.Blocks.Length > 0
                ? $"projection block {c.Count} entries at tick {c.FirstTick} (Frames {c.Frames}) vs capture block 0 " +
                  $"{capture.Blocks[0].Count} entries at tick {capture.Blocks[0].FirstTick} (Frames {capture.Blocks[0].Frames}), " +
                  $"{DifferingSamples(c.Samples, capture.Blocks[0].Samples)} sample(s) differ"
                : snapshot is null ? "FrameSnapshotProjection.Of answered null" : "no captured block");

        // And the last captured block equals the main run's own committed snapshot at the end of
        // the run — the projection read on the machine the capture observed.
        FrameSnapshot? latest = FrameSnapshotProjection.Of(machine.Video, machine.Sound, machine.Tube);
        FrameBlock? last = latest?.Block;

        bool tail = last is { } tailBlock && capture.Blocks.Length > 0
            && capture.Blocks[^1].Count == tailBlock.Count
            && capture.Blocks[^1].FirstTick == tailBlock.FirstTick
            && capture.Blocks[^1].Frames == tailBlock.Frames
            && capture.Blocks[^1].Samples.AsSpan().SequenceEqual(tailBlock.Samples.AsSpan());

        Check(tail,
            "the last captured block equals the ending machine's own committed FrameBlock — the projection read on the observed run",
            last is { } t && capture.Blocks.Length > 0
                ? $"projection block {t.Count} entries at tick {t.FirstTick} (Frames {t.Frames}) vs capture last block " +
                  $"{capture.Blocks[^1].Count} entries at tick {capture.Blocks[^1].FirstTick} (Frames {capture.Blocks[^1].Frames}), " +
                  $"{DifferingSamples(t.Samples, capture.Blocks[^1].Samples)} sample(s) differ"
                : latest is null ? "FrameSnapshotProjection.Of answered null" : "no captured block");
    }

    // ---- 4. the literal sample buffer is what sounds -----------------------------------------------

    static void LiteralBuffer(SteDmaCapture capture)
    {
        if (capture.Blocks.Length == 0)
        {
            Check(false, "the literal sample buffer is what sounds in block 0", "no captured block");
            return;
        }

        ReadOnlySpan<short> samples = capture.Blocks[0].Samples.AsSpan();
        int first = -1;

        for (int entry = 0; entry < capture.Blocks[0].Count; entry++)
        {
            if (samples[entry * 2] != 0 || samples[(entry * 2) + 1] != 0)
            {
                first = entry;
                break;
            }
        }

        double zeroDb = Math.Pow(10.0, -1.0 / 20.0);
        double expectLeft = -((sbyte)0x12 * 48) * zeroDb;
        double expectRight = -((sbyte)0x34 * 48) * zeroDb;

        short left = first >= 0 ? samples[first * 2] : (short)0;
        short right = first >= 0 ? samples[(first * 2) + 1] : (short)0;
        bool quietBefore = first >= 0;

        for (int entry = 0; entry < first; entry++)
        {
            quietBefore &= samples[entry * 2] == 0 && samples[(entry * 2) + 1] == 0;
        }

        Check(quietBefore && Math.Abs(left - expectLeft) <= 2 && Math.Abs(right - expectRight) <= 2,
            "the first block's first sound is the literal buffer's first word — left 0x12, right 0x34, byte × 48 through the LMC's −1.0 dB",
            first < 0
                ? "no non-silent entry in the first block"
                : $"entry {first}: left {left} (expected {expectLeft:N1}), right {right} (expected {expectRight:N1}); " +
                  $"entries 0..{first - 1} silent: {quietBefore}");
    }

    // ---- 5. SLOAD -----------------------------------------------------------------------------------

    static void Loads(SteDmaCapture capture, MachineModel machine)
    {
        MachineSound sound = machine.Sound;
        long fetches = machine.SystemControlUnit.SoundFetches;

        bool count = capture.Loads.Length > 0
            && capture.Loads.Length == fetches
            && capture.Loads.Length == sound.WordsLatched + sound.SlotOverruns;

        Check(count,
            "one SLOAD record per granted slot — equal to the System Control Unit's SoundFetches and to WordsLatched + SlotOverruns",
            $"{capture.Loads.Length} captured load(s), SoundFetches {fetches}, WordsLatched {sound.WordsLatched} + " +
            $"SlotOverruns {sound.SlotOverruns} = {sound.WordsLatched + sound.SlotOverruns}");

        // The requester fetched the literal buffer and, with SCNTL's repeat bit set, wrapped to it:
        // 0x1234, 0x5678, 0x9ABC, 0xDEF0, 0x1234 …
        ushort[] expected = [Buffer[0], Buffer[1], Buffer[2], Buffer[3], Buffer[0]];
        bool words = capture.Loads.Length >= expected.Length;

        for (int index = 0; index < expected.Length && words; index++)
        {
            words &= capture.Loads[index].Word == expected[index];
        }

        Check(words,
            "the first SLOAD words are the literal sample buffer — 0x1234, 0x5678, 0x9ABC, 0xDEF0, then 0x1234 again (the repeat loop)",
            capture.Loads.Length == 0
                ? "no captured load"
                : string.Join(" ", capture.Loads.Take(6).Select(l => $"{l.Word:X4}@{l.Instant}")));
    }

    // ---- 6. SREQ ------------------------------------------------------------------------------------

    static void Requests(SteDmaCapture capture, MachineModel machine)
    {
        MachineSound sound = machine.Sound;
        bool count = capture.Requests.Length > 0 && capture.Requests.Length == sound.RequestEdges;

        bool level = capture.Requests.Length > 0 && capture.Requests[0].Level;

        for (int index = 1; index < capture.Requests.Length && level; index++)
        {
            level &= capture.Requests[index].Level != capture.Requests[index - 1].Level;
            level &= capture.Requests[index].Instant >= capture.Requests[index - 1].Instant;
        }

        Check(count && level,
            "one SREQ record per level edge — equal to Sound.RequestEdges, starting high (playing, FIFO not full) and alternating",
            $"{capture.Requests.Length} captured request(s), RequestEdges {sound.RequestEdges}, " +
            $"first {(capture.Requests.Length > 0 && capture.Requests[0].Level ? "high" : "low")}" +
            (capture.Requests.Length > 1 ? $", second {(capture.Requests[1].Level ? "high" : "low")}" : string.Empty));
    }

    // ---- 7. the block cut ---------------------------------------------------------------------------

    static void BlockCut(SteDmaCapture capture)
    {
        // The block spans the machine's own stamps give: block 0 opens at 0, block 1 at 641 024,
        // block 2 at 1 282 048 — a record belongs to the last block stamped at or before it.
        int wrong = 0;

        bool boundaries = capture.BlockOf(-1) == 0 && capture.BlockOf(0) == 0
            && capture.BlockOf(FrameTicks - 1) == 0 && capture.BlockOf(FrameTicks) == 1
            && capture.BlockOf((2 * FrameTicks) - 1) == 1 && capture.BlockOf(2 * FrameTicks) == 2
            && capture.BlockOf((3 * FrameTicks) - 1) == 2;

        foreach (SteDmaLoad load in capture.Loads)
        {
            long instant = load.Instant;
            int wanted = instant < FrameTicks ? 0 : instant < 2 * FrameTicks ? 1 : instant < 3 * FrameTicks ? 2 : 3;
            if (load.Block != wanted)
            {
                wrong++;
            }
        }

        foreach (SteDmaRequest request in capture.Requests)
        {
            long instant = request.Instant;
            int wanted = instant < FrameTicks ? 0 : instant < 2 * FrameTicks ? 1 : instant < 3 * FrameTicks ? 2 : 3;
            if (request.Block != wanted)
            {
                wrong++;
            }
        }

        bool nonEmpty = capture.LoadsIn(0).Length > 0 && capture.LoadsIn(1).Length > 0 && capture.LoadsIn(2).Length > 0
            && capture.LoadsIn(0).All(l => l.Instant < FrameTicks)
            && capture.LoadsIn(1).All(l => l.Instant >= FrameTicks && l.Instant < 2 * FrameTicks)
            && capture.LoadsIn(2).All(l => l.Instant >= 2 * FrameTicks && l.Instant < 3 * FrameTicks);

        Check(boundaries && wrong == 0 && nonEmpty,
            "the block cut is the completed block's stamp, not a video frame of the capture's — every record sits in its stamp's span",
            $"BlockOf: 641 023→{capture.BlockOf(FrameTicks - 1)}, 641 024→{capture.BlockOf(FrameTicks)}, " +
            $"1 282 048→{capture.BlockOf(2 * FrameTicks)}; {wrong} record(s) outside their span; " +
            $"loads per block {capture.LoadsIn(0).Length}/{capture.LoadsIn(1).Length}/{capture.LoadsIn(2).Length}");
    }

    // ---- 7b. the cut is the chip's raster, not the Ticks.Frame constant ------------------------------

    static void BlockCutIsTheChipsOwn()
    {
        // The machine's reset field is the 60 Hz one (263 lines × 508 clocks × 4 = 534 416 ticks —
        // #408), not the 50 Hz Ticks.Frame 641 024 the rest of this fixture selects: a capture
        // that cut at Ticks.Frame would report the wrong block boundaries here, while the chip's
        // own stamps (the raster the block follows) put block 1 at 534 416.
        const long ResetFieldTicks = 263 * 508 * 4;

        var program = new SteDmaProgram(fiftyHertz: false);
        var recorder = new SteDmaRecorder(program.Machine);
        program.Start();
        recorder.RunTo((2 * ResetFieldTicks) + 5_000);   // just past block 1's publish wake
        SteDmaCapture capture = recorder.Capture();

        bool cut = capture.Blocks.Length >= 2
            && capture.Blocks[0].FirstTick == 0
            && capture.Blocks[0].Count < 5_008
            && capture.Blocks[1].FirstTick == ResetFieldTicks
            && ResetFieldTicks != Ticks.Frame
            && capture.BlockOf(ResetFieldTicks - 1) == 0
            && capture.BlockOf(ResetFieldTicks) == 1
            && capture.BlockOf(Ticks.Frame) == 1;

        Check(cut,
            "the block cut is the Sound chip's raster, not Ticks.Frame — the reset 60 Hz field puts block 1 at 534 416 ticks",
            $"{capture.Blocks.Length} block(s) at " +
            string.Join(", ", capture.Blocks.Take(3).Select(b => $"tick {b.FirstTick}/{b.Count} entries")) +
            $"; Ticks.Frame is {Ticks.Frame}; BlockOf(534 415)={capture.BlockOf(ResetFieldTicks - 1)}, " +
            $"BlockOf(534 416)={capture.BlockOf(ResetFieldTicks)}, BlockOf(641 024)={capture.BlockOf(Ticks.Frame)}");

        // #527: the nominal the SCU describes must be the field the SCU wraps — 508 clocks × 4 ticks
        // over 263 lines = 534 416, not the 60*4 + Ticks.Line 2 288 this constant read before.
        var nominal = program.Machine.SystemControlUnit.RasterNow;
        Check(nominal.LineTicks == 2_032 && nominal.Lines == 263
              && nominal.LineTicks * nominal.Lines == ResetFieldTicks,
            "the 60 Hz nominal is the field the SCU wraps — Colour60's line is 2 032 ticks over 263 lines (534 416)",
            $"RasterNow.LineTicks={nominal.LineTicks}, Lines={nominal.Lines}, LineTicks × Lines={nominal.LineTicks * nominal.Lines}");

        // #527: with the nominal true, the reset 60 Hz block's turnover wake is at the field's wrap,
        // so both blocks hold the field's whole 534 416 / 128 = 4 175 entries (4 171 was the defect).
        Check(capture.Blocks.Length >= 2 && capture.Blocks[0].Count == 4_175 && capture.Blocks[1].Count == 4_175,
            "the reset 60 Hz block is the field's whole 4 175 entries — both blocks at 4 175",
            $"block 0: tick {capture.Blocks[0].FirstTick}/{capture.Blocks[0].Count} entries, " +
            $"block 1: tick {capture.Blocks[1].FirstTick}/{capture.Blocks[1].Count} entries");
    }

    // ---- 8. the LMC1992's commands, transfers and aborts -------------------------------------------

    static void Mixer(SteDmaCapture capture, MachineModel machine)
    {
        MachineSound sound = machine.Sound;

        ushort[] expected = [FrameVolume, FrameSelector, FrameVolume, FrameRightFader, FrameLeftFader];
        bool commands = capture.MicrowireCommands.Length == expected.Length;

        for (int index = 0; index < expected.Length && commands; index++)
        {
            commands &= capture.MicrowireCommands[index].Word == expected[index];
        }

        Check(commands,
            "the five Microwire command words equal the literal frames — the aborted volume frame first, then selector, volume, right and left fader",
            string.Join(" ", capture.MicrowireCommands.Select(c => $"{c.Word:X4}@{c.Instant}")));

        bool counters = capture.MicrowireTransfers == 5 && capture.MicrowireAborts == 1
            && capture.MicrowireTransfers == sound.MicrowireTransfers
            && capture.MicrowireAborts == sound.MicrowireAborts;

        Check(counters,
            "the transfer and abort counts match — 5 transfers started, 1 mask write landed on the running one",
            $"capture {capture.MicrowireTransfers} transfer(s), {capture.MicrowireAborts} abort(s); " +
            $"chip {sound.MicrowireTransfers} / {sound.MicrowireAborts}");

        bool latched = sound.LmcFrames == 4 && sound.LmcVolume == 40
            && sound.LmcFader(0) == 20 && sound.LmcFader(1) == 20 && sound.LmcInput == 0;

        Check(latched,
            "the four completed frames latched the LMC — volume 40 (0 dB), both front faders 20, selector OPEN",
            $"{sound.LmcFrames} frame(s) latched, volume {sound.LmcVolume}, faders right {sound.LmcFader(0)} / left {sound.LmcFader(1)}, " +
            $"selector {sound.LmcInput}");
    }

    // ---- helpers -------------------------------------------------------------------------------------

    static int DifferingSamples(System.Collections.Immutable.ImmutableArray<short> left, System.Collections.Immutable.ImmutableArray<short> right)
    {
        if (left.Length != right.Length)
        {
            return Math.Abs(left.Length - right.Length);
        }

        int differing = 0;

        for (int index = 0; index < left.Length; index++)
        {
            if (left[index] != right[index])
            {
                differing++;
            }
        }

        return differing;
    }

    // ---- 9b. the internal slot is not shared (#528) ---------------------------------------------

    static void SlotIsNotShared()
    {
        // The collision's witness: the fixture writes one Microwire command and one blitter control
        // word. Before #528 both channels were Internal 0x44 and Engine.Log keys by id, so the two
        // shared one ValueLog; now MicrowireLog is 0x55, BlitterCommand 0x44 and each log holds its
        // own driver's records alone.
        var program = new SteDmaProgram(blitterControlWrite: true);
        var recorder = new SteDmaRecorder(program.Machine);
        program.Start();
        recorder.RunTo(50_000);

        Engine engine = program.Machine.Engine;
        IWireLog blitterLog = engine.Log(Channels.BlitterCommand);
        IWireLog microwireLog = engine.Log(MachineSound.MicrowireLog);

        bool distinct = Channels.BlitterCommand.Id == 0x44
            && MachineSound.MicrowireLog.Id == 0x55
            && !ReferenceEquals(blitterLog, microwireLog);
        Check(distinct,
            "BlitterCommand and Sound.MicrowireLog are two channels on two slots and two logs — 0x44 and 0x55",
            $"BlitterCommand id 0x{Channels.BlitterCommand.Id.ToString("X2")}, " +
            $"MicrowireLog id 0x{MachineSound.MicrowireLog.Id.ToString("X2")}, " +
            $"shared log {ReferenceEquals(blitterLog, microwireLog)}");

        int blitterOwn = 0, blitterForeign = 0, microwireOwn = 0, microwireForeign = 0;
        for (int index = 0; index < blitterLog.Count; index++)
        {
            if (blitterLog[index].Driver == MachineModel.BlitterId) blitterOwn++;
            else blitterForeign++;
        }
        for (int index = 0; index < microwireLog.Count; index++)
        {
            if (microwireLog[index].Driver == MachineModel.SoundId) microwireOwn++;
            else microwireForeign++;
        }

        Check(blitterOwn >= 1 && blitterForeign == 0 && microwireOwn >= 1 && microwireForeign == 0,
            "each log holds only its own driver's records — the blitter's control word in BlitterCommand, the Microwire command in MicrowireLog",
            $"BlitterCommand: {blitterOwn} blitter / {blitterForeign} foreign record(s); " +
            $"MicrowireLog: {microwireOwn} Sound / {microwireForeign} foreign record(s)");
    }

    static void Check(bool condition, string assertion, string measured)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }

    // ---- the literal fixture ------------------------------------------------------------------------

    /// <summary>
    /// A bare machine whose literal 68000 program programs the STE DMA sound path: the Microwire
    /// mask, a literal sample buffer in RAM, the frame base and top, SAMPMOD, one Microwire
    /// transfer aborted by a mask write, the four LMC frames (selector, volume, both front faders),
    /// SCNTL enabled with repeat, then STOP.
    /// </summary>
    sealed class SteDmaProgram
    {
        readonly List<ushort> _code = [];
        readonly bool _fiftyHertz;
        bool _started;

        public SteDmaProgram(bool fiftyHertz = true, bool blitterControlWrite = false)
        {
            _fiftyHertz = fiftyHertz;
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007F000);
            Put32(rom, 4, 0x00000100);
            Machine.LoadRom(rom);

            if (blitterControlWrite)
            {
                MoveW(0x0000, 0xFF8A3C);     // the blitter's control word: a record, no transfer (#528)
            }

            MoveW(MaskWord, 0xFF8924);

            MoveW(Buffer[0], BufferAddress);
            MoveW(Buffer[1], BufferAddress + 2);
            MoveW(Buffer[2], BufferAddress + 4);
            MoveW(Buffer[3], BufferAddress + 6);

            MoveB((byte)((BufferAddress >> 16) & 0xFF), 0xFF8903);
            MoveB((byte)((BufferAddress >> 8) & 0xFF), 0xFF8905);
            MoveB((byte)(BufferAddress & 0xFE), 0xFF8907);
            MoveB((byte)((BufferTop >> 16) & 0xFF), 0xFF890F);
            MoveB((byte)((BufferTop >> 8) & 0xFF), 0xFF8911);
            MoveB((byte)(BufferTop & 0xFE), 0xFF8913);

            MoveB(0x03, 0xFF8921);           // SAMPMOD: 50 066 Hz, stereo

            // one transfer aborted by a mask write: the mask lands on the running shift
            MoveW(FrameVolume, 0xFF8922);
            MoveW(MaskWord, 0xFF8924);
            Delay(20);

            MoveW(FrameSelector, 0xFF8922);
            Delay(20);
            MoveW(FrameVolume, 0xFF8922);
            Delay(20);
            MoveW(FrameRightFader, 0xFF8922);
            Delay(20);
            MoveW(FrameLeftFader, 0xFF8922);
            Delay(20);

            MoveB(0x03, 0xFF8901);           // SCNTL: enable + repeat
            Stop();
        }

        public MachineModel Machine { get; }

        void MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add((ushort)value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        void Delay(ushort count)
        {
            _code.Add(0x303C);               // move.w #count,d0
            _code.Add(count);
            _code.Add(0x51C8);               // dbra d0,loop (40 ticks an iteration on the four-clock bus)
            _code.Add(0xFFFE);
        }

        void Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
        }

        public void Start()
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
                if (_fiftyHertz)
                {
                    Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);   // the 50 Hz field: 313 × 2 048 ticks
                }

                Machine.Start();
            }
        }

        static void Put32(byte[] target, int offset, uint value)
        {
            target[offset] = (byte)(value >> 24);
            target[offset + 1] = (byte)(value >> 16);
            target[offset + 2] = (byte)(value >> 8);
            target[offset + 3] = (byte)value;
        }
    }
}
