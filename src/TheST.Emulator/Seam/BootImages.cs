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
    readonly List<BootImage> _images;

    BootImageCatalogue(List<BootImage> images, string? current)
    {
        _images = images;
        Current = current is null ? null : images.Find(entry => entry.Id == current && entry.Available);
    }

    /// <summary>The entries, in the page's order: EmuTOS UK, EmuTOS FR, TOS 1.62 UK, TOS 1.62 FR.</summary>
    public ImmutableArray<BootImage> Images => [.. _images];

    /// <summary>The entry the next <c>power on</c> will boot, or <see langword="null"/> for a shell whose
    /// <c>--image</c> is none of the four.</summary>
    public BootImage? Current { get; private set; }

    /// <summary>
    /// The catalogue a shell builds from what it could read: <paramref name="current"/> is the id whose
    /// file is the <c>--image</c> it was started with, so the page opens showing the machine's own image
    /// rather than a list with nothing chosen.
    /// </summary>
    public static BootImageCatalogue Of(IEnumerable<BootImage> images, string? current = null)
    {
        return new BootImageCatalogue([.. images], current);
    }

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

        Current = image;
        return true;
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
    /// <para>The four images the page may start the machine on (#295): EmuTOS in the tree under its own
    /// manifest, TOS 1.62 in <c>--tos-dir</c> under the accept-list. The shell reads the files — it is the
    /// layer that may — and hands the catalogue verdicts, never a host path (ADR 0016).</para>
    ///
    /// <para><b>One rule: an entry that cannot be booted says why.</b> A missing EmuTOS file, a manifest
    /// that does not hash, a missing <c>--tos-dir</c>, a TOS dump the accept-list refuses: each is an entry
    /// with `available: false` and its own sentence, because the owner's question is "why can I not pick
    /// this", never "where did the option go".</para>
    /// </summary>
    public static BootImageCatalogue Describe(string imagePath, string? tosDirectory, string? policyPath = null)
    {
        var images = new List<BootImage>();
        string wanted = Path.GetFullPath(imagePath);
        string? current = null;

        // EmuTOS: the manifest names every file and its hash, so the list and the identity are one
        // document's (roms/README.md §2).
        if (TryFindManifest(imagePath, out string? directory, out JsonDocument? manifest, out string? release, out string? manifestName))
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
                            current = id;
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

        // TOS 1.62: the owner's own files. The accept-list decides which language a file is — a name is a
        // name — so the scan takes the first file per slot that verifies *for that slot's language*.
        foreach ((string id, string prefix, string language) in new[]
                 {
                     ("tos162-uk", "1.62-uk", "United Kingdom"),
                     ("tos162-fr", "1.62-fr", "France")
                 })
        {
            if (tosDirectory is null)
            {
                images.Add(BootImage.Unavailable(id, "TOS", "1.62", language, "—",
                    "no --tos-dir was given, so the owner's TOS 1.62 images are not on this start-up"));
                continue;
            }

            string at = Path.GetFullPath(tosDirectory);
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

            BootImage? found = null;
            string firstRefusal = string.Empty;
            foreach (string candidate in files)
            {
                if (!TosImage.TryLoad(candidate, policyPath ?? TosImage.DefaultPolicy, out TosImage? image, out string refusal))
                {
                    firstRefusal = firstRefusal.Length == 0 ? refusal : firstRefusal;
                    continue;
                }

                if (!image!.Id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                found = BootImage.Verified(id, "TOS", "1.62", image.Language, Path.GetFileName(candidate), image.Bytes);
                if (string.Equals(Path.GetFullPath(candidate), wanted, StringComparison.Ordinal))
                {
                    current = id;
                }

                break;
            }

            images.Add(found ?? BootImage.Unavailable(id, "TOS", "1.62", language, "—",
                files.Length == 0
                    ? $"no .rom, .img or .bin file in {at} — the accept-list is what would identify one"
                    : $"no file in {at} verified for {language}: {firstRefusal}"));
        }

        return BootImageCatalogue.Of(images, current);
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
