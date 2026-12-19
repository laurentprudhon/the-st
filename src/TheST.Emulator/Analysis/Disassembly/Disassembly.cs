using System.Collections.Immutable;
using TheST.Emulator.Analysis.Annotations;

namespace TheST.Emulator.Analysis.Disassembly;

/// <summary>
/// The annotated disassembly entry point: <see cref="List"/> builds the recursive traversal from
/// the entry (and any seeds) and returns the listing rows in address order, annotated and concrete.
/// </summary>
public static class Disassembly
{
    /// <summary>List the reachable code of <paramref name="image"/> from its entry point.</summary>
    public static Listing List(byte[] image, uint baseAddress, uint entryAddress,
                               SymbolTable? symbols = null, IEnumerable<uint>? seeds = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        Cfg cfg = ControlFlow.Build(image, baseAddress, entryAddress, symbols, seeds);
        return FromInstructions(cfg.Instructions);
    }

    /// <summary>Wrap an already decoded and annotated instruction list into a listing.</summary>
    public static Listing FromInstructions(IEnumerable<Instruction> instructions)
    {
        ImmutableArray<Instruction> rows = instructions
            .OrderBy(instruction => instruction.Address)
            .ToImmutableArray();
        return new Listing(rows);
    }
}
