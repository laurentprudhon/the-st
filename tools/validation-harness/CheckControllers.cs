#if DEBUG
// ============================================================================================
// check-controllers — #146's keyboard on the wire, and #147's pointer, stick and port block.
//
// **The chip is in `Machine` since #149.** `Machine.Controllers` is `Controllers` — the two ACIAs, the
// transposed firmware, the matrix — and the boot pair moved when it landed: a part whose TDRE is
// held for a bit time makes EmuTOS's second `ikbd_writew($8001)` write spin, and the pair #149
// reports is the transmitter's. Row 9 is the wiring row (the part is the member, and TDRE is held
// until the bit clock moves TDR to TSR); the boot pair, quoted in the resolution comment, is the acceptance.
//
// **The expected instants are arithmetic, written as literals.** An eight-data-bit, no-parity,
// one-stop character is ten bits × 640 ticks a bit ÷ 64 = 40 960 ticks, in each direction — the
// wire's character time is the ACIA's programmed divisor (40 960 at ÷64, 10 240 at ÷16, 640 at ÷1)
// and the word-select frame (`Acia6850.CharacterTicks`, Hatari's `ACIA_Serial_Params`). A byte the
// host writes reaches the IKBD one character later (the ACIA's seam), and the IKBD's reply loads the
// ACIA one character after that. TDRE returns one bit time after the write (4 096 ticks at ÷64),
// when the bit clock moves TDR to the shift register.
// A column is 44 µs = 1 408 ticks (`design/input-path.md` §5.2, derived, K1 open). Nothing here is
// read back from the model's own constants.
//
// **Oracle comparison, read and not run** (`hatari/src/ikbd.c`, `sdl/keymap.c`):
//   - the command table's parameter counts (`ikbd.c`'s `IKBD_Cmd_*` arms) agree row for row;
//   - the reset answer is `$F1` after a delay: Hatari's `IKBD_RESET_CYCLES` is 502 000 cycles
//     (≈62.8 ms, `:108`, `:637-651`); this model's is one character, which is §5.1's model choice
//     and the reason row 1 asserts the character and not 63 ms;
//   - the matrix scan is **Hatari's silence**, not its dissent: `IKBD_PressSTKey` writes the
//     scan code into the ring on the host event (`:1743-1765`) and the file has no scan at all.
//     The model walks the matrix because the owner asked for the machine's own shape (§5.2);
//   - the buffers are Hatari's numbers in effect and this firmware's in size: 7 usable in,
//     21 cells / 20 usable out (research §7.5, `:1743` and the ROM's `$FD34`);
//   - the clock is Hatari's shape exactly (`Clock[6]` packed BCD, no tick while month = 0, cold
//     clears / warm keeps), and our tick is arithmetic on the machine's clock rather than
//     Hatari's per-VBL accumulation (`:1100-1195`, `:2384-2460`).
//
// **The table's count is the one claim this check corrects.** The design says the ROM's 120-cell
// table has 94 non-zero entries; the ROM's own data (the 96 bytes at `$F311`, the four modifier
// codes at `$F206`) carries **95**, and that set is exactly the 95 scan codes `keymap.c` names.
// Row 13 asserts the bijection and would fail on a 94-entry table.
//
// ---- #147: the pointer, the stick, the reset window's latches and the port block -------------
//
// **Oracle comparison, read and not run** (`hatari/src/ikbd.c`, `joy.c`, the Atari guide vendored at
// `steemsse-V4.2.0_R10/3rdparty/doc/IKBD Atari Corp.txt`):
//   - the record's header order is the guide's: `%111110xy` with **y the right button and x the
//     left** (`:67-72`), i.e. `$F8 | (right << 0) | (left << 1)`, which is EmuTOS's
//     `RIGHT_BUTTON_DOWN 0x01` / `LEFT_BUTTON_DOWN 0x02`;
//   - **ΔY's sense is a set command**: `$10` (the default) makes "motion toward the user positive"
//     and `$0F` inverts it (the guide `:354-370`). The host's `dy` grows downward, so the default
//     reports it unchanged — ADR 0017 §3.4's sentence "ΔY is negated on the way in" is corrected by
//     this stage's record (the design's own §5.2 sentence — "up the screen negative" — is the guide's);
//   - the ±127 split, the threshold that never trades resolution and the accumulation while a record
//     is in flight are the guide's `:56-79`;
//   - the stick's record is `%1111111x` then `%x000yyyy` (trigger bit 7, directions 0–3 up, down,
//     left, right — `:110-118`), the interrogation is `$FD` + two (`:120-131`), monitoring is a pair
//     `%000000xy` / `%nnnnmmmm` at the rate the byte names (`:440-450`), fire monitoring is eight
//     samples to a byte (`:452-466`), and `$1A` switches both off (`:487-495`);
//   - the reset window's two latches are **Hatari's** (`IKBD_Cmd_RelMouseMode`'s
//     `bMouseEnabledDuringReset` at `:1960-1968`, `IKBD_Cmd_ReturnJoystickAuto`'s two arms at
//     `:2221-2239`, `IKBD_CheckResetDisableBug` at `:1818-1848`), ruled into the model by the owner
//     (§5.3, "model it"), because the ROM keeps two independent mode bytes and the guide's own
//     power-up paragraph names both reporting modes at once;
//   - the port block answers **the empty port** (`joy.c:403-417` and `:585-599`), and its two word
//     registers refuse a byte access as a bus error — the rule row 27 measures;
//   - Hatari has **no quadrature pair**: `IKBD_SendRelMousePacket` accumulates `DeltaX/DeltaY` in its
//     own fields (`:1384-1450`) and `Joy_StePadButtons*` reads a host configuration. The model holds
//     the port's four lines and walks the pairs, on the owner's instruction (§5.2).
//
// **Two premises this check measures and corrects, both stated where they are asserted**: the
// ticket's row 5 says a `$08` + `$14` pair outside the window "reports mouse only" — it reports the
// **stick** only, because `$14` makes port 0 a stick (`IKBD_Cmd_ReturnJoystickAuto` sets
// `MouseMode = AUTOMODE_OFF`, and the guide: "any mouse command then causes port 0 to again be
// scanned as if it were a mouse"); and the reset window's length is the reset's own instant (#146's
// measurement), so rows 25 and 26 drive the two latches through the command sink — the wire's own
// 1.28 ms a byte cannot reach an instantaneous window (design §5.3's recorded coupling, K4 open).
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class ControllersChecks
{
    /// <summary>One character at ÷64: 10 bits × 640 ticks a bit at 500 kHz ÷ 64 (design §2).</summary>
    const long Char = 40_960;

    /// <summary>The column block's 44 µs at 32 MHz — derived, K1 open (design §5.2).</summary>
    const long Column = 1_408;

    /// <summary>
    /// The reset window's length, spelled here and not read from the model: 502 000 CPU cycles at 8 MHz is
    /// 2 008 000 engine ticks (`hatari/src/ikbd.c:108`, four ticks a clock). The model's own constant is
    /// asserted against this one, so a shortened window cannot move its own expectation with it (#238).
    /// </summary>
    const long Window = 2_008_000;


    /// <summary>One second of the 32 MHz clock.</summary>
    const long Second = 32_000_000;

    /// <summary>EmuTOS's second control write: <c>RIE | RLTID | DIV64 | D8N1S</c> (check-acia's constant).</summary>
    const byte EmuTosControl = 0x96;

    /// <summary>The ROM's scan-code table at <c>$F311</c>: 96 bytes, drive lines 4–15 (see row 13).</summary>
    static readonly byte[] RomTable =
    [
        0x00, 0x00, 0x3B, 0x3C, 0x3D, 0x00, 0x00, 0x00,
        0x3E, 0x01, 0x02, 0x0F, 0x10, 0x1E, 0x60, 0x2C,
        0x3F, 0x03, 0x04, 0x11, 0x12, 0x1F, 0x20, 0x2D,
        0x40, 0x05, 0x06, 0x13, 0x14, 0x21, 0x2E, 0x2F,
        0x41, 0x07, 0x08, 0x15, 0x22, 0x23, 0x30, 0x31,
        0x42, 0x09, 0x0A, 0x16, 0x17, 0x24, 0x25, 0x32,
        0x43, 0x0B, 0x0C, 0x18, 0x19, 0x26, 0x33, 0x39,
        0x44, 0x0D, 0x29, 0x1A, 0x1B, 0x27, 0x34, 0x3A,
        0x62, 0x0E, 0x53, 0x52, 0x2B, 0x1C, 0x28, 0x35,
        0x61, 0x48, 0x47, 0x4B, 0x50, 0x4D, 0x6D, 0x70,
        0x63, 0x64, 0x67, 0x68, 0x6A, 0x6B, 0x6E, 0x71,
        0x65, 0x66, 0x69, 0x4A, 0x6C, 0x4E, 0x6F, 0x72,
    ];

    /// <summary>The 95 scan codes Hatari's key map names (<c>keymap.c</c>'s default arm + <c>ikbd.h</c>).</summary>
    static readonly byte[] HatariNamed =
    [
        0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08,
        0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10,
        0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18,
        0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20,
        0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28,
        0x29, 0x2A, 0x2B, 0x2C, 0x2D, 0x2E, 0x2F, 0x30,
        0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x38, 0x39,
        0x3A, 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41,
        0x42, 0x43, 0x44, 0x47, 0x48, 0x4A, 0x4B, 0x4D,
        0x4E, 0x50, 0x52, 0x53, 0x60, 0x61, 0x62, 0x63,
        0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B,
        0x6C, 0x6D, 0x6E, 0x6F, 0x70, 0x71, 0x72,
    ];

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-controllers — #146: the keyboard on the wire, the ROM transposed");
        Console.WriteLine();

        TheResetHandshake();
        TheBadResetParameter();
        TheSilentSixAndTheReply();
        TheAbandonKeepsTheParserAligned();
        TheScanTypesMakeAndBreak();
        TheTwoBuffersAndTheirDropRules();
        TheClock();
        TheCoreDoorIsSilent();
        ThePartIsTheMachines();
        TheColumnIsTheLatency();
        TheStuckKeyScanPrecedesTheVersion();
        TheDebounceResamplesRatherThanReports();
        TheTableIsHatariKeys();
        TheScanIsOneResumeAColumn();
        ThePointerRecord();
        TheStickSharesTheButtonLine();
        TheYOrigin();
        TheSplitAndTheWholeDrop();
        TheGrayWalkAndTheFlick();
        TheTrackingRequirement();
        TheStickEvent();
        TheInterrogation();
        TheSecondPort();
        TheMonitoringMode();
        TheTriggerMonitoring();
        TheResumeEpilogue();
        TheResetWindowLatches();
        TheBothDisabledRule();
        TheWindowIsSilent();
        ThePortBlock();
        ThePortBlockDecode();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "controllers PASS" : $"controllers FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // Row 1. `$80 $01` answers `$F1` at the boot timer's expiry, 502 000 cycles later — not one
    // character (ikbd.c:617 arms it, :637-651 sends it; #238).
    // =========================================================================================
    static void TheResetHandshake()
    {
        Console.WriteLine("1. The reset handshake — $80 $01, and $F1 at the boot timer's 502 000 cycles");

        var bench = new Bench();
        long program = 1_000;
        bench.Program(program);

        Check(Controllers.ResetWindowTicks == Window,
            "the model's window is the reference's 502 000 cycles — spelled here, not read from the model",
            $"Controllers.ResetWindowTicks {Controllers.ResetWindowTicks}, the reference's {Window} ticks (502 000 × 4)");

        long first = program + 200;
        long second = first + Char;             // the host polls TDRE; one character after $80
        long lands = second + Char;             // the command byte's own character on the wire
        long timer = lands + Window;            // the boot timer's expiry: the window closes, $F1 goes

        bench.Send(0x80, first);
        bench.Send(0x01, second);

        int before = bench.Status(timer - 1);   // nothing may arrive before the timer
        long cursor = timer;
        byte answer = Await(bench, ref cursor); // the greeting, one line time behind the queue
        long late = cursor - timer;
        int consumed = bench.Status(cursor + 1);

        Check((before & 0x01) == 0 && answer == 0xF1 && late <= 2 * Char,
            "$80 $01 answers $F1 at the boot timer's expiry — 502 000 cycles, not a character",
            $"$80 at {first}, $01 at {second}, the command lands {lands}, the timer expires {timer} " +
            $"({timer - lands} ticks after the landing); RDRF clear at {timer - 1}, $F1 read at {cursor} ({late} ticks later)");
        Check(bench.Chip.Resets == 1 && (consumed & 0x01) == 0,
            "the reset ran once and reading the byte clears RDRF",
            $"resets={bench.Chip.Resets}, status ${consumed:x2} after the read");
        Check(!bench.Chip.ResetWindowOpen && bench.Chip.ResetWindowClosesAt == timer,
            "the window closed at the timer's own instant — the same one that sent $F1",
            $"open now={bench.Chip.ResetWindowOpen}, closed at {bench.Chip.ResetWindowClosesAt} — the timer was armed for {timer}");
    }

    // =========================================================================================
    // Row 2. `$80 $XX`, `XX ≠ $01`: nothing answers, and the byte is consumed.
    // =========================================================================================
    static void TheBadResetParameter()
    {
        Console.WriteLine();
        Console.WriteLine("2. A reset whose parameter is not $01 — consumed, and nothing answers");

        var bench = new Bench();
        long program = 1_000;
        bench.Program(program);

        long first = program + 200;
        long second = first + Char;
        bench.Send(0x80, first);
        bench.Send(0x2A, second);

        long lands = second + Char;
        int early = bench.Status(lands + 2 * Char);
        int late = bench.Status(lands + 4 * Char);

        Check(bench.Chip.Resets == 0 && (early & 0x01) == 0 && (late & 0x01) == 0,
            "$80 $2A answers nothing and starts no reset — RDRF stays clear for four characters",
            $"resets={bench.Chip.Resets}, status ${early:x2} at {lands + 2 * Char}, ${late:x2} at {lands + 4 * Char}");
        Check(bench.Chip.BufferCount == 0,
            "and the parameter is consumed — the command buffer is empty again",
            $"buffer count={bench.Chip.BufferCount}");
    }

    // =========================================================================================
    // Row 3. The desktop's six silent writes, then a $1C that still answers.
    // =========================================================================================
    static void TheSilentSixAndTheReply()
    {
        Console.WriteLine();
        Console.WriteLine("3. The desktop's six writes — zero bytes, and $1C still answers $FC + 6");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        byte[] desktop = [0x12, 0x08, 0x0B, 0x01, 0x01, 0x10, 0x07, 0x00];
        long write = at + 200;
        foreach (byte value in desktop)
        {
            bench.Send(value, write);
            write += Char;
        }

        long after = write;
        int quiet = bench.Status(after);
        long sent = bench.Chip.BytesSent;

        bench.Send(0x1C, after + Char);
        long lands = after + Char + Char;
        long reply = lands + Char;
        int rdrf = bench.Status(reply);
        byte header = bench.Data(reply);
        byte year = bench.Data(reply + Char);
        byte month = bench.Data(reply + 2 * Char);

        Check(quiet == 0x02 && sent == 0 && (rdrf & 0x01) != 0 && header == 0xFC,
            "eight set-up bytes produce zero bytes on the wire and $1C answers $FC + 6",
            $"status ${quiet:x2} after the writes, {sent} byte(s) sent; then $1C answered ${header:x2} " +
            $"at {reply} with RDRF set — the parser is aligned");
        Check(year == 0x00 && month == 0x00,
            "and the six cells it answers are the clock's, zero before anything set them",
            $"year ${year:x2}, month ${month:x2} — the cells read back");
    }

    // =========================================================================================
    // Row 4. An abandoned command leaves the next byte able to start a new one.
    // =========================================================================================
    static void TheAbandonKeepsTheParserAligned()
    {
        Console.WriteLine();
        Console.WriteLine("4. The abandon — a bad parameter and an unknown opcode both leave the parser aligned");

        var bad = new Bench();
        long at = 1_000;
        bad.Program(at);
        long first = at + 200;
        bad.Send(0x80, first);
        bad.Send(0x2A, first + Char);
        long afterBad = first + 3 * Char;
        bad.Send(0x1C, afterBad);

        long lands = afterBad + Char;
        long reply = lands + Char;
        byte header = bad.Data(reply);
        int buffered = bad.Chip.BufferCount;

        Check(header == 0xFC && buffered == 0,
            "after $80 $2A the next byte starts a new command — $1C answers $FC",
            $"$1C's reply ${header:x2} at {reply}, buffer count={buffered}");

        var unknown = new Bench();
        unknown.Program(at);
        long opcode = at + 200;
        unknown.Send(0x23, opcode);            // $F8F3/$F916: below $07's range? no — above $22: "no command"
        long afterUnknown = opcode + 2 * Char;
        unknown.Send(0x1C, afterUnknown);

        long lands2 = afterUnknown + Char;
        long reply2 = lands2 + Char;
        byte header2 = unknown.Data(reply2);

        Check(header2 == 0xFC && unknown.Chip.Resets == 0,
            "and an unknown opcode ($23) is a NOP that leaves the same alignment",
            $"$23 consumed at {opcode + Char}, $1C's reply ${header2:x2} at {reply2}");
    }

    // =========================================================================================
    // Row 5. A make and a break for Return and Space, in the matrix's own numbering.
    // =========================================================================================
    static void TheScanTypesMakeAndBreak()
    {
        Console.WriteLine();
        Console.WriteLine("5. Return and Space — make then break, through the scan, in the protocol's numbering");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        long cursor = at + 200;
        bench.Chip.Press(0x1C, cursor);        // Return closes its cell
        byte makeReturn = Await(bench, ref cursor);
        bench.Chip.Release(0x1C, cursor);
        byte breakReturn = Await(bench, ref cursor);
        bench.Chip.Press(0x39, cursor);        // Space
        byte makeSpace = Await(bench, ref cursor);
        bench.Chip.Release(0x39, cursor);
        byte breakSpace = Await(bench, ref cursor);

        Check(makeReturn == 0x1C && breakReturn == 0x9C,
            "Return is $1C and $9C — the break is the make with bit 7, the firmware's polarity",
            $"read ${makeReturn:x2} then ${breakReturn:x2} — expected $1C then $9C");
        Check(makeSpace == 0x39 && breakSpace == 0xB9,
            "Space is $39 and $B9, and the four arrive in the order they were typed",
            $"read ${makeReturn:x2} ${breakReturn:x2} ${makeSpace:x2} ${breakSpace:x2} — expected $1C $9C $39 $B9");
    }

    // =========================================================================================
    // Row 6. The ring drops a report whole; the command buffer refuses the byte at 7.
    // =========================================================================================
    static void TheTwoBuffersAndTheirDropRules()
    {
        Console.WriteLine();
        Console.WriteLine("6. The two buffers — six three-byte reports fit, the seventh is dropped whole");

        var ring = new Bench();
        int stored = 0;
        for (int report = 0; report < 6; report++)
        {
            if (ring.Chip.QueueReport([(byte)(0xF8 + report), (byte)report, (byte)(0x80 + report)]))
            {
                stored++;
            }
        }

        bool seventh = ring.Chip.QueueReport([0xF8, 0x7F, 0x7F]);
        Check(stored == 6 && !seventh && ring.Chip.DroppedReports == 1 && ring.Chip.RingUsed == 18,
            "six three-byte reports are stored (18 of 20 usable cells) and the seventh is refused whole",
            $"stored={stored}, seventh={seventh}, dropped={ring.Chip.DroppedReports}, " +
            $"used={ring.Chip.RingUsed} of 21 cells (20 usable)");

        // The command buffer's seven slots: the widest command is $1B (opcode + six parameters), so
        // six bytes wait in the buffer and the seventh completes the command and clears it. (The
        // refusal at count 7 is the receive routine's own guard between a byte's arrival and the
        // main loop's dispatch; this model dispatches on the arriving byte, so the guard never
        // fires on a valid command — the $20 data phase that used to fill the buffer to 7 is
        // swallowed before the parser now (#384).)
        var buffer = new Bench();
        long at = 1_000;
        buffer.Program(at);
        byte[] widest = [0x1B, 0x19, 0x01, 0x31, 0x12, 0x34, 0x56];
        int peak = 0;
        for (int index = 0; index < widest.Length; index++)
        {
            buffer.Chip.ReceiveByte(widest[index], at + 100 + index);
            peak = Math.Max(peak, buffer.Chip.BufferCount);
        }

        int filled = peak;
        int after = buffer.Chip.BufferCount;

        Check(filled == 6 && after == 0 && buffer.Chip.RefusedBytes == 0,
            "the widest command ($1B, 7 bytes) fills the buffer to 6 waiting for its last parameter; the seventh executes and clears it",
            $"peak buffer count={filled}, after the command={after}, refused={buffer.Chip.RefusedBytes}");
    }

    // =========================================================================================
    // Row 7. The clock — packed BCD, invalid digits ignored, no tick while month = 0.
    // =========================================================================================
    static void TheClock()
    {
        Console.WriteLine();
        Console.WriteLine("7. The clock — $1B stores the valid BCD cells, $1C answers them, month 0 freezes it");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        long set = at + 200;
        SendCommand(bench, set, [0x1B, 0x19, 0x1A, 0x31, 0x12, 0x34, 0x56]);
        long read = set + 8 * Char + 2 * Char;

        SendCommand(bench, read, [0x1C]);
        long lands = read + Char;
        long reply = lands + Char;
        byte header = bench.Data(reply);
        byte year = bench.Data(reply + Char);
        byte month = bench.Data(reply + 2 * Char);
        byte day = bench.Data(reply + 3 * Char);
        byte hour = bench.Data(reply + 4 * Char);
        byte minute = bench.Data(reply + 5 * Char);
        byte second = bench.Data(reply + 6 * Char);

        Check(header == 0xFC && year == 0x19 && month == 0x00 && day == 0x31 && hour == 0x12
              && minute == 0x34 && second == 0x56,
            "$1B with one non-BCD byte ($1A) stores the other five and $1C answers them",
            $"$FC {year:x2} {month:x2} {day:x2} {hour:x2} {minute:x2} {second:x2} — expected " +
            "$FC 19 00 31 12 34 56 (the month byte $1A refused)");

        long settle = reply + 2 * Second;
        bench.Run(settle);
        byte frozen = bench.Chip.ClockCell(5);

        Check(frozen == 0x56,
            "a tick with month 0 leaves the record unchanged",
            $"seconds ${frozen:x2} after {(settle - set) / Second} seconds — the month is 0, so the firmware never ticks");

        long lastArrival = settle + 7 * Char;   // the seventh $1B byte's arrival at the IKBD (write + one character)
        long wake = lastArrival + Second;       // $FA88: the next tick is one second after the command lands
        SendCommand(bench, settle, [0x1B, 0x19, 0x01, 0x31, 0x12, 0x34, 0x56]);
        bench.Run(wake + Column * 2);
        byte moved = bench.Chip.ClockCell(5);

        Check(moved == 0x57,
            "and with the month set, one second later the seconds have moved",
            $"seconds ${moved:x2} at {wake + Column * 2} — the $1B's last byte lands at {lastArrival} and anchors the tick at {wake} (ROM $FA88)");
    }

    // =========================================================================================
    // Row 8. `$20`/`$21`/`$22` — the door into the 6301, and no core behind it: silence.
    // =========================================================================================
    static void TheCoreDoorIsSilent()
    {
        Console.WriteLine();
        Console.WriteLine("8. $20/$21/$22 — consumed, and nothing answers (there is no 6301 core, #143)");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        long write = at + 200;
        byte[][] commands =
        [
            [0x21, 0x00, 0x10],          // memory read: 2 parameters
            [0x22, 0x00, 0x10],          // execute: 2
            [0x20, 0x00, 0x10, 0x00],    // memory load: 3, and no data bytes
        ];

        foreach (byte[] command in commands)
        {
            foreach (byte value in command)
            {
                bench.Send(value, write);
                write += Char;
            }
        }

        long quiet = write;
        int status = bench.Status(quiet + 2 * Char);

        Check((status & 0x01) == 0 && bench.Chip.BytesSent == 0 && bench.Chip.BufferCount == 0,
            "the three commands consume their bytes and answer nothing",
            $"status ${status:x2} at {quiet + 2 * Char}, {bench.Chip.BytesSent} byte(s) sent, " +
            $"buffer count={bench.Chip.BufferCount}, received={bench.Chip.ReceivedBytes}");

        // A $20 data phase of two bytes: swallowed and dropped, the command buffer untouched, the
        // next command ($1C) parsed cleanly — the witness for #384's parser fix.
        var load = new Bench();
        load.Program(at);
        long w = at + 200;
        foreach (byte value in new byte[] { 0x20, 0x00, 0x10, 0x02, 0xA0, 0xA1 })
        {
            load.Send(value, w);
            w += Char;
        }

        long bufferAt = w + Char;   // the two data bytes have landed by here, the load is complete
        load.Send(0x1C, w);
        long query = w + 2 * Char;
        byte loaded = (byte)load.Status(query);
        byte answer = load.Data(query);
        Check((loaded & 0x01) != 0 && answer == 0xFC && load.Chip.BufferCount == 0 && load.Chip.BytesSent >= 1,
            "a $20 data phase of two bytes is consumed and dropped, and $1C answers $FC",
            $"status ${loaded:x2}, byte ${answer:x2} at {query}, buffer count={load.Chip.BufferCount} " +
            $"(after the data phase at {bufferAt}), {load.Chip.BytesSent} byte(s) sent");
    }

    // =========================================================================================
    // Row 9 (#149). The part is the machine's now: `Machine.Controllers` is `Controllers`, its two
    // ACIAs are the engine's, and a data write holds TDRE for one character — the fact the stub
    // fabricated and the reason the boot's own pair moved.
    // =========================================================================================
    static void ThePartIsTheMachines()
    {
        Console.WriteLine();
        Console.WriteLine("9. The machine — Machine.Controllers is the part, and its ACIA holds a character's time");

        var machine = new TheST.Machine.Machine();
        long at = 1_000;
        machine.Controllers.Register(0x00, 0x03, true, at);              // the part's only reset
        ushort status = machine.Controllers.Register(0x00, 0x00, false, at);
        ushort data = machine.Controllers.Register(0x02, 0x00, false, at);
        machine.Controllers.Register(0x00, EmuTosControl, true, at);     // $96: ÷64, RIE
        machine.Controllers.Register(0x02, 0x01, true, at);              // a byte into the IKBD
        ushort inFlight = machine.Controllers.Register(0x00, 0x00, false, at);
        ushort oneBit = machine.Controllers.Register(0x00, 0x00, false, at + 4_096);   // ÷64 bit clock: TDR→TSR
        ushort spent = machine.Controllers.Register(0x00, 0x00, false, at + Controllers.CharacterTicks);

        Check(machine.Controllers is Controllers
              && machine.Controllers.Keyboard.Id == TheST.Machine.Machine.ControllersId
              && machine.Controllers.Midi.Id == TheST.Machine.Machine.ControllersId + 1,
            "Machine.Controllers is the part — U201 and U200 as two instances of one class, both the engine's",
            $"type={machine.Controllers.GetType().Name}, U201 id={machine.Controllers.Keyboard.Id}, " +
            $"U200 id={machine.Controllers.Midi.Id} (one peer in scope, one out of it)");
        Check(status == 0x02 && data == 0x00,
            "its reset state answers the datasheet's $02 / $00 — the two bytes the stub fabricated, now the part's own",
            $"$FFFC00 ${status:x2}, $FFFC02 ${data:x2} immediately after the master reset");
        Check((inFlight & 0x02) == 0 && (oneBit & 0x02) != 0 && (spent & 0x02) != 0,
            "a data write clears TDRE for one bit time (4 096 ticks at ÷64) — the stub answered $02 for ever, so #149's pair moves",
            $"status ${inFlight:x2} at the write's own instant, ${oneBit:x2} at +4 096 (the TDR→TSR bit clock), ${spent:x2} at +{Controllers.CharacterTicks} ticks " +
            "(the boot's second $80 $01 write now spins a character; the pair is quoted in the resolution comment)");
    }

    // =========================================================================================
    // Row 10. A press reaches the wire at its column's pass, and not one tick earlier.
    // =========================================================================================
    static void TheColumnIsTheLatency()
    {
        Console.WriteLine();
        Console.WriteLine("10. A key's latency is the scan's — its column's pass, not the host's event");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        // The walk starts at 1 408 and steps by 1 408; Return's cell 92 sits in column 12, so its pass
        // is 12 × 1 408. The press is posted after that pass and outside its 10 µs window, so the *next*
        // pass of the column is the one that can see it: 27 × 1 408.
        long pass = 12 * Column;
        long next = pass + Controllers.Columns * Column;
        bench.Chip.Press(0x1C, pass + 1_000);

        long load = next + Char;
        int early = bench.Status(load - 1);
        byte make = bench.Data(load);

        Check((early & 0x01) == 0 && make == 0x1C,
            "a press is reported at the next pass of its own column, one character before the register",
            $"press at {pass + 1_000}; column 12's next pass at {next}; nothing at {load - 1} " +
            $"(RDRF {(early & 0x01) != 0}), $1C at {load}");
        Check(bench.Chip.LastColumnAt >= pass,
            "and the walk was running: the pass happened at a column instant",
            $"columns scanned={bench.Chip.ColumnsScanned}, last at {bench.Chip.LastColumnAt}");
    }

    // =========================================================================================
    // Row 11. The reset's stuck-key scan: the break precedes the version byte.
    // =========================================================================================
    static void TheStuckKeyScanPrecedesTheVersion()
    {
        Console.WriteLine();
        Console.WriteLine("11. A held key at the reset — its break, then $F1, then the scan's make");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        long first = 1_216;                    // $80's write; its character ends at $01's write
        long second = first + Char;
        long lands = second + Char;            // the command's arrival: 83 136
        bench.Chip.Press(0x1D, lands - 1_000); // CTRL held across the reset, after its column's last pass
        bench.Send(0x80, first);
        bench.Send(0x01, second);

        long timer = lands + Window;           // the boot timer's expiry: the walk's answers, then $F1
        long cursor = timer;
        byte breaker = Await(bench, ref cursor);
        byte version = Await(bench, ref cursor);

        Check(breaker == 0x9D && version == 0xF1 && bench.Chip.ResetWindowClosesAt == timer,
            "the stuck key's break ($9D) precedes the version byte ($F1), both at the timer's expiry",
            $"the timer expired {timer}; read ${breaker:x2} at {cursor}, ${version:x2} next — expected $9D then $F1");
        Check(bench.Chip.StuckKeyBreaks == 1,
            "the reset's walk emitted exactly one break for the one closed cell",
            $"breaks={bench.Chip.StuckKeyBreaks}");

        byte make = Await(bench, ref cursor);

        Check(make == 0x1D,
            "and the scan that follows reports the held key as a make — the key state was cleared",
            $"read ${make:x2} at {cursor} — expected $1D (EmuTOS sees $9D $F1 $1D for Ctrl+Alt+Del)");
    }

    // =========================================================================================
    // Row 12. The debounce is read-until-stable: an unstable column is re-sampled, not reported.
    // =========================================================================================
    static void TheDebounceResamplesRatherThanReports()
    {
        Console.WriteLine();
        Console.WriteLine("12. The debounce — a column whose two reads differ is re-sampled, not reported");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        long pass = 12 * Column;
        // Posted before the run reaches the pass, stamped *inside* the column's two reads (10 µs):
        // the first read is open, the second closed, so the column is unstable and reports nothing.
        bench.Chip.Press(0x1C, pass + 100);

        bench.Run(pass + Column);
        int quiet = bench.Status(pass + Char);
        long resample = pass + Column;
        byte make = bench.Data(resample + Char);

        Check(bench.Chip.Debounces == 1 && (quiet & 0x01) == 0,
            "the pass whose two reads disagree reports nothing and counts itself",
            $"debounces={bench.Chip.Debounces}, status ${quiet:x2} at {pass + Char} — RDRF clear");
        Check(make == 0x1C,
            "and the next pass of the same column, stable, puts the make on the wire",
            $"$1C read at {resample + Char} — the column was re-sampled at {resample}");
    }

    // =========================================================================================
    // Row 13. The table: 95 cells, and the set is Hatari's named keys, cell by cell.
    // =========================================================================================
    static void TheTableIsHatariKeys()
    {
        Console.WriteLine();
        Console.WriteLine("13. The matrix table — 120 cells, 95 populated, the same set Hatari names");

        byte[] expected = BuildExpectedTable();
        int populated = 0;
        var codes = new HashSet<byte>();
        int modelMismatch = 0;
        for (int cell = 0; cell < Controllers.Cells; cell++)
        {
            byte value = Controllers.Scancode(cell);
            if (value != 0)
            {
                populated++;
                codes.Add(value);
            }

            if (value != expected[cell])
            {
                modelMismatch++;
            }
        }

        Check(populated == 95 && codes.Count == 95 && modelMismatch == 0,
            "the 120 cells carry 95 codes — 91 ROM bytes plus the four modifier keys — each where the ROM puts it",
            $"populated={populated}, distinct={codes.Count}, cells differing from the ROM's own composition={modelMismatch} " +
            "(the design's 94 is the keyboard's key count; the ROM's table carries one more)");

        int missing = 0;
        var namedSet = new HashSet<byte>(HatariNamed);
        foreach (byte code in codes)
        {
            if (!namedSet.Contains(code))
            {
                missing++;
            }
        }

        int absent = 0;
        foreach (byte code in namedSet)
        {
            if (!codes.Contains(code))
            {
                absent++;
            }
        }

        Check(missing == 0 && absent == 0 && namedSet.Count == 95,
            "the set is exactly the 95 scan codes Hatari's key map names — nothing extra, nothing absent",
            $"{codes.Count} cells against {namedSet.Count} named codes, {missing} not named, {absent} never a cell; " +
            "e.g. $01 Esc, $1C Return, $39 Space, $3B F1, $44 F10, $1D Ctrl, $2A LShift, $36 RShift, $38 Alt, $72 KP Enter");

        Check(Controllers.Scancode(11 * 8 + 4) == 0x1C && Controllers.Scancode(9 * 8 + 6) == 0x39
              && Controllers.Scancode(0) == 0x00 && Controllers.Scancode(4 * 8 + 0) == 0x01,
            "and the anchors sit on their own cells: Return at column 12 row 4, Space at column 10 row 6, Esc at column 5 row 0",
            $"cell 92=${Controllers.Scancode(92):x2} (Return), cell 78=${Controllers.Scancode(78):x2} (Space), " +
            $"cell 32=${Controllers.Scancode(32):x2} (Esc)");

        byte[] wrong = (byte[])expected.Clone();
        wrong[92] = 0x00;
        int mutated = 0;
        for (int cell = 0; cell < Controllers.Cells; cell++)
        {
            if (Controllers.Scancode(cell) != wrong[cell])
            {
                mutated++;
            }
        }

        Check(mutated == 1,
            "a deliberately wrong entry fails the comparison — the row is a falsifier, not a restatement",
            $"one changed cell was found by {mutated} mismatch(es)");
    }

    // =========================================================================================
    // Row 14. One resume a column: 15 a pass, 1 408 ticks apart, on an idle run.
    // =========================================================================================
    static void TheScanIsOneResumeAColumn()
    {
        Console.WriteLine();
        Console.WriteLine("14. The scan's own cadence — one resume a column, 15 a pass, 1 408 ticks apart");

        var bench = new Bench();
        long at = 1_000;
        bench.Program(at);

        const int passes = 20;
        bench.Run(Controllers.Columns * Column * passes);

        Check(bench.Chip.ColumnsScanned == Controllers.Columns * passes && bench.Chip.Passes == passes
              && bench.Chip.Resumes == Controllers.Columns * passes,
            "an idle run of 20 passes is 300 columns and 300 resumes — one wake a column, nothing else",
            $"columns={bench.Chip.ColumnsScanned}, passes={bench.Chip.Passes}, resumes={bench.Chip.Resumes}, " +
            $"bytes sent={bench.Chip.BytesSent}");
        Check(bench.Chip.BestColumnGap == Column && bench.Chip.WorstColumnGap == Column,
            "and every column instant is exactly 1 408 ticks from the last",
            $"gap={bench.Chip.BestColumnGap}..{bench.Chip.WorstColumnGap} ticks — expected 1 408 (44 µs at 32 MHz)");
    }


    // =========================================================================================
    // 15. The pointer's record: $F8 | (right << 0) | (left << 1), then ΔX and ΔY.
    // =========================================================================================
    static void ThePointerRecord()
    {
        Console.WriteLine();
        Console.WriteLine("15. The pointer's record — $FA for a left press with motion, $F9 for a right press alone");

        var bench = new Bench();
        bench.Program(1_000);

        long at = 2 * Column;                       // a column instant: the next pass spends the counts
        bench.Chip.Move(1, 1, left: true, right: false, at);

        long cursor = at;
        byte header = Await(bench, ref cursor);
        byte dx = Await(bench, ref cursor);
        byte dy = Await(bench, ref cursor);

        Check(header == 0xFA && dx == 0x01 && dy == 0x01,
            "a left press with one count each way is $FA, ΔX +1, ΔY +1 — right is bit 0, left bit 1",
            $"read ${header:x2} ${dx:x2} ${dy:x2} — expected $FA $01 $01 (the guide's %111110xy)");

        var alone = new Bench();
        alone.Program(1_000);
        alone.Chip.Move(0, 0, left: false, right: true, 2 * Column);

        long cursor2 = 2 * Column;
        byte header2 = Await(alone, ref cursor2);
        byte dx2 = Await(alone, ref cursor2);
        byte dy2 = Await(alone, ref cursor2);

        Check(header2 == 0xF9 && dx2 == 0 && dy2 == 0 && alone.Chip.MouseRecords == 1,
            "a right press alone is one $F9 record with two zero deltas — a press needs no motion",
            $"read ${header2:x2} ${dx2:x2} ${dy2:x2}, records={alone.Chip.MouseRecords} " +
            "(the four headers $F8–$FB are one record shape, the guide's own note)");
    }

    // =========================================================================================
    // 15b. The stick's fire closes the mouse's button line (#586) — DR2's two lines feed both
    // records: $FB9E reads them as $C0 and $F568 shifts that into the $F8 header's low two bits,
    // so a pad in port 1 reaches a program as an $F9 record (and still as $FF's bit 7).
    // =========================================================================================
    static void TheStickSharesTheButtonLine()
    {
        Console.WriteLine();
        Console.WriteLine("15b. The stick's fire is the mouse's button line — port 1's trigger is an $F9 record, port 0's an $FA");

        var pad = new Bench();
        pad.Program(1_000);

        long cursor = 2 * Column;
        pad.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: true, cursor);

        byte header = Await(pad, ref cursor);
        byte dx = Await(pad, ref cursor);
        byte dy = Await(pad, ref cursor);

        Check(header == 0xF9 && dx == 0 && dy == 0 && pad.Chip.MouseRecords == 1,
            "port 1's trigger alone is one $F9 record with two zero deltas — the right-button line is the header's bit 0",
            $"read ${header:x2} ${dx:x2} ${dy:x2}, records={pad.Chip.MouseRecords} " +
            $"(DR2 = ${pad.Chip.ButtonLines:x2} — bit 2 is port 1's trigger, 0 = closed; $FB9E, $F568)");

        byte stickHeader = Await(pad, ref cursor);
        byte stickLevel = Await(pad, ref cursor);

        Check(stickHeader == 0xFF && stickLevel == 0x80,
            "and the same press is still the stick's own record — $FF $80 right after it",
            $"read ${stickHeader:x2} ${stickLevel:x2} — expected $FF $80 (the trigger is the stick record's bit 7 too)");

        var other = new Bench();
        other.Program(1_000);
        other.Chip.Stick(0, up: false, down: false, left: false, right: false, trigger: true, 2 * Column);

        long cursor2 = 2 * Column;
        byte header2 = Await(other, ref cursor2);
        byte dx2 = Await(other, ref cursor2);
        byte dy2 = Await(other, ref cursor2);

        Check(header2 == 0xFA && dx2 == 0 && dy2 == 0 && other.Chip.MouseRecords == 1,
            "port 0's trigger is the left-button line — an $FA record (port 0 is still the mouse, so no $FE)",
            $"read ${header2:x2} ${dx2:x2} ${dy2:x2}, records={other.Chip.MouseRecords} " +
            "(DR2's bit 1 is port 0's trigger, the line the mouse's left button shares)");
    }

    // =========================================================================================
    // 16. ΔY's sign: $10 (the default) reports the host's downward dy, $0F negates it.
    // =========================================================================================
    static void TheYOrigin()
    {
        Console.WriteLine();
        Console.WriteLine("16. ΔY's sense — $10 reports the host's downward dy unchanged, $0F negates it");

        var top = new Bench();
        top.Program(1_000);
        long cursor = 2 * Column;
        top.Chip.Move(0, 4, left: false, right: false, cursor);
        int down = SumDy(Records(top, ref cursor), out int records);

        Check(down == 4 && top.Chip.YOrigin == 1,
            "with $10 (the default) a four-count move toward the user is ΔY +4 — the guide's own sign",
            $"ΔY sums to {(down > 0 ? "+" : string.Empty)}{down} over {records} record(s), y origin {top.Chip.YOrigin} " +
            "(the guide: \"$10 … motion toward the user is positive\"); ADR 0017 §3.4's \"negated on the way in\" is corrected here");

        var bottom = new Bench();
        bottom.Program(1_000);
        SendCommand(bottom, 2_000, [0x0F]);          // $F... no: $0F is one byte, so $FB7C's arm
        bottom.Run(90_000);
        long cursor2 = bottom.Engine.MachineTime;
        bottom.Chip.Move(0, 4, left: false, right: false, cursor2);
        int up = SumDy(Records(bottom, ref cursor2), out int records2);

        Check(up == -4 && bottom.Chip.YOrigin == -1,
            "and after $0F the same move reports ΔY −4 — the origin is a set command, not a wire property",
            $"ΔY sums to {up} over {records2} record(s), y origin {bottom.Chip.YOrigin} " +
            "(the guide: \"$0F … toward the user to be negative\")");
    }

    // =========================================================================================
    // 17-18. The ±127 split, and a whole record dropped when the ring has no room.
    // =========================================================================================
    static void TheSplitAndTheWholeDrop()
    {
        Console.WriteLine();
        Console.WriteLine("17. A 300-count move — three records whose deltas sum to 300, split before the ring");

        var bench = new Bench();
        bench.Program(1_000);
        bench.Run(2 * Column);

        // The link is busy for 18 characters (523 columns): six reports, exactly row 4's backlog, so the
        // hand's 300 counts accumulate the way the guide says motion does while a record is in flight.
        int queued = 0;
        for (int report = 0; report < 6; report++)
        {
            if (bench.Chip.QueueReport([(byte)(0xC0 + report), (byte)report, (byte)report]))
            {
                queued++;
            }
        }

        long at = bench.Engine.MachineTime;
        bench.Chip.Move(300, 0, left: false, right: false, at + 1);

        long cursor = at;
        for (int index = 0; index < 18; index++)      // the backlog, one byte a character
        {
            Await(bench, ref cursor);
        }

        var records = Records(bench, ref cursor, limit: 8);
        int sum = SumDy(records, out _);
        int total = 0;
        var deltas = new List<int>();
        foreach ((byte _, int dx2, int _) in records)
        {
            total += dx2;
            deltas.Add(dx2);
        }

        Check(queued == 6 && total == 300 && records.Count == 3 && deltas[0] == 127 && deltas[1] == 127,
            "300 counts behind a busy link are three records — 127, 127 and the remainder — summing to 300",
            $"{queued} backlog report(s); deltas {string.Join(", ", deltas)} summing to {total} over {records.Count} record(s) " +
            "(a byte is −128…127, and the split is the builder's, before the ring)");

        Console.WriteLine();
        Console.WriteLine("18. The ring's whole-report rule — the seventh record is refused, and its motion with it");

        var full = new Bench();
        full.Program(1_000);
        full.Run(2 * Column);
        for (int report = 0; report < 6; report++)
        {
            full.Chip.QueueReport([0xF8, (byte)report, (byte)report]);
        }

        full.Chip.QueueReport([0x1C]);          // a key's make: one byte, and the last cell the store can take
        int used = full.Chip.RingUsed;
        full.Chip.Move(0, 0, left: false, right: true, full.Engine.MachineTime + 1);   // a button, no motion
        full.Run(full.Engine.MachineTime + Column * 2);

        Check(full.Chip.DroppedReports == 1 && full.Chip.MouseRecords == 0 && used == 19,
            "six three-byte records and one make fill 19 of 20 usable cells, and the next is refused whole",
            $"used={used} of 21 cells before the press, dropped={full.Chip.DroppedReports}, " +
            $"queued={full.Chip.MouseRecords} — the store test is needed >= free ($FD34), and $F57B clears the delta");
    }

    // =========================================================================================
    // 19. The Gray walk: the table, and a 100-count flick as 100 single-state advances.
    // =========================================================================================
    static void TheGrayWalkAndTheFlick()
    {
        Console.WriteLine();
        Console.WriteLine("19. The quadrature decode — the walk 00 → 01 → 11 → 10, one state a column");

        int forward = 0;
        int back = 0;
        int still = 0;
        for (int from = 0; from < 4; from++)
        {
            for (int to = 0; to < 4; to++)
            {
                int step = Controllers.QuadratureStep(from, to);
                int expected = to == ((from + 1) & 3) ? 1 : to == ((from + 3) & 3) ? -1 : 0;
                if (step != expected)
                {
                    still = -99;
                }

                if (expected == 1) forward++;
                else if (expected == -1) back++;
                else still++;
            }
        }

        Check(still == 8 && forward == 4 && back == 4,
            "of the sixteen pairs four step forward (+1), four back (−1) and eight are 0 — no change, or the jump",
            $"forward={forward}, back={back}, zero={still} (a two-state jump is a lost count, never motion, §5.2)");

        var bench = new Bench();
        bench.Program(1_000);
        SendCommand(bench, 2_000, [0x0B, 0x7F, 0x7F]);   // threshold 127: nothing drains while the hand moves

        long column = 90 * Column;                        // 126 720, a column instant
        bench.Run(column);
        bench.Chip.Move(100, 0, left: false, right: false, column + 1);

        bench.Run(column + (50 * Column));
        int half = bench.Chip.Accumulator(0);
        bench.Run(column + (100 * Column));
        int whole = bench.Chip.Accumulator(0);

        Check(half == 50 && whole == 100 && bench.Chip.Pending(0) == 0,
            "a 100-count flick reaches 50 after fifty columns and 100 after a hundred — one state a sample",
            $"accumulator {half} after 50 columns, {whole} after 100, pending={bench.Chip.Pending(0)}, " +
            $"records={bench.Chip.MouseRecords} (the threshold is 127, so nothing was reported yet)");
        Check(bench.Chip.CountsSpent == 100 && bench.Chip.Phase(0) == (100 & 3),
            "and 100 samples spent 100 counts, four of them a full turn of the pair",
            $"counts spent={bench.Chip.CountsSpent}, phase={bench.Chip.Phase(0)} — 100 mod 4 = {100 & 3}");
    }

    // =========================================================================================
    // 20. The tracking requirement: 2 000 counts in one second, none lost.
    // =========================================================================================
    static void TheTrackingRequirement()
    {
        Console.WriteLine();
        Console.WriteLine("20. The guide's own tracking rate — 200 cpi at 10 in/s, 2 000 counts in one second");

        var bench = new Bench();
        bench.Program(1_000);

        long column = 90 * Column;
        bench.Run(column);
        long start = bench.Engine.MachineTime;
        bench.Chip.Move(2_000, 0, left: false, right: false, start + 1);

        long cursor = start;
        var records = Records(bench, ref cursor, limit: 128);
        int total = 0;
        foreach ((byte _, int dx, int _) in records)
        {
            total += dx;
        }

        long elapsed = bench.Engine.MachineTime - start;
        Check(total == 2_000 && bench.Chip.Pending(0) == 0 && bench.Chip.CountsSpent == 2_000,
            "2 000 counts in one second are all spent and all reported — a column samples one, so nothing is lost",
            $"reported={total} over {records.Count} record(s), spent={bench.Chip.CountsSpent}, " +
            $"pending={bench.Chip.Pending(0)}, elapsed={elapsed} ticks of {Second} " +
            $"(a per-pass sample would be 1 515 a second and would leave {2_000 - 1_515} counts behind)");
    }

    // =========================================================================================
    // 21-22. The stick: its record, its trigger, and the interrogation.
    // =========================================================================================
    static void TheStickEvent()
    {
        Console.WriteLine();
        Console.WriteLine("21. The stick — $FF and %x000yyyy, at the pass that read the same four pins");

        var bench = new Bench();
        bench.Program(1_000);

        long cursor = 2 * Column;
        bench.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, cursor);
        byte header = Await(bench, ref cursor);
        byte level = Await(bench, ref cursor);

        Check(header == 0xFF && level == 0x02,
            "a stick pushed down reports $FF $02 — port 1's header, the down switch in bit 1",
            $"read ${header:x2} ${level:x2} — expected $FF $02 (up, down, left, right are bits 0–3)");

        bench.Chip.Stick(1, up: true, down: false, left: false, right: false, trigger: true, cursor);

        // The trigger closes DR2's right-button line, so the mouse's $F9 record is built in the same
        // pass and goes first (#586, $FB9E / $F568); the stick's own record follows it.
        byte mouseHeader = Await(bench, ref cursor);
        byte mouseDx = Await(bench, ref cursor);
        byte mouseDy = Await(bench, ref cursor);
        byte header2 = Await(bench, ref cursor);
        byte level2 = Await(bench, ref cursor);

        Check(mouseHeader == 0xF9 && mouseDx == 0 && mouseDy == 0,
            "the trigger press is the mouse's $F9 record too — one DR2 line, the mouse record first",
            $"read ${mouseHeader:x2} ${mouseDx:x2} ${mouseDy:x2} — expected $F9 $00 $00 (a stick trigger shares the button line)");

        Check(header2 == 0xFF && level2 == 0x81 && bench.Chip.StickRecords == 2,
            "and up with the trigger is $FF $81 — the trigger is bit 7, and the change is reported at the pass",
            $"read ${header2:x2} ${level2:x2}, records={bench.Chip.StickRecords} " +
            $"(the pins: DR4 = ${bench.Chip.DirectionLines:x2}, where a closed switch reads 0)");

        Check((bench.Chip.DirectionLines & 0x10) == 0 && (bench.Chip.ButtonLines & 0x04) == 0,
            "the same DR4 pins carry the stick after the column, and the trigger pulls DR2's bit 2 low",
            $"DR4=${bench.Chip.DirectionLines:x2} (up is bit 4, closed reads 0), DR2=${bench.Chip.ButtonLines:x2} " +
            "(bit 0 low selects the 74LS244, bit 2 is the trigger, 0 = closed)");
    }

    static void TheInterrogation()
    {
        Console.WriteLine();
        Console.WriteLine("22. $16 — the interrogation: $FD, port 0's level, then port 1's");

        var bench = new Bench();
        bench.Program(1_000);

        // $15 first: interrogation mode reports nothing unprompted, so the reply is the only record.
        SendCommand(bench, 2_000, [0x15]);
        bench.Chip.Stick(1, up: false, down: false, left: true, right: false, trigger: true, 50_000);
        SendCommand(bench, 50_001, [0x16]);

        long lands = 50_001 + Char;
        long cursor = lands;

        // The press holds the trigger, which is DR2's right-button line: the mouse's $F9 record goes
        // ahead of the interrogation's reply (#586).
        byte mouseHeader = Await(bench, ref cursor);
        byte mouseDx = Await(bench, ref cursor);
        byte mouseDy = Await(bench, ref cursor);
        byte header = Await(bench, ref cursor);
        byte port0 = Await(bench, ref cursor);
        byte port1 = Await(bench, ref cursor);

        Check(mouseHeader == 0xF9 && mouseDx == 0 && mouseDy == 0,
            "the trigger press is the mouse's $F9 record, ahead of the reply",
            $"read ${mouseHeader:x2} ${mouseDx:x2} ${mouseDy:x2} — expected $F9 $00 $00 (the trigger closes DR2's button line)");

        Check(header == 0xFD && port0 == 0x00 && port1 == 0x84,
            "$16 answers $FD, an empty port 0 and port 1's own level — left and the trigger",
            $"read ${header:x2} ${port0:x2} ${port1:x2} — expected $FD $00 $84 " +
            "(port 0 is the mouse here: no stick is plugged into it, so no switch is closed)");
    }

    // =========================================================================================
    // 22b. The second port (#311) — $FE, its four lines, its trigger, and the pair's high nibble.
    // =========================================================================================
    static void TheSecondPort()
    {
        Console.WriteLine();
        Console.WriteLine("22b. The second port — a pad in port 0 reports $FE, on the four pins the mouse's pairs ride");

        var bench = new Bench();
        bench.Program(1_000);

        // $12: the mouse off, so port 0 is a stick. A program that reads two sticks writes this; the
        // firmware's own $14 (no mouse outside the reset window) is the same state.
        SendCommand(bench, 2_000, [0x12]);
        long cursor = 3_000;
        bench.Chip.Stick(0, up: false, down: true, left: false, right: false, trigger: false, cursor);
        byte header = Await(bench, ref cursor);
        byte level = Await(bench, ref cursor);

        Check(header == 0xFE && level == 0x02 && bench.Chip.Stick0Records == 1 && bench.Chip.Stick1Records == 0,
            "a pad pushed down in port 0 reports $FE $02 — port 0's own header, never the other port's",
            $"read ${header:x2} ${level:x2} — expected $FE $02 (records: port 0 {bench.Chip.Stick0Records}, " +
            $"port 1 {bench.Chip.Stick1Records})");

        Check((bench.Chip.DirectionLines & 0x02) == 0 && (bench.Chip.DirectionLines & 0xF0) == 0xF0,
            "and the same DR4 pins carry port 0's switches once the mouse is off — its nibble, port 1's untouched",
            $"DR4=${bench.Chip.DirectionLines:x2} (port 0 in the low nibble, down is bit 1, closed reads 0; " +
            $"port 1 in the top nibble, all open)");

        bench.Chip.Stick(0, up: false, down: false, left: false, right: false, trigger: true, cursor);
        byte triggerHeader = Await(bench, ref cursor);
        byte triggerLevel = Await(bench, ref cursor);
        Check(triggerHeader == 0xFE && triggerLevel == 0x80 && (bench.Chip.ButtonLines & 0x02) == 0,
            "its trigger is the record's bit 7 and DR2's bit 1 — the line the mouse's left button shares",
            $"read ${triggerHeader:x2} ${triggerLevel:x2}, DR2=${bench.Chip.ButtonLines:x2} (bit 1 = port 0's trigger)");

        // $16 in interrogation mode: one data byte a port, port 0's first. The mouse is still on here,
        // so port 0's trigger also closes DR2's left-button line: the $FA record goes ahead of the
        // interrogator's reply (#586).
        var pair = new Bench();
        pair.Program(1_000);
        SendCommand(pair, 2_000, [0x15]);
        pair.Chip.Stick(0, up: true, down: false, left: false, right: false, trigger: true, 50_000);
        pair.Chip.Stick(1, up: false, down: false, left: true, right: false, trigger: false, 50_000);
        SendCommand(pair, 50_001, [0x16]);

        long lands = 50_001 + Char;
        long reply = lands;
        byte mouseHeader = Await(pair, ref reply);
        byte mouseDx = Await(pair, ref reply);
        byte mouseDy = Await(pair, ref reply);
        byte replyHeader = Await(pair, ref reply);
        byte firstPort = Await(pair, ref reply);
        byte secondPort = Await(pair, ref reply);

        Check(mouseHeader == 0xFA && mouseDx == 0 && mouseDy == 0,
            "port 0's trigger with the mouse on is the mouse's $FA record, ahead of the reply",
            $"read ${mouseHeader:x2} ${mouseDx:x2} ${mouseDy:x2} — expected $FA $00 $00 (DR2's left-button line)");

        Check(replyHeader == 0xFD && firstPort == 0x81 && secondPort == 0x04,
            "$16 answers $FD with two data bytes — port 0's level and trigger, then port 1's",
            $"read ${replyHeader:x2} ${firstPort:x2} ${secondPort:x2} — expected $FD $81 $04 (port 0 up+fire, port 1 left)");

        // $17's pair: port 0 in the high nibble, port 1 in the low one, the two triggers in the byte before.
        var monitored = new Bench();
        monitored.Program(1_000);
        monitored.Chip.Stick(0, up: false, down: true, left: false, right: false, trigger: true, 2_000);
        monitored.Chip.Stick(1, up: false, down: false, left: false, right: true, trigger: false, 2_000);
        SendCommand(monitored, 2_000, [0x17, 0x01]);

        long pairLands = 2_000 + (3 * Char);
        long pairCursor = pairLands;
        var stream = new List<byte>();
        for (int index = 0; index < 6 && TryAwait(monitored, ref pairCursor, out byte value, out _, silence: 200 * Char); index++)
        {
            stream.Add(value);
        }

        int at = -1;
        for (int index = 0; index + 1 < stream.Count; index++)
        {
            if (stream[index] == 0x02 && stream[index + 1] == 0x28)
            {
                at = index;
            }
        }


        // the other trigger alone: joystick 1's fire is bit 0 of the same byte ($F78F-F793: port 1's $A5)
        var other = new Bench();
        other.Program(1_000);
        other.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: true, 2_000);
        SendCommand(other, 2_000, [0x17, 0x01]);

        long otherCursor = 2_000 + (3 * Char);
        var otherStream = new List<byte>();
        for (int index = 0; index < 6 && TryAwait(other, ref otherCursor, out byte value, out _, silence: 200 * Char); index++)
        {
            otherStream.Add(value);
        }

        bool otherPair = false;
        for (int index = 0; index + 1 < otherStream.Count; index++)
        {
            if (otherStream[index] == 0x01 && otherStream[index + 1] == 0x00)
            {
                otherPair = true;
            }
        }

        Check(otherPair,
            "$17 with only joystick 1's fire held: %000000xy = $01 — joystick 1's fire is bit 0, joystick 0's bit 1",
            "wire held " + string.Join(" ", otherStream.Select(value => $"${value:x2}")) + " — expected a pair $01 $00");

        Check(at >= 0 && monitored.Chip.MonitoredPairs > 0,
            "and $17's pair names both ports — %000000xy has joystick 0's fire in bit 1 and joystick 1's in bit 0, %nnnnmmmm the two levels",
            $"{monitored.Chip.MonitoredPairs} pair(s) queued, the wire held " +
            string.Join(" ", stream.Select(value => $"${value:x2}")) +
            " — expected a pair of $02 $28 (port 0 down+fire, port 1 right; ROM $F778 tests port 0's fire first, as bit 1)");
    }

    // =========================================================================================
    // 23-24. $17's monitored pair and $18's trigger byte, and the key reports they silence.
    // =========================================================================================
    static void TheMonitoringMode()
    {
        Console.WriteLine();
        Console.WriteLine("23. $17 0A — a pair every tenth of a second, and no key report while it is on");

        var bench = new Bench();
        bench.Program(1_000);
        SendCommand(bench, 2_000, [0x17, 0x0A]);

        long lands = 2_000 + (3 * Char);
        bench.Chip.Press(0x1C, lands + Char);     // Return, inside the monitoring window: it must not report
        bench.Chip.Stick(1, up: false, down: true, left: false, right: false, trigger: false, lands + Char);

        long cursor = lands;
        var bytes = new List<(byte Value, long Instant)>();
        for (int index = 0; index < 6 && TryAwait(bench, ref cursor, out byte value, out long instant, silence: 200 * Char); index++)
        {
            bytes.Add((value, instant));
        }

        int pairs = bytes.Count / 2;
        long gap = bytes.Count >= 4 ? bytes[2].Instant - bytes[0].Instant : 0;
        bool keyReport = false;
        foreach ((byte value, long _) in bytes)
        {
            if (value == 0x1C || value == 0x9C)
            {
                keyReport = true;
            }
        }

        Check(pairs >= 2 && Math.Abs(gap - (Second / 10)) <= Column && !keyReport,
            "$17 0A sends a two-byte pair every 3 200 000 ticks and the key pressed meanwhile never appears",
            $"{pairs} pair(s) read ({bytes.Count} bytes), gap={gap} ticks against 3 200 000 (0x0A hundredths of 32 MHz, " +
            $"read at a column's granularity), " +
            $"key report={keyReport}, mode={bench.Chip.Mode}, mouse on={bench.Chip.MouseOn}");
        Check(bytes.Count >= 2 && bytes[1].Value == 0x02,
            "and the pair carries the stick's level in its second byte (%nnnnmmmm, port 1 in the low nibble)",
            $"first pair ${bytes[0].Value:x2} ${(bytes.Count > 1 ? bytes[1].Value : 0):x2} — expected $00 $02 (down)");
    }

    static void TheTriggerMonitoring()
    {
        Console.WriteLine();
        Console.WriteLine("24. $18 — the trigger alone, eight samples to a byte, the first sample the MSB");

        var bench = new Bench();
        bench.Program(1_000);

        SendCommand(bench, 2_000, [0x18]);                       // the mode, before anything is held
        bench.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: true, 50_000);

        long cursor = 2_000 + Char;
        Await(bench, ref cursor);                                // the byte the trigger lands inside
        byte held = Await(bench, ref cursor);                    // and the first byte wholly after it

        bench.Chip.Stick(1, up: false, down: false, left: false, right: false, trigger: false, cursor);
        Await(bench, ref cursor);                                // the byte the release lands inside
        byte released = Await(bench, ref cursor);                // and the first byte wholly after it

        Check(held == 0xFF && released == 0x00 && bench.Chip.FireBytes >= 3,
            "a held trigger is $FF — eight samples of 1 — and a byte wholly after the release is $00",
            $"read a mixed byte, then ${held:x2} while held and ${released:x2} after the release; bytes={bench.Chip.FireBytes} " +
            $"(8 samples of {Char / 8} ticks a byte, {Char} a character)");
    }

    // =========================================================================================
    // 30. The pause and the $F91B resume epilogue (#584): $13 holds the transmitter; every
    //     completed handler that exits through $F91B resumes it ($14 here); $20 and the status
    //     family exit through $F929 and leave it paused; $16 in a monitoring mode is silent.
    // =========================================================================================
    static void TheResumeEpilogue()
    {
        Console.WriteLine();
        Console.WriteLine("30. $13 pause, then $14 — the $F91B epilogue resumes the transmitter every completed handler takes (#584)");

        // leg A: paused — Return's make and break are queued and nothing reaches the ACIA; $14 resumes
        var bench = new Bench();
        bench.Program(1_000);
        SendCommand(bench, 2_000, [0x13]);
        long pausedAt = 2_000 + Char;
        bench.Run(pausedAt + Char);
        bench.Chip.Press(0x1C, pausedAt + (2 * Char));
        bench.Chip.Release(0x1C, pausedAt + (4 * Char));
        bench.Run(pausedAt + (20 * Char));

        long cursor = pausedAt;
        bool heardPaused = TryAwait(bench, ref cursor, out _, out _, silence: 10 * Char);
        long sentPaused = bench.Chip.BytesSent;

        long resumeSend = pausedAt + (30 * Char);
        SendCommand(bench, resumeSend, [0x14]);
        cursor = resumeSend + Char;
        byte make = Await(bench, ref cursor);
        byte release = Await(bench, ref cursor);

        Check(!heardPaused && sentPaused == 0,
            "$13 holds the transmitter — a Return pressed and released while paused puts nothing on the wire",
            $"heard={heardPaused}, bytes sent={sentPaused}");
        Check(make == 0x1C && release == 0x9C,
            "and $14's $F91B epilogue resumes it — the held make and break drain in order",
            $"read ${make:x2} ${release:x2} — expected $1C $9C");

        // leg B: $20 exits through $FC0E's rts, never $F91B — the pause it found stays
        var memory = new Bench();
        memory.Program(1_000);
        SendCommand(memory, 2_000, [0x13]);
        long memoryPaused = 2_000 + Char;
        memory.Run(memoryPaused + Char);
        memory.Chip.Press(0x1C, memoryPaused + (2 * Char));
        long memoryLoad = memoryPaused + (10 * Char);
        SendCommand(memory, memoryLoad, [0x20, 0x00, 0x00, 0x00]);
        long memoryAfter = memoryLoad + (4 * Char);
        memory.Run(memoryAfter + (20 * Char));
        long memoryCursor = memoryAfter;
        bool heardMemory = TryAwait(memory, ref memoryCursor, out _, out _, silence: 10 * Char);

        Check(!heardMemory && memory.Chip.BytesSent == 0,
            "$20 does not resume — its handler exits through $F929, so the queued key stays held",
            $"heard={heardMemory}, bytes sent={memory.Chip.BytesSent}");

        // leg C: a status question ($92) queues its $F6 report and exits through $F929 — still paused
        var status = new Bench();
        status.Program(1_000);
        SendCommand(status, 2_000, [0x13]);
        long statusPaused = 2_000 + Char;
        status.Run(statusPaused + Char);
        SendCommand(status, statusPaused + (10 * Char), [0x92]);
        long statusAfter = statusPaused + (11 * Char);
        status.Run(statusAfter + (20 * Char));
        long statusCursor = statusAfter;
        bool heardStatus = TryAwait(status, ref statusCursor, out _, out _, silence: 10 * Char);

        Check(!heardStatus && status.Chip.BytesSent == 0,
            "a status opcode ($92) queues its $F6 report and its $F929 exit does not resume either",
            $"heard={heardStatus}, bytes sent={status.Chip.BytesSent}");

        // leg D: $16 in $17's monitoring mode — silent (ROM F9CC/F9D5: only $14 and $15 interrogate)
        var monitor = new Bench();
        monitor.Program(1_000);
        SendCommand(monitor, 2_000, [0x17, 0x0A]);
        long monitorAfter = 2_000 + (2 * Char);
        SendCommand(monitor, monitorAfter, [0x16]);
        long monitorSilent = monitorAfter + Char;
        monitor.Run(monitorSilent + (10 * Char));
        long monitorCursor = monitorSilent;
        bool answered = TryAwait(monitor, ref monitorCursor, out byte monitorByte, out _, silence: 10 * Char);

        Check(!answered,
            "$16 in $17's monitoring mode answers nothing — only $14 (events) and $15 (interrogation) interrogate",
            $"first byte ${monitorByte:x2}, bytes sent={monitor.Chip.BytesSent}");
    }

    // =========================================================================================
    // 25-26. The reset window's two latches.
    // =========================================================================================
    static void TheResetWindowLatches()
    {
        Console.WriteLine();
        Console.WriteLine("25. $08 inside the window, then $14 — the mouse and the stick both report");

        var inside = new Bench();
        inside.Program(1_000);
        long at = 2 * Column;
        inside.Chip.ReceiveByte(0x80, at);
        inside.Chip.ReceiveByte(0x01, at);         // the reset: the window opens, $F1 is queued
        inside.Chip.ReceiveByte(0x08, at);         // inside it
        inside.Chip.ReceiveByte(0x14, at);         // and still inside

        Check(inside.Chip.MouseOn && inside.Chip.Mode == StickMode.Events && inside.Chip.BothReporting,
            "a $08 and a $14 landed together are both kept — port 0 stays the mouse and port 1 reports events",
            $"mouse on={inside.Chip.MouseOn}, mode={inside.Chip.Mode}, both={inside.Chip.BothReporting} (Barbarian's case)");

        var outside = new Bench();
        outside.Program(1_000);
        outside.Chip.ReceiveByte(0x80, at);
        outside.Chip.ReceiveByte(0x01, at);
        outside.Run(at + Window + 1);               // the timer's expiry: the window closes
        outside.Chip.ReceiveByte(0x08, at + Window + 2);
        outside.Chip.ReceiveByte(0x14, at + Window + 2);

        Check(outside.Chip.Mode == StickMode.Events && !outside.Chip.MouseOn,
            "the same pair outside the window leaves the stick only — $14 makes port 0 a stick",
            $"mouse on={outside.Chip.MouseOn}, mode={outside.Chip.Mode} " +
            "(the ticket's \"reports mouse only\" is corrected: $14 sets MouseMode off, hatari ikbd.c:2218-2219)");
    }

    static void TheBothDisabledRule()
    {
        Console.WriteLine();
        Console.WriteLine("26. $12 then $1A inside the window — both reporting modes come back on");

        var bench = new Bench();
        bench.Program(1_000);
        long at = 2 * Column;
        bench.Chip.ReceiveByte(0x80, at);
        bench.Chip.ReceiveByte(0x01, at);
        bench.Chip.ReceiveByte(0x12, at);
        bench.Chip.ReceiveByte(0x1A, at);

        Check(bench.Chip.MouseOn && bench.Chip.Mode == StickMode.Events && bench.Chip.BothReporting,
            "$12 and $1A inside the window are both undone — relative mouse and joystick events return",
            $"mouse on={bench.Chip.MouseOn}, mode={bench.Chip.Mode}, both={bench.Chip.BothReporting} (Hammerfist's case)");

        bench.Run(at + Window + 1);                 // the timer's expiry: $F1 leaves, the window closes
        long cursor = at + Window + 1;
        byte version = Await(bench, ref cursor);   // the boot's own answer

        bench.Chip.Move(0, 0, left: true, right: false, cursor);
        byte header = Await(bench, ref cursor);
        byte dx = Await(bench, ref cursor);
        byte dy = Await(bench, ref cursor);

        Check(version == 0xF1 && header == 0xFA && dx == 0 && dy == 0,
            "and the buttons ride in the mouse record while the stick has its own header",
            $"$F1 read first, then ${header:x2} ${dx:x2} ${dy:x2} — expected $FA $00 $00");

        bench.Chip.Stick(1, up: true, down: false, left: false, right: false, trigger: false, cursor);
        byte stick = Await(bench, ref cursor);
        byte level = Await(bench, ref cursor);
        Check(stick == 0xFF && level == 0x01,
            "with the stick reported as $FF instead of $FE — port 0 is still the mouse",
            $"read ${stick:x2} ${level:x2} — expected $FF $01");
    }

    // =========================================================================================
    // 29. The window is silent (`ikbd.c:1022`): a key change inside it is reported by nobody and
    // counted, the same change after the timer is a record. Without the gate a longer window would
    // simply deliver everything it used to drop (#238).
    // =========================================================================================
    static void TheWindowIsSilent()
    {
        Console.WriteLine();
        Console.WriteLine("29. Inside the window nothing leaves — a press there is dropped, the same press after it reports");

        var inside = new Bench();
        inside.Program(1_000);
        inside.Chip.ReceiveByte(0x80, 1_000);
        inside.Chip.ReceiveByte(0x01, 1_000);
        long press = 1_000 + 100_000;              // 3 ms in: inside the window, clear of the reset's own pass
        inside.Chip.Press(0x1C, press);            // posted ahead; the scan meets it inside the window

        long cursor = 1_000 + Window;
        TryAwait(inside, ref cursor, out byte greeting, out long greetingAt, 8 * Char);          // the greeting
        bool saw = TryAwait(inside, ref cursor, out byte made, out long madeAt, 200 * Char);     // and the make

        Check(greeting == 0xF1 && greetingAt >= 1_000 + Window && greetingAt <= 1_000 + Window + 4 * Char
              && inside.Chip.ResetWindowDrops >= 1 && saw && made == 0x1C,
            "a press inside the window leaves nothing on the line when it happens — and the fresh scan reports it as a make",
            $"greeting ${greeting:x2} at {greetingAt} (the timer at {1_000 + Window}), then ${made:x2} at {madeAt} " +
            $"(the press at {press}), in-window refusals {inside.Chip.ResetWindowDrops}, sent {inside.Chip.BytesSent}");

        var after = new Bench();
        after.Program(1_000);
        after.Chip.ReceiveByte(0x80, 1_000);
        after.Chip.ReceiveByte(0x01, 1_000);
        long outside = 1_000 + Window + 4 * Char;   // past the timer
        after.Run(outside);
        after.Chip.Press(0x1C, outside);
        after.Run(outside + Controllers.Columns * Column + 4 * Char);

        Check(after.Chip.BytesSent == 2 && after.Chip.ResetWindowDrops == 0,
            "the same press after the timer is a record — the make follows the greeting",
            $"sent {after.Chip.BytesSent} (the greeting and the make), drops {after.Chip.ResetWindowDrops}, " +
            $"the press at {outside}");
    }

    // =========================================================================================
    // 27-28. The port block: the empty port's answers, and the decode that reaches this chip.
    // =========================================================================================
    static void ThePortBlock()
    {
        Console.WriteLine();
        Console.WriteLine("27. $FF9200 — the empty port, word access only; the pads' constant; nothing moves them");

        var bench = new BusBench();
        bench.Read(1_000, 0xFF9200);                     // word: the joypad register
        bench.Read(1_400, 0xFF9200, bytes: true);        // byte at the same register: refused
        bench.Read(1_800, 0xFF9202);
        bench.Read(2_200, 0xFF9211, bytes: true);
        bench.Read(2_600, 0xFF9213, bytes: true);
        bench.Read(3_000, 0xFF9215, bytes: true);
        bench.Read(3_400, 0xFF9217, bytes: true);
        bench.Read(3_800, 0xFF9220);
        bench.Read(4_200, 0xFF9222);
        bench.Write(4_600, 0xFF9200, 0x1234);            // software pokes it
        bench.Read(5_000, 0xFF9200);
        bench.RunTo(6_000);

        var answers = bench.Driver.Answers;
        Check(answers.Count == 10 && answers[0] == 0xFFFF && answers[2] == 0xFFFF && answers[9] == 0xFFFF,
            "$FF9200 and $FF9202 answer the empty port's released fire bits — and a write changes nothing",
            $"{answers.Count} answers: ${answers[0]:x4}, ${answers[2]:x4}, ${answers[9]:x4} " +
            "(Hatari's $ff = 0xff | DIP << 8, joy.c:403-417)");
        Check(bench.Machine.SystemControlUnit.BusFaults == 1 && answers[1] == 0x0000,
            "a byte access at $FF9200 is a bus error, not a byte of the word",
            $"bus faults=1, the byte read answered ${answers[1]:x4} (no MD record at its answer), " +
            "as joy.c refuses a SIZE_BYTE access at the register");
        Check(answers[3] == 0x24 && answers[4] == 0x24 && answers[5] == 0x24 && answers[6] == 0x24,
            "$FF9211/13/15/17 answer the pads' neutral constant — a defined value, never a conversion",
            $"answered ${answers[3]:x2} ${answers[4]:x2} ${answers[5]:x2} ${answers[6]:x2} " +
            "(STE_JOY_ANALOG_MID_VALUE = $24, joy.c:32 and :630; G5's law is still open)");
        Check(answers[7] == 0x0000 && answers[8] == 0x0000,
            "and the pen's two coordinates answer zero — the addresses decode at last",
            $"$FF9220 ${answers[7]:x4}, $FF9222 ${answers[8]:x4} (joy.c:585-599: \"Lightpen is not supported\")");
    }

    static void ThePortBlockDecode()
    {
        Console.WriteLine();
        Console.WriteLine("28. The decode — every address of the block reaches Controllers and none reaches Sound");

        var bench = new BusBench();
        for (int index = 0; index < 24; index++)         // $FF9200-$FF9217, address by address
        {
            bench.Read(1_000 + (index * 200), (uint)(0xFF9200 + index), bytes: true);
        }

        bench.Read(6_000, 0xFF9220);
        bench.Read(6_400, 0xFF9222);
        bench.RunTo(7_000);

        long controllers = bench.Machine.Controllers.PortReads;
        long sound = bench.Machine.Sound.Reads;
        var answers = bench.Driver.Answers;

        Check(controllers == 26 && sound == 0,
            "all twenty-six accesses are Controllers' — Sound's register file is never touched",
            $"controllers reads={controllers}, sound reads={sound}, alarms={bench.Machine.SystemControlUnit.BusFaults} " +
            "($FF9200–$FF9217 and $FF9220/$FF9222; the \"Microwire\" label that routed them to Sound is corrected)");
        Check(answers[23] == 0x24 && answers[24] == 0x0000 && answers[25] == 0x0000,
            "and the block's own answers arrived: $FF9217's constant and the pen's two zeroes",
            $"$FF9217 answered ${answers[23]:x2}, $FF9220 ${answers[24]:x4}, $FF9222 ${answers[25]:x4}");
    }

    // =========================================================================================
    // The instruments.
    // =========================================================================================

    /// <summary>The table composed from the ROM's own bytes and its modifier path, independently of the model.</summary>
    static byte[] BuildExpectedTable()
    {
        var table = new byte[Controllers.Cells];
        for (int column = 1; column <= 15; column++)
        {
            for (int row = 0; row < 8; row++)
            {
                int index = (column - 4) * 8 + row + 1;
                if (column >= 4 && index < RomTable.Length)
                {
                    table[(column - 1) * 8 + row] = RomTable[index];
                }
            }
        }

        // $F1FE's masks: $04, $08, $10, $20 are bits 2, 3, 4, 5 of the four modifier columns, and
        // $F206's codes are CTRL, LSHIFT, ALT, RSHIFT.
        table[0 * 8 + 2] = 0x1D;
        table[1 * 8 + 3] = 0x2A;
        table[2 * 8 + 4] = 0x38;
        table[3 * 8 + 5] = 0x36;
        return table;
    }

    /// <summary>The next byte the wire carries, polled in column steps so no load instant is skipped.</summary>
    static byte Await(Bench bench, ref long from) =>
        TryAwait(bench, ref from, out byte value, out _) ? value : (byte)0xFF;

    /// <summary>
    /// The wire's next byte and the instant the register held it. A poll every column, so the instant is
    /// the read's own; <paramref name="silence"/> is how long to wait before the wire counts as quiet.
    /// </summary>
    static bool TryAwait(Bench bench, ref long from, out byte value, out long instant, long? silence = null)
    {
        long limit = from + (silence ?? (40 * Char));
        for (long t = from; t <= limit; t += Column)
        {
            int status = bench.Read(0x00, t);
            if ((status & 0x01) != 0)
            {
                value = bench.Read(0x02, t);
                instant = t;
                from = t + 1;
                return true;
            }
        }

        value = 0xFF;
        instant = limit;
        from = limit;
        return false;
    }

    /// <summary>Every relative record the wire carries from the cursor until the wire goes quiet.</summary>
    static List<(byte Header, int Dx, int Dy)> Records(Bench bench, ref long cursor, int limit = 64)
    {
        var records = new List<(byte, int, int)>();
        while (records.Count < limit && TryAwait(bench, ref cursor, out byte header, out _))
        {
            if (header < 0xF8 || header > 0xFB)
            {
                continue;   // not a relative record
            }

            TryAwait(bench, ref cursor, out byte dx, out _);
            TryAwait(bench, ref cursor, out byte dy, out _);
            records.Add((header, (sbyte)dx, (sbyte)dy));
        }

        return records;
    }

    /// <summary>The records' ΔY, summed, and how many there were.</summary>
    static int SumDy(List<(byte Header, int Dx, int Dy)> records, out int count)
    {
        int sum = 0;
        foreach ((byte _, int _, int dy) in records)
        {
            sum += dy;
        }

        count = records.Count;
        return sum;
    }

    /// <summary>A command's bytes, spaced one character apart — the host polls TDRE between them.</summary>
    static void SendCommand(Bench bench, long at, byte[] command)
    {
        long write = at;
        foreach (byte value in command)
        {
            bench.Send(value, write);
            write += Char;
        }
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
    /// One engine, the chip and its two parts, and a double for <c>GPIP4</c>. The chip's registers are
    /// answered at the bus instant and the engine drains what the access woke in the same call
    /// (<c>check-acia</c>'s bench shape).
    /// </summary>
    sealed class Bench : IGpipPins
    {
        public Bench()
        {
            Chip = new Controllers(Engine, TheST.Machine.Machine.ControllersId, "Controllers", this);
            Engine.Add(Chip);
            Engine.Add(Chip.Keyboard);
            Engine.Add(Chip.Midi);
            Chip.Launch();
        }

        public Engine Engine { get; } = new();

        public Controllers Chip { get; }

        /// <summary><c>GPIP4</c>'s levels and their instants — the ACIA's <c>IRQ</c>, wired-OR.</summary>
        public List<(bool Level, long Instant)> Gpip4 { get; } = [];

        public bool DrivePin(int bit, bool level, long instant)
        {
            if (bit == Controllers.GpipIrqBit)
            {
                Gpip4.Add((level, instant));
            }

            return true;
        }

        public void Run(long until) => Engine.Run(until);

        public void Program(long at) => Write(0x00, EmuTosControl, at);

        public ushort Write(int offset, byte value, long at)
        {
            if (at > Engine.MachineTime)
            {
                Engine.Run(at);          // drain what the instant holds *before* the access reads it
            }

            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Chip.Register(offset, value, true, instant);
            Engine.Run(instant);
            return answer;
        }

        public byte Read(int offset, long at)
        {
            if (at > Engine.MachineTime)
            {
                Engine.Run(at);
            }

            long instant = Math.Max(at, Engine.MachineTime);
            ushort answer = Chip.Register(offset, 0, false, instant);
            Engine.Run(instant);
            return (byte)answer;
        }

        public void Send(byte value, long at) => Write(0x02, value, at);

        public byte Data(long at) => Read(0x02, at);

        public int Status(long at) => Read(0x00, at);
    }

    /// <summary>
    /// A machine's bus, driven by the harness's script: the port block decodes in the System Control Unit,
    /// so its rows cannot be measured through the chip's own register method (check-sound-boundary's
    /// bench shape).
    /// </summary>

}
#endif
