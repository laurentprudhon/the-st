using System.Collections.Immutable;

namespace TheST.Emulator.View;

/// <summary>
/// What the drive is doing. The sample's vocabulary, restated here so that no <c>TheST.Machine</c>
/// type crosses the Emulator's public surface (ADR 0016 §2: the host reads the Emulator's types).
/// <c>Seek</c>, <c>Write</c> and <c>Format</c> are the drive's own; <c>Read</c> is the controller's,
/// because <c>RD</c> is a passive output the drive cannot see.
/// </summary>
public enum DriveActivity
{
    Idle,
    Seek,
    Read,
    Write,
    Format
}

/// <summary>The kinds of block a track's bytes describe — the strip's and the face's colour key.</summary>
public enum TrackBlockKind
{
    Gap,
    Sync,
    Idam,
    IdField,
    Data,
    Crc,

    /// <summary>Where a write's new bytes meet the old: one byte at each end of the window.</summary>
    Splice,

    /// <summary>Bytes the description cannot name — a raw payload, or a splice's neighbours.</summary>
    Unknown
}

/// <summary>The per-block qualities the image carries. The view flags them and never invents one.</summary>
[Flags]
public enum TrackBlockFlags
{
    None = 0,
    Fuzzy = 1,
    CrcError = 2,
    Rnf = 4,
    Deleted = 8,
    WriteSplice = 16,
    Synthetic = 32,

    /// <summary>A <c>.stx</c> descriptor's variable-time bit (bit 0): the block carries a revision-2 table (#360).</summary>
    VariableTime = 64
}

/// <summary>
/// A feature of an image, as the two capability badges name it (`design/disk-drive-model.md` §2.3,
/// §6). The same eleven features the Machine carries: the read set is what an image may present, the
/// two write sets are what each scope can create, and the difference is the copy protection the
/// emulator keeps honest by refusing.
/// </summary>
[Flags]
public enum MediaFeatures
{
    None = 0,
    LongTrack = 1,
    FuzzyBits = 2,
    NoFlux = 4,
    HalfTrack = 8,
    DuplicateIds = 16,
    BadCrc = 32,
    DeletedDam = 64,
    Overlap = 128,
    LongSector = 256,
    DensityChange = 512
}

/// <summary>Where the head is on the strip: in a data field, between them, or on a track with no fields.</summary>
public enum HeadPosition
{
    InData,
    InGap,
    Unformatted
}

/// <summary>
/// One frame's sample, in the host's units. Every field the Machine's <c>DriveSnapshot</c> carries,
/// plus the two the projection derives from them: the turn in degrees and the head's radius in mm.
/// </summary>
public readonly record struct DriveSample(
    long Tick,
    bool Present,
    bool WriteProtected,
    bool MotorOn,
    bool Ready,
    int Track,
    int Side,
    bool HeadLoaded,
    double RotationTurns,
    double RotationDegrees,
    double RadiusMillimetres,
    int Rpm,
    bool WriteGate,
    bool EraseGate,
    DriveActivity Activity,
    int BytePosition,
    int TrackLength,
    int SectorUnderHead,
    long LastIndexTick,
    long LastStepTick,
    ulong MediaVersion,
    DriveActivity LastActivity = DriveActivity.Idle,
    long LastActivityTick = long.MinValue);

/// <summary>
/// One range of the track as an arc of the disk: the face's sector wedges and the strip's blocks are
/// the same list. The angles are in the <b>track's</b> coordinates — 0 at the index mark, increasing
/// counter-clockwise looking at side 0 — and a block's arc is <c>Start / Length × 360°</c>, the map's
/// <see cref="Length"/> and never a 6 250-byte constant, so a 6 283-byte track's arcs are compressed.
/// </summary>
public readonly record struct TrackArc(
    TrackBlockKind Kind,
    TrackBlockFlags Flags,
    int Sector,
    int Start,
    int Length,
    int ByteTicks,
    double StartDegrees,
    double SweepDegrees);

/// <summary>
/// The disk face: the head's circle, the disk's turn, and the map's arcs. <see cref="Spins"/> is the
/// <c>NoDisk</c>/<c>DiskWithoutImage</c>/loaded split — a drive with no media rotates at nothing and
/// has no index, a blank cartridge does both.
/// </summary>
public sealed record DriveFace(
    int Track,
    int Side,
    double RadiusMillimetres,
    double RotationDegrees,
    bool Spins,
    ImmutableArray<TrackArc> Arcs,
    int SectorCount,
    bool Blank);

/// <summary>
/// The FDC's Write Sector window on the rendered track: the byte range the gate covers and the ticks
/// it covers them at. The span is the head's and the clock is the part's (§5.1 step 2): 531 bytes on
/// the ST's 6 250-byte track, <c>ceil(531 × Length / 6 250)</c> = 534 on a 6 283-byte one, and
/// <see cref="EndTick"/> − <see cref="StartTick"/> is 543 744 ticks on either.
/// </summary>
public readonly record struct WriteBand(
    int Sector,
    int Start,
    int End,
    long StartTick,
    long EndTick,
    bool Deleted,
    double StartDegrees,
    double SweepDegrees,
    bool Splices);

/// <summary>
/// The erase coil's band: a thin annulus at the track's edges, one track pitch wide — the only width
/// the model carries. Active while the coil is on (500 µs on, 1 ms off, A10).
/// </summary>
public readonly record struct EraseBand(
    bool Active,
    double RadiusMillimetres,
    double WidthMillimetres);

/// <summary>
/// The track under the head, as the strip draws it: every block of the map with its arc, where the
/// head is, and what is under it. <see cref="HeadByte"/> and <see cref="HeadDegrees"/> are the sample's
/// own byte position — the controller's arithmetic at the same tick — placed on the map's length.
/// </summary>
public sealed record TrackStrip(
    int Track,
    int Side,
    int Length,
    ImmutableArray<TrackArc> Blocks,
    int HeadByte,
    double HeadDegrees,
    int SectorUnderHead,
    HeadPosition Position,
    int NearestSector,
    WriteBand? Window,
    EraseBand Erase,
    bool WriteProtected);

/// <summary>The media's own facts, in host units: what it declares, and its version for a cached map.</summary>
public readonly record struct MediaStatus(
    int TrackCount,
    int MaxTrack,
    bool BeyondDocumentedDrive,
    int Sides,
    int Length,
    bool Blank,
    bool WriteProtected,
    bool HighDensity,
    ulong Version);

/// <summary>
/// The status panel's two badges (§6): what the machine can read, what each write scope can create,
/// and the features that are read-only — the <c>flux-only</c> set the view flags rather than draws as
/// a track (<c>HalfTrack</c>, <c>DensityChange</c>).
/// </summary>
public readonly record struct CapabilityBadges(
    MediaFeatures Read,
    MediaFeatures Standard,
    MediaFeatures Raw,
    MediaFeatures FluxOnly);

/// <summary>
/// One frame of the drive view — the whole of §6's contract, minus the timeline. The timeline is a
/// rolling buffer over successive samples and therefore the host's: a pure function of one sample has
/// no past to draw (the Emulator supplies the marks, the shell accumulates them).
/// </summary>
public sealed record DriveView(
    DriveSample Sample,
    DriveFace Face,
    TrackStrip? Strip,
    MediaStatus Media,
    CapabilityBadges Badges);
