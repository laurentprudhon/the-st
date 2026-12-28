using System.Diagnostics;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Emulator.View;
using TheST.Machine;
using MachineMode = TheST.Machine.Chips.VideoMode;

namespace TheST.Emulator.Host;

/// <summary>
/// <para>The machine host and its run loop — the Emulator's side of `design/host-layer.md` §4, and the
/// ticket's first ask. It creates the machine for a monitor, powers it on and off, restarts it, pauses
/// it, and advances it one frame at the machine's own period, publishing the committed picture to a
/// one-slot mailbox.</para>
///
/// <para><b>One teachable rule: the machine's period is the pace.</b> A tick runs the engine to
/// <c>deadline + FrameTicks</c> — <see cref="Ticks.Frame"/> = 641 024 ticks = 20.032 ms (49.9201 Hz) on
/// the colour tube, <see cref="MachineVideo.MonoFrameTicks"/> = 448 896 = 14.028 ms (71.286 Hz) on the
/// SM124. There is no 50.000 Hz to hold: a host ticking at exactly 50 Hz fabricates one frame every
/// 12.5 s, and the page's display refresh is the <i>presentation</i>, not the machine's clock
/// (ADR 0020 §5).</para>
///
/// <para><b>Nothing here reads a clock.</b> The timer is the shell's (a `PeriodicTimer` in
/// `TheST.Host`, `requestAnimationFrame` in the WASM shell), because a clock in this project would be a
/// clock the browser build cannot run; <see cref="Tick"/> is the verb both shells call, and the frame
/// time it is given is the shell's own measurement of the work it asked for. That is also what makes
/// `check-host-loop` possible without waiting twenty milliseconds a tick.</para>
///
/// <para><b>Power, reset and monitor are three different things.</b> Power on/off and restart are
/// lifecycle: create the machine, load the boot image (ADR 0010), destroy it. <c>reset</c> is the
/// machine's own input — the board's `/RESET` net — and since #239 it is the wire's second driver: the
/// machine goes low for 496 of its own ticks and the guest re-enters at the ROM's vectors, keeping its
/// RAM (<see cref="Reset"/>). The monitor is a start-up input fixed for the machine's life
/// (<c>Machine(Monitor)</c>), so changing it restarts the machine.</para>
/// </summary>
public sealed class MachineHost : IDisposable
{
    /// <summary>How many ticks one step advances before it looks at the part's counter again — one CPU clock (`Clk` = 4).</summary>
    const long StepGranularity = 4;

    /// <summary>
    /// How far a step chases its instruction: 200 000 clocks is 800 000 ticks, twelve frames. A part
    /// in `STOP` retires nothing however long it runs, so the step gives up rather than spin.
    /// </summary>
    const int StepGuardClocks = 200_000;

    TheST.Machine.Machine? _machine;
    long _deadline;

    /// <summary>
    /// The debugger's session views and its boundary observer (#431, `design/analysis-toolchain.md` §8):
    /// the host loop runs the machine through <see cref="MachineDebugger.RunTo"/> so the ledgers (the
    /// sector reads, the keyboard ACIA bytes and the vector installs) are captured at the boundaries
    /// the runs pass — the machine itself gains no record and its folds do not move.
    /// </summary>
    MachineDebugger? _debugger;

    /// <summary>The condition the seam armed with <c>debug-break</c>, and its descriptor for the debugger.</summary>
    BreakCondition? _armedBreak;
    string? _armedDescriptor;

    /// <summary>
    /// The engine's own gate (#239). The shell runs the machine on two threads — the frame pump's timer
    /// and a page's command, which may be `run-ticks`, `step-instruction` or `reset` — and the engine is
    /// single-threaded by design (ADR 0008: one scheduler, no locks in the machine). So the serialisation
    /// lives here, at the one object that owns the machine: a command that advances it takes the gate, and
    /// the next tick waits for it. One monitor a frame, against 20 ms of work.
    /// </summary>
    readonly object _gate = new();

    /// <summary>
    /// The write-back store each drive's disk came from, if it came from one (#234). The Machine never
    /// names a store, so the host is where the pairing lives: a disk's store is synced and flushed when
    /// it leaves the drive.
    /// </summary>
    readonly Dictionary<int, IMediaStore> _stores = new();

    /// <summary>
    /// <para><b>The media in each socket</b> (#310) — the drive's own mechanical state, which outlives the
    /// machine: a disk is inserted and ejected with the machine on <i>or</i> off (the owner's ruling:
    /// <i>"this is a mecanical action"</i>), so the medium is the host's and the machine learns it at the
    /// next <c>power on</c> — the same shape #295 gave the boot image.</para>
    /// </summary>
    readonly LoadedImage?[] _mounted = new LoadedImage?[2];

    /// <summary>The one-slot hand-off the transport reads (§4).</summary>
    public FrameMailbox Mailbox { get; } = new();

    /// <summary>The tube plugged in. A start-up input, so this changes only across a restart.</summary>
    public FrameMonitor Monitor { get; private set; } = FrameMonitor.Colour;

    /// <summary>Whether a machine exists to run.</summary>
    public bool IsPoweredOn => _machine is not null;

    /// <summary>Whether the loop is held (§4: pause stops the timer; the page keeps the last picture).</summary>
    public bool IsPaused { get; private set; }

    /// <summary>One frame's length in machine ticks: the raster's own period, never a rounded 50 Hz.</summary>
    public long FrameTicks => Monitor == FrameMonitor.Mono ? 501L * 896 : Ticks.Frame;

    /// <summary>One frame's length in milliseconds — 20.032 colour, 14.028 mono.</summary>
    public double FramePeriodMs => FrameTicks * 1000.0 / Ticks.Second;

    /// <summary>The machine's own instant in ticks.</summary>
    public long MachineTime => _machine?.Engine.MachineTime ?? 0;

    /// <summary>Ticks the loop has asked for since power-on.</summary>
    public long TicksRun { get; private set; }

    /// <summary>Frames the loop has advanced — a tick counts even when the machine has not committed one.</summary>
    public long FramesRun { get; private set; }

    /// <summary>Instructions the CPU has retired — read from the part's own counter.</summary>
    public long Instructions => _machine?.Cpu.Emulator.Instructions ?? 0;

    /// <summary>
    /// What the part is doing over the last tick's window (#254): `running`, `stopped` or `stuck`, the
    /// three answers <see cref="TheST.Machine.CpuActivityRule"/> derives from the part's own two latches
    /// and its counter.
    /// <para>A window is one frame of this host, so `stuck` reads "a whole frame without one retired
    /// instruction, and neither a `STOP` nor the `HALT` pin to explain it" — the state `#278`'s halt was,
    /// and a state an idle guest is never in (an idle guest is in `STOP`, which is `stopped`).</para>
    /// <para>A host that has run no window yet answers `running`: it was just powered on, which is a start,
    /// and nothing has stopped it. A paused or powered-off host keeps the last window's answer — the page's
    /// own `power` and `paused` already carry what those states are, and this field never invents a window
    /// that was not run.</para>
    /// </summary>
    public CpuActivity Activity { get; private set; } = CpuActivity.Running;

    /// <summary>The retired-instruction count at the instant the current tick began — <see cref="Activity"/>'s window.</summary>
    long _instructionsAtTickStart;

    /// <summary>The picture the last tick published, as the projections describe it.</summary>
    public FrameSnapshot? Snapshot { get; private set; }

    /// <summary>
    /// How long the last tick took, in milliseconds — the backend's own measurement of one frame's
    /// generation (§4). Reported, never gated: it is this host's reading at this instant.
    /// </summary>
    public double LastFrameMs { get; private set; }

    /// <summary>The machine's raster as the Shifter is driving it now — the geometry's input.</summary>
    public FrameRaster Raster => Snapshot?.Raster
        ?? (Monitor == FrameMonitor.Mono ? FrameRaster.Mono : FrameRaster.Colour);

    /// <summary>
    /// The mode the Shifter is driving now — `$FF8260`'s low bits, live, one value more than
    /// <see cref="Raster"/> carries. The pointer's scale needs the low/medium bit and the raster cannot
    /// give it (ADR 0017 §3.4's amendment), so this reads the register rather than the committed
    /// picture: a guest that writes `$FF8260` at a VBL changes the scale at that write, which is when
    /// the picture it draws changes too.
    /// <para>A machine that is off answers its tube's cold state: low res on the colour tube, high res
    /// on the SM124 (`FrameModes.Cold`) — the same fallback <see cref="Raster"/> takes.</para>
    /// </summary>
    public FrameMode Mode => _machine is null ? FrameModes.Cold(Monitor) : ModeOf(_machine.Video.Mode);

    static FrameMode ModeOf(MachineMode mode) => mode switch
    {
        MachineMode.Medium => FrameMode.Medium,
        MachineMode.Mono => FrameMode.Mono,
        _ => FrameMode.Low
    };

    /// <summary>
    /// Creates and starts the machine for <paramref name="monitor"/> with <paramref name="image"/> in its
    /// ROM store, and puts the loop's deadline at the machine's own start.
    /// </summary>
    public void PowerOn(ReadOnlySpan<byte> image, FrameMonitor monitor)
    {
        lock (_gate)
        {
            PowerOff();
            Monitor = monitor;
            _machine = new TheST.Machine.Machine(
                monitor == FrameMonitor.Mono ? TheST.Machine.Monitor.Mono : TheST.Machine.Monitor.Colour);
            _machine.LoadRom(image);
            _machine.Start();

            // **The media is in the sockets, so a new machine reads them at once** (#310): a disk chosen
            // while the machine was off is what this boot boots from — the same start-up-input shape #295
            // gave the image, and the reason `disk-insert` no longer waits for power.
            for (int drive = 0; drive < 2; drive++)
            {
                if (_mounted[drive] is { } held)
                {
                    _machine.Disk.Drive(drive).Insert(held.Media, 0);
                }
            }

            _deadline = 0;
            TicksRun = 0;
            FramesRun = 0;
            IsPaused = false;
            // A new machine is observed from its first boundary: the debugger's views over this
            // machine's own view, and no condition armed until the seam says so (#431).
            _debugger = new MachineDebugger(_machine.Engine, _machine.View);
            _armedBreak = null;
            _armedDescriptor = null;
            // a new machine has run no window yet, and a start is not a stop (#254): the part's first frame
            // answers for itself, and until it does the page reads the same word a legal answer can have
            Activity = CpuActivity.Running;
            Snapshot = null;
            Mailbox.Clear();
        }
    }

    /// <summary>
    /// Destroys the machine. The page keeps whatever picture it last drew. **The media stay in the
    /// sockets** (#310): switching a machine off does not take its disks out of the drives, so a disk
    /// whose last sector was written is flushed here and re-read by the next `power on`.
    /// </summary>
    public void PowerOff()
    {
        lock (_gate)
        {
            FlushMounted();
            _machine = null;
            _debugger = null;
            _armedBreak = null;
            _armedDescriptor = null;
            _deadline = 0;
            TicksRun = 0;
            FramesRun = 0;
            Snapshot = null;
            IsPaused = false;
            Mailbox.Clear();
        }
    }

    /// <summary>Power off, power on: a cold start with the same image and the same tube.</summary>
    public void Restart(ReadOnlySpan<byte> image) => PowerOn(image, Monitor);

    // =========================================================================================
    // The drives (#234): a mount and an eject, and the store's file at both boundaries.
    // =========================================================================================

    /// <summary>
    /// Mounts a loaded image in a drive — **with the machine on or off** (#310). The one who leaves is
    /// flushed first (<see cref="IMediaStore"/>'s <c>Sync</c> and <c>Flush</c>), the sidecar's write-protect
    /// tab is read onto the medium (trap 9 of #234: missing means writable), and the mount is stamped with
    /// <see cref="MachineTime"/> — a record's instant is the machine's, never the host's.
    /// <para><b>A disk is a mechanical action</b>: the medium is held in the socket and a running machine
    /// reads it at once; a machine that is off learns it at the next <see cref="PowerOn"/> (a disk inserted
    /// before power-on is precisely how a title boots from it). Answers false only for a drive that is not
    /// 0 or 1. A disk the other drive holds is **moved** (#331) — see the other overload.</para>
    /// </summary>
    public bool Insert(int drive, LoadedImage image)
    {
        lock (_gate)
        {
            return InsertUnderGate(drive, image.Store.SourcePath, _ => image);
        }
    }

    /// <summary>
    /// <para>Inserts the file at <paramref name="sourcePath"/> into <paramref name="drive"/> — **with the
    /// machine on or off, and whatever the drives are doing** (#310, #331: <i>"we should be able to insert
    /// and eject a disk from drive anytime, whatever is the current machine or drive status"</i>).</para>
    ///
    /// <para><b>One file, one store is kept by the move, not by a refusal.</b> When the other drive holds
    /// the same file, that socket is flushed and emptied inside this one hold of the gate, and the file is
    /// opened by <paramref name="load"/> **after** the flush: a title's last sector lands in the file there
    /// (<see cref="FlushStore"/>), and a content-addressed file the write-back renamed (#253) is opened at
    /// the path its own store now answers. The load is inside the gate too — two seam commands racing
    /// (insert here, eject there) can otherwise leave no store or two.</para>
    /// </summary>
    public bool Insert(int drive, string? sourcePath, Func<string, LoadedImage> load)
    {
        lock (_gate)
        {
            return InsertUnderGate(drive, sourcePath, load);
        }
    }

    bool InsertUnderGate(int drive, string? sourcePath, Func<string, LoadedImage> load)
    {
        if (drive is < 0 or > 1)
        {
            return false;
        }

        // #331: the disk sitting in the other drive is moved here — flushed and emptied before this
        // drive mounts, so no instant has two stores over one path and the leaving socket's writes land.
        int other = 1 - drive;
        if (sourcePath is not null
            && _stores.TryGetValue(other, out IMediaStore? held)
            && string.Equals(held.SourcePath, sourcePath, StringComparison.Ordinal))
        {
            Eject(other);
            sourcePath = held.SourcePath;      // a write-back may have renamed the file (#253)
        }

        // The drive being replaced flushes its own store too — and if that flush renamed the very file
        // this insert names (the same disk re-inserted in its own drive), the loader follows the file.
        string? replacedPath = StorePathOf(drive);
        FlushStore(drive);
        if (sourcePath is not null && string.Equals(replacedPath, sourcePath, StringComparison.Ordinal)
            && StorePathOf(drive) is { } moved)
        {
            sourcePath = moved;
        }

        LoadedImage image = load(sourcePath ?? string.Empty);
        if (image.Store.WriteProtected)
        {
            image.Media.SetWriteProtected(true);
        }

        // The socket first, the machine second: an off machine has nowhere to put a medium, and the
        // socket is what the next power-on applies.
        _mounted[drive] = image;
        _stores[drive] = image.Store;

        if (_machine is not null)
        {
            _machine.Disk.Drive(drive).Insert(image.Media, MachineTime);
        }

        return true;
    }

    /// <summary>Ejects a drive with the machine on or off: the store is synced and flushed before the media is dropped (§5.3).</summary>
    public bool Eject(int drive)
    {
        lock (_gate)
        {
            if (drive is < 0 or > 1)
            {
                return false;
            }

            FlushStore(drive);
            _mounted[drive] = null;
            _stores.Remove(drive);

            if (_machine is not null)
            {
                _machine.Disk.Drive(drive).Eject(MachineTime);
            }

            return true;
        }
    }

    /// <summary>
    /// The medium in one socket (#310) — the drives' own state, answered with the machine off too, for the
    /// projections. Null for a drive that is not 0 or 1, or an empty socket.
    /// </summary>
    public TheST.Machine.Chips.DiskMedia? MediaIn(int drive) => drive is < 0 or > 1 ? null : _mounted[drive]?.Media;

    /// <summary>
    /// The path of the file the drive's disk came from, for the projections' <c>insertedIn</c> — a host
    /// fact the seam uses to answer which entry a drive holds and never writes down.
    /// </summary>
    internal string? StorePathOf(int drive) => _stores.TryGetValue(drive, out IMediaStore? store) ? store.SourcePath : null;

    /// <summary>
    /// The medium follows the file. The Machine never names a store, so the host is the one who knows a
    /// disk was written: it diffs the media against the source and flushes it whenever the disk leaves
    /// the drive or the console stops.
    /// </summary>
    void FlushStore(int drive)
    {
        if (_machine is null || !_stores.TryGetValue(drive, out IMediaStore? store))
        {
            return;
        }

        var media = _machine.Disk.Drive(drive).Media;
        if (media is not null)
        {
            store.Sync(media);
        }

        store.Flush();
    }

    /// <summary>
    /// Flushes every mounted store and keeps the mounts (#310): the writes must land when the machine
    /// stops, and the medium must still be in the drive when it starts again.
    /// </summary>
    void FlushMounted()
    {
        foreach (int drive in _stores.Keys.ToArray())
        {
            FlushStore(drive);
        }
    }

    /// <summary>
    /// <para><b>The page's reset</b> — the machine's own `/RESET` input, not lifecycle (#239). The machine,
    /// its RAM and the mailbox all stay: the guest is re-initialised at the ROM's vectors and boots
    /// again, which is the difference TOS can tell between this and <see cref="Restart"/>.</para>
    ///
    /// <para>Refused while paused: the hold is 496 machine ticks, and running them inside a pause would
    /// carry the machine past an instant the loop was told never to reach (<c>Machine.Reset</c> advances
    /// the machine through its own hold). The deadline is moved to where the machine now is, so the next
    /// tick continues from the reset rather than re-running the span.</para>
    /// </summary>
    public bool Reset()
    {
        lock (_gate)
        {
            if (_machine is null || IsPaused || _machine.Engine.Paused)
            {
                return false;
            }

            _machine.Reset();
            _deadline = _machine.Engine.MachineTime;
            TicksRun = _deadline;
            return true;
        }
    }

    /// <summary>Holds the loop. The projections keep answering for the current instant (§4).</summary>
    public void Pause() => IsPaused = true;

    /// <summary>
    /// Releases the loop. The deadline stays where the machine stopped, so no time is fabricated.
    /// Also clears a condition pause (`design/analysis-toolchain.md` §8: <c>resume</c> is the one way
    /// out of both pauses — the host loop's and the breakpoint's).
    /// </summary>
    public void Resume()
    {
        IsPaused = false;
        if (_machine is not null && _machine.Engine.Paused)
        {
            _machine.Engine.Resume();
        }
    }

    // ---- the debugger's session: the views, the condition, the pause (#431, design §8) ------------

    /// <summary>The live debugger views and ledgers over the current machine, or null while off.</summary>
    internal MachineDebugger? Debugger => _debugger;

    /// <summary>Whether a condition has paused the engine inside its run (a breakpoint, not the host pause).</summary>
    public bool ConditionPaused => _machine?.Engine.Paused ?? false;

    /// <summary>Whether the host loop's pause holds the machine.</summary>
    public bool HostPaused => IsPaused;

    /// <summary>The descriptor <c>debug-break</c> armed, or null — the state the seam's debugger reports.</summary>
    public string? ArmedBreak => _armedDescriptor;

    /// <summary>
    /// Arms an engine condition for the next run, evaluated with the debugger's own observation: the
    /// first batch it holds pauses the machine with <see cref="ConditionPaused"/> true until
    /// <see cref="ClearBreak"/> or <see cref="Resume"/>. One-shot, like <c>Engine.BreakWhen</c>.
    /// </summary>
    internal void ArmBreak(BreakCondition condition, string descriptor)
    {
        ArgumentNullException.ThrowIfNull(condition);
        _armedBreak = condition;
        _armedDescriptor = descriptor;
        if (_debugger is not null)
        {
            _debugger.StopWhen = ArmedBridge;
        }
    }

    /// <summary>Drops the armed condition and releases the condition pause; answers the state after.</summary>
    internal void ClearBreak()
    {
        _armedBreak = null;
        _armedDescriptor = null;
        if (_debugger is not null)
        {
            _debugger.StopWhen = null;
        }

        if (_machine is not null && _machine.Engine.Paused)
        {
            _machine.Engine.Resume();
        }
    }

    bool ArmedBridge(long instant, in ChipRuns runs, MachineView view)
    {
        if (_armedBreak is not { } condition || !condition(instant, in runs, view))
        {
            return false;
        }

        // One-shot: the run that fires it clears it, as Engine.BreakWhen does.
        _armedBreak = null;
        _armedDescriptor = null;
        if (_debugger is not null)
        {
            _debugger.StopWhen = null;
        }

        return true;
    }

    /// <summary>
    /// One run of the engine to <paramref name="until"/>, observed by the debugger when there is one:
    /// the ledgers are drained at every boundary that carried a record the views want, and an armed
    /// condition stops the run where it holds. Answers the instant the run stopped at.
    /// </summary>
    long RunEngine(long until)
    {
        if (_machine is null)
        {
            return 0;
        }

        return _debugger is null ? _machine.Engine.Run(until) : _debugger.RunTo(until);
    }

    /// <summary>
    /// Starts the machine on another tube. The monitor is a start-up input, so this is a restart — the
    /// picture's raster changes with it and the client is asked for a full frame.
    /// </summary>
    public void SetMonitor(FrameMonitor monitor, ReadOnlySpan<byte> image)
    {
        if (monitor == Monitor && IsPoweredOn)
        {
            return;
        }

        if (!IsPoweredOn)
        {
            // **A tube is a start-up input, and a machine that is off has no start-up to restart** (#260):
            // the selector records the choice and the next `power on` is the one that uses it. Starting the
            // machine here would make choosing a tube a power switch the owner did not press.
            Monitor = monitor;
            return;
        }

        PowerOn(image, monitor);
    }

    /// <summary>
    /// One frame: run the engine to the next deadline, then offer the committed picture to the
    /// mailbox. Answers false when there is nothing to publish — powered off, paused, or no picture yet (the
    /// Shifter has not completed a frame this tube can lock to).
    ///
    /// <para><b>The frame time is this method's own measurement</b>, taken around the work it asked for and
    /// shipped with the frame it describes (§4: the status bar's number is the backend's, never the page's
    /// clock). It is a reading of the host — the shell's console prints the machine at a given instant —
    /// and nothing decides anything by it.</para>
    /// </summary>
    public bool Tick()
    {
        lock (_gate)
        {
            if (_machine is null || IsPaused || _machine.Engine.Paused)
            {
                return false;
            }

            long started = Stopwatch.GetTimestamp();

            _instructionsAtTickStart = Instructions;
            _deadline += FrameTicks;
            long stopped = RunEngine(_deadline);
            if (_machine.Engine.Paused)
            {
                // A condition holds the machine mid-frame: no picture is committed, no frame counted,
                // and the next tick after `resume` continues from where it stopped.
                _deadline = stopped;
                TicksRun = stopped;
                return false;
            }

            TicksRun = _deadline;
            FramesRun++;
            Activity = _machine.Cpu.Emulator.ActivitySince(_instructionsAtTickStart);

            FrameSnapshot? snapshot = FrameSnapshotProjection.Of(_machine.Video, _machine.Sound, _machine.Tube);
            if (snapshot?.Picture is not { } picture)
            {
                // No picture to carry: the block may exist, but a frame without its raster is not a frame.
                Snapshot = snapshot;
                LastFrameMs = 0;
                return false;
            }

            Snapshot = snapshot;
            LastFrameMs = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;

            // **The block travels with the picture it plays with** (ADR 0018 §1). A snapshot whose two
            // halves name different frames has no PCM to ship: resampling the block anyway would double
            // one frame's tone (a paused machine publishes no picture) or slip 20 ms a frame (a mono
            // boot's block is 3 507 entries against the raster's 5 008).
            FrameBlock committed = snapshot.Block;
            bool pcm = snapshot.NamesSameFrame && committed.Count > 0;

            // **The drives' mechanics ride the frame too** (#233's follow-up). A step, a motor's edge or a
            // disk going in is a fact about this instant, and the page plays it in the frame it happened in;
            // two `Snapshot` calls a frame are three fields each.
            DriveMotion drive0 = MotionOf(_machine!, 0);
            DriveMotion drive1 = MotionOf(_machine!, 1);

            var surface = new FrameSurface(
                Raster: picture.Raster,
                Columns: picture.Columns,
                Rows: picture.Rows,
                Frame: picture.Frames,
                FirstTick: picture.FirstTick,
                FrameMs: LastFrameMs,
                BlockEntries: pcm ? committed.Count : 0,
                Drive0: drive0,
                Drive1: drive1);

            Span<byte> target = Mailbox.Stage(surface.PixelBytes);
            RgbaFormat.Expand(picture.Span, target);

            if (pcm)
            {
                committed.Span[..surface.BlockSamples].CopyTo(Mailbox.StageBlock(committed.Count));
            }

            Mailbox.Publish(surface);
            return true;
        }
    }

    /// <summary>One drive's three mechanical fields, as the host hears them — no <c>TheST.Machine</c> type out.</summary>
    static DriveMotion MotionOf(TheST.Machine.Machine machine, int index)
    {
        TheST.Machine.Chips.DriveSnapshot snapshot =
            machine.Disk.Drive(index).Snapshot(machine.Engine.MachineTime);

        return new DriveMotion(snapshot.Present, snapshot.MotorOn, snapshot.Track);
    }

    /// <summary>
    /// Runs a span of the machine without publishing a frame — the seam's `run-ticks` verb (§4). The
    /// deadline moves with the machine, so the next <see cref="Tick"/> continues rather than re-runs.
    /// </summary>
    public long RunTicks(long ticks)
    {
        lock (_gate)
        {
            if (_machine is null || ticks <= 0 || _machine.Engine.Paused)
            {
                return 0;
            }

            long until = _machine.Engine.MachineTime + ticks;
            RunEngine(until);
            _deadline = _machine.Engine.MachineTime;
            TicksRun = _deadline;
            return ticks;
        }
    }

    /// <summary>
    /// Retires exactly one more instruction — §4's `step-instruction`. The engine is advanced in
    /// clock-sized slices until the part's own counter moves; the slices are 8 ticks, so the work inside
    /// a slice is the work the machine would have done anyway, and no instruction is ever half-run.
    /// Answers the ticks the step consumed.
    /// </summary>
    public long StepInstruction()
    {
        lock (_gate)
        {
            if (_machine is null)
            {
                return 0;
            }

            long from = _machine.Engine.MachineTime;
            long target = _machine.Cpu.Emulator.Instructions + 1;
            // Each slice's horizon widens by one CPU clock: `Engine.Run(until)` drains only instants at
            // or before `until` and leaves the machine's time where the last event was — when the CPU's
            // next scheduled instant (a multi-clock instruction's wait) lies past `now + 4`, a fixed
            // four-tick horizon returns without advancing and the step spins on a frozen instant.
            long until = from + StepGranularity;
            for (int clock = 0;
                 clock < StepGuardClocks && _machine.Cpu.Emulator.Instructions < target;
                 clock++)
            {
                _machine.Engine.Run(until);
                until += StepGranularity;
            }

            _deadline = _machine.Engine.MachineTime;
            TicksRun = _deadline;
            return _deadline - from;
        }
    }

    /// <summary>
    /// The machine itself, for the projections — <c>internal</c> on purpose: a host may not name a
    /// `TheST.Machine` type (ADR 0016 §2, `check-layers.sh`), and the two projects are one assembly
    /// boundary apart only for the shells.
    /// </summary>
    internal TheST.Machine.Machine? Machine => _machine;

    public void Dispose()
    {
        PowerOff();
        GC.SuppressFinalize(this);
    }
}
