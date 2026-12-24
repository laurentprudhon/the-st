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
        TheVblRequestAtTheWrap();
        TheSecondReload();
        TheVideoBaseLatches();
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

    static void TheVblRequestAtTheWrap()
    {
        Console.WriteLine("the VBL request is raised at the field's wrap, after the reload — a handler's counter store stands (#492)");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        long line = SystemControlUnit.LineTicks;
        long frame = Ticks.Frame;                       // 313 lines of 2 048 ticks at 50 Hz = 641 024
        long inBlank = (308 * line) + (502 * 4) + 1_000;
        bench.RunTo(inBlank);
        int blankLevel = bench.Scu.ResolvedLevelAt(inBlank);

        bench.RunTo(frame + 1_000);
        int afterWrap = bench.Scu.ResolvedLevelAt(frame + 1_000);

        Check(blankLevel == 0 && afterWrap == 4,
            "VBLANK at line 308 gates the picture, not the interrupt — the VBL request resolves at the wrap, after the counter reloaded",
            $"resolved level {blankLevel} 1 000 ticks into VBLANK, {afterWrap} 1 000 ticks after the wrap");

        // the braindamage sections' per-field screen walk: the VBL handler writes the counter triple
        // just after the wrap and the field displays from the written address (Hatari: VBL at HBL 0)
        bench.RunTo(frame + (2 * line));
        bench.Scu.WriteRegister(0xFF8205, 0x05);
        bench.Scu.WriteRegister(0xFF8207, 0x00);
        long active = frame + ((SystemControlUnit.FirstActiveLine + 2) * line);
        bench.RunTo(active);
        uint shown = bench.CounterAt(active);
        uint expected = 0x050040 + (uint)(2 * 160);     // the low byte is the base latch's ($40)
        Check(shown == expected,
            "a counter store made after the wrap (the VBL handler's) is the field's screen — the reload does not erase it",
            $"line {SystemControlUnit.FirstActiveLine + 2} of the field after the store: ${shown:X6} (expected ${expected:X6})");
        Console.WriteLine();
    }

    static void TheSecondReload()
    {
        Console.WriteLine("the counter reloads from the base a second time, three lines before the field's end (Hatari's HBL 310 cycle 60, #492)");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        long line = SystemControlUnit.LineTicks;
        long frame = Ticks.Frame;                       // 313 lines of 2 048 ticks at 50 Hz

        // a VBL handler's walk store: the field displays from it (the first reload's rule)
        bench.RunTo(frame + (2 * line));
        bench.Scu.WriteRegister(0xFF8205, 0x05);
        bench.Scu.WriteRegister(0xFF8207, 0x00);
        long before = frame + (310 * line) + (59L * 4);
        bench.RunTo(before);
        uint walked = bench.CounterAt(before);
        uint walkedExpected = 0x050040 + (uint)(SystemControlUnit.ActiveLines * 160);
        Check(walked == walkedExpected,
            "line 310 before cycle 60: the field still walks from the handler's store",
            $"line 310 cycle 59: ${walked:X6} (expected ${walkedExpected:X6})");

        // three lines before the end the counter returns to the base — Hatari's intermediate HBL
        long after = frame + (310 * line) + (61L * 4);
        bench.RunTo(after);
        uint reloaded = bench.CounterAt(after);
        Check(reloaded == VideoBase,
            "line 310 cycle 60: the counter takes the base again — the second reload (Hatari `RestartVideoCounter`)",
            $"line 310 cycle 61: ${reloaded:X6} (expected the base ${VideoBase:X6})");

        // high res has no such reload (Hatari: "only in low/med res")
        var mono = new Bench();
        mono.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        mono.Machine.SystemControlUnit.WriteRegister(0xFF8260, 0x02);
        long monoLine = SystemControlUnit.HiResLineTicks;
        long monoField = 501 * monoLine;
        mono.RunTo(monoField + (2 * monoLine));
        mono.Scu.WriteRegister(0xFF8205, 0x05);
        mono.Scu.WriteRegister(0xFF8207, 0x00);
        long monoBefore = monoField + (500 * monoLine) + 4;
        mono.RunTo(monoBefore);
        uint monoWalked = mono.CounterAt(monoBefore);
        Check(monoWalked != VideoBase,
            "high res keeps its walk store through line 500 — no intermediate reload there",
            $"line 500: ${monoWalked:X6} (not the base ${VideoBase:X6})");
        Console.WriteLine();
    }

    static void TheVideoBaseLatches()
    {
        Console.WriteLine("the video base latches — read at the `FRAME` pulse (the field's wrap), not per line (#492)");

        var bench = new Bench();
        bench.SetVideoBase(BaseHigh, BaseMid, BaseLow);
        long line = SystemControlUnit.LineTicks;
        long active = SystemControlUnit.FirstActiveLine * line;
        bench.RunTo(5 * line);
        bench.SetVideoBase(0x03, 0x00, 0x00);       // a base store in the top border, five lines into the field

        bench.RunTo(active + (2 * line));
        uint same = bench.Scu.VideoAddress;
        bench.RunTo(Ticks.Frame + active + (2 * line));
        uint next = bench.Scu.VideoAddress;

        uint offset = 2 * 160;
        Check(same == VideoBase + offset,
            "a base store in the top border leaves the field's counter on the base it reloaded with — the latch has no other reader",
            $"line {SystemControlUnit.FirstActiveLine + 2} of the field the store landed in: ${same:X6} (expected ${VideoBase + offset:X6})");

        Check(next == 0x030000 + offset,
            "the next field's wrap reads the latches — the `FRAME` pulse is where the base is sampled",
            $"line {SystemControlUnit.FirstActiveLine + 2} of the next field: ${next:X6} (expected ${0x030000 + offset:X6})");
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

        // #404 re-base: the fetch grid is the line's own. A 50 Hz line's PRELOAD opens at cycle 40
        // and issues its four words at cycles 44, 48, 52 and 56 (ticks 176, 192, 208, 224) — the
        // fourth closes PRELOAD and H rises with it, DE opening at cycle 56 (tick 224). From then
        // on one word per 16-tick slot until the 80-word cap. The old assertion read the counter as
        // the reload base until `DeAssertOffset`; the accurate table fetches the four PRELOAD words
        // before DE opens.
        // the live tests are evaluated by the scheduler, so every sample advances the machine to
        // its instant: the counter at the chip's clock (VideoAddress), one bench, one sweep.
        long preloadFirst = line + 44 * 4;    // cycle 44, tick 176
        uint at175, atPreload, atDeMinus1, atDeOpen, atDe15, atDe16, atDe32;
        bench.RunTo(line + 175); at175 = bench.CounterAt(line + 175);
        bench.RunTo(preloadFirst); atPreload = bench.CounterAt(preloadFirst);
        bench.RunTo(deOpen - 1); atDeMinus1 = bench.CounterAt(deOpen - 1);
        bench.RunTo(deOpen); atDeOpen = bench.CounterAt(deOpen);
        bench.RunTo(deOpen + 15); atDe15 = bench.CounterAt(deOpen + 15);
        bench.RunTo(deOpen + 16); atDe16 = bench.CounterAt(deOpen + 16);
        bench.RunTo(deOpen + 32); atDe32 = bench.CounterAt(deOpen + 32);

        Check(baseAddress == VideoBase
              && at175 == baseAddress
              && atPreload == baseAddress + 2
              && atDeMinus1 == baseAddress + 6
              && atDeOpen == baseAddress + 8
              && atDe15 == baseAddress + 8
              && atDe16 == baseAddress + 10
              && atDe32 == baseAddress + 12,
            "the counter is the reload base until the PRELOAD's first word (cycle 44) and steps one word at each 16-tick fetch slot",
            $"base ${baseAddress:X6}; +175 = ${at175:X6}, cycle 44 = ${atPreload:X6}, deOpen-1 = ${atDeMinus1:X6}, " +
            $"deOpen = ${atDeOpen:X6} (the fourth PRELOAD word), deOpen+15 = ${atDe15:X6}, " +
            $"deOpen+16 = ${atDe16:X6}, deOpen+32 = ${atDe32:X6}");

        Check(atDeOpen == baseAddress + 8,
            "at DE's opening the counter holds the four PRELOAD words — the fourth is the one that raises H",
            $"${atDeOpen:X6} at DE (expected ${baseAddress + 8:X6})");

        bench.RunTo(deOpen + (CyclesPerGroup * WindowTicks));
        uint afterGroup = bench.CounterAt(deOpen + (CyclesPerGroup * WindowTicks));
        Check(afterGroup - atDeOpen == CyclesPerGroup * 2,
            "the next 64 ticks advance the counter four words — one per slot, no gap",
            $"${atDeOpen:X6} -> ${afterGroup:X6}, {(afterGroup - atDeOpen) / 2} words");

        long windowTicks = (long)GroupsPerLine * CyclesPerGroup * WindowTicks;
        bench.RunTo(deOpen + windowTicks);
        uint afterWindow = bench.CounterAt(deOpen + windowTicks);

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
        uint now = bench.Scu.VideoAddressAt(bench.Engine.MachineTime);

        Check(high == (byte)((now >> 16) & 0xFF)
              && mid == (byte)((now >> 8) & 0xFF)
              && low == (byte)(now & 0xFF),
            "a load of any of the three bytes answers the counter, byte for byte",
            $"$FF8205 = {high:X2}, $FF8207 = {mid:X2}, $FF8209 = {low:X2} at counter ${now:X6}");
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
        // #404 re-base: the slots that continue from the write are the line's fetch grid (first word
        // at cycle 44 = lineStart + 176, then every 16 ticks), not `writeAt + 16` — the write at
        // lineStart + 100 lands before the first fetch.
        long nextWord = lineStart3 + 44 * 4;
        uint atWrite = bench.Scu.VideoAddressAt(writeAt);
        bench.RunTo(nextWord - 1);
        uint beforeWord = bench.CounterAt(nextWord - 1);
        bench.RunTo(nextWord);
        uint word1 = bench.CounterAt(nextWord);
        bench.RunTo(nextWord + WindowTicks);
        uint word2 = bench.CounterAt(nextWord + WindowTicks);
        Check(atWrite == written && beforeWord == written && word1 == written + 2 && word2 == written + 4,
            "a counter write masks to 22 bits (high $3F, bit 0 clear) and re-anchors the slots that continue from it",
            $"wrote $FF/$34/$57 at {writeAt}: ${atWrite:X6} (expected ${written:X6}), " +
            $"cycle 44 ${word1:X6}, +16 ticks ${word2:X6}");

        // #492 — a store inside the display is delayed to the line's close and persists: the
        // line's own fetch carries on from the old address, a read answers the delayed value, the
        // next line starts shifted, and the shift survives the following lines until the frame's
        // reload (Hatari Video_ScreenCounter_WriteByte: VideoCounterDelayedOffset).
        long lineStart4 = SystemControlUnit.LineTicks * (SystemControlUnit.FirstActiveLine + 4);
        bench.RunTo(lineStart4);
        uint lineAddr4 = bench.CounterAt(lineStart4);
        long deOpen4 = lineStart4 + SystemControlUnit.DeAssertOffset;
        long midAt = deOpen4 + 32;                       // six words fetched: the four PRELOADs, two more
        bench.RunTo(midAt);
        uint before = bench.CounterAt(midAt);
        bench.Scu.WriteRegister(0xFF8207, 0x00, midAt);
        uint writtenMid = ((before & ~(0xFFu << 8)) | 0u) & 0x3FFFFE;
        uint atStore = bench.CounterAt(midAt);
        bench.RunTo(midAt + WindowTicks);
        uint afterSlot = bench.CounterAt(midAt + WindowTicks);
        long nextLine = lineStart4 + SystemControlUnit.LineTicks;
        bench.RunTo(nextLine);
        uint nextStart = bench.CounterAt(nextLine);
        bench.RunTo(nextLine + SystemControlUnit.LineTicks);
        uint nextNextStart = bench.CounterAt(nextLine + SystemControlUnit.LineTicks);
        uint step = 2 * (uint)SystemControlUnit.GroupsPerLine * 4;     // 80 words = 160 bytes, no extra stride
        uint expectNext = (writtenMid + step - (uint)(2 * 6)) & 0xFFFFFF;
        Check(before == lineAddr4 + 12
              && atStore == writtenMid
              && afterSlot == writtenMid + 2
              && nextStart == expectNext
              && nextNextStart == ((expectNext + step) & 0xFFFFFF),
            "a counter store inside the display is held to the line's close: the read answers the delayed value, the line's fetch carries on, the next line starts shifted and the shift persists",
            $"line base ${lineAddr4:X6}, before ${before:X6}, wrote $FF8207=$00 at {midAt} -> read ${atStore:X6} (expected ${writtenMid:X6}), " +
            $"+16 ticks ${afterSlot:X6}, next line ${nextStart:X6} (expected ${expectNext:X6}), line after ${nextNextStart:X6}");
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

            // #404 fatal re-base: after /RESET the sync latch is 60 Hz (design §4.4), whose lines are
            // 2 032 ticks and active from line 34. These rows are the 50 Hz colour geometry (the
            // PAL line of 2 048 ticks, active from line 63, DE at cycle 56), so the bench selects
            // 50 Hz the way software does: one store to $FF820A = 2.
            // #492: the chip is launched at the first RunTo, so the base a row writes before it is
            // the field's reload value (the latches are read at the `FRAME` pulse, the field's line 0).
            Machine.SystemControlUnit.WriteRegister(0xFF820A, 0x02);
        }

        internal MachineModel Machine { get; }

        internal Engine Engine => Machine.Engine;

        internal SystemControlUnit Scu => Machine.SystemControlUnit;

        /// <summary>#404: the counter at an instant of the current line — <c>VideoAddress</c> reads
        /// the chip's own clock (its last wake), so a check that stops the engine between wakes
        /// asks the counter for the instant it samples.</summary>
        internal uint CounterAt(long instant) => Scu.VideoAddressAt(instant);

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
                Machine.SystemControlUnit.Launch();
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
