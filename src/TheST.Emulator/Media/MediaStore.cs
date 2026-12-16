using System.Collections.Immutable;
using System.Text;
using TheST.Machine.Chips;

namespace TheST.Emulator.Media;

/// <summary>What a write-back produced (<c>design/disk-drive-model.md</c> §5.3).</summary>
public enum WriteBackKind
{
    /// <summary>The source file was rewritten in place.</summary>
    InPlace,

    /// <summary>A new file was created beside it; the original is unmodified.</summary>
    NewFile,

    /// <summary>Nothing was written — the directory is read-only, so the media is session-only.</summary>
    Refused
}

/// <summary>Where a write-back landed, and the media version it left.</summary>
public readonly record struct WriteBackResult(WriteBackKind Kind, string? Path, ulong MediaVersion);

/// <summary>
/// The write-back store: a sector write goes to the source <b>in place</b>, a raw track write is
/// <b>copy-on-write</b> into a new <c>.stx</c>, and the write-protect tab lives in a
/// <c>&lt;image&gt;.wpt</c> sidecar (<c>design/disk-path.md</c> §6.1, ruled 2026-11-28;
/// <c>design/disk-drive-model.md</c> §5.3; <c>design/disk-loader.md</c> §8).
///
/// <para>
/// <b>The policy is the design's; this is only its code.</b> A raw write never touches an original:
/// a <c>.stx</c> source is copied, a <c>.st</c>/<c>.msa</c>/<c>.dim</c> source is auto-converted, and
/// the new file gets its own <c>.wpt</c> while the original's is left alone. A read-only directory
/// downgrades to session-only and <see cref="Persistent"/> says so. The source file's read-only bit
/// is a different failure — the host's — and is not this type's.
/// </para>
///
/// <para>
/// It lives in <c>TheST.Emulator</c> because it needs a path (ADR 0016 §3), and it is handed to the
/// host as <see cref="IMediaStore"/>: the Machine never names it.
/// </para>
/// </summary>
public interface IMediaStore
{
    /// <summary>The container the source is in — what a write-back can do and what it creates.</summary>
    ImageFormat Format { get; }

    /// <summary>
    /// The source image's path (a host fact, and the one this type owns). It moves when a flush renames
    /// the file (#253): the store follows its own file, so the next write-back lands where the last one left
    /// it rather than recreating the name the digest replaced.
    /// </summary>
    string SourcePath { get; }

    /// <summary>False when the directory will not take a write: the media is session-only.</summary>
    bool Persistent { get; }

    /// <summary>The write-protect tab, as the sidecar holds it or as the session last set it.</summary>
    bool WriteProtected { get; }

    /// <summary>The tab, set or cleared by the end user; persisted when the directory permits.</summary>
    void SetWriteProtected(bool value);

    /// <summary>Whether this source can take a write of that scope at all.</summary>
    bool CanWrite(WriteScope scope);

    /// <summary>
    /// Persist one sector's 512 payload bytes at the source's own site. The caller has already
    /// applied the write to the media (the drive does, <c>DiskDrive.WriteSector</c>); this only puts
    /// the same bytes back into the file.
    /// </summary>
    void WriteSector(int track, int side, int sector, ReadOnlySpan<byte> data);

    /// <summary>
    /// Persist a raw track write as a <b>new</b> <c>.stx</c> built from the media as it now stands,
    /// and write the current tab to the new file's own sidecar. The original is never modified.
    /// </summary>
    WriteBackResult WriteTrack(int track, int side, ReadOnlySpan<byte> bytes);

    /// <summary>Flush the source's pending sector writes; called on eject and on exit.</summary>
    void Flush();

    /// <summary>
    /// <para><b>The one who renames a flushed file, when the file's name is its content</b> (#253). The
    /// spool names a file by the hash of its bytes, so a file the machine wrote holds a name that is no
    /// longer the hash of what it now holds; this hook is how the rule reaches the file without the store
    /// learning it. Given the path the flush just wrote, it answers the file's new path — or null when the
    /// name already says the content, which is the ordinary case of a mount and an eject with no
    /// write.</para>
    /// <para><see langword="null"/> (the default) is a path the shell was handed: the user's own file, whose
    /// name is the user's.</para>
    /// </summary>
    Func<string, string?>? Refile { get; set; }

    /// <summary>
    /// Bring the file up to the media as it now stands — the sectors the drive wrote since the mount.
    /// The Machine never names a store, so nothing tells the store a sector was written: the host calls
    /// this when the disk leaves the drive (eject, a swap, the console's shutdown), and <see cref="Flush"/>
    /// puts the result in the file.
    /// </summary>
    void Sync(DiskMedia media);
}

/// <summary>
/// <see cref="IMediaStore"/> over a real file: an in-memory copy of the source, the sector sites the
/// reader recorded, and the sidecar.
/// </summary>
public sealed class MediaStore : IMediaStore
{
    readonly byte[] _buffer;
    readonly Dictionary<(int Track, int Side, int Sector), SectorSite> _sites = new();
    readonly string _sidecar;
    readonly DiskMedia _media;
    readonly ulong _version;
    bool _dirty;
    bool _protected;

    MediaStore(string path, ImageFormat format, byte[] source, DiskMedia media)
    {
        SourcePath = path;
        Format = format;
        _media = media;
        _version = media.Version;
        _buffer = (byte[])source.Clone();
        _sidecar = path + ".wpt";
        Persistent = DirectoryAcceptsWrite(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        _protected = ReadSidecar(_sidecar);
    }

    /// <summary>Open the store for a loaded image: the sidecar read, the sites indexed, the probe run.</summary>
    public static MediaStore Open(string path, ImageFormat format, byte[] source, IEnumerable<SectorSite> sites, DiskMedia media)
    {
        var store = new MediaStore(path, format, source, media);
        foreach (var site in sites)
        {
            store._sites[(site.Track, site.Side, site.Sector)] = site;
        }

        return store;
    }

    public ImageFormat Format { get; }

    public string SourcePath { get; private set; }

    /// <summary>The spool's naming rule, hung on this file (#253); null for a path the shell was handed.</summary>
    public Func<string, string?>? Refile { get; set; }

    public bool Persistent { get; }

    public bool WriteProtected => _protected;

    /// <summary>
    /// Every container takes a sector write; a raw write is a new <c>.stx</c> and needs a writable
    /// directory. That is the file's limit, not the drive's (<c>design/disk-drive-model.md</c> §5.3).
    /// </summary>
    public bool CanWrite(WriteScope scope) => scope == WriteScope.Standard || Persistent;

    public void SetWriteProtected(bool value)
    {
        if (_protected == value)
        {
            return;
        }

        _protected = value;
        if (Persistent)
        {
            WriteSidecar(_sidecar, value);
        }
    }

    public void WriteSector(int track, int side, int sector, ReadOnlySpan<byte> data)
    {
        if (!Persistent)
        {
            return;                    // session-only: the media holds it, the file will not
        }

        if (_sites.TryGetValue((track, side, sector), out var site))
        {
            int length = Math.Min(data.Length, site.Length);
            Patch(site.Offset, data[..length]);
            if (site.Mirror >= 0)
            {
                Patch(site.Mirror, data[..length]);
            }

            _dirty = true;
            return;
        }

        if (Format == ImageFormat.Msa)
        {
            // An RLE stream has no site to patch: the whole file is re-encoded from the media, whose
            // 512-byte payloads are the only thing a .msa can hold anyway.
            _dirty = true;
            return;
        }

        throw new InvalidOperationException(
            $"no site for track {track} side {side} sector {sector} in a {Format} source — the reader did not record it");
    }

    public WriteBackResult WriteTrack(int track, int side, ReadOnlySpan<byte> bytes)
    {
        _ = track;
        _ = side;
        _ = bytes;

        if (!Persistent)
        {
            return new WriteBackResult(WriteBackKind.Refused, null, _media.Version);
        }

        string target = NewPath(SourcePath);
        StxWriter.Write(_media, target);
        WriteSidecar(target + ".wpt", _protected);
        return new WriteBackResult(WriteBackKind.NewFile, target, _media.Version);
    }

    /// <summary>
    /// The file follows the media: every sector the reader recorded a site for is compared with the
    /// media's own payload there, and the ones the drive changed are patched into the source's copy.
    ///
    /// <para><b>One teachable rule: the store's file moves at the drive's boundaries, not per write.</b>
    /// The Machine never names a store, so nothing tells the store a sector was written — the host syncs
    /// the media against the source when the disk leaves the drive (an eject, a swap, the shutdown), and
    /// <see cref="Flush"/> is what puts the result in the file.</para>
    /// </summary>
    public void Sync(DiskMedia media)
    {
        if (!Persistent)
        {
            return;                    // session-only: the media holds it, no file will
        }

        if (Format == ImageFormat.Msa)
        {
            // An RLE stream has no site to patch; the whole file is re-encoded from the media on Flush,
            // so any write at all means the stream is stale.
            if (media.Version != _version)
            {
                _dirty = true;
            }

            return;
        }

        foreach (var site in _sites.Values)
        {
            var map = media.GetTrack(site.Track, site.Side);
            if (map is null)
            {
                continue;
            }

            var payload = TrackAssembler.Payload(map, site.Sector);
            int length = Math.Min(payload.Length, site.Length);
            if (length == 0)
            {
                continue;
            }

            payload = payload[..length];
            if (Differs(site.Offset, payload))
            {
                Patch(site.Offset, payload);
                _dirty = true;
            }

            if (site.Mirror >= 0 && Differs(site.Mirror, payload))
            {
                Patch(site.Mirror, payload);
                _dirty = true;
            }
        }
    }

    /// <summary>Whether the source's copy differs from the media's payload at one site.</summary>
    bool Differs(long offset, ReadOnlySpan<byte> data)
    {
        for (int index = 0; index < data.Length; index++)
        {
            long at = offset + index;
            if (at < 0 || at >= _buffer.Length || _buffer[at] != data[index])
            {
                return true;
            }
        }

        return false;
    }

    public void Flush()
    {
        if (!_dirty || !Persistent)
        {
            return;
        }

        if (Format == ImageFormat.Msa)
        {
            // An RLE stream is re-encoded whole: its tracks are the media's 512-byte payloads and
            // nothing else, so the file is written raw and legal, never half-patched.
            WriteAtomically(SourcePath, MsaWriter.Encode(_media));
        }
        else
        {
            WriteAtomically(SourcePath, _buffer);
        }

        _dirty = false;

        // **The file's name follows its bytes** (#253): a spooled file is named by the hash of what it held,
        // and the write just changed what it holds. The rule is the spool's (`Refile`); the move is the
        // store's, because the store is what keeps the path. A flush that changed nothing never gets here,
        // so a mount and an eject leaves the file byte-identical and its name where it was.
        if (Refile is { } refile && refile(SourcePath) is { } moved
            && !string.Equals(moved, SourcePath, StringComparison.Ordinal))
        {
            SourcePath = moved;
        }
    }

    void Patch(long offset, ReadOnlySpan<byte> data)
    {
        for (int index = 0; index < data.Length; index++)
        {
            long at = offset + index;
            if (at >= 0 && at < _buffer.Length)
            {
                _buffer[at] = data[index];
            }
        }
    }

    // =========================================================================================
    // The sidecar (§8) and the file writes.
    // =========================================================================================

    /// <summary>A missing sidecar means writable; anything but the one word <c>protected</c> too.</summary>
    public static bool ReadSidecar(string sidecar)
    {
        try
        {
            return File.Exists(sidecar)
                   && File.ReadAllText(sidecar, Encoding.ASCII).Trim().Equals("protected", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static void WriteSidecar(string sidecar, bool value) =>
        WriteAtomically(sidecar, Encoding.ASCII.GetBytes(value ? "protected\n" : "writable\n"));

    /// <summary>Temp and rename in the same directory: a half-written sidecar or image never exists.</summary>
    static void WriteAtomically(string path, ReadOnlySpan<byte> bytes)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes.ToArray());
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Whether the directory accepts a file — the probe the ruled fallback needs. A directory with no
    /// write permission, or a read-only mount, answers false and the store goes session-only.
    /// </summary>
    static bool DirectoryAcceptsWrite(string directory)
    {
        try
        {
            string probe = System.IO.Path.Combine(directory, $".wpt-probe-{Environment.ProcessId}-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// <c>&lt;stem&gt;.stx</c>, and <c>&lt;stem&gt;-2.stx</c>, <c>-3</c>… when that is taken — the
    /// model never overwrites an original (§5.3).
    /// </summary>
    static string NewPath(string source)
    {
        string directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(source))!;
        string stem = System.IO.Path.GetFileNameWithoutExtension(source);
        string candidate = System.IO.Path.Combine(directory, stem + ".stx");
        for (int suffix = 2; File.Exists(candidate); suffix++)
        {
            candidate = System.IO.Path.Combine(directory, $"{stem}-{suffix}.stx");
        }

        return candidate;
    }
}
