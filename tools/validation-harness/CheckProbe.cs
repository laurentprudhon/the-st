// ============================================================================================
// check-probe — #472 (design/machine-debugging.md): the replay probe's witness.
//
// One tiny deterministic fixture, built here in C# (no committed binary, no EmuTOS boot and no
// external Hatari): a 256 KB literal "ROM" whose reset vector points at a 68000 program that starts
// the drive's motor, reads track 0 side 0 sector 2 into $080000, waits, reads it again into
// $080800, and loops incrementing a RAM counter; two literal 720 KB .st disks whose sector 2
// payloads differ (the second one is inserted by --insert-at).
//
// Rows: the CLI envelope and its key order; frames.csv header and rows; the trace's line format and
// window; the call ring's header, ring lines and chip counters; ram-F/ram-hit-H length and bytes;
// peek.txt; picture-F.ppm header and dimensions; --insert-at swapping media changes guest RAM;
// --call-from installing the observers late; the Debug-only cycle watch and the Release refusal;
// the probe leaves the machine's digest and bytes where a plain run leaves them; and the
// hatari-oracle script's own parser self-check.
// ============================================================================================

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TheST.Emulator.Analysis;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Emulator.View;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class ProbeChecks
{
    const int TrackCount = 80;
    const int SideCount = 2;
    const int SectorsPerTrack = 9;
    const int SectorBytes = 512;
    const int Frames = 58;
    const int InsertFrame = 38;

    // The guest program's RAM addresses. The loop counter sits outside the displayed bitmap
    // ($000000–$007CFF at the reset video base): at $000506 it was the plane-3 word of a 16-pixel
    // group and its carries turned six pixels of the picture — the "static" fixture was not static,
    // and the frame-boundary phase of the counter decided whether the tail frames' digests matched
    // (#467, the 4-clock answer grid moved the phase; check-probe's tail-static row read red).
    const uint Marker = 0x000500;
    const uint FirstDone = 0x000502;
    const uint SecondDone = 0x000504;
    const uint LoopCounter = 0x000E_0000;
    const uint FirstDma = 0x0008_0000;
    const uint SecondDma = 0x0008_0800;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;

        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-probe-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var fixture = Fixture.Build();
            string romPath = Path.Combine(directory, "probe-fixture.img");
            string diskAPath = Path.Combine(directory, "probe-disk-a.st");
            string diskBPath = Path.Combine(directory, "probe-disk-b.st");
            File.WriteAllBytes(romPath, fixture.Rom);
            File.WriteAllBytes(diskAPath, Fixture.Disk('a'));
            File.WriteAllBytes(diskBPath, Fixture.Disk('b'));

            Console.WriteLine($"check-probe — #472: the replay probe (fixture ROM {fixture.Rom.Length:N0} bytes, loop ${fixture.LoopPc:X6}, two {TrackCount * SideCount * SectorsPerTrack * SectorBytes:N0}-byte disks)");
            Console.WriteLine();

            TheCliSection(directory, fixture, romPath, diskAPath, diskBPath);
            TheNeutralitySection(directory, fixture, romPath, diskAPath, diskBPath);
            TheWatchAndReleaseSection(directory, fixture.Rom, romPath, diskAPath);
            TheDirectApiSection(romPath, diskAPath);
            TheOracleScriptSection();
            TheBraindamageScriptsSection();

            Console.WriteLine();
            Console.WriteLine(_failures == 0 ? "check-probe PASS" : $"check-probe FAIL ({_failures} failing)");
            return _failures == 0 ? 0 : 1;
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    // =========================================================================================
    // 1. the CLI verb and its files
    // =========================================================================================

    static void TheCliSection(string directory, Fixture fixture, string romPath, string diskAPath, string diskBPath)
    {
        Console.WriteLine("1. analysis-cli probe — the envelope and every observation file");

        string outDir = Path.Combine(directory, "probe-out");
        string[] args =
        [
            "probe", "--rom", romPath, "--floppy", diskAPath,
            "--insert-at", $"{InsertFrame}:{diskBPath}",
            "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--dir", outDir, "--frames-csv",
            "--ram-at", "2,58", "--ram-hit", "3",
            "--peek", "34:080000:4", "--peek", "45:080000:4", "--peek", "58:080000:4",
            "--peek", "58:080800:4", "--peek", "58:000502:2", "--peek", "58:000504:2",
            "--call-lo", fixture.LoopPc.ToString("X6", CultureInfo.InvariantCulture),
            "--call-hi", fixture.LoopEndPc.ToString("X6", CultureInfo.InvariantCulture),
            "--call-max", "5", "--ring", "8",
            "--trace", "2:2",
            "--picture-at", "3,5",
            "--state-csv", "--lines-at", "5",
            "--fdc-log"
        ];

        (int exit, string stdout) = RunCli(args);
        Check(exit == 0 && stdout.Contains("\"ok\":true", StringComparison.Ordinal),
            "analysis-cli probe exits 0 with ok:true on the fixture",
            $"exit {exit}: {Trim(stdout, 200)}");

        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        string[] keys = root.EnumerateObject().Select(property => property.Name).ToArray();
        string[] expectedKeys = ["ok", "verb", "frames", "pc", "instructions", "machineTime", "callHits", "traceLines"];
        Check(keys.SequenceEqual(expectedKeys),
            "the payload's keys are the documented eight in order (ok, verb, frames, pc, instructions, machineTime, callHits, traceLines)",
            string.Join(",", keys));
        Check(root.GetProperty("verb").GetString() == "probe" && root.GetProperty("frames").GetInt32() == Frames,
            "the payload names the verb and the frame count",
            $"verb {root.GetProperty("verb").GetString()}, frames {root.GetProperty("frames").GetInt32()}");
        Check(!stdout.Contains(directory, StringComparison.Ordinal) && !stdout.Contains('/', StringComparison.Ordinal),
            "the payload carries no host path (neither the temp directory nor a separator)",
            Trim(stdout, 160));

        string pc = root.GetProperty("pc").GetString() ?? string.Empty;
        long instructions = root.GetProperty("instructions").GetInt64();
        long machineTime = root.GetProperty("machineTime").GetInt64();
        Check(Regex.IsMatch(pc, "^[0-9a-f]{6}$") && instructions > 0 && machineTime > 0,
            "pc is six lowercase hex digits, instructions and machineTime are positive",
            $"pc {pc}, {instructions} instructions, time {machineTime}");

        // ---- frames.csv ---------------------------------------------------------------------------
        string[] csvLines = File.ReadAllLines(Path.Combine(outDir, "frames.csv"));
        Check(csvLines.Length == Frames + 1 &&
              csvLines[0] == "frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff",
            "frames.csv carries the exact header and one row per frame",
            $"{csvLines.Length} line(s), header '{csvLines[0]}'");
        string[] lastRow = csvLines[^1].Split(',');
        Check(lastRow.Length == 8 && lastRow[0] == Frames.ToString(CultureInfo.InvariantCulture) &&
              lastRow[2] == pc && long.Parse(lastRow[1], CultureInfo.InvariantCulture) == instructions,
            "frames.csv's last row agrees with the envelope (frame, instructions, pc)",
            string.Join("|", lastRow));
        bool allDigests = csvLines.Skip(1).All(line =>
            line.Split(',') is { Length: 8 } row && Regex.IsMatch(row[6], "^[0-9A-F]{16}$"));
        bool tailStatic = csvLines[^1].Split(',')[6] == csvLines[^2].Split(',')[6] &&
                          csvLines[^1].Split(',')[7] == "0";
        Check(allDigests && tailStatic,
            "every frame's sha16 is sixteen uppercase hex digits and the static fixture's last two frames share a digest",
            $"digests {csvLines.Skip(1).Select(line => line.Split(',')[6]).Distinct().Count()}, first {csvLines[1].Split(',')[6]}, last {csvLines[^1].Split(',')[6]}");
        Check(csvLines[1].Split(',')[3] != "-1" && csvLines[1].Split(',')[4] != "-1",
            "the frame row carries the committed field count and first tick",
            $"fields {csvLines[1].Split(',')[3]}, firstTick {csvLines[1].Split(',')[4]}");

        // ---- state.csv / lines-F.csv (#541) ---------------------------------------------------------
        string[] stateLines = File.ReadAllLines(Path.Combine(outDir, "state.csv"));
        var stateFormat = new Regex(
            "^([0-9]+),([0-9a-f]{6}),([0-9]+),([0-9a-f]{6}),([0-9a-f]{6}),([0-9]+),([0-9]+)," +
            "([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2})$");
        Check(stateLines.Length == Frames + 1 &&
              stateLines[0] == "frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260",
            "--state-csv writes state.csv with the exact header and one row per frame",
            $"{stateLines.Length} line(s), header '{stateLines[0]}'");
        bool stateRowsOk = stateLines.Skip(1).All(line =>
            stateFormat.IsMatch(line) &&
            int.Parse(stateFormat.Match(line).Groups[6].Value, CultureInfo.InvariantCulture) is >= 0 and <= 312 &&
            int.Parse(stateFormat.Match(line).Groups[7].Value, CultureInfo.InvariantCulture) is >= 0 and <= 511);
        Check(stateRowsOk,
            "every state.csv row is frame,pc,instructions,video_base,va,line,cyc and five held registers (line 0..312, cyc 0..511)",
            stateLines.Length > 1 ? stateLines[1] : "no row");
        Match stateLast = stateFormat.Match(stateLines[^1]);
        Check(stateLast.Success && stateLast.Groups[1].Value == Frames.ToString(CultureInfo.InvariantCulture) &&
              stateLast.Groups[2].Value == pc &&
              long.Parse(stateLast.Groups[3].Value, CultureInfo.InvariantCulture) == instructions,
            "state.csv's last row agrees with the envelope (frame, pc, instructions) and with frames.csv",
            stateLines[^1]);

        string[] lineLines = File.ReadAllLines(Path.Combine(outDir, "lines-5.csv"));
        var lineFormat = new Regex(
            "^([0-9]+),([0-9]+),([0-9a-f]{6}),([0-9a-f]{6}),([0-9a-f]{6})," +
            "([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2}),([0-9a-f]{2})$");
        bool lineRowsOk = lineLines.Length == 314 &&
                          lineLines[0] == "line,tick,pc,video_base,va,w8201,w8203,w8205,w8207,w8209,w820f" &&
                          lineLines.Skip(1).Select((line, index) =>
                          {
                              Match match = lineFormat.Match(line);
                              return match.Success &&
                                     match.Groups[1].Value == index.ToString(CultureInfo.InvariantCulture) &&
                                     long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) == 5L * Ticks.Frame + index * Ticks.Line;
                          }).All(ok => ok);
        Check(lineRowsOk,
            "--lines-at 5 writes lines-5.csv with the exact header and 313 rows, line k at tick 5*641024 + k*2048",
            $"{lineLines.Length} line(s), header '{lineLines[0]}'");
        Match lineZero = lineFormat.Match(lineLines[1]);
        Match stateFifth = stateFormat.Match(stateLines[5]);
        Check(lineZero.Success && stateFifth.Success &&
              lineZero.Groups[3].Value == stateFifth.Groups[2].Value &&
              lineZero.Groups[4].Value == stateFifth.Groups[4].Value &&
              lineZero.Groups[5].Value == stateFifth.Groups[5].Value &&
              lineZero.Groups[6].Value == stateFifth.Groups[8].Value &&
              lineZero.Groups[7].Value == stateFifth.Groups[9].Value &&
              lineZero.Groups[11].Value == stateFifth.Groups[11].Value,
            "lines-5.csv line 0 is the frame boundary's own state: the same pc, video_base, va and held 8201/8203/820f as state.csv's frame 5",
            $"{lineLines[1]} vs {stateLines[5]}");

        // ---- trace.txt ----------------------------------------------------------------------------
        string[] traceLines = File.ReadAllLines(Path.Combine(outDir, "trace.txt"));
        var traceFormat = new Regex(@"^([0-9]+) ([0-9]+) ([0-9a-f]{6}) ([0-9a-f]{4})$");
        bool traceOk = traceLines.Length > 0 && traceLines.All(line => traceFormat.IsMatch(line));
        bool windowOk = traceOk && traceLines.All(line => traceFormat.Match(line).Groups[1].Value == "2");
        Check(traceOk && windowOk,
            "--trace 2:2 writes trace.txt in 'frame clock pc opcode' lines, all inside the window",
            $"{traceLines.Length} line(s), first '{traceLines[0]}'");
        Check(traceLines.Length == root.GetProperty("traceLines").GetInt32(),
            "the trace line count equals the payload's traceLines",
            $"{traceLines.Length} lines, payload {root.GetProperty("traceLines").GetInt32()}");
        long previousClock = -1;
        bool clocksMonotonic = true;
        bool sawDelayLoop = false;
        foreach (string line in traceLines)
        {
            Match match = traceFormat.Match(line);
            long clock = long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (clock < previousClock)
            {
                clocksMonotonic = false;
                break;
            }

            previousClock = clock;
            if (match.Groups[3].Value == fixture.DelayPc.ToString("x6", CultureInfo.InvariantCulture) &&
                match.Groups[4].Value == "51c8")
            {
                sawDelayLoop = true;
            }
        }

        Check(clocksMonotonic,
            "the trace's clocks never decrease across lines (instruction-entry stamps in ticks)",
            $"last clock {previousClock}");
        Check(sawDelayLoop,
            "the trace's instructions are the fixture's own: the delay loop's dbra at its known PC",
            $"${fixture.DelayPc:X6} 51c8");

        // ---- calls.txt ----------------------------------------------------------------------------
        string[] callLines = File.ReadAllLines(Path.Combine(outDir, "calls.txt"));
        var callHeader = new Regex(@"^== hit ([0-9]+) pc=([0-9a-f]{6}) clock=([0-9]+) op=([0-9a-f]{4}) ring=([0-9]+) line=([0-9]+) cyc=(-?[0-9]+) lineTicks=([0-9]+) tbe=([0-9]+) dec=([0-9]+) der=([0-9]+)$");
        var ringLine = new Regex(@"^  ([0-9]+) ([0-9a-f]{6}) ([0-9a-f]{4})$");
        var headers = callLines.Where(line => line.StartsWith("== hit ", StringComparison.Ordinal)).ToList();
        Check(headers.Count == 5 && callLines.Length > headers.Count &&
              headers.Select((line, index) => callHeader.IsMatch(line) && line.StartsWith($"== hit {index + 1} ", StringComparison.Ordinal)).All(ok => ok),
            "calls.txt carries the five requested hits (call-max 5) in the documented header format",
            headers.Count == 0 ? "no header" : headers[0]);
        bool headersOk = headers.Count > 0;
        foreach (string callHead in headers)
        {
            Match match = callHeader.Match(callHead);
            uint hitPc = uint.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int ring = int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture);
            if (hitPc < fixture.LoopPc || hitPc > fixture.LoopEndPc || ring < 1 || ring > 8 ||
                long.Parse(match.Groups[8].Value, CultureInfo.InvariantCulture) <= 0 ||
                long.Parse(match.Groups[10].Value, CultureInfo.InvariantCulture) <= 0 ||
                long.Parse(match.Groups[11].Value, CultureInfo.InvariantCulture) <= 0)
            {
                headersOk = false;
            }
        }

        Check(headersOk,
            "each hit's pc is inside the call range, its ring is 1..ring, and its chip counters (lineTicks, dec, der) are positive",
            headers.Count == 0 ? "no header" : headers[0]);

        // The ring lines that follow the first header: exact count and last entry = the hit itself.
        // (see below)
        var firstRing = new List<string>();
        for (int index = 1; index < callLines.Length && !callLines[index].StartsWith("== hit ", StringComparison.Ordinal); index++)
        {
            firstRing.Add(callLines[index]);
        }

        Match firstHeader = callHeader.Match(headers[0]);
        int firstRingCount = int.Parse(firstHeader.Groups[5].Value, CultureInfo.InvariantCulture);
        bool ringOk = firstRing.Count == firstRingCount && firstRing.All(line => ringLine.IsMatch(line));
        if (ringOk)
        {
            Match last = ringLine.Match(firstRing[^1]);
            ringOk = last.Groups[2].Value == firstHeader.Groups[2].Value &&
                     last.Groups[3].Value == firstHeader.Groups[4].Value &&
                     last.Groups[1].Value == firstHeader.Groups[3].Value;
        }

        Check(ringOk,
            "each hit's ring has exactly 'ring' entries ('  clock pc op') and its last entry is the hit itself",
            $"ring {firstRingCount}, first '{firstRing.FirstOrDefault()}'");
        Check(root.GetProperty("callHits").GetInt32() == 5,
            "the payload's callHits is the five hits",
            root.GetProperty("callHits").GetInt32().ToString(CultureInfo.InvariantCulture));

        // ---- ram-F.bin / ram-hit-H.bin ------------------------------------------------------------
        byte[] ram2 = File.ReadAllBytes(Path.Combine(outDir, "ram-2.bin"));
        byte[] ram58 = File.ReadAllBytes(Path.Combine(outDir, "ram-58.bin"));
        byte[] ramHit3 = File.ReadAllBytes(Path.Combine(outDir, "ram-hit-3.bin"));
        Check(ram2.Length == 0x10_0000 && ram58.Length == 0x10_0000 && ramHit3.Length == 0x10_0000,
            "--ram-at and --ram-hit write the full 1 048 576 bytes",
            $"{ram2.Length}, {ram58.Length}, {ramHit3.Length} bytes");
        byte[] sectorA = Fixture.Sector2('a');
        byte[] sectorB = Fixture.Sector2('b');
        Check(ram2.AsSpan((int)Marker, 2).SequenceEqual(new byte[] { 0xBE, 0xEF }) &&
              ram58.AsSpan((int)FirstDma, 4).SequenceEqual(sectorA.AsSpan(0, 4)) &&
              ram58.AsSpan((int)SecondDma, 4).SequenceEqual(sectorB.AsSpan(0, 4)) &&
              ram58.AsSpan((int)FirstDone, 2).SequenceEqual(new byte[] { 0x11, 0x11 }) &&
              ram58.AsSpan((int)SecondDone, 2).SequenceEqual(new byte[] { 0x22, 0x22 }) &&
              ramHit3.AsSpan((int)FirstDma, 4).SequenceEqual(sectorA.AsSpan(0, 4)) &&
              ramHit3.AsSpan((int)SecondDma, 4).SequenceEqual(sectorB.AsSpan(0, 4)) &&
              ramHit3.AsSpan((int)SecondDone, 2).SequenceEqual(new byte[] { 0x22, 0x22 }) &&
              (ramHit3[(int)LoopCounter] != 0 || ramHit3[(int)LoopCounter + 1] != 0) &&
              (ram58[(int)LoopCounter] != 0 || ram58[(int)LoopCounter + 1] != 0),
            "the RAM dumps carry the guest's own bytes: marker, disk A's sector at $080000, the inserted disk's at $080800, the two completion markers",
            $"$080000 {Convert.ToHexString(ram58, (int)FirstDma, 4)}, $080800 {Convert.ToHexString(ram58, (int)SecondDma, 4)}");

        // ---- peek.txt -----------------------------------------------------------------------------
        string[] peeks = File.ReadAllLines(Path.Combine(outDir, "peek.txt"));
        var peekLine = new Regex(@"^peek@([0-9]+) ([0-9a-f]{6}): ([0-9A-F]+)$");
        Check(peeks.Length == 6 && peeks.All(line => peekLine.IsMatch(line)),
            "peek.txt carries one 'peek@F ADDR: HEX' line per --peek entry",
            $"{peeks.Length} line(s): {peeks.FirstOrDefault()}");
        Check(peeks.Contains($"peek@34 080000: 00000000") &&
              peeks.Contains($"peek@45 080000: {Convert.ToHexString(sectorA, 0, 4)}") &&
              peeks.Contains($"peek@58 080000: {Convert.ToHexString(sectorA, 0, 4)}") &&
              peeks.Contains($"peek@58 080800: {Convert.ToHexString(sectorB, 0, 4)}") &&
              peeks.Contains("peek@58 000502: 1111") && peeks.Contains("peek@58 000504: 2222"),
            "--insert-at swaps the media at the frame boundary: the first read is A before the swap, the second is B after it",
            $"A {Convert.ToHexString(sectorA, 0, 4)}, B {Convert.ToHexString(sectorB, 0, 4)}; {string.Join(" | ", peeks)}");

        // ---- picture-F.ppm ------------------------------------------------------------------------
        string picture3 = Path.Combine(outDir, "picture-3.ppm");
        string picture5 = Path.Combine(outDir, "picture-5.ppm");
        byte[] ppm3 = File.Exists(picture3) ? File.ReadAllBytes(picture3) : [];
        byte[] ppm5 = File.Exists(picture5) ? File.ReadAllBytes(picture5) : [];
        const int width = 1024, height = 758;
        byte[] header = Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n");
        bool ppmOk = ppm3.Length == header.Length + width * height * 3 &&
                     ppm3.AsSpan(0, header.Length).SequenceEqual(header) &&
                     ppm5.Length == ppm3.Length;
        Check(ppmOk,
            "--picture-at writes P6 PPMs with the tube's 1024 x 758 header and three bytes a pixel",
            $"picture-3 {ppm3.Length} bytes ({new string(Encoding.ASCII.GetString(ppm3, 0, Math.Min(16, ppm3.Length)).Where(c => c != '\n').ToArray())})");
        Check(ppm3.AsSpan().SequenceEqual(ppm5),
            "two pictures of the static fixture are byte-identical (the probe's own snapshot, no wall clock)",
            $"{ppm3.Length} bytes compared");

        // ---- fdc.txt ------------------------------------------------------------------------------
        string[] fdcLines = File.ReadAllLines(Path.Combine(outDir, "fdc.txt"));
        var fdcRow = new Regex(@"^[0-9]+ [0-9a-f]{2} seq=[0-9]+$");
        Check(fdcLines.Length > 0 && fdcLines.Length <= 120 && fdcLines.All(line => fdcRow.IsMatch(line)),
            "--fdc-log writes the FDC command-log rows ('instant value seq=…')",
            $"{fdcLines.Length} row(s), first '{fdcLines.FirstOrDefault()}'");
        Check(fdcLines.Any(line => line.Contains(" 88 ", StringComparison.Ordinal) || line.Contains(" 08 ", StringComparison.Ordinal)),
            "the FDC log carries the guest's own commands (Read Sector 0x88 or the motor-on Restore 0x08)",
            string.Join(" / ", fdcLines.Take(4)));

        // ---- a second, tiny run: --call-from installs late -- ------------------------------------
        string lateDir = Path.Combine(directory, "probe-late");
        string lateLo = fixture.LoopPc.ToString("X6", CultureInfo.InvariantCulture);
        (int lateExit, string lateOut) = RunCli(["probe", "--rom", romPath, "--floppy", diskAPath, "--frames", "2",
            "--dir", lateDir, "--no-digest", "--call-lo", lateLo, "--call-hi", lateLo, "--call-max", "2",
            "--call-from", "2", "--ring", "4"]);
        string[] lateCalls = File.Exists(Path.Combine(lateDir, "calls.txt"))
            ? File.ReadAllLines(Path.Combine(lateDir, "calls.txt"))
            : [];
        Check(lateExit == 0 && lateOut.Contains("\"callHits\":0", StringComparison.Ordinal) && lateCalls.Length == 0,
            "--call-from 2: the observers install at frame 2, so a 2-frame run never reaches the loop (0 hits)",
            $"exit {lateExit}: {Trim(lateOut, 160)}");

        // ---- --insert-at with no path remounts --floppy late ---------------------------------------
        string remountDir = Path.Combine(directory, "probe-remount");
        (int remountExit, string remountOut) = RunCli(["probe", "--rom", romPath, "--floppy", diskAPath,
            "--insert-at", "2", "--frames", "2", "--dir", remountDir, "--no-digest"]);
        Check(remountExit == 0 && remountOut.Contains("\"ok\":true", StringComparison.Ordinal),
            "--insert-at FRAME without a path remounts --floppy's own media late",
            $"exit {remountExit}: {Trim(remountOut, 160)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. neutrality — the probe observes, it never moves the machine
    // =========================================================================================

    static void TheNeutralitySection(string directory, Fixture fixture, string romPath, string diskAPath, string diskBPath)
    {
        Console.WriteLine("2. neutrality — a plain machine run and a probe run end in the same state");

        string plainDir = Path.Combine(directory, "probe-plain");
        string[] args =
        [
            "probe", "--rom", romPath, "--floppy", diskAPath,
            "--insert-at", $"{InsertFrame}:{diskBPath}",
            "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--dir", plainDir, "--frames-csv", "--ram-at", Frames.ToString(CultureInfo.InvariantCulture),
            "--picture-at", Frames.ToString(CultureInfo.InvariantCulture)
        ];
        (int exit, string stdout) = RunCli(args);
        Check(exit == 0, "the probe run for the neutrality pair exits 0", Trim(stdout, 120));

        // The same scenario with no probe at all: Machine, Start, Engine.Run(frame * Ticks.Frame),
        // the same insert boundary at the same machine instant.
        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(fixture.Rom);
        LoadedImage mounted = DiskImageLoader.Open(diskAPath);
        machine.Disk.Drive(0).Insert(mounted.Media, 0);
        machine.Start();
        long frameTicks = Ticks.Frame;
        byte[] previous = [];
        string plainSha = "-";
        for (int frame = 1; frame <= Frames; frame++)
        {
            if (frame == InsertFrame)
            {
                LoadedImage media = DiskImageLoader.Open(diskBPath);
                machine.Disk.Drive(0).Insert(media.Media, machine.Engine.MachineTime);
            }

            machine.Engine.Run(frame * frameTicks);
            if (frame == Frames)
            {
                FrameSnapshot? snapshot = FrameSnapshotProjection.Of(machine.Video, machine.Sound, machine.Tube);
                if (snapshot?.Picture is { } picture)
                {
                    ReadOnlySpan<ushort> pixels = picture.Pixels.AsSpan();
                    previous = new byte[pixels.Length * 2];
                    for (int k = 0; k < pixels.Length; k++)
                    {
                        previous[2 * k] = (byte)(pixels[k] >> 8);
                        previous[2 * k + 1] = (byte)pixels[k];
                    }

                    plainSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(previous), 0, 8);
                }
            }
        }

        byte[] plainRam = new byte[0x10_0000];
        machine.PeekBytes(0, plainRam);

        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        byte[] probeRam = File.ReadAllBytes(Path.Combine(plainDir, $"ram-{Frames}.bin"));
        byte[] probePicture = File.ReadAllBytes(Path.Combine(plainDir, $"picture-{Frames}.ppm"));
        string probeSha = File.ReadAllLines(Path.Combine(plainDir, "frames.csv"))[^1].Split(',')[6];

        Check(root.GetProperty("instructions").GetInt64() == machine.Cpu.Emulator.Instructions &&
              root.GetProperty("pc").GetString() == machine.Cpu.PC.ToString("x6", CultureInfo.InvariantCulture) &&
              root.GetProperty("machineTime").GetInt64() == machine.Engine.MachineTime,
            "the probe run's instructions, pc and machineTime equal a plain Machine run's at the same frame",
            $"{machine.Cpu.Emulator.Instructions} instructions, pc {machine.Cpu.PC:x6}, time {machine.Engine.MachineTime}");
        Check(probeRam.AsSpan().SequenceEqual(plainRam),
            "the probe run's 1 MiB RAM dump is byte-identical to the plain run's — no record, write or wake added",
            $"{probeRam.Length} bytes compared");
        Check(plainSha == probeSha && probePicture.Length > 0,
            "the probe run's picture digest equals a plain run's committed-picture digest",
            $"plain {plainSha}, probe {probeSha}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. the Debug-only cycle watch and the Release refusal
    // =========================================================================================

    static void TheWatchAndReleaseSection(string directory, byte[] rom, string romPath, string diskAPath)
    {
        Console.WriteLine("3. the cycle watch — a Debug instrument, refused by name in Release");

        string watchDir = Path.Combine(directory, "probe-watch");
        (int watchExit, string watchOut) = RunCli(["probe", "--rom", romPath, "--floppy", diskAPath,
            "--frames", "1", "--dir", watchDir, "--no-digest",
            "--write-watch", "000500:000500", "--watch-from", "1", "--watch-to", "1"]);

        if (ReplayProbe.SupportsCycleWatch)
        {
            string[] cycleLines = File.Exists(Path.Combine(watchDir, "cycles.txt"))
                ? File.ReadAllLines(Path.Combine(watchDir, "cycles.txt"))
                : [];
            var cycleLine = new Regex(@"^[WR] [0-9]+ [0-9a-f]{6} [0-9a-f]{4} pc=[0-9a-f]{6}$");
            Check(watchExit == 0 && cycleLines.Length > 0 &&
                  cycleLines.All(line => cycleLine.IsMatch(line)) &&
                  cycleLines.Any(line => line.StartsWith("W ", StringComparison.Ordinal) &&
                                         line.Contains(" 000500 beef pc=", StringComparison.Ordinal)),
                "in a Debug build the cycle watch writes cycles.txt in 'W|R fc addr data pc=…' lines",
                cycleLines.Length == 0 ? "no line" : cycleLines[0]);
        }
        else
        {
            Check(watchExit == 1 && watchOut.Contains("cycle watch is a Debug-build instrument", StringComparison.Ordinal),
                "in a Release build the cycle watch is refused by name in-process",
                Trim(watchOut, 160));
        }

        // The Release binary's own refusal, read from the binary the gate builds beside the Debug one.
        string releaseCli = Path.Combine(Directory.GetCurrentDirectory(),
            "tools", "analysis-cli", "bin", "Release", "net11.0", "analysis-cli");
        if (!File.Exists(releaseCli))
        {
            Console.WriteLine("        note: the Release analysis-cli is not built beside the Debug one — build Release first");
            Check(false,
                "the Release analysis-cli binary exists for the refusal row",
                releaseCli);
        }
        else
        {
            string releaseDir = Path.Combine(directory, "probe-release");
            string fixtureRom = Path.Combine(directory, "probe-fixture-release.img");
            File.WriteAllBytes(fixtureRom, rom);
            var start = new ProcessStartInfo(releaseCli)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            foreach (string argument in new[] { "probe", "--rom", fixtureRom, "--frames", "1", "--dir", releaseDir,
                         "--read-watch", "000500:000500" })
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start)!;
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Check(process.ExitCode == 1 &&
                  output.Contains("\"ok\":false", StringComparison.Ordinal) &&
                  output.Contains("\"error\":\"probe: cycle watch is a Debug-build instrument\"", StringComparison.Ordinal) &&
                  output.Contains("\"where\":\"probe\"", StringComparison.Ordinal),
                "the Release binary refuses --read-watch with {\"ok\":false,\"error\":\"probe: cycle watch is a Debug-build instrument\",\"where\":\"probe\"} and exit 1",
                $"exit {process.ExitCode}: {Trim(output, 200)}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. the public ReplayProbe surface
    // =========================================================================================

    static void TheDirectApiSection(string romPath, string diskAPath)
    {
        Console.WriteLine("4. ReplayProbe — the public, reusable probe type");

        var options = new ReplayProbeOptions
        {
            RomPath = romPath,
            FloppyPath = diskAPath,
            Frames = 2,
            PictureSha = false
        };
        var observations = new List<ReplayFrameObservation>();
        using (var probe = new ReplayProbe(options))
        {
            probe.FrameCompleted += observations.Add;
            probe.Run();
            Check(observations.Count == 2 && observations[0].Frame == 1 && observations[1].Frame == 2,
                "ReplayProbe.Run raises one FrameCompleted observation per frame boundary",
                $"{observations.Count} observation(s)");
            Check(probe.Instructions == observations[^1].Instructions && probe.Pc == observations[^1].Pc &&
                  probe.MachineTime > 0 && probe.Snapshot() is not null &&
                  probe.DumpRam().Length == 0x10_0000 && probe.Peek(0, 4).Length == 4 &&
                  probe.FloppyCommands(10).Length > 0,
                "the probe exposes CpuView/MemoryView/Machine/Snapshot/DumpRam/Peek/FloppyCommands",
                $"{probe.Instructions} instructions, pc {probe.Pc:x6}, time {probe.MachineTime}");
            Check(ReplayProbe.SupportsCycleWatch == IsDebugBuild(),
                "ReplayProbe.SupportsCycleWatch names the build's own property",
                $"{ReplayProbe.SupportsCycleWatch}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // 5. scripts/hatari-oracle.py's parser self-check (no Hatari required)
    // =========================================================================================

    static void TheOracleScriptSection()
    {
        Console.WriteLine("5. scripts/hatari-oracle.py — the parser/command self-check (no Hatari)");

        string script = Path.Combine(Directory.GetCurrentDirectory(), "scripts", "hatari-oracle.py");
        if (!File.Exists(script))
        {
            Check(false, "scripts/hatari-oracle.py exists", script);
            Console.WriteLine();
            return;
        }

        var start = new ProcessStartInfo("python3")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(script);
        start.ArgumentList.Add("--self-check");
        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            Check(false, "python3 runs scripts/hatari-oracle.py --self-check", exception.Message);
            Console.WriteLine();
            return;
        }

        if (process is null)
        {
            Check(false, "python3 runs scripts/hatari-oracle.py --self-check", "python3 did not start");
            Console.WriteLine();
            return;
        }

        using Process running = process;
        string output = running.StandardOutput.ReadToEnd();
        string error = running.StandardError.ReadToEnd();
        running.WaitForExit();
        Check(running.ExitCode == 0 && output.Contains("self-check PASS", StringComparison.Ordinal),
            "scripts/hatari-oracle.py --self-check passes its parser/command unit checks",
            $"exit {running.ExitCode}: {Trim(output + error, 200)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 6. the #541 instruments in scripts/
    // =========================================================================================

    static void TheBraindamageScriptsSection()
    {
        Console.WriteLine("6. scripts/decode-bank.py and scripts/hatari-shots.py — the #541 instruments parse under python3");

        foreach (string name in new[] { "decode-bank.py", "hatari-shots.py" })
        {
            string script = Path.Combine(Directory.GetCurrentDirectory(), "scripts", name);
            if (!File.Exists(script))
            {
                Check(false, $"scripts/{name} exists", script);
                continue;
            }

            var start = new ProcessStartInfo("python3")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("import ast, sys; ast.parse(open(sys.argv[1], encoding='utf-8').read()); print('parsed')");
            start.ArgumentList.Add(script);
            try
            {
                using Process? running = Process.Start(start);
                if (running is null)
                {
                    Check(false, $"python3 parses scripts/{name}", "python3 did not start");
                    continue;
                }

                string output = running.StandardOutput.ReadToEnd();
                string error = running.StandardError.ReadToEnd();
                running.WaitForExit();
                Check(running.ExitCode == 0 && output.Contains("parsed", StringComparison.Ordinal),
                    $"scripts/{name} parses under python3",
                    $"exit {running.ExitCode}: {Trim(output + error, 200)}");
            }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or FileNotFoundException)
            {
                Check(false, $"python3 parses scripts/{name}", exception.Message);
            }
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // helpers
    // =========================================================================================

    static bool IsDebugBuild()
    {
#if DEBUG
        return true;
#else
        return false;
#endif
    }

    static (int Exit, string Stdout) RunCli(string[] args)
    {
        using var writer = new StringWriter();
        int exit = Cli.Run(args, writer);
        return (exit, writer.ToString().TrimEnd('\r', '\n'));
    }

    static string Trim(string text, int length) => text.Length <= length ? text : text[..length] + "…";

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

    // =========================================================================================
    // The literal fixture: a fake ROM with a tiny 68000 program and two sector-payload disks.
    // =========================================================================================

    sealed record Fixture(byte[] Rom, uint LoopPc, uint LoopEndPc, uint DelayPc)
    {
        public static Fixture Build()
        {
            var rom = new byte[256 * 1024];
            // Reset vector: initial SSP in the top KB of RAM, PC at $00E00040.
            WriteLong(rom, 0, 0x000F_C000);
            WriteLong(rom, 4, 0x00E0_0040);

            var code = new ProbeCode(0x00E0_0040);
            // PSG: mixer all outputs, port A = $BD (side 0, drive A selected, drive B off).
            code.MoveB(0x07, 0xFF8800).MoveB(0xFF, 0xFF8802);
            code.MoveB(0x0E, 0xFF8800).MoveB(0xBD, 0xFF8802);
            code.MoveW(0xBEEF, Marker);
            code.MoveW(0x0000, 0xFF8606).MoveW(0x0008, 0xFF8604);   // Restore with h=1: motor on
            code.Delay(6);                                          // past the 480 ms spin-to-speed
            ReadSector(code, FirstDma, 2);
            PollBusy(code);
            code.MoveW(0x1111, FirstDone);
            code.Delay(1);
            ReadSector(code, SecondDma, 2);
            PollBusy(code);
            code.MoveW(0x2222, SecondDone);
            uint loop = code.Pc;
            code.AddqW(1, LoopCounter);
            code.Nop();
            code.BraS(loop);
            byte[] program = code.ToArray();
            program.CopyTo(rom, 0x40);
            return new Fixture(rom, loop, code.Pc, code.DelayDbraPc);
        }

        /// <summary>Sector 2 of track 0 side 0: disk A is the #427 payload formula, disk B its own.</summary>
        public static byte[] Sector2(char disk)
        {
            var bytes = new byte[SectorBytes];
            for (int index = 0; index < SectorBytes; index++)
            {
                bytes[index] = Payload(0, 0, 2, index, disk);
            }

            return bytes;
        }

        public static byte[] Disk(char disk)
        {
            var image = new byte[TrackCount * SideCount * SectorsPerTrack * SectorBytes];
            int at = 0;
            for (int track = 0; track < TrackCount; track++)
            {
                for (int side = 0; side < SideCount; side++)
                {
                    for (int sector = 1; sector <= SectorsPerTrack; sector++)
                    {
                        for (int index = 0; index < SectorBytes; index++)
                        {
                            image[at++] = Payload(track, side, sector, index, disk);
                        }
                    }
                }
            }

            return image;
        }

        static byte Payload(int track, int side, int sector, int index, char disk) =>
            disk == 'a'
                ? (byte)((track * 17 + side * 31 + sector * 29 + index * 5) & 0xFF)
                : (byte)((track * 17 + side * 31 + sector * 29 + index * 7 + 0x31) & 0xFF);

        static void ReadSector(ProbeCode code, uint dma, int sector)
        {
            code.MoveB((byte)dma, 0xFF860D);
            code.MoveB((byte)(dma >> 8), 0xFF860B);
            code.MoveB((byte)(dma >> 16), 0xFF8609);
            code.MoveW(0x0010, 0xFF8606).MoveW(1, 0xFF8604);
            code.MoveW(0x0002, 0xFF8606).MoveW(0, 0xFF8604);
            code.MoveW(0x0004, 0xFF8606).MoveW((ushort)sector, 0xFF8604);
            code.MoveW(0x0000, 0xFF8606).MoveW(0x0088, 0xFF8604);   // Read Sector, h=1
        }

        static void PollBusy(ProbeCode code)
        {
            // Wait for BUSY to rise, then for it to fall — the FDC status through the device window.
            uint waitBusy = code.Pc;
            code.MoveW(0x0000, 0xFF8606);
            code.MoveWAbsToD0(0xFF8604);
            code.BtstD0(0);
            code.BeqS(waitBusy);
            uint waitDone = code.Pc;
            code.MoveW(0x0000, 0xFF8606);
            code.MoveWAbsToD0(0xFF8604);
            code.BtstD0(0);
            code.BneS(waitDone);
        }

        static void WriteLong(byte[] target, int offset, uint value)
        {
            target[offset] = (byte)(value >> 24);
            target[offset + 1] = (byte)(value >> 16);
            target[offset + 2] = (byte)(value >> 8);
            target[offset + 3] = (byte)value;
        }
    }

    /// <summary>Just enough 68000 assembly for the fixture's program.</summary>
    sealed class ProbeCode
    {
        readonly List<byte> _bytes = [];
        readonly uint _base;
        bool _delayDbraWritten;
        uint _delayDbraPc;

        public ProbeCode(uint origin) => _base = origin;

        public uint Pc => _base + (uint)_bytes.Count;

        public uint DelayDbraPc => _delayDbraPc;

        public ProbeCode Emit(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public ProbeCode EmitLong(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
            return this;
        }

        public ProbeCode MoveB(byte immediate, uint address) =>
            Emit(0x13, 0xFC, 0x00, immediate).EmitLong(address);

        public ProbeCode MoveW(ushort immediate, uint address) =>
            Emit(0x33, 0xFC, (byte)(immediate >> 8), (byte)immediate).EmitLong(address);

        public ProbeCode MoveWAbsToD0(uint address) =>
            Emit(0x30, 0x39).EmitLong(address);

        public ProbeCode BtstD0(byte bit) =>
            Emit(0x08, 0x00, 0x00, bit);

        public ProbeCode BeqS(uint target)
        {
            int displacement = (int)target - (int)(Pc + 2);
            RequireShort(displacement);
            return Emit(0x67, (byte)(displacement & 0xFF));
        }

        public ProbeCode BneS(uint target)
        {
            int displacement = (int)target - (int)(Pc + 2);
            RequireShort(displacement);
            return Emit(0x66, (byte)(displacement & 0xFF));
        }

        public ProbeCode BraS(uint target)
        {
            int displacement = (int)target - (int)(Pc + 2);
            RequireShort(displacement);
            return Emit(0x60, (byte)(displacement & 0xFF));
        }

        public ProbeCode AddqW(byte immediate, uint address) =>
            Emit((byte)(0x50 | ((immediate & 7) << 1)), 0x79).EmitLong(address);

        public ProbeCode Nop() => Emit(0x4E, 0x71);

        public ProbeCode MoveWImm(ushort immediate, int dataRegister) =>
            Emit((byte)(0x30 | (dataRegister << 1)), 0x3C, (byte)(immediate >> 8), (byte)immediate);

        public ProbeCode Dbra(int dataRegister, uint target)
        {
            uint extensionAddress = Pc + 2;
            int displacement = (int)target - (int)extensionAddress;
            uint pc = Pc;
            Emit(0x51, (byte)(0xC8 | dataRegister),
                (byte)(displacement >> 8), (byte)displacement);
            if (!_delayDbraWritten)
            {
                _delayDbraWritten = true;
                _delayDbraPc = pc;
            }

            return this;
        }

        /// <summary>Wait <paramref name="outer"/> × 65 536 DBRA iterations (12 clocks each on this bus).</summary>
        public ProbeCode Delay(ushort outer)
        {
            MoveWImm(outer, 2);
            uint innerInit = Pc;
            MoveWImm(0xFFFF, 0);
            uint inner = Pc;
            Dbra(0, inner);
            Dbra(2, innerInit);
            return this;
        }

        public byte[] ToArray() => [.. _bytes];

        static void RequireShort(int displacement)
        {
            if (displacement < -128 || displacement > 127)
            {
                throw new InvalidOperationException($"the fixture's branch displacement {displacement} does not fit a .s form");
            }
        }
    }
}
