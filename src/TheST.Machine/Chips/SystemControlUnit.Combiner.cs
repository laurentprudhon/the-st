// ============================================================================================
// SystemControlUnit.Combiner.cs — the chip's faces to the interrupt lines: nine named inputs and
// the blitter's, the levels the manual prints, and one resolved three-lane request (#135, block 1).
//
// **The part.** The ST carried a 74LS148 on its board to turn its interrupt sources into
// `IPL0–IPL2`; this chip has the encoder on die (`study §3.7` `documented`, `§5.6` "that is the
// 74LS148 the ST needed on the board"), and sheet 28 lists its inputs: `EINT3`, `EINT5`, `EINT7`,
// `MFPINT`, `FDINT`, `DISKINT`, `HDINT`, `VINTB`, `HINT` (plus `EXTS`).
//
// **The levels are the manual's, and there are three that own a lane on this board.** A 74LS148
// cannot emit two codes, so "resolve" is not `max` over a table a model reads: it is the encoder's
// own order, highest input first. What this machine's manual prints (`design/board-inventory.md`
// §4.3, corrected 2026-11-05 from the 68901 pin table):
//
//   6  `MFPINT`  the MFP's single `IRQ` (`U203.32`) — all sixteen of its sources, one line
//   4  `VINTB`   the vertical compare's latch (autovector `$70`)
//   2  `HINT`    the horizontal compare's latch (autovector `$68`)
//
// and two more whose *name is the level*, because that is what the signal is called on the board's
// symbol (`§3.3`, pins 30/31/32): `EINT3`, `EINT5`, `EINT7` — an external source raising 3, 5 or 7.
// The convention is the chip family's, not a guess: the vendored oracle routes the SCC's interrupt
// into `COMBEL EINT5` on the Falcon for exactly that reason (`hatari/src/scc.c:2277`). Level 7 is
// `NMI` on a 68000 and is edge-triggered by the core; nothing on a 1040STE drives these three pins
// (`design/virtual-chips.md`'s out-of-scope list), so their branches are named and unreached.
//
// **The four that own no lane.** `FDINT` and `HDINT` are inputs to this chip's combiner
// (`design/board-inventory.md` §3.1's correction of 2026-11-21) but they leave it as one NOR,
// `DINT` = `*DISKINT`, into the MFP's `I05` (`GPIP` bit 5, source 7) — so their level is 6, i.e.
// the MFP's, and they must not raise a lane of their own: the machine would then take an interrupt
// the MFP never acknowledged. `DISKINT` is the output side of that same NOR under the sheet's other
// name (the pin table calls pin 17 `DINT`), and `BINT` is a pass-through of the Blitter's `INT` to
// `GPIP3` (`research/blitter-implementation.md` §4.5), which software polls: two independent
// readings failed to give it any other role (study §7 q10, §9). None of the four has a driver on
// this machine, and each pad answers `false` with its reason (`SystemControlUnit.Surface.cs`).
//
// So the encoder is six inputs deep here — the three lanes plus the three external levels — and the
// sheet's other three nets, with `BINT` beside them, are named, sampled, and silent. That is the
// honest shape of the evidence, and `check-ipl` asserts one row per input of it.
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    /// <summary>
    /// The encoder, sheet 28's own order: the asserted input with the highest level is the level the
    /// three lanes carry. A `74LS148` here on die — eight inputs, one three-bit code — so the
    /// branches are exclusive by the part's nature and the order below is the priority, not a
    /// tie-break this model chose.
    /// <para>
    /// The arguments are the six nets that own a lane, in the encoder's order. The three that enter
    /// the package and leave it as another chip's line (`FDINT`, `HDINT`, `DISKINT` → the MFP's
    /// `I05`; `BINT` → `GPIP3`) are deliberately absent: a lane for them would be an interrupt the
    /// MFP never acknowledged.
    /// </para>
    /// </summary>
    public static int ResolveLevel(bool eInt7, bool mfpInt, bool eInt5, bool vInt, bool eInt3, bool hInt)
    {
        if (eInt7)
        {
            return 7;   // EINT7 — external level 7 (NMI's level; no driver on this board)
        }

        if (mfpInt)
        {
            return 6;   // MFPINT — the MFP's `IRQ`, all sixteen sources (U203.32, manual §4.3)
        }

        if (eInt5)
        {
            return 5;   // EINT5 — external level 5 (no driver on this board)
        }

        if (vInt)
        {
            return 4;   // VINTB — the vertical compare's latch (autovector $70)
        }

        if (eInt3)
        {
            return 3;   // EINT3 — external level 3 (no driver on this board)
        }

        if (hInt)
        {
            return 2;   // HINT — the horizontal compare's latch (autovector $68)
        }

        return 0;       // no request: IPL0–IPL2 all high, which a 68000 reads as level 0
    }

    /// <summary>
    /// The live path: the six nets as this chip holds them. Three are its own latches (the MFP's
    /// level it was told, the two sync-block latches its counters set) and three are pins sampled
    /// at its clock — never a private field, so a reader of the combiner reads the same records the
    /// machine's other chips do.
    /// </summary>
    int ResolvedLevel() => ResolveLevel(
        Pads.EINT7,
        _mfpLevel != 0,
        Pads.EINT5,
        _vbl,
        Pads.EINT3,
        _hbl);

    /// <summary>
    /// One three-lane record per change (`crossings.md` §4): `IPL0–IPL2` as one resolved value, the
    /// way §8 lists the crossing. The value is the encoder's answer and nothing else — the model
    /// has no `max(6, 4, 2)` left to fall out of step with the branches above.
    /// </summary>
    void RecomputeIpl(long instant)
    {
        int level = ResolvedLevel();
        if (level == _resolvedLevel)
        {
            return;
        }

        _resolvedLevel = level;
        Write(instant, Wires.Ipl, 0x0007, (ushort)(level & 0x7));
    }
}
