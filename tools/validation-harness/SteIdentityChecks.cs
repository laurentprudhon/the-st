#if DEBUG
// ============================================================================================
// #291 — the identity a guest reads off this machine, and the decode that decides it.
//
// EmuTOS's `detect_dmasound` (roms/emutos-1.4/src/bios/dmasound.c:127-152) asks two questions with
// its own probe: does `$FF8901` (SCNTL) answer — basic STE DMA sound — and does `$FF8941` (the
// Falcon's `gpx_data_port`) *fault*? `check_read_byte` (bios/vectors.S:1389) is a boolean: it answers
// 1 when the access completes and 0 when the 68000 takes a bus error, so the two facts are
//
//     has_dmasound        = the `$FF8901` read completed
//     has_falcon_dmasound = the `$FF8941` read completed
//     has_microwire       = has_dmasound && !has_falcon_dmasound
//
// and an STE build of TOS whose two reads come back (1, 0) opens the LMC1992 at start-up: the mix
// leaves the part's −80 dB power-up and the PSG reaches it. This machine answered *both* — the block
// decoded its whole 256-byte window and answered every byte — so TOS took it for a Falcon, skipped
// `lmc1992_init`, and the machine was silent whatever a guest programmed (the measurement is
// `check-tone`'s, and the reason the tone disk used to open the mixer by hand).
//
// The rows read the two probes through the bus, then the whole `$FF8900–$FF89FF` window address by
// address: "one register too wide" is a claim about every hole in it, not about `$FF8941`.
// ============================================================================================

using TheST.Machine;

namespace TheST.Harness;

internal static class SteIdentityChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;

        Console.WriteLine("check-ste-identity — #291: the two probes TOS takes, and the page's holes");

        TheTwoProbes();
        TheWindow();

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine(
                "ste-identity PASS — $FF8901 answers and $FF8941 faults, so `has_microwire` is 1 and TOS opens the "
                + "LMC1992 itself; the eleven bytes with a read net answer — and `$FF8900`'s word with them — "
                + "and every byte of $FF8900-$FF89FF outside those spans is a bus error");
            return 0;
        }

        Console.WriteLine($"ste-identity FAIL — {_failures} assertion(s)");
        return 1;
    }

    // =========================================================================================
    // 1. The two probes, in TOS's own order, and the tuple it computes from them.
    // =========================================================================================
    static void TheTwoProbes()
    {
        Console.WriteLine();
        Console.WriteLine("1. `detect_dmasound` — the two `check_read_byte` probes, and the identity they decide");

        // **One bench a probe.** The driver walks its script from a coroutine that has already been launched,
        // so a step added after the clock has moved is one it never takes: each row stages its steps first
        // and runs the clock once (the neighbours' benches assert a whole script's totals, this one needs a
        // count between two accesses, so it takes a machine each).
        (ushort answer, long faults) = Probe(0xFF8901);

        (ushort falcon, long afterFalcon) = Probe(0xFF8941);
        (ushort hole, long afterHole) = Probe(0xFF8902);

        Check(faults == 0,
            "`$FF8901` (SCNTL) answers — a machine with no DMA sound would fault here and TOS would report an ST",
            "answered $" + answer.ToString("X4") + ", bus faults " + faults);

        Check(afterFalcon == 1 && falcon == 0x0000,
            "`$FF8941` is a bus error — no net answers it, so TOS does not take this machine for a Falcon",
            "the read answered $" + falcon.ToString("X4") + " (no `MD` record), bus faults " + afterFalcon);

        // The identity, computed the way `dmasound.c` computes it: `check_read_byte` is 1 for a completed
        // access and 0 for one the 68000 bus-errors on.
        int hasDmaSound = faults == 0 ? 1 : 0;
        int hasFalcon = afterFalcon == 1 ? 0 : 1;
        int hasMicrowire = hasDmaSound == 1 && hasFalcon == 0 ? 1 : 0;

        Check(hasDmaSound == 1 && hasFalcon == 0 && hasMicrowire == 1,
            "so the identity is an STE's — `has_dmasound` 1, `has_falcon_dmasound` 0, `has_microwire` 1",
            "(" + hasDmaSound + ", " + hasFalcon + ", " + hasMicrowire + ") — the tuple `lmc1992_init` is reached from");

        Check(afterHole == 1,
            "and a hole beside them is a bus error too — the block's decode does not answer its own gaps",
            "`$FF8902` answered $" + hole.ToString("X4") + ", bus faults " + afterHole);
    }

    /// <summary>One byte read through the bus, and what the decode did with it.</summary>
    static (ushort Answer, long Faults) Probe(uint address, bool word = false)
    {
        var bench = new BusBench();
        bench.Read(1_000, address, bytes: !word);
        bench.RunTo(4_000);

        return (bench.Driver.Answers.Count > 0 ? bench.Driver.Answers[0] : (ushort)0,
            bench.Machine.SystemControlUnit.BusFaults);
    }

    // =========================================================================================
    // 2. The window: the sixteen bytes of its eleven registers, and the two hundred forty that answer nothing.
    // =========================================================================================
    static void TheWindow()
    {
        Console.WriteLine();
        Console.WriteLine("2. `$FF8900–$FF89FF` — the eleven registers with a read net, and every hole in the page");

        // The channel's ten (SCNTL, the frame's base and top, the counter's read-only triple) and the SNDCS
        // window's six bytes: SAMPMOD's two, the Microwire word's two and its mask's two.
        uint[] registers =
        [
            0xFF8901, 0xFF8903, 0xFF8905, 0xFF8907,          // SCNTL, the frame's base (high, mid, low)
            0xFF8909, 0xFF890B, 0xFF890D,                    // the counter, read only
            0xFF890F, 0xFF8911, 0xFF8913,                    // the frame's top
            0xFF8920, 0xFF8921,                              // SAMPMOD, its byte
            0xFF8922, 0xFF8923,                              // the Microwire's word, its byte
            0xFF8924, 0xFF8925,                              // its mask, its byte
        ];

        (List<ushort> answers, long faults) = Sweep(registers);

        Check(faults == 0 && answers.Count == registers.Length,
            "the sixteen bytes of the eleven registers answer — no fault in the block's own address space",
            answers.Count + " read(s), bus faults " + faults);

        Check(answers[0] == 0x0000 && answers[11] == 0x0000 && answers[13] == 0x0000,
            "and their reset answers are the part's: SCNTL off, SAMPMOD 0, the Microwire's word empty",
            "SCNTL $" + answers[0].ToString("X4") + ", SAMPMOD $" + answers[11].ToString("X4")
            + ", the word $" + answers[13].ToString("X4"));

        // **`$FF8900` is not a hole, and TOS 1.62 is the witness that settled it** (#294). This row read it as
        // a word and expected a fault, on the reading that its low half is SCNTL and its high half nothing.
        // Shipped firmware says otherwise: `clr.w $FF8900` is a **read-modify-write** on the 68000, and the
        // STE's BIOS does exactly that on its way into GEM (`bios/startup.S:536`, the microwire setup under
        // its `TOSVERSION >= 0x106` guard) — so a word read of `$FF8900` completes on real hardware, or the
        // shipped OS would bus-error before it ever drew a desktop. Measured on this machine: the fault at
        // `$FF8900` is the first one TOS 1.62 takes, and the boot then dies in an exception storm.
        // `$FF8900–$FF8901` is therefore the register's own span and answers; the row below grades it, and
        // the holes start at `$FF8902`.
        (ushort spanAnswer, long spanFaults) = Probe(0xFF8900, word: true);

        Check(spanFaults == 0 && spanAnswer == 0x0000,
            "a word read of `$FF8900` answers — SCNTL's own span, which `clr.w $FF8900` reads before it clears it",
            "the word read answered $" + spanAnswer.ToString("X4") + ", bus faults " + spanFaults);

        // The holes, one address each: everything in the block that is not one of the sixteen bytes above and
        // not the register's own span. `$FF89FE` is the window's last even address.
        uint[] holes =
        [
            0xFF8902, 0xFF8904, 0xFF8906, 0xFF8908, 0xFF890A, 0xFF890C, 0xFF890E,
            0xFF8910, 0xFF8912, 0xFF8914, 0xFF891F,
            0xFF8926, 0xFF892A, 0xFF892F,
            0xFF8930, 0xFF8950, 0xFF89FE,
        ];

        (List<ushort> holeAnswers, long holeFaults) = Sweep(holes);

        Check(holeFaults == holes.Length && holeAnswers.All(answer => answer == 0x0000),
            "every hole is a bus error — the decode answers the register, never the window it lives in",
            holes.Length + " hole(s) read, " + holeFaults + " fault(s), answers "
            + string.Join(" ", holeAnswers.Select(answer => "$" + answer.ToString("X4")).Distinct()));

        // A store to a hole is not a fault: the array latches it and nothing reads it back (the asymmetry
        // `HasReadNet`/`HasWriteNet` already describes). The read that follows still faults, so the latch is
        // not a register that appeared.
        var storeBench = new BusBench();
        storeBench.Write(1_000, 0xFF8941, 0x34, bytes: true);
        storeBench.Read(2_000, 0xFF8941, bytes: true);
        storeBench.Write(3_000, 0xFF8941, 0x34, bytes: true);
        storeBench.RunTo(6_000);

        Check(storeBench.Machine.SystemControlUnit.BusFaults == 1,
            "a store to a hole latches and does not fault — and the read between two stores still is a bus error",
            "two stores and one read, " + storeBench.Machine.SystemControlUnit.BusFaults + " fault(s)");

        Console.WriteLine();
    }

    /// <summary>A whole script of byte (or word) reads on one machine, and the totals it left.</summary>
    static (List<ushort> Answers, long Faults) Sweep(uint[] addresses)
    {
        var bench = new BusBench();
        long at = 1_000;

        foreach (uint address in addresses)
        {
            bench.Read(at, address, bytes: (address & 1) == 0);
            at += 800;
        }

        bench.RunTo(at + 900);
        return (bench.Driver.Answers.ToList(), bench.Machine.SystemControlUnit.BusFaults);
    }

    static void Check(bool condition, string assertion, string measured)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine("   " + (condition ? "ok  " : "FAIL") + "  " + assertion);
        Console.WriteLine("         " + measured);
    }
}
#endif
