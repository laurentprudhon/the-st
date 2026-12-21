using System.Collections.Immutable;

namespace TheST.Emulator.Analysis;

/// <summary>What one in-place replace did: the volume path, its byte size, its chain and the clusters written.</summary>
public sealed record VolumeWriteResult(string Path, int Size, ImmutableArray<int> Chain, int ClustersWritten);

/// <summary>
/// The FAT12 volume writer: <see cref="Volume"/>'s inverse for one same-size file. The replacement
/// is written in place on the file's own cluster chain (<see cref="VolumeFile.Chain"/>), in chain
/// order — a fragmented file's clusters are written where the FAT says they are, not where they lie
/// on the platter — and only the directory entry's declared Size bytes are touched:
///
/// <list type="bullet">
/// <item>a size change is refused by name (it would need cluster allocation and a rewritten FAT and
/// directory entry; the S5 rebuild's files round-trip to the same size, so the writer stays one
/// mechanism);</item>
/// <item>the last partial cluster's tail, the boot sector, both FAT copies, the root directory and
/// every other file's clusters are left byte-for-byte as the volume has them;</item>
/// <item>the plan is validated before a byte is copied, so a refusal leaves the image unmodified.</item>
/// </list>
/// </summary>
public static class VolumeWriter
{
    /// <summary>
    /// Replace the bytes of one file in place: <paramref name="bytes"/> must be exactly the size the
    /// directory entry declares. The volume's <see cref="Volume.LogicalImage"/> is mutated; re-open the
    /// volume over it to read the result back.
    /// </summary>
    public static VolumeWriteResult ReplaceFile(Volume volume, string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bytes);

        VolumeFile file = volume.Find(path)
            ?? throw new InvalidOperationException($"no such file in the volume: {path}");
        if (file.IsDirectory)
        {
            throw new InvalidOperationException($"'{file.Path}' is a directory, not a file");
        }

        if (bytes.Length != file.Size)
        {
            throw new InvalidOperationException(
                $"'{file.Path}' declares {file.Size} bytes but the replacement is {bytes.Length}: " +
                "the volume writer replaces bytes in place on the file's cluster chain; a size change " +
                "would need cluster allocation and is refused");
        }

        if (bytes.Length == 0)
        {
            return new VolumeWriteResult(file.Path, 0, file.Chain, 0);
        }

        int clusterBytes = volume.ClusterBytes;
        if (clusterBytes <= 0)
        {
            throw new InvalidOperationException("the volume carries no usable cluster geometry (no BPB)");
        }

        long capacity = (long)file.Chain.Length * clusterBytes;
        if (capacity < bytes.Length)
        {
            throw new InvalidOperationException(
                $"'{file.Path}' chain holds {capacity} bytes in {file.Chain.Length} cluster(s), fewer than " +
                $"the {bytes.Length} bytes its directory entry declares; refusing a partial write");
        }

        // ---- the plan: cluster offset, source offset, count — validated before any byte moves --------
        byte[] logical = volume.LogicalImage;
        var plan = new List<(int Offset, int Source, int Count)>();
        int source = 0;
        foreach (int cluster in file.Chain)
        {
            if (source >= bytes.Length)
            {
                break;
            }

            int offset = volume.ClusterOffset(cluster);
            int count = Math.Min(bytes.Length - source, clusterBytes);
            int room = offset < 0 ? 0 : Math.Max(0, logical.Length - offset);
            if (offset < 0 || count > room)
            {
                throw new InvalidOperationException(
                    $"'{file.Path}' cluster {cluster} at byte {offset} holds {room} bytes of the {count} " +
                    "needed; the image is shorter than the chain the directory entry names");
            }

            plan.Add((offset, source, count));
            source += count;
        }

        if (source != bytes.Length)
        {
            throw new InvalidOperationException(
                $"'{file.Path}' chain can be written for {source} of the {bytes.Length} bytes declared");
        }

        // ---- the write: the file's bytes only; the last cluster's tail past Size keeps the volume's bytes -
        foreach ((int offset, int from, int count) in plan)
        {
            Array.Copy(bytes, from, logical, offset, count);
        }

        return new VolumeWriteResult(file.Path, bytes.Length, file.Chain, plan.Count);
    }
}
