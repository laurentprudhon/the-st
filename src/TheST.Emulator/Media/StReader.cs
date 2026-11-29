using System.Collections.Immutable;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.st</c> reader: a length and nothing else (<c>design/disk-loader.md</c> §5.1).
///
/// <para>
/// <b>Sectors concatenated in logical order, track-major, side-minor</b> — <c>TRACK 0 SIDE 0, TRACK
/// 0 SIDE 1, TRACK 1 SIDE 0, …</c> — with no header, no gaps, no IDs, no CRCs and no geometry
/// (<c>hatari/src/floppies/st.c</c>, 94 lines, read in full: its reader is <c>File_Read</c> and
/// nothing else). So the geometry is the size table's, every track is laid down from
/// <see cref="DiskFormat"/>'s row for its sectors-per-track, and the file is flagged
/// <c>geometry: inferred</c>, <c>gaps: synthetic</c>, <c>fdc-status: recomputed</c>,
/// <c>fuzzy: none</c>, <c>timing: nominal</c>.
/// </para>
/// </summary>
internal static class StReader
{
    public static ImageBuild Read(byte[] bytes)
    {
        var row = DiskImageLoader.LookupSize(bytes.Length)
            ?? throw new ImageLoadException($"a sector image of {bytes.Length:N0} bytes matches no row of the geometry table");

        bool highDensity = row.SectorsPerTrack >= 18;
        var layout = DiskFormat.Of(row.SectorsPerTrack, highDensity)
            ?? throw new ImageLoadException($"{row.SectorsPerTrack} sectors a track has no layout row");

        var build = new ImageBuild
        {
            Format = ImageFormat.St,
            Geometry = new ImageGeometry(
                Tracks: row.Tracks,
                Sides: row.Sides,
                SectorsPerTrack: row.SectorsPerTrack,
                BytesPerSector: DiskLayout.DataBytes,
                TrackLength: layout.TrackLength,
                HighDensity: highDensity,
                FirstTrack: 0,
                MaxTrack: Math.Max(81, row.Tracks - 1),
                BeyondDocumentedDrive: row.Tracks > 80),
            Provenance = new ImageProvenance(
                GapSource.Synthetic,
                FdcStatusSource.Recomputed,
                FuzzySource.None,
                TimingSource.Nominal,
                GeometrySource.Inferred,
                OriginalProvenance.Unknown)
        };

        if (build.Geometry.BeyondDocumentedDrive)
        {
            build.Flags.Add($"extra tracks: {row.Tracks} declared, the reach raised to {build.Geometry.MaxTrack}");
        }

        int at = 0;
        for (int track = 0; track < row.Tracks; track++)
        {
            for (int side = 0; side < row.Sides; side++)
            {
                int baseOffset = at;
                var map = TrackAssembler.Synthetic(track, side, layout, sector =>
                {
                    var payload = new byte[DiskLayout.DataBytes];
                    Array.Copy(bytes, baseOffset + ((sector - 1) * DiskLayout.DataBytes), payload, 0, DiskLayout.DataBytes);
                    return payload;
                });
                build.Tracks.Add(map);
                build.SyntheticTracks++;
                at += row.SectorsPerTrack * DiskLayout.DataBytes;

                for (int sector = 1; sector <= row.SectorsPerTrack; sector++)
                {
                    long offset = baseOffset + ((long)(sector - 1) * DiskLayout.DataBytes);
                    build.Sites.Add(new SectorSite(track, side, sector, offset, DiskLayout.DataBytes));
                }
            }
        }

        return build;
    }
}
