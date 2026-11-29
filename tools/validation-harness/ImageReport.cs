using System.Security.Cryptography;
using TheST.Emulator.Media;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>image-report</c> — what the loader makes of a real file, printed for a human and for a diff
/// against another implementation.
///
/// <para>
/// <b>An instrument, not a gate row.</b> <c>check-loader</c> asserts on literals it builds; this
/// prints the same numbers for a file nobody can vendor (a copyrighted disk) so a reading can be
/// compared field by field with Hatari's or Steem's, and so a refusal shows its own sentence. It is
/// deliberately quiet about anything the host would show and loud about everything the machine
/// keeps: the geometry, the six flags, every track's length and sector count, and a digest of each
/// sector's payload — because a sector digest is the one number that says two readers agree about
/// the data rather than about the header.
/// </para>
/// </summary>
internal static class ImageReport
{
    internal static int Run(string[] args)
    {
        if (args.Length == 0)
        {
            return Program.Unknown("image-report takes at least one path");
        }

        int failures = 0;
        bool verbose = false;
        string? stOut = null;
        var paths = new List<string>();
        for (int index = 0; index < args.Length; index++)
        {
            if (args[index] == "--tracks")
            {
                verbose = true;
            }
            else if (args[index] == "--st-out" && index + 1 < args.Length)
            {
                stOut = args[++index];
            }
            else
            {
                paths.Add(args[index]);
            }
        }

        foreach (string path in paths)
        {
            try
            {
                Report(path, verbose, paths.Count == 1 ? stOut : null);
            }
            catch (ImageLoadException exception)
            {
                failures++;
                Console.WriteLine($"refused {Path.GetFileName(path)}: {exception.Reason}");
            }
        }

        return failures == 0 ? 0 : 1;
    }

    static void Report(string path, bool verbose, string? stOut)
    {
        var loaded = DiskImageLoader.Open(path);
        var info = loaded.Info;
        var geometry = info.Geometry;

        Console.WriteLine($"image      {Path.GetFileName(path)} ({new FileInfo(path).Length:N0} bytes, {info.Format})");
        Console.WriteLine($"geometry   {geometry.Tracks} tracks × {geometry.Sides} side(s) × {geometry.SectorsPerTrack} spt, "
                          + $"{geometry.TrackLength:N0}-byte track, {(geometry.HighDensity ? "HD" : "DD")}, "
                          + $"tracks {geometry.FirstTrack}–{geometry.LastTrack}, reach {geometry.MaxTrack}"
                          + (geometry.BeyondDocumentedDrive ? " (beyond the documented drive)" : string.Empty));
        Console.WriteLine($"provenance {info.Provenance.Row}");

        foreach (string flag in info.Flags)
        {
            Console.WriteLine($"flag       {flag}");
        }

        if (info.Bpb is { } bpb)
        {
            Console.WriteLine($"bpb        spt {bpb.SectorsPerTrack}, heads {bpb.Heads}, total {bpb.TotalSectors}, "
                              + $"{bpb.BytesPerSector} bytes/sector, media ${bpb.MediaDescriptor:X2}, "
                              + $"label '{Printable(info.VolumeLabel)}' — {(info.BpbAgrees ? "agrees" : "DISAGREES")}");
        }
        else
        {
            Console.WriteLine("bpb        none (no boot sector on the medium)");
        }

        Console.WriteLine($"root       {info.RootEntries.Length} entries"
                          + (info.RootAbsent is null ? string.Empty : $" — absent: {info.RootAbsent}"));
        foreach (var entry in info.RootEntries.Take(verbose ? 40 : 8))
        {
            Console.WriteLine($"  entry    {Printable(entry.Name),-14} attr ${entry.Attributes:X2} cluster {entry.FirstCluster,5} "
                              + $"{entry.Size,9:N0} bytes{(entry.Deleted ? " (deleted)" : string.Empty)}");
        }

        int present = 0;
        int sectors = 0;
        var lengths = new SortedSet<int>();
        var counts = new SortedSet<int>();
        var digests = new List<string>();
        for (int track = 0; track <= Math.Max(geometry.MaxTrack, geometry.LastTrack); track++)
        {
            for (int side = 0; side < geometry.Sides; side++)
            {
                var map = loaded.Media.GetTrack(track, side);
                if (map is null)
                {
                    continue;
                }

                present++;
                lengths.Add(map.Length);
                counts.Add(map.SectorCount);
                sectors += map.SectorCount;

                var line = new System.Text.StringBuilder();
                for (int sector = 1; sector <= map.SectorCount; sector++)
                {
                    var payload = map.DataField(sector);
                    if (payload.IsEmpty)
                    {
                        digests.Add($"{track}/{side}/{sector} -");
                        line.Append(" -");
                        continue;
                    }

                    string digest = Convert.ToHexString(SHA256.HashData(payload))[..8].ToLowerInvariant();
                    digests.Add($"{track}/{side}/{sector} {digest}");
                    line.Append(' ').Append(digest);
                }

                if (verbose)
                {
                    Console.WriteLine($"track      {track,3}/{side} {map.Length,5} bytes {map.SectorCount,2} sectors "
                                      + $"{(map.HasMask ? "mask" : "    ")}" + line);
                }
            }
        }

        Console.WriteLine($"tracks     {present} present, {sectors} sectors, lengths {string.Join("/", lengths)}, "
                          + $"sector counts {string.Join("/", counts)}");
        Console.WriteLine($"digest     {Fingerprint(digests)}  ({digests.Count} sector lines)");

        if (stOut is not null)
        {
            byte[] logical = DiskImageLoader.LogicalImage(loaded);
            File.WriteAllBytes(stOut, logical);
            Console.WriteLine($"logical    {stOut}: {logical.Length:N0} bytes as a .st in the geometry's own order");
        }

        Console.WriteLine();
    }

    static string Printable(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : new string(text.Select(c => c is >= ' ' and < '\u007f' ? c : '.').ToArray());

    static string Fingerprint(List<string> lines)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(string.Join("\n", lines));
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
