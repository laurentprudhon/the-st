// ============================================================================================
// ResetNetwork.cs — the host's side of `/RESET` (#239): the board's reset network, the wire's
// second declared driver.
//
// THE CATALOGUE ALREADY SAYS TWO, AND NAMES THEM (`design/crossings.md` §3's `RESET` row): "the CPU
// (`RESET`'s `rset2`/`rset5`) and the reset network (power-on)", with the resolver "two drivers, one
// level". `#101` built the net, the level and the receivers; this file is the second driver, so the
// row's sentence stops being a description of the board and becomes a description of the model.
//
// WHO PULLS, AND WHY IT IS A PART. `Record.Driver` is the id of the chip that drove a record, and it
// is folded into the digest — so a host reset has to carry an id that is not the CPU's, or
// `check-reset`'s "a `RESET` instruction's edges carry `CpuId`" row would be a lie every time the
// page's button was pressed. A part with no behaviour is what the board's network is: a pair of
// transistors that pull the line when the host asks. So it is a chip (id 9, `Machine.ResetId`), it is
// on the engine's chip list, and its whole surface is two methods.
//
// THE HOLD, AND WHY THE VERB RUNS THE MACHINE RATHER THAN QUEUEING A RECORD. The hold is 124 clocks
// (496 master ticks, `#92`'s ruling) — the machine's own time, never a host millisecond. The obvious
// shape is to date the release into the engine's queue (`Engine.Write` queues a future write), and it
// is wrong: a queued write carries a *value*, and the value of `/RESET` at the release is the OR of
// both drivers' lanes *at that instant* — the guest may be executing its own `RESET` inside the hold,
// in which case the line stays low past the host's release and no record belongs there at all. The
// queue cannot answer that, so the machine's verb (`Machine.Reset`) advances the machine through the
// hold and drives the release at the hold's last tick, where the resolver still has both lanes.
//
// THE LEVEL IS ONE, AND TWO PULLERS IS NOT A CONFLICT. `/RESET` is not `_exclusive`: both drivers
// pulling is normal operation on this net (as `BR` is), it is exactly what a guest's `RESET` inside
// the host's hold does, and the resolver's answer is the level with no conflict counted. What the
// exclusivity would buy — a report — is wrong here by the board's own wiring.
//
// THE CPU'S ENTRY IS THE RELEASE'S, NOT THIS FILE'S. The part takes its vectors on the pin's rising
// edge, so the release latches the CPU's input and the CPU's loop samples that one bool at the
// boundary it already has (see `M68000.Run`, and trap 3 of the brief: a boundary check that costs a
// pop moves the boot's pair).
// ============================================================================================

using TheST.Machine.Cpu;

namespace TheST.Machine;

/// <summary>
/// The reset network: the board's pull on <c>/RESET</c> when the host asks for a reset. Two verbs —
/// <see cref="Assert"/> and <see cref="Release"/> — and no coroutine: the part holds nothing but the
/// wire's level, and the machine's verb owns the hold's timing.
/// </summary>
public sealed class ResetNetwork : Chip
{
    /// <summary>
    /// The hold: 124 CPU clocks at four oscillator ticks a clock, the span the reference captures for
    /// a <c>RESET</c> instruction and the one `check-reset` measures (`HoldTicks`, 496). One constant
    /// for both drivers, because the board gives the line one hold whoever pulls it.
    /// </summary>
    public const long HoldTicks = 496;

    readonly BusGrant.WiredOr _net;
    readonly M68000 _cpu;

    internal ResetNetwork(Engine engine, int id, BusGrant.WiredOr net, M68000 cpu)
        : base(engine, id, "ResetNetwork")
    {
        _net = net;
        _cpu = cpu;
    }

    /// <summary>The net this part is wired to — the two-driver resolver, owned by the machine.</summary>
    public BusGrant.WiredOr Net => _net;

    /// <summary>Whether this part's own lane pulls the wire — "who drove", never the level's value.</summary>
    public bool Pulling => _net.AssertedBy(Id);

    /// <summary>
    /// The host's button: <c>/RESET</c> low at <paramref name="instant"/>, one record carrying this
    /// part's id. No edge and no record when the line is already low (the guest's instruction holding
    /// it): the wire's law is one record per edge, not one per driver.
    /// </summary>
    public void Assert(long instant) => _net.Drive(this, instant, true);

    /// <summary>
    /// The host's release, at the hold's last tick: this part's lane down, and the pin's rising edge —
    /// which is where the part takes its vectors, so the CPU's input is latched here and entered at its
    /// next instruction boundary. The record is dated <paramref name="instant"/> even when the machine's
    /// clock is behind it, so the two edges are exactly <see cref="HoldTicks"/> apart.
    /// </summary>
    public void Release(long instant)
    {
        _net.Drive(this, instant, false);
        _cpu.LatchResetPin();
    }
}
