// ============================================================================================
// probe-frame — #315's recorder: the machine's own frame and the page's copy of it, at the same
// frame number, through the same wire the page reads.
//
// **Why it exists.** #315's observation is that the canvas lost the menu bar and the icons after a
// burst of pointer motion while a page reload (a full frame) was coherent again. Two halves can be
// wrong and they are one measurement apart:
//
//   1. the page's incremental paint — `putImageData` per rect from `ScreenDiff.Rects` against the
//      last *committed* message; a diff computed against a frame the page never drew paints a patch
//      on a stale buffer;
//   2. the machine's own picture — a transient bad paint by the guest that a later full frame
//      corrects.
//
// This walks the host's own frame path — `MachineHost.Tick` → `FrameMailbox.TryTake` →
// `FrameWireEncoder` → the rectangles applied to a page-side buffer, exactly the six lines `ui/main.js`
// runs — and prints, per frame, the machine's committed picture and the page's model of it. The two
// must be byte-identical on every frame: a disagreement is the wire's, and a machine frame that has
// lost the menu bar while its model still agrees is the machine's.
//
// The colour counts are the ticket's own instrument (`#ffffff` / `#00ff00` / `#000000` on an EmuTOS
// desktop): they say what the picture holds without a browser and without an image file.
//
//   probe-frame [ROM] [FRAME-TO-SWITCH] [FRAMES-AFTER] [BURST]
// ============================================================================================

using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class FrameProbe
{
    internal static int Run(string[] args)
    {
        string rom = args.Length > 0 ? args[0] : "roms/emutos-1.4/etos256uk.img";
        int switchFrame = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 800;
        int after = args.Length > 2 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 40;
        bool burst = args.Length <= 3 || args[3] != "quiet";

        if (!File.Exists(rom))
        {
            Console.Error.WriteLine($"probe-frame: no ROM at {rom}");
            return 1;
        }

        using var host = new MachineHost();
        host.PowerOn(File.ReadAllBytes(rom), FrameMonitor.Colour);

        byte[] pixels = new byte[1024 * 758 * 4];   // the tube face's RGBA8 size: 1024 × 758 × 4 (#406)
        short[] block = new short[8_192 * 2];
        var encoder = new FrameWireEncoder();
        byte[] page = [];
        int pageLength = -1;
        long mismatched = 0;
        long frames = 0;

        string? before = null;

        for (int frame = 1; frame <= switchFrame + after; frame++)
        {
            if (burst && frame == switchFrame + 1)
            {
                // The page's own burst (#315): five moves of −500, −500 and one of +125, +135, posted
                // as the page posts them — relative counts through the IKBD's pointer queue.
                long now = host.Machine!.Engine.MachineTime;
                for (int move = 0; move < 5; move++)
                {
                    host.Machine.Controllers.Move(-500, -500, false, false, now);
                }

                host.Machine.Controllers.Move(125, 135, false, false, now);
                before = Report(frame, host, null, "— the burst is posted");
            }

            host.Tick();
            if (!host.Mailbox.TryTake(pixels, block, out FrameSurface surface))
            {
                continue;
            }

            frames++;
            FrameMessage? message = encoder.Begin(
                surface, pixels.AsSpan(0, surface.PixelBytes), default, full: !encoder.HasSent);
            if (message is null)
            {
                continue;
            }

            // The page's half: one `putImageData` per rect into its own buffer, in message order.
            if (pageLength != surface.PixelBytes)
            {
                page = new byte[surface.PixelBytes];
                pageLength = surface.PixelBytes;
            }

            Apply(page, message, surface.Columns);

            bool same = page.AsSpan(0, pageLength).SequenceEqual(pixels.AsSpan(0, surface.PixelBytes));
            if (!same)
            {
                mismatched++;
            }

            encoder.Commit(surface, pixels.AsSpan(0, surface.PixelBytes));

            bool quiet = frame < switchFrame - 3;
            if (!quiet || frame % 10 == 0)
            {
                Console.WriteLine(Report(frame, host, pixels, same ? "page = machine" : "PAGE ≠ MACHINE"));
            }
        }

        Console.WriteLine();
        Console.WriteLine($"frames through the wire: {frames:N0}, page ≠ machine on {mismatched:N0}");
        if (before is not null)
        {
            Console.WriteLine($"before the burst:    {before}");
        }

        return mismatched == 0 ? 0 : 1;
    }

    /// <summary>The six lines `ui/main.js` runs, in C#: one `putImageData` per rect, 1:1.</summary>
    static void Apply(byte[] page, FrameMessage message, int columns)
    {
        int at = 0;
        foreach (FrameRect rect in message.Rects)
        {
            for (int row = rect.Y; row < rect.Y + rect.H; row++)
            {
                int from = ((row * columns) + rect.X) * RgbaFormat.BytesPerPixel;
                int count = rect.W * RgbaFormat.BytesPerPixel;
                message.Payload.AsSpan(at, count).CopyTo(page.AsSpan(from, count));
                at += count;
            }
        }
    }

    /// <summary>One frame's picture, by colour: the ticket's instrument, plus the wire's own account.</summary>
    static string Report(int frame, MachineHost host, byte[]? rgba, string verdict)
    {
        FramePicture? picture = host.Snapshot?.Picture;
        if (picture is not { } committed)
        {
            return $"f {frame,5}: no picture — {verdict}";
        }

        var counts = new Dictionary<ushort, int>();
        foreach (ushort word in committed.Span)
        {
            counts[word] = counts.GetValueOrDefault(word) + 1;
        }

        string colours = string.Join(" ", counts
            .OrderByDescending(pair => pair.Value)
            .Take(5)
            .Select(pair => $"#{((pair.Key >> 8) & 0xF) * 17:X2}{((pair.Key >> 4) & 0xF) * 17:X2}{(pair.Key & 0xF) * 17:X2} {pair.Value,6:N0}"));

        string sha = rgba is null
            ? "—"
            : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgba.AsSpan(0, committed.Columns * committed.Rows * 4)))[..12];

        return $"f {frame,5}: {counts.Count,3} colour(s) | {colours} · {committed.Columns}×{committed.Rows} sha {sha} · {verdict}";
    }
}
