using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>
/// The block family of the figure kit (#571): <c>blocks</c> + <c>edges</c> + an optional
/// <c>layout</c> fence, drawn as boxes on a chapter-declared grid with grouped, labelled wires —
/// a block map (`map`), a flow or state diagram with back-edges (`flow`), or a chain of stages
/// (`sequence`). **Layout is presentation, not a claim**: the cells come from the chapter's
/// <c>layout</c> fence (or, with no fence, the declaration order as one column), and a block with
/// no cell is a failure, not a guess. Wires are routed through the gaps between cells, so a wire
/// can never cross a block it does not belong to; a label that hits a block or another label, or
/// a wire outside the frame, stops the figure (<c>figure-geometry</c>) the way the book's
/// <c>draw-blocks.py</c> audit does.
/// </summary>
internal static class GuideFigureBlocks
{
    internal sealed record Block(string Id, string Title, string Detail, int Line);

    internal sealed record Wire(int Index, string From, string To, string Group, string Label, int Line);

    internal static string? Render(
        FigureContext context,
        string prefix,
        FigureFence blocksFence,
        FigureFence edgesFence,
        FigureFence? layoutFence,
        FigureCaption caption)
    {
        int startIssues = context.Issues.Count;
        List<Block>? blocks = ReadBlocks(context, blocksFence);
        List<Wire>? wires = ReadEdges(context, edgesFence);
        if (blocks is null || wires is null)
        {
            return null;
        }

        var byId = new Dictionary<string, Block>(StringComparer.Ordinal);
        foreach (Block block in blocks)
        {
            if (!byId.TryAdd(block.Id, block))
            {
                context.Fail("figure-row", block.Line, block.Id, "two blocks carry the id `" + block.Id + "`");
            }
        }

        string kind = "sequence";
        var cells = new Dictionary<string, (int Col, int Row)>(StringComparer.Ordinal);
        bool layoutDeclared = layoutFence is not null;
        if (layoutFence is not null)
        {
            (kind, cells) = ReadLayout(context, layoutFence);
            if (kind.Length == 0)
            {
                return null;
            }
        }
        else
        {
            for (int index = 0; index < blocks.Count; index++)
            {
                cells[blocks[index].Id] = (0, index);
            }
        }

        if (layoutDeclared)
        {
            foreach (Block block in blocks)
            {
                if (!cells.ContainsKey(block.Id))
                {
                    context.Fail("figure-cell", block.Line, block.Id,
                        "block `" + block.Id + "` has no cell in the layout (" + kind + "): a block with no cell is an error, not a guess");
                }
            }
        }

        foreach ((string id, (int col, int row)) in cells.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!byId.ContainsKey(id))
            {
                context.Fail("figure-cell", layoutFence?.Start + 1 ?? blocksFence.Start + 1, id,
                    "the layout places `" + id + "`, which is not a block of this figure");
                continue;
            }

            if (col < 0 || row < 0)
            {
                context.Fail("figure-cell", layoutFence?.Start + 1 ?? blocksFence.Start + 1, id,
                    "block `" + id + "` is placed at column " + col.ToString(CultureInfo.InvariantCulture) +
                    ", row " + row.ToString(CultureInfo.InvariantCulture) + ": both must be 0 or more");
            }
        }

        var occupied = new Dictionary<(int Col, int Row), string>();
        foreach (Block block in blocks)
        {
            if (cells.TryGetValue(block.Id, out (int Col, int Row) cell))
            {
                if (!occupied.TryAdd(cell, block.Id))
                {
                    context.Fail("figure-cell", block.Line, block.Id,
                        "blocks `" + occupied[cell] + "` and `" + block.Id + "` share one layout cell (" +
                        cell.Col.ToString(CultureInfo.InvariantCulture) + ", " + cell.Row.ToString(CultureInfo.InvariantCulture) + ")");
                }
            }
        }

        foreach (Wire wire in wires)
        {
            if (!byId.ContainsKey(wire.From))
            {
                context.Fail("figure-edge", wire.Line, wire.From,
                    "an edge starts at `" + wire.From + "`, which is not a block of this figure");
            }

            if (!byId.ContainsKey(wire.To))
            {
                context.Fail("figure-edge", wire.Line, wire.To,
                    "an edge ends at `" + wire.To + "`, which is not a block of this figure");
            }

            if (!FigurePaint.TryGroup(wire.Group, out _))
            {
                context.Fail("figure-edge", wire.Line, wire.Group,
                    "unknown wire group `" + wire.Group + "` (the groups: " +
                    string.Join(", ", FigurePaint.Groups.Select(group => group.Name)) + ")");
            }
        }

        if (context.Issues.Count > startIssues)
        {
            return null;
        }

        return Build(context, prefix, blocks, wires, kind, cells, caption, blocksFence.Start + 1);
    }

    static List<Block>? ReadBlocks(FigureContext context, FigureFence fence)
    {
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["id", "title"], ["detail"]);
        if (table is null)
        {
            return null;
        }

        if (table.Rows.Count == 0)
        {
            context.Fail("figure-row", fence.Start + 1, "blocks", "a blocks table has no rows");
            return null;
        }

        var blocks = new List<Block>();
        foreach (FigureRow row in table.Rows)
        {
            string id = row["id"];
            string title = row["title"];
            if (id.Length == 0)
            {
                context.Fail("figure-row", row.Line, "blocks", "a block row has no id");
                continue;
            }

            if (title.Length == 0)
            {
                context.Fail("figure-row", row.Line, id, "block `" + id + "` has no title");
                continue;
            }

            blocks.Add(new Block(id, title, row["detail"], row.Line));
        }

        return blocks;
    }

    static List<Wire>? ReadEdges(FigureContext context, FigureFence fence)
    {
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["from", "to", "group"], ["wires", "label"]);
        if (table is null)
        {
            return null;
        }

        var wires = new List<Wire>();
        foreach (FigureRow row in table.Rows)
        {
            string from = row["from"];
            string to = row["to"];
            string group = row["group"];
            if (from.Length == 0 || to.Length == 0)
            {
                context.Fail("figure-row", row.Line, "edges", "an edge row needs both `from` and `to`");
                continue;
            }

            if (group.Length == 0)
            {
                context.Fail("figure-row", row.Line, from + "->" + to, "an edge row needs a `group`");
                continue;
            }

            string label = row["label"].Length > 0 ? row["label"] : row["wires"];
            wires.Add(new Wire(wires.Count, from, to, group, label, row.Line));
        }

        return wires;
    }

    static (string Kind, Dictionary<string, (int Col, int Row)> Cells) ReadLayout(FigureContext context, FigureFence fence)
    {
        var cells = new Dictionary<string, (int Col, int Row)>(StringComparer.Ordinal);
        FigureTable? table = GuideFigureKit.ReadTable(context, fence, ["key", "value"], []);
        if (table is null)
        {
            return (string.Empty, cells);
        }

        string kind = "map";
        foreach (FigureRow entry in table.Rows)
        {
            string key = entry["key"];
            string value = entry["value"];
            if (key.Length == 0)
            {
                context.Fail("figure-row", entry.Line, "layout", "a layout row has no key");
                continue;
            }

            if (string.Equals(key, "kind", StringComparison.Ordinal))
            {
                if (value is not ("map" or "flow" or "sequence"))
                {
                    context.Fail("figure-fence", entry.Line, value,
                        "unknown block layout `" + value + "` (have: map, flow, sequence)");
                    return (string.Empty, cells);
                }

                kind = value;
                continue;
            }

            string[] parts = value.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int cellCol) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int cellRow))
            {
                context.Fail("figure-cell", entry.Line, key,
                    "block `" + key + "` needs a cell written `column row` (found `" + value + "`)");
                continue;
            }

            if (!cells.TryAdd(key, (cellCol, cellRow)))
            {
                context.Fail("figure-cell", entry.Line, key, "the layout places block `" + key + "` twice");
            }
        }

        return (kind, cells);
    }

    // =========================================================================================
    // geometry
    // =========================================================================================

    static string? Build(
        FigureContext context,
        string prefix,
        List<Block> blocks,
        List<Wire> wires,
        string kind,
        Dictionary<string, (int Col, int Row)> cells,
        FigureCaption caption,
        int primaryLine)
    {
        const double margin = 24;
        double width = string.Equals(kind, "sequence", StringComparison.Ordinal) ? 520 : 880;
        int cols = 1;
        int rows = 1;
        foreach ((int col, int row) in cells.Values)
        {
            cols = Math.Max(cols, col + 1);
            rows = Math.Max(rows, row + 1);
        }

        double inner = width - 2 * margin;
        double hgap = cols > 1 ? 64 : 0;
        double colW = (inner - hgap * (cols - 1)) / cols;
        double vgap = string.Equals(kind, "sequence", StringComparison.Ordinal) ? 46 : 56;

        List<string> titleLines = caption.Title.Length > 0
            ? FigurePaint.Wrap(caption.Title, Math.Max(8, (int)(inner / 7.9)))
            : [];
        List<string> noteLines = caption.Note.Length > 0
            ? FigurePaint.Wrap(caption.Note, Math.Max(8, (int)(inner / 6.3)))
            : [];
        double headerBottom = 14;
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
            headerBottom = noteBase + (noteLines.Count - 1) * 13.5 + 6;
        }

        double top = headerBottom + 8;

        int titleWidth = Math.Max(8, (int)(colW / 7.6));
        int detailWidth = Math.Max(8, (int)(colW / 6.4));
        var wrapped = new Dictionary<string, (List<string> Title, List<string> Detail)>(StringComparer.Ordinal);
        var rowHeight = new double[rows];
        for (int row = 0; row < rows; row++)
        {
            rowHeight[row] = 58;
        }

        foreach (Block block in blocks)
        {
            (int Col, int Row) cell = cells[block.Id];
            List<string> blockTitle = FigurePaint.Wrap(block.Title, titleWidth);
            List<string> blockDetail = block.Detail.Length > 0 ? FigurePaint.Wrap(block.Detail, detailWidth) : [];
            wrapped[block.Id] = (blockTitle, blockDetail);
            double need = 20 + blockTitle.Count * 17 + (blockDetail.Count > 0 ? 4 + blockDetail.Count * 13.5 : 0) + 12;
            rowHeight[cell.Row] = Math.Max(rowHeight[cell.Row], need);
        }

        double[] rowY = new double[rows];
        double cursor = top;
        for (int row = 0; row < rows; row++)
        {
            rowY[row] = cursor;
            cursor += rowHeight[row] + vgap;
        }

        double gridBottom = rowY[rows - 1] + rowHeight[rows - 1];

        double[] gapX = new double[Math.Max(0, cols - 1)];
        for (int col = 0; col < cols - 1; col++)
        {
            gapX[col] = margin + (col + 1) * colW + hgap * col + hgap / 2;
        }

        // the horizontal corridors: one above the grid, one between each pair of rows, one below it
        double gridBottomY = rowY[rows - 1] + rowHeight[rows - 1];
        double[] gapY = new double[rows + 1];
        gapY[0] = top - vgap / 2;
        for (int row = 1; row < rows; row++)
        {
            gapY[row] = rowY[row - 1] + rowHeight[row - 1] + vgap / 2;
        }

        gapY[rows] = gridBottomY + vgap / 2;

        var boxes = new Dictionary<string, FigureBox>(StringComparer.Ordinal);
        foreach (Block block in blocks)
        {
            (int Col, int Row) cell = cells[block.Id];
            boxes[block.Id] = new FigureBox(
                margin + cell.Col * (colW + hgap),
                rowY[cell.Row],
                colW,
                rowHeight[cell.Row]);
        }

        // ---- ports: every edge leaves and enters on the side that faces its other end ----
        var side = new string[wires.Count];
        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            (int Col, int Row) a = cells[wire.From];
            (int Col, int Row) b = cells[wire.To];
            side[index] = wire.From == wire.To
                ? "self"
                : b.Col > a.Col ? "right"
                : b.Col < a.Col ? "left"
                : b.Row > a.Row ? "bottom" : "top";
        }

        // every wire has two terminals: its exit on the source's side and its entry on the target's
        // opposite side. Each terminal is collected per (block, side) so two wires — including a
        // wire entering where another leaves — never land on the same point of a box side.
        var sides = new Dictionary<(string Block, string Side), List<(int Edge, bool Entry)>>();
        void AddSide(string block, string blockSide, int edge, bool entry)
        {
            if (!sides.TryGetValue((block, blockSide), out List<(int Edge, bool Entry)>? list))
            {
                list = [];
                sides[(block, blockSide)] = list;
            }

            list.Add((edge, entry));
        }

        for (int index = 0; index < wires.Count; index++)
        {
            if (side[index] == "self")
            {
                continue;
            }

            AddSide(wires[index].From, side[index], index, false);
            AddSide(wires[index].To, Opposite(side[index]), index, true);
        }

        // the terminals on one side are spread along it, ordered by where the other end sits
        var portFraction = new Dictionary<(int Edge, bool Entry), double>();
        foreach (((string blockId, string blockSide), List<(int Edge, bool Entry)> terminals) in sides)
        {
            if (terminals.Count == 1)
            {
                portFraction[(terminals[0].Edge, terminals[0].Entry)] = 0.5;
                continue;
            }

            static string Far((int Edge, bool Entry) terminal, Wire[] all) =>
                terminal.Entry ? all[terminal.Edge].From : all[terminal.Edge].To;
            var array = wires.ToArray();
            if (blockSide is "left" or "right")
            {
                terminals.Sort((left, right) =>
                {
                    double l = CenterY(boxes[Far(left, array)]);
                    double r = CenterY(boxes[Far(right, array)]);
                    int order = l.CompareTo(r);
                    return order != 0 ? order : left.Edge.CompareTo(right.Edge);
                });
            }
            else
            {
                terminals.Sort((left, right) =>
                {
                    double l = CenterX(boxes[Far(left, array)]);
                    double r = CenterX(boxes[Far(right, array)]);
                    int order = l.CompareTo(r);
                    return order != 0 ? order : left.Edge.CompareTo(right.Edge);
                });
            }

            for (int k = 0; k < terminals.Count; k++)
            {
                portFraction[(terminals[k].Edge, terminals[k].Entry)] = (k + 1.0) / (terminals.Count + 1.0);
            }
        }

        // ---- corridors: a wire runs in the gaps between cells, never through one ----
        var uses = new Dictionary<(char Axis, int Index), List<int>>();
        var routeKeys = new (int X1, int X2, int Y1, int Y2, int Mode)[wires.Count];
        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            (int Col, int Row) a = cells[wire.From];
            (int Col, int Row) b = cells[wire.To];
            if (side[index] == "self")
            {
                routeKeys[index] = (-1, -1, -1, -1, 0);
                continue;
            }

            if (side[index] is "left" or "right")
            {
                int dirX = b.Col > a.Col ? 1 : -1;
                int x1 = dirX > 0 ? a.Col : a.Col - 1;
                int x2 = dirX > 0 ? b.Col - 1 : b.Col;
                int y1 = b.Row > a.Row ? a.Row + 1 : b.Row == a.Row ? a.Row + 1 : a.Row;
                routeKeys[index] = (x1, x2, y1, -1, 1);
                if (x1 != x2)
                {
                    Use(uses, ('y', y1), index);
                }

                Use(uses, ('x', x1), index);
                Use(uses, ('x', x2), index);
            }
            else
            {
                int column = cols > 1 ? (a.Col < cols - 1 ? a.Col : a.Col - 1) : -2;
                int y1 = b.Row > a.Row ? a.Row + 1 : a.Row;
                int y2 = b.Row > a.Row ? b.Row : b.Row + 1;
                routeKeys[index] = (column, -1, y1, y2, 2);
                Use(uses, ('x', column), index);
                if (y1 != y2)
                {
                    Use(uses, ('y', y1), index);
                    Use(uses, ('y', y2), index);
                }
            }
        }

        var lane = new Dictionary<(int Edge, char Axis, int Index), double>();
        foreach (((char axis, int corridor), List<int> indices) in uses)
        {
            for (int k = 0; k < indices.Count; k++)
            {
                lane[(indices[k], axis, corridor)] = (k - (indices.Count - 1) / 2.0) * 3.6;
            }
        }

        double Lane(int edge, char axis, int index) =>
            lane.TryGetValue((edge, axis, index), out double offset) ? offset : 0;

        // ---- the paths ----
        var paths = new List<List<(double X, double Y)>>(wires.Count);
        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            FigureBox a = boxes[wire.From];
            FigureBox b = boxes[wire.To];
            if (side[index] == "self")
            {
                double loopX = Math.Min(a.Right + 16, width - 2);
                double loopY = a.Bottom + 16;
                double fromY = a.Y + a.H * 0.35;
                double toX = a.X + a.W * 0.55;
                paths.Add(Compact([(a.Right, fromY), (loopX, fromY), (loopX, loopY), (toX, loopY), (toX, a.Bottom)]));
                continue;
            }

            double exitFraction = portFraction[(index, false)];
            double entryFraction = portFraction[(index, true)];
            (double X, double Y) p1;
            (double X, double Y) p2;
            switch (side[index])
            {
                case "right":
                    p1 = (a.Right, a.Y + a.H * exitFraction);
                    p2 = (b.X, b.Y + b.H * entryFraction);
                    break;
                case "left":
                    p1 = (a.X, a.Y + a.H * exitFraction);
                    p2 = (b.Right, b.Y + b.H * entryFraction);
                    break;
                case "bottom":
                    p1 = (a.X + a.W * exitFraction, a.Bottom);
                    p2 = (b.X + b.W * entryFraction, b.Y);
                    break;
                default:
                    p1 = (a.X + a.W * exitFraction, a.Y);
                    p2 = (b.X + b.W * entryFraction, b.Bottom);
                    break;
            }

            (int x1, int x2, int y1, int y2, int mode) = routeKeys[index];
            if (mode == 1)
            {
                double cx1 = gapX[x1] + Lane(index, 'x', x1);
                double cx2 = gapX[x2] + Lane(index, 'x', x2);
                if (x1 == x2)
                {
                    paths.Add(Compact([p1, (cx1, p1.Y), (cx1, p2.Y), p2]));
                }
                else
                {
                    double cy = gapY[y1] + Lane(index, 'y', y1);
                    paths.Add(Compact([p1, (cx1, p1.Y), (cx1, cy), (cx2, cy), (cx2, p2.Y), p2]));
                }
            }
            else
            {
                double cx = (x1 >= 0 ? gapX[x1] : margin / 2) + Lane(index, 'x', x1);
                double cy1 = gapY[y1] + Lane(index, 'y', y1);
                double cy2 = gapY[y2] + Lane(index, 'y', y2);
                paths.Add(Compact([p1, (p1.X, cy1), (cx, cy1), (cx, cy2), (p2.X, cy2), p2]));
            }
        }

        // ---- the labels: free of blocks and of each other, or the figure is refused ----
        bool anyLoop = wires.Any(wire => side[wire.Index] == "self");
        double labelBottomLimit = gridBottom + vgap / 2 + 12;
        var placed = new List<(FigureBox Box, string Text, string Colour, int Line)>();
        var labelProblems = new List<(int Line, string Text)>();
        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            if (wire.Label.Length == 0)
            {
                continue;
            }

            string colour = FigurePaint.TryGroup(wire.Group, out string groupColour) ? groupColour : FigurePaint.Ink;
            List<(double X, double Y)> points = paths[index];
            var candidates = new List<(double FX, double FY, double TX, double TY, double Length)>();
            for (int step = 1; step < points.Count; step++)
            {
                (double X, double Y) from = points[step - 1];
                (double X, double Y) to = points[step];
                double length = Math.Abs(to.X - from.X) + Math.Abs(to.Y - from.Y);
                candidates.Add((from.X, from.Y, to.X, to.Y, length));
            }

            candidates.Sort((left, right) =>
            {
                int order = right.Length.CompareTo(left.Length);
                return order != 0 ? order : left.FY.CompareTo(right.FY);
            });

            List<string> lines = FigurePaint.Wrap(wire.Label, 17);
            double boxW = lines.Max(line => line.Length) * 5.9 + 10;
            double boxH = lines.Count * 12.5 + 2;
            bool done = false;
            foreach ((double fromX, double fromY, double toX, double toY, double _) in candidates)
            {
                // along the segment, then nudged off the wire: a parallel label finds its own row
                double[] fractions = [0.5, 0.35, 0.65, 0.2, 0.8];
                (double X, double Y)[] nudges =
                [
                    (0, 0),
                    (0, -(boxH + 2)),
                    (0, boxH + 2),
                    (0, -2 * (boxH + 2)),
                    (0, 2 * (boxH + 2)),
                    (-(boxW * 0.35), 0),
                    (boxW * 0.35, 0)
                ];
                foreach (double fraction in fractions)
                {
                    double midX = fromX + (toX - fromX) * fraction;
                    double midY = fromY + (toY - fromY) * fraction;
                    foreach ((double nudgeX, double nudgeY) in nudges)
                    {
                        double left = Math.Clamp(midX + nudgeX - boxW / 2, 3, Math.Max(3, width - boxW - 3));
                        double topY = Math.Clamp(midY + nudgeY - boxH / 2 - 1, 3, Math.Max(3, labelBottomLimit - boxH - 3));
                        var candidate = new FigureBox(left, topY, boxW, boxH);
                        bool hits = boxes.Values.Any(box => FigurePaint.Hit(candidate, box, -2))
                                    || placed.Any(other => FigurePaint.Hit(candidate, other.Box, -1));
                        if (hits)
                        {
                            continue;
                        }

                        placed.Add((candidate, wire.Label, colour, wire.Line));
                        done = true;
                        break;
                    }

                    if (done)
                    {
                        break;
                    }
                }

                if (done)
                {
                    break;
                }
            }

            if (!done)
            {
                labelProblems.Add((wire.Line, "the label `" + wire.Label + "` of wire " + wire.From + "->" + wire.To +
                                               " has no free place in the drawing"));
            }
        }

        // ---- the audit ----
        var problems = new List<(int Line, string Text)>(labelProblems);
        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            List<(double X, double Y)> points = paths[index];
            foreach ((double X, double Y) point in points)
            {
                if (point.X < -0.5 || point.Y < -0.5 || point.X > width + 0.5 || point.Y > gridBottom + 40)
                {
                    problems.Add((wire.Line, "wire " + wire.From + "->" + wire.To + " falls outside the frame"));
                    break;
                }
            }

            for (int step = 1; step < points.Count; step++)
            {
                (double X, double Y) from = points[step - 1];
                (double X, double Y) to = points[step];
                foreach ((string id, FigureBox box) in boxes)
                {
                    if (id == wire.From || id == wire.To)
                    {
                        continue;
                    }

                    if (FigurePaint.SegmentHits(from.X, from.Y, to.X, to.Y, box, 1))
                    {
                        problems.Add((wire.Line, "wire " + wire.From + "->" + wire.To + " crosses block `" + id + "`"));
                    }
                }
            }
        }

        foreach ((FigureBox box, string text, string _, int labelLine) in placed)
        {
            if (box.X < 0 || box.Y < 0 || box.Right > width || box.Bottom > labelBottomLimit)
            {
                problems.Add((labelLine, "the label `" + text + "` falls outside the frame"));
            }
        }

        // ---- the legend: the groups the wires use, in the catalogue's order ----
        var usedGroups = FigurePaint.Groups.Where(group => wires.Any(wire => wire.Group == group.Name)).ToList();
        double legendTop = Math.Max(labelBottomLimit + 8, gridBottom + (anyLoop ? 50 : 14));
        double entryWidth = 210;
        int perRow = Math.Max(1, (int)(inner / entryWidth));
        int legendRows = usedGroups.Count == 0 ? 0 : (usedGroups.Count + perRow - 1) / perRow;
        double legendHeight = legendRows == 0 ? 0 : 14 + legendRows * 18;
        var legendBox = new FigureBox(margin, legendTop, inner, legendHeight);
        if (legendRows > 0)
        {
            foreach (FigureBox box in boxes.Values)
            {
                if (FigurePaint.Hit(legendBox, box, -1))
                {
                    problems.Add((primaryLine, "the legend overlaps a block"));
                }
            }
        }

        if (problems.Count > 0)
        {
            foreach ((int line, string problem) in problems)
            {
                context.Fail("figure-geometry", line, "blocks", problem + " (" + blocks.Count.ToString(CultureInfo.InvariantCulture) +
                    " blocks, " + wires.Count.ToString(CultureInfo.InvariantCulture) + " wires, layout " + kind + ")");
            }

            return null;
        }

        double height = legendRows > 0 ? legendTop + legendHeight + 14 : labelBottomLimit + 8;
        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(FigurePaint.N(width))
            .Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" viewBox=\"0 0 ").Append(FigurePaint.N(width)).Append(' ').Append(FigurePaint.N(height))
            .Append("\" role=\"img\" style=\"max-width:100%;height:auto\" font-family=\"").Append(FigurePaint.Font).Append("\">\n");
        svg.Append("<rect width=\"").Append(FigurePaint.N(width)).Append("\" height=\"").Append(FigurePaint.N(height))
            .Append("\" fill=\"").Append(FigurePaint.Paper).Append("\"/>\n");
        foreach ((string name, string colour, string _) in usedGroups)
        {
            svg.Append("<marker id=\"").Append(prefix).Append("-a-").Append(name)
                .Append("\" viewBox=\"0 0 10 10\" refX=\"9\" refY=\"5\" markerWidth=\"7\" markerHeight=\"7\" orient=\"auto-start-reverse\">")
                .Append("<path d=\"M0,0 L10,5 L0,10 z\" fill=\"").Append(colour).Append("\"/></marker>\n");
        }

        for (int index = 0; index < wires.Count; index++)
        {
            Wire wire = wires[index];
            FigurePaint.TryGroup(wire.Group, out string colour);
            var path = new StringBuilder();
            for (int step = 0; step < paths[index].Count; step++)
            {
                (double X, double Y) point = paths[index][step];
                path.Append(step == 0 ? 'M' : 'L').Append(FigurePaint.N(point.X)).Append(',').Append(FigurePaint.N(point.Y)).Append(' ');
            }

            svg.Append("<path d=\"").Append(path.ToString().TrimEnd()).Append("\" fill=\"none\" stroke=\"").Append(colour)
                .Append("\" stroke-width=\"1.8\" marker-end=\"url(#").Append(prefix).Append("-a-").Append(wire.Group)
                .Append(")\" stroke-linejoin=\"round\"/>\n");
        }

        foreach (Block block in blocks)
        {
            FigureBox box = boxes[block.Id];
            (List<string> blockTitle, List<string> blockDetail) = wrapped[block.Id];
            svg.Append("<rect x=\"").Append(FigurePaint.N(box.X)).Append("\" y=\"").Append(FigurePaint.N(box.Y))
                .Append("\" width=\"").Append(FigurePaint.N(box.W)).Append("\" height=\"").Append(FigurePaint.N(box.H))
                .Append("\" rx=\"7\" fill=\"").Append(FigurePaint.BoxFill).Append("\" stroke=\"").Append(FigurePaint.BoxStroke)
                .Append("\" stroke-width=\"1.4\"/>\n");
            for (int k = 0; k < blockTitle.Count; k++)
            {
                svg.Append("<text x=\"").Append(FigurePaint.N(box.X + 10)).Append("\" y=\"").Append(FigurePaint.N(box.Y + 22 + k * 17))
                    .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"13.5\" font-weight=\"600\">")
                    .Append(FigurePaint.Esc(blockTitle[k])).Append("</text>\n");
            }

            double detailBase = box.Y + 22 + blockTitle.Count * 17 + 2;
            for (int k = 0; k < blockDetail.Count; k++)
            {
                svg.Append("<text x=\"").Append(FigurePaint.N(box.X + 10)).Append("\" y=\"").Append(FigurePaint.N(detailBase + k * 13.5))
                    .Append("\" fill=\"#404040\" font-size=\"10.4\">").Append(FigurePaint.Esc(blockDetail[k])).Append("</text>\n");
            }
        }

        foreach ((FigureBox box, string text, string colour, int _) in placed)
        {
            List<string> lines = FigurePaint.Wrap(text, 17);
            svg.Append("<rect x=\"").Append(FigurePaint.N(box.X)).Append("\" y=\"").Append(FigurePaint.N(box.Y))
                .Append("\" width=\"").Append(FigurePaint.N(box.W)).Append("\" height=\"").Append(FigurePaint.N(box.H))
                .Append("\" fill=\"").Append(FigurePaint.Paper).Append("\" stroke=\"none\"/>\n");
            for (int k = 0; k < lines.Count; k++)
            {
                svg.Append("<text x=\"").Append(FigurePaint.N(box.X + box.W / 2)).Append("\" y=\"").Append(FigurePaint.N(box.Y + 11 + k * 12.5))
                    .Append("\" fill=\"").Append(colour).Append("\" font-size=\"10.4\" text-anchor=\"middle\">")
                    .Append(FigurePaint.Esc(lines[k])).Append("</text>\n");
            }
        }

        if (legendRows > 0)
        {
            svg.Append("<rect x=\"").Append(FigurePaint.N(legendBox.X)).Append("\" y=\"").Append(FigurePaint.N(legendBox.Y))
                .Append("\" width=\"").Append(FigurePaint.N(legendBox.W)).Append("\" height=\"").Append(FigurePaint.N(legendBox.H))
                .Append("\" rx=\"7\" fill=\"#fbfbfc\" stroke=\"#d0d0d0\" stroke-width=\"1\"/>\n");
            for (int k = 0; k < usedGroups.Count; k++)
            {
                int row = k / perRow;
                int column = k % perRow;
                double x = legendBox.X + 12 + column * entryWidth;
                double y = legendBox.Y + 24 + row * 18;
                svg.Append("<line x1=\"").Append(FigurePaint.N(x)).Append("\" y1=\"").Append(FigurePaint.N(y - 3.5))
                    .Append("\" x2=\"").Append(FigurePaint.N(x + 22)).Append("\" y2=\"").Append(FigurePaint.N(y - 3.5))
                    .Append("\" stroke=\"").Append(usedGroups[k].Colour).Append("\" stroke-width=\"2\"/>\n");
                svg.Append("<text x=\"").Append(FigurePaint.N(x + 28)).Append("\" y=\"").Append(FigurePaint.N(y + 1))
                    .Append("\" fill=\"#303030\" font-size=\"10.2\">").Append(FigurePaint.Esc(usedGroups[k].Legend)).Append("</text>\n");
            }
        }

        for (int k = 0; k < titleLines.Count; k++)
        {
            svg.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(titleBase + k * 20))
                .Append("\" fill=\"").Append(FigurePaint.Ink).Append("\" font-size=\"15\" font-weight=\"600\">")
                .Append(FigurePaint.Esc(titleLines[k])).Append("</text>\n");
        }

        for (int k = 0; k < noteLines.Count; k++)
        {
            svg.Append("<text x=\"").Append(FigurePaint.N(margin)).Append("\" y=\"").Append(FigurePaint.N(noteBase + k * 13.5))
                .Append("\" fill=\"").Append(FigurePaint.Muted).Append("\" font-size=\"11.5\">")
                .Append(FigurePaint.Esc(noteLines[k])).Append("</text>\n");
        }

        svg.Append("</svg>\n");
        return GuideFigureKit.Card(svg.ToString());
    }

    static void Use(Dictionary<(char Axis, int Index), List<int>> uses, (char Axis, int Index) key, int edge)
    {
        if (!uses.TryGetValue(key, out List<int>? list))
        {
            list = [];
            uses[key] = list;
        }

        list.Add(edge);
    }

    static string Opposite(string side) => side switch
    {
        "right" => "left",
        "left" => "right",
        "bottom" => "top",
        _ => "bottom"
    };

    static double CenterX(FigureBox box) => box.X + box.W / 2;

    static double CenterY(FigureBox box) => box.Y + box.H / 2;

    /// <summary>Drop repeated points and the points a straight run passes through.</summary>
    static List<(double X, double Y)> Compact(List<(double X, double Y)> points)
    {
        var result = new List<(double X, double Y)>();
        foreach ((double X, double Y) point in points)
        {
            if (result.Count > 0 &&
                Math.Abs(result[^1].X - point.X) < 0.01 && Math.Abs(result[^1].Y - point.Y) < 0.01)
            {
                continue;
            }

            result.Add(point);
        }

        for (int index = result.Count - 2; index >= 1; index--)
        {
            (double X, double Y) a = result[index - 1];
            (double X, double Y) b = result[index];
            (double X, double Y) c = result[index + 1];
            bool horizontal = Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(b.Y - c.Y) < 0.01;
            bool vertical = Math.Abs(a.X - b.X) < 0.01 && Math.Abs(b.X - c.X) < 0.01;
            if (horizontal || vertical)
            {
                result.RemoveAt(index);
            }
        }

        return result;
    }
}
