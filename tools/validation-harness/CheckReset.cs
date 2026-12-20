#if DEBUG
// ============================================================================================
// check-reset — #101: the /RESET line's timeline, its level, and the parts that take it.
//
// **Two halves, and only the first is a reading of the wire.** #92 landed the line, the pin and the
// instruction's two edges with no receiver, and this file's first commit measured the *wire's* own
// account of one `RESET`: the two records `DriveReset` appends, their instants, and the one access
// the instruction issues after the hold. Those rows pass on the parent tree too (the same two files
// copied onto a detached worktree at `1d225ca`, the same instants), which is what makes them a
// reading of the line rather than of the change. #101's subscribers then arrived — the MFP, the PSG
// and the System Control Unit — and the receivers' half asserts the edge rule they obey: the asserting
// edge clears, the release does not, and a woken chip reads the *level*. The Shifter is in the same
// half as the row that does **not** move: the part has no reset pin, so the routing is witnessed as
// well as the rule. Whether a subscriber moves the machine is `boot`'s pair and the folds, never this
// file.
//
// The instruction's script is `M68000.Scripts.cs`'s `case 0x4E70`: two idles, the assert at
// `rset2`, thirty-one passes of `rset3`/`rset4` (`4 + 4 × 31 = 128` clocks), the release in
// `rset5` before its one `TrailingFetchAsync`. The line is low for `124` of those clocks; the
// pin sees `496` master ticks (`Instruments.TicksPerCpuClock` = 4). The 128- and 132-clock
// figures are the family's own (`tests/680x0/LENGTH.md` §4) and are not this file's to settle.
//
// Rows, by name:
//   the timeline    one `RESET`, one `STOP`: exactly two records on the wire, low then high, and
//                   496 ticks between them — the hold, read off the pin's own log — and the wire's
//                   two drivers kept apart (#239): the instruction's edges carry `CpuId`, a host
//                   reset's carry the reset network's `Machine.ResetId`, and neither run mixes them;
//   the read        the release lands at or before the instruction's trailing fetch ($104, a
//                   read with FC=6): the state that releases the line is the state that fetches;
//   the level       the subscriber's rule, executable: the pin answers *the level at the chip's
//                   clock*, true inside the hold and false after the release, so a chip woken on
//                   a record must read `ValueAt(…)` rather than the record's carried value;
//   the receivers   the parts that take the pin as a register file — the MFP and the PSG — clear on
//                   the asserting edge and on nothing else: a register written before the assert is
//                   gone (`VR`, `R0`), one written *inside* the hold survives the release, and two
//                   records cost one clear. The System Control Unit clears `SYNCSEL` at the edge too
//                   (the board routes the pin to U400); the FDC clears its command state and INTRQ and
//                   keeps TR/DR (`FDC_Reset(false)`'s warm content, #213), the disk DMA's mode and
//                   count following on the reference's authority (U300 has no pin); and the Shifter's
//                   `$FF8260` is the row that does **not** clear — the part has no reset pin. A
//                   program with no `RESET` clears nothing at all: the edge rule, counted, and the
//                   routing, witnessed;
//   the keyboard    #214: the IKBD takes the pin too. A command byte on the wire when the edge lands
//                   never arrives (and lands without a `RESET` in the program), the six clock cells
//                   written before the edge survive it (`IKBD_Reset(false)` keeps the RAM), a byte
//                   written *inside* the hold lands after the release, and the edge answers `$F1` on
//                   the wire — the boot state's version byte, with the `$80 $01` counter unmoved.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class ResetChecks
{
    /// <summary>The hold in master ticks: 124 clocks × <c>TicksPerCpuClock</c> (4).</summary>
    const long HoldTicks = 496;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-reset — #101: /RESET's two edges, the 496-tick hold, and the pin reads the level");
        Console.WriteLine();

        var bench = new CodeBench(
            0x4E70,                  // RESET
            0x4E72, 0x2700);         // STOP #$2700

        bench.Run(4_000);

        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        long asserted = log.Count > 0 ? log[0].Instant : -1;
        long released = log.Count > 1 ? log[1].Instant : -1;

        TheTimeline(bench.Machine, log, asserted, released);
        TheRead(bench.Machine, released);
        TheLevel(asserted, released);
        TheReceivers(asserted, released);
        TheKeyboard(asserted);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "reset PASS" : $"reset FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the wire's own account of one instruction -------------------------------------------

    static void TheTimeline(MachineModel machine, ValueLog log, long asserted, long released)
    {
        Console.WriteLine("the timeline — one `RESET`, one record per edge, and the hold between them");

        var values = new List<string>();
        for (int index = 0; index < log.Count; index++)
        {
            values.Add($"{log[index].Value & 1}@{log[index].Instant}");
        }

        Check(log.Count == 2 && (log[0].Value & 1) == 1 && (log[1].Value & 1) == 0,
            "`/RESET` is one record per edge — low, then high — and nothing else drives the wire",
            $"{log.Count} record(s): {string.Join(", ", values)}");

        Check(log.Count == 2 && log[0].Driver == MachineModel.CpuId && log[1].Driver == MachineModel.CpuId,
            "a `RESET` instruction's edges carry `CpuId` — the instruction drives its own lane, not the host's",
            log.Count == 2 ? $"drivers {log[0].Driver}, {log[1].Driver} (the CPU is {MachineModel.CpuId}, the network {MachineModel.ResetId})" : "no edges");

        // (b') the other driver, and the two never mix: a run with no `RESET` in it but a host reset on the
        // wire carries the network's id twice and the CPU's never. The wire has one level and two declared
        // drivers since #239; `check-host-reset` is the host's own rows.
        var host = new CodeBench(0x4E72, 0x2700);                 // STOP #$2700 — no instruction on the wire
        host.Run(2_000);
        host.Machine.Reset();
        host.Run(host.Machine.Engine.MachineTime + 2_000);
        ValueLog hosted = host.Machine.Engine.Log(Wires.Reset);

        Check(hosted.Count == 2 && hosted[0].Driver == MachineModel.ResetId && hosted[1].Driver == MachineModel.ResetId
              && hosted[1].Instant - hosted[0].Instant == HoldTicks,
            "a host reset's edges carry the network's id — the wire's second driver, 496 ticks apart, and the two never mix",
            hosted.Count == 2
                ? $"drivers {hosted[0].Driver}, {hosted[1].Driver} (the network is {MachineModel.ResetId}), hold {hosted[1].Instant - hosted[0].Instant} tick(s)"
                : $"{hosted.Count} record(s)");

        if (log.Count != 2)
        {
            Console.WriteLine();
            return;
        }

        Check(released - asserted == HoldTicks,
            "the hold is 496 master ticks — 124 clocks at 4 ticks a clock",
            $"{released - asserted} tick(s), {(released - asserted) / 4} clock(s)");
    }

    // ---- 2. the release and the instruction's one access ----------------------------------------

    static void TheRead(MachineModel machine, long released)
    {
        Console.WriteLine("the read — the release lands at or before the trailing fetch, never after it");

        ValueLog bus = machine.Engine.Log(Wires.Bus);
        if (Cycle(bus, 0x104, write: false) is not { } cycle)
        {
            Check(false, "the instruction's trailing fetch of $104 is on the bus", "no read cycle to $104");
            return;
        }

        Check(released <= cycle.Asserted,
            "the release precedes (or shares the instant of) the trailing fetch's assertion",
            $"release @{released}, the fetch asserted @{cycle.Asserted}, answered @{cycle.Answered}");
    }

    // ---- 3. the level, which is what a subscriber must read -------------------------------------

    static void TheLevel(long asserted, long released)
    {
        Console.WriteLine("the level — the pin answers the level at its own clock, not the record's value");

        if (asserted < 0 || released < 0)
        {
            Check(false, "the level row needs the two edges", "the timeline row found fewer than two records");
            return;
        }

        var inside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        inside.Run(asserted + (HoldTicks / 2));
        bool low = inside.Machine.Cpu.Pads.RESET;

        var after = new CodeBench(0x4E70, 0x4E72, 0x2700);
        after.Run(released + 8);
        bool high = after.Machine.Cpu.Pads.RESET;

        Check(low && !high,
            "`Pins.RESET` is true inside the hold and false after the release — a subscriber reads `ValueAt(…)`",
            $"@{asserted + (HoldTicks / 2)}: {low}; @{released + 8}: {high}");
    }

    // ---- 4. the receivers: the asserting edge, and only it --------------------------------------

    static void TheReceivers(long asserted, long released)
    {
        Console.WriteLine("the receivers — the asserting edge clears the part, the release clears nothing");

        if (asserted < 0 || released < 0)
        {
            Check(false, "the receiver rows need the two edges", "the timeline row found fewer than two records");
            return;
        }

        // (a) the MFP: a register written before the edge is gone, and the two records cost one clear
        var before = new CodeBench(0x4E70, 0x4E72, 0x2700);
        before.Run(0);
        before.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: 8);   // VR
        before.Run(2_000);
        ushort vr = before.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000);

        Check(before.Machine.Timers.Resets == 1 && vr == 0,
            "the MFP's `/RESET` clears its register file on the asserting edge — VR $2E at tick 8 reads $00 after",
            $"Resets {before.Machine.Timers.Resets}, VR ${vr:X2}");

        // (b) the MFP: a register written *inside* the hold survives the release
        var inside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        inside.Run(asserted + 100);
        inside.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: asserted + 100);
        inside.Run(2_000);
        ushort kept = inside.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000);

        Check(inside.Machine.Timers.Resets == 1 && kept == 0x2E,
            "a write inside the hold survives the release — the release is not an edge",
            $"written at {asserted + 100}, read ${kept:X2} at 2000, Resets {inside.Machine.Timers.Resets}");

        // (c) the PSG: the same two rows, on its own register file
        var psg = new CodeBench(0x4E70, 0x4E72, 0x2700);
        psg.Run(0);
        psg.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: 8);       // select R0
        psg.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: 8);       // R0 = $0F (the data port, A1 high)
        psg.Run(2_000);

        Check(psg.Machine.Sound.Resets == 1 && psg.Machine.Sound.Psg(0) == 0x00,
            "the PSG's `/RESET` clears R0–R15 and the select — R0 $0F at tick 8 reads $00 after",
            $"Resets {psg.Machine.Sound.Resets}, R0 ${psg.Machine.Sound.Psg(0):X2}");

        var psgInside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        psgInside.Run(asserted + 100);
        psgInside.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: asserted + 100);
        psgInside.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: asserted + 100);
        psgInside.Run(2_000);

        Check(psgInside.Machine.Sound.Resets == 1 && psgInside.Machine.Sound.Psg(0) == 0x0F,
            "a PSG write inside the hold survives the release — the DMA block and the LMC are never behind the pin",
            $"written at {asserted + 100}, R0 ${psgInside.Machine.Sound.Psg(0):X2} at 2000, Resets {psgInside.Machine.Sound.Resets}");

        // (e) the FDC (U301): the board's net reaches its `MR` (pin 13), and `FDC_Reset(false)` is the
        //     content — CR 0, the command state null, SR 1, the interrupt cleared, the index pulses lost
        //     through the motor, and **TR and DR kept**, which is what makes the reset warm (#213). A
        //     Read Sector on an empty drive holds BUSY for ever (no index, no completion): the edge is
        //     the only thing that clears it, so the row cannot pass by the command ending on its own.
        var fdc = new CodeBench(0x4E70, 0x4E72, 0x2700);
        fdc.Run(0);
        fdc.Machine.Disk.Fdc.Register(Floppy.CommandRegister, 0x80, isWrite: true, instant: 8);
        fdc.Run(asserted - 8);
        bool busyBefore = fdc.Machine.Disk.Fdc.Running;
        fdc.Run(2_000);

        Check(busyBefore && !fdc.Machine.Disk.Fdc.Running && fdc.Machine.Disk.Fdc.Resets == 1,
            "the FDC's `/RESET` clears the command state — a Read Sector BUSY before the edge is idle after it",
            $"BUSY before {busyBefore}, after {fdc.Machine.Disk.Fdc.Running}, Resets {fdc.Machine.Disk.Fdc.Resets}");

        // (f) and the reset is the **warm** one: `FDC_Reset(true)` would clear TR and DR, `false` keeps
        //     them — the row a model that clears everything anyway cannot pass. SR is the one register the
        //     reference does set (to 1, verified on a real STF).
        var warm = new CodeBench(0x4E70, 0x4E72, 0x2700);
        warm.Run(0);
        warm.Machine.Disk.Fdc.Register(Floppy.TrackRegisterIndex, 42, isWrite: true, instant: 8);
        warm.Machine.Disk.Fdc.Register(Floppy.DataRegister, 0x05, isWrite: true, instant: 8);
        warm.Run(2_000);
        ushort dataRegister = warm.Machine.Disk.Fdc.Register(Floppy.DataRegister, 0, isWrite: false, instant: 2_000);

        Check(warm.Machine.Disk.Fdc.TrackRegister == 42 && dataRegister == 0x05
              && warm.Machine.Disk.Fdc.SectorRegister == 1,
            "TR and DR written before the edge survive it — `FDC_Reset(false)` is the warm reset — and SR is 1",
            $"TR {warm.Machine.Disk.Fdc.TrackRegister}, DR ${dataRegister:X2}, SR {warm.Machine.Disk.Fdc.SectorRegister}");

        // (g) a command written *inside* the 496-tick hold is not cleared by the release: it is the
        //     asserting record that clears, and it has already gone by.
        var heldFdc = new CodeBench(0x4E70, 0x4E72, 0x2700);
        heldFdc.Run(asserted + 100);
        heldFdc.Machine.Disk.Fdc.Register(Floppy.CommandRegister, 0x80, isWrite: true, instant: asserted + 100);
        heldFdc.Run(2_000);

        Check(heldFdc.Machine.Disk.Fdc.Resets == 1 && heldFdc.Machine.Disk.Fdc.Running,
            "a command written inside the hold survives the release — the hold is a level, not an edge",
            $"written at {asserted + 100}, Resets {heldFdc.Machine.Disk.Fdc.Resets}, BUSY {heldFdc.Machine.Disk.Fdc.Running}");

        // (h) a command **suspended** in its own spin-up is cancelled at the edge, not at the end it was
        //     waiting for. This is the row that puts the subscription on the command's own wait: with
        //     media in the drive a Restore's six revolutions are a SettleAt, and the pin has to reach it.
        //     The motor is STR's bit 7 (`FDC.STR = 0`), and dropping it is how the index pulses are lost.
        var spindle = new CodeBench(0x4E70, 0x4E72, 0x2700);
        spindle.Machine.Disk.Drive(0).Insert(DiskMedia.Formatted(), 0);
        spindle.Run(0);
        spindle.Machine.Sound.Register(0x00, 0x07, isWrite: true, instant: 8);   // select R7
        spindle.Machine.Sound.Register(0x02, 0xFF, isWrite: true, instant: 8);   // port A = output
        spindle.Machine.Sound.Register(0x00, 0x0E, isWrite: true, instant: 8);   // select R14
        spindle.Machine.Sound.Register(0x02, 0xBC, isWrite: true, instant: 8);   // drive A, side 0
        spindle.Machine.Disk.Register(0x00, 0x00, isWrite: true, instant: 8);    // Restore, h = 0 — six revolutions
        spindle.Run(asserted - 8);
        bool spinning = spindle.Machine.Disk.Fdc.Running
            && (spindle.Machine.Disk.Fdc.Status(asserted - 8) & FdcStatus.MotorOn) != 0;
        spindle.Run(2_000);
        bool idleAfter = !spindle.Machine.Disk.Fdc.Running;

        // Past the six revolutions the spin-up would have ended at (38 400 008): a command that was only
        // *paused* by the clear would resume there and complete — raising INTRQ and stepping the head.
        // The coroutine has to have been stopped, not just covered up.
        spindle.Run(40_000_000);

        Check(spinning && idleAfter && !spindle.Machine.Disk.Fdc.Running
              && (spindle.Machine.Disk.Fdc.Status(2_000) & FdcStatus.MotorOn) == 0
              && spindle.Machine.Disk.Fdc.Interrupts == 0,
            "a command suspended in its spin-up is cancelled at the edge — BUSY falls with the motor, and nothing resumes it",
            $"at {asserted - 8}: BUSY and motor on = {spinning}; at 2000: BUSY {!idleAfter}, motor bit {((spindle.Machine.Disk.Fdc.Status(2_000) & FdcStatus.MotorOn) != 0)}; at 40M: BUSY {spindle.Machine.Disk.Fdc.Running}, interrupts {spindle.Machine.Disk.Fdc.Interrupts}");

        // (i) the interrupt: it is cleared **at the edge**, not as a status read's side effect (#213's
        //     trap), so FDINT's release record is dated at the asserting instant and no read appears.
        var irq = new CodeBench(0x4E70, 0x4E72, 0x2700);
        irq.Run(0);
        irq.Machine.Disk.Fdc.Register(Floppy.CommandRegister, 0xD8, isWrite: true, instant: 8);   // Force Interrupt, now
        irq.Run(asserted - 8);
        bool irqBefore = irq.Machine.Disk.Fdc.InterruptRequest;
        long edges = irq.Machine.Disk.Fdc.Interrupts;
        irq.Run(2_000);
        ValueLog fdint = irq.Machine.Engine.Log(Wires.FloppyDone);

        Check(irqBefore && !irq.Machine.Disk.Fdc.InterruptRequest && edges == 1
              && fdint.Count == 2 && fdint[1].Instant == asserted && fdint[1].Value == 1,
            "the FDC's `/RESET` clears INTRQ at the edge — `FDINT` answers high there, with no status read between",
            $"INTRQ before {irqBefore}, after {irq.Machine.Disk.Fdc.InterruptRequest}; FDINT {fdint.Count} record(s), last @{(fdint.Count > 1 ? fdint[1].Instant : -1)}");

        // (j) the DMA's share. U300 has **no reset pin**: this clear is the reference's, whose FDC module
        //     owns the transfer and writes status 1 and mode 0 from `FDC_Reset`. §5.1's U300 row says so.
        var dma = new CodeBench(0x4E70, 0x4E72, 0x2700);
        dma.Run(0);
        dma.Machine.Disk.Register(0x02, 0x0090, isWrite: true, instant: 8);       // mode: count select, FDC DRQ
        dma.Machine.Disk.Register(0x00, 0x000A, isWrite: true, instant: 120);     // $FF8604 = a count of 10
        dma.Run(2_000);
        ushort dmaStatus = dma.Machine.Disk.Register(0x02, 0, isWrite: false, instant: 2_000);

        Check(dma.Machine.Disk.Mode == 0 && dma.Machine.Disk.SectorCount == 0
              && (dmaStatus & Disk.StatusNoError) != 0 && (dmaStatus & Disk.StatusCountNotZero) == 0,
            "the disk DMA's mode and count clear with it — mode 0, status 1 — on the reference's authority, not a pin's",
            $"Mode ${dma.Machine.Disk.Mode:X4}, count {dma.Machine.Disk.SectorCount}, status ${dmaStatus:X4}");

        var heldDma = new CodeBench(0x4E70, 0x4E72, 0x2700);
        heldDma.Run(asserted + 100);
        heldDma.Machine.Disk.Register(0x02, 0x0090, isWrite: true, instant: asserted + 100);
        heldDma.Run(2_000);

        Check(heldDma.Machine.Disk.Mode == 0x0090,
            "a DMA mode write inside the hold survives the release — that clear is the edge's too",
            $"written at {asserted + 100}, Mode ${heldDma.Machine.Disk.Mode:X4} at 2000");

        // (k) the System Control Unit: `SYNCSEL` goes back to 0 at the edge — the one video register the
        //     board's pin reaches here (`design/board-inventory.md` §4.7's net to U400, `LRESB` in the
        //     reconstruction), and the register the reference writes from its own reset path. The guest
        //     writes it itself, through the bus, before the instruction: `move.b #$02,$FF820A` then
        //     `RESET`, so the store is the CPU's and the clear is the pin's
        var sync = new CodeBench(0x13FC, 0x0002, 0x00FF, 0x820A, 0x4E70, 0x4E72, 0x2700);
        sync.Run(2_048);
        byte syncAfter = sync.Machine.SystemControlUnit.ReadRegister(0xFF820A);

        Check(syncAfter == 0xFC,
            "the System Control Unit's `/RESET` clears `SYNCSEL` — `$FF820A` written $02 by the guest reads $FC after (stored $00, bits 2–7 forced high; #388)",
            $"${syncAfter:X2} at 2048");

        var syncInside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        syncInside.Run(asserted + 100);
        syncInside.Machine.SystemControlUnit.WriteRegister(0xFF820A, 0x02, asserted + 100);
        syncInside.Run(2_048);
        byte syncKept = syncInside.Machine.SystemControlUnit.ReadRegister(0xFF820A);

        Check(syncKept == 0xFE,
            "a `SYNCSEL` write inside the hold survives the release — the latch is transparent while the line is low (stored $02 reads $FE; #388)",
            $"written at {asserted + 100}, read ${syncKept:X2} at 2048");

        // (l) the Shifter's plane latch is **not** cleared: the part has no reset pin at all, so the
        //     Shifter keeps what the guest wrote across the edge — while the GSTMCU's timing latch
        //     (same register address, the other chip) is cleared like its other latches (#408: design
        //     beam-raster §4.4/§6.4: /RESET clears timing and sync latches, the plane latch survives)
        var shifter = new CodeBench(0x4E70, 0x4E72, 0x2700);
        shifter.Run(0);
        shifter.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, isWrite: true);   // $FF8260 = high res
        shifter.Machine.SystemControlUnit.TimingLatchWrite(0x02);                          // the store reaches both chips
        bool monoBefore = shifter.Machine.Video.Mode == VideoMode.Mono
                          && shifter.Machine.Video.Raster == VideoRaster.Mono;
        shifter.Run(2_000);

        Check(monoBefore && shifter.Machine.Video.Mode == VideoMode.Mono
              && shifter.Machine.Video.Raster == VideoRaster.Colour,
            "the Shifter keeps its plane latch across the edge — no reset pin — while the GSTMCU's timing latch is cleared",
            $"before: mode {VideoMode.Mono} timing mono; after: mode {shifter.Machine.Video.Mode}, " +
            $"timing {(shifter.Machine.Video.Raster == VideoRaster.Mono ? "mono" : "colour")}");

        // (m) the control: a program with no `RESET` leaves every one of them alone
        var none = new CodeBench(0x4E72, 0x2700);
        none.Run(8);
        none.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: 8);
        none.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: 8);
        none.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: 8);
        none.Machine.SystemControlUnit.WriteRegister(0xFF820A, 0x02, 8);
        none.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, isWrite: true);
        none.Machine.Disk.Fdc.Register(Floppy.TrackRegisterIndex, 42, isWrite: true, instant: 8);
        none.Machine.Disk.Register(0x02, 0x0090, isWrite: true, instant: 8);
        none.Run(2_000);

        Check(none.Machine.Timers.Resets == 0 && none.Machine.Sound.Resets == 0
              && none.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000) == 0x2E
              && none.Machine.Sound.Psg(0) == 0x0F
              && none.Machine.SystemControlUnit.ReadRegister(0xFF820A) == 0xFE
              && none.Machine.Video.Mode == VideoMode.Mono
              && none.Machine.Disk.Fdc.Resets == 0 && none.Machine.Disk.Fdc.TrackRegister == 42
              && none.Machine.Disk.Mode == 0x0090,
            "with no `RESET` in the program nothing is cleared — a receiver that always fires would pass (a)–(l)",
            $"Resets {none.Machine.Timers.Resets}/{none.Machine.Sound.Resets}/{none.Machine.Disk.Fdc.Resets}, VR ${none.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000):X2}, SYNCSEL ${none.Machine.SystemControlUnit.ReadRegister(0xFF820A):X2}, plane {none.Machine.Video.Mode}, TR {none.Machine.Disk.Fdc.TrackRegister}, mode ${none.Machine.Disk.Mode:X4}");
    }

    // ---- 5. the keyboard: the IKBD's boot state, the clock kept, and the wire at the edge --------

    static void TheKeyboard(long asserted)
    {
        Console.WriteLine("the keyboard — the IKBD's `/RESET` re-enters the boot state, keeps its clock, and clears the wire");

        _ = asserted;

        // The pins' own wait: `MOVE.L #count,D0` / `SUBQ.L #1,D0` / `BNE.S` and then the instruction.
        // The loop is what makes a write *before* the edge possible at all — the ACIA hands a byte
        // over one character (40 960 ticks) after the write, so the edge has to fall inside that
        // character for the row to mean anything. `$203C 0000 ×xxx` at $100, `$5380` at $106, `$66FC`
        // at $108, then `RESET` at $10A and `STOP` at $10C.
        static ushort[] Delayed(int count, bool reset) => reset
            ? [0x203C, 0x0000, (ushort)count, 0x5380, 0x66FC, 0x4E70, 0x4E72, 0x2700]
            : [0x203C, 0x0000, (ushort)count, 0x5380, 0x66FC, 0x4E72, 0x2700, 0x0000];

        // The edge the delayed program writes, measured once on a bench of its own: the other rows
        // write inside its hold, and a hold is 496 ticks — too narrow to find by running up to it.
        long edge = Edge(new CodeBench(Delayed(200, reset: true)));

        // (a) a command byte on the wire when the edge lands never arrives — and the same byte, on
        //     the same wire, with no `RESET` in the program, does. `$0F` (the Y origin at the
        //     bottom) is written before the machine starts and the ACIA hands it over one character
        //     later, so the edge at ~11 000 ticks falls inside the character: the transcription's
        //     clear is the receive side's (§4's ruling — there is no SCI to clear).
        var flight = new CodeBench(Delayed(200, reset: true));
        flight.Prepare();
        flight.Machine.Controllers.Register(0x00, 0x96, isWrite: true, instant: 0);   // ÷64, programmed
        flight.Machine.Controllers.Register(0x02, 0x0F, isWrite: true, instant: 0);   // $0F, in flight
        flight.Run(40_960 + 2_000);
        ControllersView lost = flight.Machine.Controllers.Sample(flight.Machine.Engine.MachineTime);

        var landed = new CodeBench(Delayed(200, reset: false));                       // no `RESET`
        landed.Prepare();
        landed.Machine.Controllers.Register(0x00, 0x96, isWrite: true, instant: 0);
        landed.Machine.Controllers.Register(0x02, 0x0F, isWrite: true, instant: 0);
        landed.Run(40_960 + 2_000);
        ControllersView arrived = landed.Machine.Controllers.Sample(landed.Machine.Engine.MachineTime);

        Check(flight.Machine.Controllers.PinResets == 1 && edge > 0 && edge < Controllers.CharacterTicks
              && lost.Strip.ReceivedBytes == 0 && lost.Pointer.YOrigin == 1
              && arrived.Strip.ReceivedBytes == 1 && arrived.Pointer.YOrigin == -1,
            "a command byte in flight at the edge is lost — the SCI's clear is the receive side's — and lands without a `RESET`",
            $"with `RESET`: {lost.Strip.ReceivedBytes} received, Y origin {lost.Pointer.YOrigin}, pin resets {flight.Machine.Controllers.PinResets}, " +
            $"the edge at {edge} inside the {Controllers.CharacterTicks}-tick character; " +
            $"without: {arrived.Strip.ReceivedBytes} received, Y origin {arrived.Pointer.YOrigin}");

        // (b) the clock is kept: `$1B` and its six BCD bytes are written *before* the edge (the loop
        //     below runs for more than the seven characters the command needs), and the six cells
        //     read back unchanged after it. This is `IKBD_Reset(false)`'s `false`: the cold variant
        //     would clear them (`ikbd.c:540-547`), and it is not this instruction. #452: each `subq`/
        //     `bne` pair is 20 clocks on the four-clock bus (80 ticks), so 3 000 iterations put the
        //     edge at 240 152 — inside the seven-character stream's 286 728-tick landing; 4 500 puts
        //     it at ~360 152, past the last byte and inside the 500 000-tick run.
        byte[] clock = [0x1B, 0x26, 0x12, 0x11, 0x20, 0x30, 0x45];
        var ticking = new CodeBench(Delayed(4_500, reset: true));
        ticking.Prepare();
        ticking.Machine.Controllers.Register(0x00, 0x96, isWrite: true, instant: 0);
        for (int index = 0; index < clock.Length; index++)
        {
            long at = 8 + (index * Controllers.CharacterTicks);
            ticking.Run(at);
            ticking.Machine.Controllers.Register(0x02, clock[index], isWrite: true, instant: at);
        }

        ticking.Run(500_000);

        ValueLog edges = ticking.Machine.Engine.Log(Wires.Reset);
        long clockEdge = edges.Count > 0 ? edges[0].Instant : -1;
        long lastLanding = 8 + (clock.Length * Controllers.CharacterTicks);
        var cells = new List<string>();
        bool kept = true;
        for (int index = 0; index < 6; index++)
        {
            byte cell = ticking.Machine.Controllers.ClockCell(index);
            kept &= cell == clock[index + 1];
            cells.Add($"${cell:X2}");
        }

        Check(kept && clockEdge > lastLanding && ticking.Machine.Controllers.PinResets == 1,
            "the six clock cells written before the edge survive it — `IKBD_Reset(false)` keeps the RAM",
            $"cells {string.Join(" ", cells)} (written 26 12 11 20 30 45), the edge at {clockEdge} of {edges.Count} record(s), " +
            $"the last byte landing at {lastLanding}, machine time {ticking.Machine.Engine.MachineTime}, " +
            $"columns {ticking.Machine.Controllers.ColumnsScanned}, pin resets {ticking.Machine.Controllers.PinResets}");

        // (c) a byte written *inside* the hold survives: the pin does not reach the ACIA, so the
        //     release is not an edge, and the write at the edge + 100 ticks (124 clocks is 496) lands
        //     a character later. Without #214's clear this row would pass on any tree; with it, it is
        //     what says the clear is the edge's and not the hold's.
        var inside = new CodeBench(Delayed(200, reset: true));
        inside.Prepare();
        inside.Machine.Controllers.Register(0x00, 0x96, isWrite: true, instant: 0);
        inside.Run(edge + 100);
        inside.Machine.Controllers.Register(0x02, 0x0F, isWrite: true, instant: edge + 100);
        inside.Run(edge + 100 + Controllers.CharacterTicks + 4_000);
        ControllersView keptWrite = inside.Machine.Controllers.Sample(inside.Machine.Engine.MachineTime);

        Check(keptWrite.Strip.ReceivedBytes == 1 && keptWrite.Pointer.YOrigin == -1,
            "a byte written inside the hold survives the release — the clear is the asserting edge's",
            $"{keptWrite.Strip.ReceivedBytes} received, Y origin {keptWrite.Pointer.YOrigin} at {inside.Machine.Engine.MachineTime} " +
            $"(written at {edge + 100}, inside the {HoldTicks}-tick hold)");

        // (d) the greeting: the boot state arms its timer and the wire carries `$F1` at its expiry —
        //     502 000 cycles (#238), read off the ACIA's own registers. The `$80 $01` counter does not
        //     move — the two doors into the boot state are counted apart — and the window closes at
        //     the timer's instant, which is the same one the greeting leaves on.
        //     The byte is `$F1`, the answer on every release after the first: `$F0` is the cold one
        //     and this tree does not record it.
        var greet = new CodeBench(Delayed(200, reset: true));
        greet.Prepare();
        greet.Machine.Controllers.Register(0x00, 0x96, isWrite: true, instant: 0);
        long loaded = edge + 2_008_000 + Controllers.CharacterTicks;   // 502 000 cycles at four ticks a clock, then one line time
        greet.Run(loaded);
        int status = greet.Machine.Controllers.Register(0x00, 0, isWrite: false, instant: loaded);
        byte answer = (byte)greet.Machine.Controllers.Register(0x02, 0, isWrite: false, instant: loaded);

        Check((status & 0x01) != 0 && answer == Controllers.VersionByte
              && !greet.Machine.Controllers.ResetWindowOpen && greet.Machine.Controllers.Resets == 0
              && greet.Machine.Controllers.ResetWindowClosesAt == edge + 2_008_000,
            "the edge answers `$F1` on the wire at the boot timer's expiry — and the pin is not the `$80`",
            $"status ${status:X2} (RDRF {(status & 0x01) != 0}), data ${answer:X2}, window open " +
            $"{greet.Machine.Controllers.ResetWindowOpen}, closed at {greet.Machine.Controllers.ResetWindowClosesAt} " +
            $"(edge {edge} + 502 000 cycles = {edge + 2_008_000}), " +
            $"`$80` resets {greet.Machine.Controllers.Resets}, pin resets {greet.Machine.Controllers.PinResets}, " +
            $"programmed {greet.Machine.Controllers.Keyboard.Programmed} ÷{greet.Machine.Controllers.Keyboard.Divisor}, " +
            $"unprogrammed drops {greet.Machine.Controllers.Keyboard.UnprogrammedDrops}, collisions {greet.Machine.Controllers.Keyboard.Collisions}, " +
            $"sent {greet.Machine.Controllers.BytesSent}, ring {greet.Machine.Controllers.RingUsed}");
    }

    /// <summary>The asserting edge a bench's own `RESET` wrote, or -1 — the bench is run to <paramref name="until"/> first.</summary>
    static long Edge(CodeBench bench, long until = 40_000)
    {
        bench.Run(until);
        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        return log.Count > 0 ? log[0].Instant : -1;
    }

    // ---- the cycle helper (the record stream's own shape, as check-bus reads it) -----------------

    /// <summary>
    /// A cycle's two instants, from the record stream alone: the address high half, the low half,
    /// the control word, and the release — the next <c>0x8000</c> record.
    /// </summary>
    static (long Asserted, long Answered, ushort Control)? Cycle(ValueLog log, uint evenAddress, bool write)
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

    // ---- the bench ------------------------------------------------------------------------------

    /// <summary>
    /// A minimal machine that runs a program this file wrote: the reset vectors, the code at $100,
    /// and nothing else — `check-bus`'s `CodeBench`, kept here because the reset row owns no other
    /// subject. The code is written before the machine starts, because its PC is already $100.
    /// </summary>
    sealed class CodeBench
    {
        readonly ushort[] _code;
        bool _started;

        internal CodeBench(params ushort[] code)
        {
            _code = code;
            Machine = new MachineModel();

            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC — the program at $100
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

        /// <summary>The program, in RAM at <c>$100</c>, before the machine is started.</summary>
        internal void Prepare()
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Length; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }
        }

        internal void Run(long until)
        {
            Prepare();

            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }

    // ---- the verdict ----------------------------------------------------------------------------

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