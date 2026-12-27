using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>
/// The axis family of the figure kit (#571): <c>bands</c> (spans to scale over an address axis —
/// the book's <c>draw-blocks.py bands</c> chart), <c>records</c> (a typed record's fields at
/// their offsets and sizes, drawn to scale with a byte ruler and the field table beside it) and
/// <c>bits</c> (a bit plate: spans of bit positions per word, the record layout applied to a
/// byte or a word). Every chart is a white card with its own ruler; a span whose end precedes
/// its start, a field past the record's total, an overlapping field, a non-hex address or a
/// non-number size is a failure that names the line.
/// </summary>
internal static class GuideFigureSpans
{
    sealed record HeaderLines(List<string> Title, List<string> Note, double TitleBase, double NoteBase, double Bottom);

    static HeaderLines Header(FigureCaption caption, double inner)
    {
        List<string> title = caption.Title.Length > 0
            ? FigurePaint.Wrap(caption.Title, Math.Max(8, (int)(inner / 7.9)))
            : [];
        List<string> note = caption.Note.Length > 0
            ? FigurePaint.Wrap(caption.Note, Math.Max(8, (int)(inner / 6.3)))
            : [];
        double bottom = 14;
        double titleBase = 0;
        if (title.Count > 0)
        {
            titleBase = 24;
            bottom = titleBase + (title.Count - 1) * 18 + 8;
        }

        double noteBase = bottom;
        if (note.Count > 0)
        {
            noteBase = bottom + 6;
            bottom = noteBase + (note.Count - 1) * 13.5 + 6;
        }

        return new HeaderLines(title, note, titleBase, noteBase, bottom + 8);
    }

    static void EmitHeader(StringBuilder svg, HeaderLines header, double margin)
    {
        for (int k = 0; k < header.Title.Count; k++)
        {
            svg.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(header.TitleBase + k * 18))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"15\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(header.Title[k])).Append("</text>\n");
        }

        for (int k = 0; k < header.Note.Count; k++)
        {
            svg.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(header.NoteBase + k * 13.5))
                .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"11.5\">")
                .Append(FigurePaint.Esc(header.Note[k])).Append("</text>\n");
        }
    }

    static string OpenSvg(double width, double height, StringBuilder svg)
    {
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(FigurePaint.N(width))
            .Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" viewBox=\"0 0 ").Append(FigurePaint.N(width)).Append(' ').Append(FigurePaint.N(height))
            .Append("\" role=\"img\" style=\"max-width:100%;height:auto\" font-family=\"").Append(FigurePaint.Font).Append("\">\n");
        svg.Append("<rect width=\"").Append(FigurePaint.N(width)).Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" fill=\"").Append(FigurePaint.Paper).Append("\"/>\n");
        return svg.ToString();
    }

    // =========================================================================================
    // bands — spans to scale over an address axis
    // =========================================================================================

    sealed record Band(long Start, long End, string What, string Kind, string Note);

    public static string? RenderBands(FigureContext context, string prefix, FigureFence fence, FigureCaption caption)
    {
        int startIssues = context.Issues.Count;
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["start", "end", "what", "kind"], ["note"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count == 0)
        {
            context.Fail("figure-row", fence.Start + 1, "bands", "a bands table has no rows");
            return null;
        }

        var bands = new List<Band>();
        foreach (FigureRow row in table.Rows)
        {
            if (!GuideFigureKit.TryHex(row["start"], out long start))
            {
                context.Fail("figure-row", row.Line, row["start"], "a bands `start` is hex (write it `0x…` or `$…`)");
                continue;
            }

            if (!GuideFigureKit.TryHex(row["end"], out long end))
            {
                context.Fail("figure-row", row.Line, row["end"], "a bands `end` is hex (write it `0x…` or `$…`)");
                continue;
            }

            string what = row["what"];
            if (what.Length == 0)
            {
                context.Fail("figure-row", row.Line, "bands", "a band needs a `what`");
                continue;
            }

            if (end < start)
            {
                context.Fail("figure-span", row.Line, row["start"] + "-" + row["end"],
                    "band `" + what + "` ends at " + GuideFigureKit.Hex(end) + " before it starts at " + GuideFigureKit.Hex(start));
                continue;
            }

            if (!FigurePaint.TryKind(row["kind"], out _, out _))
            {
                context.Fail("figure-span", row.Line, row["kind"],
                    "unknown band kind `" + row["kind"] + "` (the kinds: " +
                    string.Join(", ", FigurePaint.Kinds.Select(kind => kind.Name)) + ")");
                continue;
            }

            bands.Add(new Band(start, end, what, row["kind"], row["note"]));
        }

        long? ruler = null;
        if (caption.Ruler.Length > 0)
        {
            if (!GuideFigureKit.TryHex(caption.Ruler, out long step) || step <= 0)
            {
                context.Fail("figure-row", fence.Start + 1, caption.Ruler, "a bands `ruler` is a positive hex step");
            }
            else
            {
                ruler = step;
            }
        }

        if (context.Issues.Count > startIssues)
        {
            return null;
        }

        long size = bands.Max(band => band.End) + 1;
        const double width = 760;
        const double margin = 24;
        const double left = 150;
        const double barWidth = 168;
        const double barHeight = 620;
        HeaderLines header = Header(caption, width - 2 * margin);
        double top = header.Bottom;
        double scale = barHeight / size;

        var labels = new List<(double Centre, double Y, Band Band)>();
        double lastY = double.NegativeInfinity;
        foreach (Band band in bands)
        {
            double y = top + band.Start * scale;
            double h = Math.Max(2.2, (band.End - band.Start + 1) * scale);
            double centre = y + h / 2;
            double labelY = Math.Max(centre, lastY + 46);
            lastY = labelY;
            labels.Add((centre, labelY, band));
        }

        double height = Math.Max(top + barHeight + 40, (labels.Count > 0 ? labels[^1].Y : top) + 40);
        var svg = new StringBuilder();
        OpenSvg(width, height, svg);
        EmitHeader(svg, header, margin);

        foreach ((double centre, double labelY, Band band) in labels)
        {
            FigurePaint.TryKind(band.Kind, out string fill, out _);
            double y = centre - Math.Max(2.2, (band.End - band.Start + 1) * scale) / 2;
            double h = Math.Max(2.2, (band.End - band.Start + 1) * scale);
            svg.Append("<rect x=\"").Append(FigurePaint.N(left)).Append("\" y=\"").Append(FigurePaint.N(y))
                .Append("\" width=\"").Append(FigurePaint.N(barWidth)).Append("\" height=\"").Append(FigurePaint.N(h))
                .Append("\" fill=\"").Append(fill).Append("\" stroke=\"").Append(FigurePaint.BoxStroke).Append("\" stroke-width=\"0.7\"/>\n");
        }

        foreach ((double centre, double labelY, Band band) in labels)
        {
            svg.Append("<line x1=\"").Append(FigurePaint.N(left + barWidth)).Append("\" y1=\"").Append(FigurePaint.N(centre))
                .Append("\" x2=\"").Append(FigurePaint.N(left + barWidth + 26)).Append("\" y2=\"").Append(FigurePaint.N(labelY))
                .Append("\" stroke=\"").Append(FigurePaint.Muted).Append("\" stroke-width=\"0.8\"/>\n");
            svg.Append("<text x=\"").Append(FigurePaint.N(left + barWidth + 32)).Append("\" y=\"").Append(FigurePaint.N(labelY + 4))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"11.5\">").Append(FigurePaint.Esc(band.What)).Append("</text>\n");
            if (band.Note.Length > 0)
            {
                svg.Append("<text x=\"").Append(FigurePaint.N(left + barWidth + 32)).Append("\" y=\"").Append(FigurePaint.N(labelY + 18))
                    .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"10\">").Append(FigurePaint.Esc(band.Note)).Append("</text>\n");
            }

            svg.Append("<text x=\"").Append(FigurePaint.N(left + barWidth + 32)).Append("\" y=\"").Append(FigurePaint.N(labelY + 31))
                .Append("\" fill=\"").Append(FigurePaint.Dim).Append("\" font-size=\"9.5\">")
                .Append(FigurePaint.Esc(GuideFigureKit.Hex(band.Start) + "\u2013" + GuideFigureKit.Hex(band.End))).Append("</text>\n");
        }

        long tick = ruler ?? AutoHexStep(size);
        long mark = 0;
        while (mark <= size)
        {
            double y = top + mark * scale;
            svg.Append("<line x1=\"").Append(FigurePaint.N(left - 6)).Append("\" y1=\"").Append(FigurePaint.N(y))
                .Append("\" x2=\"").Append(FigurePaint.N(left)).Append("\" y2=\"").Append(FigurePaint.N(y))
                .Append("\" stroke=\"#999999\" stroke-width=\"0.8\"/>\n");
            svg.Append("<text x=\"").Append(FigurePaint.N(left - 12)).Append("\" y=\"").Append(FigurePaint.N(y + 3.5))
                .Append("\" fill=\"#777777\" font-size=\"9.5\" text-anchor=\"end\">$")
                .Append(mark.ToString("X6", CultureInfo.InvariantCulture)).Append("</text>\n");
            mark += tick;
        }

        svg.Append("</svg>\n");
        return GuideFigureKit.Card(svg.ToString());
    }

    /// <summary>The smallest power-of-two hex step giving at most twelve ticks over the axis.</summary>
    static long AutoHexStep(long size)
    {
        long step = 0x10;
        while (size / step > 12 && step < 0x10000000)
        {
            step <<= 1;
        }

        return step;
    }

    // =========================================================================================
    // records — a typed record's fields, to scale, with its byte ruler and field table
    // =========================================================================================

    sealed record Field(long Offset, long Size, string Name, string Note, int Line);

    sealed record Record(string Name, long Total, List<Field> Fields, int Line);

    public static string? RenderRecords(FigureContext context, string prefix, FigureFence fence, FigureCaption caption)
    {
        int startIssues = context.Issues.Count;
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["record", "total", "offset", "size", "field"], ["note"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count == 0)
        {
            context.Fail("figure-row", fence.Start + 1, "records", "a records table has no rows");
            return null;
        }

        var records = new List<Record>();
        foreach (FigureRow row in table.Rows)
        {
            string name = row["record"];
            if (name.Length == 0)
            {
                context.Fail("figure-row", row.Line, "records", "a records row needs a `record` name");
                continue;
            }

            if (!GuideFigureKit.TryCount(row["total"], out long total) || total <= 0)
            {
                context.Fail("figure-row", row.Line, row["total"], "record `" + name + "`: `total` is a byte count (a number, or hex with 0x or $)");
                continue;
            }

            if (!GuideFigureKit.TryCount(row["offset"], out long offset) || offset < 0)
            {
                context.Fail("figure-row", row.Line, row["offset"], "record `" + name + "`: `offset` is a byte offset (a number, or hex with 0x or $)");
                continue;
            }

            if (!GuideFigureKit.TryCount(row["size"], out long size) || size <= 0)
            {
                context.Fail("figure-row", row.Line, row["size"], "record `" + name + "`: `size` is a positive byte count");
                continue;
            }

            string field = row["field"];
            if (field.Length == 0)
            {
                context.Fail("figure-row", row.Line, name, "record `" + name + "`: a field row needs a `field` name");
                continue;
            }

            Record? record = records.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
            if (record is null)
            {
                record = new Record(name, total, [], row.Line);
                records.Add(record);
            }
            else if (record.Total != total)
            {
                context.Fail("figure-span", row.Line, name,
                    "record `" + name + "` declares total " + record.Total.ToString(CultureInfo.InvariantCulture) +
                    " on line " + record.Line.ToString(CultureInfo.InvariantCulture) + " and " +
                    total.ToString(CultureInfo.InvariantCulture) + " here");
                continue;
            }

            if (offset + size > record.Total)
            {
                context.Fail("figure-span", row.Line, field,
                    "field `" + field + "` of `" + name + "` runs " + offset.ToString(CultureInfo.InvariantCulture) +
                    ".." + (offset + size).ToString(CultureInfo.InvariantCulture) + ", past the record's " +
                    record.Total.ToString(CultureInfo.InvariantCulture) + " bytes");
                continue;
            }

            record.Fields.Add(new Field(offset, size, field, row["note"], row.Line));
        }

        foreach (Record record in records)
        {
            List<Field> ordered = record.Fields.OrderBy(field => field.Offset).ThenBy(field => field.Line).ToList();
            for (int index = 1; index < ordered.Count; index++)
            {
                Field previous = ordered[index - 1];
                Field current = ordered[index];
                if (current.Offset < previous.Offset + previous.Size)
                {
                    context.Fail("figure-span", current.Line, current.Name,
                        "fields `" + previous.Name + "` and `" + current.Name + "` of `" + record.Name + "` overlap");
                }
            }
        }

        long? ruler = null;
        if (caption.Ruler.Length > 0)
        {
            if (!GuideFigureKit.TryCount(caption.Ruler, out long step) || step <= 0)
            {
                context.Fail("figure-row", fence.Start + 1, caption.Ruler, "a records `ruler` is a positive byte step");
            }
            else
            {
                ruler = step;
            }
        }

        if (context.Issues.Count > startIssues)
        {
            return null;
        }

        const double width = 880;
        const double margin = 24;
        const double barX = margin;
        const double barWidth = 600;
        const double barHeight = 26;
        HeaderLines header = Header(caption, width - 2 * margin);
        var svg = new StringBuilder();
        var body = new StringBuilder();
        double y = header.Bottom;
        foreach (Record record in records)
        {
            double scale = barWidth / record.Total;   // each record fills the bar: fields to scale within it
            List<Field> ordered = record.Fields.OrderBy(field => field.Offset).ThenBy(field => field.Line).ToList();
            body.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(y + 12))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"13\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(record.Name)).Append("</text>\n");
            // the byte total is right-aligned over the bar's right end, never placed after a
            // guessed width of the name: a fixed per-character estimate underran the bold 13 px
            // name and collided with the total on long names (`SpawnRecord`, #650)
            body.Append("<text x=\"").Append(FigurePaint.N(barX + barWidth)).Append("\" y=\"").Append(FigurePaint.N(y + 12))
                .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"10.5\" text-anchor=\"end\">")
                .Append(record.Total.ToString(CultureInfo.InvariantCulture)).Append(" B</text>\n");
            double barTop = y + 18;
            for (int index = 0; index < ordered.Count; index++)
            {
                Field field = ordered[index];
                double x = barX + field.Offset * scale;
                double w = field.Size * scale;
                body.Append("<rect x=\"").Append(FigurePaint.N(x)).Append("\" y=\"").Append(FigurePaint.N(barTop))
                    .Append("\" width=\"").Append(FigurePaint.N(w)).Append("\" height=\"").Append(FigurePaint.N(barHeight))
                    .Append("\" fill=\"").Append(index % 2 == 0 ? "#dfe8f2" : "#c6d7e8")
                    .Append("\" stroke=\"").Append(FigurePaint.BoxStroke).Append("\" stroke-width=\"0.8\"/>\n");
            }

            body.Append("<rect x=\"").Append(FigurePaint.N(barX)).Append("\" y=\"").Append(FigurePaint.N(barTop))
                .Append("\" width=\"").Append(FigurePaint.N(barWidth)).Append("\" height=\"").Append(FigurePaint.N(barHeight))
                .Append("\" fill=\"none\" stroke=\"").Append(FigurePaint.BoxStroke).Append("\" stroke-width=\"1.3\"/>\n");

            long step = ruler ?? AutoByteStep(record.Total, scale);
            long mark = 0;
            while (mark <= record.Total)
            {
                double x = barX + mark * scale;
                body.Append("<line x1=\"").Append(FigurePaint.N(x)).Append("\" y1=\"").Append(FigurePaint.N(barTop + barHeight))
                    .Append("\" x2=\"").Append(FigurePaint.N(x)).Append("\" y2=\"").Append(FigurePaint.N(barTop + barHeight + 5))
                    .Append("\" stroke=\"#888888\" stroke-width=\"0.8\"/>\n");
                if (mark < record.Total)
                {
                    body.Append("<text x=\"").Append(FigurePaint.N(x)).Append("\" y=\"").Append(FigurePaint.N(barTop + barHeight + 16))
                        .Append("\" fill=\"#777777\" font-size=\"9\" text-anchor=\"middle\">+")
                        .Append(mark.ToString("X2", CultureInfo.InvariantCulture)).Append("</text>\n");
                }

                mark += step;
            }

            double tableY = barTop + barHeight + 30;
            body.Append("<text x=\"").Append(FigurePaint.N(margin + 6)).Append("\" y=\"").Append(FigurePaint.N(tableY))
                .Append("\" fill=\"").Append(FigurePaint.Dim).Append("\" font-size=\"9\" letter-spacing=\"0.06em\">OFFSET</text>\n");
            body.Append("<text x=\"").Append(FigurePaint.N(margin + 62)).Append("\" y=\"").Append(FigurePaint.N(tableY))
                .Append("\" fill=\"").Append(FigurePaint.Dim).Append("\" font-size=\"9\" letter-spacing=\"0.06em\">SIZE</text>\n");
            body.Append("<text x=\"").Append(FigurePaint.N(margin + 110)).Append("\" y=\"").Append(FigurePaint.N(tableY))
                .Append("\" fill=\"").Append(FigurePaint.Dim).Append("\" font-size=\"9\" letter-spacing=\"0.06em\">FIELD</text>\n");
            body.Append("<text x=\"").Append(FigurePaint.N(margin + 300)).Append("\" y=\"").Append(FigurePaint.N(tableY))
                .Append("\" fill=\"").Append(FigurePaint.Dim).Append("\" font-size=\"9\" letter-spacing=\"0.06em\">NOTE</text>\n");
            double rowY = tableY + 15;
            int noteWidth = Math.Max(12, (int)((width - margin - (margin + 300)) / 6.1));
            foreach (Field field in ordered)
            {
                body.Append("<text x=\"").Append(FigurePaint.N(margin + 6)).Append("\" y=\"").Append(FigurePaint.N(rowY))
                    .Append("\" fill=\"#333333\" font-size=\"10\">+0x")
                    .Append(field.Offset.ToString("X2", CultureInfo.InvariantCulture)).Append("</text>\n");
                body.Append("<text x=\"").Append(FigurePaint.N(margin + 62)).Append("\" y=\"").Append(FigurePaint.N(rowY))
                    .Append("\" fill=\"#333333\" font-size=\"10\">").Append(field.Size.ToString(CultureInfo.InvariantCulture)).Append(" B</text>\n");
                body.Append("<text x=\"").Append(FigurePaint.N(margin + 110)).Append("\" y=\"").Append(FigurePaint.N(rowY))
                    .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"11\">").Append(FigurePaint.Esc(field.Name)).Append("</text>\n");
                List<string> noteLines = field.Note.Length > 0 ? FigurePaint.Wrap(field.Note, noteWidth) : [];
                for (int k = 0; k < noteLines.Count; k++)
                {
                    body.Append("<text x=\"").Append(FigurePaint.N(margin + 300)).Append("\" y=\"").Append(FigurePaint.N(rowY + k * 13))
                        .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"10\">").Append(FigurePaint.Esc(noteLines[k])).Append("</text>\n");
                }

                rowY += Math.Max(1, noteLines.Count) * 13 + 3;
            }

            y = rowY + 12;
        }

        double height = y + 4;
        OpenSvg(width, height, svg);
        EmitHeader(svg, header, margin);
        svg.Append(body);
        svg.Append("</svg>\n");
        return GuideFigureKit.Card(svg.ToString());
    }

    /// <summary>The smallest power-of-two byte step giving at most sixteen ticks, and at least a
    /// 34-pixel gap between two tick labels.</summary>
    static long AutoByteStep(long total, double scale)
    {
        long step = 1;
        while ((total / step > 16 || step * scale < 34) && step < 1_000_000)
        {
            step <<= 1;
        }

        return step;
    }

    // =========================================================================================
    // bits — a bit plate: spans of bit positions per word
    // =========================================================================================

    sealed record BitSpan(int From, int To, string Kind, string Label, string Note, int Line);

    public static string? RenderBits(FigureContext context, string prefix, FigureFence fence, FigureCaption caption)
    {
        int startIssues = context.Issues.Count;
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["row", "from", "to", "kind", "label"], ["note"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count == 0)
        {
            context.Fail("figure-row", fence.Start + 1, "bits", "a bits table has no rows");
            return null;
        }

        var rows = new List<(string Word, List<BitSpan> Spans)>();
        foreach (FigureRow row in table.Rows)
        {
            string word = row["row"];
            if (word.Length == 0)
            {
                context.Fail("figure-row", row.Line, "bits", "a bits row needs a `row` (the word it lays out)");
                continue;
            }

            if (!GuideFigureKit.TryBit(row["from"], out int from) || !GuideFigureKit.TryBit(row["to"], out int to))
            {
                context.Fail("figure-row", row.Line, row["from"] + ".." + row["to"],
                    "a bits span names whole bit numbers (decimal digits) of `" + word + "`");
                continue;
            }

            if (from > to)
            {
                context.Fail("figure-span", row.Line, from.ToString(CultureInfo.InvariantCulture) + ".." + to.ToString(CultureInfo.InvariantCulture),
                    "bits " + from.ToString(CultureInfo.InvariantCulture) + ".." + to.ToString(CultureInfo.InvariantCulture) +
                    " of `" + word + "` end before they start");
                continue;
            }

            if (from < 0 || to > 63)
            {
                context.Fail("figure-span", row.Line, from.ToString(CultureInfo.InvariantCulture) + ".." + to.ToString(CultureInfo.InvariantCulture),
                    "bits " + from.ToString(CultureInfo.InvariantCulture) + ".." + to.ToString(CultureInfo.InvariantCulture) +
                    " of `" + word + "` fall outside 0..63");
                continue;
            }

            if (!FigurePaint.TryKind(row["kind"], out _, out _))
            {
                context.Fail("figure-span", row.Line, row["kind"],
                    "unknown bit kind `" + row["kind"] + "` (the kinds: " +
                    string.Join(", ", FigurePaint.Kinds.Select(kind => kind.Name)) + ")");
                continue;
            }

            string label = row["label"];
            if (label.Length == 0)
            {
                context.Fail("figure-row", row.Line, word, "a bits span of `" + word + "` needs a `label`");
                continue;
            }

            (string Word, List<BitSpan> Spans) entry = rows.FirstOrDefault(candidate => string.Equals(candidate.Word, word, StringComparison.Ordinal));
            if (entry.Spans is null)
            {
                entry = (word, []);
                rows.Add(entry);
            }

            entry.Spans.Add(new BitSpan(from, to, row["kind"], label, row["note"], row.Line));
        }

        foreach ((string word, List<BitSpan> spans) in rows)
        {
            List<BitSpan> ordered = spans.OrderBy(span => span.From).ThenBy(span => span.Line).ToList();
            for (int index = 1; index < ordered.Count; index++)
            {
                if (ordered[index].From <= ordered[index - 1].To)
                {
                    context.Fail("figure-span", ordered[index].Line, word,
                        "bits " + ordered[index].From.ToString(CultureInfo.InvariantCulture) + ".." +
                        ordered[index].To.ToString(CultureInfo.InvariantCulture) + " of `" + word + "` overlap bits " +
                        ordered[index - 1].From.ToString(CultureInfo.InvariantCulture) + ".." +
                        ordered[index - 1].To.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        if (context.Issues.Count > startIssues)
        {
            return null;
        }

        const double width = 880;
        const double margin = 24;
        const double gutter = 108;
        int maxBits = rows.Max(row => row.Spans.Max(span => span.To)) + 1;
        double cellWidth = Math.Min(30, (width - 2 * margin - gutter) / maxBits);
        double stripX = margin + gutter;
        int labelWidth = Math.Max(12, (int)((width - margin - (margin + 150)) / 6.1));
        HeaderLines header = Header(caption, width - 2 * margin);
        var svg = new StringBuilder();
        var body = new StringBuilder();
        double y = header.Bottom;
        foreach ((string word, List<BitSpan> spans) in rows)
        {
            List<BitSpan> ordered = spans.OrderBy(span => span.From).ThenBy(span => span.Line).ToList();
            double stripY = y + 6;
            body.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(stripY + 13))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"11.5\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(word)).Append("</text>\n");
            for (int bit = maxBits - 1; bit >= 0; bit--)
            {
                int slot = maxBits - 1 - bit;
                double x = stripX + slot * cellWidth;
                string fill = "#f0f0f0";
                foreach (BitSpan span in ordered)
                {
                    if (bit >= span.From && bit <= span.To)
                    {
                        FigurePaint.TryKind(span.Kind, out fill, out _);
                    }
                }

                body.Append("<rect x=\"").Append(FigurePaint.N(x)).Append("\" y=\"").Append(FigurePaint.N(stripY))
                    .Append("\" width=\"").Append(FigurePaint.N(cellWidth - 1)).Append("\" height=\"18\" fill=\"").Append(fill)
                    .Append("\" stroke=\"#999999\" stroke-width=\"0.7\"/>\n");
                body.Append("<text x=\"").Append(FigurePaint.N(x + (cellWidth - 1) / 2)).Append("\" y=\"").Append(FigurePaint.N(stripY + 31))
                    .Append("\" fill=\"#666666\" font-size=\"8.4\" text-anchor=\"middle\">")
                    .Append(bit.ToString(CultureInfo.InvariantCulture)).Append("</text>\n");
            }

            double rowY = stripY + 44;
            foreach (BitSpan span in ordered)
            {
                string range = span.From == span.To
                    ? "bit " + span.From.ToString(CultureInfo.InvariantCulture)
                    : "bits " + span.From.ToString(CultureInfo.InvariantCulture) + ".." + span.To.ToString(CultureInfo.InvariantCulture);
                body.Append("<text x=\"").Append(FigurePaint.N(margin + 6)).Append("\" y=\"").Append(FigurePaint.N(rowY))
                    .Append("\" fill=\"#333333\" font-size=\"10\">").Append(range).Append("</text>\n");
                body.Append("<text x=\"").Append(FigurePaint.N(margin + 92)).Append("\" y=\"").Append(FigurePaint.N(rowY))
                    .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"10\">").Append(FigurePaint.Esc(span.Kind)).Append("</text>\n");
                string label = span.Note.Length > 0 ? span.Label + " \u2014 " + span.Note : span.Label;
                List<string> lines = FigurePaint.Wrap(label, labelWidth);
                for (int k = 0; k < lines.Count; k++)
                {
                    body.Append("<text x=\"").Append(FigurePaint.N(margin + 150)).Append("\" y=\"").Append(FigurePaint.N(rowY + k * 13))
                        .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"10.5\">").Append(FigurePaint.Esc(lines[k])).Append("</text>\n");
                }

                rowY += Math.Max(1, lines.Count) * 13 + 3;
            }

            y = rowY + 14;
        }

        double height = y + 4;
        OpenSvg(width, height, svg);
        EmitHeader(svg, header, margin);
        svg.Append(body);
        svg.Append("</svg>\n");
        return GuideFigureKit.Card(svg.ToString());
    }
}
