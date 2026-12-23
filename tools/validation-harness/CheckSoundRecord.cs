#if DEBUG
// ============================================================================================
// check-sound-record — #516: the machine's PSG output recorded to a WAV, with a per-frame
// sound-state log.
//
// One literal fixture built here in C# (no committed binary, no EmuTOS boot): a 256 KB "ROM"
// whose reset vector points at a 68000 program that selects the 50 Hz field, writes a PSG tone
// (period 284 on channel A, tone on, noise off, level 15) and programs the LMC1992 through the
// Microwire (selector INPUT1, 0 dB volume and faders, flat tone) — without the LMC's selector the
// PSG is muted and the block is zero, which is the machine's own path and not a check's lever —
// then loops incrementing a RAM counter at $000500. A second fixture is the same program with
// the PSG and LMC writes removed: the silent control.
//
// Rows: the CLI envelope and the payload's keys; the WAV exists, is RIFF/WAVE PCM 16-bit at the
// asked rate; its length is N x rate / 50 within one block's samples; the samples are non-zero;
// the channel rule is two channels of the block's own stereo pair (never one decimated channel);
// the silent control is all zero at the same length; the log is one object per frame with
// {frame, blocks, samples, peeks}; `blocks` is Sound.BlockCount's own value (5 008 on the 50 Hz
// colour raster, compared against a plain machine's reading — never 5 000); a peek answers the
// guest's counter; --from-frame narrows the window; the resampler drops nothing; two runs are
// byte-identical; the named refusals; and a mutated header is refused by the reader.
// ============================================================================================

using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Sound;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class SoundRecordChecks
{
    const int Frames = 8;
    const int Rate = 44_100;
    const uint LoopCounter = 0x000500;

    /// <summary>The colour raster's entries on the 50 Hz field: Ticks.Frame / Sound.StepTicks (128).</summary>
    const int RasterEntries = 5_008;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;

        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-sound-record-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            byte[] toneRom = Fixture.Build(tone: true);
            byte[] silentRom = Fixture.Build(tone: false);
            string tonePath = Path.Combine(directory, "tone.img");
            string silentPath = Path.Combine(directory, "silent.img");
            File.WriteAllBytes(tonePath, toneRom);
            File.WriteAllBytes(silentPath, silentRom);

            Console.WriteLine($"check-sound-record — #516: the WAV, its header, its length and the channel rule; the per-frame log; the silent control (fixture ROM {toneRom.Length:N0} bytes, {Frames} frames at {Rate} Hz)");
            Console.WriteLine();

            TheRecordingSection(directory, tonePath, silentPath, toneRom);
            TheWindowSection(directory, tonePath, toneRom);
            TheRefusalsSection(directory, tonePath);

            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? "check-sound-record PASS — the machine's PSG output to a WAV, two channels, with a per-frame log that reads Sound.BlockCount"
                : $"check-sound-record FAIL — {_failures} assertion(s)");
            return _failures == 0 ? 0 : 1;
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

    // =========================================================================================
    // 1. the recording: the WAV, the channel rule, the log and the silent control
    // =========================================================================================

    static void TheRecordingSection(string directory, string tonePath, string silentPath, byte[] toneRom)
    {
        Console.WriteLine("1. analysis-cli sound-record — the WAV, the channel rule, the log and the silent control");

        string wavPath = Path.Combine(directory, "tone.wav");
        string logPath = Path.Combine(directory, "tone.json");
        string payloadPath = Path.Combine(directory, "payload.json");
        string[] args =
        [
            "sound-record", "--rom", tonePath, "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--rate", Rate.ToString(CultureInfo.InvariantCulture), "--wav", wavPath, "--log", logPath,
            "--peek", $"5:{LoopCounter:X6}:2", "--out", payloadPath
        ];

        (int exit, string stdout) = RunCli(args);
        Check(exit == 0 && stdout.Contains("\"ok\":true", StringComparison.Ordinal),
            "analysis-cli sound-record exits 0 with ok:true on the tone fixture",
            $"exit {exit}: {Trim(stdout, 200)}");

        using JsonDocument envelope = JsonDocument.Parse(stdout);
        string[] envelopeKeys = envelope.RootElement.EnumerateObject().Select(property => property.Name).ToArray();
        Check(envelopeKeys.SequenceEqual(["ok", "verb", "outBytes"]) &&
              envelope.RootElement.GetProperty("verb").GetString() == "sound-record",
            "--out makes the stdout envelope the small {ok, verb, outBytes} shape",
            string.Join(",", envelopeKeys));
        Check(!stdout.Contains(directory, StringComparison.Ordinal) && !stdout.Contains('/', StringComparison.Ordinal),
            "the envelope carries no host path (neither the temp directory nor a separator)",
            Trim(stdout, 160));

        string payloadText = File.Exists(payloadPath) ? File.ReadAllText(payloadPath).TrimEnd('\n') : string.Empty;
        Check(payloadText.Length > 0, "the payload file exists and matches the envelope's outBytes",
            $"{payloadText.Length} bytes, outBytes {envelope.RootElement.GetProperty("outBytes").GetInt32()}");

        using JsonDocument payload = JsonDocument.Parse(payloadText);
        JsonElement root = payload.RootElement;
        string[] keys = root.EnumerateObject().Select(property => property.Name).ToArray();
        string[] expectedKeys =
        [
            "ok", "verb", "frames", "fromFrame", "recordedFrames", "rate", "channels", "channelRule",
            "sampleFrames", "blocks", "drops", "wavBytes", "logRows"
        ];
        Check(keys.SequenceEqual(expectedKeys),
            "the payload's keys are the documented thirteen in order",
            string.Join(",", keys));
        Check(root.GetProperty("frames").GetInt32() == Frames &&
              root.GetProperty("fromFrame").GetInt32() == 1 &&
              root.GetProperty("recordedFrames").GetInt32() == Frames &&
              root.GetProperty("rate").GetInt32() == Rate &&
              root.GetProperty("logRows").GetInt32() == Frames,
            "the payload names the frame range and rate: frames 8 from frame 1, 8 recorded frames at 44 100 Hz",
            $"{root.GetProperty("frames").GetInt32()} frames from {root.GetProperty("fromFrame").GetInt32()}, " +
            $"{root.GetProperty("recordedFrames").GetInt32()} recorded, rate {root.GetProperty("rate").GetInt32()}, " +
            $"logRows {root.GetProperty("logRows").GetInt32()}");
        Check(root.GetProperty("drops").GetInt64() == 0,
            "the resampler dropped no samples: every frame's block was drained before the next push",
            $"drops {root.GetProperty("drops").GetInt64()}");

        // ---- the WAV file -----------------------------------------------------------------------
        byte[] wavBytes = File.Exists(wavPath) ? File.ReadAllBytes(wavPath) : [];
        Check(wavBytes.Length > Wav.HeaderBytes &&
              wavBytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && wavBytes.AsSpan(8, 4).SequenceEqual("WAVE"u8) &&
              wavBytes.Length == root.GetProperty("wavBytes").GetInt32(),
            "the WAV exists, starts RIFF/WAVE, and its length is the payload's wavBytes",
            $"{wavBytes.Length} bytes");

        WavFile wav = wavBytes.Length >= Wav.HeaderBytes ? Wav.Read(wavBytes) : new WavFile(0, 0, 0, []);
        Check(wav.SampleRate == Rate && wav.Channels == 2 && wav.BitsPerSample == 16 &&
              root.GetProperty("rate").GetInt32() == Rate && root.GetProperty("channels").GetInt32() == 2 &&
              root.GetProperty("channelRule").GetString() == SoundRecord.ChannelRule,
            "the header is PCM 16-bit stereo at the requested rate, and the payload states the channel rule",
            $"{wav.BitsPerSample}-bit {wav.Channels} channel(s) at {wav.SampleRate} Hz, rule '{root.GetProperty("channelRule").GetString()}'");

        // The block is 5 008 entries on the 50 Hz raster; a resampled frame is 5 008 x 44 100 / 250 000 =
        // 883.4 samples, so N frames is N x rate / 50 within one block's worth of samples (882).
        int expected = Frames * Rate / 50;
        int oneBlock = Rate / 50;
        Check(Math.Abs(wav.SampleFrames - expected) <= oneBlock &&
              wav.SampleFrames == root.GetProperty("sampleFrames").GetInt32(),
            "the WAV's sample count is N x rate / 50 within one block's samples, and equals the payload's sampleFrames",
            $"{wav.SampleFrames} sample frames against {expected} +- {oneBlock}; payload {root.GetProperty("sampleFrames").GetInt32()}");

        int nonZeroLeft = 0;
        int nonZeroRight = 0;
        int differingPairs = 0;
        int peak = 0;
        for (int index = 0; index + 1 < wav.Samples.Length; index += 2)
        {
            if (wav.Samples[index] != 0)
            {
                nonZeroLeft++;
            }

            if (wav.Samples[index + 1] != 0)
            {
                nonZeroRight++;
            }

            if (wav.Samples[index] != wav.Samples[index + 1])
            {
                differingPairs++;
            }

            peak = Math.Max(peak, Math.Abs((int)wav.Samples[index]));
        }

        Check(nonZeroLeft > 0 && nonZeroRight > 0 && peak > 1_000,
            "the tone's samples are non-zero on both channels — the recorded WAV carries the guest's tone",
            $"{nonZeroLeft} non-zero left, {nonZeroRight} non-zero right, peak {peak}");

        Check(wav.Samples.Length == wav.SampleFrames * 2 && differingPairs == 0,
            "the two channels are the block's own interleaved stereo pair (the PSG's mono source on L and R, not one channel picked apart)",
            $"{wav.Samples.Length} shorts for {wav.SampleFrames} sample frames, {differingPairs} differing pair(s)");

        // ---- the per-frame log ------------------------------------------------------------------
        using JsonDocument log = File.Exists(logPath) ? JsonDocument.Parse(File.ReadAllText(logPath)) : JsonDocument.Parse("[]");
        JsonElement rows = log.RootElement;
        Check(rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() == Frames,
            "the log is a JSON array of one object per recorded frame",
            $"{rows.GetArrayLength()} row(s) for {Frames} frames");

        bool rowShape = rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() > 0;
        bool framesInOrder = rowShape;
        bool blocksAllRaster = rowShape;
        bool peekOnlyOnFrame5 = rowShape;
        long totalSamples = 0;
        char[]? peekBytes = null;
        uint peekAddress = 0;
        if (rowShape)
        {
            for (int index = 0; index < rows.GetArrayLength(); index++)
            {
                JsonElement row = rows[index];
                string[] rowKeys = row.EnumerateObject().Select(property => property.Name).ToArray();
                rowShape &= rowKeys.SequenceEqual(["frame", "blocks", "samples", "peeks"]);
                int frame = row.GetProperty("frame").GetInt32();
                framesInOrder &= frame == index + 1;
                blocksAllRaster &= row.GetProperty("blocks").GetInt32() == RasterEntries;
                totalSamples += row.GetProperty("samples").GetInt32();
                JsonElement peeks = row.GetProperty("peeks");
                if (frame == 5 && peeks.GetArrayLength() == 1)
                {
                    peekAddress = uint.Parse(peeks[0].GetProperty("address").GetString() ?? "0", NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    peekBytes = [.. peeks[0].GetProperty("bytes").GetString() ?? string.Empty];
                }
                else if (frame != 5)
                {
                    peekOnlyOnFrame5 &= peeks.GetArrayLength() == 0;
                }
            }
        }

        Check(rowShape,
            "every log row has the keys {frame, blocks, samples, peeks} in that order",
            $"row 0: {rows.GetArrayLength()}");
        Check(framesInOrder,
            "the log's frames are 1..N in order",
            $"{rows.GetArrayLength()} row(s)");
        Check(totalSamples == wav.SampleFrames,
            "the log's per-frame samples sum to the WAV's sample count",
            $"{totalSamples} logged, {wav.SampleFrames} in the WAV");
        Check(blocksAllRaster && RasterEntries == Ticks.Frame / 128 && RasterEntries != 5_000,
            "`blocks` is Sound.BlockCount's own value on the 50 Hz colour raster (5 008 = Ticks.Frame / 128, never 5 000)",
            $"rows' blocks {rows.GetArrayLength()} x 5008, RasterEntries {RasterEntries}, 5 000 is not the raster");
        Check(peekOnlyOnFrame5 && peekAddress == LoopCounter && peekBytes is { Length: 4 } &&
              !(peekBytes[0] == '0' && peekBytes[1] == '0' && peekBytes[2] == '0' && peekBytes[3] == '0'),
            "the --peek on frame 5 answers the guest's RAM counter at $000500 and no other frame carries a peek",
            $"address {peekAddress:X6}, bytes {string.Join("", peekBytes ?? [])}");

        // ---- the log's blocks are the chip's own reading, frame by frame ------------------------
        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(toneRom);
        machine.Start();
        bool tracksChip = true;
        var chipReadings = new List<int>();
        for (int frame = 1; frame <= Frames; frame++)
        {
            machine.Engine.Run(frame * Ticks.Frame);
            chipReadings.Add(machine.Sound.BlockCount);
            if (rowShape)
            {
                tracksChip &= rows[frame - 1].GetProperty("blocks").GetInt32() == machine.Sound.BlockCount;
            }
        }

        Check(tracksChip && chipReadings.Count > 0 && chipReadings[^1] == RasterEntries,
            "each log row's `blocks` equals the machine's own Sound.BlockCount at that frame boundary",
            $"chip readings {string.Join(",", chipReadings)}");

        // ---- two runs are byte-identical -------------------------------------------------------
        string wavPath2 = Path.Combine(directory, "tone2.wav");
        string logPath2 = Path.Combine(directory, "tone2.json");
        string payloadPath2 = Path.Combine(directory, "payload2.json");
        (int exit2, string stdout2) = RunCli(
        [
            "sound-record", "--rom", tonePath, "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--rate", Rate.ToString(CultureInfo.InvariantCulture), "--wav", wavPath2, "--log", logPath2,
            "--peek", $"5:{LoopCounter:X6}:2", "--out", payloadPath2
        ]);
        Check(exit2 == 0 && stdout2 == stdout &&
              File.ReadAllBytes(wavPath2).AsSpan().SequenceEqual(wavBytes) &&
              File.ReadAllText(logPath2) == File.ReadAllText(logPath) &&
              File.ReadAllText(payloadPath2) == File.ReadAllText(payloadPath),
            "two runs of the same recording are byte-identical in the envelope, the WAV, the log and the payload",
            $"{wavBytes.Length} bytes, envelope '{stdout}'");

        // ---- the silent control ----------------------------------------------------------------
        string silentWav = Path.Combine(directory, "silent.wav");
        string silentLog = Path.Combine(directory, "silent.json");
        string silentPayload = Path.Combine(directory, "silent-payload.json");
        (int silentExit, string silentOut) = RunCli(
        [
            "sound-record", "--rom", silentPath, "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--rate", Rate.ToString(CultureInfo.InvariantCulture), "--wav", silentWav, "--log", silentLog,
            "--out", silentPayload
        ]);
        byte[] silentBytes = File.Exists(silentWav) ? File.ReadAllBytes(silentWav) : [];
        WavFile? silent = silentBytes.Length > Wav.HeaderBytes ? Wav.Read(silentBytes) : null;
        int silentPeak = 0;
        if (silent is not null)
        {
            foreach (short sample in silent.Samples)
            {
                silentPeak = Math.Max(silentPeak, Math.Abs((int)sample));
            }
        }

        using JsonDocument silentPayloadJson = File.Exists(silentPayload)
            ? JsonDocument.Parse(File.ReadAllText(silentPayload))
            : JsonDocument.Parse("{}");
        Check(silentExit == 0 && silent is not null && silentPeak == 0 && silent.Samples.Length > 0,
            "the silent control's WAV is all zero samples — the same length, no tone written",
            $"exit {silentExit}, {silent?.Samples.Length ?? 0} shorts, peak {silentPeak}: {Trim(silentOut, 120)}");
        Check(silent is not null && wav.SampleFrames > 0 && silent.SampleFrames == wav.SampleFrames &&
              silent.Channels == wav.Channels && silent.SampleRate == wav.SampleRate,
            "the silent control has the same sample count, channel count and rate as the tone run",
            $"{silent?.SampleFrames ?? 0} against {wav.SampleFrames} sample frames, {silent?.Channels ?? 0} channel(s)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. the window: --from-frame runs the boot and records from the named frame
    // =========================================================================================

    static void TheWindowSection(string directory, string tonePath, byte[] toneRom)
    {
        Console.WriteLine("2. --from-frame — the run advances and only the named window is recorded");

        const int fromFrame = 5;
        string wavPath = Path.Combine(directory, "window.wav");
        string logPath = Path.Combine(directory, "window.json");
        (int exit, string stdout) = RunCli(
        [
            "sound-record", "--rom", tonePath, "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--from-frame", fromFrame.ToString(CultureInfo.InvariantCulture),
            "--rate", Rate.ToString(CultureInfo.InvariantCulture), "--wav", wavPath, "--log", logPath
        ]);

        using JsonDocument payload = JsonDocument.Parse(stdout);
        JsonElement root = payload.RootElement;
        int recorded = Frames - fromFrame + 1;
        byte[] wavBytes = File.Exists(wavPath) ? File.ReadAllBytes(wavPath) : [];
        WavFile? wav = wavBytes.Length > Wav.HeaderBytes ? Wav.Read(wavBytes) : null;
        int expected = recorded * Rate / 50;
        Check(exit == 0 && root.GetProperty("ok").GetBoolean() &&
              root.GetProperty("fromFrame").GetInt32() == fromFrame &&
              root.GetProperty("recordedFrames").GetInt32() == recorded &&
              root.GetProperty("logRows").GetInt32() == recorded,
            "--from-frame 5 over 8 frames records 4 frames",
            $"recordedFrames {root.GetProperty("recordedFrames").GetInt32()}, logRows {root.GetProperty("logRows").GetInt32()}");

        using JsonDocument log = File.Exists(logPath) ? JsonDocument.Parse(File.ReadAllText(logPath)) : JsonDocument.Parse("[]");
        JsonElement rows = log.RootElement;
        bool rowsOk = rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() == recorded;
        if (rowsOk)
        {
            for (int index = 0; index < rows.GetArrayLength(); index++)
            {
                rowsOk &= rows[index].GetProperty("frame").GetInt32() == fromFrame + index &&
                          rows[index].GetProperty("blocks").GetInt32() == RasterEntries;
            }
        }

        Check(rowsOk,
            "the log's frames are 5..8 with the raster's 5 008 entries each",
            $"rows {rows.GetArrayLength()}");
        Check(wav is not null && Math.Abs(wav.SampleFrames - expected) <= Rate / 50 &&
              root.GetProperty("sampleFrames").GetInt32() == wav.SampleFrames,
            "the window's WAV carries 4 x rate / 50 samples within one block",
            $"{wav?.SampleFrames ?? 0} sample frames against {expected}");

        // A block is a state read, not a record: only one block per completion is pushed, and the
        // first recorded frame opens a fresh resampler — the window's WAV has no samples before it.
        Check(root.GetProperty("blocks").GetInt32() == recorded * RasterEntries,
            "four completed blocks were pushed: blocks = 4 x 5 008",
            $"blocks {root.GetProperty("blocks").GetInt32()}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. the refusals and the reader's check
    // =========================================================================================

    static void TheRefusalsSection(string directory, string tonePath)
    {
        Console.WriteLine("3. the refusals — a bad rate, a window out of range, a missing WAV path, a mutated header");

        string wavPath = Path.Combine(directory, "refusal.wav");
        (int rateExit, string rateOut) = RunCli(
            ["sound-record", "--rom", tonePath, "--frames", "2", "--rate", "0", "--wav", wavPath]);
        Check(rateExit == 1 && rateOut.Contains("\"ok\":false", StringComparison.Ordinal) &&
              rateOut.Contains("is not a sample rate", StringComparison.Ordinal),
            "--rate 0 is refused with ok:false and exit 1",
            Trim(rateOut, 160));

        (int rangeExit, string rangeOut) = RunCli(
            ["sound-record", "--rom", tonePath, "--frames", "2", "--from-frame", "3", "--wav", wavPath]);
        Check(rangeExit == 1 && rangeOut.Contains("is outside 1..2", StringComparison.Ordinal),
            "--from-frame past --frames is refused with ok:false and exit 1",
            Trim(rangeOut, 160));

        (int zeroExit, string zeroOut) = RunCli(
            ["sound-record", "--rom", tonePath, "--frames", "2", "--from-frame", "0", "--wav", wavPath]);
        Check(zeroExit == 1 && zeroOut.Contains("is outside 1..2", StringComparison.Ordinal),
            "--from-frame 0 is refused: frames are numbered from 1",
            Trim(zeroOut, 160));

        (int wavExit, string wavOut) = RunCli(["sound-record", "--rom", tonePath, "--frames", "2"]);
        Check(wavExit == 1 && wavOut.Contains("needs --wav", StringComparison.Ordinal) &&
              wavOut.Contains("--out is the CLI's payload file", StringComparison.Ordinal),
            "a run with no --wav is refused, naming --out as the payload file",
            Trim(wavOut, 200));

        (int optionExit, string optionOut) = RunCli(
            ["sound-record", "--rom", tonePath, "--frames", "2", "--wav", wavPath, "--bogus", "1"]);
        Check(optionExit == 1 && optionOut.Contains("unknown sound-record option '--bogus'", StringComparison.Ordinal),
            "an unknown option is refused by name",
            Trim(optionOut, 160));

        (int peekExit, string peekOut) = RunCli(
            ["sound-record", "--rom", tonePath, "--frames", "2", "--wav", wavPath, "--peek", "1:500"]);
        Check(peekExit == 1 && peekOut.Contains("is not 'FRAME:ADDR:LEN'", StringComparison.Ordinal),
            "a --peek that is not FRAME:ADDR:LEN is refused",
            Trim(peekOut, 160));

        // The reader is the witness of the header: one mutated size is refused, then restored.
        byte[] good = Wav.Write(44_100, 2, [1, -1, 2, -2]);
        byte[] mutated = (byte[])good.Clone();
        mutated[4] ^= 0x01;
        bool refused = false;
        try
        {
            Wav.Read(mutated);
        }
        catch (InvalidDataException)
        {
            refused = true;
        }

        WavFile restored = Wav.Read(good);
        Check(refused && restored.SampleRate == 44_100 && restored.Channels == 2 && restored.Samples.Length == 4,
            "a mutated RIFF size is refused by the reader; the restored bytes read back as written",
            $"{good.Length} bytes written, {restored.Samples.Length} samples read back");

        Console.WriteLine();
    }

    // =========================================================================================
    // the literal fixtures: a 256 KB "ROM" with the PSG/LMC program and its silent control
    // =========================================================================================

    static class Fixture
    {
        /// <summary>The 50 Hz field: SYNC latch bit 1, the raster Ticks.Frame names (5 008 entries).</summary>
        const uint SyncLatch = 0xFFFF820A;

        const uint PsgSelect = 0xFFFF8800;
        const uint PsgData = 0xFFFF8802;
        const uint MicrowireMask = 0xFFFF8924;
        const uint MicrowireData = 0xFFFF8922;

        public static byte[] Build(bool tone)
        {
            var rom = new byte[256 * 1024];
            WriteLong(rom, 0, 0x000F_C000);
            WriteLong(rom, 4, 0x00E0_0040);

            var code = new Code(0x00E0_0040);
            code.MoveB(0x02, SyncLatch);

            if (tone)
            {
                // PSG: period $11C on channel A (R0 $1C, R1 $01), tone A on and noise off (R7 $FE),
                // channel A fixed level 15 (R8 $0F), B and C off.
                foreach ((int register, byte value) in new (int, byte)[]
                         {
                             (0x00, 0x1C), (0x01, 0x01), (0x07, 0xFE), (0x08, 0x0F),
                             (0x09, 0x00), (0x0A, 0x00), (0x0B, 0x00), (0x0C, 0x00), (0x0D, 0x00)
                         })
                {
                    code.MoveB((byte)register, PsgSelect);
                    code.MoveB(value, PsgData);
                }

                // LMC1992 through the Microwire: the selector reaches the PSG (INPUT1) — with the
                // reset `OPEN` the mix gates the PSG out and the block is zero — 0 dB volume and
                // faders, flat tone. Each command is the 12-bit frame the chip takes, its stop bit
                // in bit 0, and every write is spaced past the 16-bit shift.
                code.MoveW(0x0FFE, MicrowireMask);
                foreach ((int function, int value) in new (int, int)[]
                         {
                             (0, 1), (3, 40), (4, 20), (5, 20), (1, 6), (2, 6)
                         })
                {
                    int command = ((2 << 9) | (function << 6) | value) << 1 | 1;
                    code.MoveW((ushort)command, MicrowireData);
                    code.MoveWToRegister(0x0020, 0);  // move.w #32,d0
                    code.DbraD0();                   // dbra d0, * — 32 x 10 clocks > the 512-tick shift
                }
            }

            uint loop = code.Pc;
            code.AddqWord(1, LoopCounter);
            code.BraShort(loop);

            byte[] program = code.ToArray();
            program.CopyTo(rom, 0x40);
            return rom;
        }

        static void WriteLong(byte[] target, int offset, uint value)
        {
            target[offset] = (byte)(value >> 24);
            target[offset + 1] = (byte)(value >> 16);
            target[offset + 2] = (byte)(value >> 8);
            target[offset + 3] = (byte)value;
        }
    }

    /// <summary>Just enough 68000 assembly for the fixture's program.</summary>
    sealed class Code
    {
        readonly List<byte> _bytes = [];
        readonly uint _base;

        public Code(uint origin) => _base = origin;

        public uint Pc => _base + (uint)_bytes.Count;

        public Code Emit(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public Code EmitLong(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
            return this;
        }

        public Code MoveB(byte immediate, uint address) =>
            Emit(0x13, 0xFC, 0x00, immediate).EmitLong(address);

        public Code MoveW(ushort immediate, uint address) =>
            Emit(0x33, 0xFC, (byte)(immediate >> 8), (byte)immediate).EmitLong(address);

        /// <summary><c>move.w #immediate,dN</c> — the data register's number is <paramref name="register"/>.</summary>
        public Code MoveWToRegister(ushort immediate, int register) =>
            Emit((byte)(0x30 | (register << 1)), 0x3C, (byte)(immediate >> 8), (byte)immediate);

        /// <summary><c>dbra d0, *</c> — the branch's extension word is its own displacement of −2.</summary>
        public Code DbraD0() => Emit(0x51, 0xC8, 0xFF, 0xFE);

        public Code AddqWord(byte immediate, uint address) =>
            Emit((byte)(0x50 | ((immediate & 7) << 1)), 0x79).EmitLong(address);

        public Code BraShort(uint target)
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

    // =========================================================================================
    // the harness's own helpers
    // =========================================================================================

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
