// ============================================================================================
// check-rebuild — #478 S5: the FAT12 volume writer, the .st encoder and analysis-cli rebuild.
//
// Literal fixtures only (no committed disk image or game file): a 368 640-byte FAT12 .st built in
// C# at the owner's image's geometry (80 x 1 x 9 x 512, BPB 512/2/1/2/112/720/$F8/5/9/1) with a
// contiguous file, a fragmented file (chain 8 -> 5), a second file whose cluster is the fragmented
// chain's contiguous neighbour, a subdirectory carrying a same-named copy, and a 34-byte PRG.
//   1. the fixture opens clean                     2. same-size replace on the file's chain
//   3..4. the diff census, the tail, the fragmented chain, the refusals
//   5. StWriter encodes verbatim and refuses a length with no geometry row
//   6..8. CLI rebuild: both same-named entries replaced, image sha256 equal, refusals
// ============================================================================================

using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Media;

namespace TheST.Harness;

internal static class RebuildChecks
{
    const int Sector = 512;
    const int Tracks = 80;
    const int Sides = 1;
    const int SectorsPerTrack = 9;
    const int TotalSectors = Tracks * Sides * SectorsPerTrack;
    const int FatSector = 1;
    const int FatSectors = 5;
    const int RootSector = 11;
    const int RootEntries = 112;
    const int DataSector = 18;
    const int ClusterBytes = 1024;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-rebuild — #478 S5: the FAT12 volume writer, the .st encoder and analysis-cli rebuild");
        Console.WriteLine();

        WriterSection();
        EncoderSection();
        Console.WriteLine();
        CliSection();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "check-rebuild PASS"
            : $"check-rebuild FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1-4. the volume writer
    // =========================================================================================

    static void WriterSection()
    {
        byte[] prog = BuildPrg();
        byte[] pristine = BuildDisk(prog);
        byte[] logical = (byte[])pristine.Clone();
        string fixturePath = WriteTemporary(pristine, ".st");
        try
        {
            LoadedImage loaded = DiskImageLoader.Open(fixturePath);
            Volume volume = Volume.Open(logical, loaded.Info);

            Console.WriteLine("1. volume writer — the literal FAT12 .st fixture opens clean");
            VolumeReport report = volume.Report;
            Check(report.Bpb is { } bpb && bpb.BytesPerSector == 512 && bpb.SectorsPerCluster == 2 &&
                  bpb.ReservedSectors == 1 && bpb.FatCount == 2 && bpb.RootEntries == RootEntries &&
                  bpb.TotalSectors == TotalSectors && bpb.MediaDescriptor == 0xF8 &&
                  bpb.SectorsPerFat == FatSectors && bpb.SectorsPerTrack == SectorsPerTrack && bpb.Heads == Sides,
                "the fixture's BPB decodes at the owner image's geometry: 512, 2, 1, 2, 112, 720, $F8, 5, 9, 1",
                report.Bpb is { } b ? $"bytes/sector {b.BytesPerSector}, spc {b.SectorsPerCluster}, fats {b.FatCount}" : "no BPB");
            Check(report.FatCopiesAgree && report.Diagnostics.IsEmpty && report.VolumeLabel == "REBUILD",
                "two FAT copies agree, no diagnostics, label REBUILD",
                $"agree {report.FatCopiesAgree}, diagnostics {report.Diagnostics.Length}");
            Check(volume.Files.Select(file => file.Name).SequenceEqual(["AUTO", "FRAG.BIN", "HELLO.BIN", "OTHER.TXT", "PROG.PRG"]),
                "the fixture's root sorts to AUTO, FRAG.BIN, HELLO.BIN, OTHER.TXT, PROG.PRG",
                string.Join(", ", volume.Files.Select(file => file.Name)));
            VolumeFile? frag = volume.Find("FRAG.BIN");
            Check(frag is not null && frag.Chain.SequenceEqual([8, 5]) && volume.Find("HELLO.BIN") is { } h && h.Chain.SequenceEqual([2, 3]),
                "HELLO.BIN chains [2, 3] and FRAG.BIN chains [8, 5] (fragmented, not contiguous)",
                frag is null ? "missing" : string.Join(",", frag.Chain));

            // ---- same-size replace on a contiguous chain ------------------------------------
            Console.WriteLine();
            Console.WriteLine("2. volume writer — same-size replace writes the file's own bytes and nothing else");

            byte[] hello2 = Payload(1500, 77);
            VolumeWriteResult result = VolumeWriter.ReplaceFile(volume, "HELLO.BIN", hello2);
            Check(result.Path == "HELLO.BIN" && result.Size == 1500 && result.ClustersWritten == 2 && result.Chain.SequenceEqual([2, 3]),
                "ReplaceFile(HELLO.BIN) reports 1500 bytes over 2 clusters in chain order",
                $"{result.Path} {result.Size} B, {result.ClustersWritten} clusters");

            Volume reopened = Volume.Open(logical, loaded.Info);
            Check(reopened.ReadFile("HELLO.BIN").SequenceEqual(hello2),
                "a fresh volume over the mutated image reads the replacement back byte for byte");

            var changed = new List<int>();
            for (int i = 0; i < logical.Length; i++)
            {
                if (logical[i] != pristine[i])
                {
                    changed.Add(i);
                }
            }

            int c2 = ClusterOffset(2);
            int c3 = ClusterOffset(3);
            int dataStart = ClusterOffset(2);
            bool confined = changed.Count is > 0 and <= 1500 && changed.All(offset =>
                (offset >= c2 && offset < c2 + 1024) || (offset >= c3 && offset < c3 + 476));
            Check(confined,
                $"every one of the {changed.Count} changed bytes lies in HELLO.BIN's own clusters below its Size",
                changed.Count == 0 ? "no byte moved" : $"first {changed[0]:X}, last {changed[^1]:X}");
            Check(logical.AsSpan(0, dataStart).SequenceEqual(pristine.AsSpan(0, dataStart)),
                "the boot sector, both FAT copies and the root directory are byte-identical");
            Check(logical.AsSpan(c3 + 476, ClusterBytes - 476).IndexOfAnyExcept((byte)0x5A) < 0,
                "the last partial cluster's tail keeps the volume's own bytes (the 0x5A sentinel)",
                $"{logical.AsSpan(c3 + 476, ClusterBytes - 476).IndexOfAnyExcept((byte)0x5A)} foreign byte(s)");
            Check(logical.AsSpan(ClusterOffset(5), 376).SequenceEqual(pristine.AsSpan(ClusterOffset(5), 376)) &&
                  logical.AsSpan(ClusterOffset(8), 1024).SequenceEqual(pristine.AsSpan(ClusterOffset(8), 1024)) &&
                  logical.AsSpan(ClusterOffset(9), 1024).SequenceEqual(pristine.AsSpan(ClusterOffset(9), 1024)) &&
                  logical.AsSpan(ClusterOffset(10), 1024).SequenceEqual(pristine.AsSpan(ClusterOffset(10), 1024)) &&
                  logical.AsSpan(ClusterOffset(11), 1024).SequenceEqual(pristine.AsSpan(ClusterOffset(11), 1024)),
                "FRAG.BIN, PROG.PRG, AUTO/PROG.PRG and OTHER.TXT sit on different clusters and are untouched");

            // ---- the fragmented chain ---------------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("3. volume writer — a fragmented chain is written where the FAT says, not contiguously");

            byte[] frag2 = Payload(1400, 55);
            VolumeWriteResult fragResult = VolumeWriter.ReplaceFile(volume, "FRAG.BIN", frag2);
            Volume reFrag = Volume.Open(logical, loaded.Info);
            Check(reFrag.ReadFile("FRAG.BIN").SequenceEqual(frag2) && fragResult.Chain.SequenceEqual([8, 5]),
                "ReplaceFile(FRAG.BIN) reads back equal through a fresh volume (1400 bytes, chain [8, 5])");

            int c8 = ClusterOffset(8);
            int c5 = ClusterOffset(5);
            bool fragLanded = logical.AsSpan(c8, 1024).SequenceEqual(frag2.AsSpan(0, 1024)) &&
                              logical.AsSpan(c5, 376).SequenceEqual(frag2.AsSpan(1024, 376));
            Check(fragLanded,
                "FRAG.BIN's first 1024 bytes landed at cluster 8 and its last 376 at cluster 5 (chain order)");
            Check(logical.AsSpan(ClusterOffset(9), 1024).SequenceEqual(pristine.AsSpan(ClusterOffset(9), 1024)),
                "cluster 9 (PROG.PRG) — the fragmented chain's contiguous neighbour — is untouched: a contiguous write would have clobbered it");
            Check(logical.AsSpan(c5 + 376, ClusterBytes - 376).IndexOfAnyExcept((byte)0x5C) < 0,
                "FRAG.BIN's last cluster tail keeps the volume's 0x5C sentinel");

            VolumeReport afterReport = reFrag.Report;
            Check(afterReport.FatCopiesAgree && afterReport.Diagnostics.IsEmpty &&
                  reFrag.Find("HELLO.BIN")?.Chain.SequenceEqual([2, 3]) == true &&
                  reFrag.Find("FRAG.BIN")?.Chain.SequenceEqual([8, 5]) == true &&
                  reFrag.Find("HELLO.BIN")?.Size == 1500 && reFrag.Find("FRAG.BIN")?.Size == 1400,
                "after both writes the FAT copies still agree, no diagnostics, every chain and size is the directory's own",
                $"agree {afterReport.FatCopiesAgree}, diagnostics {afterReport.Diagnostics.Length}");

            // ---- refusals leave the image byte-identical ----------------------------------------
            Console.WriteLine();
            Console.WriteLine("4. volume writer — a size change, a missing file and a directory are named refusals");

            byte[] snapshot = (byte[])logical.Clone();
            Check(Refused(() => VolumeWriter.ReplaceFile(volume, "HELLO.BIN", new byte[1499]), "size change") &&
                  Refused(() => VolumeWriter.ReplaceFile(volume, "HELLO.BIN", new byte[1501]), "size change"),
                "a replacement of 1499 or 1501 bytes for a 1500-byte file is refused by name (size change)");
            Check(Refused(() => VolumeWriter.ReplaceFile(volume, "NOPE.BIN", new byte[4]), "no such file") &&
                  Refused(() => VolumeWriter.ReplaceFile(volume, "AUTO", new byte[1]), "directory"),
                "a missing path and a directory path are refused by name");
            Check(logical.AsSpan().SequenceEqual(snapshot),
                "every refusal left the image byte-identical");
        }
        finally
        {
            TryDelete(fixturePath);
        }
    }

    // =========================================================================================
    // 5. the .st encoder
    // =========================================================================================

    static void EncoderSection()
    {
        Console.WriteLine();
        Console.WriteLine("5. .st encoder — StReader's inverse: the logical image verbatim, validated by its length");

        byte[] pristine = BuildDisk(BuildPrg());
        byte[] encoded = StWriter.Encode(pristine);
        Check(encoded.Length == pristine.Length && encoded.SequenceEqual(pristine),
            "StWriter.Encode is the 368 640-byte logical image verbatim (no header, boot sector as the volume has it)",
            $"{encoded.Length} bytes");
        Check(ReferenceEquals(encoded, pristine) == false,
            "StWriter.Encode returns a copy, not the caller's array");

        bool refused = false;
        string refusal = string.Empty;
        try
        {
            StWriter.Encode(pristine.AsSpan(0, pristine.Length - 1));
        }
        catch (ImageLoadException exception)
        {
            refused = true;
            refusal = exception.Message;
        }

        Check(refused && refusal.Contains("geometry", StringComparison.Ordinal),
            "a 368 639-byte array is refused: a .st carries no geometry, so its length must name a row of the table",
            refusal);

        byte[] mutated = (byte[])pristine.Clone();
        mutated[DataOffset(2) + 5] = 0xEE;
        string written = WriteTemporary([], ".st");
        try
        {
            StWriter.Write(mutated, written);
            LoadedImage loaded = DiskImageLoader.Open(written);
            Check(File.ReadAllBytes(written).SequenceEqual(mutated) &&
                  DiskImageLoader.LogicalImage(loaded).SequenceEqual(mutated),
                "StWriter.Write -> reader round-trips the mutated bytes (the written .st is the logical image)",
                $"{new FileInfo(written).Length} bytes");
            Check(loaded.Info.Format == ImageFormat.St && loaded.Info.Geometry is { Tracks: 80, Sides: 1, SectorsPerTrack: 9, BytesPerSector: 512 },
                "the reader infers the fixture's geometry back: 80 x 1 x 9 x 512");
        }
        finally
        {
            TryDelete(written);
        }
    }

    // =========================================================================================
    // 6-8. analysis-cli rebuild
    // =========================================================================================

    static void CliSection()
    {
        byte[] prog = BuildPrg();
        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-rebuild-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string prgPath = Path.Combine(directory, "PROG.PRG");
            File.WriteAllBytes(prgPath, prog);
            string projectDir = Path.Combine(directory, "proj");

            Console.WriteLine("6. rebuild — a literal project, a literal volume: both same-named entries replaced, image equal");

            int initExit;
            string initOut = RunCli(out initExit, "init", projectDir, "--prg", prgPath, "--base", "0x00010000");
            Check(initExit == 0 && initOut.Contains("\"ok\":true", StringComparison.Ordinal) &&
                  File.Exists(Path.Combine(projectDir, "project.json")),
                "init writes a reversible-C project naming its source PROG.PRG", initOut[..Math.Min(90, initOut.Length)]);
            int verifyExit;
            string verifyOut = RunCli(out verifyExit, "compile", "--verify", projectDir);
            Check(verifyExit == 0 && verifyOut.Contains("\"equal\":true", StringComparison.Ordinal),
                "compile --verify on the literal project round-trips equal");

            byte[] disk = BuildDisk(prog);
            string imagePath = Path.Combine(directory, "disk.st");
            File.WriteAllBytes(imagePath, disk);
            string outPath = Path.Combine(directory, "rebuilt.st");

            int exit;
            string output = RunCli(out exit, "rebuild", projectDir, "--image", imagePath, "--write", outPath);
            Check(exit == 0 && output.Contains("\"ok\":true", StringComparison.Ordinal) &&
                  output.Contains("\"equal\":true", StringComparison.Ordinal),
                "rebuild exits 0 with ok:true and equal:true", output[..Math.Min(120, output.Length)]);

            string originalSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(disk)).ToLowerInvariant();
            using (JsonDocument document = JsonDocument.Parse(output))
            {
                JsonElement root = document.RootElement;
                Check(root.GetProperty("verb").GetString() == "rebuild" &&
                      root.GetProperty("kind").GetString() == "prg" &&
                      root.GetProperty("sourceName").GetString() == "PROG.PRG" &&
                      root.GetProperty("compiled").GetProperty("bytes").GetInt32() == prog.Length,
                    "the envelope names verb rebuild, kind prg, sourceName PROG.PRG and the compiled length");
                JsonElement image = root.GetProperty("image");
                Check(image.GetProperty("bytes").GetInt32() == disk.Length &&
                      image.GetProperty("originalSha256").GetString() == originalSha &&
                      image.GetProperty("rebuiltSha256").GetString() == originalSha &&
                      image.GetProperty("equal").GetBoolean(),
                    "the rebuilt image's sha256 equals the original's (the literal fixture's own hash) and equal is true",
                    originalSha[..16]);
                Check(root.GetProperty("geometry").GetProperty("tracks").GetInt32() == Tracks &&
                      root.GetProperty("geometry").GetProperty("sides").GetInt32() == Sides &&
                      root.GetProperty("geometry").GetProperty("sectorsPerTrack").GetInt32() == SectorsPerTrack &&
                      root.GetProperty("geometry").GetProperty("bytesPerSector").GetInt32() == Sector,
                    "the envelope's geometry is the image's: 80 x 1 x 9 x 512");

                JsonElement replaced = root.GetProperty("replaced");
                string[] replacedPaths = replaced.EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToArray();
                Check(replacedPaths.SequenceEqual(["AUTO/PROG.PRG", "PROG.PRG"]),
                    "a project built from PROG.PRG replaces both same-named volume entries (AUTO/PROG.PRG and PROG.PRG)",
                    string.Join(", ", replacedPaths));
                Check(replaced.EnumerateArray().All(item =>
                        item.GetProperty("equal").GetBoolean() &&
                        item.GetProperty("size").GetInt32() == prog.Length &&
                        item.GetProperty("rebuiltSha256").GetString() == item.GetProperty("originalSha256").GetString()),
                    "both replaced entries read back equal to their originals (size, original and rebuilt sha256)");
                JsonElement preserved = root.GetProperty("preserved");
                string[] preservedPaths = preserved.EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToArray();
                Check(preservedPaths.SequenceEqual(["FRAG.BIN", "HELLO.BIN", "OTHER.TXT"]) &&
                      preserved.EnumerateArray().All(item => item.GetProperty("equal").GetBoolean()),
                    "the untouched files are reported preserved and read back equal (FRAG.BIN, HELLO.BIN, OTHER.TXT)",
                    string.Join(", ", preservedPaths));
                Check(!output.Contains(directory, StringComparison.Ordinal) &&
                      !output.Contains(outPath, StringComparison.Ordinal) &&
                      !output.Contains(Path.GetTempPath(), StringComparison.Ordinal),
                    "the payload names no absolute host path");
            }

            Check(File.Exists(outPath) && File.ReadAllBytes(outPath).SequenceEqual(disk),
                "--write put the rebuilt .st on disk byte-identical to the original image");

            int secondExit;
            string second = RunCli(out secondExit, "rebuild", projectDir, "--image", imagePath);
            Check(secondExit == 0 && second == output,
                "a second rebuild run's envelope is byte-identical");

            // ---- --path names exactly one entry ------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("7. rebuild — --path names one entry; a rebuilt file re-opens as a volume");

            string onePath = Path.Combine(directory, "one.st");
            int oneExit;
            string oneOut = RunCli(out oneExit, "rebuild", projectDir, "--image", imagePath,
                "--path", "AUTO/PROG.PRG", "--write", onePath);
            using (JsonDocument document = JsonDocument.Parse(oneOut))
            {
                JsonElement root = document.RootElement;
                JsonElement replaced = root.GetProperty("replaced");
                string[] replacedPaths = replaced.EnumerateArray().Select(item => item.GetProperty("path").GetString()!).ToArray();
                string[] preservedPaths = root.GetProperty("preserved").EnumerateArray()
                    .Select(item => item.GetProperty("path").GetString()!).ToArray();
                Check(oneExit == 0 && root.GetProperty("equal").GetBoolean() &&
                      replacedPaths.SequenceEqual(["AUTO/PROG.PRG"]) &&
                      preservedPaths.Contains("PROG.PRG"),
                    "--path AUTO/PROG.PRG replaces that entry alone and leaves the root PROG.PRG preserved",
                    $"replaced [{string.Join(", ", replacedPaths)}]");
            }

            Volume written = Volume.Open(DiskImageLoader.Open(onePath));
            Check(written.Find("PROG.PRG") is not null && written.ReadFile("PROG.PRG").SequenceEqual(prog) &&
                  written.ReadFile("AUTO/PROG.PRG").SequenceEqual(prog) &&
                  written.ReadFile("HELLO.BIN").SequenceEqual(Payload(1500, 1)),
                "the written image re-opens as a clean volume: both PROG.PRG copies and HELLO.BIN read as the fixture's bytes");

            // ---- refusals ------------------------------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("8. rebuild — refusals: a missing entry, a size change, both with ok:false and no output");

            string missingOut = Path.Combine(directory, "missing.st");
            int missingExit;
            string missing = RunCli(out missingExit, "rebuild", projectDir, "--image", imagePath,
                "--path", "NOPE.PRG", "--write", missingOut);
            using (JsonDocument document = JsonDocument.Parse(missing))
            {
                JsonElement root = document.RootElement;
                Check(missingExit == 1 && !root.GetProperty("ok").GetBoolean() &&
                      root.GetProperty("where").GetString() == "rebuild" &&
                      root.GetProperty("error").GetString()!.Contains("NOPE.PRG", StringComparison.Ordinal) &&
                      !File.Exists(missingOut),
                    "a --path naming no volume entry is ok:false (exit 1), names it, and writes no output",
                    missing[..Math.Min(120, missing.Length)]);
            }

            byte[] sized = BuildDisk(prog, progSize: prog.Length + 2);
            string sizedPath = Path.Combine(directory, "sized.st");
            File.WriteAllBytes(sizedPath, sized);
            string sizedOut = Path.Combine(directory, "sized-rebuilt.st");
            int sizedExit;
            string sizedRun = RunCli(out sizedExit, "rebuild", projectDir, "--image", sizedPath, "--write", sizedOut);
            using (JsonDocument document = JsonDocument.Parse(sizedRun))
            {
                JsonElement root = document.RootElement;
                Check(sizedExit == 1 && !root.GetProperty("ok").GetBoolean() &&
                      root.GetProperty("error").GetString()!.Contains("size change", StringComparison.Ordinal) &&
                      !File.Exists(sizedOut),
                    "a volume entry whose declared size differs from the compiled bytes is refused by name (size change) and writes no output",
                    sizedRun[..Math.Min(160, sizedRun.Length)]);
            }
        }
        finally
        {
            TryDelete(directory);
        }
    }

    // =========================================================================================
    // Literal fixtures
    // =========================================================================================

    /// <summary>Header + TEXT (rts) + the empty relocation stream: 28 + 2 + 4 = 34 bytes.</summary>
    static byte[] BuildPrg()
    {
        byte[] prg = new byte[28 + 2 + 4];
        WriteBE16(prg, 0, 0x601A);
        WriteBE32(prg, 2, 2);
        WriteBE32(prg, 6, 0);
        WriteBE32(prg, 10, 0);
        WriteBE32(prg, 14, 0);
        WriteBE32(prg, 18, 0);
        WriteBE32(prg, 22, 0);
        WriteBE16(prg, 26, 0);
        prg[28] = 0x4E;
        prg[29] = 0x75;
        return prg;
    }

    static byte[] BuildDisk(byte[] prog, int? progSize = null)
    {
        int declared = progSize ?? prog.Length;
        var disk = new byte[Tracks * Sides * SectorsPerTrack * Sector];

        // ---- boot sector: the owner image's BPB geometry, boot code bytes left as data ----
        Span<byte> boot = disk.AsSpan(0, Sector);
        boot[0] = 0x60;
        boot[1] = 0x38;
        WriteU16(boot, 0x0B, 512);
        boot[0x0D] = 2;
        WriteU16(boot, 0x0E, 1);
        boot[0x10] = 2;
        WriteU16(boot, 0x11, RootEntries);
        WriteU16(boot, 0x13, TotalSectors);
        boot[0x15] = 0xF8;
        WriteU16(boot, 0x16, FatSectors);
        WriteU16(boot, 0x18, SectorsPerTrack);
        WriteU16(boot, 0x1A, Sides);
        boot[0x26] = 0x29;
        WriteU32(boot, 0x27, 0x20261221);
        "REBUILD    "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);
        boot[0x3E] = 0x4E;
        boot[0x3F] = 0x75;

        // ---- FAT (both copies) ------------------------------------------------------------
        void SetChain(int cluster, int value)
        {
            WriteFatEntry(disk, 0, cluster, value);
            WriteFatEntry(disk, 1, cluster, value);
        }

        SetChain(0, 0xFF8);
        SetChain(1, 0xFFF);

        // HELLO.BIN: 2 -> 3 -> $FF8, 1500 bytes (contiguous); tail sentinel 0x5A in cluster 3
        SetChain(2, 3);
        SetChain(3, 0xFF8);
        byte[] hello = Payload(1500, 1);
        WriteCluster(disk, 2, hello, 0, 1024, 0x5A);
        WriteCluster(disk, 3, hello, 1024, 476, 0x5A);

        // FRAG.BIN: 8 -> 5 -> $FFF, 1400 bytes (fragmented); tail sentinel 0x5C in cluster 5
        SetChain(8, 5);
        SetChain(5, 0xFFF);
        byte[] frag = Payload(1400, 2);
        WriteCluster(disk, 8, frag, 0, 1024, 0x5C);
        WriteCluster(disk, 5, frag, 1024, 376, 0x5C);

        // PROG.PRG: cluster 9; AUTO/PROG.PRG: cluster 10 (the same bytes); OTHER.TXT: cluster 11
        SetChain(9, 0xFFF);
        SetChain(10, 0xFFF);
        SetChain(11, 0xFFF);
        SetChain(4, 0xFFF);
        WriteCluster(disk, 9, prog, 0, Math.Min(prog.Length, 1024), 0x33);
        WriteCluster(disk, 10, prog, 0, Math.Min(prog.Length, 1024), 0x44);
        WriteCluster(disk, 11, Payload(20, 3), 0, 20, 0x55);

        // ---- AUTO directory (cluster 4) ----------------------------------------------------
        int autoOffset = DataOffset(4);
        WriteEntry(disk, autoOffset + 0, ".", "", 0x10, 4, 0);
        WriteEntry(disk, autoOffset + 32, "..", "", 0x10, 0, 0);
        WriteEntry(disk, autoOffset + 64, "PROG", "PRG", 0x20, 10, declared);

        // ---- root directory ----------------------------------------------------------------
        int root = RootSector * Sector;
        WriteEntry(disk, root + 0, "HELLO", "BIN", 0x20, 2, 1500);
        WriteEntry(disk, root + 32, "FRAG", "BIN", 0x20, 8, 1400);
        WriteEntry(disk, root + 64, "PROG", "PRG", 0x20, 9, declared);
        WriteEntry(disk, root + 96, "OTHER", "TXT", 0x20, 11, 20);
        WriteEntry(disk, root + 128, "AUTO", "", 0x10, 4, 0);

        return disk;
    }

    static byte[] Payload(int length, int seed)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)(((i * 37) + (seed * 53) + 11) & 0xFF);
        }

        return bytes;
    }

    static int ClusterOffset(int cluster) => DataOffset(cluster);

    static int DataOffset(int cluster) => (DataSector + ((cluster - 2) * 2)) * Sector;

    static void WriteCluster(byte[] disk, int cluster, byte[] payload, int payloadOffset, int count, byte tail)
    {
        int at = DataOffset(cluster);
        Array.Fill(disk, tail, at, ClusterBytes);
        int copy = Math.Min(count, Math.Min(ClusterBytes, payload.Length - payloadOffset));
        if (copy > 0)
        {
            Array.Copy(payload, payloadOffset, disk, at, copy);
        }
    }

    static void WriteFatEntry(byte[] disk, int copy, int cluster, int value)
    {
        int fatBase = (FatSector + (copy * FatSectors)) * Sector;
        int offset = fatBase + cluster + (cluster / 2);
        if ((cluster & 1) == 0)
        {
            disk[offset] = (byte)(value & 0xFF);
            disk[offset + 1] = (byte)((disk[offset + 1] & 0xF0) | ((value >> 8) & 0x0F));
        }
        else
        {
            disk[offset] = (byte)((disk[offset] & 0x0F) | ((value << 4) & 0xF0));
            disk[offset + 1] = (byte)((value >> 4) & 0xFF);
        }
    }

    static void WriteEntry(byte[] disk, int offset, string name, string extension, int attributes,
                           int cluster, int size)
    {
        Span<byte> entry = disk.AsSpan(offset, 32);
        entry.Clear();
        Encoding.ASCII.GetBytes(name.PadRight(8)[..8]).CopyTo(entry[..8]);
        Encoding.ASCII.GetBytes(extension.PadRight(3)[..3]).CopyTo(entry.Slice(8, 3));
        entry[11] = (byte)attributes;
        WriteU16(entry, 26, cluster);
        WriteU32(entry, 28, size);
    }

    static void WriteU16(Span<byte> target, int offset, int value)
    {
        target[offset] = (byte)value;
        target[offset + 1] = (byte)(value >> 8);
    }

    static void WriteU32(Span<byte> target, int offset, uint value)
    {
        target[offset] = (byte)value;
        target[offset + 1] = (byte)(value >> 8);
        target[offset + 2] = (byte)(value >> 16);
        target[offset + 3] = (byte)(value >> 24);
    }

    static void WriteU32(Span<byte> target, int offset, int value) => WriteU32(target, offset, (uint)value);

    static void WriteBE16(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    static void WriteBE32(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    static string RunCli(out int exitCode, params string[] args)
    {
        using var writer = new StringWriter();
        exitCode = Cli.Run(args, writer);
        return writer.ToString().TrimEnd('\r', '\n');
    }

    static string WriteTemporary(byte[] bytes, string extension)
    {
        string path = Path.Combine(Path.GetTempPath(),
            $"the-st-rebuild-{Environment.ProcessId}-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    static bool Refused(Action action, string expectedFragment)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase);
        }
    }

    static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }
}
