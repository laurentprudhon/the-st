using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// A <c>.stx</c> writer: the whole media as a Pasti file, which is what a raw write's copy-on-write
/// leaves (<c>design/disk-drive-model.md</c> §5.3; <c>design/disk-loader.md</c> §8).
///
/// <para>
/// <b>Every track becomes a track image plus its sector descriptors.</b> A Track Map already holds
/// the bytes and their description, so the writer walks the description: one sector block per ID
/// field, its payload taken from the data field the description found, <c>bitPosition</c> = the byte
/// just after the IDAM's <c>$FE</c> × 8 (the convention Hatari's own note records: "BitPosition in
/// STX seems to point just after the IDAM $FE"), and the track image is the map's bytes with their
/// own length — 6 283 stays 6 283. The round trip is therefore byte-exact by construction, which is
/// what <c>check-loader</c> asserts.
/// </para>
///
/// <para>
/// <b>The descriptor's qualities are carried, not dropped.</b> A data block's whole-sector
/// <c>ReadTime</c> becomes the descriptor's <c>ReadTime = ReadTicks / 32</c>; a fuzzy descriptor's
/// mask slice is copied from <see cref="TrackMap.Mask"/> at its matched data field into the track's
/// fuzzy block after the descriptors, with <c>fuzzyCount</c> the total bytes emitted; the RNF bit is
/// written from <see cref="BlockFlags.Rnf"/> or a missing data field, and an RNF descriptor emits no
/// payload. A <b>simple</b> track (flag bit 0 clear) stays simple: no descriptors, flags 0, and the
/// <c>N × 512</c> payloads directly in logical sector order.
/// </para>
///
/// <para>
/// <b>A sector with no data field is written as record-not-found rather than invented.</b> The
/// loader refuses nothing here; the writer names what the stream carries and leaves the rest absent,
/// so a synthesised track and a preserved one take the same path.
/// </para>
/// </summary>
public static class StxWriter
{
    const int FileHeaderBytes = 16;
    const int TrackHeaderBytes = 16;
    const int SectorHeaderBytes = 16;

    const int TrackFlagSectorBlocks = 1 << 0;
    const int TrackFlagImage = 1 << 6;

    const int SectorFlagVariableTime = 1 << 0;
    const int SectorFlagRnf = 1 << 4;
    const int SectorFlagDeleted = 1 << 5;
    const int SectorFlagCrc = 1 << 3;
    const int SectorFlagFuzzy = 1 << 7;

    /// <summary>Write the media as a Pasti image at <paramref name="path"/>; the path is the host's.</summary>
    public static void Write(DiskMedia media, string path)
    {
        File.WriteAllBytes(path, Encode(media));
    }

    /// <summary>The image's bytes — the same layout a reader parses, so a test can round-trip in memory.</summary>
    public static byte[] Encode(DiskMedia media)
    {
        var tracks = new List<(int Track, int Side, TrackMap Map)>();
        for (int track = 0; track <= media.MaxTrack; track++)
        {
            for (int side = 0; side < media.Sides; side++)
            {
                if (media.GetTrack(track, side) is { } map)
                {
                    tracks.Add((track, side, map));
                }
            }
        }

        if (tracks.Count > byte.MaxValue)
        {
            throw new InvalidOperationException($"{tracks.Count} track blocks do not fit Pasti's one-byte count");
        }

        var bodies = tracks.Select(entry => Body(entry.Map)).ToList();

        var bytes = new List<byte>();
        bytes.AddRange("RSY\0"u8.ToArray());
        Add16(bytes, 3);                       // version
        Add16(bytes, 0x0001);                  // the Atari imaging tool
        Add16(bytes, 0);
        bytes.Add((byte)bodies.Count);
        bytes.Add(2);                          // revision 2: the per-16-byte table is the modern one
        Add32(bytes, 0);

        for (int index = 0; index < tracks.Count; index++)
        {
            var (track, side, map) = tracks[index];
            var (body, fuzzyCount) = bodies[index];
            Add32(bytes, (uint)(TrackHeaderBytes + body.Length));
            Add32(bytes, (uint)fuzzyCount);
            Add16(bytes, (ushort)SectorCount(map));
            Add16(bytes, (ushort)(map.Simple ? 0 : TrackFlagSectorBlocks | TrackFlagImage));
            Add16(bytes, (ushort)map.Length);
            bytes.Add((byte)(track | (side << 7)));
            bytes.Add(0);
            bytes.AddRange(body);
        }

        return bytes.ToArray();
    }

    static int SectorCount(TrackMap map) =>
        map.Blocks.Count(block => block.Kind == BlockKind.Idam && block.Sector > 0);

    static (byte[] Body, int FuzzyCount) Body(TrackMap map)
    {
        if (map.Simple)
        {
            int count = map.SectorCount;
            var simple = new List<byte>(count * DiskLayout.DataBytes);
            for (int sector = 1; sector <= count; sector++)
            {
                var payload = TrackAssembler.Payload(map, sector);
                simple.AddRange(payload.Length == DiskLayout.DataBytes
                    ? payload.ToArray()
                    : new byte[DiskLayout.DataBytes]);
            }

            return (simple.ToArray(), 0);
        }

        int length = map.Length;
        var ids = map.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector > 0).ToList();

        long trackData = 2L + length;          // the image's own 2-byte length word, then the image
        var descriptors = new List<byte>(ids.Count * SectorHeaderBytes);
        var payloads = new List<byte>();
        var fuzzyMask = new List<byte>();
        var timingData = new List<byte>();

        foreach (var id in ids)
        {
            int sector = id.Sector;
            var field = map.Blocks.FirstOrDefault(
                block => block.Kind == BlockKind.IdField && block.Start == id.Start + 1 && block.Length == 4);
            if (field.Length != 4)
            {
                field = map.Blocks.FirstOrDefault(
                    block => block.Kind == BlockKind.IdField && block.Sector == sector && block.Length == 4);
            }

            if (field.Length != 4)
            {
                continue;                      // an IDAM with no field: the stream does not carry one
            }

            int sizeCode = map.Bytes[field.Start + 3];
            int size = 128 << (sizeCode & 0x03);
            int bitPosition = (id.Start + 1) * 8;
            var data = DataBlockFor(map.Blocks, sector, bitPosition, length);
            bool dataPresent = data is { Length: > 1 } block && block.Start + 1 + size <= length;
            BlockFlags flags = id.Flags | (data?.Flags ?? BlockFlags.None);
            bool rnf = (flags & BlockFlags.Rnf) != 0 || !dataPresent;
            bool hasData = !rnf && dataPresent;

            long dataOffset = 0;
            if (hasData)
            {
                dataOffset = trackData + payloads.Count;
                payloads.AddRange(map.Bytes.AsSpan(data!.Value.Start + 1, size).ToArray());
            }

            bool fuzzy = false;
            if ((flags & BlockFlags.Fuzzy) != 0 && map.Mask is { Length: > 0 } mask)
            {
                fuzzy = true;
                if (hasData)
                {
                    int start = data!.Value.Start + 1;
                    for (int index = 0; index < size; index++)
                    {
                        int at = start + index;
                        fuzzyMask.Add(at < mask.Length ? mask[at] : TrackAssembler.Stable);
                    }
                }
                else
                {
                    for (int index = 0; index < size; index++)
                    {
                        fuzzyMask.Add(TrackAssembler.Stable);
                    }
                }
            }

            var timingTable = hasData ? data!.Value.Timing : null;
            bool variable = hasData && ((flags & BlockFlags.VariableTime) != 0 || timingTable is { Length: > 0 });
            if (variable)
            {
                int entries = Math.Max(0, size / 16);
                if (timingTable is { Length: > 0 } table && table.Length >= entries)
                {
                    for (int entry = 0; entry < entries; entry++)
                    {
                        AddBE16(timingData, table[entry]);
                    }
                }
                else
                {
                    // A variable-time flag with no table: emit the nominal 0x7f row rather than a
                    // flag with a short or missing table.
                    for (int entry = 0; entry < entries; entry++)
                    {
                        AddBE16(timingData, 0x007f);
                    }
                }
            }

            int status = 0;
            if (rnf)
            {
                status |= SectorFlagRnf;
            }

            if ((flags & BlockFlags.Deleted) != 0)
            {
                status |= SectorFlagDeleted;
            }

            if ((flags & BlockFlags.CrcError) != 0)
            {
                status |= SectorFlagCrc;
            }

            if (fuzzy)
            {
                status |= SectorFlagFuzzy;
            }

            if (variable)
            {
                status |= SectorFlagVariableTime;
            }

            int readTime = hasData && data!.Value.ReadTicks > 0 ? data.Value.ReadTicks / 32 : 0;
            ushort crc = field.Start + 5 < length
                ? (ushort)((map.Bytes[field.Start + 4] << 8) | map.Bytes[field.Start + 5])
                : DiskLayout.Crc16(map.Bytes.AsSpan(Math.Max(0, id.Start - 3), 8));

            Add32(descriptors, (uint)dataOffset);
            Add16(descriptors, (ushort)Math.Min(bitPosition, ushort.MaxValue));
            Add16(descriptors, (ushort)readTime);
            descriptors.Add(map.Bytes[field.Start]);
            descriptors.Add(map.Bytes[field.Start + 1]);
            descriptors.Add(map.Bytes[field.Start + 2]);
            descriptors.Add((byte)sizeCode);
            descriptors.Add((byte)(crc >> 8));
            descriptors.Add((byte)crc);
            descriptors.Add((byte)status);
            descriptors.Add(0);
        }

        var body = new List<byte>(descriptors.Count + fuzzyMask.Count + 2 + length + payloads.Count + 4 + timingData.Count);
        body.AddRange(descriptors);
        body.AddRange(fuzzyMask);
        Add16(body, (ushort)length);           // the track image's size, little-endian
        body.AddRange(map.Bytes.AsSpan(0, length).ToArray());
        body.AddRange(payloads);
        if (timingData.Count > 0)
        {
            Add16(body, 5);                    // TimingFlags: the real files carry 5
            Add16(body, 4 + timingData.Count); // TimingSize: the whole record including this 4-byte header
            body.AddRange(timingData);
        }

        return (body.ToArray(), fuzzyMask.Count);
    }

    /// <summary>
    /// The data field a descriptor names, by the same positional rule the reader uses (#344): the
    /// nearest data block of the same sector to the byte 43 past the ID's <c>$FE</c>, circularly.
    /// </summary>
    static Block? DataBlockFor(ImmutableArray<Block> blocks, int sector, int bitPosition, int length)
    {
        int expected = (bitPosition / 8) + 43;
        Block? nearest = null;
        int best = int.MaxValue;
        foreach (var block in blocks)
        {
            if (block.Kind != BlockKind.Data || block.Sector != sector)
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

    static void Add16(List<byte> bytes, int value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
    }

    static void AddBE16(List<byte> bytes, int value)
    {
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }

    static void Add32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }
}
