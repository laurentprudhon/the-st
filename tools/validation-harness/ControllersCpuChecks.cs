#if DEBUG
// ============================================================================================
// check-controllers-cpu — the Controllers chip as the CPU sees it: every register access and
// every byte on the keyboard/MIDI ACIAs, through `Machine`'s own bus, graded against the two
// vendored oracles (`hatari/src/{acia.c,ikbd.c,joy.c}`, `steemsse-V4.2.0_R10/steem/{acia.cpp,
// ikbd.cpp,stjoy.cpp}`) and the HD6301 ROM listing the project transcribes (`steemsse-…/doc/SSE/
// Atari ST 6301 Rom disassemby commented.txt`, addresses in the comments below).
//
// **What this check is.** A conformance report, not a green gate: where our implementation and
// the primary sources disagree, the row FAILS and quotes both sides; where ours agrees with the
// primary source but an oracle differs, the row asserts ours and prints a `note` naming the
// oracle's law. Run it to see the differences; do not fix the model from inside this file.
//
// **The bench.** `Board` is `MfpCheck.Bench`'s shape with `Controllers` (and both ACIAs' and the
// MFP's coroutines) launched: one `Machine`, one scripted `WorkloadDriver`, steps sorted by
// instant (stable) so a scenario can be written in any order. All expected instants are
// arithmetic from the study (`research/ikbd-implementation.md` §7: 1.28 ms = 40 960 ticks at
// 32 MHz for a ten-bit character at ÷64, 10 240 at ÷16) and from the ROM/oracle constants
// (`IKBD_RESET_CYCLES` 502 000 CPU clocks = 2 008 000 ticks, `hatari/src/ikbd.c:108`).
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class ControllersCpuChecks
{
    const long Char = 40_960;        // 10 bits × 64 ticks/bit × 64 (÷64), research §7.1
    const long Char16 = 10_240;      // the same ten bits at ÷16 (MIDI)
    const long Bit64 = 4_096;        // one bit time at ÷64 (Hatari's TX clock tick)
    const long Bit16 = 1_024;        // one bit time at ÷16
    const long Window = 2_008_000;   // 502 000 CPU cycles × 4 ticks (hatari/src/ikbd.c:108)
    const long Column = 1_408;       // the matrix column block (design §5.2)
    const long Second = 32_000_000;  // one second of the 32 MHz clock

    const uint Kbd = 0xFFFC00;       // $FFFC00 control/status, $FFFC02 data
    const uint Midi = 0xFFFC04;      // $FFFC04 control/status, $FFFC06 data
    const uint Gpip = 0xFFFA01;
    const uint Iprb = 0xFFFA0D;      // channel 6 is IPRB bit 6 (design/timers-and-events.md)

    static int _ok;
    static int _failures;
    static int _notes;

    internal static int Run()
    {
        _ok = 0;
        _failures = 0;
        _notes = 0;

        Console.WriteLine("check-controllers-cpu — the Controllers chip as the CPU sees it, against Steem, Hatari and the ROM");
        Console.WriteLine();

        TheAciaRegistersAndLanes();
        TheUnprogrammedGateAndMasterReset();
        TheCharacterTimingAndTdre();
        TheOverrunAndIrq();
        TheIkbdReset();
        TheCommandParser();
        TheInterrogationAndGuards();
        TheStatusFamily();
        TheAbsolutePositionAndPause();
        ThePointerAndStickRecords();
        TheClock();
        TheMemoryCommands();
        TheKeyboardAndResetState();
        TheButtonOnlyRecords();
        ThePortBlock();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"controllers-cpu PASS — {_ok} assertion(s), {_notes} oracle divergence note(s)"
            : $"controllers-cpu FAIL — {_failures} difference(s) from the reference, {_ok} assertion(s) ok, {_notes} oracle divergence note(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ============================================================================================
    // 1. The ACIA register block, both instances, through the bus
    // ============================================================================================
    static void TheAciaRegistersAndLanes()
    {
        Console.WriteLine("1. The ACIA register block — reset state, both instances, odd alias and word lanes");

        var b = new Board();
        b.Write(1_000, Kbd, 0x03, bytes: true);          // master reset, keyboard
        b.Write(1_200, Midi, 0x03, bytes: true);         // master reset, MIDI
        var kStatus = b.Read(1_400, Kbd, bytes: true);
        var kData = b.Read(1_500, Kbd + 2, bytes: true);
        var mStatus = b.Read(1_600, Midi, bytes: true);
        var mData = b.Read(1_700, Midi + 2, bytes: true);
        var kOdd = b.Read(1_800, Kbd + 1, bytes: true);   // the odd alias (our law; D6)
        var kWord = b.Read(1_900, Kbd);                   // word: status above, floating $FF below
        b.RunTo(2_000);

        Check(ByteOf(b, kStatus) == 0x02 && ByteOf(b, kData) == 0x00
              && ByteOf(b, mStatus) == 0x02 && ByteOf(b, mData) == 0x00,
            "a master reset leaves status $02 and data $00 on both ACIAs (TDRE only)",
            $"keyboard ${ByteOf(b, kStatus):x2}/${ByteOf(b, kData):x2}, MIDI ${ByteOf(b, mStatus):x2}/${ByteOf(b, mData):x2}");
        Check(ByteOf(b, kOdd) == 0x02,
            "the odd byte mirrors the even register — $FFFC01 answers the keyboard status (design §2)",
            $"$FFFC01 answered ${ByteOf(b, kOdd):x2} (our law; both oracles treat the odd bytes as void — D6)");
        Note("A-ODD", "odd ACIA mirrors: ours mirrors $FFFC01/03/05/07 (design §2); Hatari/Steem treat them as void — already D6 in io-widths-divergences.tsv");
        Check(b.Answer(kWord) == 0x02FF,
            "a word read at $FFFC00 answers the status in the high lane and the floating $FF below",
            $"$FFFC00 word = ${b.Answer(kWord):x4} (wanted $02FF, #340)");

        // Word writes take the high lane only (design §2 correction #340; Hatari SIZE_BYTE rows).
        var w = new Board();
        w.Write(1_000, Kbd, 0x1500);                     // control ← $15 (÷16, 8N1, RIE clear)
        w.Write(2_000, Kbd + 2, 0x1C00);                 // high byte $1C is the data byte (query the clock)
        long refLoad = 2_000 + (2 * Char16);             // ÷16 both ways: 20 480 + 20 480
        var early = w.Read(refLoad - 500, Kbd, bytes: true);
        var loaded = w.Read(refLoad + 500, Kbd, bytes: true);
        w.RunTo(refLoad + 1_000);

        Check((ByteOf(w, early) & 0x01) == 0 && (ByteOf(w, loaded) & 0x01) != 0,
            "a word write at $FFFC00 programs the ACIA from its high byte — $15 is ÷16 and the first reply loads at +2×10 240",
            $"status ${ByteOf(w, early):x2} at {refLoad - 500}, ${ByteOf(w, loaded):x2} at {refLoad + 500} — " +
            "the programmed divisor paces both directions at 10 240 ticks a character (Hatari/Steem agree)");

        var wWord = new Board();
        wWord.Write(1_000, Kbd, 0x1600);                 // ÷64, 8N1, RIE clear (word write)
        wWord.Write(2_000, Kbd + 2, 0x1C00);             // word data write: high byte $1C
        long wl = 2_000 + (2 * Char);
        var wStatus = wWord.Read(wl + 500, Kbd, bytes: true);
        var dataWord = wWord.Read(wl + 600, Kbd + 2);
        wWord.RunTo(wl + 1_000);
        Check((ByteOf(wWord, wStatus) & 0x01) != 0 && wWord.Answer(dataWord) == 0xFCFF,
            "a word write at $FFFC02 sends its high byte ($1C) and a word read answers data<<8|$FF",
            $"status ${ByteOf(wWord, wStatus):x2}, word data ${wWord.Answer(dataWord):x4} at {wl + 600} (wanted $FCFF: $FC reply above, floating $FF below)");

        var low = new Board();
        low.Write(1_000, Kbd, 0x16, bytes: true);        // ÷64, 8N1, RIE clear
        low.Write(2_000, Kbd + 2, 0x001C);               // low lane only: must not reach the ACIA
        var quiet = low.Read(2_000 + (3 * Char), Kbd, bytes: true);
        low.RunTo(2_000 + (3 * Char) + 100);
        Check((ByteOf(low, quiet) & 0x01) == 0,
            "a word write at $FFFC02 with only the low lane set sends nothing",
            $"status ${ByteOf(low, quiet):x2} at +3 characters (RDRF clear)");

        b = new Board();
        var fresh = b.Read(1_000, Kbd, bytes: true);
        b.RunTo(1_100);
        Note("A-POWERON", $"power-on status before any control write: ours ${ByteOf(b, fresh):x2} (TDRE), Steem $02, Hatari $00 (ACIA_Init memsets SR=0)");
    }

    // ============================================================================================
    // 2. The unprogrammed gate and master reset
    // ============================================================================================
    static void TheUnprogrammedGateAndMasterReset()
    {
        Console.WriteLine();
        Console.WriteLine("2. The unprogrammed gate — no divisor, no character; master reset clears and unprograms");

        var b = new Board();
        SendSequence(b, 2_000, Kbd, Char, 0x80, 0x01);   // typed before any control write
        long ifReset = 2_000 + (2 * Char) + Window + Char;
        var quiet1 = b.Read(2_000 + (3 * Char) + 100, Kbd, bytes: true);
        var quiet2 = b.Read(ifReset + 1, Kbd, bytes: true);
        b.RunTo(ifReset + 100);
        Check((ByteOf(b, quiet1) & 0x01) == 0 && (ByteOf(b, quiet2) & 0x01) == 0,
            "without a programmed control register $80 $01 produces no reset and no $F1 (design §5.6 rule 1; Hatari Clock_Divider==0)",
            $"status ${ByteOf(b, quiet1):x2} after the bytes, ${ByteOf(b, quiet2):x2} where a greeting would have loaded ({ifReset + 1})");

        var r = new Board();
        r.Write(1_000, Kbd, 0x16, bytes: true);          // ÷64
        r.Write(2_000, Kbd, 0x03, bytes: true);          // master reset: unprograms
        SendSequence(r, 3_000, Kbd, Char, 0x80, 0x01);
        long ifReset2 = 3_000 + (2 * Char) + Window + Char;
        var afterReset = r.Read(ifReset2 + 1, Kbd, bytes: true);
        r.RunTo(ifReset2 + 100);
        Check((ByteOf(r, afterReset) & 0x01) == 0,
            "a master reset unprograms the divider: the next $80 $01 is dropped until $16/$96 is written again",
            $"status ${ByteOf(r, afterReset):x2} where the greeting would have loaded ({ifReset2 + 1}) — " +
            "our law; Hatari keeps its old Clock_Divider/timers across master reset, Steem's ACIA_Reset restores ÷64/÷16");
        Note("A-RESETDIV", "master reset vs divider: ours drops until reprogrammed (datasheet reset state); Hatari retains the previous Clock_Divider, Steem invents a default (÷64 keyboard, ÷16 MIDI)");

        var s = new Board();
        s.Write(1_000, Kbd, 0x16, bytes: true);
        s.Write(2_000, Kbd + 2, 0x1C, bytes: true);      // query, first reply $FC loads at 2 000 + 2×Char
        long firstLoad = 2_000 + (2 * Char);
        s.Write(firstLoad + 1_000, Kbd, 0x03, bytes: true);   // master reset after the byte loaded, unread
        var st = s.Read(firstLoad + 1_100, Kbd, bytes: true);
        var stale = s.Read(firstLoad + 1_200, Kbd + 2, bytes: true);
        s.RunTo(firstLoad + 1_300);
        Check(ByteOf(s, st) == 0x02 && ByteOf(s, stale) == 0xFC,
            "a master reset clears RDRF in the status ($02) while the data register still answers the old byte (Hatari ACIA_MasterReset keeps RDR)",
            $"status ${ByteOf(s, st):x2}, data ${ByteOf(s, stale):x2} — Steem's ACIA_Reset sets data=0, so there it would answer $00");
    }

    // ============================================================================================
    // 3. Character timing, TDRE and the word-select length
    // ============================================================================================
    static void TheCharacterTimingAndTdre()
    {
        Console.WriteLine();
        Console.WriteLine("3. Character timing — divisor, TDRE, and the word-select field");

        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);          // ÷64, 8N1, RIE clear
        b.Write(2_000, Kbd + 2, 0x1C, bytes: true);
        var now = b.Read(2_001, Kbd, bytes: true);
        var oneBit = b.Read(2_000 + Bit64 + 1_500, Kbd, bytes: true);   // reference: TDR→TSR at next bit clock
        var endOfChar = b.Read(2_000 + Char + 500, Kbd, bytes: true);
        b.RunTo(2_000 + Char + 1_000);

        Check((ByteOf(b, now) & 0x02) == 0,
            "TDRE clears immediately on the data write",
            $"status ${ByteOf(b, now):x2} at the write +1 (bit1=0)");
        Check((ByteOf(b, oneBit) & 0x02) != 0,
            "TDRE returns after one bit time, when TDR moves to the shift register (6850 datasheet; Hatari's ACIA_Clock_TX calls ACIA_Prepare_TX one bit clock after the write)",
            $"status ${ByteOf(b, oneBit):x2} at write + {Bit64 + 1_500} — bit1={(ByteOf(b, oneBit) >> 1) & 1}, one 4 096-tick bit after the write");
        Check((ByteOf(b, endOfChar) & 0x02) != 0,
            "and at the end of the character TDRE is set in either model",
            $"status ${ByteOf(b, endOfChar):x2} at write + {Char + 500}");
        Note("A-TDRE", "TDRE return: ours and Hatari set it at the first bit clock (within 1-bit time, datasheet); Steem holds it for a whole character (its non-C1 path uses 9 bits) — split vs Steem");

        var m = new Board();
        m.Write(1_000, Midi, 0x15, bytes: true);         // ÷16, 8N1, RIE clear
        m.Write(2_000, Midi + 2, 0x55, bytes: true);
        var mNow = m.Read(2_001, Midi, bytes: true);
        var mBit = m.Read(2_000 + Bit16 + 1_500, Midi, bytes: true);
        var mEnd = m.Read(2_000 + Char16 + 500, Midi, bytes: true);
        m.RunTo(2_000 + Char16 + 1_000);
        Check((ByteOf(m, mNow) & 0x02) == 0 && (ByteOf(m, mBit) & 0x02) != 0 && (ByteOf(m, mEnd) & 0x02) != 0,
            "the MIDI ACIA at ÷16 is expected to return TDRE after one bit too (character 10 240 ticks; bit 1 024)",
            $"status ${ByteOf(m, mNow):x2} now, ${ByteOf(m, mBit):x2} at +{Bit16 + 1_500}, ${ByteOf(m, mEnd):x2} at +{Char16 + 500} — one 1 024-tick bit; " +
            "Hatari leaves the MIDI ACIA's Set_Timers unassigned in acia.c, Steem's ACIAClockToHBLS assumes 9 bits per byte");
        Note("A-MIDI", "MIDI ACIA: ours returns TDRE at the 1 024-tick bit clock like the keyboard's part; Hatari's MIDI timer callbacks are commented out; Steem times 9 bits");

        // The divisor reaches the wire in both directions: the reset greeting's instant.
        var k64 = new Board();
        k64.Write(1_000, Kbd, 0x16, bytes: true);
        SendSequence(k64, 2_000, Kbd, Char, 0x80, 0x01);
        long g64 = 2_000 + (3 * Char) + Window;           // $01 lands at 2 000+2Char; close + one char reply
        var k64Before = k64.Read(g64 - 500, Kbd, bytes: true);
        var k64At = k64.Read(g64 + 500, Kbd, bytes: true);
        var k64Byte = k64.Read(g64 + 600, Kbd + 2, bytes: true);
        k64.RunTo(g64 + 1_000);

        var k16 = new Board();
        k16.Write(1_000, Kbd, 0x15, bytes: true);         // ÷16
        SendSequence(k16, 2_000, Kbd, Char16, 0x80, 0x01);
        long g16 = 2_000 + (3 * Char16) + Window;         // both directions at ÷16
        var k16Before = k16.Read(g16 - 500, Kbd, bytes: true);
        var k16At = k16.Read(g16 + 500, Kbd, bytes: true);
        var k16Byte = k16.Read(g16 + 600, Kbd + 2, bytes: true);
        k16.RunTo(g16 + 1_000);

        Check((ByteOf(k64, k64Before) & 0x01) == 0 && (ByteOf(k64, k64At) & 0x01) != 0 && ByteOf(k64, k64Byte) == 0xF1
              && (ByteOf(k16, k16Before) & 0x01) == 0 && (ByteOf(k16, k16At) & 0x01) != 0 && ByteOf(k16, k16Byte) == 0xF1,
            "the programmed divisor paces both directions: $F1 loads at charge+window+character, 40 960 ticks apart (÷64) or 10 240 (÷16)",
            $"÷64: status ${ByteOf(k64, k64Before):x2} at {g64 - 500}, ${ByteOf(k64, k64At):x2} and ${ByteOf(k64, k64Byte):x2} at {g64 + 500}; " +
            $"÷16: status ${ByteOf(k16, k16Before):x2} at {g16 - 500}, ${ByteOf(k16, k16At):x2} and ${ByteOf(k16, k16Byte):x2} at {g16 + 500} — " +
            "the ACIA's programmed divisor paces CPU→IKBD and IKBD→ST alike");
        Note("A-DIVISOR-TX", "keyboard TX pacing: ours paces both directions at the ACIA's programmed divisor (40 960 at ÷64, 10 240 at ÷16, 640 at ÷1, 8N1), agreeing with Hatari and Steem");

        // Word-select field: 7E2 is 1 start + 7 data + 1 parity + 2 stop = 11 bits (Hatari's ACIA_Serial_Params[0]).
        const long Char11 = 11 * 64 * 64;                 // 45 056 ticks at ÷64
        var ws = new Board();
        ws.Write(1_000, Kbd, 0x02, bytes: true);          // ÷64, 7E2 (WS=0)
        SendSequence(ws, 2_000, Kbd, Char11, 0x80, 0x01);
        long gWsRef = 2_000 + (2 * Char11) + Window + Char11;   // the 11-bit greeting load
        var wsRefBefore = ws.Read(gWsRef - 500, Kbd, bytes: true);
        var wsRefAt = ws.Read(gWsRef + 500, Kbd, bytes: true);
        ws.RunTo(gWsRef + 1_000);

        Check((ByteOf(ws, wsRefBefore) & 0x01) == 0,
            "with 7E2 programmed a character is 11 bits: nothing loads one tick before the 11-bit greeting instant",
            $"status ${ByteOf(ws, wsRefBefore):x2} at {gWsRef - 500}, ${ByteOf(ws, wsRefAt):x2} at {gWsRef + 500} — " +
            "both directions use the 11-bit frame (45 056 ticks at ÷64; Hatari ACIA_Serial_Params, Steem assumes 9-bit bytes)");
        Note("A-WORDSEL", "word-select length: ours follows Hatari's ACIA_Serial_Params table (7/8 data bits, parity, 1/2 stop: 7E2 is 11 bits); Steem assumes 9 bits per byte — split vs Steem");

        // TDR overwrite: a second write while TDRE is clear replaces the byte in TDR (Hatari ACIA_Write_TDR; Steem's replace window).
        var over = new Board();
        over.Write(1_000, Kbd, 0x16, bytes: true);
        over.Write(2_000, Kbd + 2, 0x80, bytes: true);
        over.Write(2_001, Kbd + 2, 0x01, bytes: true);    // one tick later, ignoring TDRE
        long ifBoth = 2_001 + Char + Window + Char;       // $01 lands at 2 001+Char; greeting if both arrived
        var overAt = over.Read(ifBoth + 500, Kbd, bytes: true);
        over.RunTo(ifBoth + 1_000);
        Check((ByteOf(over, overAt) & 0x01) == 0,
            "a data write while TDRE is clear overwrites TDR: only $01 reaches the IKBD, so no reset and no $F1",
            $"status ${ByteOf(over, overAt):x2} at {ifBoth + 500} — only $01 reaches the IKBD (Hatari's TDR is overwritten before the next bit clock, Steem replaces a byte inside ACIA_CYCLES_NEEDED_TO_START_TX)");
    }

    // ============================================================================================
    // 4. Overrun and the IRQ level into GPIP4 / channel 6
    // ============================================================================================
    static void TheOverrunAndIrq()
    {
        Console.WriteLine();
        Console.WriteLine("4. Overrun and IRQ — the status bits, the old byte kept, GPIP4 low and IPRB bit 6");

        var b = new Board();
        b.Write(1_000, Kbd, 0x96, bytes: true);          // ÷64, RIE, 8N1
        b.Write(2_000, Kbd + 2, 0x1C, bytes: true);      // $FC lands 83 920; the year byte lands 124 880 while $FC unread
        long over = 2_000 + (3 * Char);
        var st = b.Read(over + 1_000, Kbd, bytes: true);
        var oldByte = b.Read(over + 1_100, Kbd + 2, bytes: true);
        var after = b.Read(over + 1_200, Kbd, bytes: true);
        var nextByte = b.Read(over + (2 * Char) + 1_000, Kbd, bytes: true);
        b.RunTo(over + (2 * Char) + 2_000);

        Check(ByteOf(b, st) == 0xA3,
            "an overrun sets OVRN (bit5) at the loss instant, with RDRF, TDRE and the RIE-driven IRQ bit: status $A3",
            $"status ${ByteOf(b, st):x2} at {over + 1_000} (wanted $A3 = RDRF|TDRE|OVRN|IRQ); " +
            "Hatari and Steem delay showing OVRN until the receive register is read (ACIA_Read_RDR / overrun COMING→YES)");
        Check(ByteOf(b, oldByte) == 0xFC && ByteOf(b, after) == 0x02,
            "the old byte is kept, the new one is lost, and reading the register clears RDRF and OVRN",
            $"read ${ByteOf(b, oldByte):x2}, then status ${ByteOf(b, after):x2} (wanted $FC then $02)");
        Check((ByteOf(b, nextByte) & 0x01) != 0,
            "the third byte still loads after the read (one byte lost, not the stream)",
            $"status ${ByteOf(b, nextByte):x2} at {over + (2 * Char) + 1_000}");
        Note("A-OVRN", "OVRN visibility: ours sets it at the datasheet's loss instant and clears it on the read; Hatari/Steem set the status bit only when RDR is read (their COMING/DELAYED model)");

        var irq = new Board();
        irq.Write(1_000, Kbd, 0x96, bytes: true);
        irq.Write(1_400, 0xFFFA05, 0x00, bytes: true);   // MFP DDR = all inputs
        irq.Write(1_500, 0xFFFA03, 0x00, bytes: true);   // MFP AER = active low edges
        irq.Write(1_600, Iprb, 0x00, bytes: true);       // clear pending
        irq.Write(1_700, 0xFFFA09, 0x40, bytes: true);   // IERB bit 6: enable the ACIA channel — the MFP gates pending on IER (#362)
        irq.Write(2_000, Kbd + 2, 0x1C, bytes: true);
        long load = 2_000 + (2 * Char);
        var iStatus = irq.Read(load + 500, Kbd, bytes: true);
        var iGpip = irq.Read(load + 600, Gpip, bytes: true);
        var iIprb = irq.Read(load + 700, Iprb, bytes: true);
        var iData = irq.Read(load + 800, Kbd + 2, bytes: true);
        var iAfter = irq.Read(load + 900, Kbd, bytes: true);
        var iGpipAfter = irq.Read(load + 1_000, Gpip, bytes: true);
        irq.RunTo(load + 1_500);

        Check(ByteOf(irq, iStatus) == 0x83 && ByteOf(irq, iData) == 0xFC,
            "with RIE set a received byte raises status bit7 — $83 = RDRF|TDRE|IRQ — and reads back $FC",
            $"status ${ByteOf(irq, iStatus):x2}, data ${ByteOf(irq, iData):x2} at {load + 500}");
        Check(ByteOf(irq, iGpip) == 0xEB && (ByteOf(irq, iIprb) & 0x40) != 0,
            "the IRQ pin drives GPIP4 low ($EB from the $FB rest image) and pends channel 6 (IPRB bit 6)",
            $"GPIP=${ByteOf(irq, iGpip):x2} (wanted $EB), IPRB=${ByteOf(irq, iIprb):x2} (wanted bit 6)");
        Check(ByteOf(irq, iAfter) == 0x02 && ByteOf(irq, iGpipAfter) == 0xFB,
            "reading the data register clears the level: status $02 and GPIP4 released high ($FB)",
            $"status ${ByteOf(irq, iAfter):x2}, GPIP=${ByteOf(irq, iGpipAfter):x2}");
    }

    // ============================================================================================
    // 5. The IKBD reset: window length, wrong parameter, stuck-key order, silence, latches
    // ============================================================================================
    static void TheIkbdReset()
    {
        Console.WriteLine();
        Console.WriteLine("5. The IKBD reset — $80 $01, the 502 000-cycle window, breaks before $F1, silence and latches");

        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);
        SendSequence(b, 2_000, Kbd, Char, 0x80, 0x01);
        long lands = 2_000 + (2 * Char);
        long close = lands + Window;
        long greet = close + Char;
        var during = b.Read(lands + 500, Kbd, bytes: true);
        var late = b.Read(close - 500, Kbd, bytes: true);
        var before = b.Read(greet - 500, Kbd, bytes: true);
        var at = b.Read(greet + 500, Kbd, bytes: true);
        var value = b.Read(greet + 600, Kbd + 2, bytes: true);
        var drained = b.Read(greet + 1_000, Kbd, bytes: true);
        b.RunTo(greet + 1_500);

        Check((ByteOf(b, during) & 0x01) == 0 && (ByteOf(b, late) & 0x01) == 0 && (ByteOf(b, before) & 0x01) == 0,
            "nothing leaves during the reset window and the greeting is not early",
            $"status ${ByteOf(b, during):x2} at {lands + 500}, ${ByteOf(b, late):x2} at {close - 500}, ${ByteOf(b, before):x2} at {greet - 500}");
        Check((ByteOf(b, at) & 0x01) != 0 && ByteOf(b, value) == 0xF1 && ByteOf(b, drained) == 0x02,
            "$F1 loads at lands + 2 008 000 + 40 960 (502 000 CPU clocks + the ACIA's character) and reads back $F1",
            $"status ${ByteOf(b, at):x2}, byte ${ByteOf(b, value):x2} at {greet + 500} (lands={lands}, close={close}, greet={greet}); after ${ByteOf(b, drained):x2}");
        Note("I-RESETLEN", "reset window length: ours and Hatari use 502 000 CPU clocks (2 008 000 ticks, hatari ikbd.c:108); Steem schedules 50 ms (milliseconds_to_hbl(50))");

        var wrong = new Board();
        wrong.Write(1_000, Kbd, 0x16, bytes: true);
        SendSequence(wrong, 2_000, Kbd, Char, 0x80, 0x2A);
        long lands2 = 2_000 + (2 * Char);
        var quiet = wrong.Read(lands2 + Window + Char + 500, Kbd, bytes: true);
        wrong.Write(lands2 + Window + (3 * Char), Kbd + 2, 0x1C, bytes: true);
        long qWrite = lands2 + Window + (3 * Char);
        long qLoad = qWrite + (2 * Char);
        var qStatus = wrong.Read(qLoad + 500, Kbd, bytes: true);
        var qByte = wrong.Read(qLoad + 600, Kbd + 2, bytes: true);
        wrong.RunTo(qLoad + 1_000);
        Check((ByteOf(wrong, quiet) & 0x01) == 0 && (ByteOf(wrong, qStatus) & 0x01) != 0 && ByteOf(wrong, qByte) == 0xFC,
            "$80 $2A answers nothing and leaves no reset; the parser is aligned for the next command ($1C → $FC)",
            $"status ${ByteOf(wrong, quiet):x2} where $F1 would have loaded, then $1C answered ${ByteOf(wrong, qByte):x2} at {qLoad + 500}");

        // Stuck-key breaks precede $F1 (ROM F0C5–F0DC; research §9.7).
        var held = new Board();
        held.Write(1_000, Kbd, 0x16, bytes: true);
        held.Chip.Press(0x1C, 1_200);                     // Return makes cell 92 (column 12) closed
        long makeLoad = (12 * Column) + Char;             // column 12 at 12 × 1 408; make reported there
        var makeSt = held.Read(makeLoad + 500, Kbd, bytes: true);
        var makeByte = held.Read(makeLoad + 600, Kbd + 2, bytes: true);
        long t0 = 100_000;
        SendSequence(held, t0, Kbd, Char, 0x80, 0x01);
        long lands3 = t0 + (2 * Char);
        long close3 = lands3 + Window;
        var bSt = held.Read(close3 + Char + 500, Kbd, bytes: true);
        var bByte = held.Read(close3 + Char + 600, Kbd + 2, bytes: true);
        var vSt = held.Read(close3 + (2 * Char) + 500, Kbd, bytes: true);
        var vByte = held.Read(close3 + (2 * Char) + 600, Kbd + 2, bytes: true);
        // next scan of column 12 after the window: column = ((k-1) mod 15)+1
        long scan = close3;
        while ((((scan / Column) - 1) % 15) + 1 != 12 || scan <= close3)
        {
            scan = ((scan / Column) + 1) * Column;
        }
        long make2 = Math.Max(close3 + (3 * Char), scan + Char);
        var m2St = held.Read(make2 + 500, Kbd, bytes: true);
        var m2Byte = held.Read(make2 + 600, Kbd + 2, bytes: true);
        held.RunTo(make2 + 1_000);

        Check(ByteOf(held, makeByte) == 0x1C && (ByteOf(held, makeSt) & 0x01) != 0,
            "the held key's make ($1C) arrives before the reset command",
            $"make ${ByteOf(held, makeByte):x2} at {makeLoad + 600}");
        Check(ByteOf(held, bByte) == 0x9C && (ByteOf(held, bSt) & 0x01) != 0,
            "at the reset the held key's break ($9C) leaves before $F1 — ROM F0C5 writes the breaks, F0DA writes $F1",
            $"first byte ${ByteOf(held, bByte):x2} at {close3 + Char + 600} (wanted $9C); " +
            "EmuTOS on real hardware records $9D $F1 $1D for held Ctrl+Alt+Del (research §9.7); Steem sends $F1 then the breaks, Hatari has no stuck-key model");
        Check(ByteOf(held, vByte) == 0xF1 && (ByteOf(held, vSt) & 0x01) != 0,
            "the version byte $F1 follows one character later",
            $"{ByteOf(held, vByte):x2} at {close3 + (2 * Char) + 600}");
        Check(ByteOf(held, m2Byte) == 0x1C && (ByteOf(held, m2St) & 0x01) != 0,
            "and the fresh scan then reports the still-held key as a make ($1C)",
            $"{ByteOf(held, m2Byte):x2} at {make2 + 600} (column 12 pass {scan})");
        Note("I-BREAKORDER", "stuck-key order: ROM and ours send breaks before $F1; Steem's agenda_keyboard_reset writes $F1 then breaks; Hatari omits stuck-key breaks");

        // A command typed inside the window is swallowed, not queued behind the greeting.
        var silent = new Board();
        silent.Write(1_000, Kbd, 0x16, bytes: true);
        SendSequence(silent, 2_000, Kbd, Char, 0x80, 0x01);
        long lands4 = 2_000 + (2 * Char);
        long close4 = lands4 + Window;
        long greet4 = close4 + Char;
        long inW = lands4 + 500_000;                     // this command lands at inW (write at inW - Char)
        silent.Write(inW - Char, Kbd + 2, 0x1C, bytes: true);
        var gSt = silent.Read(greet4 + 500, Kbd, bytes: true);
        var gByte = silent.Read(greet4 + 600, Kbd + 2, bytes: true);
        var noStray1 = silent.Read(greet4 + Char + 500, Kbd, bytes: true);
        var noStray2 = silent.Read(greet4 + (2 * Char) + 500, Kbd, bytes: true);
        long outWrite = close4 + (4 * Char);
        silent.Write(outWrite, Kbd + 2, 0x1C, bytes: true);
        long outLoad = outWrite + (2 * Char);
        var outSt = silent.Read(outLoad + 500, Kbd, bytes: true);
        var outByte = silent.Read(outLoad + 600, Kbd + 2, bytes: true);
        silent.RunTo(outLoad + 1_000);

        Check(ByteOf(silent, gByte) == 0xF1 && (ByteOf(silent, gSt) & 0x01) != 0
              && (ByteOf(silent, noStray1) & 0x01) == 0 && (ByteOf(silent, noStray2) & 0x01) == 0,
            "a command whose reply is produced inside the reset window is dropped — no $FC behind $F1 (Hatari IKBD_Send_Byte_Delay:1022; ROM boot)",
            $"$F1=${ByteOf(silent, gByte):x2} at {greet4 + 600}; status ${ByteOf(silent, noStray1):x2} and ${ByteOf(silent, noStray2):x2} after it (wanted no $FC); " +
            "Steem queues command replies during its reset flag");
        Check(ByteOf(silent, outByte) == 0xFC && (ByteOf(silent, outSt) & 0x01) != 0,
            "and the same $1C after the window answers $FC",
            $"${ByteOf(silent, outByte):x2} at {outLoad + 600}");
        Note("I-WINDOWOUT", "reset window output: ours and Hatari drop replies produced inside it; Steem's keyboard_buffer_write does not test resetting");

        // Reset-window latches: $08/$14, $12/$1A and $12/$14 inside the window keep/restore both reporting.
        TheLatches();
    }

    /// <summary>The three inside-window pairs and the outside-window control, each on its own board.</summary>
    static void TheLatches()
    {
        foreach ((string name, byte first, byte second, bool both) in new[]
        {
            ("$08 then $14", (byte)0x08, (byte)0x14, true),
            ("$12 then $1A", (byte)0x12, (byte)0x1A, true),
            ("$12 then $14", (byte)0x12, (byte)0x14, true),
        })
        {
            var b = new Board();
            b.Write(1_000, Kbd, 0x16, bytes: true);
            SendSequence(b, 2_000, Kbd, Char, 0x80, 0x01);
            long lands = 2_000 + (2 * Char);
            long close = lands + Window;
            long greet = close + Char;
            long a1 = lands + 100_000;
            long a2 = lands + 200_000;
            b.Write(a1 - Char, Kbd + 2, first, bytes: true);
            b.Write(a2 - Char, Kbd + 2, second, bytes: true);
            var gSt = b.Read(greet + 500, Kbd, bytes: true);
            var gByte = b.Read(greet + 600, Kbd + 2, bytes: true);

            long col = ColumnAtOrAfter(greet + Char);
            long ev = col - 500;
            b.Chip.Move(1, 1, left: true, right: false, ev);
            b.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, ev);
            var reads = Reply(b, col + Char, 5);
            b.RunTo(col + (6 * Char));

            string got = string.Join(" ", reads.Select(h => $"${ByteOf(b, h):x2}"));
            bool ok = ByteOf(b, gByte) == 0xF1 && (ByteOf(b, gSt) & 0x01) != 0
                      && ByteOf(b, reads[0]) == 0xFA && ByteOf(b, reads[1]) == 0x01 && ByteOf(b, reads[2]) == 0x01
                      && ByteOf(b, reads[3]) == 0xFF && ByteOf(b, reads[4]) == 0x02;
            Check(ok,
                $"inside the reset window {name} keeps the mouse and the stick reporting together (Hatari IKBD_CheckResetDisableBug; Barbarian/Hammerfist)",
                $"machine returned [{got}] (wanted $FA $01 $01 $FF $02), greeting ${ByteOf(b, gByte):x2}");
        }

        // Outside the window $14 turns port 0 into a stick: no mouse record on Move, the stick still reports.
        var o = new Board();
        o.Write(1_000, Kbd, 0x16, bytes: true);
        SendSequence(o, 2_000, Kbd, Char, 0x80, 0x01);
        long ol = 2_000 + (2 * Char);
        long oc = ol + Window;
        long og = oc + Char;
        var ogSt = o.Read(og + 500, Kbd, bytes: true);
        var ogByte = o.Read(og + 600, Kbd + 2, bytes: true);
        o.Write(oc + (2 * Char), Kbd + 2, 0x08, bytes: true);
        o.Write(oc + (3 * Char), Kbd + 2, 0x14, bytes: true);   // arrives after the window closed
        long col2 = ColumnAtOrAfter(oc + (5 * Char));
        long ev2 = col2 - 500;
        o.Chip.Move(1, 1, left: true, right: false, ev2);
        o.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, ev2);

        // Collect the stream around the event: [FF,02] only (no $FA record before it).
        var poll = Poll(o, col2 + 1, col2 + (5 * Char), 2_048);
        o.RunTo(col2 + (5 * Char) + 10);
        List<byte> stream = poll.Bytes();
        string streamText = string.Join(" ", stream.Select(v => $"${v:x2}"));
        Check(ByteOf(o, ogByte) == 0xF1 && stream.SequenceEqual(new byte[] { 0xFF, 0x02 }),
            "$08 $14 outside the window leaves port 0 a stick — the Move makes no $FA record, the stick reports $FF $02",
            $"stream [{streamText}] after the greeting at {og + 600} (${ByteOf(o, ogByte):x2}); wanted [$ff $02]");
        Note("I-LATCHTIME", "reset-window latches: ours/Hatari apply the general rule as commands land; Steem keeps hack stages and applies them when its 50 ms reset timer expires");
    }

    // ============================================================================================
    // 6. The command parser: parameter counts, silent commands, alignment
    // ============================================================================================
    static void TheCommandParser()
    {
        Console.WriteLine();
        Console.WriteLine("6. The command parser — parameter counts and silence leave $1C answering $FC");

        (string Name, byte[] Bytes)[] commands =
        [
            ("$07 5A", [0x07, 0x5A]),
            ("$08", [0x08]),
            ("$09 00640064", [0x09, 0x00, 0x64, 0x00, 0x64]),
            ("$0A 0808", [0x0A, 0x08, 0x08]),
            ("$0B 0304", [0x0B, 0x03, 0x04]),
            ("$0C 0202", [0x0C, 0x02, 0x02]),
            ("$0E 0012345678", [0x0E, 0x00, 0x12, 0x34, 0x56, 0x78]),
            ("$0F", [0x0F]),
            ("$10", [0x10]),
            ("$11", [0x11]),
            ("$12", [0x12]),
            ("$14", [0x14]),
            ("$15", [0x15]),
            ("$19", [0x19, 0, 0, 0, 0, 0, 0]),
            ("$1A", [0x1A]),
            ("$1B 000101000000", [0x1B, 0x00, 0x01, 0x01, 0x00, 0x00, 0x00]),
        ];

        var failed = new List<string>();
        foreach ((string name, byte[] bytes) in commands)
        {
            var b = new Board();
            b.Write(1_000, Kbd, 0x16, bytes: true);
            for (int i = 0; i < bytes.Length; i++)
            {
                b.Write(2_000 + (i * Char), Kbd + 2, bytes[i], bytes: true);
            }

            int n = bytes.Length;
            long complete = 2_000 + (n * Char);
            long silentAt = complete + Char + 100;   // a reply's first byte would have loaded by now
            var quiet = b.Read(silentAt, Kbd, bytes: true);
            long qWrite = complete + (2 * Char);
            b.Write(qWrite, Kbd + 2, 0x1C, bytes: true);
            long qLoad = qWrite + (2 * Char);
            var qSt = b.Read(qLoad + 1, Kbd, bytes: true);
            var qByte = b.Read(qLoad + 1, Kbd + 2, bytes: true);
            b.RunTo(qLoad + 10);

            if ((ByteOf(b, quiet) & 0x01) != 0 || (ByteOf(b, qSt) & 0x01) == 0 || ByteOf(b, qByte) != 0xFC)
            {
                failed.Add($"{name}: silent-status=${ByteOf(b, quiet):x2}, $1C→${ByteOf(b, qByte):x2} (status ${ByteOf(b, qSt):x2})");
            }
        }

        Check(failed.Count == 0,
            "all 16 silent command forms with parameters consume their parameters and leave the parser aligned ($22 is excluded: it executes RAM)",
            failed.Count == 0 ? "16/16 aligned" : string.Join("; ", failed));
    }

    // ============================================================================================
    // 7. Interrogations: $16 and its guard, $0D outside absolute mode
    // ============================================================================================
    static void TheInterrogationAndGuards()
    {
        Console.WriteLine();
        Console.WriteLine("7. Interrogation — $16 ($FD + two ports), its $1A guard, and $0D's absolute-mode guard");

        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);
        b.Write(2_000, Kbd + 2, 0x15, bytes: true);       // interrogation mode: host stick changes stay unprompted silence
        b.Write(2_000 + Char, Kbd + 2, 0x12, bytes: true); // mouse off: a trigger is then not also the mouse's button line (#586)
        b.Chip.Stick(0, up: false, down: true, left: false, right: false, trigger: true, 100_000);
        b.Chip.Stick(1, up: false, down: false, left: true, right: false, trigger: true, 100_000);
        long w = 200_000;
        b.Write(w, Kbd + 2, 0x16, bytes: true);
        var reply = Reply(b, w + (2 * Char), 3);
        b.RunTo(w + (5 * Char));
        Check(ByteOf(b, reply[0]) == 0xFD && ByteOf(b, reply[1]) == 0x82 && ByteOf(b, reply[2]) == 0x84,
            "$16 answers $FD, port 0's level+trigger, port 1's level+trigger ($FD $82 $84)",
            $"read ${ByteOf(b, reply[0]):x2} ${ByteOf(b, reply[1]):x2} ${ByteOf(b, reply[2]):x2} (ROM F9CC→FD34, Steem ikbd_send_joystick_message, Hatari IKBD_Cmd_ReturnJoystick)");

        var dis = new Board();
        dis.Write(1_000, Kbd, 0x16, bytes: true);
        dis.Write(2_000, Kbd + 2, 0x1A, bytes: true);
        long q16 = 2_000 + (2 * Char);
        dis.Write(q16, Kbd + 2, 0x16, bytes: true);
        long r16 = q16 + (2 * Char);
        var d1 = dis.Read(r16 + 500, Kbd, bytes: true);
        var d2 = dis.Read(r16 + Char + 500, Kbd, bytes: true);
        var d3 = dis.Read(r16 + (2 * Char) + 500, Kbd, bytes: true);
        dis.RunTo(r16 + (2 * Char) + 1_000);
        Check((ByteOf(dis, d1) & 0x01) == 0 && (ByteOf(dis, d2) & 0x01) == 0 && (ByteOf(dis, d3) & 0x01) == 0,
            "$16 after $1A (joysticks disabled) is ignored: no bytes (ROM F9CC tests CA bit5; Steem checks joy_mode != OFF)",
            $"status ${ByteOf(dis, d1):x2} ${ByteOf(dis, d2):x2} ${ByteOf(dis, d3):x2} at {r16 + 500}/{r16 + Char + 500}/{r16 + (2 * Char) + 500} — silent (oracle split: Hatari also answers)");

        var guard = new Board();
        guard.Write(1_000, Kbd, 0x16, bytes: true);
        guard.Write(2_000, Kbd + 2, 0x0D, bytes: true);
        long g = 2_000 + (2 * Char);
        var g1 = guard.Read(g + 500, Kbd, bytes: true);
        var g2 = guard.Read(g + Char + 500, Kbd, bytes: true);
        var g3 = guard.Read(g + (2 * Char) + 500, Kbd, bytes: true);
        guard.RunTo(g + (2 * Char) + 1_000);
        Check((ByteOf(guard, g1) & 0x01) == 0 && (ByteOf(guard, g2) & 0x01) == 0 && (ByteOf(guard, g3) & 0x01) == 0,
            "$0D outside absolute mode is ignored (ROM FB39 tests C9 bit7 and bit5; Steem: only valid in absolute mode)",
            $"status ${ByteOf(guard, g1):x2} ${ByteOf(guard, g2):x2} ${ByteOf(guard, g3):x2} — silent (oracle split: Hatari answers too)");
    }

    // ============================================================================================
    // 8. The status family $87-$9A
    // ============================================================================================
    static void TheStatusFamily()
    {
        Console.WriteLine();
        Console.WriteLine("8. The status family $87–$9A — the set command's parameters padded to eight bytes, and the silent gaps");

        void Query(string name, byte[] setup, byte query, byte[] expected, string note)
        {
            var b = new Board();
            b.Write(1_000, Kbd, 0x16, bytes: true);
            int index = 0;
            foreach (byte value in setup)
            {
                b.Write(2_000 + (index++ * Char), Kbd + 2, value, bytes: true);
            }

            long qAt = 2_000 + (index * Char);
            b.Write(qAt, Kbd + 2, query, bytes: true);
            var read = Reply(b, qAt + (2 * Char), expected.Length);
            b.RunTo(qAt + ((expected.Length + 3) * Char));

            byte[] got = read.Select(h => ByteOf(b, h)).ToArray();
            Check(got.SequenceEqual(expected),
                $"{name} — $F6 + the set parameters, padded to 8 bytes",
                $"read {string.Join(" ", got.Select(v => $"${v:x2}"))} (wanted {string.Join(" ", expected.Select(v => $"${v:x2}"))}){note}");
        }

        Query("$88 default", [], 0x88, [0xF6, 0x08, 0, 0, 0, 0, 0, 0], " — ROM FC62, Hatari ReportMouseMode, Steem");
        Query("$87 after $07 5A", [0x07, 0x5A], 0x87, [0xF6, 0x07, 0x5A, 0, 0, 0, 0, 0], " — ROM FC59");
        Query("$8B after $0B 05 09", [0x0B, 0x05, 0x09], 0x8B, [0xF6, 0x0B, 0x05, 0x09, 0, 0, 0, 0], " — ROM FC83");
        Query("$8C after $0C 02 03", [0x0C, 0x02, 0x03], 0x8C, [0xF6, 0x0C, 0x02, 0x03, 0, 0, 0, 0], " — ROM FC8C");
        Query("$88 after $09 0064 0050", [0x09, 0x00, 0x64, 0x00, 0x50], 0x88, [0xF6, 0x09, 0x00, 0x64, 0x00, 0x50, 0, 0], " — ROM FC62 absolute arm");
        Query("$8F after $0F", [0x0F], 0x8F, [0xF6, 0x0F, 0, 0, 0, 0, 0, 0], " — ROM FC95 Y=0 at bottom");
        Query("$90 after $10", [0x10], 0x90, [0xF6, 0x10, 0, 0, 0, 0, 0, 0], " — ROM FC95 Y=0 at top");
        Query("$92 default", [], 0x92, [0xF6, 0x00, 0, 0, 0, 0, 0, 0], " — ROM FCA2 enabled");
        Query("$92 after $12", [0x12], 0x92, [0xF6, 0x12, 0, 0, 0, 0, 0, 0], " — ROM FCA2 disabled");
        Query("$94 default", [], 0x94, [0xF6, 0x14, 0, 0, 0, 0, 0, 0], " — ROM FCAE joystick event mode");
        Query("$94 after $15", [0x15], 0x94, [0xF6, 0x15, 0, 0, 0, 0, 0, 0], " — ROM FCAE interrogation mode");
        Query("$94 after $1A", [0x1A], 0x94, [0xF6, 0x15, 0, 0, 0, 0, 0, 0], " — ROM FCAE: bit3 clear falls to $15; Steem reports $14 for OFF");
        Query("$9A default", [], 0x9A, [0xF6, 0x00, 0, 0, 0, 0, 0, 0], " — ROM FCC9 enabled");
        Query("$9A after $1A", [0x1A], 0x9A, [0xF6, 0x1A, 0, 0, 0, 0, 0, 0], " — ROM FCC9 disabled");

        // The 7 opcodes with a zero entry in the ROM's $F930 table are silent in ROM, Steem and Hatari.
        byte[] undefined = [0x8D, 0x8E, 0x91, 0x93, 0x96, 0x97, 0x98];
        var talkers = new List<string>();
        foreach (byte op in undefined)
        {
            var b = new Board();
            b.Write(1_000, Kbd, 0x16, bytes: true);
            b.Write(2_000, Kbd + 2, op, bytes: true);
            long at = 2_000 + (2 * Char);
            var s1 = b.Read(at + 500, Kbd, bytes: true);
            var s2 = b.Read(at + Char + 500, Kbd, bytes: true);
            b.RunTo(at + Char + 1_000);
            if ((ByteOf(b, s1) & 0x01) != 0 || (ByteOf(b, s2) & 0x01) != 0)
            {
                talkers.Add($"${op:x2}");
            }
        }
        Check(talkers.Count == 0,
            "the seven gaps in the ROM's status table ($8D/$8E/$91/$93/$96/$97/$98) are silent in both oracles and the ROM",
            talkers.Count == 0 ? "7/7 silent" : $"ours answered for: {string.Join(", ", talkers)}");

        // The padding rule: every defined status command answers exactly eight bytes.
        var pb = new Board();
        pb.Write(1_000, Kbd, 0x16, bytes: true);
        pb.Write(2_000, Kbd + 2, 0x88, bytes: true);
        long pFirst = 2_000 + (2 * Char);
        var eighthStatus = new Board.Handle[8];
        for (int i = 0; i < 8; i++)
        {
            eighthStatus[i] = pb.Read(pFirst + 500 + (i * Char), Kbd, bytes: true);
            pb.Read(pFirst + 500 + (i * Char), Kbd + 2, bytes: true);   // read to clear RDRF for the next byte
        }

        var noNinth = pb.Read(pFirst + 500 + (8 * Char), Kbd, bytes: true);
        pb.RunTo(pFirst + (9 * Char) + 500);
        Check((ByteOf(pb, eighthStatus[7]) & 0x01) != 0 && (ByteOf(pb, noNinth) & 0x01) == 0,
            "a status reply is eight bytes: byte 8 arrives and byte 9 never does",
            $"byte 8 status ${ByteOf(pb, eighthStatus[7]):x2} at {pFirst + 500 + (7 * Char)}, status after ${ByteOf(pb, noNinth):x2} at {pFirst + 500 + (8 * Char)}");
    }

    // ============================================================================================
    // 9. Absolute mode, the stored position, and $13/$11 pause
    // ============================================================================================
    static void TheAbsolutePositionAndPause()
    {
        Console.WriteLine();
        Console.WriteLine("9. Absolute mode ($09/$0E/$0D) and the pause ($13/$11)");

        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);
        for (int i = 0; i < 5; i++)
        {
            b.Write(2_000 + (i * Char), Kbd + 2, new byte[] { 0x09, 0x00, 0x64, 0x00, 0x64 }[i], bytes: true);
        }

        long e0 = 2_000 + (6 * Char);
        for (int i = 0; i < 6; i++)
        {
            b.Write(e0 + (i * Char), Kbd + 2, new byte[] { 0x0E, 0x00, 0x12, 0x34, 0x56, 0x78 }[i], bytes: true);
        }

        long q = e0 + (7 * Char);
        b.Write(q, Kbd + 2, 0x0D, bytes: true);
        var reply = Reply(b, q + (2 * Char), 6);
        b.RunTo(q + (8 * Char));
        Check(ByteOf(b, reply[0]) == 0xF7 && ByteOf(b, reply[1]) == 0x00 && ByteOf(b, reply[2]) == 0x00
              && ByteOf(b, reply[3]) == 0x00 && ByteOf(b, reply[4]) == 0x00 && ByteOf(b, reply[5]) == 0x00,
            "$0D answers the documented idle image $F7 00 00 00 00 00 (design §5.2: $09/$0C–$0E keep no position)",
            $"read ${ByteOf(b, reply[0]):x2} ${ByteOf(b, reply[1]):x2} ${ByteOf(b, reply[2]):x2} {ByteOf(b, reply[3]):x2} {ByteOf(b, reply[4]):x2} ${ByteOf(b, reply[5]):x2}");
        Note("I-ABSPOS", "absolute position: ours documents that $09/$0E keep no position ($09 stores the two limits and the absolute-mode flag; $0D answers $F7 + zeros once absolute mode is set); ROM FB5F stores X/Y and returns $F7 buttons' $12 $34 $56 $78; Hatari and Steem keep the position");

        var p = new Board();
        p.Write(1_000, Kbd, 0x16, bytes: true);
        p.Write(2_000, Kbd + 2, 0x13, bytes: true);       // $13 PAUSE OUTPUT lands at 2 000 + Char
        long ev = 50_000;
        p.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, ev);
        long col = ColumnAtOrAfter(ev);
        long firstLoad = col + Char;                      // the stick record's first byte, if not paused
        var p1 = p.Read(firstLoad + 500, Kbd, bytes: true);
        var p2 = p.Read(firstLoad + Char + 500, Kbd, bytes: true);

        long resumeWrite = firstLoad + (2 * Char) + 1_000;
        p.Write(resumeWrite, Kbd + 2, 0x11, bytes: true);   // $11 RESUME lands at resumeWrite + Char
        long resumeLands = resumeWrite + Char;
        var heldA = p.Read(resumeLands + Char + 500, Kbd, bytes: true);
        var heldAByte = p.Read(resumeLands + Char + 600, Kbd + 2, bytes: true);
        var heldB = p.Read(resumeLands + (2 * Char) + 500, Kbd, bytes: true);
        var heldBByte = p.Read(resumeLands + (2 * Char) + 600, Kbd + 2, bytes: true);
        p.RunTo(resumeLands + (2 * Char) + 1_000);
        Check((ByteOf(p, p1) & 0x01) == 0 && (ByteOf(p, p2) & 0x01) == 0,
            "$13 pauses output: a stick change during the pause never reaches the ACIA",
            $"status ${ByteOf(p, p1):x2} at {firstLoad + 500} and ${ByteOf(p, p2):x2} at {firstLoad + Char + 500} — " +
            "silent while paused (ROM F9AF sets CB bit3, Hatari PauseOutput, Steem send_nothing)");
        Check((ByteOf(p, heldA) & 0x01) != 0 && ByteOf(p, heldAByte) == 0xFF
              && (ByteOf(p, heldB) & 0x01) != 0 && ByteOf(p, heldBByte) == 0x02,
            "$11 resumes output: the held record drains in order as $FF $02, one character apart",
            $"first byte ${ByteOf(p, heldAByte):x2} at {resumeLands + Char + 600}, second ${ByteOf(p, heldBByte):x2} at {resumeLands + (2 * Char) + 600}");
        Note("I-PAUSE", "$13/$11 pause output: ours holds the transmitter and drains the queue on resume (ROM, Steem and Hatari agree)");
    }

    // ============================================================================================
    // 10. Pointer and stick records through the ACIA
    // ============================================================================================
    static void ThePointerAndStickRecords()
    {
        Console.WriteLine();
        Console.WriteLine("10. Pointer and stick records — the $F8 record, Y origin, threshold, split, $17/$18 monitoring");

        // One click with one count each way: [FA, 01, 01].
        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);
        long col = ColumnAtOrAfter(100_000);
        b.Chip.Move(1, 1, left: true, right: false, col - 500);
        var rec = Reply(b, col + Char, 3);
        b.RunTo(col + (4 * Char));
        Check(ByteOf(b, rec[0]) == 0xFA && ByteOf(b, rec[1]) == 0x01 && ByteOf(b, rec[2]) == 0x01,
            "a left press with one count is $FA $01 $01 — header $F8|right|(left<<1), then ΔX, ΔY",
            $"read ${ByteOf(b, rec[0]):x2} ${ByteOf(b, rec[1]):x2} ${ByteOf(b, rec[2]):x2} at {col + Char + 1}");

        // Y origin: default $10 reports the host's downward dy upright; $0F negates it.
        foreach ((string name, bool down, int expected) in new[] { ("$10 default", false, 4), ("$0F bottom", true, -4) })
        {
            var y = new Board();
            y.Write(1_000, Kbd, 0x16, bytes: true);
            if (down)
            {
                y.Write(2_000, Kbd + 2, 0x0F, bytes: true);
            }

            long c = ColumnAtOrAfter(120_000);
            y.Chip.Move(0, 4, left: false, right: false, c - 500);
            var poll = Poll(y, c + 1, c + (10 * Char), 4_096);
            y.RunTo(c + (10 * Char) + 10);
            var records = RelativeRecords(poll.Bytes());
            int sum = records.Sum(r => (int)(sbyte)r.Dy);
            Check(records.Count >= 1 && sum == expected && records.All(r => r.Dx == 0),
                $"Y origin ({name}) — a four-count downward move sums to ΔY {(expected > 0 ? "+" : "")}{expected}",
                $"{records.Count} record(s), ΣΔY={sum}, bytes [{string.Join(" ", poll.Bytes().Select(v => $"${v:x2}"))}] (wanted {(expected > 0 ? "+" : "")}{expected})");
        }

        // Threshold $0B 05 05: three counts wait, two more complete a record of five.
        var th = new Board();
        th.Write(1_000, Kbd, 0x16, bytes: true);
        byte[] thSetup = [0x0B, 0x05, 0x05];   // $0B XThreshold YThreshold
        for (int i = 0; i < thSetup.Length; i++)
        {
            th.Write(2_000 + (i * Char), Kbd + 2, thSetup[i], bytes: true);
        }

        long c1 = ColumnAtOrAfter(300_000);
        th.Chip.Move(3, 0, left: false, right: false, c1 - 500);
        var beforeThreshold = Poll(th, c1 + 1, c1 + (4 * Char), 4_096);
        long c2 = ColumnAtOrAfter(c1 + (5 * Char));
        th.Chip.Move(2, 0, left: false, right: false, c2 - 500);
        var afterThreshold = Poll(th, c2 + 1, c2 + (4 * Char), 4_096);
        th.RunTo(c2 + (4 * Char) + 10);
        Check(beforeThreshold.Bytes().Count == 0 && afterThreshold.Bytes().SequenceEqual(new byte[] { 0xF8, 0x05, 0x00 }),
            "$0B X=05 Y=05 holds three counts silently; two more complete one $F8 $05 $00 record",
            $"before [{string.Join(" ", beforeThreshold.Bytes().Select(v => $"${v:x2}"))}], after [{string.Join(" ", afterThreshold.Bytes().Select(v => $"${v:x2}"))}]");

        // Threshold 0: any nonzero motion reports, a zero delta never a record and never a loop.
        foreach ((string label, bool move, byte[] expected) in new[]
        {
            ("$0B 00 01 with a one-count move", true, new byte[] { 0xF8, 0x01, 0x00 }),
            ("$0B 00 00 with no motion", false, Array.Empty<byte>()),
        })
        {
            var z = new Board();
            z.Write(1_000, Kbd, 0x16, bytes: true);
            byte[] zSetup = label.Contains("00 01") ? [0x0B, 0x00, 0x01] : [0x0B, 0x00, 0x00];
            for (int i = 0; i < zSetup.Length; i++)
            {
                z.Write(2_000 + (i * Char), Kbd + 2, zSetup[i], bytes: true);
            }

            long zc = ColumnAtOrAfter(300_000);
            if (move)
            {
                z.Chip.Move(1, 0, left: false, right: false, zc - 500);
            }

            if (expected.Length > 0)
            {
                var zeroRec = Reply(z, zc + Char, 3);
                z.RunTo(zc + (4 * Char));
                Check(ByteOf(z, zeroRec[0]) == expected[0] && ByteOf(z, zeroRec[1]) == expected[1] && ByteOf(z, zeroRec[2]) == expected[2],
                    $"{label} → one $F8 01 00 record and machine time advances",
                    $"read ${ByteOf(z, zeroRec[0]):x2} ${ByteOf(z, zeroRec[1]):x2} ${ByteOf(z, zeroRec[2]):x2} at {zc + Char + 500}, machine time {z.Machine.Engine.MachineTime}");
            }
            else
            {
                var quiet = Poll(z, zc + 1, zc + (4 * Char), 4_096);
                z.RunTo(zc + (4 * Char) + 10);
                Check(quiet.Bytes().Count == 0,
                    $"{label} → no bytes and machine time advances",
                    $"stream [{string.Join(" ", quiet.Bytes().Select(v => $"${v:x2}"))}], machine time {z.Machine.Engine.MachineTime}");
            }
        }

        Note("I-THRESH0", "$0B zero threshold: ours reports any nonzero motion and never loops on a zero delta — the record builder stops when no motion is left (Hatari requires a nonzero delta too)");

        // ±127 split: two queued $1C replies keep the ring busy for 14 characters while 300 counts accumulate.
        var sp = new Board();
        sp.Write(1_000, Kbd, 0x16, bytes: true);
        sp.Write(2_000, Kbd + 2, 0x1C, bytes: true);
        long q2 = 50_000;
        sp.Write(q2, Kbd + 2, 0x1C, bytes: true);
        long moveAt = 100_000;
        sp.Chip.Move(300, 0, left: false, right: false, moveAt);
        var spPoll = Poll(sp, 80_000, 1_000_000, 4_096);
        sp.RunTo(1_000_000 + 10);
        List<byte> spBytes = spPoll.Bytes();
        var spRecords = RelativeRecords(spBytes.Skip(14).ToList());
        int total = spRecords.Sum(r => (int)(sbyte)r.Dx);
        bool splitOk = spBytes.Count >= 23 && spBytes[0] == 0xFC && spRecords.Count == 3
                       && spRecords[0].Dx == 127 && spRecords[1].Dx == 127 && spRecords[2].Dx == 46 && total == 300;
        Check(splitOk,
            "a 300-count move behind the busy ring splits into three records — 127, 127, 46 — summing to 300",
            $"bytes [{string.Join(" ", spBytes.Select(v => $"${v:x2}"))}], records {string.Join(", ", spRecords.Select(r => $"{(sbyte)r.Dx}"))}, total {total}");

        // Stick records: port 1 $FF, port 0 $FE after $12, and the $17 pair.
        var st = new Board();
        st.Write(1_000, Kbd, 0x16, bytes: true);
        long sc = ColumnAtOrAfter(100_000);
        st.Write(sc - (Char + 2_000), Kbd + 2, 0x12, bytes: true);   // mouse off first: triggers are stick records only (#586)
        st.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: true, sc - 500);
        var srec = Reply(st, sc + Char, 2);
        long pc = ColumnAtOrAfter(sc + (6 * Char));
        st.Chip.Stick(0, up: false, down: true, left: false, right: false, trigger: true, pc - 500);
        var prec = Reply(st, pc + Char, 2);
        st.RunTo(pc + (4 * Char));
        Check(ByteOf(st, srec[0]) == 0xFF && ByteOf(st, srec[1]) == 0x82
              && ByteOf(st, prec[0]) == 0xFE && ByteOf(st, prec[1]) == 0x82,
            "port 1 reports $FF $82 (down+fire); after $12 port 0 reports $FE $82 on the same lines",
            $"port 1 ${ByteOf(st, srec[0]):x2} ${ByteOf(st, srec[1]):x2}; port 0 ${ByteOf(st, prec[0]):x2} ${ByteOf(st, prec[1]):x2}");

        var mon = new Board();
        mon.Write(1_000, Kbd, 0x16, bytes: true);
        mon.Write(2_000, Kbd + 2, 0x15, bytes: true);      // interrogation first: host changes are silent
        mon.Write(2_000 + Char, Kbd + 2, 0x12, bytes: true); // mouse off: port 0's trigger is not also a mouse button (#586)
        mon.Chip.Stick(0, up: false, down: true, left: false, right: false, trigger: true, 100_000);
        mon.Chip.Stick(1, up: false, down: false, left: false, right: true, trigger: false, 100_000);
        long monCmd = 200_000;
        mon.Write(monCmd, Kbd + 2, 0x17, bytes: true);
        mon.Write(monCmd + Char, Kbd + 2, 0x01, bytes: true);
        long exec = monCmd + (2 * Char);
        long pairAt = exec + 320_000;
        var pair = Reply(mon, pairAt + Char, 2);
        mon.RunTo(pairAt + (3 * Char));
        Check(ByteOf(mon, pair[0]) == 0x02 && ByteOf(mon, pair[1]) == 0x28,
            "$17 01 sends the two-byte pair: $02 (joystick 0's fire bit 1, joystick 1's fire bit 0 — ROM $F778–$F793), $28 (port 0 levels high nibble, port 1 low)",
            $"read ${ByteOf(mon, pair[0]):x2} ${ByteOf(mon, pair[1]):x2} at {pairAt + Char + 500}; " +
            "ours uses 10 ms exactly (320 000 ticks); Hatari 320 850 ticks, Steem's VBL/ms model");

        var fire = new Board();
        fire.Write(1_000, Kbd, 0x16, bytes: true);
        fire.Write(2_000, Kbd + 2, 0x15, bytes: true);     // interrogation first: host changes are silent
        fire.Write(2_000 + Char, Kbd + 2, 0x12, bytes: true); // mouse off: the trigger is not also the mouse's button line (#586)
        fire.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: true, 100_000);
        fire.Write(100_000, Kbd + 2, 0x18, bytes: true);
        fire.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: false, 260_000);
        var fPoll = Poll(fire, 200_000, 500_000, 4_096);
        fire.RunTo(500_010);
        List<byte> fBytes = fPoll.Bytes();
        Check(fBytes.Count >= 4 && fBytes[0] == 0xFF && fBytes.Skip(1).Contains((byte)0x00),
            "$18 fire monitoring: eight samples a byte — a held trigger starts with $FF bytes, then $00 after release",
            $"bytes [{string.Join(" ", fBytes.Select(v => $"${v:x2}"))}] — Hatari's handler is a stub (logs 'not implemented'); Steem writes six $FF/$00 bytes a VBL, not 8-sample bytes");
        Note("I-18", "$18 fire-button monitoring: ours samples the trigger 8 times a byte; Hatari has no implementation; Steem sends six bytes per VBL");
    }

    // ============================================================================================
    // 11. The time-of-day clock
    // ============================================================================================
    static void TheClock()
    {
        Console.WriteLine();
        Console.WriteLine("11. The clock — $1B/$1C, BCD validation, rollover, the tick's phase and month-0 freeze");

        var set = new Board();
        set.Write(1_000, Kbd, 0x16, bytes: true);
        byte[] cmd = [0x1B, 0x99, 0x12, 0x31, 0x23, 0x59, 0x58];
        for (int i = 0; i < cmd.Length; i++)
        {
            set.Write(2_000 + (i * Char), Kbd + 2, cmd[i], bytes: true);
        }

        long q = 2_000 + (8 * Char);
        set.Write(q, Kbd + 2, 0x1C, bytes: true);
        var read = Reply(set, q + (2 * Char), 7);
        set.RunTo(q + (9 * Char));
        byte[] got = read.Select(h => ByteOf(set, h)).ToArray();
        byte[] want = [0xFC, 0x99, 0x12, 0x31, 0x23, 0x59, 0x58];
        Check(got.SequenceEqual(want),
            "$1B stores six packed-BCD cells and $1C answers $FC + them",
            $"read [{string.Join(" ", got.Select(v => $"${v:x2}"))}] (wanted {string.Join(" ", want.Select(v => $"${v:x2}"))})");

        // Invalid BCD byte is ignored whole (ROM FA6D tests low/high nibble < 10); valid but out-of-range BCD is stored.
        var val = new Board();
        val.Write(1_000, Kbd, 0x16, bytes: true);
        byte[] setup = [0x1B, 0x99, 0x12, 0x31, 0x23, 0x59, 0x58,
                        0x1B, 0x2A, 0x12, 0x31, 0x30, 0x00, 0x00];
        for (int i = 0; i < setup.Length; i++)
        {
            val.Write(2_000 + (i * Char), Kbd + 2, setup[i], bytes: true);
        }

        long vq = 2_000 + ((setup.Length + 1) * Char);
        val.Write(vq, Kbd + 2, 0x1C, bytes: true);
        var vread = Reply(val, vq + (2 * Char), 7);
        val.RunTo(vq + (9 * Char));
        byte[] vgot = vread.Select(h => ByteOf(val, h)).ToArray();
        byte[] vwant = [0xFC, 0x99, 0x12, 0x31, 0x30, 0x00, 0x00];
        Check(vgot.SequenceEqual(vwant),
            "a non-BCD byte ($2A year) is ignored whole, but a valid BCD out-of-range hour ($30) is stored (ROM FA6D/FB?)",
            $"read [{string.Join(" ", vgot.Select(v => $"${v:x2}"))}] (wanted {string.Join(" ", vwant.Select(v => $"${v:x2}"))}); " +
            "Steem repairs nibbles and range-clamps ($2A→$29, $30→0) — the ROM only tests BCD nibbles");
        Note("I-CLOCKVAL", "$1B validation: ROM/Hatari/ours ignore only non-BCD bytes and store out-of-range valid BCD; Steem repairs nibbles and clamps ranges");

        // Rollover: the ROM's OCF routine (FDCE–FE29) wraps day and month to 1; day_max[month-1] includes the wrap marker.
        foreach ((string name, byte month, byte day, byte year, byte[] expected) in new[]
        {
            ("99-12-31 23:59:59", (byte)0x12, (byte)0x31, (byte)0x99, new byte[] { 0x00, 0x01, 0x01, 0x00, 0x00, 0x00 }),
            ("99-01-30 23:59:59", (byte)0x01, (byte)0x30, (byte)0x99, new byte[] { 0x99, 0x01, 0x31, 0x00, 0x00, 0x00 }),
            ("24-02-28 23:59:59", (byte)0x02, (byte)0x28, (byte)0x24, new byte[] { 0x24, 0x02, 0x29, 0x00, 0x00, 0x00 }),
            ("23-02-28 23:59:59", (byte)0x02, (byte)0x28, (byte)0x23, new byte[] { 0x23, 0x03, 0x01, 0x00, 0x00, 0x00 }),
        })
        {
            var r = new Board();
            r.Write(1_000, Kbd, 0x16, bytes: true);
            byte[] c = [0x1B, year, month, day, 0x23, 0x59, 0x59];
            for (int i = 0; i < c.Length; i++)
            {
                r.Write(2_000 + (i * Char), Kbd + 2, c[i], bytes: true);
            }

            long qw = 33_000_000;
            r.Write(qw, Kbd + 2, 0x1C, bytes: true);
            var rr = Reply(r, qw + (2 * Char), 7);
            r.RunTo(qw + (9 * Char));
            byte[] rg = rr.Select(h => ByteOf(r, h)).ToArray();
            byte[] rw = [0xFC, .. expected];
            Check(rg.SequenceEqual(rw),
                $"rollover {name} → one tick later {string.Join("-", expected.Take(3).Select(v => $"${v:x2}"))} {string.Join(":", expected.Skip(3).Select(v => $"${v:x2}"))}",
                $"read [{string.Join(" ", rg.Select(v => $"${v:x2}"))}] (wanted {string.Join(" ", rw.Select(v => $"${v:x2}"))}); " +
                "the ROM's BCD limit table (FDCE–FE29): day and month wrap to 1, the year wraps through the DAA (Hatari IKBD_UpdateClockOnVBL agrees)");
        }

        // Tick phase: $1B writes 1000 into the ROM's millisecond counter ($80) — the next tick is one second after the set,
        // not on the machine's global second boundary.
        var ph = new Board();
        ph.Write(1_000, Kbd, 0x16, bytes: true);
        long setAt = 31_000_000;
        byte[] pc = [0x1B, 0x99, 0x01, 0x01, 0x00, 0x00, 0x00];
        for (int i = 0; i < pc.Length; i++)
        {
            ph.Write(setAt + (i * Char), Kbd + 2, pc[i], bytes: true);
        }

        long phq = 32_100_000;
        ph.Write(phq, Kbd + 2, 0x1C, bytes: true);
        var phr = Reply(ph, phq + (2 * Char), 7);
        ph.RunTo(phq + (9 * Char));
        byte[] phg = phr.Select(h => ByteOf(ph, h)).ToArray();
        Check(phg[6] == 0x00,
            "the tick is aligned to the $1B write: set at 31 000 000, a query at 32 100 000 still reads seconds 00 (ROM writes $03E8 to $80)",
            $"read seconds ${phg[6]:x2} (wanted $00) — the next tick is one second after the last $1B byte lands " +
            "(Steem resets clock_vbl_count=0 too; Hatari's Clock_micro keeps free-running — oracle split)");
        Note("I-CLOCKPHASE", "clock tick phase: ours anchors the next tick one second after $1B lands (ROM $FA88 writes $03E8 to $80; Steem resets its VBL count); Hatari's Clock_micro stays free-running — split vs Hatari");

        // Month 0 freezes the clock.
        var fr = new Board();
        fr.Write(1_000, Kbd, 0x16, bytes: true);
        byte[] fc = [0x1B, 0x99, 0x00, 0x31, 0x12, 0x34, 0x56];
        for (int i = 0; i < fc.Length; i++)
        {
            fr.Write(2_000 + (i * Char), Kbd + 2, fc[i], bytes: true);
        }

        long fq = 33_000_000;
        fr.Write(fq, Kbd + 2, 0x1C, bytes: true);
        var frr = Reply(fr, fq + (2 * Char), 7);
        fr.RunTo(fq + (9 * Char));
        byte[] frg = frr.Select(h => ByteOf(fr, h)).ToArray();
        Check(frg[6] == 0x56,
            "with month 0 the ROM never ticks (FDB6: ldaa $83; bne) — seconds stay $56 across a second",
            $"seconds ${frg[6]:x2} (wanted $56)");
    }

    // ============================================================================================
    // 12. $20 load and $21 read memory
    // ============================================================================================
    static void TheMemoryCommands()
    {
        Console.WriteLine();
        Console.WriteLine("12. Memory commands — $21's documented silence, $20's data phase vs the 7-byte command buffer");

        var read = new Board();
        read.Write(1_000, Kbd, 0x16, bytes: true);
        for (int i = 0; i < 3; i++)
        {
            read.Write(2_000 + (i * Char), Kbd + 2, new byte[] { 0x21, 0x00, 0x80 }[i], bytes: true);
        }

        long w = 2_000 + (3 * Char);
        long first = w + (2 * Char);
        var r1 = read.Read(first + 1, Kbd, bytes: true);
        var r2 = read.Read(first + 1, Kbd + 2, bytes: true);
        var r3 = read.Read(first + Char + 1, Kbd, bytes: true);
        var r4 = read.Read(first + Char + 1, Kbd + 2, bytes: true);
        read.RunTo(first + (3 * Char));
        Check((ByteOf(read, r1) & 0x01) == 0 && (ByteOf(read, r2) & 0x01) == 0 && (ByteOf(read, r3) & 0x01) == 0,
            "$21 answers nothing — the documented stub (design §4: silence, not a fabricated zero)",
            $"status ${ByteOf(read, r1):x2} ${ByteOf(read, r2):x2} ${ByteOf(read, r3):x2} (ours silent as designed)");
        Note("I-MEMORY", "$21/$22: ours is silent (documented stub: no 6301 core, no RAM to read, no code to run); ROM FC16 returns $F6 $20 + 6 RAM bytes, Hatari returns zeros, Steem its 128-byte RAM");

        foreach ((string label, int count) in new[] { ("2-byte load", 2), ("16-byte load", 16) })
        {
            var load = new Board();
            load.Write(1_000, Kbd, 0x16, bytes: true);
            byte[] prefix = [0x20, 0x00, 0x80, (byte)count];
            for (int i = 0; i < prefix.Length; i++)
            {
                load.Write(2_000 + (i * Char), Kbd + 2, prefix[i], bytes: true);
            }

            for (int i = 0; i < count; i++)
            {
                load.Write(2_000 + ((4 + i) * Char), Kbd + 2, (byte)(0xA0 + i), bytes: true);
            }

            long qw = 2_000 + ((4 + count + 1) * Char);
            load.Write(qw, Kbd + 2, 0x1C, bytes: true);
            long ql = qw + (2 * Char);
            var st1 = load.Read(ql + 1, Kbd, bytes: true);
            var b1 = load.Read(ql + 1, Kbd + 2, bytes: true);
            load.RunTo(ql + 10);
            Check((ByteOf(load, st1) & 0x01) != 0 && ByteOf(load, b1) == 0xFC,
                $"$20 {label} then $1C: the data phase is consumed and $1C answers $FC (ROM stores bytes directly in a receive loop, FC23–FC0E)",
                $"status ${ByteOf(load, st1):x2}, byte ${ByteOf(load, b1):x2} at {ql + 1} — the data bytes are dropped without touching the command buffer, so the parser stays aligned");
        }
    }

    // ============================================================================================
    // 13. Keyboard scan timing through the ACIA, and what resets leave alone
    // ============================================================================================
    static void TheKeyboardAndResetState()
    {
        Console.WriteLine();
        Console.WriteLine("13. Keyboard makes/breaks through the ACIA, and the clock across ACIA and IKBD resets");

        var k = new Board();
        k.Write(1_000, Kbd, 0x16, bytes: true);
        k.Chip.Press(0x1C, 1_200);                        // Return: cell 92, column 12, row 4
        long makeLoad = (12 * Column) + Char;
        var makeSt = k.Read(makeLoad + 500, Kbd, bytes: true);
        var makeByte = k.Read(makeLoad + 600, Kbd + 2, bytes: true);
        long releaseAt = 60_000;
        k.Chip.Release(0x1C, releaseAt);
        long nextCol = ColumnAtOrAfter(releaseAt);        // events apply at the first column after release
        while (((((nextCol / Column) - 1) % 15) + 1) != 12 || nextCol <= releaseAt)
        {
            nextCol = ((nextCol / Column) + 1) * Column;
        }

        long breakLoad = nextCol + Char;
        var breakSt = k.Read(breakLoad + 500, Kbd, bytes: true);
        var breakByte = k.Read(breakLoad + 600, Kbd + 2, bytes: true);
        k.RunTo(breakLoad + 1_000);
        Check(ByteOf(k, makeByte) == 0x1C && (ByteOf(k, makeSt) & 0x01) != 0,
            "a held Return makes $1C at the column-12 pass (12 × 1 408 ticks) plus one ACIA character",
            $"make ${ByteOf(k, makeByte):x2} at {makeLoad + 600} (wanted $1C)");
        Check(ByteOf(k, breakByte) == 0x9C && (ByteOf(k, breakSt) & 0x01) != 0,
            "its release breaks $9C at the next column-12 pass",
            $"break ${ByteOf(k, breakByte):x2} at {breakLoad + 600} (column pass {nextCol})");
        Note("K-SCAN", "keyboard scan: ours scans 15 columns at 1 408 ticks and emits make/break from the matrix (owner's instruction; Hatari and Steem deliver host key events without the matrix scan)");

        // An ACIA master reset does not reset the IKBD or its clock.
        var a = new Board();
        a.Write(1_000, Kbd, 0x16, bytes: true);
        byte[] setClock = [0x1B, 0x99, 0x12, 0x31, 0x23, 0x59, 0x58];
        for (int i = 0; i < setClock.Length; i++)
        {
            a.Write(2_000 + (i * Char), Kbd + 2, setClock[i], bytes: true);
        }

        a.Write(400_000, Kbd, 0x03, bytes: true);         // ACIA master reset only
        a.Write(410_000, Kbd, 0x16, bytes: true);         // reprogram
        long q = 420_000;
        a.Write(q, Kbd + 2, 0x1C, bytes: true);
        var aReply = Reply(a, q + (2 * Char), 7);
        a.RunTo(q + (9 * Char));
        byte[] aGot = aReply.Select(h => ByteOf(a, h)).ToArray();
        byte[] wantClock = [0xFC, 0x99, 0x12, 0x31, 0x23, 0x59, 0x58];
        Check(aGot.SequenceEqual(wantClock),
            "an ACIA master reset leaves the IKBD's clock intact — $1C after reprogramming returns the set time",
            $"read [{string.Join(" ", aGot.Select(v => $"${v:x2}"))}]");

        // The $80 $01 reset is the warm IKBD_Reset(false): clock kept, greeting $F1.
        var w = new Board();
        w.Write(1_000, Kbd, 0x16, bytes: true);
        for (int i = 0; i < setClock.Length; i++)
        {
            w.Write(2_000 + (i * Char), Kbd + 2, setClock[i], bytes: true);
        }

        long resetAt = 400_000;
        SendSequence(w, resetAt, Kbd, Char, 0x80, 0x01);
        long close = resetAt + (2 * Char) + Window;
        long greet = close + Char;
        var gSt = w.Read(greet + 500, Kbd, bytes: true);
        var gByte = w.Read(greet + 600, Kbd + 2, bytes: true);
        long wq = close + (3 * Char);
        w.Write(wq, Kbd + 2, 0x1C, bytes: true);
        var wReply = Reply(w, wq + (2 * Char), 7);
        w.RunTo(wq + (9 * Char));
        byte[] wGot = wReply.Select(h => ByteOf(w, h)).ToArray();
        Check(ByteOf(w, gByte) == 0xF1 && (ByteOf(w, gSt) & 0x01) != 0 && wGot.SequenceEqual(wantClock),
            "$80 $01 answers $F1 and keeps the clock: $1C afterwards returns the time set before the reset",
            $"greeting ${ByteOf(w, gByte):x2} at {greet + 600}, then [{string.Join(" ", wGot.Select(v => $"${v:x2}"))}]");
    }

    // ============================================================================================
    // 14. Button-only mouse records
    // ============================================================================================
    static void TheButtonOnlyRecords()
    {
        Console.WriteLine();
        Console.WriteLine("14. Button-only pointer records — press and release with zero motion");

        var b = new Board();
        b.Write(1_000, Kbd, 0x16, bytes: true);
        long c = ColumnAtOrAfter(100_000);
        b.Chip.Move(0, 0, left: true, right: false, c - 500);
        var press = Reply(b, c + Char, 3);
        long d = ColumnAtOrAfter(c + (6 * Char));
        b.Chip.Move(0, 0, left: false, right: false, d - 500);
        var release = Reply(b, d + Char, 3);
        b.RunTo(d + (4 * Char));
        Check(ByteOf(b, press[0]) == 0xFA && ByteOf(b, press[1]) == 0x00 && ByteOf(b, press[2]) == 0x00
              && ByteOf(b, release[0]) == 0xF8 && ByteOf(b, release[1]) == 0x00 && ByteOf(b, release[2]) == 0x00,
            "a left press with no motion is $FA 00 00; the release is $F8 00 00",
            $"press ${ByteOf(b, press[0]):x2} ${ByteOf(b, press[1]):x2} ${ByteOf(b, press[2]):x2}, " +
            $"release ${ByteOf(b, release[0]):x2} ${ByteOf(b, release[1]):x2} ${ByteOf(b, release[2]):x2}");
    }

    // ============================================================================================
    // 15. The port block $FF9200–$FF9222, as the CPU sees it
    // ============================================================================================
    static void ThePortBlock()
    {
        Console.WriteLine();
        Console.WriteLine("15. The port block — $FF9200/$02 word-only, pads $24, gaps $FF, pen $0000");

        var b = new Board();
        var r9200 = b.Read(1_000, 0xFF9200);
        var b9200 = b.Read(1_100, 0xFF9200, bytes: true);
        var w9200 = b.Write(1_200, 0xFF9200, 0x5A, bytes: true);
        var r9200b = b.Read(1_300, 0xFF9200);
        var r9202 = b.Read(1_400, 0xFF9202);
        var b9202 = b.Read(1_500, 0xFF9202, bytes: true);
        var w9202 = b.Write(1_600, 0xFF9202, 0x5A5A);
        var r9202b = b.Read(1_700, 0xFF9202);
        var pad = b.Read(1_800, 0xFF9211, bytes: true);
        var padWrite = b.Write(1_900, 0xFF9211, 0x5A, bytes: true);
        var padAgain = b.Read(2_000, 0xFF9211, bytes: true);
        var gap = b.Read(2_100, 0xFF9204, bytes: true);
        var pen = b.Read(2_200, 0xFF9220);
        var penByte = b.Read(2_300, 0xFF9220, bytes: true);
        b.RunTo(2_400);

        Check(b.Answer(r9200) == 0xFFFF && !b.Faulted(r9200) && b.Faulted(b9200) && b.Faulted(w9200) && b.Answer(r9200b) == 0xFFFF,
            "$FF9200: word read answers $FFFF (empty pad port), byte read/write fault, a word write is ignored",
            $"word ${b.Answer(r9200):x4}, after write ${b.Answer(r9200b):x4}; byte read faulted={b.Faulted(b9200)}, byte write faulted={b.Faulted(w9200)} (Hatari joy.c:415/501 refuses bytes at $FF9200)");
        Check(b.Answer(r9202) == 0xFFFF && !b.Faulted(r9202) && b.Faulted(b9202) && !b.Faulted(w9202) && b.Answer(r9202b) == 0xFFFF,
            "$FF9202: word read answers $FFFF, byte read faults, word stores are ignored (Hatari stores the pad select, no pad here)",
            $"word ${b.Answer(r9202):x4}, after write ${b.Answer(r9202b):x4}; byte read faulted={b.Faulted(b9202)}, word write faulted={b.Faulted(w9202)}");
        Check((ByteOf(b, pad) & 0xFF) == 0x24 && !b.Faulted(padWrite) && (ByteOf(b, padAgain) & 0xFF) == 0x24,
            "$FF9211 answers the neutral analog value $24 and ignores stores",
            $"read ${ByteOf(b, pad):x2}, after $5A ${ByteOf(b, padAgain):x2}; " +
            "Hatari joy.c:32/630 agrees; Steem maps paddles at even $FF9210/12/14/16 (stjoy.cpp:647) and returns a random idle value");
        Note("P-LAYOUT", "port block: our $FF9211/13/15/17 neutral $24 follows Hatari; Steem decodes $FF9210/12/14/16 and returns a random value ($80+rand) when no pad is plugged");
        Check((ByteOf(b, gap) & 0xFF) == 0xFF,
            "$FF9204 (the gap) answers the idle $FF (D8)",
            $"$FF9204 answered ${ByteOf(b, gap):x2}");
        Check(b.Answer(pen) == 0x0000 && b.Faulted(penByte),
            "$FF9220 answers the pen's $0000 on a word and faults a byte (Hatari joy.c:585-599; Steem returns $FBFE)",
            $"word ${b.Answer(pen):x4}, byte faulted={b.Faulted(penByte)}");
        Note("P-PEN", "lightpen registers: ours/Hatari $0000 (Hatari 'not supported'); Steem stjoy.cpp:670 returns $FBFE 'Don't ask why'");

    }

    // ============================================================================================
    // Instruments
    // ============================================================================================

    internal sealed class Board
    {
        readonly List<Entry> _entries = [];
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal Board()
        {
            Machine = new TheST.Machine.Machine();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
        }

        internal TheST.Machine.Machine Machine { get; }
        internal Controllers Chip => Machine.Controllers;

        internal sealed class Entry
        {
            internal required WorkloadDriver.Step Step { get; init; }
            internal int Exchange { get; set; } = -1;
            internal int Answer { get; set; } = -1;
        }

        internal readonly record struct Handle(Entry Entry);

        internal Handle Read(long at, uint address, bool bytes = false)
        {
            var e = new Entry { Step = new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0, bytes) };
            _entries.Add(e);
            return new Handle(e);
        }

        internal Handle Write(long at, uint address, ushort value, bool bytes = false)
        {
            var e = new Entry { Step = new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, value, bytes) };
            _entries.Add(e);
            return new Handle(e);
        }

        internal ushort Answer(Handle h)
        {
            if (h.Entry.Answer < 0 || h.Entry.Answer >= _driver.Answers.Count)
            {
                throw new InvalidOperationException($"answer handle {h.Entry.Answer} of {_driver.Answers.Count} answers; exchange {h.Entry.Exchange}; step {h.Entry.Step}");
            }

            return _driver.Answers[h.Entry.Answer];
        }

        internal bool Faulted(Handle h)
        {
            if (h.Entry.Exchange < 0 || h.Entry.Exchange >= _driver.Faulted.Count)
            {
                throw new InvalidOperationException($"exchange handle {h.Entry.Exchange} of {_driver.Faulted.Count}; step {h.Entry.Step}");
            }

            return _driver.Faulted[h.Entry.Exchange];
        }

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                var ordered = _entries.OrderBy(e => e.Step.Instant).ToList();
                _steps.Clear();
                int reads = 0;
                for (int i = 0; i < ordered.Count; i++)
                {
                    _steps.Add(ordered[i].Step);
                    ordered[i].Exchange = i;
                    if (ordered[i].Step.Kind == WorkloadDriver.StepKind.Read)
                    {
                        ordered[i].Answer = reads++;
                    }
                }

                Machine.SystemControlUnit.Launch();
                Machine.Timers.Launch();
                Machine.Controllers.Launch();
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant + 16_384);
        }
    }

    sealed class PollList
    {
        readonly Board _board;
        readonly List<(long At, Board.Handle Status, Board.Handle Data)> _entries = [];

        internal PollList(Board board)
        {
            _board = board;
        }

        internal void Stage(long from, long to, long step, uint baseAddr)
        {
            for (long t = from; t <= to; t += step)
            {
                var s = _board.Read(t, baseAddr, bytes: true);
                var d = _board.Read(t, baseAddr + 2, bytes: true);
                _entries.Add((t, s, d));
            }
        }

        internal List<(long At, byte Status, byte Data)> Resolve() =>
            _entries.Select(e => (e.At, ByteOf(_board, e.Status), ByteOf(_board, e.Data))).ToList();

        internal List<byte> Bytes() =>
            Resolve().Where(e => (e.Status & 0x01) != 0).Select(e => e.Data).ToList();
    }

    static PollList Poll(Board board, long from, long to, long step, uint baseAddr = Kbd)
    {
        var poll = new PollList(board);
        poll.Stage(from, to, step, baseAddr);
        return poll;
    }

    static byte ByteOf(Board board, Board.Handle handle) => (byte)(board.Answer(handle) & 0xFF);

    static void SendSequence(Board board, long start, uint baseAddr, long spacing, params byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            board.Write(start + (i * spacing), baseAddr + 2, bytes[i], bytes: true);
        }
    }

    static Board.Handle[] Reply(Board board, long firstLoad, int count, uint baseAddr = Kbd)
    {
        var handles = new Board.Handle[count];
        for (int i = 0; i < count; i++)
        {
            long at = firstLoad + 500 + (i * Char);
            board.Read(at, baseAddr, bytes: true);
            handles[i] = board.Read(at, baseAddr + 2, bytes: true);
        }

        return handles;
    }

    static long ColumnAtOrAfter(long t)
    {
        if (t <= Column)
        {
            return Column;
        }

        long k = (t + Column - 1) / Column;
        return k * Column;
    }

    static List<(sbyte Dx, sbyte Dy)> RelativeRecords(List<byte> bytes)
    {
        var records = new List<(sbyte, sbyte)>();
        for (int i = 0; i < bytes.Count - 2;)
        {
            if (bytes[i] >= 0xF8 && bytes[i] <= 0xFB)
            {
                records.Add(((sbyte)bytes[i + 1], (sbyte)bytes[i + 2]));
                i += 3;
            }
            else
            {
                i++;
            }
        }

        return records;
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            _ok++;
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   DIFF  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    static void Note(string id, string text)
    {
        _notes++;
        Console.WriteLine($"   note  {id}: {text}");
    }
}
#endif
