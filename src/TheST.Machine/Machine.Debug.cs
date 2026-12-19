namespace TheST.Machine;

/// <summary>
/// The machine's debugger-only reads (design/analysis-toolchain.md §4.1): bytes and words through
/// the System Control Unit's logical memory map — RAM or ROM, no device register and no side effect.
/// </summary>
public sealed partial class Machine
{
    byte MachineView.ReadByte(uint address)
    {
        ushort word = SystemControlUnit.ReadSystemWord(address & ~1u);
        return (byte)((address & 1) == 0 ? word >> 8 : word & 0xFF);
    }

    ushort MachineView.ReadWord(uint address) => SystemControlUnit.ReadSystemWord(address);
}
