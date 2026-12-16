using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The five containers the loader opens (<c>design/disk-loader.md</c> §1–§2, #123).
///
/// <para>
/// <b>One teachable rule: the container is identified by its structure, never by its extension, and
/// the medium is described by the container, never by the guest's boot sector.</b> The first half is
/// why <see cref="DiskImageLoader.Open"/> reads a magic (and a length, for the one format that has
/// none) before it reads a name; the second is why every geometry below is the file's and the BPB is
/// carried as a claim beside it.
/// </para>
/// </summary>
public enum ImageFormat
{
    /// <summary>Headerless 512-byte sector dump; identified by its length alone.</summary>
    St,

    /// <summary>Five-word header, per-track RLE.</summary>
    Msa,

    /// <summary>32-byte header then a <c>.st</c> body.</summary>
    Dim,

    /// <summary>Pasti: per-track descriptors, an optional track image, the fuzzy mask.</summary>
    Stx,

    /// <summary>Steem's track container: a per-track offset table, a sector and/or a raw section.</summary>
    Stt
}

/// <summary>Where a track's gaps came from (<c>design/disk-path.md</c> §6.1: <c>gaps</c>).</summary>
public enum GapSource
{
    /// <summary>The image's own bytes, gaps and all.</summary>
    AsDumped,

    /// <summary>The loader's per-spt layout: the file carries no gaps.</summary>
    Synthetic,

    /// <summary>Some tracks as dumped, others synthesised.</summary>
    Mixed
}

/// <summary>Whether the FDC's status is the image's data or arithmetic over the bytes (<c>fdc-status</c>).</summary>
public enum FdcStatusSource
{
    /// <summary>A <c>.stx</c>'s CRC/RNF/deleted flags are the imaging tool's.</summary>
    FromImage,

    /// <summary>A sector image's are recomputed by the controller from the stream.</summary>
    Recomputed
}

/// <summary>Whether a fuzzy mask travels with the track (<c>fuzzy</c>).</summary>
public enum FuzzySource
{
    None,
    Mask
}

/// <summary>The timing a track declares (<c>timing</c>).</summary>
public enum TimingSource
{
    /// <summary>The track's own cadence: 32 µs a byte on a 6 250-byte revolution.</summary>
    Nominal,

    /// <summary>A <c>.stx</c>'s <c>ReadTime</c> and/or revision-2 per-16-byte table, declared and applied (§7; #338, #360).</summary>
    Declared,

    /// <summary>A field the model applies — no container in v1 sets it; flux would.</summary>
    Measured
}

/// <summary>Where the geometry came from (<c>geometry</c>).</summary>
public enum GeometrySource
{
    /// <summary>A <c>.st</c>'s size: a guess the table makes, not a statement the file does.</summary>
    Inferred,

    /// <summary>A header or per-track descriptor says it.</summary>
    Declared,

    /// <summary>A declared image that starts above track 0: the tracks below are absent, not blank.</summary>
    Partial
}

/// <summary>The catalogue's reading of the file's origin; never derivable from a container (§5.6).</summary>
public enum OriginalProvenance
{
    Unknown,
    PreservedOriginal,
    Cracked
}

/// <summary>
/// The medium's geometry (<c>design/disk-loader.md</c> §3, §9): what the file says the disk is.
/// <see cref="Tracks"/> is the recording area the image covers, <see cref="MaxTrack"/> the highest
/// position the drive may reach — 81 by default, raised to the image's own highest track with
/// <see cref="BeyondDocumentedDrive"/> set (<c>design/disk-drive-model.md</c> §2.4).
/// </summary>
public readonly record struct ImageGeometry(
    int Tracks,
    int Sides,
    int SectorsPerTrack,
    int BytesPerSector,
    int TrackLength,
    bool HighDensity,
    int FirstTrack,
    int MaxTrack,
    bool BeyondDocumentedDrive)
{
    /// <summary>The last track the image covers.</summary>
    public int LastTrack => FirstTrack + Tracks - 1;

    /// <summary>How many 512-byte sectors the medium has, as the medium describes it.</summary>
    public long SectorCount => (long)Tracks * Sides * SectorsPerTrack;
}

/// <summary>
/// The six provenance flags of <c>design/disk-path.md</c> §6.1, one per load, and no seventh
/// (<c>design/disk-loader.md</c> §5.6). They exist because a failed check on a synthesised track is
/// a property of the file, not a bug: the gaps are a fiction, the FDC's status is arithmetic, the
/// mask is the image's, the timing a <c>.stx</c> declares is applied, and a <c>.st</c>'s geometry is a
/// guess. <see cref="OriginalProvenance"/> is the catalogue's (#61) and arrives as unknown.
/// </summary>
public sealed record ImageProvenance(
    GapSource Gaps,
    FdcStatusSource FdcStatus,
    FuzzySource Fuzzy,
    TimingSource Timing,
    GeometrySource Geometry,
    OriginalProvenance Provenance)
{
    /// <summary>The row as a host or a check prints it — the six names and their values, in order.</summary>
    public string Row =>
        $"gaps: {Name(Gaps)} · fdc-status: {Name(FdcStatus)} · fuzzy: {Name(Fuzzy)} · "
        + $"timing: {Name(Timing)} · geometry: {Name(Geometry)} · provenance: {Name(Provenance)}";

    static string Name<T>(T value) where T : struct, Enum =>
        value.ToString() switch
        {
            "AsDumped" => "as-dumped",
            "Synthetic" => "synthetic",
            "Mixed" => "mixed",
            "FromImage" => "from-image",
            "Recomputed" => "recomputed",
            "Mask" => "mask",
            "None" => "none",
            "Nominal" => "nominal",
            "Declared" => "declared",
            "Measured" => "measured",
            "Inferred" => "inferred",
            "Partial" => "partial",
            "Unknown" => "unknown",
            "PreservedOriginal" => "preserved-original",
            "Cracked" => "cracked",
            var other => other
        };
}

/// <summary>
/// The boot sector's BPB, decoded at its DOS offsets (<c>design/disk-loader.md</c> §3.3) and kept
/// beside the raw 512 bytes, because a disagreement with the medium is a flag and never a reshape:
/// cracked and protected disks carry deliberately damaged BPBs, and rewrapping the medium around the
/// guest's own bad claim is a bug the emulator would inherit. Hatari's reader is the same rule in
/// code, and its comment names <i>Eat.st</i> as a demo whose BPB is wrong.
/// </summary>
public readonly record struct BpbInfo(
    int BytesPerSector,
    int SectorsPerCluster,
    int ReservedSectors,
    int FatCount,
    int RootEntries,
    int TotalSectors16,
    int MediaDescriptor,
    int SectorsPerFat,
    int SectorsPerTrack,
    int Heads,
    long HiddenSectors,
    long TotalSectors32,
    int DriveNumber,
    int Signature,
    uint VolumeId,
    string VolumeLabel,
    string FileSystem)
{
    /// <summary>The sector count the guest claims, 32-bit when the 16-bit field is zero.</summary>
    public long TotalSectors => TotalSectors16 != 0 ? TotalSectors16 : TotalSectors32;
}

/// <summary>One root-directory entry, as found and not normalised (§9).</summary>
public sealed record DirectoryEntry(
    string Name,
    byte Attributes,
    int FirstCluster,
    int Size,
    int LastWriteDate,
    int LastWriteTime,
    bool Deleted)
{
    public bool IsVolumeLabel => (Attributes & 0x08) != 0;

    public bool IsDirectory => (Attributes & 0x10) != 0;
}

/// <summary>
/// What the loader hands pass 1 (#61) beside the media (<c>design/disk-loader.md</c> §9): the
/// geometry, the raw boot sector <i>and</i> its decoded BPB, the label, the root directory and the
/// six flags — all reported as found, so pass 1 compares the guest's claim with the source's
/// advertised strings instead of re-parsing a container or comparing a value with itself.
/// </summary>
public sealed record ImageInfo(
    ImageFormat Format,
    string Path,
    ImageGeometry Geometry,
    ImageProvenance Provenance,
    ImmutableArray<byte> BootSector,
    BpbInfo? Bpb,
    bool BpbAgrees,
    string? VolumeLabel,
    ImmutableArray<DirectoryEntry> RootEntries,
    string? RootAbsent,
    bool ExtensionMismatch,
    ImmutableArray<string> Flags)
{
    /// <summary>The extension the loader read off the path, or "" for none.</summary>
    public string Extension => System.IO.Path.GetExtension(Path).TrimStart('.').ToLowerInvariant();

    /// <summary>The one-line identity a host's status panel shows.</summary>
    public string Summary =>
        $"{Format.ToString().ToLowerInvariant()}: {Geometry.Tracks} tracks × {Geometry.Sides} side(s) × "
        + $"{Geometry.SectorsPerTrack} spt, {Geometry.TrackLength:N0}-byte track"
        + (Geometry.HighDensity ? ", HD" : string.Empty)
        + (Geometry.BeyondDocumentedDrive ? $", tracks to {Geometry.MaxTrack} (flagged)" : string.Empty);
}
