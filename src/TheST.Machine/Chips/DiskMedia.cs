using System.Collections.Immutable;

namespace TheST.Machine.Chips;

/// <summary>
/// The standard ST double-density track's own numbers, and the description of a track's bytes as a
/// block stream (#122, <c>design/disk-drive-model.md</c> §2.2 and <c>design/disk-path.md</c> §2).
///
/// <para>
/// <b>One teachable rule: the track is a byte circle, and its blocks are read off the bytes.</b> A
/// track is <see cref="TrackBytes"/> bytes long and circular; its structure — gaps, the
/// <c>A1 A1 A1</c> sync runs, the ID fields, the data fields and their CRCs — is a
/// <i>description</i> of those bytes (<see cref="Describe"/>), never a second copy of the truth that
/// could drift from them. A write replaces a byte range and the description is read again, which is
/// why the sector index cannot go stale and why a track image the model did not build (a preserved
/// <c>.stx</c>, #123) needs no separate layout.
/// </para>
///
/// <para>
/// <b>The standard 9-sector track is 9 × 614 + 60 + 664 = 6 250 bytes.</b> Each 614-byte sector is
/// <c>12×$00 · A1A1A1 · FE · t · side · sector · $02 · CRC(2) · 22×$4E · 12×$00 · A1A1A1 · FB ·
/// 512 · CRC(2) · 40×$4E</c> (<c>research/standard-parts-implementation.md</c> §4.3). The second
/// <c>12×$00</c> is the FDC's write preamble: a Write Sector supplies from there to the first byte of
/// the 40-byte gap, <b>531 bytes = 543 744 ticks = 16.992 ms</b> at the 32 µs byte, and the ID field
/// is not rewritten (<c>research/floppy-drive-mechanics.md</c> §6.3, §7.3). The CRC is CRC-16/CCITT,
/// poly $1021, initial $FFFF, no final inversion, over the three sync bytes and the mark.
/// </para>
///
/// <para>
/// <b>Units are the machine's.</b> The nominal byte is <see cref="ByteTicks"/> = 1 024 ticks (32 µs)
/// and a revolution is <see cref="RevolutionTicks"/> = 6 400 000 ticks, so 6 250 × 1 024 closes
/// exactly (ADR 0001's 32 MHz grid; <c>design/disk-drive-model.md</c> §4). A longer track keeps the
/// revolution and stretches its byte cells — 6 283 bytes give 1 018.4 ticks a byte, which is the
/// cadence the block records while the FDC still writes at 1 024 (`#128`).
/// </para>
/// </summary>
public static class DiskLayout
{
    /// <summary>A revolution at 300 RPM: 200 ms at 32 MHz.</summary>
    public const long RevolutionTicks = 6_400_000;

    /// <summary>One byte at 250 kbit/s: 32 µs. 6 250 × 1 024 = 6 400 000 exactly.</summary>
    public const int ByteTicks = 1_024;

    /// <summary>The nominal track: 9 × 614 + 60 + 664.</summary>
    public const int TrackBytes = 6_250;

    public const int IndexGapBytes = 60;

    public const int SectorsPerTrack = 9;

    public const int SectorBytes = 614;

    public const int TrackGapBytes = 664;

    public const int DataBytes = 512;

    /// <summary>The FDC's Write Sector window, from the gap-2 preamble to the first gap-3 byte.</summary>
    public const int WindowBytes = 531;

    /// <summary>Where the window starts inside a sector: after the ID's CRC and the 22-byte gap.</summary>
    public const int WindowOffsetInSector = 44;

    /// <summary>Where the data field's mark sits inside a sector (after the 3 × A1 run).</summary>
    public const int DataMarkOffsetInSector = 59;

    public const byte Gap = 0x4E;

    public const byte Zero = 0x00;

    public const byte Sync = 0xA1;

    public const byte Idam = 0xFE;

    public const byte DataMark = 0xFB;

    public const byte DeletedMark = 0xF8;

    /// <summary>
    /// How many of a track's bytes the write gate's <paramref name="bytes"/> cells cover: the same
    /// count on a track no longer than the ST's own 6 250, and <c>ceil(bytes × Length / 6 250)</c> on
    /// a longer one — the part's clock and the track's cadence disagree only there (§5.1 step 2,
    /// ruled 2026-11-28 on #129). A <i>shorter</i> track is deliberately not scaled down: the part
    /// would still lay its 531 bytes down, and a window narrower than the content it must hold is
    /// the wrap this model does not have.
    ///
    /// <para>
    /// It lives here, beside the track's other geometry, because two callers need the one rule: the
    /// drive's gate (<see cref="Chips.DiskDrive.WindowOf"/>) and the host's renderer, which must draw
    /// the range the gate actually covered and not a conversion of its own (#126).
    /// </para>
    /// </summary>
    public static int CoveredBytes(int bytes, int length) =>
        length <= TrackBytes
            ? bytes
            : (int)(((long)bytes * length + TrackBytes - 1) / TrackBytes);

    /// <summary>Byte 0 of sector <paramref name="sector"/> (1-based) after the 60-byte index gap.</summary>
    public static int SectorOffset(int sector) => IndexGapBytes + (sector - 1) * SectorBytes;

    /// <summary>The sector's payload: one rule, so a wrong byte names itself.</summary>
    public static byte Payload(int sector, int index) => (byte)((sector * 29 + index * 5) & 0xFF);

    /// <summary>
    /// A standard ST track, built from the datasheet's marks and the CRC. This is the literal a
    /// synthetic image is made of; the image loader (#123) supplies preserved tracks instead.
    /// </summary>
    public static byte[] StandardTrack(int track, int side, int sectors = SectorsPerTrack)
    {
        var bytes = new byte[TrackBytes];
        Array.Fill(bytes, Gap);

        for (int sector = 1; sector <= sectors; sector++)
        {
            int at = SectorOffset(sector);
            Array.Fill(bytes, Zero, at, 12);                      // the ID's 12 × $00 preamble

            int idam = at + 15;                                   // 3 × A1 then FE
            bytes[idam - 3] = Sync;
            bytes[idam - 2] = Sync;
            bytes[idam - 1] = Sync;
            bytes[idam] = Idam;
            bytes[idam + 1] = (byte)track;
            bytes[idam + 2] = (byte)side;
            bytes[idam + 3] = (byte)sector;
            bytes[idam + 4] = 0x02;                               // 512 bytes
            ushort crc = Crc16(bytes.AsSpan(idam - 3, 8));
            bytes[idam + 5] = (byte)(crc >> 8);
            bytes[idam + 6] = (byte)crc;

            Array.Fill(bytes, Zero, at + WindowOffsetInSector, 12); // the data field's 12 × $00 preamble

            int dam = at + DataMarkOffsetInSector;                 // 3 × A1 then FB
            bytes[dam - 3] = Sync;
            bytes[dam - 2] = Sync;
            bytes[dam - 1] = Sync;
            bytes[dam] = DataMark;
            for (int index = 0; index < DataBytes; index++)
            {
                bytes[dam + 1 + index] = Payload(sector, index);
            }

            crc = Crc16(bytes.AsSpan(dam - 3, 4 + DataBytes));
            bytes[dam + 1 + DataBytes] = (byte)(crc >> 8);
            bytes[dam + 2 + DataBytes] = (byte)crc;
        }

        return bytes;
    }

    /// <summary>
    /// The blocks those bytes carry: one pass over the stream for the <c>A1 A1 A1</c> runs and the
    /// marks they introduce, then the spans between them. A span of <see cref="Gap"/> and
    /// <see cref="Zero"/> bytes is a gap; anything else the model cannot name is
    /// <see cref="BlockKind.Unknown"/> — the splice's neighbours and a raw track's payload both land
    /// there, and neither is invented.
    /// </summary>
    public static ImmutableArray<Block> Describe(ReadOnlySpan<byte> bytes)
    {
        var blocks = ImmutableArray.CreateBuilder<Block>();
        int length = bytes.Length;
        if (length == 0)
        {
            return blocks.ToImmutable();
        }

        int byteTicks = (int)(RevolutionTicks / length);
        var marks = new List<(int Start, BlockKind Kind, int Sector, int Size, bool Deleted)>();

        for (int at = 0; at + 4 <= length; at++)
        {
            if (bytes[at] != Sync || bytes[at + 1] != Sync || bytes[at + 2] != Sync)
            {
                continue;
            }

            byte mark = bytes[at + 3];
            if (TrackLayoutSync.IsIdamMark(mark) && at + 10 <= length)
            {
                marks.Add((at, BlockKind.Idam, bytes[at + 6], bytes[at + 7], false));
            }
            else if (TrackLayoutSync.IsDataMark(mark) && at + 5 <= length)
            {
                marks.Add((at, BlockKind.Data, 0, 0, TrackLayoutSync.IsDeletedMark(mark)));
            }

            at += 2;   // the three sync bytes cannot start another run
        }

        // A data mark carries no sector of its own: it belongs to the ID field ahead of it on the
        // circle. A field whose data crosses the index (#494) is scanned before its own ID — the
        // data mark wraps to the track's start while the IDAM stays at the end — so the walk starts
        // with the sector and size of the track's last ID field. A linear track's first mark is its
        // first ID field and nothing changes for it.
        int sector = 0;
        int size = 2;
        for (int index = marks.Count - 1; index >= 0; index--)
        {
            if (marks[index].Kind == BlockKind.Idam)
            {
                sector = marks[index].Sector;
                size = marks[index].Size;
                break;
            }
        }

        var fields = new List<(int Start, BlockKind Kind, int Sector, int Size, bool Deleted)>(marks.Count);
        foreach (var run in marks)
        {
            if (run.Kind == BlockKind.Idam)
            {
                sector = run.Sector;
                size = run.Size;
                fields.Add(run);
                continue;
            }

            int dataBytes = 128 << (size & 3);
            if (run.Start + 4 + dataBytes + 2 <= length)
            {
                fields.Add((run.Start, run.Kind, sector, size, run.Deleted));
            }
        }

        int cursor = 0;
        foreach (var run in fields)
        {
            if (run.Start > cursor)
            {
                AddSpan(blocks, bytes, cursor, run.Start - cursor, byteTicks);
            }

            blocks.Add(new Block(BlockKind.Sync, run.Start, 3, run.Sector, byteTicks, BlockFlags.None));
            if (run.Kind == BlockKind.Idam)
            {
                blocks.Add(new Block(BlockKind.Idam, run.Start + 3, 1, run.Sector, byteTicks, BlockFlags.None));
                blocks.Add(new Block(BlockKind.IdField, run.Start + 4, 4, run.Sector, byteTicks, BlockFlags.None));
                blocks.Add(new Block(BlockKind.Crc, run.Start + 8, 2, run.Sector, byteTicks, BlockFlags.None));
                cursor = run.Start + 10;
            }
            else
            {
                int dataBytes = 128 << (run.Size & 3);
                var flags = run.Deleted ? BlockFlags.Deleted : BlockFlags.None;
                blocks.Add(new Block(BlockKind.Data, run.Start + 3, 1 + dataBytes, run.Sector, byteTicks, flags));
                blocks.Add(new Block(BlockKind.Crc, run.Start + 4 + dataBytes, 2, run.Sector, byteTicks, BlockFlags.None));
                cursor = run.Start + 6 + dataBytes;
            }
        }

        if (cursor < length)
        {
            AddSpan(blocks, bytes, cursor, length - cursor, byteTicks);
        }

        return blocks.ToImmutable();
    }

    /// <summary>
    /// Split a block list at two offsets and mark 1-byte <see cref="BlockKind.Splice"/> blocks there,
    /// the way §5.1 step 3 asks: the window's first and last bytes are where new data meets old, and
    /// their bit phase is not knowable. The bytes stay where they were; only the description gains a
    /// mark, and the spans' sum is unchanged.
    /// </summary>
    public static ImmutableArray<Block> MarkSplice(ImmutableArray<Block> blocks, int start, int end)
    {
        return Split(Split(blocks, start), end);
    }

    /// <summary>CRC-16/CCITT as the WD1772 computes it: poly $1021, init $FFFF, no final inversion.</summary>
    public static ushort Crc16(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte value in bytes)
        {
            crc ^= (ushort)(value << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    static void AddSpan(ImmutableArray<Block>.Builder blocks, ReadOnlySpan<byte> bytes, int start, int length, int byteTicks)
    {
        var span = bytes.Slice(start, length);
        bool gap = true;
        foreach (byte value in span)
        {
            // $4E is the formatter's gap, $00 the lock-up, and $FF the 11-sector row's one-byte
            // post-data gap (#123) — three fillers a track may legitimately carry between fields, so
            // naming them a gap is a reading of the bytes, not an invention. A raw track's payload
            // and a splice's neighbours are still Unknown.
            if (value != Gap && value != Zero && value != 0xFF)
            {
                gap = false;
                break;
            }
        }

        blocks.Add(new Block(gap ? BlockKind.Gap : BlockKind.Unknown, start, length, 0, byteTicks, BlockFlags.None));
    }

    static ImmutableArray<Block> Split(ImmutableArray<Block> blocks, int offset)
    {
        var result = ImmutableArray.CreateBuilder<Block>(blocks.Length + 2);
        foreach (var block in blocks)
        {
            if (offset < block.Start || offset >= block.Start + block.Length)
            {
                result.Add(block);
                continue;
            }

            int head = offset - block.Start;
            int tail = block.Length - head - 1;
            if (head > 0)
            {
                result.Add(block with { Length = head });
            }

            result.Add(new Block(BlockKind.Splice, offset, 1, block.Sector, block.ByteTicks, BlockFlags.WriteSplice));

            if (tail > 0)
            {
                result.Add(block with { Start = offset + 1, Length = tail });
            }
        }

        return result.ToImmutable();
    }
}

/// <summary>The kinds a block can be (#122, <c>design/disk-drive-model.md</c> §2.2).</summary>
public enum BlockKind
{
    Gap,
    Sync,
    Idam,
    IdField,
    Data,
    Crc,

    /// <summary>Where a write's new bytes meet the old: one byte at each end of the window.</summary>
    Splice,

    /// <summary>Bytes the description cannot name — a raw track's payload, or a splice's neighbours.</summary>
    Unknown
}

/// <summary>The per-block qualities the media carries and the view flags.</summary>
[Flags]
public enum BlockFlags
{
    None = 0,
    Fuzzy = 1,
    CrcError = 2,
    Rnf = 4,
    Deleted = 8,
    WriteSplice = 16,
    Synthetic = 32,
    VariableTime = 64
}

/// <summary>
/// One described range of a track. <see cref="ByteTicks"/> is the block's own cadence: the track's
/// for an untouched block, the FDC's 1 024 for one a sector write rewrote on a long track (§2.2's
/// local mixed rate). <see cref="Sector"/> is 0 outside an ID/data field.
/// </summary>
public readonly record struct Block(
    BlockKind Kind,
    int Start,
    int Length,
    int Sector,
    int ByteTicks,
    BlockFlags Flags,
    int ReadTicks = 0,
    ImmutableArray<ushort>? Timing = null);
/// <summary>Where a track's bytes came from: gap information dumped with the image, synthesised, or both.</summary>
public enum Provenance
{
    AsDumped,
    SynthesizedGaps,
    Mixed
}

/// <summary>
/// One track of one side, immutable and versioned (<c>design/disk-drive-model.md</c> §2.2, §3).
///
/// <para>
/// <b>The design's record, completed with the bytes it describes.</b> §2.2 writes
/// <c>TrackMap(Track, Side, Length, Blocks, Version)</c>; a block range is an address, so the record
/// also holds <see cref="Bytes"/> — otherwise nothing could answer the byte under the head. The
/// blocks are a description of those bytes (<see cref="DiskLayout.Describe"/>), so a write replaces a
/// range and re-describes, and the sector index can never disagree with the stream.
/// </para>
///
/// <para>
/// <b>The fuzzy mask is a byte per track byte, and null is the normal case</b> (§7, ruled 2026-11-29
/// on #67). A preserved <c>.stx</c> carries one mask byte per fuzzy sector byte in Steem's
/// convention — bit 1 = stable, and a read answers <c>(data &amp; mask) | (value &amp; ~mask)</c> —
/// so the map holds the stable bits and the <i>drive</i> supplies the value from its own state
/// (<see cref="Chips.DiskDrive.TrackByte"/>). Every synthesised track and every sector image is
/// null; a track that carries one answers five reads with five values while two runs of the same
/// schedule stay byte-identical.
/// </para>
/// </summary>
public sealed record TrackMap(
    int Track,
    int Side,
    int Length,
    ImmutableArray<byte> Bytes,
    ImmutableArray<Block> Blocks,
    ulong Version,
    ImmutableArray<byte>? Mask = null,
    bool Simple = false)
{
    /// <summary>One mask byte per track byte, or null when nothing on the track is fuzzy.</summary>
    public bool HasMask => Mask is { Length: > 0 };

    /// <summary>The byte at a circular offset — negative and past-the-end both wrap.</summary>
    public byte ByteAt(int offset) =>
        Length == 0 || Bytes.Length == 0 ? (byte)0 : Bytes[((offset % Length) + Length) % Length];

    /// <summary>How many sectors the stream actually carries — not a 9-sector constant.</summary>
    public int SectorCount => Blocks.Count(block => block.Kind == BlockKind.Idam && block.Sector > 0);

    /// <summary>No ID field at all: an unformatted track.</summary>
    public bool IsBlank => SectorCount == 0;

    /// <summary>A block's own bytes — the block read a host or the loader (#123) asks for.</summary>
    public ReadOnlySpan<byte> Span(Block block) => Bytes.AsSpan(block.Start, block.Length);

    /// <summary>The sector whose data field contains a byte position, or 0 in a gap.</summary>
    public int SectorUnderHead(int bytePosition)
    {
        foreach (var block in Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector > 0
                && bytePosition >= block.Start && bytePosition < block.Start + block.Length)
            {
                return block.Sector;
            }
        }

        return 0;
    }

    /// <summary>Where a sector's data field starts, or −1 when the stream does not carry it.</summary>
    public int DataFieldStart(int sector)
    {
        foreach (var block in Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector == sector && block.Length > 1)
            {
                return block.Start;
            }
        }

        return -1;
    }

    /// <summary>The sector's payload bytes, read off the stream; empty when there is no field.</summary>
    public ReadOnlySpan<byte> DataField(int sector)
    {
        foreach (var block in Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector == sector && block.Length > 1)
            {
                return Bytes.AsSpan(block.Start + 1, block.Length - 1);
            }
        }

        return ReadOnlySpan<byte>.Empty;
    }

    /// <summary>
    /// The FDC's Write Sector window for a sector: the 12 × $00 preamble plus the 3 × A1 run ahead of
    /// the data mark, through the first byte of the gap after the CRC. Null when the track does not
    /// carry that layout (a raw track has no window the FDC's write clock can land in; §5.2 rewrites
    /// the whole track instead).
    /// </summary>
    public (int Start, int End, bool Deleted)? WindowOf(int sector)
    {
        foreach (var block in Blocks)
        {
            if (block.Kind != BlockKind.Data || block.Sector != sector)
            {
                continue;
            }

            int start = block.Start - 15;
            int end = block.Start + block.Length + 2 + 1;
            if (start < 0 || end > Length)
            {
                return null;
            }

            return (start, end, (block.Flags & BlockFlags.Deleted) != 0);
        }

        return null;
    }
}

/// <summary>
/// The bytes of a disk, as a track map per side and track (<c>design/disk-drive-model.md</c> §2.2).
///
/// <para>
/// <b>In memory only.</b> The Machine has no file, path or stream (ADR 0016): the media holds the
/// bytes and the block descriptions, and the image formats, the write-back store and the
/// <c>.wpt</c> sidecar are <c>TheST.Emulator</c>'s (#123). What is here is the truth a write changes:
/// a sector write replaces a byte range in place, a raw track write normalises the track to 6 250
/// bytes, and both bump <see cref="Version"/> so a host caching a track can see the change.
/// </para>
///
/// <para>
/// <b>Two states, not one.</b> <see cref="Formatted"/> is a disk with an image; a media built by the
/// plain constructor has no track maps and <see cref="Blank"/> is true — that is
/// <i>DiskWithoutImage</i>, a cartridge that spins, has an index and reports blank tracks. <i>No
/// disk</i> is the drive with no media at all, and it rotates at nothing (`design/disk-path.md` §5's
/// correction, TEAC §12.2(1)).
/// </para>
/// </summary>
public sealed class DiskMedia
{
    readonly TrackMap?[,] _tracks;          // [side, track] — null = no map (sparse, or blank)

    public DiskMedia(
        int trackCount = 80,
        int sides = 2,
        int length = DiskLayout.TrackBytes,
        int maxTrack = 81,
        bool beyondDocumentedDrive = false,
        bool highDensity = false)
    {
        TrackCount = trackCount;
        Sides = sides;
        Length = length;
        MaxTrack = maxTrack;
        BeyondDocumentedDrive = beyondDocumentedDrive;
        HighDensity = highDensity;
        _tracks = new TrackMap?[sides, maxTrack + 1];
    }

    /// <summary>A disk with a synthetic standard image on every track: the check's and #124's fixture.</summary>
    public static DiskMedia Formatted(int trackCount = 80, int sides = 2, int sectors = DiskLayout.SectorsPerTrack)
    {
        var media = new DiskMedia(trackCount, sides);
        for (int side = 0; side < sides; side++)
        {
            for (int track = 0; track < trackCount; track++)
            {
                var bytes = DiskLayout.StandardTrack(track, side, sectors);
                media.SetTrack(new TrackMap(
                    track, side, bytes.Length, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), media.Version));
            }
        }

        return media;
    }

    /// <summary>The 80-track recording area of the standard 3.5" medium.</summary>
    public int TrackCount { get; }

    public int Sides { get; }

    /// <summary>6 250 nominal; a preserved track carries its own length on its map.</summary>
    public int Length { get; }

    /// <summary>The reachable position: 81 for the TEAC class, 83 for an image that declares it (§2.4).</summary>
    public int MaxTrack { get; }

    /// <summary>The 82/83 auto-raise, flagged rather than hidden (§2.4, ruled 2026-11-28).</summary>
    public bool BeyondDocumentedDrive { get; }

    public bool HighDensity { get; }

    /// <summary>The tab — a media property the end user sets and clears, never the file's mode (§5.3).</summary>
    public bool WriteProtected { get; private set; }

    /// <summary>Bumped on every write; the host caches a track by (track, side, version).</summary>
    public ulong Version { get; private set; }

    /// <summary>Whether the gaps are the image's or synthesised (<c>design/disk-path.md</c> §6.1).</summary>
    public Provenance Provenance { get; set; } = Provenance.SynthesizedGaps;

    /// <summary>No image: every track is absent, and a read sees an unformatted disk.</summary>
    public bool Blank
    {
        get
        {
            for (int side = 0; side < Sides; side++)
            {
                for (int track = 0; track <= MaxTrack; track++)
                {
                    if (_tracks[side, track] is not null)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    public MediaDescriptor Descriptor => new(
        TrackCount,
        MaxTrack,
        BeyondDocumentedDrive,
        Sides,
        Length,
        Blank,
        WriteProtected,
        HighDensity,
        Version);

    /// <summary>One track's map, or null when the media has none there (blank, or a sparse extra track).</summary>
    public TrackMap? GetTrack(int track, int side) =>
        track < 0 || track > MaxTrack || side < 0 || side >= Sides ? null : _tracks[side, track];

    /// <summary>The loader's (#123's) way in: one described track, from whichever container it read.</summary>
    public void SetTrack(TrackMap map)
    {
        if (map.Side < 0 || map.Side >= Sides || map.Track < 0 || map.Track > MaxTrack)
        {
            throw new ArgumentOutOfRangeException(nameof(map), "the track is outside the media's geometry");
        }

        _tracks[map.Side, map.Track] = map with { Version = Version };
    }

    /// <summary>The tab, set or cleared at runtime; the drive's <c>WPRT</c> and the snapshot follow.</summary>
    public void SetWriteProtected(bool value) => WriteProtected = value;

    /// <summary>A mount or an eject changes what the host's cache holds; the version is the signal.</summary>
    public void BumpVersion() => Version++;

    /// <summary>
    /// The in-memory half of a Write Sector: replace <paramref name="bytes"/> at
    /// <paramref name="start"/>, re-describe the track, mark the window's two splice bytes, clear the
    /// read-only flags the write gate overwrites, and bump the version (§5.1 steps 2–5). The file is
    /// #123's; this is what the file will be asked to hold.
    ///
    /// <para>
    /// <paramref name="windowBytes"/> is the window the gate <i>covers</i> when it is longer than the
    /// bytes supplied: on a track over 6 250 bytes the FDC's 32 µs clock covers
    /// <c>ceil(531 × Length / 6 250)</c> track bytes for its 531 bytes, so the last few keep their old
    /// content and the splice sits at the window's end — §5.1's local mixed rate, not a wrap.
    /// </para>
    /// </summary>
    public TrackMap Replace(int track, int side, int start, ReadOnlySpan<byte> bytes, int windowBytes = -1)
    {
        var map = GetTrack(track, side)
            ?? throw new InvalidOperationException($"no track map at track {track} side {side}");

        var data = map.Bytes.ToArray();
        for (int index = 0; index < bytes.Length; index++)
        {
            data[(((start + index) % map.Length) + map.Length) % map.Length] = bytes[index];
        }

        int covered = windowBytes < 0 ? bytes.Length : windowBytes;
        int end = (start + covered - 1) % map.Length;
        var blocks = Carry(map.Blocks, DiskLayout.Describe(data));
        blocks = ClearWritten(blocks, start, covered, map.Length);
        blocks = DiskLayout.MarkSplice(blocks, start, end);

        Version++;
        var next = new TrackMap(track, side, map.Length, data.ToImmutableArray(), blocks, Version, Simple: map.Simple);
        _tracks[side, track] = next;
        return next;
    }

    /// <summary>
    /// The in-memory half of a Write Track (§5.2): the whole circle, from index to index. The ST's
    /// 32 µs write clock lays down 6 250 bytes a revolution, so a longer stream is <b>truncated at the
    /// index</b> and the map becomes 6 250 bytes — the long-track feature is read-only, and that is
    /// the asymmetry in the write-back. The index gap's first bytes are marked unknown.
    /// </summary>
    public TrackMap ReplaceTrack(int track, int side, ReadOnlySpan<byte> bytes)
    {
        var previous = GetTrack(track, side);
        if (previous is null && (track < 0 || track > MaxTrack || side < 0 || side >= Sides))
        {
            throw new ArgumentOutOfRangeException(nameof(track), "the track is outside the media's geometry");
        }

        var data = new byte[Length];
        Array.Fill(data, DiskLayout.Gap);
        int copied = Math.Min(bytes.Length, Length);
        bytes[..copied].CopyTo(data);

        var blocks = DiskLayout.Describe(data);
        blocks = DiskLayout.MarkSplice(blocks, 0, copied > 0 ? copied - 1 : 0);
        if (copied < Length)
        {
            blocks = DiskLayout.MarkSplice(blocks, copied, copied);
        }

        Version++;
        var next = new TrackMap(track, side, Length, data.ToImmutableArray(), blocks, Version, Simple: previous?.Simple ?? false);
        _tracks[side, track] = next;
        return next;
    }

    /// <summary>
    /// A write changes bytes, not structure: every block the old description had at the same place
    /// keeps its qualities (a fuzzy mask, an FDC status, a mixed-rate cadence) unless the window covers
    /// it. Without this a sector write would erase the whole track's read-only features.
    /// </summary>
    static ImmutableArray<Block> Carry(ImmutableArray<Block> previous, ImmutableArray<Block> described)
    {
        var result = ImmutableArray.CreateBuilder<Block>(described.Length);
        foreach (var block in described)
        {
            Block kept = block;
            foreach (var old in previous)
            {
                if (old.Start == block.Start && old.Kind == block.Kind && old.Sector == block.Sector)
                {
                    kept = block with
                    {
                        Flags = block.Flags | old.Flags,
                        ByteTicks = old.ByteTicks,
                        ReadTicks = old.ReadTicks,
                        Timing = old.Timing
                    };
                    break;
                }
            }

            result.Add(kept);
        }

        return result.ToImmutable();
    }

    /// <summary>
    /// The written range's blocks lose their read-only qualities — the write gate overwrites them —
    /// and gain the FDC's own cadence: the sector write is 32 µs a byte whatever the track's length
    /// (§2.2's local mixed rate, §5.1 step 2). A block straddling the window keeps its flags; only a
    /// block wholly inside is certain to have been overwritten.
    /// </summary>
    static ImmutableArray<Block> ClearWritten(ImmutableArray<Block> blocks, int start, int count, int length)
    {
        int first = ((start % length) + length) % length;
        int last = (first + count - 1) % length;
        var result = ImmutableArray.CreateBuilder<Block>(blocks.Length);
        foreach (var block in blocks)
        {
            bool written = true;
            for (int offset = block.Start; offset < block.Start + block.Length; offset++)
            {
                int position = offset % length;
                bool inside = first <= last
                    ? position >= first && position <= last
                    : position >= first || position <= last;
                if (!inside)
                {
                    written = false;
                    break;
                }
            }

            result.Add(written
                ? block with
                {
                    Flags = block.Flags & ~(BlockFlags.Fuzzy | BlockFlags.Rnf | BlockFlags.CrcError | BlockFlags.VariableTime),
                    ByteTicks = DiskLayout.ByteTicks,
                    ReadTicks = 0,
                    Timing = null
                }
                : block);
        }

        return result.ToImmutable();
    }
}

/// <summary>What a view needs to know about the media without holding it (§3).</summary>
public readonly record struct MediaDescriptor(
    int TrackCount,
    int MaxTrack,
    bool BeyondDocumentedDrive,
    int Sides,
    int Length,
    bool Blank,
    bool WriteProtected,
    bool HighDensity,
    ulong Version);
