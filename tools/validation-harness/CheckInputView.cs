using System.Reflection;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using Projection = TheST.Emulator.View.ControllersViewProjection;
using View = TheST.Emulator.View.ControllersView;

namespace TheST.Harness;

/// <summary>
/// <c>check-input-view</c> — #152's witness: the input view's projection reproduces
/// <c>design/input-path.md</c> §5.2–§5.3 and §8, one printed assertion per sentence of the ticket's
/// Done-when list.
///
/// <para>
/// <b>A sample no check can see is a picture, not a model.</b> The four faces are drawn from one
/// <c>Controllers.Sample(now)</c> and each is asserted against what the chip itself answers at the same
/// instant: the matrix against <c>CellClosed</c> and the table, the wheels against
/// <c>Phase</c>/<c>Pending</c>/<c>Accumulator</c>, the stick against <c>DirectionLines</c> and
/// <c>ButtonLines</c>, the strip against the counters. The rows that measure *agreement over a run* —
/// the make and its break, the debounce, the threshold, the record — drive the real chip through the
/// engine and read the bytes off the ACIA, so a projection that invented a state could not pass.
/// </para>
///
/// <para>
/// <b>The expectations are recomputed here, not asked of the view.</b> The Gray walk, the one-hot
/// pattern, the record's two bytes (<c>$FF</c> + <c>%x000yyyy</c>) and the port's active-low nibble are
/// written out in this file from §5.2's prose; the view's own switches are what the rows test.
/// </para>
///
/// <para>
/// <b>The purity rows are the point of a projection.</b> The same sample answers identically after the
/// machine has moved on, and a stale sample still draws its own instant — the row a renderer with a
/// cached phase fails. The two guards <c>references/host-view.md</c> asks of every projection close the
/// file: the mirror enum names exactly the model's members, and no <c>TheST.Machine</c> type appears in
/// the Emulator's public surface (ADR 0016 §2).
/// </para>
/// </summary>
internal static class InputViewChecks
{
    /// <summary>One character at ÷64: 10 bits × 640 ticks a bit at 500 kHz ÷ 64 (design §2).</summary>
    const long Char = 40_960;

    /// <summary>The column block's 44 µs at 32 MHz — derived, K1 open (design §5.2).</summary>
    const long Column = 1_408;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-input-view — #152: the matrix, the ball's wheels, the stick's contacts, one sample");
        Console.WriteLine();

        Mirrors();
        TheSampleIsTheChips();
        TheMatrix();
        TheMakeAndTheBreak();
        TheDebounceReDrivesItsColumn();
        TheWheels();
        TheThreshold();
        TheYOrigin();
        TheStick();
        TheStrip();
        Purity();
        Surface();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "input-view PASS" : $"input-view FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 0. The view's vocabulary is the model's, member for member (ADR 0016 §2).
    // =========================================================================================
    static void Mirrors()
    {
        Console.WriteLine("The mirror — the stick's modes, name for name");

        var view = Enum.GetNames<StickReporting>();
        var model = Enum.GetNames<TheST.Machine.Chips.StickMode>();
        bool same = view.Length == model.Length && view.All(name => model.Contains(name));
        Check(same,
            $"the stick-mode mirror names the same {model.Length} members as the model",
            same ? string.Join(" ", view) : $"view: {string.Join(" ", view)} / model: {string.Join(" ", model)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 1. The sample gathers, it does not model: every field is the chip's own accessor.
    // =========================================================================================
    static void TheSampleIsTheChips()
    {
        Console.WriteLine("The sample — every field is an accessor, read once, in the chip's own units");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Chip.Press(0x1E, 2_000);                                    // 'A'
        bench.Chip.Move(3, -2, left: true, right: false, 2_000);          // a hand, both axes
        bench.Chip.Stick(1, up: true, down: false, left: true, right: false, trigger: true, 2_000);
        bench.Run(40_000);

        var sample = bench.Chip.Sample(40_000);

        int wrongCell = -1;
        int wrongCode = -1;
        for (int cell = 0; cell < Controllers.Cells; cell++)
        {
            if (wrongCell < 0 && sample.Matrix.Cells[cell] != bench.Chip.CellClosed(cell))
            {
                wrongCell = cell;
            }

            if (wrongCode < 0 && sample.Matrix.Codes[cell] != Controllers.Scancode(cell))
            {
                wrongCode = cell;
            }
        }

        Check(wrongCell < 0 && wrongCode < 0 && sample.Matrix.Cells.Length == Controllers.Cells,
            $"the 120 cells' closed state and make codes are CellClosed and Scancode, cell for cell",
            wrongCell < 0 && wrongCode < 0
                ? $"{Controllers.Cells} cells, {sample.Matrix.Pressed} closed, {sample.Matrix.Codes.Count(code => code != 0)} codes"
                : $"cell {Math.Max(wrongCell, wrongCode)} disagrees with the chip");

        // The walk's own rule: after N columns the counter names N mod 15 + 1, and the pattern is
        // one bit low at that line. The DR1 byte is recomputed here from the gathered cells, so the
        // gather cannot answer a byte the matrix does not close.
        int expectedColumn = (int)(bench.Chip.ColumnsScanned % Controllers.Columns) + 1;
        byte expectedLines = 0;
        for (int row = 0; row < Controllers.Rows; row++)
        {
            if (sample.Matrix.Cells[((expectedColumn - 1) * Controllers.Rows) + row])
            {
                expectedLines |= (byte)(1 << row);
            }
        }

        Check(sample.Matrix.Column == expectedColumn && sample.Matrix.Pattern == 1 << expectedColumn
              && sample.Matrix.ReadLines == expectedLines,
            "the driven column, its pattern and the DR1 byte are the walk's own",
            $"column {sample.Matrix.Column} after {bench.Chip.ColumnsScanned} columns, " +
            $"pattern ${sample.Matrix.Pattern:x4}, DR1 ${sample.Matrix.ReadLines:x2}");

        Check(sample.Pointer.PhaseX == bench.Chip.Phase(0) && sample.Pointer.PhaseY == bench.Chip.Phase(1)
              && sample.Pointer.PendingX == bench.Chip.Pending(0) && sample.Pointer.PendingY == bench.Chip.Pending(1)
              && sample.Pointer.AccumulatorX == bench.Chip.Accumulator(0)
              && sample.Pointer.AccumulatorY == bench.Chip.Accumulator(1)
              && sample.Pointer.ThresholdX == bench.Chip.Threshold(0)
              && sample.Pointer.ThresholdY == bench.Chip.Threshold(1)
              && sample.Pointer.YOrigin == bench.Chip.YOrigin,
            "the two pairs' phase, owed counts, accumulators, thresholds and Y origin are the chip's",
            $"X {sample.Pointer.PhaseX}/{sample.Pointer.PendingX}/{sample.Pointer.AccumulatorX}, " +
            $"Y {sample.Pointer.PhaseY}/{sample.Pointer.PendingY}/{sample.Pointer.AccumulatorY}, " +
            $"threshold {sample.Pointer.ThresholdX},{sample.Pointer.ThresholdY}, origin {sample.Pointer.YOrigin}");

        Check(sample.Pointer.LeftButton == bench.Chip.LeftButton && sample.Pointer.RightButton == bench.Chip.RightButton
              && sample.Pointer.MouseOn == bench.Chip.MouseOn,
            "and its two buttons and the mouse's mode bit are the lines' own",
            $"left {sample.Pointer.LeftButton}, right {sample.Pointer.RightButton}, mouse {sample.Pointer.MouseOn}");

        Check(sample.Stick.Level == bench.Chip.StickLevel && sample.Stick.Trigger == bench.Chip.TriggerLevel
              && sample.Stick.DirectionLines == bench.Chip.DirectionLines
              && sample.Stick.ButtonLines == bench.Chip.ButtonLines
              && sample.Stick.Mode == bench.Chip.Mode,
            "port 1's level, trigger, the two port bytes and the mode are the chip's",
            $"level ${sample.Stick.Level:x1}, trigger {sample.Stick.Trigger}, " +
            $"DR4 ${sample.Stick.DirectionLines:x2}, DR2 ${sample.Stick.ButtonLines:x2}, {sample.Stick.Mode}");

        var strip = sample.Strip;
        Check(strip.RingUsed == bench.Chip.RingUsed && strip.RingCells == Controllers.RingCells
              && strip.ResetWindowOpen == bench.Chip.ResetWindowOpen
              && strip.ResetWindowClosesAt == bench.Chip.ResetWindowClosesAt
              && strip.BytesSent == bench.Chip.BytesSent && strip.Passes == bench.Chip.Passes
              && strip.MouseRecords == bench.Chip.MouseRecords && strip.StickRecords == bench.Chip.StickRecords
              && strip.CountsSpent == bench.Chip.CountsSpent && strip.LostCounts == bench.Chip.LostCounts,
            "and the strip's window, ring and counters are the chip's, at the same instant",
            $"ring {strip.RingUsed}/{strip.RingCells}, passes {strip.Passes}, sent {strip.BytesSent}, " +
            $"records mouse {strip.MouseRecords} / stick {strip.StickRecords}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The matrix face: the grid, the make code in the square, the driven column, the read lines.
    // =========================================================================================
    static void TheMatrix()
    {
        Console.WriteLine("The matrix — a 15 × 8 grid, the make code in its square, the lit line, the re-sample");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Chip.Press(0x1E, 2_000);                                    // 'A', one cell
        bench.Run(40_000);

        var view = Projection.Of(bench.Chip.Sample(40_000));
        var matrix = view.Matrix;

        Check(matrix.Columns == 15 && matrix.Rows == 8 && matrix.Cells.Length == 120,
            "the face is the chip's fifteen by eight grid",
            $"{matrix.Columns} × {matrix.Rows} = {matrix.Cells.Length} cells");

        bool placed = true;
        foreach (var cell in matrix.Cells)
        {
            if (cell.Column != (cell.Index / 8) + 1 || cell.Row != cell.Index % 8
                || cell.Make != Controllers.Scancode(cell.Index))
            {
                placed = false;
            }
        }

        Check(placed, "each cell sits at its own (column, row) and carries the table's make code",
            $"{matrix.Cells.Count(cell => cell.Make != 0)} of {matrix.Cells.Length} cells carry a code");

        var a = matrix.Cells.First(cell => cell.Make == 0x1E);
        Check(a.Closed && a.Column == 5 && a.Row == 4 && bench.Chip.CellClosed(a.Index),
            "'A' ($1E) is closed in drive line 5's row 4, and the chip agrees",
            $"column {a.Column}, row {a.Row}, cell {a.Index}, closed {a.Closed}");

        Check(matrix.Pressed == 1 && matrix.Cells.Count(cell => cell.Closed) == 1,
            "one closed cell on the picture, one on the chip",
            $"{matrix.Pressed} pressed, {matrix.Cells.Count(cell => cell.Closed)} drawn closed");

        Check(matrix.DrivenColumn is >= 1 and <= 15 && matrix.Pattern == 1 << matrix.DrivenColumn,
            "the lit line is the pattern's one low bit — the column the next pass drives",
            $"column {matrix.DrivenColumn}, pattern ${matrix.Pattern:x4} = 1 << {matrix.DrivenColumn}");

        // The eight read lines are the driven column's own cells, in DR1's row order: the picture's
        // byte and the grid cannot disagree because the byte is recomputed from the grid here.
        bool lines = true;
        for (int row = 0; row < matrix.Rows; row++)
        {
            bool closed = matrix.At(matrix.DrivenColumn, row).Closed;
            if (matrix.RowClosed(row) != closed)
            {
                lines = false;
            }
        }

        Check(lines, "DR1's eight bits are the driven column's eight cells, bit 0 the first row",
            $"${matrix.ReadLines:x2} at column {matrix.DrivenColumn}");

        // The same byte at the instant the walk drives the closed cell's own column — a column with
        // nothing closed would let a zeroed DR1 pass the row above.
        long atCell = 40_000;
        bool drove = false;
        for (int pass = 1; pass <= 2 * Controllers.Columns && !drove; pass++)
        {
            atCell += Column;
            bench.Run(atCell);
            var at = Projection.Of(bench.Chip.Sample(atCell)).Matrix;
            if (at.DrivenColumn != a.Column)
            {
                continue;
            }

            drove = true;
            Check(at.ReadLines == 1 << a.Row,
                $"and DR1 at column {a.Column} answers row {a.Row}'s bit as 'A' closes it",
                $"${at.ReadLines:x2} — expected ${1 << a.Row:x2}");
        }

        if (!drove)
        {
            Check(false, "the walk reaches the closed cell's column within two passes", "no sample had the column lit");
        }

        // One pass of fifteen samples: the walk lights each line once, in order. A debounce would repeat
        // a column (row 4 measures that one); nothing here disturbs the walk, so the sequence is exact.
        var walk = new Bench();
        walk.Program(1_000);
        var walked = new List<int>();
        for (int pass = 1; pass <= 16; pass++)
        {
            long at = pass * Column;
            walk.Run(at);
            walked.Add(Projection.Of(walk.Chip.Sample(at)).Matrix.DrivenColumn);
        }

        bool inOrder = true;
        for (int index = 1; index < walked.Count; index++)
        {
            if (walked[index] != ((walked[index - 1] % 15) + 1))
            {
                inOrder = false;
            }
        }

        Check(inOrder && walked.Distinct().Count() == Controllers.Columns,
            "fifteen passes light the fifteen lines in the walk's order, and the sixteenth wraps",
            string.Join(" → ", walked));

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. A key pressed and released between two samples: the cell moves, and the break follows.
    // =========================================================================================
    static void TheMakeAndTheBreak()
    {
        Console.WriteLine("A key between two samples — the cell closes and opens, the wire carries make and break");

        var bench = new Bench();
        bench.Program(1_000);
        long at = 4 * Column;

        bench.Chip.Press(0x1E, at);
        long cursor = at;
        byte make = Await(bench, ref cursor);
        var down = Projection.Of(bench.Chip.Sample(cursor));

        bench.Chip.Release(0x1E, cursor);
        byte brk = Await(bench, ref cursor);
        var up = Projection.Of(bench.Chip.Sample(cursor));

        var a = down.Matrix.Cells.First(cell => cell.Make == 0x1E);
        Check(down.Matrix.Pressed == 1 && a.Closed,
            "the first sample draws the cell closed while the hand holds it",
            $"pressed {down.Matrix.Pressed}, cell {a.Index} closed {a.Closed}");
        Check(make == 0x1E,
            "and the wire carried its make byte, $1E",
            $"read ${make:x2} — expected $1E");

        Check(up.Matrix.Pressed == 0 && !up.Matrix.Cells.First(cell => cell.Make == 0x1E).Closed,
            "the second sample draws it open — the cell moved between the two samples",
            $"pressed {up.Matrix.Pressed}");
        Check(brk == 0x9E,
            "and the break is the make with bit 7, the firmware's polarity",
            $"read ${brk:x2} — expected $9E");
    }

    // =========================================================================================
    // 4. The debounce: the two reads disagree, and next pass drives the same column again.
    // =========================================================================================
    static void TheDebounceReDrivesItsColumn()
    {
        Console.WriteLine("The debounce — a press inside the two reads' window repeats the column, then reports");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Run(4 * Column);                                   // four passes: the walk is about to drive 5

        long inside = 5 * Column + 100;                          // stamped between the column's two reads
        bench.Chip.Press(0x1E, inside);
        bench.Run(5 * Column + 400);

        var debounced = Projection.Of(bench.Chip.Sample(5 * Column + 400));
        long cursor = 5 * Column + 400;
        bench.Run(6 * Column + 400);
        var resampled = Projection.Of(bench.Chip.Sample(6 * Column + 400));
        byte make = Await(bench, ref cursor);

        Check(bench.Chip.Debounces >= 1 && debounced.Matrix.DrivenColumn == 5,
            "the pass found its two reads disagreeing and re-drives the same column",
            $"{bench.Chip.Debounces} debounce(s), column {debounced.Matrix.DrivenColumn} still lit");
        Check(resampled.Matrix.DrivenColumn == 6 && make == 0x1E,
            "and the next pass reports the key and moves on",
            $"column {resampled.Matrix.DrivenColumn}, the wire read ${make:x2}");
    }

    // =========================================================================================
    // 5. The wheels: one state a count on the Gray walk, and they stop with the hand.
    // =========================================================================================
    static void TheWheels()
    {
        Console.WriteLine("The ball — two wheels, one Gray state a count, and the hand's remainder");

        var bench = new Bench();
        bench.Program(1_000);
        SendCommand(bench, 2_000, [0x0B, 0x04, 0x04]);            // the mark at four: nothing drains mid-walk
        bench.Run(200_000);

        long start = ((bench.Now / Column) + 1) * Column;        // the pass the walk is about to drive
        bench.Chip.Move(3, 0, left: false, right: false, start + Column);   // three counts on X only

        var states = new List<string>();
        var owed = new List<int>();
        var deltas = new List<int>();
        for (int pass = 0; pass <= 4; pass++)
        {
            long at = start + (pass * Column);
            bench.Run(at);
            var wheel = Projection.Of(bench.Chip.Sample(at)).Pointer.X;
            states.Add(wheel.State);
            owed.Add(wheel.Pending);
            deltas.Add(wheel.Accumulator);
        }

        Check(string.Join(" ", states) == "00 01 11 10 10",
            "X's pair walks 00 → 01 → 11 → 10 and holds — one state a count, no fabricated step",
            string.Join(" → ", states));
        Check(string.Join(",", owed) == "0,2,1,0,0",
            "the counts the hand still owes fall by one a pass and reach zero",
            $"pending {string.Join(",", owed)}");
        Check(string.Join(",", deltas) == "0,1,2,3,3",
            "and the decoder's delta is the three counts, then nothing while the hand is still",
            $"accumulator {string.Join(",", deltas)}");

        var y = Projection.Of(bench.Chip.Sample(start + (5 * Column))).Pointer.Y;
        Check(y.Phase == 0 && y.Accumulator == 0 && !y.Owes,
            "the other axis never moved — the two pairs are independent",
            $"Y phase {y.Phase}, delta {y.Accumulator}, state {y.State}");

        var wheelNow = Projection.Of(bench.Chip.Sample(start + (5 * Column))).Pointer.X;
        Check(wheelNow.Threshold == 4 && wheelNow.LineA && !wheelNow.LineB,
            "the drawn wheel carries $0B's mark and the state's two lines, a renderer's own bits",
            $"threshold {wheelNow.Threshold}, state {wheelNow.State}, lines A {wheelNow.LineA} B {wheelNow.LineB}");
    }

    // =========================================================================================
    // 6. The threshold: below the mark a report waits; at it, a busy ring makes it wait longer.
    // =========================================================================================
    static void TheThreshold()
    {
        Console.WriteLine("The threshold — a delta below the mark, then at it while the ring is busy");

        var bench = new Bench();
        bench.Program(1_000);
        SendCommand(bench, 2_000, [0x0B, 0x05, 0x05]);            // the mark is five counts each way
        bench.Run(200_000);

        long at = 200_000;
        bench.Chip.Move(4, 0, left: false, right: false, at);
        for (int pass = 0; pass < 5; pass++)
        {
            bench.Run(at + (pass * Column) + 4 * Column);
        }

        var below = Projection.Of(bench.Chip.Sample(bench.Now)).Pointer;
        Check(below.X.Accumulator == 4 && below.X.Threshold == 5 && !below.ThresholdReached
              && below.X.Owes == false && bench.Chip.MouseRecords == 0,
            "four counts against a mark of five are drawn as 4 of 5, and no record is built",
            $"X delta {below.X.Accumulator} of {below.X.Threshold}, records {bench.Chip.MouseRecords}");

        // The mark crossed while the ring holds an unsent report: the chip's own gate is
        // RingEmpty && ThresholdReached(), so the delta stays and the picture says why.
        var busy = new Bench();
        busy.Program(1_000);
        SendCommand(busy, 2_000, [0x0B, 0x05, 0x05]);
        busy.Run(200_000);
        busy.Chip.QueueReport([0xF6, 0, 0, 0, 0, 0, 0, 0]);       // eight cells, the ring is not empty
        long busyAt = 200_000;
        busy.Chip.Move(5, 0, left: false, right: false, busyAt);
        for (int pass = 0; pass < 6; pass++)
        {
            busy.Run(busyAt + (pass * Column) + 4 * Column);
        }

        var waiting = Projection.Of(busy.Chip.Sample(busy.Now)).Pointer;
        Check(waiting.X.Accumulator == 5 && waiting.ThresholdReached && waiting.ReportWaiting
              && busy.Chip.MouseRecords == 0,
            "at the mark with the ring busy the report waits, and the view says so",
            $"X delta {waiting.X.Accumulator}, reached {waiting.ThresholdReached}, waiting {waiting.ReportWaiting}, " +
            $"ring {busy.Chip.RingUsed} cell(s), records {busy.Chip.MouseRecords}");

        // Let the ring drain (eight bytes, one a character) and the next pass builds the record.
        busy.Run(busy.Now + (9 * Char) + (2 * Column));
        var reported = Projection.Of(busy.Chip.Sample(busy.Now)).Pointer;
        Check(busy.Chip.MouseRecords == 1 && reported.X.Accumulator == 0 && !reported.ReportWaiting,
            "the ring drains and the same delta is reported — waiting was the ring, never the threshold",
            $"records {busy.Chip.MouseRecords}, X delta {reported.X.Accumulator}, ring {busy.Chip.RingUsed}");
    }

    // =========================================================================================
    // 7. $0F reverses the Y arrow: the hand's travel is unchanged, the record's ΔY negates.
    // =========================================================================================
    static void TheYOrigin()
    {
        Console.WriteLine("ΔY's sense — $10 reports the host's dy, $0F reverses the arrow");

        var top = new Bench();
        top.Program(1_000);
        long topAt = 2 * Column;
        top.Chip.Move(0, 4, left: false, right: false, topAt);
        long cursor = topAt;
        int down = SumDy(Records(top, ref cursor));
        var defaultWheel = Projection.Of(top.Chip.Sample(cursor)).Pointer;

        Check(down == 4 && defaultWheel.YOrigin == 1,
            "with $10 (the default) a four-count move toward the user is ΔY +4",
            $"ΔY sums to {down}, origin {defaultWheel.YOrigin}");

        var bottom = new Bench();
        bottom.Program(1_000);
        SendCommand(bottom, 2_000, [0x0F]);                       // the origin at the bottom
        bottom.Run(2_000 + (2 * Char));
        long bottomAt = bottom.Now + Column;
        bottom.Chip.Move(0, 4, left: false, right: false, bottomAt);
        long cursor2 = bottomAt;
        int up = SumDy(Records(bottom, ref cursor2));
        var reversed = Projection.Of(bottom.Chip.Sample(cursor2)).Pointer;

        Check(up == -4 && reversed.YOrigin == -1,
            "and after $0F the same hand reports ΔY −4 — the arrow's sense, not the wheel's",
            $"ΔY sums to {up}, origin {reversed.YOrigin}, wheel phase {reversed.Y.Phase} after four passes");
    }

    // =========================================================================================
    // 8. The stick: the four contacts and the trigger are the port's lines, the record is the chip's.
    // =========================================================================================
    static void TheStick()
    {
        Console.WriteLine("The stick — four contacts and a trigger from DR4/DR2, the $FF record, and its mode");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Run(4 * Column);
        long at = 4 * Column;
        bench.Chip.Stick(1, up: true, down: false, left: false, right: true, trigger: true, at);

        long cursor = at;

        // The trigger is DR2's right-button line: the mouse's $F9 record is built in the same pass
        // and goes first (#586); the stick's own $FF record follows it.
        byte mouseHeader = Await(bench, ref cursor);
        byte mouseDx = Await(bench, ref cursor);
        byte mouseDy = Await(bench, ref cursor);
        byte header = Await(bench, ref cursor);
        byte body = Await(bench, ref cursor);
        var view = Projection.Of(bench.Chip.Sample(cursor)).Stick;

        Check(view.Up && view.Right && !view.Down && !view.Left,
            "'up' and 'right' closed, the other two open: DR4's top nibble, active low",
            $"DR4 ${bench.Chip.DirectionLines:x2} — contacts {view.Up}/{view.Down}/{view.Left}/{view.Right}");
        Check(view.Trigger && (bench.Chip.ButtonLines & 0x04) == 0,
            "the trigger is DR2's bit 2 low, the line the mouse's right button shares",
            $"DR2 ${bench.Chip.ButtonLines:x2}");
        Check(mouseHeader == 0xF9 && mouseDx == 0 && mouseDy == 0,
            "the same press is the mouse's $F9 record first — one DR2 line, two records",
            $"wire ${mouseHeader:x2} ${mouseDx:x2} ${mouseDy:x2} — expected $F9 $00 $00 (DR2 $04 = port 1's trigger, 0 = closed)");
        Check(header == 0xFF && body == 0x89 && view.Header == 0xFF && view.Body == 0x89,
            "and the record beside them is the chip's own $FF + %x000yyyy",
            $"wire ${header:x2} ${body:x2}; drawn ${view.Header:x2} ${view.Body:x2} — expected $FF $89");
        Check(view.Mode == StickReporting.Events && view.Reporting,
            "the event mode is the one that produces it",
            $"{view.Mode}, reporting {view.Reporting}");

        // $1A outside the reset window: no records at all, and the picture must say so.
        var quiet = new Bench();
        quiet.Program(1_000);
        quiet.Run(2 * Column);
        quiet.Chip.ReceiveByte(0x1A, 2 * Column);
        quiet.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, 4 * Column);
        quiet.Run(8 * Column);
        var off = Projection.Of(quiet.Chip.Sample(8 * Column)).Stick;
        long silent = 8 * Column;
        bool anyByte = TryAwait(quiet, ref silent, out byte stray, out _, silence: Char / 4);

        Check(off.Mode == StickReporting.Off && !off.Reporting && quiet.Chip.StickRecords == 0 && !anyByte,
            "after $1A the same contact change produces nothing, and the record is flagged off",
            $"{off.Mode}, records {quiet.Chip.StickRecords}, wire {(anyByte ? $"carried ${stray:x2}" : "silent")}");
    }

    // =========================================================================================
    // 9. The state strip: the five modes, the reset window's two latches, the ring, the counters.
    // =========================================================================================
    static void TheStrip()
    {
        Console.WriteLine("The strip — the five modes, the reset window, the both-disabled rule, the ring");

        var modes = new[]
        {
            (Command: new byte[] { 0x15 }, Expected: StickReporting.Interrogation),
            (Command: new byte[] { 0x17, 0x20 }, Expected: StickReporting.Monitoring),
            (Command: new byte[] { 0x18 }, Expected: StickReporting.FireMonitoring),
            (Command: new byte[] { 0x14 }, Expected: StickReporting.Events),
            (Command: new byte[] { 0x1A }, Expected: StickReporting.Off)
        };

        var named = new List<string>();
        bool drew = true;
        foreach (var (command, expected) in modes)
        {
            var bench = new Bench();
            bench.Program(1_000);
            bench.Run(2_000);
            long at = bench.Now;
            foreach (byte value in command)
            {
                bench.Chip.ReceiveByte(value, at++);
            }

            var drawn = Projection.Of(bench.Chip.Sample(bench.Now)).Strip.StickMode;
            named.Add($"{command[0]:x2}={drawn}");
            drew &= drawn == expected;
        }

        Check(drew, "each of $15/$17/$18/$14/$1A is drawn as its own mode, in the model's names",
            string.Join(" ", named));

        // The window opens when $80 $01 is consumed and closes at the boot timer's expiry — 502 000
        // cycles (#238), with nothing in the ring until then, so the sample must see both sides of it.
        var reset = new Bench();
        reset.Program(1_000);
        reset.Run(10_000);
        long t = 10_000;
        reset.Chip.ReceiveByte(0x80, t);
        reset.Chip.ReceiveByte(0x01, t);
        var open = Projection.Of(reset.Chip.Sample(t)).Strip;
        long armed = reset.Chip.ResetWindowArmedAt;
        reset.Run(armed + 1);
        var shut = Projection.Of(reset.Chip.Sample(reset.Now)).Strip;

        Check(open.ResetWindowOpen && open.ResetWindowClosesAt < 0 && open.RingUsed == 0 && open.BytesSent == 0
              && armed == t + 2_008_000,
            "the reset opens the window with nothing in the ring — the timer has not run yet",
            $"open {open.ResetWindowOpen}, closes-at {open.ResetWindowClosesAt}, ring {open.RingUsed}, sent {open.BytesSent}, " +
            $"armed for {armed} ({armed - t} ticks — the reference's 502 000 cycles at four ticks a clock)");
        Check(!shut.ResetWindowOpen && shut.ResetWindowClosesAt == armed
              && shut.BytesSent == 1 && shut.RingUsed == 0,
            "and the timer's expiry closes it and sends $F1 — one instant, one byte",
            $"closed at {shut.ResetWindowClosesAt} ({(shut.ResetWindowClosesAt - t)} ticks after the command, " +
            $"armed {armed}), sent {shut.BytesSent}");

        // The both-disabled rule: $12 and $1A inside the open window get both reporting modes back.
        var both = new Bench();
        both.Program(1_000);
        both.Run(10_000);
        both.Chip.ReceiveByte(0x80, 10_000);
        both.Chip.ReceiveByte(0x01, 10_000);
        both.Chip.ReceiveByte(0x12, 10_000);
        both.Chip.ReceiveByte(0x1A, 10_000);
        var latched = Projection.Of(both.Chip.Sample(10_000));

        Check(latched.Strip.BothReporting && latched.Strip.MouseOn && latched.Pointer.MouseOn
              && latched.Stick.Mode == StickReporting.Events && latched.Stick.Reporting,
            "both disabled inside the window, both reporting again — the quirk's own picture",
            $"both {latched.Strip.BothReporting}, mouse {latched.Pointer.MouseOn}, stick {latched.Stick.Mode}");

        // The ring's use is the free counter's distance from 21, drawn as used and free.
        var ring = new Bench();
        ring.Program(1_000);
        ring.Chip.QueueReport([0xF8, 0x01, 0x01]);
        var used = Projection.Of(ring.Chip.Sample(0)).Strip;
        Check(used.RingUsed == 3 && used.RingCells == Controllers.RingCells && used.RingFree == 18,
            "three cells queued draw as 3 used of 21, 18 free — the free counter read back",
            $"{used.RingUsed} used, {used.RingFree} free of {used.RingCells}");
    }

    // =========================================================================================
    // 10. Purity: the same sample answers the same, and a stale sample draws its own instant.
    // =========================================================================================
    static void Purity()
    {
        Console.WriteLine("Purity — no state, no clock: the same sample answers the same, however late");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Chip.Press(0x1E, 2_000);
        bench.Run(4 * Column);
        var stale = bench.Chip.Sample(4 * Column);
        var first = Projection.Of(stale);

        // The machine moves on and a second key closes after the sample was taken.
        bench.Chip.Press(0x39, 5 * Column);
        bench.Run(20 * Column);
        var again = Projection.Of(stale);
        var fresh = Projection.Of(bench.Chip.Sample(20 * Column));

        // Field by field, never record equality: an ImmutableArray compares by reference inside it.
        bool same = again.Instant == first.Instant
                 && again.Matrix.Cells.SequenceEqual(first.Matrix.Cells)
                 && again.Matrix.DrivenColumn == first.Matrix.DrivenColumn
                 && again.Matrix.ReadLines == first.Matrix.ReadLines
                 && again.Pointer == first.Pointer
                 && again.Stick == first.Stick
                 && again.Strip == first.Strip;
        Check(same,
            "the same sample drawn after the machine has moved on is the same view, field for field",
            $"{first.Matrix.Cells.Length} cells, {first.Matrix.Pressed} pressed, pointer {first.Pointer.X.State}, " +
            $"strip {first.Strip.Passes} pass(es) — and again at instant {first.Instant}");

        Check(again.Instant == 4 * Column && again.Matrix.Pressed == 1,
            "a stale sample still draws its own instant — the second key is not in it",
            $"instant {again.Instant}, pressed {again.Matrix.Pressed} against the fresh {fresh.Matrix.Pressed}");
        Check(fresh.Matrix.Pressed == 2 && fresh.Instant != again.Instant,
            "while a fresh sample draws the second key and the later instant",
            $"pressed {fresh.Matrix.Pressed}, instant {fresh.Instant}");
    }

    // =========================================================================================
    // 11. ADR 0016 §2: the Emulator's public surface names no TheST.Machine type.
    // =========================================================================================
    static void Surface()
    {
        Console.WriteLine("The surface — no TheST.Machine type reaches the Emulator's public vocabulary");

        // The rule is the view model's, not the entry point's: the projection necessarily accepts the
        // Machine's sample (the drive view does), and a loader necessarily returns the Machine's media.
        // What a host binds to — the records and the enums of the View namespace — may name no Machine
        // type at all, and that is the set walked here.
        var machine = typeof(Controllers).Assembly;
        var emulator = typeof(View).Assembly;
        var viewModel = emulator.GetExportedTypes()
            .Where(type => type.Namespace == typeof(View).Namespace && !type.Name.EndsWith("Projection"))
            .ToArray();
        var offenders = new List<string>();
        foreach (var type in viewModel)
        {
            foreach (var member in PublicTypes(type))
            {
                Walk(member, machine, offenders, type.Name);
            }
        }

        Check(offenders.Count == 0,
            "every type a host binds to is the Emulator's own, or a primitive",
            offenders.Count == 0
                ? $"{viewModel.Length} view types walked, no TheST.Machine type among them"
                : string.Join("; ", offenders.Distinct()));
    }

    /// <summary>The types a public type exposes: its base, its properties' and fields' types, its methods'.</summary>
    static IEnumerable<Type> PublicTypes(Type type)
    {
        if (type.BaseType is { } baseType)
        {
            yield return baseType;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            yield return property.PropertyType;
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            yield return field.FieldType;
        }

        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            yield return method.ReturnType;
            foreach (var parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;
            }
        }
    }

    /// <summary>Unwraps arrays, by-refs and generics, and names any type that belongs to the Machine.</summary>
    static void Walk(Type type, System.Reflection.Assembly machine, List<string> offenders, string owner)
    {
        if (type.Assembly == machine && type.FullName is { } name)
        {
            offenders.Add($"{owner} → {name}");
            return;
        }

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            Walk(element, machine, offenders, owner);
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                Walk(argument, machine, offenders, owner);
            }
        }
    }

    // =========================================================================================
    // The instruments: the wire, the records, the commands.
    // =========================================================================================

    /// <summary>The next byte the wire carries, polled in column steps so no load instant is skipped.</summary>
    static byte Await(Bench bench, ref long from) =>
        TryAwait(bench, ref from, out byte value, out _) ? value : (byte)0xFF;

    /// <summary>
    /// The wire's next byte and the instant the register held it — a poll every column, the shapes
    /// <c>check-controllers</c> uses (<c>RDRF</c> then the data register).
    /// </summary>
    static bool TryAwait(Bench bench, ref long from, out byte value, out long instant, long? silence = null)
    {
        long limit = from + (silence ?? (40 * Char));
        for (long t = from; t <= limit; t += Column)
        {
            int status = bench.Read(0x00, t);
            if ((status & 0x01) != 0)
            {
                value = bench.Read(0x02, t);
                instant = t;
                from = t + 1;
                return true;
            }
        }

        value = 0xFF;
        instant = limit;
        from = limit;
        return false;
    }

    /// <summary>Every relative record the wire carries from the cursor until it goes quiet.</summary>
    static List<(byte Header, int Dx, int Dy)> Records(Bench bench, ref long cursor, int limit = 64)
    {
        var records = new List<(byte, int, int)>();
        while (records.Count < limit && TryAwait(bench, ref cursor, out byte header, out _))
        {
            if (header < 0xF8 || header > 0xFB)
            {
                continue;
            }

            TryAwait(bench, ref cursor, out byte dx, out _);
            TryAwait(bench, ref cursor, out byte dy, out _);
            records.Add((header, (sbyte)dx, (sbyte)dy));
        }

        return records;
    }

    /// <summary>The records' ΔY, summed.</summary>
    static int SumDy(List<(byte Header, int Dx, int Dy)> records) => records.Sum(record => record.Dy);

    /// <summary>A command's bytes, spaced one character apart — the host polls TDRE between them.</summary>
    static void SendCommand(Bench bench, long at, byte[] command)
    {
        long write = at;
        foreach (byte value in command)
        {
            bench.Send(value, write);
            write += Char;
        }
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    /// <summary>
    /// One engine, the chip and its two parts, and a double for <c>GPIP4</c> — <c>check-controllers</c>'s
    /// bench, because the rows here are about agreement at an instant and only a run of the real chip
    /// can witness them.
    /// </summary>
    sealed class Bench : IGpipPins
    {
        public Bench()
        {
            Chip = new Controllers(Engine, TheST.Machine.Machine.ControllersId, "Controllers", this);
            Engine.Add(Chip);
            Engine.Add(Chip.Keyboard);
            Engine.Add(Chip.Midi);
            Chip.Launch();
        }

        public Engine Engine { get; } = new();

        public Controllers Chip { get; }

        /// <summary>The ACIA's <c>IRQ</c> levels — wired-OR into <c>GPIP4</c>; nothing here reads them.</summary>
        public bool DrivePin(int bit, bool level, long instant)
        {
            _ = bit;
            _ = level;
            _ = instant;
            return true;
        }

        public long Now => Engine.MachineTime;

        public void Run(long until) => Engine.Run(until);

        /// <summary>EmuTOS's second control write: <c>RIE | RLTID | DIV64 | D8N1S</c> — the receive gate.</summary>
        public void Program(long at) => Write(0x00, 0x96, at);

        public void Send(byte value, long at) => Write(0x02, value, at);

        public ushort Write(int offset, byte value, long at)
        {
            if (at > Engine.MachineTime)
            {
                Engine.Run(at);          // drain what the instant holds *before* the access reads it
            }

            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Chip.Register(offset, value, true, instant);
            Engine.Run(instant);
            return answer;
        }

        public byte Read(int offset, long at)
        {
            if (at > Engine.MachineTime)
            {
                Engine.Run(at);
            }

            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Chip.Register(offset, 0, false, instant);
            Engine.Run(instant);
            return (byte)answer;
        }
    }
}
