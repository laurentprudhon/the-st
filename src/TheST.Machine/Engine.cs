namespace TheST.Machine;

/// <summary>
/// The machine loop (ADR 0006, ADR 0007, ADR 0008; the shape is <c>design/scheduler.md</c> §2–§3): one
/// queue ordered by <c>(instant, seq)</c>, two entry kinds, the subscription store, and the wakes a
/// suspended chip is waiting for.
///
/// It reads no host clock, spawns no thread, sleeps nowhere, and never iterates a map to decide an
/// order. That is the whole reason two runs of one trace produce one digest stream.
/// </summary>
public sealed partial class Engine
{
    /// <summary>
    /// Records per resume (design/scheduler.md §4, assertion 6). Derived as 2.7× the reset sequence's
    /// 24 records (ADR 0009): a chip that needs more has a loop with no suspension in it.
    /// </summary>
    public const int WriteCapPerResume = 64;

    readonly PriorityQueue<Entry, Key> _queue = new();

    // Array-indexed tables, not dictionaries: a Channel is (kind, id), both ids are assigned once and
    // bounded by the catalogue, so a lookup is a subscript (1.4 ns) instead of a dictionary probe over
    // a struct key (7.0 ns). On the ~92 M record appends and ~45 M subscriber lookups a run that is the
    // difference the profile calls "array-indexed channel tables" (#38). One array per kind per table,
    // because the kinds' id spaces are disjoint — an internal id is the chip's id and its slot.
    ValueLog?[] _wireLogs = new ValueLog?[64];
    ValueLog?[] _internalLogs = new ValueLog?[256];
    SubscriberSet?[] _wireSubscribers = new SubscriberSet?[64];
    SubscriberSet?[] _internalSubscribers = new SubscriberSet?[256];

    // The created logs, in creation order, for the reports and assertions that walk every log. The
    // arrays are the lookup; this is the enumeration, and nothing decides anything by its order.
    readonly List<ValueLog> _allLogs = [];

    readonly List<Chip> _chips = [];

    // Per-chip resume counters (#426, design/analysis-toolchain.md §3.1): one slot per Engine.Chips
    // index, incremented once per chip resume that actually runs. Handed out as a readonly struct over
    // this array, so the batch boundary allocates nothing. Chips are added during the Machine's
    // construction, so the array is grown there and never touched in the loop.
    long[] _runs = [];

    // The machine's one view for the debugger (#426, §3.2): created once with the Machine, held here
    // and passed by reference to each condition. The Engine never constructs or copies one.
    MachineView? _view;

    // Two counters, one consumer each — #39's ruling. `_arrival` numbers queue entries and is read
    // by nothing but `Key.CompareTo`, the same-instant tie-break (ADR 0007: "the emitter sequence,
    // assigned at insertion"). `_recordSeq` numbers records and is read by the subscription
    // discriminator (`WaitFor(t, wire, afterSeq)`, ADR 0006 invariant 4), the logs' sequence searches
    // and the digest. They used to be one stream, which made every queue entry a number a record
    // could not have: any change that removed entries renumbered the records and moved the digest,
    // so "fewer wakes, identical trace" was unwitnessable by construction.
    long _arrival;
    long _recordSeq;

    /// <summary>The instant of the batch being drained — always the queue's head while the loop runs.</summary>
    public long MachineTime { get; private set; }

    public int QueueCount => _queue.Count;

    // ---- instrumentation: reported, never gated (design/validation.md §4) --------------------
    // Counters only. Nothing decides anything by them, so they cannot make a run red.

    /// <summary>Queue entries popped.</summary>
    public long Pops { get; private set; }

    /// <summary>Reads that resolved on a chip's own stack — no queue entry, no suspension (#8's fast path).</summary>
    public long FastPathReads { get; private set; }

    /// <summary>Dated reads that suspended on a queued resume.</summary>
    public long ReadSuspensions { get; private set; }

    /// <summary>Subscriptions registered.</summary>
    public long Subscriptions { get; private set; }

    /// <summary>Awaited writes that suspended.</summary>
    public long AwaitWriteSuspensions { get; private set; }

    /// <summary>Wakes that fired after the chip had already been resumed by another one — dropped.</summary>
    public long StaleWakes { get; private set; }

    internal void NoteFastPathRead() => FastPathReads++;

    public IReadOnlyList<Chip> Chips => _chips;

    /// <summary>Every log this engine has touched. Order is irrelevant: nothing decides anything by it.</summary>
    public IReadOnlyCollection<ValueLog> Logs => _allLogs;

    /// <summary>Records retained across every log — the memory the machine's history actually occupies.</summary>
    public long RetainedRecords
    {
        get
        {
            long retained = 0;
            foreach (ValueLog log in _allLogs)
            {
                retained += log.Count;
            }

            return retained;
        }
    }

    /// <summary>Records the rings have overwritten — history no live reader could still be asking for.</summary>
    public long OverwrittenRecords
    {
        get
        {
            long overwritten = 0;
            foreach (ValueLog log in _allLogs)
            {
                overwritten += log.Overwritten;
            }

            return overwritten;
        }
    }

    public void Add(Chip chip)
    {
        chip.EngineIndex = _chips.Count;
        _chips.Add(chip);
        if (_runs.Length < _chips.Count)
        {
            Array.Resize(ref _runs, Math.Max(_chips.Count, _runs.Length * 2));
        }
    }

    /// <summary>The append-only log of a wire or of a chip's internal register. Created on first use.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueLog Log(Channel channel)
    {
        if (channel.Kind == ChannelKind.Wire)
        {
            ValueLog?[] table = _wireLogs;
            int id = channel.Id;
            if ((uint)id < (uint)table.Length)
            {
                ValueLog? existing = table[id];
                if (existing is not null)
                {
                    return existing;
                }
            }

            return LogWireSlow(channel);
        }

        return LogInternal(channel);
    }

    ValueLog LogWireSlow(Channel channel)
    {
        EnsureSlots(ref _wireLogs, channel.Id);
        return _wireLogs[channel.Id] ??= NewLog(channel);
    }

    ValueLog LogInternal(Channel channel)
    {
        EnsureSlots(ref _internalLogs, channel.Id);
        return _internalLogs[channel.Id] ??= NewLog(channel);
    }

    ValueLog NewLog(Channel channel)
    {
        var log = new ValueLog(channel) { Verifying = true };
        _allLogs.Add(log);
        return log;
    }

    /// <summary>The windows the machine runs on, for <c>run.state</c>.</summary>
    public static string WindowSummary() => $"default {ValueLog.DefaultCapacity}";

    // ---- the pause machinery (#426, design/analysis-toolchain.md §3.1) ----------------------

    /// <summary>
    /// The condition evaluated at each batch boundary, or null when none is set (one null test per
    /// instant). Cleared by the run whose evaluation returns true: a condition is a one-shot
    /// breakpoint, assigned again to re-arm (use <see cref="RunUntil"/> for the one-line form).
    /// </summary>
    public BreakCondition? BreakWhen { get; set; }

    /// <summary>
    /// True between a condition firing and the caller's <see cref="Resume"/>: a paused machine does
    /// not advance — <see cref="Run"/> returns at once, drains nothing, writes no record, and
    /// <see cref="MachineTime"/> does not move. This is the condition's pause, distinct from the
    /// host loop's own pause (<c>MachineHost.IsPaused</c>).
    /// </summary>
    public bool Paused { get; private set; }

    /// <summary>The one way out of a pause (the caller un-pauses explicitly).</summary>
    public void Resume() => Paused = false;

    /// <summary>The machine's one view for the debugger — created once with the Machine.</summary>
    public MachineView View => _view
        ?? throw new InvalidOperationException("this engine has no view — build the Machine, not a bare Engine");

    internal void AttachView(MachineView view) => _view = view;

    /// <summary>The per-chip resume counters as a value: no allocation, one read per slot.</summary>
    internal ChipRuns Runs => new(_runs, _chips, _chips.Count);

    /// <summary>
    /// Installs <paramref name="condition"/>, runs to <paramref name="endInstant"/> (the whole
    /// machine's future by default) and answers whether the condition fired (the machine is now
    /// paused — inspect <see cref="View"/>, then call <see cref="Resume"/>). A condition that did
    /// not fire is removed, leaving <see cref="BreakWhen"/> as it was before the call.
    /// </summary>
    public bool RunUntil(BreakCondition condition, long endInstant = long.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(condition);
        BreakCondition? previous = BreakWhen;
        BreakWhen = condition;
        Run(endInstant);
        if (ReferenceEquals(BreakWhen, condition))
        {
            BreakWhen = previous;
        }

        return Paused;
    }

    /// <summary>
    /// Grows a channel table so that <paramref name="id"/> is addressable. Runs at most a handful of
    /// times in a run — the catalogue's ids are assigned once, at load, and never renumbered.
    /// </summary>
    static void EnsureSlots<T>(ref T?[] table, int id) where T : class
    {
        if (id < table.Length)
        {
            return;
        }

        var grown = new T?[Math.Max(id + 1, table.Length * 2)];
        Array.Copy(table, grown, table.Length);
        table = grown;
    }

    /// <summary>
    /// Drains every entry stamped at or before <paramref name="endInstant"/>, one batch per instant. The
    /// loop is resumable: the host may call it once per frame and do whatever it likes in between
    /// (that is G2's injection point, and it may never touch an instant, a record or <c>seq</c>).
    /// Answers the instant it stopped at (<see cref="MachineTime"/>): when a condition paused the
    /// machine that is the firing batch's instant, otherwise the instant the run reached.
    /// </summary>
    public long Run(long endInstant)
    {
        while (true)
        {
            if (Paused)
            {
                return MachineTime;                       // a paused machine does not advance
            }

            // The next instant is the queue's head *or* the smallest date a chip holds (#40): a fire is
            // still a queue entry, because a writer chooses its instant, but a chip's own date is not.
            //
            // `long.MaxValue` is NextInstant's "nothing is pending anywhere" — the queue is empty and no
            // chip holds a date. A host that asks for "everything" with `Run(long.MaxValue)` (the corpus
            // harness does, one instruction at a time) must stop there: `t > endInstant` is false at the
            // end of time, so without this the loop drains an empty batch at `long.MaxValue` for ever —
            // an unbounded digest and an out-of-memory, and every later write backdated against it.
            long t = NextInstant();
            if (t == long.MaxValue || t > endInstant)
            {
                break;
            }

            MachineTime = t;

            // The per-instant clock is a Debug instrument, not part of the machine. Release carries no
            // digest for it to explain (ADR 0008 §6) and it is not free: four reads an instant over
            // ~24 000 instants is 1.40 ms a frame of the 11.1 the gate measures (FINDINGS §22), which
            // is more than the whole distance G8 was short by. `drain_ms` and `instrument_ms` are
            // Debug-only for the same reason — a Release run.state reports neither.
#if DEBUG
            long phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();
            BeforeBatch(t);

            DrainInstant(t);

            DrainTicks += System.Diagnostics.Stopwatch.GetTimestamp() - phaseStart;
            phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();
            AfterBatch(t);
            InstrumentTicks += System.Diagnostics.Stopwatch.GetTimestamp() - phaseStart;
#else
            BeforeBatch(t);

            DrainInstant(t);

            AfterBatch(t);
#endif

            // #426: the condition sees a clean boundary — the batch at t is fully drained and the next
            // instant has not begun. One null test when none is set; nothing is allocated here (the
            // view is the machine's one object, ChipRuns is a struct over _runs).
            if (BreakWhen is { } condition && condition(t, new ChipRuns(_runs, _chips, _chips.Count), _view!))
            {
                BreakWhen = null;                         // one-shot: the run that fired it clears it
                Paused = true;
                return t;
            }
        }

        return MachineTime;
    }

    /// <summary>
    /// The smallest instant the machine has work at: the queue's head, or the earliest date a chip
    /// holds. The scan only runs when some chip holds a date — most batches queue one and hold none —
    /// and it is over chips, not over the queue (four today, eight at most), so it is a handful of
    /// compares a batch rather than a walk of 30 000 entries.
    /// </summary>
    long NextInstant()
    {
        long next = _queue.Count > 0 && _queue.TryPeek(out _, out Key head) ? head.Instant : long.MaxValue;
        if (_datedChips == 0)
        {
            return next;
        }

        if (_minDateDirty)
        {
            RecomputeMinDate();
        }

        return _minDateInstant < next ? _minDateInstant : next;
    }

    void RecomputeMinDate()
    {
        long min = long.MaxValue;
        Chip[] dated = _datedList;
        int count = _datedChips;
        for (int i = 0; i < count; i++)
        {
            long d = dated[i].DateInstant;
            if (d < min)
            {
                min = d;
            }
        }

        _minDateInstant = min;
        _minDateDirty = false;
    }

    /// <summary>
    /// One instant, fully drained — the queue's entries at <paramref name="t"/> and the chips' dates at
    /// <paramref name="t"/>, merged in arrival order so that a held date keeps exactly the position its
    /// queue entry had (#40). Entries born while draining are drained too.
    /// </summary>
    void DrainInstant(long t)
    {
        int due = 0;
        if (_datedChips > 0)
        {
            if (_minDateDirty)
            {
                RecomputeMinDate();
            }

            if (_minDateInstant <= t)
            {
                Chip[] dated = _datedList;
                int count = _datedChips;
                for (int i = 0; i < count; i++)
                {
                    Chip chip = dated[i];
                    if (chip.DateInstant == t)
                    {
                        if (due == _dueChips.Length)
                        {
                            Array.Resize(ref _dueChips, _dueChips.Length * 2);
                        }

                        // insertion sort by the arrival number: at most a handful of chips, and the dates
                        // that share an instant are rare enough that this is cheaper than any structure
                        int at = due++;
                        while (at > 0 && _dueChips[at - 1].DateSeq > chip.DateSeq)
                        {
                            _dueChips[at] = _dueChips[at - 1];
                            at--;
                        }

                        _dueChips[at] = chip;
                    }
                }
            }
        }

        _draining = true;
        int next = 0;
        while (true)
        {
            bool imm = _immCount > 0;
            bool dated = next < due;
            Key key = default;
            bool queued = _queue.Count > 0 && _queue.TryPeek(out _, out key) && key.Instant == t;

            if (!imm && !dated && !queued)
            {
                _draining = false;
                return;
            }

            // Pick smallest Seq among the (at most 3) ready sources at instant t
            long bestSeq = long.MaxValue;
            int pick = 0; // 1 = dated, 2 = imm, 3 = queued

            if (dated)
            {
                bestSeq = _dueChips[next].DateSeq;
                pick = 1;
            }

            if (imm)
            {
                long immSeq = _imm[_immHead].Seq;
                if (immSeq < bestSeq)
                {
                    bestSeq = immSeq;
                    pick = 2;
                }
            }

            if (queued && key.Seq < bestSeq)
            {
                pick = 3;
            }

            if (pick == 2)
            {
                ExecuteImmediate(t);
            }
            else if (pick == 1)
            {
                ExecuteDate(_dueChips[next++], t);
            }
            else
            {
                Execute(_queue.Dequeue(), t);
            }
        }
    }

    // The chips with a date at the instant being drained, reused across batches: a boot drains tens of
    // thousands of batches a frame and a fresh array per batch would be garbage in the hot loop.
    Chip[] _dueChips = new Chip[8];

    // Dense list of ONLY the chips currently holding a date (typically 2-3 vs all 9 chips),
    // plus cached minimum date so NextInstant() is O(1) and DrainInstant() skips date scans when t < _minDateInstant.
    Chip[] _datedList = new Chip[16];
    int _datedChips;
    long _minDateInstant = long.MaxValue;
    bool _minDateDirty;

    /// <summary>
    /// Holds a chip's date instead of enqueuing it (#40). The arrival number is drawn now, at arm time,
    /// so the date's place among same-instant entries is the one it would have had as a queue entry.
    /// </summary>
    void HoldDate(Chip chip, long instant, ISimContinuation continuation)
    {
        if (!chip.HasDate)
        {
            if (_datedChips == _datedList.Length)
            {
                Array.Resize(ref _datedList, _datedList.Length * 2);
            }

            chip.DatedSlot = _datedChips;
            _datedList[_datedChips++] = chip;
        }
        else if (chip.DateInstant == _minDateInstant && instant > _minDateInstant)
        {
            _minDateDirty = true;
        }

        chip.HoldDate(instant, _arrival++, continuation);
        if (instant < _minDateInstant)
        {
            _minDateInstant = instant;
        }
    }

    void RemoveDatedSlot(Chip chip, long oldInstant)
    {
        int slot = chip.DatedSlot;
        int last = --_datedChips;
        if (slot != last)
        {
            Chip moved = _datedList[last];
            _datedList[slot] = moved;
            moved.DatedSlot = slot;
        }

        _datedList[last] = null!;
        chip.DatedSlot = -1;

        if (_datedChips == 0)
        {
            _minDateInstant = long.MaxValue;
            _minDateDirty = false;
        }
        else if (oldInstant == _minDateInstant)
        {
            _minDateDirty = true;
        }
    }

    /// <summary>Drops a chip's held date because another wake resumed it first — the losing arm, never enqueued.</summary>
    void DropDate(Chip chip)
    {
        if (chip.HasDate)
        {
            long oldInstant = chip.DateInstant;
            chip.DropDate();
            RemoveDatedSlot(chip, oldInstant);
        }
    }

    /// <summary>
    /// A chip's held date fires: the same resume a queued one would have been, minus the queue entry.
    /// A date whose chip was already resumed at this instant is skipped — it was dropped by
    /// <see cref="DropDate"/> and never existed as far as the machine is concerned.
    /// </summary>
    void ExecuteDate(Chip chip, long t)
    {
        if (!chip.HasDate)
        {
            return;
        }

        long oldInstant = chip.DateInstant;
        ISimContinuation continuation = chip.TakeDate();
        RemoveDatedSlot(chip, oldInstant);
        chip.Disarm();
        chip.Clock = t;
        WakeDispatch(chip, WakeReason.AtDate);
        BeforeResume(chip);
        CountRun(chip);
        continuation.MoveNext();
        AfterResume(chip);
    }

    /// <summary>A chip resume that actually runs (#426): the per-chip counter moves once.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    void CountRun(Chip chip)
    {
        int index = chip.EngineIndex;
        if (index >= 0)
        {
            _runs[index]++;
        }
    }

    /// <summary>Ticks spent draining batches and in the debug instruments — reported.</summary>
    public long DrainTicks { get; private set; }

    public long InstrumentTicks { get; private set; }

    /// <summary>
    /// <c>Write(t, wire, mask, value)</c>: an append at <paramref name="t"/> and no suspension. A write
    /// dated now is applied inline — a same-instant write costs no queue entry (ADR 0008 §4); a write
    /// dated in the future is the only write that occupies the queue (ADR 0006).
    /// </summary>
    internal void Write(Chip chip, long t, Channel channel, ushort mask, ushort value)
    {
        OnWrite(chip, t);
        OnWireWrite(chip, t);

        if (t <= MachineTime)
        {
            AppendRecordAndFire(t, channel, chip.Id, mask, value);
        }
        else
        {
            Enqueue(new ApplyWrite(channel, chip.Id, mask, value, null, null, t, 0));
        }
    }

    /// <summary>
    /// <c>await WriteAndWait(t, …)</c>: the record is appended and the writer resumes at <paramref name="t"/>,
    /// behind whatever that record — and that instant — set running (ADR 0008 §2).
    /// </summary>
    internal void SuspendForWriteAndWait(Chip chip, long t, Channel channel, ushort mask, ushort value, ISimContinuation continuation)
    {
        OnWriteAndWait(chip, t);
        OnWireWrite(chip, t);

        long token = chip.Arm();
        AwaitWriteSuspensions++;

        if (t <= MachineTime)
        {
            AppendRecordAndFire(t, channel, chip.Id, mask, value);
            EnqueueResume(chip, continuation, t, token, WakeReason.OnOwnWrite(channel));
        }
        else
        {
            // One entry, not two: applying the record fires its receivers first and then pushes the
            // writer's resume, which is exactly "behind the firings of its own record".
            Enqueue(new ApplyWrite(channel, chip.Id, mask, value, chip, continuation, t, token));
        }
    }

    /// <summary>
    /// <c>await ReadAt(t, …)</c> — a dated read the chip computed for itself. The date stays in the chip
    /// (#40); a date already reached is the same-instant resume <see cref="WaitForEither"/> would give.
    /// </summary>
    internal void SuspendForReadAt(Chip chip, long t, ISimContinuation continuation)
    {
        OnRead(chip, t);

        long token = chip.Arm();
        ReadSuspensions++;

        if (t <= MachineTime)
        {
            EnqueueResume(chip, continuation, MachineTime, token, WakeReason.AtDate);
            return;
        }

        HoldDate(chip, t, continuation);
    }

    /// <summary>
    /// <c>await ReadNext(from, …)</c> — a subscription. Registration order is firing order; the
    /// round-trip through the wire is the crossing (ADR 0006), never a handshake.
    /// </summary>
    internal void Subscribe(Chip chip, Channel channel, long from, ISimContinuation continuation)
        => Subscribe(chip, channel, from, continuation, long.MinValue);

    internal void Subscribe(Chip chip, Channel channel, long from, ISimContinuation continuation, long afterSeq)
    {
        OnRead(chip, from);

        long token = chip.Arm();
        Subscriptions++;

        SubscriberSet set = SubscribersOf(channel);
        set.InsertOrdered(new Subscriber(from, chip, continuation, token, afterSeq));
    }

    /// <summary>
    /// The awaiter of "whichever comes first" — a wire's next record or a date the chip computed. Both
    /// wakes are armed under one continuation; the first to fire resumes the chip and the other is
    /// dropped as stale. This is the shape that lets a chip with a counter also answer a wire.
    /// </summary>
    internal void WaitForOne(Chip chip, long instant, Channel channel, long afterSeq, ISimContinuation continuation)
    {
        if (instant <= MachineTime)
        {
            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
            return;
        }

        OnRead(chip, instant);

        if (instant != long.MaxValue)
        {
            chip.Arm();
            ReadSuspensions++;
            HoldDate(chip, instant, continuation);
        }

        AddSubscriber(chip, channel, afterSeq, continuation);
    }

    internal void WaitUntil(Chip chip, long instant, ISimContinuation continuation)
    {
        if (instant <= MachineTime)
        {
            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
            return;
        }

        OnRead(chip, instant);
        chip.Arm();
        ReadSuspensions++;
        HoldDate(chip, instant, continuation);
    }

    internal void WaitForEither(Chip chip, long instant, Channel channel, long afterSeq, ISimContinuation continuation)
        => WaitForOne(chip, instant, channel, afterSeq, continuation);

    /// <summary>
    /// The same awaiter with **four further** event inputs (a <see cref="Channel"/> id of 0 is an absent
    /// one): six wakes, one continuation. #50 gave the MFP two inputs (<c>MFPCS</c> and <c>DE</c>) and
    /// #137 brought two more — <c>SINT</c> and <c>FDINT</c>, the two port lines the board drives — so the
    /// shape is now explicit rather than a pair. Any of them read by cursor is a silent loss waiting for a
    /// quiet chip. #101 adds the fifth, <c>/RESET</c>: the only wire every peripheral takes, so the MFP's
    /// own wait carries it.
    /// </summary>
    internal void WaitForEither(
        Chip chip,
        long instant,
        Channel channel,
        long afterSeq,
        Channel second,
        long secondSeq,
        Channel third,
        long thirdSeq,
        Channel fourth,
        long fourthSeq,
        ISimContinuation continuation)
        => WaitForEither(
            chip, instant, channel, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq,
            default, 0, continuation);

    internal void WaitForEither(
        Chip chip,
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
        ISimContinuation continuation)
        => WaitForEither(
            chip, instant, channel, afterSeq, second, secondSeq, third, thirdSeq, fourth, fourthSeq,
            fifth, fifthSeq, default, 0, continuation);

    internal void WaitForEither(
        Chip chip,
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
        long sixthSeq,
        ISimContinuation continuation)
    {
        if (instant <= MachineTime)
        {
            // a date already reached: resolve on the stack, no wake at all
            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
            return;
        }

        OnRead(chip, instant);

        if (instant != long.MaxValue)
        {
            // a chip that only wants the wire arms no date at all: a resume at the end of time would
            // never fire, and would sit in the queue for the rest of the run. A date that is in the
            // future is held in the chip (#40) — it is this half of the pair that loses most often, and
            // it is never enqueued and never popped now.
            chip.Arm();
            ReadSuspensions++;
            HoldDate(chip, instant, continuation);
        }

        AddSubscriber(chip, channel, afterSeq, continuation);

        if (second.Id != 0)
        {
            AddSubscriber(chip, second, secondSeq, continuation);
        }

        if (third.Id != 0)
        {
            AddSubscriber(chip, third, thirdSeq, continuation);
        }

        if (fourth.Id != 0)
        {
            AddSubscriber(chip, fourth, fourthSeq, continuation);
        }

        if (fifth.Id != 0)
        {
            AddSubscriber(chip, fifth, fifthSeq, continuation);
        }

        if (sixth.Id != 0)
        {
            AddSubscriber(chip, sixth, sixthSeq, continuation);
        }
    }

    /// <summary>
    /// One more armed wake on a wire, under a continuation that is already armed: the first to fire owns
    /// the chip and every other arm of the same token goes stale (<see cref="Chip.Armed"/> counts them
    /// all, which is assertion 2's cheap side).
    /// </summary>
    void AddSubscriber(Chip chip, Channel channel, long afterSeq, ISimContinuation continuation)
    {
        long token = chip.Arm();
        Subscriptions++;

        SubscriberSet set = SubscribersOf(channel);
        set.AddOrReplace(new Subscriber(chip.Clock, chip, continuation, token, afterSeq));
    }

    /// <summary>
    /// The value a wire holds at an instant: the last record at or before it. 0 when the instant is
    /// older than the ring holds — the past is unreachable, never misreported (ADR 0004).
    /// </summary>
    internal ushort ValueAt(Channel channel, long instant) => Log(channel).ValueAt(instant);

    /// <summary>
    /// A chip's internal register anchor (ADR 0008 §6): same append-only log, one driver, no resolver,
    /// stamped with the chip's own clock, never queued and never backdated. The log's identity mixes the
    /// chip's id with the declared slot, so two chips can both keep a log called "counter".
    /// </summary>
    internal void AppendAnchor(Chip chip, long instant, Channel channel, ushort value)
    {
        OnWrite(chip, instant);
        var log = new Channel(ChannelKind.Internal, (ushort)((chip.Id << 8) | (channel.Id & 0xFF)), channel.Name);
        AppendRecord(instant, log, chip.Id, 0xFFFF, value);
    }

    struct ImmediateResume
    {
        public Chip Chip;
        public ISimContinuation Continuation;
        public long Token;
        public long Seq;
#if DEBUG
        public WakeReason Reason;
#endif
    }

    ImmediateResume[] _imm = new ImmediateResume[16];
    int _immHead;
    int _immTail;
    int _immCount;
    bool _draining;

    void ExecuteImmediate(long t)
    {
        Pops++;
        ref ImmediateResume slot = ref _imm[_immHead];
        Chip chip = slot.Chip;
        ISimContinuation cont = slot.Continuation;
        long token = slot.Token;
#if DEBUG
        WakeReason reason = slot.Reason;
#endif
        slot.Chip = null!;
        slot.Continuation = null!;
        _immHead = (_immHead + 1) & (_imm.Length - 1);
        _immCount--;

        if (token != chip.WakeToken)
        {
            StaleWakes++;
            return;
        }

        DropDate(chip);
        chip.Disarm();
        chip.Clock = t;
#if DEBUG
        WakeDispatch(chip, reason);
#endif
        BeforeResume(chip);
        CountRun(chip);
        cont.MoveNext();
        AfterResume(chip);
    }

    void GrowImmediate()
    {
        int oldLen = _imm.Length;
        var grown = new ImmediateResume[oldLen * 2];
        for (int i = 0; i < _immCount; i++)
        {
            grown[i] = _imm[(_immHead + i) & (oldLen - 1)];
        }
        _imm = grown;
        _immHead = 0;
        _immTail = _immCount;
    }

    QueuedResume? _freeResume;

    void EnqueueResume(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason)
    {
        if (_draining && instant == MachineTime)
        {
            if (_immCount == _imm.Length)
            {
                GrowImmediate();
            }

            ref ImmediateResume slot = ref _imm[_immTail];
            slot.Chip = chip;
            slot.Continuation = continuation;
            slot.Token = token;
            slot.Seq = _arrival++;
#if DEBUG
            slot.Reason = reason;
#endif
            _immTail = (_immTail + 1) & (_imm.Length - 1);
            _immCount++;
            return;
        }

        QueuedResume? r = _freeResume;
        if (r is not null)
        {
            _freeResume = r.NextFree;
            r.NextFree = null;
            r.Reset(chip, continuation, instant, token, reason);
        }
        else
        {
            r = new QueuedResume(chip, continuation, instant, token, reason);
        }

        _queue.Enqueue(r, new Key(instant, _arrival++));
    }

    void ReturnResume(QueuedResume resume)
    {
        resume.ClearRefs();
        resume.NextFree = _freeResume;
        _freeResume = resume;
    }

    void Execute(Entry entry, long t)
    {
        Pops++;

        switch (entry)
        {
            case QueuedResume resume:
                Chip chip = resume.Chip;
                ISimContinuation cont = resume.Continuation;
                long token = resume.Token;
#if DEBUG
                WakeReason reason = resume.Reason;
#endif
                ReturnResume(resume);

                if (token != chip.WakeToken)
                {
                    StaleWakes++;
                    return;   // another wake already resumed this chip
                }

                // a wire fire owns the chip: its held date is dropped here, never enqueued (#40), so
                // this is the moment the losing arm costs nothing at all
                DropDate(chip);

                // A Resume sets the chip's clock to the instant it resumes at, before the chip runs: it
                // can then neither read nor write an earlier instant (assertion 7).
                chip.Disarm();
                chip.Clock = t;
#if DEBUG
                WakeDispatch(chip, reason);
#endif
                BeforeResume(chip);
                CountRun(chip);
                cont.MoveNext();
                AfterResume(chip);
                break;

            case ApplyWrite apply:
                AppendRecordAndFire(t, apply.Channel, apply.Driver, apply.Mask, apply.Value);
                if (apply.Waiter is { } waiter && apply.WaiterContinuation is { } continuation)
                {
                    EnqueueResume(waiter, continuation, t, apply.WaiterToken, WakeReason.OnOwnWrite(apply.Channel));
                }

                break;
        }
    }

    /// <summary>
    /// Applying a record fires <c>subs[wire]</c> and nothing else (ADR 0008 §1). A subscriber fires
    /// when the wire has a record at or after its instant **and** after the sequence number it had
    /// already seen — which is what makes two records at one instant, and a re-armed wake at the same
    /// instant, unambiguous.
    /// </summary>
    void FireSubscriptionsSet(SubscriberSet set, Channel channel, long t, long seq)
    {

        // Fast path: 0 or 1 subscriber (99.9% of wires — no List indexing, no RemoveAt shift)
        if (set.HasSingle)
        {
            Subscriber subscriber = set.Single;
            if (subscriber.From <= t && subscriber.AfterSeq < seq)
            {
                set.HasSingle = false;
                set.Single = default;
                if (subscriber.Token == subscriber.Chip.WakeToken)
                {
                    EnqueueResume(subscriber.Chip, subscriber.Continuation, t, subscriber.Token, WakeReason.OnWire(channel, seq));
                }
                else
                {
                    StaleWakes++;
                }
            }

            return;
        }

        List<Subscriber>? subscribers = set.Extra;
        if (subscribers is null || subscribers.Count == 0)
        {
            return;
        }

        for (int index = 0; index < subscribers.Count;)
        {
            Subscriber subscriber = subscribers[index];
            if (subscriber.From > t || subscriber.AfterSeq >= seq)
            {
                index++;
                continue;
            }

            subscribers.RemoveAt(index);
            if (subscriber.Token == subscriber.Chip.WakeToken)
            {
                EnqueueResume(subscriber.Chip, subscriber.Continuation, t, subscriber.Token, WakeReason.OnWire(channel, seq));
            }
            else
            {
                StaleWakes++;
            }
        }
    }

    void AppendRecordAndFire(long instant, Channel channel, int driver, ushort mask, ushort value)
    {
        long seq = _recordSeq++;
        var record = new Record(instant, seq, channel, driver, mask, value);
        ValueLog log = Log(channel);
        log.Append(record);
        AfterRecordAppended(record);
        if (log.Subscribers is SubscriberSet set)
        {
            FireSubscriptionsSet(set, channel, instant, seq);
        }
    }

    void AppendRecord(long instant, Channel channel, int driver, ushort mask, ushort value)
    {
        var record = new Record(instant, _recordSeq++, channel, driver, mask, value);
        Log(channel).Append(record);
        AfterRecordAppended(record);
    }

    void Enqueue(Entry entry)
    {
        _queue.Enqueue(entry, new Key(entry.Instant, _arrival++));
    }

    /// <summary>
    /// A channel's pending subscribers, or <c>null</c> when it has never had one — which is the fire
    /// path's whole test, and the common answer: a record's channel usually has one subscriber or none.
    /// </summary>
    SubscriberSet SubscribersOf(Channel channel)
    {
        ValueLog log = Log(channel);
        if (log.Subscribers is SubscriberSet cached)
        {
            return cached;
        }

        SubscriberSet created;
        if (channel.Kind == ChannelKind.Wire)
        {
            EnsureSlots(ref _wireSubscribers, channel.Id);
            created = _wireSubscribers[channel.Id] ??= new SubscriberSet(channel);
        }
        else
        {
            EnsureSlots(ref _internalSubscribers, channel.Id);
            created = _internalSubscribers[channel.Id] ??= new SubscriberSet(channel);
        }

        log.Subscribers = created;
        return created;
    }

    /// <summary>Every channel that has ever held a subscriber — for the assertions, which walk them all.</summary>
    IEnumerable<SubscriberSet> SubscriberSets()
    {
        foreach (SubscriberSet? set in _wireSubscribers)
        {
            if (set is not null)
            {
                yield return set;
            }
        }

        foreach (SubscriberSet? set in _internalSubscribers)
        {
            if (set is not null)
            {
                yield return set;
            }
        }
    }

    // ---- Debug-only instruments ------------------------------------------------------------
    // Declared here, implemented in Engine.Debug.cs behind `#if DEBUG`. An unimplemented partial
    // method and its call sites are removed by the compiler, so a Release build carries neither the
    // digest nor the assertions — not even as dead code (ADR 0008 §6: "debug builds and the test
    // harness only — never release").
    partial void BeforeBatch(long instant);
    partial void AfterBatch(long instant);
    partial void WakeDispatch(Chip chip, in WakeReason reason);
    partial void BeforeResume(Chip chip);
    partial void AfterResume(Chip chip);
    partial void AfterRecordAppended(in Record record);
    partial void OnWrite(Chip chip, long instant);
    partial void OnWireWrite(Chip chip, long instant);
    partial void OnWriteAndWait(Chip chip, long instant);
    partial void OnRead(Chip chip, long instant);

    // ---- The queue: two entry kinds, keyed (instant, seq) and nothing else -------------------
    abstract class Entry(long instant)
    {
        public long Instant { get; protected set; } = instant;
    }

    sealed class QueuedResume : Entry
    {
        public Chip Chip;
        public ISimContinuation Continuation;
        public long Token;
        public QueuedResume? NextFree;
#if DEBUG
        /// <summary>Why this resume fires — the witness's one fact the chip cannot observe (#132).</summary>
        public WakeReason Reason;
#endif
        public QueuedResume(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason) : base(instant)
        {
            Chip = chip;
            Continuation = continuation;
            Token = token;
#if DEBUG
            Reason = reason;
#else
            _ = reason;
#endif
        }

        public void Reset(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason)
        {
            Instant = instant;
            Chip = chip;
            Continuation = continuation;
            Token = token;
#if DEBUG
            Reason = reason;
#else
            _ = reason;
#endif
        }

        public void ClearRefs()
        {
            Chip = null!;
            Continuation = null!;
        }
    }

    sealed class ApplyWrite(
        Channel channel,
        int driver,
        ushort mask,
        ushort value,
        Chip? waiter,
        ISimContinuation? waiterContinuation,
        long instant,
        long waiterToken) : Entry(instant)
    {
        public Channel Channel { get; } = channel;
        public int Driver { get; } = driver;
        public ushort Mask { get; } = mask;
        public ushort Value { get; } = value;
        public Chip? Waiter { get; } = waiter;
        public ISimContinuation? WaiterContinuation { get; } = waiterContinuation;
        public long WaiterToken { get; } = waiterToken;
    }

    /// <summary>The ordering key: instant first, then the machine's insertion counter. ADR 0007 — nothing else participates.</summary>
    readonly record struct Key(long Instant, long Seq) : IComparable<Key>
    {
        public int CompareTo(Key other) =>
            Instant != other.Instant ? Instant.CompareTo(other.Instant) : Seq.CompareTo(other.Seq);
    }

    /// <summary>
    /// One channel's pending subscribers, in registration order. It carries the channel because the
    /// assertions report what a chip is waiting on, and a table slot is otherwise anonymous.
    /// </summary>
    sealed class SubscriberSet(Channel channel)
    {
        public Channel Channel { get; } = channel;
        public bool HasSingle;
        public Subscriber Single;
        public List<Subscriber>? Extra;

        public void AddOrReplace(in Subscriber sub)
        {
            if (HasSingle)
            {
                if (Single.AfterSeq == sub.AfterSeq && ReferenceEquals(Single.Chip, sub.Chip))
                {
                    Single = sub;
                    return;
                }

                // Promote to list (rare: ≥2 subscribers on one wire)
                Extra ??= new List<Subscriber>(4);
                Extra.Add(Single);
                HasSingle = false;
                Single = default;
                Extra.Add(sub);
                return;
            }

            if (Extra is null || Extra.Count == 0)
            {
                HasSingle = true;
                Single = sub;
                return;
            }

            for (int index = 0; index < Extra.Count; index++)
            {
                if (Extra[index].AfterSeq == sub.AfterSeq && ReferenceEquals(Extra[index].Chip, sub.Chip))
                {
                    Extra[index] = sub;
                    return;
                }
            }

            Extra.Add(sub);
        }

        public void InsertOrdered(in Subscriber sub)
        {
            if (!HasSingle && (Extra is null || Extra.Count == 0))
            {
                HasSingle = true;
                Single = sub;
                return;
            }

            Extra ??= new List<Subscriber>(4);
            if (HasSingle)
            {
                Extra.Add(Single);
                HasSingle = false;
                Single = default;
            }

            int index = 0;
            while (index < Extra.Count && Extra[index].From <= sub.From)
            {
                index++;
            }

            Extra.Insert(index, sub);
        }

        public IEnumerable<Subscriber> AllPending()
        {
            if (HasSingle)
            {
                yield return Single;
            }
            else if (Extra is not null)
            {
                foreach (Subscriber s in Extra)
                {
                    yield return s;
                }
            }
        }
    }

    readonly record struct Subscriber(long From, Chip Chip, ISimContinuation Continuation, long Token, long AfterSeq);
}
