using System.Collections.Immutable;

namespace TheST.Emulator.Analysis.Annotations;

/// <summary>One hardware register family row: an address range, its name, width and provenance note.</summary>
public sealed record HardwareRegisterRow(uint Start, uint End, string Name, int WidthBits, string Notes);

/// <summary>The ST/STE hardware register vocabulary: pure data and lookup, no logic.</summary>
public static class HardwareRegisters
{
    // ST hardware lives in the 24-bit $FFxxxx space; the 68000 encodes $FFFF8800 as 00FF8800.
    static uint Canon(uint address) => address & 0x00FF_FFFF;

    public static readonly ImmutableArray<HardwareRegisterRow> Rows = Build();

    public static HardwareRegisterRow? Find(uint address)
    {
        uint canonical = Canon(address);
        foreach (HardwareRegisterRow row in Rows)
        {
            if (canonical >= row.Start && canonical <= row.End)
            {
                return row;
            }
        }

        return null;
    }

    static ImmutableArray<HardwareRegisterRow> Build() =>
    [
        // Video shifter's base and mode registers [175]
        new(0xFF8201, 0xFF8201, "Video base address high", 8, "shifter [175]"),
        new(0xFF8203, 0xFF8203, "Video base address mid", 8, "shifter [175]"),
        new(0xFF8205, 0xFF8205, "Video base address low", 8, "shifter [175]"),
        new(0xFF820A, 0xFF820A, "Video sync mode", 8, "shifter [175]"),
        new(0xFF820F, 0xFF820F, "Video line width", 8, "STE shifter [175]"),
        new(0xFF8240, 0xFF825E, "Palette registers (16 words)", 16, "shifter palette [175]"),
        new(0xFF8260, 0xFF827F, "STE palette shadow registers", 16, "STE shifter"),

        // PSG YM2149 [175]
        new(0xFF8800, 0xFF8800, "PSG register select", 8, "YM2149 [175]"),
        new(0xFF8802, 0xFF8802, "PSG data", 8, "YM2149 [175]"),

        // MFD / DMA controller: disk data, control/status, address registers [149]
        new(0xFF8604, 0xFF8605, "MFD/DMA data", 16, "DMA [149]"),
        new(0xFF8606, 0xFF8607, "MFD/DMA control/status", 16, "DMA [149]"),
        new(0xFF8609, 0xFF8609, "MFD/DMA address high", 8, "DMA [149]"),
        new(0xFF860B, 0xFF860B, "MFD/DMA address mid", 8, "DMA [149]"),
        new(0xFF860D, 0xFF860D, "MFD/DMA address low", 8, "DMA [149]"),

        // MFP 68901 registers
        new(0xFFFA00, 0xFFFA3F, "MFP 68901 registers", 8, "MFP [175]"),

        // IKBD ACIA and MIDI ACIA
        new(0xFFFC00, 0xFFFC00, "IKBD ACIA control/status", 8, "ACIA [175]"),
        new(0xFFFC02, 0xFFFC02, "IKBD ACIA data", 8, "ACIA [175]"),
        new(0xFFFC04, 0xFFFC04, "MIDI ACIA data", 8, "ACIA [175]"),

        // STE DMA sound and microwire block
        new(0xFF8900, 0xFF899F, "STE DMA sound / microwire", 8, "STE DMA [149]")
    ];
}
