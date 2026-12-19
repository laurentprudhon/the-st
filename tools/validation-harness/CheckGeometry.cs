// ============================================================================================
// check-geometry — design/beam-raster.md §6.6, the monitor geometry table and ScreenGeometry.
//
// The tube's face is the whole raster (1024 × 758 colour, 896 × 555 mono); the host chooses which
// rectangle of it to show from the table in FACE CELLS: Display (the DE window), Minimum (the
// no-border envelope), Standard (the standard raster including its borders) and Maximum (the
// whole face). The host's default window is the Display rectangle centred with equal borders —
// design/host-layer.md §5's "fix the frame": the smaller border Standard offers on each axis
// (colour 752 × 674, mono 672 × 521) — because the Standard crop itself is asymmetric (56 columns
// left against 144 right, mono 16 against 80) and leaves the picture off-centre. The crops sit
// inside the face, and the cells are square on the tube's area in millimetres. The window is the
// crop rounded outwards to whole cells at the largest integer zoom that fits the painting area.
//
// #408 re-base: this file asserted the old 840 × 284 / 736 × 501 buffer crops of
// design/host-layer.md §5 (750 × 556 and 672 × 416 windows, the even-Z mono floor); the tube face
// of design/beam-raster.md §6.2/§6.6 replaces them.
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
        Console.WriteLine("check-geometry — design §6.6: the monitor geometry table and the tube face's crop and zoom");
        Console.WriteLine();

        TheTable();
        TheWindows();
        TheViews();
        TheCentredCrops();
        SeveralZooms();
        TheFramePeriod();
        TheInvariants();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "geometry PASS — the §6.6 table, default 752 × 674 colour / 672 × 521 mono (equal borders), integer zoom, centred crops"
            : $"geometry FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- the table, verbatim --------------------------------------------------------------------

    static void TheTable()
    {
        Console.WriteLine("the table — design §6.6, colour SC1224 class and mono SM124, in face cells");

        MonitorGeometryTable colour = MonitorGeometry.Colour;
        MonitorGeometryTable mono = MonitorGeometry.Mono;

        Check(colour.FaceWidth == 1024 && colour.FaceHeight == 758 && colour.ReferenceSweep == 2048
              && colour.AreaWidthMm == 216 && colour.AreaHeightMm == 160,
            "colour tube: 1024 × 758 face, 2048-tick reference sweep, 216 × 160 mm",
            $"{colour.FaceWidth} × {colour.FaceHeight}, sweep {colour.ReferenceSweep}, {colour.AreaWidthMm} × {colour.AreaHeightMm} mm");

        Check(mono.FaceWidth == 896 && mono.FaceHeight == 555 && mono.ReferenceSweep == 896
              && mono.AreaWidthMm == 210 && mono.AreaHeightMm == 130,
            "SM124: 896 × 555 face, 896-tick reference sweep, 210 × 130 mm",
            $"{mono.FaceWidth} × {mono.FaceHeight}, sweep {mono.ReferenceSweep}, {mono.AreaWidthMm} × {mono.AreaHeightMm} mm");

        Check(colour.Display == new FaceRect(112, 152.6, 640, 484.3)
              && colour.Minimum == new FaceRect(16, 82.3, 920, 663.6)
              && colour.Standard == new FaceRect(56, 58.1, 840, 687.8)
              && colour.Maximum == new FaceRect(0, 0, 1024, 758),
            "colour crops: Display (112, 152.6, 640, 484.3) · Minimum (16, 82.3, 920, 663.6) · Standard (56, 58.1, 840, 687.8) · Maximum the face",
            $"{colour.Display} / {colour.Minimum} / {colour.Standard} / {colour.Maximum}");

        Check(mono.Display == new FaceRect(16, 73.1, 640, 443.2)
              && mono.Minimum == new FaceRect(16, 73.1, 640, 443.2)
              && mono.Standard == new FaceRect(0, 0, 736, 555)
              && mono.Maximum == new FaceRect(0, 0, 896, 555),
            "mono crops: Display = Minimum (16, 73.1, 640, 443.2) · Standard (0, 0, 736, 555) · Maximum the face",
            $"{mono.Display} / {mono.Minimum} / {mono.Standard} / {mono.Maximum}");

        Check(MonitorGeometry.Of(FrameMonitor.Mono) == mono && MonitorGeometry.Of(FrameMonitor.Colour) == colour
              && MonitorGeometry.FaceOf(FrameRaster.Mono) == (896, 555)
              && MonitorGeometry.FaceOf(FrameRaster.Colour) == (1024, 758),
            "each monitor names its own table, and the face rectangle is the tube's not a mode's",
            "colour → 1024 × 758, mono → 896 × 555");
        Console.WriteLine();
    }

    // ---- the default window: Display centred, equal borders -----------------------------------

    static void TheWindows()
    {
        Console.WriteLine("the default window — Display centred with equal borders (design/host-layer.md §5's fix the frame)");

        ScreenWindow colour = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000);
        Check(colour.RowRepeat == 1 && colour.SourceColumns == 1024 && colour.SourceRows == 758,
            "colour source is the tube face — 1024 × 758 cells, no row repeat",
            $"repeat {colour.RowRepeat}, {colour.SourceColumns} × {colour.SourceRows} source");

        Check(colour.WindowWidth == 752 && colour.WindowHeight == 674 && colour.WindowX == 56 && colour.WindowY == 58,
            "colour window is 752 × 674 at (56, 58) — Display (640 × 484.3 at 112, 152.6) grown by 56 columns and 94.5 rows of border a side",
            $"{colour.WindowWidth} × {colour.WindowHeight} at ({colour.WindowX}, {colour.WindowY})");

        Check(colour.SourceX == 56 && colour.SourceY == 58 && colour.SourceWidth == 752 && colour.SourceHeight == 674,
            "the page samples that crop itself — source equals window at repeat 1",
            $"source ({colour.SourceX}, {colour.SourceY}) {colour.SourceWidth} × {colour.SourceHeight}");

        Check(colour.BorderX == 56 && colour.BorderY == 94,
            "the borders shown are equal both sides — 56 columns, 94 rows (the smaller border of Standard around Display)",
            $"{colour.BorderX} / {colour.BorderY}");

        Check(colour.WindowX + (colour.WindowWidth / 2.0) == MonitorGeometry.Colour.Display.CenterX
              && Math.Abs((colour.WindowY + (colour.WindowHeight / 2.0)) - MonitorGeometry.Colour.Display.CenterY) <= 0.6,
            "colour window centre is Display's centre (x exactly, y within the half-cell of rounding)",
            $"window centre ({colour.WindowX + (colour.WindowWidth / 2.0)}, {colour.WindowY + (colour.WindowHeight / 2.0)}) vs Display ({MonitorGeometry.Colour.Display.CenterX}, {MonitorGeometry.Colour.Display.CenterY})");

        Check(colour.Zoom == 1,
            "in 1500 × 1000 the colour zoom is 1 — 2 × 674 does not fit",
            $"{colour.DeviceWidth} × {colour.DeviceHeight} of {colour.AvailableWidth} × {colour.AvailableHeight}");

        ScreenWindow mono = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900);
        Check(mono.RowRepeat == 1 && mono.SourceColumns == 896 && mono.SourceRows == 555,
            "SM124 source is the tube face — 896 × 555 cells, 1 tick a column",
            $"repeat {mono.RowRepeat}, {mono.SourceColumns} × {mono.SourceRows} source");

        Check(mono.WindowWidth == 672 && mono.WindowHeight == 521 && mono.WindowX == 0 && mono.WindowY == 34,
            "mono window is 672 × 521 at (0, 34) — Display (640 × 443.2 at 16, 73.1) grown by 16 columns and 38.7 rows a side, clamped to the face",
            $"{mono.WindowWidth} × {mono.WindowHeight} at ({mono.WindowX}, {mono.WindowY})");

        Check(mono.BorderX == 16 && mono.BorderY == 39,
            "the monochrome SM124 shows the smaller margin around Display — 16 columns, 39 rows",
            $"{mono.BorderX} / {mono.BorderY}");

        Check(mono.WindowX + (mono.WindowWidth / 2.0) == MonitorGeometry.Mono.Display.CenterX
              && Math.Abs((mono.WindowY + (mono.WindowHeight / 2.0)) - MonitorGeometry.Mono.Display.CenterY) <= 0.6,
            "mono window centre is Display's centre (x exactly, y within the half-cell of rounding)",
            $"window centre ({mono.WindowX + (mono.WindowWidth / 2.0)}, {mono.WindowY + (mono.WindowHeight / 2.0)}) vs Display ({MonitorGeometry.Mono.Display.CenterX}, {MonitorGeometry.Mono.Display.CenterY})");
        Console.WriteLine();
    }

    // ---- the three views ------------------------------------------------------------------------

    static void TheViews()
    {
        Console.WriteLine("the three views — Minimum, Standard, Maximum: the table's crops through ScreenGeometry.For");

        ScreenWindow colourMin = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000, MonitorView.Minimum);
        ScreenWindow colourMax = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000, MonitorView.Maximum);
        Check(colourMin.WindowWidth == 920 && colourMin.WindowHeight == 664 && colourMin.WindowX == 16 && colourMin.WindowY == 82,
            "colour Minimum is 920 × 664 at (16, 82) — the no-border envelope",
            $"{colourMin.WindowWidth} × {colourMin.WindowHeight} at ({colourMin.WindowX}, {colourMin.WindowY})");
        Check(colourMax.WindowWidth == 1024 && colourMax.WindowHeight == 758 && colourMax.WindowX == 0,
            "colour Maximum is the whole 1024 × 758 face",
            $"{colourMax.WindowWidth} × {colourMax.WindowHeight} at ({colourMax.WindowX}, {colourMax.WindowY})");

        ScreenWindow monoStd = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900, MonitorView.Standard);
        ScreenWindow monoMax = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900, MonitorView.Maximum);
        Check(monoStd.WindowWidth == 736 && monoMax.WindowWidth == 896 && monoMax.WindowHeight == 555,
            "mono Standard is 736 wide and Maximum is the whole 896 × 555 face",
            $"standard {monoStd.WindowWidth} × {monoStd.WindowHeight}, maximum {monoMax.WindowWidth} × {monoMax.WindowHeight}");

        foreach ((MonitorGeometryTable table, FrameMonitor monitor, FrameRaster raster) in new[]
                 {
                     (MonitorGeometry.Colour, FrameMonitor.Colour, FrameRaster.Colour),
                     (MonitorGeometry.Mono, FrameMonitor.Mono, FrameRaster.Mono),
                 })
        {
            Check(table.Maximum.Contains(table.Standard) && table.Maximum.Contains(table.Minimum)
                  && table.Standard.Contains(table.Display) && table.Minimum.Contains(table.Display),
                $"{monitor}: every crop sits inside the face and shows the whole Display window",
                $"{table.Display} in Minimum {table.Minimum} and Standard {table.Standard}, both in Maximum {table.Maximum}");

            ScreenWindow window = ScreenGeometry.For(raster, monitor, 1500, 1000, MonitorView.Standard);
            Check(window.RowRepeat == 1 && window.SourceWidth == window.WindowWidth && window.SourceHeight == window.WindowHeight,
                $"{monitor}: at repeat 1 the source crop is the window — what the page samples is what it draws",
                $"source {window.SourceWidth} × {window.SourceHeight} → window {window.WindowWidth} × {window.WindowHeight}");
        }

        Console.WriteLine();
    }

    // ---- centred crops --------------------------------------------------------------------------

    static void TheCentredCrops()
    {
        Console.WriteLine("centred crops — design §6.6: grow the crop and keep its centre on Display, clamped to the face");

        foreach ((MonitorGeometryTable table, FrameMonitor monitor) in new[]
                 {
                     (MonitorGeometry.Colour, FrameMonitor.Colour),
                     (MonitorGeometry.Mono, FrameMonitor.Mono),
                 })
        {
            // a crop that cannot reach an edge is centred on Display; one that bites an edge shifts
            // inwards, and Display stays inside it either way (design §6.6)
            FaceRect small = table.CropCentred(320, 240);
            bool single = table.Display.CenterX - 160 >= 0 && table.Display.CenterX + 160 <= table.FaceWidth
                          && table.Display.CenterY - 120 >= 0 && table.Display.CenterY + 120 <= table.FaceHeight;
            Check(!single || (Math.Abs(small.CenterX - table.Display.CenterX) < 0.01
                              && Math.Abs(small.CenterY - table.Display.CenterY) < 0.01),
                $"{monitor}: a crop that fits inside the face keeps its centre on Display's centre",
                $"centre ({small.CenterX:F2}, {small.CenterY:F2}) vs ({table.Display.CenterX:F2}, {table.Display.CenterY:F2})");

            FaceRect grown = table.CropCentred(table.Minimum.Width + 40, table.Minimum.Height + 30);
            Check(grown.X >= 0 && grown.Y >= 0 && grown.Right <= table.FaceWidth + 1e-6 && grown.Bottom <= table.FaceHeight + 1e-6
                  && grown.Contains(table.Display),
                $"{monitor}: a crop that bites an edge shifts inwards — inside the face, Display still inside it",
                $"({grown.X:F1}, {grown.Y:F1}) {grown.Width:F1} × {grown.Height:F1} in {table.FaceWidth} × {table.FaceHeight}");

            ScreenWindow window = ScreenGeometry.ForCropCentred(
                monitor, table.Minimum.Width + 40, table.Minimum.Height + 30, 1500, 1000);
            Check(window.WindowX >= 0 && window.WindowY >= 0
                  && window.WindowX + window.WindowWidth <= window.SourceColumns
                  && window.WindowY + window.WindowHeight <= window.SourceRows,
                $"{monitor}: the centred crop's window is inside the committed face",
                $"({window.WindowX}, {window.WindowY}) {window.WindowWidth} × {window.WindowHeight} in {window.SourceColumns} × {window.SourceRows}");
        }

        Console.WriteLine();
    }

    // ---- several Z ------------------------------------------------------------------------------

    static void SeveralZooms()
    {
        Console.WriteLine("several Z — the largest integer the window fits at in the page's drawing area");

        (FrameRaster Raster, FrameMonitor Monitor, int Width, int Height, int Zoom, bool Fits)[] areas =
        [
            (FrameRaster.Colour, FrameMonitor.Colour, 840, 688, 1, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 1680, 1376, 2, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000, 1, true),
            (FrameRaster.Colour, FrameMonitor.Colour, 1920, 1080, 1, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 736, 555, 1, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 1472, 1110, 2, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 1500, 1000, 1, true),
            (FrameRaster.Mono, FrameMonitor.Mono, 2944, 2220, 4, true),
            // the floor: a drawing area smaller than the window keeps Z 1 and overflows
            (FrameRaster.Mono, FrameMonitor.Mono, 400, 300, 1, false),
        ];

        foreach ((FrameRaster raster, FrameMonitor monitor, int width, int height, int zoom, bool fits) in areas)
        {
            ScreenWindow window = ScreenGeometry.For(raster, monitor, width, height);
            bool inside = window.DeviceWidth <= width && window.DeviceHeight <= height;
            bool largest = window.DeviceWidth + window.WindowWidth > width
                           || window.DeviceHeight + window.WindowHeight > height;

            Check(window.Zoom == zoom && inside == fits && (fits ? largest : window.Zoom == 1),
                $"{raster} in {width} × {height} is Z {zoom} — {window.WindowWidth} × {window.WindowHeight} a multiple" +
                (fits ? "" : " (the floor, and it overflows by design)"),
                $"Z {window.Zoom}, {window.DeviceWidth} × {window.DeviceHeight} device pixels of {width} × {height}");
        }

        Console.WriteLine();
    }

    // ---- the period the page draws a percentage of ------------------------------------------------

    static void TheFramePeriod()
    {
        Console.WriteLine("the period — the projection carries the tube's own typical field period");

        double colour = ScreenGeometry.FramePeriodMs(FrameRaster.Colour);
        double mono = ScreenGeometry.FramePeriodMs(FrameRaster.Mono);

        Check(Math.Abs(colour - 20.032) < 0.001 && Math.Abs(mono - 14.028) < 0.001,
            "the colour field and the SM124's are paced at 20.032 ms and 14.028 ms",
            $"{colour:F4} ms colour, {mono:F4} ms mono");

        double ratio = 100.0 * mono / colour;
        Check(Math.Abs(ratio - 70.03) < 0.05,
            "a mono field against the colour period reads 70 % — the cell's ratio",
            $"{ratio:F2} % against 20.032 ms");

        ScreenWindow window = ScreenGeometry.For(FrameRaster.Mono, FrameMonitor.Mono, 1400, 900);
        Check(window.Raster == FrameRaster.Mono
              && Math.Abs(ScreenGeometry.FramePeriodMs(window.Raster) - 14.028) < 0.001
              && ScreenGeometry.RasterOf(FrameMonitor.Mono) == FrameRaster.Mono
              && ScreenGeometry.RasterOf(FrameMonitor.Colour) == FrameRaster.Colour,
            "the period is a function of the window's own raster, and a monitor's raster is its tube's",
            $"{window.Raster} at {window.AvailableWidth} × {window.AvailableHeight}: {ScreenGeometry.FramePeriodMs(window.Raster):F4} ms");

        Console.WriteLine();
    }

    // ---- the invariants behind the table ----------------------------------------------------------

    static void TheInvariants()
    {
        Console.WriteLine("the invariants — square cells on the tube's mm area, crops centred, borders equal on each axis");

        foreach ((MonitorGeometryTable table, FrameMonitor monitor) in new[]
                 {
                     (MonitorGeometry.Colour, FrameMonitor.Colour),
                     (MonitorGeometry.Mono, FrameMonitor.Mono),
                 })
        {
            double cellW = table.AreaWidthMm / table.FaceWidth;
            double cellH = table.AreaHeightMm / table.FaceHeight;
            Check(Math.Abs(cellW - cellH) / cellW < 0.005,
                $"{monitor}: the face's cells are square on the tube's area ({table.AreaWidthMm} × {table.AreaHeightMm} mm)",
                $"{cellW:F4} mm a column, {cellH:F4} mm a row");

            Check(table.Standard.Contains(table.Display) && table.Minimum.Contains(table.Display),
                $"{monitor}: Standard and Minimum both frame the Display window",
                $"Display {table.Display} in Standard {table.Standard} and Minimum {table.Minimum}");

            ScreenWindow window = ScreenGeometry.For(
                monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour, monitor, 2000, 1200);
            int expectX = (int)Math.Round(Math.Min(table.Display.X - table.Standard.X, table.Standard.Right - table.Display.Right));
            int expectY = (int)Math.Round(Math.Min(table.Display.Y - table.Standard.Y, table.Standard.Bottom - table.Display.Bottom));
            Check(window.BorderX == Math.Max(0, expectX) && window.BorderY == Math.Max(0, expectY),
                $"{monitor}: the borders shown are the smaller side of Standard around Display",
                $"{window.BorderX} / {window.BorderY} (expected {expectX} / {expectY})");

            Check(window.SourceX >= 0 && window.SourceY >= 0
                  && window.SourceX + window.SourceWidth <= window.SourceColumns
                  && window.SourceY + window.SourceHeight <= window.SourceRows,
                $"{monitor}: the crop is inside the face the tube commits",
                $"({window.SourceX}, {window.SourceY}) {window.SourceWidth} × {window.SourceHeight} in {window.SourceColumns} × {window.SourceRows}");
        }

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
