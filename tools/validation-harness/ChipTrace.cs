#if DEBUG
// ============================================================================================
// check-scu-trace / check-mfp-trace — the witness (#132).
//
// The boot pair is a hash over the machine's whole record stream: it says *that* something moved,
// never what, and it cannot see anything the machine does not record — a register nobody reads, the
// slot owner in blanking, the refresh row (`Ram.Refresh` is a no-op), the counters between records,
// `nextDeadline` at all. This file is the instrument that can: one line per wake, with the reason
// the engine dispatched the resume, the chip's counters, its next deadline, and the records the wake
// appended; plus, on a fixed grid, the answers to the chip's whole register file.
//
// **The two legs, split by the owner's ruling (2026-11-29).** The *scripted* workload is the traced
// leg — it is short, every frame of it is interesting, and it reaches the modes the boot never uses
// (medium and mono video, Timer A, Timer B's interval mode, a configurable MMU decode, the MFP's
// unmasked interrupt path, SINT poked as a source). The *boot* is the hash-chain leg: 38 002 SCU
// wakes a frame is not a committable file, so the boot folds every wake into one sha256 and keeps
// the line count, the first and last lines, and a ladder of rungs (frames, frames/2, …) that a
// bisect halves through. No traced window of the boot: the desktop arrives at frame 574, so a window
// is either the wrong frames or a second golden to re-bless every time behaviour legitimately moves.
//
// **What a line means, and what it cannot mean.** A line is the model's own decision at that wake.
// The trace proves a refactor moved nothing; it never proves the model is right — absolute timing
// fidelity is `design/validation.md` §7's standing limit, and a green trace must never be quoted as
// it. What it also cannot see is written down in `design/chips-silicon.md`, not implied here.
//
// **A golden changes only through `--re-bless`, and the re-bless prints its summary** — lines moved,
// the fields that moved, the first divergent instant. A generator that can rewrite its own expected
// values silently turns the campaign's only witness into a rubber stamp.
// ============================================================================================

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class ChipTraceChecks
{
    internal enum Kind
    {
        Scu,
        Mfp,
    }

    /// <summary>Three frames: the workload's whole span is interesting, and that is the point of the short leg.</summary>
    const int ScriptedFrames = 3;

    /// <summary>
    /// The grid's step. 641 024 is no multiple of 5 000 (640 000 was exactly 128 of them), so the boot loop
    /// stops at each frame boundary as well — the ladder's rungs are what the bisect reads, and a grid that
    /// only sometimes lands on a boundary would leave it empty (#173).
    /// run of N frames is the first N rungs of a longer one — which is what makes the bisect exact.
    /// </summary>
    const int GridTicks = 5_000;

    /// <summary>
    /// The boot leg's default length: 2 s of emulated time, ~3.5 million SCU wakes. The golden records
    /// its own length and `--boot N` overrides both, so this is a default and not a constant anyone
    /// has to edit — and the ladder halves it for the bisect.
    /// </summary>
    const int DefaultBootFrames = 100;

    /// <summary>Differing lines printed in full before the report moves on to the fields.</summary>
    const int LinesShown = 3;

    static int _failures;

    internal static int Run(Kind kind, string[] args)
    {
        bool reBless = false;
        bool scripted = true;
        bool boot = true;
        int bootFrames = DefaultBootFrames;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--re-bless":
                    reBless = true;
                    break;

                case "--scripted-only":
                    boot = false;
                    break;

                case "--boot-only":
                    scripted = false;
                    break;

                case "--boot":
                    if (++index >= args.Length
                        || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out bootFrames)
                        || bootFrames <= 0)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                default:
                    return Program.Unknown(args[index]);
            }
        }

        _failures = 0;
        string chip = kind == Kind.Scu ? "scu" : "mfp";

        Console.WriteLine($"check-{chip}-trace — #132: one line per wake, a golden, and a re-bless that cannot happen silently");
        Console.WriteLine();

        if (scripted)
        {
            Scripted(kind, reBless);
        }

        if (boot)
        {
            Boot(kind, bootFrames, reBless);
        }

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? $"{chip}-trace PASS" : $"{chip}-trace FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // The scripted leg: the traced golden.
    // =========================================================================================
    static void Scripted(Kind kind, bool reBless)
    {
        (string chipName, string file) = kind == Kind.Scu
            ? ("SystemControlUnit", "scu-scripted")
            : ("TimersAndEvents", "mfp-scripted");

        Console.WriteLine($"The scripted leg — {ScriptedFrames} frames, the register-file sweep and the modes the boot never uses");

        var run = ScriptedRun.Execute(kind);

        Check(run.Lines.Count > 0,
            $"the workload produced {Program.Number(run.Lines.Count)} trace line(s)",
            $"{Program.Number(run.Wakes)} wakes and {Program.Number(run.GridSamples)} grid samples");

        Check(run.Wakes > 0 && run.WireWakes > 0 && run.DateWakes > 0,
            "the trace carries both vocabularies — a wake from the chip's own date and one from a wire",
            $"{Program.Number(run.DateWakes)} date wake(s), {Program.Number(run.WireWakes)} wire wake(s)");

        // the engine's clock is the last instant that drained, never the barrier asked for: the span
        // is complete when the last drained instant is within one grid step of the workload's end
        long span = (long)ScriptedFrames * Ticks.Frame;
        Check(run.Machine.Engine.MachineTime > span - GridTicks,
            $"the machine ran the workload's whole span ({ScriptedFrames} frames)",
            $"the last drained instant is {Program.Number(run.Machine.Engine.MachineTime)} of {Program.Number(span)} ticks " +
            $"= {run.Machine.Engine.MachineTime / (double)Ticks.Frame:F2} frames of {Program.Number(Ticks.Frame)}");

        Check(run.Driver.Exchanges > 0 && run.Machine.SystemControlUnit.BusAnswers + run.Machine.SystemControlUnit.BusFaults >= run.Driver.Exchanges,
            "every bus exchange the workload issued was answered (or refused) by the System Control Unit",
            $"{run.Driver.Exchanges} exchange(s), {run.Machine.SystemControlUnit.BusAnswers} answer(s), {run.Machine.SystemControlUnit.BusFaults} fault(s)");

        // The workload reads $FF9600 on purpose: an address in the I/O page that no chip names, and a
        // decode that answers it instead of asserting BERR is the layer leak this row names. ($FF8A00
        // was the probe until #165 flipped the Blitter's window — the block answers now, so the probe
        // moved to a range that still has no part.) It also proves the workload's addresses reached the
        // I/O page at all — a truncated address reads RAM silently.
        Check(run.Machine.SystemControlUnit.BusFaults == 1,
            "the absence probe reached an undecoded I/O address and was refused",
            $"{run.Machine.SystemControlUnit.BusFaults} bus fault(s) over {run.Driver.Exchanges} exchange(s)");

        string goldenPath = Path.Combine(Root, "tests", "golden", file + ".trace.gz");
        string sidecarPath = Path.Combine(Root, "tests", "golden", file + ".txt");
        var produced = run.Lines.Select(line => line.Text).ToList();
        string producedSha = ContentSha(produced);
        string header = ScriptedHeader(chipName);

        if (reBless)
        {
            ReBless(header, goldenPath, sidecarPath, produced, producedSha, chipName);
            return;
        }

        if (!File.Exists(goldenPath) || !File.Exists(sidecarPath))
        {
            Fail("the golden exists", $"missing {Path.GetRelativePath(Root, goldenPath)} — run with --re-bless to create it");
            return;
        }

        (string goldenSha, int goldenLines, long goldenBytes) = ReadSidecar(sidecarPath);
        List<string> golden = ReadGolden(goldenPath);

        Check(golden.Count == goldenLines,
            "the golden's sidecar counts its own lines",
            $"sidecar says {Program.Number(goldenLines)}, the file holds {Program.Number(golden.Count)}");

        if (string.Equals(producedSha, goldenSha, StringComparison.Ordinal) && produced.Count == golden.Count)
        {
            Check(true,
                "the trace is the committed golden, line for line",
                $"sha256 {producedSha}, {Program.Number(produced.Count)} lines, {Program.Number(goldenBytes)} bytes of gzip");

            ReportBytes(goldenPath, goldenBytes);
            return;
        }

        Console.WriteLine($"   FAIL  the trace moved away from {Path.GetFileName(goldenPath)}: sha256 {goldenSha} → {producedSha}");
        _failures++;
        ReportDivergence(golden, produced);
        Console.WriteLine();
        Console.WriteLine("   a moved trace is a behaviour change. Read the lines above; if it is the intended");
        Console.WriteLine("   behaviour, re-bless it and quote this summary in the ticket's record:");
        Console.WriteLine($"      validation-harness check-{KindName(kind)}-trace --scripted-only --re-bless");
    }

    // =========================================================================================
    // The boot leg: the hash chain and its ladder.
    // =========================================================================================
    static void Boot(Kind kind, int frames, bool reBless)
    {
        (string chipName, string file) = kind == Kind.Scu
            ? ("SystemControlUnit", "boot-scu-wakes")
            : ("TimersAndEvents", "boot-mfp-wakes");

        string goldenPath = Path.Combine(Root, "tests", "golden", file + ".txt");

        // A golden records its own length: the ladder's top rung *is* the frame count it was blessed at.
        if (!reBless && File.Exists(goldenPath) && ReadBootFrames(goldenPath) is int recorded && recorded > 0)
        {
            frames = recorded;
        }

        Console.WriteLine();
        Console.WriteLine($"The boot leg — the hash chain over {Program.Number(frames)} frames (the boot is not traced: 38 002 wakes a frame)");

        BootChain chain = RunBoot(kind, frames);

        if (chain.Rungs.Count == 0)
        {
            Fail("the boot chain carries a rung", $"none was captured over {Program.Number(frames)} frames — the grid never met a frame boundary");
            return;
        }
        if (chain.Wakes == 0)
        {
            Fail("the boot trace saw a wake", "0 wakes — the Debug sink is not reaching the chip");
            return;
        }

        Check(chain.DateWakes > 0 && chain.WireWakes > 0,
            "the boot's chain carries both vocabularies",
            $"{Program.Number(chain.DateWakes)} date wake(s), {Program.Number(chain.WireWakes)} wire wake(s)");

        if (reBless)
        {
            string text = BootGoldenText(kind, chipName, frames, chain);
            bool existed = File.Exists(goldenPath);
            if (existed)
            {
                Console.WriteLine($"   re-bless — {Path.GetFileName(goldenPath)} rewritten");
                Console.WriteLine($"      wakes {Program.Number(ReadBootWakes(goldenPath))} → {Program.Number(chain.Wakes)}");
                Console.WriteLine($"      top rung ({Program.Number(frames)} frames): {ReadBootRung(goldenPath, frames) ?? "absent"} → {chain.Rungs[^1].Hash}");
                (int agreed, int moved) = LadderMove(goldenPath, chain.Rungs);
                Console.WriteLine($"      the ladder agreed to {Program.Number(agreed)} frame(s) and first moved at {Program.Number(moved)} — a hash cannot name an instant, which is what the bisect's frame buys");
            }
            else
            {
                Console.WriteLine($"   re-bless — {Path.GetFileName(goldenPath)} created");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllText(goldenPath, text);
            Check(true, "the boot golden is blessed", $"{Program.Number(chain.Wakes)} wakes over {Program.Number(frames)} frames, {chain.Rungs[^1].Hash}");
            return;
        }

        if (!File.Exists(goldenPath))
        {
            Fail("the boot chain is committed", $"missing {Path.GetRelativePath(Root, goldenPath)} — run with --re-bless to create it");
            return;
        }

        string? blessed = ReadBootRung(goldenPath, frames);
        long blessedWakes = ReadBootWakes(goldenPath);

        if (blessed is not null && string.Equals(blessed, chain.Rungs[^1].Hash, StringComparison.Ordinal) && blessedWakes == chain.Wakes)
        {
            Check(true,
                "the boot's wake chain is the committed one",
                $"{Program.Number(chain.Wakes)} wakes over {Program.Number(frames)} frames, sha256 {chain.Rungs[^1].Hash}, " +
                $"{Program.Number(chain.GridSamples)} grid sample(s) folded in");
            Console.WriteLine($"   the first line: {chain.FirstLine}");
            Console.WriteLine($"   the last line:  {chain.LastLine}");
            return;
        }

        Fail($"the boot chain moved at {Program.Number(frames)} frames",
            $"golden {blessed ?? "absent"} ({Program.Number(blessedWakes)} wakes) vs run {chain.Rungs[^1].Hash} ({Program.Number(chain.Wakes)} wakes)");

        // The bisect: halve the frame count and compare each rung against the golden's own rung until a
        // rung agrees. The rung above the last agreement is the divergence's frame, which is all a
        // reader needs before `diff` names the instant inside it.
        bool placed = false;
        for (int rung = frames / 2; rung > 0; rung /= 2)
        {
            string? expected = ReadBootRung(goldenPath, rung);
            if (expected is null)
            {
                break;
            }

            BootChain half = RunBoot(kind, rung);
            bool agrees = string.Equals(expected, half.Rungs[^1].Hash, StringComparison.Ordinal);
            Console.WriteLine($"      bisect — {Program.Number(rung)} frames: {(agrees ? "agrees" : "diverges")}");

            if (agrees)
            {
                Console.WriteLine($"   the divergence lies in frames ({Program.Number(rung)}, {Program.Number(Math.Min(rung * 2, frames))}]");
                placed = true;
                break;
            }
        }

        if (!placed)
        {
            Console.WriteLine("   the divergence is in frame 1 — every rung down to one frame disagrees");
        }
    }

    // =========================================================================================
    // The scripted workload — a harness chip driving the real machine, the way the synthetic trace
    // does, with no machine knowledge added: every access is a bus cycle the CPU could have issued.
    // =========================================================================================
    sealed class ScriptedRun
    {
        internal MachineModel Machine { get; }
        internal WorkloadDriver Driver { get; }
        internal List<(long Instant, string Text)> Lines { get; } = [];
        internal int Wakes { get; private set; }
        internal int DateWakes { get; private set; }
        internal int WireWakes { get; private set; }
        internal int GridSamples { get; private set; }

        ScriptedRun(MachineModel machine, WorkloadDriver driver)
        {
            Machine = machine;
            Driver = driver;
        }

        internal static ScriptedRun Execute(Kind kind)
        {
            var machine = new MachineModel();
            var driver = new WorkloadDriver(machine.Engine, BuildScript(), machine.Timers);

            var run = new ScriptedRun(machine, driver);

            // The sink is installed before anything runs: the chip's first suspension is already a
            // decision, and a trace that began at the second wake would hide the first divergence.
            machine.Engine.WakeSink = (chip, fact) =>
            {
                if (kind == Kind.Scu && !ReferenceEquals(chip, machine.SystemControlUnit))
                {
                    return;
                }

                if (kind == Kind.Mfp && !ReferenceEquals(chip, machine.Timers))
                {
                    return;
                }

                run.Wakes++;
                if (fact.Reason.Kind == WakeKind.Date)
                {
                    run.DateWakes++;
                }
                else
                {
                    run.WireWakes++;
                }

                run.Lines.Add((fact.Instant, kind == Kind.Scu
                    ? FormatScu(fact, machine.SystemControlUnit.Sample(), machine.Engine.WakeRecords)
                    : FormatMfp(fact, machine.Timers.Sample(), machine.Engine.WakeRecords)));
            };

            // The CPU is registered in the engine and never launched: this workload is the bus master,
            // and a second one would fight it for the wire.
            machine.Engine.Add(driver);   // assertion 2 counts the chips the engine knows
            machine.SystemControlUnit.Launch();
            machine.Video.Launch();
            machine.Timers.Launch();
            driver.Launch();

            long end = (long)ScriptedFrames * Ticks.Frame;
            long at = 0;
            while (at < end)
            {
                at = Math.Min(at + GridTicks, end);
                machine.Engine.Run(at);

                run.GridSamples++;
                run.Lines.Add((at, kind == Kind.Scu
                    ? FormatScuGrid(at, machine.SystemControlUnit)
                    : FormatMfpGrid(at, machine.Timers)));
            }

            // Wakes arrive in machine order and the grid in its own; one stable sort merges them so the
            // file reads as a timeline, and two runs of the same code produce the same order exactly.
            var ordered = run.Lines.OrderBy(line => line.Instant).ToList();
            run.Lines.Clear();
            run.Lines.AddRange(ordered);
            return run;
        }
    }

    // =========================================================================================
    // The script the witness's workload drives — the SCU's decode, the MFP's register file, then
    // the inputs and the modes the boot never reaches (#132).
    // =========================================================================================
    /// <summary>
    /// The script. Every step is 8 192 ticks (four lines) after the last, so the driver's own
    /// wakes never crowd the chip's and the trace's instants are readable by hand. The order is the
    /// ticket's list: the SCU's own decode, the MFP's register file, then the inputs and the modes
    /// the boot never reaches.
    /// </summary>
    static List<WorkloadDriver.Step> BuildScript()
    {
        var steps = new List<WorkloadDriver.Step>();
        long at = 0;

        void Add(WorkloadDriver.StepKind kind, uint address, ushort value, bool bytes = false)
        {
            at += 8_192;
            steps.Add(new WorkloadDriver.Step(at, kind, address, value, bytes));
        }

        void WriteTo(uint address, int value) => Add(WorkloadDriver.StepKind.Write, address, (ushort)value);

        void ReadFrom(uint address) => Add(WorkloadDriver.StepKind.Read, address, 0);

        // An even-address byte register (the sync selector, the Shifter's mode/scroll registers):
        // the word form would put the value on the other lane and not reach the register (#340).
        void WriteByteTo(uint address, int value) => Add(WorkloadDriver.StepKind.Write, address, (ushort)value, bytes: true);

        void ReadByteFrom(uint address) => Add(WorkloadDriver.StepKind.Read, address, 0, bytes: true);

        void Sink(ushort value) => Add(WorkloadDriver.StepKind.Sink, 0, value);

        void Pin(int bit, ushort level) => Add(WorkloadDriver.StepKind.Pin, (uint)bit, level);

        // ---- A. the System Control Unit's own decode: the MMU's bank size, the video pointers,
        //         sync mode, the scan doubler, and the two resolutions the boot never uses --------
        WriteTo(0xFF8001, 0x00);   // 2 × 128 KB: the MMU's smallest decode
        ReadFrom(0xFF8001);
        WriteTo(0xFF8001, 0x08);   // 2 × 2 MB: the largest
        ReadFrom(0xFF8001);
        WriteTo(0xFF8001, 0x04);   // back to 1 MB, the boot's own
        ReadFrom(0xFF8001);

        WriteTo(0xFF8201, 0x00);   // the video base: $78000
        WriteTo(0xFF8203, 0x78);
        WriteByteTo(0xFF820A, 0x02);   // sync mode: releases the ROM from address zero
        ReadByteFrom(0xFF820A);
        WriteByteTo(0xFF820A, 0x00);
        ReadByteFrom(0xFF820A);
        WriteTo(0xFF820D, 0x01);   // the video base low byte (STE; #341)
        WriteTo(0xFF820D, 0x02);
        ReadFrom(0xFF820D);
        WriteTo(0xFF820D, 0x00);

        WriteTo(0xFF820F, 0x01);   // medium resolution: 320 bytes a line
        ReadFrom(0xFF820F);
        WriteTo(0xFF820F, 0x02);   // mono: 640 bytes a line
        ReadFrom(0xFF820F);
        WriteTo(0xFF820F, 0x00);   // back to low, where the boot lives
        ReadFrom(0xFF820F);

        for (int entry = 0; entry < 16; entry++)
        {
            WriteTo((ushort)(0xFF8240 + entry * 2), (ushort)(0x0777 - entry * 0x0111));   // the palette
        }

        WriteByteTo(0xFF8260, 0x00);   // the shifter's three registers
        WriteByteTo(0xFF8262, 0x03);
        WriteByteTo(0xFF8264, 0x00);
        ReadByteFrom(0xFF8260);
        ReadByteFrom(0xFF8264);

        ReadFrom(0xFF8003);        // an address the decode answers $FF from
        ReadFrom(0xFF9600);        // #165: the I/O page's undecoded stretch — still a bus error
                                   // (the probe used $FF8A00, which is the Blitter's now)

        // ---- B. the MFP's register file, through the System Control Unit's MFPCS select --------
        WriteTo(0xFFFA05, 0x00);   // DDR: every line an input
        WriteTo(0xFFFA03, 0xFF);   // AER: every edge active
        for (int bit = 0; bit < 8; bit++)
        {
            Pin(bit, 0);           // the eight lines fall: eight edges pending at once (#137: pins, not GPIP)
        }

        ReadFrom(0xFFFA01);
        WriteTo(0xFFFA0B, 0xFF);   // IPRA / IPRB: "old & written"
        WriteTo(0xFFFA0D, 0x00);
        WriteTo(0xFFFA13, 0xFF);   // IMRA / IMRB: the second enable
        WriteTo(0xFFFA15, 0xFF);
        WriteTo(0xFFFA07, 0xFF);   // IERA / IERB
        WriteTo(0xFFFA09, 0x20);   // Timer C's bit, and only that one
        WriteTo(0xFFFA17, 0x40);   // VR: a vector base, software end-of-interrupt

        WriteTo(0xFFFA19, 0x08);   // TACR: Timer A as an event counter on TAI — the boot never uses A
        WriteTo(0xFFFA1F, 0x05);
        WriteTo(0xFFFA19, 0x01);   // and then as an interval timer, divider 4
        WriteTo(0xFFFA1F, 0x10);
        WriteTo(0xFFFA1B, 0x01);   // TBCR: Timer B interval, divider 4 — the boot leaves it counting DE
        WriteTo(0xFFFA21, 0x08);
        WriteTo(0xFFFA1D, 0x50);   // TCDCR / TCDR: the OS's own 200 Hz tick
        WriteTo(0xFFFA23, 0xC8);
        WriteTo(0xFFFA1D, 0x60);   // then two other prescalers
        WriteTo(0xFFFA23, 0x10);
        WriteTo(0xFFFA1D, 0x70);
        WriteTo(0xFFFA23, 0x01);
        WriteTo(0xFFFA25, 0x40);   // TDDR: Timer D counts, and nothing observes it (ADR 0013 §4)
        WriteTo(0xFFFA27, 0x88);   // SCR
        WriteTo(0xFFFA29, 0x00);   // UCR

        ReadFrom(0xFFFA1F);
        ReadFrom(0xFFFA21);
        ReadFrom(0xFFFA23);
        ReadFrom(0xFFFA25);
        ReadFrom(0xFFFA2B);        // RSR / TSR / UDR: the USART answers idle
        ReadFrom(0xFFFA2D);
        ReadFrom(0xFFFA2F);
        WriteTo(0xFFFA0F, 0xFF);   // ISRA / ISRB
        WriteTo(0xFFFA11, 0xFF);
        ReadFrom(0xFFFA0B);
        ReadFrom(0xFFFA0D);

        // ---- C. the inputs the boot never reaches: Timer A counting SINT, and the modes flipped back
        // Timer A in event count mode, three counts a period. Each SINT record is the line's level —
        // 1 while a frame end is happening, 0 when it ends — so a pair is one pulse, and with AER at
        // zero the *release* is the active transition: the count lands 128 ticks after it, through
        // the 74LS164 the trace shows as `aedge`.
        WriteTo(0xFFFA1F, 0x03);   // the data register first: a write against a running timer is armed
        WriteTo(0xFFFA19, 0x08);   // TACR: Timer A as an event counter on TAI
        WriteTo(0xFFFA03, 0x00);   // AER: active low
        WriteTo(0xFFFA0B, 0x00);   // IPRA / IPRB cleared, so what the pulses set is theirs
        WriteTo(0xFFFA0D, 0x00);
        Sink(0x0001);
        Sink(0x0000);
        Sink(0x0001);
        Sink(0x0000);
        Sink(0x0001);              // the third count: Timer A expires 128 ticks after this release
        Sink(0x0000);
        ReadFrom(0xFFFA1F);        // TADR answers its own counter (#137: it used to answer Timer C's)
        ReadFrom(0xFFFA0B);        // IPRA: Timer A's bit 5
        ReadFrom(0xFFFA0D);        // IPRB: channel 6 too, the I4 cross-talk

        WriteTo(0xFFFA1B, 0x08);   // Timer B back to counting DE, mid-run
        WriteTo(0xFFFA21, 0x02);
        Sink(0x0001);
        Sink(0x0000);
        ReadFrom(0xFFFA0B);
        ReadFrom(0xFFFA13);
        WriteTo(0xFFFA1D, 0x00);   // Timer C stopped: the deadline must go to "none"
        ReadFrom(0xFFFA23);

        // Timer C at its fastest — one clock × divider 4, 4 MFP clocks an expiry = 52.08 ticks — so
        // the chip wakes on its own dates for once, and the 625/48 remainder's carry is in the
        // trace beside the instant. A rounding change and a behaviour change read the same without it.
        WriteTo(0xFFFA1D, 0x10);
        WriteTo(0xFFFA23, 0x01);
        for (int let = 0; let < 10; let++)
        {
            ReadFrom(0xFFFA23);
        }

        WriteTo(0xFFFA1D, 0x50);   // and restarted from a later instant
        WriteTo(0xFFFA1B, 0x00);   // Timer B stopped
        WriteTo(0xFFFA19, 0x00);   // Timer A stopped
        WriteTo(0xFFFA01, 0xFB);   // the data register's latch back to the tied lines' idle image
        WriteTo(0xFFFA03, 0x00);
        WriteTo(0xFFFA07, 0x00);
        WriteTo(0xFFFA09, 0x00);
        WriteTo(0xFFFA13, 0x00);
        WriteTo(0xFFFA15, 0x00);
        Sink(0x0001);
        Sink(0x0000);
        WriteTo(0xFF820F, 0x02);   // and one more resolution change the boot never makes
        ReadFrom(0xFF820F);

        // ---- D. the corners (#136), in the trace's own words: a corner no workload visits is a
        //         corner no golden protects ------------------------------------------------
        // The no-op AER write: the same byte twice. A level rule re-arms every channel whose XOR it
        // equals; the falling rule fires nothing.
        WriteTo(0xFFFA03, 0x00);
        WriteTo(0xFFFA03, 0x00);
        // One line at a time, the two the board wires to a single pin each: bit 4 is the keyboard
        // ACIA (channel 6) and bit 7 is SINT XOR MONOMON (channel 15) — the map's own two rows, and
        // since #137 a pin is driven by a driver, never by a write to the data register.
        Pin(4, 0);                 // GPIP4 falls
        Pin(4, 1);                 // and rises
        Pin(7, 0);                 // GPIP7 falls
        Pin(7, 1);                 // and rises
        ReadFrom(0xFFFA0D);
        ReadFrom(0xFFFA0B);
        // A data write while the timer runs is armed: 32 counts a period, then 8, and the two reads
        // either side of the roll-over answer the latch, never the register that already holds 8.
        WriteTo(0xFFFA1D, 0x50);
        WriteTo(0xFFFA23, 0x20);
        WriteTo(0xFFFA23, 0x08);
        ReadFrom(0xFFFA23);
        ReadFrom(0xFFFA23);

        return steps;
    }

    // =========================================================================================
    // The boot chain: a fold over every wake and every grid sample, with the rungs a bisect halves.
    // =========================================================================================
    sealed class BootChain
    {
        internal List<(int Frames, string Hash)> Rungs { get; } = [];
        internal long Wakes { get; set; }
        internal long DateWakes { get; set; }
        internal long WireWakes { get; set; }
        internal long GridSamples { get; set; }
        internal string FirstLine { get; set; } = string.Empty;
        internal string LastLine { get; set; } = string.Empty;
    }

    static BootChain RunBoot(Kind kind, int frames)
    {
        string image = Path.Combine(Root, "roms", "emutos-1.4", "etos256uk.img");
        byte[] rom = File.ReadAllBytes(image);

        var machine = new MachineModel();
        machine.LoadRom(rom);

        var chain = new BootChain();
        var rungs = new List<int>();
        for (int rung = frames; rung > 0; rung /= 2)
        {
            rungs.Add(rung);
        }

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var mix = new Folder(hash);

        void Mix(long value) => mix.Add(value);

        machine.Engine.WakeSink = (chip, fact) =>
        {
            bool traced = kind == Kind.Scu
                ? ReferenceEquals(chip, machine.SystemControlUnit)
                : ReferenceEquals(chip, machine.Timers);
            if (!traced)
            {
                return;
            }

            chain.Wakes++;
            if (fact.Reason.Kind == WakeKind.Date)
            {
                chain.DateWakes++;
            }
            else
            {
                chain.WireWakes++;
            }

            // the schema, folded: the instant, the reason, the counters, nextDeadline, the records
            Mix(1);
            Mix(fact.Instant);
            Mix((long)fact.Reason.Kind);
            Mix(fact.Reason.Channel.Id | ((long)fact.Reason.Channel.Kind << 16));
            Mix(fact.Reason.Seq);
            Mix(fact.Deadline);
            Mix(fact.Records);
            Mix(unchecked((long)fact.RecordsFold));

            string line = kind == Kind.Scu
                ? FormatScu(fact, machine.SystemControlUnit.Sample(), machine.Engine.WakeRecords)
                : FormatMfp(fact, machine.Timers.Sample(), machine.Engine.WakeRecords);

            if (chain.FirstLine.Length == 0)
            {
                chain.FirstLine = line;
            }

            chain.LastLine = line;

            if (kind == Kind.Scu)
            {
                SystemControlUnit.TraceSample sample = machine.SystemControlUnit.Sample();
                Mix(sample.Line);
                Mix(sample.LineStart);
                Mix(sample.Group);
                Mix(sample.De ? 1 : 0);
                Mix(sample.Blank ? 1 : 0);
                Mix(sample.Vbl ? 1 : 0);
                Mix(sample.Hbl ? 1 : 0);
                Mix(sample.ResolvedLevel);
                Mix(sample.MemConfig);
                Mix(sample.RomAtZero ? 1 : 0);
            }
            else
            {
                TimersAndEvents.TraceSample sample = machine.Timers.Sample();
                Mix(sample.TimerB);
                Mix(sample.TimerC);
                Mix(sample.TimerD);
                Mix(sample.CExpiry);
                Mix(sample.DExpiry);
                Mix(sample.BExpiry);
                Mix(sample.CRemainder);
                Mix(sample.Pending);
                Mix(sample.Enabled);
                Mix(sample.Masked);
                Mix(sample.InService);
                Mix(sample.Irq ? 1 : 0);
            }
        };

        machine.Start();

        long end = (long)frames * Ticks.Frame;
        long at = 0;
        int done = 0;

        while (at < end)
        {
            // The grid steps 5 000 ticks, and a frame boundary is always a stop of its own: the frame's
            // 641 024 ticks are no multiple of 5 000 (they were exactly 128 of them before #173), and the
            // per-frame rungs are the ladder a bisect reads — a grid that only sometimes lands on a
            // boundary would leave the ladder empty.
            long nextBoundary = (long)(done + 1) * Ticks.Frame;
            at = Math.Min(Math.Min(at + GridTicks, nextBoundary), end);
            machine.Engine.Run(at);

            // the grid, folded as its own fact: the register file's answers are behaviour too, and a
            // refactor that moves nothing but a stored byte must still be seen
            chain.GridSamples++;
            Mix(3);
            Mix(at);
            if (kind == Kind.Scu)
            {
                Mix(unchecked((long)machine.SystemControlUnit.RegistersFold()));

                // the 64-bit fold is a reading; the register file itself is not, so nothing else goes in
                Mix(machine.SystemControlUnit.CurrentLine);
                Mix(machine.SystemControlUnit.GroupDeliveries);
            }
            else
            {
                Mix(unchecked((long)machine.Timers.RegistersFold()));
            }

            if (at == nextBoundary)
            {
                done++;
                if (rungs.Contains(done))
                {
                    chain.Rungs.Add((done, Convert.ToHexString(hash.GetCurrentHash()).ToLowerInvariant()));
                }
            }
        }

        // the rungs are captured in frame order, so the ladder ends on the top one — the run's own length
        return chain;
    }

    /// <summary>Little-endian longs into the running hash, one reusable buffer and no allocation a wake.</summary>
    sealed class Folder(IncrementalHash hash)
    {
        readonly byte[] _number = new byte[8];

        internal void Add(long value)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(_number, value);
            hash.AppendData(_number);
        }

        internal void Add(ulong value) => Add(unchecked((long)value));
    }

    // =========================================================================================
    // The line formats. One line per wake; `k=v` tokens so a divergence can name the field.
    // =========================================================================================
    static string FormatScu(Engine.WakeFact fact, SystemControlUnit.TraceSample s, ReadOnlySpan<Record> records) =>
        $"{fact.Instant} {Reason(fact.Reason)} line={s.Line} start={s.LineStart} group={s.Group} " +
        $"de={Flag(s.De)} blank={Flag(s.Blank)} vbl={Flag(s.Vbl)} hbl={Flag(s.Hbl)} ipl={s.ResolvedLevel} " +
        $"memcfg={s.MemConfig:x2} rom0={Flag(s.RomAtZero)} dl={Deadline(fact.Deadline)} " +
        $"recs={fact.Records} fold={fact.RecordsFold:x16}{Records(records)}";

    static string FormatMfp(Engine.WakeFact fact, TimersAndEvents.TraceSample s, ReadOnlySpan<Record> records) =>
        $"{fact.Instant} {Reason(fact.Reason)} a={s.TimerA} b={s.TimerB} c={s.TimerC} d={s.TimerD} " +
        $"aexp={Expiry(s.AExpiry)} aedge={Expiry(s.AEdge)} cexp={Expiry(s.CExpiry)} dexp={Expiry(s.DExpiry)} " +
        $"bexp={Expiry(s.BExpiry)} arem={s.ARemainder} crem={s.CRemainder} lines={s.Lines:x2} " +
        $"pend={s.Pending:x4} en={s.Enabled:x4} msk={s.Masked:x4} ins={s.InService:x4} irq={Flag(s.Irq)} " +
        $"dl={Deadline(fact.Deadline)} recs={fact.Records} fold={fact.RecordsFold:x16}{Records(records)}";

    static string FormatScuGrid(long instant, SystemControlUnit scu)
    {
        SystemControlUnit.TraceSample s = scu.Sample();
        return $"grid {instant} rf={scu.RegistersFold():x16} line={s.Line} group={s.Group} de={Flag(s.De)} " +
               $"memcfg={s.MemConfig:x2} rom0={Flag(s.RomAtZero)}";
    }

    static string FormatMfpGrid(long instant, TimersAndEvents mfp)
    {
        TimersAndEvents.TraceSample s = mfp.Sample();
        return $"grid {instant} rf={mfp.RegistersFold():x16} r={mfp.RegisterFileAnswers()} a={s.TimerA} c={s.TimerC} " +
               $"b={s.TimerB} lines={s.Lines:x2} pend={s.Pending:x4} en={s.Enabled:x4} ins={s.InService:x4} irq={Flag(s.Irq)}";
    }

    static string Reason(WakeReason reason) => reason.Kind switch
    {
        WakeKind.Date => "date",
        WakeKind.Wire => $"wire:{reason.Channel.Name}#{reason.Seq}",
        WakeKind.OwnWrite => $"write:{reason.Channel.Name}",
        _ => "unknown",
    };

    static string Deadline(long deadline) => deadline == long.MaxValue ? "none" : deadline.ToString(CultureInfo.InvariantCulture);

    static string Expiry(long expiry) => expiry == long.MaxValue ? "none" : expiry.ToString(CultureInfo.InvariantCulture);

    static string Flag(bool value) => value ? "1" : "0";

    /// <summary>
    /// The records the wake appended, compactly: the channel's own name, the mask, the value and the
    /// instant. Six inline and a count past them — the write cap is 64, and a line that carried all of
    /// them would be the trace's longest thing for its least information (the fold has the rest).
    /// </summary>
    static string Records(ReadOnlySpan<Record> records)
    {
        if (records.Length == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder(" [");
        int shown = Math.Min(records.Length, 6);
        for (int index = 0; index < shown; index++)
        {
            if (index > 0)
            {
                text.Append(',');
            }

            Record record = records[index];
            text.Append(record.Channel.Name.Replace(" ", string.Empty, StringComparison.Ordinal))
                .Append('/').Append(record.Mask.ToString("x4", CultureInfo.InvariantCulture))
                .Append('/').Append(record.Value.ToString("x4", CultureInfo.InvariantCulture))
                .Append('@').Append(record.Instant.ToString(CultureInfo.InvariantCulture));
        }

        text.Append(']');
        if (records.Length > shown)
        {
            text.Append('+').Append((records.Length - shown).ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    // =========================================================================================
    // The golden files: gzip plus a sidecar, and the comparison that names the field that moved.
    // =========================================================================================
    // Assembled from ordinary literals, not a raw string: a file-wide `#if DEBUG` makes a line whose
    // first non-blank character is `#` a *directive* to the preprocessor that skipped it, and every line
    // of a comment header would be CS1024 in Release.
    static string ScriptedHeader(string chipName) => string.Join('\n',
    [
        "# the-st — the witness: one line per wake (#132)",
        $"# chip: {chipName}",
        $"# workload: scripted, {ScriptedFrames} frames from tick 0 — the register-file sweep at",
        "#   known instants, the modes the boot never uses, and the event inputs poked directly.",
        "# columns: instant reason <the chip's counters> dl=nextDeadline recs=<n> fold=<the wake's records>",
        $"# grid lines: \"grid <instant> rf=<the register file's answers, folded> ...\" every {GridTicks} ticks",
        "# a golden changes only through --re-bless, which prints lines moved, fields changed and the",
        "# first divergent instant.",
    ]);

    static string BootGoldenText(Kind kind, string chipName, int frames, BootChain chain)
    {
        string image = Path.Combine(Root, "roms", "emutos-1.4", "etos256uk.img");
        string imageSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(image))).ToLowerInvariant();

        var text = new StringBuilder();
        text.AppendLine("# the-st — the witness: the boot's per-wake hash chain (#132)");
        text.AppendLine($"# chip: {chipName}");
        text.AppendLine("# the boot is the hash-chain leg: one sha256 over every wake and every grid sample,");
        text.AppendLine("# the line count, the first and last lines, and a ladder of rungs — frames, frames/2, … —");
        text.AppendLine("# that a bisect halves through until a rung agrees with the golden.");
        text.AppendLine($"image={Path.GetFileName(image)}");
        text.AppendLine($"image_sha256={imageSha}");
        text.AppendLine($"frames={frames.ToString(CultureInfo.InvariantCulture)}");
        text.AppendLine($"grid_ticks={GridTicks.ToString(CultureInfo.InvariantCulture)}");
        text.AppendLine($"wakes={chain.Wakes.ToString(CultureInfo.InvariantCulture)}");
        text.AppendLine($"grid_samples={chain.GridSamples.ToString(CultureInfo.InvariantCulture)}");
        foreach ((int rung, string hash) in chain.Rungs)
        {
            text.AppendLine($"rung {rung.ToString(CultureInfo.InvariantCulture)} {hash}");
        }

        text.AppendLine($"first={chain.FirstLine}");
        text.AppendLine($"last={chain.LastLine}");
        return text.ToString();
    }

    static void ReBless(string header, string goldenPath, string sidecarPath, List<string> lines, string sha, string chipName)
    {
        List<string> old = File.Exists(goldenPath) ? ReadGolden(goldenPath) : new List<string>();

        int differing = 0;
        string? first = null;
        var fields = new List<string>();
        for (int index = 0; index < Math.Max(old.Count, lines.Count); index++)
        {
            string? before = index < old.Count ? old[index] : null;
            string? after = index < lines.Count ? lines[index] : null;
            if (before is not null && after is not null && string.Equals(before, after, StringComparison.Ordinal))
            {
                continue;
            }

            differing++;
            first ??= after ?? before;
            if (before is not null && after is not null)
            {
                foreach ((string key, string _, string _) in FieldDiff(before, after).Take(3))
                {
                    if (!fields.Contains(key))
                    {
                        fields.Add(key);
                    }
                }
            }
        }

        Console.WriteLine($"   re-bless — {Path.GetFileName(goldenPath)} rewritten");
        Console.WriteLine($"      lines: {Program.Number(old.Count)} → {Program.Number(lines.Count)} ({Program.Number(differing)} moved)");
        Console.WriteLine($"      fields that moved: {(fields.Count == 0 ? "none" : string.Join(", ", fields))}");
        Console.WriteLine($"      first divergent instant: {(first is null
            ? old.Count == 0 ? "none — the file is new" : "none — the trace did not move"
            : first.Split(' ')[first.StartsWith("grid", StringComparison.Ordinal) ? 1 : 0])}");
        Console.WriteLine($"      sha256 of the content: {sha}");

        Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
        using (var file = File.Create(goldenPath))
        using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize, leaveOpen: false))
        using (var writer = new StreamWriter(gzip, new UTF8Encoding(false)))
        {
            writer.Write(header);
            writer.Write('\n');
            foreach (string line in lines)
            {
                writer.Write(line);
                writer.Write('\n');
            }
        }

        long bytes = new FileInfo(goldenPath).Length;
        File.WriteAllText(
            sidecarPath,
            string.Join('\n',
            [
                "# the-st — the witness's golden (#132)",
                $"golden={Path.GetFileName(goldenPath)}",
                $"chip={chipName}",
                $"workload=scripted, {ScriptedFrames} frames from tick 0",
                $"sha256={sha}",
                "# sha256 is over the trace's own text (the golden decompressed), never over the gzip: the",
                "# deflate stream is an implementation's business and a compiler upgrade must not re-bless.",
                "# bytes is the gzip's size when blessed — a reading, never a verdict.",
                $"lines={lines.Count.ToString(CultureInfo.InvariantCulture)}",
                $"bytes={bytes.ToString(CultureInfo.InvariantCulture)}",
                string.Empty,
            ]));

        Check(true,
            "the golden is blessed",
            $"{Program.Number(lines.Count)} lines, {Program.Number(bytes)} bytes of gzip, sha256 {sha}");
    }

    /// <summary>The first differing lines, and for each the token that moved — a name, not an offset.</summary>
    static void ReportDivergence(List<string> golden, List<string> run)
    {
        int shown = 0;
        for (int index = 0; index < Math.Max(golden.Count, run.Count) && shown < LinesShown; index++)
        {
            string? before = index < golden.Count ? golden[index] : null;
            string? after = index < run.Count ? run[index] : null;
            if (before is not null && after is not null && string.Equals(before, after, StringComparison.Ordinal))
            {
                continue;
            }

            shown++;
            Console.WriteLine($"   line {Program.Number(index + 1)}:");
            Console.WriteLine($"     golden: {before ?? "(the golden ended)"}");
            Console.WriteLine($"     run:    {after ?? "(the run ended)"}");

            if (before is not null && after is not null)
            {
                foreach ((string key, string was, string now) in FieldDiff(before, after))
                {
                    Console.WriteLine($"       {key}: {was} → {now}");
                }
            }
        }

        if (golden.Count != run.Count)
        {
            Console.WriteLine($"   the golden holds {Program.Number(golden.Count)} lines, the run {Program.Number(run.Count)}");
        }
    }

    /// <summary>The tokens that differ, by name: `line`, `group`, `dl`, `fold`, the records, the reason.</summary>
    static IEnumerable<(string Key, string Was, string Now)> FieldDiff(string before, string after)
    {
        var first = Tokens(before);
        var second = Tokens(after);

        if (first.Count != second.Count)
        {
            yield return ("token count", first.Count.ToString(CultureInfo.InvariantCulture), second.Count.ToString(CultureInfo.InvariantCulture));
        }

        for (int index = 0; index < Math.Min(first.Count, second.Count); index++)
        {
            if (!string.Equals(first[index].Value, second[index].Value, StringComparison.Ordinal))
            {
                yield return (first[index].Key, first[index].Value, second[index].Value);
            }
        }
    }

    static List<(string Key, string Value)> Tokens(string line)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tokens = new List<(string, string)>(parts.Length);
        bool grid = parts.Length > 0 && parts[0] == "grid";

        for (int index = 0; index < parts.Length; index++)
        {
            string part = parts[index];
            int equals = part.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0)
            {
                tokens.Add((part[..equals], part[(equals + 1)..]));
                continue;
            }

            string key = index switch
            {
                0 => grid ? "kind" : "instant",
                1 => grid ? "instant" : "reason",
                _ => part.StartsWith('[') ? "records" : $"field{index}",
            };

            tokens.Add((key, part));
        }

        return tokens;
    }

    static List<string> ReadGolden(string path)
    {
        using FileStream file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith('#'))
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    static (string Sha, int Lines, long Bytes) ReadSidecar(string path)
    {
        string sha = string.Empty;
        int lines = 0;
        long bytes = 0;
        foreach (string line in File.ReadLines(path))
        {
            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
            {
                continue;
            }

            string key = line[..equals];
            string value = line[(equals + 1)..].Trim();
            switch (key)
            {
                case "sha256":
                    sha = value;
                    break;
                case "lines":
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out lines);
                    break;
                case "bytes":
                    long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes);
                    break;
            }
        }

        return (sha, lines, bytes);
    }

    /// <summary>
    /// The byte size is a reading, never a verdict: the content's own sha256 is what the check compares,
    /// because a deflate stream is an implementation's business and a compiler upgrade must not force a
    /// re-bless. The number is still printed — it is what a commit message quotes.
    /// </summary>
    static void ReportBytes(string goldenPath, long bytes)
    {
        long actual = new FileInfo(goldenPath).Length;
        Console.WriteLine($"   note  the golden is {Program.Number(actual)} bytes of gzip; its sidecar records {Program.Number(bytes)}");
    }

    /// <summary>The highest rung the golden and the run agree on, and the first that moved — the bisect's answer, in frames.</summary>
    static (int Agreed, int Moved) LadderMove(string goldenPath, List<(int Frames, string Hash)> rungs)
    {
        int agreed = 0;
        int moved = 0;
        foreach ((int frames, string hash) in rungs)
        {
            string? recorded = ReadBootRung(goldenPath, frames);
            if (recorded is null)
            {
                continue;
            }

            if (string.Equals(recorded, hash, StringComparison.Ordinal))
            {
                agreed = Math.Max(agreed, frames);
            }
            else if (moved == 0)
            {
                moved = frames;
            }
        }

        return (agreed, moved);
    }

    static string? ReadBootRung(string path, int frames)
    {
        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[0] == "rung"
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rung)
                && rung == frames)
            {
                return parts[2];
            }
        }

        return null;
    }

    static int? ReadBootFrames(string path)
    {
        foreach (string line in File.ReadLines(path))
        {
            if (line.StartsWith("frames=", StringComparison.Ordinal)
                && int.TryParse(line[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frames))
            {
                return frames;
            }
        }

        return null;
    }

    static long ReadBootWakes(string path)
    {
        foreach (string line in File.ReadLines(path))
        {
            if (line.StartsWith("wakes=", StringComparison.Ordinal)
                && long.TryParse(line[6..], NumberStyles.Integer, CultureInfo.InvariantCulture, out long wakes))
            {
                return wakes;
            }
        }

        return 0;
    }

    static string KindName(Kind kind) => kind == Kind.Scu ? "scu" : "mfp";

    static string ContentSha(IReadOnlyList<string> lines)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var text = new UTF8Encoding(false);
        byte[] newline = text.GetBytes("\n");
        foreach (string line in lines)
        {
            hash.AppendData(text.GetBytes(line));
            hash.AppendData(newline);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>The repository's root, from the binary's own place: bin/&lt;config&gt;/net11.0 → five up.</summary>
    static string RepoRoot()
    {
        string? directory = AppContext.BaseDirectory;
        for (int up = 0; up < 6 && directory is not null; up++)
        {
            if (File.Exists(Path.Combine(directory, "TheST.sln")))
            {
                return directory;
            }

            directory = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(directory));
        }

        return Directory.GetCurrentDirectory();
    }

    static readonly string Root = RepoRoot();

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        Fail(what, detail);
    }

    static void Fail(string what, string? detail = null)
    {
        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif