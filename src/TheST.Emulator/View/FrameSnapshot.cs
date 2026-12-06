using System.Collections.Immutable;
using TheST.Machine.Chips;
using MachineRaster = TheST.Machine.Chips.VideoRaster;
using MachineSound = TheST.Machine.Chips.Sound;
using MachineVideo = TheST.Machine.Chips.Video;

namespace TheST.Emulator.View;

/// <summary>
/// The raster a frame snapshot belongs to, restated here so that no <c>TheST.Machine</c> type crosses the
/// Emulator's public surface (ADR 0016 §2). The members are the model's own, name for name, and
/// <c>check-view</c> asserts that by reflection.
/// </summary>
///
/// <para>
/// <b>It is not one screen at two sizes.</b> The colour raster is the PAL tube's 840 × 284 (15 kHz, 50 Hz);
/// the SM124's is 640 × 400 on its own document clock (~71 Hz), palette bypassed, border always black
/// (<c>design/video.md</c> §5, §10.4). A mono machine therefore does <i>not</i> get the colour picture
/// relabelled — see <see cref="FrameSnapshot.Picture"/>.
/// </para>
public enum FrameRaster
{
    /// <summary>Low and medium res: the 840 × 284 PAL colour raster, palette applied.</summary>
    Colour,

    /// <summary>High res: the 640 × 400 SM124 raster, palette bypassed, border always black.</summary>
    Mono
}

/// <summary>
/// One committed picture of a raster: its 0RGB words, the frame's own first machine tick and how many
/// pictures the video has completed. Its stamp is on the <b>raster's</b> grid — 313 lines × 2 048 ticks =
/// 641 024 ticks, the GSTMCU's vertical-sync period (`research/gstmcu-silicon-implementation.md` §5.3) —
/// not on the machine frame's 640 000.
/// </summary>
public sealed record FramePicture(
    FrameRaster Raster,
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
/// stamp is on the <b>machine's</b> grid — 640 000 ticks, the 20.000 ms frame ADR 0001 fixes for the host.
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
/// <b>The picture is the raster's, or it is absent.</b> <see cref="Raster"/> with
/// <see cref="Columns"/> and <see cref="Rows"/> is the raster the Shifter is driving right now: 840 × 284
/// in low and medium res. A mono machine drives the SM124's 640 × 400 on its own ~71 Hz raster, which this
/// model does not paint (<c>design/video.md</c> §10.4) — there <see cref="Picture"/> is
/// <see langword="null"/> and the audio half is unaffected. A colour picture relabelled 640 × 400 would be
/// the fabrication that field exists to prevent.
/// </para>
///
/// <para>
/// <b>The stamps are two grids, and the snapshot says so instead of hiding it.</b> The block's frame is
/// the machine frame — 640 000 ticks, 5 000 entries at 250 kHz, 20.000 ms (ADR 0001, §2 of
/// <c>design/sound-path.md</c>). The picture's frame is the raster's — 313 lines of 2 048 ticks =
/// **641 024**, the GSTMCU's vertical-sync period in the silicon
/// (<c>research/gstmcu-silicon-implementation.md</c> §5.3: "313 lines of 512 clocks is 20.032 ms,
/// 49.92 Hz"). The two agree for a run's first 148 pictures and then part company: the picture falls one
/// frame behind every 626 (128.2 s), which is the 1 024-tick difference beating against the 640 000 grid.
/// <c>check-view</c>'s grid row measures it against the design's own arithmetic; **#173** is the owner's
/// question of which definition the machine's frame should carry.
/// </para>
public sealed record FrameSnapshot(
    FrameRaster Raster,
    int Columns,
    int Rows,
    FramePicture? Picture,
    FrameBlock Block)
{
    /// <summary>
    /// Whether the two halves name the same frame — their stamps are equal, so the picture is the one the
    /// block's audio belongs to. True for a run's first frame; false thereafter while the two grids are
    /// both in use, and by construction (1 024 ticks a frame), never by accident.
    /// </summary>
    public bool NamesSameFrame => Picture is { } picture && picture.FirstTick == Block.FirstTick;

    /// <summary>How many frames the picture lags the block by — 0 where there is no picture to compare.</summary>
    public long PictureLag => Picture is { } picture ? Block.Frames - picture.Frames : 0;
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
    /// One snapshot of the two committed halves, or <see langword="null"/> while the block has none. The
    /// picture half exists only for the colour raster this model paints; a mono-mode machine answers the
    /// SM124's geometry and no picture, because it has neither a raster nor a timing in the model yet.
    /// </summary>
    public static FrameSnapshot? Of(MachineVideo video, MachineSound sound)
    {
        if (sound.BlockFirstTick < 0 || sound.BlockCount <= 0)
        {
            return null;
        }

        var raster = Raster(video.Raster);
        int count = sound.BlockCount;

        return new FrameSnapshot(
            Raster: raster,
            Columns: raster == FrameRaster.Mono ? MachineVideo.MonoColumns : MachineVideo.ColourColumns,
            Rows: raster == FrameRaster.Mono ? MachineVideo.MonoRows : MachineVideo.ColourRows,
            Picture: raster == FrameRaster.Colour && video.FrameFirstTick >= 0
                ? new FramePicture(
                    Raster: raster,
                    Columns: MachineVideo.ColourColumns,
                    Rows: MachineVideo.ColourRows,
                    FirstTick: video.FrameFirstTick,
                    Frames: video.FrameCompletions,
                    Pixels: ImmutableArray.Create(video.Frame))
                : null,
            Block: new FrameBlock(
                Count: count,
                FirstTick: sound.BlockFirstTick,
                Frames: sound.BlockCompletions,
                Samples: ImmutableArray.Create(sound.Block[..(count * 2)])));
    }

    /// <summary>
    /// The model's raster, mirrored — the one switch a host's copy of the enum needs, and the row
    /// <c>check-view</c> holds by reflection.
    /// </summary>
    static FrameRaster Raster(MachineRaster raster) => raster switch
    {
        MachineRaster.Colour => FrameRaster.Colour,
        MachineRaster.Mono => FrameRaster.Mono,
        _ => throw new ArgumentOutOfRangeException(nameof(raster), raster, "no view counterpart")
    };
}
