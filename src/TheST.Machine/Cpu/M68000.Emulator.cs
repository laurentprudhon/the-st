// ============================================================================================
// M68000.Emulator.cs — the emulator's interface, not the part (ADR 0015 §6, ticket #85).
//
// Nothing in the core calls into what lives here; the harness reads it, and it is the one file
// allowed to hold time. Three rules, and they are the whole reason the block is a file:
//
//   · the counters and the per-record instruments are the *emulator's* facts, not the chip's state
//     — the part's own statement of the same thing is Pins.HALT and the sequencer's STOP state;
//   · every member is a view over the machine below (or the counter that reports it), never a second
//     copy of the core's state, and the manual has no word for any of them — which is why they are
//     inside a nested type and not on the surface (ADR 0015 §2);
//   · a duration is not storage: its name carries its unit and it may live only in this file
//     (ADR 0015 §5.1). `grep -nE 'Clocks|Ticks' src/TheST.Machine/Cpu/M68000.*.cs` hits this file,
//     a script's own local, and Pins.CLK — nothing else.
//
// Build split, by consumer (§6, and the trap that cost a session): a counter the **Release** build
// reads stays unconditional, because `boot` prints Instructions / BusCycles and cpu-dissection reaches
// them by reflection — a blanket `#if DEBUG` breaks the Release build and the tool, and neither break
// is visible to the corpus. Only the per-record instruments — the three observers and the seven
// LastFrame* columns — sit behind `#if DEBUG`, because a per-cycle observer in Release costs the very
// thing G8 measures.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    /// <summary>
    /// The emulator's interface (ADR 0015 §1, §6). Each member is documented as *not the part*: the
    /// chip has no such register, no such pin and no such counter, and none of them is graded.
    /// </summary>
    public sealed partial class Instruments
    {
        readonly M68000 _cpu;

        /// <summary>
        /// "register — storage inside the CPU, named, not addressed through memory" (§0.2).
        /// The instruments are none of the page's registers: this binds a set of views to the chip
        /// they read, which is why the type sits inside `M68000` and its members are counts.
        /// </summary>
        internal Instruments(M68000 cpu) => _cpu = cpu;

        /// <summary>One CPU clock is four ticks of the 32 MHz oscillator (ADR 0001) — the engine's unit.</summary>
        public const int TicksPerCpuClock = 4;

        // ---- the counters the Release boot reports and cpu-dissection reads by reflection ----------
        /// <summary>
        /// "one opcode word plus whatever extension words it needs" (§0.2).
        /// Instructions retired.
        /// </summary>
        public long Instructions { get; internal set; }

        /// <summary>
        /// "one transfer on the bus: 4 clock periods, 8 states (S0–S7)" (§0.5).
        /// Bus cycles issued (one per transfer, as the pins see it).
        /// </summary>
        public long BusCycles { get; internal set; }

        /// <summary>
        /// "a microword occupies one microcycle, so a microinstruction costs two clocks" (§6.1).
        /// The internal clocks the core charged between bus cycles.
        /// </summary>
        public long InternalClocks { get; internal set; }

        /// <summary>
        /// "interrupts at or below the mask are ignored: level L is taken only if L > mask" (§0.4).
        /// Interrupts taken (the level sampler's verdict, not the pin).
        /// </summary>
        public long InterruptsTaken { get; internal set; }

        /// <summary>
        /// "any event that diverts the CPU to a fixed handler: reset, fault, trap, trace, interrupt" (§0.4).
        /// Exception entries written.
        /// </summary>
        public long Exceptions { get; internal set; }

        /// <summary>
        /// "trace — single-step mode: with T=1, an exception follows every instruction" (§0.4).
        /// A debug instruction hook: instant, opcode and the address it was read from.
        /// </summary>
        public Action<long, ushort, uint>? Observer { get; set; }

        // ---- the harness's diagnosis of a quiet machine ------------------------------------------
        /// <summary>
        /// "the pin that stops the CPU at the end of the current bus cycle" (§0.4).
        /// Whether the chip stopped of its own accord. The part's own statement of the same fact is
        /// <see cref="Pins.HALT"/> held with the sequencer in its STOP state (ADR 0015 §1's table).
        /// </summary>
        public bool Halted
        {
            get
            {
                if (_cpu._halted && HaltReason is null)
                {
                    HaltReason = $"halted at pc={_cpu._au:x6} sp={_cpu._ssp:x8} t={_cpu.Clock}";
                }

                return _cpu._halted;
            }
        }

        /// <summary>
        /// "the pin that stops the CPU at the end of the current bus cycle" (§0.4).
        /// Why it stopped, as the harness reports it — a string, not a latch.
        /// </summary>
        public string? HaltReason { get; private set; }

        /// <summary>
        /// "loads SR, then stops executing until an interrupt above the new mask (or level 7) arrives" (§5.5).
        /// The `STOP` instruction's own latch, read composed: true from the state that wrote it until the
        /// wait that answers a request clears it (#254). It is not <see cref="Halted"/> — a parked part is
        /// not a broken one — and it is the fact the status cell's `stopped` is built from.
        /// </summary>
        public bool Stopped => _cpu._stopped;

        /// <summary>
        /// What the part is doing over the window that began at <paramref name="instructionsBefore"/> — a
        /// reading of <see cref="CpuActivityRule"/>'s three facts: the counter's movement over the window,
        /// then the two latches (#254).
        /// </summary>
        public CpuActivity ActivitySince(long instructionsBefore) =>
            CpuActivityRule.Of(Instructions != instructionsBefore, _cpu._stopped, _cpu._halted);

        // ---- the manual's state as text (§1.1) -------------------------------------------------
        // Each is *composed on read* from what the part holds — never built per instruction, because a
        // string per instruction in the Release boot is a G8 cost with no owner. `Family` is null and
        // `Instruction` reads "—" at an instruction boundary, so an instrument never shows the previous
        // instruction's value (the `--clocks` frame-columns bug, refused by name in §1.1).

        /// <summary>The word being executed, and whether the part is inside an instruction at all.</summary>
        internal ushort ExecutingWord;

        /// <summary>True between an instruction's decode and its closing steps.</summary>
        internal bool InInstruction;

        /// <summary>
        /// "the first word of an instruction: which operation, which registers, which size, which operands" (§0.2).
        /// The family of the instruction being executed, or null at a boundary (§1.1).
        /// </summary>
        public M68000.Family? Family =>
            InInstruction && M68000.Decode.TryDecode(ExecutingWord, out M68000.Decoded decoded)
                ? decoded.Family
                : null;

        /// <summary>
        /// "Extension words follow, in the order the operands are written" (§4).
        /// The instruction being executed, in the manual's own syntax — `"MOVE.W D0,(A1)+"` — or "—" at a
        /// boundary. Operands are composed from the encoding; a displacement or an immediate that lives
        /// in an extension word reads as `d16(An)` or `#…`, because the extension word is the queue's, not
        /// the opcode's.
        /// </summary>
        public string Instruction
        {
            get
            {
                if (!InInstruction || !M68000.Decode.TryDecode(ExecutingWord, out M68000.Decoded decoded))
                {
                    return "—";
                }

                return Format(ExecutingWord, decoded);
            }
        }

        /// <summary>
        /// "Four clock periods, eight states, two per clock" (§8.2).
        /// The bus cycle's state — `"S0"` … `"S7"`, §8.2's table's own names, and `"S0"` whenever no
        /// cycle is in progress (ADR 0015 §1.1). Composed **on read** from the cycle's own records by
        /// the `Bus` block (`M68000.Bus.cs`, #88), never built per cycle (G8): the state is a reading of
        /// what the leaf already does, so it cannot move a number.
        /// </summary>
        public string BusState => _cpu.BusPhase switch
        {
            M68000.BusState.S0 => "S0",
            M68000.BusState.S1 => "S1",
            M68000.BusState.S2 => "S2",
            M68000.BusState.S3 => "S3",
            M68000.BusState.S4 => "S4",
            M68000.BusState.S5 => "S5",
            M68000.BusState.S6 => "S6",
            _ => "S7",
        };

        // `EntryStep` and `Interrupt` are the exception logic's reads and live beside it, in
        // M68000.Exception.cs (#93): they report the entry's own state and the acknowledge's answer.

        // ---- the syntax (the manual's own spelling, tutorial §5) --------------------------------

        /// <summary>
        /// "size: 01 = byte, 11 = word, 10 = long" (§4).
        /// The suffix the encode field spells in the manual's own syntax, for an instrument that prints
        /// instructions; the memory forms' size 3 has no suffix and reads as the bare mnemonic.
        /// </summary>
        static string SizeSuffix(int size) => size switch { 0 => ".B", 1 => ".W", 2 => ".L", _ => string.Empty };

        /// <summary>
        /// "An addressing mode is a rule for computing an effective address" (§3).
        /// That rule, spelled out in the manual's syntax from the mode field alone: a register is
        /// `D0`, an indirect mode is `(A0)`, and an extension word's own value reads as `d16(An)` or
        /// `#…` because the queue holds it, not the opcode (§1.4).
        /// </summary>
        static string Ea(int mode, int register) => mode switch
        {
            0 => $"D{register}",
            1 => $"A{register}",
            2 => $"(A{register})",
            3 => $"(A{register})+",
            4 => $"-(A{register})",
            5 => $"d16(A{register})",
            6 => $"d8(A{register},Xn)",
            7 => register switch
            {
                0 => "abs.W",
                1 => "abs.L",
                2 => "d16(PC)",
                3 => "d8(PC,Xn)",
                4 => "#…",
                _ => "?",
            },
            _ => "?",
        };

        /// <summary>
        /// "Every instruction is one **opcode** word and, optionally, **extension words**" (§4).
        /// The word back as one line of the manual's syntax: the family names the mnemonic, and the
        /// switch below is §5's table read from the encoding's own fields (bits 11–9 the register,
        /// 8–6 the destination's mode, 5–3 the source's).
        /// </summary>
        static string Format(ushort opcode, M68000.Decoded d)
        {
            string name = d.Family.ToString().ToUpperInvariant();
            string size = SizeSuffix(d.Size);
            string one = Ea(d.Mode, d.Register);
            string two = Ea(d.SourceMode, d.SourceRegister);

            switch (d.Family)
            {
                case M68000.Family.Move:
                case M68000.Family.Movea:
                    return $"{name}{size} {Ea((opcode >> 3) & 0x7, opcode & 0x7)},{Ea((opcode >> 6) & 0x7, (opcode >> 9) & 0x7)}";

                case M68000.Family.Moveq:
                    return $"MOVEQ #{opcode & 0xFF},D{(opcode >> 9) & 0x7}";

                case M68000.Family.Add:
                case M68000.Family.Sub:
                case M68000.Family.And:
                case M68000.Family.Or:
                case M68000.Family.Eor:
                case M68000.Family.Cmp:
                    return ((opcode >> 6) & 0x7) == 4
                        ? $"{name}{size} D{(opcode >> 9) & 0x7},{one}"
                        : $"{name}{size} {two},D{(opcode >> 9) & 0x7}";

                case M68000.Family.Adda:
                case M68000.Family.Suba:
                case M68000.Family.Cmpa:
                    return $"{name}{size} {two},A{(opcode >> 9) & 0x7}";

                case M68000.Family.Addq:
                case M68000.Family.Subq:
                {
                    int quick = (opcode >> 9) & 0x7;
                    return $"{name}{size} #{(quick == 0 ? 8 : quick)},{one}";
                }

                case M68000.Family.Addx:
                case M68000.Family.Subx:
                case M68000.Family.Cmpm:
                case M68000.Family.Abcd:
                case M68000.Family.Sbcd:
                    return $"{name}{size} {two},{one}";

                case M68000.Family.Btst:
                case M68000.Family.Bchg:
                case M68000.Family.Bclr:
                case M68000.Family.Bset:
                    return (opcode & 0x0100) != 0
                        ? $"{name} D{(opcode >> 9) & 0x7},{one}"
                        : $"{name} #…,{one}";

                case M68000.Family.Bcc:
                    return $"B{ConditionName((opcode >> 8) & 0xF)} <label>";

                case M68000.Family.Scc:
                    return $"S{ConditionName((opcode >> 8) & 0xF)} {one}";

                case M68000.Family.Dbcc:
                    return $"DB{ConditionName((opcode >> 8) & 0xF)} D{opcode & 0x7},<label>";

                case M68000.Family.Asl:
                case M68000.Family.Asr:
                case M68000.Family.Lsl:
                case M68000.Family.Lsr:
                case M68000.Family.Rol:
                case M68000.Family.Ror:
                case M68000.Family.Roxl:
                case M68000.Family.Roxr:
                    // the encoding's own field, not `d.Size`: size 3 is the memory form (one word)
                    if (M68000.Decode.Size(opcode) == 3) return $"{name} {one}";
                    if ((opcode & 0x0020) != 0) return $"{name}{size} D{(opcode >> 9) & 0x7},D{opcode & 0x7}";
                    {
                        int count = (opcode >> 9) & 0x7;
                        return $"{name}{size} #{(count == 0 ? 8 : count)},D{opcode & 0x7}";
                    }

                case M68000.Family.Trap:
                    return $"TRAP #{opcode & 0xF}";

                case M68000.Family.Exg:
                    return (opcode & 0xFFF8) == 0xC140
                        ? $"EXG D{(opcode >> 9) & 0x7},D{opcode & 0x7}"
                        : (opcode & 0xFFF8) == 0xC148
                            ? $"EXG A{(opcode >> 9) & 0x7},A{opcode & 0x7}"
                            : $"EXG D{(opcode >> 9) & 0x7},A{opcode & 0x7}";

                case M68000.Family.Ext:
                    return $"EXT{size} D{opcode & 0x7}";

                case M68000.Family.Swap:
                    return $"SWAP D{opcode & 0x7}";

                case M68000.Family.Lea:
                case M68000.Family.Pea:
                case M68000.Family.Jmp:
                case M68000.Family.Jsr:
                case M68000.Family.Neg:
                case M68000.Family.Negx:
                case M68000.Family.Clr:
                case M68000.Family.Not:
                case M68000.Family.Tst:
                case M68000.Family.Tas:
                case M68000.Family.Nbcd:
                case M68000.Family.Movem:
                case M68000.Family.MoveFromSr:
                case M68000.Family.MoveToSr:
                case M68000.Family.MoveToCcr:
                    return $"{name} {one}";

                default:
                    return name;
            }
        }

        /// <summary>
        /// "`cccc` is the 4-bit field shared by `Bcc`, `DBcc` and `Scc`" (§5.6).
        /// The field's sixteen names from §5.6's table — and `RA`/`SR` for the two the page calls
        /// always/never, which is how the manual writes them on a `Bcc` and an `Scc`.
        /// </summary>
        static string ConditionName(int condition) => condition switch
        {
            0x2 => "HI", 0x3 => "LS", 0x4 => "CC", 0x5 => "CS", 0x6 => "NE", 0x7 => "EQ",
            0x8 => "VC", 0x9 => "VS", 0xA => "PL", 0xB => "MI", 0xC => "GE", 0xD => "LT",
            0xE => "GT", 0xF => "LE", 0x0 => "RA", _ => "SR",
        };

#if DEBUG
        // ---- the per-record instruments (--trace / --clocks print them) --------------------------
        /// <summary>
        /// The dispatch path the current word took (§89's decode golden): `alu-word`, `line:4`,
        /// `script:lea`, … — the entry point that claimed it, written by the dispatch itself and read
        /// by `decode-golden` and nothing else. `internal`, so ADR 0015 §1's surface does not grow.
        /// </summary>
        internal string? LastDispatch;

        /// <summary>
        /// "All three function codes are driven, so a slave can tell a program fetch from a data access and a supervisor access from a user one" (§8.1).
        /// Every bus cycle the core performs, as the corpus's own <c>transactions</c> record it —
        /// write?, function code, address, data. It exists so the core's cycle list can be printed
        /// beside a record's reference trace (ADR 0009 §4's revision: that trace is the bar).
        /// </summary>
        public Action<bool, int, uint, ushort>? CycleObserver { get; set; }

        /// <summary>
        /// "Wait states stretch the current microword, not a separate counter" (§6.1).
        /// Every internal clock the core charges, in order with its bus cycles. The corpus states the
        /// same thing as its <c>["n", cycles]</c> transactions, so this is what makes the *placement*
        /// of the internal work comparable, not only its total.
        /// </summary>
        public Action<int>? ClockObserver { get; set; }

        /// <summary>
        /// "exception entry adds the two stacked words and the vector fetch" (§9).
        /// The group-0/1 frame's saved program counter candidates, written at an entry: this column
        /// and the three below it are the frame's candidates, each read from its own latch — `PC`,
        /// the fetch pointer, the counter — which is how which word the frame saves gets graded.
        /// </summary>
        public uint LastFramePc { get; internal set; }

        public uint LastFrameFetchPointer { get; internal set; }

        public uint LastFramePcCounter { get; internal set; }

        /// <summary>
        /// "the address pushed by an exception is the address of the instruction after the one running
        /// — except on a fault, where it is the faulting instruction" (§1.4).
        /// `AT` — the instruction's own address (the temporary the decode declared), not the
        /// address of the word in `IR`: #87 moved the reading with the register.
        /// </summary>
        public uint LastFrameIrAddress { get; internal set; }

        /// <summary>
        /// "the address pushed by an exception is the address of the instruction after the one running — except on a fault, where it is the faulting instruction" (§1.4).
        /// Whether the instruction had fetched a word of its own, and whether its trailing fetch ran.
        /// </summary>
        public bool LastFrameRefetched { get; internal set; }

        public bool LastFrameTrailing { get; internal set; }

        /// <summary>
        /// "the index selecting one vector; its address is number × 4" (§0.4).
        /// The vector whose frame was written (2/3 are the group-0 frames).
        /// </summary>
        public int LastFrameVector { get; internal set; }

        /// <summary>
        /// "exception entry, in the order the part performs it" (§6).
        /// Every step of an exception entry, in order, as the entry's own states name them — the
        /// `--trace` witness for the entry (§1.1). `internal`, so ADR 0015 §1's surface does not grow.
        /// </summary>
        internal Action<M68000.EntryState>? EntryObserver { get; set; }
#endif
    }

    /// <summary>
    /// "Those 18 longwords and the SR are the whole CPU state" (§1.1).
    /// The emulator's view of this chip (ADR 0015 §1, §6): `cpu.Emulator.BusCycles`. The nested type is
    /// a *place*, so it is reached through this accessor — named <c>Emulator</c> because C# will not let
    /// a member and a nested type carry one name (CS0102), and because this is the emulator's face, not
    /// the part's. It owns the counters and the per-record instruments, never the part's state.
    /// </summary>
    public Instruments Emulator { get; }

    /// <summary>
    /// "The top nibble of the opcode word selects the family, so a decoder starts there" (§10).
    /// Records the dispatch path that claimed the current word (§89's decode golden). One call per
    /// claim, from the dispatch itself — the three top-level script tests, the line's `case`, and the
    /// script a handler hands the word to. `[Conditional("DEBUG")]` erases the call in Release, and
    /// `Instruments.LastDispatch` is internal, so neither the Release loop nor the surface sees it.
    /// </summary>
    [System.Diagnostics.Conditional("DEBUG")]
    void Claim(string path)
    {
#if DEBUG
        Emulator.LastDispatch = path;
#endif
    }
}
