namespace TheST.Machine.Cpu;

/// <summary>
/// The internal clock — ADR 0009 §3's residue, measured rather than assumed.
///
/// <para>
/// A 68000 instruction costs its bus cycles (4 clocks each) <b>plus</b> the clocks it spends on no
/// bus: the effective address's own work, and the family's own execution. Those clocks are what a
/// bus-cycle-only core leaves out, and they are visible to software in exactly one way — <i>when the
/// next bus cycle starts</i>. So they are charged to the CPU's own clock here, which is choice 3 of
/// <c>tests/680x0/LENGTH.md</c> §7 (the residue on the bus timeline), not a counter.
/// </para>
///
/// <para>
/// The numbers are measured from the corpus's own cycle lists (<c>tests/680x0/LENGTH.md</c> and
/// <c>tests/680x0/PLACEMENT.md</c>): the residue <c>length − 4 × bus</c> per instruction shape, split
/// into the part the effective address owns and the part the family owns. Two independent T3 models
/// (CLK and MAME's microcoded core) agree on where inside the instruction each run of clocks sits —
/// 375 of 423 shapes — so the <i>placement</i> is not a guess either:
/// </para>
///
/// <list type="bullet">
/// <item><b>the effective address</b> charges 2 clocks, once per instruction, before the access it
/// serves, when the mode is <c>-(An)</c> or indexed (the decrement, the index arithmetic);</item>
/// <item><b>the family's own work</b> trails — charged before the instruction's closing fetch
/// (the shifts' <c>2 + 2 × count</c>, a divide's 76–150, <c>CHK</c>'s 6, the long ALU's 2/4);</item>
/// <item><b>a control transfer's</b> clocks lead — charged before its refill fetches (a branch's 4
/// not taken and 2 taken, <c>JMP</c>/<c>JSR</c>'s 2 or 4, <c>Bcc</c>/<c>DBcc</c>);</item>
/// <item><b>an exception entry</b> charges 4 before the frame's writes and 2 between the handler's
/// two fetches (the <c>n 4 … n 2</c> every entry's trace shows).</item>
/// </list>
///
/// <para>
/// What is <b>not</b> here: the exception entry's own bus cycles (the frame, the vector) — those are
/// cycles the core already performs — and the <c>MOVE</c> into an odd <c>(xxx).l</c> destination, whose
/// placements is <c>#74</c>'s and unchanged. **Where CLK and MAME disagree, MAME wins** (the owner's
/// ruling of 2026-11-19): its microcoded core is the source of truth for an instruction's clocks, so
/// <c>MUL</c>/<c>MULS</c> charge what MAME charges per source EA, <c>DIV</c>/<c>DIVS</c> its longer path,
/// and <c>MOVEM</c> its per-register count — <c>PLACEMENT.md</c> keeps CLK's numbers beside them so the
/// disagreement stays visible. CLK remains the oracle for an instruction's final state.
/// </para>
/// </summary>
public sealed partial class M68000
{
    /// <summary>
    /// The clocks an instruction spends off the bus, from its own encoding — the family's share with
    /// the effective address's 2 clocks excluded (the EA charges its own, once, in
    /// <see cref="EaAddressAsync"/>). Data-dependent families (<c>MUL</c>, <c>DIV</c>) fill the value
    /// in when they have read their operand.
    /// </summary>
    int InstructionOwnClocks(ushort op)
    {
        int line = op >> 12;
        int size = (op >> 6) & 0x3;
        int mode = (op >> 3) & 0x7;
        int reg = op & 0x7;

        switch (line)
        {
            case 0x0:
                // the long immediates are scripts (M68000.Scripts.cs): o#l1/o#w1 and the family's tail
                if (Decode.IsScriptedImmediateLong(op))
                {
                    return 0;
                }

                // …and so are the word forms: o#w1 and the word tails are their clocks
                if (Decode.IsScriptedImmediateWord(op))
                {
                    return 0;
                }

                // ORI/ANDI/EORI to SR: the status register write is its own work
                if ((op & 0xFF00) is 0x0000 or 0x0200 or 0x0A00 && (op & 0x00FF) == 0x7C)
                {
                    return 8;
                }

                // to *CCR* is 12 clocks, and uniformly so (7 500 records: every one of the three files
                // sat at exactly −12 when the charge was 0): MAME's `andi_imm8_ccr` fetches the
                // immediate word with a bus state of its own (`o#w1`, 4), rolls the counter back
                // (`stiw1`, 2) and then runs the two status states (`stiw2`, `stiw3`, 2 each) before
                // its closing prefetch — where this core pops both words out of the queue
                if ((op & 0xFF00) is 0x0000 or 0x0200 or 0x0A00 && (op & 0x00FF) == 0x3C)
                {
                    return 12;
                }

                // BTST/BCHG/BCLR/BSET are scripts (M68000.Scripts.cs) and charge their own clocks:
                // the 6-or-8 split LENGTH.md §6 could not settle from the records is the read state's
                // branch on the bit number's bit 4 — `bcsr4`'s one idle against `bcsr3`+`bcsr5`'s two,
                // `BCLR`'s `bclr4`+`bcsr4` against `bclr3`+`bclr5`+`bcsr5` — and the memory form
                // spends its own trailing fetch (`mmrw3`, `bcsm1`, `bclm2`). Checked against every
                // record of the three files before the port: 410/410 BCHG, 413/413 BCLR, 389/389
                // BSET.
                if (Decode.IsScriptedBitOperation(op))
                {
                    return 0;
                }

                // MOVEP is a script too (M68000.Scripts.cs): `mpiw1`…`mpol3` are its four byte
                // accesses, and the family has no residue at all (5 000 records exact before the port)
                if (Decode.IsScriptedMovep(op))
                {
                    return 0;
                }

                // the encodings no script claims: their bus cycles are the whole instruction
                return 0;

            case 0x4:
                // JMP and JSR are scripted (M68000.Scripts.cs): their own clocks lead inside the script,
                // because a transfer never runs the closing fetch that spends `_own`
                if (Decode.IsScriptedJump(op) || Decode.IsScriptedJsr(op))
                {
                    return 0;
                }

                // MOVEM's store forms are scripts: the walk is one bus cycle a register and the ROM's
                // footers read "0 idle states", so the family has no residue at all — its 2 clocks
                // on the indexed class are `stmx2`'s own state, charged where the state is
                if (Decode.IsScriptedMovem(op))
                {
                    return 0;
                }

                // NOT/CLR/NEG/NEGX/TST .l are scripted (M68000.Scripts.cs): their RMW block's states are
                // their clocks, and the row below never charged the memory shapes any
                if (Decode.IsScriptedSingleOperandLong(op))
                {
                    return 0;
                }

                // …and so are the .w forms: the word block (adrw1/adrw2 … nnmw1 + morw2) is its clocks
                if (Decode.IsScriptedSingleOperandWord(op))
                {
                    return 0;
                }

                // …and the .b forms, over the same block (this row never charged a byte anything —
                // the byte clock column was the scripts' all along; the CLR read was the one gap)
                if (Decode.IsScriptedSingleOperandByte(op))
                {
                    return 0;
                }

                // the three status moves are scripts: their idle states and the queue's refill after
                // the status write are theirs (the rows below carried the Dn form's 2 only)
                if (Decode.IsScriptedMoveToStatus(op))
                {
                    return 0;
                }

                // LEA and PEA are scripts (M68000.Scripts.cs): the two pure-address families, whose
                // only clocks are the EA block's own — `leax0`/`peax0`'s 2 before the index word and
                // `leax4`/`peax4`'s 2 after the address is built — so neither charges an `_own`
                if (Decode.IsScriptedLea(op) || Decode.IsScriptedPea(op))
                {
                    return 0;
                }

                // SWAP and EXT.L are scripts (M68000.Scripts.cs): `swap1`/`swap2` and `extr1`/`extr2`
                // have no idle state between them, so their clocks are their reads. EXT.W is the word
                // block's `nnrw1`/`roaw2` — already a script — and the row has to stand for all three
                // in any case, because the single-operand row below reads EXT.L's size field as a long
                // operation and would charge it 2
                if ((op & 0xFFF8) == 0x4840 || (op & 0xFFF8) == 0x4880 || (op & 0xFFF8) == 0x48C0)
                {
                    return 0;                                       // SWAP, EXT.W, EXT.L
                }

                // TAS is a script (M68000.Scripts.cs): `tasr1`/`tasr2` are the register form's one
                // read, and `tasm1` is the memory form's 2 between the read and the store, so the
                // family keeps nothing here. This row has to stand **before** the single-operand one
                // below, whose `0x4A00` claims TAS by accident (its size field is 3, so that row
                // answered 0) — and the row that was meant to carry the 2 tested
                // `(op & 0xFF00) == 0x4AC0`, which masks off the byte it tests for and fired on
                // nothing (FINDINGS row 81, the second of its kind).
                if (Decode.IsScriptedTas(op))
                {
                    return 0;
                }

                // NBCD is a script too (M68000.Scripts.cs): `nbcr1`/`nbcr2`/`nbcr3` in a register and
                // `nbcm1`/`asbb6`/`morw2` in memory are its clocks. The single-operand row below claims
                // `0x4800` by its opmode and has always answered 0 for NBCD — the register form's 2
                // lived in the handler's `_own`, charged after the store rather than at `nbcr3`
                if (Decode.IsScriptedBcdNegate(op))
                {
                    return 0;
                }

                if ((op & 0xFFF8) == 0x4180 || (op & 0xFFF8) == 0x4100)
                {
                    // CHK is scripted (M68000.Scripts.cs): chkm1/chkr1, chkr2 and chkr3 are its own
                    // six clocks — the row below was the measured shape, and it charged the trap path
                    // its success path's state
                    return Decode.IsScriptedChk(op) ? 0 : 6;
                }

                if (op == 0x4E70)
                {
                    // RESET is scripted (MiscAsync, M68000.Instructions.cs): rset1/rset2's four clocks and
                    // rset3/rset4's countdown are the script's own, so nothing is charged here — the
                    // pin's hold is a loop on the adder in the microcode, not a table constant
                    return 0;
                }

                if ((op & 0xFFC0) == 0x4E40)
                {
                    // TRAP: the entry charges its own 4 — and `STOP`'s `0x4E72` lands on this mask
                    // too. `STOP` is a script now (`stop1`/`aaa01`, 2 + 2 and no bus cycle); it
                    // answered 0 here before the port as well, so no record moved on this row
                    return 0;
                }

                if ((op & 0xFFC0) == 0x4000)
                {
                    return size == 2 && mode == 0 ? 2 : 0;           // MOVE from SR, long to a register
                }

                // CLR/NEG/NEGX/NOT/TST and the single-operand family: a long operation's own 2
                if ((op & 0xFF00) is 0x4200 or 0x4400 or 0x4600 or 0x4000 or 0x4800 or 0x4A00)
                {
                    return size == 2 && mode == 0 ? 2 : 0;
                }

                // MOVEM, LINK, UNLK, RTS, RTR, RTE, STOP and the two USP moves: every one of them is
                // a script (M68000.Scripts.cs) and carries its own states, so nothing is charged here
                return 0;

            case 0x5:
                // the long quicks are scripts (M68000.Scripts.cs): raql1 and the family's tail
                if (Decode.IsScriptedQuickLong(op))
                {
                    return 0;
                }

                // …and the word quicks: raqw1/maqw1 and roaw2/morw2 are theirs
                if (Decode.IsScriptedQuickWord(op))
                {
                    return 0;
                }

                if ((op & 0x00C0) != 0x00C0)
                {
                    // ADDQ/SUBQ: an address register is 4 clocks; long to memory 2, long to a register 4
                    return mode == 1 ? 4 : size == 2 ? (mode == 0 ? 4 : 2) : 0;
                }

                // Scc is a script (M68000.Scripts.cs): `sccr1`…`nbcr3` in a register, where the 2 the
                // condition's true answer costs is `nbcr3`'s own state charge, and `sccb1`…`morw2` in
                // memory — so the table keeps nothing for either form. DBcc is a script too, and its
                // clocks lead: `dbcc1`'s 2 before any read, then the shape's own states — 10 clocks on
                // a branch, 12 on a true condition, and 14 when the counter expires (`dbcc5`'s useless
                // read, which no corpus record carries and the boot's `dbra` exits do)
                return 0;

            case 0x6:
                // both families of the line are scripts (M68000.Scripts.cs) and their clocks lead
                // inside the script: `bbci1`/`bbcw1` charge 2 before anything moves, `bbci2`/`bbcw3`
                // add 2 when the branch falls through (one 4-clock run here), and `bsrw1`/`bsri1` are
                // `BSR`'s own 2 — so the table keeps nothing for the line
                return 0;

            case 0x7:
                // MOVEQ is a script now (`MoveQuickAsync`): `rlql1` and the one closing read, no idle
                // at all (2 500 records). The line
                // falls through to AluOwnClocks otherwise, where the plain two-operand long row
                // claims it by accident — its "size" field is the MOVEQ value's top two bits and its
                // "mode" field is part of the value, so 1 081 records read 2 clocks long and 123 4
                return 0;

            case 0x1:
                // MOVE.b is the one MOVE size the port left on the table's side (IsScriptedMove is
                // lines 2 and 3), and the table never measured it: its "size" field is 3 (MOVE's
                // byte code), so the CMPA/ADDA row's `(op & 0x00C0) == 0x00C0` claims every one and
                // charges 2 (1 259 records) — and 4 where the *source* field reads as mode ≤ 1 (124).
                // MAME's move_bw blocks charge nothing of their own: the record's internal clocks are
                // the EA's 2 and nothing else (`--clocks`: L − 4 × bus is 0 or the EA's 2 on all
                // 2 500 records), so the byte form adds nothing here
                return 0;

            case 0xE when Decode.IsScriptedShift(op):
                // the shifts and rotates are scripts (M68000.Scripts.cs): `srrw3`/`srrl3` repeat once
                // per turn, so the run's own states are the instruction's clocks and the table charges
                // nothing — either count home, all three sizes, and the memory forms (`stmw2`'s read).
                // The predicate is the ledger's row for the family, and it is the whole line: no shift
                // or rotate shape is measured by shape any more
                return 0;

            case 0xC when Decode.IsScriptedMovem(op):
                // the load forms are scripts too, and this row has to come **before** the ALU's: a
                // MOVEM load's opcode field reads as the two-operand long's opmode 6 (0x4C90's bits
                // 11-9 are 110), so `IsScriptedAluLong` claimed the family by accident — both
                // answered 0, which is why nothing ever looked wrong
                return 0;

            default:
                return AluOwnClocks(op, line, size, mode);
        }
    }

    /// <summary>
    /// The two-operand ALU families: the long operations pay 2, a register/immediate source 2 more.
    /// </summary>
    int AluOwnClocks(ushort op, int line, int size, int mode)
    {
        // MOVE/MOVEA in size 1 and 2 are scripts (M68000.Scripts.cs): the source block and the
        // destination class's tail are their clocks, and the shape rows below never charged the
        // `(An)+` destinations correctly (they read size 3 off the opcode and answered 4)
        if (Decode.IsScriptedMove(op))
        {
            return 0;
        }

        // CMPM is a script of its own (M68000.Scripts.cs): its four states carry no idle clock at
        // all (the listing's footer: 6 accesses, 0 idle states), and its long form's opmode is the one
        // the two-operand long's row below reads — 82 records of CMP.l were charge 4 by it
        if (Decode.IsScriptedCmpm(op))
        {
            return 0;
        }

        // MULU/MULS/DIVU/DIVS are scripts (M68000.Scripts.cs): their loops carry both the value and its
        // clocks, so the table must not charge them at all — 2 x 16 rotates plus one add per Booth digit
        // or set bit is the multiply, one subtract per quotient bit plus a restore is the divide, and no
        // shape can state either. The test has to come *first*, because two masked rows below claim these
        // families by accident: `(op & 0xF130) == 0x8100` is meant for ADDX/SUBX and matches
        // `DIVS Dn,<any>` (0x81C5, 0x87C5 …), and `(op & 0x00C0) == 0x00C0` is meant for ADDA/SUBA/CMPA
        // and matches the word forms of the whole ALU block. Charged through them, every register form
        // came out 2 clocks long. A masked row is a claim on a *neighbour* until the port proves
        // otherwise, so a scripted family's own-clocks test belongs above all of them.
        if (Decode.IsScriptedMultiply(op) || Decode.IsScriptedDivide(op))
        {
            return 0;
        }

        // ADDX.l/SUBX.l are their own block (`asxl`/`rorl`), not the ALU tails — and they are the
        // reason the row below needed a predicate of its own: their size field at 2 lands them on the
        // ALU opmodes 2 and 6, so IsScriptedAluLong answered 0 for them by accident, and their clock
        // column was the scripts' while no script existed (the memory forms were 2 short, the
        // register forms 4)
        if (Decode.IsScriptedExchangeLong(op))
        {
            return 0;
        }

        // the ported long families are scripted (M68000.Scripts.cs): the script's own states are
        // their clocks, so the measure-by-shape table must not charge them at all
        if (Decode.IsScriptedAluLong(op))
        {
            return 0;
        }

        // …and so are their word forms, including ADDA.w/SUBA.w/CMPA.w — the rows below charge them 4
        // and 2, which is the register form's number and not the shape's
        if (Decode.IsScriptedAluWord(op))
        {
            return 0;
        }

        // EXG is a script now (M68000.Scripts.cs): `exge2` is the read and `rcal3` the 2 clocks after
        // it, where this row charged an `_own` that the closing steps spent — `prefetch: true` issues
        // its read before its charge, so the two instants are the same and the boot did not move
        if (Decode.IsScriptedExchange(op))
        {
            return 0;
        }

        // ABCD/SBCD are scripts (M68000.Scripts.cs): the memory form's 2 are `asbb1`'s — the source's
        // decrement, the first state of the shape — and the register form has none of its own (its 6
        // are `rbrb2`'s read and `rbrb3`'s idle). This row charged both `_own` 2, which the closing
        // steps then spent after the store; the test has to stand above the ADDX row below, whose
        // `(op & 0xF130) == 0x8100` claims `SBCD Dn,Dn` by accident and answered its 2
        if (Decode.IsScriptedBcdArithmetic(op))
        {
            return 0;
        }

        // ADDX/SUBX: 2 on a data register (4 when long), nothing on memory
        if ((op & 0xF130) == 0x0100 || (op & 0xF130) == 0x8100)
        {
            return mode == 0 ? (size == 2 ? 4 : 2) : 0;
        }

        // ADDA/SUBA/CMPA: the word forms pay 4, the long ones 2 for memory and 4 for a register
        if ((op & 0x00C0) == 0x00C0)
        {
            int opmode = (op >> 6) & 0x7;
            if (opmode == 3 || opmode == 7)
            {
                return 2;                                       // CMPA.w/l
            }

            return size == 2 ? (mode <= 1 ? 4 : 2) : 4;          // ADDA/SUBA: 4 on .w, 2/4 on .l
        }

        // the plain two-operand families: 0 for .b/.w, 2 for a long memory source and 4 for a long
        // register or immediate one
        if (size != 2)
        {
            return 0;
        }

        return mode <= 1 ? 4 : 2;
    }

    /// <summary>
    /// True for the families whose clocks <b>lead</b>: a branch, a jump and a status-register branch
    /// charge before their refill fetches, because that is where both corpora's traces put them.
    /// </summary>
    static bool LeadsOwnClocks(ushort op)
    {
        int line = op >> 12;
        if (line == 0x6)
        {
            return true;                                        // Bcc, BSR — scripted, so `_own` is 0
        }

        if (line == 0x5)
        {
            return (op & 0x00C0) == 0x00C0 && (op & 0xFF00) == 0x5000;   // DBcc only, not Scc
        }

        if (line == 0x4)
        {
            // JMP/JSR are scripted: their leading run is the script's own (and `_own` is 0), so this
            // answers true only to keep the meaning of the predicate — a transfer's clocks lead
            return Decode.IsScriptedJsr(op) || Decode.IsScriptedJump(op);
        }

        return false;
    }
}
