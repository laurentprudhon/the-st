using System.Collections.Immutable;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One low-memory row: address, name and whether it is an exception vector or a TOS sysvar.</summary>
public sealed record LowMemoryRow(uint Address, string Name, bool IsVector, string Notes);

/// <summary>Exception vectors ($000–$3FF) and low-memory sysvars ($400–$5FF): pure data and lookup.</summary>
public static class LowMemoryMap
{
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

        void V(uint address, string name, string notes = "") =>
            rows.Add(new LowMemoryRow(address, name, true, notes));

        void S(uint address, string name, string notes = "") =>
            rows.Add(new LowMemoryRow(address, name, false, notes));

        // ---- the 68000 exception vectors ($000–$3FF) -----------------------------------------
        V(0x000, "initial SSP", "68000 reset stack pointer");
        V(0x004, "initial PC", "68000 reset program counter");
        V(0x008, "bus error vector", "vector 2");
        V(0x00C, "address error vector", "vector 3");
        V(0x010, "illegal instruction vector", "vector 4");
        V(0x014, "divide by zero vector", "vector 5");
        V(0x018, "CHK vector", "vector 6");
        V(0x01C, "TRAPV vector", "vector 7");
        V(0x020, "privilege violation vector", "vector 8");
        V(0x024, "trace vector", "vector 9");
        V(0x028, "line A emulator vector", "vector 10");
        V(0x02C, "line F emulator vector", "vector 11");
        V(0x060, "spurious interrupt vector", "vector 24");
        V(0x064, "autovector level 1", "vector 25");
        V(0x068, "autovector level 2", "vector 26");
        V(0x06C, "autovector level 3", "vector 27");
        V(0x070, "VBL interrupt vector", "vector 28; GLUE/SCU vertical blank [175]");
        V(0x074, "autovector level 5", "vector 29");
        V(0x078, "autovector level 6", "vector 30");
        V(0x07C, "autovector level 7 (NMI)", "vector 31");

        for (int trap = 0; trap < 16; trap++)
        {
            V((uint)(0x080 + (trap * 4)), $"TRAP #{trap} vector", "68000 TRAP instruction");
        }

        V(0x100, "MFP interrupt vectors", "vectors 64–79; MFP 68901 channels");
        V(0x118, "IKBD ACIA vector", "vector 70; MFP keyboard channel [175]");
        V(0x120, "Timers A–D vectors", "vectors 72–75; MFP timer channels");

        // ---- the TOS low-memory sysvars ($400–$5FF), names as the EmuTOS symbols spell them ---
        S(0x400, "_etv_timer", "GEM event timer vector");
        S(0x404, "_etv_critic", "GEM critical error handler");
        S(0x408, "_etv_term", "GEM program termination vector");
        S(0x40C, "_etv_xtra", "GEM extra vector");
        S(0x420, "_memvalid", "memory controller valid flag");
        S(0x420, "memvalid", "memory controller valid flag (alias)");
        S(0x424, "memctrl", "memory controller configuration");
        S(0x426, "resvalid", "reset vector valid flag");
        S(0x42A, "resvector", "reset vector");
        S(0x42E, "_phystop", "top of physical memory");
        S(0x432, "_membot", "bottom of TPA");
        S(0x436, "_memtop", "top of TPA");
        S(0x43A, "_memval2", "memory valid flag 2");
        S(0x43E, "_flock", "floppy lock");
        S(0x440, "_seekrate", "floppy seek rate");
        S(0x442, "_timer_ms", "system timer calibration");
        S(0x444, "_fverify", "floppy verify flag");
        S(0x446, "_bootdev", "boot device");
        S(0x448, "_palmode", "PAL/NTSC mode");
        S(0x44A, "_defshiftmod", "default shift mode");
        S(0x44C, "_sshiftmod", "current shift mode");
        S(0x44E, "_v_bas_ad", "screen base address");
        S(0x452, "_vblsem", "VBL semaphore");
        S(0x454, "_nvbls", "number of VBL queue slots");
        S(0x456, "_vblqueue", "VBL queue");
        S(0x45A, "_colorptr", "colour palette pointer");
        S(0x45E, "_screenpt", "screen pointer");

        return rows.ToImmutable();
    }
}
