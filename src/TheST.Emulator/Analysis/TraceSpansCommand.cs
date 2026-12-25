using System.Globalization;
using System.Text.RegularExpressions;

namespace TheST.Emulator.Analysis;

/// <summary>
/// <c>trace-spans</c> (the braindamage instruments of #541): the ticks between an occurrence of
/// one PC and the next occurrence of another in a probe trace (<c>probe --trace</c>'s
/// "frame clock pc opcode" lines). The #540 dot-sphere render — 617 456 ticks between the two
/// <c>bsr $818</c> returns at <c>$7AC</c> and <c>$7DC</c>, 301.49 lines of 313 — and the late-3D
/// corridor's flip-to-wait span were a scratch Python parse every sitting. Pure analysis, no
/// machine boot; JSON only; basenames only.
/// </summary>
public static partial class Cli
{
    internal const string TraceSpansUsage =
        "trace-spans --trace <file> --from HEX --to HEX [--limit N]";

    static readonly Regex TraceSpanLine = new(@"^([0-9]+) ([0-9]+) ([0-9a-f]{6,8}) ([0-9a-f]{4})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    static JsonOut TraceSpansVerb(List<string> arguments)
    {
        string? tracePath = null;
        uint? fromPc = null;
        uint? toPc = null;
        int limit = 8;

        for (int index = 0; index < arguments.Count; index++)
        {
            string option = arguments[index];
            switch (option)
            {
                case "--trace":
                    tracePath = Next(arguments, ref index, "--trace");
                    break;
                case "--from":
                    fromPc = ParseAddress(Next(arguments, ref index, "--from"));
                    break;
                case "--to":
                    toPc = ParseAddress(Next(arguments, ref index, "--to"));
                    break;
                case "--limit":
                    if (!int.TryParse(Next(arguments, ref index, "--limit"), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out limit) || limit < 0)
                    {
                        throw new ArgumentException("--limit takes a count (0 = every span)");
                    }

                    break;
                default:
                    throw new ArgumentException($"unknown trace-spans option '{option}'; {TraceSpansUsage}");
            }
        }

        if (tracePath is null || fromPc is null || toPc is null)
        {
            throw new ArgumentException($"trace-spans needs --trace, --from and --to; {TraceSpansUsage}");
        }

        if (!File.Exists(tracePath))
        {
            throw new FileNotFoundException($"no trace at {tracePath}");
        }

        // ---- the spans: each --from paired with the first --to after it ---------------------------
        var spans = new List<(int FromLine, int ToLine, long FromClock, long ToClock, long Ticks)>();
        int pendingFromLine = -1;
        long pendingFromClock = 0;
        int lineNumber = 0;
        int traceRows = 0;
        foreach (string raw in File.ReadLines(tracePath))
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            Match match = TraceSpanLine.Match(line);
            if (!match.Success)
            {
                throw new ArgumentException(
                    $"trace line {lineNumber} is not a 'frame clock pc opcode' row: '{Clip(line, 60)}'");
            }

            traceRows++;
            uint pc = uint.Parse(match.Groups[3].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            long clock = long.Parse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (pc == fromPc.Value)
            {
                pendingFromLine = lineNumber;
                pendingFromClock = clock;
            }
            else if (pc == toPc.Value && pendingFromLine >= 0)
            {
                spans.Add((pendingFromLine, lineNumber, pendingFromClock, clock, clock - pendingFromClock));
                pendingFromLine = -1;
            }
        }

        var sorted = spans.Select(span => span.Ticks).OrderBy(ticks => ticks).ToList();
        long median = sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
        int shown = limit == 0 ? spans.Count : Math.Min(limit, spans.Count);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "trace-spans");
        json.Prop("trace", Path.GetFileName(tracePath)).Prop("lines", traceRows);
        json.Prop("from", Hex6(fromPc.Value)).Prop("to", Hex6(toPc.Value));
        json.Prop("spans", spans.Count);
        json.Prop("minTicks", sorted.Count == 0 ? 0 : sorted[0]);
        json.Prop("medianTicks", median);
        json.Prop("maxTicks", sorted.Count == 0 ? 0 : sorted[^1]);
        json.BeginArray("rows");
        for (int index = 0; index < shown; index++)
        {
            (int fromLine, int toLine, long fromClock, long toClock, long ticks) = spans[index];
            json.BeginObject();
            json.Prop("fromLine", fromLine).Prop("toLine", toLine)
                .Prop("fromClock", fromClock).Prop("toClock", toClock).Prop("ticks", ticks);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static string Clip(string text, int length) => text.Length <= length ? text : text[..length];
}
