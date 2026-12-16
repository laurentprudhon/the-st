using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>
/// The <c>.dim</c> reader: a 32-byte header, then a body whose geometry is the body's
/// (<c>design/disk-loader.md</c> §5.3; owner ruling 2026-12-16).
///
/// <para>
/// <b>The header is validated, not geometry.</b> The magic <c>$4242</c> at 0 and the
/// <i>all sectors / used sectors</i> byte at <c>$03</c> are checked; the header's sides, sectors
/// per track, starting/ending track and DD/HD byte are ignored, and the 32 bytes are stripped.
/// Hatari (<c>floppies/dim.c:62-95</c>) and Steem (<c>diskman.cpp:6736-6762</c>) do the same —
/// the owner ruled that <c>.dim</c> derives its geometry from the body/BPB like both oracles, a
/// compatibility exception to §3's container-is-the-medium sentence for headerless <c>.st</c>.
/// </para>
///
/// <para>
/// <b>The body resolves exactly as the oracles' do.</b> A valid body BPB wins when bytes/sector is
/// 512, the 16-bit total sectors equals <c>body.Length / 512</c> exactly, heads is 1..2 and the
/// spt has a layout row; otherwise the <c>.st</c> size table; otherwise Steem's guess
/// (<c>total = body.Length / 512</c>, sides 1 below 1 100 sectors else 2, search
/// <c>t = 75..85</c>, <c>s = 8..13</c> for <c>(t+1) × s × sides == total</c>). A body that matches
/// none is refused with its reason. Trailing body bytes are never dropped: a 1-side header over a
/// 2-side body loads the whole 737 280-byte body as <c>80 × 2 × 9</c>.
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

        int bodyLength = bytes.Length - HeaderBytes;
        var body = bytes.AsSpan(HeaderBytes);
        ResolveGeometry(body, out int tracks, out int sides, out int spt);

        bool highDensity = spt >= 18;
        var layout = DiskFormat.Of(spt, highDensity)
            ?? throw new ImageLoadException($"DIM: {spt} sectors a track has no layout row — the geometry cannot be laid down");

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
                FirstTrack: 0,
                MaxTrack: Math.Max(81, tracks - 1),
                BeyondDocumentedDrive: tracks > 80),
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
            build.Flags.Add($"extra tracks: to {tracks - 1}, the reach raised to {build.Geometry.MaxTrack}");
        }

        for (int track = 0; track < tracks; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                long baseOffset = HeaderBytes
                    + ((long)track * sides + side) * spt * DiskLayout.DataBytes;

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

    /// <summary>
    /// The body's geometry, in the oracles' order: a valid exact BPB, else the <c>.st</c> size
    /// table, else Steem's guess loop. Each step is a reading of the file, never of the header.
    /// </summary>
    static void ResolveGeometry(ReadOnlySpan<byte> body, out int tracks, out int sides, out int spt)
    {
        if (body.Length >= DiskLayout.DataBytes && body.Length % DiskLayout.DataBytes == 0)
        {
            int bytesPerSector = body[0x0B] | (body[0x0C] << 8);
            int total16 = body[0x13] | (body[0x14] << 8);
            int bpbSpt = body[0x18] | (body[0x19] << 8);
            int bpbHeads = body[0x1A] | (body[0x1B] << 8);
            long sectors = body.Length / DiskLayout.DataBytes;
            if (bytesPerSector == DiskLayout.DataBytes
                && total16 > 0 && total16 == sectors
                && bpbHeads is >= 1 and <= 2
                && bpbSpt is >= 1 and <= 48
                && DiskFormat.Of(bpbSpt, bpbSpt >= 18) is not null)
            {
                sides = bpbHeads;
                spt = bpbSpt;
                tracks = (int)(sectors / (spt * sides));
                return;
            }
        }

        if (DiskImageLoader.LookupSize(body.Length) is { } row)
        {
            tracks = row.Tracks;
            sides = row.Sides;
            spt = row.SectorsPerTrack;
            return;
        }

        long total = body.Length / DiskLayout.DataBytes;
        int guessSides = total < 1_100 ? 1 : 2;
        for (int t = 75; t <= 85; t++)
        {
            for (int s = 8; s <= 13; s++)
            {
                if (total == (long)(t + 1) * s * guessSides)
                {
                    sides = guessSides;
                    spt = s;
                    tracks = (int)((total / s) / sides);
                    if (DiskFormat.Of(spt, spt >= 18) is not null)
                    {
                        return;
                    }
                }
            }
        }

        throw new ImageLoadException(
            $"DIM: the {body.Length:N0}-byte body matches no BPB row, no size-table row and no Steem guess (tracks 75–85, sectors 8–13) — the geometry cannot be laid down");
    }
}
