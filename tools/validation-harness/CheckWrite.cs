using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-write</c> — #124's witness: the WD1772's write path, through the real drive and media.
///
/// <para>
/// <b>The read path's shape, inverted.</b> The track is <see cref="DiskLayout.StandardTrack"/> (the
/// media's literal); the drive is <see cref="DiskDrive"/> (#122); the controller is #121's
/// <see cref="Floppy"/>. A Write Sector is driven the way software drives it — a register write per
/// byte time, on the byte clock, then the command's end — and the verdict is the ticket's own list:
/// the sector lands, reads back through the controller with its ID untouched, the gate's 18 ms and
/// the side change's 100 µs refuse before the media changes, the erase coil's two instants sit on the
/// 32 MHz grid, the raw path normalises a longer stream at the index, the tab refuses both commands
/// with status bit 6, <c>NoDisk</c> never completes, and the deleted mark is a real <c>$F8</c>.
/// </para>
///
/// <para>
/// <b>Hatari, as an oracle and not an authority.</b> Two of its rules are read from
/// <c>hatari/src/fdc.c</c> and followed here: a protected disk is refused <i>at the command's start</i>
/// (<c>FDC_UpdateWriteSectorsCmd</c>: <c>FDC_Update_STR(0, FDC_STR_BIT_WPRT)</c> then
/// <c>FDC_CmdCompleteCommon(true)</c>) and a sector transfer is the 512 data bytes
/// (<c>FDC_DMA.BytesToTransfer = 128 &lt;&lt; LEN</c>), the part supplying the A1 run, the mark and
/// the two CRC bytes itself. What Hatari cannot witness is anything below its in-memory image: it has
/// no write gate, no erase coil and no splice, so those rows are the design's and the TEAC's, not a
/// comparison. Its track is 6 268 bytes where the ST's 32 µs clock closes 6 250 — #128's defect,
/// named by the long-track row here and not fixed by this ticket.
/// </para>
/// </summary>
internal static class WriteChecks
{
    const int TrackBytes = DiskLayout.TrackBytes;
    const int DataBytes = DiskLayout.DataBytes;
    const int Sectors = 9;
    const byte Gap = 0x4E;
    const byte Zero = 0x00;
    const byte Sync = 0xA1;
    const byte Idam = 0xFE;
    const byte Dam = 0xFB;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-write — #124: Write Sector, Write Track, the gate, the splice and the refusals");
        Console.WriteLine();

        WriteSector();
        TheWriteWindow();
        TheGateAndErase();
        WriteTrack();
        MissingByteIsZero();
        Refusals();
        DeletedMark();
        Precompensation();
        Determinism();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "write PASS" : $"write FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. Write Sector through the controller: 512 bytes, the CRC, the ID untouched, the read-back.
    // =========================================================================================
    static void WriteSector()
    {
        Console.WriteLine("Write Sector — the ticket's first falsifier: it lands, it reads back, the ID is old");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Command(3, 0xA8, at);            // Write Sector, h = 1, e = 0, p = 0, a0 = 0

        long dataStart = bench.DataStart(3, at);
        long gateStart = dataStart - 16 * Floppy.ByteTicks;   // the instant the gate opens
        int windowOffset = WindowStartOffset(3);              // ...and the byte it opens on
        long completion = bench.Completion(dataStart);

        Check((bench.Fdc.Status(dataStart - Floppy.ByteTicks) & FdcStatus.DataRequest) == 0,
            "before the first data byte no DRQ is raised", $"one byte time early at {dataStart - Floppy.ByteTicks:N0} ticks");
        Check(bench.Fdc.DataRequest(dataStart + 64),
            "the first data byte raises DRQ on the byte clock", "DRQ at byte 0");
        Check((bench.Fdc.Status(dataStart + 64) & FdcStatus.Busy) != 0, "BUSY while the command runs");

        const byte fill = 0xA5;
        bench.Feed(dataStart, _ => fill);
        bench.Run(completion + 1);

        byte status = (byte)bench.Fdc.Status(completion + 1);
        Check(bench.Fdc.LostBytes == 0, "512 bytes supplied on the byte clock lose nothing",
            $"LostBytes = {bench.Fdc.LostBytes}");
        Check(!bench.Fdc.Running && bench.Fdc.Interrupts == 1 && bench.Fdc.InterruptRequest,
            "the command ends: BUSY clear, one INTRQ edge asserted", $"Interrupts = {bench.Fdc.Interrupts}");
        Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound | FdcStatus.WriteProtected | FdcStatus.LostData)) == 0,
            "the status has no result bit — CRC good, the record found, the disk writable", $"status = ${status:X2}");
        Check(bench.Fdc.WriteSectors == 1 && bench.Fdc.RefusedWrites == 0,
            "one Write Sector, none refused", $"WriteSectors = {bench.Fdc.WriteSectors}");

        var map = bench.Media!.GetTrack(0, 0)!;
        Check(bench.Media.Version == 1 && map.Version == 1 && bench.Drive.MediaVersion == 1,
            "the media's version bumps once per write", $"Version = {bench.Media.Version}");

        // The 531 bytes the part lays down: the preamble, the A1 run, the mark, the data, its CRC and
        // the first gap-3 byte. The expected stream is built here from the datasheet's layout.
        var expected = new byte[531];
        expected.AsSpan(0, 12).Fill(0x00);
        expected[12] = 0xA1;
        expected[13] = 0xA1;
        expected[14] = 0xA1;
        expected[15] = 0xFB;
        expected.AsSpan(16, DataBytes).Fill(fill);
        ushort crc = DiskLayout.Crc16(expected.AsSpan(12, 4 + DataBytes));
        expected[16 + DataBytes] = (byte)(crc >> 8);
        expected[17 + DataBytes] = (byte)crc;
        expected[18 + DataBytes] = 0x4E;

        int firstWrong = -1;
        for (int index = 0; index < expected.Length; index++)
        {
            if (map.Bytes[windowOffset + index] != expected[index])
            {
                firstWrong = index;
                break;
            }
        }

        Check(firstWrong < 0,
            "the window carries 12 × $00, A1A1A1, FB, the 512 bytes, the part's CRC and one $4E",
            firstWrong < 0
                ? $"[{windowOffset}, {windowOffset + 531}) — CRC ${crc:X4}"
                : $"byte {firstWrong} of the window is ${map.Bytes[windowOffset + firstWrong]:X2}, expected ${expected[firstWrong]:X2}");
        Check(DiskLayout.Crc16(map.Bytes.AsSpan(windowOffset + 12, 4 + DataBytes)) ==
              (ushort)((map.Bytes[windowOffset + 16 + DataBytes] << 8) | map.Bytes[windowOffset + 17 + DataBytes]),
            "the media's CRC-16/CCITT and the chip's private one agree on the same bytes",
            $"${crc:X4}");

        // The ID field and its CRC are not the write's: gap 2 through gap 3 is the whole window.
        var literal = DiskLayout.StandardTrack(0, 0);
        int idam = DiskLayout.SectorOffset(3) + 15;
        Check(map.Bytes.AsSpan(idam, 7).SequenceEqual(literal.AsSpan(idam, 7)),
            "the ID field is untouched — a Write Sector does not rewrite the header", "7 bytes of sector 3");

        var splices = map.Blocks.Where(block => block.Kind == BlockKind.Splice).ToList();
        Check(splices.Count == 2
            && splices.Exists(block => block.Start == windowOffset)
            && splices.Exists(block => block.Start == windowOffset + 530),
            "the splice sits at the window's two boundaries",
            $"BlockKind.Splice at {windowOffset} and {windowOffset + 530}");

        // Read it back through the controller: the bytes, the CRC, and no error.
        var read = bench.ReadSector(3, completion + 1_000, out byte readStatus);
        int wrongByte = -1;
        for (int index = 0; index < DataBytes; index++)
        {
            if (read[index] != fill)
            {
                wrongByte = index;
                break;
            }
        }

        Check(wrongByte < 0, "the 512 bytes read back are the ones written",
            wrongByte < 0 ? "512 bytes of $A5" : $"byte {wrongByte}: got ${read[wrongByte]:X2}");
        Check((readStatus & FdcStatus.CrcError) == 0,
            "and the CRC the part computed is the CRC the part reads", $"status = ${readStatus:X2}");

        Check(bench.Fdc.ReadValidFrom == gateStart + 531 * Floppy.ByteTicks + Floppy.ReadAfterWriteTicks,
            "read data is valid 690 µs after WG falls — the drive's own recovery",
            $"{Floppy.ReadAfterWriteTicks} ticks = 690 µs after tick {gateStart + 531 * Floppy.ByteTicks:N0}");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. The window: 531 bytes and 543 744 ticks, the arithmetic the gate rides on.
    // =========================================================================================
    static void TheWriteWindow()
    {
        Console.WriteLine("the window — 531 bytes, 543 744 ticks, and the marks the media and the chip share");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        long windowStart = bench.Drive.NextInstantOf(WindowStartOffset(3), at);
        var window = bench.Drive.WindowOf(3, windowStart);

        Check(window is { } value && value.Length == 531 && value.End - value.Start == 531,
            "sector 3's window is 531 bytes wide", window is { } w ? $"[{w.Start}, {w.End})" : "no window");
        Check(window is { } v && v.EndTick - v.StartTick == 543_744,
            "and 543 744 ticks on the 32 MHz grid", "543 744 ticks = 16.992 ms at 32 MHz");
        Check(window is { } u && u.StartTick == windowStart && u.Sector == 3 && !u.Deleted,
            "the gate opens on the window's first byte, and the sector carries a data mark (FB)");

        Check(TrackLayoutSync.Gap == DiskLayout.Gap && TrackLayoutSync.Zero == DiskLayout.Zero
              && TrackLayoutSync.Sync == DiskLayout.Sync,
            "the chip's marks and the media's are the same bytes — asserted, not merged",
            $"${TrackLayoutSync.Gap:X2} gap, ${TrackLayoutSync.Zero:X2} preamble, ${TrackLayoutSync.Sync:X2} sync");
        Check(Floppy.WriteWindowBytes == 531 && Floppy.DataBytes + 19 == Floppy.WriteWindowBytes,
            "12 + 3 + 1 + 512 + 2 + 1 is the part's own window constant",
            $"{Floppy.WriteWindowBytes} bytes");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. The gate and the erase: 18 ms after a step, 100 µs after a side change, 500 µs / 1 ms.
    // =========================================================================================
    static void TheGateAndErase()
    {
        Console.WriteLine("the gate — 18 ms after the last step and 100 µs after a side change, on the grid");

        // (1) Straight after a step: the drive refuses, and not one byte changes.
        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.CommandRegister, 0x58, at);          // Step In, 6 ms, h = 1, u = 1
        long stepTick = at + 192_000;
        bench.Run(stepTick + 1);

        var before = bench.Media!.GetTrack(0, 0)!.Bytes.ToArray();
        long interruptsBefore = bench.Fdc.Interrupts;
        long gate = bench.Drive.NextInstantOf(WindowStartOffset(3), stepTick + 17_999);
        Check(gate - stepTick >= 17_999 && gate - stepTick < DiskDrive.WriteGateAfterStepTicks,
            "the write's gate would open inside the 18 ms the drive demands after a step",
            $"{gate - stepTick:N0} ticks = {(gate - stepTick) / 32_000_000.0 * 1000:F3} ms after the step, the deadline is {DiskDrive.WriteGateAfterStepTicks:N0}");

        // The command is issued before sector 3's ID reaches the head (its byte sits 29 bytes ahead
        // of the window), so the controller finds that ID in this revolution and its gate really
        // opens at `gate`. A command issued after the ID has passed waits for the next revolution's
        // ID (#501), so its gate would open a revolution later — past the deadline.
        long command = gate - (WindowStartOffset(3) - IdamOffset(3)) * Floppy.ByteTicks;
        bench.Command(3, 0xA8, command, track: 1);
        bench.Feed(bench.DataStart(3, command), _ => 0x11);
        bench.Run(bench.Completion(bench.DataStart(3, command)) + 1);

        byte refused = (byte)bench.Fdc.Status(bench.Completion(bench.DataStart(3, command)) + 1);
        Check((refused & FdcStatus.WriteProtected) != 0 && !bench.Fdc.Running,
            "a write that would open the gate inside 18 ms is refused with status bit 6", $"status = ${refused:X2}");
        Check(bench.Fdc.Interrupts == interruptsBefore + 1, "the refusal still completes the command with an INTRQ",
            $"Interrupts {interruptsBefore} → {bench.Fdc.Interrupts}");
        Check(bench.Fdc.RefusedWrites == 1 && bench.Drive.RefusedWrites == 1,
            "the refusal is counted on both sides", $"chip {bench.Fdc.RefusedWrites}, drive {bench.Drive.RefusedWrites}");
        Check(bench.Media.Version == 0 && bench.Media.GetTrack(0, 0)!.Bytes.SequenceEqual(before),
            "and not one byte of the media changed", "6 250 bytes of track 0 compared");

        // (2) At 18 ms the same write lands.
        long gate2 = bench.Drive.NextInstantOf(WindowStartOffset(3), stepTick + 576_000);
        Check(gate2 - stepTick >= DiskDrive.WriteGateAfterStepTicks,
            "a write whose gate opens past that deadline is inside the drive's rule",
            $"{gate2 - stepTick:N0} ticks = {gate2 / 32_000_000.0 * 1000 - stepTick / 32_000_000.0 * 1000:F3} ms after the step");
        long command2 = gate2 - (WindowStartOffset(3) - IdamOffset(3)) * Floppy.ByteTicks;
        bench.Command(3, 0xA8, command2, track: 1);
        long dataStart2 = bench.DataStart(3, command2);
        bench.Feed(dataStart2, _ => 0x22);
        long completion2 = bench.Completion(dataStart2);
        bench.Run(completion2 + 1);
        byte landed = (byte)bench.Fdc.Status(completion2 + 1);
        Check((landed & FdcStatus.WriteProtected) == 0 && bench.Media.Version == 1,
            "past the deadline the same write lands and the version bumps", $"status = ${landed:X2}, Version = {bench.Media.Version}");

        // (3) The erase coil: on 500 µs after the write starts, off 1 ms after it ends (§5.1 step 4).
        long eraseOn = gate2 + DiskDrive.EraseOnTicks;
        long eraseOff = gate2 + 531 * Floppy.ByteTicks + DiskDrive.EraseOffTicks;
        Check(!bench.Drive.Snapshot(eraseOn - 1).EraseGate && bench.Drive.Snapshot(eraseOn).EraseGate,
            "the erase gate opens 500 µs after the write starts",
            $"{DiskDrive.EraseOnTicks} ticks = 500 µs at tick {eraseOn:N0}");
        Check(bench.Drive.Snapshot(eraseOff - 1).EraseGate && !bench.Drive.Snapshot(eraseOff).EraseGate,
            "and closes 1 ms after it ends", $"{DiskDrive.EraseOffTicks} ticks = 1 ms at tick {eraseOff:N0}");
        Check(bench.Drive.Activity(gate2 + 531 * Floppy.ByteTicks - 16_000) == DriveActivity.Write,
            "the drive reports a write while the erase band is live", "Activity = Write");

        // (4) The side change: write after 100 µs, refuse before it (TEAC §8.3.7).
        var early = new Bench(DiskMedia.Formatted());
        long earlyAt = early.SpinUp();
        early.Select(earlyAt);
        long sideGate = early.Drive.NextInstantOf(WindowStartOffset(3), earlyAt);
        early.Fdc.SelectSide(sideGate - 100, true);
        long earlyCommand = sideGate - (WindowStartOffset(3) - IdamOffset(3)) * Floppy.ByteTicks;
        early.Command(3, 0xA8, earlyCommand);
        early.Feed(early.DataStart(3, earlyCommand), _ => 0x33);
        long earlyEnd = early.Completion(early.DataStart(3, earlyCommand));
        early.Run(earlyEnd + 1);
        Check((early.Fdc.Status(earlyEnd + 1) & FdcStatus.WriteProtected) != 0 && early.Media!.Version == 0,
            "a write 100 ticks (3 µs) after a side change is refused",
            $"100 ticks is {100 / 32.0:F1} µs, inside the {DiskDrive.SideChangeTicks}-tick rule");

        var late = new Bench(DiskMedia.Formatted());
        long lateAt = late.SpinUp();
        late.Select(lateAt);
        long sideGate2 = late.Drive.NextInstantOf(WindowStartOffset(3), lateAt);
        late.Fdc.SelectSide(sideGate2 - DiskDrive.SideChangeTicks, true);
        long lateCommand = sideGate2 - (WindowStartOffset(3) - IdamOffset(3)) * Floppy.ByteTicks;
        late.Command(3, 0xA8, lateCommand);
        late.Feed(late.DataStart(3, lateCommand), _ => 0x44);
        long lateEnd = late.Completion(late.DataStart(3, lateCommand));
        late.Run(lateEnd + 1);
        Check((late.Fdc.Status(lateEnd + 1) & FdcStatus.WriteProtected) == 0 && late.Media!.Version == 1,
            "and the same write lands exactly 100 µs after the side change",
            $"{DiskDrive.SideChangeTicks} ticks = 100 µs");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. Write Track: index to index, 6 250 bytes, the splice at 0, the stream the software supplies.
    // =========================================================================================
    static void WriteTrack()
    {
        Console.WriteLine("Write Track — the whole circle from index to index, normalised to 6 250 bytes");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.CommandRegister, 0xF8, at);          // Write Track, h = 1

        long transferStart = bench.Drive.NextInstantOf(0, at);
        long completion = transferStart + 6_250L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;

        // A format is a Write Track whose bytes happen to be the standard layout: sector 5's payload
        // is changed here so the write is visible, and its CRC is recomputed.
        var stream = FormatStream(0x77);

        bool drq = bench.Fdc.DataRequest(transferStart + 64);
        Check(drq, "the raw write raises DRQ at the leading edge of the index", "DRQ at track offset 0");
        Check(bench.Sink.Requests.Any(edge => edge.Asserted && edge.Instant == transferStart)
              && bench.Sink.Requests.Any(edge => !edge.Asserted && edge.Instant == transferStart + 6_400_000),
            "and raises and releases the FDC's Request (DRQ) signal across the revolution",
            string.Join(", ", bench.Sink.Requests.Select(edge => $"{(edge.Asserted ? "+" : "-")}@{edge.Instant:N0}")));

        for (int offset = 0; offset < 6_250; offset++)
        {
            long instant = transferStart + offset * Floppy.ByteTicks + 64;
            bench.Run(instant);
            bench.Write(Floppy.DataRegister, stream[offset], instant);
        }

        bench.Run(completion + 1);
        byte status = (byte)bench.Fdc.Status(completion + 1);
        Check(!bench.Fdc.Running && bench.Fdc.Interrupts == 1,
            "the write ends at the next index pulse plus the 24 µs completion",
            $"{completion:N0} ticks = {transferStart:N0} + 6 400 000 + 768");
        Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound | FdcStatus.LostData | FdcStatus.WriteProtected)) == 0,
            "the status has no result bit", $"status = ${status:X2}");
        Check(bench.Fdc.WrittenTracks == 1 && bench.Fdc.LostBytes == 0,
            "one Write Track, 6 250 bytes supplied on the clock", $"LostBytes = {bench.Fdc.LostBytes}");

        var map = bench.Media!.GetTrack(0, 0)!;
        Check(map.Length == TrackBytes, "the track is 6 250 bytes — one revolution at 32 µs",
            $"Length = {map.Length} bytes");
        var expected = DecodedFormat(0x77);
        int firstWrong = -1;
        for (int offset = 0; offset < TrackBytes; offset++)
        {
            if (map.Bytes[offset] != expected[offset])
            {
                firstWrong = offset;
                break;
            }
        }

        Check(firstWrong < 0, "every translated byte of the format stream lands, in order",
            firstWrong < 0 ? "6 250 bytes; F5 -> A1, F7 -> CRC pair" : $"byte {firstWrong}");
        Check(map.Blocks.Any(block => block.Kind == BlockKind.Splice && block.Start == 0),
            "the splice sits at the index — a raw write rewrites the whole circle", "Splice at track offset 0");
        Check(bench.Media.Version == 1, "and the version bumps once", $"Version = {bench.Media.Version}");

        var read = bench.ReadSector(5, completion + 1_000, out byte readStatus);
        Check(read.All(value => value == 0x77) && (readStatus & FdcStatus.CrcError) == 0,
            "the formatted track reads back through the controller, sector 5 as written",
            $"512 bytes of $77, status = ${readStatus:X2}");

        // The long stream: the ST's write clock carries 6 250 bytes a revolution, so a 6 283-byte
        // source has no way in — the controller truncates it at the index. (#128 is the drift this
        // clock has on a track that is *already* 6 283 bytes; named there, not fixed here.)
        Check(6_250 == Floppy.RevolutionTicks / Floppy.ByteTicks,
            "the controller writes 6 250 bytes a revolution, whatever the source's length",
            $"6 400 000 ticks ÷ 1 024 = {Floppy.RevolutionTicks / Floppy.ByteTicks} bytes; the {6_283 - TrackBytes} bytes of a 6 283-byte source have no vehicle");
        Check(!bench.Fdc.DataRequest(completion - Floppy.CompletionDelayTicks + 64),
            "and the 6 251st byte has no DRQ — the window closes at the index",
            "the raw path cannot create a long track (design §2.3, §5.2)");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. A missing byte is a zero on the disk and LOST in the status — the command is not terminated.
    // =========================================================================================
    static void MissingByteIsZero()
    {
        Console.WriteLine("a byte the software is late with — a zero on the disk, LOST in the status");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.CommandRegister, 0xF8, at);

        long transferStart = bench.Drive.NextInstantOf(0, at);
        long completion = transferStart + 6_250L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        var stream = LiteralStream(0x5A);
        int skipped = 0;
        for (int offset = 0; offset < 6_250; offset++)
        {
            long instant = transferStart + offset * Floppy.ByteTicks + 64;
            bench.Run(instant);
            if (offset % 1_000 == 0)
            {
                skipped++;                      // late past the byte: the part writes a zero
                continue;
            }

            bench.Write(Floppy.DataRegister, stream[offset], instant);
        }

        bench.Run(completion + 1);
        var map = bench.Media!.GetTrack(0, 0)!;
        bool zeros = true;
        for (int offset = 0; offset < 6_250; offset += 1_000)
        {
            zeros &= map.Bytes[offset] == 0x00;
        }

        byte status = (byte)bench.Fdc.Status(completion + 1);
        Check(!bench.Fdc.Running, "the command still completes — a late byte is not a termination",
            $"Interrupts = {bench.Fdc.Interrupts}");
        Check((status & FdcStatus.LostData) != 0, "LOST DATA is set", $"status = ${status:X2}");
        Check(bench.Fdc.LostBytes == skipped && zeros,
            "the skipped bytes are zeroes on the disk, counted", $"{skipped} skipped, {bench.Fdc.LostBytes} counted");

        // The same rule on the sector path: a byte written four byte times late loses the four it
        // passed, and they stay zero on the disk.
        var sector = new Bench(DiskMedia.Formatted());
        long sectorAt = sector.SpinUp();
        sector.Select(sectorAt);
        sector.Command(3, 0xA8, sectorAt);
        long sectorStart = sector.DataStart(3, sectorAt);
        sector.Run(sectorStart + 64);
        sector.Write(Floppy.DataRegister, 0x01, sectorStart + 64);
        long late = sectorStart + 5 * Floppy.ByteTicks + 64;
        sector.Run(late);
        Check((sector.Fdc.Status(late) & FdcStatus.LostData) != 0,
            "a data-register write four byte times late sets LOST on the sector path too",
            $"status = ${sector.Fdc.Status(late):X2}");
        sector.Write(Floppy.DataRegister, 0x02, late);
        Check(sector.Fdc.LostBytes == 4, "and the four bytes it passed are lost",
            $"LostBytes = {sector.Fdc.LostBytes}");
        sector.Run(sector.Completion(sectorStart) + 1);
        var lateMap = sector.Media!.GetTrack(0, 0)!;
        int dataField = WindowStartOffset(3) + 16;
        Check(lateMap.Bytes[dataField] == 0x01 && lateMap.Bytes[dataField + 1] == 0x00
              && lateMap.Bytes[dataField + 4] == 0x00 && lateMap.Bytes[dataField + 5] == 0x02,
            "byte 0 is the first write, bytes 1–4 are the zeroes a real part writes, byte 5 the late one",
            $"media ${lateMap.Bytes[dataField]:X2} ${lateMap.Bytes[dataField + 1]:X2} ${lateMap.Bytes[dataField + 4]:X2} ${lateMap.Bytes[dataField + 5]:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // F. The refusals: the tab, a capability the standard scope cannot create, and NoDisk.
    // =========================================================================================
    static void Refusals()
    {
        Console.WriteLine("the refusals — the write-protect tab, a capability, and a drive with no disk");

        // (1) The tab: both commands, status bit 6, not one byte changed, an INTRQ.
        var protectedBench = new Bench(DiskMedia.Formatted());
        long at = protectedBench.SpinUp();
        protectedBench.Select(at);
        var before = protectedBench.Media!.GetTrack(0, 0)!.Bytes.ToArray();
        protectedBench.Media.SetWriteProtected(true);

        long sectorAt = protectedBench.Drive.NextInstantOf(WindowStartOffset(3), at);
        protectedBench.Command(3, 0xA8, sectorAt);
        protectedBench.Run(sectorAt + 1_000);
        byte sectorStatus = (byte)protectedBench.Fdc.Status(sectorAt + 1_000);
        Check((sectorStatus & FdcStatus.WriteProtected) != 0 && !protectedBench.Fdc.Running,
            "a Write Sector on a protected disk is refused with status bit 6", $"status = ${sectorStatus:X2}");
        Check(protectedBench.Fdc.Interrupts == 1,
            "and completes with an INTRQ, at the command's start — the oracle's own rule",
            $"Interrupts = {protectedBench.Fdc.Interrupts}");

        long trackAt = sectorAt + 2 * Floppy.RevolutionTicks;
        long trackIndex = protectedBench.Drive.NextInstantOf(0, trackAt);
        protectedBench.Write(Floppy.CommandRegister, 0xF8, trackAt);
        protectedBench.Run(trackAt + 1_000);
        Check(protectedBench.Fdc.Running,
            "a Write Track is still BUSY before the index — its tab check lives in the gate's own state",
            $"the index it would open on is at {trackIndex:N0} ticks");
        protectedBench.Run(trackIndex + 1);
        byte trackStatus = (byte)protectedBench.Fdc.Status(trackIndex + 1);
        Check((trackStatus & FdcStatus.WriteProtected) != 0 && !protectedBench.Fdc.Running,
            "and at that index it completes with status bit 6 — the oracle's own state sequence",
            $"status = ${trackStatus:X2}");
        Check(protectedBench.Media.Version == 0
              && protectedBench.Media.GetTrack(0, 0)!.Bytes.SequenceEqual(before),
            "neither refusal changed a byte or a version", "6 250 bytes of track 0 compared");

        // (2) A capability: an ID declaring 1 024 bytes is a long sector, which the standard path
        //     cannot create — refused before the media changes (§5.1 step 1, §2.3).
        var longBench = new Bench(LongSectorMedia());
        long longAt = longBench.SpinUp();
        longBench.Select(longAt);
        var longBefore = longBench.Media!.GetTrack(0, 0)!.Bytes.ToArray();
        longBench.Command(3, 0xA8, longAt);
        long longGate = longBench.Drive.NextInstantOf(WindowStartOffset(3), longAt);
        longBench.Run(longGate + 1_000);
        byte longStatus = (byte)longBench.Fdc.Status(longGate + 1_000);
        Check((longStatus & FdcStatus.WriteProtected) != 0 && !longBench.Fdc.Running,
            "a 1 024-byte data field is a long sector the standard write cannot make — refused",
            $"status = ${longStatus:X2}, RefusedWrites = {longBench.Fdc.RefusedWrites}");
        Check(!longBench.Drive.CanWrite(WriteScope.Standard, MediaFeature.LongSector)
              && longBench.Drive.CanWrite(WriteScope.Raw, MediaFeature.LongSector),
            "the capability record, not the drive: standard no, raw yes",
            "MediaFeature.LongSector");
        Check(longBench.Media.Version == 0
              && longBench.Media.GetTrack(0, 0)!.Bytes.SequenceEqual(longBefore),
            "and not one byte of the media changed", "the refusal precedes the transfer");

        // (3) NoDisk: no index, so the write never begins and nothing completes (the ruling).
        var empty = new Bench();
        long emptyAt = empty.Now;
        empty.Fdc.SelectDrive(emptyAt, true);
        empty.Write(Floppy.TrackRegisterIndex, 0, emptyAt);
        empty.Write(Floppy.SectorRegisterIndex, 1, emptyAt);
        empty.Write(Floppy.CommandRegister, 0xA8, emptyAt);
        empty.Run(emptyAt + 20 * DiskLayout.RevolutionTicks);
        Check(empty.Fdc.Running && empty.Fdc.Interrupts == 0,
            "a Write Sector on an empty drive is still BUSY twenty revolutions later",
            "no index, no completion — TOS's own timeout ends the poll");
        Check((empty.Fdc.Status(empty.Engine.MachineTime) & FdcStatus.Busy) != 0, "BUSY is status bit 0");

        var emptyTrack = new Bench();
        long trackEmptyAt = emptyTrack.Now;
        emptyTrack.Fdc.SelectDrive(trackEmptyAt, true);
        emptyTrack.Write(Floppy.TrackRegisterIndex, 0, trackEmptyAt);
        emptyTrack.Write(Floppy.CommandRegister, 0xF8, trackEmptyAt);
        emptyTrack.Run(trackEmptyAt + 20 * DiskLayout.RevolutionTicks);
        Check(emptyTrack.Fdc.Running && emptyTrack.Fdc.Interrupts == 0,
            "and a Write Track on an empty drive never begins either");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. The deleted mark: a0 is a real $F8 in the window and BlockFlags.Deleted on the block.
    // =========================================================================================
    static void DeletedMark()
    {
        Console.WriteLine("the deleted data mark — a0 makes a real $F8, and the read reports it");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Command(3, 0xA9, at);             // Write Sector, h = 1, a0 = 1

        long dataStart = bench.DataStart(3, at);
        int windowOffset = WindowStartOffset(3);
        bench.Feed(dataStart, _ => 0x99);
        long completion = bench.Completion(dataStart);
        bench.Run(completion + 1);

        var map = bench.Media!.GetTrack(0, 0)!;
        Check(map.Bytes[windowOffset + 15] == 0xF8,
            "the mark inside the window is $F8", $"track offset {windowOffset + 15} = ${map.Bytes[windowOffset + 15]:X2}");
        var block = map.Blocks.FirstOrDefault(b => b.Kind == BlockKind.Data && b.Sector == 3);
        Check((block.Flags & BlockFlags.Deleted) != 0,
            "and the data block carries BlockFlags.Deleted", $"Flags = {block.Flags}");

        var read = bench.ReadSector(3, completion + 1_000, out byte readStatus);
        Check((readStatus & FdcStatus.RecordType) != 0,
            "a read through the controller reports the record type (status bit 5)", $"status = ${readStatus:X2}");
        Check((readStatus & FdcStatus.CrcError) == 0 && read.All(value => value == 0x99),
            "the bytes and their CRC are the write's", "512 bytes of $99");

        Console.WriteLine();
    }

    // =========================================================================================
    // H. The precompensation bit: accepted, counted, and outside the byte model.
    // =========================================================================================
    static void Precompensation()
    {
        Console.WriteLine("the precompensation bit — accepted and counted; the byte stream cannot carry it");

        var plain = new Bench(DiskMedia.Formatted());
        long plainAt = plain.SpinUp();
        plain.Select(plainAt);
        plain.Command(3, 0xA8, plainAt);
        plain.Feed(plain.DataStart(3, plainAt), _ => 0x5C);
        plain.Run(plain.Completion(plain.DataStart(3, plainAt)) + 1);

        var precomp = new Bench(DiskMedia.Formatted());
        long precompAt = precomp.SpinUp();
        precomp.Select(precompAt);
        precomp.Command(3, 0xAA, precompAt);     // Write Sector, h = 1, p = 1
        precomp.Feed(precomp.DataStart(3, precompAt), _ => 0x5C);
        precomp.Run(precomp.Completion(precomp.DataStart(3, precompAt)) + 1);

        Check((precomp.Fdc.Status(precomp.Engine.MachineTime) & FdcStatus.WriteProtected) == 0,
            "p = 1 is accepted, not refused");
        Check(precomp.Fdc.PrecompensatedWrites == 1 && plain.Fdc.PrecompensatedWrites == 0,
            "and counted", $"PrecompensatedWrites = {precomp.Fdc.PrecompensatedWrites}");
        Check(precomp.Media!.GetTrack(0, 0)!.Bytes.SequenceEqual(plain.Media!.GetTrack(0, 0)!.Bytes),
            "the stream it writes is byte-identical to p = 0 — precompensation is outside the byte model",
            "6 250 bytes compared");

        // The multiple bit writes the one sector and says so, as the read path's $B0 does.
        var multiple = new Bench(DiskMedia.Formatted());
        long multipleAt = multiple.SpinUp();
        multiple.Select(multipleAt);
        multiple.Command(3, 0xB8, multipleAt);   // Write Sector multiple, h = 1
        multiple.Feed(multiple.DataStart(3, multipleAt), _ => 0x66);
        multiple.Run(multiple.Completion(multiple.DataStart(3, multipleAt)) + 1);
        Check(multiple.Fdc.MultipleSectorWrites == 1 && multiple.Media!.Version == 1,
            "m = 1 writes the one sector and stops — the DMA's count is #125's",
            $"MultipleSectorWrites = {multiple.Fdc.MultipleSectorWrites}");

        Console.WriteLine();
    }

    // =========================================================================================
    // I. Determinism: the whole sequence twice, on the 32 MHz grid.
    // =========================================================================================
    static void Determinism()
    {
        Console.WriteLine("determinism — the whole sequence twice, byte for byte");

        ulong first = Sequence();
        ulong second = Sequence();
        Check(first == second, "two runs of the write sequence produce the same digest", $"${first:X16}");
        Check(first != 0, "and the digest is not the empty one");
    }

    static ulong Sequence()
    {
        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Select(at);
        bench.Command(3, 0xA8, at);
        long dataStart = bench.DataStart(3, at);
        bench.Feed(dataStart, index => (byte)(index * 7));
        long completion = bench.Completion(dataStart);
        bench.Run(completion + 1);
        var read = bench.ReadSector(3, completion + 1_000, out byte status);

        ulong hash = 1469598103934665603UL;
        foreach (byte value in bench.Media!.GetTrack(0, 0)!.Bytes)
        {
            hash = (hash ^ value) * 1099511628211UL;
        }

        foreach (byte value in read)
        {
            hash = (hash ^ value) * 1099511628211UL;
        }

        foreach (long field in new long[] { completion, (long)bench.Media.Version, status,
                     bench.Fdc.Interrupts, bench.Fdc.LostBytes, bench.Fdc.WriteSectors })
        {
            hash = (hash ^ (ulong)field) * 1099511628211UL;
        }

        return hash;
    }

    // =========================================================================================
    // The fixtures and the bench.
    // =========================================================================================

    /// <summary>
    /// A standard track whose sector 5 carries <paramref name="fill"/> — the "format" a raw write
    /// lays down, with its data CRC recomputed.
    /// </summary>
    /// <summary>A WD1772 Write Track format stream: $F5 = A1 sync, $F6 = C2, $F7 = CRC pair; every
    /// sector's data is <paramref name="fill"/> (never one of the three format codes). 6 250 software
    /// bytes: the 18 bytes past the decoded track's end are truncated at the index.</summary>
    static byte[] FormatStream(byte fill)
    {
        var stream = new List<byte>(6_250);
        void Add(byte value, int count)
        {
            for (int index = 0; index < count; index++)
            {
                stream.Add(value);
            }
        }

        Add(Gap, 60);
        for (int sector = 1; sector <= Sectors; sector++)
        {
            Add(Zero, 12);
            Add(0xF5, 3);
            stream.Add(Idam);
            stream.Add(0);
            stream.Add(0);
            stream.Add((byte)sector);
            stream.Add(0x02);
            stream.Add(0xF7);
            Add(Gap, 22);
            Add(Zero, 12);
            Add(0xF5, 3);
            stream.Add(Dam);
            Add(fill, DataBytes);
            stream.Add(0xF7);
            Add(Gap, 40);
        }

        Add(Gap, 664);
        Add(Gap, 18);
        return stream.ToArray();
    }

    /// <summary>The track a formatter stream writes: standard layout with every payload <paramref name="fill"/>.</summary>
    static byte[] DecodedFormat(byte fill)
    {
        var bytes = new byte[TrackBytes];
        Array.Fill(bytes, Gap);
        for (int sector = 1; sector <= Sectors; sector++)
        {
            int at = 60 + (sector - 1) * 614;
            Array.Fill(bytes, Zero, at, 12);
            int idam = at + 15;
            bytes[idam - 3] = Sync; bytes[idam - 2] = Sync; bytes[idam - 1] = Sync;
            bytes[idam] = Idam;
            bytes[idam + 1] = 0; bytes[idam + 2] = 0;
            bytes[idam + 3] = (byte)sector; bytes[idam + 4] = 0x02;
            ushort crc = DiskLayout.Crc16(bytes.AsSpan(idam - 3, 8));
            bytes[idam + 5] = (byte)(crc >> 8); bytes[idam + 6] = (byte)crc;
            Array.Fill(bytes, Zero, at + 44, 12);
            int dam = at + 59;
            bytes[dam - 3] = Sync; bytes[dam - 2] = Sync; bytes[dam - 1] = Sync;
            bytes[dam] = Dam;
            Array.Fill(bytes, fill, dam + 1, DataBytes);
            crc = DiskLayout.Crc16(bytes.AsSpan(dam - 3, 4 + DataBytes));
            bytes[dam + 1 + DataBytes] = (byte)(crc >> 8);
            bytes[dam + 2 + DataBytes] = (byte)crc;
        }

        return bytes;
    }

    /// <summary>A literal stream with no $F5/$F6/$F7 bytes, so the track language is the identity.</summary>
    static byte[] LiteralStream(byte seed)
    {
        var stream = new byte[6_250];
        for (int index = 0; index < stream.Length; index++)
        {
            stream[index] = (byte)((index * 7 + seed) & 0x7F);
        }

        return stream;
    }

    /// <summary>A media whose sector 3 declares a 1 024-byte data field — a long sector, raw-only.</summary>
    static DiskMedia LongSectorMedia()
    {
        var media = new DiskMedia();
        var bytes = DiskLayout.StandardTrack(0, 0);
        int idam = DiskLayout.SectorOffset(3) + 15;
        bytes[idam + 4] = 0x03;                               // 128 << 3 = 1 024 bytes
        ushort crc = DiskLayout.Crc16(bytes.AsSpan(idam - 3, 8));
        bytes[idam + 5] = (byte)(crc >> 8);
        bytes[idam + 6] = (byte)crc;
        media.SetTrack(new TrackMap(0, 0, bytes.Length, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), media.Version));
        return media;
    }

    static int DataMarkOffset(int sector) => DiskLayout.SectorOffset(sector) + DiskLayout.DataMarkOffsetInSector;

    static int IdamOffset(int sector) => DiskLayout.SectorOffset(sector) + 15;

    static int WindowStartOffset(int sector) => DiskLayout.SectorOffset(sector) + DiskLayout.WindowOffsetInSector;

    sealed class Bench
    {
        long _cursor;

        public Bench(DiskMedia? media = null)
        {
            Media = media;
            Drive = new DiskDrive(DriveProfile.Standard, media);
            Fdc = new Floppy(Engine, TheST.Machine.Machine.DiskId, Drive, Sink);
            Engine.Add(Fdc);
            Fdc.Launch();
        }

        public Engine Engine { get; } = new();

        public Signals Sink { get; } = new();

        public sealed class Signals : IFdcSignals
        {
            public List<(bool Asserted, long Instant)> Requests { get; } = [];

            public void Request(bool asserted, long instant) => Requests.Add((asserted, instant));

            public void Interrupt(bool asserted, long instant)
            {
            }

            public int SectorCount => 0;

            public void ResetTransfer(long instant)
            {
            }
        }

        public DiskMedia? Media { get; }

        public DiskDrive Drive { get; }

        public Floppy Fdc { get; }

        /// <summary>The instant a register write is dated at: the machine's present, or later.</summary>
        public long Now => Math.Max(Engine.MachineTime, _cursor);

        public void Run(long until)
        {
            _cursor = Math.Max(_cursor, until);
            Engine.Run(until);
        }

        /// <summary>Motor on at tick 0 and run to the drive's READY, the way TOS brings a drive up.</summary>
        public long SpinUp()
        {
            Drive.Motor(0, true);
            Run(DiskDrive.ReadyTicks);
            return Now;
        }

        /// <summary>Select the drive, side 0 and double density — the board's levels, not the chip's.</summary>
        public void Select(long at)
        {
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
        }

        public ushort Read(int register, long at) => Access(register, 0, false, at);

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        /// <summary>The track and sector registers, then the command — the order software writes them.</summary>
        public void Command(int sector, ushort command, long at, int track = 0)
        {
            Write(Floppy.TrackRegisterIndex, (ushort)track, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);
            Write(Floppy.CommandRegister, command, at);
        }

        /// <summary>The instant of the sector's first data byte, from the drive's own index arithmetic.</summary>
        public long DataStart(int sector, long at) => Drive.NextInstantOf(DataMarkOffset(sector) + 1, at);

        /// <summary>The command's end: the 512 bytes, the two CRC bytes, then the 24 µs completion.</summary>
        public long Completion(long dataStart) =>
            dataStart + Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;

        /// <summary>The 512 bytes a Write Sector takes, one per byte time, the way the DMA drives it.</summary>
        public void Feed(long dataStart, Func<int, byte> byteAt)
        {
            for (int index = 0; index < DataBytes; index++)
            {
                long instant = dataStart + index * Floppy.ByteTicks + 64;
                Run(instant);
                Write(Floppy.DataRegister, byteAt(index), instant);
            }
        }

        /// <summary>A Read Sector whose 512 bytes are taken on the clock, then the status after the end.</summary>
        public byte[] ReadSector(int sector, long at, out byte status)
        {
            Command(sector, 0x88, at);
            long dataStart = DataStart(sector, at);
            var bytes = new byte[DataBytes];
            for (int index = 0; index < DataBytes; index++)
            {
                long instant = dataStart + index * Floppy.ByteTicks + 64;
                Run(instant);
                bytes[index] = (byte)Read(Floppy.DataRegister, instant);
            }

            long completion = Completion(dataStart);
            Run(completion + 1);
            status = (byte)Fdc.Status(completion + 1);
            return bytes;
        }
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
