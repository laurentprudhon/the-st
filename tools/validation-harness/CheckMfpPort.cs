#if DEBUG
// ============================================================================================
// check-gpip-port — #137 and #140: the eight lines as pins, the multiplexer, and the disk's line.
//
// **What this row is for.** The port is a *read path*, and a read path is landable only when the
// software that polls it can be satisfied — EmuTOS's `timeout_gpip` (`bios/mfp.c`) spins on `GPIP`
// bit 5 for the FDC's `INTRQ`, and the ACSI probe spins on the same bit for the port's `_IRQ`. #137
// landed the drivers (a line is moved by `DrivePin`, `DDR` decides which bits are the data
// register's, the edge detector compares what the port now holds) and measured the two halves it
// could not land: the datasheet's **read-multiplexer** and the **`FDINT` driver on `GPIP5`**. With
// the multiplexer alone the machine never reached the desktop in 1 600 frames — a 4-second retry
// loop, because the devices behind the line could not retire what the honest probe waited for.
//
// **#140 landed both**, in that order: the FDC refuses a search it cannot complete on an empty drive
// and the ACSI probe reaches the port instead of the floppy controller, and then the port's read
// became the multiplexer and the line got its driver. The two rows that were counted `note`s are
// assertions now, and the boot's `waits=` no longer carries the floppy retry loop.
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
        TheWriteMovesNoInput();
        TheDiskLine();
        TheMonoMonitorInvertsTheLine();
        TheEvenLaneAnswersNothing();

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
        bench.Write(3 * Step, Mfp.Ierb, 0x40);       // enable GPIP4 → source 6 (datasheet §4.3.1)
        bench.Write(4 * Step, Mfp.Iprb, 0x00);       // nothing pending from the setup
        int rest = bench.Read(5 * Step, Mfp.Gpip);
        bench.Pin(6 * Step, 4, false);               // the keyboard ACIA's line falls
        int low = bench.Read(7 * Step, Mfp.Gpip);
        bench.Pin(8 * Step, 4, true);                // and rises again
        int high = bench.Read(9 * Step, Mfp.Gpip);
        bench.RunTo((9 * Step) + AnswerSlack);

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
        Console.WriteLine("The wire drivers — XSINT (the DMA sound active line) asserts GPIP7");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);
        bench.Write(2 * Step, Mfp.Aer, 0x00);
        int rest = bench.Read(3 * Step, Mfp.Gpip);
        bench.Active(4 * Step, false);               // XSINT idle: no sound playing
        int idle = bench.Read(5 * Step, Mfp.Gpip);
        bench.Active(6 * Step, true);                // playing: XSINT high
        int playing = bench.Read(7 * Step, Mfp.Gpip);
        bench.RunTo((7 * Step) + AnswerSlack);

        Check(bench.Answer(idle) == Rest,
            "an XSINT idle record leaves GPIP7 high — `XSINT` idle is the colour tube's rest",
            $"GPIP answered {bench.Answer(idle):x2} — expected {Rest:x2} " +
            "(Hatari's dmaSnd: XSINT is 0/LOW when the dma sound is idle, 1/HIGH while it plays)");
        Check(bench.Answer(playing) == (Rest & ~0x80),
            "and playing drives it low — `MONOMON XOR XSINT` with the colour tube's high on the pin",
            $"GPIP answered {bench.Answer(playing):x2} — expected {Rest & ~0x80:x2}");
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
    /// so the even **byte** of `$FFFA00–$FFFA3F` is not a register and the cycle is a bus fault.
    /// Hatari's decode agrees by omission — `ioMemTabST.c` lists the odd addresses only, and the
    /// unassigned bytes take its `IoMem_BusErrorEvenRead`. #340's lane sweep corrected the bench
    /// itself: this row used to issue a *word* read (the default) and assert it faulted, when the
    /// 68000's word cycle asserts LDS too and the MFP answers its odd register in the low lane —
    /// both oracles and the die agree on that (a clean example of a wrong-width row hiding
    /// underneath the very rule it names).
    /// </summary>
    static void TheEvenLaneAnswersNothing()
    {
        Console.WriteLine();
        Console.WriteLine("The even lane — a byte register at an odd address only (the decode's decision)");

        var bench = new Bench();
        int even = bench.Read(1 * Step, 0xFFFA00, bytes: true);
        int odd = bench.Read(2 * Step, 0xFFFA01);
        int word = bench.Read(3 * Step, 0xFFFA00);
        bench.Write(4 * Step, 0xFFFA02, 0xFFA5);   // word at the AER pair: low byte → $FFFA03 (AER)
        int aer = bench.Read(5 * Step, 0xFFFA03);
        bench.RunTo((5 * Step) + AnswerSlack);

        Check(bench.Answer(even) == 0 && bench.Machine.SystemControlUnit.BusFaults == 1,
            "a byte read at $FFFA00 answers nothing: the cycle faults",
            $"answered {bench.Answer(even):x2}, BusFaults {bench.Machine.SystemControlUnit.BusFaults} — " +
            "the model used to answer register 0 at the even byte");

        Check(bench.Answer(odd) == Rest && bench.Machine.SystemControlUnit.BusFaults == 1,
            "and $FFFA01 still answers its register",
            $"answered {bench.Answer(odd):x2}, BusFaults {bench.Machine.SystemControlUnit.BusFaults} (no second fault)");

        Check(bench.Answer(word) == (0xFF00 | Rest),
            "a word read at $FFFA00 answers the odd register in the low lane — LDS is asserted by a word cycle",
            $"answered ${bench.Answer(word):x4} — high lane floats ($FF), low lane is GPIP (${Rest:x2})");

        Check(bench.Answer(aer) == 0x00A5,
            "and a word write at $FFFA02 lands its low byte in AER ($FFFA03) — both strobes, A1–A5 select",
            $"AER answered ${bench.Answer(aer):x2} after `move.w #$FFA5,$FFFA02` (wanted $A5)");
    }

    /// <summary>
    /// The datasheet's read-multiplexer (#140): "when the `GPIP` is read, data will be passed directly
    /// from the bits of the data register for pins which are defined as outputs", inputs "from the
    /// input buffers" — so "a write to the data register does not change an input buffer". With every
    /// line an input, a write of $00 or $FF to the data register moves none of them and fires no edge.
    /// </summary>
    static void TheWriteMovesNoInput()
    {
        Console.WriteLine();
        Console.WriteLine("The multiplexer — a write to the data register does not change an input buffer");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);        // every line an input
        bench.Write(2 * Step, Mfp.Aer, 0x00);        // a falling pin is an edge
        bench.Write(3 * Step, Mfp.Ierb, 0xCF);       // enable every GPIP channel (source 6 too)
        bench.Write(4 * Step, Mfp.Iera, 0xC0);
        bench.Write(5 * Step, Mfp.Iprb, 0x00);       // nothing pending from the setup
        int rest = bench.Read(6 * Step, Mfp.Gpip);
        bench.Write(7 * Step, Mfp.Gpip, 0x00);       // a program writes zeros over the whole port
        int afterZero = bench.Read(8 * Step, Mfp.Gpip);
        bench.Write(9 * Step, Mfp.Gpip, 0xFF);       // and then ones
        int afterOnes = bench.Read(10 * Step, Mfp.Gpip);
        bench.RunTo((10 * Step) + AnswerSlack);

        Check(bench.Answer(rest) == Rest && bench.Answer(afterZero) == Rest,
            "a write of zero to GPIP moves no input buffer — the read still answers the lines",
            $"GPIP answered {bench.Answer(rest):x2} at rest and {bench.Answer(afterZero):x2} after the write — expected {Rest:x2} both times");

        Check(bench.Answer(afterOnes) == Rest,
            "and a write of ones moves none either: the latch is not the pin",
            $"GPIP answered {bench.Answer(afterOnes):x2} — expected {Rest:x2}, with the data register left at $FF");

        Check((bench.Timers.Sample().Pending & 0x00FB) == 0,
            "and no edge fired: the buffers never moved, so no XOR fell",
            $"pending {bench.Timers.Sample().Pending:x4} after two writes that changed only the latch");
    }

    /// <summary>
    /// The mono tube (#180): `MONOMON` is a start-up input the host chose before the boot, and the
    /// 74LS86 at `U209D` XORs it with `SINT` — so on the SM124 the pin is the line's inverse. Colour
    /// is the identity and is the row above; this one is the same wire with the other tube plugged in,
    /// which is the only way software can tell them apart (Hatari's `MFP_Main_Compute_GPIP7`, Steem's
    /// `COLOUR_MONITOR ^ dma_sound_control`).
    /// </summary>
    static void TheMonoMonitorInvertsTheLine()
    {
        Console.WriteLine();
        Console.WriteLine("The SM124 — MONOMON high makes GPIP7 the line's inverse");

        var bench = new Bench(TheST.Machine.Monitor.Mono);
        bench.Write(1 * Step, Mfp.Ddr, 0x00);
        bench.Write(2 * Step, Mfp.Aer, 0x00);
        int rest = bench.Read(3 * Step, Mfp.Gpip);
        bench.Active(4 * Step, false);               // XSINT idle
        int idle = bench.Read(5 * Step, Mfp.Gpip);
        bench.Active(6 * Step, true);                // playing
        int playing = bench.Read(7 * Step, Mfp.Gpip);
        bench.RunTo((7 * Step) + AnswerSlack);

        Check(bench.Answer(rest) == (Rest & ~0x80) && bench.Answer(idle) == (Rest & ~0x80),
            "an idle SM124 holds GPIP7 low — the mono monitor grounds pin 15, and the colour machine reads it high",
            $"GPIP answered {bench.Answer(rest):x2} at its rest and {bench.Answer(idle):x2} with `XSINT` idle " +
            $"(the colour machine reads {Rest:x2})");
        Check(bench.Answer(playing) == Rest,
            "and playing drives it high — the inverse of the colour tube at every level",
            $"GPIP answered {bench.Answer(playing):x2} — expected {Rest:x2}");
    }

    /// <summary>
    /// `GPIP5`'s driver (#140): the WD1772's `INTRQ` through the GSTCMU's NOR, active low — a
    /// completion is a `DiskDone` record with 0. The pin follows the wire, its falling edge is source
    /// 7 (`IPRB` bit 7), and the release leaves the pin high again.
    /// </summary>
    static void TheDiskLine()
    {
        Console.WriteLine();
        Console.WriteLine("The disk's line — FDINT drives GPIP5, and its edge is source 7");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);
        bench.Write(2 * Step, Mfp.Aer, 0x00);
        bench.Write(3 * Step, Mfp.Ierb, 0x80);       // enable GPIP5 → source 7 (datasheet §4.3.1)
        bench.Write(4 * Step, Mfp.Iprb, 0x00);
        int idle = bench.Read(5 * Step, Mfp.Gpip);
        bench.DiskDone(6 * Step, asserted: true);    // the FDC completed: FDINT is 0
        int done = bench.Read(7 * Step, Mfp.Gpip);
        bench.DiskDone(8 * Step, asserted: false);   // the status read cleared it
        int released = bench.Read(9 * Step, Mfp.Gpip);
        bench.RunTo((9 * Step) + AnswerSlack);

        Check(bench.Answer(idle) == Rest && bench.Answer(done) == (Rest & ~0x20),
            "a completion on FDINT drives GPIP5 low",
            $"GPIP answered {bench.Answer(idle):x2} idle and {bench.Answer(done):x2} asserted — expected {Rest & ~0x20:x2}");

        Check(bench.Answer(released) == Rest,
            "the release is the level, not an edge: the pin is high again",
            $"GPIP answered {bench.Answer(released):x2} — expected {Rest:x2}");

        Check((bench.Timers.Sample().Pending & 0x0080) != 0,
            "and the falling edge reached the source the datasheet maps it to — GPIP5 is channel 7",
            $"pending {bench.Timers.Sample().Pending:x4} (IPRB bit 7 is 0x0080)");
    }
}
#endif
