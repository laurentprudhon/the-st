#if DEBUG
// ============================================================================================
// check-controllers — #146: the keyboard on the wire.
//
// **The chip is not in `Machine` yet.** `Controllers` is still the stub (`$02` for ever, now named
// `ControllersStub`), and the boot pair is the gate's proof of it: the stub's `$FFFC00` read is the
// `TDRE` the ROM's `ikbd_writew($8001)` sees, and a part with a 40 960-tick transmitter would make
// the second write spin. The part is built in the bench, as #145 built the ACIA and #121 the WD1772.
//
// **The expected instants are arithmetic, written as literals.** Ten bits × 640 ticks a bit at
// ÷64 is 40 960 a character, in each direction: a byte the host writes reaches the IKBD one
// character later (the ACIA's seam), and the IKBD's reply loads the ACIA one character after that.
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
        TheMachineStillAnswersTheStub();
        TheColumnIsTheLatency();
        TheStuckKeyScanPrecedesTheVersion();
        TheDebounceResamplesRatherThanReports();
        TheTableIsHatariKeys();
        TheScanIsOneResumeAColumn();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "controllers PASS" : $"controllers FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // Row 1. `$80 $01` answers `$F1` exactly one character after the second byte's arrival.
    // =========================================================================================
    static void TheResetHandshake()
    {
        Console.WriteLine("1. The reset handshake — $80 $01, and $F1 one character after the command lands");

        var bench = new Bench();
        long program = 1_000;
        bench.Program(program);

        long first = program + 200;
        long second = first + Char;             // the host polls TDRE; one character after $80
        long lands = second + Char;             // the command byte's own character on the wire
        long reply = lands + Char;              // the version byte's character

        bench.Send(0x80, first);
        bench.Send(0x01, second);

        int before = bench.Status(reply - 1);
        byte answer = bench.Data(reply);
        int consumed = bench.Status(reply + 1);

        Check((before & 0x01) == 0 && answer == 0xF1,
            "$80 $01 answers $F1 one character after the second byte's arrival",
            $"$80 at {first}, $01 at {second}, the command lands {lands} (one character), $F1 in the register at {reply} " +
            $"(one character later, {reply - second} ticks from the write) — before it RDRF is {(before & 0x01) != 0}");
        Check(bench.Chip.Resets == 1 && (consumed & 0x01) == 0,
            "the reset ran once and reading the byte clears RDRF",
            $"resets={bench.Chip.Resets}, status ${consumed:x2} after the read");
        Check(!bench.Chip.ResetWindowOpen && bench.Chip.ResetWindowClosesAt == lands,
            "the reset's window opened at the command's consumption and closed when $F1 left",
            $"open now={bench.Chip.ResetWindowOpen}, closed at {bench.Chip.ResetWindowClosesAt} — the command landed {lands}");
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

        var buffer = new Bench();
        long at = 1_000;
        buffer.Program(at);
        buffer.Chip.ReceiveByte(0x20, at + 100);   // memory load: three parameters, then a data phase
        buffer.Chip.ReceiveByte(0x01, at + 101);
        buffer.Chip.ReceiveByte(0x02, at + 102);
        buffer.Chip.ReceiveByte(0x7F, at + 103);   // 127 data bytes follow
        for (int data = 0; data < 7; data++)
        {
            buffer.Chip.ReceiveByte((byte)data, at + 104 + data);
        }

        int filled = buffer.Chip.BufferCount;
        buffer.Chip.ReceiveByte(0x55, at + 200);   // the eighth

        Check(filled == 7 && buffer.Chip.RefusedBytes == 1,
            "the command buffer fills to 7 and refuses the eighth byte",
            $"buffer count={filled} (the bound is 7 of 8), refused={buffer.Chip.RefusedBytes}");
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

        long wake = settle + Second;
        SendCommand(bench, settle, [0x1B, 0x19, 0x01, 0x31, 0x12, 0x34, 0x56]);
        bench.Run(wake + Column * 2);
        byte moved = bench.Chip.ClockCell(5);

        Check(moved == 0x57,
            "and with the month set, one second later the seconds have moved",
            $"seconds ${moved:x2} at {wake} — expected $57");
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
    }

    // =========================================================================================
    // Row 9. The machine still answers the stub: the boot's pair is the gate's, quoted in the record.
    // =========================================================================================
    static void TheMachineStillAnswersTheStub()
    {
        Console.WriteLine();
        Console.WriteLine("9. The machine — the chip is built in the bench, so the boot pair cannot move");

        var machine = new TheST.Machine.Machine();
        ushort status = machine.Controllers.Register(0x00, 0x00, false);
        ushort data = machine.Controllers.Register(0x02, 0x00, false);

        Check(status == 0x02 && data == 0x00,
            "Machine.Controllers is still the stub — $FFFC00 $02 and $FFFC02 $00",
            $"$FFFC00 ${status:x2}, $FFFC02 ${data:x2}; the boot pair is quoted in the resolution comment");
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

        long breakAt = lands + Char;
        byte breaker = bench.Data(breakAt);
        byte version = bench.Data(breakAt + Char);

        Check(breaker == 0x9D && version == 0xF1,
            "the stuck key's break ($9D) precedes the version byte ($F1), as the firmware writes them",
            $"read ${breaker:x2} at {breakAt}, ${version:x2} at {breakAt + Char} — expected $9D then $F1");
        Check(bench.Chip.StuckKeyBreaks == 1,
            "the reset's walk emitted exactly one break for the one closed cell",
            $"breaks={bench.Chip.StuckKeyBreaks}");

        long cursor = breakAt + Char;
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
    static byte Await(Bench bench, ref long from)
    {
        long limit = from + 40 * Char;
        for (long t = from; t <= limit; t += Column)
        {
            int status = bench.Read(0x00, t);
            if ((status & 0x01) != 0)
            {
                byte value = bench.Read(0x02, t);
                from = t + 1;
                return value;
            }
        }

        from = limit;
        return 0xFF;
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
}
#endif
