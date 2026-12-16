using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The image loader: bytes in a container in, the media the machine sees out
/// (<c>design/disk-loader.md</c>; #123). It is the one component in the product that opens a file,
/// and ADR 0016 puts it here — a host concern, <c>net11.0</c>, no window, no dialog.
///
/// <para>
/// <b>One teachable rule: the container is identified by its structure, never by its extension, and
/// the medium is described by the container, never by the guest's boot sector.</b> A known magic
/// wins; a wrapper (<c>PK</c>, <c>7z</c>) is refused by name; everything else that is a multiple of
/// 512 and matches one row of the size table is a <c>.st</c>; anything else is refused. The
/// extension is a hint that is compared with the magic and reported — a file named <c>.st</c> whose
/// bytes start <c>RSY\0</c> loads as Pasti and is flagged <c>extension: mismatched</c>.
/// </para>
///
/// <para>
/// <b>The geometry is a table of rows, not a formula.</b> The reverse of <c>tracks × sides × spt</c>
/// is ambiguous — 737 280 bytes is both an 80 × 2 × 9 disk and an 80 × 1 × 18 one — so the table is
/// entered as rows and the one genuine collision is resolved by Hatari's 500 KB rule (two sides at
/// and above it), with the reading taken written into the load's provenance row instead of being
/// left for a later reader to assume the file was unambiguous.
/// </para>
///
/// <para>
/// <b>Nothing in the returned types is a host fact.</b> The path, the stream and the file handle
/// stay in the loader and in <see cref="IMediaStore"/>; the media carries bytes, block descriptions,
/// the mask and the descriptor, and the Machine never learns that a file exists.
/// </para>
/// </summary>
public static class DiskImageLoader
{
    /// <summary>Hatari's own threshold: under 500 KB a sector image is single-sided.</summary>
    public const int SingleSidedBelow = 500 * 1024;

    /// <summary>The one row the loader enters per size (<c>design/disk-loader.md</c> §3.1).</summary>
    public readonly record struct SizeRow(long Bytes, int Tracks, int Sides, int SectorsPerTrack);

    static readonly int[] SectorCounts = { 9, 10, 11, 12, 18 };

    /// <summary>
    /// The table, built from the products it is a list of: 80–84 tracks × 1–2 sides × 9/10/11/12/18
    /// sectors, with the sizes that collide resolved by <see cref="SingleSidedBelow"/>. Built rather
    /// than hand-written so a collision the rule does not resolve is a construction failure, not a
    /// silent first-match. Declared after the counts it multiplies: a static field's initialiser sees
    /// only the fields above it.
    /// </summary>
    public static readonly ImmutableArray<SizeRow> SizeTable = BuildSizeTable();

    /// <summary>
    /// Open one image: identify it, read it, and hand back the media, the description pass 1 needs
    /// and the store a write goes back through.
    /// </summary>
    public static LoadedImage Open(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ImageLoadException($"the file cannot be read: {exception.Message}");
        }

        ImageFormat format = Identify(bytes, path);
        ImageBuild build = format switch
        {
            ImageFormat.St => StReader.Read(bytes),
            ImageFormat.Msa => MsaReader.Read(bytes),
            ImageFormat.Dim => DimReader.Read(bytes),
            ImageFormat.Stx => StxReader.Read(bytes),
            ImageFormat.Stt => SttReader.Read(bytes),
            _ => throw new ImageLoadException($"'{format}' has no reader")
        };

        var media = BuildMedia(build);
        var info = BuildInfo(path, build, media, ExtensionMismatch(format, path) ? format : null);
        IMediaStore store = MediaStore.Open(path, format, bytes, build.Sites, media);
        return new LoadedImage(info, media, store);
    }

    // =========================================================================================
    // Identification (§2)
    // =========================================================================================

    /// <summary>
    /// The container's identity from its bytes alone. A known magic wins — <c>RSY\0</c> + version 3,
    /// <c>$0E $0F</c>, <c>BB</c>, <c>STEM</c> — a wrapper is refused by name, and the headerless
    /// <c>.st</c> is last because its only identifying fact is its length. The caller's path is used
    /// for nothing but the mismatch flag.
    /// </summary>
    public static ImageFormat Identify(ReadOnlySpan<byte> bytes, string path)
    {
        if (bytes.Length >= 4 && bytes[0] == (byte)'R' && bytes[1] == (byte)'S' && bytes[2] == (byte)'Y' && bytes[3] == 0)
        {
            if (bytes.Length < 16)
            {
                throw new ImageLoadException($"Pasti: the header is {bytes.Length} bytes, shorter than its 16");
            }

            int version = bytes[4] | (bytes[5] << 8);
            if (version != 3)
            {
                throw new ImageLoadException($"Pasti: version {version} is not the only supported one (3)");
            }

            return ImageFormat.Stx;
        }

        if (bytes.Length >= 2 && bytes[0] == (byte)'P' && bytes[1] == (byte)'K')
        {
            throw new ImageLoadException("a zip wrapper (PK): a wrapper is the host's concern, not a medium");
        }

        if (bytes.Length >= 2 && bytes[0] == (byte)'7' && bytes[1] == (byte)'z')
        {
            throw new ImageLoadException("a 7z wrapper: a wrapper is the host's concern, not a medium");
        }

        if (bytes.Length >= 2 && bytes[0] == 0x0E && bytes[1] == 0x0F)
        {
            if (bytes.Length < 10)
            {
                throw new ImageLoadException($"MSA: the file is {bytes.Length} bytes, shorter than its 10-byte header");
            }

            return ImageFormat.Msa;
        }

        if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x42)
        {
            if (bytes.Length < 32)
            {
                throw new ImageLoadException($"DIM: the file is {bytes.Length} bytes, shorter than its 32-byte header");
            }

            return ImageFormat.Dim;
        }

        if (bytes.Length >= 4 && bytes[0] == (byte)'S' && bytes[1] == (byte)'T' && bytes[2] == (byte)'E' && bytes[3] == (byte)'M')
        {
            if (bytes.Length < 14)
            {
                throw new ImageLoadException($"STEEM: the file is {bytes.Length} bytes, shorter than its 14-byte header");
            }

            return ImageFormat.Stt;
        }

        if (bytes.Length % DiskLayout.DataBytes != 0)
        {
            throw new ImageLoadException(
                $"no container: {bytes.Length} bytes is not a multiple of 512, so it is not a sector image either");
        }

        if (LookupSize(bytes.Length) is null)
        {
            throw new ImageLoadException(
                $"a sector image of {bytes.Length:N0} bytes matches no row of the geometry table");
        }

        return ImageFormat.St;
    }

    /// <summary>The row a file size selects, or null when the table has none.</summary>
    public static SizeRow? LookupSize(long bytes)
    {
        foreach (var row in SizeTable)
        {
            if (row.Bytes == bytes)
            {
                return row;
            }
        }

        return null;
    }

    // =========================================================================================
    // The door's bound (§9's upload): a format's largest legal file, not one number for all five.
    // =========================================================================================

    /// <summary>
    /// <para><b>The largest raw sector image: the geometry table's own maximum</b> — 84 tracks × 2
    /// sides × 18 sectors × 512 = 1 548 288. A <c>.st</c> is its length, so this bound is exact: a
    /// bigger file matches no row of the table and no reader would take it.</para>
    /// </summary>
    public static readonly int MaxSectorImageBytes = (int)SizeTable.Max(row => row.Bytes);

    /// <summary>
    /// The largest <c>.stx</c> the reader will assemble: 168 track records (84 tracks × 2 sides) of a
    /// 16-byte record header, 18 sixteen-byte sector descriptors, 18 payloads of 512 bytes and a fuzzy
    /// mask one byte a payload byte — 16 + 168 × (16 + 288 + 9 216 + 9 216) = 3 147 664. A Pasti
    /// container carries per-sector timing, so it is legitimately bigger than any raw image.
    /// </summary>
    public const int MaxStxBytes = 16 + (168 * (16 + (18 * 16) + (18 * 512) + (18 * 512)));

    /// <summary>
    /// The largest <c>.msa</c>: its reader's tracks (1–87) × sides (1–2) at the widest layout this
    /// loader lays down (18 sectors) — 87 × 2 × 18 × 512 + its 10-byte header = 1 603 594.
    /// </summary>
    public const int MaxMsaBytes = 10 + (87 * 2 * 18 * 512);

    /// <summary>
    /// The largest <c>.dim</c>: 87 tracks × 2 sides × 18 sectors × 512 behind its 32-byte header =
    /// 1 603 616.
    /// </summary>
    public const int MaxDimBytes = 32 + (87 * 2 * 18 * 512);

    /// <summary>
    /// The largest <c>.stt</c>: 86 tracks × 2 sides, each record a raw section of a 12 500-byte HD
    /// track beside its sector section (6 + 6 bytes of headers and 18 twelve-byte entries) and 18
    /// payloads — 14 + 172 × 6 + 172 × (6 + 6 + 216 + 9 216 + 8 + 12 500) = 3 776 790.
    /// </summary>
    public const int MaxSttBytes = 14 + (172 * 6) + (172 * ((6 + 6 + (18 * 12) + (18 * 512)) + 8 + 12_500));

    /// <summary>
    /// The outermost ceiling — the largest of the five — so a door can answer one number. It is the
    /// bound a chunk too short to name a format gets, never a refusal of its own.
    /// </summary>
    public static readonly int MaxUploadBytes = Math.Max(
        Math.Max(MaxSectorImageBytes, MaxStxBytes),
        Math.Max(MaxMsaBytes, Math.Max(MaxDimBytes, MaxSttBytes)));

    /// <summary>The shortest head that can name a container: the four-byte magics are the longest.</summary>
    public const int SniffBytes = 4;

    /// <summary>
    /// The container a chunk's first bytes name, or null when they name none — the magic test
    /// <see cref="Identify"/> makes, without its refusals, because a door's answer is a bound:
    /// whether the bytes are a disk at all is <see cref="Identify"/>'s question once they are whole.
    /// A raw <c>.st</c>'s only identifying fact is its length, which a chunk does not have.
    /// </summary>
    public static ImageFormat? Sniff(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 4 && head[0] == (byte)'R' && head[1] == (byte)'S' && head[2] == (byte)'Y' && head[3] == 0)
        {
            return ImageFormat.Stx;
        }

        if (head.Length >= 2 && head[0] == 0x0E && head[1] == 0x0F)
        {
            return ImageFormat.Msa;
        }

        if (head.Length >= 2 && head[0] == 0x42 && head[1] == 0x42)
        {
            return ImageFormat.Dim;
        }

        if (head.Length >= 4 && head[0] == (byte)'S' && head[1] == (byte)'T' && head[2] == (byte)'E' && head[3] == (byte)'M')
        {
            return ImageFormat.Stt;
        }

        return null;
    }

    /// <summary>
    /// <para><b>The bound the upload's door applies: the format the head names decides it.</b> A head
    /// that names no container is a raw sector image (a <c>.st</c> carries no magic), so it gets the
    /// geometry table's maximum; each container gets its own largest legal file. One number for all
    /// five is what refused a real 1.85 MB Pasti image (#267).</para>
    /// <para>A head shorter than <see cref="SniffBytes"/> names nothing yet — a chunk boundary is not
    /// a format's verdict — so it gets the outermost ceiling.</para>
    /// </summary>
    public static int MaxBytesFor(ReadOnlySpan<byte> head) => head.Length < SniffBytes
        ? MaxUploadBytes
        : Sniff(head) switch
        {
            ImageFormat.Stx => MaxStxBytes,
            ImageFormat.Msa => MaxMsaBytes,
            ImageFormat.Dim => MaxDimBytes,
            ImageFormat.Stt => MaxSttBytes,
            _ => MaxSectorImageBytes
        };

    /// <summary>The sentence the upload's door gives, naming the format whose bound it applied.</summary>
    public static string BoundSentence(ImageFormat? format, int total, int bound) => format switch
    {
        ImageFormat.Stx => $"upload: {total} bytes is more than the .stx reader takes ({bound})",
        ImageFormat.Msa => $"upload: {total} bytes is more than the .msa reader takes ({bound})",
        ImageFormat.Dim => $"upload: {total} bytes is more than the .dim reader takes ({bound})",
        ImageFormat.Stt => $"upload: {total} bytes is more than the .stt reader takes ({bound})",
        _ => $"upload: {total} bytes is more than the geometry table's largest sector image ({bound})"
    };

    /// <summary>The extension each container is normally stored under, for the mismatch flag.</summary>
    public static string ExtensionOf(ImageFormat format) => format switch
    {
        ImageFormat.St => "st",
        ImageFormat.Msa => "msa",
        ImageFormat.Dim => "dim",
        ImageFormat.Stx => "stx",
        ImageFormat.Stt => "stt",
        _ => string.Empty
    };

    static bool ExtensionMismatch(ImageFormat format, string path)
    {
        string extension = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return extension.Length > 0 && extension != ExtensionOf(format);
    }

    // =========================================================================================
    // The media, the mask, and the geometry the drive sees (§3, §10)
    // =========================================================================================

    static DiskMedia BuildMedia(ImageBuild build)
    {
        var geometry = build.Geometry;
        var media = new DiskMedia(
            geometry.Tracks,
            geometry.Sides,
            geometry.TrackLength,
            geometry.MaxTrack,
            geometry.BeyondDocumentedDrive,
            geometry.HighDensity);

        media.Provenance = build.Provenance.Gaps switch
        {
            GapSource.AsDumped => Provenance.AsDumped,
            GapSource.Synthetic => Provenance.SynthesizedGaps,
            _ => Provenance.Mixed
        };

        foreach (var track in build.Tracks)
        {
            media.SetTrack(track);
        }

        return media;
    }

    static ImageInfo BuildInfo(string path, ImageBuild build, DiskMedia media, ImageFormat? mismatch)
    {
        var geometry = build.Geometry;
        var flags = ImmutableArray.CreateBuilder<string>();
        flags.AddRange(build.Flags);
        if (geometry.SectorsPerTrack == 12)
        {
            flags.Add("layout: 12 sectors a track laid on 7 428 bytes — the row does not close the 6 250-byte revolution; admitted for compatibility");
        }

        ImmutableArray<byte> boot = ImmutableArray<byte>.Empty;
        BpbInfo? bpb = null;
        bool agrees = false;
        string? volumeLabel = null;
        var entries = ImmutableArray<DirectoryEntry>.Empty;
        string? rootAbsent = null;

        // The boot sector is track 0 side 0 sector 1 — an address every container can answer, unlike a
        // logical LBA on a .stx whose tracks carry different sector counts.
        var first = media.GetTrack(geometry.FirstTrack, 0);
        var firstPayload = first is null ? ReadOnlySpan<byte>.Empty : TrackAssembler.Payload(first, 1);

        if (firstPayload.Length == DiskLayout.DataBytes)
        {
            boot = firstPayload.ToImmutableArray();
            bpb = DecodeBpb(boot.AsSpan());
            agrees = bpb is { } decoded
                     && BpbAgrees(decoded, geometry, boot.Length, exact: build.Format is ImageFormat.St or ImageFormat.Msa or ImageFormat.Dim);
            if (!agrees && bpb is not null)
            {
                flags.Add("bpb: disagrees");
            }

            volumeLabel = bpb?.VolumeLabel;
            if (bpb is { } b && Uniform(media, geometry))
            {
                entries = ReadRootDirectory(media, geometry, b, ref rootAbsent, flags);
                if (entries.IsDefaultOrEmpty)
                {
                    entries = ImmutableArray<DirectoryEntry>.Empty;
                }
                else
                {
                    foreach (var entry in entries)
                    {
                        if (entry.IsVolumeLabel && volumeLabel is not { Length: > 0 })
                        {
                            volumeLabel = entry.Name;
                        }
                    }
                }
            }
        }
        else
        {
            rootAbsent = "the boot sector is not on the medium";
        }

        if (!Uniform(media, geometry) && rootAbsent is null)
        {
            rootAbsent = "the container gives its tracks different sector counts, so the medium has no single logical sector size";
            entries = ImmutableArray<DirectoryEntry>.Empty;
        }

        if (mismatch is { } actual)
        {
            flags.Add($"extension: mismatched (a .{ExtensionOf(actual)} container named .{Path.GetExtension(path).TrimStart('.')})");
        }

        return new ImageInfo(
            build.Format,
            path,
            geometry,
            build.Provenance,
            boot,
            bpb,
            agrees,
            volumeLabel,
            entries,
            rootAbsent,
            mismatch is not null,
            flags.ToImmutable());
    }

    /// <summary>
    /// The BPB at its DOS offsets (§3.3) — bytes/sector <c>$0B</c>, sectors/cluster <c>$0D</c>,
    /// reserved <c>$0E</c>, FATs <c>$10</c>, root entries <c>$11</c>, total sectors <c>$13</c>, media
    /// <c>$15</c>, sectors/FAT <c>$16</c>, spt <c>$18</c>, heads <c>$1A</c>, hidden <c>$1C</c>, total
    /// 32-bit <c>$20</c>, drive <c>$24</c>, signature <c>$26</c>, volume id <c>$27</c>, label
    /// <c>$2B</c>, fs type <c>$36</c>. Decoded and never obeyed.
    /// </summary>
    public static BpbInfo? DecodeBpb(ReadOnlySpan<byte> sector)
    {
        if (sector.Length < 512)
        {
            return null;
        }

        return new BpbInfo(
            BytesPerSector: Word(sector, 0x0B),
            SectorsPerCluster: sector[0x0D],
            ReservedSectors: Word(sector, 0x0E),
            FatCount: sector[0x10],
            RootEntries: Word(sector, 0x11),
            TotalSectors16: Word(sector, 0x13),
            MediaDescriptor: sector[0x15],
            SectorsPerFat: Word(sector, 0x16),
            SectorsPerTrack: Word(sector, 0x18),
            Heads: Word(sector, 0x1A),
            HiddenSectors: Long(sector, 0x1C),
            TotalSectors32: Long(sector, 0x20),
            DriveNumber: sector[0x24],
            Signature: sector[0x26],
            VolumeId: Long(sector, 0x27),
            VolumeLabel: Text(sector, 0x2B, 11),
            FileSystem: Text(sector, 0x36, 8));
    }

    static ushort Word(ReadOnlySpan<byte> sector, int at) => (ushort)(sector[at] | (sector[at + 1] << 8));

    static uint Long(ReadOnlySpan<byte> sector, int at) =>
        (uint)(sector[at] | (sector[at + 1] << 8) | (sector[at + 2] << 16) | (sector[at + 3] << 24));

    static string Text(ReadOnlySpan<byte> sector, int at, int length) =>
        System.Text.Encoding.ASCII.GetString(sector.Slice(at, length)).TrimEnd('\0', ' ');

    /// <summary>
    /// Hatari's rule, which is the ruled one — with one measured refinement (#123): a <c>.st</c> is the
    /// medium, so its BPB must count exactly the file's sectors; a <c>.stx</c>/<c>.stt</c> may carry
    /// extra tracks the filesystem does not use (Captain Blood's is 83 tracks with a 720-sector BPB),
    /// so there the total only has to fit inside the medium. A disk whose BPB total is 9 (the Pawn's
    /// protected boot) is a disagreement either way.
    /// </summary>
    public static bool BpbAgrees(in BpbInfo bpb, in ImageGeometry geometry, int bootLength, bool exact = true)
    {
        long capacity = geometry.Tracks * geometry.Sides * geometry.SectorsPerTrack;
        return bootLength == DiskLayout.DataBytes
               && bpb.BytesPerSector == DiskLayout.DataBytes
               && bpb.SectorsPerTrack is >= 1 and <= 48
               && bpb.Heads is >= 1 and <= 2
               && bpb.SectorsPerTrack == geometry.SectorsPerTrack
               && bpb.TotalSectors > 0
               && (exact ? bpb.TotalSectors == capacity : bpb.TotalSectors <= capacity);
    }

    /// <summary>
    /// The root directory, without a FAT walk: <c>reserved + FATs × sectorsPerFAT</c> sectors in,
    /// <c>rootEntries × 32</c> bytes. Reported absent with the reason when it cannot be located.
    /// </summary>
    static ImmutableArray<DirectoryEntry> ReadRootDirectory(
        DiskMedia media,
        ImageGeometry geometry,
        in BpbInfo bpb,
        ref string? absent,
        ImmutableArray<string>.Builder flags)
    {
        if (bpb.RootEntries == 0 || bpb.BytesPerSector != DiskLayout.DataBytes)
        {
            absent = "the BPB declares no root directory";
            return ImmutableArray<DirectoryEntry>.Empty;
        }

        long firstSector = bpb.ReservedSectors + ((long)bpb.FatCount * bpb.SectorsPerFat);
        int length = bpb.RootEntries * 32;

        if (firstSector + ((length + DiskLayout.DataBytes - 1) / DiskLayout.DataBytes) > geometry.SectorCount)
        {
            absent = "the root directory would start past the medium's last sector";
            return ImmutableArray<DirectoryEntry>.Empty;
        }

        var raw = new byte[length];
        long lba = firstSector;
        int copied = 0;
        while (copied < length)
        {
            if (!TryReadLba(media, geometry, (int)lba, out var sector))
            {
                absent = $"sector {lba} of the root directory is not on the medium";
                return ImmutableArray<DirectoryEntry>.Empty;
            }

            int count = Math.Min(DiskLayout.DataBytes, length - copied);
            sector.AsSpan(0, count).CopyTo(raw.AsSpan(copied));
            copied += count;
            lba++;
        }

        var entries = ImmutableArray.CreateBuilder<DirectoryEntry>();
        for (int at = 0; at + 32 <= raw.Length; at += 32)
        {
            if (raw[at] == 0)
            {
                break;      // the end of the directory: every entry after it is unused
            }

            string name = EntryName(raw.AsSpan(at, 11));
            bool deleted = raw[at] == 0xE5;
            ushort cluster = (ushort)(raw[at + 26] | (raw[at + 27] << 8));
            int size = raw[at + 28] | (raw[at + 29] << 8) | (raw[at + 30] << 16) | (raw[at + 31] << 24);
            int time = raw[at + 22] | (raw[at + 23] << 8);
            int date = raw[at + 24] | (raw[at + 25] << 8);
            entries.Add(new DirectoryEntry(name, raw[at + 11], cluster, size, date, time, deleted));
        }

        if (entries.Count > 0 && entries.All(entry => entry.IsVolumeLabel || entry.Deleted))
        {
            flags.Add("root: only the volume label or deleted entries");
        }

        return entries.ToImmutable();
    }

    /// <summary>Whether every present track carries the geometry's sector count — a disk with an LBA.</summary>
    public static bool Uniform(DiskMedia media, in ImageGeometry geometry)
    {
        for (int track = geometry.FirstTrack; track <= geometry.LastTrack; track++)
        {
            for (int side = 0; side < geometry.Sides; side++)
            {
                if (media.GetTrack(track, side) is { } map && map.SectorCount != geometry.SectorsPerTrack)
                {
                    return false;
                }
            }
        }

        return true;
    }

    static string EntryName(ReadOnlySpan<byte> field)
    {
        string name = System.Text.Encoding.ASCII.GetString(field[..8]).TrimEnd(' ');
        string extension = System.Text.Encoding.ASCII.GetString(field.Slice(8, 3)).TrimEnd(' ');
        return extension.Length == 0 ? name : $"{name}.{extension}";
    }

    /// <summary>
    /// One 512-byte logical sector in the image's own order — track-major, side-minor
    /// (<c>TRACK 0 SIDE 0, TRACK 0 SIDE 1, TRACK 1 SIDE 0, …</c>), which is what a <c>.st</c> is.
    /// </summary>
    public static bool TryReadLba(DiskMedia media, in ImageGeometry geometry, int lba, out byte[] sector)
    {
        sector = Array.Empty<byte>();
        if (lba < 0 || geometry.SectorsPerTrack <= 0 || geometry.Sides <= 0)
        {
            return false;
        }

        long perTrack = (long)geometry.Sides * geometry.SectorsPerTrack;
        int track = (int)(lba / perTrack) + geometry.FirstTrack;
        int within = (int)(lba % perTrack);
        int side = within / geometry.SectorsPerTrack;
        int number = (within % geometry.SectorsPerTrack) + 1;

        var map = media.GetTrack(track, side);
        if (map is null)
        {
            return false;
        }

        var payload = TrackAssembler.Payload(map, number);
        if (payload.IsEmpty)
        {
            return false;
        }

        sector = payload.ToArray();
        return true;
    }

    /// <summary>
    /// The medium as a plain sector dump — the logical order a <c>.st</c> is in, which is also the
    /// order Hatari's own readers produce. It is the shape a comparison with another implementation
    /// needs, and it is what a <c>.st</c> write-back would hold.
    /// </summary>
    public static byte[] LogicalImage(LoadedImage loaded)
    {
        var geometry = loaded.Info.Geometry;
        var bytes = new byte[(long)geometry.Tracks * geometry.Sides * geometry.SectorsPerTrack * DiskLayout.DataBytes];
        long at = 0;
        for (int track = geometry.FirstTrack; track <= geometry.LastTrack; track++)
        {
            for (int side = 0; side < geometry.Sides; side++)
            {
                var map = loaded.Media.GetTrack(track, side);
                for (int sector = 1; sector <= geometry.SectorsPerTrack; sector++)
                {
                    var payload = map is null ? ReadOnlySpan<byte>.Empty : TrackAssembler.Payload(map, sector);
                    if (payload.Length == DiskLayout.DataBytes)
                    {
                        payload.CopyTo(bytes.AsSpan((int)at, DiskLayout.DataBytes));
                    }

                    at += DiskLayout.DataBytes;
                }
            }
        }

        return bytes;
    }

    static ImmutableArray<SizeRow> BuildSizeTable()
    {
        var candidates = new List<SizeRow>();
        for (int tracks = 80; tracks <= 84; tracks++)
        {
            for (int sides = 1; sides <= 2; sides++)
            {
                foreach (int spt in SectorCounts)
                {
                    candidates.Add(new SizeRow((long)tracks * sides * spt * DiskLayout.DataBytes, tracks, sides, spt));
                }
            }
        }

        var table = new List<SizeRow>();
        foreach (var group in candidates.GroupBy(row => row.Bytes).OrderBy(group => group.Key))
        {
            var rows = group.ToList();
            if (rows.Count == 1)
            {
                table.Add(rows[0]);
                continue;
            }

            int sides = group.Key >= SingleSidedBelow ? 2 : 1;
            var chosen = rows.Where(row => row.Sides == sides).ToList();
            if (chosen.Count != 1)
            {
                throw new InvalidOperationException(
                    $"the size table's {group.Key:N0} bytes is claimed by {rows.Count} rows and the 500 KB rule does not settle it");
            }

            table.Add(chosen[0]);
        }

        return table.ToImmutableArray();
    }
}

/// <summary>What <see cref="DiskImageLoader.Open"/> returns: the description, the media and the store.</summary>
public sealed record LoadedImage(ImageInfo Info, DiskMedia Media, IMediaStore Store);
