namespace TheST.Emulator.Audio;

/// <summary>
/// The host's half of the sound path: one frame's committed block, resampled from the machine's
/// 250 kHz grid to the device's own rate — and a slow host's overrun dropped, resynchronised and
/// **counted**, instead of being played late or silently (ticket #184; `design/sound-path.md` §2.4's
/// "analog tail").
///
/// <para>
/// <b>What crosses, and what does not.</b> <c>Sound.Block</c> is 16-bit signed stereo interleaved, one
/// entry per PSG tick — 250 000 entries a second of machine time — stamped with the frame's first tick
/// and carrying the raster's count (5 008 on the colour raster, 3 507 on the SM124's). The machine
/// commits; this type converts. Nothing here is machine state: no clock, no counter of the emulation,
/// and the block it is handed is already a copy (<c>FrameSnapshot</c>).
/// </para>
///
/// <para>
/// <b>The ratio is Hatari's own expression</b>, `FreqRatio = ((int64_t)rate &lt;&lt; 32) /
/// nAudioFrequency` (`hatari/src/sound.c`, the DMA sound's resampler): the step through the block, in
/// 32.32 fixed point, is `250 000 / hostRate` entries a sample — 5.6689 at 44 100 Hz. The interpolation
/// between two entries is linear, as Hatari's mix is, and it is the shape a resampler needs: nearest
/// would fold every PSG edge above 22 kHz back into the band.
/// </para>
///
/// <para>
/// <b>A slow host is a counted event, not a lie.</b> Hatari's ring overrun sets
/// <c>Sound_BufferIndexNeedReset</c>, resynchronises the play index to the write index and prints
/// "Your system is too slow, some sound samples were not correctly emulated". This type does the same
/// with a name: the pending samples are dropped, the cursor is resynchronised, <see cref="Drops"/> and
/// <see cref="DroppedSamples"/> count it and <see cref="LastDrop"/> carries the sentence — one record a
/// drop, never a per-sample one, and never a silent gap that reads as a bug in the guest's music.
/// </para>
/// </summary>
public sealed class BlockResampler
{
    /// <summary>
    /// The block's grid: one entry a PSG tick — 250 000 entries a second, on both rasters
    /// (<c>Sound.StepTicks</c> = 128 ticks of the 32 MHz oscillator).
    /// </summary>
    public const int BlockRate = 250_000;

    readonly short[] _ring;
    int _start;
    int _count;

    /// <summary>The step through the block, in 32.32 fixed point, entries an output sample.</summary>
    readonly long _step;

    /// <summary>The cursor between two entries of the block in flight, in 32.32.</summary>
    long _position;

    /// <summary>
    /// The block just ended, its last entry — the left and right of it. A block boundary falls between
    /// two output samples, and the sample that straddles it interpolates between that entry and the next
    /// block's first; without it the phase would be clamped at the boundary and the count would lose a
    /// fraction a frame (see <see cref="Push"/>).
    /// </summary>
    short _lastLeft;
    short _lastRight;
    bool _hasLast;

    /// <summary>The block being pushed — the tick an overrun names.</summary>
    long _pushingTick;

    float _gain = 1f;

    long _produced;
    long _consumed;

    /// <summary>
    /// <paramref name="hostRate"/> is the device's rate (44 100 or 48 000); <paramref name="capacity"/>
    /// the ring's depth in output samples — a frame's worth plus a little by default, which is the
    /// pacing the snapshot gives the host (block N's audio plays with block N's picture).
    /// </summary>
    public BlockResampler(int hostRate, int capacity = 0)
    {
        if (hostRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hostRate));
        }

        HostRate = hostRate;
        _step = ((long)BlockRate << 32) / hostRate;

        Capacity = capacity > 0 ? capacity : ((BlockRate / 50) * hostRate / BlockRate) + 64;
        _ring = new short[Capacity * ChannelCount];
    }

    /// <summary>The interleaved channels: 16-bit signed stereo, `L`, `R`.</summary>
    public const int ChannelCount = 2;

    /// <summary>The host device's rate, in samples a second.</summary>
    public int HostRate { get; }

    /// <summary>How many output samples the ring can hold before a push overruns it.</summary>
    public int Capacity { get; }

    /// <summary>
    /// <para>The master gain — the volume slider's, 0…1, the identity by default. It is applied where a
    /// sample enters the ring, so it is the Emulator's own arithmetic and never the page's: the analog
    /// tail above the machine's own mix (ADR 0018 §2, `design/host-layer.md` §7).</para>
    /// <para><b>Once, and here.</b> The LMC's volume and the PSG's level are already in the block; a page
    /// that scaled again, or a host that scaled on the way in and out, would be a 6 dB error that sounds
    /// fine. A value outside 0…1 is clamped, never refused: the seam has already refused it.</para>
    /// </summary>
    public float Gain
    {
        get => _gain;
        set => _gain = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>Output samples the host has not taken yet.</summary>
    public int Pending => _count;

    /// <summary>Output samples produced since the resampler was built — a reading, never a verdict.</summary>
    public long Produced => _produced;

    /// <summary>Output samples the host took since the resampler was built.</summary>
    public long Consumed => _consumed;

    /// <summary>Overruns: the blocks a host too slow to drain the ring lost, one count each.</summary>
    public long Drops { get; private set; }

    /// <summary>Output samples those overruns dropped.</summary>
    public long DroppedSamples { get; private set; }

    /// <summary>The last overrun's own sentence — Hatari's log line, with the machine's tick in it.</summary>
    public string? LastDrop { get; private set; }

    /// <summary>The instant (machine ticks) of the block whose production overran.</summary>
    public long LastDropTick { get; private set; } = -1;

    /// <summary>
    /// Resamples one committed block: <paramref name="entries"/> interleaved stereo entries beginning
    /// at machine tick <paramref name="firstTick"/>. The phase carries across a block; the count is the
    /// raster's (3 507 or 5 008), so nothing here depends on the frame's length.
    /// </summary>
    /// <remarks>
    /// <para><b>The phase carries across the boundary, and the sample that straddles it is interpolated
    /// rather than skipped.</b> A block's grid is 5 008 entries on the colour raster and a device sample
    /// is 5.2083 of them, so a block boundary falls *between* two output samples and the remainder
    /// travels into the next block. The remainder can be negative — the block produced one sample more
    /// than its length holds — and then the next block's first sample lies between the previous block's
    /// last entry and its own first: that sample is produced from the two (the entries kept in
    /// <c>_lastLeft</c>/<c>_lastRight</c>) at the carried fraction. Clamping the remainder at zero
    /// instead — what this type did before #233 — makes the count alternate 962/961 at 48 000 Hz, a
    /// half-sample deficit every frame, and the page's ring starves by 108 samples a minute.
    /// </para>
    /// </remarks>
    public void Push(long firstTick, ReadOnlySpan<short> block, int entries)
    {
        if (entries <= 0)
        {
            return;
        }

        int outputs = entries > 1 ? (int)((((long)(entries - 1)) << 32) / _step) + 1 : 0;

        // **The block is what a slow host loses, not a sample here and there.** Hatari tests the ring
        // once, at the block's edge, and resynchronises the play index: a ring that cannot take this
        // block has a backlog that will never be heard correctly, so the backlog goes and the count is
        // kept. A ring smaller than one block plays the block's head and drops the rest, one drop.
        _pushingTick = firstTick;

        if (_count + outputs + (_position < 0 ? 1 : 0) > Capacity)
        {
            Drop(firstTick);
        }

        if (entries > 1)
        {
            if (_position < 0 && _hasLast)
            {
                // The boundary sample: between the previous block's last entry and this block's first.
                long fraction = _position + (1L << 32);
                Write(
                    Interpolate(_lastLeft, block[0], fraction),
                    Interpolate(_lastRight, block[1], fraction));

                _position += _step;
            }

            while ((_position >> 32) < entries - 1)
            {
                int index = (int)(_position >> 32);
                long fraction = _position & 0xFFFF_FFFFL;

                short left = Interpolate(block[index * ChannelCount], block[(index + 1) * ChannelCount], fraction);
                short right = Interpolate(block[(index * ChannelCount) + 1], block[((index + 1) * ChannelCount) + 1], fraction);

                Write(left, right);

                _position += _step;
            }
        }

        _lastLeft = block[(entries - 1) * ChannelCount];
        _lastRight = block[((entries - 1) * ChannelCount) + 1];
        _hasLast = true;

        // The phase across the boundary: a block ends between two output samples, and the remainder is
        // what the next block starts from — negative when this block's last sample fell past its last
        // entry, in which case the next block's first sample interpolates back into this one.
        _position -= (long)entries << 32;
    }

    /// <summary>
    /// The host device takes <paramref name="samples"/> output samples: they leave the ring in order.
    /// A device that takes fewer than were produced is what a slow host is, and the ring's remainder is
    /// where an overrun comes from.
    /// </summary>
    public void Consume(int samples)
    {
        int taken = Math.Min(samples, _count);

        _start = (_start + taken) % Capacity;
        _count -= taken;
        _consumed += taken;
    }

    /// <summary>
    /// One output sample, in order, or false when the ring is empty — the device's read of its own
    /// period, which <see cref="Consume"/> is the bulk form of.
    /// </summary>
    public bool Read(Span<short> destination)
    {
        if (_count == 0)
        {
            return false;
        }

        destination[0] = _ring[_start * ChannelCount];
        destination[1] = _ring[(_start * ChannelCount) + 1];

        _start = (_start + 1) % Capacity;
        _count--;
        _consumed++;
        return true;
    }

    /// <summary>
    /// One output sample into the ring. The <see cref="Push"/> already dropped a block that could not
    /// be placed, so a full ring here means the ring is smaller than the block being played: the tail is
    /// dropped as well, counted by the same event.
    /// </summary>
    void Write(short left, short right)
    {
        if (_count == Capacity)
        {
            Drop(_pushingTick);
        }

        int slot = (_start + _count) % Capacity;

        _ring[slot * ChannelCount] = Scale(left);
        _ring[(slot * ChannelCount) + 1] = Scale(right);

        _count++;
        _produced++;
    }

    /// <summary>
    /// The master gain, applied to one sample as it enters the ring — rounded to the entry, and clamped
    /// so that a full-scale sample at the identity stays inside <see cref="short"/>.
    /// </summary>
    short Scale(short value) => _gain >= 1f
        ? value
        : (short)Math.Clamp((int)MathF.Round(value * _gain), short.MinValue, short.MaxValue);

    /// <summary>
    /// Takes up to <paramref name="destination"/>.Length ÷ 2 output samples out of the ring, in order,
    /// as interleaved stereo — the pump's read, and the bulk form of <see cref="Read"/>. Answers how
    /// many samples it took (zero when the ring is empty).
    /// </summary>
    public int Take(Span<short> destination)
    {
        int take = Math.Min(destination.Length / ChannelCount, _count);
        int from = _start;
        int at = 0;

        for (int index = 0; index < take; index++)
        {
            destination[at] = _ring[from * ChannelCount];
            destination[at + 1] = _ring[(from * ChannelCount) + 1];

            at += ChannelCount;
            from = (from + 1) % Capacity;
        }

        _start = from;
        _count -= take;
        _consumed += take;
        return take;
    }

    void Drop(long firstTick)
    {
        Drops++;
        DroppedSamples += _count;
        LastDropTick = firstTick;
        LastDrop =
            $"the host is too slow: {_count:N0} pending sample(s) at tick {firstTick:N0} were not played, " +
            "and the play cursor was resynchronised to the write cursor";

        _start = 0;
        _count = 0;
    }

    /// <summary>Linear interpolation between two entries — `a + (b − a) × fraction`, 32.32.</summary>
    static short Interpolate(short a, short b, long fraction) =>
        (short)(a + (((b - a) * fraction) >> 32));
}
