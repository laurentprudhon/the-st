namespace TheST.Machine.Cpu;

/// <summary>
/// **Empty, and about to go** (#201). This was the instruction set: one <c>switch</c> per opcode line,
/// the effective-address machine underneath it, and a bus cycle at every access. The map's own table
/// (`design/cpu-silicon.md` §1, *occupied, then empty*) said `#89` dissolved the file into `Decode`
/// (the terms) and `Scripts` (the bodies) and it did not; #201 is the dissolution:
///
/// <list type="bullet">
/// <item>the entry and the dispatch are `M68000.cs`'s, over `Decode.EntryOf`'s answer;</item>
/// <item>the nine per-line bodies and the line entries are `M68000.Scripts.cs`'s, with their states;</item>
/// <item>the address machine is `M68000.Scripts.cs`'s too, and the four arms that were already
/// scripted in another method are gone rather than moved.</item>
/// </list>
///
/// The next commit deletes this file: it has no member left.
/// </summary>
public sealed partial class M68000
{
}
