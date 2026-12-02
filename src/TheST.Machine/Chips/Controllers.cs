namespace TheST.Machine.Chips;

/// <summary>
/// The keyboard link's chip — <c>U201</c>, the IKBD behind it, and (later) the pointer's ports: the
/// mask ROM's own program transposed into C#, one method per routine with the routine's address
/// (<c>design/input-path.md</c> §3; tickets #145 and #146).
///
/// <para>
/// <b>The part is two ACIAs and a firmware.</b> <see cref="Keyboard"/> and <see cref="Midi"/> are two
/// instances of <see cref="Acia6850"/>: the keyboard's <c>TXD</c> is the IKBD's <c>RXD</c> and its
/// <c>IRQ</c> is the chip's own <see cref="Interrupt"/> (one character on the wire is
/// <b>40 960 ticks</b> each way); MIDI's peer is nobody, which is the state of a machine with no MIDI
/// cable in it. Behind the keyboard ACIA runs the IKBD's program, kept in the ROM's own shape: the RAM
/// map's cells as fields with their addresses, the 120-cell matrix and its 120-byte table, the
/// fifteen-column walk at <b>1 408 ticks</b> a column, the two buffers with their own drop rules, the
/// clock's six BCD cells, and the command table keyed on the byte.
/// </para>
///
/// <para>
/// <b>The matrix is modelled, on the owner's instruction</b> (2026-12-01: <i>"the user must understand
/// how the keyboard works"</i>): the host closes a switch, the walk finds it at the column it drives,
/// the table names the make code, and the break is the same code with bit 7 — the firmware's own
/// polarity (<c>research/ikbd-implementation.md</c> §6.4). Hatari has no scan at all
/// (<c>ikbd.c:1743-1765</c>): this is the one row where the model deliberately goes beyond the oracle,
/// and the authority is the ROM's walk (<c>design/input-path.md</c> §5.2).
/// </para>
///
/// <para>
/// <b>The table, and the one claim it corrects.</b> The ROM's scan-code table is at <c>$F311</c>: 96
/// bytes for the twelve drive lines 4–15, indexed <c>(column − 4) × 8 + row + 1</c> (<c>$F2F7</c>'s walk,
/// and the routine's own <c>ldx #f311</c>). The first three lines are the modifier columns, decoded on
/// their own path with the masks at <c>$F1FE</c> and the codes at <c>$F206</c> (<c>CTRL $1D</c>,
/// <c>LSHIFT $2A</c>, <c>ALT $38</c>, <c>RSHIFT $36</c> — the last inside the table's first group). So
/// the 120 cells carry <b>95</b> codes, not the design's 94: 91 table bytes plus the four modifiers, and
/// that set is exactly the 95 scan codes Hatari's own key map names
/// (<c>keymap.c:Keymap_SymbolicToStScanCode_default</c> and <c>ikbd.h</c>'s <c>ST_*</c> constants).
/// <c>check-controllers</c> asserts the bijection cell by cell and quotes the correction.
/// </para>
///
/// <para>
/// <b>What it does not model, named so it is not rediscovered as a gap</b>: the 6301's instruction
/// stream (<c>$20</c>/<c>$21</c>/<c>$22</c> answer nothing — #143), the self-test's instruction count
/// (the reset answer is one character, §5.1), the pointer, the joystick, the monitoring modes and the
/// reset window's two latches (#147), and the port block (<c>$FF9200</c>… — #147's decode correction).
/// </para>
/// </summary>
public sealed class Controllers : Chip, IAciaSignals
{
    // =========================================================================================
    // The link's arithmetic. Every constant is derived, never measured: ten bits a character,
    // 640 ticks a bit at 500 kHz ÷ 1, so 40 960 at ÷64 (design §2); the column block is 44 machine
    // cycles at E = 1 MHz, so 1 408 ticks (design §5.2); the clock ticks once a second.
    // =========================================================================================

    /// <summary>Ten bits at 640 ticks a bit, ÷64 — the keyboard link's character time.</summary>
    public const long CharacterTicks = 40_960;

    /// <summary>The column block's 44 µs at 32 MHz — derived, K1 still open (design §5.2).</summary>
    public const long ColumnTicks = 1_408;

    /// <summary>The matrix: fifteen driven lines (<c>DR3</c> bits 1–7, <c>DR4</c> bits 0–7) by eight reads.</summary>
    public const int Columns = 15;

    public const int Rows = 8;

    public const int Cells = Columns * Rows;

    /// <summary>One second of the 32 MHz clock: the firmware's 1 ms output compare, counted a thousand times.</summary>
    public const long SecondTicks = 32_000_000;

    /// <summary>
    /// The two reads of a column are 10 µs apart — "tens of microseconds", the interval between two
    /// adjacent reads of the block (<c>research/ikbd-implementation.md</c> §6.3). A model value: the
    /// firmware's interval is its instruction count.
    /// </summary>
    public const int DebounceTicks = 320;

    /// <summary>The output ring: <c>$D9</c>–<c>$ED</c>, twenty-one cells, index wraps at 21.</summary>
    public const int RingCells = 21;

    /// <summary>The command buffer: <c>$CD</c>–<c>$D4</c>, <b>seven</b> usable of eight (design §4).</summary>
    public const int CommandBuffer = 7;

    /// <summary>The version byte the reset answers (<c>$F0DC</c>), <c>$F1</c> on every release after the first.</summary>
    public const byte VersionByte = 0xF1;

    /// <summary>The keyboard ACIA's <c>IRQ</c> reaches <c>GPIP4</c>, MFP source 6 (design §2 item 4).</summary>
    public const int GpipIrqBit = 4;

    // =========================================================================================
    // The 120-byte table, cell → make code, cell = column × 8 + row. Columns 1–3 are the modifier
    // columns the firmware decodes on its own path ($F1FE's masks, $F206's codes); columns 4–15 are
    // the ROM's table at $F311, 96 bytes, in its own order.
    // =========================================================================================

    static readonly byte[] Scancodes =
    [
        // column 1 — CTRL ($1D, mask $04 = bit 2)
        0x00, 0x00, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x00,
        // column 2 — LEFT SHIFT ($2A, mask $08 = bit 3)
        0x00, 0x00, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x00,
        // column 3 — ALT ($38, mask $10 = bit 4)
        0x00, 0x00, 0x00, 0x00, 0x38, 0x00, 0x00, 0x00,
        // column 4 — F1, F2, F3, RIGHT SHIFT ($36, mask $20 = bit 5), F4   (table group 0)
        0x00, 0x3B, 0x3C, 0x3D, 0x00, 0x36, 0x00, 0x3E,
        // column 5 — ESC 1 TAB Q A ISO Z F5
        0x01, 0x02, 0x0F, 0x10, 0x1E, 0x60, 0x2C, 0x3F,
        // column 6 — F6 2 W S ...
        0x03, 0x04, 0x11, 0x12, 0x1F, 0x20, 0x2D, 0x40,
        // column 7 — F7 3 E D ...
        0x05, 0x06, 0x13, 0x14, 0x21, 0x2E, 0x2F, 0x41,
        // column 8 — F8 4 R F ...
        0x07, 0x08, 0x15, 0x22, 0x23, 0x30, 0x31, 0x42,
        // column 9 — F9 5 T G ...
        0x09, 0x0A, 0x16, 0x17, 0x24, 0x25, 0x32, 0x43,
        // column 10 — F10 6 Y H SPACE ...
        0x0B, 0x0C, 0x18, 0x19, 0x26, 0x33, 0x39, 0x44,
        // column 11 — 0 - ] [ K ; CAPS HELP
        0x0D, 0x29, 0x1A, 0x1B, 0x27, 0x34, 0x3A, 0x62,
        // column 12 — BACKSPACE DEL INS \ RETURN ' / UNDO
        0x0E, 0x53, 0x52, 0x2B, 0x1C, 0x28, 0x35, 0x61,
        // column 13 — KP7 KP8 KP4 KP5 KP6 KP1 KP2 KP3 ... arrows
        0x48, 0x47, 0x4B, 0x50, 0x4D, 0x6D, 0x70, 0x63,
        // column 14 — KP. KP0 KP( KP) KP/ KP* KP+ KP-
        0x64, 0x67, 0x68, 0x6A, 0x6B, 0x6E, 0x71, 0x65,
        // column 15 — KP* KP9 KP- KP6? KP+ KP3 KP RETURN
        0x66, 0x69, 0x4A, 0x6C, 0x4E, 0x6F, 0x72, 0x00,
    ];

    readonly IGpipPins _pins;

    /// <summary>Cell for every make code the table carries — the host's inverse lookup (95 entries).</summary>
    readonly Dictionary<byte, int> _cells = [];

    /// <summary>
    /// The host's queue (design §7.1): a list on the chip, no thread and no clock. Each event is
    /// stamped with the machine's drained instant at the moment it was posted, and the scan drains it
    /// in arrival order — which is why an event posted between two passes is visible to the column
    /// whose block is running, and that is the debounce.
    /// </summary>
    readonly List<(long Instant, int Cell, bool Down)> _events = [];

    // ---- the matrix -------------------------------------------------------------------------
    readonly bool[] _closed = new bool[Cells];

    /// <summary>The stable state of each column on the previous pass — the firmware's key state ($89/$93).</summary>
    readonly byte[] _previous = new byte[Columns];

    /// <summary>The drive line, 1–15 ($8A).</summary>
    int _column = 1;

    /// <summary>The one-hot drive pattern ($8C/$8D), inverse sense: one bit low across 15 lines.</summary>
    ushort _pattern = 0x0002;

    // ---- the command buffer ($CB-$D4) --------------------------------------------------------
    readonly byte[] _buffer = new byte[CommandBuffer + 1];

    int _count;
    int _missing;
    bool _inputFull;
    int _drainLeft;
    int _dataLeft;

    /// <summary>The six BCD cells $82–$87: year, month, day, hour, minute, second.</summary>
    readonly byte[] _tod = new byte[6];

    // ---- the output ring ($D5–$ED) -----------------------------------------------------------
    readonly byte[] _ring = new byte[RingCells];

    int _ringWrite;
    int _ringRead;

    /// <summary>The free counter ($D7): 21 at empty, one less per stored cell, back up per byte sent.</summary>
    int _free = RingCells;

    // ---- the coroutine's dates and cursors ---------------------------------------------------
    long _nextColumn;
    long _nextSecond;
    long _transmitAt = long.MaxValue;
    long _commandSeq = long.MinValue;

    bool _resetWindowOpen;
    long _resetWindowClosesAt = -1;

    // ---- reported, never gated ---------------------------------------------------------------
    public long Resumes { get; private set; }
    public long ColumnsScanned { get; private set; }

    /// <summary>Passes of the fifteen-column walk — the columns divided by the matrix's width.</summary>
    public long Passes => ColumnsScanned / Columns;
    public long Debounces { get; private set; }
    public long ReceivedBytes { get; private set; }
    public long IgnoredBytes { get; private set; }
    public long RefusedBytes { get; private set; }
    public long DroppedReports { get; private set; }
    public long BytesSent { get; private set; }
    public long StuckKeyBreaks { get; private set; }
    public long Resets { get; private set; }
    public long UnknownKeys { get; private set; }
    public long Seconds { get; private set; }
    public long LastColumnAt { get; private set; } = -1;
    public long WorstColumnGap { get; private set; }
    public long BestColumnGap { get; private set; } = long.MaxValue;

    public Controllers(Engine engine, int id, string name, IGpipPins pins)
        : base(engine, id, name)
    {
        _pins = pins;
        Keyboard = new Acia6850(engine, id, "U201 ACIA", Channels.KeyboardAciaReceive, this);
        Midi = new Acia6850(engine, id + 1, "U200 MIDI ACIA", Channels.MidiAciaReceive, null);

        for (int cell = 0; cell < Cells; cell++)
        {
            byte code = Scancodes[cell];
            if (code != 0)
            {
                _cells[code] = cell;
            }
        }
    }

    /// <summary><c>U201</c>, the keyboard's ACIA (add it to the engine and launch it with this chip).</summary>
    public Acia6850 Keyboard { get; }

    /// <summary><c>U200</c>, MIDI's ACIA — the same class with no peer (§2).</summary>
    public Acia6850 Midi { get; }

    /// <summary>Starts the three coroutines: the chip's own and both parts'.</summary>
    public void Launch()
    {
        Keyboard.Launch();
        Midi.Launch();
        _ = Run();
    }

    // =========================================================================================
    // The register block. The eight-address window is `Controllers`': bit 2 picks the instance and
    // bits 1–0 go to the part, which reads bit 1 as RS and bit 0 as the byte lane — `$FFFC03` is
    // `$FFFC02`, exactly as `check-acia` asserts (ticket #145's seam).
    // =========================================================================================

    public ushort Register(int offset, ushort value, bool isWrite, long instant)
    {
        Acia6850 part = (offset & 0x04) != 0 ? Midi : Keyboard;
        return part.Register(offset & 0x03, value, isWrite, instant);
    }

    // =========================================================================================
    // The host's side: a key event closes or opens one cell, stamped with the machine's own
    // drained instant (design §7). The event's value is the cell, because closing a switch is what
    // the host does; a make code the table does not carry is counted and dropped.
    // =========================================================================================

    /// <summary>A key's make code went down at <paramref name="instant"/> — the matrix cell closes.</summary>
    public void Press(byte make, long instant) => Post(make, true, instant);

    /// <summary>The same key came up — the cell opens.</summary>
    public void Release(byte make, long instant) => Post(make, false, instant);

    void Post(byte make, bool down, long instant)
    {
        if (!_cells.TryGetValue(make, out int cell))
        {
            UnknownKeys++;
            return;
        }

        _events.Add((Math.Max(instant, Engine.MachineTime), cell, down));
    }

    /// <summary>True while a key's cell is closed — the matrix, for a check.</summary>
    public bool CellClosed(int cell) => _closed[cell];

    /// <summary>One byte of the table, cell → make code (0 where no key sits).</summary>
    public static byte Scancode(int cell) => Scancodes[cell];

    /// <summary>The cell a make code names, if the table carries it.</summary>
    public bool CellOf(byte make, out int cell) => _cells.TryGetValue(make, out cell);

    // =========================================================================================
    // IAciaSignals: the keyboard ACIA's two pins into the processor.
    // =========================================================================================

    /// <summary>
    /// The part's <c>TXD</c>: a command byte the host wrote to <c>$FFFC02</c>. It reaches the IKBD's
    /// <c>RXD</c> one character later — the ACIA calls this at the write's instant and the character
    /// takes <see cref="CharacterTicks"/> on the line — so it is appended to the command log at that
    /// date and the coroutine wakes there (<c>engine-seams.md</c>: a chip awaits a date, a bus write
    /// cannot wake it).
    /// </summary>
    public void Transmit(byte value, long instant)
        => Write(Math.Max(instant, Engine.MachineTime) + CharacterTicks, Channels.KeyboardCommand, 0xFFFF, value);

    /// <summary>
    /// The part's <c>IRQ</c> pin, open drain and active low: asserted drives <c>GPIP4</c> low. Both
    /// ACIAs share the line; MIDI's is never asserted here because its peer is nobody and the part is
    /// constructed with no signals, so this method's level is the wired-OR of the two.
    /// </summary>
    public void Interrupt(bool asserted, long instant) => _pins.DrivePin(GpipIrqBit, !asserted, instant);

    // =========================================================================================
    // The coroutine — the firmware's loop. Four wake causes, one resume: the column date, the next
    // byte's transmission date, the clock's second, and the command log (a bus write cannot wake a
    // chip that awaits a date, so the ACIA's TXD is a log the chip subscribes to). The host's key
    // events are a list on the chip, not a wake — the scan finds them at its own column. One column
    // per resume is the ticket's row 14, and it is why the wait is a single date, the minimum of the
    // three.
    // =========================================================================================

    async ValueTask Run()
    {
        _nextColumn = Clock + ColumnTicks;
        _nextSecond = Clock + SecondTicks;

        while (true)
        {
            bool worked = Work();
            if (worked)
            {
                continue;
            }

            await WaitFor(NextWake(), Channels.KeyboardCommand, _commandSeq,
                default, 0, default, 0, default, 0);

            Resumes++;
        }
    }

    long NextWake()
    {
        long wake = _nextColumn;
        if (_nextSecond < wake)
        {
            wake = _nextSecond;
        }

        if (_transmitAt < wake)
        {
            wake = _transmitAt;
        }

        return wake;
    }

    /// <summary>One pass of the loop's due work; false when nothing is due and the chip must sleep.</summary>
    bool Work()
    {
        bool worked = false;

        // The host's queue first: a command that lands at this instant sees the matrix as it is at
        // this instant — the reset's stuck-key walk would otherwise run one event behind.
        if (ApplyEvents(Clock))
        {
            worked = true;
        }

        if (DrainCommands())
        {
            worked = true;
        }

        if (Clock >= _nextSecond)
        {
            TickSecond();
            _nextSecond += SecondTicks;
            worked = true;
        }

        if (_transmitAt != long.MaxValue && Clock >= _transmitAt && RingUsed > 0)
        {
            TransmitOne();
            worked = true;
        }

        if (Clock >= _nextColumn)
        {
            ScanColumn();
            worked = true;
        }

        return worked;
    }

    // =========================================================================================
    // $FF04 — receive one byte, the SCI interrupt's routine. The buffer's counter is $CC, the
    // flags $CB: bits 0–2 parameters still missing, bit 5 input full (the abandon), bit 6 complete,
    // bit 7 a new command. The newest byte is refused at 7 (design §4).
    // =========================================================================================

    /// <summary>
    /// One byte into the command sink, at the instant it lands. The coroutine calls it from the
    /// command log; the check calls it directly to reach the buffer's bound, which the wire's own
    /// 1.28 ms a byte never reaches.
    /// </summary>
    public void ReceiveByte(byte value, long instant)
    {
        ReceivedBytes++;

        if (_inputFull)
        {
            // $FF33: the abandon drains — one byte per parameter still owed, then the buffer clears.
            if (--_drainLeft <= 0)
            {
                Abandon();
            }

            return;
        }

        if (_dataLeft > 0)
        {
            // $FBD4's data phase: the bytes are buffer cells until the loop copies them out.
            if (_count == CommandBuffer)
            {
                RefusedBytes++;
                _inputFull = true;
                _drainLeft = Math.Max(1, _dataLeft);
                return;
            }

            _buffer[_count++] = value;
            if (_dataLeft > 0)
            {
                _dataLeft--;
            }

            return;
        }

        if (_count == 0 && value == 0)
        {
            IgnoredBytes++;   // $FF0A: a $00 with no command in progress is a NOP
            return;
        }

        if (_count == CommandBuffer)
        {
            RefusedBytes++;   // $FF0D: the counter is already 7
            _inputFull = true;
            _drainLeft = Math.Max(1, _missing);
            return;
        }

        _buffer[_count++] = value;

        if (_missing > 0 && --_missing > 0)
        {
            return;
        }

        Dispatch(instant);
    }

    /// <summary>
    /// $F8D4 — the command table, keyed on the byte. The ROM dispatches on <c>(byte, count)</c>: the
    /// first byte names a routine and its total length, and the routine runs when the count reaches it
    /// (<c>$FCFE</c> "check parameter in").
    /// </summary>
    void Dispatch(long instant)
    {
        byte opcode = _buffer[0];

        if (!Total(opcode, out int total))
        {
            Abandon();   // $F916: no routine — "no command", the buffer clears
            return;
        }

        if (_count < total)
        {
            _missing = total - _count;
            return;
        }

        Execute(opcode, instant);
    }

    /// <summary>The bytes a command takes, opcode included — the ROM's own counts ($F930's table).</summary>
    static bool Total(byte opcode, out int total)
    {
        if (opcode == 0x80)
        {
            total = 2;   // $80 takes exactly one parameter, and only $01 is a reset
            return true;
        }

        if (opcode >= 0x87 && opcode <= 0x9A)
        {
            total = 1;   // the status family: the byte alone
            return true;
        }

        total = opcode switch
        {
            0x07 => 2,
            0x08 => 1,
            0x09 => 5,
            0x0A => 3,
            0x0B => 3,
            0x0C => 3,
            0x0D => 1,
            0x0E => 6,
            0x0F => 1,
            0x10 => 1,
            0x11 => 1,
            0x12 => 1,
            0x13 => 1,
            0x14 => 1,
            0x15 => 1,
            0x16 => 1,
            0x17 => 2,
            0x18 => 1,
            0x19 => 7,
            0x1A => 1,
            0x1B => 7,
            0x1C => 1,
            0x20 => 4,
            0x21 => 3,
            0x22 => 3,
            _ => 0,
        };

        return total != 0;
    }

    /// <summary>
    /// The routine a complete command reaches. Every silent set-up write of a desktop boot lands in
    /// the NOP arm — consuming its parameters is the whole reason the parser stays aligned
    /// (design §4) — and the four answers the protocol owes are the four that queue bytes.
    /// </summary>
    void Execute(byte opcode, long instant)
    {
        switch (opcode)
        {
            case 0x80:
                if (_buffer[1] == 0x01)
                {
                    ResetCommand(instant);
                }
                else
                {
                    Abandon();   // $F9A8: "no, ignore" — the byte is consumed and nothing answers
                }

                break;

            case 0x1B:
                SetClock();
                break;

            case 0x1C:
                QueueReport([0xFC, _tod[0], _tod[1], _tod[2], _tod[3], _tod[4], _tod[5]]);
                break;

            case 0x0D:
                // The absolute position: the pointer's, and #147's to fill (Sentinel's $AA–$AD).
                QueueReport([0xF7, 0, 0, 0, 0, 0]);
                break;

            case 0x16:
                // The joysticks' interrogation: $FD and one byte a stick; nothing is plugged in, so
                // the idle image is $FF each (design §8: no pad, and #147 owns the record).
                QueueReport([0xFD, 0xFF, 0xFF]);
                break;

            case 0x20:
                // Memory load: three parameters, then a data phase whose length the third names. No
                // core, so the bytes are consumed and dropped (#143) — the buffer still fills.
                _dataLeft = _buffer[3] & 0x7F;
                break;

            case 0x21:
            case 0x22:
                // Memory read and execute: silence, not a fabricated zero (design §4).
                break;

            default:
                if (opcode >= 0x87 && opcode <= 0x9A)
                {
                    QueueReport([0xF6, 0, 0, 0, 0, 0, 0, 0]);   // the status family: header + 7
                }

                break;
        }

        _count = 0;
        _missing = 0;
    }

    /// <summary>$F929 — the buffer clears after every command, complete or abandoned.</summary>
    void Abandon()
    {
        _count = 0;
        _missing = 0;
        _inputFull = false;
        _drainLeft = 0;
        _dataLeft = 0;
    }

    // =========================================================================================
    // $F00B/$F010/$F08E/$F0DC — the reset: the stuck-key walk, the key state cleared, the scan
    // restarted, and $F1 queued as the version byte. The breaks come before the version byte, which
    // is what a boot that holds a key observes (research/ikbd-implementation.md §9.7).
    // =========================================================================================

    void ResetCommand(long instant)
    {
        Resets++;
        _resetWindowOpen = true;
        _resetWindowClosesAt = -1;
        StuckKeyBreaks = 0;

        for (int column = 1; column <= Columns; column++)
        {
            for (int row = 0; row < Rows; row++)
            {
                int cell = (column - 1) * 8 + row;
                byte code = Scancodes[cell];
                if (code == 0 || !_closed[cell])
                {
                    continue;
                }

                QueueReport([(byte)(code | 0x80)]);
                StuckKeyBreaks++;
            }
        }

        Array.Clear(_previous);
        _column = 1;
        _pattern = 0x0002;
        _nextColumn = instant + ColumnTicks;
        QueueReport([VersionByte]);
    }

    /// <summary>Bytes in the command buffer ($CC's counter).</summary>
    public int BufferCount => _count;

    /// <summary>The drive pattern, one bit low over the fifteen lines ($8C/$8D).</summary>
    public ushort Pattern => _pattern;

    /// <summary>True from the reset command's consumption until its $F1 has left — the next stage's two latches use it.</summary>
    public bool ResetWindowOpen => _resetWindowOpen;

    /// <summary>The instant the last reset window closed; -1 until one has.</summary>
    public long ResetWindowClosesAt => _resetWindowClosesAt;

    // =========================================================================================
    // $F1B9/$F2D5/$F2F7 — one column, end to end: drive one line low, read DR1 twice, re-sample if
    // the two disagree, release the lines, compare with the previous pass and emit.
    // =========================================================================================

    void ScanColumn()
    {
        long start = Clock;
        ColumnsScanned++;

        if (LastColumnAt >= 0)
        {
            long gap = start - LastColumnAt;
            if (gap > WorstColumnGap)
            {
                WorstColumnGap = gap;
            }

            if (gap < BestColumnGap)
            {
                BestColumnGap = gap;
            }
        }

        LastColumnAt = start;

        // The firmware's two reads, "read DR1, read it again" (§6.3). They are 10 µs apart, and an
        // event stamped inside that window is what makes the column unstable — so the second sample
        // applies the events up to start + 10 µs without moving the chip's clock (§ADR 0008 §3: an
        // `Advance` may not carry the clock past a record the chip has not drained yet).
        byte first = Sample(_column);
        ApplyEvents(start + DebounceTicks);
        byte second = Sample(_column);

        if (first != second)
        {
            Debounces++;
            _nextColumn = start + ColumnTicks;   // re-sample this column at the next pass
            return;
        }

        byte previous = _previous[_column - 1];
        for (int row = 0; row < Rows; row++)
        {
            int bit = 1 << row;
            bool was = (previous & bit) != 0;
            bool now = (second & bit) != 0;
            if (was == now)
            {
                continue;
            }

            byte code = Scancodes[(_column - 1) * 8 + row];
            if (code == 0)
            {
                continue;
            }

            QueueReport([now ? code : (byte)(code | 0x80)]);
        }

        _previous[_column - 1] = second;
        _column = _column == Columns ? 1 : _column + 1;
        _pattern = (ushort)(1 << _column);
        _nextColumn = start + ColumnTicks;
    }

    /// <summary><c>DR1</c> at this column: the eight rows' switches, bit 0 the first row.</summary>
    byte Sample(int column)
    {
        int first = (column - 1) * 8;
        byte bits = 0;
        for (int row = 0; row < Rows; row++)
        {
            if (_closed[first + row])
            {
                bits |= (byte)(1 << row);
            }
        }

        return bits;
    }

    // =========================================================================================
    // The output ring and the transmitter. $FD34 stores a report only if it fits with one cell to
    // spare; $FD68 sends one byte whenever the SCI's TDRE is set, which on the wire is one
    // character apart.
    // =========================================================================================

    /// <summary>Cells in use: the free counter's distance from twenty-one ($D7).</summary>
    public int RingUsed => RingCells - _free;

    /// <summary>
    /// $FD34 — store a report. The test is <c>needed &gt;= free</c>: a report that does not fit with one
    /// cell to spare is dropped <b>whole</b>, never split (design §4, research §7.5). The pointer's
    /// records reach this routine in #147; the check drives it to reach the bound a byte-at-a-time link
    /// cannot.
    /// </summary>
    public bool QueueReport(ReadOnlySpan<byte> report)
    {
        if (report.Length == 0)
        {
            return false;
        }

        if (report.Length >= _free)
        {
            DroppedReports++;
            return false;
        }

        foreach (byte value in report)
        {
            _ring[_ringWrite] = value;
            _ringWrite = (_ringWrite + 1) % RingCells;
            _free--;
        }

        if (_transmitAt == long.MaxValue)
        {
            _transmitAt = Clock;
        }

        return true;
    }

    /// <summary>
    /// $FD68 — transmit one byte. It leaves the IKBD now and loads the ACIA's receive register one
    /// character later, which is where the host's poll finds it.
    /// </summary>
    void TransmitOne()
    {
        byte value = _ring[_ringRead];
        _ringRead = (_ringRead + 1) % RingCells;
        _free++;

        if (_resetWindowOpen && value == VersionByte)
        {
            // $F1 left: the window closes at the instant it does (design §5.3, ticket #146).
            _resetWindowOpen = false;
            _resetWindowClosesAt = Clock;
        }

        BytesSent++;
        _transmitAt = _free == RingCells ? long.MaxValue : Clock + CharacterTicks;

        Keyboard.Receive(value, Clock);
    }

    // =========================================================================================
    // $FD9D/$FDCE — the clock: one tick a second off the machine's own clock, the six packed-BCD
    // cells incremented with borrow, and no tick at all while the month cell is zero.
    // =========================================================================================

    void TickSecond()
    {
        Seconds++;
        if (_tod[1] == 0)
        {
            return;   // $FDB6: month zero — the firmware never starts the clock
        }

        Increment();
    }

    void Increment()
    {
        if (Bump(5, 60))
        {
            return;
        }

        if (Bump(4, 60))
        {
            return;
        }

        if (Bump(3, 24))
        {
            return;
        }

        if (Bump(2, DaysInMonth()))
        {
            return;
        }

        if (Bump(1, 13))
        {
            return;
        }

        Bump(0, 100);
    }

    /// <summary>One cell carries into the next when it reaches its limit; the cell wraps to zero.</summary>
    bool Bump(int cell, int limit)
    {
        int value = (_tod[cell] >> 4) * 10 + (_tod[cell] & 0x0F) + 1;
        if (value < limit)
        {
            _tod[cell] = ToBcd(value);
            return true;
        }

        _tod[cell] = 0;
        return false;
    }

    int DaysInMonth()
    {
        int month = (_tod[1] >> 4) * 10 + (_tod[1] & 0x0F);
        int year = (_tod[0] >> 4) * 10 + (_tod[0] & 0x0F);
        return month switch
        {
            2 => (year % 4) == 0 ? 29 : 28,
            4 or 6 or 9 or 11 => 30,
            _ => 31,
        };
    }

    static byte ToBcd(int value) => (byte)(((value / 10) << 4) | (value % 10));

    static bool IsBcd(byte value) => (value & 0x0F) <= 9 && (value >> 4) <= 9;

    /// <summary>$F95B/$FA5B — <c>$1B</c>: six cells, and a cell that is not packed BCD is ignored.</summary>
    void SetClock()
    {
        for (int cell = 0; cell < 6; cell++)
        {
            byte value = _buffer[cell + 1];
            if (IsBcd(value))
            {
                _tod[cell] = value;
            }
        }
    }

    /// <summary>One of the clock's six BCD cells: 0 year … 5 second ($82–$87).</summary>
    public byte ClockCell(int cell) => _tod[cell];

    // =========================================================================================
    // The two logs the coroutine drains.
    // =========================================================================================

    /// <summary>Takes the command bytes that have landed, in order, and runs the sink at each one's instant.</summary>
    bool DrainCommands()
    {
        ValueLog log = Engine.Log(Channels.KeyboardCommand);
        bool any = false;
        for (int index = 0; index < log.Count; index++)
        {
            Record record = log[index];
            if (record.Seq <= _commandSeq || record.Instant > Clock)
            {
                continue;
            }

            _commandSeq = record.Seq;
            ReceiveByte((byte)record.Value, record.Instant);
            any = true;
        }

        return any;
    }

    /// <summary>
    /// The host's queued events up to <paramref name="until"/>, in arrival order. The scan calls it twice:
    /// once at the column's start and once 10 µs in, which is what makes the debounce a measurement
    /// rather than a comment.
    /// </summary>
    bool ApplyEvents(long until)
    {
        bool any = false;
        while (_events.Count > 0 && _events[0].Instant <= until)
        {
            (long _, int cell, bool down) = _events[0];
            _events.RemoveAt(0);
            _closed[cell] = down;
            any = true;
        }

        return any;
    }
}
