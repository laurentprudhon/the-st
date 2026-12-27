using System.Collections.Immutable;
using System.Globalization;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One fenced block the kit read out of a chapter: its start line (0-based index into the
/// chapter's split lines), the line that closes it, its language word and its body lines with
/// their 1-based file line numbers.</summary>
internal sealed record FigureFence(int Start, int End, string Language, ImmutableArray<FigureLine> Lines);

/// <summary>One line inside a fence, with the number a reader sees in an editor.</summary>
internal sealed record FigureLine(int Number, string Text);

/// <summary>One parsed table row of a fence: its line and its cells by column name.</summary>
internal sealed record FigureRow(int Line, ImmutableArray<string> Header, ImmutableArray<string> Cells)
{
    public string this[string column]
    {
        get
        {
            for (int index = 0; index < Header.Length; index++)
            {
                if (string.Equals(Header[index], column, StringComparison.Ordinal))
                {
                    return index < Cells.Length ? Cells[index].Trim() : string.Empty;
                }
            }

            return string.Empty;
        }
    }
}

/// <summary>A fence's pipe table: the header cells and the data rows (divider rows dropped).</summary>
internal sealed class FigureTable(ImmutableArray<string> header, List<FigureRow> rows)
{
    public ImmutableArray<string> Header { get; } = header;

    public List<FigureRow> Rows { get; } = rows;
}

/// <summary>A `figure` fence's one row: the title drawn in the figure, a note, and the ruler step a
/// bands or records chart counts by.</summary>
internal sealed record FigureCaption(string Title, string Note, string Ruler)
{
    public static readonly FigureCaption Empty = new(string.Empty, string.Empty, string.Empty);

    public bool IsEmpty => Title.Length == 0 && Note.Length == 0 && Ruler.Length == 0;
}

/// <summary>What one figure being drawn may name: the chapter's file name for issues, the id prefix
/// its marker ids carry (`{prefix}-a-{group}`), and the list the issues go to.</summary>
internal sealed class FigureContext
{
    public required string File { get; init; }

    public required string IdPrefix { get; init; }

    public required List<GuideIssue> Issues { get; init; }

    public GuideIssue Fail(string rule, int line, string token, string detail)
    {
        string where = "line " + line.ToString(CultureInfo.InvariantCulture) + ": " + detail;
        Issues.Add(new GuideIssue(rule, File, token, where));
        return Issues[^1];
    }
}

/// <summary>What the kit hands back to the markdown pass: the rendered figure html keyed by the
/// primary fence's start line, the start lines of every figure fence (the markdown pass skips
/// them), the issues, and how many figures were drawn.</summary>
public sealed class GuideFigurePlan
{
    internal GuideFigurePlan(
        ImmutableDictionary<int, string> figures,
        ImmutableHashSet<int> fences,
        ImmutableArray<GuideIssue> issues)
    {
        Figures = figures;
        Fences = fences;
        Issues = issues;
    }

    public ImmutableDictionary<int, string> Figures { get; }

    public ImmutableHashSet<int> Fences { get; }

    public ImmutableArray<GuideIssue> Issues { get; }

    public int Count => Figures.Count;
}

/// <summary>
/// The figure kit (#571): the fenced-block vocabulary a guide chapter writes its pictures in, and
/// the plan the markdown pass renders in place as inline SVG. A figure is a **primary** fence
/// (`blocks`, `bands`, `records`, `bits`, `grid`) plus the **companion** fences that belong to it
/// (`edges` and `layout` for `blocks`, `signals` for `grid`, and an optional `figure` for any),
/// each companion attaching to the nearest primary fence before it. The vocabulary mirrors
/// `book/tools/`; see <c>Analysis/Guide/README.md</c> for the columns and the rules.
/// </summary>
public static class GuideFigureKit
{
    public static readonly ImmutableArray<string> Languages =
        ["blocks", "edges", "layout", "figure", "bands", "records", "bits", "grid", "signals"];

    static bool IsPrimary(string language) => language is "blocks" or "bands" or "records" or "bits" or "grid";

    internal static bool IsLanguage(string language)
    {
        foreach (string known in Languages)
        {
            if (string.Equals(known, language, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    internal static GuideFigurePlan Plan(string file, string chapterId, string[] lines)
    {
        var issues = new List<GuideIssue>();
        var context = new FigureContext { File = file, IdPrefix = chapterId, Issues = issues };
        List<FigureFence> fences = Scan(lines);
        var skip = ImmutableHashSet.CreateBuilder<int>();
        foreach (FigureFence fence in fences)
        {
            skip.Add(fence.Start);
        }

        var open = new List<OpenFigure>();
        foreach (FigureFence fence in fences)
        {
            if (IsPrimary(fence.Language))
            {
                open.Add(new OpenFigure(fence));
                continue;
            }

            if (open.Count == 0)
            {
                context.Fail("figure-fence", fence.Start + 1, fence.Language,
                    "a " + fence.Language + " fence appears before any blocks, bands, records, bits or grid fence");
                continue;
            }

            OpenFigure current = open[^1];
            switch (fence.Language)
            {
                case "edges":
                case "layout":
                    if (!string.Equals(current.Kind, "blocks", StringComparison.Ordinal))
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "a " + fence.Language + " fence belongs to a blocks figure, not to " + current.Kind);
                    }
                    else if (fence.Language == "edges" && current.Edges is not null)
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "this blocks figure already has an edges fence");
                    }
                    else if (fence.Language == "layout" && current.Layout is not null)
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "this blocks figure already has a layout fence");
                    }
                    else if (fence.Language == "edges")
                    {
                        current.Edges = fence;
                    }
                    else
                    {
                        current.Layout = fence;
                    }

                    break;
                case "signals":
                    if (!string.Equals(current.Kind, "grid", StringComparison.Ordinal))
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "a signals fence belongs to a grid figure, not to " + current.Kind);
                    }
                    else if (current.Signals is not null)
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "this grid figure already has a signals fence");
                    }
                    else
                    {
                        current.Signals = fence;
                    }

                    break;
                case "figure":
                    if (current.Caption is not null)
                    {
                        context.Fail("figure-fence", fence.Start + 1, fence.Language,
                            "this figure already has a figure fence");
                    }
                    else
                    {
                        current.Caption = fence;
                    }

                    break;
            }
        }

        var figures = ImmutableDictionary.CreateBuilder<int, string>();
        for (int index = 0; index < open.Count; index++)
        {
            OpenFigure figure = open[index];
            string prefix = chapterId + "-f" + (index + 1).ToString(CultureInfo.InvariantCulture);
            FigureCaption caption = ReadCaption(context, figure.Caption);
            string? html = figure.Kind switch
            {
                "blocks" => RenderBlocks(context, prefix, figure, caption),
                "bands" => GuideFigureSpans.RenderBands(context, prefix, figure.Primary, caption),
                "records" => GuideFigureSpans.RenderRecords(context, prefix, figure.Primary, caption),
                "bits" => GuideFigureSpans.RenderBits(context, prefix, figure.Primary, caption),
                "grid" => GuideFigureTiming.Render(context, prefix, figure.Primary, figure.Signals, caption),
                _ => null
            };
            if (html is not null)
            {
                figures[figure.Primary.Start] = html;
            }
        }

        return new GuideFigurePlan(figures.ToImmutable(), skip.ToImmutable(), [.. issues]);
    }

    /// <summary>The figure fences of a chapter, in reading order: a line starting with <c>```</c>
    /// opens a fence that the next line starting with <c>```</c> closes — the markdown pass's own
    /// rule, so the two always agree on where a fence sits.</summary>
    static List<FigureFence> Scan(string[] lines)
    {
        var fences = new List<FigureFence>();
        for (int index = 0; index < lines.Length; index++)
        {
            if (!lines[index].StartsWith("```", StringComparison.Ordinal))
            {
                continue;
            }

            string language = lines[index][3..].Trim();
            int close = index + 1;
            while (close < lines.Length && !lines[close].StartsWith("```", StringComparison.Ordinal))
            {
                close++;
            }

            if (IsLanguage(language))
            {
                var content = ImmutableArray.CreateBuilder<FigureLine>();
                for (int line = index + 1; line < close && line < lines.Length; line++)
                {
                    content.Add(new FigureLine(line + 1, lines[line]));
                }

                fences.Add(new FigureFence(index, Math.Min(close, lines.Length - 1), language, content.ToImmutable()));
            }

            index = close;
        }

        return fences;
    }

    sealed class OpenFigure(FigureFence primary)
    {
        public string Kind { get; } = primary.Language;

        public FigureFence Primary { get; } = primary;

        public FigureFence? Edges { get; set; }

        public FigureFence? Layout { get; set; }

        public FigureFence? Signals { get; set; }

        public FigureFence? Caption { get; set; }
    }

    static string? RenderBlocks(FigureContext context, string prefix, OpenFigure figure, FigureCaption caption)
    {
        if (figure.Edges is null)
        {
            context.Fail("figure-fence", figure.Primary.Start + 1, "blocks",
                "a blocks fence needs an edges fence beside it (it may have no rows: a plate with no wires)");
            return null;
        }

        return GuideFigureBlocks.Render(context, prefix, figure.Primary, figure.Edges, figure.Layout, caption);
    }

    // =========================================================================================
    // reading a fence's table
    // =========================================================================================

    internal static FigureTable? ReadTable(
        FigureContext context,
        FigureFence fence,
        string[] required,
        string[] optional)
    {
        int fenceLine = fence.Start + 1;
        var content = new List<FigureLine>(fence.Lines);
        int cursor = 0;
        while (cursor < content.Count && content[cursor].Text.Trim().Length == 0)
        {
            cursor++;
        }

        if (cursor >= content.Count)
        {
            context.Fail("figure-row", fenceLine, fence.Language, "a " + fence.Language + " fence carries no table");
            return null;
        }

        if (!content[cursor].Text.TrimStart().StartsWith('|'))
        {
            context.Fail("figure-row", content[cursor].Number, fence.Language,
                "a " + fence.Language + " fence is a pipe table (a header row and its rows)");
            return null;
        }

        ImmutableArray<string> header = SplitRow(content[cursor].Text);
        cursor++;
        foreach (string name in header)
        {
            bool known = required.Contains(name, StringComparer.Ordinal) || optional.Contains(name, StringComparer.Ordinal);
            if (!known)
            {
                context.Fail("figure-row", content[Math.Max(0, cursor - 1)].Number, name,
                    "a " + fence.Language + " table has no column `" + name + "` (columns: " +
                    string.Join(", ", required.Concat(optional)) + ")");
                return null;
            }
        }

        foreach (string name in required)
        {
            if (!header.Contains(name, StringComparer.Ordinal))
            {
                context.Fail("figure-row", content[Math.Max(0, cursor - 1)].Number, fence.Language,
                    "a " + fence.Language + " table needs the column `" + name + "`");
                return null;
            }
        }

        var rows = new List<FigureRow>();
        for (; cursor < content.Count; cursor++)
        {
            FigureLine line = content[cursor];
            string trimmed = line.Text.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (!trimmed.StartsWith('|'))
            {
                context.Fail("figure-row", line.Number, fence.Language,
                    "a " + fence.Language + " fence holds one pipe table; this line is not a row");
                continue;
            }

            ImmutableArray<string> cells = SplitRow(line.Text);
            if (IsDivider(cells))
            {
                continue;
            }

            if (cells.Length != header.Length)
            {
                context.Fail("figure-row", line.Number, trimmed,
                    "a " + fence.Language + " row has " + cells.Length.ToString(CultureInfo.InvariantCulture) +
                    " cells where its header has " + header.Length.ToString(CultureInfo.InvariantCulture));
                continue;
            }

            rows.Add(new FigureRow(line.Number, header, cells));
        }

        return new FigureTable(header, rows);
    }

    static ImmutableArray<string> SplitRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        var cells = ImmutableArray.CreateBuilder<string>();
        var cell = new System.Text.StringBuilder();
        bool inCode = false;
        foreach (char character in trimmed)
        {
            if (character == '`')
            {
                inCode = !inCode;
            }

            if (character == '|' && !inCode)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                continue;
            }

            cell.Append(character);
        }

        cells.Add(cell.ToString().Trim());
        return cells.ToImmutable();
    }

    static bool IsDivider(ImmutableArray<string> cells)
    {
        foreach (string cell in cells)
        {
            foreach (char character in cell)
            {
                if (character is not ('-' or ':' or ' '))
                {
                    return false;
                }
            }
        }

        return cells.Length > 0;
    }

    static FigureCaption ReadCaption(FigureContext context, FigureFence? fence)
    {
        if (fence is null)
        {
            return FigureCaption.Empty;
        }

        FigureTable? table = ReadTable(context, fence, [], ["title", "note", "ruler"]);
        if (table is null)
        {
            return FigureCaption.Empty;
        }

        if (table.Rows.Count != 1)
        {
            context.Fail("figure-row", fence.Start + 1, "figure",
                "a figure fence carries exactly one row (title, note, ruler) — found " +
                table.Rows.Count.ToString(CultureInfo.InvariantCulture));
            return FigureCaption.Empty;
        }

        FigureRow row = table.Rows[0];
        return new FigureCaption(row["title"], row["note"], row["ruler"]);
    }

    // =========================================================================================
    // numbers
    // =========================================================================================

    /// <summary>A number cell (decimal point allowed, invariant culture).</summary>
    internal static bool TryNumber(string text, out double value)
    {
        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && double.IsFinite(value);
    }

    /// <summary>A byte count or offset: a prefixed hex literal (<c>0x0A</c>, <c>$0A</c>) or decimal digits.</summary>
    internal static bool TryCount(string text, out long value)
    {
        string trimmed = text.Trim();
        value = 0;
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith('$'))
        {
            return TryHex(trimmed, out value);
        }

        foreach (char character in trimmed)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>An address or a span end: hex digits, with or without a <c>$</c> or <c>0x</c> prefix.</summary>
    internal static bool TryHex(string text, out long value)
    {
        string trimmed = text.Trim();
        value = 0;
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..];
        }
        else if (trimmed.StartsWith('$'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.Length == 0)
        {
            return false;
        }

        foreach (char character in trimmed)
        {
            bool hex = character is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
            if (!hex)
            {
                return false;
            }
        }

        return long.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>A bit number: decimal digits only.</summary>
    internal static bool TryBit(string text, out int bit)
    {
        return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out bit);
    }

    /// <summary>A hex address the way the guide prints it: <c>$FFFF8240</c>.</summary>
    internal static string Hex(long value)
    {
        string digits = value.ToString("X", CultureInfo.InvariantCulture);
        return "$" + digits.PadLeft(6, '0');
    }

    /// <summary>The figure html: the inline SVG inside a figure card. No file, no data URI, no link.</summary>
    internal static string Card(string svg)
    {
        return "<figure class=\"guide-figure\">\n" + svg + "</figure>\n";
    }
}
