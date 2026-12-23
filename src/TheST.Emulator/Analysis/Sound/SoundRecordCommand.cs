using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Debugger;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // sound-record — the machine's PSG output to a WAV, with a per-frame sound-state log (#516)
    // =========================================================================================

    /// <summary>The verb's help line, shared by the parser and the unknown-option error.</summary>
    internal const string SoundRecordUsage =
        "sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F] [--rate Hz] " +
        "--wav <file> [--log <file>] [--peek FRAME:ADDR:LEN]...";

    /// <summary>
    /// Run the verb: parse the flags, boot as <c>probe</c> boots and record the sound block frame by
    /// frame. <c>--wav</c> is the recording; <c>--log</c> the per-frame JSON array; <c>--out</c>
    /// stays the CLI's payload file (the generic pre-parse consumes it), so the two are named apart.
    /// </summary>
    static JsonOut SoundRecordVerb(List<string> arguments)
    {
        var options = new Sound.SoundRecordOptions();
        string? wavPath = null;
        string? logPath = null;
        var peeks = new List<ReplayPeekRequest>();

        for (int index = 0; index < arguments.Count; index++)
        {
            string option = arguments[index];
            switch (option)
            {
                case "--rom":
                    options.RomPath = Next(arguments, ref index, "--rom");
                    break;
                case "--floppy":
                    options.FloppyPath = Next(arguments, ref index, "--floppy");
                    break;
                case "--frames":
                    options.Frames = ParseProbeCount(Next(arguments, ref index, "--frames"), "--frames");
                    break;
                case "--from-frame":
                    options.FromFrame = ParseProbeCount(Next(arguments, ref index, "--from-frame"), "--from-frame");
                    break;
                case "--rate":
                    options.Rate = ParseProbeCount(Next(arguments, ref index, "--rate"), "--rate");
                    break;
                case "--wav":
                    wavPath = Next(arguments, ref index, "--wav");
                    break;
                case "--log":
                    logPath = Next(arguments, ref index, "--log");
                    break;
                case "--peek":
                {
                    string text = Next(arguments, ref index, "--peek");
                    string[] parts = text.Split(':');
                    if (parts.Length != 3)
                    {
                        throw new ArgumentException($"--peek '{text}' is not 'FRAME:ADDR:LEN'");
                    }

                    int frame = ParseProbeCount(parts[0], "--peek");
                    uint address = ParseAddress(parts[1]);
                    uint length = ParseAddress(parts[2]);
                    if (length == 0 || length > 0x10_0000)
                    {
                        throw new ArgumentException($"--peek '{text}': length is not a count in 1..1048576");
                    }

                    peeks.Add(new ReplayPeekRequest(frame, address, (int)length));
                    break;
                }

                default:
                    throw new ArgumentException($"unknown sound-record option '{option}'; {SoundRecordUsage}");
            }
        }

        if (wavPath is null)
        {
            throw new ArgumentException($"sound-record needs --wav <file> (--out is the CLI's payload file); {SoundRecordUsage}");
        }

        options.Peeks.AddRange(peeks);
        Sound.SoundRecordResult result = Sound.SoundRecord.Run(options);

        File.WriteAllBytes(wavPath, result.Wav);
        if (logPath is not null)
        {
            File.WriteAllText(logPath, WriteSoundRecordLog(result.Log) + "\n");
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "sound-record");
        json.Prop("frames", result.Frames)
            .Prop("fromFrame", result.FromFrame)
            .Prop("recordedFrames", result.Log.Length)
            .Prop("rate", result.Rate)
            .Prop("channels", result.Channels)
            .Prop("channelRule", Sound.SoundRecord.ChannelRule)
            .Prop("sampleFrames", result.SampleFrames)
            .Prop("blocks", result.Blocks)
            .Prop("drops", result.Drops)
            .Prop("wavBytes", result.Wav.Length)
            .Prop("logRows", result.Log.Length);
        json.EndObject();
        return json;
    }

    /// <summary>The per-frame log: one object a frame — <c>{frame, blocks, samples, peeks}</c>.</summary>
    static string WriteSoundRecordLog(ImmutableArray<Sound.SoundRecordFrame> rows)
    {
        var json = new JsonOut();
        json.BeginArray();
        foreach (Sound.SoundRecordFrame row in rows)
        {
            json.BeginObject();
            json.Prop("frame", row.Frame).Prop("blocks", row.Blocks).Prop("samples", row.Samples);
            json.BeginArray("peeks");
            foreach (ReplayPeekResult peek in row.Peeks)
            {
                json.BeginObject();
                json.Prop("address", peek.Address.ToString("X6", CultureInfo.InvariantCulture))
                    .Prop("bytes", Convert.ToHexString(peek.Bytes));
                json.EndObject();
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();
        return json.ToString();
    }
}
