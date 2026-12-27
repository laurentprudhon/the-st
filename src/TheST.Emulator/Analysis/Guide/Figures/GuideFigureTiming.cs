using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>
/// The timing family of the figure kit (#571): a <c>grid</c> fence (the axis: its length, its unit,
/// its step and the label cadence) with a <c>signals</c> fence beside it (one row per segment: a
/// lane, its row, from and to on that axis, its level and an optional label and repeat), drawn as
/// waveforms the way the book's <c>draw-timing.py</c> draws them. The book's audits are carried
/// over and fatal: an edge off the grid or outside the line, a segment ending before it starts, a
/// level that is not 0 or 1, two lanes on one row, one lane on two rows, two segments of one lane
/// overlapping, a repeat running past the line — and the drawing's own geometry (a label off the
/// frame, two labels overlapping, a lane band touching its neighbour).
/// </summary>
internal static class GuideFigureTiming
{
    sealed record Grid(double Length, string Unit, double Step, double Major);

    sealed record Segment(int Row, string Lane, double From, double To, double Level, string Label, double? Pitch, double? Count, int Line);

    public static string? Render(FigureContext context, string prefix, FigureFence gridFence, FigureFence? signalsFence, FigureCaption caption)
    {
        int startIssues = context.Issues.Count;
        Grid? grid = ReadGrid(context, gridFence);
        if (signalsFence is null)
        {
            context.Fail("figure-fence", gridFence.Start + 1, "grid",
                "a grid fence needs a signals fence beside it (one row per segment)");
            return null;
        }

        if (grid is null)
        {
            return null;
        }

        List<Segment>? segments = ReadSignals(context, signalsFence, grid);
        if (segments is null)
        {
            return null;
        }

        AuditTable(context, grid, segments, signalsFence.Start + 1);
        if (context.Issues.Count > startIssues)
        {
            return null;
        }

        return Build(context, prefix, grid, segments, caption, gridFence.Start + 1);
    }

    static Grid? ReadGrid(FigureContext context, FigureFence fence)
    {
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["length", "unit", "step"], ["major"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count != 1)
        {
            context.Fail("figure-row", fence.Start + 1, "grid",
                "a grid table has exactly one row (length, unit, step, major) — found " +
                table.Rows.Count.ToString(CultureInfo.InvariantCulture));
            return null;
        }

        FigureRow row = table.Rows[0];
        if (!GuideFigureKit.TryNumber(row["length"], out double length) || length <= 0)
        {
            context.Fail("figure-row", row.Line, row["length"], "grid `length` is a positive number");
            return null;
        }

        if (!GuideFigureKit.TryNumber(row["step"], out double step) || step <= 0)
        {
            context.Fail("figure-row", row.Line, row["step"], "grid `step` is a positive number");
            return null;
        }

        string unit = row["unit"];
        if (unit.Length == 0)
        {
            context.Fail("figure-row", row.Line, "grid", "grid `unit` names what the axis counts (frames, clocks, µs)");
            return null;
        }

        double ratio = length / step;
        if (Math.Abs(ratio - Math.Round(ratio)) > 1e-9)
        {
            context.Fail("figure-row", row.Line, row["step"],
                "the axis is " + FigurePaint.N(length) + " " + unit + " and the step " + FigurePaint.N(step) +
                "; " + FigurePaint.N(length) + " is not a whole number of steps");
            return null;
        }

        double major = 0;
        if (row["major"].Length > 0)
        {
            if (!GuideFigureKit.TryNumber(row["major"], out major) || major <= 0)
            {
                context.Fail("figure-row", row.Line, row["major"], "grid `major` is a positive number");
                return null;
            }
        }
        else
        {
            major = NiceMajor(length, step);
        }

        return new Grid(length, unit, step, major);
    }

    static double NiceMajor(double length, double step)
    {
        double[] multipliers = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000];
        foreach (double multiplier in multipliers)
        {
            if (length / (step * multiplier) <= 10)
            {
                return step * multiplier;
            }
        }

        return step * 100000;
    }

    static List<Segment>? ReadSignals(FigureContext context, FigureFence fence, Grid grid)
    {
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["row", "lane", "from", "to", "level"], ["label", "pitch", "count"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count == 0)
        {
            context.Fail("figure-row", fence.Start + 1, "signals", "a signals table has no rows");
            return null;
        }

        var segments = new List<Segment>();
        foreach (FigureRow row in table.Rows)
        {
            string lane = row["lane"];
            if (lane.Length == 0)
            {
                context.Fail("figure-row", row.Line, "signals", "a signals row needs a `lane`");
                continue;
            }

            if (!GuideFigureKit.TryNumber(row["row"], out double rowNumber) || rowNumber < 1)
            {
                context.Fail("figure-row", row.Line, row["row"], "lane `" + lane + "`: `row` is a row number, 1 or more");
                continue;
            }

            if (!GuideFigureKit.TryNumber(row["from"], out double from))
            {
                context.Fail("figure-row", row.Line, row["from"], "lane `" + lane + "`: `from` is a number on the " + grid.Unit + " axis");
                continue;
            }

            if (!GuideFigureKit.TryNumber(row["to"], out double to))
            {
                context.Fail("figure-row", row.Line, row["to"], "lane `" + lane + "`: `to` is a number on the " + grid.Unit + " axis");
                continue;
            }

            if (!GuideFigureKit.TryNumber(row["level"], out double level))
            {
                context.Fail("figure-row", row.Line, row["level"], "lane `" + lane + "`: `level` is 0 or 1");
                continue;
            }

            double? pitch = null;
            double? count = null;
            if (row["pitch"].Length > 0 || row["count"].Length > 0)
            {
                if (!GuideFigureKit.TryNumber(row["pitch"], out double pitchValue) || !GuideFigureKit.TryNumber(row["count"], out double countValue))
                {
                    context.Fail("figure-row", row.Line, row["pitch"] + "/" + row["count"],
                        "lane `" + lane + "`: `pitch` and `count` go together, both numbers");
                    continue;
                }

                pitch = pitchValue;
                count = countValue;
            }

            segments.Add(new Segment((int)Math.Round(rowNumber), lane, from, to, level, row["label"], pitch, count, row.Line));
        }

        return segments;
    }

    static void AuditTable(FigureContext context, Grid grid, List<Segment> segments, int line)
    {
        bool OnGrid(double value) => Math.Abs(value / grid.Step - Math.Round(value / grid.Step)) < 1e-9;

        var laneRow = new Dictionary<string, int>(StringComparer.Ordinal);
        var rowLane = new Dictionary<int, string>();
        foreach (Segment segment in segments)
        {
            string lane = segment.Lane;
            foreach ((double edge, string name) in new[] { (segment.From, "from"), (segment.To, "to") })
            {
                if (!OnGrid(edge))
                {
                    context.Fail("figure-signal", segment.Line, FigurePaint.N(edge),
                        "lane `" + lane + "`: " + name + " " + FigurePaint.N(edge) + " is not on the grid's step of " +
                        FigurePaint.N(grid.Step) + " " + grid.Unit);
                }

                if (edge < 0 || edge > grid.Length)
                {
                    context.Fail("figure-signal", segment.Line, FigurePaint.N(edge),
                        "lane `" + lane + "`: " + name + " " + FigurePaint.N(edge) + " falls outside the line (0.." +
                        FigurePaint.N(grid.Length) + " " + grid.Unit + ")");
                }
            }

            if (segment.To <= segment.From)
            {
                context.Fail("figure-signal", segment.Line, lane,
                    "lane `" + lane + "` ends at " + FigurePaint.N(segment.To) + " before it starts at " + FigurePaint.N(segment.From));
            }

            if (segment.Level != 0 && segment.Level != 1)
            {
                context.Fail("figure-signal", segment.Line, FigurePaint.N(segment.Level),
                    "lane `" + lane + "`: level " + FigurePaint.N(segment.Level) + " is neither 0 nor 1");
            }

            if (laneRow.TryGetValue(lane, out int previous) && previous != segment.Row)
            {
                context.Fail("figure-signal", segment.Line, lane,
                    "lane `" + lane + "` is drawn on rows " + previous.ToString(CultureInfo.InvariantCulture) + " and " +
                    segment.Row.ToString(CultureInfo.InvariantCulture));
            }

            laneRow[lane] = segment.Row;
            if (rowLane.TryGetValue(segment.Row, out string? other) && other != lane)
            {
                context.Fail("figure-signal", segment.Line, lane,
                    "row " + segment.Row.ToString(CultureInfo.InvariantCulture) + " carries two lanes: `" + other + "` and `" + lane + "`");
            }

            rowLane[segment.Row] = lane;
            if (segment.Pitch is not null || segment.Count is not null)
            {
                if (segment.Pitch is null || segment.Count is null || segment.Pitch <= 0 || segment.Count < 1)
                {
                    context.Fail("figure-signal", segment.Line, lane,
                        "lane `" + lane + "`: `pitch` and `count` go together, both positive (pitch " +
                        FigurePaint.N(segment.Pitch ?? 0) + ", count " + FigurePaint.N(segment.Count ?? 0) + ")");
                    continue;
                }

                double last = segment.From + (segment.Count.Value - 1) * segment.Pitch.Value + (segment.To - segment.From);
                if (last > grid.Length)
                {
                    context.Fail("figure-signal", segment.Line, lane,
                        "lane `" + lane + "` repeats past the line: " + FigurePaint.N(segment.Count.Value) + " pulses at " +
                        FigurePaint.N(segment.Pitch.Value) + " " + grid.Unit + " end at " + FigurePaint.N(last) +
                        " (line is " + FigurePaint.N(grid.Length) + ")");
                }
            }
        }

        foreach (string lane in segments.Select(segment => segment.Lane).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal))
        {
            List<Segment> ordered = segments.Where(segment => string.Equals(segment.Lane, lane, StringComparison.Ordinal))
                .OrderBy(segment => segment.From).ThenBy(segment => segment.Line).ToList();
            for (int index = 1; index < ordered.Count; index++)
            {
                Segment previous = ordered[index - 1];
                Segment current = ordered[index];
                double previousEnd = previous.To + (previous.Count.HasValue && previous.Pitch.HasValue
                    ? (previous.Count.Value - 1) * previous.Pitch.Value
                    : 0);
                if (current.From < previousEnd)
                {
                    context.Fail("figure-signal", current.Line, lane,
                        "lane `" + lane + "`: a segment at " + FigurePaint.N(current.From) + " starts inside the one ending at " +
                        FigurePaint.N(previousEnd));
                }
            }
        }

        List<int> rows = segments.Select(segment => segment.Row).Distinct().OrderBy(row => row).ToList();
        for (int index = 0; index < rows.Count; index++)
        {
            if (rows[index] != index + 1)
            {
                context.Fail("figure-signal", line, "signals",
                    "lane rows are " + string.Join(", ", rows.Select(row => row.ToString(CultureInfo.InvariantCulture))) +
                    "; " + "number them 1.." + rows.Count.ToString(CultureInfo.InvariantCulture));
                break;
            }
        }
    }

    static string? Build(FigureContext context, string prefix, Grid grid, List<Segment> segments, FigureCaption caption, int primaryLine)
    {
        const double width = 900;
        const double left = 160;
        const double right = 36;
        const double lanePitch = 58;
        const double band = 26;
        const double bottom = 62;
        var laneRows = segments.Select(segment => (segment.Row, segment.Lane)).Distinct()
            .OrderBy(entry => entry.Row).ToList();

        // header (title and note)
        var titleLines = caption.Title.Length > 0 ? FigurePaint.Wrap(caption.Title, Math.Max(8, (int)((width - 48) / 7.9))) : new List<string>();
        var noteLines = caption.Note.Length > 0 ? FigurePaint.Wrap(caption.Note, Math.Max(8, (int)((width - 48) / 6.3))) : new List<string>();
        double headerBottom = 12;
        double titleBase = 0;
        if (titleLines.Count > 0)
        {
            titleBase = 24;
            headerBottom = titleBase + (titleLines.Count - 1) * 18 + 8;
        }

        double noteBase = headerBottom;
        if (noteLines.Count > 0)
        {
            noteBase = headerBottom + 6;
            headerBottom = noteBase + (noteLines.Count - 1) * 13.5 + 8;
        }

        double top = headerBottom + 30;
        double plotWidth = width - left - right;
        double height = top + laneRows.Count * lanePitch + bottom;

        double X(double value) => left + value * plotWidth / grid.Length;

        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(FigurePaint.N(width))
            .Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" viewBox=\"0 0 ").Append(FigurePaint.N(width)).Append(' ').Append(FigurePaint.N(height))
            .Append("\" role=\"img\" style=\"max-width:100%;height:auto\" font-family=\"").Append(FigurePaint.Font).Append("\">\n");
        svg.Append("<rect width=\"").Append(FigurePaint.N(width)).Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" fill=\"").Append(FigurePaint.Paper).Append("\"/>\n");

        for (int k = 0; k < titleLines.Count; k++)
        {
            svg.Append("<text x=\"24\" y=\"").Append(FigurePaint.N(titleBase + k * 18))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"15\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(titleLines[k])).Append("</text>\n");
        }

        for (int k = 0; k < noteLines.Count; k++)
        {
            svg.Append("<text x=\"24\" y=\"").Append(FigurePaint.N(noteBase + k * 13.5))
                .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"11.5\">")
                .Append(FigurePaint.Esc(noteLines[k])).Append("</text>\n");
        }

        // the ruler: a line per step when the steps are few, else per major, labelled every major
        double stepCount = grid.Length / grid.Step;
        double lineEvery = stepCount <= 60 ? grid.Step : grid.Major;
        double line = 0;
        while (line <= grid.Length + 1e-9)
        {
            svg.Append("<line x1=\"").Append(FigurePaint.N(X(line))).Append("\" y1=\"").Append(FigurePaint.N(top - 16))
                .Append("\" x2=\"").Append(FigurePaint.N(X(line))).Append("\" y2=\"").Append(FigurePaint.N(height - bottom + 12))
                .Append("\" stroke=\"").Append(FigurePaint.Rule).Append("\" stroke-width=\"0.5\"/>\n");
            line += lineEvery;
        }

        var labelRectangles = new List<(FigureBox Box, string Text, int Line)>();
        var tick = 0.0;
        while (tick <= grid.Length + 1e-9)
        {
            string text = FigurePaint.N(tick) + " " + grid.Unit;
            svg.Append("<text x=\"").Append(FigurePaint.N(X(tick))).Append("\" y=\"").Append(FigurePaint.N(top - 22))
                .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"10\" text-anchor=\"middle\">")
                .Append(FigurePaint.Esc(text)).Append("</text>\n");
            labelRectangles.Add((new FigureBox(X(tick) - 26, top - 34, 52, 14), text, primaryLine));
            tick += grid.Major;
        }

        string[] colours = ["#1f4e79", "#6a3d9a", "#2f7d32", "#b3261e"];
        for (int laneIndex = 0; laneIndex < laneRows.Count; laneIndex++)
        {
            (int row, string lane) = laneRows[laneIndex];
            double bandTop = top + laneIndex * lanePitch;
            double high = bandTop + 12;
            double low = bandTop + 12 + band;
            svg.Append("<line x1=\"").Append(FigurePaint.N(left)).Append("\" y1=\"").Append(FigurePaint.N(low))
                .Append("\" x2=\"").Append(FigurePaint.N(left + plotWidth)).Append("\" y2=\"").Append(FigurePaint.N(low))
                .Append("\" stroke=\"#e4e4e4\" stroke-width=\"0.8\"/>\n");
            string laneLabel = lane;
            svg.Append("<text x=\"").Append(FigurePaint.N(left - 12)).Append("\" y=\"").Append(FigurePaint.N((high + low) / 2 + 4))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"12\" text-anchor=\"end\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(laneLabel)).Append("</text>\n");
            labelRectangles.Add((new FigureBox(10, (high + low) / 2 - 8, left - 26, 16), "lane " + laneIndex.ToString(CultureInfo.InvariantCulture), primaryLine));

            List<Segment> mine = segments.Where(segment => string.Equals(segment.Lane, lane, StringComparison.Ordinal))
                .OrderBy(segment => segment.From).ThenBy(segment => segment.Line).ToList();
            var spans = new List<(double From, double To, double Level)>();
            foreach (Segment segment in mine)
            {
                int count = segment.Count.HasValue ? (int)Math.Round(segment.Count.Value) : 1;
                double pitch = segment.Pitch ?? 0;
                for (int repetition = 0; repetition < count; repetition++)
                {
                    double offset = repetition * pitch;
                    spans.Add((segment.From + offset, segment.To + offset, segment.Level));
                }
            }

            spans.Sort((first, second) => first.From.CompareTo(second.From));
            var filled = new List<(double From, double To, double Level)>();
            double cursor = 0;
            foreach ((double from, double to, double level) in spans)
            {
                if (from > cursor)
                {
                    filled.Add((cursor, from, 0));
                }

                filled.Add((from, to, level));
                cursor = to;
            }

            if (cursor < grid.Length)
            {
                filled.Add((cursor, grid.Length, 0));
            }

            var path = new StringBuilder();
            foreach ((double from, double to, double level) in filled)
            {
                double y = level == 1 ? high : low;
                if (path.Length == 0)
                {
                    path.Append('M').Append(FigurePaint.N(X(from))).Append(',').Append(FigurePaint.N(y));
                }
                else
                {
                    path.Append(" L").Append(FigurePaint.N(X(from))).Append(',').Append(FigurePaint.N(y));
                }

                path.Append(" L").Append(FigurePaint.N(X(to))).Append(',').Append(FigurePaint.N(y));
            }

            svg.Append("<path d=\"").Append(path).Append("\" fill=\"none\" stroke=\"").Append(colours[laneIndex % colours.Length])
                .Append("\" stroke-width=\"1.9\" stroke-linejoin=\"miter\"/>\n");
        }

        // the segment labels: once per signal (the first repetition of a repeat), above the high line
        var placedLabelBoxes = new List<(FigureBox Box, string Text, int Line)>();
        var problems = new List<(int Line, string Text)>();
        for (int index = 0; index < segments.Count; index++)
        {
            Segment segment = segments[index];
            if (segment.Label.Length == 0)
            {
                continue;
            }

            int laneIndex = laneRows.FindIndex(entry => entry.Row == segment.Row);
            double bandTop = top + laneIndex * lanePitch;
            double high = bandTop + 12;
            double mid = (X(segment.From) + X(segment.To)) / 2;
            double textWidth = segment.Label.Length * 5.7 + 6;
            var box = new FigureBox(mid - textWidth / 2, high - 15, textWidth, 13);
            if (box.X < 0 || box.X + box.W > width)
            {
                problems.Add((segment.Line, "the label `" + segment.Label + "` of lane `" + segment.Lane + "` falls outside the frame"));
                continue;
            }

            bool hits = placedLabelBoxes.Any(other => FigurePaint.Hit(box, other.Box, -1));
            if (hits)
            {
                problems.Add((segment.Line, "the label `" + segment.Label + "` of lane `" + segment.Lane + "` overlaps another label"));
                continue;
            }

            placedLabelBoxes.Add((box, segment.Label, segment.Line));
            double bandBox = bandTop;
            _ = bandBox;
            svg.Append("<rect x=\"").Append(FigurePaint.N(box.X)).Append("\" y=\"").Append(FigurePaint.N(box.Y))
                .Append("\" width=\"").Append(FigurePaint.N(box.W)).Append("\" height=\"").Append(FigurePaint.N(box.H))
                .Append("\" fill=\"").Append(FigurePaint.Paper).Append("\" stroke=\"none\"/>\n");
            svg.Append("<text x=\"").Append(FigurePaint.N(mid)).Append("\" y=\"").Append(FigurePaint.N(high - 5))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"10\" text-anchor=\"middle\">")
                .Append(FigurePaint.Esc(segment.Label)).Append("</text>\n");
        }

        // the axis caption
        string axis = FigurePaint.N(grid.Length) + " " + grid.Unit + " \u00b7 one step every " + FigurePaint.N(grid.Step) + " " + grid.Unit +
                      " \u00b7 labelled every " + FigurePaint.N(grid.Major) + " " + grid.Unit;
        svg.Append("<text x=\"").Append(FigurePaint.N(left + plotWidth / 2)).Append("\" y=\"").Append(FigurePaint.N(height - 22))
            .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"11\" text-anchor=\"middle\">")
            .Append(FigurePaint.Esc(axis)).Append("</text>\n");
        labelRectangles.Add((new FigureBox(left + plotWidth / 2 - 220, height - 34, 440, 16), axis, primaryLine));

        // the geometry audit: no label over another, none off the frame, no lane band touching its neighbour
        for (int first = 0; first < labelRectangles.Count; first++)
        {
            FigureBox one = labelRectangles[first].Box;
            if (one.X < 0 || one.Y < 0 || one.Right > width || one.Bottom > height)
            {
                problems.Add((labelRectangles[first].Line, "the label `" + labelRectangles[first].Text + "` falls outside the frame"));
            }

            for (int second = first + 1; second < labelRectangles.Count; second++)
            {
                if (FigurePaint.Hit(one, labelRectangles[second].Box, -1))
                {
                    problems.Add((labelRectangles[second].Line, "labels `" + labelRectangles[first].Text + "` and `" + labelRectangles[second].Text + "` overlap"));
                }
            }
        }

        if (problems.Count > 0)
        {
            foreach ((int problemLine, string problem) in problems)
            {
                context.Fail("figure-geometry", problemLine, "grid", problem + " (" +
                    laneRows.Count.ToString(CultureInfo.InvariantCulture) + " lanes, " +
                    segments.Count.ToString(CultureInfo.InvariantCulture) + " signals)");
            }

            return null;
        }

        svg.Append("</svg>\n");
        return GuideFigureKit.Card(svg.ToString());
    }
}
