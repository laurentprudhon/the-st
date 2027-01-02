using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-disk</c> — #125's witness: the DMA controller <c>U300</c> and the WD1772 <c>U301</c> behind
/// its device window, in the machine, driven by a 68000 program.
///
/// <para>
/// <b>Why the CPU and not a direct call.</b> The defect this check exists for is a <i>decode</i>: the
/// stub answered every address out of one flat file, so <c>$FF8606</c> — the mode word — was re-indexed
/// onto the FDC's <b>sector</b> register and nothing could see it. An assertion that called
/// <c>Disk.Register</c> with the offset it meant to test would test the last decoder in the chain and
/// skip the two in front of it (the SCU's address decode and the part's <c>A1</c>). So the bench pokes a
/// small program into RAM, hands the CPU the reset vectors through the ROM, and reads the parts'
/// state afterwards: every address below goes through the 68000's bus, the SCU's decode and U300's own.
/// </para>
///
/// <para>
/// <b>The numbers are the study's, not the model's.</b> 16 bytes a block, 32 blocks a sector, 8 words a
/// burst, 32 clocks = 4 µs, the counter jumping by 16 at each burst and by nothing between them, the
/// count decrementing once per 512 bytes (`research/dma-controller-implementation.md` §4.2–§4.6,
/// §7.4–§7.5). Expected sector bytes are recomputed from <see cref="DiskMedia.Payload"/> — the layout's
/// own formula — never read back from the drive.
/// </para>
/// </summary>
internal static class DiskChecks
{
    /// <summary>One emulated second, in the machine's own ticks: 32 MHz, so 1 024 ticks a 32 µs byte.</summary>
    const long Second = 32_000_000;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-disk — #125: U300 (the DMA controller) and U301 (the WD1772) in the machine");
        Console.WriteLine();

        Decode();
        Status();
        Counter();
        DriveSelect();
        Interrupt();
        Acsi();
        Burst();
        MultiSector();
        WriteDirection();
        NoDisk();
        DoubleStrobe();
        BurstAfterIdleGap();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "disk PASS" : $"disk FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. The address map, through the bus: the two registers, their A1 aliases, and the decode the
    //    stub hid — the device window's target is the mode word's CA2:CA1, never the bus address.
    // =========================================================================================
    static void Decode()
    {
        Console.WriteLine("The address map — two registers, their A1 aliases, and the window's own select");

        var bench = new Bench();
        bench
            .MoveW(0x0002, 0xFF8606)     // mode: FDCS, CA1 = 1 → the FDC's track register
            .MoveW(0x05, 0xFF8604)       // $FF8604 is the device window → the track register
            .MoveW(0x0004, 0xFF8606)     // CA2 = 1 → the sector register
            .MoveW(0x07, 0xFF8604)
            .MoveW(0x0004, 0xFF8606)     // a second mode write: the sector register must not move
            .MoveW(0x0002, 0xFF860E)     // $FF860E is register 1 (A1 = 1): the same mode word
            .MoveW(0x06, 0xFF860C)       // $FF860C is register 0 (A1 = 0): the track register again
            .MoveW(0x09, 0xFF8608)       // $FF8608 is register 0 too, under the same A1
            .Stop();
        bench.Run(Second);

        Floppy fdc = bench.Machine.Disk.Fdc;
        Check(fdc.TrackRegister == 9,
            "the window writes the FDC register the mode word selects, through all three aliases",
            $"TrackRegister = {fdc.TrackRegister} — $FF8604 wrote 5, $FF860C 6, $FF8608 9, all register 0");
        Check(fdc.SectorRegister == 7,
            "the sector register took its own write and no mode write",
            $"SectorRegister = {fdc.SectorRegister} — 7 written through the window, two mode words after it");
        Check(bench.Machine.Disk.Mode == 0x0002,
            "a write to $FF8606 loads the mode word, and $FF860E is its alias",
            $"Mode = ${bench.Machine.Disk.Mode:X4} — the word written at $FF860E");
        Check(bench.Machine.Disk.Writes == 8 && bench.Machine.Disk.UnbuiltAccesses == 0,
            "every address in the block reaches a register — no access fell through",
            $"{bench.Machine.Disk.Writes} register writes, {bench.Machine.Disk.UnbuiltAccesses} unbuilt");

        // The FDC's 16 µs re-access rule: a read of the register just written answers the *previous*
        // contents. Worth one assertion, because the fallback is what a poll loop sees.
        var fast = new Bench();
        fast
            .MoveW(0x0002, 0xFF8606)
            .MoveW(0x05, 0xFF8604)       // track ← 5
            .MoveW(0xFF, 0xFF8604)       // and at once a read: inside 16 µs, so the old value
            .Stop();
        fast.Run(Second);
        Check(fast.Machine.Cpu.D0 == 0x00,
            "a register read inside 16 µs answers the value it had before the write",
            $"D0 = ${fast.Machine.Cpu.D0:X2} — the track register's stale contents, as #121 modelled it");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. The status word: bit 0 no-error, bit 1 count-not-zero, bits 3–15 the last window value.
    // =========================================================================================
    static void Status()
    {
        Console.WriteLine("The status word — bits 0 and 1, and the window's own bits above them");

        var bench = new Bench();
        bench
            .MoveW(0x0002, 0xFF8606)     // CA1: the window reaches the FDC's track register
            .MoveW(0x0055, 0xFF8604)     // the window's last value — $55 (the track register takes it)
            .MoveW(0x0010, 0xFF8606)     // bit 4: $FF8604 is the sector count
            .MoveW(0x0002, 0xFF8604)     // count ← 2
            .LoadW(0xFF8604, 2)          // the count register is write-only: answers the last window value
            .LoadW(0xFF8606, 1)          // D1 ← status
            .Stop();
        bench.Run(Second);

        uint status = bench.Machine.Cpu.D1;
        Check((status & 0x0001) != 0,
            "status bit 0 reads 1 = no error",
            $"status = ${status:X4}");
        Check((status & 0x0002) != 0 && bench.Machine.Disk.SectorCount == 2,
            "status bit 1 reads 1 while the sector count is not zero",
            $"status = ${status:X4}, count = {bench.Machine.Disk.SectorCount}");
        Check((status & 0xFFF8) == 0x0050,
            "the unused status bits read back the device window's last value",
            $"status bits 3–15 = ${status & 0xFFF8:X4}, window's last value = ${bench.Machine.Disk.LastWindow:X4}");
        Check(bench.Machine.Cpu.D2 == 0x0055,
            "the sector count cannot be read back — the read answers the latest window value",
            $"D2 = ${bench.Machine.Cpu.D2:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. U400's counter: low → mid → high at $FF860D/$FF860B/$FF8609, read back byte by byte,
    //    22 bits implemented.
    // =========================================================================================
    static void Counter()
    {
        Console.WriteLine("The counter — U400's, written low → mid → high, 22 bits implemented");

        var bench = new Bench();
        bench
            .MoveB(0x34, 0xFF860D)       // low
            .MoveB(0x12, 0xFF860B)       // mid
            .MoveB(0x41, 0xFF8609)       // high: bit 6 is above the 22 bits the DRAM decode sees
            .LoadB(0xFF8609, 0)          // read high → D0 (byte accesses: the addresses are odd)
            .LoadB(0xFF860B, 1)          // mid    → D1
            .LoadB(0xFF860D, 2)          // low    → D2
            .Stop();
        bench.Run(Second);

        var scu = bench.Machine.SystemControlUnit;
        Check(scu.DmaAddress == 0x011234,
            "the three bytes make the pointer, written low → mid → high",
            $"DMA address = ${scu.DmaAddress:X6} (low $34, mid $12, high $41)");
        Check(bench.Machine.Cpu.D0 == 0x0001 && bench.Machine.Cpu.D1 == 0x0012 && bench.Machine.Cpu.D2 == 0x0034,
            "each address reads its own byte back — high at $FF8609, mid at $FF860B, low at $FF860D",
            $"D0 = ${bench.Machine.Cpu.D0:X2}, D1 = ${bench.Machine.Cpu.D1:X2}, D2 = ${bench.Machine.Cpu.D2:X2}");
        Check(((scu.DmaAddress >> 16) & 0xFF) == 0x01,
            "only 22 bits reach the decode — writing $41 to the high byte is writing $01",
            $"high byte = ${(scu.DmaAddress >> 16) & 0xFF:X2}");

        // #397: the pointer is word-aligned — bit 0 of the low byte is not implemented.
        var odd = new Bench();
        odd
            .MoveB(0xFF, 0xFF860D)       // low: odd, bit 0 must be dropped
            .MoveB(0x11, 0xFF860B)       // mid
            .MoveB(0x4C, 0xFF8609)       // high: masked to 22 bits
            .LoadB(0xFF8609, 0)
            .LoadB(0xFF860B, 1)
            .LoadB(0xFF860D, 2)
            .Stop();
        odd.Run(Second);
        var oddScu = odd.Machine.SystemControlUnit;
        Check(oddScu.DmaAddress == 0x0C11FE,
            "an odd low byte is word-aligned: $FF860D reads back $FE and the pointer is even",
            $"DMA address = ${oddScu.DmaAddress:X6}, low = ${odd.Machine.Cpu.D2 & 0xFF:X2}");
        Check(odd.Machine.Cpu.D0 == 0x000C && odd.Machine.Cpu.D1 == 0x0011 && odd.Machine.Cpu.D2 == 0x00FE,
            "high/mid/low read back 12/17/254",
            $"D0 = ${odd.Machine.Cpu.D0:X2}, D1 = ${odd.Machine.Cpu.D1:X2}, D2 = ${odd.Machine.Cpu.D2:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. PSG port A: side select on bit 0, drive A on bit 1, drive B on bit 2, all active low.
    // =========================================================================================
    static void DriveSelect()
    {
        Console.WriteLine("The board's selects — PSG port A's bit 0 (side) and bits 1/2 (drives)");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)       // select the PSG's register 7: the port directions
            .MoveB(0xFF, 0xFF8802)       // both ports outputs
            .MoveB(0x0E, 0xFF8800)       // register 14: port A's data
            .MoveB(0xBC, 0xFF8802)       // bit 1 low = drive A selected, bit 0 low = side 1 (IOA0 is active low)
            .Stop();
        bench.Run(Second);

        var disk = bench.Machine.Disk;
        Check(disk.SelectedDrive == 0 && disk.Drive(0).DriveSelect && !disk.Drive(1).DriveSelect,
            "port A bit 1 low selects drive A and nothing else",
            $"port A = ${bench.Machine.Sound.PortA:X2}, selected = {disk.SelectedDrive}");

        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBA, 0xFF8802)       // bit 1 high, bit 2 low = drive B
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Disk.SelectedDrive == 1 && bench.Machine.Disk.Drive(1).DriveSelect,
            "port A bit 2 low selects drive B",
            $"port A = ${bench.Machine.Sound.PortA:X2}, selected = {bench.Machine.Disk.SelectedDrive}");

        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBD, 0xFF8802)       // bit 1 low, bit 0 high: drive A, side 0
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Disk.SelectedDrive == 0 && !bench.Machine.Disk.Drive(0).SideSelected
                && !bench.Machine.Disk.Drive(1).SideSelected,
            "the side select is one line to both drives, and bit 0 high is side 0 (IOA0 is active low)",
            "both drives report side 0 — the same line reaches both connectors");

        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // bit 1 low, bit 0 low: drive A, side 1
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Disk.Drive(0).SideSelected && bench.Machine.Disk.Drive(1).SideSelected,
            "and bit 0 low is side 1 — the polarity EmuTOS's convert_drive_and_side and Hatari's FDC_SetDriveSide both write",
            "both drives report side 1");

        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)       // nothing selected
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Disk.SelectedDrive == -1 && bench.Machine.Disk.Drive(0).TrackLength == 0,
            "with no drive selected the controller reads the released levels",
            "SelectedDrive = −1, TrackLength = 0, IP −1, RD high");

        // #740 — a guest's ordinary mixer value clears R7 bit 6: port A turns input and its pull-ups
        // read $FF, which the board sees as "no drive selected" (a real ST loses the disk until the
        // guest writes R7 with bit 6 set again; design/sound-path.md §3.3's 2027-01-02 note).
        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0x7E, 0xFF8802)      // both ports outputs (bit 6 set)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBD, 0xFF8802)      // drive A, side 0
            .MoveB(0x07, 0xFF8800)
            .MoveB(0x3E, 0xFF8802)      // mixer: tone A on, noise off — bit 6 clear
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Sound.PortA == 0xFF && bench.Machine.Disk.SelectedDrive == -1
              && !bench.Machine.Disk.Drive(0).DriveSelect,
            "a guest mixer write of `R7` = $3E (bit 6 clear) makes port A an input — reads $FF and deselects drive A",
            $"port A = ${bench.Machine.Sound.PortA:X2}, R14 = ${bench.Machine.Sound.Psg(0x0E):X2}, selected = {bench.Machine.Disk.SelectedDrive}");

        bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0x3E, 0xFF8802)      // the mixer value that loses the disk
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBD, 0xFF8802)      // the latch the ROM's set_psg_porta would write (drive A, side 0)
            .MoveB(0x07, 0xFF8800)
            .MoveB(0x7E, 0xFF8802)      // the guest restores bit 6
            .Stop();
        bench.Run(Second);
        Check(bench.Machine.Sound.PortA == 0xBD && bench.Machine.Disk.SelectedDrive == 0
              && bench.Machine.Disk.Drive(0).DriveSelect,
            "restoring `R7` bit 6 ($7E) puts the unchanged `R14` latch ($BD) back on the pins — drive A selected again",
            $"port A = ${bench.Machine.Sound.PortA:X2}, selected = {bench.Machine.Disk.SelectedDrive}");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. INTRQ → the GSTMCU's NOR → FDINT → the MFP's I05: GPIP bit 5, source 7.
    // =========================================================================================
    static void Interrupt()
    {
        Console.WriteLine("The interrupt — INTRQ, FDINT and the MFP's I05 (GPIP bit 5, source 7)");

        var bench = new Bench(media: true);
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low)
            .MoveW(0x0000, 0xFF8606)     // the FDC's command register
            .MoveW(0x08, 0xFF8604)       // Restore, h = 1 (no spin-up wait)
            .Stop();
        bench.Run(Second);

        var disk = bench.Machine.Disk;
        byte gpipAsserted = bench.Machine.Timers.Gpip;   // sampled while INTRQ is up, before the read clears it
        ValueLog fdint = bench.Machine.Engine.Log(Wires.FloppyDone);
        Check(disk.Fdc.Interrupts >= 1,
            "a Restore completes and raises INTRQ",
            $"{disk.Fdc.Interrupts} edge(s), FDINT records {fdint.Count}");
        Check(fdint.Count == 1 && fdint[0].Value == 0,
            "FDINT is a level, active low, asserted at the command's completion",
            $"{fdint.Count} record(s), value ${(fdint.Count > 0 ? fdint[0].Value : 0):X4}");

        // A status read clears INTRQ (#121's rule), and the level follows it back to inactive-high.
        long now = bench.Machine.Engine.MachineTime;
        bench.Machine.Disk.Fdc.Register(Floppy.CommandRegister, 0, false, now);
        bench.Machine.Engine.Run(now + 1);
        Check(fdint.Count >= 2 && fdint[fdint.Count - 1].Value == 1,
            "a status read clears INTRQ and FDINT returns to inactive-high",
            $"FDINT records {fdint.Count}, level ${(fdint.Count > 0 ? fdint[fdint.Count - 1].Value : 0):X4}");
        Check((bench.Machine.Timers.Gpip & 0x20) != 0,
            "and the MFP's port follows the release: GPIP bit 5 high again",
            $"GPIP = ${bench.Machine.Timers.Gpip:x2} after the status read");
        Check((gpipAsserted & 0x20) == 0,
            "the MFP's I05 answers it: GPIP bit 5 low while FDINT asserts, and source 7 pending",
            $"GPIP = ${gpipAsserted:x2} while INTRQ is up, IPRB bit 7 = {((bench.Machine.Timers.Sample().Pending >> 7) & 1)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // F. The ACSI face (#140): mode bit 3 asserts HDCS, and the device window is then the port at
    //    J301 — a machine with no hard disk, so a command block's bytes go nowhere, a read answers
    //    the undriven bus, and the floppy controller is not addressed by any of it. FDCS puts the
    //    same byte back on the WD1772.
    // =========================================================================================
    static void Acsi()
    {
        Console.WriteLine("The ACSI face — mode bit 3 asserts HDCS, and the window is the port, not the FDC");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A selected, side 1
            .MoveW(0x0008, 0xFF8606)     // HDCS: the device window is the ACSI port
            .MoveW(0x0000, 0xFF8604)     // TEST UNIT READY's first CDB byte
            .MoveW(0x0080, 0xFF8604)     // and a Read Sector opcode, if it ever reached the FDC
            .LoadW(0xFF8604, 0)          // D0 ← the port's answer
            .LoadW(0xFF8606, 1)          // D1 ← the DMA status word
            .Stop();
        bench.Run(Second);

        var disk = bench.Machine.Disk;
        Check(disk.Fdc.Commands == 0 && !disk.Fdc.Running && disk.AcsiAccesses == 3,
            "with HDCS asserted the window's bytes reach the port and no FDC command is taken",
            $"FDC commands = {disk.Fdc.Commands}, Running = {disk.Fdc.Running}, ACSI accesses = {disk.AcsiAccesses}");
        Check(bench.Machine.Cpu.D0 == Disk.AcsiSilence,
            "and a read answers the port's undriven byte — all ones, for the device that is not there",
            $"D0 = ${bench.Machine.Cpu.D0:X2} (the silence = ${Disk.AcsiSilence:X2}; TOS's probe reads a non-zero status and stops)");
        Check((bench.Machine.Cpu.D1 & 0x0004) == 0,
            "the status's request bit is quiet in the port's window with no transfer running",
            $"status = ${bench.Machine.Cpu.D1:X4} (bit 2 clear: nothing drives HDRQ)");

        // The same bit, with the FDC *asking*: a request is a level over a transfer, so it is staged on
        // the model (a program cannot hold one) and the status word is read at that instant in both
        // windows. FDCS must carry it, HDCS must not — the bit follows the select, not the floppy.
        var requesting = new Bench(media: true);
        requesting
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A on the board's selects, side 1 (bit 0 low)
            .Stop();
        requesting.Run(Second);
        var rdisk = requesting.Machine.Disk;
        long requestAt = requesting.Machine.Engine.MachineTime;
        rdisk.Fdc.SelectDrive(requestAt, true);
        rdisk.Fdc.SelectDensity(requestAt, true);
        rdisk.Fdc.Register(Floppy.TrackRegisterIndex, 0, true, requestAt);
        rdisk.Fdc.Register(Floppy.SectorRegisterIndex, 1, true, requestAt);
        rdisk.Fdc.Register(Floppy.CommandRegister, 0x88, true, requestAt);   // Read Sector, h = 1
        for (int step = 0; step < 4_000 && !rdisk.Fdc.DataRequest(requestAt); step++)
        {
            requestAt += 20_000;
            requesting.Machine.Engine.Run(requestAt);
        }

        bool asking = rdisk.Fdc.DataRequest(requestAt);
        rdisk.Register(6, 0x0000, true, requestAt);     // FDCS
        ushort fdcWord = rdisk.Status(requestAt);
        rdisk.Register(6, 0x0008, true, requestAt);     // HDCS
        ushort acsiWord = rdisk.Status(requestAt);

        Check(asking && (fdcWord & 0x0004) != 0 && (acsiWord & 0x0004) == 0,
            "and with the FDC asking, bit 2 follows the select: set on FDCS, clear on HDCS",
            $"FDC request = {asking} (running {rdisk.Fdc.Running}, commands {rdisk.Fdc.Commands}, sector {rdisk.Fdc.Status(requestAt) & 0xFF:x2}), status on FDCS = ${fdcWord:X4}, on HDCS = ${acsiWord:X4}");

        var fdc = new Bench();
        fdc
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveW(0x0008, 0xFF8606)     // HDCS
            .MoveW(0x0080, 0xFF8604)     // the byte, with the port selected
            .MoveW(0x0000, 0xFF8606)     // FDCS: the FDC's command register
            .MoveW(0x0080, 0xFF8604)     // the same byte, now a Read Sector
            .Stop();
        fdc.Run(Second);

        var fdcDisk = fdc.Machine.Disk;
        Check(fdcDisk.Fdc.Commands == 1 && fdcDisk.Fdc.IgnoredCommands == 0,
            "and the same byte is the FDC's again the moment FDCS returns — one command, and it is that one",
            $"FDC commands = {fdcDisk.Fdc.Commands}, ignored = {fdcDisk.Fdc.IgnoredCommands}, ACSI accesses = {fdcDisk.AcsiAccesses}");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. The burst: 32 of them a sector, 4 µs each, the counter +16 at each and never between,
    //    the count down at the sector's end, and the bytes in RAM.
    // =========================================================================================
    static void Burst()
    {
        Console.WriteLine("The burst — 16 bytes at a time, performed by the System Control Unit");

        var bench = new Bench(media: true);
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000: low, mid, high
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)     // the sector count register
            .MoveW(0x01, 0xFF8604)       // one sector
            .MoveW(0x0002, 0xFF8606)     // the FDC's track register
            .MoveW(0x00, 0xFF8604)       // track 0
            .MoveW(0x0004, 0xFF8606)     // the FDC's sector register
            .MoveW(0x01, 0xFF8604)       // sector 1
            .MoveW(0x0000, 0xFF8606)     // the command register, and the read direction
            .MoveW(0x80, 0xFF8604)       // Read Sector, 6-revolution spin-up
            .Stop();
        bench.Run(4 * Second);

        var machine = bench.Machine;
        var disk = machine.Disk;
        var scu = machine.SystemControlUnit;
        ValueLog ready = machine.Engine.Log(Wires.DiskReady);

        Check(scu.DiskBursts == 32 && disk.Bursts == 32,
            "512 bytes are 32 bursts of 16, and every one of them was performed",
            $"{scu.DiskBursts} bursts with the SCU, {disk.Bursts} raised by the controller");

        int asserted = 0;
        int shaped = 0;

        // the burst's shape, recomputed from the design and never from the constant: eight word
        // cycles of one bus cycle each (`design/blitter.md` §2, `design/system-control-unit.md` §14).
        // `Disk.BurstTicks` is that product; asserting it against itself is the row #163 retired.
        long span = SystemControlUnit.BurstWords * SystemControlUnit.CycleTicks;

        for (int index = 0; index + 1 < ready.Count; index += 2)
        {
            if (ready[index].Value != 0)
            {
                continue;
            }

            asserted++;
            if (ready[index + 1].Instant - ready[index].Instant == span)
            {
                shaped++;
            }
        }

        Check(asserted == 32 && shaped == 32,
            "RDY is asserted once per sixteen bytes, for eight word cycles — the shape, not a constant",
            $"{asserted} assertions, {shaped} exactly {SystemControlUnit.BurstWords} × "
            + $"{SystemControlUnit.CycleTicks} = {span} ticks (4 µs at 31.25 ns a tick)");

        Check(scu.BurstCycles == 32 * SystemControlUnit.BurstWords && scu.BurstGrants == 32,
            "the eight word cycles are one bus cycle per resume, and the grant came off the relay",
            $"{scu.BurstCycles} word cycles for {scu.DiskBursts} bursts, {scu.BurstGrants} grants taken");

        // the acknowledge is the transfer's own window: RDY is held exactly as long as the bus is
        ValueLog ack = machine.Engine.Log(Wires.Bgack);
        int acknowledged = 0;
        for (int index = 0; index + 1 < ack.Count; index += 2)
        {
            acknowledged += (ack[index].Value & 1) == 1 && (ack[index + 1].Value & 1) == 0 ? 1 : 0;
        }

        Check(acknowledged == 32, "every burst is one acknowledge pair — asserted, then released", $"{acknowledged} held window(s) of {ack.Count} record(s)");

        uint expected = 0x080000 + 512;
        Check(scu.DmaAddress == expected,
            "the counter advances by 16 bytes at each burst and by nothing between them",
            $"DMA address = ${scu.DmaAddress:X6}, expected ${expected:X6}");

        int mismatched = 0;
        int firstBad = -1;
        for (int index = 0; index < 512; index++)
        {
            if (machine.PeekByte((uint)(0x080000 + index)) == DiskLayout.Payload(1, index))
            {
                continue;
            }

            mismatched++;
            if (firstBad < 0)
            {
                firstBad = index;
            }
        }

        Check(mismatched == 0,
            "the 512 bytes in RAM are the sector's own, in machine order",
            $"{mismatched} mismatched{(firstBad < 0 ? string.Empty : $", first at +{firstBad}")}; page 0 of track 0's sector 1");

        Check(disk.SectorCount == 0 && (disk.Status(machine.Engine.MachineTime) & Disk.StatusCountNotZero) == 0,
            "terminal count: the count reaches zero and status bit 1 falls",
            $"count = {disk.SectorCount}, status = ${disk.Status(machine.Engine.MachineTime):X4}");

        Check(disk.Fdc.Interrupts >= 1 && disk.Dropouts == 0,
            "the sector's command completed with no dropped block",
            $"{disk.Fdc.Interrupts} INTRQ edge(s), {disk.Dropouts} dropout(s)");

        // #153: the status the guest reads after a whole-sector transfer. The read's byte clock
        // carries the two CRC bytes, but the DMA only ever takes the 512 data bytes; counting the
        // CRC in the LOST rule made every completed read answer LOST — and TOS's `decode_error()`
        // reads LOST as EDRVNR, so its boot-sector read returned -2 and `bootcheck` returned 3.
        byte lostAfterRead = (byte)disk.Fdc.Status(machine.Engine.MachineTime);
        Check((lostAfterRead & FdcStatus.LostData) == 0,
            "the status after a completed sector transfer answers LOST clear — the boot's own read (#153)",
            $"FDC status = ${lostAfterRead:X2} after {disk.Bursts} burst(s)");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. Multiple-sector reads (#127, #409): one $9x command advances its own Sector Register and
    //    reads every sector until RNF past the last one. The WD1772 has no DMA-count input; U300's
    //    terminal count only drops the overflow blocks and raises its error bit.
    // =========================================================================================
    static void MultiSector()
    {
        Console.WriteLine("Multiple sectors — one $9x command advances the register until RNF; the DMA's count drops overflow");

        var bench = new Bench(media: true);
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000: low, mid, high
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)     // the sector count register
            .MoveW(0x03, 0xFF8604)       // three sectors
            .MoveW(0x0002, 0xFF8606)     // the FDC's track register
            .MoveW(0x00, 0xFF8604)       // track 0
            .MoveW(0x0004, 0xFF8606)     // the FDC's sector register
            .MoveW(0x01, 0xFF8604)       // starting at sector 1
            .MoveW(0x0000, 0xFF8606)     // the command register, and the read direction
            .MoveW(0x90, 0xFF8604)       // Read Sector multiple, 6-revolution spin-up
            .Stop();
        bench.Run(4 * Second);

        var machine = bench.Machine;
        var disk = machine.Disk;
        var scu = machine.SystemControlUnit;

        byte readFdcStatus = (byte)disk.Fdc.Status(machine.Engine.MachineTime);
        Check(disk.Fdc.MultipleSectorReads == 1 && disk.Fdc.SectorRegister == 10,
            "one $9x command reads sectors 1..9 and searches sector 10 — the part advances its sector register once per sector, whatever the DMA count",
            $"MultipleSectorReads = {disk.Fdc.MultipleSectorReads}, sector register = {disk.Fdc.SectorRegister} (started at 1, RNF after sector 9)");
        Check((readFdcStatus & FdcStatus.RecordNotFound) != 0,
            "the multiple-sector read ends with RNF past the last sector, not on the DMA count",
            $"FDC status = ${readFdcStatus:X2}, RNF bit set");
        Check(disk.Dropouts == 192,
            "U300 drops the six sectors after the third: 6 × 32 blocks, its error bit set",
            $"dropouts = {disk.Dropouts}, status = ${disk.Status(machine.Engine.MachineTime):X4}");

        Check(disk.Bursts == 96 && scu.DiskBursts == 96,
            "three sectors are 96 bursts through the SCU, one DRQ level each",
            $"{disk.Bursts} bursts raised by the controller, {scu.DiskBursts} performed by the SCU");

        Check(disk.SectorCount == 0 && (disk.Status(machine.Engine.MachineTime) & Disk.StatusCountNotZero) == 0
            && (disk.Status(machine.Engine.MachineTime) & Disk.StatusNoError) == 0,
            "the DMA's terminal count stops accepting blocks after three decrements: count and no-error bits clear",
            $"count = {disk.SectorCount}, status = ${disk.Status(machine.Engine.MachineTime):X4}");

        uint expected = 0x080000 + (3 * Disk.SectorBytes);
        Check(scu.DmaAddress == expected,
            "the counter advanced one sector per accepted sector — 1 536 bytes in all",
            $"DMA address = ${scu.DmaAddress:X6}, expected ${expected:X6}");

        int mismatched = 0;
        int firstBad = -1;
        for (int sector = 1; sector <= 3; sector++)
        {
            for (int index = 0; index < Disk.SectorBytes; index++)
            {
                uint address = (uint)(0x080000 + ((sector - 1) * Disk.SectorBytes) + index);
                if (machine.PeekByte(address) == DiskLayout.Payload(sector, index))
                {
                    continue;
                }

                mismatched++;
                if (firstBad < 0)
                {
                    firstBad = (sector - 1) * Disk.SectorBytes + index;
                }
            }
        }

        Check(mismatched == 0,
            "the 1 536 bytes in RAM are sectors 1, 2 and 3 in machine order; later sectors were dropped by U300",
            $"{mismatched} mismatched{(firstBad < 0 ? string.Empty : $", first at +{firstBad}")}");

        Check(disk.Fdc.Interrupts == 1 && disk.Fdc.Commands == 1,
            "one command, one INTRQ — the interrupt is the command's, not the sector's",
            $"{disk.Fdc.Commands} command(s), {disk.Fdc.Interrupts} INTRQ edge(s)");

        // The same count under a single-sector command is not the command's: $88 reads one sector
        // and leaves the counter at two. That is the row that separates the loop from the register.
        var single = new Bench(media: true);
        single
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)
            .MoveW(0x03, 0xFF8604)       // three sectors loaded, as a multiple read would
            .MoveW(0x0002, 0xFF8606)
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0004, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0000, 0xFF8606)
            .MoveW(0x80, 0xFF8604)       // Read Sector, one only
            .Stop();
        single.Run(4 * Second);

        Check(single.Machine.Disk.Bursts == 32 && single.Machine.Disk.SectorCount == 2
            && single.Machine.Disk.Fdc.SectorRegister == 1,
            "a $88 command reads its one sector and leaves the counter and the register alone",
            $"bursts = {single.Machine.Disk.Bursts}, count = {single.Machine.Disk.SectorCount}, sector register = {single.Machine.Disk.Fdc.SectorRegister}");

        Console.WriteLine();
    }

    // =========================================================================================
    // H. The write direction through the DMA (#127): the same burst pulled from memory, a
    //    sector written from RAM and read back into other RAM, the write-protect refusal that
    //    changes nothing, and a $B0 loop that fills two sectors.
    // =========================================================================================
    static void WriteDirection()
    {
        Console.WriteLine("The write direction — the burst pulled from memory, and the round trip");

        const uint source = 0x080000;
        const uint target = 0x090000;
        var pattern = new byte[Disk.SectorBytes];
        for (int index = 0; index < pattern.Length; index++)
        {
            pattern[index] = (byte)((index * 7) + 3);
        }

        var bench = new Bench(media: true);
        bench.Poke(source, pattern);
        ulong version = bench.Machine.Disk.Drive(0).MediaVersion;
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0100, 0xFF8606)     // FDCS, and the write direction (it resets the count)
            .MoveW(0x0110, 0xFF8606)     // the sector count register, direction kept
            .MoveW(0x01, 0xFF8604)       // one sector
            .MoveW(0x0102, 0xFF8606)     // the FDC's track register
            .MoveW(0x00, 0xFF8604)       // track 0
            .MoveW(0x0104, 0xFF8606)     // the FDC's sector register
            .MoveW(0x01, 0xFF8604)       // sector 1
            .MoveW(0x0100, 0xFF8606)     // the command register, write direction still set
            .MoveW(0xA0, 0xFF8604)       // Write Sector, 6-revolution spin-up
            .Stop();
        bench.Run(4 * Second);

        var machine = bench.Machine;
        var disk = machine.Disk;
        var scu = machine.SystemControlUnit;

        Check(disk.Fdc.WriteSectors == 1 && !disk.Fdc.Running,
            "one $A0 command runs to completion with the DMA feeding it",
            $"WriteSectors = {disk.Fdc.WriteSectors}, Running = {disk.Fdc.Running}");

        Check(disk.Bursts == 32 && scu.DiskBursts == 32,
            "the write direction is 32 bursts too, pulled from memory through the SCU",
            $"{disk.Bursts} bursts accounted by the controller, {scu.DiskBursts} performed by the SCU");

        Check(scu.DmaAddress == source + Disk.SectorBytes,
            "and the counter advances by the same sixteen bytes a burst",
            $"DMA address = ${scu.DmaAddress:X6}, expected ${source + Disk.SectorBytes:X6}");

        Check(disk.Drive(0).MediaVersion == version + 1,
            "the medium gained exactly one write version",
            $"version = {disk.Drive(0).MediaVersion}, was {version}");

        // The same medium in a second machine, read back into a different window: the bytes are
        // the medium's, not a leftover of the buffer the write read from.
        var media = disk.Drive(0).Media!;
        var readback = new Bench(media);
        readback
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $090000
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x09, 0xFF8609)
            .MoveW(0x0000, 0xFF8606)     // FDCS, the read direction
            .MoveW(0x0010, 0xFF8606)
            .MoveW(0x01, 0xFF8604)       // one sector
            .MoveW(0x0002, 0xFF8606)
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0004, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0000, 0xFF8606)
            .MoveW(0x80, 0xFF8604)       // Read Sector
            .Stop();
        readback.Run(4 * Second);

        int mismatched = 0;
        for (int index = 0; index < pattern.Length; index++)
        {
            if (readback.Machine.PeekByte(target + (uint)index) != pattern[index])
            {
                mismatched++;
            }
        }

        string crc = (readback.Machine.Disk.Fdc.Status(readback.Machine.Engine.MachineTime) & FdcStatus.CrcError) == 0
            ? "clear"
            : "set";
        Check(mismatched == 0,
            "the sector read back into RAM is the written pattern — the round trip closes",
            $"{mismatched} mismatched of {pattern.Length} at ${target:X6}; CRC bit {crc}");

        // A protected disk refuses at the command's start: status bit 6, one INTRQ, no burst,
        // no byte changed and the count still loaded.
        var blocked = new Bench(media: true);
        blocked.Machine.Disk.Drive(0).Media!.SetWriteProtected(true);
        ulong blockedVersion = blocked.Machine.Disk.Drive(0).MediaVersion;
        blocked
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0100, 0xFF8606)
            .MoveW(0x0110, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0102, 0xFF8606)
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0104, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0100, 0xFF8606)
            .MoveW(0xA0, 0xFF8604)
            .Stop();
        blocked.Run(4 * Second);

        var blockedDisk = blocked.Machine.Disk;
        ushort blockedStatus = blockedDisk.Fdc.Status(blocked.Machine.Engine.MachineTime);
        Check((blockedStatus & FdcStatus.WriteProtected) != 0 && blockedDisk.Fdc.WriteSectors == 1,
            "a protected disk refuses the command at its start — status bit 6, one INTRQ",
            $"status = ${blockedStatus:X2}, WriteSectors = {blockedDisk.Fdc.WriteSectors}, Interrupts = {blockedDisk.Fdc.Interrupts}");
        Check(blockedDisk.Bursts == 0 && blockedDisk.SectorCount == 1
            && blockedDisk.Drive(0).MediaVersion == blockedVersion,
            "and nothing moved: no burst, the count still loaded, not one byte changed",
            $"bursts = {blockedDisk.Bursts}, count = {blockedDisk.SectorCount}, version = {blockedDisk.Drive(0).MediaVersion}");

        // $B0: the same loop the read path has — the part writes sectors 1..9 and ends RNF past
        // the last; U300 supplies the first two from RAM and drops / zero-fills the rest.
        var multi = new Bench(media: true);
        var span = new byte[2 * Disk.SectorBytes];
        for (int index = 0; index < span.Length; index++)
        {
            span[index] = (byte)((index * 11) + 5);
        }

        multi.Poke(source, span);
        multi
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0100, 0xFF8606)
            .MoveW(0x0110, 0xFF8606)
            .MoveW(0x02, 0xFF8604)       // two sectors
            .MoveW(0x0102, 0xFF8606)
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0104, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0100, 0xFF8606)
            .MoveW(0xB0, 0xFF8604)       // Write Sector multiple
            .Stop();
        multi.Run(4 * Second);

        var multiDisk = multi.Machine.Disk;
        byte multiWriteStatus = (byte)multiDisk.Fdc.Status(multi.Machine.Engine.MachineTime);
        Check(multiDisk.Fdc.MultipleSectorWrites == 1 && multiDisk.Fdc.SectorRegister == 10
            && multiDisk.Bursts == 64 && multiDisk.SectorCount == 0 && multiDisk.Dropouts == 224,
            "a $B0 command writes sectors 1..9 until RNF: two from RAM (64 bursts), seven dropped by U300 (224 blocks)",
            $"MultipleSectorWrites = {multiDisk.Fdc.MultipleSectorWrites}, sector register = {multiDisk.Fdc.SectorRegister}, bursts = {multiDisk.Bursts}, count = {multiDisk.SectorCount}, dropouts = {multiDisk.Dropouts}");
        Check((multiWriteStatus & (FdcStatus.RecordNotFound | FdcStatus.LostData)) == (FdcStatus.RecordNotFound | FdcStatus.LostData),
            "the write ends with RNF after sector 9 and LOST from the zero-filled sectors",
            $"FDC status = ${multiWriteStatus:X2}, RNF and LOST set");

        var multiMedia = multiDisk.Drive(0).Media!;
        var multiRead = new Bench(multiMedia);
        multiRead
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x09, 0xFF8609)
            .MoveW(0x0000, 0xFF8606)
            .MoveW(0x0010, 0xFF8606)
            .MoveW(0x02, 0xFF8604)
            .MoveW(0x0002, 0xFF8606)
            .MoveW(0x00, 0xFF8604)
            .MoveW(0x0004, 0xFF8606)
            .MoveW(0x01, 0xFF8604)
            .MoveW(0x0000, 0xFF8606)
            .MoveW(0x90, 0xFF8604)       // Read Sector multiple, 6-revolution spin-up
            .Stop();
        multiRead.Run(4 * Second);

        mismatched = 0;
        for (int index = 0; index < span.Length; index++)
        {
            if (multiRead.Machine.PeekByte(target + (uint)index) != span[index])
            {
                mismatched++;
            }
        }

        Check(mismatched == 0,
            "both sectors read back through $9x are the pattern the $B0 wrote",
            $"{mismatched} mismatched of {span.Length}, MultipleSectorReads = {multiRead.Machine.Disk.Fdc.MultipleSectorReads}");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. No disk: the drive is selected, nothing rotates, and the controller's command never ends.
    //    TOS's own timeout is what ends the poll (the 2026-11-28 ruling); the model must not
    //    synthesise an index to make it quick.
    // =========================================================================================
    static void NoDisk()
    {
        Console.WriteLine("No disk — literal pins, no index, and the command left to TOS's timeout");

        var bench = new Bench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A, side 1 (bit 0 low is the side select)
            .MoveW(0x0000, 0xFF8606)
            .MoveW(0x80, 0xFF8604)       // Read Sector against an empty drive
            .Stop();
        bench.Run(3 * Second);

        var disk = bench.Machine.Disk;
        Check(disk.Fdc.Running && disk.Bursts == 0,
            "with no media the transfer never starts — BUSY stays and no burst is issued",
            $"Running = {disk.Fdc.Running}, bursts = {disk.Bursts}, revolutions = {disk.Drive(0).RevolutionTicks}");
        Check(disk.Drive(0).IndexAt(bench.Machine.Engine.MachineTime) == -1,
            "and the spindle does not rotate: no index pulse exists to count",
            $"IP at the end = {disk.Drive(0).IndexAt(bench.Machine.Engine.MachineTime)}");

        // #305 — one boolean, two symptoms: `drive-views.drives[].motorOn` (the bar's lamp) and
        // `DriveSoundDetector`'s `motor-on` edge (the spindle's loop). The ticket's two candidates were a
        // projection reading the wrong drive and a line with no date; the answer is neither: `MO` is the
        // *cable's* (one pin to both connectors, so both drives carry the one level) and the level the
        // lamp and the sound want is the **spindle's**, which is the line *and* a medium. The guest's own
        // motor-on is the fixture: `$0B` (Restore, h = 1) raises `MO` and keeps it.
        var lamps = new Bench();
        lamps.Machine.Disk.Drive(1).Insert(DiskMedia.Formatted(), 0);   // a disk in B, A selected and empty
        lamps
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)      // drive A selected
            .MoveW(0x0B, 0xFF8604)      // Restore, h = 1 — the motor-on
            .Stop();
        lamps.Run(20_000);

        long lit = lamps.Machine.Engine.MachineTime;
        var line = lamps.Machine.Disk;
        Check(line.Drive(0).Snapshot(lit).MotorOn && !line.Drive(1).Snapshot(lit).MotorOn,
            "MO reaches both drives and only the selected one turns — the other's lamp is dark",
            $"A {line.Drive(0).Snapshot(lit).MotorOn}, B {line.Drive(1).Snapshot(lit).MotorOn} at {lit}, selected {line.SelectedDrive}");

        var mute = new Bench();
        mute
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xFE, 0xFF8802)      // no drive selected: both DS bits high
            .MoveW(0x0B, 0xFF8604)      // Restore, h = 1 — the motor-on
            .Stop();
        mute.Run(20_000);

        long quiet = mute.Machine.Engine.MachineTime;
        var emptyLine = mute.Machine.Disk;
        byte chip = (byte)emptyLine.Fdc.Status(quiet);
        Check(!emptyLine.Drive(0).Snapshot(quiet).MotorOn && !emptyLine.Drive(1).Snapshot(quiet).MotorOn
              && (chip & FdcStatus.MotorOn) != 0,
            "and with no drive selected both read off while the status byte still says MOTORON — the pin, not the rotor",
            $"A {emptyLine.Drive(0).Snapshot(quiet).MotorOn}, B {emptyLine.Drive(1).Snapshot(quiet).MotorOn}, status ${chip:X2} at {quiet}");

        Console.WriteLine();
    }

    // =========================================================================================
    // The bench: a fresh Machine, a program in RAM, the reset vectors through the ROM.
    // =========================================================================================
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public Bench(bool media = false)
        {
            Machine = new TheST.Machine.Machine();
            if (media)
            {
                Machine.Disk.Drive(0).Insert(DiskMedia.Formatted(), 0);
            }

            var rom = new byte[0x40000];
            Put(rom, 0x0000, 0x0007F000);      // SSP
            Put(rom, 0x0004, 0x00000100);      // PC — the program below
            Machine.LoadRom(rom);
        }

        /// <summary>A bench on an existing medium — the round trip's second machine, on the same bytes.</summary>
        public Bench(DiskMedia media)
            : this()
        {
            Machine.Disk.Drive(0).Insert(media, 0);
        }

        public TheST.Machine.Machine Machine { get; }

        /// <summary>Puts bytes into RAM before the program runs — the DMA's source window.</summary>
        public void Poke(uint address, ReadOnlySpan<byte> bytes)
        {
            bytes.CopyTo(Machine.Ram.MachineBytes[(int)address..]);
        }

        /// <summary>
        /// One one-word fill blit with HOG (#705's idle-gap row): the blitter pulls <c>BR</c>, the
        /// stopped CPU grants through the real arbitration (<c>BG</c> rises), the blitter
        /// acknowledges and runs, releases, and the CPU drops <c>BG</c> — two <c>BG</c> records a
        /// blit. The register sequence is the manual's, as `check-blitter`'s own fixture writes it.
        /// </summary>
        public long Blit(long at)
        {
            long t = Math.Max(at, Machine.Engine.MachineTime);
            BlitWrite(0x20, 2, ref t);                 // source X
            BlitWrite(0x22, 2, ref t);                 // source Y
            BlitWrite(0x2E, 2, ref t);                 // dest X
            BlitWrite(0x30, 2, ref t);                 // dest Y
            BlitWrite(0x24, 0x0004, ref t);            // source $00040000
            BlitWrite(0x26, 0x0000, ref t);
            BlitWrite(0x32, 0x0005, ref t);            // destination $00050000
            BlitWrite(0x34, 0x0000, ref t);
            BlitWrite(0x28, 0xFFFF, ref t);            // end masks
            BlitWrite(0x2A, 0xFFFF, ref t);
            BlitWrite(0x2C, 0xFFFF, ref t);
            BlitWrite(0x36, 1, ref t);                 // x count
            BlitWrite(0x38, 1, ref t);                 // y count
            BlitWrite(0x3A, 0x0000, ref t);            // hop 0, lop 0 — a fill
            BlitWrite(0x3C, 0xC000, ref t);            // BUSY | HOG: the start
            return t;
        }

        void BlitWrite(int offset, ushort value, ref long t)
        {
            t += 100;
            if (t > Machine.Engine.MachineTime)
            {
                Machine.Engine.Run(t);
            }

            long instant = Math.Max(t, Machine.Engine.MachineTime);
            Machine.Blitter.Register(offset, value, true, 1, instant);
            Machine.Engine.Run(instant);
        }

        public Bench MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);                 // move.w #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Bench MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);                 // move.b #imm,(xxx).L
            _code.Add((ushort)(value & 0xFF));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        /// <summary><c>move.w (xxx).L,dN</c> — the read side, for the counter and the status word.</summary>
        public Bench LoadW(uint address, int register)
        {
            _code.Add((ushort)(0x3039 + (register << 9)));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        /// <summary><c>move.b (xxx).L,dN</c>.</summary>
        public Bench LoadB(uint address, int register)
        {
            _code.Add((ushort)(0x1039 + (register << 9)));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        public Bench Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
            return this;
        }

        /// <summary>Starts the machine and runs to <paramref name="until"/>.</summary>
        public void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }

        static void Put(byte[] image, int at, uint value)
        {
            image[at] = (byte)(value >> 24);
            image[at + 1] = (byte)(value >> 16);
            image[at + 2] = (byte)(value >> 8);
            image[at + 3] = (byte)value;
        }
    }

    // =========================================================================================
    // L. #705: an idle gap between two bursts. The burst's two cursors (`_rdySeq`/`_grantSeq`) stay
    //    where the last burst left them while no FIFO is published — nothing subscribes to `RDY` or
    //    `BG` there — and the BG ring trims underneath while other masters take the bus. The next
    //    burst's `ArmBurst` must re-anchor both cursors: a cursor that falls behind *while* a burst
    //    is in flight stays the real overrun (rule 3 of #43, ValueLog.Debug.cs) and a cursor left
    //    behind by the idle gap is not. Found on a TOS 1.62 desktop app launch (the boot's A: mount
    //    read left the cursor, the launch's first burst tripped it after 260 frames of blitter
    //    grants); this row is the same shape with a synthetic gap — one transfer, ~140 HOG blits so
    //    the 256-record BG ring overwrites, then a second transfer.
    // =========================================================================================
    static void BurstAfterIdleGap()
    {
        Console.WriteLine("An idle gap — the next burst re-anchors the two grant-chain cursors (#705)");

        var bench = new Bench(media: true);
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000: low, mid, high
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)     // the sector count register
            .MoveW(0x01, 0xFF8604)       // one sector
            .MoveW(0x0002, 0xFF8606)     // the FDC's track register
            .MoveW(0x00, 0xFF8604)       // track 0
            .MoveW(0x0004, 0xFF8606)     // the FDC's sector register
            .MoveW(0x01, 0xFF8604)       // sector 1
            .MoveW(0x0000, 0xFF8606)     // the command register, and the read direction
            .MoveW(0x80, 0xFF8604)       // Read Sector
            .Stop();
        bench.Run(4 * Second);

        var machine = bench.Machine;
        var disk = machine.Disk;
        var scu = machine.SystemControlUnit;
        ValueLog bg = machine.Engine.Log(Wires.Bg);

        Check(scu.DiskBursts == 32 && !scu.BurstInFlight && scu.BurstGrants == 32,
            "the first transfer completes its 32 bursts and the grant chain is idle",
            $"{scu.DiskBursts} bursts, {scu.BurstGrants} grants, in flight = {scu.BurstInFlight}, BG overwritten = {bg.Overwritten}");

        // The idle gap: one-word HOG blits take the bus, each a grant edge up and down on `BG`.
        long at = machine.Engine.MachineTime + 1_000;
        for (int blit = 0; blit < 140; blit++)
        {
            at = bench.Blit(at);
            bench.Run(at + 400);
            at = machine.Engine.MachineTime + 1_000;
        }

        Check(!scu.BurstInFlight && bg.Overwritten > 0 && scu.DiskBursts == 32,
            "and the idle gap trims the BG ring under the cursor the first transfer left — with no burst in flight",
            $"BG overwritten = {bg.Overwritten}, oldest held seq = {(bg.Count > 0 ? bg[0].Seq : -1)}, bursts still {scu.DiskBursts}");

        // The second transfer, its command staged on the model (`Acsi` does the same for a request a
        // program cannot hold): the same registers the program above wrote, at the model's own clock.
        long now = machine.Engine.MachineTime;
        var fdc = disk.Fdc;
        disk.Register(6, 0x0010, true, now + 100);   // mode: the sector count register
        disk.Register(4, 0x01, true, now + 200);     // count ← 1
        disk.Register(6, 0x0002, true, now + 300);   // the FDC's track register
        disk.Register(4, 0x00, true, now + 400);     // track 0
        disk.Register(6, 0x0004, true, now + 500);   // the FDC's sector register
        disk.Register(4, 0x01, true, now + 600);     // sector 1
        disk.Register(6, 0x0000, true, now + 700);   // the command register, read direction
        disk.Register(4, 0x80, true, now + 800);     // Read Sector

        string? failure = null;
        try
        {
            bench.Run(now + (4 * Second));
        }
        catch (InvalidOperationException exception)
        {
            failure = exception.Message;
        }

        Check(failure is null && scu.DiskBursts == 64 && disk.Bursts == 64 && scu.BurstGrants == 64,
            "the second transfer runs all 32 of its own bursts — no cursor below the window, no stale grant",
            failure ?? $"{scu.DiskBursts} bursts with the SCU, {disk.Bursts} raised, {scu.BurstGrants} grants");

        int mismatched = 0;
        for (int index = 0; index < Disk.SectorBytes; index++)
        {
            uint address = (uint)(0x080000 + Disk.SectorBytes + index);
            if (machine.PeekByte(address) != DiskLayout.Payload(1, index))
            {
                mismatched++;
            }
        }

        Check(failure is null && mismatched == 0,
            "and the second sector's 512 bytes in RAM are the sector's own",
            failure ?? $"{mismatched} mismatched at ${0x080000 + Disk.SectorBytes:X6}; FDC interrupts {fdc.Interrupts}");

        Console.WriteLine();
    }

    // =============================================================================================
    // K. The double strobe (#95, D7) — Atari's own anomaly, and the one behaviour in the DMA study
    // that every emulator ignores: neither Hatari, Steem, MAME nor the RTL has a notion of it,
    // because none of them models U300's strobe — they write the FDC straight from the CPU access.
    // =============================================================================================
    static void DoubleStrobe()
    {
        Console.WriteLine("the double strobe — a device byte with no mode re-arm is pulsed twice (#95)");

        // (1) the safe shape, and what TOS writes: every device byte preceded by its mode write.
        var armed = new Bench();
        armed
            .MoveW(0x0002, 0xFF8606)     // FDCS, CA1: the window reaches the track register
            .MoveW(0x05, 0xFF8604)       // one strobe
            .MoveW(0x0002, 0xFF8606)     // the re-arm
            .MoveW(0x07, 0xFF8604)       // one strobe
            .Stop();
        armed.Run(Second);
        Check(armed.Machine.Disk.DoubleStrobes == 0 && armed.Machine.Disk.Fdc.TrackRegister == 7,
            "a mode write before each device byte is one strobe each — Atari's long write is this shape",
            $"{armed.Machine.Disk.DoubleStrobes} doubled, TrackRegister = {armed.Machine.Disk.Fdc.TrackRegister}");

        // (2) the quirk itself: two device bytes with no mode write between them.
        var quirk = new Bench();
        quirk
            .MoveW(0x0002, 0xFF8606)
            .MoveW(0x05, 0xFF8604)
            .MoveW(0x09, 0xFF8604)       // no mode write since the last byte: this one is pulsed twice
            .Stop();
        quirk.Run(Second);
        Check(quirk.Machine.Disk.DoubleStrobes == 1,
            "a device byte with no mode rewrite since the last one is strobed twice",
            $"{quirk.Machine.Disk.DoubleStrobes} doubled strobe(s) for two bytes after one mode write");

        // (3) what the second strobe meets: the die has no command queue, so the duplicate is refused
        //     there — and that refusal is the only place a command's doubling is visible at all.
        var busy = new Bench();
        busy
            .MoveW(0x0000, 0xFF8606)     // CA2:CA1 = 0 → the command register
            .MoveW(0x10, 0xFF8604)       // seek
            .MoveW(0x10, 0xFF8604)       // the doubled strobe: the same command, twice, on a busy part
            .Stop();
        busy.Run(Second);
        Check(busy.Machine.Disk.DoubleStrobes == 1 && busy.Machine.Disk.Fdc.Commands == 2,
            "the second strobe delivers the same command byte twice — a part still running one refuses "
            + "it (its no-queue rule), and that refusal is the only other place the doubling shows",
            $"{busy.Machine.Disk.DoubleStrobes} doubled, Commands = {busy.Machine.Disk.Fdc.Commands}, "
            + $"IgnoredCommands = {busy.Machine.Disk.Fdc.IgnoredCommands}");

        Console.WriteLine();
    }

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
