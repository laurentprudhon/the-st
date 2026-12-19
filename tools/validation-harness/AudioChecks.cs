// ============================================================================================
// check-audio — #233: the page's ring, the PCM on the frame message, the master gain, and a minute
// without drift (`design/host-layer.md` §7, `design/sound-path.md` §2.4, ADR 0018 §1–§2).
//
// The machine commits a 250 kHz stereo block and knows nothing about a device. Between the two there
// are four rules, and each one is arithmetic somebody can get wrong by a factor of two:
//
//   1. the ring is a jitter buffer of three nominal frames plus one device quantum, in OUTPUT samples —
//      3 008 at 48 000 Hz, 2 774 at 44 100 — steered to half fill by a ±0.1 % rate servo on a fractional
//      read cursor (#416: one frame plus a quantum was 1 088 / 1 010 with 2.6 ms of jitter headroom and
//      the real browser dropped thousands of samples an hour); never the block's 5 008 entries (a ring
//      sized from those would be 5.2 frames deep and would add 104 ms of latency);
//   2. a starved ring is silence, counted, and never a stall: a quantum it could not fill is zeros and
//      one underrun, and the next push plays normally;
//   3. a page that fell behind drops its OLDEST samples and counts the overrun, so latency never grows
//      past the depth — the page's half of the resampler's own drop;
//   4. the frame message carries the PCM beside the picture (version 2), and a still screen still
//      carries sound: a message with no rectangle and 962 samples is legal and is what an idle desktop
//      sends;
//   5. the master gain is applied once, where a sample enters the resampler's ring — 100 is the block's
//      own samples, 50 halves them, 0 is silence;
//   6. a minute of frames at the machine's own period produces and consumes the same number of samples
//      to one sample, and a 1 kHz tone stays 48 samples a period at 48 000 Hz (the rate is proven, not
//      the intonation — but a drifting resampler would show here as a pitch that moves).
//
// No machine, no clock, no image, no browser: the Emulator's own types, and every expectation
// recomputed here from the literals.
// ============================================================================================

using System.Collections.Immutable;
using TheST.Emulator.Audio;
using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class AudioChecks
{
    static int _failures;

    const int BlockRate = 250_000;

    /// <summary>The colour raster's block: 5 008 entries of 641 024 ÷ 128.</summary>
    const int ColourEntries = 5_008;

    /// <summary>The SM124's: 3 507 entries of 448 896 ÷ 128.</summary>
    const int MonoEntries = 3_507;

    /// <summary>One colour frame in machine ticks (`Ticks.Frame`, 313 lines of 2 048).</summary>
    const long ColourFrameTicks = 641_024;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-audio — #233/#416: the ring's depth and servo, its two counted events, the PCM on the frame, the gain, a minute of tone");
        Console.WriteLine();

        TheDepth();
        AStarvedRingIsSilence();
        AStalledRingDropsItsOldest();
        AJitterBufferAndServo();
        TheMessageCarriesThePcm();
        TheMasterGain();
        AMinuteWithoutDrift();
        OneResamplerPerRate();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "audio PASS — a 3 008-sample jitter buffer held at half fill by the servo, silence for a starved quantum, the PCM beside the picture, the gain applied once, and 3 000 frames without drift"
            : $"audio FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the ring's depth ---------------------------------------------------------------------

    static void TheDepth()
    {
        Console.WriteLine("the depth — three nominal frames plus one quantum, in output samples, at both rates");

        Check(PcmRing.Depth(48_000) == 3_008 && PcmRing.Depth(44_100) == 2_774,
            "48 000 Hz is 3 × 960 + 128 = 3 008 samples and 44 100 Hz is 3 × 882 + 128 = 2 774",
            $"{PcmRing.Depth(48_000):N0} and {PcmRing.Depth(44_100):N0} " +
            $"(nominal {PcmRing.NominalFramesPerSecond} frames a second, quantum {PcmRing.Quantum}, {PcmRing.DepthFrames} frames)");

        var lines = new List<string>();
        bool fits = true;
        foreach (int rate in new[] { 44_100, 48_000 })
        {
            int colour = FrameSamples(rate, ColourEntries);
            int mono = FrameSamples(rate, MonoEntries);
            int depth = PcmRing.Depth(rate);
            int target = depth / 2;

            lines.Add($"{rate:N0} Hz: colour {colour:N0}, mono {mono:N0}, depth {depth:N0} ({(depth * 1000.0 / rate):F1} ms), target {target:N0}");

            // A colour frame is 20.032 ms against the depth's nominal 20.000, so it is two samples longer
            // than rate/50; the target fill leaves a frame's worth of jitter headroom on either side.
            fits &= colour == (rate / 50) + 2
                 && depth == (3 * (rate / 50)) + PcmRing.Quantum
                 && target > colour
                 && mono <= colour;
        }

        Check(fits,
            "a real colour frame is two samples longer than the nominal 20 ms (962 and 884), the depth is three nominal frames plus the quantum, and the target fill is above one frame",
            string.Join("; ", lines));

        Check(ColourEntries > PcmRing.Depth(48_000),
            "the ring is in output samples, not in block entries — the block's 5 008 entries would be five frames of depth if they were samples",
            $"{ColourEntries:N0} entries against a {PcmRing.Depth(48_000):N0}-sample ring: " +
            $"{ColourEntries / (double)FrameSamples(48_000, ColourEntries):F1} frames, " +
            $"{ColourEntries * 1000.0 / 48_000:F0} ms of latency where ADR 0018 §1 allows one frame");

        Console.WriteLine();
    }

    /// <summary>How many output samples one block produces — the resampler's own answer, asked rather than assumed.</summary>
    static int FrameSamples(int hostRate, int entries)
    {
        var resampler = new BlockResampler(hostRate);
        resampler.Push(0, Dc(entries, 1_000), entries);
        return (int)resampler.Produced;
    }

    // ---- 2. a starved ring -----------------------------------------------------------------------

    static void AStarvedRingIsSilence()
    {
        Console.WriteLine("a starved ring — silence for the quantum it could not fill, counted, and no exception");

        var ring = new PcmRing(48_000);
        float[] quantum = new float[PcmRing.Quantum * PcmRing.ChannelCount];

        int quiet = 0, starved = 0;
        for (int index = 0; index < 3; index++)
        {
            bool full = ring.Fill(quantum);

            starved += full ? 0 : 1;
            foreach (float sample in quantum)
            {
                quiet += sample == 0f ? 1 : 0;
            }
        }

        Check(starved == 3 && ring.Underruns == 3,
            "three quanta with nothing pushed are three counted underruns, not three waits",
            $"{starved} short quantum(ies), the ring's own count {ring.Underruns:N0}, {ring.Played:N0} sample(s) played");

        Check(quiet == quantum.Length * 3,
            "and every sample of them is zero — silence rather than a click, a loop or a stall",
            $"{quiet:N0} of {quantum.Length * 3:N0} outputs were 0.0");

        // The machine carries on: the next frame fills the ring, and the very next quantum plays it.
        ring.Push(Dc(PcmRing.Depth(48_000), 8_000));
        bool again = ring.Fill(quantum);

        Check(again && Math.Abs(quantum[0] - (8_000 / 32_768f)) < 1e-6
              && Math.Abs(quantum[^1] - (8_000 / 32_768f)) < 1e-6,
            "a push after the starvation plays on the next quantum — the first and last of 128 frames are the block's own",
            $"filled {again}, first {quantum[0]:F4}, last {quantum[^1]:F4} (8 000 ÷ 32 768 = {8_000 / 32_768f:F4}), " +
            $"underruns still {ring.Underruns:N0}, {ring.Pending:N0} sample(s) pending");

        Console.WriteLine();
    }

    // ---- 3. a ring that overflows -----------------------------------------------------------------

    static void AStalledRingDropsItsOldest()
    {
        Console.WriteLine("a stalled page — the oldest samples go, the newest play, and latency never grows past the depth");

        var ring = new PcmRing(48_000);
        int perFrame = FrameSamples(48_000, ColourEntries);
        int deepest = 0;
        bool capped = true;

        short[] block = Dc(perFrame, 4_000);
        for (int frame = 0; frame < 3_000; frame++)
        {
            ring.Push(block);
            deepest = Math.Max(deepest, ring.Pending);
            capped &= ring.Pending <= ring.Capacity;
        }

        Check(capped && deepest == ring.Capacity,
            $"3 000 frames pushed with nothing played never take the ring past its {ring.Capacity:N0} samples",
            $"the deepest it got was {deepest:N0}, its own capacity {ring.Capacity:N0}, " +
            $"{ring.Pushed:N0} sample(s) pushed, {ring.Played:N0} played");

        Check(ring.Pushed - ring.Played == ring.Pending + ring.DroppedSamples,
            "every sample is accounted for: pushed = played + pending + dropped",
            $"{ring.Pushed:N0} = {ring.Played:N0} + {ring.Pending:N0} + {ring.DroppedSamples:N0}, " +
            $"in {ring.Overruns:N0} overrun(s)");

        // The newest samples are the ones that play: the last frame pushed is a different value, and once
        // the backlog it displaced is played the ring is playing it. The drop is the overflow and no more
        // — the samples that were not yet played are kept, so latency never shrinks below the depth's
        // own frame either.
        short[] newest = Dc(perFrame, 16_000);
        long droppedBefore = ring.DroppedSamples;
        ring.Push(newest);

        int stale = 0, fresh = 0;
        int quanta = 24; // 3 072 output frames — Capacity 3 008 plus a little, so the newest frame plays out
        float[] quantum = new float[PcmRing.Quantum * PcmRing.ChannelCount];
        for (int index = 0; index < quanta; index++)
        {
            ring.Fill(quantum);
            foreach (float sample in quantum)
            {
                if (Math.Abs(sample - (4_000 / 32_768f)) < 1e-6)
                {
                    stale++;
                }
                else if (Math.Abs(sample - (16_000 / 32_768f)) < 1e-6)
                {
                    fresh++;
                }
            }
        }

        int kept = ring.Capacity - perFrame;
        Check(ring.DroppedSamples - droppedBefore == perFrame
              && Math.Abs((stale / 2) - kept) <= 2
              && Math.Abs((fresh / 2) - perFrame) <= 2,
            "the newest frame replaces the backlog: exactly one frame is dropped and the samples not yet played are kept",
            $"{ring.DroppedSamples - droppedBefore:N0} sample(s) dropped (one frame's {perFrame:N0}), " +
            $"then {stale / 2:N0} frame(s) of the old value and {fresh / 2:N0} of the new played " +
            $"({ring.Capacity:N0} − {perFrame:N0} = {kept:N0} kept)");

        Console.WriteLine();
    }

    // ---- 3a. the jitter buffer and its servo (#416) -----------------------------------------------

    static void AJitterBufferAndServo()
    {
        Console.WriteLine("the jitter buffer — a frame pushes 962 samples at once and quanta drain 128, so the fill sawtooths by one frame around the target; a device clock off by ±500 ppm must not reach either wall in a minute");

        float[] quantum = new float[PcmRing.Quantum * PcmRing.ChannelCount];
        int perFrame = FrameSamples(48_000, ColourEntries);
        short[] block = Dc(perFrame, 8_000);
        int margin = PcmRing.Quantum * 4; // 512 samples — the servo must keep both walls this far away

        foreach (double mismatch in new[] { -0.0005, 0.0, 0.0005 })
        {
            var ring = new PcmRing(48_000);

            // Prime the buffer into its window: two frames in, none out yet.
            ring.Push(block);
            ring.Push(block);

            double owed = 0;
            int frames = 3_000;
            int lowest = ring.Pending;
            int highest = ring.Pending;

            for (int frame = 0; frame < frames; frame++)
            {
                if (frame > 0)
                {
                    ring.Push(block);
                }

                lowest = Math.Min(lowest, ring.Pending);
                highest = Math.Max(highest, ring.Pending);

                // The device's clock against the producer's: ±500 ppm, the outside of a sound card's crystal.
                owed += perFrame * (1.0 + mismatch);
                while (owed >= PcmRing.Quantum)
                {
                    ring.Fill(quantum);
                    owed -= PcmRing.Quantum;
                    lowest = Math.Min(lowest, ring.Pending);
                    highest = Math.Max(highest, ring.Pending);
                }
            }

            Check(ring.Underruns == 0 && ring.Overruns == 0
                  && lowest >= margin && highest <= ring.Capacity - margin,
                $"{mismatch * 1e6:+0;-0;0} ppm: 3 000 frames (60 s) with no underrun, no overrun, and the fill — sawtooth and all — kept {margin:N0} samples from either wall",
                $"fill range {lowest:N0}…{highest:N0} of {ring.Capacity:N0} (target {ring.Target:N0}, margins {margin:N0}); " +
                $"{ring.Played:N0} sample(s) played, pushed {ring.Pushed:N0}, dropped {ring.DroppedSamples:N0}");
        }

        Console.WriteLine();
    }

    // ---- 4. the message's PCM field ---------------------------------------------------------------

    static void TheMessageCarriesThePcm()
    {
        Console.WriteLine("the frame message — version 2, the PCM after the picture, and a still screen that still has sound");

        const int columns = 16, rows = 4;
        byte[] screen = Screen(columns, rows);
        var surface = new FrameSurface(FrameRaster.Colour, columns, rows, Frame: 1, FirstTick: ColourFrameTicks, FrameMs: 20.032);
        short[] pcm = Ramp(962);

        var encoder = new FrameWireEncoder();
        FrameMessage? silent = encoder.Begin(surface, screen);
        byte[] silentBytes = silent?.Encode() ?? [];
        FrameMessage silentBack = FrameMessage.Decode(silentBytes);

        Check(FrameMessage.Version == 2 && FrameMessage.HeaderBytes == 42
              && silent is { PcmCount: 0 } && silentBack.Payload.AsSpan().SequenceEqual(silent!.Payload)
              && silentBytes.Length == FrameMessage.HeaderBytes + FrameMessage.RectBytes + surface.PixelBytes,
            "a v2 message with pcmCount 0 round-trips — the picture and its rect list, 42 bytes of header",
            $"{silentBytes.Length:N0} B = 42 + {FrameMessage.RectBytes} + {surface.PixelBytes:N0}, " +
            $"decoded {silentBack.Rects.Length} rect(s) and {silentBack.PcmCount} sample(s)");

        encoder.Commit(surface, screen);

        FrameMessage? carried = encoder.Begin(surface, screen, pcm);
        byte[] carriedBytes = carried?.Encode() ?? [];
        FrameMessage carriedBack = FrameMessage.Decode(carriedBytes);

        Check(carried is { Rects.Length: 0, PcmCount: 962 }
              && carriedBytes.Length == FrameMessage.HeaderBytes + (962 * FrameMessage.PcmSampleBytes)
              && carriedBack.Pcm.AsSpan().SequenceEqual(pcm),
            "a still screen with sound is a message with no rectangle and 962 samples — the PCM survives encode and decode to the word",
            $"{carriedBytes.Length:N0} B = 42 + {962 * FrameMessage.PcmSampleBytes:N0}, " +
            $"{carriedBack.PcmCount} sample(s), first {carriedBack.Pcm[0]}, last {carriedBack.Pcm[^1]} (sent {pcm[0]} … {pcm[^1]})");

        Check(encoder.Begin(surface, screen) is null,
            "and with neither a rectangle nor a sample there is no message at all — a still, silent frame costs nothing",
            "the encoder answered null");

        // A page refuses the version it was not written for, and a v1 header is what it must refuse.
        byte[] v1 = (byte[])carriedBytes.Clone();
        v1[4] = 1;
        v1[5] = 0;
        string? refusal = null;
        try
        {
            FrameMessage.Decode(v1);
        }
        catch (InvalidDataException failure)
        {
            refusal = failure.Message;
        }

        Check(refusal is not null && refusal.Contains("version 1", StringComparison.Ordinal),
            "a version-1 message is refused by version — the PCM field cannot be guessed at",
            refusal ?? "the decoder accepted a v1 message");

        Console.WriteLine();
    }

    // ---- 5. the master gain ------------------------------------------------------------------------

    static void TheMasterGain()
    {
        Console.WriteLine("the gain — 100 is the block's own samples, 50 halves them, 0 is silence, and it is applied once");

        short[] block = Dc(ColourEntries, 8_000);

        short[] At(float gain)
        {
            var resampler = new BlockResampler(48_000) { Gain = gain };
            resampler.Push(0, block, ColourEntries);

            short[] taken = new short[resampler.Pending * BlockResampler.ChannelCount];
            resampler.Take(taken);
            return taken;
        }

        short[] full = At(1f);
        short[] half = At(0.5f);
        short[] none = At(0f);

        Check(new BlockResampler(48_000).Gain == 1f && full.All(sample => sample == 8_000),
            "the identity is the default, and at 100 every sample is the block's own",
            $"gain {new BlockResampler(48_000).Gain}, {full.Length / 2:N0} sample(s), every one 8 000");

        Check(half.All(sample => Math.Abs(sample - 4_000) <= 1),
            "at 50 every sample is halved, within the rounding of one entry",
            $"{half.Length / 2:N0} sample(s), first {half[0]}, last {half[^1]} (8 000 ÷ 2 = 4 000 ± 1)");

        Check(none.All(sample => sample == 0),
            "at 0 the ring holds silence — and the block beneath it was never touched (check-sound's rows are the machine's)",
            $"{none.Length / 2:N0} sample(s), every one 0");

        Console.WriteLine();
    }

    // ---- 6. a minute without drift -----------------------------------------------------------------

    static void AMinuteWithoutDrift()
    {
        Console.WriteLine("a minute of frames — produced and consumed to one sample, and a 1 kHz tone that stays 1 kHz");

        foreach (int rate in new[] { 44_100, 48_000 })
        {
            var resampler = new BlockResampler(rate);
            int worst = 0;
            long produced = 0;
            int crossings = 0;
            float previous = 0f;
            bool started = false;

            short[] staged = new short[2_048 * BlockResampler.ChannelCount];
            for (int frame = 1; frame <= 3_000; frame++)
            {
                short[] block = Square(frame, ColourEntries);
                resampler.Push((frame - 1) * ColourFrameTicks, block, ColourEntries);

                int taken = resampler.Take(staged);
                produced += taken;

                for (int index = 0; index < taken; index++)
                {
                    float sample = staged[index * 2] / 32_768f;
                    if (started && (previous < 0f) != (sample < 0f))
                    {
                        crossings++;
                    }

                    previous = sample;
                    started = true;
                }

                // The device's own count: 48 000 samples a second of machine time, so n frames are
                // n × 641 024 ÷ 32 000 000 seconds' worth of samples, truncated at the device's clock.
                long played = frame * ColourFrameTicks * rate / 32_000_000L;
                worst = Math.Max(worst, (int)Math.Abs(produced - played));
            }

            double period = crossings == 0 ? 0 : (2.0 * produced) / crossings;

            Check(worst <= 1 && resampler.Drops == 0,
                $"{rate:N0} Hz: 3 000 frames produce and consume the same samples — within one, and no drop",
                $"produced {produced:N0}, the device's clock {(3_000 * ColourFrameTicks * rate / 32_000_000L):N0}, " +
                $"the worst disagreement {worst} sample(s), {resampler.Drops:N0} drop(s), {(produced / 3_000.0):F3} samples a frame");

            Check(Math.Abs(period - (rate / 1_000.0)) < 0.05,
                $"{rate:N0} Hz: a 1 kHz tone (a 125-entry half period) comes out at {rate / 1_000} samples a period after a minute",
                $"{crossings:N0} zero crossings over {produced:N0} samples — {period:F4} samples a period " +
                $"({rate / period:F2} Hz against 1 000)");
        }

        Console.WriteLine();
    }

    /// <summary>One frame of a continuous 1 kHz square: a 125-entry half period at the block's 250 kHz.</summary>
    static short[] Square(int frame, int entries)
    {
        short[] block = new short[entries * BlockResampler.ChannelCount];
        long first = (long)(frame - 1) * entries;

        for (int index = 0; index < entries; index++)
        {
            short value = (short)(((first + index) / 125) % 2 == 0 ? 8_000 : -8_000);
            block[index * 2] = value;
            block[(index * 2) + 1] = value;
        }

        return block;
    }

    // ---- 7. one resampler per connection ------------------------------------------------------------

    static void OneResamplerPerRate()
    {
        Console.WriteLine("one resampler per connection — the same block at two rates is two steps and two counts");

        var slow = new BlockResampler(44_100);
        var fast = new BlockResampler(48_000);
        short[] block = Dc(ColourEntries, 2_000);

        slow.Push(0, block, ColourEntries);
        fast.Push(0, block, ColourEntries);

        double slowStep = ((long)BlockRate << 32) / 44_100 / Math.Pow(2, 32);
        double fastStep = ((long)BlockRate << 32) / 48_000 / Math.Pow(2, 32);

        Check(Math.Abs(slowStep - 5.6689) < 0.0001 && Math.Abs(fastStep - 5.2083) < 0.0001,
            "the two steps are 5.6689 and 5.2083 entries a sample — the rate is the connection's, not the process's",
            $"{slowStep:F4} and {fastStep:F4} entries a sample");

        Check(slow.Produced == 884 && fast.Produced == 962,
            "and one block is 884 samples at 44 100 and 962 at 48 000 — two pages in one process would have shared one of these",
            $"{slow.Produced:N0} and {fast.Produced:N0} sample(s) from the same {ColourEntries:N0} entries");

        Console.WriteLine();
    }

    // ---- the block's own shapes -------------------------------------------------------------------

    static short[] Dc(int entries, short value)
    {
        short[] block = new short[entries * BlockResampler.ChannelCount];

        for (int index = 0; index < block.Length; index++)
        {
            block[index] = value;
        }

        return block;
    }

    static short[] Ramp(int samples)
    {
        short[] pcm = new short[samples * BlockResampler.ChannelCount];

        for (int index = 0; index < samples; index++)
        {
            pcm[index * 2] = (short)(index % 32_768);
            pcm[(index * 2) + 1] = (short)(-(index % 32_768));
        }

        return pcm;
    }

    static byte[] Screen(int columns, int rows)
    {
        byte[] screen = new byte[columns * rows * 4];

        for (int index = 0; index < columns * rows; index++)
        {
            screen[(index * 4) + 3] = 255;
        }

        return screen;
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
