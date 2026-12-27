using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace TheST.Emulator.Media;

/// <summary>
/// A **user-supplied** Atari TOS 1.62 image, identified by the accept-list and refused otherwise
/// (ADR 0010 §4). No TOS byte is in the tree: the policy is <c>roms/tos-hashes.json</c>, the image is
/// the owner's file, and the hash is the contract — an image whose SHA-256 is not on the list is
/// refused rather than booted, because an unidentified patch is a machine nobody can vouch for.
///
/// It lives here, in the Emulator, so the gate (`boot --tos`) and the shell's image selector share one
/// verifier rather than two (#294, #295): the shell may read a file, the Emulator may not read one it was
/// not handed — but the *policy* has one implementation.
///
/// The three refusals of ADR 0010 §4.2 are the code below, in the ADR's order: an unknown hash, the
/// NTSC image (header country code 0 at <c>$1D</c>), and the 262 145-byte French dump whose trailing
/// <c>0xFF</c> must be stripped before it hashes. The structural pre-filter (size, <c>60 2E 01 62</c>)
/// stays a cheap pre-check: it decides what to *say*, never what to boot.
/// </summary>
// A **class, not a record**: a record's compiler-generated `PrintMembers` puts every property name
// into the assembly as a UTF-16 literal, and ADR 0008 §6's row grades exactly that — `validate.sh`
// reads the Release assemblies for `Digest` and refuses the build that carries one. The property
// named `Digest` was enough to red it (`", Digest = "` in the harness's Release DLL).
public sealed class TosImage
{
    TosImage(byte[] rom, string id, string language, string provenance, string? warn, string digest, string policy, string? trimNote)
    {
        Bytes = rom;
        Id = id;
        Language = language;
        Provenance = provenance;
        Warn = warn;
        Sha256 = digest;
        Policy = policy;
        TrimNote = trimNote;
    }

    /// <summary>The image's bytes, already trimmed when the trim rule applied.</summary>
    public byte[] Bytes { get; }

    /// <summary>The accept-list's own name for it (`1.62-uk-a`, `1.62-fr-trimmed`).</summary>
    public string Id { get; }

    public string Language { get; }

    public string Provenance { get; }

    /// <summary>The list's warning for a reconstruction, or null for a retail dump.</summary>
    public string? Warn { get; }

    public string Sha256 { get; }

    public string Policy { get; }

    public string? TrimNote { get; }

    public const string DefaultPolicy = "roms/tos-hashes.json";
    public const string DefaultAnchors = "roms/tos-1.62-anchors.json";

    /// <summary>The trimmed image's size — every TOS 1.62 STE image is 256 KB.</summary>
    const int Size = 262144;

    /// <summary>The largest legal TOS 1.62 file: the 256 KiB image plus the one trailing 0xFF rule 3 strips.</summary>
    public const int MaxBytes = Size + 1;

    /// <summary>
    /// Whether a first chunk is long enough to carry the image's signature — the header's own
    /// <c>60 2E 01 62</c> (a <c>bra.s</c> past the version word). The signature decides what a file
    /// *is* (a TOS image in the store, #334); the accept-list still decides whether it may boot.
    /// </summary>
    public static bool SniffHead(ReadOnlySpan<byte> head) =>
        head.Length >= 4 && head[0] == 0x60 && head[1] == 0x2E && head[2] == 0x01 && head[3] == 0x62;

    /// <summary>
    /// Whether these bytes are a TOS 1.62 image by signature: the header's four bytes and a size of
    /// 262 144, or 262 145 ending in the 0xFF the trim rule strips. The structural pre-filter of
    /// <see cref="TryLoad"/> — not a verdict, which is the accept-list's.
    /// </summary>
    public static bool Sniff(ReadOnlySpan<byte> bytes) =>
        SniffHead(bytes) && (bytes.Length == Size || (bytes.Length == Size + 1 && bytes[^1] == 0xFF));

    /// <summary>
    /// Reads <paramref name="path"/>, applies the trim rule, and looks the hash up. A refusal is a
    /// sentence for the console (the owner's own screen shows the same three), never an exception:
    /// the caller prints it and exits 1.
    /// </summary>
    public static bool TryLoad(string path, string policyPath, out TosImage? image, out string refusal)
    {
        image = null;
        refusal = string.Empty;

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            refusal = $"{path} cannot be read: {error.Message}";
            return false;
        }

        // The accept-list is a file the *shell* points at; a run from another directory has none, and that
        // is a sentence, not an exception (#295).
        if (!File.Exists(policyPath))
        {
            refusal = $"{policyPath} does not exist — the accept-list is the identity of a TOS 1.62 image (ADR 0010 §4)";
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(policyPath));
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            refusal = $"{policyPath} cannot be read: {error.Message}";
            return false;
        }

        using JsonDocument policy = document;
        JsonElement root = policy.RootElement;
        int countryByte = root.TryGetProperty("country_code_byte", out JsonElement at) ? at.GetInt32() : 0x1D;
        string headerPrefix = root.TryGetProperty("structural_prefilter", out JsonElement prefilter)
            && prefilter.TryGetProperty("header_prefix", out JsonElement prefix) ? prefix.GetString() ?? "602e0162" : "602e0162";

        // Rule 3's shape first: the size is what says whether the trim rule applies at all.
        string? trimNote = null;
        if (bytes.Length == Size + 1)
        {
            if (bytes[^1] != 0xFF)
            {
                refusal = $"{path} is {bytes.Length:N0} bytes and does not end in the 0xFF the trim rule strips "
                    + "(ADR 0010 §4.2 rule 3) — it is not the 262 145-byte dump that rule describes";
                return false;
            }

            bytes = bytes[..Size];
            trimNote = "one trailing 0xFF stripped (ADR 0010 §4.2 rule 3)";
        }
        else if (bytes.Length != Size)
        {
            refusal = $"{path} is {bytes.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes; every TOS 1.62 image is "
                + $"{Size.ToString("N0", CultureInfo.InvariantCulture)} (or {Size + 1:N0} with one trailing 0xFF)";
            return false;
        }

        string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        // The structural pre-filter decides the message for a file that is not a TOS 1.62 image at
        // all; the hash decides everything else.
        string head = Convert.ToHexString(bytes.AsSpan(0, 4)).ToLowerInvariant();
        if (head != headerPrefix)
        {
            refusal = $"{path} does not start {headerPrefix.ToUpperInvariant()} (the TOS 1.62 header's bra.s/version word); "
                + $"it starts {head.ToUpperInvariant()}, so no accept-list entry can describe it (sha256 {digest})";
            return false;
        }

        int country = bytes[countryByte];
        if (country == 0)
        {
            string known = NameOf(root, digest, "refused");
            refusal = $"{path} is NTSC — header country code 0 at ${countryByte:x2}"
                + (known.Length > 0 ? $" ({known} in {policyPath})" : string.Empty)
                + "; this machine is PAL, so it is refused rather than booted (ADR 0010 §4.2 rule 2)";
            return false;
        }

        if (!root.TryGetProperty("accepted", out JsonElement accepted) || accepted.ValueKind != JsonValueKind.Object)
        {
            refusal = $"{policyPath} carries no 'accepted' object — the accept-list is not readable";
            return false;
        }

        foreach (JsonProperty entry in accepted.EnumerateObject())
        {
            if (!entry.Value.TryGetProperty("sha256", out JsonElement recorded)
                || !string.Equals(recorded.GetString(), digest, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? warn = entry.Value.TryGetProperty("warn", out JsonElement warning) ? warning.GetString() : null;
            image = new TosImage(
                bytes,
                entry.Name,
                entry.Value.TryGetProperty("language", out JsonElement language) ? language.GetString() ?? entry.Name : entry.Name,
                entry.Value.TryGetProperty("provenance", out JsonElement provenance) ? provenance.GetString() ?? "unknown" : "unknown",
                warn,
                digest,
                policyPath,
                trimNote);
            return true;
        }

        string refused = NameOf(root, digest, "refused");
        refusal = $"{path} is not on the accept-list: sha256 {digest}"
            + (refused.Length > 0 ? $" ({refused} is the entry {policyPath} refuses)" : string.Empty)
            + $" — {accepted.EnumerateObject().Count()} PAL entries are accepted and this is none of them"
            + " (ADR 0010 §4.2 rule 1: an unknown hash is refused, never booted)";
        return false;
    }

    /// <summary>
    /// The per-image addresses the boot's readings need, derived from <c>th-otto/tos1x</c>'s own linker
    /// map at the pinned commit. TOS ships no <c>.sym</c> and the project never vendors one (ADR 0010
    /// §4.3): these are four addresses and the map they came from, which is a fact about the image the
    /// way its SHA-256 is.
    ///
    /// `desktop_text` is <c>_deskmain</c> — the desktop application's own main loop, the analogue of
    /// EmuTOS's `_deskstart`; `desktop_paint` is <c>_evnt_multi</c>, the call the desktop's event loop
    /// waits in, which is EmuTOS's paint symbol too.
    /// </summary>
    public static bool TryReadAnchors(TosImage image, string anchorsPath, out Dictionary<string, uint> symbols, out string refusal)
    {
        symbols = new Dictionary<string, uint>(StringComparer.Ordinal);
        refusal = string.Empty;

        if (!File.Exists(anchorsPath))
        {
            refusal = $"{anchorsPath} does not exist — the boot's readings need an entry for {image.Id}";
            return false;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(anchorsPath));
        if (!document.RootElement.TryGetProperty("images", out JsonElement images)
            || !images.TryGetProperty(image.Sha256, out JsonElement entry))
        {
            refusal = $"{anchorsPath} carries no entry for sha256 {image.Sha256} ({image.Id}) — "
                + "an image without anchors boots but cannot be read";
            return false;
        }

        foreach (JsonProperty field in entry.EnumerateObject())
        {
            if (field.Value.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            string text = field.Value.GetString() ?? string.Empty;
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && uint.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                symbols[field.Name] = value;
            }
        }

        // The two names the boot's own code asks for, in its own spelling, so nothing downstream
        // needs to know an image is TOS rather than EmuTOS.
        foreach ((string anchor, string symbol) in new[]
                 {
                     ("desktop_text", "_deskstart"),
                     ("desktop_paint", "_evnt_multi"),
                     ("ikbd_ring", "_ikbdiorec"),
                     ("gl_apid", "_gl_apid"),
                     ("nvbls", "_nvbls"),
                     ("desk_tree", "_thedesk"),
                 })
        {
            if (symbols.TryGetValue(anchor, out uint address))
            {
                symbols[symbol] = address;
            }
        }

        foreach (string required in new[] { "_deskstart", "_evnt_multi", "_ikbdiorec" })
        {
            if (!symbols.ContainsKey(required))
            {
                refusal = $"{anchorsPath}'s entry for {image.Id} carries no {required} anchor";
                return false;
            }
        }

        return true;
    }

    static string NameOf(JsonElement root, string digest, string section)
    {
        if (!root.TryGetProperty(section, out JsonElement body) || body.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        foreach (JsonProperty entry in body.EnumerateObject())
        {
            if (entry.Value.TryGetProperty("sha256", out JsonElement recorded)
                && string.Equals(recorded.GetString(), digest, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Name;
            }
        }

        return string.Empty;
    }
}
