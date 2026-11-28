namespace TheST.Machine.Chips;

/// <summary>
/// A feature of an image that the machine may meet (<c>design/disk-drive-model.md</c> §2.3).
///
/// <para>
/// <b>One teachable rule: copy protection is an asymmetry, not a property.</b> The machine can read
/// features its write path cannot produce. <see cref="ReadCapability"/> is what an image may present;
/// <see cref="WriteCapability"/> is what the two write scopes can create. The features that are
/// neither — a long track, a fuzzy bit, a no-flux gap, a half track, a density change — are the
/// copy protection the emulator keeps honest by refusing rather than by inventing a writer.
/// </para>
/// </summary>
[Flags]
public enum MediaFeature
{
    None = 0,

    /// <summary>More than 6 250 bytes a revolution (a preserved 6 283-byte track).</summary>
    LongTrack = 1,

    /// <summary>Weak or unstable bits — a fuzzy mask, read-only, never written.</summary>
    FuzzyBits = 2,

    /// <summary>A DC-erased gap: no flux, undefined bytes.</summary>
    NoFlux = 4,

    /// <summary>A track between the nominal tracks — the byte map cannot represent it (flux only).</summary>
    HalfTrack = 8,

    /// <summary>More than one ID with the same C/H/S.</summary>
    DuplicateIds = 16,

    /// <summary>A CRC that does not match its field.</summary>
    BadCrc = 32,

    /// <summary>An <c>F8</c> data mark.</summary>
    DeletedDam = 64,

    /// <summary>A sector that crosses the index.</summary>
    Overlap = 128,

    /// <summary>A data field longer than 512 bytes.</summary>
    LongSector = 256,

    /// <summary>A mid-track cell-rate change — flux only.</summary>
    DensityChange = 512
}

/// <summary>What the machine can read: the features, and the track length and cell range it accepts.</summary>
public sealed record ReadCapability(
    MediaFeature Features,
    int MaxTrackLength,
    int MinCellTicks,
    int MaxCellTicks);

/// <summary>What the machine can write, split by the FDC's command scope (§2.3).</summary>
public sealed record WriteCapability(
    MediaFeature Standard,
    MediaFeature Raw,
    int TrackLength,
    int StandardMaxSectors,
    int RawMaxSectors,
    int StandardMinGapBytes,
    int RawMinGapBytes);

/// <summary>Which write scope a command belongs to: Format/Write Sector, or a raw Write Track.</summary>
public enum WriteScope
{
    Standard,
    Raw
}

/// <summary>
/// The drive class's numbers — the TEAC FD-235HF representative, because the 1040STE's own mechanism
/// is not documented (<c>research/floppy-drive-mechanics.md</c> §11.3; §2.3 here).
///
/// <para>
/// <b>Everything a real-drive measurement would replace is a field, and the defaults are the class's.
/// </b> The reach (<see cref="MaxTrack"/> 81), the step and settle, the index jitter (0 for v1, A11),
/// the erase delays (A10) and the track length are all parameters. Two capability records travel with
/// them because the read set and the write set are not the same set (§2.3).
/// </para>
///
/// <para>
/// <b>The geometry is exact and the mechanics are nominal.</b> §6's formulas are the model's, not a
/// renderer's: the head radius is <c>39.5 − 0.1875 × track</c> mm on side 0, with side 1 1.5 mm nearer
/// the hub. A view (#126) scales these; it does not re-derive them.
///
/// <para>
/// <b>The step is the mechanism's minimum, not a schedule.</b> <see cref="StepMilliseconds"/> is the
/// 3 ms same-direction interval (4 ms after a reversal); pacing the pulses is the controller's step
/// rate field, and the drive moves one track per pulse whenever it arrives (TEAC §8.3.4).
/// </para>
/// </para>
/// </summary>
public sealed record DriveProfile(
    ReadCapability Read,
    WriteCapability Write,
    int MaxTrack = 81,
    int StepMilliseconds = 3,
    int SettleMilliseconds = 15,
    int AccessMilliseconds = 18,
    int IndexJitterMicroseconds = 0,
    int EraseOnMicroseconds = 500,
    int EraseOffMicroseconds = 1_000,
    int WriteCurrentMilliamps = 0,
    int TrackLength = 6_250,
    bool HighDensity = false)
{
    /// <summary>The track pitch: one STEP moves the head one track, 0.1875 mm.</summary>
    public const double TrackPitchMillimetres = 0.1875;

    /// <summary>Track 0's radius on side 0.</summary>
    public const double FirstTrackRadiusMillimetres = 39.5;

    /// <summary>Side 1's head is 1.5 mm nearer the hub than side 0's.</summary>
    public const double SideOffsetMillimetres = 1.5;

    /// <summary>
    /// The ST's own drive class: the documented read set, the two write scopes, 81 tracks, DD. The
    /// numbers are §2.3's table, and the not-writable set falls out of the two records.
    /// </summary>
    public static DriveProfile Standard { get; } = new(
        Read: new ReadCapability(
            Features: MediaFeature.LongTrack | MediaFeature.FuzzyBits | MediaFeature.NoFlux
                | MediaFeature.HalfTrack | MediaFeature.DuplicateIds | MediaFeature.BadCrc
                | MediaFeature.DeletedDam | MediaFeature.Overlap | MediaFeature.LongSector,
            MaxTrackLength: 7_368,
            MinCellTicks: 869,
            MaxCellTicks: 1_024),
        Write: new WriteCapability(
            Standard: MediaFeature.DeletedDam | MediaFeature.Overlap,
            Raw: MediaFeature.DuplicateIds | MediaFeature.BadCrc | MediaFeature.DeletedDam
                | MediaFeature.Overlap | MediaFeature.LongSector,
            TrackLength: 6_250,
            StandardMaxSectors: 9,
            RawMaxSectors: 11,
            StandardMinGapBytes: 12,
            RawMinGapBytes: 3));

    /// <summary>The head's radius in millimetres at a track and side (§6's formula).</summary>
    public double RadiusMillimetres(int track, int side) =>
        FirstTrackRadiusMillimetres - TrackPitchMillimetres * track - (side == 1 ? SideOffsetMillimetres : 0);

    /// <summary>The features one write scope can create; anything else is refused before the media changes.</summary>
    public MediaFeature Writable(WriteScope scope) => scope == WriteScope.Standard ? Write.Standard : Write.Raw;

    /// <summary>Whether a command of this scope can produce every feature it would write.</summary>
    public bool CanWrite(WriteScope scope, MediaFeature features) => (features & ~Writable(scope)) == 0;

    /// <summary>
    /// The features the machine can read but no write path can create — the copy protection in one
    /// line (§2.3's <c>not writable</c>). <see cref="MediaFeature.DensityChange"/> is included even
    /// though the read set does not carry it: it is the flux layer's, and no byte path may claim it.
    /// </summary>
    public MediaFeature NotWritable => (Read.Features | MediaFeature.DensityChange) & ~Writable(WriteScope.Raw);
}
