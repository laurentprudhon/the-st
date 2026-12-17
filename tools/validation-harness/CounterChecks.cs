#if DEBUG
// ============================================================================================
// check-refresh-walk, check-counters — #134, block 2: the three counters, their clocks and their
// rates, and the refresh record the owner kept.
//
// **Every expectation below is the design's arithmetic, recomputed here.** The refresh walk is the
// reversal of the step count written out in `Walk` (tap 1 is `RA9`, sheet 11), the video counter's
// reload and rate are `design/system-control-unit.md` §5.3's "the software base plus the line's
// offset, one word per 500 ns cycle while the window is open", and the sound counter's clock is
// sheet 17's `SNDCLK` — one word per granted slot. `SystemControlUnit.RefreshRowAt` is called only
// as the thing under test, and no expected value comes from the chip's own helper.
//
// The two instruments are different questions, so they are two commands (`check-scu-registers`'s
// precedent):
//
//   check-refresh-walk  the ten-stage chain alone: 1 024 steps, the tap order, the 2 µs grid, the
//                       value the chip keeps at a line's start, and the anchor's payload
//   check-counters      the three counters in a running machine: the video reload and its rate
//                       through a whole window, the read-only pair answering it, and the sound
//                       counter's counted zero
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class CounterChecks
{
    static int _failures;

    // ---- the design's numbers, written here ------------------------------------------------
    const int WindowTicks = 16;        // 500 ns: one internal slot, then one external one
    const int CyclesPerGroup = 4;      // the fetch buffer's four words, one a cycle (design §6)
    const int GroupsPerLine = 20;      // 1 280 dry ticks ÷ 64
    const int StepTicks = 64;          // 2 µs on the 500 kHz tap (sheet 27, study §3.4)
    const int StepsPerWalk = 1_024;    // ten stages
    const int RowsPerBank = 512;       // the 41256 SIMMs' nine address bits (design/board-inventory §3.4b)

    // ---- 1. the walk itself ---------------------------------------------------------------

    internal static int RunRefreshWalk()
    {
        _failures = 0;
        Console.WriteLine("check-refresh-walk — #134: ten stages on the 2 µs tap, and the row that is a variable");
        Console.WriteLine();

        TheTapOrder();
        TheWalkCoversTheBank();
        TheGrid();
        TheValueTheChipKeeps();
        TheRecordThatStays();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "refresh-walk PASS — 1 024 steps, and the anchor stays"
            : $"refresh-walk FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// The check's own copy of the chain: bit `k` of the walk drives `RA(9−k)`, because tap 1 is `RA9`
    /// and tap 10 is `RA0` (sheet 11, `PB001`…`PB010`; study §3.4's read of the carry chain).
    /// </summary>
    static uint Walk(uint steps)
    {
        uint address = 0;
        for (int stage = 0; stage < 10; stage++)
        {
            address |= ((steps >> stage) & 1u) << (9 - stage);
        }

        return address;
    }

    static void TheTapOrder()
    {
        Console.WriteLine("the tap order — one step sets `RA9`, two set `RA8`, and the chain is not a binary count");

        bool order = true;
        var detail = string.Empty;

        for (uint step = 0; step < 16; step++)
        {
            uint measured = SystemControlUnit.RefreshRowAt((long)step * StepTicks);

            if (measured != Walk(step))
            {
                order = false;
                detail = $"step {step}: the chip says RA…{measured & 0x3FF:X3}, the chain's wiring says {Walk(step) & 0x3FF:X3}";
            }
        }

        Check(order, "the ten taps' value for the first sixteen steps is the sheet's reversal of them",
            detail.Length == 0 ? "steps 0…15: exact, and step 1 is RA9" : detail);

        uint first = SystemControlUnit.RefreshRowAt(StepTicks);
        uint second = SystemControlUnit.RefreshRowAt(2 * StepTicks);

        Check((first & 0x200) != 0 && (first & 0x1FF) == 0,
            "one step sets `RA9` and nothing else — tap 1 is the address register's most significant bit",
            $"step 1 → RA9=1, RA8…RA0=0 (${first:X3})");
        Check((second & 0x100) != 0 && (second & 0x2FF) == 0,
            "two steps set `RA8` — tap 2, the chain's second stage",
            $"step 2 → RA8=1, RA7…RA0=0 (${second:X3})");
        Console.WriteLine();
    }

    static void TheWalkCoversTheBank()
    {
        Console.WriteLine("the walk and the bank — 1 024 states, 512 rows, each charged twice");

        var charges = new int[RowsPerBank];
        var distinct = new System.Collections.Generic.HashSet<uint>();

        for (uint step = 0; step < StepsPerWalk; step++)
        {
            uint row = Walk(step);
            distinct.Add(row);
            charges[row & 0x1FF]++;      // the nine taps the DRAMs' rows are wired to
        }

        int twice = charges.Count(count => count == 2);
        int other = charges.Count(count => count != 2);

        Check(distinct.Count == StepsPerWalk,
            "the 1 024 states are distinct — a permutation of the steps, never a drifting accumulator",
            $"{Program.Number(StepsPerWalk)} steps, {Program.Number(distinct.Count)} distinct value(s)");

        Check(other == 0 && twice == RowsPerBank,
            "the bank's 512 rows are each charged exactly twice per walk — 1.02 ms a row cycle",
            $"{twice} row(s) charged twice, {other} otherwise; " +
            $"a row cycle is {Program.Number(RowsPerBank * StepTicks)} ticks = 1.024 ms");
        Console.WriteLine();
    }

    static void TheGrid()
    {
        Console.WriteLine("the grid — one step every 2 µs, and the row holds between two steps");

        bool holds = true;
        var detail = string.Empty;

        for (uint step = 1; step < 64; step++)
        {
            long boundary = (long)step * StepTicks;

            // the row changes at the boundary and nowhere inside the interval before it
            if (SystemControlUnit.RefreshRowAt(boundary) != Walk(step)
                || SystemControlUnit.RefreshRowAt(boundary - 1) != Walk(step - 1))
            {
                holds = false;
                detail = $"step {step}: {SystemControlUnit.RefreshRowAt(boundary - 1) & 0x3FF:X3} → " +
                         $"{SystemControlUnit.RefreshRowAt(boundary) & 0x3FF:X3}";
            }
        }

        Check(holds, "two steps are 64 ticks apart — 2.0 µs on the `K500CLK` tap — and the row never moves inside one",
            detail.Length == 0 ? $"{StepTicks} ticks a step, {Program.Number(StepsPerWalk * StepTicks)} ticks a walk = 2.048 ms" : detail);
        Console.WriteLine();
    }

    static void TheValueTheChipKeeps()
    {
        Console.WriteLine("the counter the chip keeps — the walk's value at a line's start, read from the field");

        var bench = new Bench();
        long line = SystemControlUnit.LineTicks;

        // five lines, so a walk that is arithmetic has stepped 5 × 32 times
        bench.RunTo(5 * line);

        uint expected = Walk((uint)((5 * line) / StepTicks));
        uint measured = bench.Scu.RefreshRow;

        Check(measured == expected,
            "at line 5 the chip's row is the walk's value for 160 steps — two taps, `RA4` and `RA2`",
            $"the field holds ${measured:X3}, the design's arithmetic ${expected:X3}");

        Check(SystemControlUnit.RefreshRowAt(4 * line) == Walk((uint)((4 * line) / StepTicks)),
            "and the value is a function of the instant, so two readings of one instant cannot disagree",
            $"line 4: ${SystemControlUnit.RefreshRowAt(4 * line):X3} (128 steps)");
        Console.WriteLine();
    }

    static void TheRecordThatStays()
    {
        Console.WriteLine("the record — one expiry in four, the anchor the witness reads (owner, 2026-11-30: keep the refresh records)");

        var bench = new Bench();
        bench.RunTo(5 * SystemControlUnit.LineTicks);

        // slot 1 of this chip's internal log is the refresh anchor (`Registers + 1`), slot 0 the line's
        var refreshChannel = new Channel(ChannelKind.Internal, (ushort)((bench.Scu.Id << 8) | 1), "refresh");
        var lineChannel = new Channel(ChannelKind.Internal, (ushort)((bench.Scu.Id << 8) | 0), "line");

        var refresh = bench.Engine.Log(refreshChannel);
        int lines = bench.Engine.Log(lineChannel).Count;

        Check(lines >= 5, "the line counter anchors every line start — the log the witness reads",
            $"{lines} record(s) after five lines (ADR 0008 §6)");

        // the cadence is the model's: `_line % 4 == 0` over five lines is lines 0 and 4, two anchors
        Check(refresh.Count == 2, "the refresh row anchors one expiry in four — 78 records a frame, not 10 000",
            $"{refresh.Count} record(s) after five lines (lines 0 and 4), payload = the row index the log carries");

        // and the payload is the counter's own value at that expiry — 128 steps in, the walk is $004
        ushort payload = refresh.Count == 0 ? (ushort)0xFFFF : (ushort)(refresh[refresh.Count - 1].Value & 0x3FF);
        ushort expected = (ushort)Walk((uint)(4 * SystemControlUnit.LineTicks / StepTicks));
        Check(payload == expected, "the last anchor's payload is the counter's value at its expiry — `RA9`…`RA0`, not a line index",
            $"line 4: the record says ${payload:X3}, the design's walk at 128 steps is ${expected:X3}");
        Console.WriteLine();
    }

    // ---- 2. the three counters in a running machine ----------------------------------------

    internal static int RunCounters()
    {
        _failures = 0;
        Console.WriteLine("check-counters — #134: the video counter's reload and rate, its read pair, and the sound counter");
        Console.WriteLine();

        TheVideoReload();
        TheVideoRate();
        TheReadPair();
        TheCounterWrites();
        TheSoundCounter();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "counters PASS"
            : $"counters FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    const uint BaseHigh = 0x06;    // $060000
    const uint BaseMid = 0x78;     // $007800
    const uint BaseLow = 0x40;     // a non-zero low byte: the third latch is otherwise invisible
    const uint VideoBase = (BaseHigh << 16) | (BaseMid << 8) | BaseLow;   // $067800

    static void TheVideoReload()
    {
        Console.WriteLine("the video counter's reload — the software base, then each line's own offset (design §5.3)");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);

        long firstActive = SystemControlUnit.FirstActiveLine * SystemControlUnit.LineTicks;
        bench.RunTo(firstActive);

        Check(bench.Scu.VideoAddress == VideoBase,
            "at the first display line's start the counter holds the software's base and nothing added",
            $"${bench.Scu.VideoAddress:X6}, the software wrote $06/$78/$40");

        bench.RunTo(SystemControlUnit.LineTicks * (SystemControlUnit.FirstActiveLine + 2));

        uint expected = VideoBase + (uint)(2 * 160);   // two lines of 160 bytes: 320/16 words
        Check(bench.Scu.VideoAddress == expected,
            "two lines later the counter starts at the base plus two line offsets — 160 bytes a line, low res",
            $"${bench.Scu.VideoAddress:X6}, the offset table says ${expected:X6}");

        // a line above the display never fetches, so it starts at the base: `FRAME`'s reload value
        var blank = new Bench();
        blank.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        blank.RunTo(SystemControlUnit.LineTicks * (SystemControlUnit.FirstActiveLine - 1));

        Check(blank.Scu.VideoAddress == VideoBase,
            "a line above the display starts at the base too — `FRAME`'s reload value, sheet 20 (study §5.3)",
            $"line {SystemControlUnit.FirstActiveLine - 1}: ${blank.Scu.VideoAddress:X6} = the base");
        Console.WriteLine();
    }

    static void TheVideoRate()
    {
        Console.WriteLine("the video counter's rate — one word per 500 ns slot while DE is open (#391)");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);

        long line = SystemControlUnit.FirstActiveLine * SystemControlUnit.LineTicks;
        bench.RunTo(line);

        uint baseAddress = bench.Scu.VideoAddress;   // the reload base at the active line's start
        long deOpen = line + SystemControlUnit.DeAssertOffset;
        int slots = (GroupsPerLine * CyclesPerGroup);   // 80 words in colour: 160 bytes

        // the slot-edge convention: floor at each 16-tick boundary; before DE it is the reload base
        Check(baseAddress == VideoBase
              && bench.Scu.VideoAddressAt(deOpen - 1) == baseAddress
              && bench.Scu.VideoAddressAt(deOpen) == baseAddress
              && bench.Scu.VideoAddressAt(deOpen + (WindowTicks - 1)) == baseAddress
              && bench.Scu.VideoAddressAt(deOpen + WindowTicks) == baseAddress + 2
              && bench.Scu.VideoAddressAt(deOpen + (2 * WindowTicks)) == baseAddress + 4,
            "the counter holds the reload base before DE and steps one word at each 16-tick slot edge",
            $"base ${baseAddress:X6}; deOpen-1, deOpen, deOpen+15 = base; deOpen+16 = +2, deOpen+32 = +4 " +
            $"(${bench.Scu.VideoAddressAt(deOpen + WindowTicks):X6}, ${bench.Scu.VideoAddressAt(deOpen + 2 * WindowTicks):X6})");

        // event wakes: DE open, first group, window close — Clock snapshots the derived counter
        bench.RunTo(deOpen);
        Check(bench.Scu.VideoAddress == baseAddress,
            "at DE's opening the counter is still the reload base — zero slots elapsed",
            $"${bench.Scu.VideoAddress:X6} at DE (expected ${baseAddress:X6})");

        bench.RunTo(deOpen + (CyclesPerGroup * WindowTicks));
        Check(bench.Scu.VideoAddress == baseAddress + (CyclesPerGroup * 2),
            "the first group's 64 ticks advance the counter four words — one per slot, no gap",
            $"${baseAddress:X6} -> ${bench.Scu.VideoAddress:X6}, {CyclesPerGroup} words");

        long windowTicks = (long)GroupsPerLine * CyclesPerGroup * WindowTicks;
        bench.RunTo(deOpen + windowTicks);
        uint afterWindow = bench.Scu.VideoAddress;

        Check(afterWindow - baseAddress == slots * 2,
            $"the window is {GroupsPerLine} groups and {Program.Number(slots)} words — one a slot, {Program.Number(windowTicks)} ticks",
            $"{Program.Number(afterWindow - baseAddress)} bytes in {Program.Number(windowTicks)} ticks: " +
            $"{Program.Number(windowTicks / WindowTicks)} slots, {Program.Number(slots)} words");

        // the address holds from DE's close to the end of the line
        Check(bench.Scu.VideoAddressAt(line + SystemControlUnit.LineTicks - 1) == afterWindow,
            "and it holds from the window's close to the end of the line — the counter only steps inside the window",
            $"${afterWindow:X6} at the close, ${bench.Scu.VideoAddressAt(line + SystemControlUnit.LineTicks - 1):X6} " +
            $"{SystemControlUnit.LineTicks - 1} ticks into the line");
        Console.WriteLine();
    }

    static void TheReadPair()
    {
        Console.WriteLine("the counter triple — `$FF8205`/`$FF8207`/`$FF8209` answer the running counter, not the base's latches");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        bench.RunTo(SystemControlUnit.LineTicks * (SystemControlUnit.FirstActiveLine + 2));

        byte high = bench.Scu.ReadRegister(0xFF8205);
        byte mid = bench.Scu.ReadRegister(0xFF8207);
        byte low = bench.Scu.ReadRegister(0xFF8209);
        byte baseMid = bench.Scu.ReadRegister(0xFF8203);

        Check(high == (byte)((bench.Scu.VideoAddress >> 16) & 0xFF)
              && mid == (byte)((bench.Scu.VideoAddress >> 8) & 0xFF)
              && low == (byte)(bench.Scu.VideoAddress & 0xFF),
            "a load of any of the three bytes answers the counter, byte for byte",
            $"$FF8205 = {high:X2}, $FF8207 = {mid:X2}, $FF8209 = {low:X2} at counter ${bench.Scu.VideoAddress:X6}");
        Check(mid != baseMid,
            "and it is the counter's byte, not the base's: the two latches disagree by two lines' offset",
            $"counter mid = {mid:X2}, base mid (`$FF8203`) = {baseMid:X2}");
        Console.WriteLine();
    }

    static void TheCounterWrites()
    {
        Console.WriteLine("the counter writes — on STE a store to `$FF8205`/`$FF8207`/`$FF8209` moves the running address");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        bench.RunTo(SystemControlUnit.LineTicks * SystemControlUnit.FirstActiveLine);

        bench.Scu.WriteRegister(0xFF8205, 0x12);
        bench.Scu.WriteRegister(0xFF8207, 0x34);
        bench.Scu.WriteRegister(0xFF8209, 0x56);

        Check(bench.Scu.VideoAddress == 0x123456
              && bench.Scu.ReadRegister(0xFF8205) == 0x12
              && bench.Scu.ReadRegister(0xFF8207) == 0x34
              && bench.Scu.ReadRegister(0xFF8209) == 0x56,
            "the three counter stores compose into the running counter and read back through the triple",
            $"counter = ${bench.Scu.VideoAddress:X6}, reads $FF8205 = {bench.Scu.ReadRegister(0xFF8205):X2}, " +
            $"$FF8207 = {bench.Scu.ReadRegister(0xFF8207):X2}, $FF8209 = {bench.Scu.ReadRegister(0xFF8209):X2}");

        // #391 — the 22-bit write mask and the re-anchored slots: writing $FF to the high byte keeps
        // $3F, bit 0 clears, and the next 16-tick slot advances one word from the written value.
        long lineStart3 = SystemControlUnit.LineTicks * (SystemControlUnit.FirstActiveLine + 3);
        bench.RunTo(lineStart3);
        long writeAt = lineStart3 + 100;
        bench.Scu.WriteRegister(0xFF8205, 0xFF, writeAt);
        bench.Scu.WriteRegister(0xFF8207, 0x34, writeAt);
        bench.Scu.WriteRegister(0xFF8209, 0x57, writeAt);
        uint written = 0x3F3456;
        Check(bench.Scu.VideoAddressAt(writeAt) == written
              && bench.Scu.VideoAddressAt(writeAt + WindowTicks) == written + 2
              && bench.Scu.VideoAddressAt(writeAt + (2 * WindowTicks)) == written + 4,
            "a counter write masks to 22 bits (high $3F, bit 0 clear) and re-anchors the slots that continue from it",
            $"wrote $FF/$34/$57 at {writeAt}: ${bench.Scu.VideoAddressAt(writeAt):X6} (expected ${written:X6}), " +
            $"+16 ticks ${bench.Scu.VideoAddressAt(writeAt + WindowTicks):X6}, +32 ticks ${bench.Scu.VideoAddressAt(writeAt + 2 * WindowTicks):X6}");
        Console.WriteLine();
    }

    static void TheSoundCounter()
    {
        Console.WriteLine("the sound counter — `SNDCLK` is the granted slot, and this machine grants none (sheet 17)");

        var idle = new Bench();
        idle.RunTo(3 * SystemControlUnit.LineTicks);

        Check(idle.Scu.SoundAddress == 0,
            "with `SREQ` low the counter holds its reset value — a counted zero, not a guessed rate",
            $"${idle.Scu.SoundAddress:X5} after three lines (no requester on this machine)");

        // #135 replaced this row's expectation. It used to assert one word *a line* — the grain the
        // model took for want of a per-slot event — and a line with `SREQ` standing gave two bytes.
        // The counter's clock is the granted slot now (`SystemControlUnit.Sound.cs`), and its rate is
        // `check-sound-boundary`'s row: one word a slot while the channel plays. What this row still
        // owns is the machine's own case: a standing request with the channel's enable clear fetches
        // nothing at all, which is the counted zero the boot runs on.
        var pending = new Bench();
        pending.RequestSound(at: 100);
        pending.RunTo(2 * SystemControlUnit.LineTicks);

        Check(pending.Scu.SoundAddress == 0 && !pending.Scu.SoundEnabled,
            "and with `SREQ` standing but `SCNTL`'s enable clear the counter still holds — nothing is playing",
            $"${pending.Scu.SoundAddress:X5} after two lines with SREQ high: a stopped channel's requester " +
            "asks for nothing, and the slot's owner is unchanged (check-address-path)");
        Console.WriteLine();
    }

    // ---- the bench --------------------------------------------------------------------------

    /// <summary>
    /// One machine, the System Control Unit launched, and a driver that can raise `SREQ`. A fresh
    /// bench per row, so no row can be rescued by another's state. The store's answers are not this
    /// check's business — it reads the chip's counters and the block's read nets, never a fetch.
    /// </summary>
    sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal Bench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
            Machine.SystemControlUnit.Launch();
        }

        internal MachineModel Machine { get; }

        internal Engine Engine => Machine.Engine;

        internal SystemControlUnit Scu => Machine.SystemControlUnit;

        /// <summary>The software's video base, written through the block's own write nets — the decode is #133's subject.</summary>
        internal void SetVideoBase(uint high, uint mid, uint low)
        {
            Scu.WriteRegister(0xFF8201, (byte)high);
            Scu.WriteRegister(0xFF8203, (byte)mid);
            Scu.WriteRegister(0xFF820D, (byte)low);
        }

        /// <summary>`SREQ` at a level — a driver's act on a wire, not a bus cycle (`WorkloadDriver.Sink`'s shape).</summary>
        internal void RequestSound(long at)
        {
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.SoundRequest, 0, 1));
        }

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                _driver.Launch();
                _launched = true;
            }

            Engine.Run(instant);
        }
    }

    // ---- the verdict ------------------------------------------------------------------------

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
