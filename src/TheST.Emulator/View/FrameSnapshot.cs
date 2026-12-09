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
/// the SM124's is 736 × 501 on its own document clock (~71 Hz) — the 640 × 400 picture inside its border,
/// palette bypassed, the border colour 0's mono value
/// (<c>design/video.md</c> §5, §10.4). A mono machine therefore does <i>not</i> get the colour picture
/// relabelled — see <see cref="FrameSnapshot.Picture"/>.
/// </para>
public enum FrameRaster
{
    /// <summary>Low and medium res: the 840 × 284 PAL colour raster, palette applied.</summary>
    Colour,

    /// <summary>High res: the SM124's 736 × 501 raster — 640 × 400 of picture inside a border, palette bypassed.</summary>
    Mono
}

/// <summary>
/// The tube the host plugged in, mirrored from the machine's start-up input (<c>Monitor</c>) so that no
/// <c>TheST.Machine</c> type crosses this surface (ADR 0016 §2). It is not a register and software
/// cannot see it; what it decides here is one thing only — **whether the raster the Shifter is driving
/// is one this tube can display** (<see cref="FrameSnapshotProjection.Coherent"/>).
/// </summary>
public enum FrameMonitor
{
    /// <summary>A 15 kHz colour tube: it locks to the colour raster, never to the SM124's 28 µs line.</summary>
    Colour,

    /// <summary>The SM124: it locks to the 736 × 501 high-res raster, and to nothing else.</summary>
    Mono
}

/// <summary>
/// One committed picture of a raster: its 0RGB words, the frame's own first machine tick and how many
/// pictures the video has completed. Its stamp is on the <b>raster's</b> grid — 313 lines × 2 048 ticks =
/// 641 024 ticks in colour (`research/gstmcu-silicon-implementation.md` §5.3), 501 × 896 = 448 896 in
/// high res — not on the machine frame's 640 000.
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
/// in low and medium res, the SM124's 736 × 501 in high res. <see cref="Picture"/> is that raster's
/// picture when the tube can show it — and <see langword="null"/> for the two pairs no monitor can
/// lock to (a colour tube fed the 28 µs high-res raster, the SM124 fed a colour mode), where the audio
/// half is unaffected. A colour picture relabelled 736 × 501 would be the fabrication that field exists
/// to prevent; so would the SM124's black-and-white picture presented as 840 × 284.
/// </para>
///
/// <para>
/// <b>One frame, on both halves, since #184.</b> The picture's frame is the raster's — 313 lines of 2 048
/// ticks = **641 024**, the GSTMCU's vertical-sync period in the silicon
/// (<c>research/gstmcu-silicon-implementation.md</c> §5.3) — or the SM124's 501 lines of 896 = **448 896**,
/// and the block commits on the same one, from the same counter: <c>Sound</c> asks the System Control Unit
/// for <c>RasterNow.LineTicks × Lines</c> and for <c>FrameStart</c>. This paragraph said the two stamps
/// were two grids that part company after 148 pictures; they were, while the block turned over on
/// <c>Ticks.Frame</c> and the picture on the raster's. The stamp is now the same instrument's answer on
/// both halves, and <c>check-view</c> asserts the equality at frames 148, 149, 775 and 1 401 and on the
/// SM124 after a mid-run <c>$FF8260</c>.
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
    /// block's audio belongs to. True on **both** tubes since #184: the block commits on the raster the
    /// picture commits on (`RasterNow.LineTicks × Lines`, origin `FrameStart`), so the equality is a
    /// comparison of two instruments rather than a coincidence of one grid.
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
    /// One snapshot of the two committed halves, or <see langword="null"/> while the block has none.
    /// The picture half exists when the tube and the mode agree — colour tube in low or medium res,
    /// SM124 in high res — and is the picture of the raster the Shifter is driving, its own size and
    /// its own stamp; the two incoherent pairs answer the raster's geometry and no picture, because a
    /// 15 kHz colour tube cannot lock to the SM124's 28 µs line and the SM124 cannot show a colour
    /// mode (`design/video.md` §5, §10.4).
    /// </summary>
    public static FrameSnapshot? Of(MachineVideo video, MachineSound sound, FrameMonitor monitor)
    {
        if (sound.BlockFirstTick < 0 || sound.BlockCount <= 0)
        {
            return null;
        }

        var raster = Raster(video.Raster);
        int count = sound.BlockCount;
        int columns = raster == FrameRaster.Mono ? MachineVideo.MonoColumns : MachineVideo.ColourColumns;
        int rows = raster == FrameRaster.Mono ? MachineVideo.MonoRows : MachineVideo.ColourRows;

        return new FrameSnapshot(
            Raster: raster,
            Columns: columns,
            Rows: rows,
            Picture: Coherent(raster, monitor) && video.FrameFirstTick >= 0
                ? new FramePicture(
                    Raster: raster,
                    Columns: columns,
                    Rows: rows,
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
    /// **The coherent pair, and it is the host's reading, not the machine's.** The machine follows
    /// `$FF8260` alone, as both reference emulators do; which of the four (tube, mode) pairs yields a
    /// picture is a fact about the two monitors — the SC1224 locks to the 15 kHz colour raster and the
    /// SM124 to its own 28 µs one. Same tube and same raster is the only pair either can show.
    /// </summary>
    public static bool Coherent(FrameRaster raster, FrameMonitor monitor) =>
        (monitor == FrameMonitor.Mono) == (raster == FrameRaster.Mono);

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
