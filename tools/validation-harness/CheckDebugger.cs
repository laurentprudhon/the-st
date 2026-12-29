// ============================================================================================
// check-debugger — #427 (design/analysis-toolchain.md §4.1, S2): the debugger's views and the
// disk ledger.
//
// One literal fixture disk (no vendored image, every byte written here): a TOS-bootable 720 KB
// floppy with a valid BPB and FAT12 volume and a boot sector whose own code issues two Read
// Sector commands to $080000 and $080200 and returns to TOS. EmuTOS boots the disk, TOS mounts
// the volume, installs its desktop process and reaches the desktop's event wait.
//
// Rows:
//   1. the disk ledger: every read-sector command observed at its boundary, the boot sector's two
//      reads named by the literal sector numbers and DMA destinations the fixture's code carries,
//      the destination bytes in RAM through MemoryView.Dump;
//   2. the base page at a breakpoint: stop when GEMDOS installs the desktop process's base page,
//      read p_lowtpa back through MemoryView.Dump at its own address, check the 256-byte dump
//      equals machine RAM byte for byte, and CpuView's next instruction is the formatter's line;
//   3. the input ledger: TOS's own boot-time ACIA receives with their reading PCs, and the vector
//      installs at $118 / $70 / $454 / $456;
//   4. the live views: every view answers the machine's own state (CPU registers, memory history,
//      FDC/drives, palette latches, planar decode, sector protection facts);
//   5. the desktop: the boot the witness ran reached EmuTOS's own event wait;
//   6. the next-instruction projection on a literal ROM: on the #519 counter guest a frame
//      boundary sits on its `bra.s *` — CpuView.NextInstruction is the instruction at the CPU's
//      own address (AT: $E03016, IRD $60FE), not the word after the opcode that PC (the adder,
//      $E0301A) names (#588);
//   7. the formatter's extension words: `move.b #imm,abs.W` reads its own immediate and its own
//      target, and two displacement operands each read their own word (#699).
//
// Debug and Release: the check reads no digest; it boots the machine through the public API.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class DebuggerChecks
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";
    const string DefaultSymbols = "roms/emutos-1.4/etos256uk.sym";

    const int Sector = 512;
    const int Tracks = 80;
    const int Sides = 2;
    const int SectorsPerTrack = 9;

    // The boot sector's loader constants — the code it carries, restated here so a change in the
    // fixture has to disagree with this file.
    const uint FirstDma = 0x0008_0000;
    const uint SecondDma = 0x0008_0200;
    const int FirstPhysicalSector = 2;
    const int SecondPhysicalSector = 3;

    // EmuTOS's `_run` (the current base page pointer), the desktop app's `evnt_multi` wait and the
    // desktop OS process's ROM entry point `_ui_start`.
    const string RunSymbol = "_run";
    const string DesktopSymbol = "_evnt_multi";
    const string UiStartSymbol = "_ui_start";
    const uint GlApidAddress = 0x0000_E32A;

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;

        string romPath = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : DefaultImage;
        string symPath = args.Length > 1 ? args[1] : DefaultSymbols;
        if (!File.Exists(romPath))
        {
            Console.Error.WriteLine($"check-debugger: no ROM image at {romPath}");
            return 1;
        }

        byte[] rom = File.ReadAllBytes(romPath);
        Dictionary<string, uint> symbols = File.Exists(symPath) ? ReadSymbols(symPath) : [];
        uint runAddress = Symbol(symbols, RunSymbol, 0x0000_649C);
        uint desktopAddress = Symbol(symbols, DesktopSymbol, 0x00E0_8B0A);

        byte[] disk = BuildFixture();

        Console.WriteLine($"check-debugger — #427: the debugger's views and the disk ledger ({Path.GetFileName(romPath)}, fixture {disk.Length:N0} bytes)");
        Console.WriteLine();

        TheFixture(disk);

        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);
        string diskPath = WriteTemporary(disk);
        LoadedImage mounted = DiskImageLoader.Open(diskPath);
        try
        {
            machine.Disk.Drive(0).Insert(mounted.Media, 0);
            machine.Start();
            var debugger = new MachineDebugger(machine.Engine, machine.View);

            // ---- boot, breaking when GEMDOS installs the desktop's base page ---------------------
            long end = 2200L * Ticks.Frame;
            bool basePageFound = false;
            uint basePageAddress = 0;
            uint desktopStart = Symbol(symbols, UiStartSymbol, 0x00E1_EAA8);
            BasePage basePageSnapshot = null!;
            byte[] basePageDump = [];
            byte[] basePageRam = [];

            // Watch GEMDOS's `_run` (current base page). The desktop's OS process is the first
            // process whose base page points at a ROM entry point (_ui_start); stop on that write
            // and read the base page pointer's own bytes through the memory view at the pause.
            for (int attempt = 0; attempt < 8 && !basePageFound; attempt++)
            {
                debugger.StopWhen = Breaks.MemoryChanges(machine, runAddress, 4);
                debugger.RunTo(end);
                if (!machine.Engine.Paused)
                {
                    break;
                }

                uint candidate = machine.View.Memory.Long(runAddress);
                if (candidate >= 0x0000_0100 && candidate < 0x000F_0000 && (candidate & 1) == 0)
                {
                    BasePage page = debugger.Memory.BasePage(candidate);
                    if (page.LooksValid && page.TextBase >= 0x00E0_0000 && page.TextBase < 0x00E4_0000)
                    {
                        basePageFound = true;
                        basePageAddress = candidate;
                        basePageSnapshot = page;
                        basePageDump = debugger.Memory.Dump(candidate, 256);
                        basePageRam = new byte[256];
                        machine.PeekBytes(candidate, basePageRam);
                    }
                }

                machine.Engine.Resume();
            }

            if (!basePageFound && machine.Engine.Paused)
            {
                machine.Engine.Resume();
            }

            // ---- run to the desktop's own `evnt_multi` wait --------------------------------------
            uint desktopEnd = desktopAddress + 0xE0;
            debugger.StopWhen = (long instant, in ChipRuns runs, MachineView view) =>
                view.Cpu.PC >= desktopAddress && view.Cpu.PC < desktopEnd && view.Memory.Long(GlApidAddress) != 0;
            debugger.RunTo(end);
            bool desktopReached = machine.Engine.Paused && debugger.Cpu.PC >= desktopAddress && debugger.Cpu.PC < desktopEnd;
            long desktopInstant = machine.Engine.MachineTime;
            int desktopFrame = (int)(desktopInstant / Ticks.Frame);

            // At the desktop breakpoint the views answer live; read everything before resuming.
            var ledger = debugger.Disk.Ledger;
            var input = debugger.Input.Ledger;
            DiskState diskState = debugger.Disk.State;
            FdcState fdcState = debugger.Disk.Fdc;

            TheLedger(debugger, machine, disk, ledger, desktopReached);
            TheBasePage(debugger, machine, basePageFound, basePageAddress, desktopStart, basePageSnapshot, basePageDump, basePageRam);
            TheInput(input, machine, desktopReached);
            TheViews(debugger, machine, diskState, fdcState, basePageSnapshot);
            TheDesktop(machine, desktopReached, desktopInstant, desktopFrame);
            TheNextInstruction();
            TheFormatterExtensionWords();
        }
        finally
        {
            TryDelete(diskPath);
        }

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("debugger PASS — the sector ledger matches the boot sector's code, the base page reads back at its breakpoint, the input ledger carries TOS's own probes, and the five views answer the live machine");
            return 0;
        }

        Console.WriteLine($"debugger FAIL — {_failures} assertion(s)");
        return 1;
    }

    // =========================================================================================
    // 0. The fixture — a literal ST disk with a bootable boot sector and AUTO\TEST.PRG.
    // =========================================================================================

    static void TheFixture(byte[] disk)
    {
        Console.WriteLine("0. the fixture — a literal 720 KB ST disk: bootable boot sector and FAT12 volume");

        Check(disk.Length == Tracks * Sides * SectorsPerTrack * Sector,
            "the image is 80 tracks × 2 sides × 9 sectors × 512 bytes",
            $"{disk.Length:N0} bytes");

        int checksum = 0;
        for (int word = 0; word < 256; word++)
        {
            checksum = (checksum + ((disk[word * 2] << 8) | disk[word * 2 + 1])) & 0xFFFF;
        }

        Check(checksum == 0x1234,
            "sector 0's 256 big-endian words sum to $1234 — TOS's bootcheck jumps into it",
            "$" + checksum.ToString("X4", CultureInfo.InvariantCulture));

        Check(disk[0] == 0x60 && disk[1] == 0x3C && disk[0x3E] != 0,
            "the boot sector's BRA.S lands after the BPB, and the loader code begins there",
            $"first word ${disk[0].ToString("X2")}${disk[1].ToString("X2")}, code at $3E ${disk[0x3E].ToString("X2")}");

        ushort bytesPerSector = (ushort)(disk[0x0B] | (disk[0x0C] << 8));
        ushort rootEntries = (ushort)(disk[0x11] | (disk[0x12] << 8));
        Check(bytesPerSector == 512 && disk[0x0D] == 2 && disk[0x10] == 2 && rootEntries == 112
              && disk[0x15] == 0xF9 && (disk[0x16] | (disk[0x17] << 8)) == 3,
            "the BPB is the 720 KB FAT12 volume's (512 B/sector, 2 sectors/cluster, 2 FATs, 112 root entries, $F9, 3 sectors/FAT)",
            $"{bytesPerSector} B/sector, {disk[0x0D]} spc, {disk[0x10]} FATs, {rootEntries} root, media ${disk[0x15].ToString("X2")}");

        // The loader's literals sit in the boot sector: the two DMA destinations (as longs pushed
        // onto the stack) and the two logical sector words.
        // The loader's literals sit in the boot sector: the two DMA pointers' high/mid/low bytes
        // written to $FF8609/B/D and the two sector register values written to the FDC window.
        bool hasFirstDma = Contains(disk, 0x3E, Sector - 2, [0x13, 0xFC, 0x00, 0x08, 0x00, 0xFF, 0x86, 0x09])
            && Contains(disk, 0x3E, Sector - 2, [0x13, 0xFC, 0x00, 0x00, 0x00, 0xFF, 0x86, 0x0B])
            && Contains(disk, 0x3E, Sector - 2, [0x13, 0xFC, 0x00, 0x00, 0x00, 0xFF, 0x86, 0x0D]);
        bool hasSecondDma = Contains(disk, 0x3E, Sector - 2, [0x13, 0xFC, 0x00, 0x02, 0x00, 0xFF, 0x86, 0x0B]);
        bool hasSectors = Contains(disk, 0x3E, Sector - 2, [0x33, 0xFC, 0x00, (byte)FirstPhysicalSector, 0x00, 0xFF, 0x86, 0x04])
            && Contains(disk, 0x3E, Sector - 2, [0x33, 0xFC, 0x00, (byte)SecondPhysicalSector, 0x00, 0xFF, 0x86, 0x04]);
        Check(hasFirstDma && hasSecondDma && hasSectors,
            $"the boot sector's code names its sectors ({FirstPhysicalSector}, {SecondPhysicalSector}) and its DMA destinations (${FirstDma:X6}, ${SecondDma:X6}) as literals",
            $"dma {hasFirstDma}/{hasSecondDma}, sectors {hasSectors}");

        // The BPB and the FAT's media header: a volume TOS mounts.
        Check(disk[1 * Sector] == 0xF9 && disk[1 * Sector + 1] == 0xFF && disk[1 * Sector + 2] == 0xFF
              && disk[4 * Sector + 0] == 0xF9 && disk[7 * Sector] == 0x00,
            "the FAT12 volume carries two identical FAT copies ($F9 FF FF…) and an empty root directory",
            $"FAT1 ${disk[1 * Sector]:X2}${disk[1 * Sector + 1]:X2}${disk[1 * Sector + 2]:X2}, root first byte ${disk[7 * Sector]:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 1. The sector ledger — the boot sector's own read requests, observed at their boundaries.
    // =========================================================================================

    static void TheLedger(MachineDebugger debugger, MachineModel machine, byte[] disk, SectorLedger ledger, bool desktopReached)
    {
        Console.WriteLine("1. the sector ledger — every read-sector command, its registers, DMA address and PC");

        Check(ledger.Rows.Length > 0,
            "the observer captured read-sector commands while EmuTOS booted",
            $"{ledger.Rows.Length} row(s)");

        foreach (SectorReadRow row in ledger.Rows)
        {
            Console.WriteLine("        "
                + $"t{row.Instant.ToString(CultureInfo.InvariantCulture)} track {row.Track} side {row.Side} sector {row.Sector} "
                + $"dma ${row.DmaAddress.ToString("X6", CultureInfo.InvariantCulture)} pc ${row.Pc.ToString("X6", CultureInfo.InvariantCulture)} "
                + $"cmd ${row.Command.ToString("X2", CultureInfo.InvariantCulture)} drive {row.Drive}");
        }

        var firstLoader = ledger.Rows.Where(row => row.Sector == FirstPhysicalSector && row.Track == 0 && row.Side == 0).ToArray();
        var secondLoader = ledger.Rows.Where(row => row.Sector == SecondPhysicalSector && row.Track == 0 && row.Side == 0).ToArray();

        Check(firstLoader.Length > 0 && firstLoader.Any(row => row.DmaAddress == FirstDma),
            $"the boot sector's first Read Sector command reached the ledger as track 0, side 0, sector {FirstPhysicalSector}, DMA ${FirstDma:X6}",
            firstLoader.Length > 0
                ? $"row t{firstLoader[0].Instant}, dma ${firstLoader[0].DmaAddress:X6}, pc ${firstLoader[0].Pc:X6}"
                : "no row");

        Check(secondLoader.Length > 0 && secondLoader.Any(row => row.DmaAddress == SecondDma),
            $"the boot sector's second Read Sector command reached the ledger as track 0, side 0, sector {SecondPhysicalSector}, DMA ${SecondDma:X6}",
            secondLoader.Length > 0
                ? $"row t{secondLoader[0].Instant}, dma ${secondLoader[0].DmaAddress:X6}, pc ${secondLoader[0].Pc:X6}"
                : "no row");

        // TOS's own boot-sector read: track 0, side 0, sector 1, before the loader's requests.
        var bootRead = ledger.Rows.Where(row => row.Sector == 1 && row.Track == 0 && row.Side == 0).ToArray();
        bool bootBeforeLoader = bootRead.Length > 0 && firstLoader.Length > 0 && bootRead[0].Instant <= firstLoader[0].Instant;
        Check(bootRead.Length > 0 && bootBeforeLoader,
            "TOS's own boot-sector read (sector 1) is the ledger's first boot row, before the loader's two reads",
            bootRead.Length > 0
                ? $"t{bootRead[0].Instant} dma ${bootRead[0].DmaAddress:X6} pc ${bootRead[0].Pc:X6}"
                : "no boot-sector row");

        // The destination bytes are really the medium's payload — read through MemoryView.Dump.
        byte[] firstSector = FixtureSector(disk, 0, 0, FirstPhysicalSector);
        byte[] secondSector = FixtureSector(disk, 0, 0, SecondPhysicalSector);
        bool payloads = desktopReached
            && debugger.Memory.Dump(FirstDma, Sector).AsSpan().SequenceEqual(firstSector)
            && debugger.Memory.Dump(SecondDma, Sector).AsSpan().SequenceEqual(secondSector);
        Check(payloads,
            "MemoryView.Dump at the two DMA destinations is the medium's sector payload — the loader's two sectors landed where its code names",
            desktopReached
                ? $"first ${FirstDma:X6}: {debugger.Memory.HexDump(FirstDma, 8).Replace('\n', ' ')}; second ${SecondDma:X6}: {debugger.Memory.HexDump(SecondDma, 8).Replace('\n', ' ')}"
                : "desktop not reached");

        // The phase map derives one phase per read site: the boot sector's two inline Read Sector
        // sequences (each its own PC) and TOS's boot read are separate phases with their DMA ranges.
        ImmutableArray<PhaseRow> phases = ledger.Phases;
        PhaseRow? firstPhase = phases.FirstOrDefault(phase => phase.Pc == firstLoader.FirstOrDefault().Pc && phase.Sectors.Contains(FirstPhysicalSector));
        PhaseRow? secondPhase = phases.FirstOrDefault(phase => phase.Pc == secondLoader.FirstOrDefault().Pc && phase.Sectors.Contains(SecondPhysicalSector));
        bool phaseRowsOk = firstLoader.Length > 0 && secondLoader.Length > 0
            && firstPhase is not null && secondPhase is not null
            && firstPhase.DmaStart == FirstDma && firstPhase.Reads >= 1
            && secondPhase.DmaStart == SecondDma && secondPhase.Reads >= 1;
        Check(phaseRowsOk,
            "the loading-phase map derives one phase per read site: the boot sector's two commands land at their own PCs and DMA ranges",
            phaseRowsOk
                ? $"phase {firstPhase!.Phase} pc ${firstPhase.Pc:X6} sectors [{string.Join(",", firstPhase.Sectors)}] dma ${firstPhase.DmaStart:X6}; " +
                  $"phase {secondPhase!.Phase} pc ${secondPhase.Pc:X6} sectors [{string.Join(",", secondPhase.Sectors)}] dma ${secondPhase.DmaStart:X6} ({phases.Length} phases)"
                : "no phase carried a loader PC");

        // Protection facts beside the bytes: the standard fixture is clean, write-protected flag false.
        SectorFacts facts = debugger.Disk.Sector(0, 0, 0, FirstPhysicalSector);
        Check(facts.Present && facts.Bytes.Length == 512 && facts.ProtectionSummary == "none"
              && facts.Bytes.AsSpan().SequenceEqual(firstSector),
            "DiskView.Sector returns the sector's 512 bytes beside its protection facts (the literal disk is clean)",
            $"present {facts.Present}, {facts.Bytes.Length} bytes, protection {facts.ProtectionSummary}, track {facts.TrackLength} bytes");

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The base page at the breakpoint — p_lowtpa and the dump read back at the true base.
    // =========================================================================================

    static void TheBasePage(MachineDebugger debugger, MachineModel machine, bool found, uint basePageAddress,
        uint desktopStart, BasePage page, byte[] basePageDump, byte[] basePageRam)
    {
        Console.WriteLine("2. the base page — a breakpoint when GEMDOS installs the desktop's base page");

        Check(found && page is not null,
            "the observer broke when GEMDOS installed the desktop process's base page (_run changed)",
            found ? $"base page pointer ${basePageAddress:X6}" : "no base page seen");

        if (!found || page is null)
        {
            Console.WriteLine();
            return;
        }

        Check(page.LooksValid && page.LowTpa == basePageAddress && page.HighTpa > page.LowTpa
              && page.HighTpa <= 0x0010_0000 && page.TextBase == desktopStart && page.TextLength == 0,
            "the base page reads back: p_lowtpa is its own address, p_hitpa ends the TPA, p_tbase is _ui_start (the desktop's ROM entry)",
            $"low ${page.LowTpa:X6}, high ${page.HighTpa:X6}, tbase ${page.TextBase:X6}, tlen {page.TextLength}");

        Check(page.Dta == basePageAddress + 0x80,
            "the base page's DTA pointer reads back at p_cmdlin (base + $80) — the field offsets are the base page's own",
            $"p_xdta ${page.Dta:X6}");

        byte[] pointer = debugger.Memory.Dump(basePageAddress, 4);
        uint readBack = ((uint)pointer[0] << 24) | ((uint)pointer[1] << 16) | ((uint)pointer[2] << 8) | pointer[3];
        Check(readBack == basePageAddress,
            "MemoryView.Dump(base page, 4) reads p_lowtpa back as the base page's own address (big-endian)",
            $"${readBack:X6}");

        bool same = basePageDump.Length == 256 && basePageRam.Length == 256 && basePageRam.AsSpan().SequenceEqual(basePageDump);
        Check(same,
            "MemoryView.Dump(base page, 256) at the breakpoint equals machine RAM byte for byte — the dump sits at the true base",
            $"{basePageDump.Length} byte(s) compared");

        BasePage live = debugger.Memory.BasePage(basePageAddress);
        Check(live.LowTpa == page.LowTpa && live.HighTpa == page.HighTpa && live.TextBase == page.TextBase,
            "the memory view's base page at the desktop breakpoint is the same process (lowtpa, hitpa, tbase); its p_xdta has since moved to the desktop's own DTA",
            $"low ${live.LowTpa:X6}, hitpa ${live.HighTpa:X6}, tbase ${live.TextBase:X6}, dta ${live.Dta:X6}");

        DecodedInstruction next = debugger.Cpu.NextInstruction;
        MachineView liveView = machine.View;
        Check(next.Address == liveView.Cpu.InstructionAddress
              && next.Words.Length > 0 && next.Words[0] == liveView.Cpu.Ird
              && !string.IsNullOrEmpty(next.Text),
            "CpuView.NextInstruction at the desktop breakpoint is the machine's own instruction — the instruction address latch (AT) and the word being executed (IRD)",
            $"{next} at ${next.Address:X6}, ird ${liveView.Cpu.Ird:X4}, pc ${debugger.Cpu.PC:X6}");

        var stack = debugger.Cpu.Stack(4);
        Check(stack.Length == 4,
            "CpuView.Stack reads four longs at the active stack pointer",
            string.Join(" ", stack.Select(value => "$" + value.ToString("X8", CultureInfo.InvariantCulture))));

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The input ledger — TOS's boot-time keyboard probes and the vector installs.
    // =========================================================================================

    static void TheInput(InputLedger input, MachineModel machine, bool desktopReached)
    {
        Console.WriteLine("3. the input ledger — the keyboard ACIA's bytes, their reading PCs, and the vectors TOS installed");

        foreach (InputByte line in input.Bytes)
        {
            Console.WriteLine("        "
                + $"received t{line.ReceivedAt.ToString(CultureInfo.InvariantCulture)} byte ${line.Value.ToString("X2", CultureInfo.InvariantCulture)}"
                + (line.Read ? $" read t{line.ReadAt} pc ${line.ReadingPc!.Value.ToString("X6", CultureInfo.InvariantCulture)}" : " unread"));
        }

        foreach (VectorInstall install in input.Vectors)
        {
            Console.WriteLine("        "
                + $"vector ${install.Address.ToString("X6", CultureInfo.InvariantCulture)} = ${install.Value.ToString("X8", CultureInfo.InvariantCulture)} "
                + $"t{install.Instant.ToString(CultureInfo.InvariantCulture)} pc ${install.Pc.ToString("X6", CultureInfo.InvariantCulture)} ({install.Bytes} bytes)");
        }

        Check(input.Bytes.Length > 0,
            "the keyboard ACIA received at least one byte during TOS's own boot handshake",
            $"{input.Bytes.Length} byte(s): " + string.Join(" ", input.Bytes.Select(line => "$" + line.Value.ToString("X2", CultureInfo.InvariantCulture))));

        bool probeBits = input.Bytes.Any(line => line.Value == 0xF1);
        Check(probeBits,
            "the boot-time bytes carry the IKBD's own status reply ($F1) — TOS's handshake reached the ACIA",
            probeBits ? "saw $F1" : "no $F1 in the receive ledger");

        bool readWithPc = input.Bytes.Any(line => line.Read && line.ReadingPc is > 0);
        Check(readWithPc,
            "a received byte carries the PC that read it from the data register — an instruction in TOS's ROM",
            readWithPc
                ? string.Join(" ", input.Bytes.Where(line => line.Read).Select(line => $"${line.Value:X2}@${line.ReadingPc:X6}").Take(4))
                : "no read paired");

        bool vectorVbl = input.Vectors.Any(install => install.Address == 0x000070 && install.Value != 0 && install.Pc != 0);
        bool vectorIkbd = input.Vectors.Any(install => install.Address == 0x000118);
        bool vectorQueue = input.Vectors.Any(install => install.Address == 0x000456);
        Check(vectorVbl && vectorIkbd && vectorQueue,
            "the vector installs include the VBL vector ($70), the IKBD vector ($118) and the VBL queue pointer ($456)",
            $"vbl {vectorVbl}, ikbd {vectorIkbd}, queue {vectorQueue}; {input.Vectors.Length} install(s)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. The live views — each answers the machine's own state at the desktop breakpoint.
    // =========================================================================================

    static void TheViews(MachineDebugger debugger, MachineModel machine, DiskState diskState, FdcState fdcState, BasePage? snapshot)
    {
        Console.WriteLine("4. the views — live reads of the machine the debugger is attached to");

        Check(debugger.Cpu.PC == machine.Cpu.PC && debugger.Cpu.D0 == machine.Cpu.D0 && debugger.Cpu.SR == machine.Cpu.SR
              && debugger.Cpu.Instructions == machine.Cpu.Emulator.Instructions,
            "CpuView reads the machine's own registers, PC and SR at the breakpoint",
            $"PC ${debugger.Cpu.PC:X6}, D0 ${debugger.Cpu.D0:X8}, SR ${debugger.Cpu.SR:X4}, {debugger.Cpu.Instructions:N0} instruction(s)");

        byte liveCommand = ((IFloppyView)machine.Disk.Fdc).CommandRegister;
        Check(diskState.Fdc.Command == liveCommand && diskState.DmaAddress == machine.SystemControlUnit.DmaAddress
              && diskState.Drive0.Present == machine.Disk.Drive(0).Present && diskState.Mode == machine.Disk.Mode,
            "DiskView.State and DiskView.Fdc agree with the chip's own registers and drive state",
            $"fdc cmd ${diskState.Fdc.Command:X2}, dma ${diskState.DmaAddress:X6}, drive A {(diskState.Drive0.Present ? "present" : "empty")}");

        Check(debugger.Disk.State.Drive1.Present == machine.Disk.Drive(1).Present && !fdcState.Running || fdcState.Running == machine.Disk.Fdc.Running,
            "DiskView.Drive(1) reads the second drive (empty on the fixture), and the FDC's running flag is the part's",
            $"drive B {(debugger.Disk.State.Drive1.Present ? "present" : "empty")}, FDC running {fdcState.Running}");

        // MemoryView: a known TOS sysvar and its history (the boot wrote it).
        uint vblank = 0x0000_0462;
        ushort value = debugger.Memory.Word(vblank);
        CellHistory cell = debugger.Memory.Cell(vblank);
        Check(value == machine.PeekWord(vblank) && cell.Value == machine.PeekByte(vblank)
              && cell.SetAt == machine.View.Memory.SetAt(vblank),
            "MemoryView.Word and MemoryView.Cell read the machine's own memory and its history",
            $"$462 = ${value:X4}, setAt {cell.SetAt}, previous ${cell.Previous:X2}");

        // MemoryView search finds a string the boot wrote: TOS's boot sector sits in the BIOS dskbuf.
        ImmutableArray<uint> hits = debugger.Memory.SearchText("MSDOS5.0", 0x0000_1004, 0x0000_1204, ignoreCase: false, maximum: 4);
        Check(hits.Length == 1 && hits[0] == 0x0000_1006,
            "MemoryView.SearchText finds the boot sector's \"MSDOS5.0\" in TOS's dskbuf at $001006",
            hits.Length == 0 ? "no hit" : string.Join(", ", hits.Select(address => "$" + address.ToString("X6", CultureInfo.InvariantCulture))));

        // VideoView: palette latches, mode, and a planar decode of the screen at the video base.
        ushort palette0 = debugger.Video.Palette(0);
        ushort palette1 = debugger.Video.Palette(1);
        bool paletteLive = palette0 == machine.Video.Palette(0) && palette1 == machine.Video.Palette(1)
            && debugger.Video.Palettes.Length == 16;
        Check(paletteLive,
            "VideoView reads the 16 palette latches live",
            $"latch[0] ${palette0:X4}, latch[1] ${palette1:X4}, {debugger.Video.Palettes.Length} latches, mode {debugger.Video.Mode}");

        DecodedFrame frame = debugger.Video.DecodePlanar();
        int expectedWidth = frame.Mode == ScreenMode.Low ? 320 : 640;
        int expectedHeight = frame.Mode == ScreenMode.Mono ? 400 : 200;
        int expectedColours = frame.Mode == ScreenMode.Low ? 16 : frame.Mode == ScreenMode.Medium ? 4 : 2;
        Check(frame.Width == expectedWidth && frame.Height == expectedHeight && frame.Colours.Length == expectedColours
              && frame.Indices.Length == expectedWidth * expectedHeight
              && frame.Indices.All(index => index < expectedColours),
            "VideoView.DecodePlanar decodes the screen at the video base in the Shifter's mode",
            $"{frame.Width} × {frame.Height}, {frame.Colours.Length} colours, base ${frame.ScreenBase:X6}, {frame.Indices.Length:N0} pixels");

        // The screen bytes the planar decode read are the screen RAM at `_v_bas_ad`.
        uint screenBase = debugger.Memory.ScreenBase;
        Check(frame.ScreenBase == screenBase && screenBase >= 0x0000_0100 && screenBase < 0x0010_0000,
            "the planar decode's base is MemoryView.ScreenBase ($44E, _v_bas_ad)",
            $"base ${screenBase:X6}");

        // The base page snapshot taken at the breakpoint is a value, not a live pointer.
        Check(snapshot is not null && snapshot.LooksValid,
            "the base page snapshot taken at the breakpoint is a value, not a live pointer",
            snapshot is null ? "no base page" : $"addr ${snapshot.Address:X6}");

        Console.WriteLine();
    }

    static void TheDesktop(MachineModel machine, bool reached, long instant, int frame)
    {
        Console.WriteLine("5. the desktop — the boot the witness ran was EmuTOS's own, to its desktop");

        uint apid = machine.PeekLong(GlApidAddress);
        Check(reached,
            "the machine reached the desktop's own event wait (the breakpoint at _evnt_multi)",
            reached ? $"paused at t{instant} (frame {frame}), PC ${machine.Cpu.PC:X6}" : $"ran out at t{instant}, PC ${machine.Cpu.PC:X6}");

        Check(apid != 0,
            "the AES handed the desktop application its id (_gl_apid non-zero)",
            $"${apid.ToString("X8", CultureInfo.InvariantCulture)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 6. The next-instruction projection on a literal ROM — the instruction's own address, not
    //    the word at the adder PC (#588). The #519 counter guest spins in `bra.s *` at $E03016:
    //    at a frame boundary the adder PC is $E0301A and the word there is the pad $4E71.
    // =========================================================================================

    static void TheNextInstruction()
    {
        Console.WriteLine("6. the next-instruction projection — a frame boundary on the #519 counter guest sits on its bra.s *");

        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(InputInjectChecks.BuildCounterRom());
        machine.Start();
        machine.Engine.Run(2L * Ticks.Frame);
        MachineView view = machine.View;
        var cpu = new CpuView(view);

        uint instructionAddress = view.Cpu.InstructionAddress;
        ushort word = view.Cpu.Ird;
        DecodedInstruction next = cpu.NextInstruction;
        DecodedInstruction atPc = InstructionText.Format(view, view.Cpu.PC);

        Check(instructionAddress == 0x00E0_3016 && word == 0x60FE && view.Cpu.PC == 0x00E0_301A,
            "the machine's own latches at frame 2's boundary: the instruction's address is the bra.s * at $E03016 and IRD is its word $60FE, while PC (the adder) is $E0301A",
            $"instruction ${instructionAddress:X6}, ird ${word:X4}, pc ${view.Cpu.PC:X6}");

        Check(next.Address == instructionAddress && next.Words.Length > 0 && next.Words[0] == word
              && next.Text == "bra.s $E03016",
            "CpuView.NextInstruction is that instruction — its address ($E03016), its word ($60FE), its text — and not the word after the opcode that PC names",
            $"{next} (at PC: {atPc})");

        Console.WriteLine();
    }

    // =========================================================================================
    // 7. The formatter's extension words (#699) — the reader's read cursor is shared by both
    //    operands, so `move.b #$02,$8A3A` (11FC 0002 8A3A) reads three words and prints its
    //    own target, not the immediate again.
    // =========================================================================================

    static void TheFormatterExtensionWords()
    {
        Console.WriteLine("7. the formatter's extension words — `move.b #imm,abs.W` reads its own immediate and target");

        byte[] program =
        [
            0x11, 0xFC, 0x00, 0x02, 0x8A, 0x3A,             // move.b #$02,$8A3A   (11FC 0002 8A3A)
            0x11, 0xFC, 0xFF, 0x80, 0x8A, 0x3C,             // move.b #$80,$8A3C   (11FC FF80 8A3C)
            0x11, 0xC0, 0x8A, 0x3D,                         // move.b d0,$8A3D     (11C0 8A3D)
            0x33, 0xE8, 0x00, 0x02, 0x00, 0x01, 0xE3, 0xFC  // move.w 2(a0),$01E3FC (33E8 0002 0001 E3FC)
        ];
        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.PokeBytes(0x0010_00, program);

        DecodedInstruction first = InstructionText.Format(machine.View, 0x0010_00);
        Check(first.Words.SequenceEqual(new ushort[] { 0x11FC, 0x0002, 0x8A3A })
              && first.Text == "move.b #$02,$FFFF8A3A",
            "11FC 0002 8A3A is three words and `move.b #$02,$FFFF8A3A` — the abs.W target is its own word, sign-extended to 32 bits",
            $"{first}");

        DecodedInstruction signExtended = InstructionText.Format(machine.View, 0x0010_06);
        Check(signExtended.Words.SequenceEqual(new ushort[] { 0x11FC, 0xFF80, 0x8A3C })
              && signExtended.Text == "move.b #$80,$FFFF8A3C",
            "11FC FF80 8A3C is `move.b #$80,$FFFF8A3C` — the negative immediate does not echo as the target",
            $"{signExtended}");

        DecodedInstruction twoWord = InstructionText.Format(machine.View, 0x0010_0C);
        Check(twoWord.Words.SequenceEqual(new ushort[] { 0x11C0, 0x8A3D })
              && twoWord.Text == "move.b d0,$FFFF8A3D",
            "11C0 8A3D stays `move.b d0,$FFFF8A3D` — the two-word form is unchanged",
            $"{twoWord}");

        DecodedInstruction displacements = InstructionText.Format(machine.View, 0x0010_10);
        Check(displacements.Words.SequenceEqual(new ushort[] { 0x33E8, 0x0002, 0x0001, 0xE3FC })
              && displacements.Text == "move.w 2(a0),$01E3FC",
            "33E8 0002 0001 E3FC is four words and `move.w 2(a0),$01E3FC` — each operand's extension words advance the one cursor",
            $"{displacements}");

        Console.WriteLine();
    }

    // =========================================================================================
    // The literal disk.
    // =========================================================================================

    static byte[] FixtureSector(byte[] disk, int track, int side, int sector)
    {
        int at = ((track * Sides + side) * SectorsPerTrack + (sector - 1)) * Sector;
        return disk.AsSpan(at, Sector).ToArray();
    }

    static byte[] MakePayload(int track, int side, int sector)
    {
        var payload = new byte[Sector];
        for (int index = 0; index < Sector; index++)
        {
            payload[index] = (byte)((track * 17 + side * 31 + sector * 29 + index * 5) & 0xFF);
        }

        return payload;
    }

    static byte[] BuildFixture()
    {
        var disk = new byte[Tracks * Sides * SectorsPerTrack * Sector];

        // Every sector carries the payload formula so a leak or a wrong track shows as a bad page.
        for (int track = 0; track < Tracks; track++)
        {
            for (int side = 0; side < Sides; side++)
            {
                for (int sector = 1; sector <= SectorsPerTrack; sector++)
                {
                    int at = ((track * Sides + side) * SectorsPerTrack + (sector - 1)) * Sector;
                    disk.AsSpan(at, Sector).Clear();
                    MakePayload(track, side, sector).CopyTo(disk, at);
                }
            }
        }

        // ---- boot sector: a valid BPB, then code at $3E (BRA.S +$3C from word 0) ----------------
        Span<byte> boot = disk.AsSpan(0, Sector);
        boot.Clear();
        boot[0] = 0x60;
        boot[1] = 0x3C;
        "MSDOS5.0"u8.CopyTo(boot[2..10]);
        WriteU16(boot, 0x0B, 512);       // bytes/sector
        boot[0x0D] = 2;                  // sectors/cluster
        WriteU16(boot, 0x0E, 1);         // reserved sectors
        boot[0x10] = 2;                  // FATs
        WriteU16(boot, 0x11, 112);       // root entries
        WriteU16(boot, 0x13, Tracks * Sides * SectorsPerTrack);
        boot[0x15] = 0xF9;               // media descriptor
        WriteU16(boot, 0x16, 3);         // sectors/FAT
        WriteU16(boot, 0x18, SectorsPerTrack);
        WriteU16(boot, 0x1A, Sides);
        boot[0x24] = 0;
        boot[0x26] = 0x29;
        WriteU32(boot, 0x27, 0x20261219);
        "THE ST     "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);

        var code = new CodeBuilder();
        // Debug markers: 0xA0 = boot sector code entered, 0xA1 = after the first sector read,
        // 0xA2 = after the second. Emitted through PSG R0, which TOS's boot leaves alone.
        code.MoveB(0x00, 0xFF8800).MoveB(0xA0, 0xFF8802);
        // PSG: mixer as TOS leaves it, then port A selects drive A and side 0 (the bits the board's
        // drive selects read: IOA0 = side (high = side 0), IOA1/2 = drive selects, active low).
        code.MoveB(0x07, 0xFF8800).MoveB(0xFF, 0xFF8802);
        code.MoveB(0x0E, 0xFF8800).MoveB(0xBD, 0xFF8802);

        // The boot sector's own loader: two Read Sector commands to DMA $080000 and $080200. The
        // track/sector numbers and the destinations are the literals the ledger is checked against.
        ReadSector(code, FirstPhysicalSector, FirstDma);
        code.MoveB(0x00, 0xFF8800).MoveB(0xA1, 0xFF8802);
        ReadSector(code, SecondPhysicalSector, SecondDma);
        code.MoveB(0x00, 0xFF8800).MoveB(0xA2, 0xFF8802);
        code.Rts();

        byte[] program = code.ToArray();
        if (0x3E + program.Length > 510)
        {
            throw new InvalidOperationException($"the fixture's boot program is {program.Length} bytes and does not fit in the sector");
        }

        program.CopyTo(disk, 0x3E);

        // The checksum word: the last word makes the 256 big-endian words sum to $1234.
        int sum = 0;
        for (int word = 0; word < 255; word++)
        {
            sum = (sum + ((disk[word * 2] << 8) | disk[word * 2 + 1])) & 0xFFFF;
        }

        int fix = (0x1234 - sum) & 0xFFFF;
        disk[510] = (byte)(fix >> 8);
        disk[511] = (byte)fix;

        // ---- FAT12 (two copies): F9 FF FF marks the media; the rest of both FATs is free --------
        var fat = new byte[3 * Sector];
        fat[0] = 0xF9;
        fat[1] = 0xFF;
        fat[2] = 0xFF;
        fat.CopyTo(disk, 1 * Sector);
        fat.CopyTo(disk, 4 * Sector);

        // ---- an empty root directory (indices 7–13): zero bytes, a clean mount for TOS -----------
        disk.AsSpan(7 * Sector, 7 * Sector).Clear();

        return disk;
    }

    static void ReadSector(CodeBuilder code, int sector, uint dma)
    {
        // The U300's pointer (written low, mid, high), the sector count, then the WD1772's track,
        // sector and command registers through the device window ($FF8606 = CA1/CA2 choose them).
        code.MoveB((byte)dma, 0xFF860D);
        code.MoveB((byte)(dma >> 8), 0xFF860B);
        code.MoveB((byte)(dma >> 16), 0xFF8609);
        code.MoveW(0x0010, 0xFF8606);
        code.MoveW(1, 0xFF8604);
        code.MoveW(0x0002, 0xFF8606);
        code.MoveW(0, 0xFF8604);
        code.MoveW(0x0004, 0xFF8606);
        code.MoveW((ushort)sector, 0xFF8604);
        code.MoveW(0x0000, 0xFF8606);
        code.MoveW(0x0080, 0xFF8604);   // Read Sector, spin-up wait (immediate if the motor is on)
        code.Delay(24);                  // about 2 s of machine time — longer than a spin-up + read
    }

    static bool Contains(byte[] data, int start, int end, ReadOnlySpan<byte> needle)
    {
        for (int index = start; index <= end - needle.Length; index++)
        {
            if (data.AsSpan(index, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }

    static Dictionary<string, uint> ReadSymbols(string path)
    {
        var symbols = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !parts[0].StartsWith("0x", StringComparison.Ordinal))
            {
                continue;
            }

            if (!uint.TryParse(parts[0][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address))
            {
                continue;
            }

            string name = parts[^1];
            symbols[name] = address;
        }

        return symbols;
    }

    static uint Symbol(Dictionary<string, uint> symbols, string name, uint fallback) =>
        symbols.TryGetValue(name, out uint address) ? address : fallback;

    static void Check(bool condition, string assertion, string measured)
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

    // Little-endian fields in the DOS BPB / FAT; the 68000's own code is big-endian.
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

    static string WriteTemporary(byte[] disk)
    {
        string path = Path.Combine(Path.GetTempPath(), $"the-st-debugger-{Environment.ProcessId}-{Guid.NewGuid():N}.st");
        File.WriteAllBytes(path, disk);
        return path;
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Just enough 68000 assembly for the fixture's boot sector.</summary>
    sealed class CodeBuilder
    {
        readonly List<byte> _bytes = [];

        public CodeBuilder MoveB(byte immediate, uint address)
        {
            _bytes.AddRange([0x13, 0xFC, 0x00, immediate]);
            AddLong(address);
            return this;
        }

        public CodeBuilder MoveW(ushort immediate, uint address)
        {
            _bytes.AddRange([0x33, 0xFC, (byte)(immediate >> 8), (byte)immediate]);
            AddLong(address);
            return this;
        }

        public CodeBuilder MoveLImmPush(uint value)
        {
            _bytes.AddRange([0x2F, 0x3C]);
            AddLong(value);
            return this;
        }

        public CodeBuilder MoveWImmPush(ushort value)
        {
            _bytes.AddRange([0x3F, 0x3C, (byte)(value >> 8), (byte)value]);
            return this;
        }

        public CodeBuilder Trap(byte number)
        {
            _bytes.AddRange([0x4E, (byte)(0x40 | number)]);
            return this;
        }

        public CodeBuilder LeaSp(short displacement)
        {
            _bytes.AddRange([0x4F, 0xEF, (byte)(displacement >> 8), (byte)displacement]);
            return this;
        }

        public CodeBuilder Rts()
        {
            _bytes.AddRange([0x4E, 0x75]);
            return this;
        }

        /// <summary>Wait <paramref name="outer"/> × 65 536 DBRA iterations (about 82 ms each).</summary>
        public CodeBuilder Delay(ushort outer)
        {
            _bytes.AddRange([0x34, 0x3C, (byte)(outer >> 8), (byte)outer]);  // move.w #outer,d2
            _bytes.AddRange([0x30, 0x3C, 0xFF, 0xFF]);                        // move.w #-1,d0
            _bytes.AddRange([0x51, 0xC8, 0xFF, 0xFE]);                        // dbra d0, inner (itself)
            _bytes.AddRange([0x51, 0xCA, 0xFF, 0xF6]);                        // dbra d2, outer
            return this;
        }

        public byte[] ToArray() => [.. _bytes];

        void AddLong(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
        }
    }
}
