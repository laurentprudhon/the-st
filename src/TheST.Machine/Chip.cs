namespace TheST.Machine;

/// <summary>
/// A virtual chip. Its whole route to the machine is five verbs over its own clock (ADR 0008 §1):
/// <c>Advance</c>, <c>Write</c>, <c>await WriteAndWait</c>, <c>await ReadAt</c>, <c>await ReadNext</c>.
/// No sleep, no lock, no yield, no host clock, no scheduler handle.
///
/// <para>
/// <b>Several wakes, one resume.</b> A real chip waits on more than one thing at a time: the MFP owns
/// four counters and four event inputs, and the System Control Unit owns both a beam and the bus. The
/// engine therefore lets a chip hold <i>n</i> armed wakes; the first one to fire resumes it, and every
/// other armed wake becomes stale and is dropped. That is a strict generalisation of ADR 0006's
/// "exactly one pending read" — with one wake armed it is that rule exactly — and it is what lets a
/// chip with a counter also subscribe to a wire.
/// </para>
/// </summary>
public abstract partial class Chip
{
    protected Chip(Engine engine, int id, string name)
    {
        Engine = engine;
        Id = id;
        Name = name;
        WakeToken = 1;
    }

    internal Engine Engine { get; }

    /// <summary>The chip's identity in the record stream. One driver per wire in the catalogue.</summary>
    public int Id { get; }

    public string Name { get; }

    /// <summary>
    /// The chip's own clock, in oscillator ticks. A <c>Resume</c> sets it to the instant it resumes at;
    /// nothing else moves it but <see cref="Advance"/>.
    /// </summary>
    public long Clock { get; internal set; }

    /// <summary>How many wakes this chip is currently waiting for. Zero means it is running or finished.</summary>
    public int Armed { get; private set; }

    /// <summary>
    /// Why the engine last resumed this chip (#132's witness). Written by the engine's Debug wake
    /// instrument at the instant of dispatch, before the chip runs, so a sample taken at a wake says
    /// <i>why</i> and not only <i>when</i>: a trace line that carried an instant and three counters
    /// would tell the session reading a divergence when it moved and never what moved it.
    ///
    /// <para>
    /// The write is a partial method's body, so a Release build carries neither it nor the reason's
    /// construction — the field then stays at its default and nothing pays for it (ADR 0008 §6).
    /// </para>
    /// </summary>
    public WakeReason LastWake { get; internal set; }

    /// <summary>Bumped whenever a wake fires: every wake armed under an older token is stale.</summary>
    internal long WakeToken { get; private set; }

    // ---- the chip's own date (#40) ------------------------------------------------------------
    // A date a chip computed for itself used to be a queue entry, and about half of the ones the
    // System Control Unit arms were then thrown away when a wire fire resumed it first: 8.2 M stale
    // resumes on a 300-frame boot, ~27 000 enqueues and pops a frame for nothing. The date now lives
    // here instead, and the loop takes its minimum over the chips' dates each batch — so a losing date
    // is never enqueued, never popped, and never counted as stale. Its arrival sequence number is still
    // drawn when it is armed, so its place among same-instant entries is exactly what it was.

    /// <summary>The instant this chip is waiting for, when <see cref="HasDate"/>.</summary>
    internal long DateInstant { get; private set; }

    /// <summary>The arrival number the date drew when it was armed — its place among same-instant entries.</summary>
    internal long DateSeq { get; private set; }

    internal ISimContinuation? DateContinuation { get; private set; }

    /// <summary>True while this chip holds a date of its own. Cleared when any wake resumes it.</summary>
    internal bool HasDate { get; private set; }

    /// <summary>Slot inside <c>Engine._datedList</c>, or -1 when not holding a date.</summary>
    internal int DatedSlot = -1;

    internal void HoldDate(long instant, long seq, ISimContinuation continuation)
    {
        DateInstant = instant;
        DateSeq = seq;
        DateContinuation = continuation;
        HasDate = true;
    }

    /// <summary>Takes the held date and clears it — the one caller is the engine, when it fires.</summary>
    internal ISimContinuation TakeDate()
    {
        ISimContinuation continuation = DateContinuation!;
        DateContinuation = null;
        HasDate = false;
        return continuation;
    }

    /// <summary>Drops a held date because another wake resumed the chip first (#40: no stale entry).</summary>
    internal bool DropDate()
    {
        if (!HasDate)
        {
            return false;
        }

        DateContinuation = null;
        HasDate = false;
        return true;
    }

    /// <summary>Called by the engine when a wake is armed.</summary>
    internal long Arm()
    {
        Armed++;
        return WakeToken;
    }

    /// <summary>Called by the engine when a live wake fires: the resume owns the chip, the rest go stale.</summary>
    internal void Disarm()
    {
        Armed = 0;
        WakeToken++;
    }

    /// <summary>
    /// <c>advance(n)</c> — the chip's internal work between two points of contact. The only way a chip
    /// moves time itself, and it may not carry the clock past its next read or write (ADR 0008 §3).
    /// </summary>
    protected void Advance(long ticks) => Clock += ticks;

    /// <summary>
    /// <c>Write(t, wire, mask, value)</c> — append a record at <paramref name="t"/> and continue at the
    /// chip's own clock. Doesn't suspend: the writer doesn't wait for the receivers.
    /// </summary>
    protected void Write(long t, Channel channel, ushort mask, ushort value)
        => Engine.Write(this, t, channel, mask, value);

    /// <summary>
    /// <c>await WriteAndWait(t, wire, mask, value)</c> — append the record at <paramref name="t"/> and
    /// resume at that instant, behind everything the record set running (ADR 0008 §2).
    /// </summary>
    protected WriteAndWaitAwaiter WriteAndWait(long t, Channel channel, ushort mask, ushort value)
        => new(this, t, channel, mask, value);

    /// <summary>
    /// <c>await ReadAt(t, wire)</c> — the value at an instant the chip computed. Resolves on the
    /// caller's stack when <paramref name="t"/> is not in the future; only a future-dated read suspends.
    /// </summary>
    protected ReadAtAwaiter ReadAt(long t, Channel channel) => new(this, t, channel);

    /// <summary>
    /// <c>await ReadNext(from, wire)</c> — a subscription: resume me when this wire next changes at or
    /// after <paramref name="from"/> (ADR 0006; the catalogue's crossings are these).
    /// </summary>
    protected ReadNextAwaiter ReadNext(long from, Channel channel) => new(this, from, channel);

    /// <summary>A chip's own register anchor, stamped with its clock: never queued, never backdated (ADR 0008 §6).</summary>
    protected void Anchor(ushort value) => Engine.AppendAnchor(this, Clock, Channels.Register, value);

    /// <summary>A named anchor log (ADR 0008 §6: a real chip declares one log per register or counter).</summary>
    protected void Anchor(Channel channel, ushort value) => Engine.AppendAnchor(this, Clock, channel, value);

    /// <summary>
    /// <c>await WaitFor(t, wire)</c> — whichever comes first: the wire's next record, or the date. The
    /// shape a chip with a counter and an input needs, and the reason the engine arms several wakes.
    /// </summary>
    protected WaitForOneAwaiter WaitFor(long instant, Channel channel, long afterSeq = long.MinValue)
        => new(this, channel, instant, afterSeq);

    protected WaitUntilAwaiter WaitUntil(long instant) => new(this, instant);

    /// <summary>
    /// <c>await WaitFor(t, wire1, after1, …)</c> — the date and up to **five** event inputs: whichever
    /// fires first resumes the chip. A <see cref="Channel"/> whose id is 0 is an absent input.
    ///
    /// <para>
    /// Four was where this shape stopped being a convenience and started being a census: the MFP meets
    /// the machine on <c>MFPCS</c> (a register access must re-arm its deadlines), <c>DE</c> (Timer B's
    /// count) and — since #137 — <c>SINT</c> (Timer A's delayed input and <c>GPIP7</c>) and <c>FDINT</c>
    /// (<c>GPIP5</c>). Each was a cursor before its driver existed, and a cursor is the silent loss
    /// #50 removed: it only moves when the chip is awake. #101 adds the fifth: <c>/RESET</c>, the only
    /// wire on this board whose receiver is every peripheral, so the MFP's own wait carries it rather
    /// than a second coroutine (a reset is not a re-launch, ADR 0008/0009).
    /// </para>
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

    /// <summary>The same wait with a fifth event input — see the four-input overload's census note.</summary>
    protected WaitForAwaiter WaitFor(
        long instant,
        Channel channel,
        long afterSeq,
        Channel second,
        long secondSeq,
        Channel third,
        long thirdSeq,
        Channel fourth,
        long fourthSeq,
        Channel fifth,
        long fifthSeq)
        => new(this, channel, instant, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq, fifth, fifthSeq);

    /// <summary>The same wait with a sixth event input (#758: the DMA sound channel's active line).</summary>
    protected WaitForAwaiter WaitFor(
        long instant,
        Channel channel,
        long afterSeq,
        Channel second,
        long secondSeq,
        Channel third,
        long thirdSeq,
        Channel fourth,
        long fourthSeq,
        Channel fifth,
        long fifthSeq,
        Channel sixth,
        long sixthSeq)
        => new(this, channel, instant, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq,
            fifth, fifthSeq, sixth, sixthSeq);
}

/// <summary>
/// The awaiter of "whichever comes first": five wires' records, or a date the chip computed. A
/// <see cref="Channel"/> whose id is 0 is an absent input — id 0 belongs to the synthetic fixture's
/// wire, so no real wire can ever answer to it.
/// </summary>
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

    readonly Channel _fifth;
    readonly long _fifthSeq;

    readonly Channel _sixth;
    readonly long _sixthSeq;

    internal WaitForAwaiter(
        Chip chip, Channel channel, long instant, long afterSeq, Channel second, long secondSeq,
        Channel third, long thirdSeq, Channel fourth, long fourthSeq)
        : this(chip, channel, instant, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq, default, 0)
    {
    }

    internal WaitForAwaiter(
        Chip chip, Channel channel, long instant, long afterSeq, Channel second, long secondSeq,
        Channel third, long thirdSeq, Channel fourth, long fourthSeq, Channel fifth, long fifthSeq)
        : this(chip, channel, instant, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq, fifth, fifthSeq, default, 0)
    {
    }

    internal WaitForAwaiter(
        Chip chip, Channel channel, long instant, long afterSeq, Channel second, long secondSeq,
        Channel third, long thirdSeq, Channel fourth, long fourthSeq, Channel fifth, long fifthSeq,
        Channel sixth, long sixthSeq)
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
        _fifth = fifth;
        _fifthSeq = fifthSeq;
        _sixth = sixth;
        _sixthSeq = sixthSeq;
    }

    public WaitForAwaiter GetAwaiter() => this;

    public bool IsCompleted =>
        _instant <= _chip.Clock
        || _chip.Engine.Log(_channel).HasRecordAfter(_afterSeq)
        || (_second.Id != 0 && _chip.Engine.Log(_second).HasRecordAfter(_secondSeq))
        || (_third.Id != 0 && _chip.Engine.Log(_third).HasRecordAfter(_thirdSeq))
        || (_fourth.Id != 0 && _chip.Engine.Log(_fourth).HasRecordAfter(_fourthSeq))
        || (_fifth.Id != 0 && _chip.Engine.Log(_fifth).HasRecordAfter(_fifthSeq))
        || (_sixth.Id != 0 && _chip.Engine.Log(_sixth).HasRecordAfter(_sixthSeq));

    public void GetResult()
    {
    }

    public void Register(ISimContinuation continuation) =>
        _chip.Engine.WaitForEither(
            _chip, _instant, _channel, _afterSeq, _second, _secondSeq, _third, _thirdSeq, _fourth, _fourthSeq,
            _fifth, _fifthSeq, _sixth, _sixthSeq, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>The awaiter of <c>await WriteAndWait</c>. It always suspends — that is what it is for.</summary>
public readonly struct WriteAndWaitAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly long _instant;
    readonly Channel _channel;
    readonly ushort _mask;
    readonly ushort _value;

    internal WriteAndWaitAwaiter(Chip chip, long instant, Channel channel, ushort mask, ushort value)
    {
        _chip = chip;
        _instant = instant;
        _channel = channel;
        _mask = mask;
        _value = value;
    }

    public bool IsCompleted => false;

    /// <summary>Awaits itself: <c>await WriteAndWait(…)</c> needs a <c>GetAwaiter</c> on the awaitable type.</summary>
    public WriteAndWaitAwaiter GetAwaiter() => this;

    public void GetResult()
    {
    }

    public void Register(ISimContinuation continuation)
        => _chip.Engine.SuspendForWriteAndWait(_chip, _instant, _channel, _mask, _value, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>
/// The awaiter of <c>await ReadAt</c>. The fast path is the point of the type: a read at or before the
/// chip's own clock completes without a queue entry, an allocation or a suspension (measured at 6.79 ns
/// by #8). A device model that suspends always is the bug this path exposes.
/// </summary>
public readonly struct ReadAtAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly long _instant;
    readonly Channel _channel;

    internal ReadAtAwaiter(Chip chip, long instant, Channel channel)
    {
        _chip = chip;
        _instant = instant;
        _channel = channel;
    }

    /// <summary>Awaits itself: <c>await ReadAt(…)</c> needs a <c>GetAwaiter</c> on the awaitable type.</summary>
    public ReadAtAwaiter GetAwaiter() => this;

    /// <summary>
    /// True when the read is already answerable — the fast path. The counter it increments is
    /// instrumentation only ("fast-path share of reads", design/validation.md §4); the compiler
    /// evaluates this property exactly once per await.
    /// </summary>
    public bool IsCompleted
    {
        get
        {
            if (_instant > _chip.Clock)
            {
                return false;
            }

            _chip.Engine.NoteFastPathRead();
            return true;
        }
    }

    public ushort GetResult() => _chip.Engine.ValueAt(_channel, _instant);

    public void Register(ISimContinuation continuation)
        => _chip.Engine.SuspendForReadAt(_chip, _instant, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>
/// The awaiter of <c>await ReadNext</c>. When the wire already changed at or after <c>from</c>, the
/// value is on the stack and no subscription is registered — which is what stops a write from firing a
/// subscription it created itself (ADR 0008 §1).
/// </summary>
public readonly struct ReadNextAwaiter : ISimAwaiter
{
    readonly Chip _chip;
    readonly long _from;
    readonly Channel _channel;

    internal ReadNextAwaiter(Chip chip, long from, Channel channel)
    {
        _chip = chip;
        _from = from;
        _channel = channel;
    }

    /// <summary>Awaits itself: <c>await ReadNext(…)</c> needs a <c>GetAwaiter</c> on the awaitable type.</summary>
    public ReadNextAwaiter GetAwaiter() => this;

    public bool IsCompleted => _chip.Engine.Log(_channel).ChangesAtOrAfter(_from);

    public ushort GetResult() => _chip.Engine.Log(_channel).NextValue(_from);

    public void Register(ISimContinuation continuation)
        => _chip.Engine.Subscribe(_chip, _channel, _from, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));

    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>Compact single-channel WaitFor awaiter (32 B vs 88 B, no 2nd/3rd/4th channel checks).</summary>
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

    public bool IsCompleted =>
        _instant <= _chip.Clock
        || _chip.Engine.Log(_channel).HasRecordAfter(_afterSeq);

    public void GetResult() { }

    public void Register(ISimContinuation continuation) =>
        _chip.Engine.WaitForOne(_chip, _instant, _channel, _afterSeq, continuation);

    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}

/// <summary>Date-only awaiter: holds a date on the chip with zero wire subscription.</summary>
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
    public bool IsCompleted => _instant <= _chip.Clock;
    public void GetResult() { }
    public void Register(ISimContinuation continuation) =>
        _chip.Engine.WaitUntil(_chip, _instant, continuation);
    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
}
