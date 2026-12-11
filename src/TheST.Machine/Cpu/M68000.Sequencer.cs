// ============================================================================================
// M68000.Sequencer.cs — the microcode address selector, the branch unit and the two word formats
// (ADR 0015 §4, §5, §10; `design/cpu-silicon.md` §1's top band; #90).
//
// The die's sequencing store is 544 words × 17 bits, and a word is one of two shapes
// (`research/m68000-silicon-implementation.md` §8):
//
//   · **Format I** (bit 1 = 0) — a direct transition: `FC` (bits 16–15, the function code the bus
//     asserts), `NMA` (14–5, the next micro-ROM address), `C`/`I` (bits 4 and 0, what the
//     instruction-register pipeline does), `TY` (3–2, which source of the address selector the next
//     address comes from: `db` = NMA itself, or `a1`/`a2`/`a3`).
//   · **Format II** (bit 1 = 1) — a conditional transition: `NMBA` (14–7, the row's base address)
//     and `CBC` (6–2, which condition to test). Bits 7:6 of the target are not NMBA's: they are the
//     **branch unit's** `C1`/`C0`, so one conditional word selects one of four words of its row.
//
// The selector has six inputs, not four (§6.1, §7): `NMA`/`A1`/`A2`/`A3` are the field's four, and
// two exception addresses override them — **`A0`** replaces `A1` at an instruction boundary when an
// exception is pending, and **`A0S`** overrides the next address immediately for reset, bus error
// and address error. `A1`/`A2`/`A3` are the decoder's three PLAs (`M68000.Decode.cs`); this file
// names the selection among them and the branch, never the PLAs' contents.
//
// Two of the six have a constructor here (`NextByA1`, `NextByA0`) because a boundary is the one
// instant this core chooses between two sources, and the choice is read. The other four are named
// and not constructed, and each is named because a constructor with no consumer would be an alias
// (ADR 0015 §2): **`NMA`** is the next C# statement (below); **`A2`** and **`A3`** are asked where
// their answers are consumed (`Decode.A2`/`Decode.A3`, the immediate's feed and the effective
// address's use); and **`A0S`** is not a value but a *when* — `ResetSequenceAsync` and
// `TakeFaultAsync` are its two sites, and what differs between them is the continuation (no frame,
// a group-0 frame), not anything a field could hold. Those continuations are #93's block
// (`M68000.Exception.cs`: the frame orders, `SSW`, `INL`/`TPEND`); the selector's choice of them is
// this file's.
//
// **What this tree keeps of it.** ADR 0015 §10 makes the ROM's content the code, so the address
// register (a 10-bit latch on the die) has nothing to point at here: a script's next word *is* the
// next C# statement, and the address the listing prints beside each state (`// mulm4 (0e0)`) stays
// in the comment. What therefore exists, and is used:
//
//   · the **transition** — which source chose the next state, constructed by the code that chooses
//     it (§8's two formats, as values the choosing site states and the dispatcher reads);
//   · the **branch unit** — 19 of Galibert's 32 codes, over 14 of his 15 variables, the two bits `C1`/`C0`
//     that replace a conditional word's 7:6, asked by the loops the die counts in microcode
//     (`MUL`/`DIV`, `MOVEM`'s walk, `CHK`, `TRAPV`, the branches' `cc`);
//   · and the **charge**, which is a local in the script's frame (§5) — see `M68000.cs`'s
//     `ClocksAsync`, where the microcycle's two clocks become a wait, and `Cycle`'s answer wait,
//     where a wait state stretches the current microword instead of costing a counter of its own.
//
// Nothing here is storage: no field, no table, no address. A transition is a value computed where
// the choice is made (ADR 0015 §4's derive rule), and the branch unit is a switch on the latches
// the condition reads.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    // ============================================================================================
    // Format I — the direct transition
    // ============================================================================================

    /// <summary>
    /// The microcode address selector's inputs (§6.1, §7): the field's four (`TY`, bits 3–2 — `Nma`
    /// is the word's own next address, `A1`/`A2`/`A3` the decoder's three PLAs) and the two
    /// exception overrides, which no field names because they *replace* the field's answer.
    /// <para>
    /// `A0` overrides at a boundary only — an exception pending in the exception logic when the
    /// instruction ends — and `A0S` overrides immediately, which is why reset, bus error and
    /// address error take effect in the middle of a sequence.
    /// </para>
    /// </summary>
    internal enum AddressSource
    {
        Nma,
        A1,
        A2,
        A3,
        A0,
        A0S
    }

    /// <summary>
    /// A **Format I** microword's transition — `TY`, the field that says which input of the selector
    /// named the next state. Constructed by the code that chooses the transition, never parsed out of a
    /// word: there is no word here (ADR 0015 §10).
    /// <para>
    /// The format's other three fields are facts this tree states where they belong, and naming them
    /// twice would be an alias (ADR 0015 §2):
    /// </para>
    /// <list type="bullet">
    /// <item><b>`FC`</b> (the function code the next access asserts) is the bus cycle's own
    /// declaration — <c>AccessClass</c> and its <c>FunctionCode</c> (`M68000.Bus.cs`), read by
    /// every access; a state that declares none is an idle one and issues no cycle.</item>
    /// <item><b>`NMA`</b> (the next micro-ROM address) is the next C# statement: the ROM's words
    /// *are* the code (§10), so the address has nothing to point at and the state's own address
    /// stays in its comment (`// morw1 (0da)`).</item>
    /// <item><b>`C`/`I`</b> (what the pipeline does as the next state begins) is the queue's own
    /// shifts — `FetchAsync`, `TrailingFetchAsync`, `RefillAsync`, `JumpWordAsync` (M68000.cs),
    /// which are the states that move `IRC → IR`.</item>
    /// </list>
    /// </summary>
    internal readonly record struct FormatI(AddressSource Ty);

    // The boundary's own transition — `A1`'s default input against `A0`'s override — is the decode's
    // answer now (`Decode.EntryOf`, M68000.Decode.cs) and not a code word this tree builds; the two
    // `NextByA1`/`NextByA0` constructors the dispatcher used to read went with the chain (#201).

    // ============================================================================================
    // Format II — the conditional transition, and the branch unit that supplies its two bits
    // ============================================================================================

    /// <summary>
    /// The branch unit's condition select — the microcode word's 5-bit `CBC` field, as the die uses
    /// it: **21 codes over 16 variables**. Galibert's decoder lists 32; the die selects 21 of them,
    /// and two of those are the bit decoder's own line — `d4`/`d4'`, the DCR latch's bit 4 that picks
    /// which word of a data register's long operand a bit operation touches (`m_t = m_dcr & 0x10` in
    /// `btsr2`/`bcsr2`/`bclr2`, and row 80's extra idle).
    /// <para>
    /// Six of the codes are their variable's inverse (`auz'`, `c'`, `n'`, `cc'`, `enl'`, `d4'`). The
    /// generator's `=t` text for an inverse code is **identical** to its base's — the inversion lives
    /// in which word of the row each arm lands in, not in the level — so this enum's inverse members
    /// share their base's arm and the unrolled code expresses the inversion by the order of its
    /// `if`s. That is the whole of the arrangement: the ROM maps a level onto a slot, and the C# maps
    /// a level onto a statement.
    /// </para>
    /// <para>
    /// Each member is named after the variable the hardware tests, never numbered: a reader holding
    /// `microcode-walk.py`'s output must find `auz` here as `Auz`.
    /// </para>
    /// </summary>
    internal enum BranchCondition
    {
        /// <summary>
        /// `i11` — the extension word's long-index bit (`m_irc &amp; 0x0800`). The die's `m_irc` is the
        /// word at the head of the prefetch queue — this core's `_ir` — and the test is made *before*
        /// the word is consumed (`aixw1`, then `aixw2` reads it into `m_irc`). Asked by twelve states:
        /// `aixw1`/`aixl1`, `rmxw1`/`mmxw1`/`rmxl1`/`mmxl1`, `stmx3`, `ldmx2`, `leax1`, `peax1`,
        /// `jmpx1`, `jsrx1`.
        /// <para>
        /// This core's indexed classes read the same bit off the word already in hand
        /// (`IndexValue`, where it is the `extension` parameter) rather than off the queue — the same
        /// value at the same instant, and the arm below is that state's own test.
        /// </para>
        /// </summary>
        I11,

        /// <summary>`auz` — the address adder's six low bits are zero: the loop counter the die loads from the field register (§6.2). `RESET`'s countdown and the divide's last-bit exit.</summary>
        Auz,

        /// <summary>`auz'` — the same level; the ROM places its arms the other way round.</summary>
        AuzNot,

        /// <summary>`c` — the carry latch (`ISR`'s C), the borrow a division's comparison left.</summary>
        C,

        /// <summary>`c'` — the same level, inverted arms (`dvum3`, `dvumc`, `dvumb`, `dvs08`, `dvs0d`).</summary>
        CNot,

        /// <summary>`z` — `ISR`'s Z: a divide-by-zero test and a quotient bit's test.</summary>
        Z,

        /// <summary>`n` — `ISR`'s N: the previous comparison's sign, which is a divide's per-bit decision.</summary>
        N,

        /// <summary>`n'` — the same level, inverted arms (`dvs1d`).</summary>
        NNot,

        /// <summary>`v` — `ISR`'s V: `TRAPV`'s test.</summary>
        V,

        /// <summary>`nz1` — three outcomes from two flags: Z, else N, else neither (`dvs03`).</summary>
        Nz1,

        /// <summary>`nz2` — either flag (`dvs20`, `dvs1b`).</summary>
        Nz2,

        /// <summary>`ms0` — the multiplier's low bit, the multiply's start (`mulm2`).</summary>
        Ms0,

        /// <summary>
        /// `m01` — the multiply's continuation: stop, add, subtract or next bit, from the adder's
        /// counter and the multiplier's low bits (`mulm4`). The one condition the die answers with
        /// both bits, i.e. the one true four-way branch in this core.
        /// </summary>
        M01,

        /// <summary>`cc` — the architectural condition code, 4 bits of the instruction (`Bcc`, `Scc`, `DBcc`).</summary>
        Cc,

        /// <summary>`cc'` — the same level, inverted arms (`bbcw1`, `sccr1`).</summary>
        CcNot,

        /// <summary>`ze` — the ALU's Z (`dbcc3` tests the counter it just wrote).</summary>
        Ze,

        /// <summary>`nv` — neither V nor N: `CHK`'s range test (`chkr2`).</summary>
        Nv,

        /// <summary>
        /// `d4` — bit 4 of the `DCR` latch (`m_dcr & 0x10`): which word of a data register's long
        /// operand a bit operation touches. The one branch variable whose source is a *decode*, not a
        /// flag: the register forms of `BTST`/`BCHG`/`BCLR`/`BSET` test it at their read state, and it
        /// is the whole of row 80 — the extra state (and so the extra two clocks) is spent when it is
        /// set.
        /// </summary>
        D4,

        /// <summary>`d4'` — the same level; the ROM places its arms the other way round.</summary>
        D4Not,

        /// <summary>`enl` — the `MOVEM` list is empty: `PREN`'s walk has taken its last line.</summary>
        Enl,

        /// <summary>`enl'` — the same level, inverted arms: the exception frame's push loop, which this core unrolls.</summary>
        EnlNot
    }

    /// <summary>
    /// The branch unit's answer — `m_t` in the die's own packing: **two bits**, `C1` and `C0`, which
    /// replace the target's bits 7 and 6 (§8). <see cref="Level"/> is the answer of every condition
    /// that has one (all but `nz1` and `m01`, whose two bits are both meaningful — read
    /// <see cref="Value"/> for those).
    /// </summary>
    internal readonly record struct BranchValue(int C1, int C0)
    {
        /// <summary>
        /// "a base address whose bits 7:6 are replaced by two condition bits" (§8).
        /// The condition's level — `C0`. For a one-bit condition `C1` is always 0.
        /// </summary>
        public bool Level => C0 != 0;

        /// <summary>
        /// "a base address whose bits 7:6 are replaced by two condition bits" (§8).
        /// The whole answer, as the four-way selector's index (0–3).
        /// </summary>
        public int Value => (C1 << 1) | C0;
    }

    /// <summary>
    /// A **Format II** microword's transition: a conditional word. <see cref="Nmba"/> is the row's
    /// base address — the four words the branch chooses between live at `Nmba | C1C0 &lt;&lt; 6` — and
    /// <see cref="Cbc"/> is which condition the unit tests.
    /// <para>
    /// `MUL`'s row is the one this core reads as an address: its four arms are laid out in the
    /// condition's own order, so `Target` below names the word each arm runs. Where the ROM's layout
    /// is not the condition's order (the divide's rows), the script reads `Value` and names the
    /// states in its own comments — the arrangement is the ROM's, not a rule to infer.
    /// </para>
    /// </summary>
    internal readonly record struct FormatII(int Nmba, BranchCondition Cbc)
    {
        /// <summary>
        /// "a conditional branch is a 4-way branch: a base address whose bits 7:6 are replaced by two condition bits selects one of four words" (§8).
        /// The word the branch reaches: NMBA's bits 7:6 replaced by the unit's `C1`/`C0` (§8) — the
        /// substitution that makes a conditional word select one of four, and nothing else.
        /// </summary>
        public int Target(BranchValue branch) => (Nmba & 0x33F) | (branch.C1 << 7) | (branch.C0 << 6);
    }

    /// <summary>
    /// "The 5-bit CBC selects which condition to test" (§8).
    /// The conditional transition: a row and the condition its word tests (§8's Format II). The row
    /// base is handed in from the listing (`// mulm4 (0e0)` is the row whose base is `0x020`) because
    /// on this tree the words are the code — see <see cref="FormatI"/>'s note on `NMA`.
    /// </summary>
    static FormatII NextByCondition(int nmba, BranchCondition cbc) => new(nmba, cbc);

    /// <summary>
    /// "Galibert's decoder lists 32 codes over 15 variables" (§8).
    /// **The branch unit** — the condition's answer, one switch arm per variable the die selects
    /// (the inverse codes share their base's arm; see <see cref="BranchCondition"/>). Every arm reads
    /// the latch the hardware reads: `ISR` for the ALU's flags, `PSW` for the architectural ones,
    /// `AU` for the counter, `ALUE` for the multiplier, `PREN` for the `MOVEM` list, `IRD` for the
    /// instruction's own bits.
    /// <para>
    /// Two of the arms are transcription-led and say so: `V` reads `PSW` where MAME's listing reads
    /// its `ISR` (this core keeps the machine's flags in one word — `TrapOnOverflowAsync`'s own
    /// note), and `I11` reads the queue's word (`IRC`) exactly as the listing does.
    /// </para>
    /// </summary>
    BranchValue Branch(BranchCondition cbc)
    {
        int value = cbc switch
        {
            // i11 — the extension word's long-index bit, read off the queue's head (the die's
            // `m_irc`) before the word is consumed
            BranchCondition.I11 => (_ir & 0x0800) != 0 ? 1 : 0,

            // auz / auz' — the adder's six low bits: the die's loop counter is an address (§6.2)
            BranchCondition.Auz or BranchCondition.AuzNot => (_au & 0x3F) == 0 ? 1 : 0,

            // c / c' and n / n' — the ALU's carry and sign latches
            BranchCondition.C or BranchCondition.CNot => (_isr & FlagC) != 0 ? 1 : 0,
            BranchCondition.N or BranchCondition.NNot => (_isr & FlagN) != 0 ? 1 : 0,

            // z / ze — the ALU's zero latch (`ze` is the same text in the generator: `m_isr` *is*
            // the ALU's flag latch, which is why "ALU = 0" and "Z set" are one arm. The die selects
            // no z')
            BranchCondition.Z or BranchCondition.Ze => (_isr & FlagZ) != 0 ? 1 : 0,

            // v — `TRAPV`'s test, off PSW (see the note above)
            BranchCondition.V => (_sr & FlagV) != 0 ? 1 : 0,

            // nz1 — Z, else N, else neither: a divide's sign-fixing prologue asks three outcomes
            BranchCondition.Nz1 =>
                (_isr & FlagZ) != 0 ? 2 : (_isr & FlagN) != 0 ? 1 : 0,

            // nz2 — either flag
            BranchCondition.Nz2 => (_isr & (FlagZ | FlagN)) != 0 ? 1 : 0,

            // ms0 — the multiplier's low bit: `m_alue & 1`
            BranchCondition.Ms0 => (_alue & 1) != 0 ? 1 : 0,

            // m01 — the multiply's continuation, and the one two-bit answer: the counter's zero test
            // first, then the multiplier's low two bits. MULU's row has three arms (no subtract):
            // 0 stop, 1 add, 2 and 3 both the next bit. MULS adds Booth's digit −1.
            BranchCondition.M01 => (_au & 0x3F) == 0
                ? 0
                : (_opcode & 0x0100) != 0
                    ? (_alue & 3) switch { 1 => 1, 2 => 2, _ => 3 }
                    : (_alue & 2) != 0 ? 1 : 2,

            // cc / cc' — the architectural condition code, its 4 bits in the instruction's 11–8
            BranchCondition.Cc or BranchCondition.CcNot => Condition((_opcode >> 8) & 0xF) ? 1 : 0,

            // nv — neither V nor N: CHK's "the value is in range"
            BranchCondition.Nv => (_isr & (FlagV | FlagN)) == 0 ? 1 : 0,

            // d4 / d4' — the bit number's bit 4, off the DCR latch: the register form's word selector
            BranchCondition.D4 or BranchCondition.D4Not => (_dcr & 0x10) != 0 ? 1 : 0,

            // enl / enl' — the MOVEM list's emptiness: `PREN` itself is the loop's state
            BranchCondition.Enl or BranchCondition.EnlNot => PrenEmpty ? 1 : 0,

            // every member is above; the arm exists because a switch expression must be total
            _ => 0
        };

        return new BranchValue((value >> 1) & 1, value & 1);
    }

    /// <summary>
    /// "where a branch is conditional, two of the ten bits come from the branch logic instead" (§7).
    /// The branch unit's answer to a conditional word (§8's Format II): the word names its base and
    /// its condition, and the unit's two bits choose which of the four words at that base runs.
    /// </summary>
    BranchValue Branch(FormatII word) => Branch(word.Cbc);

    /// <summary>
    /// "A condition only tests the five flags — no comparison happens in the branch itself" (§5.6).
    /// `cc` — the fourteen architectural conditions of `Bcc`/`Scc`/`DBcc`, from PSW's five flags and
    /// the instruction's condition field. The generator's `=t` text for code `c` is these fourteen
    /// expressions; the two the encoding adds are `T` (always) and `F` (never).
    /// </summary>
    bool Condition(int condition)
    {
        bool c = (_sr & FlagC) != 0;
        bool v = (_sr & FlagV) != 0;
        bool z = (_sr & FlagZ) != 0;
        bool n = (_sr & FlagN) != 0;

        return condition switch
        {
            0 => true,                 // T
            1 => false,                // F
            2 => !c && !z,             // HI
            3 => c || z,               // LS
            4 => !c,                   // CC
            5 => c,                    // CS
            6 => !z,                   // NE
            7 => z,                    // EQ
            8 => !v,                   // VC
            9 => v,                    // VS
            10 => !n,                  // PL
            11 => n,                   // MI
            12 => n == v,              // GE
            13 => n != v,              // LT
            14 => !z && (n == v),      // GT
            _ => z || (n != v),        // LE
        };
    }
}
