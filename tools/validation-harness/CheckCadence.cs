using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-cadence</c> — #128's witness that the controller's byte instants follow the track's own
/// cadence, and #129's that the drive's do too: the write path keeps the part's.
///
/// <para>
/// <b>The premise, as one sentence.</b> A revolution is <see cref="DiskLayout.RevolutionTicks"/> and
/// it carries the track's own byte count, so a byte's instant is
/// <c>index + offset × RevolutionTicks / TrackLength</c> (`design/disk-path.md` §3's correction of
/// 2026-11-28, `design/disk-drive-model.md` §4). On the ST's own 6 250-byte track that is exactly
/// 32 µs — 6 250 × 1 024 = 6 400 000 — which is why the whole existing suite is byte-identical
/// before and after #128, and this check is the only thing that can tell the two cadences apart. On
/// a preserved 6 283-byte track a byte is 1 018.6 ticks, and a controller that assumes 1 024 reads
/// every sector of it at the wrong instant while still reading the right bytes: the search walks the
/// stream byte by byte and the CRC is over the bytes, so an "it reads fine" test proves nothing. The
/// assertions below are instants, not tolerances.
/// </para>
///
/// <para>
/// <b>The track is a literal and the drive is the real one.</b> 6 250 bytes of
/// <see cref="DiskLayout.StandardTrack"/> plus 33 bytes of <c>$4E</c> — the track gap stretches, the
/// ID and data offsets do not move — mounted on a <see cref="DiskMedia"/> that declares its length,
/// behind <see cref="DiskDrive"/> and #121's <see cref="Floppy"/>. No loader and no image file: the
/// per-track length mechanism is #122's and a preserved image is #123's. Every expected instant is
/// recomputed here from the design's formula rather than asked of the model, which is what makes
/// this a witness rather than a restatement.
/// </para>
///
/// <para>
/// <b>Hatari cannot arbitrate this, and that is recorded rather than worked around.</b> Its track is
/// <c>FDC_TRACK_BYTES_STANDARD</c> = 6 268 bytes and its byte position comes from a fixed
/// <c>FdcCyclesPerRev</c>, so it has no per-track cadence to compare against; the sources are the two
/// design documents and the <c>.stx</c> timing `research/floppy-media-and-images.md` §4 and §8 record.
/// </para>
///
/// <para>
/// <b>#129's half is the drive's, and it is the same expression one layer down.</b>
/// <c>DiskDrive.NextInstantOf</c> answered <c>index + offset × 1 024</c> while its inverse
/// <c>BytePosition</c> already divided by the track's length, so on a 6 283-byte track the pair was
/// 7 164 ticks apart at sector 3's gate and a Write Sector's gate opened after the head had passed
/// gap 2. §F asserts the pair over every offset of the track; §G runs the real command and reads its
/// opening instant off the erase coil's leading edge. The window's <i>span</i> is deliberately not
/// asserted here: 531 track bytes or <c>ceil(531 × Length / 6 250) = 534</c> is the owner's ruling
/// owed on #129 (§5.1 step 2), and §D's row states today's mechanism rather than a verdict.
/// </para>
/// </summary>
internal static class CadenceChecks
{
    const int NominalBytes = DiskLayout.TrackBytes;      // 6 250, the ST's own track
    const int LongBytes = 6_283;                         // a preserved STX track
    const int DataBytes = DiskLayout.DataBytes;
    const long Revolution = DiskLayout.RevolutionTicks;  // 6 400 000 ticks, one turn

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-cadence — #128: the byte instants follow the track's cadence, the write keeps the part's");
        Console.WriteLine();

        Arithmetic();
        LongTrackRead();
        DeclaredSectorReadTime();
        Revision2TimingTable();
        TheByteBoundaryAndTheLostBit();
        NextCommandStartsOnTheCadence();
        WriteKeepsThePartClock();
        NominalTrackIsExact();
        TheDrivePair();
        TheGateOpensOnTheCadence();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "cadence PASS" : $"cadence FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. The arithmetic: two cadences, one revolution, and the drift between them.
    // =========================================================================================
    static void Arithmetic()
    {
        Console.WriteLine("The arithmetic — one revolution, two byte counts, and what the drift costs");

        Check(NominalBytes * Floppy.ByteTicks == Floppy.RevolutionTicks,
            "the ST's 6 250-byte track closes exactly at 32 µs a byte",
            $"6 250 × 1 024 = {NominalBytes * Floppy.ByteTicks:N0} ticks = one revolution");

        Check(Revolution % LongBytes != 0,
            "a 6 283-byte track's byte is 1 018.6 ticks — not a whole tick, and not 1 024",
            $"{Revolution:N0} ÷ {LongBytes:N0} = {(double)Revolution / LongBytes:F2} ticks a byte");

        long behind = LongBytes - Revolution / Floppy.ByteTicks;
        Check(behind == 33,
            "one revolution puts the nominal clock 33 bytes behind the head",
            $"{LongBytes:N0} − {Revolution / Floppy.ByteTicks:N0} = {behind} bytes; {behind} × 1 024 = {behind * Floppy.ByteTicks:N0} ticks = {behind * Floppy.ByteTicks / 32_000.0:F3} ms");

        const long oneSecond = 32_000_000;                   // 1 s at 32 MHz, five revolutions
        long driveSays = oneSecond * LongBytes / Revolution;
        long nominalSays = oneSecond / Floppy.ByteTicks;
        Check(driveSays == 31_415 && nominalSays == 31_250,
            "in one second a 6 283-byte track carries 31 415 bytes and the nominal clock 31 250",
            $"{driveSays:N0} against {nominalSays:N0} — {driveSays - nominalSays} bytes, {(driveSays - nominalSays) * Floppy.ByteTicks / 32_000.0:F2} ms apart");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. The read: a 6 283-byte track's sector, on the clock, with its four instants asserted.
    // =========================================================================================
    static void LongTrackRead()
    {
        Console.WriteLine("The read — a 6 283-byte track's sector 3, read at the cadence's instants");

        var bench = new Bench(LongMedia());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);

        Check(bench.Drive.TrackLength == LongBytes && bench.Drive.RevolutionTicks == Revolution,
            "the drive answers the track's own length through the seam",
            $"TrackLength = {bench.Drive.TrackLength:N0}, RevolutionTicks = {bench.Drive.RevolutionTicks:N0}");
        Check(DriveProfile.Standard.Read.MaxTrackLength >= LongBytes,
            "the read capability already admits a track this long",
            $"{LongBytes:N0} bytes against the profile's {DriveProfile.Standard.Read.MaxTrackLength:N0}");

        var map = bench.Media.GetTrack(0, 0)!;
        Check(map.Length == LongBytes && map.SectorCount == 9,
            "the stretched track is still nine sectors, described off its bytes",
            $"{map.SectorCount} sectors on {map.Length:N0} bytes");
        Check(map.WindowOf(3) is { } w3 && w3.End - w3.Start == 531,
            "sector 3's write window is still the 531 bytes — the 33 extra are the track gap",
            map.WindowOf(3) is { } value ? $"[{value.Start:N0}, {value.End:N0}) of {LongBytes:N0}" : "no window");

        // The design's formula, recomputed here rather than asked of `Drive.NextInstantOf`: an
        // expectation taken from the implementation cannot fail. The drive answers this same instant
        // since #129 (its `NextInstantOf` was the last nominal one); §F and §G assert it directly.
        long Instant(int offset) => index + (long)offset * Revolution / LongBytes;

        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;
        long dataStart = Instant(dataMark + 1);
        long nominalStart = index + (long)(dataMark + 1) * Floppy.ByteTicks;

        bench.ReadSector(3, at);
        Check(bench.Fdc.DataRequest(dataStart) && !bench.Fdc.DataRequest(dataStart - 1),
            "the transfer starts on the byte's own instant, not on the nominal one",
            $"DRQ at {dataStart:N0} = byte {dataMark + 1:N0} of {LongBytes:N0}; the nominal instant is {nominalStart:N0}");

        Check(nominalStart - dataStart > 7_000,
            "and the two instants are a byte's worth of drift apart, not a rounding",
            $"{nominalStart - dataStart:N0} ticks = {(nominalStart - dataStart) / 32_000.0:F3} ms at byte {dataMark + 1}");

        // The 512 bytes, each taken at the instant its own byte is under the head.
        int wrongByte = -1;
        byte wrongValue = 0;
        int seamMismatch = -1;
        int seamSample = -1;
        for (int k = 0; k < DataBytes; k++)
        {
            long instant = Instant(dataMark + 1 + k) + 64;
            bench.Run(instant);
            byte served = (byte)bench.Read(Floppy.DataRegister);
            if (wrongByte < 0 && served != DiskLayout.Payload(3, k))
            {
                wrongByte = k;
                wrongValue = served;
            }

            if (k % 97 == 0)
            {
                int position = bench.Drive.BytePosition(instant);
                if (seamMismatch < 0 && position != dataMark + 1 + k)
                {
                    seamMismatch = position;
                    seamSample = k;
                }
            }
        }

        Check(wrongByte < 0, "512 bytes come out on the track's clock, the sector's own, in order",
            wrongByte < 0 ? "512 data bytes" : $"byte {wrongByte}: got ${wrongValue:X2}");

        int[] steps = [0, 100, 511];
        var gaps = steps.Select(k => Instant(dataMark + 2 + k) - Instant(dataMark + 1 + k)).ToArray();
        Check(gaps.All(gap => gap is 1_018 or 1_019),
            "a byte is 1 018 or 1 019 ticks after its neighbour — never 1 024",
            string.Join(", ", gaps.Select(gap => $"{gap:N0}")) + " ticks between sampled neighbours");

        Check(seamMismatch < 0,
            "the drive's BytePosition is the controller's byte position at the same tick, on a long track too",
            seamMismatch < 0
                ? "bytes 0, 97, …, 485 of the transfer, 6 283 bytes a revolution"
                : $"sample {seamSample}: the drive says {seamMismatch}, the controller is at {dataMark + 1 + seamSample}");

        // The completion is the instant of the byte after the last CRC byte plus 24 µs — not 514
        // nominal byte times from the transfer's start.
        long end = Instant(dataMark + 1 + Floppy.SectorTransferBytes) + Floppy.CompletionDelayTicks;
        long nominalEnd = dataStart + Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        bench.Run(end - 1);
        bool busyBefore = bench.Fdc.Running;
        long interruptsBefore = bench.Fdc.Interrupts;
        bench.Run(end);
        byte status = (byte)bench.Fdc.Status(end + 1);

        Check(busyBefore && !bench.Fdc.Running,
            "the command ends on the byte after the last CRC byte plus 24 µs",
            $"BUSY at {end - 1:N0}, ended at {end:N0}");
        Check(end != nominalEnd,
            "and that is not the nominal multiplication — the drift is inside the transfer",
            $"{end:N0} against {nominalEnd:N0}, {(nominalEnd - end) * 1000.0 / 32_000_000:F3} ms apart");
        Check(bench.Fdc.Interrupts == interruptsBefore + 1,
            "one INTRQ edge for the sector", $"Interrupts {interruptsBefore} → {bench.Fdc.Interrupts}");
        Check((status & FdcStatus.CrcError) == 0,
            "no CRC error — the media's CRC is the part's on a 6 283-byte track too", $"status = ${status:X2}");
        Check((status & (FdcStatus.RecordNotFound | FdcStatus.WriteProtected)) == 0,
            "and no record-not-found: the search walked the stretched track's bytes", $"status = ${status:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // B2. A declared STX read time: the data bytes stretch, CRC and completion keep the part clock.
    // =========================================================================================
    static void DeclaredSectorReadTime()
    {
        Console.WriteLine("The declared read time — a slow STX sector stretches its 512 data bytes, not the CRC");

        const long declaredTicks = 17_172 * 32;          // 549 504: Xenon II track 0 sector 6
        const long nominalTicks = (long)DataBytes * Floppy.ByteTicks;

        var bench = new Bench(TimedMedia((int)declaredTicks));
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);
        long Instant(int offset) => index + (long)offset * Floppy.ByteTicks;

        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;
        long dataStart = Instant(dataMark + 1);

        bench.ReadSector(3, at);

        Check(bench.Fdc.DataByteInstant(0) == dataStart
              && bench.Fdc.DataByteInstant(511) == dataStart + (long)511 * declaredTicks / DataBytes
              && bench.Fdc.DataByteInstant(512) == dataStart + declaredTicks,
            "the 512 data bytes span the declared 549 504 ticks and the CRC begins at its end",
            $"byte 0 at {bench.Fdc.DataByteInstant(0):N0}, byte 511 at {bench.Fdc.DataByteInstant(511):N0}, "
            + $"CRC at {bench.Fdc.DataByteInstant(512):N0}");

        int wrong = -1;
        byte wrongValue = 0;
        for (int k = 0; k < DataBytes; k++)
        {
            long instant = bench.Fdc.DataByteInstant(k) + 64;
            bench.Run(instant);
            byte served = (byte)bench.Read(Floppy.DataRegister);
            if (wrong < 0 && served != DiskLayout.Payload(3, k))
            {
                wrong = k;
                wrongValue = served;
            }
        }

        Check(wrong < 0,
            "all 512 bytes still come out in order on the slower byte clock",
            wrong < 0 ? "512 data bytes" : $"byte {wrong}: got ${wrongValue:X2}");

        long nominalEnd = dataStart + (DataBytes + 2L) * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        long end = dataStart + declaredTicks + (2L * Floppy.ByteTicks) + Floppy.CompletionDelayTicks;

        bench.Run(end - 1);
        bool busyBefore = bench.Fdc.Running;
        bench.Run(end);
        byte status = (byte)bench.Fdc.Status(end + 1);

        Check(busyBefore && !bench.Fdc.Running,
            "the command ends after the declared data span, the two CRC bytes and 24 µs",
            $"BUSY at {end - 1:N0}, ended at {end:N0}");
        Check(end - nominalEnd == declaredTicks - nominalTicks && declaredTicks - nominalTicks == 25_216,
            "the end is 25 216 ticks later than an undeclared sector's — ReadTime actually applied",
            $"{end:N0} against {nominalEnd:N0}");
        Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
            "the CRC is still computed over the bytes and read clean", $"status = ${status:X2}");

        // A sector write replaces only the written sector's timing with the part's clock; a timed
        // sector elsewhere on the track keeps its descriptor's value.
        var rewritten = TimedMedia((int)declaredTicks);
        int windowStart = DiskLayout.SectorOffset(3) + DiskLayout.WindowOffsetInSector;
        var originalTrack = DiskLayout.StandardTrack(0, 0);
        var window = new byte[DiskLayout.WindowBytes];
        for (int k = 0; k < window.Length; k++)
        {
            window[k] = originalTrack[windowStart + k];
        }

        rewritten.Replace(0, 0, windowStart, window, DiskLayout.WindowBytes);
        var afterWrite = rewritten.GetTrack(0, 0)!;
        int writtenTicks = afterWrite.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 3).ReadTicks;
        int keptTicks = afterWrite.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4).ReadTicks;
        Check(writtenTicks == 0 && keptTicks == declaredTicks - 1_000,
            "a sector write clears the written sector's ReadTime and keeps the other sectors'",
            $"written sector 3 = {writtenTicks}, untouched sector 4 = {keptTicks}");

        Console.WriteLine();
    }

    // =========================================================================================
    // B3. The revision-2 timing table (#360): Hatari's per-16-byte formula drives the byte
    //     instants; the table beats a whole-sector ReadTime; CRC and completion keep the part clock.
    // =========================================================================================
    static void Revision2TimingTable()
    {
        Console.WriteLine("The revision-2 timing table — Hatari's per-16-byte formula drives the byte clock");

        var table = new ushort[32];
        for (int block = 0; block < table.Length; block++)
        {
            table[block] = block switch { 0 => 0x007E, 1 => 0x0081, _ => 0x007F };
        }

        // Independent arithmetic: T = value × 32 + 28 FDC cycles at 8 MHz, rint per byte, 4 machine
        // ticks a cycle, prev reset per 16-byte block.
        var expected = new long[DataBytes + 1];
        long offset = 0;
        for (int block = 0; block < DataBytes / 16; block++)
        {
            double timing = (table[block] * 32.0) + 28.0;
            double previous = 0;
            for (int step = 0; step < 16; step++)
            {
                double current = timing * (step + 1) / 16.0;
                long cycles = (long)Math.Round(current - previous, MidpointRounding.ToEven);
                previous += cycles;
                expected[(block * 16) + step] = offset;
                offset += cycles * 4;
            }
        }

        expected[DataBytes] = offset;
        long blockCycles = (long)(0x007E * 32 + 28) + (0x0081 * 32 + 28) + (30L * ((0x007F * 32) + 28));

        var bench = new Bench(TimingTableMedia(table, readTicks: 999_999));
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);
        long Instant(int byteOffset) => index + (long)byteOffset * Floppy.ByteTicks;
        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;
        long dataStart = Instant(dataMark + 1);

        bench.ReadSector(3, at);

        Check(offset == blockCycles * 4
              && bench.Fdc.DataByteInstant(0) == dataStart
              && bench.Fdc.DataByteInstant(15) == dataStart + expected[15]
              && bench.Fdc.DataByteInstant(16) == dataStart + expected[16]
              && bench.Fdc.DataByteInstant(511) == dataStart + expected[511]
              && bench.Fdc.DataByteInstant(512) == dataStart + offset,
            "the table's 32 blocks tile the 512-byte payload and beat the 999 999-tick ReadTime — byte 0, 15, 16, 511 and the CRC start",
            $"total {offset:N0} ticks = {blockCycles:N0} FDC cycles × 4; block 0 ends at {expected[16]:N0}, block 1 at {expected[32]:N0}");

        int wrong = -1;
        byte wrongValue = 0;
        for (int k = 0; k < DataBytes; k++)
        {
            long instant = bench.Fdc.DataByteInstant(k) + 64;
            bench.Run(instant);
            byte served = (byte)bench.Read(Floppy.DataRegister);
            if (wrong < 0 && served != DiskLayout.Payload(3, k))
            {
                wrong = k;
                wrongValue = served;
            }
        }

        Check(wrong < 0,
            "each of the 512 bytes is served at its own table instant, in order",
            wrong < 0 ? "512 data bytes" : $"byte {wrong}: got ${wrongValue:X2}");

        long crcStart = dataStart + offset;
        long end = crcStart + (2L * Floppy.ByteTicks) + Floppy.CompletionDelayTicks;
        bench.Run(end - 1);
        bool busyBefore = bench.Fdc.Running;
        bench.Run(end);
        byte status = (byte)bench.Fdc.Status(end + 1);

        Check(busyBefore && !bench.Fdc.Running,
            "the command ends after the table's span, the two CRC bytes and 24 µs",
            $"CRC at {crcStart:N0}, BUSY at {end - 1:N0}, ended at {end:N0}");
        Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound | FdcStatus.LostData)) == 0,
            "and the read is clean: no CRC error, no record-not-found, no LOST bit",
            $"status = ${status:X2}");

        // A sector write clears the written sector's table and variable flag; an untouched sector keeps its table.
        var rewritten = TimingTableMedia(table, readTicks: 0);
        var beforeWrite = rewritten.GetTrack(0, 0)!;
        var keptBefore = beforeWrite.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4);
        int windowStart = DiskLayout.SectorOffset(3) + DiskLayout.WindowOffsetInSector;
        var originalTrack = DiskLayout.StandardTrack(0, 0);
        var window = new byte[DiskLayout.WindowBytes];
        for (int k = 0; k < window.Length; k++)
        {
            window[k] = originalTrack[windowStart + k];
        }

        rewritten.Replace(0, 0, windowStart, window, DiskLayout.WindowBytes);
        var afterWrite = rewritten.GetTrack(0, 0)!;
        var writtenBlock = afterWrite.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 3);
        var keptBlock = afterWrite.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4);
        Check(writtenBlock.Timing is null && !writtenBlock.Flags.HasFlag(BlockFlags.VariableTime)
              && keptBlock.Timing is { Length: 32 } && keptBlock.Flags.HasFlag(BlockFlags.VariableTime)
              && keptBefore.Timing is { Length: 32 },
            "a sector write clears the written sector's timing table and flag; an untouched sector keeps its 32 values",
            $"written Timing null = {writtenBlock.Timing is null}, kept Timing = {keptBlock.Timing?.Length ?? 0}");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. The next command: its search starts a revolution on, from the same cadence arithmetic.
    // =========================================================================================
    static void NextCommandStartsOnTheCadence()
    {
        Console.WriteLine("The next command — the search's start moves with the cadence, a revolution on");

        var bench = new Bench(LongMedia());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);
        long Instant(int offset) => index + (long)offset * Revolution / LongBytes;
        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;

        bench.ReadSector(3, at);
        long firstEnd = Instant(dataMark + 1 + Floppy.SectorTransferBytes) + Floppy.CompletionDelayTicks;
        bench.Run(firstEnd);

        // The head is past sector 3's data by then, so the search wraps: the next data byte is a
        // revolution on, and it sits on the *cadence's* instant of that byte.
        bench.ReadSector(3, firstEnd);
        long expected = Instant(dataMark + 1) + Revolution;
        Check(bench.Fdc.DataRequest(expected) && !bench.Fdc.DataRequest(expected - 1),
            "a second Read Sector starts on the byte's cadence instant, one revolution on",
            $"DRQ at {expected:N0} = byte {dataMark + 1:N0} of the second revolution");

        Console.WriteLine();
    }

    // =========================================================================================
    // B2. The byte's own boundary, and the bit the guest reads (#303).
    //
    // §B takes each byte 64 ticks into its window, which is where the two forms of
    // `Floppy.TransferIndex` agree: the drift between them is inside one byte, so a sample a sixth of
    // a byte late is answered by the byte it belongs to either way. The head reaches a byte at its
    // boundary, and that instant is the one the DMA is clocked with (`DataByteInstant` feeds
    // `TakeDataByte`), so the boundary is where the pair has to be exact. It was not: the old form
    // took `(now − transferStart) × Length / RevolutionTicks` while `ByteInstant` had already floored
    // `offset × RevolutionTicks / Length`, and on a 6 283-byte track 363 of a sector's 514 boundaries
    // answered a neighbouring index — the DMA took some bytes twice and skipped others, and the chip's
    // own `LOST` bit latched. EmuTOS reads LOST as `EDRVNR` (`bios/floppy.c`'s `decode_error`), which
    // is the desktop's *"Drive A: is not responding"* on a disk the machine had just mounted.
    // =========================================================================================
    static void TheByteBoundaryAndTheLostBit()
    {
        Console.WriteLine("The boundary — each byte answered at its own instant, and no LOST bit after the sector");

        const int sector = 3;
        var bench = new Bench(LongMedia());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);
        long Instant(int offset) => index + (long)offset * Revolution / LongBytes;
        int dataMark = DiskLayout.SectorOffset(sector) + DiskLayout.DataMarkOffsetInSector;

        bench.ReadSector(sector, at);

        int misplaced = -1;
        byte misplacedValue = 0;
        for (int k = 0; k < DataBytes; k++)
        {
            long boundary = Instant(dataMark + 1 + k);
            bench.Run(boundary);
            byte served = (byte)bench.Read(Floppy.DataRegister);
            if (misplaced < 0 && served != DiskLayout.Payload(sector, k))
            {
                misplaced = k;
                misplacedValue = served;
            }
        }

        Check(misplaced < 0,
            "the register answers a sector's byte at that byte's own boundary — all 512 of them, in order",
            misplaced < 0
                ? "512 boundaries, 6 283 bytes a revolution"
                : $"byte {misplaced}: got ${misplacedValue:X2}, the track's byte {DiskLayout.Payload(sector, misplaced):X2}");

        bench.Run(Instant(dataMark + 1 + Floppy.SectorTransferBytes) + Floppy.CompletionDelayTicks);
        byte status = (byte)bench.Fdc.Status(bench.Now + 1);

        Check((status & FdcStatus.LostData) == 0,
            "and the status the guest reads after it has no LOST bit — `decode_error()` reads that as EDRVNR",
            $"status = ${status:X2}");

        Check((status & FdcStatus.CrcError) == 0 && !bench.Fdc.Running,
            "the sector ends clean: BUSY and CRC both clear, the bytes it delivered are the media's",
            $"status = ${status:X2}, Running = {bench.Fdc.Running}");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. The write path's clock is the part's: 543 744 ticks, 6 250 bytes a revolution — and the span
    //    the gate covers in them is the *track's* (ruled 2026-11-28, #129: §5.1 step 2's ceil).
    // =========================================================================================
    static void WriteKeepsThePartClock()
    {
        Console.WriteLine("The write — the gate's clock and Write Track's count are the part's; the span is the head's");

        var nominal = new Bench(DiskMedia.Formatted());
        long at = nominal.SpinUp();
        var nominalWindow = nominal.Drive.WindowOf(3, nominal.Drive.NextInstantOf(WindowStart(3), at));
        Check(nominalWindow is { } nw && nw.EndTick - nw.StartTick == 543_744 && nw.End - nw.Start == 531,
            "on the ST's track a Write Sector's gate covers 531 bytes in 543 744 ticks",
            "531 × 1 024 = 543 744 ticks = 16.992 ms");

        var stretched = new Bench(LongMedia());
        long longAt = stretched.SpinUp();
        long cadenceGate = stretched.Drive.IndexAt(longAt) + (long)WindowStart(3) * Revolution / LongBytes;
        var longWindow = stretched.Drive.WindowOf(3, cadenceGate);

        // The ruling (2026-11-28, #129, §5.1 step 2): the gate is a time window, so its 543 744 ticks
        // are the part's on any track, and the span those ticks cover is the head's — ceil(531 × L / 6250).
        long scaled = ((long)DiskLayout.WindowBytes * LongBytes + DiskLayout.TrackBytes - 1) / DiskLayout.TrackBytes;
        Check(longWindow is { } lw && lw.EndTick - lw.StartTick == 543_744 && lw.Length == scaled,
            "on a 6 283-byte track the same 543 744 ticks cover 534 bytes, and the window is those bytes",
            $"{DiskLayout.WindowBytes} × 1 024 = 543 744 ticks = 16.992 ms; the head passes {543_744 / (Revolution / (double)LongBytes):F3} cells in them, so ceil({DiskLayout.WindowBytes} × {LongBytes:N0} / {DiskLayout.TrackBytes:N0}) = {scaled}");

        Check(Floppy.RevolutionTicks / Floppy.ByteTicks == 6_250,
            "Write Track still lays 6 250 bytes down a revolution — its own oscillator, not the track's count",
            $"6 400 000 ÷ 1 024 = {Floppy.RevolutionTicks / Floppy.ByteTicks} bytes, whatever the source carries");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. The nominal track is exact by construction: the cadence formula *is* 1 024 there.
    // =========================================================================================
    static void NominalTrackIsExact()
    {
        Console.WriteLine("The nominal track — the cadence formula collapses to 32 µs, exactly");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);
        int[] offsets = [0, 1, WindowStart(3), DiskLayout.SectorOffset(9) + 610, NominalBytes - 1];
        int diverged = offsets.FirstOrDefault(
            offset => index + (long)offset * Revolution / NominalBytes != index + (long)offset * Floppy.ByteTicks,
            -1);
        Check(diverged < 0,
            "byte for byte, the track's cadence and the nominal clock are the same instant on 6 250 bytes",
            diverged < 0
                ? $"{string.Join(", ", offsets)} — every one equal to index + offset × 1 024"
                : $"offset {diverged} diverges");

        Check(index + (long)NominalBytes * Revolution / NominalBytes == index + Revolution,
            "and the last byte of the track is one revolution from the index, with no residue",
            $"{NominalBytes:N0} × 1 024 = {Revolution:N0} ticks");

        Console.WriteLine();
    }

    // =========================================================================================
    // F. The drive's own pair: NextInstantOf and BytePosition, inverses at the track's cadence.
    // =========================================================================================
    static void TheDrivePair()
    {
        Console.WriteLine("The drive's pair — NextInstantOf and BytePosition, inverses on a 6 283-byte track");

        var bench = new Bench(LongMedia());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);

        // The design's formula, recomputed here — never `Drive.NextInstantOf`, which is the thing tested.
        long Instant(int offset) => index + (long)offset * Revolution / LongBytes;
        long Nominal(int offset) => index + (long)offset * Floppy.ByteTicks;

        // Every offset of the track. The instant a byte begins is the boundary the integer division
        // truncates (one tick is 31.25 ns of a 31.83 µs byte), so the pair is read at the instant and
        // one tick in: the first says "the previous byte, to within a tick", the second is exact.
        int worst = 0;
        int truncated = 0;
        int inexact = 0;
        for (int offset = 0; offset < LongBytes; offset++)
        {
            long instant = bench.Drive.NextInstantOf(offset, at);
            int reading = bench.Drive.BytePosition(instant);
            truncated += reading == offset ? 0 : 1;
            worst = Math.Max(worst, Math.Abs(offset - reading));
            inexact += bench.Drive.BytePosition(instant + 1) == offset ? 0 : 1;
        }

        Check(worst <= 1,
            "the drive's position at the instant NextInstantOf names is that byte, to the tick it truncates",
            $"{LongBytes:N0} offsets; the worst reading is {worst} byte{(worst == 1 ? string.Empty : "s")} out, on {truncated:N0} of them — 1 tick = 31.25 ns of a 31.83 µs byte");
        Check(inexact == 0,
            "and one tick in, the pair is exact for every offset of the track",
            $"{inexact} of {LongBytes:N0} offsets disagree; 7 164 ticks (7 bytes) was the answer before #129");

        // The defect, in the drive's own numbers: what the flat 1 024 answered against this arithmetic.
        long gateLate = Nominal(WindowStart(3)) - Instant(WindowStart(3));
        long byteLate = Nominal(5_582) - Instant(5_582);
        Check(gateLate == 7_164 && byteLate == 30_022,
            "the flat 1 024 put sector 3's gate 7 164 ticks late and offset 5 582's byte 30 022",
            $"{gateLate:N0} ticks = {gateLate / 32_000.0:F3} ms at offset {WindowStart(3):N0}; {byteLate:N0} ticks = {byteLate / 32_000.0:F3} ms at 5 582 — #129's measurement");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. The gate: a Write Sector on a 6 283-byte track opens on the byte's cadence instant.
    // =========================================================================================
    static void TheGateOpensOnTheCadence()
    {
        Console.WriteLine("The gate — a Write Sector opens on the byte's cadence instant, through the drive and the part");

        var bench = new Bench(LongMedia());
        long at = bench.SpinUp();
        long index = bench.Drive.IndexAt(at);

        long Instant(int offset) => index + (long)offset * Revolution / LongBytes;
        long gate = Instant(WindowStart(3));
        long nominalGate = index + (long)WindowStart(3) * Floppy.ByteTicks;

        var window = bench.Drive.WindowOf(3, gate);
        Check(window is { } w && w.StartTick == gate && w.Start == WindowStart(3),
            "the drive's window opens on the byte's cadence instant, not the nominal one",
            window is { } v
                ? $"StartTick {v.StartTick:N0} = byte {WindowStart(3):N0}; the nominal clock says {nominalGate:N0}, {nominalGate - gate:N0} ticks later"
                : "no window");

        // A real Write Sector, then the one thing it exposes of its own StartTick: the erase coil's
        // leading edge, 500 µs after WG asserts (§5.1 step 4). The data field is fed on the chip's
        // byte clock and the command ends on the part's, as the write path is.
        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;
        long dataStart = Instant(dataMark + 1);
        bench.Select(at);
        bench.Command(3, 0xA8, at);
        bench.Feed(dataStart, k => DiskLayout.Payload(3, k));
        long end = dataStart + (long)Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        bench.Run(end + 1);
        byte status = (byte)bench.Fdc.Status(end + 1);

        Check((status & FdcStatus.WriteProtected) == 0 && bench.Media.Version == 1,
            "the write lands on the 6 283-byte track and the version bumps",
            $"status = ${status:X2}, Version = {bench.Media.Version}, end at tick {end:N0}");

        long eraseOn = gate + DiskDrive.EraseOnTicks;
        Check(!bench.Drive.Snapshot(eraseOn - 1).EraseGate && bench.Drive.Snapshot(eraseOn).EraseGate,
            "the gate opens on that instant: the erase coil is off one tick before it and on at it",
            $"{DiskDrive.EraseOnTicks} ticks = 500 µs after tick {gate:N0}; the nominal gate {nominalGate:N0} is {nominalGate - gate:N0} ticks later, where the coil would still be off");

        // The span the ruling gave the gate (2026-11-28, §5.1 step 2): the content the part supplies is
        // still its 531 bytes at the sector's own offsets, and the media marks the *covered* range's ends
        // as splice — the three cells past the sector's field are the write current's tail, not old data.
        var map = bench.Media.GetTrack(0, 0)!;
        int firstData = dataMark + 1;
        int wrongByte = -1;
        for (int k = 0; k < DataBytes; k++)
        {
            if (map.ByteAt(firstData + k) != DiskLayout.Payload(3, k))
            {
                wrongByte = k;
                break;
            }
        }

        Check(wrongByte < 0,
            "the 512 bytes land at the sector's own offsets, inside the wider span",
            wrongByte < 0
                ? $"bytes {firstData:N0}…{firstData + DataBytes - 1:N0} of {LongBytes:N0}"
                : $"byte {wrongByte}: got ${map.ByteAt(firstData + wrongByte):X2}");

        int covered = (int)(((long)DiskLayout.WindowBytes * LongBytes + DiskLayout.TrackBytes - 1) / DiskLayout.TrackBytes);
        int coveredEnd = WindowStart(3) + covered - 1;
        int fieldEnd = map.WindowOf(3) is { } field ? field.End - 1 : -1;
        Check(IsSpliceAt(map, WindowStart(3)) && IsSpliceAt(map, coveredEnd) && !IsSpliceAt(map, fieldEnd),
            "the media marks the gate's covered range: splice at both ends, and none where the sector's field ends",
            $"splice at {WindowStart(3):N0} and {coveredEnd:N0}; the sector's own field still ends at {fieldEnd:N0}, its 531 bytes unchanged");

        Console.WriteLine();
    }

    /// <summary>Whether the media marks <paramref name="offset"/> as one end of a write's splice.</summary>
    static bool IsSpliceAt(TrackMap map, int offset) =>
        map.Blocks.Any(block => block.Start == offset && (block.Flags & BlockFlags.WriteSplice) != 0);

    // =========================================================================================
    // The fixtures.
    // =========================================================================================

    /// <summary>The offset a Write Sector's gate opens on: sector 3's gap-2 preamble, first byte.</summary>
    static int WindowStart(int sector) => DiskLayout.SectorOffset(sector) + DiskLayout.WindowOffsetInSector;

    /// <summary>The standard 6 250-byte track with sector 3's data block carrying a declared read time.</summary>
    static DiskMedia TimedMedia(int sectorReadTicks)
    {
        var bytes = new byte[NominalBytes];
        DiskLayout.StandardTrack(0, 0).CopyTo(bytes, 0);
        var blocks = DiskLayout.Describe(bytes)
            .Select(block => block.Kind == BlockKind.Data && block.Sector == 3
                ? block with { ReadTicks = sectorReadTicks }
                : block.Kind == BlockKind.Data && block.Sector == 4
                    ? block with { ReadTicks = sectorReadTicks - 1_000 }
                    : block)
            .ToImmutableArray();

        var media = new DiskMedia(length: NominalBytes);
        media.SetTrack(new TrackMap(0, 0, NominalBytes, bytes.ToImmutableArray(), blocks, media.Version));
        return media;
    }

    /// <summary>The standard 6 250-byte track with sectors 3 and 4 carrying a revision-2 timing table.</summary>
    static DiskMedia TimingTableMedia(ushort[] table, int readTicks)
    {
        var bytes = new byte[NominalBytes];
        DiskLayout.StandardTrack(0, 0).CopyTo(bytes, 0);
        var blocks = DiskLayout.Describe(bytes)
            .Select(block => block.Kind == BlockKind.Data && block.Sector is 3 or 4
                ? block with
                {
                    ReadTicks = readTicks,
                    Flags = block.Flags | BlockFlags.VariableTime,
                    Timing = table.ToImmutableArray()
                }
                : block)
            .ToImmutableArray();

        var media = new DiskMedia(length: NominalBytes);
        media.SetTrack(new TrackMap(0, 0, NominalBytes, bytes.ToImmutableArray(), blocks, media.Version));
        return media;
    }

    /// <summary>
    /// A preserved track: the standard 6 250 bytes with 33 of <c>$4E</c> appended, so every ID and
    /// data offset is unchanged and only the track gap stretches.
    /// </summary>
    static DiskMedia LongMedia()
    {
        var bytes = new byte[LongBytes];
        DiskLayout.StandardTrack(0, 0).CopyTo(bytes, 0);
        Array.Fill(bytes, DiskLayout.Gap, NominalBytes, LongBytes - NominalBytes);

        var media = new DiskMedia(length: LongBytes);
        media.SetTrack(new TrackMap(0, 0, LongBytes, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), media.Version));
        return media;
    }

    /// <summary>The bench the disk checks share: the real drive, #121's controller, the engine's grid.</summary>
    sealed class Bench
    {
        long _cursor;

        public Bench(DiskMedia media)
        {
            Media = media;
            Drive = new DiskDrive(DriveProfile.Standard, media);
            Fdc = new Floppy(Engine, TheST.Machine.Machine.DiskId, Drive);
            Engine.Add(Fdc);
            Fdc.Launch();
        }

        public Engine Engine { get; } = new();

        public DiskMedia Media { get; }

        public DiskDrive Drive { get; }

        public Floppy Fdc { get; }

        public long Now => Math.Max(Engine.MachineTime, _cursor);

        public void Run(long until)
        {
            _cursor = Math.Max(_cursor, until);
            Engine.Run(until);
        }

        public long SpinUp()
        {
            Drive.Motor(0, true);
            Run(DiskDrive.ReadyTicks);
            return Now;
        }

        public ushort Read(int register) => Access(register, 0, false, Now);

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        /// <summary>Select the drive, side 0 and double density — the board's levels, not the chip's.</summary>
        public void Select(long at)
        {
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
        }

        /// <summary>The track and sector registers, then the command — the order software writes them.</summary>
        public void Command(int sector, ushort command, long at, int track = 0)
        {
            Write(Floppy.TrackRegisterIndex, (ushort)track, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);
            Write(Floppy.CommandRegister, command, at);
        }

        /// <summary>
        /// The 512 bytes a Write Sector takes, one per byte time at this track's cadence, the way the
        /// DMA drives it — 64 ticks into the byte, so the write lands inside the byte the chip is on.
        /// </summary>
        public void Feed(long dataStart, Func<int, byte> byteAt)
        {
            for (int index = 0; index < DataBytes; index++)
            {
                long instant = dataStart + (long)index * Revolution / LongBytes + 64;
                Run(instant);
                Write(Floppy.DataRegister, byteAt(index), instant);
            }
        }

        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        /// <summary>A Read Sector from the registers, dated at <paramref name="at"/>.</summary>
        public void ReadSector(int sector, long at)
        {
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
            Write(Floppy.TrackRegisterIndex, 0, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);
            Write(Floppy.CommandRegister, 0x88, at);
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
