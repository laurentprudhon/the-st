using System.Collections.Immutable;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using Emulator = TheST.Emulator.View.DriveView;
using Projection = TheST.Emulator.View.DriveViewProjection;
using Sample = TheST.Machine.Chips.DriveView;

namespace TheST.Harness;

/// <summary>
/// <c>check-view</c> — #126's witness: the drive view's projection reproduces
/// <c>design/disk-drive-model.md</c> §6, one printed assertion per row of its E5 list.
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
        TheWrite();
        NoDisk();
        DiskWithoutImage();
        TheTab();
        Badges();
        Purity();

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
