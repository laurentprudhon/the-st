using System.Runtime.CompilerServices;

namespace TheST.Machine.Cpu;

/// <summary>
/// The 68000 core (ADR 0009, design/cpu-core.md). One bus cycle is a masked control record on the bus
/// wire, a subscription to the System Control Unit's answer, a data sample that resolves on the stack
/// and a release record — and its cost is the elapsed machine time, never a returned number.
///
/// <para>
/// What this build does and does not carry from the ADR, stated so it is not mistaken for the finished
/// core: the three machines are here as state fields and a driving switch; the bus leaf, the reset
/// sequence and the exception script are ADR 0009's. The prefetch is §4's queue — <c>IRD</c>, <c>IR</c>
/// and <c>IRC</c>, with a jump, a branch, an <c>RTE</c>/<c>RTR</c> or an exception entry refilling it at
/// its target — so an instruction fetches as many words as it has, extension words come out of the
/// queue rather than off the bus, and the program counter a group-0/2 frame saves is the address of the
/// word in <c>IR</c> with no offset arithmetic. What is still deferred is Level 2's per-opcode placement
/// of the trailing fetch inside the instruction (the prefetch class's order against a write), because
/// §4's revision takes the class as a datum and leaves its placement to the micro-op script.
/// </para>
/// </summary>
public sealed partial class M68000 : Chip
{
    // ---- clock ---------------------------------------------------------------------------
    /// <summary>One CPU clock is four ticks of the 32 MHz oscillator: the 8 MHz bus.</summary>

    // The register file, the pipeline cells and the ALU's latches live in M68000.Registers.cs —
    // storage and nothing else (ADR 0015 §4). What stays here is the prefetch queue's *bookkeeping*:
    // the words are `IRC`/`IR`/`IRD`, and these are the positions the core keeps about them.

    // ---- the prefetch queue's position (ADR 0009 §4) --------------------------------------
    // An instruction's extension words come out of the queue and what it fetches is its own word
    // count, so the queue's head trails the adder by a word. The position is **derived**
    // (`BoundaryPosition`, M68000.ControlStores.cs) from the adder the read leaves, and `_at`
    // (Registers) is the instruction's own address, which the decode declares at the boundary.


    // The instruction's own address is not a field: `AT` is the address temporary the die's boundary
    // leaves on the opcode's word (§5.3), so a group-1/2 frame's "instruction's own address" and every
    // script's PC-relative base read it there (#87). A group-1/2 frame saves it for the illegal and
    // privilege exceptions (MAME's corpus, measured over 21 311 frames) and the address past the
    // instruction for `TRAP`/`TRAPV`/`CHK`/a divide — see `SavesInstructionAddress`.

    // a jump, a branch, a return or an exception entry refilled the queue at its target: the closing
    // steps belong to an instruction that fell through, so the loop skips them for this one
    bool _flowTransferred;

    // the instruction has issued its one trailing fetch (before the write for class 0, at the closing
    // steps for class 1)
    bool _trailingFetched;

    // a MOVE's absolute-long destination consumed the queue whole (its pair is one pop, ADR 0009 §4's
    // per-opcode placement): IRD/IR hold the address's own two words, so the closing steps read the
    // next opcode's pair instead of shifting what is there
    bool _queueShort;

    // a control transfer's first extension word came out of the queue with no read behind it (a jump
    // abandons the stream it would refill), so the pipeline's position no longer trails `_au` by a word
    bool _freePop;

    bool _halted;
    bool _stopped;

    // the fault a bus cycle reports, read by the caller — never an exception
    uint _faultAddress;

    // the fault's own detail, for the group-0 frame (design/cpu-core.md §7): which word was being
    // executed, whether the access was a write, and whether the fault was the fetch of an odd
    // program counter rather than a data access
    ushort _opcode;

    bool _faultWrite;
    bool _faultIsFetch;
    bool _addressError;

    /// <summary>
    /// The saved program counter a <b>fetch</b> fault puts in the group-0 frame, when the script has decided
    /// it. MAME's <c>m_pc</c> at that instant is the script's own business: the <c>b</c>/<c>malw3</c> states
    /// put the jump's target there (<c>BSR</c> — 1 271 records, <c>saved − opcode</c> = the displacement), the
    /// <c>bbci3</c> state leaves the boundary's word (<c>JMP</c> — 911 records, +2 on every shape, whatever
    /// the shape read to build its target). The default is the fetch state's own declaration — a state's
    /// <c>m_pc = m_au</c> is <see cref="CopyAuToPc"/>, and that is what a fault inside an instruction's own
    /// trailing fetch measures, where <c>m_pc</c> has not moved yet; a script that needs another number
    /// says so with <see cref="FrameSavesOnFetch"/>.
    /// </summary>
    uint _frameFetchPc;

    bool _frameFetchPcDeclared;

    /// <summary>
    /// The word a group-0 frame records as "the instruction" (MAME's <c>m_ird</c>). It is the opcode,
    /// except where the store state reloads <c>m_ird</c> from the queue: the word and long
    /// <c>MOVE</c> into <c>-(An)</c> (<c>rmmw1</c> does <c>m_ir = m_irc</c>, then <c>mmmw2</c> does
    /// <c>m_ird = m_ir</c>), so that frame saves the <b>queue head</b> — the word at the instruction's
    /// next address — where every other class saves the opcode (measured: 115 MOVE.w records).
    /// </summary>
    ushort _frameInstructionWord;

    bool _frameInstructionWordDeclared;

    // The counters, the observers and the per-record instruments are the emulator's interface, not
    // the part's: they live in M68000.Emulator.cs behind `Instruments` (ADR 0015 §6, #85).

    readonly ValueLog _answerLog;
    readonly ValueLog _mdLog;
    readonly ValueLog _iplLog;

    /// <summary>
    /// "BR, BG, BGACK — request, grant, grant acknowledge" (§8.1).
    /// The grant chain's nets (ADR 0019 §2): the unit's two inputs and its one output.
    /// </summary>
    internal BusGrant Grant { get; }

    /// <summary>The `BG` level this part last drove — the record is the edge, never a repeated level.</summary>
    bool _bgDriven;

    /// <summary>
    /// "No other register is defined by reset; software must not assume zeros" (§11).
    /// The core, with the grant chain it is wired to. A bench that boots no machine passes none: then
    /// the core holds a chain nothing drives, which is the corpus's own condition (a single step has no
    /// requester), and its `BR`/`BGACK` pins read false for the whole run.
    /// </summary>
    public M68000(Engine engine, int id, BusGrant? grant = null)
        : base(engine, id, "CPU")
    {
        Emulator = new Instruments(this);
        Pads = new Pins(this);
        Grant = grant ?? new BusGrant(engine, scuId: -1, blitterId: -2);
        _answerLog = engine.Log(Wires.Answer);
        _mdLog = engine.Log(Wires.Md);
        _iplLog = engine.Log(Wires.Ipl);
    }

    /// <summary>
    /// "BR is sampled every cycle" (§8.4).
    /// Takes the unit's inputs off the wires and gives it clock edges, then publishes `BG` if the
    /// grant's level moved. The engine has no sub-tick clock, so one resume stands for one falling
    /// edge: two samples make an input valid (Figure 5-17) and the second of them decides, which is
    /// why a call is two `Clock()`s. The **intervals** between two ownership instants are the
    /// latencies ADR 0019 §7 counts — never a schedule and never a wake of their own.
    /// </summary>
    void ClockArbitration(long edges = 2)
    {
        PinsToUnit();

        for (long edge = 0; edge < edges; edge++)
        {
            Arbitration.Clock();
        }

        PublishGrant();
    }

    /// <summary>
    /// "BR, BG, BGACK — request, grant, grant acknowledge" (§8.1).
    /// The unit's two inputs are the nets' levels — its pins, read where the chain lands.
    /// </summary>
    void PinsToUnit()
    {
        Arbitration.Br = Grant.Br.Level;
        Arbitration.Bgack = Grant.Bgack.Level;
    }

    /// <summary>
    /// "BG is granted at the end of the current bus cycle, not immediately" (§8.4).
    /// `BG` is an output on a wire: the grant's **edge** is the record. A release is as much of a
    /// crossing as an assertion — it is what returns the bus — so both are written, one record each.
    /// </summary>
    void PublishGrant()
    {
        if (Arbitration.Grant == _bgDriven)
        {
            return;
        }

        _bgDriven = Arbitration.Grant;
        Grant.Bg.Drive(this, Clock, _bgDriven);
    }

    /// <summary>
    /// "the CPU finishes the current cycle, releases the bus and waits; on release it reruns the interrupted cycle" (§8.4).
    /// The bus's return: a cycle may not begin while the part has granted the bus away — `AS` stays
    /// negated until the acknowledge is negated (ADR 0019 §4). Each wire edge is one resume and one
    /// pair of samples; the wait ends when the unit is `top` again. It is only ever entered when a
    /// grant is out, so a machine nobody asks costs one bool per cycle and no wake at all.
    /// </summary>
    async SimTask ReturnBusAsync()
    {
        long brSeq = LastSeq(Wires.Br);
        long ackSeq = LastSeq(Wires.Bgack);

        while (!Arbitration.OwnsBus)
        {
            ClockArbitration();

            if (Arbitration.OwnsBus)
            {
                return;
            }

            await WaitFor(long.MaxValue, Wires.Bgack, ackSeq, Wires.Br, brSeq, default, 0, default, 0);
            brSeq = LastSeq(Wires.Br);
            ackSeq = LastSeq(Wires.Bgack);
        }
    }

    /// <summary>
    /// "BR is sampled every cycle" (§8.4).
    /// The wire's last record's sequence number — the token a wait is armed against, so an edge that lands between two looks is not missed.
    /// </summary>
    long LastSeq(Channel wire)
    {
        ValueLog log = Engine.Log(wire);
        return log.Count > 0 ? log[^1].Seq : long.MinValue;
    }

    // ---- registers -----------------------------------------------------------------------

    // ---- the programmer's model (ADR 0015 §1) ---------------------------------------------
    // Every member below is a *view* over the machine underneath and none owns a field of its own, so
    // there is one copy of the state and these are the manual's names for its doors (tutorial §1.1–§1.3).
    // A register is 32 bits (ADR 0015 §3): a word write leaves the high half standing, a byte write the
    // rest of the low half.

    /// <summary>
    /// "arithmetic, shifting, BCD, division, bit numbers" (§1.1).
    /// One data register, and `D1`–`D7` below are the page's own list: a whole 32-bit cell, handed over unchanged.
    /// </summary>
    public uint D0 { get => _d[0]; set => _d[0] = value; }
    public uint D1 { get => _d[1]; set => _d[1] = value; }
    public uint D2 { get => _d[2]; set => _d[2] = value; }
    public uint D3 { get => _d[3]; set => _d[3] = value; }
    public uint D4 { get => _d[4]; set => _d[4] = value; }
    public uint D5 { get => _d[5]; set => _d[5] = value; }
    public uint D6 { get => _d[6]; set => _d[6] = value; }
    public uint D7 { get => _d[7]; set => _d[7] = value; }

    /// <summary>
    /// "addresses, counters, base registers" (§1.1).
    /// One address register of `A0`–`A6`; `A7` is the stack pointer's own member, so this group stops at six.
    /// </summary>
    public uint A0 { get => _a[0]; set => _a[0] = value; }
    public uint A1 { get => _a[1]; set => _a[1] = value; }
    public uint A2 { get => _a[2]; set => _a[2] = value; }
    public uint A3 { get => _a[3]; set => _a[3] = value; }
    public uint A4 { get => _a[4]; set => _a[4] = value; }
    public uint A5 { get => _a[5]; set => _a[5] = value; }
    public uint A6 { get => _a[6]; set => _a[6] = value; }

    /// <summary>
    /// "On this CPU it is A7 — whichever of two hidden pointers is current" (§0.2).
    /// A7 is the live one — <c>SSP</c> in supervisor mode, <c>USP</c> in user mode (§1.3) — and the
    /// getter and setter are the only place the mode picks which cell a write lands in.
    /// </summary>
    public uint A7
    {
        get => Supervisor ? _ssp : _usp;
        set
        {
            if (Supervisor)
            {
                _ssp = value;
            }
            else
            {
                _usp = value;
            }
        }
    }

    /// <summary>
    /// PC is "the next instruction word to be fetched" (§1.4) — the address adder's value, which every
    /// program read issues at and moves by two (#195). It is the surface's view of `AU`, so at a boundary
    /// it names the read past the two words the queue already holds.
    /// </summary>
    public uint PC { get => _au; set => _au = value; }

    /// <summary>
    /// "flags, interrupt mask, mode, trace" (§1.1).
    /// SR, whole (§1.1); the bits the manual leaves undefined read back zero because nothing sets them.
    /// </summary>
    public ushort SR { get => _sr; set => _sr = value; }

    /// <summary>
    /// "condition code register: the low byte of SR, holding X N Z V C" (§0.1).
    /// CCR — the low five bits of SR (§0.1, §1.2).
    /// </summary>
    public byte CCR { get => (byte)(_sr & 0x1F); set => _sr = (ushort)((_sr & ~0x1F) | (value & 0x1F)); }

    /// <summary>
    /// "Both are full 32-bit registers; only one is reachable as A7 at a time" (§1.3).
    /// The user stack, hidden while `S`=1 — §1.3's other name for `A7`.
    /// </summary>
    public uint USP { get => _usp; set => _usp = value; }
    /// <summary>
    /// "Both are full 32-bit registers; only one is reachable as A7 at a time" (§1.3).
    /// The supervisor stack, hidden while `S`=0 — the one an exception entry pushes on.
    /// </summary>
    public uint SSP { get => _ssp; set => _ssp = value; }

    /// <summary>
    /// "X N Z V C, bits 4–0 — the flags of §0.1" (§1.2).
    /// A bit of `SR` as a level, with no field of its own: the mask names the bit, and every flag and mode member reads through here.
    /// </summary>
    bool Bit(int mask) => (_sr & mask) != 0;
    /// <summary>
    /// "only partly written by ANDI/ORI/EORI to SR" (§1.2).
    /// Its write half: the mask's bit is set or cleared and every other bit of `SR` stands.
    /// </summary>
    void SetBit(int mask, bool value) => _sr = (ushort)(value ? _sr | mask : _sr & ~mask);

    /// <summary>
    /// "after the next instruction, exception 9 (vector $24) is taken" (§1.2).
    /// Trace (§1.2).
    /// </summary>
    public bool T { get => Bit(0x8000); set => SetBit(0x8000, value); }

    /// <summary>
    /// "A7 becomes SSP; privileged instructions are allowed" (§1.2).
    /// Supervisor (§1.2).
    /// </summary>
    public bool S { get => Bit(0x2000); set => SetBit(0x2000, value); }

    /// <summary>
    /// "interrupts of level ≤ mask are ignored; 7 is never ignored" (§1.2).
    /// The mask's top bit; `I1` and `I0` complete §1.2's field, and `InterruptMask` is the number it makes.
    /// </summary>
    public bool I2 { get => Bit(0x0400); set => SetBit(0x0400, value); }
    /// <summary>
    /// "interrupts of level ≤ mask are ignored" (§1.2).
    /// The mask's middle bit — level *L* is taken only if *L* > mask (§0.4).
    /// </summary>
    public bool I1 { get => Bit(0x0200); set => SetBit(0x0200, value); }
    /// <summary>
    /// "interrupts of level ≤ mask are ignored" (§1.2).
    /// The mask's low bit, the last of the three the comparison reads.
    /// </summary>
    public bool I0 { get => Bit(0x0100); set => SetBit(0x0100, value); }

    /// <summary>
    /// "a copy of the carry that survives the instruction, so ADD, ADDX, ADDX… can chain over multi-word numbers" (§0.1).
    /// The extend bit — the one the chain forms read, and the only flag `X`'s siblings do not share.
    /// </summary>
    public bool X { get => Bit(0x0010); set => SetBit(0x0010, value); }
    /// <summary>
    /// "sign of the result" (§0.1).
    /// The result's top bit, as the width of the operation defines it.
    /// </summary>
    public bool N { get => Bit(0x0008); set => SetBit(0x0008, value); }
    /// <summary>
    /// "result is all zeros" (§0.1).
    /// Set when the masked result is zero; the chain forms only ever clear it (§5.2).
    /// </summary>
    public bool Z { get => Bit(0x0004); set => SetBit(0x0004, value); }
    /// <summary>
    /// "1 when a signed result does not fit: two positives gave a negative, or two negatives gave a positive" (§0.1).
    /// The overflow flag, computed from the operands' and the result's signs.
    /// </summary>
    public bool V { get => Bit(0x0002); set => SetBit(0x0002, value); }
    /// <summary>
    /// "1 when an unsigned add carried out of the top bit, or a subtract borrowed into it" (§0.1).
    /// The carry flag — the unsigned test, and the half of the adder's answer `Bcc` reads.
    /// </summary>
    public bool C { get => Bit(0x0001); set => SetBit(0x0001, value); }

    /// <summary>
    /// "the privileged mode (S=1 in SR), where instructions that touch machine control state are allowed" (§0.2).
    /// The S bit as the core reads it everywhere (the manual's <c>S</c>, §1.2).
    /// </summary>
    bool Supervisor => S;

    /// <summary>
    /// "interrupts at or below the mask are ignored: level L is taken only if L > mask" (§0.4).
    /// The interrupt mask as a number — I2:I1:I0 (§1.2), for the level comparison only.
    /// </summary>
    int InterruptMask => (I2 ? 4 : 0) | (I1 ? 2 : 0) | (I0 ? 1 : 0);

    /// <summary>
    /// "only one is reachable as A7 at a time" (§1.3).
    /// A register by number, with 7 resolving to the live `A7` — the one case where the number alone does not name a cell.
    /// </summary>
    uint GetA(int index) => index == 7 ? A7 : _a[index];

    /// <summary>
    /// "A mode switch copies nothing — it renames A7" (§1.3).
    /// The write half: index 7 goes through `A7`, so the write lands in the stack pointer the mode selects.
    /// </summary>
    void SetA(int index, uint value)
    {
        if (index == 7)
        {
            A7 = value;
        }
        else
        {
            _a[index] = value;
        }
    }

    /// <summary>
    /// Internal work between bus cycles — the only way the core moves its own clock.
    ///
    /// <para>
    /// Each <paramref name="cpuClocks"/> is a count of CPU clocks: a microword occupies one
    /// <b>microcycle</b> and spends two, and one that must complete a bus access spends four
    /// (<see cref="Microcycle"/> names the phases; the arithmetic here is the only place they are
    /// spent).
    /// </para>

    /// <para>
    /// It is a <b>wait</b>, not an <c>Advance</c>: the machine has one timeline, so a CPU that runs its
    /// own clock forward without suspending takes it past machine time, the beam and the timers fall
    /// behind, and the boot loses its counts (measured: 300 frames never reached the desktop). The
    /// delay is therefore armed as a date on the answer wire, which has nothing pending at that moment,
    /// so the machine advances in step and the CPU resumes at exactly <c>Clock + n × 4</c> ticks.
    /// </para>
    ///
    /// <para>
    /// "a microinstruction costs two clocks" (§6.1).
    ///
    /// <b>The charge is a floor, and the bus stretches it</b> (`m68000-silicon-implementation.md`
    /// §6.1): a microword is one microcycle — two clocks — and one that must complete a bus operation
    /// is four. A <b>wait state</b> does not cost a counter of its own: the sequencer holds the
    /// microword at the end of its microcycle until the bus cycle reaches its last state, so every wait
    /// lengthens *this* wait by a full period. That is why the number here is what the script's states
    /// spend and never a measured instruction length: `Cycle`'s
    /// <c>WaitFor(Wires.Answer)</c> resumes the core at the answer's own instant, so a slow
    /// memory's delay lands in the state that asked for the access.
    /// </para>
    /// </summary>
    /// <param name="prefetch">
    /// Whether an idle clock may be spent on the pipeline's prefetch — the hardware's own use of one,
    /// and the reason a faulting instruction's frame saves a deeper counter than this core's lazy queue
    /// used to (#76: MAME's microcode has an explicit prefetch op between its idle runs). Only the two
    /// body charges ask for it; a leading charge (a branch, a jump) must not, because the word it would
    /// fetch is the fall-through the control transfer is about to abandon, and an exception entry's
    /// charges must not, because the handler's refill has not happened yet.
    /// </param>
    async SimTask ClocksAsync(int cpuClocks, bool prefetch = false)
    {
        if (cpuClocks <= 0)
        {
            return;
        }

        if (prefetch)
        {
            await PrefetchAsync();
        }

        Emulator.InternalClocks += cpuClocks;
#if DEBUG
        Emulator.ClockObserver?.Invoke(cpuClocks);
#endif
        await WaitUntil(Clock + cpuClocks * Instruments.TicksPerCpuClock);
    }

    // ---- flags ---------------------------------------------------------------------------
    const ushort FlagC = 0x0001;
    const ushort FlagV = 0x0002;
    const ushort FlagZ = 0x0004;
    const ushort FlagN = 0x0008;
    const ushort FlagX = 0x0010;

    /// <summary>The bits a 68000 stores in its status register: T, S, I2–I0 and the condition codes.</summary>
    const ushort DefinedSr = 0xA71F;

    /// <summary>
    /// "size: 01 = byte, 11 = word, 10 = long" (§4).
    /// The width the encode field names, in bits — the arithmetic every mask and sign test below is built on.
    /// </summary>
    int SizeBits(int size) => size == 0 ? 8 : size == 1 ? 16 : 32;

    /// <summary>
    /// "two's complement — how signed integers are stored: −n is 2^width − n" (§0.1).
    /// The width's low mask, so a result is cut to the operand's own size before any flag is set.
    /// </summary>
    uint SizeMask(int size) => size == 0 ? 0xFFu : size == 1 ? 0xFFFFu : 0xFFFFFFFFu;

    /// <summary>
    /// "sign extension — widening a value by copying its top bit into the new high bits" (§0.1).
    /// That top bit itself, which is the bit `N` and every sign test read.
    /// </summary>
    int SignBit(int size) => size == 0 ? 0x80 : size == 1 ? 0x8000 : unchecked((int)0x80000000u);

    /// <summary>
    /// "$FF as a byte becomes $FFFF as a word, so −1 stays −1" (§0.1).
    /// The operand as a signed number in its own width, for the tests that need a magnitude rather than a bit pattern.
    /// </summary>
    long Signed(uint value, int size) => size switch
    {
        0 => (sbyte)(value & 0xFF),
        1 => (short)(value & 0xFFFF),
        _ => (int)value,
    };

    /// <summary>
    /// "N Z, V C=0" (§5.3).
    /// The logic group's flags (`AND`/`OR`/`EOR`/`NOT`/`TST`): `N` and `Z` from the result, `V` and `C` cleared, and `X` left standing.
    /// </summary>
    void SetLogicFlags(uint result, int size)
    {
        uint mask = SizeMask(size);
        result &= mask;
        _sr = (ushort)(_sr & ~(FlagN | FlagZ | FlagV | FlagC));
        if (result == 0) _sr |= FlagZ;
        if ((result & (uint)SignBit(size)) != 0) _sr |= FlagN;
    }

    /// <summary>
    /// "N = top bit of the result" (§5.2).
    /// An add's five flags from one pass: `C`/`X` out of the top bit, `V` from the signs, `N`/`Z` from the result.
    /// </summary>
    void SetAddFlags(uint source, uint destination, uint result, int size)
    {
        uint mask = SizeMask(size);
        uint sign = (uint)SignBit(size);
        source &= mask;
        destination &= mask;
        result &= mask;

        _sr = (ushort)(_sr & ~(FlagN | FlagZ | FlagV | FlagC | FlagX));
        if (result == 0) _sr |= FlagZ;
        if ((result & sign) != 0) _sr |= FlagN;
        if (((source ^ result) & (destination ^ result) & sign) != 0) _sr |= FlagV;
        if (result < destination || result < source) _sr |= (ushort)(FlagC | FlagX);
    }

    /// <summary>
    /// "1 when an unsigned add carried out of the top bit, or a subtract borrowed into it" (§0.1).
    /// The subtract's mirror: `C`/`X` is the borrow, and `V` is set when the operands' signs agree and the result's sign is the wrong one.
    /// </summary>
    void SetSubFlags(uint source, uint destination, uint result, int size)
    {
        uint mask = SizeMask(size);
        uint sign = (uint)SignBit(size);
        source &= mask;
        destination &= mask;
        result &= mask;

        _sr = (ushort)(_sr & ~(FlagN | FlagZ | FlagV | FlagC | FlagX));
        if (result == 0) _sr |= FlagZ;
        if ((result & sign) != 0) _sr |= FlagN;
        if (((source ^ destination) & (result ^ destination) & sign) != 0) _sr |= FlagV;
        if (destination < source) _sr |= (ushort)(FlagC | FlagX);
    }

    /// <summary>
    /// "ADDX, SUBX, NEGX, ABCD and SBCD never set Z — they only clear it when the result is non-zero" (§5.2).
    /// <c>ADDX</c>/<c>SUBX</c> flags: N, V, C and X as for a plain add or subtract, and <b>Z only ever
    /// cleared, never set</b> — Motorola's rule, so that a multi-precision chain reports the whole
    /// result rather than its last limb. The corpus pins it: a byte sum that comes out zero leaves Z
    /// as it was (FINDINGS row 41).
    /// </summary>
    void SetExchangeFlags(bool subtract, uint source, uint destination, uint result, int size)
    {
        // The carry has to be seen in a wider width than the operand: `0xFF + 0x4A + X` carries out
        // of a byte, and masking the source first loses exactly that carry.
        uint mask = SizeMask(size);
        uint sign = (uint)SignBit(size);
        uint src = source & mask;
        uint dst = destination & mask;
        uint res = result & mask;
        uint extended = (uint)((_sr & FlagX) != 0 ? 1 : 0);

        bool carry;
        bool overflow;

        if (subtract)
        {
            carry = dst < src + extended;
            overflow = (((src ^ dst) & (res ^ dst) & sign) != 0);
        }
        else
        {
            carry = (ulong)src + dst + extended > mask;

            // the extend bit does not enter the overflow test: V is "the result's sign does not fit
            // the operands' signs", and the corpus pins it on `0x7F + 0x6A + X` (V set) as well as
            // on `0xE9 + 0x7B + X` (V clear)
            overflow = ((src ^ res) & (dst ^ res) & sign) != 0;
        }

        ushort zero = (ushort)(_sr & FlagZ);

        _sr = (ushort)(_sr & ~(FlagN | FlagZ | FlagV | FlagC | FlagX));
        if (carry) _sr |= (ushort)(FlagC | FlagX);
        if ((res & sign) != 0) _sr |= FlagN;
        if (overflow) _sr |= FlagV;

        // Z is only ever cleared: a zero result leaves it as it was, so that a multi-precision chain
        // reports the whole result rather than its last limb
        if (res == 0)
        {
            _sr = (ushort)(_sr | zero);
        }
    }

    /// <summary>
    /// "computes Dn − source and keeps only the flags" (§5.2).
    /// A comparison's flags: N, Z, V and C as a subtraction, and X untouched (CMP, CMPA, CMPM).
    /// </summary>
    void SetCompareFlags(uint source, uint destination, uint result, int size)
    {
        bool extend = (_sr & FlagX) != 0;
        SetSubFlags(source, destination, result, size);
        _sr = (ushort)(extend ? _sr | FlagX : _sr & ~FlagX);
    }

    // ---- the bus -------------------------------------------------------------------------

    readonly record struct BusResult(ushort Data, bool Faulted, bool VectorProvided);

    bool _busFaulted;
    long _answerSeq = long.MinValue;

    /// <summary>
    /// The bus status of the last cycle the instruction attempted (<c>m_base_ssw</c>): program space
    /// for a fetch and for the operand read a PC-relative shape takes out of the instruction stream,
    /// data space for every other operand cycle. The group-0 frame records it, and it is <em>not</em>
    /// the same fact as <see cref="_faultIsFetch"/> — a faulted program-space operand read keeps the
    /// instruction's own saved counter (#78: the `(d16,PC)`/`(d8,PC,Xn)` class).
    /// </summary>
    bool _faultProgram;

    // ---- a post-increment lands with the access, not with the address ---------------------------
    // `(An)+` computes its address, performs the access, and only then moves the register. The core
    // still increments eagerly (one assignment), but remembers where it started, so an access that
    // faults can put the register back: the corpus measures it — `MOVE.w <ea>, (A5)+` onto an odd
    // address leaves A5 where it was, while `-(An)` keeps its decrement (FINDINGS row 42).
    int _postIncrementReg = -1;
    uint _postIncrementFrom;

    /// <summary>
    /// "An, then An += 1/2/4 by size" (§3).
    /// Remembers the register and its value before a post-increment's access, so a fault can put it back (`SettlePostIncrement`).
    /// </summary>
    void PostIncremented(int reg, uint from)
    {
        _postIncrementReg = reg;
        _postIncrementFrom = from;
    }

    /// <summary>
    /// "An address error beats the instruction's own effect: it is raised when the access is attempted, so the instruction never completes" (§6.2).
    /// Puts a post-incremented register back when the access did not land — for **every** instruction,
    /// which is the hardware's rule and the one ruling #72 settled: the 68000 does not move `An` on a
    /// faulting word `(An)+` access, while MAME's scripts commit the increment before the read (T2:
    /// WinUAE's tester, corrected against real Amigas; `tests/680x0/CONFORMANCE.md` §3). The corpus
    /// records MAME's stepped value, so `cpu-tests` grades these records against the corrected
    /// expectation — the one class where the corpus is not the authority.
    /// <para>A shape that commits <em>after</em> its access (the long forms, `pinl3`; the word reads,
    /// `pinw2`) registers no pending increment at all, so the restore cannot reach it.</para>
    /// </summary>
    void SettlePostIncrement(bool faulted)
    {
        if (faulted && _postIncrementReg >= 0)
        {
            SetA(_postIncrementReg, _postIncrementFrom);
        }

        _postIncrementReg = -1;
    }

    /// <summary>
    /// The access class of one bus cycle (tutorial §8.1's function-code table; MAME's <c>m_base_ssw</c>
    /// values <c>SSW_DATA</c>/<c>SSW_PROGRAM</c>/<c>SSW_CPU</c>). The die chooses it **per state**, and the
    /// bus's <c>FC0–FC2</c> follow the class — never the other way round: the class is why the pins read
    /// 6, 5, 2, 1 or 7, and it is the word a script's access names (#88, ADR 0015 §1).
    /// </summary>
    internal enum AccessClass
    {
        /// <summary><c>SSW_DATA</c> (`i` field clear): an operand, FC 5 in supervisor mode and FC 1 in user mode.</summary>
        Data,

        /// <summary><c>SSW_PROGRAM</c>: the instruction stream, FC 6 / FC 2 — a fetch or an operand read out of it.</summary>
        Program,

        /// <summary><c>SSW_CPU</c>: CPU space, FC 7 — the interrupt acknowledge's cycle, and nothing else here.</summary>
        CpuSpace,
    }

    /// <summary>
    /// "001 user data, 010 user program, 101 supervisor data, 110 supervisor program, 111 CPU space" (§8.1).
    /// The class's function code (tutorial §8.1): `FC2–FC0`. The supervisor bit is the mode the core is
    /// in at the cycle, so the same class yields 6/5 in supervisor mode and 2/1 in user mode.
    /// </summary>
    int FunctionCode(AccessClass access) => access switch
    {
        AccessClass.CpuSpace => 7,
        AccessClass.Program => Supervisor ? 6 : 2,
        _ => Supervisor ? 5 : 1,
    };

    /// <summary>
    /// "address, FC and R/W driven and valid" (§8.2).
    /// One bus cycle (ADR 0009 §1): the assertion record, the subscription to the answer, the stack
    /// sample, the release. The core advances to the answering instant because the engine sets its
    /// clock there when it resumes it.
    /// <para>
    /// One bus cycle is also <em>one suspended frame</em> (#62): the fault bookkeeping and a fetch's
    /// <c>_au</c> advance live here, so the helpers below are forwarders and the frame a wrapper would
    /// have boxed does not exist. Same records, same instants, same order.
    /// </para>
    /// </summary>
    bool BeginCycle(uint address, int size, bool isWrite, ushort writeData, AccessClass access)
    {
        bool isCpuSpace = access == AccessClass.CpuSpace;
        bool isProgram = access == AccessClass.Program;

        if (!isCpuSpace && size == 1 && (address & 1) != 0)
        {
            _faultAddress = address;
            _faultWrite = isWrite;
            _faultIsFetch = false;
            _addressError = true;
            _busFaulted = true;
            _faultProgram = isProgram;
            SettlePostIncrement(faulted: true);
            return false;
        }

        // BUS CONTROL, the first instant (ADR 0019 §4; #162): the processor has decided on this cycle
        // and has not asserted AS yet — the manual's S0/S1 window, where the arbitration machine may not
        // change state, and where a request that arrives is granted one rising edge late (§5.3,
        // Figure 5-21). The reverse question is #163's wire's: a cycle may not begin while the part has
        // granted the bus away (`!Arbitration.OwnsBus`) — AS stays negated until the acknowledgement is
        // negated, and that wait *is* the acknowledgement's own wire record (`ReturnBusAsync`, which
        // every caller runs first). The two inputs come off the nets here, before the window opens.
        PinsToUnit();
        Arbitration.CycleBegins();

        long asserted = Clock;
        uint busAddress = address & 0x00FFFFFF;

        LatchAob(address);
        _dob = isWrite ? writeData : (ushort)0;

        ushort control = (ushort)(
            (isWrite ? 0x0100 : 0) |
            ((size == 0 ? 0 : 1) << 4) |
            ((busAddress & 1) != 0 ? 1 : 0) |
            (FunctionCode(access) << 12));

        Write(asserted, Wires.Bus, 0xFF00, (ushort)(busAddress >> 16));
        Write(asserted, Wires.Bus, 0xFFFE, (ushort)(busAddress & 0xFFFE));
        Write(asserted, Wires.Bus, 0xFFFF, control);
        Write(asserted, Wires.Bus, 0xFFFF, isWrite ? writeData : (ushort)0);

        Emulator.BusCycles++;

        // S2: AS, the data strobes and R/W are driven — the arbitration machine may change state again
        Arbitration.StrobesAsserted();

        return true;
    }

    /// <summary>
    /// "S7 — strobes negated, cycle over" (§8.2).
    /// The release: the answer is read at the answer wire's own instant, the fault is booked, and the result goes back to the caller.
    /// </summary>
    BusResult EndCycle(uint address, bool isWrite, ushort writeData, AccessClass access)
    {
        bool isProgram = access == AccessClass.Program;
        long answerInstant = Clock;
        ValueLog answers = _answerLog;
        int consumed = answers.IndexAtOrBefore(answerInstant);
        if (consumed >= 0)
        {
            _answerSeq = answers[consumed].Seq;
        }

        ushort answer = answers.ValueAt(answerInstant);
        bool faulted = (answer & 0x0002) != 0;
        bool vector = (answer & 0x0004) != 0;
        ushort data = isWrite ? (ushort)0 : _mdLog.ValueAt(answerInstant);
        _dt = isWrite ? writeData : data;

#if DEBUG
        uint busAddress = address & 0x00FFFFFF;
        Emulator.CycleObserver?.Invoke(isWrite, FunctionCode(access), busAddress, isWrite ? writeData : data);
#endif

        Write(answerInstant, Wires.Bus, 0x8000, 0x8000);

        // S7 → S0: the strobes are negated and the cycle is over. A request this cycle saw is granted
        // **at the end of the cycle that saw it** (§5.2.2), which is the last thing this cycle does —
        // and the grant is an output on a net, so its edge is published as a record here.
        PinsToUnit();
        Arbitration.CycleEnds();
        PublishGrant();

        if (faulted)
        {
            _busFaulted = true;
            _faultAddress = address;
            _faultProgram = isProgram;
        }

        SettlePostIncrement(faulted);
        return new BusResult(data, faulted, vector);
    }

    /// <summary>
    /// "A slave may stretch a cycle by any number of whole clocks: that is how the ST's GLUE and MMU serve slow ROM, and how an absent device becomes a bus error instead of a hang" (§8.2).
    /// One bus access: the cycle asserts, waits for the answer's own instant, and releases. The four
    /// clocks an access costs are the caller's state to spend — a bus cycle spans two microcycles
    /// (<see cref="Microcycle"/>), and this method neither charges nor counts them; the wait is the
    /// machine's, so a slow answer lands in the state that asked for it.
    /// </summary>
    async SimTask<BusResult> Cycle(uint address, int size, bool isWrite, ushort writeData,
                                   AccessClass access = AccessClass.Data)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, size, isWrite, writeData, access))
        {
            await ClocksAsync(4);
            return new BusResult(0, true, false);
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        return EndCycle(address, isWrite, writeData, access);
    }

    // ---- memory helpers: direct leaf awaits (no extra Cycle wrapper frame!) -----------------

    /// <summary>
    /// "read: device drives, latched at end of S6" (§8.2).
    /// One read, and the bus is the part's to own: a grant outstanding returns it first, then the cycle asserts, waits and releases.
    /// </summary>
    async SimTask<ushort> ReadCycleAsync(uint address, int size, int pcAdvance)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, size, false, 0, AccessClass.Data))
        {
            await ClocksAsync(4);
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, false, 0, AccessClass.Data);
        if (!result.Faulted && pcAdvance != 0)
        {
            _au += (uint)pcAdvance;
        }

        return result.Data;
    }

    /// <summary>
    /// "a byte access at $1000 asserts only UDS; at $1001 only LDS; a word asserts both" (§2).
    /// The byte form of the same read: one lane, so the address's low bit decides which half of the data lines the slave drives.
    /// </summary>
    async SimTask<byte> ReadByteCycleAsync(uint address)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 0, false, 0, AccessClass.Data))
        {
            await ClocksAsync(4);
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        return (byte)EndCycle(address, false, 0, AccessClass.Data).Data;
    }

    /// <summary>
    /// "the transfer: data latched (read) or driven (write)" (§8.2).
    /// The write form: the same ownership rule, then the part drives the lanes the size names.
    /// </summary>
    async SimTask WriteCycleAsync(uint address, int size, ushort value)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, size, true, value, AccessClass.Data))
        {
            await ClocksAsync(4);
            return;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        EndCycle(address, true, value, AccessClass.Data);
    }

    /// <summary>
    /// "one word cycle, both lanes" (§2).
    /// A word read as the size-1 case of `ReadCycleAsync`, with no PC advance — a data operand's own access.
    /// </summary>
    SimTask<ushort> ReadWordAsync(uint address) => ReadCycleAsync(address, 1, 0);

    /// <summary>
    /// "one byte, on one lane" (§2).
    /// A byte read, forwarded so a caller names a width and not a cycle.
    /// </summary>
    SimTask<byte> ReadByteAsync(uint address) => ReadByteCycleAsync(address);

    /// <summary>
    /// "two word cycles: $1000 then $1002" (§2).
    /// The page's long is the pair, high word first; a fault on the high half stops the pair exactly where the hardware does.
    /// </summary>
    async SimTask<uint> ReadLongAsync(uint address)
    {
        ushort high = await ReadWordAsync(address);
        if (_busFaulted) return 0;
        ushort low = await ReadWordAsync(address + 2);
        return ((uint)high << 16) | low;
    }

    /// <summary>
    /// "a word asserts both" (§2).
    /// A word write — the size-1 case of `WriteCycleAsync`, and the shape `MOVEM`'s walk spends once per register.
    /// </summary>
    SimTask WriteWordAsync(uint address, ushort value) => WriteCycleAsync(address, 1, value);

    /// <summary>
    /// "which half of the data bus a byte travels on: an even address uses D15–D8, an odd one D7–D0" (§0.5).
    /// A byte write: the lane is the address's low bit, and the control word's own `odd` bit says so.
    /// </summary>
    SimTask WriteByteAsync(uint address, byte value) => WriteCycleAsync(address, 0, value);

    /// <summary>
    /// "a long access is two word cycles, high word first" (§8.3).
    /// The long write is that pair; a fault on the first word stops the second.
    /// </summary>
    async SimTask WriteLongAsync(uint address, uint value)
    {
        await WriteWordAsync(address, (ushort)(value >> 16));
        if (_busFaulted) return;
        await WriteWordAsync(address + 2, (ushort)value);
    }

    // ---- the instruction stream: the prefetch queue of ADR 0009 §4 -------------------------

    /// <summary>
    /// "The CPU fetches instruction words ahead of executing them and holds two in a small queue" (§1.4).
    /// The pipeline's prefetch: the next word, read <em>now</em> — inside an idle clock of the
    /// instruction's own body — instead of when the instruction next consumes a word.
    /// One read at the adder, and the adder moves with it (#195): the queue's slot is then full, so the
    /// instruction's later fetch takes the word without a bus cycle of its own — the count per
    /// instruction is unchanged, the <em>placement</em> is the hardware's, and it is what a MAME-true
    /// exception frame saves (the position the fetch moved to, the adder).
    /// </summary>
    async SimTask PrefetchAsync()
    {
        if (_busFaulted || _ircValid || _queueShort)
        {
            return;
        }

        uint address = _au;
        // `roml1` says `m_pc = m_au`: the die's adder holds the address it is about to read, which is
        // this tree's `_au` since #195 — the copy is the die's statement, not a derivation.
        CopyAuToPc(address);
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return;
        }
        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
        if (result.Faulted)
        {
            _busFaulted = true;
            _faultAddress = address;
            _faultIsFetch = true;
            return;
        }

        _irc = result.Data;
        _ircValid = true;
        _au += 2;                                 // the read moves the adder
    }

    /// <summary>
    /// "001 user data, 010 user program, 101 supervisor data, 110 supervisor program, 111 CPU space" (§8.1).
    /// One read of the instruction stream: program space, so the bus records FC 6 in supervisor mode
    /// and FC 2 in user mode — never the data codes a fetch-on-demand core used for the same cycle.
    /// A fault here is a <em>fetch</em> fault (<see cref="_faultIsFetch"/>), which is what the frame's
    /// status word records.
    /// </summary>
    async SimTask<ushort> ReadProgramAsync(uint address)
    {
        // a read does not move `AT`: the temporary holds the instruction's own address, which the
        // decode declared at the boundary (`AtEqualsConsumed`), and the states that need a position
        // latch it themselves (`AtEqualsAu`) — #87's rule, measured over the corpus
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
        if (result.Faulted)
        {
            _faultIsFetch = true;
            return 0;
        }

        return result.Data;
    }

    /// <summary>
    /// "PC always points at the next word to be fetched, not at the instruction being executed" (§1.4).
    /// The next instruction word: the queue's head, with the word behind it refilled by one read, so an
    /// instruction performs exactly its own word count of fetches (Cwik's rule: one word fetches once
    /// at <c>pc + 4</c>, four words fetch four times).
    /// </summary>
    async SimTask<ushort> FetchAsync()
    {
        if (_busFaulted)
        {
            return 0;
        }

        // the slot behind the head is filled first, so the head hands back a word the queue already
        // held and the refill is this one word's own fetch. The read is inlined — address bookkeeping
        // then the bus leaf — because this is the hottest path in the core and a forwarder is a frame
        // (#62's rule, which #70 re-paid for once: two hops here cost 0.95 ms of the frame)
        if (!_ircValid)
        {
            uint address = _au;                       // the adder holds the access's address (#195)

            // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
            if (!Arbitration.OwnsBus)
            {
                await ReturnBusAsync();
            }

            if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
            {
                await ClocksAsync(4);
                _faultIsFetch = true;
                if (!_frameFetchPcDeclared) FrameSavesOnFetch(_au - 2);
                return 0;
            }
            await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
            BusResult result = EndCycle(address, false, 0, AccessClass.Program);
            if (result.Faulted)
            {
                _faultIsFetch = true;
                if (!_frameFetchPcDeclared) FrameSavesOnFetch(_au - 2);
                return 0;
            }

            _irc = result.Data;
            _ircValid = true;
            _au += 2;                                 // the read moves the adder
        }

        ushort word = _ir;
        _ir = _irc;
        _ircValid = false;
        return word;
    }

    /// <summary>
    /// "the address pushed by an exception is the address of the instruction after the one running" (§1.4).
    /// The three closing steps (Cwik): <c>IRC → IR</c>, one fetch into <c>IRC</c>, <c>IR → IRD</c>. One
    /// read per instruction, so the queue is a word ahead when the next opcode is decoded, and the
    /// address a frame saves has already moved to the word the instruction has not consumed.
    /// <para>
    /// The trailing fetch is this instruction's one read, and a fault that comes before it cancels it —
    /// which is why a faulting instruction's frame saves a counter two bytes lower than a completed
    /// instruction of the same shape. A class-0 instruction (plain <c>MOVE</c> to <c>-(An)</c>) has
    /// already issued it before its write, so its store fault leaves the fetch in the trace.
    /// </para>
    /// </summary>
    async SimTask CloseInstructionAsync()
    {
        if (_queueShort)
        {
            await CloseAfterLongDestinationAsync();
            return;
        }

        // The closing pair, which is no script's: every instruction that falls through ends on it, and
        // NOP's whole listing is it (`scripts/microcode-walk.py --op 4e71`). `b` shifts the queue and
        // gives the frame its counter, `mmrw3` makes the instruction's one read. The absolute-long
        // `MOVE` destination above is the other branch, and its two reads are that class's own.
        //
        //   ours: the own work charged first (`ClocksAsync(_own)`) is not a state — it is #94's clock
        //   table's residue, spent before the read. `b`'s `m_au = m_au + 2` is the read's own advance
        //   (the adder moves here since #195, not in the loop), so it is not spelled again. And the two
        //   queue copies are taken after the read because the read is what fills `_irc`: a script whose
        //   own state *is* the read calls this helper itself (`nnml1`/`morl1`, and the `MOVE` store that
        //   issues it before its write), and then the pair's read is already spent and only the copies
        //   run. And a `MOVE` long destination's own closing read is one of three states — `rmrl3` for a
        //   source that took no bus cycle, `mmrw2`+`mmrw3` for the absolute-long class, `mmiw2` for
        //   `(An)+` — so `rmrl3` is named here as well as in `WriteMoveAsync`, where its `sr_nz_u` runs:
        //   two methods, so the checker's order test leaves it out (its position says nothing).
        //
        //   `rmrl3` is a `MOVE` long destination's own closing read (a source that took no bus cycle)
        //   and `rrgl2` the register destination's — each named in `WriteMoveAsync`/case 0 too, where
        //   its write runs, so the order test leaves both out.
        //
        // b (363) + mmrw3 (34c)  m_aob = m_au; m_ir = m_irc; m_pc = m_au;
        //              m_ird = m_ir; read at m_aob                                                  0+4
        // rmrl3 (258)  m_aob = m_au; m_ird = m_ir; m_pc = m_au; m_au = m_au + 2
        //              alu_and(m_alub, 0xffff); sr_nz_u(); read at m_aob                              4
        // rrgl2 (278)  m_ird = m_ir; m_da[rx] = m_at; alu_and(high16(m_da[ry]), 0xffff); read at m_aob4
        if (!_busFaulted)
        {
            if (!_trailingFetched)
            {
                _trailingFetched = true;
                if (!_ircValid)
                {
                    uint address = _au;
                    CopyAuToPc(address);
                    // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
                    if (!Arbitration.OwnsBus)
                    {
                        await ReturnBusAsync();
                    }

                    if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
                    {
                        await ClocksAsync(4);
                        _faultIsFetch = true;
                    }
                    else
                    {
                        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
                        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
                        if (result.Faulted)
                        {
                            _faultIsFetch = true;
                        }
                        else
                        {
                            _irc = result.Data;
                            _ircValid = true;
                            _au += 2;                 // the read moves the adder
                        }
                    }
                }
            }
        }

        _ird = _ir;
        _ir = _irc;
        _ircValid = false;
    }

    /// <summary>
    /// "an instruction's length is not fixed: one opcode plus 0–2 extension words per operand that needs one" (§4).
    /// The closing steps of a plain <c>MOVE</c> whose destination was an absolute long: that address
    /// took the queue whole, so nothing in <c>IRD</c>/<c>IR</c> belongs to the next opcode and the
    /// shift above would hand the decoder the address's own low word. The reference refills twice
    /// here (<c>Prefetch(); Prefetch();</c> after the store, one of them before it for a source that
    /// took no bus cycle), which is why these two reads are the ones the corpus counts.
    /// </summary>
    async SimTask CloseAfterLongDestinationAsync()
    {
        if (_busFaulted)
        {
            return;
        }

        // the pair's prefetch-first, when the class ran it, has already paid one of the two. What the
        // closing steps read are the stream's own next two words: the class consumed two words with one
        // read (`_queueShort`), so the queue is a word short and the adder names the next opcode — the
        // first of the two closing reads — itself.
        //
        //   ours: the class's second read is `malw3` — the state is `RefillAsync`'s too (a transfer's
        //   first read at its target), so it is named in both places and the order test leaves it out.
        //   The word it reads is the class's low address word or the prefetch-first one `_irc` already
        //   holds, and the second read is the pair's `mmrw3`.
        //
        // malw3 (1e1)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin; m_au = m_au + 2;
        //              read at m_aob                                                                  4
        ushort first = _ircValid ? _irc : await ReadQueueWordAsync(_au);
        _ircValid = false;
        if (_busFaulted)
        {
            return;
        }

        ushort second = await ReadQueueWordAsync(_au);
        if (_busFaulted)
        {
            return;
        }

        _ird = first;
        _ir = second;
    }

    /// <summary>
    /// "read-modify-write (RMW) — an instruction that reads a memory operand, computes, writes it back: two bus cycles at one address" (§0.3).
    /// The instruction's prefetch class (ADR 0009 §4): 0 = the trailing fetch is issued <em>before</em>
    /// the final write, 1 = after it. The corpus pins which is which — a plain <c>MOVE</c> into
    /// <c>-(An)</c> has its trailing fetch before the write, every other instruction after it.
    /// </summary>
    bool PrefetchBeforeWrite => (_opcode >> 12) is 1 or 2 or 3;

    /// <summary>
    /// Whether a <c>MOVE</c>'s <em>source</em> operand cost no bus cycle of its own — a data or address
    /// register direct, or an immediate. The reference calls this class
    /// <c>MOVE_bw_AbsoluteLong_prefetch_first</c> / <c>MOVE_l_AbsoluteLong_prefetch_first</c>: with an
    /// absolute-long destination the bus is free while the store waits, so the CPU prefetches the word
    /// after the address before it writes, where every other source stores first.
    /// </summary>
    bool MoveSourceNeedsNoBusCycle
    {
        get
        {
            int sourceMode = (_opcode >> 3) & 0x7;
            int sourceReg = _opcode & 0x7;
            return sourceMode is 0 or 1 || (sourceMode == 7 && sourceReg == 4);
        }
    }

    /// <summary>
    /// "#imm is a read like any other: it costs a bus cycle, and a long immediate costs two words" (§3).
    /// The instruction's trailing fetch: the one read that keeps the queue a word ahead. It is issued
    /// once per instruction, before the write for class 0 and at the closing steps otherwise; a fault
    /// that comes first cancels it, and the corpus's traces count exactly that difference.
    /// </summary>
    async SimTask TrailingFetchAsync()
    {
        if (_trailingFetched)
        {
            return;
        }

        _trailingFetched = true;

        if (_ircValid)
        {
            return;
        }

        uint address = _au;
        CopyAuToPc(address);                      // m_pc = m_au, the adder's own value (#195)

        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return;
        }
        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
        if (result.Faulted)
        {
            _faultIsFetch = true;
            return;
        }

        _irc = result.Data;
        _ircValid = true;
        _au += 2;                                 // the read moves the adder
    }

    /// <summary>
    /// "branch — a jump: the instruction replaces the PC instead of falling through to the next one" (§0.4).
    /// A jump, a branch, an <c>RTE</c>/<c>RTR</c> or an exception entry does not carry the old words
    /// across the boundary: it refills the queue at its target, two fetches, which is what every
    /// handler entry in the corpus's traces shows (`r fc6 target`, `n 2`, `r fc6 target + 2`). The
    /// closing steps are for an instruction that fell through, so a refilled queue sets
    /// <see cref="_flowTransferred"/> and the loop skips them.
    /// </summary>
    async SimTask RefillAsync(uint target)
    {
        _flowTransferred = true;

        // `b`/`mmrw3` copy the adder into `m_pc` only after the refill's two reads have landed, so a
        // fault inside one saves the counter as it stood — the register's value, not the position.
        // A script whose own state is `m_pc = m_au` (`dbcc3`) has already said where it stood, and its
        // statement wins (RTS/RTR/RTE's odd return address: 3 066 records; DBcc's 632 the other way).
        if (!_frameFetchPcDeclared)
        {
            FrameSavesOnFetch(_at + 2);
        }

        //   ours: the first read is `malw3`'s and the second `b`+`mmrw3`'s — one helper over three
        //   states (#87 measured this shape and refused to split it) — and a script whose own last
        //   state *is* the target's read (`bbci3` for JMP, `jsrd3` for JSR) hands the word it already
        //   has to `RefillFromAsync`, so the same pair is expanded from both ends.
        //
        // malw3 (1e1)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin; m_au = m_au + 2;
        //              read at m_aob                                                                  4
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(target, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return;
        }
        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult r1 = EndCycle(target, false, 0, AccessClass.Program);
        if (r1.Faulted)
        {
            _faultIsFetch = true;
            return;
        }

        _ird = r1.Data;
        uint second = target + 2;
        // `b`'s second `m_pc = m_au` — the refill's two reads each move the die's program counter, so a
        // fault inside the second one saves its own address (the first read's is the declaration above)
        FrameSavesOnFetch(second);
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(second, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return;
        }
        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult r2 = EndCycle(second, false, 0, AccessClass.Program);
        if (r2.Faulted)
        {
            _faultIsFetch = true;
            return;
        }

        _ir = r2.Data;
        _ircValid = false;
        // the boundary convention: the refill's two reads are the target's word and the word behind it,
        // so the adder names the read past them (#195)
        _au = target + 4;
    }

    /// <summary>
    /// "a branch displacement is measured from the END of the branch instruction" (§5.5).
    /// A control transfer's refill with the target's word already in hand: the listing's <c>b</c> and
    /// <c>mmrw3</c> — <c>m_pc = m_au</c>, then the fetch that lands the queue a word ahead — where the
    /// script's own last state was the target's read (<c>bbci3</c> for <c>JMP</c>, <c>jsrd3</c> for
    /// <c>JSR</c>) and that read's result is <paramref name="first"/>.
    /// </summary>
    async SimTask RefillFromAsync(uint target, ushort first)
    {
        _flowTransferred = true;
        _ird = first;

        // `b`'s `m_pc = m_au` is this read's own address — the declaration the listing's state makes
        // before it reads — so a fault inside it saves `target + 2` and not the boundary's word
        FrameSavesOnFetch(target + 2);
        _ir = await ReadProgramAsync(target + 2);
        if (_busFaulted)
        {
            return;
        }

        _ircValid = false;

        // the boundary convention: `_au` is the read past the target's two words — the opcode is at
        // `target` and its trailing word at `target + 2` (#195)
        _au = target + 4;
    }

    /// <summary>
    /// "a long immediate costs two words" (§3).
    /// Two fetches from the queue's head, high word first — what a long extension word costs the stream.
    /// </summary>
    async SimTask<uint> FetchLongAsync()
    {
        uint high = await FetchAsync();
        if (_busFaulted) return 0;
        uint low = await FetchAsync();
        return (high << 16) | low;
    }

    /// <summary>
    /// "a fixed address written in the instruction: (xxx).W 16-bit, (xxx).L 32-bit" (§0.3).
    /// A plain <c>MOVE</c>'s absolute-long destination address, which the corpus places in a class of
    /// its own: the reference's <c>MOVE_bw_AbsoluteLong</c> / <c>MOVE_l_AbsoluteLong</c> state builds
    /// the pair from one read — the pop that takes the high word fetches the low one, and the low one
    /// is read out of the queue rather than popped — so the address costs one read and leaves the
    /// queue a word short (<see cref="_queueShort"/>, which the closing steps pay).
    /// <para>
    /// That single read is the whole of the 49-record residue: on a memory source the fault lands
    /// before the address's low word's refill, so the read is never issued and the frame saves the
    /// word before the address instead of the address's own high word. A source that took no bus
    /// cycle (a register or an immediate) is the other half of the class and is handled at the store.
    /// </para>
    /// </summary>
    async SimTask<uint> FetchMoveAbsoluteLongAsync()
    {
        //   ours: the address's two words for one read. The class's first read is `ralw1`/`rall1` when
        //   the source took no bus cycle and `malw1`/`mall1` when it was a memory operand — whose
        //   `m_pc = m_au` and `alu_and(...)`/`sr_nzvc` are the caller's `BeginFetchState` and the source
        //   block's flags — and the low word is taken out of the queue instead of read, which is
        //   `ralw2`/`rall2`'s `m_au = merge_16_32(...)` without its `read at m_aob`: that read is the
        //   prefetch-first `TrailingFetchAsync` the case runs for this class, and a memory operand's is
        //   the closing steps' first (`malw3`, below).
        //
        // ralw1 (1ea)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob            4
        // rall1 (1ee)  m_aob = m_au; set_16h(m_at, m_dbin); m_au = m_au + 2; read at m_aob            4
        // malw1 (32b)  m_aob = m_au; m_pc = m_au; set_16h(m_at, m_aluo); alu_and(m_dbin, 0xffff)
        //              sr_nzvc(); read at m_aob                                                       4
        // mall1 (30f)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_dbin); set_16h(m_at, m_aluo)
        //              alu_and(m_alub, 0xffff); read at m_aob                                         4
        uint high = await FetchAsync();
        if (_busFaulted) return 0;

        // ralw2 (2bb)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_da[ry])
        //              m_au = merge_16_32(high16(m_at), m_dbin); alu_and(m_da[ry], 0xffff); sr_nzvc()
        //              read at m_aob                                                                  4
        // rall2 (2bf)  m_aob = m_au; m_pc = m_au; set_16l(m_at, m_da[ry])
        //              m_au = merge_16_32(high16(m_at), m_dbin); alu_and(m_da[ry], 0xffff); sr_nzvc()
        //              read at m_aob                                                                  4
        uint low = _ir;
        _queueShort = true;
        return (high << 16) | low;
    }

    /// <summary>
    /// "a PC-relative operand (d16(PC)) is measured from the address of its own extension word" (§1.4).
    /// One read of the instruction stream at the adder, returned rather than queued: a control
    /// transfer's later extension words (<c>jmal2</c>) and the closing steps of an instruction whose
    /// queue holds its own consumed words (the absolute-long pair) use it, so there is nothing to shift.
    /// The read moves the adder by two (#195), and a fault does not — the state's read is what the die's
    /// `m_au = m_au + 2` follows.
    /// </summary>
    async SimTask<ushort> ReadQueueWordAsync(uint address)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
        {
            await ClocksAsync(4);
            _faultIsFetch = true;
            return 0;
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
        if (result.Faulted)
        {
            _faultIsFetch = true;
            return 0;
        }

        _au = address + 2;                         // the read moves the adder
        return result.Data;
    }

    // ---- reset ---------------------------------------------------------------------------

    /// <summary>
    /// "S=1, T=0, I=7 (SR reads back as $2700)" (§11).
    /// The pin's sequence: `SR` becomes $2700, the two longs at 0 and 4 are read into `SSP` and `PC`, and no frame is pushed.
    /// </summary>
    async SimTask ResetSequenceAsync()
    {
        _sr = 0x2700;
        _halted = false;
        _stopped = false;

        _busFaulted = false;
        _exception = null;      // the reset's own `A0S`: no request can survive it
        _ssp = await ReadLongAsync(0x00000000);
        _au = await ReadLongAsync(0x00000004);
        if (_busFaulted)
        {
            _halted = true;
            return;
        }

        // Cwik's prefetch initialisation: the first instruction's opcode and the word behind it, which
        // makes the reset sequence six bus cycles rather than the vector's four (ADR 0009 §5). The two
        // reads leave the adder on the word past them (#195): `IRD` is the opcode at `_au − 4` and `IR`
        // the word behind it at `_au − 2`.
        _ird = await ReadProgramAsync(_au);
        if (!_busFaulted)
        {
            _ir = await ReadProgramAsync(_au + 2);
        }

        if (_busFaulted)
        {
            _halted = true;
            return;
        }

        _au += 4;
        _ircValid = false;
        _busFaulted = false;
    }

    // ---- the chip's coroutine ------------------------------------------------------------

    /// <summary>
    /// "first instruction fetch at PC" (§11).
    /// Starts the chip's loop and returns — `Run` is the frame the machine resumes, and nothing else in the tree starts it.
    /// </summary>
    public void Launch()
    {
        _ = Run();
    }

    // ---- the boundary: the instruction, and the entry it takes ----------------------------
    //
    // The chip's loop is `Run`, and the step it takes at every boundary is these two: the
    // instruction's own entry (`Emulator.ExecutingWord`/`InInstruction`, the instruments' seam)
    // and the dispatch, which is the decode's answer read as a switch (#201).

    /// <summary>
    /// "opcode — the first word of an instruction: which operation, which registers, which size, which operands" (§0.2).
    /// The boundary's one instruction: the emulator's own state is marked, then the word goes to the dispatch.
    /// </summary>
    SimTask ExecuteAsync(ushort op)
    {
        Emulator.ExecutingWord = op;
        Emulator.InInstruction = true;
        return DispatchInstruction(op);
    }

    /// <summary>
    /// "Line A ($Axxx) and line F ($Fxxx) are not illegal instructions: they raise exceptions 10 and 11" (§10).
    /// The decode's entry point as one switch: `Decode.EntryOf` picks the arm, and each arm names its callee and its `Claim` — the golden's handler column.
    /// </summary>
    SimTask DispatchInstruction(ushort op)
    {
        // The boundary's answer is the decode's (#201): `Decode.EntryOf` is the `A0`/`A1` selection,
        // the three word-form tests and the line switch, in the part's order — its own comment says
        // why that order stands. Each arm's `Claim` is the golden's handler column, byte for byte the
        // string the chain wrote when it stood here (`Claim` is `[Conditional("DEBUG")]`, so the
        // Release loop and ADR 0015 §1's surface are both untouched).
        switch (Decode.EntryOf(op))
        {
            // **A word no A1 term claims is not an instruction** (#154). The part raises vector 4 at the
            // decode — `S_ILLEGAL` is a branch to the exception's first state, before any family state,
            // so an encoding whose effective-address class the operation's term list does not carry
            // never reaches a script. This core used to name such a word a family and run it (FINDINGS
            // row 92: `0x8180` `OR.l D0,A0` came back from the ALU script with nothing on the wire).
            // `$A` and `$F` arrive here too: the decode answers `Illegal` for both, so the dispatch's
            // two exception arms of the old switch were words that never reached them.
            case Decode.Entry.Trap:
                Claim("trap:ioc");
                RaiseException((int)Decode.Vector(op));
                return default;      // no family state runs: the boundary takes the request

            // The *word* forms of the two-operand ALU families — with line 0's word immediates and line
            // 5's word quicks, which share their tails — are one script block (M68000.Scripts.cs), and
            // they are dispatched here rather than in the line handlers: a word form's opmode field
            // carries the size bits, so `IsScriptedAluWord` is a test every one of the five line
            // handlers would repeat, and each of them is full of neighbours (DIVU, MULU, CMPM, SBCD)
            // that share an opmode with it.
            case Decode.Entry.AluWord: Claim("alu-word"); return AluWordAsync(op);
            case Decode.Entry.ImmediateWord: Claim("immediate-word"); return ImmediateWordAsync(op);
            case Decode.Entry.QuickWord: Claim("quick-word"); return QuickWordAsync(op);

            // §89's golden reads the path the word actually takes, and it is written here, by the
            // dispatch itself: the entry above, then this line's own claim, then whichever script the
            // handler hands the word to (each `script:` claim below overwrites the line's).
            case Decode.Entry.Line0: Claim("line:0"); return Line0Async(op);
            // MOVE's three lines are three entries because the line is the size, and the byte form is
            // the family's own script (`MoveByteAsync`): `IsScriptedMove` is lines 2 and 3 only, so a
            // chain that tested it for line 1 handed every `MOVE.B` to a handler. The word and long
            // forms are `MoveScriptAsync`, and their `script:move` claim is the golden's column.
            case Decode.Entry.MoveByte: Claim("line:1"); return MoveByteAsync(op, 0);
            case Decode.Entry.MoveLong: Claim("line:2"); Claim("script:move"); return MoveScriptAsync(op, 2);
            case Decode.Entry.MoveWord: Claim("line:3"); Claim("script:move"); return MoveScriptAsync(op, 1);
            case Decode.Entry.Line4: Claim("line:4"); return Line4Async(op);
            case Decode.Entry.Line5: Claim("line:5"); return Line5Async(op);
            case Decode.Entry.Line6: Claim("line:6"); return Line6Async(op);
            // line 7 is MOVEQ whole: the family is its own script (`IsScriptedMoveQuick`)
            case Decode.Entry.MoveQuick: Claim("line:7"); Claim("script:moveq"); return MoveQuickAsync(op);
            case Decode.Entry.Line8: Claim("line:8"); return Line8Async(op);
            case Decode.Entry.Line9: Claim("line:9"); return Line9Async(op);
            case Decode.Entry.LineB: Claim("line:b"); return LineBAsync(op);
            case Decode.Entry.LineC: Claim("line:c"); return LineCAsync(op);
            case Decode.Entry.LineD: Claim("line:d"); return LineDAsync(op);
            // line E is the shifts and nothing else (`IsScriptedShift`)
            case Decode.Entry.Shift: Claim("line:e"); Claim("script:shift"); return LineEAsync(op);

            default: return default;   // the enum has no other member
        }
    }

    /// <summary>
    /// "Trace beats a pending interrupt at the end of an instruction" (§6.2).
    /// The chip's loop: reset, then at every boundary take the pending exception, execute the word and close the instruction; a STOP hands the loop to `WaitForStop`.
    /// </summary>
    async SimTask Run()
    {
        await ResetSequenceAsync();
        if (_halted)
        {
            return;
        }

        while (!_halted)
        {
            if (_stopped)
            {
                await WaitForStop();
                continue;
            }

            // the opcode is in the decode register — the queue fetched it before the instruction
            // started, so decoding costs no bus cycle of its own
            ushort opcode = _ird;
            // the instruction's own address, declared where the die's entry states declare it
            // (`m_at = m_au`): the adder is four bytes past the opcode at the boundary, so `IRD` is the
            // word at `_au − 4`. Every later reading of `AT` in this instruction is this value unless a
            // state latches its own (`AtEqualsAu`) — #87, and the decode no longer steps the adder (#195)
            AtEqualsConsumed();
            _flowTransferred = false;
            _trailingFetched = false;
            _queueShort = false;
            _freePop = false;
            _frameInstructionWordDeclared = false;
#if DEBUG
            // the instruction's own exception answer, cleared at its start and written by its entry:
            // `decode-vectors` (#154) reads it after a step, and the boot's boundary sample below must
            // not be the thing that answers for the instruction it follows
            Emulator.LastFrameVector = 0;
#endif
            _faultProgram = false;
            _frameFetchPcDeclared = false;

            if (_busFaulted)
            {
                await TakeFaultAsync(_faultAddress, _addressError);
                _busFaulted = false;
                continue;
            }

            Emulator.Instructions++;
            _opcode = opcode;

            // the decode's own write: the three encoding fields into the FTU (`A2`/`A3`'s terms over
            // `IRD`), so every script below reads the field instead of re-shifting the opcode
            SetFtu(opcode);
            Emulator.Observer?.Invoke(Clock, opcode, _at);
            await ExecuteAsync(opcode);

            // the boundary's own selection (§7): `A0` replaces `A1` when the script raised an exception,
            // and the entry's first state runs before the instruction's closing steps — the position the
            // scripts' own `EnterExceptionAsync` used to hold. `A1` is the instruction that just ran.
            await TakePendingExceptionAsync();
            Emulator.InInstruction = false;

            // the closing steps: an instruction that fell through fetches its last word here. A
            // faulting instruction keeps its trailing fetch only when the class puts the fetch before
            // the faulting write (a plain MOVE / MOVEM store) — every other fault cancels it, which is
            // why the corpus's traces show a differing fetch count per family
            if (!_flowTransferred)
            {
                await CloseInstructionAsync();
            }

            if (_busFaulted)
            {
                await TakeFaultAsync(_faultAddress, _addressError);
                _busFaulted = false;
                continue;
            }

            // the boundary's own sample of the queue: the adder is the next read, `BoundaryPosition` the
            // position the record's seam reports, so the two name the pipeline's depth for *every*
            // record, not only the faulting ones (#87's derivation reads it)
#if DEBUG
            Emulator.LastFramePcCounter = _au;
            Emulator.LastFrameFetchPointer = BoundaryPosition;
            Emulator.LastFrameIrAddress = _at;
            Emulator.LastFrameTrailing = _trailingFetched;
            Emulator.LastFrameRefetched = StreamMoved;
#endif

            // the prefetch's own address error: the word the queue fetched after the instruction
            // landed on an odd program counter (a branch or a jump to an odd address)
            if (((_au - 4) & 1) != 0)
            {
                _faultIsFetch = true;
                if (!_frameFetchPcDeclared) FrameSavesOnFetch(_au - 4);
                await TakeFaultAsync(_au - 4, true);
                continue;
            }

            // TPEND: the trace bit is read at the boundary, and the trace exception (vector 9) is owed
            // before any interrupt — the manual's order (§7). The entry is the boundary's `A0`: the
            // latch is raised here and the selector takes it at once, as it does for an instruction's
            // own request
            _tpend = T;
            if (_tpend)
            {
                RaiseException((int)Decode.ExceptionVector.Trace, returnPc: _au - 4);
                await TakePendingExceptionAsync();
                continue;
            }

            await CheckInterruptAsync(returnPc: _au - 4);
        }
    }

    /// <summary>
    /// "loads SR, then stops executing until an interrupt above the new mask (or level 7) arrives" (§5.5).
    /// The wait's sample is `INL`'s and its test is the die's, and a level 7 held across the wait is taken once — the edge latch survives it.
    /// </summary>
    async SimTask WaitForStop()
    {
        // A stopped CPU leaves STOP only by *taking* an interrupt — never by any wake. The sample is
        // INL's (`SampleIpl`) and the test the die's (`InterruptTakeable`), so a level already takeable
        // is taken at once: the old four-clock second sample existed only because the window deferred a
        // request it had seen, and the latch leaves that no work (#93). A level 7 held across the wait
        // is taken once — the edge latch survives the level, and only an acknowledge clears it.
        //
        // **The bus controller does not stop with the microcode** (#163): a stopped part still grants
        // and releases the bus — that is the whole of why the disk's burst finishes while the guest is
        // in a STOP loop — so the two grant nets are wake sources here and can never take an interrupt.
        while (true)
        {
            // the stopped part samples the pads as they stand — there is no microcycle to belong to —
            // and the request is taken once the level has held a sampling period: the wait below is
            // that period, and the second sample is the same `INL`, never a window on the wire's log
            SampleIpl(Clock);
            bool takeable = InterruptPending;
            long seq = Engine.Log(Wires.Ipl).Count > 0 ? Engine.Log(Wires.Ipl)[^1].Seq : long.MinValue;
            await WaitFor(
                takeable ? Clock + 4 * Instruments.TicksPerCpuClock : long.MaxValue,
                Wires.Ipl, seq,
                Wires.Br, LastSeq(Wires.Br),
                Wires.Bgack, LastSeq(Wires.Bgack),
                default, 0);

            await ServeBusWhileStoppedAsync();

            _stopped = false;
            if (await CheckInterruptAsync(Clock, returnPc: _au))
            {
                return;
            }

            _stopped = true;
        }
    }

    /// <summary>
    /// "the CPU finishes the current cycle, releases the bus and waits" (§8.4).
    /// The BUS CONTROL unit's own life while the instruction stream is stopped: a request is granted,
    /// the acknowledge takes the grant back, and the part returns to `top`. Nothing of the instruction
    /// stream moves — no register, no interrupt, no counter — so a STOP that walks this path is still
    /// the same STOP (ADR 0019 §1: ownership is the bus's, not the microcode's).
    /// </summary>
    async SimTask ServeBusWhileStoppedAsync()
    {
        if (Arbitration.OwnsBus && !Grant.Br.Level)
        {
            return;          // nobody asks: no clock and no wake, which is the boot's whole life
        }

        ClockArbitration();

        while (!Arbitration.OwnsBus || Grant.Br.Level)
        {
            // **`IPL` is a wake source here too** (#193): a stopped part serving the bus is not
            // deaf to its interrupt pads — the edge latch is the die's, and it is set by the
            // transition, not by the boundary that would have taken it. Without the lane, a HOG
            // master that holds the bus for 512 000 ticks leaves the CPU asleep through 254
            // interrupt records, and the next sample asks the wire's log for an instant the ring
            // has long overwritten (rule 3 of #43, assertion 8). Returning on a pad record lets
            // the outer loop sample `INL` at the instant the pads moved and carry the latch back
            // here — the request waits for the bus, exactly as it does on the die.
            long ipl = LastSeq(Wires.Ipl);
            await WaitFor(
                long.MaxValue,
                Wires.Bgack, LastSeq(Wires.Bgack),
                Wires.Br, LastSeq(Wires.Br),
                Wires.Ipl, ipl,
                default, 0);

            if (Engine.Log(Wires.Ipl).HasRecordAfter(ipl))
            {
                return;
            }

            ClockArbitration();
        }
    }

}
