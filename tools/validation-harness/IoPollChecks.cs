#if DEBUG
// ============================================================================================
// check-io-polls — #349: the polled-status suite. Every status byte a guest busy-waits on,
// graded through `Machine` and the CPU bus (#340's record §4 is the table).
//
// **The table is data, not code.** `tools/validation-harness/io-polled-status.tsv` carries one
// row per device/register (device, row_id, address, lane, polled_bits, release_transition,
// timeout_law, design_ref, oracle_ref); the check parses it and pins both the row count and the
// device set, so a silently dropped row is a failure rather than a smaller suite. The rows
// below then drive the machine and assert the bit/transition the row names.
//
// **The bus is the witness.** Every read or write goes through the System Control Unit's
// decode with `WorkloadDriver` (an even-address byte register needs `Byte: true`; odd
// addresses auto-select byte) on a `Machine` whose CPU is held in `stop #$2700` so grants,
// timers and the disk are all alive; the blitter row is a real 68000 program running EmuTOS's
// own `tas $FF8A3C` / `bmi.s` wait loop. Negative rows assert the concrete value beside the
// absence (status $02 with TDRE set and RDRF clear, SCNTL $00 after an empty frame, ...).
//
// **No chip is edited here.** A red row that names a real machine defect is a finding for its
// own ticket; the measured SCC row is recorded as a divergence from §4's “access faults” (the
// model answers the $FF8000–$FF8FFF idle image $FF and does not fault), not changed.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class IoPollChecks
{
    static int _failures;
    static int _checks;

    /// <summary>The pinned device set — derived from the data file and compared as a set.</summary>
    static readonly string[] PinnedDevices =
        ["acia", "blitter", "fdc", "mfp", "port", "scc", "sound-dma", "video-counter"];

    internal static int Run()
    {
        _failures = 0;
        _checks = 0;

        Console.WriteLine("check-io-polls — #349: the polled-status table and its busy-wait loops through the bus");
        Console.WriteLine();

        TheTable();
        TheBlitterPoll();
        TheFdcPoll();
        TheMfpPoll();
        TheAciaPoll();
        TheSoundPoll();
        TheVideoPoll();
        TheSccAbsence();
        ThePortBlock();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"io-polls PASS — 15 table rows, 8 devices, {_checks} assertions: every §4 polled status bit graded through the bus"
            : $"io-polls FAIL — {_failures} assertion(s) of {_checks}");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 0. the data table ------------------------------------------------------------------

    readonly record struct PollRow(
        string Device,
        string RowId,
        string Address,
        string Lane,
        string Bits,
        string Release,
        string Timeout,
        string Design,
        string Oracle);

    static List<PollRow>? _rows;

    static List<PollRow> Rows()
    {
        if (_rows is not null)
        {
            return _rows;
        }

        var rows = new List<PollRow>();
        foreach (string line in File.ReadLines(LocateTable()))
        {
            if (line.Length == 0 || line[0] == '#' || line.StartsWith("device\t", StringComparison.Ordinal))
            {
                continue;
            }

            string[] fields = line.Split('\t');
            rows.Add(new PollRow(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5],
                fields[6], fields[7], fields[8]));
        }

        _rows = rows;
        return rows;
    }

    static string LocateTable()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "tools", "validation-harness", "io-polled-status.tsv");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        string relative = Path.Combine(Directory.GetCurrentDirectory(), "tools", "validation-harness", "io-polled-status.tsv");
        if (File.Exists(relative))
        {
            return relative;
        }

        throw new FileNotFoundException("io-polled-status.tsv not found beside the harness or at the repo root");
    }

    static PollRow[] RowsOf(string device) => Rows().Where(r => r.Device == device).ToArray();

    static void TheTable()
    {
        Console.WriteLine("0. the polled-status table — io-polled-status.tsv, parsed as data and pinned");
        List<PollRow> rows = Rows();

        Check(rows.Count == 15,
            "the table carries one row per polled register/bit-group — 15 rows",
            $"{rows.Count} row(s) parsed");

        string[] devices = rows.Select(r => r.Device).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToArray();
        Check(devices.Length == 8 && devices.SequenceEqual(PinnedDevices),
            "the derived device set equals the pinned set — 8 devices, no row dropped and none invented",
            $"{devices.Length} device(s): {string.Join(", ", devices)}");

        int duplicateIds = rows.GroupBy(r => r.RowId).Count(g => g.Count() > 1);
        Check(duplicateIds == 0, "every row_id is unique", $"{duplicateIds} duplicate id(s) of {rows.Count}");

        bool complete = rows.All(r =>
            !string.IsNullOrWhiteSpace(r.Device) && !string.IsNullOrWhiteSpace(r.RowId)
            && !string.IsNullOrWhiteSpace(r.Address) && !string.IsNullOrWhiteSpace(r.Lane)
            && !string.IsNullOrWhiteSpace(r.Bits) && !string.IsNullOrWhiteSpace(r.Release)
            && !string.IsNullOrWhiteSpace(r.Timeout) && !string.IsNullOrWhiteSpace(r.Design)
            && !string.IsNullOrWhiteSpace(r.Oracle));
        Check(complete, "every row names its address, lane, bits, release, timeout law, design ref and oracle ref",
            complete ? "all nine fields present on every row" : "a row has an empty field");

        PollRow scc = RowsOf("scc").Single(r => r.RowId == "scc-absent");
        Check(scc.Timeout.Contains("out of scope", StringComparison.Ordinal),
            "the absent SCC is an explicit out-of-scope row, not an omission",
            $"{scc.Address} — {scc.Timeout[..Math.Min(90, scc.Timeout.Length)]}…");

        Console.WriteLine();
    }

    // ---- 1. blitter: $FF8A3C bit7 BUSY, GPIP3/BINT, the guest's tas/bmi wait -----------------

    static void TheBlitterPoll()
    {
        Console.WriteLine("1. blitter — $FF8A3C bit7 BUSY, GPIP3/BINT, completion and the guest's `tas`/`bmi` wait");
        PollRow row = RowsOf("blitter").Single(r => r.RowId == "blitter-busy");
        Check(row.Address.Contains("$FF8A3C", StringComparison.Ordinal) && row.Bits.Contains("bit7 BUSY", StringComparison.Ordinal),
            "the table's blitter row names $FF8A3C and the BUSY bit",
            $"{row.Address} — {row.Bits}");

        // (a) a control write with BUSY|HOG starts the transfer and the status byte reads both bits
        //     back through the bus. No CPU and no grantor on this bench, so the transfer stays
        //     pending: the read proves the start and the HOG bit's read-back (the completion rows
        //     below are the guest's own, where the CPU serves the grant).
        var start = new PollBench();
        StageBlit(start, 4_000, xCount: 8, yCount: 2, control: 0xC0);  // BUSY | HOG
        int hBusy = start.Read(6_000, 0xFF8A3C, bytes: true);
        start.RunTo(7_000);
        int busyByte = start.Answer(hBusy);
        Check((busyByte & 0xC0) == 0xC0 && start.Machine.Blitter.Busy && start.Machine.Blitter.Hog,
            "a BUSY|HOG control write starts the transfer — the status byte reads $C0 (BUSY and HOG set)",
            $"status byte ${busyByte:X4} at 6 000: BUSY={(busyByte & 0x80) != 0}, HOG={(busyByte & 0x40) != 0}, Busy={start.Machine.Blitter.Busy}, Hog={start.Machine.Blitter.Hog}");

        // (b) the guest's own wait, no-HOG: a 68000 program programs an 8x4 blit, samples the
        //     status byte and GPIP while it runs, then runs EmuTOS's `tas $FF8A3C` / `bmi.s` loop
        //     and stores its post-loop status, GPIP and IPRB. The loop exits only on a clear read.
        var guest = new GuestBench();
        guest.MoveB(0x00, 0xFFFA03).MoveB(0x00, 0xFFFA05).MoveB(0x08, 0xFFFA09).MoveB(0x00, 0xFFFA0D);   // MFP: AER, DDR, enable source 3 (IERB), clear IPRB
        ProgramBlit(guest, xCount: 8, yCount: 20, control: 0x80);   // 160 words > one 64-access window
        guest
            .LoadW(0xFF8A3C, 0)
            .StoreW(0, 0x00000306)                               // status word while under way (high byte is status)
            .LoadB(0xFFFA01, 0)
            .StoreW(0, 0x00000308)                               // GPIP while under way
            .Lea(0xFF8A3C)
            .TasA0()                                             // 0x4AD0  tas (a0)
            .BmiSelf()                                           // 6BFC    bmi.s back to the tas
            .MoveW(0x1234, 0x00000300)                           // the loop exited
            .LoadW(0xFF8A3C, 0)
            .StoreW(0, 0x00000302)                               // status word after the wait
            .LoadB(0xFFFA01, 0)
            .StoreW(0, 0x00000304)                               // GPIP after the wait
            .LoadB(0xFFFA0D, 0)
            .StoreW(0, 0x0000030A)                               // IPRB: the GPIP3 edge pended source 3
            .Stop();
        guest.Poke(0x000500, 0xA5A5);
        guest.Poke(0x000400, 0xFFFF);
        guest.Run(200_000);

        int preStatus = (guest.Machine.PeekWord(0x00000306) >> 8) & 0xFF;
        int preGpip = guest.Machine.PeekWord(0x00000308) & 0xFF;
        int postStatus = (guest.Machine.PeekWord(0x00000302) >> 8) & 0xFF;
        int postGpip = guest.Machine.PeekWord(0x00000304) & 0xFF;
        int iprb = guest.Machine.PeekWord(0x0000030A) & 0xFF;

        Check(guest.Machine.PeekWord(0x00000300) == 0x1234,
            "the guest's `tas $FF8A3C` / `bmi.s` wait exits — the marker after the loop was stored",
            $"marker ${guest.Machine.PeekWord(0x00000300):X4} at $000300, pc=${guest.Machine.Cpu.PC:X6}, Busy={guest.Machine.Blitter.Busy}");
        Check(guest.Machine.PeekWord(0x00000400) == 0x0000 && guest.Machine.Blitter.LastAccessAt > 0,
            "and the blit the wait guarded actually ran and wrote the destination",
            $"dest $000400=${guest.Machine.PeekWord(0x00000400):X4} (wanted $0000 from LOP 0), accesses={guest.Machine.Blitter.Accesses}");
        Check((preStatus & 0x80) != 0 && (preStatus & 0x40) == 0,
            "a no-HOG control write starts BUSY with HOG clear, read by the guest while the blit is under way",
            $"status byte before the wait ${preStatus:X2} (wanted bit7 set, bit6 clear)");
        Check((preGpip & 0x08) == 0 && (postGpip & 0x08) != 0,
            "GPIP3 is active low while BUSY runs (bit3 = 0) and releases high on completion",
            $"GPIP3 before the wait={(preGpip >> 3) & 1}, after completion={(postGpip >> 3) & 1} (GPIP ${preGpip:X2} → ${postGpip:X2})");
        Check((iprb & 0x08) != 0,
            "the BUSY falling edge on GPIP3 pends MFP source 3 — IPRB bit3",
            $"IPRB=${iprb:X2} (wanted bit3 set)");
        Check((postStatus & 0x80) == 0 && !guest.Machine.Blitter.Busy,
            "the status byte read after the loop has BUSY clear",
            $"status byte after the wait ${postStatus:X2}, Busy={guest.Machine.Blitter.Busy}");

        // (c) HOG: the control bit keeps the bus window until completion; the guest wait still exits
        //     and the transfer ran. (The bus holding itself is the design's §7 HOG distinction.)
        var hogGuest = new GuestBench();
        ProgramBlit(hogGuest, xCount: 2, yCount: 1, control: 0xC0);
        hogGuest
            .Lea(0xFF8A3C)
            .TasA0()
            .BmiSelf()
            .MoveW(0x5678, 0x00000300)
            .Stop();
        hogGuest.Poke(0x000400, 0xFFFF);
        hogGuest.Run(100_000);
        Check(hogGuest.Machine.PeekWord(0x00000300) == 0x5678
              && hogGuest.Machine.PeekWord(0x00000400) == 0x0000
              && !hogGuest.Machine.Blitter.Busy,
            "a HOG blit also completes: the guest's wait exits, the destination is written and BUSY falls",
            $"marker ${hogGuest.Machine.PeekWord(0x00000300):X4}, dest=${hogGuest.Machine.PeekWord(0x00000400):X4}, Busy={hogGuest.Machine.Blitter.Busy}, transfers={hogGuest.Machine.Blitter.Transfers}");

        Console.WriteLine();
    }

    static void StageBlit(PollBench bench, long at, int xCount, int yCount, byte control)
    {
        long t = at;
        bench.Write(t += 100, 0xFF8A20, 0x0002);
        bench.Write(t += 100, 0xFF8A22, 0x0002);
        bench.Write(t += 100, 0xFF8A24, 0x0000);
        bench.Write(t += 100, 0xFF8A26, 0x0400);
        bench.Write(t += 100, 0xFF8A28, 0xFFFF);
        bench.Write(t += 100, 0xFF8A2A, 0xFFFF);
        bench.Write(t += 100, 0xFF8A2C, 0xFFFF);
        bench.Write(t += 100, 0xFF8A2E, 0x0002);
        bench.Write(t += 100, 0xFF8A30, 0x0002);
        bench.Write(t += 100, 0xFF8A32, 0x0000);
        bench.Write(t += 100, 0xFF8A34, 0x0400);
        bench.Write(t += 100, 0xFF8A36, (ushort)xCount);
        bench.Write(t += 100, 0xFF8A38, (ushort)yCount);
        bench.Write(t += 100, 0xFF8A3A, 0x0000);
        bench.Write(t + 100, 0xFF8A3C, control, bytes: true);
    }

    /// <summary>The blit setup a guest program writes before its control byte (the manual's order).</summary>
    static void ProgramBlit(GuestBench guest, int xCount, int yCount, byte control)
    {
        guest
            .MoveW(0x0002, 0xFF8A20)
            .MoveW(0x0002, 0xFF8A22)
            .MoveW(0x0000, 0xFF8A24)
            .MoveW(0x0500, 0xFF8A26)
            .MoveW(0xFFFF, 0xFF8A28)
            .MoveW(0xFFFF, 0xFF8A2A)
            .MoveW(0xFFFF, 0xFF8A2C)
            .MoveW(0x0002, 0xFF8A2E)
            .MoveW(0x0002, 0xFF8A30)
            .MoveW(0x0000, 0xFF8A32)
            .MoveW(0x0400, 0xFF8A34)
            .MoveW((ushort)xCount, 0xFF8A36)
            .MoveW((ushort)yCount, 0xFF8A38)
            .MoveW(0x0000, 0xFF8A3A)
            .MoveB(control, 0xFF8A3C);
    }

    // ---- 2. FDC/DMA: $FF8604 status, $FF8606 DMA status, GPIP5, INTRQ -------------------------

    static void TheFdcPoll()
    {
        Console.WriteLine("2. FDC/DMA — $FF8604 status (BUSY, INTRQ→GPIP5), $FF8606 DMA status");
        PollRow statusRow = RowsOf("fdc").Single(r => r.RowId == "fdc-status");
        PollRow dmaRow = RowsOf("fdc").Single(r => r.RowId == "fdc-dma-status");
        Check(statusRow.Address.Contains("$FF8604", StringComparison.Ordinal)
              && dmaRow.Address.Contains("$FF8606", StringComparison.Ordinal),
            "the table has both FDC rows — the device window and the DMA status word",
            $"{statusRow.Address} ({statusRow.RowId}); {dmaRow.Address} ({dmaRow.RowId})");

        // (a) with media: Restore completes; BUSY clears; INTRQ asserts FDINT active-low on GPIP5
        //     (IPRB bit7 pending); a status read clears INTRQ and GPIP5 releases high.
        var media = new PollBench(media: true);
        long at = 1_000;
        media.Write(at += 100, 0xFF8800, 0x07, bytes: true);   // PSG select R7
        media.Write(at += 100, 0xFF8802, 0xFF, bytes: true);   // port A both outputs
        media.Write(at += 100, 0xFF8800, 0x0E, bytes: true);   // select R14
        media.Write(at += 100, 0xFF8802, 0xBC, bytes: true);   // drive A, side 1
        media.Write(at += 100, MfpAddresses.Aer, 0x00);
        media.Write(at += 100, MfpAddresses.Ddr, 0x00);
        media.Write(at += 100, MfpAddresses.Ierb, 0x80);         // enable GPIP5 → source 7 (datasheet §4.3.1)
        media.Write(at += 100, MfpAddresses.Iprb, 0x00);
        media.Write(at += 100, 0xFF8606, 0x0000);              // mode: FDC, CA1=0 → command register
        long cmd = at + 200;
        media.Write(cmd, 0xFF8604, 0x08);                       // Restore, h=1; U300 is word-only (#350)
        long done = 1_000_000;
        int h_gpipUp = media.Read(done, MfpAddresses.Gpip);
        int h_iprbUp = media.Read(done + 100, MfpAddresses.Iprb);
        int h_statusByte = media.Read(done + 200, 0xFF8604);
        int h_gpipDown = media.Read(done + 500, MfpAddresses.Gpip);
        int h_statusAgain = media.Read(done + 700, 0xFF8604);
        media.RunTo(done + 1_000);
        int gpipUp = media.Answer(h_gpipUp);
        int iprbUp = media.Answer(h_iprbUp);
        int statusByte = media.Answer(h_statusByte);
        int gpipDown = media.Answer(h_gpipDown);
        int statusAgain = media.Answer(h_statusAgain);

        Check(media.Machine.Disk.Fdc.Running == false && media.Machine.Disk.Fdc.Interrupts >= 1,
            "with media a Restore completes — the WD1772 finishes and raises INTRQ",
            $"Running={media.Machine.Disk.Fdc.Running}, interrupts={media.Machine.Disk.Fdc.Interrupts}");
        Check((statusByte & 0x01) == 0 && (statusByte & 0x80) != 0 && (statusByte & 0x04) != 0,
            "the status byte after completion has BUSY clear, MotorOn set and Track0 set",
            $"$FF8604=${statusByte:X4} at {done + 200}: BUSY={(statusByte & 1) != 0}, MotorOn={(statusByte & 0x80) != 0}, Track0={(statusByte & 4) != 0}");
        Check((gpipUp & 0x20) == 0 && (iprbUp & 0x80) != 0,
            "while INTRQ asserts GPIP5 reads 0 (FDINT active low) and its falling edge pends source 7 (IPRB bit7)",
            $"GPIP=${gpipUp:X2} (bit5={(gpipUp >> 5) & 1}), IPRB=${iprbUp:X2} (bit7={(iprbUp >> 7) & 1})");
        Check((gpipDown & 0x20) != 0 && (statusAgain & 0x01) == 0,
            "the status read clears INTRQ and GPIP5 releases high; a second read still shows BUSY clear",
            $"GPIP=${gpipDown:X2} after the status read, bit5={(gpipDown >> 5) & 1}; status ${statusAgain:X4}");

        // (b) no media: the model keeps BUSY (Running) and synthesises no index — the guest's own
        //     timeout ends the poll; GPIP5 stays released.
        var empty = new PollBench();
        at = 1_000;
        empty.Write(at += 100, 0xFF8800, 0x07, bytes: true);
        empty.Write(at += 100, 0xFF8802, 0xFF, bytes: true);
        empty.Write(at += 100, 0xFF8800, 0x0E, bytes: true);
        empty.Write(at += 100, 0xFF8802, 0xBC, bytes: true);
        empty.Write(at += 100, MfpAddresses.Aer, 0x00);
        empty.Write(at += 100, MfpAddresses.Ddr, 0x00);
        empty.Write(at += 100, MfpAddresses.Iprb, 0x00);
        empty.Write(at += 100, 0xFF8606, 0x0000);
        empty.Write(at + 200, 0xFF8604, 0x80);                  // Read Sector against an empty drive; word-only (#350)
        int h_emptyStatus = empty.Read(2_000_000, 0xFF8604);
        int h_emptyGpip = empty.Read(2_000_200, MfpAddresses.Gpip);
        empty.RunTo(2_000_600);
        int emptyStatus = empty.Answer(h_emptyStatus);
        int emptyGpip = empty.Answer(h_emptyGpip);

        Check((emptyStatus & 0x01) != 0 && empty.Machine.Disk.Fdc.Running && empty.Machine.Disk.Bursts == 0,
            "with no completing disk the poll times out per the model: BUSY stays set, Running, no burst",
            $"status=${emptyStatus:X4} at 2 000 000 (BUSY={(emptyStatus & 1) != 0}), Running={empty.Machine.Disk.Fdc.Running}, bursts={empty.Machine.Disk.Bursts}");
        Check((emptyGpip & 0x20) != 0 && empty.Machine.Disk.Fdc.Interrupts == 0,
            "and GPIP5 stays released — no completion, no FDINT, no INTRQ",
            $"GPIP=${emptyGpip:X2} (bit5={(emptyGpip >> 5) & 1}), interrupts={empty.Machine.Disk.Fdc.Interrupts}");

        // (c) $FF8606 DMA status word: bit0 = 1 (no error) at rest, count bit1 follows the sector
        //     count loaded through $FF8604 in mode bit4, DRQ bit2 clear when idle.
        var dma = new PollBench();
        dma.Write(1_000, 0xFF8606, 0x0000);                    // mode: FDC, command register
        int h_rest = dma.Read(1_100, 0xFF8606);
        dma.Write(1_400, 0xFF8606, 0x0010);                    // mode: $FF8604 = sector count
        dma.Write(1_600, 0xFF8604, 0x02);                      // count ← 2; word-only (#350)
        int h_loaded = dma.Read(2_200, 0xFF8606);
        dma.RunTo(3_000);
        int rest = dma.Answer(h_rest);
        int loaded = dma.Answer(h_loaded);

        Check((rest & 0x01) != 0 && (rest & 0x02) == 0 && (rest & 0x04) == 0,
            "at rest the DMA status word reads bit0 = 1 (no error), count-not-zero clear, DRQ clear",
            $"$FF8606=${rest:X4}");
        Check((dma.Machine.Disk.SectorCount == 2) && (loaded & 0x02) != 0 && (loaded & 0x01) != 0,
            "a sector count of 2 loaded through $FF8604 sets count-not-zero (bit1) beside no-error (bit0)",
            $"{dma.Machine.Disk.SectorCount} count-loaded status=${loaded:X4}");

        Console.WriteLine();
    }

    // ---- 3. MFP: GPIP, IPRA/IPRB, IERA/IMRA, Timer A pending ---------------------------------

    sealed class MfpAddresses
    {
        internal const uint Gpip = 0xFFFA01;
        internal const uint Aer = 0xFFFA03;
        internal const uint Ddr = 0xFFFA05;
        internal const uint Iera = 0xFFFA07;
        internal const uint Ierb = 0xFFFA09;
        internal const uint Ipra = 0xFFFA0B;
        internal const uint Iprb = 0xFFFA0D;
        internal const uint Imra = 0xFFFA13;
        internal const uint Imrb = 0xFFFA15;
        internal const uint Tacr = 0xFFFA19;
        internal const uint Tadr = 0xFFFA1F;
    }

    const byte RestGpip = 0xFB;   // colour tube at rest: CheckMfpPort's own reading (bit2 low, bit7 high)

    static void TheMfpPoll()
    {
        Console.WriteLine("3. MFP — GPIP ($FFFA01 odd byte), IPRA/IPRB, IERA/IMRA, Timer A pending");
        PollRow gpipRow = RowsOf("mfp").Single(r => r.RowId == "mfp-gpip");
        PollRow iprRow = RowsOf("mfp").Single(r => r.RowId == "mfp-ipr");
        PollRow ierRow = RowsOf("mfp").Single(r => r.RowId == "mfp-ier-imr");
        Check(gpipRow.Address.Contains("$FFFA01", StringComparison.Ordinal)
              && iprRow.Address.Contains("$FFFA0B", StringComparison.Ordinal)
              && ierRow.Address.Contains("IERA", StringComparison.Ordinal),
            "the table's MFP rows name GPIP at $FFFA01, IPRA/IPRB and IERA/IMRA/IMRB",
            $"{gpipRow.Address}; {iprRow.Address}; {ierRow.Address}");

        // (a) GPIP active-low lines 4 and 5, edge rule GPIP XOR AER falling to 0 → sources 6 and 7;
        //     IPRA/IPRB write is old & written (clear only the named bit).
        const long step = 8_192;
        var bench = new PollBench();
        bench.Write(1 * step, MfpAddresses.Ddr, 0x00);
        bench.Write(2 * step, MfpAddresses.Aer, 0x00);
        bench.Write((2 * step) + 100, MfpAddresses.Ierb, 0xC0);   // enable sources 6 and 7 (datasheet §4.3.1)
        bench.Pin(3 * step, 4, true);
        bench.Pin(3 * step, 5, true);
        bench.Write(4 * step, MfpAddresses.Iprb, 0x00);
        bench.Write(5 * step, MfpAddresses.Ipra, 0x00);
        int h_rest = bench.Read(6 * step, MfpAddresses.Gpip);
        bench.Pin(7 * step, 4, false);             // GPIP4 falls → source 6 (IPRB bit6)
        bench.Pin(7 * step, 5, false);             // GPIP5 falls → source 7 (IPRB bit7)
        int h_low = bench.Read(8 * step, MfpAddresses.Gpip);
        int h_iprb = bench.Read(9 * step, MfpAddresses.Iprb);
        bench.Write(10 * step, MfpAddresses.Iprb, 0xBF);   // everything but bit6: old & written clears only bit6
        int h_clearedOne = bench.Read(11 * step, MfpAddresses.Iprb);
        bench.Write(12 * step, MfpAddresses.Iprb, 0x00);
        int h_clearedAll = bench.Read(13 * step, MfpAddresses.Iprb);
        bench.RunTo(14 * step);
        int rest = bench.Answer(h_rest);
        int low = bench.Answer(h_low);
        int iprb = bench.Answer(h_iprb);
        int clearedOne = bench.Answer(h_clearedOne);
        int clearedAll = bench.Answer(h_clearedAll);

        Check(rest == RestGpip,
            "GPIP $FFFA01 reads the rest levels (colour tube $FB) while every line is an input",
            $"GPIP=${rest:X2} at rest, wanted ${RestGpip:X2}");
        Check(low == (RestGpip & ~0x30),
            "driving GPIP4 and GPIP5 low reads both bits 0 — active low is the pin's level, not a set bit",
            $"GPIP=${low:X2}, wanted ${RestGpip & ~0x30:X2} (bits 4 and 5 low)");
        Check(iprb == (0x40 | 0x80),
            "the two falling edges pend source 6 and source 7 — IPRB bits 6 and 7",
            $"IPRB=${iprb:X2} (wanted $C0; source map GPIP4→6, GPIP5→7)");
        Check(clearedOne == 0x80 && clearedAll == 0x00,
            "writing IPRB is old & written: 0xBF clears only bit6, a zero write clears the rest",
            $"after write $BF IPRB=${clearedOne:X2} (wanted $80), after write $00 IPRB=${clearedAll:X2}");

        // (b) GPIP7 active low and its edge → source 15 (IPRA bit7).
        var bit7 = new PollBench();
        bit7.Write(1 * step, MfpAddresses.Ddr, 0x00);
        bit7.Write(2 * step, MfpAddresses.Aer, 0x00);
        bit7.Write((2 * step) + 100, MfpAddresses.Iera, 0x80);     // enable source 15 (datasheet §4.3.1)
        bit7.Pin(2 * step + 1, 7, true);
        bit7.Write(3 * step, MfpAddresses.Ipra, 0x00);
        int h_rest7 = bit7.Read(4 * step, MfpAddresses.Gpip);
        bit7.Pin(5 * step, 7, false);
        int h_low7 = bit7.Read(6 * step, MfpAddresses.Gpip);
        int h_ipra7 = bit7.Read(7 * step, MfpAddresses.Ipra);
        bit7.RunTo(8 * step);
        int rest7 = bit7.Answer(h_rest7);
        int low7 = bit7.Answer(h_low7);
        int ipra7 = bit7.Answer(h_ipra7);

        Check((rest7 & 0x80) != 0 && (low7 & 0x80) == 0,
            "GPIP7 reads 1 at the colour rest and 0 when its line is driven low",
            $"GPIP=${rest7:X2} at rest → ${low7:X2} with pin 7 low");
        Check((ipra7 & 0x80) != 0,
            "and its falling edge pends source 15 — IPRA bit7",
            $"IPRA=${ipra7:X2} (wanted bit7 set)");

        // (c) Timer A interval mode: the expiry sets IPRA bit5 (source 13); IER enables and IMR
        //     masks the level-6 IRQ line, with the registers reading back and the IRQ record shaped.
        var timer = new PollBench();
        timer.Write(20_000, MfpAddresses.Ddr, 0x00);
        timer.Write(21_000, MfpAddresses.Aer, 0x00);
        timer.Write(30_000, MfpAddresses.Tadr, 16);         // 16 counts
        timer.Write(31_000, MfpAddresses.Tacr, 0x07);       // ÷200 interval: 3 200 MFP clocks ≈ 41 667 ticks
        timer.Write(33_000, MfpAddresses.Ipra, 0x00);       // clear whatever setup pended
        timer.Write(35_000, MfpAddresses.Iera, 0x00);       // disable all
        timer.Write(36_000, MfpAddresses.Imra, 0x00);       // unmask all
        timer.Write(37_000, MfpAddresses.Iera, 0x20);       // enable source 13 before the expiry
        int h_pendingEarly = timer.Read(60_000, MfpAddresses.Ipra);
        timer.Write(101_000, MfpAddresses.Imra, 0x20);      // and unmask it (IMR is a second enable)
        int h_pendingLate = timer.Read(102_000, MfpAddresses.Ipra);
        int h_ieraRead = timer.Read(103_000, MfpAddresses.Iera);
        int h_imraRead = timer.Read(104_000, MfpAddresses.Imra);
        timer.Write(120_000, MfpAddresses.Imra, 0x00);      // clear the IMR bit: releases the level
        timer.RunTo(130_000);
        int pendingEarly = timer.Answer(h_pendingEarly);
        int pendingLate = timer.Answer(h_pendingLate);
        int ieraRead = timer.Answer(h_ieraRead);
        int imraRead = timer.Answer(h_imraRead);

        ValueLog irq = timer.Machine.Engine.Log(Wires.Irq);
        bool assertedSeen = false;
        for (int i = 0; i < irq.Count; i++)
        {
            if ((irq[i].Value & 1) == 0)
            {
                assertedSeen = true;
            }
        }

        Check(timer.Machine.Timers.TimerAExpiries >= 1,
            "Timer A expires in interval mode after TAADR×200 MFP clocks",
            $"{timer.Machine.Timers.TimerAExpiries} expiry(ies) by 130 000");
        Check((pendingEarly & 0x20) == 0 && (pendingLate & 0x20) != 0,
            "IPRA bit5 (source 13) is clear before the expiry and set after it — the timer pending wait resolves",
            $"IPRA=${pendingEarly:X2} at 60 000 (wanted bit5 clear), ${pendingLate:X2} at 102 000 (wanted bit5 set)");
        Check(ieraRead == 0x20 && imraRead == 0x20,
            "IERA and IMRA read back both bytes set — the source is enabled in IER and in IMR",
            $"IERA=${ieraRead:X2} (wanted $20), IMRA=${imraRead:X2} (wanted $20)");
        Check(assertedSeen && irq.Count >= 2 && (irq[irq.Count - 1].Value & 1) == 1,
            "the enabled pending source asserts the MFP IRQ record (active low) and clearing the IMR bit releases it",
            $"{irq.Count} IRQ record(s), active-low asserted seen={assertedSeen}, last=${(irq.Count > 0 ? irq[irq.Count - 1].Value & 0xFFFF : 0):X4}");

        Console.WriteLine();
    }

    // ---- 4. ACIA keyboard and MIDI: TDRE / RDRF / IRQ ---------------------------------------

    static void TheAciaPoll()
    {
        Console.WriteLine("4. ACIA keyboard/MIDI — $FFFC00/$FFFC04 status, TDRE wait, RDRF wait, IRQ→GPIP4");
        PollRow kbd = RowsOf("acia").Single(r => r.RowId == "acia-keyboard");
        PollRow midi = RowsOf("acia").Single(r => r.RowId == "acia-midi");
        Check(kbd.Address.Contains("$FFFC00", StringComparison.Ordinal) && midi.Address.Contains("$FFFC04", StringComparison.Ordinal),
            "the two ACIA rows name $FFFC00 and $FFFC04",
            $"{kbd.Address}; {midi.Address}");

        // (a) keyboard: master reset $03 → status $02; $96 programs ÷64 + RIE; TDRE waits the
        //     40 960-tick character; a received byte loads one character after the peer offers it;
        //     IRQ bit7 is a level that drives GPIP4 low (source 6, IPRB bit6) and drops on the data read.
        var keyboard = new PollBench();
        keyboard.Write(1_000, 0xFFFC00, 0x03, bytes: true);     // master reset
        int h_resetStatus = keyboard.Read(1_400, 0xFFFC00, bytes: true);
        keyboard.Write(1_600, 0xFFFC00, 0x96, bytes: true);     // ÷64, RIE, 8N1
        int h_idleStatus = keyboard.Read(2_000, 0xFFFC00, bytes: true);
        keyboard.Write(2_200, MfpAddresses.Ddr, 0x00);
        keyboard.Write(2_300, MfpAddresses.Aer, 0x00);
        keyboard.Write(2_400, MfpAddresses.Ierb, 0x40);         // enable GPIP4 → source 6 (datasheet §4.3.1)
        keyboard.Write(2_500, MfpAddresses.Iprb, 0x00);
        long tx = 3_000;
        keyboard.Write(tx, 0xFFFC02, 0x07, bytes: true);         // a benign command byte (no reply)
        int h_tdxZero = keyboard.Read(tx + 100, 0xFFFC00, bytes: true);
        int h_tdxEarly = keyboard.Read(tx + 3_500, 0xFFFC00, bytes: true);   // before the bit clock (÷64: 4 096; the SCU's answer lags its step)
        int h_tdxDone = keyboard.Read(tx + 4_500, 0xFFFC00, bytes: true);    // after the bit clock: TDR→TSR, TDRE set

        int h_rdrfBefore = keyboard.Read(100_500, 0xFFFC00, bytes: true);
        int h_loadedStatus = keyboard.Read(101_500, 0xFFFC00, bytes: true);
        int h_gpipAsserted = keyboard.Read(102_000, MfpAddresses.Gpip);
        int h_iprb = keyboard.Read(102_500, MfpAddresses.Iprb);
        int h_dataByte = keyboard.Read(103_000, 0xFFFC02, bytes: true);
        int h_statusAfterRead = keyboard.Read(103_500, 0xFFFC00, bytes: true);
        int h_gpipReleased = keyboard.Read(104_000, MfpAddresses.Gpip);
        keyboard.RunTo(3_100);                                   // the control write has landed; ACIA is programmed
        long offer = 60_000;                                     // CharacterTicks at ÷64 = 40 960 → load at 100 960
        keyboard.Machine.Controllers.Keyboard.Receive(0x1D, offer);
        keyboard.RunTo(110_000);
        int resetStatus = keyboard.Answer(h_resetStatus);
        int idleStatus = keyboard.Answer(h_idleStatus);
        int tdxZero = keyboard.Answer(h_tdxZero);
        int tdxEarly = keyboard.Answer(h_tdxEarly);
        int tdxDone = keyboard.Answer(h_tdxDone);
        int rdrfBefore = keyboard.Answer(h_rdrfBefore);
        int loadedStatus = keyboard.Answer(h_loadedStatus);
        int gpipAsserted = keyboard.Answer(h_gpipAsserted);
        int iprb = keyboard.Answer(h_iprb);
        int dataByte = keyboard.Answer(h_dataByte);
        int statusAfterRead = keyboard.Answer(h_statusAfterRead);
        int gpipReleased = keyboard.Answer(h_gpipReleased);

        Check(resetStatus == 0x02 && idleStatus == 0x02,
            "the keyboard ACIA answers $02 after master reset and after $96 — TDRE set, RDRF clear, IRQ low",
            $"reset status=${resetStatus:X4}, after $96=${idleStatus:X4} (wanted $02 both)");
        Check((tdxZero & 0x02) == 0 && (tdxEarly & 0x02) == 0 && (tdxDone & 0x02) != 0,
            "TDRE clears on the data write, stays clear before the bit clock, and sets at ÷64's 4 096 ticks (one bit)",
            $"status ${tdxZero:X4} at +100, ${tdxEarly:X4} at +3 500, ${tdxDone:X4} at +4 500 (bit1: 0, 0, 1)");
        Check(rdrfBefore == 0x02,
            "before the character loads RDRF is clear and the status is the concrete $02",
            $"status=${rdrfBefore:X4} at {100_500} (offered at {offer}, load instant {offer + 40_960})");
        Check((loadedStatus & 0x01) != 0 && (loadedStatus & 0x80) != 0,
            "RDRF sets at offer + 40 960 and the RIE level raises IRQ bit7",
            $"status=${loadedStatus:X4} at {101_500} (wanted $83: RDRF, TDRE, IRQ)");
        Check(gpipAsserted == (RestGpip & ~0x10),
            "the keyboard IRQ level drives GPIP4 low (active low), the MFP's source 6",
            $"GPIP=${gpipAsserted:X2}, wanted ${RestGpip & ~0x10:X2}");
        Check((iprb & 0x40) != 0,
            "and its falling edge pends source 6 — IPRB bit6",
            $"IPRB=${iprb:X2} (wanted bit6 set)");
        Check(dataByte == 0x1D,
            "reading $FFFC02 returns the received byte",
            $"data=${dataByte:X4} (wanted $1D)");
        Check(statusAfterRead == 0x02 && gpipReleased == RestGpip,
            "the data read clears RDRF and IRQ: status is $02 again and GPIP4 releases high",
            $"status=${statusAfterRead:X4}, GPIP=${gpipReleased:X2} (wanted $02 and ${RestGpip:X2})");

        // (b) MIDI: ÷16 gives a 10 240-tick character; $15 leaves RIE clear so IRQ bit7 stays 0
        //     and GPIP4 is not driven. An injected byte is the only way the idle link receives one.
        var midiBench = new PollBench();
        midiBench.Write(1_000, 0xFFFC04, 0x03, bytes: true);    // master reset
        int h_mReset = midiBench.Read(1_400, 0xFFFC04, bytes: true);
        midiBench.Write(1_600, 0xFFFC04, 0x15, bytes: true);    // ÷16, RIE clear
        int h_mIdle = midiBench.Read(2_000, 0xFFFC04, bytes: true);
        midiBench.Write(2_100, MfpAddresses.Ddr, 0x00);
        midiBench.Write(2_200, MfpAddresses.Aer, 0x00);
        long mtx = 3_000;
        midiBench.Write(mtx, 0xFFFC06, 0x90, bytes: true);      // the data register
        int h_mTxZero = midiBench.Read(mtx + 100, 0xFFFC04, bytes: true);
        int h_mTxEarly = midiBench.Read(mtx + 800, 0xFFFC04, bytes: true);   // before ÷16's 1 024-tick bit clock
        int h_mTxDone = midiBench.Read(mtx + 1_500, 0xFFFC04, bytes: true);  // after the bit clock

        int h_mBefore = midiBench.Read(29_800, 0xFFFC04, bytes: true);
        int h_mLoaded = midiBench.Read(30_500, 0xFFFC04, bytes: true);
        int h_mGpip = midiBench.Read(30_800, MfpAddresses.Gpip);
        int h_mData = midiBench.Read(31_000, 0xFFFC06, bytes: true);
        int h_mAfter = midiBench.Read(31_500, 0xFFFC04, bytes: true);
        midiBench.RunTo(3_100);                                  // $15 has landed; MIDI ACIA is programmed
        long mOffer = 20_000;                                   // ÷16 character = 10 240 → load at 30 240
        midiBench.Machine.Controllers.Midi.Receive(0x90, mOffer);
        midiBench.RunTo(35_000);
        int mReset = midiBench.Answer(h_mReset);
        int mIdle = midiBench.Answer(h_mIdle);
        int mTxZero = midiBench.Answer(h_mTxZero);
        int mTxEarly = midiBench.Answer(h_mTxEarly);
        int mTxDone = midiBench.Answer(h_mTxDone);
        int mBefore = midiBench.Answer(h_mBefore);
        int mLoaded = midiBench.Answer(h_mLoaded);
        int mGpip = midiBench.Answer(h_mGpip);
        int mData = midiBench.Answer(h_mData);
        int mAfter = midiBench.Answer(h_mAfter);

        Check(mReset == 0x02 && mIdle == 0x02,
            "the MIDI ACIA answers $02 after reset and after $15 — a quiet link, TDRE set, RDRF clear",
            $"reset=${mReset:X4}, after $15=${mIdle:X4}");
        Check((mTxZero & 0x02) == 0 && (mTxEarly & 0x02) == 0 && (mTxDone & 0x02) != 0,
            "MIDI's TDRE returns at ÷16's 1 024-tick bit — not ÷64's 4 096 or the 10 240-tick character",
            $"status ${mTxZero:X4} at +100, ${mTxEarly:X4} at +800, ${mTxDone:X4} at +1 500 (bit1: 0, 0, 1)");
        Check(mBefore == 0x02,
            "before the MIDI byte loads RDRF is clear and the status is the concrete $02",
            $"status=${mBefore:X4} at {29_800} (offered at {mOffer}, load instant {mOffer + 10_240})");
        Check(mLoaded == 0x03 && (mLoaded & 0x80) == 0,
            "the received byte sets RDRF at offer + 10 240; RIE clear leaves IRQ bit7 0 (status $03)",
            $"status=${mLoaded:X4} at {30_500}");
        Check(mGpip == RestGpip && mData == 0x90 && mAfter == 0x02,
            "with RIE clear GPIP4 is not driven, the data read returns the byte and the status returns to $02",
            $"GPIP=${mGpip:X2} (wanted ${RestGpip:X2}), data=${mData:X4} (wanted $90), status=${mAfter:X4} (wanted $02)");

        Console.WriteLine();
    }

    // ---- 5. STE sound DMA: SCNTL, the read-only counter, the frame-end SINT pair ---------------

    static void TheSoundPoll()
    {
        Console.WriteLine("5. STE sound DMA — $FF8901 SCNTL play/repeat, $FF8909/0B/0D counter, frame-end SINT pair");
        PollRow scntl = RowsOf("sound-dma").Single(r => r.RowId == "sound-scntl");
        PollRow counter = RowsOf("sound-dma").Single(r => r.RowId == "sound-counter");
        PollRow frame = RowsOf("sound-dma").Single(r => r.RowId == "sound-frame-end");
        Check(scntl.Address.Contains("$FF8901", StringComparison.Ordinal)
              && counter.Address.Contains("$FF8909", StringComparison.Ordinal)
              && frame.Address.Contains("GPIP7", StringComparison.Ordinal),
            "the table has SCNTL, the read-only counter and the frame-end path",
            $"{scntl.Address}; {counter.Address}; {frame.Address}");

        // (a) top == base with repeat=0: the channel stops at once; SCNTL reads back $00, the
        //     counter sits at the base (00/02/00) and stores to the read-only triple are dropped.
        var stop = new PollBench();
        ProgramFrame(stop, 1_000, 0x000200, 0x000200);
        stop.Write(2_000, 0xFF8901, 0x01);                     // play, no repeat, empty frame
        int h_scntlStop = stop.Read(2_500, 0xFF8901);
        int h_cHi = stop.Read(2_600, 0xFF8909);
        int h_cMid = stop.Read(2_700, 0xFF890B);
        int h_cLow = stop.Read(2_800, 0xFF890D);
        stop.Write(3_000, 0xFF8909, 0xFF);
        stop.Write(3_100, 0xFF890B, 0xFF);
        stop.Write(3_200, 0xFF890D, 0xFF);
        int h_cHi2 = stop.Read(3_400, 0xFF8909);
        int h_cMid2 = stop.Read(3_500, 0xFF890B);
        int h_cLow2 = stop.Read(3_600, 0xFF890D);
        stop.RunTo(5_000);
        int scntlStop = stop.Answer(h_scntlStop);
        int cHi = stop.Answer(h_cHi);
        int cMid = stop.Answer(h_cMid);
        int cLow = stop.Answer(h_cLow);
        int cHi2 = stop.Answer(h_cHi2);
        int cMid2 = stop.Answer(h_cMid2);
        int cLow2 = stop.Answer(h_cLow2);

        ValueLog sintsStop = stop.Machine.Engine.Log(Wires.SoundFrameEnd);
        Check(scntlStop == 0x00 && !stop.Machine.SystemControlUnit.SoundEnabled,
            "top == base with repeat=0 stops at once: SCNTL bit0 clears and reads back $00",
            $"SCNTL=${scntlStop:X2}, SoundEnabled={stop.Machine.SystemControlUnit.SoundEnabled}, fetches={stop.Machine.SystemControlUnit.SoundFetches}");
        Check(stop.Machine.SystemControlUnit.SoundFetches == 0 && stop.Machine.SystemControlUnit.SoundInterrupts == 0
              && sintsStop.Count == 0,
            "and it fetched nothing and raised no SINT pulse",
            $"fetches={stop.Machine.SystemControlUnit.SoundFetches}, interrupts={stop.Machine.SystemControlUnit.SoundInterrupts}, SoundFrameEnd records={sintsStop.Count}");
        Check(cHi == 0x00 && cMid == 0x02 && cLow == 0x00,
            "the read-only counter answers the frame base's bytes (high 00, mid 02, low 00)",
            $"counter bytes ${cHi:X2}/${cMid:X2}/${cLow:X2} (wanted 00/02/00)");
        Check(cHi2 == 0x00 && cMid2 == 0x02 && cLow2 == 0x00,
            "stores to $FF8909/0B/0D are dropped — the counter bytes are unchanged",
            $"after writes of $FF: ${cHi2:X2}/${cMid2:X2}/${cLow2:X2} (wanted 00/02/00)");

        // (b) a long frame at the top sample rate: the counter advances between two instants in
        //     blanking and both readouts are concrete bytes (the bounded wait sees it move).
        var run = new PollBench();
        ProgramFrame(run, 1_000, 0x000200, 0x001000);
        run.Write(1_100, 0xFF8920, 0x0003);                   // SAMPMOD: rate index 3 = 50 066 Hz
        run.Write(2_000, 0xFF8901, 0x03);                     // play + repeat
        int h_aHi = run.Read(10_000, 0xFF8909);
        int h_aMid = run.Read(10_100, 0xFF890B);
        int h_aLow = run.Read(10_200, 0xFF890D);
        int h_bHi = run.Read(70_000, 0xFF8909);
        int h_bMid = run.Read(70_100, 0xFF890B);
        int h_bLow = run.Read(70_200, 0xFF890D);
        int h_scntlRun = run.Read(70_400, 0xFF8901);
        run.RunTo(72_000);
        int aHi = run.Answer(h_aHi);
        int aMid = run.Answer(h_aMid);
        int aLow = run.Answer(h_aLow);
        int bHi = run.Answer(h_bHi);
        int bMid = run.Answer(h_bMid);
        int bLow = run.Answer(h_bLow);
        int scntlRun = run.Answer(h_scntlRun);

        int aVal = (aHi << 16) | (aMid << 8) | aLow;
        int bVal = (bHi << 16) | (bMid << 8) | bLow;
        Check(scntlRun == 0x03 && run.Machine.SystemControlUnit.SoundFetches > 0,
            "with repeat set SCNTL keeps bit0 play and bit1 repeat, and the channel fetched words",
            $"SCNTL=${scntlRun:X2}, fetches={run.Machine.SystemControlUnit.SoundFetches}");
        Check(bVal > aVal && bVal - aVal > 100,
            "the counter's read-only triple advances between two blanking instants — not a constant image",
            $"counter ${aVal:X6} at 10 100 → ${bVal:X6} at 70 100 (delta {bVal - aVal} bytes; ${aHi:X2}/${aMid:X2}/${aLow:X2} → ${bHi:X2}/${bMid:X2}/${bLow:X2})");

        // (c) a short repeat frame reaches the boundary: SINT is a pair 15 ticks apart (480 ns) on
        //     SoundFrameEnd, and the channel keeps playing across the boundary.
        var pulse = new PollBench();
        ProgramFrame(pulse, 1_000, 0x000200, 0x000240);
        pulse.Write(1_100, 0xFF8920, 0x0003);                 // 50 066 Hz so the frame ends quickly
        pulse.Write(2_000, 0xFF8901, 0x03);                   // play + repeat
        int h_afterFrames = pulse.Read(60_000, 0xFF8901);
        pulse.RunTo(62_000);
        int afterFrames = pulse.Answer(h_afterFrames);

        ValueLog sints = pulse.Machine.Engine.Log(Wires.SoundFrameEnd);
        int pairs = 0;
        int wrongGap = 0;
        for (int i = 0; i + 1 < sints.Count; i += 2)
        {
            if ((sints[i].Value & 1) == 1 && (sints[i + 1].Value & 1) == 0)
            {
                pairs++;
                if (sints[i + 1].Instant - sints[i].Instant != SystemControlUnit.SoundInterruptTicks)
                {
                    wrongGap++;
                }
            }
        }

        Check(pulse.Machine.SystemControlUnit.SoundInterrupts >= 1 && pairs >= 1 && wrongGap == 0,
            "a frame boundary emits the SINT record pair — 1 then 0, 15 ticks (480 ns) apart",
            $"{pulse.Machine.SystemControlUnit.SoundInterrupts} boundary(ies), {sints.Count} SoundFrameEnd record(s), {pairs} well-formed pair(s), {wrongGap} wrong gap(s)");
        Check(afterFrames == 0x03 && pulse.Machine.SystemControlUnit.SoundEnabled,
            "repeat=1 keeps playing across the boundary — SCNTL still reads $03",
            $"SCNTL=${afterFrames:X2} at 60 000, SoundEnabled={pulse.Machine.SystemControlUnit.SoundEnabled}");

        Console.WriteLine();
    }

    static void ProgramFrame(PollBench bench, long at, uint baseAddress, uint topAddress)
    {
        bench.Write(at, 0xFF8903, (ushort)((baseAddress >> 16) & 0xFF));
        bench.Write(at + 10, 0xFF8905, (ushort)((baseAddress >> 8) & 0xFF));
        bench.Write(at + 20, 0xFF8907, (ushort)(baseAddress & 0xFE));
        bench.Write(at + 30, 0xFF890F, (ushort)((topAddress >> 16) & 0xFF));
        bench.Write(at + 40, 0xFF8911, (ushort)((topAddress >> 8) & 0xFF));
        bench.Write(at + 50, 0xFF8913, (ushort)(topAddress & 0xFE));
    }

    // ---- 6. video counter beam poll: $FF8207/$FF8209 -----------------------------------------

    static void TheVideoPoll()
    {
        Console.WriteLine("6. video counter — $FF8207/$FF8209 running bytes, a bounded pass wait, STE-writable stores");
        PollRow row = RowsOf("video-counter").Single(r => r.RowId == "video-beam");
        Check(row.Address.Contains("$FF8207", StringComparison.Ordinal)
              && row.Bits.Contains("writable on STE", StringComparison.Ordinal),
            "the table's video row names the counter pair and its STE write net (#341)",
            $"{row.Address} — {row.Bits}");

        var bench = new PollBench();
        bench.Write(1_000, 0xFF8201, 0x02, bytes: true);        // STE base $023400: high $FF8201, mid $FF8203, low $FF820D
        bench.Write(1_400, 0xFF8203, 0x34, bytes: true);
        bench.Write(1_800, 0xFF820D, 0x00, bytes: true);        // base low is $FF820D on STE (#341)
        // #492: the base latches are read at the field's reload (the `FRAME` pulse, the wrap), so a
        // base store during the first 60 Hz field is invisible until the second one: every read of
        // this row sits one 60 Hz field (263 × 2 032 = 534 416 ticks) later.
        const long after = 263 * 2_032L;
        // #408 re-base: after /RESET the machine is 60 Hz (design §4.4) — 2 032-tick lines, the
        // window on lines 34…233 — and the video counter is the live address: the line's start
        // ($023400 + 6 × 160 = $0237C0 on line 40, the seventh window line) plus two bytes per
        // fetched word on the line's 16-tick grid from tick 176 (first word at 81 456, the last
        // of the 80 words at 82 720, the window closed at tick 1 488 = 82 768).
        //   read low at 81 320: before the first word — 0 words → $0237C0 (low $C0, mid $37)
        //   read mid/low at 82 800/82 820: the line's plateau — 80 words → $023860 (mid $38, low $60)
        //   store $FF8207 = $00 at 82 900 and $FF8209 = $77 at 82 940: the plateau holds the word
        //   count at 80, so the written bytes read back as written ($020076: A0 ignored)
        //   read mid/low at 83 000/83 040: $020076 (mid $00, low $76)
        int h_earlyLow = bench.Read(after + 81_320, 0xFF8209, bytes: true);
        int h_mid1 = bench.Read(after + 82_800, 0xFF8207, bytes: true);
        int h_low1 = bench.Read(after + 82_820, 0xFF8209, bytes: true);
        bench.Write(after + 82_900, 0xFF8207, 0x00, bytes: true);       // STE-writable counter triple (#341)
        bench.Write(after + 82_940, 0xFF8209, 0x77, bytes: true);       // A0 is ignored by the word-wide fetch
        int h_mid2 = bench.Read(after + 83_000, 0xFF8207, bytes: true);
        int h_low2 = bench.Read(after + 83_040, 0xFF8209, bytes: true);
        bench.RunTo(after + 83_400);
        int earlyLow = bench.Answer(h_earlyLow);
        int mid1 = bench.Answer(h_mid1);
        int low1 = bench.Answer(h_low1);
        int mid2 = bench.Answer(h_mid2);
        int low2 = bench.Answer(h_low2);

        Check(earlyLow == 0xC0 && mid1 == 0x38 && low1 == 0x60,
            "the counter walks the window's 80 words — $0237C0 before the first word, $023860 after the last (+160 bytes, the mid byte carrying the base's $34 to the running $38)",
            $"low ${earlyLow:X2} at 81 320 → mid ${mid1:X2}, low ${low1:X2} at 82 800/82 820 (wanted $C0 → $38/$60)");
        Check(mid2 == 0x00 && low2 == 0x76,
            "stores to the counter triple write it in place on the STE — $FF8207=$00 and $FF8209=$77 leaves $76 (A0 ignored, #341)",
            $"after stores of $00/$77: $FF8207=${mid2:X2}, $FF8209=${low2:X2} (wanted $00/$76)");
        Check(bench.Machine.SystemControlUnit.BusFaults == 0,
            "the counter triple's reads and stores fault nothing",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s)");

        Console.WriteLine();
    }

    // ---- 7. absent SCC: out of scope, the model's decode recorded ----------------------------

    static void TheSccAbsence()
    {
        Console.WriteLine("7. absent SCC — $FF8C81/83/85/87 out of scope on this 1040STE, the decode recorded");
        PollRow row = RowsOf("scc").Single(r => r.RowId == "scc-absent");

        var bench = new PollBench();
        int h_a = bench.Read(1_000, 0xFF8C81, bytes: true);
        int h_b = bench.Read(1_200, 0xFF8C83, bytes: true);
        int h_c = bench.Read(1_400, 0xFF8C85, bytes: true);
        int h_d = bench.Read(1_600, 0xFF8C87, bytes: true);
        bench.RunTo(3_000);
        int a = bench.Answer(h_a);
        int b = bench.Answer(h_b);
        int c = bench.Answer(h_c);
        int d = bench.Answer(h_d);

        Check(a == 0x00FF && b == 0x00FF && c == 0x00FF && d == 0x00FF,
            "the four SCC addresses answer the block's idle image $FF — no SCC is fitted on this board",
            $"$FF8C81/83/85/87 = ${a:X4}/${b:X4}/${c:X4}/${d:X4}");
        Check(bench.Machine.SystemControlUnit.BusFaults == 0,
            "and the model's decode does not fault them (measured divergence from §4's “access faults”; recorded, not changed)",
            $"{bench.Machine.SystemControlUnit.BusFaults} fault(s), row {row.RowId}: {row.Address}");

        Console.WriteLine();
    }

    // ---- 8. the drive/port block: neutral idle answers, no busy-wait -------------------------

    static void ThePortBlock()
    {
        Console.WriteLine("8. drive/port block — $FF9200/$FF9202, $FF9211/13/15/17, $FF9220/$FF9222 answer idle");
        PollRow row = RowsOf("port").Single(r => r.RowId == "port-drive");
        Check(row.Release.Contains("busy-wait", StringComparison.Ordinal)
              && row.Bits.Contains("$24", StringComparison.Ordinal),
            "the port row records no busy-wait in the corpus and the neutral $24 pad answer",
            $"{row.Address}");

        var bench = new PollBench();
        int h_dipProbe = bench.Read(1_000, 0xFF9201, bytes: true);   // EmuTOS detect_dip_switches' probe
        int h_padWord = bench.Read(1_200, 0xFF9200);                 // word-only joypad word
        int h_padAnalog = bench.Read(1_400, 0xFF9211, bytes: true);  // analog pad byte
        int h_penWord = bench.Read(1_600, 0xFF9220);                 // light pen word
        bench.RunTo(3_000);
        int dipProbe = bench.Answer(h_dipProbe);
        int padWord = bench.Answer(h_padWord);
        int padAnalog = bench.Answer(h_padAnalog);
        int penWord = bench.Answer(h_penWord);

        Check(dipProbe == 0x00FF && bench.Machine.SystemControlUnit.BusFaults == 0,
            "the $FF9201 probe answers the idle image $FF without faulting — detect_dip_switches is not stopped",
            $"$FF9201=${dipProbe:X4}, {bench.Machine.SystemControlUnit.BusFaults} fault(s)");
        Check(padWord == 0xFFFF && padAnalog == 0x0024 && penWord == 0x0000,
            "the pads answer the neutral idle word $FFFF and analog $24, the pen $0000",
            $"$FF9200=${padWord:X4} (wanted $FFFF), $FF9211=${padAnalog:X4} (wanted $24), $FF9220=${penWord:X4} (wanted $0000)");

        Console.WriteLine();
    }

    // ---- the bench -------------------------------------------------------------------------

    /// <summary>
    /// One machine, its chips launched, the CPU held in `stop #$2700`, and a scripted bus master
    /// with the MFP's pins attached so a driver's act (`Pin`, `Sink`, `DiskDone`) reaches the
    /// Timers. Every access goes through the System Control Unit's decode.
    /// </summary>
    sealed class PollBench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal PollBench(bool media = false)
        {
            Machine = new MachineModel();
            if (media)
            {
                Machine.Disk.Drive(0).Insert(DiskMedia.Formatted(), 0);
            }

            var rom = new byte[0x40000];
            rom[0] = 0x00;
            rom[1] = 0x07;
            rom[2] = 0xF0;
            rom[3] = 0x00;      // SSP
            rom[4] = 0x00;
            rom[5] = 0x00;
            rom[6] = 0x01;
            rom[7] = 0x00;      // PC — the held program below
            Machine.LoadRom(rom);

            // The held guest: `stop #$2700` at $100 in RAM (LoadRom mirrors only the vectors).
            Span<byte> ram = Machine.Ram.MachineBytes;
            ram[0x100] = 0x4E;
            ram[0x101] = 0x72;
            ram[0x102] = 0x27;
            ram[0x103] = 0x00;

            _driver = new WorkloadDriver(Machine.Engine, _steps, Machine.Timers);
            Machine.Engine.Add(_driver);
        }

        internal MachineModel Machine { get; }

        internal void Write(long at, uint address, ushort value, bool bytes = false) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, value, bytes));

        int _stagedReads;

        internal int Read(long at, uint address, bool bytes = false)
        {
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0, bytes));
            return _stagedReads++;
        }

        internal void Pin(long at, int bit, bool level) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Pin, (uint)bit, (ushort)(level ? 1 : 0)));

        internal ushort Answer(int index) => _driver.Answers[index];

        internal int AnswerCount => _driver.Answers.Count;

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                // Every chip a poll row reads, without launching Video: the SCU answers the
                // driver's script and owns the counter/fetch. The CPU is launched only for the
                // blitter rows (`cpu: true`), where its stopped bus-control unit serves grants.
                Machine.SystemControlUnit.Launch();
                Machine.Timers.Launch();
                Machine.Sound.Launch();
                Machine.Disk.Launch();
                Machine.Controllers.Launch();   // its own coroutine and both ACIAs'
                Machine.Blitter.Launch();

                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }
    }

    /// <summary>
    /// The 68000 program bench for the guest's own blitter wait: vectors through the ROM, a
    /// program at $100 in RAM, then `Machine.Start()` — the CPU executes `tas`/`bmi.s` for real.
    /// </summary>
    sealed class GuestBench
    {
        readonly List<ushort> _code = [];
        bool _started;

        internal GuestBench()
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            rom[0] = 0x00;
            rom[1] = 0x07;
            rom[2] = 0xF0;
            rom[3] = 0x00;
            rom[4] = 0x00;
            rom[5] = 0x00;
            rom[6] = 0x01;
            rom[7] = 0x00;
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

        internal GuestBench MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);                       // move.w #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);                       // move.b #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench Lea(uint address)
        {
            _code.Add(0x41F9);                       // lea (xxx).L,a0
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench TasA0()
        {
            _code.Add(0x4AD0);                       // tas (a0)
            return this;
        }

        internal GuestBench BmiSelf()
        {
            _code.Add(0x6BFC);                       // bmi.s back 4 bytes — to the tas
            return this;
        }

        internal GuestBench LoadW(uint address, int register)
        {
            _code.Add((ushort)(0x3039 + (register << 9)));  // move.w (xxx).L,dN
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench LoadB(uint address, int register)
        {
            _code.Add((ushort)(0x1039 + (register << 9)));  // move.b (xxx).L,dN
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench StoreW(int register, uint address)
        {
            _code.Add((ushort)(0x33C0 + register));  // move.w dN,(xxx).L
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal GuestBench Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
            return this;
        }

        internal void Poke(uint address, ushort value)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            ram[(int)address] = (byte)(value >> 8);
            ram[(int)address + 1] = (byte)value;
        }

        internal void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int i = 0; i < _code.Count; i++)
            {
                ram[0x100 + (i * 2)] = (byte)(_code[i] >> 8);
                ram[0x101 + (i * 2)] = (byte)_code[i];
            }

            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }

    // ---- the verdict -----------------------------------------------------------------------

    static void Check(bool condition, string what, string? detail = null)
    {
        _checks++;
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
