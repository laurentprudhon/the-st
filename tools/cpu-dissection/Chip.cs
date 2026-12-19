// The chip base and the awaiters the CPU uses. Three things about it are the experiment:
//
//  * `Mode.Inline` is variant B — the same CPU sources, the same awaits, but every awaited answer is
//    already on the stack, so no state machine is boxed, no continuation is captured and no queue
//    entry exists. Nothing else about the run changes.
//  * `Attr` is the attribution pass: a suspension's allocated bytes are read from the thread's own
//    allocation counter, and the site it belonged to is recorded. Only the attribution pass pays for it.
//  * the awaiters are the machine's own contract since #168 (`ISimAwaiter` + `ISimContinuation`), not
//    the `Action` continuations this file carried from #47: a suspension here must allocate what a
//    suspension there allocates — the `Wake` and nothing else — or variant A prices a world the
//    machine no longer runs. #172 is the bill for letting this hand-mirrored world drift a month
//    behind the one it mirrors.
//
// The surface is exactly what the CPU's own sources call — `Clock`, `Write`, `WaitFor` (one wire,
// and four), `WaitUntil` — plus the two variants' own verbs below. Anything else the machine's `Chip`
// grows is *not* copied here until a CPU file calls it: the build is the census (#172), and a member
// added on credit is a member that will be wrong.

namespace TheST.Machine;

/// <summary>
/// The ids <c>Machine.cs</c> declares for the two grant-chain requesters. The bench has no <c>Machine</c>
/// class (its one chip stands in for the world), but <c>BusGrant.cs</c> is linked verbatim and its
/// <c>IBusView</c> members name these two to ask who pulls <c>BR</c>/<c>BGACK</c>; the bench never reads
/// them, so the values are the machine's own (#436).
/// </summary>
public static class Machine
{
    public const int ScuId = 11;
    public const int BlitterId = 17;
}

public abstract class Chip
{
    protected Chip(Engine engine, int id, string name)
    {
        Engine = engine;
        Id = id;
        Name = name;
    }

    internal Engine Engine { get; }

    public int Id { get; }

    public string Name { get; }

    /// <summary>The chip's own clock, in oscillator ticks. A resume sets it to the instant it resumes at.</summary>
    public long Clock { get; internal set; }

    protected void Advance(long ticks) => Clock += ticks;

    protected void Write(long t, Channel channel, ushort mask, ushort value) => Engine.Write(this, t, channel, mask, value);

    /// <summary><c>await WaitFor(t, wire)</c> — whichever comes first: the wire's next record, or the date.</summary>
    protected WaitForOneAwaiter WaitFor(long instant, Channel channel, long afterSeq = long.MinValue)
        => new(this, channel, instant, afterSeq);

    /// <summary><c>await WaitUntil(t)</c> — a date with no wire behind it.</summary>
    protected WaitUntilAwaiter WaitUntil(long instant) => new(this, instant);

    /// <summary>
    /// <c>await WaitFor(t, wire1, after1, wire2, after2, wire3, after3, wire4, after4)</c> — the date and
    /// up to four event inputs, whichever fires first. A <see cref="Channel"/> whose id is 0 is an
    /// absent input. The CPU meets this shape in the STOP loop and the bus controller (#162, #163).
    /// </summary>
    protected WaitForAwaiter WaitFor(
        long instant,
        Channel channel,
        long afterSeq,
        Channel second,
        long secondSeq,
        Channel third,
        long thirdSeq,
        Channel fourth,
        long fourthSeq)
        => new(this, channel, instant, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq);

    protected void Anchor(ushort value) => Engine.AppendAnchor(this, Clock, Channels.Register, value);

    protected void Anchor(Channel channel, ushort value) => Engine.AppendAnchor(this, Clock, channel, value);

    // ---- variant C only (Gen/Sync): the same wait, resolved on this stack ----------------------
    // `gen.py` deletes every `await`, so it rewrites these three call shapes to the sync verbs: the
    // wake happens where the await stood, and the clock has already moved when the next statement runs.
    // Variant D never sees them — it keeps the awaits and is the sources unchanged.

    /// <summary>Variant C: variant B's resolution, performed at the call site instead of at `IsCompleted`.</summary>
    protected void WaitForSync(long instant, Channel channel, long afterSeq = long.MinValue)
        => Engine.Inline(this, channel, instant, afterSeq);

    protected void WaitForSync(
        long instant,
        Channel channel,
        long afterSeq,
        Channel second,
        long secondSeq,
        Channel third,
        long thirdSeq,
        Channel fourth,
        long fourthSeq)
        => Engine.InlineEither(this, instant, channel, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq);

    protected void WaitUntilSync(long instant) => Engine.InlineUntil(this, instant);
}

/// <summary>The awaiter of "whichever comes first": a wire's next record, or a date the chip computed.</summary>
public readonly struct WaitForOneAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly Channel _channel;
    readonly long _instant;
    readonly long _afterSeq;

    internal WaitForOneAwaiter(Chip chip, Channel channel, long instant, long afterSeq)
    {
        _chip = chip;
        _channel = channel;
        _instant = instant;
        _afterSeq = afterSeq;
    }

    public WaitForOneAwaiter GetAwaiter() => this;

    public bool IsCompleted
    {
        get
        {
            if (_chip.Engine.Mode == Mode.Inline)
            {
                // the answer is here: the device appends it and moves the chip's clock, and the await
                // completes on this stack
                _chip.Engine.Inline(_chip, _channel, _instant, _afterSeq);
                return true;
            }

            return _instant <= _chip.Clock || _chip.Engine.Log(_channel).HasRecordAfter(_afterSeq);
        }
    }

    public void GetResult()
    {
    }

    public void Register(ISimContinuation continuation) =>
        _chip.Engine.WaitForOne(_chip, _instant, _channel, _afterSeq, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>The same awaiter with four event inputs — #162's STOP loop and #163's bus controller.</summary>
public readonly struct WaitForAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly Channel _channel;
    readonly long _instant;
    readonly long _afterSeq;

    readonly Channel _second;
    readonly long _secondSeq;

    readonly Channel _third;
    readonly long _thirdSeq;

    readonly Channel _fourth;
    readonly long _fourthSeq;

    internal WaitForAwaiter(
        Chip chip, Channel channel, long instant, long afterSeq,
        Channel second, long secondSeq, Channel third, long thirdSeq, Channel fourth, long fourthSeq)
    {
        _chip = chip;
        _channel = channel;
        _instant = instant;
        _afterSeq = afterSeq;
        _second = second;
        _secondSeq = secondSeq;
        _third = third;
        _thirdSeq = thirdSeq;
        _fourth = fourth;
        _fourthSeq = fourthSeq;
    }

    public WaitForAwaiter GetAwaiter() => this;

    public bool IsCompleted
    {
        get
        {
            if (_chip.Engine.Mode == Mode.Inline)
            {
                _chip.Engine.InlineEither(
                    _chip, _instant, _channel, _afterSeq, _second, _secondSeq, _third, _thirdSeq, _fourth, _fourthSeq);
                return true;
            }

            return _instant <= _chip.Clock
                || _chip.Engine.Log(_channel).HasRecordAfter(_afterSeq)
                || (_second.Id != 0 && _chip.Engine.Log(_second).HasRecordAfter(_secondSeq))
                || (_third.Id != 0 && _chip.Engine.Log(_third).HasRecordAfter(_thirdSeq))
                || (_fourth.Id != 0 && _chip.Engine.Log(_fourth).HasRecordAfter(_fourthSeq));
        }
    }

    public void GetResult()
    {
    }

    public void Register(ISimContinuation continuation) =>
        _chip.Engine.WaitForEither(
            _chip, _instant, _channel, _afterSeq, _second, _secondSeq, _third, _thirdSeq, _fourth, _fourthSeq,
            continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>Date-only awaiter: a wake with no wire behind it.</summary>
public readonly struct WaitUntilAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly long _instant;

    internal WaitUntilAwaiter(Chip chip, long instant)
    {
        _chip = chip;
        _instant = instant;
    }

    public WaitUntilAwaiter GetAwaiter() => this;

    public bool IsCompleted
    {
        get
        {
            if (_chip.Engine.Mode == Mode.Inline)
            {
                _chip.Engine.InlineUntil(_chip, _instant);
                return true;
            }

            return _instant <= _chip.Clock;
        }
    }

    public void GetResult()
    {
    }

    public void Register(ISimContinuation continuation) => _chip.Engine.WaitUntil(_chip, _instant, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}
