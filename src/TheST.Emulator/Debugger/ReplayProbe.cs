using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using TheST.Emulator.Media;
using TheST.Emulator.View;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Emulator.Debugger;

/// <summary>One peek asked of the probe: a run of RAM bytes at a frame boundary.</summary>
public readonly record struct ReplayPeekRequest(int Frame, uint Address, int Length);

/// <summary>One instruction of the probe's call-range ring: its entry clock, the prefetch PC and the opcode.</summary>
public readonly record struct ReplayRingEntry(long Clock, uint Pc, ushort Opcode);

/// <summary>
/// One call-range hit as the probe records it (#472): the ring dump's numbers beside the chip
/// counters at the same instruction-entry instant — the header the call log carries.
/// </summary>
public sealed record ReplayCallHit(
    int Hit,
    uint Pc,
    long Clock,
    ushort Opcode,
    int Ring,
    int Line,
    long Cycle,
    long LineTicks,
    long TimerBExpiries,
    long DeCounts,
    long DeRecords,
    ImmutableArray<ReplayRingEntry> Entries,
    byte[]? RamDump);

/// <summary>One peek's answer: the bytes read through the machine's RAM at the frame boundary.</summary>
public sealed record ReplayPeekResult(int Frame, uint Address, byte[] Bytes);

/// <summary>
/// One frame boundary's observation (#472): the counters, the committed picture's digest and pixel
/// delta, and — when the options asked for them — the snapshot, the 1 MiB RAM dump, the PPM picture
/// bytes and the peeks that fall on this frame.
/// </summary>
public sealed record ReplayFrameObservation(
    int Frame,
    long Instructions,
    uint Pc,
    long Fields,
    long FirstTick,
    bool OutOfRange,
    string Sha16,
    long PixelDiff,
    FrameSnapshot? Snapshot,
    byte[]? RamDump,
    byte[]? PicturePpm,
    ImmutableArray<ReplayPeekResult> Peeks);

/// <summary>One row of the FDC command log the probe answers at the end of a run.</summary>
public sealed record ReplayFdcRow(long Instant, ushort Value, long Seq);

/// <summary>
/// The replay probe's options — the contract <c>stprobe</c> carried in scratch, restated here
/// (<c>design/machine-debugging.md</c>). Flags map one to one; the CLI (<c>analysis-cli probe</c>)
/// parses them and owns the output files, the probe owns the machine and the observations.
/// </summary>
public sealed class ReplayProbeOptions
{
    /// <summary>The TOS image loaded at power-on (default <c>roms/emutos-1.4/etos256uk.img</c>).</summary>
    public string RomPath { get; set; } = "roms/emutos-1.4/etos256uk.img";

    /// <summary>The media mounted in drive A at power-on, or null for an empty drive.</summary>
    public string? FloppyPath { get; set; }

    /// <summary>The tube plugged in; defaults to the colour monitor every boot was measured on.</summary>
    public FrameMonitor Monitor { get; set; } = FrameMonitor.Colour;

    /// <summary>How many frames the probe runs (harness frames: tick slabs of <see cref="Ticks.Frame"/>).</summary>
    public int Frames { get; set; } = 100;

    /// <summary>The frame boundary at which the probe swaps/inserts media; 0 means never.</summary>
    public int InsertAtFrame { get; set; }

    /// <summary>The media to insert at <see cref="InsertAtFrame"/>; null remounts <see cref="FloppyPath"/> late.</summary>
    public string? InsertPath { get; set; }

    /// <summary>Compute the per-frame picture SHA-256 (first eight bytes, uppercase hex).</summary>
    public bool PictureSha { get; set; } = true;

    /// <summary>Frame numbers whose boundary dumps the full 1 MiB of RAM.</summary>
    public HashSet<int> RamAtFrames { get; } = [];

    /// <summary>Call-ring hit numbers whose hit dumps the full 1 MiB of RAM.</summary>
    public HashSet<int> RamAtHits { get; } = [];

    /// <summary>The peeks to answer, each at its frame boundary.</summary>
    public List<ReplayPeekRequest> Peeks { get; } = [];

    /// <summary>Frame numbers whose boundary encodes the committed picture as a P6 PPM.</summary>
    public HashSet<int> PictureAtFrames { get; } = [];

    /// <summary>The call range's inclusive low PC; both bounds zero means no call observer.</summary>
    public uint CallLo { get; set; }

    /// <summary>The call range's inclusive high PC.</summary>
    public uint CallHi { get; set; }

    /// <summary>How many call-range hits the observer records (the last wins for the log).</summary>
    public int CallMax { get; set; } = 10;

    /// <summary>The frame from whose start the observers are installed lazily; 0 installs before power-on.</summary>
    public int CallFromFrame { get; set; }

    /// <summary>The call ring's depth (the last N instructions kept on each hit).</summary>
    public int RingDepth { get; set; } = 48;

    /// <summary>The first traced frame; -1 means no instruction trace is delivered.</summary>
    public int TraceFromFrame { get; set; } = -1;

    /// <summary>The last traced frame (inclusive).</summary>
    public int TraceToFrame { get; set; } = -1;

    /// <summary>The read-watch range (inclusive), or null for none. Debug builds only.</summary>
    public (uint Lo, uint Hi)? ReadWatch { get; set; }

    /// <summary>The write-watch range (inclusive), or null for none. Debug builds only.</summary>
    public (uint Lo, uint Hi)? WriteWatch { get; set; }

    /// <summary>The first frame the cycle watch records (-1 = from the start).</summary>
    public int WatchFromFrame { get; set; } = -1;

    /// <summary>The last frame the cycle watch records.</summary>
    public int WatchToFrame { get; set; } = 100_000_000;
}

/// <summary>
/// The replay probe (#472, <c>design/machine-debugging.md</c>): owns a <see cref="MachineModel"/>
/// for one deterministic replay and exposes the observations the machine-behaviour sessions read
/// from scratch's <c>stprobe</c> — the instruction observer, the Debug-only cycle observer, the
/// call-range ring with the chip timing at each hit, the frame-boundary digests and snapshots
/// through <see cref="FrameSnapshotProjection"/>, media insert at a frame boundary, the 1 MiB RAM
/// dump, peeks and the FDC command log.
///
/// <para><b>One rule: an instrument observes; it never moves the machine.</b> The probe installs the
/// CPU's read-only <see cref="TheST.Machine.Cpu.M68000.Emulator.Observer"/> (and, in a Debug build,
/// its <c>CycleObserver</c>); it adds no record, no wire write, no wake and no fold. A run with the
/// probe attached leaves the boot's digest, the two tubes' folds, the two wake chains and G8 exactly
/// where a plain <see cref="MachineModel"/> run leaves them (<c>check-probe</c>; the record quotes
/// the <c>boot --frames 1400</c> constants beside a probe-neutral run).</para>
///
/// <para><b>The frame loop is the scratch probe's own</b>: <see cref="MachineModel.Start"/>, then
/// for frame 1..N <c>Engine.Run(frame * Ticks.Frame)</c>; observers installed before <c>Start</c>
/// unless <see cref="ReplayProbeOptions.CallFromFrame"/> is positive, in which case they are
/// installed at that frame's boundary (the lazy observer the #452 sessions used to avoid tracing
/// a boot). The probe never touches <c>TheST.Machine</c>'s sources.</para>
/// </summary>
public sealed class ReplayProbe : IDisposable
{
    readonly ReplayProbeOptions _options;
    readonly MachineModel _machine;
    readonly string? _insertPath;
    readonly Queue<ReplayRingEntry> _ring = new();
    readonly Action<long, ushort, uint>? _callObserver;
    Action<long, ushort, uint>? _instructionChain;
    bool _observersInstalled;
    bool _ran;
    bool _disposed;
    int _callHits;
    int _frame;
    long _traceLines;
#if DEBUG
    Action<bool, int, uint, ushort>? _cycleObserver;
#endif

    /// <summary>Create the probe, load the ROM and mount the boot disk (nothing runs until <see cref="Run"/>).</summary>
    public ReplayProbe(ReplayProbeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;

        if (options.Frames <= 0)
        {
            throw new ArgumentException("the probe needs a positive frame count");
        }

        if (options.InsertAtFrame < 0)
        {
            throw new ArgumentException("--insert-at takes a positive frame number");
        }

        if (options.InsertAtFrame > 0)
        {
            string? path = options.InsertPath ?? options.FloppyPath;
            if (path is null)
            {
                throw new InvalidOperationException("--insert-at without ':PATH' needs a boot disk to remount");
            }

            _insertPath = path;
        }

        if (!File.Exists(options.RomPath))
        {
            throw new FileNotFoundException($"no ROM image at {options.RomPath}");
        }

        byte[] rom = File.ReadAllBytes(options.RomPath);
        _machine = new MachineModel(options.Monitor == FrameMonitor.Mono ? TheST.Machine.Monitor.Mono : TheST.Machine.Monitor.Colour);
        _machine.LoadRom(rom);

        if (options.FloppyPath is not null)
        {
            LoadedImage mounted = DiskImageLoader.Open(options.FloppyPath);
            _machine.Disk.Drive(0).Insert(mounted.Media, 0);
        }

        Cpu = new CpuView(_machine.View);
        Memory = new MemoryView(_machine.View);
        Video = new VideoView(_machine.View);

        if (options.CallLo != 0 || options.CallHi != 0)
        {
            _callObserver = ObserveCall;
        }
    }

    /// <summary>The machine the probe owns for the duration of the replay.</summary>
    public MachineModel Machine => _machine;

    /// <summary>The live CPU view over the probe's machine.</summary>
    public CpuView Cpu { get; }

    /// <summary>The live memory view over the probe's machine.</summary>
    public MemoryView Memory { get; }

    /// <summary>The live video view over the probe's machine.</summary>
    public VideoView Video { get; }

    /// <summary>The frame boundary the probe is at (0 before <see cref="Run"/>).</summary>
    public int Frame => _frame;

    /// <summary>The machine's instruction count.</summary>
    public long Instructions => _machine.Cpu.Emulator.Instructions;

    /// <summary>The machine's own time, in ticks.</summary>
    public long MachineTime => _machine.Engine.MachineTime;

    /// <summary>The CPU's prefetch PC (remember: it reads prefetch, not the executing address).</summary>
    public uint Pc => _machine.Cpu.PC;

    /// <summary>How many call-range hits the probe recorded.</summary>
    public int CallHits => _callHits;

    /// <summary>How many instructions fell inside the configured trace window.</summary>
    public long TraceLines => _traceLines;

    /// <summary>Whether the cycle observer exists in this build (Debug only).</summary>
    public static bool SupportsCycleWatch
    {
        get
        {
#if DEBUG
            return true;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// An optional observer called for every instruction once the probe's observers are installed:
    /// <c>(clock, opcode, pc)</c> — the instruction-entry instant in machine ticks (four per CPU
    /// clock), the word read and the prefetch address it was read from.
    /// </summary>
    public Action<long, ushort, uint>? InstructionObserver { get; set; }

    /// <summary>
    /// Called for every instruction inside the configured trace window:
    /// <c>(frame, clock, pc, opcode)</c>. Null when no trace was asked for.
    /// </summary>
    public Action<int, long, uint, ushort>? TraceObserver { get; set; }

    /// <summary>Raised for each call-range hit; the hit carries the ring when it is in the options' RAM set.</summary>
    public event Action<ReplayCallHit>? CallHitRecorded;

    /// <summary>Raised at every frame boundary with the boundary's observation.</summary>
    public event Action<ReplayFrameObservation>? FrameCompleted;

    /// <summary>Raised when the probe inserts media at a frame boundary: the frame and the media path.</summary>
    public event Action<int, string>? MediaInserted;

    /// <summary>
    /// Install the Debug-only cycle observer (<c>isWrite, fc, address, data</c> per bus cycle).
    /// A Release build refuses with a named error rather than silently doing nothing.
    /// </summary>
    public void SetCycleObserver(Action<bool, int, uint, ushort>? observer)
    {
#if DEBUG
        _cycleObserver = observer;
#else
        _ = observer;
        throw new InvalidOperationException("cycle watch is a Debug-build instrument");
#endif
    }

    /// <summary>Run the replay: power on the machine, run frame by frame, raise the observations.</summary>
    public void Run()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ran)
        {
            throw new InvalidOperationException("the probe has already run");
        }

        _ran = true;
        if (_options.CallFromFrame <= 0)
        {
            InstallObservers();
        }

        _machine.Start();

        byte[]? previous = null;
        long frameTicks = Ticks.Frame;
        for (int frame = 1; frame <= _options.Frames; frame++)
        {
            _frame = frame;
            if (_options.CallFromFrame > 0 && frame == _options.CallFromFrame)
            {
                InstallObservers();
            }

            if (_options.InsertAtFrame > 0 && frame == _options.InsertAtFrame)
            {
                LoadedImage media = DiskImageLoader.Open(_insertPath!);
                _machine.Disk.Drive(0).Insert(media.Media, _machine.Engine.MachineTime);
                MediaInserted?.Invoke(frame, _insertPath!);
            }

            _machine.Engine.Run(frame * frameTicks);

            bool wantSnapshot = _options.PictureSha || FrameCompleted is not null || _options.PictureAtFrames.Count > 0;
            FrameSnapshot? snapshot = wantSnapshot
                ? FrameSnapshotProjection.Of(_machine.Video, _machine.Sound, _machine.Tube)
                : null;

            string sha16 = "-";
            long diff = -1;
            long fields = -1;
            long firstTick = -1;
            bool outOfRange = false;
            byte[]? picturePpm = null;
            if (snapshot?.Picture is { } picture)
            {
                fields = picture.Frames;
                firstTick = picture.FirstTick;
                outOfRange = picture.OutOfRange;

                if (_options.PictureSha)
                {
                    ReadOnlySpan<ushort> pixels = picture.Pixels.AsSpan();
                    var bytes = new byte[pixels.Length * 2];
                    for (int k = 0; k < pixels.Length; k++)
                    {
                        bytes[2 * k] = (byte)(pixels[k] >> 8);
                        bytes[2 * k + 1] = (byte)pixels[k];
                    }

                    sha16 = Convert.ToHexString(SHA256.HashData(bytes), 0, 8);
                    if (previous is not null && previous.Length == bytes.Length)
                    {
                        long changed = 0;
                        for (int k = 0; k < pixels.Length; k++)
                        {
                            ushort old = (ushort)((previous[2 * k] << 8) | previous[2 * k + 1]);
                            if (old != pixels[k])
                            {
                                changed++;
                            }
                        }

                        diff = changed;
                    }

                    previous = bytes;
                }

                if (_options.PictureAtFrames.Contains(frame))
                {
                    picturePpm = EncodePpm(picture);
                }
            }

            var peeks = ImmutableArray<ReplayPeekResult>.Empty;
            if (_options.Peeks.Count > 0)
            {
                var builder = ImmutableArray.CreateBuilder<ReplayPeekResult>();
                foreach (ReplayPeekRequest peek in _options.Peeks)
                {
                    if (peek.Frame == frame)
                    {
                        builder.Add(new ReplayPeekResult(frame, peek.Address, Peek(peek.Address, peek.Length)));
                    }
                }

                peeks = builder.ToImmutable();
            }

            byte[]? ram = _options.RamAtFrames.Contains(frame) ? DumpRam() : null;

            FrameCompleted?.Invoke(new ReplayFrameObservation(
                Frame: frame,
                Instructions: _machine.Cpu.Emulator.Instructions,
                Pc: _machine.Cpu.PC,
                Fields: fields,
                FirstTick: firstTick,
                OutOfRange: outOfRange,
                Sha16: sha16,
                PixelDiff: diff,
                Snapshot: snapshot,
                RamDump: ram,
                PicturePpm: picturePpm,
                Peeks: peeks));
        }
    }

    /// <summary>The full 1 MiB of machine RAM, read through the host's view (no device side effect).</summary>
    public byte[] DumpRam()
    {
        var ram = new byte[0x10_0000];
        _machine.PeekBytes(0, ram);
        return ram;
    }

    /// <summary>A run of machine RAM bytes at the current instant.</summary>
    public byte[] Peek(uint address, int length)
    {
        if (length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "a peek asks for at least one byte");
        }

        var bytes = new byte[length];
        _machine.PeekBytes(address, bytes);
        return bytes;
    }

    /// <summary>The committed picture and block as the seam's projection answers them right now.</summary>
    public FrameSnapshot? Snapshot() => FrameSnapshotProjection.Of(_machine.Video, _machine.Sound, _machine.Tube);

    /// <summary>The last <paramref name="maxRows"/> rows of the machine's FDC command log.</summary>
    public ImmutableArray<ReplayFdcRow> FloppyCommands(int maxRows = 120)
    {
        if (maxRows <= 0)
        {
            return ImmutableArray<ReplayFdcRow>.Empty;
        }

        ValueLog log = _machine.Engine.Log(Channels.FloppyCommand);
        int start = Math.Max(0, log.Count - maxRows);
        var rows = ImmutableArray.CreateBuilder<ReplayFdcRow>(log.Count - start);
        for (int index = start; index < log.Count; index++)
        {
            Record record = log[index];
            rows.Add(new ReplayFdcRow(record.Instant, record.Value, record.Seq));
        }

        return rows.ToImmutable();
    }

    void InstallObservers()
    {
        if (_observersInstalled)
        {
            return;
        }

        _observersInstalled = true;

        Action<long, ushort, uint>? chain = _callObserver;
        if (_options.TraceFromFrame >= 0)
        {
            Action<long, ushort, uint>? inner = chain;
            chain = (clock, opcode, pc) =>
            {
                inner?.Invoke(clock, opcode, pc);
                if (_frame >= _options.TraceFromFrame && _frame <= _options.TraceToFrame && TraceObserver is { } sink)
                {
                    _traceLines++;
                    sink(_frame, clock, pc, opcode);
                }
            };
        }

        _instructionChain = chain;
        _machine.Cpu.Emulator.Observer = (clock, opcode, pc) =>
        {
            InstructionObserver?.Invoke(clock, opcode, pc);
            _instructionChain?.Invoke(clock, opcode, pc);
        };
#if DEBUG
        _machine.Cpu.Emulator.CycleObserver = _cycleObserver;
#endif
    }

    void ObserveCall(long clock, ushort opcode, uint pc)
    {
        _ring.Enqueue(new ReplayRingEntry(clock, pc, opcode));
        while (_ring.Count > _options.RingDepth)
        {
            _ring.Dequeue();
        }

        if (_callHits >= _options.CallMax || pc < _options.CallLo || pc > _options.CallHi)
        {
            return;
        }

        _callHits++;
        (int line, long lineStart, long lineTicks) = _machine.SystemControlUnit.LineGeometryAt(clock);
        byte[]? ram = _options.RamAtHits.Contains(_callHits) ? DumpRam() : null;

        CallHitRecorded?.Invoke(new ReplayCallHit(
            Hit: _callHits,
            Pc: pc,
            Clock: clock,
            Opcode: opcode,
            Ring: _ring.Count,
            Line: line,
            Cycle: (clock - lineStart) / 4,
            LineTicks: lineTicks,
            TimerBExpiries: _machine.Timers.TimerBExpiries,
            DeCounts: _machine.Timers.DeCounts,
            DeRecords: _machine.SystemControlUnit.DeRecords,
            Entries: _ring.ToImmutableArray(),
            RamDump: ram));
    }

    /// <summary>The P6 PPM's bytes: the tube's 0RGB words through the 3-bit cube, x255/7 a channel.</summary>
    static byte[] EncodePpm(FramePicture picture)
    {
        ReadOnlySpan<ushort> pixels = picture.Pixels.AsSpan();
        byte[] header = System.Text.Encoding.ASCII.GetBytes(
            $"P6\n{picture.Columns.ToString(CultureInfo.InvariantCulture)} {picture.Rows.ToString(CultureInfo.InvariantCulture)}\n255\n");
        var ppm = new byte[header.Length + pixels.Length * 3];
        header.CopyTo(ppm, 0);
        int at = header.Length;
        foreach (ushort word in pixels)
        {
            ppm[at++] = (byte)(((word >> 8) & 7) * 255 / 7);
            ppm[at++] = (byte)(((word >> 4) & 7) * 255 / 7);
            ppm[at++] = (byte)(((word & 7) * 255) / 7);
        }

        return ppm;
    }

    /// <summary>Detach the observers; the machine itself is not reset and the probe cannot run again.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _machine.Cpu.Emulator.Observer = null;
#if DEBUG
        _machine.Cpu.Emulator.CycleObserver = null;
#endif
    }
}
