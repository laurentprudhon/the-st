using TheST.Stores;

namespace TheST.Machine.Chips;

/// <summary>
/// <see cref="IScuView"/>, <see cref="IMemoryView"/> and the debugger's side-effect-free memory
/// map (design/analysis-toolchain.md §3.2, §4.1): implemented over the live raster/latch fields
/// and its own RAM mapping — no copy, no sample struct (the owner's ruling 2026-12-19).
/// </summary>
public sealed partial class SystemControlUnit : IScuView, IMemoryView
{
    int IScuView.Line => _line;
    long IScuView.LineStart => _lineStart;
    int IScuView.Group => _groupIndex;
    bool IScuView.De => _de;
    bool IScuView.Blank => _blank;
    bool IScuView.Vbl => _vbl;
    bool IScuView.Hbl => _hbl;
    int IScuView.ResolvedLevel => _resolvedLevel;
    int IScuView.MemConfig => _memConfig;
    bool IScuView.RomAtZero => _romAtZero;

    // ---- IMemoryView: logical addresses through TranslateRam (the same mapping every RAM read uses) ----

    RamCell MemoryCell(uint address)
    {
        int physical = TranslateRam(address);
        if (physical < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(address), $"${address:X6} is not RAM — the RAM window is $000000–$3FFFFF");
        }

        return CellOf(physical);
    }

    static Lane LaneOf(uint address) => (address & 1) == 0 ? Lane.High : Lane.Low;

    byte IMemoryView.Byte(uint address)
    {
        RamCell cell = MemoryCell(address);
        return _ram.ReadByte(cell.Bank, cell.Row, cell.Column, LaneOf(address));
    }

    ushort IMemoryView.Word(uint address)
    {
        if ((address & 1) != 0)
        {
            throw new ArgumentException($"${address:X6} is odd — a 68000 word read needs an even address", nameof(address));
        }

        RamCell cell = MemoryCell(address);
        return _ram.Read(cell.Bank, cell.Row, cell.Column);
    }

    uint IMemoryView.Long(uint address)
    {
        if ((address & 1) != 0)
        {
            throw new ArgumentException($"${address:X6} is odd — a 68000 long read needs an even address", nameof(address));
        }

        IMemoryView self = this;
        return ((uint)self.Word(address) << 16) | self.Word(address + 2);
    }

    long IMemoryView.SetAt(uint address)
    {
        RamCell cell = MemoryCell(address);
        return _ram.SetAt(cell.Bank, cell.Row, cell.Column, LaneOf(address));
    }

    byte IMemoryView.Previous(uint address)
    {
        RamCell cell = MemoryCell(address);
        return _ram.Previous(cell.Bank, cell.Row, cell.Column, LaneOf(address));
    }

    long IMemoryView.PreviousSetAt(uint address)
    {
        RamCell cell = MemoryCell(address);
        return _ram.PreviousSetAt(cell.Bank, cell.Row, cell.Column, LaneOf(address));
    }

    /// <summary>
    /// The SCU's whole logical memory map without a bus cycle: RAM through <see cref="TranslateRam"/>,
    /// ROM at <c>$E00000</c>/<c>$FC0000</c>/the low vectors while the overlay is on, <c>$FFFF</c> where
    /// nothing drives the bus. No device register and no side effect.
    /// </summary>
    public ushort ReadSystemWord(uint address) => ReadMemory(address);
}

/// <summary>One physical byte's DRAM cell: bank, row, column.</summary>
internal readonly record struct RamCell(int Bank, int Row, int Column);
