# The silicon reading against the core: what is aligned, what is not

A claim-by-claim comparison of `research/m68000-silicon-implementation.md` §5–§13 with
`src/TheST.Machine/Cpu/`, done 2026-11-27 on the tree after the bottom-up refactor
(`design/cpu-bottom-up.md`, commits `3e30a2d`…`0996b1e`) and re-taken row by row since, each time a
mechanism landed — the summary's note names what moved and which ticket moved it. **Aligned** means the
C# has a named equivalent; **difference** means it does not, and the row says what the code does instead.

Read it the other way round too: an "aligned" row is a claim the code *is* the witness for, and a
"difference" row is a place where a reader of the research file would expect to find something they
will not.

## Summary

| chapter | claims checked | aligned | differences |
|---|---|---|---|
| §5.1 three sections, two buses, six lanes | 4 | 1 | 3 |
| §5.2 the register file (21 × 32, 10 × 16) | 31 | 29 | 2 |
| §5.3 pipeline, PSW-as-several-latches, SSW, INL/TPEND | 6 | 5 | 1 |
| §5.4 the standard cells | 2 | — | n/a (no code implication) |
| §6.1 clocks, microcycle, wait states, E, bus state machine, no incrementer | 7 | 4 | 3 |
| §6.2 the counters are not counters (5 loops) | 5 | 4 | 1 |
| §7 A1/A2/A3, 149 terms, A0/A0S, 10-bit address | 5 | 2 | 3 |
| §8 microcode word: formats, CBC, access label | 5 | 1 | 4 |
| §9 nanocode word, its fields, the IRD PLA bank | 5 | 4 | 1 |
| §10.1 ALU organisation, constants ROM, AU→PC | 5 | 4 | 1 |
| §10.2 the 15 × 5 control matrix | 5 | 1 | 4 |
| §10.3 bit ops via DCR, BCD correction factor | 3 | 2 | 1 |
| §11 conflicts | 8 | n/a | 0 (adjudications, not code) |
| §12 not published | 6 | n/a | 0 (scope notes) |
| §13 three rules for `the-st` | 3 | 3 | 0 |

**The counts are the 2026-11-27 pass's, moved by exactly the rows that landed after it** (re-taken
2026-12-11, #208): three in §5.2 (`DCR`, `FTU`, `PREN` — #87, #92), two in §5.3 (`INL`, `TPEND` — #87),
three in §6.2 (the loops, the walk, the one-hot line), one in §10.1 (the constants ROM — #91, #92) and
one in §10.3 (the bit ops). Nothing else was re-read, and "claims checked" is unchanged.

**What matters most now**, in the order I would take them — the rows that are still differences:

1. **`SSW` is not a latch** (§5.3, §9) — the frame's status word is composed at the entry from two
   flags (`_faultProgram`, `_faultIsFetch`), where the die latches a word that a faulting instruction
   resumes from. This is the one with a corpus consequence: it is the mechanism behind the frame
   classes.
2. **The four-character access label is half named** (§8) — `AccessClass` (Instruction / Data /
   InterruptAcknowledge / None) is #88's class; the label's mode × type half is implicit in the call
   that starts the cycle (`ClocksAsync(n, prefetch:)`, `ReadOperandProgramAsync`, `IdleAsync`).
3. **`AUH`/`AUL` (the adders' registered outputs) do not exist** (§5.2, §10.1) — address arithmetic is
   C# `uint` arithmetic on `_au`; there is no 32-bit adder in two 16-bit halves. The constants ROM's
   arms **are** named (`AuConstant` = −4/−2/−1/+1/+2/+4, `ConstInstructionSize` for the two size arms,
   `AuEqualsDataRegister` for the register arm, #91/#92); `+8` is not one of them. **This row's blocker
   is the owner's ruling** — the study is `docs/handoffs/the-st-208-b2-after-the-two-half-adders.md`.
4. **`Shift()` is closed-form** (§6.2) — the die does one place per microcycle through the pair
   `ALU:ALUE`; `Shift()` computes the result in one expression. No record would move either way.

## §5.1 Three sections, two buses, six lanes

| claim | code | verdict |
|---|---|---|
| the EU is segmented into High / Low / Data sections | `_d[8]`, `_a[7]`, `_usp`, `_ssp`, `_au` are one 32-bit cell each (`M68000.Registers.cs`); there is no section object | **difference** — the split is a comment, not a structure |
| each section carries an address and a data lane | one bus path only: `Cycle(address, …)` at `M68000.cs` | **difference** — no lanes, no couplers |
| the six 16-bit transfers in one cycle | not modelled (one access per cycle) | **difference** — no parallel transfers anywhere |
| register halves are `Set16H`/`Set16L` over one cell | present, and the only legal half-write | **aligned** (ADR 0015 §3's ruling) |

## §5.2 The register file, counted

21 × 32-bit: `D0–D7` ✓, `A0–A6` ✓ (`_a`, with `A7` over `USP`/`SSP`), `USP` ✓, `SSP` ✓, `PC` = `_au` ✓,
`AT` = `_at` ✓, `DT` = `_dt` ✓, `AOB` = `_aob` ✓ — **17 of 21 aligned**, the other four keep the
patent's names the reading gives them.

10 × 16-bit:

| silicon latch | code | verdict |
|---|---|---|
| latched `AUH` output | — | **difference**: no registered adder output |
| latched `AUL` output | — | **difference** (same) |
| latched ALU output | `_aluo` | aligned |
| `ALUB` | `_alub` | aligned |
| `ALUE` | `_alue` | aligned |
| `DCR` (4→16 bit decoder) | `_dcr`, `DcrEquals(bitNumber)` (#92) | aligned |
| `DOB` | `_dob` | aligned |
| `DBIN` | `_dbin` | aligned |
| `FTU` (field translation) | `_ftu`: the encoding's low byte (`SetFtu`), the size/mode/register accessors, the exception vector, the counter's constant (#87) | aligned |
| `PREN` (MOVEM mask walk) | `_pren` with `StepPren`/`StepPrenReversed`, both directions (#92) | aligned |

The two naming schemes (§5.2's table, patent vs Gigasoft) are not both present: the code uses the
patent's names only, as ADR 0015 §8 requires.

## §5.3 Beyond the register file

| claim | code | verdict |
|---|---|---|
| `IRC` → `IR` → `IRD` pipeline | `_irc`, `_ir`, `_ird`, `_ircValid`, `_at` | **aligned** |
| `PSW` is not one register — bits latched in several places | `_sr` is one `ushort` (+ `_isr` as the ALU's flag stage) | **difference** (deliberate: the corpus compares one word) |
| `INL` (3-bit pending interrupt level) | `_inl`, latched at the boundary sample (`#87`) | **aligned** |
| `TPEND` (trace pending) | `_tpend`, set from `T` at the boundary and consumed by vector 9 (#87) | **aligned** |
| `SSW` (the microinstruction's status word, framed) | `_faultProgram` + `_faultIsFetch`, composed by `BusStatusWord()` at the entry | **difference** — see §1 of the summary |

## §5.4 The standard cells

No code implication. The dual-port cell and the latch idiom explain *why* the register file is cheap to
replicate; nothing in C# corresponds to a cell.

## §6.1 Clocks, phases, bus cycle

| claim | code | verdict |
|---|---|---|
| one clock pin, both edges; a bus cycle is four clock periods | `Instruments.TicksPerCpuClock = 4` (one CPU clock = four 32 MHz ticks) | **aligned** |
| a microinstruction is two clocks; a bus access four | `IdleAsync` charges 2; an access's 4 are the memory's answering instant | **aligned** |
| wait states stretch the current microword | none — the answer's instant is fixed by the memory; `Cycle` waits for it | **difference** |
| the E clock's 10-state divider | none, by the owner's ruling (`Pins.E` reads false, undriven) | **difference, by ruling** |
| the bus state machine (S0–S7) | `BusPhase`/`BusPhaseAt` (`M68000.Bus.cs`, #88): the eight states read off the cycle's two instants, S5 the wait; `Instruments.BusState` prints `S0`…`S7` | **aligned in kind** (a reading, not a second machine) |
| no incrementer in the microcode address path | n/a — no address path; scripts are calls | n/a |
| five states of a read-modify-write keeping AS asserted | not modelled (a RMW is two accesses; AS re-asserts) | **difference** |

## §6.2 The counters are mostly not counters

| loop | silicon | code | verdict |
|---|---|---|---|
| MULU/MULS, DIVU/DIVS | `AU` loaded with 15, `auz` tests its six low bits | `FtuConstant(15)` → `AuEqualsFtu()`, the loop tests `BranchCondition.Auz` and steps `AuMinusOne()` (#92, `B1`) | **aligned** |
| `RESET` = 132 clocks | `AU` counts down from −2 by 2, six bits end it | `M68000.Timing.cs` returns 128, plus the pin's 4 | **difference** (the count is a constant, not a loop) |
| MOVEM | `PREN` walks the mask | `_pren` with `StepPren`/`StepPrenReversed`, both directions (#92) | **aligned** |
| bit ops | `DCR` one-hot, `d4` branch variable | `_dcr` + `Decoder4To16`, `BranchCondition.D4` (#92); the byte forms keep the listing's own `1 << (m_dcr & 7)` | **aligned** |
| shifts/rotates | one place per microcycle through `ALU:ALUE` | `Shift()` computes the result in closed form | **difference** |

Only the first of these could change a record if implemented the silicon's way — and it did not (#92, `B1`:
corpus 317 500 on both columns, folds unmoved), because the loop counts were already the microcode's.

## §7 From instruction word to microcode script

| claim | code | verdict |
|---|---|---|
| three PLAs on the instruction register: `A1`, `A2`, `A3` | `Decode.A1` is the entry ("is this yours"); `Decode.A2` answers after an immediate (`(AluLong Operation, ImmediateFeed Feed)`) and `Decode.A3` after an effective address (`EaUse`), both keyed on the instruction register, and the plane's other two outputs are `Decode.Ioc` and `Decode.Priv` — the golden's trap column prints those two rather than re-deriving them. `A3` answers `None` for a family with two addresses: the per-address phase is the script's own state until the IRD bank names it | **aligned**, with the phase caveat |
| 149 `A1` terms, 129 opcode-keyed + 20 EA-keyed | `Decode`'s predicates: 78 families, the EA-keyed part implicit in the scripts' EA machine | **difference** (functional, not tabular) |
| `A0` (exception at a boundary) and `A0S` (reset/bus error/address error) | `NextByA0`/`NextByA1` are the boundary's two sources and the dispatcher reads which (`M68000.Sequencer.cs`); `A0S` has no constructor — its two sites (`ResetSequenceAsync`, `TakeFaultAsync`) differ in their continuation, not in a value | **aligned in kind** (the choice is named; `A0S` is a *when*) |
| a 10-bit address addressing both ROMs | n/a | n/a |
| the physical row order is scrambled | n/a | n/a |

## §8 How the microcode is interpreted

| claim | code | verdict |
|---|---|---|
| 544 × 17 words, two formats | no table: the scripts are the expansion (ADR 0015 §10 refuses the interpreter) | **aligned by construction** |
| Format I: `FC`, `NMA`, `C`/`I`, `TY` | `FormatI(Ty)`: the transition the choosing site constructs (`NextByA1`/`NextByA0`) and the dispatcher reads; `FC` is the access's own `AccessClass`, `NMA` the next statement, `C`/`I` the queue's shifts | **aligned in kind** (the source is a value; the address is the code) |
| Format II: 5-bit `CBC`, `NMBA`, 4-way branch | `FormatII(Nmba, Cbc)` + `Branch(cbc)` → `(C1, C0)`: the die's 21 codes as 19 members over 14 variables, asked by the loops that branch (`MUL`'s row is the four-way one — `Target` — and `cc`'s fourteen conditions are one arm) | **aligned in kind** |
| the four-character access label (class × mode × type) | implicit: `ClocksAsync(n, prefetch:)`, `ReadProgramAsync`, `ReadOperandProgramAsync`, `IdleAsync` | **difference** — no named access class |
| wait states and the access label drive bus timing | see §6.1 | **difference** |

## §9 How the nanocode is interpreted

| claim | code | verdict |
|---|---|---|
| 336 × 68 (66 driven) datapath words | the atoms in `M68000.ControlStores.cs` (NanoStore block) are the 66 bits' vocabulary, one method a field set | **aligned in kind** |
| ~40 fields named: transfers, AU constant select, destinations, mid-state, ALU mode | the transfers and ALU mode are methods; the **AU constant select is `AuConstant` + `AuPlus`** (the eight arms of §10.1 — `_au + 2` no longer names a step, #195 moved the access's own step into `Cycle`); the "mid-state" 4-bit field has no equivalent (its effects are inline: `_sr` writes, `PrefetchAsync`); destinations are the destination tails' own register choice | **difference** |
| ~70 of ~200 control signals come from the ROMs; the rest from PLAs keyed on `IRD` | `Decode` is that layer for *family, size, mode, register*, for **which vector** (`Decode.Vector`, one named class per encoding, read at every exception site), for **which register file** (`RegisterFile` / `DestinationFile`, read at the eight ALU-destination tails, with `AT`, `USP` and a `MOVEM` list named and not yet answered) and for **which size** (`Decode.OperandSize`, where `Make`'s override — `MOVEM`'s bit 6, a shift's memory form — is the operand's and the raw field is the encoding's) | **aligned** |
| the nanocode is not the whole control | the ADR and the code agree (the enumerate-the-three-layers rule) | **aligned** |

## §10.1 The arithmetic

| claim | code | verdict |
|---|---|---|
| two 16-bit adders (AUH, AUL) forming a 32-bit address adder, one 16-bit ALU | one ALU (`_aluo`/`_alub`/`_alue`/`_isr`); addressing is C# `uint` arithmetic | **difference** |
| a constants ROM: 0, ±1, ±2, +4, the instruction size, the register — the eighth arm is the offset register, **`+8` is not an arm** | the arms as atoms: `AuPlus(AuConstant)` = −4/−2/−1/+1/+2/+4, `ConstInstructionSize` (the size arms, with the `A7` byte rule), `AuEqualsDataRegister` (the register arm), `AuEqualsFtu` (the counter's load, a different field) | **aligned in kind** (the ROM is eight named arms, not one table) |
| the AU can write `PC` without a bus | `_au` is written directly everywhere (`_au += 2`, `RefillAsync`) | **aligned** |
| `ALUE` chains to the ALU for shifts | `_alue` exists; `Shift()` uses it as a scratch for the 32-bit pair | **aligned** |
| 32-bit operations are two passes with the carry latch | `AluLongOp` = one 32-bit computation + `SetLongFlags` (measured equivalent, FINDINGS row 79) | **difference** (equivalent by measurement) |

## §10.2 The control matrix

| claim | code | verdict |
|---|---|---|
| 15 rows × 5 columns, a row per instruction shape from a PLA | `AluOwnClocks`/`IsScripted*` in `M68000.Timing.cs` are a *timing* ledger, not a row table; the ALU operation is a `switch` in the script | **difference** |
| the column comes from three nanocode bits (NIF0–NIF2); no column line → no register update | no such select: each script names its operation directly | **difference** |
| column 1's two entries, selected by initiate/finish | the two-pass 32-bit flag update is `SetLongFlags`'s `_u` half | **difference** (mechanism not modelled) |
| `INHCC` suppresses flags (address-register destinations) | "no flag call" in the address branch of `AluIntoRegisterAsync` | **aligned in effect** |
| 13 function sets in the die dump | `Shift`'s `kind` switch and `Alu*` methods cover the same operations | **aligned in effect** |

## §10.3 Bit manipulation and BCD

| claim | code | verdict |
|---|---|---|
| bit ops bypass the ALU: DCR one-hot, extract, recompose | `_dcr` + `Decoder4To16`'s line, the word recomposed with xor, and-mask or or-mask (#92) | **aligned** |
| decimal arithmetic uses the ALU with FTU's `corf` correction factor | `BcdAsync` computes the packed-decimal result directly | **difference** |
| ABCD/SBCD's flag rules are not derivable from the microcode | the code's flags came from the corpus (T1 in `CONFORMANCE.md`), as the reading says they must | **aligned in method** |

## §11–§12 Adjudications and gaps

Nothing to align: §11 resolves what the literature disagrees about (336 not 366; 68 allocated, 66
driven; the patent's microcode is a prototype; ~70 of ~200 signals; the VPA mode observes rather than
dumps), and §12 lists what nobody has published. Two of them bound this comparison: **the IRD PLA
bank's truth tables are not public**, so `Decode`'s families are the manual's list and not a
transcription of a dumped PLA; and **no complete nanocode bit map exists**, so the atoms' field names
come from the patent and Galibert's decoder, not from a bit assignment.

## §13 What this means for `the-st` — all three rules hold

1. **Die for content, patent for names** — the code's names are the patent's (`AOB`, `AT`, `DT`,
   `ALUB`, `ALUE`, `DBIN`, `DOB`, `PSW`, `SSW`…), and ADR 0015 §8 makes that the rule; content came
   from the corpus and the microcode listing, never from a secondary account.
2. **Anything from an emulator is T3** — the code says so where it matters (`FINDINGS.md`,
   `CONFORMANCE.md`, the MAME gate's provenance), and the frame conventions are quoted with their
   corpus.
3. **Do not model the nanocode as the control** — the file map has `Decode` above `Scripts` above
   `ControlStores`, which is that rule as a structure.

## The todo, in one place

| # | difference | where | what it would buy | blocker |
|---|---|---|---|---|
| 1 | `SSW` is composed, not latched | `M68000.cs` `BusStatusWord()`, `_faultProgram`/`_faultIsFetch` | one fact instead of two flags; the frame classes' mechanism in one place | none — but it must not move a record, so the corpus decides |
| 2 | `DCR` (bit-number decoder) absent | `BitOperationAsync` | the one-hot line the die has, and the `d4` branch variable with it | **closed by #92**: `_dcr` + `DcrEquals`, and `BranchCondition`'s `d4` arm |
| 3 | `PREN` (MOVEM mask walk) absent | the MOVEM loops in `M68000.Scripts.cs` | the walk as a latch (and the "read one word ahead" rule reads better) | **closed by #92**: `_pren`, `LoadPren`, `StepPren`/`StepPrenReversed`, `PrenEmpty` — the walk is the latch, both directions |
| 4 | `FTU` absent | `size`/`mode`/`reg` locals; the MUL/DIV trip count | the field-translation unit as a place, which is what makes "the AU is the counter" expressible | **closed by #87** (`C2`): `_ftu`, `SetFtu`, `FtuSize`/`FtuMode`/`FtuRegister`, and the decode's one shift |
| 5 | `AU` is not the loop counter; the constants ROM absent | `MultiplyAsync`, `Divide*Async`, `_au + 2` everywhere | the reading's central claim (§6.2) in the code | **closed by #92 and #195**: `AuEqualsFtu`/`AuMinusOne`/`BranchCondition.Auz` are the loop, `_au` is the access's own address |
| 6 | `AUH`/`AUL` absent | `_au` — 6 atoms, 13 direct writes | the shape claim and **nothing a witness can see**: 0 half-reads and 0 half-writes in the code (19 statements write `_au`; 736 of its 1 558 references are microcode-listing comments); ADR 0015 §3 already rules one field per register with `AU` named among them | **the owner's ruling**, study taken (`docs/handoffs/the-st-208-b2-after-the-two-half-adders.md`) — (a) two cells behind the atoms, witness `--clocks`/`--reads` `cmp`-identical per record; (b) recorded as accepted, as row 10 is |
| 7 | bus state machine and wait states absent | `Cycle` | `S0`…`S7` and DTACK stretching; `Instruments.BusState` beyond `S0`/`S2` | **closed by #88**: `BusPhase` reads the eight states, the stretch is `S5` |
| 8 | no access class (i/f/n/t × mode × type) | script calls | the microcode's own vocabulary for "this state starts an access and of which kind" | **half-closed by #88**: `AccessClass` (Instruction/Data/InterruptAcknowledge/None) is the class; the label's mode × type half is not named |
| 9 | `INL`, `TPEND` absent | `CheckInterruptAsync`, `_sr`'s T bit | the pending level and trace as latches | **closed by #87** (`C1`): `_inl` latched at the boundary sample, `_tpend` set from `T` and consumed by vector 9 |
| 10 | `PSW` is one word | `_sr` | the die's several latches | deliberately not modelled (the corpus compares one word) |
| 11 | section/lane structure absent | `Registers`/`Cycle` | the six-transfer cycle the die can do | out of scope for a functional core |
| 12 | `Shift()` is closed-form | `M68000.Scripts.cs` | one place per microcycle, as the ALU:ALUE pair does | none, and no record would move |
