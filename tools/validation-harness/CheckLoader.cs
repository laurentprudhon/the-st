using System.Collections.Immutable;
using System.Text;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-loader</c> — #123's witness: the image loader of <c>design/disk-loader.md</c>, one printed
/// assertion per §5 reader, per §3 geometry case, per §4 layout row, per §6 refusal and per provenance
/// flag.
///
/// <para>
/// <b>The containers are literals built in this file, not fixtures on disk.</b> A vendored
/// <c>.stx</c> would be a copyrighted disk, and the study that read the Pawn 2.1's track 0 with a
/// range request deliberately took no payload; so every container here is assembled from the format's
/// own field table and written to a scratch directory under the temp path. The reader is then the
/// only thing that can be wrong.
/// </para>
///
/// <para>
/// <b>Expectations are recomputed here, never asked of the model.</b> The 614- and 566-byte sector
/// totals, the rows' closure over the revolution, the 11-sector interleave, the size table and the
/// 500 KB collision rule are written out in this file from the design document and the vendored
/// readers' constants — a check that asked <see cref="DiskFormat"/> for the value it was asserting
/// would pass with the table's bug still in it. The one place the model is called is where the
/// assertion <i>is</i> agreement (the 9-sector row against <see cref="DiskLayout.StandardTrack"/>,
/// and a rewrite read back through the reader).
/// </para>
/// </summary>
internal static class LoaderChecks
{
    // The design's constants, restated here so a change in the model has to disagree with this file.
    const int TrackBytes = 6_250;
    const int HighDensityBytes = 12_500;
    const int DataBytes = 512;
    const int SingleSidedBelow = 500 * 1024;

    /// <summary>The Pawn 2.1's track 0: 9 sectors on a 6 283-byte track, the study's §12.2 record.</summary>
    const int PawnTrackBytes = 6_283;
    const int PawnSectorCount = 9;
    const int PawnSectorOneByte = 142;          // 12 $00, then 3 × $A1, then $FE — bit 1 264 / 8 = 158
    const int PawnSpacing = 654;                // makes sector 2 sit at 812, i.e. bit 6 496, as the study read

    static int _failures;
    static string _root = string.Empty;

    internal static int Run()
    {
        _failures = 0;
        _root = Path.Combine(Path.GetTempPath(), "the-st-check-loader");
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        Directory.CreateDirectory(_root);

        Console.WriteLine("check-loader — #123: the image loader's five readers, geometry, layout and store");
        Console.WriteLine();

        Identification();
        SizeTable();
        SyntheticLayout();
        StImage();
        MsaImage();
        DimImage();
        StxImage();
        StxWriterImage();
        SttImage();
        TheMask();
        TheStore();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "loader PASS" : $"loader FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. Identification (§2): the structure, never the extension.
    // =========================================================================================
    static void Identification()
    {
        Console.WriteLine("Identification — a known magic wins, a wrapper is refused by name, .st is last");

        var st = StLiteral(80, 2, 9);
        var msa = MsaLiteral(st);
        var dim = DimLiteral(st, 80, 2, 9, first: 0);
        var stx = PawnLiteral();
        var stt = SttLiteral(DiskFormat.SyntheticTrack(
            1, 0, DiskFormat.Of(9, false)!.Value, sector => Pattern(1, 0, sector)));

        Identify("a 737 280-byte sector dump is a .st", st, ImageFormat.St, 737_280);
        Identify("a $0E0F header is a .msa", msa, ImageFormat.Msa, msa.Length);
        Identify("a $4242 header is a .dim", dim, ImageFormat.Dim, dim.Length);
        Identify("RSY\\0 + version 3 is Pasti", stx, ImageFormat.Stx, stx.Length);
        Identify("STEM + version 1 is STEEM", stt, ImageFormat.Stt, stt.Length);

        Refused("a zip wrapper", [0x50, 0x4B, 0x03, 0x04], "zip wrapper");
        Refused("a 7z wrapper", [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], "7z wrapper");
        Refused("Pasti version 2", [.. "RSY\0"u8, 2, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0], "version 2");
        Refused("a file that is neither header nor multiple of 512", new byte[1_000], "not a multiple of 512");
        Refused("a 512-aligned size off the table", new byte[100 * 512], "matches no row");

        // The extension is a hint: a Pasti container named .st is Pasti, and the row says so.
        string disguised = Path.Combine(NewFolder("extension"), "pawn.st");
        File.WriteAllBytes(disguised, stx);
        var image = DiskImageLoader.Open(disguised);
        Check(image.Info.Format == ImageFormat.Stx && image.Info.ExtensionMismatch,
            "a Pasti container named .st loads as Pasti, flagged 'extension: mismatched'",
            $"{image.Info.Summary}; {string.Join("; ", image.Info.Flags)}");

        string honest = Path.Combine(NewFolder("honest"), "blank.stx");
        File.WriteAllBytes(honest, stx);
        Check(!DiskImageLoader.Open(honest).Info.ExtensionMismatch,
            "and a .stx named .stx is not flagged");

        Console.WriteLine();
    }

    static void Identify(string what, byte[] bytes, ImageFormat expected, long size)
    {
        string path = Path.Combine(NewFolder("identify"), $"image-{expected}.{DiskImageLoader.ExtensionOf(expected)}");
        File.WriteAllBytes(path, bytes);
        var format = DiskImageLoader.Open(path).Info.Format;
        Check(format == expected, what, $"{size:N0} bytes → {format}");
    }

    static void Refused(string what, byte[] bytes, string reason)
    {
        string path = Path.Combine(NewFolder("refuse"), "refused.bin");
        File.WriteAllBytes(path, bytes);
        try
        {
            DiskImageLoader.Open(path);
            Check(false, $"{what} is refused", "the load succeeded");
        }
        catch (ImageLoadException exception)
        {
            Check(exception.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase),
                $"{what} is refused — '{reason}'", exception.Reason);
        }
    }

    // =========================================================================================
    // B. Geometry (§3): the size table, and the one collision.
    // =========================================================================================
    static void SizeTable()
    {
        Console.WriteLine("Geometry — the rows of §3.1, the 500 KB rule, and the 737 280-byte collision");

        Row(368_640, 80, 1, 9, "360 KB");
        Row(409_600, 80, 1, 10, "400 KB, Dungeon Master's medium");
        Row(450_560, 80, 1, 11, "440 KB, single-sided 11-sector");
        Row(491_520, 80, 1, 12, "480 KB, single-sided 12-sector (compatibility row)");
        Row(737_280, 80, 2, 9, "720 KB — 80 × 2 × 9 wins over 80 × 1 × 18 by the 500 KB rule");
        Row(819_200, 80, 2, 10, "800 KB");
        Row(901_120, 80, 2, 11, "880 KB");
        Row(983_040, 80, 2, 12, "960 KB, 12-sector compatibility row");
        Row(1_474_560, 80, 2, 18, "1.44 MB, HD");
        Row(755_712, 82, 2, 9, "the 82-track image");

        // The rule itself: under 500 KB is one side, and the collision is the only place it decides.
        Check(737_280 >= SingleSidedBelow && 450_560 < SingleSidedBelow,
            "the threshold decides the only colliding size, 737 280 = 80 × 2 × 9 = 80 × 1 × 18",
            "≥ 512 000 is two-sided, so the 720 KB DD disk is the reading");

        var extra = DiskImageLoader.Open(Write("extra", "extra.st", StLiteral(82, 2, 9))).Info;
        Check(extra.Geometry.Tracks == 82 && extra.Geometry.MaxTrack == 81 && extra.Geometry.BeyondDocumentedDrive,
            "a 755 712-byte .st is 82 tracks, the reach stays 81, BeyondDocumentedDrive is set",
            $"{extra.Summary}; {string.Join("; ", extra.Flags)}");

        var hd = DiskImageLoader.Open(Write("hd", "hd.st", StLiteral(80, 2, 18))).Info;
        Check(hd.Geometry.TrackLength == HighDensityBytes && hd.Geometry.HighDensity && hd.Geometry.SectorsPerTrack == 18,
            "1.44 MB is 18 sectors on a 12 500-byte track — the density changes the length, not the sector",
            $"{hd.Geometry.TrackLength:N0}-byte track, {hd.Geometry.SectorsPerTrack} spt");

        Console.WriteLine();
    }

    static void Row(long bytes, int tracks, int sides, int spt, string what)
    {
        var row = DiskImageLoader.LookupSize(bytes);
        bool ok = row is { } found && found.Tracks == tracks && found.Sides == sides && found.SectorsPerTrack == spt;
        Check(ok, $"{what}: {bytes:N0} bytes → {tracks} × {sides} × {spt}",
            row is { } r ? $"{r.Tracks} × {r.Sides} × {r.SectorsPerTrack}" : "no row");
    }

    // =========================================================================================
    // C. The synthetic layout (§4): a closed table, the interleave, Hatari's overrun.
    // =========================================================================================
    static void SyntheticLayout()
    {
        Console.WriteLine("The layout — 9/10/11/18 close the revolution; 12 is the flagged compatibility row");

        foreach (var (spt, sectorBytes, indexGap, trackLength) in new[]
                 {
                     (9, 614, 60, TrackBytes), (10, 614, 22, TrackBytes),
                     (11, 566, 10, TrackBytes), (12, 614, 60, 7_428), (18, 614, 60, HighDensityBytes)
                 })
        {
            var layout = DiskFormat.Of(spt, spt >= 18);
            if (layout is not { } row)
            {
                Check(false, $"{spt} sectors a track has a row");
                continue;
            }

            int tail = trackLength - indexGap - (spt * sectorBytes);
            Check(row.SectorBytes == sectorBytes && row.IndexGap == indexGap && row.TrackLength == trackLength
                  && row.TailBytes == tail,
                $"{spt} spt: {indexGap} + {spt} × {sectorBytes} + {tail} = {trackLength:N0}",
                $"row says {row.IndexGap} + {spt} × {row.SectorBytes} + {row.TailBytes} = {row.TrackLength:N0}");
        }

        bool closed = true;
        foreach (int spt in new[] { 9, 10, 11, 18 })
        {
            var row = DiskFormat.Of(spt, spt >= 18)!.Value;
            closed &= row.TailBytes >= 0 && row.TrackLength == (spt == 18 ? HighDensityBytes : TrackBytes)
                      && row.IndexGap + (spt * row.SectorBytes) + row.TailBytes == row.TrackLength;
        }

        var twelveRow = DiskFormat.Of(12, false)!.Value;
        Check(closed && twelveRow.TrackLength == 7_428 && twelveRow.TailBytes == 0
              && 60 + (12 * 614) == 7_428 && 7_428 > TrackBytes
              && DiskFormat.SlotOffset(twelveRow, 11) + 614 == 7_428,
            "9/10/11/18 close the revolution exactly; 12 is the non-closing 7 428-byte compatibility row (60 + 12 × 614), slot 11 ending at 7 428",
            $"12-row tail {twelveRow.TailBytes}; slot 11 starts at {DiskFormat.SlotOffset(twelveRow, 11)} and ends at {DiskFormat.SlotOffset(twelveRow, 11) + 614}");

        // 614 = 12+3+1+4+2+22+12+3+1+512+2+40 and 566 = the same with a 3-byte lock-up, one $FF, no $4E.
        Check(12 + 3 + 1 + 4 + 2 + 22 + 12 + 3 + 1 + DataBytes + 2 + 40 == 614,
            "a 614-byte sector is 12·$00 · A1A1A1 · FE · 4 · CRC2 · 22·$4E · 12·$00 · A1A1A1 · FB · 512 · CRC2 · 40·$4E",
            "614");
        Check(3 + 3 + 1 + 4 + 2 + 22 + 12 + 3 + 1 + DataBytes + 2 + 1 == 566,
            "a 566-byte sector is the same list with a 3-byte lock-up, one $FF and no $4E", "566");

        // Hatari's overrun is a negative row: the 614-byte layout cannot express eleven, so it is not built.
        int overrun = 60 + (11 * 614);
        Check(overrun == 6_814 && overrun > TrackBytes && DiskFormat.Of(11, false)!.Value.SectorBytes != 614,
            "the index gap and eleven 614-byte sectors are 6 814 bytes in a 6 250-byte revolution — the row refuses that layout",
            $"60 + 11 × 614 = {overrun:N0} > {TrackBytes:N0}; the 11 row is 566 bytes a sector");

        // The eleven-sector order, read off the bytes and not off the table that made them.
        var eleven = DiskFormat.Of(11, false)!.Value;
        var track = DiskFormat.SyntheticTrack(0, 0, eleven, sector => Pattern(0, 0, sector));
        var order = DiskLayout.Describe(track)
            .Where(block => block.Kind == BlockKind.Idam)
            .Select(block => block.Sector)
            .ToArray();
        Check(order.SequenceEqual(new[] { 1, 7, 2, 8, 3, 9, 4, 10, 5, 11, 6 }),
            "an 11-sector track's physical order is 1 7 2 8 3 9 4 10 5 11 6 (Steem's interleave 6, Pang)",
            string.Join(" ", order));

        var nine = DiskFormat.Of(9, false)!.Value;
        var nineOrder = DiskLayout.Describe(DiskFormat.SyntheticTrack(0, 0, nine, sector => Pattern(0, 0, sector)))
            .Where(block => block.Kind == BlockKind.Idam)
            .Select(block => block.Sector)
            .ToArray();
        Check(nineOrder.SequenceEqual(Enumerable.Range(1, 9)),
            "while nine are in logical order — the skew is a property of the 11-sector format alone",
            string.Join(" ", nineOrder));

        // The nominal row must be the Machine's own track, byte for byte, or the loader's layout and the
        // machine's literal have parted company.
        var nominal = DiskFormat.SyntheticTrack(0, 0, nine, sector =>
        {
            var payload = new byte[DataBytes];
            for (int index = 0; index < payload.Length; index++)
            {
                payload[index] = DiskLayout.Payload(sector, index);
            }

            return payload;
        });
        var reference = DiskLayout.StandardTrack(0, 0);
        Check(nominal.AsSpan().SequenceEqual(reference),
            "the 9-sector row reproduces DiskLayout.StandardTrack exactly — one layout, two builders",
            $"{nominal.Length:N0} bytes, {Differences(nominal, reference)} differ");

        Console.WriteLine();
    }

    // =========================================================================================
    // D1. `.st` (§5.1)
    // =========================================================================================
    static void StImage()
    {
        Console.WriteLine("The .st reader — a length and nothing else");

        var bytes = StLiteral(80, 2, 9);
        WriteBpb(bytes.AsSpan(0, DataBytes), spt: 9, sides: 2, totalSectors: 1440, label: "ST LOADER");
        WriteRootDirectory(bytes, spt: 9, sides: 2);

        var loaded = DiskImageLoader.Open(Write("st", "disk.st", bytes));
        var info = loaded.Info;
        var media = loaded.Media;

        Check(info.Format == ImageFormat.St && info.Geometry.Tracks == 80 && info.Geometry.Sides == 2
              && info.Geometry.SectorsPerTrack == 9 && info.Geometry.TrackLength == TrackBytes,
            "a 720 KB .st is 80 × 2 × 9 on a 6 250-byte track", $"{info.Summary}");

        Check(info.Provenance.Row == "gaps: synthetic · fdc-status: recomputed · fuzzy: none · timing: nominal · geometry: inferred · provenance: unknown",
            "its provenance row is the six flags §5.6 names, with geometry inferred", info.Provenance.Row);

        var map = media.GetTrack(0, 0)!;
        Check(map.SectorCount == 9 && map.Blocks.Count(block => block.Kind == BlockKind.Data) == 9,
            "track 0 side 0 carries nine sectors and nine data fields, read off the stream",
            $"{map.Blocks.Length} blocks over {map.Length:N0} bytes");

        var first = PayloadOf(map, 1);
        Check(first.SequenceEqual(bytes.AsSpan(0, DataBytes)),
            "sector 1's 512 bytes are the file's first 512, in place", Fingerprint(first));

        var second = PayloadOf(map, 9);
        int offset = (((0 * 2) + 0) * 9 + 8) * DataBytes;
        Check(second.SequenceEqual(bytes.AsSpan(offset, DataBytes)),
            "and sector 9's are the file's ninth — track-major, side-minor", Fingerprint(second));

        Check(info.Bpb is { } bpb && bpb.SectorsPerTrack == 9 && bpb.Heads == 2 && bpb.TotalSectors == 1440 && info.BpbAgrees,
            "the BPB is decoded and agrees with the medium",
            $"spt {info.Bpb?.SectorsPerTrack}, heads {info.Bpb?.Heads}, total {info.Bpb?.TotalSectors}");

        Check(info.VolumeLabel == "ST LOADER", "the volume label comes from the BPB's $2B field", $"'{info.VolumeLabel}'");

        var entry = info.RootEntries.FirstOrDefault(e => !e.IsVolumeLabel && !e.Deleted);
        Check(entry is not null && entry.Name == "README.TXT" && entry.Size == 1_234,
            "the root directory is read without a FAT walk — reserved + FATs × sectors/FAT",
            entry is null ? "no entry" : $"{entry.Name}, {entry.Size} bytes, cluster {entry.FirstCluster}");

        // A BPB that disagrees is one flag, never a reshape.
        var wrong = StLiteral(80, 2, 9);
        WriteBpb(wrong.AsSpan(0, DataBytes), spt: 10, sides: 1, totalSectors: 999, label: "EAT");
        var disagreeing = DiskImageLoader.Open(Write("st-bpb", "eat.st", wrong)).Info;
        Check(!disagreeing.BpbAgrees && disagreeing.Flags.Any(flag => flag.StartsWith("bpb: disagrees"))
              && disagreeing.Geometry.SectorsPerTrack == 9 && disagreeing.Geometry.Sides == 2,
            "a wrong BPB is flagged 'bpb: disagrees' and the size still decides the geometry",
            $"BPB says 10 spt / 1 head / 999 sectors; medium is {disagreeing.Geometry.SectorsPerTrack} spt / "
            + $"{disagreeing.Geometry.Sides} heads / {disagreeing.Geometry.SectorCount} sectors");

        // 12 spt: the compatibility row — admitted, 7 428-byte track, flagged.
        var twelveBytes = StLiteral(80, 2, 12);
        var twelve = DiskImageLoader.Open(Write("st-12spt", "twelve.st", twelveBytes));
        Check(twelve.Info.Geometry.Tracks == 80 && twelve.Info.Geometry.Sides == 2
              && twelve.Info.Geometry.SectorsPerTrack == 12 && twelve.Info.Geometry.TrackLength == 7_428
              && twelve.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
              && PayloadOf(twelve.Media.GetTrack(0, 0)!, 12).SequenceEqual(twelveBytes.AsSpan(11 * DataBytes, DataBytes)),
            "a 12-spt .st is admitted on the 7 428-byte compatibility row and carries its flag",
            $"{twelve.Info.Summary}; {string.Join("; ", twelve.Info.Flags)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // D2. `.msa` (§5.2)
    // =========================================================================================
    static void MsaImage()
    {
        Console.WriteLine("The .msa reader — the same bytes, RLE-compressed");

        var st = StLiteral(80, 2, 9);
        var msa = MsaLiteral(st);
        var loaded = DiskImageLoader.Open(Write("msa", "disk.msa", msa));

        Check(loaded.Info.Format == ImageFormat.Msa && loaded.Info.Geometry.Tracks == 80
              && loaded.Info.Geometry.SectorsPerTrack == 9 && loaded.Info.Geometry.Sides == 2,
            "the header names the geometry — 80 × 2 × 9", loaded.Info.Summary);
        Check(loaded.Info.Provenance.Geometry == GeometrySource.Declared,
            "and the geometry is 'declared', not inferred", loaded.Info.Provenance.Row);

        bool same = true;
        for (int track = 0; track < 80 && same; track++)
        {
            for (int side = 0; side < 2 && same; side++)
            {
                var map = loaded.Media.GetTrack(track, side)!;
                for (int sector = 1; sector <= 9 && same; sector++)
                {
                    int offset = ((track * 2 + side) * 9 + (sector - 1)) * DataBytes;
                    same = PayloadOf(map, sector).SequenceEqual(st.AsSpan(offset, DataBytes));
                }
            }
        }

        Check(same, "every sector's bytes survive the RLE round trip — track 0 compressed, the rest raw",
            $"{80 * 2 * 9} sectors compared");

        RefusedMsa("an overrunning run", OverrunningMsa(), "overruns");

        var truncated = MsaLiteral(StLiteral(80, 2, 9));
        Array.Resize(ref truncated, truncated.Length - 3_000);
        RefusedMsa("a track the file ends inside", truncated, "ends inside it");

        var shortGeometry = MsaLiteral(StLiteral(80, 2, 9));
        var cut = shortGeometry.AsSpan(0, 10).ToArray();       // the header and no track at all
        RefusedMsa("a declared geometry longer than the file", cut, "declared geometry overruns");

        var partial = MsaLiteral(StLiteral(80, 2, 9), first: 1);
        var partialImage = DiskImageLoader.Open(Write("msa-partial", "partial.msa", partial)).Info;
        Check(partialImage.Provenance.Geometry == GeometrySource.Partial
              && partialImage.Geometry.FirstTrack == 1
              && partialImage.Flags.Any(flag => flag.StartsWith("partial:")),
            "a .msa starting at track 1 is a partial disk — the track below is absent, not blank",
            $"{partialImage.Summary}; {partialImage.Provenance.Row}");

        // A partial .msa written back: the header keeps its first track (2) and the two tracks
        // round-trip, and a sector write on the partial media flushes through the same encoder.
        var partialTwo = MsaLiteral(StLiteral(2, 1, 9), first: 2, spt: 9, sides: 1);
        var partialLoaded = DiskImageLoader.Open(Write("msa-partial-2", "partial2.msa", partialTwo));
        var encoded = MsaWriter.Encode(partialLoaded.Media);
        var encodedImage = DiskImageLoader.Open(Write("msa-partial-encoded", "encoded.msa", encoded));
        bool partialSame = encodedImage.Info.Geometry.FirstTrack == 2
                           && encodedImage.Info.Geometry.Tracks == 2
                           && encodedImage.Info.Geometry.Sides == 1
                           && encodedImage.Info.Geometry.SectorsPerTrack == 9;
        for (int track = 2; track <= 3 && partialSame; track++)
        {
            for (int sector = 1; sector <= 9 && partialSame; sector++)
            {
                int offset = (((track - 2) * 1) * 9 + (sector - 1)) * DataBytes;
                partialSame = PayloadOf(encodedImage.Media.GetTrack(track, 0)!, sector)
                    .SequenceEqual(PayloadOf(partialLoaded.Media.GetTrack(track, 0)!, sector))
                    && PayloadOf(encodedImage.Media.GetTrack(track, 0)!, sector)
                        .SequenceEqual(StLiteral(2, 1, 9).AsSpan(offset, DataBytes));
            }
        }

        Check(partialSame,
            "MsaWriter.Encode keeps a partial .msa at first track 2: both tracks round-trip with their payloads",
            $"{encodedImage.Info.Summary}; {string.Join("; ", encodedImage.Info.Flags)}");

        var msa12 = DiskImageLoader.Open(Write("msa-spt12", "spt12.msa",
            MsaLiteral(StLiteral(80, 2, 12), spt: 12, sides: 2)));
        Check(msa12.Info.Geometry.SectorsPerTrack == 12 && msa12.Info.Geometry.Sides == 2
              && msa12.Info.Geometry.TrackLength == 7_428
              && msa12.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
              && PayloadOf(msa12.Media.GetTrack(0, 0)!, 12).SequenceEqual(Pattern(0, 0, 12)),
            "a 12-spt .msa is admitted on the 7 428-byte row, flagged, payloads intact",
            $"{msa12.Info.Summary}; {string.Join("; ", msa12.Info.Flags)}");

        var flushPath = Write("msa-partial-flush", "flush.msa", partialTwo);
        var flushLoaded = DiskImageLoader.Open(flushPath);
        var written = Enumerable.Range(0, DataBytes).Select(index => (byte)(index * 7 + 2)).ToArray();
        var flushMap = flushLoaded.Media.GetTrack(2, 0)!;
        var flushWindow = flushMap.WindowOf(1)!.Value;
        flushLoaded.Media.Replace(2, 0, flushWindow.Start, Window(written), DiskLayout.WindowBytes);
        flushLoaded.Store.WriteSector(2, 0, 1, written);
        flushLoaded.Store.Flush();
        var flushed = DiskImageLoader.Open(flushPath);
        Check(flushed.Info.Geometry.FirstTrack == 2 && flushed.Info.Geometry.Tracks == 2
              && PayloadOf(flushed.Media.GetTrack(2, 0)!, 1).SequenceEqual(written)
              && PayloadOf(flushed.Media.GetTrack(3, 0)!, 1).SequenceEqual(PayloadOf(partialLoaded.Media.GetTrack(3, 0)!, 1)),
            "a sector write on a partial .msa flushes through MsaWriter and reloads with first track 2",
            $"{flushed.Info.Summary}; sector 1 = {Fingerprint(PayloadOf(flushed.Media.GetTrack(2, 0)!, 1))}");

        Console.WriteLine();
    }

    static void RefusedMsa(string what, byte[] bytes, string reason)
    {
        string path = Path.Combine(NewFolder("msa-refuse"), "refused.msa");
        File.WriteAllBytes(path, bytes);
        try
        {
            DiskImageLoader.Open(path);
            Check(false, $"a .msa with {what} is refused", "the load succeeded");
        }
        catch (ImageLoadException exception)
        {
            Check(exception.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase),
                $"a .msa with {what} is refused — '{reason}'", exception.Reason);
        }
    }

    // =========================================================================================
    // D3. `.dim` (§5.3)
    // =========================================================================================
    static void DimImage()
    {
        Console.WriteLine("The .dim reader — the 32-byte header is validated, and the body says the geometry");

        var st720 = StLiteral(80, 2, 9);
        WriteBpb(st720.AsSpan(0, DataBytes), spt: 9, sides: 2, totalSectors: 1440, label: "DIM BODY");
        var dim = DimLiteral(st720, 80, 1, 9, first: 0);
        var loaded = DiskImageLoader.Open(Write("dim", "disk.dim", dim));

        Check(loaded.Info.Format == ImageFormat.Dim && loaded.Info.Geometry.Tracks == 80
              && loaded.Info.Geometry.Sides == 2 && loaded.Info.Geometry.SectorsPerTrack == 9
              && !loaded.Info.Geometry.HighDensity && loaded.Info.Geometry.FirstTrack == 0,
            "a header saying 1 side over a two-sided body with a valid BPB loads the full 80 × 2 × 9 body",
            loaded.Info.Summary);

        int lastOffset = (((79 * 2) + 1) * 9 + 8) * DataBytes;
        Check(PayloadOf(loaded.Media.GetTrack(0, 0)!, 1).SequenceEqual(st720.AsSpan(0, DataBytes))
              && PayloadOf(loaded.Media.GetTrack(79, 1)!, 9).SequenceEqual(st720.AsSpan(lastOffset, DataBytes)),
            "every sector of the full body is read — no trailing body bytes are dropped",
            "track 0 sector 1 and track 79 side 1 sector 9 compared");

        var body10 = StLiteral(80, 2, 9);
        WriteBpb(body10.AsSpan(0, DataBytes), spt: 10, sides: 2, totalSectors: 1440, label: "BPB 10");
        var bpbImage = DiskImageLoader.Open(Write("dim-bpb", "bpb.dim", DimLiteral(body10, 80, 2, 9, first: 0))).Info;
        int bpbLast = (1440 - 1) * DataBytes;
        Check(bpbImage.Geometry.Tracks == 72 && bpbImage.Geometry.Sides == 2
              && bpbImage.Geometry.SectorsPerTrack == 10
              && PayloadOf(DiskImageLoader.Open(Write("dim-bpb2", "bpb2.dim", DimLiteral(body10, 80, 2, 9, first: 0)))
                  .Media.GetTrack(71, 1)!, 10).SequenceEqual(body10.AsSpan(bpbLast, DataBytes)),
            "a header saying 9 spt over a body BPB saying 10 loads 72 × 2 × 10 from the BPB",
            bpbImage.Summary);

        var hdBody = StLiteral(80, 2, 18);
        WriteBpb(hdBody.AsSpan(0, DataBytes), spt: 18, sides: 2, totalSectors: 2880, label: "DIM HD");
        var hdImage = DiskImageLoader.Open(Write("dim-hd", "hd.dim", DimLiteral(hdBody, 80, 2, 18, first: 0))).Info;
        Check(hdImage.Geometry.HighDensity && hdImage.Geometry.TrackLength == HighDensityBytes
              && hdImage.Geometry.SectorsPerTrack == 18,
            "an 18-sector body BPB is HD — the header's DD/HD byte is not consulted",
            $"{hdImage.Geometry.TrackLength:N0}-byte track, {hdImage.Geometry.SectorsPerTrack} spt");

        var used = DimLiteral(st720, 80, 2, 9, first: 0);
        used[0x03] = 1;
        RefusedDim("the 'used sectors' byte set", used, "used sectors");

        var shortFile = DimLiteral(st720, 80, 2, 9, first: 0);
        Array.Resize(ref shortFile, shortFile.Length - 1_024);
        RefusedDim("a body matching no BPB, size row or guess", shortFile, "matches no BPB");

        var noPartial = DiskImageLoader.Open(Write("dim-no-partial", "no-partial.dim",
            DimLiteral(st720, 80, 2, 9, first: 2))).Info;
        Check(noPartial.Geometry.FirstTrack == 0 && noPartial.Geometry.Tracks == 80
              && noPartial.Provenance.Geometry != GeometrySource.Partial
              && !noPartial.Flags.Any(flag => flag.StartsWith("partial:")),
            "a header first track of 2 on a full 80-track body loads 80 × 2 × 9 from track 0 — no partial",
            $"{noPartial.Summary}; {noPartial.Provenance.Row}");

        var body78 = StLiteral(80, 1, 9).AsSpan(2 * 9 * DataBytes).ToArray();
        var guessed = DiskImageLoader.Open(Write("dim-guess", "guessed.dim",
            DimLiteral(body78, 80, 2, 9, first: 2))).Info;
        Check(guessed.Geometry.Tracks == 78 && guessed.Geometry.Sides == 1
              && guessed.Geometry.SectorsPerTrack == 9 && guessed.Geometry.FirstTrack == 0,
            "a 78-track body with no valid BPB is Steem's guess: 78 × 1 × 9 from track 0",
            $"{guessed.Summary}; {string.Join("; ", guessed.Flags)}");

        var dim12Body = StLiteral(80, 2, 12);
        WriteBpb(dim12Body.AsSpan(0, DataBytes), spt: 12, sides: 2, totalSectors: 1920, label: "DIM 12");
        var dim12 = DiskImageLoader.Open(Write("dim-spt12", "spt12.dim",
            DimLiteral(dim12Body, 80, 2, 12, first: 0)));
        Check(dim12.Info.Geometry.SectorsPerTrack == 12 && dim12.Info.Geometry.Sides == 2
              && dim12.Info.Geometry.TrackLength == 7_428
              && dim12.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
              && PayloadOf(dim12.Media.GetTrack(0, 0)!, 12).SequenceEqual(Pattern(0, 0, 12)),
            "a 12-spt .dim is admitted on the 7 428-byte row, flagged, payloads intact",
            $"{dim12.Info.Summary}; {string.Join("; ", dim12.Info.Flags)}");

        Console.WriteLine();
    }

    static void RefusedDim(string what, byte[] bytes, string reason)
    {
        string path = Path.Combine(NewFolder("dim-refuse"), "refused.dim");
        File.WriteAllBytes(path, bytes);
        try
        {
            DiskImageLoader.Open(path);
            Check(false, $"a .dim with {what} is refused", "the load succeeded");
        }
        catch (ImageLoadException exception)
        {
            Check(exception.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase),
                $"a .dim with {what} is refused — '{reason}'", exception.Reason);
        }
    }

    // =========================================================================================
    // E1. `.stx` (§5.4) — the Pawn 2.1's record, and the sector-only branch
    // =========================================================================================
    static void StxImage()
    {
        Console.WriteLine("The .stx reader — the Pawn 2.1's track 0, the track image and the table");

        var loaded = DiskImageLoader.Open(Write("stx", "pawn.stx", PawnLiteral()));
        var info = loaded.Info;
        var map = loaded.Media.GetTrack(0, 0)!;

        Check(info.Format == ImageFormat.Stx && map.Length == PawnTrackBytes,
            "the Pawn 2.1's track 0 is 6 283 bytes — MFMSize is the map's length, not 6 250",
            $"{map.Length:N0} bytes of track");
        Check(map.SectorCount == PawnSectorCount,
            "and carries nine sectors", $"{map.SectorCount} ID fields");
        Check(info.Provenance.Gaps == GapSource.AsDumped && info.Provenance.FdcStatus == FdcStatusSource.FromImage
              && info.Provenance.Timing == TimingSource.Declared,
            "a track image is read as dumped, its FDC status is the image's, its timing is declared",
            info.Provenance.Row);
        Check(info.Provenance.Row.Contains("timing: declared"),
            "ReadTime is recorded as 'timing: declared' and its whole-sector value reaches the data blocks",
            info.Provenance.Row);

        bool declaredTimes = true;
        for (int sector = 1; sector <= PawnSectorCount; sector++)
        {
            int expectedTicks = (16_306 + ((sector - 1) * 40)) * 32;
            var dataBlock = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == sector);
            if (dataBlock.ReadTicks != expectedTicks)
            {
                declaredTimes = false;
                Console.WriteLine($"  sector {sector}: ReadTicks {dataBlock.ReadTicks}, expected {expectedTicks}");
            }
        }

        Check(declaredTimes,
            "every sector carries its own descriptor's ReadTime × 32 ticks, not the track's default",
            "nine sectors, 16 306 + 40·(n−1) µs × 32 ticks");

        var idam = map.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 1);
        Check((idam.Start + 1) * 8 == 1_264,
            "sector 1's ID field sits where the descriptor says: bit 1 264 is byte 158, just after its $FE",
            $"$FE at byte {idam.Start}, the ID starts at {(idam.Start + 1) * 8} bits");

        var second = map.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 2);
        Check((second.Start + 1) * 8 == 6_496,
            "and sector 2's at bit 6 496 (byte 812) — the study's second datum reproduces, a 654-byte pitch",
            $"$FE at byte {second.Start}, the ID starts at {(second.Start + 1) * 8} bits");

        var field = map.Blocks.First(block => block.Kind == BlockKind.IdField && block.Sector == 1);
        Check(map.Bytes[field.Start] == 0 && map.Bytes[field.Start + 1] == 0
              && map.Bytes[field.Start + 2] == 1 && map.Bytes[field.Start + 3] == 2,
            "the ID is 0/0/1 with size code 2 — 512 bytes, carried not masked",
            $"${map.Bytes[field.Start]:X2} ${map.Bytes[field.Start + 1]:X2} ${map.Bytes[field.Start + 2]:X2} ${map.Bytes[field.Start + 3]:X2}");

        int crc = (map.Bytes[field.Start + 4] << 8) | map.Bytes[field.Start + 5];
        Check(crc == 0xCA6F,
            "and its CRC is $CA6F — the study's '0x6FCA' is the same two bytes read little-endian",
            $"bytes ${map.Bytes[field.Start + 4]:X2} ${map.Bytes[field.Start + 5]:X2}");

        // A sector-only .stx: the same per-spt table as a .st, with the image's IDs and status.
        var sectorOnly = DiskImageLoader.Open(Write("stx-sectors", "sectors.stx", SectorOnlyLiteral())).Info;
        var synthetic = DiskImageLoader.Open(Write("stx-sectors-2", "sectors2.stx", SectorOnlyLiteral()))
            .Media.GetTrack(0, 0)!;
        Check(sectorOnly.Provenance.Gaps == GapSource.Synthetic && synthetic.Length == TrackBytes
              && synthetic.SectorCount == 9,
            "a sector-only .stx is laid down by §4's row — synthetic gaps, nine sectors, 6 250 bytes",
            $"{synthetic.Length:N0} bytes; {sectorOnly.Provenance.Row}");
        Check(TrackAssemblerSectorStart(synthetic, 1) == 60 + 12,
            "and its sector 1 sits at PostIndexGap + RecordLength × 0 — Steem's placement rule",
            $"12-byte lock-up then the A1 run at byte {TrackAssemblerSectorStart(synthetic, 1)}");

        var slow1 = synthetic.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
        var slow2 = synthetic.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 2);
        var nominal3 = synthetic.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 3);
        Check(slow1.ReadTicks == 16_306 * 32 && slow2.ReadTicks == 17_172 * 32 && nominal3.ReadTicks == 0,
            "a sector-only .stx carries its ReadTimes too, and a zero keeps the track's own cadence",
            $"{slow1.ReadTicks}, {slow2.ReadTicks}, {nominal3.ReadTicks} ticks");

        var flags = DiskImageLoader.Open(Write("stx-flags", "flags.stx", FlagsLiteral()))
            .Media.GetTrack(0, 0)!;
        var crcId = flags.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 2);
        var rnfId = flags.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 3);
        var deleted = flags.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4);
        Check(crcId.Flags.HasFlag(BlockFlags.CrcError),
            "status bit 3 becomes BlockFlags.CrcError on sector 2's ID", $"{crcId.Flags}");
        Check(rnfId.Flags.HasFlag(BlockFlags.Rnf),
            "status bit 4 becomes BlockFlags.Rnf on sector 3's ID", $"{rnfId.Flags}");
        Check(deleted.Flags.HasFlag(BlockFlags.Deleted),
            "status bit 5 becomes BlockFlags.Deleted on sector 4's data field", $"{deleted.Flags}");
        Check(flags.HasMask && flags.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 5)
                .Flags.HasFlag(BlockFlags.Fuzzy),
            "and status bit 7 becomes BlockFlags.Fuzzy plus a mask on the map",
            $"{flags.Mask?.Length ?? 0} mask bytes");

        RefusedStx("a track block that runs past the file", TruncatedStx(), "runs past");
        RefusedStx("a declared track length of zero", ZeroLengthStx(), "length of zero");

        // A track with no image and no sector is an unformatted track, not a refusal: the media
        // represents it by having no map there (measured — Pang has four and Theme Park two).
        var blank = DiskImageLoader.Open(Write("stx-blank", "blank.stx", EmptyStx()));
        Check(blank.Media.GetTrack(0, 0) is null && blank.Info.Flags.Any(flag => flag.Contains("blank track")),
            "a sector count of zero with no track image is a blank track, flagged — the disk still loads",
            string.Join("; ", blank.Info.Flags));

        Console.WriteLine();
    }

    /// <summary>
    /// #358: the writer carries every descriptor field the reader preserves — ReadTime, the fuzzy
    /// mask, the RNF flag — and keeps a simple track simple, through Encode → DiskImageLoader.Open.
    /// </summary>
    static void StxWriterImage()
    {
        Console.WriteLine("The .stx writer — ReadTime, fuzzy mask, RNF and simple tracks survive a round trip");

        var pawn = DiskImageLoader.Open(Write("stxw-pawn", "pawn.stx", PawnLiteral()));
        var pawnMap = pawn.Media.GetTrack(0, 0)!;
        var pawnAfter = DiskImageLoader.Open(Write("stxw-pawn-out", "pawn-out.stx", StxWriter.Encode(pawn.Media)))
            .Media.GetTrack(0, 0)!;
        bool pawnTimes = pawnAfter.Length == pawnMap.Length && pawnAfter.Bytes.SequenceEqual(pawnMap.Bytes);
        for (int sector = 1; sector <= PawnSectorCount && pawnTimes; sector++)
        {
            int expected = (16_306 + ((sector - 1) * 40)) * 32;
            var block = pawnAfter.Blocks.FirstOrDefault(b => b.Kind == BlockKind.Data && b.Sector == sector);
            pawnTimes = block != default && block.ReadTicks == expected;
        }

        Check(pawnTimes,
            "the Pawn's track image and all nine ReadTimes (16 306 + 40·(n−1) µs × 32 ticks) survive StxWriter",
            $"{pawnAfter.Length:N0} bytes, nine ReadTicks compared");

        var sectorOnly = DiskImageLoader.Open(Write("stxw-sectors", "sectors.stx", SectorOnlyLiteral()));
        var sectorAfter = DiskImageLoader.Open(Write("stxw-sectors-out", "sectors-out.stx", StxWriter.Encode(sectorOnly.Media)))
            .Media.GetTrack(0, 0)!;
        var slow1 = sectorAfter.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
        var slow2 = sectorAfter.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 2);
        var nominal3 = sectorAfter.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 3);
        Check(slow1.ReadTicks == 16_306 * 32 && slow2.ReadTicks == 17_172 * 32 && nominal3.ReadTicks == 0,
            "a sector-only .stx round trip keeps ReadTime on both shapes and a zero stays zero",
            $"{slow1.ReadTicks}, {slow2.ReadTicks}, {nominal3.ReadTicks} ticks");

        var stxSimple12 = DiskImageLoader.Open(Write("stx-simple-12", "simple12.stx", SimpleLiteral(12, 7_428)));
        var stxSector12 = DiskImageLoader.Open(Write("stx-sector-only-12", "sectors12.stx", SectorOnlyLiteral(12)));
        bool stx12 = stxSimple12.Info.Geometry.SectorsPerTrack == 12
                     && stxSimple12.Info.Geometry.TrackLength == 7_428
                     && stxSimple12.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
                     && stxSimple12.Media.GetTrack(0, 0)!.Length == 7_428
                     && PayloadOf(stxSimple12.Media.GetTrack(0, 0)!, 12).SequenceEqual(Pattern(0, 0, 12))
                     && stxSector12.Info.Geometry.SectorsPerTrack == 12
                     && stxSector12.Info.Geometry.TrackLength == 7_428
                     && stxSector12.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
                     && stxSector12.Media.GetTrack(0, 0)!.Length == 7_428
                     && PayloadOf(stxSector12.Media.GetTrack(0, 0)!, 12).SequenceEqual(Pattern(0, 0, 12));
        Check(stx12,
            "a simple and a sector-only 12-spt .stx load on the 7 428-byte row, flagged, payloads intact",
            $"{stxSimple12.Info.Summary}; {stxSector12.Info.Summary}");

        var flagsSource = DiskImageLoader.Open(Write("stxw-flags", "flags.stx", FlagsLiteral())).Media.GetTrack(0, 0)!;
        var flagsAfter = DiskImageLoader.Open(Write("stxw-flags-out", "flags-out.stx", StxWriter.Encode(
                DiskImageLoader.Open(Write("stxw-flags2", "flags2.stx", FlagsLiteral())).Media)))
            .Media.GetTrack(0, 0)!;
        bool maskSame = flagsSource.HasMask && flagsAfter.HasMask
                        && flagsSource.Mask!.Value.AsSpan().SequenceEqual(flagsAfter.Mask!.Value.AsSpan());
        var crcId = flagsAfter.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 2);
        var rnfId = flagsAfter.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 3);
        var deleted = flagsAfter.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4);
        var fuzzyId = flagsAfter.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 5);
        Check(maskSame && crcId.Flags.HasFlag(BlockFlags.CrcError) && rnfId.Flags.HasFlag(BlockFlags.Rnf)
              && deleted.Flags.HasFlag(BlockFlags.Deleted) && fuzzyId.Flags.HasFlag(BlockFlags.Fuzzy),
            "the writer emits the fuzzy mask (fuzzyCount = 512) and keeps CRC/RNF/deleted/fuzzy on their blocks",
            $"{flagsAfter.Mask?.Length ?? 0} mask bytes");

        var timingTable = new ushort[32];
        for (int index = 0; index < timingTable.Length; index++)
        {
            timingTable[index] = index switch { 0 => 0x007E, 1 => 0x0081, _ => 0x007F };
        }

        var timingSource = DiskImageLoader.Open(Write("stxw-timing", "timing.stx", TimingLiteral(timingTable)));
        var timingMap = timingSource.Media.GetTrack(0, 0)!;
        var timingBlock = timingMap.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
        Check(timingBlock.Timing is { Length: 32 } parsedTiming
              && parsedTiming.SequenceEqual(timingTable)
              && timingBlock.Flags.HasFlag(BlockFlags.VariableTime)
              && timingSource.Info.Flags.Any(flag => flag.StartsWith("timing:")),
            "a revision-2 timing record at the track's end parses onto sector 1's data block (32 values, VariableTime)",
            $"{timingSource.Info.Provenance.Row}; {string.Join("; ", timingSource.Info.Flags)}");

        var timingBytes = StxWriter.Encode(timingSource.Media);
        var timingAfter = DiskImageLoader.Open(Write("stxw-timing-out", "timing-out.stx", timingBytes));
        var timingBlockAfter = timingAfter.Media.GetTrack(0, 0)!
            .Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
        Check(timingBlockAfter.Timing is { Length: 32 } rebound
              && rebound.SequenceEqual(timingTable)
              && timingBlockAfter.Flags.HasFlag(BlockFlags.VariableTime)
              && timingAfter.Info.Flags.Any(flag => flag.StartsWith("timing:")),
            "StxWriter emits TimingFlags 5 / TimingSize 68 and the 64-byte table after the payloads; it reloads equal",
            $"{timingAfter.Info.Provenance.Row}");

        var simpleSource = DiskImageLoader.Open(Write("stxw-simple", "simple.stx", SimpleLiteral(10)));
        var simpleMap = simpleSource.Media.GetTrack(0, 0)!;
        Check(simpleMap.Simple,
            "a simple .stx track (flag bits 0 and 6 clear) is flagged Simple on its map",
            $"{simpleMap.SectorCount} sectors, {simpleMap.Length:N0} bytes");

        var simpleEncoded = StxWriter.Encode(simpleSource.Media);
        var simpleReloaded = DiskImageLoader.Open(Write("stxw-simple-out", "simple-out.stx", simpleEncoded));
        var simpleAfter = simpleReloaded.Media.GetTrack(0, 0)!;
        int simpleFlags = simpleEncoded[16 + 10] | (simpleEncoded[16 + 11] << 8);
        Check(simpleAfter.Simple && simpleAfter.SectorCount == 10 && simpleAfter.Bytes.SequenceEqual(simpleMap.Bytes)
              && (simpleFlags & 0x41) == 0
              && simpleReloaded.Info.Flags.Any(flag => flag.StartsWith("simple tracks:")),
            "the writer emits a simple track as simple: flags 0, ten sectors, payloads direct, reloads Simple",
            $"flags ${simpleFlags:X4}, {simpleAfter.Length:N0} bytes, {string.Join("; ", simpleReloaded.Info.Flags)}");

        Console.WriteLine();
    }

    static int TrackAssemblerSectorStart(TrackMap map, int sector) =>
        map.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == sector).Start - 3;

    static void RefusedStx(string what, byte[] bytes, string reason)
    {
        string path = Path.Combine(NewFolder("stx-refuse"), "refused.stx");
        File.WriteAllBytes(path, bytes);
        try
        {
            DiskImageLoader.Open(path);
            Check(false, $"a .stx with {what} is refused", "the load succeeded");
        }
        catch (ImageLoadException exception)
        {
            Check(exception.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase),
                $"a .stx with {what} is refused — '{reason}'", exception.Reason);
        }
    }

    // =========================================================================================
    // E2. `.stt` (§5.5)
    // =========================================================================================
    static void SttImage()
    {
        Console.WriteLine("The .stt reader — a raw section and a sector section, and nothing it does not carry");

        var raw = DiskFormat.SyntheticTrack(1, 0, DiskFormat.Of(9, false)!.Value, sector => Pattern(1, 0, sector));
        var sttPath = Write("stt", "disk.stt", SttLiteral(raw));
        var loaded = DiskImageLoader.Open(sttPath);
        var info = loaded.Info;

        Check(info.Format == ImageFormat.Stt && info.Provenance.Gaps == GapSource.Mixed
              && info.Provenance.FdcStatus == FdcStatusSource.Recomputed,
            "a raw track is as dumped and a sector-only one synthesised, so the disk says 'mixed'; its FDC status is recomputed — .stt carries no status",
            info.Provenance.Row);
        Check(info.Provenance.Fuzzy == FuzzySource.None && info.Provenance.Timing == TimingSource.Nominal,
            "no fuzzy mask and no timing record: the fields do not exist in the format",
            info.Provenance.Row);

        var track1 = loaded.Media.GetTrack(1, 0)!;
        Check(track1.Bytes.SequenceEqual(raw),
            "the raw section's bytes are the track, byte for byte", Fingerprint(track1.Bytes.AsSpan()));

        var track0 = loaded.Media.GetTrack(0, 0)!;
        bool allNine = track0.SectorCount == 9 && track0.Length == TrackBytes;
        for (int sector = 1; sector <= 9 && allNine; sector++)
        {
            allNine = PayloadOf(track0, sector).SequenceEqual(Pattern(0, 0, sector));
        }

        Check(allNine,
            "the sector-only track is laid down by the per-spt row, all nine payloads from the 10-byte sector entries",
            $"{track0.SectorCount} sectors over {track0.Length:N0} bytes");

        var sttPayload = Enumerable.Range(0, DataBytes).Select(index => (byte)(index * 9 + 4)).ToArray();
        var sttWindow = track0.WindowOf(1)!.Value;
        loaded.Media.Replace(0, 0, sttWindow.Start, Window(sttPayload), DiskLayout.WindowBytes);
        loaded.Store.WriteSector(0, 0, 1, sttPayload);
        loaded.Store.Flush();
        var sttReloaded = DiskImageLoader.Open(sttPath);
        Check(PayloadOf(sttReloaded.Media.GetTrack(0, 0)!, 1).SequenceEqual(sttPayload)
              && PayloadOf(sttReloaded.Media.GetTrack(0, 0)!, 2).SequenceEqual(Pattern(0, 0, 2))
              && sttReloaded.Media.GetTrack(1, 0)!.Bytes.SequenceEqual(raw),
            "a sector write on a .stt sector section goes back to the file and reloads with its neighbours intact",
            $"sector 1 = {Fingerprint(PayloadOf(sttReloaded.Media.GetTrack(0, 0)!, 1))}");

        // Descriptor order, own IDs and payload lengths (Steem's GetIDFields/SeekSector order).
        int[] order = [2, 5, 7, 1, 4, 9, 3, 8, 6];
        var ordered = SttCustom(order.Select(sector =>
            (Track: 0, Side: 0, Sector: sector, SizeCode: 2, Length: DataBytes, Data: Pattern(0, 0, sector))).ToList());
        var orderedMap = DiskImageLoader.Open(Write("stt-order", "order.stt", ordered)).Media.GetTrack(0, 0)!;
        var orderedIds = orderedMap.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector > 0)
            .OrderBy(block => block.Start).ToArray();
        bool orderOk = orderedIds.Select(block => block.Sector).SequenceEqual(order) && orderedMap.Length == TrackBytes;
        foreach (int sector in order)
        {
            var field = orderedMap.Blocks.First(block => block.Kind == BlockKind.IdField && block.Sector == sector);
            orderOk &= orderedMap.Bytes[field.Start] == 0 && orderedMap.Bytes[field.Start + 1] == 0
                       && orderedMap.Bytes[field.Start + 2] == (byte)sector && orderedMap.Bytes[field.Start + 3] == 2
                       && TrackAssembler.Payload(orderedMap, sector).SequenceEqual(Pattern(0, 0, sector));
        }

        Check(orderOk,
            "an STT sector section is laid down in file order (2,5,7,1,4,9,3,8,6) with each descriptor's own ID and payload",
            string.Join(" ", orderedIds.Select(block => block.Sector)));

        var three = SttCustom([(0, 0, 2, 2, DataBytes, Pattern(0, 0, 2)), (0, 0, 5, 2, DataBytes, Pattern(0, 0, 5)),
            (0, 0, 7, 2, DataBytes, Pattern(0, 0, 7))]);
        var threeMap = DiskImageLoader.Open(Write("stt-3", "three.stt", three)).Media.GetTrack(0, 0)!;
        Check(threeMap.SectorCount == 3 && threeMap.Length == TrackBytes
              && threeMap.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector > 0)
                  .OrderBy(block => block.Start).Select(block => block.Sector).SequenceEqual(new[] { 2, 5, 7 })
              && TrackAssembler.Payload(threeMap, 5).SequenceEqual(Pattern(0, 0, 5)),
            "a 3-sector STT track (IDs 2, 5, 7) is admitted on Steem's default 60/614 placement in a 6 250-byte track",
            $"{threeMap.SectorCount} sectors over {threeMap.Length:N0} bytes");

        var twelveStt = SttCustom(Enumerable.Range(1, 12).Select(sector =>
            (Track: 0, Side: 0, Sector: sector, SizeCode: 2, Length: DataBytes, Data: Pattern(0, 0, sector))).ToList());
        var twelveSttImage = DiskImageLoader.Open(Write("stt-12", "twelve.stt", twelveStt));
        var twelveSttMap = twelveSttImage.Media.GetTrack(0, 0)!;
        Check(twelveSttMap.SectorCount == 12 && twelveSttMap.Length == 7_428
              && twelveSttImage.Info.Geometry.SectorsPerTrack == 12
              && twelveSttImage.Info.Geometry.TrackLength == 7_428
              && twelveSttImage.Info.Flags.Any(flag => flag.Contains("admitted for compatibility"))
              && TrackAssembler.Payload(twelveSttMap, 12).SequenceEqual(Pattern(0, 0, 12)),
            "a 12-sector STT track uses the 7 428-byte compatibility row, flagged, payloads intact",
            $"{twelveSttImage.Info.Summary}; {string.Join("; ", twelveSttImage.Info.Flags)}");

        var shortData = Enumerable.Range(1, 9).Select(sector =>
            (Track: 0, Side: 0, Sector: sector, SizeCode: 1, Length: 256, Data: Pattern(0, 0, sector)[..256])).ToList();
        var stt256Path = Write("stt-256", "small.stt", SttCustom(shortData));
        var stt256 = DiskImageLoader.Open(stt256Path);
        var stt256Map = stt256.Media.GetTrack(0, 0)!;
        var stt256Block = stt256Map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
        Check(stt256Map.SectorCount == 9 && stt256Block.Length == 257
              && TrackAssembler.Payload(stt256Map, 1).Length == 256
              && TrackAssembler.Payload(stt256Map, 1).SequenceEqual(Pattern(0, 0, 1)[..256])
              && stt256.Store is MediaStore,
            "a 256-byte size-code-1 STT sector has a 257-byte data block and a 256-byte payload — never padded to 512",
            $"block {stt256Block.Length} bytes, payload {TrackAssembler.Payload(stt256Map, 1).Length}");

        var replacement256 = Enumerable.Range(0, 256).Select(index => (byte)(index * 5 + 9)).ToArray();
        var sizeBefore = new FileInfo(stt256Path).Length;
        stt256.Store.WriteSector(0, 0, 1, replacement256);
        stt256.Store.Flush();
        var stt256After = DiskImageLoader.Open(stt256Path);
        var stt256AfterMap = stt256After.Media.GetTrack(0, 0)!;
        Check(new FileInfo(stt256Path).Length == sizeBefore
              && TrackAssembler.Payload(stt256AfterMap, 1).SequenceEqual(replacement256)
              && TrackAssembler.Payload(stt256AfterMap, 2).SequenceEqual(Pattern(0, 0, 2)[..256]),
            "a sector write to a 256-byte STT site patches its 256 bytes, not 512 over the next payload",
            $"{sizeBefore:N0} bytes unchanged; sector 1 = {Fingerprint(TrackAssembler.Payload(stt256AfterMap, 1))}");

        var mismatched = SttCustom(Enumerable.Range(1, 9).Select(sector =>
            (Track: 1, Side: 0, Sector: sector, SizeCode: 2, Length: DataBytes, Data: Pattern(0, 0, sector))).ToList());
        var mismatchedImage = DiskImageLoader.Open(Write("stt-track-mismatch", "mismatch.stt", mismatched));
        var mismatchedMap = mismatchedImage.Media.GetTrack(0, 0)!;
        var mismatchedField = mismatchedMap.Blocks.First(block => block.Kind == BlockKind.IdField && block.Sector == 1);
        Check(mismatchedMap.Bytes[mismatchedField.Start] == 1 && mismatchedMap.Bytes[mismatchedField.Start + 2] == 1
              && mismatchedImage.Info.Flags.Any(flag => flag.Contains("carries ID track 1")),
            "an STT descriptor whose ID track is 1 on record track 0 is written as track 1 — the search will not serve it on track 0",
            $"ID track byte {mismatchedMap.Bytes[mismatchedField.Start]}; {string.Join("; ", mismatchedImage.Info.Flags)}");

        var mixedRaw = DiskFormat.SyntheticTrack(0, 0, DiskFormat.Of(9, false)!.Value, sector => Pattern(0, 0, sector));
        var mixed = SttCustom([(0, 0, 1, 2, DataBytes, Pattern(0, 0, 1))], raw: mixedRaw, rawOnRecord: true);
        var mixedMap = DiskImageLoader.Open(Write("stt-mixed-track", "mixed.stt", mixed)).Media.GetTrack(0, 0)!;
        Check(mixedMap.Bytes.SequenceEqual(mixedRaw) && mixedMap.Length == TrackBytes,
            "a track carrying both a raw section and a sector section keeps the raw bytes byte-identical",
            $"{mixedMap.Length:N0} bytes, {Fingerprint(mixedMap.Bytes.AsSpan())}");

        RefusedStt("a record that does not start TRCK", BadSttMagic(), "TRCK");

        Console.WriteLine();
    }

    static void RefusedStt(string what, byte[] bytes, string reason)
    {
        string path = Path.Combine(NewFolder("stt-refuse"), "refused.stt");
        File.WriteAllBytes(path, bytes);
        try
        {
            DiskImageLoader.Open(path);
            Check(false, $"a .stt with {what} is refused", "the load succeeded");
        }
        catch (ImageLoadException exception)
        {
            Check(exception.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase),
                $"a .stt with {what} is refused — '{reason}'", exception.Reason);
        }
    }

    // =========================================================================================
    // F. The mask (§7): five reads, five values; one schedule, one stream.
    // =========================================================================================
    static void TheMask()
    {
        Console.WriteLine("The mask — mixed at read time from machine state, never from a clock or a Random");

        var media = DiskImageLoader.Open(Write("mask", "flags.stx", FlagsLiteral())).Media;
        var map = media.GetTrack(0, 0)!;
        int start = map.DataFieldStart(5) + 1;

        int maskByte = map.Mask is { Length: > 0 } mask ? mask[start] : -1;
        Check(map.HasMask && maskByte is >= 0 and not 0xFF,
            "the fuzzy sector's bytes carry a mask that is not all-stable",
            $"mask byte at {start} = ${maskByte:X2}");

        var drive = new DiskDrive(DriveProfile.Standard, media);
        var five = Enumerable.Range(0, 5).Select(_ => drive.TrackByte(start)).ToArray();
        Check(five.Distinct().Count() > 1,
            "five reads of one fuzzy byte give five values", string.Join(" ", five.Select(v => $"${v:X2}")));

        var stable = Enumerable.Range(0, 5).Select(_ => drive.TrackByte(start + 101)).ToArray();
        Check(stable.Distinct().Count() == 1,
            "a stable byte beside it reads the same five times", $"${stable[0]:X2}");

        var again = new DiskDrive(DriveProfile.Standard, DiskImageLoader.Open(Write("mask-2", "flags2.stx", FlagsLiteral())).Media);
        var repeat = Enumerable.Range(0, 5).Select(_ => again.TrackByte(start)).ToArray();
        Check(five.SequenceEqual(repeat),
            "and two runs of the same schedule read byte-identically — the mixer is machine state only",
            string.Join(" ", repeat.Select(v => $"${v:X2}")));

        var plain = DiskImageLoader.Open(Write("no-mask", "plain.st", StLiteral(80, 2, 9))).Media.GetTrack(0, 0)!;
        var plainDrive = new DiskDrive(DriveProfile.Standard, DiskImageLoader.Open(Write("no-mask-2", "plain2.st", StLiteral(80, 2, 9))).Media);
        Check(!plain.HasMask && Enumerable.Range(0, 5).Select(_ => plainDrive.TrackByte(200)).Distinct().Count() == 1,
            "a synthesised track has no mask, and its bytes never move",
            $"{plain.Blocks.Length} blocks, no mask");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. The store (§8): in place, copy-on-write, the sidecar, the read-only directory.
    // =========================================================================================
    static void TheStore()
    {
        Console.WriteLine("The store — a sector in place, a raw write to a new .stx, the .wpt sidecar");

        string folder = NewFolder("store");
        string path = Path.Combine(folder, "game.st");
        var bytes = StLiteral(80, 2, 9);
        File.WriteAllBytes(path, bytes);
        var loaded = DiskImageLoader.Open(path);
        var store = loaded.Store;

        Check(!store.WriteProtected && !File.Exists(path + ".wpt"),
            "a missing .wpt means writable", store.Persistent ? "no sidecar, tab open" : "session-only");

        var payload = Enumerable.Range(0, DataBytes).Select(index => (byte)(index * 3 + 1)).ToArray();
        int dataStart = DiskLayout.SectorOffset(1) + DiskLayout.WindowOffsetInSector;
        loaded.Media.Replace(0, 0, dataStart, Window(payload), DiskLayout.WindowBytes);
        store.WriteSector(0, 0, 1, payload);
        store.Flush();

        var after = File.ReadAllBytes(path);
        bool window = after.AsSpan((0 - 1 + 1) * DataBytes, DataBytes).SequenceEqual(payload);
        bool rest = after.AsSpan(DataBytes).SequenceEqual(bytes.AsSpan(DataBytes));
        Check(after.Length == bytes.Length && window && rest,
            "a sector write goes back in place: 512 bytes changed, the other 737 280 identical",
            $"{after.Length:N0} bytes, sector 1 rewritten, {Differences(after, bytes)} differ");

        store.SetWriteProtected(true);
        Check(store.WriteProtected && File.Exists(path + ".wpt")
              && File.ReadAllText(path + ".wpt").Trim() == "protected",
            "the tab is one line in <image>.wpt", File.Exists(path + ".wpt") ? File.ReadAllText(path + ".wpt").Trim() : "(absent)");
        Check(DiskImageLoader.Open(path).Store.WriteProtected,
            "and a re-mount reads the tab back from the sidecar");

        // A raw write: a new .stx, the original untouched, the new file's own sidecar.
        var original = File.ReadAllBytes(path);
        var track = DiskLayout.StandardTrack(0, 0);
        Array.Fill(track, DiskLayout.Gap, 6_000, 250);
        loaded.Media.ReplaceTrack(0, 0, track);
        var result = store.WriteTrack(0, 0, track);

        Check(result.Kind == WriteBackKind.NewFile && result.Path is not null && result.Path.EndsWith("game.stx"),
            "a raw write creates a new .stx beside the source", $"{result.Kind}: {result.Path}");
        Check(result.Path is not null && File.ReadAllBytes(path).SequenceEqual(original),
            "and the original is byte-identical — copy-on-write, never an overwrite");
        Check(result.Path is not null && File.Exists(result.Path + ".wpt")
              && File.ReadAllText(result.Path + ".wpt").Trim() == "protected",
            "the new file carries its own .wpt with the current tab",
            result.Path is null ? "(no path)" : File.ReadAllText(result.Path + ".wpt").Trim());

        if (result.Path is { } created)
        {
            var reread = DiskImageLoader.Open(created);
            var map = reread.Media.GetTrack(0, 0)!;
            Check(reread.Info.Format == ImageFormat.Stx && map.Bytes.SequenceEqual(track),
                "and the new .stx reads back as the track that was written — a full track image",
                $"{map.Length:N0} bytes, {map.SectorCount} sectors, {reinterpret(created)}");

            static string reinterpret(string created) => $"format {DiskImageLoader.Open(created).Info.Format}";
        }

        // The read-only directory: session-only, and the store says so. POSIX modes only — a Windows
        // host answers through ACLs, and this check runs where validate.sh runs.
        if (!OperatingSystem.IsWindows())
        {
            string locked = NewFolder("store-ro");
            string lockedPath = Path.Combine(locked, "readonly.st");
            File.WriteAllBytes(lockedPath, StLiteral(80, 2, 9));
            var fileMode = File.GetUnixFileMode(locked);
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            try
            {
                var session = DiskImageLoader.Open(lockedPath);
                bool refused = session.Store.WriteTrack(0, 0, DiskLayout.StandardTrack(0, 0)).Kind == WriteBackKind.Refused;
                session.Store.SetWriteProtected(true);
                Check(!session.Store.Persistent && refused && !File.Exists(lockedPath + ".wpt"),
                    "a read-only directory is session-only: no new file, no sidecar, the tab held in memory",
                    $"Persistent = {session.Store.Persistent}, WriteTrack = {(refused ? "Refused" : "written")}, "
                    + $"tab = {session.Store.WriteProtected}");
            }
            finally
            {
                File.SetUnixFileMode(locked, fileMode);
            }
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // The literals.
    // =========================================================================================

    /// <summary>A deterministic payload byte: one rule, so a wrong byte names itself.</summary>
    static byte PatternByte(int track, int side, int sector, int index) =>
        (byte)((track * 7 + side * 3 + sector * 11 + index * 5) & 0xFF);

    static byte[] Pattern(int track, int side, int sector)
    {
        var bytes = new byte[DataBytes];
        for (int index = 0; index < bytes.Length; index++)
        {
            bytes[index] = PatternByte(track, side, sector, index);
        }

        return bytes;
    }

    /// <summary>A <c>.st</c>: the sectors in logical order, track-major side-minor, and nothing else.</summary>
    static byte[] StLiteral(int tracks, int sides, int spt)
    {
        var bytes = new byte[(long)tracks * sides * spt * DataBytes];
        int at = 0;
        for (int track = 0; track < tracks; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                for (int sector = 1; sector <= spt; sector++)
                {
                    Pattern(track, side, sector).CopyTo(bytes, at);
                    at += DataBytes;
                }
            }
        }

        return bytes;
    }

    /// <summary>The DOS BPB of §3.3, written where a real boot sector keeps it.</summary>
    static void WriteBpb(Span<byte> boot, int spt, int sides, int totalSectors, string label)
    {
        W16(boot, 0x0B, DataBytes);
        boot[0x0D] = 2;
        W16(boot, 0x0E, 1);
        boot[0x10] = 1;
        W16(boot, 0x11, 112);
        W16(boot, 0x13, totalSectors < 65_536 ? totalSectors : 0);
        boot[0x15] = 0xF9;
        W16(boot, 0x16, 5);
        W16(boot, 0x18, spt);
        W16(boot, 0x1A, sides);
        W32(boot, 0x1C, 0);
        W32(boot, 0x20, (uint)totalSectors);
        boot[0x24] = 0;
        boot[0x26] = 0x29;
        W32(boot, 0x27, 0x12345678);
        boot.Slice(0x2B, 11).Fill((byte)' ');
        Encoding.ASCII.GetBytes(label.PadRight(11)[..11]).CopyTo(boot.Slice(0x2B, 11));
        boot.Slice(0x36, 8).Fill((byte)' ');
        Encoding.ASCII.GetBytes("FAT12   ").CopyTo(boot.Slice(0x36, 8));
    }

    /// <summary>The root directory at reserved + FATs × sectors/FAT, with a label and one file entry.</summary>
    static void WriteRootDirectory(byte[] bytes, int spt, int sides)
    {
        int firstSector = 1 + (1 * 5);                 // the BPB above: 1 reserved, 1 FAT of 5 sectors
        int track = firstSector / (sides * spt);
        int within = firstSector % (sides * spt);
        int side = within / spt;
        int sector = (within % spt) + 1;
        int offset = ((track * sides + side) * spt + (sector - 1)) * DataBytes;

        var entry = bytes.AsSpan(offset);
        Encoding.ASCII.GetBytes("THE ST  ").CopyTo(entry);
        Encoding.ASCII.GetBytes("   ").CopyTo(entry.Slice(8));
        entry[11] = 0x08;                              // the volume label

        var file = bytes.AsSpan(offset + 32);
        Encoding.ASCII.GetBytes("README  ").CopyTo(file);
        Encoding.ASCII.GetBytes("TXT").CopyTo(file.Slice(8));
        file[11] = 0x20;                               // archive
        W16(file, 26, 4);                              // first cluster
        W32(file, 28, 1_234);
        W16(file, 24, 0x2021);                         // date, as found
        W16(file, 22, 0x0B1E);                         // time, as found
    }

    /// <summary>A <c>.msa</c> of a <c>.st</c>'s bytes: track 0 run-length, the rest raw.</summary>
    static byte[] MsaLiteral(byte[] st, int first = 0, int spt = 9, int sides = 2)
    {
        int tracks = (st.Length / DataBytes) / (spt * sides);
        if (tracks + first > 84)
        {
            throw new ArgumentException("the .msa literal's geometry is outside the format", nameof(first));
        }

        var bytes = new List<byte>();
        AddBE16(bytes, 0x0E0F);
        AddBE16(bytes, spt);
        AddBE16(bytes, sides - 1);
        AddBE16(bytes, first);
        AddBE16(bytes, first + tracks - 1);

        for (int track = first; track < first + tracks; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                int offset = (((track - first) * sides) + side) * spt * DataBytes;
                var data = st.AsSpan(offset, spt * DataBytes);
                if (track == first && side == 0)
                {
                    var encoded = RunLength(data);
                    AddBE16(bytes, encoded.Count);
                    bytes.AddRange(encoded);
                }
                else
                {
                    AddBE16(bytes, data.Length);
                    bytes.AddRange(data.ToArray());
                }
            }
        }

        return bytes.ToArray();
    }

    static List<byte> RunLength(ReadOnlySpan<byte> data)
    {
        var encoded = new List<byte>(data.Length);
        int at = 0;
        while (at < data.Length)
        {
            byte value = data[at];
            int run = 1;
            while (at + run < data.Length && data[at + run] == value && run < 0xFFFF)
            {
                run++;
            }

            encoded.Add(0xE5);
            encoded.Add(value);
            encoded.Add((byte)(run >> 8));
            encoded.Add((byte)run);
            at += run;
        }

        return encoded;
    }

    /// <summary>A <c>.msa</c> whose first track's run overruns it — Hatari clamps, we refuse.</summary>
    static byte[] OverrunningMsa()
    {
        var bytes = new List<byte>();
        AddBE16(bytes, 0x0E0F);
        AddBE16(bytes, 9);
        AddBE16(bytes, 1);
        AddBE16(bytes, 0);
        AddBE16(bytes, 80);
        AddBE16(bytes, 9 * DataBytes + 10);           // the track's stored length, not a raw length
        bytes.AddRange([0xE5, 0x00, 0xFF, 0xFF]);      // one run of 65 535 zeros into a 4 608-byte track
        return bytes.ToArray();
    }

    /// <summary>A <c>.dim</c>: the 32-byte header of <c>dim.c</c>, then a <c>.st</c> body.</summary>
    static byte[] DimLiteral(byte[] st, int tracks, int sides, int spt, int first, bool highDensity = false)
    {
        var bytes = new byte[32 + st.Length];
        bytes[0] = 0x42;
        bytes[1] = 0x42;
        bytes[0x02] = 1;                              // the configuration was auto-detected
        bytes[0x03] = 0;                              // all sectors
        bytes[0x06] = (byte)(sides - 1);
        bytes[0x08] = (byte)spt;
        bytes[0x0A] = (byte)first;
        bytes[0x0C] = (byte)(first + tracks - 1);
        bytes[0x0D] = (byte)(highDensity ? 1 : 0);
        st.CopyTo(bytes, 32);
        return bytes;
    }

    /// <summary>
    /// The Pawn 2.1's track 0 as the study read it: <c>RSY\0</c>, revision 2, tool $00AF, one track block
    /// of flags <c>$61</c>, MFMSize 6 283, nine sectors, a track image, sector 1 at bit 1 264 and sector 2
    /// at bit 6 496. The image places the two observed sectors where the record says and spreads the other
    /// seven at the same 654-byte pitch — which is the only spacing that reproduces both observed
    /// positions and still fits nine sectors in 6 283 bytes; the check says so rather than implying the
    /// whole layout was read.
    /// </summary>
    static byte[] PawnLiteral()
    {
        var image = new byte[PawnTrackBytes];
        Array.Fill(image, DiskLayout.Gap);

        var descriptors = new List<byte>();
        for (int sector = 1; sector <= PawnSectorCount; sector++)
        {
            int at = PawnSectorOneByte + ((sector - 1) * PawnSpacing);
            WriteSectorAt(image, at, track: 0, side: 0, sector, Pattern(0, 0, sector));

            int readTime = 16_306 + ((sector - 1) * 40);
            AddLE32(descriptors, (uint)(2 + at + 60));   // the payload, inside the image
            AddLE16(descriptors, (ushort)((at + 16) * 8));
            AddLE16(descriptors, readTime);
            descriptors.Add(0);
            descriptors.Add(0);
            descriptors.Add((byte)sector);
            descriptors.Add(2);
            ushort crc = DiskLayout.Crc16(image.AsSpan(at + 12, 8));
            descriptors.Add((byte)(crc >> 8));
            descriptors.Add((byte)crc);
            descriptors.Add(0);
            descriptors.Add(0);
        }

        return StxFile(tracks: 1, tool: 0x00AF, image: image, mfmSize: PawnTrackBytes, descriptors: descriptors);
    }

    /// <summary>A sector-only <c>.stx</c>: no image, descriptors for <paramref name="sectors"/> sectors, the table's placement.</summary>
    static byte[] SectorOnlyLiteral(int sectors = 9)
    {
        var payloads = new byte[sectors * DataBytes];
        var descriptors = new List<byte>();
        for (int sector = 1; sector <= sectors; sector++)
        {
            Pattern(0, 0, sector).CopyTo(payloads, (sector - 1) * DataBytes);
            AddLE32(descriptors, (uint)(sector - 1) * DataBytes);
            AddLE16(descriptors, (ushort)(sector * 700));
            AddLE16(descriptors, (ushort)(sector switch { 1 => 16_306, 2 => 17_172, _ => 0 }));
            descriptors.Add(0);
            descriptors.Add(0);
            descriptors.Add((byte)sector);
            descriptors.Add(2);
            descriptors.Add(0xCA);
            descriptors.Add(0x6F);
            descriptors.Add(0);
            descriptors.Add(0);
        }

        return StxFile(tracks: 1, tool: 0x0001, image: [], mfmSize: sectors == 12 ? 7_428 : TrackBytes,
            descriptors: descriptors, payloads: payloads, withImage: false);
    }

    /// <summary>A sector-only <c>.stx</c> carrying the four status bits and a fuzzy mask.</summary>
    static byte[] FlagsLiteral()
    {
        var payloads = new byte[9 * DataBytes];
        var descriptors = new List<byte>();
        for (int sector = 1; sector <= 9; sector++)
        {
            Pattern(0, 0, sector).CopyTo(payloads, (sector - 1) * DataBytes);
            int status = sector switch
            {
                2 => 1 << 3,      // CRC error
                3 => 1 << 4,      // record not found
                4 => 1 << 5,      // deleted DAM
                5 => 1 << 7,      // fuzzy
                _ => 0
            };

            AddLE32(descriptors, (uint)(sector - 1) * DataBytes);
            AddLE16(descriptors, (ushort)(sector * 700));
            AddLE16(descriptors, 16_306);
            descriptors.Add(0);
            descriptors.Add(0);
            descriptors.Add((byte)sector);
            descriptors.Add(2);
            descriptors.Add(0xCA);
            descriptors.Add(0x6F);
            descriptors.Add((byte)status);
            descriptors.Add(0);
        }

        // One fuzzy sector's mask: bit 0 unstable on every other byte, $FF (all stable) elsewhere.
        var mask = new byte[DataBytes];
        for (int index = 0; index < mask.Length; index++)
        {
            mask[index] = (byte)(index % 2 == 0 ? 0xFE : 0xFF);
        }

        return StxFile(tracks: 1, tool: 0x0001, image: [], mfmSize: TrackBytes, descriptors: descriptors,
            fuzzy: mask, payloads: payloads, withImage: false);
    }

    /// <summary>A sector-only <c>.stx</c> whose sector 1 carries a revision-2 timing record at the track's end.</summary>
    static byte[] TimingLiteral(ushort[] table)
    {
        var payloads = new byte[9 * DataBytes];
        var descriptors = new List<byte>();
        for (int sector = 1; sector <= 9; sector++)
        {
            Pattern(0, 0, sector).CopyTo(payloads, (sector - 1) * DataBytes);
            AddLE32(descriptors, (uint)(sector - 1) * DataBytes);
            AddLE16(descriptors, (ushort)(sector * 700));
            AddLE16(descriptors, 0);
            descriptors.Add(0);
            descriptors.Add(0);
            descriptors.Add((byte)sector);
            descriptors.Add(2);
            descriptors.Add(0xCA);
            descriptors.Add(0x6F);
            descriptors.Add((byte)(sector == 1 ? 1 : 0));
            descriptors.Add(0);
        }

        var tail = new List<byte>();
        AddLE16(tail, 5);
        AddLE16(tail, 4 + (table.Length * 2));
        foreach (ushort value in table)
        {
            tail.Add((byte)(value >> 8));
            tail.Add((byte)value);
        }

        return StxFile(tracks: 1, tool: 0x0001, image: [], mfmSize: TrackBytes, descriptors: descriptors,
            payloads: payloads, withImage: false, tail: tail.ToArray());
    }

    static byte[] TruncatedStx()
    {
        var bytes = PawnLiteral();
        Array.Resize(ref bytes, bytes.Length - 2_000);
        return bytes;
    }

    static byte[] ZeroLengthStx() =>
        StxFile(tracks: 1, tool: 1, image: [], mfmSize: 0, descriptors: []);

    static byte[] EmptyStx() =>
        StxFile(tracks: 1, tool: 1, image: [], mfmSize: TrackBytes, descriptors: [], withImage: false);

    /// <summary>A simple <c>.stx</c> track: flag bit 0 clear, no descriptors, N × 512 payloads direct.</summary>
    static byte[] SimpleLiteral(int sectors, int? mfmSize = null)
    {
        var payloads = new byte[sectors * DataBytes];
        for (int sector = 1; sector <= sectors; sector++)
        {
            Pattern(0, 0, sector).CopyTo(payloads, (sector - 1) * DataBytes);
        }

        return StxFile(tracks: 1, tool: 1, image: [], mfmSize: mfmSize ?? TrackBytes, descriptors: [],
            payloads: payloads, withImage: false, sectorCountOverride: sectors, trackFlagsOverride: 0);
    }

    /// <summary>
    /// Assemble a Pasti file: the 16-byte header, one track block and its sector descriptors, the optional
    /// fuzzy mask, the optional track image (with its 2-byte size word) and the payloads after it.
    /// </summary>
    static byte[] StxFile(
        int tracks,
        int tool,
        byte[] image,
        int mfmSize,
        List<byte> descriptors,
        byte[]? fuzzy = null,
        byte[]? payloads = null,
        bool withImage = true,
        int? sectorCountOverride = null,
        int? trackFlagsOverride = null,
        byte[]? tail = null)
    {
        int sectorCount = sectorCountOverride ?? descriptors.Count / 16;
        var body = new List<byte>();
        body.AddRange(descriptors);
        if (fuzzy is { Length: > 0 })
        {
            body.AddRange(fuzzy);
        }

        if (withImage)
        {
            AddLE16(body, image.Length);
            body.AddRange(image);
        }

        if (payloads is { Length: > 0 })
        {
            body.AddRange(payloads);
        }

        if (tail is { Length: > 0 })
        {
            body.AddRange(tail);
        }

        var bytes = new List<byte>();
        bytes.AddRange("RSY\0"u8.ToArray());
        AddLE16(bytes, 3);
        AddLE16(bytes, tool);
        AddLE16(bytes, 0);
        bytes.Add((byte)tracks);
        bytes.Add(2);
        AddLE32(bytes, 0);

        AddLE32(bytes, (uint)(16 + body.Count));
        AddLE32(bytes, (uint)(fuzzy?.Length ?? 0));
        AddLE16(bytes, (ushort)sectorCount);
        AddLE16(bytes, (ushort)(trackFlagsOverride ?? (1 | (withImage ? 1 << 6 : 0))));
        AddLE16(bytes, (ushort)mfmSize);
        bytes.Add(0);
        bytes.Add(0);
        bytes.AddRange(body);
        return bytes.ToArray();
    }

    /// <summary>One standard sector written into an image at a byte offset.</summary>
    static void WriteSectorAt(Span<byte> image, int at, int track, int side, int sector, byte[] payload)
    {
        image.Slice(at, 12).Fill(DiskLayout.Zero);
        int idam = at + 15;
        image[idam - 3] = DiskLayout.Sync;
        image[idam - 2] = DiskLayout.Sync;
        image[idam - 1] = DiskLayout.Sync;
        image[idam] = DiskLayout.Idam;
        image[idam + 1] = (byte)track;
        image[idam + 2] = (byte)side;
        image[idam + 3] = (byte)sector;
        image[idam + 4] = 0x02;
        ushort crc = DiskLayout.Crc16(image.Slice(idam - 3, 8));
        image[idam + 5] = (byte)(crc >> 8);
        image[idam + 6] = (byte)crc;

        image.Slice(at + 44, 12).Fill(DiskLayout.Zero);
        int dam = at + 59;
        image[dam - 3] = DiskLayout.Sync;
        image[dam - 2] = DiskLayout.Sync;
        image[dam - 1] = DiskLayout.Sync;
        image[dam] = DiskLayout.DataMark;
        payload.CopyTo(image[(dam + 1)..]);
        crc = DiskLayout.Crc16(image.Slice(dam - 3, 4 + DataBytes));
        image[dam + 1 + DataBytes] = (byte)(crc >> 8);
        image[dam + 2 + DataBytes] = (byte)crc;
    }

    /// <summary>
    /// A <c>.stt</c>: the 14-byte header, an 80-track table (one side), track 0 as a sector section and
    /// track 1 as a raw section — the two shapes the format carries.
    /// </summary>
    static byte[] SttLiteral(byte[] rawTrack)
    {
        const int tracks = 80;
        var bytes = new List<byte>();
        bytes.AddRange("STEM"u8.ToArray());
        AddLE16(bytes, 1);
        AddLE16(bytes, 0);
        AddLE16(bytes, 1);                             // the all-track flags' sector bit
        AddLE16(bytes, tracks);
        AddLE16(bytes, 1);                             // one side
        int tableAt = bytes.Count;
        bytes.AddRange(new byte[tracks * 6]);

        int recordStart = 14 + (tracks * 6);

        // Track 0: TRCK, the data flags, the sector section, nine entries, then the payloads.
        var track0 = new List<byte>();
        track0.AddRange("TRCK"u8.ToArray());
        AddLE16(track0, 1);                            // sector section
        AddLE16(track0, 0);                            // the section's own offset
        AddLE16(track0, 0);                            // its flags
        AddLE16(track0, 9);
        int entriesAt = track0.Count;
        track0.AddRange(new byte[9 * 10]);
        int payloadBase = track0.Count;                // relative to the record's start

        for (int sector = 1; sector <= 9; sector++)
        {
            int entry = entriesAt + ((sector - 1) * 10);
            track0[entry] = 0;
            track0[entry + 1] = 0;
            track0[entry + 2] = (byte)sector;
            track0[entry + 3] = 2;
            ushort idCrc = DiskLayout.Crc16(new byte[]
            {
                DiskLayout.Sync, DiskLayout.Sync, DiskLayout.Sync, DiskLayout.Idam, 0, 0, (byte)sector, 2
            });
            track0[entry + 4] = (byte)(idCrc >> 8);
            track0[entry + 5] = (byte)idCrc;
            int payload = payloadBase + ((sector - 1) * DataBytes);
            track0[entry + 6] = (byte)payload;
            track0[entry + 7] = (byte)(payload >> 8);
            track0[entry + 8] = (byte)(DataBytes & 0xFF);
            track0[entry + 9] = (byte)(DataBytes >> 8);
            track0.AddRange(Pattern(0, 0, sector));
        }

        int track1Start = recordStart + track0.Count;
        var track1 = new List<byte>();
        track1.AddRange("TRCK"u8.ToArray());
        AddLE16(track1, 2);                            // raw section
        AddLE16(track1, 0);
        AddLE16(track1, 0);
        AddLE16(track1, 14);                           // where the bytes start, from the record's start
        AddLE16(track1, rawTrack.Length);
        track1.AddRange(rawTrack);

        Patch32(bytes, tableAt, recordStart);
        Patch16(bytes, tableAt + 4, track0.Count);
        Patch32(bytes, tableAt + 6, track1Start);
        Patch16(bytes, tableAt + 10, track1.Count);

        bytes.AddRange(track0);
        bytes.AddRange(track1);
        return bytes.ToArray();
    }

    /// <summary>
    /// A single-track <c>.stt</c> whose sector section holds <paramref name="entries"/> in file order,
    /// with an optional raw section on the same record. Each descriptor carries a valid ID CRC.
    /// </summary>
    static byte[] SttCustom(
        List<(int Track, int Side, int Sector, int SizeCode, int Length, byte[] Data)> entries,
        byte[]? raw = null,
        bool rawOnRecord = false)
    {
        var bytes = new List<byte>();
        bytes.AddRange("STEM"u8.ToArray());
        AddLE16(bytes, 1);
        AddLE16(bytes, 0);
        AddLE16(bytes, 1);
        AddLE16(bytes, 1);
        AddLE16(bytes, 1);
        int tableAt = bytes.Count;
        bytes.AddRange(new byte[6]);
        int recordStart = bytes.Count;

        var rec = new List<byte>();
        rec.AddRange("TRCK"u8.ToArray());
        AddLE16(rec, 1 | (rawOnRecord && raw is not null ? 2 : 0));
        int secHeader = rec.Count;
        AddLE16(rec, 0);
        AddLE16(rec, 0);
        AddLE16(rec, entries.Count);
        int entriesAt = rec.Count;
        rec.AddRange(new byte[entries.Count * 10]);
        int rawHeader = -1;
        if (rawOnRecord && raw is not null)
        {
            rawHeader = rec.Count;
            AddLE16(rec, 0);
            AddLE16(rec, 0);
            AddLE16(rec, 0);
            AddLE16(rec, raw.Length);
        }

        int dataBase = rec.Count;
        Patch16(rec, secHeader, rawHeader >= 0 ? rawHeader : dataBase);
        int payloadAt = dataBase;
        for (int index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            int at = entriesAt + (index * 10);
            rec[at] = (byte)entry.Track;
            rec[at + 1] = (byte)entry.Side;
            rec[at + 2] = (byte)entry.Sector;
            rec[at + 3] = (byte)entry.SizeCode;
            ushort crc = DiskLayout.Crc16(new byte[]
            {
                DiskLayout.Sync, DiskLayout.Sync, DiskLayout.Sync, DiskLayout.Idam,
                (byte)entry.Track, (byte)entry.Side, (byte)entry.Sector, (byte)entry.SizeCode
            });
            rec[at + 4] = (byte)(crc >> 8);
            rec[at + 5] = (byte)crc;
            Patch16(rec, at + 6, payloadAt);
            Patch16(rec, at + 8, entry.Length);
            var data = new byte[entry.Length];
            Array.Copy(entry.Data, data, Math.Min(entry.Data.Length, entry.Length));
            rec.AddRange(data);
            payloadAt += entry.Length;
        }

        if (rawOnRecord && raw is not null)
        {
            Patch16(rec, rawHeader + 4, payloadAt);
            rec.AddRange(raw);
        }

        Patch32(bytes, tableAt, recordStart);
        Patch16(bytes, tableAt + 4, rec.Count);
        bytes.AddRange(rec);
        return bytes.ToArray();
    }

    static byte[] BadSttMagic()
    {
        var bytes = SttLiteral(DiskFormat.SyntheticTrack(1, 0, DiskFormat.Of(9, false)!.Value, sector => Pattern(1, 0, sector)));
        bytes[14] = (byte)'X';
        return bytes;
    }

    // =========================================================================================
    // The small helpers.
    // =========================================================================================

    static byte[] PayloadOf(TrackMap map, int sector)
    {
        foreach (var block in map.Blocks)
        {
            if (block.Kind == BlockKind.Data && block.Sector == sector && block.Length == 1 + DataBytes)
            {
                return map.Bytes.AsSpan(block.Start + 1, DataBytes).ToArray();
            }
        }

        return Array.Empty<byte>();
    }

    /// <summary>The gate's whole content — 12 × $00, the sync run, the mark, 512 bytes and the CRC.</summary>
    static byte[] Window(byte[] payload)
    {
        var bytes = new byte[DiskLayout.WindowBytes];
        Array.Fill(bytes, DiskLayout.Gap);
        Array.Fill(bytes, DiskLayout.Zero, 0, 12);
        bytes[12] = DiskLayout.Sync;
        bytes[13] = DiskLayout.Sync;
        bytes[14] = DiskLayout.Sync;
        bytes[15] = DiskLayout.DataMark;
        payload.CopyTo(bytes, 16);
        ushort crc = DiskLayout.Crc16(bytes.AsSpan(12, 4 + DataBytes));
        bytes[16 + DataBytes] = (byte)(crc >> 8);
        bytes[17 + DataBytes] = (byte)crc;
        return bytes;
    }

    static int Differences(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length)
        {
            return -1;
        }

        int count = 0;
        for (int index = 0; index < a.Length; index++)
        {
            if (a[index] != b[index])
            {
                count++;
            }
        }

        return count;
    }

    static string Fingerprint(ReadOnlySpan<byte> bytes)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return $"sha256 {Convert.ToHexString(hash)[..12].ToLowerInvariant()}… ({bytes.Length:N0} bytes)";
    }

    static string NewFolder(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    static string Write(string folder, string name, byte[] bytes)
    {
        string path = Path.Combine(NewFolder(folder), name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    static void W16(Span<byte> bytes, int at, int value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }

    static void W32(Span<byte> bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    static void AddLE16(List<byte> bytes, int value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
    }

    static void AddBE16(List<byte> bytes, int value)
    {
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)value);
    }

    static void AddLE32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }

    static void Patch16(List<byte> bytes, int at, int value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }

    static void Patch32(List<byte> bytes, int at, int value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
