using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One rendered level's summary: its three files' names, the PNG's size and hash, the counts.</summary>
public sealed record LevelMapReport(
    int Level,
    string Png,
    int Bytes,
    int Width,
    int Height,
    int Screens,
    int Markers,
    int Connectors,
    string Sha256);

/// <summary>The <c>guide maps</c> report: one row per rendered level and the files written.</summary>
public sealed class GuideMapsReport
{
    public GuideMapsReport(IReadOnlyList<LevelMapReport> reports)
    {
        Reports = reports;
    }

    public IReadOnlyList<LevelMapReport> Reports { get; }

    /// <summary>The levels rendered (the epilogue record with <c>screens: null</c> is skipped).</summary>
    public int Levels => Reports.Count;

    /// <summary>Files written: a PNG, an SVG and a layout JSON per rendered level.</summary>
    public int Files => Reports.Count * 3;
}

/// <summary>
/// <c>guide maps &lt;levels.json&gt; --images &lt;dir&gt; --out &lt;dir&gt;</c> (#564, the stitched level
/// maps): reads a level-scenes JSON (<c>the-st/&lt;game&gt;/levels/&lt;version&gt;</c>: <c>screens</c>,
/// <c>exits</c>, <c>level_defs</c>) and one screen image per screen (<c>map_NN.png</c>, 8-bit RGB,
/// 256 × <c>height_px</c>), places each level's screens by the stitch rule — an edge A→B on
/// its <c>side</c> at row <c>x</c> with <c>entry_x</c> puts B at <c>x(A) ± 256</c> px and
/// <c>y(B) = y(A) + (x − entry_x) × 8</c> px — by a breadth-first walk from <c>first_screen</c>, and
/// writes per rendered level a stitched PNG (the screen images, a 1-px rectangle outline and a
/// 7 × 7 marker glyph per exit and entry point), a self-contained SVG (the PNG as a data URI
/// beneath the vector labels and connectors) and a layout JSON for the interactive viewer and the
/// overlays. Nothing here is a game constant: the counts, colours and labels all come from the
/// JSON's fields and this file's three named colours.
/// </summary>
public static class LevelMaps
{
    /// <summary>The width of one screen column in pixels — the horizontal step of the stitch rule.</summary>
    public const int ScreenWidth = 256;

    /// <summary>One exit row's height in pixels — the vertical unit of the stitch rule.</summary>
    public const int RowPixels = 8;

    /// <summary>The 1-px rectangle outline's colour (magenta), standing off both tilesets — named in <c>Analysis/Guide/README.md</c>.</summary>
    public static readonly (byte R, byte G, byte B) LineColour = (0xFF, 0x00, 0xFF);

    /// <summary>An exit or entry marker glyph's colour (cyan).</summary>
    public static readonly (byte R, byte G, byte B) MarkerColour = (0x00, 0xFF, 0xFF);

    /// <summary>A connector line and label's colour in the SVG (yellow).</summary>
    public static readonly (byte R, byte G, byte B) ConnectorColour = (0xFF, 0xFF, 0x00);

    /// <summary>A marker glyph's side in pixels: 7 × 7, anchored inward from the screen's edge.</summary>
    public const int MarkerSize = 7;

    sealed class ScreenRecord
    {
        public required int Index;
        public required int Rows;
        public required int HeightPx;
        public required string Tileset;
    }

    sealed class ExitRecord
    {
        public required int Screen;
        public required string Side;
        public required int Row;
        public required int EntryX;
        public required bool IsEnd;
        public required int Next;
    }

    sealed class LevelRecord
    {
        public required int Level;
        public required int FirstScreen;
        public required int Screens;
    }

    sealed class MarkerRecord
    {
        public required int Screen;
        public required string Kind;
        public required string Side;
        public required int Row;
        public required int X;
        public required int Y;
        public required bool NextIsEnd;
        public required int Next;
        public required int EntryX;
        public required int ScreenY;
        public required int ScreenHeight;
    }

    sealed class ConnectorRecord
    {
        public required int FromScreen;
        public required string Side;
        public required int Row;
        public required int ToScreen;
        public required int EntryX;
        public required string Kind;
        public required (int X, int Y) From;
        public required (int X, int Y) To;
        public string Label => $"{Side}, {Row.ToString(CultureInfo.InvariantCulture)} → {ToScreen.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Render every level with screens: read the JSON and the screen images, place, compose and
    /// write <c>level_&lt;N&gt;.png</c>, <c>.svg</c> and <c>.json</c> into <paramref name="outDirectory"/>.
    /// Refuses by name on any malformed input (see the thrown message).
    /// </summary>
    public static GuideMapsReport Build(string levelsFile, string imagesDirectory, string outDirectory)
    {
        if (!File.Exists(levelsFile))
        {
            throw new FileNotFoundException($"levels file not found: {Path.GetFileName(levelsFile)}");
        }

        if (!Directory.Exists(imagesDirectory))
        {
            throw new DirectoryNotFoundException($"images directory not found: {DirectoryName(imagesDirectory)}");
        }

        if (!Directory.Exists(outDirectory))
        {
            throw new DirectoryNotFoundException($"output directory not found: {DirectoryName(outDirectory)}");
        }

        byte[] levelsBytes = File.ReadAllBytes(levelsFile);
        string levelsSha256 = Sha256(levelsBytes);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(levelsBytes);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"levels JSON is not valid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("levels JSON is not an object");
            }

            string sourceSchema = StringProp(root, "schema", "levels JSON");
            string layoutSchema = LayoutSchemaFor(sourceSchema);
            JsonElement screensElement = Key(root, "screens");
            JsonElement exitsElement = Key(root, "exits");
            JsonElement levelsElement = Key(root, "level_defs");
            if (screensElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("levels JSON: 'screens' is not an array");
            }

            if (exitsElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("levels JSON: 'exits' is not an array");
            }

            if (levelsElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("levels JSON: 'level_defs' is not an array");
            }

            var screens = new Dictionary<int, ScreenRecord>();
            foreach (JsonElement element in screensElement.EnumerateArray())
            {
                string where = "levels JSON screen";
                int index = IntProp(element, "index", where);
                where = $"levels JSON screen {index.ToString(CultureInfo.InvariantCulture)}";
                var record = new ScreenRecord
                {
                    Index = index,
                    Rows = IntProp(element, "rows", where),
                    HeightPx = IntProp(element, "height_px", where),
                    Tileset = StringProp(element, "tileset", where)
                };
                if (record.HeightPx <= 0)
                {
                    throw new InvalidDataException($"{where} has height_px {record.HeightPx}");
                }

                screens[index] = record;
            }

            var exits = new List<ExitRecord>();
            int exitNumber = 0;
            foreach (JsonElement element in exitsElement.EnumerateArray())
            {
                string where = $"levels JSON exit {exitNumber.ToString(CultureInfo.InvariantCulture)}";
                var record = new ExitRecord
                {
                    Screen = IntProp(element, "screen", where),
                    Side = StringProp(element, "side", where),
                    Row = IntProp(element, "x", where),
                    EntryX = IntProp(element, "entry_x", where),
                    IsEnd = false,
                    Next = 0
                };
                if (record.Side != "left" && record.Side != "right")
                {
                    throw new InvalidDataException($"{where} has side '{record.Side}'; expected left or right");
                }

                if (!element.TryGetProperty("next", out JsonElement next))
                {
                    throw new InvalidDataException($"{where} has no 'next' key");
                }

                if (next.ValueKind == JsonValueKind.Number && next.TryGetInt32(out int nextScreen))
                {
                    record.Next = nextScreen;
                }
                else if (next.ValueKind == JsonValueKind.String && next.GetString() == "end")
                {
                    record.IsEnd = true;
                }
                else
                {
                    throw new InvalidDataException($"{where} has next '{next.GetRawText()}'; expected a screen index or \"end\"");
                }

                exits.Add(record);
                exitNumber++;
            }

            var levels = new List<LevelRecord>();
            foreach (JsonElement element in levelsElement.EnumerateArray())
            {
                string where = "levels JSON level_def";
                int level = IntProp(element, "level", where);
                where = $"levels JSON level_def {level.ToString(CultureInfo.InvariantCulture)}";
                if (!element.TryGetProperty("screens", out JsonElement count))
                {
                    throw new InvalidDataException($"{where} has no 'screens' key");
                }

                if (count.ValueKind == JsonValueKind.Null)
                {
                    // the epilogue record: screens null, not a rendered level
                    continue;
                }

                if (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out int screenCount))
                {
                    throw new InvalidDataException($"{where} has a 'screens' value that is neither a count nor null");
                }

                levels.Add(new LevelRecord
                {
                    Level = level,
                    FirstScreen = IntProp(element, "first_screen", where),
                    Screens = screenCount
                });
            }

            // every level is placed and composed before any file is written: a refusal leaves no half-written set
            var reports = new List<LevelMapReport>();
            var outputs = new List<(string Name, byte[] Bytes)>();
            foreach (LevelRecord level in levels)
            {
                (LevelMapReport report, List<(string Name, byte[] Bytes)> files) =
                    RenderLevel(level, levelsSha256, layoutSchema, screens, exits, imagesDirectory);
                reports.Add(report);
                outputs.AddRange(files);
            }

            foreach ((string name, byte[] bytes) in outputs)
            {
                File.WriteAllBytes(Path.Combine(outDirectory, name), bytes);
            }

            return new GuideMapsReport(reports);
        }
    }

    static (LevelMapReport Report, List<(string Name, byte[] Bytes)> Files) RenderLevel(
        LevelRecord level,
        string levelsSha256,
        string layoutSchema,
        Dictionary<int, ScreenRecord> screens,
        List<ExitRecord> exits,
        string imagesDirectory)
    {
        string levelName = $"level {level.Level.ToString(CultureInfo.InvariantCulture)}";
        if (level.Screens <= 0)
        {
            throw new InvalidDataException($"{levelName} has screens {level.Screens}; a rendered level needs at least one");
        }

        int first = level.FirstScreen;
        int last = first + level.Screens - 1;
        if (first < 0 || !screens.ContainsKey(first) || !screens.ContainsKey(last))
        {
            throw new InvalidDataException($"{levelName}: screens {first.ToString(CultureInfo.InvariantCulture)}..{last.ToString(CultureInfo.InvariantCulture)} are not all in the scene's screens");
        }

        for (int index = first; index <= last; index++)
        {
            if (!screens.ContainsKey(index))
            {
                throw new InvalidDataException($"{levelName}: screen {index.ToString(CultureInfo.InvariantCulture)} is not in the scene's screens");
            }
        }

        // the level's exit rows, in the JSON's own order, and the edges that stay inside the level
        var levelExits = new List<ExitRecord>();
        var adjacency = new Dictionary<int, List<ExitRecord>>();
        foreach (ExitRecord exit in exits)
        {
            if (exit.Screen < first || exit.Screen > last)
            {
                continue;
            }

            if (!exit.IsEnd && (exit.Next < first || exit.Next > last))
            {
                throw new InvalidDataException(
                    $"{levelName}: exit at screen {exit.Screen.ToString(CultureInfo.InvariantCulture)} side {exit.Side}, row {exit.Row.ToString(CultureInfo.InvariantCulture)} leads to screen {exit.Next.ToString(CultureInfo.InvariantCulture)}, outside the level's screens {first.ToString(CultureInfo.InvariantCulture)}..{last.ToString(CultureInfo.InvariantCulture)}");
            }

            levelExits.Add(exit);
            if (!exit.IsEnd)
            {
                if (!adjacency.TryGetValue(exit.Screen, out List<ExitRecord>? outgoing))
                {
                    outgoing = [];
                    adjacency[exit.Screen] = outgoing;
                }

                outgoing.Add(exit);
            }
        }

        // the screen images: 8-bit RGB, 256 × height_px
        var images = new Dictionary<int, RgbImage>();
        for (int index = first; index <= last; index++)
        {
            ScreenRecord screen = screens[index];
            string fileName = $"map_{index.ToString("D2", CultureInfo.InvariantCulture)}.png";
            string path = Path.Combine(imagesDirectory, fileName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"{levelName}: screen image '{fileName}' is missing from the images directory");
            }

            RgbImage image;
            try
            {
                image = RgbImage.Read(File.ReadAllBytes(path));
            }
            catch (InvalidDataException exception)
            {
                throw new InvalidDataException($"{levelName}: screen image '{fileName}': {exception.Message}", exception);
            }

            if (image.Width != ScreenWidth || image.Height != screen.HeightPx)
            {
                throw new InvalidDataException(
                    $"{levelName}: screen image '{fileName}' is {image.Width.ToString(CultureInfo.InvariantCulture)} × {image.Height.ToString(CultureInfo.InvariantCulture)}; screen {index.ToString(CultureInfo.InvariantCulture)} needs {ScreenWidth.ToString(CultureInfo.InvariantCulture)} × {screen.HeightPx.ToString(CultureInfo.InvariantCulture)}");
            }

            images[index] = image;
        }

        // the stitch rule: breadth-first placement from first_screen; a back or self edge that
        // implies another position is a conflict and becomes a connector, never moving a screen
        var position = new Dictionary<int, (int X, int Y)> { [first] = (0, 0) };
        var queue = new Queue<int>();
        queue.Enqueue(first);
        var connectors = new List<ConnectorRecord>();
        while (queue.Count > 0)
        {
            int from = queue.Dequeue();
            (int fromX, int fromY) = position[from];
            if (!adjacency.TryGetValue(from, out List<ExitRecord>? outgoing))
            {
                continue;
            }

            foreach (ExitRecord exit in outgoing)
            {
                int to = exit.Next;
                int impliedX = fromX + (exit.Side == "right" ? ScreenWidth : -ScreenWidth);
                int impliedY = fromY + ((exit.Row - exit.EntryX) * RowPixels);
                if (!position.TryGetValue(to, out (int X, int Y) existing))
                {
                    position[to] = (impliedX, impliedY);
                    queue.Enqueue(to);
                }
                else if (existing.X != impliedX || existing.Y != impliedY)
                {
                    connectors.Add(new ConnectorRecord
                    {
                        FromScreen = from,
                        Side = exit.Side,
                        Row = exit.Row,
                        ToScreen = to,
                        EntryX = exit.EntryX,
                        Kind = to == from ? "self" : "back",
                        From = (0, 0),
                        To = (0, 0)
                    });
                }
            }
        }

        for (int index = first; index <= last; index++)
        {
            if (!position.ContainsKey(index))
            {
                throw new InvalidDataException(
                    $"{levelName}: screen {index.ToString(CultureInfo.InvariantCulture)} does not place — the exits from screen {first.ToString(CultureInfo.InvariantCulture)} do not reach it");
            }
        }

        // normalise: the canvas starts at (0, 0)
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        for (int index = first; index <= last; index++)
        {
            (int x, int y) = position[index];
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x + ScreenWidth);
            maxY = Math.Max(maxY, y + screens[index].HeightPx);
        }

        int width = maxX - minX;
        int height = maxY - minY;
        var placed = new Dictionary<int, (int X, int Y)>();
        for (int index = first; index <= last; index++)
        {
            placed[index] = (position[index].X - minX, position[index].Y - minY);
        }

        // markers: every exit row, then (when it leads to a screen of the level) the entry it implies
        var markers = new List<MarkerRecord>();
        foreach (ExitRecord exit in levelExits)
        {
            (int fromX, int fromY) = placed[exit.Screen];
            ScreenRecord fromScreen = screens[exit.Screen];
            markers.Add(new MarkerRecord
            {
                Screen = exit.Screen,
                Kind = "exit",
                Side = exit.Side,
                Row = exit.Row,
                X = exit.Side == "left" ? fromX : fromX + ScreenWidth - 1,
                Y = fromY + (exit.Row * RowPixels),
                NextIsEnd = exit.IsEnd,
                Next = exit.Next,
                EntryX = exit.EntryX,
                ScreenY = fromY,
                ScreenHeight = fromScreen.HeightPx
            });

            if (!exit.IsEnd)
            {
                (int toX, int toY) = placed[exit.Next];
                ScreenRecord toScreen = screens[exit.Next];
                string entrySide = exit.Side == "right" ? "left" : "right";
                markers.Add(new MarkerRecord
                {
                    Screen = exit.Next,
                    Kind = "entry",
                    Side = entrySide,
                    Row = exit.EntryX,
                    X = entrySide == "left" ? toX : toX + ScreenWidth - 1,
                    Y = toY + (exit.EntryX * RowPixels),
                    NextIsEnd = false,
                    Next = exit.Screen,
                    EntryX = exit.EntryX,
                    ScreenY = toY,
                    ScreenHeight = toScreen.HeightPx
                });
            }
        }

        // the connectors' end points, in normalised pixels
        var placedConnectors = new List<ConnectorRecord>();
        foreach (ConnectorRecord connector in connectors)
        {
            (int fromX, int fromY) = placed[connector.FromScreen];
            (int toX, int toY) = placed[connector.ToScreen];
            string entrySide = connector.Side == "right" ? "left" : "right";
            placedConnectors.Add(new ConnectorRecord
            {
                FromScreen = connector.FromScreen,
                Side = connector.Side,
                Row = connector.Row,
                ToScreen = connector.ToScreen,
                EntryX = connector.EntryX,
                Kind = connector.Kind,
                From = (connector.Side == "left" ? fromX : fromX + ScreenWidth - 1, fromY + (connector.Row * RowPixels)),
                To = (entrySide == "left" ? toX : toX + ScreenWidth - 1, toY + (connector.EntryX * RowPixels))
            });
        }

        // the PNG: the screen images, a 1-px outline per screen rect, the marker glyphs over them
        var canvas = new RgbImage(width, height, new byte[width * height * RgbImage.Channels]);
        for (int index = first; index <= last; index++)
        {
            (int x, int y) = placed[index];
            canvas.Blit(images[index], x, y);
        }

        for (int index = first; index <= last; index++)
        {
            (int x, int y) = placed[index];
            canvas.Stroke(x, y, ScreenWidth, screens[index].HeightPx, LineColour.R, LineColour.G, LineColour.B);
        }

        foreach (MarkerRecord marker in markers)
        {
            int left = marker.Side == "left" ? marker.X : marker.X - (MarkerSize - 1);
            int top = marker.Y - (MarkerSize / 2);
            int lowest = marker.ScreenY + Math.Max(0, marker.ScreenHeight - MarkerSize);
            top = Math.Clamp(top, marker.ScreenY, Math.Max(marker.ScreenY, lowest));
            canvas.Fill(left, top, MarkerSize, MarkerSize, MarkerColour.R, MarkerColour.G, MarkerColour.B);
        }

        byte[] png = canvas.ToPng();

        string pngName = $"level_{level.Level.ToString(CultureInfo.InvariantCulture)}.png";
        string svgName = $"level_{level.Level.ToString(CultureInfo.InvariantCulture)}.svg";
        string jsonName = $"level_{level.Level.ToString(CultureInfo.InvariantCulture)}.json";

        string layout = LayoutJson(layoutSchema, levelsSha256, level, first, last, width, height, placed, screens, markers, placedConnectors);
        string svg = Svg(level.Level, width, height, png, placed, screens, first, last, placedConnectors);

        var files = new List<(string Name, byte[] Bytes)>
        {
            (pngName, png),
            (svgName, new UTF8Encoding(false).GetBytes(svg.Replace("\r\n", "\n"))),
            (jsonName, new UTF8Encoding(false).GetBytes(layout))
        };

        var report = new LevelMapReport(
            level.Level,
            pngName,
            png.Length,
            width,
            height,
            last - first + 1,
            markers.Count,
            placedConnectors.Count,
            Sha256(png));
        return (report, files);
    }

    static string LayoutJson(
        string layoutSchema,
        string levelsSha256,
        LevelRecord level,
        int first,
        int last,
        int width,
        int height,
        Dictionary<int, (int X, int Y)> placed,
        Dictionary<int, ScreenRecord> screens,
        List<MarkerRecord> markers,
        List<ConnectorRecord> connectors)
    {
        var json = new JsonOut();
        json.BeginObject();
        json.Prop("schema", layoutSchema);
        json.BeginObject("source");
        json.Prop("levels", levelsSha256)
            .Prop("level", level.Level)
            .Prop("first_screen", first)
            .Prop("screens", level.Screens);
        json.EndObject();
        json.BeginObject("bounds");
        json.Prop("width", width).Prop("height", height);
        json.EndObject();
        json.BeginArray("screens");
        for (int index = first; index <= last; index++)
        {
            (int x, int y) = placed[index];
            json.BeginObject();
            json.Prop("index", index)
                .Prop("x", x)
                .Prop("y", y)
                .Prop("width", ScreenWidth)
                .Prop("height", screens[index].HeightPx)
                .Prop("tileset", screens[index].Tileset);
            json.EndObject();
        }

        json.EndArray();
        json.BeginArray("markers");
        foreach (MarkerRecord marker in markers)
        {
            json.BeginObject();
            json.Prop("screen", marker.Screen)
                .Prop("kind", marker.Kind)
                .Prop("side", marker.Side)
                .Prop("row", marker.Row)
                .Prop("x", marker.X)
                .Prop("y", marker.Y);
            if (marker.NextIsEnd)
            {
                json.Prop("next", "end");
            }
            else
            {
                json.Prop("next", marker.Next);
            }

            json.Prop("entry_x", marker.EntryX);
            json.EndObject();
        }

        json.EndArray();
        json.BeginArray("connectors");
        foreach (ConnectorRecord connector in connectors)
        {
            json.BeginObject();
            json.Prop("from_screen", connector.FromScreen)
                .Prop("side", connector.Side)
                .Prop("row", connector.Row)
                .Prop("to_screen", connector.ToScreen)
                .Prop("entry_x", connector.EntryX)
                .Prop("kind", connector.Kind)
                .Prop("label", connector.Label);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return Indent(json.ToString());
    }

    static string Indent(string compact)
    {
        using JsonDocument document = JsonDocument.Parse(compact);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            document.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    static string Svg(
        int level,
        int width,
        int height,
        byte[] png,
        Dictionary<int, (int X, int Y)> placed,
        Dictionary<int, ScreenRecord> screens,
        int first,
        int last,
        List<ConnectorRecord> connectors)
    {
        var ci = CultureInfo.InvariantCulture;
        var svg = new StringBuilder();
        svg.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        svg.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width.ToString(ci)}\" height=\"{height.ToString(ci)}\" viewBox=\"0 0 {width.ToString(ci)} {height.ToString(ci)}\">\n");
        svg.Append($"<image x=\"0\" y=\"0\" width=\"{width.ToString(ci)}\" height=\"{height.ToString(ci)}\" href=\"data:image/png;base64,{Convert.ToBase64String(png)}\"/>\n");

        if (connectors.Count > 0)
        {
            string connectorColour = ColourHex(ConnectorColour);
            svg.Append($"<g fill=\"none\" stroke=\"{connectorColour}\" stroke-width=\"2\">\n");
            foreach (ConnectorRecord connector in connectors)
            {
                svg.Append($"<line x1=\"{connector.From.X.ToString(ci)}\" y1=\"{connector.From.Y.ToString(ci)}\" x2=\"{connector.To.X.ToString(ci)}\" y2=\"{connector.To.Y.ToString(ci)}\"/>\n");
            }

            svg.Append("</g>\n");
            svg.Append($"<g fill=\"{connectorColour}\" font-family=\"monospace\" font-size=\"16\" stroke=\"#000000\" stroke-width=\"3\" paint-order=\"stroke\">\n");
            foreach (ConnectorRecord connector in connectors)
            {
                int midX = (connector.From.X + connector.To.X) / 2;
                int midY = (connector.From.Y + connector.To.Y) / 2;
                svg.Append($"<text x=\"{midX.ToString(ci)}\" y=\"{midY.ToString(ci)}\">{Escape(connector.Label)}</text>\n");
            }

            svg.Append("</g>\n");
        }

        svg.Append("<g fill=\"#FFFFFF\" font-family=\"monospace\" stroke=\"#000000\" stroke-width=\"3\" paint-order=\"stroke\">\n");
        svg.Append($"<text x=\"8\" y=\"20\" font-size=\"20\">level {level.ToString(ci)}</text>\n");
        for (int index = first; index <= last; index++)
        {
            (int x, int y) = placed[index];
            svg.Append($"<text x=\"{(x + 8).ToString(ci)}\" y=\"{(y + 18).ToString(ci)}\" font-size=\"14\">screen {index.ToString(ci)}</text>\n");
        }

        svg.Append("</g>\n");
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    /// <summary>The layout schema for a scene JSON's own schema: <c>the-st/&lt;game&gt;/levels/&lt;v&gt;</c> → <c>the-st/&lt;game&gt;/level-layout/&lt;v&gt;</c>.</summary>
    static string LayoutSchemaFor(string sourceSchema)
    {
        const string marker = "/levels/";
        int at = sourceSchema.IndexOf(marker, StringComparison.Ordinal);
        if (!sourceSchema.StartsWith("the-st/", StringComparison.Ordinal) || at <= "the-st/".Length)
        {
            throw new InvalidDataException($"levels JSON schema '{sourceSchema}' is not of the form the-st/<game>/levels/<version>");
        }

        return sourceSchema[..at] + "/level-layout/" + sourceSchema[(at + marker.Length)..];
    }

    static string ColourHex((byte R, byte G, byte B) colour) =>
        "#" + colour.R.ToString("X2", CultureInfo.InvariantCulture)
            + colour.G.ToString("X2", CultureInfo.InvariantCulture)
            + colour.B.ToString("X2", CultureInfo.InvariantCulture);

    static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    static string DirectoryName(string path)
    {
        string trimmed = path.TrimEnd('/', '\\');
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : path;
    }

    static JsonElement Key(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            throw new InvalidDataException($"levels JSON has no '{name}' key");
        }

        return value;
    }

    static int IntProp(JsonElement element, string name, string where)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result))
        {
            throw new InvalidDataException($"{where} has no integer '{name}'");
        }

        return result;
    }

    static string StringProp(JsonElement element, string name, string where)
    {
        if (!element.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException($"{where} has no string '{name}'");
        }

        return value.GetString()!;
    }
}
