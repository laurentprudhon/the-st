using TheST.Emulator.Audio;
using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>One committed frame as the wire carries it: the raster's own geometry, the picture's frame
/// number and first tick, the frame time the backend measured for it (`design/host-layer.md` §4:
/// the status bar's number is the backend's, never the page's clock) — and <b>the block that plays with
/// it</b>: <see cref="BlockEntries"/> entries of 16-bit stereo, zero when the machine has no block for
/// this picture (ADR 0018 §1: frame N's PCM plays with frame N's picture).</para>
///
/// <para>The pixels are not here. They travel in a buffer the <see cref="FrameMailbox"/> owns, because a
/// snapshot is 954 240 B (840 × 284 × 4) or 1 474 944 B (736 × 501 × 4) and allocating one a frame at
/// 50 Hz is 48 MB/s of garbage (ADR 0020 §5, the ticket's trap 3). The block is in the mailbox for the
/// same reason: 10 016 B a frame, copied into a buffer that is reused forever.</para>
/// </summary>
public readonly record struct FrameSurface(
    FrameRaster Raster,
    int Columns,
    int Rows,
    long Frame,
    long FirstTick,
    double FrameMs,
    int BlockEntries = 0,
    DriveMotion Drive0 = default,
    DriveMotion Drive1 = default)
{
    /// <summary>One drive's mechanics, by index — 0 and 1 are the two sockets.</summary>
    public DriveMotion Drive(int index) => index == 0 ? Drive0 : Drive1;

    /// <summary>The size of the RGBA8 buffer this surface describes.</summary>
    public int PixelBytes => Columns * Rows * 4;

    /// <summary>The size of the block's buffer, in entries (a left and a right word each).</summary>
    public int BlockSamples => BlockEntries * BlockResampler.ChannelCount;
}

/// <summary>
/// <para>The run loop's hand-off: a one-slot mailbox, latest wins (ADR 0020 §5, `design/host-layer.md` §4).
/// A slow socket drops pictures and never stalls the machine.</para>
///
/// <b>One teachable rule: the machine writes into one buffer, the transport copies out of the other,
/// and a publish never touches the buffer a consumer is reading.</b> Two buffers are reused forever;
/// <see cref="Publish"/> swaps them, so the memory the frame just left becomes the one the next frame
/// is staged in. <see cref="TryTake"/> copies into the caller's own buffer for the same reason —
/// the consumer's frame must survive the next fifty publishes.</para>
///
/// <para><b>And the block travels with its picture, never beside it.</b> Since #233 there is a second
/// pair of buffers for the frame's PCM, swapped by the same <see cref="Publish"/>: a consumer that took a
/// picture and then read the machine's block would resample the same block twice (a doubled tone) or a
/// block from another frame (a 20 ms slip), which is what the snapshot's <c>NamesSameFrame</c> exists to
/// prevent. One take is one frame, both halves.</para>
///
/// <para>The counters are the design's own: <see cref="Published"/> is every frame the machine produced,
/// <see cref="Replaced"/> every frame that found an unread one already waiting — the number a slow
/// client makes grow, and the one the status bar's "dropped" shows.</para>
/// </summary>
public sealed class FrameMailbox
{
    readonly object _gate = new();
    byte[] _writing = [];
    byte[] _waiting = [];
    short[] _writingBlock = [];
    short[] _waitingBlock = [];
    FrameSurface _surface;
    bool _filled;

    /// <summary>Frames the machine published.</summary>
    public long Published { get; private set; }

    /// <summary>Frames published while an unread one was still waiting — the latest won.</summary>
    public long Replaced { get; private set; }

    /// <summary>Whether a frame is waiting to be taken.</summary>
    public bool HasUnread
    {
        get
        {
            lock (_gate)
            {
                return _filled;
            }
        }
    }

    /// <summary>
    /// Drops the waiting frame without counting it as replaced — a restart or a monitor change makes the
    /// picture the client holds belong to another machine, so there is nothing to diff it against.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _filled = false;
        }
    }

    /// <summary>
    /// The writable buffer for one frame, grown once and reused. Call <see cref="Publish"/> when the
    /// pixels are in it; staging twice without publishing overwrites the first.
    /// </summary>
    public Span<byte> Stage(int length)
    {
        if (_writing.Length < length)
        {
            _writing = new byte[length];
        }

        return _writing.AsSpan(0, length);
    }

    /// <summary>
    /// The writable buffer for one frame's block: <paramref name="entries"/> entries of a left and a
    /// right word, grown once and reused. Call <see cref="Publish"/> when both halves are staged.
    /// </summary>
    public Span<short> StageBlock(int entries)
    {
        int length = entries * BlockResampler.ChannelCount;
        if (_writingBlock.Length < length)
        {
            _writingBlock = new short[length];
        }

        return _writingBlock.AsSpan(0, length);
    }

    /// <summary>Offers the staged frame. An unread one is dropped and counted in <see cref="Replaced"/>.</summary>
    public void Publish(FrameSurface surface)
    {
        lock (_gate)
        {
            if (_filled)
            {
                Replaced++;
            }

            (_writing, _waiting) = (_waiting, _writing);
            (_writingBlock, _waitingBlock) = (_waitingBlock, _writingBlock);
            _surface = surface;
            _filled = true;
            Published++;
        }
    }

    /// <summary>
    /// Copies the waiting frame into <paramref name="pixels"/> (which must hold
    /// <see cref="FrameSurface.PixelBytes"/>) and its block into <paramref name="block"/> (which must
    /// hold <see cref="FrameSurface.BlockSamples"/>), then clears the slot. False when nothing is
    /// waiting, or when either destination is too small.
    /// </summary>
    public bool TryTake(Span<byte> pixels, Span<short> block, out FrameSurface surface)
    {
        lock (_gate)
        {
            if (!_filled || pixels.Length < _surface.PixelBytes || block.Length < _surface.BlockSamples)
            {
                surface = default;
                return false;
            }

            _waiting.AsSpan(0, _surface.PixelBytes).CopyTo(pixels);
            _waitingBlock.AsSpan(0, _surface.BlockSamples).CopyTo(block);
            surface = _surface;
            _filled = false;
            return true;
        }
    }
}
