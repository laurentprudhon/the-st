# The 68000 core is three nested machines on one bus contract

The CPU's execution maps onto the engine's five verbs without a private calling convention: a bus
cycle is one masked control record, one subscription to the System Control Unit's answer, one data sample that resolves
on the stack and one release record — and its cost is the elapsed machine time, never a returned
number. Inside the core the machine is three nested state machines, each with its own state field, a
completion tag as its only return, and the clock as the only cycle account; bus requests leave the core
at three leaves only. Instruction cost is arithmetic on the M68000 user's manual's own rows
(`4 clocks × bus cycles + internal residue`), and the prefetch, reset and interrupt-sampling points come
from documented sources rather than from reconstruction.

**Status**: accepted (2026-11-07), on the owner's answers during ticket #9's grilling session.
Tickets: #9 (this core), #10 (walking skeleton), #8 (suspension-cost prototype), #11 (determinism).

> ### Correction — 2026-12-28 (book #475, sweep #682): the answering instant is the CPU clock's 4-tick grid
>
> §1's "the System Control Unit chooses the instant from its own slot schedule", its "the \"round up to
> 4 clocks\" rule is the System Control Unit's slot phase" and Consequences' "it chooses `t_answer`
> from its slot schedule" read the flip-flop as snapping the answer to the external slot. Measured
> against the machine (#467), a phase-0 answer is a legal `ICLK8B` edge too: the answering instant is
> one full bus cycle past the assertion on the CPU clock's own 4-tick grid, so an assertion on that
> grid is answered 16 ticks (4 clocks) later whichever slot of the window it stood in, and the CPU's
> own cycle has no slot-lost wait state. See ADR 0011's correction of 2026-12-20 and
> `design/system-control-unit.md` §3 and §5. The decision text below stays as written.
>
> No count moves: the two records and the subscription, the release record, the three nested
> machines, the instruction-cost formula (`4 clocks × bus cycles + internal residue`) and
> `t_answer − t_assert` as the cost are unchanged. A granted master still waits on the grant, and a
> contended slot still costs 250 ns (two clocks).

> ### Correction — 2026-11-11 (ticket #31, owner's ruling)
>
> The virtual chip this file calls *Memory* is the **System Control Unit**, and the DRAM and the TOS
> ROMs are no longer members with pins: they are plain data structures (`Ram`, `Rom`) inside it —
> stores with no timeline, no record, no subscription and no wake. Every statement below about the
> counter, the owner equation, the clients, the beam, the buffer or the leaf stands unchanged; only
> the name and the store boundary moved. Owner's words: *"GSTMCU is too cryptic when you want to
> understand the machine, what about keeping only three letters of the name : SystemControlUnit ?"*
> See [ADR 0014](0014-the-stores-are-data-structures.md) and `design/system-control-unit.md`.

## Context

- The engine is fixed: ADR 0003 (a chip owns its clock), ADR 0004 (a wire is an append-only log; a bus
  is one wire with lane masks), ADR 0005 (the System Control Unit is a chip on the same rules; the bus is the authority
  on cost), ADR 0006 (two queue entries, two read shapes), ADR 0007 (order is `(instant, seq)`),
  ADR 0008 (five verbs, two write shapes, the run-ahead horizon, anchors-not-samples, the digest).
- The owner fixed the core's structure in round 4, and it is the one place this design departs from all
  three vendored cores, which chose a flat dispatch:
  > "the 68000 is **nested state machines** — instruction/interrupt machine, nested instruction-specific
  > machine after fetch, nested addressing-mode machines for operands."
- The bus was the constraint that shaped everything else: the CPU cannot know when the System Control Unit will answer,
  so the vocabulary of `research/core-comparison.md` §5.3 (`bus.read(Access) -> {data, cycles}`) was
  wrong at the root. ADR 0005's own sentence — "a read is `await Read(t_response, dataWire)`" —
  presumed the same knowledge.
- The evidence for the hardware claims is `research/cpu-prefetch-and-interrupt-sampling.md`; the
  structure and its consequences are `design/cpu-core.md`; the code shape is
  `design/cpu-core-sketch.cs` (a sketch — implementation is #10).

## Decision

### 1. A bus cycle is two records and one subscription

1. `Write(t_assert, bus, mask, {AS low, R/W, FC0–2, A1–A23, D lanes if a write})` — one masked record.
2. `await ReadNext(t_assert, Answer)` — the System Control Unit chooses the instant from its own slot schedule, and the
   scheduler sets the CPU's clock to it before resuming.
3. At the answering instant, the data sample and the `BERR`/`VPA` samples **resolve on the stack**
   (the System Control Unit appended them before the answer record at that instant), then the CPU appends its release
   record: `AS` high and `Z` on the data lanes.

**No `Result.cycles`.** The CPU's cost is `t_answer − t_assert`, which is the instant its own clock
lands on. `Access`/`Result` survive only as a CPU-internal description of the bundle and of
`{data, faulted, vectorProvided}` — never as a calling convention (ADR 0005 invariant 1). Wait states
therefore need no mechanism, and the "round up to 4 clocks" rule is the System Control Unit's slot phase: the CPU is
capped at half the bus during display (video takes 100 % of the internal slots), and a bus master can
stretch an answer arbitrarily.

### 2. Three machines, one reused instance each, a tag as the only return

| Level | Holds | Emits a bus cycle |
|---|---|---|
| `InstructionMachine` (one per CPU) | PC, prefetch pointer, SR, fault record | the **fetch** |
| `OpMachine` (instruction-specific, from the opcode table) | opcode, size, operand descriptors | **never** |
| `AddressingMachine` (one reused instance, run once per operand) | mode, register index, step, address | the **operand** |

plus `IACK` in exception entry — the third and last bus-emitting leaf. Each level is a `switch` over its
own state field in a small driving loop; the only `await` is at a bus leaf, so a suspension suspends the
whole chain and resuming unwinds back up on the same instant (an unwind is not a crossing and costs no
queue entry).

**A nested machine returns a completion tag, never a number.** It advances the CPU's single clock itself
on its internal-cycle transitions and returns `Done.Ok`/`Done.Faulted`. A fault is a field the caller
reads, never an exception — no `longjmp`-equivalent exists in the design.

Dispatch at the root is unchanged from the reference cores (one 65536-entry function-pointer table, plus
Hatari's separate no-return table). The nesting costs three calls and three state fields per
instruction; it buys a nameable state, a completion instant and a loggable transition per level.

### 3. Cost is arithmetic on the manual's rows

The M68000UM ninth edition, **Section 8, "16-Bit Instruction Execution Times"**, already reports
`periods (read cycles / write cycles)` — and its totals include instruction fetch, operand reads and
operand writes. *Correction — 2026-11-29: this paragraph said "chapter 7", which the manual scopes to the
8-bit mode (the MC68008); the ST is the 16-bit part, so its tables are 8-1…8-14. The decision below is
unchanged — the rule is the manual's own decomposition in either section — but the exception totals it
quotes move with it: 44/34/50, not 72/62/94 (`design/cpu-core.md` §8 carries the same correction).* So the design's rule *is* the
manual's decomposition: **`clocks = 4 × bus cycles + internal residue`**, with
`residue = periods − 4 × (reads + writes)`.

- Store `(periods, reads, writes)` **verbatim** per row, with the table number as its provenance.
- Compute the residue once at start-up; the core charges `4 × its own bus cycles + residue`.
- One debug assertion holds the two accounts together: if the core's access list and the table's
  read/write counts disagree, one of them is wrong and the assertion names the row.
- Data-dependent cases are **formulas, not rows** (`MULU/MULS` `38+2n`, `DIVU/DIVS` `140…158`,
  shifts/rotates `6+2n`, `MOVEM` per register).
- `InstrCost` and `EntryCost` from `core-comparison.md` §5.3 are **retired**: the first is dissolved by
  the arithmetic, the second by the entry script. **The `MicroOp` script is the only table left**, and it
  carries Level-2 placement with its clocks as steps, so Level 1 sums what Level 2 walks.
- The manual's figures assume no wait states, so they are **Level-1 oracles only**: at Level 2 a cycle's
  time is whatever the answer instant says.

### 4. The prefetch is three registers and one rule

> ### Revision — 2026-11-18 (ticket #37): the prefetch is Level 1, and the build owes it
>
> **Status: accepted (2026-11-18), on the owner's ruling during ticket #37's grilling session.** Owner's
> words: *"question 1 : A, question 2 : ok, question 3 : ok to build in #70"* — form A is §4 in full (the
> three registers, the closing steps, the fetch-per-word count **and** the two-bit class), the frame reads
> the queue with no offset arithmetic, and the build is ticket #70. And the requirement he attached to it:
> *"we need to use transactions from the corpus to be sure to match a real 68000"* — the build is checked
> against each record's own bus trace, not only against its final state.
>
> §4 below decided the queue on 2026-11-07 and the build shipped without it: `M68000` fetches every
> instruction word on demand, one bus cycle at its own counter, and `EnterExceptionAsync` subtracts two
> bytes from that counter (`pc − 4`) to imitate the frame a prefetching core would save. The deferral was
> recorded as a fidelity gap. The corpus has now priced it, re-measured on `a3580fc`:
>
> - **998 921 / 1 000 060 (99.89 %), 119 of 124 files**, whole set 24.7 s.
> - **1 136 of the 1 139 failures are one class** — `MOVE.w` 355, `MOVE.l` 377, `MOVEM.l` 404 — and every
>   one of them differs first in a byte of the group-0 frame at `$7F7`/`$7FF`: the saved program counter
>   and its upper word. The other three are upstream records that contradict themselves (`ASL.b` ×2,
>   `DIVU` ×1); they stay red and are not chased.
> - Two measurements pin the mechanism. A four-word instruction's frame is **two bytes lower** than this
>   core's `pc − 2` — the corpus's counter has run ahead of the instruction it is executing — and a memory
>   shift on an odd operand frames access address `$07840BFB` against this core's `$00000BFB`, because the
>   reference takes its first long extension word out of the queue instead of off the bus
>   (`tests/680x0/FINDINGS.md`, conventions 1 and 3).
> - **The frame rule is verified, not inferred.** Each corpus record carries its reference's own bus trace
>   (`transactions`: kind, cycles, function code, address, size, data — which the harness does not read yet).
>   On **60 of 60** failing records across `MOVE.w`, `MOVE.l` and `MOVEM.l`, the frame's saved program
>   counter is **the trace's last instruction-stream fetch minus two bytes**, i.e. `counter − 4`: the word
>   in `IR`. This core writes `counter − 2`, which is the same number only for a one-word instruction — and
>   that is exactly why the failures are `MOVE.w`, `MOVE.l` and `MOVEM.l` and not the single-word families.
>
> **What Level 1 takes.** All of §4 except the per-opcode micro-op placement: the three registers
> `IRD`/`IR`/`IRC`, the three closing steps, the fetch count equal to the instruction's word count, and the
> two-bit prefetch class honoured at the single trailing-fetch call site. Level 2 keeps only *where inside
> the instruction* that trailing fetch lands (the `PREFETCH` steps of the micro-op script). The class is not
> deferred because it costs no cycle: it is the only Level-1 datum self-modifying code observes.
>
> **One stream counter, and the frame reads the queue.** The core holds one instruction-stream counter, and
> it runs ahead of the instruction being executed; the program counter a group-0/2 frame saves is **the
> address of the word in `IR`**, which is `counter − 4` and is what the trace above measures. The model's
> `pc − 2`/`pc − 4` arithmetic was reconstructing that offset by hand, and the revision removes it: a frame
> saves what the queue holds. A jump, a branch, an `RTE`/`RTR` and an exception entry **refill the queue at
> their target** — two fetches, the trace shows them for every handler entry — instead of carrying the old
> words across a boundary.
>
> **What each dependent artefact inherits:**
>
> | artefact | inherits |
> |---|---|
> | the bus leaf (§1, invariant 3) | a fetch is one read at the stream counter in program space (`FC=2`), never at instruction start; an extension word already **in** the queue costs no bus cycle of its own, because the previous instruction's closing fetch paid for it |
> | the exception frame (§7) | the saved program counter comes out of the queue, not out of an offset expression; a fetch's own fault frames the word before the one that failed. **No offset arithmetic survives in `EnterExceptionAsync`.** |
> | reset (§5) | six bus cycles, not four: two vector reads and Cwik's two prefetch reads, the first of them the CPU's first suspension |
> | the corpus's `length` column | becomes *checkable* — the fetch count is the word count, which is the half of §3's arithmetic the bus owns — and the corpus already carries the oracle for it: each record's `transactions` is a full bus trace with per-cycle costs, which `cpu-tests` does not read today. Gating it is the build's option, not this revision's promise: `length` also needs §3's internal residue |
> | the folds | **move by construction**, and that is the cost of this ticket: a fetch lands at a different instant and at a different address, so `run.stream` and `run.digest` are both new. The pair is the **owner's re-bless**, never a session's: the build goes to a branch and `main` keeps the landed pair until that sentence exists. |
> | the gate | bus cycles per instruction are unchanged — one fetch per consumed word before and after — so the frame time is expected to hold; the risk this change carries is record *placement*, not record count |
>
> **Predicted outcome, so the build can be graded rather than believed:** **1 000 057 / 1 000 060** — the
> 1 136 frame records green, `MOVE.w`, `MOVE.l` and `MOVEM.l` at 8065/8065, the three self-contradicting
> upstream records still red.
>
> **How the build is checked (the owner's requirement).** Each record's `transactions` is the reference's
> own bus trace — `["n", cycles]` for internal work, `["r"|"w", cycles, functionCode, address, size, data]`
> for a cycle — and it is the bar, per record, not the final state: the core's cycle list must carry the same
> addresses, in the same order, with the same function codes (6 = program fetch, 5 = supervisor data). A
> green final state with a different fetch pattern is a model that agrees by luck, and this ticket exists
> because the machine must agree by rule. Cheapest use of it: print our list beside the record's for one
> failing test, fix the choreography, re-run the family.
>
> **Falsifier.** If the queue as specified leaves a first difference in those 1 136 that `IR`'s address and
> the class do not explain — i.e. a test needs a particular prefetch *instant* inside the instruction — then
> §4's class is not a sufficient Level-1 account, and the per-opcode placement is promoted to Level 1 in its
> place. Reopening that way is a revision of this block, not a bug hunt.
>
> ### Outcome of the build — 2026-11-18 (ticket #70)
>
> Built on branch `37-prefetch-queue`. **1 000 008 / 1 000 060** (99.995 %), the sample **2 976 / 2 976**,
> against the prediction above of 1 000 057 — so **49 records** of the 1 136 stayed red, and they are the
> falsifier's own case rather than a bug: `MOVE.w` 23 and `MOVE.l` 26, every one a `MOVE` into an odd
> `(xxx).l` destination, where the reference spends **one fetch fewer** between the destination's two
> address words than this core does. Its EA machine consumes the pair and *then* validates the address, so
> the read the second word owes and the trailing fetch are both cancelled by the fault; this core pays the
> read at the word. `IR`'s address and the class explain 1 087 of the 1 136 — so the class **is** the right
> Level-1 datum, and what §4's Level 2 keeps is not decoration: the read's placement inside the instruction
> is what a faulting record's frame measures. **Confirmed later in the same session, and it is a script,
> not a rule**: the obvious Level-1 rule ("a long destination address defers its last word's refill until
> the address is validated") was built and measured — it fixes 23 records and breaks 278 (**999 753**), and
> `33ea [MOVE.w (d16,A2),(xxx).l]` pays two reads where `33fc [MOVE.w #,(xxx).l]` pays three with the same
> odd destination. So the placed read is per opcode; the instrument that carries the evidence is
> `cpu-tests --reads FILE` (both fetch lists, record by record), and the promotion is a build of its own.
>
> What the build measured about the class, over and above "MOVE vs the rest": the trailing fetch is issued
> **before the write only for a plain `MOVE` whose destination is `-(An)`**, at the closing steps for every
> other instruction, and it is *cancelled* when the faulting address came out of the instruction stream
> (a `(d16,An)`/`(d8,An,Xn)`/absolute destination is validated where it is built, before the fetch). Four
> families of corpus records pin exactly that split.
>
> Also measured: the machine's records are unchanged (300 frames: 1 198 480 group deliveries, 119 848 `DE`,
> 93 750 `HBL`, 299 `VBL`, 4 626 retained) and its bus cycles are +0.2 % over the same 300 frames, while a
> jump, a branch, an `RTE`/`RTR` and an exception entry now pay the two fetches the manual's rows charge for
> them — which is why the boot reaches the desktop at frame 591 instead of 568 and the frame figure moves.
> The fold pair moved by construction and awaits the owner's re-bless; `length` stays reported, never gated.
>
> ### Outcome of the placement build — 2026-11-18 (ticket #74)
>
> The falsifier fired, and this is the promotion it called for: the read's placement inside the instruction
> is now **one Level-1 datum per opcode class**, not a clause on the EA machine. The oracle's own source
> names the class — CLK's `MOVE_bw_AbsoluteLong` and `MOVE_l_AbsoluteLong`, states of their own next to the
> generic `CalcEffectiveAddress(AbsoluteLong)` — and it has two halves:
>
> - **the pair for one read.** A plain `MOVE`'s absolute-long destination consumes the address's two words
>   as *one* pop: the read that fetches the high word brings the low word into the queue, and the low word
>   is taken out of the queue rather than popped. The generic EA machine every other instruction uses spends
>   two reads on the same pair, which is why `CLR.w`/`ADD.w`/`AND.w` into `(xxx).l` were already green.
> - **a prefetch-first class.** With the queue left a word short, the instruction fetches the word after the
>   address *before* its store when its **source cost no bus cycle of its own** — a data register, an
>   address register or an immediate — and stores first otherwise. An odd destination's fault therefore
>   keeps that fetch in the first case and cancels it in the second: `33fc [MOVE.w #,(xxx).l]` pays three
>   reads, `33ea [MOVE.w (d16,A2),(xxx).l]` two, and that single sentence is the whole of §4's residue.
>
> **Measured:** 1 000 008 → **1 000 057 / 1 000 060** (122 of 124 files, sample 2 976 / 2 976, the three
> self-contradicting upstream records still red). `cpu-tests --reads` reports **0** records mismatched on
> `MOVE.w` and `MOVE.l`, and the read lists of the other **16 081** records of those two files did not move
> at all — the difference between a placement and a blanket rule, which is what row 57 of
> `tests/680x0/FINDINGS.md` measured as a failure. The gate passes with **G8 9.75 ms at n 747** (A/B against
> `main`: 9.82/9.55/10.02 versus 9.94/9.91/9.61 — parity, if anything a hair cheaper), the boot still reaches
> the desktop at frame **598** (`_frclock_at_desktop` 591), and the 300-frame records are **unchanged**
> (1 198 480 group deliveries, 119 848 `DE`, 93 750 `HBL`, 299 `VBL`, 4 626 retained).
>
> **The folds moved, and only in bytes, and the owner re-blessed them on 2026-11-18.** `run.digest` keeps
> 8 558 021 words and `run.stream` 8 557 232 — the same counts as `#70`'s pair — while their bytes differ,
> because a bus cycle now lands at a different instant. The new pair, `main`'s since the merge:
> `d02f38b5045cd00e70c2f2f7fd5b5c58f5dc188fce9c53b873b14c7e5c8ccec9` / `5674792b247ea6325ca84a394b0891aec5ef7b54a63e6b89f585515bb5fa928e`
> (`tests/performance/FINDINGS.md` §28).

Documented (Cwik 2005): `IRD` is the decode register, `IR` and `IRC` the two-word queue; **before any
instruction starts, its opcode and the next word are already fetched**; every instruction ends with the
same three steps (`IRC → IR`, fetch a new word `→ IRC`, `IR → IRD`); and an instruction performs exactly
as many fetch cycles as it has words.

- A fetch placed at instruction *start* overcharges every instruction by one bus cycle and is wrong
  even at Level 1.
- Level 1 implements the three registers, the closing steps, the per-word fetch count, and the
  instruction's **prefetch class** (0 = trailing fetch before the write, 1 = after, 2 = two fetches
  after). The class changes no cycle count — only the order a write and a fetch hit their addresses,
  which is the entire mechanism behind self-modifying code.
- Level 2 adds the exact per-opcode micro-op placement (`PREFETCH` steps in the script).
- `IRD` is architectural: it is the value a bus-error frame saves, so it must exist and be logged.

### 5. Reset is a vector-read sequence

Documented (UM §6.3.1): supervisor, trace off, mask 7, vector 0, nothing stacked; the first two words of
the reset vector become the SSP, the last two the PC. Cwik adds the four-step prefetch initialisation.
That is **six bus cycles** (two long reads + two fetches) before the first instruction runs, and the
first of them is the CPU's first suspension. The `RESET` *instruction* is a different thing: 124 clocks
of pin assertion, then continue.

### 6. Interrupts: sampled in the last bus cycle, taken at the boundary

- A request is taken when its level is **strictly greater** than `I2–I0`; level 7 ignores the mask and is
  edge-sensitive on the transition into 7 (UM §6.3.2).
- Pending interrupts are **detected between instruction executions** (UM §6.3.2); the pins are **latched
  during the instruction's last bus cycle** (UM Figure 5-11).
- *Inferred* (WinUAE `ipl_fetch_next`, Moira's deferred pin change): a level asserted **≥ 4 CPU clocks**
  before the end of the instruction is taken at that boundary; a later change is taken after the
  *following* instruction. This is why an interrupt legitimately appears one instruction late.
- The CPU **cannot subscribe to `IPL`** — it has one pending read, spent on the bus answer. So it samples
  with `SampleWithInstant(Ipl, t) -> (level, changedAt)` **on the wire's log**, and takes the interrupt iff
  `Accepts(level) && t − changedAt ≥ 4 CPU clocks`.

### 7. Exception entry is a script with the bus work in it

Four documented steps (UM §6.2.5): copy SR and set `S`, clear `T`; determine the vector (an acknowledge
cycle for interrupts, internal logic otherwise); stack PC and the saved SR on the SSP; PC ← `vector × 4`.
The acknowledgement sits **between the PCL stack write and the rest of the frame** (Figure 5-11:
`PCL → IACK → SR, PCH → vector fetch`), and the mask is raised before it.

Walked as data: `InternalClocks`, `PushWord`, `Acknowledge`, `ReadVector`. `VPA` is the autovector line
(`$18 + level`); a `BERR` during the acknowledge is a **spurious interrupt** (vector 24, short frame), not
a bus error; and **a fault inside a group-0 script is a double fault → HALT** — the hardware's rule, not
a modelling choice.

### 8. What is logged, and what is only observed

Anchors in the internal register log: `SR` on a semantic write (exception entry, `MOVE to SR`,
`ANDI/ORI/EORI to SR`, `RTE`); `PC` at a branch/jump target and at an exception entry; `IRD` at an
instruction boundary; a software write to a register. Everything else is arithmetic on demand.
A full per-instruction trace is an **observer stream in debug builds**, not the log.

A breakpoint is **not a suspension in the model**: the host stops popping the queue at a batch boundary,
so no record and no digest can differ.

## Invariants

1. Only `Read`/`Write` cross the chip boundary, and a bus cycle is never a call: a record, a
   subscription, a stack sample, a release.
2. No machine returns a cycle count; the clock is the only account, and it moves on a transition's
   internal cost or on a bus answer.
3. Bus requests leave the core at three leaves: fetch, operand, IACK.
4. Nothing in the core knows the memory map, the scheduler, or which device is answering.
5. A fault is a record, never an exception; a fault inside a group-0 script is a HALT.
6. `IRD` is architectural state and must be logged at instruction boundaries.
7. Instruction cost is arithmetic on the manual's rows; a table never asserts a cycle count the bus
   did not produce.

## Consequences

- **#10** implements this core shape: three machines, the bus leaf, the reset and prefetch rules, the
  entry script, and the two debug assertions (the manual-row agreement, the nested-entry budget). Its
  measurement of the whole model against the 40 % bill is unaffected by this ADR.
- **#37** retires the deferral §4's build made: the queue lands on a branch, the corpus grades it against
  the prediction in §4's revision block, and the reference pair is re-blessed by the owner before the
  branch merges. Until then `main` keeps the landed pair and the 1 136 frame records stay red.
- **`tests/680x0/FINDINGS.md`** conventions 1 and 3 stop being things the core imitates and become
  consequences of §4: the frame's saved counter is the queue's, and extension words come out of it.
- **#8** measures one thing this ADR created beyond ADR 0008's two: the **per-instruction cost of the
  three nested entries**, against the 1 CPU clock threshold below.
- **#11** inherits no new determinism surface: the log query (`SampleWithInstant`) reads only records
  the log already holds, and the observer stream is host-side and off in release.
- **The System Control Unit (#20)** inherits the answering-instant contract: it chooses `t_answer` from its slot schedule,
  and the CPU's wait state *is* that choice — no separate wait-state mechanism exists anywhere.
- **ADR 0004** gains one sentence on retention: a wire's log must retain back to the earliest instant a
  live reader may still sample, and the watermark is the minimum over subscribers **and live sampling
  windows**.
- **ADR 0005**'s "a read is `await Read(t_response, dataWire)`" is superseded by §1 (dated revision note).
- **`research/core-comparison.md` §5.3** keeps its derivation and loses `Result.cycles`, `InstrCost`
  and `EntryCost` (dated correction block).
- **Vocabulary**: *bus cycle*, *prefetch class*, *internal residue* and *entry script* enter
  `GLOSSARY.md` where they are hardware facts rather than implementation.

## Considered options

- **`bus.read(Access) -> {data, cycles, faulted}`** (the §5.3 proposal). Rejected: a private calling
  convention ADR 0005 forbids, and a second source of truth for time — the number would be computed by
  the System Control Unit anyway, and at Level 2 it *is* the answer instant.
- **`await WriteAndWait` as the whole cycle.** Rejected: it resumes behind the receivers of its own record
  at the same instant, so it cannot express a wait for an *answer* at an instant the other chip chooses.
- **Async methods as the nesting itself** (the call stack is the machine). Rejected: the compiler's state
  machine has no state that can be named, logged or stepped — invisible to the digest and to the UI, and
  not what the owner specified.
- **One machine object per opcode.** Rejected: an allocation per instruction for no gain.
- **A cycle count returned up the chain of machines.** Rejected: a second account of time, contradicting
  §1 one level down.
- **Keeping `InstrCost` as `(instruction, mode, size)` data.** Rejected: the manual's own decomposition
  makes the external part arithmetic, so the table would duplicate what the bus already says and could
  drift from it.
- **Deferring the prefetch class to Level 2.** Rejected: it changes no cycle count, costs a two-bit field,
  and is the only Level-1 behaviour self-modifying code can observe.
- **Subscribing the CPU to `IPL` to learn when the level changed.** Rejected: a chip has exactly one
  pending read, and it is spent on the answer; the log already knows the instant.

## Falsifier

1. **Mechanism.** If an already-satisfied read costs more than ~20 ns in situ (#8), the `async`/`await`
   shape is replaced by hand-written state machines — the nesting is not reopened.
2. **Choice.** If the three nested entries cost more than **1 CPU clock (4 ticks) per instruction** —
   12.5 % of the cheapest instruction — the three machines stay but each level's driving loop collapses
   to a single `switch` call, with no second state field.
3. **Nothing.** The digest stream, the observer hooks and the anchor log are instrumentation; their cost
   reopens nothing.
4. If a cycle's measured duration disagrees with the manual row for the same instruction *with no wait
   states*, the core's access list is wrong (or the transcription is) — the assertion in §3 names which.
5. If an instruction ever completes without issuing a read, the horizon rule (ADR 0008 §3) is broken by
   this design, not by that instruction.