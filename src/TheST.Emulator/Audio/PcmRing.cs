namespace TheST.Emulator.Audio;

/// <summary>
/// <para><b>The page's ring, stated once.</b> The samples the Emulator resamples are played from a ring
/// the <i>page</i> owns — an <c>AudioWorkletProcessor</c> on the device's own thread, because a socket
/// callback may never touch the audio clock and the audio clock may never wait for a socket
/// (`design/host-layer.md` §7, ADR 0018 §1). This type is that ring's rule in the Emulator's words, so
/// that it is arithmetic the harness can grade headlessly; <c>ui/audio-worklet.js</c> is its
/// transcription into the page, and the page's own rows witness the transcription.</para>
///
/// <para><b>One teachable rule: the depth is one frame plus one quantum, in output samples.</b> A frame
/// is 20 ms of machine time — 960 samples at 48 000 Hz, 882 at 44 100 — and the device renders in
/// <see cref="Quantum"/>-frame blocks (128, the <c>AudioWorkletProcessor</c>'s <c>render</c> quantum), so
/// <see cref="Depth"/> is 1 088 and 1 010. It is <b>not</b> the block's 5 008 entries: those are 250 kHz
/// entries, and a ring sized from them would be twenty times too deep and would add 300 ms of latency —
/// the one thing ADR 0018 §1 forbids.</para>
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
    /// 20.032 ms belongs to (§7's "one frame plus one quantum").
    /// </summary>
    public const int NominalFramesPerSecond = 50;

    /// <summary>The interleaved channels: left then right, as the block is.</summary>
    public const int ChannelCount = BlockResampler.ChannelCount;

    /// <summary>
    /// One frame plus one quantum, in output samples: 1 088 at 48 000 Hz, 1 010 at 44 100. A real colour
    /// frame is 962 samples at 48 000 (not the nominal 960 — 20.032 ms against 20.000), so the margin is
    /// 126 samples at both rates: the ring is drained continuously, and the margin is what a late push
    /// may be late by, not a second frame's worth.
    /// </summary>
    public static int Depth(int hostRate) => (hostRate / NominalFramesPerSecond) + Quantum;

    /// <summary>
    /// The ring's contents: interleaved stereo in −1…1, which is what the device wants and what the
    /// wire's 16-bit entry becomes on this side of it (one divide by 32 768).
    /// </summary>
    readonly float[] _ring;

    int _start;
    int _count;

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
    /// One device quantum: fills <paramref name="destination"/> (interleaved stereo, two entries a frame)
    /// from the ring, and zeros whatever the ring could not answer. Answers whether the quantum was full;
    /// a short one is <b>one</b> underrun, counted and returned, never waited for.
    /// </summary>
    public bool Fill(Span<float> destination)
    {
        int frames = destination.Length / ChannelCount;
        int filled = Math.Min(frames, _count);

        int at = 0;
        int from = _start;
        for (int index = 0; index < filled; index++)
        {
            destination[at] = _ring[from * ChannelCount];
            destination[at + 1] = _ring[(from * ChannelCount) + 1];

            at += ChannelCount;
            from = (from + 1) % Capacity;
        }

        for (int index = filled; index < frames; index++)
        {
            destination[at] = 0f;
            destination[at + 1] = 0f;
            at += ChannelCount;
        }

        _start = from;
        _count -= filled;
        Played += filled;

        if (filled < frames)
        {
            Underruns++;
            return false;
        }

        return true;
    }
}
