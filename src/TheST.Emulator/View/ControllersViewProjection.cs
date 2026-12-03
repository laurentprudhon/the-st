using System.Collections.Immutable;
using TheST.Machine.Chips;
using Sample = TheST.Machine.Chips.ControllersView;
using SampleMode = TheST.Machine.Chips.StickMode;

namespace TheST.Emulator.View;

/// <summary>
/// The stick's five reporting modes, restated here so that no <c>TheST.Machine</c> type crosses the
/// Emulator's public surface (ADR 0016 §2). The members are the model's own, name for name, and
/// <c>check-input-view</c> asserts that by reflection — C#'s exhaustiveness warning cannot see another
/// assembly's enum.
/// </summary>
public enum StickReporting
{
    /// <summary><c>$14</c> — a record for each switch or trigger that changes (the default).</summary>
    Events,

    /// <summary><c>$15</c> — nothing unprompted; <c>$16</c> asks.</summary>
    Interrogation,

    /// <summary><c>$17</c> — the two-byte pair at the rate the command names.</summary>
    Monitoring,

    /// <summary><c>$18</c> — the trigger, eight samples to a byte.</summary>
    FireMonitoring,

    /// <summary><c>$1A</c> — no events at all until another mode command.</summary>
    Off
}

/// <summary>
/// One cell of the keyboard matrix, where the key sits and what closing it produces:
/// <see cref="Column"/> 1–15 is the driven line, <see cref="Row"/> 0–7 is <c>DR1</c>'s bit, and
/// <see cref="Make"/> is the byte the firmware's table names for that cell (0 where no key sits).
/// </summary>
public readonly record struct MatrixCell(int Column, int Row, byte Make, bool Closed)
{
    /// <summary>The cell's index in the walk's own order — <c>(column − 1) × 8 + row</c>.</summary>
    public int Index => (Column - 1) * 8 + Row;
}

/// <summary>
/// The keyboard's face: the fifteen by eight grid, the make code in each square, the line the walk is
/// driving and the byte the eight read lines answer there.
///
/// <para>
/// <b>The driven column is the one the <i>next</i> pass drives</b>, because the sample is taken between
/// two columns: the firmware advances the counter after it has emitted, so the lit line is the one the
/// walk is about to close. And a pass whose two reads disagreed <b>re-drives the same column</b>
/// (<c>design/input-path.md</c> §5.2 step 3), so a debounce draws the same column on two consecutive
/// samples — the re-sample is visible as the column not moving, which is exactly what the chip did.
/// </para>
/// </summary>
public sealed record MatrixFace(
    int Columns,
    int Rows,
    ImmutableArray<MatrixCell> Cells,
    int DrivenColumn,
    ushort Pattern,
    byte ReadLines,
    int Pressed)
{
    /// <summary>The cell at a position, in the grid's own coordinates.</summary>
    public MatrixCell At(int column, int row) => Cells[((column - 1) * Rows) + row];

    /// <summary>Whether the <c>DR1</c> line for a row is closed at the driven column — bit 0 is row 0.</summary>
    public bool RowClosed(int row) => (ReadLines & (1 << row)) != 0;
}

/// <summary>
/// One of the ball's two slotted wheels: the pair's state on the Gray walk
/// <c>00 → 01 → 11 → 10</c>, the counts the hand still owes, the decoder's delta and the mark a report
/// waits to cross. <see cref="State"/> spells the two lines the way the walk names them, most
/// significant first, and <see cref="LineA"/>/<see cref="LineB"/> are the port's own bits
/// (<c>DR4</c> bit 1 and bit 0 for X, bit 3 and bit 2 for Y).
/// </summary>
public readonly record struct WheelFace(
    int Axis,
    int Phase,
    int Pending,
    int Accumulator,
    int Threshold)
{
    /// <summary>
    /// The two lines as the walk names them, <c>00</c>, <c>01</c>, <c>11</c> or <c>10</c>. The
    /// chip's <c>Phase</c> is the index into those four states (its own numbering, 0 = <c>00</c> and
    /// 3 = <c>10</c>), so the name is a table and not the index's bits: a renderer that printed the
    /// index would draw <c>10</c> where the machine's walk says <c>11</c>.
    /// </summary>
    public string State => Phase switch
    {
        0 => "00",
        1 => "01",
        2 => "11",
        3 => "10",
        _ => "??"
    };

    /// <summary>The state's first line — <c>XA</c> or <c>YA</c>.</summary>
    public bool LineA => Phase is 2 or 3;

    /// <summary>The state's second line — <c>XB</c> or <c>YB</c>.</summary>
    public bool LineB => Phase is 1 or 2;

    /// <summary>Whether the wheel still owes the port a count — the hand's remaining travel.</summary>
    public bool Owes => Pending != 0;
}

/// <summary>
/// The ball and its sensors: the two wheels, the two buttons, and the two facts that decide whether a
/// report is built — the threshold a delta must cross, and a ring that is not empty. A delta that has
/// crossed its mark while the ring still holds an unsent report is <see cref="ReportWaiting"/>: the
/// chip's own gate is <c>RingEmpty &amp;&amp; ThresholdReached()</c> (§5.2), and that is why a fast hand
/// queues rather than reports.
/// </summary>
public sealed record PointerFace(
    WheelFace X,
    WheelFace Y,
    bool MouseOn,
    bool LeftButton,
    bool RightButton,
    int YOrigin,
    bool ThresholdReached,
    bool ReportWaiting);

/// <summary>
/// Port 1's four switches and its trigger, drawn from the two port bytes rather than from a second
/// copy of the state: <see cref="Up"/>, <see cref="Down"/>, <see cref="Left"/> and <see cref="Right"/>
/// are the top nibble of <c>DR4</c> (active low, one bit each — the order the record uses), and
/// <see cref="Trigger"/> is bit 2 of <c>DR2</c>, the line the mouse's right button shares. The record
/// the chip queues is <c>$FF</c> plus <c>%x000yyyy</c>, and <see cref="Reporting"/> says whether the
/// mode produces it at all.
/// </summary>
public sealed record StickFace(
    bool Up,
    bool Down,
    bool Left,
    bool Right,
    bool Trigger,
    StickReporting Mode,
    bool Reporting,
    byte Header,
    byte Body);

/// <summary>
/// The state strip: the two reporting modes and the both-disabled rule that can turn them back on, the
/// reset window and the instant it closed, the output ring's use, and every counter §4–§5 put on the
/// wire. <see cref="RingFree"/> is the free counter <c>$D7</c> as a number of cells, derived from the
/// two the sample carries.
/// </summary>
public sealed record InputStrip(
    bool MouseOn,
    StickReporting StickMode,
    bool BothReporting,
    bool ResetWindowOpen,
    long ResetWindowClosesAt,
    int RingUsed,
    int RingCells,
    long BytesSent,
    long ReceivedBytes,
    long RefusedBytes,
    long IgnoredBytes,
    long DroppedReports,
    long CountsSpent,
    long LostCounts,
    long MouseRecords,
    long StickRecords,
    long MonitoredPairs,
    long FireBytes,
    long PortReads,
    long Resets,
    long StuckKeyBreaks,
    long Seconds,
    long Passes,
    long WorstColumnGap,
    long BestColumnGap)
{
    /// <summary>Cells the ring can still take — <c>$D7</c>'s free counter, 21 at empty.</summary>
    public int RingFree => RingCells - RingUsed;
}

/// <summary>
/// One frame of the input view, drawn from one <c>ControllersView</c>: the matrix, the ball's two
/// wheels, the stick's contacts and the state strip. There is no timeline here for the same reason the
/// drive view has none — a pure function of one sample has no past to draw.
/// </summary>
public sealed record ControllersView(
    long Instant,
    MatrixFace Matrix,
    PointerFace Pointer,
    StickFace Stick,
    InputStrip Strip);

/// <summary>
/// The input view's projection — #152's deliverable, the input path's answer to #126's question "what
/// does <i>draw</i> mean for a harness that has no window?".
///
/// <para>
/// <b>One teachable rule: the renderer is a pure function of one sample.</b> <see cref="Of"/> is handed
/// what <c>Controllers.Sample(now)</c> gathered — the matrix, the pointer, the stick and the strip — and
/// returns the four faces <c>design/input-path.md</c> §5.2–§5.3 and §8 describe, in the host's
/// vocabulary. It holds no state, keeps no angle and copies no chip field: answering the same sample at
/// any later instant is the same view, and a stale sample still draws its own instant.
/// </para>
///
/// <para>
/// <b>The faces are the port's, not the counters'.</b> The stick is drawn from <c>DR4</c>'s top nibble
/// and <c>DR2</c>'s bit 2 — the two bytes the port actually answered — so a contact on the picture is a
/// line on the machine, and the record beside it is the <c>$FF</c> + <c>%x000yyyy</c> the chip would
/// queue from those same lines. The wheels are the Gray walk's own phases, one step a count, because
/// the model advances them a state a column (that is the decoder's rule, §5.2) and a view that showed a
/// fabricated count would be drawing a mouse the machine does not have.
/// </para>
/// </summary>
public static class ControllersViewProjection
{
    /// <summary>Draw one sample. <paramref name="view"/> is the chip's gather, not a second model.</summary>
    public static ControllersView Of(Sample view)
    {
        var matrix = Matrix(view.Matrix);
        var pointer = Pointer(view.Pointer, view.Strip);
        return new ControllersView(
            Instant: view.Instant,
            Matrix: matrix,
            Pointer: pointer,
            Stick: Stick(view.Stick),
            Strip: Strip(view));
    }

    /// <summary>
    /// The grid: one cell per switch, the make code in the square, the lit line and the byte the eight
    /// read lines answered there. The cells are copied in the walk's order, so
    /// <c>Cells[(column − 1) × Rows + row]</c> is the firmware's own index.
    /// </summary>
    static MatrixFace Matrix(in MatrixSample sample)
    {
        int rows = Controllers.Rows;
        int columns = sample.Cells.Length / rows;
        var cells = ImmutableArray.CreateBuilder<MatrixCell>(sample.Cells.Length);
        for (int index = 0; index < sample.Cells.Length; index++)
        {
            cells.Add(new MatrixCell(
                Column: (index / rows) + 1,
                Row: index % rows,
                Make: sample.Codes[index],
                Closed: sample.Cells[index]));
        }

        return new MatrixFace(
            Columns: columns,
            Rows: rows,
            Cells: cells.MoveToImmutable(),
            DrivenColumn: sample.Column,
            Pattern: sample.Pattern,
            ReadLines: sample.ReadLines,
            Pressed: sample.Pressed);
    }

    /// <summary>
    /// The ball: the two wheels at their phases, and the two facts that decide a report. A wheel's
    /// delta is the decoder's accumulator, its mark is <c>$0B</c>'s threshold, and a report waits when
    /// a delta has crossed the mark and the ring still holds an unsent report — the chip's own gate.
    /// </summary>
    static PointerFace Pointer(in PointerSample sample, in ControllersStrip strip)
    {
        bool reached = Math.Abs(sample.AccumulatorX) >= sample.ThresholdX
                    || Math.Abs(sample.AccumulatorY) >= sample.ThresholdY;

        return new PointerFace(
            X: new WheelFace(0, sample.PhaseX, sample.PendingX, sample.AccumulatorX, sample.ThresholdX),
            Y: new WheelFace(1, sample.PhaseY, sample.PendingY, sample.AccumulatorY, sample.ThresholdY),
            MouseOn: sample.MouseOn,
            LeftButton: sample.LeftButton,
            RightButton: sample.RightButton,
            YOrigin: sample.YOrigin,
            ThresholdReached: reached,
            ReportWaiting: reached && strip.RingUsed > 0);
    }

    /// <summary>
    /// The stick: its four contacts and trigger are <c>DR4</c>'s top nibble and <c>DR2</c>'s bit 2, for
    /// the reason §5.2 gives — the port carries the switches, not a counter. The record beside them is
    /// the one the firmware builds from those lines, and only the event mode produces it.
    /// </summary>
    static StickFace Stick(in StickSample sample)
    {
        bool up = Contact(sample.DirectionLines, 0);
        bool down = Contact(sample.DirectionLines, 1);
        bool left = Contact(sample.DirectionLines, 2);
        bool right = Contact(sample.DirectionLines, 3);
        bool trigger = (sample.ButtonLines & 0x04) == 0;
        int level = (up ? 0x01 : 0) | (down ? 0x02 : 0) | (left ? 0x04 : 0) | (right ? 0x08 : 0);
        var mode = Reporting(sample.Mode);

        return new StickFace(
            Up: up,
            Down: down,
            Left: left,
            Right: right,
            Trigger: trigger,
            Mode: mode,
            Reporting: mode == StickReporting.Events,
            Header: Controllers.Stick1Header,
            Body: (byte)(level | (trigger ? Controllers.Trigger : 0x00)));
    }

    /// <summary>
    /// A switch is closed when its line is low: the four switches sit in <c>DR4</c>'s top nibble,
    /// active low, up on bit 4 and right on bit 7 — the record's own order.
    /// </summary>
    static bool Contact(byte lines, int bit) => (lines & (1 << (4 + bit))) == 0;

    /// <summary>The strip: the sample's own fields, with the mode mirrored into the view's vocabulary.</summary>
    static InputStrip Strip(in Sample view)
    {
        var sample = view.Strip;
        return new InputStrip(
            MouseOn: view.Pointer.MouseOn,
            StickMode: Reporting(view.Stick.Mode),
            BothReporting: sample.BothReporting,
            ResetWindowOpen: sample.ResetWindowOpen,
            ResetWindowClosesAt: sample.ResetWindowClosesAt,
            RingUsed: sample.RingUsed,
            RingCells: sample.RingCells,
            BytesSent: sample.BytesSent,
            ReceivedBytes: sample.ReceivedBytes,
            RefusedBytes: sample.RefusedBytes,
            IgnoredBytes: sample.IgnoredBytes,
            DroppedReports: sample.DroppedReports,
            CountsSpent: sample.CountsSpent,
            LostCounts: sample.LostCounts,
            MouseRecords: sample.MouseRecords,
            StickRecords: sample.StickRecords,
            MonitoredPairs: sample.MonitoredPairs,
            FireBytes: sample.FireBytes,
            PortReads: sample.PortReads,
            Resets: sample.Resets,
            StuckKeyBreaks: sample.StuckKeyBreaks,
            Seconds: sample.Seconds,
            Passes: sample.Passes,
            WorstColumnGap: sample.WorstColumnGap,
            BestColumnGap: sample.BestColumnGap);
    }

    // ---------------------------------------------------------------------------------------------
    // The vocabulary map. It throws on a value it has no counterpart for, and `check-input-view`
    // asserts by reflection that the mirror names exactly the model's members — the runtime form of
    // the guard, because C#'s exhaustiveness warning cannot see a member added in another assembly.
    // A mode the model grows and the view does not name is a red gate row, not a contact that is
    // quietly drawn as events.
    // ---------------------------------------------------------------------------------------------

    static StickReporting Reporting(SampleMode mode) => mode switch
    {
        SampleMode.Events => StickReporting.Events,
        SampleMode.Interrogation => StickReporting.Interrogation,
        SampleMode.Monitoring => StickReporting.Monitoring,
        SampleMode.FireMonitoring => StickReporting.FireMonitoring,
        SampleMode.Off => StickReporting.Off,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "no view counterpart")
    };
}
