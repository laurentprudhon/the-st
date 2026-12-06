namespace TheST.Machine.Chips;

/// <summary>
/// The Sound virtual chip — one timeline with three parts' pins on it. Ticket #157 built the PSG
/// (U202, `design/sound-path.md` §3); **#158 adds the requester** (U401's `SREQ`, `SLOAD` and the
/// four-word FIFO, the sample clock and the byte split, §4). The Microwire link and the LMC1992
/// (U508) are #159's, and the committed stereo block is #160's.
///
/// <para>
/// <b>The PSG's clock is <c>CLK2</c>'s 2 MHz, not a divider on <c>SCLK</c>.</b> Three witnesses
/// agree: the datasheet's 2 MHz maximum with <c>SEL</c> high (2.4576 MHz would be over the part's
/// limit), Atari's own prose ("the clock input is 2 MHz; the frequency response range is 30 Hz to
/// 125 kHz") and the arithmetic that closes it — 125 kHz is exactly 2 MHz ÷ 16, the noise
/// generator's fastest setting (§6.1). The old "from <c>SCLK</c>/4" provenance is 2.0027 MHz, a third
/// of a percent sharp.
/// </para>
///
/// <para>
/// <b>The PSG's grain is 250 kHz and its counters are arithmetic.</b> Every generator is a formula
/// over the register file, and 250 kHz is the fastest edge in the part — the envelope counter at
/// <c>EP</c> = 1 — so no counter can change between two steps, and <see cref="AdvanceTo"/> moves all
/// of them to the instant the bus observes in one division each. There is no per-edge record.
/// </para>
///
/// <para>
/// <b>The requester is a coroutine, because its <c>SREQ</c> is a wire another chip subscribes
/// to.</b> A bus write cannot wake a chip that awaits a date
/// (<c>the-st-virtual-chips</c> <c>references/engine-seams.md</c>), so the System Control Unit wakes
/// the requester through <see cref="ChannelEnabled"/> on the <c>SCNTL</c> edge it holds, the slot it
/// grants arrives as a <c>SLOAD</c> record, and the chip publishes <c>SREQ</c> on level changes —
/// never one record per sample: the drains are arithmetic inside <see cref="AdvanceTo"/>, and the
/// run wakes only where the level can cross (a full FIFO's next drain, or the next refill).
/// </para>
/// </summary>
public sealed class Sound : Chip
{
    /// <summary>The register array: sixteen bytes, <c>R0</c>–<c>R15</c>.</summary>
    public const int RegisterCount = 16;

    /// <summary>
    /// The PSG counters' own grain: one step every 128 oscillator ticks — 250 kHz, four microseconds.
    /// It is <c>Clocks.Psg</c>'s 2 MHz divided by eight (16 ticks a PSG clock), and it is an integer by
    /// construction, which is why a period is a whole number of ticks and there is no floating point
    /// anywhere in this file.
    /// </summary>
    public const long StepTicks = 128;

    /// <summary>
    /// `SREQ`'s FIFO is **four 16-bit words** (eight bytes): Steem's
    /// <c>DIGITAL_SOUND_BUFFER_LEN = 4</c> (`shifter.h:56`) and Hatari's eight bytes
    /// (`dmaSnd.c:117`). The RTL reconstruction's depth-8 ring is the only 8-word claim, and the
    /// Shifter study records the real depth as **unknown, T3** (`design/sound-path.md` §4.1).
    /// </summary>
    public const int FifoDepth = 4;

    /// <summary>One `MWK` clock: eight `SCLK` ticks at 8 MHz — 32 of the master's 32 MHz ticks (1 Mbit/s).</summary>
    public const long MicrowireBitTicks = 32;

    /// <summary>How many bits the Shifter always shifts, whatever the mask lets out (§5.1).</summary>
    public const int MicrowireShiftBits = 16;

    /// <summary>The LMC's latch: eleven clocks at the head of the shift — 352 ticks, 11 µs.</summary>
    public const long MicrowireLatchTicks = 11 * MicrowireBitTicks;

    /// <summary>The Shifter's read-back: the whole sixteen-bit shift — 512 ticks, 16 µs.</summary>
    public const long MicrowireDoneTicks = MicrowireShiftBits * MicrowireBitTicks;

    /// <summary>The LMC1992's device address on the serial link: the two bits `10` (§2, Table I).</summary>
    public const int LmcDevice = 2;

    // ---- the register file -----------------------------------------------------------------
    readonly byte[] _r = new byte[RegisterCount];

    int _selected;

    /// <summary>The instant the counters stand on — the last 250 kHz step they were advanced to.</summary>
    long _clock;

    // ---- the three tone channels -----------------------------------------------------------
    // The counter counts **up** and resets when it reaches the period; a counter left at zero with a
    // period of one toggles every step. Both facts are measured on real silicon rather than read off
    // the Yamaha manual, which describes a countdown (`hatari/src/sound.c:44-57`).
    readonly int[] _toneCount = new int[3];
    readonly bool[] _toneHigh = new bool[3];
    readonly long[] _toneToggles = new long[3];

    // ---- the noise generator ----------------------------------------------------------------
    // The noise counter runs at 125 kHz — every second 250 kHz step — and the shift register is the
    // 17-stage LFSR the working implementations carry, not a formula the study records.
    int _noiseCount;
    int _noisePhase;
    int _noiseRegister = 1;
    bool _noiseHigh;
    long _noiseShifts;

    // ---- the envelope -----------------------------------------------------------------------
    // The counter runs at 32 × fE = 250 kHz ÷ EP, and a position is one step of the 32-value block
    // the shape is drawn from. `_envelopePosition` walks 0…95 and then loops over 32…95: the first
    // block is played once, the second and third repeat (`hatari/src/sound.c:1088-1090`).
    int _envelopeCount;
    int _envelopePosition;
    long _envelopeSteps;

    // ---- the SNDCS page's other registers (#158 SAMPMOD, #159 the Microwire) ------------------
    readonly byte[] _page = new byte[0x100];

    // ---- the Microwire link (§5.1) -----------------------------------------------------------
    // One bit a `MWK` clock: eight `SCLK` ticks at 8 MHz, i.e. 32 of the master's — so a 16-bit
    // shift is 512 ticks (16 µs) and the LMC's eleven clocks land at 352 (11 µs).
    /// <summary>
    /// The link's command log: a `$FF8922` write is a bus cycle, and a bus cycle cannot resume a
    /// coroutine that awaits a date (`the-st-virtual-chips`, `references/engine-seams.md`). The chip
    /// writes this log and subscribes to it, so the transfer start reaches its own run.
    /// </summary>
    public static readonly Channel MicrowireLog = Channels.Slot(0x44, "Microwire");

    ushort _mwWord;
    ushort _mwMask;

    /// <summary>The cursor over <see cref="MicrowireLog"/>'s records.</summary>
    long _mwSeq = long.MinValue;

    /// <summary>The instant the running transfer started, or -1 when the link is idle.</summary>
    long _mwStart = -1;

    long _mwLatchedAt;
    long _mwDoneAt;
    bool _mwLatched;

    long _mwTransfers;
    long _mwAborts;
    long _mwFrames;
    long _mwIgnored;

    // ---- the LMC1992 (§5.2, §5.3) — eight functions, six wired -------------------------------
    // The part has no read path: these are Sound's latches, written when ENABLE rises at the
    // eleventh clock, and the only way out of them is the mix (#160).
    int _lmcInput;                       // 0 = OPEN, 1 = INPUT1 (the PSG), 2/3/4 unused
    int _lmcBass = 6;                    // flat
    int _lmcTreble = 6;                  // flat
    int _lmcVolume;                      // 0 = −80 dB (the datasheet's power-up state)
    int _lmcRightFront;
    int _lmcLeftFront;
    int _lmcRightRear;
    int _lmcLeftRear;

    // ---- the requester: the sample clock (SAMPMOD `$FF8920`/`$FF8921`, §4.2) -----------------
    byte _sampleMode;

    // ---- the requester: the four-word FIFO (§4.1) --------------------------------------------
    readonly ushort[] _fifo = new ushort[FifoDepth];
    int _fifoHead;
    int _fifoTail;
    int _fifoCount;

    /// <summary>The cursor over <c>SLOAD</c>'s records — a subscription's discriminator, never a count.</summary>
    long _loadSeq = long.MinValue;

    /// <summary>The instant of the next sample the divider will produce, while the channel plays.</summary>
    long _nextSample;

    /// <summary>`SCNTL` bit 0 as the System Control Unit holds it: a stopped channel asks for nothing.</summary>
    bool _playing;

    /// <summary>The level last published on `Wires.SoundRequest` — a silent wire reads low, so this starts false.</summary>
    bool _sreqLevel;

    /// <summary>True once the coroutine runs — an unlaunched part is not in the machine and drives nothing.</summary>
    bool _launched;

    // ---- the requester: the split (§4.3) and the held latches (§4.4) --------------------------
    byte _leftLatch;
    byte _rightLatch;

    /// <summary>Mono: which half of the word the next sample takes — 0 the high byte, 1 the low.</summary>
    int _monoPhase;

    /// <summary>The word a mono sample is half-way through.</summary>
    ushort _monoWord;

    // ---- the requester's reported counters ---------------------------------------------------
    long _wordsLatched;
    long _samplesDrained;
    long _underruns;
    long _slotOverruns;
    long _requestEdges;

    /// <summary>The part at power-on: the declared reset seed, dated at the machine's own zero.</summary>
    public Sound(Engine engine, int id, string name)
        : base(engine, id, name) => Reset(0);

    /// <summary>
    /// The part's power-on and <c>XRESET</c> state, in <paramref name="instant"/>'s terms: the
    /// register file cleared — so <c>R7</c> = 0 makes both ports **inputs**, and the pull-ups make them
    /// read <c>$FF</c> — the counters at zero, the shift register at its seed, the FIFO empty and the
    /// two byte latches at 0 (silence before the first sample, §4.4).
    /// <para>
    /// The exact cleared state is **declared, not a datasheet fact**: a `RESET` pin exists, but no
    /// source says which latches it clears, so this is the seed the model chose
    /// (`design/emulator-limitations.md` §6, the reset row). The LFSR's seed is Hatari's
    /// (`RndRack = 1`, `hatari/src/sound.c:957`).
    /// </para>
    /// </summary>
    public void Reset(long instant)
    {
        Array.Clear(_r);
        Array.Clear(_page);
        _selected = 0;
        _clock = instant;

        Array.Clear(_toneCount);
        Array.Clear(_toneHigh);
        Array.Clear(_toneToggles);

        _noiseCount = 0;
        _noisePhase = 0;
        _noiseRegister = 1;
        _noiseHigh = false;
        _noiseShifts = 0;

        _envelopeCount = 0;
        _envelopePosition = 0;
        _envelopeSteps = 0;

        _sampleMode = 0;

        _mwWord = 0;
        _mwMask = 0;
        _mwStart = -1;
        _mwLatchedAt = 0;
        _mwDoneAt = 0;
        _mwLatched = false;
        _mwTransfers = 0;
        _mwAborts = 0;
        _mwFrames = 0;
        _mwIgnored = 0;
        _lmcInput = 0;
        _lmcBass = 6;
        _lmcTreble = 6;
        _lmcVolume = 0;
        _lmcRightFront = 0;
        _lmcLeftFront = 0;
        _lmcRightRear = 0;
        _lmcLeftRear = 0;

        _fifoHead = 0;
        _fifoTail = 0;
        _fifoCount = 0;
        _nextSample = instant;
        _playing = false;
        _monoPhase = 0;
        _monoWord = 0;
        _leftLatch = 0;
        _rightLatch = 0;
        _wordsLatched = 0;
        _samplesDrained = 0;
        _underruns = 0;
        _slotOverruns = 0;
        _requestEdges = 0;

        // The wire keeps its last record: a reset that was asking stops asking, and the level it
        // published is retracted here rather than left standing for a requester that is gone.
        if (_sreqLevel)
        {
            _sreqLevel = false;
            Write(instant, Wires.SoundRequest, 0xFFFF, 0x0000);
        }

        Reads = 0;
        Writes = 0;
    }

    /// <summary>
    /// Starts the requester's coroutine, at the instant the machine starts. A chip that is built but
    /// never launched drives no pin: the benches that run the System Control Unit against a scripted
    /// `SREQ` build `Sound` as a member of the machine and never start it, and their wire must stay
    /// theirs (the MFP bench's idiom, `engine-seams.md`).
    /// </summary>
    public void Launch()
    {
        _launched = true;
        _ = Run();
    }

    // ---- the bus ---------------------------------------------------------------------------

    /// <summary>
    /// One access to the PSG at <c>$FF8800</c>/<c>$FF8802</c> — the offset is the low byte of the
    /// address. The part decodes one line: <c>A1</c> low is address mode (a write fetches the register
    /// number, held "until the next address is fetched, and is not affected by the read, write, or
    /// inactive mode", §6.2), <c>A1</c> high is the data port, which answers the selected register.
    /// </summary>
    public ushort Register(int offset, ushort value, bool isWrite, long instant)
    {
        AdvanceTo(instant);

        if ((offset & 0x02) == 0)
        {
            if (isWrite)
            {
                // The part's select register is eight bits wide but its array is sixteen long; the
                // array's own width is the mask (`value & 0x0F`), which is what `$0F` reaching R15
                // means. The select *byte* cannot be read back — the part has no register for it.
                _selected = (byte)value & 0x0F;
                Writes++;
                return 0;
            }

            // A read in address mode answers the **selected register**: the select is held, and the
            // read latch is the data register's either way. That is not a datasheet sentence — the
            // datasheet's read mode is the data port — it is what the board's software assumes:
            // EmuTOS's `Giaccess` and its port-A shadow (`bios/sound.c:101-106`: `PSG->control =
            // reg; … value = PSG->control;`) and `set_psg_porta` (`bios/floppy.c:1411-1412`) read
            // `$FF8800` back after selecting, and Hatari models the same answer
            // (`hatari/src/psg.c:510-530`). Answering the released bus instead loses the shadow.
            Reads++;
            return _r[_selected];
        }

        if (!isWrite)
        {
            Reads++;
            return _r[_selected];
        }

        Writes++;
        Store(_selected, (byte)value);
        return 0;
    }

    /// <summary>
    /// The rest of the <c>SNDCS</c> page. **SAMPMOD** (<c>$FF8920</c>, and its byte at
    /// <c>$FF8921</c>) is this ticket's: bits 0–1 select the DMA rate, bit 7 mono/stereo, and the
    /// divider it programs is the requester's (§4.2, §5.2). The Microwire latches at
    /// <c>$FF8922</c>/<c>$FF8924</c> are still the walking skeleton's flat store — #159's.
    /// <para>
    /// The instant is the bus cycle's, because a rate written here takes effect at the next sample
    /// boundary the requester computes: a chip that read <see cref="Chip.Clock"/> would date a write
    /// a wake early.
    /// </para>
    /// </summary>
    public ushort Page(int offset, ushort value, bool isWrite, long instant)
    {
        int index = offset & 0xFF;

        if (isWrite)
        {
            AdvanceTo(instant);

            if (index == 0x20 || index == 0x21)
            {
                // The register is 16-bit at `$FF8920` and its byte at `$FF8921`; only bits 0–1 (the
                // rate) and bit 7 (mono) exist on the STE — Hatari masks the same way
                // (`dmaSnd.c:1027`, `& 0x8f`).
                _sampleMode = (byte)(value & 0x8F);
                Writes++;
                return 0;
            }

            if (index >= 0x22 && index <= 0x23)
            {
                // The shift word. A word write is the register; a byte write is its low half (the
                // 68000 puts a byte at an odd address on the low lane, which is the only half a
                // program can reach with `move.b`). Either starts a transfer — the part has no
                // separate "go" (`design/sound-path.md` §5.1).
                ushort word = index == 0x22 || (value & 0xFF00) == 0 ? value : (ushort)((_mwWord & 0xFF00) | (value & 0xFF));

                StartMicrowire(word, instant);
                Writes++;
                return 0;
            }

            if (index >= 0x24 && index <= 0x25)
            {
                // The mask: a write **during** a transfer aborts it — the Systematic Error demo
                // depends on it (`design/sound-path.md` §5.1, `research/gst-shifter-implementation.md`
                // §4.6), and the abort is the mask's write landing on a running shift.
                if (_mwStart >= 0)
                {
                    _mwAborts++;
                    _mwStart = -1;
                }

                _mwMask = index == 0x24 ? value : (ushort)((_mwMask & 0xFF00) | (value & 0xFF));
                Writes++;
                return 0;
            }

            _page[index] = (byte)value;
            Writes++;
            return 0;
        }

        Reads++;

        if (index == 0x20)
        {
            return SampleMode;
        }

        if (index == 0x21)
        {
            return (ushort)(SampleMode & 0xFF);
        }

        if (index >= 0x22 && index <= 0x23)
        {
            ushort data = MicrowireData(instant);
            return index == 0x22 ? data : (ushort)(data & 0xFF);
        }

        if (index >= 0x24 && index <= 0x25)
        {
            ushort mask = MicrowireMask(instant);
            return index == 0x24 ? mask : (ushort)(mask & 0xFF);
        }

        return _page[index];
    }

    /// <summary>
    /// Applies one write to the selected register. The implemented-bit widths are the datasheet's: the
    /// tone periods are 12 bits (eight fine, four coarse), the noise period five, a level register five
    /// (bit 4 is the envelope mode, bits 0–3 the fixed level), the envelope period sixteen and the shape
    /// four. <c>R7</c> is the one full byte — its top two bits are the ports' directions.
    /// </summary>
    void Store(int register, byte value)
    {
        switch (register)
        {
            case 0:
            case 2:
            case 4:
                _r[register] = value;
                ClampTone(register / 2);
                break;

            case 1:
            case 3:
            case 5:
                _r[register] = (byte)(value & 0x0F);
                ClampTone(register / 2);
                break;

            case 6:
                _r[register] = (byte)(value & 0x1F);
                ClampNoise();
                break;

            case 8:
            case 9:
            case 10:
                _r[register] = (byte)(value & 0x1F);
                break;

            case 11:
            case 12:
                _r[register] = value;
                ClampEnvelope();
                break;

            case 13:
                // A shape write restarts the envelope — position and counter both — which is how the
                // sync-buzzer effects are built; measured on real hardware by Hatari's author
                // (`hatari/src/sound.c:60-68`, `:1509-1514`).
                _r[register] = (byte)(value & 0x0F);
                _envelopePosition = 0;
                _envelopeCount = 0;
                break;

            default:
                _r[register] = value;
                break;
        }
    }

    /// <summary>
    /// A period written below the counter starts a new phase at the next step, and one written above it
    /// extends the current phase — the measured behaviour of a counter that counts up ("unlike what is
    /// written in Yamaha documentation", `hatari/src/sound.c:47-57`). Clamping the counter below the new
    /// period is what makes that exact in <see cref="AdvanceTo"/>'s division rather than a special case.
    /// </summary>
    void ClampTone(int channel)
    {
        int period = Math.Max(TonePeriod(channel), 1);
        if (_toneCount[channel] >= period)
        {
            _toneCount[channel] = period - 1;
        }
    }

    void ClampNoise()
    {
        int period = Math.Max(NoisePeriod, 1);
        if (_noiseCount >= period)
        {
            _noiseCount = period - 1;
        }
    }

    void ClampEnvelope()
    {
        int period = Math.Max(EnvelopePeriod, 1);
        if (_envelopeCount >= period)
        {
            _envelopeCount = period - 1;
        }
    }

    // ---- the counters ----------------------------------------------------------------------

    /// <summary>
    /// Moves every counter and the requester to <paramref name="instant"/> — the PSG to a whole number
    /// of 250 kHz steps with the remainder left pending in <see cref="_clock"/>, and the sample clock
    /// one byte at a time along the divider's grid. Monotone: an earlier instant is ignored.
    /// <para>
    /// The PSG's periods are constant between two calls (only a register write changes one, and a write
    /// advances first), so each generator is one division and one modulo, and the LFSR is the only loop.
    /// </para>
    /// </summary>
    public void AdvanceTo(long instant)
    {
        AdvanceCounters(instant);
        AdvanceRequester(instant);
        AdvanceMicrowire(instant);
    }

    void AdvanceCounters(long instant)
    {
        long steps = (instant - _clock) / StepTicks;

        if (steps <= 0)
        {
            return;
        }

        _clock += steps * StepTicks;

        for (int channel = 0; channel < 3; channel++)
        {
            long period = Math.Max(TonePeriod(channel), 1);
            long total = _toneCount[channel] + steps;
            long toggles = total / period;

            _toneCount[channel] = (int)(total % period);
            _toneToggles[channel] += toggles;

            if ((toggles & 1) != 0)
            {
                _toneHigh[channel] = !_toneHigh[channel];
            }
        }

        // The noise counter is clocked at 125 kHz: one event every second step of the grid.
        long noiseSteps = _noisePhase + steps;
        long shifts = noiseSteps / 2;
        _noisePhase = (int)(noiseSteps % 2);

        if (shifts > 0)
        {
            long period = Math.Max(NoisePeriod, 1);
            long total = _noiseCount + shifts;
            long events = total / period;

            _noiseCount = (int)(total % period);

            for (long index = 0; index < events; index++)
            {
                ShiftNoise();
            }

            _noiseShifts += events;
        }

        long envelopePeriod = Math.Max(EnvelopePeriod, 1);
        long envelopeTotal = _envelopeCount + steps;
        long envelopeEvents = envelopeTotal / envelopePeriod;

        _envelopeCount = (int)(envelopeTotal % envelopePeriod);

        if (envelopeEvents > 0)
        {
            long position = _envelopePosition + envelopeEvents;

            // 0…31 is the shape's first block, played once; past it the generator loops over 32…95
            // (blocks 1 and 2), which is one block shorter than three full passes.
            _envelopePosition = position < 32 ? (int)position : (int)(32 + ((position - 32) % 64));
            _envelopeSteps += envelopeEvents;
        }
    }

    /// <summary>
    /// One white-noise event: bit 0 leaves as the generator's level and the register shifts, the
    /// feedback being the exclusive-or of stages 17 and 14. The polynomial is **<c>inferred</c>** — the
    /// study records the noise *period* formula, not the sequence — and it is the working
    /// implementations' choice (`hatari/src/sound.c:968-980`: `RndRack>>1 ^ 0x12000`), pending a capture
    /// of a real STE's noise pin (`design/emulator-limitations.md` §6).
    /// </summary>
    void ShiftNoise()
    {
        bool high = (_noiseRegister & 1) != 0;

        _noiseRegister = high ? (_noiseRegister >> 1) ^ 0x12000 : _noiseRegister >> 1;
        _noiseHigh = high;
    }

    // ---- the requester: the sample clock and the split (§4.2–§4.4) --------------------------

    /// <summary>
    /// The sample clock and the byte split as arithmetic, the way the PSG's counters are: while the
    /// channel plays, every sample instant up to <paramref name="instant"/> is one byte out of the
    /// FIFO (two halves of a word in mono, where a word carries two samples), and the two
    /// <c>74F374</c>s hold the last byte each. An empty FIFO is an **underrun**: no byte is latched and
    /// the latches hold their value — a DC level, not silence (§4.4; Hatari returning 0 is a
    /// simplification, not evidence).
    /// </summary>
    void AdvanceRequester(long instant)
    {
        // The clock runs while the channel plays **and** while the FIFO still holds words: a frame
        // that ends with two words buffered plays those two out before the latches hold (§4.4's
        // "a one-shot frame that has ended" is the empty FIFO, not the stopped channel).
        while ((_playing || _fifoCount > 0) && _nextSample <= instant)
        {
            DrainSample();
            _nextSample += SampleTicks;
        }
    }

    /// <summary>
    /// One sample out of the FIFO. In stereo the word's high byte is the left channel and its low byte
    /// the right; in mono each byte is a sample, so the two halves of one word leave on two consecutive
    /// sample instants and both converters see the same byte (`dmaSnd.c:599-612` reads one byte per
    /// mono sample and feeds it to both channels).
    /// </summary>
    void DrainSample()
    {
        _samplesDrained++;

        if (Mono)
        {
            // Two samples a word, and the word stays in hand between them: the second sample takes
            // the low byte of the *same* word, never the next one's.
            if (_monoPhase == 1)
            {
                byte low = (byte)_monoWord;

                _monoPhase = 0;
                _leftLatch = low;
                _rightLatch = low;
                return;
            }

            if (_fifoCount == 0)
            {
                _underruns++;
                return;
            }

            _monoWord = Pop();
            byte high = (byte)(_monoWord >> 8);

            _monoPhase = 1;
            _leftLatch = high;
            _rightLatch = high;
            return;
        }

        if (_fifoCount == 0)
        {
            _underruns++;
            return;
        }

        ushort word = Pop();

        _leftLatch = (byte)(word >> 8);
        _rightLatch = (byte)word;
    }

    ushort Pop()
    {
        ushort word = _fifo[_fifoTail];
        _fifoTail = (_fifoTail + 1) % FifoDepth;
        _fifoCount--;
        return word;
    }

    /// <summary>
    /// One word on the rising edge of `SLOAD` — the slot the System Control Unit granted, whose fetched
    /// word the strobe's record carries (`design/sound-path.md` §4.1: "the sound port should latch the
    /// memory data on the rising edge"). A grant into a full FIFO is **dropped and counted**: the part
    /// has four words and no fifth cell, and a check that saw five latched would be watching a model
    /// that grew one.
    /// </summary>
    void Latch(ushort word)
    {
        if (_fifoCount >= FifoDepth)
        {
            _slotOverruns++;
            return;
        }

        _fifo[_fifoHead] = word;
        _fifoHead = (_fifoHead + 1) % FifoDepth;
        _fifoCount++;
        _wordsLatched++;
    }

    /// <summary>
    /// The channel's enable as the System Control Unit holds it (`SCNTL` bit 0). The requester's ask is
    /// gated by it, as Steem's <c>SREQ = SoundFifoIdx &lt; 4 &amp;&amp; SOUNDPLAY</c> is: a stopped
    /// channel asks for nothing (`SystemControlUnit.Sound.cs` §"a stopped channel's FIFO asks for
    /// nothing"). Called at the <c>SCNTL</c> write's own instant, because that write is the only thing
    /// that can raise the level and it cannot resume a coroutine by itself.
    /// </summary>
    public void ChannelEnabled(long instant, bool playing)
    {
        if (playing == _playing)
        {
            return;
        }

        _playing = playing;

        // The divider's phase starts at the enable: the first sample is one period later, and a
        // re-enable after a stop restarts the grid rather than replaying the samples it missed. Both
        // are model choices (§10's open rows): no source says whether the divider free-runs.
        if (playing)
        {
            _nextSample = instant + SampleTicks;
        }

        PublishRequest(instant);
    }

    /// <summary>
    /// `SREQ` — a level: "not full", held while the channel plays. One record per change, and none
    /// while the channel is stopped, so a machine whose sound never starts (every boot this tree makes
    /// today) carries no record from this face at all.
    /// </summary>
    void PublishRequest(long instant)
    {
        bool wanted = _playing && _fifoCount < FifoDepth;

        if (wanted == _sreqLevel)
        {
            return;
        }

        if (!_launched)
        {
            return;
        }

        _sreqLevel = wanted;
        _requestEdges++;
        Write(instant, Wires.SoundRequest, 0xFFFF, (ushort)(wanted ? 1 : 0));
    }

    /// <summary>
    /// The requester's coroutine: drain what the clock owes, publish the level, then sleep until the
    /// next thing that can move it — the next sample while the FIFO is full (its first drain is what
    /// raises `SREQ`), or the next `SLOAD` (a refill, or nothing at all while it is stopped).
    /// </summary>
    async ValueTask Run()
    {
        while (true)
        {
            ConsumeLoads();
            ConsumeMicrowire();
            AdvanceTo(Clock);
            PublishRequest(Clock);

            long next = long.MaxValue;

            if (_playing || _fifoCount > 0)
            {
                next = _nextSample;
            }

            if (_mwStart >= 0)
            {
                // The link's two instants are the run's own events (§6.1): the LMC latches at the
                // eleventh clock and the shift ends at the sixteenth.
                if (!_mwLatched)
                {
                    next = Math.Min(next, _mwLatchedAt);
                }

                next = Math.Min(next, _mwDoneAt);
            }

            // A date and two wires, whichever comes first: the refill's strobe, a new transfer's
            // start, or the link's own instant. `long.MaxValue` is the engine's "wire only" form —
            // it arms no date at all (a chip that armed one at the end of time would sit in the
            // queue for the rest of the run), and it is what an idle, stopped chip waits with.
            await WaitFor(next, Wires.SoundLoad, _loadSeq, MicrowireLog, _mwSeq, default, 0, default, 0);
        }
    }

    /// <summary>
    /// Applies every `SLOAD` record up to the chip's clock, once each — a cursor over the wire, so a
    /// record already latched can never fill the FIFO twice.
    /// </summary>
    /// <summary>
    /// Keeps the transfer log's cursor honest: the dates it set are the run's, so the scan only has to
    /// note that each record has been seen.
    /// </summary>
    void ConsumeMicrowire()
    {
        ValueLog log = Engine.Log(MicrowireLog);

        for (int index = log.IndexAfter(_mwSeq); index >= 0 && index < log.Count; index++)
        {
            Record record = log[index];

            if (record.Instant > Clock)
            {
                break;
            }

            _mwSeq = record.Seq;
        }
    }

    void ConsumeLoads()
    {
        ValueLog loads = Engine.Log(Wires.SoundLoad);

        for (int index = loads.IndexAfter(_loadSeq); index >= 0 && index < loads.Count; index++)
        {
            Record record = loads[index];

            if (record.Instant > Clock)
            {
                break;
            }

            _loadSeq = record.Seq;
            Latch(record.Value);
        }
    }

    // ---- the Microwire link (§5.1) ------------------------------------------------------------

    /// <summary>
    /// A `$FF8922` write: the sixteen-bit shift starts at this instant. Nothing is scheduled — the
    /// link's two instants are the arithmetic below, so the block's clock reaches them without a wake
    /// of its own (the run's date already carries the requester's next sample).
    /// </summary>
    void StartMicrowire(ushort word, long instant)
    {
        Write(instant, MicrowireLog, 0xFFFF, word);
        _mwWord = word;
        _mwStart = instant;
        _mwLatchedAt = instant + MicrowireLatchTicks;
        _mwDoneAt = instant + MicrowireDoneTicks;
        _mwLatched = false;
        _mwTransfers++;

        AdvanceMicrowire(instant);
    }

    /// <summary>
    /// The link's two events, at their own instants: **the LMC latches its frame when ENABLE rises**
    /// after the mask's eleven clocks (352 ticks), and the shift ends at sixteen (512), which is when
    /// the Shifter's registers answer 0 and the mask is back where it started. One event each, never
    /// a per-bit schedule (the owner's ruling on #27, `design/sound-path.md` §5.1).
    /// </summary>
    void AdvanceMicrowire(long instant)
    {
        if (_mwStart < 0)
        {
            return;
        }

        if (!_mwLatched && instant >= _mwLatchedAt)
        {
            _mwLatched = true;
            ApplyLmcFrame((ushort)(_mwWord & 0x7FF));
        }

        if (instant >= _mwDoneAt)
        {
            _mwStart = -1;
            _mwWord = 0;
        }
    }

    /// <summary>
    /// The eleven bits the LMC takes: the last nine before ENABLE are the function and its value, and
    /// the two before them select the device — `10` is the LMC1992 (`research/lmc1992-implementation.md`
    /// §2). A frame for another device is ignored and counted; the two rear faders are latched and
    /// heard by nothing, because only the front outputs reach the RCA jacks (§1).
    /// </summary>
    void ApplyLmcFrame(ushort frame)
    {
        int device = (frame >> 9) & 0x03;
        int function = (frame >> 6) & 0x07;
        int data = frame & 0x3F;

        if (device != LmcDevice)
        {
            _mwIgnored++;
            return;
        }

        _mwFrames++;

        switch (function)
        {
            case 0: _lmcInput = data & 0x07; break;
            case 1: _lmcBass = data & 0x0F; break;
            case 2: _lmcTreble = data & 0x0F; break;
            case 3: _lmcVolume = data & 0x3F; break;
            case 4: _lmcRightFront = data & 0x1F; break;
            case 5: _lmcLeftFront = data & 0x1F; break;
            case 6: _lmcRightRear = data & 0x1F; break;
            case 7: _lmcLeftRear = data & 0x1F; break;
        }
    }

    /// <summary>How many of the sixteen bits have left the shift register, at an instant.</summary>
    int MicrowireBits(long instant) =>
        _mwStart < 0
            ? MicrowireShiftBits
            : (int)Math.Clamp((instant - _mwStart) / MicrowireBitTicks, 0, MicrowireShiftBits);

    /// <summary>
    /// `$FF8922` as a read answers it: the unshifted remainder, so it reaches 0 at the sixteenth bit —
    /// which is exactly how EmuTOS waits (`bios/dmasound.c:152-165`: `while (DMASOUND->microwire_data
    /// != 0)`). Idle, it answers 0.
    /// </summary>
    ushort MicrowireData(long instant)
    {
        if (_mwStart < 0)
        {
            return 0;
        }

        int bits = MicrowireBits(instant);
        return bits >= MicrowireShiftBits ? (ushort)0 : (ushort)(_mwWord & ((1 << (MicrowireShiftBits - bits)) - 1));
    }

    /// <summary>
    /// `$FF8924` as a read answers it: the mask **rotated** by the bits shifted so far — the Shifter's
    /// own register, with no counterpart in the LMC's datasheet (`research/lmc1992-implementation.md`
    /// §2; Hatari's `DmaSnd_InterruptHandler_Microwire` rotates the same way).
    /// </summary>
    ushort MicrowireMask(long instant)
    {
        if (_mwStart < 0)
        {
            return _mwMask;
        }

        int bits = MicrowireBits(instant);
        return bits == 0 ? _mwMask : (ushort)((_mwMask << bits) | (_mwMask >> (16 - bits)));
    }

    // ---- the LMC1992's numbers (§5.3) ------------------------------------------------------

    /// <summary>True while a transfer runs — the state the abort test reads.</summary>
    public bool MicrowireShift => _mwStart >= 0;

    /// <summary>Transfers started since reset.</summary>
    public long MicrowireTransfers => _mwTransfers;

    /// <summary>Mask writes that landed on a running transfer — the abort.</summary>
    public long MicrowireAborts => _mwAborts;

    /// <summary>Frames the LMC latched (its device address, any function).</summary>
    public long LmcFrames => _mwFrames;

    /// <summary>Frames addressed to another device — ignored, and counted.</summary>
    public long LmcIgnoredFrames => _mwIgnored;

    /// <summary>The selector's code: 0 `OPEN`, 1 `INPUT1` (the PSG), 2/3/4 unused.</summary>
    public int LmcInput => _lmcInput;

    /// <summary>Bass code, 0…12 (6 is flat); 13–15 are undefined.</summary>
    public int LmcBass => _lmcBass;

    /// <summary>Treble code, 0…12 (6 is flat).</summary>
    public int LmcTreble => _lmcTreble;

    /// <summary>Master volume code, 0…40 (0 = −80 dB, 40 = 0 dB); 41–63 are undefined.</summary>
    public int LmcVolume => _lmcVolume;

    /// <summary>A fader's code, 0…20 (0 = −40 dB, 20 = 0 dB): 0 right front, 1 left front, 2/3 the unwired rear pair.</summary>
    public int LmcFader(int channel) => channel switch
    {
        0 => _lmcRightFront,
        1 => _lmcLeftFront,
        2 => _lmcRightRear,
        _ => _lmcLeftRear,
    };

    /// <summary>
    /// Master volume in dB: 2 dB a step from −80, and the datasheet's **−1.0 dB absolute** at the 0 dB
    /// setting (`research/lmc1992-implementation.md` §4). Codes above 40 are undefined; they clamp.
    /// </summary>
    public double LmcVolumeDb => (Math.Min(_lmcVolume, 40) * 2.0) - 80.0 - 1.0;

    /// <summary>A fader in dB: 2 a step from −40, 0 dB at code 20.</summary>
    public double LmcFaderDb(int channel) => (Math.Min(LmcFader(channel), 20) * 2.0) - 40.0;

    /// <summary>The channel's total attenuation — master + fader, the cascade the signal path implies.</summary>
    public double LmcChannelDb(int channel) => LmcVolumeDb + LmcFaderDb(channel);

    /// <summary>
    /// The datasheet's mute: volume at −80 dB **and** the selector `OPEN` gives 100 dB of attenuation.
    /// There is no mute code — a model that only wrote volume 0 would stop at 80 (§4, F3).
    /// </summary>
    public bool LmcMuted => _lmcVolume == 0 && _lmcInput == 0;

    /// <summary>The selector passes the PSG only when it is `INPUT1`; the DMA DACs join after it (§5.3).</summary>
    public bool LmcPsgPasses => _lmcInput == 1;

    /// <summary>Bass in dB: 2 a step, code 6 flat, ±12 dB at the ends.</summary>
    public double LmcBassDb => (_lmcBass - 6) * 2.0;

    /// <summary>Treble in dB, on the same ladder.</summary>
    public double LmcTrebleDb => (_lmcTreble - 6) * 2.0;

    /// <summary>The bass band's inflection frequency on this board's 6.8 nF: 142.6 Hz (`§5.3`).</summary>
    public const double BassInflectionHz = 142.6;

    /// <summary>The bass band's turnover frequency: 845 Hz.</summary>
    public const double BassTurnoverHz = 845.0;

    /// <summary>The treble band's inflection frequency: 10.18 kHz.</summary>
    public const double TrebleInflectionHz = 10_176.1;

    /// <summary>The treble band's turnover frequency: 1.65 kHz.</summary>
    public const double TrebleTurnoverHz = 1_648.2;

    // ---- the register file's own numbers ---------------------------------------------------

    /// <summary>The PSG register the last select named — read back through the data port.</summary>
    public int SelectedRegister => _selected;

    /// <summary>One of the sixteen registers, as the select/data pair left it.</summary>
    public byte Psg(int index) => _r[index & 0x0F];

    /// <summary>A tone channel's period, <c>TP</c>: eight fine bits and four coarse, so 12 bits.</summary>
    public int TonePeriod(int channel) => ((_r[(channel * 2) + 1] & 0x0F) << 8) | _r[channel * 2];

    /// <summary>The noise period, <c>NP</c>: five bits.</summary>
    public int NoisePeriod => _r[6] & 0x1F;

    /// <summary>The envelope period, <c>EP</c>: two full bytes, and the one register a byte write can't set.</summary>
    public int EnvelopePeriod => (_r[12] << 8) | _r[11];

    /// <summary>The envelope shape, <c>RD</c>: CONT bit 3, ATT bit 2, ALT bit 1, HOLD bit 0.</summary>
    public int EnvelopeShape => _r[13] & 0x0F;

    /// <summary>The three channels' square-wave levels, as the counters left them (true = high).</summary>
    public bool ToneHigh(int channel) => _toneHigh[channel];

    /// <summary>How many half-periods a channel has completed — a monotone count the checks read.</summary>
    public long ToneToggles(int channel) => _toneToggles[channel];

    /// <summary>The noise generator's level, as the last shift left it.</summary>
    public bool NoiseHigh => _noiseHigh;

    /// <summary>The 17-stage shift register's own state.</summary>
    public int NoiseRegister => _noiseRegister;

    /// <summary>How many noise events have happened.</summary>
    public long NoiseShifts => _noiseShifts;

    /// <summary>The envelope's five-bit output at the position the counter stands on.</summary>
    public int EnvelopeLevel
    {
        get
        {
            (int first, int step) = EnvelopeBlock(_envelopePosition / 32);
            return first + (step * (_envelopePosition & 31));
        }
    }

    /// <summary>The envelope's position: 0…31 for the shape's first block, 32…95 for the loop.</summary>
    public int EnvelopePosition => _envelopePosition;

    /// <summary>How many envelope steps have happened.</summary>
    public long EnvelopeSteps => _envelopeSteps;

    /// <summary>True when channel <paramref name="channel"/>'s level is the envelope's five bits (`M`).</summary>
    public bool Enveloped(int channel) => (_r[8 + channel] & 0x10) != 0;

    /// <summary>The channel's fixed four-bit level (`M` = 0).</summary>
    public int FixedLevel(int channel) => _r[8 + channel] & 0x0F;

    /// <summary>True when the channel's tone source is enabled — `R7`'s bit is a *disable* (zero enables).</summary>
    public bool ToneEnabled(int channel) => (_r[7] & (1 << channel)) == 0;

    /// <summary>True when the channel's noise source is enabled (`R7` bits 3–5, zero enables).</summary>
    public bool NoiseEnabled(int channel) => (_r[7] & (0x08 << channel)) == 0;

    /// <summary>
    /// The channel's digital output: the square AND the noise, each gated by its mixer bit — a high
    /// mixer bit disables the source, so `(tone | TA) &amp; (noise | NA)` is the datasheet's equation
    /// (`design/sound-path.md` §3.2). The level and the mix are #160's.
    /// </summary>
    public bool ChannelHigh(int channel) =>
        (ToneEnabled(channel) || _toneHigh[channel]) && (NoiseEnabled(channel) || _noiseHigh);

    /// <summary>
    /// One 32-step block of the selected shape, as (first value, step). The datasheet's shape figure
    /// decodes into one rule: block 0 is the ramp the ATT bit names; `CONT` low stops the shape at the
    /// bottom, `ALT` reverses the next period, and `HOLD` freezes it — at the ramp's end when the
    /// periods repeat, at its start when they alternate. The sixteen codes of the figure (0 = `\___`,
    /// 8 = `\\\\`, A = `\/\/`, B = `\---`, F = `/___`…) all come out of it.
    /// </summary>
    (int First, int Step) EnvelopeBlock(int block)
    {
        int shape = _r[13] & 0x0F;
        bool cont = (shape & 0x08) != 0;
        bool attack = (shape & 0x04) != 0;
        bool alternate = (shape & 0x02) != 0;
        bool hold = (shape & 0x01) != 0;

        (int First, int Step) first = attack ? (0, 1) : (31, -1);

        if (block == 0)
        {
            return first;
        }

        if (!cont)
        {
            return (0, 0);
        }

        int end = first.First + (31 * first.Step);

        if (hold)
        {
            return alternate ? (first.First, 0) : (end, 0);
        }

        if (block == 2)
        {
            return first;
        }

        return alternate ? (end, -first.Step) : first;
    }

    // ---- the ports -------------------------------------------------------------------------

    /// <summary>
    /// Port A's pins. Register 7 bit 7 is the port's direction (1 = output); the port has pull-ups, so
    /// an input — or a direction register nobody wrote — reads <c>$FF</c>, which is also the state a
    /// deselected board is in: no drive selected, side 0 is bit 0 clear. The bits are the board's, not
    /// the keyboard's (`design/sound-path.md` §3.3): `IOA0` the floppy side select, `IOA1`/`IOA2` the
    /// two drive selects (all active low), then `RTS`, `DTR`, `STROBE`, the unused `GPO`, and a
    /// no-connect.
    /// </summary>
    public byte PortA => (_r[7] & 0x80) != 0 ? _r[14] : (byte)0xFF;

    /// <summary>Port B, the parallel port's data lines, on the same rule (direction bit 6).</summary>
    public byte PortB => (_r[7] & 0x40) != 0 ? _r[15] : (byte)0xFF;

    // ---- the requester's own numbers -------------------------------------------------------

    /// <summary>`SAMPMOD` — bits 0–1 the rate, bit 7 mono (Hatari's `&amp; 0x8f`).</summary>
    public ushort SampleMode => _sampleMode;

    /// <summary>True in mono: one byte a sample, two samples a word (§4.3).</summary>
    public bool Mono => (_sampleMode & 0x80) != 0;

    /// <summary>
    /// The rate the register selects: codes 0…3 are 6.25/12.5/25/50 kHz, Hatari's STE table
    /// (`dmaSnd.c:215-218`: <c>6258, 12517, 25033, 50066</c>), carried here on the idealised timebase so
    /// every period is an exact whole number of ticks (ADR 0001).
    /// </summary>
    public SampleRate Rate => SampleRates.All[3 - (_sampleMode & 0x03)];

    /// <summary>The divider's period in oscillator ticks — 640 at 50 kHz, 5 120 at 6.25 kHz.</summary>
    public long SampleTicks => Rate.TicksPerSample;

    /// <summary>How many words the four-word FIFO holds right now.</summary>
    public int FifoOccupancy => _fifoCount;

    /// <summary>`SREQ`'s level as the chip last published it: playing and not full.</summary>
    public bool SoundRequest => _sreqLevel;

    /// <summary>`SCNTL` bit 0 as the requester was told it.</summary>
    public bool Playing => _playing;

    /// <summary>The instant of the requester's next sample, while it plays.</summary>
    public long NextSample => _nextSample;

    /// <summary>The left <c>74F374</c>'s byte — the high byte of the word in stereo.</summary>
    public byte LeftLatch => _leftLatch;

    /// <summary>The right <c>74F374</c>'s byte — the low byte of the word in stereo.</summary>
    public byte RightLatch => _rightLatch;

    /// <summary>Words latched off `SLOAD` since reset — the refills.</summary>
    public long WordsLatched => _wordsLatched;

    /// <summary>Samples the divider has taken, drained or not.</summary>
    public long SamplesDrained => _samplesDrained;

    /// <summary>Sample instants that found the FIFO empty — the level the latches hold.</summary>
    public long Underruns => _underruns;

    /// <summary>Grants that found the FIFO full — the slot's word was dropped.</summary>
    public long SlotOverruns => _slotOverruns;

    /// <summary>How many times `SREQ` changed level.</summary>
    public long RequestEdges => _requestEdges;

    // ---- reported, never gated -------------------------------------------------------------

    /// <summary>Every write the software made, for the debug witness.</summary>
    public long Writes { get; private set; }

    /// <summary>Every read the software made.</summary>
    public long Reads { get; private set; }
}
