using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// Where one sector's payload lives in the source file, so a sector write can go back in place
/// (<c>design/disk-path.md</c> §6.1, ruled 2026-11-28). A format that cannot address a payload —
/// a <c>.msa</c>'s RLE stream — records none, and its store re-encodes the file instead.
///
/// <para>
/// <see cref="Mirror"/> is a second place the same payload sits: a preserved <c>.stx</c> may keep a
/// sector's data both inside its track image and in a block after it, and a write that patched only
/// one would leave the file holding two different versions of the sector. -1 means there is no
/// second copy.
/// </para>
/// </summary>
public readonly record struct SectorSite(int Track, int Side, int Sector, long Offset, int Length, long Mirror = -1);

/// <summary>
/// What a reader produces: the tracks (bytes plus their description), the sites the store writes
/// back, the geometry and the provenance row. Internal because a reader is a step of
/// <see cref="DiskImageLoader.Open"/>, not a host-facing type.
/// </summary>
internal sealed class ImageBuild
{
    public required ImageFormat Format { get; init; }

    public required ImageGeometry Geometry { get; set; }

    public required ImageProvenance Provenance { get; set; }

    public List<TrackMap> Tracks { get; } = new();

    public List<SectorSite> Sites { get; } = new();

    /// <summary>The named flags §6 keeps instead of refusing: a long track, extra tracks, a bad CRC…</summary>
    public List<string> Flags { get; } = new();

    public int ImageTracks { get; set; }

    public int SyntheticTracks { get; set; }

    /// <summary>Sectors the <c>.stx</c> reader had to place because the image's sync runs are not byte-aligned.</summary>
    public int PlacedFields { get; set; }

    /// <summary>Sectors whose payload in the image disagreed with the descriptor's own address, and lost.</summary>
    public int PatchedFields { get; set; }

    /// <summary>Blank tracks: no image and no sector — the media has no map there.</summary>
    public int BlankTracks { get; set; }
}

/// <summary>
/// The one place a track becomes a <see cref="TrackMap"/> with its flags and its mask, whichever
/// container it came from (<c>design/disk-loader.md</c> §5).
///
/// <para>
/// <b>The loader writes bytes; <see cref="DiskLayout.Describe"/> reads the blocks off them</b> — the
/// ticket's own trap. So a reader never builds a sector table beside the stream: it lays the bytes
/// down (as dumped, or from <see cref="DiskFormat"/>'s row), describes them once, and then
/// <i>annotates</i> the blocks a descriptor names with the qualities only the container knows (a CRC
/// error, a record-not-found sector, a deleted mark, a fuzzy byte). An ID the loader did not write
/// stays a block it did not invent.
/// </para>
/// </summary>
internal static class TrackAssembler
{
    /// <summary>The mask's "every bit stable" byte: what a non-fuzzy track byte carries.</summary>
    public const byte Stable = 0xFF;

    /// <summary>A track as dumped: its length is the container's, its gaps are its own.</summary>
    public static TrackMap FromImage(int track, int side, ReadOnlySpan<byte> bytes, int length, ImmutableArray<byte>? mask = null)
    {
        var data = bytes.Length == length ? bytes.ToArray() : bytes[..length].ToArray();
        return new TrackMap(track, side, length, data.ToImmutableArray(), DiskLayout.Describe(data), 0, mask);
    }

    /// <summary>A synthesised track from the per-spt row: the gaps are the formatter's, not the file's.</summary>
    public static TrackMap Synthetic(int track, int side, in DiskFormat.Layout layout, Func<int, byte[]> payload)
    {
        var bytes = DiskFormat.SyntheticTrack(track, side, layout, payload);
        return new TrackMap(track, side, bytes.Length, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), 0);
    }

    /// <summary>
    /// Set a sector's qualities on the blocks of the one ID and data field pair its descriptor names,
    /// not on every block that happens to carry the same sector number. The description says where the
    /// fields are; the container says how they read. A duplicate ID's two descriptors annotate their
    /// own fields by position, so the nearest block wins each side and neither overwrites the other.
    /// </summary>
    public static ImmutableArray<Block> Annotate(
        ImmutableArray<Block> blocks,
        int sector,
        BlockFlags flags,
        int idStart,
        int dataStart)
    {
        if (flags == BlockFlags.None || sector <= 0 || (idStart < 0 && dataStart < 0))
        {
            return blocks;
        }

        int dataCrcStart = -1;
        if (dataStart >= 0)
        {
            foreach (var block in blocks)
            {
                if (block.Kind == BlockKind.Data && block.Start == dataStart)
                {
                    dataCrcStart = dataStart + block.Length;
                    break;
                }
            }

            dataCrcStart = Math.Max(dataCrcStart, dataStart);
        }

        var result = ImmutableArray.CreateBuilder<Block>(blocks.Length);
        foreach (var block in blocks)
        {
            bool inIdField = idStart >= 0 && block.Start >= idStart - 3 && block.Start <= idStart + 5;
            bool inDataField = dataStart >= 0 && block.Start >= dataStart && block.Start <= dataCrcStart;
            result.Add(block.Sector == sector && (inIdField || inDataField)
                ? block with { Flags = block.Flags | flags }
                : block);
        }

        return result.ToImmutable();
    }

    /// <summary>The sector's 512 payload bytes, read off the stream — empty when there is no field.</summary>
    public static ReadOnlySpan<byte> Payload(TrackMap map, int sector)
    {
        foreach (var block in map.Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector == sector && block.Length > 1)
            {
                int count = Math.Min(DiskLayout.DataBytes, block.Length - 1);
                return map.Bytes.AsSpan(block.Start + 1, count);
            }
        }

        return ReadOnlySpan<byte>.Empty;
    }

    /// <summary>Where a sector's data field starts, or -1 when the stream does not carry it.</summary>
    public static int DataFieldStart(ImmutableArray<Block> blocks, int sector)
    {
        foreach (var block in blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector == sector)
            {
                return block.Start;
            }
        }

        return -1;
    }
}
