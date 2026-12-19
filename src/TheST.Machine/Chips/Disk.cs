namespace TheST.Machine.Chips;

/// <summary>
/// The disk system as the machine sees it, and it is **two packages, not one**: the DMA controller
/// <c>U300</c> (<c>C398739-001</c>, 40 pins) with the WD1772 <c>U301</c> behind its device window, and
/// the two drives the board wires to them.
///
/// <para>
/// <b>The pin census decides the shape.</b> <c>U300</c> has sixteen data lines, one address bit
/// (<c>A1</c>), <c>R/W</c>, <c>FCS</c>, and a private 8-bit device bus with two address lines
/// (<c>CA1</c>/<c>CA2</c>) and two chip selects — no address output, no <c>DTACK</c>, no <c>BERR</c>, no
/// interrupt pin, no reset pin (`research/dma-controller-implementation.md` §3.1). It therefore
/// distinguishes exactly **two registers** (§3.5): <c>$FF8604</c> (the device window, or the sector
/// count when mode bit 4 is set) and <c>$FF8606</c> (status on a read, the mode word on a write), each
/// with its <c>A1</c> alias at <c>+8</c>. The 24-bit counter at <c>$FF8609/0B/0D</c> is the
/// **GSTMCU's** (§4.4) and lives in <see cref="SystemControlUnit"/>.
/// </para>
///
/// <para>
/// <b>The device window is not "the FDC's data register".</b> Which of the WD1772's four registers the
/// window reaches is mode bits 2:1 (<c>CA2</c>/<c>CA1</c> → the FDC's <c>A1</c>/<c>A0</c>): command and
/// status, track, sector, data. A model that re-indexed the bus address into the FDC's file put the
/// track register's address on the sector register and nothing noticed while the stub ignored its
/// index — that is the decode this chip replaces (`the-st-virtual-chips`'s "an operand a stub ignores
/// is an address map nobody tested").
/// </para>
///
/// <para>
/// <b>The direction reaches the SCU by one register decoded twice</b> — <c>$FF8606</c> bit 8, the
/// <c>$FF8260</c> precedent: U300 latches its mode word, U400 latches the direction, from the same
/// store (`design/disk-path.md` §4's correction of 2026-11-29, `design/system-control-unit.md` §14).
/// </para>
///
/// <para>
/// <b>The burst.</b> Sixteen bytes fill the FIFO and the part raises <c>RDY</c> (pin 38, active low)
/// for one burst of eight words — 32 clocks, 4 µs — and the memory controller takes the bus for it:
/// <c>RDY</c> → <c>BR</c> → grant through `U101`'s relay → <c>BGACK</c> → eight word cycles → the
/// release (#163; ADR 0019 §1–§5). 32 blocks make a sector; the count at
/// <c>$FF8604</c> (mode bit 4) decrements once per 512 bytes and stops the transfer at zero, with status
/// bit 0 reading 0 (an error) while no count is loaded — Hatari's `FDC_DMA_FIFO_Push`, verified on a real
/// STF, and Atari's own guide (`research/dma-controller-implementation.md` §4.2, §4.6).
/// </para>
///
/// <para>
/// <b>The model choices, written down</b> (they are fidelity notes, not hardware facts):
/// one FIFO plus a computed drain rather than two buffers — invisible until something measures the
/// 4 µs grant, and the part's own two-buffer shape exists only so the drain and the fill overlap
/// (§5.5); the CRC bytes are not pushed into the FIFO, so a sector is exactly 32 blocks (Hatari's read
/// loop does the same); and the FIFO's bytes are read off the controller at their own instants rather
/// than woken one at a time, because a record per byte is the per-byte wake the design forbids
/// (§3.3's "the byte handshake is the part's, the bus request is the level").
/// </para>
/// </summary>
public sealed partial class Disk : Chip, IFdcSignals, IDiskView
{
    // ---- the part's constants ---------------------------------------------------------------
    public const int BlockBytes = 16;
    public const int SectorBytes = 512;
    public const int BlocksPerSector = SectorBytes / BlockBytes;

    /// <summary>
    /// One burst's bus time: eight word cycles of four CPU clocks each — 32 clocks, **4 µs**, which
    /// is **128 ticks** on this 32 MHz timebase (31.25 ns a tick). The constant used to read `32`
    /// with a comment that called it "4 µs at 125 ns": both halves were right and the unit was
    /// wrong, so 32 ticks is 1 µs — a unit error no check could see while the burst was computed
    /// behind a silent `BR` (#163 settled it; `design/disk-path.md` §3 and `crossings.md` §5 carry
    /// the dated note). Nothing times a burst with it any more — the controller waits on the
    /// acknowledge — so it is the design's *figure*, the number the checks assert the shape against.
    /// </summary>
    public const long BurstTicks = 8 * SystemControlUnit.CycleTicks;

    // ---- the mode word's bits (`research/dma-controller-implementation.md` §4.6) -------------
    public const ushort ModeCa1 = 0x0002;          // bit 1: the FDC's A0
    public const ushort ModeCa2 = 0x0004;          // bit 2: the FDC's A1
    public const ushort ModeHdc = 0x0008;          // bit 3: HDC (1) / FDC (0)
    public const ushort ModeSectorCount = 0x0010;  // bit 4: $FF8604 is the sector count
    public const ushort ModeFdcDrq = 0x0080;       // bit 7: gate DRQ to the FDC
    public const ushort ModeWrite = 0x0100;        // bit 8: memory → device

    // ---- the status word's bits (§4.6: 1 = no error) ----------------------------------------
    public const ushort StatusNoError = 0x0001;
    public const ushort StatusCountNotZero = 0x0002;
    public const ushort StatusDataRequest = 0x0004;

    readonly Floppy _fdc;
    readonly DiskDrive[] _drives;
    readonly DriveBank _bank;
    readonly Sound _psg;
    readonly SystemControlUnit _scu;

    // ---- U300's register file ----------------------------------------------------------------
    ushort _mode;

    /// <summary>
    /// Whether the mode register has been written **since the last device-window write** — U300's
    /// strobe arming (#95, Atari's ACSI/DMA guide Ch. 3: *"it is possible to get a double strobe from
    /// the DMA chip if the DMA Mode Control Register is not written to immediately after the DMA Data
    /// Port"*). A window write clears it; the mode write sets it; a window write that arrives with it
    /// clear is pulsed twice. True at power-on, because a chip that has never been written needs no
    /// re-arm.
    /// </summary>
    bool _modeArmed = true;

    /// <summary>The strobes this chip added because the mode write was skipped (#95's D7).</summary>
    public long DoubleStrobes { get; private set; }

    /// <summary>The sector count: 8 bits, decremented once per 512 bytes (§3.3).</summary>
    int _sectorCount;

    /// <summary>Bytes still to go in the current 512-byte sector.</summary>
    int _bytesInSector = SectorBytes;

    /// <summary>Status bit 0: true = an error (no count loaded when the device asked).</summary>
    bool _dmaError;

    /// <summary>The last value on the device window — a count read answers it (`ff8604_recent_val`).</summary>
    ushort _lastWindow;

    readonly byte[] _fifo = new byte[BlockBytes];

    // ---- the coroutine's cursor --------------------------------------------------------------
    long _requestSeq = long.MinValue;

    /// <summary>The acknowledge's last record seen — the burst's end is its falling edge (#163).</summary>
    long _ackSeq = long.MinValue;

    /// <summary>The transfer already served: DRQ stays high past the last burst, so the level alone
    /// cannot tell "a new sector" from "the one just finished".</summary>
    long _servedTransfer = long.MinValue;

    /// <summary>The write transfer already filled — the read guard's mirror.</summary>
    long _servedWrite = long.MinValue;

    // ---- reported, never gated ----------------------------------------------------------------
    /// <summary>Every read of the two registers, for the witness the stub used to carry.</summary>
    public long Reads { get; private set; }

    /// <summary>Every write to the two registers — the boot's poll heuristic reads this.</summary>
    public long Writes { get; private set; }

    public long Bursts { get; private set; }

    public long SectorCountLoads { get; private set; }

    /// <summary>Bytes the part dropped because the count was zero — status bit 0's edge.</summary>
    public long Dropouts { get; private set; }

    /// <summary>Accesses inside <c>$FF8600–$FF860F</c> this part does not answer.</summary>
    public long UnbuiltAccesses { get; private set; }

    /// <summary>
    /// Every access to the ACSI face — the device window with <c>HDCS</c> asserted (<c>$FF8606</c>
    /// bit 3). The port has no device on this machine, so the count is the whole of what it does.
    /// </summary>
    public long AcsiAccesses { get; private set; }

    /// <summary>
    /// The byte an undriven device bus answers: <c>CD0–CD7</c> reach the ACSI buffer (<c>U307</c>),
    /// and with nothing on <c>J301</c> its inputs float high — the whole byte reads 1, the same
    /// "undriven reads ones" rule the window's upper half follows (§4.6). It is also what retires
    /// TOS's probe: `send_command` takes a non-zero status as a refusal and stops (`bios/acsi.c`),
    /// where a zero would read as a command the device accepted.
    /// </summary>
    public const ushort AcsiSilence = 0x00FF;

    /// <summary>
    /// Mode words that toggled the direction and reset the FIFOs and the count. **This is not the
    /// `/RESET` pin** — U300 has none; the pin's effect on the disk transfer is
    /// <see cref="ResetTransfer"/> and <see cref="Floppy.Resets"/> counts its edges.
    /// </summary>
    public long Resets { get; private set; }

    public Disk(
        Engine engine,
        int id,
        SystemControlUnit scu,
        Sound psg)
        : base(engine, id, "Disk")
    {
        _scu = scu;
        _psg = psg;
        _drives = [new DiskDrive(DriveProfile.Standard), new DiskDrive(DriveProfile.Standard)];
        _bank = new DriveBank(_drives);
        _fdc = new Floppy(engine, id, _bank, this);

        // The WD1772 is a chip with its own timeline (a command suspends to a byte's instant), so the
        // engine has to know it: a chip that holds a wake without being in the engine's list is
        // assertion 2's failure, and a date nobody scans for never fires.
        engine.Add(_fdc);
    }

    /// <summary>Drive A or B — the test loads media into them and the view reads them.</summary>
    public DiskDrive Drive(int index) => _drives[index];

    public Floppy Fdc => _fdc;

    public ushort Mode => _mode;

    public bool WriteDirection => (_mode & ModeWrite) != 0;

    public int SectorCount => _sectorCount;

    /// <summary>The count register's read side: write-only on the part, the last value here (§4.6).</summary>
    public ushort LastWindow => _lastWindow;

    /// <summary>Which drive PSG port A has selected: 0, 1, or −1 for none.</summary>
    public int SelectedDrive => _bank.Selected;

    public void Launch()
    {
        _fdc.Launch();
        _ = Run();
    }

    // =========================================================================================
    // The register block, one synchronous access at the bus cycle's instant. The SCU has already
    // decoded the address; <paramref name="offset"/> is <c>address &amp; 0x0F</c> and the part's
    // own <c>A1</c> is bit 1 of it — which is why the aliases are the addresses with the same bit 1.
    // =========================================================================================

    public ushort Register(int offset, ushort value, bool isWrite, long instant)
    {
        ApplyBoard(instant);

        if (isWrite)
        {
            Writes++;
        }
        else
        {
            Reads++;
        }

        if ((offset & 0x02) == 0)
        {
            return RegisterZero(value, isWrite, instant);
        }

        return RegisterOne(value, isWrite, instant);
    }

    ushort RegisterZero(ushort value, bool isWrite, long instant)
    {
        if ((_mode & ModeSectorCount) != 0)
        {
            if (isWrite)
            {
                _sectorCount = value & 0xFF;
                _bytesInSector = SectorBytes;
                SectorCountLoads++;
                _modeArmed = false;
            }
            // "DMA sector count can't be read back": the read answers the most recent value
            // (Hatari's comment, verified on a real STF).
            return _lastWindow;
        }

        // The device window reaches one of *two* devices: mode bit 3 asserts HDCS (the ACSI port at
        // J301) or FDCS (the WD1772 behind it) — §4.6's table, Atari's own guide. Without it the
        // ACSI probe's command bytes land on the floppy controller instead, which is exactly what
        // #140 measured: the probe's TEST UNIT READY 0x00/0x80/0xA0 bytes became Read Sector
        // commands on an empty drive, and the FDC was left BUSY by a device that was never asked.
        if ((_mode & ModeHdc) != 0)
        {
            return AcsiWindow(value, isWrite);
        }

        // the device window: which FDC register it reaches is the mode word's CA2:CA1
        int register = (_mode & (ModeCa2 | ModeCa1)) >> 1;

        // **The double strobe** (#95, D7). A window write that arrives while the mode register has
        // not been rewritten since the last one is pulsed **twice** on the die: the armed state
        // survives, and the WD1772 sees the same byte two microseconds apart. It is a read of one
        // sentence — Atari's guide — and no emulator models it; `check-disk`'s rows pin the trigger,
        // and §7.7's probe is what would narrow the width rather than falsify the fact.
        bool doubled = isWrite && !_modeArmed;

        ushort answer = _fdc.Register(register, value, isWrite, instant);
        if (doubled)
        {
            _fdc.Register(register, value, isWrite, instant);
            DoubleStrobes++;
        }

        if (isWrite)
        {
            _modeArmed = false;
        }

        _lastWindow = isWrite ? value : answer;
        return answer;
    }

    /// <summary>
    /// The ACSI face: the port with no device on it. A write is the command block's byte and goes
    /// nowhere (there is nothing to hand it to), a read answers the undriven bus. Neither raises
    /// `HDINT` (the port's own interrupt, `J301.10`), because no device asserts it — which is why
    /// TOS's ACSI probes can only end on their own time-out, and why `GPIP5` carries the floppy's
    /// interrupt alone on this machine (`*DISKINT` = NOR of the two).
    /// </summary>
    ushort AcsiWindow(ushort value, bool isWrite)
    {
        AcsiAccesses++;
        if (isWrite)
        {
            _modeArmed = false;
        }

        ushort answer = isWrite ? (ushort)0 : AcsiSilence;
        _lastWindow = isWrite ? value : answer;
        return answer;
    }

    ushort RegisterOne(ushort value, bool isWrite, long instant)
    {
        if (!isWrite)
        {
            return Status(instant);
        }

        ushort previous = _mode;
        _mode = value;
        _modeArmed = true;          // the mode write is the re-arm (#95)
        if (((previous ^ value) & ModeWrite) != 0)
        {
            // "toggling it resets the chip: FIFOs flushed, sector count cleared" (§4.6).
            Resets++;
            _sectorCount = 0;
            _bytesInSector = SectorBytes;
            _dmaError = false;
        }

        return 0;
    }

    /// <summary>
    /// The status word: bit 0 no-error, bit 1 count-not-zero, bit 2 the device's request line, and the
    /// unused bits 3–15 read back the latest device-window value — Atari's guide for 0–2, Hatari's
    /// real-STF note for the rest (§4.6).
    /// </summary>
    public ushort Status(long instant)
    {
        ushort status = 0;
        if (!_dmaError)
        {
            status |= StatusNoError;
        }

        if (_sectorCount != 0)
        {
            status |= StatusCountNotZero;
        }

        // Bit 2 is the *selected* device's request line: FDRQ from the WD1772 while FDCS is
        // asserted, HDRQ from the ACSI port while HDCS is. Nothing drives HDRQ on this machine, so
        // the bit is clear in the ACSI window even while a floppy transfer runs (`design §4.6`).
        if ((_mode & ModeHdc) == 0 && _fdc.DataRequest(instant))
        {
            status |= StatusDataRequest;
        }

        return (ushort)(status | (_lastWindow & 0xFFF8));
    }

    /// <summary>
    /// The disk transfer's state after the controller's `/RESET` (#213) — status 1 (no error, sector
    /// count zero), mode 0, the FIFO emptied and the transfer's cursors dropped, which is the whole of
    /// `FDC_Reset(false)`'s DMA half (`hatari/src/fdc.c:1228`).
    ///
    /// <para>
    /// <b>U300 has no reset pin</b> (`research/dma-controller-implementation.md` §3.1), so this clear is
    /// the **reference's, not the board's**: Hatari's FDC module owns the transfer and writes these
    /// registers itself. The call arrives from <see cref="Floppy.ResetRegisters"/> — the MFP → System
    /// Control Unit seam's shape (`SetMfpInterrupt`), because a chip writing another chip's registers is
    /// a decision and not an accident — and `design/emulator-limitations.md` §5.1's U300 row carries the
    /// sentence: a `RESET` mid-transfer leaves the guest the reference's machine, not the pin's.
    /// </para>
    ///
    /// <para>
    /// Two registers deliberately stay: the device window's last value (<c>ff8604_recent_val</c> is
    /// cleared only on a *cold* reset in the reference) and the mode-write arming (#95's double strobe),
    /// which tracks the guest's own stores to `$FF8606` — the reset is not one.
    /// </para>
    /// </summary>
    public void ResetTransfer(long instant)
    {
        _ = instant;
        _mode = 0;
        _sectorCount = 0;
        _bytesInSector = SectorBytes;
        _dmaError = false;
        Array.Clear(_fifo);
        _servedTransfer = long.MinValue;
        _servedWrite = long.MinValue;
    }

    // =========================================================================================
    // The board's lines. Side select and the two drive selects are PSG port A's, not the FDC's pins
    // (`research/standard-parts-implementation.md` §6.1: IOA0 side, IOA1 drive 0, IOA2 drive 1, all
    // active low); the FDC drives MO/STEP/DIRC/WD/WG/DDEN to the selected drive only. Sampling them
    // before every register access is what a level means: the levels that are true when the chip's
    // data register is written are the ones its command acts on.
    // =========================================================================================

    /// <summary>
    /// Reads the board's select lines and applies them: the two drives' own <c>DS0</c>/<c>DS1</c>, the
    /// side line (one wire to both connectors), and the controller's view of them. Called before every
    /// register access, and by the System Control Unit on every PSG port write — the lines change when
    /// the port does, not when the controller is next addressed.
    /// </summary>
    public void ApplyBoard(long instant)
    {
        byte port = _psg.PortA;
        int selected = (port & 0x02) == 0 ? 0 : (port & 0x04) == 0 ? 1 : -1;

        if (selected != _bank.Selected)
        {
            _bank.Selected = selected;
            Anchor(Channels.Register, (ushort)(0x8600 | (selected < 0 ? 0x0F : selected)));
        }

        for (int index = 0; index < _drives.Length; index++)
        {
            _drives[index].Select(instant, index == selected);   // DS0/DS1 reach their own drive only
        }

        _fdc.SelectDrive(instant, selected >= 0);
        // IOA0 is the side select and it is **active low**: bit 0 high is side 0, bit 0 low is
        // side 1. Two primary sources agree and the machine read the other way until #127:
        // EmuTOS's `convert_drive_and_side` starts from 0x07 (`side 0`) and clears bit 0 for
        // side 1 (`roms/emutos-1.4/src/bios/floppy.c`), and Hatari's `FDC_SetDriveSide` computes
        // `Side = (~io_porta_new) & 0x01` (`hatari/src/fdc.c`). With the polarity inverted every
        // in-machine read of side 0 landed on side 1 — measured by the boot's boot-sector read:
        // TOS asked for track 0 sector 1 side 0 sixteen times and the controller answered the
        // zeros of side 1, so the checksum could never pass.
        _fdc.SelectSide(instant, (port & 0x01) == 0);
        _fdc.SelectDensity(instant, true);      // the ST's drives are double density only
    }

    // =========================================================================================
    // The controller's two levels into the board. DRQ goes to the DMA (this chip, which is why it is
    // a callback and not a wire: the FIFO fill is this part's own business); INTRQ is pin 28 into the
    // GSTMCU's NOR, and its output FDINT is the MFP's I05 (GPIP bit 5, source 7).
    // =========================================================================================

    /// <summary>
    /// <c>DRQ</c>: the level the FIFO fill is clocked by. Appended as the <c>FDRQ</c> crossing
    /// (driver WD1772, receiver U300, `design/crossings.md` §4) — two records a transfer, not one per byte.
    /// </summary>
    public void Request(bool asserted, long instant)
        => Write(instant, Wires.FloppyRequest, 0xFFFF, (ushort)(asserted ? 1 : 0));

    /// <summary>
    /// <c>INTRQ</c> (pin 28) into the GSTMCU's NOR, appended as the <c>FDINT</c> crossing — active low,
    /// which is the level a program polling <c>GPIP</c> bit 5 sees.
    ///
    /// <para>
    /// <b>The MFP side is wired since #140, and it needed both halves under it.</b> Wired alone (#125,
    /// #137) the line put TOS's drive probe in a 4-second retry loop and the desktop never arrived:
    /// <c>GPIP5</c> is shared with the ACSI port's <c>HDINT</c>, and the probe's command bytes were
    /// reaching this controller instead of the port — an empty drive's command then hung BUSY for ever
    /// and the probe read the floppy's completion as the hard disk's answer. With the ACSI face
    /// (<see cref="AcsiSilence"/>) and the port's read-multiplexer in place the level is honest: the
    /// FDC's completion is the floppy's, the port answers its own silence, and the boot reaches the
    /// desktop with no command dropped.
    /// </para>
    /// </summary>
    public void Interrupt(bool asserted, long instant)
        => Write(instant, Wires.FloppyDone, 0xFFFF, (ushort)(asserted ? 0 : 1));

    // =========================================================================================
    // The burst. One wake per sixteen bytes: the FDC's byte positions are arithmetic, so the block's
    // last byte's instant is the only date the FIFO needs, and RDY is the four microseconds after it.
    // =========================================================================================

    async SimTask Run()
    {
        while (true)
        {
            bool live = ReadRequestLevel();
            if (live)
            {
                if (_fdc.Transfer is { Bytes: > 0 } read && read.Start != _servedTransfer)
                {
                    await Serve();
                }
                else if (_fdc.WriteTransfer is { Bytes: > 0 } write && write.Start != _servedWrite)
                {
                    await Supply();
                }
            }

            // Always suspend on the wire, never loop: a served transfer's DRQ stays high until the
            // field ends, and re-testing the level would spin (the engine's assertion 2 found it).
            await WaitFor(long.MaxValue, Wires.FloppyRequest, _requestSeq);
        }
    }

    /// <summary>Takes every <c>FDRQ</c> record at or before this chip's clock, and answers its level.</summary>
    bool ReadRequestLevel()
    {
        ValueLog log = Engine.Log(Wires.FloppyRequest);
        bool live = false;
        for (int index = log.IndexAfter(_requestSeq); index >= 0 && index < log.Count; index = log.IndexAfter(_requestSeq))
        {
            Record record = log[index];
            if (record.Instant > Clock)
            {
                break;
            }

            _requestSeq = record.Seq;
            live = (record.Value & 0x0001) != 0;
        }

        return live;
    }

    async SimTask Serve()
    {
        if (_fdc.Transfer is not { } transfer || transfer.Start == _servedTransfer)
        {
            return;
        }

        _servedTransfer = transfer.Start;
        int blocks = (transfer.Bytes + BlockBytes - 1) / BlockBytes;

        // the FIFO is published for the whole transfer: the memory controller's two extra wakes are
        // armed once here and withdrawn at the end, never per block (`SystemControlUnit.ArmBurst`)
        _scu.ArmBurst(_fifo);
        try
        {
            for (int block = 0; block < blocks; block++)
            {
                int first = block * BlockBytes;
                int count = Math.Min(BlockBytes, transfer.Bytes - first);
                long flushAt = _fdc.DataByteInstant(first + count - 1);
                if (Clock < flushAt)
                {
                    await WaitFor(flushAt, Wires.FloppyRequest, _requestSeq);
                    if (Clock < flushAt)
                    {
                        return;      // a released DRQ resumed us first: the command was abandoned
                    }
                }

                for (int index = 0; index < count; index++)
                {
                    _fifo[index] = _fdc.TakeDataByte(_fdc.DataByteInstant(first + index));
                }

                for (int index = count; index < BlockBytes; index++)
                {
                    _fifo[index] = 0;      // a partial tail block's padding is not part of the transfer
                }

                await Flush(count);
            }
        }
        finally
        {
            _scu.DisarmBurst();
        }
    }

    /// <summary>
    /// One block to the memory controller, as the board does it (#163): <c>RDY</c> asks, the System
    /// Control Unit relays the request into <c>BR</c>, the CPU grants, the grant comes back through
    /// `U101`'s relay, the acknowledge is taken, eight word cycles move the sixteen bytes, and the
    /// acknowledge falls. **The end of the burst is the acknowledge's release**, not a constant: the
    /// controller waits on the crossing the way it waits on its own byte clock, and releases `RDY`
    /// where the bus came back.
    /// </summary>
    async SimTask Flush(int bytes = BlockBytes)
    {
        if (_sectorCount == 0)
        {
            // "data can be lost if FDC_DMA.SectorCount=0" — the part sets its error bit and drops the
            // block (Hatari's FDC_DMA_FIFO_Push, verified on a real STF). A dropout is decided
            // **before** any bus work: it must never become a grant with no data.
            _dmaError = true;
            Dropouts++;
            return;
        }

        _dmaError = false;
        _scu.ArmBurst(_fifo, bytes);
        Write(Clock, Wires.DiskReady, 0xFFFF, 0x0000);
        await BurstDone();
        Write(Clock, Wires.DiskReady, 0xFFFF, 0x0001);
        Bursts++;

        CountBlock(bytes);
    }

    /// <summary>
    /// The burst's end: the acknowledge's falling edge, which is the crossing that returns the bus.
    /// A wire wait and not a date — the burst's span is the design's 4 µs only because eight bus
    /// cycles are 128 ticks, and a controller that timed it instead of watching it would keep
    /// writing after a bus error.
    /// </summary>
    async SimTask BurstDone()
    {
        _ackSeq = LastSeq(Wires.Bgack);

        while (true)
        {
            ValueLog ack = Engine.Log(Wires.Bgack);
            int at = ack.IndexAtOrBefore(Clock);
            if (at >= 0 && ack[at].Seq > _ackSeq)
            {
                _ackSeq = ack[at].Seq;
                if ((ack[at].Value & 0x0001) == 0)
                {
                    return;      // released: the master has given the bus back
                }
            }

            await WaitFor(long.MaxValue, Wires.Bgack, _ackSeq);
        }
    }

    long LastSeq(Channel wire)
    {
        ValueLog log = Engine.Log(wire);
        return log.Count > 0 ? log[^1].Seq : long.MinValue;
    }

    /// <summary>
    /// The write direction: the same burst, pulled *from* memory instead of pushed to it. The FDC
    /// asks for each block (its <c>DRQ</c>, the read's inverted), this chip loads sixteen bytes
    /// through the System Control Unit and hands them to the controller's data register at the
    /// byte clock's own instants — the one place the model's two clocks meet.
    ///
    /// <para>
    /// <b>One FIFO, not the part's two</b> (the recorded model choice, §5.5): a real DMA prefills
    /// 16 bytes and refills the second buffer while the first drains. This model pulls the block at
    /// the instant its last byte is due, which is invisible in the stream — the media receives the
    /// same bytes at the same instants — and is where the two-buffer grant would be measured.
    /// </para>
    /// </summary>
    async SimTask Supply()
    {
        if (_fdc.WriteTransfer is not { } transfer || transfer.Start == _servedWrite)
        {
            return;
        }

        _servedWrite = transfer.Start;
        int blocks = (transfer.Bytes + BlockBytes - 1) / BlockBytes;

        _scu.ArmBurst(_fifo);
        try
        {
            for (int block = 0; block < blocks; block++)
            {
                int first = block * BlockBytes;
                int count = Math.Min(BlockBytes, transfer.Bytes - first);
                long flushAt = _fdc.DataByteInstant(first + count - 1);
                if (Clock < flushAt)
                {
                    await WaitFor(flushAt, Wires.FloppyRequest, _requestSeq);
                    if (Clock < flushAt)
                    {
                        return;      // a released DRQ resumed us first: the command was abandoned
                    }
                }

                if (_fdc.WriteTransfer?.Start != transfer.Start)
                {
                    return;          // a force interrupt ended the command mid-sector
                }

                await SupplyBlock(first, count);
            }
        }
        finally
        {
            _scu.DisarmBurst();
        }
    }

    /// <summary>One block *from* memory to the controller's data register, byte by byte at its instants.</summary>
    async SimTask SupplyBlock(int first, int count = BlockBytes)
    {
        if (_sectorCount == 0)
        {
            // The DMA is off: the part writes zeroes and the block is lost (the read's dropout, mirrored).
            _dmaError = true;
            Dropouts++;
            return;
        }

        _dmaError = false;
        _scu.ArmBurst(_fifo, count);
        Write(Clock, Wires.DiskReady, 0xFFFF, 0x0000);
        await BurstDone();
        Write(Clock, Wires.DiskReady, 0xFFFF, 0x0001);
        Bursts++;

        // the words the burst loaded, handed to the controller at the byte clock's own instants
        for (int index = 0; index < count; index++)
        {
            byte value = _fifo[index];
            _fdc.Register(Floppy.DataRegister, value, true, _fdc.DataByteInstant(first + index));
        }

        CountBlock(count);
    }

    /// <summary>The sector count's one decrement, once per 512 bytes — the same in both directions.</summary>
    void CountBlock(int bytes = BlockBytes)
    {
        _bytesInSector -= bytes;
        if (_bytesInSector <= 0)
        {
            _sectorCount--;
            _bytesInSector = SectorBytes;
        }
    }

    /// <summary>
    /// The two drives behind one controller: <c>U301</c> is a single WD1772 and the board's PSG selects
    /// which drive's electronics answer it (`design/disk-path.md` §5). The bank routes the part's pins
    /// to the selected drive and answers the **released** levels when none is selected — `RD` idles
    /// high, `IP`/`TR00`/`WPRT` are undriven, and nothing rotates.
    /// </summary>
    sealed class DriveBank(DiskDrive[] drives) : IDiskDrive
    {
        public int Selected { get; set; } = -1;

        DiskDrive? Current => Selected >= 0 ? drives[Selected] : null;

        /// <summary>
        /// <c>MO</c> is <b>the line's</b>, not the selected drive's: U301 pin 20 leaves the controller for
        /// both connectors — `J303`'s 34-pin bus and the internal `J306` DIN (<c>design/board-inventory.md</c>
        /// §5) — so every attached drive spins whether or not the board has selected it, and both drive
        /// views are that one level. Handing it to <c>Current</c> alone let the two drives' copies disagree
        /// (#305: the bar read one lamp lit and the other dark on a machine with one line), and a motor
        /// stop that landed while the select had moved left the other drive's copy up for ever.
        /// </summary>
        public void Motor(long tick, bool on)
        {
            foreach (DiskDrive drive in drives)
            {
                drive.Motor(tick, on);
            }
        }

        public void Select(long tick, bool selected) => _ = (tick, selected);

        public void Side(long tick, bool side)
        {
            foreach (DiskDrive drive in drives)
            {
                drive.Side(tick, side);      // one line to both connectors
            }
        }

        public void Density(long tick, bool doubleDensity)
        {
            foreach (DiskDrive drive in drives)
            {
                drive.Density(tick, doubleDensity);
            }
        }

        public void Direction(long tick, bool outwards) => Current?.Direction(tick, outwards);

        public void Step(long tick) => Current?.Step(tick);

        public void WriteGate(long tick, bool on) => Current?.WriteGate(tick, on);

        public void WriteData(long tick, bool level) => Current?.WriteData(tick, level);

        public bool CanWrite(WriteScope scope, MediaFeature features) => Current?.CanWrite(scope, features) ?? false;

        public WriteWindow? WindowOf(int sector, long now) => Current?.WindowOf(sector, now);

        public bool WriteSector(long now, WriteWindow window, ReadOnlySpan<byte> bytes)
            => Current?.WriteSector(now, window, bytes) ?? false;

        public bool WriteTrack(long now, ReadOnlySpan<byte> bytes, MediaFeature features)
            => Current?.WriteTrack(now, bytes, features) ?? false;

        public void Reading(long tick, long until) => Current?.Reading(tick, until);

        public bool Track0 => Current?.Track0 ?? false;

        public bool Present => Current?.Present ?? false;

        public bool WriteProtected => Current?.WriteProtected ?? false;

        public int TrackLength => Current?.TrackLength ?? 0;

        public long RevolutionTicks => Current?.RevolutionTicks ?? 0;

        public long IndexAt(long tick) => Current?.IndexAt(tick) ?? -1;

        public bool Index(long tick) => Current?.Index(tick) ?? false;

        public byte TrackByte(int offset) => Current?.TrackByte(offset) ?? 0xFF;

        public int SectorReadTicks(int dataMark) => Current?.SectorReadTicks(dataMark) ?? 0;

        public ushort[]? SectorTiming(int dataMark) => Current?.SectorTiming(dataMark);

        public BlockFlags FlagsAt(int offset) => Current?.FlagsAt(offset) ?? BlockFlags.None;
    }
}
