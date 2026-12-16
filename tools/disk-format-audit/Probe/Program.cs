using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Media;
using TheST.Machine.Chips;

namespace DiskFormatAudit;

/// <summary>
/// A read/write probe over TheST.Emulator's image readers, writers and store, used by the
/// disk-format oracle audit (tools/disk-format-audit/run_suite.py). It changes no product code.
/// </summary>
internal static class Program
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["inspect", var path] => Inspect(path),
                ["summary", var path] => Summary(path),
                ["sector-image", var path, var outPath] => SectorImage(path, outPath),
                ["encode-msa", var path, var outPath] => EncodeMsa(path, outPath),
                ["encode-stx", var path, var outPath] => EncodeStx(path, outPath),
                ["sector-write", var path, var outPath, var track, var side, var sector, var filler] =>
                    SectorWrite(path, outPath, int.Parse(track), int.Parse(side), int.Parse(sector), byte.Parse(filler)),
                ["raw-write", var path, var outDir] => RawWrite(path, outDir),
                _ => Usage(),
            };
        }
        catch (ImageLoadException exception)
        {
            Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["ok"] = false,
                ["error"] = exception.Reason,
            }, Json));
            return 0;
        }
        catch (Exception exception)
        {
            Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["ok"] = false,
                ["error"] = $"{exception.GetType().Name}: {exception.Message}",
            }, Json));
            return 0;
        }
    }

    static int Usage()
    {
        Console.Error.WriteLine("usage: probe inspect PATH | sector-image PATH OUT | encode-msa PATH OUT | encode-stx PATH OUT | sector-write PATH OUT TRACK SIDE SECTOR BYTE | raw-write PATH OUTDIR");
        return 2;
    }

    static int Inspect(string path)
    {
        var loaded = DiskImageLoader.Open(path);
        var info = loaded.Info;
        var g = info.Geometry;
        var tracks = new List<Dictionary<string, object?>>();
        for (int track = 0; track <= loaded.Media.MaxTrack; track++)
        {
            for (int side = 0; side < loaded.Media.Sides; side++)
            {
                var map = loaded.Media.GetTrack(track, side);
                if (map is null) continue;
                var sectors = new List<Dictionary<string, object?>>();
                foreach (var block in map.Blocks.Where(b => b.Kind == BlockKind.Idam && b.Sector > 0).OrderBy(b => b.Start))
                {
                    var payload = PayloadOf(map, block.Sector);
                    var data = map.Blocks.FirstOrDefault(b => b.Kind == BlockKind.Data && b.Sector == block.Sector);
                    sectors.Add(new Dictionary<string, object?>
                    {
                        ["sector"] = block.Sector,
                        ["idFlags"] = block.Flags.ToString(),
                        ["dataFlags"] = data.Length > 0 ? data.Flags.ToString() : null,
                        ["dataStart"] = data.Length > 0 ? data.Start : -1,
                        ["readTicks"] = data.Length > 0 ? data.ReadTicks : 0,
                        ["timing"] = HasTiming(data) ? data.Timing!.Value.Length : 0,
                        ["timingFirst"] = HasTiming(data) ? data.Timing!.Value[0] : 0,
                        ["payloadSha"] = Sha(payload),
                    });
                }
                tracks.Add(new Dictionary<string, object?>
                {
                    ["track"] = track,
                    ["side"] = side,
                    ["length"] = map.Length,
                    ["sectorCount"] = map.SectorCount,
                    ["hasMask"] = map.HasMask,
                    ["maskLength"] = map.Mask?.Length ?? 0,
                    ["maskSha"] = map.HasMask ? Sha(map.Mask!.Value.AsSpan()) : null,
                    ["bytesSha"] = Sha(map.Bytes.AsSpan()),
                    ["blocks"] = map.Blocks.Length,
                    ["fuzzyBlocks"] = map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.Fuzzy)),
                    ["crcErrorBlocks"] = map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.CrcError)),
                    ["rnfBlocks"] = map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.Rnf)),
                    ["deletedBlocks"] = map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.Deleted)),
                    ["sectors"] = sectors,
                });
            }
        }

        var result = new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["format"] = info.Format.ToString(),
            ["geometry"] = new Dictionary<string, object?>
            {
                ["tracks"] = g.Tracks,
                ["sides"] = g.Sides,
                ["spt"] = g.SectorsPerTrack,
                ["bytesPerSector"] = g.BytesPerSector,
                ["trackLength"] = g.TrackLength,
                ["highDensity"] = g.HighDensity,
                ["firstTrack"] = g.FirstTrack,
                ["maxTrack"] = g.MaxTrack,
                ["beyondDocumentedDrive"] = g.BeyondDocumentedDrive,
                ["lastTrack"] = g.LastTrack,
            },
            ["provenance"] = info.Provenance.Row,
            ["gaps"] = info.Provenance.Gaps.ToString(),
            ["fdcStatus"] = info.Provenance.FdcStatus.ToString(),
            ["fuzzy"] = info.Provenance.Fuzzy.ToString(),
            ["timing"] = info.Provenance.Timing.ToString(),
            ["geometrySource"] = info.Provenance.Geometry.ToString(),
            ["bpbAgrees"] = info.BpbAgrees,
            ["extensionMismatch"] = info.ExtensionMismatch,
            ["flags"] = info.Flags.ToArray(),
            ["trackCount"] = tracks.Count,
            ["tracks"] = tracks,
        };
        Console.WriteLine(JsonSerializer.Serialize(result, Json));
        return 0;
    }

    static int Summary(string path)
    {
        var loaded = DiskImageLoader.Open(path);
        var info = loaded.Info;
        var g = info.Geometry;
        var tracks = new List<Dictionary<string, object?>>();
        int fuzzyTracks = 0, crcFlagBlocks = 0, rnfFlagBlocks = 0, deletedFlagBlocks = 0, timingBlocks = 0;
        var readTicks = new HashSet<int>();
        for (int track = 0; track <= loaded.Media.MaxTrack; track++)
        {
            for (int side = 0; side < loaded.Media.Sides; side++)
            {
                var map = loaded.Media.GetTrack(track, side);
                if (map is null) continue;
                if (map.HasMask) fuzzyTracks++;
                crcFlagBlocks += map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.CrcError));
                rnfFlagBlocks += map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.Rnf));
                deletedFlagBlocks += map.Blocks.Count(b => b.Flags.HasFlag(BlockFlags.Deleted));
                timingBlocks += map.Blocks.Count(b => b.Kind == BlockKind.Data && HasTiming(b));
                foreach (var b in map.Blocks.Where(b => b.Kind == BlockKind.Data && b.ReadTicks > 0)) readTicks.Add(b.ReadTicks);
                tracks.Add(new Dictionary<string, object?>
                {
                    ["t"] = track,
                    ["s"] = side,
                    ["len"] = map.Length,
                    ["sectors"] = map.SectorCount,
                    ["mask"] = map.HasMask,
                    ["bytesSha"] = Sha(map.Bytes.AsSpan()),
                    ["payloadShas"] = map.Blocks.Where(b => b.Kind == BlockKind.Idam && b.Sector > 0).OrderBy(b => b.Start)
                        .Select(b => Sha(PayloadOf(map, b.Sector))).ToArray(),
                    ["blockFlags"] = map.Blocks.Any(b => b.Flags != BlockFlags.None)
                        ? map.Blocks.Where(b => b.Flags != BlockFlags.None).Select(b => $"{b.Kind}:{b.Sector}:{b.Flags}").ToArray()
                        : Array.Empty<string>(),
                    ["timing"] = map.Blocks.Where(b => b.Kind == BlockKind.Data && HasTiming(b))
                        .Select(b => $"{b.Sector}:{b.Timing!.Value.Length}:{b.Timing!.Value[0]}").ToArray(),
                    ["sectorIds"] = map.Blocks.Where(b => b.Kind == BlockKind.IdField && b.Length >= 4)
                        .OrderBy(b => b.Start)
                        .Select(b => $"{map.Bytes[b.Start + 2]}:{map.Bytes[b.Start]}:{map.Bytes[b.Start + 1]}:{map.Bytes[b.Start + 3]}")
                        .ToArray(),
                });
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["format"] = info.Format.ToString(),
            ["geometry"] = new Dictionary<string, object?>
            {
                ["tracks"] = g.Tracks, ["sides"] = g.Sides, ["spt"] = g.SectorsPerTrack,
                ["trackLength"] = g.TrackLength, ["highDensity"] = g.HighDensity,
                ["firstTrack"] = g.FirstTrack, ["maxTrack"] = g.MaxTrack,
                ["beyond"] = g.BeyondDocumentedDrive,
            },
            ["provenance"] = info.Provenance.Row,
            ["gaps"] = info.Provenance.Gaps.ToString(),
            ["fdcStatus"] = info.Provenance.FdcStatus.ToString(),
            ["fuzzy"] = info.Provenance.Fuzzy.ToString(),
            ["timing"] = info.Provenance.Timing.ToString(),
            ["geometrySource"] = info.Provenance.Geometry.ToString(),
            ["bpbAgrees"] = info.BpbAgrees,
            ["extensionMismatch"] = info.ExtensionMismatch,
            ["flags"] = info.Flags.ToArray(),
            ["trackCount"] = tracks.Count,
            ["fuzzyTracks"] = fuzzyTracks,
            ["crcFlagBlocks"] = crcFlagBlocks,
            ["rnfFlagBlocks"] = rnfFlagBlocks,
            ["deletedFlagBlocks"] = deletedFlagBlocks,
            ["timingBlocks"] = timingBlocks,
            ["readTicks"] = readTicks.OrderBy(x => x).ToArray(),
            ["tracks"] = tracks,
        }, Json));
        return 0;
    }

    static bool HasTiming(Block block) => block.Timing is { Length: > 0 };

    static ReadOnlySpan<byte> PayloadOf(TrackMap map, int sector)
    {
        var block = map.Blocks.FirstOrDefault(b => b.Kind == BlockKind.Data && b.Sector == sector);
        if (block.Length <= 1) return ReadOnlySpan<byte>.Empty;
        int count = Math.Min(DiskLayout.DataBytes, block.Length - 1);
        return map.Bytes.AsSpan(block.Start + 1, count);
    }

    static int SectorImage(string path, string outPath)
    {
        var loaded = DiskImageLoader.Open(path);
        var g = loaded.Info.Geometry;
        var bytes = new List<byte>();
        for (int track = g.FirstTrack; track <= g.LastTrack; track++)
        {
            for (int side = 0; side < g.Sides; side++)
            {
                var map = loaded.Media.GetTrack(track, side);
                if (map is null)
                {
                    bytes.AddRange(new byte[g.SectorsPerTrack * DiskLayout.DataBytes]);
                    continue;
                }
                for (int sector = 1; sector <= g.SectorsPerTrack; sector++)
                {
                    var payload = PayloadOf(map, sector);
                    if (payload.Length == DiskLayout.DataBytes) bytes.AddRange(payload.ToArray());
                    else bytes.AddRange(new byte[DiskLayout.DataBytes]);
                }
            }
        }
        File.WriteAllBytes(outPath, bytes.ToArray());
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["bytes"] = bytes.Count,
            ["sha"] = Sha(bytes.ToArray()),
        }, Json));
        return 0;
    }

    static int EncodeMsa(string path, string outPath)
    {
        var loaded = DiskImageLoader.Open(path);
        var encoded = MsaWriter.Encode(loaded.Media);
        File.WriteAllBytes(outPath, encoded);
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["bytes"] = encoded.Length,
            ["sha"] = Sha(encoded),
        }, Json));
        return 0;
    }

    static int EncodeStx(string path, string outPath)
    {
        var loaded = DiskImageLoader.Open(path);
        var encoded = StxWriter.Encode(loaded.Media);
        File.WriteAllBytes(outPath, encoded);
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["bytes"] = encoded.Length,
            ["sha"] = Sha(encoded),
        }, Json));
        return 0;
    }

    static int SectorWrite(string path, string outPath, int track, int side, int sector, byte filler)
    {
        File.Copy(path, outPath, overwrite: true);
        var loaded = DiskImageLoader.Open(outPath);
        var map = loaded.Media.GetTrack(track, side);
        if (map is null)
        {
            Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = false, ["error"] = "no track" }, Json));
            return 0;
        }
        int start = map.DataFieldStart(sector);
        if (start < 0)
        {
            Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = false, ["error"] = "no data field" }, Json));
            return 0;
        }
        var payload = Enumerable.Range(0, DiskLayout.DataBytes).Select(i => (byte)(filler + i)).ToArray();
        // Mimic the drive's write path: replace the whole Write Sector window (window.Start..End, with
        // the media's own splice marks at its ends), not an arbitrary sub-range of the data field.
        if (map.WindowOf(sector) is { } window)
        {
            int length = window.End - window.Start;
            var windowBytes = map.Bytes.AsSpan(window.Start, length).ToArray();
            int rel = start + 1 - window.Start;
            if (rel >= 0 && rel + DiskLayout.DataBytes <= windowBytes.Length)
            {
                payload.CopyTo(windowBytes.AsSpan(rel, DiskLayout.DataBytes));
            }
            loaded.Media.Replace(track, side, window.Start, windowBytes, length);
        }
        else
        {
            loaded.Media.Replace(track, side, start + 1, payload, DiskLayout.DataBytes);
        }
        loaded.Store.WriteSector(track, side, sector, payload);
        loaded.Store.Flush();
        var after = File.ReadAllBytes(outPath);
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["bytes"] = after.Length,
            ["sha"] = Sha(after),
            ["payloadSha"] = Sha(payload),
            ["sourceSha"] = Sha(File.ReadAllBytes(path)),
        }, Json));
        return 0;
    }

    static int RawWrite(string path, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string copy = Path.Combine(outDir, Path.GetFileName(path));
        File.Copy(path, copy, overwrite: true);
        var original = File.ReadAllBytes(path);
        var loaded = DiskImageLoader.Open(copy);
        var map = loaded.Media.GetTrack(0, 0);
        if (map is null)
        {
            Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = false, ["error"] = "no track 0/0" }, Json));
            return 0;
        }
        var track = map.Bytes.ToArray();
        // Change one byte in the first data field's payload, keeping the rest of the circle.
        var data = map.Blocks.FirstOrDefault(b => b.Kind == BlockKind.Data && b.Sector > 0);
        int at = data.Length > 1 ? data.Start + 1 : 200;
        if (at < track.Length) track[at] ^= 0x5A;
        loaded.Media.ReplaceTrack(0, 0, track);
        var result = loaded.Store.WriteTrack(0, 0, track);
        Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["kind"] = result.Kind.ToString(),
            ["path"] = result.Path,
            ["sourceUnchanged"] = File.ReadAllBytes(path).SequenceEqual(original),
            ["originalCopyUnchanged"] = original.SequenceEqual(File.ReadAllBytes(copy)),
            ["newFileExists"] = result.Path is not null && File.Exists(result.Path),
        }, Json));
        return 0;
    }

    static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
