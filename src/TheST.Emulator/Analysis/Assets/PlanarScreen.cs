using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Debugger;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>How an ST bitmap's bitplanes are laid out in memory.</summary>
public enum PlanarLayout
{
    /// <summary>
    /// The screen's own layout: for every group of sixteen pixels the word of plane 0, then plane 1,
    /// plane 2, plane 3 (word-interleaved; 32 000 bytes for a 320 × 200 screen at four planes).
    /// </summary>
    WordInterleaved,

    /// <summary>
    /// The asset layout: plane 0's bytes for the whole picture, then plane 1's, and so on
    /// (contiguous planes; the same fact, four blocks instead of one interleaved stream).
    /// </summary>
    ContiguousPlanes,

    /// <summary>
    /// Row-interleaved plane bytes: every row carries plane 0's bytes, then plane 1's, up to
    /// plane <c>Planes - 1</c>, each plane <c>Width / 8</c> bytes long — bit 7 of a byte is the
    /// leftmost pixel of its eight-pixel group and plane 0 is the colour index's least significant
    /// bit (#485). The 8 × 8 four-plane tile shape — 32 bytes, eight rows of four plane bytes —
    /// is the width-8 instance; the layout generalises to any width that is a multiple of 8.
    /// </summary>
    PlaneByteRows,
}

/// <summary>
/// The shape of a planar bitmap — width, height, plane count and layout as data, not constants
/// buried in a loop. <see cref="StrideBytes"/>, <see cref="PlaneBytes"/> and <see cref="DataBytes"/>
/// are derived from them.
/// </summary>
public readonly record struct PlanarGeometry
{
    public PlanarGeometry(int width, int height, int planes, PlanarLayout layout)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"a planar geometry needs a positive size: {width} × {height}");
        }

        if (planes is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(planes), $"an ST planar bitmap has 1 to 4 planes: {planes}");
        }

        if (layout == PlanarLayout.WordInterleaved && (width % 16) != 0)
        {
            throw new ArgumentException($"word-interleaved planes pack sixteen pixels a group: width {width} is not a multiple of 16", nameof(width));
        }

        if ((width % 8) != 0)
        {
            throw new ArgumentException($"a planar bitmap's rows are whole bytes: width {width} is not a multiple of 8", nameof(width));
        }

        Width = width;
        Height = height;
        Planes = planes;
        Layout = layout;
    }

    public int Width { get; }
    public int Height { get; }
    public int Planes { get; }
    public PlanarLayout Layout { get; }

    /// <summary>The colours the plane count indexes: 2, 4, 16 — or 256 for a hypothetical 8-plane map.</summary>
    public int ColourCount => 1 << Planes;

    /// <summary>The bytes one plane of one row takes: width / 8.</summary>
    public int RowBytes => Width / 8;

    /// <summary>The bytes one row takes in the layout.</summary>
    public int StrideBytes => RowBytes * Planes;

    /// <summary>The bytes one plane takes for the whole picture.</summary>
    public int PlaneBytes => RowBytes * Height;

    /// <summary>The bytes the whole picture takes.</summary>
    public int DataBytes => StrideBytes * Height;

    /// <summary>The ST screen's low-resolution shape: 320 × 200, four planes, sixteen colours.</summary>
    public static PlanarGeometry Low(PlanarLayout layout = PlanarLayout.WordInterleaved) => new(320, 200, 4, layout);

    /// <summary>The ST screen's medium-resolution shape: 640 × 200, two planes, four colours.</summary>
    public static PlanarGeometry Medium(PlanarLayout layout = PlanarLayout.WordInterleaved) => new(640, 200, 2, layout);

    /// <summary>The ST screen's monochrome shape: 640 × 400, one plane, two colours.</summary>
    public static PlanarGeometry Mono(PlanarLayout layout = PlanarLayout.WordInterleaved) => new(640, 400, 1, layout);

    /// <summary>The layout's token: <c>word-interleaved</c>, <c>contiguous-planes</c> or <c>plane-byte-rows</c>.</summary>
    public static string Token(PlanarLayout layout) => layout switch
    {
        PlanarLayout.ContiguousPlanes => "contiguous-planes",
        PlanarLayout.PlaneByteRows => "plane-byte-rows",
        _ => "word-interleaved"
    };

    /// <summary>Parse a layout token (accepting <c>interleaved</c> as the word-interleaved spelling).</summary>
    public static PlanarLayout ParseLayout(string text) => text switch
    {
        "word-interleaved" or "interleaved" => PlanarLayout.WordInterleaved,
        "contiguous-planes" or "contiguous" => PlanarLayout.ContiguousPlanes,
        "plane-byte-rows" => PlanarLayout.PlaneByteRows,
        _ => throw new ArgumentException($"unknown planar layout '{text}'; expected word-interleaved, contiguous-planes or plane-byte-rows")
    };
}

/// <summary>
/// A decoded planar picture: its geometry, its colour indices (row-major, <c>y * Width + x</c>) and
/// the palette the indices resolve through. The index grid is the picture; the palette is kept
/// beside it so the same indices can be rendered against another word format without a re-decode.
/// </summary>
public sealed class PlanarImage
{
    public PlanarImage(PlanarGeometry geometry, ImmutableArray<byte> indices, Palette palette)
    {
        if (indices.Length != geometry.Width * geometry.Height)
        {
            throw new ArgumentException($"the index grid is {indices.Length} bytes where {geometry.Width} × {geometry.Height} = {geometry.Width * geometry.Height} pixels need one each", nameof(indices));
        }

        foreach (byte index in indices)
        {
            if (index >= geometry.ColourCount)
            {
                throw new ArgumentException($"index {index} is outside the {geometry.ColourCount} colours a {geometry.Planes}-plane picture carries", nameof(indices));
            }
        }

        Geometry = geometry;
        Indices = indices;
        Palette = palette;
    }

    /// <summary>The picture's shape and layout.</summary>
    public PlanarGeometry Geometry { get; }

    /// <summary>The colour indices, row-major.</summary>
    public ImmutableArray<byte> Indices { get; }

    /// <summary>The palette the indices resolve through.</summary>
    public Palette Palette { get; }

    /// <summary>The colour index at a pixel (x from the left, y from the top).</summary>
    public byte IndexAt(int x, int y)
    {
        if ((uint)x >= (uint)Geometry.Width || (uint)y >= (uint)Geometry.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"({x}, {y}) is outside {Geometry.Width} × {Geometry.Height}");
        }

        return Indices[(y * Geometry.Width) + x];
    }

    /// <summary>The palette entry the pixel's index names.</summary>
    public PaletteEntry PaletteAt(int x, int y) => Palette[IndexAt(x, y)];

    /// <summary>The colour the machine paints for a pixel (the STE 12-bit word expanded to 8 bits).</summary>
    public Rgb24 ColourAt(int x, int y) => PaletteAt(x, y).Colour;

    /// <summary>The picture in the planar bytes its geometry names (the decoder's inverse).</summary>
    public byte[] ToBytes() => PlanarScreen.Encode(this);
}

/// <summary>
/// The planar bitmap codec: ST screen layout (word-interleaved, plane 0 the colour index's least
/// significant bit) and the contiguous-plane asset layout, plus the decode of the live screen from
/// the debugger's views.
/// </summary>
public static class PlanarScreen
{
    /// <summary>
    /// Decode <paramref name="geometry"/>'s picture from <paramref name="source"/> at
    /// <paramref name="offset"/> in the layout the geometry names. Plane 0 is the colour index's
    /// least significant bit; a group's words are big-endian.
    /// </summary>
    public static PlanarImage Decode(
        ReadOnlySpan<byte> source, PlanarGeometry geometry, Palette palette, int offset = 0)
    {
        if (palette.Count < geometry.ColourCount)
        {
            throw new ArgumentException($"the palette carries {palette.Count} entries for a {geometry.ColourCount}-colour picture", nameof(palette));
        }

        if (offset < 0 || offset + geometry.DataBytes > source.Length)
        {
            throw new ArgumentException($"the planar picture needs {geometry.DataBytes} bytes at offset {offset}; the source carries {source.Length}", nameof(source));
        }

        int width = geometry.Width;
        int height = geometry.Height;
        int planes = geometry.Planes;
        int rowBytes = geometry.RowBytes;
        int planeBytes = geometry.PlaneBytes;
        var indices = ImmutableArray.CreateBuilder<byte>(width * height);

        for (int y = 0; y < height; y++)
        {
            if (geometry.Layout == PlanarLayout.WordInterleaved)
            {
                int lineStart = offset + (y * geometry.StrideBytes);
                for (int group = 0; group < width / 16; group++)
                {
                    int groupOffset = lineStart + (group * planes * 2);
                    for (int pixel = 0; pixel < 16; pixel++)
                    {
                        int bit = 15 - pixel;
                        int index = 0;
                        for (int plane = 0; plane < planes; plane++)
                        {
                            int wordOffset = groupOffset + (plane * 2);
                            int word = (source[wordOffset] << 8) | source[wordOffset + 1];
                            if (((word >> bit) & 1) != 0)
                            {
                                index |= 1 << plane;
                            }
                        }

                        indices.Add((byte)index);
                    }
                }
            }
            else if (geometry.Layout == PlanarLayout.PlaneByteRows)
            {
                int lineStart = offset + (y * geometry.StrideBytes);
                for (int x = 0; x < width; x++)
                {
                    int byteIndex = x >> 3;
                    int bit = 7 - (x & 7);
                    int index = 0;
                    for (int plane = 0; plane < planes; plane++)
                    {
                        int at = lineStart + (plane * rowBytes) + byteIndex;
                        if (((source[at] >> bit) & 1) != 0)
                        {
                            index |= 1 << plane;
                        }
                    }

                    indices.Add((byte)index);
                }
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    int byteIndex = x >> 3;
                    int bit = 7 - (x & 7);
                    int index = 0;
                    for (int plane = 0; plane < planes; plane++)
                    {
                        int at = offset + (plane * planeBytes) + (y * rowBytes) + byteIndex;
                        if (((source[at] >> bit) & 1) != 0)
                        {
                            index |= 1 << plane;
                        }
                    }

                    indices.Add((byte)index);
                }
            }
        }

        return new PlanarImage(geometry, indices.MoveToImmutable(), palette);
    }

    /// <summary>Encode a decoded picture back into the planar bytes its geometry names.</summary>
    public static byte[] Encode(PlanarImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        PlanarGeometry geometry = image.Geometry;
        int width = geometry.Width;
        int height = geometry.Height;
        int planes = geometry.Planes;
        int rowBytes = geometry.RowBytes;
        int planeBytes = geometry.PlaneBytes;
        var bytes = new byte[geometry.DataBytes];
        ImmutableArray<byte> indices = image.Indices;

        for (int y = 0; y < height; y++)
        {
            if (geometry.Layout == PlanarLayout.WordInterleaved)
            {
                int lineStart = y * geometry.StrideBytes;
                for (int group = 0; group < width / 16; group++)
                {
                    int groupOffset = lineStart + (group * planes * 2);
                    for (int pixel = 0; pixel < 16; pixel++)
                    {
                        int bit = 15 - pixel;
                        int index = indices[(y * width) + (group * 16) + pixel];
                        for (int plane = 0; plane < planes; plane++)
                        {
                            if (((index >> plane) & 1) == 0)
                            {
                                continue;
                            }

                            int wordOffset = groupOffset + (plane * 2);
                            int word = (bytes[wordOffset] << 8) | bytes[wordOffset + 1];
                            word |= 1 << bit;
                            bytes[wordOffset] = (byte)(word >> 8);
                            bytes[wordOffset + 1] = (byte)word;
                        }
                    }
                }
            }
            else if (geometry.Layout == PlanarLayout.PlaneByteRows)
            {
                int lineStart = y * geometry.StrideBytes;
                for (int x = 0; x < width; x++)
                {
                    int index = indices[(y * width) + x];
                    int byteIndex = x >> 3;
                    int bit = 7 - (x & 7);
                    for (int plane = 0; plane < planes; plane++)
                    {
                        if (((index >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        bytes[lineStart + (plane * rowBytes) + byteIndex] |= (byte)(1 << bit);
                    }
                }
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    int index = indices[(y * width) + x];
                    int byteIndex = x >> 3;
                    int bit = 7 - (x & 7);
                    for (int plane = 0; plane < planes; plane++)
                    {
                        if (((index >> plane) & 1) == 0)
                        {
                            continue;
                        }

                        bytes[(plane * planeBytes) + (y * rowBytes) + byteIndex] |= (byte)(1 << bit);
                    }
                }
            }
        }

        return bytes;
    }

    /// <summary>
    /// Decode the live screen from the debugger's views: the bytes at the video base
    /// (<see cref="MemoryView.ScreenBase"/> unless <paramref name="screenBase"/> says otherwise),
    /// the geometry from the Shifter's mode, the palette from the latches
    /// (<see cref="VideoView.Palette"/>), in the screen's own word-interleaved layout. This is the
    /// path the committed tube face is compared against.
    /// </summary>
    public static PlanarImage FromView(VideoView video, MemoryView memory, uint? screenBase = null)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(memory);

        ScreenMode mode = video.Mode;
        PlanarGeometry geometry = mode switch
        {
            ScreenMode.Medium => PlanarGeometry.Medium(),
            ScreenMode.Mono => PlanarGeometry.Mono(),
            _ => PlanarGeometry.Low()
        };

        var latches = ImmutableArray.CreateBuilder<ushort>(16);
        for (int index = 0; index < 16; index++)
        {
            latches.Add(video.Palette(index));
        }

        Palette palette = Palette.FromLatches(latches.MoveToImmutable());
        uint baseAddress = screenBase ?? memory.ScreenBase;
        byte[] data = memory.Dump(baseAddress, geometry.DataBytes);
        return Decode(data, geometry, palette);
    }

    /// <summary>Describe a geometry as the CLI's stable token: <c>320x200x4 word-interleaved</c>.</summary>
    public static string Describe(PlanarGeometry geometry) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{geometry.Width}x{geometry.Height}x{geometry.Planes} {PlanarGeometry.Token(geometry.Layout)}");
}
