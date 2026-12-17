#if DEBUG
// ============================================================================================
// check-io-widths — the table-driven bus rows for the blocks #340 did not cover (#348).
//
// Every row here drives `Machine` (CPU bus -> SCU -> chip), never a chip method, and its address
// or width expectations come from `io-widths-oracles.tsv` and the data registry rather than a
// hand-copied list: the oracle rows select the addresses, the registry records the law, and each
// row asserts the one fact that block's width/lane question turns on. No per-chip semantic clone
// lives here (`check-controllers`, `check-video`, `check-palette`, `check-disk` keep those); this
// is the bus seam only.
// ============================================================================================

using System.Globalization;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static partial class IoWidthChecks
{
    static void TheBlockRows()
    {
        TheFdcDmaRows();
        TheSoundPageRows();
        TheControllerPortRows();
        ThePaletteShifterRows();
        TheAbsentDeviceRows();
        TheLongCycleRows();
    }

    // ---- 10a. FDC/DMA $FF8604-$FF860E --------------------------------------------------------

    static void TheFdcDmaRows()
    {
        Console.WriteLine("13a. FDC/DMA $FF8604–$FF860E — word-only registers, A1 aliases, byte counter, byte access faults (#350)");

        List<OracleRow> all = LoadOracleRows();
        List<OracleRow> ste = all.Where(row => row.Source == "hatari-ste"
                                               && row.Address >= 0xFF8604 && row.Address <= 0xFF860E).ToList();

        uint[] wordRegisters = ste.Where(row => row.Width == "SIZE_WORD")
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        uint[] counterBytes = ste.Where(row => row.Width == "SIZE_BYTE"
                                               && row.ReadHandler.Contains("FDC_DmaAddress", StringComparison.Ordinal))
            .Select(row => row.Address).OrderBy(address => address).ToArray();

        Check(wordRegisters.SequenceEqual(new uint[] { 0xFF8604, 0xFF8606 })
              && counterBytes.SequenceEqual(new uint[] { 0xFF8609, 0xFF860B, 0xFF860D }),
            "the oracle table names two SIZE_WORD registers ($FF8604/$FF8606) and three byte counter rows ($FF8609/0B/0D)",
            $"word rows ${string.Join(",$", wordRegisters.Select(address => address.ToString("X6")))}; " +
            $"counter rows ${string.Join(",$", counterBytes.Select(address => address.ToString("X6")))} " +
            "(ioMemTabSTE.c:126-127, 129-133)");

        // #350 decision 1: the oracle rows derive the word-only set — the two SIZE_WORD
        // registers and the four even void bytes that A1 aliases ($FF8608/0A/0C/0E). After #350
        // a byte access to any of them faults at the SCU decode; a word cycle is valid.
        uint[] wordOnly = ste.Where(row => (row.Address & 1) == 0
                                           && (row.Width == "SIZE_WORD" || row.ReadHandler == "IoMem_VoidRead"))
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        uint[] modeAliases = wordOnly.Where(address => (address & 0x02) != 0).OrderBy(address => address).ToArray();
        uint[] windowAliases = wordOnly.Where(address => (address & 0x02) == 0).OrderBy(address => address).ToArray();
        uint baseMode = wordRegisters[1];             // $FF8606, the DMA mode/status word

        Check(wordOnly.SequenceEqual(new uint[] { 0xFF8604, 0xFF8606, 0xFF8608, 0xFF860A, 0xFF860C, 0xFF860E })
              && modeAliases.SequenceEqual(new uint[] { 0xFF8606, 0xFF860A, 0xFF860E })
              && windowAliases.SequenceEqual(new uint[] { 0xFF8604, 0xFF8608, 0xFF860C }),
            "the oracle table derives six word-only addresses, split into the window word ($FF8604/08/0C) and the mode word ($FF8606/0A/0E)",
            $"word-only ${string.Join(",$", wordOnly.Select(address => address.ToString("X6")))}; " +
            $"window ${string.Join(",$", windowAliases.Select(address => address.ToString("X6")))}; " +
            $"mode ${string.Join(",$", modeAliases.Select(address => address.ToString("X6")))}");

        // a word write lands both bytes of the 16-bit mode register through every alias; the word
        // read answers the status word (no error, plus the last device-window value in bits 3-15).
        var modeBench = new BusBench();
        long at = 1_000;
        foreach (uint alias in modeAliases)
        {
            modeBench.Write(at, alias, 0x0100);
            at += 400;
            modeBench.Read(at, baseMode);
            at += 400;
            modeBench.Read(at, alias);
            at += 400;
        }

        modeBench.RunTo(at + 400);
        bool modeOk = modeBench.Machine.Disk.Mode == 0x0100
                      && modeBench.Driver.Answers.Count == modeAliases.Length * 2
                      && modeBench.Driver.Faulted.All(faulted => !faulted);
        int wrongModeReads = 0;
        foreach (ushort answer in modeBench.Driver.Answers)
        {
            if (answer != 0x0001)
            {
                wrongModeReads++;
                modeOk = false;
            }
        }

        Check(modeOk,
            "a word write of $0100 at $FF8606 and its A1 aliases lands both bytes — Disk.Mode is $0100 and the word reads status $0001 (no error, count zero, no request)",
            $"mode ${modeBench.Machine.Disk.Mode:X4}, {modeBench.Driver.Answers.Count} read(s) " +
            string.Join(" ", modeBench.Driver.Answers.Select(answer => $"${answer:X4}")) +
            $", {modeBench.Driver.Faulted.Count(faulted => faulted)} fault(s), {wrongModeReads} read(s) not $0001 " +
            "(status bits 0-2; the mode word is read back through Disk.Mode)");

        // the device-window word at $FF8604 and its aliases reads one FDC status word
        var windowBench = new BusBench();
        at = 1_000;
        foreach (uint alias in windowAliases)
        {
            windowBench.Read(at, alias);
            at += 400;
        }

        windowBench.RunTo(at + 400);
        bool windowOk = windowBench.Driver.Answers.Count == windowAliases.Length
                        && windowBench.Driver.Faulted.All(faulted => !faulted)
                        && windowBench.Driver.Answers.Distinct().Count() == 1;

        Check(windowOk,
            "a word read of $FF8604 and its A1 aliases answers the same FDC status word — A1 names the same register",
            $"{windowBench.Driver.Answers.Count} answer(s): " +
            string.Join(" ", windowBench.Driver.Answers.Select(answer => $"${answer:X4}")) +
            $", {windowBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // the byte counter triple: software writes low -> mid -> high (Hatari's ripple-carry note
        // is on the low byte); the SCU's 22-bit DMA address carries the composed result.
        var counterBench = new BusBench();
        at = 1_000;
        uint lowAddress = counterBytes[2], midAddress = counterBytes[1], highAddress = counterBytes[0];
        counterBench.Write(at, lowAddress, 0x22, bytes: true);   // $FF860D
        at += 400;
        counterBench.Write(at, midAddress, 0x11, bytes: true);   // $FF860B
        at += 400;
        counterBench.Write(at, highAddress, 0x0C, bytes: true);  // $FF8609
        at += 400;
        counterBench.Read(at, highAddress, bytes: true);
        at += 400;
        counterBench.Read(at, midAddress, bytes: true);
        at += 400;
        counterBench.Read(at, lowAddress, bytes: true);
        counterBench.RunTo(at + 400);

        bool counterOk = counterBench.Machine.SystemControlUnit.DmaAddress == 0x0C1122
                         && counterBench.Driver.Answers.Count == 3
                         && counterBench.Driver.Faulted.All(faulted => !faulted)
                         && (byte)(counterBench.Driver.Answers[0] & 0xFF) == 0x0C
                         && (byte)(counterBench.Driver.Answers[1] & 0xFF) == 0x11
                         && (byte)(counterBench.Driver.Answers[2] & 0xFF) == 0x22;

        Check(counterOk,
            "the three byte counter rows $FF8609/0B/0D compose the 24-bit DMA address through the bus (low -> mid -> high written, read back high -> low)",
            $"DmaAddress ${counterBench.Machine.SystemControlUnit.DmaAddress:X6} (wanted $0C1122), " +
            $"reads ${(counterBench.Driver.Answers.Count > 2 ? counterBench.Driver.Answers[0] & 0xFF : 0):X2}/" +
            $"${(counterBench.Driver.Answers.Count > 2 ? counterBench.Driver.Answers[1] & 0xFF : 0):X2}/" +
            $"${(counterBench.Driver.Answers.Count > 2 ? counterBench.Driver.Answers[2] & 0xFF : 0):X2}");

        // #350 decision 1: U300 is word-only — a byte access raises BERR at the SCU decode before
        // Disk.Register, through both the word registers and their A1 aliases.
        var byteBench = new BusBench();
        at = 1_000;
        foreach (uint alias in wordOnly)
        {
            byteBench.Write(at, alias, 0x00, bytes: true);
            at += 400;
            byteBench.Read(at, alias, bytes: true);
            at += 400;
        }

        byteBench.RunTo(at + 400);
        bool byteOk = wordOnly.Length == 6
                      && byteBench.Driver.Faulted.Count == wordOnly.Length * 2
                      && byteBench.Driver.Faulted.All(faulted => faulted);

        Check(byteOk,
            "U300 is word-only (#350 decision 1) — every oracle-derived word-only address faults both a byte store and a byte load through the bus",
            $"{wordOnly.Length} address(es) x (store + load), {byteBench.Driver.Faulted.Count(faulted => faulted)} of " +
            $"{wordOnly.Length * 2} access(es) faulted; registry rows class=bus-fault fault/fault; " +
            "Hatari ioMemTabSTE.c:126-127 SIZE_WORD, Steem ior.cpp:286-288; die study keeps the uncertainty (U400 assumed)");
        Console.WriteLine();
    }

    // ---- 10b. Sound/Microwire $FF8900-$FF89FF ------------------------------------------------

    static void TheSoundPageRows()
    {
        Console.WriteLine("13b. Sound/Microwire $FF8900–$FF89FF — decoded bytes, counter triple, word rows, every hole");

        List<OracleRow> all = LoadOracleRows();
        uint[] wordRows = all.Where(row => row.Source == "hatari-ste"
                                           && row.Address >= 0xFF8900 && row.Address <= 0xFF89FF
                                           && row.Width == "SIZE_WORD")
            .Select(row => row.Address).OrderBy(address => address).ToArray();

        Check(wordRows.SequenceEqual(new uint[] { 0xFF8900, 0xFF8922, 0xFF8924 }),
            "the oracle table declares three SIZE_WORD rows in the page — $FF8900 SCNTL, $FF8922 and $FF8924 Microwire words",
            $"${string.Join(",$", wordRows.Select(address => address.ToString("X6")))} " +
            "(ioMemTabSTE.c:142,164,165; Steem device_map.h:172,201,202)");

        Dictionary<uint, RegistryRow> registry = ExpandRegistry(LoadRegistry(), out _);
        uint[] page = Enumerable.Range(0, 256).Select(index => (uint)(0xFF8900 + index)).ToArray();
        bool pageClassified = page.All(registry.ContainsKey);
        uint[] decoded = page.Where(address => registry.TryGetValue(address, out RegistryRow? row)
                                               && row.Read == "answer").ToArray();

        Check(pageClassified && decoded.Length == 64,
            "the registry classifies all 256 page bytes and the bus answers exactly 64 — the 64-byte sound block $FF8900-$FF893F (the sixteen register bytes and the void bytes inside the window)",
            $"{page.Length} page bytes, {decoded.Length} answer row(s): " +
            $"${string.Join(",", decoded.Select(address => address.ToString("X6")))}");

        // the whole page through the bus: every byte inside the 64-byte block answers (or faults
        // nowhere), every byte outside $FF8940-$FF89FF faults a read
        var readSweep = new BusBench();
        long at = 1_000;
        foreach (uint address in page)
        {
            readSweep.Read(at, address, bytes: true);
            at += 150;
        }

        readSweep.RunTo(at + 500);
        int readMismatch = 0;
        int readFaults = 0;
        int voidMismatch = 0;
        var counterBytes = new HashSet<uint> { 0xFF8909, 0xFF890B, 0xFF890D };
        for (int i = 0; i < page.Length && i < readSweep.Driver.Faulted.Count; i++)
        {
            bool faulted = readSweep.Driver.Faulted[i];
            if (faulted)
            {
                readFaults++;
            }

            RegistryRow row = registry[page[i]];
            bool expectedFault = row.Read == "fault";
            if (faulted != expectedFault)
            {
                readMismatch++;
            }

            // the void bytes inside the 64-byte window answer the idle image $FF (#374)
            if (page[i] < 0xFF8940 && row.Class == "ignored-write" && !counterBytes.Contains(page[i]))
            {
                ushort answer = i < readSweep.Driver.Answers.Count ? readSweep.Driver.Answers[i] : (ushort)0;
                if ((answer & 0xFF) != 0xFF)
                {
                    voidMismatch++;
                }
            }
        }

        Check(readMismatch == 0 && readFaults == page.Length - decoded.Length && voidMismatch == 0,
            "every byte of the page inside the 64-byte block answers (void bytes $FF), and every byte from $FF8940 to $FF89FF is a bus error on a read (#374)",
            $"{page.Length} byte read(s), {readFaults} fault(s), {readMismatch} mismatch(es), {voidMismatch} void answer(s) not $FF; " +
            $"want {page.Length - decoded.Length} faults and {decoded.Length} answers");

        var writeSweep = new BusBench();
        at = 1_000;
        foreach (uint address in page)
        {
            writeSweep.Write(at, address, 0x00, bytes: true);
            at += 150;
        }

        writeSweep.RunTo(at + 500);
        int storeFaults = writeSweep.Driver.Faulted.Count(faulted => faulted);
        int outsideStores = page.Count(address => address > 0xFF893F);
        Check(storeFaults == outsideStores && writeSweep.Driver.Faulted.Count == page.Length,
            "every store inside the 64-byte block completes (accepted or ignored), and every store outside $FF8940-$FF89FF is a bus error (#374)",
            $"{writeSweep.Driver.Faulted.Count} store(s), {storeFaults} fault(s), want {outsideStores} faults outside the window");

        // the channel's writable bytes (the frame base and top, six bytes) read back what was written
        uint[] readNets = page.Where(SystemControlUnit.HasReadNet).ToArray();
        uint[] baseTop = readNets.Where(address => SystemControlUnit.HasWriteNet(address) && address != 0xFF8901)
            .OrderBy(address => address).ToArray();

        var bytesBench = new BusBench();
        at = 1_000;
        byte[] writtenBytes = [0x31, 0x22, 0x43, 0x34, 0x55, 0x66];
        for (int i = 0; i < baseTop.Length; i++)
        {
            bytesBench.Write(at, baseTop[i], writtenBytes[i], bytes: true);
            at += 300;
            bytesBench.Read(at, baseTop[i], bytes: true);
            at += 300;
        }

        bytesBench.RunTo(at + 300);
        bool bytesOk = baseTop.Length == 6 && bytesBench.Driver.Answers.Count == baseTop.Length
                       && bytesBench.Driver.Faulted.All(faulted => !faulted);
        byte[] maskedBytes = [(byte)(writtenBytes[0] & 0x3F), writtenBytes[1], (byte)(writtenBytes[2] & 0xFE),
                              (byte)(writtenBytes[3] & 0x3F), writtenBytes[4], (byte)(writtenBytes[5] & 0xFE)];
        for (int i = 0; i < baseTop.Length && i < bytesBench.Driver.Answers.Count; i++)
        {
            if ((byte)(bytesBench.Driver.Answers[i] & 0xFF) != maskedBytes[i])
            {
                bytesOk = false;
            }
        }

        Check(bytesOk,
            "the frame base and top bytes (six writable read nets of the channel) store their masks — high bytes keep six bits ($3F), low bytes clear bit 0 ($FE), middle bytes are full (#372)",
            $"{baseTop.Length} byte(s): ${string.Join(",", baseTop.Select(address => address.ToString("X6")))}; " +
            $"wrote ${string.Join(" ", writtenBytes.Select(value => value.ToString("X2")))} → read " +
            $"${string.Join(" ", bytesBench.Driver.Answers.Select(answer => (answer & 0xFF).ToString("X2")))} " +
            $"(want ${string.Join(" ", maskedBytes.Select(value => value.ToString("X2")))}), {bytesBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // the counter triple is read-only and answers the running address; with the channel enabled
        // and no requester the counter stands at the frame base, so the three bytes are exact.
        uint[] counterTriple = readNets.Where(address => !SystemControlUnit.HasWriteNet(address))
            .OrderBy(address => address).ToArray();
        var counterBench = new BusBench();
        at = 1_000;
        counterBench.Write(at, 0xFF8903, 0x12, bytes: true);   // base high
        at += 300;
        counterBench.Write(at, 0xFF8905, 0x34, bytes: true);   // base mid
        at += 300;
        counterBench.Write(at, 0xFF8907, 0x00, bytes: true);   // base low
        at += 300;
        counterBench.Write(at, 0xFF8901, 0x01, bytes: true);   // SCNTL enable -> counter = base
        at += 400;
        foreach (uint address in counterTriple)
        {
            counterBench.Read(at, address, bytes: true);
            at += 300;
        }

        counterBench.RunTo(at + 300);
        bool counterOk = counterTriple.Length == 3
                         && (counterBench.Machine.SystemControlUnit.SoundAddress & 0xFFFF00) == 0x123400
                         && (counterBench.Machine.SystemControlUnit.SoundAddress & 1) == 0
                         && counterBench.Driver.Answers.Count == 3
                         && counterBench.Driver.Faulted.All(faulted => !faulted)
                         && (byte)(counterBench.Driver.Answers[0] & 0xFF) == 0x12
                         && (byte)(counterBench.Driver.Answers[1] & 0xFF) == 0x34
                         && (byte)(counterBench.Driver.Answers[2] & 1) == 0
                         && (byte)(counterBench.Driver.Answers[2] & 0xFF) != 0xFF;   // never the idle image

        Check(counterOk,
            "the read-only counter triple $FF8909/0B/0D answers the running sound address through the bus (base $123400 -> $12/$34/even low; the requester advances the low byte once SCNTL enables)",
            $"SoundAddress ${counterBench.Machine.SystemControlUnit.SoundAddress:X6}, " +
            $"reads ${(counterBench.Driver.Answers.Count > 0 ? counterBench.Driver.Answers[0] & 0xFF : 0):X2}/" +
            $"${(counterBench.Driver.Answers.Count > 1 ? counterBench.Driver.Answers[1] & 0xFF : 0):X2}/" +
            $"${(counterBench.Driver.Answers.Count > 2 ? counterBench.Driver.Answers[2] & 0xFF : 0):X2}, " +
            $"{counterBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // word lane at $FF8900: the oracle's SIZE_WORD row; the byte register answers the word
        // read, and a word write's low byte is the SCNTL store the model's decode performs.
        var controlBench = new BusBench();
        controlBench.Write(1_000, 0xFF8900, 0x0102);            // word: low byte $02 -> SCNTL
        controlBench.Read(1_400, 0xFF8900);
        controlBench.RunTo(2_000);

        Check(controlBench.Machine.SystemControlUnit.SoundControl == 0x02
              && controlBench.Driver.Answers.Count == 1 && controlBench.Driver.Answers[0] == 0x0002
              && controlBench.Driver.Faulted.All(faulted => !faulted),
            "the SIZE_WORD row $FF8900: a word write of $0102 stores SCNTL $02 (low byte) and the word read answers $0002",
            $"SCNTL ${controlBench.Machine.SystemControlUnit.SoundControl:X2}, " +
            $"word read ${(controlBench.Driver.Answers.Count > 0 ? controlBench.Driver.Answers[0] : 0):X4}");

        // SAMPMOD at $FF8920/21 and the Microwire words at $FF8922 / $FF8924
        var sndcsBench = new BusBench();
        sndcsBench.Write(1_000, 0xFF8921, 0x81, bytes: true);   // byte write -> SAMPMOD
        sndcsBench.Read(1_400, 0xFF8921, bytes: true);          // byte read
        sndcsBench.Read(1_800, 0xFF8920);                       // word read of the word base
        sndcsBench.Write(2_200, 0xFF8920, 0x0087);              // word write -> SAMPMOD (masked $8F)
        sndcsBench.Read(2_600, 0xFF8920);                       // word read
        sndcsBench.Read(3_000, 0xFF8921, bytes: true);          // byte read
        sndcsBench.RunTo(3_600);

        var sndcsAnswers = sndcsBench.Driver.Answers;
        Check(sndcsAnswers.Count == 4
              && (byte)(sndcsAnswers[0] & 0xFF) == 0x81
              && sndcsAnswers[1] == 0x0081
              && sndcsAnswers[2] == 0x0083
              && (byte)(sndcsAnswers[3] & 0xFF) == 0x83
              && sndcsBench.Driver.Faulted.All(faulted => !faulted),
            "SAMPMOD $FF8920/21 answers both its byte and the word base, and a word write reaches it ($81 -> word $0081, word $0087 -> low byte $83: bits 2-3 do not exist)",
            $"{sndcsAnswers.Count} answer(s): " +
            string.Join(" ", sndcsAnswers.Select(answer => $"${answer:X4}")) +
            $", {sndcsBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        var microwireBench = new BusBench();
        microwireBench.Write(1_000, 0xFF8924, 0xF0F0);          // mask word, idle
        microwireBench.Read(1_400, 0xFF8924);                   // word read back
        microwireBench.Read(1_800, 0xFF8925, bytes: true);      // low byte of the mask
        microwireBench.Write(2_200, 0xFF8922, 0x1234);          // start a transfer (word)
        microwireBench.Write(2_400, 0xFF8924, 0x00FF);          // mask write aborts the running shift
        microwireBench.RunTo(3_200);

        var wires = microwireBench.Machine.Sound;
        var wireAnswers = microwireBench.Driver.Answers;
        Check(wireAnswers.Count == 2
              && wireAnswers[0] == 0xF0F0
              && (byte)(wireAnswers[1] & 0xFF) == 0xF0
              && wires.MicrowireTransfers == 1 && wires.MicrowireAborts == 1 && !wires.MicrowireShift
              && microwireBench.Driver.Faulted.All(faulted => !faulted),
            "the SIZE_WORD Microwire rows: $FF8924 reads back the mask word and its low byte; a word write at $FF8922 starts a transfer, a mask write aborts it",
            $"mask ${(wireAnswers.Count > 0 ? wireAnswers[0] : 0):X4}, low ${(wireAnswers.Count > 1 ? wireAnswers[1] & 0xFF : 0):X2}, " +
            $"transfers {wires.MicrowireTransfers}, aborts {wires.MicrowireAborts}, shifting {wires.MicrowireShift}");
        Console.WriteLine();
    }

    // ---- 10c. Controllers/ports $FF9200-$FF9222 ----------------------------------------------

    static void TheControllerPortRows()
    {
        Console.WriteLine("13c. Controllers/ports $FF9200–$FF9222 — word-only joypads, pad bytes, pen bytes, gaps");

        List<OracleRow> all = LoadOracleRows();
        uint[] wordRegisters = all.Where(row => row.Source == "hatari-ste"
                                                && row.Address >= 0xFF9200 && row.Address <= 0xFF9222
                                                && row.Width == "SIZE_WORD")
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        uint[] padBytes = all.Where(row => row.Source == "hatari-ste"
                                           && row.Address >= 0xFF9200 && row.Address <= 0xFF9222
                                           && row.Width == "SIZE_BYTE"
                                           && row.ReadHandler.Contains("Joy_StePadAnalog", StringComparison.Ordinal))
            .Select(row => row.Address).OrderBy(address => address).ToArray();

        Check(wordRegisters.SequenceEqual(new uint[] { 0xFF9200, 0xFF9202, 0xFF9220, 0xFF9222 })
              && padBytes.SequenceEqual(new uint[] { 0xFF9211, 0xFF9213, 0xFF9215, 0xFF9217 }),
            "the oracle table names four SIZE_WORD port registers and four SIZE_BYTE pad bytes",
            $"word ${string.Join(",$", wordRegisters.Select(address => address.ToString("X6")))}; " +
            $"pad bytes ${string.Join(",$", padBytes.Select(address => address.ToString("X6")))} " +
            "(ioMemTabSTE.c:204-211)");

        // the word registers answer the empty port (joypads released, pen zero) and ignore a store
        var wordBench = new BusBench();
        long at = 1_000;
        foreach (uint address in wordRegisters)
        {
            wordBench.Write(at, address, 0x1234);
            at += 400;
            wordBench.Read(at, address);
            at += 400;
        }

        wordBench.RunTo(at + 400);
        bool wordOk = wordBench.Driver.Answers.Count == wordRegisters.Length
                      && wordBench.Driver.Faulted.All(faulted => !faulted);
        for (int i = 0; i < wordRegisters.Length && i < wordBench.Driver.Answers.Count; i++)
        {
            // the reference's numbers, spelled: released pad bits $FFFF (joy.c:403-417), pen $0000 (:585-599)
            ushort wanted = wordRegisters[i] < 0xFF9220 ? (ushort)0xFFFF : (ushort)0x0000;
            if (wordBench.Driver.Answers[i] != wanted)
            {
                wordOk = false;
            }
        }

        Check(wordOk,
            "the four word registers answer the empty port through the bus — $FF9200/02 $FFFF (released pad bits), $FF9220/22 $0000 (pen) — and a store changes nothing",
            $"{wordBench.Driver.Answers.Count} answer(s): " +
            string.Join(" ", wordBench.Driver.Answers.Select(answer => $"${answer:X4}")) +
            " (Hatari joy.c:403-417, :585-599; design/input-path.md §8)");

        // a byte access to a word-only register is refused (the SCU faults it, not a chip method)
        var byteRefusal = new BusBench();
        at = 1_000;
        foreach (uint address in wordRegisters)
        {
            byteRefusal.Read(at, address, bytes: true);
            at += 400;
        }

        byteRefusal.RunTo(at + 400);
        Check(byteRefusal.Driver.Faulted.Count(faulted => faulted) == wordRegisters.Length
              && byteRefusal.Driver.Faulted.Count == wordRegisters.Length,
            "a byte access at $FF9200/02 and $FF9220/22 is a bus error — word access only, per design/input-path.md §8 and joy.c",
            $"{byteRefusal.Driver.Faulted.Count(faulted => faulted)} of {wordRegisters.Length} byte read(s) faulted");

        // the pad bytes answer the neutral $24, and a store is ignored
        var padBench = new BusBench();
        at = 1_000;
        foreach (uint address in padBytes)
        {
            padBench.Write(at, address, 0x5A, bytes: true);
            at += 400;
            padBench.Read(at, address, bytes: true);
            at += 400;
        }

        padBench.RunTo(at + 400);
        bool padOk = padBench.Driver.Answers.Count == padBytes.Length
                     && padBench.Driver.Faulted.All(faulted => !faulted);
        foreach (ushort answer in padBench.Driver.Answers)
        {
            if ((byte)(answer & 0xFF) != 0x24)   // STE_JOY_ANALOG_MID_VALUE = $24 (joy.c:32, :630)
            {
                padOk = false;
            }
        }

        Check(padOk,
            "the four pad bytes $FF9211/13/15/17 answer the neutral $24 through the bus, and a byte store $5A is ignored",
            $"{padBench.Driver.Answers.Count} answer(s): " +
            string.Join(" ", padBench.Driver.Answers.Select(answer => $"${answer & 0xFF:X2}")) +
            " (STE_JOY_ANALOG_MID_VALUE = $24; joy.c:32, :630)");

        // the named oracle gap D8 inside the port block: unassigned cells answer idle $FF and
        // ignore stores; $FF9210's word is one of them (Steem lists a paddle word there).
        uint[] gaps = DivergenceAddresses("D8")
            .Where(address => address >= 0xFF9200 && address <= 0xFF9222)
            .OrderBy(address => address).ToArray();

        var gapBench = new BusBench();
        at = 1_000;
        foreach (uint address in gaps)
        {
            gapBench.Write(at, address, 0x5A, bytes: true);
            at += 300;
            gapBench.Read(at, address, bytes: true);
            at += 300;
        }

        gapBench.RunTo(at + 300);
        bool gapOk = gaps.Length == 13
                     && gapBench.Driver.Answers.Count == gaps.Length
                     && gapBench.Driver.Faulted.All(faulted => !faulted);
        foreach (ushort answer in gapBench.Driver.Answers)
        {
            if ((byte)(answer & 0xFF) != 0xFF)   // the idle image, spelled
            {
                gapOk = false;
            }
        }

        Check(gapOk,
            "the D8 gaps $FF9204–$FF9210 answer the idle $FF through the bus and ignore a store (Steem joy.c calls them Illegal; D8 -> system-control-unit.md §18)",
            $"{gaps.Length} gap byte(s): ${string.Join(",$", gaps.Select(address => address.ToString("X6")))}; " +
            $"{gapBench.Driver.Answers.Count} answer(s), {gapBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");
        Console.WriteLine();
    }

    // ---- 10d. Palette/Shifter $FF8240-$FF8265 ------------------------------------------------

    static void ThePaletteShifterRows()
    {
        Console.WriteLine("13d. Palette/Shifter $FF8240–$FF8265 — palette word/byte lanes, Shifter pairs, recorded divergences");

        List<OracleRow> all = LoadOracleRows();
        uint[] paletteWords = all.Where(row => row.Source == "hatari-ste"
                                               && row.Address >= 0xFF8240 && row.Address <= 0xFF825F
                                               && row.Width == "SIZE_WORD")
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        uint[] modePair = all.Where(row => row.Source == "hatari-ste"
                                           && (row.Address == 0xFF8260 || row.Address == 0xFF8261)
                                           && row.Width == "SIZE_BYTE")
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        uint[] scrollPair = all.Where(row => row.Source == "hatari-ste"
                                             && (row.Address == 0xFF8264 || row.Address == 0xFF8265)
                                             && row.Width == "SIZE_BYTE")
            .Select(row => row.Address).OrderBy(address => address).ToArray();

        Check(paletteWords.Length == 16 && modePair.SequenceEqual(new uint[] { 0xFF8260, 0xFF8261 })
              && scrollPair.SequenceEqual(new uint[] { 0xFF8264, 0xFF8265 }),
            "the oracle table names sixteen SIZE_WORD palette rows and two SIZE_BYTE pairs (mode $FF8260/61, scroll $FF8264/65)",
            $"{paletteWords.Length} palette word(s), mode ${string.Join(",$", modePair.Select(a => a.ToString("X6")))}; " +
            $"scroll ${string.Join(",$", scrollPair.Select(a => a.ToString("X6")))} (ioMemTabSTE.c:103-123)");

        // every palette word lands both bytes through the bus and reads back as the full 16-bit
        // 12-bit latch: every write is masked to $0FFF and read back masked (#350 decision 5).
        var paletteBench = new BusBench();
        long at = 1_000;
        for (int i = 0; i < paletteWords.Length; i++)
        {
            paletteBench.Write(at, paletteWords[i], (ushort)(0xA500 | i));
            at += 300;
            paletteBench.Read(at, paletteWords[i]);
            at += 300;
        }

        paletteBench.RunTo(at + 300);
        bool paletteOk = paletteBench.Driver.Answers.Count == paletteWords.Length
                         && paletteBench.Driver.Faulted.All(faulted => !faulted);
        for (int i = 0; i < paletteWords.Length && i < paletteBench.Driver.Answers.Count; i++)
        {
            if (paletteBench.Driver.Answers[i] != (ushort)((0xA500 | i) & 0x0FFF))
            {
                paletteOk = false;
            }
        }

        Check(paletteOk,
            "all sixteen palette words answer the bus word for word and read back masked to 12 bits — #350 decision 5 ($A500|i -> $0500|i)",
            $"{paletteBench.Driver.Answers.Count} word read(s), " +
            $"{paletteBench.Driver.Faulted.Count(faulted => faulted)} fault(s) (first ${(paletteBench.Driver.Answers.Count > 0 ? paletteBench.Driver.Answers[0] : 0):X4}); " +
            "the high nibble is dropped at the latch (#350 ruling 5; Hatari video.c:5402-5426)");

        // a byte write to a palette word reaches the latch in both lanes: `move.b #$6B,$FF8240`
        // reads back $6B6B (design/video.md §4 S2); the odd byte is the same word's index.
        var paletteByte = new BusBench();
        paletteByte.Write(1_000, 0xFF8240, 0x6B, bytes: true);
        paletteByte.Read(1_400, 0xFF8241, bytes: true);
        paletteByte.Read(1_800, 0xFF8240);
        paletteByte.Write(2_200, 0xFF8241, 0x7C, bytes: true);
        paletteByte.Read(2_600, 0xFF8240);
        paletteByte.RunTo(3_200);

        var paletteByteAnswers = paletteByte.Driver.Answers;
        Check(paletteByteAnswers.Count == 3
              && (byte)(paletteByteAnswers[0] & 0xFF) == 0x6B
              && paletteByteAnswers[1] == 0x0B6B
              && paletteByteAnswers[2] == 0x0C7C
              && paletteByte.Driver.Faulted.All(faulted => !faulted),
            "a palette byte write duplicates both lanes then masks to 12 bits ($6B at $FF8240 -> $0B6B), and the odd byte $FF8241 is the same word's index ($7C -> $0C7C)",
            $"{paletteByteAnswers.Count} answer(s): " +
            string.Join(" ", paletteByteAnswers.Select(answer => $"${answer:X4}")) + " (#350 decision 5)");

        // Shifter pairs: a word cycle lands high byte at the even register, low byte at the odd one
        var shifterBench = new BusBench();
        shifterBench.Write(1_000, modePair[0], 0x0102);
        shifterBench.Read(1_400, modePair[0], bytes: true);
        shifterBench.Read(1_800, modePair[1], bytes: true);
        shifterBench.Read(2_200, modePair[0]);
        shifterBench.Write(2_600, scrollPair[0], 0x0507);
        shifterBench.Read(3_000, scrollPair[0], bytes: true);
        shifterBench.Read(3_400, scrollPair[1], bytes: true);
        shifterBench.Read(3_800, scrollPair[0]);
        shifterBench.RunTo(4_400);

        var shifterAnswers = shifterBench.Driver.Answers;
        Check(shifterAnswers.Count == 6
              && (byte)(shifterAnswers[0] & 0xFF) == 0x01
              && (byte)(shifterAnswers[1] & 0xFF) == 0x02
              && shifterAnswers[2] == 0x0102
              && (byte)(shifterAnswers[3] & 0xFF) == 0x05
              && (byte)(shifterAnswers[4] & 0xFF) == 0x07
              && shifterAnswers[5] == 0x0507
              && shifterBench.Machine.Video.PixelOffset == 0x07   // #389: shared HSCROLL, low byte written last
              && shifterBench.Machine.Video.Prefetch,
            "both SIZE_BYTE Shifter pairs take a word cycle as two byte lanes — mode $0102 and scroll $0507 land in their own registers (shared HSCROLL = $07, #389)",
            $"{shifterAnswers.Count} answer(s): " +
            string.Join(" ", shifterAnswers.Select(answer => $"${answer:X4}")) +
            $"; Video.PixelOffset {shifterBench.Machine.Video.PixelOffset}, Prefetch {shifterBench.Machine.Video.Prefetch}");

        // the Shifter mask law and the STE void-zero locations (#387): $FF8260 reads back masked
        // $03 from a $FF write (#350 decision 4), and $FF8262/63 read $00 and ignore stores.
        // The void span is still derived from Hatari STE's void row (ioMemTabSTE.c:121, span 2).
        uint[] voidSpan = all.Where(row => row.Source == "hatari-ste" && row.Address == 0xFF8262
                                           && row.Width == "void")
            .SelectMany(row => ExpandOracleRow(row.Source, row.Address, row.Width, row.Span))
            .ToArray();

        var divergenceBench = new BusBench();
        long divAt = 1_000;
        divergenceBench.Write(divAt, 0xFF8260, 0xFF, bytes: true);
        divAt += 300;
        divergenceBench.Read(divAt, 0xFF8260, bytes: true);
        divAt += 300;
        for (int i = 0; i < voidSpan.Length; i++)
        {
            divergenceBench.Write(divAt, voidSpan[i], (ushort)(0x77 + i), bytes: true);
            divAt += 300;
            divergenceBench.Read(divAt, voidSpan[i], bytes: true);
            divAt += 300;
        }

        divergenceBench.RunTo(divAt + 300);
        bool divergenceOk = voidSpan.Length == 2
                            && divergenceBench.Driver.Answers.Count == 3
                            && (byte)(divergenceBench.Driver.Answers[0] & 0xFF) == 0x03
                            && (byte)(divergenceBench.Driver.Answers[1] & 0xFF) == 0x00
                            && (byte)(divergenceBench.Driver.Answers[2] & 0xFF) == 0x00;

        Check(divergenceOk,
            "the Shifter's post-#350 mask law and the STE void-zero locations: $FF8260 reads back masked $03 from a $FF write (#350 decision 4), and $FF8262/63 read $00 and ignore stores (#387)",
            $"{divergenceBench.Driver.Answers.Count} answer(s): " +
            string.Join(" ", divergenceBench.Driver.Answers.Select(answer => $"${answer & 0xFF:X2}")) +
            "; registry rows for $FF8262/63 are ignored-write (void-zero), D3 retired");
        Console.WriteLine();
    }

    // ---- 10e. Absent devices and edges ---------------------------------------------------------

    static void TheAbsentDeviceRows()
    {
        Console.WriteLine("13e. Absent devices and edges — $FF9000 void, MFP mirror, absent RTC, SCC");

        List<OracleRow> all = LoadOracleRows();

        // $FF9000 (Hatari STE's SIZE_WORD void): our decode faults read and write
        OracleRow? void9000 = all.FirstOrDefault(row => row.Source == "hatari-ste"
                                                         && row.Address == 0xFF9000 && row.Width == "SIZE_WORD");
        var voidBench = new BusBench();
        voidBench.Read(1_000, 0xFF9000);
        voidBench.Read(1_400, 0xFF9000, bytes: true);
        voidBench.Write(1_800, 0xFF9000, 0x0000);
        voidBench.RunTo(2_400);

        Check(void9000 is not null && voidBench.Driver.Faulted.Count(faulted => faulted) == 3,
            "$FF9000 (the oracle's SIZE_WORD void) is a bus fault on a word read, a byte read and a store — our decode's absent-address law (D8)",
            $"{voidBench.Driver.Faulted.Count(faulted => faulted)} of 3 access(es) faulted; " +
            "oracle ioMemTabSTE.c:199,203 uses IoMem_VoidRead; registry D8 -> system-control-unit.md §18");

        // the MFP mirror at $FFFA31-3F answers the same byte as its $FFFA01-0F twin
        uint[] mirror = all.Where(row => row.Source == "hatari-ste"
                                         && row.Address >= 0xFFFA31 && row.Address <= 0xFFFA3F
                                         && row.Width == "SIZE_BYTE")
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        var mirrorBench = new BusBench();
        long at = 1_000;
        foreach (uint address in mirror)
        {
            uint twin = 0xFFFA00 + (address - 0xFFFA30);
            mirrorBench.Read(at, twin, bytes: true);
            at += 300;
            mirrorBench.Read(at, address, bytes: true);
            at += 300;
        }

        mirrorBench.RunTo(at + 300);
        bool mirrorOk = mirror.Length == 8 && mirrorBench.Driver.Answers.Count == mirror.Length * 2
                        && mirrorBench.Driver.Faulted.All(faulted => !faulted);
        for (int i = 0; i < mirror.Length; i++)
        {
            ushort twin = mirrorBench.Driver.Answers[i * 2];
            ushort reflected = mirrorBench.Driver.Answers[(i * 2) + 1];
            if ((byte)(twin & 0xFF) != (byte)(reflected & 0xFF))
            {
                mirrorOk = false;
            }
        }

        Check(mirrorOk,
            "the MFP mirror at $FFFA31-3F answers the same byte as its $FFFA01-0F register through the bus (D8's model choice; Hatari voids the odd bytes)",
            $"{mirror.Length} mirror pairs: ${string.Join(",$", mirror.Select(address => address.ToString("X6")))}; " +
            $"{mirrorBench.Driver.Answers.Count} read(s), {mirrorBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // the absent RTC span $FFFC21-3F: every oracle address in it faults a read and a store
        uint[] rtc = all.Where(row => row.Source == "hatari-ste"
                                      && row.Address >= 0xFFFC21 && row.Address <= 0xFFFC3F)
            .SelectMany(row => ExpandOracleRow(row.Source, row.Address, row.Width, row.Span))
            .Distinct().OrderBy(address => address).ToArray();

        var rtcBench = new BusBench();
        at = 1_000;
        foreach (uint address in rtc)
        {
            rtcBench.Read(at, address, bytes: true);
            at += 200;
            rtcBench.Write(at, address, 0x00, bytes: true);
            at += 200;
        }

        rtcBench.RunTo(at + 300);
        Check(rtc.Length == 31 && rtcBench.Driver.Faulted.Count(faulted => faulted) == rtc.Length * 2,
            "the absent RTC span $FFFC21-3F ($FFFC21..3F = 31 bytes) faults every byte read and store through the bus (D8: Hatari voids it)",
            $"{rtc.Length} byte(s), {rtcBench.Driver.Faulted.Count} access(es), " +
            $"{rtcBench.Driver.Faulted.Count(faulted => faulted)} fault(s)");

        // the SCC addresses Steem lists (MegaSTE/TT only): absent on this 1040STE, catch-all idle $FF
        uint[] scc = all.Where(row => row.Source == "steem"
                                      && row.WriteHandler.Contains("(SCC)", StringComparison.Ordinal))
            .Select(row => row.Address).OrderBy(address => address).ToArray();
        var sccBench = new BusBench();
        at = 1_000;
        foreach (uint address in scc)
        {
            sccBench.Write(at, address, 0x5A, bytes: true);
            at += 300;
            sccBench.Read(at, address, bytes: true);
            at += 300;
        }

        sccBench.RunTo(at + 300);
        bool sccOk = scc.Length == 4 && sccBench.Driver.Answers.Count == scc.Length
                     && sccBench.Driver.Faulted.All(faulted => !faulted);
        foreach (ushort answer in sccBench.Driver.Answers)
        {
            if ((byte)(answer & 0xFF) != 0xFF)   // the idle image, spelled
            {
                sccOk = false;
            }
        }

        Check(sccOk,
            "the SCC addresses $FF8C81/83/85/87 (Steem's MegaSTE/TT rows) answer the catch-all idle $FF on this 1040STE and ignore a store",
            $"{scc.Length} address(es): ${string.Join(",$", scc.Select(address => address.ToString("X6")))}; " +
            $"{sccBench.Driver.Answers.Count} answer(s): " +
            string.Join(" ", sccBench.Driver.Answers.Select(answer => $"${answer & 0xFF:X2}")));
        Console.WriteLine();
    }

    // ---- 10f. Long cycles ----------------------------------------------------------------------

    static void TheLongCycleRows()
    {
        Console.WriteLine("13f. Long cycles — a long is two word cycles, high word first; no 32-bit bus size");

        List<OracleRow> all = LoadOracleRows();
        OracleRow[] longRows = all.Where(row => row.Source == "hatari-ste" && row.Width == "SIZE_LONG")
            .ToArray();
        uint[] longAddresses = longRows.Select(row => row.Address).OrderBy(address => address).ToArray();

        Check(longAddresses.SequenceEqual(new uint[] { 0xFF8A24, 0xFF8A32 })
              && longRows.All(row => row.Span == "SIZE_LONG"),
            "the oracle table names exactly two SIZE_LONG registers — blitter source $FF8A24 and destination $FF8A32 — each a four-byte span",
            $"{longRows.Length} long row(s): ${string.Join(",$", longAddresses.Select(address => address.ToString("X6")))} " +
            "(ioMemTabSTE.c:186,192; Steem device_map.h:245,251)");

        // the 68000's long cycle is two word cycles (M68000.ReadLongAsync/WriteLongAsync, high word
        // first; design §18.1). Two word steps at A and A+2 therefore address the two halves of the
        // long register independently — a write to the high half leaves the low half standing.
        var bench = new BusBench();
        long at = 1_000;
        var expected = new List<(uint Address, ushort Value)>();
        foreach (uint address in longAddresses)
        {
            bench.Write(at, address, 0x0012);
            at += 300;
            bench.Read(at, address + 2);       // the low half must still be its old value
            expected.Add((address + 2, 0x0000));
            at += 300;
            bench.Read(at, address);
            expected.Add((address, 0x0012));
            at += 300;
            bench.Write(at, address + 2, 0x3456);
            at += 300;
            bench.Read(at, address);
            expected.Add((address, 0x0012));
            at += 300;
            bench.Read(at, address + 2);
            expected.Add((address + 2, 0x3456));
            at += 300;
        }

        bench.RunTo(at + 300);
        bool longOk = bench.Driver.Answers.Count == expected.Count
                      && bench.Driver.Faulted.All(faulted => !faulted);
        for (int i = 0; i < expected.Count && i < bench.Driver.Answers.Count; i++)
        {
            if (bench.Driver.Answers[i] != expected[i].Value)
            {
                longOk = false;
            }
        }

        Check(longOk,
            "each SIZE_LONG register is two independent word accesses at A (high) and A+2 (low): a word write at A leaves A+2 standing, and both halves read back",
            $"{longAddresses.Length} long(s) x 4 word read(s): " +
            string.Join(" ", bench.Driver.Answers.Select(answer => $"${answer:X4}")) +
            $"; {bench.Driver.Faulted.Count(faulted => faulted)} fault(s)");
        Console.WriteLine();
    }
}
#endif
