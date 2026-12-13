using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>The window §5 of `design/host-layer.md` fixes, as one value: where the raster is cropped, how
/// many rows each line becomes, and the integer zoom both axes share.</para>
///
/// <para>The members are two coordinate systems at once, because the page draws in two. <see cref="WindowX"/>,
/// <see cref="WindowY"/>, <see cref="WindowWidth"/> and <see cref="WindowHeight"/> are in <i>doubled</i>
/// coordinates — the 750 × 556 and 672 × 416 of the ruling — while
/// <see cref="SourceX"/>, <see cref="SourceY"/>, <see cref="SourceWidth"/> and <see cref="SourceHeight"/>
/// are the same crop in the raster the machine committed, which is what the page samples from. They
/// differ only in the row axis, and only on the colour tube: a colour line is drawn twice (§5.1) and a
/// mono cell is already 1.0095 : 1 (§5.2's own sentence).</para>
/// </summary>
public readonly record struct ScreenWindow(
    FrameRaster Raster,
    FrameMonitor Monitor,
    int RowRepeat,
    int SourceColumns,
    int SourceRows,
    int SourceX,
    int SourceY,
    int SourceWidth,
    int SourceHeight,
    int WindowX,
    int WindowY,
    int WindowWidth,
    int WindowHeight,
    int BorderX,
    int BorderY,
    int Zoom,
    int AvailableWidth,
    int AvailableHeight)
{
    /// <summary>The stripes the page draws: <see cref="Zoom"/> × the window, both axes the same multiple.</summary>
    public int DeviceWidth => WindowWidth * Zoom;

    /// <summary>The stripes the page draws, vertically.</summary>
    public int DeviceHeight => WindowHeight * Zoom;

    /// <summary>The area the drawing does not use, horizontally — the letterbox's half.</summary>
    public int SlackX => (AvailableWidth - DeviceWidth) / 2;

    /// <summary>The area the drawing does not use, vertically.</summary>
    public int SlackY => (AvailableHeight - DeviceHeight) / 2;
}

/// <summary>
/// <para>`ScreenGeometry.For(raster, monitor, availableHeight, availableWidth)` — §5 of
/// `design/host-layer.md` as one pure function. Its output is the whole of the section, and
/// `check-geometry` (H3) asserts the table's numbers and the two invariants behind them.</para>
///
/// <para><b>One teachable rule: the window is the picture plus twice the smaller border, the tube's
/// area forces the other axis, and the zoom is the largest integer that fits.</b> The three steps are
/// the design's, in its order:</para>
/// <list type="number">
/// <item><b>The cell.</b> A colour line becomes two (840 × 284 → 840 × 568); the SM124's 736 × 501 is
/// already the right shape and is not touched. This is the only row doubling anywhere — nothing is
/// ever resampled.</item>
/// <item><b>The window.</b> Each axis takes the smaller of its two borders, so the window is
/// <c>picture + 2 × min(border)</c> and the picture is centred in it. When the result does not have the
/// monitor's own area aspect (1.3489 : 1 for the SC1224's 216 × 160 mm, 1.6154 : 1 for the SM124's
/// 210 × 130 mm) the larger axis shrinks to it — the narrower constraint wins exactly where the
/// buffer's width binds, which is the colour case (840 → 750).</item>
/// <item><b>The zoom.</b> <c>Z = min(availableWidth / windowWidth, availableHeight / windowHeight)</c>,
/// floored, at least 1, and both axes multiply by the same Z so no pixel is ever resampled. On the SM124
/// Z is the largest <i>even</i> multiple instead, never below 2: a mono cell is square and costs 2Z × 2Z at
/// the cell table's base, the same as a low-res one, so ×2 is the smallest scale that adds no lie (#273).</item>
/// </list>
///
/// <para><b>The picture's place is the machine's, not a "centred" assumption.</b> The colour picture
/// sits at columns 100–739 and rows 39–238 of the 840 × 284 raster (rows 78–477 after the doubling);
/// the mono one at columns 16–655 and rows 66–465 of the 736 × 501 — <b>not</b> centred, which is why
/// its window is 672 × 416 and not 736 × 456 (`design/video.md` §5's 2026-12-08 amendment; a centred
/// assumption reproduces the exact error #12 caught).</para>
/// </summary>
public static class ScreenGeometry
{
    /// <summary>The colour raster's picture: 640 × 200 at columns 100, rows 39 (`design/video.md` §5).</summary>
    public const int ColourPictureColumns = 640;
    public const int ColourPictureRows = 200;
    public const int ColourPictureColumn = 100;
    public const int ColourPictureRow = 39;

    /// <summary>The SM124's picture: 640 × 400 at columns 16, rows 66 (`design/video.md` §5, amended 2026-12-08).</summary>
    public const int MonoPictureColumns = 640;
    public const int MonoPictureRows = 400;
    public const int MonoPictureColumn = 16;
    public const int MonoPictureRow = 66;

    /// <summary>The SC1224's area, 216 × 160 mm — 1.3489 : 1.</summary>
    public const double ColourAreaAspect = 216.0 / 160.0;

    /// <summary>The SM124's area, 210 × 130 mm — 1.6154 : 1.</summary>
    public const double MonoAreaAspect = 210.0 / 130.0;

    /// <summary>How many device rows one raster line becomes: two on the colour tube, one on the SM124.</summary>
    public static int RowRepeat(FrameRaster raster) => raster == FrameRaster.Colour ? 2 : 1;

    /// <summary>
    /// The raster's own frame period in milliseconds — **20.032** colour (`Ticks.Frame`, 313 lines of
    /// 512 clocks), **14.028** mono (`Video.MonoFrameTicks`, 448 896 ticks) — the same two constants the
    /// host paces a tick at (#279). It is a function of the raster and nothing else, so the geometry, the
    /// status cell and the loop can never disagree about the period the page draws a percentage of: the
    /// page's `geometry.framePeriodMs` used to be absent from the projection, so `?? 20.032` was always
    /// taken and the SM124 read 43 % high (14.028 / 20.032 against 14.028 / 14.028).
    /// </summary>
    public static double FramePeriodMs(FrameRaster raster) =>
        (raster == FrameRaster.Mono ? TheST.Machine.Chips.Video.MonoFrameTicks : TheST.Machine.Ticks.Frame)
        * 1000.0 / TheST.Machine.Ticks.Second;

    /// <summary>The monitor's area aspect the window is shaped to.</summary>
    public static double AreaAspect(FrameMonitor monitor) =>
        monitor == FrameMonitor.Mono ? MonoAreaAspect : ColourAreaAspect;

    /// <summary>
    /// The window for <paramref name="raster"/> on <paramref name="monitor"/> in an area of
    /// <paramref name="availableWidth"/> × <paramref name="availableHeight"/> device pixels.
    /// </summary>
    public static ScreenWindow For(
        FrameRaster raster, FrameMonitor monitor, int availableWidth, int availableHeight)
    {
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(availableWidth), $"the available area must be positive: {availableWidth} × {availableHeight}");
        }

        bool mono = raster == FrameRaster.Mono;
        int repeat = RowRepeat(raster);
        int columns = mono ? 736 : 840;
        int rows = mono ? 501 : 284;
        int pictureColumns = mono ? MonoPictureColumns : ColourPictureColumns;
        int pictureRows = (mono ? MonoPictureRows : ColourPictureRows) * repeat;
        int pictureColumn = mono ? MonoPictureColumn : ColourPictureColumn;
        int pictureRow = (mono ? MonoPictureRow : ColourPictureRow) * repeat;
        int cellRows = rows * repeat;

        // ② the window: the picture plus twice the smaller border on each axis ...
        int borderX = Math.Min(pictureColumn, columns - (pictureColumn + pictureColumns));
        int borderY = Math.Min(pictureRow, cellRows - (pictureRow + pictureRows));
        int width = pictureColumns + (2 * borderX);
        int height = pictureRows + (2 * borderY);

        // ... shaped to the monitor's own area. The larger axis shrinks; the picture stays where it is.
        // The half-pixel tolerance is what keeps the mono pair (672 × 416, whose own ratio is exactly
        // 210 : 130) untouched: 416 × 210/130 is 671.9999… in binary, and a plain comparison would
        // shave a column off a window the ruling prints as 672.
        double aspect = AreaAspect(monitor);
        double idealWidth = height * aspect;
        if (width > idealWidth + 0.5)
        {
            width = (int)Math.Floor(idealWidth);
        }
        else if (width < idealWidth - 0.5)
        {
            height = (int)Math.Floor(width / aspect);
        }

        // The picture is centred in the window it sits in — the window slides, the picture does not.
        int windowX = pictureColumn + (pictureColumns / 2) - (width / 2);
        int windowY = pictureRow + (pictureRows / 2) - (height / 2);

        // ③ the zoom: both axes by one integer, floored, never below 1 — and on the SM124 an *even* one,
        // never below 2. A mono cell is square and at Z 1 was one host pixel, so the SM124's 640 × 400 came
        // out at half the size class the colour tube gives the same desktop (2Z × 2Z a pixel in low res,
        // Z × Z in mono). §5's cell table is the base a mono picture is drawn at, so ×2 is the smallest
        // scale that adds no lie, and the largest *even* multiple is the largest one that still fits.
        int zoom = Math.Min(availableWidth / width, availableHeight / height);
        zoom = Math.Max(zoom, 1);
        if (mono)
        {
            zoom = Math.Max(2, (zoom / 2) * 2);
        }

        return new ScreenWindow(
            Raster: raster,
            Monitor: monitor,
            RowRepeat: repeat,
            SourceColumns: columns,
            SourceRows: rows,
            SourceX: windowX,
            SourceY: windowY / repeat,
            SourceWidth: width,
            SourceHeight: height / repeat,
            WindowX: windowX,
            WindowY: windowY,
            WindowWidth: width,
            WindowHeight: height,
            BorderX: (width - pictureColumns) / 2,
            BorderY: (height - pictureRows) / 2,
            Zoom: zoom,
            AvailableWidth: availableWidth,
            AvailableHeight: availableHeight);
    }

    /// <summary>
    /// The window for the raster a monitor will produce — the call a page makes at hello, before the
    /// machine has committed anything (a colour tube shows the colour raster, the SM124 its own).
    /// </summary>
    public static FrameRaster RasterOf(FrameMonitor monitor) =>
        monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour;
}
