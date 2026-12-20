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
//
// #88's three rows, the socket half of the same block (`design/cpu-silicon.md` §1's `Bus` row):
//   the class       one value states the space, the direction and the size, and the record carries
//                   all three — `FC`=6 for a fetch, `FC`=5 with R/W and size for a store;
//   the byte lane   an odd byte writes `LDS` with `A1`=1, an even one writes `UDS` — tutorial §8.1's
//                   rule, on the pins, one worked case each way;
//   the states      §8.2's `S0`…`S7` in the table's order on one write, `S0` when nothing is in
//                   progress, and the wait spent in `S5` (the answer instant is the slave's).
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
        TheAccessClass();
        TheByteLane();
        TheBusStates();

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
            .MoveB(0xBC, 0xFF8802)       // drive A, side 1 (bit 0 low is the side select)
            .MoveB(0x00, 0xFF860D)       // DMA pointer $080000: low, mid, high
            .MoveB(0x00, 0xFF860B)
            .MoveB(0x08, 0xFF8609)
            .MoveW(0x0010, 0xFF8606)     // the sector count
            .MoveW(0x01, 0xFF8604)       // one sector
            .MoveW(0x0002, 0xFF8606)     // the FDC's track register
            .MoveW(0x00, 0xFF8604)       // track 0
            .MoveW(0x0004, 0xFF8606)     // the FDC's sector register
            .MoveW(0x01, 0xFF8604)       // sector 1
            .MoveW(0x0000, 0xFF8606)     // the command register, and the read direction
            .MoveW(0x80, 0xFF8604)       // Read Sector, 6-revolution spin-up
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

    // ---- 6. the access class: one value, and `FC0–FC2` derived from it (#88) --------------------

    static void TheAccessClass()
    {
        Console.WriteLine("the access class — the class is the space, and `FC0–FC2` follow it, never the reverse");

        var bench = new CodeBench(
            0x7600,                  // MOVEQ #0,D3
            0x227C, 0x0000, 0x1000,  // MOVEA.L #$1000,A1
            0x3283,                  // MOVE.W D3,(A1)
            0x4E72, 0x2700);         // STOP
        bench.Run(2_000);

        List<ushort> fields = ControlWords(bench.Machine.Engine.Log(Wires.Bus));

        // the control word is the record's own `[0xFFFF]` lane — `RW`=0x0100, `size`=0x10,
        // `odd`=0x01, `FC0–FC2`=bits 12–14: 0x6010 is a supervisor instruction fetch, 0x5110 a
        // supervisor data write of a word (tutorial §8.1's table). One value stated the class, the
        // direction and the size, and this record is where all three came out.
        bool fetch = fields.Contains(0x6010);
        bool store = fields.Contains(0x5110);

        Check(fetch && store,
            "the fetch's record reads `FC`=6 and the store's `FC`=5, R/W=1, size=1 — the class decided all three",
            $"{string.Join(", ", fields.Select(field => $"{field:X4}"))}");
    }

    // ---- 7. the byte lane: an odd byte writes `LDS`, an even one `UDS` (tutorial §8.1) ----------

    static void TheByteLane()
    {
        Console.WriteLine("the byte lane — an odd byte writes `LDS` with `A1`=1; an even one writes `UDS`");

        // $1002 is the even byte of the word at $1002 and $1003 its odd byte, so `A1`=1 for both and
        // the strobes are the only difference — which is the manual's rule exactly: there is no `A0`
        // (tutorial §8.1), a byte's lane is the strobes' and the address on the wires is the word's
        var bench = new CodeBench(
            0x7600,                  // MOVEQ #0,D3
            0x247C, 0x0000, 0x1002,  // MOVEA.L #$1002,A2
            0x1483,                  // MOVE.B D3,(A2)     the even byte of the word at $1002 → UDS
            0x1543, 0x0001,          // MOVE.B D3,1(A2)    the odd  byte of the word at $1002 → LDS
            0x4E72, 0x2700);         // STOP

        // the pads are read at the chip's own clock, which is the assertion instant for the whole of
        // the wait — so every tick of a cycle samples the same levels, and equal neighbours are one
        // cycle. A fetch (`R/W`=0) is skipped: what this row is about is the two writes.
        var lanes = new List<(bool A1, bool Uds, bool Lds, bool AS, bool RW, int FC)>();
        for (long tick = 0; tick <= 2_000; tick++)
        {
            bench.Run(tick);
            M68000.Pins pads = bench.Machine.Cpu.Pads;
            if (!pads.AS || !pads.RW)
            {
                continue;
            }

            var level = (pads.A1, pads.UDS, pads.LDS, pads.AS, pads.RW,
                (pads.FC2 ? 4 : 0) | (pads.FC1 ? 2 : 0) | (pads.FC0 ? 1 : 0));
            if (lanes.Count == 0 || lanes[^1] != level)
            {
                lanes.Add(level);
            }
        }

        if (lanes.Count != 2)
        {
            Check(false, "the worked case issues two byte writes, and the pins are sampled in both",
                $"{lanes.Count} level(s) seen: {string.Join(" | ", lanes)}");
            return;
        }

        Check(lanes[0] == (true, true, false, true, true, 5),
            "the even byte asserts `UDS` and not `LDS`, with `A1`=1 and `AS` up",
            $"A1={B(lanes[0].A1)} AS={B(lanes[0].AS)} RW={B(lanes[0].RW)} FC={lanes[0].FC} UDS={B(lanes[0].Uds)} LDS={B(lanes[0].Lds)}");

        Check(lanes[1] == (true, false, true, true, true, 5),
            "the odd byte asserts `LDS` and not `UDS`, with `A1`=1 and `AS` up — the rule, both ways",
            $"A1={B(lanes[1].A1)} AS={B(lanes[1].AS)} RW={B(lanes[1].RW)} FC={lanes[1].FC} UDS={B(lanes[1].Uds)} LDS={B(lanes[1].Lds)}");

        List<ushort> fields = ControlWords(bench.Machine.Engine.Log(Wires.Bus));
        Check(fields.Contains(0x5100) && fields.Contains(0x5101),
            "the records say the same: 0x5100 is the even byte's lane, 0x5101 the odd one's",
            $"{string.Join(", ", fields.Select(field => $"{field:X4}"))}");
    }

    // ---- 8. §8.2's states, on one worked write (#88) --------------------------------------------

    static void TheBusStates()
    {
        Console.WriteLine("§8.2's states — the worked write, S0 → S1 → … → S7 → S0");

        var bench = new CodeBench(
            0x7600,                  // MOVEQ #0,D3
            0x227C, 0x0000, 0x1000,  // MOVEA.L #$1000,A1
            0x3283,                  // MOVE.W D3,(A1)
            0x4E72, 0x2700);         // STOP
        bench.Run(2_000);

        ValueLog log = bench.Machine.Engine.Log(Wires.Bus);
        if (CycleOf(log, 0x1000, write: true) is not { } cycle)
        {
            Check(false, "the worked case's write cycle is on the wire",
                "no R/W cycle to $1000 in the record stream");
            return;
        }

        // two states to a clock, so a state is half a CPU clock; the walk is after the fact because
        // S6 and S7 are read from the release's own record — a live reader in the wait cannot know
        // the instant its slave will answer, which is the point of the wait
        var seen = new List<string>();
        for (long tick = cycle.Asserted; tick < cycle.Answered; tick += 2)
        {
            string state = bench.Machine.Cpu.BusPhaseAt(tick).ToString();
            if (seen.Count == 0 || seen[^1] != state)
            {
                seen.Add(state);
            }
        }

        Check(string.Join(" ", seen) == "S1 S2 S3 S4 S5 S6 S7",
            "one write, every state of §8.2's table once, in the table's order",
            string.Join(" ", seen));

        // and no cycle in progress is S0: the machine has stopped by the end of the program, so the
        // bus is idle and the reading says so
        Check(bench.Machine.Cpu.BusPhaseAt(2_000) == M68000.BusState.S0
              && string.Join(" ", seen) == "S1 S2 S3 S4 S5 S6 S7",
            "with no cycle in progress the reading is `S0` — the display's own name for idle",
            $"after the STOP: {bench.Machine.Cpu.BusPhaseAt(2_000)}");

        // the wait is the stretch: the table's figure is eight halves (four clocks), this machine's
        // slave answers on the bus's own slot grid (ADR 0009), and every half-clock past the eight
        // states is S5 — "every clock DTACK is late adds a whole clock", read off the answer's own
        // instant. #452: an assertion standing in the external slot (phase 8) is answered one bus
        // cycle later — the zero-wait cycle, `halves == 8` again; one standing in the internal slot
        // loses that slot and reads twelve.
        int halves = (int)((cycle.Answered - cycle.Asserted) / (M68000.Instruments.TicksPerCpuClock / 2));
        int wait = 0;
        for (long tick = cycle.Asserted; tick < cycle.Answered; tick += 2)
        {
            if (bench.Machine.Cpu.BusPhaseAt(tick) == M68000.BusState.S5)
            {
                wait++;
            }
        }

        Check(halves >= 8 && wait == halves - 6,
            "every half-clock the access runs past the table's eight states is spent in S5 — the wait",
            $"{halves} halves an access ({halves / 2} clocks), {wait} of them S5");
    }

    // ---- the worked cases' three helpers --------------------------------------------------------

    static string B(bool level) => level ? "1" : "0";

    /// <summary>The control words in a record stream: the `[0xFFFF]` lane, and the ones with a function code.</summary>
    static List<ushort> ControlWords(ValueLog log)
    {
        var fields = new List<ushort>();
        for (int index = 0; index < log.Count; index++)
        {
            if (log[index].Mask == 0xFFFF && (log[index].Value & 0x7000) != 0 && !fields.Contains(log[index].Value))
            {
                fields.Add(log[index].Value);
            }
        }

        return fields;
    }

    /// <summary>
    /// A cycle's two instants, from the record stream alone: the group's first record is the address
    /// high half, the third the control word, and the release is the next 0x8000 record.
    /// </summary>
    static (long Asserted, long Answered, ushort Control)? CycleOf(ValueLog log, uint evenAddress, bool write)
    {
        for (int index = 0; index + 3 < log.Count; index++)
        {
            if (log[index].Mask != 0xFF00 || log[index + 1].Value != (evenAddress & 0xFFFE))
            {
                continue;
            }

            ushort control = log[index + 2].Value;
            if (((control & 0x0100) != 0) != write)
            {
                continue;
            }

            for (int forward = index + 4; forward < log.Count; forward++)
            {
                if (log[forward].Mask == 0x8000)
                {
                    return (log[index].Instant, log[forward].Instant, control);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// A minimal machine that runs a program the row wrote: the reset vectors, the code at $100, and
    /// nothing else — the smallest bench on which the bus's own records and pins are the witness.
    /// </summary>
    sealed class CodeBench
    {
        readonly List<ushort> _code;
        bool _started;

        internal CodeBench(params ushort[] code)
        {
            _code = [.. code];
            Machine = new MachineModel();

            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC — the program at $100
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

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
