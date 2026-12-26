// ============================================================================================
// check-volume — #428 S3: the volume (FAT12, PRG relocations) witness.
//
// Literal 720 KB FAT12 images and literal PRG bytes built in C# (no committed disk or game):
//   1. the BPB decodes exactly              2. root label/deleted skip, HELLO.TXT extraction
//   3. subdirectory climb and cycle          4. FAT12 chain rules ($FF8/$FFF/$FF7/free/out/short)
//   5. boot checksum and Bootable verdict   6. CLI survey/files/extract envelope (A1)
//   7..12. PRG header, DRI symbols, 1-byte rule, apply base, malformed/absflag, CLI prg (A2)
// ============================================================================================

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Disassembly;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Media;

namespace TheST.Harness;

internal static class VolumeChecks
{
    const int Sector = 512;
    const int Tracks = 80;
    const int Sides = 2;
    const int SectorsPerTrack = 9;
    const int TotalSectors = Tracks * Sides * SectorsPerTrack;
    const int FatSector = 1;
    const int FatSectors = 3;
    const int RootSector = 7;
    const int RootEntries = 112;
    const int DataSector = 14;
    const int ClusterBytes = 1024;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-volume — #428 S3: the volume (FAT12) and the program (PRG)");
        Console.WriteLine();

        VolumeSection();
        PrgSection();
        Console.WriteLine();
        PointerGateSection();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "check-volume PASS"
            : $"check-volume FAIL ({_failures} failing)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A1 — the volume
    // =========================================================================================

    static void VolumeSection()
    {
        Console.WriteLine("1. volume — BPB decode and root entries");

        byte[] disk = BuildDisk();
        string path = WriteTemporary(disk, ".st");
        try
        {
            LoadedImage loaded = DiskImageLoader.Open(path);
            Volume volume = Volume.Open(loaded);
            VolumeReport report = volume.Report;

            Check(report.Bpb is { } bpb && bpb.BytesPerSector == 512 && bpb.SectorsPerCluster == 2 &&
                  bpb.ReservedSectors == 1 && bpb.FatCount == 2 && bpb.RootEntries == 112 &&
                  bpb.TotalSectors == TotalSectors && bpb.MediaDescriptor == 0xF9 &&
                  bpb.SectorsPerFat == 3 && bpb.SectorsPerTrack == SectorsPerTrack && bpb.Heads == Sides,
                "the literal BPB decodes little-endian: 512, 2, 1, 2, 112, 1440, $F9, 3, 9, 2",
                report.Bpb is { } b ? $"bytes/sector {b.BytesPerSector}, spc {b.SectorsPerCluster}, fats {b.FatCount}" : "no BPB");
            Check(report.Bpb?.VolumeLabel == "THE ST" && report.Bpb?.FileSystem == "FAT12",
                "the BPB label is THE ST and the file system is FAT12",
                $"label '{report.Bpb?.VolumeLabel}', fs '{report.Bpb?.FileSystem}'");
            Check(report.BpbAgrees, "BpbAgrees is true against the loader's geometry");
            Check(report.BootChecksum == 0x1234 && report.Bootable,
                "the valid boot sector sums to $1234 and is Bootable",
                $"checksum ${report.BootChecksum:X4}");
            Check(report.DeletedEntries == 1,
                "root: one deleted entry ($E5) is skipped and counted", $"deleted {report.DeletedEntries}");
            Check(report.VolumeLabelEntries == 1,
                "root: one volume-label entry ($08) is skipped and counted", $"labels {report.VolumeLabelEntries}");
            Check(report.Diagnostics.IsEmpty,
                "the clean fixture produces no diagnostics", $"{report.Diagnostics.Length} diagnostics");
            Check(volume.Files.Select(f => f.Name).SequenceEqual(["AUTO", "HELLO.TXT"]),
                "root files sort deterministically (AUTO, HELLO.TXT)",
                string.Join(", ", volume.Files.Select(f => f.Name)));

            byte[] hello = Payload(1500);
            byte[] readHello = volume.ReadFile("HELLO.TXT");
            Check(readHello.SequenceEqual(hello) && readHello.Length == 1500,
                "HELLO.TXT extracts across the cluster boundary and stops at Size (1500 bytes)",
                $"read {readHello.Length} bytes");
            string hash = Convert.ToHexString(SHA256.HashData(readHello)).ToLowerInvariant();
            string expectedHash = Convert.ToHexString(SHA256.HashData(hello)).ToLowerInvariant();
            Check(hash == expectedHash,
                "the SHA-256 of the extracted bytes equals the fixture payload's own hash", hash[..16]);
            VolumeFile? helloEntry = volume.Find("HELLO.TXT");
            Check(helloEntry is not null && helloEntry.Chain.SequenceEqual([2, 3]),
                "HELLO.TXT's chain is [2, 3] with the $FF8 end-of-chain mark", helloEntry is null ? "missing" : string.Join(",", helloEntry.Chain));

            // ---- subdirectories ------------------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("2. volume — subdirectories, nested level and the ancestor cycle");

            VolumeFile? auto = volume.Find("AUTO");
            Check(auto is { IsDirectory: true } &&
                  auto.Children.All(child => child.Name is not ("." or "..")),
                "AUTO is a directory and its . and .. entries are skipped as files",
                auto is null ? "missing" : string.Join(", ", auto.Children.Select(c => c.Name)));
            Check(auto is not null && auto.Children.Any(child => child.Name == "DATA" && child.IsDirectory) &&
                  auto.Children.Any(child => child.Name == "TEST.PRG"),
                "AUTO contains DATA ($10) and TEST.PRG", auto is null ? "missing" : string.Join(", ", auto.Children.Select(c => c.Name)));
            VolumeFile? test = volume.Find("AUTO/TEST.PRG");
            Check(test is not null && volume.ReadFile("AUTO/TEST.PRG").SequenceEqual(Payload(12)),
                "AUTO/TEST.PRG's bytes match the literal payload",
                test?.Path ?? "missing");
            VolumeFile? nest = volume.Find("AUTO/DATA/NEST.TXT");
            Check(nest is not null && nest.Path == "AUTO/DATA/NEST.TXT" &&
                  volume.ReadFile("AUTO/DATA/NEST.TXT").SequenceEqual(Payload(5)),
                "AUTO/DATA/NEST.TXT climbs two directory levels through the chain",
                nest?.Path ?? "missing");

            byte[] cycleDisk = BuildDisk(cycle: true);
            string cyclePath = WriteTemporary(cycleDisk, ".st");
            try
            {
                Volume cycleVolume = Volume.Open(DiskImageLoader.Open(cyclePath));
                bool hasCycle = cycleVolume.Report.Diagnostics.Any(d =>
                    d.Kind == VolumeDiagnosticKind.Cycle && d.Path.Contains("SELF", StringComparison.Ordinal));
                Check(hasCycle, "a subdirectory entry linking to an ancestor is a named Cycle diagnostic, not a hang",
                    string.Join("; ", cycleVolume.Report.Diagnostics.Select(d => $"{d.Kind}:{d.Path}")));
            }
            finally
            {
                TryDelete(cyclePath);
            }

            // ---- FAT12 chain rules ----------------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("3. volume — FAT12 chain rules");

            byte[] ruleDisk = BuildDisk(ruleFiles: true);
            string rulePath = WriteTemporary(ruleDisk, ".st");
            try
            {
                Volume ruleVolume = Volume.Open(DiskImageLoader.Open(rulePath));
                VolumeReport ruleReport = ruleVolume.Report;
                bool Has(string pathName, VolumeDiagnosticKind kind) =>
                    ruleReport.Diagnostics.Any(d => d.Path == pathName && d.Kind == kind);

                Check(Has("BADLINK.BIN", VolumeDiagnosticKind.BadCluster),
                    "a $FF7 link is reported as a BadCluster", string.Join("; ", ruleReport.Diagnostics.Select(d => $"{d.Kind}:{d.Path}")));
                Check(Has("FREE.BIN", VolumeDiagnosticKind.BrokenChain),
                    "a free ($000) link is a BrokenChain");
                Check(Has("OUT.BIN", VolumeDiagnosticKind.OutOfRange),
                    "an out-of-range link is OutOfRange");
                Check(Has("SHORT.BIN", VolumeDiagnosticKind.Truncated),
                    "a chain shorter than Size is Truncated, never zero-filled");
                byte[] shortBytes = ruleVolume.ReadFile("SHORT.BIN");
                Check(shortBytes.Length == ClusterBytes && shortBytes.Length < 2000,
                    "the truncated file returns the chain's bytes found (1024), not Size (2000)",
                    $"{shortBytes.Length} bytes");
                Check(!ruleReport.Diagnostics.Any(d => d.Path == "HELLO.TXT") &&
                      !ruleReport.Diagnostics.Any(d => d.Path == "AUTO/DATA/NEST.TXT"),
                    "a chain ending at $FF8 (HELLO.TXT) and one ending at $FFF (NEST.TXT) both end cleanly");
                Check(ruleReport.FatCopiesAgree && ruleReport.FatCopyMismatchOffset is null,
                    "the unmodified rule disk's two FAT copies agree");

                byte[] brokenFirst = (byte[])ruleDisk.Clone();
                WriteFatEntry(brokenFirst, 0, 2, 0);
                string brokenFirstPath = WriteTemporary(brokenFirst, ".st");
                try
                {
                    Volume broken = Volume.Open(DiskImageLoader.Open(brokenFirstPath));
                    Check(broken.Report.Diagnostics.Any(d => d.Path == "HELLO.TXT" && d.Kind == VolumeDiagnosticKind.BrokenChain),
                        "a one-byte break in the first FAT copy breaks HELLO.TXT's chain (uses copy 1)");
                    Check(!broken.Report.FatCopiesAgree && broken.Report.FatCopyMismatchOffset is not null,
                        "the second FAT copy's disagreement is reported beside the chain",
                        $"mismatch at {broken.Report.FatCopyMismatchOffset}");
                }
                finally
                {
                    TryDelete(brokenFirstPath);
                }

                byte[] brokenSecond = (byte[])ruleDisk.Clone();
                WriteFatEntry(brokenSecond, 1, 2, 0);
                string brokenSecondPath = WriteTemporary(brokenSecond, ".st");
                try
                {
                    Volume broken = Volume.Open(DiskImageLoader.Open(brokenSecondPath));
                    Check(!broken.Report.FatCopiesAgree && broken.Report.FatCopyMismatchOffset is not null,
                        "a break in the second FAT copy is reported as a copy disagreement",
                        $"mismatch at {broken.Report.FatCopyMismatchOffset}");
                    Check(!broken.Report.Diagnostics.Any(d => d.Path == "HELLO.TXT"),
                        "the chain uses the first FAT, so the second copy's break leaves HELLO.TXT readable");
                    Check(broken.ReadFile("HELLO.TXT").SequenceEqual(Payload(1500)),
                        "HELLO.TXT's bytes still match with the second FAT copy broken");
                }
                finally
                {
                    TryDelete(brokenSecondPath);
                }
            }
            finally
            {
                TryDelete(rulePath);
            }

            // ---- boot report ----------------------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("4. volume — the boot sector is reported, never executed");

            byte[] flipped = (byte[])disk.Clone();
            flipped[100] ^= 0x01;
            string flippedPath = WriteTemporary(flipped, ".st");
            try
            {
                Volume flippedVolume = Volume.Open(DiskImageLoader.Open(flippedPath));
                Check(flippedVolume.Report.BootChecksum != 0x1234 && !flippedVolume.Report.Bootable,
                    "flipping one word gives a non-$1234 sum and Bootable = false",
                    $"checksum ${flippedVolume.Report.BootChecksum:X4}");
                Check(flippedVolume.Find("HELLO.TXT") is not null &&
                      flippedVolume.ReadFile("HELLO.TXT").SequenceEqual(hello),
                    "both the valid and the flipped volume stay readable");
            }
            finally
            {
                TryDelete(flippedPath);
            }

            // ---- CLI survey / files / extract ------------------------------------------------
            Console.WriteLine();
            Console.WriteLine("5. volume — CLI survey/files/extract envelope and determinism");

            string survey1 = RunCli("survey", path);
            string survey2 = RunCli("survey", path);
            Check(survey1 == survey2 && survey1.Contains("\"ok\":true", StringComparison.Ordinal),
                "survey returns one JSON envelope and is byte-identical on a second run",
                survey1[..Math.Min(60, survey1.Length)]);
            using (JsonDocument document = JsonDocument.Parse(survey1))
            {
                JsonElement root = document.RootElement;
                Check(root.GetProperty("ok").GetBoolean() &&
                      root.GetProperty("verb").GetString() == "survey" &&
                      root.GetProperty("bpbAgrees").GetBoolean() &&
                      root.GetProperty("boot").GetProperty("bootable").GetBoolean() &&
                      root.GetProperty("boot").GetProperty("checksum").GetInt32() == 0x1234,
                    "survey reports format, geometry, BPB, label, boot verdict and FAT map");
                Check(!survey1.Contains(path, StringComparison.Ordinal) &&
                      !survey1.Contains(Path.GetTempPath(), StringComparison.Ordinal),
                    "survey's payload names no absolute host path");
            }

            string files1 = RunCli("files", path);
            string files2 = RunCli("files", path);
            Check(files1 == files2 && files1.Contains("AUTO/DATA/NEST.TXT", StringComparison.Ordinal),
                "files returns the same tree on a second run and names AUTO/DATA/NEST.TXT");
            using (JsonDocument document = JsonDocument.Parse(files1))
            {
                JsonElement files = document.RootElement.GetProperty("files");
                Check(files.GetArrayLength() == 2 && files[0].GetProperty("name").GetString() == "AUTO",
                    "files returns the sorted root tree (AUTO first)");
            }

            string outDirectory = Path.Combine(Path.GetTempPath(), $"the-st-volume-out-{Environment.ProcessId}-{Guid.NewGuid():N}");
            try
            {
                string extract1 = RunCli("extract", path, "--file", "all", "--out", outDirectory);
                string extract2 = RunCli("extract", path, "--file", "all", "--out", outDirectory);
                Check(extract1 == extract2, "extract's envelope is byte-identical on a second run");
                byte[] extractedHello = File.ReadAllBytes(Path.Combine(outDirectory, "HELLO.TXT"));
                byte[] extractedNest = File.ReadAllBytes(Path.Combine(outDirectory, "AUTO", "DATA", "NEST.TXT"));
                Check(extractedHello.SequenceEqual(hello) && extractedNest.SequenceEqual(Payload(5)),
                    "extract writes the exact library bytes for HELLO.TXT and AUTO/DATA/NEST.TXT");
                Check(!extract1.Contains(outDirectory, StringComparison.Ordinal) &&
                      !extract1.Contains(path, StringComparison.Ordinal),
                    "extract's payload carries no absolute host path");
            }
            finally
            {
                TryDelete(outDirectory);
            }
        }
        finally
        {
            TryDelete(path);
        }
    }

    static string RunCli(params string[] args)
    {
        using var writer = new StringWriter();
        int exit = Cli.Run(args, writer);
        if (exit != 0)
        {
            throw new InvalidOperationException($"CLI '{string.Join(" ", args)}' exited {exit}: {writer}");
        }

        return writer.ToString().TrimEnd('\r', '\n');
    }

    // =========================================================================================
    // A2 — the program
    // =========================================================================================

    static void PrgSection()
    {
        Console.WriteLine();
        Console.WriteLine("6. program — PRG header and DRI symbols");

        byte[] prgBytes = BuildPrg();
        PrgFile prg = PrgFile.Parse(prgBytes);
        Check(prg.Verdict == PrgVerdict.Prg && prg.ObservedMagic == 0x601A,
            "the literal PRG's magic is $601A and the verdict is Prg");
        PrgHeader? header = prg.Header;
        Check(header is not null && header.Tsize == 600 && header.Dsize == 24 && header.Bsize == 100 &&
              header.Ssize == 56 && header.Flags == 0 && header.AbsFlag == 0,
            "the 28-byte big-endian header reads tsize, dsize, bsize, ssize, flags, absflag",
            header is null ? "no header" : $"{header.Tsize}/{header.Dsize}/{header.Bsize}/{header.Ssize}");
        Check(prg.Text.Length == 600 && prg.Data.Length == 24 && prg.SymbolBytes.Length == 56,
            "TEXT, DATA and SYMBOLS slices have the header's sizes");
        Check(prg.EntryAddress(0x00010000) == 0x0001001C,
            "EntryAddress(base) = base + 28", $"${prg.EntryAddress(0x00010000):X8}");

        Check(prg.Symbols.Length == 4 && prg.Symbols[0].Name == "main" &&
              prg.Symbols[0].Section == PrgSymbolSection.Text &&
              prg.Symbols[1].Name == "data_sym" && prg.Symbols[1].Section == PrgSymbolSection.Data &&
              prg.Symbols[2].Name == "bss_sym" && prg.Symbols[2].Section == PrgSymbolSection.Bss &&
              prg.Symbols[3].Name == "abs_sym" && prg.Symbols[3].Section == PrgSymbolSection.Absolute,
            "DRI symbols keep their raw type and map section bits to TEXT/DATA/BSS/absolute",
            string.Join(", ", prg.Symbols.Select(s => $"{s.Name}:{s.Section}")));
        Check(prg.Symbols[0].Type == 0x8200 && prg.Symbols[3].Value == 0x1234,
            "the DRI rows keep the raw type word and big-endian value");

        // ---- relocation stream -----------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("7. program — relocations and the 1-byte rule");

        // The offsets count from the start of TEXT (GEMDOS's rule): text offset 8 is the cmpi.l
        // immediate at file offset 36; 12 the long after it; 524 the long at file offset 552.
        uint[] expectedFixups = [8, 12, 524];
        Check(prg.Fixups.SequenceEqual(expectedFixups),
            "the relocation stream's fixups are the independent literal list [8, 12, 524]",
            string.Join(", ", prg.Fixups));
        Check(prg.Fixups.All(fixup => fixup != 266) &&
              prg.Fixups.Zip(prg.Fixups.Skip(1)).All(pair => pair.Second - pair.First != 254),
            "no fixup sits 254 bytes after the previous one (the 1-byte rule invents none)");
        Check(prg.Errors.IsDefaultOrEmpty, "the main relocation stream terminates cleanly with no error");

        PrgRelocatedImage relocated = prg.ApplyRelocations(0x080000);
        uint LongAt(int offset) =>
            ((uint)relocated.Bytes[offset] << 24) | ((uint)relocated.Bytes[offset + 1] << 16) |
            ((uint)relocated.Bytes[offset + 2] << 8) | relocated.Bytes[offset + 3];
        // loadBase is the PRG's first byte; TEXT starts at loadBase + 28 = $08001C, so each stored
        // longword (target − textBase) gains $08001C at HeaderLength + offset.
        Check(LongAt(36) == 0x0008784E && LongAt(40) == 0x0008002C && LongAt(552) == 0x0008003C,
            "ApplyRelocations($080000) adds the TEXT's address ($08001C) at HeaderLength + offset",
            $"${LongAt(36):X8}, ${LongAt(40):X8}, ${LongAt(552):X8}");
        Check(relocated.Fixups.SequenceEqual(expectedFixups),
            "ApplyRelocations returns the same fixup list");

        // The study's example: a cmpi.l #$00007832,d0 in the file is #$00017832 once TEXT loads at
        // $10000 — loadBase $0FFE4 is the PRG's first byte, 28 below the TEXT's address ($10000).
        PrgRelocatedImage study = prg.ApplyRelocations(0x0000FFE4);
        uint immediate = ((uint)study.Bytes[36] << 24) | ((uint)study.Bytes[37] << 16) |
                         ((uint)study.Bytes[38] << 8) | study.Bytes[39];
        Check(immediate == 0x00017832 &&
              study.Bytes[34] == 0x0C && study.Bytes[35] == 0x80,
            "the cmpi.l immediate at file offset 36 reads $00017832 with TEXT at $10000 (the study's example)",
            $"${immediate:X8}");

        // ---- verdicts and failures -------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("8. program — verdicts, absflag and malformed streams");

        PrgFile shortFile = PrgFile.Parse(new byte[] { 0x60, 0x1A, 0x00 });
        Check(shortFile.Verdict == PrgVerdict.Short && shortFile.Header is null &&
              shortFile.Errors.Any(e => e.Kind == "Short"),
            "a file shorter than 28 bytes is refused with the Short verdict");
        byte[] badMagic = (byte[])prgBytes.Clone();
        badMagic[0] = 0x60;
        badMagic[1] = 0x1B;
        PrgFile notPrg = PrgFile.Parse(badMagic);
        Check(notPrg.Verdict == PrgVerdict.NotPrg && notPrg.ObservedMagic == 0x601B &&
              notPrg.Errors.Any(e => e.Kind == "NotPrg"),
            "a non-$601A header is NotPrg and keeps the observed magic $601B");

        byte[] absolute = (byte[])prgBytes.Clone();
        absolute[26] = 0x00;
        absolute[27] = 0x01;
        PrgFile absolutePrg = PrgFile.Parse(absolute);
        Check(absolutePrg.Header?.AbsFlag == 1 && absolutePrg.RelocationsAbsent &&
              absolutePrg.Fixups.IsEmpty && absolutePrg.Errors.IsDefaultOrEmpty,
            "absflag != 0 reports relocations absent and no fixups");

        byte[] odd = BuildPrgWithStream([0, 0, 0, 36, 4, 3, 0]);
        PrgFile oddPrg = PrgFile.Parse(odd);
        Check(oddPrg.Errors.Any(e => e.Kind == "Malformed"),
            "an odd relocation byte other than 1 is a named Malformed error",
            string.Join("; ", oddPrg.Errors.Select(e => $"{e.Kind}:{e.Detail}")));
        byte[] outOfRange = BuildPrgWithStream([0, 0, 0, 36, 4, 1, 1, 4, 1, 2, 0]);
        PrgFile outPrg = PrgFile.Parse(outOfRange);
        Check(outPrg.Errors.Any(e => e.Kind == "OutOfRange"),
            "a fixup outside TEXT+DATA is a named OutOfRange error",
            string.Join("; ", outPrg.Errors.Select(e => $"{e.Kind}:{e.Detail}")));
        byte[] noTerminator = BuildPrgWithStream([0, 0, 0, 36, 4]);
        PrgFile noTermPrg = PrgFile.Parse(noTerminator);
        Check(noTermPrg.Errors.Any(e => e.Kind == "MissingTerminator"),
            "a relocation stream without a 0 terminator is a named MissingTerminator error");

        // ---- CLI prg ---------------------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("9. program — CLI prg envelope");

        string prgPath = WriteTemporary(prgBytes, ".prg");
        try
        {
            string output = RunCli("prg", prgPath);
            using JsonDocument document = JsonDocument.Parse(output);
            JsonElement root = document.RootElement;
            Check(root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("verdict").GetString() == "prg" &&
                  root.GetProperty("header").GetProperty("textSize").GetInt32() == 600 &&
                  root.GetProperty("header").GetProperty("absFlag").GetInt32() == 0 &&
                  root.GetProperty("relocations").GetProperty("count").GetInt32() == 3 &&
                  root.GetProperty("symbols").GetArrayLength() == 4,
                "CLI prg returns header, segments, symbols, relocations and verdict");
            Check(!output.Contains(prgPath, StringComparison.Ordinal) &&
                  !output.Contains(Path.GetTempPath(), StringComparison.Ordinal),
                "CLI prg's payload names no absolute host path");
            Check(RunCli("prg", prgPath) == output, "CLI prg is byte-stable across two runs");
        }
        finally
        {
            TryDelete(prgPath);
        }

        string notPrgPath = WriteTemporary(badMagic, ".prg");
        try
        {
            using var writer = new StringWriter();
            int exit = Cli.Run(["prg", notPrgPath], writer);
            string text = writer.ToString();
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            Check(exit == 0 && root.GetProperty("ok").GetBoolean() &&
                  root.GetProperty("verdict").GetString() == "not-prg" &&
                  root.GetProperty("magic").GetString() == "601B",
                "a packed/non-PRG fixture returns the verdict row (ok:true, verdict not-prg, magic 601B)",
                text.Trim());
        }
        finally
        {
            TryDelete(notPrgPath);
        }
    }

    // =========================================================================================
    // 10. #456 — the CFG's relocated-pointer seeds and the decompiler's one code/data gate
    // =========================================================================================

    static void PointerGateSection()
    {
        Console.WriteLine("10. program — the CFG's relocated pointer seeds are the code/data gate's (a data pointer is never a function)");

        // The RICK.PRG shape as a literal PRG: a one-function entry at 0x1001C (rts) and four
        // relocated pointers from DATA into the TEXT blob (0x1001E, 0x1002A, 0x10034, 0x1003C).
        // The pointers land on message bytes; a trial decode from them never reaches a terminator
        // in alignment with the other pointers, so the gate calls them data. An ungated CFG would
        // present four fake functions (code 14, unknown 80); the gated CFG has the entry alone.
        const uint loadBase = 0x0001_0000;
        uint entry = loadBase + 28;
        byte[] prg = BuildPointerGatePrg(loadBase);

        PrgFile parsed = PrgFile.Parse(prg);
        Cfg cfg = ControlFlow.Build(parsed, loadBase);
        DecompiledProject decompiled = Decompiler.Decompile(prg, loadBase);
        // The placed function's name is the header's text up to its parameter list.  Cut at the
        // first `(`, not at `(void)`: the v2 renderer writes `void f(params) uses(...) @ 0xADDR`
        // and a no-parameter function is `void f()`, so `IndexOf("(void)")` was -1 (#599 —
        // origin/main a3cf8880 aborted here; the old notation read `void f(void) @ 0xADDR`).
        string[] placedFunctions = decompiled.Statements
            .Split('\n')
            .Where(line => line.StartsWith("void ", StringComparison.Ordinal))
            .Select(line => line[..line.IndexOf('(')])
            .ToArray();
        Check(cfg.Functions.Select(function => function.Entry).SequenceEqual([entry]) &&
              placedFunctions.SequenceEqual(["void sub_0001001C"]) &&
              decompiled.Census.Functions == 1 && cfg.Blocks.Length == 1,
            "the CFG's function list equals the decompiler's placed functions: the entry only, not the four pointer targets in the data blob",
            $"cfg functions [{string.Join(", ", cfg.Functions.Select(function => function.Entry.ToString("X8")))}], decompiler placed [{string.Join(", ", placedFunctions)}], blocks {cfg.Blocks.Length}");

        Check(decompiled.Declarations.Contains("u8 d_0001001E[40] @ 0x0001001E", StringComparison.Ordinal) &&
              !decompiled.Statements.Contains("void sub_0001001E", StringComparison.Ordinal) &&
              !decompiled.Statements.Contains("void sub_0001002A", StringComparison.Ordinal),
            "the decompiler keeps the blob one placed data piece (d_0001001E[40]); none of the pointer targets is a placed function",
            decompiled.Declarations.Split('\n').FirstOrDefault(line => line.Contains("d_0001001E", StringComparison.Ordinal)) ?? string.Empty);

        Check(cfg.Coverage is { TotalBytes: 94, CodeBytes: 2, DataBytes: 0, UnknownBytes: 92 } &&
              cfg.UnknownRanges.Any(range => range.Address == entry + 2 && range.Bytes == 64 &&
                                             range.Reason == "decodes but is not reached from the entry or a seed"),
            "the CFG coverage row: code 2 (the entry's rts), unknown 92 (the data blob and the header/stream), not code 14",
            $"code {cfg.Coverage.CodeBytes}, data {cfg.Coverage.DataBytes}, unknown {cfg.Coverage.UnknownBytes}, ranges [{string.Join(" | ", cfg.UnknownRanges.Select(range => $"{range.Address:X8}/{range.Bytes} {range.Reason}"))}]");

        string path = WriteTemporary(prg, ".prg");
        try
        {
            string output = RunCli("cfg", path, "--base", "0x10000");
            using JsonDocument document = JsonDocument.Parse(output);
            JsonElement root = document.RootElement;
            Check(root.GetProperty("functions").GetArrayLength() == 1 &&
                  root.GetProperty("functions")[0].GetProperty("entry").GetString() == "0001001C" &&
                  root.GetProperty("coverage").GetProperty("codeBytes").GetInt32() == 2 &&
                  root.GetProperty("coverage").GetProperty("unknownBytes").GetInt32() == 92,
                "CLI cfg agrees: one function (0001001C), codeBytes 2, unknownBytes 92",
                output[..Math.Min(200, output.Length)]);
        }
        finally
        {
            TryDelete(path);
        }
    }

    static byte[] BuildPointerGatePrg(uint loadBase)
    {
        const int textSize = 42;
        const int dataSize = 16;
        byte[] text = new byte[textSize];
        text[0] = 0x4E;
        text[1] = 0x75;                                             // entry: rts
        byte[] blob = System.Text.Encoding.ASCII.GetBytes("RICK DANGEROUS\0rick.dat\0hello world!\0");
        Array.Copy(blob, 0, text, 2, Math.Min(blob.Length, 38));
        byte[] prg = new byte[28 + textSize + dataSize];
        WriteBE16(prg, 0, 0x601A);
        WriteBE32(prg, 2, textSize);
        WriteBE32(prg, 6, dataSize);
        WriteBE32(prg, 10, 0);
        WriteBE32(prg, 14, 0);
        WriteBE32(prg, 18, 0);
        WriteBE32(prg, 22, 0);
        WriteBE16(prg, 26, 0);
        Array.Copy(text, 0, prg, 28, textSize);
        // DATA: four pointers, stored as TEXT-relative offsets 2, 14, 24, 32 (the relocation adds execStart).
        uint[] offsets = [2, 14, 24, 32];
        for (int index = 0; index < offsets.Length; index++)
        {
            WriteBE32(prg, 28 + textSize + index * 4, offsets[index]);
        }

        // Relocation stream (offsets from TEXT's start): DATA's four slots at 42, 46, 50, 54.
        byte[] stream = RelocationStream.Encode([textSize, textSize + 4, textSize + 8, textSize + 12], out string? error);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }

        return [.. prg, .. stream];
    }

    // =========================================================================================
    // Literal fixtures
    // =========================================================================================

    static byte[] BuildDisk(bool ruleFiles = false, bool cycle = false)
    {
        var disk = new byte[Tracks * Sides * SectorsPerTrack * Sector];

        // ---- boot sector ----------------------------------------------------------------
        Span<byte> boot = disk.AsSpan(0, Sector);
        boot.Clear();
        boot[0] = 0x60;
        boot[1] = 0x3C;
        "MSDOS5.0"u8.CopyTo(boot[2..10]);
        WriteU16(boot, 0x0B, 512);
        boot[0x0D] = 2;
        WriteU16(boot, 0x0E, 1);
        boot[0x10] = 2;
        WriteU16(boot, 0x11, RootEntries);
        WriteU16(boot, 0x13, TotalSectors);
        boot[0x15] = 0xF9;
        WriteU16(boot, 0x16, FatSectors);
        WriteU16(boot, 0x18, SectorsPerTrack);
        WriteU16(boot, 0x1A, Sides);
        boot[0x24] = 0;
        boot[0x26] = 0x29;
        WriteU32(boot, 0x27, 0x20261219);
        "THE ST     "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);
        boot[0x3E] = 0x4E;
        boot[0x3F] = 0x75;

        int sum = 0;
        for (int word = 0; word < 255; word++)
        {
            sum = (sum + ((disk[word * 2] << 8) | disk[word * 2 + 1])) & 0xFFFF;
        }

        int fix = (0x1234 - sum) & 0xFFFF;
        disk[510] = (byte)(fix >> 8);
        disk[511] = (byte)fix;

        // ---- FAT (both copies): media mark and cluster chains ----------------------------
        WriteFatEntry(disk, 0, 0, 0xFF9);
        WriteFatEntry(disk, 0, 1, 0xFFF);
        WriteFatEntry(disk, 1, 0, 0xFF9);
        WriteFatEntry(disk, 1, 1, 0xFFF);

        void SetChain(int from, int to)
        {
            WriteFatEntry(disk, 0, from, to);
            WriteFatEntry(disk, 1, from, to);
        }

        // HELLO.TXT: 2 -> 3 -> $FF8 (1500 bytes)
        SetChain(2, 3);
        SetChain(3, 0xFF8);
        byte[] hello = Payload(1500);
        WriteCluster(disk, 2, hello, 0, 1024);
        WriteCluster(disk, 3, hello, 1024, 476);

        // AUTO: cluster 4; TEST.PRG: cluster 5 (12 bytes); DATA: cluster 6; NEST.TXT: cluster 7 (5 bytes)
        SetChain(4, 0xFFF);
        SetChain(5, 0xFFF);
        SetChain(6, 0xFFF);
        SetChain(7, 0xFFF);
        WriteCluster(disk, 5, Payload(12), 0, 12);
        WriteCluster(disk, 7, Payload(5), 0, 5);

        // ---- AUTO directory (cluster 4) --------------------------------------------------
        int autoOffset = DataOffset(4);
        WriteEntry(disk, autoOffset + 0, ".", "", 0x10, 4, 0);
        WriteEntry(disk, autoOffset + 32, "..", "", 0x10, 0, 0);
        WriteEntry(disk, autoOffset + 64, "TEST", "PRG", 0x20, 5, 12);
        WriteEntry(disk, autoOffset + 96, "DATA", "", 0x10, 6, 0);
        if (cycle)
        {
            WriteEntry(disk, autoOffset + 128, "SELF", "", 0x10, 4, 0);
        }

        // ---- AUTO/DATA directory (cluster 6) ---------------------------------------------
        int dataOffset = DataOffset(6);
        WriteEntry(disk, dataOffset + 0, ".", "", 0x10, 6, 0);
        WriteEntry(disk, dataOffset + 32, "..", "", 0x10, 4, 0);
        WriteEntry(disk, dataOffset + 64, "NEST", "TXT", 0x20, 7, 5);

        // ---- root directory --------------------------------------------------------------
        int root = RootSector * Sector;
        WriteEntry(disk, root + 0, "HELLO", "TXT", 0x20, 2, 1500);
        WriteEntry(disk, root + 32, "AUTO", "", 0x10, 4, 0);
        WriteEntry(disk, root + 64, "THE ST", "", 0x08, 0, 0);
        WriteDeletedEntry(disk, root + 96, "GONE", "TXT");

        if (ruleFiles)
        {
            WriteEntry(disk, root + 128, "BADLINK", "BIN", 0x20, 8, 10);
            SetChain(8, 0xFF7);
            WriteEntry(disk, root + 160, "FREE", "BIN", 0x20, 9, 10);
            WriteFatEntry(disk, 0, 9, 0x000);
            WriteFatEntry(disk, 1, 9, 0x000);
            WriteEntry(disk, root + 192, "OUT", "BIN", 0x20, 10, 10);
            SetChain(10, 0x800);
            WriteEntry(disk, root + 224, "SHORT", "BIN", 0x20, 11, 2000);
            SetChain(11, 0xFFF);
        }

        return disk;
    }

    static byte[] BuildPrg() => BuildPrgWithStream([0, 0, 0, 8, 4, 1, 1, 4, 0]);

    static byte[] BuildPrgWithStream(byte[] stream)
    {
        const int tsize = 600;
        const int dsize = 24;
        const int bsize = 100;
        const int ssize = 56;
        const int headerSize = 28;
        int symbolsOffset = headerSize + tsize + dsize;
        int relocOffset = symbolsOffset + ssize;
        var prg = new byte[relocOffset + stream.Length];

        WriteBE16(prg, 0, 0x601A);
        WriteBE32(prg, 2, tsize);
        WriteBE32(prg, 6, dsize);
        WriteBE32(prg, 10, bsize);
        WriteBE32(prg, 14, ssize);
        WriteBE32(prg, 18, 0);
        WriteBE32(prg, 22, 0);
        WriteBE16(prg, 26, 0);

        // TEXT: move.l #$00001234,d0 ; cmpi.l #$00007832,d0 ; ...
        WriteBE16(prg, 28, 0x203C);
        WriteBE32(prg, 30, 0x00001234);
        WriteBE16(prg, 34, 0x0C80);
        WriteBE32(prg, 36, 0x00007832);
        WriteBE32(prg, 40, 0x00000010);
        WriteBE32(prg, 552, 0x00000020);

        // DRI symbols (14 bytes each): name[8], type, value
        WriteSymbol(prg, symbolsOffset + 0, "main", 0x8200, 0);
        WriteSymbol(prg, symbolsOffset + 14, "data_sym", 0x8400, 4);
        WriteSymbol(prg, symbolsOffset + 28, "bss_sym", 0x8100, 10);
        WriteSymbol(prg, symbolsOffset + 42, "abs_sym", 0x8000, 0x1234);

        Array.Copy(stream, 0, prg, relocOffset, stream.Length);
        return prg;
    }

    static void WriteSymbol(byte[] target, int offset, string name, int type, int value)
    {
        Span<byte> field = target.AsSpan(offset, 8);
        field.Clear();
        Encoding.ASCII.GetBytes(name).CopyTo(field);
        WriteBE16(target, offset + 8, type);
        WriteBE32(target, offset + 10, value);
    }

    static byte[] Payload(int length)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 37 + 11) & 0xFF);
        }

        return bytes;
    }

    static int DataOffset(int cluster) => (DataSector + ((cluster - 2) * 2)) * Sector;

    static void WriteCluster(byte[] disk, int cluster, byte[] payload, int payloadOffset, int count)
    {
        int at = DataOffset(cluster);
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
        string paddedName = name.PadRight(8)[..8];
        string paddedExtension = extension.PadRight(3)[..3];
        Encoding.ASCII.GetBytes(paddedName).CopyTo(entry[..8]);
        Encoding.ASCII.GetBytes(paddedExtension).CopyTo(entry.Slice(8, 3));
        entry[11] = (byte)attributes;
        WriteU16(entry, 26, cluster);
        WriteU32(entry, 28, size);
    }

    static void WriteDeletedEntry(byte[] disk, int offset, string name, string extension)
    {
        WriteEntry(disk, offset, name, extension, 0x20, 0, 0);
        disk[offset] = 0xE5;
    }

    static void WriteU16(Span<byte> target, int offset, int value)
    {
        target[offset] = (byte)value;
        target[offset + 1] = (byte)(value >> 8);
    }

    static void WriteU16(byte[] target, int offset, int value) => WriteU16(target.AsSpan(), offset, value);

    static void WriteU32(Span<byte> target, int offset, uint value)
    {
        target[offset] = (byte)value;
        target[offset + 1] = (byte)(value >> 8);
        target[offset + 2] = (byte)(value >> 16);
        target[offset + 3] = (byte)(value >> 24);
    }

    static void WriteU32(byte[] target, int offset, uint value) => WriteU32(target.AsSpan(), offset, value);

    static void WriteU32(byte[] target, int offset, int value) => WriteU32(target.AsSpan(), offset, (uint)value);

    static void WriteU32(Span<byte> target, int offset, int value) => WriteU32(target, offset, (uint)value);

    static void WriteBE16(byte[] target, int offset, int value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    static void WriteBE32(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    static void WriteBE32(byte[] target, int offset, int value) => WriteBE32(target, offset, (uint)value);

    static string WriteTemporary(byte[] bytes, string extension)
    {
        string path = Path.Combine(Path.GetTempPath(),
            $"the-st-volume-{Environment.ProcessId}-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, bytes);
        return path;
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
