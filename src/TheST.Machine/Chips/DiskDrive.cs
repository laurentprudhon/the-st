namespace TheST.Machine.Chips;

/// <summary>
/// What the drive is doing, for the view (<c>design/disk-drive-model.md</c> §3). <c>Seek</c>,
/// <c>Write</c> and <c>Format</c> are the drive's own — a step, a write gate, a whole-track write.
/// <c>Read</c> is nobody's here: <c>RD</c> is a passive output, so the drive cannot see a read; the
/// controller (#124/#125) is what knows, and until it says, an idle spindle reads <c>Idle</c>.
/// </summary>
public enum DriveActivity
{
    Idle,
    Seek,
    Read,
    Write,
    Format
}

/// <summary>
/// The FDC's Write Sector window (§5.1): the byte range the write gate covers and the ticks it covers
/// them at. <see cref="Start"/> is the gap-2 preamble and <see cref="End"/> one past the last byte the
/// gate swept; on a 6 250-byte track that is the sector's own 531 bytes (gap 2 to the first gap-3 byte)
/// and <c>EndTick − StartTick</c> is 543 744 ticks (16.992 ms). <b>The span is the head's, the clock is
/// the part's</b>: the same 543 744 ticks cover <c>ceil(531 × Length / 6 250)</c> bytes of a longer track
/// — 534 at 6 283 — so <see cref="Length"/> is that range while the content written into it stays the
/// part's 531. Ruled 2026-11-28, #129 (§5.1 step 2).
/// </summary>
public readonly record struct WriteWindow(
    int Start,
    int End,
    int Sector,
    long StartTick,
    long EndTick,
    bool Deleted)
{
    public int Length => End - Start;
}

/// <summary>
/// The drive's state at one instant, immutable (§3). The host samples it at a frame boundary and
/// scales the units itself: ticks, bytes, turns, rpm.
///
/// <para>
/// <see cref="BytePosition"/> is the <b>drive's</b> arithmetic —
/// <c>(Tick − LastIndexTick) × TrackLength / RevolutionTicks</c> — and it is what the controller's byte
/// clock must agree with at the same tick (§9's seam row). It is not stored per byte and costs no wake.
/// </para>
/// </summary>
public readonly record struct DriveSnapshot(
    long Tick,
    bool Present,
    bool WriteProtected,
    bool MotorOn,
    bool Ready,
    int Track,
    int Side,
    bool HeadLoaded,
    double AngleTurns,
    int Rpm,
    bool WriteGate,
    bool EraseGate,
    DriveActivity Activity,
    int BytePosition,
    int TrackLength,
    int SectorUnderHead,
    long LastIndexTick,
    long LastStepTick,
    ulong MediaVersion,
    DriveActivity LastActivity = DriveActivity.Idle,
    long LastActivityTick = long.MinValue);

/// <summary>Everything a host needs for one frame: the sample, the track under the head, and the media (§3).</summary>
public readonly record struct DriveView(
    DriveSnapshot Snapshot,
    TrackMap? CurrentTrack,
    MediaDescriptor Media);

/// <summary>
/// The drive and its media — the spindle, the carriage, the heads, the write gate and the bytes
/// (<c>design/disk-drive-model.md</c> §2.1, §4, §5; <c>research/floppy-drive-mechanics.md</c> §4–§6).
///
/// <para>
/// <b>One teachable rule: the mechanism is arithmetic on the index phase.</b> The angle, the byte
/// position and the sector under the head are all computed from <see cref="IndexAt"/> — no per-byte
/// wake, no per-flux pulse. What is state is what a part would hold: the spindle's motor and the
/// instant it started, the carriage's track and its last step, the side, the write gate, the erase
/// coil and the media's version. What is computed is everything that can be: <c>Ready</c>, the index
/// level, <c>TR00</c>, the rpm, the byte position, the erase gate's own span.
/// </para>
///
/// <para>
/// <b>Two states, not one.</b> With no media at all — <i>NoDisk</i> — the spindle does not rotate and
/// there is <b>no index</b> (<see cref="TrackLength"/> 0, <see cref="RevolutionTicks"/> 0,
/// <see cref="IndexAt"/> −1): the FDC's four-revolution search cannot count, the command never
/// completes, and TOS's own timeout ends the poll. That is the owner's ruling of 2026-11-28
/// (<c>design/disk-path.md</c> §5's correction; TEAC §12.2(1)), and synthesising an index here would
/// break it. With a blank media — <i>DiskWithoutImage</i> — the disk spins, the index runs and the
/// tracks are blank, so the FDC's search times out with record-not-found.
/// </para>
///
/// <para>
/// <b>Model choices, recorded rather than hidden.</b> <c>TR00</c> is the carriage's position with no
/// 2.8 ms sensor lag, because <see cref="IDiskDrive.Track0"/> is a level with no instant to hang the
/// lag on — the FDC's own settle deadline (18 ms) is longer, so nothing can observe it. The spindle's
/// spin-up is a <b>linear ramp</b> to 300 rpm over 480 ms: the specs give the endpoints, not the
/// curve (A7). The index pulse is 1.5 ms (the TEAC's minimum width); the controller only samples its
/// level. The index is not gated on drive select: the model keeps the spindle alive so that the one
/// reader — the controller — sees a phase it can time commands by. And a step always moves the
/// carriage: the mechanism's 3 ms same-direction minimum and 4 ms after a reversal are the
/// controller's step rate to keep (TEAC §8.3.4), and whether a 2 ms rate misses a step is a real-drive
/// measurement — A8, not a rule this model invents.
/// </para>
/// </summary>
public sealed partial class DiskDrive : IDiskDrive, IDriveView
{
    /// <summary>Rated speed within 480 ms of <c>MOTOR ON</c> (TEAC §8.3.2).</summary>
    public const long SpinToSpeedTicks = 15_360_000;

    /// <summary><c>READY</c> at 505 ms: motor at speed, an index seen, the seek settled (TEAC §8.3.13).</summary>
    public const long ReadyTicks = 16_160_000;

    /// <summary>The index pulse: 1.5–5 ms wide, leading edge the reference (TEAC §8.3.9); the minimum.</summary>
    public const long IndexPulseTicks = 48_000;

    /// <summary>Read after a side change, write after 100 µs (TEAC §8.3.7).</summary>
    public const long SideChangeTicks = 3_200;

    /// <summary>Settling: 15 ms or less (TEAC §3), the seek-complete deadline.</summary>
    public const long SettleTicks = 480_000;

    /// <summary><c>WRITE GATE</c> cannot be asserted until 18 ms after the last step (TEAC §8.3.5(3)).</summary>
    public const long WriteGateAfterStepTicks = 576_000;

    /// <summary>The tunnel erase coil's turn-on, 500 µs after the write starts (A10).</summary>
    public const long EraseOnTicks = 16_000;

    /// <summary>And its turn-off, 1 ms after the write ends (A10).</summary>
    public const long EraseOffTicks = 32_000;

    DiskMedia? _media;

    // ---- the inputs, as the levels the drive last saw ------------------------------------------
    bool _motor;
    bool _select;
    bool _side;
    bool _density;
    bool _outwards = true;
    bool _writeGate;
    bool _writeData;

    // ---- the mechanism ------------------------------------------------------------------------
    long _motorOnTick = long.MinValue;
    long _lastStepTick = long.MinValue;
    long _lastSideTick = long.MinValue;
    long _settlingUntil = long.MinValue;
    int _track;
    int _stepPhase;
    long _eraseOnTick = long.MinValue;
    long _eraseOffTick = long.MinValue;
    DriveActivity _activity;
    long _activityUntil = long.MinValue;

    /// <summary>
    /// The last action the drive or the controller began, and the tick it began at — the readout's latch
    /// (#319). <see cref="_activity"/> is the instantaneous word and stays that; this one is held until the
    /// next action or one revolution, whichever comes first, and is never read by the mechanism.
    /// </summary>
    DriveActivity _lastActivity = DriveActivity.Idle;
    long _lastActivityTick = long.MinValue;

    /// <summary>How many fuzzy bytes the read path has answered — the mixers' own ordinal (§7).</summary>
    ulong _maskedReads;

    public DiskDrive(DriveProfile profile, DiskMedia? media = null)
    {
        Profile = profile;
        _media = media;
    }

    public DriveProfile Profile { get; }

    /// <summary>The mounted media, or null for <i>NoDisk</i>.</summary>
    public DiskMedia? Media => _media;

    // =========================================================================================
    // The levels (the design's public fields, as properties — IDiskDrive already owns `Side`,
    // `Index` and `WriteGate` as methods, so the fields carry the distinct names below).
    // =========================================================================================

    /// <summary>
    /// <c>MO</c> <i>and</i> this drive's <c>DS</c>: the <b>spindle's</b> own level, which is what the drive's
    /// lamp, its rotor and the drive sound are. The chip's pin reaches both connectors (U301 pin 20 →
    /// `J303` and `J306`), so the line is one; a drive that the board has not selected turns nothing and its
    /// lamp is dark, whatever the pin says. The pin's own latch is <see cref="_motor"/> and stays the
    /// controller's: `Fdc.Status`'s <c>MOTORON</c> bit is <i>that</i>, and it is what the guest polls
    /// (EmuTOS's `flopvbl` keeps `motor_on = status & FDC_MOTORON` and picks its timeout with it).
    ///
    /// <para>
    /// A2's rule — an interrupted or finished <c>h = 0</c> command dates the pin — is unaffected by this
    /// predicate; the predicate is what makes EmuTOS's five-second deselect visible, `sel -1` reading
    /// `motor 0` even on a machine whose pin is still high (#305's ruling, `design/disk-drive-model.md`'s
    /// motor section).
    /// </para>
    /// </summary>
    public bool MotorOn => _motor && _select;

    public bool DriveSelect => _select;

    public bool SideSelected => _side;

    public bool DirectionOutwards => _outwards;

    public bool WriteGateLevel => _writeGate;

    public bool WriteDataLevel => _writeData;

    public bool DensityDouble => _density;

    // =========================================================================================
    // The outputs and the mechanism's state.
    // =========================================================================================

    /// <summary>A cartridge is in the drive — the one thing <i>NoDisk</i> is not.</summary>
    public bool Present => _media is not null;

    /// <summary>No load solenoid: the head is loaded whenever a disk is in (TEAC §3).</summary>
    public bool HeadLoaded => Present;

    /// <summary><c>TR00</c>: the carriage is at track 0. A level, so the 2.8 ms sensor lag is not modelled.</summary>
    public bool Track0 => _track == 0;

    /// <summary>
    /// <c>WPRT</c>: the tab. False when there is no disk — the *tab* is absent — while the pin itself
    /// reads high, which the FDC's Type I status carries (that level is EmuTOS's media-change line, #266).
    /// </summary>
    public bool WriteProtected => _media is { WriteProtected: true };

    /// <summary>The reachable position: the profile's 81, raised to the media's 83 when it declares it (§2.4).</summary>
    public int MaxTrack
    {
        get
        {
            var media = _media;
            return media is { BeyondDocumentedDrive: true } ? Math.Max(Profile.MaxTrack, media.MaxTrack) : Profile.MaxTrack;
        }
    }

    public int Track => _track;

    /// <summary>The stepper's 2-steps-per-track phase: visual only (TEAC §3; §5.2).</summary>
    public int StepPhase => _stepPhase;

    public long LastStepTick => _lastStepTick;

    public long SettlingUntil => _settlingUntil;

    public long MotorOnTick => _motorOnTick;

    /// <summary>The media's version — bumped on every write and on insert; 0 with no disk.</summary>
    public ulong MediaVersion => _media?.Version ?? 0;

    /// <summary>How many step pulses the mechanism actually moved on.</summary>
    public long Steps { get; private set; }

    /// <summary>How many writes the drive refused — protected, not ready, or outside its capability.</summary>
    public long RefusedWrites { get; private set; }

    // =========================================================================================
    // The seam's inputs.
    // =========================================================================================

    public void Motor(long tick, bool on)
    {
        if (on == _motor)
        {
            return;
        }

        _motor = on;
        if (on)
        {
            _motorOnTick = tick;
        }
    }

    public void Select(long tick, bool selected)
    {
        _ = tick;
        _select = selected;
    }

    /// <summary><c>DS0</c>/<c>DS1</c> arrive as <see cref="Select"/>; the FDC's interface names the side's method.</summary>
    public void Side(long tick, bool side) => SetSide(side, tick);

    public void Density(long tick, bool doubleDensity)
    {
        _ = tick;
        _density = doubleDensity;
    }

    public void Direction(long tick, bool outwards)
    {
        _ = tick;
        _outwards = outwards;
    }

    /// <summary>
    /// One <c>STEP</c> pulse: the carriage moves one track. The drive ignores a step while it is
    /// writing over a writable disk, a step-out at <c>TR00</c>, and a step-in from <see cref="MaxTrack"/>
    /// (TEAC §8.3.4(4)) — the mechanical stop, not a software limit.
    /// </summary>
    public void Step(long tick)
    {
        if (_writeGate && !WriteProtected)
        {
            return;
        }

        if (_outwards ? _track == 0 : _track >= MaxTrack)
        {
            return;
        }

        _track += _outwards ? -1 : 1;
        _stepPhase++;
        _lastStepTick = tick;
        _settlingUntil = tick + SettleTicks;
        Steps++;
        SetActivity(DriveActivity.Seek, tick, _settlingUntil);
    }

    public void WriteGate(long tick, bool on)
    {
        _ = tick;
        _writeGate = on;
    }

    public void WriteData(long tick, bool level)
    {
        _ = tick;
        _writeData = level;
    }

    /// <summary>The side select, with the 100 µs the write path must respect after it (TEAC §8.3.7).
    /// Re-selecting the level already on the line is not a side change: the timestamp moves only on an edge.</summary>
    public void SetSide(bool side, long now)
    {
        if (_side == side)
        {
            return;
        }

        _side = side;
        _lastSideTick = now;
    }

    // =========================================================================================
    // The outputs the byte clock needs.
    // =========================================================================================

    /// <summary>The bytes under the head in one revolution; 0 with no disk (§5's correction).</summary>
    public int TrackLength => _media is null ? 0 : CurrentTrack()?.Length ?? _media.Length;

    /// <summary>Ticks a revolution; 0 when nothing rotates — <i>NoDisk</i> has no index at all.</summary>
    public long RevolutionTicks => _media is null ? 0 : DiskLayout.RevolutionTicks;

    /// <summary>
    /// The instant of the last index pulse at or before <paramref name="tick"/>, or −1. The first
    /// index is at <c>MOTOR ON + 480 ms</c> (the rotor reaches rated speed and the sensor sees its
    /// mark); every revolution after it is arithmetic.
    /// </summary>
    public long IndexAt(long tick)
    {
        if (_media is null || !_motor || _motorOnTick == long.MinValue)
        {
            return -1;
        }

        long first = _motorOnTick + SpinToSpeedTicks;
        if (tick < first)
        {
            return -1;
        }

        return first + (tick - first) / DiskLayout.RevolutionTicks * DiskLayout.RevolutionTicks;
    }

    /// <summary>The <c>IP</c> level: high for the pulse's width after each leading edge.</summary>
    public bool Index(long tick)
    {
        long index = IndexAt(tick);
        return index >= 0 && tick - index < IndexPulseTicks;
    }

    /// <summary>
    /// <c>READY</c> as the drive computes it, not as software sets it: a disk in, the motor on past
    /// 505 ms, the seek settled and an index seen (§2.1).
    /// </summary>
    public bool Ready(long now) =>
        _media is not null
        && _motor
        && _motorOnTick != long.MinValue
        && now >= _motorOnTick + ReadyTicks
        && now >= _settlingUntil
        && IndexAt(now) >= 0;

    /// <summary>The byte under the head at this instant: the drive's own arithmetic, 64-bit (§4).</summary>
    public int BytePosition(long now)
    {
        long index = IndexAt(now);
        int length = TrackLength;
        if (index < 0 || length <= 0)
        {
            return 0;
        }

        long position = (now - index) * length / DiskLayout.RevolutionTicks;
        return (int)(position % length);
    }

    /// <summary>Round per minute: 0 when stopped, a linear ramp to 300 over 480 ms (A7).</summary>
    public int Rpm(long now)
    {
        if (_media is null || !_motor || _motorOnTick == long.MinValue)
        {
            return 0;
        }

        long elapsed = now - _motorOnTick;
        if (elapsed >= SpinToSpeedTicks)
        {
            return 300;
        }

        return elapsed <= 0 ? 0 : (int)(elapsed * 300 / SpinToSpeedTicks);
    }

    /// <summary>
    /// <c>RD</c>: the byte at a circular offset from the index — 0 with no disk or on a blank track.
    /// The controller walks the stream through this one call; no flux is synthesised (§4).
    ///
    /// <para>
    /// <b>The mask's value comes from the drive, not the media</b> (§7, ruled 2026-11-29 on #67). A
    /// preserved track's mask says which bits are stable; the unstable ones answer a value the drive
    /// derives from its own state — the masked read's ordinal, the media's version and the byte's
    /// offset — so five reads of a fuzzy byte give five values, two runs of the same schedule give
    /// the same stream, and neither a wall clock nor an unseeded <see cref="Random"/> enters the read
    /// path that G1/G2 rest on.
    /// </para>
    /// </summary>
    public byte TrackByte(int offset)
    {
        var map = CurrentTrack();
        if (_media is null || map is null || map.Length <= 0 || map.Bytes.IsDefaultOrEmpty)
        {
            return DiskLayout.Zero;
        }

        int position = ((offset % map.Length) + map.Length) % map.Length;
        byte value = map.Bytes[position];
        if (map.Mask is { Length: > 0 } mask && position < mask.Length)
        {
            byte stable = mask[position];
            if (stable != 0xFF)
            {
                _maskedReads++;
                value = (byte)((value & stable) | (FuzzyValue(_maskedReads, _media.Version, position) & ~stable));
            }
        }

        return value;
    }

    public int SectorReadTicks(int dataMark)
    {
        var map = CurrentTrack();
        if (map is null)
        {
            return 0;
        }

        foreach (var block in map.Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Start == dataMark)
            {
                return block.ReadTicks;
            }
        }

        return 0;
    }

    public ushort[]? SectorTiming(int dataMark)
    {
        var map = CurrentTrack();
        if (map is null)
        {
            return null;
        }

        foreach (var block in map.Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Start == dataMark)
            {
                return block.Timing is { Length: > 0 } timing ? timing.ToArray() : null;
            }
        }

        return null;
    }

    /// <summary>The quality flags on the block containing this track offset, or None outside any block.</summary>
    public BlockFlags FlagsAt(int offset)
    {
        var map = CurrentTrack();
        if (map is null || map.Length <= 0)
        {
            return BlockFlags.None;
        }

        int position = ((offset % map.Length) + map.Length) % map.Length;
        foreach (var block in map.Blocks)
        {
            if (position >= block.Start && position < block.Start + block.Length)
            {
                return block.Flags;
            }
        }

        return BlockFlags.None;
    }

    /// <summary>
    /// The unstable bits' value: a hash of exactly the three things §7 names, so the answer is a
    /// function of machine state and of nothing else. SplitMix64's finaliser, because a byte of a
    /// weak XOR would repeat visibly on a track whose offsets differ by a byte.
    /// </summary>
    static byte FuzzyValue(ulong ordinal, ulong version, int offset)
    {
        unchecked
        {
            ulong x = (ordinal * 0x9E3779B97F4A7C15UL)
                      ^ (version * 0xC2B2AE3D27D4EB4FUL)
                      ^ ((ulong)(uint)offset * 0x165667B19E3779F9UL);
            x ^= x >> 33;
            x *= 0xFF51AFD7ED558CCDUL;
            x ^= x >> 33;
            x *= 0xC4CEB9FE1A85EC53UL;
            x ^= x >> 33;
            return (byte)x;
        }
    }

    public DriveActivity Activity(long now)
    {
        if (_activityUntil != long.MinValue && now < _activityUntil)
        {
            return _activity;
        }

        return _settlingUntil != long.MinValue && now < _settlingUntil ? DriveActivity.Seek : DriveActivity.Idle;
    }

    /// <summary>The track under the head — null when the media has no map there (blank or sparse).</summary>
    public TrackMap? CurrentTrack() => _media?.GetTrack(_track, _side ? 1 : 0);

    // =========================================================================================
    // The media's lifecycle and the write path.
    // =========================================================================================

    /// <summary>
    /// Mount a disk: the head goes to track 0 (the ST recalibrates on insertion), the version bumps,
    /// and the view's track cache is invalidated by it (§5.3).
    /// </summary>
    public void Insert(DiskMedia media, long now)
    {
        _ = now;
        _media = media;
        _track = 0;
        _stepPhase = 0;
        _lastStepTick = long.MinValue;
        _settlingUntil = long.MinValue;
        _eraseOnTick = long.MinValue;
        _eraseOffTick = long.MinValue;
        _lastActivity = DriveActivity.Idle;
        _lastActivityTick = long.MinValue;
        media.BumpVersion();
    }

    public void Eject(long now)
    {
        _ = now;
        _media = null;
        _eraseOnTick = long.MinValue;
        _eraseOffTick = long.MinValue;
        _lastActivity = DriveActivity.Idle;
        _lastActivityTick = long.MinValue;
    }

    /// <summary>The write gate's own preconditions (§5.1 step 1), exposed for #124's command.</summary>
    public bool CanWriteAt(long now) =>
        Present
        && !WriteProtected
        && Ready(now)
        && (_lastStepTick == long.MinValue || now >= _lastStepTick + WriteGateAfterStepTicks)
        && (_lastSideTick == long.MinValue || now >= _lastSideTick + SideChangeTicks);

    /// <summary>The profile's write capability for a command's own feature set (§2.3), as the controller asks it.</summary>
    public bool CanWrite(WriteScope scope, MediaFeature features) => Profile.CanWrite(scope, features);

    /// <summary>
    /// The Write Sector window for a sector of the track under the head, with the ticks the write gate
    /// would cover. The opening tick is the instant the head reaches the window's first byte — the track's
    /// own cadence, through <see cref="NextInstantOf"/> — so a controller that passes the gate's instant
    /// (16 bytes before its first data byte) gets exactly that instant back (#129).
    ///
    /// <para>
    /// <b>The span is the head's and the clock is the part's</b> (§5.1 step 2, ruled 2026-11-28 on #129).
    /// The gate is a <i>time</i> window: the part lays its content down at its own 32 µs clock, so it is
    /// <c>531 × 1 024 = 543 744 ticks</c> on any track. What those ticks cover is the track's — 531 bytes
    /// on the ST's 6 250, and <c>ceil(531 × Length / 6 250) = 534</c> on a 6 283-byte track, where the
    /// head is at 1 018.6 ticks a byte and the gate's last three cells hold the tail of the write current
    /// rather than the bytes that were there. The extra cells are the media's splice, not content: the
    /// controller still supplies 531 bytes and <see cref="WriteSector"/> hands them to
    /// <see cref="DiskMedia.Replace"/> with the covered range.
    /// </para>
    /// </summary>
    public WriteWindow? WindowOf(int sector, long now)
    {
        var map = CurrentTrack();
        if (map?.WindowOf(sector) is not { } range)
        {
            return null;
        }

        long start = NextInstantOf(range.Start, now);
        int bytes = range.End - range.Start;
        int covered = DiskLayout.CoveredBytes(bytes, TrackLength);
        return new WriteWindow(range.Start, range.Start + covered, sector, start, start + (long)bytes * DiskLayout.ByteTicks, range.Deleted);
    }

    /// <summary>
    /// A sector write, in memory (§5.1): the capability, <c>WPRT</c>, <c>READY</c>, the 18 ms after the
    /// last step and the 100 µs after a side change are checked first; then the byte range is replaced
    /// in place, the window's splice bytes are marked, the erase coil is timed and the media's version
    /// bumps. The file is #123's — this is the half that has no host in it.
    ///
    /// <para>
    /// The design's signature returns nothing because the controller reports the refusal in its status;
    /// until #124's write commands exist the boolean is the only place it can be observed, so it is
    /// returned as well as counted.
    /// </para>
    /// </summary>
    public bool WriteSector(long now, WriteWindow window, ReadOnlySpan<byte> bytes)
    {
        var features = window.Deleted ? MediaFeature.DeletedDam : MediaFeature.None;
        if (!CanWriteAt(now) || !Profile.CanWrite(WriteScope.Standard, features) || bytes.Length > window.Length)
        {
            RefusedWrites++;
            return false;
        }

        var map = CurrentTrack();
        if (map is null)
        {
            RefusedWrites++;
            return false;
        }

        _media!.Replace(_track, _side ? 1 : 0, window.Start, bytes, window.Length);
        _eraseOnTick = window.StartTick + EraseOnTicks;
        _eraseOffTick = window.EndTick + EraseOffTicks;
        SetActivity(DriveActivity.Write, now, _eraseOffTick);
        return true;
    }

    /// <summary>
    /// A raw track write, in memory (§5.2): the whole circle from index to index. The stream is
    /// <b>normalised to 6 250 bytes</b> — the ST's write clock lays down 6 250 a revolution — so a
    /// longer source track is truncated at the index and the splice sits at the index. The copy that
    /// becomes a new file is #123's.
    /// </summary>
    public bool WriteTrack(long now, ReadOnlySpan<byte> bytes, MediaFeature features = MediaFeature.None)
    {
        if (!CanWriteAt(now) || !Profile.CanWrite(WriteScope.Raw, features) || bytes.Length == 0)
        {
            RefusedWrites++;
            return false;
        }

        long index = IndexAt(now);
        long start = index >= 0 ? index + DiskLayout.RevolutionTicks : now;
        _media!.ReplaceTrack(_track, _side ? 1 : 0, bytes);
        _eraseOnTick = start + EraseOnTicks;
        _eraseOffTick = start + DiskLayout.RevolutionTicks + EraseOffTicks;
        SetActivity(DriveActivity.Format, now, _eraseOffTick);
        return true;
    }

    // =========================================================================================
    // The view.
    // =========================================================================================

    public DriveSnapshot Snapshot(long now)
    {
        var map = CurrentTrack();
        int length = TrackLength;
        long index = IndexAt(now);
        int position = BytePosition(now);
        bool erase = _eraseOnTick != long.MinValue && now >= _eraseOnTick && now < _eraseOffTick;
        return new DriveSnapshot(
            Tick: now,
            Present: Present,
            WriteProtected: WriteProtected,
            MotorOn: MotorOn,
            Ready: Ready(now),
            Track: _track,
            Side: _side ? 1 : 0,
            HeadLoaded: HeadLoaded,
            AngleTurns: index < 0 || length <= 0 ? 0 : (double)(now - index) / DiskLayout.RevolutionTicks,
            Rpm: Rpm(now),
            WriteGate: _writeGate,
            EraseGate: erase,
            Activity: Activity(now),
            BytePosition: position,
            TrackLength: length,
            SectorUnderHead: map?.SectorUnderHead(position) ?? 0,
            LastIndexTick: index,
            LastStepTick: _lastStepTick,
            MediaVersion: MediaVersion,
            LastActivity: _lastActivity,
            LastActivityTick: _lastActivityTick);
    }

    public DriveView View(long now) => new(Snapshot(now), CurrentTrack(), _media?.Descriptor ?? default);

    // =========================================================================================
    // The arithmetic the snapshot and the window share.
    // =========================================================================================

    /// <summary>
    /// The instant the head next reaches a byte offset, counting the revolution it is at or after:
    /// <c>index + offset × RevolutionTicks / TrackLength</c> — the track's own cadence, the inverse of
    /// <see cref="BytePosition"/> (`design/disk-drive-model.md` §4). The multiply comes first and the
    /// product stays in 64 bits: 6 283 × 6 400 000 overflows <c>int</c>.
    ///
    /// <para>
    /// On the ST's own 6 250-byte track this is exactly <c>index + offset × 1 024</c> — 6 250 × 1 024 =
    /// 6 400 000 — so no caller on a nominal track moves. On a 6 283-byte track a byte is 1 018.6 ticks,
    /// and a Write Sector's gate (<see cref="WindowOf"/>) opens where the head reaches gap 2 rather than
    /// the 7 164 ticks later the flat 1 024 put it (#129).
    /// </para>
    ///
    /// <para>
    /// <b>The advancing form, and the direction is the caller's.</b> A byte the head has already passed
    /// is answered a whole revolution on, so this is "the next instant at or after
    /// <paramref name="now"/>". A caller that already knows the instant of the byte it wants (the
    /// controller's gate, 16 bytes before its first data byte, computed at this same cadence) passes that
    /// instant as <paramref name="now"/> and gets it back untouched: on that instant <see cref="IndexAt"/>
    /// is the revolution the byte belongs to and the arithmetic reproduces it. Deliberately not a
    /// "nearest" or "at or before" form — #128's first version of the controller's helper advanced past a
    /// gate behind the head and pushed eight write rows a revolution late.
    /// </para>
    /// </summary>
    public long NextInstantOf(int offset, long now)
    {
        long index = IndexAt(now);
        int length = TrackLength;
        long revolution = RevolutionTicks;
        if (index < 0 || length <= 0 || revolution <= 0)
        {
            return now;
        }

        long instant = index + (long)offset * revolution / length;
        while (instant < now)
        {
            instant += revolution;
        }

        return instant;
    }

    /// <summary>
    /// Set the instantaneous activity and its end (the drive's own, for a settle / erase window). The
    /// last-action latch is updated with the same call — the action's start tick is <paramref name="now"/>.
    /// </summary>
    void SetActivity(DriveActivity activity, long now, long until)
    {
        _activity = activity;
        _activityUntil = until;
        if (activity != DriveActivity.Idle)
        {
            _lastActivity = activity;
            _lastActivityTick = now;
        }
    }

    /// <summary>
    /// The controller's own Read Sector mark (#319): <c>RD</c> is a passive output the drive cannot see,
    /// so the drive's sample is told when a read transfer opens. A default on <see cref="IDiskDrive"/> lets
    /// a seam double ignore it; the latch records the read at its start like every other action.
    /// </summary>
    public void Reading(long now, long until) => SetActivity(DriveActivity.Read, now, until);
}
