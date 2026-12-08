using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Emulator.View;

/// <summary>
/// How the four fetch dates are written down. The machine folds them into one instant — four
/// <c>MD</c> records and a group record all stamped together (<c>SystemControlUnit.DeliverGroup</c>),
/// and that fold is a machine fact the owner kept (2026-12-06: a wire's log cannot be back-dated).
/// A reader of the bus may still be shown the four dates; the two shapes are this enum, and
/// <see cref="Recorded"/> is the default because it is the only one of the two the machine said.
/// </summary>
public enum FetchStamps
{
    /// <summary>Four rows on the group's own stamp — what the machine recorded, nothing drawn.</summary>
    Recorded,

    /// <summary>
    /// Four rows at <c>group − 48, − 32, − 16, 0</c> — the fetch buffer's own arithmetic, computed by
    /// the view and marked as computed (see <see cref="FetchLane.Computed"/>).
    /// </summary>
    Fetched
}

/// <summary>
/// One of a group's four fetched words, as the view draws it.
///
/// <para>
/// <b>One teachable rule: the drawn instant and the machine's stamp are two fields, never one.</b>
/// <see cref="Instant"/> is where a reader sees the row; <see cref="RecordedInstant"/> is where the
/// machine appended it — the group's own instant, for all four words, because fold A is in the
/// machine and stays there. <see cref="Computed"/> is true exactly when the two differ, so a renderer
/// that colours a computed row and prints the recorded one cannot tell a reader a machine fact that
/// is false.
/// </para>
/// </summary>
/// <param name="Index">0–3: the word's place in the group, which is also its fetch order.</param>
/// <param name="Word">The 16 bits the fetch read, as the <c>MD</c> record carries them.</param>
/// <param name="Instant">The instant this row is drawn at.</param>
/// <param name="RecordedInstant">The instant the machine stamped the record at — the group's.</param>
public sealed record FetchLane(
    int Index,
    ushort Word,
    long Instant,
    long RecordedInstant)
{
    /// <summary>
    /// The drawn instant is arithmetic on the fetch buffer, not an instant any record holds. A
    /// projection that ever fed one of these back into the machine (<c>ValueAt</c>, <c>IndexAt</c>, a
    /// lane read) would have invented a machine fact: it reads the group's record and draws, and it
    /// asks the machine nothing about an instant it computed.
    /// </summary>
    public bool Computed => Instant != RecordedInstant;
}

/// <summary>
/// One group as the view draws it: the group record's own instant (the machine's stamp for all five
/// records), the group's index inside its line, and its four lanes in fetch order.
/// </summary>
/// <param name="Instant">The group record's instant — the machine's own stamp.</param>
/// <param name="Index">
/// The group record's payload's low byte: the group's index in the line, 0–19 normally and 20 on a
/// prefetching line's extra delivery. The high byte is the line's own byte and is <b>not</b> exposed
/// as a line: the record carries <c>index | line &lt;&lt; 8</c>, which wraps above line 255, and this
/// raster has 313 — the line a group stands on is the raster's (`SystemControlUnit.LineNow`), not a
/// byte a record can hold.
/// </param>
/// <param name="Lanes">The four fetched words, in the order the buffer fetched them.</param>
public sealed record FetchGroup(
    long Instant,
    int Index,
    ImmutableArray<FetchLane> Lanes)
{
    /// <summary>
    /// The fold is marked: every lane's recorded instant is this group's, so no reader can take a
    /// drawn row for a machine one. True by construction on this machine — it is the flag the check
    /// asserts rather than assumes, because a view that stopped marking the fold would still build
    /// four lanes.
    /// </summary>
    public bool FoldMarked => Lanes.All(lane => lane.RecordedInstant == Instant);
}

/// <summary>
/// A span of the bus, drawn as groups of four fetched words — #186's Emulator type, the answer to
/// "where did the four fetch cycles sit inside a group?" without moving a record in the machine.
/// </summary>
/// <param name="Stamps">Which of the two shapes this timeline was drawn in.</param>
/// <param name="Groups">The groups whose own instant falls inside the span, in append order.</param>
/// <param name="Undrawn">
/// Groups inside the span whose four words the payload's ring no longer holds (or held fewer than
/// four at all). Counted rather than guessed: a lane filled from whatever record happened to be there
/// would be the defect #178 measured at 29.8 % of the desktop.
/// </param>
public sealed record FetchTimeline(
    FetchStamps Stamps,
    ImmutableArray<FetchGroup> Groups,
    int Undrawn)
{
    /// <summary>Whether every drawn row says, in its own fields, that the machine stamped it at the group's instant.</summary>
    public bool FoldMarked => Groups.All(group => group.FoldMarked);

    /// <summary>The lanes of the span, flattened, in the order a reader draws them.</summary>
    public IEnumerable<FetchLane> Lanes => Groups.SelectMany(group => group.Lanes);
}

/// <summary>
/// The fetch timeline's projection — #186's deliverable, on <see cref="FrameSnapshotProjection"/>'s
/// pattern: the machine's records arrive as parameters and the answer is an Emulator type, so no
/// <c>TheST.Machine</c> type crosses this surface (ADR 0016 §2; <c>check-view</c> walks the namespace
/// and asserts it).
///
/// <para>
/// <b>What it reads.</b> The data bus's log (<c>Wires.Md</c>) and the group log (<c>Wires.Group</c>).
/// A group's four words are <b>the four <c>MD</c> records immediately before its group record</b> —
/// a sequence question, never an instant one, because every CPU read inside the group's 48-tick
/// window appends to the same wire (#178's defect, measured at 29.8 % of the desktop). That is the
/// same read <c>Video.PaintGroup</c> performs, and the view must not have a second rule.
/// </para>
///
/// <para>
/// <b>What it computes.</b> A group is four bus cycles of 16 ticks, so the four fetches sit at
/// <c>group − 48, − 32, − 16, group</c>. In <see cref="FetchStamps.Fetched"/> the projection draws
/// those instants; in <see cref="FetchStamps.Recorded"/> — the default — it draws all four on the
/// group's own stamp, which is what the machine did. Either way each lane carries the recorded
/// instant, so the fold is marked in both shapes.
/// </para>
///
/// <para>
/// <b>What it refuses.</b> Before the machine has delivered a group the answer is
/// <see langword="null"/> — "no timeline yet", never an empty span pretending to be blanking. After
/// that, a span with no groups is an empty timeline (blanking is a real answer), and a span that
/// outruns the payload's ring counts its undrawn groups instead of guessing their words.
/// </para>
/// </summary>
public static class FetchTimelineProjection
{
    /// <summary>The bus cycle's length — a group is four of them (`SystemControlUnit.CycleTicks`).</summary>
    public const int FetchTicks = SystemControlUnit.CycleTicks;

    /// <summary>The fetches a group carries; a group is one delivery of this many bus cycles.</summary>
    public const int FetchesPerGroup = 4;

    /// <summary>
    /// The host's door: the machine's own logs, the span of group instants to draw, and which shape.
    /// The two channel names are the machine's and stay on this side of the seam — a host asks the
    /// engine for a span of the bus, not for two logs by name.
    /// </summary>
    public static FetchTimeline? Of(
        Engine engine,
        long from,
        long to,
        FetchStamps stamps = FetchStamps.Recorded) =>
        Of(engine.Log(Wires.Md), engine.Log(Wires.Group), from, to, stamps);

    /// <summary>
    /// The same transform over the two logs — the shape <c>check-view</c> drives with literals and
    /// with a running machine. <paramref name="from"/> and <paramref name="to"/> select groups by
    /// their own instant, both ends included; a span older than the group ring draws from the oldest
    /// record still held rather than asking for an instant the ring dropped.
    /// </summary>
    public static FetchTimeline? Of(
        ValueLog payload,
        ValueLog groups,
        long from,
        long to,
        FetchStamps stamps = FetchStamps.Recorded)
    {
        if (groups.Count == 0)
        {
            return null;
        }

        // The ring's own edge: a host asking for more than the window holds gets what is held.
        long begin = Math.Max(from, groups.OldestInstant ?? from);
        int at = groups.IndexAtOrAfter(begin);
        if (at < 0)
        {
            return new FetchTimeline(stamps, ImmutableArray<FetchGroup>.Empty, 0);
        }

        var drawn = ImmutableArray.CreateBuilder<FetchGroup>();
        int undrawn = 0;

        for (; at < groups.Count; at++)
        {
            Record group = groups[at];
            if (group.Instant > to)
            {
                break;
            }

            // The four words are a sequence question. Ask it only where the answer exists: a group
            // older than the payload's window has no four records behind it, and `IndexBefore` is a
            // cursor — asking it about a sequence the ring dropped is the one query the log refuses.
            if (payload.Count == 0 || payload[0].Seq >= group.Seq)
            {
                undrawn++;
                continue;
            }

            int last = payload.IndexBefore(group.Seq);
            if (last < FetchesPerGroup - 1)
            {
                undrawn++;
                continue;
            }

            int first = last - (FetchesPerGroup - 1);
            var lanes = ImmutableArray.CreateBuilder<FetchLane>(FetchesPerGroup);
            for (int word = 0; word < FetchesPerGroup; word++)
            {
                // The buffer's own arithmetic: the last word arrives with the group, the first one
                // three bus cycles earlier. This is a drawing in the Fetched shape and the group's
                // own instant in the Recorded one — and the recorded instant rides along either way.
                long instant = stamps == FetchStamps.Fetched
                    ? group.Instant - ((FetchesPerGroup - 1 - word) * FetchTicks)
                    : group.Instant;

                lanes.Add(new FetchLane(
                    Index: word,
                    Word: payload[first + word].Value,
                    Instant: instant,
                    RecordedInstant: group.Instant));
            }

            drawn.Add(new FetchGroup(
                Instant: group.Instant,
                Index: group.Value & 0xFF,
                Lanes: lanes.MoveToImmutable()));
        }

        return new FetchTimeline(stamps, drawn.ToImmutable(), undrawn);
    }
}
