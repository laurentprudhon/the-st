using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using TheST.Emulator.Media;

namespace TheST.Emulator.Analysis;

/// <summary>What went wrong while reading a volume — never a hang, always a named row.</summary>
public enum VolumeDiagnosticKind
{
    BrokenChain,
    Truncated,
    Cycle,
    OutOfRange,
    BadCluster,
    BpbMissing,
    FatCountNotTwo
}

/// <summary>One diagnostic row: its kind, the file or directory it was found on, and what happened.</summary>
public sealed record VolumeDiagnostic(VolumeDiagnosticKind Kind, string Path, string Detail);

/// <summary>One entry in the recursive volume tree. Deleted and volume-label entries are not in it.</summary>
public sealed class VolumeFile
{
    internal VolumeFile(string path, string name, byte attributes, int firstCluster, int size,
                        ImmutableArray<int> chain, ImmutableArray<VolumeFile> children)
    {
        Path = path;
        Name = name;
        Attributes = attributes;
        FirstCluster = firstCluster;
        Size = size;
        Chain = chain;
        Children = children;
    }

    public string Path { get; }
    public string Name { get; }
    public byte Attributes { get; }
    public int FirstCluster { get; }
    public int Size { get; }
    public ImmutableArray<int> Chain { get; }
    public bool IsDirectory => (Attributes & 0x10) != 0;
    public bool IsVolumeLabel => (Attributes & 0x08) != 0;
    public ImmutableArray<VolumeFile> Children { get; }
}

/// <summary>The volume's report: container facts, the BPB as a claim, boot verdict, FAT map and diagnostics.</summary>
public sealed class VolumeReport
{
    public ImageFormat Format { get; init; }
    public ImageGeometry Geometry { get; init; }
    public BpbInfo? Bpb { get; init; }
    public bool BpbAgrees { get; init; }
    public string? VolumeLabel { get; init; }
    public ImmutableArray<byte> BootSector { get; init; }
    public ushort BootChecksum { get; init; }
    public bool Bootable { get; init; }
    public bool BootSectorPresent { get; init; }
    public int FatCount { get; init; }
    public int SectorsPerFat { get; init; }
    public bool FatCopiesAgree { get; init; }
    public int? FatCopyMismatchOffset { get; init; }
    public int RootOffsetBytes { get; init; }
    public int RootEntriesDeclared { get; init; }
    public int RootEntriesFound { get; init; }
    public int DeletedEntries { get; init; }
    public int VolumeLabelEntries { get; init; }
    public int UsedClusters { get; init; }
    public int FreeClusters { get; init; }
    public int BadClusters { get; init; }
    public ImmutableArray<string> Flags { get; init; }
    public ImmutableArray<VolumeDiagnostic> Diagnostics { get; init; }
}

/// <summary>
/// The FAT12 volume over the loader's flat logical image. Every field of the BPB comes from
/// <see cref="DiskImageLoader.DecodeBpb"/> (little-endian, never re-read here); the FAT12 entries
/// and directory fields are DOS little-endian, while a PRG and the 68000 are big-endian — the two
/// readers are deliberately separate (<see cref="PrgFile"/> owns the big-endian one).
/// </summary>
public sealed class Volume
{
    const int Sector = 512;
    const int MaxDepth = 16;

    readonly byte[] _logical;
    readonly ImageInfo _info;
    readonly BpbInfo? _bpb;
    readonly int _bytesPerSector;
    readonly int _sectorsPerCluster;
    readonly int _clusterBytes;
    readonly int _fatOffset;
    readonly int _fatBytes;
    readonly int _rootOffset;
    readonly int _rootLength;
    readonly int _dataStartSector;
    readonly int _maxCluster;
    readonly ImmutableArray<int> _fat;

    Volume(byte[] logical, ImageInfo info)
    {
        ArgumentNullException.ThrowIfNull(logical);
        ArgumentNullException.ThrowIfNull(info);

        _logical = logical;
        _info = info;
        _bpb = info.Bpb;

        var diagnostics = ImmutableArray.CreateBuilder<VolumeDiagnostic>();
        var flags = ImmutableArray.CreateBuilder<string>();
        flags.AddRange(info.Flags);

        // ---- the boot sector: reported, never executed -----------------------------------------
        ImmutableArray<byte> boot = info.BootSector;
        if (logical.Length >= Sector)
        {
            boot = ImmutableArray.Create(logical, 0, Sector);
        }

        bool bootPresent = boot.Length == Sector;
        ushort checksum = 0;
        if (bootPresent)
        {
            int sum = 0;
            for (int word = 0; word < 256; word++)
            {
                sum = (sum + ((boot[word * 2] << 8) | boot[word * 2 + 1])) & 0xFFFF;
            }

            checksum = (ushort)sum;
        }

        bool bootable = bootPresent && checksum == 0x1234;

        if (_bpb is null)
        {
            diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.BpbMissing, string.Empty,
                "the loader decoded no BPB from the boot sector"));
            Report = new VolumeReport
            {
                Format = info.Format,
                Geometry = info.Geometry,
                Bpb = null,
                BpbAgrees = info.BpbAgrees,
                VolumeLabel = info.VolumeLabel,
                BootSector = boot,
                BootChecksum = checksum,
                Bootable = bootable,
                BootSectorPresent = bootPresent,
                Flags = flags.ToImmutable(),
                Diagnostics = diagnostics.ToImmutable(),
                RootEntriesDeclared = 0,
                RootEntriesFound = 0,
                FatCopiesAgree = true,
                FatCopyMismatchOffset = null
            };
            Files = ImmutableArray<VolumeFile>.Empty;
            return;
        }

        BpbInfo bpb = _bpb.Value;
        _bytesPerSector = bpb.BytesPerSector;
        _sectorsPerCluster = bpb.SectorsPerCluster;
        _clusterBytes = _bytesPerSector * _sectorsPerCluster;
        _fatOffset = bpb.ReservedSectors * _bytesPerSector;
        _fatBytes = bpb.SectorsPerFat * _bytesPerSector;
        _rootOffset = (bpb.ReservedSectors + (bpb.FatCount * bpb.SectorsPerFat)) * _bytesPerSector;
        _rootLength = bpb.RootEntries * 32;

        if (bpb.FatCount != 2)
        {
            diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.FatCountNotTwo, string.Empty,
                $"FatCount={bpb.FatCount}; the root is placed at ReservedSectors + FatCount*SectorsPerFat " +
                "(TOS's Getbpb bakes in two FATs; the volume is reported, never reshaped)"));
        }

        if (_bytesPerSector != Sector || _sectorsPerCluster <= 0 || bpb.ReservedSectors <= 0 ||
            bpb.SectorsPerFat <= 0 || bpb.RootEntries <= 0)
        {
            diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.BpbMissing, string.Empty,
                $"the BPB is not a usable FAT12 volume (bytes/sector {bpb.BytesPerSector}, " +
                $"sectors/cluster {bpb.SectorsPerCluster}, reserved {bpb.ReservedSectors}, " +
                $"sectors/FAT {bpb.SectorsPerFat}, root entries {bpb.RootEntries})"));
            Report = new VolumeReport
            {
                Format = info.Format,
                Geometry = info.Geometry,
                Bpb = bpb,
                BpbAgrees = info.BpbAgrees,
                VolumeLabel = info.VolumeLabel,
                BootSector = boot,
                BootChecksum = checksum,
                Bootable = bootable,
                BootSectorPresent = bootPresent,
                FatCount = bpb.FatCount,
                SectorsPerFat = bpb.SectorsPerFat,
                Flags = flags.ToImmutable(),
                Diagnostics = diagnostics.ToImmutable(),
                RootOffsetBytes = _rootOffset,
                RootEntriesDeclared = bpb.RootEntries,
                RootEntriesFound = 0,
                FatCopiesAgree = true,
                FatCopyMismatchOffset = null
            };
            Files = ImmutableArray<VolumeFile>.Empty;
            return;
        }

        int imageSectors = logical.Length / _bytesPerSector;
        int claimed = bpb.TotalSectors > int.MaxValue ? imageSectors : (int)bpb.TotalSectors;
        int effectiveTotal = claimed <= 0 ? imageSectors : Math.Min(claimed, imageSectors);
        _dataStartSector = bpb.ReservedSectors + (bpb.FatCount * bpb.SectorsPerFat) +
                           ((bpb.RootEntries * 32 + _bytesPerSector - 1) / _bytesPerSector);
        int dataSectors = Math.Max(0, effectiveTotal - _dataStartSector);
        int dataClusters = _sectorsPerCluster == 0 ? 0 : dataSectors / _sectorsPerCluster;
        _maxCluster = dataClusters + 1;

        // ---- the first FAT copy as 12-bit entries (the second copy is compared, never followed) ---
        bool copiesAgree = true;
        int? mismatch = null;
        if (bpb.FatCount >= 2)
        {
            int second = _fatOffset + _fatBytes;
            int compare = Math.Min(_fatBytes, logical.Length - _fatOffset);
            compare = Math.Min(compare, Math.Max(0, logical.Length - second));
            for (int i = 0; i < compare; i++)
            {
                if (logical[_fatOffset + i] != logical[second + i])
                {
                    copiesAgree = false;
                    mismatch = i;
                    break;
                }
            }

            if (compare < _fatBytes)
            {
                copiesAgree = false;
                mismatch ??= compare;
            }
        }

        if (!copiesAgree && mismatch is { } mismatchAt)
        {
            flags.Add($"fat: copy 2 differs from copy 1 at FAT byte {mismatchAt}");
        }

        var fat = ImmutableArray.CreateBuilder<int>();
        for (int cluster = 0; cluster <= _maxCluster; cluster++)
        {
            fat.Add(ReadFatEntry(cluster));
        }

        _fat = fat.ToImmutable();

        int used = 0, free = 0, bad = 0;
        for (int cluster = 2; cluster <= _maxCluster; cluster++)
        {
            int value = _fat[cluster];
            if (value == 0)
            {
                free++;
            }
            else if (value == 0xFF7)
            {
                bad++;
            }
            else
            {
                used++;
            }
        }

        // ---- the root directory (fixed table), then the recursive tree -------------------------
        int deleted = 0, volumeLabels = 0;
        string? labelEntry = null;
        string? volumeLabel = bpb.VolumeLabel;
        var root = ImmutableArray.CreateBuilder<VolumeFile>();

        byte[] rootBytes = Slice(_rootOffset, _rootLength);
        ParseDirectory(rootBytes, string.Empty, root, ref deleted, ref volumeLabels, ref labelEntry,
                       new HashSet<int>(), 0, diagnostics, flags);

        if (volumeLabels > 0 && string.IsNullOrEmpty(volumeLabel))
        {
            volumeLabel = labelEntry;
        }

        var orderedRoot = root.OrderBy(file => file.Name, StringComparer.Ordinal).ToImmutableArray();
        Files = orderedRoot;

        Report = new VolumeReport
        {
            Format = info.Format,
            Geometry = info.Geometry,
            Bpb = bpb,
            BpbAgrees = info.BpbAgrees,
            VolumeLabel = volumeLabel,
            BootSector = boot,
            BootChecksum = checksum,
            Bootable = bootable,
            BootSectorPresent = bootPresent,
            FatCount = bpb.FatCount,
            SectorsPerFat = bpb.SectorsPerFat,
            FatCopiesAgree = copiesAgree,
            FatCopyMismatchOffset = mismatch,
            RootOffsetBytes = _rootOffset,
            RootEntriesDeclared = bpb.RootEntries,
            RootEntriesFound = orderedRoot.Length,
            DeletedEntries = deleted,
            VolumeLabelEntries = volumeLabels,
            UsedClusters = used,
            FreeClusters = free,
            BadClusters = bad,
            Flags = flags.ToImmutable(),
            Diagnostics = diagnostics.ToImmutable()
        };
    }

    public VolumeReport Report { get; }
    public ImmutableArray<VolumeFile> Files { get; }

    /// <summary>
    /// The flat logical image the volume was opened over — the same array, never a copy: a writer
    /// (<see cref="VolumeWriter"/>) mutates it in place and a re-open over it reads the result back.
    /// </summary>
    public byte[] LogicalImage => _logical;

    /// <summary>Bytes per cluster (bytes per sector × sectors per cluster); 0 when the BPB was unusable.</summary>
    public int ClusterBytes => _clusterBytes;

    /// <summary>The byte offset of the cluster's first byte in <see cref="LogicalImage"/>.</summary>
    public int ClusterOffset(int cluster) =>
        (_dataStartSector + ((cluster - 2) * _sectorsPerCluster)) * _bytesPerSector;

    /// <summary>Open a volume over the loader's own description: no second container reader.</summary>
    public static Volume Open(LoadedImage loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        return Open(DiskImageLoader.LogicalImage(loaded), loaded.Info);
    }

    /// <summary>Open a volume over the flat logical image and the loader's info.</summary>
    public static Volume Open(byte[] logical, ImageInfo info) => new(logical, info);

    /// <summary>Find one entry by its normalized path (case-insensitive 8.3).</summary>
    public VolumeFile? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string normalized = path.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0)
        {
            return null;
        }

        string[] parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        ImmutableArray<VolumeFile> current = Files;
        VolumeFile? found = null;
        foreach (string part in parts)
        {
            found = current.FirstOrDefault(file => string.Equals(file.Name, part, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                return null;
            }

            current = found.Children;
        }

        return found;
    }

    /// <summary>Read one file's bytes: clusters in chain order, stopping exactly at Size.</summary>
    public byte[] ReadFile(string path)
    {
        VolumeFile? file = Find(path);
        if (file is null)
        {
            throw new FileNotFoundException($"no such file in the volume: {path}");
        }

        if (file.IsDirectory)
        {
            throw new InvalidOperationException($"'{path}' is a directory");
        }

        long available = (long)file.Chain.Length * _clusterBytes;
        int take = (int)Math.Min(Math.Max(file.Size, 0), available);
        if (take <= 0 && file.Size > 0 && file.Chain.Length == 0)
        {
            return [];
        }

        var bytes = new byte[take];
        int written = 0;
        int remaining = take;
        foreach (int cluster in file.Chain)
        {
            if (remaining <= 0)
            {
                break;
            }

            int offset = ClusterOffset(cluster);
            int count = Math.Min(remaining, _clusterBytes);
            count = Math.Min(count, Math.Max(0, _logical.Length - offset));
            if (count <= 0)
            {
                break;
            }

            Array.Copy(_logical, offset, bytes, written, count);
            written += count;
            remaining -= count;
        }

        if (written == bytes.Length)
        {
            return bytes;
        }

        var trimmed = new byte[written];
        Array.Copy(bytes, trimmed, written);
        return trimmed;
    }

    /// <summary>Extract all files (or one file, when <paramref name="path"/> is given) under a directory.</summary>
    public ImmutableArray<string> ExtractTo(string directory, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        if (string.IsNullOrEmpty(path) || string.Equals(path, "all", StringComparison.OrdinalIgnoreCase))
        {
            return ExtractAll(directory);
        }

        VolumeFile? file = Find(path);
        if (file is null)
        {
            throw new FileNotFoundException($"no such file in the volume: {path}");
        }

        if (file.IsDirectory)
        {
            throw new InvalidOperationException($"'{path}' is a directory, not a file");
        }

        string relative = SafeRelative(file.Path);
        string target = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
        string? parent = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllBytes(target, ReadFile(file.Path));
        return ImmutableArray.Create(file.Path);
    }

    /// <summary>Extract every file of the tree, keeping the directory layout.</summary>
    public ImmutableArray<string> ExtractAll(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        Directory.CreateDirectory(directory);
        var written = new List<string>();
        ExtractChildren(Files, directory, written);
        written.Sort(StringComparer.Ordinal);
        return written.ToImmutableArray();
    }

    void ExtractChildren(ImmutableArray<VolumeFile> entries, string directory, List<string> written)
    {
        foreach (VolumeFile file in entries)
        {
            if (file.IsDirectory)
            {
                string sub = Path.Combine(directory, SafeRelative(file.Name).Replace('/', Path.DirectorySeparatorChar));
                ExtractChildren(file.Children, sub, written);
                continue;
            }

            string relative = SafeRelative(file.Path);
            string target = Path.Combine(directory, SafeRelative(file.Name));
            string? parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            File.WriteAllBytes(target, ReadFile(file.Path));
            written.Add(relative);
        }
    }

    static string SafeRelative(string path)
    {
        string cleaned = path.Replace('\\', '/').Trim('/');
        foreach (string part in cleaned.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == ".." || part.Contains(':'))
            {
                throw new InvalidOperationException($"unsafe volume path: '{path}'");
            }
        }

        return cleaned;
    }

    // =========================================================================================
    // FAT12
    // =========================================================================================

    int ReadFatEntry(int cluster)
    {
        if (cluster < 0 || cluster > _maxCluster)
        {
            return 0;
        }

        int offset = _fatOffset + (cluster + (cluster / 2));
        if (offset < 0 || offset + 1 >= _logical.Length || offset + 1 >= _fatOffset + _fatBytes)
        {
            return 0;
        }

        byte first = _logical[offset];
        byte second = _logical[offset + 1];
        int value = (cluster & 1) == 0
            ? first | ((second & 0x0F) << 8)
            : (first >> 4) | (second << 4);
        return value & 0xFFF;
    }

    bool FatEntryValid(int cluster) => cluster >= 2 && cluster <= _maxCluster;

    ImmutableArray<int> WalkChain(int firstCluster, string path,
                                  ImmutableArray<VolumeDiagnostic>.Builder diagnostics)
    {
        var chain = ImmutableArray.CreateBuilder<int>();
        if (firstCluster == 0)
        {
            return ImmutableArray<int>.Empty;
        }

        if (!FatEntryValid(firstCluster))
        {
            diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.OutOfRange, path,
                $"first cluster {firstCluster} is outside 2..{_maxCluster}"));
            return ImmutableArray<int>.Empty;
        }

        var visited = new HashSet<int>();
        int cluster = firstCluster;
        int guard = 0;
        while (true)
        {
            if (!FatEntryValid(cluster))
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.OutOfRange, path,
                    $"link to cluster {cluster} is outside 2..{_maxCluster}"));
                break;
            }

            if (!visited.Add(cluster))
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.Cycle, path,
                    $"cluster {cluster} repeats in the chain"));
                break;
            }

            chain.Add(cluster);
            if (++guard > _maxCluster + 2)
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.Cycle, path,
                    "the chain did not reach an end-of-chain mark"));
                break;
            }

            int next = _fat[cluster];
            if (next >= 0xFF8)
            {
                break;
            }

            if (next == 0xFF7)
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.BadCluster, path,
                    $"cluster {cluster} links to the bad-cluster mark $FF7"));
                break;
            }

            if (next is 0 or 1)
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.BrokenChain, path,
                    $"cluster {cluster} links to free cluster {next} ($000/$001)"));
                break;
            }

            if (next < 2 || next > _maxCluster)
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.OutOfRange, path,
                    $"cluster {cluster} links to {next}, outside 2..{_maxCluster}"));
                break;
            }

            cluster = next;
        }

        return chain.ToImmutable();
    }

    // =========================================================================================
    // Directories
    // =========================================================================================

    void ParseDirectory(byte[] data, string prefix, ImmutableArray<VolumeFile>.Builder output,
                        ref int deleted, ref int volumeLabels, ref string? labelEntry,
                        HashSet<int> ancestors, int depth,
                        ImmutableArray<VolumeDiagnostic>.Builder diagnostics,
                        ImmutableArray<string>.Builder flags)
    {
        for (int at = 0; at + 32 <= data.Length; at += 32)
        {
            byte first = data[at];
            if (first == 0)
            {
                break;          // end of this directory
            }

            if (first == 0xE5)
            {
                deleted++;
                continue;       // deleted entry
            }

            byte attributes = data[at + 11];
            if ((attributes & 0x0F) == 0x0F)
            {
                continue;       // VFAT long-name slot (FAT12 has none)
            }

            string name = EntryName(data.AsSpan(at, 11));
            if ((attributes & 0x08) != 0)
            {
                volumeLabels++;
                labelEntry ??= name;
                continue;       // volume label
            }

            if (name == "." || name == "..")
            {
                continue;       // every subdirectory begins with both; never files
            }

            ushort cluster = (ushort)(data[at + 26] | (data[at + 27] << 8));
            int size = data[at + 28] | (data[at + 29] << 8) | (data[at + 30] << 16) | (data[at + 31] << 24);
            if (size < 0)
            {
                size = 0;
            }

            string path = prefix.Length == 0 ? name : $"{prefix}/{name}";
            bool isDirectory = (attributes & 0x10) != 0;

            if (isDirectory)
            {
                var children = ImmutableArray.CreateBuilder<VolumeFile>();
                ImmutableArray<int> chain = ImmutableArray<int>.Empty;
                if (cluster == 0)
                {
                    // An empty subdirectory is legal (first cluster 0).
                }
                else if (!FatEntryValid(cluster))
                {
                    diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.OutOfRange, path,
                        $"directory first cluster {cluster} is outside 2..{_maxCluster}"));
                }
                else if (ancestors.Contains(cluster))
                {
                    diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.Cycle, path,
                        $"directory cluster {cluster} links back to an ancestor"));
                }
                else if (depth >= MaxDepth)
                {
                    diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.Cycle, path,
                        $"directory depth {depth} exceeds the allowance {MaxDepth}"));
                }
                else
                {
                    chain = WalkChain(cluster, path, diagnostics);
                    byte[] directoryBytes = ReadClusters(chain);
                    var innerAncestors = new HashSet<int>(ancestors) { cluster };
                    ParseDirectory(directoryBytes, path, children, ref deleted, ref volumeLabels, ref labelEntry,
                                   innerAncestors, depth + 1, diagnostics, flags);
                }

                ImmutableArray<VolumeFile> orderedChildren = children
                    .OrderBy(file => file.Name, StringComparer.Ordinal)
                    .ToImmutableArray();
                output.Add(new VolumeFile(path, name, attributes, cluster, 0, chain, orderedChildren));
                continue;
            }

            ImmutableArray<int> fileChain = WalkChain(cluster, path, diagnostics);
            long available = (long)fileChain.Length * _clusterBytes;
            if (available < size)
            {
                diagnostics.Add(new VolumeDiagnostic(VolumeDiagnosticKind.Truncated, path,
                    $"chain holds {available} bytes but the directory entry declares {size}"));
            }

            output.Add(new VolumeFile(path, name, attributes, cluster, size, fileChain,
                                      ImmutableArray<VolumeFile>.Empty));
        }
    }

    byte[] ReadClusters(ImmutableArray<int> chain)
    {
        var bytes = new byte[chain.Length * _clusterBytes];
        int written = 0;
        foreach (int cluster in chain)
        {
            int offset = ClusterOffset(cluster);
            int count = Math.Min(_clusterBytes, Math.Max(0, _logical.Length - offset));
            if (count > 0)
            {
                Array.Copy(_logical, offset, bytes, written, count);
            }

            written += _clusterBytes;
        }

        return bytes;
    }

    byte[] Slice(int offset, int length)
    {
        var bytes = new byte[length];
        if (offset < 0 || offset >= _logical.Length)
        {
            return bytes;
        }

        int count = Math.Min(length, _logical.Length - offset);
        Array.Copy(_logical, offset, bytes, 0, count);
        return bytes;
    }

    static string EntryName(ReadOnlySpan<byte> field)
    {
        string name = Encoding.ASCII.GetString(field[..8]).TrimEnd(' ', '\0');
        string extension = Encoding.ASCII.GetString(field.Slice(8, 3)).TrimEnd(' ', '\0');
        return extension.Length == 0 ? name : $"{name}.{extension}";
    }
}

/// <summary>SHA-256 helpers for the CLI and the witnesses (System.Security.Cryptography, no package).</summary>
public static class AnalysisHash
{
    public static string Sha256Hex(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
