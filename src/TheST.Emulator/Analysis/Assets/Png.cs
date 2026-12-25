using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// One picture asset as a single byte sequence: a 16-bit big-endian first word, the palette's
/// ST <c>$0RGB</c> words (<see cref="PlanarGeometry.ColourCount"/> of them, big-endian), then the
/// planar bitmap in its geometry's own layout. This is the binary the PNG round trip preserves
/// byte for byte.
/// </summary>
public sealed class PictureAsset
{
    /// <summary>The PNG text-chunk keyword carrying the asset's metadata.</summary>
    public const string MetadataKeyword = "the-st";

    /// <summary>The metadata block's schema token.</summary>
    public const string MetadataSchema = "the-st-asset/1";

    public PictureAsset(ushort firstWord, PlanarImage image, string? sheet = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        FirstWord = firstWord;
        Image = image;
        Sheet = sheet;
    }

    /// <summary>The picture's first word — kept in metadata so nothing is normalised away.</summary>
    public ushort FirstWord { get; }

    /// <summary>The decoded planar picture and its palette.</summary>
    public PlanarImage Image { get; }

    /// <summary>
    /// A sheet's composition rule, when the picture is a sheet of tiles or frames rather than one
    /// picture (#485/#486): comma-separated <c>kind,width,height,count,layout</c>, kept in the
    /// metadata so the partition back into tiles or frames needs no out-of-band constant.
    /// </summary>
    public string? Sheet { get; }

    /// <summary>The bytes the picture takes: first word, palette words, planar data.</summary>
    public static int HeaderBytes(PlanarGeometry geometry) => 2 + (geometry.ColourCount * 2);

    /// <summary>
    /// Parse the binary form: first word, palette words, planar data — the geometry says how many
    /// palette words and how many data bytes follow.
    /// </summary>
    public static PictureAsset Parse(ReadOnlySpan<byte> bytes, PlanarGeometry geometry, int offset = 0)
    {
        int headerBytes = HeaderBytes(geometry);
        if (offset < 0 || offset + headerBytes + geometry.DataBytes > bytes.Length)
        {
            throw new ArgumentException(
                $"a picture needs {headerBytes + geometry.DataBytes} bytes at offset {offset} for {PlanarScreen.Describe(geometry)}; the source carries {bytes.Length}",
                nameof(bytes));
        }

        ushort firstWord = (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
        var paletteWords = new ushort[geometry.ColourCount];
        for (int index = 0; index < paletteWords.Length; index++)
        {
            int at = offset + 2 + (index * 2);
            paletteWords[index] = (ushort)((bytes[at] << 8) | bytes[at + 1]);
        }

        Palette palette = Palette.FromStWords(paletteWords);
        PlanarImage image = PlanarScreen.Decode(bytes, geometry, palette, offset + headerBytes);
        return new PictureAsset(firstWord, image);
    }

    /// <summary>The binary form: first word, palette words, planar data — identical after a PNG round trip.</summary>
    public byte[] ToBytes()
    {
        int headerBytes = HeaderBytes(Image.Geometry);
        byte[] planar = Image.ToBytes();
        byte[] bytes = new byte[headerBytes + planar.Length];
        bytes[0] = (byte)(FirstWord >> 8);
        bytes[1] = (byte)FirstWord;
        ImmutableArray<ushort> paletteWords = Image.Palette.StWords();
        for (int index = 0; index < Image.Geometry.ColourCount; index++)
        {
            int at = 2 + (index * 2);
            bytes[at] = (byte)(paletteWords[index] >> 8);
            bytes[at + 1] = (byte)paletteWords[index];
        }

        Buffer.BlockCopy(planar, 0, bytes, headerBytes, planar.Length);
        return bytes;
    }

    /// <summary>
    /// The metadata block's deterministic text: schema, first word, geometry and palette words.
    /// </summary>
    public string MetadataText()
    {
        PlanarGeometry geometry = Image.Geometry;
        var text = new StringBuilder();
        text.Append(MetadataSchema)
            .Append(";first=").Append(FirstWord.ToString("X4", CultureInfo.InvariantCulture))
            .Append(";width=").Append(geometry.Width.ToString(CultureInfo.InvariantCulture))
            .Append(";height=").Append(geometry.Height.ToString(CultureInfo.InvariantCulture))
            .Append(";planes=").Append(geometry.Planes.ToString(CultureInfo.InvariantCulture))
            .Append(";layout=").Append(PlanarGeometry.Token(geometry.Layout))
            .Append(";palette=");
        ImmutableArray<ushort> paletteWords = Image.Palette.StWords();
        for (int index = 0; index < geometry.ColourCount; index++)
        {
            if (index > 0)
            {
                text.Append(',');
            }

            text.Append(paletteWords[index].ToString("X4", CultureInfo.InvariantCulture));
        }

        if (Sheet is not null)
        {
            text.Append(";sheet=").Append(Sheet);
        }

        return text.ToString();
    }

    /// <summary>
    /// Parse a metadata block written by <see cref="MetadataText"/>: the first word, the geometry
    /// and the ST palette words.
    /// </summary>
    public static PictureAsset ParseMetadata(string text, byte[] indices)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(indices);

        string[] parts = text.Split(';');
        if (parts.Length < 7 || parts[0] != MetadataSchema)
        {
            throw new InvalidDataException($"the PNG metadata is not {MetadataSchema}: '{text}'");
        }

        ushort firstWord = ushort.Parse(Field(parts, "first"), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int width = int.Parse(Field(parts, "width"), CultureInfo.InvariantCulture);
        int height = int.Parse(Field(parts, "height"), CultureInfo.InvariantCulture);
        int planes = int.Parse(Field(parts, "planes"), CultureInfo.InvariantCulture);
        PlanarLayout layout = PlanarGeometry.ParseLayout(Field(parts, "layout"));
        string[] paletteTokens = Field(parts, "palette").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var paletteWords = new ushort[paletteTokens.Length];
        for (int index = 0; index < paletteTokens.Length; index++)
        {
            paletteWords[index] = ushort.Parse(paletteTokens[index], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        var geometry = new PlanarGeometry(width, height, planes, layout);
        if (paletteWords.Length != geometry.ColourCount)
        {
            throw new InvalidDataException($"the metadata carries {paletteWords.Length} palette words for a {geometry.ColourCount}-colour picture");
        }

        if (indices.Length != width * height)
        {
            throw new InvalidDataException($"the PNG carries {indices.Length} pixels for a {width} × {height} picture");
        }

        var cells = ImmutableArray.CreateBuilder<byte>(indices.Length);
        foreach (byte index in indices)
        {
            if (index >= geometry.ColourCount)
            {
                throw new InvalidDataException($"the PNG carries index {index} for a {geometry.ColourCount}-colour picture");
            }

            cells.Add(index);
        }

        Palette palette = Palette.FromStWords(paletteWords);
        string? sheet = null;
        foreach (string part in parts)
        {
            if (part.StartsWith("sheet=", StringComparison.Ordinal))
            {
                sheet = part["sheet=".Length..];
            }
        }

        return new PictureAsset(firstWord, new PlanarImage(geometry, cells.MoveToImmutable(), palette), sheet);
    }

    static string Field(string[] parts, string name)
    {
        foreach (string part in parts)
        {
            if (part.StartsWith(name + "=", StringComparison.Ordinal))
            {
                return part[(name.Length + 1)..];
            }
        }

        throw new InvalidDataException($"the PNG metadata has no '{name}' field");
    }

    /// <summary>The picture as a PNG: indexed 8-bit pixels, the palette in PLTE, the asset metadata in a tEXt chunk.</summary>
    public byte[] ToPng() => Png.Write(this);

    /// <summary>Read our PNG back into the picture asset it was written from.</summary>
    public static PictureAsset FromPng(byte[] png) => Png.Read(png);
}

/// <summary>
/// The PNG codec, ours over <see cref="System.IO.Compression"/> (the shared framework's DEFLATE —
/// no package): an indexed 8-bit PNG with IHDR, PLTE, the metadata tEXt chunk, IDAT and IEND, and a
/// reader that validates every CRC, inflates the scanlines and rebuilds the <see cref="PictureAsset"/>.
/// </summary>
public static class Png
{
    /// <summary>The eight PNG signature bytes.</summary>
    public static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    const byte ColourTypeIndexed = 3;
    const byte BitDepth = 8;

    static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Write a picture asset as a PNG readable by our reader and any image viewer.</summary>
    public static byte[] Write(PictureAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        PlanarImage image = asset.Image;
        PlanarGeometry geometry = image.Geometry;
        using var output = new MemoryStream();
        output.Write(Signature);

        Span<byte> ihdr = stackalloc byte[13];
        WriteU32(ihdr[0..4], (uint)geometry.Width);
        WriteU32(ihdr[4..8], (uint)geometry.Height);
        ihdr[8] = BitDepth;
        ihdr[9] = ColourTypeIndexed;
        ihdr[10] = 0;   // deflate
        ihdr[11] = 0;   // adaptive filtering
        ihdr[12] = 0;   // no interlace
        WriteChunk(output, "IHDR", ihdr);

        byte[] palette = new byte[geometry.ColourCount * 3];
        for (int index = 0; index < geometry.ColourCount; index++)
        {
            Rgb24 colour = image.Palette.Colour(index);
            palette[(index * 3) + 0] = colour.R;
            palette[(index * 3) + 1] = colour.G;
            palette[(index * 3) + 2] = colour.B;
        }

        WriteChunk(output, "PLTE", palette);

        byte[] metadata = Encoding.Latin1.GetBytes(PictureAsset.MetadataKeyword + "\0" + asset.MetadataText());
        WriteChunk(output, "tEXt", metadata);

        // Scanlines: one filter byte (0, None) then Width index bytes a row, deflate-compressed.
        byte[] scanlines = new byte[(geometry.Width + 1) * geometry.Height];
        for (int y = 0; y < geometry.Height; y++)
        {
            int at = y * (geometry.Width + 1);
            scanlines[at] = 0;
            for (int x = 0; x < geometry.Width; x++)
            {
                scanlines[at + 1 + x] = image.Indices[(y * geometry.Width) + x];
            }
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
    /// Read a PNG written by <see cref="Write"/>: validate the signature, every chunk's CRC and the
    /// IHDR, inflate and unfilter the scanlines, and rebuild the picture asset from the metadata.
    /// </summary>
    public static PictureAsset Read(ReadOnlySpan<byte> png)
    {
        if (png.Length < Signature.Length || !png[..Signature.Length].SequenceEqual(Signature))
        {
            throw new InvalidDataException("not a PNG: the eight-byte signature is absent");
        }

        int at = Signature.Length;
        int width = 0;
        int height = 0;
        bool sawHeader = false;
        bool sawPalette = false;
        bool sawEnd = false;
        string? metadataText = null;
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
                throw new InvalidDataException($"the PNG chunk '{type}' at offset {at} fails its CRC: ${storedCrc:X8} stored, ${computedCrc:X8} computed");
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
                    if (data[8] != BitDepth || data[9] != ColourTypeIndexed || data[10] != 0 || data[11] != 0 || data[12] != 0)
                    {
                        throw new InvalidDataException($"this reader wants an indexed 8-bit deflate PNG: bit depth {data[8]}, colour type {data[9]}, compression {data[10]}, filter {data[11]}, interlace {data[12]}");
                    }

                    sawHeader = true;
                    break;

                case "PLTE":
                    if (length == 0 || (length % 3) != 0 || length > 256 * 3)
                    {
                        throw new InvalidDataException($"PLTE is {length} bytes, not 3 × 1–256 entries");
                    }

                    sawPalette = true;
                    break;

                case "tEXt":
                    int nul = data.IndexOf((byte)0);
                    if (nul < 0)
                    {
                        throw new InvalidDataException("a tEXt chunk has no NUL after its keyword");
                    }

                    string keyword = Encoding.Latin1.GetString(data[..nul]);
                    if (keyword == PictureAsset.MetadataKeyword)
                    {
                        metadataText = Encoding.Latin1.GetString(data[(nul + 1)..]);
                    }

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

        if (!sawHeader || !sawPalette || metadataText is null || !sawEnd)
        {
            throw new InvalidDataException($"the PNG is missing a required chunk: IHDR {sawHeader}, PLTE {sawPalette}, metadata {metadataText is not null}, IEND {sawEnd}");
        }

        idat.Position = 0;
        byte[] scanlines;
        using (var inflated = new MemoryStream())
        {
            using (var zlib = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true))
            {
                zlib.CopyTo(inflated);
            }

            scanlines = inflated.ToArray();
        }

        int stride = width + 1;
        if (scanlines.Length != stride * height)
        {
            throw new InvalidDataException($"the inflated scanlines are {scanlines.Length} bytes where {width} × {height} needs {(width + 1) * height}");
        }

        byte[] pixels = new byte[width * height];
        byte[] previous = new byte[width];
        byte[] current = new byte[width];
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            byte filter = scanlines[rowStart];
            ReadOnlySpan<byte> filtered = scanlines.AsSpan(rowStart + 1, width);
            Unfilter(filter, filtered, current, previous);
            Buffer.BlockCopy(current, 0, previous, 0, width);
            Buffer.BlockCopy(current, 0, pixels, y * width, width);
        }

        return PictureAsset.ParseMetadata(metadataText, pixels);
    }

    static void Unfilter(byte filter, ReadOnlySpan<byte> filtered, byte[] current, byte[] previous)
    {
        for (int x = 0; x < filtered.Length; x++)
        {
            int left = x > 0 ? current[x - 1] : 0;
            int up = previous[x];
            int upLeft = x > 0 ? previous[x - 1] : 0;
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
