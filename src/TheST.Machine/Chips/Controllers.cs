using System.Collections.Immutable;

namespace TheST.Machine.Chips;

/// <summary>
/// The keyboard link's chip — <c>U201</c>, the IKBD behind it, and (later) the pointer's ports: the
/// mask ROM's own program transposed into C#, one method per routine with the routine's address
/// (<c>design/input-path.md</c> §3; tickets #145 and #146).
///
/// <para>
/// <b>The part is two ACIAs and a firmware.</b> <see cref="Keyboard"/> and <see cref="Midi"/> are two
/// instances of <see cref="Acia6850"/>: the keyboard's <c>TXD</c> is the IKBD's <c>RXD</c> and its
/// <c>IRQ</c> is the chip's own <see cref="Interrupt"/>, and the keyboard link's character time is the
/// ACIA's programmed divisor — <b>40 960 ticks at ÷64, 10 240 at ÷16, 640 at ÷1</b> (8N1), each way.
/// MIDI's peer is nobody, which is the state of a machine with no MIDI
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
/// <b>The pointer and the stick are lines, not counts</b> (owner's instruction, 2026-12-01: <i>"same for
/// mouse and joysticks : we must write code that reflects the real hardware"</i>). The host offers counts;
/// the model holds the port's four direction lines, and <b>the scan advances each axis's pair one state a
/// column</b> along the Gray walk <c>00 → 01 → 11 → 10</c> — the decoder takes +1 forward, −1 back, and
/// reads a two-state jump as a lost count rather than as motion (§5.2). The accumulator is the record's
/// delta; the threshold (<c>$0B</c>, default 1,1) or a button change builds the <c>$F8</c> record, and a
/// delta beyond ±127 is split before the ring. The stick is the same four pins read after the column has
/// released them (<c>DR2 = $FE</c> reselects the 74LS244), so a switch or trigger change is reported at
/// the pass that read it. This is the second row where the model goes beyond the oracle: Hatari has no
/// quadrature pair and accumulates deltas in its own fields (<c>IKBD_SendRelMousePacket</c>).
/// </para>
///
/// <para>
/// <b>What it does not model, named so it is not rediscovered as a gap</b>: the 6301's instruction
/// stream (<c>$20</c>/<c>$21</c>/<c>$22</c> answer nothing — #143), the self-test's instruction count
/// (the reset answer is one character, §5.1), the pads and the pen (§8's scope ruling: their registers
/// decode and answer the empty port, and no host path feeds them), the mouse's ball and slotted wheels
/// (the host's counts <i>are</i> the ball, ADR 0017 §3.4) and the absolute-position mode's
/// position (<c>$09</c> stores the limits and sets the mode flag, <c>$0C</c>/<c>$0E</c> consume and
/// drop — no internal position is kept; the status family answers the stored parameters).
/// </para>
/// </summary>
public sealed partial class Controllers : Chip, IAciaSignals, IControllersView
{
    // =========================================================================================
    // The link's arithmetic. Every constant is derived, never measured: ten bits a character,
    // 640 ticks a bit at 500 kHz ÷ 1, so 40 960 at ÷64 (design §2); the column block is 44 machine
    // cycles at E = 1 MHz, so 1 408 ticks (design §5.2); the clock ticks once a second.
    // =========================================================================================

    /// <summary>
    /// Ticks of a ÷64, 8N1 character at 640 ticks a bit — the keyboard link's nominal character time.
    /// The wire's own time is <see cref="Acia6850.CharacterTicks"/>, which follows the programmed
    /// divisor (40 960 at ÷64, 10 240 at ÷16, 640 at ÷1) and the word-select frame.
    /// </summary>
    public const long CharacterTicks = 40_960;

    /// <summary>
    /// The reset window: the boot ROM's own timer, 502 000 CPU cycles at 8 MHz
    /// (<c>hatari/src/ikbd.c:108</c> <c>IKBD_RESET_CYCLES</c>) — 62.75 ms, or 4 ticks a clock. It is
    /// both the window's length and the greeting's date: the handler that ends it is the one that
    /// sends <c>$F1</c> (<c>:637-651</c>), so the model's window and its version byte share one
    /// instant (§5.3's K4, settled by #238).
    /// </summary>
    public const long ResetWindowTicks = 502_000 * 4;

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

    /// <summary>The pointer's two axes: 0 is X (LEFT/RIGHT), 1 is Y (UP/DOWN) (design §5.2).</summary>
    public const int Axes = 2;

    /// <summary>The port's four direction switches, in the record's own bit order: up, down, left, right.</summary>
    public const int Up = 0x01;
    public const int Down = 0x02;
    public const int Left = 0x04;
    public const int Right = 0x08;

    /// <summary>The stick's trigger is bit 7 of its record (<c>%x000yyyy</c>, research §5.3).</summary>
    public const byte Trigger = 0x80;

    /// <summary>Port 1's two-byte event header: <c>$FE</c> is port 0, <c>$FF</c> port 1 (research §5.1).</summary>
    public const byte Stick0Header = 0xFE;
    public const byte Stick1Header = 0xFF;

    /// <summary>The relative mouse record's header; its low two bits are right (bit 0) and left (bit 1).</summary>
    public const byte MouseHeader = 0xF8;

    // ---- the port block's idle answers (design §8) -------------------------------------------

    /// <summary>
    /// <c>$FF9200</c>/<c>$FF9202</c> with nothing plugged in: every fire bit released and no DIP switch
    /// set — the word <c>Hatari</c> builds for an STE with no pad (<c>joy.c:403-417</c>, <c>nData = 0xFF</c>
    /// then <c>DIP = 0xFF</c>).
    /// </summary>
    public const ushort PadIdleWord = 0xFFFF;

    /// <summary>
    /// The pads' analogue positions with nothing plugged in: Hatari's own neutral,
    /// <c>STE_JOY_ANALOG_MID_VALUE</c> = <c>$24</c> (<c>joy.c:32</c>, the default of
    /// <c>Joy_GetStickAnalogData</c> at <c>:630</c>). A defined constant, never a conversion — G5.
    /// </summary>
    public const byte PadAnalogIdle = 0x24;

    /// <summary>The pen's two coordinates with no pen: <c>$0000</c> (<c>joy.c:585-599</c>, "Lightpen is not supported").</summary>
    public const ushort PenIdleWord = 0x0000;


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

    // ---- the pointer (port 0): two quadrature pairs on DR4's low four bits -------------------
    /// <summary>
    /// The host's counts, in arrival order (design §7.1's queue — a count is not a cell). Each entry
    /// carries the two button levels as they were at that instant, because a press is what builds a
    /// record with no motion in it.
    /// </summary>
    readonly List<(long Instant, int Dx, int Dy, bool Left, bool Right)> _pointerEvents = [];

    /// <summary>
    /// The two ports' switches and triggers in arrival order — the sticks' queue, drained by the same
    /// pass (<c>$FE</c> for port 0, <c>$FF</c> for port 1, #311).
    /// </summary>
    readonly List<(long Instant, int Port, int Levels, bool Trigger)> _stickEvents = [];

    /// <summary>The counts each axis still owes the port — the queue the scan drains a state at a time.</summary>
    readonly int[] _pending = new int[Axes];

    /// <summary>The pair's state on the Gray walk, per axis: 0 = 00, 1 = 01, 2 = 11, 3 = 10.</summary>
    readonly int[] _phase = new int[Axes];

    /// <summary>What the decoder has counted, per axis — the record's raw delta, before the ±127 split.</summary>
    readonly int[] _decoded = new int[Axes];

    /// <summary><c>$0B</c>'s two bytes: the count an axis needs before a record is built (default 1,1).</summary>
    readonly int[] _threshold = [1, 1];

    /// <summary><c>$10</c>'s default sense: the record's Y grows downward, as the host's does; <c>$0F</c> is −1.</summary>
    int _yOrigin = 1;

    /// <summary>True while state-0 is scanned as a mouse (<c>$08</c>); <c>$12</c>/<c>$14</c> clear it (§5.2).</summary>
    bool _mouseOn = true;

    /// <summary>
    /// The mouse mode setters' stored parameters, at the ROM's own cells: <c>$B4</c> the button
    /// action (<c>$07</c>), <c>$AA</c>/<c>$AC</c> the absolute-mode limits (<c>$09</c>), <c>$AE</c>/<c>$AF</c>
    /// the keycode deltas (<c>$0A</c>), <c>$B2</c>/<c>$B3</c> the scale (<c>$0C</c>). Defaults from the
    /// ROM's boot state (Hatari <c>ikbd.c:566-571</c>): action 0, limits 0, keycode deltas 1,1, scale 0,0.
    /// The status family's <c>$88</c>–<c>$8C</c> answers them back.
    /// </summary>
    int _mouseAction;
    int _maxX;
    int _maxY;
    int _keyDeltaX = 1;
    int _keyDeltaY = 1;
    int _scaleX;
    int _scaleY;

    /// <summary><c>$09</c>'s absolute mode flag (<c>$C9</c> bit 5): <c>$0D</c> answers only while it and the mouse are on.</summary>
    bool _absoluteMode;

    /// <summary><c>$0A</c>'s keycode (cursor) mode flag; the status <c>$88</c>/<c>$89</c>/<c>$8A</c> reply reports <c>0A</c> for it.</summary>
    bool _keycodeMode;

    /// <summary>The two buttons as the lines carry them now: bit 0 right, bit 1 left.</summary>
    int _buttons;

    /// <summary>The low two bits of the last header queued (<c>$C1</c>) — a button change is the trigger.</summary>
    int _reportedButtons;

    // ---- the sticks (two ports): four switches and a trigger each (#311) ----------------------
    /// <summary>Port 1's switches, one bit each (up, down, left, right), 1 = closed.</summary>
    int _stick;

    /// <summary>Port 1's trigger — the same DR2 line as the mouse's right button (§5.2's table).</summary>
    bool _trigger;

    /// <summary>Port 0's switches, one bit each (up, down, left, right), 1 = closed (#311).</summary>
    int _stick0;

    /// <summary>Port 0's trigger — DR2's bit 1, the line the mouse's left button shares.</summary>
    bool _trigger0;

    /// <summary>The level the event path last queued — <c>$A4</c>, cleared to 0 by <c>$14</c> and the reset.</summary>
    int _reportedStick;
    bool _reportedTrigger;

    /// <summary>Port 0's two reported levels — the same two cells, one port further down (<c>$A6</c>).</summary>
    int _reportedStick0;
    bool _reportedTrigger0;

    /// <summary><c>$14</c>'s event mode is the default; <c>$15</c>–<c>$18</c>/<c>$1A</c> replace it.</summary>
    StickMode _stickMode = StickMode.Events;

    /// <summary><c>$17</c>'s date: the next monitored pair, in hundredths of a second (<c>rate × 320 000</c>).</summary>
    long _monitorAt = long.MaxValue;
    long _monitorTicks;

    /// <summary><c>$18</c>: eight samples of the trigger a byte, one every <c>CharacterTicks / 8</c>.</summary>
    long _fireAt = long.MaxValue;
    int _fireSample;
    int _fireBits;

    // ---- the reset window's two latches (§5.3) ----------------------------------------------
    /// <summary><c>$08</c> inside the window: the mouse was enabled during the reset.</summary>
    bool _mouseEnabledInWindow;

    /// <summary><c>$12</c>/<c>$1A</c> inside it, and the both-disabled rule that re-enables them.</summary>
    bool _mouseDisabled;
    bool _stickDisabled;
    bool _bothReporting;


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
    /// <summary>
    /// The instant the transmitter may start its next byte: one character after the last one began,
    /// because the line carries one byte at a time. It is the firmware's <c>TDRE</c> wait, and it is
    /// what keeps a burst's first byte off a character still in flight (row 20 measures it).
    /// </summary>
    long _transmitAt;
    long _commandSeq = long.MinValue;

    /// <summary><c>$13</c> PAUSE OUTPUT / <c>$11</c> RESUME (<c>$CB</c> bit 3): the transmitter waits, the scan/clock/queue keep running.</summary>
    bool _paused;

    /// <summary>
    /// The earliest instant the keyboard link can carry the next command byte: one character after
    /// the last one this sink scheduled — the 6850's transmit shift register is busy for that long,
    /// so a CPU write arriving earlier waits in TDR behind it (see <see cref="Transmit"/>).
    /// </summary>
    long _nextCommandAt = long.MinValue;

    // ---- the pin's own log (#214) ------------------------------------------------------------
    /// <summary>
    /// `/RESET`'s records, and the cursor over them: the fifth input of the wait below, because the
    /// pin's receiver is every peripheral and a second coroutine beside <c>Run()</c> never fires
    /// (#101's one-wake rule).
    /// </summary>
    readonly ValueLog _resetLog;
    long _resetSeq = long.MinValue;

    /// <summary>
    /// The date the pin's last clear reaches (#214): a command record landing before it was a
    /// character on the wire when the edge landed, and it never arrives. <c>long.MinValue</c> until
    /// the first edge.
    /// </summary>
    long _receiveBarrier = long.MinValue;

    bool _resetWindowOpen;
    long _resetWindowClosesAt = -1;

    /// <summary>The boot timer's instant: the window's close and <c>$F1</c>'s send, one date (#238).</summary>
    long _windowAt = long.MaxValue;

    /// <summary>The self-test's break codes, held while the window runs and sent at its close (#238).</summary>
    readonly List<byte> _bootBreaks = [];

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

    /// <summary>
    /// Reports refused because the reset window was open (#238): the boot's stuck-key breaks, a
    /// command's answer written inside the hold, a key that changed while the boot timer ran.
    /// `ikbd.c:1022` drops them on the line, and this counter is how a check sees that it did.
    /// </summary>
    public long ResetWindowDrops { get; private set; }

    /// <summary>
    /// How many times the `/RESET` pin has entered the boot state (#214), counted apart from
    /// <see cref="Resets"/>, which is the host's `$80 $01` command: the two paths reach the same
    /// state by different doors, and a panel that added them would lie about the command.
    /// </summary>
    public long PinResets { get; private set; }
    public long UnknownKeys { get; private set; }
    public long Seconds { get; private set; }
    public long LastColumnAt { get; private set; } = -1;
    public long WorstColumnGap { get; private set; }
    public long BestColumnGap { get; private set; } = long.MaxValue;

    // ---- the pointer and the stick, reported the same way ------------------------------------
    /// <summary>Pointer offers the host made (a count is not a key: one call may carry many).</summary>
    public long PointerEvents { get; private set; }

    /// <summary>Stick levels the host posted.</summary>
    public long StickEvents { get; private set; }

    /// <summary>Counts the scan has spent, both axes together — the tracking row's own figure.</summary>
    public long CountsSpent { get; private set; }

    /// <summary>Two-state jumps the decoder refused to read as motion (§5.2).</summary>
    public long LostCounts { get; private set; }

    /// <summary>Relative records the builder queued (<c>$F8</c>–<c>$FB</c>).</summary>
    public long MouseRecords { get; private set; }

    /// <summary>Stick event records the pass queued (<c>$FE</c>/<c>$FF</c>).</summary>
    public long StickRecords { get; private set; }

    /// <summary>How many of those carried port 0's header (<c>$FE</c>) and port 1's (<c>$FF</c>) — #311.</summary>
    public long Stick0Records { get; private set; }
    public long Stick1Records { get; private set; }

    /// <summary><c>$17</c>'s pairs and <c>$18</c>'s bytes, counted apart so a check can tell them.</summary>
    public long MonitoredPairs { get; private set; }
    public long FireBytes { get; private set; }

    public Controllers(Engine engine, int id, string name, IGpipPins pins)
        : base(engine, id, name)
    {
        _pins = pins;
        _resetLog = engine.Log(Wires.Reset);
        Keyboard = new Acia6850(engine, id, "U201 ACIA", Channels.KeyboardAciaReceive, Channels.KeyboardAciaTransmit, this);
        Midi = new Acia6850(engine, id + 1, "U200 MIDI ACIA", Channels.MidiAciaReceive, Channels.MidiAciaTransmit, null);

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
    // D6 — the odd addresses $FFFC01/03/05/07 therefore mirror the even registers; both oracles
    // list those odd bytes as void. This is the model's design choice (design/input-path.md §2),
    // a named divergence, not an oracle law.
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

    /// <summary>Cells the host is holding closed — the witness that a run left no key stuck (ADR 0017 §3.3).</summary>
    public int PressedCells
    {
        get
        {
            int count = 0;
            for (int cell = 0; cell < Cells; cell++)
            {
                if (_closed[cell])
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>One byte of the table, cell → make code (0 where no key sits).</summary>
    public static byte Scancode(int cell) => Scancodes[cell];

    /// <summary>The cell a make code names, if the table carries it.</summary>
    public bool CellOf(byte make, out int cell) => _cells.TryGetValue(make, out cell);

    // =========================================================================================
    // The host's other end: the pointer's counts and the stick's switches (design §5.2, §7.1).
    // Neither is a cell — a key closes a matrix position, a pointer offers counts and a stick
    // offers four levels — so each has its own queue and its own instant, stamped with the
    // machine's drained clock at the moment it was posted.
    // =========================================================================================

    /// <summary>
    /// The pointer moved by <paramref name="dx"/> and <paramref name="dy"/> counts, with the two
    /// button levels as they are now. Both counts are in the host's own sense — <c>dy</c> grows
    /// downward, which is <c>$10</c>'s default origin (ADR 0017 §3.4) — and the scan spends them one
    /// state a column, so the record's timing is the scan's and never the host's.
    /// </summary>
    public void Move(int dx, int dy, bool left, bool right, long instant)
    {
        _pointerEvents.Add((Math.Max(instant, Engine.MachineTime), dx, dy, left, right));
        PointerEvents++;
    }

    /// <summary>
    /// <para>One port's four switches and its trigger — the host's joystick (ADR 0017 §3.7). The levels are
    /// held as the handler holds them; the pass that reads them after the column decides what to report,
    /// which is why a change is reported at that pass and not at this call.</para>
    /// <para><b>Two ports, one method</b> (#311): the IKBD reads both sticks the same way and reports them
    /// with different headers (<c>$FE</c> port 0, <c>$FF</c> port 1), so the port is the argument and the
    /// header is one table lookup — never two paths that could disagree.</para>
    /// </summary>
    public void Stick(int port, bool up, bool down, bool left, bool right, bool trigger, long instant)
    {
        if (port is < 0 or > 1)
        {
            return;
        }

        int bits = (up ? Up : 0) | (down ? Down : 0) | (left ? Left : 0) | (right ? Right : 0);
        _stickEvents.Add((Math.Max(instant, Engine.MachineTime), port, bits, trigger));
        StickEvents++;
    }

    /// <summary>Counts still owed to one axis — 0 when the scan has caught up with the hand.</summary>
    public int Pending(int axis) => _pending[axis];

    /// <summary>The pair's state on the Gray walk, per axis (0 = 00, 1 = 01, 2 = 11, 3 = 10).</summary>
    public int Phase(int axis) => _phase[axis];

    /// <summary>The decoder's count, per axis, before the record builder drains it.</summary>
    public int Accumulator(int axis) => _decoded[axis];

    /// <summary><c>$0B</c>'s threshold for one axis.</summary>
    public int Threshold(int axis) => _threshold[axis];

    /// <summary><c>$10</c>'s +1 or <c>$0F</c>'s −1 — the record's Y sense, not the wire's.</summary>
    public int YOrigin => _yOrigin;

    /// <summary>True while port 0 is scanned as a mouse rather than as a stick (§5.2, §5.3).</summary>
    public bool MouseOn => _mouseOn;

    /// <summary>Port 1's switches as the last pass read them.</summary>
    public int StickLevel => _stick;

    /// <summary>Port 1's trigger as the last pass read it.</summary>
    public bool TriggerLevel => _trigger;

    /// <summary>Port 0's switches as the last pass read them (#311).</summary>
    public int Stick0Level => _stick0;

    /// <summary>Port 0's trigger as the last pass read it (#311).</summary>
    public bool Trigger0Level => _trigger0;

    /// <summary>The stick's reporting mode (<c>$14</c>/<c>$15</c>/<c>$17</c>/<c>$18</c>/<c>$1A</c>).</summary>
    public StickMode Mode => _stickMode;

    /// <summary>True when the both-disabled-inside-the-reset rule re-enabled the two modes (§5.3).</summary>
    public bool BothReporting => _bothReporting;

    /// <summary>The buttons as the two lines carry them: bit 0 right, bit 1 left.</summary>
    public bool LeftButton => (_buttons & 0x02) != 0;

    /// <summary>The right button — the same line as the stick's trigger on <c>DR2</c>.</summary>
    public bool RightButton => (_buttons & 0x01) != 0;


    // =========================================================================================
    // The one accessor the host's view is built on (#152). It gathers, it does not cache: every
    // field of ControllersView is an accessor above, read once at the caller's instant so that the
    // four faces of `design/input-path.md` §5.2–§5.3 draw one state and cannot disagree.
    // =========================================================================================

    /// <summary>
    /// The chip at <paramref name="now"/>: the matrix, the pointer, the stick and the state strip, as
    /// one value. It reads no clock and writes nothing — a stale call is a stale picture, exactly the
    /// instant it was asked for.
    /// </summary>
    public ControllersView Sample(long now)
    {
        var closed = ImmutableArray.CreateBuilder<bool>(Cells);
        var codes = ImmutableArray.CreateBuilder<byte>(Cells);
        for (int cell = 0; cell < Cells; cell++)
        {
            closed.Add(_closed[cell]);
            codes.Add(Scancodes[cell]);
        }

        return new ControllersView(
            Instant: now,
            Matrix: new MatrixSample(
                Cells: closed.MoveToImmutable(),
                Codes: codes.MoveToImmutable(),
                Column: _column,
                Pattern: _pattern,
                ReadLines: SampleColumn(_column),
                Pressed: PressedCells),
            Pointer: new PointerSample(
                PhaseX: _phase[0],
                PhaseY: _phase[1],
                PendingX: _pending[0],
                PendingY: _pending[1],
                AccumulatorX: _decoded[0],
                AccumulatorY: _decoded[1],
                ThresholdX: _threshold[0],
                ThresholdY: _threshold[1],
                YOrigin: _yOrigin,
                MouseOn: _mouseOn,
                LeftButton: LeftButton,
                RightButton: RightButton),
            Stick: new StickSample(
                Level: _stick,
                Trigger: _trigger,
                Mode: _stickMode,
                DirectionLines: DirectionLines,
                ButtonLines: ButtonLines),
            Strip: new ControllersStrip(
                BothReporting: _bothReporting,
                ResetWindowOpen: _resetWindowOpen,
                ResetWindowClosesAt: _resetWindowClosesAt,
                RingUsed: RingUsed,
                RingCells: RingCells,
                BytesSent: BytesSent,
                ReceivedBytes: ReceivedBytes,
                RefusedBytes: RefusedBytes,
                IgnoredBytes: IgnoredBytes,
                DroppedReports: DroppedReports,
                CountsSpent: CountsSpent,
                LostCounts: LostCounts,
                MouseRecords: MouseRecords,
                StickRecords: StickRecords,
                MonitoredPairs: MonitoredPairs,
                FireBytes: FireBytes,
                PortReads: PortReads,
                Resets: Resets,
                StuckKeyBreaks: StuckKeyBreaks,
                Seconds: Seconds,
                Passes: Passes,
                WorstColumnGap: WorstColumnGap,
                BestColumnGap: BestColumnGap));
    }


    // =========================================================================================
    // IAciaSignals: the keyboard ACIA's two pins into the processor.
    // =========================================================================================

    /// <summary>
    /// The part's <c>TXD</c>: a command byte the host wrote to <c>$FFFC02</c>. It reaches the IKBD's
    /// <c>RXD</c> one character later, and the character is the one the ACIA's programmed divisor
    /// names (<see cref="Acia6850.CharacterTicks"/>: 40 960 at ÷64, 10 240 at ÷16, 640 at ÷1, 8N1) —
    /// the ACIA calls this at the write's original instant and the character takes that time on the
    /// line — so it is appended to the command log at that date and the coroutine wakes there
    /// (<c>engine-seams.md</c>: a chip awaits a date, a bus write cannot wake it).
    /// <para><b>The line carries one byte at a time.</b> <c>TDRE</c> returns one bit after a write, so
    /// a program polling it (EmuTOS's <c>ikbd_writeb</c>) writes the next byte while the previous
    /// character is still on the wire; the serial built into this sink puts the byte after the one in
    /// flight — one character apart — which is where the real part's TDR buffer would put it.</para>
    /// </summary>
    public void Transmit(byte value, long instant)
    {
        long arrive = instant + Keyboard.CharacterTicks;
        if (arrive < _nextCommandAt)
        {
            arrive = _nextCommandAt;
        }

        _nextCommandAt = arrive + Keyboard.CharacterTicks;
        Write(Math.Max(arrive, Engine.MachineTime), Channels.KeyboardCommand, 0xFFFF, value);
    }

    /// <summary>
    /// The part's <c>IRQ</c> pin, open drain and active low: asserted drives <c>GPIP4</c> low. Both
    /// ACIAs share the line; MIDI's is never asserted here because its peer is nobody and the part is
    /// constructed with no signals, so this method's level is the wired-OR of the two.
    /// </summary>
    public void Interrupt(bool asserted, long instant) => _pins.DrivePin(GpipIrqBit, !asserted, instant);

    // =========================================================================================
    // The coroutine — the firmware's loop. Five wake causes, one resume: the column date, the next
    // byte's transmission date, the clock's second, the command log (a bus write cannot wake a
    // chip that awaits a date, so the ACIA's TXD is a log the chip subscribes to), and since #214
    // the `/RESET` pin. The host's key events are a list on the chip, not a wake — the scan finds
    // them at its own column. One column per resume is the ticket's row 14, and it is why the wait
    // is a single date, the minimum of the three.
    // =========================================================================================

    async SimTask Run()
    {
        _nextColumn = Clock + ColumnTicks;
        _nextSecond = Clock + SecondTicks;

        while (true)
        {
            ApplyReset();

            bool worked = Work();
            if (worked)
            {
                continue;
            }

            await WaitFor(NextWake(), Channels.KeyboardCommand, _commandSeq,
                default, 0, default, 0, Wires.Reset, _resetSeq);

            Resumes++;
        }
    }

    /// <summary>
    /// Takes every `/RESET` record at or before this chip's clock (#214). The instruction's hold is a
    /// *level* for 124 clocks, so the part acts on the asserting edge, and the edge is read off the
    /// wire at this chip's own clock, never off the record's carried value (#101's rule, as the MFP
    /// and the PSG keep it): a chip woken inside the hold finds the line low, and one woken on the
    /// release finds it high and clears nothing.
    /// </summary>
    void ApplyReset()
    {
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
                ResetKeyboard(record.Instant);
            }
        }
    }

    long NextWake()
    {
        long wake = _nextColumn;
        if (_nextSecond < wake)
        {
            wake = _nextSecond;
        }

        if (!_paused && RingUsed > 0 && _transmitAt > Clock && _transmitAt < wake)
        {
            wake = _transmitAt;
        }

        // $17's rate and $18's eight-a-byte sampling are the chip's own dates, like the clock's second.
        if (_monitorAt < wake)
        {
            wake = _monitorAt;
        }

        if (_fireAt < wake)
        {
            wake = _fireAt;
        }

        // The boot timer is a date like the clock's second (#238): the chip must wake to close it.
        if (_resetWindowOpen && _windowAt < wake)
        {
            wake = _windowAt;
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

        // The boot timer's expiry (`ikbd.c:637-651`): one handler ends the window and sends the
        // version byte. The clear comes first so the greeting itself passes QueueReport's gate, and
        // the self-test's break codes go ahead of it — the ROM reports what it found, then answers.
        if (_resetWindowOpen && Clock >= _windowAt)
        {
            _resetWindowOpen = false;
            _resetWindowClosesAt = _windowAt;

            foreach (byte stuck in _bootBreaks)
            {
                QueueReport([stuck]);
            }

            _bootBreaks.Clear();
            QueueReport([VersionByte]);

            // The ROM's self-test *is* the timer (`ikbd.c:613-617`), and the normal scan begins when
            // it ends with the key state cleared (`:575-576`, `ScanCodeState[] = 0`): a key still
            // held at expiry is a **make** to the guest, which is why EmuTOS reads `$9D $F1 $1D` for
            // Ctrl+Alt+Del. The model's walk cannot be suspended, so the same statement is made here:
            // the next pass of every column compares against an empty previous row.
            Array.Clear(_previous);
            worked = true;
        }

        if (_stickMode == StickMode.Monitoring && Clock >= _monitorAt)
        {
            SendMonitoredPair();
            _monitorAt += _monitorTicks;
            worked = true;
        }

        if (_stickMode == StickMode.FireMonitoring && Clock >= _fireAt)
        {
            SampleTrigger();
            _fireAt += CharacterTicks / 8;
            worked = true;
        }

        if (!_paused && RingUsed > 0 && Clock >= _transmitAt)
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
            // $FBD4's data phase: the bytes are swallowed and dropped — there is no core or RAM to
            // store them in (#143) — and the command buffer is not touched, so the parser stays
            // aligned for the next command ($FC23/FC0E store into a receive loop the model lacks).
            _dataLeft--;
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

    /// <summary>
    /// The ROM's status family — the 13 defined opcodes of <c>$F930</c>'s table. Their handlers exit
    /// through <c>$F929</c> (after the report is queued), never through <c>$F91B</c>: a status
    /// question does not resume a paused transmitter (#584).
    /// </summary>
    static bool IsStatusOpcode(byte opcode) =>
        opcode is 0x87 or 0x88 or 0x89 or 0x8A or 0x8B or 0x8C or 0x8F or 0x90 or 0x92 or 0x94 or 0x95 or 0x99 or 0x9A;

    /// <summary>The bytes a command takes, opcode included — the ROM's own counts ($F930's table).</summary>
    static bool Total(byte opcode, out int total)
    {
        if (opcode == 0x80)
        {
            total = 2;   // $80 takes exactly one parameter, and only $01 is a reset
            return true;
        }

        if (IsStatusOpcode(opcode))
        {
            total = 1;   // the status family: the 13 opcodes of the ROM's $F930 table; the seven gaps have no routine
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
    /// (design §4) — and the status family's 13 defined opcodes answer the stored set parameters
    /// padded to eight bytes (<c>$F6</c> + 7; the seven table gaps never reach here — <see cref="Total"/>
    /// refuses them and the parser abandons silently).
    /// </summary>
    void Execute(byte opcode, long instant)
    {
        // The $F91B resume epilogue: every completed handler tail-jumps to it except $13 (which
        // sets the pause), $20, the status family ($87–$9A exit through $F929), $80, and the silent
        // paths of $0D and $16 — those leave CB bit 3 as they found it (#584).
        bool resumes = !IsStatusOpcode(opcode);

        switch (opcode)
        {
            case 0x80:
                resumes = false;
                if (_buffer[1] == 0x01)
                {
                    ResetCommand(instant);
                }
                else
                {
                    Abandon();   // $F9A8: "no, ignore" — the byte is consumed and nothing answers
                }

                break;

            // $FAA4 — $07: the mouse button action, in $B4.
            case 0x07:
                _mouseAction = _buffer[1];
                break;

            // $FB39 — $09: absolute mouse mode — stores the two limits and sets the mode flag; the
            // position itself is not kept (design §5.2's documented simplification).
            case 0x09:
                _maxX = (_buffer[1] << 8) | _buffer[2];
                _maxY = (_buffer[3] << 8) | _buffer[4];
                _absoluteMode = true;
                _keycodeMode = false;
                break;

            // $FB0B side — $0A: keycode (cursor) mode and the two deltas.
            case 0x0A:
                _keyDeltaX = _buffer[1];
                _keyDeltaY = _buffer[2];
                _keycodeMode = true;
                _absoluteMode = false;
                break;

            // $FAB9 — $08: port 0 is the mouse again; the counts before the command are not reported.
            case 0x08:
                MouseRelative();
                break;

            // $FB0B — $0B: two bytes, one an axis, and the accumulator cleared with them.
            case 0x0B:
                SetThreshold();
                break;

            // $FB4F — $0C: mouse scale, the two bytes at $B2/$B3.
            case 0x0C:
                _scaleX = _buffer[1];
                _scaleY = _buffer[2];
                break;

            // $FB7C — $0F: Y origin at the bottom (toward the user becomes negative).
            case 0x0F:
                _yOrigin = -1;
                break;

            // $FB82 — $10: Y origin at the top, the default (toward the user positive).
            case 0x10:
                _yOrigin = 1;
                break;

            // $FB88 — $12: no mouse records, and the window's first latch.
            case 0x12:
                MouseOff();
                break;

            // $F9AF — $13: pause output (CB bit 3) — the transmitter holds, the queue and the scan keep
            // going, and the held bytes drain in order when a handler's $F91B epilogue resumes.
            case 0x13:
                _paused = true;
                resumes = false;
                break;

            // $F91B — $11: resume output (CB bit 3 clear).
            case 0x11:
                _paused = false;
                break;

            // $F9C1 — $14: joystick event reporting, the default mode.
            case 0x14:
                StickEventsOn();
                break;

            // $F9C5 — $15: interrogation mode — nothing unprompted, $16 asks.
            case 0x15:
                _stickMode = StickMode.Interrogation;
                break;

            // $F9CC — $16: the interrogation's own record, answered only while joysticks are in an
            // *interrogable* mode — $14 (events) or $15 (interrogation): ROM F9CC tests CA bit 5,
            // F9D5 tests CA bits 3|4 and the monitoring modes ($17/$18/$19) fall to F9F0's silent
            // exit, which is also why they never reach $F91B (Steem checks joy_mode != OFF; Hatari
            // lacks the guard). Two data bytes, one a port (#311): the first is port 0's levels and
            // its trigger, the second port 1's — the firmware's order, so a program asking about
            // both sticks reads the pair it expects.
            case 0x16:
                resumes = _stickMode is StickMode.Events or StickMode.Interrogation;
                if (resumes)
                {
                    QueueReport([
                        0xFD,
                        (byte)((_stick0 & 0x0F) | (_trigger0 ? Trigger : 0x00)),
                        (byte)((_stick & 0x0F) | (_trigger ? Trigger : 0x00))
                    ]);
                }

                break;

            // $F9F3 — $17: the pair every rate hundredths of a second.
            case 0x17:
                StickMonitoring();
                break;

            // $FA12 — $18: the trigger, eight samples to a byte.
            case 0x18:
                StickFireMonitoring();
                break;

            // $FA41 — $1A: no joystick events, and the window's second latch.
            case 0x1A:
                SticksOff();
                break;

            case 0x1B:
                SetClock(instant);
                break;

            case 0x1C:
                QueueReport([0xFC, _tod[0], _tod[1], _tod[2], _tod[3], _tod[4], _tod[5]]);
                break;

            case 0x0D:
                // $FB39 — the absolute position: answered only while the mouse is on and absolute mode
                // is set (ROM FB39 tests C9 bit 7 and bit 5; Steem the same; Hatari lacks the guard).
                // No internal position is kept ($09/$0C–$0E are consumed and dropped), so the record
                // is the idle image rather than a fabricated coordinate. Its silent exit is $FB5C's
                // `jmp $F929`, so a silent $0D does not resume (#584).
                resumes = _mouseOn && _absoluteMode;
                if (resumes)
                {
                    QueueReport([0xF7, 0, 0, 0, 0, 0]);
                }

                break;

            case 0x20:
                // Memory load: three parameters, then a data phase whose length the third names. No
                // core, so the bytes are consumed and dropped (#143) without touching the command
                // buffer (the parser stays aligned). Its exit is $FC0E's `oim 808` / `rts`, never
                // $F91B: $20 does not resume a paused transmitter (#584).
                resumes = false;
                _dataLeft = _buffer[3] & 0x7F;
                break;

            case 0x21:
            case 0x22:
                // Memory read and execute: silence, not a fabricated zero (design §4).
                break;

            // $FC59–$FCD5 — the status family: the 13 defined opcodes answer $F6 + the stored set
            // parameters padded to eight bytes (ROM's own table and padding loop).
            case 0x87:
                QueueReport([0xF6, 0x07, (byte)_mouseAction, 0, 0, 0, 0, 0]);
                break;

            case 0x88:
            case 0x89:
            case 0x8A:
                QueueReport(MouseModeReply());
                break;

            case 0x8B:
                QueueReport([0xF6, 0x0B, (byte)_threshold[0], (byte)_threshold[1], 0, 0, 0, 0]);
                break;

            case 0x8C:
                QueueReport([0xF6, 0x0C, (byte)_scaleX, (byte)_scaleY, 0, 0, 0, 0]);
                break;

            case 0x8F:
            case 0x90:
                QueueReport([0xF6, _yOrigin < 0 ? (byte)0x0F : (byte)0x10, 0, 0, 0, 0, 0, 0]);
                break;

            case 0x92:
                QueueReport([0xF6, _mouseOn ? (byte)0x00 : (byte)0x12, 0, 0, 0, 0, 0, 0]);
                break;

            case 0x94:
            case 0x95:
            case 0x99:
                // ROM FCAE: CA bit 3 set is event mode ($14); anything else — interrogation,
                // monitoring, fire, off — falls to $15 (Steem reports $14 for OFF: an oracle split).
                QueueReport([0xF6, _stickMode == StickMode.Events ? (byte)0x14 : (byte)0x15, 0, 0, 0, 0, 0, 0]);
                break;

            case 0x9A:
                QueueReport([0xF6, _stickMode == StickMode.Off ? (byte)0x1A : (byte)0x00, 0, 0, 0, 0, 0, 0]);
                break;

            default:
                break;
        }

        if (resumes)
        {
            ResumeOutput();
        }

        _count = 0;
        _missing = 0;
    }

    /// <summary>
    /// <c>$F91B</c> — the epilogue every completed command handler but a few tail-jumps to (the
    /// <c>$11</c> RESUME routine): CB bit 3, the pause <c>$13</c> set, is cleared so the ring's held
    /// records drain in order. The command buffer's own clear is the <c>$F929</c> tail of the same
    /// epilogue (this method's caller does it). The exceptions are named at <see cref="Execute"/>.
    /// </summary>
    void ResumeOutput() => _paused = false;

    /// <summary>
    /// <c>$88</c>/<c>$89</c>/<c>$8A</c> — the mouse mode report: relative (<c>08</c>), absolute (<c>09</c>
    /// with the two limits, high byte first), or keycode (<c>0A</c> with the two deltas), padded to
    /// eight bytes with the <c>$F6</c> header (ROM <c>$FC62</c>, Hatari ReportMouseMode).
    /// </summary>
    byte[] MouseModeReply()
    {
        byte[] reply = [0xF6, 0x08, 0, 0, 0, 0, 0, 0];
        if (_absoluteMode)
        {
            reply[1] = 0x09;
            reply[2] = (byte)(_maxX >> 8);
            reply[3] = (byte)_maxX;
            reply[4] = (byte)(_maxY >> 8);
            reply[5] = (byte)_maxY;
        }
        else if (_keycodeMode)
        {
            reply[1] = 0x0A;
            reply[2] = (byte)_keyDeltaX;
            reply[3] = (byte)_keyDeltaY;
        }

        return reply;
    }

    /// <summary>
    /// The two DR2 button lines as the firmware's own <c>$C0</c> byte (<c>$FB9E</c>: <c>DR2 &amp; $06</c>,
    /// 0 = closed, stored inverted): bit 0 = the right button <b>or port 1's trigger</b>, bit 1 = the
    /// left button <b>or port 0's trigger</b> — the stick's fire closes the mouse's button line, which
    /// is why a pad's fire button reaches a program as the <c>$F8</c> header's low bit (#586, $F568
    /// shifts <c>$C0</c> into the header's low two bits).
    /// </summary>
    int ButtonState => (RightButton || _trigger ? 0x01 : 0x00) | (LeftButton || _trigger0 ? 0x02 : 0x00);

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
    // The mouse commands ($FAB9–$FB88). Each one is a mode bit the scan reads, and two of them
    // are the reset window's latches (§5.3).
    // =========================================================================================

    /// <summary>$FAB9 — <c>$08</c>: relative mouse reporting, port 0 scanned as the mouse again.</summary>
    void MouseRelative()
    {
        _mouseOn = true;
        _absoluteMode = false;
        _keycodeMode = false;
        _decoded[0] = 0;   // $FAB9 clears $BC/$BD: motion from before the command is not reported
        _decoded[1] = 0;
        if (ResetWindowOpen)
        {
            _mouseEnabledInWindow = true;
        }
    }

    /// <summary>$FB0B — <c>$0B</c>: the threshold per axis, and the accumulator cleared with it.</summary>
    void SetThreshold()
    {
        _threshold[0] = _buffer[1];
        _threshold[1] = _buffer[2];
        _decoded[0] = 0;
        _decoded[1] = 0;
    }

    /// <summary>$FB88 — <c>$12</c>: the mouse's mode bit clears, and the window's latch notes it.</summary>
    void MouseOff()
    {
        _mouseOn = false;
        _absoluteMode = false;
        _keycodeMode = false;
        _mouseDisabled = true;
        CheckBothDisabled();
    }

    /// <summary>
    /// $F9C1 — <c>$14</c>: joystick event reporting. Port 0 is a stick from now on, unless the reset's
    /// window is still open and the program latched either of the two mouse commands (§5.3) — which is
    /// the one place this model reports a mouse <b>and</b> a stick at the same time.
    /// </summary>
    void StickEventsOn()
    {
        _stickMode = StickMode.Events;
        _mouseOn = ResetWindowOpen && (_mouseEnabledInWindow || _mouseDisabled);
        _absoluteMode = false;
        _keycodeMode = false;
        if (_mouseOn)
        {
            _bothReporting = true;
        }

        _reportedStick = 0;   // $FA47 clears $A4/$A5, so the level the port holds now is compared again
        _reportedTrigger = false;
        _reportedStick0 = 0;  // the same two cells for port 0 (#311)
        _reportedTrigger0 = false;
    }

    /// <summary>$F9F3 — <c>$17</c>: the pair every <c>rate</c> hundredths of a second, mouse off.</summary>
    void StickMonitoring()
    {
        _stickMode = StickMode.Monitoring;
        _mouseOn = false;
        _monitorTicks = Math.Max(1, (int)_buffer[1]) * (SecondTicks / 100);
        _monitorAt = Clock + _monitorTicks;
    }

    /// <summary>$FA12 — <c>$18</c>: the trigger, eight samples to a byte, the first sample the MSB.</summary>
    void StickFireMonitoring()
    {
        _stickMode = StickMode.FireMonitoring;
        _mouseOn = false;
        _fireSample = 0;
        _fireBits = 0;
        _fireAt = Clock + (CharacterTicks / 8);
    }

    /// <summary>$FA41 — <c>$1A</c>: no joystick events, and the window's second latch.</summary>
    void SticksOff()
    {
        _stickMode = StickMode.Off;
        _stickDisabled = true;
        CheckBothDisabled();
    }

    /// <summary>
    /// The both-disabled rule (<c>design/input-path.md</c> §5.3; Hatari's <c>IKBD_CheckResetDisableBug</c>,
    /// <c>ikbd.c:1818-1848</c>): with the reset's window still open, a program that switched <b>both</b>
    /// reporting modes off gets both back — relative mouse and joystick events — and the buttons ride in
    /// the mouse record while the stick goes on <c>$FF</c>. <i>Barbarian</i> and <i>Hammerfist</i> are
    /// Hatari's two named cases.
    /// </summary>
    void CheckBothDisabled()
    {
        if (!ResetWindowOpen || !_mouseDisabled || !_stickDisabled)
        {
            return;
        }

        _mouseOn = true;
        _stickMode = StickMode.Events;
        _bothReporting = true;
    }

    /// <summary>
    /// <c>$17</c>'s two bytes: <c>%000000xy</c> is the two triggers — <b>x, bit 1, is joystick 0's</b>
    /// and <b>y, bit 0, is joystick 1's</b> (<c>$F783</c>–<c>$F793</c>: port 0's <c>$A4</c> bit 7 sets
    /// <c>#02</c>, port 1's <c>$A5</c> bit 7 sets <c>#01</c>; Hatari's
    /// <c>IKBD_SendAutoJoysticksMonitoring</c> shifts joy 0's fire by 6 and joy 1's by 7) — then
    /// <c>%nnnnmmmm</c>: port 0's levels in the high nibble, port 1's in the low one (research §5.3).
    /// </summary>
    void SendMonitoredPair()
    {
        var pair = new byte[]
        {
            (byte)((_trigger0 ? 0x02 : 0x00) | (_trigger ? 0x01 : 0x00)),
            (byte)(((_stick0 & 0x0F) << 4) | (_stick & 0x0F))
        };
        if (QueueReport(pair))
        {
            MonitoredPairs++;
        }
    }

    /// <summary><c>$18</c>'s sample: one read of the trigger, shifted into the byte from the top.</summary>
    void SampleTrigger()
    {
        _fireSample = (_fireSample << 1) | (_trigger ? 1 : 0);
        if (++_fireBits < 8)
        {
            return;
        }

        if (QueueReport([(byte)_fireSample]))
        {
            FireBytes++;
        }

        _fireSample = 0;
        _fireBits = 0;
    }

    // =========================================================================================
    // $FB8E — the port's own pass. DR4's four lines are the pointer's two quadrature pairs while a
    // column is driven, and the stick's four switches once the column has released them; DR2's
    // bit 0 is the buffer select that swaps them and bits 1–2 the two triggers (§5.2's table).
    // =========================================================================================

    /// <summary>
    /// <c>DR4</c> as this instant leaves it: the two pairs' states, X on bits 0–1 and Y on bits 2–3
    /// (bit 0 XB, bit 1 XA, bit 2 YA, bit 3 YB — the port's own wiring), and port 1's four switches
    /// in the top nibble, active low, no movement high (Steem's register table is the witness).
    /// <para><b>Port 0's four lines are the same four pins the pointer's pairs ride</b> (#311): while the
    /// port is scanned as a mouse, the nibble is the quadrature; a program that turned the mouse off
    /// (<c>$12</c>/<c>$14</c>) reads the port 0 stick's four switches there, active low.</para>
    /// </summary>
    public byte DirectionLines => (byte)(
        (_mouseOn ? _phase[0] | (_phase[1] << 2) : (~_stick0 & 0x0F)) |
        ((~_stick & 0x0F) << 4));

    /// <summary>
    /// <c>DR2</c> with the 74LS244 selected: bit 0 low, bit 1 the left button or port 0's trigger,
    /// bit 2 the right button or port 1's trigger — <b>0 for closed</b>, the ROM's own sense
    /// (<c>$FB9E</c>'s "0 for on"). The two buttons and the stick's root share the lines, which is
    /// why a stick press is a mouse press too while the mouse is the port's device.
    /// </summary>
    public byte ButtonLines
    {
        get
        {
            byte lines = 0xFE;
            if (LeftButton || _trigger0)
            {
                lines &= 0xFD;
            }

            if (RightButton || _trigger)
            {
                lines &= 0xFB;
            }

            return lines;
        }
    }

    /// <summary>
    /// One pass of the port at the instant the column's two reads agreed: the pairs step, the decoder
    /// counts, and each family's record is built from what this pass read — a pointer's report is as
    /// old as its column, never as old as the host's event (§5.2's sampling instant).
    /// </summary>
    void PortPass()
    {
        if (_mouseOn)
        {
            StepAxis(0);
            StepAxis(1);

            // $FB9C: the buttons are on DR2, in the same pass — a press is a record with no motion
            // in it, and it goes even when the ring is busy ($F581's own arm). $FB9E reads the two
            // DR2 lines, which a joystick's fire closes as a mouse button does (`ButtonState`).
            if (ButtonState != _reportedButtons || (RingEmpty && ThresholdReached()))
            {
                SendMouseRecord();
            }
        }

        // $FBAF: the sticks, on the same four pins once the column has released them. A switch or a
        // trigger is reported at the pass that read it, which is the sampling instant the reader is
        // meant to see (design §5.2). Two ports, one rule: the header is the port's (`$FE`/`$FF`, #311),
        // and port 0 is a stick only while the port is not scanned as a mouse.
        if (_stickMode == StickMode.Events)
        {
            if (!_mouseOn && (_stick0 != _reportedStick0 || _trigger0 != _reportedTrigger0))
            {
                if (QueueReport([Stick0Header, (byte)((_stick0 & 0x0F) | (_trigger0 ? Trigger : 0x00))]))
                {
                    StickRecords++;
                    Stick0Records++;
                }

                _reportedStick0 = _stick0;
                _reportedTrigger0 = _trigger0;
            }

            if (_stick != _reportedStick || _trigger != _reportedTrigger)
            {
                if (QueueReport([Stick1Header, (byte)((_stick & 0x0F) | (_trigger ? Trigger : 0x00))]))
                {
                    StickRecords++;
                    Stick1Records++;
                }

                _reportedStick = _stick;
                _reportedTrigger = _trigger;
            }
        }
    }

    /// <summary>
    /// $F3E3 — one axis's sample: the pair takes the next state of the walk in the direction the
    /// pending counts name, and the decoder compares it with the state the last sample left. One step
    /// forward is +1, one step back is −1, and a two-state jump is the transition a real encoder cannot
    /// make — a <b>lost count</b>, never motion (§5.2). One count a column is the tracking requirement's
    /// own arithmetic: 22 727 samples a second against the guide's 2 000 counts a second.
    /// </summary>
    void StepAxis(int axis)
    {
        int pending = _pending[axis];
        if (pending == 0)
        {
            return;
        }

        int direction = Math.Sign(pending);
        _pending[axis] = pending - direction;

        int from = _phase[axis];
        int to = (from + direction) & 3;
        _phase[axis] = to;

        int step = QuadratureStep(from, to);
        if (step == 0)
        {
            LostCounts++;
            return;
        }

        _decoded[axis] += step;
        CountsSpent++;
    }

    /// <summary>
    /// The Gray walk, as a table would have it: <c>00 → 01 → 11 → 10</c> is forward (+1), the reverse
    /// is −1, and the two diagonal transitions — <c>00 ↔ 11</c> and <c>01 ↔ 10</c> — are the states a
    /// pair skipping a step lands in. Zero, and the caller counts a lost count.
    /// </summary>
    public static int QuadratureStep(int from, int to)
    {
        if (to == ((from + 1) & 3))
        {
            return 1;
        }

        if (to == ((from + 3) & 3))
        {
            return -1;
        }

        return 0;
    }

    /// <summary>True while the ring holds nothing — <c>$D7</c>'s bit 7, the gate the mouse path reads.</summary>
    public bool RingEmpty => RingUsed == 0;

    /// <summary>
    /// Has either axis reached its threshold? (<c>$0B</c>'s two bytes, default 1,1.) A zero delta is
    /// never motion: at threshold 0 any nonzero count reports, and nothing queues a zero-motion record.
    /// </summary>
    bool ThresholdReached() =>
        (_decoded[0] != 0 && Math.Abs(_decoded[0]) >= _threshold[0]) ||
        (_decoded[1] != 0 && Math.Abs(_decoded[1]) >= _threshold[1]);

    /// <summary>
    /// $F571/$F581 — the record builder. The header's low two bits are the buttons (bit 0 right, bit 1
    /// left — the guide's own order), ΔX and ΔY are the accumulators, and a delta beyond ±127 is
    /// <b>split</b> into several records before the ring, because resolution is never traded for the
    /// threshold (§5.2). The Y sign is the origin command's: <c>$10</c> reports the host's downward
    /// <c>dy</c> unchanged, <c>$0F</c> negates it. A record the ring refuses is dropped <b>whole</b> and
    /// the motion with it — the firmware clears <c>$BC</c>/<c>$BD</c> on a refused store (<c>$F57B</c>).
    /// </summary>
    void SendMouseRecord()
    {
        while (true)
        {
            int dx = OneByte(_decoded[0]);
            int dy = OneByte(_decoded[1]);
            bool buttonChange = ButtonState != _reportedButtons;

            // No progress — no motion left to spend, or below the threshold without a button
            // change — ends the loop: at threshold 0 a zero delta would otherwise build an empty
            // record for ever (#385).
            if (!buttonChange && ((dx == 0 && dy == 0) || !ThresholdReached()))
            {
                return;
            }

            if (QueueReport([(byte)(MouseHeader | ButtonState), (byte)(sbyte)dx, (byte)(sbyte)(dy * _yOrigin)]))
            {
                MouseRecords++;
            }

            _decoded[0] -= dx;
            _decoded[1] -= dy;
            _reportedButtons = ButtonState;
        }
    }

    /// <summary>One record carries a two's complement byte: −128…127, the rest waits for the next one.</summary>
    static int OneByte(int delta) => delta > 127 ? 127 : delta < -128 ? -128 : delta;

    // =========================================================================================
    // The port block ($FF9200–$FF9217, $FF9220/$FF9222) — the pads' and the pen's registers, which
    // decode and answer the empty port (design §8's scope ruling: no pad, no pen).
    // =========================================================================================

    /// <summary>
    /// The block's answer, shared by the stub the machine carries today and the chip #149 wires:
    /// <c>$FF9200</c>/<c>$FF9202</c> and the pen's two coordinates are <b>word-only</b> — a byte
    /// access is a bus error, as the hardware refuses it (<c>hatari/src/joy.c:403-417</c> for the
    /// joypad register and <c>:591-596</c> for the pen) — and the block's other cells answer the
    /// pulled-up idle. Nothing in the corpus drives any of them (§8), and the host's joystick crosses
    /// as IKBD records, never through here.
    /// </summary>
    public static ushort PortAnswer(uint address, int size, out bool faulted)
    {
        faulted = false;

        if (address is 0xFF9200 or 0xFF9202 or 0xFF9220 or 0xFF9222)
        {
            if (size == 0)
            {
                faulted = true;   // word access only
                return 0;
            }

            return address < 0xFF9220 ? PadIdleWord : PenIdleWord;
        }

        if (address is 0xFF9211 or 0xFF9213 or 0xFF9215 or 0xFF9217)
        {
            return PadAnalogIdle;
        }

        // D8 — an unassigned gap cell of the whole port block answers the pulled-up idle $FF,
        // never a device: the 2026-12-01 scope ruling decodes the whole window with no pad/pen;
        // Hatari STE voids these gaps and Steem joy.c returns Illegal.
        return 0x00FF;   // an unassigned cell of the block: idle, never a device
    }

    /// <summary>The block, as the bus reaches this chip (the machine's decode hands it the address).</summary>
    public ushort PortBlock(uint address, int size, ushort value, bool isWrite, out bool faulted)
    {
        _ = value;
        if (!isWrite)
        {
            PortReads++;
        }

        return PortAnswer(address, size, out faulted);
    }

    /// <summary>Reads of the port block — the decode's witness (a block nothing routes here reads zero).</summary>
    public long PortReads { get; private set; }

    // =========================================================================================
    // $F00B/$F010/$F08E/$F0DC — the reset: the stuck-key walk, the key state cleared, the scan
    // restarted, and $F1 queued as the version byte. The breaks come before the version byte, which
    // is what a boot that holds a key observes (research/ikbd-implementation.md §9.7).
    //
    // Two callers, one boot state (#214). Hatari's `$80` command runs the ROM's boot routine with
    // the clock kept (`IKBD_Boot_ROM(false)`); the `/RESET` pin runs `IKBD_Reset(false)`, which
    // clears the SCI and then calls the *same* routine with the same argument (`ikbd.c:500-523`).
    // So the state below is what both clear — and the six BCD cells, which neither clears, are the
    // one thing `IKBD_Reset(true)` would have (`:540-547`, the cold variant, not this instruction).
    // =========================================================================================

    void ResetCommand(long instant)
    {
        Resets++;
        BootRom(instant);
    }

    /// <summary>
    /// The part's `/RESET` input (#214) — `IKBD_Reset(false)`, the warm variant: the boot ROM is
    /// entered and **the clock RAM is kept**.
    ///
    /// <para>
    /// <b>"The SCI cleared", where there is no SCI, is the receive side's clear</b> (the owner's
    /// decision, 2026-12-11). The transcription has no shift register and no framing
    /// (<c>design/input-path.md</c> §4's ruling), so the one thing a clear can act on is the
    /// character that was on the wire when the edge landed: it never arrives. The host's write is
    /// dated one character ahead (<see cref="Transmit"/>), so the clear's reach is a date —
    /// <see cref="_receiveBarrier"/>, one character past the edge, and any record landing before it
    /// is dropped by the sink without being counted as received. A byte the host writes *after* the
    /// edge lands past it: `U201` is a separate part, the pin does not reach the ACIA, and the hold
    /// is 124 clocks — which is why `check-reset` writes one inside it and reads it back on the wire.
    /// </para>
    ///
    /// <para>
    /// <b>"The boot ROM entered"</b> is <see cref="BootRom"/>'s state, read off <c>ikbd.c:556-598</c>:
    /// the mouse relative with its threshold 1,1 and the Y origin at the top, the stick in event mode
    /// (<c>AUTOMODE_JOYSTICK</c>, `:558` — not off), the key state cleared, both buffers empty, the
    /// scan restarted, and <c>$F1</c> queued. It is the transcription's own reading, not the ROM's
    /// instruction trace: #143 is the part that would run the boot code. The version byte stays
    /// <c>$F1</c> — the cold answer <c>$F0</c> is not in this tree (trap 1 of the brief).
    /// </para>
    ///
    /// <para>
    /// <b>The scan's cursors and the hand are kept</b>: <see cref="_closed"/> is the switches'
    /// physical state and <see cref="_phase"/> is the encoder's, exactly as on the <c>$80</c> path
    /// (their own comments say why). <c>_previous</c> is the firmware's and it clears.
    /// </para>
    /// </summary>
    public void ResetKeyboard(long instant)
    {
        PinResets++;

        // Q1: the receive side. The character being received when the edge lands dies with the
        // clear, and its landing date is the only trace the model keeps — a host write is dated one
        // character ahead (Transmit), so everything arriving before the edge plus a character was on
        // the wire then. The barrier is a date, not a cursor: a record the engine has not
        // materialised yet is still cleared, and a byte written after the edge lands past it (the
        // owner's decision, 2026-12-11: the clear reaches the receive side, and a write inside the
        // hold survives).
        _receiveBarrier = instant + Keyboard.CharacterTicks;

        BootRom(instant);
    }

    /// <summary>
    /// The ROM's boot state, shared by the `$80 $01` command and the pin (#214): the stuck-key walk
    /// over the closed cells, the key state cleared, the scan restarted at column 1, `$F1` queued,
    /// and the reset window open — everything but the clock, which the warm boot keeps.
    /// </summary>
    void BootRom(long instant)
    {
        _resetWindowOpen = true;
        _resetWindowClosesAt = -1;
        StuckKeyBreaks = 0;
        _bootBreaks.Clear();

        // $F00B's defaults: port 0 is the mouse, the threshold is 1,1, the Y origin is the top, the
        // stick is in event mode — and the two latches start clear (§5.3). The encoder's phase is the
        // hand's, not the firmware's, so it survives; the accumulator is the firmware's and it clears.
        _mouseOn = true;
        _yOrigin = 1;
        _threshold[0] = 1;
        _threshold[1] = 1;
        _mouseAction = 0;   // $B4
        _maxX = 0;          // $AA/$AC
        _maxY = 0;
        _keyDeltaX = 1;     // $AE/$AF
        _keyDeltaY = 1;
        _scaleX = 0;        // $B2/$B3
        _scaleY = 0;
        _absoluteMode = false;
        _keycodeMode = false;
        _stickMode = StickMode.Events;
        _reportedStick = 0;
        _reportedTrigger = false;
        _reportedStick0 = 0;
        _reportedTrigger0 = false;
        _decoded[0] = 0;
        _decoded[1] = 0;
        _reportedButtons = 0;   // $C1 is a cell the reset clears; the compare is against zero
        _mouseEnabledInWindow = false;
        _mouseDisabled = false;
        _stickDisabled = false;
        _bothReporting = false;
        _monitorAt = long.MaxValue;
        _fireAt = long.MaxValue;
        _fireBits = 0;
        _fireSample = 0;
        _paused = false;   // $13's flag is one of the cells the boot clears (`ikbd.c:580-583`)

        // Both buffers are the ROM's RAM and the boot empties them (`ikbd.c:580-583`: the head, the
        // tail, the byte counts and the pause flag — the same statements run for the `$80` command
        // and for the pin). The command parse state goes with them — a half-typed command is not a
        // command — and so does the transmitter's pacing, which restarts with the boot's own byte.
        Array.Clear(_buffer);
        _count = 0;
        _missing = 0;
        _inputFull = false;
        _drainLeft = 0;
        _dataLeft = 0;
        Array.Clear(_ring);
        _ringWrite = 0;
        _ringRead = 0;
        _free = RingCells;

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

                // Held for the close, not sent: the self-test's answers are part of the boot's one
                // greeting batch (`ikbd.c:613-617` — the timer *is* the test's duration), and
                // nothing leaves during the window (`:1022`).
                _bootBreaks.Add((byte)(code | 0x80));
                StuckKeyBreaks++;
            }
        }

        Array.Clear(_previous);
        _column = 1;
        _pattern = 0x0002;
        _nextColumn = instant + ColumnTicks;

        // $F1 is not the boot's own byte: the ROM's timer sends it, and ends the window, 502 000
        // cycles later (`ikbd.c:617` arms it, `:637-651` both clears the flag and answers) — so
        // nothing leaves during the window, the stuck-key breaks above included, exactly as
        // IKBD_Send_Byte_Delay's early return does it (`:1022`).
        _windowAt = instant + ResetWindowTicks;
    }

    /// <summary>Bytes in the command buffer ($CC's counter).</summary>
    public int BufferCount => _count;

    /// <summary>The drive pattern, one bit low over the fifteen lines ($8C/$8D).</summary>
    public ushort Pattern => _pattern;

    /// <summary>True from the reset's own entry until the boot timer's 502 000 cycles have run (#238).</summary>
    public bool ResetWindowOpen => _resetWindowOpen;

    /// <summary>The instant the last reset window closed; -1 until one has.</summary>
    public long ResetWindowClosesAt => _resetWindowClosesAt;

    /// <summary>The armed close instant while the window is open; <see cref="long.MaxValue"/> when none is (#238).</summary>
    public long ResetWindowArmedAt => _windowAt;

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
        byte first = SampleColumn(_column);
        ApplyEvents(start + DebounceTicks);
        byte second = SampleColumn(_column);

        if (first != second)
        {
            Debounces++;
            _nextColumn = start + ColumnTicks;   // re-sample this column at the next pass
            return;
        }

        byte previous = _previous[_column - 1];

        // The port's pass rides the same instant the two reads agreed on: the pointer's pairs step,
        // the decoder counts, and the stick's switches are read on the same four pins (§5.2).
        PortPass();

        // $F3CB's dispatch is the guide's sentence "nothing but the joystick": while $17/$18 is on the
        // matrix still walks and its changes are not reported, so the key state stays right for the
        // moment the mode ends.
        bool monitoring = _stickMode is StickMode.Monitoring or StickMode.FireMonitoring;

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
            if (code == 0 || monitoring)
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
    byte SampleColumn(int column)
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

        // `ikbd.c:1022` — IKBD_Send_Byte_Delay returns early while the boot timer runs, so **nothing**
        // leaves the IKBD inside the reset window: a command's answer, a matrix change, the boot's own
        // stuck-key breaks. It is the window's second effect, beside the two latches (§5.3, #238).
        if (_resetWindowOpen)
        {
            ResetWindowDrops++;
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

        BytesSent++;
        _transmitAt = Clock + Keyboard.CharacterTicks;   // one byte at a time: the transmitter's own TDRE

        Keyboard.Receive(value, Clock);
    }

    // =========================================================================================
    // $FD9D/$FDCE–$FE29 — the clock: the RAM's own 1 ms output compare counts a second
    // (`_nextSecond`), `$1B` writes 1000 to it so the next tick is one second after the command
    // lands ($FA88), the six packed-BCD cells move with the ROM/Hatari limit table, and there is
    // no tick at all while the month cell is zero ($FDB6).
    // =========================================================================================

    /// <summary>The ROM's wrap limits per cell (YY MM DD hh mm ss): year never matches; month 13, hour 24, minute/second 60 are the DAA-incremented wrap markers (Hatari <c>val_max</c>, <c>ikbd.c:1117</c>).</summary>
    static readonly byte[] ClockMax = [0xFF, 0x13, 0x00, 0x24, 0x60, 0x60];

    /// <summary>
    /// The day wrap markers indexed by the raw BCD month − 1 (<c>$FED0</c>: <c>0x32</c> = 32, the
    /// first value past 31): February's 29 (non-leap), 30 on leap years; April/June/September/November
    /// 31; the rest 32. Month &gt; 0x12 clamps to the December row as Hatari does.
    /// </summary>
    static readonly byte[] DayMax = [0x32, 0x29, 0x32, 0x31, 0x32, 0x31, 0x32, 0x32, 0x31, 0, 0, 0, 0, 0, 0, 0x32, 0x31, 0x32];

    void TickSecond()
    {
        Seconds++;
        if (_tod[1] == 0)
        {
            return;   // $FDB6: month zero — the firmware never starts the clock
        }

        Increment();
    }

    /// <summary>
    /// $FDCE–$FE29: one cell at a time from the seconds backwards, DAA-incremented and compared with
    /// its limit; a match wraps the cell (month/day to 1, hour/minute/second to 0) and carries, and
    /// the year wraps naturally through the DAA's lost carry (99 → 00).
    /// </summary>
    void Increment()
    {
        for (int cell = 5; cell >= 0; cell--)
        {
            byte value = BcdAdjust((byte)(_tod[cell] + 1));
            byte limit;
            if (cell != 2)
            {
                limit = ClockMax[cell];
            }
            else
            {
                byte month = _tod[1] > 0x12 ? (byte)0x12 : _tod[1];
                limit = DayMax[month - 1];
                if (_tod[1] == 0x02)
                {
                    // $FDF8–$FE0E, the ROM's leap-year test on the raw BCD year: bit 4 adds ten,
                    // then the low two bits decide (BCD 24: 0x24 & 3 == 0; 96: 0x96+0x0A = 0xA0 & 3 == 0).
                    byte year = _tod[0];
                    if ((year & 0x10) != 0)
                    {
                        year += 0x0A;
                    }

                    if ((year & 0x03) == 0)
                    {
                        limit = 0x30;
                    }
                }
            }

            if (value != limit)
            {
                _tod[cell] = value;
                return;
            }

            _tod[cell] = (byte)(cell is 1 or 2 ? 1 : 0);
        }
    }

    /// <summary>The HD6301's DAA: a low nibble past 9 adds 6, then a high nibble past 0x90 adds 0x60 (carry lost — <c>ikbd.c:1076-1086</c>).</summary>
    static byte BcdAdjust(byte value)
    {
        if ((value & 0x0F) > 0x09)
        {
            value = (byte)(value + 0x06);
        }

        if ((value & 0xF0) > 0x90)
        {
            value = (byte)(value + 0x60);
        }

        return value;
    }

    static bool IsBcd(byte value) => (value & 0x0F) <= 9 && (value >> 4) <= 9;

    /// <summary>
    /// $F95B/$FA5B — <c>$1B</c>: six cells, and a cell that is not packed BCD is ignored; the ROM's
    /// <c>$FA88</c> then writes 1000 into the millisecond counter (<c>$80</c>), so the next tick is
    /// one full second after this command lands.
    /// </summary>
    void SetClock(long instant)
    {
        for (int cell = 0; cell < 6; cell++)
        {
            byte value = _buffer[cell + 1];
            if (IsBcd(value))
            {
                _tod[cell] = value;
            }
        }

        _nextSecond = instant + SecondTicks;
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

            // The pin's clear reaches this far (#214): the character that was on the wire when the
            // edge landed never arrives, and it is not counted as received.
            if (record.Instant < _receiveBarrier)
            {
                continue;
            }

            ReceiveByte((byte)record.Value, record.Instant);
            any = true;
        }

        return any;
    }

    /// <summary>
    /// The host's queued events up to <paramref name="until"/>, in arrival order. The scan calls it twice:
    /// once at the column's start and once 10 µs in, which is what makes the debounce a measurement
    /// rather than a comment. The pointer and the stick ride the same queue — an event stamped inside a
    /// column is visible to that column's second read, and the pair steps once per stable column.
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

        while (_pointerEvents.Count > 0 && _pointerEvents[0].Instant <= until)
        {
            (long _, int dx, int dy, bool left, bool right) = _pointerEvents[0];
            _pointerEvents.RemoveAt(0);

            // Port 0 scanned as a stick (a mouse command has not been the last one) has no encoder:
            // the counts are the host's hand on a device the machine is not reading (§5.2).
            if (_mouseOn)
            {
                _pending[0] += dx;
                _pending[1] += dy;
            }

            _buttons = (right ? 0x01 : 0x00) | (left ? 0x02 : 0x00);
            any = true;
        }

        while (_stickEvents.Count > 0 && _stickEvents[0].Instant <= until)
        {
            (long _, int port, int levels, bool trigger) = _stickEvents[0];
            _stickEvents.RemoveAt(0);
            if (port == 0)
            {
                _stick0 = levels;
                _trigger0 = trigger;
            }
            else
            {
                _stick = levels;
                _trigger = trigger;
            }

            any = true;
        }

        return any;
    }
}

/// <summary>
/// The stick's reporting modes, one per command the guide's table names (<c>$14</c> events,
/// <c>$15</c> interrogation, <c>$17</c> monitoring, <c>$18</c> the trigger, <c>$1A</c> off). The
/// firmware keeps them in one byte (<c>$CA</c>, bit 5 enabling and bits 0–4 naming the mode), which is
/// why they are mutually exclusive here too.
/// </summary>
public enum StickMode
{
    /// <summary><c>$14</c> — a record for each switch or trigger that changes (the default).</summary>
    Events,

    /// <summary><c>$15</c> — nothing unprompted; <c>$16</c> asks.</summary>
    Interrogation,

    /// <summary><c>$17</c> — the two-byte pair at the rate the command names.</summary>
    Monitoring,

    /// <summary><c>$18</c> — the trigger, eight samples to a byte.</summary>
    FireMonitoring,

    /// <summary><c>$1A</c> — no events at all until another mode command.</summary>
    Off,
}
