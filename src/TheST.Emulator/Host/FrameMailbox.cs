using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>One committed picture as the wire carries it: the raster's own geometry, the picture's frame
/// number and first tick, and the frame time the backend measured for it (`design/host-layer.md` §4:
/// the status bar's number is the backend's, never the page's clock).</para>
///
/// <para>The pixels are not here. They travel in a buffer the <see cref="FrameMailbox"/> owns, because a
/// snapshot is 954 240 B (840 × 284 × 4) or 1 474 944 B (736 × 501 × 4) and allocating one a frame at
/// 50 Hz is 48 MB/s of garbage (ADR 0020 §5, the ticket's trap 3).</para>
/// </summary>
public readonly record struct FrameSurface(
    FrameRaster Raster,
    int Columns,
    int Rows,
    long Frame,
    long FirstTick,
    double FrameMs)
{
    /// <summary>The size of the RGBA8 buffer this surface describes.</summary>
    public int PixelBytes => Columns * Rows * 4;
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
/// <para>The counters are the design's own: <see cref="Published"/> is every frame the machine produced,
/// <see cref="Replaced"/> every frame that found an unread one already waiting — the number a slow
/// client makes grow, and the one the status bar's "dropped" shows.</para>
/// </summary>
public sealed class FrameMailbox
{
    readonly object _gate = new();
    byte[] _writing = [];
    byte[] _waiting = [];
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
            _surface = surface;
            _filled = true;
            Published++;
        }
    }

    /// <summary>
    /// Copies the waiting frame into <paramref name="destination"/> (which must hold
    /// <see cref="FrameSurface.PixelBytes"/>) and clears the slot. False when nothing is waiting, or
    /// when the destination is too small.
    /// </summary>
    public bool TryTake(Span<byte> destination, out FrameSurface surface)
    {
        lock (_gate)
        {
            if (!_filled || destination.Length < _surface.PixelBytes)
            {
                surface = default;
                return false;
            }

            _waiting.AsSpan(0, _surface.PixelBytes).CopyTo(destination);
            surface = _surface;
            _filled = false;
            return true;
        }
    }
}
