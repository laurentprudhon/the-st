using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace TheST.Emulator.Analysis.Guide;

/// <summary>
/// One 8-bit truecolour picture held as three bytes per pixel, row-major — the format of the
/// guide's per-screen maps (<c>map_NN.png</c>: colour type 2, bit depth 8, no palette chunk),
/// which the tree's indexed <see cref="TheST.Emulator.Analysis.Assets.Png"/> codec refuses. Read
/// and written here over <see cref="System.IO.Compression"/> (the shared framework's DEFLATE, no
/// package): every chunk's CRC validated, the scanlines unfiltered (filters 0–4), filter 0 on write.
/// </summary>
public sealed class RgbImage
{
    /// <summary>The eight PNG signature bytes.</summary>
    public static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Bytes per pixel: three (8-bit RGB), no alpha.</summary>
    public const int Channels = 3;

    const byte BitDepth = 8;
    const byte ColourTypeRgb = 2;

    static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>One picture: <paramref name="width"/> × <paramref name="height"/> RGB pixels, row-major.</summary>
    public RgbImage(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException($"a picture needs a positive size; got {width} × {height}");
        }

        if (pixels.Length != width * height * Channels)
        {
            throw new ArgumentException($"a {width} × {height} RGB picture needs {width * height * Channels} bytes; got {pixels.Length}");
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The pixels, three bytes a pixel, row-major.</summary>
    public byte[] Pixels { get; }

    /// <summary>The pixel at (<paramref name="x"/>, <paramref name="y"/>), red first.</summary>
    public (byte R, byte G, byte B) At(int x, int y)
    {
        int at = ((y * Width) + x) * Channels;
        return (Pixels[at], Pixels[at + 1], Pixels[at + 2]);
    }

    /// <summary>Set the pixel at (<paramref name="x"/>, <paramref name="y"/>) when it lies on the canvas.</summary>
    public void Set(int x, int y, byte r, byte g, byte b)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return;
        }

        int at = ((y * Width) + x) * Channels;
        Pixels[at] = r;
        Pixels[at + 1] = g;
        Pixels[at + 2] = b;
    }

    /// <summary>Fill an axis-aligned rectangle with one colour, clipped to the canvas.</summary>
    public void Fill(int x, int y, int width, int height, byte r, byte g, byte b)
    {
        int left = Math.Max(0, x);
        int top = Math.Max(0, y);
        int right = Math.Min(Width, x + width);
        int bottom = Math.Min(Height, y + height);
        for (int row = top; row < bottom; row++)
        {
            for (int column = left; column < right; column++)
            {
                Set(column, row, r, g, b);
            }
        }
    }

    /// <summary>Draw a one-pixel rectangle outline on the rectangle's own outermost pixels, clipped to the canvas.</summary>
    public void Stroke(int x, int y, int width, int height, byte r, byte g, byte b)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        Fill(x, y, width, 1, r, g, b);
        Fill(x, y + height - 1, width, 1, r, g, b);
        Fill(x, y, 1, height, r, g, b);
        Fill(x + width - 1, y, 1, height, r, g, b);
    }

    /// <summary>Copy <paramref name="source"/>'s pixels onto this canvas at (<paramref name="x"/>, <paramref name="y"/>), clipped.</summary>
    public void Blit(RgbImage source, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(source);
        for (int row = 0; row < source.Height; row++)
        {
            int targetRow = y + row;
            if (targetRow < 0 || targetRow >= Height)
            {
                continue;
            }

            for (int column = 0; column < source.Width; column++)
            {
                int targetColumn = x + column;
                if (targetColumn < 0 || targetColumn >= Width)
                {
                    continue;
                }

                int from = ((row * source.Width) + column) * Channels;
                int at = ((targetRow * Width) + targetColumn) * Channels;
                Pixels[at] = source.Pixels[from];
                Pixels[at + 1] = source.Pixels[from + 1];
                Pixels[at + 2] = source.Pixels[from + 2];
            }
        }
    }

    /// <summary>The picture as an 8-bit RGB PNG: IHDR, IDAT (filter 0, deflate), IEND — deterministic bytes.</summary>
    public byte[] ToPng()
    {
        using var output = new MemoryStream();
        output.Write(Signature);

        Span<byte> ihdr = stackalloc byte[13];
        WriteU32(ihdr[0..4], (uint)Width);
        WriteU32(ihdr[4..8], (uint)Height);
        ihdr[8] = BitDepth;
        ihdr[9] = ColourTypeRgb;
        ihdr[10] = 0;   // deflate
        ihdr[11] = 0;   // adaptive filtering
        ihdr[12] = 0;   // no interlace
        WriteChunk(output, "IHDR", ihdr);

        int rowBytes = Width * Channels;
        byte[] scanlines = new byte[(rowBytes + 1) * Height];
        for (int y = 0; y < Height; y++)
        {
            int at = y * (rowBytes + 1);
            scanlines[at] = 0;   // filter: None
            Buffer.BlockCopy(Pixels, y * rowBytes, scanlines, at + 1, rowBytes);
        }

        byte[] compressed;
        using (var compressedStream = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressedStream, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(scanlines);
            }

            compressed = compressedStream.ToArray();
        }

        WriteChunk(output, "IDAT", compressed);
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    /// <summary>
    /// Read an 8-bit RGB PNG (colour type 2, bit depth 8, non-interlaced, deflate): validate the
    /// signature and every chunk's CRC, inflate and unfilter the scanlines (filters 0–4), and
    /// return the pixels. Any other PNG — indexed, grey, alpha, interlaced — is refused by name.
    /// </summary>
    public static RgbImage Read(ReadOnlySpan<byte> png)
    {
        if (png.Length < Signature.Length || !png[..Signature.Length].SequenceEqual(Signature))
        {
            throw new InvalidDataException("not a PNG: the eight-byte signature is absent");
        }

        int at = Signature.Length;
        int width = 0;
        int height = 0;
        bool sawHeader = false;
        bool sawEnd = false;
        using var idat = new MemoryStream();

        while (at + 12 <= png.Length)
        {
            int length = (int)ReadU32(png.Slice(at, 4));
            if (length < 0 || at + 12 + length > png.Length)
            {
                throw new InvalidDataException($"a PNG chunk at offset {at} claims {length} bytes beyond the file");
            }

            string type = Encoding.ASCII.GetString(png.Slice(at + 4, 4));
            ReadOnlySpan<byte> data = png.Slice(at + 8, length);
            uint storedCrc = ReadU32(png.Slice(at + 8 + length, 4));
            uint computedCrc = Crc32(png.Slice(at + 4, 4 + length));
            if (storedCrc != computedCrc)
            {
                throw new InvalidDataException($"the PNG chunk '{type}' at offset {at} fails its CRC: {storedCrc.ToString("X8", CultureInfo.InvariantCulture)} stored, {computedCrc.ToString("X8", CultureInfo.InvariantCulture)} computed");
            }

            switch (type)
            {
                case "IHDR":
                    if (length != 13)
                    {
                        throw new InvalidDataException($"IHDR is {length} bytes, not 13");
                    }

                    width = (int)ReadU32(data[0..4]);
                    height = (int)ReadU32(data[4..8]);
                    if (width <= 0 || height <= 0)
                    {
                        throw new InvalidDataException($"IHDR claims a {width} × {height} picture");
                    }

                    if (data[8] != BitDepth || data[9] != ColourTypeRgb || data[10] != 0 || data[11] != 0 || data[12] != 0)
                    {
                        throw new InvalidDataException($"this reader wants an 8-bit RGB deflate PNG: bit depth {data[8]}, colour type {data[9]}, compression {data[10]}, filter {data[11]}, interlace {data[12]}");
                    }

                    sawHeader = true;
                    break;

                case "IDAT":
                    idat.Write(data);
                    break;

                case "IEND":
                    sawEnd = true;
                    break;
            }

            at += 12 + length;
            if (sawEnd)
            {
                break;
            }
        }

        if (!sawHeader || !sawEnd)
        {
            throw new InvalidDataException($"the PNG is missing a required chunk: IHDR {sawHeader}, IEND {sawEnd}");
        }

        idat.Position = 0;
        byte[] scanlines;
        try
        {
            using var inflated = new MemoryStream();
            using (var zlib = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true))
            {
                zlib.CopyTo(inflated);
            }

            scanlines = inflated.ToArray();
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException("the PNG's IDAT does not inflate: " + exception.Message, exception);
        }

        int rowBytes = width * Channels;
        int stride = rowBytes + 1;
        if (scanlines.Length != stride * height)
        {
            throw new InvalidDataException($"the inflated scanlines are {scanlines.Length} bytes where {width} × {height} needs {stride * height}");
        }

        byte[] pixels = new byte[rowBytes * height];
        byte[] previous = new byte[rowBytes];
        byte[] current = new byte[rowBytes];
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            byte filter = scanlines[rowStart];
            Unfilter(filter, scanlines.AsSpan(rowStart + 1, rowBytes), current, previous);
            Buffer.BlockCopy(current, 0, previous, 0, rowBytes);
            Buffer.BlockCopy(current, 0, pixels, y * rowBytes, rowBytes);
        }

        return new RgbImage(width, height, pixels);
    }

    static void Unfilter(byte filter, ReadOnlySpan<byte> filtered, byte[] current, byte[] previous)
    {
        for (int x = 0; x < filtered.Length; x++)
        {
            int left = x >= Channels ? current[x - Channels] : 0;
            int up = previous[x];
            int upLeft = x >= Channels ? previous[x - Channels] : 0;
            int value = filter switch
            {
                0 => filtered[x],
                1 => filtered[x] + left,
                2 => filtered[x] + up,
                3 => filtered[x] + ((left + up) >> 1),
                4 => filtered[x] + Paeth(left, up, upLeft),
                _ => throw new InvalidDataException($"PNG scanline filter {filter} is not one of 0–4")
            };
            current[x] = (byte)value;
        }
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> buffer = stackalloc byte[4];
        WriteU32(buffer, (uint)data.Length);
        output.Write(buffer);

        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);

        uint crc = Crc32(typeBytes, data);
        WriteU32(buffer, crc);
        output.Write(buffer);
    }

    static uint Crc32(ReadOnlySpan<byte> typeAndData)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte value in typeAndData)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    static uint Crc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte value in type)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        foreach (byte value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint nibble = 0; nibble < 256; nibble++)
        {
            uint value = nibble;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[nibble] = value;
        }

        return table;
    }

    static void WriteU32(Span<byte> target, uint value)
    {
        target[0] = (byte)(value >> 24);
        target[1] = (byte)(value >> 16);
        target[2] = (byte)(value >> 8);
        target[3] = (byte)value;
    }

    static uint ReadU32(ReadOnlySpan<byte> source) =>
        ((uint)source[0] << 24) | ((uint)source[1] << 16) | ((uint)source[2] << 8) | source[3];
}
