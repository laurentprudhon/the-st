// ============================================================================================
// check-geometry — H3 (`design/validation.md` §5a, `design/host-layer.md` §5 and §10).
//
// §5's table, verbatim, and the three rules behind it:
//
//   1. the cell: 840 × 284 doubled to 840 × 568 on the colour tube, 736 × 501 untouched on the SM124;
//   2. the window: the picture plus twice the smaller border — 750 × 556 (55 columns, 78 rows) and
//      672 × 416 (16 columns, 8 rows) — shaped to the monitor's area, with the picture where the
//      machine puts it (columns 100, rows 39; columns 16, rows 66) and never "centred";
//   3. the zoom: the largest integer both axes fit at, so no pixel is ever resampled — and on the SM124
//      the largest *even* integer, never below 2, because a mono cell is square and costs 2Z × 2Z like a
//      low-res one (#273: the owner's "you should zoom x2 the monochrome screen").
//
// The invariants are checked beside the numbers: the borders shown are equal on each axis, the window
// has the monitor's aspect, the crop stays inside the raster, and the device size fits the area at
// every Z — the mono floor of 2 is the one place it may not, and that row says so by name.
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
        TheMonoZoom();
        SeveralZooms();
        TheFramePeriod();
        TheInvariants();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "geometry PASS — 750 × 556 colour, 672 × 416 mono at an even Z of 2, equal borders, integer zoom"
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
            "in a 1400 × 900 area the zoom is 2 — 1344 × 832 fits, and 3 is not a mono Z",
            $"{window.DeviceWidth} × {window.DeviceHeight} of 1400 × 900");
    }

    // ---- the mono zoom: his window, and the size class he asked for -------------------------------

    static void TheMonoZoom()
    {
        Console.WriteLine("the mono zoom — #273: his 2048 × 780 drawing area, the same area in both tubes");

        ScreenWindow colour = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 2048, 780);
        ScreenWindow mono = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 2048, 780);

        Check(colour.Zoom == 1 && colour.DeviceWidth == 750 && colour.DeviceHeight == 556,
            "the colour tube takes the largest integer that fits — Z 1, 750 × 556 of 2048 × 780",
            $"Z {colour.Zoom}, {colour.DeviceWidth} × {colour.DeviceHeight} of {colour.AvailableWidth} × {colour.AvailableHeight}");

        // The area gives mono a fit of 1 (780 / 416), and a mono pixel never costs one host pixel: the floor
        // of 2 is what turns the SM124's 672 × 416 postage stamp into the colour picture's size class.
        Check(mono.Zoom == 2 && mono.DeviceWidth == 1344 && mono.DeviceHeight == 832,
            "the SM124 takes an even Z of at least 2 — 1344 × 832, the size class of the colour picture",
            $"Z {mono.Zoom}, {mono.DeviceWidth} × {mono.DeviceHeight} of {mono.AvailableWidth} × {mono.AvailableHeight}");

        Check(mono.WindowWidth == 672 && mono.WindowHeight == 416 && mono.SlackX == (2048 - 1344) / 2,
            "the window is unchanged — the zoom doubles, the window and its slack are the ruling's own numbers",
            $"window {mono.WindowWidth} × {mono.WindowHeight}, slack {mono.SlackX} × {mono.SlackY}");

        // One rule, read twice: at Z 2 a mono pixel is 2 × 2 host pixels, the cell a low-res pixel has at Z 1.
        PointerScale low = PointerScale.Of(FrameMode.Low, colour.Zoom);
        PointerScale screen = PointerScale.Of(FrameMode.Mono, mono.Zoom);
        Check(screen == new PointerScale(2, 2) && screen == low,
            "the pointer's scale reads the same table — a mono count is two host pixels, as low res' is at Z 1",
            $"low at Z {colour.Zoom}: {low.X} × {low.Y}, mono at Z {mono.Zoom}: {screen.X} × {screen.Y}");
    }

    // ---- several Z ------------------------------------------------------------------------------

    static void SeveralZooms()
    {
        Console.WriteLine("several Z — the largest multiple that fits, both axes by the same number");

        (FrameRaster Raster, FrameMonitor Monitor, int Width, int Height, int Zoom, bool Fits)[] areas =
        [
            (FrameRaster.Colour, FrameMonitor.Colour, 750, 556, 1, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 1500, 1112, 2, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 1920, 1080, 1, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 2560, 1600, 2, true),
            // A mono Z is even and at least 2, so the floor is the one place the device may not fit: an
            // area of 672 × 480 would give it 1, and a mono pixel never costs one host pixel (#273).
            (FrameRaster.Mono, FrameMonitor.Mono, 672, 480, 2, false),
            (FrameRaster.Mono, FrameMonitor.Mono, 1344, 832, 2, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 1400, 900, 2, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 2688, 1664, 4, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 3840, 2160, 4, true),
        ];

        foreach ((FrameRaster raster, FrameMonitor monitor, int width, int height, int zoom, bool fits) in areas)
        {
            ScreenWindow window = ScreenGeometry.For(raster, monitor, width, height);
            int step = raster == FrameRaster.Mono ? 2 : 1;          // a mono Z moves two at a time
            bool inside = window.DeviceWidth <= width && window.DeviceHeight <= height;
            bool largest = window.DeviceWidth + (step * window.WindowWidth) > width
                           || window.DeviceHeight + (step * window.WindowHeight) > height;

            Check(window.Zoom == zoom && inside == fits && (fits ? largest : window.Zoom == 2),
                $"{raster} in {width} × {height} is Z {zoom} — {window.WindowWidth} × {window.WindowHeight} a multiple" +
                (fits ? "" : " (the floor, and it overflows by design)"),
                $"Z {window.Zoom}, {window.DeviceWidth} × {window.DeviceHeight} device pixels of {width} × {height}");
        }
    }

    // ---- the period the page draws a percentage of (#279) -----------------------------------------

    static void TheFramePeriod()
    {
        Console.WriteLine("the period — #279: the projection carries the raster's own frame, not a 20.032 fallback");

        // The two numbers are the host's pacing constants (MachineHost.FrameTicks) and the raster's own
        // arithmetic (313 lines of 512 clocks; 448 896 ticks): one function, so the geometry's answer and
        // the loop's period cannot drift apart.
        double colour = ScreenGeometry.FramePeriodMs(FrameRaster.Colour);
        double mono = ScreenGeometry.FramePeriodMs(FrameRaster.Mono);

        Check(Math.Abs(colour - 20.032) < 0.001 && Math.Abs(mono - 14.028) < 0.001,
            "the colour frame is 20.032 ms and the SM124's is 14.028 ms — the two periods the host paces at",
            $"{colour:F4} ms colour, {mono:F4} ms mono");

        // The page's own cell: 14.028 / 20.032 is 70 %, so a mono frame measured against the colour period
        // reads 43 % high. That is the arithmetic the missing field used to force (`?? 20.032`), and it is
        // what the row is for — the answer is the raster's, and it is on the wire (SeamChecks grades the JSON).
        double wrongRatio = 100.0 * mono / colour;
        Check(Math.Abs(wrongRatio - 70.03) < 0.05 && Math.Abs(100.0 * mono / mono - 100.0) < 1e-9,
            "a mono frame against the colour period reads 70 %, which is the 43 %-high cell the ticket names",
            $"{wrongRatio:F2} % against 20.032 ms, 100.00 % against the raster's own");

        // The window's own raster is the input: a page asks the geometry and reads the period off the same
        // answer, so the two must come from one value and not from the host's current tube by another path.
        ScreenWindow window = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900);
        Check(window.Raster == FrameRaster.Mono
              && Math.Abs(ScreenGeometry.FramePeriodMs(window.Raster) - 14.028) < 0.001,
            "the period is a function of the window's own raster — the SM124's answer carries 14.028 ms",
            $"{window.Raster} at {window.AvailableWidth} × {window.AvailableHeight}: " +
            $"{ScreenGeometry.FramePeriodMs(window.Raster):F4} ms");

        Console.WriteLine();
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
