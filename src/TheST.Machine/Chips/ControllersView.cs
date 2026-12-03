using System.Collections.Immutable;

namespace TheST.Machine.Chips;

/// <summary>
/// One instant of the input path, gathered from the chip that owns it — #152's sample, the far side of
/// the host's projection (<c>design/input-path.md</c> §5.2–§5.3, §8).
///
/// <para>
/// <b>A sample, not a second model.</b> Every field below is one of <see cref="Controllers"/>' existing
/// accessors, read once at <see cref="Instant"/> so a host that draws the four faces cannot drift from
/// the chip between two reads: the 120 cells' closed state and their make codes, the column the walk is
/// driving and its one-hot pattern, the eight read lines <c>DR1</c> answers at that column, the
/// pointer's two quadrature pairs, port 1's switches and trigger, the two reporting modes, the reset
/// window's instant, and the counters on the wire. <see cref="Controllers.Sample(long)"/> builds it;
/// nothing is cached, and a fresh call is a fresh reading.
/// </para>
///
/// <para>
/// <b>The instant is the caller's.</b> The sample carries the <see cref="Instant"/> it was asked
/// for and never reads the engine's clock, which is what lets a projection answer a stale frame exactly
/// as it was asked to (the drive view's rule, <c>references/host-view.md</c>).
/// </para>
/// </summary>
public readonly record struct ControllersView(
    long Instant,
    MatrixSample Matrix,
    PointerSample Pointer,
    StickSample Stick,
    ControllersStrip Strip);

/// <summary>
/// The keyboard's 120-cells matrix as the walk leaves it: closed or open, its make code, the driven line
/// and the byte the eight read lines carry there. <see cref="Cells"/> and <see cref="Codes"/> are in the
/// walk's own order, <c>cell = (column − 1) × 8 + row</c>, columns 1–15 and rows 0–7 (<c>DR1</c>'s bit
/// 0 is row 0).
/// </summary>
public readonly record struct MatrixSample(
    ImmutableArray<bool> Cells,
    ImmutableArray<byte> Codes,
    int Column,
    ushort Pattern,
    byte ReadLines,
    int Pressed);

/// <summary>
/// The pointer's two quadrature pairs and its buttons, one axis at a time: the pair's state on the Gray
/// walk (0 = <c>00</c>, 1 = <c>01</c>, 2 = <c>11</c>, 3 = <c>10</c>), the counts the hand still owes the
/// port, the decoder's accumulator and the mark <c>$0B</c> set. <see cref="YOrigin"/> is <c>$10</c>'s
/// +1 or <c>$0F</c>'s −1, and the two buttons are the lines' own levels (§5.2).
/// </summary>
public readonly record struct PointerSample(
    int PhaseX,
    int PhaseY,
    int PendingX,
    int PendingY,
    int AccumulatorX,
    int AccumulatorY,
    int ThresholdX,
    int ThresholdY,
    int YOrigin,
    bool MouseOn,
    bool LeftButton,
    bool RightButton);

/// <summary>
/// Port 1 as the last pass read it: the four switches (<see cref="Level"/>'s bits, 1 = closed), the
/// trigger, the reporting mode, and the two port bytes the lines answered —
/// <c>DR4</c> with the switches in the top nibble (active low) and <c>DR2</c> with the buffer selected.
/// </summary>
public readonly record struct StickSample(
    int Level,
    bool Trigger,
    StickMode Mode,
    byte DirectionLines,
    byte ButtonLines);

/// <summary>
/// The state strip's fields: the two modes and the both-disabled rule, the reset window and its closing
/// instant, the output ring's use, and every counter the wire left behind. All of them are accessors on
/// <see cref="Controllers"/>; the strip is what a panel shows, not a place the model keeps anything.
/// </summary>
public readonly record struct ControllersStrip(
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
    long BestColumnGap);
