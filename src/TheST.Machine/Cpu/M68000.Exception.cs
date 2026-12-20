// ============================================================================================
// M68000.Exception.cs — the exception logic: A0/A0S, the vector, SSW, the frame orders, INL/TPEND
// (sheet 02, `A0 MUX CONTROL` / `EXCEPTION LOGIC`, `TRAP & ILL. PLA`; ADR 0015 §1.1, #93).
//
// The die's exception block is the part that decides, at an instruction boundary, that the next
// microcode address is not the family's: `A0` replaces `A1` when the exception logic holds a request,
// and `A0S` overrides the next state immediately for reset, bus error and address error (§7 of
// `research/m68000-silicon-implementation.md`). This file is that logic and its continuations:
//
//   · **the request** — the vector and level an instruction raises, held until the boundary takes it
//     (`RaiseException`), and the selection that reads it (`TakePendingExceptionAsync`); `A0S`'s own
//     two sites stay at their causes, `TakeFaultAsync` and the reset sequence;
//   · **the entry** — the manual's §6 sequence as five named states (`EntryStep`), the two frame
//     orders (`#76`, `#138` — the words and the writes are those tickets' and must not move), and
//     the double fault's halt (`#72` owns the 14-byte frame's non-restartability);
//   · **`SSW`** — the status word a group-0 frame saves, its five bits named after the patent;
//   · **`INL`/`TPEND`** — the two latches the boundary samples: the pending level, and the trace the
//     instruction left owed; level 7 is taken on the transition into it, never on a held level;
//   · **the two instruments** — `EntryStep` and `Interrupt`, read off those latches (§1.1).
//
// The entry's bus work goes through the leaves in `M68000.cs` (the bus block's file is not split out
// yet); what this file owns is the decision and the latches, never a second copy of the bus's state.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    // ============================================================================================
    // A0/A0S — the two override addresses (§7)
    // ============================================================================================

    /// <summary>
    /// The exception the logic holds at a boundary: the vector the `TRAP &amp; ILL.` PLA named, the
    /// level an interrupt carried (0 for every other exception), the address of the entry's leading
    /// read when the state that raised it also reads (`TRAPV`'s `trpv3`, FINDINGS row 88), and the
    /// program counter the frame pushes when the boundary names it — an interrupt's or a trace's, whose
    /// stream position is the next opcode's (#195; the instruction's own raises leave it null and the
    /// entry derives the position).
    /// <para>
    /// A value, not a function: the raising state has already chosen *when* — this says *what* the
    /// boundary takes, which is `A0`'s input.
    /// </para>
    /// </summary>
    internal readonly record struct ExceptionRequest(int Vector, int Level, uint? LeadingReadAt, uint? ReturnPc);

    /// <summary>
    /// The request the exception logic holds until a boundary takes it — the die's `A0` input. An
    /// instruction states a request where its script reaches the exception's state; the end of that
    /// instruction is the boundary that reads it.
    /// </summary>
    ExceptionRequest? _exception;

    /// <summary>
    /// "trap — an exception caused by an instruction rather than by a pin" (§0.2).
    /// Raises the part's own exception: the vector the `TRAP &amp; ILL.` PLA names for the encoding, and
    /// for an interrupt the level whose acknowledge asked for it.
    /// <para>
    /// This is the only way an instruction states a request, and it never writes the frame: the
    /// boundary's `A0` selection takes it (<see cref="TakePendingExceptionAsync"/>), which is why no
    /// script names the entry any more. `A0S` has no latch — reset, bus error and address error are
    /// immediate, and their two sites are <see cref="TakeFaultAsync"/> and `ResetSequenceAsync`.
    /// </para>
    /// </summary>
    void RaiseException(int vector, int level = 0, uint? leadingReadAt = null, uint? returnPc = null)
    {
        _exception = new ExceptionRequest(vector, level, leadingReadAt, returnPc);
    }

    /// <summary>
    /// "A0, which replaces A1 at an instruction boundary when an exception is pending" (§7).
    /// **`A0`** — the boundary's override, read (§7): when the exception logic holds a request the next
    /// microcode address is the entry's first state (`trap1`, `bser1`, `dvur2`…), not the family's;
    /// with no request the selector answered `A1`, and the instruction that just ran *was* that answer.
    /// <para>
    /// The latch is the selector's input, so asking it is the selection: `A0` takes the entry here, at
    /// the instruction's last state — before its closing steps, which is where the scripts' own
    /// `EnterExceptionAsync` used to sit — and `A1` has nothing left to do.
    /// </para>
    /// </summary>
    async SimTask TakePendingExceptionAsync()
    {
        if (_exception is null)
        {
            return;
        }

        ExceptionRequest request = _exception.Value;
        _exception = null;
        await EnterExceptionAsync(request);
    }

    // ---- interrupts and exceptions -------------------------------------------------------

    // ---- INL and TPEND: the two latches the boundary samples -------------------------------

    /// <summary>
    /// `INL`'s edge latch: level 7's request is recognised on the **transition** into 7 (§7), so a
    /// level held at 7 does not re-interrupt. Set by the sample when the pads changed into 7 since the
    /// previous one, cleared by the acknowledge that takes it.
    /// </summary>
    bool _iplEdge;

    /// <summary>The instant `INL` was last sampled — the log's reader cursor, not a rule.</summary>
    long _inlSampledAt;

    /// <summary>
    /// Whether the level `INL` holds had held across the sampling period: the part's IPL input is
    /// filtered, and a request the pads raised inside the last microcycle is not one the boundary has
    /// yet. The boot measures it either way — dropping the filter moves the desktop's records, and the
    /// VBL's first take is 16 ticks after its assert (§7's latency: the acknowledge comes on a
    /// boundary, never mid-instruction).
    /// </summary>
    bool _iplStable;

    /// <summary>
    /// "the request is recognised on the transition into 7, so a level held at 7 does not re-interrupt" (§7).
    /// The sample of `IPL0–IPL2` into `INL` (§7) at the instant the part looks: the boundary's own
    /// clock for a running instruction (the last microcycle has just ended), and the wake's instant for
    /// a stopped one, which has no microcycle to belong to. The sample latches three facts, all the
    /// exception logic's: the level, whether it held across the sampling period, and — when the pads
    /// changed into 7 since the previous sample — level 7's request. `_iplLog` stays the wire's own
    /// record; nothing below reads it again.
    /// </summary>
    void SampleIpl(long sampledAt)
    {
        _inl = _iplLog.ValueAt(sampledAt) & 0x7;
        _iplStable = (_iplLog.ValueAt(sampledAt - 4 * Instruments.TicksPerCpuClock) & 0x7) == _inl;

        // the edge detector: the changes the wire carried since the last sample, in order. A level-7
        // request is the transition, and it survives the level's release until an acknowledge takes it.
        // The newest record is the O(1) test that there was any change at all: the ring holds 256
        // records and walking it at every instruction boundary costs a frame of the boot (G8, #93).
        if (!_iplLog.IsEmpty && _iplLog[^1].Instant > _inlSampledAt)
        {
            int index = _iplLog.IndexAtOrAfter(_inlSampledAt + 1);
            while (index >= 0 && index < _iplLog.Count && _iplLog[index].Instant <= sampledAt)
            {
                if ((_iplLog[index].Value & 0x7) == 7)
                {
                    _iplEdge = true;
                }

                index++;
            }
        }

        _inlSampledAt = sampledAt;
    }

    /// <summary>
    /// "000 = 7, 001 = 6 … 111 = 0/none" (§7).
    /// Whether `INL` holds a request at all: a level above the mask, or level 7 — which the mask cannot
    /// stop and which is owed once per transition into it (`_iplEdge`), never once per held level.
    /// </summary>
    bool InterruptPending => _inl != 0 && (_inl == 7 ? _iplEdge : _inl > InterruptMask);

    /// <summary>
    /// "processed at the next instruction boundary" (§7).
    /// Whether this boundary takes the request: the level has held across the sampling period
    /// (`_iplStable`) and the mask lets it through. The filter is the level's, not a clock's — a level
    /// already standing when the instruction ended is owed at that boundary.
    /// </summary>
    bool InterruptTakeable => _iplStable && InterruptPending;

    /// <summary>
    /// "interrupts at or below the mask are ignored: level L is taken only if L > mask" (§0.4).
    /// Takes the interrupt the <c>IPL</c> lanes present, if one is takeable. Returns whether an
    /// interrupt was actually entered — the STOP loop must stay stopped when this answers false.
    /// <para>
    /// The mask compare (`level &lt;= InterruptMask &amp;&amp; level != 7`) is the die's and is not a
    /// stability window: `INL` is the latch the pads were sampled into, at the last microcycle of the
    /// instruction that ended here (or at the STOP wait's wake, which passes its own instant). Level 7
    /// is the one level taken on its edge rather than on the level.
    /// </para>
    /// </summary>
    async SimTask<bool> CheckInterruptAsync(long? sampledAt = null, uint? returnPc = null)
    {
        SampleIpl(sampledAt ?? Clock);
        if (!InterruptTakeable)
        {
            return false;
        }

        int level = _inl;
        _iplEdge = false;       // the request the edge latched is this acknowledge's

        Emulator.InterruptsTaken++;

        // the acknowledge is a CPU-space cycle: FC=111, A3–A1 = level. Its three answers are §7's
        // table's last three rows: the device's vector, `VPA`'s autovector (24 + L), `BERR`'s spurious 24
        int vector = 24 + level;
        BusResult acknowledge = await Cycle(0xFFFFFFF0u | ((uint)level << 1), BusAccess.Acknowledge);
        _acknowledgeLevel = level;
        if (acknowledge.Faulted)
        {
            // #440: the faulted acknowledge is the spurious vector's *cause*, not a pending bus error.
            // `Cycle` set the fault latches; a spurious entry is a normal 6-byte exception through
            // vector 24 (§7's last row; Hatari's IACK lookup answers 24, Steem sets
            // EXCEPTION_SPURIOUS_EXCEPTION), so clear them here or `EnterExceptionAsync`'s post-frame
            // `if (_busFaulted)` reads a double fault and halts the part.
            _busFaulted = false;
            _faultIsFetch = false;
            _faultProgram = false;
            _faultWrite = false;
            vector = 24;                       // spurious
            _acknowledge = InterruptAnswer.Spurious;
        }
        else if (acknowledge.VectorProvided)
        {
            vector = acknowledge.Data & 0xFF;  // the device's own vector
            _acknowledge = InterruptAnswer.Device;
        }
        else
        {
            _acknowledge = InterruptAnswer.Autovector;   // `VPA`: 24 + L, no data read
        }

        RaiseException(vector, level, returnPc: returnPc);
        await TakePendingExceptionAsync();
        return true;
    }

    /// <summary>
    /// "a privileged instruction here causes an exception, not a silent no-op" (§0.2).
    /// The `PRIV` signal ANDed with the machine's `S` bit: the one place the part takes vector 8.
    /// <para>
    /// In the hardware the check is a state the microcode branches to before the family's first access
    /// (`andi_i16u_sr`'s `S_PRIVILEDGE`, whose position is why a user-mode `ORI` to `SR` never reads its
    /// immediate word). The signal is the decode's (`Decode.Priv`, ADR 0015 §10's first level) and the `S`
    /// bit is the machine's; this method is their AND, and every site that used to spell the condition
    /// itself calls it instead. It answers whether it trapped, so the sites read
    /// <c>if (await PrivilegeCheckAsync(op)) return;</c>.
    /// </para>
    /// </summary>
    async SimTask<bool> PrivilegeCheckAsync(ushort op)
    {
        if (!Decode.Priv(op) || Supervisor)
        {
            return false;
        }

        RaiseException((int)Decode.Vector(op));
        return true;
    }

    // ---- the entry's five states, in the manual's §6 words (§1.1) -------------------------

    /// <summary>
    /// The exception entry's steps, in the manual's own words (ADR 0015 §1.1): the vector number is
    /// <b>determined</b>, the old SR is <b>copy</b>ied and the new one set (S=1, T=0, I=level), the
    /// program counter is <b>pushed</b>, the status register is pushed and the high PC word with it (the
    /// order §6 draws: SP+0 SR, SP+2 PCH, SP+4 PCL), and the PC is <b>loaded</b> from 4 × n.
    /// <see cref="Instruments.EntryStep"/> is a read of this; it is empty outside an entry.
    /// </summary>
    internal enum EntryState
    {
        None,
        Vector,
        Status,
        PushPc,
        PushSr,
        LoadPc,
    }

    /// <summary>The entry's position — written by the entry's own sequence, read by the instrument.</summary>
    EntryState _entryState;

    /// <summary>
    /// "exception entry, in the order the part performs it" (§6).
    /// One step of that order, as the emulator names it — written by `EnterExceptionAsync` as the entry walks its five states, and read only by the per-record observer.
    /// </summary>
    void EntryIs(EntryState state)
    {
        _entryState = state;
#if DEBUG
        if (state is not EntryState.None)
        {
            Emulator.EntryObserver?.Invoke(state);
        }
#endif
    }

    /// <summary>
    /// The acknowledge's answer (§7's table): the device's own vector, `VPA`'s autovector, or `BERR`'s
    /// spurious 24. The level it answered is kept beside it so the instrument never reports a stale
    /// answer for a different level.
    /// </summary>
    internal enum InterruptAnswer
    {
        None,
        Device,
        Autovector,
        Spurious,
    }

    InterruptAnswer _acknowledge;
    int _acknowledgeLevel;

    /// <summary>
    /// "Because PCL is pushed first, SR second and PCH last, the handler sees 0(SP)=SR, 2(SP)=PCH and 4(SP)=PCL" (§6).
    /// Exception entry as a script with the bus work in it (ADR 0009 §7), as the manual's §6 sequence:
    /// five named states, in the manual's order, with the frame's writes in the hardware's (§6's
    /// diagram puts PCL first and PCH after the SR, and the corpus's `transactions` measure it — #138).
    /// <para>
    /// Called from the two `A0`/`A0S` sites only: <see cref="TakePendingExceptionAsync"/> for a request
    /// the logic holds, and <see cref="TakeFaultAsync"/> for the two immediate faults. The request's
    /// <c>LeadingReadAt</c> is the entry's leading 4 clocks spent as the caller's own state, and that
    /// state is a program read at that address: `TRAPV`'s `trpv3` reads the word two past its opcode —
    /// the prefetch the entry abandons — where every other entry's leading 4 is an idle (FINDINGS row
    /// 88's one divergence, closed). The status register is raised first, which is `trpv3`'s own order,
    /// so the read is a supervisor cycle even when the instruction ran in user mode; the frame still
    /// saves the status it replaced.
    /// </para>
    /// </summary>
    async SimTask EnterExceptionAsync(ExceptionRequest request)
    {
        int vector = request.Vector;
        Emulator.Exceptions++;

        // 1 — the vector number n is determined: `tvn_to_ftu` puts it in the field register
        EntryIs(EntryState.Vector);
        VectorToFtu(vector);
        _tpend = false;         // the exception owed is taken; the trace bit itself is the handler's to clear

        // 2 — the old SR is copied; the new one: S=1, T=0, I=level
        EntryIs(EntryState.Status);
        ushort oldSr = _sr;
        _sr = (ushort)((_sr | 0x2000) & ~0x8000);
        if (request.Level != 0)
        {
            _sr = (ushort)((_sr & ~0x0700) | (request.Level << 8));   // the mask is I2–I0, bits 8–10
        }

        try
        {
            // the entry's own clocks, before the frame is written: every entry in the corpus's traces is
            // an `n 4` there — except `TRAPV`'s, whose script spends a read in its place — then the frame,
            // the vector, `n 2`, the handler's two fetches (M68000.Timing.cs)
            if (request.LeadingReadAt is uint readAt)
            {
                await ReadTargetAsync(readAt);
                if (_busFaulted)
                {
                    return;         // the entry aborted on its own read: the boundary takes the bus error
                }
            }
            else
            {
                await ClocksAsync(4);
            }

            // the saved program counter: the address of the word in the queue for a group-0/2 frame (the
            // prefetch has run ahead, so it is not the instruction's own counter — ADR 0009 §4's revision
            // measured it on the corpus's traces and removed the old `pc − 2` / `pc − 4` arithmetic), and
            // the next instruction for every other frame
            bool group0 = vector == 2 || vector == 3;

            // a data fault saves the depth of the pipeline — MAME's `m_pc` (#76) — and a fetch fault the
            // word before the one that failed, unless the script says where `m_pc` stood at that instant
            // (`FrameSavesOnFetch`: a jump's target, or the boundary's word)
            uint returnPc = group0
                ? _frameFetchPcDeclared ? _frameFetchPc : _faultIsFetch ? _au : _at + 2
                : request.ReturnPc ?? (SavesInstructionAddress(vector) ? _at : ConsumedAddress + 2);

#if DEBUG
            // the frame's program counter, measured rather than assumed (#76): the MAME corpus decides it,
            // and these three quantities are the candidates a session tests it against — see cpu-tests --clocks
            Emulator.LastFramePc = returnPc;
            Emulator.LastFrameFetchPointer = _au;
            Emulator.LastFramePcCounter = _au;
            Emulator.LastFrameIrAddress = _at;
            Emulator.LastFrameRefetched = StreamMoved;
            Emulator.LastFrameTrailing = _trailingFetched;
            Emulator.LastFrameVector = vector;
#endif

            uint frame = _ssp - (group0 ? 14u : 6u);
            _ssp = frame;

            // 3 — push the program counter's low word (PCL is the first push on every frame: §6's
            // step 3, and the die's `trap3`/`bsr3` state)
            EntryIs(EntryState.PushPc);
            await WriteWordAsync(group0 ? frame + 12 : frame + 4, (ushort)returnPc);

            // 4 — push the status register, then the PC's high word (§6's step 4; the frame's other
            // words on a group-0 frame are the fault's, and the manual puts them with this push)
            EntryIs(EntryState.PushSr);
            if (group0)
            {
                // the seven-word frame, lowest address first: the status word, the access address, the
                // instruction, the status register, the program counter. The writes are in the
                // hardware's own order (Ijor's bus trace), which is why they do not ascend.
                ushort status = BusStatusWord(oldSr).Word;

                // the frame's status register carries only the bits a 68000 stores: the undefined ones
                // (7–5) read back as zero, and the corpus compares the frame's bytes (FINDINGS row 45)
                await WriteWordAsync(frame + 8, (ushort)(oldSr & DefinedSr));
                await WriteWordAsync(frame + 10, (ushort)(returnPc >> 16));
                await WriteWordAsync(frame + 6, _frameInstructionWordDeclared ? _frameInstructionWord : _opcode);
                await WriteWordAsync(frame + 4, (ushort)(_faultAddress & 0xFFFF));
                await WriteWordAsync(frame, status);
                await WriteWordAsync(frame + 2, (ushort)(_faultAddress >> 16));
            }
            else
            {
                // the six-byte frame, in the die's order: the low program counter word, the status
                // register, then the high one (the corpus's `transactions` show it on every `TRAP`
                // record, and the layout they land in is the same either way — #138)
                await WriteWordAsync(frame, (ushort)(oldSr & DefinedSr));
                await WriteWordAsync(frame + 2, (ushort)(returnPc >> 16));
            }

            if (_busFaulted)
            {
                _halted = true;   // a double fault: the hardware's rule
                return;
            }

            // 5 — PC ← the long at 4 × n, then the handler's first two words
            EntryIs(EntryState.LoadPc);
            uint newPc = await ReadLongAsync((uint)(FtuVector * 4));
            if (_busFaulted)
            {
                _halted = true;
                return;
            }

            // the handler's first two words: every entry in the corpus's traces is two program fetches,
            // with its own 2 clocks between them
            await ClocksAsync(2);
            await RefillAsync(newPc);
            _busFaulted = false;
        }
        finally
        {
            EntryIs(EntryState.None);   // empty outside an entry (§1.1)
        }
    }

    /// <summary>
    /// "An address error beats the instruction's own effect: it is raised when the access is attempted, so the instruction never completes" (§6.2).
    /// The two immediate faults (`A0S`, no latch): the group-0 frame is written with the access's status word, the faulting address and the instruction word, and the vector table supplies the handler.
    /// </summary>
    async SimTask TakeFaultAsync(uint address, bool addressError)
    {
        _busFaulted = false;   // the fault is being taken, not still pending
        _faultAddress = address;
        _addressError = false;
        await EnterExceptionAsync(new ExceptionRequest(addressError ? 3 : 2, 0, null, null));
        _faultIsFetch = false;
    }

    /// <summary>
    /// "the address pushed by an exception is the address of the instruction after the one running — except on a fault, where it is the faulting instruction" (§1.4).
    /// Which group-1/2 exceptions save the faulting <em>instruction's</em> address rather than the address
    /// past it: MAME's corpus measures the instruction's own word for the illegal lines (4, 10, 11) and
    /// the privilege violation (8), and the word past the instruction for `TRAP`, `TRAPV`, `CHK` and a
    /// divide by zero. Getting this wrong for `TRAP` is not a corpus failure but a **hang**: an `RTE`
    /// through the frame returns to the `TRAP` itself, and EmuTOS runs on `TRAP` (#76).
    /// </summary>
    static bool SavesInstructionAddress(int vector) => vector is 4 or 8 or 10 or 11;

    /// <summary>
    /// `SSW` — the status word a group-0 frame saves (sheet 02, §9), "the special word which monitors
    /// status of current microinstruction". One word with two lives: bits 15–5 are the instruction
    /// word's own high bits, and the low five are the class of the access that faulted, named after the
    /// patent (`research/mame-microcode-core.md` §2: MAME's `m_ssw = m_base_ssw | (S ? SSW_S : 0)` over
    /// `m_ird &amp; ~0x1f`).
    /// <para>
    /// A type, not five loose constants: the frame writes <see cref="Word"/>, and the bits are asked for
    /// by name. `SSW_N` is the one bit this type names and never composes — the nested-fault marker is
    /// the frame's *own* writes', and this core halts on a double fault instead of saving a nested frame
    /// (`#72` owns the 14-byte frame's non-restartability).
    /// </para>
    /// </summary>
    internal readonly record struct Ssw(ushort Word)
    {
        /// <summary>`SSW_DATA` — an operand access.</summary>
        public const ushort Data = 0x01;

        /// <summary>`SSW_PROGRAM` — the instruction stream.</summary>
        public const ushort Program = 0x02;

        /// <summary>`SSW_S` — the access was made in supervisor mode.</summary>
        public const ushort Supervisor = 0x04;

        /// <summary>`SSW_N` — the nested-fault marker: the frame's own writes only, never a fetch's.</summary>
        public const ushort Nested = 0x08;

        /// <summary>`SSW_R` — the access was a read.</summary>
        public const ushort Read = 0x10;

        /// <summary>
        /// "saved into the exception frame so a faulting instruction can be resumed or diagnosed" (§5.3).
        /// The frame's word: the instruction's high eleven bits and the access's five.
        /// </summary>
        public static Ssw Of(ushort instruction, ushort access) => new((ushort)((instruction & ~0x1Fu) | access));
    }

    /// <summary>
    /// "its bits are latched in several places" (§5.3).
    /// `SSW` for one access: the instruction being executed and the access's own detail — read/write,
    /// program or data, supervisor or user (design/cpu-core.md §7). The corpus is the oracle for the bit
    /// layout, which the 68000 manuals leave implicit; the bus cycle is the only writer, so the latch and
    /// this composition cannot disagree.
    /// </summary>
    Ssw ComposeSsw(ushort statusBefore)
    {
        ushort instruction = _frameInstructionWordDeclared ? _frameInstructionWord : _opcode;
        ushort access;

        if (_faultIsFetch || _faultProgram)
        {
            // a read, in program space — and *not* `Ssw.Nested`: that bit is MAME's nested-fault marker,
            // set only on the frame's own writes, never on a fetch (microcode `bser1` composes the word
            // from `m_base_ssw`). Measured: RTS record 002, corpus 0x4E72 vs 0x4E7A
            // (research/mame-microcode-core.md §2).
            access = Ssw.Program | Ssw.Read;
        }
        else
        {
            // The corpus records the read bit for every instruction except a plain MOVE or a MOVEM
            // store writing to memory: its reference implementation classifies the access by the
            // instruction's own operand handling, not by the direction of this one cycle. The corpus
            // is the oracle here, and the difference is recorded in tests/680x0/README.md.
            bool plainMove = (_opcode >> 12) is 1 or 2 or 3;
            bool movemStore = (_opcode & 0xFF80) == 0x4880;
            access = (ushort)(_faultWrite && (plainMove || movemStore) ? Ssw.Data : Ssw.Data | Ssw.Read);
        }

        if ((statusBefore & 0x2000) != 0)
        {
            access |= Ssw.Supervisor;       // the access was made in supervisor mode
        }

        return Ssw.Of(instruction, access);
    }

    /// <summary>
    /// "status word (R/W, FC)" (§6).
    /// The group-0 frame's first word — the latch, which the frame's own write composes (see
    /// <see cref="ComposeSsw"/>). `statusBefore` is the status the entry replaced: the frame's word
    /// saves the access's mode, and the mode is the old SR's `S` bit.
    /// </summary>
    Ssw BusStatusWord(ushort statusBefore)
    {
        // The die writes SSW per microinstruction; the frame is the one reader this core has, so the
        // frame's builder is its one write site (the `#if DEBUG` LastFrame* columns read the same latch).
        _ssw = ComposeSsw(statusBefore);
        return _ssw;
    }

    // ============================================================================================
    // the two instruments — reads of the entry's position and the interrupt's answer (§1.1)
    // ============================================================================================

    /// <summary>
    /// The manual's §6 steps and §7's interrupt cases as display — reads of the exception logic's own
    /// latches, never a second copy of them (ADR 0015 §1.1). Part of <c>Instruments</c>; declared beside
    /// the state it reads, in this block's file.
    /// </summary>
    public sealed partial class Instruments
    {
        /// <summary>
        /// "exception entry, in the order the part performs it" (§6).
        /// The exception entry's step in the manual's words (§6), empty outside an entry.
        /// </summary>
        public string EntryStep => Name(_cpu._entryState);

        /// <summary>
        /// The interrupt's disposition (§7): the level the pads show against the mask, or — while one is
        /// being taken — the acknowledge's own answer, which is where <c>autovector</c> and <c>spurious</c>
        /// come from. Level 7 is <c>edge-triggered</c>: the level's own rule, one interrupt per transition.
        /// </summary>
        public string Interrupt
        {
            get
            {
                int level = (_cpu.Pads.IPL2 ? 4 : 0) | (_cpu.Pads.IPL1 ? 2 : 0) | (_cpu.Pads.IPL0 ? 1 : 0);
                if (level == 0) return "none";
                if (level == 7) return "edge-triggered";
                int mask = (_cpu.I2 ? 4 : 0) | (_cpu.I1 ? 2 : 0) | (_cpu.I0 ? 1 : 0);
                if (level <= mask) return "masked";
                if (_cpu._acknowledgeLevel != level) return "taken";
                return _cpu._acknowledge switch
                {
                    M68000.InterruptAnswer.Autovector => "autovector",
                    M68000.InterruptAnswer.Spurious => "spurious",
                    _ => "taken",
                };
            }
        }

        /// <summary>
        /// "1 the old SR is copied; new SR: S=1, T=0" (§6).
        /// The same five steps as words — one table, so the instrument's column and the observer's record cannot disagree about what an entry is doing.
        /// The five steps in the manual's words — one place, so the instrument and the observer agree.
        /// </summary>
        internal static string Name(M68000.EntryState state) => state switch
        {
            M68000.EntryState.Vector => "1 vector",
            M68000.EntryState.Status => "2 status",
            M68000.EntryState.PushPc => "3 push PC",
            M68000.EntryState.PushSr => "4 push SR",
            M68000.EntryState.LoadPc => "5 load PC",
            _ => string.Empty,
        };
    }
}
