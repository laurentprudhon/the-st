// ============================================================================================
// #170 — the boot-to-desktop in a WebAssembly build, measured in headless Chrome.
//
// A measurement spike, not a build ticket: this runner exists to answer "can the same machine run
// this boot at 50 Hz in a browser, and at what cost in milliseconds and bytes". It copies
// `tools/validation-harness/BootCommand.cs`'s loop exactly — 1400 frames asked, frame 1 excluded as
// the warm-up, the run cut 150 frames after the desktop arrives in the *instruction observer* — so
// its frame mean is comparable with the native G8 row and its folds with the blessed pair.
//
// The machine is untouched: no `#if WASM`, no browser code in `src/TheST.Machine`. Everything a
// browser needs (the image, the query string, the clock) enters through `main.js`.
// ============================================================================================

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Security.Cryptography;
using System.Runtime.Versioning;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.WasmBoot;

/// <summary>
/// The browser runner. `Main` exists because the SDK wants an entry point; the run is entered from
/// `main.js` (`exports.Bench.Run()`), so nothing depends on `Main` being called.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class Bench
{
    public static void Main() => Console.WriteLine("BENCH: runtime started — the run is driven from main.js");

    /// <summary>`_deskstart` for etos256uk.img — the image is hash-checked below before it is used.</summary>
    const uint DefaultDeskstart = 0x00E2B394;

    /// <summary>The image's sha256 (`roms/emutos-1.4-manifest.json`; #170's brief quotes the same).</summary>
    const string ImageSha256 = "3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0";

    /// <summary>The desktop's own text is a 128 KB window at `_deskstart` (BootCommand.cs's rule, #141).</summary>
    const uint DesktopText = 0x20000;

    const int WarmupFrames = 1;
    const int SettleFrames = 150;

    // ---- what the page supplies (main.js) ------------------------------------------------------
    [JSImport("bench.rom", "main.js")] internal static partial byte[] RomBytes();
    [JSImport("bench.frames", "main.js")] internal static partial int FramesAsked();
    [JSImport("bench.deskstart", "main.js")] internal static partial int Deskstart();
    [JSImport("bench.now", "main.js")] internal static partial double JsNow();
    [JSImport("bench.observer", "main.js")] internal static partial string ObserverMode();

    [JSExport]
    public static void Run()
    {
        int frames = FramesAsked();
        uint deskstart = (uint)Deskstart();
        bool dropObserver = ObserverMode() == "off";
        if (deskstart == 0)
        {
            deskstart = DefaultDeskstart;
        }

        byte[] image = RomBytes();
        string imageHash = Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant();
        Measure("image_sha256", imageHash, "hex", image.Length.ToString(CultureInfo.InvariantCulture),
            imageHash == ImageSha256 ? "matches the manifest" : $"MISMATCH, expected {ImageSha256}");
        if (imageHash != ImageSha256)
        {
            Console.WriteLine("BENCH FAILED: the image is not etos256uk.img");
            return;
        }

        Measure("clock_frequency", Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture), "ticks/s", "n/a", "Stopwatch");
        Measure("clock_resolution_ms", ClockResolutionMs().ToString("F4", CultureInfo.InvariantCulture), "ms", "n/a", "the smallest non-zero step Stopwatch reports");

        var machine = new MachineModel();
        machine.LoadRom(image);

        // The desktop is detected by a symbol, not by a frame number: the first instruction the guest
        // executes inside the desktop's own text, read by the instruction observer (#141).
        int currentFrame = 0;
        int desktopExecutedFrames = -1;
        long instructionsAtDesktop = 0;
        machine.Cpu.Emulator.Observer = (instant, opcode, pc) =>
        {
            if (desktopExecutedFrames < 0 && pc >= deskstart && pc < deskstart + DesktopText)
            {
                desktopExecutedFrames = currentFrame;
                instructionsAtDesktop = machine.Cpu.Emulator.Instructions;
            }
        };

        machine.Start();

        long frameTicks = Ticks.Frame;
        int desktopFrames = -1;
        double frameMsTotal = 0;
        double frameMsMax = 0;
        double frameMsOnDesktop = 0;
        int framesTimed = 0;
        int framesTimedOnDesktop = 0;
        int lastFrame = 0;
        double frameOneMs = 0;
        double firstFiftyTotal = 0;
        int firstFiftyN = 0;
        long allocatedAtStart = AllocatedBytes();

        double wallStart = JsNow();
        for (int frame = 1; frame <= frames; frame++)
        {
            long frameStarted = Stopwatch.GetTimestamp();
            currentFrame = frame;
            machine.Engine.Run(frame * frameTicks);
            double frameMs = (Stopwatch.GetTimestamp() - frameStarted) * 1000.0 / Stopwatch.Frequency;

            // Frame 1 is the JIT/first-touch warm-up and is the one the mean skips (FINDINGS §23).
            if (frame > WarmupFrames)
            {
                frameMsTotal += frameMs;
                framesTimed++;
                if (frameMs > frameMsMax)
                {
                    frameMsMax = frameMs;
                }

                // The warm-up's own shape: the first fifty completed frames against the steady state.
                if (frame <= 50)
                {
                    firstFiftyTotal += frameMs;
                    firstFiftyN++;
                }
            }
            else
            {
                frameOneMs = frameMs;
            }

            // The desktop window opens on the frame *after* the desktop was detected — the order
            // BootCommand accumulates in, so the two means are the same two means.
            if (desktopFrames > 0)
            {
                frameMsOnDesktop += frameMs;
                framesTimedOnDesktop++;
            }

            lastFrame = frame;

            if (desktopFrames < 0 && desktopExecutedFrames >= 0)
            {
                desktopFrames = desktopExecutedFrames;

                // The observer is the harness's desktop probe; once the desktop is found it has no
                // work left, and a real host would not carry a per-instruction callback at all.
                // `?observer=off` prices that rent: the desktop window is then measured without it.
                if (dropObserver)
                {
                    machine.Cpu.Emulator.Observer = null;
                }
            }

            if (desktopFrames > 0 && frame - desktopFrames >= SettleFrames)
            {
                break;
            }

            if (frame % 100 == 0)
            {
                Console.WriteLine($"BENCH: frame {frame} of {frames}, desktop {(desktopFrames < 0 ? "not yet" : desktopFrames.ToString(CultureInfo.InvariantCulture))}");
            }
        }

        double wallMs = JsNow() - wallStart;
        double meanFrameMs = framesTimed == 0 ? 0 : frameMsTotal / framesTimed;
        double meanDesktopMs = framesTimedOnDesktop == 0 ? 0 : frameMsOnDesktop / framesTimedOnDesktop;

        long allocatedTotal = AllocatedBytes() - allocatedAtStart;

        Measure("frames_asked", frames.ToString(CultureInfo.InvariantCulture), "frames", "n/a", "the loop's own bound");
        Measure("frames_run", lastFrame.ToString(CultureInfo.InvariantCulture), "frames", "n/a", "stopped 150 frames after the desktop");
        Measure("frames_to_desktop", desktopExecutedFrames < 0 ? "never" : desktopExecutedFrames.ToString(CultureInfo.InvariantCulture), "frames", "n/a", "instruction observer, [deskstart, +0x20000)");
        Measure("frame_n", framesTimed.ToString(CultureInfo.InvariantCulture), "frames", "n/a", "frame 1 excluded as warm-up");
        Measure("frame_mean_ms", meanFrameMs.ToString("F3", CultureInfo.InvariantCulture), "ms", framesTimed.ToString(CultureInfo.InvariantCulture), "per completed frame, after the warm-up");
        Measure("frame_mean_on_desktop_ms", meanDesktopMs.ToString("F3", CultureInfo.InvariantCulture), "ms", framesTimedOnDesktop.ToString(CultureInfo.InvariantCulture), "the 150-frame window after the desktop");
        Measure("frame_max_ms", frameMsMax.ToString("F3", CultureInfo.InvariantCulture), "ms", framesTimed.ToString(CultureInfo.InvariantCulture), "worst completed frame");
        Measure("frame_1_ms", frameOneMs.ToString("F3", CultureInfo.InvariantCulture), "ms", "1", "the warm-up frame the mean excludes");
        Measure("frame_mean_first_50_ms", firstFiftyN == 0 ? "n/a" : (firstFiftyTotal / firstFiftyN).ToString("F3", CultureInfo.InvariantCulture), "ms", firstFiftyN.ToString(CultureInfo.InvariantCulture), "frames 2-50, against the steady state");
        Measure("frame_wall_ms", wallMs.ToString("F3", CultureInfo.InvariantCulture), "ms", lastFrame.ToString(CultureInfo.InvariantCulture), "one JS clock reading around the whole loop");
        Measure("frame_ratio_to_20ms", meanFrameMs <= 0 ? "n/a" : (meanFrameMs / 20.0).ToString("F4", CultureInfo.InvariantCulture), "ratio", framesTimed.ToString(CultureInfo.InvariantCulture), "the frame mean as a fraction of 50 Hz");
        Measure("instructions", machine.Cpu.Emulator.Instructions.ToString(CultureInfo.InvariantCulture), "instructions", lastFrame.ToString(CultureInfo.InvariantCulture), "the CPU's own counter");
        Measure("instructions_to_desktop", instructionsAtDesktop.ToString(CultureInfo.InvariantCulture), "instructions", "n/a", "read when the observer first sees the desktop");
        Measure("bus_cycles", machine.Cpu.Emulator.BusCycles.ToString(CultureInfo.InvariantCulture), "cycles", lastFrame.ToString(CultureInfo.InvariantCulture), "the CPU's own counter");
        Measure("pops_per_frame", (machine.Engine.Pops / (double)Math.Max(lastFrame, 1)).ToString("F1", CultureInfo.InvariantCulture), "pops", lastFrame.ToString(CultureInfo.InvariantCulture), "queue pops over the frames run");
        Measure("pops_per_bus_cycle", machine.Cpu.Emulator.BusCycles == 0 ? "0" : (machine.Engine.Pops / (double)machine.Cpu.Emulator.BusCycles).ToString("F2", CultureInfo.InvariantCulture), "pops", "n/a", "against ADR 0006's ~4");
        Measure("alloc_mb_per_frame", framesTimed == 0 ? "n/a" : (allocatedTotal / 1048576.0 / framesTimed).ToString("F3", CultureInfo.InvariantCulture), "MB", framesTimed.ToString(CultureInfo.InvariantCulture), allocatedTotal < 0 ? "GC.GetTotalAllocatedBytes unsupported" : "process-wide");
        Measure("machine_time_ticks", machine.Engine.MachineTime.ToString(CultureInfo.InvariantCulture), "ticks", lastFrame.ToString(CultureInfo.InvariantCulture), $"{(machine.Engine.MachineTime / (double)Ticks.Frame):F1} frames of emulated time");
        Measure("observer", dropObserver ? "off after the desktop" : "on (the harness's probe, as BootCommand keeps it)", "mode", "n/a", "the per-instruction callback's rent in the desktop window");

#if DEBUG
        // One word per drain batch, written as the file the harness sha256s: `word.ToString("x16")`
        // and "\n", lowercase hex, UTF-8. Hashed incrementally, because materialising a 425 MB
        // StringBuilder in a 32-bit linear memory is not a measurement of the machine.
        string digest = Fold(machine.Engine.DigestWords, "run.digest");
        string stream = Fold(machine.Engine.StreamWords, "run.stream");
        Measure("digest_sha256", digest, "hex", machine.Engine.DigestWords.Count.ToString(CultureInfo.InvariantCulture), "one word per batch");
        Measure("stream_sha256", stream, "hex", machine.Engine.StreamWords.Count.ToString(CultureInfo.InvariantCulture), "the same batches without seq");
#else
        Console.WriteLine("BENCH: Release build — no digest (ADR 0008 §6)");
#endif

        Console.WriteLine($"BENCH: done — {framesTimed} frames timed");
    }

    /// <summary>sha256 of the words as `DigestArtifacts.WriteWords` writes them, without building the text.</summary>
    static string Fold(IReadOnlyList<ulong> words, string name)
    {
        const string hex = "0123456789abcdef";
        byte[] buffer = new byte[17 * 4096];
        int position = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (ulong word in words)
        {
            ulong value = word;
            for (int index = position + 15; index >= position; index--)
            {
                buffer[index] = (byte)hex[(int)(value & 0xF)];
                value >>= 4;
            }

            buffer[position + 16] = (byte)'\n';
            position += 17;
            if (position == buffer.Length)
            {
                hash.AppendData(buffer, 0, position);
                position = 0;
            }
        }

        if (position > 0)
        {
            hash.AppendData(buffer, 0, position);
        }

        Console.WriteLine($"BENCH: {name} folded, {words.Count} words");
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>The smallest step the clock reports: spin until the reading changes.</summary>
    static double ClockResolutionMs()
    {
        long first = Stopwatch.GetTimestamp();
        long now = first;
        int spin = 0;
        while (now == first && spin < 100_000_000)
        {
            now = Stopwatch.GetTimestamp();
            spin++;
        }

        return (now - first) * 1000.0 / Stopwatch.Frequency;
    }

    static long AllocatedBytes()
    {
        try
        {
            return GC.GetTotalAllocatedBytes(precise: false);
        }
        catch (PlatformNotSupportedException)
        {
            return -1;
        }
    }

    static void Measure(string name, string value, string unit, string n, string note)
        => Console.WriteLine($"MEASURE\t{name}\t{value}\t{unit}\t{n}\t{note}");
}
