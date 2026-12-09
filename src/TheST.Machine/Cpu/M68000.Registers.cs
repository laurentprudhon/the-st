// ============================================================================================
// M68000.Registers.cs — the storage, and nothing else (ADR 0015 §4, §5.1; tickets #85, #86).
//
// This file is the die's register file and the latches beside it, one declaration per latch, each
// carrying the name the patents give it (`research/68000-silicon/nomenclature.md` §3's "recommended"
// column) and the sheet it appears on. Nothing here computes: a method in this file would be a state
// transition, and a state transition belongs to `NanoStore` (the atoms) or to a script.
//
// Three rules, and they are what makes this file checkable:
//
//   · **A register is 32 bits.** The High/Low/Data split the die draws is a *layout* fact with no
//     behavioural consequence here (ADR 0015 §3), so it is expressed as the two section accessors
//     `Set16H`/`Set16L` over one 32-bit cell — the manual's own rule, that a word write leaves the
//     high half standing and a byte write the rest of the low half (tutorial §1.1).
//   · **`AU` is the program counter.** The hardware has one address adder register and it *is* `PC`;
//     `PC` is the manual's view of it, not a second field (ADR 0015 §2). Same for `A7`: `USP`/`SSP`
//     are the storage and `A7` is whichever is live.
//   · **No time here.** A duration is not storage: its name carries its unit and it may live only in
//     `M68000.Emulator.cs` (ADR 0015 §5.1). A script's charge is a local in the script's frame.
//
// What is deliberately *not* here: the prefetch queue's bookkeeping (`_streamStart`, `_opcodeAddress`,
// `_trailingFetched`, `_queueShort`, `_freePop` — the pipeline's position itself is derived, `FetchPosition`),
// which is the queue's software bookkeeping, not latches the patents name. `_own` and `_eaCharged` — a
// duration and a "has happened" bit — are gone with `M68000.Timing.cs` (#90): a charge is a local in
// the script's frame, and the address machinery's one idle is the position of the blocks that spend it.
// `PC` *is* here: it is one of the register file's own cells
// (§5.2), and the queue's positions are expressions over it, not counters beside it.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    // ---- the register file: D0–D7, A0–A6, USP/SSP -----------------------------------------
    // §5.2 of the die reading: one 32-bit cell a register, drawn across the HIGH, LOW and DATA
    // sections. A7 is not an entry: it is whichever stack pointer the status word selects.
    //
    // Which section holds which half is a layout fact (ADR 0015 §3), and it is these cells' addresses
    // on the die — named here once, because every transfer in `NanoStore` rides the lane this says:
    //   D0–D7   upper word in HIGH, lower word in DATA
    //   A0–A6   upper word in HIGH, lower word in LOW
    //   USP/SSP in LOW (the stack pointers are addresses), AU's halves in HIGH/LOW, AT in LOW
    //   AOB in HIGH/LOW (the pads'), DBIN/DOB/ALUO/ALUB/ALUE in DATA

    /// <summary>`D0–D7` — eight 32-bit data registers (tutorial §1.1).</summary>
    readonly uint[] _d = new uint[8];

    /// <summary>`A0–A6` — seven address registers; `A7` is <see cref="_ssp"/> or <see cref="_usp"/>.</summary>
    readonly uint[] _a = new uint[8];

    /// <summary>`USP` — the user stack pointer, hidden while the part is in supervisor state (§1.3).</summary>
    uint _usp;

    /// <summary>`SSP` — the supervisor stack pointer, the one a reset loads (§1.3, §11).</summary>
    uint _ssp;

    /// <summary>
    /// `AU` — the address adder's register, and **the hardware's program counter**: the address of the
    /// next word to be fetched at a boundary (tutorial §1.4). `PC` is this cell's public view.
    /// </summary>
    uint _au;

    /// <summary>
    /// `PC` — the program counter register, one cell of the register file (§5.2 lists it among the
    /// twenty-one 32-bit registers; `AU` is the adder beside it). It is **`AU`'s registered copy**:
    /// the die writes it at the states that name `m_pc = m_au` — a fetch state, a jump's refill — and the
    /// decode pins it in between, so its value is where the instruction stream has been fetched up to,
    /// which is what a group-0 frame saves (§9). It is *not* the boundary view: at a boundary the two
    /// cells differ by the pipeline's depth, which is why `PC` reads `_au` and the frames read this.
    /// </summary>
    uint _pc;

    /// <summary>`PSW` — the status word (tutorial §1.2). `SR` and `CCR` are views over it.</summary>
    ushort _sr;

    // ---- the instruction pipeline: IRC → IR → IRD -----------------------------------------
    // Three cells, two strobes (`load IR`, `load IRD`), the shape §5.3 describes: the word fetched,
    // the word decoded, the word executed. An extension word comes out of `IR`, which is why the
    // queue runs a word ahead of the decoder.

    /// <summary>`IRD` — the word being executed (the decode PLAs' own input).</summary>
    ushort _ird;

    /// <summary>`IR` — the queue's head: the next word the decoder will see.</summary>
    ushort _ir;

    /// <summary>`IRC` — the word behind `IR`, i.e. what the last fetch brought in.</summary>
    ushort _irc;

    /// <summary>Whether `IRC` holds a real word (the pipeline is three deep only after a fetch).</summary>
    bool _ircValid;

    /// <summary>
    /// `AT` — the address temporary: the address of the word in `IR` (what a group-0/2 frame saves) and,
    /// at a jump, the target the stream is abandoning itself for.
    /// </summary>
    uint _at;

    // ---- the ALU's registers and latches ---------------------------------------------------
    // m_aluo / m_alub / m_alue / m_isr and the nanocode's `i=` width field. They are chip state and
    // survive across microstates, which is why they are fields and not locals: `morl2` reads what
    // `morl1` left.

    /// <summary>`ALUO` — the ALU's output latch; `sr_nzvc` reads its flags.</summary>
    uint _aluo;

    /// <summary>`ALUB` — the ALU's second-operand buffer (the long read's high half, the divisor).</summary>
    uint _alub;

    /// <summary>`ALUE` — the shift pair's other half (`ALUO:ALUE`), sixteen bits of semantics.</summary>
    uint _alue;

    /// <summary>`ISR` — the ALU's flag latch: a *stage* of `PSW`, not the status word itself.</summary>
    ushort _isr;

    /// <summary>The nanocode's `i=` width field, held across microstates (0 byte, 1 word, 2 long).</summary>
    int _aluWidth;

    /// <summary>`DBIN` — the word the last read put on the internal data bus (`m_dbin`).</summary>
    ushort _dbin;

    // ---- the two pad buffers (sheet 00: `ADDRESS BUFFERS`, `DATA BUFFER`) -------------------
    // The pads do not read the core: they read these two, and the bus cycle is the only writer. AOB
    // holds what is on A1–A23 between cycles and DOB what the part drives on D0–D15 during a write;
    // DT is the last operand the part actually transferred, read or written.

    /// <summary>`AOB` — the address output buffer: the level on `A1–A23`, and a fault's address.</summary>
    uint _aob;

    /// <summary>`DOB` — the data output buffer: the word the part drives on `D0–D15` for a write.</summary>
    ushort _dob;

    /// <summary>`DT` — the data temporary: the last operand transferred, in either direction.</summary>
    ushort _dt;

    // ---- the exception logic's two latches, and the status word the frame saves -------------
    // §5.3: the status word is not one register — its pending level and its trace bit are latched
    // beside it, and SSW is a word of its own.

    /// <summary>
    /// `INL` — the pending interrupt level (3 bits), latched by the boundary's sample of `IPL0–IPL2`
    /// (`SampleIpl`): the level the pads carried at the sampling instant. The part holds the pads
    /// continuously; this latch is what every consumer here reads, and the STOP wait's sample is the
    /// same one (§7). Level 7's transition into the level is latched beside it (`_iplEdge`).
    /// </summary>
    int _inl;

    /// <summary>
    /// `TPEND` — trace pending: `T` was set when an instruction completed, so an exception is owed at the
    /// boundary (§5.3, §7). Written where the boundary reads `T`, cleared when the entry takes the trace
    /// (#93); the trace bit itself is the handler's to clear.
    /// </summary>
    bool _tpend;

    /// <summary>
    /// `SSW` — the microinstruction's bus-status word, saved into a group-0 frame so a faulting
    /// instruction can be resumed or diagnosed (§5.3, §9). The die latches it per microinstruction; here
    /// the frame is what writes it (`ComposeSsw`) and what reads it (`BusStatusWord`), and the type is
    /// `Ssw` — the word plus the five class bits named after the patent (#93).
    /// </summary>
    Ssw _ssw;

    // ---- the special units of the DATA section (§5.2, §6.2) --------------------------------
    // The Data section holds the ALU proper and, beside it, the two units that *encode* rather than
    // compute: the bit-number decoder — a PLA over four bits with the number latched in `_dcr`, its
    // one-hot line produced by `Decoder4To16` — and the priority encoder PREN, which is one of the ten
    // 16-bit registers.

    /// <summary>
    /// `FTU` — the field translation unit (§5.2, §6.2, "register F"): the register a field goes through
    /// when it is *translated* rather than computed — the instruction's own size, mode and register, an
    /// exception's vector, and the constants ROM's value for a loop's trip count (the `const_to_ftu`
    /// nanocode field, which is why a `MUL`'s counter is "loaded from the FTU" and not written as 15).
    /// The owner's ruling names the **narrow** FTU: these four fields, sixteen bits, no translation
    /// logic of its own (`C2`).
    /// <para>One word, so the layout is stated once: bits 15–14 size, 13–11 mode, 10–8 register, 7–0
    /// vector.</para>
    /// </summary>
    ushort _ftu;

    /// <summary>
    /// `PREN` — the priority encoder that walks `MOVEM`'s register list (`List` / `next bit in list`
    /// on Gigasoft's sheet, §5.2, §6.2). It holds **the list itself** — the 16-bit mask — and the
    /// nanocode's `reset pren` reads its lowest set line and clears that line, so the walk needs no
    /// counter: the mask emptying *is* the loop's exit (`PrenEmpty`).
    /// </summary>
    ushort _pren;

    /// <summary>
    /// `DCR` — the bit-number latch, the input side of the 4→16 decoder (§5.2, §6.2). The bit-op head
    /// states write it from the register or the extension word (`m_dcr = m_da[rx]` in `btsr1`,
    /// `bcsr1`, `bclr1`, `btsi1`, and in the address states' read), and two things read it: the
    /// decoder (`Decoder4To16`) makes the one-hot line a state masks the operand with, and the branch
    /// unit's `d4` — its bit 4 — picks which word of a data register's long operand is touched.
    /// Sixteen bits because MAME's latch is a word; only bits 4–0 are ever asked for.
    /// </summary>
    ushort _dcr;

    // ---- the section accessors (ADR 0015 §3, tutorial §1.1) --------------------------------
    // A word write to a 32-bit register changes the low half and leaves the rest; the High section's
    // accessor is the same rule from the other end. These are the *only* legal way to write half of a
    // cell, so the rule is one place instead of a mask repeated at every call site.

    /// <summary>Write a word into a 32-bit cell's low half, leaving the high half standing (§1.1).</summary>
    static uint Set16L(uint cell, ushort value) => (cell & 0xFFFF0000u) | value;

    /// <summary>Write a word into a 32-bit cell's high half, leaving the low half standing (§1.1).</summary>
    static uint Set16H(uint cell, ushort value) => (cell & 0x0000FFFFu) | ((uint)value << 16);
}
