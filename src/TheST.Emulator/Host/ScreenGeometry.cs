using TheST.Emulator.View;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>The window the host shows of the tube's face (design/beam-raster.md §6.6, superseding
/// <c>design/host-layer.md</c> §5's buffer crop): which rectangle of the face is shown, at what
/// integer zoom, in the drawing area the page has.</para>
///
/// <para><b>One teachable rule: the face is the tube's whole raster, and the host chooses how much of
/// it to show — at the monitor's own cell shape.</b> The default window is the monitor's visible
/// glass where its manual gives one — the SC1224's 240 × 180 mm (owner's manual V2 p.10, §6.6's
/// Display-to-display-size rule at 0.3375 × 0.33037 mm a cell: 711.1 × 544.8 face cells, Display +
/// 35.6 columns / 30.3 rows a side) — and, where the manual gives only the display area (the
/// SM124), the Display rectangle <b>centred with equal borders</b> on each axis: the smaller
/// border the Standard raster offers around Display on each axis (16 columns and 38.7 rows →
/// 672 × 520.6 cells), so the picture sits in the middle of the window and neither side carries
/// the Standard crop's asymmetric extra (colour: 56 columns on one side against 144 on the other).
/// Owner's ruling of 2026-12-27 (#603 Q1). <see cref="MonitorView.Minimum"/> (the no-border
/// envelope), <see cref="MonitorView.Standard"/> (the standard raster, asymmetrically) and
/// <see cref="MonitorView.Maximum"/> (the whole face) are the table's named crops;
/// <see cref="SourceX"/>/<see cref="SourceY"/>/<see cref="SourceWidth"/>/
/// <see cref="SourceHeight"/> are that crop in face cells and the zoom is the largest integer both
/// axes fit at, so no cell is ever resampled. The cells are drawn at the table's
/// <see cref="MonitorGeometryTable.CellAspect"/> — the page scales the canvas non-uniformly.</para>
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
    /// <summary>The device columns the page draws: <see cref="Zoom"/> × the window.</summary>
    public int DeviceWidth => WindowWidth * Zoom;

    /// <summary>The device rows the page draws.</summary>
    public int DeviceHeight => WindowHeight * Zoom;

    /// <summary>The area the drawing does not use, horizontally — the letterbox's half.</summary>
    public int SlackX => (AvailableWidth - DeviceWidth) / 2;

    /// <summary>The area the drawing does not use, vertically.</summary>
    public int SlackY => (AvailableHeight - DeviceHeight) / 2;
}

/// <summary>
/// <para><c>ScreenGeometry.For(monitor, availableWidth, availableHeight, view)</c> — the tube face's
/// crop and the integer zoom, from the monitor geometry table (design/beam-raster.md §6.6) as one
/// pure function; <c>check-geometry</c> asserts the table and the invariants behind it.</para>
/// </summary>
public static class ScreenGeometry
{
    /// <summary>The colour tube's typical frame period in ms: 20.032 (313 lines × 2 048 ticks).</summary>
    public const double ColourFrameMs = 20.032;

    /// <summary>The SM124's typical frame period in ms: 14.028 (501 lines × 896 ticks).</summary>
    public const double MonoFrameMs = 14.028;

    // the display window's size in cells (design §6.6 Display: 640 columns; 200 colour lines / 400 mono)
    public const int ColourPictureColumns = 640;
    public const int ColourPictureRows = 200;
    public const int MonoPictureColumns = 640;
    public const int MonoPictureRows = 400;

    /// <summary>The raster a monitor's tube family is — the face family, never a Shifter mode.</summary>
    public static FrameRaster RasterOf(FrameMonitor monitor) =>
        monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour;

    /// <summary>
    /// The typical field period in milliseconds of a tube family — 20.032 colour, 14.028 mono. The
    /// host's pacing constant; the actual field is emergent (a 263-line field is 16.7 ms, a
    /// 501-line one 14.0 ms) and the tube's committed picture carries its own origin.
    /// </summary>
    public static double FramePeriodMs(FrameRaster raster) =>
        raster == FrameRaster.Mono ? MonoFrameMs : ColourFrameMs;

    /// <summary>The typical field period of the tube plugged in.</summary>
    public static double FramePeriodMs(FrameMonitor monitor) =>
        FramePeriodMs(RasterOf(monitor));

    /// <summary>The default window: the Display rectangle centred with equal borders on each axis.</summary>
    public static ScreenWindow For(
        FrameRaster raster, FrameMonitor monitor, int availableWidth, int availableHeight) =>
        For(raster, monitor, availableWidth, availableHeight, DefaultCrop(MonitorGeometry.Of(monitor)));

    /// <summary>
    /// <para><b>The host's default window (#603's owner ruling, 2026-12-27): the monitor's visible
    /// glass where its manual gives one, else the Display rectangle centred with equal borders.</b>
    /// Colour: the SC1224's 240 × 180 mm glass over the display's own per-axis scale (0.3375 ×
    /// 0.33037 mm a cell) → 711.1 × 544.8 face cells, centred on <see cref="MonitorGeometryTable.Display"/>,
    /// clamped to the face — Display + 35.6 columns / 30.3 rows a side. Mono: <see cref="EqualBorderCrop"/>
    /// (the SM124's manual gives no glass size) → 672 × 520.6 cells, 16 columns / 38.7 rows a side.</para>
    /// </summary>
    public static FaceRect DefaultCrop(MonitorGeometryTable table) =>
        table.GlassWidthMm is double glassWidth && table.GlassHeightMm is double glassHeight
            ? table.CropCentred(glassWidth / table.MmPerColumn, glassHeight / table.MmPerRow)
            : EqualBorderCrop(table);

    /// <summary>
    /// The Display rectangle centred with equal borders in face cells: grown by the smaller border
    /// the Standard raster offers on each axis (<c>2 × that border + the picture</c>), clamped to the
    /// face. Colour: 56 columns and 94.5 rows of border each side → 752 × 673.3 cells; mono: 16
    /// columns and 38.7 rows → 672 × 520.6. Every border shown is equal, so the picture is centred —
    /// the Standard crop is not (colour 56 columns left against 144 right, mono 16 against 80).
    /// </summary>
    public static FaceRect EqualBorderCrop(MonitorGeometryTable table)
    {
        double borderX = Math.Max(0.0, Math.Min(table.Display.X - table.Standard.X, table.Standard.Right - table.Display.Right));
        double borderY = Math.Max(0.0, Math.Min(table.Display.Y - table.Standard.Y, table.Standard.Bottom - table.Display.Bottom));
        return table.CropCentred(table.Display.Width + (2.0 * borderX), table.Display.Height + (2.0 * borderY));
    }

    /// <summary>The window for the tube <paramref name="monitor"/> at a chosen border crop.</summary>
    public static ScreenWindow For(
        FrameRaster raster, FrameMonitor monitor, int availableWidth, int availableHeight, MonitorView view) =>
        For(raster, monitor, availableWidth, availableHeight, MonitorGeometry.Of(monitor).Crop(view), view == MonitorView.Standard);

    /// <summary>The window for a rectangular crop of a tube's face.</summary>
    public static ScreenWindow For(
        FrameRaster raster, FrameMonitor monitor, int availableWidth, int availableHeight, FaceRect crop, bool standard = true)
    {
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(availableWidth), $"the available area must be positive: {availableWidth} × {availableHeight}");
        }

        MonitorGeometryTable table = MonitorGeometry.Of(monitor);
        if (table.FaceWidth != (raster == FrameRaster.Mono ? 896 : 1024))
        {
            raster = RasterOf(monitor);
        }

        // round the crop outwards to whole face cells so the host samples whole cells
        int x = (int)Math.Max(0, Math.Floor(crop.X + 1e-6));
        int y = (int)Math.Max(0, Math.Floor(crop.Y + 1e-6));
        int width = (int)Math.Min(table.FaceWidth - x, Math.Ceiling(crop.Width - 1e-6));
        int height = (int)Math.Min(table.FaceHeight - y, Math.Ceiling(crop.Height - 1e-6));
        width = Math.Max(1, Math.Min(width, table.FaceWidth - x));
        height = Math.Max(1, Math.Min(height, table.FaceHeight - y));

        int zoom = Math.Min(availableWidth / width, availableHeight / height);
        zoom = Math.Max(zoom, 1);

        // the borders shown around the display window, on each axis
        int borderX = (int)Math.Round(Math.Min(table.Display.X - crop.X, (crop.X + crop.Width) - table.Display.Right));
        int borderY = (int)Math.Round(Math.Min(table.Display.Y - crop.Y, (crop.Y + crop.Height) - table.Display.Bottom));

        return new ScreenWindow(
            Raster: monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour,
            Monitor: monitor,
            RowRepeat: 1,
            SourceColumns: table.FaceWidth,
            SourceRows: table.FaceHeight,
            SourceX: x,
            SourceY: y,
            SourceWidth: width,
            SourceHeight: height,
            WindowX: x,
            WindowY: y,
            WindowWidth: width,
            WindowHeight: height,
            BorderX: Math.Max(0, borderX),
            BorderY: Math.Max(0, borderY),
            Zoom: zoom,
            AvailableWidth: availableWidth,
            AvailableHeight: availableHeight);
    }

    /// <summary>
    /// The window for a host crop centred on the display (design §6.6's "grow the crop and keep its
    /// centre on <c>Display</c>") at the requested size in face cells.
    /// </summary>
    public static ScreenWindow ForCropCentred(
        FrameMonitor monitor, double width, double height, int availableWidth, int availableHeight)
    {
        MonitorGeometryTable table = MonitorGeometry.Of(monitor);
        return For(RasterOf(monitor), monitor, availableWidth, availableHeight, table.CropCentred(width, height), standard: false);
    }
}
