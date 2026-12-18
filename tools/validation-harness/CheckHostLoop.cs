// ============================================================================================
// check-host-loop — #231: the machine host and its run loop (`design/host-layer.md` §4).
//
// The Emulator's own type, driven tick by tick with no timer in it: the shell owns the clock, and this
// row is what the clock's owner can then trust. Six facts, each one a sentence of §4:
//
//   1. the machine's period is the pace — a colour tick is 641 024 ticks (20.032 ms, 49.9201 Hz), a
//      mono tick 448 896 (14.028 ms, 71.286 Hz), and N ticks advance the machine by exactly N of them;
//   2. a tick publishes one frame — N ticks offer N pictures to the mailbox, and the picture's own
//      frame number advances by one a tick;
//   3. pause produces nothing — the machine does not run and no picture is offered, while the
//      projections keep answering for the instant it stopped at;
//   4. a slow consumer drops pictures and never stalls the machine — the mailbox keeps the newest, the
//      replaced ones are counted, and the machine's time advanced once per tick, never twice;
//   5. the buffer a consumer takes survives the next publishes — the mailbox's rule, and the reason a
//      socket write may be in flight while the machine draws;
//   6. power off ends the loop, and power on restarts the machine's own frame count — lifecycle, not a
//      reset (`design/host-layer.md` §4's last bullet);
//   7. a dead machine publishes nothing — and a frame is the only thing that carries a block, which is the
//      machine's half of #274's sentence about the drives' sound after `power off`.
//
// The image is EmuTOS, because a machine with nothing in its ROM paints a border and calls it a frame:
// the rows below count pictures a real guest committed, which is what the page will see.
// ============================================================================================

using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class HostLoopChecks
{
    static int _failures;

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    /// <summary>The GSTMCU's vertical-sync period: 313 lines × 2 048 ticks (`Clocks.cs`).</summary>
    const long ColourFrameTicks = 313 * 2_048;

    /// <summary>The SM124's: 501 lines × 896 (`Video.MonoFrameTicks`).</summary>
    const long MonoFrameTicks = 448_896;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-host-loop: no image at {image}");
            return 1;
        }

        byte[] rom = File.ReadAllBytes(image);
        Console.WriteLine($"check-host-loop — #231: the run loop's period, its mailbox and its lifecycle (image {image})");
        Console.WriteLine();

        using var host = new MachineHost();
        TheColourPeriod(host, rom);
        ThePause(host);
        TheSlowConsumer(host);
        TheTakenFrameSurvives(host);
        TheMonoPeriod(host, rom);
        TheLifecycle(host, rom);
        TheDeadMachineIsSilent(host, rom);

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "host-loop PASS — one frame a tick at both periods, no snapshot when paused, the newest kept"
            : $"host-loop FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the machine's period is the pace ----------------------------------------------------

    static void TheColourPeriod(MachineHost host, byte[] rom)
    {
        Console.WriteLine("the colour period — one tick is 641 024 ticks of the 32 MHz oscillator, 20.032 ms");

        host.PowerOn(rom, FrameMonitor.Colour);
        Check(host.FrameTicks == ColourFrameTicks && Math.Abs(host.FramePeriodMs - 20.032) < 0.0005,
            "the colour tick is `Ticks.Frame` = 313 × 2 048 = 641 024 ticks = 20.032 ms",
            $"{host.FrameTicks} ticks, {host.FramePeriodMs:F4} ms");

        int published = 0;
        for (int frame = 1; frame <= 6; frame++)
        {
            if (host.Tick())
            {
                published++;
            }

            Check(host.TicksRun == frame * ColourFrameTicks,
                $"tick {frame} advanced the machine by exactly one frame period",
                $"deadline {host.TicksRun}, expected {frame * ColourFrameTicks}");
        }

        Check(published == 6,
            "6 ticks offered 6 pictures to the mailbox — one committed frame a tick",
            $"{published} published, {host.Mailbox.Published} counted by the mailbox, {host.FramesRun} frames asked");

        Check(host.Snapshot is { Picture: not null, Raster: FrameRaster.Colour },
            "the published picture is the colour raster's, and the snapshot names it",
            host.Snapshot?.Picture is { } picture
                ? $"{picture.Columns} × {picture.Rows}, frame {picture.Frames} @{picture.FirstTick}"
                : "no picture");

        Console.WriteLine();
    }

    // ---- 3. pause produces nothing --------------------------------------------------------------

    static void ThePause(MachineHost host)
    {
        Console.WriteLine("pause — the machine stops, nothing is published, and the projections still answer");

        long time = host.TicksRun;
        long published = host.Mailbox.Published;

        host.Pause();
        for (int frame = 0; frame < 3; frame++)
        {
            host.Tick();
        }

        Check(host.IsPaused && host.TicksRun == time && host.Mailbox.Published == published,
            "3 ticks under pause moved neither the machine nor the mailbox",
            $"the loop's deadline {host.TicksRun} (was {time}), the mailbox {host.Mailbox.Published} (was {published})");

        host.Resume();
        host.Tick();
        Check(host.TicksRun == time + ColourFrameTicks,
            "resume continues from the tick the machine stopped at — no time was fabricated",
            $"deadline {host.TicksRun}, expected {time + ColourFrameTicks}");

        Console.WriteLine();
    }

    // ---- 4. a slow consumer drops, and never stalls the machine ---------------------------------

    static void TheSlowConsumer(MachineHost host)
    {
        Console.WriteLine("the slow consumer — latest wins, the replaced ones are counted, the machine is not stalled");

        // Start from an empty slot: the pause section left one picture waiting, and this row counts
        // what a consumer that takes nothing replaces.
        var drain = new byte[4_194_304];
        short[] drainBlock = new short[8_192 * 2];
        host.Mailbox.TryTake(drain, drainBlock, out _);

        long replaced = host.Mailbox.Replaced;
        long published = host.Mailbox.Published;
        long time = host.TicksRun;

        FrameSurface? newest = null;
        for (int frame = 0; frame < 5; frame++)
        {
            host.Tick();
            if (host.Mailbox.HasUnread)
            {
                newest = host.Snapshot is { Picture: { } picture }
                    ? new FrameSurface(picture.Raster, picture.Columns, picture.Rows, picture.Frames, picture.FirstTick, 20.0)
                    : newest;
            }
        }

        Check(host.Mailbox.Published == published + 5,
            "5 ticks offered 5 pictures even though none was taken",
            $"{host.Mailbox.Published - published} published");

        Check(host.Mailbox.Replaced == replaced + 4,
            "4 of them replaced an unread one — the mailbox keeps one, and counts what it drops",
            $"{host.Mailbox.Replaced - replaced} replaced");

        Check(host.TicksRun == time + (5 * ColourFrameTicks),
            "the machine advanced once a tick while the consumer took nothing — a slow socket cannot stall it",
            $"the deadline moved {host.TicksRun - time} ticks, expected {5 * ColourFrameTicks}");

        var buffer = new byte[1024 * 758 * 4];   // the tube face's RGBA8 size: 1024 × 758 × 4 (#406)
        var block = new short[8_192 * 2];
        Check(host.Mailbox.TryTake(buffer, block, out FrameSurface surface)
              && newest is { } last
              && surface.Frame == last.Frame,
            "the frame taken is the newest one the machine published, not the oldest",
            $"{surface.Frame} taken, {newest?.Frame} was the newest");

        Check(!host.Mailbox.TryTake(buffer, block, out _),
            "the mailbox is empty once taken — one slot, not a queue",
            "a second take answered nothing");

        Console.WriteLine();
    }

    // ---- 5. the taken frame survives the next publishes -----------------------------------------

    static void TheTakenFrameSurvives(MachineHost host)
    {
        Console.WriteLine("the taken frame survives — the consumer's copy is its own");

        var mine = new byte[4_194_304];
        var block = new short[8_192 * 2];
        host.Tick();
        if (!host.Mailbox.TryTake(mine, block, out FrameSurface surface))
        {
            Check(false, "a frame to hold", "the mailbox had nothing after a tick");
            Console.WriteLine();
            return;
        }

        byte[] copy = mine.AsSpan(0, surface.PixelBytes).ToArray();
        for (int frame = 0; frame < 3; frame++)
        {
            host.Tick();
        }

        Check(mine.AsSpan(0, surface.PixelBytes).SequenceEqual(copy),
            "three publishes later the consumer's bytes are unchanged — the mailbox reuses its own buffers",
            $"{surface.PixelBytes} bytes compared");

        Console.WriteLine();
    }

    // ---- 2. the mono period ---------------------------------------------------------------------

    static void TheMonoPeriod(MachineHost host, byte[] rom)
    {
        Console.WriteLine("the mono period — one tick is 448 896 ticks, 14.028 ms, and the SM124's raster");

        host.PowerOn(rom, FrameMonitor.Mono);
        Check(host.FrameTicks == MonoFrameTicks && Math.Abs(host.FramePeriodMs - 14.028) < 0.0005,
            "the mono tick is `Video.MonoFrameTicks` = 501 × 896 = 448 896 ticks = 14.028 ms",
            $"{host.FrameTicks} ticks, {host.FramePeriodMs:F4} ms");

        // The guest is what chooses the raster (`$FF8260`), so the SM124's picture arrives only once
        // TOS has switched the Shifter to high res — a few dozen ticks into the boot. The loop's own
        // deadline is exact from the first tick; the picture is asserted where it appears.
        int published = 0, ticks = 0;
        FrameRaster raster = FrameRaster.Colour;
        long firstPictureAt = -1;
        for (int frame = 1; frame <= 120 && published == 0; frame++)
        {
            ticks = frame;
            if (host.Tick())
            {
                published++;
                raster = host.Snapshot!.Raster;
                firstPictureAt = frame;
            }
        }

        Check(host.TicksRun == ticks * MonoFrameTicks,
            $"the loop's deadline is {ticks} SM124 frame periods — 448 896 ticks each, never a rounded 14 ms",
            $"deadline {host.TicksRun}, expected {ticks * MonoFrameTicks}");

        Check(host.MachineTime <= host.TicksRun && host.MachineTime > host.TicksRun - MonoFrameTicks,
            "the machine's own instant is inside the last tick — the engine stops at its last event, never past the deadline",
            $"machine time {host.MachineTime} of deadline {host.TicksRun}");

        Check(published > 0 && raster == FrameRaster.Mono,
            "the SM124's machine commits the 736 × 501 raster, and the loop carries it",
            $"{published} picture(s) after {firstPictureAt} tick(s), raster {raster}, " +
            $"{host.Snapshot?.Picture?.Columns ?? 0} × {host.Snapshot?.Picture?.Rows ?? 0}");

        Console.WriteLine();
    }

    // ---- 6. the lifecycle ------------------------------------------------------------------------

    static void TheLifecycle(MachineHost host, byte[] rom)
    {
        Console.WriteLine("the lifecycle — power off ends the loop, power on starts a new machine at 0");

        host.PowerOff();
        long published = host.Mailbox.Published;
        for (int frame = 0; frame < 3; frame++)
        {
            host.Tick();
        }

        Check(!host.IsPoweredOn && host.TicksRun == 0 && host.Mailbox.Published == published,
            "3 ticks on a powered-off machine ran nothing and published nothing",
            $"the loop's deadline {host.TicksRun}, {host.Mailbox.Published - published} published");

        host.PowerOn(rom, FrameMonitor.Colour);
        Check(host.IsPoweredOn && host.TicksRun == 0 && host.FramesRun == 0,
            "power on starts the loop at the machine's own origin — the frame count restarts",
            $"the loop's deadline {host.TicksRun}, {host.FramesRun} frames run, {host.Mailbox.Published} published so far");

        host.Tick();
        Check(host.TicksRun == ColourFrameTicks,
            "the first tick after a power-on is one frame period again",
            $"{host.TicksRun} ticks");

        Console.WriteLine();
    }

    // ---- 7. a dead machine is silent ---------------------------------------------------------------

    static void TheDeadMachineIsSilent(MachineHost host, byte[] rom)
    {
        Console.WriteLine("the dead machine — #274: a powered-off machine offers no frame, and a frame is the only thing that carries a block");

        host.PowerOn(rom, FrameMonitor.Colour);

        var pixels = new byte[4_194_304];
        var block = new short[8_192 * 2];
        FrameSurface carried = default;
        bool withBlock = false;
        for (int frame = 0; frame < 400 && !withBlock; frame++)
        {
            host.Tick();
            if (host.Mailbox.TryTake(pixels, block, out carried))
            {
                withBlock = carried.BlockEntries > 0;
            }
        }

        Check(withBlock,
            "a running machine ships its block with the frame that names it — the drive's loop has a machine to ride on",
            $"frame {carried.Frame}, {carried.BlockEntries} block entries");

        long published = host.Mailbox.Published;
        host.PowerOff();
        for (int frame = 0; frame < 5; frame++)
        {
            host.Tick();
        }

        Check(host.Mailbox.Published == published && host.Snapshot is null,
            "power off mid-spin publishes nothing — `Tick` answers false before it stages a frame, and the snapshot is gone",
            $"{host.Mailbox.Published - published} frame(s) over 5 ticks, the snapshot {(host.Snapshot is null ? "null" : "still there")}");

        Check(!host.Mailbox.TryTake(pixels, block, out _),
            "and the slot is empty — so nothing crosses the wire that could carry a block from a machine that is off",
            $"nothing to take after 5 ticks on a machine whose power is {host.IsPoweredOn}");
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
