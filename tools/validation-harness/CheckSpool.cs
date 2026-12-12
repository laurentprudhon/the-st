// ============================================================================================
// check-spool — #234 (`design/host-layer.md` §9): the store's directory, the upload across the
// seam, the two verbs, and the write-back that lands in the spool and nowhere else.
//
// Four things are under test, and three of them are the seam's:
//
//   1. the spool's identity — an upload is named by its content, so the same file twice is one
//      entry, and a file whose bytes identify as nothing is a listed row with the loader's sentence;
//   2. the upload — base64 chunks through `SeamSession.Receive`, bounded (an over-large total, an
//      out-of-order chunk and a completed id are refused with their sentences, never dropped);
//   3. the listing and the two verbs — `store` as a projection, `disk-insert` and `disk-eject`
//      answering the drive's own `drive-views`, and refusals that name the drive or the entry;
//   4. the mount's write-back — a guest's Write Sector through the real FDC, the eject's flush, and
//      the spooled file's own bytes carrying the change (and no second file beside it);
//
// and one assertion over all of them: **no answer the seam can produce carries the spool's path**
// (ADR 0016's hidden global path, closed by construction).
//
// No EmuTOS: the machine is a synthetic ROM with vectors and a program at $100, because nothing here
// needs a desktop — the drive, the controller and the store are the whole subject.
// ============================================================================================

using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class SpoolChecks
{
    const int DataBytes = DiskLayout.DataBytes;
    const int Sectors = DiskLayout.SectorsPerTrack;
    const long Second = 32_000_000;

    static string _root = string.Empty;
    static int _failures;

    /// <summary>Every text answer the seam gave, for the last leg's string search.</summary>
    static readonly List<string> Answers = [];

    internal static int Run()
    {
        _failures = 0;
        Answers.Clear();

        _root = Path.Combine(Path.GetTempPath(), "the-st-check-spool");
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        Directory.CreateDirectory(_root);

        Console.WriteLine("check-spool — #234: the spool, the upload, the two verbs and the write-back");
        Console.WriteLine();

        Identity();
        Upload();
        Verbs();
        WriteBack();
        TheRleWriteBack();
        NoPathIsNamed();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "spool PASS — an upload is named by its content, the two verbs mount it, and the write-back lands in the spool"
            : $"spool FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. The spool's identity: a content hash, a display name, and a listed unreadable row.
    // =========================================================================================
    static void Identity()
    {
        Console.WriteLine("The spool's identity — a hash, not the picked name");

        byte[] image = StLiteral();
        string folder = Folder("identity");
        File.WriteAllBytes(Path.Combine(folder, "disk.st"), image);
        File.WriteAllBytes(Path.Combine(folder, "renamed.st"), image);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a disk, and it says so\n");

        var spool = new SpoolStore(folder);
        SpoolEntry[] readable = spool.Entries.Where(entry => entry.Readable).ToArray();
        SpoolEntry[] unreadable = spool.Entries.Where(entry => !entry.Readable).ToArray();

        Check(spool.Entries.Length == 2 && readable.Length == 1 && unreadable.Length == 1,
            "three files, two rows: the same bytes under two names are one entry, and the text file is a listed row",
            $"{spool.Entries.Length} row(s), {readable.Length} readable, {unreadable.Length} not");

        string expected = SpoolStore.Hash(image);
        Check(readable.Length == 1 && readable[0].Id == expected && readable[0].Handle == $"{expected}.st",
            "the entry's id is the file's own sha256 prefix and its handle carries the loader's extension",
            readable.Length == 1 ? $"id {readable[0].Id}, handle {readable[0].Handle}" : "no entry");

        Check(unreadable.Length == 1
              && unreadable[0].Format is null
              && unreadable[0].Error!.Contains("no container", StringComparison.Ordinal),
            "the file the loader cannot identify carries the loader's own sentence — never a silent skip",
            unreadable.Length == 1 ? unreadable[0].Error! : "no unreadable row");

        int before = Directory.GetFiles(folder, $"{expected}.*").Length;
        SpoolEntry? again = spool.Commit("mine.st", image, out string? error);
        spool.Refresh();

        Check(again is not null && error is null && again.Id == expected,
            "the same bytes uploaded again are the same entry — the hash is idempotent",
            error ?? again?.Id ?? "refused");
        Check(Directory.GetFiles(folder, $"{expected}.*").Length == before + 1
              && Directory.GetFiles(folder, $"{expected}.*").Length == 1,
            "and the spool holds one canonical file for them, beside the picked names",
            $"{string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName))}");

        SpoolEntry renaming = spool.Entries.First(entry => entry.Readable);
        Check(renaming.Name == "mine.st",
            "the picked name is display, kept in spool.json — the file's name stays the hash",
            $"{renaming.Name} on {Path.GetFileName(renaming.Path)}");

        var reopened = new SpoolStore(folder);
        SpoolEntry afterRestart = reopened.Entries.First(entry => entry.Readable);
        Check(afterRestart.Id == expected && afterRestart.Name == "mine.st",
            "a store reopened on the same directory lists the same entry with the same name",
            $"{afterRestart.Name} ({afterRestart.Handle}) after a restart");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The upload: base64 chunks through the seam, bounded and atomic.
    // =========================================================================================
    static void Upload()
    {
        Console.WriteLine("The upload — base64 chunks through SeamSession.Receive, and three refusals");

        byte[] image = StLiteral();
        using var world = new World(Folder("upload"));

        SeamText empty = world.Ask("store");
        Check(empty.Value is not null && Entries(empty.Value).Length == 0,
            "an empty store lists zero entries and answers no error",
            empty.Value is null ? "no value" : $"{Entries(empty.Value).Length} entries");

        int id = 1;
        int chunks = 0;
        SeamText? last = null;
        for (int offset = 0; offset < image.Length; offset += SpoolStore.ChunkBytes)
        {
            int count = Math.Min(SpoolStore.ChunkBytes, image.Length - offset);
            SeamText ack = world.Upload(id, "My Disk.st", offset, image.Length, image.AsSpan(offset, count).ToArray());
            chunks++;

            bool lastChunk = offset + count == image.Length;
            if (!lastChunk)
            {
                if (ack.Received != offset + count || ack.Complete || ack.Error is not null)
                {
                    Check(false, "every chunk but the last is acknowledged with its byte count",
                        $"{ack.Received} received at offset {offset}, complete {ack.Complete}, error {ack.Error}");
                }
            }
            else
            {
                last = ack;
            }
        }

        string expected = SpoolStore.Hash(image);
        Check(chunks == 15 && last is { Complete: true },
            "a 720 KiB image crosses in fifteen 48 KiB chunks, and the last one completes",
            $"{chunks} chunk(s), last complete {last?.Complete}");

        Check(last is { Error: null, Hash: not null } && last.Hash == expected
              && last.Format == "st" && last.Bytes == image.Length && last.Name == "My Disk.st",
            "the last ack carries the entry it became: the hash, the format the bytes name, the size and the display name",
            last is null ? "no last ack" : $"{last.Hash}.{last.Format}, {last.Bytes} B, '{last.Name}'");

        SeamText listing = world.Ask("store");
        Check(listing.Value is not null && Entries(listing.Value).Length == 1,
            "the store lists the entry the upload produced",
            listing.Value is null ? "no value" : $"{Entries(listing.Value).Length} entries");

        // ---- the refusals: each a sentence, none a dropped message ----

        SeamText outOfOrderStart = world.Upload(2, "later.st", 0, image.Length, image.AsSpan(0, SpoolStore.ChunkBytes).ToArray());
        SeamText outOfOrder = world.Upload(2, "later.st", 2 * SpoolStore.ChunkBytes, image.Length,
            image.AsSpan(0, SpoolStore.ChunkBytes).ToArray());
        Check(outOfOrderStart.Error is null && outOfOrder.Error is not null
              && outOfOrder.Error.Contains("out of order", StringComparison.Ordinal),
            "a chunk out of order is refused with the offset it arrived at",
            outOfOrder.Error ?? "not refused");

        SeamText tooLarge = world.Upload(3, "huge.st", 0, SpoolStore.MaxImageBytes + 1, [0x00]);
        Check(tooLarge.Error is not null && tooLarge.Error.Contains("more than any image", StringComparison.Ordinal),
            "a total above the loader's largest image is refused by name",
            tooLarge.Error ?? "not refused");

        SeamText duplicate = world.Upload(id, "My Disk.st", 0, image.Length, image.AsSpan(0, SpoolStore.ChunkBytes).ToArray());
        Check(duplicate.Error is not null && duplicate.Error.Contains("already completed", StringComparison.Ordinal),
            "a second upload on an id that completed is refused — the transfer is not restarted silently",
            duplicate.Error ?? "not refused");

        Check(Directory.GetFiles(world.Folder, "*.part").Length == 0,
            "no partial file is left behind: an upload is atomic or it is nothing",
            $"{Directory.GetFiles(world.Folder, "*.part").Length} .part file(s)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The listing and the two verbs.
    // =========================================================================================
    static void Verbs()
    {
        Console.WriteLine("The two verbs — an insert mounts, an eject falls back, and both answer drive-views");

        using var world = new World(Folder("verbs"));

        byte[] image = StLiteral();
        SpoolEntry entry = world.UploadWhole(image, "verbs.st");
        string handle = entry.Handle;

        SeamText inserted = world.Command("disk-insert", $"0:{handle}");
        JsonElement drive = Drive(inserted.Value, 0);
        long version = drive.ValueKind == JsonValueKind.Object ? drive.GetProperty("mediaVersion").GetInt64() : -1;

        Check(inserted.Ok && drive.ValueKind == JsonValueKind.Object
              && drive.GetProperty("present").GetBoolean() && version > 0,
            "an insert makes the drive present and moves the media version, in the answer itself",
            inserted.Error ?? $"present {drive.GetProperty("present")}, mediaVersion {version}");

        SeamText listing = world.Ask("store");
        JsonElement row = Entries(listing.Value).FirstOrDefault();
        Check(row.ValueKind == JsonValueKind.Object
              && row.GetProperty("insertedIn").ValueKind == JsonValueKind.Number
              && row.GetProperty("insertedIn").GetInt32() == 0,
            "the store's row says which drive holds it — the page never guesses",
            row.ValueKind == JsonValueKind.Object ? $"insertedIn {row.GetProperty("insertedIn")}" : "no row");

        SeamText bothDrives = world.Command("disk-insert", $"1:{handle}");
        Check(bothDrives.Error is not null && bothDrives.Error.Contains("is in drive 0", StringComparison.Ordinal),
            "the same entry cannot sit in two drives at once — one file, one store",
            bothDrives.Error ?? "accepted twice");

        SeamText ejected = world.Command("disk-eject", "0");
        JsonElement gone = Drive(ejected.Value, 0);
        SeamText after = world.Ask("store");
        JsonElement released = Entries(after.Value).FirstOrDefault();

        Check(ejected.Ok && gone.ValueKind == JsonValueKind.Object && !gone.GetProperty("present").GetBoolean(),
            "an eject drops the media and answers the drive's new view",
            ejected.Error ?? $"present {gone.GetProperty("present")}");
        Check(released.ValueKind == JsonValueKind.Object
              && released.GetProperty("insertedIn").ValueKind == JsonValueKind.Null,
            "and the store's row is free again",
            released.ValueKind == JsonValueKind.Object ? $"insertedIn {released.GetProperty("insertedIn")}" : "no row");

        SeamText noDrive = world.Command("disk-insert", $"3:{handle}");
        SeamText noEntry = world.Command("disk-insert", "0:nosuchdisk.st");
        SeamText badEject = world.Command("disk-eject", "x");

        Check(noDrive.Error is not null && noDrive.Error.Contains("not a drive", StringComparison.Ordinal)
              && noEntry.Error is not null && noEntry.Error.Contains("no entry", StringComparison.Ordinal)
              && badEject.Error is not null && badEject.Error.Contains("not a drive", StringComparison.Ordinal),
            "an unknown drive and an unknown entry are refused by name",
            $"{noDrive.Error} | {noEntry.Error} | {badEject.Error}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. The write-back: a guest's Write Sector through the FDC, then the eject's flush.
    // =========================================================================================
    static void WriteBack()
    {
        Console.WriteLine("The write-back — a guest's sector through the controller, the eject's flush, the file's bytes");

        byte[] image = StLiteral();
        using var world = new World(Folder("write"));
        SpoolEntry entry = world.UploadWhole(image, "writable.st");

        SeamText inserted = world.Command("disk-insert", $"0:{entry.Handle}");
        if (!inserted.Ok)
        {
            Check(false, "the spool's disk mounts", inserted.Error ?? "refused");
            return;
        }

        var machine = world.Host.Machine!;
        byte[] pattern = WritingPattern();
        pattern.CopyTo(machine.Ram.MachineBytes.Slice(0x080000, pattern.Length));

        ulong version = machine.Disk.Drive(0).MediaVersion;

        WritingGuest().Write(machine.Ram.MachineBytes);
        world.Host.RunTicks(4 * Second);

        Check(machine.Disk.Fdc.WriteSectors == 1 && machine.Disk.Drive(0).MediaVersion == version + 1,
            "the guest's $A0 command writes one sector through the controller",
            $"WriteSectors = {machine.Disk.Fdc.WriteSectors}, version {machine.Disk.Drive(0).MediaVersion}, was {version}");

        var track = machine.Disk.Drive(0).Media!.GetTrack(0, 0);
        byte[] held = track is null ? [] : TrackAssembler.Payload(track, 1).ToArray();
        int mediaDifferences = held.Length == pattern.Length
            ? held.Zip(pattern).Count(pair => pair.First != pair.Second)
            : -1;

        Check(mediaDifferences == 0,
            "the medium the drive holds carries the guest's bytes at track 0, side 0, sector 1",
            mediaDifferences < 0
                ? $"the track answers {held.Length} bytes for sector 1"
                : $"{mediaDifferences} byte(s) differ, media {Hex(held, 0)} vs pattern {Hex(pattern, 0)}");

        SeamText ejected = world.Command("disk-eject", "0");
        Check(ejected.Ok, "the eject ran", ejected.Error ?? "ok");

        // ---- #253: the entry keeps its name and its identity after the write-back --------------------
        // A spooled file is named by the hash of its bytes, and the guest just changed the bytes. The flush
        // renames the file to the hash of what it now holds and moves the picked name to the new id, so the
        // listing reads the same name it always did. Before this, the file kept its old (now false) name and
        // the listing fell back to the leaf, showing a hash where the user's file name was.
        SpoolEntry listed = new SpoolStore(world.Folder).Entries.First(candidate => candidate.Readable);
        string path = listed.Path;
        byte[] written = File.ReadAllBytes(path);

        Check(listed.Name == "writable.st",
            "the entry keeps the name it was picked under — the write-back re-keyed the sidecar to the new id (#253)",
            $"the listing answers '{listed.Name}' at {listed.Handle}, the upload was 'writable.st' at {entry.Handle}");

        Check(Path.GetFileNameWithoutExtension(path) == listed.Id && listed.Id == SpoolStore.Hash(written),
            "and the file on disk is named by the hash of the bytes it now holds — one content, one name, one entry",
            $"{Path.GetFileName(path)} for {written.Length:N0} bytes hashing {SpoolStore.Hash(written)} "
            + $"(was {Path.GetFileName(entry.Path)}, {image.Length:N0} bytes)");
        int mismatched = 0;
        for (int index = 0; index < pattern.Length; index++)
        {
            if (written[index] != pattern[index])
            {
                mismatched++;
            }
        }

        Check(mismatched == 0,
            "the spooled file's first sector is the guest's bytes — the change landed in the spool",
            $"{mismatched} byte(s) differ of {pattern.Length} at {Path.GetFileName(path)}; " +
            $"file {Hex(written, 0)}, pattern {Hex(pattern, 0)}");

        int untouched = 0;
        for (int index = DataBytes; index < 2 * DataBytes; index++)
        {
            if (written[index] != image[index])
            {
                untouched++;
            }
        }

        Check(untouched == 0,
            "and the sector beside it is untouched — the write path patched the file, it did not rebuild it",
            $"{untouched} byte(s) differ of {DataBytes} in sector 2");

        int files = Directory.GetFiles(world.Folder).Length;
        Check(files == 2 && File.Exists(Path.Combine(world.Folder, "spool.json")),
            "the spool holds the image and its names file, and no second copy anywhere",
            $"{string.Join(", ", Directory.GetFiles(world.Folder).Select(Path.GetFileName))}");

        Check(listed.Id == SpoolStore.Hash(written),
            "the written file is still the entry its new bytes name — the listing follows the file",
            listed.Handle);

        // ---- the negative: a mount and an eject with no write leave the file alone --------------------
        // The ticket measured `diskA.st` doing exactly this: same length, same hash, same name on a fresh
        // shell. A flush that changed nothing must not rename anything, and the refile must see a name that
        // already says the content and answer with no move.
        using var quiet = new World(Folder("quiet"));
        SpoolEntry still = quiet.UploadWhole(StLiteral(), "untouched.st");
        byte[] before = File.ReadAllBytes(still.Path);
        DateTime stamp = File.GetLastWriteTimeUtc(still.Path);

        Check(quiet.Command("disk-insert", $"0:{still.Handle}").Ok, "the untouched disk mounts", still.Handle);
        SeamText quietEject = quiet.Command("disk-eject", "0");
        Check(quietEject.Ok, "and ejects", quietEject.Error ?? "ok");

        SpoolEntry after = new SpoolStore(quiet.Folder).Entries.First(candidate => candidate.Readable);
        byte[] quietBytes = File.ReadAllBytes(after.Path);
        Check(after.Id == still.Id && after.Name == "untouched.st" && Path.GetFileName(after.Path) == Path.GetFileName(still.Path)
              && quietBytes.AsSpan().SequenceEqual(before) && File.GetLastWriteTimeUtc(after.Path) == stamp,
            "a mount and an eject with no write leave the file byte-identical, its name where it was and its id where it was",
            $"{Path.GetFileName(after.Path)} = {Path.GetFileName(still.Path)}, {quietBytes.Length:N0} byte(s), "
            + $"hash {(quietBytes.AsSpan().SequenceEqual(before) ? "identical" : "DIFFERENT")}, mtime {(File.GetLastWriteTimeUtc(after.Path) == stamp ? "unchanged" : "moved")}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 4b. The RLE source (#253): an `.msa` is re-encoded whole, and the entry still keeps its name.
    // =========================================================================================
    static void TheRleWriteBack()
    {
        Console.WriteLine("The RLE source — an .msa re-encoded whole keeps its name, its id and its bytes (#253)");

        // The .msa is the media the loader read, written back by the loader's own inverse: a legal image with
        // nothing of a real disk in it.
        string seed = Path.Combine(_root, "seed.st");
        File.WriteAllBytes(seed, StLiteral());
        byte[] msa = MsaWriter.Encode(DiskImageLoader.Open(seed).Media);

        using var world = new World(Folder("msa"));
        SpoolEntry entry = world.UploadWhole(msa, "rewritten.msa");
        Check(entry.Handle.EndsWith(".msa", StringComparison.Ordinal) && entry.Name == "rewritten.msa",
            "an .msa uploads as itself, named by its bytes and shown under the picked name",
            $"{entry.Handle} '{entry.Name}', {msa.Length:N0} bytes");

        SeamText inserted = world.Command("disk-insert", $"0:{entry.Handle}");
        if (!inserted.Ok)
        {
            Check(false, "the RLE disk mounts", inserted.Error ?? "refused");
            return;
        }

        var machine = world.Host.Machine!;
        byte[] pattern = WritingPattern();
        pattern.CopyTo(machine.Ram.MachineBytes.Slice(0x080000, pattern.Length));

        WritingGuest().Write(machine.Ram.MachineBytes);
        world.Host.RunTicks(4 * Second);

        Check(world.Command("disk-eject", "0").Ok, "the RLE disk ejects", "the eject ran");

        // **The whole point of #253**: `Sync`/`Flush` re-encode an RLE stream from the media, so the file's
        // bytes are new — and the entry must still be the same entry, under the same name, at a name that is
        // the hash of what the file now holds.
        SpoolEntry listed = new SpoolStore(world.Folder).Entries.First(candidate => candidate.Readable);
        byte[] written = File.ReadAllBytes(listed.Path);
        bool reencoded = !written.AsSpan().SequenceEqual(msa);
        int differences = written.AsSpan().SequenceEqual(msa) ? 0 : msa.Zip(written).Count(pair => pair.First != pair.Second);

        Check(listed.Name == "rewritten.msa",
            "the entry keeps the name it was picked under, after the re-encode (#253)",
            $"the listing answers '{listed.Name}' at {listed.Handle}, the upload was 'rewritten.msa' at {entry.Handle}");

        Check(Path.GetFileNameWithoutExtension(listed.Path) == listed.Id && listed.Id == SpoolStore.Hash(written),
            "and the file is renamed to the hash of the bytes it now holds — the content address survives a write-back",
            $"{Path.GetFileName(listed.Path)} for {written.Length:N0} bytes hashing {SpoolStore.Hash(written)} "
            + $"(was {Path.GetFileName(entry.Path)}, {msa.Length:N0} bytes)");

        Check(reencoded && differences != 0,
            "the file really was re-encoded whole — this is the path an .st never takes",
            $"{differences:N0} byte(s) differ from the upload; {written.Length:N0} bytes against {msa.Length:N0}");

        // and the new file is still an .msa the loader reads, carrying the guest's sector
        LoadedImage reread = DiskImageLoader.Open(listed.Path);
        var track = reread.Media.GetTrack(0, 0);
        byte[] held = track is null ? [] : TrackAssembler.Payload(track, 1).ToArray();
        Check(held.AsSpan().SequenceEqual(pattern),
            "the re-encoded file is a legal .msa and holds the guest's bytes at track 0, side 0, sector 1",
            $"{held.Length} byte(s) read back, {held.Zip(pattern).Count(pair => pair.First != pair.Second)} differing from the pattern");

        Console.WriteLine();
    }

    /// <summary>
    /// One sector written through the real controller: the motor, drive A's side 0, the DMA's pointer at
    /// $080000, and an $A0 Write Sector for track 0 / sector 1. The same program writes both containers in
    /// this leg — what differs between an `.st` and an `.msa` is the store's write-back, not the guest's.
    /// </summary>
    static Guest WritingGuest() =>
        new Guest()
            .MoveB(0x07, 0xFF8800).MoveB(0xFF, 0xFF8802)     // PSG port A: the motor
            .MoveB(0x0E, 0xFF8800).MoveB(0xBD, 0xFF8802)     // port B: drive A, side 0 (bit 0 high is side 0)
            .MoveB(0x00, 0xFF860D)                            // the DMA pointer $080000
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0100, 0xFF8606)                          // FDCS, and the write direction
            .MoveW(0x0110, 0xFF8606)                          // the sector count register
            .MoveB(0x01, 0xFF8604)                            // one sector
            .MoveW(0x0102, 0xFF8606)                          // the FDC's track register
            .MoveB(0x00, 0xFF8604)
            .MoveW(0x0104, 0xFF8606)                          // the FDC's sector register
            .MoveB(0x01, 0xFF8604)                            // sector 1
            .MoveW(0x0100, 0xFF8606)                          // the command register
            .MoveB(0xA0, 0xFF8604)                            // Write Sector, 6-revolution spin-up
            .Stop();

    static byte[] WritingPattern()
    {
        var pattern = new byte[DataBytes];
        for (int index = 0; index < pattern.Length; index++)
        {
            pattern[index] = (byte)((index * 7) + 3);
        }

        return pattern;
    }

    // =========================================================================================
    // 5. No answer the seam can produce names the spool's path.
    // =========================================================================================
    static void NoPathIsNamed()
    {
        Console.WriteLine("The gate's last clause — no projection and no answer carries a host path");

        int leaked = Answers.Count(answer =>
            answer.Contains(_root, StringComparison.Ordinal) || answer.Contains("\"path\"", StringComparison.Ordinal));

        Check(leaked == 0,
            "every text answer the seam gave is free of the spool's directory and of a path member",
            $"{Answers.Count} answer(s), {leaked} carrying a path");

        if (leaked > 0)
        {
            foreach (string answer in Answers.Where(a => a.Contains(_root, StringComparison.Ordinal)).Take(3))
            {
                Console.WriteLine($"        {answer}");
            }
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // The world: one host, one spool, one seam — the same three objects the shell wires.
    // =========================================================================================
    sealed class World : IDisposable
    {
        public World(string folder)
        {
            Folder = folder;
            Spool = new SpoolStore(folder);
            Host = new MachineHost();
            Projections = new ProjectionSource(
                Host, new MachineIdentity("the-st 0.1", "1040 STE", "etos256uk.img"));
            Commands = new CommandSet(Host, Projections, Rom, Spool);
            Session = new SeamSession(Host, Projections, Commands, Spool);
            Host.PowerOn(Rom.Span, FrameMonitor.Colour);
        }

        /// <summary>A synthetic boot image: the vectors a started CPU needs, and nothing else.</summary>
        public static ReadOnlyMemory<byte> Rom { get; } = SyntheticRom();

        public string Folder { get; }

        public SpoolStore Spool { get; }

        public MachineHost Host { get; }

        public ProjectionSource Projections { get; }

        public CommandSet Commands { get; }

        public SeamSession Session { get; }

        /// <summary>One message in, every answer out — and each answer kept for the last leg.</summary>
        public SeamText[] Send(SeamText message)
        {
            WireMessage[] answers = [.. Session.Receive(WireMessage.Text(message))];
            var decoded = new List<SeamText>(answers.Length);
            foreach (WireMessage answer in answers)
            {
                string json = answer.TextOrThrow();
                Answers.Add(json);
                decoded.Add(SeamCodec.Decode(json));
            }

            return [.. decoded];
        }

        public SeamText Ask(string kind) => Send(new SeamText(SeamType.Projection, Id: 100, Kind: kind))[0];

        public SeamText Command(string name, string? argument) =>
            Send(new SeamText(SeamType.Command, Id: 101, Name: name, Argument: argument))[0];

        public SeamText Upload(int id, string name, int offset, int total, byte[] chunk) =>
            Send(new SeamText(
                SeamType.Upload,
                Id: id,
                Name: name,
                Offset: offset,
                Total: total,
                Data: Convert.ToBase64String(chunk)))[0];

        /// <summary>An upload of a whole image, chunk by chunk, answered by the entry it became.</summary>
        public SpoolEntry UploadWhole(byte[] image, string name)
        {
            int id = 900;
            SeamText? last = null;
            for (int offset = 0; offset < image.Length; offset += SpoolStore.ChunkBytes)
            {
                int count = Math.Min(SpoolStore.ChunkBytes, image.Length - offset);
                last = Upload(id, name, offset, image.Length, image.AsSpan(offset, count).ToArray());
            }

            if (last is not { Complete: true, Hash: not null })
            {
                throw new InvalidOperationException($"the upload did not complete: {last?.Error ?? "no answer"}");
            }

            Spool.Refresh();
            return Spool.Find(last.Hash) ?? throw new InvalidOperationException("the spool lost the entry it just wrote");
        }

        public void Dispose() => Host.Dispose();

        static byte[] SyntheticRom()
        {
            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP = $07F000
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC  = $000100
            return rom;
        }
    }

    /// <summary>A few <c>move</c>s and a <c>stop</c> at $100 — the same shape check-disk's bench uses.</summary>
    sealed class Guest
    {
        readonly List<ushort> _code = [];

        public Guest MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);                 // move.w #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Guest MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);                 // move.b #imm,(xxx).L
            _code.Add((ushort)(value & 0xFF));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Guest Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
            return this;
        }

        public void Write(Span<byte> ram)
        {
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }
        }
    }

    // =========================================================================================
    // The fixtures.
    // =========================================================================================

    static string Folder(string name)
    {
        string path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A <c>.st</c>: 80 × 2 × 9 sectors in logical order, each with its own pattern.</summary>
    static byte[] StLiteral()
    {
        var bytes = new byte[(long)80 * 2 * Sectors * DataBytes];
        int at = 0;
        for (int track = 0; track < 80; track++)
        {
            for (int side = 0; side < 2; side++)
            {
                for (int sector = 1; sector <= Sectors; sector++)
                {
                    for (int index = 0; index < DataBytes; index++)
                    {
                        bytes[at + index] = (byte)((track * 131) + (side * 61) + (sector * 17) + index);
                    }

                    at += DataBytes;
                }
            }
        }

        return bytes;
    }

    static JsonElement[] Entries(string? value)
    {
        if (value is null)
        {
            return [];
        }

        using JsonDocument document = JsonDocument.Parse(value);
        if (!document.RootElement.TryGetProperty("entries", out JsonElement entries))
        {
            return [];
        }

        return [.. entries.EnumerateArray().Select(entry => entry.Clone())];
    }

    static string Hex(byte[] bytes, int at) =>
        string.Join(' ', bytes.Skip(at).Take(8).Select(value => value.ToString("x2")));

    static JsonElement Drive(string? value, int index)
    {
        if (value is null)
        {
            return default;
        }

        using JsonDocument document = JsonDocument.Parse(value);
        if (!document.RootElement.TryGetProperty("drives", out JsonElement drives))
        {
            return default;
        }

        return drives.GetArrayLength() > index ? drives[index].Clone() : default;
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
