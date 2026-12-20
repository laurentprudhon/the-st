using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Emulator.Debugger;

/// <summary>
/// The debugger's session runner: the five live views over the machine's debug interface, and the
/// observation loop that fills the two ledgers (the sector reads and the input/vector records)
/// while the machine runs.
///
/// <para><b>One teachable rule: the ledgers are captured at the boundary, never reconstructed.</b>
/// The machine's rings hold 256 records and its records carry no program counter; the PC, the FDC's
/// track/sector registers and the DMA pointer that belong to a read exist at the instant the read
/// happens. So the session sets one <see cref="BreakCondition"/> on the engine, runs the machine to
/// the caller's instant, and each time the condition fires it reads the live view at that boundary,
/// appends the row and resumes. The machine itself gains no record — the digest and the folds stay
/// exactly what they are (design/analysis-toolchain.md §3.1, §4.1).</para>
/// </summary>
public sealed class MachineDebugger
{
    /// <summary>The vector cells the input view watches: the IKBD vector, the VBL vector and the VBL queue's count and pointer.</summary>
    static readonly VectorWatch[] VectorWatches =
    [
        new(0x0000_0118, 4, "ikbd vector"),
        new(0x0000_0070, 4, "vbl vector"),
        new(0x0000_0454, 2, "vbl count"),
        new(0x0000_0456, 4, "vbl queue")
    ];

    readonly Engine _engine;
    readonly MachineView _view;

    // ---- observation state ---------------------------------------------------------------------
    long _busScanSeq;
    long _fdcSeq;
    long _kbdSeq;
    bool _stopRequested;

    // The bus wire's four-record cycle parser.
    bool _haveHigh;
    bool _haveLow;
    bool _expectData;
    ushort _addressHigh;
    ushort _addressLow;
    ushort _control;
    ushort _data;

    // Events found during a condition evaluation, consumed at the boundary they stopped.
    readonly List<long> _aciaReadInstants = [];
    readonly List<(long Instant, int Watch)> _vectorWrites = [];

    // Vector writes whose value is read one boundary later: the bus record appears when the address
    // is asserted, before the slave has performed the write, so a read at that boundary sees the
    // old cell (a long write's first pause read 0 for both halves). The next boundary is after the
    // bus wait, when the store has landed.
    readonly List<(long Instant, int Watch, uint Pc)> _pendingVectors = [];

    /// <summary>Create the session's views and arm the observation at the machine's current instant.</summary>
    public MachineDebugger(Engine engine, MachineView view)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(view);
        _engine = engine;
        _view = view;

        Cpu = new CpuView(view);
        Memory = new MemoryView(view);
        Disk = new DiskView(view);
        Input = new InputView(view);
        Video = new VideoView(view);

        _busScanSeq = NewestSeq(view.Log(Wires.Bus));
        _fdcSeq = NewestSeq(view.Log(Channels.FloppyCommand));
        _kbdSeq = NewestSeq(view.Log(Channels.KeyboardAciaReceive));
    }

    /// <summary>The five views (design/analysis-toolchain.md §4.1).</summary>
    public CpuView Cpu { get; }
    public MemoryView Memory { get; }
    public DiskView Disk { get; }
    public InputView Input { get; }
    public VideoView Video { get; }

    /// <summary>
    /// An optional caller breakpoint in addition to the ledgers: the next <see cref="RunTo"/> that
    /// meets it stops with the machine paused (<see cref="Engine.Paused"/> true), leaving the caller
    /// to read the live views. Resume with <see cref="Engine.Resume"/> and call
    /// <see cref="RunTo"/> again to continue observing.
    /// </summary>
    public BreakCondition? StopWhen { get; set; }

    /// <summary>Drop the captured ledgers and keep the live views; the next <see cref="RunTo"/> starts fresh.</summary>
    public void ClearLedgers()
    {
        Disk.ClearLedger();
        Input.ClearLedgers();
        _aciaReadInstants.Clear();
        _vectorWrites.Clear();
        _pendingVectors.Clear();
        _busScanSeq = NewestSeq(_view.Log(Wires.Bus));
        _fdcSeq = NewestSeq(_view.Log(Channels.FloppyCommand));
        _kbdSeq = NewestSeq(_view.Log(Channels.KeyboardAciaReceive));
        _haveHigh = _haveLow = _expectData = false;
    }

    /// <summary>
    /// Advance the machine to <paramref name="endInstant"/>, observing reads on the way; returns the
    /// instant the machine has reached. The machine must not already be paused by another condition.
    /// Any <see cref="Engine.BreakWhen"/> the caller had set is restored on return (this session
    /// installs its own condition for the run).
    /// </summary>
    public long RunTo(long endInstant)
    {
        if (_engine.Paused)
        {
            throw new InvalidOperationException("the machine is paused — resume it before running the debugger's observation loop");
        }

        BreakCondition? previous = _engine.BreakWhen;
        _engine.BreakWhen = Observe;
        try
        {
            long stopped = _engine.Run(endInstant);
            while (_engine.Paused)
            {
                Drain(_view, stopped);
                if (_stopRequested)
                {
                    _stopRequested = false;
                    return stopped;
                }

                _engine.Resume();
                _engine.BreakWhen = Observe;
                stopped = _engine.Run(endInstant);
            }

            return stopped;
        }
        finally
        {
            _engine.BreakWhen = previous;
        }
    }

    static long NewestSeq(IWireLog log) => log.Count > 0 ? log[log.Count - 1].Seq : long.MinValue;

    /// <summary>The engine's condition: true when the batch just drained carried a record the ledgers want.</summary>
    bool Observe(long instant, in ChipRuns runs, MachineView view)
    {
        bool hit = false;

        if (StopWhen is { } stop && stop(instant, in runs, view))
        {
            _stopRequested = true;
            hit = true;
        }

        // 1. Bus cycles: an ACIA data-register read or a write into a watched vector cell.
        IWireLog bus = view.Log(Wires.Bus);
        if (bus.Count > 0 && bus[bus.Count - 1].Seq != _busScanSeq)
        {
            int after = bus.IndexAfter(_busScanSeq);
            if (after >= 0)
            {
                for (int index = after; index < bus.Count; index++)
                {
                    Record record = bus[index];
                    _busScanSeq = record.Seq;
                    if (ParseBus(record, instant))
                    {
                        hit = true;
                    }
                }
            }
        }

        // 2. The FDC's command records (only the read-sector family makes a ledger row, but any
        //    command record pauses so the ring's newest sequence is consumed in order).
        IWireLog fdc = view.Log(Channels.FloppyCommand);
        if (fdc.Count > 0 && fdc[fdc.Count - 1].Seq != _fdcSeq)
        {
            hit = true;
        }

        // 3. The keyboard ACIA's receive records.
        IWireLog keyboard = view.Log(Channels.KeyboardAciaReceive);
        if (keyboard.Count > 0 && keyboard[keyboard.Count - 1].Seq != _kbdSeq)
        {
            hit = true;
        }

        return hit;
    }

    bool ParseBus(Record record, long instant)
    {
        switch (record.Mask)
        {
            case 0xFF00:
                _addressHigh = record.Value;
                _haveHigh = true;
                return false;
            case 0xFFFE:
                _addressLow = record.Value;
                _haveLow = true;
                return false;
            case 0x8000:
                // The cycle's release record: the answer has landed, so a pending vector read can
                // take the cell's written value. Pause at this boundary while one is owed.
                return _pendingVectors.Count > 0;
            case 0xFFFF:
                if (!_expectData)
                {
                    _control = record.Value;
                    _expectData = true;
                    return false;
                }

                _data = record.Value;
                _expectData = false;
                if (!_haveHigh || !_haveLow)
                {
                    return false;
                }

                _haveHigh = false;
                _haveLow = false;
                uint address = ((uint)_addressHigh << 16) | (_addressLow & 0xFFFEu) | (uint)(_control & 1);
                bool write = (_control & 0x0100) != 0;

                if (!write && address == 0x00FF_FC02)
                {
                    _aciaReadInstants.Add(instant);
                    return true;
                }

                if (write)
                {
                    int watch = FindVectorWatch(address);
                    if (watch >= 0)
                    {
                        _vectorWrites.Add((instant, watch));
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    static int FindVectorWatch(uint address)
    {
        for (int index = 0; index < VectorWatches.Length; index++)
        {
            VectorWatch watch = VectorWatches[index];
            if (address >= watch.Address && address < watch.Address + (uint)watch.Bytes)
            {
                return index;
            }
        }

        return -1;
    }

    void Drain(MachineView view, long instant)
    {
        _ = instant;

        // ---- FDC command records since the last drain -------------------------------------------
        IWireLog commandLog = view.Log(Channels.FloppyCommand);
        int commandIndex = commandLog.IndexAfter(_fdcSeq);
        if (commandIndex >= 0)
        {
            for (int index = commandIndex; index < commandLog.Count; index++)
            {
                Record record = commandLog[index];
                _fdcSeq = record.Seq;
                byte command = (byte)record.Value;
                if ((command & 0xE0) != 0x80)
                {
                    continue;
                }

                IFloppyView fdc = view.Disk.Fdc;
                int drive = view.Disk.SelectedDrive;
                int side = 0;
                if (drive == 0)
                {
                    side = view.Disk.Drive0.Snapshot(record.Instant).Side;
                }
                else if (drive == 1)
                {
                    side = view.Disk.Drive1.Snapshot(record.Instant).Side;
                }

                Disk.AddRow(new SectorReadRow(
                    Instant: record.Instant,
                    Track: fdc.TrackRegister,
                    Side: side,
                    Sector: fdc.SectorRegister,
                    DmaAddress: view.Disk.DmaAddress,
                    Pc: view.Cpu.PC,
                    Drive: drive,
                    Command: command,
                    Multiple: (command & 0x10) != 0));
            }
        }

        // ---- keyboard ACIA receive records since the last drain ---------------------------------
        IWireLog receiveLog = view.Log(Channels.KeyboardAciaReceive);
        int receiveIndex = receiveLog.IndexAfter(_kbdSeq);
        if (receiveIndex >= 0)
        {
            for (int index = receiveIndex; index < receiveLog.Count; index++)
            {
                Record record = receiveLog[index];
                _kbdSeq = record.Seq;
                Input.AddReceive(record.Instant, (byte)record.Value);
            }
        }

        // ---- the reads and vector writes found in the bus records at this boundary --------------
        if (_aciaReadInstants.Count > 0)
        {
            uint pc = view.Cpu.PC;
            foreach (long readInstant in _aciaReadInstants)
            {
                Input.NoteRead(readInstant, pc, null);
            }

            _aciaReadInstants.Clear();
        }

        // The vector values are read at the release boundary of their write's bus cycle: the store
        // has landed by then (the assertion record this boundary may have seen is read next time).
        if (_pendingVectors.Count > 0)
        {
            foreach ((long writeInstant, int watch, uint pc) in _pendingVectors)
            {
                VectorWatch spec = VectorWatches[watch];
                uint value = spec.Bytes == 4
                    ? view.Memory.Long(spec.Address)
                    : view.Memory.Word(spec.Address);
                Input.AddVector(new VectorInstall(writeInstant, spec.Address, value, pc, spec.Bytes));
            }

            _pendingVectors.Clear();
        }

        if (_vectorWrites.Count > 0)
        {
            uint pc = view.Cpu.PC;
            var seen = new HashSet<int>();
            foreach ((long writeInstant, int watch) in _vectorWrites)
            {
                if (!seen.Add(watch))
                {
                    continue;
                }

                _pendingVectors.Add((writeInstant, watch, pc));
            }

            _vectorWrites.Clear();
        }
    }

    readonly record struct VectorWatch(uint Address, int Bytes, string Name);
}
