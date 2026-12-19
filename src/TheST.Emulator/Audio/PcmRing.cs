namespace TheST.Emulator.Audio;

/// <summary>
/// <para><b>The page's ring, stated once.</b> The samples the Emulator resamples are played from a ring
/// the <i>page</i> owns — an <c>AudioWorkletProcessor</c> on the device's own thread, because a socket
/// callback may never touch the audio clock and the audio clock may never wait for a socket
/// (`design/host-layer.md` §7, ADR 0018 §1). This type is that ring's rule in the Emulator's words, so
/// that it is arithmetic the harness can grade headlessly; <c>ui/audio-worklet.js</c> is its
/// transcription into the page, and the page's own rows witness the transcription.</para>
///
/// <para><b>One teachable rule: the ring is a jitter buffer of <see cref="DepthFrames"/> nominal frames
/// plus one quantum, kept at half fill by a tiny rate servo</b> (#416). A frame is 20 ms of machine
/// time — 960 samples at 48 000 Hz, 882 at 44 100 — so the depth is 3 008 and 2 774 and the target
/// fill is 1 504 and 1 387 (one and a half frames, ~31 ms of latency; the first version's one frame
/// plus a quantum was 1 088 / 1 010 with only 126 samples — 2.6 ms — of jitter headroom, and a real
/// browser's main thread/socket delivery jitters by more than that: the live page read thousands of
/// underruns and overruns an hour). The ring is <b>not</b> the block's 5 008 entries: those are
/// 250 kHz entries and would be 104 ms deep.</para>
///
/// <para><b>The servo.</b> <see cref="Fill"/> reads the ring through a fractional cursor — linear
/// interpolation between two adjacent samples — advancing by <c>1 + clamp(fill − target) × 10⁻⁵</c>
/// (at most ±0.1 %). The server's 50 Hz timer and the device's crystal cannot be the same clock; the
/// servo follows the device, so the fill stays near the target instead of drifting into a wall, and
/// the pitch error is bounded by a tenth of a percent (under two cents). It is the DAC's own clock
/// recovery, in the analog tail ADR 0018 §2 puts in the host.</para>
///
/// <para><b>Two counted events, one cause each.</b> A ring that runs dry writes <b>zeros for the whole
/// quantum</b>, counts one <see cref="Underruns"/> and returns — silence, never a stall, never a click,
/// because the audio thread cannot wait for the socket and the machine never waits for the audio thread.
/// A ring that overflows drops its <b>oldest</b> samples to make room for the newest, counts
/// <see cref="Overruns"/>, and resynchronises exactly as <see cref="BlockResampler"/> does on the server's
/// side: the backlog goes, latency never grows past the depth, and the loss is a number rather than a
/// stretched tone. The two counters are the same event seen from the two ends of the socket, which is why
/// the status bar shows both.</para>
/// </summary>
public sealed class PcmRing
{
    /// <summary>
    /// One device quantum: what <c>AudioWorkletProcessor.process</c> is handed — 128 frames, the Web
    /// Audio API's <c>renderQuantumSize</c>.
    /// </summary>
    public const int Quantum = 128;

    /// <summary>
    /// The nominal frame rate the depth is computed from — 20 ms, the 50 Hz family the colour raster's
    /// 20.032 ms belongs to (§7's "frames plus one quantum").
    /// </summary>
    public const int NominalFramesPerSecond = 50;

    /// <summary>
    /// The ring's depth in nominal frames — the jitter buffer's total latency in frames. Three frames
    /// plus one quantum: a frame of pacing and half a frame of headroom on either side of the target
    /// fill (~31 ms), enough for the milliseconds a browser's delivery jitters by (#416).
    /// </summary>
    public const int DepthFrames = 3;

    /// <summary>The servo's proportional gain: rate offset per sample of fill error.</summary>
    public const double ServoGainPerSample = 1e-5;

    /// <summary>The servo's largest rate offset — ±0.1 % of pitch (under two cents).</summary>
    public const double ServoMaxOffset = 0.001;

    /// <summary>The interleaved channels: left then right, as the block is.</summary>
    public const int ChannelCount = BlockResampler.ChannelCount;

    /// <summary>
    /// Three nominal frames plus one quantum, in output samples: 3 008 at 48 000 Hz, 2 774 at 44 100.
    /// A real colour frame is 962 samples at 48 000 (not the nominal 960 — 20.032 ms against 20.000),
    /// so a push leaves 2 046 samples of headroom above the target fill.
    /// </summary>
    public static int Depth(int hostRate) => (DepthFrames * (hostRate / NominalFramesPerSecond)) + Quantum;

    /// <summary>
    /// The ring's contents: interleaved stereo in −1…1, which is what the device wants and what the
    /// wire's 16-bit entry becomes on this side of it (one divide by 32 768).
    /// </summary>
    readonly float[] _ring;

    int _start;
    int _count;

    /// <summary>The read cursor, in samples from <see cref="_start"/> — fractional, carried across quanta.</summary>
    double _cursor;

    public PcmRing(int hostRate)
    {
        if (hostRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hostRate));
        }

        HostRate = hostRate;
        Capacity = Depth(hostRate);
        _ring = new float[Capacity * ChannelCount];
    }

    /// <summary>The device's rate, in samples a second — the page's <c>AudioContext.sampleRate</c>.</summary>
    public int HostRate { get; }

    /// <summary>How many output samples the ring holds — <see cref="Depth"/> of the rate.</summary>
    public int Capacity { get; }

    /// <summary>The fill the servo steers to — half the depth, the middle of the jitter window.</summary>
    public double Target => Capacity / 2.0;

    /// <summary>Output samples pushed and not yet played.</summary>
    public int Pending => _count;

    /// <summary>Quanta the ring could not fill: silence, counted — the page's half of a lost frame.</summary>
    public long Underruns { get; private set; }

    /// <summary>Pushes that had to drop a backlog: the page fell behind, and the oldest samples went.</summary>
    public long Overruns { get; private set; }

    /// <summary>Output samples those overruns dropped — the latency they bought back.</summary>
    public long DroppedSamples { get; private set; }

    /// <summary>Output samples played since the ring was built.</summary>
    public long Played { get; private set; }

    /// <summary>Output samples pushed since the ring was built.</summary>
    public long Pushed { get; private set; }

    /// <summary>
    /// Offers one frame's PCM — interleaved 16-bit stereo, as the wire carries it. A frame deeper than
    /// the ring keeps its newest <see cref="Capacity"/> samples; a full ring drops its oldest to make
    /// room, one overrun a push, however many samples went.
    /// </summary>
    public void Push(ReadOnlySpan<short> pcm)
    {
        int samples = pcm.Length / ChannelCount;
        if (samples == 0)
        {
            return;
        }

        if (samples > Capacity)
        {
            pcm = pcm[((samples - Capacity) * ChannelCount)..];
            samples = Capacity;
        }

        int room = Capacity - _count;
        if (samples > room)
        {
            int drop = samples - room;

            _start = (_start + drop) % Capacity;
            _count -= drop;
            _cursor = Math.Max(0.0, _cursor - drop);
            DroppedSamples += drop;
            Overruns++;
        }

        int slot = (_start + _count) % Capacity;
        for (int index = 0; index < samples; index++)
        {
            _ring[slot * ChannelCount] = pcm[index * ChannelCount] / 32_768f;
            _ring[(slot * ChannelCount) + 1] = pcm[(index * ChannelCount) + 1] / 32_768f;
            slot = (slot + 1) % Capacity;
        }

        _count += samples;
        Pushed += samples;
    }

    /// <summary>
    /// One device quantum: fills <paramref name="destination"/> (interleaved stereo, two entries a
    /// frame) from the ring through the fractional cursor and the servo, and zeros whatever the ring
    /// could not answer. Answers whether the quantum was full; a short one is <b>one</b> underrun,
    /// counted and returned, never waited for.
    /// </summary>
    public bool Fill(Span<float> destination)
    {
        int frames = destination.Length / ChannelCount;

        double error = _count - Target;
        double rate = 1.0 + Math.Clamp(error * ServoGainPerSample, -ServoMaxOffset, ServoMaxOffset);

        double cursor = _cursor;
        int filled = 0;
        int at = 0;

        while (filled < frames)
        {
            if (cursor >= _count)
            {
                break;
            }

            int index = (int)cursor;
            int slot = ((_start + index) % Capacity) * ChannelCount;
            float left = _ring[slot];
            float right = _ring[slot + 1];

            if (index + 1 < _count)
            {
                float fraction = (float)(cursor - index);
                int nextSlot = ((_start + index + 1) % Capacity) * ChannelCount;
                left += (_ring[nextSlot] - left) * fraction;
                right += (_ring[nextSlot + 1] - right) * fraction;
            }

            destination[at] = left;
            destination[at + 1] = right;
            at += ChannelCount;
            filled++;
            cursor += rate;
        }

        for (int index = filled; index < frames; index++)
        {
            destination[at] = 0f;
            destination[at + 1] = 0f;
            at += ChannelCount;
        }

        int consumed = (int)Math.Floor(cursor);
        if (consumed > _count)
        {
            consumed = _count;
        }

        if (consumed < 0)
        {
            consumed = 0;
        }

        _start = (_start + consumed) % Capacity;
        _count -= consumed;
        _cursor = _count == 0 ? 0.0 : cursor - consumed;

        Played += filled;

        if (filled < frames)
        {
            Underruns++;
            return false;
        }

        return true;
    }
}
