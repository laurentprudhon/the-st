using System.Globalization;

namespace TheST.Emulator.Analysis;

/// <summary>
/// <c>ram-diff</c> (the braindamage instruments of #541): the pure-analysis companion to the RAM
/// dumps a replay takes at its frame boundaries — the changed bytes, the pages they sit in, and
/// the changed cells with their deltas, at byte or 16-bit big-endian word grain. The animation-
/// counter hunt of #492 (dumps at 12 400 and 12 401) and the anchor grid of #540 were scratch
/// Python every sitting before this verb. No machine boot; JSON only; basenames only.
/// </summary>
public static partial class Cli
{
    internal const string RamDiffUsage =
        "ram-diff <a.bin> <b.bin> [--words] [--limit N]";

    static JsonOut RamDiffVerb(List<string> arguments)
    {
        string? pathA = null;
        string? pathB = null;
        bool words = false;
        int limit = 32;

        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            switch (argument)
            {
                case "--words":
                    words = true;
                    break;
                case "--limit":
                    if (!int.TryParse(Next(arguments, ref index, "--limit"), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out limit) || limit < 0)
                    {
                        throw new ArgumentException("--limit takes a count (0 = every cell)");
                    }

                    break;
                default:
                    if (argument.StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"unknown ram-diff option '{argument}'; {RamDiffUsage}");
                    }

                    if (pathA is null)
                    {
                        pathA = argument;
                    }
                    else if (pathB is null)
                    {
                        pathB = argument;
                    }
                    else
                    {
                        throw new ArgumentException($"ram-diff takes two dumps; {RamDiffUsage}");
                    }

                    break;
            }
        }

        if (pathA is null || pathB is null)
        {
            throw new ArgumentException($"ram-diff needs two dump files; {RamDiffUsage}");
        }

        if (!File.Exists(pathA))
        {
            throw new FileNotFoundException($"no RAM dump at {pathA}");
        }

        if (!File.Exists(pathB))
        {
            throw new FileNotFoundException($"no RAM dump at {pathB}");
        }

        byte[] a = File.ReadAllBytes(pathA);
        byte[] b = File.ReadAllBytes(pathB);
        if (a.Length != b.Length)
        {
            throw new ArgumentException($"ram-diff: the two dumps differ in length: {a.Length} and {b.Length} bytes");
        }

        // ---- changed bytes and the pages they sit in ---------------------------------------------
        int changedBytes = 0;
        var pageBytes = new Dictionary<int, int>();
        for (int index = 0; index < a.Length; index++)
        {
            if (a[index] == b[index])
            {
                continue;
            }

            changedBytes++;
            int page = index >> 12;
            pageBytes[page] = pageBytes.GetValueOrDefault(page) + 1;
        }

        // ---- the changed cells: bytes, or the 16-bit big-endian words that carry a changed byte --
        var cells = new List<(uint Address, uint From, uint To, int Delta)>();
        if (words)
        {
            for (int index = 0; index + 1 < a.Length; index += 2)
            {
                uint from = (uint)((a[index] << 8) | a[index + 1]);
                uint to = (uint)((b[index] << 8) | b[index + 1]);
                if (from == to)
                {
                    continue;
                }

                int delta = (int)to - (int)from;
                if (delta > 0x7FFF)
                {
                    delta -= 0x10000;
                }
                else if (delta < -0x8000)
                {
                    delta += 0x10000;
                }

                cells.Add(((uint)index, from, to, delta));
            }
        }
        else
        {
            for (int index = 0; index < a.Length; index++)
            {
                if (a[index] == b[index])
                {
                    continue;
                }

                int delta = b[index] - a[index];
                if (delta > 127)
                {
                    delta -= 256;
                }

                cells.Add(((uint)index, a[index], b[index], delta));
            }
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "ram-diff");
        json.BeginObject("files");
        json.Prop("a", Path.GetFileName(pathA)).Prop("b", Path.GetFileName(pathB));
        json.EndObject();
        json.Prop("bytes", a.Length);
        json.Prop("grain", words ? "word" : "byte");
        json.Prop("changedBytes", changedBytes);
        json.Prop("changedGrains", cells.Count);
        json.BeginArray("changedPages");
        foreach ((int page, int bytes) in pageBytes.OrderBy(pair => pair.Key))
        {
            json.BeginObject();
            json.Prop("page", Hex6((uint)page << 12)).Prop("bytes", bytes);
            json.EndObject();
        }

        json.EndArray();
        json.BeginArray("cells");
        int shown = limit == 0 ? cells.Count : Math.Min(limit, cells.Count);
        for (int index = 0; index < shown; index++)
        {
            (uint address, uint from, uint to, int delta) = cells[index];
            json.BeginObject();
            json.Prop("address", Hex6(address));
            if (words)
            {
                json.Prop("from", from.ToString("x4", CultureInfo.InvariantCulture))
                    .Prop("to", to.ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                json.Prop("from", from.ToString("x2", CultureInfo.InvariantCulture))
                    .Prop("to", to.ToString("x2", CultureInfo.InvariantCulture));
            }

            json.Prop("delta", delta);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }
}
