#if DEBUG
// ============================================================================================
// check-acia — #145: the MC6850 as a part, one class and two instances.
//
// **The part is in `Machine` since #149** — `Machine.Controllers` is `Controllers`, and the boot's pair
// moved because of it (the owner blessed `c637ed7a…` / `bfff33b1…` for #147's port block; #149's own
// transmitter reading is quoted in its resolution comment). The row that says the part is the machine's
// is `TheMachineCarriesThePart()`; it is a *reading*, and the boot pair is the acceptance.
//
// **The bench is the machine's own decode, one window wide**: `$FFFC00`/`$FFFC02` are the keyboard's
// and `$FFFC04`/`$FFFC06` MIDI's, with the odd-byte aliases — bit 1 selects data, bit 2 selects the
// instance (`Addressing` below is the eight-address walk). Nothing here reads a stub's flat file, so
// the two instances cannot hide behind one another.
//
// **The expected instants are the design's arithmetic, written as literals**: one bit is 64 ticks at
// ÷1 (640 at ÷64, 1 024 at ÷16), and an eight-data-bit, no-parity, one-stop character is ten bits —
// 40 960 ticks at ÷64, 10 240 at ÷16; a 7E2 frame (word-select 0) is eleven bits (45 056 at ÷64)
// (`research/standard-parts-implementation.md` §5.3; `hatari/src/acia.c:198-207`). They are never
// taken from `Acia6850.CharacterTicks`, because the helper is half of what this file tests.
//
// Oracle comparison, as a reading and not a run: `hatari/src/acia.c` — the status bit constants
// (`ACIA_SR_BIT_*`, lines 159–166), the control field's four states (`ACIA_CR_COUNTER_DIVIDE`), the
// word-select frame table (`ACIA_Serial_Params`, lines 198–207), the transmitter's TDR→TSR transfer at
// the bit clock (`ACIA_Write_TDR`/`ACIA_Prepare_TX`, lines 895–922: TDRE clears on the write and
// returns when the bit clock moves the byte; a second write replaces TDR in place), the level's causes
// (`ACIA_UpdateIRQ`: `RIE` and `RDRF`/`DCD`/overrun), `CTS` inhibiting `TDRE` only when high
// (`ACIA_Read_SR`), and the master reset's cleared state (`ACIA_MasterReset`: `TDRE` set, receiver
// idle, overrun clear, `IRQ` high). One deliberate divergence, stated in
// `Acia6850.CompleteCharacter`: Hatari latches the overrun and only *shows* `OVRN` when the data
// register is read; this model sets the bit at the instant the word is lost, which is the
// datasheet's sentence — "an overrun error occurs when a received word is due to be transferred to
// the receive buffer, but the receive buffer is full". Nothing in the corpus reads status between
// the loss and the read, but the two answers differ for a program that does.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class AciaChecks
{
    /// <summary>One character at ÷64 for 8N1: 10 bits × 64 ticks a bit at 500 kHz ÷ 64 (design §2).</summary>
    const long CharacterDiv64 = 40_960;

    /// <summary>One character at ÷16 for 8N1: 10 bits × 64 ticks a bit at 500 kHz ÷ 16 (design §5.3).</summary>
    const long CharacterDiv16 = 10_240;

    /// <summary>One bit at ÷64: 64 ticks a bit × 64, the bit clock that moves TDR to TSR.</summary>
    const long BitDiv64 = 4_096;

    /// <summary>One bit at ÷16: 64 ticks a bit × 16, the bit clock that moves TDR to TSR.</summary>
    const long BitDiv16 = 1_024;

    /// <summary>EmuTOS's second control write: <c>RIE | RLTID | DIV64 | D8N1S</c>.</summary>
    const byte EmuTosControl = 0x96;

    /// <summary>The same settings at ÷16, receive interrupt disabled (MIDI's link).</summary>
    const byte MidiControl = 0x15;

    /// <summary>÷64, 8N1, receive interrupt disabled — the control run's register.</summary>
    const byte NoInterruptControl = 0x16;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-acia — #145: the MC6850 as a part, one class and two instances");
        Console.WriteLine();

        TheMasterReset();
        TheTransmitter();
        TheReceiver();
        TheInterruptIsALevel();
        TheSecondInstance();
        TheDivisorArithmetic();
        TheUnprogrammedGate();
        TheMachineCarriesThePart();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "acia PASS" : $"acia FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. The master reset — `$03` answers `$02`, and a bus write is the only reset the part has.
    // =========================================================================================
    static void TheMasterReset()
    {
        Console.WriteLine("The master reset — EmuTOS's $03 then $96, and the status between them");

        var bench = new Bench();
        long at = 1_000;

        bench.Write(0x00, 0x03, at);                 // ACIA_RESET, at $FFFC00
        int status = bench.Read(0x00, at);
        int alias = bench.Read(0x01, at);            // the odd byte: the same register (RS is bit 1)

        Check(status == 0x02,
            "after the master reset a status read answers $02 (TDRE only)",
            $"status ${status:x2} at {at} — expected $02");
        Check(alias == status,
            "the odd address mirrors the register — $FFFC01 answers what $FFFC00 does",
            $"$FFFC01 answered ${alias:x2} against $FFFC00's ${status:x2}");
        Check(!bench.Keyboard.Programmed,
            "the reset leaves no divisor programmed — the part accepts no character",
            $"programmed={bench.Keyboard.Programmed}, divisor={bench.Keyboard.Divisor}");

        bench.Write(0x00, EmuTosControl, at + 10);
        int after = bench.Read(0x00, at + 20);

        Check(bench.Keyboard.Programmed && bench.Keyboard.Divisor == 64,
            "EmuTOS's $96 programs the ÷64 field",
            $"programmed={bench.Keyboard.Programmed}, divisor={bench.Keyboard.Divisor}");
        Check(bench.Keyboard.CharacterTicks == CharacterDiv64,
            "and one character is 40 960 ticks of the 32 MHz oscillator",
            $"CharacterTicks={bench.Keyboard.CharacterTicks} — expected {CharacterDiv64}");
        Check(after == 0x02,
            "with the receiver enabled and nothing pending, the status is still $02",
            $"status ${after:x2} — RIE set, RDRF clear, IRQ level low");
    }

    // =========================================================================================
    // 2. The transmitter — TDRE clears on the write and returns one bit time later, at the bit clock.
    // =========================================================================================
    static void TheTransmitter()
    {
        Console.WriteLine();
        Console.WriteLine("The transmitter — TDRE clears on the write and returns one bit later, when TDR moves to TSR");

        var bench = new Bench();
        long write = 4_000;
        bench.Write(0x00, EmuTosControl, write - 100);
        bench.Write(0x02, 0x80, write);              // the first byte of the reset command

        int immediate = bench.Read(0x00, write);
        int justBefore = bench.Read(0x01, write + BitDiv64 - 1);
        int exactly = bench.Read(0x00, write + BitDiv64);

        Check((immediate & 0x02) == 0,
            "TDRE is clear immediately after the data write",
            $"status ${immediate:x2} at the write's own instant {write} — TDRE bit 1 is 0");
        Check((justBefore & 0x02) == 0,
            "and stays clear one tick before the bit clock",
            $"status ${justBefore:x2} at {write + BitDiv64 - 1} — one tick before the bit clock");
        Check((exactly & 0x02) != 0,
            "and is set at write + 4 096 — one bit time, the TDR→TSR transfer (Hatari ACIA_Prepare_TX)",
            $"status ${exactly:x2} at {write + BitDiv64} — TDRE bit 1 is 1");

        Check(bench.Peer.Transmits.Count == 1
              && bench.Peer.Transmits[0].Value == 0x80
              && bench.Peer.Transmits[0].Instant == write,
            "the character reached the peer's RXD once, dated at the write's instant",
            bench.Peer.Transmits.Count == 0
                ? "no transmit recorded"
                : $"{bench.Peer.Transmits.Count} character(s), first ${bench.Peer.Transmits[0].Value:x2} at {bench.Peer.Transmits[0].Instant}");

        // The same row on the alias and the data register's odd byte: $FFFC03 is $FFFC02.
        long secondWrite = write + CharacterDiv64;
        bench.Write(0x03, 0x01, secondWrite);   // the second byte of the reset command
        bench.Run(secondWrite + BitDiv64 + 1);
        Check(bench.Peer.Transmits.Count == 2
              && bench.Peer.Transmits[1].Value == 0x01
              && bench.Peer.Transmits[1].Instant == secondWrite,
            "the second byte goes through the data register's alias — $FFFC03 is $FFFC02",
            $"{bench.Peer.Transmits.Count} character(s), last ${bench.Peer.Transmits[^1].Value:x2} at {bench.Peer.Transmits[^1].Instant}");

        int late = bench.Read(0x01, write + 100_000);
        Check((late & 0x02) != 0,
            "a late poll reads it set, because the bit is the arithmetic and not a latch",
            $"status ${late:x2} at {write + 100_000}");

        // TDR overwrite: a write while TDRE is clear replaces the byte in place, the deadline and the
        // original write instant stand — Hatari's ACIA_Write_TDR while the bit timer runs.
        var over = new Bench();
        long overWrite = 12_000;
        over.Write(0x00, EmuTosControl, overWrite - 100);
        over.Write(0x02, 0x80, overWrite);
        over.Write(0x02, 0x01, overWrite + 1);
        int overNow = over.Read(0x00, overWrite + 2);
        over.Run(overWrite + BitDiv64 + 1);
        int overAfter = over.Read(0x00, overWrite + BitDiv64);

        Check((overNow & 0x02) == 0 && (overAfter & 0x02) != 0
              && over.Peer.Transmits.Count == 1
              && over.Peer.Transmits[0].Value == 0x01
              && over.Peer.Transmits[0].Instant == overWrite,
            "a second write while TDRE is clear overwrites TDR: only $01 reaches the peer, at the first write's deadline",
            $"status ${overNow:x2} at +2, ${overAfter:x2} at +{BitDiv64}; {over.Peer.Transmits.Count} transmit(s), value ${(over.Peer.Transmits.Count > 0 ? over.Peer.Transmits[0].Value : 0):x2} at {(over.Peer.Transmits.Count > 0 ? over.Peer.Transmits[0].Instant : -1)}");

        // Word-select 0 is 7E2: start + 7 data + parity + 2 stop = 11 bits = 45 056 ticks at ÷64; the
        // receive load follows the same frame (CharacterTicks is shared).
        const long Frame11Div64 = 45_056;
        var wide = new Bench();
        long wideWrite = 20_000;
        wide.Write(0x00, 0x02, wideWrite - 100);            // ÷64, 7E2 (WS = 0)
        wide.Write(0x02, 0x55, wideWrite);
        Check(wide.Keyboard.CharacterTicks == Frame11Div64,
            "with 7E2 programmed (word-select 0) a character is eleven bits — 45 056 ticks at ÷64",
            $"CharacterTicks={wide.Keyboard.CharacterTicks} — expected {Frame11Div64}");
        int wideImmediate = wide.Read(0x00, wideWrite);
        int wideBit = wide.Read(0x00, wideWrite + BitDiv64);
        wide.Offer(0x1D, wideWrite + 10_000);
        int wideBefore = wide.Read(0x00, wideWrite + 10_000 + Frame11Div64 - 1);
        wide.Run(wideWrite + 10_000 + Frame11Div64);
        int wideAt = wide.Read(0x00, wideWrite + 10_000 + Frame11Div64);
        Check((wideImmediate & 0x02) == 0 && (wideBit & 0x02) != 0
              && (wideBefore & 0x01) == 0 && (wideAt & 0x01) != 0,
            "7E2's bit clock is still 4 096 and its receive load lands 45 056 ticks after the offer",
            $"status ${wideImmediate:x2} at the write, ${wideBit:x2} at +{BitDiv64}; receive status ${wideBefore:x2} one tick before +{Frame11Div64}, ${wideAt:x2} at it");
    }

    // =========================================================================================
    // 3. The receiver — one byte, one character late, and the new word lost when the old is there.
    // =========================================================================================
    static void TheReceiver()
    {
        Console.WriteLine();
        Console.WriteLine("The receiver — a character loads one character after the peer starts");

        var bench = new Bench();
        long start = 8_000;
        bench.Write(0x00, EmuTosControl, start - 100);
        bench.Offer(0x1D, start);

        int beforeLoad = bench.Read(0x00, start + CharacterDiv64 - 1);
        bench.Run(start + CharacterDiv64);
        int atLoad = bench.Read(0x00, start + CharacterDiv64);
        int byteRead = bench.Read(0x02, start + CharacterDiv64);

        Check((beforeLoad & 0x01) == 0,
            "nothing is in the register one tick before the character ends",
            $"status ${beforeLoad:x2} at {start + CharacterDiv64 - 1} — RDRF clear");
        Check((atLoad & 0x01) != 0,
            "RDRF sets at start + 40 960",
            $"status ${atLoad:x2} at {start + CharacterDiv64} — RDRF set");
        Check(byteRead == 0x1D,
            "the register holds the byte the peer sent",
            $"data ${byteRead:x2} — expected $1D");
        int afterRead = bench.Read(0x00, start + CharacterDiv64 + 1);
        Check((afterRead & 0x01) == 0,
            "reading the register clears RDRF",
            $"status ${afterRead:x2} after the read — RDRF clear");

        // A second character while the first is still in the register: the new word is lost, the old
        // one stays, and OVRN latches — the datasheet's sentence, "neither the receive buffer nor the
        // RSR is overwritten" (research/standard-parts-implementation.md §5.2).
        var full = new Bench();
        long first = 10_000;
        full.Write(0x00, EmuTosControl, first - 100);
        full.Offer(0x1D, first);
        full.Run(first + CharacterDiv64);                 // the register is full from here
        long secondStart = first + CharacterDiv64 + 1;
        full.Offer(0x1E, secondStart);
        full.Run(secondStart + CharacterDiv64);
        long secondLoad = secondStart + CharacterDiv64;

        int overrun = full.Read(0x00, secondLoad);
        int kept = full.Read(0x02, secondLoad + 1);
        int cleared = full.Read(0x00, secondLoad + 2);

        Check((overrun & 0x01) != 0 && (overrun & 0x20) != 0,
            "a word arriving while the register is full sets OVRN and leaves RDRF set",
            $"status ${overrun:x2} at {secondLoad} — RDRF and OVRN");
        Check(full.Keyboard.Received == 0x1D && full.Keyboard.OverrunsLost == 1,
            "the old byte stays and the new one is the one lost",
            $"register ${full.Keyboard.Received:x2} (expected $1D), lost={full.Keyboard.OverrunsLost} (expected 1)");
        Check(kept == 0x1D,
            "reading the register after the overrun answers the old byte",
            $"data ${kept:x2} — expected $1D");
        Check((cleared & 0x20) == 0,
            "and clears OVRN with it",
            $"status ${cleared:x2} after the read — OVRN clear");
    }

    // =========================================================================================
    // 4. IRQ — the datasheet's level, not a pulse, and only with RIE set.
    // =========================================================================================
    static void TheInterruptIsALevel()
    {
        Console.WriteLine();
        Console.WriteLine("IRQ — a level into GPIP4, held while the cause is present and enabled");

        var bench = new Bench();
        long start = 12_000;
        bench.Write(0x00, EmuTosControl, start - 100);   // RIE set
        bench.Offer(0x53, start);
        long load = start + CharacterDiv64;
        bench.Run(load);

        int first = bench.Read(0x00, load);
        int second = bench.Read(0x01, load + 1);

        Check((first & 0x80) != 0 && (second & 0x80) != 0,
            "with a byte pending and RIE set, status bit 7 is set on both reads",
            $"status ${first:x2} then ${second:x2} — bit 7 mirrors the pin");
        Check(bench.Peer.Interrupts.Count == 1
              && bench.Peer.Interrupts[0].Level
              && bench.Peer.Interrupts[0].Instant == load,
            "the pin rose once, at the load instant — a level has one edge, not one per read",
            bench.Peer.Interrupts.Count == 0
                ? "no level change recorded"
                : $"{bench.Peer.Interrupts.Count} change(s), first {(bench.Peer.Interrupts[0].Level ? "high" : "low")} at {bench.Peer.Interrupts[0].Instant}");

        long read = load + 10;
        bench.Read(0x02, read);

        Check(bench.Peer.Interrupts.Count == 2
              && !bench.Peer.Interrupts[^1].Level
              && bench.Peer.Interrupts[^1].Instant == read,
            "reading the byte drops the pin, at the read's instant",
            bench.Peer.Interrupts.Count < 2
                ? $"{bench.Peer.Interrupts.Count} change(s) recorded"
                : $"{bench.Peer.Interrupts.Count} change(s), last {(bench.Peer.Interrupts[^1].Level ? "high" : "low")} at {bench.Peer.Interrupts[^1].Instant}");

        var quiet = new Bench();
        long quietStart = 16_000;
        quiet.Write(0x00, NoInterruptControl, quietStart - 100);   // RIE clear
        quiet.Offer(0x38, quietStart);
        quiet.Run(quietStart + CharacterDiv64);
        int quietStatus = quiet.Read(0x00, quietStart + CharacterDiv64);

        Check((quietStatus & 0x01) != 0 && (quietStatus & 0x80) == 0,
            "with RIE clear the byte still loads, and the pin never rises",
            $"status ${quietStatus:x2} — RDRF set, IRQ bit 7 clear");
        Check(!quiet.Keyboard.IrqAsserted && quiet.Peer.Interrupts.Count == 0,
            "and no level change was ever driven",
            $"IrqAsserted={quiet.Keyboard.IrqAsserted}, {quiet.Peer.Interrupts.Count} change(s)");
    }

    // =========================================================================================
    // 5. The second instance — $FFFC04/$FFFC06, the same class, nobody behind it.
    // =========================================================================================
    static void TheSecondInstance()
    {
        Console.WriteLine();
        Console.WriteLine("The second instance — $FFFC04/$FFFC06 answer as a part with no peer");

        var bench = new Bench();
        long at = 60_000;

        bench.Write(0x00, EmuTosControl, at - CharacterDiv64 - 100);   // the keyboard will be full at `at`
        bench.Offer(0x41, at - CharacterDiv64);
        bench.Run(at);

        int midiStatus = bench.Read(0x04, at);
        int midiAlias = bench.Read(0x05, at);
        int midiData = bench.Read(0x06, at);
        int midiDataAlias = bench.Read(0x07, at);
        int keyboardStatus = bench.Read(0x00, at);

        Check((keyboardStatus & 0x01) != 0,
            "the keyboard's register is full at this instant — the control",
            $"$FFFC00 answered ${keyboardStatus:x2}, RDRF set");
        Check(midiStatus == 0x02 && midiAlias == 0x02,
            "$FFFC04 answers $02: TDRE set, RDRF never",
            $"$FFFC04 answered ${midiStatus:x2}, $FFFC05 ${midiAlias:x2} — expected $02");
        Check(midiData == 0x00 && midiDataAlias == 0x00,
            "$FFFC06 answers $00: nothing was received",
            $"$FFFC06 answered ${midiData:x2}, $FFFC07 ${midiDataAlias:x2} — expected $00");
        Check((midiStatus & 0x80) == 0 && !bench.Midi.IrqAsserted,
            "and its IRQ pin never rises — no peer, and no receive cause",
            $"$FFFC04 bit 7 is {(midiStatus & 0x80) != 0}, IrqAsserted={bench.Midi.IrqAsserted}");
        Check(bench.Midi.Reads > 0 && bench.Keyboard.Received == 0x41 && midiData == 0x00,
            "the two instances have their own register files — the keyboard's byte is not at $FFFC06",
            $"keyboard register ${bench.Keyboard.Received:x2}, $FFFC06 ${midiData:x2}, MIDI reads={bench.Midi.Reads}");
    }

    // =========================================================================================
    // 6. The divisor field — the same class at ÷16 has a 1 024-tick bit and a 10 240-tick character.
    // =========================================================================================
    static void TheDivisorArithmetic()
    {
        Console.WriteLine();
        Console.WriteLine("The divisor field — $15 is MIDI's ÷16, one bit 1 024 and a character 10 240");

        var bench = new Bench();
        long write = 24_000;
        bench.Write(0x04, MidiControl, write - 100);
        bench.Write(0x06, 0x90, write);

        int immediate = bench.Read(0x04, write);
        int justBefore = bench.Read(0x04, write + BitDiv16 - 1);
        int exactly = bench.Read(0x04, write + BitDiv16);

        Check(bench.Midi.Divisor == 16 && bench.Midi.CharacterTicks == CharacterDiv16,
            "$15 programs ÷16, and the character is the design's 10 240 ticks",
            $"divisor={bench.Midi.Divisor}, CharacterTicks={bench.Midi.CharacterTicks} — expected 16 and {CharacterDiv16}");
        Check((immediate & 0x02) == 0,
            "TDRE clears on the MIDI part's own write",
            $"status ${immediate:x2} at {write}");
        Check((justBefore & 0x02) == 0 && (exactly & 0x02) != 0,
            "and returns at write + 1 024 — one bit at ÷16, not the character's 10 240",
            $"status ${justBefore:x2} at {write + BitDiv16 - 1}, ${exactly:x2} at {write + BitDiv16}");

        var one = new Bench();
        one.Write(0x00, 0x14, 26_000);                   // field 00: ÷1, word-select 5 (8N1)
        Check(one.Keyboard.Divisor == 1 && one.Keyboard.CharacterTicks == 640,
            "field 00 with 8N1 is ÷1 — 640 ticks a character, the fourth state's neighbours all being divisors",
            $"divisor={one.Keyboard.Divisor}, CharacterTicks={one.Keyboard.CharacterTicks} — expected 1 and 640");
    }

    // =========================================================================================
    // 7. The unprogrammed gate — no divisor, no character: the boot's $F1 cannot arrive early.
    // =========================================================================================
    static void TheUnprogrammedGate()
    {
        Console.WriteLine();
        Console.WriteLine("The unprogrammed gate — a byte offered with no divisor is dropped");

        var bench = new Bench();
        long at = 28_000;
        bench.Offer(0xF1, at);
        bench.Run(at + CharacterDiv64);

        int status = bench.Read(0x00, at + CharacterDiv64);
        int data = bench.Read(0x02, at + CharacterDiv64);

        Check(bench.Keyboard.UnprogrammedDrops == 1,
            "a byte offered before any divisor is programmed is dropped, and counted",
            $"dropped={bench.Keyboard.UnprogrammedDrops} — expected 1");
        Check((status & 0x01) == 0 && data == 0x00,
            "nothing reached the receive register",
            $"status ${status:x2}, data ${data:x2} — RDRF clear");
        Check(bench.Peer.Transmits.Count == 0,
            "and the transmitter is not programmed either — the write is dropped too",
            $"{bench.Peer.Transmits.Count} character(s) transmitted");

        bench.Write(0x02, 0x80, at + 50_000);
        Check(bench.Peer.Transmits.Count == 0 && bench.Keyboard.UnprogrammedDrops == 2,
            "a data write with no divisor is dropped like a received byte",
            $"transmits={bench.Peer.Transmits.Count}, dropped={bench.Keyboard.UnprogrammedDrops} — expected 0 and 2");

        bench.Write(0x00, EmuTosControl, at + 60_000);
        bench.Offer(0xF1, at + 70_000);
        bench.Run(at + 70_000 + CharacterDiv64);
        int programmed = bench.Read(0x00, at + 70_000 + CharacterDiv64);

        Check((programmed & 0x01) != 0 && bench.Keyboard.Received == 0xF1,
            "after $96 the same byte loads — the gate is the control register's state",
            $"status ${programmed:x2}, register ${bench.Keyboard.Received:x2} — expected RDRF set and $F1");
    }

    // =========================================================================================
    // 8. Row 7 of the ticket, the half a check can hold: the machine carries the part (#149).
    // =========================================================================================
    static void TheMachineCarriesThePart()
    {
        Console.WriteLine();
        Console.WriteLine("The machine — the part is wired in, and its reset state is the datasheet's");

        var machine = new TheST.Machine.Machine();
        long at = 1_000;
        machine.Controllers.Register(0x00, 0x03, true, at);              // master reset
        ushort status = machine.Controllers.Register(0x00, 0x00, false, at);
        ushort data = machine.Controllers.Register(0x02, 0x00, false, at);

        Check(status == 0x02 && data == 0x00,
            "Machine.Controllers answers $02 / $00 out of the part, not the stub — #149's wiring",
            $"$FFFC00 ${status:x2}, $FFFC02 ${data:x2}; the boot's own pair is quoted on #149");
    }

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

    /// <summary>
    /// One engine, the two parts over the machine's eight-address window, and the keyboard's peer.
    /// MIDI's peer is nobody — the constructor is handed no signals, which is the state of this
    /// machine with no MIDI cable in it (`design/input-path.md` §2).
    /// </summary>
    sealed class Bench
    {
        public Bench()
        {
            Peer = new Peer();
            Keyboard = new Acia6850(Engine, TheST.Machine.Machine.ControllersId, "U201 ACIA",
                Channels.KeyboardAciaReceive, Channels.KeyboardAciaTransmit, Peer);
            Midi = new Acia6850(Engine, TheST.Machine.Machine.ControllersId, "U200 MIDI ACIA",
                Channels.MidiAciaReceive, Channels.MidiAciaTransmit, null);
            Engine.Add(Keyboard);
            Engine.Add(Midi);
            Keyboard.Launch();
            Midi.Launch();
        }

        public Engine Engine { get; } = new();

        public Peer Peer { get; }

        public Acia6850 Keyboard { get; }

        public Acia6850 Midi { get; }

        public void Run(long until) => Engine.Run(until);

        /// <summary>
        /// One register access over the machine's window: bit 2 picks the instance, bits 1–0 the
        /// part's own register with its byte-lane alias — the decode `Controllers` will own.
        /// </summary>
        public ushort Access(int offset, ushort value, bool isWrite, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            Acia6850 part = (offset & 0x04) != 0 ? Midi : Keyboard;
            ushort answer = part.Register(offset & 0x03, value, isWrite, instant);
            Engine.Run(instant);
            return answer;
        }

        public void Write(int offset, ushort value, long at) => Access(offset, value, true, at);

        public ushort Read(int offset, long at) => Access(offset, 0, false, at);

        /// <summary>The keyboard's peer starts a character — the one way into the receive path.</summary>
        public void Offer(byte value, long at)
        {
            long instant = Math.Max(at, Engine.MachineTime);
            Keyboard.Receive(value, instant);
            Engine.Run(instant);
        }
    }

    /// <summary>The link's other end, as a double: what left the part, and the IRQ pin's level.</summary>
    sealed class Peer : IAciaSignals
    {
        public List<(byte Value, long Instant)> Transmits { get; } = [];

        public List<(bool Level, long Instant)> Interrupts { get; } = [];

        public void Transmit(byte value, long instant) => Transmits.Add((value, instant));

        public void Interrupt(bool asserted, long instant) => Interrupts.Add((asserted, instant));
    }
}
#endif
