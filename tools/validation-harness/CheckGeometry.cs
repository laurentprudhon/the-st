// ============================================================================================
// check-geometry — H3 (`design/validation.md` §5a, `design/host-layer.md` §5 and §10).
//
// §5's table, verbatim, and the three rules behind it:
//
//   1. the cell: 840 × 284 doubled to 840 × 568 on the colour tube, 736 × 501 untouched on the SM124;
//   2. the window: the picture plus twice the smaller border — 750 × 556 (55 columns, 78 rows) and
//      672 × 416 (16 columns, 8 rows) — shaped to the monitor's area, with the picture where the
//      machine puts it (columns 100, rows 39; columns 16, rows 66) and never "centred";
//   3. the zoom: the largest integer both axes fit at, so no pixel is ever resampled.
//
// The invariants are checked beside the numbers: the borders shown are equal on each axis, the window
// has the monitor's aspect, the crop stays inside the raster, and the device size fits the area at
// every Z. A table that agrees while the rule drifts is the failure this row exists for.
// ============================================================================================

using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class GeometryChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-geometry — H3: §5 of the host contract as one pure function");
        Console.WriteLine();

        TheColourWindow();
        TheMonoWindow();
        SeveralZooms();
        TheInvariants();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "geometry PASS — 750 × 556 colour and 672 × 416 mono, equal borders, integer zoom"
            : $"geometry FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- the table's two rows -------------------------------------------------------------------

    static void TheColourWindow()
    {
        Console.WriteLine("the colour window — §5's row for the SC1224's 840 × 284 raster");

        ScreenWindow window = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000);

        Check(window.RowRepeat == 2 && window.SourceRows == 284,
            "a colour line is drawn twice — the doubling is the only row arithmetic here",
            $"repeat {window.RowRepeat}, {window.SourceColumns} × {window.SourceRows} source");

        Check(window.WindowWidth == 750 && window.WindowHeight == 556,
            "the window is 750 × 556",
            $"{window.WindowWidth} × {window.WindowHeight}");

        Check(window.BorderX == 55 && window.BorderY == 78,
            "its borders are 55 columns and 78 rows",
            $"{window.BorderX} / {window.BorderY}");

        Check(window.WindowX == 45 && window.WindowY == 0,
            "the window slides to columns 45–794 and keeps the cell's own top — 90 columns and 12 rows cropped",
            $"window at ({window.WindowX}, {window.WindowY}), {window.SourceColumns - window.WindowWidth} columns and " +
            $"{window.SourceRows * window.RowRepeat - window.WindowHeight} rows cropped");

        Check(window.SourceX == 45 && window.SourceY == 0 && window.SourceWidth == 750 && window.SourceHeight == 278,
            "the page samples 750 × 278 raster rows — the window in the buffer's own coordinates",
            $"source ({window.SourceX}, {window.SourceY}) {window.SourceWidth} × {window.SourceHeight}");

        Check(window.Zoom == 1,
            "in a 1500 × 1000 area the zoom is 1 — 2 × 556 is 1112, which does not fit",
            $"{window.DeviceWidth} × {window.DeviceHeight} of 1500 × 1000");
    }

    static void TheMonoWindow()
    {
        Console.WriteLine("the mono window — §5's row for the SM124's 736 × 501 raster");

        ScreenWindow window = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900);

        Check(window.RowRepeat == 1 && window.SourceRows == 501,
            "the SM124's cells are already 1.0095 : 1 — no row is repeated",
            $"repeat {window.RowRepeat}, {window.SourceColumns} × {window.SourceRows} source");

        Check(window.WindowWidth == 672 && window.WindowHeight == 416,
            "the window is 672 × 416",
            $"{window.WindowWidth} × {window.WindowHeight}");

        Check(window.BorderX == 16 && window.BorderY == 8,
            "its borders are 16 columns and 8 rows",
            $"{window.BorderX} / {window.BorderY}");

        Check(window.WindowX == 0 && window.WindowY == 58,
            "the window is the first 672 columns and rows 58–473 — the mono picture is not centred in its buffer",
            $"window at ({window.WindowX}, {window.WindowY}), {window.SourceColumns - window.WindowWidth} columns " +
            $"and {window.SourceRows - window.WindowHeight} rows cropped");

        Check(window.SourceX == 0 && window.SourceY == 58 && window.SourceWidth == 672 && window.SourceHeight == 416,
            "the page samples 672 × 416 raster pixels",
            $"source ({window.SourceX}, {window.SourceY}) {window.SourceWidth} × {window.SourceHeight}");

        Check(window.Zoom == 2,
            "in a 1400 × 900 area the zoom is 2 — 1344 × 832 fits, 2016 does not",
            $"{window.DeviceWidth} × {window.DeviceHeight} of 1400 × 900");
    }

    // ---- several Z ------------------------------------------------------------------------------

    static void SeveralZooms()
    {
        Console.WriteLine("several Z — the largest multiple that fits, both axes by the same number");

        (FrameRaster Raster, FrameMonitor Monitor, int Width, int Height, int Zoom)[] areas =
        [
            (FrameRaster.Colour, FrameMonitor.Colour, 750, 556, 1),
            (FrameRaster.Colour, FrameMonitor.Colour, 1500, 1112, 2),
            (FrameRaster.Colour, FrameMonitor.Colour, 1920, 1080, 1),
            (FrameRaster.Colour, FrameMonitor.Colour, 2560, 1600, 2),
            (FrameRaster.Mono, FrameMonitor.Mono, 672, 480, 1),
            (FrameRaster.Mono, FrameMonitor.Mono, 1344, 832, 2),
            (FrameRaster.Mono, FrameMonitor.Mono, 3840, 2160, 5),
        ];

        foreach ((FrameRaster raster, FrameMonitor monitor, int width, int height, int zoom) in areas)
        {
            ScreenWindow window = ScreenGeometry.For(raster, monitor, width, height);
            Check(window.Zoom == zoom && window.DeviceWidth <= width && window.DeviceHeight <= height
                  && (window.DeviceWidth + window.WindowWidth > width || window.DeviceHeight + window.WindowHeight > height),
                $"{raster} in {width} × {height} is Z {zoom} — {window.WindowWidth} × {window.WindowHeight} a multiple",
                $"Z {window.Zoom}, {window.DeviceWidth} × {window.DeviceHeight} device pixels");
        }
    }

    // ---- the invariants behind the table --------------------------------------------------------

    static void TheInvariants()
    {
        Console.WriteLine("the invariants — equal borders, the monitor's aspect, the crop inside the raster");

        foreach ((FrameRaster raster, FrameMonitor monitor) in new[]
                 {
                     (FrameRaster.Colour, FrameMonitor.Colour),
                     (FrameRaster.Mono, FrameMonitor.Mono),
                 })
        {
            ScreenWindow window = ScreenGeometry.For(raster, monitor, 2000, 1200);
            int pictureColumns = raster == FrameRaster.Mono
                ? ScreenGeometry.MonoPictureColumns
                : ScreenGeometry.ColourPictureColumns;
            int pictureRows = (raster == FrameRaster.Mono
                ? ScreenGeometry.MonoPictureRows
                : ScreenGeometry.ColourPictureRows) * window.RowRepeat;

            Check((2 * window.BorderX) + pictureColumns == window.WindowWidth
                  && (2 * window.BorderY) + pictureRows == window.WindowHeight,
                $"{raster}: the borders shown are equal on each axis — the picture plus two borders is the window",
                $"{window.BorderX} / {window.BorderY}, picture {pictureColumns} × {pictureRows}");

            double aspect = (double)window.WindowWidth / window.WindowHeight;
            double area = ScreenGeometry.AreaAspect(monitor);
            Check(Math.Abs(aspect - area) < 0.002,
                $"{raster}: the window has the monitor's own area aspect ({area:F4} : 1)",
                $"{aspect:F4} : 1, {window.WindowWidth} / {window.WindowHeight}");

            Check(window.SourceX >= 0 && window.SourceY >= 0
                  && window.SourceX + window.SourceWidth <= window.SourceColumns
                  && window.SourceY + window.SourceHeight <= window.SourceRows,
                $"{raster}: the crop is inside the raster the machine committed",
                $"({window.SourceX}, {window.SourceY}) {window.SourceWidth} × {window.SourceHeight} in " +
                $"{window.SourceColumns} × {window.SourceRows}");

            Check(window.SourceWidth == window.WindowWidth
                  && (window.SourceHeight * window.RowRepeat) == window.WindowHeight,
                $"{raster}: the source crop is the window — columns 1:1, rows 1:repeat",
                $"source {window.SourceWidth} × {window.SourceHeight} → window {window.WindowWidth} × {window.WindowHeight}");
        }

        Check(ScreenGeometry.RasterOf(FrameMonitor.Mono) == FrameRaster.Mono
              && ScreenGeometry.RasterOf(FrameMonitor.Colour) == FrameRaster.Colour,
            "a monitor's raster is its own — the SM124 shows the high-res one and the colour tube the other",
            "colour → Colour, mono → Mono");

        Console.WriteLine();
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
