#if DEBUG
// ============================================================================================
// check-boot-image — #295: the page's operating-system selector — the list, the three refusals, and
// the one witness that separates a selector from a label
//
// The page chooses its tube at power-on and now its operating system too. Four images are offered —
// EmuTOS and TOS 1.62, each in UK and FR — and they are not alike: EmuTOS is in the tree under its
// packaging's manifest, TOS 1.62 is the owner's own file under the accept-list (ADR 0010 §4). Three
// things are under test, and the third is the ticket's reason to exist:
//
//   1. the list      `BootImageCatalogue.Describe` answers four entries in the page's order, each with
//                    its OS, version and language, and an entry it cannot vouch for carries the sentence
//                    that says why — never a silence and never a missing option;
//   2. the refusals  the verb is a start-up input (refused while the machine is on, in the tube's own
//                    voice), an unknown id is refused by name, and an unverified id is refused with its
//                    reason: three different mistakes, three different sentences;
//   3. the machine   **the bytes reach the machine.** `boot-image` then `power on` and the ROM window at
//                    `$E00000` holds the chosen file's own bytes — the FR image differs from the UK one
//                    there — and a warm `reset` keeps them, because reset is not an image change.
//
// The desktop frames (759 on TOS, 789 on EmuTOS) are `scripts/tos162-check.sh`'s and G5/G6's: this row
// grades the selector, and it reads the ROM's bytes rather than a boot, so it costs seconds and not a
// minute. Without `--tos-dir` the TOS half is a documented skip and the EmuTOS half still runs.
// ============================================================================================

using System.Security.Cryptography;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;

namespace TheST.Harness;

internal static class BootImageChecks
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;

        string image = DefaultImage;
        string? tosDirectory = null;
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--image":
                    image = args[++index];
                    break;
                case "--tos-dir":
                    tosDirectory = args[++index];
                    break;
            }
        }

        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-boot-image: no image at {image}");
            return 1;
        }

        Console.WriteLine("check-boot-image — #295: the operating system's selector — the list, the three refusals, the bytes in the ROM");
        Console.WriteLine();

        TheList(image, tosDirectory);
        TheRefusals(image, tosDirectory);
        TheImageReachesTheMachine(image, tosDirectory);
        TheStoresTosImage(image);

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "boot-image PASS — four entries with their reasons, three refusals in the seam's own voice, and the chosen bytes in the ROM window"
            : $"boot-image FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the list -------------------------------------------------------------------------------

    static void TheList(string image, string? tosDirectory)
    {
        Console.WriteLine("the list — four images in the page's order, each with its OS, its language and its reason");

        BootImageCatalogue catalogue = BootImageCatalogue.Describe(image, tosDirectory);
        string ids = string.Join(", ", catalogue.Images.Select(entry => entry.Id));

        Check(catalogue.Images.Length == 4, "four entries — the two languages of each operating system",
            $"{catalogue.Images.Length}: {ids}");

        Check(ids == "emutos-uk, emutos-fr, tos162-uk, tos162-fr",
            "in the page's order, and every id is the seam's own (`emutos-uk` … `tos162-fr`)", ids);

        Check(catalogue.Images[0].Os == "EmuTOS" && catalogue.Images[0].Version == "1.4"
              && catalogue.Images[0].Language == "English (UK)",
            "EmuTOS's entry names the manifest's version and language, not the file name",
            $"{catalogue.Images[0].Os} {catalogue.Images[0].Version} · {catalogue.Images[0].Language}");

        Check(catalogue.Images[1].Language == "French", "its French neighbour is `French`",
            catalogue.Images[1].Language);

        Check(catalogue.Current?.Id == "emutos-uk",
            "`current` is the image the shell was started with — the machine's own, not the first in the list",
            catalogue.Current?.Id ?? "none");

        Check(catalogue.Images[0].Available && catalogue.Images[1].Available && catalogue.Images[0].Reason is null,
            "the tree's two EmuTOS images verify against the manifest beside them",
            catalogue.Images[0].Reason ?? "both available");

        // The reason, when the shell has no directory: the entry must still be there.
        BootImageCatalogue without = BootImageCatalogue.Describe(image, null);
        Check(!without.Images[2].Available && !without.Images[3].Available
              && without.Images[2].Reason?.Contains("--tos-dir", StringComparison.Ordinal) == true,
            "with no --tos-dir the two TOS entries are listed and say `--tos-dir` — an option that vanished would read as a missing feature",
            without.Images[2].Reason ?? "available");

        if (tosDirectory is null)
        {
            Console.WriteLine("   ok    skipped: no --tos-dir — the TOS entries' availability is true only where the owner's own files are");
        }
        else
        {
            Check(catalogue.Images[2].Available && catalogue.Images[3].Available,
                "with --tos-dir both TOS 1.62 images verify against the accept-list",
                $"{catalogue.Images[2].Reason ?? catalogue.Images[2].File} · {catalogue.Images[3].Reason ?? catalogue.Images[3].File}");

            Check(catalogue.Images[2].Os == "TOS" && catalogue.Images[2].Version == "1.62",
                "their entries name TOS 1.62 — the version the accept-list's entry carries",
                $"{catalogue.Images[2].Os} {catalogue.Images[2].Version} · {catalogue.Images[2].Language}");
        }

        // The page parses this shape, so the shape is the row's.
        string json = new ProjectionSource(new MachineHost(), new MachineIdentity("the-st 0.1", "1040 STE", "x"))
        {
            BootImages = catalogue
        }.Answer("images") ?? "null";

        using JsonDocument parsed = JsonDocument.Parse(json);
        JsonElement first = parsed.RootElement.GetProperty("images")[0];
        string[] fields = [.. first.EnumerateObject().Select(field => field.Name)];

        Check(fields.SequenceEqual(["id", "os", "version", "language", "available", "reason"]),
            "the `images` projection carries exactly the six fields the page reads, and `current` beside them",
            $"{string.Join(", ", fields)} · current {(parsed.RootElement.TryGetProperty("current", out JsonElement current) ? current.ToString() : "missing")}");
    }

    // ---- 2. the three refusals ---------------------------------------------------------------------

    static void TheRefusals(string image, string? tosDirectory)
    {
        Console.WriteLine();
        Console.WriteLine("the refusals — a start-up input, an unknown id, an unverified file: three sentences, never one");

        byte[] rom = File.ReadAllBytes(image);
        BootImageCatalogue catalogue = BootImageCatalogue.Describe(image, tosDirectory);

        using var host = new MachineHost();
        var projections = new ProjectionSource(host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
        var commands = new CommandSet(host, projections, rom, null, catalogue);

        // #431: the thirteen of the host layer plus the debugger's five (§8 of the toolchain design).
        Check(CommandSet.Names.Contains("boot-image") && CommandSet.Names.Contains("debug-break") &&
              CommandSet.Names.Length == 18,
            "the seam's own command list carries `boot-image`, beside the tube, and the five debug verbs",
            $"{CommandSet.Names.Length} names: {string.Join(", ", CommandSet.Names)}");

        CommandResult unknown = commands.Run("boot-image", "cpm");
        Check(!unknown.Ok && (unknown.Error ?? "").Contains("is not one of the seam's images", StringComparison.Ordinal),
            "an unknown id is refused by name, and the refusal lists the ids that exist",
            unknown.Error ?? "accepted");

        CommandResult accepted = commands.Run("boot-image", "emutos-fr");
        Check(accepted.Ok && catalogue.Current?.Id == "emutos-fr",
            "a verified id is taken while the machine is off, and the catalogue's `current` follows it",
            catalogue.Current?.Id ?? "none");

        commands.Run("power", "on");
        CommandResult whileOn = commands.Run("boot-image", "emutos-uk");
        Check(!whileOn.Ok && (whileOn.Error ?? "").Contains("a start-up input", StringComparison.Ordinal)
              && (whileOn.Error ?? "").Contains("the machine is off", StringComparison.Ordinal),
            "while the machine is on the verb is refused as a start-up input — the tube's own rule (#260)",
            whileOn.Error ?? "accepted");

        Check(catalogue.Current?.Id == "emutos-fr",
            "and the refusal changed nothing: the machine keeps the image it booted",
            catalogue.Current?.Id ?? "none");

        commands.Run("power", "off");

        // A directory of one file the accept-list cannot identify: the entry exists, and says why.
        string fixture = Path.Combine(Path.GetTempPath(), "the-st-boot-image-" + Environment.ProcessId);
        Directory.CreateDirectory(fixture);
        try
        {
            File.WriteAllBytes(Path.Combine(fixture, "tos162uk.rom"), new byte[200_000]);
            BootImageCatalogue refused = BootImageCatalogue.Describe(image, fixture);

            Check(!refused.Images[2].Available
                  && refused.Images[2].Reason?.Contains("200,000 bytes", StringComparison.Ordinal) == true,
                "an unverified TOS dump is listed with the accept-list's own sentence (its size, here)",
                refused.Images[2].Reason ?? "available");

            using var otherHost = new MachineHost();
            var otherProjections = new ProjectionSource(otherHost, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
            var otherCommands = new CommandSet(otherHost, otherProjections, rom, null, refused);
            CommandResult unavailable = otherCommands.Run("boot-image", "tos162-uk");

            Check(!unavailable.Ok && (unavailable.Error ?? "").Contains("is not available", StringComparison.Ordinal)
                  && (unavailable.Error ?? "").Contains("200,000 bytes", StringComparison.Ordinal),
                "and the verb refuses it with that reason, not with a generic `no`",
                unavailable.Error ?? "accepted");
        }
        finally
        {
            try
            {
                Directory.Delete(fixture, recursive: true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // a fixture left behind is the temp directory's problem, not the row's
            }
        }
    }

    // ---- 3. the bytes reach the machine ------------------------------------------------------------

    static void TheImageReachesTheMachine(string image, string? tosDirectory)
    {
        Console.WriteLine();
        Console.WriteLine("the machine — the chosen file's bytes in the machine's own ROM store, and a warm reset that keeps them");

        byte[] booted = File.ReadAllBytes(image);
        BootImageCatalogue catalogue = BootImageCatalogue.Describe(image, tosDirectory);

        using var host = new MachineHost();
        var projections = new ProjectionSource(host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
        var commands = new CommandSet(host, projections, booted, null, catalogue);

        // The witness is the machine's ROM store and not `PeekByte`: that one reads **RAM** only
        // (`Ram.MachineBytes[address & 0xFFFFF]`, Machine.cs:191), so at `$E00000` it answers the boot's
        // own shadow — measured `602e0206 00e00030 00e00664…` where the file has `…00000000 0084c4` — and
        // zeroes from `$E04000` up. `Machine.Rom` is what `PowerOn` loaded, which is exactly the claim
        // this row grades.
        byte[] french = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(image) ?? ".", "etos256fr.img"));

        commands.Run("boot-image", "emutos-fr");
        commands.Run("power", "on");
        host.RunTicks(host.FrameTicks);

        (bool same, int at) = SameRom(host.Machine!, french);
        Check(same,
            "after `boot-image emutos-fr` and `power on` the machine's ROM holds the French file — every byte of it",
            same ? $"{french.Length:N0} bytes identical" : $"first difference at ${0xE00000 + at:X6}: {Hex(host.Machine!.Rom.MachineBytes.Slice(at, 8).ToArray(), 0, 8)} against {Hex(french, at, 8)}");

        Check(!SameRom(host.Machine!, booted).Same,
            "and it is not the UK image it was started with — the selector moved the bytes, not only the label",
            $"the UK image differs at ${0xE00000 + SameRom(host.Machine!, booted).At:X6}");

        Check(projections.Identity.Os == "EmuTOS" && projections.Identity.Language == "French"
              && projections.Identity.Image == "etos256fr.img",
            "the identity cells name the chosen image, so the status bar cannot disagree with the ROM",
            $"{projections.Identity.Os} {projections.Identity.OsVersion} · {projections.Identity.Language} · {projections.Identity.Image}");

        host.Reset();
        host.RunTicks(host.FrameTicks);
        Check(SameRom(host.Machine!, french).Same,
            "a warm reset stays on the image the machine booted — reset is not an image change",
            $"the ROM still holds the French file after the reset");
        commands.Run("power", "off");

        if (tosDirectory is null)
        {
            Console.WriteLine("   ok    skipped: no --tos-dir — the TOS half is the same code path on the owner's own file");
            return;
        }

        commands.Run("boot-image", "tos162-uk");
        commands.Run("power", "on");
        host.RunTicks(host.FrameTicks);

        BootImage tos = catalogue.Images[2];
        (bool held, int differs) = SameRom(host.Machine!, tos.Bytes!);
        Check(held && host.Machine!.Rom.MachineBytes[0] == 0x60 && host.Machine.Rom.MachineBytes[1] == 0x2E
              && host.Machine.Rom.MachineBytes[2] == 0x01 && host.Machine.Rom.MachineBytes[3] == 0x62,
            "the TOS 1.62 entry boots its own image — $602E0162 at the ROM's first word, every byte of the file",
            held ? $"{tos.File}: {tos.Bytes!.Length:N0} bytes identical" : $"first difference at ${0xE00000 + differs:X6}");

        Check(projections.Identity.Os == "TOS" && projections.Identity.OsVersion == "1.62",
            "and the identity cells say TOS 1.62 while the ROM says so",
            $"{projections.Identity.Os} {projections.Identity.OsVersion} · {projections.Identity.Language}");
    }

    // ---- 4. the store's TOS image (#334): uploaded like a disk, listed in the selector, verified by the accept-list ----

    static void TheStoresTosImage(string image)
    {
        Console.WriteLine();
        Console.WriteLine("the store's TOS image (#334) — a file uploaded into the spool is the selector's entry, verified at every ask");

        string root = Path.Combine(Path.GetTempPath(), "the-st-boot-image-store-" + Environment.ProcessId);
        Directory.CreateDirectory(root);
        try
        {
            byte[] synthetic = SyntheticTos();
            string digest = Convert.ToHexString(SHA256.HashData(synthetic)).ToLowerInvariant();
            string accepted = Path.Combine(root, "accepted.json");
            File.WriteAllText(accepted,
                "{\"accepted\": {\"1.62-uk-synthetic\": {\"sha256\": \"" + digest
                + "\", \"language\": \"United Kingdom\", \"provenance\": \"synthetic\"}}}");

            string spoolDirectory = Path.Combine(root, "spool");
            var spool = new SpoolStore(spoolDirectory);
            BootImageCatalogue catalogue = BootImageCatalogue.Describe(image, null, accepted, spool);

            Check(!catalogue.Images[2].Available
                  && catalogue.Images[2].Reason?.Contains("no TOS 1.62 image is in the store", StringComparison.Ordinal) == true,
                "an empty store lists the TOS entries unavailable, and says the store is where a TOS image goes",
                catalogue.Images[2].Reason ?? "available");

            SpoolEntry? entry = spool.Commit("tos162uk.rom", synthetic, out string? error);
            Check(entry is { IsTos: true, Format: "tos" } && entry.Name == "tos162uk.rom",
                "the upload's signature check spools the TOS image as a `tos` entry under the picked name",
                entry is null ? error ?? "refused" : $"{entry.Handle}, {entry.Bytes:N0} B, '{entry.Name}'");

            // The `images` projection re-reads the store at every ask: the upload lands without a rebuild.
            using var host = new MachineHost();
            var projections = new ProjectionSource(host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)))
            {
                BootImages = catalogue
            };
            string json = projections.Answer("images") ?? "null";
            using JsonDocument parsed = JsonDocument.Parse(json);
            JsonElement uk = parsed.RootElement.GetProperty("images")[2];
            Check(uk.GetProperty("id").GetString() == "tos162-uk" && uk.GetProperty("available").GetBoolean()
                  && uk.GetProperty("language").GetString() == "United Kingdom",
                "the `images` projection lists it in the TOS 1.62 UK slot, in the accept-list's own language",
                $"{uk.GetProperty("id").GetString()} available {uk.GetProperty("available").GetBoolean()}, language '{uk.GetProperty("language").GetString()}'");

            byte[]? stored = catalogue.Images[2].Bytes;
            Check(stored is not null && stored.AsSpan().SequenceEqual(synthetic),
                "the entry carries the stored file's bytes, every byte of them — what `boot-image` hands the machine",
                stored is null ? "no bytes" : $"{stored.Length:N0} bytes identical");

            var commands = new CommandSet(host, projections, File.ReadAllBytes(image), spool, catalogue);
            CommandResult chosen = commands.Run("boot-image", "tos162-uk");
            CommandResult powered = commands.Run("power", "on");
            (bool same, int at) = SameRom(host.Machine!, synthetic);
            Check(chosen.Ok && powered.Ok && same && projections.Identity.Os == "TOS",
                "`boot-image tos162-uk` then `power on` puts the stored image in the machine's ROM store",
                same ? $"{synthetic.Length:N0} bytes identical, identity {projections.Identity.Os} {projections.Identity.OsVersion}"
                     : chosen.Error ?? powered.Error ?? $"first difference at ${0xE00000 + at:X6}");
            commands.Run("power", "off");

            // A store whose file the accept-list does not carry: listed unavailable, with the file's name in the
            // sentence and never the spool's path (ADR 0016).
            string refusing = Path.Combine(root, "refusing.json");
            File.WriteAllText(refusing, """{"accepted": {}}""");
            BootImageCatalogue other = BootImageCatalogue.Describe(image, null, refusing, spool);
            string? reason = other.Images[2].Reason;
            Check(!other.Images[2].Available && reason?.Contains("not on the accept-list", StringComparison.Ordinal) == true
                  && reason.Contains("tos162uk.rom", StringComparison.Ordinal)
                  && !reason.Contains(spoolDirectory, StringComparison.Ordinal),
                "an image the accept-list refuses is listed unavailable with its sentence, naming the file and never the spool path",
                reason ?? "available");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // a fixture left behind is the temp directory's problem, not the row's
            }
        }
    }

    /// <summary>
    /// A synthetic TOS 1.62 image: 256 KiB, the header's <c>$60 $2E $01 $62</c>, a PAL country code (1)
    /// at <c>$1D</c>, and a pattern past the header so "the bytes reach the ROM" compares real content.
    /// </summary>
    static byte[] SyntheticTos()
    {
        var bytes = new byte[262_144];
        bytes[0] = 0x60; bytes[1] = 0x2E; bytes[2] = 0x01; bytes[3] = 0x62;
        bytes[0x1D] = 1;
        for (int at = 0x40; at < bytes.Length; at++)
        {
            bytes[at] = (byte)((at * 31) ^ (at >> 8));
        }

        return bytes;
    }

    /// <summary>Whether the machine's ROM store holds this file, and where the first difference is.</summary>
    static (bool Same, int At) SameRom(TheST.Machine.Machine machine, byte[] image)
    {
        Span<byte> rom = machine.Rom.MachineBytes;
        int shared = Math.Min(rom.Length, image.Length);
        for (int offset = 0; offset < shared; offset++)
        {
            if (rom[offset] != image[offset])
            {
                return (false, offset);
            }
        }

        return (true, 0);
    }

    /// <summary>The first offset at or after <paramref name="from"/> where two images of one build differ.</summary>
    static int FirstDifferingOffset(byte[] one, byte[] other, int from)
    {
        for (int offset = from; offset + 16 < Math.Min(one.Length, other.Length); offset++)
        {
            if (Hex(one, offset, 16) != Hex(other, offset, 16))
            {
                return offset;
            }
        }

        return from;
    }

    static string Hex(TheST.Machine.Machine machine, uint address, int count) =>
        string.Concat(Enumerable.Range(0, count).Select(offset => machine.PeekByte(address + (uint)offset).ToString("x2")));

    static string Hex(byte[] bytes, int offset, int count) =>
        string.Concat(bytes.Skip(offset).Take(count).Select(value => value.ToString("x2")));

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
