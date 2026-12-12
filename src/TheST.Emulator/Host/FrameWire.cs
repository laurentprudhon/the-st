using System.Collections.Immutable;
using System.Text;
using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>The wire's pixel format, named once so the page asserts a format rather than discovering one
/// (`design/host-layer.md` §3, H1).</para>
///
/// <para><b>The expansion is exact and it is one rule: a 4-bit channel becomes itself ×17.</b> 0…15 maps
/// onto 0, 17, 34, … 255 — the top of the range is the same value in both depths (<c>0xF × 17 = 255</c>),
/// so a palette entry that was white stays white and no channel is rounded. Alpha is 255 on every
/// pixel: the machine's picture has no transparency, and the page's canvas composites nothing.</para>
/// </summary>
public static class RgbaFormat
{
    /// <summary>The name the page checks and the status projection reports.</summary>
    public const string Name = "rgba8";

    /// <summary>0…15 → 0…255, exact: the 4-bit channel times 17.</summary>
    public const int ChannelScale = 17;

    /// <summary>Every pixel's alpha. The machine's picture is opaque.</summary>
    public const int Alpha = 255;

    /// <summary>Bytes a pixel: R, G, B, A, in that order.</summary>
    public const int BytesPerPixel = 4;

    /// <summary>
    /// One 0RGB word as the four bytes the page draws: R from bits 8–11, G from 4–7, B from 0–3, each
    /// ×17, alpha 255. The arithmetic is the format's whole definition.
    /// </summary>
    public static uint Word(ushort value) =>
        (uint)((((value >> 8) & 0xF) * ChannelScale)
            | ((((value >> 4) & 0xF) * ChannelScale) << 8)
            | (((value & 0xF) * ChannelScale) << 16)
            | (Alpha << 24));

    /// <summary>
    /// Expands a committed raster, row-major, into <paramref name="rgba"/> — which must hold
    /// <c>words.Length × 4</c> bytes. The picture crosses whole (§3): no crop, no line doubling, no
    /// scale; those are the page's drawing rules.
    /// </summary>
    public static void Expand(ReadOnlySpan<ushort> words, Span<byte> rgba)
    {
        if (rgba.Length < words.Length * BytesPerPixel)
        {
            throw new ArgumentException(
                $"rgba must hold {words.Length * BytesPerPixel} bytes for {words.Length} words", nameof(rgba));
        }

        for (int index = 0; index < words.Length; index++)
        {
            int at = index * BytesPerPixel;
            ushort value = words[index];
            rgba[at] = (byte)(((value >> 8) & 0xF) * ChannelScale);
            rgba[at + 1] = (byte)(((value >> 4) & 0xF) * ChannelScale);
            rgba[at + 2] = (byte)((value & 0xF) * ChannelScale);
            rgba[at + 3] = Alpha;
        }
    }
}

/// <summary>One changed rectangle of the raster, in raster pixels: top-left, width, height (all ≥ 1).</summary>
public readonly record struct FrameRect(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public int Pixels => W * H;
}

/// <summary>
/// <para>The rectangle diff, against the last frame <i>sent</i> (`design/host-layer.md` §3, H2). Because
/// the diff is against what was transmitted, the mailbox's dropped frames cost nothing: the next
/// message simply carries a larger rectangle.</para>
///
/// <para><b>One teachable rule: a rect is a run of rows that changed in the same columns.</b> Each row's
/// changed columns become one span (first to last changed pixel), and consecutive rows with an
/// identical span merge into one rect. A still screen is no rect at all; one changed pixel is a
/// 1 × 1 rect; a full-raster change is a single rect covering the raster, because every row's span is
/// the whole width. The rule is deterministic — no rectangle ever depends on the order the writes
/// happened to land in.</para>
/// </summary>
public static class ScreenDiff
{
    /// <summary>
    /// The rectangles that carry <paramref name="current"/> from <paramref name="previous"/>: empty when
    /// nothing changed, one rect per run of rows whose changed span is identical.
    /// </summary>
    public static ImmutableArray<FrameRect> Rects(
        ReadOnlySpan<byte> previous, ReadOnlySpan<byte> current, int columns, int rows)
    {
        int stride = columns * RgbaFormat.BytesPerPixel;
        if (previous.Length < stride * rows || current.Length < stride * rows)
        {
            throw new ArgumentException("both buffers must describe the same raster", nameof(current));
        }

        var rects = ImmutableArray.CreateBuilder<FrameRect>();
        int openX = -1, openW = 0, openFrom = 0, openTo = 0;

        void Flush()
        {
            if (openX >= 0)
            {
                rects.Add(new FrameRect(openX, openFrom, openW, openTo - openFrom + 1));
                openX = -1;
            }
        }

        for (int row = 0; row < rows; row++)
        {
            int at = row * stride;
            int first = -1, last = -1;
            for (int column = 0; column < columns; column++)
            {
                int p = at + (column * RgbaFormat.BytesPerPixel);
                if (current[p] != previous[p]
                    || current[p + 1] != previous[p + 1]
                    || current[p + 2] != previous[p + 2]
                    || current[p + 3] != previous[p + 3])
                {
                    if (first < 0)
                    {
                        first = column;
                    }

                    last = column;
                }
            }

            if (first < 0)
            {
                Flush();
                continue;
            }

            int width = last - first + 1;
            if (openX == first && openW == width)
            {
                openTo = row;
            }
            else
            {
                Flush();
                openX = first;
                openW = width;
                openFrom = row;
                openTo = row;
            }
        }

        Flush();
        return rects.ToImmutable();
    }
}

/// <summary>
/// One frame on the wire: the binary message of `design/host-layer.md` §3 — the raster's geometry, the
/// picture's frame and first tick, the frame time, the changed rectangles, the RGBA bytes those
/// rectangles carry, and the PCM that plays with them.
/// </summary>
/// <remarks>
/// <para>The format is little-endian and fixed at version 2:
/// <c>"TSTF" | u16 version | u8 raster | u8 flags | u16 columns | u16 rows | u32 frame | i64 firstTick |
/// f64 frameMs | u16 rectCount | u32 payloadLength | u32 pcmCount | rects (u16 x, y, w, h each) |
/// payload | pcm (16-bit stereo, little-endian)</c>. It is one message because the picture and its rect
/// list are one fact — and since #233 the sound is one fact with them (§7: frame N's PCM plays with
/// frame N's picture). The transport compresses it (RFC 7692), nothing else does (§3).</para>
///
/// <para><b>Version 2 is version 1 plus one field.</b> <c>pcmCount</c> is the number of output samples
/// (a stereo pair each), so the PCM is <c>2 × pcmCount</c> 16-bit words and 4 bytes a sample; it is
/// 0 for a frame with no sound (a paused machine, an unsynchronised block) and that is a real state,
/// not an absent field. A version-1 message is refused by version, exactly as the page refuses any
/// version but its own: the field's absence cannot be guessed at.</para>
///
/// <para><b>The picture may be empty and the message may not.</b> A still screen diffs to no rectangle
/// at all, but its sound does not stop; so a message with <c>rectCount = 0</c> and a full PCM is what a
/// running machine with an idle screen sends. The message is absent only when both halves are.</para>
/// </remarks>
public sealed record FrameMessage(
    FrameRaster Raster,
    int Columns,
    int Rows,
    long Frame,
    long FirstTick,
    double FrameMs,
    ImmutableArray<FrameRect> Rects,
    byte[] Payload,
    ImmutableArray<short> Pcm = default)
{
    /// <summary>The four bytes that open every frame message.</summary>
    public static ReadOnlySpan<byte> Magic => "TSTF"u8;

    public const ushort Version = 2;

    /// <summary>The fixed header's size, before the rectangles, the payload and the PCM.</summary>
    public const int HeaderBytes = 4 + 2 + 1 + 1 + 2 + 2 + 4 + 8 + 8 + 2 + 4 + 4;

    /// <summary>The bytes of a rect on the wire.</summary>
    public const int RectBytes = 8;

    /// <summary>The bytes of one PCM sample: two 16-bit channels, little-endian.</summary>
    public const int PcmSampleBytes = 4;

    /// <summary>Output samples this message carries — a left and a right word each.</summary>
    public int PcmCount => Pcm.IsDefault ? 0 : Pcm.Length / 2;

    public byte[] Encode()
    {
        int pcmCount = PcmCount;
        int length = HeaderBytes + (Rects.Length * RectBytes) + Payload.Length + (pcmCount * PcmSampleBytes);
        byte[] bytes = new byte[length];
        Span<byte> span = bytes;
        Magic.CopyTo(span);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[4..], Version);
        span[6] = (byte)Raster;
        span[7] = 0;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[8..], (ushort)Columns);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[10..], (ushort)Rows);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)Frame);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(span[16..], FirstTick);
        System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(span[24..], FrameMs);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[32..], (ushort)Rects.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(span[34..], (uint)Payload.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(span[38..], (uint)pcmCount);

        int at = HeaderBytes;
        foreach (FrameRect rect in Rects)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[at..], (ushort)rect.X);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[(at + 2)..], (ushort)rect.Y);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[(at + 4)..], (ushort)rect.W);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(span[(at + 6)..], (ushort)rect.H);
            at += RectBytes;
        }

        Payload.CopyTo(span[at..]);
        at += Payload.Length;

        ReadOnlySpan<short> pcm = Pcm.IsDefault ? default : Pcm.AsSpan();
        for (int index = 0; index < pcmCount * 2; index++)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(span[(at + (index * 2))..], pcm[index]);
        }

        return bytes;
    }

    /// <summary>
    /// The message <paramref name="bytes"/> carries, or an <see cref="InvalidDataException"/> naming the
    /// field that disagrees — a page and a server that disagree about the format must fail loudly.
    /// </summary>
    public static FrameMessage Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderBytes || !bytes[..4].SequenceEqual(Magic))
        {
            throw new InvalidDataException("not a frame message: the magic is absent");
        }

        ushort version = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]);
        if (version != Version)
        {
            throw new InvalidDataException($"frame message version {version}, expected {Version}");
        }

        var raster = (FrameRaster)bytes[6];
        int columns = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        int rows = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]);
        long frame = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        long firstTick = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes[16..]);
        double frameMs = System.Buffers.Binary.BinaryPrimitives.ReadDoubleLittleEndian(bytes[24..]);
        int rectCount = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[32..]);
        int payloadLength = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[34..]);
        int pcmCount = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[38..]);

        int expected = HeaderBytes + (rectCount * RectBytes) + payloadLength + (pcmCount * PcmSampleBytes);
        if (bytes.Length != expected)
        {
            throw new InvalidDataException(
                $"frame message is {bytes.Length} bytes, its header describes {expected}");
        }

        var rects = ImmutableArray.CreateBuilder<FrameRect>(rectCount);
        int at = HeaderBytes;
        for (int index = 0; index < rectCount; index++)
        {
            rects.Add(new FrameRect(
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 2)..]),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 4)..]),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 6)..])));
            at += RectBytes;
        }

        byte[] payload = bytes.Slice(at, payloadLength).ToArray();
        at += payloadLength;

        var pcm = ImmutableArray.CreateBuilder<short>(pcmCount * 2);
        for (int index = 0; index < pcmCount * 2; index++)
        {
            pcm.Add(System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes[(at + (index * 2))..]));
        }

        return new FrameMessage(
            raster, columns, rows, frame, firstTick, frameMs, rects.ToImmutable(), payload, pcm.ToImmutable());
    }

    /// <summary>A frame's one-line account, for a log and for H4's failure message.</summary>
    public string Describe()
    {
        var text = new StringBuilder();
        text.Append($"{Raster} {Columns}×{Rows} frame {Frame} @{FirstTick}, {FrameMs:F3} ms, ");
        text.Append($"{Rects.Length} rect(s)");
        if (Rects.Length > 0)
        {
            text.Append(" [");
            for (int index = 0; index < Rects.Length && index < 4; index++)
            {
                FrameRect rect = Rects[index];
                text.Append(index == 0 ? "" : ", ");
                text.Append($"{rect.X},{rect.Y} {rect.W}×{rect.H}");
            }

            text.Append(Rects.Length > 4 ? ", …" : "");
            text.Append(']');
        }

        text.Append($", {Payload.Length} B, {PcmCount} sample(s)");
        return text.ToString();
    }
}

/// <summary>
/// <para>The encoder that owns "the last frame sent" (`design/host-layer.md` §3). The Emulator keeps the
/// copy — not the transport — because the diff is a fact about the pictures, and a host that
/// reimplemented it would be a second model of the same rule.</para>
///
/// <para><b>One teachable rule: the sent copy moves only when the message was sent.</b>
/// <see cref="Begin"/> answers the message and <see cref="Commit"/> records the pixels as sent; a host
/// whose socket write fails skips the commit, so the next message still carries the change instead of
/// losing it. A client that reconnects gets a full-raster rect from <see cref="Begin"/> with
/// <paramref name="full"/> set.</para>
/// </summary>
public sealed class FrameWireEncoder
{
    byte[] _sent = [];
    int _sentLength;
    bool _hasSent;

    /// <summary>Frames encoded and committed since the encoder was made.</summary>
    public long Encoded { get; private set; }

    /// <summary>The bytes the last committed message carried — what a still screen costs again.</summary>
    public int LastPayloadBytes { get; private set; }

    /// <summary>
    /// The message that carries <paramref name="rgba"/> from the last committed frame and
    /// <paramref name="pcm"/> with it — or <see langword="null"/> when neither half has anything to say.
    /// <paramref name="full"/> asks for a rect covering the whole raster (a new client, a raster change,
    /// a re-sync).
    /// </summary>
    /// <remarks>
    /// A still screen is no rectangle at all, and the machine's sound does not stop because the desktop
    /// is idle: the message is still sent, with <c>rectCount = 0</c> and the PCM after it. The picture's
    /// cost is then the header's 42 bytes, and the sound's is what it was.
    /// </remarks>
    public FrameMessage? Begin(
        FrameSurface surface, ReadOnlySpan<byte> rgba, ReadOnlySpan<short> pcm = default, bool full = false)
    {
        int length = surface.PixelBytes;
        if (rgba.Length < length)
        {
            throw new ArgumentException($"rgba must hold {length} bytes", nameof(rgba));
        }

        ImmutableArray<FrameRect> rects;
        if (full || !_hasSent || _sentLength != length)
        {
            rects = [new FrameRect(0, 0, surface.Columns, surface.Rows)];
        }
        else
        {
            rects = ScreenDiff.Rects(_sent.AsSpan(0, _sentLength), rgba[..length], surface.Columns, surface.Rows);
        }

        if (rects.IsEmpty && pcm.IsEmpty)
        {
            return null;
        }

        int payload = 0;
        foreach (FrameRect rect in rects)
        {
            payload += rect.Pixels * RgbaFormat.BytesPerPixel;
        }

        byte[] bytes = new byte[payload];
        int at = 0;
        foreach (FrameRect rect in rects)
        {
            for (int row = rect.Y; row < rect.Bottom; row++)
            {
                int from = ((row * surface.Columns) + rect.X) * RgbaFormat.BytesPerPixel;
                int count = rect.W * RgbaFormat.BytesPerPixel;
                rgba.Slice(from, count).CopyTo(bytes.AsSpan(at, count));
                at += count;
            }
        }

        return new FrameMessage(
            surface.Raster, surface.Columns, surface.Rows, surface.Frame, surface.FirstTick, surface.FrameMs,
            rects, bytes, pcm.IsEmpty ? default : ImmutableArray.Create(pcm.ToArray()));
    }

    /// <summary>Records <paramref name="rgba"/> as the frame the client now has. Call after a successful send.</summary>
    public void Commit(FrameSurface surface, ReadOnlySpan<byte> rgba)
    {
        int length = surface.PixelBytes;
        if (_sent.Length < length)
        {
            _sent = new byte[length];
        }

        rgba[..length].CopyTo(_sent);
        _sentLength = length;
        _hasSent = true;
        Encoded++;
    }

    /// <summary>Forgets what the client has — the next <see cref="Begin"/> answers a full-raster rect.</summary>
    public void Resync() => _hasSent = false;

    /// <summary>Whether a frame has been committed since the last <see cref="Resync"/>.</summary>
    public bool HasSent => _hasSent;
}
