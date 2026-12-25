using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Debugger;
using TheST.Machine;
using SystemControlUnitModel = TheST.Machine.Chips.SystemControlUnit;

namespace TheST.Emulator.Analysis;

/// <summary>
/// <c>probe</c> (#472, <c>design/machine-debugging.md</c>): the deterministic replay probe in the
/// tree — the contract scratch's <c>stprobe</c> carried, driven through
/// <see cref="ReplayProbe"/>. Writes the observation files under <c>--dir</c> (trace.txt, calls.txt,
/// frames.csv, ram-F.bin, ram-hit-H.bin, picture-F.ppm, peek.txt, fdc.txt, cycles.txt) and prints
/// the one JSON object on stdout. <c>--out</c> stays the CLI's payload file; <c>--dir</c> is the
/// probe's output directory.
/// </summary>
public static partial class Cli
{
    /// <summary>The probe's help line, shared by the parser and the unknown-option error.</summary>
    internal const string ProbeUsage =
        "probe --rom <file> [--floppy <file>] [--insert-at FRAME[:PATH]] [--frames N] [--dir DIR] " +
        "[--frames-csv] [--ram-at F,F,...] [--ram-hit H,H,...] [--peek F:ADDR:LEN]... " +
        "[--call-lo HEX] [--call-hi HEX] [--call-max N] [--call-from F] [--ring N] [--trace F0:F1] " +
        "[--no-digest] [--picture-at F,F,...] [--fdc-log] " +
        "[--state-csv] [--lines-at F,F,...] " +
        "[--read-watch LO:HI] [--write-watch LO:HI] [--watch-from F] [--watch-to F]";

    /// <summary>Run the probe verb: parse the flags, run the replay, write the observation files.</summary>
    static JsonOut ProbeVerb(List<string> arguments)
    {
        var options = new ReplayProbeOptions();
        string directory = ".";
        bool framesCsv = false;
        bool fdcLog = false;
        bool watchAsked = false;
        bool stateCsv = false;
        var linesAt = new HashSet<int>();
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
                case "--dir":
                    directory = Next(arguments, ref index, "--dir");
                    break;
                case "--insert-at":
                {
                    string text = Next(arguments, ref index, "--insert-at");
                    int colon = text.IndexOf(':', StringComparison.Ordinal);
                    options.InsertAtFrame = ParseProbeCount(colon < 0 ? text : text[..colon], "--insert-at");
                    if (colon < 0)
                    {
                        options.InsertPath = null;
                    }
                    else
                    {
                        string path = text[(colon + 1)..];
                        if (path.Length == 0)
                        {
                            throw new ArgumentException($"--insert-at '{text}' names no path after ':'");
                        }

                        options.InsertPath = path;
                    }

                    break;
                }

                case "--frames-csv":
                    framesCsv = true;
                    break;
                case "--no-digest":
                    options.PictureSha = false;
                    break;
                case "--fdc-log":
                    fdcLog = true;
                    break;
                case "--ram-at":
                    foreach (string item in Next(arguments, ref index, "--ram-at").Split(','))
                    {
                        options.RamAtFrames.Add(ParseProbeCount(item, "--ram-at"));
                    }

                    break;
                case "--ram-hit":
                    foreach (string item in Next(arguments, ref index, "--ram-hit").Split(','))
                    {
                        options.RamAtHits.Add(ParseProbeCount(item, "--ram-hit"));
                    }

                    break;
                case "--picture-at":
                    foreach (string item in Next(arguments, ref index, "--picture-at").Split(','))
                    {
                        options.PictureAtFrames.Add(ParseProbeCount(item, "--picture-at"));
                    }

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

                case "--call-lo":
                    options.CallLo = ParseAddress(Next(arguments, ref index, "--call-lo"));
                    break;
                case "--call-hi":
                    options.CallHi = ParseAddress(Next(arguments, ref index, "--call-hi"));
                    break;
                case "--call-max":
                    options.CallMax = ParseProbeCount(Next(arguments, ref index, "--call-max"), "--call-max");
                    break;
                case "--call-from":
                    options.CallFromFrame = ParseProbeCount(Next(arguments, ref index, "--call-from"), "--call-from");
                    break;
                case "--ring":
                    options.RingDepth = ParseProbeCount(Next(arguments, ref index, "--ring"), "--ring");
                    break;
                case "--trace":
                {
                    string text = Next(arguments, ref index, "--trace");
                    int colon = text.IndexOf(':', StringComparison.Ordinal);
                    if (colon <= 0 || colon == text.Length - 1)
                    {
                        throw new ArgumentException($"--trace '{text}' is not 'F0:F1'");
                    }

                    int from = ParseProbeCount(text[..colon], "--trace");
                    int to = ParseProbeCount(text[(colon + 1)..], "--trace");
                    if (to < from)
                    {
                        throw new ArgumentException($"--trace '{text}': the window ends before it starts");
                    }

                    options.TraceFromFrame = from;
                    options.TraceToFrame = to;
                    break;
                }

                case "--state-csv":
                    stateCsv = true;
                    break;
                case "--lines-at":
                    foreach (string item in Next(arguments, ref index, "--lines-at").Split(','))
                    {
                        linesAt.Add(ParseProbeCount(item, "--lines-at"));
                    }

                    break;
                case "--read-watch":
                    options.ReadWatch = ParseProbeRange(Next(arguments, ref index, "--read-watch"), "--read-watch");
                    watchAsked = true;
                    break;
                case "--write-watch":
                    options.WriteWatch = ParseProbeRange(Next(arguments, ref index, "--write-watch"), "--write-watch");
                    watchAsked = true;
                    break;
                case "--watch-from":
                    options.WatchFromFrame = ParseProbeCount(Next(arguments, ref index, "--watch-from"), "--watch-from");
                    break;
                case "--watch-to":
                    options.WatchToFrame = ParseProbeCount(Next(arguments, ref index, "--watch-to"), "--watch-to");
                    break;
                default:
                    throw new ArgumentException($"unknown probe option '{option}'; {ProbeUsage}");
            }
        }

        if (options.InsertAtFrame > 0 && options.InsertPath is null && options.FloppyPath is null)
        {
            throw new ArgumentException("probe: --insert-at without ':PATH' needs --floppy to remount the boot disk");
        }

        if (watchAsked && !ReplayProbe.SupportsCycleWatch)
        {
            // The named refusal a Release build owes: the CPU's CycleObserver is a Debug instrument.
            throw new InvalidOperationException("probe: cycle watch is a Debug-build instrument");
        }

        Directory.CreateDirectory(directory);
        options.Peeks.AddRange(peeks);

        using var probe = new ReplayProbe(options);
        StreamWriter? framesWriter = null;
        StreamWriter? traceWriter = null;
        StreamWriter? callWriter = null;
        StreamWriter? peekWriter = null;
        StreamWriter? cycleWriter = null;
        StreamWriter? stateWriter = null;
        try
        {
            if (framesCsv)
            {
                framesWriter = new StreamWriter(Path.Combine(directory, "frames.csv"));
                framesWriter.WriteLine("frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff");
            }

            if (stateCsv)
            {
                stateWriter = new StreamWriter(Path.Combine(directory, "state.csv"));
                stateWriter.WriteLine("frame,pc,instructions,video_base,va,line,cyc,w8201,w8203,w820d,w820f,w8260");
            }

            if (options.TraceFromFrame >= 0)
            {
                traceWriter = new StreamWriter(Path.Combine(directory, "trace.txt"));
                StreamWriter sink = traceWriter;
                probe.TraceObserver = (frame, clock, pc, opcode) =>
                    sink.WriteLine($"{frame} {clock} {pc:x6} {opcode:x4}");
            }

            if (options.CallLo != 0 || options.CallHi != 0)
            {
                callWriter = new StreamWriter(Path.Combine(directory, "calls.txt"));
                StreamWriter sink = callWriter;
                probe.CallHitRecorded += hit =>
                {
                    sink.WriteLine(
                        $"== hit {hit.Hit} pc={hit.Pc:x6} clock={hit.Clock} op={hit.Opcode:x4} ring={hit.Ring} " +
                        $"line={hit.Line} cyc={hit.Cycle} lineTicks={hit.LineTicks} tbe={hit.TimerBExpiries} " +
                        $"dec={hit.DeCounts} der={hit.DeRecords}");
                    foreach (ReplayRingEntry entry in hit.Entries)
                    {
                        sink.WriteLine($"  {entry.Clock} {entry.Pc:x6} {entry.Opcode:x4}");
                    }

                    sink.Flush();
                    if (hit.RamDump is not null)
                    {
                        File.WriteAllBytes(Path.Combine(directory, $"ram-hit-{hit.Hit}.bin"), hit.RamDump);
                    }
                };
            }

            if (peeks.Count > 0)
            {
                peekWriter = new StreamWriter(Path.Combine(directory, "peek.txt"));
            }

            if (watchAsked)
            {
                cycleWriter = new StreamWriter(Path.Combine(directory, "cycles.txt"));
                StreamWriter sink = cycleWriter;
                ReplayProbe watched = probe;
                probe.SetCycleObserver((isWrite, functionCode, address, data) =>
                {
                    int frame = watched.Frame;
                    if (frame < options.WatchFromFrame || frame > options.WatchToFrame)
                    {
                        return;
                    }

                    if (isWrite && options.WriteWatch is { } write && address >= write.Lo && address <= write.Hi)
                    {
                        sink.WriteLine($"W {functionCode} {address:x6} {data:x4} pc={watched.Pc:x6}");
                    }

                    if (!isWrite && options.ReadWatch is { } read && address >= read.Lo && address <= read.Hi)
                    {
                        sink.WriteLine($"R {functionCode} {address:x6} {data:x4} pc={watched.Pc:x6}");
                    }
                });
            }

            StreamWriter? csv = framesWriter;
            StreamWriter? peekSink = peekWriter;
            StreamWriter? stateSink = stateWriter;
            probe.FrameCompleted += observation =>
            {
                csv?.WriteLine(
                    $"{observation.Frame},{observation.Instructions},{observation.Pc:x6},{observation.Fields}," +
                    $"{observation.FirstTick},{observation.OutOfRange},{observation.Sha16},{observation.PixelDiff}");

                if (stateSink is not null)
                {
                    SystemControlUnitModel scu = probe.Machine.SystemControlUnit;
                    long at = (long)observation.Frame * Ticks.Frame;
                    (int line, long lineStart, long _) = scu.LineGeometryAt(at);
                    stateSink.WriteLine(
                        $"{observation.Frame},{observation.Pc:x6},{observation.Instructions},{scu.VideoBase:x6}," +
                        $"{scu.VideoAddressAt(at):x6},{line},{(at - lineStart) / 4}," +
                        $"{scu.HeldAt(0xFF8201u):x2},{scu.HeldAt(0xFF8203u):x2},{scu.HeldAt(0xFF820Du):x2}," +
                        $"{scu.HeldAt(0xFF820Fu):x2},{scu.HeldAt(0xFF8260u):x2}");
                }

                if (linesAt.Contains(observation.Frame))
                {
                    SystemControlUnitModel scu = probe.Machine.SystemControlUnit;
                    long start = (long)observation.Frame * Ticks.Frame;
                    int lineCount = (int)(Ticks.Frame / Ticks.Line);
                    using var lineSink = new StreamWriter(Path.Combine(directory, $"lines-{observation.Frame}.csv"));
                    lineSink.WriteLine("line,tick,pc,video_base,va,w8201,w8203,w8205,w8207,w8209,w820f");
                    for (int line = 0; line < lineCount; line++)
                    {
                        long tick = start + line * Ticks.Line;
                        probe.Machine.Engine.Run(tick);
                        lineSink.WriteLine(
                            $"{line},{tick},{probe.Pc:x6},{scu.VideoBase:x6},{scu.VideoAddressAt(tick):x6}," +
                            $"{scu.HeldAt(0xFF8201u):x2},{scu.HeldAt(0xFF8203u):x2},{scu.HeldAt(0xFF8205u):x2}," +
                            $"{scu.HeldAt(0xFF8207u):x2},{scu.HeldAt(0xFF8209u):x2},{scu.HeldAt(0xFF820Fu):x2}");
                    }
                }

                if (peekSink is not null && observation.Peeks.Length > 0)
                {
                    foreach (ReplayPeekResult peek in observation.Peeks)
                    {
                        peekSink.WriteLine($"peek@{peek.Frame} {peek.Address:x6}: {Convert.ToHexString(peek.Bytes)}");
                    }
                }

                if (observation.PicturePpm is not null)
                {
                    File.WriteAllBytes(Path.Combine(directory, $"picture-{observation.Frame}.ppm"), observation.PicturePpm);
                }

                if (observation.RamDump is not null)
                {
                    File.WriteAllBytes(Path.Combine(directory, $"ram-{observation.Frame}.bin"), observation.RamDump);
                }
            };

            probe.Run();

            if (fdcLog)
            {
                using var fdcWriter = new StreamWriter(Path.Combine(directory, "fdc.txt"));
                foreach (ReplayFdcRow row in probe.FloppyCommands(120))
                {
                    fdcWriter.WriteLine($"{row.Instant} {row.Value:x2} seq={row.Seq}");
                }
            }

            var json = new JsonOut();
            json.BeginObject();
            json.Prop("ok", true).Prop("verb", "probe")
                .Prop("frames", options.Frames)
                .Prop("pc", probe.Pc.ToString("x6", CultureInfo.InvariantCulture))
                .Prop("instructions", probe.Instructions)
                .Prop("machineTime", probe.MachineTime)
                .Prop("callHits", probe.CallHits)
                .Prop("traceLines", (int)probe.TraceLines);
            json.EndObject();
            return json;
        }
        finally
        {
            framesWriter?.Dispose();
            traceWriter?.Dispose();
            callWriter?.Dispose();
            peekWriter?.Dispose();
            cycleWriter?.Dispose();
            stateWriter?.Dispose();
        }
    }

    static int ParseProbeCount(string text, string option)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < 0)
        {
            throw new ArgumentException($"{option} '{text}' is not a count");
        }

        return value;
    }

    static (uint Lo, uint Hi) ParseProbeRange(string text, string option)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == text.Length - 1)
        {
            throw new ArgumentException($"{option} '{text}' is not 'LO:HI'");
        }

        uint lo = ParseAddress(text[..colon]);
        uint hi = ParseAddress(text[(colon + 1)..]);
        if (hi < lo)
        {
            throw new ArgumentException($"{option} '{text}': the range ends before it starts");
        }

        return (lo, hi);
    }
}
