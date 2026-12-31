// ============================================================================================
// check-pexec — #719: `boot --pexec FRAME:PROGRAM` starts a GEMDOS program through the VBL queue
//
// The fixture is a literal 720 KB FAT12 volume built here (no committed image, no owner disk —
// ADR 0010 §4): no boot code, a root-level PEXEC.PRG whose TEXT is 38 bytes:
//   move.l #$5A5AC0DE,$0000F000   the marker
//   move.w sr,d1 ; move.w d1,$0000F004   the SR the child started at (#734)
//   move.w #7,-(sp) ; trap #1 ; addq.l #2,sp   GEMDOS Crawcin — a console read (#734)
//   move.l #$DEADBEEF,$0000F008   the second marker, written after the key returns (#734)
//   bra.s *                       it owns the machine after that
//
// The run boots EmuTOS 1.4 to the desktop, `--pexec 600:A:\PEXEC.PRG` posts the stub into the
// first free `_vblqueue` slot at that frame boundary, and the guest's VBL handler jsr's it:
// GEMDOS Pexec(0) loads the program, whose own first instruction writes the marker at $F000.
// What is graded:
//   * the fixture parses as a FAT12 volume with the one file (BPB, FAT chain 2 → $FFF, root name);
//   * the program run: the desktop was reached, run.state carries `pexec=600 A:\PEXEC.PRG
//     (stub at $…, …; vblqueue slot N at $…), slot_after=00000000` — the stub's own `clr.l slot.l`
//     cleared the slot, so the VBL calls it once and not every VBL;
//   * `--peek F000:4` reads 5A5A C0DE — the program really ran;
//   * #734: `--peek F004:2` reads a child SR whose IPL is 3 — `move.w #$2300,sr` in the stub gives
//     the EmuTOS child SR 0x0300 (proc_go: `sp->sr = get_sr() & 0x0700`); the old `move.w #$2700,sr`
//     leaves 0x0700 (IPL 7);
//   * #734: the GEMDOS Crawcin returns after `--scancode 0x39:700:704` (Space) and the program
//     writes DEAD BEEF at $F008, `stuck_frames=0` — an IPL-7 child stops at stop #$2700 inside
//     bconin2 and never writes it;
//   * the control run without `--pexec` reads 0000 0000 at $F000/$F008, 0000 at $F004, `pexec=none`;
//   * two runs of the same schedule read the same marker (deterministic).
// ============================================================================================

using System.Globalization;
using TheST.Emulator.Analysis;

namespace TheST.Harness;

internal static class PexecChecks
{
    const int Sector = 512;
    const int Tracks = 80;
    const int Sides = 2;
    const int SectorsPerTrack = 9;
    const int Frames = 900;
    const int PexecFrame = 600;
    const int KeyFrame = 700;                                  // the Space that answers Crawcin (#734)
    const string Program = @"A:\PEXEC.PRG";
    const string Marker = "5a5a c0de";
    const string SecondMarker = "dead beef";
    const uint SrCell = 0xF004;                                // the child's starting SR (#734)
    const uint SecondMarkerCell = 0xF008;                      // written after Crawcin returns (#734)

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        Console.WriteLine("check-pexec — #719: boot --pexec starts a GEMDOS PRG through the VBL queue, no click");

        string directory = Path.Combine(Path.GetTempPath(), $"the-st-pexec-{Environment.ProcessId}");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }

        Directory.CreateDirectory(directory);
        string diskPath = Path.Combine(directory, "pexec-fixture.st");
        try
        {
            byte[] prg = FixtureProgram();
            byte[] disk = BuildFixture(prg);
            File.WriteAllBytes(diskPath, disk);
            TheFixture(diskPath, prg);

            (string State, string Probes, int Exit) run = BootOnce(diskPath, directory, "program", pexec: true);
            (string State, string Probes, int Exit) control = BootOnce(diskPath, directory, "control", pexec: false);
            (string State, string Probes, int Exit) second = BootOnce(diskPath, directory, "again", pexec: true);

            Console.WriteLine();
            Console.WriteLine("1. the program run — --pexec at the frame boundary, the guest's VBL calls the stub");
            string desktop = StateValue(run.State, "frames_to_desktop");
            Check(desktop != "never" && desktop != "(absent)",
                "the boot reaches the EmuTOS desktop with the fixture in drive A (frames_to_desktop)", $"frames_to_desktop={desktop}, exit {run.Exit}");
            string pexec = StateValue(run.State, "pexec");
            Check(pexec.StartsWith($"{PexecFrame} {Program} (stub at $", StringComparison.Ordinal),
                $"run.state carries `pexec={PexecFrame} {Program} (stub at $…, vblqueue slot N at $…)`", pexec);
            Check(pexec.Contains("slot_after=00000000", StringComparison.Ordinal),
                "the stub's own clr.l cleared its VBL queue slot — one call, not every VBL", pexec);
            Check(PeekWords(run.Probes, 0xF000, 2) == Marker,
                "the program ran: the marker at $F000 reads 5A5A C0DE (its own first instruction)", PeekText(run.Probes, 0xF000));
            Check(second.Exit == run.Exit && PeekWords(second.Probes, 0xF000, 2) == Marker
                  && StateValue(second.State, "pexec") == pexec,
                "a second run of the same schedule reads the same marker and the same pexec state", PeekText(second.Probes, 0xF000));

            Console.WriteLine();
            Console.WriteLine("2. the child's own SR, and a GEMDOS console read — #734");
            string srWord = PeekWords(run.Probes, SrCell, 1);
            bool srRead = int.TryParse(srWord, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int sr);
            Check(srRead && (sr & 0x2700) == 0x0300,
                "the child's first instruction reads SR & 0x2700 == 0x0300 (user mode, IPL 3 — the desktop's GEMDOS mask); a stub at #$2700 leaves 0x0700, IPL 7",
                srRead ? "SR " + srWord + " at $" + SrCell.ToString("x6", CultureInfo.InvariantCulture) + ", & 0x2700 = " + (sr & 0x2700).ToString("X4", CultureInfo.InvariantCulture) : "F004 reads '" + srWord + "'");
            string secondMarker = PeekWords(run.Probes, SecondMarkerCell, 2);
            string stuck = StateValue(run.State, "stuck_frames");
            Check(secondMarker == SecondMarker && stuck == "0",
                "GEMDOS Crawcin returned after the posted Space: the second marker at $F008 reads DEAD BEEF, stuck_frames=0 (an IPL-7 child stops at stop #$2700 inside bconin2 and never writes it)",
                "F008 " + secondMarker + ", stuck_frames=" + stuck + ", exit " + run.Exit.ToString(CultureInfo.InvariantCulture));

            Console.WriteLine();
            Console.WriteLine("3. the control run — no --pexec, no marker");
            Check(control.Exit == 0, "the control run reaches the desktop too (exit 0)", $"exit {control.Exit}");
            Check(StateValue(control.State, "pexec") == "none", "run.state reads pexec=none without the flag",
                StateValue(control.State, "pexec"));
            Check(PeekWords(control.Probes, 0xF000, 2) == "0000 0000" && PeekWords(control.Probes, SrCell, 1) == "0000"
                  && PeekWords(control.Probes, SecondMarkerCell, 2) == "0000 0000",
                "without --pexec the cells at $F000/$F004/$F008 read 0000 — the flag is what ran the program",
                PeekText(control.Probes, 0xF000));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
            }
        }

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-pexec PASS");
            return 0;
        }

        Console.WriteLine($"check-pexec FAIL — {_failures} failing");
        return 1;
    }

    // ---- the fixture ---------------------------------------------------------------------------

    /// <summary>
    /// The 66-byte program: 28-byte header (TEXT 38 bytes, no DATA/BSS/SYMBOLS/relocations) + TEXT.
    /// </summary>
    static byte[] FixtureProgram()
    {
        byte[] text =
        [
            0x23, 0xFC, 0x5A, 0x5A, 0xC0, 0xDE, 0x00, 0x00, 0xF0, 0x00,   // move.l #$5A5AC0DE,$0000F000
            0x40, 0xC1,                                                     // move.w sr,d1
            0x33, 0xC1, 0x00, 0x00, 0xF0, 0x04,                             // move.w d1,$0000F004   the starting SR
            0x3F, 0x3C, 0x00, 0x07,                                         // move.w #7,-(sp)       GEMDOS Crawcin
            0x4E, 0x41,                                                     // trap #1
            0x54, 0x8F,                                                     // addq.l #2,sp
            0x23, 0xFC, 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x00, 0xF0, 0x08,   // move.l #$DEADBEEF,$0000F008
            0x60, 0xFE,                                                     // bra.s *
        ];
        var prg = new byte[PrgFile.HeaderLength + text.Length];
        WriteBe16(prg, 0, PrgFile.Magic);
        WriteBe32(prg, 2, (uint)text.Length);
        text.CopyTo(prg, PrgFile.HeaderLength);
        return prg;
    }

    static byte[] BuildFixture(byte[] prg)
    {
        var disk = new byte[Tracks * Sides * SectorsPerTrack * Sector];

        // BPB at sector 0 — no boot code, so TOS's boot check leaves the sector alone and GEMDOS boots.
        Span<byte> boot = disk.AsSpan(0, Sector);
        WriteU16(boot, 0x0B, Sector);
        boot[0x0D] = 2;                                        // sectors/cluster
        WriteU16(boot, 0x0E, 1);                               // reserved sectors
        boot[0x10] = 2;                                        // FATs
        WriteU16(boot, 0x11, 112);                             // root entries
        WriteU16(boot, 0x13, Tracks * Sides * SectorsPerTrack);
        boot[0x15] = 0xF9;
        WriteU16(boot, 0x16, 3);                               // sectors/FAT
        WriteU16(boot, 0x18, SectorsPerTrack);
        WriteU16(boot, 0x1A, Sides);

        // FAT12 (both copies): $FF9 media, $FFF entry 1, and entry 2 → $FFF (the program's one cluster).
        byte[] fat = new byte[3 * Sector];
        fat[0] = 0xF9;
        fat[1] = 0xFF;
        fat[2] = 0xFF;
        fat[3] = 0xFF;
        fat[4] = 0x0F;
        fat.CopyTo(disk, 1 * Sector);
        fat.CopyTo(disk, 4 * Sector);

        // Root (sectors 7..13): PEXEC.PRG → cluster 2 (data starts at sector 14), size = the program.
        int root = 7 * Sector;
        "PEXEC   PRG"u8.CopyTo(disk.AsSpan(root, 11));
        disk[root + 0x0B] = 0x20;                              // archive
        WriteU16(disk.AsSpan(root), 0x1A, 2);
        WriteU32(disk.AsSpan(root), 0x1C, (uint)prg.Length);

        prg.CopyTo(disk, 14 * Sector);
        return disk;
    }

    static void TheFixture(string diskPath, byte[] prg)
    {
        Console.WriteLine();
        Console.WriteLine("0. the fixture — a literal 720 KB FAT12 volume with a root PEXEC.PRG");
        Check(File.ReadAllBytes(diskPath).Length == Tracks * Sides * SectorsPerTrack * Sector,
            "the image is 80 × 2 × 9 × 512 bytes", $"{new FileInfo(diskPath).Length:N0} bytes");
        Volume volume = Volume.Open(TheST.Emulator.Media.DiskImageLoader.Open(diskPath));
        Check(volume.Report.Bootable == false && volume.Files.Length == 1 && volume.Files[0].Name == "PEXEC.PRG",
            "the volume parses (Volume.Open): not bootable, one root file, PEXEC.PRG",
            $"{volume.Files.Length} file(s), boot checksum ${volume.Report.BootChecksum:x4}");
        PrgFile parsed = PrgFile.Parse(prg);
        Check(parsed.Verdict == PrgVerdict.Prg && parsed.Text.Length == 38 && parsed.Data.Length == 0,
            "the program parses as a GEMDOS PRG (magic $601A, TEXT 38 bytes, no DATA)",
            $"verdict {parsed.Verdict}, TEXT {parsed.Text.Length} bytes");
    }

    // ---- the boot ------------------------------------------------------------------------------

    static (string State, string Probes, int Exit) BootOnce(string diskPath, string directory, string label, bool pexec)
    {
        string outDir = Path.Combine(directory, label);
        Directory.CreateDirectory(outDir);
        var arguments = new List<string>
        {
            "--floppy", diskPath,
            "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--keep-frames",
            "--peek", "F000:4",
            "--peek", "F004:2",
            "--peek", "F008:4",
            "--out", outDir,
        };
        if (pexec)
        {
            arguments.Add("--pexec");
            arguments.Add($"{PexecFrame.ToString(CultureInfo.InvariantCulture)}:{Program}");
            arguments.Add("--scancode");
            arguments.Add($"0x39:{KeyFrame.ToString(CultureInfo.InvariantCulture)}:{(KeyFrame + 4).ToString(CultureInfo.InvariantCulture)}");
        }

        TextWriter original = Console.Out;
        var captured = new StringWriter(CultureInfo.InvariantCulture);
        int exit;
        try
        {
            Console.SetOut(captured);
            exit = BootCommand.Run(arguments.ToArray());
        }
        finally
        {
            Console.SetOut(original);
        }

        string state = File.Exists(Path.Combine(outDir, "run.state")) ? File.ReadAllText(Path.Combine(outDir, "run.state")) : string.Empty;
        string probes = File.Exists(Path.Combine(outDir, "probes.log")) ? File.ReadAllText(Path.Combine(outDir, "probes.log")) : string.Empty;
        return (state, probes, exit);
    }

    static string PeekText(string probes, uint address)
    {
        string tag = $"peek {address:x6}";
        foreach (string line in probes.Split('\n'))
        {
            if (line.StartsWith(tag, StringComparison.Ordinal))
            {
                return line.Trim();
            }
        }

        return "(no peek line)";
    }

    /// <summary>Words in the first 4-byte peek line of the address, lower-case 4-digit hex, space-separated.</summary>
    static string PeekWords(string probes, uint address, int count)
    {
        string tag = $"peek {address:x6}  ";
        foreach (string line in probes.Split('\n'))
        {
            if (line.StartsWith(tag, StringComparison.Ordinal))
            {
                string body = line[tag.Length..].TrimStart();
                string[] words = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return words.Length >= count ? string.Join(' ', words.Take(count)) : body;
            }
        }

        return "(no peek line)";
    }

    static string StateValue(string state, string key)
    {
        foreach (string line in state.Split('\n'))
        {
            if (line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                return line[(key.Length + 1)..].Trim();
            }
        }

        return "(absent)";
    }

    // The BPB, the FAT and the directory entry are DOS little-endian; a PRG's header is big-endian.
    static void WriteU16(Span<byte> target, int at, int value)
    {
        target[at] = (byte)value;
        target[at + 1] = (byte)(value >> 8);
    }

    static void WriteU16(byte[] target, int at, int value) => WriteU16(target.AsSpan(), at, value);

    static void WriteU32(Span<byte> target, int at, uint value)
    {
        target[at] = (byte)value;
        target[at + 1] = (byte)(value >> 8);
        target[at + 2] = (byte)(value >> 16);
        target[at + 3] = (byte)(value >> 24);
    }

    static void WriteU32(byte[] target, int at, uint value) => WriteU32(target.AsSpan(), at, value);

    static void WriteBe16(Span<byte> target, int at, int value)
    {
        target[at] = (byte)(value >> 8);
        target[at + 1] = (byte)value;
    }

    static void WriteBe16(byte[] target, int at, int value) => WriteBe16(target.AsSpan(), at, value);

    static void WriteBe32(Span<byte> target, int at, uint value)
    {
        target[at] = (byte)(value >> 24);
        target[at + 1] = (byte)(value >> 16);
        target[at + 2] = (byte)(value >> 8);
        target[at + 3] = (byte)value;
    }

    static void WriteBe32(byte[] target, int at, uint value) => WriteBe32(target.AsSpan(), at, value);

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
