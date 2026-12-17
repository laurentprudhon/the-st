using System.Collections.Immutable;
using TheST.Machine.Chips;
using MachineSound = TheST.Machine.Chips.Sound;
using MachineTube = TheST.Machine.Chips.Tube;
using MachineVideo = TheST.Machine.Chips.Video;

namespace TheST.Emulator.View;

/// <summary>
/// The tube face a snapshot's picture belongs to, restated here so that no <c>TheST.Machine</c>
/// type crosses the Emulator's public surface (ADR 0016 §2): the colour tube's 1024 × 758 face or
/// the SM124's 896 × 555 one (design/beam-raster.md §6.2). It is a property of the monitor plugged,
/// never of a mode: the Shifter's modes change what is painted on it, not its rectangle.
/// </summary>
public enum FrameRaster
{
    /// <summary>The colour tube's face: 1024 × 758 cells, 2 ticks a column.</summary>
    Colour,

    /// <summary>The SM124's face: 896 × 555 cells, 1 tick a column.</summary>
    Mono
}

/// <summary>
/// The tube the host plugged in, mirrored from the machine's start-up input (<c>Monitor</c>) so
/// that no <c>TheST.Machine</c> type crosses this surface (ADR 0016 §2). It chooses the face's
/// geometry and the monitor's border-crop table (<c>MonitorGeometry</c>); it is not a register.
/// </summary>
public enum FrameMonitor
{
    /// <summary>A 15 kHz colour tube (SC1224 class): the 1024 × 758 face.</summary>
    Colour,

    /// <summary>The SM124: the 896 × 555 face.</summary>
    Mono
}

/// <summary>
/// One committed picture of the simulated tube — the machine's display output (design/beam-raster.md
/// §6.1, §6.5): its <b>view copy</b> of the committed face — 0RGB words, the tube's fixed rectangle,
/// the field's origin, the completed-fields count and the out-of-range flag. Whatever the field's
/// line count, its line lengths or its plane modes, the picture is the same rectangle.
/// </summary>
public sealed record FramePicture(
    FrameRaster Raster,
    int Columns,
    int Rows,
    long FirstTick,
    long Frames,
    bool OutOfRange,
    ImmutableArray<ushort> Pixels)
{
    /// <summary>The picture as a host paints it: row-major 0RGB, <see cref="Columns"/> words a row.</summary>
    public ReadOnlySpan<ushort> Span => Pixels.AsSpan();
}

/// <summary>
/// One committed block of the sound path: 16-bit signed stereo interleaved, <see cref="Count"/>
/// entries, the field's own first machine tick and how many blocks the chip has completed.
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
/// The Emulator's frame snapshot — the seam ADR 0018 §1 asks for: the picture (the machine's
/// committed tube face, copied) and the block that plays with it.
///
/// <para><b>The picture is the tube's committed face — there is no monitor model here</b>
/// (design/beam-raster.md §6.5): the Emulator copies the machine's committed <c>TubePicture</c>; it
/// has no raster choice, no coherence test and no projection. The rectangle is the tube's (1024 ×
/// 758 colour, 896 × 555 mono); <see cref="Picture"/> is null only before the first field commits.
/// </para>
/// </summary>
public sealed record FrameSnapshot(
    FrameRaster Raster,
    int Columns,
    int Rows,
    FramePicture? Picture,
    FrameBlock Block)
{
    /// <summary>
    /// Whether both halves describe the same committed field: the sound block covers the same
    /// machine time as the picture (design §6.4: no tick-equality claim any more — the picture and
    /// the block are the latest committed of each).
    /// </summary>
    public bool NamesSameFrame => Picture is not null && Block.Count > 0;

    /// <summary>The picture's completed-fields count minus the block's — 0 where there is no picture.</summary>
    public long PictureLag => Picture is { } picture ? Block.Frames - picture.Frames : 0;
}

/// <summary>
/// The frame snapshot's projection — the seam, in the Emulator, on <c>DriveViewProjection</c>'s
/// pattern: the host reads the Emulator's types and no <c>TheST.Machine</c> type crosses this
/// surface (ADR 0016 §2; <c>check-view</c> asserts it by reflection).
///
/// <para>
/// <b>It copies, at the tube face's size.</b> 1024 × 758 = 776 192 words colour (1.55 MB) or
/// 896 × 555 = 497 280 words mono (0.99 MB) and 20 000 bytes of block; the alternative — handing
/// the host the machine's face — is the defect this projection exists to avoid, and the cost is a
/// memcpy a field. The projection is a pure function of the committed values: no clock, no monitor
/// model, no projection of its own.
/// </para>
/// </summary>
public static class FrameSnapshotProjection
{
    /// <summary>
    /// One snapshot of the committed picture and block, or <see langword="null"/> while the machine
    /// has committed neither. The picture is the tube's committed face (its own fixed rectangle);
    /// the block is the last completed one.
    /// </summary>
    public static FrameSnapshot? Of(MachineVideo video, MachineSound sound, MachineTube tube)
    {
        _ = video;

        if (sound.BlockFirstTick < 0 || sound.BlockCount <= 0 || !tube.HasPicture)
        {
            return null;
        }

        TubePicture committed = tube.Picture;
        var raster = tube.IsMono ? FrameRaster.Mono : FrameRaster.Colour;
        int count = sound.BlockCount;

        return new FrameSnapshot(
            Raster: raster,
            Columns: committed.Width,
            Rows: committed.Height,
            Picture: new FramePicture(
                Raster: raster,
                Columns: committed.Width,
                Rows: committed.Height,
                FirstTick: committed.FirstTick,
                Frames: committed.Fields,
                OutOfRange: committed.OutOfRange,
                Pixels: ImmutableArray.Create(committed.Pixels.Span)),
            Block: new FrameBlock(
                Count: count,
                FirstTick: sound.BlockFirstTick,
                Frames: sound.BlockCompletions,
                Samples: ImmutableArray.Create(sound.Block[..(count * 2)])));
    }
}
