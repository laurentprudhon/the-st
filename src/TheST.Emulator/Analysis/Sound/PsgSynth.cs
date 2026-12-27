namespace TheST.Emulator.Analysis.Sound;

/// <summary>
/// A small YM2149 renderer for the analysis layer (#561): the chip's three square-wave tone
/// channels, its noise generator, its hardware envelope and its mixer, stepped on the same 250 kHz
/// grid the machine's own chip uses (<see cref="StepsPerSecond"/> steps of 250 000 a second, so one
/// 20 ms video frame is <see cref="StepsPerTick"/> steps) and mixed through the measured volume
/// table (<see cref="YmLevels"/>).
/// <para>
/// <b>What it is not.</b> No STE DMA sound, no LMC1992 selector, gain or tone shelves: the clips are
/// the chip's own pin, unipolar and full scale (<see cref="YmLevels"/>), which is the scale the
/// machine's <c>Sound.Block</c> publishes — the board's capacitor that removes the DC and the LMC's
/// fader belong to the host's analog tail, not to this renderer.
/// </para>
/// <para>
/// <b>Single output.</b> The chip has one DAC: the three voices are summed inside it
/// (<see cref="YmLevels.Sum"/>), not on two stereo channels, so a clip is one mono channel — the
/// machine's own speaker is one cone.
/// </para>
/// </summary>
public sealed class PsgSynth
{
    /// <summary>The output grid a clip is written on: 44 100 samples a second.</summary>
    public const int Rate = 44_100;

    /// <summary>The chip's counter grid: a step every 128 ticks of the 32 MHz oscillator (250 kHz).</summary>
    public const int StepsPerSecond = 250_000;

    /// <summary>One video frame (20 ms) is 5 000 steps of the grid.</summary>
    public const int StepsPerTick = 5_000;

    /// <summary>One video frame (20 ms) is 882 samples at <see cref="Rate"/>.</summary>
    public const int SamplesPerTick = 882;

    readonly byte[] _r = new byte[16];
    readonly int[] _toneCount = new int[3];
    readonly bool[] _toneHigh = new bool[3];
    int _noisePhase;
    int _noiseCount;
    int _noiseRegister;
    bool _noiseHigh;
    int _envelopeCount;
    int _envelopePosition;

    public PsgSynth()
    {
        Reset();
    }

    /// <summary>The power-on / <c>/RESET</c> state the chip's own model resets to: R14 reads $FF, the noise register 1, the counters 0.</summary>
    public void Reset()
    {
        Array.Clear(_r);
        _r[14] = 0xFF;
        Array.Clear(_toneCount);
        Array.Clear(_toneHigh);
        _noisePhase = 0;
        _noiseCount = 0;
        _noiseRegister = 1;
        _noiseHigh = false;
        _envelopeCount = 0;
        _envelopePosition = 0;
    }

    /// <summary>The register's byte as the chip holds it (masked to the implemented bits).</summary>
    public byte Register(int register) => _r[register & 0x0F];

    /// <summary>
    /// One write to register <paramref name="register"/> — the data port, with the register number
    /// the select byte named. The masks are the datasheet's and the machine's: tone periods 12 bits,
    /// the noise period 5, a level register 5 (bit 4 the envelope mode), the envelope period 16 and
    /// the shape 4; a shape write restarts the envelope's position and counter.
    /// </summary>
    public void Write(int register, int value)
    {
        int index = register & 0x0F;
        byte written = (byte)value;
        switch (index)
        {
            case 0:
            case 2:
            case 4:
                _r[index] = written;
                ClampTone(index / 2);
                break;

            case 1:
            case 3:
            case 5:
                _r[index] = (byte)(written & 0x0F);
                ClampTone(index / 2);
                break;

            case 6:
                _r[index] = (byte)(written & 0x1F);
                ClampNoise();
                break;

            case 8:
            case 9:
            case 10:
                _r[index] = (byte)(written & 0x1F);
                break;

            case 11:
            case 12:
                _r[index] = written;
                ClampEnvelope();
                break;

            case 13:
                _r[index] = (byte)(written & 0x0F);
                _envelopePosition = 0;
                _envelopeCount = 0;
                break;

            default:
                _r[index] = written;
                break;
        }
    }

    /// <summary>One step of the counter grid: the three tone dividers, the noise shift and the envelope walk.</summary>
    public void Step()
    {
        for (int channel = 0; channel < 3; channel++)
        {
            int period = Math.Max(TonePeriod(channel), 1);
            if (++_toneCount[channel] >= period)
            {
                _toneCount[channel] = 0;
                _toneHigh[channel] = !_toneHigh[channel];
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
            }
        }

        if (++_envelopeCount >= Math.Max(EnvelopePeriod, 1))
        {
            _envelopeCount = 0;
            _envelopePosition = _envelopePosition == 95 ? 32 : _envelopePosition + 1;
        }
    }

    /// <summary>
    /// The chip's mixed output for the counters' current state, 0 … <see cref="YmLevels.Max"/>: a
    /// channel contributes its five-bit level when its digital output is high (a disabled source
    /// holds the output high) and 0 when it is low, and the three are read through the measured
    /// table.
    /// </summary>
    public int Level() =>
        YmLevels.Sum(ChannelLevelIndex(0), ChannelLevelIndex(1), ChannelLevelIndex(2));

    int ChannelLevelIndex(int channel)
    {
        if (!ChannelHigh(channel))
        {
            return 0;
        }

        return Enveloped(channel) ? EnvelopeLevel : YmLevels.FiveBit(FixedLevel(channel));
    }

    /// <summary>The channel's digital output: the square AND the noise, each gated by its mixer bit (a 1 bit disables the source).</summary>
    bool ChannelHigh(int channel) =>
        ((_r[7] & (1 << channel)) != 0 || _toneHigh[channel])
        && ((_r[7] & (0x08 << channel)) != 0 || _noiseHigh);

    bool Enveloped(int channel) => (_r[8 + channel] & 0x10) != 0;

    int FixedLevel(int channel) => _r[8 + channel] & 0x0F;

    int TonePeriod(int channel) => ((_r[(channel * 2) + 1] & 0x0F) << 8) | _r[channel * 2];

    int NoisePeriod => _r[6] & 0x1F;

    int EnvelopePeriod => (_r[12] << 8) | _r[11];

    /// <summary>The envelope's five-bit output at the position the counter stands on.</summary>
    int EnvelopeLevel
    {
        get
        {
            (int first, int step) = EnvelopeBlock(_envelopePosition / 32);
            return first + (step * (_envelopePosition & 31));
        }
    }

    /// <summary>One white-noise event: bit 0 leaves as the level, the register shifts with Hatari's 0x12000 polynomial.</summary>
    void ShiftNoise()
    {
        bool high = (_noiseRegister & 1) != 0;
        _noiseRegister = high ? (_noiseRegister >> 1) ^ 0x12000 : _noiseRegister >> 1;
        _noiseHigh = high;
    }

    /// <summary>One 32-step block of the selected shape as (first value, step) — the datasheet's figure decoded into one rule.</summary>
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

    /// <summary>A period written below the running counter starts a new phase at the next step (the measured rule); the counter is clamped under the new period.</summary>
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
}
