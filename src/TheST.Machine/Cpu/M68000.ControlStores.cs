namespace TheST.Machine.Cpu;

/// <summary>
/// The two control stores' vocabulary — the words a script is written in (ADR 0015 §10, `design/cpu-silicon.md`).
///
/// <para>
/// The die has two control stores, read at the same address: the **microcode** (544 × 17 bits), which
/// is a script — what state runs next and which bus access it declares — and the **nanocode**
/// (336 × 68 bits), which is one microstate's datapath work. This file is their vocabulary, in two
/// blocks:
/// </para>
///
/// <list type="bullet">
/// <item><b>MicroStore</b> — the sequencing half: the idle state (<c>IdleAsync</c>, one microword's two
/// clocks), the charge a script spends (<c>ClocksAsync</c>, and the access it declares), and the
/// instruction stream's three reads (<c>FetchAsync</c>, <c>TrailingFetchAsync</c>, <c>RefillAsync</c>).
/// A statement from this block is a microstate; it never computes a value.</item>
/// <item><b>NanoStore</b> — the datapath half: the transfers between the register file and the ALU, the
/// AU's constant select (<c>AuPlus</c> and friends), the ALU mode and its flag update
/// (<c>SetNzvc</c>, <c>SetAddFlags</c>), the size masks, and the sixteen-bit ALU of the variable-time
/// families. A statement from this block is one nanoword's worth of work.</item>
/// </list>
///
/// <para>
/// The third layer is not here: the PLA bank keyed on <c>IRD</c> — which register file <c>RX</c>/<c>RY</c>
/// mean, the operand size, the vector — is `M68000.Decode.cs`, because those are *decode* facts about an
/// instruction, not datapath atoms.
/// </para>
///
/// <para>
/// The chip's elementary operations — the vocabulary an instruction's script is written in.
///
/// <para>
/// The 68000's control section is microcoded: an instruction is a <b>script of micro-states</b>, and
/// MAME's transcribed ROM (vendored under <c>research/vendor/m68000/</c>, read with
/// <c>scripts/microcode-walk.py --op …</c>, or printed as C++ with
/// <c>m68000gen.py sdf m68000.lst out.cpp</c>) is the specification. This core does <b>not</b>
/// interpret that ROM at run time and carries no microcode table: a script here is ordinary C# whose
/// statements are the microcode's own elementary operations, in the microcode's own order, so the code
/// can be read beside the state list it expands.
/// </para>
///
/// <para>
/// Three rules make a script checkable, and they are the whole convention:
/// </para>
///
/// <list type="number">
/// <item><b>One statement per elementary operation.</b> An idle micro-state is <see cref="IdleAsync"/>
/// (2 clocks). A bus-access state is the access itself: its 4 clocks are the memory's answering
/// instant, not a number the core adds. A state the generator charges nothing for (a register
/// transfer, an ALU op) is a plain assignment.</item>
/// <item><b>MAME's state name stays in the comment</b> (<c>morl1</c>, <c>pinl3</c>, <c>adrl2</c>), so a
/// reader can find the same line in the generator's output. The name is the anchor; the C# is the
/// expansion.</item>
/// <item><b>Factor by state block, never by family shape.</b> A block several scripts share
/// (<c>adrl1/adrl2</c>, <c>morl1/morl2/morw2</c>) is one method named after its states, so the second
/// family to use it writes a call and not a copy.</item>
/// </list>
///
/// <para>
/// The instruction stream is <em>not</em> re-modelled here: <c>FetchAsync</c> (an extension word out of
/// the queue), <c>TrailingFetchAsync</c> (the <c>roml1</c>/<c>morl1</c> prefetch state, once per
/// instruction) and <c>RefillAsync</c> (a control transfer's two fetches) are the queue of ADR 0009 §4
/// and stay the only way a script touches it.
/// </para>
/// </summary>
public sealed partial class M68000
{
    // The ALU's latches (ALUO, ALUB, ALUE, ISR, the width field) and the read latch DBIN are storage:
    // they live in M68000.Registers.cs (ADR 0015 §4). Everything below is an *atom* — one nanoword's
    // worth of datapath work — and goes through those latches.

    // ============================================================================================
    // NanoStore — the datapath's atoms: transfers, the AU's constant select, the ALU mode and its
    // flag update, the size masks. Each is one nanoword's field set; a script calls them and computes
    // nothing itself.
    //
    // The transfers are the die's *lanes* (`m68000-silicon-implementation.md` §5.1): the execution unit
    // is three sections — High (the upper 16 bits of every 32-bit register, and AUH), Low (the lower
    // halves of A0–A6, PC and AT, and AUL), Data (the lower halves of D0–D7, the ALU, ALUB and ALUE) —
    // and each section carries one lane of the address bus and one of the data bus. Six lanes, and every
    // transfer below names the one it rides, as the nanocode's own fields do (`regh↔dbh`, `abh↔ath`,
    // `abl=abh`, `dbl=dbh`, `au = alu`):
    //
    //   AB(h) → An.h / AT.h     SetAbh, TransferAbhToAth (via AtEqualsAu)
    //   AB(l) → An.l / AT.l     SetAbl
    //   DB(h) → Dn.h / ALUB     Set16H, TransferDbhToLatch
    //   DB(l) → Dn.b / Dn.l / DBIN  Set8L (via SetD's size 0), Set16L, TransferDblToDbin
    //   the two write ports      SetD (the `d` destination), SetA (the `a` destination)
    //   PC's off-bus line        CopyAuToPc, AuEqualsAt, AuEqualsFtu
    //
    // A **coupler** is the bidirectional switch that joins two sections' lanes on one bus; here it is not
    // an object but a fact a statement states — a transfer whose two lanes are the same section's is
    // local, and one that crosses names both. `Merge16_32` and `AluPair` are the two places a value is
    // *assembled* from two lanes, which is the same switch read the other way. The trap (and it is #91's):
    // a coupler names **which lane carried a write**, never a second way to write a field — `Set16H` and
    // `Set16L` stay the only accessors, because two paths to one field is how a transcription stops being
    // checkable.
    // ============================================================================================


    /// <summary>
    /// The ALU's operation select — MAME's <c>r=</c> field, named once here and answered by
    /// <see cref="Decode.A2"/> so a script does not translate the mnemonic a second time. It is the
    /// *decode's* answer and not the matrix's: <see cref="AluRow"/> is what the cells are keyed on, and
    /// this enum is being retired as each family moves onto it.
    /// </summary>
    internal enum AluLong
    {
        Or,
        And,
        Eor,
        Sub,
        Add
    }

    /// <summary>
    /// The adder's input constant — the die's small **constants ROM** (sheet 01, §10.1), addressed by the
    /// nanocode's three-bit `au` field (`m68000gen.py`'s <c>au_cntrl</c>, the dump's `nanox(nano, 49, 3)`).
    /// The field's eight answers are: no add, ±1, ±2, +4, and `db+ab` — the offset register added to the
    /// adder, which is a *transfer* over the lanes and not a constant value.
    /// <para>The ROM holds **byte deltas**, which is why the step past one word is `+2` and not `+1`: the
    /// ×2 that <c>AuPlus(int words)</c> used to bury in its name is the value here, where the die has it.</para>
    /// <para><b>Five of these six have no caller on this tree, and each for a reason the code can show.</b>
    /// `±1` are the ROM's *size-selected* arms — a word's `+2`, a byte's half-word on `A7`, the
    /// post-increment's and the pre-decrement's step — which no plain constant can express, so their atom
    /// is <see cref="ConstInstructionSize"/> (and the counter's own `m_au ± 1` is
    /// <see cref="AuMinusOne"/>/<see cref="AuPlusOne"/>, not a ROM entry at all). `+2` and `+4` are the
    /// steps the **access** makes itself since #195 — the five `_au += 2` sites say "the read moves the
    /// adder", and a long's `+4` is a derived position (`RefillAsync`'s `target + 4`) — so no state asks
    /// for them. `−4` has no site: the places that read `_au − 4` are derived (`AtEqualsConsumed`,
    /// `ConsumedAddress`), not steps. Only **`MinusTwo`** is asked, by `rset2`/`rset3` (RESET's
    /// `m_au = ext32(m_aluo) − 2`). The entries stand because the ROM has them and because a reader
    /// looking for the `+2` field should find that *this* is it, rather than a number a script invented.</para>
    /// </summary>
    internal enum AuConstant
    {
        MinusFour = -4,
        MinusTwo = -2,
        MinusOne = -1,
        PlusOne = 1,
        PlusTwo = 2,
        PlusFour = 4
    }

    /// <summary>
    /// "for shifts the pair ALU:ALUE is rotated in place" (§10.1).
    /// `merge_16_32(m_aluo, m_alue)` — the ALU's **16-bit pair** read as one value: `ALUO` is the high
    /// half, `ALUE` the low one. That order is the multiply's and the divides' whole accumulator, and
    /// reading it in one place is what keeps <c>_aluo</c>/<c>_alue</c> sixteen bits wide (the trap: the
    /// pair's rotation is what makes MUL's low half the multiplier's residue, so widening either latch
    /// loses the product).
    /// </summary>
    uint AluPair() => ((_aluo & 0xFFFF) << 16) | (_alue & 0xFFFF);

    /// <summary>
    /// "sign extension — widening a value by copying its top bit into the new high bits" (§0.1).
    /// <c>alu_ext</c> — a word sign-extended to the ALU's width. It is the brief extension word's
    /// displacement, which the indexed scripts compute before they address anything.
    /// </summary>
    void AluExt(ushort word) => _aluo = (uint)(int)(short)word & SizeMask(_aluWidth);

    /// <summary>
    /// "only that byte or word changes; the rest is untouched" (§1.1).
    /// <c>set_16l</c> — the low word of a data register, the high one untouched.
    /// </summary>
    void Set16L(int dataRegister, uint value) =>
        _d[dataRegister] = Set16L(_d[dataRegister], (ushort)((value & 0xFFFF)));

    /// <summary>
    /// "The High section holds the upper 16 bits of every 32-bit register" (§5.1).
    /// <c>set_16h</c> — the high word of a data register, the low one untouched.
    /// </summary>
    void Set16H(int dataRegister, uint value) =>
        _d[dataRegister] = (_d[dataRegister] & 0xFFFF) | ((value & 0xFFFF) << 16);

    /// <summary>
    /// "the Data section holds the lower halves of the data registers" (§5.1).
    /// `m_da[rx] = value` — the register file's **`d` destination**: the nanocode's destination field
    /// (`d`/`a`/`pc`) selecting the data file. A long is written whole here, which is the listing's two
    /// lane writes (`set_16l` then `set_16h`) merged into the one 32-bit cell ADR 0015 §3 keeps — the
    /// merge is the coupler, so a script that assembles a value from two lanes says so with
    /// <see cref="Merge16_32"/> and not with a shift.
    /// </summary>
    void SetD(int dataRegister, uint value) => _d[dataRegister] = value;

    /// <summary>
    /// "only that byte or word changes; the rest is untouched" (§1.1).
    /// The same destination, **sized** — a byte write changes the low byte of the low word, a word the
    /// low word, a long the cell. `set_8`, `set_16l` and the pair of lane writes in one statement, so a
    /// script states the instruction's size instead of restating a mask (the mask is
    /// <see cref="SizeMask"/>, and it lives in one place).
    /// </summary>
    void SetD(int dataRegister, uint value, int size) =>
        _d[dataRegister] = (_d[dataRegister] & ~SizeMask(size)) | (value & SizeMask(size));

    /// <summary>
    /// "all 32 bits are written; a word write is sign-extended" (§1.1).
    /// `set_16h(m_da[rx], …)` on an **address** register — `AB(h)`, the High section's lane into
    /// `An.h`, the low half standing (a long address write's second word). The `.w`/`.l` rule is
    /// <see cref="Set16H"/>'s: one accessor, the other file.
    /// </summary>
    void SetAbh(int index, uint value) => SetA(index, Set16H(GetA(index), (ushort)(value & 0xFFFF)));

    /// <summary>
    /// "the Low section holds the lower halves of the address registers" (§5.1).
    /// `set_16l(m_da[rx], …)` on an address register — `AB(l)`, the Low section's lane into
    /// `An.l` (a long address write's first word).
    /// </summary>
    void SetAbl(int index, uint value) => SetA(index, Set16L(GetA(index), (ushort)(value & 0xFFFF)));

    /// <summary>
    /// "ALUB, a 16-bit buffer for the second operand" (§10.1).
    /// `m_alub = m_da[rx]`'s high half — `DB(h)`, the data bus's High lane into the ALU's second-operand
    /// buffer. A long operand's *source* is read as two lanes: this one and the buffer below.
    /// </summary>
    void TransferDbhToLatch(uint source) => _alub = High16(source);

    /// <summary>
    /// "DBIN (data input buffer)" (§5.2).
    /// `m_dbin = m_da[rx]`'s low half — `DB(l)`, the data bus's Low lane into the data input
    /// buffer; the other half of the same register read.
    /// </summary>
    void TransferDblToDbin(uint source) => _dbin = (ushort)Low16(source);

    /// <summary>
    /// "$FF as a byte becomes $FFFF as a word, so −1 stays −1" (§0.1).
    /// <c>ext32</c> — a word read as a signed 32-bit value (an extension word's payload).
    /// </summary>
    static uint Ext32(ushort word) => (uint)(int)(short)word;

    /// <summary>
    /// "a long is two words, high word first" (§2).
    /// <c>high16</c> — the high half of a long operand, in the low half of the value.
    /// </summary>
    static uint High16(uint value) => (value >> 16) & 0xFFFF;

    /// <summary>
    /// "a long is two words, high word first" (§2).
    /// <c>low16</c> — the low half of a long value, which is what <c>set_16l</c> takes.
    /// </summary>
    static uint Low16(uint value) => value & 0xFFFF;

    /// <summary>
    /// "big-endian — the byte order here: the most significant byte of a value sits at the lowest address" (§0.3).
    /// <c>merge_16_32</c> — an address assembled from its high and low words.
    /// </summary>
    static uint Merge16_32(uint high, ushort low) => (high << 16) | low;

    /// <summary>
    /// "001 user data, 010 user program, 101 supervisor data, 110 supervisor program, 111 CPU space" (§8.1).
    /// A word read with the instruction stream's bus status (<c>m_base_ssw = SSW_PROGRAM | SSW_R</c>,
    /// <c>m_opcodes.read</c>). The PC-relative shapes read their operand's first word this way — it is
    /// still the instruction stream while the address is being resolved — so a fault records a program
    /// access in the frame's status word. It is not a fetch: the saved counter does not move.
    /// </summary>
    async SimTask<ushort> ReadOperandProgramAsync(uint address)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 0, BusAccess.Fetch))
        {
            await ClocksAsync(4);
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        return EndCycle(address, 0, BusAccess.Fetch).Data;
    }

    /// <summary>
    /// "PC always points at the next word to be fetched, not at the instruction being executed" (§1.4).
    /// `m_pc ← m_au` — the die's copy of the address adder into the program counter register: the states
    /// that issue a fetch (`roml1`'s refill, an instruction's closing fetch, a jump's <c>m_pc = m_au</c>)
    /// do it, and nothing else writes `PC`. The adder is the *address being accessed* at that instant,
    /// which is the whole rule: an extension word the queue already holds is not an access, so it does
    /// not move the register.
    /// <para>
    /// The position handed in is the adder itself — <c>_au</c> names the address the read is about to
    /// use (#195's invert: every access is issued at <c>_au</c> and moves it by two), so a fetch state's
    /// copy is the die's statement and not a derivation.
    /// </para>
    /// </summary>
    void CopyAuToPc(uint position) => FrameSavesOnFetch(position);

    /// <summary>
    /// "the address pushed by an exception is the address of the instruction after the one running" (§1.4).
    /// A state that begins a prefetch — the microcode's <c>m_pc = m_au</c> (<c>roml1</c>, <c>abww1</c>,
    /// <c>ablw2</c>, <c>e#w1</c>). The address it is about to read becomes the frame's saved program
    /// counter, which is why a group-0 frame's depth is decided per script and not by an expression on
    /// the queue: a state that merely pops a word (<c>adsl1</c>, <c>aixw2</c>) does not move it.
    /// <para>
    /// The atom is here so that every script state which begins a prefetch says so in one place, and
    /// the position is the adder itself — the address the read is about to use (#195).
    /// </para>
    /// </summary>
    void BeginFetchState() => CopyAuToPc(_au);

    /// <summary>
    /// "14 bytes; not restartable on the 68000" (§6).
    /// Where MAME's <c>m_pc</c> stands when the fetch that is about to happen faults, for the group-0 frame
    /// (<see cref="_frameFetchPc"/>). The <c>b</c>/<c>malw3</c> states put the jump's own target there and
    /// the <c>bbci3</c> state leaves the boundary's word, so the same odd address saves two different
    /// counters depending on which script read it — that is the corpus's measurement, not a rule to infer.
    /// </summary>
    void FrameSavesOnFetch(uint address)
    {
        _frameFetchPc = address;
        _frameFetchPcDeclared = true;
    }

    /// <summary>
    /// "instruction register 2" (§6).
    /// The group-0 frame records <paramref name="word"/> as "the instruction" instead of the opcode —
    /// MAME's <c>m_ird = m_ir</c> in the word and long <c>MOVE</c>'s <c>-(An)</c> store state
    /// (<c>mmmw2</c>), where the queue head has already moved to the instruction's next word.
    /// </summary>
    void FrameSavesInstructionWord(ushort word)
    {
        _frameInstructionWord = word;
        _frameInstructionWordDeclared = true;
    }

    /// <summary>
    /// "subroutine — code entered with JSR/BSR so that RTS can return: the return address is pushed first" (§0.4).
    /// One word of a <b>control transfer</b>'s effective address, out of the decoder's queue. The first is
    /// free: the queue already holds it (the corpus's <c>prefetch[1]</c>), and a branch or a jump does not
    /// refill the slot behind it — the fetch that refill would issue is the one the transfer abandons. That
    /// is why <c>JMP (d16,An)</c> is <c>n2 r r</c> in the corpus's traces (two reads, at the target) where a
    /// fall-through instruction of the same shape reads a third, and why `BSR.w` is 18 clocks like `BSR.b`.
    /// A pop is not an access, so it does not move the adder: the next word past the first is one read at
    /// the adder (<c>jmal1</c>, <c>jmal2</c>), and that read is what advances it.
    /// </summary>
    async SimTask<ushort> JumpWordAsync(int index)
    {
        if (index > 0)
        {
            return await ReadQueueWordAsync(_au);
        }

        ushort word = _ir;
        _ir = _irc;
        _ircValid = false;
        _freePop = true;
        return word;
    }

    /// <summary>
    /// "a branch displacement is measured from the END of the branch instruction" (§5.5).
    /// MAME's <c>bbci3</c>: a jump's target read, in program space and <b>not</b> in a fetch state — the
    /// address is not committed to the queue's counter until the <c>b</c> state follows, so the pipeline's
    /// position is untouched and the script sets the counter itself. An odd target therefore faults with
    /// the value the script declared (see <see cref="FrameSavesOnFetch"/>) and costs the aborted read's
    /// own 4 (<see cref="ChargeAbortedReadAsync"/>).
    /// </summary>
    async SimTask<ushort> ReadTargetAsync(uint address)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 0, BusAccess.Fetch))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, 0, BusAccess.Fetch);
        if (result.Faulted)
        {
            _faultIsFetch = true;
            return 0;
        }

        return result.Data;
    }

    /// <summary>
    /// "a microword occupies one microcycle, so a microinstruction costs two clocks" (§6.1).
    /// An idle micro-state: 2 clocks with nothing on the bus. Consecutive idle states would be the
    /// same machine as one longer wait, but the scripts keep them apart — the fold is a measurement
    /// (ticket #78's second number), not a convention, so a script that changes its shape has to show
    /// it in the clock column.
    /// </summary>
    SimTask IdleAsync(int clocks = 2) => ClocksAsync(clocks);

    /// <summary>
    /// "An address error beats the instruction's own effect: it is raised when the access is attempted, so the instruction never completes" (§6.2).
    /// The extra 4 clocks an aborted <b>read</b> costs. The microcode's faulting state charges its own
    /// 4 and then 4 more for the cycle it abandons (MAME's <c>if(m_aob &amp; 1) { m_icount -= 4; }</c>
    /// after the state's own charge), so an odd-address read is 8 clocks in total, while an odd-address
    /// write is 4: the abort replaces the write's state. <see cref="Cycle"/> charges the abort and its
    /// record for every family, and the state's 4 is the shape's own business — a scripted family pays
    /// it here, the shape table (<c>M68000.Timing.cs</c>) already carries it in its rows because it was
    /// measured on records that include it. Measured: 7 377 scripted records of the two-operand longs
    /// were exactly 4 short without it, and 6 922 table-charged ones were exactly 4 short <em>with</em>
    /// it, which is the same fact from the other side.
    /// </summary>
    async SimTask ChargeAbortedReadAsync()
    {
        if (_addressError)
        {
            await ClocksAsync(4);
        }
    }

    // ---- NanoStore: the bit-number decoder and the address adder's transfers ------------------
    // Both are the die's, and both are *derived* in ADR 0015 §4's sense: a decoder has no state, and
    // an adder transfer is a verb, not a latch. They are methods so that the scripts say "the bit
    // number became a one-hot line" and "the adder stepped by two" instead of open-coding a shift and
    // an increment.

    /// <summary>
    /// "the DCR 4→16 decoder turns the bit number into a one-hot line" (§6.2).
    /// `DCR` — the bit-number decoder: four bits in, one line of sixteen out (sheet 01's `BIT#`/`BIT`).
    /// The word it drives is the sixteen-bit operand's; a data-register bit operation is 32 bits wide and
    /// shifts its own value, which is why this is not used there.
    /// </summary>
    static ushort Decoder4To16(int bit) => (ushort)(1 << (bit & 15));

    /// <summary>
    /// "the branch variable d4 exposes one of its bits" (§6.2).
    /// `DCR ← the bit number` — the head states' latch (`m_dcr = m_da[rx]` in `btsr1`/`bcsr1`/
    /// `bclr1`/`btsi1`, and in the addressing class's read for the memory forms). The number is the
    /// decoder's input; its bit 4 is the branch unit's `d4`, which picks the word. A word, not a byte,
    /// because MAME's latch is one and the listing reads it as one (`m_dcr & 0x10`, `m_dcr & 15`,
    /// `m_dcr & 7`).
    /// </summary>
    void DcrEquals(uint bitNumber) => _dcr = (ushort)bitNumber;

    /// <summary>
    /// "A small constants ROM feeds the adder directly — the values 0, ±1, ±2, +4 and the instruction size — so address arithmetic needs no bus traffic" (§10.1).
    /// `AU ← AU + constant` — the constants ROM's value into the adder. One statement on the field, so
    /// it inlines; the deltas are the ROM's own, so a caller cannot pass a step the part does not hold.
    /// </summary>
    void AuPlus(AuConstant constant) => _au = (uint)((int)_au + (int)constant);

    /// <summary>
    /// "A step past one word is +2 rather than +1 because the ROM holds bytes" (§10.1).
    /// The constants ROM's **instruction size** entry, as an address step: one byte, two for a word, four
    /// for a long — and **two for a byte on `A7`**, whose byte forms move a whole word so the stack pointer
    /// stays even (the die's `no_sp_align`, and row 48's measurement). One name, because three sites used
    /// to spell it and one of them had forgotten the stack rule.
    /// </summary>
    static uint ConstInstructionSize(int index, int size) =>
        (uint)(size == 0 && index == 7 ? 2 : SizeBytes(size));

    /// <summary>
    /// "continues at the address the operand gives; pushes nothing" (§5.5).
    /// `AU ← AT` — the adder taking the address temporary (a jump's target, a refill).
    /// </summary>
    void AuEqualsAt() => _au = _at;

    /// <summary>
    /// "an instruction's length is not fixed: one opcode plus 0–2 extension words per operand that needs one" (§4).
    /// `m_at = m_au` at an instruction's first state: the decode latches the instruction's own address,
    /// which is four bytes behind the adder at the boundary — `IRD` holds the opcode at <c>_au − 4</c> and
    /// <c>IR</c> the word behind it at <c>_au − 2</c> (#195; the die's entry states all begin with it, and
    /// it is what a group-1/2 frame's "instruction's own address" and every PC-relative base reads).
    /// </summary>
    void AtEqualsConsumed() => _at = _au - 4;

    /// <summary>
    /// "the address adder AU is the loop counter, loaded with the constant 15 from the field translation unit" (§6.2).
    /// `AT ← AU` — the address temporary latching the adder (`mulr1`'s <c>m_at = m_au</c>), which is how
    /// a loop saves the position it is about to spend on counting: the die protects the program counter by
    /// keeping it in AT and copying it back into `m_pc` inside the loop (<c>mulm4</c>'s
    /// <c>set_16l(m_pc, m_at)</c>); this core keeps it in `_at` and puts it back in the adder at the exit.
    /// </summary>
    void AtEqualsAu() => _at = _au;

    /// <summary>
    /// "loaded with the constant 15 from the field translation unit" (§6.2).
    /// `AU ← ext32(FTU)` — the adder taking the field register's value, which is how the die loads a
    /// loop's trip count into its counter (`mulr1`'s <c>m_au = ext32(m_ftu)</c>, fed by the constants
    /// ROM). The narrow FTU gives the constant its one home, so a loop's 15 is a transfer and not a
    /// literal in the microcode's text.
    /// </summary>
    void AuEqualsFtu() => _au = (uint)(short)_ftu;

    /// <summary>
    /// "the branch condition auz tests AU = 0 on its six low bits" (§6.2).
    /// `m_au = m_au - 1` — the counter's own step (`mulm4`). Not <see cref="AuPlus"/>: that one steps in
    /// *words*, and a loop counts in units.
    /// </summary>
    void AuMinusOne() => _au--;

    /// <summary>
    /// "AU counts down from −2 by 2, and six bits end the loop after 31 iterations" (§6.2).
    /// `m_au = m_au + 1` — the unit step's other direction: a divide loads `ftu + 1` (sixteen
    /// iterations for sixteen quotient bits), which is the adder's arithmetic on the field register's
    /// constant and not a second literal.
    /// </summary>
    void AuPlusOne() => _au++;

    /// <summary>
    /// "a register count is taken modulo 64" (§5.4).
    /// `AU ← ext32(m_da[rx])` — the adder taking a data register whole: the shift families' register
    /// form loads its count this way (`sriw1`/`sril1`), and the six-bit test below masks it to the
    /// ISA's `Dn &amp; 63` by itself — a count of 64 reads as zero and spends no state, which is the
    /// mod-64 rule falling out of the counter's shape rather than out of a clause.
    /// </summary>
    void AuEqualsDataRegister(int register) => _au = _d[register];

    /// <summary>
    /// "A count of 8 is encoded as 0, and a register count is taken modulo 64" (§5.4).
    /// The shift families' counted run — `srrw1`…`srrw3`, the same three states in all eight — with the
    /// count in the **address adder**, as the die has it: `srrw1` latches the position and loads the
    /// counter (`m_au = ext32(m_ftu)` for an immediate, `ext32(m_da[rx])` for a register), `srrw2`
    /// tests `!(m_au &amp; 0x3f)` and steps it by one, `srrw3` repeats the test, the step and one
    /// column-4 place of the row's cell with 2 clocks a turn, and `nbcr3` restores the adder
    /// (`m_au = m_pc + 2` — the latch, `AT ← AU` before the load, gives it back here).
    /// <para><paramref name="countRegister"/> is the register form's `rx`; null means the immediate,
    /// whose count is in the field register (`<paramref name="fieldConstant"/>`, 1–8 with 0 read as 8
    /// by the caller). The turn count is the test's, not an integer's: a count of zero runs no turn,
    /// and the last turn shifts before the test that ends the run — which is why the shift happens on
    /// the turn the test fires.</para>
    /// </summary>
    async SimTask ShiftRunAsync(AluRow row, int? countRegister, int fieldConstant)
    {
        AtEqualsAu();                                   // srrw1's m_pc = m_au, kept in AT

        if (countRegister is int rx)
        {
            AuEqualsDataRegister(rx);                   // sriw1 — m_au = ext32(m_da[rx])
        }
        else
        {
            FtuConstant(fieldConstant);
            AuEqualsFtu();                              // srrw1 — m_au = ext32(m_ftu)
        }

        bool done = Branch(BranchCondition.Auz).Level;   // srrw2 — m_t = !(m_au & 0x3f)
        AuMinusOne();                                   // srrw2 — m_au = m_au - 1 (dead when done)

        while (!done)
        {
            bool last = Branch(BranchCondition.Auz).Level;   // srrw3 — the test comes first
            AuMinusOne();
            Alu(row, AluColumn.Four, _aluo);                  // srrw3 — one place of the row's shift
            await IdleAsync();                                // srrw3 — 2 clocks a turn
            done = last;
        }

        AuEqualsAt();                                   // nbcr3 — m_au = m_pc + 2
    }

    /// <summary>
    /// "the address pushed by an exception is the address of the instruction after the one running" (§1.4).
    /// Whether the instruction moved the pipeline past the boundary it began at — #76's <c>refetched</c>
    /// column, and a comparison of two registers rather than a field (#87). The boundary it began at is
    /// <c>AT + 4</c>: the decode declares `AT` on the opcode's word (`AtEqualsConsumed`) and the
    /// boundary's next read is two words past it; the one it left is <see cref="BoundaryPosition"/>. A
    /// loop that latched its own position in `AT` (`AtEqualsAu`, the shifts and the multiplies) reads 0
    /// where the deleted field read 1 — 61 694 of the corpus's 317 500 records, the one reading this
    /// ticket's instrument moved on.
    /// </summary>
    bool StreamMoved => BoundaryPosition != _at + 4;

    /// <summary>
    /// "what goes out on A0–A23" (§5.2).
    /// `AOB ← address` — the address buffer taking what goes out on `A1–A23`.
    /// </summary>
    void LatchAob(uint address) => _aob = address;

    /// <summary>
    /// "pulses the RESET pin for 124 clocks to reset external devices; the CPU's own registers are untouched" (§5.5).
    /// `m_reset_cb(1)` / `m_reset_cb(0)` — the <c>RESET</c> instruction's drive of the part's `/RESET`
    /// output: <c>rset2</c> asserts it when the countdown starts, <c>rset5</c> releases it in the state
    /// that issues the instruction's one read, 124 clocks later. One record per edge, at the instant the
    /// state makes it, so a peripheral's reset input is a level it can read (`Pins.RESET`) and a change
    /// it can be woken by (owner's ruling on #92). The *input* side of the pin — the reset network
    /// pulling the line at power-on — is still the host's, since that network is not a chip
    /// (`design/crossings.md`).
    /// </summary>
    void DriveReset(bool asserted) => Write(Clock, Wires.Reset, 0x1, (ushort)(asserted ? 1 : 0));

    /// <summary>
    /// "is measured from the address of its own extension word, not from the next instruction" (§1.4).
    /// The address of the word the instruction has just consumed — **the PC-relative operand's base**,
    /// and the one position the die keeps in <c>m_pc</c> rather than deriving from the adder. The adder
    /// holds the *next* read (#195), so the word a pop consumed is two bytes behind the read-ahead the
    /// pop itself issued: a <see cref="FetchAsync"/> pop leaves the head at <c>_au − 4</c>, and a free pop
    /// (<see cref="JumpWordAsync"/>, no read behind it) or a queue-word read that consumed the word it
    /// fetched leaves it at <c>_au − 2</c>.
    /// <para>
    /// Measured: these sites written as the fetch-state register cost **604 records over 13 files**
    /// (`ADD.b`, `AND.b`, `BTST`, `CMP.b`, `LEA`, `MOVE.b`, `MOVEM.l`/`.w`, `MOVEtoCCR`, `MOVEtoSR`, `OR.b`,
    /// `PEA`, `SUB.b`) — the shapes that prefetch before they compute the operand.
    /// </para>
    /// </summary>
    uint ConsumedAddress => _freePop ? _au - 2 : _au - 4;

    /// <summary>
    /// "PC always points at the next word to be fetched, not at the instruction being executed" (§1.4).
    /// The position **at a boundary**, where the closing shift has moved `_irc` into the queue's head
    /// without moving the adder: the head is at <c>_au − 4</c> and the next read is the adder itself.
    /// This is what the `--clocks` frame columns report (the adder on 260 664 clean records, and two bytes
    /// higher on the 1 230 `STOP` records, whose seam rolls the adder back to the opcode's own position —
    /// the machine's loop keeps the successor, so the rollback is two bytes and the read position is
    /// <c>_au + 2</c> there).
    /// </summary>
    uint BoundaryPosition => _au + (_stopped ? 2u : 0u);

    // ---- NanoStore: PREN, the encoder that walks MOVEM's list --------------------------------
    // MOVEM is not a loop over a counter: the **list is the loop's state**. PREN holds the mask, its
    // lowest set line is the register this turn transfers, and the nanocode's `reset pren` clears that
    // line — so the exit test is the mask's own zero (MAME's `m_t = !m_movemr`) and there is no counter
    // to get wrong. Measured on the family: both files, 5 000 records, were already green on both
    // columns before the walk was expressed this way, and the expression moved nothing — which is the
    // proof that the mask *was* the whole state (#92).

    /// <summary>
    /// "MOVEM — the priority encoder PREN walks the register mask" (§6.2).
    /// `PREN ← list` — the list word off the bus into the encoder (`stmr1`'s `m_movemr = m_dbin`).
    /// </summary>
    void LoadPren(ushort list) => _pren = list;

    /// <summary>
    /// "the mask is a word: bit 0 = D0 … bit 7 = D7, bit 8 = A0 … bit 15 = A7" (§5.1).
    /// Whether the walk is over: every line of the list has been taken (`m_t = !m_movemr`).
    /// </summary>
    bool PrenEmpty => _pren == 0;

    /// <summary>
    /// "the nanocode keyword reset pren advances it" (§6.2).
    /// `reset pren` — the encoder answers the number of its **lowest set line** and clears that line from
    /// the list: the register this turn transfers. An empty list answers line 0 (MAME's `countr_zero`
    /// clamps the 32 it returns), which the walk's own exit test has already excluded — the clamp is kept
    /// here so the atom is the encoder and not a caller's convention.
    /// </summary>
    int StepPren()
    {
        int line = System.Numerics.BitOperations.TrailingZeroCount(_pren);
        if (line > 15) line = 0;
        _pren = (ushort)(_pren & ~(1 << line));
        return line;
    }

    /// <summary>
    // ---- NanoStore: the FTU, the fields a script reads instead of re-shifting the opcode -----------
    // ADR 0015 §10 lists `FTU` as what replaces "the `size`/`mode`/`reg` locals", and §5.2 gives the die's
    // register F four sources: SR, IR, IPL and a vector. The narrow FTU of the owner's ruling holds the
    // three encoding fields and the vector; the decode writes the fields once per instruction (from
    // `IRD`, which is what the PLAs key on) and a script reads them, so nothing below re-derives
    // `(op >> 6) & 3`.

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The instruction's size field, as decoded (`IRD`'s bits 7–6).
    /// </summary>
    int FtuSize => (_ftu >> 14) & 0x3;

    /// <summary>
    /// "the mode and the register supplying the base form one unit" (§3).
    /// The instruction's effective-address mode field, as decoded (`IRD`'s bits 5–3).
    /// </summary>
    int FtuMode => (_ftu >> 11) & 0x7;

    /// <summary>
    /// "Twelve exist, all encoded in a single 6-bit field (mmm:rrr)" (§3).
    /// The instruction's register field, as decoded (`IRD`'s bits 2–0).
    /// </summary>
    int FtuRegister => (_ftu >> 8) & 0x7;

    /// <summary>
    /// "4 × vector is the address, so the whole table is 1 KB at address 0" (§6.1).
    /// `m_ftu` as the exception logic reads it: the vector a `TRAP`, a fault or an interrupt supplied.
    /// </summary>
    int FtuVector => _ftu & 0xFF;

    /// <summary>
    /// "SR/IR/IPL/vector/immediate field source; can write SR or CCR" (§5.2).
    /// The decode's write: the instruction's three encoding fields — `A2`/`A3`'s terms over `IRD` — into
    /// the field register. They are the encoding's **low byte in order** (size 7–6, mode 5–3, register
    /// 2–0), so the PLA's output is that byte and the latch is one shift into the high half; the layout
    /// above is exactly this packing, which is why the accessors are masks and not re-derivations. One
    /// instruction, one shift — the cost G8 can see.
    /// </summary>
    void SetFtu(ushort opcode) => _ftu = (ushort)(opcode << 8);

    /// <summary>
    /// "the index selecting one vector; its address is number × 4" (§0.4).
    /// `vector → FTU` — the exception's vector latched where the entry reads it (`tvn_to_ftu`).
    /// </summary>
    void VectorToFtu(int vector) => _ftu = (ushort)((_ftu & 0xFF00) | (vector & 0xFF));

    /// <summary>
    /// `const → FTU` — the nanocode's `const_to_ftu` mid-state field (`nanox(nano, 39, 4) == 1`; MAME's
    /// `set_ftu_const()` is `m_ftu = 0x0f`) putting a constant into the field register. The microcode loads
    /// exactly two values: **15**, the five variable-time families' trip count (a multiply's sixteen
    /// rotates divide it into its sixteen bits), and **0**, which the reset stages before its countdown
    /// starts (`rset1`). The value is the listing's own constant, visible at each of the four call sites.
    /// <para>**This is not the adder's constants ROM.** That one is <see cref="AuConstant"/> — a different
    /// nanocode field, feeding `AU`, with the entries ±1/±2/+4. Neither 15 nor 0 is one of its entries;
    /// conflating the two paths is what made this atom look like the ROM. No vendored file sets these
    /// values — 15 is the one brute-forced against the corpus's clocks (§6.2's finding, `#91`).</para>
    /// </summary>
    void FtuConstant(int value) => _ftu = (ushort)value;

    /// <summary>
    /// "except with the pre-decrement destination, where bit 0 is A7 and the bits run the other way" (§5.1).
    /// `reset pren` on the predecrement list, which the encoder reads from its other end:
    /// stored **reversed** (`movem.l d2-d7/a2-a6,-(sp)` is `0x48E7 0x3F3E` where the other modes write
    /// `0x7CFC`), so line 0 is register 15 and the line's complement *is* the register. MAME's
    /// `step_movem_predec` and its `r ^ 0xf` — one encoder, one list, two directions of travel.
    /// </summary>
    int StepPrenReversed() => StepPren() ^ 0xF;

    // ---- NanoStore: the sixteen-bit ALU of the variable-time families --------------------------
    //
    // MULU, MULS, DIVU and DIVS are not operations, they are *algorithms the sequencer iterates*. The
    // 68000 has no multiplier and no divider — a 16x16->32 array multiplier and a 32/16 divider would
    // have been a large, slow block on a chip that already had no cache and 68 000 transistors — so
    // Motorola spent microcode instead, and the instruction's own timing table became a formula for the
    // loop's length (38 + 2n for a multiply, a range for a divide) rather than a number. Every
    // micro-state costs two clocks, four when it touches the bus, so the clocks here are the states
    // actually executed: that is why these four families are scripted as loops (MultiplyAsync,
    // DivideUnsignedAsync, DivideSignedAsync) and why their ledger in M68000.Timing.cs is zero. A wrong
    // value in this block would necessarily be a wrong clock, and a wrong clock a wrong value.
    //
    // The loops need the chip's own registers, kept alive across states the way MAME keeps them
    // (research/vendor/m68000/m68000.h), so they are fields and not locals:
    //   m_aluo   the ALU's output latch — where sr_nzvc reads its flags, and the high half of the pair
    //   m_alub   the second operand: the multiplicand (MUL) and the divisor (DIV)
    //   m_alue   the ALU's other persistent operand: the multiplier's shift register, then the
    //            quotient's — the low half of the pair, in both directions
    //   m_isr    the flags of the operation just run; SrNzvc copies them into SR, and SrNzvcU only ever
    //            clears Z — which is how a clear-only flag carries "the result is zero" across a whole
    //            loop
    //   (in the scripts) m_at, a thirty-two-bit scratch with settable halves, and m_au, the loop's
    //            counter, loaded from the instruction's timing constant
    //
    // Every operation below is transcribed from the C++, where the operands are sixteen bits wide, and
    // the masks are semantics rather than hygiene: `a << 17` on a sixteen-bit operand is how the
    // divide's pair shifts left, and a transcription that widened m_alue to thirty-two bits produced
    // garbage on every record.

    /// <summary>
    /// "The ALU and condition-code control block is arranged as a matrix of 15 rows and 5 columns" (§10.2).
    /// <c>alu_and</c> — a bitwise and; V and C fall to the state's flag update, not here.
    /// </summary>
    /// <remarks>
    /// The loops use it for two things that are not ands at all. <c>alu_and(Dn, 0)</c> is how a multiply
    /// says "the accumulator starts at zero" before its first add — which is what lets the loop's
    /// clear-only Z end up meaning "the whole product is zero". And <c>alu_and(x, 0xFFFF)</c> is "put x
    /// in the latch and give me its N and Z": a move that sets flags, which the divide uses every time it
    /// has to restore a value's flags without arithmetising it.
    /// </remarks>
    void AluAnd16(uint a, uint b)
    {
        uint r = (b & a) & 0xFFFF;
        _isr = (ushort)(_sr & FlagX);
        if (r == 0)
        {
            _isr |= FlagZ;
        }

        if ((r & 0x8000) != 0)
        {
            _isr |= FlagN;
        }

        _aluo = r;
    }

    /// <summary>
    /// "Two 16-bit arithmetic units (AUH in the High section, AUL in the Low section) and one 16-bit ALU in the Data section" (§10.1).
    /// <c>alu_add</c> — <c>b + a</c>, sixteen bits, with the carry out and the signed overflow.
    /// </summary>
    /// <remarks>
    /// The carry out of bit 15 lands in C and in X, and in the multiply it is load-bearing: the
    /// accumulator is only the high half of a thirty-two-bit register, so the bit that falls off its top
    /// is caught in C and put straight back by the following rotate (AluRoxr32mu reads C and shifts it in
    /// at bit 31). That round trip, once per multiplier bit, is the multiply's whole column arithmetic.
    /// </remarks>
    void AluAdd16(uint a, uint b)
    {
        a &= 0xFFFF;
        b &= 0xFFFF;
        uint r = b + a;
        _isr = 0;
        if ((r & 0xFFFF) == 0)
        {
            _isr |= FlagZ;
        }

        if ((r & 0x8000) != 0)
        {
            _isr |= FlagN;
        }

        if ((r & 0x10000) != 0)
        {
            _isr |= (ushort)(FlagX | FlagC);
        }

        if ((((b & a & ~r) | (~b & ~a & r)) & 0x8000) != 0)
        {
            _isr |= FlagV;
        }

        _aluo = r & 0xFFFF;
    }

    /// <summary>
    /// "A − B" (§10.2).
    /// <c>alu_sub</c> — <c>b − a</c>: the microcode's argument order for every subtract here.
    /// </summary>
    /// <remarks>
    /// Read the order carefully: the listing's <c>alu_sub(m_alub, m_aluo)</c> means
    /// <c>m_aluo − m_alub</c> — remainder minus divisor, not the other way round — and the borrow it
    /// leaves in C is the divide's per-bit decision (borrow means restore, quotient bit 0) as well as,
    /// in the prologue, the overflow test (no borrow means the quotient will not fit).
    /// </remarks>
    void AluSub16(uint a, uint b)
    {
        a &= 0xFFFF;
        b &= 0xFFFF;
        uint r = b - a;
        _isr = 0;
        if ((r & 0xFFFF) == 0)
        {
            _isr |= FlagZ;
        }

        if ((r & 0x8000) != 0)
        {
            _isr |= FlagN;
        }

        if ((r & 0x10000) != 0)
        {
            _isr |= (ushort)(FlagX | FlagC);
        }

        if ((((b & ~a & ~r) | (~b & a & r)) & 0x8000) != 0)
        {
            _isr |= FlagV;
        }

        _aluo = r & 0xFFFF;
    }

    /// <summary>
    /// "A − B − IC" (§10.2).
    /// <c>alu_subc</c> — the same, with the latch's own carry as a borrow in.
    /// </summary>
    /// <remarks>
    /// The borrow chain is what the signed divide's prologue needs: complementing a thirty-two-bit
    /// dividend means complementing its low word (setting the carry) and then its high word *with that
    /// carry*, which is one borrow-carrying subtract rather than an add of one.
    /// </remarks>
    void AluSubC16(uint a, uint b)
    {
        a &= 0xFFFF;
        b &= 0xFFFF;
        uint r = b - a - (uint)((_isr & FlagC) != 0 ? 1 : 0);
        _isr = 0;
        if ((r & 0xFFFF) == 0)
        {
            _isr |= FlagZ;
        }

        if ((r & 0x8000) != 0)
        {
            _isr |= FlagN;
        }

        if ((r & 0x10000) != 0)
        {
            _isr |= (ushort)(FlagX | FlagC);
        }

        if ((((b & ~a & ~r) | (~b & a & r)) & 0x8000) != 0)
        {
            _isr |= FlagV;
        }

        _aluo = r & 0xFFFF;
    }

    /// <summary>
    /// "if the quotient does not fit in 16 bits: V=1 and D0 is left untouched" (§5.2).
    /// <c>alu_over</c> — a divide's overflow exit: <b>N and V set</b>, and Z and C cleared by the
    /// state's flag update. The manuals say V; the corpus's records for both divides carry `0x0A`
    /// (`aN` and `aV`) on all 1 459 overflow records.
    /// </summary>
    void AluOver()
    {
        _isr = (ushort)(FlagV | FlagN);
        _aluo = 0;
    }

    /// <summary>
    /// "quotient into the low word, remainder into the high word" (§5.2).
    /// <c>alu_sla0</c> / <c>alu_sla1</c> — the divide's shift of the <c>(m_aluo:m_alue)</c> pair one
    /// bit left, with <paramref name="bit"/> shifted into the bottom. X is carried through and the
    /// bit shifted out of the top becomes C.
    /// </summary>
    /// <remarks>
    /// This one state is the "bring down the next bit, and double the remainder" step of long division.
    /// The pair holds the remainder in its high half and the dividend's remaining bits in its low half,
    /// so a left shift doubles the remainder in place *and* slides the next dividend bit up into it —
    /// free, because the dividend is already in the register. The bit the shift pushes in at the bottom
    /// is the previous comparison's quotient bit, so the same shift also assembles the quotient in the
    /// low half's tail. <c>a &lt;&lt; 17</c> is the pair's shift (the high half is worth 2^16, so its bits
    /// move up one place), the bit out of the top becomes C, and Z is the pair read whole.
    /// </remarks>
    void AluSla(uint bit)
    {
        uint a = _aluo & 0xFFFF;
        uint r = ((a << 17) | ((_alue & 0xFFFF) << 1) | (bit & 1));
        _isr = (ushort)(_sr & FlagX);
        if (r == 0)
        {
            _isr |= FlagZ;
        }

        if ((r & 0x80000000) != 0)
        {
            _isr |= FlagN;
        }

        if ((a & 0x8000) != 0)
        {
            _isr |= FlagC;
        }

        _alue = r & 0xFFFF;
        _aluo = (r >> 16) & 0xFFFF;
    }

    /// <summary>
    /// "A & (B LSR 1)" (§10.2).
    /// <c>alu_roxr32mu</c> — MULU's rotate: the <c>(m_aluo:m_alue)</c> pair right one bit, the carry in
    /// at the top. This is the shift register the unsigned multiply accumulates in: the multiplier
    /// leaves through the bottom while the partial product comes in at the top, which is why the
    /// product's low half ends up in <c>m_alue</c> and its high half in <c>m_aluo</c>.
    /// </summary>
    /// <remarks>
    /// The pair P = (accumulator : remaining multiplier) is the multiply's entire state, and the loop is
    /// the recurrence <c>P = floor((P + b·M·2^16) / 2)</c> from <c>P0 = Q</c>: each rotate halves the
    /// register, so the add's weight shrinks to the bit's own place and after sixteen of them the
    /// accumulator has absorbed exactly <c>sum(b_i·M·2^i) = M·Q</c>. The multiplier's bits are consumed
    /// one per rotate — which is why the caller's branch tests bit 1 and not bit 0, bit 0 having gone by
    /// in the previous rotate — and the low half is left holding what remains of the multiplier, i.e. the
    /// product's low sixteen bits. That is why mulm6 can store the pair whole.
    /// </remarks>
    void AluRoxr32mu()
    {
        uint a = _aluo & 0xFFFF;
        uint r = ((a << 15) | ((_alue & 0xFFFF) >> 1) | ((_sr & FlagC) != 0 ? 0x80000000u : 0u));
        _isr = 0;
        if ((a & 1) != 0)
        {
            _isr |= FlagX;
        }

        if ((r & 0x80000000) != 0)
        {
            _isr |= FlagN;
        }

        if ((r & 0xFFFF0000) == 0)
        {
            _isr |= FlagZ;
        }

        _aluo = (r >> 16) & 0xFFFF;
        _alue = r & 0xFFFF;
    }

    /// <summary>
    /// "MUL — A − B | A + B | A & (B LSR 1)" (§10.2).
    /// <c>alu_roxr32ms</c> — MULS's rotate: the same shift register, but the bit shifted in is a copy of
    /// the product's sign (Booth's recoding), read off N and V as the C++ does.
    /// </summary>
    /// <remarks>
    /// The sign shifted in is <c>N xor V</c> — the accumulator's true sign even when the sixteen-bit add
    /// just overflowed, which is why the C++ tests for exactly one of the two. That single change is what
    /// makes the multiplier a *signed* bit string: a negative multiplier's infinite run of leading 1s is
    /// sign-extended into the register instead of being truncated at sixteen bits, so Booth's digits
    /// (<c>d_i = b_i − b_(i−1)</c>) terminate instead of accumulating forever — and it is the only reason
    /// MULS needs a subtract state at all.
    /// </remarks>
    void AluRoxr32ms()
    {
        uint a = _aluo & 0xFFFF;
        uint nv = (uint)(_isr & (FlagN | FlagV));
        uint r = ((a << 15)
                  | ((_alue & 0xFFFF) >> 1)
                  | (nv == FlagN || nv == FlagV ? 0x80000000u : 0u));
        _isr = 0;
        if ((a & 1) != 0)
        {
            _isr |= FlagX;
        }

        if ((r & 0x80000000) != 0)
        {
            _isr |= FlagN;
        }

        if ((r & 0xFFFF0000) == 0)
        {
            _isr |= FlagZ;
        }

        _aluo = (r >> 16) & 0xFFFF;
        _alue = r & 0xFFFF;
    }

    /// <summary>
    /// "MULU <ea>,Dn — unsigned 16×16 → 32-bit product, left in Dn" (§5.2).
    /// `mulm4` — the multiply's loop state as the matrix lays it out: **row 7, column 4** (`roxr`), at the
    /// width the instruction's `is_mul` info bit selects. `aluname()` appends `32mu`/`32ms` for that bit
    /// (`m68000gen.py`:2054), so the pair's rotate is a *variant of the cell*, not a column of its own:
    /// `alu_roxr32mu` for MULU, `alu_roxr32ms` for MULS. The flag write is the cell's own mask, `NZVC`
    /// with `Z` clear-only — the listing's `sr_nzvc_u` on `mulm4`, which is what makes a clear-only flag
    /// carry "the whole product is zero" across the run.
    /// </summary>
    void AluMulRotate(bool signed)
    {
        if (signed)
        {
            AluRoxr32ms();
        }
        else
        {
            AluRoxr32mu();
        }

        FlagWrite(AluCell(AluRow.R7, AluColumn.Four).Flags, clearOnlyZ: true);
    }

    /// <summary>
    /// "the flags of §0.1 — drive Bcc, Scc, DBcc and every carry chain" (§1.2).
    /// <c>sr_nzvc</c> — N, Z, V and C from the latch; X untouched. MULU/MULS and DIVU/DIVS set the
    /// flags once per state this way, so a reader can follow the listing's <c>sr_*</c> calls.
    /// </summary>
    void SrNzvc() =>
        _sr = (ushort)((_sr & ~(FlagN | FlagZ | FlagV | FlagC)) | (_isr & (FlagN | FlagZ | FlagV | FlagC)));

    /// <summary>
    /// "they only clear it when the result is non-zero" (§5.2).
    /// <c>sr_nzvc_u</c> — the same, except that **Z can only be cleared**: the multiply's loop starts
    /// with Z set and clears it as soon as a partial product is non-zero, and the divide's mantissa
    /// shifts keep the Z of the whole computation. `~FlagZ` has the Z bit *clear*, which is what makes
    /// the C++ expression below a clear-only update (it is easy to read as a no-op — it is not).
    /// </summary>
    void SrNzvcU() =>
        _sr = (ushort)(((_sr & ~(FlagN | FlagV | FlagC) & (_isr | unchecked((ushort)~FlagZ)))
                        | (_isr & (FlagN | FlagV | FlagC))) & 0xFFFF);

    // ---- NanoStore: the ALU's matrix (`m68000-silicon-implementation.md` §10.2) -------------------
    //
    // The die's ALU and condition-code control block is an **array of cells**: the row comes from the
    // instruction word through a PLA (`m68000gen.py`'s `alu_row`, 1011–1076), the column from three
    // nanocode bits (`alu_column`, 1157 — the `NIF0`–`NIF2` lines), and each cell is an operation plus
    // the flags it writes. `AluCell` is that array transcribed — 16 rows × 8 column lines, 93 cells
    // with a body, every one of them from `alu_ops`/`alu_masks` and named after the dump's operations.
    // `Alu` runs a cell: the operation into the latch, the cell's mask into the status word.
    //
    // Four facts about the array, each from the dump and each load-bearing here:
    //   · the column lines are **eight**, because the field is three bits; the patent's five columns are
    //     `One`..`Five`, and `Six`/`Seven` are the extra lines of the **doubled column 1** (the dump
    //     repeats the row's operation there for rows 12–15);
    //   · the flag mask is per **cell**, not per operation — the same `sub` writes XNZVC in `R5` and
    //     NZVC in `R6`, which is how a comparison leaves X alone without a second operation, and `R13`'s
    //     column 1 writes Z alone, which is the bit-test rule;
    //   · **column 1's finish pass writes N and Z only** (the dump's second mask set differs from the
    //     first in that column alone, every row but `R7`) — the patent's "column 1 doubled by the
    //     initiate/finish bit": a 32-bit result's flags are the low word's XNZVC, then the high word's
    //     N|Z with Z clear-only;
    //   · `R15`'s column 2 writes **no** flags (an `or` with mask 0) — `CLR`, `NEG`, `NOT` and `Scc`
    //     use the row's operation and leave the codes alone. That is `INHCC`'s row.

    /// <summary>
    /// The matrix's rows — the instruction word's PLA (`alu_row`). The comment on each is the row's own
    /// signature out of the dump: `column:operation/mask`, so a reader can check a row against
    /// `alu_ops`/`alu_masks` without opening the generator. `R0` is "no row": LEA, PEA, JMP, MOVEM and
    /// the branches use the ALU only as a bus pass.
    /// </summary>
    internal enum AluRow : byte
    {
        R0,        // One:and/0x0f, Five:ext/0x00
        R1,        // One:and/0x0f, Two:sub/0x0f, Three:subc/0x0f, Four:sla0/0x00, Five:over/0x0f, Six:sla1/0x00
        R2,        // One:and/0x0f, Two:add/0x1f, Three:addc/0x1f, Four:asr/0x1f, Five:ext/0x00
        R3,        // One:and/0x0f, Two:abcd/0x1f, Three:add/0x1f, Four:asl/0x1f, Five:ext/0x00
        R4,        // One:and/0x0f, Two:and/0x0f, Three:and/0x0f, Four:lsl/0x1f, Five:ext/0x00, Six:and/0x00, Seven:and/0x00
        R5,        // One:and/0x0f, Two:sub/0x1f, Three:subc/0x1f, Four:lsr/0x1f, Five:ext/0x00
        R6,        // One:and/0x0f, Two:sub/0x0f, Three:subc/0x0f, Four:lsr/0x00, Five:ext/0x00
        R7,        // One:and/0x0f, Two:sub/0x0f, Three:add/0x0f, Four:roxr/0x0f, Five:ext/0x00
        R8,        // One:and/0x0f, Two:ext/0x0f, Three:and/0x0f, Four:roxr/0x1f, Five:ext/0x00
        R9,        // One:and/0x0f, Two:sbcd/0x1f, Three:sbcd/0x1f, Four:rol/0x0f, Five:ext/0x00
        R10,        // One:and/0x0f, Two:subx/0x1f, Three:subc/0x1f, Four:ror/0x0f, Five:ext/0x00
        R11,        // One:and/0x0f, Two:not/0x0f, Three:not/0x0f, Four:roxl/0x1f, Five:ext/0x00
        R12,        // One:and/0x0f, Two:addx/0x1f, Three:addx/0x1f, Four:addx/0x00, Five:ext/0x00, Six:addx/0x00, Seven:addx/0x00
        R13,        // One:and/0x04, Two:eor/0x0f, Three:eor/0x0f, Four:eor/0x00, Five:ext/0x00, Six:eor/0x00, Seven:eor/0x00
        R14,        // One:and/0x04, Two:or/0x0f, Three:or/0x0f, Four:eor/0x00, Five:ext/0x00, Six:or/0x00, Seven:or/0x00
        R15,        // One:and/0x0f, Two:or/0x00, Three:add/0x00, Four:or/0x00, Five:ext/0x00, Six:or/0x00, Seven:or/0x00
    }

    /// <summary>
    /// The matrix's column lines — the nanocode's three `NIF` bits, indexed as the field encodes them
    /// (0 = no line driven, so the ALU register is not updated).
    /// </summary>
    internal enum AluColumn : byte
    {
        None,
        One,        // the A&B width pass: a 32-bit value's low word, and its XNZVC
        Two,        // the row's primary operation
        Three,      // the same operation with the carry in (`addc`/`subc`)
        Four,       // the row's shift, or column 4+1 (the divide's quotient bit)
        Five,       // `ext` — a byte sign-extended into the word (and `over` in row 1)
        Six,        // the doubled column 1, first of the dump's extra lines
        Seven       // the doubled column 1, second
    }

    /// <summary>The dump's operation set (`alu_opnames`, 24 answers plus `none`), and the one variant the
    /// dump's *generator* selects rather than its table: `AndX` is `alu_andx` — `and` with the carry
    /// into `C` from `X` — which `m68000gen.py` reaches through `ALUInfo.is_rox_and` for rows 8 and 11
    /// at column 1 (`alu_column == 1 and (alu_row == 8 or alu_row == 11)`). It is a distinct function,
    /// not a rename: `ROXL`/`ROXR` at a count of zero leave `C` holding `X`, and only the `andx` pass
    /// gives that (`sr_nzvc` on a plain `and` clears `C`).</summary>
    internal enum AluOp : byte
    {
        None, And, Sub, SubX, Add, Ext, Sbcd, Not, Or, Eor, SubC, AddC,
        AddX, Asl, Asr, Lsl, Lsr, Rol, Ror, Roxl, Roxr, Sla0, Sla1, Abcd, Over, AndX
    }

    /// <summary>
    /// "Each cell holds an operation plus a five-character condition-code assignment in the order X N Z V C" (§10.2).
    /// One cell of the array: its operation and the status bits it writes, straight from `alu_ops` and
    /// `alu_masks`. `AluCell` is a switch and not a table (ADR 0015 §10): the ROM's content is the code,
    /// and each arm names the operation and the flags the die's cell holds.
    /// </summary>
    static (AluOp Op, ushort Flags) AluCell(AluRow row, AluColumn column) => row switch
    {
        AluRow.R0 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R1 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Sub, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.SubC, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Sla0, 0),
            AluColumn.Five => (AluOp.Over, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Six => (AluOp.Sla1, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R2 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Add, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.AddC, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Asr, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R3 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Abcd, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Add, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Asl, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R4 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Lsl, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            AluColumn.Six => (AluOp.And, 0),
            AluColumn.Seven => (AluOp.And, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R5 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Sub, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.SubC, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Lsr, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R6 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Sub, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.SubC, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Lsr, 0),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R7 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Sub, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Add, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Roxr, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R8 => column switch
        {
            AluColumn.One => (AluOp.AndX, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Ext, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Roxr, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R9 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Sbcd, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Sbcd, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Rol, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R10 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.SubX, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.SubC, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Ror, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R11 => column switch
        {
            AluColumn.One => (AluOp.AndX, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Not, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Not, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Roxl, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Five => (AluOp.Ext, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R12 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.AddX, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.AddX, (ushort)(FlagX | FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.AddX, 0),
            AluColumn.Five => (AluOp.Ext, 0),
            AluColumn.Six => (AluOp.AddX, 0),
            AluColumn.Seven => (AluOp.AddX, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R13 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagZ)),
            AluColumn.Two => (AluOp.Eor, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Eor, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Eor, 0),
            AluColumn.Five => (AluOp.Ext, 0),
            AluColumn.Six => (AluOp.Eor, 0),
            AluColumn.Seven => (AluOp.Eor, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R14 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagZ)),
            AluColumn.Two => (AluOp.Or, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Three => (AluOp.Or, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Four => (AluOp.Eor, 0),
            AluColumn.Five => (AluOp.Ext, 0),
            AluColumn.Six => (AluOp.Or, 0),
            AluColumn.Seven => (AluOp.Or, 0),
            _ => (AluOp.None, 0),
        },
        AluRow.R15 => column switch
        {
            AluColumn.One => (AluOp.And, (ushort)(FlagN | FlagZ | FlagV | FlagC)),
            AluColumn.Two => (AluOp.Or, 0),
            AluColumn.Three => (AluOp.Add, 0),
            AluColumn.Four => (AluOp.Or, 0),
            AluColumn.Five => (AluOp.Ext, 0),
            AluColumn.Six => (AluOp.Or, 0),
            AluColumn.Seven => (AluOp.Or, 0),
            _ => (AluOp.None, 0),
        },
        _ => (AluOp.None, 0),
    };

    /// <summary>
    /// "Column 1 of several rows has two entries, selected by the nanocode's initiate/finish bit — the mechanism by which a 32-bit add updates flags only on the second pass" (§10.2).
    /// Run one cell: the operation into `ALUO` (and the flags into `ISR`), then the cell's mask into the
    /// status word. The width is the nanocode's `i=` field, which the caller sets (<see cref="SizeMask"/>).
    /// <paramref name="finish"/> is the initiate/finish bit: column 1's finish pass writes N and Z only,
    /// and any finish pass copies Z clear-only — the fixed Z of a two-pass result.
    /// </summary>
    void Alu(AluRow row, AluColumn column, uint a, uint b = 0, bool finish = false,
             bool inhibitCcr = false)
    {
        (AluOp op, ushort flags) = AluCell(row, column);
        if (finish && column == AluColumn.One && row != AluRow.R7)
        {
            flags = FlagN | FlagZ;
        }

        switch (op)
        {
            case AluOp.None:
                return;                                  // no column driven: the latch is not written
        }

        RunCell(op, a, b);

        if (!inhibitCcr)
        {
            FlagWrite(flags, finish);
        }
    }

    /// <summary>
    /// "the operations as 13 sets of three functions plus AND plus byte sign-extension, with the flag behaviour per set" (§10.2).
    /// The operation a cell names, run at the width the `i=` field holds. One place, so a cell's
    /// operation is written once however it is reached.
    /// </summary>
    void RunCell(AluOp op, uint a, uint b)
    {
        switch (op)
        {
            case AluOp.And or AluOp.AndX or AluOp.Or or AluOp.Eor or AluOp.Not:
                Logic(op, a, b);
                return;
            case AluOp.Add or AluOp.AddC or AluOp.AddX or AluOp.Sub or AluOp.SubC or AluOp.SubX:
                Arith(op, a, b);
                return;
            case AluOp.Ext:
                Extend(a);
                return;
            case AluOp.Asl or AluOp.Asr or AluOp.Lsl or AluOp.Lsr
                 or AluOp.Rol or AluOp.Ror or AluOp.Roxl or AluOp.Roxr:
                ShiftCell(op, a);
                return;
            case AluOp.Abcd:
                Bcd(a, b, subtract: false);
                return;
            case AluOp.Sbcd:
                Bcd(a, b, subtract: true);
                return;
            case AluOp.Sla0:
                AluSla(0);
                return;
            case AluOp.Sla1:
                AluSla(1);
                return;
            case AluOp.Over:
                AluOver();
                return;
            default:
                throw new InvalidOperationException($"ALU cell ({op}) has no body yet");
        }
    }

    /// <summary>
    /// A long operation: **two passes through the same row**. The low word rides column 2; the high word
    /// rides column 3 in the arithmetic rows (`addc`/`subc` — the carry in) and column 2 again in the
    /// logical ones (`rorl3`'s `alu_and`, nothing to carry) — the row's function set showing through —
    /// and the second pass writes the `_u` form of the cell's mask: N and Z, Z clear-only.
    /// <para>That pair is `roml1`'s `sr_nzvc` then `roml2`'s `sr_nzvc_u` in the listing, and the two cells
    /// of the table (columns 2 and 3, or column 1's doubling) are what the die actually runs. It was
    /// measured: nine G8 pairs against the branch base pool to **+0.05 ms**, and the single runs that read
    /// +0.33 and −0.09 are the same binary — a shape-check run alone does not decide a delta that small
    /// (`docs/handoffs/the-st-91-after-the-datapath.md` §2).</para>
    /// <para><paramref name="inhibitCcr"/> is the `INHCC` line — an address-register destination moves no
    /// flags (`romm1` has no `sr_` call at all). <paramref name="column"/> is the first pass's column,
    /// `Two` for every two-operand family and `One` for the width pass a comparison (TST, MOVE) rides
    /// both times; <paramref name="chain"/> is an `arx` row's long form, whose *first* pass already
    /// writes the `_u` mask (NEGX.l, ADDX.l, SUBX.l — the extend chain, `sr_xnzvc_u` at both).</para>
    /// </summary>
    uint AluWide(AluRow row, uint source, uint destination, bool inhibitCcr = false,
                 AluColumn column = AluColumn.Two, bool chain = false)
    {
        _aluWidth = 1;
        Alu(row, column, Low16(source), Low16(destination), finish: chain, inhibitCcr: inhibitCcr);
        uint low = _aluo;

        AluColumn second = column == AluColumn.One ? AluColumn.One
            : row is AluRow.R2 or AluRow.R5 or AluRow.R6 or AluRow.R10 or AluRow.R12 ? AluColumn.Three
            : AluColumn.Two;

        // A comparison rides the width pass twice and its second operand is the width mask itself, not a
        // value whose halves are being taken — `tsrl2`'s `alu_and(high16(d), 0xffff)` keeps its 0xFFFF.
        uint highSecond = column == AluColumn.One ? destination : High16(destination);
        Alu(row, second, High16(source), highSecond, finish: true, inhibitCcr: inhibitCcr);

        _aluo = Merge16_32(_aluo, (ushort)low);
        return _aluo;
    }

    /// <summary>
    /// "One line (INHCC) suppresses condition-code updates entirely, e.g. for address-register destinations" (§10.2).
    /// The cell's flags into the status word: the bits the mask names, copied from `ISR`. A
    /// <paramref name="clearOnlyZ"/> pass copies everything but Z and then only ever **clears** Z —
    /// MAME's `sr_*_u`, and Motorola's rule that a multi-precision result reports the whole chain.
    /// </summary>
    void FlagWrite(ushort mask, bool clearOnlyZ = false)
    {
        if (clearOnlyZ)
        {
            ushort outsideZ = (ushort)(mask & ~FlagZ);
            _sr = (ushort)((_sr & ~outsideZ & (_isr | unchecked((ushort)~FlagZ))) | (_isr & outsideZ));
            return;
        }

        _sr = (ushort)((_sr & ~mask) | (_isr & mask));
    }

    /// <summary>
    /// "the carry/borrow travels in the carry latch" (§10.1).
    /// `alu_add` / `alu_addc` / `alu_addx` / `alu_sub` / `alu_subc` / `alu_subx` — the six arithmetic
    /// cells as one operation, because that is what they are: `b ± a ± carry`, then the five flags. The
    /// two carry sources are the latch (`_isr`'s C, for `addc`/`subc`) and the status word's X (for
    /// `addx`/`subx`), which is the only difference between the pairs in `m68000.h`.
    /// </summary>
    void Arith(AluOp op, uint a, uint b)
    {
        uint mask = SizeMask(_aluWidth);
        uint sign = (uint)SignBit(_aluWidth);
        int bits = _aluWidth == 0 ? 8 : _aluWidth == 1 ? 16 : 32;
        bool subtract = op is AluOp.Sub or AluOp.SubC or AluOp.SubX;
        uint carry = op switch
        {
            AluOp.AddC or AluOp.SubC => (uint)((_isr & FlagC) != 0 ? 1 : 0),
            AluOp.AddX or AluOp.SubX => (uint)((_sr & FlagX) != 0 ? 1 : 0),
            _ => 0
        };

        a &= mask;
        b &= mask;

        // The sum is taken in a width above the operand's, so the carry out of the top bit is a bit of
        // its own: at eight and sixteen bits the carry leaves the mask, and at thirty-two it leaves the
        // word entirely (which is why the wide form cannot read it out of `wide & ~mask`).
        ulong wide = subtract ? (ulong)b - a - carry : (ulong)b + a + carry;
        uint r = (uint)wide & mask;

        _isr = 0;
        if (r == 0) _isr |= FlagZ;
        if ((r & sign) != 0) _isr |= FlagN;
        if (((wide >> bits) & 1) != 0) _isr |= (ushort)(FlagX | FlagC);
        bool v = subtract
            ? ((a ^ b) & (r ^ b) & sign) != 0
            : (((b & a & ~r) | (~b & ~a & r)) & sign) != 0;
        if (v) _isr |= FlagV;
        _aluo = r;
    }

    /// <summary>
    /// "N Z, V C=0" (§5.3).
    /// `alu_and` / `alu_andx` / `alu_or` / `alu_eor` / `alu_not` — the logical cells: N and Z from the
    /// result, V and C cleared, X carried. The width mask is where a byte's bit 7 becomes N.
    /// <para>`andx` is the one variant: the `ROX` families' width pass takes its `C` from `X` (that is
    /// what a rotate through extend reads at a count of zero), so its carry is not cleared.</para>
    /// </summary>
    void Logic(AluOp op, uint a, uint b)
    {
        uint mask = SizeMask(_aluWidth);
        uint sign = (uint)SignBit(_aluWidth);
        uint r = (op switch
        {
            AluOp.And or AluOp.AndX => b & a,
            AluOp.Or => b | a,
            AluOp.Eor => b ^ a,
            _ => ~a
        }) & mask;

        _isr = op == AluOp.AndX && (_sr & FlagX) != 0
            ? (ushort)(FlagX | FlagC)
            : (ushort)(_sr & FlagX);
        if (r == 0) _isr |= FlagZ;
        if ((r & sign) != 0) _isr |= FlagN;
        _aluo = r;
    }

    /// <summary>
    /// "sign-extends the low byte into the word, or the low word into the long, of the same register" (§5.2).
    /// `alu_ext` — a byte sign-extended into the word (`s8(a)` in `m68000.h`): Z and N from the
    /// extended value, V and C cleared.
    /// </summary>
    void Extend(uint a)
    {
        _aluo = (uint)(int)(sbyte)(a & 0xFF) & 0xFFFF;
        _isr = 0;
        if (_aluo == 0) _isr |= FlagZ;
        if ((_aluo & 0x8000) != 0) _isr |= FlagN;
    }

    /// <summary>
    /// "On this CPU it is LSL — the two mnemonics differ only in name" (§5.4).
    /// The eight shift cells — `alu_asl`/`alu_asr`/`alu_lsl`/`alu_lsr`/`alu_rol`/`alu_ror`/`alu_roxl`/
    /// `alu_roxr` — **one place per call**. The die's bit unit carries the operand in `ALUO` and moves it
    /// one position a microcycle; the script repeats the state, so the flags of the *last* turn are the
    /// instruction's (which is why the family's run needs no whole-count rule: a shift past the width
    /// saturates in the latch and keeps reporting the sign, or zeroes out and reports zero, on its own).
    /// <para>The width is the `i=` field: `alu_*8` at a byte, the plain function at a word, and the
    /// `*32` form at a long — the one operation set in the dump with a wide variant, and it is the
    /// **pair**, not a 32-bit register: the wide forms read the high word from `ALU E` and write the
    /// result back into both latches (`m_aluo = r; m_alue = r >> 16`), so the next turn's low word is
    /// `ALUO`'s and its high word is `ALU E`'s.</para>
    /// <para>The flags: `asl` **keeps** V from the status word and sets it on a sign change at this turn
    /// (sticky across the run, because every turn starts from `m_sr &amp; SR_V`); every other cell clears
    /// it. All eight set `X|C` from the bit this turn moved out — `rol`/`ror`'s mask has no X, which is
    /// how a plain rotate leaves X standing without a second operation.</para>
    /// </summary>
    void ShiftCell(AluOp op, uint a)
    {
        uint mask = SizeMask(_aluWidth);
        uint sign = (uint)SignBit(_aluWidth);
        uint value = _aluWidth == 2 ? Merge16_32(_alue, (ushort)a) : a & mask;
        bool carry;
        uint r;

        switch (op)
        {
            case AluOp.Asl:
                carry = (value & sign) != 0;
                r = (value << 1) & mask;
                break;
            case AluOp.Asr:
                carry = (value & 1) != 0;
                r = (value >> 1) | (value & sign);
                break;
            case AluOp.Lsl:
                carry = (value & sign) != 0;
                r = (value << 1) & mask;
                break;
            case AluOp.Lsr:
                carry = (value & 1) != 0;
                r = value >> 1;
                break;
            case AluOp.Rol:
                carry = (value & sign) != 0;
                r = ((value << 1) & mask) | (carry ? 1u : 0u);
                break;
            case AluOp.Ror:
                carry = (value & 1) != 0;
                r = (value >> 1) | (carry ? sign : 0u);
                break;
            case AluOp.Roxl:
                carry = (value & sign) != 0;
                r = ((value << 1) & mask) | ((_sr & FlagX) != 0 ? 1u : 0u);
                break;
            default:                                    // Roxr
                carry = (value & 1) != 0;
                r = (value >> 1) | ((_sr & FlagX) != 0 ? sign : 0u);
                break;
        }

        _isr = op == AluOp.Asl ? (ushort)(_sr & FlagV) : (ushort)0;
        if (r == 0) _isr |= FlagZ;
        if ((r & sign) != 0) _isr |= FlagN;
        if (carry) _isr |= (ushort)(FlagX | FlagC);
        if (op == AluOp.Asl && ((r ^ value) & sign) != 0) _isr |= FlagV;

        if (_aluWidth == 2)
        {
            _aluo = r;
            _alue = r >> 16;
            return;
        }

        _aluo = r;
    }

    /// <summary>
    /// `alu_abcd8` / `alu_sbcd8` — the packed-decimal cell: a binary add or subtract of the two bytes
    /// with the extend bit as the carry in, then the decimal adjust nibble by nibble, transcribed from
    /// `m68000.h`. <paramref name="a"/> is the source (MAME's `m_alub`) and <paramref name="b"/> the
    /// destination (its `m_dbin`), so ABCD is `b + a + X` and SBCD/NBCD are `b − a − X` (`NBCD` passes a
    /// destination of zero).
    /// <para>The flags are the cell's own, and they were **measured, not derived**: the corpus pins them
    /// on operands that are not valid BCD (`m68000-silicon-implementation.md` §10.3), and the dump marks
    /// both cells `arx`, which is what makes Z **clear-only** — an ABCD/SBCD chain reports the whole
    /// chain's zero, never its own (`m68000gen.py` adds `ALUInfo.arx` for exactly these two ops).</para>
    /// <para>MAME's generator emits **one** call for each of the three instructions: the second cell the
    /// listing prints (`asbb6`'s `c=3`, `m=xnzvc`, `finish`, `a=aluo d=?`) is dropped because the
    /// dump's `d` operand is unresolved, so the corpus cannot witness it. That gap is a FINDINGS row,
    /// not a cell this core invents a second call for.</para>
    /// </summary>
    void Bcd(uint a, uint b, bool subtract)
    {
        int extension = (_sr & FlagX) != 0 ? 1 : 0;
        int source = (int)(a & 0xFF);
        int destination = (int)(b & 0xFF);
        ushort r1;
        ushort r;

        if (subtract)
        {
            bool lowBorrow = ((destination & 0xF) - (source & 0xF) - extension) < 0;
            r1 = (ushort)(destination - source - extension);
            r = (ushort)(r1 - (lowBorrow ? 6 : 0));
            if ((r1 & 0x100) != 0)
            {
                r = (ushort)(r - 0x60);
            }
        }
        else
        {
            bool lowCarry = ((destination & 0xF) + (source & 0xF) + extension) > 9;
            r1 = (ushort)(destination + source + extension);
            r = (ushort)(r1 + (lowCarry ? 6 : 0));
            if (r > 0x9F)
            {
                r = (ushort)(r + 0x60);
            }
        }

        _isr = 0;
        if ((r & 0xFF) == 0) _isr |= FlagZ;
        if ((r & 0x80) != 0) _isr |= FlagN;
        if ((r & 0x300) != 0) _isr |= (ushort)(FlagX | FlagC);
        bool overflow = subtract
            ? (r & 0x80) == 0 && (r1 & 0x80) != 0
            : (r & 0x80) != 0 && (r1 & 0x80) == 0;
        if (overflow) _isr |= FlagV;
        _aluo = r;
    }
}
