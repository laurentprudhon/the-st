using System.Globalization;
using System.Text.RegularExpressions;

namespace TheST.Emulator.Analysis;

/// <summary>
/// <c>trace-diff</c> (#472, <c>design/machine-debugging.md</c>): the pure-analysis half of the
/// replay/compare loop — no machine boot. Compares the probe's instruction stream against Hatari's
/// <c>trace cpu_disasm</c> log, counts loops and spins, segments per field on an explicit anchor,
/// diffs two 1 MiB RAM dumps by the §1.4 address classes, and scans a frames CSV for lag-4 repeats.
/// JSON only; basenames only; stable key order.
/// </summary>
public static partial class Cli
{
    internal const string TraceDiffUsage =
        "trace-diff --st-trace <file> --hatari-log <file> [--ram-a <file> --ram-b <file>] " +
        "[--frames-csv <file>] [--field-anchor HEX] [--loop-pc HEX]... [--spin-pc HEX]...";

    static readonly Regex HatariTraceLine = new(@"^0*([0-9a-f]{6}) ([0-9a-f]{4})", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    static JsonOut TraceDiffVerb(List<string> arguments)
    {
        string? stTracePath = null;
        string? hatariLogPath = null;
        string? ramAPath = null;
        string? ramBPath = null;
        string? framesCsvPath = null;
        uint? fieldAnchor = null;
        var loopPcs = new List<uint>();
        var spinPcs = new List<uint>();

        for (int index = 0; index < arguments.Count; index++)
        {
            string option = arguments[index];
            switch (option)
            {
                case "--st-trace":
                    stTracePath = Next(arguments, ref index, "--st-trace");
                    break;
                case "--hatari-log":
                    hatariLogPath = Next(arguments, ref index, "--hatari-log");
                    break;
                case "--ram-a":
                    ramAPath = Next(arguments, ref index, "--ram-a");
                    break;
                case "--ram-b":
                    ramBPath = Next(arguments, ref index, "--ram-b");
                    break;
                case "--frames-csv":
                    framesCsvPath = Next(arguments, ref index, "--frames-csv");
                    break;
                case "--field-anchor":
                    fieldAnchor = ParseAddress(Next(arguments, ref index, "--field-anchor"));
                    break;
                case "--loop-pc":
                    loopPcs.Add(ParseAddress(Next(arguments, ref index, "--loop-pc")));
                    break;
                case "--spin-pc":
                    spinPcs.Add(ParseAddress(Next(arguments, ref index, "--spin-pc")));
                    break;
                default:
                    throw new ArgumentException($"unknown trace-diff option '{option}'; {TraceDiffUsage}");
            }
        }

        if (stTracePath is null || hatariLogPath is null)
        {
            throw new ArgumentException($"trace-diff needs --st-trace and --hatari-log; {TraceDiffUsage}");
        }

        if ((ramAPath is null) != (ramBPath is null))
        {
            throw new ArgumentException("--ram-a and --ram-b come together");
        }

        if (!File.Exists(stTracePath))
        {
            throw new FileNotFoundException($"no st trace at {stTracePath}");
        }

        if (!File.Exists(hatariLogPath))
        {
            throw new FileNotFoundException($"no Hatari log at {hatariLogPath}");
        }

        List<(int Frame, long Clock, uint Pc, ushort Op)> st = ParseStTrace(stTracePath);
        List<(uint Pc, ushort Op)> hatari = ParseHatariLog(hatariLogPath);

        // ---- the first divergence in instructions ------------------------------------------------
        int compared = Math.Min(st.Count, hatari.Count);
        int common = 0;
        while (common < compared && st[common].Pc == hatari[common].Pc && st[common].Op == hatari[common].Op)
        {
            common++;
        }

        bool diverged = common < compared || st.Count != hatari.Count;

        // ---- per-PC counts and the explicit loop/spin counts --------------------------------------
        var perPc = new Dictionary<uint, int>();
        foreach ((int _, long _, uint pc, ushort _) in st)
        {
            perPc[pc] = perPc.GetValueOrDefault(pc) + 1;
        }

        var pcCounts = perPc
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .Select(pair => (pair.Key, pair.Value))
            .ToList();

        // ---- per-field segmentation on the explicit anchor ----------------------------------------
        List<int>? anchorHits = null;
        if (fieldAnchor is { } anchorPc)
        {
            anchorHits = [];
            for (int index = 0; index < st.Count; index++)
            {
                if (st[index].Pc == anchorPc)
                {
                    anchorHits.Add(index);
                }
            }
        }

        // ---- the optional RAM diff, by the §1.4 address classes -----------------------------------
        int ramBytes = 0;
        var ramRanges = new List<(uint Start, int Length, int Class)>();
        if (ramAPath is not null)
        {
            byte[] a = File.ReadAllBytes(ramAPath);
            byte[] b = File.ReadAllBytes(ramBPath!);
            if (a.Length != b.Length)
            {
                throw new ArgumentException($"--ram-a and --ram-b differ in length: {a.Length} and {b.Length} bytes");
            }

            for (int index = 0; index < a.Length; index++)
            {
                if (a[index] == b[index])
                {
                    continue;
                }

                ramBytes++;
                int ramClass = RamClass((uint)index);
                if (ramRanges.Count > 0)
                {
                    (uint lastStart, int lastLength, int lastClass) = ramRanges[^1];
                    if (lastClass == ramClass && lastStart + (uint)lastLength == (uint)index)
                    {
                        ramRanges[^1] = (lastStart, lastLength + 1, lastClass);
                        continue;
                    }
                }

                ramRanges.Add(((uint)index, 1, ramClass));
            }
        }

        // ---- the optional frames CSV scan ---------------------------------------------------------
        int csvRows = 0;
        var lagRepeats = new List<(int Frame, int Earlier)>();
        if (framesCsvPath is not null)
        {
            if (!File.Exists(framesCsvPath))
            {
                throw new FileNotFoundException($"no frames CSV at {framesCsvPath}");
            }

            string[] lines = File.ReadAllLines(framesCsvPath);
            var digests = new Dictionary<int, string>();
            for (int index = 1; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                string[] columns = line.Split(',');
                if (columns.Length != 8 ||
                    !int.TryParse(columns[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frame))
                {
                    throw new ArgumentException($"frames CSV line {index + 1} is not a 'frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff' row");
                }

                csvRows++;
                string sha16 = columns[6];
                digests[frame] = sha16;
                if (sha16 != "-" && digests.TryGetValue(frame - 4, out string? earlier) && earlier != "-" &&
                    string.Equals(earlier, sha16, StringComparison.Ordinal))
                {
                    lagRepeats.Add((frame, frame - 4));
                }
            }
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "trace-diff");
        json.BeginObject("files");
        json.Prop("stTrace", Path.GetFileName(stTracePath))
            .Prop("hatariLog", Path.GetFileName(hatariLogPath));
        if (ramAPath is not null)
        {
            json.Prop("ramA", Path.GetFileName(ramAPath)).Prop("ramB", Path.GetFileName(ramBPath!));
        }
        else
        {
            json.PropNull("ramA").PropNull("ramB");
        }

        if (framesCsvPath is not null)
        {
            json.Prop("framesCsv", Path.GetFileName(framesCsvPath));
        }
        else
        {
            json.PropNull("framesCsv");
        }

        json.EndObject();

        json.Prop("stLines", st.Count).Prop("hatariLines", hatari.Count).Prop("commonPrefix", common);

        if (diverged)
        {
            json.BeginObject("firstDivergence");
            json.Prop("index", common);
            if (common < st.Count)
            {
                json.Prop("stPc", Hex6(st[common].Pc)).Prop("stOp", st[common].Op.ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                json.PropNull("stPc").PropNull("stOp");
            }

            if (common < hatari.Count)
            {
                json.Prop("hatariPc", Hex6(hatari[common].Pc)).Prop("hatariOp", hatari[common].Op.ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                json.PropNull("hatariPc").PropNull("hatariOp");
            }

            json.EndObject();
        }
        else
        {
            json.PropNull("firstDivergence");
        }

        json.BeginObject("counts");
        json.Prop("instructions", st.Count);
        json.BeginArray("perPc");
        foreach ((uint pc, int count) in pcCounts)
        {
            json.BeginObject();
            json.Prop("pc", Hex6(pc)).Prop("count", count);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("loops");
        foreach (uint pc in loopPcs)
        {
            json.BeginObject();
            json.Prop("pc", Hex6(pc)).Prop("count", perPc.GetValueOrDefault(pc));
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("spins");
        foreach (uint pc in spinPcs)
        {
            json.BeginObject();
            json.Prop("pc", Hex6(pc)).Prop("count", perPc.GetValueOrDefault(pc));
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();

        if (anchorHits is not null)
        {
            json.BeginObject("fields");
            json.Prop("anchor", Hex6(fieldAnchor!.Value)).Prop("hits", anchorHits.Count);
            json.Prop("leading", anchorHits.Count == 0 ? st.Count : anchorHits[0]);
            json.Prop("tail", anchorHits.Count == 0 ? 0 : st.Count - (anchorHits[^1] + 1));
            json.BeginArray("instructionsPerField");
            for (int index = 0; index + 1 < anchorHits.Count; index++)
            {
                json.Value(anchorHits[index + 1] - anchorHits[index]);
            }

            json.EndArray();
            json.EndObject();
        }
        else
        {
            json.PropNull("fields");
        }

        if (ramAPath is not null)
        {
            json.BeginObject("ramDiff");
            json.Prop("bytes", ramBytes);
            json.BeginArray("ranges");
            foreach ((uint start, int length, int ramClass) in ramRanges)
            {
                json.BeginObject();
                json.Prop("start", Hex6(start)).Prop("length", length).Prop("class", RamClassName(ramClass));
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }
        else
        {
            json.PropNull("ramDiff");
        }

        if (framesCsvPath is not null)
        {
            json.BeginObject("framesCsv");
            json.Prop("rows", csvRows);
            json.BeginArray("lagRepeats");
            foreach ((int frame, int earlier) in lagRepeats)
            {
                json.BeginObject();
                json.Prop("frame", frame).Prop("earlier", earlier);
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }
        else
        {
            json.PropNull("framesCsv");
        }

        json.EndObject();
        return json;
    }

    static List<(int Frame, long Clock, uint Pc, ushort Op)> ParseStTrace(string path)
    {
        var rows = new List<(int Frame, long Clock, uint Pc, ushort Op)>();
        int lineNumber = 0;
        foreach (string raw in File.ReadLines(path))
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string[] parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 ||
                !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frame) ||
                !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long clock) ||
                !uint.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint pc) ||
                !ushort.TryParse(parts[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort opcode))
            {
                throw new ArgumentException($"st trace line {lineNumber} is not 'frame clock pc opcode'");
            }

            rows.Add((frame, clock, pc, opcode));
        }

        return rows;
    }

    static List<(uint Pc, ushort Op)> ParseHatariLog(string path)
    {
        var rows = new List<(uint Pc, ushort Op)>();
        bool sawMarker = false;
        bool inside = false;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("> trace cpu_disasm", StringComparison.Ordinal))
            {
                sawMarker = true;
                inside = true;
                continue;
            }

            if (line.StartsWith("> trace none", StringComparison.Ordinal))
            {
                inside = false;
                continue;
            }

            if (!inside)
            {
                continue;
            }

            Match match = HatariTraceLine.Match(line);
            if (!match.Success)
            {
                continue;
            }

            uint pc = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            ushort opcode = ushort.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            rows.Add((pc, opcode));
        }

        if (!sawMarker)
        {
            throw new ArgumentException("the Hatari log has no '> trace cpu_disasm' marker — point --hatari-log at a log from a trace window");
        }

        return rows;
    }

    static string Hex6(uint value) => value.ToString("x6", CultureInfo.InvariantCulture);

    static int RamClass(uint address)
    {
        // design/machine-debugging.md §3, the #452 sessions' own table: stack residue first (its
        // range overlaps the screen pages above $0FF500), then graphics/work buffers and the screen
        // pages, then the STE DMA-sound player state, then everything else.
        if (address >= 0x000F_F500)
        {
            return 2;   // stack residue
        }

        if ((address >= 0x0002_5000 && address < 0x000A_A000) || (address >= 0x000F_E000 && address < 0x000F_F500))
        {
            return 0;   // graphics / work buffers / screen
        }

        if ((address >= 0x000C_3000 && address < 0x000C_3100) || (address >= 0x000E_0000 && address < 0x000E_6000))
        {
            return 1;   // STE DMA-sound player state
        }

        return 3;       // other
    }

    static string RamClassName(int ramClass) => ramClass switch
    {
        0 => "graphics",
        1 => "dma-sound",
        2 => "stack",
        _ => "other"
    };
}
