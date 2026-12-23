#if DEBUG
// ============================================================================================
// check-video-oracles — the video subsystem as seen from the CPU, against BOTH vendored oracles.
//
// The tables are the suite:
//   video-oracle-probes.tsv     one row per fixed bus script, with Hatari and Steem expectations
//   video-oracle-scenarios.tsv  the stateful/timed rows that need a C# scenario driver
//
// Every expectation is transcribed from the vendored sources in this repository:
//   Steem  steemsse-V4.2.0_R10/steem/{ior,iow,mmu,shifter,glue,shifter}.cpp
//   Hatari hatari/src/{video,ioMemTabSTE,ioMem,m68000}.c
// The primary-source checks are the repo's own studies and archive:
//   research/gst-shifter-implementation.md, research/gstmcu-silicon-implementation.md,
//   research/archive/ste-hardware-overview.md, research/archive/ste-study-transcript.md,
//   design/video.md, design/system-control-unit.md.
//
// No product code is changed by this check. A row whose `ours` column differs from both oracle
// columns is printed as a finding with its verdict (which implementation the evidence supports)
// and reference; a row where the oracles disagree is printed as an oracle-split finding. All rows
// still execute against the live Machine through the System Control Unit bus; the recorded
// `ours` column is the model's current law so a later fix deliberately trips this suite.
//
// The bus scripts use the same 68000 protocol as WorkloadDriver: `wb/rb` are byte cycles (the
// CPU's low-lane wire value), `ww/rw` are word cycles (D15–D8 even, D7–D0 odd), `d N` waits N
// ticks. The suite honours the address convention: a word access is at an even address, an odd
// address is a byte access whose lane the SCU decodes.
// ============================================================================================

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class VideoOracleChecks
{
    static int _checks;
    static int _failures;

    static readonly HashSet<string> Verdicts =
        ["agree", "oracles-right", "hatari-right", "steem-right", "ours-right", "oracle-split", "open"];

    internal static int Run()
    {
        _checks = 0;
        _failures = 0;
        Console.WriteLine("check-video-oracles — CPU-visible video subsystem vs Steem and Hatari");
        Console.WriteLine();

        List<ProbeRow> probes = LoadRows("video-oracle-probes.tsv");
        List<ProbeRow> scenarios = LoadRows("video-oracle-scenarios.tsv");

        Check(probes.Count > 0 && scenarios.Count > 0,
            "both oracle tables load and carry rows",
            $"probes={probes.Count}, scenarios={scenarios.Count}");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ProbeRow row in probes.Concat(scenarios))
        {
            Check(ids.Add(row.Id), $"row id {row.Id} is unique", row.Id);
            Check(row.Hatari.Length > 0 && row.Steam.Length > 0 && row.Ours.Length > 0
                  && row.Verdict.Length > 0 && row.Refs.Length > 0 && row.Note.Length > 0,
                $"row {row.Id} has both oracle columns, ours, verdict, refs and note",
                "complete");
            Check(Verdicts.Contains(row.Verdict),
                $"row {row.Id} carries a known verdict",
                row.Verdict);
        }

        Console.WriteLine();
        Console.WriteLine($"1. fixed bus probes — video-oracle-probes.tsv ({probes.Count} scripts)");

        var findings = new List<(ProbeRow Row, string Kind)>();
        foreach (ProbeRow row in probes)
        {
            string observed;
            try
            {
                observed = ExecuteScript(row);
            }
            catch (Exception exception)
            {
                observed = $"THREW {exception.GetType().Name}: {exception.Message}";
            }

            bool current = observed == row.Ours;
            Check(current,
                $"{row.Id} current model law",
                current ? observed : $"observed `{observed}` != recorded `{row.Ours}`");

            string kind = Classify(row);
            if (kind != "agree")
            {
                findings.Add((row, kind));
            }

            if (kind == "agree" && row.Verdict != "agree")
            {
                Check(false, $"{row.Id} verdict metadata", $"all three agree but verdict is {row.Verdict}");
            }

            if (kind != "agree" && row.Verdict == "agree")
            {
                Check(false, $"{row.Id} verdict metadata", $"{kind} but verdict is agree");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"2. stateful / timed scenarios — video-oracle-scenarios.tsv ({scenarios.Count} scripts)");

        foreach (ProbeRow row in scenarios)
        {
            string observed;
            try
            {
                observed = ExecuteScenario(row.Script);
            }
            catch (Exception exception)
            {
                observed = $"THREW {exception.GetType().Name}: {exception.Message}";
            }

            bool current = observed == row.Ours;
            Check(current,
                $"{row.Id} current model law",
                current ? observed : $"observed `{observed}` != recorded `{row.Ours}`");

            string kind = Classify(row);
            if (kind != "agree")
            {
                findings.Add((row, kind));
            }

            if (kind == "agree" && row.Verdict != "agree")
            {
                Check(false, $"{row.Id} verdict metadata", $"all three agree but verdict is {row.Verdict}");
            }

            if (kind != "agree" && row.Verdict == "agree")
            {
                Check(false, $"{row.Id} verdict metadata", $"{kind} but verdict is agree");
            }
        }

        Console.WriteLine();
        Console.WriteLine("3. findings — discrepancies with Steem/Hatari and oracle splits");

        int bothDiffer = 0, splitHatari = 0, splitSteem = 0, splitNeither = 0, agree = 0;
        foreach (ProbeRow row in probes.Concat(scenarios))
        {
            string kind = Classify(row);
            switch (kind)
            {
                case "agree":
                    agree++;
                    break;
                case "diverges-both":
                    bothDiffer++;
                    Console.WriteLine($"   DIFF  {row.Id} [{kind}] verdict={row.Verdict}");
                    Console.WriteLine($"         ours   : {row.Ours}");
                    Console.WriteLine($"         hatari : {row.Hatari}");
                    Console.WriteLine($"         steem  : {row.Steam}");
                    Console.WriteLine($"         refs   : {row.Refs}");
                    Console.WriteLine($"         reason : {row.Note}");
                    break;
                case "split-H":
                    splitHatari++;
                    PrintSplit(row, kind, "matches Hatari only");
                    break;
                case "split-S":
                    splitSteem++;
                    PrintSplit(row, kind, "matches Steem only");
                    break;
                case "split-N":
                    splitNeither++;
                    PrintSplit(row, kind, "matches neither oracle");
                    break;
            }
        }

        Console.WriteLine();
        Console.WriteLine($"summary: agree={agree} diverges-both={bothDiffer} oracle-split(Hatari-only)={splitHatari} oracle-split(Steem-only)={splitSteem} oracle-split(neither)={splitNeither} total={probes.Count + scenarios.Count}");
        Check(agree + bothDiffer + splitHatari + splitSteem + splitNeither == probes.Count + scenarios.Count,
            "every table row is classified exactly once",
            "census complete");
        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"video-oracles PASS — {_checks} check(s); {bothDiffer} divergence(s) vs both oracles, {splitHatari + splitSteem + splitNeither} oracle split(s)"
            : $"video-oracles FAIL — {_failures} failed of {_checks} check(s)");
        return _failures == 0 ? 0 : 1;
    }

    static void PrintSplit(ProbeRow row, string kind, string what)
    {
        Console.WriteLine($"   SPLIT {row.Id} [{kind}] ({what}) verdict={row.Verdict}");
        Console.WriteLine($"         ours   : {row.Ours}");
        Console.WriteLine($"         hatari : {row.Hatari}");
        Console.WriteLine($"         steem  : {row.Steam}");
        Console.WriteLine($"         refs   : {row.Refs}");
        Console.WriteLine($"         reason : {row.Note}");
    }

    static string Classify(ProbeRow row)
    {
        bool matchH = row.Ours == row.Hatari;
        bool matchS = row.Ours == row.Steam;
        if (row.Hatari == row.Steam)
        {
            return matchH ? "agree" : "diverges-both";
        }

        return (matchH, matchS) switch
        {
            (true, false) => "split-H",
            (false, true) => "split-S",
            (false, false) => "split-N",
            _ => "agree",
        };
    }

    // ---- table loading ---------------------------------------------------------------------

    sealed record ProbeRow(string Id, string Area, string Script, string Hatari, string Steam, string Ours,
        string Verdict, string Refs, string Note);

    static List<ProbeRow> LoadRows(string name)
    {
        string path = LocateHarnessFile(name);
        var rows = new List<ProbeRow>();
        int lineNo = 0;
        foreach (string line in File.ReadLines(path))
        {
            lineNo++;
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != 9)
            {
                throw new FormatException($"{name}:{lineNo}: expected 9 columns, got {fields.Length}");
            }

            if (lineNo == 1 && fields[0] == "id")
            {
                continue;
            }

            rows.Add(new ProbeRow(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5],
                fields[6], fields[7], fields[8]));
        }

        return rows;
    }

    static string LocateHarnessFile(string name)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(dir, "tools", "validation-harness", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        string relative = Path.Combine(Directory.GetCurrentDirectory(), "tools", "validation-harness", name);
        if (File.Exists(relative))
        {
            return relative;
        }

        throw new FileNotFoundException($"{name} not found beside the harness or at the repo root");
    }

    // ---- fixed bus scripts -----------------------------------------------------------------

    static string ExecuteScript(ProbeRow row)
    {
        string[] commands = row.Script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var bench = new OracleBench();
        var plan = new List<PlanStep>();
        long at = 1_000;
        foreach (string raw in commands)
        {
            string[] parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string op = parts[0].ToLowerInvariant();
            if (op == "d")
            {
                at += int.Parse(parts[1], CultureInfo.InvariantCulture);
                continue;
            }

            uint address = uint.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            ushort value = parts.Length > 2
                ? ushort.Parse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : (ushort)0;
            bool write = op[0] == 'w';
            bool isByte = op[1] == 'b';
            if (write)
            {
                bench.Write(at, address, value, bytes: isByte);
            }
            else
            {
                bench.Read(at, address, bytes: isByte);
            }

            plan.Add(new PlanStep(false, write, isByte, address, value));
            at += 100;
        }

        bench.RunTo(at + 200);

        var tokens = new List<string>();
        int answerIndex = 0;
        int faultIndex = 0;
        foreach (PlanStep step in plan)
        {
            bool faulted = faultIndex < bench.Driver.Faulted.Count && bench.Driver.Faulted[faultIndex++];
            if (step.IsWrite)
            {
                tokens.Add(faulted ? "BERR" : "ok");
                continue;
            }

            ushort answer = answerIndex < bench.Driver.Answers.Count ? bench.Driver.Answers[answerIndex++] : (ushort)0;
            tokens.Add(faulted ? "BERR" : step.IsByte ? $"{(answer & 0xFF):X4}" : $"{answer:X4}");
        }

        return string.Join(' ', tokens);
    }

    readonly record struct PlanStep(bool IsDisk, bool IsWrite, bool IsByte, uint Address, ushort Value);

    // ---- stateful scenarios ----------------------------------------------------------------

    static string ExecuteScenario(string name) => name switch
    {
        "linewidth_stride" => ScenarioLinewidthStride(),
        "counter_quantum" => ScenarioCounterQuantum(),
        "counter_high_mask" => ScenarioCounterHighMask(),
        "counter_low_bit0" => ScenarioCounterLowBit0(),
        "counter_write_bytes" => ScenarioCounterWriteBytes(),
        "mode3_raster" => ScenarioMode3Raster(),
        "mode_8261_shifter" => ScenarioMode8261Shifter(),
        "mono_monitor_readback" => ScenarioMonoMonitorReadback(),
        "reset_video_registers" => ScenarioResetVideoRegisters(),
        "reset_mode_timing" => ScenarioResetModeTiming(),
        "mode_switch_midline" => ScenarioModeSwitchMidline(),
        "sync_60hz_raster" => ScenarioSync60HzRaster(),
        "palette_all_16" => ScenarioPaletteAll16(),
        _ => throw new InvalidOperationException($"unknown scenario `{name}`"),
    };

    static string ScenarioLinewidthStride()
    {
        int low0 = Stride(0, mono: false);
        int low1 = Stride(1, mono: false);
        int low2 = Stride(2, mono: false);
        int mono0 = Stride(0, mono: true);
        int mono1 = Stride(1, mono: true);
        return $"low0={low0} low1={low1} low2={low2} mono0={mono0} mono1={mono1}";
    }

    /// <summary>
    /// The video counter's bytes at the start of the second active line (line 40 colour, line 67
    /// mono): base $020000 plus one line's stride. Reads are staged before DE opens so the counter
    /// holds the reload value.
    /// </summary>
    static int Stride(int linewidth, bool mono)
    {
        var bench = new OracleBench(mono ? TheST.Machine.Monitor.Mono : TheST.Machine.Monitor.Colour);
        if (mono)
        {
            // the high-res raster is selected the way software selects it: one store to $FF8260
            // (the GSTMCU's timing latch takes the mode, the Shifter's plane latch takes it too)
            bench.Write(100, 0xFF8260, 0x02, bytes: true);
        }

        bench.Write(200, 0xFF8201, 0x02, bytes: true);
        bench.Write(300, 0xFF8203, 0x00, bytes: true);
        bench.Write(400, 0xFF820D, 0x00, bytes: true);
        bench.Write(500, 0xFF820F, (ushort)linewidth, bytes: true);

        // #404 re-base: after reset the sync latch is 60 Hz, so the colour field's active lines are
        // 34…233 — the second active line is 35, not 40 (line 40 was the old 50 Hz table's second
        // active line, FirstActive = 39). A 60 Hz line is 508 CPU clocks = 2 032 ticks (engine §4.2),
        // a high-res line 896 ticks; the bench's lineStart is the line's own start.
        int line = mono ? 67 : 35;
        // #492: the base latches are read only at the `FRAME` pulse (the field's wrap), so the
        // stores of the first field are invisible — the sample line sits one field later
        // (60 Hz colour field 263 × 2 032 ticks; the mono field 501 × 896).
        long field = mono ? 501L * SystemControlUnit.MonoLineTicks : 263L * 2_032;
        long lineStart = field + ((long)line * (mono ? SystemControlUnit.MonoLineTicks : 2_032));

        // The bus answer lands AckStrobe later (16 ticks from an external-slot assertion, and the
        // three reads chain at 16-tick steps): assert at lineStart-8 so the three byte answers land
        // at lineStart+8, +24 and +40 — after the reload and before DE opens (#452).
        bench.Read(lineStart - 8, 0xFF8209, bytes: true);
        bench.Read(lineStart - 8, 0xFF8207, bytes: true);
        bench.Read(lineStart - 8, 0xFF8205, bytes: true);
        bench.RunTo(lineStart + 400);

        var answers = bench.Driver.Answers;
        uint address = ((uint)answers[2] << 16) | ((uint)answers[1] << 8) | answers[0];
        return (int)(address - 0x020000);
    }

    static string ScenarioCounterQuantum()
    {
        // One single-read bench per sample: a bus cycle's answer is ~40 ticks after assertion, so a
        // sequence of reads in one bench cannot be spaced 32 ticks apart. Every bench samples the
        // same line at lineStart+800+32*step, whose answer lands at a fixed +40 offset.
        var lows = new List<int>();
        for (int step = 0; step < 5; step++)
        {
            var bench = new OracleBench();
            long lineStart = 100L * SystemControlUnit.LineTicks;
            bench.Read(lineStart + 800 + (step * 32), 0xFF8209, bytes: true);
            bench.RunTo(lineStart + 1_200);
            lows.Add(bench.Driver.Answers[0] & 0xFF);
        }

        var deltas = new List<string>();
        for (int step = 1; step < lows.Count; step++)
        {
            int delta = (lows[step] - lows[step - 1]) & 0xFF;
            deltas.Add(delta.ToString(CultureInfo.InvariantCulture));
        }

        return $"deltas={string.Join(',', deltas)}";
    }

    static string ScenarioCounterHighMask()
    {
        var bench = new OracleBench();
        long lineStart = 100L * SystemControlUnit.LineTicks;
        bench.Write(lineStart + 1_000, 0xFF8205, 0xFF, bytes: true);
        bench.Read(lineStart + 1_100, 0xFF8205, bytes: true);
        bench.RunTo(lineStart + 1_500);
        return $"high={(bench.Driver.Answers[0] & 0xFF):X2}";
    }

    static string ScenarioCounterLowBit0()
    {
        var bench = new OracleBench();
        long lineStart = 100L * SystemControlUnit.LineTicks;
        bench.Write(lineStart + 1_000, 0xFF8209, 0xA9, bytes: true);
        bench.Read(lineStart + 1_100, 0xFF8209, bytes: true);
        bench.RunTo(lineStart + 1_500);
        return $"parity={(bench.Driver.Answers[0] & 1)}";
    }

    static string ScenarioCounterWriteBytes()
    {
        var bench = new OracleBench();
        long lineStart = 100L * SystemControlUnit.LineTicks;
        bench.Write(lineStart + 1_000, 0xFF8205, 0x02, bytes: true);
        bench.Write(lineStart + 1_050, 0xFF8207, 0x34, bytes: true);
        bench.Write(lineStart + 1_100, 0xFF8209, 0x20, bytes: true);
        bench.Read(lineStart + 1_200, 0xFF8205, bytes: true);
        bench.Read(lineStart + 1_300, 0xFF8207, bytes: true);
        bench.Read(lineStart + 1_400, 0xFF8209, bytes: true);
        bench.RunTo(lineStart + 1_800);

        var answers = bench.Driver.Answers;
        return $"hi={(answers[0] & 0xFF):X2} mid={(answers[1] & 0xFF):X2} low_even={(answers[2] & 1) == 0}";
    }

    static string ScenarioMode3Raster()
    {
        var bench = new OracleBench();
        bench.Write(100, 0xFF8260, 0x03, bytes: true);
        bench.RunTo(200_000);
        return $"lines={bench.Machine.SystemControlUnit.RasterNow.Lines} raster={bench.Machine.Video.Raster}";
    }

    static string ScenarioMode8261Shifter()
    {
        var bench = new OracleBench();
        bench.Write(100, 0xFF8260, 0x00, bytes: true);
        bench.Write(200, 0xFF8261, 0x02, bytes: true);
        bench.RunTo(10_000);
        // the oracles' vocabulary: high is the Shifter's one-plane (mono-plane) mode
        string shifter = bench.Machine.Video.Mode switch
        {
            VideoMode.Mono => "high",
            VideoMode.Medium => "medium",
            _ => "low",
        };
        return $"shifter={shifter}";
    }

    static string ScenarioMonoMonitorReadback()
    {
        var bench = new OracleBench(TheST.Machine.Monitor.Mono);
        bench.Write(100, 0xFF8260, 0x00, bytes: true);
        bench.Read(200, 0xFF8260, bytes: true);
        bench.RunTo(1_000);
        return $"read={(bench.Driver.Answers[0] & 0xFF):X2}";
    }

    static string ScenarioResetVideoRegisters()
    {
        var bench = new OracleBench();
        bench.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, true);
        bench.Write(100, 0xFF820A, 0x02, bytes: true);
        bench.Write(200, 0xFF8265, 0x01, bytes: true);
        bench.Read(3_000, 0xFF820A, bytes: true);
        bench.Read(3_100, 0xFF8260, bytes: true);
        bench.Read(3_200, 0xFF8265, bytes: true);
        bench.RunTo(1_000);
        bench.Machine.Reset();
        bench.RunTo(4_000);

        var answers = bench.Driver.Answers;
        return $"820A={(answers[0] & 0xFF):X2} 8260={(answers[1] & 0xFF):X2} 8265={(answers[2] & 0xFF):X2}";
    }

    static string ScenarioModeSwitchMidline()
    {
        var bench = new OracleBench();
        long lineStart = 100L * SystemControlUnit.LineTicks;
        bench.Write(lineStart + 1_000, 0xFF8260, 0x02, bytes: true);
        try
        {
            bench.RunTo(lineStart + 2_000);
            return "switch=ok";
        }
        catch (InvalidOperationException)
        {
            return "switch=assertion";
        }
    }

    static string ScenarioResetModeTiming()
    {
        var bench = new OracleBench();
        bench.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, true);
        bench.RunTo(1_000);
        bench.Machine.Reset();
        bench.RunTo(10_000);
        return $"lines={bench.Machine.SystemControlUnit.RasterNow.Lines}";
    }

    static string ScenarioSync60HzRaster()
    {
        int sixty = SyncLines(0x00);
        int fifty = SyncLines(0x02);
        return $"00={sixty} 02={fifty}";
    }

    static int SyncLines(byte sync)
    {
        var bench = new OracleBench();
        bench.Write(100, 0xFF820A, sync, bytes: true);
        bench.RunTo(10_000);
        return bench.Machine.SystemControlUnit.RasterNow.Lines;
    }

    static string ScenarioPaletteAll16()
    {
        var bench = new OracleBench();
        long at = 100;
        for (int index = 0; index < 16; index++)
        {
            ushort word = (ushort)(0xF000 | (index << 8) | (index << 4) | index);
            bench.Write(at, (uint)(0xFF8240 + (index * 2)), word);
            at += 100;
        }

        at += 100;
        for (int index = 0; index < 16; index++)
        {
            bench.Read(at, (uint)(0xFF8240 + (index * 2)));
            at += 100;
        }

        bench.RunTo(at + 200);

        var answers = bench.Driver.Answers;
        int good = 0;
        for (int index = 0; index < 16; index++)
        {
            ushort expected = (ushort)(((0xF000 | (index << 8) | (index << 4) | index) & 0x0FFF));
            if (answers[index] == expected)
            {
                good++;
            }
        }

        return $"masked={good}/16";
    }

    // ---- bench -----------------------------------------------------------------------------

    sealed class OracleBench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal OracleBench(TheST.Machine.Monitor monitor = TheST.Machine.Monitor.Colour)
        {
            Machine = new MachineModel(monitor);
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
        }

        internal MachineModel Machine { get; }
        internal WorkloadDriver Driver => _driver;

        internal void Write(long at, uint address, ushort value, bool bytes = false) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, value, bytes));

        internal void Read(long at, uint address, bool bytes = false) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0, bytes));

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                Machine.SystemControlUnit.Launch();
                Machine.Video.Launch();
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        _checks++;
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif