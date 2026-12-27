using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TheST.Emulator.Analysis.Session;

/// <summary>
/// One proposed name and the body fact that supports it (<c>design/analysis-toolchain.md</c> §4.3, §5.6).
/// <para>The address is the hex anchor (a function entry for a local or parameter, a data address or
/// struct instance for a placed declaration). The optional <c>location</c>, <c>scope</c> and
/// <c>offset</c> extend the row to the v2 declarations: a register or stack placement
/// (<c>d0</c>, <c>a6 + 8</c>), the function or struct it belongs to, and a field's byte offset.</para>
/// </summary>
public sealed record SessionName(string Address, string Name, string Kind, string Evidence,
                                 string Location = "", string Scope = "", string Offset = "");

/// <summary>One comment or label anchored at an address.</summary>
public sealed record SessionNote(string Address, string Text);

/// <summary>One finding of the analysis: a title and what the run saw.</summary>
public sealed record SessionFinding(string Title, string Detail);

/// <summary>
/// One image derived from the session's image: a file the image produced (an unpacked program, a
/// body image). Its <c>Id</c>/<c>Sha256</c> are its own content hash, so a project decompiled from
/// it resolves to this document (<c>design/analysis-toolchain.md</c> §5.6, #606).
/// </summary>
public sealed record SessionDerived(string Id, string Sha256, int Bytes);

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
    ImmutableArray<string> Phases,
    ImmutableArray<SessionDerived> Derived)
{
    public const string Schema = "the-st/analysis/1";

    public static SessionDocument Empty(string id, string sha256, string format) =>
        new(id, sha256, format, [], [], [], [], [], [], []);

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
        ["function", "label", "data", "variable", "struct", "constant", "trap",
         "parameter", "field", "array", "table", "enum"];

    static readonly System.Text.RegularExpressions.Regex LocationPattern = new(
        @"^(?:d[0-7][bwl]?|a[0-6][wl]?|sp|(?:a[0-6]|sp)\s*[+-]\s*(?:0x[0-9A-Fa-f]+|\d+)|field(?:\s*[+-]?\s*(?:0x[0-9A-Fa-f]+|\d+))?)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static readonly System.Text.RegularExpressions.Regex OffsetPattern = new(
        @"^(?:0x[0-9A-Fa-f]+|[0-9]+)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static string LocationKey(SessionName name) =>
        name.Location.Trim().ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);

    static string PlaceKey(SessionName name) =>
        name.Address.Trim().ToUpperInvariant() + "|" + LocationKey(name) + "|" + name.Scope.Trim();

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

        json.BeginArray("derived");
        foreach (SessionDerived derived in document.Derived)
        {
            json.BeginObject();
            json.Prop("id", derived.Id).Prop("sha256", derived.Sha256).Prop("bytes", derived.Bytes);
            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("names");
        foreach (SessionName name in document.Names)
        {
            json.BeginObject();
            json.Prop("address", name.Address).Prop("name", name.Name)
                .Prop("kind", name.Kind).Prop("evidence", name.Evidence);
            if (name.Location.Length > 0)
            {
                json.Prop("location", name.Location);
            }

            if (name.Scope.Length > 0)
            {
                json.Prop("scope", name.Scope);
            }

            if (name.Offset.Length > 0)
            {
                json.Prop("offset", name.Offset);
            }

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
                Text(item, "address"), Text(item, "name"), Text(item, "kind"), Text(item, "evidence"),
                Text(item, "location"), Text(item, "scope"), Text(item, "offset")));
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

        var derived = ImmutableArray.CreateBuilder<SessionDerived>();
        foreach (JsonElement item in Array(root, "derived"))
        {
            derived.Add(new SessionDerived(
                Text(item, "id"), Text(item, "sha256"),
                item.TryGetProperty("bytes", out JsonElement size) && size.ValueKind == JsonValueKind.Number ? size.GetInt32() : 0));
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
            phases.ToImmutable(),
            derived.ToImmutable());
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
        var byPlace = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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

            string location = name.Location.Trim();
            if (location.Length > 0 && !LocationPattern.IsMatch(location))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name,
                    $"location '{location}' is not a register (d0), a stack slot (a6 + 8) or a field (field +0x04)"));
                continue;
            }

            if (name.Kind == "field")
            {
                if (name.Scope.Trim().Length == 0)
                {
                    flagged.Add(new SessionFlag(name.Address, name.Name, "a field name needs its struct in scope"));
                    continue;
                }

                string offset = name.Offset.Trim();
                if (offset.Length == 0 || !OffsetPattern.IsMatch(offset))
                {
                    flagged.Add(new SessionFlag(name.Address, name.Name, $"field '{name.Name}' needs a hex byte offset (offset 0x04)"));
                    continue;
                }
            }
            else if (name.Offset.Trim().Length > 0 && !OffsetPattern.IsMatch(name.Offset.Trim()))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, $"offset '{name.Offset}' is not a hex or decimal number"));
                continue;
            }

            string key = address + ":" + name.Name + ":" + LocationKey(name) + ":" + name.Scope.Trim();
            if (!seen.Add(key))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name, "the same address and name twice"));
                continue;
            }

            string place = PlaceKey(name);
            if (byPlace.TryGetValue(place, out string? previous) && !string.Equals(previous, name.Name, StringComparison.Ordinal))
            {
                flagged.Add(new SessionFlag(name.Address, name.Name,
                    location.Length > 0
                        ? $"location '{location}' already named '{previous}'"
                        : $"address already named '{previous}'"));
                continue;
            }

            byPlace[place] = name.Name;
        }

        // the derived images: each is a content hash — a 16-hex id, a 64-hex sha256, a byte count —
        // and one image id is listed once (the document that a derived project's names land in, #606).
        var derivedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SessionDerived item in document.Derived)
        {
            string id = item.Id.Trim();
            string sha256 = item.Sha256.Trim();
            if (!IsHexText(id, 16) || !IsHexText(sha256, 64))
            {
                flagged.Add(new SessionFlag("derived", id,
                    "a derived image needs its 16-hex id and its 64-hex sha256"));
                continue;
            }

            if (item.Bytes < 1)
            {
                flagged.Add(new SessionFlag("derived", id, "a derived image lists its byte count"));
                continue;
            }

            if (!derivedIds.Add(id))
            {
                flagged.Add(new SessionFlag("derived", id, "the derived image is listed twice"));
            }
        }

        return new SessionLint(flagged.ToImmutable());
    }

    static bool IsHexText(string text, int length) =>
        text.Length == length && text.All(Uri.IsHexDigit);

    /// <summary>
    /// The document a project's names land in (#606): the one document in the store that owns the
    /// bytes — the document of the image itself (<c>image.id</c>/<c>image.sha256</c>) or the document
    /// whose <c>derived</c> rows carry them. Ordered by document id; empty when the store holds no
    /// claim (the caller falls back to a document keyed by the bytes).
    /// </summary>
    public static ImmutableArray<string> Claimants(string storeDirectory, string id, string sha256)
    {
        string analyses = Path.Combine(storeDirectory, "analyses");
        if (!Directory.Exists(analyses))
        {
            return [];
        }

        var claimants = ImmutableArray.CreateBuilder<string>();
        foreach (string file in Directory.GetFiles(analyses, "*.json").OrderBy(path => path, StringComparer.Ordinal))
        {
            SessionDocument document;
            try
            {
                document = Parse(File.ReadAllText(file));
            }
            catch (Exception error) when (error is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                continue;
            }

            bool owns = string.Equals(document.Id, id, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(document.Sha256, sha256, StringComparison.OrdinalIgnoreCase) ||
                        document.Derived.Any(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase) ||
                                                     string.Equals(item.Sha256, sha256, StringComparison.OrdinalIgnoreCase));
            if (owns)
            {
                claimants.Add(document.Id);
            }
        }

        return claimants.ToImmutable();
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
        var existingByName = new HashSet<string>(
            names.Select(name => PlaceKey(name) + ":" + name.Name), StringComparer.OrdinalIgnoreCase);
        var existingByPlace = new Dictionary<string, SessionName>(StringComparer.OrdinalIgnoreCase);
        foreach (SessionName name in names)
        {
            existingByPlace.TryAdd(PlaceKey(name), name);
        }

        foreach (SessionName proposal in other.Names)
        {
            if (existingByName.Contains(PlaceKey(proposal) + ":" + proposal.Name))
            {
                kept.Add(proposal);
                continue;
            }

            if (existingByPlace.TryGetValue(PlaceKey(proposal), out SessionName? existing) &&
                !string.Equals(existing.Name, proposal.Name, StringComparison.Ordinal))
            {
                conflicts.Add((existing, proposal));
                continue;
            }

            names.Add(proposal);
            existingByName.Add(PlaceKey(proposal) + ":" + proposal.Name);
            existingByPlace.TryAdd(PlaceKey(proposal), proposal);
            added.Add(proposal);
        }

        var merged = into with
        {
            Names = [.. names],
            Comments = Union(into.Comments, other.Comments),
            Labels = Union(into.Labels, other.Labels),
            Findings = Union(into.Findings, other.Findings),
            Notes = Union(into.Notes, other.Notes),
            Phases = Union(into.Phases, other.Phases),
            Derived = Union(into.Derived, other.Derived)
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
