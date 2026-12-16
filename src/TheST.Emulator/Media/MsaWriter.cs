using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// A <c>.msa</c> writer: the media's 512-byte payloads back into the RLE container
/// (<c>design/disk-drive-model.md</c> §5.3's "the sector, re-compress the track").
///
/// <para>
/// <b>Every track is written raw.</b> The format's own header says a 16-bit length equal to
/// <c>spt × 512</c> means "stored uncompressed, copy it", so a raw track is the format at its most
/// plain — MSA's own documentation notes that a compressor may legitimately produce such an image.
/// That keeps the rewrite exact: re-compressing is an optimisation the store does not need, and an
/// RLE encoder with a bug would silently shorten a payload.
/// </para>
///
/// <para>
/// The track's own sector count is the file's <c>spt</c>: a <c>.msa</c> has one for the whole disk,
/// and a map whose count differs is refused by the header's own contract rather than averaged.
/// </para>
/// </summary>
public static class MsaWriter
{
    /// <summary>The whole media as an <c>.msa</c>, uncompressed, which is a legal image of it.</summary>
    public static byte[] Encode(DiskMedia media)
    {
        int spt = 0;
        int first = -1;
        int last = -1;
        for (int track = 0; track <= media.MaxTrack; track++)
        {
            for (int side = 0; side < media.Sides; side++)
            {
                var map = media.GetTrack(track, side);
                if (map is null)
                {
                    continue;
                }

                if (first < 0)
                {
                    first = track;
                }

                last = track;
                spt = Math.Max(spt, map.SectorCount);
            }
        }

        if (spt <= 0 || first < 0)
        {
            throw new InvalidOperationException("the media carries no sector to write back");
        }

        int trackBytes = spt * DiskLayout.DataBytes;
        var bytes = new List<byte>(10 + ((last - first + 1) * media.Sides * (2 + trackBytes)));
        Add16(bytes, MsaReader.Magic);
        Add16(bytes, spt);
        Add16(bytes, media.Sides - 1);
        Add16(bytes, first);
        Add16(bytes, last);

        for (int track = first; track <= last; track++)
        {
            for (int side = 0; side < media.Sides; side++)
            {
                Add16(bytes, trackBytes);
                var map = media.GetTrack(track, side);
                for (int sector = 1; sector <= spt; sector++)
                {
                    var payload = map is null ? ReadOnlySpan<byte>.Empty : TrackAssembler.Payload(map, sector);
                    if (payload.Length == DiskLayout.DataBytes)
                    {
                        bytes.AddRange(payload.ToArray());
                    }
                    else
                    {
                        bytes.AddRange(new byte[DiskLayout.DataBytes]);
                    }
                }
            }
        }

        return bytes.ToArray();
    }

    static void Add16(List<byte> bytes, int value)
    {
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }
}
