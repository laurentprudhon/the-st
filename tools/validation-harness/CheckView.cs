using System.Collections.Immutable;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using Emulator = TheST.Emulator.View.DriveView;
using MachineModel = TheST.Machine.Machine;
using Projection = TheST.Emulator.View.DriveViewProjection;
using Sample = TheST.Machine.Chips.DriveView;

namespace TheST.Harness;

/// <summary>
/// <c>check-view</c> — #126's witness: the drive view's projection reproduces
/// <c>design/disk-drive-model.md</c> §6, one printed assertion per row of its E5 list — and #161's: the
/// Emulator's frame snapshot, the screen and the block as one value, each stamped on its own grid
/// (<c>design/sound-path.md</c> §2.3, ADR 0018 §1) — and #186's: the bus's fetch timeline, four
/// lanes a group at <c>group − 48, − 32, − 16, 0</c> or on the group's own stamp, with the fold marked
/// on every drawn row.
///
/// <para>
/// <b>A renderer no check can see is a picture, not a model.</b> §6's acceptance list is five
/// sentences — the radius and the angle match the formulas at tracks 0/40/79/81, the sector under the
/// head matches the controller's byte position at the same tick, a seek moves the head and not the
/// data, a write shows the window and the splice, a <i>NoDisk</i> view shows no rotation — and each is
/// asserted here with the measured value printed beside it. The projection lives in
/// <c>TheST.Emulator</c> (ADR 0016 §2 names the drive view as an Emulator type), so this is also the
/// Emulator's first headless test: a console row like the machine's, per ADR 0016's "there is no test
/// framework".
/// </para>
///
/// <para>
/// <b>The geometry rows do not need a drive, and that is the point.</b> A <see cref="Sample"/> is
/// built from literals for the formula rows, so the row cannot pass by agreeing with the drive that
/// produced it; the seam, the seek and the write rows drive the real <see cref="DiskDrive"/> behind
/// #121's <see cref="Floppy"/>, because those three are about agreement at a tick and only a run of
/// the real pair can witness them.
/// </para>
///
/// <para>
/// <b>The formulas are recomputed here, not asked of the model.</b> <c>39.5 − 0.1875 × track</c>, one
/// pitch a step, 1.5 mm for side 1, <c>Start / Length × 360°</c> — written out in this file. The
/// projection calls the model's own <c>DriveProfile.RadiusMillimetres</c> and
/// <c>DiskLayout.CoveredBytes</c>, so a wrong formula there and a wrong expectation here would have to
/// agree exactly to pass; the second is a witness by construction.
/// </para>
/// </summary>
internal static class ViewChecks
{
    const int NominalBytes = DiskLayout.TrackBytes;   // 6 250
    const int LongBytes = 6_283;                      // a preserved STX track
    const long Revolution = DiskLayout.RevolutionTicks;

    // ---- #161's frame rows, and #173's one grid: written out here ------------------------------
    /// <summary>
    /// The machine frame — and now the raster's too: 313 lines × 2 048 = 641 024 ticks, the GSTMCU's
    /// vertical-sync period (20.032 ms, 49.92 Hz; `research/gstmcu-silicon-implementation.md` §5.3).
    /// Until #173 the block completed on ADR 0001's 640 000-tick idealisation and the picture on this;
    /// the owner's ruling of 2026-12-06 made this the machine's frame, so the two grids are one.
    /// </summary>
    const long MachineFrame = 313 * 2_048;

    /// <summary>
    /// Where a picture completes inside its frame: the last active line (39 + 200 − 1 = 238) and its
    /// twentieth group — `DE` opens 56 ticks into the line and a group is 64 ticks, so group 19 is at
    /// 238 × 2 048 + 56 + 19 × 64.
    /// </summary>
    const long PictureComplete = (262 * 2_048) + 224 + (19 * 64);

    /// <summary>Where the next picture starts repainting the buffer: line 39's first group.</summary>
    const long DisplayStart = (63 * 2_048) + 224;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-view — #126: the drive view's projection against §6's E5 rows");
        Console.WriteLine();

        Mirrors();
        Radius();
        Arcs();
        Angles();
        TheSeam();
        TheSeek();
        TheLatch();
        TheWrite();
        NoDisk();
        DiskWithoutImage();
        TheTab();
        Badges();
        Purity();
        TheFrame();
        TheFetchDates();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "view PASS" : $"view FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 0. The view's vocabulary is the model's, member for member.
    // =========================================================================================
    static void Mirrors()
    {
        Console.WriteLine("The mirrors — the view's enums name exactly the Machine's members, and no others");

        Names<TrackBlockKind, BlockKind>("block kind");
        Names<MediaFeatures, MediaFeature>("media feature");
        Names<TheST.Emulator.View.DriveActivity, TheST.Machine.Chips.DriveActivity>("drive activity");
        Names<FrameRaster, VideoRaster>("raster");
        Names<FrameMonitor, TheST.Machine.Monitor>("monitor");
        Names<TrackBlockFlags, BlockFlags>("block flags");

        Console.WriteLine();
    }

    /// <summary>
    /// The runtime form of the anti-drift guard: a member the model grows and the view does not name is
    /// this row, in red. The projection's switches throw on an unnamed value; this is what makes the
    /// omission visible before a renderer meets it.
    /// </summary>
    static void Names<TView, TModel>(string what)
        where TView : struct, Enum
        where TModel : struct, Enum
    {
        var view = Enum.GetNames<TView>();
        var model = Enum.GetNames<TModel>();
        bool same = view.Length == model.Length && view.All(name => model.Contains(name));
        Check(same,
            $"the {what} mirror names the same {model.Length} members",
            same ? string.Join(" ", view) : $"view: {string.Join(" ", view)} / model: {string.Join(" ", model)}");
    }

    // =========================================================================================
    // A. E5 row 1, half: the radius at tracks 0/40/79/81, both sides.
    // =========================================================================================
    static void Radius()
    {
        Console.WriteLine("The radius — 39.5 − 0.1875 × track mm, side 1 at 1.5 mm nearer the hub");

        var media = DiskMedia.Formatted();
        var expected = new (int Track, double Radius)[]
        {
            (0, 39.5000), (40, 32.0000), (79, 24.6875), (81, 24.3125)
        };

        foreach (var (track, radius) in expected)
        {
            var face = Projection.Of(Literal(track, 0, 0.0, TrackFor(media, track), media.Descriptor)).Face;
            Check(face.RadiusMillimetres == radius,
                $"track {track}, side 0: r = {radius:F4} mm",
                $"{face.RadiusMillimetres:F4} mm = 39.5 − 0.1875 × {track}");

            var side1 = Projection.Of(Literal(track, 1, 0.0, TrackFor(media, track, 1), media.Descriptor)).Face;
            Check(side1.RadiusMillimetres == radius - DriveProfile.SideOffsetMillimetres,
                $"track {track}, side 1: {radius - DriveProfile.SideOffsetMillimetres:F4} mm — 1.5 mm nearer the hub",
                $"{side1.RadiusMillimetres:F4} mm");
        }

        // And the projection is using the model's function, not a copy of it: one pitch a step, monotone.
        var atZero = Projection.Of(Literal(0, 0, 0.0, TrackFor(media, 0), media.Descriptor)).Face.RadiusMillimetres;
        var atOne = Projection.Of(Literal(1, 0, 0.0, TrackFor(media, 1), media.Descriptor)).Face.RadiusMillimetres;
        Check(atZero - atOne == DriveProfile.TrackPitchMillimetres,
            "one STEP moves the head one pitch, 0.1875 mm",
            $"{atZero:F4} − {atOne:F4} = {atZero - atOne:F4} mm");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. The arcs: the map's own Length, so a 6 283-byte track is compressed.
    // =========================================================================================
    static void Arcs()
    {
        Console.WriteLine("The arcs — block.Start / Length × 360°, the map's length and not 6 250");

        var media = DiskMedia.Formatted();
        var strip = Projection.Of(Literal(0, 0, 0.0, TrackFor(media, 0), media.Descriptor)).Strip!;
        double swept = strip.Blocks.Sum(arc => arc.SweepDegrees);
        Check(Math.Abs(swept - 360.0) < 1e-9,
            "the blocks tile the whole circle: their sweeps sum to 360°",
            $"{strip.Blocks.Length} arcs, {swept:F9}°");

        var idam = strip.Blocks.First(arc => arc.Kind == TrackBlockKind.Idam && arc.Sector == 3);
        double expected = 360.0 * idam.Start / NominalBytes;
        Check(idam.StartDegrees == expected,
            $"sector 3's IDAM starts at {idam.StartDegrees:F3}° — byte {idam.Start} of {NominalBytes}",
            $"{idam.Start} / {NominalBytes} × 360 = {expected:F3}°");

        Check(strip.Blocks.Count(arc => arc.Kind == TrackBlockKind.Data) == 9,
            "nine data fields, the map's — not a 9-sector constant in the renderer",
            $"{strip.Blocks.Count(arc => arc.Kind == TrackBlockKind.Data)} arcs of kind Data");

        // The same sector on a preserved 6 283-byte track sits at a smaller angle: the arcs are the
        // track's, and a 6 250-byte constant would put it 1.9° late.
        var longMedia = LongMedia();
        var longStrip = Projection.Of(Literal(0, 0, 0.0, longMedia.GetTrack(0, 0), longMedia.Descriptor)).Strip!;
        var longIdam = longStrip.Blocks.First(arc => arc.Kind == TrackBlockKind.Idam && arc.Sector == 3);
        Check(longIdam.StartDegrees < idam.StartDegrees
              && Math.Abs(longIdam.StartDegrees - 360.0 * longIdam.Start / LongBytes) < 1e-12,
            $"a 6 283-byte track's sector 3 IDAM is at {longIdam.StartDegrees:F3}° — compressed, same byte",
            $"byte {longIdam.Start}: {longIdam.StartDegrees:F3}° of {LongBytes} against {idam.StartDegrees:F3}° of {NominalBytes}");
        Check(Math.Abs(longStrip.Blocks.Sum(arc => arc.SweepDegrees) - 360.0) < 1e-9,
            "and its blocks still tile 360°",
            $"{longStrip.Blocks.Length} arcs");

        var nominalTail = strip.Blocks[^1];
        var longTail = longStrip.Blocks[^1];
        Check(longTail.Kind == TrackBlockKind.Gap && longTail.Length == nominalTail.Length + (LongBytes - NominalBytes),
            $"the tail gap follows the bytes: {nominalTail.Length} plus the 33 stretched $4E, not the map's constant",
            $"bytes {longTail.Start}..{longTail.Start + longTail.Length}, {longTail.SweepDegrees:F3}°");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. E5 row 1, other half: the angle, and the two clocks agreeing on one head.
    // =========================================================================================
    static void Angles()
    {
        Console.WriteLine("The angle — AngleTurns is 0 at index and runs counter-clockwise looking at side 0");

        var media = DiskMedia.Formatted();
        var map = TrackFor(media, 0);

        var atIndex = Projection.Of(Literal(0, 0, 0.0, map, media.Descriptor));
        Check(atIndex.Sample.RotationDegrees == 0 && atIndex.Strip!.HeadDegrees == 0,
            "at the index the disk has turned 0° and the head is at byte 0",
            $"{atIndex.Sample.RotationDegrees:F1}° / {atIndex.Strip!.HeadDegrees:F1}°");

        var quarter = Projection.Of(Literal(0, 0, 0.25, map, media.Descriptor));
        Check(quarter.Sample.RotationDegrees == 90.0,
            "a quarter of a revolution is 90°", $"{quarter.Sample.RotationDegrees:F1}°");

        var half = Projection.Of(Literal(0, 0, 0.5, map, media.Descriptor));
        Check(Math.Abs(half.Strip!.HeadByte - NominalBytes / 2) <= 1,
            $"half a revolution puts the head at byte {half.Strip!.HeadByte} of {NominalBytes}",
            $"{half.Strip!.HeadDegrees:F3}°");

        // The sample carries two clocks: the turn from ticks, the head from bytes. They are one head
        // when they agree to within the byte the head is on — the whole of #128/#129's seam, seen from
        // the renderer's side.
        double worstNominal = 0;
        foreach (var turns in new[] { 0.001, 0.137, 0.333, 0.751, 0.999 })
        {
            var view = Projection.Of(Literal(0, 0, turns, map, media.Descriptor));
            worstNominal = Math.Max(worstNominal, Math.Abs(view.Strip!.HeadDegrees - view.Sample.RotationDegrees));
        }

        double byteAngle = 360.0 / NominalBytes;
        Check(worstNominal <= byteAngle,
            $"on a 6 250-byte track the turn and the head agree to within one byte's angle ({byteAngle:F4}°)",
            $"worst {worstNominal:F6}° over 5 samples");

        var longMedia = LongMedia();
        double worstLong = 0;
        foreach (var turns in new[] { 0.001, 0.137, 0.333, 0.751, 0.999 })
        {
            var view = Projection.Of(Literal(0, 0, turns, longMedia.GetTrack(0, 0), longMedia.Descriptor));
            worstLong = Math.Max(worstLong, Math.Abs(view.Strip!.HeadDegrees - view.Sample.RotationDegrees));
        }

        double longByteAngle = 360.0 / LongBytes;
        Check(worstLong <= longByteAngle,
            $"and on a 6 283-byte track to within {longByteAngle:F4}° — one clock, both lengths",
            $"worst {worstLong:F6}°");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. E5 row 2: the sector under the head is the controller's byte position at the same tick.
    // =========================================================================================
    static void TheSeam()
    {
        Console.WriteLine("The seam — the strip's head and sector are the controller's, at the same tick");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var read = bench.ReadSector(3, at);
        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;

        int wrongPosition = -1;
        int wrongSector = -1;
        int wrongPositionSample = -1;
        int wrongArc = -1;
        for (int index = 0; index < DiskLayout.DataBytes; index += 17)
        {
            long instant = read.DataStart + index * Floppy.ByteTicks + 64;
            bench.Run(instant);
            bench.Read(Floppy.DataRegister);

            var view = Projection.Of(bench.Drive.View(instant));
            if (wrongPosition < 0 && view.Strip!.HeadByte != dataMark + 1 + index)
            {
                wrongPosition = view.Strip!.HeadByte;
                wrongPositionSample = index;
            }

            if (wrongSector < 0 && view.Strip!.SectorUnderHead != 3)
            {
                wrongSector = view.Strip!.SectorUnderHead;
            }

            // The drawn sector is the arc the head is on: the strip and the chip agree twice over.
            var under = view.Strip!.Blocks.FirstOrDefault(arc => arc.Start <= view.Strip.HeadByte
                && view.Strip.HeadByte < arc.Start + arc.Length);
            if (wrongArc < 0 && (under.Kind is not (TrackBlockKind.Data or TrackBlockKind.Crc) || under.Sector != 3))
            {
                wrongArc = under.Sector == 0 ? -1 : under.Sector;
            }
        }

        Check(wrongPosition < 0,
            "the strip's HeadByte is the controller's byte position at the same tick",
            wrongPosition < 0
                ? $"byte {dataMark + 1 + 512 - 1} at the last sample"
                : $"sample {wrongPositionSample}: the view says {wrongPosition}, the controller is at {dataMark + 1 + wrongPositionSample}");
        Check(wrongSector < 0,
            "the sector under the head is 3 for the whole read",
            wrongSector < 0 ? "31 samples" : $"sample says {wrongSector}");
        Check(wrongArc < 0,
            "and the arc under the head is sector 3's data field — the picture's sector is the chip's",
            wrongArc < 0 ? "Kind = Data, Sector = 3" : $"an arc of sector {wrongArc}");
        Check(Projection.Of(bench.Drive.View(read.DataStart + 64)).Strip!.Position == HeadPosition.InData,
            "the status says 'in data', not 'in gap'");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. E5 row 3: a seek moves the head and not the data.
    // =========================================================================================
    static void TheSeek()
    {
        Console.WriteLine("The seek — the head moves a pitch, the disk's data does not move at all");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var before = Projection.Of(bench.Drive.View(at));

        bench.Drive.Direction(at, false);
        bench.Drive.Step(at + 1_000);
        long settled = at + 1_000 + DiskDrive.SettleTicks;
        bench.Run(settled);
        var after = Projection.Of(bench.Drive.View(settled));

        Check(after.Sample.Track == 1 && before.Sample.Track == 0,
            "five step pulses-in-lockstep: the carriage is on track 1",
            $"{before.Sample.Track} → {after.Sample.Track}");
        Check(before.Face.RadiusMillimetres - after.Face.RadiusMillimetres == DriveProfile.TrackPitchMillimetres,
            "the head's radius moved exactly one pitch",
            $"{before.Face.RadiusMillimetres:F4} → {after.Face.RadiusMillimetres:F4} mm");
        Check(before.Strip!.Blocks.SequenceEqual(after.Strip!.Blocks),
            "the track's arcs are identical — a seek does not touch the media",
            $"{before.Strip!.Blocks.Length} arcs, byte for byte");
        Check(after.Sample.MediaVersion == before.Sample.MediaVersion,
            "and the media's version did not bump", $"Version = {after.Sample.MediaVersion}");
        Check(after.Sample.RotationDegrees > before.Sample.RotationDegrees,
            "the spindle kept turning through the seek",
            $"{before.Sample.RotationDegrees:F1}° → {after.Sample.RotationDegrees:F1}°");
        Check(after.Sample.Activity is TheST.Emulator.View.DriveActivity.Seek or TheST.Emulator.View.DriveActivity.Idle,
            "the status reports the carriage's own activity, never a read the drive cannot see",
            $"{after.Sample.Activity}");

        Console.WriteLine();
    }

    // =========================================================================================
    // E5 row 3b: the readout's latch (#319) — held until the next action or one revolution.
    // =========================================================================================
    static void TheLatch()
    {
        Console.WriteLine("The latch — the last action held for one revolution, or until the next action");

        var media = DiskMedia.Formatted();
        Sample Make(long tick, TheST.Machine.Chips.DriveActivity last, long lastTick, bool motorOn = true)
        {
            Sample literal = Literal(0, 0, 0.0, TrackFor(media, 0), media.Descriptor);
            return literal with
            {
                Snapshot = literal.Snapshot with
                {
                    Tick = tick, MotorOn = motorOn, LastActivity = last, LastActivityTick = lastTick
                }
            };
        }

        var fresh = Projection.Of(Make(100, TheST.Machine.Chips.DriveActivity.Seek, 0)).Sample;
        Check(fresh.LastActivity is TheST.Emulator.View.DriveActivity.Seek && fresh.LastActivityTick == 0
              && Projection.LatchedActivity(fresh) is TheST.Emulator.View.DriveActivity.Seek,
            "the sample carries the last action and its tick, and inside the window the latch names it",
            $"LastActivity {fresh.LastActivity} at {fresh.LastActivityTick}, tick {fresh.Tick}, latched {Projection.LatchedActivity(fresh)}");

        var held = Projection.Of(Make(Revolution - 1, TheST.Machine.Chips.DriveActivity.Seek, 0)).Sample;
        Check(Projection.LatchedActivity(held) is TheST.Emulator.View.DriveActivity.Seek,
            "at one tick before a revolution the action is still held",
            $"tick {held.Tick}, latched {Projection.LatchedActivity(held)}");

        var expired = Projection.Of(Make(Revolution, TheST.Machine.Chips.DriveActivity.Seek, 0)).Sample;
        Check(Projection.LatchedActivity(expired) is TheST.Emulator.View.DriveActivity.Idle,
            "at one revolution the window closes and the latch answers idle",
            $"tick {expired.Tick}, latched {Projection.LatchedActivity(expired)}");

        var next = Projection.Of(Make(Revolution + 100, TheST.Machine.Chips.DriveActivity.Write, Revolution + 50)).Sample;
        Check(Projection.LatchedActivity(next) is TheST.Emulator.View.DriveActivity.Write,
            "a later action replaces the old one and opens its own window",
            $"LastActivity {next.LastActivity} at {next.LastActivityTick}, tick {next.Tick}, latched {Projection.LatchedActivity(next)}");

        var stopped = Projection.Of(Make(100, TheST.Machine.Chips.DriveActivity.Seek, 0, motorOn: false)).Sample;
        Check(Projection.LatchedActivity(stopped) is TheST.Emulator.View.DriveActivity.Idle,
            "and a spindle that has stopped reads idle at once, whatever the latch held",
            $"MotorOn {stopped.MotorOn}, latched {Projection.LatchedActivity(stopped)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // F. E5 row 4: a write shows the window and the splice.
    // =========================================================================================
    static void TheWrite()
    {
        Console.WriteLine("The write — the gate's window on the strip, the two splices, the 534-byte span");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var window = bench.Drive.WindowOf(3, at);
        if (window is not { } write)
        {
            Check(false, "sector 3 has a write window on the track under the head");
            Console.WriteLine();
            return;
        }

        var opening = Projection.Of(bench.Drive.View(write.StartTick));
        Check(opening.Strip!.Window is { } openingWindow
              && openingWindow.Start == write.Start && openingWindow.End == write.End,
            $"the drawn window is the drive's own range, byte {write.Start}..{write.End}",
            $"{opening.Strip!.Window?.Start}..{opening.Strip!.Window?.End} of {NominalBytes}");
        Check(opening.Strip!.Window!.Value.StartTick == write.StartTick
              && opening.Strip!.Window!.Value.EndTick == write.EndTick,
            "and its instants are the gate's — derived from the sample's index, equal to the drive's",
            $"{opening.Strip!.Window!.Value.EndTick - opening.Strip!.Window!.Value.StartTick:N0} ticks");
        Check(opening.Strip!.Window!.Value.EndTick - opening.Strip!.Window!.Value.StartTick == 543_744,
            "the gate's clock is the part's: 543 744 ticks on any track", "16.992 ms");
        Check(opening.Strip!.Window!.Value.Splices == false,
            "before the write the window carries no splice — the flag is the media's, not a prediction");

        bool written = bench.Drive.WriteSector(write.StartTick, write, SectorPayload(0xA5));
        Check(written, "the write is accepted");

        // The gate writes in bulk at the command's end, so the only instant the view can show the
        // window is while the erase coil is still on and the head is inside it: 5 000 ticks before
        // the gate's end — 16 bytes back, still in the sector's CRC.
        long after = write.EndTick - 5_000;
        bench.Run(after);
        var view = Projection.Of(bench.Drive.View(after));
        var splices = view.Strip!.Blocks
            .Where(arc => arc.Kind == TrackBlockKind.Splice && arc.Flags.HasFlag(TrackBlockFlags.WriteSplice))
            .ToList();
        Check(splices.Count == 2
              && splices.Exists(arc => arc.Start == write.Start)
              && splices.Exists(arc => arc.Start == write.End - 1),
            "the strip carries both ends of the write as WriteSplice arcs",
            $"splice at {write.Start} and {write.End - 1}");
        Check(view.Strip!.Window is { Splices: true },
            "and the window now reports the splice it produced");
        Check(splices.All(arc => Math.Abs(arc.SweepDegrees - 360.0 / NominalBytes) < 1e-12),
            "a splice is one byte wide on the picture too",
            $"{360.0 / NominalBytes:F4}° each");

        // The erase band: a thin annulus at the track's edges, one pitch wide, active while the coil is.
        Check(view.Strip!.Erase is { Active: true } band
              && band.WidthMillimetres == DriveProfile.TrackPitchMillimetres,
            "the erase band is one track pitch wide and on while the coil is",
            $"{view.Strip!.Erase.WidthMillimetres:F4} mm at r = {view.Strip!.Erase.RadiusMillimetres:F4} mm");

        // The long track: the same 543 744 ticks cover 534 bytes, and the strip draws the gate's range.
        var longBench = new Bench(LongMedia());
        long longAt = longBench.SpinUp();
        if (longBench.Drive.WindowOf(3, longAt) is { } longWrite)
        {
            var longWindow = Projection.Of(longBench.Drive.View(longWrite.StartTick + 100_000)).Strip!.Window!.Value;
            Check(longWrite.End - longWrite.Start == 534,
                "on a 6 283-byte track the gate covers 534 bytes, and the strip draws those",
                $"{longWindow.Start}..{longWindow.End} = {longWindow.End - longWindow.Start} bytes");
            Check(Math.Abs(longWindow.SweepDegrees - 360.0 * 534 / LongBytes) < 1e-12,
                "the band's arc is the covered range over the track's own length",
                $"{longWindow.SweepDegrees:F3}° = 534 / {LongBytes} × 360");
            Check(longWindow.EndTick - longWindow.StartTick == 543_744,
                "and the span is still the part's 543 744 ticks",
                "the clock is the part's, the span is the head's (#129)");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // G. E5 row 5: a NoDisk view shows no rotation.
    // =========================================================================================
    static void NoDisk()
    {
        Console.WriteLine("NoDisk — no media: no rotation, no index, no arcs, no strip");

        var drive = new DiskDrive(DriveProfile.Standard);
        var view = Projection.Of(drive.View(1_000_000));

        Check(!view.Sample.Present && view.Sample.Rpm == 0 && view.Sample.RotationTurns == 0,
            "Present false, 0 rpm, 0 turns", $"Present = {view.Sample.Present}, Rpm = {view.Sample.Rpm}");
        Check(view.Sample.LastIndexTick < 0 && view.Sample.TrackLength == 0,
            "no index at all and no track length — the drive does not synthesise one",
            $"LastIndexTick = {view.Sample.LastIndexTick}, TrackLength = {view.Sample.TrackLength}");
        Check(!view.Face.Spins && view.Face.RotationDegrees == 0 && view.Face.Arcs.IsDefaultOrEmpty,
            "the face does not spin and carries no arcs",
            $"{view.Face.Arcs.Length} arcs, {view.Face.RotationDegrees:F1}°");
        Check(view.Strip is null, "and there is no strip to draw");

        Console.WriteLine();
    }

    // =========================================================================================
    // H. The other picture: DiskWithoutImage spins, has an index, and its tracks are blank.
    // =========================================================================================
    static void DiskWithoutImage()
    {
        Console.WriteLine("DiskWithoutImage — spins, has an index, and every track reads as unformatted");

        var bench = new Bench(new DiskMedia());
        long at = bench.SpinUp();
        long later = at + Revolution / 4;
        bench.Run(later);
        var view = Projection.Of(bench.Drive.View(later));

        Check(view.Sample.Present && view.Sample.Rpm > 0 && view.Sample.RotationDegrees > 0,
            "the cartridge spins and the index runs",
            $"{view.Sample.RotationDegrees:F1}° turned, {view.Sample.Rpm} rpm");
        Check(view.Strip is not null && view.Strip.Position == HeadPosition.Unformatted,
            "the strip says 'unformatted' rather than drawing an empty gap",
            $"{view.Strip?.Blocks.Length ?? -1} arcs");
        Check(view.Media.Blank && view.Face.Blank && view.Face.SectorCount == 0,
            "the media declares itself blank and the face carries no sectors");
        Check(view.Strip!.Window is null,
            "and there is no write window — the FDC's clock has no field to land in");

        Console.WriteLine();
    }

    // =========================================================================================
    // I. The tab: drawn from the descriptor, and the WG never asserts while it is closed.
    // =========================================================================================
    static void TheTab()
    {
        Console.WriteLine("The tab — open/closed from the media, and the gate never asserts behind it");

        var media = DiskMedia.Formatted();
        var bench = new Bench(media);
        long at = bench.SpinUp();
        media.SetWriteProtected(true);
        var view = Projection.Of(bench.Drive.View(at));

        Check(view.Sample.WriteProtected && view.Face is { } face && view.Strip!.WriteProtected,
            "the snapshot, the face and the strip all report the tab closed",
            $"WriteProtected = {view.Sample.WriteProtected}");
        Check(view.Media.WriteProtected,
            "and the media's descriptor carries it, so a window can draw the tab from either");

        var window = bench.Drive.WindowOf(3, at);
        if (window is { } write)
        {
            bool refused = !bench.Drive.WriteSector(write.StartTick, write, SectorPayload(0x5A));
            var after = Projection.Of(bench.Drive.View(write.EndTick));
            Check(refused && !after.Sample.WriteGate,
                "a protected disk refuses the write, and the view never shows a gate asserted");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // J. The badges: the two capability sets, and the flux-only remainder.
    // =========================================================================================
    static void Badges()
    {
        Console.WriteLine("The badges — what the machine reads, what each write scope creates, what is flux-only");

        var media = DiskMedia.Formatted();
        var badges = Projection.Of(Literal(0, 0, 0.0, TrackFor(media, 0), media.Descriptor)).Badges;
        Check(badges.Read.HasFlag(MediaFeatures.LongTrack) && badges.Read.HasFlag(MediaFeatures.FuzzyBits)
              && badges.Read.HasFlag(MediaFeatures.HalfTrack),
            "read: the ST's documented set carries the long track, the fuzzy bits and the half track",
            $"{badges.Read}");
        Check(!badges.Standard.HasFlag(MediaFeatures.FuzzyBits) && badges.Standard.HasFlag(MediaFeatures.DeletedDam),
            "write (standard): a sector write can create a deleted mark and no fuzzy bit",
            $"{badges.Standard}");
        Check(badges.Raw.HasFlag(MediaFeatures.LongSector) && badges.Raw.HasFlag(MediaFeatures.DuplicateIds)
              && !badges.Raw.HasFlag(MediaFeatures.FuzzyBits),
            "write (raw): a whole-track write creates duplicate IDs and a long sector, never a fuzzy bit",
            $"{badges.Raw}");
        Check(!badges.Raw.HasFlag(MediaFeatures.LongTrack) && !badges.Standard.HasFlag(MediaFeatures.LongTrack),
            "no write scope claims a long track — a Write Track normalises to 6 250 bytes (§5.2)",
            "the read set has it, the two write sets do not");
        Check(badges.FluxOnly.HasFlag(MediaFeatures.HalfTrack) && badges.FluxOnly.HasFlag(MediaFeatures.FuzzyBits)
              && badges.FluxOnly.HasFlag(MediaFeatures.NoFlux) && badges.FluxOnly.HasFlag(MediaFeatures.LongTrack),
            "flux-only: the features read but never written are named, not drawn as tracks",
            $"{badges.FluxOnly}");
        Check((badges.FluxOnly & (badges.Standard | badges.Raw)) == MediaFeatures.None,
            "and no flux-only feature is claimed by either write scope");

        Console.WriteLine();
    }

    // =========================================================================================
    // K. The renderer is a pure function: the same sample answers the same, at any time.
    // =========================================================================================
    static void Purity()
    {
        Console.WriteLine("Purity — no state, no clock, no drift: the same sample answers the same");

        var media = DiskMedia.Formatted();
        var sample = Literal(0, 0, 0.4, TrackFor(media, 0), media.Descriptor);

        var first = Projection.Of(sample);
        var second = Projection.Of(sample);
        Check(first.Sample == second.Sample
              && first.Face.RadiusMillimetres == second.Face.RadiusMillimetres
              && first.Face.RotationDegrees == second.Face.RotationDegrees
              && first.Strip!.HeadByte == second.Strip!.HeadByte
              && first.Strip.Blocks.SequenceEqual(second.Strip.Blocks),
            "the same sample twice is the same view — no hidden angle, no cached head",
            $"{first.Strip!.HeadByte} / {first.Sample.RotationDegrees:F3}° twice, {first.Strip.Blocks.Length} arcs each");

        // The drive moves on; the old sample keeps drawing the old instant. A renderer that kept its
        // own head would follow the drive here, and part company with the frame it was asked to draw.
        var bench = new Bench(media);
        long at = bench.SpinUp();
        var stale = bench.Drive.View(at);
        bench.Run(at + Revolution / 3);
        var staleAgain = Projection.Of(stale);
        var current = Projection.Of(bench.Drive.View(bench.Now));
        Check(staleAgain.Sample == Projection.Of(stale).Sample && staleAgain.Strip!.HeadByte == stale.Snapshot.BytePosition,
            "a stale sample still draws its own instant after the drive has moved on",
            $"{stale.Snapshot.BytePosition} of {NominalBytes} against the drive's {current.Sample.BytePosition}");
        Check(current.Strip!.HeadByte != staleAgain.Strip!.HeadByte,
            "and the fresh sample draws the fresh instant",
            $"{staleAgain.Strip!.HeadByte} → {current.Strip!.HeadByte}");

        Console.WriteLine();
    }

    // =========================================================================================
    // L. #161: the Emulator's frame snapshot — the picture and the block as one value.
    // =========================================================================================
    /// <summary>
    /// <b>The seam ADR 0018 §1 asks for</b>: the screen and the block published as one snapshot, so a
    /// host can play frame N's audio with frame N's video. These rows are the first check that reads
    /// <c>Video.FrameCompletions</c> at all, and they are the only place the two <i>frames</i> are held
    /// against each other: the block's is the machine's 640 000-tick frame, the picture's is the
    /// raster's — 313 lines of 2 048 ticks = 641 024, ADR 0001's keeper. Every number below is that
    /// arithmetic written out here, never the model's constant asked for its own answer.
    /// </summary>
    static void TheFrame()
    {
        Console.WriteLine("The frame — the picture and the block as one value, each stamped on its own grid");

        // A. Nothing is published before a frame has run: not a zero-length block, not a blank picture.
        var none = new FrameBench();
        Check(none.Snapshot is null,
            "before a frame has run there is no snapshot — null, never a zero-length block or a blank picture",
            $"picture first tick {none.Machine.Video.FrameFirstTick}, block first tick {none.Machine.Sound.BlockFirstTick}, " +
            $"block count {none.Machine.Sound.BlockCount}");

        // B. One frame is one value: the two sizes and both stamps, on the raster the Shifter drives.
        none.RunTo(MachineFrame);
        var first = none.Snapshot;

        Check(first is { Raster: FrameRaster.Colour, Columns: 1024, Rows: 758, Block.Count: 5_008, Block.Samples.Length: 10_016 }
              && first.Picture is { Columns: 1024, Rows: 758, Pixels.Length: 776_192 },
            "one frame is one value: 5 008 entries (10 016 words) and the colour tube's 1024 × 758 face (776 192 words), both stamped 0",
            first is null
                ? "no snapshot at frame 1"
                : $"{first.Block.Count} entries / {first.Block.Samples.Length} words, " +
                  $"{first.Raster} {first.Columns} × {first.Rows} with {first.Picture?.Pixels.Length ?? 0} words; " +
                  $"block tick {first.Block.FirstTick}, picture tick {first.Picture?.FirstTick}");

        // C. The block's stamp is the frame's first tick: 641 024, and (frames − 1) a frame.
        none.RunTo(2 * MachineFrame);
        var second = none.Snapshot!;

        Check(second.Block.FirstTick == MachineFrame && second.Block.FirstTick == (second.Block.Frames - 1) * MachineFrame,
            "the block's stamp is the frame's first tick — 641 024 at the second, 1 × 641 024",
            $"stamp {second.Block.FirstTick} = ({second.Block.Frames} − 1) × {MachineFrame}, " +
            $"{second.Block.Frames} block(s) completed");

        // D. #173's witness: the picture's stamp IS the block's. Until the owner's 2026-12-06 ruling the
        //    block completed on a 640 000-tick frame and the picture on the raster's 641 024, and the two
        //    drifted a frame every 626; now one constant carries both, and the stamps are equal.
        Check(second.Picture is { } pictureTwo
              && pictureTwo.FirstTick == second.Block.FirstTick
              && pictureTwo.Frames == second.Block.Frames,
            "the picture's stamp is the block's — one frame, 641 024 ticks: the two grids are one",
            $"picture {second.Picture?.FirstTick} / block {second.Block.FirstTick}; " +
            $"{second.Picture?.Frames} picture(s) / {second.Block.Frames} block(s)");

        // E. It is a copy of both halves. A palette write and a PSG level after the snapshot must leave
        //    that snapshot black and silent, while the next frame carries both — a value that handed out
        //    the machine's buffers would have followed them.
        var copy = new FrameBench();
        copy.RunTo(3 * MachineFrame);
        var held = copy.Snapshot!;

        copy.Palette(0, 0x0E00);
        copy.Sound(level: 15);
        copy.RunTo(4 * MachineFrame);
        var moved = copy.Snapshot!;

        bool black = held.Picture is { } heldPicture && heldPicture.Span.IndexOfAnyExcept((ushort)0) < 0;
        bool silent = held.Block.Span.IndexOfAnyExcept((short)0) < 0;
        bool recoloured = moved.Picture is { } movedPicture && movedPicture.Span.IndexOfAnyExcept((ushort)0) >= 0;
        short loudest = 0;

        foreach (short sample in moved.Block.Span)
        {
            loudest = Math.Max(loudest, sample);
        }

        Check(black && silent && recoloured && loudest > 0,
            "the snapshot is a copy of both halves: the palette and the level written after it leave it black and silent",
            $"held: {Differing(Pixels(held.Picture), Pixels(moved.Picture))} screen words and " +
            $"{Differing(held.Block.Span, moved.Block.Span)} samples differ from the frame that replaced it; " +
            $"the new picture is recoloured {recoloured}, the new block peaks at {loudest} " +
            $"(15 × 512 × 10^(−1/20) = {15 * 512 * Math.Pow(10.0, -1.0 / 20.0):N0})");

        // F. And one grid means the boundary is the raster's own frame end: at a host boundary the beam
        //    has finished the picture and has not repainted a row, so the raster in flight equals the
        //    completed picture. (Before #173 the boundary fell 248 ticks short of the picture's end on
        //    frame 149, and the live buffer already differed in 238 432 of 238 560 words.)
        // #408 re-base: the picture is the tube's committed face and FirstTick its field's origin. A
        // palette write mid-field leaves the committed picture alone until the next VSYNC commits it;
        // at the frame's end the next field seals (its origin is this frame's start) and the block
        // carries the same origin.
        var boundary = new FrameBench();
        boundary.RunTo(147 * MachineFrame + PictureComplete);
        var whole = boundary.Snapshot!;
        boundary.Palette(0, 0x0E00);
        boundary.RunTo(148 * MachineFrame - 1);
        var atBoundary = boundary.Snapshot!;
        int repainted = Differing(boundary.Machine.Video.ColourScreen, Pixels(atBoundary.Picture));

        Check(atBoundary.Picture is { } tornPicture && whole.Picture is { } wholePicture
              && tornPicture.FirstTick == wholePicture.FirstTick
              && tornPicture.Span.SequenceEqual(wholePicture.Span)
              && repainted == 0,
            "a mid-field palette write does not touch the committed picture — the face is what the last VSYNC sealed",
            $"picture {atBoundary.Picture?.FirstTick} = {whole.Picture?.FirstTick}; the committed face differs " +
            $"from it in {repainted} of {atBoundary.Picture?.Pixels.Length ?? 0} words");

        boundary.RunTo(148 * MachineFrame);
        var sealedNow = boundary.Snapshot!;
        Check(sealedNow.Picture is { } nextPicture && nextPicture.FirstTick == 147 * MachineFrame
              && nextPicture.Frames == 148 && nextPicture.FirstTick == sealedNow.Block.FirstTick,
            "the frame's end is the VSYNC — the field seals with the frame's start as its origin and the block carries it",
            $"picture {sealedNow.Picture?.FirstTick} (frames {sealedNow.Picture?.Frames}) = block {sealedNow.Block.FirstTick}; " +
            $"{sealedNow.Block.Frames} block(s)");

        // G. The old divergence points, re-measured on one grid: 148, 149, 775 and 1401 all agree, where
        //    the two grids used to trail one frame from the 149th and one more every 626.
        var grids = new FrameBench();
        grids.RunTo(148 * MachineFrame);
        var at148 = grids.Snapshot!;
        grids.RunTo(149 * MachineFrame);
        var at149 = grids.Snapshot!;
        grids.RunTo(775 * MachineFrame);
        var at775 = grids.Snapshot!;
        grids.RunTo(1401 * MachineFrame);
        var at1401 = grids.Snapshot!;

        Check(at148.Picture is { } picture148 && picture148.Frames == 148 && at148.Block.Frames == 148
              && at149.Picture is { } picture149 && picture149.Frames == 149 && at149.Block.Frames == 149
              && at775.Picture is { } picture775 && picture775.Frames == 775 && at775.Block.Frames == 775
              && at1401.Picture is { } picture1401 && picture1401.Frames == 1401 && at1401.Block.Frames == 1401
              && at148.Picture.FirstTick == at148.Block.FirstTick
              && at1401.Picture.FirstTick == at1401.Block.FirstTick,
            "the frames that used to trail agree — 148, 149, 775 and 1401 equal on both instruments",
            $"{at148.Block.Frames}/{at148.Picture?.Frames}, {at149.Block.Frames}/{at149.Picture?.Frames}, " +
            $"{at775.Block.Frames}/{at775.Picture?.Frames}, {at1401.Block.Frames}/{at1401.Picture?.Frames} " +
            $"blocks/pictures; stamps {at1401.Block.FirstTick} and {at1401.Picture?.FirstTick}");

        // H. The arithmetic the ruling rests on: one constant carries the raster's 313 lines, the block's
        //    5 008 entries and the machine's whole frame — 313 × 2 048 = 641 024 = 5 008 × 128, 20 032 µs.
        Check(MachineFrame == 313 * 2_048 && MachineFrame == 5_008 * 128 && MachineFrame == Ticks.Frame
              && MachineFrame * 1_000_000 / Ticks.Second == 20_032,
            "one constant, three faces — 313 × 2 048 = 5 008 × 128 = 641 024 ticks = the machine frame, 20 032 µs",
            $"{MachineFrame:N0} = 313 × 2 048 = 5 008 × 128 = `Ticks.Frame`; " +
            $"{MachineFrame * 1_000_000 / Ticks.Second} µs = 20.032 ms; 49.92 Hz");

        // I. The coherent pair is a matrix (#180), and the model says so rather than picking a side:
        //    a colour tube in low/medium res gets the 840 × 284 colour picture; the SM124 in high res
        //    gets its own 640 × 400 black-and-white picture; the two incoherent pairs get no picture
        //    and the block half unchanged. Each row is **its own machine**: the tube is the start-up
        //    input and the mode is `$FF8260`, both chosen before the chips launch, because a mode
        //    switch mid-line is a raster of another length in flight (see `check-video`'s mono rows
        //    for the writing side, and `design/video.md` §10.4 for the counter's reload).
        var colourLow = new FrameBench();
        colourLow.RunTo(MachineFrame);
        var low = colourLow.Snapshot!;

        var colourMedium = new FrameBench(mode: 1);
        colourMedium.RunTo(MachineFrame);
        var medium = colourMedium.Snapshot!;

        // #408: a 448 896-tick field's partial block publishes at the NEXT wrap (the origin's own
        // turn-over), so the benches that draw 501-line fields run past the second wrap.
        const long TwoMonoFields = (2 * 448_896) + 1_000;

        var colourHigh = new FrameBench(mode: 2);        // high res on a colour tube: no lock
        colourHigh.RunTo(TwoMonoFields);
        var colourTubeHigh = colourHigh.Snapshot!;

        var sm124 = new FrameBench(FrameMonitor.Mono, mode: 2);
        sm124.RunTo(TwoMonoFields);
        var mono = sm124.Snapshot!;

        var sm124Low = new FrameBench(FrameMonitor.Mono);  // a colour mode on the SM124
        sm124Low.RunTo(MachineFrame);
        var monoTubeLow = sm124Low.Snapshot!;

        Check(low is { Raster: FrameRaster.Colour, Columns: 1024, Rows: 758, Picture: not null }
              && medium is { Raster: FrameRaster.Colour, Columns: 1024, Rows: 758, Picture: not null }
              && low.Picture!.Pixels.Length == 776_192 && medium.Picture!.Pixels.Length == 776_192,
            "a colour tube in low or medium res: the tube's 1024 × 758 face with the colour picture",
            $"{low.Raster} {low.Columns} × {low.Rows} with {low.Picture?.Pixels.Length} words; " +
            $"{medium.Raster} {medium.Columns} × {medium.Rows} with {medium.Picture?.Pixels.Length}");

        // The block's count is the **raster's**, not the tube's (#184): the chip follows the mode
        // register the Shifter holds, so an incoherent pair carries the block of the raster the
        // machine is drawing — 3 507 entries on the SM124's 448 896-tick frame even where no picture
        // can lock, and 5 008 on the colour raster even where the SM124 has no mode to draw.
        // #408 re-base: the tube always commits its face at VSYNC; a field a real tube could not lock
        // is flagged OutOfRange rather than left without a picture (design §6.2). The block stays the
        // raster's own — 3 507 entries on the SM124's 448 896-tick array even on a colour tube.
        Check(colourTubeHigh is { Raster: FrameRaster.Colour, Columns: 1024, Rows: 758, Picture: not null, Block.Count: 3_507 }
              && colourTubeHigh.Picture!.OutOfRange,
            "a colour tube fed the high-res raster: its own 1024 × 758 face, flagged OutOfRange, and the block on that array — 15 kHz cannot lock to 28 µs",
            $"{colourTubeHigh.Raster} {colourTubeHigh.Columns} × {colourTubeHigh.Rows}, OutOfRange {colourTubeHigh.Picture?.OutOfRange}, " +
            $"{colourTubeHigh.Block.Count} entries (448 896 ÷ 128 — the counter's array, not the tube's)");

        Check(mono is { Raster: FrameRaster.Mono, Columns: 896, Rows: 555, Picture: not null }
              && mono.Picture is { Raster: FrameRaster.Mono, Columns: 896, Rows: 555, Pixels.Length: 497_280 }
              && mono.Picture.FirstTick == 448_896 && mono.Picture.Frames == 2 && !mono.Picture.OutOfRange
              && mono.Picture.Span.IndexOfAnyExcept(TheST.Machine.Chips.Video.MonoBlack) < 0,
            "the SM124 in high res: its 896 × 555 face, in lock, a black field with no data written",
            $"{mono.Picture?.Raster} {mono.Picture?.Columns} × {mono.Picture?.Rows}, " +
            $"{mono.Picture?.Pixels.Length} words stamped {mono.Picture?.FirstTick} of its raster's 448 896-tick frame, " +
            $"{mono.Picture?.Frames} picture(s)");

        Check(monoTubeLow is { Raster: FrameRaster.Mono, Columns: 896, Rows: 555, Picture: not null, Block.Count: 5_008 }
              && monoTubeLow.Picture!.OutOfRange,
            "the SM124 fed a colour mode: its 896 × 555 face, flagged OutOfRange (a colour field cannot lock to 28 µs), block on the array",
            $"{monoTubeLow.Raster} {monoTubeLow.Columns} × {monoTubeLow.Rows}, OutOfRange {monoTubeLow.Picture?.OutOfRange}, " +
            $"{monoTubeLow.Block.Count} entries");

        // #184's acceptance: the block commits on the picture's raster, so on the SM124 the two stamps
        // are one frame — the property that was false by construction while the block ran on the
        // machine's 641 024-tick frame and the picture on the tube's 448 896.
        Check(mono.NamesSameFrame,
            "the SM124's block and picture name the same frame — the stamps are one on the 448 896-tick raster",
            $"picture {mono.Picture?.FirstTick} / block {mono.Block.FirstTick}, NamesSameFrame {mono.NamesSameFrame}; " +
            $"{mono.Block.Count} entries, {mono.Block.Frames} block(s) and {mono.Picture?.Frames} picture(s) completed");

        // #184's other half, and the boot's own shape: the SM124 is plugged in, the machine powers up
        // in the colour mode, and TOS writes `$FF8260 = 2` at the first VBL — so the raster re-times
        // under a block that is already filling. The block must end up on the counter's origin, not on
        // a grid it predicted, or the two stamps never agree again (trap 5).
        var switching = new FrameBench(FrameMonitor.Mono);
        switching.RunTo(845_824);                       // a colour line's own boundary, in the second frame
        switching.Machine.Video.RegisterShifter(Video.ModeRegister, 2, true);
        switching.Machine.SystemControlUnit.TimingLatchWrite(2);   // a bus store to $FF8260 reaches both latches (§3)
        switching.RunTo(845_824 + (3 * 448_896) + 1000);

        var switched = switching.Snapshot!;

        Check(switched.NamesSameFrame && switched.Block.Count == 3_507,
            "a mid-run `$FF8260` re-anchors the block on the counter's origin — three mono frames later the stamps are one",
            $"picture {switched.Picture?.FirstTick} / block {switched.Block.FirstTick}, " +
            $"NamesSameFrame {switched.NamesSameFrame}, {switched.Block.Count} entries, " +
            $"{switched.Block.Frames} block(s) and {switched.Picture?.Frames} picture(s) completed");

        Console.WriteLine();
    }

    // =========================================================================================
    // M. #186: the four fetch dates — drawn in the view, never in the machine.
    // =========================================================================================
    /// <summary>
    /// <b>Fold A, drawn and marked.</b> <c>SystemControlUnit.DeliverGroup</c> reads four words and
    /// appends four <c>MD</c> records at one stamp, then the group record; the owner's ruling of
    /// 2026-12-06 keeps that in the machine, because a wire's log cannot be back-dated — the CPU
    /// appends its own <c>MD</c> records inside the same 48 ticks. What a reader of the bus may be
    /// shown is the four fetch instants the buffer's own arithmetic gives, <c>group − 48, − 32, − 16,
    /// 0</c>, with the fold marked. These rows are that permission's witness: the default shape, the
    /// four instants, the words in fetch order, the flag in both shapes, the sequence rule #178
    /// measured, and the 21st group a prefetching line delivers.
    /// </summary>
    static void TheFetchDates()
    {
        Console.WriteLine("The fetch dates — four words a group, drawn at group − 48, − 32, − 16, 0, and marked as drawn");

        // A. Before the machine has delivered a group there is no timeline — not an empty one.
        var fresh = new FrameBench();
        var none = fresh.Fetch(0, DisplayStart * 2);

        Check(none is null,
            "before the machine's first group there is no timeline — null, never an empty span pretending to be blanking",
            $"groups delivered {fresh.Machine.Engine.Log(Wires.Group).Count}, timeline " +
            $"{(none is null ? "null" : "present")}");

        // B. The first active line, with a known picture in RAM: six groups fetched from the base,
        //    four words a group, in fetch order. The pattern is eight bytes a group — so a lane read
        //    from the wrong record, or the four read out of order, lands somebody else's number.
        const uint PatternBase = 0x020000;
        var known = new FrameBench(videoBase: PatternBase);
        Pattern(known.Machine, PatternBase, groups: 21);
        known.RunTo(DisplayStart + (5 * 64) + 8);

        FetchTimeline recorded = known.Fetch(DisplayStart, known.Now)!;
        bool instants = true;
        bool words = true;

        foreach (FetchGroup group in recorded.Groups)
        {
            instants &= group.Instant == DisplayStart + (group.Index * 64);

            foreach (FetchLane lane in group.Lanes)
            {
                words &= lane.Word == (ushort)(0x1100 + (group.Index * 4) + lane.Index);
            }
        }

        Check(recorded.Groups.Length == 6
              && recorded.Groups.All(group => group.Lanes.Length == 4)
              && instants && words,
            "six groups of the first active line: four lanes each, at 64-tick steps, the four words in fetch order",
            $"{recorded.Groups.Length} groups from {DisplayStart} at 64·k, " +
            $"{recorded.Lanes.Count()} lanes, words 0x1100 + 4·index + lane (the pattern at $020000)");

        // C. The default is as recorded: four rows on the group's one instant, none of them computed.
        bool stacked = recorded.Stamps == FetchStamps.Recorded;

        foreach (FetchGroup group in recorded.Groups)
        {
            stacked &= group.Lanes.All(lane => lane.Instant == group.Instant && !lane.Computed);
        }

        Check(stacked,
            "as recorded is the default: four rows on the group's one instant, none of them computed",
            $"{recorded.Lanes.Count()} lanes on {recorded.Groups.Length} instants, " +
            $"{recorded.Lanes.Count(lane => lane.Computed)} computed — the machine's fact, not a drawing");

        // D. The toggle: the four fetch instants are the buffer's arithmetic, 16 ticks a bus cycle.
        FetchTimeline fetched = known.Fetch(DisplayStart, known.Now, FetchStamps.Fetched)!;
        bool spread = fetched.Groups.Length == recorded.Groups.Length;

        foreach (FetchGroup group in fetched.Groups)
        {
            spread &= group.Lanes.Select(lane => lane.Instant)
                .SequenceEqual(new[] { group.Instant - 48, group.Instant - 32, group.Instant - 16, group.Instant });
        }

        Check(spread,
            "as fetched draws the buffer's arithmetic: group − 48, − 32, − 16, and the last on the group's own instant",
            fetched.Groups.Length == 0
                ? "no group in the span"
                : $"{fetched.Groups[0].Instant} → {string.Join(", ", fetched.Groups[0].Lanes.Select(lane => lane.Instant))} " +
                  $"(four bus cycles of {SystemControlUnit.CycleTicks} ticks)");

        // E. The fold is marked in both shapes: every drawn row carries the group's own instant as the
        //    machine's stamp, so a reader is never told a machine fact that is false.
        bool marked = recorded.FoldMarked && fetched.FoldMarked;

        foreach (FetchGroup group in fetched.Groups)
        {
            marked &= group.Lanes.All(lane => lane.RecordedInstant == group.Instant && lane.Computed == (lane.Index < 3));
        }

        Check(marked,
            "the fold is marked, not hidden: all four drawn rows say the machine stamped them at the group's instant",
            $"{fetched.Groups.Length} groups fold-marked in both shapes; lanes 0–2 draw −48/−32/−16 and carry " +
            $"{fetched.Groups.FirstOrDefault()?.Instant} as their recorded instant");

        // F. And the toggle moves the stamps and nothing else: same groups, same words, same order.
        Check(recorded.Groups.Select(group => group.Instant).SequenceEqual(fetched.Groups.Select(group => group.Instant))
              && recorded.Lanes.Select(lane => lane.Word).SequenceEqual(fetched.Lanes.Select(lane => lane.Word)),
            "the toggle changes the stamps and nothing else — the same groups, the same words in the same order",
            $"{recorded.Lanes.Count()} lanes, {recorded.Lanes.Zip(fetched.Lanes).Count(pair => pair.First.Instant != pair.Second.Instant)} " +
            $"instants moved, {recorded.Lanes.Zip(fetched.Lanes).Count(pair => pair.First.Word != pair.Second.Word)} words changed");

        // G. #178's rule, as a literal: two other drivers' records at the group's own instant — a CPU
        //    read before the fetch's four and an acknowledge after — are not the fetch's. A view that
        //    took "the records at the instant" draws $DEAD; the group's sequence draws $1200–$1203.
        var payload = new ValueLog(Wires.Md);
        var groupLog = new ValueLog(Wires.Group);
        long seq = 0;

        payload.Append(new Record(1_000, seq++, Wires.Md, Driver: 1, Mask: 0xFFFF, Value: 0xDEAD));
        for (int word = 0; word < 4; word++)
        {
            payload.Append(new Record(1_000, seq++, Wires.Md, Driver: 2, Mask: 0xFFFF, Value: (ushort)(0x1200 + word)));
        }

        groupLog.Append(new Record(1_000, seq++, Wires.Group, Driver: 2, Mask: 0xFFFF, Value: (ushort)(7 | (100 << 8))));
        payload.Append(new Record(1_000, seq, Wires.Md, Driver: 1, Mask: 0xFFFF, Value: 0xBEEF));

        FetchTimeline? literal = FetchTimelineProjection.Of(payload, groupLog, 0, 2_000);

        Check(literal is { Groups.Length: 1 }
              && literal.Groups[0].Lanes.Select(lane => lane.Word)
                  .SequenceEqual(new ushort[] { 0x1200, 0x1201, 0x1202, 0x1203 }),
            "the four words are the group's sequence, not its instant: two other records at the same stamp are not drawn",
            literal is null
                ? "no timeline"
                : $"drawn {string.Join(", ", literal.Groups[0].Lanes.Select(lane => $"0x{lane.Word:X4}"))} " +
                  $"against 0xDEAD before the group and 0xBEEF after it; group index {literal.Groups[0].Index}");

        // H. The 21st group: `$FF8265 ≠ 0` buys one more delivery a line, at the instant the window
        //    closes — 56 + 20 × 64 ticks into the line. A view that assumed twenty would read the next
        //    line's first group as this one's last. The arithmetic is the same −48…0.
        var prefetch = new FrameBench(prefetch: true, videoBase: PatternBase);
        Pattern(prefetch.Machine, PatternBase, groups: 21);
        prefetch.RunTo(DisplayStart + (20 * 64) + 8);

        FetchTimeline line = prefetch.Fetch(DisplayStart, prefetch.Now)!;
        FetchTimeline lineFetched = prefetch.Fetch(DisplayStart, prefetch.Now, FetchStamps.Fetched)!;
        FetchGroup? extra = line.Groups.Length > 0 ? line.Groups[^1] : null;

        Check(line.Groups.Length == 21
              && extra is { Index: 20 }
              && extra.Instant == DisplayStart + (20 * 64)
              && lineFetched.Groups.Length > 0
              && lineFetched.Groups[^1].Lanes.Select(lane => lane.Instant)
                  .SequenceEqual(new[] { extra.Instant - 48, extra.Instant - 32, extra.Instant - 16, extra.Instant })
              && lineFetched.Groups[^1].Lanes.Select(lane => lane.Word)
                  .SequenceEqual(new ushort[] { 0x1150, 0x1151, 0x1152, 0x1153 }),
            "a prefetching line's 21st group — one delivery at the window's close, its four lanes at the same −48…0",
            extra is null
                ? $"{line.Groups.Length} groups in the span"
                : $"{line.Groups.Length} groups, the last index {extra.Index} at {extra.Instant} " +
                  $"(the line's start + 224 + 20 × 64); its words 0x1150–0x1153, {extra.Instant - 48}…{extra.Instant}");

        Console.WriteLine();
    }

    /// <summary>
    /// A known picture in the machine's RAM at the video base: eight bytes a group, four distinct
    /// words, so a lane drawn from the wrong record or the wrong stride lands somebody else's number.
    /// </summary>
    static void Pattern(MachineModel machine, uint at, int groups)
    {
        Span<byte> ram = machine.Ram.MachineBytes;

        for (int group = 0; group < groups; group++)
        {
            for (int word = 0; word < 4; word++)
            {
                ushort value = (ushort)(0x1100 + (group * 4) + word);
                int cell = (int)at + (group * 8) + (word * 2);
                ram[cell] = (byte)(value >> 8);
                ram[cell + 1] = (byte)value;
            }
        }
    }

    /// <summary>
    /// The machine the frame rows need: the System Control Unit, Video and Sound launched and no CPU —
    /// the two committed halves and their grids, nothing else. The writes go straight to the chips'
    /// register accessors (the drive view's rows drive the bus because their claim is about the
    /// decode; these rows' claim is about the value, and a bus write would only add a boot's worth of
    /// traffic to it). **The tube is the constructor's**, because #180's matrix needs both machines
    /// from the same bench: it is the start-up input the host owns, and no write reaches it.
    /// </summary>
    sealed class FrameBench
    {
        readonly FrameMonitor _monitor;

        public FrameBench(FrameMonitor monitor = FrameMonitor.Colour, int mode = 0, bool prefetch = false, uint? videoBase = null)
        {
            _monitor = monitor;
            Machine = new MachineModel(monitor == FrameMonitor.Mono
                ? TheST.Machine.Monitor.Mono
                : TheST.Machine.Monitor.Colour);

            // `$FF8260` before the chips arm: the raster is chosen by the mode, and a mode written
            // after the counter has armed leaves a line of the old length in flight.
            Machine.Video.RegisterShifter(Video.ModeRegister, (ushort)mode, true);

            // #408 re-base: the Shifter's plane latch and the GSTMCU's timing latch are different
            // chips' state (§3): the bench models a software $FF8260 store through the bus by telling
            // both — and selects the 50 Hz sync the frame arithmetic asserts.
            if (mode != 0)
            {
                Machine.SystemControlUnit.TimingLatchWrite((byte)mode);
            }

            Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);

            if (prefetch)
            {
                // `$FF8265`'s low nibble buys one extra group a line (video.md §6): a video register
                // whose *count* is the System Control Unit's, written before the counter arms so the
                // whole run delivers 21.
                Machine.Video.RegisterShifter(0x25, 1, true);
            }

            if (videoBase is { } baseAddress)
            {
                // The three base latches, through the part's own byte stores — what a `move.b` to
                // `$FF8201`/`$FF8203`/`$FF820D` reaches, one byte each: a word cycle cannot name an odd address
                // (A0 never reaches the bus), so the bench writes the latches the way the decode does.
                Machine.SystemControlUnit.WriteRegister(0xFF8201, (byte)(baseAddress >> 16));
                Machine.SystemControlUnit.WriteRegister(0xFF8203, (byte)((baseAddress >> 8) & 0xFF));
                Machine.SystemControlUnit.WriteRegister(0xFF820D, (byte)(baseAddress & 0xFE));
            }

            Machine.SystemControlUnit.Launch();
            Machine.Video.Launch();
            Machine.Sound.Launch();
        }

        public MachineModel Machine { get; }

        public FrameSnapshot? Snapshot => FrameSnapshotProjection.Of(Machine.Video, Machine.Sound, Machine.Tube);

        /// <summary>
        /// The bus's fetch timeline over a span of group instants — #186's projection, on a running
        /// machine: the four words a group, drawn as recorded or as fetched, with the fold marked.
        /// </summary>
        public FetchTimeline? Fetch(long from, long to, FetchStamps stamps = FetchStamps.Recorded) =>
            FetchTimelineProjection.Of(Machine.Engine, from, to, stamps);

        public long Now => Machine.Engine.MachineTime;

        public void RunTo(long instant) => Machine.Engine.Run(instant);

        /// <summary>One palette latch — the border colour the rows painted after it carry.</summary>
        public void Palette(int index, ushort value) => Machine.Video.RegisterPalette(Now, index, value, true);

        /// <summary>
        /// Makes the chip sound: the LMC's selector, volume and two faders through the Microwire link,
        /// then `R7`'s mixer all set (no source toggles, so every channel holds its level) and `R8`'s
        /// DC level. The block that follows is one level's worth of the mix, ±512 Q16 at −1.0 dB.
        /// </summary>
        public void Sound(int level)
        {
            Machine.Sound.Page(0x24, 0x0FFE, true, Now + 10);          // the mask: an idle link

            (int Function, int Value)[] frames = [(0, 1), (3, 40), (4, 20), (5, 20)];
            long at = Now + 100;

            foreach ((int function, int value) in frames)
            {
                // the command in bits 11..1, the stop bit in bit 0 (`dmasound.c:157`, #291)
                Machine.Sound.Page(0x22, (ushort)((((2 << 9) | (function << 6) | value) << 1) | 1), true, at);
                at += 700;                                              // the transfer is 512 ticks: no overlap
            }

            Machine.Sound.Register(0, 0x07, true, at);                  // the PSG's select
            Machine.Sound.Register(2, 0x3F, true, at + 1);              // `R7`: the mixer, all sources off
            Machine.Sound.Register(0, 0x08, true, at + 100);
            Machine.Sound.Register(2, (ushort)level, true, at + 101);   // `R8`: channel A's level
        }
    }

    /// <summary>The picture's words, or none where the raster has no picture — the rows never dereference.</summary>
    static ReadOnlySpan<ushort> Pixels(FramePicture? picture) => picture is { } present ? present.Span : default;

    /// <summary>How many words two spans disagree on — the copy and tear rows' one measurement.</summary>
    static int Differing(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right)
    {
        int differing = 0;

        for (int index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            if (left[index] != right[index])
            {
                differing++;
            }
        }

        return differing;
    }

    static int Differing(ReadOnlySpan<short> left, ReadOnlySpan<short> right)
    {
        int differing = 0;

        for (int index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            if (left[index] != right[index])
            {
                differing++;
            }
        }

        return differing;
    }

    // =========================================================================================
    // The literals and the bench.
    // =========================================================================================

    /// <summary>
    /// A sample built from literals, with the drive's own arithmetic for the two derived fields: the
    /// tick follows the turn and the byte position follows the tick, exactly as
    /// <c>DiskDrive.Snapshot</c> computes them, so a literal sample is a legal sample.
    /// </summary>
    static Sample Literal(int track, int side, double turns, TrackMap? map, MediaDescriptor media)
    {
        long tick = (long)(turns * Revolution);
        int length = map?.Length ?? media.Length;
        int position = length <= 0 ? 0 : (int)(tick * length / Revolution);
        return new Sample(
            new DriveSnapshot(
                Tick: tick,
                Present: true,
                WriteProtected: media.WriteProtected,
                MotorOn: true,
                Ready: true,
                Track: track,
                Side: side,
                HeadLoaded: true,
                AngleTurns: turns,
                Rpm: 300,
                WriteGate: false,
                EraseGate: false,
                Activity: TheST.Machine.Chips.DriveActivity.Idle,
                BytePosition: position,
                TrackLength: length,
                SectorUnderHead: map?.SectorUnderHead(position) ?? 0,
                LastIndexTick: 0,
                LastStepTick: 0,
                MediaVersion: media.Version),
            map,
            media);
    }

    static TrackMap? TrackFor(DiskMedia media, int track, int side = 0) => media.GetTrack(track, side);

    static DiskMedia LongMedia()
    {
        var bytes = new byte[LongBytes];
        DiskLayout.StandardTrack(0, 0).CopyTo(bytes, 0);
        Array.Fill(bytes, DiskLayout.Gap, NominalBytes, LongBytes - NominalBytes);

        var media = new DiskMedia(length: LongBytes);
        media.SetTrack(new TrackMap(0, 0, LongBytes, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), media.Version));
        return media;
    }

    /// <summary>
    /// The gate's whole content, not 512 bytes of fill: 12 × $00, the A1 A1 A1 run, the FB mark, the
    /// 512 payload bytes and the CRC the part computes — the window <c>DiskMedia.Replace</c> expects,
    /// and the one <c>check-drive</c> writes. A bare 512 bytes would overwrite sector 3's data mark and
    /// the track would no longer carry a sector to draw.
    /// </summary>
    static byte[] SectorPayload(byte value)
    {
        var payload = new byte[DiskLayout.WindowBytes];
        Array.Fill(payload, DiskLayout.Gap);
        Array.Fill(payload, DiskLayout.Zero, 0, 12);
        payload[12] = DiskLayout.Sync;
        payload[13] = DiskLayout.Sync;
        payload[14] = DiskLayout.Sync;
        payload[15] = DiskLayout.DataMark;
        Array.Fill(payload, value, 16, DiskLayout.DataBytes);
        ushort crc = DiskLayout.Crc16(payload.AsSpan(12, 4 + DiskLayout.DataBytes));
        payload[16 + DiskLayout.DataBytes] = (byte)(crc >> 8);
        payload[17 + DiskLayout.DataBytes] = (byte)crc;
        return payload;
    }

    /// <summary>The bench the disk checks share: the real drive, #121's controller, the engine's grid.</summary>
    sealed class Bench
    {
        long _cursor;

        public Bench(DiskMedia media)
        {
            Media = media;
            Drive = new DiskDrive(DriveProfile.Standard, media);
            Fdc = new Floppy(Engine, TheST.Machine.Machine.DiskId, Drive);
            Engine.Add(Fdc);
            Fdc.Launch();
        }

        public Engine Engine { get; } = new();

        public DiskMedia Media { get; }

        public DiskDrive Drive { get; }

        public Floppy Fdc { get; }

        public long Now => Math.Max(Engine.MachineTime, _cursor);

        public void Run(long until)
        {
            _cursor = Math.Max(_cursor, until);
            Engine.Run(until);
        }

        public long SpinUp()
        {
            Drive.Motor(0, true);
            Run(DiskDrive.ReadyTicks);
            return Now;
        }

        public ushort Read(int register) => Access(register, 0, false, Now);

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        /// <summary>A Read Sector command from registers: the track, the sector, then <c>$88</c>.</summary>
        public (long DataStart, long Completion) ReadSector(int sector, long at)
        {
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
            Write(Floppy.TrackRegisterIndex, 0, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);
            Write(Floppy.CommandRegister, 0x88, at);

            int dataMark = DiskLayout.SectorOffset(sector) + DiskLayout.DataMarkOffsetInSector;
            long dataStart = Drive.NextInstantOf(dataMark + 1, at);
            long completion = dataStart + Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            return (dataStart, completion);
        }
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
