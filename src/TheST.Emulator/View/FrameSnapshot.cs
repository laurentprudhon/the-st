using System.Collections.Immutable;
using TheST.Machine.Chips;
using MachineSound = TheST.Machine.Chips.Sound;
using MachineVideo = TheST.Machine.Chips.Video;

namespace TheST.Emulator.View;

/// <summary>
/// One committed picture of the raster: the 840 × 284 colour words, the frame's own first machine tick
/// and how many pictures the video has completed. Its stamp is on the <b>raster's</b> grid — 313 lines
/// × 2 048 ticks = 641 024 ticks, ADR 0001's keeper — not on the machine's 640 000-tick frame.
/// </summary>
public sealed record FramePicture(
    int Columns,
    int Rows,
    long FirstTick,
    long Frames,
    ImmutableArray<ushort> Pixels)
{
    /// <summary>The picture as a host paints it: row-major 0RGB, <see cref="Columns"/> words a row.</summary>
    public ReadOnlySpan<ushort> Span => Pixels.AsSpan();
}

/// <summary>
/// One committed block of the sound path: 16-bit signed stereo interleaved, <see cref="Count"/> entries
/// (5 000 at 50 Hz), the frame's own first machine tick and how many blocks the chip has completed. Its
/// stamp is on the <b>machine's</b> grid — 640 000 ticks, the 20.000 ms frame.
/// </summary>
public sealed record FrameBlock(
    int Count,
    long FirstTick,
    long Frames,
    ImmutableArray<short> Samples)
{
    /// <summary>The samples as a host plays them: <see cref="Count"/> entries of a left then a right word.</summary>
    public ReadOnlySpan<short> Span => Samples.AsSpan();
}

/// <summary>
/// The Emulator's frame snapshot — #161's deliverable, and the seam ADR 0018 §1 asks for: <i>"the
/// screen and the block are published as one frame snapshot"</i>, so a host plays frame N's audio with
/// frame N's video and the one-frame latency is shared.
/// </summary>
///
/// <para>
/// <b>One teachable rule: the snapshot owns its two halves, and each half carries its own stamp.</b>
/// Both are <i>copies</i>, taken from the two chips' committed state (<c>Video.Frame</c>,
/// <c>Sound.Block</c>) — never the machine's buffers. A view that handed out the machine's span would
/// be handing out a buffer the run overwrites: the working block entry by entry as the sample clock
/// wakes the chip, the raster row by row as the beam paints. A copy is what makes a snapshot a
/// snapshot, and it is why a snapshot taken now still draws now after the machine has moved on.
/// </para>
///
/// <para>
/// <b>The stamps are two grids, and the snapshot says so instead of hiding it.</b> The block's frame is
/// the machine frame — 640 000 ticks, 5 000 entries at 250 kHz, 20.000 ms (ADR 0001, §2 of
/// <c>design/sound-path.md</c>). The picture's frame is the one the raster keeps, 313 lines of 2 048
/// ticks = 641 024 (ADR 0001 rounds the frame's 312.5 lines up). The two agree for a run's first 148
/// pictures and then part company: the picture falls one frame behind every 626 (128.2 s), which is
/// the 1 024-tick difference beating against the 640 000 grid. <see cref="Aligned"/> is that
/// comparison, and <c>check-view</c>'s grid row measures it against the design's own arithmetic; the
/// host's pairing policy is #12's, not this type's.
/// </para>
public sealed record FrameSnapshot(
    FramePicture Picture,
    FrameBlock Block)
{
    /// <summary>
    /// Whether the two halves name the same frame — their stamps are equal, so the picture is the one
    /// the block's audio belongs to. True for the first 148 frames of a run; false thereafter, and by
    /// construction (the two grids differ by 1 024 ticks a frame), never by accident.
    /// </summary>
    public bool Aligned => Picture.FirstTick == Block.FirstTick;
}

/// <summary>
/// The frame snapshot's projection — the seam, in the Emulator, on <see cref="DriveViewProjection"/>'s
/// pattern: the host reads the Emulator's types and no <c>TheST.Machine</c> type crosses this surface
/// (ADR 0016 §2; <c>check-view</c> asserts it by reflection).
/// </summary>
///
/// <para>
/// <b>It refuses before the first frame.</b> <c>Sound.BlockFirstTick</c> is −1 and <c>BlockCount</c> 0
/// until a frame ends, and <c>Video.FrameFirstTick</c> is −1 until a picture completes: before that the
/// answer is <see langword="null"/> — "no frame yet", never a zero-length block or a blank picture
/// pretending to be one.
/// </para>
///
/// <para>
/// <b>It copies, at 500 KB a frame.</b> 20 000 bytes of block and 477 120 of picture; the alternative —
/// handing the host the machine's spans — is the defect this projection exists to avoid, and the cost
/// is a memcpy a frame. The projection is a pure function of the two committed values: no clock, no
/// cache, no "last seen" counter, so calling it twice answers the same snapshot and a stale call still
/// describes the frame it was asked for.
/// </para>
public static class FrameSnapshotProjection
{
    /// <summary>
    /// One snapshot of the two committed halves, or <see langword="null"/> while either has none.
    /// </summary>
    public static FrameSnapshot? Of(MachineVideo video, MachineSound sound)
    {
        if (video.FrameFirstTick < 0 || sound.BlockFirstTick < 0 || sound.BlockCount <= 0)
        {
            return null;
        }

        int count = sound.BlockCount;

        return new FrameSnapshot(
            Picture: new FramePicture(
                Columns: MachineVideo.ColourColumns,
                Rows: MachineVideo.ColourRows,
                FirstTick: video.FrameFirstTick,
                Frames: video.FrameCompletions,
                Pixels: ImmutableArray.Create(video.Frame)),
            Block: new FrameBlock(
                Count: count,
                FirstTick: sound.BlockFirstTick,
                Frames: sound.BlockCompletions,
                Samples: ImmutableArray.Create(sound.Block[..(count * 2)])));
    }
}
