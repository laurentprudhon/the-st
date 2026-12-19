namespace TheST.Machine.Chips;

/// <summary>
/// The pins the MC6850 meets the machine on, besides its bus: <c>TXD</c> into the peer's <c>RXD</c>,
/// and <c>IRQ</c> into the MFP's <c>GPIP4</c> as one open-drain line the two ACIAs share.
///
/// <para>
/// <b>Both are levels and characters, never bits</b> (<c>design/input-path.md</c> §2, §4): a character
/// leaving the part takes one character time, and <see cref="Transmit"/> is called once for it at the
/// instant the data register was written — the byte cells are the model's unit. <c>IRQ</c> is
/// asserted for as long as the cause is present and enabled, which is why it is a bool and not a
/// pulse. A part with no peer (MIDI's, on this board) is constructed with no signals at all: its
/// <c>TXD</c> reaches nobody and its <c>IRQ</c> can never rise.
/// </para>
/// </summary>
public interface IAciaSignals
{
    /// <summary><c>TXD</c> (pin 6): a character left the part. The peer's register loads a character time later.</summary>
    void Transmit(byte value, long instant);

    /// <summary><c>IRQ</c> (pin 7, open drain, active low): true = asserted. Wired-OR into <c>GPIP4</c>.</summary>
    void Interrupt(bool asserted, long instant);
}

/// <summary>
/// The MC6850 ACIA — <c>U201</c>, the keyboard's, and <c>U200</c>, MIDI's, as <b>one class and two
/// instances</b> (<c>design/input-path.md</c> §2; ticket #145).
///
/// <para>
/// <b>The status byte is the datasheet's</b>, bit for bit — 0 <c>RDRF</c>, 1 <c>TDRE</c>, 2 <c>DCD</c>,
/// 3 <c>CTS</c>, 4 <c>FE</c>, 5 <c>OVRN</c>, 6 <c>PE</c>, 7 <c>IRQ</c> — and bit 7 <i>mirrors the
/// pin</i>: it is a level held while a receive cause is present and the receive interrupt is enabled,
/// never a pulse. <c>CTS</c> and <c>DCD</c> are tied low on this board, so neither ever applies; a bit
/// cell is not modelled at all, so <c>FE</c> and <c>PE</c> are always zero and the three non-stall
/// behaviours the datasheet names are the ones that exist here (no <c>CTS</c> inhibition, the new word
/// lost on overrun, no modem hang-up).
/// </para>
///
/// <para>
/// <b>The character is the unit of time, and its length is the word-select frame.</b> Start, data,
/// parity (where the field selects one) and stop bits are added from the control register's bits 4–2
/// — Hatari's <c>ACIA_Serial_Params</c> (<c>acia.c:198-207</c>) — at 500 kHz divided by the control
/// register's field: 640 ticks a bit at 32 MHz, so <b>40 960 ticks</b> for an eight-data-bit, no-parity,
/// one-stop character on the keyboard link (÷64, 7 812.5 baud) and <b>10 240</b> on MIDI's (÷16,
/// 31 250 baud); a 7E2 frame is eleven bits, 45 056 ticks at ÷64. <b><c>TDRE</c> returns one bit time
/// after a data write</b> (the datasheet's "within 1-bit time"): the byte waits in TDR, a second write
/// replaces it in place while the bit clock is running, and the bit clock's first tick commits it to the
/// shift register (<see cref="CommitPending"/>). The receive register loads one character after the
/// peer starts; both are arithmetic on the instant, and the only wakes the part holds are the pending
/// byte's bit clock and the instant a character completes. No bit cells, no per-byte wake: K3 stays open
/// (<c>design/emulator-limitations.md</c> §7).
/// </para>
///
/// <para>
/// <b>The control register's low two bits are a field with a fourth state</b>: <c>00</c> ÷1, <c>01</c>
/// ÷16, <c>10</c> ÷64, <c>11</c> master reset. The part has no reset pin, so a bus write is its only
/// reset, and EmuTOS makes both writes — <c>$03</c>, then <c>$96</c> (<c>RIE|RLTID|DIV64|D8N1S</c>) —
/// with a status read in between that answers <c>$02</c> (the datasheet's <c>TDRE</c> alone; the one
/// emulator-visible fact the reset carries, <c>hatari/src/ikbd.c</c>'s header records a demo
/// depending on it).
/// </para>
///
/// <para>
/// <b>The unprogrammed gate</b> (<c>design/input-path.md</c> §5.6 rule 1, Hatari <c>ikbd.c:1029-1035</c>):
/// until a divisor is programmed no character is accepted — the part itself is the only object that
/// knows the control register, so it drops the offer and counts it, and a boot's <c>$F1</c> cannot
/// arrive before TOS wrote <c>$96</c>.
/// </para>
///
/// <para>
/// <b>What the part does not model, named so it is not rediscovered as a bug</b>: the bit cells, the
/// start-bit synchroniser and the framing/parity detectors (K3, and the datasheet's own false-start
/// deletion); the transmitter-side interrupt (bits 5–6; the board programs <c>RLTID</c>, TX interrupt
/// disabled, and no software in the corpus enables it); <c>RTS</c> (pin 5, not connected on this
/// board); <c>CTS</c>/<c>DCD</c> (tied low); and the <c>BREAK</c> output. The record stream gains
/// nothing: the part's two crossings are the peer's character and the <c>IRQ</c> level, and both are
/// carried by the caller's own records — the MFP anchors every port level change it applies.
/// </para>
/// </summary>
public sealed partial class Acia6850 : Chip, IAciaView
{
    // ---- the status register's bits (datasheet; hatari/src/acia.c:159-166) -------------------
    public const byte Rdrf = 0x01;
    public const byte Tdre = 0x02;
    public const byte Dcd = 0x04;
    public const byte Cts = 0x08;
    public const byte Fe = 0x10;
    public const byte Ovrn = 0x20;
    public const byte Pe = 0x40;
    public const byte IrqBit = 0x80;

    /// <summary>The receive interrupt enable — control bit 7.</summary>
    public const byte ReceiveInterruptEnable = 0x80;

    /// <summary>The control field's master-reset state (bits 0–1 both set).</summary>
    public const byte MasterResetField = 0x03;

    /// <summary>
    /// Ticks of the 32 MHz oscillator in one bit at ÷1: the 500 kHz tap divided by one, so 64 ticks a
    /// bit and 640 a ten-bit character (<c>research/standard-parts-implementation.md</c> §5.3).
    /// </summary>
    public const int TicksPerBitAtDiv1 = 64;

    /// <summary>Start, eight data, one stop — the default frame's ten bits (the word-select field adds or removes parity and a stop).</summary>
    public const int BitsPerCharacter = 10;

    readonly Channel _receive;
    readonly Channel _transmit;
    readonly IAciaSignals? _signals;

    // ---- the part's state ---------------------------------------------------------------------
    byte _control;

    byte _rx;
    bool _full;
    bool _overrun;

    /// <summary>Control field 11 is not a divisor: nothing is accepted until a divisor is written.</summary>
    bool _programmed;

    int _divisor;

    /// <summary>
    /// The pending-TDR slot: a byte written while <c>TDRE</c> is clear waits here until the bit
    /// clock's first tick moves it to the shift register (datasheet "within 1-bit time"; Hatari's
    /// <c>ACIA_Write_TDR</c>/<c>ACIA_Prepare_TX</c> at <c>acia.c:895-922</c>). A second write replaces
    /// the byte in place, keeping the deadline and the original write instant.
    /// </summary>
    bool _pending;
    byte _pendingByte;
    long _pendingOrigin;
    long _pendingAt;

    bool _receiving;
    byte _incoming;
    long _loadAt;

    long _receiveSeq = long.MinValue;
    long _transmitSeq = long.MinValue;
    bool _offerReady;
    byte _offer;
    long _offerAt;

    bool _irq;

    /// <summary>Every register access — the witness the stub used to carry as <c>Reads</c>/<c>Writes</c>.</summary>
    public long Reads { get; private set; }

    public long Writes { get; private set; }

    /// <summary>Characters the part refused because no divisor was programmed (§5.6 rule 1).</summary>
    public long UnprogrammedDrops { get; private set; }

    /// <summary>Received words lost to an overrun — the new one, never the old (<c>OVRN</c>).</summary>
    public long OverrunsLost { get; private set; }

    /// <summary>Characters the peer started while one was still arriving — two bits on one line at once.</summary>
    public long Collisions { get; private set; }

    public Acia6850(Engine engine, int id, string name, Channel receive, Channel transmit, IAciaSignals? signals)
        : base(engine, id, name)
    {
        _receive = receive;
        _transmit = transmit;
        _signals = signals;
    }

    /// <summary>Starts the coroutine: a suspended part is a part the engine can wake at a load instant.</summary>
    public void Launch() => _ = Run();

    // ---- what the check and the next stage read ------------------------------------------------

    /// <summary>True once a divisor has been programmed since the last master reset.</summary>
    public bool Programmed => _programmed;

    /// <summary>1, 16 or 64 — 0 while unprogrammed.</summary>
    public int Divisor => _divisor;

    /// <summary>Ticks in one bit at the programmed divisor; 0 while unprogrammed.</summary>
    public long BitTicks => (long)_divisor * TicksPerBitAtDiv1;

    /// <summary>
    /// The frame's bit count from the word-select field (control bits 4–2), one start bit plus the
    /// data, parity and stop bits — the table of Hatari's <c>ACIA_Serial_Params</c> (<c>acia.c:198-207</c>):
    /// WS 0/1 = 7 data + parity + 2 stop, WS 2/3 = 7 data + parity + 1 stop, WS 4 = 8 data + 2 stop,
    /// WS 5 = 8 data + 1 stop, WS 6/7 = 8 data + parity + 1 stop.
    /// </summary>
    public int FrameBits
    {
        get
        {
            int wordSelect = (_control >> 2) & 0x07;
            int data = wordSelect < 4 ? 7 : 8;
            int parity = wordSelect is 0 or 1 or 2 or 3 or 6 or 7 ? 1 : 0;
            int stop = wordSelect is 0 or 1 or 4 ? 2 : 1;
            return 1 + data + parity + stop;
        }
    }

    /// <summary>Ticks in one character at the programmed divisor and word-select frame; 0 while unprogrammed.</summary>
    public long CharacterTicks => (long)_divisor * FrameBits * TicksPerBitAtDiv1;

    /// <summary>The receive register's contents — the last word it loaded.</summary>
    public byte Received => _rx;

    /// <summary><c>RDRF</c> as a state, for a check that needs the latch rather than the byte.</summary>
    public bool ReceiveFull => _full;

    /// <summary>The <c>IRQ</c> pin's level: true = asserted (low).</summary>
    public bool IrqAsserted => _irq;

    /// <summary>True while a character is arriving; the load instant is then a held wake.</summary>
    public bool Receiving => _receiving;

    /// <summary>
    /// The peer starts a character: <c>TXD</c>→<c>RXD</c> of the other end. The receive register loads
    /// at <paramref name="instant"/> + one character time, which is the only reason the part holds a
    /// wake. A peer that offers a byte with no divisor programmed is dropped and counted — the boot's
    /// <c>$F1</c> must not arrive before TOS writes <c>$96</c> (design §5.6 rule 1). A second offer
    /// while one is still arriving is refused: the line cannot carry two characters at once.
    /// </summary>
    public void Receive(byte value, long instant)
    {
        if (!_programmed)
        {
            UnprogrammedDrops++;
            return;
        }

        long at = Math.Max(instant, Clock);
        if (_receiving && at < _loadAt)
        {
            Collisions++;
            return;
        }

        Write(at, _receive, 0xFFFF, value);
    }

    // =========================================================================================
    // The register block. <paramref name="offset"/> is the address's bits 1…0 from the part's base
    // (the System Control Unit hands it <c>address &amp; 7</c>): bit 1 is the part's <c>RS</c> pin,
    // and bit 0 is the byte lane, so a part's odd address is the same register
    // (hatari/src/acia.c's header: $FFFC00.b and $FFFC02.b, and their aliases one byte above).
    // D6 — this odd alias is the model's design choice; both oracles list the odd bytes as void
    // (Hatari ioMemTabST/STE, Steem device_map.h). Named divergence, not an oracle law.
    // =========================================================================================

    public ushort Register(int offset, ushort value, bool isWrite, long instant)
    {
        if ((offset & 0x02) == 0)
        {
            return ControlOrStatus(value, isWrite, instant);
        }

        return Data(value, isWrite, instant);
    }

    ushort ControlOrStatus(ushort value, bool isWrite, long instant)
    {
        if (!isWrite)
        {
            Reads++;
            return Status(instant);
        }

        Writes++;
        WriteControl((byte)value, instant);
        return 0;
    }

    ushort Data(ushort value, bool isWrite, long instant)
    {
        if (isWrite)
        {
            Writes++;
            WriteTransmit((byte)value, instant);
            return 0;
        }

        Reads++;
        return ReadReceive(instant);
    }

    /// <summary>
    /// The status byte at this instant. <c>TDRE</c> is <b>computed from the write's instant</b>, never
    /// stored: a poll loop that arrives late must see it set, and a stored bit drifts the first time a
    /// wake is late (<c>the-st-virtual-chips</c>: a status that can be recomputed must be).
    /// </summary>
    public byte Status(long instant)
    {
        byte status = 0;

        if (_full)
        {
            status |= Rdrf;
        }

        if (TransmitterEmpty(instant))
        {
            status |= Tdre;
        }

        if (_overrun)
        {
            status |= Ovrn;
        }

        if (_irq)
        {
            status |= IrqBit;
        }

        return status;
    }

    /// <summary>
    /// <c>TDRE</c>: nothing has been written since the master reset and nothing waits in TDR, or the
    /// bit clock has reached the pending byte's deadline (the TDR→TSR transfer).
    /// </summary>
    public bool TransmitterEmpty(long instant) =>
        !_pending || instant >= _pendingAt;

    void WriteControl(byte value, long instant)
    {
        int field = value & 0x03;

        if (field == MasterResetField)
        {
            // The part's only reset (`research/standard-parts-implementation.md` §5.2): the receiver
            // and transmitter are initialized, the receive register and OVRN are cleared, a character
            // in flight is gone, the transmitter is empty, and there is no divisor again.
            _control = value;
            _full = false;
            _overrun = false;
            _receiving = false;
            _pending = false;
            _programmed = false;
            _divisor = 0;
            UpdateIrq(instant);
            return;
        }

        _control = value;
        _programmed = true;
        _divisor = field switch
        {
            0 => 1,
            1 => 16,
            _ => 64,
        };

        UpdateIrq(instant);
    }

    /// <summary>
    /// $TDR — the byte waits in the pending slot until the next bit clock rather than leaving at the
    /// write's instant. A write while <c>TDRE</c> is clear replaces the byte in place (the deadline and
    /// the origin stay: the bit timer is free-running) — Hatari's <c>ACIA_Write_TDR</c>.
    /// </summary>
    void WriteTransmit(byte value, long instant)
    {
        if (!_programmed)
        {
            UnprogrammedDrops++;
            return;
        }

        if (_pending && instant < _pendingAt)
        {
            _pendingByte = value;
            UpdateIrq(instant);
            return;
        }

        if (_pending)
        {
            CommitPending(_pendingAt);
        }

        _pending = true;
        _pendingByte = value;
        _pendingOrigin = instant;
        _pendingAt = instant + BitTicks;
        Write(instant, _transmit, 0xFFFF, value);   // wake this part's coroutine at the bit clock
        UpdateIrq(instant);
    }

    /// <summary>
    /// The bit clock's first tick: TDR moves to the shift register, <c>TDRE</c> sets, and the byte
    /// reaches the peer dated at the original write instant (the peer's own character time starts
    /// there, so an 8N1 byte arrives one character after the write and a 7E2 byte one 11-bit frame
    /// after it). Hatari's <c>ACIA_Prepare_TX</c>.
    /// </summary>
    void CommitPending(long instant)
    {
        _pending = false;
        _signals?.Transmit(_pendingByte, _pendingOrigin);
        UpdateIrq(instant);
    }

    byte ReadReceive(long instant)
    {
        byte answer = _rx;
        _full = false;

        // "OVRN is reset when the receive buffer is read" (design/input-path.md §2 item 3, and the
        // ticket's Done-when 3) — the datasheet clears it with the register, not with the status read.
        _overrun = false;
        UpdateIrq(instant);
        return answer;
    }

    /// <summary>
    /// The <c>IRQ</c> pin is the datasheet's level: low while a receive cause is present <b>and</b>
    /// <c>RIE</c> is set — the word in the buffer, or the overrun that lost one. <c>DCD</c> is tied low
    /// on this board and the transmitter's own cause is not modelled (bits 5–6, disabled by <c>$96</c>).
    /// </summary>
    void UpdateIrq(long instant)
    {
        bool level = (_control & ReceiveInterruptEnable) != 0 && (_full || _overrun);
        if (level == _irq)
        {
            return;
        }

        _irq = level;
        _signals?.Interrupt(level, instant);
    }

    // =========================================================================================
    // The coroutine: one held date, the instant a character completes. A register access is
    // answered on the bus cycle's instant and the chip may be asleep for a future load when it is —
    // which is why the receive offer is a log the coroutine subscribes to (<c>engine-seams.md</c>:
    // a chip awaiting only a date can never be woken by a write).
    // =========================================================================================

    async SimTask Run()
    {
        while (true)
        {
            DrainTransmit();

            if (TakeOffer())
            {
                StartCharacter();
                continue;
            }

            if (_receiving && Clock >= _loadAt)
            {
                CompleteCharacter();
                continue;
            }

            if (_pending && Clock >= _pendingAt)
            {
                CommitPending(Clock);
                continue;
            }

            long wake = long.MaxValue;
            if (_receiving && _loadAt < wake)
            {
                wake = _loadAt;
            }

            if (_pending && _pendingAt < wake)
            {
                wake = _pendingAt;
            }

            await WaitFor(wake, _receive, _receiveSeq, _transmit, _transmitSeq, default, 0, default, 0);
        }
    }

    /// <summary>
    /// Consumes the TDR-write markers: they are the wake cause for a byte whose deadline is a date the
    /// part armed only after seeing the write (<c>engine-seams.md</c>). The state was stored by the
    /// register access itself, so the record only advances the cursor.
    /// </summary>
    void DrainTransmit()
    {
        ValueLog log = Engine.Log(_transmit);
        for (int index = 0; index < log.Count; index++)
        {
            Record record = log[index];
            if (record.Seq <= _transmitSeq || record.Instant > Clock)
            {
                continue;
            }

            _transmitSeq = record.Seq;
        }
    }

    /// <summary>The newest offer this coroutine has not consumed — the part has no queue, one character at a time.</summary>
    bool TakeOffer()
    {
        ValueLog log = Engine.Log(_receive);
        for (int index = 0; index < log.Count; index++)
        {
            Record record = log[index];
            if (record.Seq <= _receiveSeq || record.Instant > Clock)
            {
                continue;
            }

            _receiveSeq = record.Seq;
            _offer = (byte)record.Value;
            _offerAt = record.Instant;
            _offerReady = true;
        }

        if (!_offerReady)
        {
            return false;
        }

        _offerReady = false;
        return true;
    }

    void StartCharacter()
    {
        _incoming = _offer;
        _loadAt = _offerAt + CharacterTicks;
        _receiving = true;
    }

    /// <summary>
    /// One character has arrived: the register loads, or — if it is still full — the new word is lost,
    /// the old stays, and <c>OVRN</c> is latched (<c>research/standard-parts-implementation.md</c>
    /// §5.2's datasheet sentence: "neither the receive buffer nor the RSR is overwritten").
    /// </summary>
    void CompleteCharacter()
    {
        _receiving = false;

        if (_full)
        {
            _overrun = true;
            OverrunsLost++;
        }
        else
        {
            _rx = _incoming;
            _full = true;
        }

        UpdateIrq(Clock);
    }
}
