using System.Collections.Immutable;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One low-memory row: address, name, whether it is an exception vector or a TOS sysvar, notes and the subscription contract.</summary>
/// <remarks>
/// The subscription fields carry the interrupt path the vector table answers: <see cref="Source"/>
/// is the event or line that raises the vector, <see cref="Enable"/> the register bit that must be
/// set, <see cref="Ack"/> how the cause is acknowledged, <see cref="Handler"/> the entry
/// convention, and <see cref="Provenance"/> the file the facts come from. MFP vectors are listed
/// at the default vector base ($40, EmuTOS's <c>mfp_init</c> writes VR = $48): source n sits at
/// vector 64+n = slot $100+4n; a program that changes VR's high nibble moves every MFP vector.
/// </remarks>
public sealed record LowMemoryRow(
    uint Address,
    string Name,
    bool IsVector,
    string Notes,
    string Family = "",
    string Source = "",
    string Enable = "",
    string Ack = "",
    string Handler = "",
    string Provenance = "");

/// <summary>Exception vectors ($000–$3FF) and low-memory sysvars ($400–$5FF): pure data and lookup.</summary>
public static class LowMemoryMap
{
    /// <summary>The handler convention every interrupt vector shares (design/timers-and-events.md section 5; the 68000 exception handbook as the core implements it).</summary>
    public const string HandlerConvention =
        "interrupt handlers end with rte; the 68000 pushes SR and PC (group-1/2 frame, 8 bytes) at entry, or a 14-byte group-0 frame for a bus/address error; the CPU runs in supervisor mode; " +
        "d0/d1/a0/a1 are the scratch registers TOS and its callers treat as clobbered, the handler saves any other register it uses; " +
        "the MFP source clears pending at the IACK cycle, not at rte";

    public static readonly ImmutableArray<LowMemoryRow> Rows = Build();

    public static LowMemoryRow? Find(uint address, uint width = 2)
    {
        // An operand may address a long sysvar's low word (e.g. $44E) or point inside it.
        uint canonical = address & 0x00FF_FFFF;
        LowMemoryRow? best = null;
        foreach (LowMemoryRow row in Rows)
        {
            if (canonical >= row.Address && canonical < row.Address + 4 &&
                (best is null || row.Address >= best.Address))
            {
                best = row;
            }
        }

        return best ?? Rows.FirstOrDefault(row => row.Address == canonical);
    }

    public static ImmutableArray<string> NamesAt(uint address)
    {
        uint canonical = address & 0x00FF_FFFF;
        var names = ImmutableArray.CreateBuilder<string>();
        foreach (LowMemoryRow row in Rows)
        {
            if (row.Address == canonical)
            {
                names.Add(row.Name);
            }
        }

        return names.ToImmutable();
    }

    static ImmutableArray<LowMemoryRow> Build()
    {
        var rows = ImmutableArray.CreateBuilder<LowMemoryRow>();

        void V(uint address, string name, string notes = "", string family = "", string source = "",
               string enable = "", string ack = "", string handler = "", string provenance = "") =>
            rows.Add(new LowMemoryRow(address, name, true, notes, family, source, enable, ack, handler, provenance));

        void S(uint address, string name, string notes = "", string family = "", string source = "",
               string enable = "", string ack = "", string handler = "", string provenance = "") =>
            rows.Add(new LowMemoryRow(address, name, false, notes, family, source, enable, ack, handler, provenance));

        const string Group0 = "group-0 frame (14 bytes: status word, instruction word, SR, PC); rte";
        const string Group1 = "group-1/2 frame (8 bytes: SR, PC); rte";
        const string CpuException = "src/TheST.Machine/Cpu/M68000.Exception.cs; 68000 vector table";

        // ---- the 68000 exception vectors ($000–$3FF) -----------------------------------------
        V(0x000, "initial SSP", "68000 reset stack pointer", "68000", "RESET pin", "none (loaded at reset)", "none", "loaded by the CPU at reset", "68000 reset vector");
        V(0x004, "initial PC", "68000 reset program counter", "68000", "RESET pin", "none (loaded at reset)", "none", "loaded by the CPU at reset", "68000 reset vector");
        V(0x008, "bus error vector", "vector 2", "68000", "bus error (BERR)", "none", "none (the faulting access is aborted)", Group0, CpuException);
        V(0x00C, "address error vector", "vector 3", "68000", "address error (odd word/long access or address outside the space)", "none", "none (the faulting access is aborted)", Group0, CpuException);
        V(0x010, "illegal instruction vector", "vector 4", "68000", "illegal opcode (and the absent MOVE from USP forms)", "none", "none", Group1, CpuException);
        V(0x014, "divide by zero vector", "vector 5", "68000", "DIVU/DIVS divide by zero or overflow", "none", "none", Group1, CpuException);
        V(0x018, "CHK vector", "vector 6", "68000", "CHK/CHK2 range violation", "none", "none", Group1, CpuException);
        V(0x01C, "TRAPV vector", "vector 7", "68000", "TRAPV with V set", "none", "none", Group1, CpuException);
        V(0x020, "privilege violation vector", "vector 8", "68000", "supervisor opcode in user mode", "none", "none", Group1, CpuException);
        V(0x024, "trace vector", "vector 9", "68000", "T1 trace after each instruction", "SR trace bit", "cleared by the handler", Group1, CpuException);
        V(0x028, "line A emulator vector", "vector 10", "68000", "opcode $Axxx (line A trap)", "none", "none", Group1, CpuException);
        V(0x02C, "line F emulator vector", "vector 11", "68000", "opcode $Fxxx (line F trap)", "none", "none", Group1, CpuException);
        V(0x060, "spurious interrupt vector", "vector 24", "68000", "MFP stale acknowledge: an IACK with nothing selected times out to BERR and the CPU takes the spurious vector", "none", "none (no source to acknowledge)", "group-0-like entry; rte", "SystemControlUnit.cs; TimersAndEvents.cs TryVector; design/timers-and-events.md section 5");
        V(0x064, "autovector level 1", "vector 25; external EINT1 is not wired on the 1040STE", "68000", "external level 1 (unconnected)", "CPU IPL mask in SR", "autovector acknowledge (no IACK cycle)", Group1, "SystemControlUnit.Combiner.cs ResolveLevel");
        V(0x068, "autovector level 2", "vector 26; the SCU's HINT: horizontal compare latch (HBL)", "SCU", "GLUE/SCU horizontal compare (HINT, level 2)", "CPU IPL mask in SR (level 2)", "autovector acknowledge; the SCU clears HBL at the next line", Group1, "SystemControlUnit.Combiner.cs ResolveLevel; SystemControlUnit.Raster.cs HBL");
        V(0x06C, "autovector level 3", "vector 27; external EINT3 is not wired on the 1040STE", "68000", "external level 3 (unconnected)", "CPU IPL mask in SR", "autovector acknowledge", Group1, "SystemControlUnit.Combiner.cs ResolveLevel");
        V(0x070, "VBL interrupt vector", "vector 28; GLUE/SCU vertical blank [175]", "SCU", "GLUE/SCU vertical blank (VINTB, level 4)", "CPU IPL mask in SR (level 4); not maskable in the MFP", "autovector acknowledge (no IACK); TOS's VBL handler walks the _vblqueue", "rte; TOS's VBL handler calls each non-null _vblqueue slot in supervisor mode (bios/vectors.S:436-447) and returns rte", "SystemControlUnit.Combiner.cs ResolveLevel; design/beam-raster.md; bios/vectors.S; bios/bios.c vbl_list");
        V(0x074, "autovector level 5", "vector 29; external EINT5 is not wired on the 1040STE", "68000", "external level 5 (unconnected)", "CPU IPL mask in SR", "autovector acknowledge", Group1, "SystemControlUnit.Combiner.cs ResolveLevel");
        V(0x078, "autovector level 6", "vector 30; not the MFP path — the MFP answers its own vector byte from VR through the IACK cycle", "68000", "external level 6 (unconnected)", "CPU IPL mask in SR", "autovector acknowledge", Group1, "SystemControlUnit.Combiner.cs ResolveLevel; design/timers-and-events.md section 5");
        V(0x07C, "autovector level 7 (NMI)", "vector 31; external EINT7 is not wired on the 1040STE", "68000", "external level 7 / NMI (unconnected)", "none (level 7 is edge-triggered on the 68000)", "autovector acknowledge", Group1, "SystemControlUnit.Combiner.cs ResolveLevel");

        for (int trap = 0; trap < 16; trap++)
        {
            string use = trap switch
            {
                1 => "GEMDOS (trap #1)",
                2 => "GEM/AES/VDI (trap #2)",
                13 => "BIOS (trap #13)",
                14 => "XBIOS (trap #14)",
                _ => "free for the program"
            };
            V((uint)(0x080 + (trap * 4)), $"TRAP #{trap} vector", $"68000 TRAP instruction; {use}", "68000", $"TRAP #{trap} instruction", "none", "none (the trap is synchronous)", Group1, "68000 exception vector; TOS uses it per the TrapTable families");
        }

        // ---- the MFP 68901 interrupt vectors (default VR base $40: vector 64+n at $100+4n) ----
        // design/timers-and-events.md section 4 (source table) and section 5 (vector path); EmuTOS
        // mfp_init (bios/mfp.c) writes VR = $48 (base $40, software EOI) and mfpint() writes
        // vector at (0x40+num)*4.
        void Mfp(int source)
        {
            MfpSourceRow? mfp = HardwareRegisters.MfpSource(source);
            if (mfp is null)
            {
                return;
            }

            uint address = HardwareRegisters.VectorSlot(source);
            string registerBit = mfp.Register + " bit " + (source >= 8 ? source - 8 : source);
            string enable = mfp.Enable + " (write 1 to both: pending AND IER AND IMR is the candidate set)";
            string ack = "IACK cycle passes (VR & 0xF0) + " + source + " and clears pending; " + (source >= 8 ? "ISRA" : "ISRB") +
                         " bit " + (source >= 8 ? source - 8 : source) + " write 0 acknowledges in software EOI mode (VR bit 3 = 1)";
            string priority = "priority: highest source number with no source >= it in service (source " + source + "); the MFP IRQ line is level 6";
            V(address, "MFP source " + source + " " + mfp.Name + " vector",
                $"vector {mfp.Vector}; source {source} ({registerBit}); {priority}",
                "MFP", mfp.Line + " — " + mfp.Producer, enable, ack, Group1,
                "design/timers-and-events.md sections 4-5; src/TheST.Machine/Chips/TimersAndEvents.cs Selected/TryVector; bios/mfp.c mfp_init/mfpint");
        }

        for (int source = 0; source < 16; source++)
        {
            Mfp(source);
        }

        // ---- the TOS low-memory sysvars ($400–$5FF), names as the EmuTOS symbols spell them ---
        S(0x400, "_etv_timer", "GEM event timer vector", "TOS sysvar", "timer", "none", "none", "called from the GEM DOS/AES event loop", "tosvars.ld; include/tosvars.h");
        S(0x404, "_etv_critic", "GEM critical error handler", "TOS sysvar", "GEMDOS critical error", "none", "none", "called with the error code; returns a decision", "tosvars.ld; aes/");
        S(0x408, "_etv_term", "GEM program termination vector", "TOS sysvar", "Pterm/Pterm0", "none", "none", "called at process termination", "tosvars.ld; bdos/proc.c");
        S(0x40C, "_etv_xtra", "GEM extra vector", "TOS sysvar", "GEM", "none", "none", "", "tosvars.ld");
        S(0x420, "_memvalid", "memory controller valid flag", "TOS sysvar", "", "", "", "", "tosvars.ld; include/tosvars.h");
        S(0x420, "memvalid", "memory controller valid flag (alias)", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x424, "memctrl", "memory controller configuration", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x426, "resvalid", "reset vector valid flag", "TOS sysvar", "warm reset", "", "", "", "tosvars.ld");
        S(0x42A, "resvector", "reset vector", "TOS sysvar", "warm reset", "", "", "", "tosvars.ld");
        S(0x42E, "_phystop", "top of physical memory", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x432, "_membot", "bottom of TPA", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x436, "_memtop", "top of TPA", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x43A, "_memval2", "memory valid flag 2", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x43E, "_flock", "floppy lock", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x440, "_seekrate", "floppy seek rate", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x442, "_timer_ms", "system timer calibration", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x444, "_fverify", "floppy verify flag", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x446, "_bootdev", "boot device", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x448, "_palmode", "PAL/NTSC mode", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x44A, "_defshiftmod", "default shift mode", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x44C, "_sshiftmod", "current shift mode", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x44E, "_v_bas_ad", "screen base address", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x452, "_vblsem", "VBL semaphore: if > 0 the VBL routine walks the queue; TOS's VBL handler bumps it around the queue", "TOS sysvar", "VBL handler", "", "", "", "tosvars.ld; bios/vectors.S:334-338,484-489");
        S(0x454, "_nvbls", "number of VBL queue slots: 8 at boot (ARRAY_SIZE(vbl_list))", "TOS sysvar", "VBL handler", "", "", "the VBL interrupt handler walks _nvbls slots", "tosvars.ld; bios/bios.c:365 vbl_list[8]; bios/vectors.S:440; include/tosvars.h nvbls");
        S(0x456, "_vblqueue", "pointer to the VBL queue: a long pointer to an array of _nvbls handler addresses (8 slots in vbl_list); each non-null slot is jsr'd every VBL in supervisor mode from the VBL interrupt handler", "TOS sysvar", "VBL interrupt (level 4)", "", "", "slots run from TOS's VBL handler in supervisor mode; null = empty slot; handler ends rte", "tosvars.ld; include/tosvars.h vblqueue; bios/bios.c:205,365; bios/vectors.S:436-447");
        S(0x45A, "_colorptr", "colour palette pointer", "TOS sysvar", "", "", "", "", "tosvars.ld");
        S(0x45E, "_screenpt", "screen pointer", "TOS sysvar", "", "", "", "", "tosvars.ld");

        return rows.ToImmutable();
    }
}
