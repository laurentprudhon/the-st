using System.Collections.Immutable;
using TheST.Machine.Chips;
using MachineView = TheST.Machine.Chips.DriveView;
using SampleMap = TheST.Machine.Chips.TrackMap;
using SampleSnapshot = TheST.Machine.Chips.DriveSnapshot;
using SampleActivity = TheST.Machine.Chips.DriveActivity;

namespace TheST.Emulator.View;

/// <summary>
/// The drive view's projection — #126's deliverable, and the answer to "what does <i>draw</i> mean for
/// a harness that has no window?".
///
/// <para>
/// <b>One teachable rule: the renderer is a pure function of one sample.</b> It is handed the Machine's
/// <c>DriveView</c> — the snapshot, the track map and the media descriptor, as
/// <c>DiskDrive.View(now)</c> returns them — and returns the geometry <c>design/disk-drive-model.md</c>
/// §6 specifies, in the host's units. It holds no state, keeps no angle, and copies no drive field: a
/// renderer that advanced its own head would part company with the model on the first late frame, and
/// every number below is either a field or arithmetic over fields. That is also why the projection is
/// cheap to check: call it twice with the same sample and it must answer identically, at any time,
/// however far the drive has moved since.
/// </para>
///
/// <para>
/// <b>The formulas are the model's.</b> The radius is <c>DriveProfile.RadiusMillimetres</c> — 39.5 −
/// 0.1875 × track, side 1 at 1.5 mm less — and the angles are the map's own <c>Length</c>, never the
/// ST's 6 250: a preserved 6 283-byte track's arcs are compressed, and a renderer that divides by the
/// constant is the defect #129's section of the design was written about. The gate's covered span is
/// <c>DiskLayout.CoveredBytes</c>, the same one the drive uses, so 531 and 534 cannot drift apart.
/// </para>
///
/// <para>
/// <b>Two clocks, one head.</b> <see cref="DriveSample.RotationDegrees"/> comes from
/// <c>AngleTurns</c> (ticks) and <see cref="TrackStrip.HeadDegrees"/> from <c>BytePosition</c>
/// (bytes); on the same revolution they agree to within one byte's angle, and <c>check-view</c>
/// asserts it on both a 6 250- and a 6 283-byte track. The sector under the head is the sample's own
/// <c>SectorUnderHead</c>, which is the controller's byte position at that tick.
/// </para>
/// </summary>
public static class DriveViewProjection
{
    /// <summary>
    /// Project one frame. <paramref name="profile"/> is the drive class's numbers — the badge sets and
    /// the geometry are its, and its default is the ST's own <see cref="DriveProfile.Standard"/>, so a
    /// caller with one sample is enough.
    /// </summary>
    public static DriveView Of(MachineView view, DriveProfile? profile = null)
    {
        var driveProfile = profile ?? DriveProfile.Standard;
        var snapshot = view.Snapshot;
        var map = view.CurrentTrack;
        var media = view.Media;

        int length = map?.Length ?? 0;
        var blocks = map?.Blocks ?? ImmutableArray<Block>.Empty;
        double radius = driveProfile.RadiusMillimetres(snapshot.Track, snapshot.Side);
        double rotation = 360.0 * snapshot.AngleTurns;
        double headDegrees = length <= 0 ? 0 : 360.0 * snapshot.BytePosition / length;

        var arcs = Arcs(blocks, length);
        int sectorUnderHead = map is null ? 0 : map.SectorUnderHead(snapshot.BytePosition);

        // A strip exists whenever something rotates: a blank cartridge has a length, an index and no
        // fields, and its strip is the "unformatted" one. No disk has no length and gets none.
        var strip = snapshot.TrackLength <= 0
            ? null
            : new TrackStrip(
                Track: snapshot.Track,
                Side: snapshot.Side,
                Length: snapshot.TrackLength,
                Blocks: arcs,
                HeadByte: snapshot.BytePosition,
                HeadDegrees: headDegrees,
                SectorUnderHead: sectorUnderHead,
                Position: arcs.IsDefaultOrEmpty
                    ? HeadPosition.Unformatted
                    : sectorUnderHead > 0 ? HeadPosition.InData : HeadPosition.InGap,
                NearestSector: NearestSector(blocks, snapshot.BytePosition, length),
                Window: map is null ? null : Window(map, snapshot, arcs, length),
                Erase: new EraseBand(snapshot.EraseGate, radius, DriveProfile.TrackPitchMillimetres),
                WriteProtected: snapshot.WriteProtected);

        return new DriveView(
            Sample: new DriveSample(
                Tick: snapshot.Tick,
                Present: snapshot.Present,
                WriteProtected: snapshot.WriteProtected,
                MotorOn: snapshot.MotorOn,
                Ready: snapshot.Ready,
                Track: snapshot.Track,
                Side: snapshot.Side,
                HeadLoaded: snapshot.HeadLoaded,
                RotationTurns: snapshot.AngleTurns,
                RotationDegrees: rotation,
                RadiusMillimetres: radius,
                Rpm: snapshot.Rpm,
                WriteGate: snapshot.WriteGate,
                EraseGate: snapshot.EraseGate,
                Activity: Activity(snapshot.Activity),
                BytePosition: snapshot.BytePosition,
                TrackLength: snapshot.TrackLength,
                SectorUnderHead: sectorUnderHead,
                LastIndexTick: snapshot.LastIndexTick,
                LastStepTick: snapshot.LastStepTick,
                MediaVersion: snapshot.MediaVersion,
                LastActivity: Activity(snapshot.LastActivity),
                LastActivityTick: snapshot.LastActivityTick),
            Face: new DriveFace(
                Track: snapshot.Track,
                Side: snapshot.Side,
                RadiusMillimetres: radius,
                RotationDegrees: rotation,
                Spins: snapshot.Present && snapshot.TrackLength > 0,
                Arcs: arcs,
                SectorCount: map?.SectorCount ?? 0,
                Blank: map?.IsBlank ?? true),
            Strip: strip,
            Media: new MediaStatus(
                TrackCount: media.TrackCount,
                MaxTrack: media.MaxTrack,
                BeyondDocumentedDrive: media.BeyondDocumentedDrive,
                Sides: media.Sides,
                Length: media.Length,
                Blank: media.Blank,
                WriteProtected: media.WriteProtected,
                HighDensity: media.HighDensity,
                Version: media.Version),
            Badges: Badges(driveProfile));
    }

    /// <summary>
    /// The map's blocks as arcs of the track's byte circle. One pass, one array: the face and the
    /// strip are the same list, so a sector wedge and the block under the head cannot disagree.
    /// </summary>
    static ImmutableArray<TrackArc> Arcs(ImmutableArray<Block> blocks, int length)
    {
        if (length <= 0 || blocks.IsDefaultOrEmpty)
        {
            return ImmutableArray<TrackArc>.Empty;
        }

        var arcs = ImmutableArray.CreateBuilder<TrackArc>(blocks.Length);
        foreach (var block in blocks)
        {
            arcs.Add(new TrackArc(
                Kind: Kind(block.Kind),
                Flags: Flags(block.Flags),
                Sector: block.Sector,
                Start: block.Start,
                Length: block.Length,
                ByteTicks: block.ByteTicks,
                StartDegrees: 360.0 * block.Start / length,
                SweepDegrees: 360.0 * block.Length / length));
        }

        return arcs.MoveToImmutable();
    }

    /// <summary>
    /// The FDC's write window the head is currently inside — its preamble, its field, its CRC or the
    /// splice cell at either end — or null when the head is in none of them. The byte range is the
    /// gate's: <c>TrackMap.WindowOf</c> widened to <see cref="DiskLayout.CoveredBytes"/>, so 531 bytes on
    /// the ST's 6 250-byte track and 534 on a 6 283-byte one. The instants are derived from the sample's
    /// own index, so the projection needs no drive to answer, and <c>check-view</c> asserts they equal
    /// the drive's own <c>WindowOf</c> on the same tick.
    /// </summary>
    static WriteBand? Window(SampleMap map, in SampleSnapshot snapshot, ImmutableArray<TrackArc> arcs, int length)
    {
        if (length <= 0)
        {
            return null;
        }

        foreach (var block in map.Blocks)
        {
            if (block.Kind != BlockKind.Data || block.Sector <= 0 || map.WindowOf(block.Sector) is not { } range)
            {
                continue;
            }

            int bytes = range.End - range.Start;
            int covered = DiskLayout.CoveredBytes(bytes, length);
            int end = range.Start + covered;
            if (!Contains(range.Start, end, snapshot.BytePosition, length))
            {
                continue;
            }

            long startTick = InstantOf(snapshot, range.Start);
            return new WriteBand(
                Sector: block.Sector,
                Start: range.Start,
                End: end,
                StartTick: startTick,
                EndTick: startTick + (long)bytes * DiskLayout.ByteTicks,
                Deleted: range.Deleted,
                StartDegrees: 360.0 * range.Start / length,
                SweepDegrees: 360.0 * covered / length,
                Splices: arcs.Any(arc => arc.Kind == TrackBlockKind.Splice
                    && arc.Flags.HasFlag(TrackBlockFlags.WriteSplice)));
        }

        return null;
    }

    /// <summary>Whether a byte is inside a range that may wrap the index.</summary>
    static bool Contains(int start, int end, int position, int length)
    {
        if (end <= length)
        {
            return position >= start && position < end;
        }

        return position >= start || position < end - length;
    }

    /// <summary>
    /// The instant the head next reaches a byte offset — <c>index + offset × RevolutionTicks /
    /// TrackLength</c>, advanced a revolution if the head is already past it. The drive's own
    /// <c>NextInstantOf</c> in one line, on the sample instead of the drive (`design/disk-drive-model.md`
    /// §4).
    /// </summary>
    static long InstantOf(in SampleSnapshot snapshot, int offset)
    {
        int length = snapshot.TrackLength;
        if (snapshot.LastIndexTick < 0 || length <= 0)
        {
            return snapshot.Tick;
        }

        long instant = snapshot.LastIndexTick + (long)offset * DiskLayout.RevolutionTicks / length;
        return instant < snapshot.Tick ? instant + DiskLayout.RevolutionTicks : instant;
    }

    /// <summary>The sector whose data field is nearest the head, around the circle, or 0 when there is none.</summary>
    static int NearestSector(ImmutableArray<Block> blocks, int position, int length)
    {
        int best = 0;
        int bestDistance = int.MaxValue;
        foreach (var block in blocks)
        {
            if (block.Kind != BlockKind.Data || block.Sector <= 0)
            {
                continue;
            }

            int distance = Math.Abs(block.Start - position);
            distance = Math.Min(distance, length - distance);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = block.Sector;
            }
        }

        return best;
    }

    /// <summary>The two badges: the read set, each write scope, and the read-only remainder §6 flags as flux-only.</summary>
    static CapabilityBadges Badges(DriveProfile profile)
    {
        var read = Features(profile.Read.Features);
        var standard = Features(profile.Write.Standard);
        var raw = Features(profile.Write.Raw);
        return new CapabilityBadges(read, standard, raw, read & ~standard & ~raw);
    }

    static MediaFeatures Features(MediaFeature features)
    {
        var result = MediaFeatures.None;
        for (int bit = 1; bit <= (int)MediaFeature.DensityChange; bit <<= 1)
        {
            var one = (MediaFeature)bit;
            if ((features & one) != 0)
            {
                result |= Feature(one);
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------
    // The vocabulary maps. Each switch throws on a value it has no counterpart for, and `check-view`
    // asserts by reflection that the view's enums name exactly the Machine's members — the runtime form
    // of the guard, because C#'s exhaustiveness warning cannot see a member added to an enum in another
    // assembly. A feature the model grows and the view does not name is a red gate row, not a colour
    // the renderer quietly drops.
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// The readout's latched action (#319): the last action the drive or controller began, held until the
    /// next action or one revolution, whichever comes first — and `idle` once the motor spins down, so the
    /// page never says a drive is seeking after its spindle has stopped. The instantaneous
    /// <see cref="DriveSample.Activity"/> is left alone: the sound's detector reads that, not this rule.
    /// </summary>
    public static DriveActivity LatchedActivity(DriveSample sample)
    {
        if (!sample.MotorOn || sample.LastActivity == DriveActivity.Idle
            || sample.LastActivityTick == long.MinValue)
        {
            return DriveActivity.Idle;
        }

        return sample.Tick - sample.LastActivityTick < DiskLayout.RevolutionTicks
            ? sample.LastActivity
            : DriveActivity.Idle;
    }

    static DriveActivity Activity(SampleActivity activity) => activity switch
    {
        SampleActivity.Idle => DriveActivity.Idle,
        SampleActivity.Seek => DriveActivity.Seek,
        SampleActivity.Read => DriveActivity.Read,
        SampleActivity.Write => DriveActivity.Write,
        SampleActivity.Format => DriveActivity.Format,
        _ => throw new ArgumentOutOfRangeException(nameof(activity), activity, "no view counterpart")
    };

    static TrackBlockKind Kind(BlockKind kind) => kind switch
    {
        BlockKind.Gap => TrackBlockKind.Gap,
        BlockKind.Sync => TrackBlockKind.Sync,
        BlockKind.Idam => TrackBlockKind.Idam,
        BlockKind.IdField => TrackBlockKind.IdField,
        BlockKind.Data => TrackBlockKind.Data,
        BlockKind.Crc => TrackBlockKind.Crc,
        BlockKind.Splice => TrackBlockKind.Splice,
        BlockKind.Unknown => TrackBlockKind.Unknown,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no view counterpart")
    };

    static TrackBlockFlags Flags(BlockFlags flags)
    {
        var result = TrackBlockFlags.None;
        if ((flags & BlockFlags.Fuzzy) != 0)
        {
            result |= TrackBlockFlags.Fuzzy;
        }

        if ((flags & BlockFlags.CrcError) != 0)
        {
            result |= TrackBlockFlags.CrcError;
        }

        if ((flags & BlockFlags.Rnf) != 0)
        {
            result |= TrackBlockFlags.Rnf;
        }

        if ((flags & BlockFlags.Deleted) != 0)
        {
            result |= TrackBlockFlags.Deleted;
        }

        if ((flags & BlockFlags.WriteSplice) != 0)
        {
            result |= TrackBlockFlags.WriteSplice;
        }

        if ((flags & BlockFlags.Synthetic) != 0)
        {
            result |= TrackBlockFlags.Synthetic;
        }

        if ((flags & BlockFlags.VariableTime) != 0)
        {
            result |= TrackBlockFlags.VariableTime;
        }

        return result;
    }

    static MediaFeatures Feature(MediaFeature feature) => feature switch
    {
        MediaFeature.None => MediaFeatures.None,
        MediaFeature.LongTrack => MediaFeatures.LongTrack,
        MediaFeature.FuzzyBits => MediaFeatures.FuzzyBits,
        MediaFeature.NoFlux => MediaFeatures.NoFlux,
        MediaFeature.HalfTrack => MediaFeatures.HalfTrack,
        MediaFeature.DuplicateIds => MediaFeatures.DuplicateIds,
        MediaFeature.BadCrc => MediaFeatures.BadCrc,
        MediaFeature.DeletedDam => MediaFeatures.DeletedDam,
        MediaFeature.Overlap => MediaFeatures.Overlap,
        MediaFeature.LongSector => MediaFeatures.LongSector,
        MediaFeature.DensityChange => MediaFeatures.DensityChange,
        _ => throw new ArgumentOutOfRangeException(nameof(feature), feature, "no view counterpart")
    };
}
