// ============================================================================================
// M68000.Decode.cs — the decode: the A1 PLA's terms as named C# (ADR 0015 §1, §10; #85, #89).
//
// The die decodes an instruction word in three levels, and this file is the first of them:
//
//   · **A1** — the entry PLA on `IRD`: the term that claims the word, 149 of them in the dumped
//     table (129 keyed on opcode bits, 20 on the effective-address field alone), with inhibit lines
//     between terms. C# shape: `A1` is one `switch` on the line, each `case` an `Enter…` method
//     named for the term group it stands for (`EnterMove`, `EnterImmediateOrBit`,
//     `EnterSinglePurpose`, `EnterAluTwoOperand`, …), and the groups are written in the PLA's order
//     where the order decides (`0x4180` is CHK, not NEGX.l — the LEA/CHK terms inhibit the NEGX
//     case; FINDINGS row 71). The 20 EA-keyed terms are LEA's and PEA's, kept out of the line's
//     `case` because they key on the EA field, not on the line.
//   · **`Family`** — one of the manual's §5 instruction families. One predicate each, named with the
//     manual's own word, because a reader who assembles `ADDX` must find `Addx`. `FamilyOf` is the
//     aggregate, composed from those predicates and never a second table: `decode-golden` asserts it
//     agrees with `A1` on all 65 536 words.
//
// The predicates are transcribed from the conditions the *core* already executes (`M68000.Scripts.cs`,
// where the families' bodies live since `#201`), not from a reading of the manual: those conditions are 100 % green on both
// corpus columns, so a disagreement between this file and them is a bug in this file by construction.
//
//   · **A2 and A3** — the two further entries, off the one shared AND plane that also raises
//     `IOC` (invalid opcode) and `PRIV` (privileged) — all four keyed on `IRD`
//     (`m68000-silicon-implementation.md` §7). `A2` answers after an immediate operand is in the
//     buffer: which ALU operation it feeds and which register file it lands in. `A3` answers after
//     an effective address is computed: read, read-modify-write, write, stack walk or address.
//     `Ioc` is the word no term claims; `Priv` is the encoding that requires supervisor. All four
//     are `internal`: they are the die's names, not the manual's, and the surface is the manual's
//     (ADR 0015 §1) — the golden and the core reach them, a consumer of the part does not.
//
// The second level of the hardware, the PLA bank keyed on `IRD` (~130 of the ~200 control lines:
// which register file, which size, which vector, which exception), is `Decoded`'s fields plus the
// scripts' own `IsScripted*` ledger; #89 fills it term by term, `tests/680x0/decode-golden.txt` the
// Witness at every step. **Which vector** is named here (`ExceptionVector`, `Vector`): the sites that
// enter the part's exception code read it instead of a literal. **Which register file** is
// `RegisterFile`/`DestinationFile`, read at the eight ALU-destination tails, and **which size** is
// `OperandSize` — the fields whose encoding value is not the operand's (`MOVEM`'s bit 6, a shift's
// memory form) overridden once in `Make`.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    /// <summary>The manual's §5 instruction families — one member per `Decode` predicate.</summary>
    public enum Family
    {
        Move, Movea, Moveq, Movem, Movep, Lea, Pea, Exg, Swap, Link, Unlk,
        MoveFromSr, MoveToSr, MoveToCcr, MoveUsp,
        Andi, Ori, Eori, Add, Adda, Addi, Addq, Addx, Sub, Suba, Subi, Subq, Subx,
        Cmp, Cmpa, Cmpi, Cmpm, Neg, Negx, Clr, Ext, Mulu, Muls, Divu, Divs,
        Abcd, Sbcd, Nbcd, And, Or, Eor, Not, Tst, Tas,
        Asl, Asr, Lsl, Lsr, Rol, Ror, Roxl, Roxr,
        Btst, Bchg, Bclr, Bset,
        Bcc, Bra, Bsr, Dbcc, Scc, Jmp, Jsr, Rts, Rtr, Rte,
        Trap, Trapv, Chk, Nop, Stop, Reset, Illegal,
    }

    /// <summary>
    /// What the decode knows about one instruction: its family, its line, the size (the core's own code —
    /// 0 byte, 1 word, 2 long), the destination's mode and register, the source's, and a branch's
    /// condition. A field a family does not use is 0, which is what the encoding itself says.
    /// </summary>
    public readonly record struct Decoded(Family Family, int Line, int Size, int Mode, int Register,
                                          int SourceMode, int SourceRegister, int Condition);

    /// <summary>
    /// The decode, as the hardware's levels: `A1` (the entry, one `Enter…` per term group) and the
    /// family predicates the aggregate is composed from.
    /// </summary>
    public static class Decode
    {
        /// <summary>
        /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
        /// The A1 PLA's coarsest term: the opcode's top nibble, 0–15 ($A and $F are the exceptions).
        /// </summary>
        public static int Line(ushort opcode) => opcode >> 12;

        /// <summary>
        /// "size: 01 = byte, 11 = word, 10 = long" (§4).
        /// The three-bit size code: 0 byte, 1 word, 2 long, 3 the line's special.
        /// </summary>
        public static int Size(ushort opcode) => (opcode >> 6) & 0x3;

        /// <summary>
        /// "size: 01 = byte, 11 = word, 10 = long" (§4).
        /// **The bank's size output** — the operand's size, keyed on `IRD`: the decoded record's
        /// <see cref="Decoded.Size"/>, with <see cref="Make"/>'s override where the encoding's two-bit
        /// field is not the operand's (`MOVEQ`, `EXT`, `DIVU`/`DIVS`, `MULU`/`MULS`, `ADDA`/`SUBA`/
        /// `CMPA`, `MOVEM`'s bit 6, and a shift's memory form, whose field reads 3 for a word).
        /// <para>
        /// <see cref="Size"/> is the encoding's own field and stays that: the clocks table keys on it
        /// (`InstructionOwnClocks` charges a shape, not an operand), and so does every test that asks
        /// *which form* the word is (a shift's memory form, `MOVEM`'s bit 6). `FtuSize` is that byte's
        /// latch in `M68000.ControlStores.cs`, so a handler reading it reads the same field — which for
        /// those families is the operand's size too. A script that wants the number it hands
        /// `Set16L`/`SizeBytes` on a family whose field is *not* the operand's asks here.
        /// </para>
        /// </summary>
        internal static int OperandSize(ushort opcode) => A1(opcode).Size;

        /// <summary>
        /// "a decoder starts there" (§10).
        /// Decode one opcode. Returns false only for an encoding the part does not execute at all; every
        /// other answer names a family, `Illegal` included (the A line and the F line raise exceptions
        /// 10 and 11 — a core that answers "unknown" for them loses TOS's trap mechanism). An encoding the
        /// table has no term for is `Illegal` as well (`LEA`/`PEA`'s eight EA classes, `MOVEM`'s two): the
        /// part raises vector 4, and the script that claims the space is where its clocks are charged.
        /// </summary>
        public static bool TryDecode(ushort opcode, out Decoded instruction)
        {
            instruction = A1(opcode);
            return true;
        }

        /// <summary>
        /// "A1 is the entry address and exists for every opcode" (§7).
        /// **A1** — the entry PLA: one term group per line, in the table's order. `$A` and `$F` have no
        /// term (they raise 10 and 11), and the decode still answers them: `Illegal`.
        /// </summary>
        static Decoded A1(ushort opcode) => Line(opcode) switch
        {
            0x1 or 0x2 or 0x3 => EnterMove(opcode),
            0x7 => EnterMoveQuick(opcode),
            0x0 => EnterImmediateOrBit(opcode),
            0x4 => EnterSinglePurpose(opcode),
            0x5 => EnterQuickConditionAndDecrement(opcode),
            0x6 => EnterBranches(opcode),
            0x8 or 0x9 or 0xB or 0xC or 0xD => EnterAluTwoOperand(opcode),
            0xE => EnterShifts(opcode),
            _ => Make(opcode, Family.Illegal),
        };

        // ---- A1's term groups ------------------------------------------------------------------

        /// <summary>
        /// "the two-operand arithmetic instructions pack both operands into that single opcode word" (§4).
        /// `$1`–`$3`: **MOVE and MOVEA**, the destination's mode field saying which. The only group whose
        /// decoded fields are the *destination* in `Mode`/`Register` and the source in
        /// `SourceMode`/`SourceRegister` (the manual's own reading for this family).
        /// <para>
        /// The class lists are the listing's, per line (#154): the destination is `dd` plus the
        /// memory-alterable set (`aid`, `aipd`, `paid`, `dad`, `dais`, `adr16`, `adr32`) — never `as`,
        /// which is MOVEA's `ad` — and the source is every class but `An` (a source for the word and
        /// long forms only: `move.b as` has no term) and mode 7's last three registers. `movea.b` is
        /// not an encoding at all: line 1's destination mode 1 has no term.
        /// </para>
        /// </summary>
        static Decoded EnterMove(ushort opcode)
        {
            int line = Line(opcode);
            int moveSize = line == 0x1 ? 0 : line == 0x3 ? 1 : 2;
            int destinationMode = (opcode >> 6) & 0x7;
            int destinationRegister = (opcode >> 9) & 0x7;
            int sourceMode = (opcode >> 3) & 0x7;
            int sourceRegister = opcode & 0x7;
            bool addressDestination = destinationMode == 1;

            bool source = (sourceMode != 1 || line != 0x1) && (sourceMode != 7 || sourceRegister <= 4);
            bool destination = addressDestination ? line != 0x1 : DataAlterable(destinationMode, destinationRegister);

            Family family = source && destination
                ? (addressDestination ? Family.Movea : Family.Move)
                : Family.Illegal;

            return new Decoded(family, line, moveSize, destinationMode, destinationRegister,
                               sourceMode, sourceRegister, 0);
        }

        /// <summary>
        /// "the shortest way to load a small number" (§5.1).
        /// `$7`: **MOVEQ** — the line is the family and nothing else, but **bit 8 is not part of the
        /// encoding**: the listing's term is `moveq dd ds` over the line with bit 8 clear, so the eight
        /// words of every register's upper half (`0x7100`, `0x7300`, …) are not an instruction and take
        /// vector 4 (#154). They used to move a value and set the flags.
        /// </summary>
        static Decoded EnterMoveQuick(ushort opcode)
        {
            if ((opcode & 0x0100) != 0)
            {
                return Make(opcode, Family.Illegal);
            }

            return Make(opcode, Family.Moveq, 2);
        }

        /// <summary>
        /// "the operand's size decides the bit numbering" (§5.3).
        /// `$0`: the **immediate and bit block** — the six immediates (operation in bits 11-9), the bit
        /// operations (bit 8 selects the register form, `$08xx` the static one; operation in bits 7-6),
        /// MOVEP (mode 001 with bit 8 set), and the two status-register immediates.
        /// </summary>
        static Decoded EnterImmediateOrBit(ushort opcode)
        {
            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;
            int size = Size(opcode);
            int operation = (opcode >> 9) & 0x7;
            bool registerForm = (opcode & 0x0100) != 0;

            // MOVE to CCR / to SR: mode 7, register 4, a size of 0 or 1, and operation 0/1/5
            if (IsImmediateToStatus(opcode))
            {
                return Make(opcode, operation switch
                {
                    0 => Family.Ori,
                    1 => Family.Andi,
                    _ => Family.Eori,
                });
            }

            // MOVEP lives in the bit-operation space: mode 001, bit 8 set, its own bits 7-6
            if (registerForm && mode == 1)
            {
                return Make(opcode, Family.Movep);
            }

            // the bit operations: dynamic (bit 8) and static ($08xx), the operation in bits 7-6. BTST is
            // the one that only *reads* its operand, so its class list is the wider one: every class but
            // `as`, and the immediate (`btst Dn,#`) only in the dynamic form — `btst #n,#` has no bit
            // to test. The three writing operations take the alterable set (#154)
            if (registerForm || (opcode & 0x0F00) == 0x0800)
            {
                int bitOperation = (opcode >> 6) & 0x3;
                bool bitEncoded = bitOperation == 0
                    ? mode != 1 && (mode != 7 || register <= (registerForm ? 4 : 3))
                    : DataAlterable(mode, register);

                if (!bitEncoded)
                {
                    return Make(opcode, Family.Illegal);
                }

                return Make(opcode, bitOperation switch
                {
                    0 => Family.Btst,
                    1 => Family.Bchg,
                    2 => Family.Bclr,
                    _ => Family.Bset,
                });
            }

            // the six immediates, the operation in bits 11-9. Their destination is the listing's
            // data-alterable set (`ori.b imm8 ds` … `ori.b imm8 adr32`: no `as`, and mode 7's
            // registers 2–7 are not a destination), and the size field is one of the three operand
            // sizes — 11 is the reserved field, not a fourth size (#154)
            if (size > 2 || !DataAlterable(mode, register))
            {
                return Make(opcode, Family.Illegal);
            }

            return Make(opcode, operation switch
            {
                0 => Family.Ori,
                1 => Family.Andi,
                2 => Family.Subi,
                3 => Family.Addi,
                5 => Family.Eori,
                6 => Family.Cmpi,
                _ => Family.Illegal,
            });
        }

        /// <summary>
        /// "illegal; only MOVE <ea>,CCR exists here" (§12).
        /// `$4`: the **single-purpose block**. Read in the PLA's inhibit order, which decides words:
        /// MOVE from CCR (a 68010 instruction — EmuTOS's processor probe relies on it trapping) before
        /// the LEA terms, then the LEA terms themselves, then CHK's (`0x4180` is CHK because the CHK
        /// term inhibits NEGX's, FINDINGS row 71), then the status moves, then the opcode-keyed block.
        /// </summary>
        static Decoded EnterSinglePurpose(ushort opcode)
        {
            int size = Size(opcode);

            // MOVE from CCR is 68010: EmuTOS's own probe relies on this trapping (bios/processor.S)
            if (IsMoveFromCcr(opcode))
            {
                return Make(opcode, Family.Illegal);
            }

            // the EA-keyed group, first term: LEA. And the two terms that inhibit the block below it.
            // The **script** still claims the whole space (`IsScriptedLea`), because it is where the
            // trap is raised — the decode is the reading, the script is the clocks.
            if (LeaEncoded(opcode)) return Make(opcode, Family.Lea);
            if ((opcode & 0x01C0) == 0x01C0) return Make(opcode, Family.Illegal);
            // CHK's source is the listing's `chk.w ds`…`chk.w imm` set: every class but `as` and mode
            // 7's reserved three (#154)
            if ((opcode & 0x01C0) == 0x0180)
            {
                return Make(opcode, DataSource((opcode >> 3) & 0x7, opcode & 0x7)
                    ? Family.Chk : Family.Illegal);
            }

            if ((opcode & 0xFF00) == 0x4400 && size == 3)
            {
                return Make(opcode, DataSource((opcode >> 3) & 0x7, opcode & 0x7)
                    ? Family.MoveToCcr : Family.Illegal);
            }

            if ((opcode & 0xFF00) == 0x4600 && size == 3)
            {
                return Make(opcode, DataSource((opcode >> 3) & 0x7, opcode & 0x7)
                    ? Family.MoveToSr : Family.Illegal);
            }

            // the five operation fields and MOVE from SR share one class list: `ds` plus the memory
            // alterable set (`negx.b dd` … `negx.b adr32`, `move.w sr,adr32`) and never `as` — an
            // address register is not an alterable operand, and that class is the largest single one
            // of the queue (#154)
            Decoded Alterable(Family family, int withSize = -1) =>
                Make(opcode, DataAlterable((opcode >> 3) & 0x7, opcode & 0x7) ? family : Family.Illegal, withSize);

            switch ((opcode >> 8) & 0xF)
            {
                case 0x0:
                    return Alterable(size == 3 ? Family.MoveFromSr : Family.Negx);
                case 0x2: return Alterable(Family.Clr);
                case 0x4: return Alterable(Family.Neg);
                case 0x6: return Alterable(Family.Not);
                case 0xA:
                    // TAS is the `ds`/memory-alterable class only: `0x4AFC` is the canonical ILLEGAL,
                    // and the listing carries it as an `illegal` term, not a TAS (slice 1, #154)
                    return (opcode & 0x00C0) == 0x00C0
                        ? Alterable(Family.Tas)
                        : Alterable(Family.Tst);
                case 0x8:
                {
                    if ((opcode & 0xFFF8) == 0x4840) return Make(opcode, Family.Swap);
                    if (IsExtendWord(opcode)) return Make(opcode, Family.Ext, 1);
                    if ((opcode & 0xFFF8) == 0x48C0) return Make(opcode, Family.Ext, 2);
                    if (IsScriptedMovemStore(opcode))
                    {
                        // the store arm's class list, the same arm's set as the load's (#81): the
                        // dispatch still claims the block by mask, the decode answers the encoding
                        return Make(opcode, MovemEaEncoded(opcode) ? Family.Movem : Family.Illegal,
                            MovemSize(opcode));
                    }

                    // the EA-keyed group, second term: PEA — after MOVEM, because the two share $48xx
                    if (PeaEncoded(opcode)) return Make(opcode, Family.Pea);
                    // the PEA space's unassigned EA classes are not NBCD's: no table entry, vector 4
                    if ((opcode & 0xFFC0) == 0x4840) return Make(opcode, Family.Illegal);
                    // NBCD's operand is the same data-alterable set (`nbcd.b ds` … `nbcd.b adr32`): it
                    // is a byte operation whatever the size field reads (#154)
                    return Alterable(Family.Nbcd, 0);
                }

                // the load direction, the same arm's set as the store's: the class list alone left
                // `0x4C00`–`0x4C7F` — 72 words with a legal class and no `1s` — running a walk over an
                // address the EA machine had built (#81)
                case 0xC:
                    return Make(opcode, MovemEaEncoded(opcode) ? Family.Movem : Family.Illegal,
                        MovemSize(opcode));
                case 0xE: return Make(opcode, Miscellaneous(opcode));
            }

            return Make(opcode, Family.Illegal);
        }

        /// <summary>
        /// "adds 1–8, encoded in the opcode: the cheapest way to move a pointer" (§5.2).
        /// `$5`: **ADDQ/SUBQ** in three sizes, and the block's size 3 — Scc (every mode but 1) and
        /// DBcc (mode 1), which the mode field separates.
        /// <para>
        /// The class lists are the listing's (#154): a quick's destination is data-alterable, with `as`
        /// added for the word and long sizes only (`addq.b #,a0` has no term — the three quick
        /// encodings' `imm3` field is the value, so `as` is a class of the size, not of the family);
        /// Scc writes a data-alterable operand and no `as`; DBcc's counter is a data register and every
        /// one of the sixteen conditions carries one.
        /// </para>
        /// </summary>
        static Decoded EnterQuickConditionAndDecrement(ushort opcode)
        {
            int size = Size(opcode);
            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                if (mode == 1)
                {
                    return Make(opcode, Family.Dbcc);
                }

                return Make(opcode, DataAlterable(mode, register) ? Family.Scc : Family.Illegal);
            }

            bool encoded = DataAlterable(mode, register) || (mode == 1 && size != 0);
            Family quick = (opcode & 0x0100) != 0 ? Family.Subq : Family.Addq;
            return Make(opcode, encoded ? quick : Family.Illegal);
        }

        /// <summary>
        /// "branches if the condition holds, otherwise continues with the next instruction" (§5.5).
        /// `$6`: **BRA** (condition 0), **BSR** (1) and the conditional branches (2–15).
        /// </summary>
        static Decoded EnterBranches(ushort opcode) => Make(opcode, ((opcode >> 8) & 0xF) switch
        {
            0x0 => Family.Bra,
            0x1 => Family.Bsr,
            _ => Family.Bcc,
        });

        /// <summary>
        /// "the two-operand arithmetic instructions pack both operands into that single opcode word" (§4).
        /// `$8`, `$9`, `$B`, `$C`, `$D`: the **two-operand ALU block**, one `Enter…` per line because
        /// each line carries members that are not the family's (`SBCD` on 8, `SUBX`/`SUBA` on 9,
        /// `CMPM`/`EOR`/`CMPA` on B, `ABCD`/`EXG`/`MUL` on C, `ADDX`/`ADDA` on D).
        /// </summary>
        static Decoded EnterAluTwoOperand(ushort opcode) => Line(opcode) switch
        {
            0x8 => EnterOr(opcode),
            0x9 => EnterSub(opcode),
            0xB => EnterCmp(opcode),
            0xC => EnterAnd(opcode),
            _ => EnterAdd(opcode),
        };

        /// <summary>
        /// "bitwise OR, into Dn or back into memory" (§5.3).
        /// `$8`: **OR**, **DIVU/DIVS** (size 3, bit 8 clear/set) and **SBCD** (the `$8100` term).
        /// The two directions have different class lists (#154): `&lt;ea&gt;,Dn` takes `DataSource` (the
        /// listing has no `or.b as dd`: an address register is not an OR source at any size), and
        /// `Dn,&lt;ea&gt;` takes `MemoryAlterable` (the destination is a memory class, never `ds`).
        /// </summary>
        static Decoded EnterOr(ushort opcode)
        {
            int size = Size(opcode);
            if ((opcode & 0xF1F0) == 0x8100) return Make(opcode, Family.Sbcd, 0);

            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                Family divide = ((opcode >> 6) & 0x7) == 7 ? Family.Divs : Family.Divu;
                return Make(opcode, DataSource(mode, register) ? divide : Family.Illegal, 1);
            }

            bool toRegister = (opcode & 0x0100) == 0;
            bool encoded = toRegister ? DataSource(mode, register) : MemoryAlterable(mode, register);
            return Make(opcode, encoded ? Family.Or : Family.Illegal);
        }

        /// <summary>
        /// "Dn − source → Dn, or memory − Dn → memory" (§5.2).
        /// `$9`: **SUB**, **SUBX** (the `$9100` term, byte and word), **SUBA** (size 3).
        /// `<ea>,Dn` takes `DataSource` in the byte size and `DataOrAddressSource` in word and long
        /// (`sub.w as dd` exists, `sub.b as dd` does not), `Dn,<ea>` takes `MemoryAlterable`, and SUBA
        /// takes the address-source set (#154).
        /// </summary>
        static Decoded EnterSub(ushort opcode)
        {
            int size = Size(opcode);
            if ((opcode & 0xF130) == 0x9100 && size != 3) return Make(opcode, Family.Subx);

            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                return Make(opcode, DataOrAddressSource(mode, register) ? Family.Suba : Family.Illegal,
                    ((opcode >> 6) & 0x7) == 7 ? 2 : 1);
            }

            bool toMemory = (opcode & 0x0100) != 0;
            bool encoded = toMemory
                ? MemoryAlterable(mode, register)
                : (size == 0 ? DataSource(mode, register) : DataOrAddressSource(mode, register));
            return Make(opcode, encoded ? Family.Sub : Family.Illegal);
        }

        /// <summary>
        /// "computes Dn − source and keeps only the flags" (§5.2).
        /// `$B`: **CMP**, **CMPM** (the `$B108` term), **EOR** (bit 8), **CMPA** (size 3).
        /// `<ea>,Dn` is `DataSource` in the byte size and `DataOrAddressSource` above it, EOR's
        /// destination is `DataAlterable` (it writes back to Dn or memory), and CMPA takes the
        /// address-source set (#154).
        /// </summary>
        static Decoded EnterCmp(ushort opcode)
        {
            int size = Size(opcode);
            if ((opcode & 0xF138) == 0xB108 && size != 3) return Make(opcode, Family.Cmpm);

            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                return Make(opcode, DataOrAddressSource(mode, register) ? Family.Cmpa : Family.Illegal,
                    ((opcode >> 6) & 0x7) == 7 ? 2 : 1);
            }

            if ((opcode & 0x0100) != 0)
            {
                return Make(opcode, DataAlterable(mode, register) ? Family.Eor : Family.Illegal);
            }

            bool encoded = size == 0 ? DataSource(mode, register) : DataOrAddressSource(mode, register);
            return Make(opcode, encoded ? Family.Cmp : Family.Illegal);
        }

        /// <summary>
        /// "bitwise AND, into Dn or back into memory" (§5.3).
        /// `$C`: **AND**, **ABCD** (the `$C100` term), **EXG** (three encodings), **MULU/MULS** (size 3).
        /// The two AND directions take OR's class lists, and MUL takes `DataSource` (#154).
        /// </summary>
        static Decoded EnterAnd(ushort opcode)
        {
            int size = Size(opcode);
            if ((opcode & 0xF1F0) == 0xC100) return Make(opcode, Family.Abcd, 0);
            if ((opcode & 0xF1F8) is 0xC140 or 0xC148 or 0xC188) return Make(opcode, Family.Exg);

            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                Family multiply = ((opcode >> 6) & 0x7) == 3 ? Family.Mulu : Family.Muls;
                return Make(opcode, DataSource(mode, register) ? multiply : Family.Illegal, 1);
            }

            bool toRegister = (opcode & 0x0100) == 0;
            bool encoded = toRegister ? DataSource(mode, register) : MemoryAlterable(mode, register);
            return Make(opcode, encoded ? Family.And : Family.Illegal);
        }

        /// <summary>
        /// "Dn + source → Dn, or Dn + memory → memory" (§5.2).
        /// `$D`: **ADD**, **ADDX** (the `$D100` term, byte and word), **ADDA** (size 3).
        /// SUB's class lists exactly (#154).
        /// </summary>
        static Decoded EnterAdd(ushort opcode)
        {
            int size = Size(opcode);
            if ((opcode & 0xF130) == 0xD100 && size != 3) return Make(opcode, Family.Addx);

            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;

            if (size == 3)
            {
                return Make(opcode, DataOrAddressSource(mode, register) ? Family.Adda : Family.Illegal,
                    ((opcode >> 6) & 0x7) == 7 ? 2 : 1);
            }

            bool toMemory = (opcode & 0x0100) != 0;
            bool encoded = toMemory
                ? MemoryAlterable(mode, register)
                : (size == 0 ? DataSource(mode, register) : DataOrAddressSource(mode, register));
            return Make(opcode, encoded ? Family.Add : Family.Illegal);
        }

        /// <summary>
        /// "encoding 1110 CCC D SS I TT RRR" (§5.4).
        /// `$E`: the **shifts and rotates** — the kind is bits 10-9 for the memory form and bits 4-3
        /// for the register form, and bit 8 says the direction.
        /// </summary>
        static Decoded EnterShifts(ushort opcode)
        {
            int size = Size(opcode);
            int kind = size == 3 ? (opcode >> 9) & 0x3 : (opcode >> 3) & 0x3;
            bool left = (opcode & 0x0100) != 0;
            Family family = (kind, left) switch
            {
                (0, false) => Family.Asr,
                (0, true) => Family.Asl,
                (1, false) => Family.Lsr,
                (1, true) => Family.Lsl,
                (2, false) => Family.Roxr,
                (2, true) => Family.Roxl,
                (3, false) => Family.Ror,
                _ => Family.Rol,
            };

            // size 3 is the memory form, which shifts one word: the field is the form, not the
            // operand's size (the script's bits-5-3 branch is the same fact). Its term list is the
            // listing's `asr ais`…`asr adr32` — a **memory-alterable** class, no `ds` and no `as` — and
            // bit 11 is part of the kind field and must be clear: `0xE8C0` is not a shift at all, and
            // the register form (any count, any register, size 0-2) is the whole of its space (#154)
            if (size == 3)
            {
                bool encoded = (opcode & 0x0800) == 0 && MemoryAlterable((opcode >> 3) & 0x7, opcode & 0x7);
                return Make(opcode, encoded ? family : Family.Illegal, 1);
            }

            return Make(opcode, family, size);
        }

        /// <summary>
        /// "does nothing for one instruction time: padding, timing sync" (§5.5).
        /// The `$4E4x`–`$4E7x` block: a fixed shape per whole opcode, dispatched on the word.
        /// </summary>
        static Family Miscellaneous(ushort opcode) => opcode switch
        {
            0x4E70 => Family.Reset,
            0x4E71 => Family.Nop,
            0x4E72 => Family.Stop,
            0x4E73 => Family.Rte,
            0x4E75 => Family.Rts,
            0x4E76 => Family.Trapv,
            0x4E77 => Family.Rtr,
            _ when IsTrap(opcode) => Family.Trap,
            _ when (opcode & 0xFFF8) == 0x4E50 => Family.Link,
            _ when (opcode & 0xFFF8) == 0x4E58 => Family.Unlk,
            _ when (opcode & 0xFFF0) == 0x4E60 => Family.MoveUsp,
            _ when (opcode & 0xFFC0) == 0x4E80 => ControlTransferEaEncoded(opcode) ? Family.Jsr : Family.Illegal,
            _ when (opcode & 0xFFC0) == 0x4EC0 => ControlTransferEaEncoded(opcode) ? Family.Jmp : Family.Illegal,
            _ => Family.Illegal,
        };

        // ---- the listing's class lists: what each operation form claims (#154) -------------------
        //
        // `research/vendor/m68000/m68000.lst` — the listing this core is transcribed from — states the
        // legal effective-address class of every operation form, as operand names (`ds` Dn, `as` An,
        // `ais` (An), `aips` (An)+, `pais` -(An), `das` (d16,An), `dais` (d8,An,Xn), `adr16` (xxx).W,
        // `adr32` (xxx).L, `dpc` (d16,PC), `dpci` (d8,PC,Xn), `imm` #). `A1` reads that table coarsely:
        // a term per operation, not per class, which is why the class-invalid words used to be named a
        // family and run. These four sets are the transcription of those names, and they are what the
        // `Enter…` groups answer `Family.Illegal` from — the decode's class plane, not a second table
        // beside it (`decode-golden`'s family and trap columns are the witness, per word).
        //
        // The sets are the listing's own, not the manual's:
        //   · `ds` + memory alterable = every write form's destination (`dd`, `aid` … `adr32`);
        //   · memory alterable alone = `Dn,<ea>`'s destination and a shift's memory form (no `ds`);
        //   · the source set of `<ea>,Dn` — every class but `as` and mode 7's reserved three;
        //   · the same set **with** `as`, for the three families whose word and long forms carry it
        //     (`add.w as dd`, `cmp.l as dd`, `sub.w as dd` — byte forms do not).

        /// <summary>
        /// "data minus An, PC-relative and #imm" (§3.1).
        /// `ds`, `ais`, `aips`, `pais`, `das`, `dais`, `adr16`, `adr32` — mode 0, 2–6, and mode
        /// 7's first two registers: every class a write form accepts as its single operand.
        /// </summary>
        static bool DataAlterable(int mode, int register) =>
            mode is 0 or 2 or 3 or 4 or 5 or 6 || (mode == 7 && register <= 1);

        /// <summary>
        /// "the result must go back to memory" (§3.1).
        /// The same set without `ds` — what the `Dn,<ea>` direction and a shift's memory form
        /// write: mode 2–6 and mode 7's `adr16`/`adr32`.
        /// </summary>
        static bool MemoryAlterable(int mode, int register) =>
            mode is 2 or 3 or 4 or 5 or 6 || (mode == 7 && register <= 1);

        /// <summary>
        /// "a source that is only read" (§3.1).
        /// The two-operand forms' `&lt;ea&gt;,Dn` source: every class but `as` (mode 1) and mode
        /// 7's reserved three (`dpc`/`dpci`/`imm` are registers 2–4 and are legal sources).
        /// </summary>
        static bool DataSource(int mode, int register) => mode != 1 && (mode != 7 || register <= 4);

        /// <summary>
        /// "An as a source is always 32 bits" (§3).
        /// `DataSource` plus `as` — ADD/SUB/CMP's word and long forms, whose listing carries
        /// `as dd` (an address register is a source for the word and long sizes only, never a byte).
        /// </summary>
        static bool DataOrAddressSource(int mode, int register) => mode != 7 || register <= 4;

        /// <summary>
        /// "an address, never a value" (§3.1).
        /// The seven terms the part's decode table carries for LEA — `(An)`, `(d16,An)`, `(d8,An,Xn)` and
        /// mode 7's first four registers — in any destination register (bits 11-9 are the mask's excluded
        /// field). A register-direct, postincrement, predecrement or data-register mode 7 operand is not
        /// this family: the table has no entry for it and the part takes vector 4 (#142).
        /// </summary>
        static bool LeaEncoded(ushort opcode) =>
            (opcode & 0xF1F8) is 0x41D0 or 0x41E8 or 0x41F0
            || (opcode & 0xF1FF) is 0x41F8 or 0x41F9 or 0x41FA or 0x41FB;

        /// <summary>
        /// "computes the effective address and pushes it on the stack" (§5.1).
        /// The same seven terms for PEA, whose whole word is fixed (`0x48xx`, bits 5-0 the EA).
        /// </summary>
        static bool PeaEncoded(ushort opcode) =>
            (opcode & 0xFFF8) is 0x4850 or 0x4868 or 0x4870
            || (opcode & 0xFFFF) is 0x4878 or 0x4879 or 0x487A or 0x487B;

        /// <summary>
        /// "Extension words follow, in the order the operands are written" (§4).
        /// The decoded record for one term — the five fields the scripts read. `withSize` overrides the
        /// instruction's size bits where the encoding's size field is not the operand's (`MOVEQ`, `EXT`,
        /// `DIVU`, `ADDA`, …). A field a family does not use is 0, which is what the encoding says.
        /// </summary>
        static Decoded Make(ushort opcode, Family family, int withSize = -1)
        {
            int size = Size(opcode);
            return new Decoded(family, Line(opcode), withSize < 0 ? size : withSize,
                               (opcode >> 3) & 0x7, opcode & 0x7,
                               (opcode >> 3) & 0x7, opcode & 0x7,
                               (opcode >> 8) & 0xF);
        }

        // ---- the IRD plane: A2, A3, IOC and PRIV -----------------------------------------------
        //
        // One AND matrix keyed on the instruction register, four outputs (`m68000-silicon-implementation.md`
        // §7: "A2 is used after an immediate operand; A3 after an effective-address calculation … A2/A3 share
        // one AND matrix which also produces the invalid-opcode (IOC) and privileged (PRIV) signals"). In C#
        // they are four functions over the same word — and the point of naming them is that the script which
        // needs one of those answers as second-hand knowledge no longer re-derives it.
        //
        // All four are `internal`: the plane's vocabulary is the die's, not the manual's, so it sits outside
        // ADR 0015 §1's frozen surface. `decode-golden` reads `Ioc`/`Priv` (its trap column is now the
        // decode's own answer, not the harness's second derivation) and `the-st-68000-core`'s
        // `references/decode-golden.md` says why that matters.

        /// <summary>
        /// What an immediate operand feeds — **A2**'s answer once the operand's word is in the buffer.
        /// The hardware's answer is the next micro-address; the C# answer names the register file and the
        /// operation, because the addresses that differ are the scripts' own states (`M68000.Scripts.cs`)
        /// and a switch over arm numbers is the interpreter ADR 0015 §10 refuses.
        /// </summary>
        internal enum ImmediateFeed
        {
            /// <summary>No immediate operand: the family takes none, or its extension word is not a value (a bit number).</summary>
            None,

            /// <summary>A data register: the value goes through the ALU's long or word form into `Dn`.</summary>
            DataRegister,

            /// <summary>An alterable effective address: the address is built first, then the value is worked into memory.</summary>
            Memory,

            /// <summary>`CMPI` against a data register — the ALU's subtraction, its result discarded.</summary>
            CompareDataRegister,

            /// <summary>`CMPI` against memory — the same subtraction, and nothing is written.</summary>
            CompareMemory,

            /// <summary>`ORI`/`ANDI`/`EORI` to `SR`: the status register, and the encoding PRIV guards.</summary>
            StatusRegister,

            /// <summary>…to `CCR`, which is the same operation and not privileged.</summary>
            ConditionCodes,
        }

        /// <summary>
        /// What a computed effective address serves — **A3**'s answer once the address is built.
        /// <para>
        /// The hardware asks A3 once per address, so a family with two of them is asked twice and the
        /// answer differs by *phase* — `OR.l &lt;ea&gt;,Dn` reads its source and writes its destination.
        /// Those families keep the phase as their scripts' own state (the ROM's continuation), so their
        /// answer here is <see cref="None"/>: the IRD bank's slice names the phase, and only then can this
        /// answer for them. What is load-bearing today is the single-operand block's question — is the
        /// operand read, or read and written back — which the corpus grades the moment it is wrong.
        /// </para>
        /// </summary>
        internal enum EaUse
        {
            /// <summary>No effective address is built, or the family builds two and keeps the phase itself.</summary>
            None,

            /// <summary>A source operand: the bus reads it and nothing writes it back (`TST`, `CMP`, `CHK`, `MUL`, `DIV`).</summary>
            Read,

            /// <summary>An alterable destination: the bus reads it, the ALU works on the value, the bus writes it back.</summary>
            ReadModifyWrite,

            /// <summary>A destination written without a read (`MOVE` from `SR`, `Scc`).</summary>
            Write,

            /// <summary>A walk at the address: `MOVEM`'s register list, `MOVEP`'s four bytes.</summary>
            Stack,

            /// <summary>The address is the result, or a control transfer's target (`LEA`, `PEA`, `JMP`, `JSR`).</summary>
            Address,
        }

        /// <summary>
        /// "A2 is used after an immediate operand" (§7).
        /// **A2** — the entry after an immediate operand: which ALU operation the value feeds and which
        /// register file it lands in. `A1` has already said the word is line 0's immediate block; A2's
        /// terms are the six operations against the three destinations (a data register, an alterable
        /// address, the status register), plus the fourth that `CMPI` needs (the same subtraction, and
        /// nothing written). The operation is the nano store's own name for the ALU's function
        /// (<see cref="AluLong"/>), so the script does not translate the mnemonic a second time.
        /// </summary>
        internal static (AluLong Operation, ImmediateFeed Feed) A2(ushort opcode)
        {
            Decoded decoded = A1(opcode);
            int mode = decoded.Mode;
            int register = decoded.Register;

            // the status-register forms: bit 6 clear is CCR and set is SR — the SR form is the one PRIV guards
            if (decoded.Family is Family.Ori or Family.Andi or Family.Eori && mode == 7 && register == 4)
            {
                return (AluOperation(decoded.Family),
                        Size(opcode) == 0 ? ImmediateFeed.ConditionCodes : ImmediateFeed.StatusRegister);
            }

            if (decoded.Family is not (Family.Ori or Family.Andi or Family.Eori
                                       or Family.Addi or Family.Subi or Family.Cmpi))
            {
                return (default, ImmediateFeed.None);
            }

            AluLong operation = AluOperation(decoded.Family);
            if (decoded.Family == Family.Cmpi)
            {
                return (operation, mode == 0 ? ImmediateFeed.CompareDataRegister : ImmediateFeed.CompareMemory);
            }

            return (operation, mode == 0 ? ImmediateFeed.DataRegister : ImmediateFeed.Memory);
        }

        /// <summary>
        /// "A3 after an effective-address calculation" (§7).
        /// **A3** — the entry after an effective address: what the address serves. Only the families whose
        /// address is used one way are answered here (see <see cref="EaUse"/>); everything else is `None`
        /// and its continuation is the script's own state.
        /// </summary>
        internal static EaUse A3(ushort opcode)
        {
            Decoded decoded = A1(opcode);
            int mode = decoded.Mode;

            switch (decoded.Family)
            {
                case Family.Lea:
                case Family.Pea:
                case Family.Jmp:
                case Family.Jsr:
                    return EaUse.Address;

                case Family.Movem:
                case Family.Movep:
                    return EaUse.Stack;

                case Family.MoveFromSr:
                case Family.Scc:
                    return EaUse.Write;

                case Family.MoveToSr:
                case Family.MoveToCcr:
                case Family.Tst:
                case Family.Cmp:
                case Family.Cmpa:
                case Family.Cmpi:
                case Family.Chk:
                case Family.Mulu:
                case Family.Muls:
                case Family.Divu:
                case Family.Divs:
                    return EaUse.Read;

                case Family.Neg:
                case Family.Negx:
                case Family.Clr:
                case Family.Not:
                case Family.Tas:
                case Family.Nbcd:
                case Family.Addx:
                case Family.Subx:
                case Family.Abcd:
                case Family.Sbcd:
                    return EaUse.ReadModifyWrite;

                // the address-register destinations (`<ea>,An`) are read whether or not a bus is touched
                case Family.Add:
                case Family.Sub:
                case Family.And:
                case Family.Or:
                case Family.Eor:
                    return ((opcode >> 6) & 0x7) == 7 ? EaUse.Read : EaUse.None;

                // the immediates and the quicks land on an alterable address or on a register
                case Family.Ori:
                case Family.Andi:
                case Family.Eori:
                case Family.Addi:
                case Family.Subi:
                case Family.Addq:
                case Family.Subq:
                    return mode >= 2 ? EaUse.ReadModifyWrite : EaUse.None;

                // the bit operations: BTST reads, the three others write the bit back
                case Family.Btst:
                    return EaUse.Read;
                case Family.Bchg:
                case Family.Bclr:
                case Family.Bset:
                    return EaUse.ReadModifyWrite;

                // a memory shift is a read-modify-write; the register forms are the register's own
                case Family.Asl:
                case Family.Asr:
                case Family.Lsl:
                case Family.Lsr:
                case Family.Rol:
                case Family.Ror:
                case Family.Roxl:
                case Family.Roxr:
                    // the encoding's own field, not `OperandSize`: size 3 is the memory form
                    return Size(opcode) == 3 ? EaUse.ReadModifyWrite : EaUse.None;

                default:
                    return EaUse.None;
            }
        }

        /// <summary>
        /// "must trap as illegal (vector 4) on a 68000" (§12).
        /// **IOC** — the invalid-opcode signal (vector 4): the word no `A1` term claims.
        /// <para>
        /// "No term" is the die's sense of it, not the line's: `A1` answers a family only when the
        /// operation's term list carries the word's **effective-address class and size**, which is what
        /// `#154` transcribed out of the listing into the `Enter…` groups (the four sets above). So
        /// `0x8180` (`OR.l D0,A0`) answers `Illegal` — mode 001 is not a destination of `OR`'s
        /// `Dn,<ea>` direction — and `0x7100` (`MOVEQ` with bit 8 set) and `0x4AFC` (the canonical
        /// `ILLEGAL`) do too. The dispatch takes this signal at the decode
        /// (`DispatchInstruction`'s first branch), which is `S_ILLEGAL`'s position in the microcode.
        /// </para>
        /// <para>
        /// The class lists are the listing's, family by family: **9 796** words of the 65 536 answered a
        /// family and take vector 4 on the part before `#154`, and after it the decode's answer and the
        /// listing's agree on every word but `MOVEM`'s 212, which are `#81`'s (FINDINGS row 92).
        /// </para>
        /// </summary>
        internal static bool Ioc(ushort opcode) => A1(opcode).Family == Family.Illegal;

        /// <summary>
        /// "one that only runs in supervisor mode: MOVE to SR, ANDI/ORI/EORI to SR, STOP, RESET, RTE, MOVE USP" (§0.2).
        /// **PRIV** — the privileged-encoding signal (vector 8): `MOVE` to `SR`, `STOP`, `RESET`, `RTE`,
        /// `MOVE USP`, and `ORI`/`ANDI`/`EORI` to `SR`. The machine's check is this signal ANDed with the
        /// status register's `S` bit, and it stands where the microcode branches to `S_PRIVILEDGE` — before
        /// the family's first access. `MOVE` <em>from</em> `SR` is not privileged on the 68000, and `RTR` is
        /// not either, which is why the set is named rather than derived from "the SR is touched".
        /// </summary>
        internal static bool Priv(ushort opcode)
        {
            Decoded decoded = A1(opcode);
            return decoded.Family switch
            {
                Family.MoveToSr or Family.Stop or Family.Reset or Family.Rte or Family.MoveUsp => true,
                Family.Ori or Family.Andi or Family.Eori =>
                    decoded.Mode == 7 && decoded.Register == 4 && decoded.Size == 1,
                _ => false,
            };
        }

        /// <summary>
        /// **The bank's register-file output** — which file the register an operand slot names lives
        /// in: "if RX and RY are address or data registers … or if RX is actually the temporary
        /// register, the USP, or actually from a MOVEM register list"
        /// (`m68000-silicon-implementation.md` §9). The die states the answer for the two index
        /// registers the nano word selects; here it is one value per slot.
        /// <para>
        /// `Temporary` (`AT`, the address temporary), `Usp` and `MovemList` are named because the bank
        /// answers them: `AT` and `USP` are the core's `_at`/`_usp` fields, and a `MOVEM` walk's file is
        /// its list's line, which `MovemRegister`/`SetMovemRegister` already names — the walk is not an
        /// RX/RY question (trap 4 of the brief), so no function here returns those three yet.
        /// </para>
        /// </summary>
        internal enum RegisterFile
        {
            /// <summary>No ALU-destination answer: the encoding has no register destination, or its script names one the bank does not cover yet.</summary>
            None = 0,

            /// <summary>`D0`–`D7` — the data half of the register file.</summary>
            Data,

            /// <summary>`A0`–`A7` — the address half.</summary>
            Address,

            /// <summary>`AT`, the address temporary — the bank's third file.</summary>
            Temporary,

            /// <summary>The user stack pointer, selected by `MOVE USP` (`susp1`/`lusp1`).</summary>
            Usp,

            /// <summary>`MOVEM`'s register list — a line of the mask, not an RX/RY slot.</summary>
            MovemList,
        }

        /// <summary>
        /// "it doesn't specify if RX and RY are address or data registers" (§9).
        /// **The register file of the ALU's destination**, keyed on `IRD` — the answer the destination
        /// tails ask, so one method serves a data-register write and an address-register one.
        /// <para>
        /// The phase is in the name, because the bank is asked once per operand and the phase is the
        /// script's own state (the same reason <see cref="A3"/> answers `None` for a two-address
        /// family): this answers the *destination* slot, which is the one the eight tails write, and
        /// the source slot's file stays with the effective-address machinery. So it is not
        /// `File(op)` — a single answer for both operands would be the guess `A3` refused.
        /// </para>
        /// <para>
        /// The families below are the ones whose destination is one of the two ALU tails' listings;
        /// everything else answers <see cref="RegisterFile.None"/> because its script writes its
        /// destination itself (`MOVE`, `MOVEM`'s walk, `MUL`/`DIV`'s own latch, the single-operand
        /// block). The answer grows with each port; `decode-golden` cannot see it (no column carries a
        /// register number), so the corpus is its witness — a wrong file writes the wrong register.
        /// </para>
        /// </summary>
        internal static RegisterFile DestinationFile(ushort opcode)
        {
            Decoded decoded = A1(opcode);
            switch (decoded.Family)
            {
                // `<ea>,Dn`, and `Dn,<ea>`'s register form: the destination is a data register
                case Family.Add:
                case Family.Sub:
                case Family.And:
                case Family.Or:
                case Family.Eor:
                    return RegisterFile.Data;

                // ADDA/SUBA/CMPA in either size: bits 11-9 are an address register (the word forms
                // decode as the same families, `withSize` 1)
                case Family.Adda:
                case Family.Suba:
                case Family.Cmpa:
                    return RegisterFile.Address;

                // the immediates land on Dn, or on an alterable address (there is no `#…,An` form)
                case Family.Ori:
                case Family.Andi:
                case Family.Eori:
                case Family.Addi:
                case Family.Subi:
                    return decoded.Mode == 0 ? RegisterFile.Data : RegisterFile.None;

                // the quicks land on Dn or on An
                case Family.Addq:
                case Family.Subq:
                    return decoded.Mode switch
                    {
                        0 => RegisterFile.Data,
                        1 => RegisterFile.Address,
                        _ => RegisterFile.None,
                    };

                default:
                    return RegisterFile.None;
            }
        }

        /// <summary>
        /// "Each cell holds an operation plus a five-character condition-code assignment in the order X N Z V C" (§10.2).
        /// The ALU operation an immediate form runs — one name, the nano store's.
        /// </summary>
        static AluLong AluOperation(Family family) => family switch
        {
            Family.Ori => AluLong.Or,
            Family.Andi => AluLong.And,
            Family.Eori => AluLong.Eor,
            Family.Addi => AluLong.Add,
            _ => AluLong.Sub,                    // SUBI, and CMPI's subtraction whose result is dropped
        };

        /// <summary>
        /// **The IRD bank's vector output** — where the machine goes when *this* instruction raises.
        /// <para>
        /// The bank's truth tables are not published (`m68000-silicon-implementation.md` §12), so this is
        /// a named decision, not a transcription: one member per class the part's exception PLAs
        /// distinguish. `None` is an instruction that raises nothing of its own; `Trap` is the base
        /// (vector 32) of `TRAP #n`'s table, whose number is the opcode's own field; `Trace` is the
        /// boundary's vector, not any instruction's. `Illegal` is both the word `A1` has no term for and
        /// the effective-address class a family's term list refuses.
        /// </para>
        /// </summary>
        internal enum ExceptionVector
        {
            None = 0,
            Illegal = 4,
            DivideByZero = 5,
            Check = 6,
            Trapv = 7,
            Privilege = 8,
            Trace = 9,
            LineA = 10,
            LineF = 11,
            Trap = 32,
        }

        /// <summary>
        /// "4 × vector is the address, so the whole table is 1 KB at address 0" (§6.1).
        /// **The bank's vector decision, keyed on `IRD`** — the instruction's own exception vector, or
        /// <see cref="ExceptionVector.None"/> when the encoding raises nothing by itself. The sites that
        /// enter the part's exception code read this instead of a literal, so the number is stated once,
        /// in the decode, and the scripts name a class.
        /// <para>
        /// A vector is not a trap class: `Ioc`/`Priv` answer *whether* an encoding traps, statically;
        /// this answers *where* the machine goes when it does. `CHK`'s 6 and a divide's 5 are runtime
        /// decisions (`the value, not the encoding`), and `TRAP #n` has a family and no trap class — so
        /// this never moves the golden's trap column, which is `Ioc`/`Priv`.
        /// </para>
        /// <para>
        /// The effective-address arms below are the term lists of the families whose scripts used to
        /// raise the trap themselves: `JMP`/`JSR`'s control-transfer classes, `MOVEM`'s two directions,
        /// `TAS` and `NBCD`'s data-alterable classes. `#154` made those classes the decode's own answer
        /// for every family but `MOVEM`, and `#81` closed the last one — so no script raises a vector
        /// for a family the decode calls legal any more. The arms stay because the scripts keep theirs
        /// as the record of what the part refuses, and because a vector that disagreed with `A1`'s
        /// family would be a defect the golden cannot see.
        /// </para>
        /// </summary>
        internal static ExceptionVector Vector(ushort opcode)
        {
            int line = Line(opcode);
            if (line == 0xA) return ExceptionVector.LineA;
            if (line == 0xF) return ExceptionVector.LineF;

            Decoded decoded = A1(opcode);
            if (decoded.Family == Family.Illegal) return ExceptionVector.Illegal;
            if (Priv(opcode)) return ExceptionVector.Privilege;

            return decoded.Family switch
            {
                Family.Chk => ExceptionVector.Check,
                Family.Trapv => ExceptionVector.Trapv,
                Family.Trap => (ExceptionVector)((int)ExceptionVector.Trap + (opcode & 0xF)),
                Family.Divu or Family.Divs => ExceptionVector.DivideByZero,

                // the classes each script itself refuses (its `RaiseException` arm)
                Family.Jmp or Family.Jsr =>
                    ControlTransferEaEncoded(opcode) ? ExceptionVector.None : ExceptionVector.Illegal,
                Family.Movem =>
                    MovemEaEncoded(opcode) ? ExceptionVector.None : ExceptionVector.Illegal,
                Family.Tas =>
                    DataAlterableEncoded(opcode) ? ExceptionVector.None : ExceptionVector.Illegal,
                Family.Nbcd =>
                    DataAlterableEncoded(opcode) ? ExceptionVector.None : ExceptionVector.Illegal,

                _ => ExceptionVector.None,
            };
        }

        /// <summary>
        /// "an address, never a value" (§3.1).
        /// `JMP`/`JSR`: the control-transfer classes the part decodes — `(An)`, `(d16,An)`,
        /// `(d8,An,Xn)` and mode 7's four (absolute and PC-relative). A register-direct, postincrement,
        /// predecrement or mode 7 data register is not a control-transfer target; the script raises 4.
        /// </summary>
        static bool ControlTransferEaEncoded(ushort opcode)
        {
            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;
            return mode is 2 or 5 or 6 || (mode == 7 && register <= 3);
        }

        /// <summary>
        /// "there is no MOVEM.B; the smallest step is a word" (§5.1).
        /// `MOVEM`: **the arm's whole set, the encoding's `1s` bit included** — the two directions have
        /// different class lists (the load adds `(An)+`, the store adds `-(An)`, and the PC-relative
        /// forms exist only in the load direction), and both carry bit 7. That bit is the encoding's own
        /// `1s` and not a class: `0x4C00`–`0x4C7F` has a legal load class and no `1s`, and the part has
        /// no term for it, so a class test alone let the walk run over an address the EA machine had
        /// built for a class the encoding does not name (`#81`). It belongs to this set, not to the
        /// class lists: `IsScriptedMovem`'s `0xFF80` mask carries it for free, which is why the fix is
        /// here and not in that mask — the mask answers *which block claims a word*, this answers
        /// *whether the encoding is the instruction at all*.
        /// </summary>
        static bool MovemEaEncoded(ushort opcode)
        {
            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;
            bool load = (opcode & 0x0400) != 0;
            if ((opcode & 0x0080) == 0) return false;          // the 1 in `1s`: no MOVEM without it
            return mode switch
            {
                2 or 5 or 6 => true,
                3 => load,
                4 => !load,
                7 => register <= (load ? 3 : 1),
                _ => false,
            };
        }

        /// <summary>
        /// "loading with word size sign-extends each register to 32 bits" (§5.1).
        /// `MOVEM`'s transfer width: **bit 6, not the size code** — 0 is word, 1 is long, so the raw
        /// field reads 2 and 3 where the operand is 1 and 2. The one place the decode says it, so the
        /// scripts stop spelling `(op &amp; 0x0040) != 0 ? 2 : 1` at each of their four size sites.
        /// </summary>
        static int MovemSize(ushort opcode) => (opcode & 0x0040) != 0 ? 2 : 1;

        /// <summary>
        /// "data minus An, PC-relative and #imm" (§3.1).
        /// The data-alterable classes `TAS` and `NBCD` decode: a register, `(An)`, `(An)+`, `-(An)`,
        /// both displacements and mode 7's first two registers. An address register, PC-relative and the
        /// immediate have no write form, so the part has no term for them.
        /// </summary>
        static bool DataAlterableEncoded(ushort opcode)
        {
            int mode = (opcode >> 3) & 0x7;
            int register = opcode & 0x7;
            return mode != 1 && !(mode == 7 && register >= 2);
        }


        // ---- the scripted terms: which script block claims a word (#89) -------------------------------
        //
        // The third level's last output. A1 answers the *family*; these answer **the block the word's
        // script belongs to**, and they live here for one reason: one place in the core does
        // opcode-mask arithmetic, and the dispatch asks it — `Decode.IsScriptedAluWord(op)` the way it
        // asks `Decode.Vector(op)` or `Decode.DestinationFile(op)`. No body recognises a word by mask
        // of its own, and the file that used to (`M68000.Instructions.cs`) is gone with `#201`.
        //
        // A block is **not** a family, which is why the terms are the encoding's own shapes and not a
        // `Family` membership test: `AluLong` covers seven families in two opmodes, `AluWord` adds the
        // word immediates and quicks that share its tails, `MOVEM` shares line C's opmode 6 with
        // `AND`, and a shift's memory form is a size the record does not carry. Each term is
        // transcribed from the listing it names, and `tests/680x0/decode-golden.txt`'s handler column
        // is the witness that the dispatch still answers what it answered before the move.

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// The two-operand <b>long</b> families whose clocks are carried by a script instead of
    /// <c>M68000.Timing.cs</c>'s table. A family is added to this section when its script lands, and
    /// its row in the table is deleted — one place to read what is ported.
    /// </summary>
    /// <remarks>
    /// The encoding, not a list of mnemonics: the two-operand longs are opmode 2 (<c>&lt;ea&gt;,Dn</c>)
    /// and opmode 6 (<c>Dn,&lt;ea&gt;</c>) on lines 8, 9, B, C and D, and the address-register forms are
    /// opmode 7 on lines 9, B and D. Opmode 7 on line 8 is <c>DIVS</c> and on line C is <c>MULS</c>,
    /// which are not ALU scripts; <c>EXG Dn,An</c> shares line C's opmode 6, and <c>CMPM.l</c> shares
    /// line B's (<c>CMPM</c>'s size field is two bits wide, so its long form lands on the opmode
    /// <c>EOR</c> uses).
    /// </remarks>
    internal static bool IsScriptedAluLong(ushort op)
    {
        int line = op >> 12;
        int opmode = (op >> 6) & 0x7;

        if (line is not (0x8 or 0x9 or 0xB or 0xC or 0xD)
            || (op & 0xF1F8) == 0xC188                          // EXG Dn,An
            || IsScriptedCmpm(op)                               // CMPM — *not* CMPA.l with a mode-1 source
            || IsScriptedMovem(op))                             // MOVEM's opmode 6 on line C
        {
            return false;
        }

        return opmode is 2 or 6 || (opmode == 7 && line is 0x9 or 0xB or 0xD);
    }

    /// <summary>
    /// "The ALU and condition-code control block is arranged as a matrix of 15 rows and 5 columns" (§10.2).
    /// The ALU matrix's **row** — the instruction word's PLA (`m68000gen.py`'s `alu_row`, 1011–1076,
    /// transcribed in its own order: the tests run in sequence and each one that matches replaces the
    /// row, which is why a word can pass through several and land on the last).
    /// <para>This is the row the ticket's trap 4 names: it comes from the **instruction word**, never from
    /// a script's own local. A family that wants a cell asks here.</para>
    /// </summary>
    internal static AluRow AluRowOf(ushort op)
    {
        var row = AluRow.R0;

        if ((op & 0xF0C0) == 0x80C0)
        {
            row = AluRow.R1;                                        // DIVU/DIVS
        }

        if ((op & 0xFF00) == 0x0600
            || ((op & 0xC000) == 0x0000 && (op & 0x3000) != 0x0000)
            || ((op & 0xF100) == 0x5000 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF000) == 0x7000
            || ((op & 0xF000) == 0xD000
                && ((op & 0x0100) == 0x0000 || (op & 0x00C0) == 0x00C0 || (op & 0x0030) != 0x0000))
            || ((op & 0xF118) == 0xE000 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE0C0)
        {
            row = AluRow.R2;                                        // ADD / ADDI / ADDQ / ASL
        }

        if (((op & 0xF130) == 0xC100 && (op & 0x00C0) != 0x00C0)
            || ((op & 0xF118) == 0xE100 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE1C0)
        {
            row = AluRow.R3;                                        // ABCD / ASL / LSL
        }

        if ((op & 0xBF00) == 0x0200
            || ((op & 0xF130) == 0xC000 && (op & 0x00C0) != 0x00C0)
            || ((op & 0xF000) == 0xC000 && (op & 0x00C0) != 0x00C0 && (op & 0x0030) != 0x0000)
            || ((op & 0xF118) == 0xE108 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE3C0)
        {
            row = AluRow.R4;                                        // AND / ANDI / LSL
        }

        if ((op & 0xBF00) == 0x0400
            || ((op & 0xF100) == 0x5100 && (op & 0x00C0) != 0x00C0)
            || ((op & 0xF000) == 0x9000
                && ((op & 0x0100) == 0x0000 || (op & 0x00C0) == 0x00C0 || (op & 0x0030) != 0x0000))
            || ((op & 0xF118) == 0xE008 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE2C0)
        {
            row = AluRow.R5;                                        // SUB / SUBI / SUBQ / LSR
        }

        if ((op & 0xFF00) == 0x0C00
            || (op & 0xF100) == 0x4100
            || ((op & 0xF000) == 0xB000
                && ((op & 0x0100) == 0x0000 || (op & 0x0038) == 0x0008 || (op & 0x00C0) == 0x00C0)))
        {
            row = AluRow.R6;                                        // CMP / CMPI / CMPA / EOR-with-An
        }

        if ((op & 0xF0C0) == 0xC0C0)
        {
            row = AluRow.R7;                                        // MULU/MULS
        }

        if ((op & 0xFF80) == 0x4880
            || ((op & 0xF118) == 0xE010 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE4C0)
        {
            row = AluRow.R8;                                        // EXT / ROXL
        }

        if ((op & 0xFF80) == 0x4800
            || ((op & 0xF130) == 0x8100 && (op & 0x00C0) != 0x00C0)
            || ((op & 0xF118) == 0xE118 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE7C0)
        {
            row = AluRow.R9;                                        // NBCD / SBCD / ROL
        }

        if ((op & 0xFF00) == 0x4000
            || ((op & 0xF130) == 0x9100 && (op & 0x00C0) != 0x00C0)
            || ((op & 0xF118) == 0xE018 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE6C0)
        {
            row = AluRow.R10;                                       // NEGX / SUBX / ROXR
        }

        if ((op & 0xFF00) == 0x4600
            || ((op & 0xF118) == 0xE110 && (op & 0x00C0) != 0x00C0)
            || (op & 0xF7C0) == 0xE5C0)
        {
            row = AluRow.R11;                                       // NOT / ROXL
        }

        if ((op & 0xF130) == 0xD100 && (op & 0x00C0) != 0x00C0)
        {
            row = AluRow.R12;                                       // ADDX
        }

        if ((op & 0xF180) == 0x0100
            || (op & 0xFF80) == 0x0800
            || (op & 0xFF00) == 0x0A00
            || ((op & 0xF100) == 0xB100 && (op & 0x00C0) != 0x00C0 && (op & 0x0038) != 0x0008))
        {
            row = AluRow.R13;                                       // BTST / BCHG / BCLR / EOR
        }

        if ((op & 0xFF00) == 0x0000
            || (op & 0xF180) == 0x0180
            || (op & 0xFF80) == 0x0880
            || ((op & 0xF000) == 0x8000 && (op & 0x00C0) != 0x00C0 && (op & 0x0130) != 0x0100))
        {
            row = AluRow.R14;                                       // ORI / BSET / BCLR / OR
        }

        if ((op & 0xFF00) == 0x4A00 || (op & 0xF0C0) == 0x50C0)
        {
            row = AluRow.R15;                                       // CLR / NEG / NOT / Scc
        }

        return row;
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 0's long immediates, whose operand block is the two program reads `o#l1`/`o#w1`
    /// Line 0's <b>long immediates</b> — `ori`/`andi`/`eori`/`addi`/`subi`/`cmpi` in size 2, whose
    /// operand block is the two program reads `o#l1`/`o#w1` and whose destination is the `mode.reg`
    /// field. Not the bit operations (`0x08xx` static, `0x01xx` with a register bit number), not
    /// `MOVEP`, and not the to-CCR/to-SR forms (`mode 7, reg 4`), which are their own block — and not
    /// the byte and word sizes, which still measure by shape.
    /// </summary>
    internal static bool IsScriptedImmediateLong(ushort op)
    {
        int line = op >> 12;
        int size = (op >> 6) & 0x3;
        int operation = (op >> 9) & 0x7;
        int mode = (op >> 3) & 0x7;
        int reg = op & 0x7;

        // line 0, long, and bit 8 clear: 0x01xx is the register bit-operation block, 0x08xx the static
        // one (whose mnemonic field reads 4), and MOVEP lives in 0x0108-0x010F
        if (line != 0x0 || size != 2 || (op & 0x0100) != 0 || operation is 4 or 7)
        {
            return false;
        }

        return mode != 7 || reg != 4;                      // (mode 7, reg 4) is to-CCR / to-SR
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MOVEP`'s four byte accesses, which no state of the table can carry
    /// Line 0's <b>MOVEP</b> — mode 001 with bit 8 set: an address register in bits 2-0 and the form
    /// in bits 7-6, so the opcode's own size field is part of the form and a word form reads as size 0.
    /// The block sits inside the bit operations' space (`mode = 1`, which no bit operation may use),
    /// and it is the one encoding of the line whose operand is four byte accesses.
    /// </summary>
    internal static bool IsScriptedMovep(ushort op) =>
        (op >> 12) == 0x0 && (op & 0x0100) != 0 && ((op >> 3) & 0x7) == 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `BTST`/`BCHG`/`BCLR`/`BSET`, whose per-turn states are the script's
    /// Line 0's <b>bit operations</b> — `BTST`/`BCHG`/`BCLR`/`BSET`, bit 8 selecting where the bit
    /// number lives (a data register's value, or the static form's extension word). Not `MOVEP`,
    /// which shares the block's bit 8 with `mode = 1` and stays a handler, and not the immediates,
    /// whose mnemonic field is 0-3 with bit 8 clear.
    /// </summary>
    internal static bool IsScriptedBitOperation(ushort op)
    {
        if ((op >> 12) != 0x0)
        {
            return false;
        }

        return (op & 0x0100) != 0 ? ((op >> 3) & 0x7) != 1 : (op & 0x0F00) == 0x0800;
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line E's eight shifts and rotates, one state per turn (`srrw3`/`srrl3`)
    /// Line E's <b>shifts and rotates</b> — every kind, every size, and both count homes. The family's
    /// clocks are the run's states (`srrw3`/`srrl3`, one per turn), so nothing is left to the table.
    /// </summary>
    internal static bool IsScriptedShift(ushort op) => (op >> 12) == 0xE;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 5's `addq.l`/`subq.l`, a value in the opcode and no extension word
    /// Line 5's <b>long quicks</b> — `addq.l`/`subq.l`, a value in the opcode's own field and no
    /// extension word. Size 3 on line 5 is `Scc`/`DBcc`, which is a different family with its own
    /// leading charge.
    /// </summary>
    internal static bool IsScriptedQuickLong(ushort op) =>
        (op >> 12) == 0x5 && ((op >> 6) & 0x3) == 2;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// The two-operand families in <b>size 1</b> — `or/and/eor/add/sub .w` in both directions plus
    /// `ADDA`/`SUBA`/`CMPA` — and the two line-level families that share their tails, line 0's word
    /// immediates and line 5's word quicks (see <see cref="IsScriptedImmediateWord"/> and
    /// <see cref="IsScriptedQuickWord"/>).
    /// </summary>
    /// <remarks>
    /// The opmode field is <b>not</b> the long forms' one: it carries the size bits, so the word forms
    /// are opmode 1 (`&lt;ea&gt;,Dn`), 3 (`&lt;ea&gt;,An`) and 5 (`Dn,&lt;ea&gt;`), and opmode 7 is the
    /// long address-register form. Three neighbours hide inside those opmodes and each is another
    /// instruction: <c>DIVU</c> (line 8 opmode 3), <c>MULU</c> (line C opmode 3), <c>DIVS</c>/
    /// <c>MULS</c> (opmode 7) and <c>CMPM.w</c> (line B opmode 5 with mode 1, because <c>CMPM</c>'s size
    /// field is two bits wide). `An` direct is a source only for ADD/SUB/CMP.
    /// </remarks>
    internal static bool IsScriptedAluWord(ushort op)
    {
        int line = op >> 12;
        int opmode = (op >> 6) & 0x7;
        int mode = (op >> 3) & 0x7;

        if (line is not (0x8 or 0x9 or 0xB or 0xC or 0xD))
        {
            return false;
        }

        // Three more neighbours, all of them in opmode 5 with mode 0 and all of them already green:
        // `EXG Dn,Dn` shares line C's, `ADDX.w`/`SUBX.w` share lines D's and 9's, and `CMPM.w` (whose
        // size field is two bits wide) shares line B's
        if ((op & 0xF1F8) is 0xC140 or 0xC148 or 0xC188 || (op & 0xF130) is 0xD100 or 0x9100)
        {
            return false;
        }

        if (opmode == 3 || opmode == 7)
        {
            return opmode == 3 && line is 0x9 or 0xB or 0xD;    // ADDA.w/SUBA.w/CMPA.w; 8 and C are DIVU/MULU
        }

        if (opmode == 5)
        {
            return (op & 0xF138) != 0xB108 && mode != 1;        // CMPM.w shares EOR's opmode
        }

        return opmode == 1 && (mode != 1 || line is 0x9 or 0xB or 0xD);
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 0's to-`CCR`/to-`SR` immediates, which are their own block
    /// Line 0's <b>immediate to CCR / to SR</b> — `0x003C` (ORI), `0x023C` (ANDI) and `0x0A3C`
    /// (EORI), plus their `…7C` to-SR forms: the immediate EA class (mode 7, register 4), bit 8 clear,
    /// the encoding's size field 0 or 1, and the operation in bits 11-9 one of ORI/ANDI/EORI. Line 4's
    /// `0x44xx`/`0x46xx` status moves are other families with their own scripts. The term is the
    /// line's first dispatch test: without it, bit 8 read as "a bit operation" sent `ORI #imm,CCR`
    /// down the static bit-op path, where operation 4 means nothing and the flags were left standing.
    /// </summary>
    internal static bool IsImmediateToStatus(ushort op) =>
        (op >> 12) == 0x0 && (op & 0x0100) == 0 && ((op >> 3) & 0x7) == 7 && (op & 0x7) == 4
        && ((op >> 6) & 0x3) <= 1 && ((op >> 9) & 0x7) is 0 or 1 or 5;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 0's word immediates, `o#w1` then the destination's word tail
    /// Line 0's <b>word immediates</b> — `ori`/`andi`/`eori`/`addi`/`subi`/`cmpi` in size 1: `o#w1`
    /// then the destination's word tail. Same exclusions as the long forms (the bit operations, and the
    /// to-CCR/to-SR block, which is `mode 7, reg 4` and its own script).
    /// </summary>
    internal static bool IsScriptedImmediateWord(ushort op)
    {
        if ((op >> 12) != 0x0 || ((op >> 6) & 0x3) != 1 || (op & 0x0100) != 0)
        {
            return false;
        }

        if (((op >> 9) & 0x7) is 4 or 7 || ((op >> 3) & 0x7) == 1)
        {
            return false;                                        // the bit operations, and `An` direct
        }

        return (op & 0x00FF) is not (0x3C or 0x7C);              // to CCR / to SR
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 5's `addq.w`/`subq.w`
    /// Line 5's <b>word quicks</b> — `addq.w`/`subq.w`, the value in the opcode and no extension word.
    /// Size 3 on line 5 is `Scc`/`DBcc`, which is another family with a leading charge.
    /// </summary>
    internal static bool IsScriptedQuickWord(ushort op) =>
        (op >> 12) == 0x5 && ((op >> 6) & 0x3) == 1;

    // ---- the boundary's answer: which entry a word takes ------------------------------------------
    //
    // The dispatch's chain was written in `M68000.Instructions.cs`: the `A0`/`A1` selection, the three
    // word-form tests and a `switch (op >> 12)`. Every one of those is an opcode-mask decision, and the
    // map's rule (`design/cpu-silicon.md` §1) puts them here — a member that answers *which* state or
    // entry runs is the decode's. `DispatchInstruction` is now one switch over this answer and keeps
    // its `Claim` strings, which are the golden's handler column (#201).

    /// <summary>
    /// The boundary's entry: the sequence of states a word takes at an instruction boundary. `Trap` is
    /// `A0`'s answer (no `A1` term claims the word, so the part raises its own exception before any
    /// family state runs); the three word forms are the script blocks that stand ahead of the line
    /// handlers because a word form's opmode carries the size bits; the rest are one member per line,
    /// `MOVE`'s three lines being three members because their size is the line (1 = `.b`, 2 = `.l`,
    /// 3 = `.w`).
    /// </summary>
    internal enum Entry
    {
        /// <summary>`A0`: the decode raises the part's own exception; no family state runs.</summary>
        Trap,
        AluWord,
        ImmediateWord,
        QuickWord,
        Line0,
        MoveByte,
        MoveLong,
        MoveWord,
        Line4,
        Line5,
        Line6,
        /// <summary>Line 7 is `MOVEQ` whole — the family is its own script.</summary>
        MoveQuick,
        Line8,
        Line9,
        LineB,
        LineC,
        LineD,
        /// <summary>Line E is the shifts and nothing else.</summary>
        Shift,
    }

    /// <summary>
    /// "selected among {next-address field, A1, A2, A3} with two overriding exception addresses A0 and A0S" (§6.1).
    /// **Which entry the word takes at a boundary** — the microcode address selector's answer for an
    /// instruction word, in the order the part tests it: `A0` first (an encoding no `A1` term claims is
    /// not an instruction, and the three word-form scripts are scripts, so a word with no class is no
    /// script's word), then the word forms, then the line.
    /// </summary>
    internal static Entry EntryOf(ushort op)
    {
        if (Ioc(op)) return Entry.Trap;
        if (IsScriptedAluWord(op)) return Entry.AluWord;
        if (IsScriptedImmediateWord(op)) return Entry.ImmediateWord;
        if (IsScriptedQuickWord(op)) return Entry.QuickWord;

        return Line(op) switch
        {
            0x0 => Entry.Line0,
            0x1 => Entry.MoveByte,
            0x2 => Entry.MoveLong,
            0x3 => Entry.MoveWord,
            0x4 => Entry.Line4,
            0x5 => Entry.Line5,
            0x6 => Entry.Line6,
            0x7 => Entry.MoveQuick,
            0x8 => Entry.Line8,
            0x9 => Entry.Line9,
            0xB => Entry.LineB,
            0xC => Entry.LineC,
            0xD => Entry.LineD,
            0xE => Entry.Shift,
            // $A and $F are not handlers and never reach here: the decode answers `Illegal` for both,
            // so `Ioc` above has already taken the word to the trap
            _ => Entry.Trap,
        };
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `BSR`, `JMP`, `JSR` and `UNLK` — the control transfers with scripts in this file
    /// The <b>control transfers</b> — `BSR` (line 6's condition field 1, not the conditional branches),
    /// `JMP` and `JSR` (line 4's two opcode ranges) and `UNLK`. Their scripts are in this file;
    /// `M68000.Timing.cs` charges nothing for them.
    /// </summary>
    internal static bool IsScriptedBranch(ushort op) => (op >> 12) == 0x6 && ((op >> 8) & 0xF) == 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 6's conditional branches, the byte form and the word form being two listings
    /// Line 6's <b>conditional branches</b> — every condition but 1, which is `BSR`'s. The byte form
    /// and the word form are two listings (`bbci1`… against `bbcw1`…), and the family is the one place
    /// the opcode's own low byte is an operand, so a `Bcc.b` is the whole line's shape with no
    /// extension word.
    /// </summary>
    internal static bool IsScriptedConditionalBranch(ushort op) => (op >> 12) == 0x6 && ((op >> 8) & 0xF) != 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `JMP`'s two opcode ranges — a script in this file, and no charge in the shape table
    /// </summary>
    internal static bool IsScriptedJump(ushort op) => (op & 0xFFC0) is 0x4EC0 or 0x4ED0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `JSR`, whose return-address push is `jsaw2`/`jsaw3`
    /// </summary>
    internal static bool IsScriptedJsr(ushort op) => (op & 0xFFC0) == 0x4E80;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `UNLK`, the frame's teardown
    /// </summary>
    internal static bool IsScriptedUnlink(ushort op) => (op & 0xFFF8) == 0x4E58;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `RTS`, whose four reads are its clocks
    /// `RTS` — the one return that takes its address off the stack (`rts1`…`rts3` and the pair). Its
    /// clocks are its four reads: the address's two words and the target's pair.
    /// </summary>
    internal static bool IsScriptedReturn(ushort op) => op == 0x4E75;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `RTE` and `RTR`, one method serving both because they share all four states
    /// `RTE` and `RTR` — the returns that pop a status word first. MAME's `rte_df` and `rtr_df` share
    /// all four of their states (`rtr1`…`rtr4`) and the tail `jmal2`, so one method serves both and
    /// names the four once.
    /// </summary>
    internal static bool IsScriptedReturnFromInterrupt(ushort op) => op is 0x4E73 or 0x4E77;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `LINK`, `link1`…`link4` plus the stack pointer's own write
    /// `LINK An,#d` — `link1`…`link4` + `mmiw2`, the state that publishes the stack pointer.
    /// </summary>
    internal static bool IsScriptedLink(ushort op) => (op & 0xFFF8) == 0x4E50;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MOVE An,USP` and `MOVE USP,An`, the hidden stack pointer's two directions
    /// `MOVE An,USP` (`lusp1` + `leaa2`) and `MOVE USP,An` (`susp1` + `extr2`).
    /// </summary>
    internal static bool IsScriptedUserStackMove(ushort op) => (op & 0xFFF0) == 0x4E60;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `STOP #sr`, the two states the machine stops inside
    /// `STOP #sr` — `stop1` + `aaa01`, the two states the machine stops inside.
    /// </summary>
    internal static bool IsScriptedStop(ushort op) => op == 0x4E72;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `TRAPV` and the exception entry's own states
    /// `TRAPV` — `trpv1`…`trpv3`, then the exception entry's own states.
    /// </summary>
    internal static bool IsScriptedTrapOnOverflow(ushort op) => op == 0x4E76;

    /// <summary>
    /// "raises exception 32+n by software: a deliberate, chosen exception" (§5.5).
    /// `TRAP #n` — `0x4E40`–`0x4E4F`, sixteen words. Not a script: the instruction *is* its exception
    /// entry, and the vector is `n + 32` (<see cref="Vector"/>). A dispatch decision, kept here because
    /// the block sits one mask away from `STOP` (`0x4E72`) and `RESET` (`0x4E70`) — `M68000.Timing.cs`'s
    /// row still uses `0xFFC0` and names both as words it swallows, which is why the core's own test is
    /// the narrower `0xFFF0`.
    /// </summary>
    internal static bool IsTrap(ushort op) => (op & 0xFFF0) == 0x4E40;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 5's `DBcc`, whose clocks lead (`dbcc1`'s 2 before anything is read)
    /// Line 5's `DBcc` — size 3 with mode 1, which is the only encoding of that block in the line
    /// (`Scc` has every mode but 1). Its clocks lead: `dbcc1`'s 2 before anything is read.
    /// </summary>
    internal static bool IsScriptedDecrementBranch(ushort op) =>
        (op >> 12) == 0x5 && ((op >> 6) & 0x3) == 3 && ((op >> 3) & 0x7) == 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `SWAP`, the exchange and its two flag halves
    /// `SWAP Dn` — `swap1`/`swap2`: the exchange and its two flag halves.
    /// </summary>
    internal static bool IsScriptedSwap(ushort op) => (op & 0xFFF8) == 0x4840;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `EXT.L`, `extr1`/`extr2`
    /// `EXT.L Dn` — `extr1`/`extr2`. `EXT.W` is the word block's `nnrw1`/`roaw2`.
    /// </summary>
    internal static bool IsScriptedExtendLong(ushort op) => (op & 0xFFF8) == 0x48C0;

    /// <summary>
    /// "sign-extends the low byte into the word, or the low word into the long, of the same register" (§5.2).
    /// `EXT.W Dn` — `0x4880`–`0x4887`, the mode-0 form of the `0x48xx` block that `MOVEM`'s store
    /// shares: only a register-direct destination is the extension, which is the whole reason the word
    /// test is `MOVEM`'s mask with the mode field clear. Not a script — it is the word block's register
    /// tail (`nnrw1`/`roaw2`), the table's shape row charging it.
    /// </summary>
    internal static bool IsExtendWord(ushort op) => (op & 0xFFF8) == 0x4880;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MOVEQ` — line 7 is the family and nothing else
    /// `MOVEQ` — line 7 is the family and nothing else.
    /// </summary>
    internal static bool IsScriptedMoveQuick(ushort op) => (op >> 12) == 0x7;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line C's three `EXG` encodings
    /// Line C's <b>EXG</b> — the three encodings `1100 xxx 1 01000|01001|10001 yyy`: bits 7-3 are the
    /// form and the two register fields are the operands. No other instruction of the line has bit 8
    /// set with those bits 7-3, which is why the mask is the decode table's own.
    /// </summary>
    internal static bool IsScriptedExchange(ushort op) => (op & 0xF1F8) is 0xC140 or 0xC148 or 0xC188;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// <b>MOVE</b> in size 1 and 2, and <b>MOVEA</b> (which is the same instruction with destination
    /// mode 1). Lines 3 and 2 carry nothing else, so the test is the line; size 0 (line 1) stays
    /// measured by shape.
    /// </summary>
    /// <remarks>
    /// The family's whole difficulty is that its destination tail is <em>not</em> the ALU families'
    /// tail for the same effective address: a MOVE writes and then issues its closing read, where
    /// `morw1`/`morl1` fetch first, so the read's position inside the instruction is per destination
    /// class and set by the script. The source block is the ALU families' own, unchanged
    /// (<see cref="ReadWordSourceAsync"/>, <see cref="ReadLongSourceAsync"/>).
    /// </remarks>
    internal static bool IsScriptedMove(ushort op) => (op >> 12) is 0x2 or 0x3;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `CMPM`'s three sizes, whose opmodes it shares with EOR and the word ALU
    /// <b>CMPM</b> — <c>cmpm.b/.w/.l (Ay)+,(Ax)+</c>, line B opmode 5 with the source mode 1. The
    /// size field is two bits wide (a byte form of a line-B instruction is size 0, but MAME's
    /// <c>cmpm</c> block is one block for 0 and 1), so the long form lands on <c>EOR</c>'s opmode and
    /// the word form on the word ALU's: the exclusion in <see cref="IsScriptedAluLong"/> and
    /// <see cref="IsScriptedAluWord"/> is this family, and size 3 (<c>CMPM</c> takes no size 3) stays
    /// out of the script.
    /// </summary>
    internal static bool IsScriptedCmpm(ushort op) =>
        (op & 0xF138) == 0xB108 && ((op >> 6) & 0x3) != 3;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `EOR Dn,<ea>` — line B below size 3 with bit 8 set
    /// <b>EOR Dn,&lt;ea&gt;</b> — line B with bit 8 set below size 3. Bit 8 is the line's own split: at
    /// size 3 it is <c>CMPA</c>'s long extent, and below it, it turns `CMP <ea>,Dn` into `EOR Dn,<ea>`.
    /// The destination is the effective address and the source the data register, which is the reverse
    /// of `CMP`'s operand order — the one thing a handler that read the bit as a "long" flag got wrong.
    /// </summary>
    internal static bool IsEorToMemory(ushort op) =>
        (op >> 12) == 0xB && (op & 0x0100) != 0 && ((op >> 6) & 0x3) != 3;

    /// <summary>
    /// "illegal; only MOVE <ea>,CCR exists here" (§12).
    /// <b>MOVE from CCR</b> — the <c>0x42xx</c> block at operand size 11, i.e. `0x42C0`–`0x42FF`: a
    /// 68010 instruction, so on this part the word is *not an instruction* and the term is a
    /// recognition of an illegal encoding, not a script. EmuTOS's own processor probe
    /// (<c>bios/processor.S</c>) relies on it trapping; with the probe succeeding, <c>_mcpu</c> came
    /// back non-zero, <c>_longframe</c> was set and the first BIOS trap read arg two bytes high.
    /// </summary>
    internal static bool IsMoveFromCcr(ushort op) => (op & 0xFF00) == 0x4200 && ((op >> 6) & 0x3) == 0x3;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the three status moves (`0x40C0`, `0x44C0`, `0x46C0`), one block each
    /// The three status moves: <c>move.w sr,&lt;ea&gt;</c> (<c>0x40C0</c>), <c>move.w &lt;ea&gt;,ccr</c>
    /// (<c>0x44C0</c>) and <c>move.w &lt;ea&gt;,sr</c> (<c>0x46C0</c>) — one block each, every mode and
    /// register inside it. <c>0x42C0</c> (<c>MOVE from CCR</c>) is <b>not</b> here: it is 68010+ and
    /// traps as an illegal instruction, which is what EmuTOS's CPU probe reads.
    /// </summary>
    internal static bool IsScriptedMoveToStatus(ushort op) =>
        (op & 0xFFC0) is 0x40C0 or 0x44C0 or 0x46C0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `NOT`/`CLR`/`NEG`/`NEGX`/`TST` — one RMW block per size
    /// The five families over one size field: <b>NOT</b>, <b>CLR</b>, <b>NEG</b>, <b>NEGX</b> and
    /// <b>TST</b> — one RMW block per size, so one predicate per size. Everything the size field excludes
    /// from these five operation fields is another instruction and stays where it is: `MOVE from SR`
    /// (<c>0x40C0</c>), `MOVE from CCR` (<c>0x42C0</c>), `MOVE to CCR` (<c>0x44C0</c>), `MOVE to SR`
    /// (<c>0x46C0</c>), `TAS` (<c>0x4AC0</c>) — all size 3 — and `MOVEM`/`LEA`/`CHK`, which are size 3 as
    /// well. `An` direct is not an alterable EA, and the corpus carries no PC-relative or immediate shape
    /// for these five (`0x4AFC` is `ILLEGAL`).
    /// </summary>
    internal static bool IsScriptedSingleOperand(ushort op, int size)
    {
        if ((op >> 12) != 0x4 || ((op >> 6) & 0x3) != size)
        {
            return false;
        }

        int operation = (op >> 8) & 0xF;
        int mode = (op >> 3) & 0x7;
        int reg = op & 0x7;

        if (mode == 1 || (mode == 7 && reg > 1))
        {
            return false;
        }

        // the operation field is bits 11-8 (four bits: the five families are 0x0 NEGX, 0x2 CLR, 0x4 NEG,
        // 0x6 NOT, 0xA TST). Reading it as bits 11-9 makes 0x4180 — `CHK` — look like NEGX.l, and that
        // costs CHK 896 records: 0x4180 is 0100 0001 10 mmm rrr, so its "size" field really is 10
        return operation is 0x0 or 0x2 or 0x4 or 0x6 or 0xA;
    }

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the single-operand block at size 2
    /// </summary>
    internal static bool IsScriptedSingleOperandLong(ushort op) => IsScriptedSingleOperand(op, 2);

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the single-operand block at size 1
    /// </summary>
    internal static bool IsScriptedSingleOperandWord(ushort op) => IsScriptedSingleOperand(op, 1);

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the single-operand block at size 0
    /// </summary>
    internal static bool IsScriptedSingleOperandByte(ushort op) => IsScriptedSingleOperand(op, 0);

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the long `ADDX`/`SUBX` (`asxl`/`rorl`), not the ALU tails
    /// The long <c>ADDX</c>/<c>SUBX</c>: opmode 2 (<c>&lt;ea&gt;,Dn</c>) and opmode 6
    /// (<c>Dn,&lt;ea&gt;</c>) on lines 9 and D with the size field at 2. Those are the two opmodes the
    /// two-operand longs use, so <see cref="IsScriptedAluLong"/> already answers 0 clocks for them —
    /// this predicate is the one that says <em>why</em>: they are the <c>asxl</c>/<c>rorl</c> block,
    /// not the ALU tails. A byte or a word is not here: those are still measured by shape.
    /// </summary>
    internal static bool IsScriptedExchangeLong(ushort op) =>
        ((op & 0xF130) is 0x9100 or 0xD100) && ((op >> 6) & 0x3) == 2;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// the byte and word `ADDX`/`SUBX`, whose predecrement commit lands before the read
    /// The byte and word <c>ADDX</c>/<c>SUBX</c> — the same <c>$D100</c>/<c>$9100</c> term as
    /// <see cref="IsScriptedExchangeLong"/>, at the size field 0 and 1. Size 3 is <c>ADDA</c>/
    /// <c>SUBA</c> and is not the family; the two sizes share one listing block (`asxw*`), whose
    /// predecrement commit lands <em>before</em> the read where the long form's lands after it — which
    /// is why the two are separate terms and not one predicate with a size argument.
    /// </summary>
    internal static bool IsScriptedExchangeArithmetic(ushort op) =>
        ((op & 0xF130) is 0x9100 or 0xD100) && ((op >> 6) & 0x3) is 0 or 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MULU`/`MULS`, whose loop states are `mulr1`…`mulm6`
    /// MULU (bit 8 clear) and MULS — line C, opmode 3.
    /// </summary>
    internal static bool IsScriptedMultiply(ushort op) => (op & 0xF1C0) is 0xC0C0 or 0xC1C0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `DIVU`/`DIVS`, whose loop states are `dvur1`…`dvum0`
    /// DIVU (bit 8 clear) and DIVS — line 8, opmode 3.
    /// </summary>
    internal static bool IsScriptedDivide(ushort op) => (op & 0xF1C0) is 0x80C0 or 0x81C0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `CHK`, whose trap path is the exception entry's own states
    /// CHK — line 4, bits 8-6 = 110 (LEA's 111 is a different family).
    /// </summary>
    internal static bool IsScriptedChk(ushort op) => (op & 0xF1C0) == 0x4180;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MOVEM`'s store and load forms, whose clocks are its bus cycles
    /// The <b>MOVEM</b> family — line 4's store forms and line C's load forms, both sizes and every
    /// addressing class. Its clocks are its bus cycles: the ROM's footers read "10 bus accesses, 0
    /// idle states" on every class but the indexed one's own 2, which is `stmx2`/`ldmx1` below — so
    /// <c>M68000.Timing.cs</c> charges nothing for the family.
    /// </summary>
    internal static bool IsScriptedMovem(ushort op) => (op & 0xFF80) is 0x4880 or 0x4C80;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `MOVEM`'s store direction, the mode field excluding `EXT.W`
    /// `MOVEM`'s **store** direction — registers → memory, line 4's `0x48xx` block; the mirror
    /// (`0x4Cxx`, line C) is the load and needs no term. The store's test carries the mode field
    /// (`bits 5-3` non-zero) because the block's mode-0 words are `EXT.W`, another instruction: a
    /// `MOVEM` that read the direction bit alone would walk its register list over an extension word.
    /// </summary>
    internal static bool IsScriptedMovemStore(ushort op) =>
        (op & 0xFF80) == 0x4880 && (op & 0x0038) >= 0x10;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// line 5's `Scc` — every mode but 1, which is `DBcc`'s
    /// Line 5's <b>Scc</b> — every mode but 1, which is `DBcc`'s.
    /// </summary>
    internal static bool IsScriptedScc(ushort op) =>
        (op >> 12) == 0x5 && (op & 0x00C0) == 0x00C0 && ((op >> 3) & 0x7) != 1;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `TAS`, the encoding `TST` leaves empty
    /// <b>TAS</b>, `0100 1010 11 <ea>` — the encoding `TST` leaves empty (its size field is 3), and
    /// the modes 2-7 it shares with it.
    /// </summary>
    internal static bool IsScriptedTas(ushort op) => (op & 0xFFC0) == 0x4AC0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `NBCD`, the negate form of the packed-decimal box
    /// <b>NBCD</b>, `0100 1000 00 <ea>` — the negate form: `0 − operand − X` in packed BCD.
    /// </summary>
    internal static bool IsScriptedBcdNegate(ushort op) => (op & 0xFFC0) == 0x4800;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `ABCD` and `SBCD`, bit 3 selecting the register or predecrement form
    /// <b>ABCD</b> (`0xC100`) and <b>SBCD</b> (`0x8100`): bits 11-8 and 7-4 fix the family, bit 3 the
    /// form — two data registers when clear, `-(Ay),-(Ax)` when set.
    /// </summary>
    internal static bool IsScriptedBcdArithmetic(ushort op) =>
        (op & 0xF1F0) is 0xC100 or 0x8100;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `LEA`'s seven terms, computed and not read
    /// <b>LEA</b>, line 4's opmode 111 (`0100 <An> 111 <ea>`): the register is `(op &gt;&gt; 9) &amp; 7` and
    /// the legal classes are `(An)`, `(d16,An)`, `(d8,An,Xn)` and mode 7's five. Mask `0xF1C0` — the
    /// line and the opmode together, so it cannot claim another line's `111` group.
    /// </summary>
    internal static bool IsScriptedLea(ushort op) => (op & 0xF1C0) == 0x41C0;

    /// <summary>
    /// "the familiar instruction timings are not tabulated anywhere — they are the lengths of the microutines" (§6.1).
    /// `PEA`, `SWAP`'s encoding left alone
    /// <b>PEA</b>, `0100 1000 01 <ea>` — the encoding `SWAP` leaves (mode 0) and the four modes it
    /// shares with it are the ones the part does not decode (below).
    /// </summary>
    internal static bool IsScriptedPea(ushort op) => (op & 0xFFC0) == 0x4840;

        /// <summary>
        /// "exists for every opcode" (§7).
        /// The family aggregate, composed from the seventy-eight predicates and never a second table: `decode-golden` asserts it agrees with `A1` on all 65 536 words, so the two cannot drift apart.
        /// The family aggregate, composed from the 78 predicates below and never a second table (§89).
        /// `decode-golden` asserts it agrees with `A1` on all 65 536 words, so the predicates and the
        /// entry points cannot drift apart.
        /// </summary>
        public static Family FamilyOf(ushort opcode)
        {
            if (Abcd(opcode, out _)) return Family.Abcd;
            if (Add(opcode, out _)) return Family.Add;
            if (Adda(opcode, out _)) return Family.Adda;
            if (Addi(opcode, out _)) return Family.Addi;
            if (Addq(opcode, out _)) return Family.Addq;
            if (Addx(opcode, out _)) return Family.Addx;
            if (And(opcode, out _)) return Family.And;
            if (Andi(opcode, out _)) return Family.Andi;
            if (Asl(opcode, out _)) return Family.Asl;
            if (Asr(opcode, out _)) return Family.Asr;
            if (Bcc(opcode, out _)) return Family.Bcc;
            if (Bchg(opcode, out _)) return Family.Bchg;
            if (Bclr(opcode, out _)) return Family.Bclr;
            if (Bra(opcode, out _)) return Family.Bra;
            if (Bset(opcode, out _)) return Family.Bset;
            if (Bsr(opcode, out _)) return Family.Bsr;
            if (Btst(opcode, out _)) return Family.Btst;
            if (Chk(opcode, out _)) return Family.Chk;
            if (Clr(opcode, out _)) return Family.Clr;
            if (Cmp(opcode, out _)) return Family.Cmp;
            if (Cmpa(opcode, out _)) return Family.Cmpa;
            if (Cmpi(opcode, out _)) return Family.Cmpi;
            if (Cmpm(opcode, out _)) return Family.Cmpm;
            if (Dbcc(opcode, out _)) return Family.Dbcc;
            if (Divs(opcode, out _)) return Family.Divs;
            if (Divu(opcode, out _)) return Family.Divu;
            if (Eor(opcode, out _)) return Family.Eor;
            if (Eori(opcode, out _)) return Family.Eori;
            if (Exg(opcode, out _)) return Family.Exg;
            if (Ext(opcode, out _)) return Family.Ext;
            if (Illegal(opcode, out _)) return Family.Illegal;
            if (Jmp(opcode, out _)) return Family.Jmp;
            if (Jsr(opcode, out _)) return Family.Jsr;
            if (Lea(opcode, out _)) return Family.Lea;
            if (Link(opcode, out _)) return Family.Link;
            if (Lsl(opcode, out _)) return Family.Lsl;
            if (Lsr(opcode, out _)) return Family.Lsr;
            if (Move(opcode, out _)) return Family.Move;
            if (Movea(opcode, out _)) return Family.Movea;
            if (MoveFromSr(opcode, out _)) return Family.MoveFromSr;
            if (Movem(opcode, out _)) return Family.Movem;
            if (Movep(opcode, out _)) return Family.Movep;
            if (Moveq(opcode, out _)) return Family.Moveq;
            if (MoveToCcr(opcode, out _)) return Family.MoveToCcr;
            if (MoveToSr(opcode, out _)) return Family.MoveToSr;
            if (MoveUsp(opcode, out _)) return Family.MoveUsp;
            if (Muls(opcode, out _)) return Family.Muls;
            if (Mulu(opcode, out _)) return Family.Mulu;
            if (Nbcd(opcode, out _)) return Family.Nbcd;
            if (Neg(opcode, out _)) return Family.Neg;
            if (Negx(opcode, out _)) return Family.Negx;
            if (Nop(opcode, out _)) return Family.Nop;
            if (Not(opcode, out _)) return Family.Not;
            if (Or(opcode, out _)) return Family.Or;
            if (Ori(opcode, out _)) return Family.Ori;
            if (Pea(opcode, out _)) return Family.Pea;
            if (Reset(opcode, out _)) return Family.Reset;
            if (Rol(opcode, out _)) return Family.Rol;
            if (Ror(opcode, out _)) return Family.Ror;
            if (Roxl(opcode, out _)) return Family.Roxl;
            if (Roxr(opcode, out _)) return Family.Roxr;
            if (Rte(opcode, out _)) return Family.Rte;
            if (Rtr(opcode, out _)) return Family.Rtr;
            if (Rts(opcode, out _)) return Family.Rts;
            if (Sbcd(opcode, out _)) return Family.Sbcd;
            if (Scc(opcode, out _)) return Family.Scc;
            if (Stop(opcode, out _)) return Family.Stop;
            if (Sub(opcode, out _)) return Family.Sub;
            if (Suba(opcode, out _)) return Family.Suba;
            if (Subi(opcode, out _)) return Family.Subi;
            if (Subq(opcode, out _)) return Family.Subq;
            if (Subx(opcode, out _)) return Family.Subx;
            if (Swap(opcode, out _)) return Family.Swap;
            if (Tas(opcode, out _)) return Family.Tas;
            if (Trap(opcode, out _)) return Family.Trap;
            if (Trapv(opcode, out _)) return Family.Trapv;
            if (Tst(opcode, out _)) return Family.Tst;
            if (Unlk(opcode, out _)) return Family.Unlk;
            return Family.Illegal;
        }

        /// <summary>
        /// "Instructions do not say any mode; they say any data alterable mode" (§3.1).
        /// The one answer `FamilyOf` gives, compared against the family the caller asked for — the entry points' whole body, and the phrase that carries the legality table.
        /// </summary>
        static bool Only(ushort opcode, out Decoded instruction, Family family)
        {
            if (TryDecode(opcode, out instruction) && instruction.Family == family)
            {
                return true;
            }

            instruction = default;
            return false;
        }

        // ---- the manual's families, one entry point each (alphabetical, as §5 lists them) -----
        /// <summary>
        /// "adds two packed BCD bytes plus X, producing BCD" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Abcd(ushort o, out Decoded i) => Only(o, out i, Family.Abcd);
        /// <summary>
        /// "Dn + source → Dn, or Dn + memory → memory (read, add, write back)" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Add(ushort o, out Decoded i) => Only(o, out i, Family.Add);
        /// <summary>
        /// "adds to an address register; word sources sign-extend; never touches a flag" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Adda(ushort o, out Decoded i) => Only(o, out i, Family.Adda);
        /// <summary>
        /// "adds a constant to the operand and writes it back" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Addi(ushort o, out Decoded i) => Only(o, out i, Family.Addi);
        /// <summary>
        /// "adds 1–8, encoded in the opcode: the cheapest way to move a pointer" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Addq(ushort o, out Decoded i) => Only(o, out i, Family.Addq);
        /// <summary>
        /// "Dx + Dy + X: the carry-propagating add of a multi-word sum" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Addx(ushort o, out Decoded i) => Only(o, out i, Family.Addx);
        /// <summary>
        /// "bitwise AND, into Dn or back into memory" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool And(ushort o, out Decoded i) => Only(o, out i, Family.And);
        /// <summary>
        /// "bitwise AND with a constant, masking bits out" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Andi(ushort o, out Decoded i) => Only(o, out i, Family.Andi);
        /// <summary>
        /// "shifts left, zeros in at the bottom: multiply by 2" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Asl(ushort o, out Decoded i) => Only(o, out i, Family.Asl);
        /// <summary>
        /// "shifts right copying the top bit into the vacated positions: signed divide by 2" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Asr(ushort o, out Decoded i) => Only(o, out i, Family.Asr);
        /// <summary>
        /// "branches if the condition holds, otherwise continues with the next instruction" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bcc(ushort o, out Decoded i) => Only(o, out i, Family.Bcc);
        /// <summary>
        /// "tests a bit, complements it, writes the operand back" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bchg(ushort o, out Decoded i) => Only(o, out i, Family.Bchg);
        /// <summary>
        /// "tests a bit, clears it, writes back" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bclr(ushort o, out Decoded i) => Only(o, out i, Family.Bclr);
        /// <summary>
        /// "branches unconditionally" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bra(ushort o, out Decoded i) => Only(o, out i, Family.Bra);
        /// <summary>
        /// "tests a bit, sets it, writes back" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bset(ushort o, out Decoded i) => Only(o, out i, Family.Bset);
        /// <summary>
        /// "pushes the address of the next instruction, then branches: a subroutine call" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Bsr(ushort o, out Decoded i) => Only(o, out i, Family.Bsr);
        /// <summary>
        /// "tests one bit and nothing else; the only bit op that is pure read" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Btst(ushort o, out Decoded i) => Only(o, out i, Family.Btst);
        /// <summary>
        /// "raises exception 6 if Dn is negative or above the bound, and sets N to say which" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Chk(ushort o, out Decoded i) => Only(o, out i, Family.Chk);
        /// <summary>
        /// "writes zero into the operand" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Clr(ushort o, out Decoded i) => Only(o, out i, Family.Clr);
        /// <summary>
        /// "computes Dn − source and keeps only the flags: the comparison of an if" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Cmp(ushort o, out Decoded i) => Only(o, out i, Family.Cmp);
        /// <summary>
        /// "compares an address register with a sign-extended source" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Cmpa(ushort o, out Decoded i) => Only(o, out i, Family.Cmpa);
        /// <summary>
        /// "compares the operand with a constant, storing nothing" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Cmpi(ushort o, out Decoded i) => Only(o, out i, Family.Cmpi);
        /// <summary>
        /// "compares two memory operands while advancing both pointers: a string compare in one instruction" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Cmpm(ushort o, out Decoded i) => Only(o, out i, Family.Cmpm);
        /// <summary>
        /// "if the condition is true, falls through at once; otherwise decrements Dn's low word and branches back unless it reached −1: a counted loop with an early exit" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Dbcc(ushort o, out Decoded i) => Only(o, out i, Family.Dbcc);
        /// <summary>
        /// "the signed form; 120–158 clocks" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Divs(ushort o, out Decoded i) => Only(o, out i, Family.Divs);
        /// <summary>
        /// "32÷16 unsigned: quotient into the low word, remainder into the high word" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Divu(ushort o, out Decoded i) => Only(o, out i, Family.Divu);
        /// <summary>
        /// "bitwise exclusive-OR into memory; there is no EOR <ea>,Dn form" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Eor(ushort o, out Decoded i) => Only(o, out i, Family.Eor);
        /// <summary>
        /// "bitwise exclusive-OR with a constant, inverting bits" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Eori(ushort o, out Decoded i) => Only(o, out i, Family.Eori);
        /// <summary>
        /// "swaps the whole 32-bit contents of two registers" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Exg(ushort o, out Decoded i) => Only(o, out i, Family.Exg);
        /// <summary>
        /// "sign-extends the low byte into the word, or the low word into the long, of the same register" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Ext(ushort o, out Decoded i) => Only(o, out i, Family.Ext);
        /// <summary>
        /// "raises exception 4: illegal instruction" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Illegal(ushort o, out Decoded i) => Only(o, out i, Family.Illegal);
        /// <summary>
        /// "continues at the address the operand gives; pushes nothing" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Jmp(ushort o, out Decoded i) => Only(o, out i, Family.Jmp);
        /// <summary>
        /// "pushes the return address, then continues at the address the operand gives" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Jsr(ushort o, out Decoded i) => Only(o, out i, Family.Jsr);
        /// <summary>
        /// "computes the effective address and puts it in An; reads no memory" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Lea(ushort o, out Decoded i) => Only(o, out i, Family.Lea);
        /// <summary>
        /// "builds a stack frame: pushes An, makes An the frame pointer, then adds d16 to SP" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Link(ushort o, out Decoded i) => Only(o, out i, Family.Link);
        /// <summary>
        /// "shifts left, zeros in at the bottom: unsigned multiply by 2" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Lsl(ushort o, out Decoded i) => Only(o, out i, Family.Lsl);
        /// <summary>
        /// "shifts right, zeros in at the top: unsigned divide by 2" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Lsr(ushort o, out Decoded i) => Only(o, out i, Family.Lsr);
        /// <summary>
        /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Move(ushort o, out Decoded i) => Only(o, out i, Family.Move);
        /// <summary>
        /// "loads an address register; a word source is sign-extended to 32 bits" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Movea(ushort o, out Decoded i) => Only(o, out i, Family.Movea);
        /// <summary>
        /// "copies the whole status register out; not privileged" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool MoveFromSr(ushort o, out Decoded i) => Only(o, out i, Family.MoveFromSr);
        /// <summary>
        /// "copies any chosen set of registers to or from consecutive memory words or longs" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Movem(ushort o, out Decoded i) => Only(o, out i, Family.Movem);
        /// <summary>
        /// "moves 2 or 4 bytes between Dn and every second byte of memory: the 8-bit-peripheral transfer" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Movep(ushort o, out Decoded i) => Only(o, out i, Family.Movep);
        /// <summary>
        /// "loads a sign-extended 8-bit constant: the shortest way to load a small number" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Moveq(ushort o, out Decoded i) => Only(o, out i, Family.Moveq);
        /// <summary>
        /// "loads only the five condition codes, from a byte" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool MoveToCcr(ushort o, out Decoded i) => Only(o, out i, Family.MoveToCcr);
        /// <summary>
        /// "loads the whole status register: the instruction that enters and leaves supervisor mode" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool MoveToSr(ushort o, out Decoded i) => Only(o, out i, Family.MoveToSr);
        /// <summary>
        /// "reads or writes the stack pointer that is not current" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool MoveUsp(ushort o, out Decoded i) => Only(o, out i, Family.MoveUsp);
        /// <summary>
        /// "signed 16×16 → 32-bit product; 38–70 clocks, data-dependent" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Muls(ushort o, out Decoded i) => Only(o, out i, Family.Muls);
        /// <summary>
        /// "unsigned 16×16 → 32-bit product, left in Dn" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Mulu(ushort o, out Decoded i) => Only(o, out i, Family.Mulu);
        /// <summary>
        /// "negates a packed BCD byte: 0 − operand − X" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Nbcd(ushort o, out Decoded i) => Only(o, out i, Family.Nbcd);
        /// <summary>
        /// "replaces the operand with 0 − operand" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Neg(ushort o, out Decoded i) => Only(o, out i, Family.Neg);
        /// <summary>
        /// "replaces it with 0 − operand − X, for multi-word negation" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Negx(ushort o, out Decoded i) => Only(o, out i, Family.Negx);
        /// <summary>
        /// "does nothing for one instruction time: padding, timing sync" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Nop(ushort o, out Decoded i) => Only(o, out i, Family.Nop);
        /// <summary>
        /// "one's complement: every bit inverted" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Not(ushort o, out Decoded i) => Only(o, out i, Family.Not);
        /// <summary>
        /// "bitwise OR, into Dn or back into memory" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Or(ushort o, out Decoded i) => Only(o, out i, Family.Or);
        /// <summary>
        /// "bitwise OR with a constant, setting bits" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Ori(ushort o, out Decoded i) => Only(o, out i, Family.Ori);
        /// <summary>
        /// "computes the effective address and pushes it on the stack" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Pea(ushort o, out Decoded i) => Only(o, out i, Family.Pea);
        /// <summary>
        /// "pulses the RESET pin for 124 clocks to reset external devices; the CPU's own registers are untouched" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Reset(ushort o, out Decoded i) => Only(o, out i, Family.Reset);
        /// <summary>
        /// "rotates left in a ring of the operand's own size; X untouched" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Rol(ushort o, out Decoded i) => Only(o, out i, Family.Rol);
        /// <summary>
        /// "rotates right in a ring; X untouched" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Ror(ushort o, out Decoded i) => Only(o, out i, Family.Ror);
        /// <summary>
        /// "rotates left through X: the bit leaving the top enters X, the old X enters the bottom" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Roxl(ushort o, out Decoded i) => Only(o, out i, Family.Roxl);
        /// <summary>
        /// "rotates right through X" (§5.4).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Roxr(ushort o, out Decoded i) => Only(o, out i, Family.Roxr);
        /// <summary>
        /// "pops SR, then PC: return from an exception; privileged" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Rte(ushort o, out Decoded i) => Only(o, out i, Family.Rte);
        /// <summary>
        /// "pops CCR, then PC: return from a JSR that saved the flags" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Rtr(ushort o, out Decoded i) => Only(o, out i, Family.Rtr);
        /// <summary>
        /// "pops the return address into PC" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Rts(ushort o, out Decoded i) => Only(o, out i, Family.Rts);
        /// <summary>
        /// "subtracts a packed BCD byte plus X" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Sbcd(ushort o, out Decoded i) => Only(o, out i, Family.Sbcd);
        /// <summary>
        /// "writes $FF if the condition is true and $00 if not: a branch-free boolean" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Scc(ushort o, out Decoded i) => Only(o, out i, Family.Scc);
        /// <summary>
        /// "loads SR, then stops executing until an interrupt above the new mask (or level 7) arrives" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Stop(ushort o, out Decoded i) => Only(o, out i, Family.Stop);
        /// <summary>
        /// "Dn − source → Dn, or memory − Dn → memory" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Sub(ushort o, out Decoded i) => Only(o, out i, Family.Sub);
        /// <summary>
        /// "subtracts from an address register; no flags" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Suba(ushort o, out Decoded i) => Only(o, out i, Family.Suba);
        /// <summary>
        /// "subtracts a constant and writes back" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Subi(ushort o, out Decoded i) => Only(o, out i, Family.Subi);
        /// <summary>
        /// "subtracts 1–8" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Subq(ushort o, out Decoded i) => Only(o, out i, Family.Subq);
        /// <summary>
        /// "Dx − Dy − X: borrow-propagating subtract" (§5.2).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Subx(ushort o, out Decoded i) => Only(o, out i, Family.Subx);
        /// <summary>
        /// "exchanges the high and low words of Dn" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Swap(ushort o, out Decoded i) => Only(o, out i, Family.Swap);
        /// <summary>
        /// "reads the byte, sets its bit 7 and writes it back as one uninterruptible pair: test-and-set" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Tas(ushort o, out Decoded i) => Only(o, out i, Family.Tas);
        /// <summary>
        /// "raises exception 32+n by software: a deliberate, chosen exception" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Trap(ushort o, out Decoded i) => Only(o, out i, Family.Trap);
        /// <summary>
        /// "raises exception 7 if V is set, does nothing otherwise: an overflow check" (§5.5).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Trapv(ushort o, out Decoded i) => Only(o, out i, Family.Trapv);
        /// <summary>
        /// "compares the operand with zero and stores nothing: the cheapest way to set N/Z from a value" (§5.3).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Tst(ushort o, out Decoded i) => Only(o, out i, Family.Tst);
        /// <summary>
        /// "tears the frame down: SP = An, then pops An" (§5.1).
        /// Accepts a word only when the decode's family is this one: `Only` is `A1`'s term, and `decode-golden` asserts the two agree on all 65 536 words.
        /// </summary>
        public static bool Unlk(ushort o, out Decoded i) => Only(o, out i, Family.Unlk);
    }
}
