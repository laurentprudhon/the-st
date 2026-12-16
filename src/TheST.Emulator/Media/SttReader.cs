using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.stt</c> reader — STEEM's track container (<c>design/disk-loader.md</c> §5.5).
///
/// <para>
/// <b>A 14-byte header and a per-track offset table, then one record a track.</b> The header is
/// <c>"STEM"</c>, version 1, flags, all-track flags (bit 0 must be set), track count (≤ 86), sides;
/// then, per side and per track, a 4-byte offset and a 2-byte length (<c>diskman.cpp:6691-6731</c>;
/// every field native little-endian, which is what <c>FREAD</c> does there). A track record is
/// <c>"TRCK"</c> + a data-flags word, then either a <b>sector section</b> (an offset, flags, a count,
/// then 10 bytes a sector: ID track/side/sector/size, two CRC bytes, the payload's 16-bit offset at
/// +6 and length at +8) or a <b>raw section</b> (an offset, flags, the byte stream's offset and
/// length), or both (<c>floppy_disk.cpp:475-528</c> and <c>561-603</c>; descriptor layout
/// <c>floppy_disk.cpp:333-347</c> and <c>499-520</c>).
/// </para>
///
/// <para>
/// <b>Same mapping as <c>.stx</c> where the field exists, and the fields it lacks stay absent.</b>
/// <c>.stt</c> has no fuzzy mask, no timing record and no per-sector FDC status, so every track is
/// <c>fuzzy: none</c>, <c>timing: nominal</c>, <c>fdc-status: recomputed</c> — and the loader does
/// not synthesise the missing status from bytes it can see (the ruled rule: never repair a preserved
/// track). A raw section is the track; a sector section alone is laid down by the per-spt table.
/// </para>
/// </summary>
internal static class SttReader
{
    public const int HeaderBytes = 14;
    public const int TrackRecordHeaderBytes = 6;

    const int DataFlagSectors = 1 << 0;
    const int DataFlagRaw = 1 << 1;

    readonly record struct TrackEntry(int Track, int Side, long Offset, int Length);

    readonly record struct SectorEntry(int Track, int Side, int Sector, int SizeCode, int Crc, long Offset, int Length);

    public static ImageBuild Read(byte[] bytes)
    {
        if (bytes.Length < HeaderBytes)
        {
            throw new ImageLoadException($"STEEM: the file is {bytes.Length} bytes, shorter than its 14-byte header");
        }

        int version = U16(bytes, 4);
        int allTrackFlags = U16(bytes, 8);
        int trackCount = U16(bytes, 10);
        int sides = U16(bytes, 12);

        if (version != 1)
        {
            throw new ImageLoadException($"STEEM: version {version} is not the only one this reader knows (1)");
        }

        if ((allTrackFlags & DataFlagSectors) == 0)
        {
            throw new ImageLoadException($"STEEM: the all-track flags word is ${allTrackFlags:X4}, without the sector-section bit");
        }

        if (trackCount is < 1 or > 86)
        {
            throw new ImageLoadException($"STEEM: the header declares {trackCount} tracks, outside 1..86");
        }

        if (sides is < 1 or > 2)
        {
            throw new ImageLoadException($"STEEM: the header declares {sides} sides");
        }

        long at = HeaderBytes;
        long tableBytes = (long)sides * trackCount * 6;
        if (at + tableBytes > bytes.Length)
        {
            throw new ImageLoadException($"STEEM: the {sides} × {trackCount} track table needs {tableBytes:N0} bytes and the file holds {bytes.Length - at:N0}");
        }

        var entries = new List<TrackEntry>();
        for (int side = 0; side < sides; side++)
        {
            for (int track = 0; track < trackCount; track++)
            {
                long offset = U32(bytes, at);
                int length = U16(bytes, at + 4);
                at += 6;
                if (offset != 0)
                {
                    entries.Add(new TrackEntry(track, side, offset, length));
                }
            }
        }

        var build = new ImageBuild
        {
            Format = ImageFormat.Stt,
            Geometry = new ImageGeometry(
                Tracks: trackCount,
                Sides: sides,
                SectorsPerTrack: 0,
                BytesPerSector: DiskLayout.DataBytes,
                TrackLength: DiskFormat.DoubleDensityLength,
                HighDensity: false,
                FirstTrack: 0,
                MaxTrack: Math.Max(81, trackCount - 1),
                BeyondDocumentedDrive: trackCount > 80),
            Provenance = new ImageProvenance(
                GapSource.Synthetic,
                FdcStatusSource.Recomputed,
                FuzzySource.None,
                TimingSource.Nominal,
                GeometrySource.Declared,
                OriginalProvenance.Unknown)
        };

        if (build.Geometry.BeyondDocumentedDrive)
        {
            build.Flags.Add($"extra tracks: {trackCount} declared, the reach raised to {build.Geometry.MaxTrack}");
        }

        bool anyRaw = false;
        bool anySynthetic = false;
        int highestSectors = 0;
        int longestTrack = 0;
        int longestMap = 0;

        foreach (var entry in entries)
        {
            if (entry.Offset + TrackRecordHeaderBytes > bytes.Length)
            {
                throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s record starts past the file");
            }

            if (bytes[entry.Offset] != (byte)'T' || bytes[entry.Offset + 1] != (byte)'R'
                || bytes[entry.Offset + 2] != (byte)'C' || bytes[entry.Offset + 3] != (byte)'K')
            {
                throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s record does not start with TRCK");
            }

            int dataFlags = U16(bytes, entry.Offset + 4);
            long cursor = entry.Offset + TrackRecordHeaderBytes;
            var sectors = new List<SectorEntry>();
            long rawOffset = -1;
            int rawLength = 0;

            if ((dataFlags & DataFlagSectors) != 0)
            {
                if (cursor + 6 > bytes.Length)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s sector section header runs past the file");
                }

                cursor += 2;                                   // the section's own offset
                cursor += 2;                                   // its flags
                int count = U16(bytes, cursor);
                cursor += 2;

                if (cursor + ((long)count * 10) > bytes.Length)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s {count} sector entries run past the file");
                }

                for (int index = 0; index < count; index++)
                {
                    var sector = new SectorEntry(
                        Track: bytes[cursor],
                        Side: bytes[cursor + 1],
                        Sector: bytes[cursor + 2],
                        SizeCode: bytes[cursor + 3],
                        Crc: (bytes[cursor + 4] << 8) | bytes[cursor + 5],
                        Offset: U16(bytes, cursor + 6),
                        Length: U16(bytes, cursor + 8));
                    sectors.Add(sector);
                    cursor += 10;
                }

                highestSectors = Math.Max(highestSectors, count);
            }

            if ((dataFlags & DataFlagRaw) != 0)
            {
                if (cursor + 8 > bytes.Length)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s raw section header runs past the file");
                }

                cursor += 2;                                   // the section's own offset
                cursor += 2;                                   // its flags
                rawOffset = entry.Offset + U16(bytes, cursor);
                rawLength = U16(bytes, cursor + 2);
            }

            TrackMap map;
            if (rawOffset >= 0)
            {
                if (rawLength == 0)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s raw section declares a length of zero");
                }

                if (rawOffset + rawLength > bytes.Length)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side}'s raw section runs past the file");
                }

                map = TrackAssembler.FromImage(
                    entry.Track, entry.Side, bytes.AsSpan((int)rawOffset, rawLength), rawLength);
                anyRaw = true;
                longestTrack = Math.Max(longestTrack, rawLength);
            }
            else
            {
                if (sectors.Count == 0)
                {
                    throw new ImageLoadException($"STEEM: track {entry.Track} side {entry.Side} has neither a raw section nor a sector");
                }

                var layout = SectorLayout(sectors.Count);
                var trackBytes = new byte[layout.TrackLength];
                Array.Fill(trackBytes, DiskLayout.Gap);
                for (int slot = 0; slot < sectors.Count; slot++)
                {
                    var sector = sectors[slot];
                    int expected = 128 << Math.Min(sector.SizeCode, 7);
                    if (sector.SizeCode < 8 && sector.Length != expected)
                    {
                        build.Flags.Add(
                            $"sector {sector.Sector} on track {entry.Track} side {entry.Side}: descriptor length {sector.Length} disagrees with size code {sector.SizeCode} ({expected}) — payload written as {sector.Length} bytes (Steem's BytesPerSector = SectorLen)");
                    }

                    if (sector.Track != entry.Track || sector.Side != entry.Side)
                    {
                        build.Flags.Add(
                            $"sector {sector.Sector} on track {entry.Track} side {entry.Side} carries ID track {sector.Track} side {sector.Side}");
                    }

                    var payload = new byte[Math.Max(0, sector.Length)];
                    long source = entry.Offset + sector.Offset;
                    if (payload.Length > 0 && source >= 0 && source < bytes.Length)
                    {
                        int available = (int)Math.Min(payload.Length, bytes.Length - source);
                        Array.Copy(bytes, source, payload, 0, available);
                    }

                    int slotAt = DiskFormat.SlotOffset(layout, slot);
                    int fieldBytes = layout.LockUpBytes + 3 + 1 + 4 + 2 + 22 + 12 + 3 + 1 + payload.Length + 2
                                     + (layout.Compressed ? 1 : 0);
                    if (slotAt < 0 || slotAt + fieldBytes > trackBytes.Length)
                    {
                        throw new ImageLoadException(
                            $"STEEM: track {entry.Track} side {entry.Side}'s sector {sector.Sector} field ({fieldBytes:N0} bytes at slot {slot}) does not fit its {trackBytes.Length:N0}-byte track");
                    }

                    DiskFormat.WriteField(trackBytes, slotAt, sector.Track, sector.Side, sector.Sector, payload, layout,
                        sector.SizeCode, sector.Crc);
                }

                map = new TrackMap(entry.Track, entry.Side, trackBytes.Length, trackBytes.ToImmutableArray(),
                    DiskLayout.Describe(trackBytes), 0);
                anySynthetic = true;
            }

            build.Tracks.Add(map);
            longestMap = Math.Max(longestMap, map.Length);

            foreach (var sector in sectors)
            {
                long offset = entry.Offset + sector.Offset;
                long mirror = -1;
                if (rawOffset >= 0)
                {
                    int field = TrackAssembler.DataFieldStart(map.Blocks, sector.Sector);
                    bool inside = offset >= rawOffset && offset + sector.Length <= rawOffset + rawLength;
                    if (field >= 0 && !inside)
                    {
                        mirror = rawOffset + field + 1;
                    }
                }

                build.Sites.Add(new SectorSite(
                    entry.Track, entry.Side, sector.Sector, offset, sector.Length, mirror));
            }
        }

        build.ImageTracks = anyRaw ? build.Tracks.Count : 0;
        build.SyntheticTracks = anySynthetic ? build.Tracks.Count : 0;
        build.Geometry = build.Geometry with
        {
            SectorsPerTrack = Math.Max(highestSectors, 9),
            TrackLength = Math.Max(longestMap, Math.Max(longestTrack, DiskFormat.DoubleDensityLength)),
            HighDensity = highestSectors >= 18
        };
        build.Provenance = build.Provenance with
        {
            Gaps = anyRaw && anySynthetic ? GapSource.Mixed : anyRaw ? GapSource.AsDumped : GapSource.Synthetic
        };

        if (longestTrack > DiskFormat.DoubleDensityLength)
        {
            build.Flags.Add($"long track: a raw track of {longestTrack:N0} bytes");
        }

        return build;
    }

    /// <summary>
    /// The physical row a sector section is laid down with (<c>diskman.cpp</c>): the per-spt row
    /// when one exists, else Steem's default placement — 60-byte index gap, 614-byte records, a
    /// 6 250-byte track when the fields fit and a longer track when they do not.
    /// </summary>
    static DiskFormat.Layout SectorLayout(int count)
    {
        if (DiskFormat.Of(count, highDensity: false) is { } row)
        {
            return row;
        }

        const int indexGap = 60;
        const int recordLength = 614;
        int end = indexGap + (count * recordLength);
        int trackLength = end <= DiskLayout.TrackBytes ? DiskLayout.TrackBytes : end;
        return new DiskFormat.Layout(count, recordLength, indexGap, trackLength);
    }

    static int U16(byte[] bytes, long at) => bytes[at] | (bytes[at + 1] << 8);

    static long U32(byte[] bytes, long at) =>
        (uint)(bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16) | (bytes[at + 3] << 24));
}
