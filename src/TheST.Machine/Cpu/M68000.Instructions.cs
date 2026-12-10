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

        // The byte and word classes are the scripts' block's states — `adrw2`/`abll3`'s read at the
        // address the block built — so this is one rule with `ReadSmallEaAsync`, not a second
        // machine (#201). A long source keeps the address machine's own pair: no handler left reads
        // one (every long family is a script), and the long block's read is `ReadLongEaAsync`'s
        // two-wire merge.
        if (size == 2)
        {
            uint longAddress = await EaAddressAsync(mode, reg, size);
            if (_busFaulted) return 0;
            return await ReadLongAsync(longAddress);
        }

        uint? address = await ReadSmallEaAsync(mode, reg, size);
        return address is null ? 0 : (uint)_dbin;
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


    // ---- line 0: immediate and bit operations ---------------------------------------------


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


    // ---- line 4 ----------------------------------------------------------------------------


    // ---- line 5: ADDQ/SUBQ, Scc, DBcc ------------------------------------------------------


    // ---- line 6: branches ------------------------------------------------------------------


    // ---- lines 8 … D: the two-operand families ---------------------------------------------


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

            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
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
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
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
            // the operand's address and its read are the scripts' block's byte/word states
            uint? ea = await ReadSmallEaAsync(mode, reg, size);
            if (ea is null) return;
            uint address = ea.Value;
            uint current = _dbin;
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
