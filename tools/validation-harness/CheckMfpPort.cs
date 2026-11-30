#if DEBUG
// ============================================================================================
// check-gpip-port — #137: the eight lines as pins, and the half of the port that could land.
//
// **What landed, and what did not.** The port's *drivers* are real: a line is moved by a driver
// (`DrivePin`, fed by the `SINT` and `FDINT` wires and by a `Pin` step), the register's input bits
// hold those levels, `DDR` decides which bits are an output's, and the edge detector compares what
// the register now holds. The **read-multiplexer** — the datasheet's separate latch, so that a write
// to the data register cannot move an input buffer — did **not** land, and the rows below say so
// instead of pretending otherwise: EmuTOS's device probes read this register (`timeout_gpip` polls
// `GPIP` bit 5 for the FDC's `INTRQ`), and with the multiplexer in place this machine's FDC and ACSI
// models cannot retire what the probes then wait for. Measured 2026-11-30: the desktop is never
// reached in 1 600 frames and the run sits in a 4-second retry loop (`f131-330@e02fe4/4000ms`,
// `f462-661`, `f794-993`, `f1125-1324`), where the blessed tree reaches it at 603. #125 measured the
// same trap from the other side, with `GPIP5` alone. The gap is `design/timers-and-events.md` §7's
// open half and #130's acknowledge path.
// ============================================================================================

using TheST.Machine.Chips;
using static TheST.Harness.MfpCheck;

namespace TheST.Harness;

internal static class MfpPortChecks
{
    /// <summary>The lines' image at rest: the tied lines, `CTS` low, `XSINT` at the display's level.</summary>
    const byte Rest = 0xFB;

    internal static int Run()
    {
        Reset();
        Console.WriteLine("check-gpip-port — #137: the drivers, the direction register, and the decode's lane");

        TheDriversMoveTheLines();
        TheWireDrivers();
        TheOutputIsTheRegister();
        TheReadModifyTheWrite();
        TheEvenLaneAnswersNothing();
        NotLanded();

        Console.WriteLine();
        Console.WriteLine(Failures == 0 ? "gpip-port PASS" : $"gpip-port FAIL — {Failures} assertion(s)");
        return Failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// A driver moves a line: the register's bit follows the level, the read answers it, and the
    /// falling edge reaches the source the datasheet maps it to (`GPIP4` is channel 6).
    /// </summary>
    static void TheDriversMoveTheLines()
    {
        Console.WriteLine();
        Console.WriteLine("A driver moves a line — the register's bit is the input buffer's level");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);        // every line an input
        bench.Write(2 * Step, Mfp.Aer, 0x00);        // active low: a falling pin is an edge
        bench.Write(3 * Step, Mfp.Iprb, 0x00);       // nothing pending from the setup
        int rest = bench.Read(4 * Step, Mfp.Gpip);
        bench.Pin(5 * Step, 4, false);               // the keyboard ACIA's line falls
        int low = bench.Read(6 * Step, Mfp.Gpip);
        bench.Pin(7 * Step, 4, true);                // and rises again
        int high = bench.Read(8 * Step, Mfp.Gpip);
        bench.RunTo((8 * Step) + AnswerSlack);

        Check(bench.Answer(rest) == Rest,
            "at rest the register holds the lines' image",
            $"GPIP answered {bench.Answer(rest):x2} — expected {Rest:x2}");

        Check(bench.Answer(low) == (Rest & ~0x10),
            "a driven line falls in the register the read answers",
            $"GPIP answered {bench.Answer(low):x2} — expected {Rest & ~0x10:x2} (bit 4 low)");

        Check(bench.Answer(high) == Rest,
            "and rises back",
            $"GPIP answered {bench.Answer(high):x2} — expected {Rest:x2}");

        Check((bench.Timers.Sample().Pending & 0x0040) != 0,
            "and its falling edge reached the source the datasheet maps it to — GPIP4 is channel 6",
            $"pending {bench.Timers.Sample().Pending:x4} (IPRB bit 6 is 0x0040)");
    }

    /// <summary>
    /// The two lines the board actually drives are moved by their wires, not by a program: `SINT`
    /// asserts `GPIP7` (`XSINT`), and a `FDINT` record would assert `GPIP5` — the second is the one
    /// that is not wired, and the row asserts the first.
    /// </summary>
    static void TheWireDrivers()
    {
        Console.WriteLine();
        Console.WriteLine("The wire drivers — SINT asserts GPIP7");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);
        bench.Write(2 * Step, Mfp.Aer, 0x00);
        int rest = bench.Read(3 * Step, Mfp.Gpip);
        bench.Sink(4 * Step, false);                 // XSINT idle: no sound playing
        int idle = bench.Read(5 * Step, Mfp.Gpip);
        bench.Sink(6 * Step, true);                  // a frame end: XSINT high
        int playing = bench.Read(7 * Step, Mfp.Gpip);
        bench.RunTo((7 * Step) + AnswerSlack);

        Check(bench.Answer(idle) == (Rest & ~0x80),
            "a SINT record with the line idle drives GPIP7 low",
            $"GPIP answered {bench.Answer(idle):x2} — expected {Rest & ~0x80:x2} " +
            "(Hatari's dmaSnd: XSINT is 0/LOW when the dma sound is idle, 1/HIGH while it plays)");
        Check(bench.Answer(playing) == Rest,
            "and a frame end drives it high",
            $"GPIP answered {bench.Answer(playing):x2} — expected {Rest:x2}");
        Check(bench.Answer(rest) is 0xFB or 0x7B,
            "the rest image is the model's own choice, stated",
            $"GPIP answered {bench.Answer(rest):x2} before any driver moved a line");
    }

    /// <summary>
    /// `DDR` decides what a bit means: with the line an output, the register's bit is the data
    /// register's and a driver cannot move it — the part drives the pin.
    /// </summary>
    static void TheOutputIsTheRegister()
    {
        Console.WriteLine();
        Console.WriteLine("The output — a driver loses to the data register");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Gpip, Rest);       // the data register: bit 4 says one
        bench.Write(2 * Step, Mfp.Ddr, 0x10);        // and the line is an output
        bench.Pin(3 * Step, 4, false);               // the driver pulls it low: no effect
        int read = bench.Read(4 * Step, Mfp.Gpip);
        bench.RunTo((4 * Step) + AnswerSlack);

        Check(bench.Answer(read) == Rest,
            "an output's bit answers the data register, not the driver",
            $"GPIP answered {bench.Answer(read):x2} — expected {Rest:x2}: the latch's bit 4 is one and the " +
            "driver's pull is refused");
    }

    /// <summary>
    /// The datasheet's consequence the study calls the corner worth having: read the port with a line
    /// low, write the same byte back, make the line an output — and the port drives that low level
    /// out. It holds here because the read answered the line's level and the write stored it.
    /// </summary>
    static void TheReadModifyTheWrite()
    {
        Console.WriteLine();
        Console.WriteLine("The read-modify-write — the level read is the level driven out");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Gpip, Rest);       // the data register: bit 4 says one
        bench.Pin(2 * Step, 4, false);               // the line is low
        int read = bench.Read(3 * Step, Mfp.Gpip);   // the program's read: bit 4 comes from the line
        bench.Write(4 * Step, Mfp.Gpip, Rest & ~0x10);   // and its write: the byte it read, written back
        bench.Write(5 * Step, Mfp.Ddr, 0x10);        // now the line is an output
        int driven = bench.Read(6 * Step, Mfp.Gpip);
        bench.RunTo((6 * Step) + AnswerSlack);

        Check(bench.Answer(read) == (Rest & ~0x10),
            "the program reads the line, not the latch",
            $"GPIP answered {bench.Answer(read):x2} with the latch's bit 4 set and the line low");

        Check((bench.Answer(driven) & 0x10) == 0,
            "and the output drives that low level out",
            $"GPIP answered {bench.Answer(driven):x2} — bit 4 low, where the latch's old value was one");
    }

    /// <summary>
    /// #130's row 5, and the decode that owns it: `RS1–RS5` are `A1–A5` and `DS` is the lower strobe,
    /// so the even byte of `$FFFA00–$FFFA3F` is not a register and the cycle is a bus fault. Hatari's
    /// decode agrees by omission — `ioMemTabST.c` lists the odd addresses only, and the unassigned
    /// bytes take its `IoMem_BusErrorEvenRead`.
    /// </summary>
    static void TheEvenLaneAnswersNothing()
    {
        Console.WriteLine();
        Console.WriteLine("The even lane — a register at an odd address only (the decode's decision)");

        var bench = new Bench();
        int even = bench.Read(1 * Step, 0xFFFA00);
        int odd = bench.Read(2 * Step, 0xFFFA01);
        bench.RunTo((2 * Step) + AnswerSlack);

        Check(bench.Answer(even) == 0 && bench.Machine.SystemControlUnit.BusFaults == 1,
            "a byte read at $FFFA00 answers nothing: the cycle faults",
            $"answered {bench.Answer(even):x2}, BusFaults {bench.Machine.SystemControlUnit.BusFaults} — " +
            "the model used to answer register 0 at the even byte");

        Check(bench.Answer(odd) == Rest && bench.Machine.SystemControlUnit.BusFaults == 1,
            "and $FFFA01 still answers its register",
            $"answered {bench.Answer(odd):x2}, BusFaults {bench.Machine.SystemControlUnit.BusFaults} (no second fault)");
    }

    /// <summary>
    /// The counted gap, printed rather than asserted: the two halves of the port that #130 owns, with
    /// the numbers that stopped them, so the next session reads why and not a shrug.
    /// </summary>
    static void NotLanded()
    {
        Console.WriteLine();
        Console.WriteLine("Not landed, and counted — #130's chain");
        Console.WriteLine("   note  the read-multiplexer (a separate latch, so a GPIP write cannot move an input):");
        Console.WriteLine("         with it in place the boot takes EmuTOS's honest device probing, and this");
        Console.WriteLine("         machine never reaches the desktop in 1 600 frames — a 4-second retry loop at");
        Console.WriteLine("         e02fe4, repeating every 331 frames (measured 2026-11-30, #137)");
        Console.WriteLine("   note  the `FDINT` driver on GPIP5: measured the same way, and by #125 from the other");
        Console.WriteLine("         side — `GPIP5` is shared with `HDINT`, and TOS's ACSI probe reads a floppy");
        Console.WriteLine("         interrupt as a hard-disk answer it cannot retire");
    }
}
#endif
