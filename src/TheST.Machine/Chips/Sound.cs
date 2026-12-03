namespace TheST.Machine.Chips;

/// <summary>
/// U202, the YM2149 — the PSG's sixteen registers, its three tone counters, the noise shift register,
/// the envelope generator and the two port latches (`design/sound-path.md` §3,
/// `research/standard-parts-implementation.md` §6). Ticket #157, the sound build's first stage.
///
/// <para>
/// <b>Its clock is <c>CLK2</c>'s 2 MHz, not a divider on <c>SCLK</c>.</b> Three witnesses agree: the
/// datasheet's 2 MHz maximum with <c>SEL</c> high (2.4576 MHz would be over the part's limit), Atari's
/// own prose ("the clock input is 2 MHz; the frequency response range is 30 Hz to 125 kHz") and the
/// arithmetic that closes it — 125 kHz is exactly 2 MHz ÷ 16, the noise generator's fastest setting
/// (§6.1). The old "from <c>SCLK</c>/4" provenance is 2.0027 MHz, a third of a percent sharp.
/// </para>
///
/// <para>
/// <b>The grain is 250 kHz and the counters are arithmetic.</b> Every generator is a formula over the
/// register file, and 250 kHz is the fastest edge in the part — the envelope counter at <c>EP</c> = 1 —
/// so no counter can change between two steps, and <see cref="Advance"/> moves all of them to the
/// instant the bus observes in one division each. There is no coroutine, no deadline and no record
/// here: the PSG asserts no wire, and the stereo block that consumes its state is #160's
/// (`design/sound-path.md` §6.1, §6.2).
/// </para>
///
/// <para>
/// <b>Two faces, two address blocks.</b> <see cref="Register"/> is the PSG at <c>$FF8800</c>/<c>$FF8802</c>
/// — the part decodes only <c>A1</c> (`hatari/src/sound.c`'s note: "only bit 1 of <c>$ff88xx</c> is
/// useful"), which is why the offset's bit 1 is the select/data split. <see cref="Page"/> is the rest
/// of the <c>SNDCS</c> page — <c>SAMPMOD</c> at <c>$FF8920</c>/<c>$FF8921</c> and the Microwire
/// latches at <c>$FF8922</c>/<c>$FF8924</c> — still the walking skeleton's flat store, and #158/#159's.
/// One register file would be the trap the study names ("three interfaces, one register file").
/// </para>
/// </summary>
public sealed class Sound
{
    /// <summary>The register array: sixteen bytes, <c>R0</c>–<c>R15</c>.</summary>
    public const int RegisterCount = 16;

    /// <summary>
    /// The counters' own grain: one step every 128 oscillator ticks — 250 kHz, four microseconds. It is
    /// <c>Clocks.Psg</c>'s 2 MHz divided by eight (16 ticks a PSG clock), and it is an integer by
    /// construction, which is why a period is a whole number of ticks and there is no floating point
    /// anywhere in this file.
    /// </summary>
    public const long StepTicks = 128;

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

    // ---- the SNDCS page's other registers (#158/#159) ----------------------------------------
    readonly byte[] _page = new byte[0x100];

    /// <summary>The part at power-on: the declared reset seed, dated at the machine's own zero.</summary>
    public Sound() => Reset(0);

    /// <summary>
    /// The part's power-on and <c>XRESET</c> state, in <paramref name="instant"/>'s terms: the
    /// register file cleared — so <c>R7</c> = 0 makes both ports **inputs**, and the pull-ups make them
    /// read <c>$FF</c> — the counters at zero, and the shift register at its seed.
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

        Reads = 0;
        Writes = 0;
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
        Advance(instant);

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
    /// The rest of the <c>SNDCS</c> page: <c>SAMPMOD</c> at <c>$FF8920</c>/<c>$FF8921</c> and the
    /// Microwire data and mask at <c>$FF8922</c>/<c>$FF8924</c> (`design/sound-path.md` §7 — both
    /// Sound's). Still the walking skeleton's flat store: the divider is #158's and the Microwire
    /// controller #159's, and until one of them lands this face answers what software wrote and nothing
    /// else (the "not built" path, ADR 0008's stub rule).
    /// </summary>
    public ushort Page(int offset, ushort value, bool isWrite)
    {
        if (isWrite)
        {
            _page[offset & 0xFF] = (byte)value;
            Writes++;
            return 0;
        }

        Reads++;
        return _page[offset & 0xFF];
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
    /// period is what makes that exact in <see cref="Advance"/>'s division rather than a special case.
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
    /// Moves every counter to <paramref name="instant"/> — a whole number of 250 kHz steps, with the
    /// remainder left pending in <see cref="_clock"/> so a long run of reads never drifts. The periods
    /// are constant between two calls (only a register write changes one, and a write advances first),
    /// so each generator is one division and one modulo, and the LFSR is the only loop.
    /// </summary>
    public void Advance(long instant)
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

    // ---- reported, never gated -------------------------------------------------------------

    /// <summary>Every write the software made, for the debug witness.</summary>
    public long Writes { get; private set; }

    /// <summary>Every read the software made.</summary>
    public long Reads { get; private set; }
}
