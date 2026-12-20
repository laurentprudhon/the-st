using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TheST.Emulator.Analysis.Session;

/// <summary>One proposed name and the body fact that supports it (<c>design/analysis-toolchain.md</c> §4.3, §5.6).</summary>
public sealed record SessionName(string Address, string Name, string Kind, string Evidence);

/// <summary>One comment or label anchored at an address.</summary>
public sealed record SessionNote(string Address, string Text);

/// <summary>One finding of the analysis: a title and what the run saw.</summary>
public sealed record SessionFinding(string Title, string Detail);

/// <summary>The session store's document for one image (<c>the-st/analysis/1</c>, design §4.3).</summary>
public sealed record SessionDocument(
    string Id,
    string Sha256,
    string Format,
    ImmutableArray<SessionName> Names,
    ImmutableArray<SessionNote> Comments,
    ImmutableArray<SessionNote> Labels,
    ImmutableArray<SessionFinding> Findings,
    ImmutableArray<string> Notes,
    ImmutableArray<string> Phases)
{
    public const string Schema = "the-st/analysis/1";

    public static SessionDocument Empty(string id, string sha256, string format) =>
        new(id, sha256, format, [], [], [], [], [], []);

    public int NameCount => Names.Length;
}

/// <summary>One name the lint flagged, with the reason (<see cref="SessionLint"/>).</summary>
public sealed record SessionFlag(string Address, string Name, string Reason);

/// <summary>The lint's verdict over a session document: accepted names, flagged names, clean or not.</summary>
public sealed record SessionLint(ImmutableArray<SessionFlag> Flagged)
{
    public bool Clean => Flagged.IsEmpty;
}

/// <summary>The merge's verdict: how many names came in, how many were already there, and the conflicts.</summary>
public sealed record SessionMerge(
    ImmutableArray<SessionName> Added,
    ImmutableArray<SessionName> Kept,
    ImmutableArray<(SessionName Existing, SessionName Proposed)> Conflicts);

/// <summary>
/// The session store: one deterministic JSON file per image under
/// <c>&lt;store&gt;/analyses/&lt;id&gt;.json</c>, keyed by the image's content id (<c>sha256[0..16]</c>,
/// the spool's own handle — <c>design/analysis-toolchain.md</c> §4.3, Q5 = a).
///
/// <para><b>One teachable rule: a name is proposed only with the body fact that supports it</b>
/// (design §5.6). The store carries the evidence beside every name, and the lint flags one without
/// it — a name without an evidence note is never silently accepted.</para>
/// </summary>
public static class SessionStore
{
    /// <summary>The closed set of name kinds the lint accepts.</summary>
    public static readonly ImmutableArray<string> Kinds =
        ["function", "label", "data", "variable", "struct", "constant", "trap"];

    /// <summary>The image's content id: the first sixteen hex digits of its sha256 — the spool's handle.</summary>
    public static string IdOf(ReadOnlySpan<byte> bytes)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return Convert.ToHexString(hash[..8]).ToLowerInvariant();
    }

    /// <summary>The full sha256, lower-case hex.</summary>
    public static string Sha256Of(ReadOnlySpan<byte> bytes)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Where the store keeps an image's document: <c>&lt;store&gt;/analyses/&lt;id&gt;.json</c>.</summary>
    public static string PathOf(string storeDirectory, string id) =>
        Path.Combine(storeDirectory, "analyses", id + ".json");

    /// <summary>Read the image's document, or answer an empty one with <paramref name="present"/> false.</summary>
    public static SessionDocument Load(string storeDirectory, string id, string sha256, string format, out bool present)
    {
        string path = PathOf(storeDirectory, id);
        if (!File.Exists(path))
        {
            present = false;
            return SessionDocument.Empty(id, sha256, format);
        }

        present = true;
        return Parse(File.ReadAllText(path));
    }

    /// <summary>Write the image's document (creating <c>analyses/</c> if needed), deterministic byte for byte.</summary>
    public static void Save(string storeDirectory, SessionDocument document)
    {
        string path = PathOf(storeDirectory, document.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson(document) + "\n", new UTF8Encoding(false));
    }

    /// <summary>The document as one deterministic JSON object (explicit key order, hex addresses).</summary>
    public static string ToJson(SessionDocument document)
    {
        var json = new JsonOut();
        json.BeginObject();
        json.Prop("schema", SessionDocument.Schema);
        json.BeginObject("image");
        json.Prop("id", document.Id).Prop("sha256", document.Sha256).Prop("format", document.Format);
        json.EndObject();

        json.BeginArray("names");
        foreach (SessionName name in document.Names)
        {
            json.BeginObject();
            json.Prop("address", name.Address).Prop("name", name.Name)
                .Prop("kind", name.Kind).Prop("evidence", name.Evidence);
            json.EndObject();
        }

        json.EndArray();

        WriteNotes(json, "comments", document.Comments);
        WriteNotes(json, "labels", document.Labels);

        json.BeginArray("findings");
        foreach (SessionFinding finding in document.Findings)
        {
            json.BeginObject();
            json.Prop("title", finding.Title).Prop("detail", finding.Detail);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("notes");
        foreach (string note in document.Notes)
        {
            json.Value(note);
        }

        json.EndArray();

        json.BeginArray("phases");
        foreach (string phase in document.Phases)
        {
            json.Value(phase);
        }

        json.EndArray();
        json.EndObject();
        return json.ToString();
    }

    static void WriteNotes(JsonOut json, string name, ImmutableArray<SessionNote> notes)
    {
        json.BeginArray(name);
        foreach (SessionNote note in notes)
        {
            json.BeginObject();
            json.Prop("address", note.Address).Prop("text", note.Text);
            json.EndObject();
        }

        json.EndArray();
    }

    /// <summary>Parse a <c>the-st/analysis/1</c> document; a wrong schema or shape is a named error.</summary>
    public static SessionDocument Parse(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schema", out JsonElement schema) ||
            schema.GetString() != SessionDocument.Schema)
        {
            throw new FormatException($"a session document carries schema '{SessionDocument.Schema}'");
        }

        JsonElement image = root.GetProperty("image");
        var names = ImmutableArray.CreateBuilder<SessionName>();
        foreach (JsonElement item in Array(root, "names"))
        {
            names.Add(new SessionName(
                Text(item, "address"), Text(item, "name"), Text(item, "kind"), Text(item, "evidence")));
        }

        var comments = ImmutableArray.CreateBuilder<SessionNote>();
        foreach (JsonElement item in Array(root, "comments"))
        {
            comments.Add(new SessionNote(Text(item, "address"), Text(item, "text")));
        }

        var labels = ImmutableArray.CreateBuilder<SessionNote>();
        foreach (JsonElement item in Array(root, "labels"))
        {
            labels.Add(new SessionNote(Text(item, "address"), Text(item, "text")));
        }

        var findings = ImmutableArray.CreateBuilder<SessionFinding>();
        foreach (JsonElement item in Array(root, "findings"))
        {
            findings.Add(new SessionFinding(Text(item, "title"), Text(item, "detail")));
        }

        var notes = ImmutableArray.CreateBuilder<string>();
        foreach (JsonElement item in Array(root, "notes"))
        {
            notes.Add(item.GetString() ?? string.Empty);
        }

        var phases = ImmutableArray.CreateBuilder<string>();
        foreach (JsonElement item in Array(root, "phases"))
        {
            phases.Add(item.GetString() ?? string.Empty);
        }

        return new SessionDocument(
            Text(image, "id"),
            Text(image, "sha256"),
            Text(image, "format"),
            names.ToImmutable(),
            comments.ToImmutable(),
            labels.ToImmutable(),
            findings.ToImmutable(),
            notes.ToImmutable(),
            phases.ToImmutable());
    }

    static JsonElement.ArrayEnumerator Array(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : default;

    static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// <para>The evidence rule (§5.6): every name needs a body fact beside it. Flags a name with no
    /// evidence, a kind outside the closed set, an address that is not hexadecimal, an empty name, a
    /// duplicate address with a different name, or the same address/name twice.</para>
    /// </summary>
    public static SessionLint Lint(SessionDocument document)
    {
        var flagged = ImmutableArray.CreateBuilder<SessionFlag>();
        var byAddress = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SessionName name in document.Names)
        {
            string address = name.Address.Trim();
            if (!IsHexAddress(address))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, "address is not hexadecimal"));
                continue;
            }

            if (name.Name.Trim().Length == 0)
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, "empty name"));
                continue;
            }

            if (!Kinds.Contains(name.Kind))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, $"kind '{name.Kind}' is not one of {string.Join(", ", Kinds)}"));
                continue;
            }

            string evidence = name.Evidence.Trim();
            if (evidence.Length == 0 || evidence.Equals("-", StringComparison.Ordinal))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, "no evidence: a name is proposed only with the body fact that supports it"));
                continue;
            }

            string key = address + ":" + name.Name;
            if (!seen.Add(key))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, "the same address and name twice"));
                continue;
            }

            string normalised = address.ToUpperInvariant();
            if (byAddress.TryGetValue(normalised, out string? previous) && !string.Equals(previous, name.Name, StringComparison.Ordinal))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, $"address already named '{previous}'"));
                continue;
            }

            byAddress[normalised] = name.Name;
        }

        return new SessionLint(flagged.ToImmutable());
    }

    static bool IsHexAddress(string text)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        return digits.Length > 0 && digits.Length <= 8 &&
               uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>
    /// Merge <paramref name="other"/> into <paramref name="into"/>: names union by address/name,
    /// exact duplicates dropped, an address named differently kept as the existing name and reported
    /// as a conflict; comments, labels, findings, notes and phases union by exact value.
    /// </summary>
    public static SessionDocument Merge(SessionDocument into, SessionDocument other, out SessionMerge report)
    {
        var added = ImmutableArray.CreateBuilder<SessionName>();
        var kept = ImmutableArray.CreateBuilder<SessionName>();
        var conflicts = ImmutableArray.CreateBuilder<(SessionName, SessionName)>();

        var names = into.Names.ToList();
        var existingByName = new HashSet<string>(names.Select(name => name.Address + ":" + name.Name), StringComparer.OrdinalIgnoreCase);
        var existingByAddress = new Dictionary<string, SessionName>(StringComparer.OrdinalIgnoreCase);
        foreach (SessionName name in names)
        {
            existingByAddress.TryAdd(name.Address.Trim(), name);
        }

        foreach (SessionName proposal in other.Names)
        {
            if (existingByName.Contains(proposal.Address + ":" + proposal.Name))
            {
                kept.Add(proposal);
                continue;
            }

            if (existingByAddress.TryGetValue(proposal.Address.Trim(), out SessionName? existing) &&
                !string.Equals(existing.Name, proposal.Name, StringComparison.Ordinal))
            {
                conflicts.Add((existing, proposal));
                continue;
            }

            names.Add(proposal);
            existingByName.Add(proposal.Address + ":" + proposal.Name);
            existingByAddress.TryAdd(proposal.Address.Trim(), proposal);
            added.Add(proposal);
        }

        var merged = into with
        {
            Names = [.. names],
            Comments = Union(into.Comments, other.Comments),
            Labels = Union(into.Labels, other.Labels),
            Findings = Union(into.Findings, other.Findings),
            Notes = Union(into.Notes, other.Notes),
            Phases = Union(into.Phases, other.Phases)
        };
        report = new SessionMerge(added.ToImmutable(), kept.ToImmutable(), conflicts.ToImmutable());
        return merged;
    }

    static ImmutableArray<T> Union<T>(ImmutableArray<T> first, ImmutableArray<T> second)
    {
        var result = first.ToList();
        foreach (T item in second)
        {
            if (!result.Contains(item))
            {
                result.Add(item);
            }
        }

        return [.. result];
    }
}
