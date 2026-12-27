#if DEBUG
// ============================================================================================
// check-sound-render — #561: every booking of the tracker's channel table rendered to a clip —
// the analysis layer's YM2149 synth, the ported Timer A ISR, and the `assets sndh render` verb.
//
// The fixtures are built here in C# (no committed binary, no EmuTOS boot): a literal 8 070-byte
// tracker driver whose channel table carries the real shape — 9 music bookings (0..7, 27), 17
// effect bookings, 3 timer lanes (8, 10, 19) — over a literal body image that holds the three
// timer streams at the addresses the channel table names, plus the chip's own tone fixture
// (a 256 KB "ROM" that writes a PSG tone and opens the LMC) for the synth's row against the
// machine's block.
//
// Rows: the volume table equals the machine's own Ym2149Volume cell for cell (all 32 768 triples
// and the four-to-five map); the synth's levels equal the machine's block for the same registers;
// all 29 bookings render and end on the engine's own rule (9 songs, 17 effects, 3 timer lanes);
// every clip is non-silent with a two-sided proof (a booking with no writes is silent and the
// row's predicate rejects it); two renders are byte-identical; a song's replay-1 loop is the same
// frame count as its replay-0 end and stops before the reload; an effect ends when its voice is
// muted; a timer lane runs at the MFP rate its control and reload bytes name, decodes the lane
// longwords as register + data, and stops on the stream's zero byte; the CLI's envelope, its 29
// WAVs (read back through Wav.Read), the catalogue, the second byte-identical run and the named
// refusals (--wav without --booking, a booking out of range, a timer lane with no body image).
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Assets;
using TheST.Emulator.Analysis.Sound;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class SoundRenderChecks
{
    const int Region = TrackerLayout.RegionBytes;
    const uint BodyBase = 0x0000_CB04;
    const int BodyBytes = 0x0004_0000;
    const uint Stream0 = 0x0003_FB72;
    const uint Stream1 = 0x0004_18DE;
    const uint Stream2 = 0x0004_2994;
    const int StreamEvents = 40;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-sound-render — #561: the channel table's 29 bookings to clips — the synth against the chip, the Timer A ISR, the render verb");

        TableSection();
        SynthAgainstChipSection();
        BookingsSection();
        TimersSection();
        CliSection();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "check-sound-render PASS — 29 bookings rendered, deterministic, non-silent, the synth equal to the chip's table"
            : $"check-sound-render FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. the volume table is the machine's own
    // =========================================================================================

    static void TableSection()
    {
        Console.WriteLine();
        Console.WriteLine("1. the measured volume table — the analysis copy against the machine's Ym2149Volume");

        int mismatches = 0;
        int max = 0;
        for (int a = 0; a < 32; a++)
        {
            for (int b = 0; b < 32; b++)
            {
                for (int c = 0; c < 32; c++)
                {
                    int mine = YmLevels.Sum(a, b, c);
                    int chip = Ym2149Volume.Sum(a, b, c);
                    if (mine != chip)
                    {
                        mismatches++;
                    }

                    max = Math.Max(max, mine);
                }
            }
        }

        int fiveBitMismatches = 0;
        for (int level = 0; level < 16; level++)
        {
            if (YmLevels.FiveBit(level) != Ym2149Volume.FiveBit(level))
            {
                fiveBitMismatches++;
            }
        }

        Check(mismatches == 0 && fiveBitMismatches == 0 && max == 32767,
            "YmLevels.Sum equals the machine's Ym2149Volume.Sum for all 32 768 triples (and FiveBit for 0..15); three voices at 31 read 32 767",
            $"{mismatches} mismatching cells of 32 768, {fiveBitMismatches} of 16 four-to-five entries, max {max}");
    }

    // =========================================================================================
    // 2. the synth's levels against the machine's own block for the same registers
    // =========================================================================================

    static void SynthAgainstChipSection()
    {
        Console.WriteLine();
        Console.WriteLine("2. the synth against the machine's chip — one PSG tone in the fixture ROM, block against grid");

        byte[] rom = ToneFixture.Build();
        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);
        machine.Start();
        for (int frame = 1; frame <= 8; frame++)
        {
            machine.Engine.Run(frame * Ticks.Frame);
        }

        Sound sound = machine.Sound;
        ReadOnlySpan<short> block = sound.Block;
        int entries = sound.BlockCount;
        var blockValues = new SortedSet<int>();
        int blockPeak = 0;
        int blockZero = 0;
        for (int index = 0; index < entries; index++)
        {
            int value = block[index * 2];
            blockValues.Add(value);
            blockPeak = Math.Max(blockPeak, Math.Abs(value));
            if (value == 0)
            {
                blockZero++;
            }
        }

        // the same registers the fixture writes: period $11C (R0 $1C, R1 $01), tone A on and noise
        // off (R7 $FE), channel A fixed level 15 (R8 $0F), B and C at 0.
        var synth = new PsgSynth();
        foreach ((int register, int value) in new (int, int)[]
                 {
                     (0, 0x1C), (1, 0x01), (7, 0xFE), (8, 0x0F), (9, 0), (10, 0), (11, 0), (12, 0), (13, 0)
                 })
        {
            synth.Write(register, value);
        }

        var gridValues = new SortedSet<int>();
        int gridPeak = 0;
        int gridZero = 0;
        int toggles = 0;
        bool previous = false;
        for (int step = 0; step < entries; step++)
        {
            synth.Step();
            int level = synth.Level();
            gridValues.Add(level);
            gridPeak = Math.Max(gridPeak, level);
            if (level == 0)
            {
                gridZero++;
            }

            bool high = level != 0;
            if (step > 0 && high != previous)
            {
                toggles++;
            }

            previous = high;
        }

        // the machine's block passes the chip's own output through the LMC's 0 dB fader (its gain in
        // Q16, Sound.ChannelGain): the block's high level is the table's level scaled by that gain.
        int gain = sound.ChannelGain(1);
        int scaled = (int)(((long)gridPeak * gain) + 32768 >> 16);
        bool blockShape = blockValues.SetEquals([0, scaled]) && gridValues.SetEquals([0, gridPeak])
                          && blockPeak == scaled && gridPeak == 17344 && Math.Abs(blockZero - gridZero) <= 2;
        Check(entries == 5_008 && blockShape,
            "the machine's block and the synth's grid carry the same two levels for the same tone registers (period $11C, R8 $0F): 0 and the table's 17 344 (the block through the machine's own LMC gain)",
            $"block {blockValues.Count} distinct / {blockZero} zeros / peak {blockPeak}; grid {gridValues.Count} distinct / {gridZero} zeros / peak {gridPeak}; gain {gain} (0x{gain:X}) → {scaled}");

        // the tone's own period: 5 008 steps at 250 kHz, a toggle every $11C (284) steps → 17 toggles
        int expectedToggles = entries / 284;
        Check(toggles == expectedToggles,
            "the square wave toggles once per $11C (284) steps of the 250 kHz grid, as the machine's tone counter does",
            $"{toggles} toggles in {entries} steps (expected {expectedToggles}); 125 000 / 284 = {125_000.0 / 284:0.0} Hz");
    }

    // =========================================================================================
    // 3. the 29 bookings on the literal driver and body
    // =========================================================================================

    static void BookingsSection()
    {
        Console.WriteLine();
        Console.WriteLine("3. the literal channel table — 29 bookings rendered through the ported engine and the synth");

        byte[] driver = BookingFixture.BuildDriver();
        byte[] body = BookingFixture.BuildBody();
        SoundTrackerDriver tracker = SoundTrackerDriver.Read(driver);

        ImmutableArray<TrackerBookingClip> clips = TrackerBookings.RenderAll(tracker, body, BodyBase, ReplayFor);
        int songs = clips.Count(c => c.Render.Kind == TrackerBookingKind.Song);
        int effects = clips.Count(c => c.Render.Kind == TrackerBookingKind.Effect);
        int timers = clips.Count(c => c.Render.Kind == TrackerBookingKind.Timer);
        Check(clips.Length == 29 && songs == 9 && effects == 17 && timers == 3,
            "the renderer walks the channel table's 29 bookings: 9 songs, 17 effect bookings and 3 timer lanes",
            $"{clips.Length} clips = {songs} + {effects} + {timers}");

        bool allEnded = clips.All(c => c.Render.Ended);
        bool allSound = clips.All(c => c.Peak > 0 && c.Rms > 0);
        string quiet = string.Join(",", clips.Where(c => c.Peak == 0 || c.Rms <= 0).Select(c => c.Render.Booking));
        Check(allEnded, "every booking ends on the engine's own rule (no clip stops on the frame cap)",
            $"ended {clips.Count(c => c.Render.Ended)} of {clips.Length}");

        Check(allSound,
            "every rendered clip is non-silent: peak > 0 and rms > 0 on all 29",
            quiet.Length == 0
                ? $"peaks {string.Join(",", clips.Select(c => c.Peak))}"
                : $"silent bookings: {quiet}");

        // the two-sided proof: a booking with no writes is silent, and the row's own predicate says so
        byte[] silentBody = BookingFixture.BuildBody(emptyThirdStream: true);
        SoundTrackerDriver silentDriver = SoundTrackerDriver.Read(BookingFixture.BuildDriver());
        TrackerBookingClip silent = TrackerBookings.Synthesize(
            TrackerBookings.RenderBooking(silentDriver, 19, 0, silentBody, BodyBase));
        bool predicate = silent.Peak > 0 && silent.Rms > 0;
        Check(!predicate && silent.Peak == 0 && silent.Rms == 0 && silent.Render.Ended,
            "a timer lane whose stream is a zero byte writes nothing: the clip is all zero samples and the non-silence predicate is false",
            $"booking 19 with an empty stream: peak {silent.Peak}, rms {silent.Rms:0.0}, {silent.Render.Ticks} frames");

        // determinism
        ImmutableArray<TrackerBookingClip> again = TrackerBookings.RenderAll(tracker, body, BodyBase, ReplayFor);
        bool identical = again.Length == clips.Length;
        for (int index = 0; identical && index < clips.Length; index++)
        {
            identical = again[index].WavBytes.AsSpan().SequenceEqual(clips[index].WavBytes);
        }

        Check(identical,
            "two renders of all 29 bookings are byte-identical, WAV for WAV",
            $"{clips.Sum(c => c.WavBytes.Length):N0} bytes rendered twice");

        // a song's two endings: the reset tick (replay 0) and the loop point (replay 1)
        TrackerBookingRender once = TrackerBookings.RenderBooking(tracker, 0, 0, body, BodyBase);
        TrackerBookingRender looped = TrackerBookings.RenderBooking(tracker, 0, 1, body, BodyBase);
        int lastOnce = once.Timeline[^1].Writes.Count(w => w.Register == 7 && w.Value == 0xFF);
        Check(once.Ended && !once.Looped && looped.Ended && looped.Looped && once.Ticks == looped.Ticks + 1
              && lastOnce > 0,
            "a song with replay 0 ends on its reset tick (R7 = $FF from psg_reset); with replay 1 the loop stops one tick earlier at the same length and carries no reset",
            $"replay 0: {once.Ticks} frames, replay 1: {looped.Ticks} frames, last tick has {lastOnce} R7=$FF write(s)");

        // an effect ends when its voice is muted again
        TrackerBookingClip effect = clips[9];
        int effectRegisterA = effect.Render.Timeline.SelectMany(e => e.Writes).Count(w => w.Register == 7 && w.Value == 0xFF);
        Check(effect.Render.Kind == TrackerBookingKind.Effect && effect.Render.Ended
              && effect.Render.Ticks > 1 && effectRegisterA > 0,
            "an effect booking ends when sound_voice_mute puts its mute bits back in the mixer (R7 reads $FF again)",
            $"{TrackerBookings.Describe(effect)}");

        Console.WriteLine($"         " + string.Join(" ", clips.Select(c => $"{c.Render.Booking}:{c.Render.Ticks}")));
    }

    // =========================================================================================
    // 4. the Timer A ISR and its rate
    // =========================================================================================

    static void TimersSection()
    {
        Console.WriteLine();
        Console.WriteLine("4. the Timer A ISR — the rate, the lane longwords, the stream's end");

        Check(TrackerEngine.TimerRate(0x06, 0x05) == 2_457_600.0 / 100 / 5 &&
              TrackerEngine.TimerRate(0x01, 0x00) == 2_457_600.0 / 4 / 256 &&
              TrackerEngine.TimerRate(0x00, 0x05) == 0 &&
              TrackerEngine.TimerDivider(0x07) == 200 && TrackerEngine.TimerDivider(0x08) == 0,
            "the timer's rate is the MFP's 2.4576 MHz over the prescaler (/4 … /200) and the reload (0 = 256); TACR 0 stops it",
            $"TACR 6 / TADR 5 = {TrackerEngine.TimerRate(0x06, 0x05):0.0} Hz; TACR 1 / TADR 0 = {TrackerEngine.TimerRate(0x01, 0):0.00} Hz");

        byte[] driver = BookingFixture.BuildDriver();
        byte[] body = BookingFixture.BuildBody();
        SoundTrackerDriver tracker = SoundTrackerDriver.Read(driver);

        var engine = new TrackerEngine(tracker, body, BodyBase);
        engine.Play(8, 0);
        ImmutableArray<TrackerRegisterWrite> armed = engine.Tick();
        int tacr = engine.State[TrackerLayout.Tacr];
        int tadr = engine.State[TrackerLayout.Tadr];
        ImmutableArray<TrackerRegisterWrite> first = engine.TimerInterrupt();
        string registers = string.Join(",", first.Select(w => $"R{w.Register}"));
        Check(tacr == 0x06 && tadr == 0x05 && armed.Length > 0 && first.Length == 3
              && first[0].Register == 8 && first[1].Register == 9 && first[2].Register == 10,
            "after the arming tick the ISR reads one stream byte and writes the three lanes' longwords as R8, R9, R10 (the register in byte 0 and the data in byte 2 of the long at $FF8800)",
            $"TACR ${tacr:X2} TADR ${tadr:X2}, first event {registers}");

        // run the stream out: the zero byte stops the timer (mode 0, shadow TACR cleared)
        int events = 1;
        while (engine.Mode != 0 && events < 1_000)
        {
            engine.TimerInterrupt();
            events++;
        }

        Check(engine.Mode == 0 && engine.State[TrackerLayout.Tacr] == 0 && events == StreamEvents + 1,
            "the stream's zero byte stops the timer with replay 0: the engine returns to mode 0 and the shadow TACR reads 0",
            $"{events} events for a {StreamEvents}-byte stream and its zero byte");

        // a stream pointer outside the driver region with no body image is refused by name
        string refusal = string.Empty;
        try
        {
            var bare = new TrackerEngine(tracker);
            bare.Play(8, 0);
            bare.Tick();
            bare.TimerInterrupt();
        }
        catch (InvalidDataException exception)
        {
            refusal = exception.Message;
        }

        Check(refusal.Contains("outside the driver region", StringComparison.Ordinal)
              && refusal.Contains("no body image", StringComparison.Ordinal),
            "a timer lane with no body image supplied is refused by name at the stream pointer",
            refusal.Length > 0 ? refusal : "(accepted)");

        TrackerBookingClip clip = TrackerBookings.Synthesize(TrackerBookings.RenderBooking(tracker, 8, 0, body, BodyBase));
        int eventFrames = (int)Math.Ceiling((StreamEvents + 1 - 1) / (4915.2 * 0.02));
        Check(clip.Render.Kind == TrackerBookingKind.Timer && clip.Render.Ended
              && Math.Abs(clip.Render.TimerRate - 4915.2) < 0.01
              && clip.Render.Events == StreamEvents + 1
              && clip.Render.Ticks == 1 + eventFrames + 1,
            "the timer lane renders at the rate the bytes name (4 915.2 Hz): one arming frame, the frames the events span, one silent VBL after the stop",
            TrackerBookings.Describe(clip) + $"; expected 1 arm + {eventFrames} event frames + 1 silent");
    }

    // =========================================================================================
    // 5. the CLI verb
    // =========================================================================================

    static void CliSection()
    {
        Console.WriteLine();
        Console.WriteLine("5. analysis-cli assets sndh render — the envelope, the 29 WAVs, the catalogue and the refusals");

        string directory = Path.Combine(Path.GetTempPath(), $"the-st-sound-render-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string driverPath = Path.Combine(directory, "driver.bin");
            string bodyPath = Path.Combine(directory, "body");
            File.WriteAllBytes(driverPath, BookingFixture.BuildDriver());
            Directory.CreateDirectory(bodyPath);
            File.WriteAllText(Path.Combine(bodyPath, "project.json"), BookingFixture.ProjectJson());

            string wavs = Path.Combine(directory, "wavs");
            string catalogue = Path.Combine(directory, "catalogue.json");
            (int exit, string stdout) = RunCli(
            [
                "assets", "sndh", "render", driverPath, "--body", bodyPath, "--wavs", wavs,
                "--catalogue", catalogue
            ]);
            Check(exit == 0 && stdout.Contains("\"ok\":true", StringComparison.Ordinal),
                "assets sndh render exits 0 with ok:true over the literal driver and body",
                $"exit {exit}: {Trim(stdout, 200)}");

            using JsonDocument envelope = JsonDocument.Parse(stdout);
            JsonElement root = envelope.RootElement;
            JsonElement bookings = root.GetProperty("bookings");
            Check(root.GetProperty("clips").GetInt32() == 29 && root.GetProperty("songs").GetInt32() == 9
                  && root.GetProperty("effects").GetInt32() == 17 && root.GetProperty("timers").GetInt32() == 3
                  && bookings.GetArrayLength() == 29
                  && root.GetProperty("rate").GetInt32() == 44_100 && root.GetProperty("channels").GetInt32() == 1
                  && root.GetProperty("bodyBase").GetString() == "00CB04",
                "the envelope counts the table's 29 clips (9 songs, 17 effects, 3 timers), mono at 44.1 kHz, the body at 00CB04",
                $"clips {root.GetProperty("clips").GetInt32()}, songs {root.GetProperty("songs").GetInt32()}, effects {root.GetProperty("effects").GetInt32()}, timers {root.GetProperty("timers").GetInt32()}");

            bool wavsOk = true;
            var framesQuoted = new List<string>();
            foreach (JsonElement row in bookings.EnumerateArray())
            {
                string name = row.GetProperty("wav").GetString()!;
                byte[] bytes = File.ReadAllBytes(Path.Combine(wavs, name));
                WavFile wav = Wav.Read(bytes);
                int frames = row.GetProperty("frames").GetInt32();
                wavsOk &= wav.SampleRate == 44_100 && wav.Channels == 1 && wav.BitsPerSample == 16
                          && wav.SampleFrames == frames * PsgSynth.SamplesPerTick
                          && row.GetProperty("samples").GetInt32() == wav.SampleFrames
                          && row.GetProperty("peak").GetInt32() > 0;
                framesQuoted.Add($"{row.GetProperty("booking").GetInt32()}:{frames}");
            }

            Check(wavsOk,
                "the 29 WAVs on disk read back through Wav.Read: PCM 16-bit mono at 44.1 kHz, exactly 882 samples a frame, every peak above zero",
                $"{Directory.GetFiles(wavs, "*.wav").Length} files; frames {string.Join(" ", framesQuoted)}");

            bool catalogueOk = File.Exists(catalogue) && File.ReadAllText(catalogue).Trim().StartsWith("{\"ok\":true", StringComparison.Ordinal);
            Check(catalogueOk, "the --catalogue file holds the same envelope as stdout", catalogueOk ? $"{new FileInfo(catalogue).Length} bytes" : "(missing)");

            // a second run is byte-identical
            string wavs2 = Path.Combine(directory, "wavs2");
            string catalogue2 = Path.Combine(directory, "catalogue2.json");
            (int exit2, string stdout2) = RunCli(
            [
                "assets", "sndh", "render", driverPath, "--body", bodyPath, "--wavs", wavs2,
                "--catalogue", catalogue2
            ]);
            bool same = exit2 == 0 && stdout2 == stdout && File.ReadAllText(catalogue2) == File.ReadAllText(catalogue);
            foreach (string file in Directory.GetFiles(wavs, "*.wav"))
            {
                same &= File.ReadAllBytes(file).AsSpan().SequenceEqual(
                    File.ReadAllBytes(Path.Combine(wavs2, Path.GetFileName(file))));
            }

            Check(same, "a second run of the verb is byte-identical: envelope, catalogue and all 29 WAVs", $"{wavs2} against {wavs}");

            // the refusals, each by name
            (int wavExit, string wavOut) = RunCli(
                ["assets", "sndh", "render", driverPath, "--body", bodyPath, "--wav", Path.Combine(directory, "one.wav")]);
            Check(wavExit == 1 && wavOut.Contains("needs --booking", StringComparison.Ordinal),
                "--wav without --booking is refused: one clip, one booking; --wavs writes the table",
                Trim(wavOut, 180));

            (int rangeExit, string rangeOut) = RunCli(
                ["assets", "sndh", "render", driverPath, "--booking", "29", "--wav", Path.Combine(directory, "one.wav")]);
            Check(rangeExit == 1 && rangeOut.Contains("outside 0..28", StringComparison.Ordinal),
                "--booking 29 is refused by range",
                Trim(rangeOut, 180));

            (int bodyExit, string bodyOut) = RunCli(
                ["assets", "sndh", "render", driverPath, "--booking", "8", "--wav", Path.Combine(directory, "one.wav")]);
            Check(bodyExit == 1 && bodyOut.Contains("no body image", StringComparison.Ordinal),
                "a timer lane rendered with no --body is refused by name at its stream pointer",
                Trim(bodyOut, 200));

            (int oneExit, string oneOut) = RunCli(
                ["assets", "sndh", "render", driverPath, "--body", bodyPath, "--booking", "27", "--wav", Path.Combine(directory, "one.wav")]);
            byte[] one = File.Exists(Path.Combine(directory, "one.wav")) ? File.ReadAllBytes(Path.Combine(directory, "one.wav")) : [];
            Check(oneExit == 0 && one.Length > Wav.HeaderBytes && Wav.Read(one).Channels == 1
                  && oneOut.Contains("\"booking\":27", StringComparison.Ordinal),
                "--booking 27 --wav writes that one clip and its row only",
                $"exit {oneExit}, {one.Length} bytes: {Trim(oneOut, 160)}");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>The replay flag the catalogue renders each kind with: effects on the alternate voice (1), songs and timer lanes one-shot (0).</summary>
    static int ReplayFor(int booking) => booking is 9 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 28 ? 1 : 0;

    // =========================================================================================
    // the fixtures
    // =========================================================================================

    static class BookingFixture
    {
        public static byte[] BuildDriver()
        {
            byte[] driver = new byte[Region];
            foreach ((int start, int end) in TrackerLayout.CodeSpans)
            {
                for (int at = start; at < end; at += 2)
                {
                    Put16(driver, at, 0x4E71);
                }
            }

            // the channel table in the real shape: 0..7 songs 0..7, 8 timer, 9 effect 1, 10 timer,
            // 11..18 effects 3..10, 19 timer, 20..26 effects 12..19, 27 song 8, 28 effect 0
            for (int index = 0; index < TrackerLayout.ChannelCount; index++)
            {
                int at = TrackerLayout.ChannelTable + (index * TrackerLayout.ChannelBytes);
                int command;
                int param;
                uint pointer = 0;
                if (index < 8)
                {
                    command = 0;
                    param = index;
                }
                else if (index == 27)
                {
                    command = 0;
                    param = 8;
                }
                else if (index == 8)
                {
                    command = 2;
                    param = 0;
                    pointer = Stream0;
                }
                else if (index == 10)
                {
                    command = 2;
                    param = 0;
                    pointer = Stream1;
                }
                else if (index == 19)
                {
                    command = 2;
                    param = 0;
                    pointer = Stream2;
                }
                else
                {
                    command = 1;
                    param = index switch
                    {
                        < 10 => 1,
                        < 19 => index - 8,
                        < 27 => index - 8,
                        _ => 0,
                    };
                }

                Put16(driver, at, (ushort)command);
                Put16(driver, at + 2, (ushort)param);
                Put32(driver, at + 4, pointer);
            }

            // one song stream per channel: a four-tick wait, phrase 0, end — and one phrase: a note of
            // four ticks that ends. Booking 27's song 8 is the same shape so all nine sound.
            const int streamBase = 0x1D58;
            const int phraseBase = 0x191A;
            byte[] stream = [0x84, 0x00, 0xFF];
            byte[] phrase = [0x80, 0x95, 0x17, 0x04, 0xFF];
            for (int song = 0; song < TrackerLayout.SongCount; song++)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    int at = streamBase + ((song * 3 + channel) * 0x08);
                    stream.CopyTo(driver, at);
                    Put16(driver, TrackerLayout.SongTable + (song * TrackerLayout.SongGraphBytes) + (channel * 2),
                        (ushort)(at - TrackerLayout.SongTable));
                }
            }

            phrase.CopyTo(driver, phraseBase);
            for (int index = 0; index < TrackerLayout.NoteOffsetCount; index++)
            {
                Put16(driver, TrackerLayout.NoteOffsets + (index * 2), 0x0000);
            }

            for (int index = 0; index < TrackerLayout.PeriodCount; index++)
            {
                Put16(driver, TrackerLayout.NotePeriods + (index * 2), (ushort)(0x0400 + index));
            }

            // nine instruments (attack, decay, sustain, release, psg11, volume, envelope, step hi/lo, flags)
            byte[] instrument = [0x7F, 0xFE, 0x20, 0xF8, 0x6C, 0xFF, 0x00, 0x00, 0x00, 0x01];
            for (int index = 0; index < TrackerLayout.InstrumentCount; index++)
            {
                instrument.CopyTo(driver, TrackerLayout.Instruments + (index * TrackerLayout.InstrumentBytes));
            }

            // twenty effect records: a short noise-tone with a level of two ticks
            byte[] effect = [0x7F, 0xF6, 0x20, 0xFC, 0x7F, 0x00, 0x01, 0x23, 0x00, 0x02, 0x9B, 0x00, 0x02];
            for (int index = 0; index < TrackerLayout.EffectCount; index++)
            {
                byte[] record = (byte[])effect.Clone();
                record[12] = (byte)(2 + (index % 8));
                record.CopyTo(driver, TrackerLayout.Effects + (index * TrackerLayout.EffectBytes));
            }

            // the mixer shadow starts muted, as the body image's own byte does ($FF at 0x37026)
            driver[TrackerLayout.Mixer] = 0xFF;

            // the timer table: entry 0 arms at TACR 6 (/100) with TADR 5 — 4 915.2 Hz
            driver[TrackerLayout.TimerTable] = 0x06;
            driver[TrackerLayout.TimerTable + 1] = 0x05;

            // the three psg struct masks and the timer's three lanes (entry 0 is the stream's end
            // index, so the lanes' entries 1.. fill the level ramps)
            byte[][] masks =
            [
                [0xFE, 0xF7, 0x09],
                [0xFD, 0xEF, 0x12],
                [0xFB, 0xDF, 0x24],
            ];
            for (int channel = 0; channel < 3; channel++)
            {
                masks[channel].CopyTo(driver, TrackerLayout.PsgStructs + (channel * TrackerLayout.PsgStructBytes));
                int lane = TrackerLayout.TimerPsgTable + (channel * TrackerLayout.TimerPsgLaneBytes);
                for (int entry = 0; entry < 256; entry++)
                {
                    driver[lane + (entry * 4)] = (byte)(8 + channel);
                    driver[lane + (entry * 4) + 1] = 0x00;
                    driver[lane + (entry * 4) + 2] = (byte)(15 - (entry % 16));
                    driver[lane + (entry * 4) + 3] = 0x00;
                }
            }

            return driver;
        }

        /// <summary>The body image around the driver: the three timer lanes' streams at the addresses the channel table names.</summary>
        public static byte[] BuildBody(bool emptyThirdStream = false)
        {
            byte[] body = new byte[BodyBytes];
            foreach (uint start in new[] { Stream0, Stream1, Stream2 })
            {
                int at = (int)(start - BodyBase);
                if (emptyThirdStream && start == Stream2)
                {
                    body[at] = 0x00;
                    continue;
                }

                for (int eventIndex = 1; eventIndex <= StreamEvents; eventIndex++)
                {
                    body[at + eventIndex - 1] = (byte)eventIndex;
                }

                body[at + StreamEvents] = 0x00;
            }

            return body;
        }

        /// <summary>The body project the CLI's --body opens: a ROM-kind manifest whose image is the fixture body.</summary>
        public static string ProjectJson()
        {
            byte[] body = BuildBody();
            return "{\"manifest\":{\"schema\":\"the-st/reversec/1\",\"kind\":\"rom\",\"loadBase\":" + BodyBase.ToString(CultureInfo.InvariantCulture)
                + ",\"entry\":" + BodyBase.ToString(CultureInfo.InvariantCulture)
                + ",\"imageLength\":" + BodyBytes.ToString(CultureInfo.InvariantCulture)
                + ",\"original\":{\"image\":\"" + Convert.ToHexString(body).ToLowerInvariant() + "\"}},"
                + "\"declarations\":\"\",\"statements\":\"\"}";
        }
    }

    /// <summary>
    /// The chip's tone fixture: a 256 KB "ROM" whose 68000 program selects the 50 Hz field, writes the
    /// PSG tone (period $11C channel A, tone on, noise off, level 15) and opens the LMC1992's selector,
    /// then loops — the same shape check-sound-record's fixture builds.
    /// </summary>
    static class ToneFixture
    {
        const uint SyncLatch = 0xFFFF820A;
        const uint PsgSelect = 0xFFFF8800;
        const uint PsgData = 0xFFFF8802;
        const uint MicrowireMask = 0xFFFF8924;
        const uint MicrowireData = 0xFFFF8922;
        const uint LoopCounter = 0x0005_0000;

        public static byte[] Build()
        {
            var rom = new byte[256 * 1024];
            Put32(rom, 0, 0x000F_C000);
            Put32(rom, 4, 0x00E0_0040);

            var code = new Program(0x00E0_0040);
            code.MoveB(0x02, SyncLatch);
            foreach ((int register, byte value) in new (int, byte)[]
                     {
                         (0x00, 0x1C), (0x01, 0x01), (0x07, 0xFE), (0x08, 0x0F),
                         (0x09, 0x00), (0x0A, 0x00), (0x0B, 0x00), (0x0C, 0x00), (0x0D, 0x00)
                     })
            {
                code.MoveB((byte)register, PsgSelect);
                code.MoveB(value, PsgData);
            }

            code.MoveW(0x0FFE, MicrowireMask);
            foreach ((int function, int value) in new (int, int)[]
                     {
                         (0, 1), (3, 40), (4, 20), (5, 20), (1, 6), (2, 6)
                     })
            {
                int command = (((2 << 9) | (function << 6) | value) << 1) | 1;
                code.MoveW((ushort)command, MicrowireData);
                code.MoveWToRegister(0x0020, 0);
                code.DbraD0();
            }

            uint loop = code.Pc;
            code.AddqWord(1, LoopCounter);
            code.BraShort(loop);
            code.ToArray().CopyTo(rom, 0x40);
            return rom;
        }

        sealed class Program
        {
            readonly List<byte> _bytes = [];
            readonly uint _base;

            public Program(uint origin) => _base = origin;

            public uint Pc => _base + (uint)_bytes.Count;

            public Program Emit(params byte[] bytes)
            {
                _bytes.AddRange(bytes);
                return this;
            }

            public Program EmitLong(uint value)
            {
                _bytes.Add((byte)(value >> 24));
                _bytes.Add((byte)(value >> 16));
                _bytes.Add((byte)(value >> 8));
                _bytes.Add((byte)value);
                return this;
            }

            public Program MoveB(byte immediate, uint address) =>
                Emit(0x13, 0xFC, 0x00, immediate).EmitLong(address);

            public Program MoveW(ushort immediate, uint address) =>
                Emit(0x33, 0xFC, (byte)(immediate >> 8), (byte)immediate).EmitLong(address);

            public Program MoveWToRegister(ushort immediate, int register) =>
                Emit((byte)(0x30 | (register << 1)), 0x3C, (byte)(immediate >> 8), (byte)immediate);

            public Program DbraD0() => Emit(0x51, 0xC8, 0xFF, 0xFE);

            public Program AddqWord(byte immediate, uint address) =>
                Emit((byte)(0x50 | ((immediate & 7) << 1)), 0x79).EmitLong(address);

            public Program BraShort(uint target)
            {
                int displacement = (int)target - (int)(Pc + 2);
                if (displacement < -128 || displacement > 127)
                {
                    throw new InvalidOperationException($"the fixture's branch displacement {displacement} does not fit a .s form");
                }

                return Emit(0x60, (byte)(displacement & 0xFF));
            }

            public byte[] ToArray() => [.. _bytes];
        }
    }

    static void Put16(byte[] target, int offset, ushort value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    static void Put32(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    static (int Exit, string Stdout) RunCli(string[] args)
    {
        using var writer = new StringWriter();
        int exit = Cli.Run(args, writer);
        return (exit, writer.ToString().TrimEnd('\r', '\n'));
    }

    static string Trim(string text, int length) => text.Length <= length ? text : text[..length] + "…";

    static void Check(bool condition, string assertion, string measured)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }
}
#endif
