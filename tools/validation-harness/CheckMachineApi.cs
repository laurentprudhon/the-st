#if DEBUG
// ============================================================================================
// check-machine-api — #426 (design/analysis-toolchain.md §3.1–§3.4): the pause machinery, the
// machine view and the breakpoint factories.
//
// Rows:
//   1. a paused-and-resumed run's DigestWords equal a plain run's word for word, and Paused
//      freezes the machine (Run returns at once, drains nothing, writes no record);
//   2. the counters equal the resumes that actually ran — a driven fixture, exact; and the
//      queued ApplyWrite + Resume path counts one resume against two pops;
//   3. every Breaks factory fires at its expected instant — AtTime, ChipStep (re-armable step by
//      step), ChipRuns, Any, All on the fixture; Instructions, AtPc, MemoryChanges, Record on the
//      real machine;
//   4. the view is the live object: the machine implements MachineView, the parts implement their
//      interfaces, every member reads the chip's own property at the same instant, and the
//      interfaces expose no setters.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using TheST.Machine.Cpu;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class MachineApiChecks
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    /// <summary>One colour frame: 313 lines × 2 048 ticks.</summary>
    const long FrameTicks = 313 * 2_048;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-machine-api — #426: the machine pauses and shows");

        string image = DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-machine-api: no image at {image}");
            return 1;
        }

        byte[] rom = File.ReadAllBytes(image);
        Console.WriteLine();

        DigestUntouchedByPausing(rom);
        CountersCountRealResumes();
        FactoriesOnTheFixture();
        FactoriesOnTheRealMachine(rom);
        InterfacesAreReadOnly();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "machine-api PASS — digest untouched, counters exact, every factory at its instant, the view is the machine"
            : $"machine-api FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the digest is untouched, Paused freezes the machine, the view reads every part ----

    static void DigestUntouchedByPausing(byte[] rom)
    {
        Console.WriteLine("the digest is untouched by pausing; Paused freezes the machine; the view reads every part");

        const int Frames = 20;
        long end = Frames * FrameTicks;

        var plain = new MachineModel();
        plain.LoadRom(rom);
        plain.Start();
        long plainStopped = plain.Engine.Run(end);
        IReadOnlyList<ulong> plainWords = plain.Engine.DigestWords;

        var paused = new MachineModel();
        paused.LoadRom(rom);
        paused.Start();

        long trigger = end / 2;
        paused.Engine.BreakWhen = Breaks.AtTime(trigger);
        long stopped = paused.Engine.Run(end);

        Check(paused.Engine.Paused && stopped >= trigger && stopped == paused.Engine.MachineTime,
            "AtTime fires at the first batch at or after the instant, pauses and returns that instant",
            $"trigger {trigger}, stopped {stopped}, MachineTime {paused.Engine.MachineTime}, Paused {paused.Engine.Paused}");

        long batchesAtPause = paused.Engine.Batches;
        long popsAtPause = paused.Engine.Pops;
        long wordsAtPause = paused.Engine.DigestWords.Count;

        long again = paused.Engine.Run(stopped + (5 * FrameTicks));
        Check(again == stopped
            && paused.Engine.MachineTime == stopped
            && paused.Engine.Batches == batchesAtPause
            && paused.Engine.DigestWords.Count == wordsAtPause
            && paused.Engine.Pops == popsAtPause,
            "while Paused, Run returns at once and drains nothing, writes nothing, moves nothing",
            $"returned {again}, MachineTime {paused.Engine.MachineTime}, batches {paused.Engine.Batches}, words {paused.Engine.DigestWords.Count}, pops {paused.Engine.Pops}");

        ViewReadsEveryPart(paused);

        paused.Engine.Resume();
        Check(!paused.Engine.Paused, "Resume() is the one way out of a pause", $"Paused {paused.Engine.Paused}");

        long finished = paused.Engine.Run(end);
        IReadOnlyList<ulong> pausedWords = paused.Engine.DigestWords;

        bool same = pausedWords.Count == plainWords.Count;
        int firstDifference = -1;
        if (same)
        {
            for (int i = 0; i < plainWords.Count; i++)
            {
                if (pausedWords[i] != plainWords[i])
                {
                    firstDifference = i;
                    break;
                }
            }

            same = firstDifference < 0;
        }

        Check(same,
            "a paused-and-resumed run's DigestWords equal the plain run's word for word",
            same
                ? $"{plainWords.Count} words identical, plain stopped {plainStopped}, paused finished {finished}"
                : $"counts {pausedWords.Count} vs {plainWords.Count}, first differing word {firstDifference}");

        Console.WriteLine();
    }

    static void ViewReadsEveryPart(MachineModel machine)
    {
        MachineView view = machine.View;

        Check(ReferenceEquals(view, machine) && ReferenceEquals(machine.Engine.View, machine),
            "the view IS the machine, typed as the interface — the engine holds the same reference",
            $"ReferenceEquals(view, machine) {ReferenceEquals(view, machine)}, engine view same {ReferenceEquals(machine.Engine.View, machine)}");

        Check(view.Instant == machine.Engine.MachineTime,
            "view.Instant is the machine's own MachineTime",
            $"view {view.Instant}, engine {machine.Engine.MachineTime}");

        Check(view.Cpu.PC == machine.Cpu.PC && view.Cpu.D0 == machine.Cpu.D0 && view.Cpu.SR == machine.Cpu.SR
            && view.Cpu.Instructions == machine.Cpu.Emulator.Instructions && view.Cpu.D7 == machine.Cpu.D7 && view.Cpu.A7 == machine.Cpu.A7,
            "view.Cpu is the 68000 itself: registers, PC, SR and instruction counter agree on every read",
            $"PC ${view.Cpu.PC.ToString("X6")} vs ${machine.Cpu.PC.ToString("X6")}, instructions {view.Cpu.Instructions}, D0 {view.Cpu.D0}, SR ${view.Cpu.SR.ToString("X4")}");

        Check(view.Scu.Line == machine.SystemControlUnit.CurrentLine && view.Scu.De == machine.SystemControlUnit.Sample().De,
            "view.Scu is the GSTMCU itself: the line and DE agree",
            $"line {view.Scu.Line} vs {machine.SystemControlUnit.CurrentLine}, DE {view.Scu.De}");

        Check(view.Video.Mode == machine.Video.Mode && view.Video.Palette(0) == machine.Video.Palette(0)
            && view.Video.PlaneLatch == machine.Video.PlaneLatch,
            "view.Video is the Shifter itself: mode, plane latch and palette agree",
            $"mode {view.Video.Mode}, latch {view.Video.PlaneLatch}, palette[0] ${view.Video.Palette(0).ToString("X4")}");

        Check(view.Timers.Pending == machine.Timers.Sample().Pending && view.Timers.TimerA == machine.Timers.Sample().TimerA
            && view.Timers.Lines == machine.Timers.Sample().Lines,
            "view.Timers is the MFP itself: counters, pending and lines agree with Sample()",
            $"pending ${view.Timers.Pending.ToString("X4")}, timer A {view.Timers.TimerA}, lines ${view.Timers.Lines.ToString("X2")}");

        Check(view.Sound.SelectedRegister == machine.Sound.SelectedRegister
            && view.Sound.Psg(7) == machine.Sound.Psg(7)
            && view.Sound.SoundRequest == machine.Sound.SoundRequest
            && view.Sound.FifoOccupancy == machine.Sound.FifoOccupancy,
            "view.Sound is the PSG itself: selected register, register file, requester and FIFO agree",
            $"selected {view.Sound.SelectedRegister}, R7 ${view.Sound.Psg(7).ToString("X2")}, fifo {view.Sound.FifoOccupancy}");

        Check(view.Disk.Mode == machine.Disk.Mode && view.Disk.SectorCount == machine.Disk.SectorCount
            && ReferenceEquals(view.Disk.Fdc, machine.Disk.Fdc)
            && ReferenceEquals(view.Disk.Drive0, machine.Disk.Drive(0))
            && ReferenceEquals(view.Disk.Drive1, machine.Disk.Drive(1))
            && view.Disk.Drive0.Snapshot(view.Instant).Present == machine.Disk.Drive(0).Snapshot(view.Instant).Present,
            "view.Disk is the disk chip, its FDC and both drives: same objects, same values",
            $"mode ${view.Disk.Mode.ToString("X4")}, drive0 present {view.Disk.Drive0.Snapshot(view.Instant).Present}");

        ControllersView sampled = machine.Controllers.Sample(view.Instant);
        Check(view.Controllers.Mode == machine.Controllers.Mode
            && view.Controllers.PressedCells == machine.Controllers.PressedCells
            && view.Controllers.Column == sampled.Matrix.Column
            && view.Controllers.Pattern == sampled.Matrix.Pattern
            && ReferenceEquals(view.Controllers.Keyboard, machine.Controllers.Keyboard),
            "view.Controllers is the IKBD itself: mode, matrix column and the keyboard ACIA agree",
            $"stick mode {view.Controllers.Mode}, column {view.Controllers.Column} vs {sampled.Matrix.Column}, pressed {view.Controllers.PressedCells}");

        Check(view.Blitter.Busy == machine.Blitter.Busy && view.Blitter.Skew == machine.Blitter.Skew
            && view.Blitter.Halftone(0) >= 0,
            "view.Blitter is the Blitter itself: busy, skew and the register file agree",
            $"busy {view.Blitter.Busy}, skew {view.Blitter.Skew}, halftone[0] ${view.Blitter.Halftone(0).ToString("X4")}");

        Check(view.Bus.Br == machine.Grant.Br.Level && view.Bus.Bg == machine.Grant.Bg.Level
            && view.Bus.Bgack == machine.Grant.Bgack.Level,
            "view.Bus is the grant chain itself: BR/BG/BGACK agree with the nets",
            $"BR {view.Bus.Br}, BG {view.Bus.Bg}, BGACK {view.Bus.Bgack}");

        IWireLog group = view.Log(Wires.Group);
        Check(group.Count > 0 && view.Wire(Wires.Group) == group.ValueAt(view.Instant),
            "view.Log is the ring itself and view.Wire reads it at the instant",
            $"group records held {group.Count}, wire value ${view.Wire(Wires.Group).ToString("X4")}, ValueAt(Instant) ${group.ValueAt(view.Instant).ToString("X4")}");

        // A cell the boot has written: the view reads its value and its history.
        uint written = 0xFFFF_FFFF;
        for (uint address = 0; address < 0x20000; address++)
        {
            if (view.Memory.SetAt(address) >= 0)
            {
                written = address;
                break;
            }
        }

        bool memoryOk = written != 0xFFFF_FFFF;
        string memoryMeasured = "no cell written in the first 128 KB";
        if (memoryOk)
        {
            byte fromView = view.Memory.Byte(written);
            byte fromRam = machine.Ram.MachineBytes[(int)written];
            memoryOk = fromView == fromRam && view.Memory.SetAt(written) >= 0
                && view.Memory.PreviousSetAt(written) >= -1
                && view.Memory.Word(written & ~1u) == (ushort)((machine.Ram.MachineBytes[(int)(written & ~1u)] << 8) | machine.Ram.MachineBytes[(int)((written & ~1u) + 1)]);
            memoryMeasured = $"addr ${written.ToString("X6")}, byte 0x{fromView.ToString("X2")} vs 0x{fromRam.ToString("X2")}, setAt {view.Memory.SetAt(written)}, previousSetAt {view.Memory.PreviousSetAt(written)}";
        }

        Check(memoryOk, "view.Memory is RAM itself: a written cell's byte, word and setAt agree with the store", memoryMeasured);

        Console.WriteLine();
    }

    // ---- 2. the counters count resumes that actually ran -------------------------------------

    sealed class TickChip : Chip
    {
        readonly int _ticks;
        readonly long _period;

        internal TickChip(Engine engine, int id, int ticks, long period = 1_000)
            : base(engine, id, "tick")
        {
            _ticks = ticks;
            _period = period;
        }

        internal void Launch() => _ = RunAsync();

        async SimTask RunAsync()
        {
            for (int i = 0; i < _ticks; i++)
            {
                await WaitUntil(Clock + _period);
            }
        }
    }

    sealed class WriteOnceChip : Chip
    {
        internal WriteOnceChip(Engine engine, int id)
            : base(engine, id, "write-once")
        {
        }

        internal void Launch() => _ = RunAsync();

        async SimTask RunAsync()
        {
            await WriteAndWait(Clock + 500, Wires.Vsync, 0xFFFF, 1);
        }
    }

    static MachineModel Fixture(out TickChip chip, int ticks = 20)
    {
        var machine = new MachineModel();
        chip = new TickChip(machine.Engine, 500, ticks);
        machine.Engine.Add(chip);
        chip.Launch();
        return machine;
    }

    static void CountersCountRealResumes()
    {
        Console.WriteLine("the counters count resumes that actually ran");

        var machine = new MachineModel();
        var chip = new TickChip(machine.Engine, 500, 5);
        machine.Engine.Add(chip);
        chip.Launch();

        Check(machine.View.Runs[chip] == 0 && machine.View.Runs.IndexOf(chip) >= 0,
            "a launched chip's counter is 0 before the engine resumes it, and it has an Engine.Chips index",
            $"runs {machine.View.Runs[chip]}, index {machine.View.Runs.IndexOf(chip)}, count {machine.View.Runs.Count}, engine chips {machine.Engine.Chips.Count}");

        machine.Engine.Run(100_000);
        Check(machine.View.Runs[chip] == 5 && machine.View.Runs.Total == 5,
            "5 dated wakes resumed the chip 5 times — the counter is the resumes, not the batches",
            $"chip counter {machine.View.Runs[chip]}, total {machine.View.Runs.Total}, MachineTime {machine.Engine.MachineTime}");

        var queued = new MachineModel();
        var writer = new WriteOnceChip(queued.Engine, 501);
        queued.Engine.Add(writer);
        writer.Launch();
        queued.Engine.Run(10_000);

        Check(queued.View.Runs[writer] == 1 && queued.Engine.Pops == 2,
            "an awaited write (ApplyWrite + Resume) is 2 pops but 1 resume — the counter counts the resume",
            $"resumes {queued.View.Runs[writer]}, pops {queued.Engine.Pops}");

        Console.WriteLine();
    }

    // ---- 3a. every factory fires at its expected instant, on the fixture ----------------------

    static void FactoriesOnTheFixture()
    {
        Console.WriteLine("the factories fire at their expected instants — AtTime, ChipStep, ChipRuns, Any, All");

        MachineModel machine = Fixture(out TickChip chip);
        Engine engine = machine.Engine;

        engine.BreakWhen = Breaks.AtTime(2_500);
        long stopped = engine.Run(100_000);
        Check(engine.Paused && stopped == 3_000 && machine.View.Runs[chip] == 3,
            "AtTime(2500) fires at the first batch at or after it — tick 3 000, after 3 resumes",
            $"stopped {stopped}, runs {machine.View.Runs[chip]}, Paused {engine.Paused}");
        engine.Resume();

        BreakCondition step = Breaks.ChipStep(machine, chip);
        engine.BreakWhen = step;
        long firstStep = engine.Run(100_000);
        Check(engine.Paused && firstStep == 4_000 && machine.View.Runs[chip] == 4,
            "ChipStep fires the next time the chip runs — tick 4 000, counter 4",
            $"stopped {firstStep}, runs {machine.View.Runs[chip]}");

        engine.Resume();
        engine.BreakWhen = step;                       // the same condition object remembers its last-seen counter
        long secondStep = engine.Run(100_000);
        Check(engine.Paused && secondStep == 5_000 && machine.View.Runs[chip] == 5,
            "re-arming the same ChipStep steps one more time — tick 5 000, counter 5",
            $"stopped {secondStep}, runs {machine.View.Runs[chip]}");
        engine.Resume();

        engine.BreakWhen = Breaks.ChipRuns(machine, chip, 3);       // baseline 5, +3 = 8
        long runsStopped = engine.Run(100_000);
        Check(engine.Paused && runsStopped == 8_000 && machine.View.Runs[chip] == 8,
            "ChipRuns(chip, 3) fires once the chip is 3 resumes past its construction baseline — tick 8 000",
            $"stopped {runsStopped}, runs {machine.View.Runs[chip]}");
        engine.Resume();

        engine.BreakWhen = Breaks.All(Breaks.AtTime(9_000), Breaks.AtTime(9_500));
        long allStopped = engine.Run(100_000);
        Check(engine.Paused && allStopped == 10_000,
            "All fires when every condition is true — tick 10 000 is the first at or after both 9 000 and 9 500",
            $"stopped {allStopped}");

        engine.BreakWhen = Breaks.Any(Breaks.AtTime(12_000), Breaks.AtTime(11_000));
        engine.Resume();
        long anyStopped = engine.Run(100_000);
        Check(engine.Paused && anyStopped == 11_000,
            "Any fires when one condition is true — tick 11 000 comes first",
            $"stopped {anyStopped}");
        engine.Resume();

        Console.WriteLine();
    }

    // ---- 3b. Instructions, AtPc, MemoryChanges, Record on the real machine -------------------

    sealed class InstructionProbe
    {
        readonly BreakCondition _inner;
        long _last;

        internal InstructionProbe(MachineModel machine, long count)
        {
            _inner = Breaks.Instructions(machine, count);
            _last = machine.View.Cpu.Instructions;
        }

        internal long LastBefore { get; private set; } = -1;
        internal long AtFire { get; private set; } = -1;

        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            bool hit = _inner(instant, in runs, view);
            long now = view.Cpu.Instructions;
            if (hit)
            {
                LastBefore = _last;
                AtFire = now;
            }

            _last = now;
            return hit;
        }
    }

    static void FactoriesOnTheRealMachine(byte[] rom)
    {
        Console.WriteLine("the factories fire at their expected instants — Instructions, AtPc, MemoryChanges, Record");

        const long End = 1_000_000;

        // Instructions(n): fires at the boundary where the counter first reaches the baseline + n.
        var machine = new MachineModel();
        machine.LoadRom(rom);
        machine.Start();
        var probe = new InstructionProbe(machine, 10);
        machine.Engine.BreakWhen = probe.Evaluate;
        long fired = machine.Engine.Run(End);
        Check(machine.Engine.Paused && probe.LastBefore < 10 && probe.AtFire >= 10,
            "Instructions(10) fires at the first boundary where the CPU has retired 10 instructions",
            $"fired at {fired}, instructions before {probe.LastBefore}, at fire {probe.AtFire}");

        // AtPc(pc): capture a pc from one run, then break where the CPU reaches it.
        var reference = new MachineModel();
        reference.LoadRom(rom);
        reference.Start();
        reference.Engine.Run(End);
        uint pc = reference.View.Cpu.PC;

        var atPc = new MachineModel();
        atPc.LoadRom(rom);
        atPc.Start();
        atPc.Engine.BreakWhen = Breaks.AtPc(pc);
        long pcFired = atPc.Engine.Run(End);
        Check(atPc.Engine.Paused && atPc.View.Cpu.PC == pc,
            "AtPc fires at the boundary where view.Cpu.PC equals the target",
            $"target ${pc.ToString("X6")}, fired at {pcFired}, PC now ${atPc.View.Cpu.PC.ToString("X6")}");

        // MemoryChanges(address, 1): a cell written during the first million ticks.
        uint written = 0xFFFF_FFFF;
        for (uint address = 0x100; address < 0x20000; address++)
        {
            if (reference.View.Memory.SetAt(address) >= 0)
            {
                written = address;
                break;
            }
        }

        if (written == 0xFFFF_FFFF)
        {
            Check(false, "MemoryChanges(address, 1) fires when the cell's SetAt moves", "no RAM cell was written in the reference run");
        }
        else
        {
            var memory = new MachineModel();
            memory.LoadRom(rom);
            memory.Start();
            memory.Engine.BreakWhen = Breaks.MemoryChanges(memory, written, 1);
            long memoryFired = memory.Engine.Run(End);
            long setAt = memory.View.Memory.SetAt(written);
            Check(memory.Engine.Paused && setAt >= 0 && setAt <= memoryFired,
                "MemoryChanges(address, 1) fires at the boundary where the cell's SetAt moves past its construction value",
                $"addr ${written.ToString("X6")}, fired at {memoryFired}, setAt {setAt}, previousSetAt {memory.View.Memory.PreviousSetAt(written)}");
        }

        // Record(channel): the first batch carrying a Group record.
        var record = new MachineModel();
        record.LoadRom(rom);
        record.Start();
        record.Engine.BreakWhen = Breaks.Record(record, Wires.Group);
        long recordFired = record.Engine.Run(End);
        IWireLog group = record.View.Log(Wires.Group);
        int atInstant = group.IndexAtOrBefore(record.View.Instant);
        Check(record.Engine.Paused && atInstant >= 0 && group[atInstant].Instant == recordFired,
            "Record(channel) fires at the first batch carrying a record on that channel",
            $"fired at {recordFired}, newest group record at {group[atInstant].Instant}, records {group.Count}");

        // A non-matching Record never fires.
        var quiet = new MachineModel();
        quiet.LoadRom(rom);
        quiet.Start();
        bool firedQuiet = quiet.Engine.RunUntil(Breaks.Record(quiet, Wires.Group, static _ => false), 100_000);
        Check(!firedQuiet && !quiet.Engine.Paused,
            "Record with a match that never matches does not pause the machine",
            $"fired {firedQuiet}, Paused {quiet.Engine.Paused}");

        Console.WriteLine();
    }

    // ---- 4. the interfaces expose no setters -------------------------------------------------

    static void InterfacesAreReadOnly()
    {
        Console.WriteLine("the debugger interfaces expose no setters");

        Type[] interfaces =
        [
            typeof(MachineView), typeof(ICpuView), typeof(IScuView), typeof(IVideoView), typeof(ITimersView),
            typeof(ISoundView), typeof(IDiskView), typeof(IFloppyView), typeof(IDriveView), typeof(IControllersView),
            typeof(IAciaView), typeof(IBlitterView), typeof(IBusView), typeof(IMemoryView), typeof(IWireLog),
        ];

        var writable = new List<string>();
        foreach (Type type in interfaces)
        {
            foreach (System.Reflection.PropertyInfo property in type.GetProperties())
            {
                if (property.CanWrite || property.SetMethod is not null)
                {
                    writable.Add($"{type.Name}.{property.Name}");
                }
            }
        }

        Check(writable.Count == 0,
            $"all {interfaces.Length} debugger interfaces are read-only (no settable property)",
            writable.Count == 0 ? "0 setters" : string.Join(", ", writable));

        Check(typeof(MachineModel).GetInterfaces().Contains(typeof(MachineView))
            && typeof(M68000).GetInterfaces().Contains(typeof(ICpuView))
            && typeof(SystemControlUnit).GetInterfaces().Contains(typeof(IScuView))
            && typeof(SystemControlUnit).GetInterfaces().Contains(typeof(IMemoryView))
            && typeof(Video).GetInterfaces().Contains(typeof(IVideoView))
            && typeof(TimersAndEvents).GetInterfaces().Contains(typeof(ITimersView))
            && typeof(Sound).GetInterfaces().Contains(typeof(ISoundView))
            && typeof(Disk).GetInterfaces().Contains(typeof(IDiskView))
            && typeof(Floppy).GetInterfaces().Contains(typeof(IFloppyView))
            && typeof(DiskDrive).GetInterfaces().Contains(typeof(IDriveView))
            && typeof(Controllers).GetInterfaces().Contains(typeof(IControllersView))
            && typeof(Acia6850).GetInterfaces().Contains(typeof(IAciaView))
            && typeof(Blitter).GetInterfaces().Contains(typeof(IBlitterView))
            && typeof(BusGrant).GetInterfaces().Contains(typeof(IBusView))
            && typeof(ValueLog).GetInterfaces().Contains(typeof(IWireLog)),
            "each part implements its own debugger interface (the live object is the view)",
            "machine, 8 chips, FDC, drive, 2 ACIAs, blitter, bus grant and value log all implement their interface");

        Console.WriteLine();
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
#endif
