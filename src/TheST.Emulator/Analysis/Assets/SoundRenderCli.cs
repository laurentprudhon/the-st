using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Assets;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Analysis.Sound;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // assets sndh render — every booking of the channel table to a clip and a catalogue (#561)
    // =========================================================================================

    /// <summary>The verb's help line, shared by the parser and the unknown-option error.</summary>
    internal const string SndhRenderUsage =
        "assets sndh render <driver> [--body <project-dir>] [--booking N] [--replay 0|1] [--max-frames N] " +
        "[--wav <file>] [--wavs <dir>] [--catalogue <file>]";

    /// <summary>
    /// <c>assets sndh render &lt;driver&gt;</c> (#561): renders every booking of the tracker's channel
    /// table — the songs, the effect bookings and the timer lanes — through the ported engine and
    /// the analysis layer's YM2149 synth to mono 44.1 kHz WAVs (and a catalogue JSON of the facts the
    /// render measured). <paramref name="options"/> is the verb's option map; <c>--body</c> names the
    /// decompiled body project whose image carries the timer lanes' byte streams (they live outside
    /// the 8 070-byte driver region); without it the timer lanes are refused by name when their
    /// stream pointer leaves the region.
    /// </summary>
    static JsonOut AssetSndhRender(string path, Dictionary<string, string> options)
    {
        byte[] bytes = File.ReadAllBytes(path);
        SoundTrackerDriver driver = SoundTrackerDriver.Read(bytes);
        int maxFrames = IntOption(options, "max-frames", TrackerBookings.MaxFrames);
        if (maxFrames <= 0)
        {
            throw new ArgumentException($"--max-frames {maxFrames} is not a positive frame count");
        }

        ReadOnlyMemory<byte> body = ReadOnlyMemory<byte>.Empty;
        uint bodyBase = 0;
        if (options.TryGetValue("body", out string? bodyPath))
        {
            ProjectDocument project = ProjectDocument.Open(bodyPath);
            if (!project.Manifest.IsRom)
            {
                throw new ArgumentException(
                    $"--body '{bodyPath}' is a {project.Manifest.Kind} project; the timer lanes' streams are read out of a bare image, so the body project must be kind rom");
            }

            body = project.Manifest.OriginalText;
            bodyBase = project.Manifest.ImageStart;
        }

        int only = IntOption(options, "booking", -1);
        if (only < -1 || only >= TrackerLayout.ChannelCount)
        {
            throw new ArgumentException($"--booking {only} is outside 0..{TrackerLayout.ChannelCount - 1}");
        }

        int? forcedReplay = options.ContainsKey("replay") ? IntOption(options, "replay", 0, required: true) : null;
        if (forcedReplay is not null && forcedReplay is not (0 or 1))
        {
            throw new ArgumentException($"--replay {forcedReplay} is neither 0 nor 1");
        }

        string? wavPath = options.GetValueOrDefault("wav");
        string? wavsPath = options.GetValueOrDefault("wavs");
        string? cataloguePath = options.GetValueOrDefault("catalogue");
        if (wavPath is not null && only < 0)
        {
            throw new ArgumentException("--wav writes one clip and needs --booking <n>; use --wavs <dir> for the whole table");
        }

        if (wavsPath is not null)
        {
            Directory.CreateDirectory(wavsPath);
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "assets").Prop("asset", "sndh").Prop("render", true);
        json.Prop("driverBytes", bytes.Length)
            .Prop("driverSha256", AnalysisHash.Sha256Hex(bytes.AsSpan(0, TrackerLayout.RegionBytes)))
            .Prop("rate", PsgSynth.Rate).Prop("channels", 1).Prop("stepsPerSecond", PsgSynth.StepsPerSecond);
        if (!body.IsEmpty)
        {
            json.Prop("bodyBase", bodyBase.ToString("X6", CultureInfo.InvariantCulture))
                .Prop("bodyBytes", body.Length);
        }

        json.BeginArray("bookings");
        int clips = 0;
        int songs = 0;
        int effects = 0;
        int timers = 0;
        foreach (TrackerChannelEntry entry in driver.Channels)
        {
            if (only >= 0 && entry.Index != only)
            {
                continue;
            }

            TrackerBookingKind kind = TrackerBookings.KindOf(entry);
            int replay = forcedReplay ?? (kind == TrackerBookingKind.Effect ? 1 : 0);
            TrackerBookingClip clip = TrackerBookings.Synthesize(
                TrackerBookings.RenderBooking(driver, entry.Index, replay, body, bodyBase, maxFrames));
            TrackerBookingRender render = clip.Render;
            clips++;
            songs += kind == TrackerBookingKind.Song ? 1 : 0;
            effects += kind == TrackerBookingKind.Effect ? 1 : 0;
            timers += kind == TrackerBookingKind.Timer ? 1 : 0;

            byte[] wav = clip.WavBytes;
            string? wavName = null;
            if (wavsPath is not null)
            {
                wavName = string.Create(CultureInfo.InvariantCulture, $"booking-{entry.Index:00}.wav");
                File.WriteAllBytes(Path.Combine(wavsPath, wavName), wav);
            }
            else if (wavPath is not null)
            {
                File.WriteAllBytes(wavPath, wav);
            }

            json.BeginObject();
            json.Prop("booking", entry.Index)
                .Prop("kind", kind == TrackerBookingKind.Song ? "song" : kind == TrackerBookingKind.Effect ? "effect" : "timer")
                .Prop("param", entry.Param)
                .Prop("replay", replay)
                .Prop("frames", render.Ticks)
                .Prop("seconds", Math.Round(render.Seconds, 4))
                .Prop("looped", render.Looped)
                .Prop("ended", render.Ended)
                .Prop("events", render.Events)
                .Prop("steps", render.Steps)
                .Prop("samples", clip.SampleFrames)
                .Prop("peak", clip.Peak)
                .Prop("rms", Math.Round(clip.Rms, 1));
            if (kind == TrackerBookingKind.Timer)
            {
                json.Prop("timerRate", Math.Round(render.TimerRate, 2));
            }

            if (wavName is not null)
            {
                json.Prop("wav", wavName).Prop("wavBytes", wav.Length).Prop("wavSha256", AnalysisHash.Sha256Hex(wav));
            }
            else if (wavPath is not null)
            {
                json.Prop("wav", Path.GetFileName(wavPath)).Prop("wavBytes", wav.Length).Prop("wavSha256", AnalysisHash.Sha256Hex(wav));
            }

            json.EndObject();
        }

        json.EndArray();
        json.Prop("clips", clips).Prop("songs", songs).Prop("effects", effects).Prop("timers", timers);
        json.EndObject();

        if (cataloguePath is not null)
        {
            File.WriteAllText(cataloguePath, json.ToString() + "\n");
        }

        return json;
    }
}
