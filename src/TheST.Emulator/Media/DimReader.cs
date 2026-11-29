using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.dim</c> reader: a 32-byte header, then a <c>.st</c> (<c>design/disk-loader.md</c> §5.3).
///
/// <para>
/// <b>The header is a <c>.st</c>'s geometry plus the density</b> — magic <c>BB</c> at 0, an
/// auto-detected byte at <c>$02</c>, the <i>all sectors / used sectors</i> byte at <c>$03</c>,
/// sides−1 at <c>$06</c>, sectors per track at <c>$08</c>, the <b>starting track</b> at <c>$0A</c>,
/// the ending track at <c>$0C</c>, the DD/HD byte at <c>$0D</c>, and an 18-byte copy of the BPB at
/// <c>$0E</c> (<c>hatari/src/floppies/dim.c:28-46</c>, its own layout comment).
/// </para>
///
/// <para>
/// <b>The trap is <c>$0A</c>: it is the starting track, not a density test.</b> Hatari accepts only
/// <c>all sectors</c> and a starting track of 0 (<c>dim.c:74-84</c>) and then strips 32 bytes and
/// treats the rest as <c>.st</c>. We accept <c>all sectors</c> and read the rest of the header: the
/// DD/HD byte is the medium's density (Hatari never checks it), and a <c>.dim</c> whose starting
/// track is above 0 loads with the tracks below it <i>absent rather than blank</i>, flagged
/// <c>geometry: partial</c> — the same reading the <c>.msa</c> gets. Hatari refuses that file; the
/// divergence is ours on purpose, because a partial image is representable and a refusal would be a
/// capability the format has and we do not.
/// </para>
///
/// <para>
/// <b><c>used sectors</c> is refused, with its reason.</b> That variant holds only the sectors a FAT
/// walk would place; expanding it needs the FAT walked, and an invented expansion is worse than a
/// named refusal (§6, and §11's follow-up).
/// </para>
/// </summary>
internal static class DimReader
{
    public const int HeaderBytes = 32;

    public static ImageBuild Read(byte[] bytes)
    {
        if (bytes.Length < HeaderBytes)
        {
            throw new ImageLoadException($"DIM: the file is {bytes.Length} bytes, shorter than its 32-byte header");
        }

        if (bytes[0] != 0x42 || bytes[1] != 0x42)
        {
            throw new ImageLoadException($"DIM: the magic is ${bytes[0]:X2}${bytes[1]:X2}, not $4242");
        }

        if (bytes[0x03] != 0)
        {
            throw new ImageLoadException(
                "DIM: the file holds only the sectors a FAT walk would place ('used sectors') — expanding it needs the FAT walked, which this build does not do");
        }

        int sides = bytes[0x06] + 1;
        int spt = bytes[0x08];
        int first = bytes[0x0A];
        int last = bytes[0x0C];
        bool highDensity = bytes[0x0D] != 0;

        if (sides is < 1 or > 2)
        {
            throw new ImageLoadException($"DIM: the header declares {sides} sides");
        }

        if (first > last)
        {
            throw new ImageLoadException($"DIM: the starting track ({first}) is above the ending track ({last})");
        }

        var layout = DiskFormat.Of(spt, highDensity)
            ?? throw new ImageLoadException($"DIM: {spt} sectors a track has no layout row — the geometry cannot be laid down");

        int tracks = last - first + 1;
        long expected = (long)tracks * sides * spt * DiskLayout.DataBytes;
        long available = bytes.Length - HeaderBytes;
        if (available < expected)
        {
            throw new ImageLoadException(
                $"DIM: the header declares {tracks} × {sides} × {spt} sectors = {expected:N0} bytes but the file holds {available:N0} — its declared geometry overruns it");
        }

        var build = new ImageBuild
        {
            Format = ImageFormat.Dim,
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

        for (int track = first; track <= last; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                long baseOffset = HeaderBytes
                    + ((long)(track - first) * sides + side) * spt * DiskLayout.DataBytes;

                var map = TrackAssembler.Synthetic(track, side, layout, sector =>
                {
                    var payload = new byte[DiskLayout.DataBytes];
                    long source = baseOffset + ((long)(sector - 1) * DiskLayout.DataBytes);
                    Array.Copy(bytes, source, payload, 0, DiskLayout.DataBytes);
                    return payload;
                });
                build.Tracks.Add(map);
                build.SyntheticTracks++;

                for (int sector = 1; sector <= spt; sector++)
                {
                    long offset = baseOffset + ((long)(sector - 1) * DiskLayout.DataBytes);
                    build.Sites.Add(new SectorSite(track, side, sector, offset, DiskLayout.DataBytes));
                }
            }
        }

        return build;
    }
}
