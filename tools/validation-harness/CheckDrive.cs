using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-drive</c> — #122's witness: the drive and the media behind #121's controller.
///
/// <para>
/// <b>The media is the literal, the drive is the real one.</b> The track a synthetic image carries is
/// <see cref="DiskLayout.StandardTrack"/> (9 × 614 + 60 + 664, built from the datasheet's marks and
/// the CRC); the drive is <see cref="DiskDrive"/>; the controller is #121's <see cref="Floppy"/>. That
/// is the design's own seam test — "the snapshot's <c>BytePosition</c> equals the FDC's byte position
/// at the same tick" (<c>design/disk-drive-model.md</c> §9) — and it is why this check is not a second
/// double: #121's double still drives <c>check-fdc</c>, and this one drives the same chip from the
/// media.
/// </para>
///
/// <para>
/// <b>Hatari, as an oracle and not an authority.</b> Reading the vendored <c>hatari/src/fdc.c</c> (a
/// read of the source, not a run of it): its index is gated on <c>MOTOR ON</c> plus a disk inserted
/// (<c>FDC_IndexPulse_CheckUpdate</c>), as this drive's is, and it spends six index pulses to reach
/// speed and nine to let the motor drop (<c>FDC_DELAY_IP_SPIN_UP</c>/<c>FDC_DELAY_IP_MOTOR_OFF</c>) —
/// the same six and nine #121's chip waits. Three things diverge, and each has a verdict:
/// (1) the <b>index phase at motor start is random</b> in Hatari (<c>FDC_IndexPulse_Init</c>:
/// <c>Hatari_rand() % FdcCyclesPerRev</c>, on the grounds that "we don't know how much the floppy
/// rotated"), where this drive puts the first index exactly at <c>MOTOR ON + 480 ms</c> — a digest has
/// no random source (G1/G2) and the design's period is nominal with the jitter at 0 (A11), and nothing
/// can observe an absolute phase: software times index-to-index intervals;
/// (2) Hatari has <b>no drive-level READY</b> (the drive is up after six index pulses, 1.2 s at
/// 300 rpm) where the TEAC's is 505 ms — unobservable, because no ST pin carries READY and the chip's
/// own six-revolution wait still exists (#121's <c>SpinUpRevolutions</c>);
/// (3) the <b>search window</b>, five index pulses against the datasheet's four, is #121's divergence
/// and this drive does not re-decide it. Hatari's standard track is also 6 268 bytes
/// (<c>FDC_TRACK_BYTES_STANDARD</c>) where the ST's 6 250 closes exactly at 32 µs a byte — that is the
/// controller's constant, and #128 is where its byte clock is measured.
/// </para>
/// </summary>
internal static class DriveChecks
{
    const int TrackBytes = DiskLayout.TrackBytes;
    const int DataBytes = DiskLayout.DataBytes;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-drive — #122: the drive and the media, driven by #121's controller");
        Console.WriteLine();

        Layout();
        Capabilities();
        Seam();
        Spindle();
        Carriage();
        NoDisk();
        DiskWithoutImage();
        SectorWrite();
        WriteProtectTab();
        BeyondDocumentedDrive();
        RawWrite();
        SnapshotFields();
        Determinism();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "drive PASS" : $"drive FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // A. The layout: 6 250 bytes, nine sectors, and the blocks read off the bytes.
    // =========================================================================================
    static void Layout()
    {
        Console.WriteLine("The layout — 9 × 614 + 60 + 664 = 6 250 bytes, and the blocks read off them");

        var bytes = DiskLayout.StandardTrack(0, 0);
        int geometry = DiskLayout.IndexGapBytes + DiskLayout.SectorsPerTrack * DiskLayout.SectorBytes + DiskLayout.TrackGapBytes;
        Check(bytes.Length == TrackBytes, "a standard track is 6 250 bytes", $"Length = {bytes.Length} bytes");
        Check(geometry == TrackBytes, "9 × 614 + 60 + 664 closes exactly",
            $"60 + 9 × 614 + 664 = {geometry} bytes");

        var map = new TrackMap(0, 0, bytes.Length, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), 0);
        Check(map.SectorCount == 9, "the description finds nine sectors", $"SectorCount = {map.SectorCount}");
        Check(!map.IsBlank, "and the track is formatted");

        var window = map.WindowOf(3);
        int expectedStart = DiskLayout.SectorOffset(3) + DiskLayout.WindowOffsetInSector;
        Check(window is { } w && w.Start == expectedStart && w.End - w.Start == 531,
            "sector 3's write window is the 531 bytes from its gap-2 preamble to the first gap-3 byte",
            window is { } value
                ? $"[{value.Start}, {value.End}) = {value.End - value.Start} bytes, 543 744 ticks"
                : "no window");

        var blank = new byte[TrackBytes];
        Array.Fill(blank, DiskLayout.Gap);
        var blankMap = new TrackMap(0, 0, blank.Length, blank.ToImmutableArray(), DiskLayout.Describe(blank), 0);
        Check(blankMap.IsBlank, "an unformatted track carries no ID field", $"SectorCount = {blankMap.SectorCount}");

        Check(DiskLayout.RevolutionTicks == Floppy.RevolutionTicks && DiskLayout.ByteTicks == Floppy.ByteTicks,
            "the drive's byte and revolution agree with the controller's, one source of truth per number",
            $"1 024 ticks a byte, 6 400 000 a revolution; 6 250 × 1 024 = {6_250L * DiskLayout.ByteTicks}");

        var ten = DiskLayout.StandardTrack(0, 0, sectors: 10);
        var tenMap = new TrackMap(0, 0, ten.Length, ten.ToImmutableArray(), DiskLayout.Describe(ten), 0);
        Check(tenMap.SectorCount == 10, "a track with ten sectors reports ten — the map is not a 9-sector constant",
            $"SectorCount = {tenMap.SectorCount} on {ten.Length} bytes");

        // The CRC the media carries is the controller's: the two implementations must agree byte for byte.
        int idam = DiskLayout.SectorOffset(1) + 15;
        ushort stored = (ushort)((bytes[idam + 5] << 8) | bytes[idam + 6]);
        Check(DiskLayout.Crc16(bytes.AsSpan(idam - 3, 8)) == stored,
            "the ID field's CRC is CRC-16/CCITT over the three sync bytes and the mark", $"CRC = ${stored:X4}");

        Console.WriteLine();
    }

    // =========================================================================================
    // B. The two capabilities: what the machine reads, what it writes, and the gap between them.
    // =========================================================================================
    static void Capabilities()
    {
        Console.WriteLine("The two capabilities — the read set, the two write scopes, and the asymmetry");

        var profile = DriveProfile.Standard;
        MediaFeature read = MediaFeature.LongTrack | MediaFeature.FuzzyBits | MediaFeature.NoFlux
            | MediaFeature.HalfTrack | MediaFeature.DuplicateIds | MediaFeature.BadCrc
            | MediaFeature.DeletedDam | MediaFeature.Overlap | MediaFeature.LongSector;
        Check(profile.Read.Features == read
            && profile.Read.MaxTrackLength == 7_368
            && profile.Read.MinCellTicks == 869
            && profile.Read.MaxCellTicks == 1_024,
            "the read set is the nine features an image may present, up to a 7 368-byte track",
            "27.14 µs to 32 µs a cell; 12 × 614 bytes a revolution");

        Check(profile.Write.Standard == (MediaFeature.DeletedDam | MediaFeature.Overlap)
            && profile.Write.TrackLength == 6_250
            && profile.Write.StandardMaxSectors == 9
            && profile.Write.RawMaxSectors == 11
            && profile.Write.StandardMinGapBytes == 12
            && profile.Write.RawMinGapBytes == 3,
            "the standard write scope is a deleted DAM and an overlap, 9 sectors at a 12-byte gap",
            "the raw scope reaches 11 sectors at a 3-byte gap");

        Check(!profile.CanWrite(WriteScope.Standard, MediaFeature.DuplicateIds)
            && profile.CanWrite(WriteScope.Raw, MediaFeature.DuplicateIds),
            "a Write Sector cannot make a duplicate ID; a raw Write Track can",
            "the standard path's limit, not the drive's");
        Check(profile.NotWritable == (MediaFeature.LongTrack | MediaFeature.FuzzyBits | MediaFeature.NoFlux
                | MediaFeature.HalfTrack | MediaFeature.DensityChange),
            "and five features no write path can create — the copy protection in one line",
            "long track, fuzzy bits, no flux, half track, density change");

        var media = DiskMedia.Formatted();
        Check(media.Descriptor.Sides == 2 && media.Descriptor.Length == 6_250 && !media.Descriptor.Blank,
            "the media descriptor carries the geometry a view scales",
            $"{media.Descriptor.TrackCount} tracks × {media.Descriptor.Sides} sides, {media.Descriptor.Length} bytes");

        Console.WriteLine();
    }

    // =========================================================================================
    // C. The seam: the real drive behind #121's controller. §9's coupling row.
    // =========================================================================================
    static void Seam()
    {
        Console.WriteLine("The seam — a Read Sector through the real drive, and the byte position it agrees on");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var read = bench.ReadSector(3, at);

        // The bytes are taken as the head passes them, one byte time apart — the way software takes a
        // sector. A register read after BUSY falls answers the last byte, which is the datasheet's rule
        // and a useless witness, so the samples come first and the command's end is asserted after them.
        int dataMark = DiskLayout.SectorOffset(3) + DiskLayout.DataMarkOffsetInSector;
        var served = new byte[DataBytes];
        int wrongByte = -1;
        int wrongPosition = -1;
        int wrongSample = -1;
        for (int index = 0; index < DataBytes; index++)
        {
            long instant = read.DataStart + index * Floppy.ByteTicks + 64;
            bench.Run(instant);
            served[index] = (byte)bench.Read(Floppy.DataRegister);
            if (wrongByte < 0 && served[index] != DiskLayout.Payload(3, index))
            {
                wrongByte = index;
            }

            int position = bench.Drive.Snapshot(instant).BytePosition;
            if (wrongPosition < 0 && position != dataMark + 1 + index)
            {
                wrongPosition = position;
                wrongSample = index;
            }
        }

        bench.Run(read.Completion + 1);
        byte status = (byte)bench.Fdc.Status(read.Completion + 1);
        Check(wrongByte < 0, "512 bytes come out of the data register, the sector's own, in order",
            wrongByte < 0 ? "512 data bytes" : $"byte {wrongByte}: got ${served[wrongByte]:X2}");
        Check(bench.Fdc.Interrupts == 1, "one INTRQ edge for one sector", $"Interrupts = {bench.Fdc.Interrupts}");
        Check(!bench.Fdc.Running, "the command ends");
        Check((status & FdcStatus.CrcError) == 0, "no CRC error — the media's CRC is the controller's", $"status = ${status:X2}");
        Check((status & FdcStatus.RecordNotFound) == 0, "no record-not-found");
        Check(wrongPosition < 0,
            "the drive's BytePosition is the controller's byte position at the same tick (the seam row)",
            wrongPosition < 0
                ? $"byte {dataMark + 1 + DataBytes - 1} at the last sample, 6 250 bytes a revolution"
                : $"sample {wrongSample}: the drive says {wrongPosition}, the controller is at {dataMark + 1 + wrongSample}");

        // And the byte the drive reads at its own position is the byte the controller just served.
        int mismatch = 0;
        for (int index = 0; index < DataBytes; index += 97)
        {
            long instant = read.DataStart + index * Floppy.ByteTicks + 64;
            var snapshot = bench.Drive.Snapshot(instant);
            if (bench.Drive.TrackByte(snapshot.BytePosition) != DiskLayout.Payload(3, index))
            {
                mismatch++;
            }
        }

        Check(mismatch == 0, "TrackByte(BytePosition) is the byte the controller served", $"{DataBytes / 97 + 1} samples");

        Console.WriteLine();
    }

    // =========================================================================================
    // D. The spindle: 480 ms to speed, 505 ms READY, a linear ramp, and no index without a motor.
    // =========================================================================================
    static void Spindle()
    {
        Console.WriteLine("The spindle — 480 ms to rated speed, 505 ms READY, no index before either");

        var drive = new DiskDrive(DriveProfile.Standard, DiskMedia.Formatted());
        Check(drive.IndexAt(0) == -1 && drive.IndexAt(DiskDrive.SpinToSpeedTicks - 1) == -1,
            "the motor off means no index at any tick");

        drive.Motor(0, true);
        Check(drive.IndexAt(DiskDrive.SpinToSpeedTicks - 1) == -1,
            "no index one tick before 480 ms", $"{DiskDrive.SpinToSpeedTicks - 1} ticks");
        Check(drive.IndexAt(DiskDrive.SpinToSpeedTicks) == DiskDrive.SpinToSpeedTicks,
            "the first index at 480 ms — the rotor has reached rated speed",
            $"{DiskDrive.SpinToSpeedTicks} ticks = 480 ms");
        Check(drive.IndexAt(DiskDrive.SpinToSpeedTicks + 6_400_000) == DiskDrive.SpinToSpeedTicks + 6_400_000,
            "and the next a revolution later", "6 400 000 ticks = 200 ms");

        Check(!drive.Ready(DiskDrive.ReadyTicks - 1), "READY is false one tick before 505 ms");
        Check(drive.Ready(DiskDrive.ReadyTicks), "READY at 505 ms", $"{DiskDrive.ReadyTicks} ticks = 505 ms");
        Check(drive.Rpm(0) == 0 && drive.Rpm(DiskDrive.SpinToSpeedTicks / 2) == 150
            && drive.Rpm(DiskDrive.SpinToSpeedTicks) == 300,
            "the ramp is linear: 0, 150 and 300 rpm at 0, 240 and 480 ms",
            $"{drive.Rpm(DiskDrive.SpinToSpeedTicks / 2)} rpm at 240 ms");

        Check(drive.Index(DiskDrive.SpinToSpeedTicks + 1) && !drive.Index(DiskDrive.SpinToSpeedTicks + DiskDrive.IndexPulseTicks),
            "IP is a 1.5 ms level after each leading edge", $"1.5 ms = {DiskDrive.IndexPulseTicks} ticks");

        drive.Motor(DiskDrive.ReadyTicks, false);
        Check(drive.IndexAt(DiskDrive.ReadyTicks + 6_400_000) == -1, "stopping the motor stops the index");
        Check(!drive.Ready(DiskDrive.ReadyTicks + 1), "and READY falls with it");

        // #305/#306 — the pin's latch and the spindle are two facts, and both of the tickets' symptoms are
        // drawn from the second: `drive-views.drives[].motorOn` (the bar's lamp) and `DriveSoundDetector`'s
        // `motor-on` edge (the spindle's loop). `MO` is the chip's pin and it is asserted whatever is in the
        // drive, on the chip's own clock (EmuTOS's note about its probe: "the attempt to detect it will
        // leave the motor line on"); the drive's rotor is that pin **and** the board's select, which is what
        // makes EmuTOS's five-second deselect visible and what gives a disk-less boot a sound.
        var empty = new Bench();
        long onAt = empty.Now;
        empty.Write(Floppy.CommandRegister, 0x0B, onAt);            // Restore, h = 1: the motor-on
        long idleAt = onAt + 40_000;
        empty.Run(idleAt);
        byte status = (byte)empty.Fdc.Status(idleAt);
        Check(!empty.Drive.Snapshot(idleAt).MotorOn && (status & FdcStatus.MotorOn) != 0,
            "the pin is up and this drive is not selected — the spindle turns nothing and its lamp is dark",
            $"MotorOn {empty.Drive.Snapshot(idleAt).MotorOn}, status ${status:X2} at {idleAt}");

        empty.Fdc.SelectDrive(idleAt, true);
        Check(empty.Drive.Snapshot(idleAt + 1).MotorOn,
            "selected, the same line is the spindle — an empty drive's mechanism runs, and the sound has its edge",
            $"MotorOn {empty.Drive.Snapshot(idleAt + 1).MotorOn} one tick after the select");
        Check((empty.Fdc.Status(idleAt + 1) & FdcStatus.MotorOn) != 0,
            "and the status byte's MOTORON is still the pin — the guest's own answer, untouched by the select",
            $"status ${empty.Fdc.Status(idleAt + 1):X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // E. The carriage: 0–81, both stops, the settle, the seek arithmetic.
    // =========================================================================================
    static void Carriage()
    {
        Console.WriteLine("The carriage — 81 reachable tracks, the stops, the 15 ms settle");

        var drive = new DiskDrive(DriveProfile.Standard, DiskMedia.Formatted());
        Check(drive.Track0, "the head starts at track 0 and TR00 is true", "TR00");
        Check(drive.MaxTrack == 81, "the class reaches track 81", $"MaxTrack = {drive.MaxTrack}");

        drive.Direction(0, true);
        drive.Step(0);
        Check(drive.Track == 0 && drive.Steps == 0, "a step-out at TR00 is ignored — the mechanical stop");

        drive.Direction(0, false);
        long tick = 0;
        for (int step = 0; step < 81; step++)
        {
            tick += 96_000;                      // the FDC's 3 ms step rate
            drive.Step(tick);
        }

        Check(drive.Track == 81 && !drive.Track0, "81 step-in pulses reach track 81 and TR00 falls",
            $"Track = {drive.Track}");
        tick += 96_000;
        drive.Step(tick);
        Check(drive.Track == 81, "a step-in from track 81 is ignored", "the drive's own stop, not a software limit");

        drive.Direction(tick, true);
        for (int step = 0; step < 81; step++)
        {
            tick += 128_000;                     // 4 ms after the direction change
            drive.Step(tick);
        }

        Check(drive.Track == 0 && drive.Track0, "and 81 step-outs return it to track 0", "TR00 true");
        Check(drive.SettlingUntil == tick + DiskDrive.SettleTicks, "each step sets a 15 ms settle deadline",
            $"{DiskDrive.SettleTicks} ticks = 15 ms");

        // The 94 ms average seek is the mechanism's figure, not a formula: 26 tracks at 3 ms plus the
        // 15 ms settle is 93 ms, which sits inside it (research/floppy-drive-mechanics.md §7.2).
        long seek = 26L * 96_000 + DiskDrive.SettleTicks;
        Check(seek == 2_976_000 && drive.Profile.StepMilliseconds == 3 && drive.Profile.SettleMilliseconds == 15,
            "a 26-track seek is 26 × 3 ms + 15 ms = 93 ms, inside the 94 ms average",
            $"{seek} ticks = 93 ms; the access budget is {drive.Profile.AccessMilliseconds} ms a track");

        // #399: only a side change starts the 100 µs write rule; repeated same-level selects do not.
        drive.Motor(0, true);
        long sideAt = tick + DiskDrive.WriteGateAfterStepTicks + 1_000;
        drive.SetSide(true, sideAt);
        drive.SetSide(true, sideAt + 1_000);
        Check(drive.CanWriteAt(sideAt + DiskDrive.SideChangeTicks),
            "re-selecting the same side leaves the 100 µs side-change timestamp untouched",
            $"writable at {sideAt + DiskDrive.SideChangeTicks:N0} (100 µs after the edge at {sideAt:N0})");
        drive.SetSide(false, sideAt + DiskDrive.SideChangeTicks + 100);
        Check(!drive.CanWriteAt(sideAt + DiskDrive.SideChangeTicks + 3_199),
            "a real side change restarts the 100 µs rule", "refused one tick before the deadline");
        Check(drive.CanWriteAt(sideAt + DiskDrive.SideChangeTicks + 100 + DiskDrive.SideChangeTicks),
            "and allows the write once 100 µs have passed");

        Console.WriteLine();
    }

    // =========================================================================================
    // F. NoDisk: no rotation, no index, and the command that never completes (the ruling).
    // =========================================================================================
    static void NoDisk()
    {
        Console.WriteLine("NoDisk — nothing rotates, no index exists, and the FDC's search cannot count");

        var drive = new DiskDrive(DriveProfile.Standard);
        drive.Motor(0, true);
        long far = 20 * DiskLayout.RevolutionTicks;
        var snapshot = drive.Snapshot(far);

        Check(!snapshot.Present, "no cartridge", "Present = false");
        Check(drive.TrackLength == 0 && drive.RevolutionTicks == 0,
            "no track and no revolution to count", $"TrackLength = {drive.TrackLength}, RevolutionTicks = {drive.RevolutionTicks}");
        Check(drive.IndexAt(far) == -1 && !drive.Index(far), "and no index, ever", "IndexAt = −1");
        Check(!drive.Ready(far) && snapshot.Rpm == 0, "READY false and the disk stands still", "Rpm = 0");

        var bench = new Bench();
        long at = bench.Now;
        bench.Fdc.SelectDrive(at, true);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.SectorRegisterIndex, 1, at);
        bench.Write(Floppy.CommandRegister, 0x88, at);
        bench.Run(at + 20 * DiskLayout.RevolutionTicks);

        Check(bench.Fdc.Running, "twenty revolutions later the command is still BUSY");
        Check(bench.Fdc.Interrupts == 0, "and no interrupt was invented");

        Console.WriteLine();
    }

    // =========================================================================================
    // G. DiskWithoutImage: it spins, it has an index, the tracks are blank, and the search times out.
    // =========================================================================================
    static void DiskWithoutImage()
    {
        Console.WriteLine("DiskWithoutImage — a cartridge with no image: index, blank tracks, record-not-found");

        var media = new DiskMedia();
        var bench = new Bench(media);
        long at = bench.SpinUp();

        Check(bench.Drive.TrackLength == 6_250 && bench.Drive.RevolutionTicks == 6_400_000,
            "it rotates: 6 250 bytes and 6 400 000 ticks a revolution",
            $"TrackLength = {bench.Drive.TrackLength}, RevolutionTicks = {bench.Drive.RevolutionTicks}");
        Check(bench.Drive.IndexAt(at) >= 0, "it has an index", $"last index at {bench.Drive.IndexAt(at)}");
        Check(media.Blank && bench.Drive.CurrentTrack() is null, "and its tracks are blank", "no track map, no ID field");

        bench.Fdc.SelectDrive(at, true);
        bench.Write(Floppy.TrackRegisterIndex, 0, at);
        bench.Write(Floppy.SectorRegisterIndex, 1, at);
        bench.Write(Floppy.CommandRegister, 0x88, at);

        long found = at + 4 * DiskLayout.RevolutionTicks;
        bench.Run(found + 1);
        byte status = (byte)bench.Fdc.Status(found + 1);
        Check((status & FdcStatus.RecordNotFound) != 0, "four revolutions of search report Record Not Found",
            $"status = ${status:X2} after 800 ms");
        Check(bench.Fdc.Interrupts == 1, "and the command ends with one interrupt", $"Interrupts = {bench.Fdc.Interrupts}");

        Console.WriteLine();
    }

    // =========================================================================================
    // H. The sector write: in place, 531 bytes, the splice marked, the ID untouched.
    // =========================================================================================
    static void SectorWrite()
    {
        Console.WriteLine("The sector write — in place, 531 bytes, the splice at its boundaries");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var window = bench.Drive.WindowOf(3, at);
        if (window is not { } write)
        {
            Check(false, "sector 3 has a write window on the track under the head");
            Console.WriteLine();
            return;
        }

        Check(write.End - write.Start == DiskLayout.WindowBytes && write.EndTick - write.StartTick == 543_744,
            "the window is 531 bytes and 543 744 ticks", $"{write.End - write.Start} bytes, 16.992 ms");

        var before = bench.Media!.GetTrack(0, 0)!.Bytes.ToArray();
        var payload = SectorPayload(0xA5);
        bool written = bench.Drive.WriteSector(write.StartTick, write, payload);
        var after = bench.Media!.GetTrack(0, 0)!;
        Check(written, "the write is accepted — present, ready, settled, writable");
        Check(after.Version == 1 && bench.Drive.MediaVersion == 1,
            "the media's version bumps once per write", $"Version = {after.Version}");

        int outside = 0;
        int firstInside = -1;
        for (int offset = 0; offset < TrackBytes; offset++)
        {
            bool inside = offset >= write.Start && offset < write.End;
            if (after.Bytes[offset] != before[offset])
            {
                if (!inside)
                {
                    outside++;
                }
                else if (firstInside < 0)
                {
                    firstInside = offset;
                }
            }
        }

        Check(outside == 0, "no byte outside the window changed — the ID, its CRC and the gaps are old",
            $"the first new byte is track offset {firstInside}");
        Check(firstInside >= write.Start, "and the window's own bytes did change");

        int idam = DiskLayout.SectorOffset(3) + 15;
        var literal = DiskLayout.StandardTrack(0, 0);
        Check(after.Bytes.AsSpan(idam, 7).SequenceEqual(literal.AsSpan(idam, 7)),
            "the ID field is untouched — a Write Sector does not rewrite the header", "7 bytes, sector 3");

        var splices = after.Blocks.Where(block => block.Kind == BlockKind.Splice).ToList();
        Check(splices.Count == 2
            && splices.Exists(block => block.Start == write.Start)
            && splices.Exists(block => block.Start == write.End - 1),
            "both ends of the window are marked as the splice",
            $"splice at {write.Start} and {write.End - 1}");

        // Read it back through the controller: 512 new bytes, and the CRC the payload carries.
        var read = bench.ReadSector(3, write.EndTick + 1_000);
        var served = new byte[DataBytes];
        int wrong = -1;
        for (int index = 0; index < DataBytes; index++)
        {
            long instant = read.DataStart + index * Floppy.ByteTicks + 64;
            bench.Run(instant);
            served[index] = (byte)bench.Read(Floppy.DataRegister);
            if (wrong < 0 && served[index] != 0xA5)
            {
                wrong = index;
            }
        }

        bench.Run(read.Completion + 1);
        byte status = (byte)bench.Fdc.Status(read.Completion + 1);
        Check(wrong < 0, "the 512 bytes read back are the ones written",
            wrong < 0 ? "512 bytes of $A5" : $"byte {wrong}: got ${served[wrong]:X2}");
        Check((status & FdcStatus.CrcError) == 0, "and their CRC is the one the payload carries", $"status = ${status:X2}");

        // The write gate overwrites a fuzzy mask inside its window and leaves the rest of the track.
        var fuzzy = new Bench(FuzzyMedia());
        long fuzzyAt = fuzzy.SpinUp();
        var fuzzyWindow = fuzzy.Drive.WindowOf(3, fuzzyAt)!.Value;
        fuzzy.Drive.WriteSector(fuzzyWindow.StartTick, fuzzyWindow, SectorPayload(0x5A));
        var fuzzyMap = fuzzy.Media!.GetTrack(0, 0)!;
        bool writtenTag = fuzzyMap.Blocks.Any(block => block.Sector == 3 && (block.Flags & BlockFlags.Fuzzy) != 0);
        bool keptTag = fuzzyMap.Blocks.Any(block => block.Sector == 5 && (block.Flags & BlockFlags.Fuzzy) != 0);
        Check(!writtenTag && keptTag,
            "a fuzzy mask in the written range is cleared; the one elsewhere on the track survives",
            "sector 3's flag gone, sector 5's kept");

        Console.WriteLine();
    }

    // =========================================================================================
    // I. The tab: WPRT follows it, and a protected disk refuses both halves of a write.
    // =========================================================================================
    static void WriteProtectTab()
    {
        Console.WriteLine("The write-protect tab — the user's, not the file's, and a protected disk refuses");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var window = bench.Drive.WindowOf(3, at)!.Value;
        var before = bench.Media!.GetTrack(0, 0)!.Bytes.ToArray();

        bench.Media!.SetWriteProtected(true);
        Check(bench.Drive.WriteProtected, "WPRT follows the tab", "WPRT = true");
        bool refused = bench.Drive.WriteSector(window.StartTick, window, SectorPayload(0x33));
        Check(!refused && bench.Media!.Version == 0, "a protected disk refuses the write and changes no version",
            $"RefusedWrites = {bench.Drive.RefusedWrites}");
        Check(bench.Media!.GetTrack(0, 0)!.Bytes.SequenceEqual(before), "and not one byte of the media changed",
            "6 250 bytes compared");
        bool rawRefused = bench.Drive.WriteTrack(window.StartTick, DiskLayout.StandardTrack(0, 0));
        Check(!rawRefused, "the raw write is refused as well", $"RefusedWrites = {bench.Drive.RefusedWrites}");

        bench.Media!.SetWriteProtected(false);
        bool accepted = bench.Drive.WriteSector(window.StartTick, window, SectorPayload(0x33));
        Check(!bench.Drive.WriteProtected && accepted && bench.Media!.Version == 1,
            "clearing the tab makes the same write land", $"Version = {bench.Media!.Version}");

        // **The WP line's second meaning** (#266): with no disk in the drive the pin reads high, and that
        // is EmuTOS's media-change signal — `flopvbl` latches the bit every eighth VBL, and a latched high
        // that falls to low is what `flop_mediach` answers as a change (`bios/floppy.c`, "Handling of media
        // change": *"WP is set … either there is no diskette inserted, or the inserted diskette is
        // write-protected"*). An empty drive that reads non-protected can never produce that transition,
        // so a disk inserted after boot stays invisible to the guest.
        var empty = new Bench();
        empty.Fdc.SelectDrive(0, true);
        byte noDisk = (byte)empty.Fdc.Status(empty.Now);
        empty.Drive.Insert(DiskMedia.Formatted(), empty.Now);
        byte withDisk = (byte)empty.Fdc.Status(empty.Now);
        empty.Drive.Media!.SetWriteProtected(true);
        byte tabbed = (byte)empty.Fdc.Status(empty.Now);

        Check((noDisk & FdcStatus.WriteProtected) != 0
              && (withDisk & FdcStatus.WriteProtected) == 0
              && (tabbed & FdcStatus.WriteProtected) != 0,
            "the status's WP bit is set with no disk, clear with a plain one, set behind a tab — the transition TOS latches",
            $"empty ${noDisk:X2}, disk ${withDisk:X2}, tab ${tabbed:X2}");

        Console.WriteLine();
    }

    // =========================================================================================
    // J. MaxTrack 81, the 83 auto-raise, and the sparse extra tracks.
    // =========================================================================================
    static void BeyondDocumentedDrive()
    {
        Console.WriteLine("MaxTrack — 81 for a plain image, 83 when the image declares it, flagged not hidden");

        var plain = new DiskDrive(DriveProfile.Standard, DiskMedia.Formatted());
        Check(plain.MaxTrack == 81 && !plain.Media!.Descriptor.BeyondDocumentedDrive,
            "a plain image stays at 81 and unflagged", $"MaxTrack = {plain.MaxTrack}");

        var media = new DiskMedia(maxTrack: 83, beyondDocumentedDrive: true);
        var drive = new DiskDrive(DriveProfile.Standard, media);
        Check(drive.MaxTrack == 83, "an image that declares 82/83 raises the reach to 83", $"MaxTrack = {drive.MaxTrack}");
        Check(media.Descriptor.BeyondDocumentedDrive && media.Descriptor.MaxTrack == 83,
            "and the descriptor flags it for the view", "BeyondDocumentedDrive = true");

        drive.Direction(0, false);
        long tick = 0;
        for (int step = 0; step < 83; step++)
        {
            tick += 96_000;
            drive.Step(tick);
        }

        Check(drive.Track == 83, "the head reaches track 83", $"Track = {drive.Track}");
        tick += 96_000;
        drive.Step(tick);
        Check(drive.Track == 83, "a step-in from 83 is ignored");
        Check(drive.CurrentTrack() is null, "the extra tracks are sparse — no map unless the image supplies one",
            "GetTrack(83, 0) = null");
        Check(media.TrackCount == 80, "and the recording area is still 80 tracks a side", $"TrackCount = {media.TrackCount}");

        Console.WriteLine();
    }

    // =========================================================================================
    // K. The raw write: the whole circle, normalised to 6 250 bytes.
    // =========================================================================================
    static void RawWrite()
    {
        Console.WriteLine("The raw write — a 6 283-byte stream on the ST's 32 µs clock becomes 6 250");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var stream = new byte[6_283];
        Array.Fill(stream, DiskLayout.Gap);
        Array.Fill(stream, (byte)0xAA, TrackBytes, stream.Length - TrackBytes);   // only past 6 250

        bool written = bench.Drive.WriteTrack(at + DiskLayout.RevolutionTicks, stream);
        var map = bench.Media!.GetTrack(0, 0)!;
        Check(written, "the raw write is accepted");
        Check(map.Length == TrackBytes, "the track is normalised to 6 250 bytes — the long track is read-only",
            $"Length = {map.Length} bytes");
        Check(!map.Bytes.Any(value => value == 0xAA), "the bytes past the index were truncated, not wrapped",
            "0 bytes of the source's tail survive");
        Check(map.Blocks.Any(block => block.Kind == BlockKind.Splice && block.Start == 0),
            "the splice sits at the index", "splice at track offset 0");
        Check(bench.Media!.Version == 1, "and the version bumps", $"Version = {bench.Media!.Version}");

        // #128's premise, kept as the arithmetic it is: a byte clock fixed at 1 024 ticks is behind a
        // 6 283-byte track by 33 bytes a revolution. The model no longer does that — check-cadence is
        // where the cadence is asserted — so this row compares the two cadences and names the one
        // second (5 revolutions) the two figures are counted over.
        const long oneSecond = 32_000_000;
        int driveSays = (int)(oneSecond * 6_283 / DiskLayout.RevolutionTicks);
        int nominalSays = (int)(oneSecond / Floppy.ByteTicks);
        Check(driveSays != nominalSays,
            "a byte clock fixed at 32 µs is 165 bytes behind a 6 283-byte track after one second",
            $"{driveSays} bytes against {nominalSays} at 1 s; a 6 250-byte track reads {nominalSays} on both — the model's cadence is check-cadence's");

        Console.WriteLine();
    }

    // =========================================================================================
    // L. The snapshot: head, track, sector, index phase and the window the view draws.
    // =========================================================================================
    static void SnapshotFields()
    {
        Console.WriteLine("The snapshot — head, track, sector, index phase, the write window");

        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        bench.Drive.Direction(at, false);
        long step = at + 96_000;
        bench.Drive.Step(step);
        bench.Drive.SetSide(true, step);
        bench.Run(step + DiskDrive.SettleTicks + 1);

        long now = step + DiskDrive.SettleTicks + 1;
        var snapshot = bench.Drive.Snapshot(now);
        Check(snapshot.Track == 1 && snapshot.Side == 1, "the head reports its track and side", $"track {snapshot.Track}, side {snapshot.Side}");
        Check(snapshot.Ready && snapshot.HeadLoaded, "READY and the head loaded (no load solenoid)");
        Check(snapshot.AngleTurns is >= 0 and < 1 && snapshot.LastIndexTick >= 0,
            "the index phase is a turn count in [0, 1)", $"AngleTurns = {snapshot.AngleTurns:F4}");

        int length = snapshot.TrackLength;
        int inSector = DiskLayout.SectorOffset(4) + DiskLayout.DataMarkOffsetInSector + 100;
        Check(snapshot.SectorUnderHead == 0 && length == TrackBytes,
            "the sector under the head at the index is none, on a 6 250-byte track",
            $"SectorUnderHead = {snapshot.SectorUnderHead} at byte {snapshot.BytePosition}");

        var probe = new DiskDrive(DriveProfile.Standard, DiskMedia.Formatted());
        var map = probe.Media!.GetTrack(0, 0)!;
        Check(map.SectorUnderHead(inSector) == 4, "inside sector 4's data field the map names sector 4",
            $"byte {inSector} of 6 250");
        Check(map.SectorUnderHead(0) == 0, "in the index gap it names none", "byte 0 of 6 250");
        Check(probe.Profile.RadiusMillimetres(0, 0) == 39.5
            && Math.Abs(probe.Profile.RadiusMillimetres(79, 0) - 24.6875) < 1e-9
            && Math.Abs(probe.Profile.RadiusMillimetres(81, 0) - 24.3125) < 1e-9,
            "the head's radius is 39.5 − 0.1875 × track on side 0",
            "39.5000, 24.6875 and 24.3125 mm at tracks 0, 79 and 81");
        Check(Math.Abs(probe.Profile.RadiusMillimetres(0, 1) - 38.0) < 1e-9,
            "and side 1 is 1.5 mm nearer the hub", "38.0000 mm at track 0 side 1");

        var view = bench.Drive.View(now);
        Check(view.CurrentTrack is not null && view.Media.TrackCount == 80 && view.Media.Length == TrackBytes,
            "the view carries the sample, the track map and the media descriptor",
            $"track {view.CurrentTrack?.Track} side {view.CurrentTrack?.Side}, {view.CurrentTrack?.SectorCount} sectors");

        Console.WriteLine();
    }

    // =========================================================================================
    // M. Determinism: the same sequence twice, on the 32 MHz grid.
    // =========================================================================================
    static void Determinism()
    {
        Console.WriteLine("Determinism — the whole sequence twice, byte for byte");

        ulong first = Sequence();
        ulong second = Sequence();
        Check(first == second, "two runs of the read/write sequence produce the same digest",
            $"${first:X16}");
        Check(first != 0, "and the digest is not the empty one");
    }

    static ulong Sequence()
    {
        var bench = new Bench(DiskMedia.Formatted());
        long at = bench.SpinUp();
        var read = bench.ReadSector(3, at);
        bench.Run(read.Completion + 1);
        var window = bench.Drive.WindowOf(3, read.Completion + 1)!.Value;
        bench.Drive.WriteSector(window.StartTick, window, SectorPayload(0x77));
        var map = bench.Media!.GetTrack(0, 0)!;

        ulong hash = 1469598103934665603UL;
        foreach (byte value in map.Bytes)
        {
            hash = (hash ^ value) * 1099511628211UL;
        }

        var snapshot = bench.Drive.Snapshot(window.EndTick);
        foreach (long field in new long[] { snapshot.Tick, snapshot.Track, snapshot.Side, snapshot.BytePosition,
                     snapshot.TrackLength, snapshot.SectorUnderHead, snapshot.LastIndexTick, (long)snapshot.MediaVersion })
        {
            hash = (hash ^ (ulong)field) * 1099511628211UL;
        }

        return hash;
    }

    // =========================================================================================
    // The fixtures and the bench.
    // =========================================================================================

    /// <summary>The 531 bytes a Write Sector supplies: gap 2, the mark, 512 bytes, the CRC, one gap byte.</summary>
    static byte[] SectorPayload(byte fill)
    {
        var bytes = new byte[DiskLayout.WindowBytes];
        Array.Fill(bytes, DiskLayout.Gap);
        Array.Fill(bytes, DiskLayout.Zero, 0, 12);
        bytes[12] = DiskLayout.Sync;
        bytes[13] = DiskLayout.Sync;
        bytes[14] = DiskLayout.Sync;
        bytes[15] = DiskLayout.DataMark;
        Array.Fill(bytes, fill, 16, DataBytes);
        ushort crc = DiskLayout.Crc16(bytes.AsSpan(12, 4 + DataBytes));
        bytes[16 + DataBytes] = (byte)(crc >> 8);
        bytes[17 + DataBytes] = (byte)crc;
        return bytes;
    }

    /// <summary>A formatted media whose sectors 3 and 5 carry a fuzzy mask, as a preserved image would.</summary>
    static DiskMedia FuzzyMedia()
    {
        var media = DiskMedia.Formatted();
        var map = media.GetTrack(0, 0)!;
        var blocks = map.Blocks
            .Select(block => block.Kind == BlockKind.Data && (block.Sector == 3 || block.Sector == 5)
                ? block with { Flags = block.Flags | BlockFlags.Fuzzy }
                : block)
            .ToImmutableArray();
        media.SetTrack(map with { Blocks = blocks });
        return media;
    }

    sealed class Bench
    {
        long _cursor;

        public Bench(DiskMedia? media = null)
        {
            Media = media;
            Drive = new DiskDrive(DriveProfile.Standard, media);
            Fdc = new Floppy(Engine, TheST.Machine.Machine.DiskId, Drive);
            Engine.Add(Fdc);
            Fdc.Launch();
        }

        public Engine Engine { get; } = new();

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

        public ushort Read(int register) => Access(register, 0, false, Now);

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        /// <summary>A Read Sector command from registers: the track, the sector, then <c>$88</c>.</summary>
        public (long DataStart, long Completion) ReadSector(int sector, long at)
        {
            Fdc.SelectDrive(at, true);
            Fdc.SelectSide(at, false);
            Fdc.SelectDensity(at, true);
            Write(Floppy.TrackRegisterIndex, 0, at);
            Write(Floppy.SectorRegisterIndex, (ushort)sector, at);
            Write(Floppy.CommandRegister, 0x88, at);

            int dataMark = DiskLayout.SectorOffset(sector) + DiskLayout.DataMarkOffsetInSector;
            long dataStart = Drive.NextInstantOf(dataMark + 1, at);
            long completion = dataStart + Floppy.SectorTransferBytes * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            return (dataStart, completion);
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
