using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Media;

namespace TheST.Emulator.Analysis;

/// <summary>The project's own identity from its <c>project.json</c>: the input's kind and its file name.</summary>
public sealed record ProjectSource(string Kind, string Name);

/// <summary>One volume file the rebuild replaced: its path, size, chain and the three hashes.</summary>
public sealed record RebuiltFile(string Path, int Size, ImmutableArray<int> Chain,
                                 string OriginalSha256, string CompiledSha256, string RebuiltSha256, bool Equal);

/// <summary>One volume file the rebuild left alone: its path, size, hash and whether it read back unchanged.</summary>
public sealed record PreservedFile(string Path, int Size, string Sha256, bool Equal);

/// <summary>
/// The rebuild's outcome: the project's source name, the compiled bytes' identity, every file replaced
/// and every file preserved, and the container before and after — the rebuilt image's sha256 beside
/// the original's.
/// </summary>
public sealed class RebuildReport
{
    public string Kind { get; init; } = "prg";
    public string SourceName { get; init; } = string.Empty;
    public int CompiledBytes { get; init; }
    public string CompiledSha256 { get; init; } = string.Empty;
    public int Tracks { get; init; }
    public int Sides { get; init; }
    public int SectorsPerTrack { get; init; }
    public int BytesPerSector { get; init; }
    public int ImageBytes { get; init; }
    public string OriginalImageSha256 { get; init; } = string.Empty;
    public string RebuiltImageSha256 { get; init; } = string.Empty;
    public bool ImageEqual { get; init; }
    public ImmutableArray<RebuiltFile> Replaced { get; init; } = ImmutableArray<RebuiltFile>.Empty;
    public ImmutableArray<PreservedFile> Preserved { get; init; } = ImmutableArray<PreservedFile>.Empty;

    /// <summary>The files read back equal to the originals and the container byte-identical.</summary>
    public bool Equal =>
        ImageEqual && Replaced.All(file => file.Equal) && Preserved.All(file => file.Equal);

    /// <summary>The rebuilt <c>.st</c> bytes (written by the CLI's <c>--write</c>).</summary>
    public byte[] Image { get; init; } = [];
}

/// <summary>
/// The rebuild: compile a reversible-C project, put the rebuilt file's bytes back into the original
/// volume on the file's own cluster chain, and re-encode the container as a <c>.st</c>.
///
/// <para>
/// Which volume files a project maps to: by default every entry whose 8.3 file name equals the
/// project's own source file name (case-insensitively) in any directory — so a project built from
/// <c>RICK.PRG</c> replaces both <c>RICK.PRG</c> and <c>AUTO/RICK.PRG</c> when the volume carries
/// the same file twice; <c>--path &lt;volume path&gt;</c> names exactly one entry instead. The
/// files the rebuild does not name (e.g. <c>RUN.S</c>) are copied back through the reader and
/// reported as preserved, so a byte-identical image is the witness for them.
/// </para>
/// </summary>
public static class Rebuilder
{
    /// <summary>
    /// The project's source identity read from its <c>project.json</c> (<c>"prg": {"name": …}</c>
    /// or <c>"rom": {"name": …}</c>), or null when the file is a flat project document and names no
    /// input.
    /// </summary>
    public static ProjectSource? TryReadSource(string projectPath)
    {
        ArgumentNullException.ThrowIfNull(projectPath);
        string manifestPath = Directory.Exists(projectPath) ? Path.Combine(projectPath, "project.json") : projectPath;
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (string kind in new[] { "prg", "rom" })
        {
            if (root.TryGetProperty(kind, out JsonElement entry) && entry.ValueKind == JsonValueKind.Object &&
                entry.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String &&
                !string.IsNullOrEmpty(name.GetString()))
            {
                return new ProjectSource(kind, name.GetString()!);
            }
        }

        return null;
    }

    /// <summary>
    /// Compile <paramref name="project"/>, replace its file (every volume entry named
    /// <paramref name="sourceName"/>, or the one at <paramref name="volumePath"/>) in the volume
    /// opened over <paramref name="original"/>'s logical image, read every touched and untouched
    /// file back through a fresh volume and encode the container with <see cref="StWriter"/>.
    /// Refusals throw before the image is written.
    /// </summary>
    public static RebuildReport Rebuild(ProjectDocument project, string sourceName, LoadedImage original,
                                        string? volumePath = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(original);

        CompileResult compiled = Compiler.Compile(project);
        if (!compiled.Ok)
        {
            throw new InvalidOperationException($"compile failed: {compiled.Error!.Locate()}");
        }

        byte[] logical = DiskImageLoader.LogicalImage(original);
        string originalImageSha = AnalysisHash.Sha256Hex(logical);
        Volume volume = Volume.Open(logical, original.Info);
        if (volume.Report.Bpb is null)
        {
            throw new InvalidOperationException("the image carries no usable BPB: its volume cannot be written");
        }

        // ---- which volume files the project maps to ------------------------------------------------
        var targets = new List<VolumeFile>();
        if (volumePath is not null)
        {
            VolumeFile one = volume.Find(volumePath)
                ?? throw new InvalidOperationException($"no such file in the volume: {volumePath}");
            if (one.IsDirectory)
            {
                throw new InvalidOperationException($"'{one.Path}' is a directory, not a file");
            }

            targets.Add(one);
        }
        else
        {
            if (string.IsNullOrEmpty(sourceName))
            {
                throw new InvalidOperationException(
                    "the project names no source file; pass --path <volume path>");
            }

            foreach (VolumeFile file in Flatten(volume.Files))
            {
                if (!file.IsDirectory && string.Equals(file.Name, sourceName, StringComparison.OrdinalIgnoreCase))
                {
                    targets.Add(file);
                }
            }

            if (targets.Count == 0)
            {
                throw new InvalidOperationException(
                    $"no volume file is named '{sourceName}'; pass --path <volume path> to name one");
            }

            targets.Sort((left, right) => string.CompareOrdinal(left.Path, right.Path));
        }

        // ---- the originals, read before any byte moves ---------------------------------------------
        var originalBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (VolumeFile target in targets)
        {
            originalBytes[target.Path] = volume.ReadFile(target.Path);
        }

        var targetPaths = targets.Select(target => target.Path).ToHashSet(StringComparer.Ordinal);
        var preservedBefore = new List<(string Path, int Size, string Sha256)>();
        foreach (VolumeFile file in Flatten(volume.Files))
        {
            if (!file.IsDirectory && !targetPaths.Contains(file.Path))
            {
                preservedBefore.Add((file.Path, file.Size, AnalysisHash.Sha256Hex(volume.ReadFile(file.Path))));
            }
        }

        // ---- write the rebuilt bytes in place on each target's own chain ----------------------------
        var replaced = ImmutableArray.CreateBuilder<RebuiltFile>();
        foreach (VolumeFile target in targets)
        {
            VolumeWriter.ReplaceFile(volume, target.Path, compiled.Prg);
        }

        // ---- read back through a fresh volume over the mutated logical image ------------------------
        Volume check = Volume.Open(logical, original.Info);
        string compiledSha = AnalysisHash.Sha256Hex(compiled.Prg);
        foreach (VolumeFile target in targets)
        {
            byte[] back = check.ReadFile(target.Path);
            byte[] before = originalBytes[target.Path];
            string rebuiltSha = AnalysisHash.Sha256Hex(back);
            bool equal = back.AsSpan().SequenceEqual(before) && rebuiltSha == compiledSha;
            replaced.Add(new RebuiltFile(target.Path, target.Size, target.Chain,
                AnalysisHash.Sha256Hex(before), compiledSha, rebuiltSha, equal));
        }

        var preserved = ImmutableArray.CreateBuilder<PreservedFile>();
        foreach ((string path, int size, string sha256) in preservedBefore)
        {
            byte[] after = check.ReadFile(path);
            preserved.Add(new PreservedFile(path, size, sha256,
                after.Length == size && AnalysisHash.Sha256Hex(after) == sha256));
        }

        // ---- the container --------------------------------------------------------------------------
        byte[] image = StWriter.Encode(logical);
        string rebuiltImageSha = AnalysisHash.Sha256Hex(image);
        ImageGeometry geometry = original.Info.Geometry;

        return new RebuildReport
        {
            SourceName = volumePath is not null ? targets[0].Path : sourceName,
            CompiledBytes = compiled.Prg.Length,
            CompiledSha256 = compiledSha,
            Tracks = geometry.Tracks,
            Sides = geometry.Sides,
            SectorsPerTrack = geometry.SectorsPerTrack,
            BytesPerSector = geometry.BytesPerSector,
            ImageBytes = image.Length,
            OriginalImageSha256 = originalImageSha,
            RebuiltImageSha256 = rebuiltImageSha,
            ImageEqual = rebuiltImageSha == originalImageSha,
            Replaced = replaced.ToImmutable(),
            Preserved = preserved.ToImmutable(),
            Image = image
        };
    }

    static IEnumerable<VolumeFile> Flatten(ImmutableArray<VolumeFile> entries)
    {
        foreach (VolumeFile entry in entries)
        {
            yield return entry;
            foreach (VolumeFile child in Flatten(entry.Children))
            {
                yield return child;
            }
        }
    }
}

/// <summary>The <c>rebuild</c> verb: <c>rebuild &lt;project&gt; --image &lt;image.st&gt; [--write &lt;out.st&gt;] [--path &lt;volume path&gt;]</c>.</summary>
public static partial class Cli
{
    static JsonOut RebuildVerb(List<string> arguments)
    {
        RequirePositional(arguments, 1,
            "rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]");
        string projectPath = arguments[0];
        string? imagePath = null;
        string? writePath = null;
        string? volumePath = null;
        for (int index = 1; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--image":
                    imagePath = Next(arguments, ref index, "--image");
                    break;
                case "--write":
                    writePath = Next(arguments, ref index, "--write");
                    break;
                case "--path":
                    volumePath = Next(arguments, ref index, "--path");
                    break;
                default:
                    throw new ArgumentException(
                        $"unknown rebuild option '{arguments[index]}'; " +
                        "rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]");
            }
        }

        if (imagePath is null)
        {
            throw new ArgumentException("rebuild needs --image <image.st> (the original volume image)");
        }

        ProjectDocument project = ProjectDocument.Open(projectPath);
        ProjectSource? source = Rebuilder.TryReadSource(projectPath);
        if (volumePath is null && source is null)
        {
            throw new InvalidOperationException(
                "the project's project.json names no source file; pass --path <volume path>");
        }

        LoadedImage original = DiskImageLoader.Open(imagePath);
        RebuildReport report = Rebuilder.Rebuild(project, source?.Name ?? string.Empty, original, volumePath);
        if (writePath is not null)
        {
            File.WriteAllBytes(writePath, report.Image);
        }

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "rebuild").Prop("equal", report.Equal);
        json.Prop("kind", source?.Kind ?? string.Empty).Prop("sourceName", report.SourceName);
        json.BeginObject("compiled");
        json.Prop("bytes", report.CompiledBytes).Prop("sha256", report.CompiledSha256);
        json.EndObject();
        json.BeginObject("geometry");
        json.Prop("tracks", report.Tracks).Prop("sides", report.Sides)
            .Prop("sectorsPerTrack", report.SectorsPerTrack).Prop("bytesPerSector", report.BytesPerSector);
        json.EndObject();
        json.BeginObject("image");
        json.Prop("bytes", report.ImageBytes)
            .Prop("originalSha256", report.OriginalImageSha256)
            .Prop("rebuiltSha256", report.RebuiltImageSha256)
            .Prop("equal", report.ImageEqual);
        json.EndObject();
        json.BeginArray("replaced");
        foreach (RebuiltFile file in report.Replaced)
        {
            json.BeginObject();
            json.Prop("path", file.Path).Prop("size", file.Size).Prop("clusters", file.Chain.Length)
                .Prop("originalSha256", file.OriginalSha256).Prop("compiledSha256", file.CompiledSha256)
                .Prop("rebuiltSha256", file.RebuiltSha256).Prop("equal", file.Equal);
            json.EndObject();
        }

        json.EndArray();
        json.BeginArray("preserved");
        foreach (PreservedFile file in report.Preserved)
        {
            json.BeginObject();
            json.Prop("path", file.Path).Prop("size", file.Size).Prop("sha256", file.Sha256)
                .Prop("equal", file.Equal);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }
}
