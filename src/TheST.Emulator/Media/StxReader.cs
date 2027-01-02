using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.stx</c> reader — Pasti, track by track (<c>design/disk-loader.md</c> §5.4).
///
/// <para>
/// <b>A file header, a track descriptor, the sector descriptors, the fuzzy mask, the track data</b>
/// (<c>hatari/src/floppies/stx.c</c>, <c>STX_BuildStruct</c> from line 989; every multi-byte field
/// little-endian, the ID's CRC big-endian). File header 16 bytes: <c>"RSY\0"</c>, version 3, imaging
/// tool, reserved, track count, revision, reserved. Track 16 bytes: record size, fuzzy count, sector
/// count, track flags, <c>MFMSize</c>, track number (bits 0–6 track, bit 7 side), record type. Sector
/// 16 bytes: data offset, bit position, read time, the six ID bytes, FDC flags, reserved.
/// </para>
///
/// <para>
/// <b>Three shapes a track can take, and all three are in the wild.</b> A track with an image (flag
/// bit 6) is read as dumped: its bytes are the image, its length is the stored image size
/// (<c>TrackImageSize</c>; <c>MFMSize</c> only when that field is zero), and its gaps are its own
/// (<c>gaps: as-dumped</c>). A producer may store an image shorter than <c>MFMSize</c> — Speedball 2
/// stores 6 227 bytes on track 0 where it declares 6 248, and fourteen other tracks one byte short —
/// and that stored size is the track's own length (Hatari's <c>TrackSize = TrackImageSize</c>), not
/// a truncation. A 6 283-byte track stays 6 283 — the cadence #128/#129 built follows the map's own
/// length. A sector-only track with descriptors (flag bit 0) is placed by
/// <see cref="DiskFormat"/>'s row for its own sector count — Steem's rule, <c>disk_stx.cpp:53-88</c>:
/// <c>PostIndexGap() + RecordLength() × i</c> — with its IDs, CRC/RNF/deleted status, fuzzy mask,
/// sector sizes and track length still the image's. And a <b>simple</b> track (bit 0 clear, which the
/// format defines as "SectorsCount sectors of 512 bytes and no descriptors") is what Hatari's
/// <c>STX_BuildSectorsSimple</c> (line 1270) reconstructs: sectors numbered 1..N at
/// <c>GAP1 + GAP2 + 4</c> and <c>RAW_SECTOR_512</c> a step, no flags at all. Measured on the real
/// images this reader was proved against (#123): Dungeon Master is 79 simple tracks of ten sectors,
/// and Pang and Theme Park Mystery each carry blank sector-only tracks with no image — a blank track
/// is representable (the media simply has no map there), so it loads flagged rather than refusing the
/// disk around it.
/// </para>
///
/// <para>
/// <b><c>ReadTime</c> and the revision-2 table</b> — the whole-sector time is applied to the data
/// bytes of the sector it names (#338, lifting the 2026-11-29 ruling after Xenon II's CopyLock
/// measured it; Steem SSE <c>disk_stx.cpp:124-125</c> and Hatari <c>stx.c:1634-1693</c> both apply
/// it). The revision-2 per-16-byte table is parsed at the record's end (after the track image and
/// the sector payloads, <c>stx.c:1152-1190</c>), attached to the matched data block
/// (<see cref="Block.Timing"/>, <see cref="BlockFlags.VariableTime"/>) and applied by the FDC clock
/// with Hatari's formula (<c>stx.c:1664-1684</c>; owner ruling 2026-12-16, #360). Revision 0 (and
/// any non-2 revision) uses Hatari's fixed <c>TimingDataDefault</c> table.
/// </para>
/// </summary>
internal static class StxReader
{
    public const int FileHeaderBytes = 16;
    public const int TrackHeaderBytes = 16;
    public const int SectorHeaderBytes = 16;

    const int TrackFlagSectorBlocks = 1 << 0;
    const int TrackFlagImage = 1 << 6;
    const int TrackFlagImageSync = 1 << 7;

    const int SectorFlagVariableTime = 1 << 0;
    const int SectorFlagCrc = 1 << 3;
    const int SectorFlagRnf = 1 << 4;
    const int SectorFlagDeleted = 1 << 5;
    const int SectorFlagFuzzy = 1 << 7;

    /// <summary>Hatari's <c>TimingDataDefault</c> (<c>stx.c:77-82</c>), for non-revision-2 files.</summary>
    static readonly ushort[] DefaultTiming =
    [
        0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f,
        0x0085, 0x0085, 0x0085, 0x0085, 0x0085, 0x0085, 0x0085, 0x0085,
        0x0079, 0x0079, 0x0079, 0x0079, 0x0079, 0x0079, 0x0079, 0x0079,
        0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f, 0x007f
    ];

    /// <summary>One parsed sector descriptor, the six fields that decide a block's qualities.</summary>
    readonly record struct Descriptor(
        long DataOffset,
        int BitPosition,
        int ReadTime,
        int IdTrack,
        int IdSide,
        int IdSector,
        int IdSize,
        int IdCrc,
        int FdcStatus)
    {
        public int SectorSize => 128 << (IdSize & 0x03);

        public BlockFlags Flags
        {
            get
            {
                var flags = BlockFlags.None;
                if ((FdcStatus & SectorFlagFuzzy) != 0)
                {
                    flags |= BlockFlags.Fuzzy;
                }

                if ((FdcStatus & SectorFlagDeleted) != 0)
                {
                    flags |= BlockFlags.Deleted;
                }

                if ((FdcStatus & SectorFlagRnf) != 0)
                {
                    flags |= BlockFlags.Rnf;
                }

                if ((FdcStatus & SectorFlagCrc) != 0)
                {
                    flags |= BlockFlags.CrcError;
                }

                return flags;
            }
        }

        public bool VariableTime => (FdcStatus & SectorFlagVariableTime) != 0;

        public bool HasData => (FdcStatus & SectorFlagRnf) == 0;
    }

    /// <summary>One parsed track block.</summary>
    sealed class TrackBlock
    {
        public required int Index { get; init; }

        public required int Track { get; init; }

        public required int Side { get; init; }

        public required int Flags { get; init; }

        public required int MfmSize { get; init; }

        public required int SectorCount { get; init; }

        public required long FuzzyStart { get; init; }

        public required int FuzzySize { get; init; }

        public required long TrackData { get; init; }

        public required ImmutableArray<Descriptor> Sectors { get; init; }

        /// <summary>Per-descriptor revision-2 timing table (raw file units), or null for a descriptor without one.</summary>
        public required ushort[]?[] Timings { get; init; }

        public bool HasImage => (Flags & TrackFlagImage) != 0;

        public bool HasImageSync => (Flags & TrackFlagImageSync) != 0;

        /// <summary>Flag bit 0: the track carries sector descriptors. Clear = simple 512-byte sectors.</summary>
        public bool HasDescriptors => (Flags & TrackFlagSectorBlocks) != 0;
    }

    public static ImageBuild Read(byte[] bytes)
    {
        if (bytes.Length < FileHeaderBytes)
        {
            throw new ImageLoadException($"Pasti: the file is {bytes.Length} bytes, shorter than its 16-byte header");
        }

        int version = U16(bytes, 4);
        if (version != 3)
        {
            throw new ImageLoadException($"Pasti: version {version} is not the only supported one (3)");
        }

        // The header's fields after the tool and the reserved word: one byte of track count at 10 and
        // one of revision at 11 (STX_MAIN_STRUCT, read by STX_BuildStruct). The revision is not 0 or 2
        // in every file in the wild — Dungeon Master's is $CC — so it is carried, not tested.
        int trackCount = bytes[10];
        int revision = bytes[11];
        if (trackCount == 0)
        {
            throw new ImageLoadException("Pasti: the header declares no track block");
        }

        var blocks = new List<TrackBlock>(trackCount);
        long at = FileHeaderBytes;
        for (int index = 0; index < trackCount; index++)
        {
            if (at + TrackHeaderBytes > bytes.Length)
            {
                throw new ImageLoadException($"Pasti: track block {index} runs past the end of the file");
            }

            long recordStart = at;
            long blockSize = (long)U32(bytes, at);
            long fuzzySize = U32(bytes, at + 4);
            int sectorCount = U16(bytes, at + 8);
            int flags = U16(bytes, at + 10);
            int mfmSize = U16(bytes, at + 12);
            int trackNumber = bytes[at + 14];

            if (blockSize < TrackHeaderBytes)
            {
                throw new ImageLoadException($"Pasti: track block {index} declares {blockSize} bytes, shorter than its own 16-byte header");
            }

            if (recordStart + blockSize > bytes.Length)
            {
                throw new ImageLoadException($"Pasti: track block {index} runs past the end of the file ({blockSize:N0} bytes from {recordStart:N0}, the file is {bytes.Length:N0})");
            }

            at += TrackHeaderBytes;

            bool descriptors = (flags & TrackFlagSectorBlocks) != 0;
            long descriptorBytes = descriptors ? (long)sectorCount * SectorHeaderBytes : 0;
            if (at + descriptorBytes + fuzzySize > recordStart + blockSize)
            {
                throw new ImageLoadException(
                    $"Pasti: track block {index}'s {sectorCount} sector descriptors and {fuzzySize} fuzzy bytes run past its own {blockSize} bytes");
            }

            var sectors = ImmutableArray.CreateBuilder<Descriptor>(descriptors ? sectorCount : 0);
            for (int sector = 0; descriptors && sector < sectorCount; sector++)
            {
                long d = at + ((long)sector * SectorHeaderBytes);
                sectors.Add(new Descriptor(
                    DataOffset: U32(bytes, d),
                    BitPosition: U16(bytes, d + 4),
                    ReadTime: U16(bytes, d + 6),
                    IdTrack: bytes[d + 8],
                    IdSide: bytes[d + 9],
                    IdSector: bytes[d + 10],
                    IdSize: bytes[d + 11],
                    IdCrc: (bytes[d + 12] << 8) | bytes[d + 13],
                    FdcStatus: bytes[d + 14]));
            }

            // The descriptor table (when the track has one), then the fuzzy table, then the payloads:
            // Steem's LoadTrack skips `fuzzyCount` bytes before pStxTrackData on every track, simple
            // ones included (`disk_stx.cpp:190-193`). A simple track has no descriptors, so its
            // fuzzyCount bytes sit between the track header and the 512-byte sectors.
            long fuzzyStart = at + descriptorBytes;
            long trackData = fuzzyStart + fuzzySize;
            var sectorArray = sectors.ToImmutable();
            var timings = ParseTimings(bytes, revision, flags, blockSize, recordStart, trackData,
                imageSize: TrackImageSize(bytes, flags, trackData, recordStart + blockSize),
                sectorArray);

            blocks.Add(new TrackBlock
            {
                Index = index,
                Track = trackNumber & 0x7F,
                Side = (trackNumber >> 7) & 0x01,
                Flags = flags,
                MfmSize = mfmSize,
                SectorCount = sectorCount,
                FuzzyStart = fuzzyStart,
                FuzzySize = (int)fuzzySize,
                TrackData = trackData,
                Sectors = sectorArray,
                Timings = timings
            });

            at = recordStart + blockSize;
        }

        return Assemble(bytes, blocks, revision);
    }

    static ImageBuild Assemble(byte[] bytes, List<TrackBlock> blocks, int revision)
    {
        int sides = 1 + blocks.Max(block => block.Side);
        int highestTrack = blocks.Max(block => block.Track);
        int firstSpt = blocks.FirstOrDefault(block => block.SectorCount > 0)?.SectorCount ?? 9;
        int firstLength = blocks.Select(block => block.MfmSize).FirstOrDefault(size => size > 0);
        if (firstLength == 0)
        {
            firstLength = DiskFormat.DoubleDensityLength;
        }

        var build = new ImageBuild
        {
            Format = ImageFormat.Stx,
            Geometry = new ImageGeometry(
                Tracks: highestTrack + 1,
                Sides: sides,
                SectorsPerTrack: firstSpt,
                BytesPerSector: DiskLayout.DataBytes,
                TrackLength: firstLength,
                HighDensity: firstSpt >= 18,

                FirstTrack: 0,
                MaxTrack: Math.Max(81, highestTrack),
                BeyondDocumentedDrive: highestTrack > 79),
            Provenance = new ImageProvenance(
                GapSource.Synthetic,
                FdcStatusSource.FromImage,
                FuzzySource.None,
                TimingSource.Declared,
                GeometrySource.Declared,
                OriginalProvenance.Unknown)
        };

        int geometryLength = firstLength;

        bool anyImage = false;
        bool anySynthetic = false;
        bool anyFuzzy = false;
        bool anyVariableTiming = false;
        bool anyLongTrack = false;
        bool anySimple = false;
        int blanks = 0;

        foreach (var block in blocks)
        {
            if (!block.HasImage && block.SectorCount == 0)
            {
                blanks++;
                continue;                      // an unformatted track: no map, which the media represents
            }

            bool highDensity = block.MfmSize > DiskFormat.DoubleDensityLength;
            TrackMap map;
            if (block.HasImage)
            {
                map = ReadImageTrack(bytes, block, highDensity, build);
                anyImage = true;
                if (block.MfmSize > DiskFormat.DoubleDensityLength)
                {
                    anyLongTrack = true;
                }
            }
            else if (block.HasDescriptors)
            {
                map = ReadSectorTrack(bytes, block, highDensity);
                anySynthetic = true;
                geometryLength = Math.Max(geometryLength, map.Length);
            }
            else
            {
                map = ReadSimpleTrack(bytes, block, highDensity);
                anySynthetic = true;
                anySimple = true;
                geometryLength = Math.Max(geometryLength, map.Length);
            }

            if (block.Sectors.Any(sector => (sector.FdcStatus & SectorFlagFuzzy) != 0))
            {
                anyFuzzy = true;
            }

            if (block.Sectors.Any(sector => sector.VariableTime && sector.HasData))
            {
                anyVariableTiming = true;
            }

            RecordSites(bytes, block, map, build);

            build.Tracks.Add(map);
        }

        build.ImageTracks = anyImage ? build.Tracks.Count : 0;
        build.SyntheticTracks = anyImage ? 0 : build.Tracks.Count;
        build.Geometry = build.Geometry with { TrackLength = geometryLength };

        build.Provenance = build.Provenance with
        {
            Gaps = anyImage && anySynthetic ? GapSource.Mixed : anyImage ? GapSource.AsDumped : GapSource.Synthetic,
            Fuzzy = anyFuzzy ? FuzzySource.Mask : FuzzySource.None
        };

        if (anyLongTrack)
        {
            build.Flags.Add("long track: a track longer than 6 250 bytes — its map keeps the length and the cadence follows it");
        }

        if (build.PlacedFields > 0)
        {
            build.Flags.Add($"{build.PlacedFields} field(s) placed from the descriptors at bitPosition: the image's sync runs are not byte-aligned (the producer's $14 + A1 A1)");
        }

        if (build.PatchedFields > 0)
        {
            build.Flags.Add($"{build.PatchedFields} sector payload(s) taken from the descriptors: the image and the descriptor disagreed at the data field");
        }

        if (anySimple)
        {
            build.Flags.Add("simple tracks: a track with 512-byte sectors and no descriptors (flag bit 0 clear), laid down by the per-spt row");
        }

        build.BlankTracks = blanks;
        if (blanks > 0)
        {
            build.Flags.Add($"{blanks} blank track(s): no image and no sector — the media has no map there");
        }

        if (anyVariableTiming)
        {
            build.Flags.Add("timing: a revision-2 per-16-byte table is applied to the sector it names");
        }

        if (revision is not (0 or 2))
        {
            build.Flags.Add($"revision ${revision:X2}: not 0 or 2, carried as the file states it");
        }

        if (build.Geometry.BeyondDocumentedDrive)
        {
            build.Flags.Add($"extra tracks: to {highestTrack}, the reach raised to {build.Geometry.MaxTrack}");
        }

        return build;
    }

    /// <summary>
    /// A track image: what the controller's Read Track returns, gaps and all.
    ///
    /// <para>
    /// <b>The descriptor is the authority for where a sector is and what it holds; the image is the
    /// authority for everything else.</b> A real producer writes images whose <c>A1 A1 A1</c> runs are
    /// not byte-aligned — Captain Blood's and Turrican's carry two-byte runs behind a <c>$14</c>, so a
    /// scan for the three sync bytes finds no field at all, while every descriptor's
    /// <c>bitPosition</c> still tiles the standard layout exactly (146, 760, 1 374 …). Hatari never
    /// meets the problem because it reads a sector from <c>trackData + dataOffset</c> and never scans
    /// the image. So this reader does the same: a sector the image carries is kept as dumped (and the
    /// descriptor's payload wins if the two disagree, flagged), and a sector the image's sync run
    /// hides is <i>placed</i> at <c>bitPosition/8 − 16</c> with its ID and payload from the
    /// descriptor, flagged. Nothing is recomputed over a preserved field; what is written is the
    /// file's own address and the file's own bytes.
    /// </para>
    /// </summary>
    static TrackMap ReadImageTrack(byte[] bytes, TrackBlock block, bool highDensity, ImageBuild build)
    {
        if (block.TrackData + 2 > bytes.Length)
        {
            throw new ImageLoadException($"Pasti: track {block.Track} side {block.Side}'s image header runs past the file");
        }

        long imageStart = block.TrackData + (block.HasImageSync ? 4 : 2);
        int imageSize = block.HasImageSync ? U16(bytes, block.TrackData + 2) : U16(bytes, block.TrackData);

        // The stored image size is the payload length Hatari reads (TrackSize = TrackImageSize);
        // MfmSize is the declared track length and may be larger — a producer can store a shorter
        // image and that is not a truncation. Read the stored size, never MfmSize, or the span
        // swallows the bytes after the image (the payloads or the timing record).
        int length = imageSize > 0 ? imageSize : block.MfmSize;
        if (length == 0)
        {
            throw new ImageLoadException($"Pasti: track {block.Track} side {block.Side} declares a track length of zero");
        }

        if (imageStart + length > bytes.Length)
        {
            throw new ImageLoadException(
                $"Pasti: track {block.Track} side {block.Side}'s image is {length:N0} bytes from {imageStart:N0}, past the file's {bytes.Length:N0}");
        }

        var data = bytes.AsSpan((int)imageStart, length).ToArray();
        var blocks = DiskLayout.Describe(data);
        bool changed = false;
        int placed = 0;
        int patched = 0;

        // A field's size is the nominal one when the track's count has no row (a 5- or 7-sector
        // protection track): the descriptor's own dataOffset still says where the payload is, so the
        // placement needs a template, not a geometry row.
        var layout = DiskFormat.Of(Math.Max(block.SectorCount, 1), highDensity) ?? DiskFormat.Of(9, false)!.Value;

        foreach (var descriptor in block.Sectors)
        {
            if (!descriptor.HasData || descriptor.IdSector <= 0)
            {
                continue;
            }

            int size = descriptor.SectorSize;
            var payload = PayloadOf(bytes, block, descriptor);
            int field = DataBlockFor(blocks, descriptor, length)?.Start ?? -1;

            if (field >= 3 && field + 3 + size <= length)
            {
                if (!data.AsSpan(field + 1, size).SequenceEqual(payload.AsSpan(0, size)))
                {
                    payload.AsSpan(0, size).CopyTo(data.AsSpan(field + 1));
                    ushort crc = DiskLayout.Crc16(data.AsSpan(field - 3, 4 + size));
                    data[field + 1 + size] = (byte)(crc >> 8);
                    data[field + 2 + size] = (byte)crc;
                    patched++;
                    changed = true;
                }

                continue;
            }

            // No byte-aligned field: place the sector where the descriptor says its ID is. The ID's
            // position is "just after the $FE", so the field's first byte is 16 back — the 12-byte
            // lock-up, the A1 run and the mark. The track is a circle: a field may cross the index
            // (#494 — Xenon II disk 2 track 0 holds sector 1 at bit 50 152 of a 6 295-byte image,
            // its data field in the first 532 bytes), so its bytes wrap around the track's end.
            int start = ((descriptor.BitPosition / 8) - 16) % length;
            if (start < 0)
            {
                start += length;
            }

            int fieldBytes = DiskFormat.FieldBytes(layout, payload.Length);
            if (fieldBytes <= length)
            {
                // The descriptor's ID size byte is the field's own (a placed 1024-byte sector says 3;
                // the default 2 left Lemmings' sectors 512 bytes wide to the FDC, #702).
                int sizeCode = descriptor.IdSize & 0x03;
                if (start + fieldBytes <= length)
                {
                    DiskFormat.WriteField(data, start, descriptor.IdTrack, descriptor.IdSide, descriptor.IdSector, payload, layout, sizeCode);
                }
                else
                {
                    DiskFormat.WriteFieldCircular(data, start, descriptor.IdTrack, descriptor.IdSide, descriptor.IdSector, payload, layout, sizeCode);
                }

                placed++;
                changed = true;
            }
        }

        if (changed)
        {
            blocks = DiskLayout.Describe(data);
            build.PatchedFields += patched;
            build.PlacedFields += placed;
        }

        var mask = BuildMask(bytes, block, blocks, length);

        foreach (var descriptor in block.Sectors)
        {
            if (descriptor.Flags == BlockFlags.None || descriptor.IdSector <= 0)
            {
                continue;
            }

            var idBlock = IdBlockFor(blocks, descriptor, length);
            var dataBlock = DataBlockFor(blocks, descriptor, length);
            if (idBlock is null && dataBlock is null)
            {
                continue;
            }

            blocks = TrackAssembler.Annotate(
                blocks,
                descriptor.IdSector,
                descriptor.Flags,
                idBlock?.Start ?? -1,
                dataBlock?.Start ?? -1);
        }

        blocks = AttachReadTicks(blocks, block.Sectors, length);
        blocks = AttachTimings(blocks, block.Sectors, block.Timings, length);

        return new TrackMap(block.Track, block.Side, length, data.ToImmutableArray(), blocks, 0, mask);
    }

    /// <summary>
    /// A <b>simple</b> track: "SectorsCount sectors of 512 bytes and no descriptors". Hatari's
    /// <c>STX_BuildSectorsSimple</c> numbers them 1..N and puts them on the standard layout, so this
    /// is the sector-only path with the descriptors built rather than read — and no fuzzy mask and no
    /// status, because the format carries neither for this shape.
    /// </summary>
    static TrackMap ReadSimpleTrack(byte[] bytes, TrackBlock block, bool highDensity)
    {
        var layout = DiskFormat.Of(block.SectorCount, highDensity)
            ?? throw new ImageLoadException(
                $"Pasti: track {block.Track} side {block.Side}'s simple section declares {block.SectorCount} sectors, which has no layout row");

        if (block.TrackData + ((long)block.SectorCount * DiskLayout.DataBytes) > bytes.Length)
        {
            throw new ImageLoadException(
                $"Pasti: track {block.Track} side {block.Side}'s {block.SectorCount} simple sectors run past the file");
        }

        return TrackAssembler.Synthetic(block.Track, block.Side, layout, sector =>
        {
            var payload = new byte[DiskLayout.DataBytes];
            Array.Copy(bytes, block.TrackData + ((sector - 1) * DiskLayout.DataBytes), payload, 0, DiskLayout.DataBytes);
            return payload;
        }) with { Simple = true };
    }

    /// <summary>
    /// A sector-only track: the same per-spt table a <c>.st</c> uses, with the descriptors' own IDs.
    /// Steem's placement is the descriptor's index (<c>disk_stx.cpp:53-88</c>); §5.4's table names
    /// <c>bitPosition</c>, and the two agree because a producer stores the descriptors in the track's
    /// order — which the check asserts rather than assumes.
    /// </summary>
    static TrackMap ReadSectorTrack(byte[] bytes, TrackBlock block, bool highDensity)
    {
        int sectorCount = block.Sectors.Length;
        if (sectorCount == 0)
        {
            throw new ImageLoadException(
                $"Pasti: track {block.Track} side {block.Side} has neither a track image nor a sector — nothing to lay down");
        }

        var layout = DiskFormat.Of(sectorCount, highDensity)
            ?? throw new ImageLoadException($"Pasti: track {block.Track} side {block.Side} declares {sectorCount} sectors, which has no layout row");

        // A sector-only track lays its sectors down in the table's one-slot-per-sector-number order,
        // so two descriptors with the same ID have no second field to own. Refused with its reason
        // rather than silently keeping only the last payload (#344); duplicate IDs are a track-image
        // shape (Steem names Chimera 0.79.8 and Dungeon Master 0.0), where the descriptor positions
        // keep the two fields distinct.
        var ids = new HashSet<int>();
        foreach (var descriptor in block.Sectors)
        {
            if (descriptor.IdSector > 0 && !ids.Add(descriptor.IdSector))
            {
                throw new ImageLoadException(
                    $"Pasti: track {block.Track} side {block.Side}'s sector-only descriptors repeat sector {descriptor.IdSector} — the synthetic layout has one slot per sector number and cannot hold two descriptors with the same ID");
            }
        }

        // Each descriptor is the authority for the ID field at its slot: the producer stores the
        // descriptors in the track's physical order, so slot i carries descriptor i's own track,
        // side, sector number, size code and payload. Numbering the slots 1..N instead drops an ID
        // that is not in 1..N and invents one that is (Dungeon Master's track 0 holds sector 247
        // where slot 8 would be — #757: the game's Floprd 0xF7 answered RNF and the protection
        // rejected the disk).
        var track = new byte[layout.TrackLength];
        Array.Fill(track, DiskLayout.Gap);
        for (int slot = 0; slot < sectorCount; slot++)
        {
            var descriptor = block.Sectors[slot];
            if (descriptor.IdSector <= 0)
            {
                continue;
            }

            var payload = PayloadOf(bytes, block, descriptor);
            DiskFormat.WriteField(
                track,
                DiskFormat.SlotOffset(layout, slot),
                descriptor.IdTrack,
                descriptor.IdSide,
                descriptor.IdSector,
                payload,
                layout,
                descriptor.IdSize & 0x03);
        }

        var map = new TrackMap(block.Track, block.Side, track.Length, track.ToImmutableArray(), DiskLayout.Describe(track), 0);

        var blocks = map.Blocks;
        var mask = BuildMask(bytes, block, blocks, map.Length);

        foreach (var descriptor in block.Sectors)
        {
            if (descriptor.Flags == BlockFlags.None || descriptor.IdSector <= 0)
            {
                continue;
            }

            var idBlock = IdBlockFor(blocks, descriptor, map.Length);
            var dataBlock = DataBlockFor(blocks, descriptor, map.Length);
            if (idBlock is null && dataBlock is null)
            {
                continue;
            }

            blocks = TrackAssembler.Annotate(
                blocks,
                descriptor.IdSector,
                descriptor.Flags,
                idBlock?.Start ?? -1,
                dataBlock?.Start ?? -1);
        }

        blocks = AttachReadTicks(blocks, block.Sectors, map.Length);
        blocks = AttachTimings(blocks, block.Sectors, block.Timings, map.Length);

        return map with { Blocks = blocks, Mask = mask };
    }

    /// <summary>
    /// The data field a descriptor names. A real image's field sits 43 bytes after the bit position
    /// (the 4-byte ID, its CRC and the 22 + 12 + 3 gap bytes), and a duplicate ID's two descriptors
    /// are told apart by that position; a unique ID falls back to its one data block.
    /// </summary>
    static Block? DataBlockFor(ImmutableArray<Block> blocks, in Descriptor descriptor, int length) =>
        NearestBlock(blocks, BlockKind.Data, descriptor.IdSector, (descriptor.BitPosition / 8) + 43, length);

    /// <summary>
    /// The ID field a descriptor names: its <c>bitPosition</c> is the byte just after the <c>$FE</c>,
    /// so the IDAM block starts one byte earlier. The same circular distance rule as the data field
    /// keeps a duplicate ID's two ID blocks apart.
    /// </summary>
    static Block? IdBlockFor(ImmutableArray<Block> blocks, in Descriptor descriptor, int length) =>
        NearestBlock(blocks, BlockKind.Idam, descriptor.IdSector, (descriptor.BitPosition / 8) - 1, length);

    static Block? NearestBlock(
        ImmutableArray<Block> blocks,
        BlockKind kind,
        int sector,
        int expected,
        int length)
    {
        Block? nearest = null;
        int best = int.MaxValue;

        foreach (var block in blocks)
        {
            if (block.Kind != kind || block.Sector != sector)
            {
                continue;
            }

            int distance = Math.Abs(block.Start - expected);
            if (length > 0)
            {
                distance %= length;
                distance = Math.Min(distance, length - distance);
            }

            if (distance < best)
            {
                best = distance;
                nearest = block;
            }
        }

        return nearest;
    }

    /// <summary>
    /// Carry each descriptor's declared whole-sector read time onto the data block it names, in
    /// machine ticks (1 µs = 32 ticks at the 32 MHz master). A zero stays zero — the track's own
    /// cadence — and the descriptor is matched by position so duplicate sector IDs do not collide.
    /// </summary>
    static ImmutableArray<Block> AttachReadTicks(ImmutableArray<Block> blocks, ImmutableArray<Descriptor> descriptors, int length)
    {
        var ticks = new Dictionary<int, int>();
        foreach (var descriptor in descriptors)
        {
            if (!descriptor.HasData || descriptor.IdSector <= 0 || descriptor.ReadTime <= 0)
            {
                continue;
            }

            if (DataBlockFor(blocks, descriptor, length) is { } block)
            {
                ticks[block.Start] = descriptor.ReadTime * 32;
            }
        }

        if (ticks.Count == 0)
        {
            return blocks;
        }

        var annotated = ImmutableArray.CreateBuilder<Block>(blocks.Length);
        foreach (var block in blocks)
        {
            annotated.Add(block.Kind == BlockKind.Data && ticks.TryGetValue(block.Start, out int readTicks)
                ? block with { ReadTicks = readTicks }
                : block);
        }

        return annotated.ToImmutable();
    }

    /// <summary>
    /// Attach each descriptor's revision-2 timing table to the data block it names (the positional
    /// #344 rule), and set <see cref="BlockFlags.VariableTime"/> on that block so a writer knows the
    /// descriptor's bit 0 even when the table is absent.
    /// </summary>
    static ImmutableArray<Block> AttachTimings(
        ImmutableArray<Block> blocks,
        ImmutableArray<Descriptor> descriptors,
        ushort[]?[] tables,
        int length)
    {
        var attached = new Dictionary<int, ushort[]?>();
        for (int index = 0; index < descriptors.Length; index++)
        {
            var descriptor = descriptors[index];
            if (!descriptor.HasData || !descriptor.VariableTime || descriptor.IdSector <= 0)
            {
                continue;
            }

            if (DataBlockFor(blocks, descriptor, length) is { } block)
            {
                attached[block.Start] = index < tables.Length ? tables[index] : null;
            }
        }

        if (attached.Count == 0)
        {
            return blocks;
        }

        var annotated = ImmutableArray.CreateBuilder<Block>(blocks.Length);
        foreach (var block in blocks)
        {
            if (block.Kind == BlockKind.Data && attached.TryGetValue(block.Start, out var table))
            {
                annotated.Add(block with
                {
                    Flags = block.Flags | BlockFlags.VariableTime,
                    Timing = table is { Length: > 0 } ? table.ToImmutableArray() : block.Timing
                });
            }
            else
            {
                annotated.Add(block);
            }
        }

        return annotated.ToImmutable();
    }

    static byte[] PayloadOf(byte[] bytes, TrackBlock block, in Descriptor descriptor)
    {
        int size = descriptor.SectorSize;
        var payload = new byte[size];
        long source = block.TrackData + descriptor.DataOffset;
        if (descriptor.HasData && source >= 0 && source + size <= bytes.Length)
        {
            Array.Copy(bytes, source, payload, 0, size);
        }

        return payload;
    }

    /// <summary>
    /// The fuzzy mask, Steem's convention: one byte per fuzzy sector byte, in descriptor order, into
    /// the data field the description places. <c>$FF</c> everywhere else — every bit stable — and
    /// null when the track declares no fuzzy sector at all, which is the normal case.
    /// </summary>
    static ImmutableArray<byte>? BuildMask(byte[] bytes, TrackBlock block, ImmutableArray<Block> blocks, int length)
    {
        if (block.FuzzySize == 0 || length <= 0)
        {
            return null;
        }

        var mask = new byte[length];
        Array.Fill(mask, TrackAssembler.Stable);

        long source = block.FuzzyStart;
        bool any = false;
        foreach (var descriptor in block.Sectors)
        {
            if ((descriptor.FdcStatus & SectorFlagFuzzy) == 0)
            {
                continue;
            }

            // Steem's pointer rule (`disk_stx.cpp:118-122`): the fuzzy table advances by the
            // descriptor's own sector size for every earlier fuzzy descriptor, whether or not it
            // has a data field — an RNF+fuzzy descriptor still owns its slice of the table. Only a
            // descriptor with data has somewhere to copy its mask bytes to.
            int size = descriptor.SectorSize;
            if (descriptor.HasData && descriptor.IdSector > 0)
            {
                int at = DataBlockFor(blocks, descriptor, length)?.Start ?? -1;
                if (at >= 0 && source + size <= bytes.Length)
                {
                    int start = at + 1;
                    int count = Math.Min(size, Math.Min(length - start, bytes.Length - (int)source));
                    if (count > 0)
                    {
                        Array.Copy(bytes, source, mask, start, count);
                        any = true;
                    }
                }
            }

            source += size;
        }

        return any ? mask.ToImmutableArray() : null;
    }

    /// <summary>
    /// The track image's byte size at the track-data start, or 0 when the block carries no image.
    /// The 4-byte sync form stores the image size at <c>+2</c> (Hatari <c>STX_BuildStruct</c>,
    /// <c>stx.c:1100-1114</c>).
    /// </summary>
    static int TrackImageSize(byte[] bytes, int flags, long trackData, long recordEnd)
    {
        if ((flags & TrackFlagImage) == 0)
        {
            return 0;
        }

        bool sync = (flags & TrackFlagImageSync) != 0;
        long header = sync ? 4 : 2;
        if (trackData + header > recordEnd)
        {
            return 0;
        }

        return U16(bytes, trackData + (sync ? 2 : 0));
    }

    /// <summary>
    /// The optional timing record at the track's end (<c>hatari/src/floppies/stx.c:1152-1190</c>):
    /// <c>max(trackData + max(DataOffset + SectorSize), afterImage)</c>, then for revision 2
    /// <c>TimingFlags</c> (u16 LE), <c>TimingSize</c> (u16 LE, the whole record including its 4-byte
    /// header) and, in descriptor order, two big-endian bytes per 16 data bytes for every descriptor
    /// with data and the variable-time flag. Non-revision-2 files get Hatari's fixed
    /// <see cref="DefaultTiming"/> table. Every read is bounded by the block's own record; a
    /// truncated record is refused with its reason.
    /// </summary>
    static ushort[]?[] ParseTimings(
        byte[] bytes,
        int revision,
        int flags,
        long blockSize,
        long recordStart,
        long trackData,
        int imageSize,
        ImmutableArray<Descriptor> sectors)
    {
        var tables = new ushort[]?[sectors.Length];
        bool any = false;
        foreach (var descriptor in sectors)
        {
            if (descriptor.HasData && descriptor.VariableTime)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return tables;
        }

        if (revision != 2)
        {
            for (int index = 0; index < sectors.Length; index++)
            {
                var descriptor = sectors[index];
                if (!descriptor.HasData || !descriptor.VariableTime)
                {
                    continue;
                }

                int entries = descriptor.SectorSize / 16;
                var table = new ushort[entries];
                for (int entry = 0; entry < entries; entry++)
                {
                    table[entry] = DefaultTiming[entry % DefaultTiming.Length];
                }

                tables[index] = table;
            }

            return tables;
        }

        long maxEnd = 0;
        foreach (var descriptor in sectors)
        {
            if (descriptor.HasData)
            {
                maxEnd = Math.Max(maxEnd, descriptor.DataOffset + descriptor.SectorSize);
            }
        }

        bool hasImage = (flags & TrackFlagImage) != 0;
        int header = (flags & TrackFlagImageSync) != 0 ? 4 : 2;
        long afterImage = hasImage ? trackData + header + imageSize : trackData;
        long timingStart = Math.Max(trackData + maxEnd, afterImage);
        long recordEnd = recordStart + blockSize;
        if (timingStart + 4 > recordEnd)
        {
            throw new ImageLoadException(
                $"Pasti: a track block's revision-2 timing record starts at {timingStart:N0}, past its own {blockSize:N0}-byte record");
        }

        int timingFlags = U16(bytes, timingStart);
        _ = timingFlags;
        int timingSize = U16(bytes, timingStart + 2);
        long timingEnd = timingStart + timingSize;
        if (timingSize < 4 || timingEnd > recordEnd)
        {
            throw new ImageLoadException(
                $"Pasti: a track block's timing record declares {timingSize:N0} bytes and its record ends at {recordEnd:N0}");
        }

        long cursor = timingStart + 4;
        for (int index = 0; index < sectors.Length; index++)
        {
            var descriptor = sectors[index];
            if (!descriptor.HasData || !descriptor.VariableTime)
            {
                continue;
            }

            int entries = descriptor.SectorSize / 16;
            int bytesNeeded = entries * 2;
            if (cursor + bytesNeeded > timingEnd || cursor + bytesNeeded > recordEnd)
            {
                throw new ImageLoadException(
                    $"Pasti: a track block's revision-2 timing table for sector {descriptor.IdSector} needs {bytesNeeded:N0} bytes and the record holds {Math.Max(0, timingEnd - cursor):N0}");
            }

            var table = new ushort[entries];
            for (int entry = 0; entry < entries; entry++)
            {
                long at = cursor + (entry * 2);
                table[entry] = (ushort)((bytes[at] << 8) | bytes[at + 1]);
            }

            tables[index] = table;
            cursor += bytesNeeded;
        }

        return tables;
    }

    static int U16(byte[] bytes, long at) => bytes[at] | (bytes[at + 1] << 8);
    static long U32(byte[] bytes, long at) =>
        (uint)(bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24));

    /// <summary>Where a track image sits in the file, or (start = -1) when the block has none.</summary>
    static (long Start, int Size) Region(byte[] bytes, TrackBlock block)
    {
        if (!block.HasImage || block.TrackData + 2 > bytes.Length)
        {
            return (-1, 0);
        }

        long start = block.TrackData + (block.HasImageSync ? 4 : 2);
        int size = block.HasImageSync ? U16(bytes, block.TrackData + 2) : U16(bytes, block.TrackData);
        return (start, size);
    }

    /// <summary>
    /// The store's sites: a sector's payload as the file addresses it, and the same payload's place
    /// inside the track image when the two are different bytes — a write patches both, so the file
    /// never holds two versions of one sector.
    /// </summary>
    static void RecordSites(byte[] bytes, TrackBlock block, TrackMap map, ImageBuild build)
    {
        if (!block.HasDescriptors && !block.HasImage && block.SectorCount > 0)
        {
            // A simple track's payloads are the 512-byte blocks themselves.
            for (int sector = 1; sector <= block.SectorCount; sector++)
            {
                long offset = block.TrackData + ((long)(sector - 1) * DiskLayout.DataBytes);
                build.Sites.Add(new SectorSite(block.Track, block.Side, sector, offset, DiskLayout.DataBytes));
            }

            return;
        }

        var (regionStart, regionSize) = Region(bytes, block);

        foreach (var descriptor in block.Sectors)
        {
            int size = descriptor.SectorSize;
            long offset = block.TrackData + descriptor.DataOffset;
            long mirror = -1;

            if (regionStart >= 0)
            {
                int field = DataBlockFor(map.Blocks, descriptor, map.Length)?.Start ?? -1;
                long fieldAt = regionStart + field + 1;
                bool insideImage = offset >= regionStart && offset + size <= regionStart + regionSize;
                if (field >= 0 && !insideImage && fieldAt + size <= regionStart + regionSize)
                {
                    mirror = fieldAt;
                }
            }

            build.Sites.Add(new SectorSite(block.Track, block.Side, descriptor.IdSector, offset, size, mirror));
        }
    }
}
