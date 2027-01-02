namespace TheST.Machine.Chips;

/// <summary>
/// The Sound virtual chip — one timeline with three parts' pins on it. Ticket #157 built the PSG
/// (U202, `design/sound-path.md` §3); #158 the requester (U401's `SREQ`, `SLOAD` and the four-word
/// FIFO, the sample clock and the byte split, §4); #159 the Microwire link and the LMC1992 (U508,
/// §5). **#160 adds the committed stereo block** (§2, ADR 0018): the 250 kHz mix of the PSG, the
/// DMA's held latches and the LMC's selector/tone/volume, stamped with the frame's first tick.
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
public sealed partial class Sound : Chip, ISoundView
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

    /// <summary>
    /// The read latch: the unmasked byte a data-port write landed, or the masked stored register a
    /// select write named (`$FF` for a select above 15). `$FF8800` answers this byte, as both
    /// oracles do — an immediate read after writing `$FF` to a masked register shows `$FF`, while the
    /// stored and reselected value is masked.
    /// </summary>
    byte _readData;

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
    /// writes this log and subscribes to it, so the transfer start reaches its own run. Its own slot
    /// 0x55 (#528): 0x44 is `Channels.BlitterCommand`, and `Engine.Log` keys internal logs by id.
    /// </summary>
    public static readonly Channel MicrowireLog = Channels.Slot(0x55, "Microwire");

    ushort _mwWord;
    ushort _mwMask;

    /// <summary>The cursor over <see cref="MicrowireLog"/>'s records.</summary>
    long _mwSeq = long.MinValue;

    /// <summary>The cursor over <c>/RESET</c>'s records (#101).</summary>
    long _resetSeq = long.MinValue;

    /// <summary>How many asserting edges of <c>/RESET</c> have cleared the PSG since power-on (#101).</summary>
    public long Resets { get; private set; }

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

    // ---- the committed block (§2, ADR 0018) — the chip's audible state, never a record ---------
    // The audio counterpart of Video's screen: one 250 kHz stereo buffer, overwritten entry by
    // entry inside the run, stamped with the frame's first tick and its count. No per-entry, per-edge
    // or per-sample record: the counters and the DMA clock are advanced arithmetically and committed
    // as this block (`design/sound-path.md` §2, §6.2–§6.3).

    /// <summary>
    /// One entry per PSG tick, and the buffers are sized to the **widest** raster: 641 024 ÷ 128 =
    /// **5 008 entries** on the colour raster, 448 896 ÷ 128 = **3 507** on the SM124's. The published
    /// count is the raster's own (<see cref="BlockCount"/>), because the block follows the raster the
    /// picture follows (#184): a block that completed on the machine's frame while the picture completed
    /// on the SM124's put the two halves 1.428 rasters apart in time, and `NamesSameFrame` was false on
    /// mono by construction.
    /// </summary>
    public const int BlockEntries = (int)(Ticks.Frame / StepTicks);

    /// <summary>
    /// One signed DAC byte's level in the mix's 16-bit sample, before the two divisions below: a byte
    /// is 8 bits to the PSG's 4.
    /// </summary>
    const int DmaUnit = 256;

    /// <summary>
    /// The DMA's level against the PSG's: **3/4, Hatari's T3 calibration** — no datasheet or article
    /// source carries a number (`design/sound-path.md` §5.3, `research/lmc1992-implementation.md` §6).
    /// It is a model choice, and F4 is its falsifier, not a measurement.
    /// </summary>
    const int DmaLevel = 3;

    /// <summary>
    /// The two divisions of four Hatari's factor carries: the STE's YM table is the measured curve at
    /// half scale (`hatari/src/sound.c:784-786`), and the DMA low-pass's net gain is 4
    /// (`hatari/src/dmaSnd.c:1325-1338`) — so `−byte × 256 × 3 / 16` is Hatari's **byte × 48**
    /// (`dmaSnd.c:567`: `-((256*3/4)/4)/4`, its value in the block's units once the low-pass gain 4
    /// is counted). **#424: the model divided by 4 (byte × 192), 4× Hatari's level**; the table's own
    /// scale (`Ym2149Volume`) is Hatari's too, so the ratio between the two is now the oracle's.
    /// </summary>
    const int DmaDivider = 16;

    /// <summary>The gain unit: Q16 — "a gain in 1/256ths at ×65536", Hatari's own shape.</summary>
    const int GainOne = 65536;

    /// <summary>16-bit signed stereo, interleaved `L`/`R`: four bytes an entry.</summary>
    readonly short[] _block = new short[BlockEntries * 2];

    /// <summary>
    /// The last **published** block — the working buffer's content copied whole at the frame's end.
    /// `_block` is what the run fills, entry by entry; a reader at an arbitrary instant would get one
    /// frame's tail under the next frame's head. The host reads this instead, exactly as it reads
    /// Video's committed picture (<see cref="Video.Frame"/>), so that the two halves of the Emulator's
    /// frame snapshot are both stable and the pair can be taken at any instant.
    /// </summary>
    readonly short[] _published = new short[BlockEntries * 2];

    /// <summary>The current block's first tick — the raster frame's own origin (the counter's, not a grid of ours).</summary>
    long _blockStart;

    /// <summary>How many entries of the current block the run has filled.</summary>
    int _blockFilled;

    /// <summary>The counter's origin as this chip last saw it — how a re-timed raster is noticed (#184).</summary>
    long _seenOrigin;

    /// <summary>The last **completed** block's first tick, and its count — the header the host reads.</summary>
    long _blockStamp = -1;
    int _blockCount;

    long _blockCompletions;

    // ---- the mix's two tone shelves (§5.3: one first-order section a band, cascaded) ----------
    // Hatari's own shape: a first-order bass shelf multiplied by a first-order treble shelf gives
    // one biquad. The corners are the board's 6.8 nF **inflection** frequencies, not the datasheet's
    // 8.2 nF evaluation circuit and not the turnover names. The slope is `unknown` (F1): a one-pole
    // shelf between two breakpoints 5.9× apart is the datasheet-first reading, and F1 reopens it.
    int _toneB0;
    int _toneB1;
    int _toneB2;
    int _toneA1;
    int _toneA2;

    /// <summary>Each channel's filter state (direct form I) and its Q16 volume×fader gain.</summary>
    readonly int[] _toneX1 = new int[2];
    readonly int[] _toneX2 = new int[2];
    readonly int[] _toneY1 = new int[2];
    readonly int[] _toneY2 = new int[2];
    readonly int[] _gain = new int[2];

    // ---- the requester: the sample clock (SAMPMOD `$FF8920`/`$FF8921`, §4.2) -----------------
    byte _sampleMode;

    // ---- the requester: the four-word FIFO (§4.1) --------------------------------------------
    readonly ushort[] _fifo = new ushort[FifoDepth];
    int _fifoHead;
    int _fifoTail;
    int _fifoCount;

    /// <summary>The cursor over <c>SLOAD</c>'s records — a subscription's discriminator, never a count.</summary>
    long _loadSeq = long.MinValue;

    /// <summary>
    /// The instant of the next sample the divider will produce, while the channel plays.
    /// </summary>
    long _nextSample;

    /// <summary>
    /// The divider's fraction: the sub-tick phase of the sample grid, in 1/8 010 613 of a tick
    /// (<see cref="SampleRate.TicksFor"/>). The period is 639.16 ticks at 50 066 Hz, and this is the
    /// accumulator that carries the .16 — exact integer arithmetic, the MFP crystal's own mechanism.
    /// </summary>
    long _sampleRemainder;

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

    /// <summary>The System Control Unit: the chip asks it for the raster the block follows (#184).</summary>
    readonly SystemControlUnit? _control;

    /// <summary>
    /// The part at power-on: the declared reset seed, dated at the machine's own zero.
    /// <para>
    /// <paramref name="control"/> is the machine's System Control Unit — the block commits on the raster
    /// the picture commits on, so the length of a block is the counter's and not a constant of this
    /// chip's. A part built outside a machine (the Microwire bench's bare instance, which only reads its
    /// power-on state) has no raster: its counters run and its block never turns over.
    /// </para>
    /// </summary>
    public Sound(Engine engine, int id, string name, SystemControlUnit? control = null)
        : base(engine, id, name)
    {
        _control = control;
        Reset(0);
    }

    /// <summary>
    /// The part's power-on and <c>XRESET</c> state, in <paramref name="instant"/>'s terms: the
    /// register file cleared with <c>R14</c> seeded to <c>$FF</c> (no drive selected, side 0) — so
    /// <c>R7</c> = 0 makes both ports **inputs**, and the pull-ups make them read <c>$FF</c> — the
    /// counters at zero, the shift register at its seed, the FIFO empty and the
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
        _r[14] = 0xFF;
        Array.Clear(_page);
        _selected = 0;
        _readData = 0;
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

        // The block's grid is the raster's frame, anchored at the counter's own origin — a reset
        // mid-frame resumes where the counter stands, never on a grid of the chip's own (#184).
        Array.Clear(_block);
        Array.Clear(_published);

        long origin = _control?.FrameStart ?? 0;
        long frameOffset = Math.Max(0, instant - origin);

        _blockStart = origin;
        _seenOrigin = origin;
        _blockFilled = (int)Math.Min(frameOffset / StepTicks, BlockEntries);
        _blockStamp = -1;
        _blockCount = 0;
        _blockCompletions = 0;

        Array.Clear(_toneX1);
        Array.Clear(_toneX2);
        Array.Clear(_toneY1);
        Array.Clear(_toneY2);
        BuildTone();
        BuildGains();

        _fifoHead = 0;
        _fifoTail = 0;
        _fifoCount = 0;
        _nextSample = instant;
        _sampleRemainder = 0;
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
    /// What the YM2149's <c>RESET</c> pin clears at a runtime instant (#101): <c>R0</c>–<c>R15</c> and
    /// the register select — so both ports come up as inputs and read <c>$FF</c> — and the three tone
    /// counters, the noise generator and the envelope.
    ///
    /// <para>
    /// The counters keep their 250 kHz grid: the pin clears the partition's registers, not the
    /// oscillator's phase, so `_clock` stands where it stood and the next step counts from zero.
    ///
    /// <para>
    /// **The rest of this chip is not behind that pin.** <c>SAMPMOD</c>, the FIFO, the sample clock,
    /// the Microwire link and the LMC1992 belong to the DMA sound block (U401) and the LMC, which the
    /// instruction does not reset: Hatari's <c>customreset</c> calls <c>PSG_Reset</c> and not
    /// <c>DmaSnd_Reset</c>, and the LMC has no reset pin at all (P9). A warm reset therefore keeps the
    /// mixer's volume, the tone network and the samples the requester is draining, which is why this
    /// is a second entry point rather than a flag on <see cref="Reset"/>.
    /// </para>
    /// </summary>
    public void ResetPsg()
    {
        Array.Clear(_r);
        _r[14] = 0xFF;
        _selected = 0;
        _readData = 0;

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

        Array.Clear(_toneX1);
        Array.Clear(_toneX2);
        Array.Clear(_toneY1);
        Array.Clear(_toneY2);
        BuildTone();
        BuildGains();
    }

    /// <summary>
    /// Takes every `/RESET` record at or before this chip's clock (#101): the asserting edge reads the
    /// level at the chip's own clock, the cursor keeps the record from being applied twice, and the
    /// reset itself touches nothing the engine owns — its clock, its armed wakes, its date and this
    /// chip's record cursors are not the pin's to clear (ADR 0008 §2).
    /// </summary>
    void ApplyReset()
    {
        ValueLog log = Engine.Log(Wires.Reset);

        for (int index = log.IndexAfter(_resetSeq); index >= 0 && index < log.Count; index = log.IndexAfter(_resetSeq))
        {
            Record record = log[index];

            if (record.Instant > Clock)
            {
                break;
            }

            _resetSeq = record.Seq;

            if ((Engine.ValueAt(Wires.Reset, Clock) & 1) != 0)
            {
                // The counters' own history to the edge is real: the block is filled up to the
                // instant *before* the registers are cleared, so a reset can never leave the fill
                // and the counter on different steps (that mismatch is a block that never turns over).
                AdvanceTo(record.Instant);
                ResetPsg();
                Resets++;
            }
        }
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

        // The PSG's decode is even addresses only: `$FF8800` and its mirrors are the select pair's
        // address (`A1` low), `$FF8802` and its mirrors the data port (`A1` high). The odd byte of
        // each pair (`$FF8801`, `$FF8803`) is a void alias both oracles list: a read floats `$FF`,
        // a store is ignored (Hatari `PSG_ff880x_ReadByte`; Steem ior.cpp `0x88`).
        if ((offset & 0x01) != 0)
        {
            if (isWrite)
            {
                return 0;
            }

            Reads++;
            return 0xFF;
        }

        if ((offset & 0x02) == 0)
        {
            if (isWrite)
            {
                // The select register is eight bits on the YM2149 and is not masked to `$0F`:
                // select values 16–255 are stored, and a data write or read while one is selected
                // is ignored / answers `$FF` (Hatari `PSG_Set_SelectRegister`, psg.c:252–267;
                // Steem iow.cpp `0x88`). A select write also sets the read latch: the masked
                // stored register, or `$FF` when the select names no register.
                _selected = (byte)value;
                _readData = _selected < RegisterCount ? _r[_selected] : (byte)0xFF;
                Writes++;
                return 0;
            }

            // A read in address mode answers the **read latch**: the select is held, and a write
            // to the data port or a new select is what moves the latch. That is not a datasheet
            // sentence — the datasheet's read mode is the data port — it is what the board's
            // software assumes: EmuTOS's `Giaccess` and its port-A shadow
            // (`bios/sound.c:101-106`: `PSG->control = reg; … value = PSG->control;`) and
            // `set_psg_porta` (`bios/floppy.c:1411-1412`) read `$FF8800` back after selecting, and
            // Hatari models the same answer (`hatari/src/psg.c:510-530`).
            Reads++;
            return _readData;
        }

        if (!isWrite)
        {
            // #350 decision 3 (2026-12-15): the data port floats $FF on a read. Both oracles
            // agree (Hatari `PSG_ff880x_ReadByte`, psg.c:531–535, returns $FF for $FF8802/03;
            // Steem's case 0x88 answers only when `!(ad_byte & BIT_1)`, ior.cpp:437–467).
            // Uncertain: the datasheet's read mode names the data port, so the two oracles' $FF
            // at $FF8802 is accepted as family bus law rather than a die measurement.
            Reads++;
            return 0xFF;
        }

        if (_selected >= RegisterCount)
        {
            // No register exists for the select: the write is ignored (both oracles).
            return 0;
        }

        // The read latch takes the byte as written, before the register's implemented-bit mask
        // (Hatari `PSG_Set_DataRegister`: `PSGRegisterReadData = val` before masking, psg.c:320–345;
        // Steem iow.cpp `0x88`: `psg_reg_data=hibyte` before `ValidBits`).
        byte written = (byte)value;
        _readData = written;
        Store(_selected, written);
        Writes++;

        // The PSG register anchor (#451, Channels.PsgRegisters): one record per accepted data-port
        // write — the register (0–15) in bits 11–8 and the byte the port received (unmasked, as
        // the capture records it) in bits 7–0, full mask. The select write and the writes the chip
        // ignores (the odd alias, a data write with no register selected) append nothing, and the
        // record is an anchor, not a wake: no subscriber reads it.
        Write(instant, Channels.PsgRegisters, 0xFFFF, (ushort)((_selected << 8) | written));
        return 0;
    }

    /// <summary>
    /// The rest of the <c>SNDCS</c> page: the three 16-bit registers U401 decodes at
    /// <c>$FF8920</c> (SAMPMOD), <c>$FF8922</c> (the Microwire shift word) and <c>$FF8924</c> (its
    /// mask).
    /// <para>
    /// **U401 has A1–A6, CS and R/W only — no UDS/LDS and no A0** (`design/board-inventory.md`
    /// §3.5): a 68000 byte write presents its byte on both halves of D15–D0, so a byte write
    /// builds `(byte * 0x0101)` and lands the same byte on both halves of the 16-bit register
    /// (Steem `iow.cpp` `io_write_b`; #375). A byte read selects the lane: even address the high
    /// byte, odd the low byte. <paramref name="size"/> is 0 for a byte cycle and 1 for a word,
    /// and <paramref name="lane"/> is 0 on the even byte and 1 on the odd byte; word accesses are
    /// unchanged.
    /// </para>
    /// <para>
    /// **SAMPMOD** exists on bits 0–1 (rate) and bit 7 (mono/stereo); bits 2–3 do not exist
    /// (Steem `shifter.cpp:897` `&amp; 0x83`, `design/sound-path.md` §5.3). The high byte at
    /// `$FF8920` is an unused lane kept at `$00` (Hatari `$00`, Steem `$FF`: open split); the
    /// implemented mode is the low byte at `$FF8921`.
    /// </para>
    /// </summary>
    public ushort Page(int offset, ushort value, bool isWrite, long instant, int size = 1, int lane = 0)
    {
        int index = offset & 0xFF;
        bool isByte = size == 0;

        if (isWrite)
        {
            AdvanceTo(instant);
            byte written = (byte)(value & 0xFF);
            ushort word = isByte ? (ushort)(written * 0x0101) : value;

            if (index == 0x20 || index == 0x21)
            {
                // SAMPMOD's implemented bits: rate 0-1 and mono 7; a byte write duplicates the
                // byte across both halves, so the low byte is the written byte either way.
                _sampleMode = (byte)((word & 0xFF) & 0x83);
                Writes++;
                return 0;
            }

            if (index == 0x22 || index == 0x23)
            {
                if (_mwStart >= 0)
                {
                    // A data write while a transfer runs is ignored: no new transfer, no count
                    // increase, the running word unchanged (Hatari `dmaSnd.c:1205-1215`; Steem
                    // denies inside its latency window; #376).
                    return 0;
                }

                // The shift word: a word write is the register; a byte write duplicates the byte
                // on both halves (#375). Either starts a transfer — the part has no separate "go"
                // (`design/sound-path.md` §5.1).
                StartMicrowire(word, instant);
                Writes++;
                return 0;
            }

            if (index == 0x24 || index == 0x25)
            {
                // The mask: a write **during** a transfer aborts it — the Systematic Error demo
                // depends on it (`design/sound-path.md` §5.1, `research/gst-shifter-implementation.md`
                // §4.6), and the abort is the mask's write landing on a running shift. A byte write
                // duplicates the byte on both halves (Steem `iow.cpp` `io_write_b`, #375).
                if (_mwStart >= 0)
                {
                    _mwAborts++;
                    _mwStart = -1;
                }

                _mwMask = word;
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
            // The even byte is the unused high lane ($00, the open split vs Steem's $FF); the
            // word read composes that $00 with the implemented mode low byte.
            return isByte ? (ushort)0x00 : SampleMode;
        }

        if (index == 0x21)
        {
            return (ushort)(SampleMode & 0xFF);
        }

        if (index == 0x22 || index == 0x23)
        {
            ushort data = MicrowireData(instant);
            return isByte ? (ushort)(lane == 0 ? data >> 8 : data & 0xFF) : data;
        }

        if (index == 0x24 || index == 0x25)
        {
            ushort mask = MicrowireMask(instant);
            return isByte ? (ushort)(lane == 0 ? mask >> 8 : mask & 0xFF) : mask;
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
        AdvanceBlock(instant);
        AdvanceRequester(instant);
        AdvanceMicrowire(instant);
    }

    /// <summary>
    /// Fills the committed block up to <paramref name="instant"/>: one entry a 250 kHz step, each
    /// entry the state that step leaves — the PSG's three channels, the DMA's held latches and the
    /// LMC's selector, tone and volume, mixed once and written to the buffer. Not a record and not a
    /// wake: the block is state (ADR 0018), and a frame's entries cost one span clear when nothing is
    /// sounding and one arithmetic step each when something is.
    /// <para>
    /// <b>The frame is the raster's, not this chip's (#184).</b> The block ends where the counter that
    /// drives the picture ends — 5 008 entries on the colour raster, 3 507 on the SM124's — and begins
    /// at the counter's own origin (<see cref="SystemControlUnit.FrameStart"/>), so the snapshot's
    /// block and picture name the same frame on both tubes. A part with no System Control Unit has no
    /// raster and never turns its block over.
    /// </para>
    /// <para>
    /// The DMA's drain is applied at the step's own instant, **before** the entry is mixed, so a
    /// sample reaches the block on the entry where the sample clock produced it.
    /// </para>
    /// </summary>

    void AdvanceBlock(long instant)
    {

        if (_control is null)
        {
            // No raster, no block: the counters still run (the bare bench's rows read them), but a
            // part outside a machine has nothing to publish them against.
            long bare = (instant - _clock) / StepTicks;

            if (bare > 0)
            {
                AdvanceSteps(bare);
            }

            return;
        }

        int entries = BlockEntries;

        // **The counter's origin is the truth.** The field's line count is emergent (design/
        // beam-raster.md §4.3): the block's origin is the tube picture's FirstTick, and the block
        // covers the field from that wrap to the next — no predicted end, no tick-equality claim
        // with the picture (design §6.4). At each wrap the block filled so far is published and a
        // new one starts at the counter's own origin.
        long origin = _control.FrameStart;

        if (origin != _seenOrigin)
        {
            _seenOrigin = origin;

            if (origin != _blockStart)
            {
                if (_blockFilled > 0)
                {
                    PublishBlock();
                }

                _blockStart = origin;

                // steps between the chip's clock and the counter's origin stand on ticks no field
                // owns: the counters take them, no entry is written for them
                if (_clock < origin)
                {
                    long skip = (origin - _clock) / StepTicks;

                    if (skip > 0)
                    {
                        AdvanceSteps(skip);
                    }
                }

                _blockFilled = Math.Clamp((int)((_clock - origin) / StepTicks), 0, entries);
            }
        }

        while (_clock + StepTicks <= instant)
        {
            if (_blockFilled >= entries)
            {
                PublishBlock();
                _blockStart += (long)entries * StepTicks;
                _blockFilled = 0;
            }

            if (Quiet)
            {
                // Nothing can make a sample over this stretch: no level, no latch, no tape running,
                // the filter at rest. Clear the entries and move the counters in one division each.
                long steps = Math.Max(0, Math.Min((instant - _clock) / StepTicks, entries - _blockFilled));

                _block.AsSpan(_blockFilled * 2, (int)steps * 2).Clear();
                AdvanceSteps(steps);
                _blockFilled += (int)steps;
            }
            else
            {
                StepCounters();
                AdvanceRequester(_clock);
                MixEntry(_blockFilled);
                _blockFilled++;
            }
        }

        if (_blockFilled >= entries)
        {
            PublishBlock();
            _blockStart += (long)entries * StepTicks;
            _blockFilled = 0;
        }
    }

    /// <summary>
    /// One step of every generator — the block's own grain. The bulk form below is this rule applied
    /// `n` times; a check holds the two against each other, because a division that drifts from the
    /// counter it replaces is the one defect no entry-level row would see.
    /// </summary>
    void StepCounters()
    {
        _clock += StepTicks;

        for (int channel = 0; channel < 3; channel++)
        {
            int period = Math.Max(TonePeriod(channel), 1);

            if (++_toneCount[channel] >= period)
            {
                _toneCount[channel] = 0;
                _toneHigh[channel] = !_toneHigh[channel];
                _toneToggles[channel]++;
            }
        }

        // The noise counter is clocked at 125 kHz: one event every second step of the grid.
        if (++_noisePhase == 2)
        {
            _noisePhase = 0;

            if (++_noiseCount >= Math.Max(NoisePeriod, 1))
            {
                _noiseCount = 0;
                ShiftNoise();
                _noiseShifts++;
            }
        }

        if (++_envelopeCount >= Math.Max(EnvelopePeriod, 1))
        {
            _envelopeCount = 0;
            _envelopePosition = _envelopePosition == 95 ? 32 : _envelopePosition + 1;
            _envelopeSteps++;
        }
    }

    void AdvanceSteps(long steps)
    {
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
    /// True when nothing can make a sample over the interval the block is about to fill: no channel
    /// carries a level, both DAC latches hold zero, the requester is stopped with an empty FIFO and
    /// the tone filter is at rest. None of those can change without a register write (which advances
    /// first) or a drain (excluded by the stopped channel), so one reading covers the whole stretch —
    /// and it is what keeps a silent frame's 5 000 entries a span clear.
    /// </summary>
    bool Quiet =>
        !_playing
        && _fifoCount == 0
        && _leftLatch == 0
        && _rightLatch == 0
        && !Enveloped(0) && !Enveloped(1) && !Enveloped(2)
        && FixedLevel(0) + FixedLevel(1) + FixedLevel(2) == 0
        && _toneX1[0] == 0 && _toneX2[0] == 0 && _toneY1[0] == 0 && _toneY2[0] == 0
        && _toneX1[1] == 0 && _toneX2[1] == 0 && _toneY1[1] == 0 && _toneY2[1] == 0;

    // ---- the block's mix (§2, §5.3) ----------------------------------------------------------

    /// <summary>
    /// One entry: the PSG's three channels through the measured YM2149 volume table — a channel's
    /// level when its output is high and 0 when low (`Ym2149Volume`, Hatari's 16-level by 3-voice
    /// measurement) — gated by the LMC's selector, plus the two DAC latches as signed bytes — the DMA
    /// joining **after** the selector, which never attenuates it — through the tone shelves and the
    /// volume×fader gain, per channel.
    /// </summary>
    void MixEntry(int index)
    {
        int psgSide = LmcPsgPasses
            ? Ym2149Volume.Sum(ChannelLevelIndex(0), ChannelLevelIndex(1), ChannelLevelIndex(2))
            : 0;

        // The DAC's byte is a signed sample, and the negation and the 3/4 are Hatari's T3
        // calibration carried as this model's choice — no source has a number (`unknown`, F4).
        int dmaLeft = -((sbyte)_leftLatch * DmaUnit * DmaLevel) / DmaDivider;
        int dmaRight = -((sbyte)_rightLatch * DmaUnit * DmaLevel) / DmaDivider;

        _block[index * 2] = Sample(psgSide + dmaLeft, LeftChannel);
        _block[index * 2 + 1] = Sample(psgSide + dmaRight, RightChannel);
    }

    /// <summary>
    /// The channel's index into the measured volume table: **0** when its digital output is low or
    /// its level is 0, the envelope's own five bits when `M` is set, else the fixed four bits through
    /// Hatari's four-to-five map (`Ym2149Volume.FiveBit`). A disabled source holds the output high
    /// (<see cref="ChannelHigh"/>) — the YM's own OR — so a level-DAC's steady level reads its entry.
    /// </summary>
    int ChannelLevelIndex(int channel)
    {
        if (!ChannelHigh(channel))
        {
            return 0;
        }

        return Enveloped(channel) ? EnvelopeLevel : Ym2149Volume.FiveBit(FixedLevel(channel));
    }

    /// <summary>
    /// One channel's sample: the tone shelves (flat is the wire — the model bypasses a 0 dB digital
    /// filter rather than rounding one), then the volume and fader as one Q16 gain, then the block's
    /// 16-bit range. Direct form I, so the state a check reads is the signal it was fed.
    /// </summary>
    short Sample(int input, int channel)
    {
        int filtered = input;

        if (!ToneFlat)
        {
            long accumulator =
                ((long)_toneB0 * input) +
                ((long)_toneB1 * _toneX1[channel]) +
                ((long)_toneB2 * _toneX2[channel]) -
                ((long)_toneA1 * _toneY1[channel]) -
                ((long)_toneA2 * _toneY2[channel]);

            filtered = (int)((accumulator + (GainOne / 2)) >> 16);

            _toneX2[channel] = _toneX1[channel];
            _toneX1[channel] = input;
            _toneY2[channel] = _toneY1[channel];
            _toneY1[channel] = filtered;
        }

        long scaled = (((long)filtered * _gain[channel]) + (GainOne / 2)) >> 16;

        return (short)Math.Clamp(scaled, short.MinValue, short.MaxValue);
    }

    /// <summary>
    /// The block's first sample is the left channel, and the LMC's left fader is **function 5** —
    /// <see cref="LmcFader"/>'s index 1, whose ladder is the left channel's. The build first paired
    /// the block's left with the right fader; the check's two-fader row is what saw it.
    /// </summary>
    const int LeftChannel = 1;

    /// <summary>The block's second sample is the right channel — the right front fader, function 4.</summary>
    const int RightChannel = 0;

    /// <summary>True when both bands are at their 0 dB setting — the mix's filter is the wire.</summary>
    bool ToneFlat => _lmcBass == 6 && _lmcTreble == 6;

    /// <summary>
    /// The two shelves as one biquad, in Q16. Hatari's shape: a first-order low shelf times a
    /// first-order high shelf (`dmaSnd.c:1378-1426`), with the board's 6.8 nF **inflection**
    /// frequencies — 142.6 Hz and 10 176.1 Hz — as the corners and the 2 dB/step ladder as the gain.
    /// The slope is `unknown` (F1), and this is the datasheet-first reading Hatari also makes.
    /// </summary>
    void BuildTone()
    {
        double rate = Ticks.Second / (double)StepTicks;
        double bass = Math.Clamp(LmcBassDb, -12.0, 12.0);
        double treble = Math.Clamp(LmcTrebleDb, -12.0, 12.0);

        (double A1, double B0, double B1) low = LowShelf(bass, BassInflectionHz, rate);
        (double A1, double B0, double B1) high = HighShelf(treble, TrebleInflectionHz, rate);

        _toneA1 = Q(high.A1 + low.A1);
        _toneA2 = Q(high.A1 * low.A1);
        _toneB0 = Q(high.B0 * low.B0);
        _toneB1 = Q((high.B0 * low.B1) + (high.B1 * low.B0));
        _toneB2 = Q(high.B1 * low.B1);
    }

    /// <summary>The datasheet's master + fader cascade as one Q16 gain per channel.</summary>
    void BuildGains()
    {
        // Left is the left front fader (function 5), right the right one (function 4); the 0 dB
        // setting carries the datasheet's −1.0 dB absolute (LmcVolumeDb).
        _gain[1] = Q(Math.Pow(10.0, LmcChannelDb(1) / 20.0));
        _gain[0] = Q(Math.Pow(10.0, LmcChannelDb(0) / 20.0));
    }

    static int Q(double value) => (int)Math.Round(value * GainOne);

    static (double A1, double B0, double B1) LowShelf(double gainDb, double corner, double rate)
    {
        double magnitude = Math.Pow(10.0, gainDb / 20.0);
        double t = Math.Tan(Math.PI * corner / rate);
        double a1 = magnitude < 1.0 ? (t - magnitude) / (t + magnitude) : (t - 1.0) / (t + 1.0);
        double b0 = (((1.0 + a1) * (magnitude - 1.0)) / 2.0) + 1.0;
        double b1 = (((1.0 + a1) * (magnitude - 1.0)) / 2.0) + a1;
        return (a1, b0, b1);
    }

    static (double A1, double B0, double B1) HighShelf(double gainDb, double corner, double rate)
    {
        double magnitude = Math.Pow(10.0, gainDb / 20.0);
        double t = Math.Tan(Math.PI * corner / rate);
        double a1 = magnitude < 1.0
            ? ((magnitude * t) - 1.0) / ((magnitude * t) + 1.0)
            : (t - 1.0) / (t + 1.0);
        double b0 = 1.0 + (((1.0 - a1) * (magnitude - 1.0)) / 2.0);
        double b1 = a1 + (((a1 - 1.0) * (magnitude - 1.0)) / 2.0);
        return (a1, b0, b1);
    }

    /// <summary>
    /// The frame the block is filling, in ticks — **asked of the System Control Unit**, never a
    /// constant of this chip's: 641 024 on the colour raster, 448 896 on the SM124's (#184).
    /// </summary>
    long RasterTicks => _control is null ? 0 : (long)_control.RasterNow.LineTicks * _control.RasterNow.Lines;

    /// <summary>The entries one frame of the current raster holds: 5 008 colour, 3 507 mono.</summary>
    int RasterEntries => _control is null ? 0 : (int)(RasterTicks / StepTicks);

    /// <summary>
    /// The instant the block in flight ends: the counter's frame origin plus the raster's frame — the
    /// next frame boundary, and the one date a silent chip still owes (§6.1's fourth event).
    /// </summary>
    long BlockEnd => _blockStart + RasterTicks;

    /// <summary>
    /// The frame's block is complete: its first tick and its count are the header the host reads. The
    /// count is the entries actually filled — the raster's own, and shorter than the raster's when a
    /// mid-frame `$FF8260` write re-timed the counter under it.
    /// </summary>
    void PublishBlock()
    {
        _block.AsSpan().CopyTo(_published);
        _blockStamp = _blockStart;
        _blockCount = _blockFilled;
        _blockCompletions++;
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
            _nextSample += Rate.TicksFor(1, ref _sampleRemainder);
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
            _sampleRemainder = 0;
            _nextSample = instant + Rate.TicksFor(1, ref _sampleRemainder);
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
            ApplyReset();
            ConsumeLoads();
            ConsumeMicrowire();
            AdvanceTo(Clock);
            PublishRequest(Clock);

            long next;

            if (_playing || _fifoCount > 0)
            {
                // The sample clock, and **the frame boundary as well**: §6.1's fourth event is the
                // block's turn-over, and it is every chip's event, not only a stopped one's. Without
                // it a sounding chip's block published only when the sample clock next woke it, up to
                // one sample interval late (5 114 ticks at 6 258 Hz), which a host reading at the
                // boundary sees as the previous frame (`design/sound-path.md` §2.3). The boundary is
                // the raster's — the counter's own frame, not this chip's (#184).
                next = Math.Min(_nextSample, BlockEnd);
            }
            else
            {
                // The block's own frame boundary: the one wake a silent, stopped chip still owes the
                // host, because the block must turn over every frame whether or not it sounds
                // (§6.1's fourth event).
                next = BlockEnd;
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
            if (next <= Clock)
            {
                // the predicted block end has come due on the chip's own clock: the raster's wrap
                // may not have turned the frame over yet at this instant — look again one tick on
                next = Clock + 1;
            }

            await WaitFor(next, Wires.SoundLoad, _loadSeq, MicrowireLog, _mwSeq, Wires.Reset, _resetSeq, default, 0);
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
            ApplyLmcFrame(ShiftedFrame());
        }

        if (instant >= _mwDoneAt)
        {
            _mwStart = -1;
            _mwWord = 0;
        }
    }

    /// <summary>The mask's bits, MSB first, of which the last eleven are the frame the LMC latches.</summary>
    ushort ShiftedFrame()
    {
        int frame = 0;

        for (int bit = 15; bit >= 0; bit--)
        {
            if ((_mwMask & (1 << bit)) == 0)
            {
                continue;
            }

            frame = ((frame << 1) | ((_mwWord >> bit) & 1)) & 0x7FF;
        }

        return (ushort)frame;
    }

    /// <summary>
    /// The bits the LMC latches: those the mask shifts out, in the order they leave, of which **the last
    /// eleven** are its frame and the rest are clocked past it.
    /// <para>
    /// **The register's bit 0 is the stop bit and never leaves** (the mask at <c>$0FFE</c> clears it), so
    /// TOS writes <c>(command &lt;&lt; 1) | 1</c> and the command arrives at the LMC in bits 11..1 of the
    /// register. Reading bits 0..10 instead — this chip did until #291 — put the stop bit where the
    /// command's low bit belongs and dropped the device's top bit, so every frame TOS sent decoded as
    /// device 0 and was ignored: the LMC stayed at -80 dB while the BIOS believed it had opened it.
    /// The only guest that ever played a tone was one that spoke this chip's own wrong convention, which
    /// is the trap that hides a shared mistake (a generator and its checker written together agree).
    /// </para>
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

        // The register the frame writes is the one the next entry's sample must carry: the shelves and
        // the two gains are rebuilt at the latch, not read per entry.
        BuildTone();
        BuildGains();
    }

    /// <summary>How many of the sixteen bits have left the shift register, at an instant.</summary>
    int MicrowireBits(long instant) =>
        _mwStart < 0
            ? MicrowireShiftBits
            : (int)Math.Clamp((instant - _mwStart) / MicrowireBitTicks, 0, MicrowireShiftBits);

    /// <summary>
    /// `$FF8922` as a read answers it: the shift register, MSB-first — the written word shifted
    /// **left** by the bits that have left, so it reaches 0 at the sixteenth bit (#376; both
    /// oracles: Hatari `dmaSnd.c` `data << (16 - steps)`, Steem `ior.cpp` `Microwire.Data <<
    /// nShifts`). This is how EmuTOS waits (`bios/dmasound.c:152-165`:
    /// `while (DMASOUND->microwire_data != 0)`). Idle, it answers 0.
    /// </summary>
    ushort MicrowireData(long instant)
    {
        if (_mwStart < 0)
        {
            return 0;
        }

        int bits = MicrowireBits(instant);
        return bits >= MicrowireShiftBits ? (ushort)0 : (ushort)(_mwWord << bits);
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

    // ---- the block's own numbers (§2) -------------------------------------------------------

    /// <summary>
    /// The committed block: 16-bit signed stereo interleaved, `BlockCount` entries — the latest
    /// **completed** frame's, a stable copy the run no longer writes (ADR 0018 §1: the block is state).
    /// Read mid-frame it answers the last published block, never one frame's tail under the next's head.
    /// The host reads it; nothing in the machine does.
    /// </summary>
    public ReadOnlySpan<short> Block => _published;

    /// <summary>The last completed block's first machine tick — the stamp; −1 until the first frame ends.</summary>
    public long BlockFirstTick => _blockStamp;

    /// <summary>
    /// The last completed block's entry count: 0 before the first frame, then the raster's own —
    /// **5 008** on the colour raster, **3 507** on the SM124's (#184).
    /// </summary>
    public int BlockCount => _blockCount;

    /// <summary>How many frames' blocks the run has completed.</summary>
    public long BlockCompletions => _blockCompletions;

    /// <summary>How many entries of the current frame the run has filled.</summary>
    public int BlockEntriesFilled => _blockFilled;

    /// <summary>The Q16 gain the volume×fader cascade applies to a channel — the mix's own number.</summary>
    public int ChannelGain(int channel) => _gain[channel];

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
    /// (`design/sound-path.md` §3.2). The level and the mix are the block's (`MixEntry`).
    /// <para>
    /// **#160 corrected this expression's polarity.** <see cref="ToneEnabled"/> is true when the
    /// source is *enabled*, so the disabled case is `!ToneEnabled`: the form first written here
    /// (`ToneEnabled || high`) held every enabled channel high and made the square inaudible — a
    /// defect no #157 row could see, because those rows count toggles and never the gate the mix reads.
    /// </para>
    /// </summary>
    public bool ChannelHigh(int channel) =>
        (!ToneEnabled(channel) || _toneHigh[channel]) && (!NoiseEnabled(channel) || _noiseHigh);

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
    /// Port A's pins. Register 7 bit 6 (`IOA`) is the port's direction (1 = output); the port has
    /// pull-ups, so an input — or a direction register nobody wrote — reads <c>$FF</c>, which is also
    /// the state a deselected board is in: no drive selected, side 0 is bit 0 clear. The bits are the
    /// board's, not the keyboard's (`design/sound-path.md` §3.3): `IOA0` the floppy side select,
    /// `IOA1`/`IOA2` the two drive selects (all active low), then `RTS`, `DTR`, `STROBE`, the unused
    /// `GPO`, and a no-connect. The direction bits are the YM2149 datasheet's: bit 6 is port A (`IOA`),
    /// bit 7 port B (`IOB`) — the order this model had swapped until #371.
    /// </summary>
    public byte PortA => (_r[7] & 0x40) != 0 ? _r[14] : (byte)0xFF;

    /// <summary>Port B, the parallel port's data lines, on the same rule (direction bit 7, `IOB`).</summary>
    public byte PortB => (_r[7] & 0x80) != 0 ? _r[15] : (byte)0xFF;

    // ---- the requester's own numbers -------------------------------------------------------

    /// <summary>`SAMPMOD` — bits 0–1 the rate, bit 7 mono (Hatari's `&amp; 0x8f`).</summary>
    public ushort SampleMode => _sampleMode;

    /// <summary>True in mono: one byte a sample, two samples a word (§4.3).</summary>
    public bool Mono => (_sampleMode & 0x80) != 0;

    /// <summary>
    /// The rate the register selects: codes 0…3 are 6 258/12 517/25 033/50 066 Hz — the board's own
    /// divisions of its 8.010613 MHz oscillator (Hatari's STE table, `dmaSnd.c:215-218`; Steem's
    /// `sound_freq INIT(50066)`), which ADR 0001's idealisation had rounded to 6 250/12 500/25 000/50 000
    /// until #184.
    /// </summary>
    public SampleRate Rate => SampleRates.All[3 - (_sampleMode & 0x03)];

    /// <summary>
    /// The divider's period in whole oscillator ticks — 639 at 50 066 Hz, 5 114 at 6 258 Hz. The period
    /// is 639.16 ticks exactly, so the fraction lives in the divider's remainder
    /// (<see cref="SampleRate.TicksFor"/>); this is the whole part, for a reader, not the step.
    /// </summary>
    public long SampleTicks => Rate.TicksPerSample;

    /// <summary>How many words the four-word FIFO holds right now.</summary>
    public int FifoOccupancy => _fifoCount;

    /// <summary>`SREQ`'s level as the chip last published it: playing and not full.</summary>
    public bool SoundRequest => _sreqLevel;

    /// <summary>`SCNTL` bit 0 as the requester was told it.</summary>
    public bool Playing => _playing;

    /// <summary>The instant of the requester's next sample, while it plays.</summary>
    public long NextSample => _nextSample;

    /// <summary>
    /// M4 shape c2: `SREQ`'s level as it will stand at <paramref name="instant"/> once every record
    /// up to it is applied — the FIFO's occupancy after the loads and sample drains due by that
    /// instant, against its depth (`Run` applies `ConsumeLoads` before `AdvanceTo`). Lets the SCU
    /// read the requester's state without holding a subscription to the wire across every wake.
    /// </summary>
    public bool RequestOwedAt(long instant)
    {
        if (!_playing)
        {
            return false;
        }

        int count = _fifoCount;

        ValueLog loads = Engine.Log(Wires.SoundLoad);
        if (loads.HasRecordAfter(_loadSeq))
        {
            for (int index = loads.IndexAfter(_loadSeq); index >= 0 && index < loads.Count; index++)
            {
                Record record = loads[index];
                if (record.Instant > instant)
                {
                    break;
                }

                if (count < FifoDepth)
                {
                    count++;
                }
            }
        }

        if (_nextSample <= instant)
        {
            long next = _nextSample;
            long remainder = _sampleRemainder;
            bool phase = _monoPhase != 0;
            int guard = 0;
            while (next <= instant && guard++ < 1024)
            {
                if (Mono)
                {
                    if (phase)
                    {
                        phase = false;
                    }
                    else if (count > 0)
                    {
                        count--;
                        phase = true;
                    }
                }
                else if (count > 0)
                {
                    count--;
                }

                next += Rate.TicksFor(1, ref remainder);
            }
        }

        return count < FifoDepth;
    }

    /// <summary>
    /// M4 shape c2: the instant at which the FIFO next loses a word — the sample that will pop
    /// (`AdvanceRequester`'s arithmetic): the next sample itself, or one sample interval on when
    /// this is a mono word's second byte. `long.MaxValue` when nothing can pop.
    /// </summary>
    public long NextPopInstant()
    {
        if (!_playing && _fifoCount == 0)
        {
            return long.MaxValue;
        }

        long t = _nextSample;
        long remainder = _sampleRemainder;
        if (Mono && _monoPhase == 1)
        {
            t += Rate.TicksFor(1, ref remainder);
        }

        return t;
    }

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
