#if DEBUG
// ============================================================================================
// check-blitter — #164: U101's engine — the register file, the loop and the window.
//
// **Every expectation here is the design's sentence or a second transcription of its own table,
// never a value read out of the model.** The arithmetic is `design/blitter.md` §4's: a word costs
// 4 clocks when nothing is read, 8 when one operand is read, 12 when both are, and an access is 4
// clocks (16 ticks); the read set is derived from the sixteen-row table plus the HOP merge, and the
// check carries its own copy of those sixteen rows so an expectation cannot be the implementation
// answering itself. The window is §5's: a 7-bit counter of `AS` falling edges from the `BUSY` write,
// 64 to a timeout, `HOG` gating the timeout only — so a CPU access inside the four-clock latency
// makes the first window 63, which is B1's published measurement and the ticket's falsifier.
//
// Rows, by name:
//   the register file  the 31 word locations, the counts that *are* the counters, `BUSY` at the end
//                      of the control write, a byte access dropped, no lockout, the halftone RAM
//                      dual-ported;
//   the 16 × 4 sweep   every LOP against every HOP: the value from the check's own table and the
//                      access count from its own copy of the flags (1/2/3 a word);
//   the end masks      first/middle/last by position, a single-word line taking mask 1, and a mask
//                      that is not `$FFFF` costing a destination read;
//   the skew           SKEW 0/4/15, `FXSR`'s repeated first read — and its absence on a fill (B11);
//   the suppressed read `NFSR` trades the line's last source read for a destination read, and its
//                      suppressed word takes the previous window (`#262`'s corner, pinned);
//   the increments     negative, zero and in-place (`source == destination`);
//   the window         64 clean, 63 with a CPU access inside the latency;
//   the pause          stop and resume from the same word, with no second source read;
//   the line clock     a 16-word line's 64 / 128 / 192 clocks;
//   the timetable      16 000 words: 8/16/24 ms in HOG and the shared mode's doubling;
//   the interrupt      `INT` = `BUSY` as a level, through `BINT` to the MFP's `GPIP3`;
//   the handshake      six records a window, the manual's release order, and politeness on `BR`.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class BlitterChecks
{
    const uint SourceAddress = 0x00080000;
    const uint DestAddress = 0x00080100;
    const long Step = 8;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-blitter — #164: the register file, the loop, the window and the interrupt");
        Console.WriteLine();

        TheRegisterFile();
        TheGuestPath();
        TheTable();
        TheEndMasks();
        TheSkew();
        TheSuppressedRead();
        TheIncrements();
        TheWindow();
        ThePause();
        TheLineClock();
        TheTimetable();
        TheInterrupt();
        TheHandshake();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "blitter PASS" : $"blitter FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the register file ---------------------------------------------------------------

    static void TheRegisterFile()
    {
        Console.WriteLine("the register file — one storage per register, the counters that are the counters");

        var bench = new Bench().Stop();
        bench.Run(200);

        // the 31 word locations answer what was written, at the addresses the manual prints
        long at = 200;
        bench.Write(0x00, 0x1234, at += Step);       // halftone word 0
        bench.Write(0x1E, 0x5678, at += Step);       // halftone word 15
        bench.Write(0x20, 0x0004, at += Step);       // source X increment
        bench.Write(0x22, 0xFFFE, at += Step);       // source Y increment, −2
        bench.Write(0x28, 0x0F0F, at += Step);       // end mask 1
        bench.Write(0x2A, 0x3333, at += Step);       // end mask 2
        bench.Write(0x2C, 0xF0F0, at += Step);       // end mask 3
        bench.Write(0x2E, 0x0006, at += Step);       // destination X increment
        bench.Write(0x30, 0x0008, at += Step);       // destination Y increment
        bench.Write(0x3A, 0x0309, at += Step);       // HOP 3 in bits 9–8, LOP 9 in bits 3–0
        bench.Write(0x3C, 0x2385, at += Step);       // SMUDGE and line 3 | FXSR and SKEW 5

        var reads = new List<string>();
        var expected = new (int Offset, ushort Value)[]
        {
            (0x00, 0x1234), (0x1E, 0x5678), (0x20, 0x0004), (0x22, 0xFFFE),
            (0x28, 0x0F0F), (0x2A, 0x3333), (0x2C, 0xF0F0), (0x2E, 0x0006), (0x30, 0x0008),
            (0x3A, 0x0309),
        };

        int wrong = 0;
        foreach ((int offset, ushort value) in expected)
        {
            ushort answer = bench.Read(offset, at += Step);
            reads.Add($"${offset:X2}={answer:X4}");
            if (answer != value)
            {
                wrong++;
            }
        }

        Check(wrong == 0,
            "thirty-one word locations, one storage each: the registers answer what was written",
            $"{wrong} wrong of {expected.Length} — {string.Join(" ", reads)}");

        // the control word is a byte pair: SMUDGE 5 | line 3, then NFSR 6 | SKEW 5 (bit 7 cleared
        // by this write, so the read is an idle control byte and the skew byte beside it)
        ushort control = bench.Read(0x3C, at += Step);
        Check(control == 0x2385,
            "`$FF8A3C` is one word holding two byte registers — SMUDGE and the line above, FXSR/NFSR/SKEW below",
            $"read ${control:X4}, wanted $2385 (SMUDGE | line 3, then FXSR | SKEW 5)");

        // the strobes are the decode: a byte write to a word register is dropped, because the die's
        // word select needs both (`wrWordSel = !LDSn & !UDSn`)
        at += Step;
        bench.Access(0x28, 0xFFFF, isWrite: true, at, size: 0);
        ushort mask = bench.Read(0x28, at += Step);
        Check(mask == 0x0F0F,
            "a byte write to a word register is dropped — its select needs both strobes",
            $"end mask 1 after a byte write of $FFFF reads ${mask:X4}");

        // …and the four byte fields have latches of their own, written by their own strobe. That is
        // not a convenience: EmuTOS's own struct declares them as `UBYTE` (`include/blitter.h`) and
        // the AES writes `op`, `hop`, `skew` and `status` as bytes on the live path.
        bench.Access(0x3A, 0x0200, isWrite: true, at += Step, size: 0);   // HOP = 2, the even lane
        bench.Access(0x3B, 0x0006, isWrite: true, at += Step, size: 0);   // OP = 6, the odd lane (the
                                                                          // word write above left 9 there)
        bench.Access(0x3D, 0x00C5, isWrite: true, at += Step, size: 0);   // NFSR | SKEW 5
        ushort fields = bench.Read(0x3A, at += Step);
        ushort skewByte = bench.Read(0x3C, at += Step);

        Check(fields == 0x0206 && (skewByte & 0x00FF) == 0x00C5,
            "the four byte fields are byte-addressed: HOP at $3A, OP at $3B, the skew byte at $3D",
            $"$3A reads ${fields:X4} (wanted $0206), the $3C word's low half reads ${skewByte & 0x00FF:X4} (wanted $00C5)");

        // BUSY is set at the end of the control write; the counts read full and the pointers their start
        bench.Poke(SourceAddress, 0xA5A5);
        bench.Poke(DestAddress, 0x5A5A);
        long start = bench.Fixture(at += Step, hop: 0, lop: 0, xCount: 4, yCount: 2, hog: true);
        ushort busy = bench.Read(0x3C, start + 4);
        ushort xCount = bench.Read(0x36, start + 8);
        ushort yCount = bench.Read(0x38, start + 12);
        ushort sourcePointer = bench.Read(0x26, start + 16);

        Check(busy == 0xC000 && xCount == 4 && yCount == 2 && sourcePointer == (ushort)(SourceAddress & 0xFFFE),
            "between the control write and the first access: BUSY 1, the counts full, the pointers at their start",
            $"control ${busy:X4}, X COUNT {xCount}, Y COUNT {yCount}, source pointer ${sourcePointer:X4}");

        // and the guest's own instrument is the byte read: EmuTOS waits with `tas $FF8A3C`
        // (`vdi_raster.c`), so the status byte must answer on the even lane while the blit runs
        ushort status = bench.Access(0x3C, 0, isWrite: false, at: start + 20, size: 0);
        Check((status >> 8) == 0xC0,
            "`tas $FF8A3C`'s byte read answers the live status byte — BUSY 7 and HOG 6, not a dropped access",
            $"the byte read's even lane reads ${status >> 8:X2} (wanted $C0)");

        bench.Run(start + 4_000);

        // no lockout: a mid-blit write to the halftone word changes the pattern the blit is using
        var second = new Bench().Stop();
        second.Run(200);
        second.Poke(SourceAddress, 0xFFFF);
        second.Poke(DestAddress, 0x0000);
        second.Write(0x00, 0xFFFF, 210);             // the pattern: all ones
        long from = second.Fixture(300, hop: 1, lop: 3, xCount: 8, yCount: 1, hog: true);
        second.Write(0x00, 0x0000, from + 40);       // mid-line: the pattern becomes all zeros
        second.Run(from + 4_000);

        ushort firstWord = second.Peek(DestAddress);
        ushort lastWord = second.Peek(DestAddress + 14);
        Check(firstWord == 0xFFFF && lastWord == 0x0000,
            "the halftone RAM is dual-ported: a mid-blit write changes the pattern the blit goes on using",
            $"HOP 1 with the pattern flipped to 0 after the first word writes ${firstWord:X4} then ${lastWord:X4}");

        Console.WriteLine();
    }

    // ---- 1b. the guest's path: the CPU's own bus reaches the register file (#165) -------------

    static void TheGuestPath()
    {
        Console.WriteLine("the guest's path — a 68000 program, through the CPU's bus, reaches the register file (#165)");

        // The flip's witness on the model side: not a direct `Register` call (every row above is one),
        // but a real 68000 program the machine executes. Its four instructions write a word register,
        // the two byte-half fields and a byte register, then read all of them back and store them in
        // RAM; `$FF8A3E` is read inside the window, where the die's last select answers zero and
        // nothing faults. If the decode were still shut, the first `move.w` would take a bus error and
        // the RAM below would stay as it was.
        var bench = new Bench().Program(
            0x33FC, 0x1234, 0x00FF, 0x8A00,    // move.w #$1234,$FF8A00 — halftone word 0
            0x13FC, 0x0025, 0x00FF, 0x8A3B,    // move.b #$25,$FF8A3B   — LOP 5, its own byte strobe
            0x13FC, 0x0005, 0x00FF, 0x8A3C,    // move.b #$05,$FF8A3C   — line 5, BUSY clear
            0x13FC, 0x0085, 0x00FF, 0x8A3D,    // move.b #$85,$FF8A3D   — FXSR | SKEW 5
            0x3039, 0x00FF, 0x8A00,            // move.w $FF8A00,d0
            0x33C0, 0x0004, 0x0200,            // move.w d0,$00040200
            0x3039, 0x00FF, 0x8A3A,            // move.w $FF8A3A,d0     — HOP | LOP
            0x33C0, 0x0004, 0x0202,            // move.w d0,$00040202
            0x3039, 0x00FF, 0x8A3C,            // move.w $FF8A3C,d0     — control | skew byte
            0x33C0, 0x0004, 0x0204,            // move.w d0,$00040204
            0x7000,                            // moveq #0,d0           — a clean high half for the byte read
            0x1039, 0x00FF, 0x8A3D,            // move.b $FF8A3D,d0     — a byte read, answered by the mux
            0x33C0, 0x0004, 0x0206,            // move.w d0,$00040206
            0x1039, 0x00FF, 0x8A3C,            // move.b $FF8A3C,d0     — the even lane: the status byte
            0x33C0, 0x0004, 0x020A,            // move.w d0,$0004020A
            0x3039, 0x00FF, 0x8A3E,            // move.w $FF8A3E,d0     — in the window, not a register
            0x33C0, 0x0004, 0x0208,            // move.w d0,$00040208
            0x4E72, 0x2700);                   // stop #$2700

        bench.Run(20_000);

        ushort halftone = bench.Peek(0x00040200);
        ushort ops = bench.Peek(0x00040202);
        ushort control = bench.Peek(0x00040204);
        ushort skewByte = bench.Peek(0x00040206);
        ushort outside = bench.Peek(0x00040208);
        ushort statusByte = bench.Peek(0x0004020A);
        long faults = bench.Machine.SystemControlUnit.BusFaults;

        Check(halftone == 0x1234,
            "a 68000 `move.w` through the CPU's own bus lands a word register",
            $"$FF8A00 read back ${halftone:X4} through the guest's program, wanted $1234");
        Check(ops == 0x0005,
            "a `move.b` lands the byte field on its own strobe — LOP in the low half of `$FF8A3A`",
            $"$FF8A3A read back ${ops:X4}, wanted $0005 (HOP 0 | LOP 5)");
        Check(control == 0x0585,
            "the status word answers a word read — the line number and the skew byte on their lanes",
            $"$FF8A3C read back ${control:X4}, wanted $0585 (line 5 | FXSR and SKEW 5)");
        Check(skewByte == 0x0085,
            "a byte read is answered by the mux — the guest takes the lane it asked for",
            $"`move.b $FF8A3D` answered ${skewByte:X4}, wanted $0085 in the low lane");
        // The even lane is the status byte (`BUSY`/`HOG`/`SMUDGE`/line), and it is the lane EmuTOS's
        // blitter wait reads: `tas $FF8A3C` / `bmi`. A byte load that answered the odd half instead
        // (the SKEW byte, whose FXSR bit reads as BUSY) loops for ever after any FXSR blit — the
        // Cancel-repaint hang of 2026-12-14. Read here with BUSY clear, line 5: the byte is $05.
        Check(statusByte == 0x0005,
            "a byte read of `$FF8A3C` answers the even lane — the status byte, not the SKEW byte beside it",
            $"`move.b $FF8A3C` answered ${statusByte:X4}, wanted $0005 in the low lane");
        Check(outside == 0x0000 && faults == 0,
            "`$FF8A3E` is inside the window and answers zero — it does not fault",
            $"$FF8A3E read back ${outside:X4} with {faults} bus fault(s) over the whole program");

        Console.WriteLine();
    }

    // ---- 2. the 16 × 4 sweep ----------------------------------------------------------------

    static void TheTable()
    {
        Console.WriteLine("the 16 × 4 sweep — every LOP against every HOP: the value and the access count");

        var bench = new Bench().Stop();
        bench.Run(200);
        long at = 200;
        int wrong = 0;

        for (int lop = 0; lop < 16; lop++)
        {
            for (int hop = 0; hop < 4; hop++)
            {
                ushort source = 0xA5A5;
                ushort destination = 0x3C3C;
                ushort pattern = 0x0F0F;

                bench.Poke(SourceAddress, source);
                bench.Poke(DestAddress, destination);
                bench.Write(0x00, pattern, at += Step);

                long start = bench.Fixture(at += Step, hop, lop, xCount: 1, yCount: 1, hog: true);
                at = start;
                long accessesBefore = bench.Chip.Accesses;
                bench.Run(start + 400);
                at = bench.Machine.Engine.MachineTime;

                long accesses = bench.Chip.Accesses - accessesBefore;
                ushort operand = hop switch
                {
                    0 => 0xFFFF,
                    1 => pattern,
                    2 => source,
                    _ => (ushort)(source & pattern),
                };

                ushort wanted = Rows[lop].Value(operand, destination);
                long wantedAccesses = 1
                                      + (Rows[lop].Source && (hop & 2) != 0 ? 1 : 0)
                                      + (Rows[lop].Destination ? 1 : 0);

                ushort got = bench.Peek(DestAddress);
                bool ok = got == wanted && accesses == wantedAccesses;
                if (!ok)
                {
                    wrong++;
                }

                Check(ok,
                    $"LOP {lop:X} × HOP {hop} — {Rows[lop].Name}",
                    $"value ${got:X4} (wanted ${wanted:X4}), {accesses} access(es) (wanted {wantedAccesses})");
            }
        }

        Check(wrong == 0,
            "the sixteen rows' declared flags reproduce Hatari's `blitter.c:697` row for row — the read set is the table's",
            $"{wrong} row(s) disagreed of 64");

        Console.WriteLine();
    }

    // ---- 3. the end masks --------------------------------------------------------------------

    static void TheEndMasks()
    {
        Console.WriteLine("the end masks — by position in the line, merged `(op & mask) | (dest & ~mask)`");

        var bench = new Bench().Stop();
        bench.Run(200);

        bench.Poke(DestAddress, 0x1111);
        bench.Poke(DestAddress + 2, 0x2222);
        bench.Poke(DestAddress + 4, 0x3333);

        long at = 200;
        long start = bench.Fixture(at, hop: 0, lop: 0, xCount: 3, yCount: 1, hog: true,
            maskFirst: 0x0F0F, maskMiddle: 0xFFFF, maskLast: 0xF0F0);
        long accessesBefore = bench.Chip.Accesses;
        bench.Run(start + 800);

        ushort first = bench.Peek(DestAddress);
        ushort middle = bench.Peek(DestAddress + 2);
        ushort last = bench.Peek(DestAddress + 4);
        long accesses = bench.Chip.Accesses - accessesBefore;

        Check(first == 0x1010 && middle == 0x0000 && last == 0x0303,
            "a three-word line takes mask 1, then mask 2, then mask 3 — the merge keeps the masked-out bits",
            $"${first:X4} ${middle:X4} ${last:X4}, wanted $1010 $0000 $0303");

        Check(accesses == 5,
            "a mask that is not `$FFFF` costs a destination read — the middle word's `$FFFF` costs none",
            $"{accesses} access(es) for 3 words: two masks read the destination, the `$FFFF` one does not "
            + "(LOP 0 names neither operand)");

        // a single-word line: the first write is the only write, so mask 1 applies
        bench.Poke(DestAddress, 0x1111);
        bench.Fixture(at += 1_000, hop: 0, lop: 0, xCount: 1, yCount: 1, hog: true,
            maskFirst: 0x0F0F, maskMiddle: 0x0000, maskLast: 0xF0F0);
        bench.Run(bench.Machine.Engine.MachineTime + 400);

        ushort single = bench.Peek(DestAddress);
        Check(single == 0x1010,
            "`X COUNT = 1` makes the first write the only one, so mask 1 is the mask (`design/blitter.md` §4)",
            $"${single:X4}, wanted $1010 — mask 2 and mask 3 were $0000/$F0F0 and neither was used");

        Console.WriteLine();
    }

    // ---- 4. the skew -------------------------------------------------------------------------

    static void TheSkew()
    {
        Console.WriteLine("the skew — a 32-bit remainder, SKEW 0–15, and `FXSR`'s repeated first read");

        var bench = new Bench().Stop();
        bench.Run(200);

        // two words, SKEW 4, no FXSR: the operand is the 32-bit {previous, this} window shifted right
        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        long at = 200;
        long start = bench.Fixture(at, hop: 2, lop: 3, xCount: 2, yCount: 1, skew: 4, hog: true);
        bench.Run(start + 600);

        ushort[] wanted = SkewedWords([0x1234, 0x5678], increment: 2, skew: 4);
        ushort got0 = bench.Peek(DestAddress);
        ushort got1 = bench.Peek(DestAddress + 2);

        Check(got0 == wanted[0] && got1 == wanted[1],
            "SKEW 4 without `FXSR`: the operand is the remainder's high word shifted into the line",
            $"${got0:X4} ${got1:X4}, wanted ${wanted[0]:X4} ${wanted[1]:X4}");

        // the same line with FXSR: the first read repeats, so the remainder is primed with the line's
        // own word and the source pointer advances twice (Hatari `blitter.c:736`)
        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        long fxsrStart = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            fxsr: true, hog: true);
        long before = bench.Chip.SourceReads;
        bench.Run(fxsrStart + 600);

        ushort primed = bench.Peek(DestAddress);
        long reads = bench.Chip.SourceReads - before;
        ushort pointer = bench.Read(0x26, bench.Machine.Engine.MachineTime);

        Check(primed == 0x4567 && reads == 2 && pointer == (ushort)((SourceAddress + 4) & 0xFFFE),
            "`FXSR` repeats the line's first source read — the remainder is primed and the pointer pays for it",
            $"value ${primed:X4} (wanted $4567), {reads} source read(s), the pointer at ${pointer:X4}");

        // `FXSR`'s extra read steps by **X**, never by the line's Y (the RTL's `isX`, Hatari
        // `blitter.c:736`'s "always increment src_addr after doing the FXSR") — the row above cannot
        // see the difference because its X and Y increments are both 2. With X 2 and Y 6 the extra
        // read leaves the pointer on the line's second word ($5678); a Y step lands on a word the
        // line never names, and #686's 8 px screen shift (X −2, Y −8, skew 8) came out as a dotted
        // band for exactly this. The line is one word; the normal read takes the line's Y (+6).
        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        bench.Poke(SourceAddress + 6, 0xAAAA);
        long xyStart = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            fxsr: true, hog: true, sourceX: 2, sourceY: 6);
        bench.Run(xyStart + 600);

        ushort xyValue = bench.Peek(DestAddress);
        ushort xyPointer = bench.Read(0x26, bench.Machine.Engine.MachineTime);

        Check(xyValue == 0x4567 && xyPointer == (ushort)((SourceAddress + 8) & 0xFFFE),
            "`FXSR`'s extra read steps by the X increment, not the line's Y — X 2, Y 6 reads the line's two words",
            $"value ${xyValue:X4} (wanted $4567), the pointer at ${xyPointer:X4} (wanted ${(ushort)((SourceAddress + 8) & 0xFFFE):X4})");

        // the same in the direction the VDI's overlapping shift uses: X −2, Y −8, skew 8, source
        // walking down. The extra read takes the line's first word and the X step lands on the next
        // one down, then the second word, and only the line's last read takes the Y step.
        bench.Poke(SourceAddress - 2, 0x9ABC);
        bench.Poke(SourceAddress, 0x5678);
        bench.Poke(SourceAddress + 2, 0x1234);
        bench.Poke(SourceAddress - 8, 0xAAAA);   // where a Y step on the extra read would land (X −2 then −8)
        long revStart = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 2, yCount: 1, skew: 8,
            fxsr: true, hog: true, sourceX: -2, sourceY: -8, source: SourceAddress + 2);
        bench.Run(revStart + 600);

        ushort revValue = bench.Peek(DestAddress);
        ushort revNext = bench.Peek(DestAddress + 2);
        ushort revPointer = bench.Read(0x26, bench.Machine.Engine.MachineTime);

        Check(revValue == 0x7812 && revNext == 0xBC56 && revPointer == (ushort)((SourceAddress - 10) & 0xFFFE),
            "a reversed `FXSR` line reads down the words: X −2 on the extra read, the line's Y −8 only at the end",
            $"${revValue:X4} ${revNext:X4} (wanted $7812 $BC56), the pointer at ${revPointer:X4} (wanted ${(ushort)((SourceAddress - 10) & 0xFFFE):X4})");

        // B11: on a fill the operation reads no source, so `FXSR` buys nothing — the study's
        // "even when it is not needed" is the sentence both implementations and the manual correct
        bench.Poke(DestAddress, 0x0000);
        long fillStart = bench.Fixture(at += 1_000, hop: 0, lop: 0x0F, xCount: 4, yCount: 1, skew: 15,
            fxsr: true, hog: true);
        long fillBefore = bench.Chip.SourceReads;
        long fillAccessesBefore = bench.Chip.Accesses;
        bench.Run(fillStart + 800);

        long fillReads = bench.Chip.SourceReads - fillBefore;
        long fillAccesses = bench.Chip.Accesses - fillAccessesBefore;
        ushort filled = bench.Peek(DestAddress + 6);

        Check(fillReads == 0 && fillAccesses == 4 && filled == 0xFFFF,
            "`FXSR` on a fill performs no source read at all — gated on the operation reading the source (B11)",
            $"{fillReads} source read(s), {fillAccesses} access(es) for 4 words, last word ${filled:X4}");

        Console.WriteLine();
    }

    // ---- 5. `NFSR` ---------------------------------------------------------------------------

    static void TheSuppressedRead()
    {
        Console.WriteLine("the suppressed read — `NFSR` trades the line's last source read for a destination read");

        var bench = new Bench().Stop();
        bench.Run(200);

        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);

        long at = 200;
        long plain = bench.Fixture(at, hop: 2, lop: 3, xCount: 2, yCount: 1, hog: true);
        long sourceBefore = bench.Chip.SourceReads;
        long destBefore = bench.Chip.DestinationReads;
        bench.Run(plain + 600);

        long plainSource = bench.Chip.SourceReads - sourceBefore;
        long plainDest = bench.Chip.DestinationReads - destBefore;
        ushort plainLast = bench.Peek(DestAddress + 2);

        Check(plainSource == 2 && plainDest == 0 && plainLast == 0x5678,
            "without `NFSR` a two-word line reads the source twice and the destination never",
            $"{plainSource} source read(s), {plainDest} destination read(s), last word ${plainLast:X4}");

        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        long nfsr = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 2, yCount: 1, nfsr: true, hog: true);
        long nfsrSourceBefore = bench.Chip.SourceReads;
        long nfsrDestBefore = bench.Chip.DestinationReads;
        long nfsrAccessesBefore = bench.Chip.Accesses;
        bench.Run(nfsr + 600);

        long nfsrSource = bench.Chip.SourceReads - nfsrSourceBefore;
        long nfsrDest = bench.Chip.DestinationReads - nfsrDestBefore;
        long nfsrAccesses = bench.Chip.Accesses - nfsrAccessesBefore;

        Check(nfsrSource == 1 && nfsrDest == 1 && nfsrAccesses == 4,
            "`NFSR` suppresses the line's last source read and forces that word's destination read instead",
            $"{nfsrSource} source read(s), {nfsrDest} destination read(s), {nfsrAccesses} access(es) — "
            + "the manual's exchange, and the count that stays at two a word");

        // ---- the suppressed word's *operand* — the corner no row graded before #262 --------------
        // A three-word line with `NFSR` reads two source words and writes three, and the third write
        // takes the window the *suppressed word's own shift* leaves: the RTL moves the shifter at
        // `nfsrCycle` (`bltActive & writeCycle & Nfsr & XC1`) and fills the half a read would have
        // filled from the bus latch, so the word is not a repeat of the one before it. The
        // expectation below is that arithmetic written out, not a value read off the model:
        //
        //   reversed, SKEW 4, source words D C B A read in that order, two a line, LOP 7 (the
        //   destination is read, so the latch holds each word's own destination):
        //     window 1 = (D << 16) >> 4                    line 1's first write,  mask $F000
        //     window 2 = ((C << 16) | D) >> 4              line 1's second write, mask $FFFF
        //     window 3 = ((dest << 16) | (rem >> 16)) >> 4 line 1's third write,  mask $0FFF
        //     … and the same on line 2 with B, A and its own third word
        //
        // with the destination's third word poked to $1234 so the latch is distinguishable from a
        // zero fill and from a repeat of the last read. #262 is what it costs when the shift is not
        // there: the AES's icon, drawn through U101, one `SKEW` wide of its cell.
        bench.Poke(SourceAddress, 0x1111);          // A
        bench.Poke(SourceAddress + 2, 0x2222);      // B
        bench.Poke(SourceAddress + 4, 0x3333);      // C
        bench.Poke(SourceAddress + 6, 0x4444);      // D

        // the remainder is the chip's own state and power-up is its only reset (`skewRegs`), so the
        // row primes it with one read of a zero word: the windows below are then the arithmetic above
        // and nothing of the previous transfer's
        bench.Poke(SourceAddress + 8, 0x0000);
        long prime = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            hog: true, source: SourceAddress + 8, sourceX: -2, sourceY: -2);
        bench.Run(prime + 600);

        bench.Poke(DestAddress, 0x0000);
        bench.Poke(DestAddress + 2, 0x0000);
        bench.Poke(DestAddress + 4, 0x1234);        // line 1's third word, the latch's witness
        bench.Poke(DestAddress + 10, 0x0000);
        bench.Poke(DestAddress + 12, 0x0000);
        bench.Poke(DestAddress + 14, 0x0000);

        long wide = bench.Fixture(at += 1_000, hop: 2, lop: 7, xCount: 3, yCount: 2, skew: 4,
            nfsr: true, hog: true, source: SourceAddress + 6, sourceX: -2, sourceY: -2,
            maskFirst: 0xF000, maskMiddle: 0xFFFF, maskLast: 0x0FFF, destX: 2, destY: 6);
        long wideBefore = bench.Chip.SourceReads;
        bench.Run(wide + 1_200);

        ushort[] written =
        [
            bench.Peek(DestAddress), bench.Peek(DestAddress + 2), bench.Peek(DestAddress + 4),
            bench.Peek(DestAddress + 10), bench.Peek(DestAddress + 12), bench.Peek(DestAddress + 14),
        ];
        ushort[] wantedShapes = [0x4000, 0x3444, 0x1337, 0x2000, 0x1222, 0x0111];
        long wideReads = bench.Chip.SourceReads - wideBefore;

        Check(written.AsSpan().SequenceEqual(wantedShapes),
            "`NFSR`'s suppressed word moves the shifter and takes the bus latch — the line's last word is not a repeat of the one before (#262)",
            "written " + string.Join(" ", written.Select(v => $"${v:X4}")) + ", wanted "
            + string.Join(" ", wantedShapes.Select(v => $"${v:X4}")));

        Check(wideReads == 4,
            "and its lines still pay two source reads of three words — the suppression is the read, not the write",
            $"{wideReads} source read(s) for 2 lines x 3 words");

        // ---- `NFSR`'s corner at `x_count == 1` — Hatari's "special 'weird' case" ---------------
        // The owner's ruling of 2026-12-28: where the record is silent (`SKEW ≠ 0` on this corner,
        // Q1 and Q2 of #283) the model follows Hatari's `Blitter_ProcessWord`; the `SKEW 0` cells
        // are Zietz's hardware capture (`hatari/tests/blitter/blitemu.c` + `test_out.txt`), which
        // Hatari's corner reproduces. The gate is the register's `x_count == 1`: the last word of a
        // longer line (whose source read was suppressed because `x_count == 2` set Hatari's
        // internal flag) and the only word of a one-word line (where the source read still
        // happens, the flag never being set). At that word `SourceShift(); SourceFetch(true)` runs
        // before the LOP and again after the write (`blitter.c:762-766`, `:782-786`), each time
        // filling from `bus_word` — the last bus word, the destination read when there is one, the
        // source read otherwise — with no bus read.
        bench.Poke(SourceAddress, 0x1111);          // forward line 1
        bench.Poke(SourceAddress + 2, 0x2222);
        bench.Poke(SourceAddress + 4, 0x3333);
        bench.Poke(DestAddress, 0xFFFF);
        bench.Poke(DestAddress + 2, 0xFFFF);
        bench.Poke(DestAddress + 4, 0xFFFF);

        long fwdStart = bench.Fixture(at += 1_000, hop: 2, lop: 1, xCount: 1, yCount: 3, nfsr: true, hog: true);
        long fwdSrcBefore = bench.Chip.SourceReads;
        long fwdDstBefore = bench.Chip.DestinationReads;
        long fwdWriteBefore = bench.Chip.Writes;
        bench.Run(fwdStart + 1_200);

        ushort[] fwdDest = [bench.Peek(DestAddress), bench.Peek(DestAddress + 2), bench.Peek(DestAddress + 4)];
        long fwdSrc = bench.Chip.SourceReads - fwdSrcBefore;
        long fwdDst = bench.Chip.DestinationReads - fwdDstBefore;
        long fwdWrites = bench.Chip.Writes - fwdWriteBefore;

        Check(fwdDest.AsSpan().SequenceEqual(new ushort[] { 0xFFFF, 0xFFFF, 0xFFFF })
              && fwdSrc == 3 && fwdDst == 3 && fwdWrites == 3,
            "a one-word line with `NFSR`, forward and `SKEW 0`: the corner writes the latch's own word — the destination stays `$FFFF` (blitemu.c's OP 1 cell)",
            $"written ${fwdDest[0]:X4} ${fwdDest[1]:X4} ${fwdDest[2]:X4} (wanted $FFFF $FFFF $FFFF), "
            + $"{fwdSrc} source read(s), {fwdDst} destination read(s), {fwdWrites} write(s) — the read is not suppressed on a one-word line");

        // reversed: the same corner's other hardware cell — the source words come out (blitemu.c
        // reversed + NFSR wrote 63, 62, ..., 55, the line's words in the reversed order)
        bench.Poke(DestAddress, 0xFFFF);
        bench.Poke(DestAddress + 2, 0xFFFF);
        bench.Poke(DestAddress + 4, 0xFFFF);
        bench.Poke(DestAddress + 6, 0xFFFF);

        long revStart = bench.Fixture(at += 1_000, hop: 2, lop: 1, xCount: 1, yCount: 3, nfsr: true, hog: true,
            source: SourceAddress + 4, sourceX: -2, sourceY: -2,
            dest: DestAddress + 4, destX: -2, destY: -2);
        bench.Run(revStart + 1_200);

        ushort[] revDest = [bench.Peek(DestAddress + 4), bench.Peek(DestAddress + 2), bench.Peek(DestAddress)];

        Check(revDest.AsSpan().SequenceEqual(new ushort[] { 0x3333, 0x2222, 0x1111 }),
            "a one-word line with `NFSR`, reversed and `SKEW 0`: the source words come out — blitemu.c's reversed cell",
            "written " + string.Join(" ", revDest.Select(v => $"${v:X4}")) + ", wanted $3333 $2222 $1111");

        // with OP 3 (`S`) there is no destination read, so the last bus word is the source read
        // itself: the latch carries the source word (blitemu.c's OP 3 forward + NFSR row)
        bench.Poke(DestAddress, 0x0000);
        bench.Poke(DestAddress + 2, 0x0000);
        bench.Poke(DestAddress + 4, 0x0000);

        long op3Start = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 3, nfsr: true, hog: true);
        long op3DstBefore = bench.Chip.DestinationReads;
        bench.Run(op3Start + 1_200);

        ushort[] op3Dest = [bench.Peek(DestAddress), bench.Peek(DestAddress + 2), bench.Peek(DestAddress + 4)];
        long op3Dst = bench.Chip.DestinationReads - op3DstBefore;

        Check(op3Dest.AsSpan().SequenceEqual(new ushort[] { 0x1111, 0x2222, 0x3333 }) && op3Dst == 0,
            "a one-word line with `NFSR`, forward and `SKEW 0`, OP 3: the bus word is the source read — blitemu.c's `S` cell",
            "written " + string.Join(" ", op3Dest.Select(v => $"${v:X4}")) + $", wanted $1111 $2222 $3333, {op3Dst} destination read(s)");

        // ---- `SKEW ≠ 0` on the one-word line: Hatari's fill is the last bus word -----------------
        // Primed by one zero read (the remainder is the chip's own state, power-up its only reset).
        // forward, SKEW 4, X COUNT 1, OP 1, two lines: the destination read is the last bus word
        // before the LOP, so the window is `(W << 12) | (D >> 4)` and the merge `S & D`:
        //     line 1  W=$1234 D=$ABCD  ->  window $4ABC, written $0A8C
        //     line 2  W=$5678 D=$1357  ->  window $8135, written $0115
        bench.Poke(SourceAddress + 8, 0x0000);
        long hatariPrime = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            hog: true, source: SourceAddress + 8, sourceX: -2, sourceY: -2);
        bench.Run(hatariPrime + 600);

        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        bench.Poke(DestAddress, 0xABCD);
        bench.Poke(DestAddress + 2, 0x1357);

        long latched = bench.Fixture(at += 1_000, hop: 2, lop: 1, xCount: 1, yCount: 2, skew: 4,
            nfsr: true, hog: true);
        bench.Run(latched + 1_200);

        ushort[] latchedWords = [bench.Peek(DestAddress), bench.Peek(DestAddress + 2)];

        Check(latchedWords.AsSpan().SequenceEqual(new ushort[] { 0x0A8C, 0x0115 }),
            "a one-word line with `NFSR` and `SKEW 4`: Hatari's pre-LOP shift fills from the last bus word — the destination read",
            "written " + string.Join(" ", latchedWords.Select(v => $"${v:X4}")) + ", wanted $0A8C $0115");

        // the same with OP 3: no destination read, the bus word is the source read, and the window
        // is the word in both halves of the remainder — `(W << 12) | (W >> 4)`
        bench.Poke(SourceAddress + 8, 0x0000);
        long hatariPrime2 = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            hog: true, source: SourceAddress + 8, sourceX: -2, sourceY: -2);
        bench.Run(hatariPrime2 + 600);

        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        bench.Poke(DestAddress, 0x0000);
        bench.Poke(DestAddress + 2, 0x0000);

        long self = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 2, skew: 4,
            nfsr: true, hog: true);
        bench.Run(self + 1_200);

        ushort[] selfWords = [bench.Peek(DestAddress), bench.Peek(DestAddress + 2)];

        Check(selfWords.AsSpan().SequenceEqual(new ushort[] { 0x4123, 0x8567 }),
            "and with no destination read the bus word is the source read: `(W << 12) | (W >> 4)`",
            "written " + string.Join(" ", selfWords.Select(v => $"${v:X4}")) + ", wanted $4123 $8567");

        // Hatari's second shift, after the write (`blitter.c:782-786`), is invisible inside a
        // one-word-line transfer (the next line's pre-LOP fill overwrites it) but stays in the
        // remainder for the next transfer: `$1234` at SKEW 4 writes `$4123`, the post-write shift
        // leaves `$12344123`, and an unmasked line reading `$00F0` next writes `$300F` — `$400F`
        // without the second shift.
        bench.Poke(SourceAddress + 8, 0x0000);
        long secondPrime = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            hog: true, source: SourceAddress + 8, sourceX: -2, sourceY: -2);
        bench.Run(secondPrime + 600);

        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x00F0);
        bench.Poke(DestAddress, 0x0000);
        bench.Poke(DestAddress + 2, 0x0000);

        long firstHalf = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            nfsr: true, hog: true);
        bench.Run(firstHalf + 600);
        long secondHalf = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 1, yCount: 1, skew: 4,
            hog: true, source: SourceAddress + 2, dest: DestAddress + 2);
        bench.Run(secondHalf + 600);

        ushort firstWord = bench.Peek(DestAddress);
        ushort nextWord = bench.Peek(DestAddress + 2);

        Check(firstWord == 0x4123 && nextWord == 0x300F,
            "Hatari's second shift, after the write, is the remainder the next transfer reads — `$300F`, not `$400F`",
            $"the `NFSR` line wrote ${firstWord:X4} (wanted $4123), the next transfer wrote ${nextWord:X4} (wanted $300F; without the second shift it is $400F)");

        Console.WriteLine();
    }

    // ---- 6. the increments --------------------------------------------------------------------

    static void TheIncrements()
    {
        Console.WriteLine("the increments — negative, zero, and in place (source == destination)");

        var bench = new Bench().Stop();
        bench.Run(200);
        long at = 200;

        // negative: the words come back down the address space and the remainder fills the high half
        bench.Poke(SourceAddress, 0x1234);
        bench.Poke(SourceAddress + 2, 0x5678);
        long reversed = bench.Fixture(at, hop: 2, lop: 3, xCount: 2, yCount: 1, hog: true,
            sourceX: -2, sourceY: 2, source: SourceAddress + 2);
        bench.Run(reversed + 600);

        ushort[] wanted = SkewedWords([0x5678, 0x1234], increment: -2, skew: 0);
        ushort down0 = bench.Peek(DestAddress);
        ushort down1 = bench.Peek(DestAddress + 2);

        Check(down0 == wanted[0] && down1 == wanted[1],
            "a negative source X increment walks the words down, and the remainder fills the high half",
            $"${down0:X4} ${down1:X4}, wanted ${wanted[0]:X4} ${wanted[1]:X4}");

        // zero: the pointer does not move, so every word reads the same source word
        bench.Poke(SourceAddress, 0x7777);
        long zero = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 2, yCount: 1, hog: true,
            sourceX: 0, sourceY: 0);
        bench.Run(zero + 600);

        ushort still0 = bench.Peek(DestAddress);
        ushort still1 = bench.Peek(DestAddress + 2);
        Check(still0 == 0x7777 && still1 == 0x7777,
            "a zero increment holds the pointer — every word reads the same one (the common case)",
            $"${still0:X4} ${still1:X4}");

        // the line's end is a Y increment, and it **replaces** the last X one (the RTL's `isX`), so the
        // Y increments carry the wrap: two words a line from `$080000` to `$080040` is `$3E`, not `$40`
        bench.Poke(SourceAddress, 0x1111);
        bench.Poke(SourceAddress + 2, 0x2222);
        bench.Poke(SourceAddress + 0x40, 0x3333);
        bench.Poke(SourceAddress + 0x42, 0x4444);
        long lines = bench.Fixture(at += 1_000, hop: 2, lop: 3, xCount: 2, yCount: 2, hog: true,
            sourceX: 2, sourceY: 0x3E, destX: 2, destY: 0x7E,
            source: SourceAddress, dest: DestAddress);
        bench.Run(lines + 1_000);

        ushort line0 = bench.Peek(DestAddress);
        ushort line1 = bench.Peek(DestAddress + 2);
        ushort next0 = bench.Peek(DestAddress + 0x80);
        ushort next1 = bench.Peek(DestAddress + 0x82);

        Check(line0 == 0x1111 && line1 == 0x2222 && next0 == 0x3333 && next1 == 0x4444,
            "a line's last access steps by Y in place of X, on both pointers — the wrap is the guest's increment",
            $"${line0:X4} ${line1:X4} at $080100/$02 and ${next0:X4} ${next1:X4} at $080180/$82");

        // in place: the read is part of the same word, so the XOR of the source with itself is 0
        bench.Poke(SourceAddress, 0xBEEF);
        long inPlace = bench.Fixture(at += 1_000, hop: 2, lop: 6, xCount: 1, yCount: 1, hog: true,
            source: SourceAddress, dest: SourceAddress);
        long inPlaceBefore = bench.Chip.Accesses;
        bench.Run(inPlace + 600);

        ushort inPlaceValue = bench.Peek(SourceAddress);
        long inPlaceAccesses = bench.Chip.Accesses - inPlaceBefore;

        Check(inPlaceValue == 0x0000 && inPlaceAccesses == 3,
            "in place, the destination read is part of the same word: `S ⊕ D` with `S == D` writes zero",
            $"${inPlaceValue:X4} after {inPlaceAccesses} access(es) — one source read, one destination read, one write");

        Console.WriteLine();
    }

    // ---- 7. the window ------------------------------------------------------------------------

    static void TheWindow()
    {
        Console.WriteLine("the window — 64 counted `AS` edges, and a CPU access inside the latency makes it 63");

        // a hundred-word fill in shared mode: the window ends long before the transfer does
        var clean = new Bench().Stop();
        clean.Run(200);
        long cleanStart = clean.Fixture(300, hop: 0, lop: 0, xCount: 1, yCount: 100, hog: false);
        clean.Run(cleanStart + (64 * Blitter.AccessTicks) + 600);

        Check(clean.Chip.Accesses == 64 && clean.Chip.Yields == 1 && clean.Chip.Busy,
            "a shared-mode window is 64 accesses, then the chip gives the bus back and waits",
            $"{clean.Chip.Accesses} access(es), {clean.Chip.Yields} yield(s), counter {clean.Chip.AsEdges}, "
            + $"still busy {clean.Chip.Busy}");

        // the same transfer with one bus access inside the four-clock start latency: the counter
        // starts at `BUSY`, so the CPU's edge is one of the blitter's own
        var loaded = new Bench().Stop();
        loaded.Run(200);
        long loadedStart = loaded.Fixture(300, hop: 0, lop: 0, xCount: 1, yCount: 100, hog: false);

        var scripted = new ScriptedCycle(loaded.Machine.Engine, 40, SourceAddress + 0x40, loadedStart + 8);
        loaded.Machine.Engine.Add(scripted);
        scripted.Launch();
        loaded.Run(loadedStart + (64 * Blitter.AccessTicks) + 600);

        Check(loaded.Chip.Accesses == 63 && loaded.Chip.Yields == 1,
            "a CPU access inside the 4-clock latency is counted as the blitter's — 63 data accesses (B1)",
            $"{loaded.Chip.Accesses} access(es) with the scripted edge at +8, {loaded.Chip.Yields} yield(s)");

        Console.WriteLine();
    }

    // ---- 8. the pause -------------------------------------------------------------------------

    static void ThePause()
    {
        Console.WriteLine("the pause — `BUSY` 0 mid-word, then 1: the same word continues, no second read");

        var bench = new Bench().Stop();
        bench.Run(200);

        bench.Poke(SourceAddress, 0x0F0F);
        bench.Poke(DestAddress, 0x00FF);

        // three accesses a word: a source read, a destination read (the mask) and the write
        long start = bench.Fixture(300, hop: 2, lop: 3, xCount: 1, yCount: 1, hog: true,
            maskFirst: 0x00FF);
        bench.Write(0x3C, 0x0000, start + 40);            // between the source read and the write

        ushort paused = bench.Read(0x3C, start + 60);
        ushort pointer = bench.Read(0x26, start + 64);
        long readsAtPause = bench.Chip.SourceReads;

        Check((paused >> 8) == 0x0000 && pointer == (ushort)((SourceAddress + 2) & 0xFFFE) && readsAtPause == 1
              && bench.Chip.Accesses == 1,
            "written 0 mid-word the transfer stops with its state in place: one access done, the source stepped",
            $"control ${paused:X4} (BUSY clear), pointer ${pointer:X4}, {readsAtPause} source read(s), "
            + $"{bench.Chip.Accesses} access(es)");

        bench.Write(0x3C, 0xC000, start + 200);           // RESUME: BUSY 1, HOG still set
        bench.Run(start + 1_000);

        ushort value = bench.Peek(DestAddress);
        long reads = bench.Chip.SourceReads;
        long accesses = bench.Chip.Accesses;

        // LOP 3 (S) masked with $00FF: (0x0F0F & 0x00FF) | (0x00FF & 0xFF00) = 0x000F
        Check(value == 0x000F && reads == 1 && accesses == 3 && !bench.Chip.Busy,
            "resumed, the word continues from where it stopped — the source is not read a second time",
            $"value ${value:X4} (wanted $000F), {reads} source read(s), {accesses} access(es) in all");

        Console.WriteLine();
    }

    // ---- 9. the line's clock ------------------------------------------------------------------

    static void TheLineClock()
    {
        Console.WriteLine("the line clock — sixteen words: 64 clocks filled, 128 copied, 192 masked");

        var bench = new Bench().Stop();
        bench.Run(200);
        bench.Poke(SourceAddress, 0x5555);
        long at = 200;

        (long Clocks, long Accesses) Measure(int hop, int lop, ushort mask)
        {
            for (int word = 0; word < 16; word++)
            {
                bench.Poke(DestAddress + (uint)(word * 2), 0x0000);
            }

            long start = bench.Fixture(at += 1_000, hop, lop, xCount: 16, yCount: 1, hog: true,
                maskFirst: mask, maskMiddle: mask, maskLast: mask);
            long accessesBefore = bench.Chip.Accesses;
            bench.Run(start + 1_000);

            long ticks = bench.Chip.LastAccessAt + Blitter.AccessTicks - bench.Chip.FirstAccessAt;
            return (ticks / Blitter.ClocksPerAccess, bench.Chip.Accesses - accessesBefore);
        }

        (long fillClocks, long fillAccesses) = Measure(hop: 0, lop: 0, mask: 0xFFFF);
        (long copyClocks, long copyAccesses) = Measure(hop: 2, lop: 3, mask: 0xFFFF);
        (long maskedClocks, long maskedAccesses) = Measure(hop: 2, lop: 3, mask: 0x00FF);

        Check(fillClocks == 64 && copyClocks == 128 && maskedClocks == 192,
            "a 16-word line is 64 clocks when nothing is read, 128 with one operand, 192 with both",
            $"{fillClocks}/{copyClocks}/{maskedClocks} clocks from {fillAccesses}/{copyAccesses}/{maskedAccesses} accesses");

        Check(fillAccesses == 16 && copyAccesses == 32 && maskedAccesses == 48,
            "the accesses are 1/2/3 a word — the design's per-word cost, counted by the loop itself",
            $"{fillAccesses} / {copyAccesses} / {maskedAccesses} accesses for sixteen words");

        Console.WriteLine();
    }

    // ---- 10. the full-screen timetable --------------------------------------------------------

    static void TheTimetable()
    {
        Console.WriteLine("the timetable — a 320 × 200 × 4 screen is 16 000 words: 8 / 16 / 24 ms");

        // the design's own arithmetic, recomputed here and not asked of the model
        const int Words = 20 * 800;
        Check(Words == 16_000, "a full screen is 20 words a line × 800 lines × one plane-run", $"{Words} words");

        (long Span, long Accesses, long Writes, long Records) Run(long at, int hop, int lop, ushort mask, bool hog)
        {
            var bench = new Bench().Stop();
            bench.Run(at);
            bench.Poke(SourceAddress, 0xAAAA);
            long start = bench.Fixture(at + 100, hop, lop, xCount: 20, yCount: 800, hog: hog,
                maskFirst: mask, maskMiddle: mask, maskLast: mask,
                source: SourceAddress, dest: DestAddress + 0x10000);
            bench.Run(start + 3_000_000);

            // the whole stream, not the ring's tail: `Overwritten` counts what retention pushed out
            long records = 0;
            foreach (Channel net in new[] { Wires.Br, Wires.Bg, Wires.Bgack })
            {
                ValueLog log = bench.Machine.Engine.Log(net);
                records += log.Overwritten + log.Count;
            }

            return (bench.Chip.CompletedAt - start, bench.Chip.Accesses, bench.Chip.Writes, records);
        }

        (long fillSpan, long fillAccesses, long fillWrites, long fillRecords) =
            Run(200, hop: 0, lop: 0, mask: 0xFFFF, hog: true);
        (long copySpan, long copyAccesses, _, long copyRecords) = Run(2_000, hop: 2, lop: 3, mask: 0xFFFF, hog: true);
        (long maskedSpan, long maskedAccesses, _, _) = Run(2_000, hop: 2, lop: 3, mask: 0x00FF, hog: true);

        // the accesses at four clocks each, plus the acquisition: a request 4 clocks after the write
        // and the acknowledge 4 clocks after the grant — 32 ticks, an interval and not a deadline
        long acquisition = 2L * Blitter.AccessTicks;

        Check(Words * 1 * Blitter.AccessTicks == 8 * 32_000
              && Words * 2 * Blitter.AccessTicks == 16 * 32_000
              && Words * 3 * Blitter.AccessTicks == 24 * 32_000,
            "the design's timetable is the per-word cost times the geometry: 8 / 16 / 24 ms",
            $"16 000 × 1/2/3 accesses × 16 ticks = {Words * 1 * 16 / 32_000.0:0.0} / "
            + $"{Words * 2 * 16 / 32_000.0:0.0} / {Words * 3 * 16 / 32_000.0:0.0} ms");

        Check(fillSpan == (Words * 1 * Blitter.AccessTicks) + acquisition
              && copySpan == (Words * 2 * Blitter.AccessTicks) + acquisition
              && maskedSpan == (Words * 3 * Blitter.AccessTicks) + acquisition,
            "in HOG a full-screen blit is its accesses plus the acquisition, and nothing else",
            $"measured {fillSpan / 32_000.0:0.00} / {copySpan / 32_000.0:0.00} / {maskedSpan / 32_000.0:0.00} ms "
            + $"for {fillAccesses} / {copyAccesses} / {maskedAccesses} accesses ({fillWrites} words filled)");


        // the shared mode: the blitter's 64 accesses then the guest's own 64, so the same screen
        // takes the blitter's time plus the guest's — the manual's "twice as long as in hog mode"
        var shared = new Bench().BusyLoop();
        shared.Run(200);
        shared.Poke(SourceAddress, 0xAAAA);
        long sharedStart = shared.Fixture(300, hop: 2, lop: 3, xCount: 20, yCount: 800, hog: false,
            source: SourceAddress, dest: DestAddress + 0x10000);
        shared.Run(sharedStart + 6_000_000);

        long sharedSpan = shared.Chip.CompletedAt - sharedStart;
        long sharedAccesses = shared.Chip.Accesses;
        long yields = shared.Chip.Yields;

        long sharedRecords = 0;
        foreach (Channel net in new[] { Wires.Br, Wires.Bg, Wires.Bgack })
        {
            ValueLog log = shared.Machine.Engine.Log(net);
            sharedRecords += log.Overwritten + log.Count;      // the whole stream, not the ring's tail
        }

        Check(sharedAccesses == Words * 2 && !shared.Chip.Busy && sharedSpan > copySpan * 2,
            "shared, the same screen needs the guest's own turns: the blitter's 64 accesses, then the guest's",
            $"{sharedAccesses} accesses in {sharedSpan / 32_000.0:0.0} ms against {copySpan / 32_000.0:0.0} ms hogged, "
            + $"{yields} window(s) given back — the manual's nominal 32.0 ms is the guest at four clocks an access, "
            + "and this bench's `move.w`/`bra` loop costs more");

        // The class-1 figure for a running blit: reported, never gated (ADR 0019's consequence — a blit is
        // not idle traffic, so the catalogue's ≈4 734 records a frame is the desktop's *idle* number and
        // G5's row becomes workload-dependent). Hogged, the whole screen is one ownership change; shared,
        // it is one a 64-access window, which is the number the design quotes.
        Console.WriteLine(
            $"   note  the class-1 figure: shared, the copied screen is {sharedRecords} ownership record(s) for "
            + $"{sharedAccesses} accesses = {(double)sharedRecords / sharedAccesses:0.000} a word, six a window; "
            + $"hogged, the same screen is {copyRecords} record(s) — one window, because HOG gates the timeout");

        Console.WriteLine();
    }

    // ---- 11. the interrupt --------------------------------------------------------------------

    static void TheInterrupt()
    {
        Console.WriteLine("the interrupt — `INT` 41 is `BUSY` as a level, and it reaches the MFP's `GPIP3`");

        var bench = new Bench().Stop();
        bench.Run(200);
        bench.Poke(DestAddress, 0x0000);

        long start = bench.Fixture(300, hop: 0, lop: 0, xCount: 4, yCount: 4, hog: true);
        bench.Run(start + 20);

        bool asserted = bench.Chip.Pads.INT;
        int gpip = (bench.Machine.Timers.Gpip >> 3) & 1;

        Check(asserted && gpip == 0,
            "while the transfer runs `INT` is up, and the MFP's `GPIP3` reads 0 — the line is active low",
            $"INT={asserted}, GPIP3={gpip}");

        bench.Run(start + 4_000);

        bool released = bench.Chip.Pads.INT;
        int after = (bench.Machine.Timers.Gpip >> 3) & 1;

        Check(!released && after == 1,
            "when `Y COUNT` expires the level falls — a level and not a completion pulse (`design/blitter.md` §7)",
            $"INT={released}, GPIP3={after}, BUSY={bench.Chip.Busy}");

        Console.WriteLine();
    }

    // ---- 12. the handshake --------------------------------------------------------------------

    static void TheHandshake()
    {
        Console.WriteLine("the handshake — six records a window, the manual's release order, and politeness on `BR`");

        var bench = new Bench().Stop();
        bench.Run(200);
        bench.Poke(DestAddress, 0x0000);

        long start = bench.Fixture(300, hop: 0, lop: 0, xCount: 2, yCount: 1, hog: true);
        bench.Run(start + 800);

        var exchanges = new List<(long Seq, string Name, int Driver, int Level)>();
        foreach ((Channel net, string name) in new[] { (Wires.Br, "BR"), (Wires.Bg, "BG"), (Wires.Bgack, "BGACK") })
        {
            ValueLog log = bench.Machine.Engine.Log(net);
            for (int index = 0; index < log.Count; index++)
            {
                Record record = log[index];
                exchanges.Add((record.Seq, name, record.Driver, record.Value & 1));
            }
        }

        exchanges.Sort((left, right) => left.Seq.CompareTo(right.Seq));
        string order = string.Join(", ", exchanges.Select(entry => $"{entry.Name}={entry.Level}/d{entry.Driver}"));

        // the CPU's machine is `top --R--> left --Δ--> lower-right --Δ--> bottom` and its grant falls
        // when the acknowledge arrives (the `ḠT` circle, ADR 0019 §4.1); the blitter's own release then
        // drops the acknowledge and the request with it (the manual's order, `design/crossings.md` §5)
        Check(order == "BR=1/d17, BG=1/d10, BGACK=1/d17, BG=0/d10, BGACK=0/d17, BR=0/d17",
            "the acquire is BR → BG → BGACK; the grant falls on the acknowledge and the request with it",
            order);

        // politeness: with the System Control Unit's request up the chip must wait, and it asks the
        // instant the net comes free (ADR 0019 §3 — a rule about the wire, never a rank)
        var polite = new Bench().Stop();
        polite.Run(200);
        polite.Poke(DestAddress, 0x0000);
        polite.Machine.Grant.Br.Drive(MachineModel.ScuId, polite.Machine.SystemControlUnit, 200, true);

        long politeStart = polite.Fixture(300, hop: 0, lop: 0, xCount: 1, yCount: 1, hog: true);
        polite.Run(politeStart + 400);
        bool held = polite.Chip.Pads.BR;

        // the net comes free: the request goes up in the same instant, because that is the edge the
        // chip was waiting on (ADR 0019 §3). The drive is stamped at the engine's own instant —
        // `Run(t)` leaves it at the last instant it drained, not at `t`, and a future stamp only
        // enqueues the record.
        long released = polite.Machine.Engine.MachineTime;
        polite.Machine.Grant.Br.Drive(MachineModel.ScuId, polite.Machine.SystemControlUnit, released, false);
        polite.Run(released + 8);               // the resume the record enqueued is drained here
        bool asked = polite.Chip.Pads.BR;

        polite.Run(politeStart + 1_200);

        Check(!held && asked && polite.Chip.Grants == 1,
            "the chip asks only while `BR` is free, and then takes its window — politeness, not priority",
            $"while the System Control Unit held it BR={held}, the instant it fell BR={asked}, "
            + $"{polite.Chip.Grants} grant(s)");

        Console.WriteLine();
    }

    // ---- the check's own transcriptions -------------------------------------------------------

    /// <summary>
    /// The manual's sixteen rows, transcribed here — the expression, and the two flags the access
    /// count is derived from (`design/blitter.md` §4's table, Hatari's `blitter.c:697`). A **second
    /// copy on purpose**: an expectation read out of the implementation cannot fail.
    /// </summary>
    static readonly (Func<ushort, ushort, ushort> Value, bool Source, bool Destination, string Name)[] Rows =
    [
        ((s, d) => 0x0000, false, false, "0"),
        ((s, d) => (ushort)(s & d), true, true, "S ∧ D"),
        ((s, d) => (ushort)(s & ~d), true, true, "S ∧ ¬D"),
        ((s, d) => s, true, false, "S"),
        ((s, d) => (ushort)(~s & d), true, true, "¬S ∧ D"),
        ((s, d) => d, false, true, "D"),
        ((s, d) => (ushort)(s ^ d), true, true, "S ⊕ D"),
        ((s, d) => (ushort)(s | d), true, true, "S ∨ D"),
        ((s, d) => (ushort)~(s | d), true, true, "¬(S ∨ D)"),
        ((s, d) => (ushort)~(s ^ d), true, true, "¬(S ⊕ D)"),
        ((s, d) => (ushort)~d, false, true, "¬D"),
        ((s, d) => (ushort)(s | ~d), true, true, "S ∨ ¬D"),
        ((s, d) => (ushort)~s, true, false, "¬S"),
        ((s, d) => (ushort)(~s | d), true, true, "¬S ∨ D"),
        ((s, d) => (ushort)~(s & d), true, true, "¬(S ∧ D)"),
        ((s, d) => (ushort)0xFFFF, false, false, "1"),
    ];

    /// <summary>
    /// The source pipeline, transcribed from Hatari's `Blitter_SourceShift`/`SourceFetch`/`SourceRead`
    /// (`blitter.c:532`): a forward X increment fills the low half of a 32-bit remainder, a negative
    /// one the high half, and the operand is the remainder shifted right by `SKEW` and truncated.
    /// </summary>
    static ushort[] SkewedWords(ushort[] words, short increment, int skew)
    {
        var output = new ushort[words.Length];
        uint remainder = 0;
        bool reversed = increment < 0;

        for (int index = 0; index < words.Length; index++)
        {
            remainder = reversed ? remainder >> 16 : remainder << 16;
            remainder |= reversed ? (uint)words[index] << 16 : words[index];
            output[index] = (ushort)(remainder >> skew);
        }

        return output;
    }

    // ---- the bench ----------------------------------------------------------------------------

    /// <summary>
    /// A machine with its CPU held: the program is `stop #$2700`, so the part serves the grant chain
    /// (`ServeBusWhileStoppedAsync`) and makes no bus cycles of its own — only the blitter's own
    /// accesses and anything the row scripts can move the window. A row that needs the guest's turns
    /// uses <see cref="BusyLoop"/> instead, which burns real bus cycles forever.
    /// </summary>
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        internal Bench()
        {
            Machine = new MachineModel();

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

        internal Blitter Chip => Machine.Blitter;

        internal Bench Stop()
        {
            _code.Add(0x4E72);                  // stop #$2700
            _code.Add(0x2700);
            return this;
        }

        internal Bench BusyLoop()
        {
            _code.Add(0x30C0);                  // move.w D0,(A0)+
            _code.Add(0x60FC);                  // bra.s back to it
            return this;
        }

        /// <summary>The guest's own program, word for word (#165): the row that needs a real 68000.</summary>
        internal Bench Program(params ushort[] words)
        {
            _code.AddRange(words);
            return this;
        }

        internal void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            Machine.Cpu.A0 = 0x00040000;        // the burner's own scratch, clear of every fixture
            Machine.Start();
        }

        internal void Run(long until)
        {
            Start();
            Machine.Engine.Run(until);
        }

        internal ushort Access(int offset, ushort value, bool isWrite, long at, int size = 1)
        {
            Start();

            if (at > Machine.Engine.MachineTime)
            {
                Machine.Engine.Run(at);
            }

            long instant = Math.Max(at, Machine.Engine.MachineTime);
            ushort answer = Chip.Register(offset, value, isWrite, size, instant);
            Machine.Engine.Run(instant);
            return answer;
        }

        internal ushort Write(int offset, ushort value, long at) => Access(offset, value, true, at);

        internal ushort Read(int offset, long at) => Access(offset, 0, false, at);

        /// <summary>
        /// The register sequence a transfer needs, in the manual's order — every control register
        /// before `$FF8A3C`, whose write is the start. Answers the instant of that write.
        /// </summary>
        internal long Fixture(
            long at,
            int hop,
            int lop,
            uint source = SourceAddress,
            uint dest = DestAddress,
            ushort maskFirst = 0xFFFF,
            ushort maskMiddle = 0xFFFF,
            ushort maskLast = 0xFFFF,
            int xCount = 1,
            int yCount = 1,
            int skew = 0,
            bool fxsr = false,
            bool nfsr = false,
            short sourceX = 2,
            short sourceY = 2,
            short destX = 2,
            short destY = 2,
            bool hog = true)
        {
            long t = Math.Max(at, Machine.Engine.MachineTime);
            Write(0x20, (ushort)sourceX, t += Step);
            Write(0x22, (ushort)sourceY, t += Step);
            Write(0x2E, (ushort)destX, t += Step);
            Write(0x30, (ushort)destY, t += Step);
            Write(0x24, (ushort)(source >> 16), t += Step);
            Write(0x26, (ushort)(source & 0xFFFE), t += Step);
            Write(0x32, (ushort)(dest >> 16), t += Step);
            Write(0x34, (ushort)(dest & 0xFFFE), t += Step);
            Write(0x28, maskFirst, t += Step);
            Write(0x2A, maskMiddle, t += Step);
            Write(0x2C, maskLast, t += Step);
            Write(0x36, (ushort)xCount, t += Step);
            Write(0x38, (ushort)yCount, t += Step);
            Write(0x3A, (ushort)((hop << 8) | lop), t += Step);

            // `$FF8A3C` is one word holding two byte registers: BUSY/HOG/SMUDGE/line above,
            // FXSR/NFSR/SKEW below. A write at `$3D` alone is an odd address and is dropped (word-only).
            ushort control = (ushort)(0x8000 | (hog ? 0x4000 : 0));
            control |= (ushort)((fxsr ? 0x80 : 0) | (nfsr ? 0x40 : 0) | skew);
            Write(0x3C, control, t += Step);
            return t;
        }

        internal void Poke(uint address, ushort value)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            ram[(int)(address & 0xFFFFF)] = (byte)(value >> 8);
            ram[(int)((address + 1) & 0xFFFFF)] = (byte)value;
        }

        internal ushort Peek(uint address) => (ushort)Machine.PeekWord(address);
    }

    /// <summary>
    /// One bus exchange from a master the machine does not have a chip for — the row's way of putting
    /// a CPU access inside the start latency without a program whose timing it would have to steer.
    /// It writes the four records of a real cycle and its release, so the System Control Unit's own
    /// reading of an exchange (`mask == 0xFF00`) sees exactly what a CPU's cycle looks like.
    /// </summary>
    sealed class ScriptedCycle : Chip
    {
        readonly uint _address;
        readonly long _at;

        internal ScriptedCycle(Engine engine, int id, uint address, long at)
            : base(engine, id, "scripted bus")
        {
            _address = address;
            _at = at;
        }

        internal void Launch() => _ = Run();

        async SimTask Run()
        {
            await ReadAt(_at, Wires.Bus);

            Write(_at, Wires.Bus, 0xFF00, (ushort)(_address >> 16));
            Write(_at, Wires.Bus, 0xFFFE, (ushort)(_address & 0xFFFE));
            Write(_at, Wires.Bus, 0xFFFF, 0x0510);        // a word read, supervisor data
            Write(_at, Wires.Bus, 0xFFFF, 0x0000);
            Write(_at + (4 * Blitter.AccessTicks), Wires.Bus, 0x8000, 0x8000);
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
