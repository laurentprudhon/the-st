using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// One frame of an animated GIF: a width × height grid of palette indices. Index 0 is the
/// transparent one — the same rule the sprite decoders use (all four planes zero paints nothing,
/// chapter 7 §Sprites), so a sprite frame's own indices go straight into a GIF frame.
/// </summary>
public sealed class GifFrame
{
    public GifFrame(int width, int height, ReadOnlySpan<byte> indices)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"a GIF frame needs a positive size, not {width} × {height}");
        }

        if (indices.Length != width * height)
        {
            throw new ArgumentException(
                $"a {width} × {height} GIF frame takes {width * height} indices, not {indices.Length}", nameof(indices));
        }

        Width = width;
        Height = height;
        Indices = indices.ToImmutableArray();
    }

    /// <summary>The frame's width in pixels.</summary>
    public int Width { get; }

    /// <summary>The frame's height in pixels.</summary>
    public int Height { get; }

    /// <summary>The colour indices, row-major.</summary>
    public ImmutableArray<byte> Indices { get; }

    /// <summary>The index at a pixel (x from the left, y from the top).</summary>
    public byte IndexAt(int x, int y) => Indices[(y * Width) + x];

    /// <summary>
    /// The frame enlarged by an integer factor, nearest neighbour: every pixel becomes a
    /// factor × factor block (the book's 4× precedent, entity_frames_head.png).
    /// </summary>
    public GifFrame Scaled(int factor)
    {
        if (factor < 1 || factor > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), $"a GIF scale is an integer in 1..16, not {factor}");
        }

        if (factor == 1)
        {
            return this;
        }

        int width = Width * factor;
        int height = Height * factor;
        var output = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            int sourceRow = (y / factor) * Width;
            int targetRow = y * width;
            for (int x = 0; x < width; x++)
            {
                output[targetRow + x] = Indices[sourceRow + (x / factor)];
            }
        }

        return new GifFrame(width, height, output);
    }

    /// <summary>Whether another frame carries the same size and the same indices.</summary>
    public bool SameAs(GifFrame other) =>
        other is not null && other.Width == Width && other.Height == Height && other.Indices.SequenceEqual(Indices);
}

/// <summary>
/// An animated GIF to write: the palette (its entries' 8-bit colours become the global colour
/// table), the frames in play order, the per-frame delay in centiseconds, and the loop count
/// (0 = loop forever). No timestamps, no comments: two writes of the same picture are byte-identical.
/// </summary>
public sealed class AnimatedGif
{
    public AnimatedGif(
        Palette palette,
        IEnumerable<GifFrame> frames,
        int delayCentiseconds = 4,
        int loop = 0,
        int transparentIndex = 0,
        int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(frames);

        ImmutableArray<GifFrame> source = [.. frames];
        if (source.Length == 0)
        {
            throw new ArgumentException("an animated GIF needs at least one frame", nameof(frames));
        }

        if (delayCentiseconds < 0 || delayCentiseconds > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(delayCentiseconds), $"a GIF delay is a centisecond word, not {delayCentiseconds}");
        }

        if (loop is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(loop), $"a GIF loop count is a word (0 = forever), not {loop}");
        }

        if (palette.Count is < 2 or > 256)
        {
            throw new ArgumentException($"a GIF colour table holds 2..256 entries; this palette carries {palette.Count}", nameof(palette));
        }

        if (transparentIndex < 0 || transparentIndex >= palette.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(transparentIndex), $"transparent index {transparentIndex} is outside the {palette.Count}-entry palette");
        }

        if (scale is < 1 or > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), $"a GIF scale is an integer in 1..16, not {scale}");
        }

        foreach (GifFrame frame in source)
        {
            if (frame.Width != source[0].Width || frame.Height != source[0].Height)
            {
                throw new ArgumentException(
                    $"frame {frame.Width} × {frame.Height} differs from the first frame's {source[0].Width} × {source[0].Height}", nameof(frames));
            }

            foreach (byte index in frame.Indices)
            {
                if (index >= palette.Count)
                {
                    throw new ArgumentException(
                        $"a frame names colour index {index}, outside the {palette.Count}-entry palette", nameof(frames));
                }
            }
        }

        Palette = palette;
        Frames = [.. source.Select(frame => frame.Scaled(scale))];
        DelayCentiseconds = delayCentiseconds;
        Loop = loop;
        TransparentIndex = transparentIndex;
        Scale = scale;
    }

    /// <summary>The palette the global colour table is built from (the entries' painted colours).</summary>
    public Palette Palette { get; }

    /// <summary>The frames in play order, already scaled.</summary>
    public ImmutableArray<GifFrame> Frames { get; }

    /// <summary>The delay after every frame, in centiseconds (2 cs = one 50 Hz VBL).</summary>
    public int DelayCentiseconds { get; }

    /// <summary>The NETSCAPE loop count: 0 loops forever.</summary>
    public int Loop { get; }

    /// <summary>The transparent colour index (0 for a sprite frame).</summary>
    public int TransparentIndex { get; }

    /// <summary>The integer nearest-neighbour scale applied to the source frames.</summary>
    public int Scale { get; }

    /// <summary>The frame's width after scaling.</summary>
    public int Width => Frames[0].Width;

    /// <summary>The frame's height after scaling.</summary>
    public int Height => Frames[0].Height;
}

/// <summary>
/// What the tree's own GIF reader decoded: the canvas, the global colour table as 8-bit RGB,
/// every frame's indices, the delays and the loop block. The round-trip witness compares this with
/// the <see cref="AnimatedGif"/> that was written.
/// </summary>
public sealed class GifReadBack
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required ImmutableArray<Rgb24> Palette { get; init; }

    public required ImmutableArray<GifFrame> Frames { get; init; }

    /// <summary>Each frame's delay in centiseconds (the graphic control extension's word).</summary>
    public required ImmutableArray<int> Delays { get; init; }

    /// <summary>The NETSCAPE loop count, or -1 when the file carries no loop block.</summary>
    public required int Loop { get; init; }

    /// <summary>How many NETSCAPE loop blocks the file carried.</summary>
    public required int LoopBlocks { get; init; }

    /// <summary>The transparent colour index of the last frame's graphic control extension, or -1.</summary>
    public required int TransparentIndex { get; init; }

    /// <summary>Whether every frame's graphic control extension named a transparent index.</summary>
    public required bool EveryFrameTransparent { get; init; }
}

/// <summary>
/// The animated GIF codec: a writer over the tree's indexed frames and a reader that decodes what
/// was written. LZW with the 4-bit minimum code size for a 16-entry palette, one global colour
/// table from the palette's own 8-bit colours, transparent index 0, disposal "restore to
/// background" so a sprite frame leaves no ghost, a per-frame delay in centiseconds and a
/// NETSCAPE2.0 loop block. No timestamps and no comments (deterministic output).
/// </summary>
public static class Gif
{
    /// <summary>The GIF89a signature.</summary>
    public const string Signature = "GIF89a";

    /// <summary>
    /// Write <paramref name="gif"/> as the bytes of an animated GIF89a file.
    /// </summary>
    public static byte[] Write(AnimatedGif gif)
    {
        ArgumentNullException.ThrowIfNull(gif);

        Palette palette = gif.Palette;
        int tableSize = 2;
        int exponent = 1;
        while (tableSize < palette.Count)
        {
            tableSize <<= 1;
            exponent++;
        }

        int minCodeSize = 2;
        while ((1 << minCodeSize) < tableSize)
        {
            minCodeSize++;
        }

        var output = new List<byte>(4096);
        output.AddRange(Encoding.ASCII.GetBytes(Signature));
        WriteWord(output, gif.Width);
        WriteWord(output, gif.Height);
        // global colour table present, 8-bit colour resolution, table size exponent - 1
        output.Add((byte)(0x80 | (0x07 << 4) | (exponent - 1)));
        output.Add(0); // background colour index
        output.Add(0); // pixel aspect ratio
        for (int index = 0; index < tableSize; index++)
        {
            Rgb24 colour = index < palette.Count ? palette.Colour(index) : new Rgb24(0, 0, 0);
            output.Add(colour.R);
            output.Add(colour.G);
            output.Add(colour.B);
        }

        // NETSCAPE2.0: loop count, 0 = forever
        output.Add(0x21);
        output.Add(0xFF);
        output.Add(0x0B);
        output.AddRange(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        output.Add(0x03);
        output.Add(0x01);
        WriteWord(output, gif.Loop);
        output.Add(0x00);

        foreach (GifFrame frame in gif.Frames)
        {
            // graphic control extension: disposal 2 (restore to background), transparent index
            output.Add(0x21);
            output.Add(0xF9);
            output.Add(0x04);
            output.Add((byte)((2 << 2) | 0x01));
            WriteWord(output, gif.DelayCentiseconds);
            output.Add((byte)gif.TransparentIndex);
            output.Add(0x00);

            // image descriptor: the full canvas, no local colour table, not interlaced
            output.Add(0x2C);
            WriteWord(output, 0);
            WriteWord(output, 0);
            WriteWord(output, frame.Width);
            WriteWord(output, frame.Height);
            output.Add(0x00);
            WriteLzw(output, frame.Indices.AsSpan(), minCodeSize);
        }

        output.Add(0x3B);
        return [.. output];
    }

    /// <summary>
    /// Read an animated GIF back through the tree's own decoder: the canvas, the global colour
    /// table, every frame's indices, the delays, the transparent index and the loop block.
    /// A local colour table, an interlaced frame or a frame smaller than the canvas is refused by name.
    /// </summary>
    public static GifReadBack Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < 13 || (bytes[0] != 'G' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != '8' || (bytes[4] != '9' && bytes[4] != '7') || bytes[5] != 'a'))
        {
            throw new ArgumentException("not a GIF file: the signature is not GIF87a/GIF89a", nameof(bytes));
        }

        int position = 6;
        int width = ReadWord(bytes, ref position);
        int height = ReadWord(bytes, ref position);
        byte packed = bytes[position++];
        position += 2; // background colour index, pixel aspect ratio
        var palette = ImmutableArray.CreateBuilder<Rgb24>();
        if ((packed & 0x80) != 0)
        {
            int entries = 1 << ((packed & 0x07) + 1);
            for (int index = 0; index < entries; index++)
            {
                if (position + 3 > bytes.Length)
                {
                    throw new ArgumentException("the global colour table runs past the end of the file", nameof(bytes));
                }

                palette.Add(new Rgb24(bytes[position], bytes[position + 1], bytes[position + 2]));
                position += 3;
            }
        }

        var frames = ImmutableArray.CreateBuilder<GifFrame>();
        var delays = ImmutableArray.CreateBuilder<int>();
        int loop = -1;
        int loopBlocks = 0;
        int transparentIndex = -1;
        bool everyFrameTransparent = true;
        int pendingDelay = 0;
        int pendingTransparent = -1;

        while (position < bytes.Length)
        {
            byte block = bytes[position++];
            if (block == 0x3B)
            {
                break;
            }

            if (block == 0x21)
            {
                if (position >= bytes.Length)
                {
                    throw new ArgumentException("a GIF extension block is cut short", nameof(bytes));
                }

                byte label = bytes[position++];
                if (label == 0xF9)
                {
                    int size = bytes[position++];
                    if (size != 4 || position + 5 > bytes.Length)
                    {
                        throw new ArgumentException($"a graphic control extension carries 4 bytes, not {size}", nameof(bytes));
                    }

                    byte flags = bytes[position];
                    pendingDelay = bytes[position + 1] | (bytes[position + 2] << 8);
                    pendingTransparent = (flags & 0x01) != 0 ? bytes[position + 3] : -1;
                    position += 4;
                    if (bytes[position] != 0x00)
                    {
                        throw new ArgumentException("a graphic control extension is not terminated by 0x00", nameof(bytes));
                    }

                    position++;
                }
                else
                {
                    // application extension (NETSCAPE2.0 loop block), comment, plain text: the sub-blocks
                    var subBlocks = new List<byte[]>();
                    while (true)
                    {
                        if (position >= bytes.Length)
                        {
                            throw new ArgumentException("a GIF extension's sub-blocks run past the end of the file", nameof(bytes));
                        }

                        int size = bytes[position++];
                        if (size == 0)
                        {
                            break;
                        }

                        if (position + size > bytes.Length)
                        {
                            throw new ArgumentException("a GIF extension's sub-block runs past the end of the file", nameof(bytes));
                        }

                        subBlocks.Add(bytes.AsSpan(position, size).ToArray());
                        position += size;
                    }

                    if (label == 0xFF && subBlocks.Count >= 2
                        && Encoding.ASCII.GetString(subBlocks[0]) == "NETSCAPE2.0"
                        && subBlocks[1].Length >= 3 && subBlocks[1][0] == 0x01)
                    {
                        loop = subBlocks[1][1] | (subBlocks[1][2] << 8);
                        loopBlocks++;
                    }
                }

                continue;
            }

            if (block != 0x2C)
            {
                throw new ArgumentException($"a GIF data block starts 0x{block:X2}; 0x2C, 0x21 or 0x3B was expected", nameof(bytes));
            }

            int left = ReadWord(bytes, ref position);
            int top = ReadWord(bytes, ref position);
            int frameWidth = ReadWord(bytes, ref position);
            int frameHeight = ReadWord(bytes, ref position);
            byte imagePacked = bytes[position++];
            if ((imagePacked & 0x80) != 0)
            {
                throw new ArgumentException("a local colour table is not supported by this reader", nameof(bytes));
            }

            if ((imagePacked & 0x40) != 0)
            {
                throw new ArgumentException("an interlaced GIF frame is not supported by this reader", nameof(bytes));
            }

            if (left != 0 || top != 0 || frameWidth != width || frameHeight != height)
            {
                throw new ArgumentException(
                    $"the frame at ({left}, {top}) of {frameWidth} × {frameHeight} is not the {width} × {height} canvas", nameof(bytes));
            }

            if (position >= bytes.Length)
            {
                throw new ArgumentException("an image descriptor is cut short", nameof(bytes));
            }

            int minCodeSize = bytes[position++];
            var compressed = new List<byte>();
            while (true)
            {
                if (position >= bytes.Length)
                {
                    throw new ArgumentException("an image's LZW sub-blocks run past the end of the file", nameof(bytes));
                }

                int size = bytes[position++];
                if (size == 0)
                {
                    break;
                }

                if (position + size > bytes.Length)
                {
                    throw new ArgumentException("an LZW sub-block runs past the end of the file", nameof(bytes));
                }

                compressed.AddRange(bytes.AsSpan(position, size));
                position += size;
            }

            byte[] indices = DecodeLzw([.. compressed], minCodeSize, width * height);
            frames.Add(new GifFrame(width, height, indices));
            delays.Add(pendingDelay);
            if (pendingTransparent >= 0)
            {
                transparentIndex = pendingTransparent;
            }
            else
            {
                everyFrameTransparent = false;
            }

            pendingDelay = 0;
            pendingTransparent = -1;
        }

        if (frames.Count == 0)
        {
            throw new ArgumentException("the GIF carries no frame", nameof(bytes));
        }

        return new GifReadBack
        {
            Width = width,
            Height = height,
            Palette = palette.ToImmutable(),
            Frames = frames.ToImmutable(),
            Delays = delays.ToImmutable(),
            Loop = loop,
            LoopBlocks = loopBlocks,
            TransparentIndex = transparentIndex,
            EveryFrameTransparent = everyFrameTransparent && transparentIndex >= 0,
        };
    }

    static void WriteWord(List<byte> output, int value)
    {
        output.Add((byte)(value & 0xFF));
        output.Add((byte)((value >> 8) & 0xFF));
    }

    static int ReadWord(byte[] bytes, ref int position)
    {
        if (position + 2 > bytes.Length)
        {
            throw new ArgumentException("a word runs past the end of the file", nameof(bytes));
        }

        int value = bytes[position] | (bytes[position + 1] << 8);
        position += 2;
        return value;
    }

    /// <summary>
    /// LZW as a GIF image carries it: <paramref name="minCodeSize"/> bits a literal index, a clear
    /// code at <c>1 &lt;&lt; minCodeSize</c>, an end code after it, the code size growing one bit
    /// whenever the next free code no longer fits, a clear code again at 4096, then 255-byte
    /// sub-blocks and their 0x00 terminator.
    /// </summary>
    static void WriteLzw(List<byte> output, ReadOnlySpan<byte> indices, int minCodeSize)
    {
        int clear = 1 << minCodeSize;
        int end = clear + 1;
        int codeSize = minCodeSize + 1;
        int nextCode = clear + 2;
        var table = new Dictionary<int, int>();

        var bits = new List<(int Code, int Width)>();
        bits.Add((clear, codeSize));
        if (indices.Length == 0)
        {
            bits.Add((end, codeSize));
        }
        else
        {
            int prefix = indices[0];
            for (int at = 1; at < indices.Length; at++)
            {
                int symbol = indices[at];
                int key = (prefix << 8) | symbol;
                if (table.TryGetValue(key, out int code))
                {
                    prefix = code;
                    continue;
                }

                bits.Add((prefix, codeSize));
                table[key] = nextCode;
                nextCode++;
                if (nextCode > (1 << codeSize) && codeSize < 12)
                {
                    codeSize++;
                }

                if (nextCode == 4096)
                {
                    bits.Add((clear, codeSize));
                    table.Clear();
                    nextCode = clear + 2;
                    codeSize = minCodeSize + 1;
                }

                prefix = symbol;
            }

            bits.Add((prefix, codeSize));
            bits.Add((end, codeSize));
        }

        var packed = new List<byte>(indices.Length);
        int accumulator = 0;
        int pending = 0;
        foreach ((int code, int width) in bits)
        {
            accumulator |= code << pending;
            pending += width;
            while (pending >= 8)
            {
                packed.Add((byte)(accumulator & 0xFF));
                accumulator >>= 8;
                pending -= 8;
            }
        }

        if (pending > 0)
        {
            packed.Add((byte)(accumulator & 0xFF));
        }

        output.Add((byte)minCodeSize);
        for (int at = 0; at < packed.Count; at += 255)
        {
            int size = Math.Min(255, packed.Count - at);
            output.Add((byte)size);
            for (int index = 0; index < size; index++)
            {
                output.Add(packed[at + index]);
            }
        }

        output.Add(0x00);
    }

    /// <summary>The inverse of <see cref="WriteLzw"/>: the indices of one frame.</summary>
    static byte[] DecodeLzw(byte[] data, int minCodeSize, int pixelCount)
    {
        if (minCodeSize is < 2 or > 8)
        {
            throw new ArgumentException($"a GIF minimum code size is 2..8, not {minCodeSize}", nameof(data));
        }

        int clear = 1 << minCodeSize;
        int end = clear + 1;
        int codeSize = minCodeSize + 1;
        int nextCode = clear + 2;
        var table = new Dictionary<int, byte[]>();
        var output = new byte[pixelCount];
        int written = 0;
        byte[]? previous = null;
        int bitPosition = 0;

        int ReadCode()
        {
            if ((bitPosition + codeSize) > (data.Length * 8))
            {
                throw new ArgumentException("the LZW stream ends before its end code", nameof(data));
            }

            int value = 0;
            for (int bit = 0; bit < codeSize; bit++)
            {
                int position = bitPosition + bit;
                if (((data[position >> 3] >> (position & 7)) & 1) != 0)
                {
                    value |= 1 << bit;
                }
            }

            bitPosition += codeSize;
            return value;
        }

        while (true)
        {
            int code = ReadCode();
            if (code == clear)
            {
                table.Clear();
                codeSize = minCodeSize + 1;
                nextCode = clear + 2;
                previous = null;
                continue;
            }

            if (code == end)
            {
                break;
            }

            byte[] current;
            if (code < clear)
            {
                current = [ (byte)code ];
            }
            else if (table.TryGetValue(code, out byte[]? known))
            {
                current = known;
            }
            else if (code == nextCode && previous is not null)
            {
                var extended = new byte[previous.Length + 1];
                previous.CopyTo(extended, 0);
                extended[^1] = previous[0];
                current = extended;
            }
            else
            {
                throw new ArgumentException($"an LZW code {code} names no entry (next free code {nextCode})", nameof(data));
            }

            if (previous is not null && nextCode < 4096)
            {
                var entry = new byte[previous.Length + 1];
                previous.CopyTo(entry, 0);
                entry[^1] = current[0];
                table[nextCode] = entry;
                nextCode++;
                if (nextCode == (1 << codeSize) && codeSize < 12)
                {
                    codeSize++;
                }
            }

            if (written + current.Length > pixelCount)
            {
                throw new ArgumentException($"the LZW stream decodes to more than the frame's {pixelCount} pixels", nameof(data));
            }

            current.CopyTo(output, written);
            written += current.Length;
            previous = current;
        }

        if (written != pixelCount)
        {
            throw new ArgumentException($"the LZW stream decoded {written} pixels of the {pixelCount} the frame names", nameof(data));
        }

        return output;
    }
}
