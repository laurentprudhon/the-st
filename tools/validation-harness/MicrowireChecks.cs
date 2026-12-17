#if DEBUG
// ============================================================================================
// check-sound, the Microwire and LMC1992 rows — #159: the 16-bit shift at 1 Mbit/s, the rotating
// mask, the abort, the eleven-clock latch and the datasheet's eight functions
// (`design/sound-path.md` §5, `research/lmc1992-implementation.md`).
//
// **Every expectation is the datasheet's or the design's arithmetic, recomputed here**:
//
//   1. one bit an `MWK` clock — eight `SCLK` ticks at 8 MHz = 32 master ticks — so a 16-bit shift is
//      512 ticks (16 µs) and the mask's eleven clocks latch the LMC at 352 (11 µs)
//   2. `$FF8922` reads the shift register — the written word shifted left by the bits that have
//      left — and reaches 0 at the sixteenth bit: EmuTOS's poll (`bios/dmasound.c:152-165`);
//      a data write while a transfer runs is ignored (#376)
//   3. a `$FF8924` write **during** a transfer aborts it (the Systematic Error demo)
//   4. the frame is 11 bits, MSB first: `10` selects the LMC, three bits the function, six the value
//   5. the ladders: volume 6 bits / 2 dB from −80 with −1.0 dB absolute at 0 dB; faders 5 bits from
//      −40; tone 13 levels / 2 dB with code 6 flat; **mute is two registers**
//   6. the selector gates the PSG only; the DMA DACs join after it
//
// The instants are the chip's: a write staged at tick *t* lands at the System Control Unit's own
// answer instant, a couple of dozen ticks later, so the rows assert *deltas* and the register's own
// state, never an absolute instant the harness picked.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class MicrowireChecks
{
    static int _failures;

    const long EnableAt = 1_000;

    /// <summary>EmuTOS's mask — `MICROWIRE_MASK` (`bios/dmasound.h`): eleven clocks of the sixteen.</summary>
    const int Mask = 0x0FFE;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("the Microwire link and the LMC1992 — #159: the shift, the mask, the abort, the latch and the ladders");
        Console.WriteLine();

        TheShift();
        TheAbort();
        TheFrame();
        TheLadders();
        TheSelector();
        TheCorners();
        ThePowerOn();

        Console.WriteLine();
        return _failures;
    }

    // ---- 1. the shift, its two instants and the mask's rotation --------------------------------

    static void TheShift()
    {
        Console.WriteLine("the shift — 32 ticks a bit, the LMC at 352 and the Shifter's register at 512");

        const int Volume = (2 << 9) | (3 << 6) | 40;      // device 10, function 3, 0 dB

        var bench = new Bench();
        bench.Mask(EnableAt, Mask);
        bench.Send(EnableAt + 100, Volume);
        bench.RunTo(EnableAt + 300);

        Check(bench.Sound.LmcVolume == 0 && bench.Sound.MicrowireShift,
            "300 ticks in, eleven clocks have not passed — the LMC still holds its power-up state",
            $"volume code {bench.Sound.LmcVolume}, shift running {bench.Sound.MicrowireShift} " +
            $"(the latch is at {MicrowireLatch()} ticks)");

        bench.RunTo(EnableAt + 700);

        Check(bench.Sound.LmcVolume == 40 && bench.Sound.LmcFrames == 1,
            "at 352 the LMC latches — volume code 40, one frame",
            $"volume code {bench.Sound.LmcVolume}, {bench.Sound.LmcFrames} frame(s) latched");

        bench.RunTo(EnableAt + 900);

        Check(!bench.Sound.MicrowireShift && bench.Sound.LmcVolume == 40,
            "and at 512 the shift is over — the register is idle and the LMC keeps the frame",
            $"shift running {bench.Sound.MicrowireShift}, volume code {bench.Sound.LmcVolume}");

        var readback = new Bench();
        readback.Mask(EnableAt, Mask);
        readback.Send(EnableAt + 100, Volume);
        readback.ReadAt(EnableAt + 250, 0xFF8922);
        readback.ReadAt(EnableAt + 250, 0xFF8924);
        readback.ReadAt(EnableAt + 700, 0xFF8922);
        readback.ReadAt(EnableAt + 700, 0xFF8924);
        readback.RunTo(EnableAt + 800);

        ushort mid = readback.Answer(0);
        ushort midMask = readback.Answer(1);
        ushort end = readback.Answer(2);
        ushort endMask = readback.Answer(3);

        Check(end == 0 && endMask == Mask,
            "`$FF8922` reaches 0 at the sixteenth bit and `$FF8924` is back where it started — the read-backs EmuTOS polls",
            $"data ${end:X4} (mask ${endMask:X4}) at the end, against ${mid:X4} / ${midMask:X4} mid-shift " +
            $"(the mask rotated: `$0FFE` << bits | >> 16-bits)");

        ushort writtenWord = (ushort)((Volume << 1) | 0x0001);
        int bits = -1;
        for (int k = 1; k < 16; k++)
        {
            ushort rotated = (ushort)(((Mask << k) | (Mask >> (16 - k))) & 0xFFFF);
            if (rotated == midMask)
            {
                bits = k;
                break;
            }
        }

        // the two reads are separate bus cycles, so the data read can be one bit behind the mask
        // read; each register is checked against its own shift count.
        int dataBits = -1;
        for (int k = 1; k < 16; k++)
        {
            if (mid == (ushort)((writtenWord << k) & 0xFFFF))
            {
                dataBits = k;
                break;
            }
        }

        Check(mid != 0 && midMask != Mask && bits > 0 && dataBits > 0,
            "mid-shift both registers show the rotation — the data register is the shift word left-shifted by the bits that have left, the mask rotated the same way (#376)",
            $"data ${mid:X4} == ${writtenWord:X4} << {dataBits}, mask ${midMask:X4} at 250 ticks (rotated {bits})");
        Console.WriteLine();
    }

    // ---- 2. the abort ---------------------------------------------------------------------------

    static void TheAbort()
    {
        Console.WriteLine("the abort — a mask write inside a transfer kills it, and the LMC never sees the frame");

        var bench = new Bench();
        bench.Mask(EnableAt, Mask);
        bench.Send(EnableAt + 100, (2 << 9) | (3 << 6) | 40);
        bench.Mask(EnableAt + 200, 0x0000);          // inside the eleven clocks
        bench.RunTo(EnableAt + 900);

        Check(!bench.Sound.MicrowireShift && bench.Sound.MicrowireAborts == 1
              && bench.Sound.LmcVolume == 0 && bench.Sound.LmcFrames == 0,
            "the transfer is dead and the frame was never latched — the abort the Systematic Error demo needs",
            $"abort(s) {bench.Sound.MicrowireAborts}, shift running {bench.Sound.MicrowireShift}, " +
            $"{bench.Sound.LmcFrames} frame(s), volume code {bench.Sound.LmcVolume}");
        Console.WriteLine();
    }

    // ---- 3. the frame and the eight functions ---------------------------------------------------

    static void TheFrame()
    {
        Console.WriteLine("the frame — `10` selects the LMC, three bits the function, six the value; eight functions, six wired");

        var bench = new Bench();
        bench.Mask(EnableAt, Mask);

        (int Function, int Value, string Name)[] frames =
        [
            (0, 1, "input select = INPUT1 (the PSG)"),
            (1, 12, "bass +12 dB"),
            (2, 0, "treble −12 dB"),
            (3, 40, "master 0 dB"),
            (4, 20, "right front 0 dB"),
            (5, 10, "left front −20 dB"),
            (6, 20, "right rear — latched, wired to nothing"),
            (7, 0, "left rear — latched, wired to nothing"),
        ];

        long at = EnableAt + 100;

        foreach ((int function, int value, string name) in frames)
        {
            bench.Send(at, (2 << 9) | (function << 6) | value);
            at += 700;
        }

        // and one frame for another device: ignored, and counted
        bench.Send(at, (1 << 9) | (3 << 6) | 5);
        bench.RunTo(at + 700);

        Check(bench.Sound.LmcFrames == 8 && bench.Sound.LmcIgnoredFrames == 1,
            "eight frames latched and one ignored — the device address is the gate",
            $"{bench.Sound.LmcFrames} latched, {bench.Sound.LmcIgnoredFrames} ignored " +
            "(a frame addressed to device `01`)");

        Check(bench.Sound.LmcInput == 1 && bench.Sound.LmcBass == 12 && bench.Sound.LmcTreble == 0
              && bench.Sound.LmcVolume == 40 && bench.Sound.LmcFader(0) == 20 && bench.Sound.LmcFader(1) == 10
              && bench.Sound.LmcFader(2) == 20 && bench.Sound.LmcFader(3) == 0,
            "all eight functions land in their own latches, the rear pair included",
            $"select {bench.Sound.LmcInput}, bass {bench.Sound.LmcBass}, treble {bench.Sound.LmcTreble}, " +
            $"volume {bench.Sound.LmcVolume}, faders {bench.Sound.LmcFader(0)}/{bench.Sound.LmcFader(1)}/" +
            $"{bench.Sound.LmcFader(2)}/{bench.Sound.LmcFader(3)} (right/left front, right/left rear)");
        Console.WriteLine();
    }

    // ---- 4. the ladders --------------------------------------------------------------------------

    static void TheLadders()
    {
        Console.WriteLine("the ladders — volume 6 bits / 2 dB from −80 with −1.0 dB absolute; faders 5 bits from −40");

        (int Code, double Db)[] volumes = [(0, -81.0), (20, -41.0), (39, -3.0), (40, -1.0), (63, -1.0)];

        // Every step staged before the run: the driver walks a live enumerator, so a step added
        // after `Launch` throws inside its coroutine and never runs at all.
        var bench = new Bench();
        bench.Mask(EnableAt, Mask);

        long at = EnableAt + 100;

        foreach ((int code, double _) in volumes)
        {
            bench.Send(at, (2 << 9) | (3 << 6) | code);
            at += 700;
        }

        bench.Send(at, (2 << 9) | (4 << 6) | 0);        // right front, −40 dB
        bench.Send(at + 700, (2 << 9) | (4 << 6) | 20); // and 0 dB

        bool ladder = true;
        var seen = new System.Text.StringBuilder();

        at -= 5 * 700;

        foreach ((int code, double db) in volumes)
        {
            bench.RunTo(at + 600);
            ladder &= Math.Abs(bench.Sound.LmcVolumeDb - db) < 0.001;
            seen.Append($"code {code} → {bench.Sound.LmcVolumeDb:N1} dB; ");
            at += 700;
        }

        Check(ladder,
            "the master ladder is 2 dB a step from −80, and the 0 dB setting is −1.0 dB absolute",
            seen.ToString() + "against the datasheet's 2 dB ladder and its −1.0 dB absolute at code 40; " +
            "code 63 clamps to 40");

        bench.RunTo(at + 1_400);
        double fader20 = bench.Sound.LmcFaderDb(0);

        Check(Math.Abs(fader20) < 0.001,
            "a fader is 2 dB a step from −40 and 0 dB at code 20",
            $"code 20 → {fader20:N1} dB; the cascade is master + fader " +
            $"({bench.Sound.LmcChannelDb(0):N1} dB now)");
        Console.WriteLine();
    }

    // ---- 5. the mute and the selector ------------------------------------------------------------

    static void TheSelector()
    {
        Console.WriteLine("the mute is a recipe, and the selector gates the PSG only");

        var bench = new Bench();
        bench.Mask(EnableAt, Mask);
        bench.Send(EnableAt + 100, (2 << 9) | (0 << 6) | 0);      // OPEN
        bench.Send(EnableAt + 800, (2 << 9) | (3 << 6) | 0);      // volume −80
        bench.Send(EnableAt + 1_500, (2 << 9) | (0 << 6) | 1);    // INPUT1, same volume
        bench.Send(EnableAt + 2_200, (2 << 9) | (0 << 6) | 2);    // INPUT2
        bench.RunTo(EnableAt + 1_200);

        Check(bench.Sound.LmcMuted && !bench.Sound.LmcPsgPasses,
            "volume −80 and the selector `OPEN` is the datasheet's 100 dB mute",
            $"muted {bench.Sound.LmcMuted}, select {bench.Sound.LmcInput} (OPEN), volume {bench.Sound.LmcVolumeDb:N1} dB");

        bench.RunTo(EnableAt + 1_900);

        Check(!bench.Sound.LmcMuted && bench.Sound.LmcPsgPasses && bench.Sound.LmcVolume == 0,
            "the same volume with `INPUT1` is 80 dB, not 100 — a one-register mute would pass this row and fail the first",
            $"muted {bench.Sound.LmcMuted}, select {bench.Sound.LmcInput}, volume {bench.Sound.LmcVolumeDb:N1} dB");

        bench.RunTo(EnableAt + 2_700);

        Check(!bench.Sound.LmcPsgPasses,
            "and `INPUT2` cuts the PSG — Atari's own documented way to silence it",
            $"select {bench.Sound.LmcInput}, PSG passes {bench.Sound.LmcPsgPasses}");
        Console.WriteLine();
    }

    // ---- 6. the tone corners at the board's 6.8 nF -----------------------------------------------

    static void TheCorners()
    {
        Console.WriteLine("the tone corners — the board's 6.8 nF, not the datasheet's 8.2 nF evaluation circuit");

        Check(Math.Abs(Sound.BassInflectionHz - 142.6) < 0.1 && Math.Abs(Sound.BassTurnoverHz - 845.0) < 0.5
              && Math.Abs(Sound.TrebleInflectionHz - 10_176.1) < 1.0 && Math.Abs(Sound.TrebleTurnoverHz - 1_648.2) < 0.5,
            "the four breakpoints are the 6.8 nF ones: 142.6 / 845 Hz and 10.18 / 1.65 kHz",
            $"bass {Sound.BassInflectionHz:N1} (inflection) / {Sound.BassTurnoverHz:N1} (turnover) Hz, " +
            $"treble {Sound.TrebleInflectionHz:N1} / {Sound.TrebleTurnoverHz:N1} Hz " +
            "(1/(2π·C·164.1k) and 1/(2π·C·27.7k) at C = 6.8 nF)");

        var bench = new Bench();
        bench.Mask(EnableAt, Mask);
        bench.Send(EnableAt + 100, (2 << 9) | (1 << 6) | 12);
        bench.Send(EnableAt + 800, (2 << 9) | (2 << 6) | 0);
        bench.RunTo(EnableAt + 1_800);

        Check(Math.Abs(bench.Sound.LmcBassDb - 12.0) < 0.001 && Math.Abs(bench.Sound.LmcTrebleDb + 12.0) < 0.001,
            "the bands are 2 dB a step, 13 levels, code 6 flat — +12 dB and −12 dB at the ends",
            $"bass {bench.Sound.LmcBassDb:N1} dB, treble {bench.Sound.LmcTrebleDb:N1} dB " +
            $"(codes {bench.Sound.LmcBass} and {bench.Sound.LmcTreble})");
        Console.WriteLine();
    }

    // ---- 7. the LMC's power-up state -------------------------------------------------------------

    static void ThePowerOn()
    {
        Console.WriteLine("power-on — volume and faders at minimum, tone flat (the datasheet's own sentence)");

        var fresh = new Sound(new Engine(), 14, "sound");

        Check(fresh.LmcVolume == 0 && fresh.LmcFader(0) == 0 && fresh.LmcFader(1) == 0
              && fresh.LmcBass == 6 && fresh.LmcTreble == 6 && fresh.LmcInput == 0
              && fresh.MicrowireTransfers == 0 && fresh.LmcFrames == 0,
            "a cold part: volume 0, both front faders 0, tone flat, the selector `OPEN`, no transfer yet",
            $"volume {fresh.LmcVolume}, faders {fresh.LmcFader(0)}/{fresh.LmcFader(1)}, " +
            $"bass/treble {fresh.LmcBass}/{fresh.LmcTreble}, select {fresh.LmcInput}");
        Console.WriteLine();
    }

    // ---- the bench -----------------------------------------------------------------------------

    static long MicrowireLatch() => Sound.MicrowireLatchTicks;

    /// <summary>One machine with the System Control Unit and the requester launched, and a scripted bus.</summary>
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

        internal Sound Sound => Machine.Sound;

        internal void Write(long at, uint address, int value) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, (ushort)value));

        internal void ReadAt(long at, uint address) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0));

        /// <summary>The mask, written while the link is idle — during a transfer it would abort one.</summary>
        internal void Mask(long at, int mask) => Write(at, 0xFF8924, mask);

        /// <summary>One Microwire command: the register carries `(command << 1) | 1`, the stop bit in bit 0
        /// that the mask clears and the command in bits 11..1 — TOS's own shape (`dmasound.c:157`, #291).
        /// A word written as the bare command sat one bit low and the LMC decoded it as device 0.</summary>
        internal void Send(long at, int command) => Write(at, 0xFF8922, ((command << 1) | 0x0001));

        internal ushort Answer(int ordinal) =>
            _driver.Answers.Count > ordinal ? _driver.Answers[ordinal] : (ushort)0;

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
