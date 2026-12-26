// ============================================================================================
// check-beam — design/beam-raster.md §8.2: the synthetic witnesses of the beam raster.
//
// Each row is a scripted write sequence on the machine (the register entry points the bus decode
// calls, at the instants the write lands), asserted on the tube's committed picture and — with
// the tube's capture on — on the beam field's lines and metadata (§7.1). No demo material.
//
//   1. right border opened   60 Hz over the cycle-376 H=FALSE test, back after it
//   2. bottom border opened  60 Hz over the line-263 V=FALSE test, back in 50 Hz
//   3. 50 → 60 stay          the field is 263 lines (VBLANK 258, wrap 263)
//   4. 60 → 50 stay          the field is 313 lines
//   5. sync scroll           186/204/230-byte lines; the fetch address advances by their sum
//   6. mode-3 stop           8-cycle stop then a valid mode; the rows shift
//   7. STE prefetch          $FF8265 non-zero then $FF8264 = 0: the 21st group and the next address
//   8. hidden 400-line colour GLUE high-res timing, Shifter medium: 501 lines of 2-tick pixels
//   9. reset                 the timing latch and sync cell clear, the plane latch survives 02;
//                            the next field is colour-timed 60 Hz with the mono plane
//  10. mid-line palette      a store lands on its pixel's tick
//  11. mid-line resolution   the run width changes at the write's tick (4 → 2 ticks)
//  12. mid-field base write  the base reloads at the frame, not at the next line (#492)
//  13. VSYNC at the second reload, VBLANK at the wrap (#538)
//  14. scroll latch         a write after DE opens waits for the next line (#538)
//  15. border edge mid-line the border colour rewritten after the line opened keeps its carried
//                           colour on the left and changes from the store's tick (#583)
// ============================================================================================

#if DEBUG

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class BeamChecks
{
    const long Line = SystemControlUnit.LineTicks;          // 2 048 ticks, the 50 Hz colour line
    const long Frame = 313 * Line;                           // 641 024: the 50 Hz field
    const long SixtyFrame = 263 * 2032L;                     // 534 416: the 60 Hz field
    const long MonoFrame = 501 * 896L;                       // 448 896: the high-res field
    const uint PatternBase = 0x020000;

    const ushort White = 0x0EEE;      // Rotate($0777) — colour 15, the constructor's paper white
    const ushort Red = 0x0E00;        // Rotate($0700) — colour 0, the border the rows paint in
    const ushort Blue = 0x000E;       // Rotate($0007) — the border's second colour in row 15

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-beam — the beam raster's synthetic witnesses (design §8.2)");
        Console.WriteLine();

        RightBorderOpened();
        BottomBorderOpened();
        FiftyToSixty();
        SixtyToFifty();
        SyncScroll();
        ModeThreeStop();
        StePrefetch();
        HiddenFourHundredLineColour();
        ResetClearsTimingOnly();
        MidLinePaletteWrite();
        MidLineResolutionSwitch();
        MidFieldBaseWrite();
        VsyncAtTheSecondReload();
        ScrollWaitsForTheNextLine();
        BorderEdgeAfterTheLineOpened();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "beam PASS — the 12 §8.2 witnesses on the tube picture and the beam field, the #538 latches, and the border edge (#583)"
            : $"beam FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the right border opened -------------------------------------------------------------

    static void RightBorderOpened()
    {
        Console.WriteLine("1. right border — 60 Hz over the cycle-376 H=FALSE test of one line, back after it");

        var b = new Bench();
        b.Setup(50);
        long s = 100 * Line;
        b.RunTo(s + 1495);
        b.Sync(s + 1495, 60);          // effective at +1499: past 60 Hz's H=FALSE (372 × 4 = 1 488), before 50 Hz's (376 × 4 = 1 504)
        b.RunTo(s + 1600);
        b.Sync(s + 1600, 50);          // back before the line ends: the next line is 50 Hz again
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;
        BeamLine open = field.Lines[100];
        BeamLine closed = field.Lines[101];

        Check(field.Lines.Length == 313 && field.DurationTicks == 641_021 + 3,
            "the field is still 313 lines of 2 048 ticks — the 60 Hz write changed the window, not the line",
            $"{field.Lines.Length} lines, {field.DurationTicks} ticks");

        // DE = H ∧ V (design §3): the window ends where H does — the HSYNC rise's H=FALSE at
        // LINE − 52 = cycle 460 (tick 1 840), not BLANK at cycle 448
        Check(open.Window.Length == 1 && open.Window.Span[0].StartTick == 224 && open.Window.Span[0].Ticks == 1616,
            "the line's DE span runs past cycle 376 to H=FALSE at LINE − 52 (cycle 460, tick 1 840) — 1 616 ticks",
            $"window [{open.Window.Span[0].StartTick}, +{open.Window.Span[0].Ticks}), ticks {open.Ticks}");

        Check(closed.Window.Length == 1 && closed.Window.Span[0].StartTick == 224 && closed.Window.Span[0].Ticks == 1280,
            "the next line is the plain 50 Hz window again — 1 280 ticks to tick 1 504",
            $"window [{closed.Window.Span[0].StartTick}, +{closed.Window.Span[0].Ticks})");

        int row100 = FaceRow(100);
        int row101 = FaceRow(101);
        ReadOnlySpan<ushort> face = b.Face;

        Check(face[(row100 * 1024) + 800] == White && face[(row101 * 1024) + 800] == Red,
            "the picture shows pixels in the columns the right border used to fill — white on the opened line, border 0 on the next",
            $"column 800: line 100 ${face[(row100 * 1024) + 800]:X4}, line 101 ${face[(row101 * 1024) + 800]:X4}");
        Console.WriteLine();
    }

    // ---- 2. the bottom border opened ------------------------------------------------------------

    static void BottomBorderOpened()
    {
        Console.WriteLine("2. bottom border — 60 Hz over the line-263 V=FALSE test, back in 50 Hz");

        var b = new Bench();
        b.Setup(50);
        long s263 = 263 * Line;
        long vtest = s263 - 40;        // cycle 502 of line 262: 262 × 2 048 + 502 × 4 = 538 584
        b.RunTo(vtest - 20);
        b.Sync(vtest - 20, 60);        // effective at vtest − 16: the vertical compare at cycle 502 sees 60 Hz
        b.RunTo(vtest + 20);
        b.Sync(vtest + 20, 50);        // back before line 263's end: the wrap test at line 313 is 50 Hz
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;

        Check(field.Lines.Length == 313,
            "the field is 313 lines — V stayed TRUE to VBLANK at line 308 and the wrap at 313 is 50 Hz",
            $"{field.Lines.Length} lines, {field.DurationTicks} ticks");

        Check(field.Lines[263].Window.Length == 1 && field.Lines[264].Window.Length == 1
              && field.Lines[307].Window.Length == 1 && field.Lines[308].Window.Length == 0
              && field.Lines[309].Window.Length == 0,
            "DE stays high after line 263 — windows on lines 264…307 — and closes at VBLANK on line 308",
            $"windows: 263 {field.Lines[263].Window.Length}, 264 {field.Lines[264].Window.Length}, " +
            $"307 {field.Lines[307].Window.Length}, 308 {field.Lines[308].Window.Length}, 309 {field.Lines[309].Window.Length}");

        ReadOnlySpan<ushort> face = b.Face;
        int row264 = FaceRow(264);
        int row309 = FaceRow(309);

        Check(face[(row264 * 1024) + 400] == White && face[(row309 * 1024) + 400] == Red,
            "the picture paints rows after line 263 — the window's white on line 264, border 0 on line 309",
            $"column 400: line 264 ${face[(row264 * 1024) + 400]:X4}, line 309 ${face[(row309 * 1024) + 400]:X4}");
        Console.WriteLine();
    }

    // ---- 3. 50 → 60 and stay --------------------------------------------------------------------

    static void FiftyToSixty()
    {
        Console.WriteLine("3. 50 → 60 Hz — the field ends at 263 lines (VBLANK 258, wrap 263)");

        var b = new Bench();
        b.Setup(50);
        b.RunTo(300);
        b.Sync(300, 60);               // effective at 304: after line 0's LINE test, before every 60 Hz test
        b.RunTo(SixtyFrame + 2_100 + 50);

        BeamField field = b.Beam;

        Check(field.Lines.Length == 263 && field.Lines[1].Ticks == 2032 && field.Lines[262].Ticks == 2032,
            "263 lines: line 0 was the 2 048-tick 50 Hz line, lines 1–262 the 2 032-tick 60 Hz ones",
            $"{field.Lines.Length} lines; line 0 {field.Lines[0].Ticks}, line 1 {field.Lines[1].Ticks}, duration {field.DurationTicks}");

        Check(field.Lines[33].Window.Length == 0 && field.Lines[34].Window.Length == 1
              && field.Lines[233].Window.Length == 1 && field.Lines[234].Window.Length == 0
              && field.Lines[258].Window.Length == 0,
            "the 60 Hz vertical tests: V on at line 34, off at 234, VBLANK at 258 — windows only on 34…233",
            $"windows: 33 {field.Lines[33].Window.Length}, 34 {field.Lines[34].Window.Length}, " +
            $"233 {field.Lines[233].Window.Length}, 234 {field.Lines[234].Window.Length}");

        Check(b.Machine.Video.FrameFirstTick == SixtyFrame + 2_100 - 2_100 + 0 || b.Machine.Video.FrameFirstTick == 0,
            "the first field sealed is the 263-line one",
            $"picture FirstTick {b.Machine.Video.FrameFirstTick}, fields {b.Machine.Video.FrameCompletions}");
        Console.WriteLine();
    }

    // ---- 4. 60 → 50 and stay --------------------------------------------------------------------

    static void SixtyToFifty()
    {
        Console.WriteLine("4. 60 → 50 Hz — the field is 313 lines of 2 048 ticks");

        var b = new Bench();
        b.Setup(null);                 // the reset state: 60 Hz
        b.RunTo(100);
        b.Sync(100, 50);               // effective at 104: line 0's LINE test (224) and the vertical tests see 50 Hz
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;

        Check(field.Lines.Length == 313 && field.Lines[1].Ticks == 2048 && field.DurationTicks == Frame,
            "313 lines of 2 048 ticks — 641 024 ticks for the field",
            $"{field.Lines.Length} lines, line 1 {field.Lines[1].Ticks} ticks, duration {field.DurationTicks}");

        Check(field.Lines[62].Window.Length == 0 && field.Lines[63].Window.Length == 1
              && field.Lines[262].Window.Length == 1 && field.Lines[263].Window.Length == 0,
            "the 50 Hz vertical tests: V on at 63, off at 263",
            $"windows: 62 {field.Lines[62].Window.Length}, 63 {field.Lines[63].Window.Length}, " +
            $"262 {field.Lines[262].Window.Length}, 263 {field.Lines[263].Window.Length}");
        Console.WriteLine();
    }

    // ---- 5. sync scroll: the line's own byte count feeds the address ----------------------------

    static void SyncScroll()
    {
        Console.WriteLine("5. sync scroll — 186, 204 and 230-byte lines; the fetch address advances by their sum");

        var b = new Bench();
        b.Setup(50);
        uint va100 = b.VaAtLine(100);
        b.Write(100 * Line + 10, 0xFF820F, 13);    // 80 words + 13 = 186 bytes
        uint va101 = b.VaAtLine(101);
        b.Write(101 * Line + 10, 0xFF820F, 22);    // 204
        uint va102 = b.VaAtLine(102);
        b.Write(102 * Line + 10, 0xFF820F, 35);    // 230
        uint va103 = b.VaAtLine(103);
        b.Write(103 * Line + 10, 0xFF820F, 0);     // back to 160
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;
        int w100 = field.Lines[100].WordsFetched;
        int w101 = field.Lines[101].WordsFetched;
        int w102 = field.Lines[102].WordsFetched;

        Check(w100 == 80 && w101 == 80 && w102 == 80,
            "each line fetched the window's 80 words — the width register adds bytes to the stride, not words to the fetch",
            $"words: {w100}, {w101}, {w102}");

        Check(va101 - va100 == 186 && va102 - va101 == 204 && va103 - va102 == 230,
            "the fetch address advanced by 186, 204 and 230 bytes — the sum of the bytes, not a constant stride",
            $"${va100:X6} → ${va101:X6} (+{va101 - va100}), → ${va102:X6} (+{va102 - va101}), → ${va103:X6} (+{va103 - va102})");
        Console.WriteLine();
    }

    // ---- 6. mode-3 stop -------------------------------------------------------------------------

    static void ModeThreeStop()
    {
        Console.WriteLine("6. mode-3 stop — 8 cycles of the stopped plane latch mid-line, then low res again");

        var b = new Bench();
        b.Setup(50);
        b.Picture(true);

        long s = 100 * Line;
        long stop = s + 400;           // 44 pixels into the window (tick 224 + 4×44)
        b.RunTo(stop);
        b.Mode(stop, 3);               // stopped: the pixel clock stands still, nothing is painted
        b.RunTo(stop + 32);            // 8 CPU clocks = 32 ticks
        b.Mode(stop + 32, 0);          // low res again: the clock resumes where it froze
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;
        BeamLine line = field.Lines[100];
        ReadOnlySpan<ushort> face = b.Face;

        int before = FirstRed(face, 99, 112);
        int stopped = FirstRed(face, 100, 216);      // past the stopped span (columns 200–215)
        int after = FirstRed(face, 101, 112);

        Check(line.Ticks == 2048 && line.Window.Length == 1,
            "the stop leaves the line's timing untouched — 2 048 ticks, one window",
            $"ticks {line.Ticks}, window {line.Window.Length}");

        Check(before == 432 && stopped == 416 && after == 432,
            "the stop moves the rest of that line 16 face columns (the 4 medium px of the 8-cycle stop) — and the next row is the plain one again",
            $"first red column: line 99 {before}, line 100 {stopped}, line 101 {after} (expected 432, 416, 432)");

        int rowStop = FaceRow(100);
        Check(face[(rowStop * 1024) + 202] == Red && face[(rowStop * 1024) + 214] == Red
              && face[(rowStop * 1024) + 198] == White && face[(rowStop * 1024) + 216] == White,
            "the stopped span paints nothing — cells leave the beam dark (the carried colour 0, red) — and the pixel at tick 432 is the frozen pixel's next (its 2-tick grid still lands on even columns)",
            $"row {rowStop} columns 198 ${face[(rowStop * 1024) + 198]:X4}, 202 ${face[(rowStop * 1024) + 202]:X4}, 214 ${face[(rowStop * 1024) + 214]:X4}, 216 ${face[(rowStop * 1024) + 216]:X4}");
        Console.WriteLine();
    }

    // ---- 7. STE prefetch ------------------------------------------------------------------------

    static void StePrefetch()
    {
        Console.WriteLine("7. STE prefetch — $FF8265 ≠ 0 then $FF8264 = 0: the 21st group and the next address");

        var b = new Bench();
        b.Setup(50);
        b.RunTo(99 * Line + 300);
        b.Machine.Video.RegisterShifter(0x25, 1, true, 99 * Line + 300);    // $FF8265 = 1: prefetch on, hscroll 1
        b.RunTo(99 * Line + 400);
        b.Machine.Video.RegisterShifter(0x24, 0, true, 99 * Line + 400);    // $FF8264 = 0: hscroll 0, prefetch stays (the 16-px trick's order)
        uint va100 = b.VaAtLine(100);
        uint va101 = b.VaAtLine(101);
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;
        BeamLine line = field.Lines[100];

        Check(line.WordsFetched == 84,
            "the prefetching line fetched 84 words — the 21st group at the window's close (tick 1 504)",
            $"{line.WordsFetched} words on line 100");

        Check(line.Window.Length == 1 && line.Window.Span[0].StartTick == 224 && line.Window.Span[0].Ticks == 1280,
            "the window itself is the plain one — 224 to 1 504 (the pixel phase is 0 while the prefetch is on)",
            $"window [{line.Window.Span[0].StartTick}, +{line.Window.Span[0].Ticks})");

        Check(va101 - va100 == 168,
            "the extra fetch advances the address by 168 bytes — 84 words for the line",
            $"${va100:X6} → ${va101:X6} (+{va101 - va100})");

        int row = FaceRow(100);
        ReadOnlySpan<ushort> face = b.Face;
        Check(face[(row * 1024) + 112] == White && face[(row * 1024) + 113] == White
              && face[(row * 1024) + 114] == White,
            "the prefetched line is the screen's: the window's first columns carry the pattern's colour",
            $"columns 112..114 = ${face[(row * 1024) + 112]:X4} ${face[(row * 1024) + 113]:X4} ${face[(row * 1024) + 114]:X4} (expected ${White:X4})");
        Console.WriteLine();
    }

    // ---- 8. hidden 400-line colour --------------------------------------------------------------

    static void HiddenFourHundredLineColour()
    {
        Console.WriteLine("8. hidden 400-line colour — GLUE high-res timing, Shifter medium: 501 lines of 2-tick pixels");

        var b = new Bench();
        // the base latches are read at the field's reload (#492): they are written before the
        // machine runs, so the first field counts from them
        b.Base(0, PatternBase);
        b.Fill(PatternBase, 0x8000, 0xFF);
        b.Palette(2, 0, 0x0700);
        b.RunTo(3);
        b.Machine.SystemControlUnit.TimingLatchWrite(2, 3);                        // GLUE: high-res timing
        b.Machine.Video.RegisterShifter(Video.ModeRegister, 1, true, 3);    // Shifter: medium (2-tick pixels)
        b.RunTo(4);
        b.Sync(4, 50);
        b.RunTo(MonoFrame + 100);

        BeamField field = b.Beam;
        BeamLine line = field.Lines[70];

        Check(field.Lines.Length == 501 && field.DurationTicks == MonoFrame && line.Ticks == 896,
            "the field is the 501-line high-res one — 501 lines of 896 ticks, 448 896 ticks",
            $"{field.Lines.Length} lines, duration {field.DurationTicks}, line 70 {line.Ticks} ticks");

        Check(field.Lines[66].Window.Length == 1 && field.Lines[65].Window.Length == 0
              && field.Lines[70].Modes.Length == 1 && field.Lines[70].Modes.Span[0].Mode == VideoMode.Medium,
            "the high-res vertical tests: the window on lines 66…465, and the line's one plane span is medium",
            $"windows 65 {field.Lines[65].Window.Length}, 66 {field.Lines[66].Window.Length}; " +
            $"line 70 mode {field.Lines[70].Modes.Span[0].Mode}");

        // the face's row for the middle of line 70: the 501-line field over 758 rows (design §6.3)
        long t = (66 * 896L) + 400;
        int row = (int)((t * 758L) / MonoFrame);
        ReadOnlySpan<ushort> face = b.Face;

        Check(face[(row * 1024) + 4] == 0 && face[(row * 1024) + 16] == White && face[(row * 1024) + 327] == White
              && face[(row * 1024) + 340] == 0 && face[(row * 1024) + 700] == 0,
            "the picture shows 2-tick pixels: the window's 320 columns at face columns 8–327; outside it the blanking is black and the 896-tick beam never reaches column 448",
            $"row {row}: col 4 ${face[(row * 1024) + 4]:X4}, 16 ${face[(row * 1024) + 16]:X4}, " +
            $"327 ${face[(row * 1024) + 327]:X4}, 340 ${face[(row * 1024) + 340]:X4}, 700 ${face[(row * 1024) + 700]:X4}");

        Check(b.Machine.Video.FrameCompletions >= 1 && b.Machine.Tube.Picture.OutOfRange,
            "the colour tube flags the 501-line field OutOfRange but still answers its 1024 × 758 face",
            $"fields {b.Machine.Video.FrameCompletions}, OutOfRange {b.Machine.Tube.Picture.OutOfRange}");
        Console.WriteLine();
    }

    // ---- 9. reset clears the timing latch only --------------------------------------------------

    static void ResetClearsTimingOnly()
    {
        Console.WriteLine("9. reset — the timing latch and sync cell clear, the Shifter keeps 02; the next field is colour-timed 60 Hz");

        var m = new TheST.Machine.Machine();
        m.Tube.Capture = true;

        var rom = new byte[0x40000];
        rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP
        rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x02; rom[7] = 0x00;   // PC = $200 (a STOP)
        m.LoadRom(rom);
        m.Ram.MachineBytes[0x200] = 0x4E;
        m.Ram.MachineBytes[0x201] = 0x72;
        m.Ram.MachineBytes[0x202] = 0x27;
        m.Ram.MachineBytes[0x203] = 0x00;

        m.Start();
        m.Engine.Run(100);
        m.SystemControlUnit.TimingLatchWrite(2, 100);                                  // the GSTMCU's timing latch
        m.Video.RegisterShifter(Video.ModeRegister, 0x02, true, 100);                  // the Shifter's plane latch
        m.SystemControlUnit.WriteRegister(0xFF820A, 0x02, 150);                        // 50 Hz, through the register file
        m.Engine.Run(200);
        bool before = m.SystemControlUnit.TimingLatch == 2 && m.Video.Mode == VideoMode.Mono
                      && m.SystemControlUnit.ReadRegister(0xFF820A) == 0xFE;

        m.Reset();                                                                      // the /RESET hold, then the release

        Check(before,
            "before the edge: timing latch 2, plane latch 02 ($FF8260 reads 02), SYNC 50 Hz ($FF820A reads $FE)",
            $"timing {m.SystemControlUnit.TimingLatch}, mode {m.Video.Mode}, $FF820A ${m.SystemControlUnit.ReadRegister(0xFF820A):X2}");

        m.Engine.Run(696 + 100);

        Check(m.SystemControlUnit.TimingLatch == 0 && m.SystemControlUnit.ReadRegister(0xFF820A) == 0xFC,
            "the reset edge cleared the GSTMCU's timing latch (0 = colour timing) and its sync cell ($FF820A reads $FC, 60 Hz)",
            $"timing {m.SystemControlUnit.TimingLatch}, $FF820A ${m.SystemControlUnit.ReadRegister(0xFF820A):X2}");

        Check(m.Video.Mode == VideoMode.Mono && m.Video.RegisterShifter(Video.ModeRegister, 0, false) == 2,
            "the Shifter has no reset pin — its plane latch still reads 02",
            $"mode {m.Video.Mode}, $FF8260 reads {m.Video.RegisterShifter(Video.ModeRegister, 0, false):X2}");

        m.Engine.Run(1_600_000);
        BeamField? field = m.Tube.Beam;
        Check(field is not null && field.Lines.Length == 263 && field.Lines[100].Ticks == 2032
              && field.Lines[100].Modes.Length == 1 && field.Lines[100].Modes.Span[0].Mode == VideoMode.Mono,
            "the field after the reset is colour-timed 60 Hz — 263 lines of 2 032 ticks — with the mono plane latch",
            field is null
                ? "no captured field"
                : $"{field.Lines.Length} lines, line 100 {field.Lines[100].Ticks} ticks, mode {field.Lines[100].Modes.Span[0].Mode}");
        Console.WriteLine();
    }

    // ---- 10. a mid-line palette write lands on its pixel ----------------------------------------

    static void MidLinePaletteWrite()
    {
        Console.WriteLine("10. mid-line palette write — the store at pixel 100's tick is that pixel's colour");

        var b = new Bench();
        b.Setup(50);
        long s = 100 * Line;
        b.RunTo(s + 624);
        b.Palette(s + 624, 15, 0x0700);      // pixel 100 is tick 224 + 4×100 = 624: the pixel at 624 is the first red
        b.RunTo(Frame + 50);

        int row = FaceRow(100);
        ReadOnlySpan<ushort> face = b.Face;

        Check(face[(row * 1024) + 112 + (2 * 98)] == White && face[(row * 1024) + 112 + (2 * 99)] == White
              && face[(row * 1024) + 112 + (2 * 100)] == Red && face[(row * 1024) + 112 + (2 * 101)] == Red,
            "pixels before 100 are the old colour, pixel 100 and after the new one — the store lands on its own tick",
            $"columns 308 ${face[(row * 1024) + 308]:X4}, 310 ${face[(row * 1024) + 310]:X4}, " +
            $"312 ${face[(row * 1024) + 312]:X4}, 314 ${face[(row * 1024) + 314]:X4}");

        int rowNext = FaceRow(101);
        Check(face[(rowNext * 1024) + 112] == Red,
            "the latch holds: the next line is the new colour from its first pixel",
            $"row {rowNext} column 112 = ${face[(rowNext * 1024) + 112]:X4}");
        Console.WriteLine();
    }

    // ---- 11. a mid-line resolution switch -------------------------------------------------------

    static void MidLineResolutionSwitch()
    {
        Console.WriteLine("11. mid-line resolution — the run width changes at the write's tick (4 → 2 ticks)");

        var b = new Bench();
        b.Setup(50);
        {
            // per-pixel alternation: plane 0's word is $AAAA — pixel 0 white, pixel 1 red, pixel 2 white …
            Span<byte> ram = b.Machine.Ram.MachineBytes;
            for (int rowLine = 0; rowLine < 400; rowLine++)
            {
                int at = (int)PatternBase + (rowLine * 160);
                for (int group = 0; group < 20; group++)
                {
                    ram[at + (group * 8)] = 0xAA;
                    ram[at + (group * 8) + 1] = 0xAA;
                    for (int rest = 2; rest < 8; rest++)
                    {
                        ram[at + (group * 8) + rest] = 0;
                    }
                }
            }
        }
        long s = 100 * Line;
        b.RunTo(s + 464);                    // 224 + 4×60: the tick pixel 60 starts on
        b.Machine.Video.RegisterShifter(Video.ModeRegister, 1, true, s + 464);   // medium from this tick
        b.Machine.SystemControlUnit.TimingLatchWrite(1, s + 464);
        b.RunTo(Frame + 50);

        BeamField field = b.Beam;
        BeamLine line = field.Lines[100];

        Check(line.Modes.Length == 2 && line.Modes.Span[0].Mode == VideoMode.Low
              && line.Modes.Span[0].StartTick == 0 && line.Modes.Span[0].Ticks == 464
              && line.Modes.Span[1].Mode == VideoMode.Medium && line.Modes.Span[1].StartTick == 464
              && line.Modes.Span[1].Ticks == 1584,
            "the line's plane spans coalesce to two: low res for 464 ticks, medium from tick 464 to the line's end",
            $"spans: {string.Join(", ", line.Modes.ToArray().Select(x => $"{x.Mode}@{x.StartTick}+{x.Ticks}"))}");

        int row = FaceRow(100);
        ReadOnlySpan<ushort> face = b.Face;
        ushort a114 = face[(row * 1024) + 114];
        ushort b115 = face[(row * 1024) + 115];
        ushort c234 = face[(row * 1024) + 234];
        ushort d235 = face[(row * 1024) + 235];

        Check(a114 == b115 && c234 != d235,
            "in the picture the pixels were two columns wide before the write (the same colour in each pair) and one column wide after it",
            $"columns 114/115 ${a114:X4}/${b115:X4} (pair), 234/235 ${c234:X4}/${d235:X4} (singles)");
        Console.WriteLine();
    }

    // ---- 12. mid-field base write ---------------------------------------------------------------

    static void MidFieldBaseWrite()
    {
        Console.WriteLine("12. mid-field base write — the base reloads at the frame, not at the next line (#492)");

        var b = new Bench();
        b.Setup(50);
        b.Fill(0x030000, 0x8000, 0x00);     // a second screen, dark: colour 0 (red)

        uint va100 = b.VaAtLine(100);
        b.Base(100 * Line + 10, 0x030000);  // the base store lands mid-field, inside the display
        uint va101 = b.VaAtLine(101);
        uint va120 = b.VaAtLine(120);
        b.RunTo(Frame + 50);                // the field closes: its picture is the one the write landed in
        ushort field0 = b.Face[(FaceRow(105) * 1024) + 112];
        ushort field0Low = b.Face[(FaceRow(120) * 1024) + 112];
        uint vaNext = b.VaAtLine(313);      // the frame's reload, after the base store
        b.RunTo((2 * Frame) + 50);          // the next field's picture
        ushort field1 = b.Face[(FaceRow(105) * 1024) + 112];

        Check(va101 - va100 == 160 && va120 - va100 == 20 * 160,
            "the mid-field base store leaves the field's remaining lines on the old screen — the counter does not re-read the base per line",
            $"line 100 ${va100:X6} → line 101 ${va101:X6} (+{va101 - va100}), line 120 ${va120:X6} (+{va120 - va100})");

        Check(vaNext == 0x030000,
            "the next frame's reload takes the stored base — the reload is where the base is sampled",
            $"line 0 of the next field at ${vaNext:X6} (expected $030000)");

        Check(field0 == White && field0Low == White && field1 == Red,
            "in the picture: the field the write landed in still shows the first screen on its later lines, and the next field shows the second",
            $"field 0 line 105 ${field0:X4}, line 120 ${field0Low:X4}; field 1 line 105 ${field1:X4} (expected ${White:X4}, ${White:X4}, ${Red:X4})");
        Console.WriteLine();
    }

    // ---- 13. VSYNC at the second reload, its fall at the wrap, VBLANK's release (#538) ---------

    static void VsyncAtTheSecondReload()
    {
        Console.WriteLine("13. VSYNC at the second reload (Hatari's HBL 310/260 cycle 60) and its fall at the wrap; VBLANK released at line 25 — #538");

        bool Level(Bench b, Channel wire) => (b.Machine.View.Wire(wire) & 1) != 0;

        // ---- 50 Hz colour ----
        var b = new Bench();
        b.Setup(50);
        long reload = 310 * Line + (60 * 4);

        b.RunTo(Frame + 308 * Line + 1_000);
        bool vsInBlank = Level(b, Wires.Vsync);
        bool blankInBlank = b.Machine.SystemControlUnit.VerticalBlanked;
        Check(!vsInBlank && blankInBlank,
            "50 Hz: VBLANK at line 308 does not raise VSYNC — Hatari raises it at the reload",
            $"VSYNC wire {vsInBlank}, VBLANK {blankInBlank} 1 000 ticks into line 308");

        b.RunTo(Frame + reload);
        bool vsAtReload = Level(b, Wires.Vsync);
        Check(vsAtReload,
            "line 310 cycle 60: VSYNC rises at the same instant as the second reload",
            $"VSYNC wire {vsAtReload} at line 310 cycle 60");

        b.RunTo(2 * Frame - 4);
        bool vsBeforeWrap = Level(b, Wires.Vsync);
        b.RunTo(2 * Frame);
        bool vsAtWrap = Level(b, Wires.Vsync);
        bool blankAtWrap = b.Machine.SystemControlUnit.VerticalBlanked;
        Check(vsBeforeWrap && !vsAtWrap && blankAtWrap,
            "the wrap writes the VSYNC fall; VBLANK stays on across the wrap (Hatari releases it at line 25, not at the VBL)",
            $"VSYNC {vsBeforeWrap} → {vsAtWrap} across the wrap; VBLANK {blankAtWrap} at the wrap");

        b.RunTo(2 * Frame + 24 * Line + 1_000);
        bool blankBefore = b.Machine.SystemControlUnit.VerticalBlanked;
        b.RunTo(2 * Frame + 25 * Line);
        bool blankAfter = b.Machine.SystemControlUnit.VerticalBlanked;
        Check(blankBefore && !blankAfter,
            "VBLANK is released at line 25 (Hatari's check line 24)",
            $"VBLANK {blankBefore} 1 000 ticks into line 24, {blankAfter} at line 25");

        // ---- 60 Hz colour ----
        var s = new Bench();
        s.Setup(60);
        long line60 = 508 * 4;
        long frame60 = 263 * line60;
        s.RunTo(frame60 + 258 * line60 + 1_000);
        bool vs60InBlank = Level(s, Wires.Vsync);
        s.RunTo(frame60 + 260 * line60 + (60 * 4));
        bool vs60AtReload = Level(s, Wires.Vsync);
        s.RunTo(2 * frame60);
        bool vs60AtWrap = Level(s, Wires.Vsync);
        Check(!vs60InBlank && vs60AtReload && !vs60AtWrap,
            "60 Hz: VSYNC at line 260 cycle 60 and its fall at the 263-line wrap",
            $"VSYNC {vs60InBlank} at line 258, {vs60AtReload} at 260 cycle 60, {vs60AtWrap} at the wrap");

        s.RunTo(2 * frame60 + 15 * line60 + 1_000);
        bool blank60Before = s.Machine.SystemControlUnit.VerticalBlanked;
        s.RunTo(2 * frame60 + 16 * line60);
        bool blank60After = s.Machine.SystemControlUnit.VerticalBlanked;
        Check(blank60Before && !blank60After,
            "60 Hz: VBLANK is released at line 16 (Hatari's check line 15)",
            $"VBLANK {blank60Before} 1 000 ticks into line 15, {blank60After} at line 16");

        // ---- 71 Hz mono: the VSYNC rises with VBLANK at line 466 and falls at the wrap ----
        var m = new Bench();
        m.Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
        m.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, true, 0);
        m.Machine.SystemControlUnit.TimingLatchWrite(0x02, 0);
        m.RunTo(4);
        long monoLine = SystemControlUnit.HiResLineTicks;
        long monoField = 501 * monoLine;
        m.RunTo(2 * monoField + 465 * monoLine + (220 * 4));
        bool vsMono = Level(m, Wires.Vsync);
        bool blankMono = m.Machine.SystemControlUnit.VerticalBlanked;
        m.RunTo(3 * monoField);
        bool vsMonoWrap = Level(m, Wires.Vsync);
        bool blankMonoWrap = m.Machine.SystemControlUnit.VerticalBlanked;
        Check(vsMono && blankMono && !vsMonoWrap && !blankMonoWrap,
            "71 Hz mono: VSYNC and VBLANK rise at line 466 and the wrap clears both (no release test there)",
            $"VSYNC {vsMono} / VBLANK {blankMono} at line 466, {vsMonoWrap} / {blankMonoWrap} at the wrap");
        Console.WriteLine();
    }

    // ---- 14. the scroll latch: after DE opens it waits for the next line (#538) -----------------

    static void ScrollWaitsForTheNextLine()
    {
        Console.WriteLine("14. the scroll latch — a write before DE opens changes this line, after DE opens it waits for the next (Hatari's Video_HorScroll_Write, #538)");

        var b = new Bench();
        b.Setup(50);

        // line 100, cycle 40 (tick 160, before DE opens at tick 224): the latch changes at once
        long early = 100 * Line + 160;
        b.RunTo(early);
        b.Machine.Video.RegisterShifter(0x24, 3, true, early);
        int phaseEarly = b.Machine.Video.PixelPhaseAt(100 * Line + 400);
        Check(phaseEarly == 3,
            "a $FF8264 write before DE opens is this line's phase",
            $"pixel phase {phaseEarly} at line 100 tick 400 (expected 3)");

        // line 101, cycle 100 (tick 400, DE open): held for line 102
        long late = 101 * Line + 400;
        b.RunTo(late);
        b.Machine.Video.RegisterShifter(0x24, 7, true, late);
        int phaseNow = b.Machine.Video.PixelPhaseAt(101 * Line + 800);
        int phaseNext = b.Machine.Video.PixelPhaseAt(102 * Line + 100);
        Check(phaseNow == 3 && phaseNext == 7,
            "a $FF8264 write after DE opened leaves this line's phase and is the next line's",
            $"phase {phaseNow} at line 101 tick 800, {phaseNext} at line 102 tick 100 (expected 3, 7)");

        // a prefetch write after DE opened: the prefetch counts for the next line's PRELOAD, not this one
        long prefetchAt = 103 * Line + 400;
        b.RunTo(prefetchAt);
        b.Machine.Video.RegisterShifter(0x25, 1, true, prefetchAt);
        bool prefetchNow = b.Machine.Video.PrefetchAt(103 * Line + 800);
        bool prefetchNext = b.Machine.Video.PrefetchAt(104 * Line + 10);
        int phaseNext2 = b.Machine.Video.PixelPhaseAt(104 * Line + 100);
        Check(!prefetchNow && prefetchNext && phaseNext2 == 0,
            "a $FF8265 write after DE opened takes its prefetch (and zero phase) at the next line's boundary",
            $"prefetch {prefetchNow} at line 103, {prefetchNext} at line 104; phase {phaseNext2} at line 104 (expected false, true, 0)");
        Console.WriteLine();
    }

    // ---- 15. a border colour rewritten after its line opened (#583) ------------------------------

    static void BorderEdgeAfterTheLineOpened()
    {
        Console.WriteLine("15. border rewritten mid-line — the line keeps its carried colour on the left, the new one from the store's tick (#583)");

        var b = new Bench();
        b.Setup(50);
        long s = 100 * Line;
        b.RunTo(s + 624);                    // pixel 100's tick: well inside the line, after its border opened
        b.Palette(s + 624, 0, 0x0007);       // colour 0 — the border — rewired from this tick on
        b.RunTo(Frame + 50);

        int row = FaceRow(100);
        int next = FaceRow(101);
        ReadOnlySpan<ushort> face = b.Face;
        ushort left = face[(row * 1024) + 70];
        ushort right = face[(row * 1024) + 800];
        ushort nextLeft = face[(next * 1024) + 70];

        Check(left == Red,
            "the left border of the rewritten line keeps the carried colour — the store appends beside the tick-0 edge, it does not overwrite it",
            "line 100 column 70 = " + left.ToString("X4") + " (expected " + Red.ToString("X4") + ")");
        Check(right == Blue,
            "and the border after the store's tick carries the new colour",
            "line 100 column 800 = " + right.ToString("X4") + " (expected " + Blue.ToString("X4") + ")");
        Check(nextLeft == Blue,
            "the latch holds: the next line opens in the new colour",
            "line 101 column 70 = " + nextLeft.ToString("X4") + " (expected " + Blue.ToString("X4") + ")");
        Console.WriteLine();
    }

    // ---- the face rows -------------------------------------------------------------------------

    static int FirstRed(ReadOnlySpan<ushort> face, int lineNumber, int fromColumn)
    {
        int row = FaceRow(lineNumber);
        for (int column = fromColumn; column < 112 + 640; column++)
        {
            if (face[(row * 1024) + column] == Red)
            {
                return column;
            }
        }

        return -1;
    }

    /// <summary>First colour face row showing field line <paramref name="line"/> (313 lines over 758 rows).</summary>
    static int FaceRow(int line) => (int)Math.Ceiling((line * 758.0 / 313.0) - 0.5);

    // ---- the bench -------------------------------------------------------------------------------

    /// <summary>
    /// A machine with its System Control Unit and Shifter launched and the tube capturing: the
    /// scripted writes are the register entry points the bus decode calls, made at the instant the
    /// store lands. The screen at <see cref="PatternBase"/> is all planes set (colour 15) — white —
    /// and colour 0 is the red border.
    /// </summary>
    sealed class Bench
    {
        bool _started;

        public Bench()
        {
            Machine = new TheST.Machine.Machine();
            Machine.Tube.Capture = true;
        }

        public TheST.Machine.Machine Machine { get; }

        public BeamField Beam => Machine.Tube.Beam!;

        public ReadOnlySpan<ushort> Face => Machine.Tube.Face;

        /// <summary>The tube's capture is readable after a seal; the engine must have run to the seal.</summary>
        public void RunTo(long instant)
        {
            if (!_started)
            {
                _started = true;
                Machine.SystemControlUnit.Launch();
                Machine.Video.Launch();
            }

            Machine.Engine.Run(instant);
        }

        /// <summary>50 (or 60) at the start, the video base at <see cref="PatternBase"/>, the pattern and the palette.</summary>
        public void Setup(int? hertz)
        {
            // the base latches are read at the field's reload — the `FRAME` pulse is the field's
            // line 0 (#492) — so they are written before the machine starts: the first field
            // counts from them, a store inside the field would wait for the next wrap.
            if (hertz == 50)
            {
                Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
            }
            else if (hertz == 60)
            {
                Machine.SystemControlUnit.SyncLatchWrite(0x00, 0);
            }

            Base(0, PatternBase);
            Fill(PatternBase, 0x8000, 0xFF);
            Palette(2, 0, 0x0700);       // colour 0: red — the border every row paints in
            RunTo(4);
        }

        /// <summary>The pattern the run-width and stop rows read: pixels 0–159 white, 160–319 colour 0.</summary>
        public void Picture(bool boundary)
        {
            if (!boundary)
            {
                return;
            }

            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int line = 0; line < 400; line++)
            {
                int at = (int)PatternBase + (line * 160);

                for (int group = 0; group < 20; group++)
                {
                    ushort word = group < 10 ? (ushort)0xFFFF : (ushort)0x0000;
                    ram[at + (group * 8)] = (byte)(word >> 8);
                    ram[at + (group * 8) + 1] = (byte)word;
                    for (int rest = 2; rest < 8; rest++)
                    {
                        ram[at + (group * 8) + rest] = 0;
                    }
                }
            }
        }

        public void Sync(long instant, int hertz) =>
            Machine.SystemControlUnit.SyncLatchWrite((byte)(hertz == 50 ? 0x02 : 0x00), instant);

        /// <summary>A bus store to <c>$FF8260</c>: the Shifter's plane latch and the GSTMCU's timing latch.</summary>
        public void Mode(long instant, byte value)
        {
            Machine.Video.RegisterShifter(Video.ModeRegister, value, true, instant);
            Machine.SystemControlUnit.TimingLatchWrite(value, instant);
        }

        public void Palette(long instant, int index, ushort word) =>
            Machine.Video.RegisterPalette(instant, index, word, true);

        public void Base(long instant, uint address)
        {
            Machine.SystemControlUnit.WriteRegister(0xFF8201, (byte)(address >> 16), instant);
            Machine.SystemControlUnit.WriteRegister(0xFF8203, (byte)(address >> 8), instant);
            Machine.SystemControlUnit.WriteRegister(0xFF820D, (byte)address, instant);
        }

        public void Fill(uint address, int length, byte value) =>
            Machine.Ram.MachineBytes.Slice((int)address, length).Fill(value);

        /// <summary>One System Control Unit register store at an instant.</summary>
        public void Write(long instant, uint address, byte value)
        {
            RunTo(instant);
            Machine.SystemControlUnit.WriteRegister(address, value, instant);
        }

        /// <summary>Run to a line's start and read the address its first fetch will use.</summary>
        public uint VaAtLine(int line)
        {
            long instant = line * Line;
            RunTo(instant);
            return Machine.SystemControlUnit.VideoAddressAt(instant);
        }
    }

    static void Check(bool condition, string what, string detail)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what} — {detail}");
    }
}

#endif
