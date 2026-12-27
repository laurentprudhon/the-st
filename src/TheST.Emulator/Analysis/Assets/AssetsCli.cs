using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Emulator.Analysis.Assets;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // assets — decoded assets: screen/palette, sprites/tiles, PNG round trip, SNDH, RSC (#430)
    // =========================================================================================

    static JsonOut AssetsVerb(List<string> arguments)
    {
        if (arguments.Count < 2 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("assets needs a kind and a file: assets screen|sprite|tile|sndh|rsc|map <file> [options]");
        }

        string kind = arguments[0];
        if (kind == "sndh" && arguments.Count >= 3 && arguments[1] == "decode")
        {
            return AssetSndhDecode(arguments[2], ParseAssetOptions(arguments, 3));
        }

        if (kind == "sndh" && arguments.Count >= 3 && arguments[1] == "render")
        {
            return AssetSndhRender(arguments[2], ParseAssetOptions(arguments, 3));
        }

        string path = arguments[1];
        Dictionary<string, string> options = ParseAssetOptions(arguments, 2);
        return kind switch
        {
            "screen" => AssetScreen(path, options),
            "sprite" => AssetSprite(path, options),
            "tile" => AssetTile(path, options),
            "sndh" => AssetSndh(path, options),
            "rsc" => AssetRsc(path, options),
            "map" => AssetMap(path, options),
            "gif" => AssetGif(path, options),
            _ => throw new ArgumentException($"unknown asset kind '{kind}'; expected screen, sprite, tile, sndh, rsc, map or gif")
        };
    }

    static Dictionary<string, string> ParseAssetOptions(List<string> arguments, int start)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = start; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"unexpected asset argument '{argument}'");
            }

            string name = argument[2..];
            if (name is "png-roundtrip" or "player")
            {
                options[name] = "true";
                continue;
            }

            if (index + 1 >= arguments.Count)
            {
                throw new ArgumentException($"{argument} needs a value");
            }

            options[name] = arguments[++index];
        }

        foreach (string name in options.Keys)
        {
            if (name is not ("width" or "height" or "planes" or "layout" or "count" or "offset" or "palette"
                or "first-word" or "png" or "write" or "init" or "exit" or "play" or "title" or "composer" or "png-roundtrip"
                or "player" or "song" or "frames"
                or "body" or "booking" or "replay" or "max-frames" or "wav" or "wavs" or "catalogue"
                or "tileset" or "tile-bytes" or "tile-width" or "tile-height" or "map" or "cols" or "rows"
                or "cell" or "scale" or "index-mask" or "rows-out"
                or "delay" or "loop" or "transparent" or "palette-file"))
            {
                throw new ArgumentException($"unknown asset option '--{name}'");
            }
        }

        return options;
    }

    static int IntOption(Dictionary<string, string> options, string name, int fallback, bool required = false)
    {
        if (options.TryGetValue(name, out string? text))
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                return value;
            }

            // offsets and counts are written in hex beside body addresses too: accept 0x… and $… .
            string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
                : text.StartsWith('$') ? text[1..]
                : string.Empty;
            if (digits.Length > 0 && int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hexValue))
            {
                return hexValue;
            }

            throw new ArgumentException($"--{name} '{text}' is not a decimal number");
        }

        if (required)
        {
            throw new ArgumentException($"assets needs --{name}");
        }

        return fallback;
    }

    static ushort HexWordOption(Dictionary<string, string> options, string name, ushort fallback)
    {
        if (!options.TryGetValue(name, out string? text))
        {
            return fallback;
        }

        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        if (!ushort.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort value))
        {
            throw new ArgumentException($"--{name} '{text}' is not a hexadecimal word");
        }

        return value;
    }

    static Palette PaletteOption(Dictionary<string, string> options, int colourCount)
    {
        if (!options.TryGetValue("palette", out string? text))
        {
            Palette defaults = Palette.MachineDefault16();
            if (defaults.Count >= colourCount)
            {
                return Palette.FromStWords(defaults.StWords().Take(colourCount));
            }

            var zeros = new ushort[colourCount];
            return Palette.FromStWords(zeros);
        }

        string[] tokens = text.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var words = new ushort[tokens.Length];
        for (int index = 0; index < tokens.Length; index++)
        {
            string digits = tokens[index].Trim();
            digits = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? digits[2..]
                : digits.StartsWith('$') ? digits[1..]
                : digits;
            if (!ushort.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out words[index]))
            {
                throw new ArgumentException($"--palette token '{tokens[index]}' is not a hexadecimal word");
            }
        }

        if (words.Length < colourCount)
        {
            throw new ArgumentException($"--palette carries {words.Length} words for a {colourCount}-colour picture");
        }

        return Palette.FromStWords(words.Take(colourCount));
    }

    static void WritePalette(JsonOut json, Palette palette, int count)
    {
        json.BeginArray("palette");
        for (int index = 0; index < count; index++)
        {
            PaletteEntry entry = palette[index];
            json.BeginObject();
            json.Prop("index", index)
                .Prop("st0Rgb", entry.St0Rgb.ToString("X4", CultureInfo.InvariantCulture))
                .Prop("ste12Bit", entry.Ste12Bit.ToString("X4", CultureInfo.InvariantCulture))
                .Prop("rgb", entry.Colour.Hex)
                .Prop("stRgb", entry.StColour.Hex);
            json.EndObject();
        }

        json.EndArray();
    }

    static void WriteIndices(JsonOut json, string name, ImmutableArray<byte> indices)
    {
        json.Prop(name + "Sha256", AnalysisHash.Sha256Hex(indices.AsSpan()));
        json.BeginArray(name);
        foreach (byte value in indices)
        {
            json.Value((int)value);
        }

        json.EndArray();
    }

    static JsonOut AssetScreen(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int width = IntOption(options, "width", 0, required: true);
        int height = IntOption(options, "height", 0, required: true);
        int planes = IntOption(options, "planes", 4);
        PlanarLayout layout = PlanarGeometry.ParseLayout(options.TryGetValue("layout", out string? layoutText) ? layoutText : "word-interleaved");
        int offset = IntOption(options, "offset", 0);
        ushort firstWord = HexWordOption(options, "first-word", 0);
        var geometry = new PlanarGeometry(width, height, planes, layout);
        Palette palette = PaletteOption(options, geometry.ColourCount);
        PlanarImage image = PlanarScreen.Decode(bytes, geometry, palette, offset);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "screen");
        json.Prop("geometry", PlanarScreen.Describe(geometry))
            .Prop("width", geometry.Width).Prop("height", geometry.Height).Prop("planes", geometry.Planes)
            .Prop("layout", PlanarGeometry.Token(geometry.Layout))
            .Prop("dataBytes", geometry.DataBytes)
            .Prop("firstWord", firstWord.ToString("X4", CultureInfo.InvariantCulture));
        WritePalette(json, palette, geometry.ColourCount);
        WriteIndices(json, "indices", image.Indices);

        if (options.TryGetValue("png", out string? pngPath))
        {
            var asset = new PictureAsset(firstWord, image);
            byte[] pictureBytes = asset.ToBytes();
            byte[] png = asset.ToPng();
            File.WriteAllBytes(pngPath, png);
            PictureAsset back = PictureAsset.FromPng(png);
            byte[] rebuilt = back.ToBytes();
            bool identical = rebuilt.AsSpan().SequenceEqual(pictureBytes) && back.Image.Indices.SequenceEqual(image.Indices);

            json.BeginObject("png");
            json.Prop("bytes", png.Length)
                .Prop("sha256", AnalysisHash.Sha256Hex(png))
                .Prop("signature", Encoding.ASCII.GetString(png, 1, 3))
                .Prop("width", geometry.Width).Prop("height", geometry.Height)
                .Prop("colourType", "indexed-8")
                .Prop("paletteEntries", geometry.ColourCount)
                .Prop("binaryBytes", pictureBytes.Length)
                .Prop("identical", identical);
            json.EndObject();
        }

        json.EndObject();
        return json;
    }

    static JsonOut AssetSprite(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int width = IntOption(options, "width", 0, required: true);
        int height = IntOption(options, "height", 0, required: true);
        int count = IntOption(options, "count", 0, required: true);
        int offset = IntOption(options, "offset", 0);
        SpriteLayout layout = SpriteLayouts.Parse(options.TryGetValue("layout", out string? layoutText) ? layoutText : "masked");
        if (layout == SpriteLayout.LongwordRow)
        {
            return AssetLongwordSprite(bytes, width, height, count, offset, options);
        }

        ushort firstWord = HexWordOption(options, "first-word", 0);
        MaskedSpriteSet set = MaskedSprites.Decode(bytes, width, height, count, offset);
        byte[] reencoded = MaskedSprites.Encode(set);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "sprite");
        json.Prop("layout", SpriteLayouts.Token(SpriteLayout.Masked));
        json.Prop("width", set.Width).Prop("height", set.Height).Prop("count", set.Count)
            .Prop("groupPixels", MaskedSpriteSet.GroupPixels)
            .Prop("fieldsPerGroup", MaskedSpriteSet.FieldsPerGroup)
            .Prop("bytesPerGroup", MaskedSpriteSet.BytesPerGroup)
            .Prop("maskFirst", true).Prop("maskTransparent", true).Prop("plane0Lsb", true)
            .Prop("firstWord", firstWord.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("bytes", set.DataBytes)
            .Prop("roundTrip", reencoded.Length == set.DataBytes
                && reencoded.AsSpan().SequenceEqual(bytes.AsSpan(offset, set.DataBytes)));
        json.BeginArray("sprites");
        foreach (MaskedSprite sprite in set.Sprites)
        {
            json.BeginObject();
            json.Prop("transparent", sprite.TransparentCount);
            WriteIndices(json, "indices", sprite.Indices);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static JsonOut AssetLongwordSprite(byte[] bytes, int width, int height, int count, int offset, Dictionary<string, string> options)
    {
        LongwordSpriteSet set = LongwordSprites.Decode(bytes, width, height, count, offset);
        byte[] reencoded = LongwordSprites.Encode(set);
        ushort firstWord = HexWordOption(options, "first-word", 0);
        int columns = Math.Min(set.Count, Tiles.SheetColumns);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "sprite");
        json.Prop("layout", SpriteLayouts.Token(SpriteLayout.LongwordRow));
        json.Prop("width", set.Width).Prop("height", set.Height).Prop("count", set.Count)
            .Prop("wordPixels", LongwordSpriteSet.WordPixels)
            .Prop("bytesPerWordRow", LongwordSpriteSet.BytesPerWordRow)
            .Prop("maskFirst", false).Prop("transparentWhere", "all-planes-zero").Prop("plane0Lsb", true)
            .Prop("firstWord", firstWord.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("bytes", set.DataBytes)
            .Prop("roundTrip", reencoded.Length == set.DataBytes
                && reencoded.AsSpan().SequenceEqual(bytes.AsSpan(offset, set.DataBytes)));
        WriteSheetPng(json, firstWord, LongwordSprites.SheetRule(set), LongwordSprites.ToSheet(set, PaletteOption(options, 16)), set.DataBytes, options,
            png =>
            {
                LongwordSpriteSet back = LongwordSprites.FromSheet(PictureAsset.FromPng(png));
                byte[] rebuilt = LongwordSprites.Encode(back);
                return back.Count == set.Count && rebuilt.Length == set.DataBytes
                    && rebuilt.AsSpan().SequenceEqual(bytes.AsSpan(offset, set.DataBytes));
            },
            new[] { ("sprites", set.Count), ("columns", columns), ("rows", (set.Count + columns - 1) / columns) });
        json.BeginArray("sprites");
        foreach (LongwordSprite sprite in set.Sprites)
        {
            json.BeginObject();
            json.Prop("transparent", sprite.TransparentCount);
            WriteIndices(json, "indices", sprite.Indices);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    static JsonOut AssetTile(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int width = IntOption(options, "width", 0, required: true);
        int height = IntOption(options, "height", 0, required: true);
        int planes = IntOption(options, "planes", 4);
        int count = IntOption(options, "count", 0, required: true);
        PlanarLayout layout = PlanarGeometry.ParseLayout(options.TryGetValue("layout", out string? layoutText) ? layoutText : "word-interleaved");
        int offset = IntOption(options, "offset", 0);
        ushort firstWord = HexWordOption(options, "first-word", 0);
        TileSet set = Tiles.Decode(bytes, width, height, planes, count, layout, offset);
        byte[] reencoded = Tiles.Encode(set);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "tile");
        json.Prop("width", set.Width).Prop("height", set.Height).Prop("planes", set.Planes)
            .Prop("layout", PlanarGeometry.Token(set.Layout)).Prop("count", set.Count)
            .Prop("tileBytes", set.TileBytes).Prop("bytes", set.DataBytes)
            .Prop("firstWord", firstWord.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("roundTrip", reencoded.Length == set.DataBytes
                && reencoded.AsSpan().SequenceEqual(bytes.AsSpan(offset, set.DataBytes)));
        WriteSheetPng(json, firstWord, Tiles.SheetRule(set), Tiles.ToSheet(set, PaletteOption(options, set.Planes <= 0 ? 2 : 1 << set.Planes)), set.DataBytes, options,
            png =>
            {
                TileSet back = Tiles.FromSheet(PictureAsset.FromPng(png));
                byte[] rebuilt = Tiles.Encode(back);
                return back.Count == set.Count && rebuilt.Length == set.DataBytes
                    && rebuilt.AsSpan().SequenceEqual(bytes.AsSpan(offset, set.DataBytes));
            },
            new[] { ("tiles", set.Count), ("columns", Math.Min(set.Count, Tiles.SheetColumns)), ("rows", (set.Count + Math.Min(set.Count, Tiles.SheetColumns) - 1) / Math.Min(set.Count, Tiles.SheetColumns)) });
        json.BeginArray("tiles");
        foreach (Tile tile in set.Tiles)
        {
            json.BeginObject();
            WriteIndices(json, "indices", tile.Indices);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    /// <summary>
    /// Write a sheet PNG when <c>--png</c> or <c>--png-roundtrip</c> asks for one: the PNG is
    /// written to the path, read back through the metadata's own sheet rule and re-encoded, and
    /// the round trip reported as <c>png.identical</c>; <c>--png-roundtrip</c> turns a failed
    /// round trip into a refusal (#485/#486).
    /// </summary>
    static void WriteSheetPng(
        JsonOut json, ushort firstWord, string sheetRule, PlanarImage sheet, int binaryBytes,
        Dictionary<string, string> options, Func<byte[], bool> roundTrips, (string Name, int Value)[] extra)
    {
        if (!options.TryGetValue("png", out string? pngPath) && !options.ContainsKey("png-roundtrip"))
        {
            return;
        }

        var asset = new PictureAsset(firstWord, sheet, sheetRule);
        byte[] png = asset.ToPng();
        bool identical = roundTrips(png);
        if (pngPath is not null)
        {
            File.WriteAllBytes(pngPath, png);
        }

        json.BeginObject("png");
        json.Prop("bytes", png.Length)
            .Prop("sha256", AnalysisHash.Sha256Hex(png))
            .Prop("signature", Encoding.ASCII.GetString(png, 1, 3))
            .Prop("width", sheet.Geometry.Width).Prop("height", sheet.Geometry.Height)
            .Prop("colourType", "indexed-8")
            .Prop("paletteEntries", sheet.Geometry.ColourCount)
            .Prop("binaryBytes", binaryBytes)
            .Prop("sheet", sheetRule)
            .Prop("identical", identical);
        foreach ((string name, int value) in extra)
        {
            json.Prop(name, value);
        }

        json.EndObject();
        if (options.ContainsKey("png-roundtrip") && !identical)
        {
            throw new InvalidOperationException($"the PNG round trip is not identical to the source bytes ({sheetRule})");
        }
    }

    static JsonOut AssetSndh(string path, Dictionary<string, string> options)
    {
        byte[] driver = File.ReadAllBytes(path);
        var tags = new List<SndhTag>();
        if (options.TryGetValue("title", out string? title))
        {
            tags.Add(new SndhTag("TITL", Encoding.Latin1.GetBytes(title + "\0")));
        }

        if (options.TryGetValue("composer", out string? composer))
        {
            tags.Add(new SndhTag("COMP", Encoding.Latin1.GetBytes(composer + "\0")));
        }

        SoundTrackerPlayer.PlayerImage? player = null;
        int init;
        int exit;
        int play;
        byte[] image;
        if (options.ContainsKey("player"))
        {
            player = SoundTrackerPlayer.Wrap(SoundTrackerDriver.Read(driver), tags);
            image = player.Image;
            SndhImage built = Sndh.Read(image);
            init = built.Init;
            exit = built.Exit;
            play = built.Play;
        }
        else
        {
            init = IntOption(options, "init", 0, required: true);
            exit = IntOption(options, "exit", 0, required: true);
            play = IntOption(options, "play", 0, required: true);
            image = Sndh.Wrap(driver, init, exit, play, tags);
        }

        SndhImage read = Sndh.Read(image);
        byte[] again = Sndh.Wrap(read.Code, read.Init, read.Exit, read.Play, read.Tags);
        bool identical = read.Init == init && read.Exit == exit && read.Play == play
                         && again.AsSpan().SequenceEqual(image)
                         && (player is not null || read.Code.AsSpan().SequenceEqual(driver));

        if (options.TryGetValue("write", out string? writePath))
        {
            File.WriteAllBytes(writePath, image);
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "sndh");
        json.Prop("init", read.Init).Prop("exit", read.Exit).Prop("play", read.Play)
            .Prop("codeOffset", read.CodeOffset)
            .Prop("signatureOffset", Sndh.SignatureOffset)
            .Prop("signature", "SNDH")
            .Prop("branchOpcode", Sndh.BranchWordOpcode.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("driverBytes", driver.Length)
            .Prop("driverSha256", AnalysisHash.Sha256Hex(driver))
            .Prop("imageBytes", image.Length)
            .Prop("imageSha256", AnalysisHash.Sha256Hex(image))
            .Prop("identical", identical);
        if (player is not null)
        {
            json.BeginObject("player");
            json.Prop("relocations", player.Relocations.Length)
                .Prop("shimOffset", player.ShimOffset)
                .Prop("shimWords", player.Shim.Length)
                .Prop("codeBytes", read.Code.Length);
            json.BeginArray("relocationOffsets");
            foreach (int offset in player.Relocations)
            {
                json.Value("0x" + offset.ToString("X", CultureInfo.InvariantCulture));
            }

            json.EndArray();
            json.BeginArray("subtuneBookings");
            foreach (int booking in player.SubtuneBookings)
            {
                json.Value(booking);
            }

            json.EndArray();
            json.EndObject();
        }

        json.BeginArray("tags");
        foreach (SndhTag tag in read.Tags)
        {
            json.BeginObject();
            json.Prop("id", tag.Id).Prop("bytes", tag.Data.Length).Prop("sha256", AnalysisHash.Sha256Hex(tag.Data));
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    /// <summary>
    /// <c>assets sndh decode &lt;driver&gt;</c> (#487): the tracker's tables, each song's pattern
    /// stream and phrases — the opcode map read from the engine's own readers — and, unless
    /// <c>--frames 0</c>, the YM2149 register writes the ported tick renders for the first frames.
    /// </summary>
    static JsonOut AssetSndhDecode(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        SoundTrackerDriver driver = SoundTrackerDriver.Read(bytes);
        int frames = IntOption(options, "frames", 16);
        int onlySong = IntOption(options, "song", -1);
        if (onlySong >= TrackerLayout.SongCount)
        {
            throw new ArgumentException($"--song {onlySong} is outside 0..{TrackerLayout.SongCount - 1}");
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "sndh").Prop("decode", true);
        json.Prop("driverBytes", bytes.Length)
            .Prop("driverSha256", AnalysisHash.Sha256Hex(bytes.AsSpan(0, TrackerLayout.RegionBytes)))
            .Prop("regionBytes", TrackerLayout.RegionBytes)
            .Prop("originalBase", "00367FC");

        json.BeginObject("tables");
        json.Prop("channels", TrackerLayout.ChannelCount)
            .Prop("songs", TrackerLayout.SongCount)
            .Prop("periods", TrackerLayout.PeriodCount)
            .Prop("instruments", TrackerLayout.InstrumentCount)
            .Prop("effects", TrackerLayout.EffectCount)
            .Prop("noteStreams", TrackerLayout.NoteStreamBytes)
            .Prop("noteOffsets", TrackerLayout.NoteOffsetCount)
            .Prop("envelopes", TrackerLayout.EnvelopeCount);
        json.EndObject();

        json.BeginArray("channels");
        foreach (TrackerChannelEntry entry in driver.Channels)
        {
            json.BeginObject();
            json.Prop("index", entry.Index).Prop("command", entry.Command).Prop("param", entry.Param)
                .Prop("streamPointer", entry.StreamPointer.ToString("X8", CultureInfo.InvariantCulture));
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("bookings");
        for (int song = 0; song < TrackerLayout.SongCount; song++)
        {
            json.BeginObject();
            json.Prop("song", song).Prop("booking", driver.SongBookings[song]);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("periods");
        foreach (ushort period in driver.Periods)
        {
            json.Value(period.ToString("X4", CultureInfo.InvariantCulture));
        }

        json.EndArray();

        json.BeginArray("noteOffsets");
        foreach (ushort offset in driver.NoteOffsets)
        {
            json.Value(offset.ToString("X4", CultureInfo.InvariantCulture));
        }

        json.EndArray();

        WriteHexRows(json, "instruments", driver.Instruments, TrackerLayout.InstrumentBytes);
        WriteHexRows(json, "effects", driver.Effects, TrackerLayout.EffectBytes);
        WriteHexRows(json, "envelopes", driver.Envelopes, TrackerLayout.EnvelopeBytes);

        json.BeginArray("songs");
        for (int song = 0; song < TrackerLayout.SongCount; song++)
        {
            if (onlySong >= 0 && song != onlySong)
            {
                continue;
            }

            TrackerSongDecode decode = driver.DecodeSong(song);
            json.BeginObject();
            json.Prop("song", decode.Song).Prop("booking", decode.Booking);
            json.BeginArray("channels");
            foreach (TrackerSongChannel channel in decode.Channels)
            {
                json.BeginObject();
                json.Prop("channel", channel.Channel)
                    .Prop("streamOffset", "0x" + channel.StreamOffset.ToString("X", CultureInfo.InvariantCulture));
                WriteCommands(json, "commands", channel.Commands);
                json.BeginArray("phrases");
                foreach (TrackerPhrase phrase in channel.Phrases)
                {
                    json.BeginObject();
                    json.Prop("selector", phrase.Selector)
                        .Prop("streamOffset", "0x" + phrase.StreamOffset.ToString("X", CultureInfo.InvariantCulture));
                    WriteCommands(json, "commands", phrase.Commands);
                    json.EndObject();
                }

                json.EndArray();
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();

        if (frames > 0)
        {
            json.BeginObject("render");
            json.Prop("frames", frames);
            json.BeginArray("songs");
            for (int song = 0; song < TrackerLayout.SongCount; song++)
            {
                if (onlySong >= 0 && song != onlySong)
                {
                    continue;
                }

                TrackerSongRender render = TrackerEngine.RenderSong(driver, song, frames);
                json.BeginObject();
                json.Prop("song", render.Song).Prop("booking", render.Booking);
                json.BeginArray("ticks");
                foreach (ImmutableArray<TrackerRegisterWrite> tick in render.Ticks)
                {
                    json.BeginArray();
                    foreach (TrackerRegisterWrite write in tick)
                    {
                        json.BeginArray();
                        json.Value((int)write.Register).Value((int)write.Value);
                        json.EndArray();
                    }

                    json.EndArray();
                }

                json.EndArray();
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndObject();
        return json;
    }

    static void WriteHexRows(JsonOut json, string name, ImmutableArray<byte> data, int stride)
    {
        json.BeginArray(name);
        for (int at = 0; at + stride <= data.Length; at += stride)
        {
            json.Value(Convert.ToHexString(data.AsSpan(at, stride)).ToLowerInvariant());
        }

        json.EndArray();
    }

    static void WriteCommands(JsonOut json, string name, ImmutableArray<TrackerCommand> commands)
    {
        json.BeginArray(name);
        foreach (TrackerCommand command in commands)
        {
            json.BeginObject();
            json.Prop("kind", CommandKindToken(command.Kind))
                .Prop("offset", "0x" + command.Offset.ToString("X", CultureInfo.InvariantCulture))
                .Prop("value", command.Value);
            if (command.Second != 0 || command.Kind is TrackerCommandKind.Rest or TrackerCommandKind.Note or TrackerCommandKind.RawPeriod or TrackerCommandKind.ScratchWrite or TrackerCommandKind.Effect)
            {
                json.Prop("second", command.Second);
            }

            json.EndObject();
        }

        json.EndArray();
    }

    static string CommandKindToken(TrackerCommandKind kind) => kind switch
    {
        TrackerCommandKind.TickCount => "tick-count",
        TrackerCommandKind.Transpose => "transpose",
        TrackerCommandKind.Phrase => "phrase",
        TrackerCommandKind.ScratchWrite => "scratch-write",
        TrackerCommandKind.End => "end",
        TrackerCommandKind.Note => "note",
        TrackerCommandKind.RawPeriod => "raw-period",
        TrackerCommandKind.Rest => "rest",
        TrackerCommandKind.Instrument => "instrument",
        TrackerCommandKind.Flags => "flags",
        _ => "effect"
    };

    static JsonOut AssetRsc(string path, Dictionary<string, string> options)
    {
        _ = options;
        byte[] bytes = File.ReadAllBytes(path);
        RscFile file = RscFile.Read(bytes);
        RscHeader header = file.Header;

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "rsc");
        json.Prop("bytes", bytes.Length);
        json.BeginObject("header");
        json.Prop("version", header.Version)
            .Prop("object", header.ObjectOffset).Prop("tedinfo", header.TedInfoOffset)
            .Prop("iconblk", header.IconBlockOffset).Prop("bitblk", header.BitBlockOffset)
            .Prop("frstr", header.FreeStringIndexOffset).Prop("string", header.StringOffset)
            .Prop("imdata", header.ImageDataOffset).Prop("frimg", header.FreeImageIndexOffset)
            .Prop("trindex", header.TreeIndexOffset)
            .Prop("nobs", header.Objects).Prop("ntree", header.Trees).Prop("nted", header.TedInfos)
            .Prop("nib", header.Icons).Prop("nbb", header.BitBlocks).Prop("nstring", header.FreeStrings)
            .Prop("nimages", header.FreeImages).Prop("rssize", header.ResourceSize);
        json.EndObject();

        json.BeginArray("trees");
        foreach (RscTree tree in file.Trees)
        {
            json.BeginObject();
            json.Prop("index", tree.Index).Prop("offset", tree.Offset);
            json.BeginArray("objects");
            foreach (RscObject item in tree.Objects)
            {
                json.BeginObject();
                json.Prop("next", item.Next).Prop("head", item.Head).Prop("tail", item.Tail)
                    .Prop("type", item.Type).Prop("flags", item.Flags).Prop("state", item.State)
                    .Prop("spec", item.Spec.ToString("X8", CultureInfo.InvariantCulture))
                    .Prop("x", item.X).Prop("y", item.Y).Prop("width", item.Width).Prop("height", item.Height)
                    .Prop("last", item.IsLast);
                if (item.Text is not null)
                {
                    json.Prop("text", item.Text);
                }

                if (item.IsImageType)
                {
                    json.Prop("image", item.ImageIndex);
                }

                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("strings");
        foreach (RscString text in file.FreeStrings)
        {
            json.BeginObject();
            json.Prop("offset", text.Offset).Prop("text", text.Text);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("bitblocks");
        foreach (RscBitBlock block in file.BitBlocks)
        {
            json.BeginObject();
            json.Prop("index", block.Index).Prop("structOffset", block.StructOffset)
                .Prop("dataOffset", block.DataOffset)
                .Prop("widthBytes", block.WidthBytes).Prop("height", block.Height)
                .Prop("x", block.X).Prop("y", block.Y).Prop("colour", block.Colour)
                .Prop("bytes", block.Data.Length)
                .Prop("dataSha256", AnalysisHash.Sha256Hex(block.Data.AsSpan()));
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    // =========================================================================================
    // map (#518): a tileset and a cell grid rendered to a PNG and to text rows
    // =========================================================================================

    static JsonOut AssetMap(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int tilesetOffset = IntOrHexOption(options, "tileset", 0, required: true);
        int tileBytes = IntOption(options, "tile-bytes", 32);
        int planes = IntOption(options, "planes", 4);
        PlanarLayout layout = PlanarGeometry.ParseLayout(
            options.TryGetValue("layout", out string? layoutText) ? layoutText : "word-interleaved");
        int mapOffset = IntOrHexOption(options, "map", 0, required: true);
        int cols = IntOption(options, "cols", 0, required: true);
        int rows = IntOption(options, "rows", 0, required: true);
        int cellBytes = IntOption(options, "cell", 2);
        int scale = IntOption(options, "scale", 1);
        int tileWidth = IntOrHexOption(options, "tile-width", 0);
        int tileHeight = IntOrHexOption(options, "tile-height", 0);

        if (tileBytes <= 0)
        {
            throw new ArgumentException($"--tile-bytes {tileBytes} is not a positive count");
        }

        if (cols <= 0 || rows <= 0)
        {
            throw new ArgumentException($"--cols {cols} and --rows {rows} must both be positive");
        }

        if (cellBytes is < 1 or > 4)
        {
            throw new ArgumentException($"--cell {cellBytes} is not a cell width in 1..4 bytes");
        }

        if (scale is < 1 or > 16)
        {
            throw new ArgumentException($"--scale {scale} is not a scale in 1..16");
        }

        // The tile's shape comes from the layout the way the decoders read it: a row of a planar
        // bitmap is width / 8 bytes a plane, so tile-bytes / (width x planes / 8) rows. A bare
        // plane-byte-rows tile is one byte a plane a row (8 px wide); a word-interleaved tile is
        // one sixteen-pixel group wide. Both can be overridden by --tile-width/--tile-height.
        int defaultWidth = layout == PlanarLayout.WordInterleaved || layout == PlanarLayout.ContiguousPlanes ? 16 : 8;
        if (tileWidth <= 0)
        {
            tileWidth = defaultWidth;
        }

        if ((tileWidth % 8) != 0)
        {
            throw new ArgumentException($"--tile-width {tileWidth} is not a whole number of bytes (a multiple of 8)");
        }

        int tileStride = tileWidth * planes / 8;
        if (tileStride <= 0 || (tileBytes % tileStride) != 0)
        {
            throw new ArgumentException(
                $"--tile-bytes {tileBytes} is not a whole number of rows for a {tileWidth}-pixel-wide, {planes}-plane tile ({tileStride} bytes a row)");
        }

        if (tileHeight <= 0)
        {
            tileHeight = tileBytes / tileStride;
        }

        var tileGeometry = new PlanarGeometry(tileWidth, tileHeight, planes, layout);
        if (tileGeometry.DataBytes != tileBytes)
        {
            throw new ArgumentException(
                $"a {tileWidth} x {tileHeight} x {planes} {PlanarGeometry.Token(layout)} tile takes {tileGeometry.DataBytes} bytes, not {tileBytes}");
        }

        if (tilesetOffset < 0 || tilesetOffset + tileBytes > bytes.Length)
        {
            throw new ArgumentException(
                $"--tileset {tilesetOffset} leaves no tile of {tileBytes} bytes inside a {bytes.Length}-byte file");
        }

        int tileCount = (bytes.Length - tilesetOffset) / tileBytes;
        int cellCount = cols * rows;
        if (mapOffset < 0 || mapOffset + (cellCount * cellBytes) > bytes.Length)
        {
            throw new ArgumentException(
                $"--map {mapOffset} with {cols} x {rows} cells of {cellBytes} byte(s) runs past the {bytes.Length}-byte file");
        }

        uint fullMask = cellBytes >= 4 ? uint.MaxValue : (uint)((1 << (cellBytes * 8)) - 1);
        uint indexMask = HexOrDecimalOption(options, "index-mask", fullMask);

        var tileIndex = new int[cellCount];
        for (int index = 0; index < cellCount; index++)
        {
            uint value = 0;
            for (int lane = 0; lane < cellBytes; lane++)
            {
                value = (value << 8) | bytes[mapOffset + (index * cellBytes) + lane];
            }

            tileIndex[index] = (int)(value & indexMask);
            if (tileIndex[index] >= tileCount)
            {
                throw new ArgumentException(
                    $"cell ({index % cols},{index / cols}) names tile {tileIndex[index]}; the tileset at {tilesetOffset} holds {tileCount} tile(s) of {tileBytes} bytes");
            }
        }

        int maxIndex = 0;
        foreach (int index in tileIndex)
        {
            maxIndex = Math.Max(maxIndex, index);
        }

        // Read every tile through the asset decoder's own layout rule — never a second decoder.
        TileSet set = Tiles.Decode(bytes, tileWidth, tileHeight, planes, maxIndex + 1, layout, tilesetOffset);

        int width = cols * tileWidth;
        int height = rows * tileHeight;
        var geometry = new PlanarGeometry(width, height, planes, layout);
        Palette palette = PaletteOption(options, geometry.ColourCount);
        var composed = new byte[width * height];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < cols; column++)
            {
                ImmutableArray<byte> tile = set.Tiles[tileIndex[(row * cols) + column]].Indices;
                for (int y = 0; y < tileHeight; y++)
                {
                    tile.AsSpan(y * tileWidth, tileWidth)
                        .CopyTo(composed.AsSpan((((row * tileHeight) + y) * width) + (column * tileWidth)));
                }
            }
        }

        PlanarImage image;
        if (scale == 1)
        {
            image = new PlanarImage(geometry, ImmutableArray.Create(composed), palette);
        }
        else
        {
            var scaledGeometry = new PlanarGeometry(width * scale, height * scale, planes, layout);
            var scaled = new byte[scaledGeometry.Width * scaledGeometry.Height];
            for (int y = 0; y < scaledGeometry.Height; y++)
            {
                for (int x = 0; x < scaledGeometry.Width; x++)
                {
                    scaled[(y * scaledGeometry.Width) + x] = composed[((y / scale) * width) + (x / scale)];
                }
            }

            image = new PlanarImage(scaledGeometry, ImmutableArray.Create(scaled), palette);
        }

        ushort firstWord = HexWordOption(options, "first-word", 0);
        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "map");
        json.Prop("geometry", PlanarScreen.Describe(image.Geometry))
            .Prop("width", image.Geometry.Width).Prop("height", image.Geometry.Height)
            .Prop("planes", image.Geometry.Planes).Prop("layout", PlanarGeometry.Token(layout))
            .Prop("tilesetOffset", tilesetOffset).Prop("tileBytes", tileBytes)
            .Prop("tileWidth", tileWidth).Prop("tileHeight", tileHeight)
            .Prop("tileCount", tileCount).Prop("maxTile", maxIndex)
            .Prop("mapOffset", mapOffset).Prop("cols", cols).Prop("rows", rows)
            .Prop("cell", cellBytes).Prop("indexMask", indexMask)
            .Prop("scale", scale).Prop("firstWord", firstWord.ToString("X4", CultureInfo.InvariantCulture))
            .Prop("indicesSha256", AnalysisHash.Sha256Hex(image.Indices.AsSpan()));
        WritePalette(json, palette, image.Geometry.ColourCount);

        if (options.TryGetValue("png", out string? pngPath))
        {
            var asset = new PictureAsset(firstWord, image);
            byte[] composedBytes = asset.ToBytes();
            byte[] png = asset.ToPng();
            File.WriteAllBytes(pngPath, png);
            PictureAsset back = PictureAsset.FromPng(png);
            byte[] rebuilt = back.ToBytes();
            bool identical = rebuilt.AsSpan().SequenceEqual(composedBytes) && back.Image.Indices.SequenceEqual(image.Indices);
            if (options.ContainsKey("png-roundtrip") && !identical)
            {
                throw new InvalidDataException("assets map: the PNG round trip did not return the composed picture");
            }

            json.BeginObject("png");
            json.Prop("bytes", png.Length)
                .Prop("sha256", AnalysisHash.Sha256Hex(png))
                .Prop("signature", Encoding.ASCII.GetString(png, 1, 3))
                .Prop("width", image.Geometry.Width).Prop("height", image.Geometry.Height)
                .Prop("colourType", "indexed-8")
                .Prop("paletteEntries", image.Geometry.ColourCount)
                .Prop("binaryBytes", composedBytes.Length)
                .Prop("identical", identical);
            json.EndObject();
        }

        if (options.TryGetValue("rows-out", out string? rowsPath))
        {
            string digits = cellBytes == 1 ? "X2" : cellBytes == 2 ? "X4" : cellBytes == 3 ? "X6" : "X8";
            var text = new StringBuilder();
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < cols; column++)
                {
                    if (column > 0)
                    {
                        text.Append(' ');
                    }

                    text.Append(tileIndex[(row * cols) + column].ToString(digits, CultureInfo.InvariantCulture));
                }

                text.Append('\n');
            }

            string rowsText = text.ToString();
            File.WriteAllText(rowsPath, rowsText);
            json.BeginObject("text");
            json.Prop("lines", rows)
                .Prop("bytes", Encoding.UTF8.GetByteCount(rowsText))
                .Prop("sha256", AnalysisHash.Sha256Hex(Encoding.UTF8.GetBytes(rowsText)));
            json.EndObject();
        }

        json.EndObject();
        return json;
    }

    /// <summary>
    /// <c>assets gif &lt;frames-file&gt;</c> (#568): an animated GIF over frames of a longword-row
    /// sprite file — the frame size, the indices of the frames to play (in play order), the palette,
    /// the per-frame delay in centiseconds, the loop count and an optional integer nearest-neighbour
    /// scale. Title-agnostic: no game address, no title constant, no name. The written bytes are
    /// read back through the tree's own reader (<see cref="Gif.Read"/>) and the round trip reported;
    /// <c>--write</c> writes the GIF file, and a round trip that does not return the picture is a refusal.
    /// </summary>
    static JsonOut AssetGif(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int width = IntOption(options, "width", 0, required: true);
        int height = IntOption(options, "height", 0, required: true);
        int planes = IntOption(options, "planes", 4);
        string layout = options.TryGetValue("layout", out string? layoutText) ? layoutText : "longword-row";
        int offset = IntOption(options, "offset", 0);
        int frameBytes = (width / LongwordSpriteSet.WordPixels) * LongwordSpriteSet.BytesPerWordRow * height;
        int count = IntOption(options, "count", 0);
        if (count <= 0)
        {
            if (frameBytes <= 0)
            {
                throw new ArgumentException($"--width {width} is not a whole number of 32-pixel words");
            }

            count = (bytes.Length - offset) / frameBytes;
        }

        if (!options.TryGetValue("frames", out string? frameText))
        {
            throw new ArgumentException("assets gif needs --frames: the frame indices to play, comma separated (e.g. --frames 2,0,2,1)");
        }

        var playOrder = new List<int>();
        foreach (string token in frameText.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string digits = token.Trim();
            string hexDigits = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? digits[2..]
                : digits.StartsWith('$') ? digits[1..]
                : string.Empty;
            bool parsed = hexDigits.Length > 0
                ? int.TryParse(hexDigits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value)
                : int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            if (!parsed)
            {
                throw new ArgumentException($"--frames token '{token}' is not a frame index");
            }

            playOrder.Add(value);
        }

        if (playOrder.Count == 0)
        {
            throw new ArgumentException("--frames names no frame");
        }

        int delay = IntOption(options, "delay", 4);
        int loop = IntOption(options, "loop", 0);
        int transparent = IntOption(options, "transparent", 0);
        int scale = IntOption(options, "scale", 1);

        Palette palette;
        string paletteSource;
        if (options.TryGetValue("palette-file", out string? palettePath))
        {
            byte[] paletteBytes = File.ReadAllBytes(palettePath);
            if (paletteBytes.Length < 32 || (paletteBytes.Length % 2) != 0)
            {
                throw new ArgumentException($"--palette-file carries {paletteBytes.Length} bytes; a 16-entry palette is 32 bytes of big-endian words");
            }

            var words = new ushort[Math.Min(256, paletteBytes.Length / 2)];
            for (int index = 0; index < words.Length; index++)
            {
                words[index] = (ushort)((paletteBytes[index * 2] << 8) | paletteBytes[index * 2 + 1]);
            }

            palette = Palette.FromStWords(words);
            paletteSource = "file";
        }
        else
        {
            palette = PaletteOption(options, 1 << planes);
            paletteSource = options.ContainsKey("palette") ? "words" : "machine-default";
        }

        if (!string.Equals(layout, SpriteLayouts.Token(SpriteLayout.LongwordRow), StringComparison.Ordinal))
        {
            throw new ArgumentException($"assets gif reads {SpriteLayouts.Token(SpriteLayout.LongwordRow)} sprite files, not '{layout}'");
        }

        LongwordSpriteSet set = LongwordSprites.Decode(bytes, width, height, count, offset);
        var frames = new List<GifFrame>(playOrder.Count);
        foreach (int index in playOrder)
        {
            if ((uint)index >= (uint)set.Count)
            {
                throw new ArgumentException($"--frames names frame {index}; the file carries {set.Count} frames");
            }

            frames.Add(new GifFrame(width, height, set.Sprites[index].Indices.AsSpan()));
        }

        var gif = new AnimatedGif(palette, frames, delay, loop, transparent, scale);
        byte[] output = Gif.Write(gif);
        byte[] again = Gif.Write(gif);
        GifReadBack back = Gif.Read(output);

        bool paletteEqual = back.Palette.Length >= palette.Count;
        for (int index = 0; index < Math.Min(back.Palette.Length, palette.Count) && paletteEqual; index++)
        {
            paletteEqual = back.Palette[index] == palette.Colour(index);
        }

        bool framesEqual = back.Frames.Length == gif.Frames.Length;
        for (int index = 0; index < gif.Frames.Length && framesEqual; index++)
        {
            framesEqual = back.Frames[index].SameAs(gif.Frames[index]);
        }

        bool delaysEqual = back.Delays.Length == gif.Frames.Length
                           && back.Delays.All(value => value == gif.DelayCentiseconds);
        bool identical = paletteEqual && framesEqual && delaysEqual
                         && back.Width == gif.Width && back.Height == gif.Height
                         && back.Loop == gif.Loop && back.LoopBlocks == 1
                         && back.TransparentIndex == gif.TransparentIndex && back.EveryFrameTransparent
                         && output.AsSpan().SequenceEqual(again.AsSpan());

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "gif");
        json.Prop("sourceWidth", width).Prop("sourceHeight", height).Prop("planes", planes)
            .Prop("layout", layout).Prop("sourceFrames", set.Count)
            .Prop("width", gif.Width).Prop("height", gif.Height).Prop("scale", gif.Scale);
        json.BeginArray("frames");
        foreach (int index in playOrder)
        {
            json.Value(index);
        }

        json.EndArray();
        json.Prop("frameCount", gif.Frames.Length)
            .Prop("delayCentiseconds", gif.DelayCentiseconds)
            .Prop("loop", gif.Loop)
            .Prop("transparentIndex", gif.TransparentIndex)
            .Prop("paletteSource", paletteSource)
            .Prop("paletteEntries", palette.Count)
            .Prop("bytes", output.Length)
            .Prop("sha256", AnalysisHash.Sha256Hex(output))
            .Prop("signature", Encoding.ASCII.GetString(output, 0, 6));
        json.BeginObject("roundTrip");
        json.Prop("width", back.Width).Prop("height", back.Height)
            .Prop("frames", back.Frames.Length)
            .Prop("delayCentiseconds", back.Delays.Length > 0 ? back.Delays[0] : 0)
            .Prop("loopBlocks", back.LoopBlocks).Prop("loop", back.Loop)
            .Prop("transparentIndex", back.TransparentIndex)
            .Prop("everyFrameTransparent", back.EveryFrameTransparent)
            .Prop("paletteEntries", back.Palette.Length)
            .Prop("paletteEqual", paletteEqual).Prop("framesEqual", framesEqual)
            .Prop("delaysEqual", delaysEqual).Prop("identical", identical)
            .Prop("deterministic", output.AsSpan().SequenceEqual(again.AsSpan()));
        json.EndObject();

        if (options.TryGetValue("write", out string? writePath))
        {
            File.WriteAllBytes(writePath, output);
        }

        json.EndObject();
        return json;
    }

    static int IntOrHexOption(Dictionary<string, string> options, string name, int fallback, bool required = false)
    {
        if (!options.TryGetValue(name, out string? text))
        {
            if (required)
            {
                throw new ArgumentException($"assets needs --{name}");
            }

            return fallback;
        }

        bool hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.StartsWith('$');
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        bool parsed = hex
            ? int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value)
            : int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        if (!parsed)
        {
            throw new ArgumentException($"--{name} '{text}' is not a {(hex ? "hexadecimal" : "decimal")} number");
        }

        return value;
    }

    static uint HexOrDecimalOption(Dictionary<string, string> options, string name, uint fallback)
    {
        if (!options.TryGetValue(name, out string? text))
        {
            return fallback;
        }

        bool hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.StartsWith('$');
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        bool parsed = hex
            ? uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value)
            : uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        if (!parsed)
        {
            throw new ArgumentException($"--{name} '{text}' is not a {(hex ? "hexadecimal" : "decimal")} number");
        }

        return value;
    }
}