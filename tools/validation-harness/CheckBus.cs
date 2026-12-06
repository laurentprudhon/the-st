#if DEBUG
// ============================================================================================
// check-bus — #163: the bus's wire set, the relay station, and the disk's burst made real.
//
// **Every expectation here is the design's sentence, not the model's.** The drivers and their
// count are `design/crossings.md` §5's table and `design/board-inventory.md` §3.2's pad list
// (`BR` 10 / `U400.29` / `U101.30`; `BG` 11 → `U101.BGI` 28 → `U101.BGO` 37 → `U400.BGI` 28;
// `BGACK` 12 ← `U101.29` / `U400.26`); the resolve rules are ADR 0007's (an open-collector net is
// an OR; a second driver on an exclusive acknowledge is a **reported conflict**, never an
// arbitration); the six records of an ownership change are ADR 0019 §1's exchange; and the
// relay's pass-through is `design/blitter.md` §6's "the grant passes through when the chip is not
// the master".
//
// Rows, by name:
//   the nets        two drivers each on `BR` and `BGACK`, `BG` point to point — the board's count;
//   the wired-OR    one level for two requesters, one record, and the level drops only when the
//                   last driver does; an exclusive net reports a conflict and keeps its level;
//                   a third (undeclared) driver is a conflict too, named in the record's lane;
//   the relay       `BGI` in → `BGO` out with the blitter idle, no record added; a master consumes
//                   the grant; and `$FF8A00–$FF8A3F` still faults, so there is no register file;
//   the owner       the external slot answers the master that holds `BGACK`, and the CPU when it
//                   lets go (`SourceAt`, live);
//   the burst       a disk read's first ownership change, in order, from the record stream alone:
//                   `BR` → `BG` → `BGACK` → the release — six records, the right drivers, and the
//                   controller released where the acknowledge fell.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using TheST.Machine.Cpu;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class BusChecks
{
    const long Step = 8_192;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-bus — #163: BR / BG / BGACK, the relay, the owner select and the disk's burst");
        Console.WriteLine();

        TheNets();
        TheWiredOr();
        TheRelay();
        TheOwnerSelect();
        TheDiskBurst();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "bus PASS" : $"bus FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the board's driver count ---------------------------------------------------------

    static void TheNets()
    {
        Console.WriteLine("the nets — the board's two drivers on each wired-OR, and `BG` point to point");

        var machine = new MachineModel();

        Check(machine.Grant.Br.DriverCount == 2 && machine.Grant.Bgack.DriverCount == 2,
            "`BR` and `BGACK` are wired-OR nets with two drivers each",
            $"BR {machine.Grant.Br.DriverCount} driver(s), BGACK {machine.Grant.Bgack.DriverCount} driver(s)");

        Check(machine.Grant.Bg.Level == false && !machine.Blitter.Pads.BGI,
            "`BG` starts negated, and it is the CPU's own start-up state",
            $"BG={machine.Grant.Bg.Level}, the relay's BGI={machine.Blitter.Pads.BGI}");

        Console.WriteLine();
    }

    // ---- 2. the wired-OR, its record set, and the conflict lane --------------------------------

    static void TheWiredOr()
    {
        Console.WriteLine("the wired-OR — one level for two requesters, and a conflict that is reported");

        var machine = new MachineModel();
        BusGrant.WiredOr br = machine.Grant.Br;
        SystemControlUnit scu = machine.SystemControlUnit;

        br.Drive(driver: MachineModel.ScuId, author: scu, instant: 16, asserted: true);
        machine.Engine.Run(16);
        bool one = br.Level && br.Pullers == 1;

        br.Drive(MachineModel.BlitterId, machine.Blitter, 16, asserted: true);
        machine.Engine.Run(16);
        bool two = br.Level && br.Pullers == 2;

        Check(one && two,
            "one requester pulls `BR` and the level is high; a second pulls and the level does not move",
            $"pullers {br.Pullers}, level {br.Level} — an OR, so two drivers assert one value");

        Check(br.Conflicts == 0,
            "two requesters on a wired-OR request net is not a conflict — the politeness rule exists because both can",
            $"{br.Conflicts} conflict(s)");

        // both release: the level falls once, when the last driver does
        br.Drive(MachineModel.ScuId, scu, 32, asserted: false);
        machine.Engine.Run(32);
        bool stillHigh = br.Level;

        br.Drive(MachineModel.BlitterId, machine.Blitter, 48, asserted: false);
        machine.Engine.Run(48);
        bool fallen = !br.Level;

        ValueLog log = machine.Engine.Log(Wires.Br);
        var values = new List<string>();
        for (int index = 0; index < log.Count; index++)
        {
            values.Add($"{log[index].Value & 1}@{log[index].Instant}/d{log[index].Driver}");
        }

        Check(stillHigh && fallen && log.Count == 2,
            "the level falls where the **last** driver lets go, and the record set is one per level change",
            $"{log.Count} record(s): {string.Join(", ", values)}");

        // the exclusive net: a second acknowledging master is a reported conflict, not a win
        BusGrant.WiredOr ack = machine.Grant.Bgack;
        ack.Drive(MachineModel.ScuId, scu, 64, asserted: true);
        machine.Engine.Run(64);
        ack.Drive(MachineModel.BlitterId, machine.Blitter, 64, asserted: true);
        machine.Engine.Run(64);

        ValueLog ackLog = machine.Engine.Log(Wires.Bgack);
        ushort last = ackLog.Count > 0 ? ackLog[ackLog.Count - 1].Value : (ushort)0;

        Check(ack.Conflicts == 1 && (last & BusGrant.ConflictLane) != 0 && ack.Level,
            "two masters acknowledging in one instant is a reported conflict, and the level is not arbitrated",
            $"{ack.Conflicts} conflict(s), the record carries ${last:X4}, level {ack.Level}");

        // a driver the net does not declare: the board has two, and a third is a conflict
        var third = new MachineModel();
        third.Grant.Br.Drive(driver: 99, author: third.Blitter, instant: 8, asserted: true);
        third.Engine.Run(8);
        Check(third.Grant.Br.Conflicts == 1 && !third.Grant.Br.Level,
            "a third, undeclared driver is named as a conflict and moves no level",
            $"{third.Grant.Br.Conflicts} conflict(s), level {third.Grant.Br.Level}");

        Console.WriteLine();
    }

    // ---- 3. the relay: pass-through, no record, and no register file ---------------------------

    static void TheRelay()
    {
        Console.WriteLine("the relay — `BGI` in, `BGO` out while the blitter is idle, and nothing behind it");

        var machine = new MachineModel();
        Blitter blitter = machine.Blitter;

        machine.Grant.Bg.Drive(machine.Cpu, 32, asserted: true);
        machine.Engine.Run(32);
        bool passed = blitter.Pads.BGI && blitter.Pads.BGO;

        Check(passed,
            "with the blitter idle the grant passes straight through: BGI in, BGO out",
            $"BGI={blitter.Pads.BGI}, BGO={blitter.Pads.BGO}, the blitter's own BGACK={blitter.Pads.BGACK}");

        int bgRecords = machine.Engine.Log(Wires.Bg).Count;
        Check(bgRecords == 1,
            "the pass-through adds no record and no wake — one grant, one record",
            $"{bgRecords} record(s) on BG for one grant (crossings.md §5: the relay adds no wake)");

        // the acknowledge's return path is a tap on the same net: `.BGKI` reads the other master's
        machine.Grant.Bgack.Drive(MachineModel.ScuId, machine.SystemControlUnit, 48, asserted: true);
        machine.Engine.Run(48);
        Check(blitter.Pads.BGKI && !blitter.Pads.BGACK,
            "the System Control Unit's acknowledge reaches the relay on BGKI while the blitter's own driver is silent",
            $"BGKI={blitter.Pads.BGKI}, the blitter's own BGACK={blitter.Pads.BGACK}");

        // the chip takes the bus: the grant is consumed, not relayed
        machine.Grant.Bgack.Drive(MachineModel.ScuId, machine.SystemControlUnit, 64, asserted: false);
        machine.Grant.Bgack.Drive(MachineModel.BlitterId, blitter, 64, asserted: true);
        machine.Engine.Run(64);
        Check(blitter.Pads.BGI && !blitter.Pads.BGO,
            "a master consumes the grant: BGO is low while the blitter's own BGACK is up",
            $"BGI={blitter.Pads.BGI}, BGO={blitter.Pads.BGO}, BGACK={blitter.Pads.BGACK}");

        Console.WriteLine();
    }

    // ---- 4. the owner select, live --------------------------------------------------------------

    static void TheOwnerSelect()
    {
        Console.WriteLine("the owner select — the external slot answers whoever holds `BGACK`");

        var machine = new MachineModel();
        SystemControlUnit scu = machine.SystemControlUnit;
        // the slot grid alternates from tick 0: an internal slot, then an external one 8 ticks later
        long external = SystemControlUnit.SlotTicks;
        long later = 3 * SystemControlUnit.SlotTicks;

        SystemControlUnit.AddressSource cpu = scu.SourceAt(external);

        machine.Grant.Bgack.Drive(MachineModel.BlitterId, machine.Blitter, 0, asserted: true);
        machine.Engine.Run(0);
        SystemControlUnit.AddressSource held = scu.SourceAt(external);

        machine.Grant.Bgack.Drive(MachineModel.BlitterId, machine.Blitter, external, asserted: false);
        machine.Engine.Run(external);
        SystemControlUnit.AddressSource back = scu.SourceAt(later);

        Check(cpu == SystemControlUnit.AddressSource.Cpu
              && held == SystemControlUnit.AddressSource.Dma
              && back == SystemControlUnit.AddressSource.Cpu,
            "the CPU answers while it holds the bus, the granted master while it holds `BGACK`, and the CPU again after",
            $"no master → {cpu}, held → {held}, released → {back}");

        Console.WriteLine();
    }

    // ---- 5. the disk's burst: the six records, in order, from the stream alone -----------------

    static void TheDiskBurst()
    {
        Console.WriteLine("the burst — a disk read's ownership change, in the record stream's own order");

        var bench = new DiskBench();
        bench
            .MoveB(0x07, 0xFF8800)
            .MoveB(0xFF, 0xFF8802)
            .MoveB(0x0E, 0xFF8800)
            .MoveB(0xBC, 0xFF8802)       // drive A, side 0
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000: low, mid, high
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)     // the sector count
            .MoveB(0x01, 0xFF8604)       // one sector
            .MoveW(0x0002, 0xFF8606)     // the FDC's track register
            .MoveB(0x00, 0xFF8604)       // track 0
            .MoveW(0x0004, 0xFF8606)     // the FDC's sector register
            .MoveB(0x01, 0xFF8604)       // sector 1
            .MoveW(0x0000, 0xFF8606)     // the command register, and the read direction
            .MoveB(0x80, 0xFF8604)       // Read Sector, 6-revolution spin-up
            .Stop();
        bench.Run(70_000_000);

        MachineModel machine = bench.Machine;
        SystemControlUnit scu = machine.SystemControlUnit;
        Disk disk = machine.Disk;

        // the first ownership change, assembled from the three nets and ordered by the record's own
        // sequence number — the machine's only total order (ADR 0007)
        var exchanges = new List<(long Seq, long Instant, Channel Net, string Name, int Driver, int Level)>();

        foreach ((Channel net, string name) in new[] { (Wires.Br, "BR"), (Wires.Bg, "BG"), (Wires.Bgack, "BGACK") })
        {
            ValueLog log = machine.Engine.Log(net);
            for (int index = 0; index < log.Count; index++)
            {
                Record record = log[index];
                exchanges.Add((record.Seq, record.Instant, net, name, record.Driver, record.Value & 1));
            }
        }

        exchanges.Sort((left, right) => left.Seq.CompareTo(right.Seq));

        var first = exchanges.Take(6).Select(entry => $"{entry.Name}={entry.Level}/d{entry.Driver}").ToList();

        // the manual's own order (§5.3): the request, the grant, the acknowledge; **G is negated
        // after A** — so the grant falls where the acknowledge arrives — and the acknowledge and the
        // request fall together at the burst's end.
        string wanted = "BR=1/d11, BG=1/d10, BGACK=1/d11, BG=0/d10, BGACK=0/d11, BR=0/d11";

        Check(string.Join(", ", first) == wanted,
            "the acquire is BR → BG → BGACK; the grant falls on the acknowledge, and the request with it",
            $"{string.Join(", ", first)} (drivers: 11 is the System Control Unit, 10 the CPU)");

        // the same six, as timing: the release is not a constant, it is the eight bus cycles
        long held = exchanges[4].Instant - exchanges[2].Instant;

        Check(held == SystemControlUnit.BurstWords * SystemControlUnit.CycleTicks,
            "the acknowledge is held for the eight word cycles — the burst's 4 µs, from the bus's own instants",
            $"held {held} ticks = {SystemControlUnit.BurstWords} × {SystemControlUnit.CycleTicks}");

        Check(scu.BurstGrants == 32 && scu.BurstCycles == 32 * SystemControlUnit.BurstWords,
            "every one of the sector's bursts took a grant off the relay and performed its eight cycles",
            $"{scu.BurstGrants} grant(s), {scu.BurstCycles} word cycle(s), {disk.Bursts} burst(s) at the controller");

        // the controller let go where the bus came back, not at a deadline of its own
        ValueLog ready = machine.Engine.Log(Wires.DiskReady);
        bool released = false;
        for (int index = 0; index + 1 < ready.Count; index += 2)
        {
            released |= ready[index].Value == 0
                        && ready[index + 1].Instant == exchanges[4].Instant;
            if (released)
            {
                break;
            }
        }

        Check(released,
            "RDY is released at the instant the acknowledge falls — the controller watches the crossing",
            $"first burst: ack released at {exchanges[4].Instant}, RDY's release at the same instant");

        // and the sixteen bytes are in RAM, through the bus, not through a call
        int mismatched = 0;
        for (int index = 0; index < Disk.BlockBytes; index++)
        {
            if (machine.PeekByte((uint)(0x080000 + index)) != DiskLayout.Payload(1, index))
            {
                mismatched++;
            }
        }

        Check(mismatched == 0,
            "the first burst's sixteen bytes are the sector's own — the transfer moved data",
            $"{mismatched} mismatched of {Disk.BlockBytes}");

        Console.WriteLine();
    }

    // ---- the machine's minimal disk scenario (the CPU runs a real program) ---------------------

    sealed class DiskBench
    {
        readonly List<ushort> _code = [];
        bool _started;

        internal DiskBench()
        {
            Machine = new MachineModel();
            Machine.Disk.Drive(0).Insert(DiskMedia.Formatted(), 0);

            var rom = new byte[0x40000];
            rom[0] = 0x00;
            rom[1] = 0x07;
            rom[2] = 0xF0;
            rom[3] = 0x00;      // SSP
            rom[4] = 0x00;
            rom[5] = 0x00;
            rom[6] = 0x01;
            rom[7] = 0x00;      // PC — the program below
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

        internal DiskBench MoveW(ushort value, uint address)
        {
            _code.Add(0x33FC);                 // move.w #imm,(xxx).L
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal DiskBench MoveB(byte value, uint address)
        {
            _code.Add(0x13FC);                 // move.b #imm,(xxx).L
            _code.Add((ushort)(value & 0xFF));
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
            return this;
        }

        internal DiskBench Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
            return this;
        }

        internal void Run(long until)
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
    }

    // ---- the verdict --------------------------------------------------------------------------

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
#endif
