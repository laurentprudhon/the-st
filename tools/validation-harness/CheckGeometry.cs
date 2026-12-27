// ============================================================================================
// check-geometry — design/beam-raster.md §6.6, the monitor geometry table and ScreenGeometry.
//
// The tube's face is the whole raster (1024 × 758 colour, 896 × 555 mono); the host chooses which
// rectangle of it to show from the table in FACE CELLS: Display (the DE window), Minimum (the
// no-border envelope), Standard (the standard raster including its borders) and Maximum (the
// whole face). **The Display rectangle is the monitor's display size** (#603): the display size
// the manuals give (216 × 160 mm colour, 210 × 130 mm mono) is the active picture, so the mm per
// cell are per axis — 0.3375 × 0.33037 colour, 0.328125 × 0.29332 mono — and the PARs come out at
// the monitors' own numbers: 0.844 low, 0.422 medium, 1.010 mono. The default window is the
// monitor's visible glass where the manual gives one (SC1224 240 × 180 mm → 712 × 545 cells at
// (76, 122)) and the Display centred with equal borders where it does not (SM124: 672 × 521 at
// (0, 34), the smaller border Standard offers on each axis — the Standard crop itself is
// asymmetric, 56 columns left against 144 right, mono 16 against 80). The crops sit inside the
// face. The window is the crop rounded outwards to whole cells at the largest integer zoom that
// fits the painting area.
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
            ? "geometry PASS — the §6.6 table, default 712 × 545 colour (SC1224 glass) / 672 × 521 mono, Display = display size, PAR 0.844 / 0.422 / 1.010, integer zoom, centred crops"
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
              && colour.DisplayWidthMm == 216 && colour.DisplayHeightMm == 160
              && colour.GlassWidthMm == 240 && colour.GlassHeightMm == 180,
            "colour tube: 1024 × 758 face, 2048-tick reference sweep, display 216 × 160 mm, glass 240 × 180 mm",
            $"{colour.FaceWidth} × {colour.FaceHeight}, sweep {colour.ReferenceSweep}, {colour.DisplayWidthMm} × {colour.DisplayHeightMm} mm display, {colour.GlassWidthMm} × {colour.GlassHeightMm} mm glass");

        Check(mono.FaceWidth == 896 && mono.FaceHeight == 555 && mono.ReferenceSweep == 896
              && mono.DisplayWidthMm == 210 && mono.DisplayHeightMm == 130
              && mono.GlassWidthMm is null && mono.GlassHeightMm is null,
            "SM124: 896 × 555 face, 896-tick reference sweep, display area 210 × 130 mm, no glass size in its manual",
            $"{mono.FaceWidth} × {mono.FaceHeight}, sweep {mono.ReferenceSweep}, {mono.DisplayWidthMm} × {mono.DisplayHeightMm} mm display, glass {mono.GlassWidthMm?.ToString() ?? "none"}");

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
        Console.WriteLine("the default window — the visible glass (colour) and Display centred with equal borders (mono), per #603");

        ScreenWindow colour = ScreenGeometry.For(FrameRaster.Colour, FrameMonitor.Colour, 1500, 1000);
        Check(colour.RowRepeat == 1 && colour.SourceColumns == 1024 && colour.SourceRows == 758,
            "colour source is the tube face — 1024 × 758 cells, no row repeat",
            $"repeat {colour.RowRepeat}, {colour.SourceColumns} × {colour.SourceRows} source");

        Check(colour.WindowWidth == 712 && colour.WindowHeight == 545 && colour.WindowX == 76 && colour.WindowY == 122,
            "colour window is the SC1224's visible glass — 712 × 545 at (76, 122): Display (640 × 484.3 at 112, 152.6) + 35.6 columns / 30.3 rows a side",
            $"{colour.WindowWidth} × {colour.WindowHeight} at ({colour.WindowX}, {colour.WindowY})");

        Check(colour.SourceX == 76 && colour.SourceY == 122 && colour.SourceWidth == 712 && colour.SourceHeight == 545,
            "the page samples that crop itself — source equals window at repeat 1",
            $"source ({colour.SourceX}, {colour.SourceY}) {colour.SourceWidth} × {colour.SourceHeight}");

        Check(colour.BorderX == 36 && colour.BorderY == 30,
            "the colour borders shown are the SC1224 glass's — 36 columns, 30 rows a side (35.6 / 30.3 rounded)",
            $"{colour.BorderX} / {colour.BorderY}");

        Check(colour.WindowX + (colour.WindowWidth / 2.0) == MonitorGeometry.Colour.Display.CenterX
              && Math.Abs((colour.WindowY + (colour.WindowHeight / 2.0)) - MonitorGeometry.Colour.Display.CenterY) <= 0.6,
            "colour window centre is Display's centre (x exactly, y within the half-cell of rounding)",
            $"window centre ({colour.WindowX + (colour.WindowWidth / 2.0)}, {colour.WindowY + (colour.WindowHeight / 2.0)}) vs Display ({MonitorGeometry.Colour.Display.CenterX}, {MonitorGeometry.Colour.Display.CenterY})");

        Check(colour.Zoom == 1,
            "in 1500 × 1000 the colour zoom is 1 — 2 × 545 does not fit",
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
        Console.WriteLine("the invariants — Display is the monitor's display size, the PARs, crops centred, borders per the ruling");

        foreach ((MonitorGeometryTable table, FrameMonitor monitor) in new[]
                 {
                     (MonitorGeometry.Colour, FrameMonitor.Colour),
                     (MonitorGeometry.Mono, FrameMonitor.Mono),
                 })
        {
            double cellW = table.MmPerColumn;
            double cellH = table.MmPerRow;
            Check(Math.Abs((table.Display.Width * cellW) - table.DisplayWidthMm) < 1e-9
                  && Math.Abs((table.Display.Height * cellH) - table.DisplayHeightMm) < 1e-9,
                $"{monitor}: the Display rectangle maps to the monitor's display size ({table.DisplayWidthMm} × {table.DisplayHeightMm} mm) — {cellW:F5} × {cellH:F5} mm a cell, {table.CellAspect:F4} : 1",
                $"{table.Display.Width} × {table.Display.Height:F1} cells → {table.Display.Width * cellW:F2} × {table.Display.Height * cellH:F2} mm");

            Check(table.Standard.Contains(table.Display) && table.Minimum.Contains(table.Display),
                $"{monitor}: Standard and Minimum both frame the Display window",
                $"Display {table.Display} in Standard {table.Standard} and Minimum {table.Minimum}");

            ScreenWindow window = ScreenGeometry.For(
                monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour, monitor, 2000, 1200);
            // the default window's border: the SC1224's glass where the table carries one (240 × 180
            // mm over the display's per-axis scale: 35.6 columns / 30.3 rows a side), else the
            // smaller side of Standard around Display (the SM124's 16 columns / 38.7 rows)
            int expectX;
            int expectY;
            string rule;
            if (table.GlassWidthMm is double glassWidth && table.GlassHeightMm is double glassHeight)
            {
                expectX = (int)Math.Round(((glassWidth / table.MmPerColumn) - table.Display.Width) / 2.0);
                expectY = (int)Math.Round(((glassHeight / table.MmPerRow) - table.Display.Height) / 2.0);
                rule = "the visible glass around Display";
            }
            else
            {
                expectX = (int)Math.Round(Math.Min(table.Display.X - table.Standard.X, table.Standard.Right - table.Display.Right));
                expectY = (int)Math.Round(Math.Min(table.Display.Y - table.Standard.Y, table.Standard.Bottom - table.Display.Bottom));
                rule = "the smaller side of Standard around Display";
            }

            Check(window.BorderX == Math.Max(0, expectX) && window.BorderY == Math.Max(0, expectY),
                $"{monitor}: the default window's border is {rule}",
                $"{window.BorderX} / {window.BorderY} (expected {Math.Max(0, expectX)} / {expectY})");

            Check(window.SourceX >= 0 && window.SourceY >= 0
                  && window.SourceX + window.SourceWidth <= window.SourceColumns
                  && window.SourceY + window.SourceHeight <= window.SourceRows,
                $"{monitor}: the crop is inside the face the tube commits",
                $"({window.SourceX}, {window.SourceY}) {window.SourceWidth} × {window.SourceHeight} in {window.SourceColumns} × {window.SourceRows}");
        }

        // #603: the pixel aspect ratios the monitors' own manuals give — the SC1224's 640 × 200
        // picture on 216 × 160 mm (low 320 × 200, medium 640 × 200) and the SM124's 640 × 400 on
        // 210 × 130 mm (hatariB's table: 0.844 colour, 1.010 mono)
        (MonitorGeometryTable Table, string Mode, int Columns, int Rows, double Par)[] pars =
        [
            (MonitorGeometry.Colour, "colour low", 320, 200, 0.844),
            (MonitorGeometry.Colour, "colour medium", 640, 200, 0.422),
            (MonitorGeometry.Mono, "mono", 640, 400, 1.010),
        ];

        foreach ((MonitorGeometryTable table, string mode, int columns, int rows, double par) in pars)
        {
            double measured = table.PixelAspect(columns, rows);
            Check(Math.Abs(measured - par) <= 0.001,
                $"{mode}: a {columns} × {rows} picture fills the Display rectangle at PAR {par:F3}",
                $"{measured:F4} — cell {table.MmPerColumn:F5} × {table.MmPerRow:F5} mm");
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
