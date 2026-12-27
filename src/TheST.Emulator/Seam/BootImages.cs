using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using TheST.Emulator.Media;

namespace TheST.Emulator.Seam;

/// <summary>
/// <para>One operating system the page may start the machine on (#295): what it is, which file it came
/// from, and — when the shell could not vouch for that file — the sentence that says why.</para>
///
/// <para><b>One teachable rule: an image the shell cannot vouch for is listed, never hidden.</b> The four
/// images are not alike (EmuTOS is in the tree under its manifest, TOS 1.62 is the owner's own file under
/// an accept-list), so a machine that cannot see one of them is the ordinary case, not an error: the entry
/// says <c>available: false</c> and a reason the page can put in a tooltip, which is what the media store
/// does for an entry it will not mount (#234). An option that vanished would leave the owner wondering
/// whether he had chosen wrongly.</para>
///
/// <para>The bytes are the shell's to read — it is the layer that may touch a file — and they arrive here
/// already verified: EmuTOS against its packaging's manifest, TOS 1.62 against
/// <c>roms/tos-hashes.json</c> through the one verifier the gate shares
/// (<see cref="Media.TosImage"/>).</para>
/// </summary>
public sealed class BootImage
{
    BootImage(string id, string os, string version, string language, string file, byte[]? rom, string? reason)
    {
        Id = id;
        Os = os;
        Version = version;
        Language = language;
        File = file;
        Bytes = rom;
        Reason = reason;
    }

    /// <summary>The seam's own name for the entry (`emutos-uk`, `tos162-fr`) — what the page sends back.</summary>
    public string Id { get; }

    /// <summary>The operating system's name, as the status bar spells it (`EmuTOS`, `TOS`).</summary>
    public string Os { get; }

    /// <summary>The version the packaging names (`1.4`, `1.62`).</summary>
    public string Version { get; }

    /// <summary>The image's language (`English (UK)`, `France`).</summary>
    public string Language { get; }

    /// <summary>The file's own name — the identity projection's `image` cell, never a host path (ADR 0016).</summary>
    public string File { get; }

    /// <summary>The image's bytes, or <see langword="null"/> when the shell could not vouch for them.</summary>
    public byte[]? Bytes { get; }

    /// <summary>Why this entry cannot be booted, or <see langword="null"/> when it can.</summary>
    public string? Reason { get; }

    /// <summary>Whether <see cref="Bytes"/> holds a verified image.</summary>
    public bool Available => Bytes is not null;

    /// <summary>An image the shell read and verified.</summary>
    public static BootImage Verified(string id, string os, string version, string language, string file, byte[] rom) =>
        new(id, os, version, language, file, rom, null);

    /// <summary>An image the shell looked for and could not vouch for — listed, with its reason.</summary>
    public static BootImage Unavailable(string id, string os, string version, string language, string file, string reason) =>
        new(id, os, version, language, file, null, reason);
}

/// <summary>
/// <para>The four start-up images (#295), in the order the page draws them, and which one the next
/// <c>power on</c> will use. The list is the shell's enumeration and the seam's contract: the page never
/// invents an option, and a verb never accepts an id the catalogue does not carry.</para>
///
/// <para><b>A start-up input is chosen while the machine is off</b> — the tube's own rule (#260), and the
/// reason this catalogue is mutable state of the seam rather than a command-line fact. <c>reset</c> is not
/// an image change: a warm reset stays on the bytes the machine booted.</para>
/// </summary>
public sealed class BootImageCatalogue
{
    readonly string _imagePath;
    readonly string? _tosDirectory;
    readonly string? _policyPath;
    readonly SpoolStore? _spool;
    List<BootImage> _images = [];
    string? _matched;
    string? _chosen;

    BootImageCatalogue(string imagePath, string? tosDirectory, string? policyPath, SpoolStore? spool)
    {
        _imagePath = imagePath;
        _tosDirectory = tosDirectory;
        _policyPath = policyPath;
        _spool = spool;
        Refresh();
    }

    /// <summary>The entries, in the page's order: EmuTOS UK, EmuTOS FR, TOS 1.62 UK, TOS 1.62 FR.</summary>
    public ImmutableArray<BootImage> Images => [.. _images];

    /// <summary>The entry the next <c>power on</c> will boot, or <see langword="null"/> for a shell whose
    /// <c>--image</c> is none of the four.</summary>
    public BootImage? Current { get; private set; }

    /// <summary>
    /// The catalogue a shell builds from what it could read: <paramref name="imagePath"/> is the boot
    /// image the shell started with — so the page opens showing the machine's own image rather than a
    /// list with nothing chosen — <paramref name="tosDirectory"/> is the optional <c>--tos-dir</c>, and
    /// <paramref name="spool"/> is the store whose uploaded TOS 1.62 images are the primary source
    /// (#334): a file the page uploaded, recognised by its signature, listed here and never as a disk.
    /// </summary>
    public static BootImageCatalogue Describe(
        string imagePath, string? tosDirectory, string? policyPath = null, SpoolStore? spool = null) =>
        new(imagePath, tosDirectory, policyPath, spool);

    /// <summary>
    /// Chooses the entry the next <c>power on</c> takes. A refusal is a sentence for the page's note line,
    /// in the verb's own voice — an unknown id and an unverified file are different refusals, because they
    /// are different mistakes.
    /// </summary>
    public bool Select(string id, out string refusal)
    {
        refusal = string.Empty;

        BootImage? image = _images.Find(entry => entry.Id == id);
        if (image is null)
        {
            refusal = $"boot-image: '{id}' is not one of the seam's images"
                + (_images.Count == 0 ? " (this shell offers none)" : $" ({string.Join(", ", _images.ConvertAll(entry => entry.Id))})");
            return false;
        }

        if (!image.Available)
        {
            refusal = $"boot-image: '{id}' is not available — {image.Reason}";
            return false;
        }

        _chosen = id;
        Current = image;
        return true;
    }

    /// <summary>
    /// <para>Re-reads everything the four entries rest on — the EmuTOS manifest beside the boot image,
    /// the store's directory, <c>--tos-dir</c> — and keeps <see cref="Current"/> where the page put it:
    /// the chosen entry while it is still available, else the one the <c>--image</c> names.</para>
    ///
    /// <para><b>The <c>images</c> projection calls this at every ask</b>, because an upload arrives while
    /// the shell runs (#334): the store's TOS half is a directory like the rest of the spool, so the
    /// selector shows a TOS image the moment its upload completes and no restart is owed.</para>
    /// </summary>
    public void Refresh()
    {
        _spool?.Refresh();
        (_images, _matched) = Enumerate();
        BootImage? chosen = _chosen is null ? null : _images.Find(entry => entry.Id == _chosen && entry.Available);
        Current = chosen
            ?? (_matched is null ? null : _images.Find(entry => entry.Id == _matched && entry.Available));
    }

    /// <summary>
    /// The four entries and the id the <c>--image</c> names (if any of the four is that file):
    /// EmuTOS from the manifest beside <c>--image</c>, TOS 1.62 from the store's uploaded images and
    /// from <c>--tos-dir</c>, each verified through <see cref="TosImage.TryLoad"/> against the
    /// accept-list.
    /// </summary>
    (List<BootImage> Images, string? Matched) Enumerate()
    {
        var images = new List<BootImage>();
        string wanted = Path.GetFullPath(_imagePath);
        string? matched = null;

        // EmuTOS: the manifest names every file and its hash, so the list and the identity are one
        // document's (roms/README.md §2).
        if (TryFindManifest(_imagePath, out string? directory, out JsonDocument? manifest, out string? release, out string? manifestName))
        {
            using (manifest)
            {
                JsonElement known = manifest!.RootElement.GetProperty("images");
                foreach ((string id, string language) in new[] { ("emutos-uk", "uk"), ("emutos-fr", "fr") })
                {
                    if (!known.TryGetProperty(language, out JsonElement entry)
                        || !entry.TryGetProperty("file", out JsonElement fileElement)
                        || fileElement.GetString() is not { } file)
                    {
                        images.Add(BootImage.Unavailable(id, "EmuTOS", release ?? "—", language, "—",
                            $"{manifestName} names no '{language}' image, so this entry has no file to boot"));
                        continue;
                    }

                    string spoken = entry.TryGetProperty("language", out JsonElement said) ? said.GetString() ?? language : language;
                    string path = Locate(directory!, file);
                    string expected = entry.TryGetProperty("sha256", out JsonElement recorded) ? recorded.GetString() ?? "" : "";

                    if (ReadVerified(path, expected, manifestName!, out byte[]? rom, out string? why))
                    {
                        images.Add(BootImage.Verified(id, "EmuTOS", release ?? "—", spoken, file, rom!));
                        if (string.Equals(Path.GetFullPath(path), wanted, StringComparison.Ordinal))
                        {
                            matched = id;
                        }
                    }
                    else
                    {
                        images.Add(BootImage.Unavailable(id, "EmuTOS", release ?? "—", spoken, file, why!));
                    }
                }
            }
        }
        else
        {
            foreach ((string id, string language) in new[] { ("emutos-uk", "uk"), ("emutos-fr", "fr") })
            {
                images.Add(BootImage.Unavailable(id, "EmuTOS", "—", language, "etos256" + language + ".img",
                    "no *-manifest.json beside the boot image names an EmuTOS image, so its bytes cannot be checked"));
            }
        }

        // TOS 1.62: the owner's own files — in the store (uploaded through the page's one upload, #334)
        // and in `--tos-dir` when a shell was started with one. The accept-list decides which language a
        // file is — a name is a name — so the scan takes the first file per slot that verifies *for that
        // slot's language*.
        var candidates = new List<(string Path, string Name)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (_spool is not null)
        {
            foreach (SpoolEntry entry in _spool.Entries)
            {
                if (entry.IsTos && seen.Add(entry.Path))
                {
                    candidates.Add((entry.Path, entry.Name));
                }
            }
        }

        if (_tosDirectory is not null)
        {
            string at = Path.GetFullPath(_tosDirectory);
            string[] files;
            try
            {
                files = Directory.Exists(at)
                    ? [.. Directory.GetFiles(at).Where(candidate => Path.GetExtension(candidate) is ".rom" or ".img" or ".bin").Order(StringComparer.Ordinal)]
                    : [];
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                files = [];
            }

            foreach (string candidate in files)
            {
                if (seen.Add(candidate))
                {
                    candidates.Add((candidate, Path.GetFileName(candidate)));
                }
            }
        }

        foreach ((string id, string prefix, string language) in new[]
                 {
                     ("tos162-uk", "1.62-uk", "United Kingdom"),
                     ("tos162-fr", "1.62-fr", "France")
                 })
        {
            if (candidates.Count == 0)
            {
                images.Add(BootImage.Unavailable(id, "TOS", "1.62", language, "—",
                    "no TOS 1.62 image is in the store — upload one with the page's image picker (or pass --tos-dir)"));
                continue;
            }

            BootImage? found = null;
            string firstRefusal = string.Empty;
            foreach ((string path, string name) in candidates)
            {
                if (!TosImage.TryLoad(path, _policyPath ?? TosImage.DefaultPolicy, out TosImage? image, out string refusal))
                {
                    // The accept-list's sentence names the file's path; the projection says its name
                    // instead — no answer carries a host path (ADR 0016).
                    string said = refusal.Replace(path, name, StringComparison.Ordinal);
                    firstRefusal = firstRefusal.Length == 0 ? said : firstRefusal;
                    continue;
                }

                if (!image!.Id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                found = BootImage.Verified(id, "TOS", "1.62", image.Language, name, image.Bytes);
                if (string.Equals(Path.GetFullPath(path), wanted, StringComparison.Ordinal))
                {
                    matched = id;
                }

                break;
            }

            images.Add(found ?? BootImage.Unavailable(id, "TOS", "1.62", language, "—",
                firstRefusal.Length > 0
                    ? $"no TOS 1.62 image verified for {language}: {firstRefusal}"
                    : $"no TOS 1.62 image for {language} verified against the accept-list"));
        }

        return (images, matched);
    }

    /// <summary>
    /// What the status bar calls the image (`#265`): the operating system's name, its version and its
    /// language, read from the packaging's own manifest beside the image when one names it
    /// (`roms/emutos-1.4-manifest.json`), and nothing it does not know when none does. The shell may read a
    /// file; the Emulator may not — this is the one place where that difference is worth a helper.
    /// </summary>
    public static (string Os, string Version, string Language) DescribeFile(string imagePath)
    {
        string file = Path.GetFileName(imagePath);
        string os = file.StartsWith("etos", StringComparison.OrdinalIgnoreCase) ? "EmuTOS" : "TOS";

        if (!TryFindManifest(imagePath, out _, out JsonDocument? manifest, out string? release, out _))
        {
            return (os, "—", "—");
        }

        using (manifest)
        {
            foreach (JsonProperty entry in manifest!.RootElement.GetProperty("images").EnumerateObject())
            {
                if (!entry.Value.TryGetProperty("file", out JsonElement named)
                    || !string.Equals(named.GetString(), file, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string language = entry.Value.TryGetProperty("language", out JsonElement spoken)
                    ? spoken.GetString() ?? "—"
                    : "—";
                return (os, release ?? "—", language);
            }
        }

        return (os, "—", "—");
    }

    /// <summary>
    /// The packaging's own manifest beside an image (`roms/emutos-1.4-manifest.json`): the directory it sits
    /// in, the document, the release it names and its own file name. False when no manifest describes this
    /// image's neighbourhood — the one search both callers use, so a shape is not invented twice.
    /// </summary>
    static bool TryFindManifest(
        string imagePath,
        out string? directory,
        out JsonDocument? manifest,
        out string? release,
        out string? name)
    {
        directory = null;
        manifest = null;
        release = null;
        name = null;

        string? at = Path.GetDirectoryName(Path.GetFullPath(imagePath));
        for (int up = 0; up < 2 && at is not null; up++, at = Path.GetDirectoryName(at))
        {
            string[] candidates;
            try
            {
                candidates = Directory.Exists(at) ? Directory.GetFiles(at, "*-manifest.json") : [];
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string candidate in candidates)
            {
                try
                {
                    JsonDocument parsed = JsonDocument.Parse(File.ReadAllBytes(candidate));
                    if (!parsed.RootElement.TryGetProperty("images", out JsonElement images)
                        || images.ValueKind != JsonValueKind.Object)
                    {
                        parsed.Dispose();
                        continue;
                    }

                    release = parsed.RootElement.TryGetProperty("release", out JsonElement version)
                        ? version.GetString()
                        : null;
                    directory = at;
                    manifest = parsed;
                    name = Path.GetFileName(candidate);
                    return true;
                }
                catch (Exception failure) when (failure is IOException or JsonException or UnauthorizedAccessException)
                {
                    // a manifest nobody can read describes nothing; the next candidate may
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Where a manifest's file actually is: the manifest names a bare file name and sits one level up from
    /// the images it describes (`roms/emutos-1.4-manifest.json` beside `roms/emutos-1.4/`), so the file is
    /// looked for in the manifest's own directory and then one level down. A miss answers the plain
    /// combination, which is what the refusal sentence then names.
    /// </summary>
    static string Locate(string directory, string file)
    {
        string direct = Path.Combine(directory, file);
        if (File.Exists(direct))
        {
            return direct;
        }

        try
        {
            foreach (string candidate in Directory.GetDirectories(directory).Order(StringComparer.Ordinal))
            {
                string nested = Path.Combine(candidate, file);
                if (File.Exists(nested))
                {
                    return nested;
                }
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // an unreadable directory answers the plain combination; the refusal explains the rest
        }

        return direct;
    }

    /// <summary>Reads an image the tree carries and checks it against the hash its manifest records.</summary>
    static bool ReadVerified(string path, string expected, string manifestName, out byte[]? rom, out string? why)
    {
        rom = null;
        why = null;

        try
        {
            rom = File.ReadAllBytes(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            why = $"{Path.GetFileName(path)} cannot be read: {failure.Message}";
            return false;
        }

        string digest = Convert.ToHexString(SHA256.HashData(rom)).ToLowerInvariant();
        if (!string.Equals(digest, expected, StringComparison.OrdinalIgnoreCase))
        {
            why = $"{Path.GetFileName(path)} is not the image {manifestName} names: it hashes {digest[..16]}…, the manifest records {expected[..Math.Min(16, expected.Length)]}…";
            rom = null;
            return false;
        }

        return true;
    }

}
