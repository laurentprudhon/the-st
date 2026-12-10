namespace TheST.Machine.Cpu;

/// <summary>
/// The instruction set. One <c>switch</c> per opcode line, the effective-address machine underneath it,
/// and a bus cycle at every access — so an instruction's cost is whichever answer instants its accesses
/// land on, never a table.
/// </summary>
public sealed partial class M68000
{
    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The size field's width in bytes — what one access moves.
    /// </summary>
    static int SizeBytes(int size) => size == 0 ? 1 : size == 1 ? 2 : 4;

    /// <summary>
    /// "32÷16 unsigned: quotient into the low word, remainder into the high word" (§5.2).
    /// The number of significant bits of a quotient — a divide's own clock counts them.
    /// </summary>
    static int BitLength(uint value) => value == 0 ? 0 : 32 - System.Numerics.BitOperations.LeadingZeroCount(value);

    SimTask ExecuteAsync(ushort op)
    {
        Emulator.ExecutingWord = op;
        Emulator.InInstruction = true;
        return DispatchInstruction(op);
    }

    SimTask DispatchInstruction(ushort op)
    {
        // The boundary's address selection (§7, `MICROCODE ADDRESS SELECTOR`): `A1` is the
        // selector's default input — the entry PLA's term for this word — and `A0` replaces it when
        // the decode raises the part's own exception, because an exception pending at a boundary
        // takes the next address before any family state runs. The source is read here, not assumed:
        // it is the first thing the sequencer decides about an instruction.
        FormatI entry = Decode.Ioc(op) ? NextByA0() : NextByA1();

        // **A word no A1 term claims is not an instruction** (#154). The part raises vector 4 at the
        // decode — `S_ILLEGAL` is a branch to the exception's first state, before any family state, so
        // an encoding whose effective-address class the operation's term list does not carry never
        // reaches a script. This core used to name such a word a family and run it (FINDINGS row 92:
        // `0x8180` `OR.l D0,A0` came back from the ALU script with nothing on the wire). The test is the
        // plane's own answer (`Decode.Ioc`, i.e. `A1`'s family is `Illegal`) and not a second class
        // table, and it stands before the three word-form tests and before the line switch because
        // those are *scripts*: a word with no class is no script's word.
        if (entry.Ty is AddressSource.A0)
        {
            Claim("trap:ioc");
            RaiseException((int)Decode.Vector(op));
            return default;      // no family state runs: the boundary takes the request
        }

        // The *word* forms of the two-operand ALU families — with line 0's word immediates and line 5's
        // word quicks, which share their tails — are one script block (M68000.Scripts.cs), and they are
        // dispatched here rather than in the line handlers: a word form's opmode field carries the size
        // bits, so `IsScriptedAluWord` is a test every one of the five line handlers would repeat, and
        // each of them is full of neighbours (DIVU, MULU, CMPM, SBCD) that share an opmode with it.
        if (Decode.IsScriptedAluWord(op)) { Claim("alu-word"); return AluWordAsync(op); }
        if (Decode.IsScriptedImmediateWord(op)) { Claim("immediate-word"); return ImmediateWordAsync(op); }
        if (Decode.IsScriptedQuickWord(op)) { Claim("quick-word"); return QuickWordAsync(op); }

        // §89's golden reads the path the word actually takes, and it is written here, by the dispatch
        // itself: the three tests above, then this line's own `case`, then whichever script the handler
        // hands the word to (each `Claim` below overwrites the line's). `Claim` is
        // `[Conditional("DEBUG")]` and the string is internal, so the Release loop and ADR 0015 §1's
        // surface are both untouched.
        Claim($"line:{op >> 12:x}");
        switch (op >> 12)
        {
            case 0x0: return Line0Async(op);
            case 0x1: return MoveAsync(op, 0);
            case 0x2: return MoveAsync(op, 2);
            case 0x3: return MoveAsync(op, 1);
            case 0x4: return Line4Async(op);
            case 0x5: return Line5Async(op);
            case 0x6: return Line6Async(op);
            // line 7 is MOVEQ whole: the family is its own script (`IsScriptedMoveQuick`)
            case 0x7: Claim("script:moveq"); return MoveQuickAsync(op);
            case 0x8: return Line8Async(op);
            case 0x9: return Line9Async(op);
            // $A and $F are not handlers: the decode answers `Illegal`, the part raises 10 and 11
            case 0xA: RaiseException((int)Decode.Vector(op)); return default;
            case 0xB: return LineBAsync(op);
            case 0xC: return LineCAsync(op);
            case 0xD: return LineDAsync(op);
            // line E is the shifts and nothing else (`IsScriptedShift`)
            case 0xE: Claim("script:shift"); return LineEAsync(op);
            default: RaiseException((int)Decode.Vector(op)); return default;
        }
    }

    // ---- effective addressing -------------------------------------------------------------
    /// <summary>
    /// "a microinstruction costs two clocks" (§6.1).
    /// True for the address classes whose block spends the machinery's idle: the predecrement's
    /// decrement (<c>pdcl1</c>) and the indexed shapes' index arithmetic (<c>aixw0</c>).
    /// </summary>
    static bool SpendsAddressIdle(int mode, int reg) => mode is 4 or 6 || (mode == 7 && reg == 3);

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The effective address, with the address machinery's idle — the block's own 2 clocks, spent
    /// before the access it serves. An instruction has **one** such idle however many of its operands
    /// predecrement or index (`ADDX -(An),-(An)` and `MOVE.w &lt;ea&gt;,-(An)` are one <c>n2</c> in both
    /// corpora), so the second operand's block asks for the address alone —
    /// <see cref="EaAddressAfterIdleAsync"/>.
    /// </summary>
    async SimTask<uint> EaAddressAsync(int mode, int reg, int size)
    {
        if (SpendsAddressIdle(mode, reg))
        {
            await ClocksAsync(2, prefetch: true);
        }

        return await EaAddressAfterIdleAsync(mode, reg, size);
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// The effective address alone: the machinery's idle is another state's (the instruction's first
    /// operand block, or a script that spends the state where the listing puts it).
    /// </summary>
    async SimTask<uint> EaAddressAfterIdleAsync(int mode, int reg, int size)
    {
        switch (mode)
        {
            case 2:
                return GetA(reg);

            case 3:
            {
                uint address = GetA(reg);
                SetA(reg, address + (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size)));
                PostIncremented(reg, address);
                return address;
            }

            case 4:
            {
                uint delta = (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size));
                uint address = GetA(reg) - delta;
                SetA(reg, address);
                return address;
            }

            case 5:
            {
                short displacement = (short)await FetchAsync();
                return GetA(reg) + (uint)displacement;
            }

            case 6:
            {
                // (d8, An, Xn): the displacement is the brief extension word's low byte, the index its
                // top bits — forgetting the index here makes every indexed operand point elsewhere
                ushort extension = await FetchAsync();
                if (_busFaulted) return 0;
                return GetA(reg) + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
            }

            case 7:
                switch (reg)
                {
                    case 0: return (uint)(short)await FetchAsync();
                    // the full 32-bit address: the bus is 24-bit and truncates at the wire, but the
                    // program counter a jump stores is the whole value the corpus hands back
                    case 1: return await FetchLongAsync();
                    case 2:
                    {
                        short displacement = (short)await FetchAsync();
                        return ConsumedAddress + (uint)displacement;
                    }

                    case 3:
                    {
                        ushort extension = await FetchAsync();
                        if (_busFaulted) return 0;
                        return ConsumedAddress + (uint)ExtensionDisplacement(extension) + IndexValue(extension);
                    }
                }

                break;
        }

        return 0;   // register-direct or immediate: no address
    }

    /// <summary>
    /// "A .W index is sign-extended before the add; an An used as index is used whole" (§3).
    /// The 8-bit displacement of an indexed effective address, sign-extended.
    /// </summary>
    static int ExtensionDisplacement(ushort extension)
    {
        int displacement = (int)(extension & 0xFF);
        return displacement >= 0x80 ? displacement - 0x100 : displacement;
    }

    /// <summary>
    /// "A .W index is sign-extended before the add; an An used as index is used whole" (§3).
    /// The brief extension word's index: a data or address register, sign-extended at `.W`.
    /// </summary>
    uint IndexValue(ushort extension)
    {
        int indexRegister = (extension >> 12) & 0x7;
        bool addressRegister = (extension & 0x8000) != 0;
        uint value = addressRegister ? GetA(indexRegister) : _d[indexRegister];
        if ((extension & 0x0800) == 0)
        {
            value = (uint)(short)(value & 0xFFFF);   // word index, sign-extended
        }

        return value;
    }

    /// <summary>
    /// "An addressing mode is a rule for computing an effective address" (§3).
    /// A source operand by mode: the register itself, or the address machinery's read.
    /// </summary>
    async SimTask<uint> ReadEaAsync(int mode, int reg, int size)
    {
        switch (mode)
        {
            case 0:
                return _d[reg] & SizeMask(size);

            case 1:
                return size == 1 ? (uint)(short)(GetA(reg) & 0xFFFF) : GetA(reg);

            case 7 when reg == 4:
                return await ReadImmediateAsync(size);
        }

        uint address = await EaAddressAsync(mode, reg, size);
        if (_busFaulted) return 0;

        if (size == 0) return await ReadByteAsync(address);
        if (size == 1) return await ReadWordAsync(address);
        return await ReadLongAsync(address);
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// The immediate: one word, or two for a long, taken out of the instruction stream.
    /// </summary>
    async SimTask<uint> ReadImmediateAsync(int size)
    {
        if (size == 2)
        {
            return await FetchLongAsync();
        }

        uint word = await FetchAsync();
        if (_busFaulted) return 0;
        return size == 0 ? (word & 0xFF) : word;
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// A store to an effective address: the destination block builds the address (spending the
    /// machinery's idle when its class has one), applies the class's own placement rules, and writes.
    /// </summary>
    async SimTask WriteEaAsync(int mode, int reg, int size, uint value) =>
        await WriteEaCoreAsync(mode, reg, size, value, afterIdle: false);

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// The same store when the instruction's **first** operand block has already spent the machinery's
    /// idle: the address is built without a second one — `MOVE.b -(An),-(An)` is one `n2`, not two.
    /// </summary>
    async SimTask WriteEaAfterIdleAsync(int mode, int reg, int size, uint value) =>
        await WriteEaCoreAsync(mode, reg, size, value, afterIdle: true);

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// The store by mode: a register, or the address's write — the body the two `WriteEa…` wrappers share.
    /// </summary>
    async SimTask WriteEaCoreAsync(int mode, int reg, int size, uint value, bool afterIdle)
    {
        switch (mode)
        {
            case 0:
            {
                uint mask = SizeMask(size);
                int shift = size == 0 ? 0 : size == 1 ? 0 : 0;
                _d[reg] = (_d[reg] & ~mask) | (value & mask);
                _ = shift;
                return;
            }

            case 1:
                SetA(reg, size == 1 ? (uint)(short)(value & 0xFFFF) : value);
                return;
        }

        // the prefetch class: a plain MOVE's trailing fetch is issued before its write. The corpus's
        // traces put it there only for a `-(An)` destination — that address's own step is where the
        // bus comes free — while `(An)`/`(An)+` and the stream-built addresses take it at the closing
        // steps or lose it to the fault
        if (PrefetchBeforeWrite && mode == 4)
        {
            await TrailingFetchAsync();
        }

        // A long store into -(An) steps down a word at a time and writes the low word first, so an
        // odd register faults on that first word with the register down 2, not 4 — while a long
        // *read* steps down 4 and faults at A − 4. The corpus measures both (FINDINGS row 44).
        bool plainMove = (_opcode >> 12) is 1 or 2 or 3;
        if (plainMove && mode == 4 && size == 2 && (GetA(reg) & 1) != 0)
        {
            uint start = GetA(reg);
            SetA(reg, start - 2);
            await WriteWordAsync(start - 2, (ushort)value);
            return;
        }

        // A plain MOVE's absolute-long destination is ADR 0009 §4's per-opcode placement: the pair is
        // consumed by one pop (the reference's MOVE_bw_AbsoluteLong), so the address costs one read
        // and the queue is left a word short — see FetchMoveAbsoluteLongAsync for the whole rule.
        bool moveAbsoluteLong = plainMove && mode == 7 && reg == 1;
        uint address = moveAbsoluteLong
            ? await FetchMoveAbsoluteLongAsync()
            : afterIdle ? await EaAddressAfterIdleAsync(mode, reg, size)
                        : await EaAddressAsync(mode, reg, size);
        if (_busFaulted) return;

        // The class's other half: a source that cost no bus cycle of its own — a register or an
        // immediate (the reference's MOVE_bw/MOVE_l_AbsoluteLong_prefetch_first states) — leaves the
        // bus free, so the word after the address is fetched *before* the store and an odd
        // destination's fault keeps it. Every other source stores first and the fault cancels it:
        // that single datum is all that separates records `33ea` (2 reads) and `33fc` (3).
        if (moveAbsoluteLong && MoveSourceNeedsNoBusCycle)
        {
            await TrailingFetchAsync();
            if (_busFaulted) return;
        }

        // An address the instruction stream built is validated where it is built: a word access to an
        // odd `(d16,An)`/`(d8,An,Xn)`/absolute destination faults there, *before* the trailing fetch,
        // which is why the corpus's traces show one fetch fewer for those destinations than for a
        // `-(An)` one (whose address comes from a register and is checked at the bus cycle).
        if (size != 0 && (address & 1) != 0 && mode is 5 or 6 or 7)
        {
            _faultAddress = address;
            _faultWrite = true;
            _faultIsFetch = false;
            _addressError = true;
            _busFaulted = true;
            return;
        }

        if (size == 0) await WriteByteAsync(address, (byte)value);
        else if (size == 1) await WriteWordAsync(address, (ushort)value);
        else await WriteLongAsync(address, value);
    }

    // ---- MOVE ------------------------------------------------------------------------------

    SimTask MoveAsync(ushort op, int size)
    {
        if (Decode.IsScriptedMove(op))
        {
            Claim("script:move");
            return MoveScriptAsync(op, size);
        }

        return MoveByteAsync(op, size);
    }

    /// <summary>
    /// "copies the source operand to the destination; memory-to-memory is allowed" (§5.1).
    /// `MOVE.B`'s body: the source, the flags MOVE leaves, and the destination class.
    /// </summary>
    async SimTask MoveByteAsync(ushort op, int size)
    {
        int sourceReg = op & 0x7;
        int sourceMode = (op >> 3) & 0x7;
        int destinationMode = (op >> 6) & 0x7;
        int destinationReg = (op >> 9) & 0x7;

        uint value = await ReadEaAsync(sourceMode, sourceReg, size);
        if (_busFaulted) return;

        // The flags are the corpus's, and they are set by the *move*, not by the store landing: a
        // destination that faults on an odd address still leaves N, Z, V and C read off the value
        // that was on its way there (the model's `move()` updates the status, then the bus cycle
        // raises the address error).
        if (destinationMode != 1)
        {
            SetLogicFlags(value, size);
        }

        // MAME's `move_bw` blocks charge the EA's own 2 clocks **per operand**, but the machinery's
        // idle is one per instruction: a source that has the state spends it, and a *second* block
        // builds its address without one. The destination block's own rule is narrower still: a
        // `-(An)` destination has **no** idle state at all (`move_bw`'s destination reuses the
        // machinery's — 281 records of MOVE.b are exactly 2 over when it spends one, and the
        // corpus's `length` carries none for `D2,-(A7)` either), while an *indexed* destination
        // spends `aixw0`'s, unless the source already spent the shared one. The word and long forms
        // are scripts and never take this path.
        bool sourceSpentTheIdle = SpendsAddressIdle(sourceMode, sourceReg);
        bool destinationReusesTheIdle =
            destinationMode == 4 || (destinationMode == 6 && sourceSpentTheIdle);

        if (destinationReusesTheIdle)
        {
            await WriteEaAfterIdleAsync(destinationMode, destinationReg, size, value);
        }
        else
        {
            await WriteEaAsync(destinationMode, destinationReg, size, value);
        }

        if (_busFaulted) return;

        // aixw1's own idle, spent after the store and before the instruction's closing read — one
        // wait with that read inside it (`prefetch: true`), which is where the closing steps put it
        if (sourceSpentTheIdle && destinationMode == 6)
        {
            await ClocksAsync(2, prefetch: true);
        }
    }

    // ---- line 0: immediate and bit operations ---------------------------------------------

    SimTask Line0Async(ushort op)
    {
        int size = FtuSize;
        int mode = FtuMode;
        int reg = FtuRegister;
        int operation = (op >> 9) & 0x7;

        if (Decode.IsImmediateToStatus(op))
            return ImmediateToCcrOrSrAsync(op, operation);

        // the long immediates are scripts (M68000.Scripts.cs): o#l1/o#w1 and #79's tails
        if (Decode.IsScriptedImmediateLong(op)) { Claim("script:immediate-long"); return ImmediateLongAsync(op); }

        // MOVEP sits in the bit-operation block's space: mode 001 (address-register direct, which no bit
        // operation can use) with bit 8 set — and it is a script now (M68000.Scripts.cs: mpiw1…mpol3),
        // its four byte accesses being the states. Its own bits 7-6 are the form, so a word form has
        // size 0 — testing size here sent every MOVEP.w memory → register into the bit-operation path,
        // where it silently did nothing.
        if (Decode.IsScriptedMovep(op)) { Claim("script:movep"); return MovepAsync(op); }

        // the bit operations: bit 8 selects the register form (BITNUM in Dn), the 0x08xx block is the
        // static form (bit number in the instruction word's bits 11-9). Reading bit 8 as "immediate"
        // sent every static form (BTST #0,D1 and friends) down the immediate-arithmetic path instead,
        // where operation 4 means nothing and the flags were left as they were. The four are scripts
        // (M68000.Scripts.cs), one method each and a fifth for `BTST Dn,#data`.
        if (Decode.IsScriptedBitOperation(op)) { Claim("script:bit-operation"); return BitOperationAsync(op); }
        return Line0ImmediateBodyAsync(size, mode, reg, operation);
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// Line 0's immediate families: the operand is read, the ALU runs, the memory form writes back.
    /// </summary>
    async SimTask Line0ImmediateBodyAsync(int size, int mode, int reg, int operation)
    {

        uint immediate = await ReadImmediateAsync(size);
        if (_busFaulted) return;

        if (mode == 0)
        {
            uint mask = SizeMask(size);
            uint old = _d[reg] & mask;
            uint result = operation switch
            {
                0 => old | immediate,          // ORI
                1 => old & immediate,          // ANDI
                2 => SubtractValue(old, immediate, size),  // SUBI
                3 => AddValue(old, immediate, size),       // ADDI
                5 => old ^ immediate,          // EORI
                _ => old,                      // CMPI
            };

            if (operation == 6)   // CMPI: a comparison, so X is untouched
            {
                SetCompareFlags(immediate, old, old - immediate, size);
                return;
            }

            _d[reg] = (_d[reg] & ~mask) | (result & mask);
            if (operation == 3) SetAddFlags(immediate, old, result, size);
            else if (operation == 2) SetSubFlags(immediate, old, result, size);
            else SetLogicFlags(result, size);

            return;
        }

        uint address = await EaAddressAsync(mode, reg, size);
        if (_busFaulted) return;

        uint current = await ReadAtAsync(address, size);
        if (_busFaulted) return;

        uint computed = operation switch
        {
            0 => current | immediate,
            1 => current & immediate,
            2 => SubtractValue(current, immediate, size),
            3 => AddValue(current, immediate, size),
            5 => current ^ immediate,
            _ => current,
        };

        if (operation == 6)   // CMPI: a comparison, so X is untouched
        {
            SetCompareFlags(immediate, current, current - immediate, size);
            return;
        }

        await WriteAtAsync(address, size, computed);
        if (_busFaulted) return;
        if (operation == 3) SetAddFlags(immediate, current, computed, size);
        else if (operation == 2) SetSubFlags(immediate, current, computed, size);
        else SetLogicFlags(computed, size);

    }

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The sum of two operands, masked to the operation's size.
    /// </summary>
    uint AddValue(uint left, uint right, int size) => (left + right) & SizeMask(size);
    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The difference of two operands, masked to the operation's size.
    /// </summary>
    uint SubtractValue(uint left, uint right, int size) => (left - right) & SizeMask(size);

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// A read by size: a byte, a word, or the two word cycles of a long.
    /// </summary>
    async SimTask<uint> ReadAtAsync(uint address, int size)
    {
        if (size == 0) return await ReadByteAsync(address);
        if (size == 1) return await ReadWordAsync(address);
        return await ReadLongAsync(address);
    }

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// A write by size — high word first for a long.
    /// </summary>
    async SimTask WriteAtAsync(uint address, int size, uint value)
    {
        if (size == 0) await WriteByteAsync(address, (byte)value);
        else if (size == 1) await WriteWordAsync(address, (ushort)value);
        else await WriteLongAsync(address, value);
    }

    /// <summary>
    /// "combines a constant with the whole status register; privileged" (§5.1).
    /// ORI / ANDI / EORI to CCR and to SR — the same three operations on the status register, with the
    /// SR forms privileged and their unused bits written back as zero.
    /// </summary>
    /// <remarks>
    /// The clocks are the script's own (ADR 0015 §5). `stiw1`…`stiw4` are four idle states of two
    /// clocks each, and the to-CCR form adds **one more** four-clock state — <c>o#w1</c>, the immediate
    /// word's own bus state, which MAME's script performs as a cycle and this core's queue answers for
    /// free. That extra 4 is the whole of the fetch-model difference this family carries, and it is why
    /// the two forms read 12 and 8 in the corpus's clock column rather than one number
    /// (<c>tests/680x0/LENGTH.md</c> §5).
    /// </remarks>
    async SimTask ImmediateToCcrOrSrAsync(ushort op, int operation)
    {
        const ushort DefinedSr = 0xA71F;

        bool toStatusRegister = Decode.Priv(op);

        // the privilege check IS the script's first state — `andi_i16u_sr` branches to
        // S_PRIVILEDGE before `o#w1`, so a user-mode record never reads the immediate word and
        // pays no bus cycle for it (1 207 + 1 301 + 1 222 records were 4 clocks over until the
        // fetch moved behind this test)
        if (await PrivilegeCheckAsync(op))
        {
            return;
        }

        int clocks = 0;                                    // the script's own time, never a field

        // o#w1 (2b9)  the immediate word's bus state — 4 clocks and no access here, because the queue
        //             already holds the word; the to-SR form's fetch below *is* a cycle, so only the
        //             CCR form charges this state                                                     4
        if (!toStatusRegister)
        {
            clocks += 4;
        }

        uint immediate = await FetchAsync();
        if (_busFaulted) return;

        // stiw1 (1cc)  m_ftu = m_sr; m_au = m_pc - 2                                                  2
        clocks += 2;
        // stiw2 (307)  alu_or8(m_ftu, m_dt)                                                           2
        clocks += 2;
        // stiw3 (320)  m_movemr = m_dbin; m_ftu = m_aluo; m_au = m_au + 2                            2
        clocks += 2;

        ushort mask = toStatusRegister ? DefinedSr : (ushort)0x00FF;
        ushort value = (ushort)(immediate & mask);

        _sr = operation switch
        {
            0 => (ushort)(_sr | value),                    // ORI
            1 => (ushort)(_sr & (value | ~mask)),          // ANDI
            _ => (ushort)(_sr ^ value),                    // EORI
        };

        _sr = (ushort)(_sr & DefinedSr);

        // stiw4       the write itself — `WriteStatusRegister` is the one home of the store              2
        clocks += 2;

        if (!toStatusRegister)
        {
            // the four status states are spent before the instruction's closing fetch, and the read the
            // closing steps issue rides inside the wait (`prefetch: true`) — the same one wait the
            // closing helper used to make, one state earlier than it could name
            await ClocksAsync(clocks, prefetch: true);
            return;
        }

        // the to-SR script's tail is the status moves' own: four 2-clock states (`stiw1`…`stiw4`) and
        // then **two** program reads at the instruction's own next word (`malw3` then the branch's
        // `mmrw3`), because a write to SR can change which stack and bus the CPU runs on.
        // `CloseInstructionAsync` would issue only the first of the two, so the tail is spent here and
        // the refill marks the flow transferred — 1 199 + 1 293 + 1 278 supervisor records were exactly
        // 4 clocks short with a single trailing fetch.
        await ClocksAsync(clocks);
        await RefillAsync(ConsumedAddress + 2);
    }

    // ---- line 4 ----------------------------------------------------------------------------

    SimTask Line4Async(ushort op)
    {
        // MOVE to SR / to CCR — the 0x46xx and 0x44xx blocks otherwise collide with NOT and NEG/CLR.
        // Scripted (M68000.Scripts.cs): both read their operand, idle 4 clocks and refill the queue;
        // MOVE from SR is the same block in the other direction (`0x40C0`, below in the line-4 cases)
        if (Decode.IsScriptedMoveToStatus(op)) { Claim("script:status-move"); return MoveToStatusAsync(op); }

        // MOVE from CCR (0x42C0–0x42FF, i.e. the whole 0x42xx block with operand size 11) is a 68010
        // instruction: on this 68000 it is not an instruction at all. Executing it was not a cosmetic
        // problem — EmuTOS's _detect_cpu probes exactly here first (bios/processor.S: MOVEW_CCR_D0,
        // commented "legal on 68010+") and only an illegal-instruction trap tells it "68000". With the
        // probe silently succeeding, _mcpu came back non-zero, _longframe was set, and every exception
        // frame afterwards carried a word the 68000 does not push: the first BIOS trap read its
        // argument two bytes high (a0 = $74CA0000 instead of $000074CA) and the ROM panicked at
        // _getmpb, about 170 frames into the boot.
        if (Decode.IsMoveFromCcr(op))
        {
            RaiseException((int)Decode.Vector(op));
            return default;      // 68010+ — the boundary takes vector 4
        }

        // scripted (M68000.Scripts.cs): NOT/CLR/NEG/NEGX/TST .l — one RMW block (nnml1 -> nnml2 ->
        // morw2, or tsml1/tsml2 for TST), which is where the table had nothing to charge: CLR.l's
        // clock column was 8 short on 1 580 records because the microcode charges two states there
        if (Decode.IsScriptedSingleOperandLong(op)) { Claim("script:single-operand-long"); return SingleOperandLongAsync(op); }

        // and the same five in .w, over the word block: adrw1/adrw2, pinw1/pinw2, pdcw1/pdcw2,
        // adsw1/adsw2, aixw*, abwl1/abll3, then nnmw1 + morw2 (TST: tsmw1 + mmrw3)
        if (Decode.IsScriptedSingleOperandWord(op)) { Claim("script:single-operand-word"); return SingleOperandWordOrByteAsync(op, 1); }

        // and in .b over the *same* block — the byte forms are the word ones with a lane and a
        // one-byte unit step (A7's step stays two). CLR reads the byte it zeroes, which is the
        // whole of the byte clock column: 4 clocks on every memory record
        if (Decode.IsScriptedSingleOperandByte(op)) { Claim("script:single-operand-byte"); return SingleOperandWordOrByteAsync(op, 0); }

        // LEA — scripted (M68000.Scripts.cs): leaa1/leaa2, lead1/lead2, leax0-leax4 and the
        // absolutes' laaw1/laal1/laal2 are the whole instruction — the address is the result, so
        // the EA block's states are its clocks and it has no `_own`. The script also traps the eight
        // encodings the part does not decode (modes 0, 1, 3, 4 and mode 7's four data registers),
        // which the EA machine ran against address 0.
        if (Decode.IsScriptedLea(op)) { Claim("script:lea"); return LeaAsync(op); }

        // CHK (bits 8-6 = 110) — scripted (M68000.Scripts.cs): `CHK <ea>,Dn` traps when a *signed* Dn
        // is outside 0 … bound, and the two subtraction states that decide it are the whole
        // instruction — chkm1/chkr1, chkr2 and chkr3 are its six clocks, chkr2 branching straight to
        // the trap is why the trap path is four. The flags left behind are the *second* comparison's —
        // N and Z from the value, V and C cleared — and its three shapes' frames were two bytes high on
        // all 410 failing records until the predecrement write path began a fetch state.
        if (Decode.IsScriptedChk(op)) { Claim("script:chk"); return CheckAsync(op); }
        return Line4BodyAsync(op);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 4: the single-operand families and the misc group, dispatched by the operation field.
    /// </summary>
    async SimTask Line4BodyAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        switch ((op >> 8) & 0xF)
        {
            case 0x0:   // NEGX / MOVE from SR
            {
                int destinationMode = (op >> 3) & 0x7;
                int destinationReg = op & 0x7;
                int sz = FtuSize;

                if (sz != 3)   // NEGX: 0 - operand - X
                {
                    uint negxAddress = destinationMode == 0 ? 0 : await EaAddressAsync(destinationMode, destinationReg, sz);
                    if (_busFaulted) return;

                    uint negxValue = destinationMode == 0
                        ? _d[destinationReg] & SizeMask(sz)
                        : await ReadAtAsync(negxAddress, sz);
                    if (_busFaulted) return;

                    uint extend = (uint)((_sr & FlagX) != 0 ? 1 : 0);
                    uint negxResult = (0 - negxValue - extend) & SizeMask(sz);

                    if (destinationMode == 0)
                    {
                        _d[destinationReg] = (_d[destinationReg] & ~SizeMask(sz)) | negxResult;
                    }
                    else
                    {
                        await WriteAtAsync(negxAddress, sz, negxResult);
                        if (_busFaulted) return;
                    }

                    // NEGX carries ADDX/SUBX's zero rule: Z is only ever cleared, so a chain of
                    // borrows reports the whole result (0 − operand − X is a subtract from zero)
                    SetExchangeFlags(true, negxValue, 0, negxResult, sz);
                    return;
                }

                if (sz == 3)   // MOVE from SR — scripted: it reads the destination, then stores
                {
                    Claim("script:status-move");
                    await MoveToStatusAsync(op);
                    return;
                }

                RaiseException((int)Decode.Vector(op));   // MOVE from CCR is 68010+
                return;
            }

            case 0x2:   // CLR
            {
                await WriteEaAsync(mode, reg, size, 0);
                if (_busFaulted) return;
                _sr = (ushort)((_sr & ~(FlagN | FlagV | FlagC)) | FlagZ);
                return;
            }

            case 0x4:   // NEG
            {
                // the operand is addressed once: addressing it again to write would re-read the
                // displacement word and move the destination
                uint negAddress = mode == 0 ? 0 : await EaAddressAsync(mode, reg, size);
                if (_busFaulted) return;

                uint value = mode == 0 ? _d[reg] & SizeMask(size) : await ReadAtAsync(negAddress, size);
                if (_busFaulted) return;

                uint result = (0 - value) & SizeMask(size);
                if (mode == 0)
                {
                    _d[reg] = (_d[reg] & ~SizeMask(size)) | result;
                }
                else
                {
                    await WriteAtAsync(negAddress, size, result);
                    if (_busFaulted) return;
                }

                SetSubFlags(value, 0, result, size);
                return;
            }

            case 0x6:   // NOT
            {
                uint notAddress = mode == 0 ? 0 : await EaAddressAsync(mode, reg, size);
                if (_busFaulted) return;

                uint value = mode == 0 ? _d[reg] & SizeMask(size) : await ReadAtAsync(notAddress, size);
                if (_busFaulted) return;

                uint result = ~value & SizeMask(size);
                if (mode == 0)
                {
                    _d[reg] = (_d[reg] & ~SizeMask(size)) | result;
                }
                else
                {
                    await WriteAtAsync(notAddress, size, result);
                    if (_busFaulted) return;
                }

                SetLogicFlags(result, size);
                return;
            }

            case 0x8:   // NBCD / SWAP / EXT / PEA
            {
                if (Decode.IsScriptedSwap(op))   // SWAP Dn — scripted (M68000.Scripts.cs): swap1/swap2
                {
                    Claim("script:swap");
                    await SwapAsync(op);
                    return;
                }

                if (Decode.IsExtendWord(op))   // EXT.W Dn
                {
                    _d[reg] = Set16L(_d[reg], (ushort)((uint)(ushort)(short)(sbyte)(_d[reg] & 0xFF)));
                    SetLogicFlags(_d[reg] & 0xFFFF, 1);
                    return;
                }

                if (Decode.IsScriptedExtendLong(op))   // EXT.L Dn — scripted: extr1/extr2
                {
                    Claim("script:ext");
                    await ExtendLongAsync(op);
                    return;
                }

                // MOVEM registers → memory is scripted (M68000.Scripts.cs): shares this block with
                // EXT, where 0x4880/0x48C0 with a mode and a register is the transfer and only its
                // mode-0 form (0x4880-0x4887/0x48C0-0x48C7) is EXT.W/EXT.L Dn. Without this the
                // instruction fell through to NBCD below, which is exactly the shape of "memset wrote
                // one zero byte per movem and walked its pointer down through the stack".
                if (Decode.IsScriptedMovemStore(op))
                {
                    Claim("script:movem");
                    await MovemStoreAsync(op);
                    return;
                }

                // PEA is a script (M68000.Scripts.cs): peaa1, pead1-pead3, peax0-peax6 and the
                // absolutes' paaw1/paaw2, paal1/paal2 — and the instruction's read lands BEFORE the
                // two stores for the effective-address classes and AFTER them for the absolutes.
                // The handler wrote first and let the closing fetch follow (exact on the clock
                // column, wrong on the bus), and it pushed address 0 for the modes the part does not
                // decode — both fixed in the method, where the class is decided.
                if (Decode.IsScriptedPea(op))
                {
                    Claim("script:pea");
                    await PeaAsync(op);
                    return;
                }

                // NBCD is a script (M68000.Scripts.cs): nbcr1/nbcr2/nbcr3 in a register, and
                // nbcm1/asbb6/morw2 in memory after the byte EA block — and its PC-relative and
                // immediate encodings, which the ROM has no script for, trap inside the method where
                // the EA is decided. Until the port this block read address 0 and stored to it.
                if (Decode.IsScriptedBcdNegate(op))
                {
                    Claim("script:nbcd");
                    await NegateBcdAsync(op);
                    return;
                }

                // nothing else reaches this block: SWAP, EXT, MOVEM's store, PEA and NBCD are the
                // whole of `0100 1000 …`, and every one of them returned above
                return;
            }

            case 0xA:   // TST / TAS
            {
                // TAS is a script (M68000.Scripts.cs): tasr1/tasr2 in a register, adrw1/adrw2 →
                // tasm1 → tasm2 → the closing pair in memory — and `tasm1` is the 2-clock state
                // between the read and the write that both corpora time (a byte `TAS (An)` is 14
                // clocks, not 12). 2 108 MAME records and 6 828 CLK records were exactly 2 short
                // before row 81 put that charge in the handler; the script carries it now.
                if (Decode.IsScriptedTas(op))
                {
                    Claim("script:tas");
                    await TestAndSetAsync(op);
                    return;
                }

                uint current = await ReadEaAsync(mode, reg, size);
                if (_busFaulted) return;
                SetLogicFlags(current, size);
                return;
            }

            case 0xC:   // MOVEM memory → registers — scripted (M68000.Scripts.cs): popm*/ldmr*
                Claim("script:movem");
                await MovemLoadAsync(op);
                return;

            case 0xE:
                await MiscAsync(op);
                return;
        }

        RaiseException((int)Decode.Vector(op));   // illegal / unimplemented
    }


    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 4's misc column: NOP…RESET, the returns, LINK/UNLK, TRAP, STOP and MOVE USP.
    /// </summary>
    async SimTask MiscAsync(ushort op)
    {
        int mode = FtuMode;
        int reg = FtuRegister;

        switch (op)
        {
            case 0x4E71:   // NOP
                return;

            case 0x4E70:   // RESET
                if (await PrivilegeCheckAsync(op))
                {
                    return;
                }

                // The die's script, one block per micro-state (`scripts/microcode-walk.py --op 4e70`;
                // the states' own charge is 2 and an access is 4). Thirty-one passes of rset3/rset4 take
                // 0xFFFFFFFE to 0xFFFFFFC0 (six low bits zero), so the hold is `4 + 4 × 31 = 128` clocks
                // derived from the loop and the line is low for 124 of them; the one read is issued where
                // the die issues it — in rset5, after the hold.
                //
                //   ours: a state's statements are computed and then awaited in state order, so the count
                //   is taken before the clocks are spent — `passes` is rset3/rset4's branch taken once and
                //   the two waits further down repeat it (every state waits on its own, #92).
                //
                // rset1 (3a6)  m_ird = m_ir; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin;
                //              m_au = m_au + 2; alu_and(m_dbin, 0)                                    2
                AtEqualsAu();                    // rset1  m_pc = m_au — the position, kept in AT
                FtuConstant(0);                  // rset1  alu_and(m_dbin, 0) — the constant the countdown starts from
                //
                // rset2 (27b)  m_ir = m_irc; m_au = ext32(m_aluo) - 2; m_reset_cb(1)                  2
                AuEqualsFtu();
                AuPlus(AuConstant.MinusTwo);      // rset2  m_au = ext32(m_aluo) - 2
                // rset3 (0e4)  m_au = m_au - 2                                                        2
                // rset4 (114)  m_t = !(m_au & 0x3f); if(!m_t) goto rset3                              2
                //
                //   ours: rset1's and rset2's clocks are hoisted out of the two blocks above, and
                //   rset2's assert follows its 2 clocks, as the listing has it (`m_icount -= 2` before
                //   `m_reset_cb(1)`). The countdown's own waits sit **inside** the state now: the loop
                //   is the adder's, and one iteration is rset3's instant and rset4's — one instant per
                //   state, not one run, which is also why the pair `ClocksAsync(4 + 4 × passes)` the
                //   old table used is the same number.
                await IdleAsync();               // rset1  2 clocks
                await IdleAsync();               // rset2  2 clocks
                DriveReset(asserted: true);      // rset2  m_reset_cb(1) — /RESET low
                while (!Branch(BranchCondition.Auz).Level)         // rset4  m_t = !(m_au & 0x3f)
                {
                    AuPlus(AuConstant.MinusTwo);  // rset3  m_au = m_au - 2
                    await IdleAsync();            // rset3  2 clocks
                    await IdleAsync();            // rset4  2 clocks
                }

                //
                // rset5 (064)  m_reset_cb(0); m_aob = m_pc; m_ird = m_ir; m_au = m_pc + 2;
                //              read at m_aob                                                          4
                DriveReset(asserted: false);     // rset5  m_reset_cb(0) — /RESET high
                AuEqualsAt();                    // rset5  m_au = m_pc + 2 — the position comes back
                await TrailingFetchAsync();      // rset5  read at m_pc (the instruction's one access)
                return;

            case 0x4E73:   // RTE — scripted (M68000.Scripts.cs): rte_df's rtr1..rtr4 + jmal2
                Claim("script:rte");
                await ReturnFromInterruptAsync(op);
                return;

            case 0x4E75:   // RTS — scripted (M68000.Scripts.cs): rts1..rts3 + the pair
                Claim("script:rts");
                await ReturnFromSubroutineAsync(op);
                return;

            case 0x4E76:   // TRAPV — scripted: trpv1/trpv2 on the fall-through, trpv3 then the entry
                Claim("script:trapv");
                await TrapOnOverflowAsync(op);
                return;

            case 0x4E77:   // RTR — scripted: rtr_df is rte_df's four states and their tail
                Claim("script:rtr");
                await ReturnFromInterruptAsync(op);
                return;

            case 0x4E72:   // STOP — scripted: stop1 + aaa01, and the status word is a queue word
                Claim("script:stop");
                await StopAsync(op);
                return;
        }

        if (Decode.IsTrap(op))   // TRAP #n
        {
            RaiseException((int)Decode.Vector(op));
            return;
        }

        if (Decode.IsScriptedLink(op))   // LINK
        {
            // scripted (M68000.Scripts.cs): link1..link4 + mmiw2. The handler wrote `An` *after* both
            // stores and the stack pointer *before* them; the listing has it the other way round on
            // both (link3 commits the register before the first store, mmiw2 publishes the stack
            // pointer after the second), so a faulting store leaves the two registers where the part
            // does
            Claim("script:link");
            await LinkAsync(op);
            return;
        }

        if (Decode.IsScriptedUnlink(op))   // UNLINK
        {
            // scripted (M68000.Scripts.cs): unlk1..unlk4, with the frame's saved counter taken from the
            // boundary's word and the stack pointer committed after both reads. An odd An therefore enters
            // the address error with the stack pointer untouched and saves `opcode + 4` — which is the
            // 1 115 records the file was red on, in both columns
            Claim("script:unlink");
            await UnlinkAsync(op);
            return;
        }

        if (Decode.IsScriptedUserStackMove(op))   // MOVE An,USP (bit 3 clear) / MOVE USP,An (bit 3 set)
        {
            // scripted (M68000.Scripts.cs): lusp1 + leaa2 one way, susp1 + extr2 the other, neither
            // with a state of its own for the write — `leaa2` is LEA's tail and `extr2` EXT.L's
            if (await PrivilegeCheckAsync(op))
            {
                return;
            }

            if ((op & 0x0008) != 0)
            {
                Claim("script:move-usp");
                await MoveFromUserStackAsync(op);
            }
            else
            {
                Claim("script:move-usp");
                await MoveToUserStackAsync(op);
            }

            return;
        }

        if (Decode.IsScriptedJsr(op))   // JSR
        {
            // scripted (M68000.Scripts.cs): the seven `jsr_*` scripts — the target's read before the push,
            // the shape's own leading idle run, the free extension word, and a frame that saves the counter
            // past the last extension word
            Claim("script:jsr");
            await JumpSubroutineAsync(op);
            return;
        }

        if (Decode.IsScriptedJump(op))   // JMP
        {
            // scripted (M68000.Scripts.cs): the seven `jmp_*` scripts. The target's read is `bbci3` — not a
            // fetch state — so an odd target's frame saves `opcode + 2` on every shape (911 records), and
            // the shape's idle run is charged here because a jump never runs the closing fetch that spends
            // `_own` (which is why the clock column was short by 2/4/6/8 per shape before the port)
            Claim("script:jmp");
            await JumpAsync(op);
            return;
        }

        RaiseException((int)Decode.Vector(op));
    }

    // ---- line 5: ADDQ/SUBQ, Scc, DBcc ------------------------------------------------------

    SimTask Line5Async(ushort op)
    {
        int size = FtuSize;
        if (size == 3)
        {
            // Scc is a script (M68000.Scripts.cs): sccr1/sccr2/roaw2/nbcr3 in a register and
            // sccb1/sccb3/sccb2/morw2 in memory, and its 2 clocks when the condition holds are
            // `nbcr3`'s — so nothing is charged here and no `_own` is set
            if (Decode.IsScriptedScc(op)) { Claim("script:scc"); return SetConditionAsync(op); }

            // DBcc is a script (M68000.Scripts.cs): dbcc1's leading 2, the two paths that fall
            // through (dbcc6/bbci3 and dbcc5) and the two that branch (dbcc3, then dbcc4/roaw2), with
            // the counter's commit after the last read and the target's read as the refill's first
            if (Decode.IsScriptedDecrementBranch(op)) { Claim("script:dbcc"); return DecrementAndBranchAsync(op); }
        }

        // the long quicks are scripts (M68000.Scripts.cs): raql1/maql1 and #79's tails
        if (Decode.IsScriptedQuickLong(op)) { Claim("script:quick-long"); return QuickLongAsync(op); }

        int data = (op >> 9) & 0x7;
        if (data == 0) data = 8;
        int mode = FtuMode;
        int reg = FtuRegister;

        if (mode == 1)
        {
            SetA(reg, GetA(reg) + (uint)((op & 0x0100) != 0 ? -data : data));
            return default;
        }

        if (mode == 0)
        {
            uint inRegister = _d[reg] & SizeMask(size);
            uint registerResult;
            if ((op & 0x0100) != 0)
            {
                registerResult = (inRegister - (uint)data) & SizeMask(size);
                SetSubFlags((uint)data, inRegister, registerResult, size);
            }
            else
            {
                registerResult = (inRegister + (uint)data) & SizeMask(size);
                SetAddFlags((uint)data, inRegister, registerResult, size);
            }

            _d[reg] = (_d[reg] & ~SizeMask(size)) | registerResult;
            return default;
        }

        return Line5MemoryAsync(op, data, mode, reg, size);
    }

    /// <summary>
    /// "RMW: read, compute, write the same address" (§8.3).
    /// Line 5's memory form: ADDQ/SUBQ to memory, the one read-modify-write whose address is resolved once.
    /// </summary>
    async SimTask Line5MemoryAsync(ushort op, int data, int mode, int reg, int size)
    {

        // The memory form is the one read-modify-write whose operand can carry extension words, so its
        // address is resolved once here and the store goes to that address: resolving it a second time
        // (as ReadEaAsync + WriteEaAsync would) fetched the *next instruction's* opcode word as a second
        // displacement, wrote to it and skipped a word — which is how EmuTOS's VBL handler died on its
        // first `subq.w #1,_vblsem.w`, with an address error at 0x004EB9 (the following `jsr` word).
        uint addAddress = await EaAddressAsync(mode, reg, size);
        if (_busFaulted) return;

        uint current = await ReadAtAsync(addAddress, size);
        if (_busFaulted) return;
        uint result;
        if ((op & 0x0100) != 0)
        {
            result = (current - (uint)data) & SizeMask(size);
            await WriteAtAsync(addAddress, size, result);
            if (_busFaulted) return;
            SetSubFlags((uint)data, current, result, size);
        }
        else
        {
            result = (current + (uint)data) & SizeMask(size);
            await WriteAtAsync(addAddress, size, result);
            if (_busFaulted) return;
            SetAddFlags((uint)data, current, result, size);
        }

    }

    // ---- line 6: branches ------------------------------------------------------------------

    SimTask Line6Async(ushort op)
    {
        // scripted (M68000.Scripts.cs): the two prologues bsrw1..bsrw3/bsri1..bsri3 take the
        // displacement out of the queue itself or from the opcode, so the word form costs no read
        // and the return address is latched after the pop (1 271 records wanted the target in the
        // frame, and the six `BSR.w` records wanted the free extension word)
        if (Decode.IsScriptedBranch(op)) { Claim("script:bsr"); return BranchSubroutineAsync(op); }

        // the conditional branches are a script too (M68000.Scripts.cs): `bbci1`/`bbci2` for the byte
        // form, `bbcw1`/`bbcw3`/`malw3` for the word one, and the taken arm's `bbci3` + `b`/`mmrw3`.
        // The two are the whole line: `IsScriptedConditionalBranch` is every condition but `BSR`'s
        if (Decode.IsScriptedConditionalBranch(op))
        {
            Claim("script:bcc");
            return BranchAsync(op);
        }

        return default;
    }

    // ---- lines 8 … D: the two-operand families ---------------------------------------------

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 8: OR, DIVU/DIVS and SBCD.
    /// </summary>
    async SimTask Line8Async(ushort op)   // OR / DIVU / DIVS / SBCD
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedBcdArithmetic(op))   // SBCD — scripted (M68000.Scripts.cs)
        {
            Claim("script:sbcd");
            await SubtractBcdAsync(op);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // OR Dn,<ea> (opmode 100)
        {
            if (size == 2)
            {
                // the long forms are scripted (M68000.Scripts.cs): the shape's read block and the
                // RMW tail, in the microcode's order, charging their own clocks
                Claim("script:alu-long");
                await AluLongAsync(op);
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            uint address = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return;
            uint current = await ReadAtAsync(address, size);
            if (_busFaulted) return;
            uint result = current | value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // DIVU / DIVS
        {
            // scripted (M68000.Scripts.cs): N = Q·D + R with 0 <= R < D, one bit per iteration, sixteen
            // iterations because the quotient is sixteen bits — and those iterations *are* the clocks
            // (84 to 130 of them, following the quotient). Its overflow exit sets N *and* V (MAME's
            // alu_over) where the old handler set V alone
            if ((op & 0x0100) != 0)
            {
                Claim("script:divs");
                await DivideSignedAsync(op);
            }
            else
            {
                Claim("script:divu");
                await DivideUnsignedAsync(op);
            }

            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // or.l <ea>, Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint combined = destination | source;
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | (combined & SizeMask(size));
        SetLogicFlags(combined, size);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line 9: SUB, SUBX and SUBA.
    /// </summary>
    async SimTask Line9Async(ushort op)   // SUB / SUBX / SUBA
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedExchangeLong(op))   // SUBX.l — scripted (M68000.Scripts.cs)
        {
            Claim("script:subx-long");
            await ExchangeLongAsync(op, subtract: true);
            return;
        }

        if (Decode.IsScriptedExchangeArithmetic(op))   // SUBX.b / SUBX.w — scripted
        {
            Claim("script:subx");
            await ExchangeArithmeticAsync(op, subtract: true);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // SUB Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // sub.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            uint address = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return;
            uint current = await ReadAtAsync(address, size);
            if (_busFaulted) return;
            uint result = (current - value) & SizeMask(size);
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetSubFlags(value, current, result, size);
            return;
        }

        if (size == 3)   // SUBA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // suba.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            SetA((op >> 9) & 0x7, GetA((op >> 9) & 0x7) - value);
            return;
        }

        if (Decode.IsScriptedAluLong(op))
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // sub.l <ea>,Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint difference = (destination - source) & SizeMask(size);
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | difference;
        SetSubFlags(source, destination, difference, size);
    }

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is
    /// non-zero" (§5.2).
    /// ADDX/SUBX (word and byte): the carry-propagating form, register or through the predecrement pair.
    /// </summary>
    async SimTask ExchangeArithmeticAsync(ushort op, bool subtract)
    {
        int size = FtuSize;
        int sourceReg = op & 0x7;
        int destinationReg = (op >> 9) & 0x7;
        bool predecrement = (op & 0x0008) != 0;

        //   ours: only the byte and word sizes reach this method — the long form is the `asxl` block
        //   (`ExchangeLongAsync`), whose own idle sits with it — and this handler is the listing's
        //   five states one call site each: `asxw1`'s `m_au = m_da[ry] − …` is the source's
        //   `PredecrementAsync` and `asxw3`'s the destination's, because each call steps its register
        //   and then reads (`asxw2`'s commit before `asxw3`'s read). `asxw5`'s `read at m_aob` is the
        //   prefetch, which this core issues *before* the two reads (#76 — the memory forms charge no
        //   own clocks, and MAME's frame still saves one prefetch deeper) where the listing runs it
        //   after them, and its `alu_addx` is the flag call below. The listing quoted is the word
        //   form's (`--op d148`); `--op d108` is the same five names with `alu_and8`, `alu_addx8` and
        //   the byte lane's `set_8xl`.
        //
        // asxw1 (10f)  m_alub = m_dbin; m_pc = m_au; m_dcr = 0; m_au = m_da[ry] - 2                   2
        if (predecrement)
        {
            await IdleAsync();
        }

        // ADDX/SUBX issue their prefetch before the access even with no idle clock to spend (#76: their
        // memory forms charge no own clocks, and MAME's frame still saves one prefetch deeper)
        await PrefetchAsync();
        if (_busFaulted) return;

        uint source;
        uint destination;

        if (predecrement)
        {
            // asxw2 (131)  m_aob = m_au; m_da[ry] = m_au; alu_and(m_dbin, 0xffff)                     0
            source = await PredecrementAsync(sourceReg, size);

            // The source's read decides the rest: if it faulted, the destination register is untouched.
            // The corpus pins it — on an odd address the CPU never reaches the destination's own
            // predecrement, so `ADDX.w -(A2), -(A6)` leaves A6 where it was (FINDINGS row 39).
            if (_busFaulted) return;

            // asxw3 (132)  m_au = m_da[rx] - 2; read at m_aob                                         4
            // asxw4 (04a)  m_aob = m_au; m_ir = m_irc; m_alub = m_dbin; m_at = m_au; m_da[rx] = m_au
            //              read at m_aob                                                              4
            destination = await PredecrementAsync(destinationReg, size);
            if (_busFaulted) return;
        }
        else
        {
            source = _d[sourceReg] & SizeMask(size);
            destination = _d[destinationReg] & SizeMask(size);
        }

        uint extended = (uint)((_sr & FlagX) != 0 ? 1 : 0);
        uint result = subtract
            ? (destination - source - extended) & SizeMask(size)
            : (destination + source + extended) & SizeMask(size);

        // asxw5 (065)  m_aob = m_pc; m_au = m_at; alu_addx(m_alub, m_dbin); sr_xnzvc_u()
        //              read at m_aob                                                                  4
        // the extend bit is read inside the flag setter, from the status as it stands before the
        // flags move — passing `source + extended` here would count it twice
        if (subtract) SetExchangeFlags(true, source, destination, result, size);
        else SetExchangeFlags(false, source, destination, result, size);

        if (predecrement)
        {
            await WriteAtAsync(GetA(destinationReg), size, result);
            if (_busFaulted) return;
        }
        else
        {
            _d[destinationReg] = (_d[destinationReg] & ~SizeMask(size)) | result;
        }

    }

    /// <summary>
    /// "(An)+ and −(An) step by 2 even for a byte operand, so a stack of bytes never becomes
    /// misaligned" (§3).
    /// <c>-(An)</c>: the register steps down <em>before</em> the read, one access at a time. A long
    /// steps down a word at a time and reads the low word first (at <c>A − 2</c>), which is what the
    /// corpus pins: an odd <c>A</c> faults on that first word with the register down 2, not 4
    /// (FINDINGS row 40).
    /// <para>
    /// The long form's <b>commit</b> is the ADDX rule, not the word rule: <c>asxl3</c> writes the
    /// register only once the low word has come back, so an odd <c>A</c> leaves it where it stood.
    /// Since <c>asxl</c> is a script, <see cref="ExchangeLongAsync"/> is the call site that does this
    /// in the microcode's order; the branch here keeps the same rule for any long that still comes
    /// through the EA machine.
    /// </para>
    /// </summary>
    async SimTask<uint> PredecrementAsync(int reg, int size)
    {
        if (size == 2)
        {
            uint start = GetA(reg);

            ushort low = await ReadWordAsync(start - 2);
            if (_busFaulted) return 0;

            SetA(reg, start - 4);                          // asxl3 — the commit, after the low word
            ushort high = await ReadWordAsync(start - 4);
            if (_busFaulted) return 0;

            return ((uint)high << 16) | low;
        }

        uint delta = (uint)(size == 0 && reg == 7 ? 2 : SizeBytes(size));
        uint address = GetA(reg) - delta;
        SetA(reg, address);
        return await ReadAtAsync(address, size);
    }

    SimTask LineBAsync(ushort op)   // CMP / CMPA / EOR / CMPM
    {
        if (Decode.IsScriptedCmpm(op))   // CMPM — scripted (M68000.Scripts.cs)
        {
            Claim("script:cmpm");
            return CompareMemoryAsync(op);
        }

        if (Decode.IsScriptedAluLong(op)) { Claim("script:alu-long"); return AluLongAsync(op); }
        return LineBBodyAsync(op, FtuMode, FtuRegister, FtuSize);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line B: CMP, CMPA, EOR and CMPM.
    /// </summary>
    async SimTask LineBBodyAsync(ushort op, int mode, int reg, int size)
    {

        if (Decode.IsEorToMemory(op))   // EOR Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);        // eor.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);

            // EOR Dn,Dm — mode 000 is a *register* destination, not an address. Without this case the
            // EA helper answered "no address" (0) and the instruction read and wrote low memory
            // instead: EmuTOS's monitor-detect loop (`eor.b d0,d1` over two GPIP reads) set its flags
            // from whatever byte sits at address 0, `blt` never stopped branching, and the boot span
            // for ever inside detect_monitor_change at frame 258.
            if (mode == 0)
            {
                uint registerResult = (_d[reg] ^ value) & SizeMask(size);
                _d[reg] = (_d[reg] & ~SizeMask(size)) | registerResult;
                SetLogicFlags(registerResult, size);
                return;
            }

            uint address = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return;
            uint current = await ReadAtAsync(address, size);
            if (_busFaulted) return;
            uint result = current ^ value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // CMPA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);        // cmpa.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            if (_busFaulted) return;
            uint destination = GetA((op >> 9) & 0x7);
            SetCompareFlags(value, destination, destination - value, 2);
            return;
        }

        if (Decode.IsScriptedAluLong(op))
        {
            Claim("script:alu-long");
            await AluLongAsync(op);            // cmp.l <ea>,Dn — scripted
            return;
        }

        uint operand = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint current2 = _d[(op >> 9) & 0x7] & SizeMask(size);
        SetCompareFlags(operand, current2, (current2 - operand) & SizeMask(size), size);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line C: AND, MULU/MULS, ABCD and EXG.
    /// </summary>
    async SimTask LineCAsync(ushort op)   // AND / MULU / MULS / ABCD / EXG
    {
        int mode = FtuMode;
        int reg = FtuRegister;
        int size = FtuSize;

        if (Decode.IsScriptedBcdArithmetic(op))   // ABCD — scripted (M68000.Scripts.cs)
        {
            Claim("script:abcd");
            await AddBcdAsync(op);
            return;
        }

        // EXG is a script (M68000.Scripts.cs): exge1 reads both registers, exge2 writes both and makes
        // the instruction's one read, and rcal3 spends the form's 2 clocks after it
        if (Decode.IsScriptedExchange(op))
        {
            Claim("script:exg");
            await ExchangeAsync(op);
            return;
        }

        if (((op >> 6) & 0x4) != 0 && size != 3)   // AND Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // and.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            uint address = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return;
            uint current = await ReadAtAsync(address, size);
            if (_busFaulted) return;
            uint result = current & value;
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetLogicFlags(result, size);
            return;
        }

        if (size == 3)   // MULU / MULS
        {
            // scripted (M68000.Scripts.cs): M x sum(b_i · 2^i) as sixteen shift-add states, so the clock
            // is the loop's own length — 38 + 2n on set bits for MULU, 38 + 2k on Booth digits for MULS
            // (which is why the old table's `34 + 2 x popcount` was wrong on 60 % of the records)
            Claim("script:mul");
            await MultiplyAsync(op);
            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // and.l <ea>,Dn — scripted
            return;
        }

        uint operand = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination2 = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint combined = destination2 & operand;
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | combined;
        SetLogicFlags(combined, size);
    }

    SimTask LineDAsync(ushort op)   // ADD / ADDX / ADDA
    {
        int size = FtuSize;
        if (Decode.IsScriptedExchangeLong(op))   // ADDX.l — scripted (M68000.Scripts.cs)
        {
            Claim("script:addx-long");
            return ExchangeLongAsync(op, subtract: false);
        }

        if (Decode.IsScriptedExchangeArithmetic(op))   // ADDX.b / ADDX.w — scripted
        {
            Claim("script:addx");
            return ExchangeArithmeticAsync(op, subtract: false);
        }

        if (Decode.IsScriptedAluLong(op)) { Claim("script:alu-long"); return AluLongAsync(op); }
        return LineDBodyAsync(op, FtuMode, FtuRegister, FtuSize);
    }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Line D: ADD, ADDA and ADDX.
    /// </summary>
    async SimTask LineDBodyAsync(ushort op, int mode, int reg, int size)
    {

        if (((op >> 6) & 0x4) != 0 && size != 3)   // ADD Dn,<ea>
        {
            if (size == 2)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // add.l Dn,<ea> — scripted
                return;
            }

            uint value = _d[(op >> 9) & 0x7] & SizeMask(size);
            uint address = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return;
            uint current = await ReadAtAsync(address, size);
            if (_busFaulted) return;
            uint result = (current + value) & SizeMask(size);
            await WriteAtAsync(address, size, result);
            if (_busFaulted) return;
            SetAddFlags(value, current, result, size);
            return;
        }

        if (size == 3)   // ADDA
        {
            if (((op >> 6) & 0x7) == 7)
            {
                Claim("script:alu-long");
                await AluLongAsync(op);            // adda.l <ea>,An — scripted
                return;
            }

            uint value = (op & 0x0100) != 0 ? await ReadEaAsync(mode, reg, 2) : (uint)(short)(await ReadEaAsync(mode, reg, 1) & 0xFFFF);
            SetA((op >> 9) & 0x7, GetA((op >> 9) & 0x7) + value);
            return;
        }

        if (size == 2)
        {
            Claim("script:alu-long");
            await AluLongAsync(op);                // add.l <ea>,Dn — scripted
            return;
        }

        uint source = await ReadEaAsync(mode, reg, size);
        if (_busFaulted) return;
        uint destination = _d[(op >> 9) & 0x7] & SizeMask(size);
        uint sum = (destination + source) & SizeMask(size);
        _d[(op >> 9) & 0x7] = (_d[(op >> 9) & 0x7] & ~SizeMask(size)) | sum;
        SetAddFlags(source, destination, sum, size);
    }
}
