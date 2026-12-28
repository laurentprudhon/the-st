using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TheST.Emulator.Media;

/// <summary>
/// <para>One row of the spool's listing (`design/host-layer.md` §9, #234): an entry's <b>handle</b>
/// (<see cref="Id"/>, the content hash's first sixteen hex digits), its display name, its size and
/// format, or — for a file the loader cannot read — the loader's own sentence.</para>
///
/// <para><b>One teachable rule: the handle is the content, and the name is only a name.</b> An upload is
/// named by its bytes (<c>sha256[0..16]</c> plus the format's extension), because a hash is idempotent
/// (the same file twice is one entry), cannot traverse (<c>../../etc/passwd</c> is not a name, it is a
/// hash's absence) and answers "is this the image I uploaded" without trusting the client. The picked
/// name rides in <see cref="SpoolStore"/>'s <c>spool.json</c> and is display, nothing else.</para>
///
/// <para><see cref="Path"/> is the one host fact here, and it never reaches the page: the projections
/// and the verbs carry <see cref="Id"/> (ADR 0016's hidden-global-path leak, closed by construction).</para>
/// </summary>
public sealed record SpoolEntry(
    string Id,
    string Name,
    long Bytes,
    string? Format,
    string Path,
    string? Error)
{
    /// <summary>Whether the loader read this file as one of its five containers.</summary>
    public bool Readable => Format is not null && Error is null;

    /// <summary>
    /// Whether these bytes are a TOS 1.62 image (#334) — the operating-system selector's, never a disk
    /// to mount: the store holds both kinds and the two menus read one format each.
    /// </summary>
    public bool IsTos => string.Equals(Format, SpoolStore.TosFormat, StringComparison.Ordinal);

    /// <summary>The name a verb takes: the hash with the format's own extension, never the upload's.</summary>
    public string Handle => Format is null ? Id : $"{Id}.{Format}";
}

/// <summary>
/// <para>The store's own directory — the spool (`design/host-layer.md` §9): every uploaded image's bytes
/// live here, named by their content hash, and the write-back lands beside the spooled copy.</para>
///
/// <para><b>One teachable rule: an upload is bounded, atomic and named by its content.</b> The bytes
/// accumulate in <c>upload-&lt;id&gt;.part</c>, the last chunk identifies them, and the file is renamed
/// to <c>&lt;hash&gt;.&lt;ext&gt;</c> — so an interrupted console never leaves the store half-listing an
/// image, and the same file uploaded twice is one entry. <b>The bound is the format's own</b>: the
/// first chunk's bytes name the container and each container's largest legal file answers the door
/// (<see cref="DiskImageLoader.MaxBytesFor"/>, #267), because one number for all five refused a real
/// 1.85 MB Pasti image.</para>
///
/// <para><b>The format is the bytes'</b> (<see cref="DiskImageLoader.Identify"/>): an <c>.msa</c>
/// renamed <c>.st</c> is spooled as an <c>.msa</c>, and a file whose bytes identify as nothing is a
/// listed row carrying the loader's reason — never a silent skip.</para>
///
/// <para>It lives in <c>TheST.Emulator</c> because it needs a path and a directory (ADR 0016 §3), and
/// it is handed to the machine as <see cref="IMediaStore"/>: the Machine never learns that a file
/// exists. The directory is chosen by the shell (<c>--store</c>) and is <b>never under <c>ui/</c></b>,
/// which the static middleware serves whole.</para>
/// </summary>
public sealed class SpoolStore
{
    /// <summary>48 KiB of bytes a chunk — 64 KiB of base64, one text frame.</summary>
    public const int ChunkBytes = 48 * 1024;

    /// <summary>
    /// The largest raw sector image — <see cref="DiskImageLoader.MaxSectorImageBytes"/>, the geometry
    /// table's own maximum. <b>A container's bound is its own</b> (<see cref="DiskImageLoader.MaxBytesFor"/>,
    /// #267): this number answers for a <c>.st</c>, which is its length and nothing else.
    /// </summary>
    public static readonly int MaxImageBytes = DiskImageLoader.MaxSectorImageBytes;

    /// <summary>The sidecar's own name: the display names, and nothing about a medium.</summary>
    const string NamesFile = "spool.json";

    /// <summary>
    /// The format word of a TOS 1.62 image in the store (#334) — the sixth thing a file's bytes can
    /// name, after the loader's five containers. Its bytes are the signature's (<see cref="TosImage.Sniff"/>),
    /// its handle is <c>&lt;hash&gt;.tos</c>, and it is the operating-system selector's entry, never a disk.
    /// </summary>
    public const string TosFormat = "tos";

    readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    readonly Dictionary<int, Upload> _uploads = new();
    readonly HashSet<int> _completed = [];
    readonly Dictionary<string, Known> _known = new(StringComparer.Ordinal);

    /// <summary>A file as the listing last read it, kept while its length and its write time stand still.</summary>
    readonly record struct Known(long Length, DateTime Modified, SpoolEntry Entry);

    public SpoolStore(string directory)
    {
        Directory = System.IO.Path.GetFullPath(directory);
        System.IO.Directory.CreateDirectory(Directory);
        ReadNames();
        DeletePartials();
        Refresh();
    }

    /// <summary>The spool's absolute path — the shell's, and never a page's.</summary>
    public string Directory { get; }

    /// <summary>The listing, as of the last <see cref="Refresh"/>.</summary>
    public ImmutableArray<SpoolEntry> Entries { get; private set; } = [];

    /// <summary>
    /// Re-reads the directory: every file but the names' own is identified from its bytes, and the
    /// entries are ordered by display name so two listings of one spool answer the same array. A file
    /// whose bytes identify as nothing is a row with the loader's sentence in <see cref="SpoolEntry.Error"/>.
    /// </summary>
    public void Refresh()
    {
        var entries = ImmutableArray.CreateBuilder<SpoolEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        string[] files;
        try
        {
            files = System.IO.Directory.GetFiles(Directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Entries = [];
            return;
        }

        Array.Sort(files, StringComparer.Ordinal);
        foreach (string listed in files)
        {
            // The path this file is listed at — `Adopt` may move it to the name its bytes' hash gives it
            // (#304), and everything below names the file where it now is.
            string path = listed;
            string name = System.IO.Path.GetFileName(path);
            if (name.Equals(NamesFile, StringComparison.Ordinal) || name.EndsWith(".part", StringComparison.Ordinal))
            {
                continue;
            }

            FileInfo info;
            try
            {
                info = new FileInfo(path);
                if (!info.Exists)
                {
                    _known.Remove(path);
                    continue;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                entries.Add(new SpoolEntry(name, name, 0, null, path, $"the file cannot be read: {exception.Message}"));
                continue;
            }

            // A file is re-read when its length or its write time moves; the projection is asked twice a
            // second, and hashing an unchanged 720 KiB image each time is work with no answer in it.
            if (_known.TryGetValue(path, out Known known)
                && known.Length == info.Length && known.Modified == info.LastWriteTimeUtc)
            {
                SpoolEntry held = known.Entry;
                if (held.Readable ? seen.Add(held.Id) : true)
                {
                    entries.Add(held.Readable ? held with { Name = DisplayName(held.Id, name) } : held);
                }

                continue;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _known.Remove(path);
                entries.Add(new SpoolEntry(name, name, info.Length, null, path, $"the file cannot be read: {exception.Message}"));
                continue;
            }

            SpoolEntry entry;
            string format;
            try
            {
                format = Classify(bytes, path);
                string id = Hash(bytes);

                // **A file whose name is a hash of other bytes is renamed to the hash it holds** (#304):
                // the store's invariant is that a file's name is the hash of its bytes, and a file that
                // drifted — a flush from a build whose `Refile` was not armed, a copy made while a
                // write-back was in flight — leaves the picked name filed under an id nothing answers to.
                // The symptom is the page's own: an option labelled `<hash>.stx`. Repairing it here is
                // what a listing of a content-addressed store owes: one rule, applied at the one place
                // that re-hashes a file, and idempotent — a repaired file never drifts again.
                string file = path;
                if (Adopt(path, id, format) is { } moved)
                {
                    file = moved;
                    info = new FileInfo(file);
                }

                entry = new SpoolEntry(id, DisplayName(id, System.IO.Path.GetFileName(file)), bytes.Length, format, file, null);
                if (!seen.Add(id))
                {
                    // the same bytes under a second name are one entry, and the cache still knows it
                    _known[file] = new Known(info.Length, info.LastWriteTimeUtc, entry);
                    continue;
                }

                path = file;
            }
            catch (ImageLoadException failure)
            {
                entry = new SpoolEntry(name, DisplayName(name, name), bytes.Length, null, path, failure.Message);
            }

            _known[path] = new Known(info.Length, info.LastWriteTimeUtc, entry);
            entries.Add(entry);
        }

        Entries = [.. entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                             .ThenBy(entry => entry.Id, StringComparer.Ordinal)];
    }

    /// <summary>The entry a handle names — <c>&lt;hash&gt;.&lt;ext&gt;</c> or the bare hash — or null.</summary>
    public SpoolEntry? Find(string handle)
    {
        string id = handle;
        int dot = handle.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
        {
            id = handle[..dot];
        }

        foreach (SpoolEntry entry in Entries)
        {
            if (entry.Readable && entry.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Opens a spooled entry as the machine's media and its write-back store.</summary>
    public LoadedImage Open(SpoolEntry entry) => Open(entry.Path);

    /// <summary>
    /// Opens the spooled file at <paramref name="path"/> — the entry's path when it is mounted, or the
    /// path a flush's rename left it at (#331: a move flushes the leaving socket first, and a write-back
    /// renames its file to the hash of what it now holds, #253).
    /// </summary>
    public LoadedImage Open(string path)
    {
        LoadedImage image = DiskImageLoader.Open(path);

        // **The entry keeps its name and its identity after a write-back** (#253): the file is named by the
        // hash of its bytes, so a flush that changes the bytes leaves it misnamed. The store calls this when
        // the flush lands, and the spool renames its own file and moves the picked name to the new id.
        image.Store.Refile = Refile;
        return image;
    }

    // =========================================================================================
    // The upload (§9): one text message a chunk, bounded and atomic.
    // =========================================================================================

    /// <summary>
    /// Takes one chunk of an upload. Answers with the ack the seam sends back: how many bytes the
    /// spool holds, whether that was the last, and — when it was — the entry the file became. A
    /// refusal is an ack with a sentence, never a dropped message.
    /// </summary>
    public UploadAnswer Accept(int id, string? name, int offset, int total, string? data)
    {
        if (total <= 0)
        {
            return UploadAnswer.Refuse(id, 0, $"upload: total must be a positive byte count, not {total}");
        }

        byte[] chunk;
        try
        {
            chunk = data is null ? [] : Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            return UploadAnswer.Refuse(id, 0, "upload: the chunk is not base64");
        }

        // **The bound belongs to the format** (#267): the first chunk's own bytes name the container,
        // and each container's largest legal file is its own. A head that names none is a raw sector
        // image — a `.st` carries no magic — so it keeps the geometry table's bound. One number for
        // all five is what refused a real 1.85 MB Pasti image. A TOS 1.62 image is the sixth: its
        // signature (`60 2E 01 62`) bounds it at 262 145 B, the 256 KiB image plus rule 3's 0xFF (#334).
        if (offset == 0)
        {
            bool tos = TosImage.SniffHead(chunk);
            ImageFormat? named = DiskImageLoader.Sniff(chunk);
            int bound = tos ? TosImage.MaxBytes : DiskImageLoader.MaxBytesFor(chunk);
            if (total > bound)
            {
                return UploadAnswer.Refuse(id, 0, tos
                    ? $"a TOS 1.62 image is {TosImage.MaxBytes - 1:N0} bytes, or {TosImage.MaxBytes:N0} with the one trailing 0xFF the trim rule strips; this upload is {total:N0}"
                    : DiskImageLoader.BoundSentence(named, total, bound));
            }
        }

        if (_completed.Contains(id))
        {
            return UploadAnswer.Refuse(id, total, $"upload: id {id} has already completed");
        }

        if (offset < 0 || offset > total)
        {
            return UploadAnswer.Refuse(id, 0, $"upload: offset {offset} is past the total {total}");
        }

        if (!_uploads.TryGetValue(id, out Upload? upload))
        {
            if (offset != 0)
            {
                return UploadAnswer.Refuse(id, 0, $"upload: id {id} has no bytes yet — offset {offset} arrived first");
            }

            upload = Start(id, name, total);
            if (upload.Error is { } refused)
            {
                _uploads.Remove(id);
                return UploadAnswer.Refuse(id, 0, refused);
            }
        }
        else if (upload.Total != total)
        {
            Refuse(upload);
            return UploadAnswer.Refuse(id, upload.Received,
                $"upload: id {id} was started with a total of {upload.Total}, not {total}");
        }

        if (offset != upload.Received)
        {
            Refuse(upload);
            return UploadAnswer.Refuse(id, upload.Received,
                $"upload: id {id} holds {upload.Received} bytes; the chunk at offset {offset} is out of order");
        }

        if (upload.Received + chunk.Length > total)
        {
            Refuse(upload);
            return UploadAnswer.Refuse(id, upload.Received,
                $"upload: the chunk overruns the total ({upload.Received} + {chunk.Length} > {total})");
        }

        try
        {
            upload.Stream!.Write(chunk, 0, chunk.Length);
            upload.Received += chunk.Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Abandon(upload);
            return UploadAnswer.Refuse(id, 0, $"upload: the spool refused the bytes: {exception.Message}");
        }

        if (upload.Received < total)
        {
            return new UploadAnswer(true, id, upload.Received, false, null, null);
        }

        upload.Stream!.Dispose();
        upload.Stream = null;
        _uploads.Remove(id);
        _completed.Add(id);

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(upload.Part);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(upload.Part);
            return UploadAnswer.Refuse(id, 0, $"upload: the spool cannot read its own partial file: {exception.Message}");
        }

        SpoolEntry? entry = Commit(name, bytes, out string? error);
        TryDelete(upload.Part);
        if (entry is null)
        {
            return UploadAnswer.Refuse(id, upload.Received, $"upload: {error}");
        }

        Refresh();
        _completed.Add(id);
        return new UploadAnswer(true, id, upload.Received, true, entry, null);
    }

    /// <summary>Forgets an upload's partial file — an abandoned session leaves nothing behind.</summary>
    public void Abandon(int id)
    {
        if (_uploads.Remove(id, out Upload? abandoned))
        {
            Abandon(abandoned!);
        }
    }

    /// <summary>
    /// A refused chunk ends its upload: the client is out of step with the spool's own count, so the
    /// transfer starts again under a new id rather than resuming on a guess — and no partial file is
    /// left for the store to half-list.
    /// </summary>
    void Refuse(Upload upload)
    {
        foreach (var pair in _uploads.Where(pair => ReferenceEquals(pair.Value, upload)).ToArray())
        {
            _uploads.Remove(pair.Key);
        }

        Abandon(upload);
    }

    static void Abandon(Upload upload)
    {
        upload.Stream?.Dispose();
        upload.Stream = null;
        TryDelete(upload.Part);
    }

    Upload Start(int id, string? name, int total)
    {
        string part = System.IO.Path.Combine(Directory, $"upload-{id}.part");
        try
        {
            var stream = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, ChunkBytes);
            var upload = new Upload(name, total, part, stream);
            _uploads[id] = upload;
            return upload;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Upload(name, total, part, null) { Error = $"upload: the spool is not writable: {exception.Message}" };
        }
    }

    // =========================================================================================
    // The entry: bytes in, a hash and a name out.
    // =========================================================================================

    /// <summary>
    /// Puts bytes into the spool under their content hash and records the display name. Answers null
    /// with the loader's sentence when the bytes are not an image the loader takes — an upload that is
    /// not a disk is refused, never spooled as an unreadable file the user cannot delete.
    /// </summary>
    public SpoolEntry? Commit(string? displayName, ReadOnlySpan<byte> bytes, out string? error)
    {
        error = null;
        string format;
        try
        {
            format = Classify(bytes, displayName ?? "");
        }
        catch (ImageLoadException failure)
        {
            error = failure.Message;
            return null;
        }

        string id = Hash(bytes);
        string path = System.IO.Path.Combine(Directory, $"{id}.{format}");
        try
        {
            if (!File.Exists(path))
            {
                string temporary = path + ".tmp";
                File.WriteAllBytes(temporary, bytes.ToArray());
                File.Move(temporary, path);
            }

            RecordName(id, displayName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"the spool refused the file: {exception.Message}";
            return null;
        }

        return new SpoolEntry(id, DisplayName(id, System.IO.Path.GetFileName(path)), bytes.Length, format, path, null);
    }

    /// <summary>
    /// What a file's bytes are, the store's one classification (#334): a TOS 1.62 image by its
    /// signature (<see cref="TosImage.Sniff"/>), else one of the loader's five disk containers by its
    /// structure (<see cref="DiskImageLoader.Identify"/>). A TOS image is spooled under the same
    /// content hash, as <see cref="TosFormat"/>, and is listed in the operating-system selector,
    /// never as a disk.
    /// </summary>
    static string Classify(ReadOnlySpan<byte> bytes, string path) =>
        TosImage.Sniff(bytes)
            ? TosFormat
            : DiskImageLoader.ExtensionOf(DiskImageLoader.Identify(bytes, path));

    /// <summary>
    /// <para><b>A file the spool owns, whose name no longer names its content, is renamed to the hash it
    /// holds — and its picked name follows it</b> (#304). The counterpart of <see cref="Refile"/> at the
    /// listing's side: <c>Refile</c> repairs a name after a write-back inside this session, and this one
    /// repairs a name that drifted before the session began (an older build's flush, a copy taken while a
    /// write was in flight, a half-applied move).</para>
    /// <para>Answers the file's new path, or <see langword="null"/> when the name already says the content
    /// or the file is not the spool's own — a stem that is not one of its sixteen-hex ids is a file
    /// somebody dropped in the directory, and its name is theirs.</para>
    /// </summary>
    string? Adopt(string path, string id, string format)
    {
        string stem = System.IO.Path.GetFileNameWithoutExtension(path);
        if (!LooksHashed(stem) || string.Equals(stem, id, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string target = System.IO.Path.Combine(Directory, $"{id}.{format}");
        try
        {
            if (string.Equals(target, path, StringComparison.Ordinal))
            {
                return null;
            }

            if (File.Exists(target))
            {
                // the bytes this file holds are already spooled under their own name: one file, one entry
                File.Delete(path);
            }
            else
            {
                File.Move(path, target);
            }

            Rekey(stem, id);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the name stays as it was and the listing shows the leaf; the bytes are the half that matters
            return null;
        }

        return target;
    }

    /// <summary>
    /// <para><b>A flushed file is renamed to the hash of what it now holds, and its name follows it</b>
    /// (#253). The cause of the defect this replaces: `_names` is keyed by id, `Refresh` re-hashes every
    /// file, and a write-back rewrote the bytes under the old name — so the listing found no name under
    /// the new id, fell back to the leaf (a hash), and the file's own name stopped being the hash of its
    /// bytes. Both halves are repaired here, and the invariant `design/host-layer.md` §9 rests on holds
    /// again: **a file's name is the hash of its bytes**, for every entry, whatever the guest did to it.</para>
    /// <para>Answers the file's new path, or <see langword="null"/> when the name already says the content —
    /// the mount-and-eject case the ticket measured on `diskA.st`, which must not touch the file at all.</para>
    /// <para>Only the spool's own files are renamed: a stem that is not one of its sixteen-hex ids is a file
    /// somebody dropped in the directory, and its name is theirs.</para>
    /// </summary>
    string? Refile(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;                     // gone or unreadable: the listing says so, and nothing to move
        }

        string id = Hash(bytes);
        string stem = System.IO.Path.GetFileNameWithoutExtension(path);
        if (!LooksHashed(stem))
        {
            return null;                     // not the spool's own file: its name is the user's
        }

        if (string.Equals(stem, id, StringComparison.OrdinalIgnoreCase))
        {
            return null;                     // the name already says the content: no write, no flush, no move
        }

        string format = System.IO.Path.GetExtension(path).TrimStart('.');
        try
        {
            format = DiskImageLoader.ExtensionOf(DiskImageLoader.Identify(bytes, path));
        }
        catch (ImageLoadException)
        {
            // the bytes are still an image the loader took a moment ago in another container: keep the extension
        }

        string target = System.IO.Path.Combine(Directory, $"{id}.{format}");
        try
        {
            if (string.Equals(target, path, StringComparison.Ordinal))
            {
                return null;
            }

            if (File.Exists(target))
            {
                // the same bytes are already held under their own name: one file, one entry (§9)
                File.Delete(path);
            }
            else
            {
                File.Move(path, target);
            }

            Rekey(stem, id);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the spool keeps the old name and the next listing shows the leaf; the file is written, which is
            // the half that must not be lost
        }

        Refresh();
        return target;
    }

    /// <summary>
    /// Moves the picked name from the id the bytes had to the id they now have, and saves. An entry nobody
    /// named keeps no row: its display name was the leaf (the old hash), and the new leaf is the new hash.
    /// </summary>
    void Rekey(string oldId, string newId)
    {
        if (_names.Remove(oldId, out string? picked))
        {
            _names[newId] = picked;
        }

        SaveNames();
    }

    /// <summary>Whether a file name is one of the spool's own ids: sixteen hex digits, lower case or not.</summary>
    static bool LooksHashed(string stem) =>
        stem.Length == 16 && stem.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F'));

    /// <summary>The first sixteen hex digits of the bytes' sha256 — the entry's whole identity.</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];

    // =========================================================================================
    // spool.json — the picked name, which the format does not carry.
    // =========================================================================================

    void ReadNames()
    {
        string path = System.IO.Path.Combine(Directory, NamesFile);
        try
        {
            if (!File.Exists(path))
            {
                return;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (document.RootElement.TryGetProperty("names", out JsonElement names)
                && names.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty name in names.EnumerateObject())
                {
                    if (name.Value.ValueKind == JsonValueKind.String && Clean(name.Value.GetString()) is { } cleaned)
                    {
                        _names[name.Name] = cleaned;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // a spool.json nobody can read names nothing: the files' own names stand in
        }
    }

    void RecordName(string id, string? name)
    {
        if (Clean(name) is not { } cleaned || (_names.TryGetValue(id, out string? existing) && existing == cleaned))
        {
            return;
        }

        _names[id] = cleaned;
        SaveNames();
    }

    /// <summary>Writes the sidecar: every id's picked name, ordered, atomically.</summary>
    void SaveNames()
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", "the-st/spool/1");
            writer.WriteStartObject("names");
            foreach (var pair in _names.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteString(pair.Key, pair.Value);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        string path = System.IO.Path.Combine(Directory, NamesFile);
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, buffer.WrittenSpan.ToArray());
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The name to show: the picked one when it is this entry's, else the file's own.</summary>
    string DisplayName(string id, string fallback) =>
        _names.TryGetValue(id, out string? name) ? name : Clean(fallback) ?? fallback;

    /// <summary>A display name: the file's last segment, one line, no control characters.</summary>
    static string? Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string leaf = System.IO.Path.GetFileName(name.Replace('\\', '/'));
        var cleaned = new StringBuilder(leaf.Length);
        foreach (char character in leaf)
        {
            cleaned.Append(char.IsControl(character) ? ' ' : character);
        }

        string text = cleaned.ToString().Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length <= 120 ? text : text[..120];
    }

    // =========================================================================================
    // The spool's own bookkeeping.
    // =========================================================================================

    /// <summary>
    /// A <c>.part</c> file is an upload that never finished — a console closed mid-transfer. It is not
    /// an entry and it is not listed; the spool takes it back at start-up so it never half-lists.
    /// </summary>
    void DeletePartials()
    {
        try
        {
            foreach (string path in System.IO.Directory.GetFiles(Directory, "*.part"))
            {
                TryDelete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // nothing to take back
        }
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the file is the caller's to clean up; an upload is not an entry either way
        }
    }

    /// <summary>One upload in flight: where its bytes are going and how many have arrived.</summary>
    sealed class Upload(string? name, int total, string part, FileStream? stream)
    {
        public string? Name { get; } = name;

        public int Total { get; } = total;

        public string Part { get; } = part;

        public FileStream? Stream { get; set; } = stream;

        public int Received { get; set; }

        public string? Error { get; init; }
    }
}

/// <summary>An upload chunk's answer: the seam's <c>upload-ack</c>, with its entry when it was the last.</summary>
public readonly record struct UploadAnswer(
    bool Ok,
    int Id,
    int Received,
    bool Complete,
    SpoolEntry? Entry,
    string? Error)
{
    /// <summary>Refused — a bound was broken; the sentence says which.</summary>
    public static UploadAnswer Refuse(int id, int received, string error) =>
        new(false, id, received, false, null, error);
}
