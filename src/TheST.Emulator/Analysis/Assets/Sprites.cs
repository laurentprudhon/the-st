using System.Collections.Immutable;
using System.Globalization;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// One masked sprite: its grid shape, one colour index per pixel and whether the pixel is
/// transparent. A masked sprite stores one mask field ahead of the four plane fields of every
/// sixteen-pixel group, and a <b>set</b> mask bit means transparent (the drawing code ANDs the
/// mask, then ORs the planes; <c>research/st-disk-image-analysis.md</c> §6.2). Plane 0 is the
/// colour index's least significant bit.
/// </summary>
public sealed class MaskedSprite
{
    public MaskedSprite(int width, int height, ImmutableArray<byte> indices, ImmutableArray<bool> transparent)
    {
        if (width <= 0 || height <= 0 || (width % 16) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"a masked sprite's rows are groups of sixteen pixels: {width} × {height}");
        }

        if (indices.Length != width * height || transparent.Length != width * height)
        {
            throw new ArgumentException($"a {width} × {height} sprite needs {width * height} pixel cells", nameof(indices));
        }

        Width = width;
        Height = height;
        Indices = indices;
        Transparent = transparent;
    }

    public int Width { get; }
    public int Height { get; }
    public ImmutableArray<byte> Indices { get; }
    public ImmutableArray<bool> Transparent { get; }

    /// <summary>The colour index at a pixel; transparent pixels carry index 0.</summary>
    public byte IndexAt(int x, int y) => Indices[(y * Width) + x];

    /// <summary>Whether the pixel is transparent (its mask bit was set).</summary>
    public bool IsTransparent(int x, int y) => Transparent[(y * Width) + x];

    /// <summary>The number of transparent pixels in the sprite.</summary>
    public int TransparentCount
    {
        get
        {
            int count = 0;
            foreach (bool transparent in Transparent)
            {
                if (transparent)
                {
                    count++;
                }
            }

            return count;
        }
    }
}

/// <summary>
/// A masked sprite set as one typed structure: the grid shape, the group width (sixteen pixels) and
/// the field layout — five 16-bit fields a group (mask, plane 0, plane 1, plane 2, plane 3), field 0
/// the mask. Sprites are stored one after another, each <see cref="SpriteBytes"/> long.
/// </summary>
public sealed class MaskedSpriteSet
{
    /// <summary>The pixels a group covers:</summary>
    public const int GroupPixels = 16;

    /// <summary>The big-endian words a group carries: mask, plane 0, 1, 2, 3.</summary>
    public const int FieldsPerGroup = 5;

    /// <summary>The bytes a group carries: five 16-bit fields.</summary>
    public const int BytesPerGroup = FieldsPerGroup * 2;

    public MaskedSpriteSet(int width, int height, ImmutableArray<MaskedSprite> sprites)
    {
        if (width <= 0 || height <= 0 || (width % GroupPixels) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"a masked sprite set's rows are groups of {GroupPixels} pixels: {width} × {height}");
        }

        Width = width;
        Height = height;
        Sprites = sprites;
    }

    public int Width { get; }
    public int Height { get; }
    public int Count => Sprites.Length;
    public ImmutableArray<MaskedSprite> Sprites { get; }

    /// <summary>The bytes one sprite takes: groups a row × five fields a group × two bytes × rows.</summary>
    public int SpriteBytes => GroupsPerRow * BytesPerGroup * Height;

    /// <summary>The sixteen-pixel groups a row carries.</summary>
    public int GroupsPerRow => Width / GroupPixels;

    /// <summary>The bytes the whole set takes.</summary>
    public int DataBytes => SpriteBytes * Sprites.Length;
}

/// <summary>The masked-sprite codec: five-field groups with the mask first, a set bit transparent.</summary>
public static class MaskedSprites
{
    /// <summary>
    /// Decode <paramref name="count"/> masked sprites of <paramref name="width"/> ×
    /// <paramref name="height"/> from <paramref name="source"/> at <paramref name="offset"/>.
    /// Each group is mask, plane 0, plane 1, plane 2, plane 3 — big-endian 16-bit words; a set mask
    /// bit is transparent and its index is recorded 0.
    /// </summary>
    public static MaskedSpriteSet Decode(
        ReadOnlySpan<byte> source, int width, int height, int count, int offset = 0)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "a sprite set needs at least one sprite");
        }

        if (width <= 0 || height <= 0 || (width % MaskedSpriteSet.GroupPixels) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"a masked sprite's rows are groups of {MaskedSpriteSet.GroupPixels} pixels: {width} × {height}");
        }

        int groupsPerRow = width / MaskedSpriteSet.GroupPixels;
        int spriteBytes = groupsPerRow * MaskedSpriteSet.BytesPerGroup * height;
        if (offset < 0 || offset + (spriteBytes * count) > source.Length)
        {
            throw new ArgumentException($"the sprite set needs {spriteBytes * count} bytes at offset {offset}; the source carries {source.Length}", nameof(source));
        }

        var sprites = ImmutableArray.CreateBuilder<MaskedSprite>(count);
        for (int spriteIndex = 0; spriteIndex < count; spriteIndex++)
        {
            int spriteStart = offset + (spriteIndex * spriteBytes);
            var indices = ImmutableArray.CreateBuilder<byte>(width * height);
            var transparent = ImmutableArray.CreateBuilder<bool>(width * height);

            for (int y = 0; y < height; y++)
            {
                int lineStart = spriteStart + (y * groupsPerRow * MaskedSpriteSet.BytesPerGroup);
                for (int group = 0; group < groupsPerRow; group++)
                {
                    int groupOffset = lineStart + (group * MaskedSpriteSet.BytesPerGroup);
                    int mask = ReadWord(source, groupOffset);
                    int plane0 = ReadWord(source, groupOffset + 2);
                    int plane1 = ReadWord(source, groupOffset + 4);
                    int plane2 = ReadWord(source, groupOffset + 6);
                    int plane3 = ReadWord(source, groupOffset + 8);

                    for (int pixel = 0; pixel < MaskedSpriteSet.GroupPixels; pixel++)
                    {
                        int bit = 15 - pixel;
                        bool clear = ((mask >> bit) & 1) != 0;
                        transparent.Add(clear);
                        if (clear)
                        {
                            indices.Add(0);
                            continue;
                        }

                        int index = (((plane0 >> bit) & 1) << 0)
                                    | (((plane1 >> bit) & 1) << 1)
                                    | (((plane2 >> bit) & 1) << 2)
                                    | (((plane3 >> bit) & 1) << 3);
                        indices.Add((byte)index);
                    }
                }
            }

            sprites.Add(new MaskedSprite(width, height, indices.MoveToImmutable(), transparent.MoveToImmutable()));
        }

        return new MaskedSpriteSet(width, height, sprites.MoveToImmutable());
    }

    /// <summary>Encode a masked sprite set back into its five-field groups.</summary>
    public static byte[] Encode(MaskedSpriteSet set)
    {
        ArgumentNullException.ThrowIfNull(set);

        int width = set.Width;
        int height = set.Height;
        int groupsPerRow = set.GroupsPerRow;
        byte[] bytes = new byte[set.DataBytes];
        Span<ushort> fields = stackalloc ushort[MaskedSpriteSet.FieldsPerGroup];

        for (int spriteIndex = 0; spriteIndex < set.Count; spriteIndex++)
        {
            MaskedSprite sprite = set.Sprites[spriteIndex];
            int spriteStart = spriteIndex * set.SpriteBytes;

            for (int y = 0; y < height; y++)
            {
                int lineStart = spriteStart + (y * groupsPerRow * MaskedSpriteSet.BytesPerGroup);
                for (int group = 0; group < groupsPerRow; group++)
                {
                    int groupOffset = lineStart + (group * MaskedSpriteSet.BytesPerGroup);
                    fields.Clear();

                    for (int pixel = 0; pixel < MaskedSpriteSet.GroupPixels; pixel++)
                    {
                        int x = (group * MaskedSpriteSet.GroupPixels) + pixel;
                        int bit = 15 - pixel;
                        if (sprite.IsTransparent(x, y))
                        {
                            fields[0] |= (ushort)(1 << bit);
                            continue;
                        }

                        int index = sprite.IndexAt(x, y);
                        for (int plane = 0; plane < 4; plane++)
                        {
                            if (((index >> plane) & 1) != 0)
                            {
                                fields[1 + plane] |= (ushort)(1 << bit);
                            }
                        }
                    }

                    for (int field = 0; field < MaskedSpriteSet.FieldsPerGroup; field++)
                    {
                        bytes[groupOffset + (field * 2)] = (byte)(fields[field] >> 8);
                        bytes[groupOffset + (field * 2) + 1] = (byte)fields[field];
                    }
                }
            }
        }

        return bytes;
    }

    static int ReadWord(ReadOnlySpan<byte> source, int offset) =>
        (source[offset] << 8) | source[offset + 1];
}

/// <summary>One tile: its grid shape and one colour index per pixel.</summary>
public sealed class Tile
{
    public Tile(int width, int height, ImmutableArray<byte> indices)
    {
        if (indices.Length != width * height)
        {
            throw new ArgumentException($"a {width} × {height} tile needs {width * height} pixel cells", nameof(indices));
        }

        Width = width;
        Height = height;
        Indices = indices;
    }

    public int Width { get; }
    public int Height { get; }
    public ImmutableArray<byte> Indices { get; }

    /// <summary>The colour index at a pixel.</summary>
    public byte IndexAt(int x, int y) => Indices[(y * Width) + x];
}

/// <summary>
/// A tile set: tiles of one shape, one planar layout, one plane count — stored as consecutive
/// planar images (<see cref="PlanarGeometry"/> per tile).
/// </summary>
public sealed class TileSet
{
    public TileSet(int width, int height, int planes, PlanarLayout layout, ImmutableArray<Tile> tiles)
    {
        Geometry = new PlanarGeometry(width, height, planes, layout);
        Tiles = tiles;
    }

    public int Width => Geometry.Width;
    public int Height => Geometry.Height;
    public int Planes => Geometry.Planes;
    public PlanarLayout Layout => Geometry.Layout;
    public PlanarGeometry Geometry { get; }
    public ImmutableArray<Tile> Tiles { get; }
    public int Count => Tiles.Length;
    public int TileBytes => Geometry.DataBytes;
    public int DataBytes => TileBytes * Tiles.Length;
}

/// <summary>The tile codec: consecutive planar images in the layout the tile set names.</summary>
public static class Tiles
{
    /// <summary>The columns a tile sheet is laid out in: up to sixteen tiles a row (#485).</summary>
    public const int SheetColumns = 16;

    /// <summary>
    /// Decode <paramref name="count"/> tiles from <paramref name="source"/> at
    /// <paramref name="offset"/>. Each tile is a planar image of <paramref name="width"/> ×
    /// <paramref name="height"/> at <paramref name="planes"/> planes in <paramref name="layout"/>.
    /// </summary>
    public static TileSet Decode(
        ReadOnlySpan<byte> source, int width, int height, int planes, int count, PlanarLayout layout, int offset = 0)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "a tile set needs at least one tile");
        }

        var geometry = new PlanarGeometry(width, height, planes, layout);
        if (offset < 0 || offset + (geometry.DataBytes * count) > source.Length)
        {
            throw new ArgumentException($"the tile set needs {geometry.DataBytes * count} bytes at offset {offset}; the source carries {source.Length}", nameof(source));
        }

        Palette palette = ColourCountPalette(geometry.ColourCount);
        var tiles = ImmutableArray.CreateBuilder<Tile>(count);
        for (int index = 0; index < count; index++)
        {
            PlanarImage image = PlanarScreen.Decode(source, geometry, palette, offset + (index * geometry.DataBytes));
            tiles.Add(new Tile(width, height, image.Indices));
        }

        return new TileSet(width, height, planes, layout, tiles.MoveToImmutable());
    }

    /// <summary>Encode a tile set back into its consecutive planar images.</summary>
    public static byte[] Encode(TileSet set)
    {
        ArgumentNullException.ThrowIfNull(set);

        byte[] bytes = new byte[set.DataBytes];
        Palette palette = ColourCountPalette(set.Geometry.ColourCount);
        for (int index = 0; index < set.Count; index++)
        {
            var image = new PlanarImage(set.Geometry, set.Tiles[index].Indices, palette);
            byte[] tileBytes = PlanarScreen.Encode(image);
            Buffer.BlockCopy(tileBytes, 0, bytes, index * set.TileBytes, tileBytes.Length);
        }

        return bytes;
    }

    static Palette ColourCountPalette(int colourCount)
    {
        var words = new ushort[Math.Max(colourCount, 1)];
        return Palette.FromStWords(words);
    }

    /// <summary>
    /// The sheet a tile set composes into: tiles row-major in a grid of up to
    /// <see cref="SheetColumns"/> columns, each tile its own width × height block, cells past the
    /// last tile left at index 0. The partition rule travels beside the picture in the PNG's
    /// metadata (<see cref="SheetRule"/>), so the PNG alone rebuilds the tile bytes (#485).
    /// </summary>
    public static PlanarImage ToSheet(TileSet set, Palette? palette = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (set.Count == 0)
        {
            throw new ArgumentException("a tile sheet needs at least one tile", nameof(set));
        }

        int columns = Math.Min(set.Count, SheetColumns);
        int rows = (set.Count + columns - 1) / columns;
        int width = columns * set.Width;
        int height = rows * set.Height;
        var geometry = new PlanarGeometry(width, height, set.Planes, set.Layout);
        Palette use = palette ?? ColourCountPalette(geometry.ColourCount);
        if (use.Count < geometry.ColourCount)
        {
            throw new ArgumentException($"the palette carries {use.Count} entries for a {geometry.ColourCount}-colour sheet", nameof(palette));
        }

        var indices = new byte[width * height];
        for (int index = 0; index < set.Count; index++)
        {
            int column = index % columns;
            int row = index / columns;
            ImmutableArray<byte> tile = set.Tiles[index].Indices;
            for (int y = 0; y < set.Height; y++)
            {
                tile.AsSpan(y * set.Width, set.Width)
                    .CopyTo(indices.AsSpan(((row * set.Height) + y) * width + (column * set.Width)));
            }
        }

        return new PlanarImage(geometry, ImmutableArray.Create(indices), use);
    }

    /// <summary>The composition rule written into a tile sheet's PNG metadata.</summary>
    public static string SheetRule(TileSet set) =>
        string.Create(CultureInfo.InvariantCulture,
            $"tiles,{set.Width},{set.Height},{set.Count},{PlanarGeometry.Token(set.Layout)}");

    /// <summary>
    /// Partition a sheet picture back into the tile set its <see cref="SheetRule"/> names — the
    /// inverse of <see cref="ToSheet"/>, reading the tile shape, count and layout from the PNG's
    /// own metadata rather than from a caller's constant.
    /// </summary>
    public static TileSet FromSheet(PictureAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        string rule = asset.Sheet ?? throw new InvalidDataException("the PNG carries no sheet rule — it is not a tile sheet");
        string[] parts = rule.Split(',');
        if (parts.Length != 5 || parts[0] != "tiles")
        {
            throw new InvalidDataException($"the sheet rule '{rule}' is not tiles,width,height,count,layout");
        }

        int width = int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture);
        int height = int.Parse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture);
        int count = int.Parse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture);
        PlanarLayout layout = PlanarGeometry.ParseLayout(parts[4]);
        PlanarGeometry sheet = asset.Image.Geometry;
        if (width <= 0 || height <= 0 || count <= 0 || (sheet.Width % width) != 0 || (sheet.Height % height) != 0)
        {
            throw new InvalidDataException($"the sheet rule '{rule}' does not divide the {sheet.Width} × {sheet.Height} picture");
        }

        int columns = sheet.Width / width;
        int rows = sheet.Height / height;
        if (count > columns * rows)
        {
            throw new InvalidDataException($"the sheet rule '{rule}' names {count} tiles for a {columns} × {rows} grid");
        }

        var tiles = ImmutableArray.CreateBuilder<Tile>(count);
        for (int index = 0; index < count; index++)
        {
            int column = index % columns;
            int row = index / columns;
            var cell = ImmutableArray.CreateBuilder<byte>(width * height);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    cell.Add(asset.Image.Indices[(((row * height) + y) * sheet.Width) + (column * width) + x]);
                }
            }

            tiles.Add(new Tile(width, height, cell.MoveToImmutable()));
        }

        return new TileSet(width, height, sheet.Planes, layout, tiles.MoveToImmutable());
    }
}
