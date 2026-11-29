using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.msa</c> reader: a <c>.st</c>'s bytes, RLE-compressed (<c>design/disk-loader.md</c> §5.2).
///
/// <para>
/// <b>Five big-endian words, then a big-endian length a track.</b> The header is <c>$0E0F</c>, sectors
/// per track, sides−1, first track, last track (<c>hatari/src/floppies/msa.c:130-140</c>). A track
/// whose 16-bit length equals <c>spt × 512</c> is stored raw; otherwise it is the run-length form
/// <c>$E5 &lt;value&gt; &lt;count:16 BE&gt;</c>.
/// </para>
///
/// <para>
/// <b>An overrunning run is refused here and clamped by Hatari.</b> <c>msa.c:203-208</c> limits the
/// run to the track's length and prints "Illegal run length -> corrupted disk image?"; we refuse,
/// because a clamped run means the file's track did not decompress to <c>spt × 512</c> bytes and the
/// alternative is silent zeros inside a payload. Premature end of file is a refusal in both.
/// </para>
///
/// <para>
/// A track that starts above 0 is a <i>partial</i> disk: the tracks below it are absent, not blank,
/// and the row says <c>geometry: partial</c>.
/// </para>
/// </summary>
internal static class MsaReader
{
    public const ushort Magic = 0x0E0F;

    public static ImageBuild Read(byte[] bytes)
    {
        if (bytes.Length < 10)
        {
            throw new ImageLoadException($"MSA: the file is {bytes.Length} bytes, shorter than its 10-byte header");
        }

        int spt = Word(bytes, 2);
        int sides = Word(bytes, 4) + 1;
        int first = Word(bytes, 6);
        int last = Word(bytes, 8);

        if (Word(bytes, 0) != Magic)
        {
            throw new ImageLoadException($"MSA: the magic is {Word(bytes, 0):X4}, not $0E0F");
        }

        if (last > 86)
        {
            throw new ImageLoadException($"MSA: the last track is {last}, past the format's 86");
        }

        if (first > last)
        {
            throw new ImageLoadException($"MSA: the first track ({first}) is above the last ({last})");
        }

        if (spt is < 1 or > 56)
        {
            throw new ImageLoadException($"MSA: {spt} sectors a track is outside the format's 1..56");
        }

        if (sides is < 1 or > 2)
        {
            throw new ImageLoadException($"MSA: the header declares {sides} sides");
        }

        bool highDensity = spt >= 18;
        var layout = DiskFormat.Of(spt, highDensity)
            ?? throw new ImageLoadException($"MSA: {spt} sectors a track has no layout row — the geometry cannot be laid down");

        int tracks = last - first + 1;
        int trackBytes = spt * DiskLayout.DataBytes;

        var build = new ImageBuild
        {
            Format = ImageFormat.Msa,
            Geometry = new ImageGeometry(
                Tracks: tracks,
                Sides: sides,
                SectorsPerTrack: spt,
                BytesPerSector: DiskLayout.DataBytes,
                TrackLength: layout.TrackLength,
                HighDensity: highDensity,
                FirstTrack: first,
                MaxTrack: Math.Max(81, last),
                BeyondDocumentedDrive: last > 79),
            Provenance = new ImageProvenance(
                GapSource.Synthetic,
                FdcStatusSource.Recomputed,
                FuzzySource.None,
                TimingSource.Nominal,
                first > 0 ? GeometrySource.Partial : GeometrySource.Declared,
                OriginalProvenance.Unknown)
        };

        if (first > 0)
        {
            build.Flags.Add($"partial: tracks 0–{first - 1} are absent, not blank");
        }

        if (build.Geometry.BeyondDocumentedDrive)
        {
            build.Flags.Add($"extra tracks: to {last}, the reach raised to {build.Geometry.MaxTrack}");
        }

        int at = 10;
        var decoded = new byte[trackBytes];

        for (int track = first; track <= last; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                if (at + 2 > bytes.Length)
                {
                    throw new ImageLoadException($"MSA: the file ends before track {track} side {side} — its declared geometry overruns it");
                }

                int stored = (bytes[at] << 8) | bytes[at + 1];
                at += 2;

                if (stored == trackBytes)
                {
                    if (at + trackBytes > bytes.Length)
                    {
                        throw new ImageLoadException($"MSA: track {track} side {side} is stored raw but the file ends inside it");
                    }

                    Array.Copy(bytes, at, decoded, 0, trackBytes);
                    at += trackBytes;
                }
                else
                {
                    DecodeTrack(bytes, ref at, decoded, trackBytes, track, side);
                }

                var payload = decoded.ToArray();
                build.Tracks.Add(TrackAssembler.Synthetic(track, side, layout, sector =>
                {
                    var data = new byte[DiskLayout.DataBytes];
                    Array.Copy(payload, (sector - 1) * DiskLayout.DataBytes, data, 0, DiskLayout.DataBytes);
                    return data;
                }));
                build.SyntheticTracks++;
            }
        }

        return build;
    }

    static void DecodeTrack(byte[] bytes, ref int at, byte[] decoded, int trackBytes, int track, int side)
    {
        int written = 0;
        while (written < trackBytes)
        {
            if (at >= bytes.Length)
            {
                throw new ImageLoadException($"MSA: premature end of file inside track {track} side {side}");
            }

            byte value = bytes[at++];
            if (value != 0xE5)
            {
                decoded[written++] = value;
                continue;
            }

            if (at + 3 > bytes.Length)
            {
                throw new ImageLoadException($"MSA: a run inside track {track} side {side} ends before its value and count");
            }

            byte filler = bytes[at];
            int count = (bytes[at + 1] << 8) | bytes[at + 2];
            at += 3;

            if (written + count > trackBytes)
            {
                throw new ImageLoadException(
                    $"MSA: a run of {count:N0} × ${filler:X2} at byte {written:N0} overruns track {track} side {side}'s {trackBytes:N0} bytes"
                    + " — Hatari clamps it; we refuse, because the alternative is silent zeros in a payload");
            }

            Array.Fill(decoded, filler, written, count);
            written += count;
        }
    }

    static int Word(byte[] bytes, int at) => (bytes[at] << 8) | bytes[at + 1];
}
