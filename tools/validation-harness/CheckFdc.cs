using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-fdc</c> — #121's witness: the WD1772's register file, its Type I commands and its read
/// path, driven directly by the test (the chip is not in <c>Machine</c> until #125 wires it).
///
/// <para>
/// <b>The track is a literal.</b> A standard ST double-density track — nine 614-byte sectors, a
/// 60-byte index gap and a 664-byte track gap, 6 250 bytes a revolution — built here from the
/// datasheet's marks and the CRC, because the image loader is #123's and the media are #122's
/// (`design/disk-drive-model.md` §2). The double below implements the seam the controller sees and
/// nothing more: it is a seam, not a drive.
/// </para>
///
/// <para>
/// <b>Hatari, as an oracle and not an authority.</b> The status bit positions this test asserts are
/// the datasheet's, and they agree with the vendored <c>hatari/src/fdc.c</c> table
/// (<c>FDC_STR_BIT_*</c>, lines 250–259 of that file) — that is a *reading* of Hatari's source, not a
/// run of it, and it is recorded as a comparison. The one place we deliberately disagree with Hatari
/// is LOST: its source says a real ST never sets it on a Read Sector because the DMA's sixteen-byte
/// FIFO drains the FDC faster than the byte clock can lose one. Our model has no DMA yet (#125), and
/// #121's own acceptance asks for the datasheet's late-read rule, so LOST is set here — the
/// divergence is the missing FIFO, not the controller. Recorded, not hidden.
/// **2026-12-02, #153**: the rule's bound is now the data field, as the machine's own transfer is;
/// counting the read's two CRC bytes made every *completed* read answer LOST, which is the branch
/// TOS's `decode_error()` reads as `EDRVNR` — its boot-sector read returned −2 and no TOS disk's
/// boot sector was ever executed. The late-read rule itself is unchanged (`LateReadSetsLost`).
/// </para>
///
/// <para>
/// The other two comparisons are the motor rule's arithmetic, which agrees with Hatari to the pulse —
/// six index pulses to spin up, nine to let the motor fall (<c>fdc.c</c> <c>FDC_DELAY_IP_SPIN_UP</c>
/// and <c>FDC_DELAY_IP_MOTOR_OFF</c>) — and the ID search's window, where Hatari waits <b>five</b>
/// index pulses (<c>FDC_DELAY_IP_ADDRESS_ID</c>) and the WD1772 datasheet says four revolutions. Our
/// model is the datasheet's four: the divergence only moves the RNF latency (800 ms against 1 s) and
/// TOS's probe waits 3 s, so nothing on the ST can see it. Resolved in our favour, from the datasheet.
/// </para>
/// </summary>
internal static class FdcChecks
{
    // ---- the standard ST track, byte for byte (research/standard-parts-implementation.md §4.3) ---
    const int TrackBytes = 6_250;
    const int SectorBytes = 614;
    const int IndexGapBytes = 60;       // GAP1
    const int TrackGapBytes = 664;      // GAP5, the rest of a nine-sector track
    const int Sectors = 9;
    const int DataBytes = 512;

    const byte Gap = 0x4E;
    const byte Zero = 0x00;
    const byte Sync = 0xA1;
    const byte Idam = 0xFE;
    const byte Dam = 0xFB;
    const byte DeletedDam = 0xF8;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-fdc — #121: the WD1772's registers, its Type I commands and its read path");
        Console.WriteLine();

        ReadSector();
        ServedReadLeavesLostClear();
        MissingIdTimesOut();
        LateReadSetsLost();
        ForceInterruptTwoBranches();
        TypeISteps();
        ReadTrack();
        MotorRule();
        ReaccessRule();
        SelectsAreTheBoardS();
        StatusIsComputed();
        NoDiskDoesNotComplete();
        EmptyDriveMotor();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "fdc PASS" : $"fdc FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. Read Sector: 512 bytes, the CRC, the status and one INTRQ.
    // =========================================================================================
    static void ReadSector()
    {
        Console.WriteLine("Read Sector against a synthetic 9 × 614 track — the falsifier's first line");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 3);
        long dataStart = InstantOf(DataOffset(3));
        long completion = CompletionOf(3);

        bench.Run(completion + 1);

        Check(bench.Fdc.Interrupts == 1, "exactly one INTRQ edge for one sector", $"Interrupts = {bench.Fdc.Interrupts}");
        Check(bench.Fdc.InterruptRequest, "INTRQ is asserted at the command's end");
        Check(!bench.Fdc.Running, "BUSY is clear once the command ends");

        byte status = (byte)bench.Fdc.Status(completion + 1);
        Check((status & FdcStatus.Busy) == 0, "status bit 0 (BUSY) clear", $"status = ${status:X2}");
        Check((status & FdcStatus.CrcError) == 0, "status bit 3 (CRC ERROR) clear — the track's CRC is right");
        Check((status & FdcStatus.RecordNotFound) == 0, "status bit 4 (RNF) clear");

        // The bytes come out of the data register one per 32 µs, exactly on the byte clock.
        var bytes = new byte[DataBytes + 2];
        int mismatch = -1;
        for (int index = 0; index < bytes.Length; index++)
        {
            long at = dataStart + index * Floppy.ByteTicks + 64;
            bench.Run(at);
            bytes[index] = (byte)bench.Fdc.Register(Floppy.DataRegister, 0, false, at);
            if (mismatch < 0 && index < DataBytes && bytes[index] != bench.Data(3, index))
            {
                mismatch = index;
            }
        }

        Check(mismatch < 0, "the 512 bytes are the sector's, in order, one per byte time",
            mismatch < 0 ? "512 data bytes" : $"byte {mismatch}: got ${bytes[mismatch]:X2}, the track has ${bench.Data(3, mismatch):X2}");
        // The sector's CRC covers the three sync bytes, the data mark and then the 512 bytes.
        var covered = new byte[4 + DataBytes];
        covered[0] = Sync;
        covered[1] = Sync;
        covered[2] = Sync;
        covered[3] = Dam;
        bytes.AsSpan(0, DataBytes).CopyTo(covered.AsSpan(4));
        ushort expected = Crc16(covered);
        Check(expected == ((bytes[512] << 8) | bytes[513]),
            "the two CRC bytes the controller hands out are the sector's own",
            $"${bytes[512]:X2}{bytes[513]:X2} vs ${expected:X4}");

        // A status read clears the interrupt — the datasheet's first way out of it.
        bench.Read(Floppy.CommandRegister);
        Check(!bench.Fdc.InterruptRequest, "reading the status register clears INTRQ");

        Console.WriteLine();
    }

    // =========================================================================================
    // A2. A read whose data bytes were all taken leaves LOST clear at completion (#153).
    //    Before #153 the rule counted the two CRC bytes the byte clock carries as bytes "nobody
    //    took", so every completed read answered LOST the instant the head reached them — the
    //    boot's boot-sector read among them.
    // =========================================================================================
    static void ServedReadLeavesLostClear()
    {
        Console.WriteLine("a read that took every data byte — LOST clear at completion (#153)");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 4);
        long dataStart = InstantOf(DataOffset(4));
        long completion = CompletionOf(4);

        for (int index = 0; index < DataBytes; index++)
        {
            long at = dataStart + index * Floppy.ByteTicks + 64;
            bench.Run(at);
            bench.Fdc.Register(Floppy.DataRegister, 0, false, at);
        }

        bench.Run(completion + 1);
        byte status = (byte)bench.Fdc.Status(completion + 1);
        Check((status & FdcStatus.LostData) == 0,
            "512 of 512 data bytes served leaves LOST clear at completion — the CRC bytes are the chip's, not the DMA's",
            $"status = ${status:X2} at completion, {bench.Fdc.LostBytes} byte(s) lost");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. A missing ID field times out at four revolutions.
    // =========================================================================================
    static void MissingIdTimesOut()
    {
        Console.WriteLine("a sector that is not on the track — the four-revolution timeout");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 12);          // the ST's nine-sector track has no sector 12
        long start = bench.CommandAt;
        long deadline = start + Floppy.SearchRevolutions * Floppy.RevolutionTicks;

        bench.Run(deadline - 1_000);
        Check(bench.Fdc.Running, "the command is still BUSY one instant before the fourth revolution ends");

        bench.Run(deadline + 1);
        byte status = (byte)bench.Fdc.Status(deadline + 1);
        Check(!bench.Fdc.Running, "BUSY clears at the timeout");
        Check((status & FdcStatus.RecordNotFound) != 0, "status bit 4 (Record Not Found) is set", $"status = ${status:X2}");
        Check(bench.Fdc.Interrupts == 1, "the timeout raises the interrupt", $"Interrupts = {bench.Fdc.Interrupts}");
        Check(bench.Engine.MachineTime >= deadline,
            "the completion instant is the fourth revolution's end, not the command's start",
            $"{bench.Engine.MachineTime:N0} ticks of 32 MHz");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. A late read loses bytes and sets LOST.
    // =========================================================================================
    static void LateReadSetsLost()
    {
        Console.WriteLine("a late data-register read — LOST, computed from the transfer position");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 1);
        long dataStart = InstantOf(DataOffset(1));

        bench.Run(dataStart + 64);
        byte first = (byte)bench.Fdc.Register(Floppy.DataRegister, 0, false, dataStart + 64);
        Check(first == bench.Data(1, 0), "the first byte is there on time");

        // Five byte times later: four bytes have gone by unread.
        long late = dataStart + 5 * Floppy.ByteTicks + 64;
        bench.Run(late);
        Check((bench.Fdc.Status(late) & FdcStatus.LostData) != 0,
            "status bit 2 (LOST DATA) is set while the byte is late", $"status = ${bench.Fdc.Status(late):X2}");

        byte fifth = (byte)bench.Fdc.Register(Floppy.DataRegister, 0, false, late);
        Check(fifth == bench.Data(1, 5), "the byte handed over is the one under the head now, not the one lost");
        Check(bench.Fdc.LostBytes == 4, "the four bytes in between are lost", $"LostBytes = {bench.Fdc.LostBytes}");

        bench.Run(CompletionOf(1) + 1);
        Check((bench.Fdc.Status(CompletionOf(1) + 1) & FdcStatus.LostData) != 0,
            "LOST stays set after the command ends — the result the next command clears");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. Force Interrupt: the datasheet's two branches.
    // =========================================================================================
    static void ForceInterruptTwoBranches()
    {
        Console.WriteLine("Force Interrupt — BUSY cleared, the rest unchanged while running; a Type I image when idle");

        // First give the chip a Type II result to keep: a sector whose CRC is wrong.
        var bench = new Bench();
        bench.Prepare(track: 0, sector: 2, corruptCrc: true);
        long completion = CompletionOf(2);
        bench.Run(completion + 1);
        byte latched = (byte)bench.Fdc.Status(completion + 1);
        Check((latched & FdcStatus.CrcError) != 0, "a corrupted sector latches CRC ERROR", $"status = ${latched:X2}");

        // A read of the same sector, interrupted while it runs: BUSY goes, the rest stays.
        long at = bench.CommandAt + 2 * Floppy.RevolutionTicks;
        bench.Write(Floppy.SectorRegisterIndex, 2, at);
        long start = at + 1_000;
        bench.Write(Floppy.CommandRegister, 0x88, start);
        long interrupted = start + 8_000;
        bench.Run(interrupted);
        Check(bench.Fdc.Running, "the second read is running when the force arrives");

        bench.Write(Floppy.CommandRegister, 0xD0, interrupted);   // terminate without interrupt
        bench.Run(interrupted);
        byte whileRunning = (byte)bench.Fdc.Status(interrupted);
        Check(!bench.Fdc.Running, "the running branch clears BUSY");
        Check((whileRunning & FdcStatus.CrcError) != 0,
            "the running branch leaves the rest of the status unchanged (CRC ERROR still there)",
            $"status = ${whileRunning:X2}");

        // Idle branch: the same force now updates the status to a Type I image.
        long idle = interrupted + 1_000;
        bench.Write(Floppy.CommandRegister, 0xD0, idle);
        bench.Run(idle);
        byte whileIdle = (byte)bench.Fdc.Status(idle);
        Check((whileIdle & FdcStatus.CrcError) == 0, "the idle branch clears the result bits",
            $"status = ${whileIdle:X2}");
        Check((whileIdle & FdcStatus.Busy) == 0, "and BUSY stays clear");

        // #401: $D4 interrupts at every index pulse, re-armed each revolution, until a new command.
        {
            var d4 = new Bench();
            d4.Prepare(track: 0, sector: 1, command: false);
            long startAt = d4.CommandAt;
            d4.Write(Floppy.CommandRegister, 0x0B, startAt);    // Restore h=1 rate 3: starts the motor only
            long d4At = startAt + 200_000;
            d4.Write(Floppy.CommandRegister, 0xD0, d4At - 50_000);   // idle terminate clears the Restore's INTRQ
            d4.Write(Floppy.CommandRegister, 0xD4, d4At);
            long nextIndex = startAt + Floppy.RevolutionTicks;
            long interruptsBefore = d4.Fdc.Interrupts;
            d4.Run(d4At + 10_000);
            Check(!d4.Fdc.InterruptRequest && d4.Fdc.Interrupts == interruptsBefore,
                "$D4 does not assert INTRQ before the index pulse");
            d4.Run(nextIndex - 1);
            Check(!d4.Fdc.InterruptRequest, "still clear one tick before the next index");
            d4.Run(nextIndex);
            Check(d4.Fdc.InterruptRequest && d4.Fdc.Interrupts == interruptsBefore + 1,
                "$D4 asserts INTRQ at the next index pulse",
                $"Interrupts {interruptsBefore} -> {d4.Fdc.Interrupts} at {nextIndex:N0}");
            d4.Read(Floppy.CommandRegister);
            Check(!d4.Fdc.InterruptRequest, "a status read clears the level, and the repeat stays armed");
            d4.Run(nextIndex + Floppy.RevolutionTicks);
            Check(d4.Fdc.InterruptRequest && d4.Fdc.Interrupts == interruptsBefore + 2,
                "$D4 re-arms and asserts again one revolution later",
                $"Interrupts {interruptsBefore} -> {d4.Fdc.Interrupts}");
            long cancel = nextIndex + Floppy.RevolutionTicks + 1_000;
            d4.Write(Floppy.CommandRegister, 0xD0, cancel);
            d4.Run(cancel);
            Check(!d4.Fdc.InterruptRequest, "$D0 cancels the repeating $D4 interrupt");
            d4.Run(cancel + 2 * Floppy.RevolutionTicks);
            Check(!d4.Fdc.InterruptRequest && d4.Fdc.Interrupts == interruptsBefore + 2,
                "and no further index interrupt is raised after the cancel");
        }

        // $D8 asserts the interrupt at once; a command inside 16 µs nullifies it.
        long immediate = idle + 4_000;
        bench.Write(Floppy.CommandRegister, 0xD8, immediate);
        bench.Run(immediate);
        Check(bench.Fdc.InterruptRequest, "$D8 asserts INTRQ at the write instant");

        long after = immediate + 100;
        bench.Write(Floppy.CommandRegister, 0x00, after);      // Restore, inside the 16 µs window
        bench.Run(after);
        Check(!bench.Fdc.InterruptRequest, "a command loaded inside 16 µs nullifies the forced interrupt");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. Type I: the rates, TR00, the register bookkeeping.
    // =========================================================================================
    static void TypeISteps()
    {
        Console.WriteLine("Restore, Seek, Step — the selected rate, and the head stops at TR00");

        var bench = new Bench();
        bench.Drive.Track = 5;
        bench.Prepare(track: 0, sector: 1, command: false);

        long at = bench.CommandAt;
        bench.Write(Floppy.CommandRegister, 0x08, at);          // Restore, 6 ms, h = 0 (cold: spin up first)
        long start = at + Floppy.SpinUpRevolutions * Floppy.RevolutionTicks;
        long lastStep = start + 6 * 192_000;                    // five pulses plus the TR00 sample, one per 6 ms
        long end = lastStep + Floppy.HeadSettleTicks;           // the 15 ms settle after the last step

        bench.Run(end + 1);
        Check(bench.Drive.Track == 0, "Restore brings the head to track 0", $"Track = {bench.Drive.Track}");
        Check(bench.Drive.StepCount == 5, "it takes five pulses from track 5", $"{bench.Drive.StepCount} pulses");
        Check(bench.Drive.StepSpacing(at) == 192_000, "the pulses are 6 ms apart (rate field 00)",
            $"{bench.Drive.StepSpacing(at)} ticks");
        Check(bench.Fdc.TrackRegister == 0, "the Track register follows the head");
        Check(!bench.Fdc.Running, "the command ends after the settle");

        // Seek: the data register is the destination, the Track register the position.
        var seek = new Bench();
        seek.Prepare(track: 0, sector: 1, command: false);
        seek.Drive.Track = 2;
        long seekAt = seek.CommandAt;
        seek.Write(Floppy.TrackRegisterIndex, 2, seekAt);
        seek.Write(Floppy.DataRegister, 7, seekAt);
        seek.Write(Floppy.CommandRegister, 0x11, seekAt);       // Seek, 12 ms
        seek.Run(seekAt + Floppy.SpinUpRevolutions * Floppy.RevolutionTicks + 5 * 384_000 + 100);
        Check(seek.Drive.Track == 7, "Seek steps to the data register's track", $"Track = {seek.Drive.Track}");
        Check(seek.Drive.StepSpacing(seekAt) == 384_000, "at the rate the field selects (12 ms)");

        // All four rate fields reach the drive as the datasheet's 6/12/2/3 ms.
        foreach ((ushort command, long rate, string name) in new[]
                 {
                     ((ushort)0x58, 192_000L, "6 ms"),
                     ((ushort)0x59, 384_000L, "12 ms"),
                     ((ushort)0x5A, 64_000L, "2 ms"),
                     ((ushort)0x5B, 96_000L, "3 ms")
                 })
        {
            var rated = new Bench();
            rated.Prepare(track: 0, sector: 1, command: false);
            long ratedAt = rated.CommandAt;
            rated.Write(Floppy.CommandRegister, command, ratedAt);
            rated.Run(ratedAt + rate + 100);
            long pulse = rated.Drive.Steps.Count > 0 ? rated.Drive.Steps[0] - ratedAt : -1;
            Check(pulse == rate, $"rate field {(command & 3)} is {name}", $"{pulse:N0} ticks");
        }

        // The verify: the ID field's track byte against the Track register is the seek error.
        var verify = new Bench();
        verify.Prepare(track: 0, sector: 1, command: false);   // the double serves track 0's image
        long verifyAt = verify.CommandAt;
        verify.Write(Floppy.DataRegister, 7, verifyAt);
        verify.Write(Floppy.TrackRegisterIndex, 0, verifyAt);
        verify.Write(Floppy.CommandRegister, 0x15, verifyAt);   // Seek, v = 1, 12 ms
        verify.Run(verifyAt + Floppy.SpinUpRevolutions * Floppy.RevolutionTicks + 7 * 384_000 + Floppy.HeadSettleTicks
                   + Floppy.SearchRevolutions * Floppy.RevolutionTicks + 100);
        Check((verify.Fdc.Status(verify.Engine.MachineTime) & FdcStatus.SeekError) != 0,
            "a verify that reads an ID field whose track is not the Track register sets the seek error",
            $"status = ${verify.Fdc.Status(verify.Engine.MachineTime):X2}");

        // Step in / out: one pulse each, and the register moves with it.
        var step = new Bench();
        step.Prepare(track: 0, sector: 1, command: false);
        long stepAt = step.CommandAt;
        step.Write(Floppy.CommandRegister, 0x58, stepAt);       // Step In, 6 ms, h = 1, u = 1 (no spin-up wait)
        step.Run(stepAt + 192_000 + 100);
        Check(step.Drive.Track == 1 && step.Fdc.TrackRegister == 1, "Step In moves one track in");
        long outAt = step.Engine.MachineTime + 1_000;
        step.Write(Floppy.CommandRegister, 0x78, outAt);        // Step Out, 6 ms, h = 1, u = 1
        step.Run(outAt + 192_000 + 100);
        Check(step.Drive.Track == 0 && step.Fdc.TrackRegister == 0, "Step Out moves one track out");

        Console.WriteLine();
    }

    // =========================================================================================
    // E2. Read Track ($E0-$EF): one revolution of the raw track, gaps and all (#396).
    // =========================================================================================
    static void ReadTrack()
    {
        Console.WriteLine("Read Track — one revolution of the raw track stream, 6 250 bytes at the byte clock");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 1, command: false);
        long at = bench.CommandAt;
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.CommandRegister, 0xE8, at);          // Read Track, h = 1, E = 0

        long start = at;
        var transfer = bench.Fdc.Transfer;
        Check(transfer is { Bytes: TrackBytes } && transfer.Value.Start == start,
            "Read Track publishes one revolution as its transfer",
            $"{transfer?.Bytes ?? -1} bytes from {transfer?.Start ?? -1}, command at {start}");

        long end = start + (long)TrackBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        int mismatches = 0;
        for (int index = 0; index < TrackBytes; index++)
        {
            long instant = start + (long)index * Floppy.ByteTicks + 64;
            bench.Run(instant);
            byte got = (byte)bench.Read(Floppy.DataRegister, instant);
            if (got != bench.Drive.TrackByte(index))
            {
                mismatches++;
            }
        }

        Check(mismatches == 0, "every one of the 6 250 stored bytes is delivered in order",
            $"{mismatches} mismatch(es)");

        bench.Run(end - 1);
        bool busyBefore = bench.Fdc.Running;
        bench.Run(end);
        byte status = (byte)bench.Fdc.Status(end + 1);
        Check(busyBefore && !bench.Fdc.Running,
            "the command ends 24 µs after the single revolution's last byte",
            $"BUSY at {end - 1:N0}, ended at {end:N0}");
        Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound | FdcStatus.LostData)) == 0,
            "a raw dump ends with a clean Type III status", $"status = ${status:X2}");

        // A read-track header with a short track image: its own length, not 6 250.

        // Force Interrupt cancels the published transfer, so the disk's serving coroutine is told
        // DRQ fell at the $D0 write instead of draining the rest of the dead revolution into RAM
        // (the Gods loader's #417: its read track is aborted at 0x21cca and the 98 bytes after the
        // abort must stay whatever the loader had put there).
        {
            var abort = new Bench();
            abort.Prepare(track: 0, sector: 1, command: false);
            long abortedAt = abort.CommandAt;
            abort.Write(Floppy.TrackRegisterIndex, 0, abortedAt);
            abort.Write(Floppy.CommandRegister, 0xE8, abortedAt);
            Check(abort.Fdc.Transfer is { Bytes: TrackBytes }, "Read Track publishes its transfer before the abort");
            long stopAt = abortedAt + 8 * Floppy.ByteTicks;
            abort.Run(stopAt);
            abort.Write(Floppy.CommandRegister, 0xD0, stopAt);
            abort.Run(stopAt);
            Check(abort.Fdc.Transfer is null, "Force Interrupt drops the Read Track transfer",
                $"transfer = {abort.Fdc.Transfer?.Bytes.ToString() ?? "null"}");
            Check(!abort.Fdc.DataRequest(stopAt), "Force Interrupt gives DRQ back with the transfer");
        }

        // #493: the abort instant *inside* a byte's own window — after the byte was taken at its
        // instant and before the next is due — is the gap where DataRequest reads false while the
        // published DRQ level is still up. The release must follow the field's level, not the byte
        // handshake: the Disk's serving coroutine wakes only on the level's falling record and,
        // without it, kept draining the dead transfer's blocks into the caller's buffer (the Gods
        // loader's Read Track abort at 0x21cca at the CPU's own clock).
        {
            var signals = new SignalRecorder();
            var gapAbort = new Bench(track => BuildTrack(0, 0, false), signals);
            gapAbort.Prepare(track: 0, sector: 1, command: false);
            long abortedAt = gapAbort.CommandAt;
            gapAbort.Write(Floppy.TrackRegisterIndex, 0, abortedAt);
            gapAbort.Write(Floppy.CommandRegister, 0xE8, abortedAt);
            long firstByte = gapAbort.Fdc.Transfer?.Start ?? 0;
            long takenAt = firstByte + 64;
            gapAbort.Run(takenAt);
            _ = gapAbort.Read(Floppy.DataRegister, takenAt);
            long gapAt = takenAt + (Floppy.ByteTicks / 2);
            Check(!gapAbort.Fdc.DataRequest(gapAt),
                "between two bytes the handshake is idle while the level stands",
                $"DRQ={gapAbort.Fdc.DataRequest(gapAt)} at {gapAt - firstByte} ticks into the field");
            Check(signals.LevelAt(gapAt), "the published request level is still up in that gap");
            gapAbort.Write(Floppy.CommandRegister, 0xD0, gapAt);
            gapAbort.Run(gapAt);
            Check(!signals.LevelAt(gapAt), "Force Interrupt drops the request level from inside a byte window",
                $"level at the abort instant = {signals.LevelAt(gapAt)}, requests = {signals.Requests.Count}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // F. The motor: six revolutions before a cold command, nine idle ones after it.
    // =========================================================================================
    static void MotorRule()
    {
        Console.WriteLine("the motor rule — six revolutions before a cold command, nine idle ones after");

        var bench = new Bench();
        bench.Drive.Track = 2;
        bench.Prepare(track: 0, sector: 1, command: false);

        long at = bench.CommandAt;
        bench.Write(Floppy.CommandRegister, 0x00, at);          // Restore, 6 ms, h = 0
        long ready = at + Floppy.SpinUpRevolutions * Floppy.RevolutionTicks;

        bench.Run(ready - 1_000);
        Check(bench.Drive.Spinning && bench.Drive.StepCount == 0,
            "the motor is turning and no step has been issued before the sixth revolution");
        Check((bench.Fdc.Status(ready - 1_000) & FdcStatus.MotorOn) != 0, "status bit 7 (MOTOR ON) is set");

        // Track 2 → two steps, and the third pulse's sample is the one that finds TR00 (`first` is
        // `start + rate`, so the third pulse is at `ready + 3 × rate`; #125 corrected this row's
        // arithmetic — it counted from the spin-up's end and passed for the wrong reason while the
        // command reported the previous step's instant).
        long lastStep = ready + 3 * 192_000;
        long end = lastStep + 0;
        bench.Run(end + 1);
        Check(bench.Drive.StepCount == 2, "the command runs only after the sixth revolution", $"{bench.Drive.StepCount} pulses");

        long drop = end + Floppy.MotorOffRevolutions * Floppy.RevolutionTicks;
        bench.Run(drop + 1);
        Check(!bench.Drive.Spinning, "the motor drops after nine idle revolutions");
        Check(Math.Abs(bench.Drive.MotorOffTick - drop) <= 2 * Floppy.ByteTicks,
            "at nine revolutions after the command's end", $"{bench.Drive.MotorOffTick:N0} vs {drop:N0}");

        // h = 1 keeps it turning: no spin-up wait and no drop.
        var keep = new Bench();
        keep.Prepare(track: 0, sector: 1, command: false);
        long keepAt = keep.CommandAt;
        keep.Write(Floppy.CommandRegister, 0x48, keepAt);       // Step In, h = 1, u = 0
        keep.Run(keepAt + 192_000 + 1);
        Check(keep.Drive.StepCount == 1, "with h = 1 the command starts at once", $"{keep.Drive.StepCount} pulses");
        keep.Run(keepAt + 20 * Floppy.RevolutionTicks);
        Check(keep.Drive.Spinning, "and the motor never drops");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. The register re-access rule.
    // =========================================================================================
    static void ReaccessRule()
    {
        Console.WriteLine("the 16 µs re-access — the same register answers its previous contents");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 1, command: false);
        long at = bench.CommandAt;
        bench.Write(Floppy.CommandRegister, 0x48, at);          // Step In

        byte inside = (byte)bench.Read(Floppy.CommandRegister, at + 100);
        byte outside = (byte)bench.Read(Floppy.CommandRegister, at + 600);
        Check((inside & FdcStatus.Busy) == 0, "a status read 3 µs after the command write gets the old image",
            $"status = ${inside:X2}");
        Check((outside & FdcStatus.Busy) != 0, "...and one 19 µs after it gets the running one", $"status = ${outside:X2}");

        // FM doubles the window: 32 µs.
        var fm = new Bench();
        fm.Prepare(track: 0, sector: 1, command: false);
        long fmAt = fm.CommandAt;
        fm.Fdc.SelectDensity(fmAt, false);      // FM: the byte is 64 µs and the re-access window 32
        fm.Write(Floppy.CommandRegister, 0x48, fmAt);
        byte fmInside = (byte)fm.Read(Floppy.CommandRegister, fmAt + 600);
        Check((fmInside & FdcStatus.Busy) == 0, "in FM the window is 32 µs: 19 µs is still the old image",
            $"status = ${fmInside:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // H. Side and drive select are the board's, and they reach the drive.
    // =========================================================================================
    static void SelectsAreTheBoardS()
    {
        Console.WriteLine("side and drive select come from PSG port A, not from the FDC's pins");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 1, command: false);
        long at = bench.CommandAt;
        bench.Fdc.SelectDrive(at, true);
        bench.Fdc.SelectSide(at, true);
        bench.Fdc.SelectDensity(at, true);
        Check(bench.Drive.Selected && bench.Drive.SideSelected && bench.Drive.DoubleDensity,
            "the levels reach the drive");
        Check(bench.Fdc.DriveSelected, "the chip holds the board's select level");

        // With the side flipped, Read Sector finds the ID field on the other side's stream.
        var sides = new Bench();
        sides.Prepare(track: 0, sector: 4, command: false);
        long sideAt = sides.CommandAt;
        sides.Fdc.SelectDrive(sideAt, true);
        sides.Fdc.SelectSide(sideAt, true);
        sides.Write(Floppy.TrackRegisterIndex, 0, sideAt);
        sides.Write(Floppy.SectorRegisterIndex, 4, sideAt);
        sides.Write(Floppy.CommandRegister, 0x88, sideAt);
        sides.Run(CompletionOf(4) + 1);
        Check(!sides.Fdc.Running && (sides.Fdc.Status(CompletionOf(4) + 1) & FdcStatus.RecordNotFound) == 0,
            "the same sector number on side 1 is found on side 1's stream");

        Console.WriteLine();
    }

    // =========================================================================================
    // I. The status is computed from state and position, never stored as a flag.
    // =========================================================================================
    static void StatusIsComputed()
    {
        Console.WriteLine("the status is computed — DRQ follows the transfer position with nothing writing it");

        var bench = new Bench();
        bench.Prepare(track: 0, sector: 5);
        long dataStart = InstantOf(DataOffset(5));
        bench.Run(dataStart + 64);

        bool drq = bench.Fdc.DataRequest(dataStart + 64);
        bool read = (bench.Fdc.Status(dataStart + 64) & FdcStatus.DataRequest) != 0;
        Check(drq && read, "DRQ reads set while a byte is waiting");

        bench.Read(Floppy.DataRegister, dataStart + 64);
        bool afterRead = (bench.Fdc.Status(dataStart + 64) & FdcStatus.DataRequest) != 0;
        bool nextByte = (bench.Fdc.Status(dataStart + Floppy.ByteTicks + 64) & FdcStatus.DataRequest) != 0;
        Check(!afterRead, "and clear the instant the byte is taken");
        Check(nextByte, "and set again one byte time later, with no command and no record in between");

        Console.WriteLine();
    }

    // =========================================================================================
    // J. NoDisk: no index, so no revolution can be counted and nothing completes.
    // =========================================================================================
    static void NoDiskDoesNotComplete()
    {
        Console.WriteLine("NoDisk — no index, so the search cannot count and TOS's own timeout ends the poll");

        var bench = new Bench(_ => NoDisk);
        bench.Drive.Track = 0;
        long at = bench.CommandAt;
        bench.Fdc.SelectDrive(at, true);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.SectorRegisterIndex, 1, at);
        bench.Write(Floppy.CommandRegister, 0x88, at);

        bench.Run(at + 20 * 6_400_000L);
        Check(bench.Fdc.Running, "twenty revolutions later the command is still BUSY — no index, no timeout");
        Check(bench.Fdc.Interrupts == 0, "and no interrupt was invented");
        Check((bench.Fdc.Status(at + 20 * 6_400_000L) & FdcStatus.Busy) != 0, "BUSY is the status's bit 0");

        Console.WriteLine();
    }

    // =========================================================================================
    // K. The motor on an empty drive: the pin rises at once, and a force interrupt dates the drop.
    // =========================================================================================
    static void EmptyDriveMotor()
    {
        Console.WriteLine("an empty drive's motor — the pin rises at once, and the force interrupt dates the drop");

        // **A1.** `h = 0` on a drive with no media: the chip asserts `MO` whatever is in the drive — it has
        // no index to wait six revolutions for, and the wait's content *is* that index (EmuTOS's own note
        // about the probe: "the attempt to detect it will leave the motor line on"). The command then stays
        // BUSY, because a search with no index cannot count.
        var bench = new Bench(_ => NoDisk);
        long at = bench.CommandAt;
        bench.Fdc.SelectDrive(at, true);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.SectorRegisterIndex, 1, at);
        bench.Write(Floppy.CommandRegister, 0x80, at);          // Read Sector, h = 0

        bench.Run(at + 1_000);
        Check(bench.Drive.Spinning && bench.Drive.MotorOnTick == at,
            "a cold h = 0 command raises the line at once — there is no six-revolution wait on a drive that cannot rotate",
            $"spinning {bench.Drive.Spinning}, motor-on at {bench.Drive.MotorOnTick}, command at {at}");
        Check((bench.Fdc.Status(at + 1_000) & FdcStatus.MotorOn) != 0,
            "and the status byte's bit 7 reports it, which is what the guest polls");

        // **A2.** The guest's timeout is a Force Interrupt (`flopcmd` writes `FDC_IRUPT` on every one), and
        // that is where the nine idle revolutions start counting — on the chip's own 200 ms, because the
        // drive has no period to offer.
        long interrupt = at + 4 * Floppy.RevolutionTicks;
        bench.Write(Floppy.CommandRegister, 0xD0, interrupt);
        long drop = interrupt + Floppy.MotorOffRevolutions * Floppy.RevolutionTicks;
        bench.Run(drop - 1_000);
        Check(bench.Drive.Spinning && !bench.Fdc.Running,
            "the force interrupt ends the command and leaves the line up for the nine revolutions it owes",
            $"spinning {bench.Drive.Spinning}, running {bench.Fdc.Running} at {drop - 1_000}");
        bench.Run(drop + 1);
        Check(!bench.Drive.Spinning && Math.Abs(bench.Drive.MotorOffTick - drop) <= 2 * Floppy.ByteTicks,
            "and the line falls nine nominal revolutions after the interrupt — the chip's clock, not a made-up 200 ms",
            $"motor off at {bench.Drive.MotorOffTick:N0}, nine revolutions = {drop:N0}");

        // `h = 1` says "do not drop the line", and a force interrupt terminates the command without touching
        // the motor: EmuTOS relies on that (`motor_on` decides which timeout the next poll uses).
        var keep = new Bench(_ => NoDisk);
        long keepAt = keep.CommandAt;
        keep.Fdc.SelectDrive(keepAt, true);
        keep.Write(Floppy.CommandRegister, 0x08, keepAt);       // Restore, h = 1
        keep.Run(keepAt + 1_000);
        keep.Write(Floppy.CommandRegister, 0xD0, keepAt + 4 * Floppy.RevolutionTicks);
        keep.Run(keepAt + 24 * Floppy.RevolutionTicks);
        Check(keep.Drive.Spinning,
            "with h = 1 the interrupt leaves the line exactly as it found it — twenty revolutions on",
            $"spinning {keep.Drive.Spinning} at {keep.Engine.MachineTime}");

        Console.WriteLine();
    }

    // =========================================================================================
    // The track, as a literal.
    // =========================================================================================

    static byte[]? NoDisk => null;

    /// <summary>One standard ST track: nine 614-byte sectors, built from the marks and the CRC.</summary>
    static byte[] BuildTrack(int track, int side, bool corruptCrc)
    {
        var bytes = new byte[TrackBytes];
        Array.Fill(bytes, Gap);

        for (int sector = 1; sector <= Sectors; sector++)
        {
            int at = SectorOffset(sector);
            Array.Fill(bytes, Zero, at, 12);                     // GAP2

            int idam = at + 15;                                   // 3 × A1 + FE
            bytes[idam - 3] = Sync;
            bytes[idam - 2] = Sync;
            bytes[idam - 1] = Sync;
            bytes[idam] = Idam;
            bytes[idam + 1] = (byte)track;
            bytes[idam + 2] = (byte)side;
            bytes[idam + 3] = (byte)sector;
            bytes[idam + 4] = 0x02;                               // 512 bytes
            ushort crc = Crc16(bytes.AsSpan(idam - 3, 8));
            bytes[idam + 5] = (byte)(crc >> 8);
            bytes[idam + 6] = (byte)crc;

            Array.Fill(bytes, Zero, at + 44, 12);                 // GAP3b
            int dam = at + 59;                                    // 3 × A1 + FB
            bytes[dam - 3] = Sync;
            bytes[dam - 2] = Sync;
            bytes[dam - 1] = Sync;
            bytes[dam] = Dam;
            for (int index = 0; index < DataBytes; index++)
            {
                bytes[dam + 1 + index] = Payload(sector, index);
            }

            crc = Crc16(bytes.AsSpan(dam - 3, 4 + DataBytes));
            if (corruptCrc)
            {
                crc ^= 0x0100;
            }

            bytes[dam + 513] = (byte)(crc >> 8);
            bytes[dam + 514] = (byte)crc;
        }

        return bytes;
    }

    static int SectorOffset(int sector) => IndexGapBytes + (sector - 1) * SectorBytes;

    static int DataOffset(int sector) => SectorOffset(sector) + 60;

    static long InstantOf(int offset) => (long)offset * Floppy.ByteTicks;

    static long CompletionOf(int sector) =>
        InstantOf(DataOffset(sector)) + Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;

    /// <summary>The sector's payload: one rule, so a wrong byte names itself.</summary>
    static byte Payload(int sector, int index) => (byte)((sector * 37 + index * 7) & 0xFF);

    static ushort Crc16(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte value in bytes)
        {
            crc ^= (ushort)(value << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc;
    }

    // =========================================================================================
    // The bench: one engine, one chip, one drive double.
    // =========================================================================================

    sealed class Bench
    {
        public Bench()
            : this(track => BuildTrack(0, 0, false))
        {
        }

        public Bench(Func<int, byte[]?>? track)
            : this(track, null)
        {
        }

        public Bench(Func<int, byte[]?>? track, IFdcSignals? signals)
        {
            Drive = new SyntheticDrive(track ?? (_ => null));
            Fdc = new Floppy(Engine, TheST.Machine.Machine.DiskId, Drive, signals);
            Engine.Add(Fdc);
            Fdc.Launch();
        }

        public Engine Engine { get; } = new();

        public SyntheticDrive Drive { get; }

        public Floppy Fdc { get; }

        /// <summary>The instant a command written now would be dated — the engine's own present.</summary>
        public long CommandAt => Engine.MachineTime;

        public void Run(long until) => Engine.Run(until);

        /// <summary>
        /// One register access at an instant at or after the machine's present, then the run that
        /// drains what it woke — the shape the System Control Unit has: the register answers on the
        /// bus cycle, the chip's timeline catches up behind it.
        /// </summary>
        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        public ushort Read(int register) => Access(register, 0, false, Engine.MachineTime);

        public ushort Read(int register, long at) => Access(register, 0, false, at);

        public byte Data(int sector, int index) => Payload(sector, index);

        /// <summary>Select the drive, side 0, double density, and write the command's registers.</summary>
        public void Prepare(int track, int sector, bool command = true, bool corruptCrc = false)
        {
            long at = CommandAt;
            Drive.Rebuild(corruptCrc);
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
            Write(Floppy.TrackRegisterIndex, (ushort)track, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);

            if (command)
            {
                Write(Floppy.CommandRegister, 0x88, at);          // Read Sector, h = 1
            }
        }
    }

    /// <summary>Records the pins the controller drives: the request level's history is what a cancel must end.</summary>
    sealed class SignalRecorder : IFdcSignals
    {
        public List<(bool Asserted, long Instant)> Requests { get; } = new();

        /// <summary>The request level at an instant: the last record dated at or before it.</summary>
        public bool LevelAt(long instant)
        {
            bool level = false;
            foreach (var (asserted, at) in Requests)
            {
                if (at <= instant)
                {
                    level = asserted;
                }
            }

            return level;
        }

        public void Request(bool asserted, long instant) => Requests.Add((asserted, instant));

        public void Interrupt(bool asserted, long instant)
        {
        }

        public void ResetTransfer(long instant)
        {
        }
    }

    /// <summary>
    /// The seam, as a double: the pins, an index, and a track of bytes. It rotates at the nominal
    /// 300 RPM, survives nine idle revolutions on request, and does nothing else — the spindle, the
    /// step mechanics and the media are #122's, and this is a seam, not a drive.
    /// </summary>
    sealed class SyntheticDrive : IDiskDrive
    {
        readonly Func<int, byte[]?> _image;

        public SyntheticDrive(Func<int, byte[]?> image)
        {
            _image = image;
            TrackMap = image(0);
        }

        public byte[]? TrackMap { get; private set; }

        public void Rebuild(bool corruptCrc) => TrackMap = corruptCrc ? BuildTrack(0, 0, true) : _image(0);

        public bool Spinning { get; private set; }

        public long MotorOnTick { get; private set; }

        public long MotorOffTick { get; private set; } = long.MinValue;

        public bool Selected { get; private set; }

        public bool SideSelected { get; private set; }

        public bool DoubleDensity { get; private set; }

        public bool Outwards { get; private set; }

        public int Track { get; set; }

        public List<long> Steps { get; } = [];

        public int StepCount => Steps.Count;

        public bool Track0 => Track <= 0;

        /// <summary>The synthetic drive's medium is its track map: no map, no diskette.</summary>
        public bool Present => TrackMap is not null;

        public bool WriteProtected { get; set; }

        public int TrackLength => TrackMap is null ? 0 : TrackBytes;

        public long RevolutionTicks => TrackMap is null ? 0 : Floppy.RevolutionTicks;

        public void Motor(long tick, bool on)
        {
            if (on == Spinning)
            {
                return;
            }

            Spinning = on;
            if (on)
            {
                MotorOnTick = tick;
            }
            else
            {
                MotorOffTick = tick;
            }
        }

        public void Select(long tick, bool selected) => Selected = selected;

        public void Side(long tick, bool side) => SideSelected = side;

        public void Density(long tick, bool doubleDensity) => DoubleDensity = doubleDensity;

        public void Direction(long tick, bool outwards) => Outwards = outwards;

        public void Step(long tick)
        {
            if (Outwards)
            {
                Track = Math.Max(Track - 1, 0);
            }
            else
            {
                Track = Math.Min(Track + 1, 81);
            }

            Steps.Add(tick);
        }

        public void WriteGate(long tick, bool on)
        {
        }

        public void WriteData(long tick, bool level)
        {
        }

        // The seam's write half is check-drive's and check-write's: this double has no media to
        // change, so every write is refused rather than answered with a plausible no-op.
        public bool CanWrite(WriteScope scope, MediaFeature features) => false;

        public WriteWindow? WindowOf(int sector, long now) => null;

        public bool WriteSector(long now, WriteWindow window, ReadOnlySpan<byte> bytes) => false;

        public bool WriteTrack(long now, ReadOnlySpan<byte> bytes, MediaFeature features) => false;

        public long IndexAt(long tick)
        {
            if (!Spinning || RevolutionTicks <= 0 || tick < MotorOnTick)
            {
                return -1;
            }

            return MotorOnTick + (tick - MotorOnTick) / RevolutionTicks * RevolutionTicks;
        }

        public bool Index(long tick)
        {
            long index = IndexAt(tick);
            return index >= 0 && tick - index < 3_200;   // a 100 µs pulse
        }

        public byte TrackByte(int offset)
        {
            if (TrackMap is null || TrackLength <= 0)
            {
                return 0;
            }

            return TrackMap[((offset % TrackLength) + TrackLength) % TrackLength];
        }

        /// <summary>The gap between the first two step pulses of the run after <paramref name="after"/>.</summary>
        public long StepSpacing(long after)
        {
            for (int index = 0; index + 1 < Steps.Count; index++)
            {
                if (Steps[index] >= after)
                {
                    return Steps[index + 1] - Steps[index];
                }
            }

            return 0;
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
