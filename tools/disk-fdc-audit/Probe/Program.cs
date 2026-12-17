using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;

namespace DiskFdcAudit;

/// <summary>
/// CPU-visible probe for the disk subsystem audit (tools/disk-fdc-audit).
/// It creates a real Machine, runs a tiny STOP program on the 68000 so the bus is
/// free, and drives every access as a real bus cycle (assert/release protocol)
/// through the System Control Unit's decode.  Reads and writes therefore carry
/// the exact bus contract the CPU uses: $FF8604/$FF8606 word-only registers,
/// byte-only PSG ports, odd-byte DMA pointer registers, and the DMA's burst
/// engine running on the real SCU/Disk/Drive/Media objects.
/// </summary>
internal static class Program
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("usage: disk-fdc-probe MANIFEST.json OUT.json");
            return 2;
        }

        string manifestPath = args[0];
        string outPath = args[1];
        var readOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var manifest = JsonSerializer.Deserialize<List<CaseSpec>>(File.ReadAllText(manifestPath), readOptions)
                       ?? [];
        var results = new List<Dictionary<string, object?>>();
        foreach (var spec in manifest)
        {
            var entry = new Dictionary<string, object?> { ["id"] = spec.Id, ["case"] = spec.Case };
            try
            {
                entry["obs"] = Run(spec);
                entry["ok"] = true;
            }
            catch (Exception ex)
            {
                entry["ok"] = false;
                entry["error"] = $"{ex.GetType().Name}: {ex.Message}";
            }
            results.Add(entry);
        }

        File.WriteAllText(outPath, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    sealed class CaseSpec
    {
        public string Id { get; set; } = "";
        public string Case { get; set; } = "";
        public string? Fixture { get; set; }
        public Dictionary<string, JsonElement>? Params { get; set; }

        public int Int(string name, int fallback = 0) =>
            Params != null && Params.TryGetValue(name, out var v) ? (v.ValueKind == JsonValueKind.String ? int.Parse(v.GetString()!) : v.GetInt32()) : fallback;

        public bool Bool(string name, bool fallback = false) =>
            Params != null && Params.TryGetValue(name, out var v) ? v.GetBoolean() : fallback;

        public string Str(string name, string fallback = "") =>
            Params != null && Params.TryGetValue(name, out var v) ? (v.GetString() ?? fallback) : fallback;

        public double Dbl(string name, double fallback = 0) =>
            Params != null && Params.TryGetValue(name, out var v) ? v.GetDouble() : fallback;
    }

    static Dictionary<string, object?> Run(CaseSpec s) => s.Case switch
    {
        "bus_decode_aliases" => BusDecodeAliases(s),
        "bus_byte_faults" => BusByteFaults(s),
        "fdc_reaccess" => FdcReaccess(s),
        "dma_pointer_alignment" => DmaPointerAlignment(s),
        "dma_status_count" => DmaStatusCount(s),
        "psg_side_select" => PsgSideSelect(s),
        "psg_drive_select" => PsgDriveSelect(s),
        "intrq_clear" => IntrqClear(s),
        "type1_step_u_direction" => Type1StepUDirection(s),
        "type1_seek_rate" => Type1SeekRate(s),
        "type1_verify" => Type1Verify(s),
        "type1_motor" => Type1Motor(s),
        "read_sector_dma" => ReadSectorDma(s),
        "read_track_dma" => ReadTrackDma(s),
        "read_address" => ReadAddress(s),
        "write_sector_dma" => WriteSectorDma(s),
        "write_track_dma" => WriteTrackDma(s),
        "multi_read_dma" => MultiReadDma(s),
        "force_interrupt" => ForceInterrupt(s),
        "d4_index" => D4Index(s),
        _ => throw new InvalidOperationException($"unknown case '{s.Case}'")
    };

    // =========================================================================================
    // Bus-level decode / DMA / PSG
    // =========================================================================================

    static Dictionary<string, object?> BusDecodeAliases(CaseSpec s)
    {
        var b = new Bench(null, warm: false);
        long t = b.Now;
        // mode -> track register, write through $FF8604, then aliases $FF860C/$FF8608.
        b.WriteWord(t, 0xFF8606, 0x0002); t += 200;
        b.WriteWord(t, 0xFF8604, 0x0005); t += 400;
        b.WriteWord(t, 0xFF8606, 0x0002); t += 200;
        b.WriteWord(t, 0xFF860C, 0x0006); t += 400;   // register 0 (A1 = 0) alias
        b.WriteWord(t, 0xFF8606, 0x0004); t += 200;   // sector register
        b.WriteWord(t, 0xFF8608, 0x0007); t += 400;   // register 0? $FF8608 has A1=0 -> window to selected reg (sector)
        // $FF860E is the mode alias; a mode write there selects track.
        b.WriteWord(t, 0xFF860E, 0x0002); t += 600;
        int tr1 = b.ReadWord(t, 0xFF8604); t += 600;
        int tr2 = b.ReadWord(t, 0xFF860C); t += 600;
        b.WriteWord(t, 0xFF8606, 0x0004); t += 400;
        int sr1 = b.ReadWord(t, 0xFF8604); t += 600;
        int sr2 = b.ReadWord(t, 0xFF8608); t += 600;
        b.Run();

        return new Dictionary<string, object?>
        {
            ["track_via_8604"] = b.Answer(tr1),
            ["track_via_860C"] = b.Answer(tr2),
            ["sector_via_8604"] = b.Answer(sr1),
            ["sector_via_8608"] = b.Answer(sr2),
            ["faults"] = b.Driver.Faulted.Count,
        };
    }

    static Dictionary<string, object?> BusByteFaults(CaseSpec s)
    {
        var b = new Bench(null, warm: false);
        long t = b.Now;
        uint[] words = [0xFF8604, 0xFF8606, 0xFF8608, 0xFF860A, 0xFF860C, 0xFF860E];
        foreach (uint a in words)
        {
            b.WriteByte(t, a, 0x55, evenByte: true); t += 300;
            b.ReadByte(t, a, evenByte: true); t += 300;
        }
        b.Run();
        int faults = b.Driver.Faulted.Count(x => x);
        return new Dictionary<string, object?>
        {
            ["fault_count"] = faults,
            ["all_faulted"] = faults == words.Length * 2,
            ["scu_bus_faults"] = b.Machine.SystemControlUnit.BusFaults,
        };
    }

    static Dictionary<string, object?> FdcReaccess(CaseSpec s)
    {
        var b = new Bench(null, warm: false);
        long t = b.Now;
        b.WriteWord(t, 0xFF8606, 0x0002); t += 200;      // track register
        b.WriteWord(t, 0xFF8604, 0x0055); t += 200;      // TR <- $55 at t
        long written = t - 200;
        // 100 ticks later (< 512 = 16 us): same register must answer its previous value.
        b.WriteWord(t + 0, 0xFF8606, 0x0002);
        int early = b.ReadWord(t + 100, 0xFF8604);
        // After the guard: the new value.
        b.WriteWord(t + 3000, 0xFF8606, 0x0002);
        int late = b.ReadWord(t + 3200, 0xFF8604);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["early"] = b.Answer(early),
            ["late"] = b.Answer(late),
            ["delay_ticks"] = (t + 100) - written,
        };
    }

    static Dictionary<string, object?> DmaPointerAlignment(CaseSpec s)
    {
        var b = new Bench(null, warm: false);
        long t = b.Now;
        b.WriteByte(t, 0xFF860D, 0xFF, evenByte: false); t += 400;
                b.WriteByte(t, 0xFF860B, 0x11, evenByte: false); t += 400;
                b.WriteByte(t, 0xFF8609, 0x4C, evenByte: false); t += 400;
        int hi = b.ReadByte(t, 0xFF8609, evenByte: false); t += 400;
        int mid = b.ReadByte(t, 0xFF860B, evenByte: false); t += 400;
        int lo = b.ReadByte(t, 0xFF860D, evenByte: false); t += 400;
        b.Run();
        return new Dictionary<string, object?>
        {
            ["high"] = (byte)(b.Answer(hi) & 0xFF),
            ["mid"] = (byte)(b.Answer(mid) & 0xFF),
            ["low"] = (byte)(b.Answer(lo) & 0xFF),
        };
    }

    static Dictionary<string, object?> DmaStatusCount(CaseSpec s)
    {
        var b = new Bench(null, warm: false);
        long t = b.Now;
        int st0 = b.ReadWord(t, 0xFF8606); t += 600;
        // Put a known last-window value, then load the sector count.
        b.WriteWord(t, 0xFF8606, 0x0002); t += 200;      // track register
        b.WriteWord(t, 0xFF8604, 0x0055); t += 600;
        b.WriteWord(t, 0xFF8606, 0x0010); t += 200;      // $FF8604 = sector count
        b.WriteWord(t, 0xFF8604, 0x0002); t += 600;
        int st1 = b.ReadWord(t, 0xFF8606); t += 600;
        int countRead = b.ReadWord(t, 0xFF8604); t += 600;
        // Toggling bit 8 resets the DMA count.
        b.WriteWord(t, 0xFF8606, 0x0100); t += 600;
        int st2 = b.ReadWord(t, 0xFF8606); t += 600;
        b.Run();
        return new Dictionary<string, object?>
        {
            ["status_reset"] = b.Answer(st0),
            ["status_loaded"] = b.Answer(st1),
            ["count_readback"] = b.Answer(countRead),
            ["status_after_toggle"] = b.Answer(st2),
        };
    }

    static Dictionary<string, object?> PsgSideSelect(CaseSpec s)
    {
        int side = s.Int("side", 0);
        var media = LoadFixture(s.Fixture!);
        var b = new Bench(media, warm: true, side: side);
        long t = b.Now;
        long cmd = b.ScheduleReadSector(ref t, track: 0, sector: 1, cmd: 0x88, dest: 0x080000, count: 1);
        var polls = b.ScheduleStatusPolls(cmd + 5_000, cmd + 500 * 32_000L, 20_000);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["ram_hex"] = Hex(b.ReadRam(0x080000, 16)),
            ["status"] = b.LastStatus(polls),
        };
    }

    static Dictionary<string, object?> PsgDriveSelect(CaseSpec s)
    {
        bool driveB = s.Bool("drive_b");
        var media = LoadFixture(s.Fixture!);
        var b = new Bench(media, warm: true, driveB: driveB);
        long t = b.Now;
        // Type I image via idle Force Interrupt ($D0), then read status (WPRT bit 6).
        b.FdcWrite(t, 0, 0xD0); t += 20_000;
        int st = b.StatusRead(t); t += 20_000;
        b.Run();
        return new Dictionary<string, object?>
        {
            ["status"] = b.Answer(st),
        };
    }

    static Dictionary<string, object?> IntrqClear(CaseSpec s)
    {
        var media = DiskMedia.Formatted();
        var b = new Bench(media, warm: true);
        long t = b.Now;
        long cmd1 = t + 20_000;
        b.FdcWrite(cmd1, 0, 0x08);          // Restore, h=0, rate 6 ms: quick at track 0
        long g1t = cmd1 + 250_000;          // after completion (one 6 ms pulse + margin)
        int g1 = b.ReadByte(g1t, 0xFFFA01, evenByte: false); // GPIP: bit5 low = FDINT asserted
        long cmd2 = cmd1 + 300_000;
        b.FdcWrite(cmd2, 0, 0x08);          // a new command clears INTRQ
        long g2t = cmd2 + 1_000;            // before the second Restore finishes
        int g2 = b.ReadByte(g2t, 0xFFFA01, evenByte: false);
        long stt = cmd2 + 60_000;
        int st = b.StatusRead(stt);
        long g3t = stt + 3_000;
        int g3 = b.ReadByte(g3t, 0xFFFA01, evenByte: false);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["gpip_after_first"] = b.Answer(g1),
            ["gpip_after_new_command"] = b.Answer(g2),
            ["status_after_second"] = b.Answer(st),
            ["gpip_after_status_read"] = b.Answer(g3),
        };
    }

    // =========================================================================================
    // Type I
    // =========================================================================================

    static Dictionary<string, object?> Type1StepUDirection(CaseSpec s)
    {
        var outs = new List<Dictionary<string, object?>>();

        // A: Step In, h=1, u=0 ($48): physical head moves, Track Register must stay 0.
        {
            var b = new Bench(DiskMedia.Formatted(), warm: true);
            long t = b.Now;
            b.FdcWrite(t, 0, 0x48); t += 250_000;
            int tr = b.FdcRead(t, 1); t += 3_000;
            int st = b.StatusRead(t);
            b.Run();
            outs.Add(new Dictionary<string, object?>
            {
                ["sub"] = "step_in_u0",
                ["track_register"] = b.Answer(tr) & 0xFF,
                ["status"] = b.Answer(st),
            });
        }

        // B: Step Out, h=1, u=0 ($68) after moving to track 1 with u=1 ($58): TR stays 1.
        {
            var b = new Bench(DiskMedia.Formatted(), warm: true);
            long t = b.Now;
            b.FdcWrite(t, 0, 0x58); t += 250_000;   // Step In, u=1
            b.FdcWrite(t, 0, 0x68); t += 250_000;   // Step Out, u=0
            int tr = b.FdcRead(t, 1); t += 3_000;
            int st = b.StatusRead(t);
            b.Run();
            outs.Add(new Dictionary<string, object?>
            {
                ["sub"] = "step_out_u0",
                ["track_register"] = b.Answer(tr) & 0xFF,
                ["status"] = b.Answer(st),
            });
        }

        // C: direction memory: two Step Ins, one Step Out, then plain Step (u=1) must go out.
        {
            var b = new Bench(DiskMedia.Formatted(), warm: true);
            long t = b.Now;
            b.FdcWrite(t, 0, 0x58); t += 250_000;   // Step In -> track 1
            b.FdcWrite(t, 0, 0x58); t += 250_000;   // Step In -> track 2
            b.FdcWrite(t, 0, 0x78); t += 250_000;   // Step Out, u=1 -> track 1
            b.FdcWrite(t, 0, 0x38); t += 250_000;   // plain Step, u=1, must continue out -> track 0
            int tr = b.FdcRead(t, 1); t += 3_000;
            int st = b.StatusRead(t);
            b.Run();
            outs.Add(new Dictionary<string, object?>
            {
                ["sub"] = "step_direction_memory",
                ["track_register"] = b.Answer(tr) & 0xFF,
                ["status"] = b.Answer(st),
            });
        }

        return new Dictionary<string, object?> { ["subtests"] = outs };
    }

    static Dictionary<string, object?> Type1SeekRate(CaseSpec s)
    {
        int rateField = s.Int("rate", 0);
        var b = new Bench(DiskMedia.Formatted(), warm: true);
        long t = b.Now;
        b.FdcWrite(t, 0, 0x5A); t += 100_000;      // Step In u=1 h=1 rate 2 (2 ms) -> track 1
        b.FdcWrite(t, 3, 0x00); t += 2_000;        // data register = 0
        long cmd = t + 4_000;
        b.FdcWrite(cmd, 0, (byte)(0x18 | rateField)); // Seek h=1 v=0, rate field
        var polls = b.ScheduleStatusPolls(cmd + 2_000, cmd + 700_000, 5_000);
        int tr = b.FdcRead(cmd + 705_000, 1);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["rate_field"] = rateField,
            ["busy_clear_ticks"] = b.BusyClearTicks(polls, cmd),
            ["status_end"] = b.LastStatus(polls),
            ["track_register"] = (byte)(b.Answer(tr) & 0xFF),
        };
    }

    static Dictionary<string, object?> Type1Verify(CaseSpec s)
    {
        var media = LoadFixture(s.Fixture!);
        int trackReg = s.Int("track_reg", 0);
        int dataReg = s.Int("data_reg", 0);
        int cmd = s.Int("cmd", 0x1F);
        int timeoutMs = s.Int("timeout_ms", 1400);
        var b = new Bench(media, warm: true);
        long t = b.Now;
        b.FdcWrite(t, 1, (byte)trackReg); t += 2_000;
        b.FdcWrite(t, 3, (byte)dataReg); t += 2_000;
        long c = t + 2_000;
        b.FdcWrite(c, 0, (byte)cmd);
        var polls = b.ScheduleStatusPolls(c + 1_000, c + timeoutMs * 32_000L, 2_000);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["busy_clear_ms"] = b.BusyClearMs(polls, c),
            ["status_end"] = b.LastStatus(polls),
        };
    }

    static Dictionary<string, object?> Type1Motor(CaseSpec s)
    {
        var b = new Bench(DiskMedia.Formatted(), warm: false);
        int motorCmd = s.Int("cmd", 0x00);
        long t = b.Now;
        long cmd = t + 2_000;
        b.FdcWrite(cmd, 0, (byte)motorCmd); // Restore h=0 ($00) or h=1 ($08)
        var polls = b.ScheduleStatusPolls(cmd + 20_000, cmd + 3_600_000L * 32, 100 * 32_000L);
        b.Run();
        var trace = new List<Dictionary<string, object?>>();
        foreach (var p in polls)
        {
            trace.Add(new Dictionary<string, object?>
            {
                ["ms"] = Math.Round((p.T - cmd) / 32_000.0, 2),
                ["status"] = b.Answer(p.Answer),
            });
        }
        return new Dictionary<string, object?> { ["trace"] = trace };
    }

    // =========================================================================================
    // Generic Transfer / Type II-III handlers
    // =========================================================================================

    static Dictionary<string, object?> ReadSectorDma(CaseSpec s)
    {
        var media = s.Fixture != null ? LoadFixture(s.Fixture) : DiskMedia.Formatted();
        if (s.Bool("write_protect"))
        {
            media.SetWriteProtected(true);
        }
        int side = s.Int("side", 0);
        bool driveB = s.Bool("drive_b");
        var b = new Bench(media, warm: true, side: side, driveB: driveB);
        int track = s.Int("track", 0);
        int sector = s.Int("sector", 1);
        int cmd = s.Int("cmd", 0x88);
        int dmaCount = s.Int("dma_count", 1);
        int timeoutMs = s.Int("timeout_ms", 800);
        double pollMs = s.Dbl("poll_ms", 10);
        int hexLimit = s.Int("hex_limit", 1100);
        int headOffset = s.Int("head_offset", -1);
        bool twoReads = s.Bool("two_reads");
        bool alignToIndex = s.Bool("align_to_index") || headOffset >= 0;
        var trackMap = media.GetTrack(track, side);
        long t = b.Now;
        if (s.Bool("seek_physical") && track > 0)
        {
            b.ScheduleSeek(ref t, track);
        }
        b.PokeRam(0x080000, 4096, 0xA5);
        long cmd1 = b.ScheduleReadSector(ref t, track, sector, cmd, 0x080000, dmaCount,
            headOffsetTicks: headOffset >= 0 ? headOffset * 1024L : 0, alignToIndex: alignToIndex);
        long secondCmd = -1;
        long secondDest = 0x081000;
        if (twoReads)
        {
            secondCmd = cmd1 + 500 * 32_000L;   // 500 ms: one sector search+read is done
            b.PokeRam(secondDest, 1024, 0xA5);
            long tt = secondCmd - 5000;
            b.DmaAddress(tt, (uint)secondDest); tt += 1200;
            b.DmaCount(tt, (ushort)dmaCount); tt += 800;
            b.FdcWrite(secondCmd - 2000, 1, (byte)track);
            b.FdcWrite(secondCmd - 1000, 2, (byte)sector);
            b.FdcWrite(secondCmd, 0, (byte)cmd);
            var polls2 = b.ScheduleStatusPolls(secondCmd + 5_000, secondCmd + timeoutMs * 32_000L, Math.Max(1, (long)(pollMs * 32_000)));
            b.Run();
            return new Dictionary<string, object?>
            {
                ["ram_hex"] = Hex(b.ReadRam(0x080000, Math.Min(hexLimit, 512))),
                ["ram2_hex"] = Hex(b.ReadRam(secondDest, Math.Min(hexLimit, 512))),
                ["transfer2_bytes"] = b.DmaTransferBytes(secondDest),
                ["status_end"] = b.LastStatus(polls2),
                ["busy_clear_ms"] = b.BusyClearMs(polls2, secondCmd),
                ["media_track_sha"] = Sha(trackMap?.Bytes.ToArray() ?? []),
                ["media_track_len"] = trackMap?.Length ?? 0,
            };
        }
        var polls = b.ScheduleStatusPolls(cmd1 + 5_000, cmd1 + timeoutMs * 32_000L, Math.Max(1, (long)(pollMs * 32_000)));
        int sr = b.FdcRead(cmd1 + timeoutMs * 32_000L + 5_000, 2);
        int dmaSt = b.ReadWord(cmd1 + timeoutMs * 32_000L + 7_000, 0xFF8606);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["ram_hex"] = Hex(b.ReadRam(0x080000, Math.Min(hexLimit, 4096))),
            ["transfer_bytes"] = b.DmaTransferBytes(0x080000),
            ["busy_clear_ms"] = b.BusyClearMs(polls, cmd1),
            ["status_end"] = b.LastStatus(polls),
            ["sector_register"] = b.Answer(sr) & 0xFF,
            ["dma_status_word"] = b.Answer(dmaSt),
            ["media_track_sha"] = Sha(trackMap?.Bytes.ToArray() ?? []),
            ["media_track_len"] = trackMap?.Length ?? 0,
        };
    }

    static Dictionary<string, object?> ReadTrackDma(CaseSpec s)
    {
        var media = s.Fixture != null ? LoadFixture(s.Fixture) : DiskMedia.Formatted();
        int side = s.Int("side", 0);
        bool driveB = s.Bool("drive_b");
        var b = new Bench(media, warm: true, side: side, driveB: driveB);
        int track = s.Int("track", 0);
        int cmd = s.Int("cmd", 0xE8);
        int dmaCount = s.Int("dma_count", 16);
        int timeoutMs = s.Int("timeout_ms", 800);
        int pollMs = s.Int("poll_ms", 20);
        int hexLimit = s.Int("hex_limit", 128);
        var trackMap = media.GetTrack(track, side);
        long t = b.Now;
        if (s.Bool("seek_physical") && track > 0)
        {
            b.ScheduleSeek(ref t, track);
        }
        b.PokeRam(0x080000, 16384, 0xA5);
        b.DmaAddress(t, 0x080000); t += 1200;
        b.DmaCount(t, (ushort)dmaCount); t += 800;
        long cmdAt = t + 5000;
        b.FdcWrite(cmdAt - 2000, 1, (byte)track);
        b.FdcWrite(cmdAt, 0, (byte)cmd);
        var polls = b.ScheduleStatusPolls(cmdAt + 5_000, cmdAt + timeoutMs * 32_000L, pollMs * 32_000L);
        int sr = b.FdcRead(cmdAt + timeoutMs * 32_000L + 5_000, 2);
        b.Run();
        int transferred = b.DmaTransferBytes(0x080000);
        int trackLength = trackMap?.Length ?? transferred;
        byte[] ram = b.ReadRam(0x080000, Math.Max(0, Math.Min(Math.Max(transferred, trackLength), 16384)));
        return new Dictionary<string, object?>
        {
            ["transfer_bytes"] = transferred,
            ["ram_sha"] = Sha(ram),
            ["ram_hex"] = Hex(b.ReadRam(0x080000, Math.Min(hexLimit, 16384))),
            ["busy_clear_ms"] = b.BusyClearMs(polls, cmdAt),
            ["status_end"] = b.LastStatus(polls),
            ["sector_register"] = b.Answer(sr) & 0xFF,
            ["media_track_sha"] = Sha(trackMap?.Bytes.ToArray() ?? []),
            ["media_track_len"] = trackMap?.Length ?? 0,
        };
    }

    static Dictionary<string, object?> ReadAddress(CaseSpec s)
    {
        var media = s.Fixture != null ? LoadFixture(s.Fixture) : DiskMedia.Formatted();
        int side = s.Int("side", 0);
        bool driveB = s.Bool("drive_b");
        var b = new Bench(media, warm: true, side: side, driveB: driveB);
        int track = s.Int("track", 0);
        int idOffset = s.Int("id_offset", 76);         // offset from index of first ID byte (track byte)
        int trackLen = s.Int("track_len", 6250);
        int sectorInit = s.Int("sector_reg_init", 9);
        int cmd = s.Int("cmd", 0xC8);
        int timeoutMs = s.Int("timeout_ms", 80);
        int pollMs = s.Int("poll_ms", 2);
        bool readBytes = s.Bool("read_bytes", true);
        var trackMap = media.GetTrack(track, side);
        long t = b.Now;
        long index = b.IndexAligned(t + 100_000);
        long byteTicks = DiskLayout.RevolutionTicks / trackLen;
        long cmdAt = index;
        b.FdcWrite(cmdAt - 5000, 1, (byte)track);
        b.FdcWrite(cmdAt - 3000, 2, (byte)sectorInit);
        b.FdcWrite(cmdAt - 1000, 3, 0);
        b.FdcWrite(cmdAt, 0, (byte)cmd);
        var byteAns = new List<(long T, int Ans)>();
        if (readBytes)
        {
            for (int k = 0; k < 6; k++)
            {
                long at = cmdAt + (idOffset + k) * byteTicks + 200;
                int a = b.FdcRead(at, 3);
                byteAns.Add((at, a));
            }
        }
        long pollStart = Math.Max(cmdAt + 1_000, (byteAns.Count > 0 ? byteAns[^1].T : cmdAt) + 1_000);
        var pollList = b.ScheduleStatusPolls(pollStart, cmdAt + timeoutMs * 32_000L, pollMs * 32_000L);
        long endT = cmdAt + timeoutMs * 32_000L + 8_000;
        long srT = Math.Max(endT, byteAns.Count > 0 ? byteAns[^1].T + 2_000 : endT);
        int sr = b.FdcRead(srT + 2_000, 2);
        b.Run();
        var bytes = new List<int>();
        foreach (var (_, a) in byteAns)
        {
            bytes.Add(b.Answer(a) & 0xFF);
        }
        return new Dictionary<string, object?>
        {
            ["bytes"] = bytes,
            ["busy_clear_ms"] = b.BusyClearMs(pollList, cmdAt),
            ["status_end"] = b.LastStatus(pollList),
            ["sector_register"] = b.Answer(sr) & 0xFF,
            ["media_track_sha"] = Sha(trackMap?.Bytes.ToArray() ?? []),
            ["media_track_len"] = trackMap?.Length ?? 0,
        };
    }

    static Dictionary<string, object?> WriteSectorDma(CaseSpec s)
    {
        var media = DiskMedia.Formatted();
        if (s.Bool("write_protect"))
        {
            media.SetWriteProtected(true);
        }
        int side = s.Int("side", 0);
        var b = new Bench(media, warm: true, side: side);
        int track = s.Int("track", 0);
        int sector = s.Int("sector", 3);
        int byteVal = s.Int("pattern", 0xA5);
        int timeoutMs = s.Int("timeout_ms", 600);
        int hexLimit = s.Int("hex_limit", 520);
        double pollMs = s.Dbl("poll_ms", 10);
        int pollStartMs = s.Int("poll_start_ms", 300);
        bool alignToIndex = s.Bool("align_to_index");
        int cmd = s.Int("cmd", 0xA8);
        long t = b.Now;
        byte[] source = new byte[512];
        for (int i = 0; i < 512; i++) source[i] = (byte)(byteVal + i & 0xFF);
        b.PokeRam(0x090000, source);
        b.Dir = true;
        b.WriteMode(t, 0x0100); t += 1000;            // direction: memory -> device (toggle resets count)
        b.DmaAddress(t, 0x090000); t += 1200;
        b.DmaCount(t, 1); t += 800;
        long cmdAt = alignToIndex ? b.IndexAligned(t + 8000) : t + 5000;
        b.FdcWrite(cmdAt - 3000, 1, (byte)track);
        b.FdcWrite(cmdAt - 2000, 2, (byte)sector);
        b.FdcWrite(cmdAt, 0, (byte)cmd);              // Write Sector, h=1 (or $B8 multiple)
        var polls = b.ScheduleStatusPolls(cmdAt + pollStartMs * 32_000L + 5_000,
            cmdAt + timeoutMs * 32_000L, Math.Max(1, (long)(pollMs * 32_000)));
        byte[] before = media.GetTrack(track, side)?.Bytes.ToArray() ?? [];
        long afterWrite = cmdAt + timeoutMs * 32_000L + 5_000;
        int wsSr = b.FdcRead(afterWrite - 2_000, 2);

        long readDest = 0x080000;
        b.PokeRam(readDest, 1024, 0xEE);
        b.Dir = false;
        b.WriteMode(afterWrite, 0x0000); afterWrite += 1000; // toggle back to read direction
        b.DmaAddress(afterWrite, (uint)readDest); afterWrite += 1200;
        b.DmaCount(afterWrite, 1); afterWrite += 2800;
        long readCmd = afterWrite + 5000;
        b.FdcWrite(readCmd - 3000, 1, (byte)track);
        b.FdcWrite(readCmd - 2000, 2, (byte)sector);
        b.FdcWrite(readCmd, 0, 0x88);
        var readPolls = b.ScheduleStatusPolls(readCmd + 5_000, readCmd + timeoutMs * 32_000L, 10_000);
        b.Run();

        byte[] after = media.GetTrack(track, side)?.Bytes.ToArray() ?? [];
        return new Dictionary<string, object?>
        {
            ["status_write"] = b.LastStatus(polls),
            ["busy_write_ms"] = b.BusyClearMs(polls, cmdAt),
            ["fdc_refused"] = b.Machine.Disk.Fdc.RefusedWrites,
            ["write_sector_register"] = b.Answer(wsSr) & 0xFF,
            ["status_read"] = b.LastStatus(readPolls),
            ["ram_hex"] = Hex(b.ReadRam(readDest, Math.Min(hexLimit, 1024))),
            ["transfer_read_bytes"] = b.DmaTransferBytes(readDest),
            ["track_changed"] = !before.SequenceEqual(after),
            ["media_version"] = media.Version,
        };
    }

    static Dictionary<string, object?> WriteTrackDma(CaseSpec s)
    {
        string kind = s.Str("kind", "raw");
        int timeoutMs = s.Int("timeout_ms", 1000);
        var media = DiskMedia.Formatted();
        var b = new Bench(media, warm: true);
        long t = b.Now;
        byte[] stream = new byte[6250];
        Array.Fill(stream, (byte)0x4E);
        if (kind == "f5")
        {
            int at = 60;
            Array.Fill(stream, (byte)0x00, at, 12);
            stream[at + 12] = 0xF5; stream[at + 13] = 0xF5; stream[at + 14] = 0xF5;
            stream[at + 15] = 0xFE; stream[at + 16] = 0x00; stream[at + 17] = 0x00;
            stream[at + 18] = 0x01; stream[at + 19] = 0x02;
            stream[at + 20] = 0xF7;
            Array.Fill(stream, (byte)0x4E, at + 21, 22);
            int prem = at + 43;
            Array.Fill(stream, (byte)0x00, prem, 12);
            stream[prem + 12] = 0xF5; stream[prem + 13] = 0xF5; stream[prem + 14] = 0xF5;
            stream[prem + 15] = 0xFB;
            Array.Fill(stream, (byte)0x33, prem + 16, 512);
            stream[prem + 528] = 0xF7;
            Array.Fill(stream, (byte)0x4E, prem + 529, 40);
        }
        else
        {
            byte[] std = DiskLayout.StandardTrack(0, 0);
            std.CopyTo(stream, 0);
            // change sector 1 payload to $55 and recompute its data CRC
            int dam = DiskLayout.SectorOffset(1) + DiskLayout.DataMarkOffsetInSector;
            Array.Fill(stream, (byte)0x55, dam + 1, 512);
            ushort crc = Crc16(stream.AsSpan(dam - 3, 4 + 512));
            stream[dam + 513] = (byte)(crc >> 8);
            stream[dam + 514] = (byte)crc;
        }
        b.PokeRam(0x090000, stream);
        b.Dir = true;
        b.WriteMode(t, 0x0100); t += 1000;
        b.DmaAddress(t, 0x090000); t += 1200;
        b.DmaCount(t, 16); t += 800;
        long cmdAt = t + 5000;
        b.FdcWrite(cmdAt - 2000, 1, 0);
        b.FdcWrite(cmdAt, 0, 0xF8);                    // Write Track, h=1
        int pollStartMs = s.Int("poll_start_ms", 500);
        double pollMs = s.Dbl("poll_ms", 10);
        var polls = b.ScheduleStatusPolls(cmdAt + pollStartMs * 32_000L + 5_000,
            cmdAt + timeoutMs * 32_000L, Math.Max(1, (long)(pollMs * 32_000)));
        long afterWrite = cmdAt + timeoutMs * 32_000L + 5_000;

        // Attempt to read sector 1 back through the FDC.
        b.Dir = false;
        b.WriteMode(afterWrite, 0x0000); afterWrite += 1000;
        b.DmaAddress(afterWrite, 0x080000); afterWrite += 1200;
        b.DmaCount(afterWrite, 1); afterWrite += 2800;
        long readCmd = afterWrite + 5000;
        b.FdcWrite(readCmd - 3000, 1, 0);
        b.FdcWrite(readCmd - 2000, 2, 1);
        b.FdcWrite(readCmd, 0, 0x88);
        var rp = b.ScheduleStatusPolls(readCmd + 5_000, readCmd + 800_000, 20_000);
        b.Run();

        var map = media.GetTrack(0, 0);
        byte[] trackBytes = map?.Bytes.ToArray() ?? [];
        return new Dictionary<string, object?>
        {
            ["status_write"] = b.LastStatus(polls),
            ["busy_write_ms"] = b.BusyClearMs(polls, cmdAt),
            ["track_bytes_60_100"] = Hex(trackBytes.Skip(60).Take(40).ToArray()),
            ["track_has_A1_run"] = CountA1Run(trackBytes, 75),
            ["readback_status"] = b.LastStatus(rp),
            ["readback_hex"] = Hex(b.ReadRam(0x080000, 32)),
            ["readback_transfer"] = b.DmaTransferBytes(0x080000),
        };
    }

    static Dictionary<string, object?> MultiReadDma(CaseSpec s)
    {
        var media = DiskMedia.Formatted();
        var b = new Bench(media, warm: true);
        int sector = s.Int("sector", 1);
        int dmaCount = s.Int("dma_count", 1);
        int cmd = s.Int("cmd", 0x98);
        int timeoutMs = s.Int("timeout_ms", 3000);
        int pollMs = s.Int("poll_ms", 50);
        long t = b.Now;
        b.PokeRam(0x080000, 8192, 0xEE);
        long cmdAt = b.ScheduleReadSector(ref t, 0, sector, cmd, 0x080000, dmaCount);
        var polls = b.ScheduleStatusPolls(cmdAt + 5_000, cmdAt + timeoutMs * 32_000L, pollMs * 32_000L);
        int sr = b.FdcRead(cmdAt + timeoutMs * 32_000L + 5_000, 2);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["busy_clear_ms"] = b.BusyClearMs(polls, cmdAt),
            ["status_end"] = b.LastStatus(polls),
            ["sector_register"] = b.Answer(sr) & 0xFF,
            ["transfer_bytes"] = b.DmaTransferBytes(0x080000),
            ["ram_sha"] = Sha(b.ReadRam(0x080000, Math.Min(4096, Math.Max(0, b.DmaTransferBytes(0x080000))))),
            ["ram_hex"] = Hex(b.ReadRam(0x080000, 64)),
        };
    }

    static Dictionary<string, object?> ForceInterrupt(CaseSpec s)
    {
        var media = DiskMedia.Formatted();
        var b = new Bench(media, warm: true);
        int before = s.Int("before_cmd", 0x88);
        int delayMs = s.Int("delay_ms", 2);
        int force = s.Int("force_cmd", 0xD8);
        long t = b.Now;
        long cmdAt = t + 2000;
        b.FdcWrite(cmdAt, 0, (byte)before);
        long forceAt = cmdAt + delayMs * 32_000L;
        b.FdcWrite(forceAt, 0, (byte)force);
        var g1 = b.ScheduleGpipPolls(forceAt + 5_000, forceAt + 300_000, 10_000);
        long stAt = forceAt + 320_000;
        int st = b.StatusRead(stAt);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["gpip_low_any"] = g1.Any(p => (b.Answer(p.Answer) & 0x20) == 0),
            ["gpip_first_low_ms"] = b.FirstGpipLowMs(g1, forceAt),
            ["status_after"] = b.Answer(st),
        };
    }

    static Dictionary<string, object?> D4Index(CaseSpec s)
    {
        var media = DiskMedia.Formatted();
        var b = new Bench(media, warm: true);
        long t = b.Now;
        // Establish a Type I status image with an idle $D0.
        b.FdcWrite(t, 0, 0xD0); t += 10_000;
        long index = b.IndexAligned(t + 100_000);
        long cmd = index + 1_000_000;       // 31 ms after the previous index, mid-revolution
        b.FdcWrite(cmd, 0, 0xD4);           // Force Interrupt on index pulse
        var g = b.ScheduleGpipPolls(cmd + 1_000, cmd + 8_000_000, 20_000);
        b.Run();
        return new Dictionary<string, object?>
        {
            ["gpip_first_low_ms"] = b.FirstGpipLowMs(g, cmd),
            ["gpip_low_any"] = g.Any(p => (b.Answer(p.Answer) & 0x20) == 0),
            ["next_index_ms"] = Math.Round((index + 6_400_000 - cmd) / 32_000.0, 2),
        };
    }

    // =========================================================================================
    // Media helpers
    // =========================================================================================

    static DiskMedia LoadFixture(string path) => DiskImageLoader.Open(path).Media;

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

    static int CountA1Run(byte[] bytes, int at)
    {
        int n = 0;
        for (int i = 0; i + 2 < bytes.Length; i++)
        {
            if (bytes[i] == 0xA1 && bytes[i + 1] == 0xA1 && bytes[i + 2] == 0xA1) n++;
        }
        return n;
    }

    static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

// =============================================================================================
// Raw bus master: the 68000 wire protocol via SCU decode (copied from the harness WorkloadDriver
// shape, public API only).
// =============================================================================================

sealed class RawBus : Chip
{
    readonly List<Step> _script;
    readonly Engine _engine;
    long _answerSeq = long.MinValue;

    public RawBus(Engine engine, List<Step> script)
        : base(engine, 1, "audit-bus")
    {
        _engine = engine;
        _script = script;
    }

    public sealed record Step(long Instant, bool Write, uint Address, ushort Value, bool Byte);

    public List<ushort> Answers { get; } = [];
    public List<bool> Faulted { get; } = [];
    public int Exchanges { get; private set; }

    public void Launch() => _ = Drive();

    async ValueTask Drive()
    {
        foreach (Step step in _script)
        {
            if (step.Instant > Clock)
            {
                await ReadAt(step.Instant, Channels.Register);
            }
            await Access(step.Write, step.Address, step.Value, step.Byte);
        }
    }

    async ValueTask Access(bool write, uint address, ushort value, bool bytes = false)
    {
        long at = Math.Max(Clock, _engine.MachineTime);
        bool odd = (address & 1) != 0;
        bool byteAccess = odd || bytes;
        int lane = byteAccess ? (int)(address & 1) : 0x10;
        ushort control = (ushort)((write ? 0x0100 : 0) | lane | (1 << 12));

        Write(at, Wires.Bus, 0xFF00, (ushort)(address >> 16));
        Write(at, Wires.Bus, 0xFFFE, (ushort)(address & 0xFFFE));
        Write(at, Wires.Bus, 0xFFFF, control);
        Write(at, Wires.Bus, 0xFFFF, write ? value : (ushort)0);

        // A CPU that booted before this script left its own Answer records in the log.
        // Wait for a record newer than every record already present at this instant.
        ValueLog before = _engine.Log(Wires.Answer);
        int previous = before.IndexAtOrBefore(at);
        _answerSeq = previous >= 0 ? before[previous].Seq : long.MinValue;
        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);

        long answerInstant = Clock;
        ValueLog answers = _engine.Log(Wires.Answer);
        int consumed = answers.IndexAtOrBefore(answerInstant);
        if (consumed >= 0)
        {
            _answerSeq = answers[consumed].Seq;
        }
        Faulted.Add(consumed >= 0 && (answers[consumed].Value & 0x0001) == 0);
        if (!write)
        {
            ValueLog md = _engine.Log(Wires.Md);
            int index = md.IndexAtOrBefore(answerInstant);
            ushort answered = index >= 0 && md[index].Instant == answerInstant
                ? (ushort)(md[index].Value & 0xFFFF)
                : (ushort)0;
            Answers.Add(answered);
        }
        Write(answerInstant, Wires.Bus, 0x8000, 0x8000);
        Exchanges++;
    }
}

// =============================================================================================
// Bench: a Machine with a STOPped CPU, a RawBus script, a warm drive and bus-level helpers.
// =============================================================================================

sealed class Bench
{
    public const long Base = 20_000_000;
    public const long Rev = DiskLayout.RevolutionTicks;
    public const long ByteTicks = DiskLayout.ByteTicks;

    readonly List<RawBus.Step> _steps = [];
    long _lastInstant = long.MinValue;
    int _reads;
    bool _started;

    public Bench(DiskMedia? media, bool warm, int side = 0, bool driveB = false)
    {
        Machine = new Machine();
        if (media != null)
        {
            Machine.Disk.Drive(0).Insert(media, 0);
        }
        var rom = new byte[0x40000];
        Put(rom, 0x0000, 0x0007F000);
        Put(rom, 0x0004, 0x00000100);
        rom[0x100] = 0x4E; rom[0x101] = 0x72; rom[0x102] = 0x27; rom[0x103] = 0x00; // STOP #$2700
        Machine.LoadRom(rom);
        // The reset vectors come from ROM; the STOP program itself lives in RAM at $100.
        Machine.Ram.MachineBytes[0x100] = 0x4E;
        Machine.Ram.MachineBytes[0x101] = 0x72;
        Machine.Ram.MachineBytes[0x102] = 0x27;
        Machine.Ram.MachineBytes[0x103] = 0x00;
        Driver = new RawBus(Machine.Engine, _steps);
        Machine.Engine.Add(Driver);

        byte portA = driveB ? (byte)0xFB : (side == 1 ? (byte)0xFC : (byte)0xFD);
        if (warm)
        {
            long t = Base;
            WriteByte(t, 0xFF8800, 0x07, evenByte: true); t += 200;
            WriteByte(t, 0xFF8802, 0xFF, evenByte: true); t += 200;
            WriteByte(t, 0xFF8800, 0x0E, evenByte: true); t += 200;
            WriteByte(t, 0xFF8802, portA, evenByte: true); t += 400;
            long restore = Base + 5_000;
            FdcWrite(restore, 0, 0x08);          // Restore h=0: spins the motor, waits 6 rev
            WarmMotorTick = restore;
            ReadyAt = restore + 6 * Rev + 2_500_000;
        }
        else
        {
            long t = Base;
            WriteByte(t, 0xFF8800, 0x07, evenByte: true); t += 200;
            WriteByte(t, 0xFF8802, 0xFF, evenByte: true); t += 200;
            WriteByte(t, 0xFF8800, 0x0E, evenByte: true); t += 200;
            WriteByte(t, 0xFF8802, portA, evenByte: true); t += 400;
            WarmMotorTick = 0;
            ReadyAt = Base + 2_000;
        }
        Now = ReadyAt;
    }

    public Machine Machine { get; }
    public RawBus Driver { get; }
    public long Now { get; set; }
    public long ReadyAt { get; }
    public long WarmMotorTick { get; }
    public bool Dir { get; set; }

    public static void Put(byte[] image, int at, uint value)
    {
        image[at] = (byte)(value >> 24);
        image[at + 1] = (byte)(value >> 16);
        image[at + 2] = (byte)(value >> 8);
        image[at + 3] = (byte)value;
    }

    void Add(RawBus.Step step)
    {
        if (step.Instant < _lastInstant)
            throw new InvalidOperationException($"step at {step.Instant} is before the previous {_lastInstant}");
        _lastInstant = step.Instant;
        _steps.Add(step);
    }

    public void WriteWord(long at, uint addr, ushort value) => Add(new RawBus.Step(at, true, addr, value, false));
    public int ReadWord(long at, uint addr)
    {
        Add(new RawBus.Step(at, false, addr, 0, false));
        return _reads++;
    }

    public void WriteByte(long at, uint addr, byte value, bool evenByte) =>
        Add(new RawBus.Step(at, true, addr, value, evenByte || (addr & 1) != 0));
    public int ReadByte(long at, uint addr, bool evenByte)
    {
        Add(new RawBus.Step(at, false, addr, 0, evenByte || (addr & 1) != 0));
        return _reads++;
    }

    public void WriteMode(long at, ushort mode) => WriteWord(at, 0xFF8606, mode);

    public void FdcWrite(long at, int reg, byte value)
    {
        WriteMode(at - 400, (ushort)((reg << 1) | (Dir ? 0x0100 : 0)));
        WriteWord(at, 0xFF8604, value);
    }

    public int FdcRead(long at, int reg)
    {
        WriteMode(at - 400, (ushort)((reg << 1) | (Dir ? 0x0100 : 0)));
        return ReadWord(at, 0xFF8604);
    }

    public int StatusRead(long at) => FdcRead(at, 0);

    public void DmaAddress(long at, uint address)
    {
        WriteByte(at, 0xFF860D, (byte)(address & 0xFF), evenByte: false);
        WriteByte(at + 400, 0xFF860B, (byte)((address >> 8) & 0xFF), evenByte: false);
        WriteByte(at + 800, 0xFF8609, (byte)((address >> 16) & 0xFF), evenByte: false);
    }

    public void DmaCount(long at, ushort count)
    {
        WriteMode(at, (ushort)(0x0010 | (Dir ? 0x0100 : 0)));
        WriteWord(at + 400, 0xFF8604, count);
    }

    public long IndexAligned(long after)
    {
        long first = WarmMotorTick + DiskDrive.SpinToSpeedTicks;
        if (after <= first) return first;
        long delta = after - first;
        return first + ((delta + Rev - 1) / Rev) * Rev;
    }

    public void ScheduleSeek(ref long t, int targetTrack)
    {
        long at = t + 2_000;
        FdcWrite(at, 3, (byte)targetTrack);
        FdcWrite(at + 2_000, 1, 0);
        FdcWrite(at + 4_000, 0, 0x1A);       // Seek, h=1, rate field 2
        long pulses = Math.Abs(targetTrack);
        long wait = 64_000L * pulses + 4_000_000L;
        t = at + 4_000 + wait;
    }

    public long ScheduleReadSector(ref long t, int track, int sector, int cmd, uint dest, int count,
        long headOffsetTicks = 0, bool alignToIndex = false)
    {
        DmaAddress(t, dest); t += 1200;
        DmaCount(t, (ushort)count); t += 800;
        long cmdAt = alignToIndex ? IndexAligned(t + 8000) + headOffsetTicks : t + 5000;
        FdcWrite(cmdAt - 3000, 1, (byte)track);
        FdcWrite(cmdAt - 2000, 2, (byte)sector);
        FdcWrite(cmdAt, 0, (byte)cmd);
        t = cmdAt + 500;
        return cmdAt;
    }

    public List<(long T, int Answer)> ScheduleStatusPolls(long start, long end, long step)
    {
        var list = new List<(long, int)>();
        for (long at = start; at <= end; at += step)
        {
            int a = StatusRead(at);
            list.Add((at, a));
        }
        return list;
    }

    public List<(long T, int Answer)> ScheduleGpipPolls(long start, long end, long step)
    {
        var list = new List<(long, int)>();
        for (long at = start; at <= end; at += step)
        {
            int a = ReadByte(at, 0xFFFA01, evenByte: false);
            list.Add((at, a));
        }
        return list;
    }

    public void PokeRam(long address, byte[] bytes)
    {
        bytes.AsSpan().CopyTo(Machine.Ram.MachineBytes.Slice((int)(address & 0xFFFFF)));
    }

    public void PokeRam(long address, int length, byte fill)
    {
        Machine.Ram.MachineBytes.Slice((int)(address & 0xFFFFF), length).Fill(fill);
    }

    public byte[] ReadRam(long address, int length)
    {
        var bytes = new byte[length];
        Machine.Ram.MachineBytes.Slice((int)(address & 0xFFFFF), length).CopyTo(bytes);
        return bytes;
    }

    public int DmaTransferBytes(long start)
    {
        int diff = (int)(Machine.SystemControlUnit.DmaAddress - start);
        return Math.Max(0, diff);
    }

    public ushort Answer(int index) => Driver.Answers[index];

    public ushort LastStatus(List<(long T, int Answer)> polls) =>
        polls.Count == 0 ? (ushort)0 : Answer(polls[^1].Answer);

    public double BusyClearMs(List<(long T, int Answer)> polls, long cmd)
    {
        foreach (var p in polls)
        {
            if ((Answer(p.Answer) & 0x01) == 0)
                return Math.Round((p.T - cmd) / 32_000.0, 2);
        }
        return -1;
    }

    public long BusyClearTicks(List<(long T, int Answer)> polls, long cmd)
    {
        foreach (var p in polls)
        {
            if ((Answer(p.Answer) & 0x01) == 0)
                return p.T - cmd;
        }
        return -1;
    }

    public double FirstGpipLowMs(List<(long T, int Answer)> polls, long cmd)
    {
        foreach (var p in polls)
        {
            if ((Answer(p.Answer) & 0x20) == 0)
                return Math.Round((p.T - cmd) / 32_000.0, 2);
        }
        return -1;
    }

    public void Run(long? until = null)
    {
        long end = until ?? (_lastInstant + 100_000);
        if (!_started)
        {
            _started = true;
            Machine.Start();
            Driver.Launch();
        }
        Machine.Engine.Run(end);
    }
}
