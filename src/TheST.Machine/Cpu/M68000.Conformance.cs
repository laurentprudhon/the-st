// ============================================================================================
// M68000.Conformance.cs — the T1 seam: one packed-decimal cell, no bus cycle, no timeline (#72)
//
// flamewing's verifier table (`tests/680x0/CONFORMANCE.md` §2) is the only expectation in this tree
// that was captured from silicon for the 68000: 525 312 cases of `ABCD` / `SBCD` / `NBCD`, each with
// its own five flags. Grading the core against it is 525 312 **cells**, not 525 312 instructions —
// the instruction around the cell (its script, its reads, its clocks) is the corpus's, and running
// the scheduler 525 312 more times would grade the engine rather than the arithmetic.
//
// So this file is a seam and says so. It does not re-implement anything: each method sets the two
// flag inputs the table indexes on, calls the die's own cell exactly as the scripts call it
// (`M68000.Scripts.cs`, `rbrb1` / `asbb5` / `nbcr1` — `Alu(row, Two, …, finish: true)`, which is
// the clear-only-Z flag write the dump's `arx` marks), and answers the result with the flags the
// status word holds afterwards. Nothing else about the part changes; no chip runs it except
// `tools/validation-harness/CheckConformance.cs`, through `InternalsVisibleTo` — the three entries are
// `internal` on purpose, so ADR 0015 §1's **public** surface stays the manual's programmer's model and
// `cpu-surface`'s freeze does not read a test seam as a register (`M68000.Arbitration.cs`'s edge
// primitives are the precedent).
//
// Read this file with §2 in hand: the table's index formulas are its input order, and the two
// self-checks there (`ABCD $09+$01` → `$10`/`$00`, `SBCD $00−$01` → `$99`/`$19`) are what prove a
// reader has the byte order right before it trusts 525 312 rows of silence.
// ============================================================================================
namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    /// <summary>
    /// "adds two packed BCD bytes plus X, producing BCD" (§5.2).
    /// `ABCD Dy,Dx` as the table holds it: `destination + source + X`, adjusted, flags clear-only-Z.
    /// </summary>
    /// <param name="destination">The destination byte — the table's `dst`, MAME's `m_dbin`.</param>
    /// <param name="source">The source byte — the table's `src`, MAME's `m_alub`.</param>
    /// <param name="extend">The incoming X, the carry in.</param>
    /// <param name="zero">The incoming Z: the cell can only clear it, never set it.</param>
    /// <returns>The result byte, and the five flags in the table's own order (`X<<4 | N<<3 | Z<<2 | V<<1 | C`).</returns>
    internal (byte Result, byte Flags) AbcdCell(byte destination, byte source, bool extend, bool zero)
        => BcdCell(AluRow.R3, destination, source, extend, zero);

    /// <summary>
    /// "subtracts a packed BCD byte plus X" (§5.2).
    /// `SBCD Dy,Dx` as the table holds it: `destination − source − X`, adjusted, flags clear-only-Z.
    /// </summary>
    /// <param name="destination">The destination byte — the table's `dst`.</param>
    /// <param name="source">The source byte — the table's `src`.</param>
    /// <param name="extend">The incoming X, the borrow in.</param>
    /// <param name="zero">The incoming Z: clear-only.</param>
    internal (byte Result, byte Flags) SbcdCell(byte destination, byte source, bool extend, bool zero)
        => BcdCell(AluRow.R9, destination, source, extend, zero);

    /// <summary>
    /// "negates a packed BCD byte: 0 − operand − X" (§5.2).
    /// `NBCD Dx` as the table holds it: `0 − operand − X` — the subtract cell with a zero destination,
    /// which is the form the register script calls (`nbcr1`: `alu_sbcd8(m_da[ry], 0x0000)`).
    /// </summary>
    /// <param name="operand">The operand byte — the table's `dst`.</param>
    /// <param name="extend">The incoming X, the borrow in.</param>
    /// <param name="zero">The incoming Z: clear-only.</param>
    internal (byte Result, byte Flags) NbcdCell(byte operand, bool extend, bool zero)
        => BcdCell(AluRow.R9, destination: 0, source: operand, extend, zero);

    /// <summary>
    /// "Multi-precision rule: ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is non-zero" (§5.2).
    /// The one cell, called the way the scripts call it. <paramref name="row"/> is `R3`'s `abcd` or `R9`'s `sbcd`.
    /// </summary>
    (byte Result, byte Flags) BcdCell(AluRow row, byte destination, byte source, bool extend, bool zero)
    {
        // the two inputs the table indexes on, and the only status bits the operation may read
        _sr = (ushort)((extend ? FlagX : 0) | (zero ? FlagZ : 0));

        // i=.b — the nanocode's width field, as `rbrb1`/`asbb5`/`nbcr1` set it
        _aluWidth = 0;

        // rbrb1 / asbb5 / nbcr1 — the cell's operation, then its mask with Z clear-only (`finish`)
        Alu(row, AluColumn.Two, source, destination, finish: true);

        return ((byte)_aluo, (byte)(_sr & 0x1F));
    }
}
