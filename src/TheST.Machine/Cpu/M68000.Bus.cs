// ============================================================================================
// M68000.Bus.cs — µP CONTROL LOGIC / BUS CONTROL / INT LOGIC / FC LOGIC: the bus's own block
// (ADR 0015 §1; `design/cpu-silicon.md` §1's top band; tickets #85, #88).
//
// The die draws the bus as one region at the top right of the control-store area, labelled
// **"8-bit bus state machine"** (`research/m68000-silicon-implementation.md` §6.1), and this file
// is that region: the eight states of tutorial §8.2 and their wait rule, the strobes and the byte
// lane, the access class the microcode declares, `DTACK`/`BERR`'s sampling, and the display of it
// (`Instruments.BusState`). What it does **not** own:
//
//   · the arbitration machine — seven states, seventeen transitions — which stays in
//     `M68000.Arbitration.cs` (`#162`). This file's two cycle methods are its two callers
//     (`CycleBegins`/`StrobesAsserted`, `CycleEnds`/`PublishGrant`), and the S0/S1 hold is *its*
//     rule (ADR 0019 §4): a cycle that has been decided but has not asserted `AS` is a window in
//     which the unit may not change state, and that window is opened before the four records
//     below are written;
//   · the pads themselves — the levels are `M68000.Pins.cs` (#85), which reads the record group
//     this file writes. `Pins.AS`, `Pins.UDS`/`LDS`, `Pins.RW` and `Pins.DTACK`/`BERR` are the
//     same facts seen from the edge;
//   · the charge. A state spends its clocks in the script that owns it (ADR 0015 §5); a bus cycle
//     spans two microcycles and the wait is the machine's, not a number this file holds (§8.2's
//     "every clock `DTACK` is late adds a whole clock" is the *answer instant*, nothing else).
//
// **The eight states are a reading, not a second machine.** The leaf decides a cycle, latches the
// address, writes the four records and declares the strobes *at one instant*, and the answer's own
// record ends it at another; `BusPhase` below reads the state of that span off the wire at the
// machine's clock, the way `Pins` reads the levels at the chip's. So the display can never change
// what the bus does — a number that moves when this file is re-expressed is a step that changed
// the machine.
//
// **The read-modify-write variant, named and not built:** the manual's `AS` is held across the
// pair of handshakes of an RMW (`ADD.W D0,(A1)`, tutorial §8.3), so S7 is not entered between the
// read and the write. This core issues two cycles, each with its own release record, so the
// display reads S7 between them; the pairing is the *script's* (`TAS`, the ALU's memory forms),
// and ADR 0015 §1.1 refuses it a member of its own for the same reason — the manual names an
// access class there, not a state.
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    // ---- the access class: the microcode's statement of one bus cycle --------------------------
    //
    // The µROM's word carries a four-character access label (class × mode × type,
    // `research/m68000-silicon-implementation.md` §8) which "tells the machine whether to start a
    // bus cycle, whether it must finish one before the next microcycle, and which address space to
    // use": the class drives the bus, it never counts a cycle. Here the three facts a script must
    // state are one value — which space, which direction, which size — and `FC0–FC2` derive from
    // it, never the other way round (`FunctionCode` is the one place they are decided).
    //
    // The label's own timing letters (`i` initiate, `f` finish, `t` total, `n` no access) are not
    // a fourth argument: this core's *initiate* is `BeginCycle`, its *finish* is `EndCycle`, and a
    // state that declares no access is `ClocksAsync` — the absence of a call, not a value.

    /// <summary>
    /// The classes of tutorial §8.1's function-code table — MAME's `SSW_DATA`/`SSW_PROGRAM`/`SSW_CPU`
    /// — plus the label's `n`: **the space the cycle is in**, which is why `FC0–FC2` follow.
    /// </summary>
    internal enum AccessClass
    {
        /// <summary>
        /// The instruction stream: `FC` 6 in supervisor mode and 2 in user mode. A fetch and an
        /// operand read taken out of the stream are the same class (§8.1's table has one program
        /// row), and the SSW records it as `SSW_PROGRAM`.
        /// </summary>
        Instruction,

        /// <summary>`SSW_DATA`: an operand, `FC` 5 or 1 — the class of every other cycle here.</summary>
        Data,

        /// <summary>`SSW_CPU`: `FC` 7 — the interrupt acknowledge's cycle, and nothing else here.</summary>
        InterruptAcknowledge,

        /// <summary>
        /// The label's `n`, *no access*: named because the alphabet has it, and unreachable from
        /// `<see cref="BeginCycle"/>`, which a script calls only to start a cycle. A state that
        /// declares no access spends its clocks in `ClocksAsync` and leaves no record.
        /// </summary>
        None,
    }

    /// <summary>
    /// One bus access as the script states it (ADR 0015 §1, #88): **the class, the direction and
    /// the size, in one value** — `AccessClass` × read/write × byte/word. The named members below
    /// are the shapes the scripts use; the constructor is for the helpers whose size or direction
    /// is a parameter.
    /// </summary>
    internal readonly record struct BusAccess(AccessClass Class, bool IsWrite, int Size)
    {
        /// <summary>A word read of the instruction stream — the fetch, and the operand a PC-relative shape takes out of it.</summary>
/// "The CPU fetches instruction words ahead of executing them and holds two in a small queue" (§1.4).
        public static BusAccess Fetch => new(AccessClass.Instruction, IsWrite: false, Size: 1);

        /// <summary>A byte read of data space — MOVEP's, and every byte the scripts read off the bus.</summary>
/// "there is no `A0` — the byte lane comes from the strobes" (§8.1).
        public static BusAccess ReadByte => new(AccessClass.Data, IsWrite: false, Size: 0);

        /// <summary>The interrupt acknowledge: CPU space (`FC` 7), a read, `A1`–`A3` carrying the level.</summary>
/// "one CPU-space cycle, `FC`=111, no data written" (§8.3).
        public static BusAccess Acknowledge => new(AccessClass.InterruptAcknowledge, IsWrite: false, Size: 1);

        /// <summary>A data access whose direction and size the caller holds as parameters (`size` 0 = byte, 1 = word).</summary>
/// "tells the machine whether to start a bus cycle, whether it must finish one before the next microcycle, and which address space to use" (§8).
        public static BusAccess Data(bool isWrite, int size) => new(AccessClass.Data, isWrite, size);

        /// <summary>Word (`1`) or byte (`0`) — the `size` field the request's record carries.</summary>
/// "size: 01 = byte, 11 = word, 10 = long" (§4).
        public bool IsWord => Size != 0;
    }

    /// <summary>
/// "All three function codes are driven, so a slave can tell a program fetch from a data access and a supervisor access from a user one" (§8.1).
    /// The class's function code (tutorial §8.1): `FC2–FC0`. The supervisor bit is the mode the
    /// core is in at the cycle, so the same class yields 6/5 in supervisor mode and 2/1 in user
    /// mode. `None` drives nothing, because it starts no cycle.
    /// </summary>
    int FunctionCode(AccessClass access) => access switch
    {
        AccessClass.InterruptAcknowledge => 7,
        AccessClass.Instruction => Supervisor ? 6 : 2,
        AccessClass.None => 0,
        _ => Supervisor ? 5 : 1,
    };

    // ---- the eight states of §8.2, as the bus's own levels -------------------------------------

    /// <summary>
    /// §8.2's table, the manual's own names: `S0` bus idle · `S1` address, `FC` and `R/W` driven
    /// and valid · `S2` `AS` and the data strobes asserted · `S3`–`S5` the CPU waits here · `S6`
    /// the transfer · `S7` strobes negated, the cycle over.
    /// </summary>
    internal enum BusState
    {
        S0,
        S1,
        S2,
        S3,
        S4,
        S5,
        S6,
        S7,
    }

    /// <summary>
/// "bus idle; address high-impedance; the previous cycle ends" (§8.2).
    /// The state the bus is in at the machine's clock — **composed on read**, from the cycle's own
    /// two instants, and never stored (G8; ADR 0015 §1.1's "read, never stored"). It is the reading
    /// at the last instant the machine ran (<see cref="Engine.MachineTime"/>): an instant is when a
    /// chip acts, so a state between two of them is a state nobody is in.
    /// </summary>
    internal BusState BusPhase => BusPhaseAt(Engine.MachineTime);

    /// <summary>
/// "the CPU waits here; every clock `DTACK` is late adds a whole clock" (§8.2).
    /// The same reading at a chosen tick — the bench's window on §8.2's table, and the only way to
    /// see the whole of it: the machine's instants inside one suspended cycle are few (the CPU is
    /// waiting and the slave is only woken at its own answer), so a row that wants the sequence
    /// walks the ticks rather than the instants.
    /// <para>
    /// The reading, and it is one sentence per line of §8.2's table: the assertion instant is the
    /// clock in which the address, `FC` and `R/W` go on the wires (S1) *and* — its second half —
    /// the strobes come up (S2), because this leaf writes the four records and declares
    /// `StrobesAsserted` at one instant and the display gives that clock the two halves the table
    /// names. S3 and S4 follow, one half a clock each. **S5 is the wait** — the row the table gives
    /// the stretch to: it runs from the third clock to two halves before the answer, which is
    /// exactly "every clock `DTACK` is late adds a whole clock". S6 and S7 are the last clock's two
    /// halves: the transfer, and the release the answer's own record makes. Between cycles the bus
    /// is in S0, which is the only state a reader can see with no cycle in progress.
    /// </para>
    /// <para>
    /// Two states to a clock (tutorial §8.2's figure), so a state is half a CPU clock, and the
    /// cycle's own length is `answer − assertion` — the wait is what the slave decides, never a
    /// constant here.
    /// </para>
    /// </summary>
    internal BusState BusPhaseAt(long tick)
    {
        ValueLog log = Engine.Log(Wires.Bus);
        int at = log.IndexAtOrBefore(tick);
        if (at < 0)
        {
            return BusState.S0;
        }

        // the release is its own record (mask 0x8000) and it is what puts the bus back in S0
        if (log[at].Mask == 0x8000)
        {
            return BusState.S0;
        }

        // the assertion group: the address-high lane is its first record, and its instant is
        // the four records' own (they are written together)
        long asserted = log[at].Instant;

        // the answer may not have been written yet — the slave has not been woken — and then the
        // cycle is inside its wait, which is S5 and nothing else
        long answered = long.MaxValue;
        for (int forward = at; forward < log.Count; forward++)
        {
            if (log[forward].Mask == 0x8000)
            {
                answered = log[forward].Instant;
                break;
            }
        }

        long half = (tick - asserted) / (Instruments.TicksPerCpuClock / 2);
        long halves = answered == long.MaxValue
            ? long.MaxValue
            : (answered - asserted) / (Instruments.TicksPerCpuClock / 2);

        return half switch
        {
            _ when half >= halves => BusState.S0,          // the release is at or before now
            _ when half == halves - 1 => BusState.S7,      // strobes negated, the cycle over
            _ when half == halves - 2 => BusState.S6,      // the transfer
            _ when half == 0 => BusState.S1,               // address, FC and R/W valid
            _ when half == 1 => BusState.S2,               // AS, UDS/LDS and R/W
            _ when half == 2 => BusState.S3,
            _ when half == 3 => BusState.S4,
            _ => BusState.S5,                              // the CPU waits here
        };
    }

    // ---- the cycle -----------------------------------------------------------------------------

    /// <summary>The answer one cycle got: the data read, whether it faulted, and whether a vector came with it.</summary>
    readonly record struct BusResult(ushort Data, bool Faulted, bool VectorProvided);

    /// <summary>
/// "address, `FC` and `R/W` driven and valid" (§8.2).
    /// One bus cycle (ADR 0009 §1): the assertion record, the subscription to the answer, the stack
    /// sample, the release. The core advances to the answering instant because the engine sets its
    /// clock there when it resumes it.
    /// <para>
    /// One bus cycle is also <em>one suspended frame</em> (#62): the fault bookkeeping and a fetch's
    /// <c>_au</c> advance live here, so the helpers below are forwarders and the frame a wrapper would
    /// have boxed does not exist. Same records, same instants, same order.
    /// </para>
    /// </summary>
    bool BeginCycle(uint address, ushort writeData, BusAccess access)
    {
        bool isCpuSpace = access.Class == AccessClass.InterruptAcknowledge;
        bool isProgram = access.Class == AccessClass.Instruction;

        // S1's one fault: a **word** at an odd address is not a cycle, it is an address error — the
        // bus has no `A0`, so a byte's lane is the strobes' and any byte address is legal
        // (tutorial §8.1)
        if (!isCpuSpace && access.IsWord && (address & 1) != 0)
        {
            _faultAddress = address;
            _faultWrite = access.IsWrite;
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

        // S1: the address, the function code and R/W go on the wires, as the four records the
        // machine's other chips decode — `[0xFF00]` the high half, `[0xFFFE]` the even address,
        // `[0xFFFF]` the control word (`RW`=0x0100, `size`=0x10, `odd`=0x01, `FC`=bits 12–14),
        // `[0xFFFF]` the data word
        LatchAob(address);
        _dob = access.IsWrite ? writeData : (ushort)0;

        ushort control = (ushort)(
            (access.IsWrite ? 0x0100 : 0) |
            (access.IsWord ? 0x0010 : 0) |
            ((busAddress & 1) != 0 ? 1 : 0) |
            (FunctionCode(access.Class) << 12));

        Write(asserted, Wires.Bus, 0xFF00, (ushort)(busAddress >> 16));
        Write(asserted, Wires.Bus, 0xFFFE, (ushort)(busAddress & 0xFFFE));
        Write(asserted, Wires.Bus, 0xFFFF, control);
        Write(asserted, Wires.Bus, 0xFFFF, access.IsWrite ? writeData : (ushort)0);

        Emulator.BusCycles++;

        // S2: AS, the data strobes and R/W are driven — the arbitration machine may change state again
        Arbitration.StrobesAsserted();

        return true;
    }

    /// <summary>
/// "the transfer: data latched (read) or driven (write)" (§8.2).
    /// S3–S7 of one cycle (§8.2): the answer — `DTACK`, `BERR` or both — is what the wait ends on,
    /// S6 is its transfer, and S7 negates the strobes with the release record. The wait itself is
    /// spent by the caller's `await`: the machine resumes this chip at the answering instant, so
    /// the stretch is one clock per clock the answer was late and this method never counts it.
    /// </summary>
    BusResult EndCycle(uint address, ushort writeData, BusAccess access)
    {
        bool isProgram = access.Class == AccessClass.Instruction;
        long answerInstant = Clock;
        ValueLog answers = _answerLog;
        int consumed = answers.IndexAtOrBefore(answerInstant);
        if (consumed >= 0)
        {
            _answerSeq = answers[consumed].Seq;
        }

        // S3–S5's sample, one read of the answer's lane: `DTACK` (bit 0) is the wire the wait ended
        // on — the engine resumed this chip on it, so the clocks it was late are already spent, and
        // nothing here counts them; `BERR` (bit 1) is the fault the CPU reports; the vector bit is
        // the acknowledge's own answer
        ushort answer = answers.ValueAt(answerInstant);
        bool faulted = (answer & 0x0002) != 0;
        bool vector = (answer & 0x0004) != 0;

        // S6: the transfer — a read latches the slave's data, a write drove it at S2.
        // The answer's word is the `MD` record immediately before the `Answer` record in sequence,
        // never the value at the answer instant: `MD` is a shared wire, and a phase-0 answer stands
        // at the same instant a video group delivery writes its four words on it (#467). A faulted
        // cycle writes no `MD` record of its own, so it reads nothing.
        ushort data = access.IsWrite || faulted ? (ushort)0 : ReadAnswerWord();
        _dt = access.IsWrite ? writeData : data;

#if DEBUG
        uint busAddress = address & 0x00FFFFFF;
        Emulator.CycleObserver?.Invoke(access.IsWrite, FunctionCode(access.Class), busAddress, access.IsWrite ? writeData : data);
#endif

        // S7 → S0: the strobes are negated and the cycle is over. (A `BERR` with no `DTACK` is the
        // fault path; `HALT`+`BERR`'s rerun mode and the double fault are out of scope — #93 records
        // the gap, and the acknowledge's absence is not a second protocol here.)
        Write(answerInstant, Wires.Bus, 0x8000, 0x8000);

        // A request this cycle saw is granted **at the end of the cycle that saw it** (§5.2.2), which
        // is the last thing this cycle does — and the grant is an output on a net, so its edge is
        // published as a record here.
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
    /// The read word `PerformBusCycle` wrote on `MD` just before the `Answer` record this cycle
    /// ended on — the two writes are consecutive records of one statement pair, so the last `MD`
    /// record below the answer's sequence is this cycle's own. 0 when the ring has dropped it or
    /// the answer never arrived: the old instant read's own answer when there was no record.
    /// </summary>
    ushort ReadAnswerWord()
    {
        if (_answerSeq == long.MinValue)
        {
            return 0;
        }

        int index = _mdLog.IndexBefore(_answerSeq);
        return index < 0 ? (ushort)0 : _mdLog[index].Value;
    }

    /// <summary>
/// "A slave may stretch a cycle by any number of whole clocks" (§8.2).
    /// One bus access: the cycle asserts, waits for the answer's own instant, and releases. The four
    /// clocks an access costs are the caller's state to spend — a bus cycle spans two microcycles
    /// (<see cref="Microcycle"/>), and this method neither charges nor counts them; the wait is the
    /// machine's, so a slow answer lands in the state that asked for it.
    /// </summary>
    async SimTask<BusResult> Cycle(uint address, BusAccess access, ushort writeData = 0)
    {
        // the bus is owned in turns: AS stays negated while a grant is out (ADR 0019 §4)
        if (!Arbitration.OwnsBus)
        {
            await ReturnBusAsync();
        }

        if (!BeginCycle(address, writeData, access))
        {
            await ClocksAsync(4);
            return new BusResult(0, true, false);
        }

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
        return EndCycle(address, writeData, access);
    }
}
