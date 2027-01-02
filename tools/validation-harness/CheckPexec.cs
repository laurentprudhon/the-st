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
    const string GameplayHash = "a9d582318428671912784656ac0b62828050e60294e8332c940ac9129ff025af";
    const uint SrCell = 0xF004;                                // the child's starting SR (#734)
    const uint SecondMarkerCell = 0xF008;                      // written after Crawcin returns (#734)

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        Console.WriteLine("check-pexec — #719: boot --pexec starts a GEMDOS PRG through the VBL queue, no click");

        string? tosRom = null;
        string? al12Path = null;
        for (int index = 0; index + 1 < args.Length; index++)
        {
            if (args[index] == "--tos")
            {
                tosRom = args[index + 1];
            }
            else if (args[index] == "--al12")
            {
                al12Path = args[index + 1];
            }
        }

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

            Console.WriteLine();
            Console.WriteLine("4. a child that loses the disk — #742 (R7 = $3E deselects drive A; the GEMDOS Fread times out and the alert is named)");
            string stuckPath = Path.Combine(directory, "stuck-fixture.st");
            File.WriteAllBytes(stuckPath, BuildFixture(StuckProgram()));
            (string State, string Probes, int Exit) diskless = BootOnce(stuckPath, directory, "stuck", pexec: true, frames: 1500, scancode: false);
            string stuckState = StateValue(diskless.State, "pexec_state");
            Check(diskless.Exit == 3 && stuckState.StartsWith("child in a GEMDOS trap:", StringComparison.Ordinal)
                  && stuckState.Contains("critical-error alert pending", StringComparison.Ordinal),
                "boot stops with the alert named (exit 3) and run.state carries `pexec_state=child in a GEMDOS trap … critical-error alert pending`",
                $"exit {diskless.Exit}, pexec_state={stuckState}");
            string handle = PeekWords(diskless.Probes, 0xF080, 2);
            string firstRead = PeekWords(diskless.Probes, 0xF084, 2);
            string postTrap = PeekWords(diskless.Probes, 0xF088, 2);
            string secondRead = PeekWords(diskless.Probes, 0xF090, 2);
            Check(handle.StartsWith("0000 ", StringComparison.Ordinal) && handle != "0000 0000"
                  && firstRead == "0000 0200" && secondRead == "0000 0000" && postTrap == "0000 0000",
                "the Fopen returned a handle ($F080), the first Fread read 512 bytes ($F084 = 0200), and the second Fread's witness ($F090) and the post-trap marker ($F088) stay 0000 — the GEMDOS trap never returned",
                $"F080 {handle}, F084 {firstRead}, F088 {postTrap}, F090 {secondRead}, frames_run={StateValue(diskless.State, "frames_run")}");
            Check(StateValue(diskless.State, "cpu_state") == "running" && StateValue(diskless.State, "stuck_frames") == "0",
                "the machine keeps advancing (cpu_state=running, stuck_frames=0) — the state is named by pexec_state, not by a stuck CPU",
                $"cpu_state={StateValue(diskless.State, "cpu_state")}, stuck_frames={StateValue(diskless.State, "stuck_frames")}");

            Console.WriteLine();
            Console.WriteLine("5. the TOS 1.62 desktop row — the poll of $FFFC02 must see $39, and DMA sound playing is not a monitor change (#758)");
            string pollPath = Path.Combine(directory, "poll-fixture.st");
            File.WriteAllBytes(pollPath, BuildFixture(PollProgram()));
            (string State, string Probes, int Exit) emuPoll = BootOnce(pollPath, directory, "poll-emutos",
                pexec: true, frames: 1200, pexecFrame: 600, keyFrame: 700);
            Check(PeekWords(emuPoll.Probes, 0xF010, 2) == Marker,
                "the EmuTOS twin: a fixture that turns DMA sound on and polls $FFFC02 sees $39 and writes its marker at $F010",
                PeekText(emuPoll.Probes, 0xF010) + ", exit " + emuPoll.Exit.ToString(CultureInfo.InvariantCulture));

            if (tosRom is null || al12Path is null)
            {
                Console.WriteLine("   skip  the TOS 1.62 twin needs --tos <tos162uk.rom> --al12 <Atari Legend v1.2 .st>: TOS 1.62's GEMDOS refuses Pexec from the supervisor VBL stub (returned -66 EACCDN), so the real AUTO/DMINTR.PRG on the owner's image is graded instead (ADR 0010 §4)");
            }
            else
            {
                // TOS 1.62: GEMDOS Pexec called from the VBL stub returns -66 (EACCDN), so no synthetic PRG
                // can run under the TOS desktop; grade the real AUTO program instead: Space@1000 dismisses
                // DMINTR (which polls $FFFC02), n@2500 picks NORMAL, click (252,54)@6500 enters the game.
                string tosOut = Path.Combine(directory, "al12-tos");
                Directory.CreateDirectory(tosOut);
                string framePpm = Path.Combine(tosOut, "frame.ppm");
                var tosArgs = new List<string>
                {
                    "--floppy", al12Path,
                    "--tos", tosRom,
                    "--frames", "16000",
                    "--scancode", "0x39:1000:1004",
                    "--scancode", "0x31:2500:2504",
                    "--click", "6500:252:54",
                    "--frame-out", framePpm,
                    "--out", tosOut,
                };
                TextWriter originalOut = Console.Out;
                var capturedOut = new StringWriter(CultureInfo.InvariantCulture);
                int exit;
                try
                {
                    Console.SetOut(capturedOut);
                    exit = BootCommand.Run(tosArgs.ToArray());
                }
                finally
                {
                    Console.SetOut(originalOut);
                }

                string got = File.Exists(framePpm)
                    ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(framePpm))).ToLowerInvariant()
                    : "(no frame.ppm)";
                Check(got == GameplayHash,
                    "TOS 1.62 desktop+AUTO: DMA sound active does not read as a monitor change, Space@1000 dismisses DMINTR, n@2500 picks NORMAL and click@6500 enters gameplay (PPM digest a9d58231…)",
                    "frame.ppm sha256 " + got[..Math.Min(16, got.Length)] + "… (wanted " + GameplayHash[..16] + "…), boot exit " + exit.ToString(CultureInfo.InvariantCulture)
                    + " (the desktop probe reads 'never' on a floppy A: with AUTO, as for any game disk)");
            }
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

    /// <summary>
    /// #742's program: R7 = $7E (port A output), R14 = $7E (the port-A latch EmuTOS's own
    /// set_psg_porta overwrites when it selects a drive), Fopen("A:\PEXEC.PRG", 0)
    /// and a first Fread(512) that succeeds ($F084 = $200) and leaves the drive's motor on and the
    /// first sector in GEMDOS's buffer; then R14 = $BD (drive A, side 0) and R7 = $3E — the ordinary
    /// "tone A on, noise off" mixer value, bit 6 clear, so port A turns input and drive A is
    /// deselected — then a second Fread(512) for the next sector, which needs the disk: the floppy
    /// timeout asks the AES for the "Drive A: is not responding" alert and the GEMDOS trap never
    /// returns. The witness at $F090 (Fread's return) and the marker at $F088 stay 0
    /// (design/disk-path.md §5.3). The TEXT is padded past one sector so the second read is a disk
    /// access, not a buffer hit.
    /// </summary>
    static byte[] StuckProgram()
    {
        byte[] core =
        [
            0x13, 0xFC, 0x00, 0x07, 0x00, 0xFF, 0x88, 0x00, 0x13, 0xFC, 0x00, 0x7E,   // move.b #$07,$FF8800 ; move.b #$7E,$FF8802  R7 = port A/B outputs
            0x00, 0xFF, 0x88, 0x02, 0x13, 0xFC, 0x00, 0x0E, 0x00, 0xFF, 0x88, 0x00,   // ... ; move.b #$0E,$FF8800  R14
            0x13, 0xFC, 0x00, 0x7E, 0x00, 0xFF, 0x88, 0x02, 0x30, 0x3C, 0x00, 0x00,   // move.b #$7E,$FF8802  drive A, side 0 ; move.w #0,d0
            0x3F, 0x00, 0x48, 0x7A, 0x00, 0x7C, 0x3F, 0x3C, 0x00, 0x3D, 0x4E, 0x41,   // move.w d0,-(sp) ; pea name(pc) ; move.w #$3D,-(sp) ; GEMDOS Fopen
            0x23, 0xC0, 0x00, 0x00, 0xF0, 0x80, 0x50, 0x8F, 0x2F, 0x3C, 0x00, 0x00,   // move.l d0,$F080 ; addq.l #8,sp ; move.l #$8000,-(sp)
            0x80, 0x00, 0x2F, 0x3C, 0x00, 0x00, 0x02, 0x00, 0x3F, 0x00, 0x3F, 0x3C,   // ... buf ; move.l #512,-(sp) ; move.w d0,-(sp) ; move.w #$3F,-(sp)
            0x00, 0x3F, 0x4E, 0x41, 0x23, 0xC0, 0x00, 0x00, 0xF0, 0x84, 0x58, 0x8F,   // GEMDOS Fread ; move.l d0,$F084 ; addq.l #12,sp
            0x13, 0xFC, 0x00, 0x0E, 0x00, 0xFF, 0x88, 0x00, 0x13, 0xFC, 0x00, 0xBD,   // move.b #$0E,$FF8800 ; move.b #$BD,$FF8802  R14 = drive A, side 0
            0x00, 0xFF, 0x88, 0x02, 0x13, 0xFC, 0x00, 0x07, 0x00, 0xFF, 0x88, 0x00,   // ... ; move.b #$07,$FF8800  R7
            0x13, 0xFC, 0x00, 0x3E, 0x00, 0xFF, 0x88, 0x02, 0x20, 0x39, 0x00, 0x00,   // move.b #$3E,$FF8802  bit 6 clear — the mixer value that loses the disk ; move.l $F080,d0
            0xF0, 0x80, 0x2F, 0x3C, 0x00, 0x00, 0x80, 0x00, 0x2F, 0x3C, 0x00, 0x00,   // ... handle ; move.l #$8000,-(sp) ; move.l #512,-(sp)
            0x02, 0x00, 0x3F, 0x00, 0x3F, 0x3C, 0x00, 0x3F, 0x4E, 0x41, 0x23, 0xC0,   // ... count ; move.w d0,-(sp) ; move.w #$3F,-(sp) ; GEMDOS Fread
            0x00, 0x00, 0xF0, 0x90, 0x58, 0x8F, 0x23, 0xFC, 0xDE, 0xAD, 0xBE, 0xEF,   // move.l d0,$F090 ; addq.l #12,sp ; move.l #$DEADBEEF,$F088)
            0x00, 0x00, 0xF0, 0x88, 0x60, 0x00, 0xFF, 0xFE, 0x41, 0x3A, 0x5C, 0x50,   // ... ; bra * ; "A:\PEXEC.PRG"
            0x45, 0x58, 0x45, 0x43, 0x2E, 0x50, 0x52, 0x47, 0x00,
        ];
        var text = new byte[core.Length + 1100];   // past two 512-byte sectors (two 1024-byte clusters): the second Fread hits a sector Pexec did not leave cached
        core.CopyTo(text, 0);
        var prg = new byte[PrgFile.HeaderLength + text.Length];
        WriteBe16(prg, 0, PrgFile.Magic);
        WriteBe32(prg, 2, (uint)text.Length);
        text.CopyTo(prg, PrgFile.HeaderLength);
        return prg;
    }

    /// <summary>
    /// #758's program: turns DMA sound on for a repeating frame (SCNTL = $03, base $200, top $240),
    /// so TOS 1.62's VBL monitor check reads GPIP7 XOR XSINT, then polls the IKBD ACIA data register
    /// $FFFC02 exactly as DMINTR does and writes $5A5AC0DE at $F010 when it reads $39. A machine
    /// whose GPIP7 is not XORed with the active line reads the colour tube as monochrome, switches
    /// to high resolution and reboots, and the marker is never written.
    /// </summary>
    static byte[] PollProgram()
    {
        byte[] text =
        [
            0x13, 0xFC, 0x00, 0x00, 0xFF, 0xFF, 0x89, 0x01,   // move.b #0,$FFFF8901     SCNTL off
            0x13, 0xFC, 0x00, 0x00, 0xFF, 0xFF, 0x89, 0x03,   // base high 0
            0x13, 0xFC, 0x00, 0x10, 0xFF, 0xFF, 0x89, 0x05,   // base mid $10
            0x13, 0xFC, 0x00, 0x00, 0xFF, 0xFF, 0x89, 0x07,   // base low 0      -> $001000
            0x13, 0xFC, 0x00, 0x02, 0xFF, 0xFF, 0x89, 0x0F,   // top high 2
            0x13, 0xFC, 0x00, 0x10, 0xFF, 0xFF, 0x89, 0x11,   // top mid $10
            0x13, 0xFC, 0x00, 0x00, 0xFF, 0xFF, 0x89, 0x13,   // top low 0       -> $021000 (more than a frame)
            0x13, 0xFC, 0x00, 0x03, 0xFF, 0xFF, 0x89, 0x01,   // move.b #$03,$FFFF8901   play + repeat
            0x10, 0x39, 0xFF, 0xFF, 0xFC, 0x02,               // loop: move.b $FFFFFC02,d0
            0x0C, 0x00, 0x00, 0x39,                           // cmpi.b #$39,d0
            0x66, 0xF4,                                       // bne.s loop
            0x23, 0xFC, 0x5A, 0x5A, 0xC0, 0xDE, 0x00, 0x00, 0xF0, 0x10,  // move.l #$5A5AC0DE,$F010
            0x60, 0xFE,                                       // bra.s *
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

        // FAT12 (both copies): $FF9 media, $FFF entry 1, and the program's clusters from 2 up, chained
        // to $FFF at the end (a 66-byte program is one cluster; #742's padded one needs two).
        byte[] fat = new byte[3 * Sector];
        fat[0] = 0xF9;
        fat[1] = 0xFF;
        fat[2] = 0xFF;
        int clusters = Math.Max(1, (prg.Length + 1024 - 1) / 1024);
        for (int k = 0; k < clusters; k++)
        {
            int entry = 2 + k;
            int value = k + 1 < clusters ? entry + 1 : 0xFFF;
            int at = entry + (entry / 2);
            if ((entry & 1) != 0)
            {
                fat[at] = (byte)((fat[at] & 0x0F) | ((value & 0x0F) << 4));
                fat[at + 1] = (byte)(value >> 4);
            }
            else
            {
                fat[at] = (byte)(value & 0xFF);
                fat[at + 1] = (byte)((fat[at + 1] & 0xF0) | ((value >> 8) & 0x0F));
            }
        }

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

    static (string State, string Probes, int Exit) BootOnce(string diskPath, string directory, string label,
        bool pexec, int frames = Frames, bool scancode = true, int pexecFrame = PexecFrame,
        int keyFrame = KeyFrame, string? tos = null)
    {
        string outDir = Path.Combine(directory, label);
        Directory.CreateDirectory(outDir);
        var arguments = new List<string>
        {
            "--floppy", diskPath,
            "--frames", frames.ToString(CultureInfo.InvariantCulture),
            "--keep-frames",
            "--peek", "F000:4",
            "--peek", "F004:2",
            "--peek", "F008:4",
            "--peek", "F080:4",
            "--peek", "F084:4",
            "--peek", "F088:4",
            "--peek", "F090:4",
            "--peek", "F010:4",
            "--out", outDir,
        };
        if (tos is not null)
        {
            arguments.Add("--tos");
            arguments.Add(tos);
        }

        if (pexec)
        {
            arguments.Add("--pexec");
            arguments.Add($"{pexecFrame.ToString(CultureInfo.InvariantCulture)}:{Program}");
            if (scancode)
            {
                arguments.Add("--scancode");
                arguments.Add($"0x39:{keyFrame.ToString(CultureInfo.InvariantCulture)}:{(keyFrame + 4).ToString(CultureInfo.InvariantCulture)}");
            }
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
