using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Sound;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>The three things a channel-table booking can be (#561): the row's command word.</summary>
public enum TrackerBookingKind
{
    /// <summary>Command 0 — a song: <c>sound_load_track</c> and the tracker, ticked by the VBL.</summary>
    Song,

    /// <summary>Command 1 — an effect: one 13-byte record applied to a voice, continued by the mix update.</summary>
    Effect,

    /// <summary>Command 2 — a timer lane: a byte stream the Timer A interrupt replays from the lane table.</summary>
    Timer,
}

/// <summary>
/// One instant of a booking's timeline: the 250 kHz step it lands on (<see cref="PsgSynth.StepsPerSecond"/>
/// steps a second; a VBL tick is <see cref="PsgSynth.StepsPerTick"/>) and the register writes it makes.
/// </summary>
public sealed record TrackerRenderEvent(long Step, ImmutableArray<TrackerRegisterWrite> Writes);

/// <summary>
/// One booking rendered to register writes over time (#561): its id, kind and parameter, the clip's
/// frame count and length in steps, the events in step order, and what made it end.
/// </summary>
public sealed record TrackerBookingRender(
    int Booking,
    TrackerBookingKind Kind,
    int Param,
    int ReplayFlag,
    int Ticks,
    long Steps,
    ImmutableArray<TrackerRenderEvent> Timeline,
    bool Looped,
    bool Ended,
    int Events,
    double TimerRate)
{
    /// <summary>The clip's length in seconds: <see cref="Steps"/> on the 250 kHz grid.</summary>
    public double Seconds => Steps / (double)PsgSynth.StepsPerSecond;
}

/// <summary>
/// A booking rendered to samples: the register timeline above plus the mono PCM the synth produced
/// (<see cref="PsgSynth.Rate"/> Hz, <see cref="Wav"/>'s channel count 1), the peak and the RMS of the
/// samples — the non-silence witness.
/// </summary>
public sealed record TrackerBookingClip(TrackerBookingRender Render, short[] Samples, int Peak, double Rms)
{
    /// <summary>The samples at 44.1 kHz, the clip's frame count.</summary>
    public int SampleFrames => Samples.Length;

    /// <summary>The clip's bytes as a canonical 16-bit PCM WAV, one channel.</summary>
    public byte[] WavBytes => Wav.Write(PsgSynth.Rate, 1, Samples);
}

/// <summary>
/// Rendering a booking of the channel table (#561): <see cref="RenderBooking"/> drives the ported
/// engine (<c>sound_play</c>, <c>sound_tick</c>, <c>sound_timer_isr</c>) until the booking ends on its
/// own — a song with replay 0 to its reset tick, one with a replay flag to its loop point, an effect
/// until its voice is muted again, a timer lane until its stream's zero byte stops the timer — and
/// answers the register timeline; <see cref="Synthesize"/> plays that timeline through
/// <see cref="PsgSynth"/> and box-averages the chip's 250 kHz grid onto 44.1 kHz.
/// <para>
/// <b>Nothing is invented.</b> No envelope, no tail, no fade: an effect's continuation is the engine's
/// own mix update (<c>sound_mix_update</c> ramps the voice's volume and counts its duration down to
/// the mute), a song's end is the engine's own <c>psg_reset</c>, and a timer lane is the Timer A ISR's
/// table replay at the rate the MFP's control and reload bytes name. A booking whose stream never
/// ends stops at <see cref="MaxTicks"/> and says so through <see cref="TrackerBookingRender.Ended"/>.
/// </para>
/// </summary>
public static class TrackerBookings
{
    /// <summary>The longest a booking is rendered before it is called a non-ending stream (4 000 frames = 80 s).</summary>
    public const int MaxFrames = 4_000;

    /// <summary>The MFP's crystal, in hertz — the clock Timer A divides.</summary>
    public const long MfpHertz = 2_457_600;

    /// <summary>The kind of a channel-table entry: its command word (0 song, 1 effect, 2 timer lane).</summary>
    public static TrackerBookingKind KindOf(TrackerChannelEntry entry) => entry.Command switch
    {
        0 => TrackerBookingKind.Song,
        1 => TrackerBookingKind.Effect,
        2 => TrackerBookingKind.Timer,
        _ => throw new InvalidDataException($"channel-table entry {entry.Index} carries command {entry.Command}, not 0, 1 or 2"),
    };

    /// <summary>
    /// Render booking <paramref name="booking"/> from a fresh engine with the given replay flag.
    /// <paramref name="body"/> is the body image around the driver (its base <paramref name="bodyBase"/>)
    /// for the timer lanes' streams, which live outside the 8 070-byte region.
    /// </summary>
    public static TrackerBookingRender RenderBooking(
        SoundTrackerDriver driver,
        int booking,
        int replayFlag,
        ReadOnlyMemory<byte> body = default,
        uint bodyBase = 0,
        int maxFrames = MaxFrames)
    {
        ArgumentNullException.ThrowIfNull(driver);
        if (booking < 0 || booking >= TrackerLayout.ChannelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(booking), $"booking {booking} is outside 0..{TrackerLayout.ChannelCount - 1}");
        }

        TrackerChannelEntry entry = driver.Channels[booking];
        TrackerBookingKind kind = KindOf(entry);
        var engine = new TrackerEngine(driver, body, bodyBase);
        var timeline = ImmutableArray.CreateBuilder<TrackerRenderEvent>();

        if (kind == TrackerBookingKind.Timer)
        {
            return RenderTimer(driver, engine, entry, replayFlag, timeline, maxFrames);
        }

        ImmutableArray<TrackerRegisterWrite> play = engine.Play(booking, replayFlag);
        timeline.Add(new TrackerRenderEvent(0, play));

        int frames = 0;
        bool ended = false;
        bool looped = false;
        while (frames < maxFrames)
        {
            if (kind == TrackerBookingKind.Song)
            {
                // A song with a replay flag restarts from its loop point instead of resetting the PSG:
                // one loop is the frames before the reload, so the reload itself is not rendered.
                if (engine.Finished && replayFlag != 0)
                {
                    looped = true;
                    ended = true;
                    break;
                }
            }

            ImmutableArray<TrackerRegisterWrite> writes = engine.Tick();
            frames++;
            if (writes.Length > 0)
            {
                timeline.Add(new TrackerRenderEvent(frames * PsgSynth.StepsPerTick, writes));
            }

            if (kind == TrackerBookingKind.Song && engine.Mode == 0)
            {
                // The reset tick: sound_tick found the channels ended with replay 0 and called psg_reset.
                ended = true;
                break;
            }

            if (kind == TrackerBookingKind.Effect && !engine.EffectSounding)
            {
                // The effect's voice let go of its note: the release ran out (or sound_voice_mute took
                // the voice back), clearing flag bit 7 — the engine's own end of a one-shot.
                ended = true;
                break;
            }
        }

        return new TrackerBookingRender(
            entry.Index, kind, entry.Param, replayFlag, frames, (long)frames * PsgSynth.StepsPerTick,
            timeline.ToImmutable(), looped, ended, timeline.Count, 0);
    }

    static TrackerBookingRender RenderTimer(
        SoundTrackerDriver driver,
        TrackerEngine engine,
        TrackerChannelEntry entry,
        int replayFlag,
        ImmutableArray<TrackerRenderEvent>.Builder timeline,
        int maxFrames)
    {
        ImmutableArray<TrackerRegisterWrite> play = engine.Play(entry.Index, replayFlag);
        timeline.Add(new TrackerRenderEvent(0, play));

        // Tick 1 arms the timer: sound_tick's mode-2 branch silences the channels, copies the stream
        // pointer into the ISR's cell and writes the control and reload bytes — the rate comes from
        // those bytes, not from a guess.
        ImmutableArray<TrackerRegisterWrite> armed = engine.Tick();
        long step = PsgSynth.StepsPerTick;
        if (armed.Length > 0)
        {
            timeline.Add(new TrackerRenderEvent(step, armed));
        }

        int tacr = engine.State[TrackerLayout.Tacr];
        int tadr = engine.State[TrackerLayout.Tadr];
        int divider = TrackerEngine.TimerDivider(tacr);
        if (divider == 0)
        {
            return new TrackerBookingRender(
                entry.Index, TrackerBookingKind.Timer, entry.Param, replayFlag, 1, step, timeline.ToImmutable(),
                false, true, timeline.Count, 0);
        }

        // The ISR fires once every (divider × count) MFP clocks: an accumulator in MFP clocks over the
        // 250 kHz grid keeps the rate exact (the events are not on the step lattice in general).
        int count = tadr == 0 ? 256 : tadr;
        long threshold = (long)PsgSynth.StepsPerSecond * divider * count;
        long accumulator = 0;
        long limit = (long)maxFrames * PsgSynth.StepsPerTick;
        int events = 0;
        bool ended = false;
        long lastEvent = step;
        long at = step;
        while (at < limit)
        {
            at++;
            accumulator += MfpHertz;
            if (accumulator < threshold)
            {
                continue;
            }

            accumulator -= threshold;
            ImmutableArray<TrackerRegisterWrite> writes = engine.TimerInterrupt();
            events++;
            lastEvent = at;
            if (writes.Length > 0)
            {
                timeline.Add(new TrackerRenderEvent(at, writes));
            }

            if (engine.Mode == 0)
            {
                // The stream's zero byte with replay 0 stopped the timer and ended the effect.
                ended = true;
                break;
            }
        }

        // One more VBL after the timer stopped: the game's next sound_tick runs the mix update, which
        // writes the mixer shadow (all sources off) and zero levels — the silence the PSG then holds.
        long boundary = ((lastEvent / PsgSynth.StepsPerTick) + 1) * PsgSynth.StepsPerTick;
        ImmutableArray<TrackerRegisterWrite> quiet = engine.Tick();
        if (quiet.Length > 0)
        {
            timeline.Add(new TrackerRenderEvent(boundary, quiet));
        }

        long steps = boundary + PsgSynth.StepsPerTick;
        return new TrackerBookingRender(
            entry.Index, TrackerBookingKind.Timer, entry.Param, replayFlag, (int)(steps / PsgSynth.StepsPerTick),
            steps, timeline.ToImmutable(), false, ended, events, TrackerEngine.TimerRate(tacr, tadr));
    }

    /// <summary>
    /// Synthesize a rendered booking: the timeline's writes land at their step, the chip steps on the
    /// 250 kHz grid, and every output sample is the mean of the chip's level over the steps it covers
    /// (882 samples to one 5 000-step frame at 44 100 Hz). Mono: the chip's three voices summed
    /// through the measured table.
    /// </summary>
    public static TrackerBookingClip Synthesize(TrackerBookingRender render)
    {
        ArgumentNullException.ThrowIfNull(render);
        long totalSteps = render.Steps;
        int outCount = (int)(totalSteps * PsgSynth.Rate / PsgSynth.StepsPerSecond);
        var samples = new short[outCount];
        var synth = new PsgSynth();
        int next = 0;
        long step = 0;
        long sum = 0;
        long squares = 0;
        int peak = 0;

        for (int index = 0; index < outCount; index++)
        {
            long end = ((long)(index + 1) * totalSteps) / outCount;
            int covered = 0;
            while (step < end)
            {
                while (next < render.Timeline.Length && render.Timeline[next].Step <= step)
                {
                    foreach (TrackerRegisterWrite write in render.Timeline[next].Writes)
                    {
                        synth.Write(write.Register, write.Value);
                    }

                    next++;
                }

                synth.Step();
                sum += synth.Level();
                step++;
                covered++;
            }

            short value = covered > 0 ? (short)(sum / covered) : (short)0;
            samples[index] = value;
            sum = 0;
            squares += (long)value * value;
            peak = Math.Max(peak, Math.Abs((int)value));
        }

        double rms = outCount > 0 ? Math.Sqrt(squares / (double)outCount) : 0;
        return new TrackerBookingClip(render, samples, peak, rms);
    }

    /// <summary>Render and synthesize every booking of the channel table, in booking order.</summary>
    public static ImmutableArray<TrackerBookingClip> RenderAll(
        SoundTrackerDriver driver,
        ReadOnlyMemory<byte> body = default,
        uint bodyBase = 0,
        Func<int, int>? replayFor = null,
        int maxFrames = MaxFrames)
    {
        ArgumentNullException.ThrowIfNull(driver);
        var clips = ImmutableArray.CreateBuilder<TrackerBookingClip>(driver.Channels.Length);
        foreach (TrackerChannelEntry entry in driver.Channels)
        {
            int replay = replayFor is null ? 0 : replayFor(entry.Index);
            TrackerBookingRender render = RenderBooking(driver, entry.Index, replay, body, bodyBase, maxFrames);
            clips.Add(Synthesize(render));
        }

        return clips.MoveToImmutable();
    }

    /// <summary>The clip's facts as the catalogue quotes them: no host path, no timestamp.</summary>
    public static string Describe(TrackerBookingClip clip)
    {
        TrackerBookingRender render = clip.Render;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"booking {render.Booking} {render.Kind} param {render.Param} replay {render.ReplayFlag}: {render.Ticks} frames, {render.Seconds:0.000} s, {render.Events} events, peak {clip.Peak}, rms {clip.Rms:0.0}{(render.Ended ? string.Empty : ", did not end")}");
    }
}
