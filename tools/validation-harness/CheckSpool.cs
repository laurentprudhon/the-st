// ============================================================================================
// check-spool — #234 (`design/host-layer.md` §9): the store's directory, the upload across the
// seam, the two verbs, and the write-back that lands in the spool and nowhere else.
//
// Five things are under test, and four of them are the seam's:
//
//   1. the spool's identity — an upload is named by its content, so the same file twice is one
//      entry, and a file whose bytes identify as nothing is a listed row with the loader's sentence;
//   2. the upload — base64 chunks through `SeamSession.Receive`, bounded (an over-large total, an
//      out-of-order chunk and a completed id are refused with their sentences, never dropped);
//   2b. the door's bound — **the format the first chunk names decides it** (#267): a 1 848 556-byte
//      Pasti image spools and mounts, and a raw sector image past the geometry table is refused by
//      the geometry's own sentence, not a generic one;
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
using TheST.Emulator.Audio;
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
        DriftedName();
        InsertWhileOff();
        Upload();
        Bounds();
        TheTosImageInTheStore();
        Verbs();
        DiskAnytime();
        WriteBack();
        TheRleWriteBack();
        TheReadout();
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
    // 2b. The drifted name (#304): a file whose name is the hash of other bytes.
    // =========================================================================================
    static void DriftedName()
    {
        Console.WriteLine("The drifted name (#304) — a file whose name no longer names its bytes is renamed to the hash it holds");

        string folder = Folder("drifted");
        byte[] original = StLiteral();
        byte[] written = (byte[])original.Clone();
        written[^1] ^= 0xFF;                       // a guest wrote: the bytes moved, the name did not
        string oldId = SpoolStore.Hash(original);
        string newId = SpoolStore.Hash(written);

        File.WriteAllBytes(Path.Combine(folder, $"{oldId}.st"), written);
        File.WriteAllText(Path.Combine(folder, "spool.json"),
            $"{{\"format\":\"the-st/spool/1\",\"names\":{{\"{oldId}\":\"Rick Dangerous.st\"}}}}");

        var spool = new SpoolStore(folder);
        SpoolEntry? entry = spool.Entries.FirstOrDefault();

        Check(entry is not null && entry.Id == newId && entry.Name == "Rick Dangerous.st",
            "the listing adopts the drift: the entry's id is the hash of what the file holds, and the picked name follows it",
            entry is null ? "no entry" : $"id {entry.Id} against the content's {newId}, name '{entry.Name}'");

        Check(File.Exists(Path.Combine(folder, $"{newId}.st")) && !File.Exists(Path.Combine(folder, $"{oldId}.st")),
            "and the spool's file is renamed to the hash it holds — a name is the hash of its bytes, for every entry",
            string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)));

        var reopened = new SpoolStore(folder);
        SpoolEntry? again = reopened.Entries.FirstOrDefault();
        Check(again is not null && again.Id == newId && again.Name == "Rick Dangerous.st",
            "a second listing changes nothing — the repair is idempotent, and the name survives the restart",
            again is null ? "no entry" : $"{again.Name} ({again.Handle})");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2c. The mechanical insert (#310): a disk goes in with the machine on or off.
    // =========================================================================================
    static void InsertWhileOff()
    {
        Console.WriteLine("The mechanical insert (#310) — a disk goes into a socket machine off, and the next power on reads it");

        using var world = new World(Folder("insert-off"));
        byte[] image = StLiteral();
        SpoolEntry entry = world.UploadWhole(image, "booter.st");

        world.Command("power", "off");
        SeamText inserted = world.Command("disk-insert", $"0:{entry.Handle}");
        JsonElement pending = Drive(inserted.Value, 0);

        Check(inserted.Ok && pending.ValueKind == JsonValueKind.Object
              && pending.GetProperty("present").GetBoolean() && pending.GetProperty("pending").GetBoolean(),
            "`disk-insert` with the machine off is accepted — the medium is in the socket and `drive-views` says so",
            inserted.Error ?? $"present {pending.GetProperty("present")}, pending {pending.GetProperty("pending")}");

        SeamText listing = world.Ask("store");
        JsonElement row = Entries(listing.Value).FirstOrDefault();
        Check(row.ValueKind == JsonValueKind.Object
              && row.GetProperty("insertedIn").ValueKind == JsonValueKind.Number
              && row.GetProperty("insertedIn").GetInt32() == 0,
            "and the store's row names the drive that holds it, with no machine running",
            row.ValueKind == JsonValueKind.Object ? $"insertedIn {row.GetProperty("insertedIn")}" : "no row");

        world.Command("power", "on");
        JsonElement mounted = Drive(world.Ask("drive-views").Value, 0);
        Check(mounted.GetProperty("present").GetBoolean() && !mounted.GetProperty("pending").GetBoolean()
              && mounted.GetProperty("mediaVersion").GetInt64() > 0,
            "`power on` mounts it: the drive is present, no longer pending, and its media version has moved",
            $"present {mounted.GetProperty("present")}, pending {mounted.GetProperty("pending")}, " +
            $"mediaVersion {mounted.GetProperty("mediaVersion")}");

        SeamText ejected = world.Command("disk-eject", "0");
        SeamText insertOff = world.Command("disk-insert", $"1:{entry.Handle}");
        Check(ejected.Ok && insertOff.Ok,
            "and an eject, then an insert into the other socket, are both verbs a running machine answers",
            $"{ejected.Error ?? "ejected"} / {insertOff.Error ?? "inserted"}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The upload: base64 chunks through the seam, bounded and atomic.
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

        // A raw sector image carries no magic, so its bound is the geometry table's: 1 548 288 is the
        // largest row, and 1 600 000 bytes of `.st` matches none (#267's negative).
        SeamText tooLarge = world.Upload(3, "huge.st", 0, 1_600_000, new byte[DataBytes]);
        Check(tooLarge.Error is not null
              && tooLarge.Error.Contains("the geometry table's largest sector image", StringComparison.Ordinal),
            "a 1 600 000-byte raw sector image is refused by the geometry table's sentence — the bound is the format's",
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
    // 2b. The door's bound belongs to the format (#267): a real 1.85 MB Pasti image spools.
    // =========================================================================================
    static void Bounds()
    {
        Console.WriteLine("The door's bound — the format the first chunk names decides it (#267)");

        using var world = new World(Folder("bounds"));

        SeamText listing = world.Ask("store");
        long max = Number(listing.Value, "maxBytes");
        long st = Format(listing.Value, "st");
        long stx = Format(listing.Value, "stx");
        long msa = Format(listing.Value, "msa");
        long dim = Format(listing.Value, "dim");
        long stt = Format(listing.Value, "stt");
        long tos = Format(listing.Value, "tos");

        Check(st == 1_548_288 && stx == 3_147_664 && msa == 1_603_594 && dim == 1_603_616 && stt == 3_776_790
              && tos == 262_145 && max == 3_776_790,
            "the store projection answers each format's own largest legal file, and the outermost ceiling beside them",
            $"maxBytes {max}; st {st}, stx {stx}, msa {msa}, dim {dim}, stt {stt}, tos {tos}");

        // The owner's Lethal Xcess disk 1 is 1 848 556 bytes — a legal Pasti layout, bigger than any raw
        // image, and refused at 1 548 288 before #267.
        byte[] disk = StxLiteral(1_848_556);
        SpoolEntry entry = world.UploadWhole(disk, "Lethal_Xcess_Disk_1.STX");

        Check(entry.Bytes == disk.Length && entry.Format == "stx"
              && entry.Handle.EndsWith(".stx", StringComparison.Ordinal),
            "a 1 848 556-byte Pasti image spools — one raw number refused it before #267",
            $"{entry.Bytes:N0} bytes, handle {entry.Handle}");

        LoadedImage mounted = DiskImageLoader.Open(entry.Path);
        ImageGeometry geometry = mounted.Info.Geometry;
        Check(mounted.Info.Format == ImageFormat.Stx && geometry.Tracks == 84 && geometry.Sides == 2
              && geometry.SectorsPerTrack == 18,
            "and the spooled container mounts: the loader assembles the 84 × 2 × 18 track layout",
            $"{mounted.Info.Format}, {geometry.Tracks} × {geometry.Sides} × {geometry.SectorsPerTrack}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2c. The TOS 1.62 image in the store (#334): the same upload, recognised by its signature,
    //     listed by the operating-system selector (`images`) and never by the drive selectors.
    // =========================================================================================
    static void TheTosImageInTheStore()
    {
        Console.WriteLine("The TOS image in the store (#334) — the same upload, recognised by its signature, never a floppy");

        using var world = new World(Folder("tos-image"));

        byte[] image = TosLiteral();
        SpoolEntry entry = world.UploadWhole(image, "tos162uk.rom");

        Check(entry.Format == "tos" && entry.IsTos && entry.Handle.EndsWith(".tos", StringComparison.Ordinal)
              && entry.Name == "tos162uk.rom" && entry.Bytes == image.Length,
            "a 256 KiB upload that starts $60 $2E $01 $62 spools as a `tos` entry — the signature, not the name, decides",
            $"{entry.Handle}, {entry.Bytes:N0} B, format {entry.Format}, name '{entry.Name}'");

        SeamText store = world.Ask("store");
        Check(store.Value is not null && Entries(store.Value).Length == 0,
            "the `store` projection omits it — the drive selectors list disks only",
            store.Value is null ? "no value" : $"{Entries(store.Value).Length} entr{(Entries(store.Value).Length == 1 ? "y" : "ies")}");

        SeamText refused = world.Command("disk-insert", $"0:{entry.Handle}");
        Check(!refused.Ok && (refused.Error ?? "").Contains("TOS 1.62 image, not a disk", StringComparison.Ordinal),
            "`disk-insert` refuses it by name — a TOS image is the operating-system selector's, not a drive's",
            refused.Error ?? "accepted");

        // The 262 145-byte dump: a `tos` entry when it ends in the 0xFF rule 3 strips, refused otherwise.
        SpoolEntry dumped = world.UploadWhole(TosLiteral(trailing: true), "tos162fr.img");
        Check(dumped.Format == "tos" && dumped.IsTos && dumped.Bytes == 262_145,
            "the 262 145-byte dump ending in 0xFF is a `tos` entry too — the trim rule trims at the accept-list",
            $"{dumped.Handle}, {dumped.Bytes:N0} B");

        byte[] notTrimmed = TosLiteral(trailing: true);
        notTrimmed[^1] = 0x00;
        SeamText badDump = world.Upload(7, "tos162fr-bad.img", 0, notTrimmed.Length, notTrimmed);
        Check(badDump.Error is not null && badDump.Error.Contains("not a multiple of 512", StringComparison.Ordinal),
            "a 262 145-byte file not ending in 0xFF is not a TOS image by signature and the disk loader refuses it",
            badDump.Error ?? "accepted");

        // The door's bound belongs to the signature too: a TOS-headed upload over 262 145 is refused by name.
        byte[] head = new byte[DataBytes];
        head[0] = 0x60; head[1] = 0x2E; head[2] = 0x01; head[3] = 0x62;
        SeamText oversized = world.Upload(8, "huge.rom", 0, 300_000, head);
        Check(oversized.Error is not null && oversized.Error.Contains("a TOS 1.62 image is 262,144 bytes", StringComparison.Ordinal),
            "a TOS-headed upload over its format's bound is refused by the TOS sentence, not the geometry table's",
            oversized.Error ?? "not refused");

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
        JsonElement still = Entries(world.Ask("store").Value).FirstOrDefault();

        // #331: one file, one store is kept by the refusal, not by a move — the disk sits in drive 0
        // until the user ejects it from there; drive 1 names it and refuses.
        Check(bothDrives.Error is not null && bothDrives.Error.Contains("is in drive 0", StringComparison.Ordinal)
              && still.ValueKind == JsonValueKind.Object
              && still.GetProperty("insertedIn").ValueKind == JsonValueKind.Number
              && still.GetProperty("insertedIn").GetInt32() == 0
              && world.Host.StorePathOf(0) is not null && world.Host.StorePathOf(1) is null,
            "the same entry cannot sit in two drives at once — drive 1 refuses it by name and drive 0 keeps it (one file, one store, #331)",
            bothDrives.Error ?? "accepted twice");

        // The case's drive lamp (#268): `drive-views` carries `motorOn` — the field the page lights A's
        // lens from — and it is the same drive motion #255's detector turns into `motor-on`/`motor-off`.
        // Since #305/#306 that field is the **spindle** (`MO ∧ DS`, `design/disk-drive-model.md` §3), so the
        // fixture selects the drive as the board would and then raises the pin: one ask at each edge, lit
        // while the spindle turns and dark when it lets go.
        var machine = world.Host.Machine!;
        var detector = new DriveSoundDetector();
        DriveSoundEvent[] heard = new DriveSoundEvent[3];

        machine.Disk.Drive(0).Select(machine.Engine.MachineTime, selected: true);
        detector.Observe(0, Motion(machine, 0), heard);                    // the baseline: a disk in, stopped
        machine.Disk.Drive(0).Motor(machine.Engine.MachineTime, on: true);
        JsonElement spinning = Drive(world.Ask("drive-views").Value, 0);
        int onHeard = detector.Observe(0, Motion(machine, 0), heard);
        string onName = onHeard > 0 ? heard[0].Name : "silence";

        machine.Disk.Drive(0).Motor(machine.Engine.MachineTime, on: false);
        JsonElement stopped = Drive(world.Ask("drive-views").Value, 0);
        int offHeard = detector.Observe(0, Motion(machine, 0), heard);
        string offName = offHeard > 0 ? heard[0].Name : "silence";

        Check(spinning.GetProperty("motorOn").GetBoolean() && onName == "motor-on"
              && !stopped.GetProperty("motorOn").GetBoolean() && offName == "motor-off",
            "the lamp's input is lit in `drive-views` at the frame #255's detector hears `motor-on`, and dark at `motor-off`",
            $"on: projection motorOn {spinning.GetProperty("motorOn")}, detector '{onName}'; " +
            $"off: projection motorOn {stopped.GetProperty("motorOn")}, detector '{offName}'");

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
    // 3b. A disk goes in and out any time (#331): any machine state, any drive state — a disk
    //     sitting in the other drive waits for its own eject; `insertedIn` drops on the eject.
    // =========================================================================================
    static void DiskAnytime()
    {
        Console.WriteLine("A disk goes in and out any time (#331) — off, paused, running; empty, occupied or held by the other drive; mid-read and mid-write");

        byte[] image = StLiteral();

        foreach (string state in new[] { "off", "paused", "running" })
        {
            using var world = new World(Folder($"anytime-{state}"));
            SpoolEntry entry = world.UploadWhole(image, $"{state}.st");

            if (state == "off")
            {
                world.Command("power", "off");
            }
            else if (state == "paused")
            {
                world.Command("pause", null);
            }

            SeamText placed = world.Command("disk-insert", $"0:{entry.Handle}");
            SeamText other = world.Command("disk-insert", $"1:{entry.Handle}");
            string? views = world.Ask("drive-views").Value;
            JsonElement held = Entries(world.Ask("store").Value).FirstOrDefault();

            Check(placed.Ok
                  && other.Error is not null && other.Error.Contains("is in drive 0", StringComparison.Ordinal)
                  && Drive(views, 0).GetProperty("present").GetBoolean()
                  && !Drive(views, 1).GetProperty("present").GetBoolean()
                  && held.ValueKind == JsonValueKind.Object
                  && held.GetProperty("insertedIn").GetInt32() == 0
                  && world.Host.StorePathOf(0) is not null && world.Host.StorePathOf(1) is null,
                $"with the machine {state}: a disk inserts into A, and the other drive refuses the same disk by name — one file, one store (#331)",
                other.Error ?? $"drive 0 present {Drive(views, 0).GetProperty("present")}, drive 1 present {Drive(views, 1).GetProperty("present")}, insertedIn {held.GetProperty("insertedIn")}");

            SeamText ejected = world.Command("disk-eject", "0");
            JsonElement gone = Drive(ejected.Value, 0);
            JsonElement free = Entries(world.Ask("store").Value).FirstOrDefault();
            SeamText arrived = world.Command("disk-insert", $"1:{entry.Handle}");

            Check(ejected.Ok && !gone.GetProperty("present").GetBoolean()
                  && free.ValueKind == JsonValueKind.Object
                  && free.GetProperty("insertedIn").ValueKind == JsonValueKind.Null
                  && world.Host.StorePathOf(0) is null
                  && arrived.Ok && Drive(world.Ask("drive-views").Value, 1).GetProperty("present").GetBoolean(),
                $"with the machine {state}: `disk-eject 0` is accepted and frees the entry — the socket empties and B takes the disk next",
                ejected.Error ?? $"drive 0 present {gone.GetProperty("present")}, insertedIn {free.GetProperty("insertedIn")}, insert into B '{arrived.Error ?? "ok"}'");
        }

        // With the machine off, the projection's `insertedIn` follows insert -> refusal -> eject (S3).
        using (var off = new World(Folder("anytime-off-flips")))
        {
            SpoolEntry entry = off.UploadWhole(StLiteral(), "off-flips.st");
            off.Command("power", "off");

            off.Command("disk-insert", $"0:{entry.Handle}");
            int afterInsert = InsertedIn(off.Ask("store").Value, entry.Id);
            SeamText refused = off.Command("disk-insert", $"1:{entry.Handle}");
            int afterRefusal = InsertedIn(off.Ask("store").Value, entry.Id);
            SeamText ejected = off.Command("disk-eject", "0");
            int afterEject = InsertedIn(off.Ask("store").Value, entry.Id);

            Check(afterInsert == 0 && refused.Error is not null && afterRefusal == 0 && ejected.Ok && afterEject == -1,
                "with the machine off, `insertedIn` reads 0 on the insert, stays 0 through the other drive's refusal and drops to null on the eject (#331)",
                $"insert {afterInsert}, refused '{refused.Error ?? "no"}' left {afterRefusal}, eject {afterEject}");
        }

        // Trap 6: an occupied drive takes a different disk directly (replace + flush), and an empty
        // drive takes any handle — the select's whole list, not only an ejected disk.
        using (var occupied = new World(Folder("anytime-replace")))
        {
            SpoolEntry first = occupied.UploadWhole(StLiteral(), "first.st");
            byte[] otherImage = StLiteral();
            otherImage[DataBytes] ^= 0x5A;              // different bytes: a second entry
            SpoolEntry second = occupied.UploadWhole(otherImage, "second.st");

            SeamText emptyTakes = occupied.Command("disk-insert", $"0:{first.Handle}");
            SeamText replaced = occupied.Command("disk-insert", $"0:{second.Handle}");
            JsonElement[] rows = Entries(occupied.Ask("store").Value);
            JsonElement firstRow = rows.FirstOrDefault(row => row.GetProperty("id").GetString() == first.Id);
            JsonElement secondRow = rows.FirstOrDefault(row => row.GetProperty("id").GetString() == second.Id);
            JsonElement held = Drive(replaced.Value, 0);

            Check(emptyTakes.Ok && replaced.Ok
                  && held.GetProperty("present").GetBoolean()
                  && firstRow.ValueKind == JsonValueKind.Object
                  && firstRow.GetProperty("insertedIn").ValueKind == JsonValueKind.Null
                  && secondRow.ValueKind == JsonValueKind.Object
                  && secondRow.GetProperty("insertedIn").ValueKind == JsonValueKind.Number
                  && secondRow.GetProperty("insertedIn").GetInt32() == 0
                  && occupied.Host.StorePathOf(0) == second.Path,
                "an occupied drive accepts a different disk directly and an empty drive takes any handle — the held disk is flushed and released, the new one mounts (#331)",
                replaced.Error ?? $"present {held.GetProperty("present")}, first insertedIn {firstRow.GetProperty("insertedIn")}, "
                  + $"second insertedIn {secondRow.GetProperty("insertedIn")}, store path {occupied.Host.StorePathOf(0) ?? "none"}");
        }

        // An eject with the controller mid-write (#331): the disk is in the drive, the guest's $A0
        // Write Sector is still in its spin-up, and the seam takes the eject anyway. The socket
        // empties, the in-flight write is refused by the controller, and the spooled file is
        // untouched — no half-written sector, and the machine runs on.
        using (var world = new World(Folder("anytime-mid-write")))
        {
            SpoolEntry entry = world.UploadWhole(StLiteral(), "mid-write.st");
            world.Command("disk-insert", $"0:{entry.Handle}");

            var machine = world.Host.Machine!;
            byte[] pattern = WritingPattern();
            pattern.CopyTo(machine.Ram.MachineBytes.Slice(0x080000, pattern.Length));
            WritingGuest().Write(machine.Ram.MachineBytes);
            world.Host.RunTicks(Second / 2);                   // mid-command: the spin-up has not ended

            SeamText ejected = world.Command("disk-eject", "0");
            world.Host.RunTicks(4 * Second);                   // the controller finishes and fails it
            JsonElement gone = Drive(ejected.Value, 0);
            SpoolEntry listed = new SpoolStore(world.Folder).Entries.First(candidate => candidate.Readable);
            byte[] file = File.ReadAllBytes(listed.Path);
            bool written = file.Length >= pattern.Length && file.AsSpan(0, pattern.Length).SequenceEqual(pattern);

            Check(ejected.Ok && !gone.GetProperty("present").GetBoolean()
                  && listed.Name == "mid-write.st" && listed.Path == entry.Path && !written,
                "an eject while the controller is mid-write is accepted — the socket empties, the in-flight write is refused and the spooled file is untouched (#331)",
                ejected.Error ?? $"present {gone.GetProperty("present")}, name '{listed.Name}', file {Path.GetFileName(listed.Path)} (was {Path.GetFileName(entry.Path)}), written {written}");
        }

        // And mid-read: the same eject is taken while a Read Sector command is in its spin-up; the
        // socket empties and the machine keeps running.
        using (var world = new World(Folder("anytime-mid-read")))
        {
            SpoolEntry entry = world.UploadWhole(StLiteral(), "mid-read.st");
            world.Command("disk-insert", $"0:{entry.Handle}");

            var machine = world.Host.Machine!;
            ReadingGuest().Write(machine.Ram.MachineBytes);
            world.Host.RunTicks(Second / 2);

            SeamText ejected = world.Command("disk-eject", "0");
            world.Host.RunTicks(4 * Second);
            JsonElement gone = Drive(ejected.Value, 0);
            using JsonDocument statusDocument = JsonDocument.Parse(world.Ask("status").Value!);
            JsonElement status = statusDocument.RootElement;

            Check(ejected.Ok && !gone.GetProperty("present").GetBoolean()
                  && status.GetProperty("power").GetString() == "on",
                "an eject while the controller is mid-read is accepted — the socket empties and the machine keeps running (#331)",
                ejected.Error ?? $"present {gone.GetProperty("present")}, power {status.GetProperty("power").GetString()}");
        }

        Console.WriteLine();
    }

    /// <summary>One entry's `insertedIn` in a store projection: the drive, or −1 for null/absent.</summary>
    static int InsertedIn(string? value, string id)
    {
        JsonElement row = Entries(value).FirstOrDefault(candidate =>
            candidate.ValueKind == JsonValueKind.Object
            && candidate.TryGetProperty("id", out JsonElement handle)
            && handle.GetString() == id);

        if (row.ValueKind != JsonValueKind.Object
            || !row.TryGetProperty("insertedIn", out JsonElement inserted)
            || inserted.ValueKind != JsonValueKind.Number)
        {
            return -1;
        }

        return inserted.GetInt32();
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
            .MoveW(0x01, 0xFF8604)                            // one sector
            .MoveW(0x0102, 0xFF8606)                          // the FDC's track register
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0104, 0xFF8606)                          // the FDC's sector register
            .MoveW(0x01, 0xFF8604)                            // sector 1
            .MoveW(0x0100, 0xFF8606)                          // the command register
            .MoveW(0xA0, 0xFF8604)                            // Write Sector, 6-revolution spin-up
            .Stop();

    /// <summary>
    /// One sector read through the real controller: the motor, drive A's side 0, the DMA's pointer at
    /// $080000, and an $80 Read Sector for track 0 / sector 1 — the mid-read eject's command.
    /// </summary>
    static Guest ReadingGuest() =>
        new Guest()
            .MoveB(0x07, 0xFF8800).MoveB(0xFF, 0xFF8802)     // PSG port A: the motor
            .MoveB(0x0E, 0xFF8800).MoveB(0xBD, 0xFF8802)     // port B: drive A, side 0
            .MoveB(0x00, 0xFF860D)                            // the DMA pointer $080000
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0100, 0xFF8606)                          // FDCS: the read direction
            .MoveW(0x0110, 0xFF8606)                          // the sector count register
            .MoveW(0x01, 0xFF8604)                            // one sector
            .MoveW(0x0102, 0xFF8606)                          // the FDC's track register
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0104, 0xFF8606)                          // the FDC's sector register
            .MoveW(0x01, 0xFF8604)                            // sector 1
            .MoveW(0x0100, 0xFF8606)                          // the command register
            .MoveW(0x80, 0xFF8604)                            // Read Sector, 6-revolution spin-up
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
    // 4b. The drive's live readout (#319): the sector under the head and the latched last action.
    // =========================================================================================
    static void TheReadout()
    {
        Console.WriteLine("The readout — the sector under the head and the action latched for one revolution");

        using var world = new World(Folder("readout"));
        SpoolEntry entry = world.UploadWhole(StLiteral(), "readout.st");
        world.Command("disk-insert", $"0:{entry.Handle}");

        var machine = world.Host.Machine!;
        var drive = machine.Disk.Drive(0);
        new Guest().Stop().Write(machine.Ram.MachineBytes);

        long now = machine.Engine.MachineTime;
        drive.Select(now, selected: true);
        drive.Motor(now, on: true);

        // Spin up, then land the head in sector 4's data field: the byte instant is arithmetic on the index.
        world.Host.RunTicks(DiskDrive.ReadyTicks + DiskLayout.RevolutionTicks / 2);
        now = machine.Engine.MachineTime;
        int inSector = DiskLayout.SectorOffset(4) + DiskLayout.DataMarkOffsetInSector + 100;
        long atSector = drive.NextInstantOf(inSector, now);
        world.Host.RunTicks(atSector - now);
        now = machine.Engine.MachineTime;

        JsonElement resting = Drive(world.Ask("drive-views").Value, 0);
        int sampleSector = drive.Snapshot(now).SectorUnderHead;
        int projectedSector = resting.GetProperty("sector").GetInt32();
        Check(projectedSector == sampleSector && projectedSector > 0,
            "`drive-views` carries the sector under the head — the projection's own sample agrees",
            $"sector {projectedSector}, sample {sampleSector} at track {resting.GetProperty("track").GetInt32()}, byte offset {inSector}");

        // The step opens the latch: both the instant and the latched word name `seek`, and the track moved.
        long stepAt = machine.Engine.MachineTime;
        drive.Direction(stepAt, outwards: false);
        drive.Step(stepAt);
        JsonElement stepped = Drive(world.Ask("drive-views").Value, 0);
        Check(stepped.GetProperty("track").GetInt32() == 1
              && stepped.GetProperty("activity").GetString() == "seek"
              && stepped.GetProperty("latchedActivity").GetString() == "seek",
            "a step changes the track and both the instant and the latch name `seek`",
            $"track {stepped.GetProperty("track").GetInt32()}, activity {stepped.GetProperty("activity").GetString()}, latchedActivity {stepped.GetProperty("latchedActivity").GetString()}");

        // Past the 15 ms settle but inside one revolution: the instantaneous word is `idle`, the latch holds.
        world.Host.RunTicks(DiskDrive.SettleTicks + 100_000);
        JsonElement held = Drive(world.Ask("drive-views").Value, 0);
        Check(held.GetProperty("activity").GetString() == "idle"
              && held.GetProperty("latchedActivity").GetString() == "seek",
            "after the settle the instant reads `idle` while the latch still names the action — the detector's field is untouched",
            $"activity {held.GetProperty("activity").GetString()}, latchedActivity {held.GetProperty("latchedActivity").GetString()}");

        // Past one revolution: the window is over, with no next action.
        world.Host.RunTicks(DiskLayout.RevolutionTicks);
        JsonElement expired = Drive(world.Ask("drive-views").Value, 0);
        Check(expired.GetProperty("latchedActivity").GetString() == "idle",
            "one revolution later the latch has expired to `idle` — the fixed window is one revolution",
            $"latchedActivity {expired.GetProperty("latchedActivity").GetString()}");

        // A new action before the window closes is the other half of "whichever comes first": it resets the latch.
        long again = machine.Engine.MachineTime;
        drive.Step(again);
        JsonElement second = Drive(world.Ask("drive-views").Value, 0);
        Check(second.GetProperty("track").GetInt32() == 2
              && second.GetProperty("latchedActivity").GetString() == "seek",
            "a second action refreshes the latch — the next action wins over the window just as the window wins over an old one",
            $"track {second.GetProperty("track").GetInt32()}, latchedActivity {second.GetProperty("latchedActivity").GetString()}");

        // And the spindle stopping ends it at once: `idle` once the motor spins down.
        drive.Motor(machine.Engine.MachineTime, on: false);
        JsonElement stopped = Drive(world.Ask("drive-views").Value, 0);
        Check(!stopped.GetProperty("motorOn").GetBoolean()
              && stopped.GetProperty("latchedActivity").GetString() == "idle",
            "with the motor off the latch reads `idle` at once — the readout never names an action of a stopped spindle",
            $"motorOn {stopped.GetProperty("motorOn").GetBoolean()}, latchedActivity {stopped.GetProperty("latchedActivity").GetString()}");

        // With no machine there is no part: the machine-off branch writes sector 0 beside activity `off`.
        using var offHost = new MachineHost();
        var offProjections = new ProjectionSource(offHost, new MachineIdentity("the-st 0.1", "1040 STE", "readout.st"));
        JsonElement off = Drive(offProjections.DriveViewsJson(), 0);
        Check(off.GetProperty("sector").GetInt32() == 0
              && off.GetProperty("activity").GetString() == "off"
              && off.GetProperty("latchedActivity").GetString() == "off",
            "with the machine off the branch carries sector 0 beside activity and latchedActivity `off`",
            $"sector {off.GetProperty("sector").GetInt32()}, activity {off.GetProperty("activity").GetString()}, latchedActivity {off.GetProperty("latchedActivity").GetString()}");

        Console.WriteLine();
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

        int _uploadId = 900;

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
            int id = _uploadId++;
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

    /// <summary>
    /// A synthetic TOS 1.62 image (#334): 256 KiB, the header's <c>$60 $2E $01 $62</c>, a PAL country
    /// code (1) at <c>$1D</c>, zeros elsewhere — and with <paramref name="trailing"/> one extra trailing
    /// <c>0xFF</c>, the 262 145-byte dump rule 3 trims.
    /// </summary>
    static byte[] TosLiteral(bool trailing = false)
    {
        var bytes = new byte[262_144 + (trailing ? 1 : 0)];
        bytes[0] = 0x60; bytes[1] = 0x2E; bytes[2] = 0x01; bytes[3] = 0x62;
        bytes[0x1D] = 1;
        if (trailing)
        {
            bytes[^1] = 0xFF;
        }

        return bytes;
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

    /// <summary>
    /// A <c>.stx</c> of exactly <paramref name="bytes"/>: 84 tracks × 2 sides, 18 sectors a track, in
    /// Pasti's <b>simple</b> shape — a 16-byte record header then the sectors' payloads, no descriptors —
    /// with the file's slack inside the records' declared sizes. A legal layout the reader assembles
    /// (#267's own trap: a header over zeros is accepted and would grade nothing).
    /// </summary>
    static byte[] StxLiteral(long bytes)
    {
        const int Tracks = 84;
        const int Sides = 2;
        const int Spt = 18;
        const int Records = Tracks * Sides;
        const int RecordBase = 16 + (Spt * DataBytes);

        long slack = bytes - (16 + ((long)Records * RecordBase));
        if (slack < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes),
                $"a {bytes:N0}-byte .stx is shorter than its own {Records} records ({16 + ((long)Records * RecordBase):N0})");
        }

        var file = new byte[bytes];
        "RSY\0"u8.CopyTo(file);
        file[4] = 3;                                   // version 3, the only one the reader takes
        file[6] = (byte)'t';                           // the imaging tool
        file[10] = (byte)Records;                      // the track count
        file[11] = 2;                                  // the revision

        int at = 16;
        for (int index = 0; index < Records; index++)
        {
            int extra = (int)(slack / (Records - index));   // the slack, spread over the records
            slack -= extra;

            int track = index / Sides;
            int side = index % Sides;
            int size = RecordBase + extra;

            Put32(file, at, (uint)size);                    // the record's declared size
            Put32(file, at + 4, 0);                         // no fuzzy mask
            Put16(file, at + 8, Spt);                       // sectors a track
            Put16(file, at + 10, 0);                        // flags: a simple track, no image
            Put16(file, at + 12, DiskFormat.HighDensityLength);
            file[at + 14] = (byte)(track | (side << 7));    // the track number and the side bit
            file[at + 15] = 0;                              // the record type

            int data = at + 16;
            for (int sector = 1; sector <= Spt; sector++)
            {
                for (int byteIndex = 0; byteIndex < DataBytes; byteIndex++)
                {
                    file[data + ((sector - 1) * DataBytes) + byteIndex] =
                        (byte)((track * 37) + (side * 11) + (sector * 7) + byteIndex);
                }
            }

            at += size;
        }

        return file;
    }

    static void Put32(byte[] bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    static void Put16(byte[] bytes, int at, int value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
    }

    /// <summary>One number of the store projection's answer, or -1 when it is absent.</summary>
    static long Number(string? value, string member)
    {
        if (value is null)
        {
            return -1;
        }

        using JsonDocument document = JsonDocument.Parse(value);
        return document.RootElement.TryGetProperty(member, out JsonElement element)
               && element.ValueKind == JsonValueKind.Number
            ? element.GetInt64()
            : -1;
    }

    /// <summary>One format's bound in the store projection's <c>byFormat</c> table, or -1 when absent.</summary>
    static long Format(string? value, string format)
    {
        if (value is null)
        {
            return -1;
        }

        using JsonDocument document = JsonDocument.Parse(value);
        return document.RootElement.TryGetProperty("byFormat", out JsonElement table)
               && table.TryGetProperty(format, out JsonElement element)
               && element.ValueKind == JsonValueKind.Number
            ? element.GetInt64()
            : -1;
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

    /// <summary>The drive motion the host publishes — the three fields the detector and the projection both read.</summary>
    static DriveMotion Motion(TheST.Machine.Machine machine, int index)
    {
        var view = machine.Disk.Drive(index).View(machine.Engine.MachineTime);
        return new DriveMotion(view.Snapshot.Present, view.Snapshot.MotorOn, view.Snapshot.Track);
    }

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
