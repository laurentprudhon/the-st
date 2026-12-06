// ============================================================================================
// check-address-path — #134, block 1: sheet 23's table is one decode over four request terms, and
// the refresh cycle is CAS-less because the bank select drops it, not because the phase does.
//
// **Every expectation below is written from the drawing, never taken from the chip.** The five rows
// are sheet 23's printed table ("MEMORY ADDR MUX 1 OF 3"), the ten muxes are sheet 25's `MX41`
// cells, the CAS equation is sheet 22's `CAS0L = ~(TIME2 & LCYCSELB & RAM1A & VOS)` and the lane
// order is sheet 49's five successive cycles (`video`, `cpu`, `sound`, `cpu`, `refresh`). A row that
// asked `SourceFor` for its expected answer could not fail.
//
// The rows, in the order the ticket states the falsifier:
//
//   1. one slot of each of the five rows — the four select terms as the sheet prints them
//   2. the contested slot: `REF = 1` wins over `SADSEL` (the table's `X  X  1  1` row)
//   3. the two request terms are complementary — no slot is owed to two owners
//   4. the external rows ignore `REF` and `SADSEL`: `IXDMAB` alone picks CPU or DMA
//   5. the class is the phase, so one window's two slots have two owners
//   6. the refresh cycle is CAS-less where the video cycle is not — asserted on the source, because
//      `CasIsAsserted` answers true in *every* slot and the CAS equation has no `ADDRSEL` term
// ============================================================================================

using TheST.Machine.Chips;
using AddressSource = TheST.Machine.Chips.SystemControlUnit.AddressSource;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class AddressPathChecks
{
    static int _failures;

    // ---- the sheet's own numbers, written here ------------------------------------------------
    const int WindowTicks = 16;   // 500 ns: one internal slot, then one external one (design §3)
    const int SlotTicks = 8;      // 250 ns
    const int CasPhase = 2;       // sheet 48: CAS falls two numbers after each RAS

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-address-path — #134: sheet 23's one decode, and the CAS-less refresh asserted on the source");
        Console.WriteLine();

        TheTable();
        TheContestedSlot();
        TheComplementaryTerms();
        TheExternalSlot();
        TheClassIsThePhase();
        TheRefreshIsCasLess();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "address-path PASS"
            : $"address-path FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the table, row by row -------------------------------------------------------------

    static void TheTable()
    {
        Console.WriteLine("sheet 23, \"MEMORY ADDR MUX 1 OF 3\" — five rows, one select each");

        // (IXDMAB, SADSEL, REF, ADDRSELB) exactly as the sheet prints them; `null` is the sheet's `X`.
        (string Row, bool? Ixdma, bool? Sadsel, bool? Ref, bool Addrsel, AddressSource Owner)[] rows =
        [
            ("X  X  1  1   REF  ", null,  null,  true,  true,  AddressSource.Refresh),
            ("X  1  0  1   SOUND", null,  true,  false, true,  AddressSource.Sound),
            ("X  0  0  1   VIDEO", null,  false, false, true,  AddressSource.Video),
            ("1  X  X  0   CPU  ", true,  null,  null,  false, AddressSource.Cpu),
            ("0  X  X  0   DMA  ", false, null,  null,  false, AddressSource.Dma),
        ];

        bool all = true;
        int slots = 0;

        foreach (var row in rows)
        {
            // a "don't care" is driven both ways: the row must answer the same owner on both
            bool rowHolds = true;
            var detail = string.Empty;

            foreach (bool ixdma in Levels(row.Ixdma))
            {
                foreach (bool sadsel in Levels(row.Sadsel))
                {
                    foreach (bool @ref in Levels(row.Ref))
                    {
                        slots++;
                        AddressSource measured = SystemControlUnit.SourceFor(row.Addrsel, @ref, sadsel, ixdma);

                        if (measured != row.Owner && rowHolds)
                        {
                            rowHolds = false;
                            detail = $"IXDMAB={Flag(ixdma)} SADSEL={Flag(sadsel)} REF={Flag(@ref)} " +
                                     $"ADDRSELB={Flag(row.Addrsel)} answered {measured}, the sheet says {row.Owner}";
                        }
                    }
                }
            }

            all &= rowHolds;
            Console.WriteLine($"   {(rowHolds ? "ok  " : "FAIL")}  {row.Row} → {row.Owner}" +
                              (detail.Length == 0 ? string.Empty : $" — {detail}"));
        }

        Check(all, "every row of the table names its owner, with the sheet's `X` entries driven both ways",
            $"{rows.Length} row(s), {slots} slot(s) exactly one owner each");
        Console.WriteLine();
    }

    // ---- 2. REF wins over SADSEL --------------------------------------------------------------

    static void TheContestedSlot()
    {
        Console.WriteLine("the contested slot — `REF = 1` beats a pending sound request (the table's first row)");

        AddressSource contested = SystemControlUnit.SourceFor(internalSlot: true, refresh: true, soundSelect: true, cpuSelect: false);

        Check(contested == AddressSource.Refresh,
            "an internal slot with both request terms up is the refresh's: `REF` is the table's first row",
            $"REFRESH=1 SADSEL=1 ADDRSELB=1 → {contested}");

        // and the arm order is the sheet's, not a ranking: sound is chosen only with REF low
        AddressSource sounded = SystemControlUnit.SourceFor(internalSlot: true, refresh: false, soundSelect: true, cpuSelect: false);
        Check(sounded == AddressSource.Sound,
            "with `REF` low the same slot is the sound's — the arms are a decode, not a priority",
            $"REFRESH=0 SADSEL=1 ADDRSELB=1 → {sounded}");
        Console.WriteLine();
    }

    // ---- 3. the two request terms cannot both be true -----------------------------------------

    static void TheComplementaryTerms()
    {
        Console.WriteLine("`REF` and `SNDEN` — one gate group, two complementary terms (sheet 20, study §5.1)");

        bool complement = true;
        bool owed = true;
        var detail = string.Empty;

        foreach (bool windowOpen in new[] { false, true })
        {
            foreach (bool soundRequest in new[] { false, true })
            {
                bool refresh = SystemControlUnit.RefreshIsOwed(internalSlot: true, windowOpen, soundRequest);
                bool sound = SystemControlUnit.SoundIsEnabled(windowOpen, soundRequest);

                if (refresh && sound)
                {
                    complement = false;
                    detail = $"HDE1={Flag(windowOpen)} SREQ={Flag(soundRequest)}: both terms up";
                }

                // the owner equation of design §4, recomputed here: video while the window is open,
                // else sound while a request is pending, else refresh
                AddressSource wanted = windowOpen ? AddressSource.Video
                    : soundRequest ? AddressSource.Sound
                    : AddressSource.Refresh;

                if (SystemControlUnit.SourceFor(true, refresh, sound, cpuSelect: false) != wanted)
                {
                    owed = false;
                    detail = $"HDE1={Flag(windowOpen)} SREQ={Flag(soundRequest)}: the equation says {wanted}";
                }
            }
        }

        Check(complement, "no slot is ever owed to both the sound and the refresh",
            "four combinations of the window and the request: both terms up, 0 times");
        Check(owed, "and the four combinations reproduce the owner equation as a consequence of the gates",
            "video if the window is open, else sound if a request is pending, else refresh" +
            (detail.Length == 0 ? string.Empty : $" — {detail}"));
        Console.WriteLine();
    }

    // ---- 4. the external half consults four other inputs --------------------------------------

    static void TheExternalSlot()
    {
        Console.WriteLine("the external slot — `IXDMAB` alone picks the CPU or the granted master (sheet 19)");

        bool ignores = true;

        foreach (bool @ref in new[] { false, true })
        {
            foreach (bool sadsel in new[] { false, true })
            {
                ignores &= SystemControlUnit.SourceFor(false, @ref, sadsel, cpuSelect: true) == AddressSource.Cpu
                           && SystemControlUnit.SourceFor(false, @ref, sadsel, cpuSelect: false) == AddressSource.Dma;
            }
        }

        Check(ignores, "`REF` and `SADSEL` are not consulted on an external slot — the row's two `X`s",
            "IXDMAB=1 → CPU, IXDMAB=0 → DMA, all four request combinations");
        Console.WriteLine();
    }

    // ---- 5. the class is the phase, and a window has two owners -------------------------------

    static void TheClassIsThePhase()
    {
        Console.WriteLine("the live path at phase 0 and phase 8 of a window — the class is `TIME0`, never a schedule");

        var machine = new MachineModel();
        SystemControlUnit scu = machine.SystemControlUnit;

        // a reset chip: the window shut, no sound request (nothing drives `SREQ` yet), no master on
        // the bus. `IXDMAB` is the *bus's ownership* since #163, and the acknowledge is what says so.
        AddressSource internalSlot = scu.SourceAt(0);
        AddressSource externalSlot = scu.SourceAt(SlotTicks);

        Check(internalSlot == AddressSource.Refresh,
            "the internal slot of an unclaimed window is the refresh's",
            $"phase 0: {internalSlot} (HDE1=0, SREQ=0)");

        Check(externalSlot == AddressSource.Cpu,
            "the external slot of the same window is the CPU's — it holds the bus",
            $"phase {SlotTicks}: {externalSlot} (BGACK=0, no granted master)");

        // the new contract, in one pair (#163): while a master holds `BGACK` the external slot
        // answers **it** and the CPU is not answered. The bench drives the blitter's own entry in the
        // acknowledge net — the board's second driver — because the row is about the net, not a pin.
        // The slot grid alternates from tick 0 (`TIME0`'s polarity): 0…7 internal, 8…15 external, so
        // an external instant is `SlotTicks` into any window. The writes are drained at their own
        // instant — a record dated ahead of the machine is queued, and `SourceAt` reads the log.
        long external = SlotTicks;
        long later = 3 * SlotTicks;     // 24: the same phase in the next window

        machine.Grant.Bgack.Drive(TheST.Machine.Machine.BlitterId, machine.Blitter, 0, asserted: true);
        machine.Engine.Run(0);
        AddressSource held = scu.SourceAt(external);

        machine.Grant.Bgack.Drive(TheST.Machine.Machine.BlitterId, machine.Blitter, external, asserted: false);
        machine.Engine.Run(external);
        AddressSource returned = scu.SourceAt(later);

        Check(held == AddressSource.Dma && returned == AddressSource.Cpu,
            "while another master holds BGACK the external slot answers the master, and the CPU again when it lets go",
            $"BGACK held → {held}, released → {returned}");

        Check(internalSlot != externalSlot && SystemControlUnit.SlotIsInternal(0) != SystemControlUnit.SlotIsInternal(SlotTicks),
            "one window, two owners — the alternation sheet 49 draws cycle for cycle",
            $"tick 0 → {internalSlot}, tick {SlotTicks} → {externalSlot}, {WindowTicks} phases to the window");
        Console.WriteLine();
    }

    // ---- 6. the refresh is CAS-less on the bank select, not on the phase ----------------------

    static void TheRefreshIsCasLess()
    {
        Console.WriteLine("`CAS` — a pure decode of `TIME2` in every slot, and the bank select that drops the refresh");

        // the trap first: the phase says asserted, for every owner, at phase 2 of both slots
        bool phaseSaysAsserted = true;
        for (int slot = 0; slot < 2; slot++)
        {
            long slotStart = (long)slot * SlotTicks;
            phaseSaysAsserted &= SystemControlUnit.CasIsAsserted(slotStart + CasPhase)
                                 && !SystemControlUnit.CasIsAsserted(slotStart + CasPhase - 1);
        }

        Check(phaseSaysAsserted,
            "`CasIsAsserted` answers true at phase 2 of both slots — it carries no `ADDRSEL` term",
            "sheet 22: CAS0L = ~(TIME2 & LCYCSELB & RAM1A & VOS): the phase alone, so it cannot see the owner");

        AddressSource[] sources =
        [
            AddressSource.Video, AddressSource.Sound, AddressSource.Refresh, AddressSource.Cpu, AddressSource.Dma,
        ];

        bool onlyRefresh = true;
        var detail = new List<string>();

        foreach (AddressSource source in sources)
        {
            bool bank = SystemControlUnit.BankSelectIsAsserted(source);
            detail.Add($"{source}={(bank ? "CAS" : "RAS only")}");
            onlyRefresh &= bank == (source != AddressSource.Refresh);
        }

        Check(onlyRefresh,
            "the refresh cycle is the one CAS-less access, and it is the source that says so — sheet 49's lanes",
            string.Join(", ", detail));
        Console.WriteLine();
    }

    // ---- the verdict --------------------------------------------------------------------------

    static string Flag(bool value) => value ? "1" : "0";

    /// <summary>A don't-care term is driven both ways; a printed one, as printed.</summary>
    static bool[] Levels(bool? printed) => printed is null ? [false, true] : [printed.Value];

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
