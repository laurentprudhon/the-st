namespace TheST.Machine.Chips;

/// <summary>
/// The disk chip — the WD1772 (U301), its four registers and its commands (#121).
///
/// <para>
/// <b>One teachable rule: a byte's instant is the track's, not a constant.</b> The drive turns once
/// every <see cref="RevolutionTicks"/> and the head sees that track's bytes spread over the
/// revolution, so a byte's instant is <c>index + offset × RevolutionTicks / TrackLength</c>
/// (<see cref="ByteInstant"/>) and the byte under the head is the inverse of it
/// (<see cref="BytePositionAt"/>). On the ST's own 6 250-byte track the two are exactly 32 µs a byte
/// (<see cref="ByteTicks"/> = 1 024 ticks) because 6 250 × 1 024 = 6 400 000; on a preserved
/// 6 283-byte track they are 1 018.6 ticks a byte (`design/disk-path.md` §3's correction of
/// 2026-11-28, #128). Everything the read path does to a track is arithmetic on that cadence — the
/// ID search walks the stream, a sector's first data byte has an instant, a byte k has the instant
/// <c>dataStart + k</c> byte times, and the 24 µs completion sits on the byte after the last CRC
/// byte. Only three things are resumable deadlines, and none of them is a byte: the command's own
/// completion, the six-revolution motor wait and the nine-revolution motor drop.
/// `design/disk-path.md` §3's "the sector period is the only resumable deadline; byte cadence and
/// command duration are arithmetic" is that rule, and it is why a 512-byte sector costs a handful of
/// wakes and not 512.
/// </para>
///
/// <para>
/// <b>Two clocks, and the write path keeps the other one.</b> The cadence above is the <i>media's</i>:
/// the track's own byte count over the revolution. The part's <i>write</i> clock is its own 32 µs
/// oscillator — <c>RevolutionTicks / ByteTicks</c> = 6 250 bytes laid down a revolution, a 531-byte
/// Write Sector window of 543 744 ticks — and it does <b>not</b> follow the track's cadence: on a
/// 6 283-byte track those 531 part-bytes cover 531 × 1 024 ticks of the track's time, which is 534
/// track bytes. That mismatch is `design/disk-drive-model.md` §2.2's <i>local mixed rate</i>, which
/// the block's own <c>ByteTicks</c> carries and #122 defers; changing the write's spans to the
/// track's cadence here would silently break the normalisation #124 proved.
/// </para>
///
/// <para>
/// <b>The status is computed, never latched as flags.</b> BUSY, DRQ, LOST, INDEX, TR00 and WPRT are
/// read off the command's phase, the transfer position and the drive's own levels at the instant of
/// the read, so a poll loop that asks twice inside 16 µs gets the old answer by construction (the
/// register re-access rule) rather than by a second copy of the state. What <i>is</i> held is the
/// datasheet's result nibble — Record Not Found, Seek Error, CRC Error, Record Type — because that is
/// what the part latches at a command's end and what the next command clears.
/// </para>
///
/// <para>
/// <b>Power-on: a model choice, not a hardware fact.</b> The part has no reset pin, so what its
/// status register holds after power-on is unmeasured (`design/emulator-limitations.md` §10, D6).
/// This model holds nothing: the register is computed from the drive's levels, so an unselected
/// machine answers $00 and a selected drive parked at track 0 answers $04 (TR00) with no command
/// ever written. That is "the status is computed" taken back to the first instant; a board
/// measurement can replace the choice without touching a flag, because there is no flag. The
/// skeleton's stub answers $0000 and that is the *stub's* answer, not this one.
/// </para>
///
/// <para>
/// <b>The write path is the read path inverted.</b> `Write Sector` (`$A0`/`$B0`) and `Write Track`
/// (`$F0`, the `$F0–$FF` block) were #124's and are here: the same ID search, the same byte clock,
/// and the data register now <i>takes</i> the bytes — a byte the software is late with is written
/// as zero and counted in <see cref="LostBytes"/>, exactly as a late read loses its byte. The part
/// supplies what it owns: the 12 × `$00` preamble, the `A1 A1 A1`, the mark (`$FB`, or `$F8` when
/// `a0`), the two CRC bytes and the first gap-3 byte. The drive is handed the whole 531-byte window
/// in <b>one</b> bulk call at the command's end (`design/disk-drive-model.md` §4), so a sector
/// write is a handful of wakes and not 512.
/// </para>
///
/// <para>
/// <b>What this ticket does not build.</b> `Read Track` and the DMA's burst are #127's and #125's;
/// that opcode is answered with the Type I image and counted, not silently treated as a read. `FDINT` is the GSTMCU's own output
/// (U400 pin 16, `design/walking-skeleton.md` §1) and `RDY` is the DMA FIFO's burst request, so this
/// chip drives neither: its `INTRQ` is a pin-level output plus an edge count, and #125 wires it into
/// `FDINT`'s NOR. The drive and the media are #122's — this chip owns the seam
/// (<see cref="IDiskDrive"/>) and the harness owns the double.
/// </para>
/// </summary>
public sealed partial class Floppy : Chip, IFloppyView
{
    /// <summary>One byte at 250 kbit/s: 32 µs on the 32 MHz grid (<c>design/disk-path.md</c> §3).</summary>
    public const long ByteTicks = 1_024;

    /// <summary>A revolution at 300 RPM: 200 ms, 6 250 bytes.</summary>
    public const long RevolutionTicks = 6_400_000;

    /// <summary>The datasheet's search window: a sector not found in four revolutions is RNF.</summary>
    public const int SearchRevolutions = 4;

    /// <summary>The datasheet's 15 ms head settle (Type I <c>v</c>, Type II/III <c>E</c>): 15 ms × 32 MHz.</summary>
    public const long HeadSettleTicks = 15L * 32_000;

    /// <summary>After a register is written the same register answers stale for 16 µs (MFM) / 32 µs (FM).</summary>
    public const long ReaccessMfmTicks = 512;

    public const long ReaccessFmTicks = 1_024;

    /// <summary>The command's end is 24 µs (MFM) after the last CRC byte.</summary>
    public const long CompletionDelayTicks = 768;

    /// <summary>The DAM must be within 43 bytes of the ID field's CRC in double density (30 in single).</summary>
    public const int DataMarkWindowMfm = 43;

    /// <summary>The motor rule: six revolutions before a cold command, nine idle revolutions after it.</summary>
    public const int SpinUpRevolutions = 6;

    public const int MotorOffRevolutions = 9;

    /// <summary>512 bytes, then the sector's two CRC bytes.</summary>
    public const int DataBytes = 512;

    public const int SectorTransferBytes = DataBytes + 2;

    /// <summary>
    /// A Write Sector's own window: the 12 × <c>$00</c> preamble, the three <c>$A1</c>, the mark,
    /// the data, the two CRC bytes and the first gap-3 byte — 531 bytes for a 512-byte sector.
    /// </summary>
    public const int WriteWindowBytes = DataBytes + 19;

    /// <summary>
    /// Read data is valid 690 µs after <c>WG</c> falls at 1 MB (650 µs at 2 MB): TEAC §8.3.10(4)(c),
    /// the drive's write-to-read recovery. The byte model's media is exact the instant the write
    /// lands, so the only thing this can move is which bytes the DPLL may trust — see <see cref="Search"/>.
    /// </summary>
    public const long ReadAfterWriteTicks = 22_080;

    readonly IDiskDrive _drive;

    /// <summary>The register file: command/status, track, sector, data — the datasheet's A1:A0 order.</summary>
    readonly byte[] _register = new byte[4];

    /// <summary>The value the register answered before its most recent write, for the 16 µs rule.</summary>
    readonly byte[] _stale = new byte[4];

    readonly long[] _writtenAt = [long.MinValue, long.MinValue, long.MinValue, long.MinValue];

    // ---- the command in flight --------------------------------------------------------------
    bool _busy;
    bool _typeOneImage = true;          // true = the status register reads a Type I image
    byte _result;                       // the datasheet's result nibble: RNF / seek error / CRC / type
    bool _aborted;
    long _forceInterruptAt = long.MinValue;
    bool _directionOutwards = true;     // the datasheet's step-direction latch (Step memory)

    // ---- the motor ---------------------------------------------------------------------------
    bool _motor;
    long _motorOnTick;
    long _motorOffTick = long.MaxValue;

    /// <summary>
    /// The <c>h</c> bit of the command the chip last took — "do not drop the motor when this ends". It is
    /// kept here because <see cref="ForceInterrupt"/> terminates a command it never saw the encoding of, and
    /// the bit of *that* command is what decides whether the line falls (#306's second link).
    /// </summary>
    bool _commandH;

    // ---- the transfer ------------------------------------------------------------------------
    long _transferStart = long.MinValue;    // the instant of data byte 0 (or of the ID's first byte)
    int _transferReadTicks;                 // STX sector read time for the 512 data bytes, 0 = track cadence
    long[]? _transferSchedule;              // revision-2 per-byte timing schedule: offset ticks from _transferStart
    int _transferDataBytes = DataBytes;     // the sector's payload byte count: 512 nominal, or 128/256/1024 from the ID
    int _transferBytes;                     // 514 for a read, 512 or 6 250 for a write, 0 when idle
    int _transferOffset;                    // the track offset data byte 0 came from
    long _requestEnd = long.MinValue;       // the instant the published DRQ level falls (the field's end)
    int _served = -1;                       // the last byte index handed to software, or taken from it

    // ---- the write --------------------------------------------------------------------------
    readonly byte[] _writeBytes = new byte[DiskLayout.TrackBytes];   // what the software supplies
    readonly byte[] _windowBytes = new byte[WriteWindowBytes];       // what the part lays down
    bool _writing;                                                   // a write transfer is running
    bool _rawTrackWrite;                                             // the write is a Write Track ($F0-$FF)
    int _writeOut;                                                   // Write Track's output byte cursor
    ushort _writeCrc;                                                // its CRC accumulator (F5 resets, F6/F7 add)
    bool _writeEscaping;                                             // the byte after an $F7 is literal
    long _readValidFrom = long.MinValue;                              // WG fell + 690 µs

    // ---- the seam's inputs (the board's, not the chip's) --------------------------------------
    bool _selected;
    bool _density;

    // ---- the coroutine's cursors -------------------------------------------------------------
    long _commandSeq = long.MinValue;
    ushort _pending;
    long _pendingAt;
    bool _pendingReady;

    // ---- the interrupt -----------------------------------------------------------------------
    bool _interrupt;
    long _interrupts;

    // ---- the `/RESET` input (MR, pin 13) ------------------------------------------------------
    readonly ValueLog _resetLog;
    long _resetSeq = long.MinValue;

    // ---- reported, never gated ---------------------------------------------------------------
    public long Commands { get; private set; }

    public long IgnoredCommands { get; private set; }

    public long UnsupportedCommands { get; private set; }

    /// <summary>
    /// <c>m</c> = 1 on a Read Sector (<c>$9x</c>): the loop reads consecutive sectors, advancing its
    /// own Sector Register, until a Force Interrupt or the record-not-found search past the last
    /// sector ends it. The WD1772 has no DMA-count input; U300's sector count only drops blocks.
    /// </summary>
    public long MultipleSectorReads { get; private set; }

    /// <summary>How many 0→1 edges <c>INTRQ</c> has taken: the witness the falsifier asks for.</summary>
    public long Interrupts => _interrupts;

    /// <summary>How many bytes were lost to a late read — the running total, for the test's account.</summary>
    public long LostBytes { get; private set; }

    /// <summary>How many times the ID search spent a whole revolution without a match.</summary>
    public long SearchRevolutionsSpent { get; private set; }

    /// <summary>How many Write Sector commands ran (<c>$A0</c> and <c>$B0</c>).</summary>
    public long WriteSectors { get; private set; }

    /// <summary>How many Write Track commands ran (<c>$F0–$FF</c>).</summary>
    public long WrittenTracks { get; private set; }

    /// <summary>
    /// <c>m</c> = 1 on a Write Sector (<c>$B0</c>): the loop writes consecutive sectors, advancing
    /// its own Sector Register, until a Force Interrupt or the record-not-found search past the
    /// last sector ends it. U300's sector count only drops blocks / sets its error bit.
    /// </summary>
    public long MultipleSectorWrites { get; private set; }

    /// <summary>
    /// <c>p</c> = 1 (precompensation): counted and accepted. It is the drive's write-current timing
    /// and a byte stream has none to precompensate, so it is <b>outside the byte model</b> — only a
    /// flux layer could carry it (A-class, deferred).
    /// </summary>
    public long PrecompensatedWrites { get; private set; }

    /// <summary>Writes the drive refused — the tab, the gate's delays, or a capability (status bit 6).</summary>
    public long RefusedWrites { get; private set; }

    /// <summary>
    /// The instant read data is valid again after the last write — <c>WG</c> false + 690 µs at
    /// 1 MB. <c>long.MinValue</c> before the first write: the sentinel is never subtracted.
    /// </summary>
    public long ReadValidFrom => _readValidFrom;

    /// <summary>How many times the part's <c>MR</c> input has cleared it since power-on (#213).</summary>
    public long Resets { get; private set; }

    public Floppy(Engine engine, int id, IDiskDrive drive, IFdcSignals? signals = null)
        : base(engine, id, "Disk")
    {
        _drive = drive;
        _signals = signals;
        _resetLog = engine.Log(Wires.Reset);
    }

    readonly IFdcSignals? _signals;

    /// <summary>The track register, straight from the chip — the test reads what the head "knows".</summary>
    public int TrackRegister => _register[1];

    public int SectorRegister => _register[2];

    /// <summary>The <c>INTRQ</c> pin (28), high = asserted. Stays until a status read or a new command.</summary>
    public bool InterruptRequest => _interrupt;

    /// <summary>
    /// <c>DRQ</c> (pin 27): a byte is waiting and the previous one has been read. Computed from the
    /// transfer position, so it falls by itself one byte time after a read and never needs a record.
    /// </summary>
    public bool DataRequest(long now) =>
        _transferStart != long.MinValue && _transferBytes > 0
        && now >= _transferStart
        && TransferIndex(now) > _served
        && TransferIndex(now) < _transferBytes;

    /// <summary>
    /// Hatari's revision-2 timing table into per-byte machine ticks (<c>stx.c:1664-1684</c>): for
    /// each 16-byte block <c>T = value × 32 + 28</c> FDC cycles at 8 MHz (= 4 machine ticks a cycle);
    /// byte <c>k</c> of the block takes <c>rint(T × (k + 1) / 16) − prev</c> cycles, with <c>prev</c>
    /// reset per block. The schedule is <c>starts[i]</c> = ticks from the transfer's start to byte
    /// <c>i</c>, and <c>starts[dataBytes]</c> its total data span (the CRC start).
    /// </summary>
    static long[]? BuildTimingSchedule(ushort[]? table, int dataBytes)
    {
        if (table is null || dataBytes <= 0 || dataBytes % 16 != 0 || table.Length < dataBytes / 16)
        {
            return null;
        }

        var starts = new long[dataBytes + 1];
        long offset = 0;
        int blocks = dataBytes / 16;
        for (int block = 0; block < blocks; block++)
        {
            double timing = (table[block] * 32.0) + 28.0;
            double previous = 0;
            for (int step = 0; step < 16; step++)
            {
                double current = timing * (step + 1) / 16.0;
                long cycles = (long)Math.Round(current - previous, MidpointRounding.ToEven);
                previous += cycles;
                int index = (block * 16) + step;
                starts[index] = offset;
                offset += cycles * 4;
            }
        }

        starts[dataBytes] = offset;
        return starts;
    }

    /// <summary>True while a command is executing — <c>BUSY</c> without the status register in the way.</summary>
    public bool Running => _busy;

    // =========================================================================================
    // The DMA's side of the transfer. The controller's data register is one byte wide and the
    // part hands a byte over per DRQ; in a machine with a DMA controller the bytes never touch the
    // CPU's bus, so the reader is <see cref="IFdcSignals"/>'s owner and it asks here — at the
    // instant the head reaches each byte, which is arithmetic, not a pin (#125).
    // =========================================================================================

    /// <summary>
    /// The read transfer <c>DRQ</c> covers: where its 512 data bytes begin, and how many there are.
    /// <b>The CRC is not one of them</b> — the part reads the two bytes out and never pushes them
    /// (`hatari/src/fdc.c`, <c>FDCEMU_RUN_READSECTORS_READDATA_TRANSFER_LOOP</c> pushes the buffer
    /// and `…_CRC` only waits two byte times), which is why a sector is exactly 32 blocks of 16.
    /// </summary>
    public readonly record struct ReadTransfer(long Start, int Bytes);

    /// <summary>The live read transfer, or null. A write transfer's bytes travel the other way.</summary>
    public ReadTransfer? Transfer => _transferBytes > 0 && !_writing
        ? new ReadTransfer(_transferStart, Math.Min(_transferBytes, _transferDataBytes))
        : null;

    /// <summary>
    /// The live write transfer, or null: the window the DMA has to *fill*, sixteen bytes at a
    /// time, one level of <c>DRQ</c> per block in the other direction. Its <c>Start</c> keys the
    /// Disk chip's served-transfer guard exactly as the read's does, so a 32-block fill happens once.
    /// </summary>
    public ReadTransfer? WriteTransfer => _transferBytes > 0 && _writing
        ? new ReadTransfer(_transferStart, Math.Min(_transferBytes, _transferDataBytes))
        : null;

    /// <summary>The instant the transfer's byte <paramref name="index"/> is under the head.</summary>
    public long DataByteInstant(int index)
    {
        if (_transferSchedule is { } schedule)
        {
            return index < _transferDataBytes
                ? _transferStart + schedule[index]
                : _transferStart + schedule[_transferDataBytes] + (long)(index - _transferDataBytes) * ByteTicks;
        }

        return _transferReadTicks > 0
            ? index < _transferDataBytes
                ? _transferStart + (long)index * _transferReadTicks / _transferDataBytes
                : _transferStart + _transferReadTicks + (long)(index - _transferDataBytes) * ByteTicks
            : ByteInstant(_transferOffset + index, _transferStart);
    }

    /// <summary>
    /// One byte off the data register, at the instant it is due — the same call the CPU's read
    /// makes, so the served index and <c>LOST</c> are the chip's own bookkeeping either way.
    /// </summary>
    public byte TakeDataByte(long instant) => (byte)ReadData(instant);


    public void Launch() => _ = Run();

    // =========================================================================================
    // The seam's inputs. Side select and drive select are the *board's* — PSG port A, bits 0/1/2
    // (`research/standard-parts-implementation.md` §4, `design/disk-path.md` §4) — not the FDC's
    // pins: the chip has neither a side nor a drive pin. They arrive here because the drive has to
    // see them and this ticket owns the seam; #125 wires the PSG to these two methods.
    // =========================================================================================

    /// <summary>The drive select the board applies (PSG port A bits 1/2); relayed, not decoded here.</summary>
    public void SelectDrive(long tick, bool selected)
    {
        _selected = selected;
        _drive.Select(tick, selected);
    }

    /// <summary>The select level the board last applied — PSG port A's, held here for the test's account.</summary>
    public bool DriveSelected => _selected;

    public void SelectSide(long tick, bool side) => _drive.Side(tick, side);

    /// <summary><c>DDEN</c> (pin 26): true = double density, the 32 µs byte the ST's 9 sectors use.</summary>
    public void SelectDensity(long tick, bool doubleDensity)
    {
        _density = doubleDensity;
        _drive.Density(tick, doubleDensity);
    }

    // =========================================================================================
    // The register file. One synchronous access, exactly as the System Control Unit performs it:
    // the value is answered on the bus cycle's own instant, and the FCS record that follows wakes
    // the chip's timeline (here it is the command log, because FDCS never leaves the Disk chip —
    // `design/crossings.md` §7 — so there is no wire to put the select on).
    // =========================================================================================

    public const int CommandRegister = 0;
    public const int TrackRegisterIndex = 1;
    public const int SectorRegisterIndex = 2;
    public const int DataRegister = 3;

    /// <summary>
    /// One register access. <paramref name="instant"/> is the bus cycle's instant, never the chip's
    /// own clock: the chip may still be suspended at an older instant when software touches it.
    /// </summary>
    public ushort Register(int register, ushort value, bool isWrite, long instant)
    {
        int index = register & 3;

        if (!isWrite)
        {
            return ReadRegister(index, instant);
        }

        // The command register's read side is the *status*, so its "previous contents" is the
        // status image the chip had before this write — that is what a poll inside 16 µs gets.
        byte previous = index == CommandRegister ? CommandStatus(instant) : _register[index];

        _register[index] = (byte)(value & 0xFF);
        _stale[index] = previous;
        _writtenAt[index] = instant;

        if (index == CommandRegister)
        {
            Accept((ushort)(value & 0xFF), instant);
        }
        else if (index == DataRegister && _writing)
        {
            // The write's DRQ, inverted: the software hands the byte over here, and the position it
            // is dated at is the one the byte clock is at — not necessarily the next one.
            WriteDataByte((byte)(value & 0xFF), instant);
        }

        return 0;
    }

    ushort ReadRegister(int index, long instant)
    {
        // "after any register is written to, the same register can not be read from until 16 µsec in
        // MFM or 32 µsec in FM have elapsed" — the answer is the register's *previous* contents, not
        // an error, which is why a poll loop that asks twice inside the window sees the old chip.
        long guard = _density ? ReaccessMfmTicks : ReaccessFmTicks;
        if (_writtenAt[index] != long.MinValue && instant - _writtenAt[index] < guard)
        {
            return _stale[index];
        }

        if (index == CommandRegister)
        {
            // A status read is one of the two things that clears INTRQ (the other is a new command).
            ushort status = CommandStatus(instant);
            SetInterrupt(false, instant);
            return status;
        }

        if (index == DataRegister)
        {
            return ReadData(instant);
        }

        return _register[index];
    }

    /// <summary>The command register's write side: accept the command, or say why not, at this instant.</summary>
    void Accept(ushort command, long instant)
    {
        int type = command >> 4;

        // A command is ignored while one runs — the part has no queue, and that is exactly why the
        // Force Interrupt exists. The force is the one write that must get through a busy chip.
        if (_busy && type != 0x0D)
        {
            IgnoredCommands++;
            return;
        }

        _pending = command;
        _pendingAt = instant;

        // INTRQ is reset by a read of the status register **or by a new command** (the datasheet's
        // own sentence, and #121 only had the first half): without this, a command written while the
        // previous one's interrupt is still up leaves the level asserted into the MFF's I05 for as
        // long as software happens not to read the status — which is exactly what TOS's probe does.
        SetInterrupt(false, instant);
        Write(instant, Channels.FloppyCommand, 0xFFFF, command);
    }

    /// <summary>
    /// The data register's read side. The byte is the one under the head at this instant; a read that
    /// arrives more than one byte time after the previous one loses the bytes in between, and that is
    /// LOST — computed from the positions, counted for the test, never stored as a flag.
    /// </summary>
    ushort ReadData(long instant)
    {
        if (_writing || _transferBytes == 0 || instant < _transferStart)
        {
            return _register[DataRegister];
        }

        int index = TransferIndex(instant);
        if (index > _served && index < _transferBytes)
        {
            if (index > _served + 1)
            {
                LostBytes += index - _served - 1;
            }

            _served = index;
            return _drive.TrackByte(_transferOffset + index);
        }

        return _drive.TrackByte(_transferOffset + Math.Min(index, _transferBytes - 1));
    }

    /// <summary>
    /// <para>The transfer's byte index at an instant, clamped to what the command transfers — <b>the
    /// exact inverse of <see cref="ByteInstant"/></b>, so that taking the byte at a byte's own instant
    /// answers that byte and nothing else.</para>
    ///
    /// <para><b>Why it is not <c>elapsed × TrackLength / RevolutionTicks</c> (#303).</b> That form is
    /// the inverse of a cadence the part does not keep: <see cref="ByteInstant"/> floors
    /// <c>offset × RevolutionTicks / TrackLength</c> for every offset <i>from the index</i>, so two
    /// roundings stand between an instant and its byte index and they cancel only where the division is
    /// exact — the ST's 6 250-byte track, 1 024 ticks a byte. On a preserved track of 6 233 bytes (the
    /// `.stx` readers' long tracks) 363 of a sector's 514 byte positions read back as a neighbouring
    /// index: the DMA took some bytes twice and skipped others, the chip's own `LOST` bit latched, and
    /// `decode_error()` in `bios/floppy.c` reads LOST as `EDRVNR` — the guest's *"Drive A: is not
    /// responding"* on a disk the machine had just mounted. The largest offset whose boundary is at or
    /// before the instant is <c>((elapsed + 1) × length − 1) ÷ revolution</c>, floored, and it is
    /// identity with the old form on a nominal track (both answer <c>elapsed ÷ 1 024</c>).</para>
    /// </summary>
    int TransferIndex(long now)
    {
        if (_transferBytes <= 0 || _transferStart == long.MinValue || now < _transferStart)
        {
            return -1;
        }

        if (_transferSchedule is { } schedule)
        {
            long elapsed = now - _transferStart;
            if (elapsed >= schedule[_transferDataBytes])
            {
                long afterIndex = _transferDataBytes + (elapsed - schedule[_transferDataBytes]) / ByteTicks;
                return afterIndex >= _transferBytes ? _transferBytes : (int)afterIndex;
            }

            int low = 0;
            int high = _transferDataBytes > 0 ? _transferDataBytes - 1 : 0;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (schedule[middle] <= elapsed)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low;
        }

        if (_transferReadTicks > 0)
        {
            long elapsed = now - _transferStart;
            if (elapsed < _transferReadTicks)
            {
                return (int)Math.Min(_transferDataBytes - 1, ((elapsed + 1) * _transferDataBytes - 1) / _transferReadTicks);
            }

            long afterIndex = _transferDataBytes + (elapsed - _transferReadTicks) / ByteTicks;
            return afterIndex >= _transferBytes ? _transferBytes : (int)afterIndex;
        }

        long length = _drive.TrackLength;
        long revolution = _drive.RevolutionTicks;
        if (length <= 0 || revolution <= 0)
        {
            return -1;      // no track to place a byte on; a transfer never starts in this state
        }

        // The index pulse the transfer's byte clock counts from, derived from the transfer's own first
        // byte the way `ByteInstant` placed it — never from the drive's live index, so a bench with a
        // double and no spindle still grades a byte clock (`check-disk`'s burst rows read DRQ there).
        long basis = _transferStart - (long)_transferOffset * revolution / length;

        long offset = ((now - basis + 1) * length - 1) / revolution;
        long index = offset - _transferOffset;
        return index >= _transferBytes ? _transferBytes : (int)Math.Max(index, 0);
    }

    // =========================================================================================
    // The status register: one expression over the phase, the transfer position and the drive's
    // levels. Nothing here is a flag the command sets — a bit that can be recomputed is recomputed.
    // =========================================================================================

    public ushort Status(long now) => CommandStatus(now);

    byte CommandStatus(long now)
    {
        byte status = _result;

        if (_motor)
        {
            status |= FdcStatus.MotorOn;
        }

        if (_busy)
        {
            status |= FdcStatus.Busy;
        }

        if (_typeOneImage)
        {
            // Type I: the live pins, and the CRC bit is always clear on a Type I read.
            status &= unchecked((byte)~FdcStatus.CrcError);
            if (_drive.Index(now))
            {
                status |= FdcStatus.Index;
            }

            if (_drive.Track0)
            {
                status |= FdcStatus.Track0;
            }

            if (_drive.WriteProtected || !_drive.Present)
            {
                // **WPRT is also the media-change line** (#266): with no diskette in the drive the pin
                // reads high, and that is exactly what EmuTOS's `flopvbl` latches — "WP is set … either
                // there is no diskette inserted, or the inserted diskette is write-protected"
                // (`bios/floppy.c`, "Handling of media change"). A latched high that falls to low is
                // `flop_mediach`'s MEDIACHANGE; an empty drive that read non-protected could never
                // produce that transition, so a disk inserted after boot stayed invisible to the guest.
                status |= FdcStatus.WriteProtected;
            }

            // The datasheet's record-type bit is the spin-up state on this part (Hatari's reading,
            // `fdc.c` FDC_STR_BIT_SPIN_UP): set while the motor is on but has not made its six
            // revolutions. A comparison point, not a hardware fact — see the ticket's record.
            if (_motor && _drive.RevolutionTicks > 0 && now < _motorOnTick + SpinUpRevolutions * _drive.RevolutionTicks)
            {
                status |= FdcStatus.RecordType;
            }
        }
        else
        {
            // Type II/III: DRQ and LOST are the transfer position's, and the record type is the
            // data mark's (FB = data, F8 = deleted). **The position is bounded by the data field**:
            // a read's `_transferBytes` carries its two CRC bytes (the byte clock needs them), but
            // nobody is meant to take those, so counting them made every completed read answer
            // LOST the instant the head reached the CRC — and `decode_error()` in
            // `roms/emutos-1.4/src/bios/floppy.c` reads LOST as EDRVNR. That is #153: the boot's
            // boot-sector read served all 512 bytes, the status read after its INTRQ answered $84
            // (0x80 motor on | 0x04 LOST), `flop_boot_read` returned -2 and `bootcheck` returned 3
            // before `compute_cksum` was ever asked. A write's `_transferBytes` is its data field
            // already, so this bound is the read's alone, and it is the same bound the chip
            // publishes as its `Transfer` record (`Math.Min(_transferBytes, DataBytes)`).
            int index = TransferIndex(now);
            int dataBytes = Math.Min(_transferBytes, _transferDataBytes);
            int dataIndex = Math.Min(index, dataBytes);
            if (_transferBytes > 0 && now >= _transferStart && index >= 0 && dataIndex > _served && dataIndex < dataBytes)
            {
                status |= FdcStatus.DataRequest;
            }

            // Once the head is past a byte nobody took, LOST is a fact about the positions — and it
            // stays a fact after the command ends, which is why the datasheet lets it latch until
            // the next command. Nothing writes it.
            if (_transferBytes > 0 && dataIndex > _served + 1)
            {
                status |= FdcStatus.LostData;
            }
        }

        return status;
    }

    // =========================================================================================
    // The coroutine: the command timeline. It sleeps on the command log — the record a register
    // write appends is the chip's own bus wake — or on the motor's stop date, whichever is first.
    // =========================================================================================

    async SimTask Run()
    {
        while (true)
        {
            ApplyReset();

            if (TakePending(out ushort command))
            {
                await Execute(command);
                continue;
            }

            if (Clock >= _motorOffTick)
            {
                StopMotor(Clock);
                continue;
            }

            await WaitFor(_motorOffTick, Channels.FloppyCommand, _commandSeq,
                Wires.Reset, _resetSeq, default, 0, default, 0);
        }
    }

    // =========================================================================================
    // `/RESET` — `MR`, pin 13 (`design/board-inventory.md` §3.7; the net leaves the reset
    // circuit's fan-out beside U400's, U100's and U203's, §4.7). The line is a **level** for the
    // instruction's 124 clocks, so the part acts on the asserting edge and the release clears
    // nothing (#101's rule). The subscription is on the part's own waits — the idle loop's and the
    // one funnel every command's suspension goes through (`SettleAt`) — never a second coroutine,
    // which a resume would stale (ADR 0009).
    // =========================================================================================

    /// <summary>
    /// Takes every `/RESET` record at or before this chip's clock. The edge is read off the wire at
    /// the chip's own clock, never off the record's carried value: a chip woken inside the hold finds
    /// the line low and one woken on the release finds it high, so only the asserting record clears
    /// and two records cost one clear. The engine's clock, date and armed wakes are not the chip's to
    /// clear (ADR 0008 §2).
    /// </summary>
    bool ApplyReset()
    {
        bool cleared = false;

        for (int index = _resetLog.IndexAfter(_resetSeq); index >= 0 && index < _resetLog.Count; index = _resetLog.IndexAfter(_resetSeq))
        {
            Record record = _resetLog[index];

            if (record.Instant > Clock)
            {
                break;
            }

            _resetSeq = record.Seq;

            if ((Engine.ValueAt(Wires.Reset, Clock) & 1) != 0)
            {
                // The two levels the part was holding into the board fall at the edge rather than at
                // some later status read: DRQ is the transfer's (read off the published field before
                // it is cleared), and INTRQ is the level `FDC_ClearIRQ` propagates to the MFP's I05.
                bool dataRequested = RequestPublished(record.Instant);

                DiscardQueued(record.Instant);
                ResetRegisters(record.Instant);

                if (dataRequested)
                {
                    _signals?.Request(false, record.Instant);
                }

                SetInterrupt(false, record.Instant);
                Resets++;
                cleared = true;
            }
        }

        return cleared;
    }

    /// <summary>
    /// What <c>FDC_Reset(false)</c> (`hatari/src/fdc.c:1189`) clears, on the warm path the
    /// instruction is: CR 0, the command state null, SR 1 — verified on a real STF — the result
    /// nibble back to the Type I image, and **TR and DR kept**, which is the row that proves the
    /// reset is warm (`FDC_Reset(true)` is power-on's, and this part's power-on state is the model
    /// choice §10 D6 records).
    ///
    /// <para>
    /// <b>The two things the reference clears that have no field here.</b> Its step direction goes to
    /// 1 and its index pulses are lost because the motor is now off (its own comment on
    /// <c>FDC_DRIVES[i].IndexPulse_Time</c>). This model keeps no step-direction register — DIRC is
    /// the command word's bit 5, computed per command and handed to the drive before each step — and
    /// no index-pulse bookkeeping at all: <c>IP</c> is the drive's revolution armed from <c>MO</c>
    /// (<see cref="DiskDrive.IndexAt"/>), so dropping the motor is exactly what loses the pulses, and
    /// it is also STR's bit 7 (<c>FDC.STR = 0</c> in the reference). The drive's track and the
    /// board's select and side lines are pins, and a warm reset does not move the board's lines.
    /// </para>
    /// </summary>
    public void ResetRegisters(long at)
    {
        _register[CommandRegister] = 0;
        _register[SectorRegisterIndex] = 1;
        // _register[TrackRegisterIndex] and _register[DataRegister] are **kept**: warm reset.

        _busy = false;
        _typeOneImage = true;
        _result = 0;
        _aborted = false;
        _forceInterruptAt = long.MinValue;
        _pending = 0;
        _pendingAt = 0;
        _pendingReady = false;

        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _transferOffset = 0;
        _served = -1;
        _writing = false;
        _rawTrackWrite = false;
        _writeOut = 0;
        _writeCrc = 0xFFFF;
        _writeEscaping = false;

        // The 16 µs re-access guard is a *register's own last write*; the reset's contents are not
        // that write, so a read after the edge answers the reset's value, not the pre-write image.
        Array.Fill(_writtenAt, long.MinValue);

        // STR 0 drops the motor bit: the spindle stops, and that is how the index pulses are lost.
        StopMotor(at);

        // The DMA-side half is **the reference's, not the pin's**: U300 has no reset pin, and
        // `FDC_Reset` writes its status and mode and empties its FIFO because Hatari's FDC module
        // owns the transfer (`hatari/src/fdc.c:1228`). The call is the MFP → System Control Unit
        // seam's shape (`SetMfpInterrupt`): a chip writing another chip's registers is a decision
        // and not an accident, and §5.1's U300 row names the authority it follows.
        _signals?.ResetTransfer(at);
    }

    /// <summary>
    /// A command written **before** the edge is gone — the queue as well as the pending slot: the
    /// command log's records at or before the edge are consumed here, so <see cref="TakePending"/>
    /// cannot pick one up after the reset. A record *after* the edge (a command written inside the
    /// 496-tick hold) is left alone, which is the release's row.
    /// </summary>
    void DiscardQueued(long at)
    {
        ValueLog log = Engine.Log(Channels.FloppyCommand);
        for (int index = log.IndexAfter(_commandSeq); index >= 0 && index < log.Count; index = log.IndexAfter(_commandSeq))
        {
            Record record = log[index];
            if (record.Instant > at)
            {
                break;
            }

            _commandSeq = record.Seq;
        }
    }

    /// <summary>
    /// The last command written and not yet run. Later writes supersede earlier ones — the part has
    /// no queue, so only the newest command can still be pending when the chip gets to run.
    /// </summary>
    bool TakePending(out ushort command)
    {
        ValueLog log = Engine.Log(Channels.FloppyCommand);
        for (int index = 0; index < log.Count; index++)
        {
            Record record = log[index];
            if (record.Seq <= _commandSeq || record.Instant > Clock)
            {
                continue;
            }

            _commandSeq = record.Seq;
            _pending = (ushort)record.Value;
            _pendingAt = record.Instant;
            _pendingReady = true;
        }

        command = _pending;
        if (!_pendingReady)
        {
            return false;
        }

        _pendingReady = false;
        return true;
    }

    /// <summary>True when a newer command is already waiting — every wait inside a command asks this.</summary>
    bool Superseded()
    {
        ValueLog log = Engine.Log(Channels.FloppyCommand);
        return log.Count > 0 && log[log.Count - 1].Seq > _commandSeq;
    }

    async SimTask Execute(ushort command)
    {
        long at = _pendingAt;
        Commands++;

        // The `h` bit survives the command: a Force Interrupt terminates it without having seen the
        // encoding, and the interrupted command's own bit decides what `MO` does next. A Type IV command
        // has no `h` bit — its low nibble is the interrupt condition — so it leaves the memory alone.
        if ((command >> 4) != 0x0D)
        {
            _commandH = (command & 0x08) != 0;
        }

        _aborted = false;

        // A command loaded inside the re-access window nullifies a forced interrupt (`$D8` then a new
        // command inside 16 µs; Atari's guide, `research/standard-parts-implementation.md` §4.2).
        if (at - _forceInterruptAt < ReaccessMfmTicks && (command >> 4) != 0x0D)
        {
            SetInterrupt(false, at);
        }

        // A new command starts a new transfer: whatever the previous command had published as its
        // data request is cancelled here, and the DMA's serving coroutine is told DRQ fell with the
        // request. Without this the old transfer (Read Track's whole-revolution `_transferBytes`)
        // survives a Force Interrupt and the Disk keeps draining the dead track into RAM.
        CancelTransfer(at);

        int type = command >> 4;
        if (type == 0x09)
        {
            MultipleSectorReads++;
        }

        switch (type)
        {
            case 0x0D:
                await ForceInterrupt(command, at);
                return;

            case 0x0A:
            case 0x0B:
                await WriteSector(command, at);
                return;

            case 0x0F:
                await WriteTrack(command, at);
                return;

            case 0x0E:
                await ReadTrack(command, at);
                return;

            case 0x08:
            case 0x09:
                await ReadSector(command, at);
                return;

            case 0x0C:
                await ReadAddress(command, at);
                return;

            default:
                await TypeOne(command, at);
                return;
        }
    }

    // =========================================================================================
    // Type I — Restore, Seek, Step, Step In, Step Out.
    // =========================================================================================

    async SimTask TypeOne(ushort command, long at)
    {
        int operation = command >> 4;
        long rate = StepRateTicks(command & 3);
        bool verify = (command & 0x04) != 0;
        bool keepMotor = (command & 0x08) != 0;

        _busy = true;
        _typeOneImage = true;
        _result = 0;
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _served = -1;

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;   // superseded while waiting
        }

        // Which way, and how many pulses. The Track register is the chip's copy of the head's
        // position; Seek's destination is the *data* register, which is why the datasheet's own
        // worked sequence writes DR before SEEK, and Step In/Out move one track the register's way.
        // Plain Step ($2x/$3x) keeps the direction latch the last Seek/Restore/Step In/Step Out set;
        // CR_U (bit 4) gates the Track register update on the three step commands.
        bool u = (operation & 0x01) != 0;
        bool outwards;
        switch (operation)
        {
            case 0x00:                                    // Restore recalibrates to the sensor
                outwards = true;
                _directionOutwards = true;
                break;

            case 0x01:                                    // Seek: DR is the destination
                outwards = _register[DataRegister] < _register[1];
                _directionOutwards = outwards;
                break;

            case 0x04:                                    // Step In
            case 0x05:
                outwards = false;
                _directionOutwards = false;
                break;

            case 0x06:                                    // Step Out
            case 0x07:
                outwards = true;
                _directionOutwards = true;
                break;

            default:                                      // Step ($2x/$3x): the latch decides
                outwards = _directionOutwards;
                break;
        }

        bool updateTrack = operation <= 0x01 || u;

        int pulses = operation switch
        {
            0x00 => 82,                                   // bounded: the drive's stop, not a track count
            0x01 => Math.Abs(_register[DataRegister] - _register[1]),
            _ => 1
        };

        // DIRC is valid 24 µs before the first pulse (the datasheet's note on the rate field).
        long first = start + rate;
        _drive.Direction(Math.Max(start, first - CompletionDelayTicks), outwards);

        long last = first - rate;
        for (int pulse = 0; pulse < pulses; pulse++)
        {
            long instant = first + pulse * rate;
            if (!await SettleAt(instant))
            {
                return;   // superseded
            }

            if (operation == 0x00 && _drive.Track0)
            {
                // A Restore stops at the sensor, not after 82 pulses — and it stops at *this* pulse's
                // instant, which is the command's completion date. Waiting one more rate period and
                // then reporting the previous instant put INTRQ (and FDINT) behind the batch being
                // drained, which the engine's assertion 1 caught the moment the level became a wire.
                last = instant;
                break;
            }

            if (operation == 0x01 && _register[1] == _register[DataRegister])
            {
                last = instant;
                break;
            }

            _drive.Step(instant);
            StepBookkeeping(operation, outwards, updateTrack);
            last = instant;
        }

        // 15 ms of head settling follows the last step when v is set, and then the verify scans the
        // ID fields over the four-revolution window for one whose track byte matches the Track
        // register — the datasheet's own definition of a seek error, and the only use this command
        // makes of the stream. A miss stays BUSY through the settle and the whole window.
        long settle = verify ? HeadSettleTicks : 0;
        long end = last + settle;
        if (!await SettleAt(end))
        {
            return;
        }

        if (verify)
        {
            int length = _drive.TrackLength;
            int head = BytePositionAt(end);
            int window = SearchRevolutions * length;
            int match = -1;
            for (int step = 0; step < window; step++)
            {
                int offset = Mod(head + step);
                if (!TrackLayoutSync.IsIdamMark(_drive.TrackByte(offset)) || !IsSync(offset - 3, 3))
                {
                    continue;
                }

                if (_drive.TrackByte(offset + 1) == _register[1])
                {
                    match = offset;
                    break;
                }
            }

            if (match < 0)
            {
                SearchRevolutionsSpent += SearchRevolutions;
                long deadline = end + SearchRevolutions * _drive.RevolutionTicks;
                if (!await SettleAt(deadline))
                {
                    return;
                }

                _result |= FdcStatus.SeekError;
                end = deadline;
            }
            else
            {
                end = NextByteInstant(match, end);
                if (end > Clock && !await SettleAt(end))
                {
                    return;
                }
            }
        }

        Complete(end, keepMotor);
    }

    /// <summary>The Track register's copy of the head, moved one pulse the way the drive moved.</summary>
    void StepBookkeeping(int operation, bool outwards, bool updateTrack)
    {
        if (!updateTrack)
        {
            return;                 // CR_U = 0: the head moved, the Track register did not
        }

        switch (operation)
        {
            case 0x00:
                _register[1] = 0;
                break;

            case 0x01:
                _register[1] = (byte)(outwards ? Math.Max(_register[1] - 1, 0) : Math.Min(_register[1] + 1, 255));
                break;

            case 0x02:
            case 0x03:
                _register[1] = (byte)(outwards ? Math.Max(_register[1] - 1, 0) : Math.Min(_register[1] + 1, 255));
                break;

            case 0x04:
            case 0x05:
                _register[1] = (byte)Math.Min(_register[1] + 1, 255);
                break;

            default:
                _register[1] = (byte)Math.Max(_register[1] - 1, 0);
                break;
        }
    }

    // =========================================================================================
    // Type II — Read Sector.
    //
    // The search is one pass over the block stream *at the command's start*, not a byte-by-byte
    // wake: the chip computes where the ID field and the data mark are, and then suspends to the
    // instant the head reaches them. What a real part spends four revolutions discovering, the model
    // discovers by arithmetic and then waits out the same four revolutions when the field is absent.
    // =========================================================================================

    async SimTask ReadSector(ushort command, long at)
    {
        bool keepMotor = (command & 0x08) != 0;
        bool settling = (command & 0x04) != 0;

        _busy = true;
        _typeOneImage = false;
        _result = (byte)(_drive.WriteProtected ? FdcStatus.WriteProtected : 0);
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _served = -1;

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;
        }

        if (settling)
        {
            start += HeadSettleTicks;
            if (!await SettleAt(start))
            {
                return;
            }
        }

        if (_drive.RevolutionTicks <= 0 || _drive.TrackLength <= 0)
        {
            // No index at all (`NoDisk`, TEAC §12.2(1)): the drive does not rotate, so the four
            // revolutions cannot be counted and the command never finishes. TOS's own timeout is
            // what ends the poll — the owner's ruling of 2026-11-28; the model synthesises no index.
            return;
        }

        if (!Search(start, _register[1], _register[2], out int dataMark, out long dataStart, out bool deleted, out int size, out BlockFlags flags))
        {
            await RecordNotFound(start, keepMotor);
            return;
        }

        long end = dataStart;
        while (true)
        {
            _result = (byte)((_drive.WriteProtected ? FdcStatus.WriteProtected : 0)
                | (deleted || (flags & BlockFlags.Deleted) != 0 ? FdcStatus.RecordType : 0));

            // The ID's size code carries the sector's payload length (#343, #402): only its low two
            // bits count, so 0..3 is 128/256/512/1024 bytes and $FF is the alias of 3. The transfer's
            // two CRC bytes follow the payload, not a fixed 514.
            int dataBytes = 128 << (size & 3);

            // The sector's CRC covers A1A1A1 + the data mark + the payload bytes; a mismatch is the
            // datasheet's CRC ERROR and the transfer still happens. The descriptor's own CRC bit is
            // the container's claim about those bytes and is reported the same way (Steem ORs it at
            // completion, `fdc.cpp:1082`; Hatari returns bit 3 from `FDC_ReadSector_STX`).
            if (!DataCrcOk(dataMark, dataBytes) || (flags & BlockFlags.CrcError) != 0)
            {
                _result |= FdcStatus.CrcError;
            }

            _transferOffset = dataMark + 1;        // the data mark itself is not a transferred byte
            _transferBytes = dataBytes + 2;        // payload plus the sector's two CRC bytes
            _transferDataBytes = dataBytes;
            _transferStart = dataStart;
            _transferReadTicks = _drive.SectorReadTicks(dataMark);
            _transferSchedule = BuildTimingSchedule(_drive.SectorTiming(dataMark), dataBytes);
            _served = -1;

            // #319: the controller's own Read mark (RD is a passive output the drive cannot see): the data
            // field sweeps from dataStart to the first CRC byte, and the drive sample is told both instants
            // so the page's readout can say "reading" and the latch records it at its start.
            long dataEnd = _transferSchedule is { } schedule
                ? dataStart + schedule[dataBytes]
                : _transferReadTicks > 0
                    ? dataStart + _transferReadTicks
                    : ByteInstant(_transferOffset + dataBytes, dataStart);
            _drive.Reading(dataStart, dataEnd);

            // DRQ rises on the data field's first byte: the level the DMA's FIFO fill is clocked by
            // (pin 27). It is a level over the transfer, not one record a byte — the byte positions
            // are arithmetic and the reader computes them (`Floppy.Transfer`).
            _requestEnd = dataEnd;
            _signals?.Request(true, dataStart);

            // The command ends 24 µs after the last CRC byte, and that byte has its own instant on this
            // track: the instant of the byte at the transfer's end offset, computed from the index — not
            // 514 × 1 024 from dataStart, which on a 6 283-byte track drifts 5.4 ticks a byte inside the
            // transfer and 2 765 ticks over it.
            end = (_transferSchedule is { } timingSchedule
                    ? dataStart + timingSchedule[dataBytes] + 2L * ByteTicks
                    : _transferReadTicks > 0
                        ? dataStart + _transferReadTicks + 2L * ByteTicks
                        : ByteInstant(_transferOffset + _transferBytes, dataStart))
                  + CompletionDelayTicks;

            // The data field is over at the first CRC byte: DRQ falls there, while the command still
            // has 24 µs to run.
            _signals?.Request(false, dataEnd);
            if (!await SettleAt(end))
            {
                return;
            }

            // Multiple sectors: the part has no count pin. After the sector it advances its own
            // Sector Register and re-searches from the instant the last sector ended, whatever U300's
            // sector counter holds; Force Interrupt or RNF past the last sector ends the command.
            // Every wait goes through SettleAt, so a `$D0` mid-transfer stops the loop exactly as it
            // stops the single-sector path.
            if ((command & 0x10) == 0)
            {
                break;
            }

            _register[2] = (byte)(_register[2] + 1);
            if (!Search(end, _register[1], _register[2], out dataMark, out dataStart, out deleted, out size, out flags))
            {
                await RecordNotFound(end, keepMotor);
                return;
            }
        }

        Complete(end, keepMotor);
    }

    // =========================================================================================
    // Type II — Write Sector ($A0 single, $B0 multiple).
    //
    // The read path inverted: the same ID search, the same byte clock, and the data register now
    // takes a byte instead of handing one out. What the part owns it supplies — the 12 × $00
    // preamble, the three A1, the mark (FB, or F8 when a0), the CRC over A1A1A1 + mark + data, and
    // the first gap-3 byte — and the drive is handed the whole window in one bulk call at the
    // command's end (`design/disk-drive-model.md` §4), the same rule as the read's handful of wakes.
    // =========================================================================================

    async SimTask WriteSector(ushort command, long at)
    {
        bool multiple = (command & 0x10) != 0;
        bool keepMotor = (command & 0x08) != 0;
        bool settling = (command & 0x04) != 0;
        bool precompensation = (command & 0x02) != 0;
        bool deletedMark = (command & 0x01) != 0;

        _busy = true;
        _typeOneImage = false;
        _result = 0;
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _served = -1;
        _writing = false;
        WriteSectors++;

        if (multiple)
        {
            MultipleSectorWrites++;
        }

        if (precompensation)
        {
            PrecompensatedWrites++;
        }

        // The oracle's own rule (`hatari/src/fdc.c` FDC_UpdateWriteSectorsCmd): a protected disk is
        // refused at the command's start, before the ID search, with status bit 6 and an INTRQ — the
        // drive's tab is read before it can be asked for anything.
        if (_drive.WriteProtected)
        {
            _result = FdcStatus.WriteProtected;
            Complete(at, keepMotor);
            return;
        }

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;
        }

        if (settling)
        {
            start += HeadSettleTicks;
            if (!await SettleAt(start))
            {
                return;
            }
        }

        if (_drive.RevolutionTicks <= 0 || _drive.TrackLength <= 0)
        {
            // No index to count (NoDisk): the command never completes — the owner's ruling, the same
            // as the read path's; TOS's own timeout is what ends the poll.
            return;
        }

        if (!Search(start, _register[1], _register[2], out int dataMark, out long dataStart, out _, out int size, out _))
        {
            await RecordNotFound(start, keepMotor);
            return;
        }

        long end = dataStart;
        while (true)
        {
            int dataBytes = 128 << (size & 3);

            // The three A1 and the mark precede the transfer, so the gate opens at the instant the head
            // reaches the first gap-2 byte — 16 bytes before the first data byte, at *this track's*
            // cadence. The drive's window answers exactly this instant since #129 (its own
            // NextInstantOf was the last nominal arithmetic); what the gate then spans is the part's own
            // clock, not the track's: the 531 bytes below are 531 × 1 024 = 543 744 ticks whatever the
            // track's length (design §5.1's local mixed rate — the sector write on a long track covers
            // 534 track bytes; #122's boundary).
            long gateStart = ByteInstant(dataMark + 1 - 16, dataStart);
            if (_drive.WindowOf(_register[2], gateStart) is not { } window)
            {
                RefusedWrites++;
                _result |= FdcStatus.WriteProtected;
                Complete(dataStart, keepMotor);
                return;
            }

            // The command's own feature set (design §2.3): a standard write may supply a deleted mark, and
            // a 1 024-byte data field would be a long sector the standard path cannot create. §5.1's rule
            // is "refused before the media changes" — so the transfer never starts.
            var features = (deletedMark ? MediaFeature.DeletedDam : MediaFeature.None)
                | (dataBytes > DataBytes ? MediaFeature.LongSector : MediaFeature.None);
            if (!_drive.CanWrite(WriteScope.Standard, features))
            {
                RefusedWrites++;
                _result |= FdcStatus.WriteProtected;
                Complete(dataStart, keepMotor);
                return;
            }

            _transferOffset = dataMark + 1;
            _transferBytes = dataBytes;
            _transferStart = dataStart;
            _served = -1;
            Array.Clear(_writeBytes, 0, dataBytes);
            _rawTrackWrite = false;
            _writing = true;

            // The write's <c>DRQ</c> is the read's inverted: the part asks the DMA for each block and
            // the bytes arrive through the data register (the Disk chip's `Supply`). The level spans
            // the data field, as the read's does, so a released level still tells the DMA the field
            // ended.
            _requestEnd = dataStart + (long)dataBytes * ByteTicks;
            _signals?.Request(true, dataStart);

            // The write's span is the part's own 32 µs clock and stays it on any track: the data field
            // and its two CRC bytes take (dataBytes + 2) × 1 024 ticks, which is 531 part-bytes' worth of
            // the track on the ST's own and 534 track bytes on a 6 283-byte one (§5.1's mixed rate, #122).
            end = dataStart + (long)(dataBytes + 2) * ByteTicks + CompletionDelayTicks;

            // The field is over at the first CRC byte: the level falls there, while the command still
            // has its 24 µs to run. Written before the settle, as the read path does — a chip that
            // resumed at `end` may not date a record behind its own clock.
            _signals?.Request(false, _requestEnd);

            if (!await SettleAt(end))
            {
                _writing = false;
                return;
            }

            // A byte the software never supplied is written as zero and the command is not terminated
            // (the datasheet's write-side LOST rule). Bytes skipped along the way are already zero.
            int missed = _served + 1 < _transferBytes ? _transferBytes - _served - 1 : 0;
            if (missed > 0)
            {
                LostBytes += missed;
                _result |= FdcStatus.LostData;
            }

            bool accepted = _drive.WriteSector(gateStart, window with { Deleted = deletedMark }, Compose(deletedMark, dataBytes));
            if (accepted)
            {
                _readValidFrom = window.EndTick + ReadAfterWriteTicks;
            }
            else
            {
                RefusedWrites++;
                _result |= FdcStatus.WriteProtected;   // the chip's only refusal bit
            }

            _writing = false;

            // Multiple sectors: the read path's loop, mirrored — no DMA-count input. When U300's
            // sector count has reached zero its SupplyBlock drops the blocks, the bytes are zero-filled
            // here and LOST latches, and the WD1772 still advances Sector Register and continues.
            if (!multiple)
            {
                break;
            }

            _register[2] = (byte)(_register[2] + 1);
            if (!Search(end, _register[1], _register[2], out dataMark, out dataStart, out _, out size, out _))
            {
                await RecordNotFound(end, keepMotor);
                return;
            }
        }

        Complete(end, keepMotor);
    }

    /// <summary>
    /// The bytes a Write Sector lays down: 12 × <c>$00</c>, `A1 A1 A1`, the mark, the supplied data,
    /// the part's own two CRC bytes and the first gap-3 byte — 531 bytes for a 512-byte sector.
    /// </summary>
    ReadOnlySpan<byte> Compose(bool deletedMark, int dataBytes)
    {
        var bytes = _windowBytes.AsSpan(0, dataBytes + 19);
        bytes[..12].Fill(TrackLayoutSync.Zero);
        bytes[12] = TrackLayoutSync.Sync;
        bytes[13] = TrackLayoutSync.Sync;
        bytes[14] = TrackLayoutSync.Sync;
        bytes[15] = deletedMark ? TrackLayoutSync.DeletedDataMark : TrackLayoutSync.DataMark;
        _writeBytes.AsSpan(0, dataBytes).CopyTo(bytes[16..]);
        ushort crc = Crc16(0xFFFF, bytes[12..(16 + dataBytes)]);
        bytes[16 + dataBytes] = (byte)(crc >> 8);
        bytes[17 + dataBytes] = (byte)crc;
        bytes[18 + dataBytes] = TrackLayoutSync.Gap;
        return bytes;
    }

    // =========================================================================================
    // Type III — Read Track ($E0–$EF): one revolution of the raw track, gaps and all.
    // =========================================================================================

    async SimTask ReadTrack(ushort command, long at)
    {
        bool keepMotor = (command & 0x08) != 0;
        bool settling = (command & 0x04) != 0;

        _busy = true;
        _typeOneImage = false;
        _result = (byte)(_drive.WriteProtected ? FdcStatus.WriteProtected : 0);
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _transferOffset = 0;
        _served = -1;
        _writing = false;

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;
        }

        if (settling)
        {
            start += HeadSettleTicks;
            if (!await SettleAt(start))
            {
                return;
            }
        }

        if (_drive.RevolutionTicks <= 0 || _drive.TrackLength <= 0)
        {
            return;   // no disk / no index: a raw dump has no revolution to count
        }

        int trackBytes = _drive.TrackLength;
        long transferStart = NextByteInstant(0, start);

        // One revolution of the raw stream: every stored byte in order (gaps, sync, nonstandard
        // marks), with no ID search and no data-mark window.
        _transferOffset = 0;
        _transferBytes = trackBytes;
        _transferDataBytes = trackBytes;
        _transferStart = transferStart;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _served = -1;

        long dataEnd = ByteInstant(trackBytes, transferStart);
        _requestEnd = dataEnd;
        _signals?.Request(true, transferStart);
        _signals?.Request(false, dataEnd);
        long end = dataEnd + CompletionDelayTicks;
        if (!await SettleAt(end))
        {
            return;
        }

        Complete(end, keepMotor);
    }

    // =========================================================================================
    // Type II/III — Write Track ($F0–$FF), the raw path and what a Format really is.
    //
    // The whole circle from index to index: the part's 32 µs clock lays down 6 250 bytes between two
    // index pulses, and the data register supplies every one of them — gaps, A1 runs, marks, a bad
    // CRC, a duplicate ID, a long sector. What it cannot create is a track longer than 6 250 bytes:
    // the stream is truncated at the index, which is the copy-protection asymmetry's write half.
    // A byte the software is late with is written as zero (the datasheet), never a wrap.
    // =========================================================================================

    async SimTask WriteTrack(ushort command, long at)
    {
        bool keepMotor = (command & 0x08) != 0;   // h; the block's low bits are accepted, not decoded
        bool settling = (command & 0x04) != 0;

        _busy = true;
        _typeOneImage = false;
        _result = 0;
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _served = -1;
        _writing = false;
        WrittenTracks++;

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;
        }

        if (settling)
        {
            start += HeadSettleTicks;
            if (!await SettleAt(start))
            {
                return;
            }
        }

        if (_drive.RevolutionTicks <= 0)
        {
            return;   // NoDisk: no index, so the write never begins and nothing completes
        }

        // The write begins at the leading edge of the next index pulse and ends at the one after it:
        // 6 250 bytes at the part's 32 µs is 6 400 000 ticks, exactly a revolution at 300 RPM. That
        // count is the part's clock, not the track's cadence — the chip lays down what its own
        // oscillator gives it, so a 6 283-byte source track is normalised to 6 250 (§5.2).
        int trackBytes = (int)(RevolutionTicks / ByteTicks);
        long transferStart = NextByteInstant(0, start);

        // The oracle reaches its tab check in the *index* state (`hatari/src/fdc.c`
        // FDC_UpdateWriteTrackCmd: after the spin-up, on the index whose gate would open), so a
        // protected disk pays that wait and then completes with status bit 6; the gate never
        // asserts. Write Sector's check is earlier — its update function tests WPRT on every call —
        // and both complete with an INTRQ.
        if (_drive.WriteProtected)
        {
            // The part cannot assert the gate, so the refusal lands on the index the write would
            // have begun at — the oracle's own state sequence, and it stays BUSY until then.
            if (!await SettleAt(transferStart))
            {
                return;
            }

            _result = FdcStatus.WriteProtected;
            Complete(transferStart, keepMotor);
            return;
        }

        if (!_drive.CanWrite(WriteScope.Raw, MediaFeature.None))
        {
            RefusedWrites++;
            _result |= FdcStatus.WriteProtected;
            Complete(transferStart, keepMotor);
            return;
        }

        _transferOffset = 0;
        _transferBytes = trackBytes;
        _transferDataBytes = trackBytes;
        _transferStart = transferStart;
        Array.Clear(_writeBytes, 0, trackBytes);
        _writeOut = 0;
        _writeCrc = 0xFFFF;
        _writeEscaping = false;
        _rawTrackWrite = true;
        _writing = true;

        // The raw path raises DRQ for the whole revolution, as the read path does; the DMA
        // supplies (or takes) every byte through the data register at the byte clock's instants.
        _requestEnd = transferStart + (long)trackBytes * ByteTicks;
        _signals?.Request(true, transferStart);
        _signals?.Request(false, _requestEnd);

        long end = transferStart + (long)trackBytes * ByteTicks + CompletionDelayTicks;
        if (!await SettleAt(end))
        {
            _writing = false;
            _rawTrackWrite = false;
            return;
        }

        int missed = _served + 1 < _transferBytes ? _transferBytes - _served - 1 : 0;
        if (missed > 0)
        {
            LostBytes += missed;
            _result |= FdcStatus.LostData;
        }

        // The drive's own `WriteTrack` takes an instant and computes the next index from it, so the
        // gate's instant is one tick before the index it opens on (IndexAt is "at or before").
        bool accepted = _drive.WriteTrack(transferStart - 1, _writeBytes.AsSpan(0, trackBytes), MediaFeature.None);
        if (accepted)
        {
            _readValidFrom = transferStart + RevolutionTicks + ReadAfterWriteTicks;
        }
        else
        {
            RefusedWrites++;
            _result |= FdcStatus.WriteProtected;
        }

        _writing = false;
        _rawTrackWrite = false;
        Complete(end, keepMotor);
    }

    /// <summary>
    /// The write's data register: the byte under the head is the one the software just wrote. A byte
    /// handed over late leaves the bytes it skipped at zero — what a real part writes — and they are
    /// counted, so the loss is visible rather than silent. On a Write Track the WD1772's track
    /// language is translated into stored bytes: $F5 writes A1 (missing clock) and resets CRC, $F6
    /// writes C2 and adds it, $F7 emits the two CRC bytes, and the byte after an $F7 is literal.
    /// </summary>
    void WriteDataByte(byte value, long instant)
    {
        if (_transferBytes <= 0)
        {
            return;
        }

        int index = TransferIndex(instant);
        if (index < 0)
        {
            index = 0;              // early: the register holds it for the first byte
        }

        if (index >= _transferBytes)
        {
            return;                 // the transfer is over; nothing is left to take
        }

        if (index > _served + 1)
        {
            LostBytes += index - _served - 1;

            // On a write the datasheet sets LOST as a result bit — "a byte of zeroes is written
            // and the Lost Data bit is set", and the command is not terminated — where a read's
            // LOST is the transfer position's own fact. The next command clears both.
            _result |= FdcStatus.LostData;

            if (_rawTrackWrite)
            {
                for (int skipped = _served + 1; skipped < index; skipped++)
                {
                    TranslateTrackByte(0x00);
                }
            }
        }

        if (_rawTrackWrite)
        {
            TranslateTrackByte(value);
        }
        else
        {
            _writeBytes[index] = value;
        }

        _served = index;
    }

    /// <summary>One software byte of the WD1772 Write Track language into the stored track stream.</summary>
    void TranslateTrackByte(byte value)
    {
        if (_writeEscaping)
        {
            EmitTrackByte(value);
            _writeCrc = Crc16(_writeCrc, value);
            _writeEscaping = false;
        }
        else if (value == 0xF5)
        {
            EmitTrackByte(0xA1);                 // A1 sync with missing clock
            // The WD1772 presets the CRC register after each A1 to $CDB4 — the state three A1s
            // leave CRC-16/CCITT in — so the stored field's CRC is the one a reader computes over
            // A1 A1 A1 + mark + bytes, whatever the length of the sync run (Steem `fdc.h:141`).
            _writeCrc = 0xCDB4;
        }
        else if (value == 0xF6)
        {
            EmitTrackByte(0xC2);                 // C2 pre-address sync, in the CRC
            _writeCrc = Crc16(_writeCrc, 0xC2);
        }
        else if (value == 0xF7)
        {
            byte high = (byte)(_writeCrc >> 8);
            byte low = (byte)_writeCrc;
            EmitTrackByte(high);
            EmitTrackByte(low);
            _writeCrc = Crc16(_writeCrc, high);
            _writeCrc = Crc16(_writeCrc, low);
            _writeEscaping = true;               // the next software byte is literal
        }
        else
        {
            EmitTrackByte(value);
            _writeCrc = Crc16(_writeCrc, value);
        }
    }

    void EmitTrackByte(byte value)
    {
        if (_writeOut < _writeBytes.Length)
        {
            _writeBytes[_writeOut] = value;
        }

        _writeOut++;
    }

    /// <summary>
    /// Type III — Read Address: the first ID field that passes its CRC is delivered as six bytes.
    /// </summary>
    async SimTask ReadAddress(ushort command, long at)
    {
        bool keepMotor = (command & 0x08) != 0;
        bool settling = (command & 0x04) != 0;

        _busy = true;
        _typeOneImage = false;
        _result = (byte)(_drive.WriteProtected ? FdcStatus.WriteProtected : 0);
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _served = -1;

        long start = keepMotor ? MotorOn(at) : await SpinUp(at);
        if (start < 0)
        {
            return;
        }

        if (settling)
        {
            start += HeadSettleTicks;
            if (!await SettleAt(start))
            {
                return;
            }
        }

        if (_drive.RevolutionTicks <= 0 || _drive.TrackLength <= 0)
        {
            return;   // no rotation, no index: the search cannot count, and nothing completes
        }

        int offset = FirstIdField(start);
        if (offset < 0)
        {
            await RecordNotFound(start, keepMotor);
            return;
        }

        // The WD1772 copies the ID's first byte (the track byte) into the Sector Register and
        // delivers a bad-CRC ID anyway with CRC ERROR set; only Read Sector refuses such a record.
        _register[SectorRegisterIndex] = _drive.TrackByte(offset + 1);
        var idFlags = _drive.FlagsAt(offset);
        if (!IdCrcOk(offset) || (idFlags & BlockFlags.CrcError) != 0)
        {
            _result |= FdcStatus.CrcError;
        }

        _transferOffset = offset + 1;          // track, side, sector, size, CRC1, CRC2
        _transferBytes = 6;
        _transferStart = NextByteInstant(offset + 1, start);

        // The six ID bytes have their instants on this track, so the end is the byte after the
        // second CRC byte, not six nominal byte times from the first.
        long end = ByteInstant(_transferOffset + _transferBytes, _transferStart) + CompletionDelayTicks;
        if (!await SettleAt(end))
        {
            return;
        }

        Complete(end, keepMotor);
    }

    // =========================================================================================
    // Type IV — Force Interrupt, and the two-branch status rule the datasheet states.
    // =========================================================================================

    async SimTask ForceInterrupt(ushort command, long at)
    {
        bool wasRunning = _busy;
        _aborted = true;              // whatever was running stops here

        if (!_busy)
        {
            // Idle branch: "the rest of the status bits are updated or cleared" and reflect a Type I
            // command. The motor bit is set and the spin-up bit cleared (measured on an STF).
            _typeOneImage = true;
            _result = 0;
        }

        // Running branch: "the Busy Status Bit is reset, and the rest of the status bits are
        // unchanged" — so _result and the image are left exactly as the interrupted command had them.
        _busy = false;

        // **The interrupted command's `h` bit decides the line** (#306). Every probe a guest times out
        // on ends here (`flopcmd` writes `FDC_IRUPT`), and the nine idle revolutions are counted from
        // this instant — otherwise an empty drive's line would never be dated at all and the spindle's
        // loop would have one edge. `h = 1` means "do not drop": the line is left exactly as it was.
        if (wasRunning && !_commandH)
        {
            DropMotor(at);
        }

        int condition = command & 0x0F;
        _forceInterruptAt = at;

        if ((condition & 0x08) != 0)
        {
            SetInterrupt(true, at);                      // $D8: interrupt immediately
        }
        else if ((condition & 0x04) != 0 && _drive.RevolutionTicks > 0)
        {
            // $D4: interrupt at every index pulse, re-armed each revolution until a new command
            // or a reset cancels it. Not SettleAt: that returns false while _aborted is set, which
            // this very branch set to stop the command that was running.
            long index = _drive.IndexAt(at);
            long next = index < 0 ? at + _drive.RevolutionTicks : index + _drive.RevolutionTicks;
            while (_drive.RevolutionTicks > 0)
            {
                if (next > Clock)
                {
                    await WaitFor(next, Channels.FloppyCommand, _commandSeq,
                        Wires.Reset, _resetSeq, default, 0, default, 0);
                }

                if (ApplyReset() || Superseded())
                {
                    return;                              // reset or a new command cancels the repeat
                }

                SetInterrupt(true, Math.Max(next, Clock));
                next += _drive.RevolutionTicks;
            }
        }
        else
        {
            SetInterrupt(false, at);                     // $D0: terminate without interrupt
        }
    }

    // =========================================================================================
    // The shared machinery: the motor, the search, the completion.
    // =========================================================================================

    /// <summary>
    /// The motor rule: with <c>h</c> = 0 and <c>MO</c> low the chip waits six revolutions before it
    /// executes the command. Returns the instant work may start, or −1 when a newer command arrived.
    /// </summary>
    async SimTask<long> SpinUp(long at)
    {
        if (_drive.RevolutionTicks <= 0)
        {
            // **Nothing rotates, but `MO` is the chip's pin and the chip asserts it.** The six-revolution
            // wait's content is the index, so it has none here — but the *line* is the controller's
            // whatever is in the drive: EmuTOS says so about its own probe ("the attempt to detect it will
            // leave the motor line on, causing drive 0 to spin until it's accessed, even if it contains a
            // diskette"), and its `flopcmd` reads the status bit to choose between its two timeouts. The
            // search that follows still cannot count and stays BUSY; #306's silence was this line never
            // rising, one `motor-on` edge that no guest ever produced.
            _motorOffTick = long.MaxValue;
            if (!_motor)
            {
                _motor = true;
                _motorOnTick = at;
                _drive.Motor(at, true);
            }

            return at;
        }

        if (!_motor)
        {
            _motor = true;
            _motorOnTick = at;
            _motorOffTick = long.MaxValue;
            _drive.Motor(at, true);

            long ready = at + SpinUpRevolutions * _drive.RevolutionTicks;
            if (!await SettleAt(ready))
            {
                return -1;
            }

            return ready;
        }

        _motorOffTick = long.MaxValue;
        return at;
    }

    /// <summary>The <c>h</c> bit's other half: keep the motor turning, so the command starts at once.</summary>
    long MotorOn(long at)
    {
        _motorOffTick = long.MaxValue;
        if (!_motor)
        {
            _motor = true;
            _motorOnTick = at;
            _drive.Motor(at, true);
        }

        return at;
    }

    /// <summary>
    /// The nine idle revolutions after a command whose <c>h</c> was clear. It is a date the idle loop
    /// sleeps on, so a command that arrives first cancels it by taking <c>_motorOffTick</c> away.
    ///
    /// <para>
    /// <b>The revolutions are on the chip's own clock</b> — 6 400 000 ticks, 200 ms at 300 rpm — and the
    /// drive's period is used only when it has one. An empty drive has none (<c>RevolutionTicks</c> 0: no
    /// media, no index), and the date is still owed: the chip counts nine *nominal* revolutions, which is
    /// the only reading that makes a force-interrupted command on an empty drive end its line (#306). The
    /// guard that returned with no date is what left <c>MO</c> up for the rest of the run.
    /// </para>
    ///
    /// <para>
    /// EmuTOS's own comment says the *pin* stays up there — "this method does not work when no diskette is
    /// present, since there are no diskette revolutions to be detected" — and it deselects after five
    /// seconds instead. That is about the drive's rotor, which is <see cref="DiskDrive.MotorOn"/>, not about
    /// the chip's clock: the pin is dated here, and a drive that is deselected (or empty) reads still.
    /// </para>
    /// </summary>
    void DropMotor(long at)
    {
        long revolution = _drive.RevolutionTicks > 0 ? _drive.RevolutionTicks : RevolutionTicks;
        _motorOffTick = at + MotorOffRevolutions * revolution;
    }

    void StopMotor(long at)
    {
        _motorOffTick = long.MaxValue;
        if (!_motor)
        {
            return;
        }

        _motor = false;
        _drive.Motor(at, false);
    }

    /// <summary>
    /// Suspends until <paramref name="instant"/> unless a newer command arrives first — or the
    /// asserting `/RESET` edge does, which cancels the command at the edge rather than at the end it
    /// was waiting for. Every wait a command suspends on goes through here, so the pin needs no
    /// second subscription and no command can outlive it.
    /// </summary>
    async SimTask<bool> SettleAt(long instant)
    {
        if (instant > Clock)
        {
            await WaitFor(instant, Channels.FloppyCommand, _commandSeq,
                Wires.Reset, _resetSeq, default, 0, default, 0);
        }

        if (ApplyReset())
        {
            return false;   // the pin cleared the command state at the edge
        }

        return !Superseded() && !_aborted;
    }

    /// <summary>
    /// True while the DRQ level a transfer published is up at <paramref name="at"/> — from the
    /// field's first byte to the instant its falling record carries (<see cref="_requestEnd"/>).
    /// DRQ is a level over the whole field, not one byte handshake: <see cref="DataRequest"/> asks
    /// whether a byte is waiting to be *taken* and reads false in the gap after a block was served
    /// and before the next byte is due, so keying a release on it left the level asserted when an
    /// abort landed in that gap (#493 — Gods' loader's Read Track abort at 0x21cca at the CPU's
    /// own clock, where the Disk kept serving the dead transfer's remaining blocks).
    /// </summary>
    bool RequestPublished(long at) =>
        _transferStart != long.MinValue && _transferBytes > 0
        && at >= _transferStart && at < _requestEnd;

    /// <summary>
    /// Drops the published transfer — its schedule, its position and DRQ — when a command is
    /// cancelled by a newer command or a Force Interrupt. The Disk's serving coroutine stops at the
    /// request's falling edge; leaving the transfer set kept the last Read Track writing its whole
    /// revolution into the caller's buffer after the game had already issued $D0.
    /// </summary>
    void CancelTransfer(long at)
    {
        if (_transferBytes <= 0 && _transferStart == long.MinValue)
        {
            return;
        }

        bool requested = RequestPublished(at);
        _transferBytes = 0;
        _transferStart = long.MinValue;
        _transferReadTicks = 0;
        _transferSchedule = null;
        _transferDataBytes = DataBytes;
        _transferOffset = 0;
        _requestEnd = long.MinValue;
        _served = -1;
        _writing = false;
        _rawTrackWrite = false;

        if (requested)
        {
            _signals?.Request(false, at);
        }
    }

    /// <summary>
    /// A command's end: BUSY falls here, the motor is scheduled to drop when <c>h</c> was clear, and
    /// <c>INTRQ</c> asserts — 24 µs after the last CRC byte for a transfer, at the last step's settle
    /// for a Type I.
    /// </summary>
    void Complete(long end, bool keepMotor)
    {
        _busy = false;
        if (keepMotor)
        {
            _motorOffTick = long.MaxValue;
        }
        else
        {
            DropMotor(end);
        }

        SetInterrupt(true, end);
    }

    /// <summary>
    /// The ID search, in one pass over the block stream. Returns true when the field and its data
    /// mark were found, with the data mark's first data byte's instant and the ID's size code. The
    /// four-revolution bound is real: a sector that is absent costs four revolutions of emulated
    /// time before RNF. The bytes the head passes inside the write-to-read inhibit (690 µs after
    /// the last <c>WG</c> false) are skipped: the data separator has not recovered, so no mark
    /// there could be trusted.
    /// <para>
    /// The data start is anchored to the revolution the ID was found in: the ID's mark sits
    /// <c>step</c> bytes past the head at <paramref name="at"/>, the data mark sits
    /// <c>(dam − offset) mod length</c> bytes after that mark on the circle, and the first data
    /// byte is one byte later. Taking only the mark's own offset (a "first instant at or after
    /// now") answers with a byte the head has passed before the ID it belongs to was reached — the
    /// arc where a head between an ID and its data mark, or across the index, reads the sector a
    /// revolution early.
    /// </para>
    /// </summary>
    bool Search(long at, int track, int sector, out int dataMark, out long dataStart, out bool deleted, out int size, out BlockFlags flags)
    {
        dataMark = -1;
        dataStart = long.MinValue;
        deleted = false;
        size = 2;
        flags = BlockFlags.None;

        if (_drive.RevolutionTicks <= 0 || _drive.TrackLength <= 0)
        {
            return false;         // no index to count revolutions with (NoDisk)
        }

        int length = _drive.TrackLength;
        int head = BytePositionAt(at);
        int window = SearchRevolutions * length;

        for (int step = 0; step < window; step++)
        {
            // The write-to-read inhibit is a ±22-byte guard, a coarse question ("has the separator
            // recovered yet?"), so the nominal 32 µs is the right estimate here and the one place
            // this file keeps the constant: it never becomes an instant a byte is read at.
            if (_readValidFrom != long.MinValue && at + (long)step * ByteTicks < _readValidFrom)
            {
                continue;
            }

            int offset = (head + step) % length;
            if (!TrackLayoutSync.IsIdamMark(_drive.TrackByte(offset)))
            {
                continue;
            }

            if (!IsSync(offset - 3, 3))
            {
                continue;
            }

            int found = _drive.TrackByte(offset + 1);
            int foundSector = _drive.TrackByte(offset + 3);
            if (!IdCrcOk(offset) || found != track || foundSector != sector)
            {
                continue;
            }

            // The data mark must follow within 43 bytes of the ID's last CRC byte in double density
            // (30 in single). A miss restarts the search — the ID is not the sector.
            int dam = DataMark(offset + 7, DataMarkWindowMfm);
            if (dam < 0)
            {
                continue;
            }

            // The descriptor's qualities, stamped on the ID and data blocks by the image loader.
            // Steem's FindID skips an ID whose descriptor says RNF and CRC both (an invalid ID,
            // `disk_stx.cpp:72`; Hatari's `NextSectorID_CRC_OK_STX` is the same rule), and an RNF
            // descriptor has no data to hand over: GetSector retries to the next matching ID
            // (`:113-116`), so this search keeps walking past it for a usable duplicate.
            var matchedFlags = _drive.FlagsAt(offset) | _drive.FlagsAt(dam);
            if ((matchedFlags & (BlockFlags.Rnf | BlockFlags.CrcError)) == (BlockFlags.Rnf | BlockFlags.CrcError)
                || (matchedFlags & BlockFlags.Rnf) != 0)
            {
                continue;
            }

            dataMark = dam;
            deleted = TrackLayoutSync.IsDeletedMark(_drive.TrackByte(dam));
            int markGap = (dam - offset + length) % length;
            dataStart = ByteInstant(head + step + markGap + 1, at);
            size = _drive.TrackByte(offset + 4);
            flags = matchedFlags;
            return true;
        }

        SearchRevolutionsSpent += SearchRevolutions;
        return false;
    }

    /// <summary>
    /// No usable ID field: the command stays BUSY for four revolutions and then reports Record Not
    /// Found. That instant is the falsifier's "a missing ID times out at four revolutions" — the
    /// search's own deadline, not a lookup miss.
    /// </summary>
    async SimTask RecordNotFound(long start, bool keepMotor)
    {
        long deadline = start + SearchRevolutions * _drive.RevolutionTicks;
        if (!await SettleAt(deadline))
        {
            return;
        }

        _result |= FdcStatus.RecordNotFound;
        Complete(deadline, keepMotor);
    }

    /// <summary>The first ID field anywhere on the track, whatever its CRC (Read Address takes it).</summary>
    int FirstIdField(long at)
    {
        int length = _drive.TrackLength;
        int head = BytePositionAt(at);
        for (int step = 0; step < length; step++)
        {
            int offset = (head + step) % length;
            if (TrackLayoutSync.IsIdamMark(_drive.TrackByte(offset)) && IsSync(offset - 3, 3))
            {
                return offset;
            }
        }

        return -1;
    }

    /// <summary>The three A1 sync bytes ahead of a mark: the raw clock-missing pattern, as bytes.</summary>
    bool IsSync(int from, int count)
    {
        for (int index = 0; index < count; index++)
        {
            if (_drive.TrackByte(Mod(from + index)) != TrackLayoutSync.Sync)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A1 A1 A1 followed by a data mark, at or after <paramref name="from"/>, within the window.</summary>
    int DataMark(int from, int window)
    {
        for (int step = 0; step <= window; step++)
        {
            int offset = Mod(from + step);
            byte mark = _drive.TrackByte(offset);
            if (TrackLayoutSync.IsDataMark(mark) && IsSync(offset - 3, 3))
            {
                return offset;
            }
        }

        return -1;
    }

    /// <summary>The ID field's CRC: A1 A1 A1 FE, track, side, sector, size.</summary>
    bool IdCrcOk(int idam)
    {
        ushort crc = Crc16(0xFFFF, _drive.TrackByte(idam - 3));
        crc = Crc16(crc, _drive.TrackByte(idam - 2));
        crc = Crc16(crc, _drive.TrackByte(idam - 1));
        crc = Crc16(crc, _drive.TrackByte(idam));
        crc = Crc16(crc, _drive.TrackByte(idam + 1));
        crc = Crc16(crc, _drive.TrackByte(idam + 2));
        crc = Crc16(crc, _drive.TrackByte(idam + 3));
        crc = Crc16(crc, _drive.TrackByte(idam + 4));

        int stored = (_drive.TrackByte(idam + 5) << 8) | _drive.TrackByte(idam + 6);
        return crc == stored;
    }

    /// <summary>The sector's CRC: A1 A1 A1, the data mark, then <paramref name="dataBytes"/> payload bytes.</summary>
    bool DataCrcOk(int dataMark, int dataBytes)
    {
        ushort crc = Crc16(0xFFFF, _drive.TrackByte(dataMark - 3));
        crc = Crc16(crc, _drive.TrackByte(dataMark - 2));
        crc = Crc16(crc, _drive.TrackByte(dataMark - 1));
        crc = Crc16(crc, _drive.TrackByte(dataMark));

        for (int index = 0; index < dataBytes; index++)
        {
            crc = Crc16(crc, _drive.TrackByte(dataMark + 1 + index));
        }

        int stored = (_drive.TrackByte(dataMark + 1 + dataBytes) << 8) | _drive.TrackByte(dataMark + 2 + dataBytes);
        return crc == stored;
    }

    /// <summary>The CRC-16/CCITT the WD1772 uses: poly $1021, initial $FFFF, no final inversion.</summary>
    static ushort Crc16(ushort crc, byte value)
    {
        crc ^= (ushort)(value << 8);
        for (int bit = 0; bit < 8; bit++)
        {
            crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }

        return crc;
    }

    /// <summary>The same accumulator over a run — the write path's A1 A1 A1 + mark + data.</summary>
    static ushort Crc16(ushort crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            crc = Crc16(crc, value);
        }

        return crc;
    }

    /// <summary>
    /// The byte offset under the head at this instant, at the track's own cadence:
    /// <c>(at − index) × TrackLength / RevolutionTicks</c> (`design/disk-drive-model.md` §4, the same
    /// expression the drive's <c>BytePosition</c> answers). Multiply first and keep the product in
    /// 64 bits: 6 400 000 × 7 368 overflows <c>int</c>.
    /// </summary>
    int BytePositionAt(long at)
    {
        long index = _drive.IndexAt(at);
        int length = _drive.TrackLength;
        long revolution = _drive.RevolutionTicks;
        if (index < 0 || length <= 0 || revolution <= 0)
        {
            return 0;
        }

        long position = (at - index) * length / revolution;
        return (int)(position % length);
    }

    /// <summary>
    /// The instant the head reaches a byte offset, at the track's own cadence:
    /// <c>index + offset × RevolutionTicks / TrackLength</c>, in the revolution the offset belongs to
    /// — the plain arithmetic, with the multiply done first so a fraction of a tick per byte never
    /// accumulates. It is deliberately <b>not</b> "the next one at or after now": an offset behind the
    /// head (a write's gate, 16 bytes before its first data byte) has an instant in the past, and the
    /// revolution to look in is the caller's question (<see cref="NextByteInstant"/> answers the
    /// search's). An offset past the track's end falls in the next revolution on its own. On the ST's
    /// 6 250-byte track this is exactly <c>index + offset × 1 024</c>; on a 6 283-byte track 1 018.6
    /// ticks a byte. Its inverse is <see cref="BytePositionAt"/>.
    /// </summary>
    long ByteInstant(int offset, long at)
    {
        long index = _drive.IndexAt(at);
        int length = _drive.TrackLength;
        long revolution = _drive.RevolutionTicks;
        if (index < 0 || length <= 0 || revolution <= 0)
        {
            return at;
        }

        return index + (long)offset * revolution / length;
    }

    /// <summary>
    /// The first instant at or after <paramref name="at"/> at which the head reaches a byte offset —
    /// <see cref="ByteInstant"/> advanced by whole revolutions. This is the search's form: a mark the
    /// head has already passed is a revolution away.
    /// </summary>
    long NextByteInstant(int offset, long at)
    {
        long revolution = _drive.RevolutionTicks;
        if (revolution <= 0)
        {
            return at;
        }

        long instant = ByteInstant(offset, at);
        while (instant < at)
        {
            instant += revolution;
        }

        return instant;
    }

    int Mod(int offset)
    {
        int length = _drive.TrackLength;
        return length <= 0 ? 0 : ((offset % length) + length) % length;
    }

    void SetInterrupt(bool asserted, long at)
    {
        if (asserted == _interrupt)
        {
            return;
        }

        _interrupt = asserted;
        if (asserted)
        {
            _interrupts++;
        }

        // INTRQ is pin 28 into the GSTMCU's NOR, and FDINT is U400's output: the level leaves the
        // part here (#125's chain, `design/crossings.md` §4). No sink = the harness's own reader.
        _signals?.Interrupt(asserted, at);
    }

    /// <summary>The rate field's four values, in the datasheet's order: 6, 12, 2, 3 ms, in 32 MHz ticks.</summary>
    static long StepRateTicks(int field) => field switch
    {
        0 => 192_000,       // 6 ms
        1 => 384_000,       // 12 ms
        2 => 64_000,        // 2 ms
        _ => 96_000         // 3 ms
    };
}

/// <summary>
/// The status register's bits (WD1772 datasheet). The two Type I bits on the left share their
/// positions with the two Type II/III bits on the right — the register's meaning is the command
/// type's, which is why <see cref="Floppy"/> keeps one image bit rather than two copies of the state.
/// </summary>
public static class FdcStatus
{
    public const byte Busy = 0x01;

    public const byte Index = 0x02;         // Type I
    public const byte DataRequest = 0x02;   // Type II/III

    public const byte Track0 = 0x04;        // Type I
    public const byte LostData = 0x04;      // Type II/III

    public const byte CrcError = 0x08;

    public const byte SeekError = 0x10;     // Type I
    public const byte RecordNotFound = 0x10; // Type II/III

    public const byte RecordType = 0x20;

    public const byte WriteProtected = 0x40;

    public const byte MotorOn = 0x80;
}

/// <summary>
/// The three marks an FDC looks for, as the block stream carries them. Gaps, sync runs and the
/// sector's own layout are the media's (#122, `design/disk-drive-model.md` §2) — the controller only
/// knows the marks and the 43-byte window, which is the whole of its MFM knowledge outside the CRC.
/// </summary>
public static class TrackLayoutSync
{
    public const byte Sync = 0xA1;

    public const byte Idam = 0xFE;

    public const byte DataMark = 0xFB;

    public const byte DeletedDataMark = 0xF8;

    /// <summary>The zero byte of the 12-byte preamble a Write Sector lays down ahead of its A1 run.</summary>
    public const byte Zero = 0x00;

    /// <summary>The first byte of gap 3, where the write gate falls — the part writes one.</summary>
    public const byte Gap = 0x4E;

    /// <summary>The WD1772 ignores an address mark's low two bits for IDAMs: $FC-$FF all read as $FE.</summary>
    public static bool IsIdamMark(byte mark) => (mark & 0xFC) == 0xFC;

    /// <summary>Data marks are $F8-$FB; the low two bits are the part's, not the marker's.</summary>
    public static bool IsDataMark(byte mark) => (mark & 0xFC) == 0xF8;

    /// <summary>Deleted data marks are $F8/$F9 (the mark's LSB is ignored by the part).</summary>
    public static bool IsDeletedMark(byte mark) => (mark & 0xFE) == 0xF8;
}

/// <summary>
/// The two levels the FDC drives into the rest of the board, for a machine that has something on the
/// other end of them. Both are levels, not edges, and neither is a per-byte event.
///
/// <para>
/// <c>DRQ</c> (pin 27) is asserted from the data field's first byte to its first CRC byte; the DMA
/// controller reads the bytes at their own instants through <see cref="Floppy.Transfer"/> and
/// <see cref="Floppy.TakeDataByte"/>, because the byte positions are arithmetic on this model and a
/// record a byte would be the per-byte wake the design forbids. <c>INTRQ</c> (pin 28) is a level
/// into the GSTMCU's NOR (`design/crossings.md` §4): the NOR's output is <c>FDINT</c> and the MFP sees
/// it on <c>I05</c>. The harness passes no sink and reads the levels and their edge counts instead.
/// </para>
/// </summary>
public interface IFdcSignals
{
    /// <summary><c>DRQ</c>: a level over the transfer, asserted for as long as data is on the bus.</summary>
    void Request(bool asserted, long instant);

    /// <summary><c>INTRQ</c>: high from a command's completion until a status read or a new command.</summary>
    void Interrupt(bool asserted, long instant);

    /// <summary>
    /// The DMA's share of `FDC_Reset(false)` (#213): status 1 (no error, count zero), mode 0, the FIFO
    /// emptied. It is **not a pin** — U300's symbol carries no reset input
    /// (`research/dma-controller-implementation.md` §3.1) — and it exists because the reference's FDC
    /// module owns the transfer and writes these registers from its own reset
    /// (`hatari/src/fdc.c:1228`). `design/emulator-limitations.md` §5.1's U300 row states which
    /// authority that follows.
    /// </summary>
    void ResetTransfer(long instant);
}

/// <summary>
/// The drive and the media, as the controller sees them: the pins it drives, the levels it reads.
///
/// <para>
/// The <b>narrow seam</b> of #121 — `STEP`, `DIRC`, `MO`, `DDEN`, `WG`, `WD` out; `RD`, `IP`,
/// `TR00`, `WPRT` in — plus the one thing no pin carries and the byte clock needs: <i>where the head
/// is</i>. A real part recovers that from `RD` and `IP` alone; our model is the byte stream
/// (`design/disk-path.md` §2), so the drive answers the byte at an offset and the instant of the
/// index, and the controller derives every position from them. #122's <c>DiskDrive</c> implements
/// this; until it lands, the harness's <c>SyntheticDrive</c> is the double.
/// </para>
/// </summary>
public interface IDiskDrive
{
    /// <summary><c>MO</c> (pin 20) — the spindle. The drive owns spin-up; the chip owns the wait.</summary>
    void Motor(long tick, bool on);

    /// <summary><c>DS0</c>/<c>DS1</c> — from PSG port A, relayed by the FDC's owner, not an FDC pin.</summary>
    void Select(long tick, bool selected);

    /// <summary>The side select, likewise the board's (PSG port A bit 0).</summary>
    void Side(long tick, bool side);

    /// <summary><c>DDEN</c> (pin 26): true = double density.</summary>
    void Density(long tick, bool doubleDensity);

    /// <summary><c>DIRC</c> (pin 17): true = toward track 0.</summary>
    void Direction(long tick, bool outwards);

    /// <summary><c>STEP</c> (pin 16): one pulse. The drive moves one track and ignores a step-out at TR00.</summary>
    void Step(long tick);

    /// <summary><c>WG</c> (pin 21) — a level. The write's bytes go to the media in one bulk call, not per pin.</summary>
    void WriteGate(long tick, bool on);

    /// <summary><c>WD</c> (pin 22) — the data level whose edges are the transitions (#127's flux).</summary>
    void WriteData(long tick, bool level);

    /// <summary>
    /// The write capability record's answer for a command's feature set (§2.3): a Write Sector asks
    /// the standard scope, a Write Track the raw one. The drive owns the profile; the chip asks.
    /// </summary>
    bool CanWrite(WriteScope scope, MediaFeature features);

    /// <summary>
    /// The Write Sector window for a sector of the track under the head — the byte range the gate
    /// covers and the two ticks it covers them at — or null when the track has no such layout.
    /// Asked at the instant the gate would open.
    /// </summary>
    WriteWindow? WindowOf(int sector, long now);

    /// <summary>
    /// A sector write, in memory: the whole window at once. <b>False</b> when the drive refused —
    /// the tab, the gate's own delays, the capability — and then not one byte changed.
    /// </summary>
    bool WriteSector(long now, WriteWindow window, ReadOnlySpan<byte> bytes);

    /// <summary>A raw track write, in memory, normalised to the revolution's byte count. False when refused.</summary>
    bool WriteTrack(long now, ReadOnlySpan<byte> bytes, MediaFeature features);

    /// <summary>
    /// The controller's own mark for a Read Sector's data transfer (#319): <c>RD</c> is a passive output the
    /// drive cannot see, so the controller tells the drive when the transfer opens and closes. A seam double
    /// with no view ignores it — the default is a no-op.
    /// </summary>
    void Reading(long tick, long until) { }

    /// <summary><c>TR00</c> (pin 23, from the drive): the head is at track 0.</summary>
    bool Track0 { get; }

    /// <summary>A diskette is in the drive — <c>WPRT</c>'s other meaning: with none, the pin reads high.</summary>
    bool Present { get; }

    /// <summary><c>WPRT</c> (pin 25, from the drive): the tab.</summary>
    bool WriteProtected { get; }

    /// <summary>The bytes under the head in one revolution — 6 250 for the ST's nine-sector track.</summary>
    int TrackLength { get; }

    /// <summary>Ticks per revolution; 0 when nothing rotates — <c>NoDisk</c> has no index at all.</summary>
    long RevolutionTicks { get; }

    /// <summary><c>IP</c> (pin 24): the instant of the last index pulse at or before this tick, or −1.</summary>
    long IndexAt(long tick);

    /// <summary>The <c>IP</c> level at this tick — the Type I status bit 1.</summary>
    bool Index(long tick);

    /// <summary><c>RD</c> (pin 19): the byte at this offset from the index, 0 when there is none.</summary>
    byte TrackByte(int offset);

    /// <summary>The STX sector's declared whole-sector read time in machine ticks, 0 = the track's own cadence.</summary>
    int SectorReadTicks(int dataMark) => 0;

    /// <summary>
    /// The STX sector's revision-2 per-16-byte timing table in raw file units (one value a 16-byte
    /// block), or null when the data block carries none. The controller applies Hatari's formula
    /// (<see cref="Floppy"/>'s timing schedule); the whole-sector <see cref="SectorReadTicks"/> is
    /// the fallback when this is null.
    /// </summary>
    ushort[]? SectorTiming(int dataMark) => null;

    /// <summary>
    /// The container's quality flags on the block the byte at this track offset belongs to, or
    /// <see cref="BlockFlags.None"/> when the media has no descriptor for it. The controller reads
    /// the matched ID block and data block here, so a <c>.stx</c> descriptor's CRC/RNF/deleted status
    /// reaches the FDC's result bits (#342).
    /// </summary>
    BlockFlags FlagsAt(int offset) => BlockFlags.None;
}
