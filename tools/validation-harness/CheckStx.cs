using System.Collections.Immutable;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>check-stx</c> — #342/#343/#344: the <c>.stx</c> descriptor's journey into the FDC.
///
/// <para>
/// <b>Three mechanisms, one fixture per mechanism.</b> #343: the ID's size byte drives the read
/// transfer's payload count, CRC range, byte cadence and completion (128/256/1024 read their own
/// bytes; 512 stays 514). #342: the descriptor's FDC status bits CRC/RNF/deleted reach the
/// controller's result bits, the fuzzy table advances for an RNF+fuzzy descriptor, and a simple track
/// skips its <c>fuzzyCount</c> bytes before its payloads. #344: two descriptors naming the same
/// sector ID stay distinct through the track map's flags/mask/ReadTicks/sites and the FDC's choice
/// of the nearest ID ahead of the head (with Steem's retry past an RNF duplicate).
/// </para>
///
/// <para>
/// <b>Expectations are recomputed here from the fixture's declared fields</b>, never asked of
/// <see cref="StxReader"/> or the FDC: the track literals are built in this file from the format's
/// own field table, the CRCs from the marks and payload bytes, the masks from the declared table,
/// and the instants from <c>offset × RevolutionTicks / TrackLength</c>. The oracles differ in two
/// places and the rows name which side they follow: Steem retries past an RNF duplicate
/// (<c>disk_stx.cpp:113-116</c>) where Hatari returns RNF on the nearest; Steem ends a descriptor
/// RNF after its one-second timer where our model uses the WD1772's four-revolution search window
/// (the same bound as a missing ID); and Hatari applies the revision-2 timing table, which is out
/// of this check's scope.
/// </para>
/// </summary>
internal static class StxChecks
{
    const int TrackBytes = 6_250;
    const int SectorBytes = 614;
    const int IndexGapBytes = 60;
    const int DataBytes = 512;

    const byte Gap = 0x4E;
    const byte Zero = 0x00;
    const byte Sync = 0xA1;
    const byte Idam = 0xFE;
    const byte Dam = 0xFB;

    // Descriptor FDC-status bits (Pasti's sector descriptor byte 14).
    const int FlagCrc = 1 << 3;
    const int FlagRnf = 1 << 4;
    const int FlagDeleted = 1 << 5;
    const int FlagFuzzy = 1 << 7;

    static int _failures;
    static string _root = string.Empty;

    internal static int Run()
    {
        _failures = 0;
        _root = Path.Combine(Path.GetTempPath(), "the-st-check-stx");
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        Directory.CreateDirectory(_root);

        Console.WriteLine("check-stx — #342/#343/#344: STX descriptor fidelity — sizes, flags, fuzzy pointers, duplicates");
        Console.WriteLine();

        SectorSizes();
        DescriptorFlags();
        FuzzyPointers();
        DescriptorOnlyIds();
        DuplicateIds();
        IndexCrossing();
        PlacedSizes();
        ShortImageTracks();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "stx PASS" : $"stx FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // #343 — the ID size code drives the read transfer.
    // =========================================================================================
    static void SectorSizes()
    {
        Console.WriteLine("#343 — a sector reads the payload its ID's size byte declares, not a fixed 512");

        foreach ((int sector, int sizeCode, int payloadBytes, int slot) in new[]
                 {
                     (1, 0, 128, 60),
                     (2, 1, 256, 320),
                     (3, 3, 1_024, 700),
                     (4, 0xFF, 1_024, 700)
                 })
        {
            var payload = Payload(sector, payloadBytes);
            var image = NewImage();
            var fieldAt = WriteField(image, slot, 0, 0, sector, sizeCode, payload, out _, out int markAt);
            var bytes = ImageStx(image, [(fieldAt, sizeCode, 0, sector)], payloads: null);

            var media = LoadMedia($"size-{payloadBytes}.stx", bytes);
            var map = media.GetTrack(0, 0)!;
            var dataBlock = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == sector);
            Check(dataBlock.Length == 1 + payloadBytes,
                $"sector {sector}'s size code {sizeCode} describes a {payloadBytes}-byte data field",
                $"{dataBlock.Length} bytes at offset {dataBlock.Start}");

            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(sector, at);

            long dataStart = at + (long)(markAt + 1) * Floppy.ByteTicks;
            bench.Run(dataStart + 64);
            int transferBytes = bench.Fdc.Transfer?.Bytes ?? -1;
            Check(transferBytes == payloadBytes,
                $"Floppy transfers {payloadBytes} bytes for a size-code-{sizeCode} sector",
                $"Transfer.Bytes = {transferBytes}");

            var bytesRead = new byte[payloadBytes + 2];
            for (int index = 0; index < bytesRead.Length; index++)
            {
                long instant = dataStart + (long)index * Floppy.ByteTicks + 64;
                bench.Run(instant);
                bytesRead[index] = (byte)bench.Read(Floppy.DataRegister, instant);
            }

            int mismatch = -1;
            for (int index = 0; index < payloadBytes; index++)
            {
                if (mismatch < 0 && bytesRead[index] != payload[index])
                {
                    mismatch = index;
                }
            }

            Check(mismatch < 0,
                $"the {payloadBytes} payload bytes are the descriptor's, in order",
                mismatch < 0 ? $"{payloadBytes} bytes" : $"byte {mismatch}: got ${bytesRead[mismatch]:X2}, expected ${payload[mismatch]:X2}");

            var covered = new byte[4 + payloadBytes];
            covered[0] = Sync;
            covered[1] = Sync;
            covered[2] = Sync;
            covered[3] = Dam;
            payload.CopyTo(covered, 4);
            ushort expectedCrc = Crc16(covered);
            int crcRead = (bytesRead[payloadBytes] << 8) | bytesRead[payloadBytes + 1];
            Check(crcRead == expectedCrc,
                $"the two CRC bytes after the {payloadBytes} payload are that payload's own",
                $"${crcRead:X4} against ${expectedCrc:X4}");

            long end = dataStart + (long)(payloadBytes + 2) * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end - 1);
            bool busyBefore = bench.Fdc.Running;
            bench.Run(end);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check(busyBefore && !bench.Fdc.Running,
                $"the command ends after {payloadBytes} data bytes, their two CRC bytes and 24 µs",
                $"BUSY at {end - 1:N0}, ended at {end:N0}");
            Check((status & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
                $"the {payloadBytes}-byte sector's CRC is accepted cleanly", $"status = ${status:X2}");
        }

        // #402: non-standard marks keep their stored bytes; the loader patches a present field in place.
        {
            var payload = Payload(41, 512);
            var image = NewImage();
            var fieldAt = WriteField(image, 60, 0, 0, 1, 2, payload, out _, out int markAt);
            int idam = (fieldAt / 8) - 1;
            image[idam] = 0xFC;
            ushort idCrc = Crc16(image.AsSpan(idam - 3, 8));
            image[idam + 5] = (byte)(idCrc >> 8);
            image[idam + 6] = (byte)idCrc;
            image[markAt] = 0xF9;
            ushort dataCrc = Crc16(image.AsSpan(markAt - 3, 4 + 512));
            image[markAt + 513] = (byte)(dataCrc >> 8);
            image[markAt + 514] = (byte)dataCrc;

            var bytes = ImageStx(image, [(fieldAt, 2, 0, 1)], payloads: null);
            var media = LoadMedia("marks-alias.stx", bytes);
            var map = media.GetTrack(0, 0)!;
            Check(map.Bytes.AsSpan().SequenceEqual(image),
                "non-standard marks $FC/$F9 are preserved byte for byte — the loader does not rewrite them",
                $"sha differs in {Enumerable.Range(0, image.Length).Count(i => map.Bytes[i] != image[i])} byte(s)");
            Check(map.Blocks.Any(block => block.Kind == BlockKind.Idam && block.Start == idam),
                "a $FC IDAM describes an ID field");
            var dataBlock = map.Blocks.First(block => block.Kind == BlockKind.Data);
            Check((dataBlock.Flags & BlockFlags.Deleted) != 0,
                "a $F9 data mark describes a deleted field", $"flags = {dataBlock.Flags}");
            Check((dataBlock.Flags & BlockFlags.CrcError) == 0,
                "the CRC computed over the stored $F9 mark is accepted");
        }

        // #402: a 1024-byte external descriptor payload patches the whole field and updates its CRC.
        {
            var stale = new byte[1_024];
            var image = NewImage();
            var fieldAt = WriteField(image, 60, 0, 0, 5, 3, stale, out _, out _);
            var external = Payload(42, 1_024);
            var table = new List<byte>();
            AddDescriptor(table, 2u + (uint)image.Length, fieldAt, 0, 5, 3, 0);
            var bytes = StxBytes(0x41, 1, TrackBytes, table, null, image, external);
            var media = LoadMedia("size-1024-external.stx", bytes);
            var map = media.GetTrack(0, 0)!;
            var dataBlock = map.Blocks.First(block => block.Kind == BlockKind.Data);
            Check(dataBlock.Length == 1 + 1_024, "a 1024-byte field describes 1025 bytes (mark + payload)",
                $"{dataBlock.Length} bytes");
            Check(map.Bytes.AsSpan(dataBlock.Start + 1, 1_024).SequenceEqual(external),
                "all 1024 descriptor payload bytes are patched into the image field");
            var covered = new byte[4 + 1_024];
            covered[0] = Sync; covered[1] = Sync; covered[2] = Sync; covered[3] = map.Bytes[dataBlock.Start];
            external.CopyTo(covered, 4);
            ushort expected = Crc16(covered);
            int crc = (map.Bytes[dataBlock.Start + 1 + 1_024] << 8) | map.Bytes[dataBlock.Start + 2 + 1_024];
            Check(crc == expected, "and the field's CRC bytes follow the patched 1024-byte payload",
                $"${crc:X4} against ${expected:X4}");
        }

        // A 128-byte sector whose stored CRC is wrong: the error is reported and the 128 bytes still transfer.
        {
            var payload = Payload(11, 128);
            var image = NewImage();
            var fieldAt = WriteField(image, 60, 0, 0, 4, 0, payload, out _, out int markAt, corruptCrc: true);
            var bytes = ImageStx(image, [(fieldAt, 0, 0, 4)], payloads: null);
            var media = LoadMedia("size-128-bad-crc.stx", bytes);
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(4, at);
            long dataStart = at + (long)(markAt + 1) * Floppy.ByteTicks;

            var bytesRead = new byte[130];
            for (int index = 0; index < bytesRead.Length; index++)
            {
                long instant = dataStart + (long)index * Floppy.ByteTicks + 64;
                bench.Run(instant);
                bytesRead[index] = (byte)bench.Read(Floppy.DataRegister, instant);
            }

            long end = dataStart + 130L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check(bytesRead.AsSpan(0, 128).SequenceEqual(payload),
                "a 128-byte sector with a corrupted CRC still delivers its 128 bytes");
            Check((status & FdcStatus.CrcError) != 0,
                "and the controller reports CRC ERROR at its own 128-byte CRC boundary", $"status = ${status:X2}");
        }

        // A non-512 sector with a declared whole-sector ReadTime: its payload stretches over the
        // declared span, the two CRC bytes keep the part clock, and completion follows the span.
        {
            const int payloadBytes = 256;
            const int readTime = 10_000;                    // µs
            const long declaredTicks = readTime * 32L;
            var payload = Payload(12, payloadBytes);
            var image = NewImage();
            var fieldAt = WriteField(image, 60, 0, 0, 2, 1, payload, out _, out int markAt);
            var bytes = ImageStx(image, [(fieldAt, 1, readTime, 2)], payloads: null);
            var media = LoadMedia("size-256-timed.stx", bytes);
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(2, at);
            long dataStart = at + (long)(markAt + 1) * Floppy.ByteTicks;

            Check(bench.Fdc.DataByteInstant(0) == dataStart
                  && bench.Fdc.DataByteInstant(255) == dataStart + (long)255 * declaredTicks / payloadBytes
                  && bench.Fdc.DataByteInstant(256) == dataStart + declaredTicks,
                "a timed 256-byte sector stretches its 256 bytes over the declared span and starts the CRC at its end",
                $"byte 0 at {bench.Fdc.DataByteInstant(0):N0}, byte 255 at {bench.Fdc.DataByteInstant(255):N0}, CRC at {bench.Fdc.DataByteInstant(256):N0}");

            var bytesRead = new byte[payloadBytes + 2];
            for (int index = 0; index < bytesRead.Length; index++)
            {
                long instant = bench.Fdc.DataByteInstant(index) + 64;
                bench.Run(instant);
                bytesRead[index] = (byte)bench.Read(Floppy.DataRegister, instant);
            }

            long end = dataStart + declaredTicks + 2L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end - 1);
            bool busyBefore = bench.Fdc.Running;
            bench.Run(end);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check(bytesRead.AsSpan(0, payloadBytes).SequenceEqual(payload)
                  && busyBefore && !bench.Fdc.Running
                  && (status & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
                "and the timed 256-byte sector delivers its own bytes, ends after the span and reads clean",
                $"status = ${status:X2}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // #342 — descriptor CRC/RNF/deleted reach the FDC status, bytes left intact.
    // =========================================================================================
    static void DescriptorFlags()
    {
        Console.WriteLine("#342 — the descriptor's CRC/RNF/deleted flags drive the FDC's status");

        var fixture = BuildFlagsFixture();
        var build = StxReader.Read(fixture.Bytes);
        var map = build.Tracks[0];

        var crcId = map.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 2);
        var rnfId = map.Blocks.First(block => block.Kind == BlockKind.Idam && block.Sector == 3);
        var deletedData = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 4);
        Check(crcId.Flags.HasFlag(BlockFlags.CrcError),
            "descriptor bit 3 stamps CrcError on sector 2's ID block", $"{crcId.Flags}");
        Check(rnfId.Flags.HasFlag(BlockFlags.Rnf),
            "descriptor bit 4 stamps Rnf on sector 3's ID block", $"{rnfId.Flags}");
        Check(deletedData.Flags.HasFlag(BlockFlags.Deleted),
            "descriptor bit 5 stamps Deleted on sector 4's data block", $"{deletedData.Flags}");

        var media = LoadMedia("flags.stx", fixture.Bytes);

        // CRC bit: bytes and their CRC are valid, so only the descriptor bit can set the status.
        {
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(2, at);
            int mark = fixture.Marks[2];
            long dataStart = at + (long)(mark + 1) * Floppy.ByteTicks;
            var bytesRead = Collect(bench, 514, dataStart);
            long end = dataStart + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check((status & FdcStatus.CrcError) != 0,
                "sector 2's descriptor CRC bit is reported as CRC ERROR although the track's CRC is valid",
                $"status = ${status:X2}");
            Check(bytesRead.AsSpan(0, DataBytes).SequenceEqual(fixture.Payload(2)),
                "and its 512 bytes still read as the media holds them");
        }

        // Deleted bit: bytes carry the normal $FB mark, the descriptor declares the record type.
        {
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(4, at);
            int mark = fixture.Marks[4];
            long dataStart = at + (long)(mark + 1) * Floppy.ByteTicks;
            var bytesRead = Collect(bench, 514, dataStart);
            long end = dataStart + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check((status & FdcStatus.RecordType) != 0,
                "sector 4's descriptor deleted bit is reported as RECORD TYPE although the mark is $FB",
                $"status = ${status:X2}");
            Check(bytesRead.AsSpan(0, DataBytes).SequenceEqual(fixture.Payload(4)),
                "and its 512 bytes still read as the media holds them");
        }

        // RNF bit: no usable record; four-revolution timeout, no transfer.
        {
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(3, at);
            long deadline = at + Floppy.SearchRevolutions * Floppy.RevolutionTicks;
            bench.Run(deadline - 1_000);
            bool busyBefore = bench.Fdc.Running;
            bench.Run(deadline + 1);
            byte status = (byte)bench.Fdc.Status(deadline + 1);
            Check(busyBefore && !bench.Fdc.Running,
                "sector 3's RNF descriptor is not a usable record: BUSY until the search window ends",
                $"{deadline - 1_000:N0} → {deadline + 1:N0}");
            Check((status & FdcStatus.RecordNotFound) != 0,
                "and the controller ends with RECORD NOT FOUND", $"status = ${status:X2}");
            Check(bench.Fdc.Transfer is null,
                "with no data transfer started for the missing record");
        }

        // Fuzzy bit: mask applies at the sector's data field; status carries neither CRC nor type.
        {
            var dataStartOf5 = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 5).Start + 1;
            var mask = map.Mask;
            int atStart = mask is { Length: > 0 } m ? m[dataStartOf5] : -1;
            int atEnd = mask is { Length: > 0 } m2 ? m2[dataStartOf5 + DataBytes - 1] : -1;
            Check(mask is { Length: > 0 } && atStart == fixture.MaskBytes[0]
                  && atEnd == fixture.MaskBytes[DataBytes - 1],
                "sector 5's fuzzy descriptor copies its declared mask bytes at its data field",
                $"mask bytes ${atStart:X2} … ${atEnd:X2}, expected ${fixture.MaskBytes[0]:X2} … ${fixture.MaskBytes[DataBytes - 1]:X2}");

            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(5, at);
            int mark = fixture.Marks[5];
            long dataStart = at + (long)(mark + 1) * Floppy.ByteTicks;
            var bytesRead = Collect(bench, 514, dataStart);
            long end = dataStart + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);

            bool stable = true;
            for (int index = 0; index < DataBytes; index++)
            {
                if ((bytesRead[index] & fixture.MaskBytes[index]) != (fixture.Payload(5)[index] & fixture.MaskBytes[index]))
                {
                    stable = false;
                    break;
                }
            }

            Check(stable,
                "sector 5's fuzzy bytes keep every masked-stable bit and vary only the unstable ones");
            Check((status & FdcStatus.RecordType) == 0,
                "the fuzzy sector's record type stays clear", $"status = ${status:X2}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // #757 — a descriptors-only track places each descriptor's own sector ID.
    // =========================================================================================
    static void DescriptorOnlyIds()
    {
        Console.WriteLine("#757 — a descriptor-only track lays its descriptors' own IDs, not 1..N");

        // Dungeon Master's track 0: ten descriptors whose eighth ID is 247 (slot 8's place), no
        // sector 8, sector 7 fuzzy with a 16,384 µs read time. Numbering the slots 1..N drops 247
        // and invents 8; the game's Floprd 0xF7 then answers RNF and the protection rejects the disk.
        int[] ids = [1, 2, 3, 4, 5, 6, 7, 247, 9, 10];
        var payloads = new byte[ids.Length * DataBytes];
        var descriptors = new List<byte>();
        for (int index = 0; index < ids.Length; index++)
        {
            var payload = Payload(ids[index], DataBytes);
            if (ids[index] == 7)
            {
                // The weak-bit sector: low seven bits all 0x68 from byte 20, bit 7 varying.
                for (int at = 20; at < DataBytes; at++)
                {
                    payload[at] = (byte)((at % 5 == 0) ? 0xE8 : 0x68);
                }
            }

            payload.CopyTo(payloads, index * DataBytes);
            int status = ids[index] == 7 ? FlagFuzzy | FlagCrc : 0;
            int readTime = ids[index] == 7 ? 16_384 : 0;
            AddDescriptor(
                descriptors,
                dataOffset: (uint)(index * DataBytes),
                bitPosition: (Slot(index + 1) + 16) * 8,
                readTime: readTime,
                sector: ids[index],
                sizeCode: 2,
                status: status);
        }

        var mask = new byte[DataBytes];
        for (int pos = 0; pos < mask.Length; pos++)
        {
            mask[pos] = (byte)((pos % 3 == 0) ? 0x7F : 0xFF);        // bit 7 unstable on every third byte
        }

        var bytes = StxBytes(trackFlags: 1, sectorCount: ids.Length, mfmSize: TrackBytes, descriptors, mask, image: null, payloads);
        var map = StxReader.Read(bytes).Tracks[0];

        Check(!map.Blocks.Any(block => block.Kind == BlockKind.Idam && block.Sector == 8),
            "a descriptor-only track does not invent a sector 8");
        Check(map.Blocks.Any(block => block.Kind == BlockKind.Idam && block.Sector == 247)
              && map.Blocks.Any(block => block.Kind == BlockKind.Data && block.Sector == 247),
            "the eighth descriptor's own ID 247 is on the track with its data field");

        var data7 = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 7);
        Check(data7.ReadTicks == 16_384 * 32,
            "sector 7 keeps its declared 16,384 µs read time", $"{data7.ReadTicks} ticks");
        Check(map.Mask is { Length: > 0 } values && values[data7.Start + 1] == 0x7F
              && values[data7.Start + 2] == 0xFF,
            "the fuzzy mask lands at sector 7's data field, not one byte off");

        var bench = new Bench(LoadMedia("descriptor-only-ids.stx", bytes));
        long head = HeadInstant(bench, bench.SpinUp(), 0);
        bench.ReadSector(247, head);
        var tr247 = WaitTransfer(bench, head);
        Check(tr247 is not null, "the controller finds sector 247 in the synthetic track");
        if (tr247 is { } transfer247)
        {
            var got = Collect(bench, DataBytes, transfer247.Start);
            var expected = Payload(247, DataBytes);
            Check(got.AsSpan().SequenceEqual(expected),
                "sector 247's payload is the descriptor's own bytes, in order");
        }

        var first = ReadFuzzy7(bench);
        var second = ReadFuzzy7(bench);
        Check(Enumerable.Range(20, 489).All(index => (first[index] & 0x7F) == 0x68 && (second[index] & 0x7F) == 0x68),
            "the weak-bit sector's low seven bits stay 0x68 on both reads");
        Check(Enumerable.Range(20, 489).Any(index => first[index] != second[index]),
            "and the two reads differ at the mask's unstable bit-7 positions");

        Console.WriteLine();
    }

    static Floppy.ReadTransfer? WaitTransfer(Bench bench, long at)
    {
        long deadline = at + 5 * Floppy.RevolutionTicks;
        while (bench.Fdc.Running && bench.Fdc.Transfer is null && bench.Now < deadline)
        {
            bench.Run(bench.Now + 1_000);
        }

        return bench.Fdc.Transfer;
    }

    static byte[] ReadFuzzy7(Bench bench)
    {
        long at = bench.Now;
        long index = bench.Drive.IndexAt(at);
        long start = index;
        while (start < at)
        {
            start += Floppy.RevolutionTicks;
        }

        bench.Fdc.SelectDrive(start, true);
        bench.Fdc.SelectSide(start, false);
        bench.Fdc.SelectDensity(start, true);
        bench.Write(Floppy.TrackRegisterIndex, 0, start);
        bench.Write(Floppy.SectorRegisterIndex, 7, start);
        bench.Write(Floppy.CommandRegister, 0x88, start);
        var transfer = WaitTransfer(bench, start);
        return transfer is { } found ? Collect(bench, DataBytes, found.Start) : [];
    }

    // =========================================================================================
    // #342 — fuzzy table alignment and simple-track fuzzyCount.
    // =========================================================================================
    static void FuzzyPointers()
    {
        Console.WriteLine("#342 — fuzzy pointers: the RNF+fuzzy descriptor owns its slice, and a simple track skips fuzzyCount");

        // Sector-only track: sector 2 is RNF+fuzzy, sector 3 is fuzzy. The table has two 512-byte
        // slices; Steem's pointer advances for sector 2 even though it has no data field.
        {
            var maskA = MaskBytes(0xFE, salt: 1);
            var maskB = MaskBytes(0xFD, salt: 2);
            var payloads = new byte[9 * DataBytes];
            var descriptors = new List<byte>();
            for (int sector = 1; sector <= 9; sector++)
            {
                Payload(sector, DataBytes).CopyTo(payloads, (sector - 1) * DataBytes);
                int status = sector switch
                {
                    2 => FlagRnf | FlagFuzzy,
                    3 => FlagFuzzy,
                    _ => 0
                };
                int slot = Slot(sector);
                AddDescriptor(
                    descriptors,
                    dataOffset: (uint)((sector - 1) * DataBytes),
                    bitPosition: (slot + 16) * 8,
                    readTime: 0,
                    sector: sector,
                    sizeCode: 2,
                    status: status);
            }

            var fuzzy = new byte[1024];
            maskA.CopyTo(fuzzy, 0);
            maskB.CopyTo(fuzzy, DataBytes);
            var bytes = StxBytes(trackFlags: 1, sectorCount: 9, mfmSize: TrackBytes, descriptors, fuzzy, image: null, payloads);
            var map = StxReader.Read(bytes).Tracks[0];
            var mask = map.Mask;

            int sector2Start = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 2).Start + 1;
            int sector3Start = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 3).Start + 1;

            bool secondGetsB = mask is { Length: > 0 };
            bool firstStaysStable = mask is { Length: > 0 };
            if (mask is { Length: > 0 } values)
            {
                for (int index = 0; index < DataBytes; index++)
                {
                    secondGetsB &= values[sector3Start + index] == maskB[index];
                    firstStaysStable &= values[sector2Start + index] == TrackAssembler.Stable;
                }
            }

            Check(secondGetsB,
                "a fuzzy sector after an RNF+fuzzy descriptor gets the second table slice, not the first");
            Check(firstStaysStable,
                "and the RNF+fuzzy descriptor's own data field takes no mask bytes");
        }

        // A simple track (flag bit 0 clear) with a nonzero fuzzyCount: payloads begin after it.
        {
            const int fuzzyCount = 77;
            var fuzzy = new byte[fuzzyCount];
            Array.Fill(fuzzy, (byte)0x5A);
            var payloads = new byte[9 * DataBytes];
            for (int sector = 1; sector <= 9; sector++)
            {
                Payload(100 + sector, DataBytes).CopyTo(payloads, (sector - 1) * DataBytes);
            }

            var bytes = StxBytes(trackFlags: 0, sectorCount: 9, mfmSize: TrackBytes, descriptors: [], fuzzy, image: null, payloads);
            var map = StxReader.Read(bytes).Tracks[0];
            var dataBlock = map.Blocks.First(block => block.Kind == BlockKind.Data && block.Sector == 1);
            var firstPayload = map.Bytes.AsSpan(dataBlock.Start + 1, DataBytes);
            Check(firstPayload.SequenceEqual(Payload(101, DataBytes)),
                "a simple track with fuzzyCount 77 starts its sector payloads after those 77 bytes",
                $"sector 1 byte 0 = ${firstPayload[0]:X2}, expected ${Payload(101, DataBytes)[0]:X2}");

            var media = LoadMedia("simple-fuzzy.stx", bytes);
            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(1, at);
            int mark = Slot(1) + 59;
            long dataStart = at + (long)(mark + 1) * Floppy.ByteTicks;
            var bytesRead = Collect(bench, 514, dataStart);
            long end = dataStart + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check(bytesRead.AsSpan(0, DataBytes).SequenceEqual(Payload(101, DataBytes))
                  && (status & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
                "and the FDC reads its shifted sector 1 cleanly through the media", $"status = ${status:X2}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // #344 — duplicate sector IDs keep distinct fields, flags, masks, times and sites.
    // =========================================================================================
    static void DuplicateIds()
    {
        Console.WriteLine("#344 — two descriptors naming one sector ID stay two fields");

        // One track image, two descriptors both sector 1: A at 60, B at 900, distinct payloads,
        // distinct flags (CRC+fuzzy vs deleted+fuzzy), read times and mask slices, payloads held
        // outside the image so each site's mirror is its own field.
        {
            const int slotA = 60;
            const int slotB = 900;
            var payloadA = Payload(41, DataBytes);
            var payloadB = Payload(42, DataBytes);
            var image = NewImage();
            var fieldA = WriteField(image, slotA, 0, 0, 1, 2, payloadA, out _, out int markA);
            var fieldB = WriteField(image, slotB, 0, 0, 1, 2, payloadB, out _, out int markB);

            var external = new byte[2 * DataBytes];
            payloadA.CopyTo(external, 0);
            payloadB.CopyTo(external, DataBytes);

            var maskA = MaskBytes(0xFE, salt: 3);
            var maskB = MaskBytes(0xFD, salt: 4);
            var fuzzy = new byte[2 * DataBytes];
            maskA.CopyTo(fuzzy, 0);
            maskB.CopyTo(fuzzy, DataBytes);

            var descriptors = new List<byte>();
            AddDescriptor(descriptors, 2u + (uint)image.Length, fieldA, 15_000, 1, 2, FlagCrc | FlagFuzzy);
            AddDescriptor(descriptors, 2u + (uint)image.Length + DataBytes, fieldB, 16_000, 1, 2, FlagDeleted | FlagFuzzy);

            var bytes = StxBytes(trackFlags: 0x41, sectorCount: 2, mfmSize: TrackBytes, descriptors, fuzzy, image, external);
            var build = StxReader.Read(bytes);
            var map = build.Tracks[0];

            var idams = map.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector == 1).OrderBy(block => block.Start).ToArray();
            var datas = map.Blocks.Where(block => block.Kind == BlockKind.Data && block.Sector == 1).OrderBy(block => block.Start).ToArray();
            Check(idams.Length == 2 && datas.Length == 2
                  && idams[0].Start == slotA + 15 && idams[1].Start == slotB + 15
                  && datas[0].Start == markA && datas[1].Start == markB,
                "the map carries two ID and two data blocks for sector 1, at their descriptor positions",
                $"{idams.Length} ID, {datas.Length} data");

            Check(idams[0].Flags == (BlockFlags.CrcError | BlockFlags.Fuzzy)
                  && idams[1].Flags == (BlockFlags.Deleted | BlockFlags.Fuzzy)
                  && datas[0].Flags == (BlockFlags.CrcError | BlockFlags.Fuzzy)
                  && datas[1].Flags == (BlockFlags.Deleted | BlockFlags.Fuzzy),
                "each descriptor's flags stay on its own ID and data blocks (no union across the duplicate)",
                $"{idams[0].Flags} / {idams[1].Flags}");

            Check(datas[0].ReadTicks == 15_000 * 32 && datas[1].ReadTicks == 16_000 * 32,
                "each duplicate keeps its own declared ReadTime",
                $"{datas[0].ReadTicks} and {datas[1].ReadTicks} ticks");

            bool masksDistinct = map.Mask is { Length: > 0 };
            if (map.Mask is { Length: > 0 } mask)
            {
                for (int index = 0; index < DataBytes && masksDistinct; index++)
                {
                    masksDistinct = mask[markA + 1 + index] == maskA[index]
                        && mask[markB + 1 + index] == maskB[index];
                }
            }

            Check(masksDistinct,
                "each duplicate's fuzzy slice lands on its own data field");

            int trackData = 16 + 16 + (2 * 16) + (2 * DataBytes); // header + track header + descriptors + fuzzy
            int imageStart = trackData + 2;
            var sites = build.Sites.Where(site => site.Track == 0 && site.Side == 0 && site.Sector == 1).ToArray();
            Check(sites.Length == 2
                  && sites[0].Mirror == imageStart + markA + 1
                  && sites[1].Mirror == imageStart + markB + 1
                  && sites[0].Offset != sites[1].Offset,
                "the store records two distinct sites, each mirroring its own data field",
                string.Join("; ", sites.Select(site => $"offset {site.Offset} → mirror {site.Mirror}")));
        }

        // The FDC picks the nearest duplicate ahead of the head: head before A reads A, head between reads B.
        {
            const int slotA = 60;
            const int slotB = 900;
            var payloadA = Payload(51, DataBytes);
            var payloadB = Payload(52, DataBytes);
            var image = NewImage();
            var fieldA = WriteField(image, slotA, 0, 0, 1, 2, payloadA, out _, out int markA);
            var fieldB = WriteField(image, slotB, 0, 0, 1, 2, payloadB, out _, out int markB);
            var descriptors = new List<byte>();
            AddDescriptor(descriptors, (uint)(2 + markA + 1), fieldA, 0, 1, 2, 0);
            AddDescriptor(descriptors, (uint)(2 + markB + 1), fieldB, 0, 1, 2, 0);
            var bytes = StxBytes(trackFlags: 0x41, sectorCount: 2, mfmSize: TrackBytes, descriptors, fuzzy: null, image, payloads: null);

            var media = LoadMedia("duplicates-fdc.stx", bytes);

            var benchA = new Bench(media);
            long atA = HeadInstant(benchA, benchA.SpinUp(), 0);
            benchA.ReadSector(1, atA);
            var readA = Collect(benchA, 514, atA + (long)(markA + 1) * Floppy.ByteTicks);
            long endA = atA + (long)(markA + 1) * Floppy.ByteTicks + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            benchA.Run(endA + 1);
            Check(readA.AsSpan(0, DataBytes).SequenceEqual(payloadA)
                  && (benchA.Fdc.Status(endA + 1) & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
                "from the index the FDC reads the duplicate nearest ahead — field A",
                $"first byte ${readA[0]:X2}, expected ${payloadA[0]:X2}");

            var benchB = new Bench(media);
            long atB = HeadInstant(benchB, benchB.SpinUp(), 700);
            benchB.ReadSector(1, atB);
            var readB = Collect(benchB, 514, atB + (long)(markB + 1 - 700) * Floppy.ByteTicks);
            long endB = atB + (long)(markB + 1 - 700) * Floppy.ByteTicks + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            benchB.Run(endB + 1);
            Check(readB.AsSpan(0, DataBytes).SequenceEqual(payloadB)
                  && (benchB.Fdc.Status(endB + 1) & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
                "from a head between the two fields it reads the next one — field B",
                $"first byte ${readB[0]:X2}, expected ${payloadB[0]:X2}");
        }

        // Steem's RNF duplicate retry (`disk_stx.cpp:113-116`): the nearer descriptor says RNF and
        // the farther one is usable; the search walks past the RNF record to the usable duplicate.
        // Hatari would return RNF on the nearest; this row follows Steem and records the difference.
        {
            const int slotA = 60;
            const int slotB = 900;
            var payloadA = Payload(61, DataBytes);
            var payloadB = Payload(62, DataBytes);
            var image = NewImage();
            var fieldA = WriteField(image, slotA, 0, 0, 1, 2, payloadA, out _, out int markA);
            var fieldB = WriteField(image, slotB, 0, 0, 1, 2, payloadB, out _, out int markB);
            var descriptors = new List<byte>();
            AddDescriptor(descriptors, (uint)(2 + markA + 1), fieldA, 0, 1, 2, FlagRnf);
            AddDescriptor(descriptors, (uint)(2 + markB + 1), fieldB, 0, 1, 2, 0);
            var bytes = StxBytes(trackFlags: 0x41, sectorCount: 2, mfmSize: TrackBytes, descriptors, fuzzy: null, image, payloads: null);
            var media = LoadMedia("duplicates-rnf.stx", bytes);

            var bench = new Bench(media);
            long at = HeadInstant(bench, bench.SpinUp(), 0);
            bench.ReadSector(1, at);
            var read = Collect(bench, 514, at + (long)(markB + 1) * Floppy.ByteTicks);
            long end = at + (long)(markB + 1) * Floppy.ByteTicks + 514L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
            bench.Run(end + 1);
            byte status = (byte)bench.Fdc.Status(end + 1);
            Check(read.AsSpan(0, DataBytes).SequenceEqual(payloadB)
                  && (status & (FdcStatus.RecordNotFound | FdcStatus.CrcError)) == 0,
                "an RNF nearest duplicate is skipped for the next usable duplicate (Steem's retry; Hatari differs)",
                $"first byte ${read[0]:X2}, status = ${status:X2}");
        }

        // A sector-only duplicate has one slot per sector number: refused with its reason, never
        // silently keeping one payload.
        {
            var payloads = new byte[9 * DataBytes];
            var descriptors = new List<byte>();
            for (int sector = 1; sector <= 9; sector++)
            {
                int id = sector == 8 ? 1 : sector;      // sector 1 appears twice
                Payload(sector, DataBytes).CopyTo(payloads, (sector - 1) * DataBytes);
                int slot = Slot(sector);
                AddDescriptor(descriptors, (uint)((sector - 1) * DataBytes), (slot + 16) * 8, 0, id, 2, 0);
            }

            var bytes = StxBytes(trackFlags: 1, sectorCount: 9, mfmSize: TrackBytes, descriptors, fuzzy: null, image: null, payloads);
            string reason = "(no exception)";
            try
            {
                StxReader.Read(bytes);
                reason = "the load succeeded";
            }
            catch (ImageLoadException exception)
            {
                reason = exception.Reason;
            }

            Check(reason.Contains("repeat sector 1", StringComparison.OrdinalIgnoreCase),
                "a sector-only track with a repeated ID is refused with a named reason",
                reason);
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // #494 — a field whose span crosses the index wraps around the track's end.
    // =========================================================================================
    static void IndexCrossing()
    {
        Console.WriteLine("#494 — a sector that crosses the index is placed around the track, not dropped");

        // The Xenon II disk 2 shape: a track image whose hidden-sync bytes give no decodable field
        // (all $4E here), one sector whose ID fits at the very end (byte 6 223 of 6 250) and whose
        // data field wraps to the track's start (data mark byte 17, payload bytes 18..529, CRC
        // 530..531), the payload appended after the image as the file's dataOffset names it.
        const int wrappedStart = TrackBytes - 42;
        var payload1 = Payload(1, DataBytes);
        var payload2 = Payload(2, DataBytes);
        var image = NewImage();
        var payloads = new byte[2 * DataBytes];
        payload1.CopyTo(payloads, 0);
        payload2.CopyTo(payloads, DataBytes);
        var descriptors = new List<byte>();
        AddDescriptor(descriptors, 2u + (uint)image.Length, (wrappedStart + 16) * 8, 16_404, 1, 2, 0);
        AddDescriptor(descriptors, 2u + (uint)image.Length + DataBytes, (Slot(2) + 16) * 8, 16_000, 2, 2, 0);
        var bytes = StxBytes(trackFlags: 0x41, sectorCount: 2, mfmSize: TrackBytes, descriptors, fuzzy: null, image, payloads);

        var media = LoadMedia("index-crossing.stx", bytes);
        var map = media.GetTrack(0, 0)!;
        Block? wrapped = map.Blocks.Where(block => block.Kind == BlockKind.Data && block.Sector == 1)
            .Cast<Block?>().FirstOrDefault();
        Check(wrapped is { Start: 17 },
            "the index-crossing sector's field is placed around the track: its data mark wraps to byte 17",
            wrapped is null ? "no Data block for sector 1" : $"Data block at offset {wrapped.Value.Start}");
        Check(wrapped is { ReadTicks: 16_404 * 32 },
            "and the descriptor's ReadTime reaches the wrapped field's own data block",
            wrapped is null ? "no Data block" : $"ReadTicks = {wrapped.Value.ReadTicks}");
        Block? wrappedId = map.Blocks.Where(block => block.Kind == BlockKind.Idam && block.Sector == 1)
            .Cast<Block?>().FirstOrDefault();
        Check(wrappedId is { } idBlock && idBlock.Start == wrappedStart + 15,
            "its ID field sits at the track's end, its ID naming the sector across the wrap",
            wrappedId is null ? "no Idam block for sector 1" : $"Idam block at offset {wrappedId.Value.Start}");

        // The controller's own read: head at mid-track, so the ID is found in this revolution and
        // the wrapped data mark in the next one — the data mark at byte 17 is
        // (17 + 1 − 3 125 + 6 250) = 3 143 bytes after the head.
        var bench = new Bench(media);
        long at = HeadInstant(bench, bench.SpinUp(), 3125);
        bench.ReadSector(1, at);
        long dataStart = at + 3143L * Floppy.ByteTicks;
        const long declaredTicks = 16_404L * 32;
        Check(bench.Fdc.DataByteInstant(0) == dataStart
              && bench.Fdc.DataByteInstant(512) == dataStart + declaredTicks,
            "the wrapped sector's declared ReadTime spans its 512 data bytes from the wrapped mark",
            $"byte 0 at {bench.Fdc.DataByteInstant(0):N0}, CRC at {bench.Fdc.DataByteInstant(512):N0}");

        var bytesRead = new byte[514];
        for (int index = 0; index < bytesRead.Length; index++)
        {
            long instant = bench.Fdc.DataByteInstant(index) + 64;
            bench.Run(instant);
            bytesRead[index] = (byte)bench.Read(Floppy.DataRegister, instant);
        }

        long end = dataStart + declaredTicks + 2L * Floppy.ByteTicks + Floppy.CompletionDelayTicks;
        bench.Run(end - 1);
        bool busyBefore = bench.Fdc.Running;
        bench.Run(end);
        byte status = (byte)bench.Fdc.Status(end + 1);
        Check(busyBefore && !bench.Fdc.Running && (status & (FdcStatus.CrcError | FdcStatus.RecordNotFound)) == 0,
            "the FDC reads the index-crossing sector cleanly: ends after its declared span, no RNF, no CRC",
            $"BUSY at {end - 1:N0}, ended at {end:N0}, status = ${status:X2}");
        Check(bytesRead.AsSpan(0, DataBytes).SequenceEqual(payload1),
            "and its 512 payload bytes are the descriptor's, in order");

        // #501 — the data start is anchored to the revolution the ID was found in. The transfer
        // fetches by offset, so the bytes and the status are clean even when the instant starts a
        // revolution early; the witness is the instant itself. Two heads in the arc between a
        // sector's ID and its data mark: a wrapped one at byte 0 (ID 6 223 → mark 17 → data 18,
        // a pass later) and the linear sector 2 at byte 690 (ID 689 → mark 733 → data 734).
        var wrappedPhase = new Bench(media);
        long wrappedAt = HeadInstant(wrappedPhase, wrappedPhase.SpinUp(), 0);
        wrappedPhase.ReadSector(1, wrappedAt);
        long wrappedExpected = wrappedAt + (TrackBytes + 18L) * Floppy.ByteTicks;
        Check(wrappedPhase.Fdc.DataByteInstant(0) == wrappedExpected,
            "a read from head byte 0 starts the index-crossing sector's data one pass later",
            $"byte 0 at +{(wrappedPhase.Fdc.DataByteInstant(0) - wrappedAt) / Floppy.ByteTicks} bytes, expected +{TrackBytes + 18}");

        var linearPhase = new Bench(media);
        long linearAt = HeadInstant(linearPhase, linearPhase.SpinUp(), 690);
        linearPhase.ReadSector(2, linearAt);
        long linearExpected = linearAt + (TrackBytes + 734L - 690) * Floppy.ByteTicks;
        Check(linearPhase.Fdc.DataByteInstant(0) == linearExpected,
            "a linear read from a head between the ID and its data mark waits for the next ID pass",
            $"byte 0 at +{(linearPhase.Fdc.DataByteInstant(0) - linearAt) / Floppy.ByteTicks} bytes, expected +{TrackBytes + 734 - 690}");
    }

    // =========================================================================================
    // #702 — a placed field keeps its descriptor's size code (the image's sync is not byte-aligned).
    // =========================================================================================
    static void PlacedSizes()
    {
        Console.WriteLine("#702 — a placed field keeps its descriptor's size code");

        // The Lemmings shape: a track image whose sync runs are not byte-aligned (all $4E here, so
        // no field is described at all), one sector placed from its descriptor's bitPosition with
        // IdSize = 3 and a 1024-byte external payload.
        {
            var payload = Payload(71, 1_024);
            var image = NewImage();
            var descriptors = new List<byte>();
            const int start = 300;
            AddDescriptor(descriptors, 2u + (uint)image.Length, (start + 16) * 8, 0, 101, 3, 0);
            var bytes = StxBytes(0x41, 1, TrackBytes, descriptors, fuzzy: null, image, payload);

            var media = LoadMedia("placed-1024.stx", bytes);
            var map = media.GetTrack(0, 0)!;
            Block? idField = map.Blocks.Where(block => block.Kind == BlockKind.IdField && block.Sector == 101)
                .Cast<Block?>().FirstOrDefault();
            Check(idField is { } id && map.Bytes[id.Start + 3] == 3,
                "the placed field's ID carries its descriptor's size code 3 (1024 bytes), not 2",
                idField is null ? "no IdField block for sector 101" : $"ID size byte = {map.Bytes[idField.Value.Start + 3]}");
            Block? dataBlock = map.Blocks.Where(block => block.Kind == BlockKind.Data && block.Sector == 101)
                .Cast<Block?>().FirstOrDefault();
            Check(dataBlock is { Length: 1 + 1_024 },
                "a placed 1024-byte field describes 1025 bytes (mark + payload)",
                dataBlock is null ? "no Data block for sector 101" : $"{dataBlock.Value.Length} bytes");
            Check(dataBlock is { } data && map.Bytes.AsSpan(data.Start + 1, 1_024).SequenceEqual(payload),
                "all 1024 descriptor payload bytes are placed into the field");
            if (dataBlock is { } block)
            {
                var covered = new byte[4 + 1_024];
                covered[0] = Sync; covered[1] = Sync; covered[2] = Sync;
                covered[3] = map.Bytes[block.Start];
                payload.CopyTo(covered, 4);
                ushort expected = Crc16(covered);
                int crc = (map.Bytes[block.Start + 1 + 1_024] << 8) | map.Bytes[block.Start + 2 + 1_024];
                Check(crc == expected, "and the field's CRC bytes follow the placed 1024-byte payload",
                    $"${crc:X4} against ${expected:X4}");
            }
        }

        // The same field placed around the circle (#494's shape): its 1024-byte payload wraps the index.
        {
            var payload = Payload(72, 1_024);
            var image = NewImage();
            var descriptors = new List<byte>();
            int wrappedStart = TrackBytes - 42;
            AddDescriptor(descriptors, 2u + (uint)image.Length, (wrappedStart + 16) * 8, 0, 1, 3, 0);
            var bytes = StxBytes(0x41, 1, TrackBytes, descriptors, fuzzy: null, image, payload);

            var media = LoadMedia("placed-1024-circular.stx", bytes);
            var map = media.GetTrack(0, 0)!;
            Block? idField = map.Blocks.Where(block => block.Kind == BlockKind.IdField && block.Sector == 1)
                .Cast<Block?>().FirstOrDefault();
            Check(idField is { } id && map.Bytes[id.Start + 3] == 3,
                "the index-crossing placed field's ID also carries size code 3",
                idField is null ? "no IdField block for sector 1" : $"ID size byte = {map.Bytes[idField.Value.Start + 3]}");
            Block? dataBlock = map.Blocks.Where(block => block.Kind == BlockKind.Data && block.Sector == 1)
                .Cast<Block?>().FirstOrDefault();
            Check(dataBlock is { Start: 17, Length: 1 + 1_024 },
                "its data field wraps to byte 17 and describes 1025 bytes",
                dataBlock is null ? "no Data block for sector 1" : $"Data block at {dataBlock.Value.Start}, {dataBlock.Value.Length} bytes");
            Check(dataBlock is { } data && map.Bytes.AsSpan(data.Start + 1, 1_024).SequenceEqual(payload),
                "and all 1024 placed payload bytes wrap around the index in order");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // #735 — a stored TrackImageSize shorter than MfmSize is the track's own length.
    // =========================================================================================
    static void ShortImageTracks()
    {
        Console.WriteLine("#735 — a stored TrackImageSize shorter than MfmSize is the track's own length");

        // 1 byte short (6 251 against 6 252), the shape fourteen Speedball 2 tracks have: the
        // image's last payload byte is the track's last byte and the revision-2 timing record
        // starts immediately after the image. A reader that still takes MfmSize bytes swallows
        // the timing record's first byte into the map and reads a track one byte too long.
        {
            const int mfm = 6_252;
            const int imageSize = mfm - 1;
            var payload = Payload(35, DataBytes);
            var image = new byte[imageSize];
            Array.Fill(image, Gap);
            const int at = 5_677; // its field's CRC ends at the image's last byte
            int bitPosition = WriteField(image, at, 0, 0, 1, 2, payload, out _, out int markAt);
            ushort fieldCrc = Crc16(image.AsSpan(markAt - 3, 4 + DataBytes));

            var descriptors = new List<byte>();
            // dataOffset names the field inside the image; the sync-less image header is 2 bytes.
            AddDescriptor(descriptors, 2u + (uint)(markAt + 1), bitPosition, 16_000, 1, 2, status: 1);

            const int entries = DataBytes / 16;
            var timing = new List<byte>();
            AddLE16(timing, 0);                 // TimingFlags
            AddLE16(timing, 4 + (entries * 2)); // TimingSize, the whole record
            for (int entry = 0; entry < entries; entry++)
            {
                int value = 0x0100 + (entry * 0x0011);
                timing.Add((byte)(value >> 8));
                timing.Add((byte)value);
            }

            var bytes = StxBytes(0x41, 1, mfm, descriptors, fuzzy: null, image, payloads: null,
                trailing: timing.ToArray());
            var media = LoadAccepted("short-1.stx", bytes, "a track whose image is 1 byte shorter than MfmSize is accepted");
            if (media is not null)
            {
                var map = media.GetTrack(0, 0)!;
                Check(map.Length == imageSize,
                    "a track whose image is 1 byte shorter than MfmSize keeps its stored 6 251-byte length",
                    $"{map.Length} bytes (MfmSize {mfm})");
                Check(map.Length > 0 && map.Bytes[^1] == (byte)(fieldCrc & 0xFF),
                    "and its last byte is the field's own CRC low byte, not the timing record's first byte",
                    map.Length > 0 ? $"${map.Bytes[^1]:X2}, expected ${(byte)(fieldCrc & 0xFF):X2}" : "empty map");
                var payloadRead = map.DataField(1);
                Check(payloadRead.Length == DataBytes && payloadRead[DataBytes - 1] == payload[DataBytes - 1],
                    "the sector's last payload byte is intact",
                    payloadRead.Length == DataBytes
                        ? $"byte 511 = ${payloadRead[DataBytes - 1]:X2}, expected ${payload[DataBytes - 1]:X2}"
                        : $"{payloadRead.Length} bytes");

                Block dataBlock = map.Blocks.FirstOrDefault(block => block.Kind == BlockKind.Data && block.Sector == 1);
                bool timingOk = false;
                if (dataBlock.Timing is { } table && table.Length == entries)
                {
                    timingOk = true;
                    for (int entry = 0; entry < entries && timingOk; entry++)
                    {
                        timingOk = table[entry] == 0x0100 + (entry * 0x0011);
                    }
                }

                Check(timingOk,
                    "and the revision-2 timing table is parsed from the true image end",
                    dataBlock.Timing is { } t && t.Length == entries
                        ? $"entry 0 ${t[0]:X4}, entry {entries - 1} ${t[entries - 1]:X4}"
                        : "no timing table");
            }
        }

        // 21 bytes short (6 227 against 6 248), Speedball 2's track 0 shape, in the 4-byte sync
        // header form its tracks use; nine 512-byte sectors fill the image before its end.
        {
            const int mfm = 6_248;
            const int imageSize = mfm - 21;
            var image = new byte[imageSize];
            Array.Fill(image, Gap);
            var descriptors = new List<byte>();
            var payloads = new byte[9][];
            for (int sector = 1; sector <= 9; sector++)
            {
                payloads[sector - 1] = Payload(50 + sector, DataBytes);
                int bitPosition = WriteField(image, Slot(sector), 0, 0, sector, 2, payloads[sector - 1],
                    out int payloadOffset, out _);
                // The sync header is 4 bytes: syncPosition then imageSize, then the image.
                AddDescriptor(descriptors, 4u + (uint)payloadOffset, bitPosition, 0, sector, 2, 0);
            }

            var bytes = StxBytes(0xC1, 9, mfm, descriptors, fuzzy: null, image, payloads: null,
                imageSync: true);
            var media = LoadAccepted("short-21.stx", bytes, "a track whose image is 21 bytes shorter than MfmSize is accepted");
            if (media is not null)
            {
                var map = media.GetTrack(0, 0)!;
                Check(map.Length == imageSize,
                    "a track whose image is 21 bytes shorter than MfmSize keeps its stored 6 227-byte length",
                    $"{map.Length} bytes (MfmSize {mfm})");

                bool intact = true;
                for (int sector = 1; sector <= 9 && intact; sector++)
                {
                    var read = map.DataField(sector);
                    intact = read.Length == DataBytes && read.SequenceEqual(payloads[sector - 1]);
                }

                Check(intact, "and all nine sectors read their payloads intact",
                    $"last sector's byte 511 = ${map.DataField(9)[DataBytes - 1]:X2}, expected ${payloads[8][DataBytes - 1]:X2}");
            }

            // The genuinely truncated cases are still refused: the stored image running past the
            // file, and a track block running past it.
            var oversized = (byte[])bytes.Clone();
            const int storedSizeAt = 16 + 16 + (9 * 16) + 2; // syncPosition(2) then imageSize
            const int oversizedSize = 6_500;
            oversized[storedSizeAt] = (byte)(oversizedSize & 0xFF);
            oversized[storedSizeAt + 1] = (byte)(oversizedSize >> 8);
            string? truncated = Refusal(oversized, "short-21-oversized.stx");
            Check(truncated is not null && truncated.Contains("past the file"),
                "a stored image running past the end of the file is still refused",
                truncated ?? "loaded");

            var pastBlock = (byte[])bytes.Clone();
            uint huge = (uint)bytes.Length + 1_000;
            pastBlock[16] = (byte)huge;
            pastBlock[17] = (byte)(huge >> 8);
            pastBlock[18] = (byte)(huge >> 16);
            pastBlock[19] = (byte)(huge >> 24);
            string? block = Refusal(pastBlock, "short-21-past-block.stx");
            Check(block is not null && block.Contains("runs past the end of the file"),
                "and a track block running past the end of the file is still refused",
                block ?? "loaded");
        }

        Console.WriteLine();
    }

    static DiskMedia? LoadAccepted(string name, byte[] bytes, string what)
    {
        try
        {
            return LoadMedia(name, bytes);
        }
        catch (ImageLoadException exception)
        {
            Check(false, what, exception.Reason);
            return null;
        }
    }

    static string? Refusal(byte[] bytes, string name)
    {
        try
        {
            LoadMedia(name, bytes);
            return null;
        }
        catch (ImageLoadException exception)
        {
            return exception.Reason;
        }
    }

    // =========================================================================================
    // Fixtures.
    // =========================================================================================

    static byte[] NewImage()
    {
        var image = new byte[TrackBytes];
        Array.Fill(image, Gap);
        return image;
    }

    static int Slot(int sector) => IndexGapBytes + (sector - 1) * SectorBytes;

    static byte[] Payload(int seed, int length)
    {
        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
        {
            bytes[index] = (byte)((seed * 37 + index * 7 + (index / 128) * 3) % 0x7F);
        }

        return bytes;
    }

    static byte[] MaskBytes(byte evenByte, int salt)
    {
        var mask = new byte[DataBytes];
        for (int index = 0; index < mask.Length; index++)
        {
            mask[index] = (byte)((index + salt) % 3 == 0 ? evenByte : 0xFF);
        }

        return mask;
    }

    /// <summary>
    /// One sector's field written into a track image: 12 × $00, A1 A1 A1, $FE, the ID and its CRC,
    /// 22 gap bytes, 12 × $00, A1 A1 A1, the mark, the payload and its CRC. Returns the descriptor's
    /// bit position (the byte after $FE × 8) and the data mark's offset.
    /// </summary>
    static int WriteField(
        byte[] image,
        int at,
        int track,
        int side,
        int sector,
        int sizeCode,
        byte[] payload,
        out int payloadOffset,
        out int markOffset,
        bool corruptCrc = false)
    {
        int dataBytes = 128 << (sizeCode & 3);
        Array.Fill(image, Zero, at, 12);
        int idam = at + 15;
        image[idam - 3] = Sync;
        image[idam - 2] = Sync;
        image[idam - 1] = Sync;
        image[idam] = Idam;
        image[idam + 1] = (byte)track;
        image[idam + 2] = (byte)side;
        image[idam + 3] = (byte)sector;
        image[idam + 4] = (byte)sizeCode;
        ushort crc = Crc16(image.AsSpan(idam - 3, 8));
        image[idam + 5] = (byte)(crc >> 8);
        image[idam + 6] = (byte)crc;

        Array.Fill(image, Zero, idam + 29, 12);
        int dam = at + 59;
        image[dam - 3] = Sync;
        image[dam - 2] = Sync;
        image[dam - 1] = Sync;
        image[dam] = Dam;
        payload.CopyTo(image, dam + 1);
        crc = Crc16(image.AsSpan(dam - 3, 4 + dataBytes));
        if (corruptCrc)
        {
            crc ^= 0x0100;
        }

        image[dam + 1 + dataBytes] = (byte)(crc >> 8);
        image[dam + 2 + dataBytes] = (byte)crc;

        payloadOffset = dam + 1;
        markOffset = dam;
        return (idam + 1) * 8;
    }

    /// <summary>One sector descriptor: 4-byte data offset, 2-bit position, 2-read time, 6 ID bytes, status, reserved.</summary>
    static void AddDescriptor(
        List<byte> descriptors,
        uint dataOffset,
        int bitPosition,
        int readTime,
        int sector,
        int sizeCode,
        int status,
        int track = 0,
        int side = 0)
    {
        AddLE32(descriptors, dataOffset);
        AddLE16(descriptors, bitPosition);
        AddLE16(descriptors, readTime);
        descriptors.Add((byte)track);
        descriptors.Add((byte)side);
        descriptors.Add((byte)sector);
        descriptors.Add((byte)sizeCode);
        descriptors.Add(0xCA);
        descriptors.Add(0x6F);
        descriptors.Add((byte)status);
        descriptors.Add(0);
    }

    /// <summary>A Pasti file: the 16-byte header, one track block and its body.</summary>
    static byte[] StxBytes(
        int trackFlags,
        int sectorCount,
        int mfmSize,
        List<byte> descriptors,
        byte[]? fuzzy,
        byte[]? image,
        byte[]? payloads,
        byte[]? trailing = null,
        bool imageSync = false)
    {
        var body = new List<byte>();
        body.AddRange(descriptors);
        if (fuzzy is { Length: > 0 })
        {
            body.AddRange(fuzzy);
        }

        if (image is not null)
        {
            if (imageSync)
            {
                AddLE16(body, 0);               // syncPosition
            }

            AddLE16(body, image.Length);
            body.AddRange(image);
        }

        if (payloads is { Length: > 0 })
        {
            body.AddRange(payloads);
        }

        if (trailing is { Length: > 0 })
        {
            body.AddRange(trailing);
        }

        var bytes = new List<byte>();
        bytes.AddRange("RSY\0"u8.ToArray());
        AddLE16(bytes, 3);
        AddLE16(bytes, 1);
        AddLE16(bytes, 0);
        bytes.Add(1);                                   // one track
        bytes.Add(2);                                   // revision
        AddLE32(bytes, 0);
        AddLE32(bytes, (uint)(16 + body.Count));        // track block size
        AddLE32(bytes, (uint)(fuzzy?.Length ?? 0));     // fuzzy count
        AddLE16(bytes, sectorCount);
        AddLE16(bytes, trackFlags);
        AddLE16(bytes, mfmSize);
        bytes.Add(0);                                   // track 0, side 0
        bytes.Add(0);
        bytes.AddRange(body);
        return bytes.ToArray();
    }

    /// <summary>An image-track file from descriptors whose data offsets already name the image's payloads.</summary>
    static byte[] ImageStx(
        byte[] image,
        (int BitPosition, int SizeCode, int ReadTime, int Sector)[] descriptors,
        byte[]? payloads)
    {
        var table = new List<byte>();
        foreach (var (bitPosition, sizeCode, readTime, sector) in descriptors)
        {
            int mark = (bitPosition / 8) + 43;          // bit position is after $FE; mark is 43 bytes later
            AddDescriptor(table, 2u + (uint)(mark + 1), bitPosition, readTime, sector, sizeCode, 0);
        }

        return StxBytes(0x41, descriptors.Length, TrackBytes, table, fuzzy: null, image, payloads);
    }

    sealed class FlagsFixtureData
    {
        public required byte[] Bytes { get; init; }

        public required byte[] MaskBytes { get; init; }

        public int[] Marks { get; } = new int[10];

        public byte[] Payload(int sector) => StxChecks.Payload(sector, DataBytes);
    }

    static FlagsFixtureData BuildFlagsFixture()
    {
        var payloads = new byte[9 * DataBytes];
        var descriptors = new List<byte>();
        var marks = new int[10];
        for (int sector = 1; sector <= 9; sector++)
        {
            Payload(sector, DataBytes).CopyTo(payloads, (sector - 1) * DataBytes);
            int status = sector switch
            {
                2 => FlagCrc,
                3 => FlagRnf,
                4 => FlagDeleted,
                5 => FlagFuzzy,
                _ => 0
            };
            int slot = Slot(sector);
            marks[sector] = slot + 59;
            AddDescriptor(descriptors, (uint)((sector - 1) * DataBytes), (slot + 16) * 8, 0, sector, 2, status);
        }

        var mask = MaskBytes(0xFE, salt: 0);
        var bytes = StxBytes(1, 9, TrackBytes, descriptors, mask, image: null, payloads);
        var fixture = new FlagsFixtureData { Bytes = bytes, MaskBytes = mask };
        Array.Copy(marks, fixture.Marks, marks.Length);
        return fixture;
    }

    static DiskMedia LoadMedia(string name, byte[] bytes)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return DiskImageLoader.Open(path).Media;
    }

    static byte[] Collect(Bench bench, int count, long dataStart)
    {
        var bytes = new byte[count];
        for (int index = 0; index < count; index++)
        {
            long instant = dataStart + (long)index * Floppy.ByteTicks + 64;
            bench.Run(instant);
            bytes[index] = (byte)bench.Read(Floppy.DataRegister, instant);
        }

        return bytes;
    }

    /// <summary>The instant whose head byte position is <paramref name="position"/>, at or after <paramref name="after"/>.</summary>
    static long HeadInstant(Bench bench, long after, int position)
    {
        long index = bench.Drive.IndexAt(after);
        long instant = index + (long)position * Floppy.ByteTicks;
        while (instant < after)
        {
            instant += Floppy.RevolutionTicks;
        }

        return instant;
    }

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

    static void AddLE16(List<byte> bytes, int value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
    }

    static void AddLE32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }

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

        public ushort Read(int register, long at) => Access(register, 0, false, at);

        public void Write(int register, ushort value, long at) => Access(register, value, true, at);

        public ushort Access(int register, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Fdc.Register(register, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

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
