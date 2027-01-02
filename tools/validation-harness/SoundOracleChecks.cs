#if DEBUG
// ============================================================================================
// check-sound-oracles — the sound subsystem as seen from the CPU, against BOTH vendored oracles.
//
// The tables are the suite:
//   sound-oracle-probes.tsv     one row per fixed bus script, with Hatari and Steem expectations
//   sound-oracle-scenarios.tsv  the stateful/timed rows that need a C# scenario driver
//
// Every expectation is transcribed from the vendored sources in this repository:
//   Steem  steemsse-V4.2.0_R10/steem/{ior,iow,mmu,shifter}.cpp
//   Hatari hatari/src/{psg,dmaSnd,ioMemTabSTE,ioMem,mfp}.c
// No product code is changed by this check. A row whose `ours` column differs from both oracle
// columns is printed as a finding with its verdict (which implementation the evidence supports)
// and reference; a row where the oracles disagree is printed as an oracle-split finding. All rows
// still execute against the live Machine through the System Control Unit bus; the recorded
// `ours` column is the model's current law so a later fix deliberately trips this suite.
//
// The bus scripts use the same 68000 protocol as WorkloadDriver: `wb/rb` are byte cycles (the
// CPU's low-lane wire value), `ww/rw` are word cycles (D15–D8 even, D7–D0 odd), `d N` waits N
// ticks, and `disk` observes Disk.SelectedDrive after the preceding PSG port-A writes.
// ============================================================================================

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class SoundOracleChecks
{
    static int _checks;
    static int _failures;

    static readonly HashSet<string> Verdicts =
        ["agree", "oracles-right", "hatari-right", "steem-right", "ours-right", "oracle-split", "open"];

    internal static int Run()
    {
        _checks = 0;
        _failures = 0;
        Console.WriteLine("check-sound-oracles — CPU-visible sound subsystem vs Steem and Hatari");
        Console.WriteLine();

        List<ProbeRow> probes = LoadRows("sound-oracle-probes.tsv");
        List<ProbeRow> scenarios = LoadRows("sound-oracle-scenarios.tsv");

        Check(probes.Count > 0 && scenarios.Count > 0,
            "both oracle tables load and carry rows",
            $"probes={probes.Count}, scenarios={scenarios.Count}");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (ProbeRow row in probes.Concat(scenarios))
        {
            Check(ids.Add(row.Id),
                $"row id {row.Id} is unique",
                row.Id);
            Check(row.Hatari.Length > 0 && row.Steam.Length > 0 && row.Ours.Length > 0
                  && row.Verdict.Length > 0 && row.Refs.Length > 0 && row.Note.Length > 0,
                $"row {row.Id} has both oracle columns, ours, verdict, refs and note",
                "complete");
            Check(Verdicts.Contains(row.Verdict),
                $"row {row.Id} carries a known verdict",
                row.Verdict);
        }

        Console.WriteLine();
        Console.WriteLine($"1. fixed bus probes — sound-oracle-probes.tsv ({probes.Count} scripts)");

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
        Console.WriteLine($"2. stateful / timed scenarios — sound-oracle-scenarios.tsv ({scenarios.Count} scripts)");

        foreach (ProbeRow row in scenarios)
        {
            string observed = ExecuteScenario(row.Script);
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
            ? $"sound-oracles PASS — {_checks} check(s); {bothDiffer} divergence(s) vs both oracles, {splitHatari + splitSteem + splitNeither} oracle split(s)"
            : $"sound-oracles FAIL — {_failures} failed of {_checks} check(s)");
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

            if (op == "disk")
            {
                plan.Add(new PlanStep(true, false, false, 0, 0));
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
                bench.Write(at, address, value, isByte);
            }
            else
            {
                bench.Read(at, address, isByte);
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
            if (step.IsDisk)
            {
                tokens.Add(bench.Machine.Disk.SelectedDrive.ToString(CultureInfo.InvariantCulture));
                continue;
            }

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
        "mw_shift_orientation" => ScenarioMwShiftOrientation(),
        "mw_data_during" => ScenarioMwDataDuring(),
        "mw_mask_during" => ScenarioMwMaskDuring(),
        "mw_late_530" => ScenarioMwLate530(),
        "mw_byte_data_lane" => ScenarioMwByteDataLane(),
        "dma_stop_counter" => ScenarioDmaStopCounter(),
        "dma_empty_loop_sint" => ScenarioDmaEmptyLoopSint(),
        "sint_gpip_while_playing" => ScenarioSintGpipWhilePlaying(),
        "sint_boundary_gpip" => ScenarioSintBoundaryGpip(),
        "samp_rates" => ScenarioSampRates(),
        _ => throw new InvalidOperationException($"unknown scenario `{name}`"),
    };

    static string ScenarioMwShiftOrientation()
    {
        var maskBench = new OracleBench();
        maskBench.Write(1_000, 0xFF8924, 0x0FFE);
        maskBench.Write(1_200, 0xFF8922, 0xA5F1);
        maskBench.Read(1_400, 0xFF8924);
        maskBench.RunTo(1_800);

        var dataBench = new OracleBench();
        dataBench.Write(1_000, 0xFF8924, 0x0FFE);
        dataBench.Write(1_200, 0xFF8922, 0xA5F1);
        dataBench.Read(1_400, 0xFF8922);
        dataBench.RunTo(1_800);

        ushort mask = maskBench.Driver.Answers[0];
        ushort data = dataBench.Driver.Answers[0];
        int rotation = -1;
        for (int k = 0; k < 16; k++)
        {
            if (RotateLeft(0x0FFE, k) == mask)
            {
                rotation = k;
                break;
            }
        }

        if (rotation <= 0 || rotation >= 16)
        {
            return $"mask=other:{mask:X4} data=other:{data:X4}";
        }

        ushort oracleData = (ushort)((0xA5F1 << rotation) & 0xFFFF);
        ushort lowData = (ushort)(0xA5F1 & ((1 << (16 - rotation)) - 1));
        string maskKind = "rotated";
        string dataKind = data == oracleData
            ? (data == lowData ? "both" : "left-shift")
            : data == lowData ? "low-unshifted" : $"other:{data:X4}";
        return $"mask={maskKind} data={dataKind}";
    }

    static ushort RotateLeft(ushort value, int count)
    {
        count &= 15;
        if (count == 0)
        {
            return value;
        }

        return (ushort)(((value << count) | (value >> (16 - count))) & 0xFFFF);
    }

    static string ScenarioMwDataDuring()
    {
        var bench = new OracleBench();
        bench.Write(1_000, 0xFF8924, 0x0FFE);
        bench.Write(1_200, 0xFF8922, 0x1234);
        bench.Write(1_300, 0xFF8922, 0x5678);
        bench.Read(4_000, 0xFF8924);
        bench.RunTo(4_200);

        ushort mask = bench.Driver.Answers[0];
        return $"transfers={bench.Machine.Sound.MicrowireTransfers} " +
               $"mask={mask:X4} shift={(bench.Machine.Sound.MicrowireShift ? "on" : "off")}";
    }

    static string ScenarioMwMaskDuring()
    {
        var bench = new OracleBench();
        bench.Write(1_000, 0xFF8924, 0x0FFE);
        bench.Write(1_200, 0xFF8922, 0x1234);
        bench.Write(1_300, 0xFF8924, 0x0000);
        bench.Read(4_000, 0xFF8924);
        bench.RunTo(4_200);

        ushort mask = bench.Driver.Answers[0];
        return $"transfers={bench.Machine.Sound.MicrowireTransfers} aborts={bench.Machine.Sound.MicrowireAborts} " +
               $"mask={mask:X4} shift={(bench.Machine.Sound.MicrowireShift ? "on" : "off")}";
    }

    static string ScenarioMwLate530()
    {
        var bench = new OracleBench();
        bench.Write(1_000, 0xFF8922, 0x1234);
        bench.Write(1_545, 0xFF8922, 0x5678);
        bench.RunTo(3_000);
        return $"transfers={bench.Machine.Sound.MicrowireTransfers}";
    }

    static string ScenarioMwByteDataLane()
    {
        var maskBench = new OracleBench();
        maskBench.Write(1_000, 0xFF8924, 0x0FFE);
        maskBench.Write(1_200, 0xFF8922, 0x00AB, bytes: true);
        maskBench.Read(1_450, 0xFF8924);
        maskBench.RunTo(1_900);

        var dataBench = new OracleBench();
        dataBench.Write(1_000, 0xFF8924, 0x0FFE);
        dataBench.Write(1_200, 0xFF8922, 0x00AB, bytes: true);
        dataBench.Read(1_450, 0xFF8922);
        dataBench.RunTo(1_900);

        ushort mask = maskBench.Driver.Answers[0];
        ushort data = dataBench.Driver.Answers[0];
        int rotation = -1;
        for (int k = 1; k < 16; k++)
        {
            if (RotateLeft(0x0FFE, k) == mask)
            {
                rotation = k;
                break;
            }
        }

        if (rotation < 0)
        {
            return $"mask=other:{mask:X4} data=other:{data:X4}";
        }

        ushort hatari = (ushort)((0xAB00 << rotation) & 0xFFFF);
        ushort steem = (ushort)((0xABAB << rotation) & 0xFFFF);
        ushort ours = (ushort)(0x00AB & ((1 << (16 - rotation)) - 1));
        if (data == hatari && data != steem && data != ours)
        {
            return "stored=high-lane read=left-shift";
        }

        if (data == steem && data != hatari && data != ours)
        {
            return "stored=duplicate read=left-shift";
        }

        if (data == ours && data != hatari && data != steem)
        {
            return "stored=low-lane read=low-unshifted";
        }

        return $"mask=rotated k={rotation} data={data:X4} hatari={hatari:X4} steem={steem:X4} ours={ours:X4}";
    }

    static string ScenarioDmaStopCounter()
    {
        var bench = new OracleBench();
        // base $000200, top $001000, 50 kHz (mode 3), play + repeat
        bench.Write(100, 0xFF8903, 0x00, bytes: true);
        bench.Write(200, 0xFF8905, 0x02, bytes: true);
        bench.Write(300, 0xFF8907, 0x00, bytes: true);
        bench.Write(400, 0xFF890F, 0x00, bytes: true);
        bench.Write(500, 0xFF8911, 0x10, bytes: true);
        bench.Write(600, 0xFF8913, 0x00, bytes: true);
        bench.Write(700, 0xFF8921, 0x03, bytes: true);
        bench.Write(800, 0xFF8901, 0x03, bytes: true);
        bench.Write(20_000, 0xFF8901, 0x00, bytes: true);
        bench.Read(20_200, 0xFF8909, bytes: true);
        bench.Read(20_300, 0xFF890B, bytes: true);
        bench.Read(20_400, 0xFF890D, bytes: true);
        bench.Write(20_600, 0xFF8903, 0x00, bytes: true);
        bench.Write(20_700, 0xFF8905, 0x02, bytes: true);
        bench.Write(20_800, 0xFF8907, 0x20, bytes: true);
        bench.Read(21_000, 0xFF8909, bytes: true);
        bench.Read(21_100, 0xFF890B, bytes: true);
        bench.Read(21_200, 0xFF890D, bytes: true);
        bench.RunTo(21_400);

        var answers = bench.Driver.Answers;
        uint afterDisable = ((uint)answers[0] << 16) | ((uint)answers[1] << 8) | answers[2];
        uint afterBaseOff = ((uint)answers[3] << 16) | ((uint)answers[4] << 8) | answers[5];
        return $"disabled={(afterDisable == 0x000200 ? "base" : "stale")} " +
               $"base_off={(afterBaseOff == 0x000220 ? "base" : "stale")}";
    }

    static string ScenarioDmaEmptyLoopSint()
    {
        var bench = new OracleBench();
        bench.Write(100, 0xFF8903, 0x00, bytes: true);
        bench.Write(200, 0xFF8905, 0x02, bytes: true);
        bench.Write(300, 0xFF8907, 0x00, bytes: true);
        bench.Write(400, 0xFF890F, 0x00, bytes: true);
        bench.Write(500, 0xFF8911, 0x02, bytes: true);
        bench.Write(600, 0xFF8913, 0x00, bytes: true);
        bench.Write(700, 0xFF8901, 0x03, bytes: true);
        bench.RunTo(5_000);

        int records = bench.Machine.Engine.Log(Wires.SoundFrameEnd).Count;
        return $"sint={records} interrupts={bench.Machine.SystemControlUnit.SoundInterrupts}";
    }

    static string ScenarioSintGpipWhilePlaying()
    {
        var idle = new OracleBench();
        idle.Read(100, 0xFFFA01, bytes: true);
        idle.RunTo(300);

        var play = new OracleBench();
        // base $000200, top $010000 (long frame, no boundary in the window), mode 3, play+repeat
        play.Write(100, 0xFF8903, 0x00, bytes: true);
        play.Write(200, 0xFF8905, 0x02, bytes: true);
        play.Write(300, 0xFF8907, 0x00, bytes: true);
        play.Write(400, 0xFF890F, 0x01, bytes: true);
        play.Write(500, 0xFF8911, 0x00, bytes: true);
        play.Write(600, 0xFF8913, 0x00, bytes: true);
        play.Write(650, 0xFF8921, 0x03, bytes: true);
        play.Write(700, 0xFF8901, 0x03, bytes: true);
        play.Read(5_000, 0xFFFA01, bytes: true);
        play.RunTo(5_200);

        ushort idleValue = idle.Driver.Answers[0];
        ushort playValue = play.Driver.Answers[0];
        return $"idle={(idleValue & 0xFF):X4} playing={(playValue & 0xFF):X4}";
    }

    static string ScenarioSintBoundaryGpip()
    {
        var first = ShortFrameBench();
        first.RunTo(60_000);
        var log = first.Machine.Engine.Log(Wires.SoundFrameEnd);
        if (log.Count == 0)
        {
            return "no-pulse";
        }

        long rise = log[0].Instant;
        var second = ShortFrameBench();
        second.RunTo(rise - 5);
        ushort before = second.Machine.Timers.Gpip;
        second.RunTo(rise + 20);
        ushort after = second.Machine.Timers.Gpip;
        return $"before={before:X4} after={after:X4}";
    }

    static OracleBench ShortFrameBench()
    {
        var bench = new OracleBench();
        // base $000200, top $000240 (32 words), 50 kHz, play only (one boundary)
        bench.Write(100, 0xFF8903, 0x00, bytes: true);
        bench.Write(200, 0xFF8905, 0x02, bytes: true);
        bench.Write(300, 0xFF8907, 0x00, bytes: true);
        bench.Write(400, 0xFF890F, 0x00, bytes: true);
        bench.Write(500, 0xFF8911, 0x02, bytes: true);
        bench.Write(600, 0xFF8913, 0x40, bytes: true);
        bench.Write(650, 0xFF8921, 0x03, bytes: true);
        bench.Write(700, 0xFF8901, 0x01, bytes: true);
        return bench;
    }

    static string ScenarioSampRates()
    {
        var parts = new List<string>();
        for (int code = 0; code < 4; code++)
        {
            var bench = new OracleBench();
            bench.Write(100, 0xFF8921, (ushort)code, bytes: true);
            bench.RunTo(300);
            parts.Add($"{code}={bench.Machine.Sound.Rate.Hertz}");
        }

        return string.Join(' ', parts);
    }

    // ---- bench -----------------------------------------------------------------------------

    sealed class OracleBench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal OracleBench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps, Machine.Timers);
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
                Machine.Timers.Launch();
                Machine.Sound.Launch();
                Machine.Disk.Launch();
                Machine.Controllers.Launch();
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
