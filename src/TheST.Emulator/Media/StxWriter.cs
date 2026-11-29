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
            var body = bodies[index];
            Add32(bytes, (uint)(TrackHeaderBytes + body.Length));
            Add32(bytes, 0);                   // fuzzy count — the writer emits no mask
            Add16(bytes, (ushort)SectorCount(map));
            Add16(bytes, (ushort)(TrackFlagSectorBlocks | TrackFlagImage));
            Add16(bytes, (ushort)map.Length);
            bytes.Add((byte)(track | (side << 7)));
            bytes.Add(0);
            bytes.AddRange(body);
        }

        return bytes.ToArray();
    }

    static int SectorCount(TrackMap map) =>
        map.Blocks.Count(block => block.Kind == BlockKind.Idam && block.Sector > 0);

    static byte[] Body(TrackMap map)
    {
        int length = map.Length;
        var ids = map.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector > 0).ToList();

        long trackData = 2L + length;          // the image's own 2-byte length word, then the image
        var descriptors = new List<byte>(ids.Count * SectorHeaderBytes);
        var payloads = new List<byte>();

        foreach (var id in ids)
        {
            int sector = id.Sector;
            var field = map.Blocks.FirstOrDefault(block => block.Kind == BlockKind.IdField && block.Sector == sector);
            if (field.Length != 4)
            {
                continue;                      // an IDAM with no field: the stream does not carry one
            }

            int sizeCode = map.Bytes[field.Start + 3];
            int size = 128 << (sizeCode & 0x03);
            int dataStart = TrackAssembler.DataFieldStart(map.Blocks, sector);
            bool hasData = dataStart >= 0 && dataStart + 1 + size <= map.Length;

            long dataOffset = 0;
            if (hasData)
            {
                dataOffset = trackData + payloads.Count;
                payloads.AddRange(map.Bytes.AsSpan(dataStart + 1, size).ToArray());
            }

            int status = 0;
            if (!hasData)
            {
                status |= SectorFlagRnf;
            }

            if ((id.Flags & BlockFlags.Deleted) != 0)
            {
                status |= SectorFlagDeleted;
            }

            if ((id.Flags & BlockFlags.CrcError) != 0)
            {
                status |= SectorFlagCrc;
            }

            if ((id.Flags & BlockFlags.Fuzzy) != 0)
            {
                status |= SectorFlagFuzzy;
            }

            int idam = id.Start;               // the IDAM's $FE; the field just after it is the ID
            int bitPosition = (idam + 1) * 8;

            Add32(descriptors, (uint)dataOffset);
            Add16(descriptors, (ushort)Math.Min(bitPosition, ushort.MaxValue));
            Add16(descriptors, 0);             // ReadTime: 0 means the standard 32 µs a byte
            descriptors.Add(map.Bytes[field.Start]);
            descriptors.Add(map.Bytes[field.Start + 1]);
            descriptors.Add(map.Bytes[field.Start + 2]);
            descriptors.Add((byte)sizeCode);
            ushort crc = DiskLayout.Crc16(map.Bytes.AsSpan(Math.Max(0, idam - 3), 8));
            descriptors.Add((byte)(crc >> 8));
            descriptors.Add((byte)crc);
            descriptors.Add((byte)status);
            descriptors.Add(0);
        }

        var body = new List<byte>(descriptors.Count + 2 + length + payloads.Count);
        body.AddRange(descriptors);
        Add16(body, (ushort)length);           // the track image's size, little-endian
        body.AddRange(map.Bytes.AsSpan(0, length).ToArray());
        body.AddRange(payloads);
        return body.ToArray();
    }

    static void Add16(List<byte> bytes, int value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
    }

    static void Add32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }
}
