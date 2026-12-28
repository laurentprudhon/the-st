using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>One rendered level's summary: its files' names, the PNG's size and hash, the counts.</summary>
public sealed record LevelMapReport(
    int Level,
    string Png,
    int Bytes,
    int Width,
    int Height,
    int Screens,
    int Markers,
    int Connectors,
    string Sha256,
    int Files,
    int Objects,
    int MaskTiles);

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

    /// <summary>Files written: a PNG, an SVG and a layout JSON per level, and the two overlay SVGs when the scene carries them.</summary>
    public int Files => Reports.Sum(report => report.Files);
}

/// <summary>
/// One object family of the walkthrough's census (#567): the census names it groups, its legend
/// label, its symbol shape and its colour. The one table the object overlay reads — a census name
/// no family lists is a generic `object N` and joins the last family (<c>objects</c>).
/// </summary>
public sealed record ObjectFamily(string Id, string Label, string Shape, (byte R, byte G, byte B) Colour, string[] CensusNames);

/// <summary>
/// One mask type the collision overlay draws (#567), with its own checkbox: the bit mask of the
/// per-tile collision byte (<c>collision.bits</c> in the level-scenes JSON), its label, its colour.
/// </summary>
public sealed record MaskLayer(string Id, string Label, byte Bit, (byte R, byte G, byte B) Colour, double Opacity);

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

    /// <summary>
    /// The object families the object overlay draws, in legend order (#567): keyed by the census
    /// names the walkthrough (chapter 3) and the scene JSON's <c>spawns[].name</c> carry; the
    /// last family takes every census name no other lists (the generic object, types 24–73).
    /// Documented in <c>Analysis/Guide/README.md</c>.
    /// </summary>
    public static readonly ObjectFamily[] ObjectFamilies =
    [
        new("guards", "guards", "circle", (0xFF, 0xE0, 0x40), ["guard"]),
        new("pickups", "pickups", "square", (0x4C, 0xD9, 0x64), ["bullet refill", "dynamite refill"]),
        new("items", "500-point items", "diamond", (0xFF, 0x90, 0x40), ["500-point item"]),
        new("tokens", "bonus tokens", "triangle", (0x60, 0xC8, 0xFF), ["bonus token", "bonus collect"]),
        new("objects", "objects", "cross", (0xD0, 0xA0, 0xFF), []),
    ];

    /// <summary>
    /// The collision-mask types the mask overlay draws, one checkbox each (#567): the bits of
    /// <c>collision.bits</c> in the level-scenes JSON (`0xD0` is the blocked test — any of bits 4,
    /// 6, 7 set). Documented in <c>Analysis/Guide/README.md</c>.
    /// </summary>
    public static readonly MaskLayer[] MaskLayers =
    [
        new("deadly", "deadly", 0x04, (0xFF, 0x40, 0x40), 0.75),
        new("land", "land", 0x02, (0x4C, 0xD9, 0x64), 0.60),
        new("climbable", "climbable", 0x20, (0x40, 0xC4, 0xFF), 0.70),
        new("support", "support", 0x80, (0xFF, 0xD5, 0x4F), 0.70),
        new("blocked", "blocked", 0xD0, (0xB0, 0xA0, 0xE0), 0.35),
    ];

    /// <summary>The family a census name belongs to: the table's exact match, else the generic-object family.</summary>
    public static ObjectFamily FamilyOf(string censusName) =>
        ObjectFamilies.FirstOrDefault(family => family.CensusNames.Contains(censusName, StringComparer.Ordinal)) ?? ObjectFamilies[^1];

    /// <summary>One spawn record's fields the object overlay reads (#567): the census name, the type, the screen-local pixel.</summary>
    sealed class SpawnRecord
    {
        public required int Screen;
        public required string Name;
        public required int Type;
        public required int XPx;
        public required int YPx;
    }

    /// <summary>The tile grid and mask tables the collision overlay reads: the scene's macro rows, macro tile table and two mask tables.</summary>
    sealed class OverlayScene
    {
        public required List<SpawnRecord> Spawns;
        public required Dictionary<int, ScreenTiles> Screens;
        public required byte[] MacroTiles;
        public required byte[] MasksA;
        public required byte[] MasksB;
    }

    sealed class ScreenTiles
    {
        public required int Selector;
        public required int Rows;
        public required int[][] MacroRows;
    }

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
            OverlayScene? overlays = ReadOverlays(root, levelsFile);
            var reports = new List<LevelMapReport>();
            var outputs = new List<(string Name, byte[] Bytes)>();
            foreach (LevelRecord level in levels)
            {
                (LevelMapReport report, List<(string Name, byte[] Bytes)> files) =
                    RenderLevel(level, levelsSha256, layoutSchema, screens, exits, imagesDirectory, overlays);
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
        string imagesDirectory,
        OverlayScene? overlays)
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

        int objects = 0;
        int maskTiles = 0;
        if (overlays is not null)
        {
            (string objectsSvg, objects) = ObjectsOverlay(width, height, placed, first, last, overlays);
            (string masksSvg, maskTiles) = MasksOverlay(width, height, placed, first, last, overlays);
            files.Add(($"level_{level.Level.ToString(CultureInfo.InvariantCulture)}.objects.svg", new UTF8Encoding(false).GetBytes(objectsSvg.Replace("\r\n", "\n"))));
            files.Add(($"level_{level.Level.ToString(CultureInfo.InvariantCulture)}.masks.svg", new UTF8Encoding(false).GetBytes(masksSvg.Replace("\r\n", "\n"))));
        }

        var report = new LevelMapReport(
            level.Level,
            pngName,
            png.Length,
            width,
            height,
            last - first + 1,
            markers.Count,
            placedConnectors.Count,
            Sha256(png),
            files.Count,
            objects,
            maskTiles);
        return (report, files);
    }

    /// <summary>
    /// The overlays' inputs (#567) out of the level-scenes JSON: <c>spawns</c> (screen, census name,
    /// type, screen-local pixel), <c>collision.tables</c> (the two 256-byte mask tables, selected by
    /// a screen's tileset selector: 0 → table A, anything else → table B), <c>macro_tiles</c> (the
    /// 256 × 16 macro tile table) and each screen's <c>macro_rows</c> and <c>tileset_selector</c>.
    /// Null when the scene carries none of them; a scene carrying some and not the rest is refused.
    /// </summary>
    static OverlayScene? ReadOverlays(JsonElement root, string levelsFile)
    {
        bool hasSpawns = root.TryGetProperty("spawns", out JsonElement spawnsElement);
        bool hasCollision = root.TryGetProperty("collision", out JsonElement collisionElement);
        bool hasMacro = root.TryGetProperty("macro_tiles", out JsonElement macroElement);
        if (!hasSpawns && !hasCollision && !hasMacro)
        {
            return null;
        }

        if (!(hasSpawns && hasCollision && hasMacro))
        {
            throw new InvalidDataException(
                $"levels JSON '{Path.GetFileName(levelsFile)}' carries some of spawns, collision and macro_tiles and not all three — the overlays need them together");
        }

        if (spawnsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("levels JSON: 'spawns' is not an array");
        }

        var spawns = new List<SpawnRecord>();
        foreach (JsonElement element in spawnsElement.EnumerateArray())
        {
            const string where = "levels JSON spawn";
            spawns.Add(new SpawnRecord
            {
                Screen = IntProp(element, "screen", where),
                Name = StringProp(element, "name", where),
                Type = IntProp(element, "type", where),
                XPx = IntProp(element, "x_px", where),
                YPx = IntProp(element, "y_px", where)
            });
        }

        var masksA = Array.Empty<byte>();
        var masksB = Array.Empty<byte>();
        if (collisionElement.ValueKind != JsonValueKind.Object ||
            !collisionElement.TryGetProperty("tables", out JsonElement tables) ||
            tables.ValueKind != JsonValueKind.Array ||
            tables.GetArrayLength() != 2)
        {
            throw new InvalidDataException("levels JSON: 'collision.tables' is not the two-entry array of mask tables");
        }

        bool sawA = false;
        bool sawB = false;
        foreach (JsonElement table in tables.EnumerateArray())
        {
            int selector = IntProp(table, "selector", "levels JSON collision table");
            byte[] bytes = HexBytes(table, "masks", 256, "levels JSON collision table");
            if (selector == 0)
            {
                masksA = bytes;
                sawA = true;
            }
            else
            {
                masksB = bytes;
                sawB = true;
            }
        }

        if (!sawA || !sawB)
        {
            throw new InvalidDataException("levels JSON: collision.tables needs one selector-0 table and one non-zero table");
        }

        if (macroElement.ValueKind != JsonValueKind.Object ||
            IntProp(macroElement, "entries", "levels JSON macro_tiles") != 256 ||
            IntProp(macroElement, "tile_bytes", "levels JSON macro_tiles") != 16)
        {
            throw new InvalidDataException("levels JSON: 'macro_tiles' is not the 256 × 16 table (entries 256, tile_bytes 16)");
        }

        byte[] macroTiles = HexBytes(macroElement, "hex", 256 * 16, "levels JSON macro_tiles");

        var screenTiles = new Dictionary<int, ScreenTiles>();
        foreach (JsonElement element in root.GetProperty("screens").EnumerateArray())
        {
            string where = "levels JSON screen";
            int index = IntProp(element, "index", where);
            where = $"levels JSON screen {index.ToString(CultureInfo.InvariantCulture)}";
            int rows = IntProp(element, "rows", where);
            int selector = IntProp(element, "tileset_selector", where);
            if (!element.TryGetProperty("macro_rows", out JsonElement macroRows) || macroRows.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"{where} has no 'macro_rows' array — the mask overlay needs the screen's tile grid");
            }

            if (macroRows.GetArrayLength() != rows)
            {
                throw new InvalidDataException($"{where} has {macroRows.GetArrayLength().ToString(CultureInfo.InvariantCulture)} macro rows, its rows say {rows.ToString(CultureInfo.InvariantCulture)}");
            }

            var grid = new int[rows][];
            int rowIndex = 0;
            foreach (JsonElement row in macroRows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 8)
                {
                    throw new InvalidDataException($"{where}'s macro row {rowIndex.ToString(CultureInfo.InvariantCulture)} is not eight macro-tile indices");
                }

                var values = new int[8];
                int column = 0;
                foreach (JsonElement value in row.EnumerateArray())
                {
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int macro) || macro < 0 || macro >= 256)
                    {
                        throw new InvalidDataException($"{where}'s macro row {rowIndex.ToString(CultureInfo.InvariantCulture)} carries a value that is not a macro-tile index (0..255)");
                    }

                    values[column++] = macro;
                }

                grid[rowIndex++] = values;
            }

            screenTiles[index] = new ScreenTiles { Selector = selector, Rows = rows, MacroRows = grid };
        }

        return new OverlayScene
        {
            Spawns = spawns,
            Screens = screenTiles,
            MacroTiles = macroTiles,
            MasksA = masksA,
            MasksB = masksB
        };
    }

    static byte[] HexBytes(JsonElement element, string name, int expectedBytes, string where)
    {
        string hex = StringProp(element, name, where);
        if (hex.Length != expectedBytes * 2)
        {
            throw new InvalidDataException($"{where}: '{name}' is {hex.Length.ToString(CultureInfo.InvariantCulture)} hex characters, {expectedBytes.ToString(CultureInfo.InvariantCulture)} bytes expected");
        }

        try
        {
            return Convert.FromHexString(hex);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException($"{where}: '{name}' is not hexadecimal", exception);
        }
    }

    static void SvgHeader(StringBuilder svg, int width, int height)
    {
        var ci = CultureInfo.InvariantCulture;
        svg.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        svg.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width.ToString(ci)}\" height=\"{height.ToString(ci)}\" viewBox=\"0 0 {width.ToString(ci)} {height.ToString(ci)}\">\n");
    }

    /// <summary>
    /// The object overlay SVG (#567): one <c>&lt;g id="objects"&gt;</c> holding a
    /// <c>&lt;g id="family-…" data-count="N"&gt;</c> per family of <see cref="ObjectFamilies"/> that
    /// has spawns in the level — one 8 × 8 symbol per spawn at <c>screen.x + x_px</c>,
    /// <c>screen.y + y_px</c> — and a legend of swatches and family names with their counts in the
    /// map's bottom-left corner. Transparent background: the figure stacks it over the map.
    /// </summary>
    static (string Svg, int Count) ObjectsOverlay(
        int width,
        int height,
        Dictionary<int, (int X, int Y)> placed,
        int first,
        int last,
        OverlayScene overlays)
    {
        var ci = CultureInfo.InvariantCulture;
        var spawns = overlays.Spawns.Where(spawn => spawn.Screen >= first && spawn.Screen <= last).ToList();
        var svg = new StringBuilder();
        SvgHeader(svg, width, height);
        svg.Append("<g id=\"objects\">\n");

        var present = new List<(ObjectFamily Family, List<SpawnRecord> Spawns)>();
        foreach (ObjectFamily family in ObjectFamilies)
        {
            var members = spawns.Where(spawn => FamilyOf(spawn.Name).Id == family.Id).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            present.Add((family, members));
            string fill = ColourHex(family.Colour);
            svg.Append("<g id=\"family-").Append(family.Id)
                .Append("\" data-label=\"").Append(Escape(family.Label))
                .Append("\" data-count=\"").Append(members.Count.ToString(ci)).Append("\">\n");
            foreach (SpawnRecord spawn in members)
            {
                (int screenX, int screenY) = placed[spawn.Screen];
                int x = screenX + spawn.XPx;
                int y = screenY + spawn.YPx;
                svg.Append("  ");
                switch (family.Shape)
                {
                    case "circle":
                        svg.Append($"<circle cx=\"{(x + 4).ToString(ci)}\" cy=\"{(y + 4).ToString(ci)}\" r=\"3.5\" fill=\"{fill}\" stroke=\"#000000\" stroke-width=\"1\"/>");
                        break;
                    case "square":
                        svg.Append($"<rect x=\"{(x + 1).ToString(ci)}\" y=\"{(y + 1).ToString(ci)}\" width=\"6\" height=\"6\" fill=\"{fill}\" stroke=\"#000000\" stroke-width=\"1\"/>");
                        break;
                    case "diamond":
                        svg.Append($"<path d=\"M{(x + 4).ToString(ci)} {y.ToString(ci)} L{(x + 8).ToString(ci)} {(y + 4).ToString(ci)} L{(x + 4).ToString(ci)} {(y + 8).ToString(ci)} L{x.ToString(ci)} {(y + 4).ToString(ci)} Z\" fill=\"{fill}\" stroke=\"#000000\" stroke-width=\"1\"/>");
                        break;
                    case "triangle":
                        svg.Append($"<path d=\"M{(x + 4).ToString(ci)} {(y + 1).ToString(ci)} L{(x + 8).ToString(ci)} {(y + 7).ToString(ci)} L{x.ToString(ci)} {(y + 7).ToString(ci)} Z\" fill=\"{fill}\" stroke=\"#000000\" stroke-width=\"1\"/>");
                        break;
                    default:
                        svg.Append($"<path d=\"M{(x + 1).ToString(ci)} {(y + 4).ToString(ci)} H{(x + 7).ToString(ci)} M{(x + 4).ToString(ci)} {(y + 1).ToString(ci)} V{(y + 7).ToString(ci)}\" fill=\"none\" stroke=\"{fill}\" stroke-width=\"2\"/>");
                        break;
                }

                svg.Append('\n');
            }

            svg.Append("</g>\n");
        }

        svg.Append("</g>\n");

        if (present.Count > 0)
        {
            const int rowHeight = 22;
            const int swatch = 14;
            int legendHeight = present.Count * rowHeight + 12;
            int longest = present.Max(entry => entry.Family.Label.Length + 3 + entry.Spawns.Count.ToString(ci).Length);
            int legendWidth = 16 + swatch + 8 + (longest * 9) + 14;
            int legendX = 12;
            int legendY = Math.Max(12, height - legendHeight - 12);
            svg.Append("<g id=\"legend\" font-family=\"monospace\" font-size=\"15\">\n");
            svg.Append($"  <rect x=\"{legendX.ToString(ci)}\" y=\"{legendY.ToString(ci)}\" width=\"{legendWidth.ToString(ci)}\" height=\"{legendHeight.ToString(ci)}\" rx=\"4\" fill=\"#000000\" fill-opacity=\"0.68\"/>\n");
            int row = 0;
            foreach ((ObjectFamily family, List<SpawnRecord> members) in present)
            {
                int y = legendY + 12 + (row * rowHeight);
                svg.Append($"  <rect x=\"{(legendX + 10).ToString(ci)}\" y=\"{y.ToString(ci)}\" width=\"{swatch.ToString(ci)}\" height=\"{swatch.ToString(ci)}\" fill=\"{ColourHex(family.Colour)}\" stroke=\"#000000\" stroke-width=\"1\"/>\n");
                svg.Append($"  <text x=\"{(legendX + 10 + swatch + 8).ToString(ci)}\" y=\"{(y + 12).ToString(ci)}\" fill=\"#FFFFFF\">{Escape(family.Label)} · {members.Count.ToString(ci)}</text>\n");
                row++;
            }

            svg.Append("</g>\n");
        }

        svg.Append("</svg>\n");
        return (svg.ToString(), spawns.Count);
    }

    /// <summary>
    /// The collision-mask overlay SVG (#567): one <c>&lt;g id="mask-…" data-bit="0x…"
    /// data-label="…" data-count="tiles" data-rects="rects"&gt;</c> per <see cref="MaskLayers"/>
    /// entry, hidden by default (<c>style="display:none"</c> — the figure's checkbox shows it), holding
    /// the merged <c>&lt;rect&gt;</c>s of the tiles whose mask byte has the type's bits — the
    /// per-tile mask, never the box merge. A screen's tile numbers: each macro row eight macro-tile
    /// indices, each expanding through <c>macro_tiles</c> to 4 × 4 tile numbers; the mask byte is
    /// the screen's tileset selector's table entry (0 → A, else B), one byte per tile number. <c>data-count</c>
    /// counts the tiles set, <c>data-rects</c> the rects they merged into.
    /// </summary>
    static (string Svg, int Total) MasksOverlay(
        int width,
        int height,
        Dictionary<int, (int X, int Y)> placed,
        int first,
        int last,
        OverlayScene overlays)
    {
        var ci = CultureInfo.InvariantCulture;
        var svg = new StringBuilder();
        SvgHeader(svg, width, height);
        int total = 0;
        foreach (MaskLayer layer in MaskLayers)
        {
            var rects = new List<(int X, int Y, int Width, int Height)>();
            int tiles = 0;
            for (int index = first; index <= last; index++)
            {
                if (!overlays.Screens.TryGetValue(index, out ScreenTiles? screenTiles))
                {
                    throw new InvalidDataException(
                        $"screen {index.ToString(CultureInfo.InvariantCulture)} has no macro_rows — the mask overlay needs every screen's tile grid");
                }

                byte[] table = screenTiles.Selector == 0 ? overlays.MasksA : overlays.MasksB;
                (int screenX, int screenY) = placed[index];
                var runsPerRow = new List<List<(int From, int To)>>();
                for (int macroRow = 0; macroRow < screenTiles.Rows; macroRow++)
                {
                    for (int sub = 0; sub < 4; sub++)
                    {
                        var runs = new List<(int From, int To)>();
                        int column = 0;
                        while (column < 32)
                        {
                            if (!TileSet(screenTiles, overlays, macroRow, sub, column, table, layer.Bit))
                            {
                                column++;
                                continue;
                            }

                            int from = column;
                            while (column < 32 && TileSet(screenTiles, overlays, macroRow, sub, column, table, layer.Bit))
                            {
                                column++;
                            }

                            runs.Add((from, column));
                            tiles += column - from;
                        }

                        runsPerRow.Add(runs);
                    }
                }

                // merge each run vertically while it repeats on the next tile row
                var open = new Dictionary<(int From, int To), int>();
                for (int tileRow = 0; tileRow <= runsPerRow.Count; tileRow++)
                {
                    var current = tileRow < runsPerRow.Count ? new HashSet<(int From, int To)>(runsPerRow[tileRow]) : [];
                    foreach ((int From, int To) key in open.Keys.ToList())
                    {
                        if (!current.Contains(key))
                        {
                            int startRow = open[key];
                            rects.Add((screenX + (key.From * 8), screenY + (startRow * 8), (key.To - key.From) * 8, (tileRow - startRow) * 8));
                            open.Remove(key);
                        }
                    }

                    foreach ((int From, int To) key in current)
                    {
                        if (!open.ContainsKey(key))
                        {
                            open[key] = tileRow;
                        }
                    }
                }
            }

            total += tiles;
            svg.Append("<g id=\"mask-").Append(layer.Id)
                .Append("\" data-bit=\"0x").Append(layer.Bit.ToString("X2", ci))
                .Append("\" data-label=\"").Append(Escape(layer.Label))
                .Append("\" data-count=\"").Append(tiles.ToString(ci))
                .Append("\" data-rects=\"").Append(rects.Count.ToString(ci))
                .Append("\" fill=\"").Append(ColourHex(layer.Colour))
                .Append("\" fill-opacity=\"").Append(layer.Opacity.ToString("0.00", ci))
                .Append("\" style=\"display:none\">\n");
            foreach ((int x, int y, int rectWidth, int rectHeight) in rects)
            {
                svg.Append($"  <rect x=\"{x.ToString(ci)}\" y=\"{y.ToString(ci)}\" width=\"{rectWidth.ToString(ci)}\" height=\"{rectHeight.ToString(ci)}\"/>\n");
            }

            svg.Append("</g>\n");
        }

        svg.Append("</svg>\n");
        return (svg.ToString(), total);
    }

    /// <summary>One tile's mask byte has the bit: the tile number comes from the macro tile's 4 × 4 block.</summary>
    static bool TileSet(
        ScreenTiles screenTiles,
        OverlayScene overlays,
        int macroRow,
        int sub,
        int column,
        byte[] table,
        byte bit)
    {
        int macro = screenTiles.MacroRows[macroRow][column / 4];
        int tile = overlays.MacroTiles[(macro * 16) + (sub * 4) + (column % 4)];
        return (table[tile] & bit) != 0;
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
