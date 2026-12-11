# The core's shape: the die's blocks, as partial files

**Accepted** with [ADR 0015](../docs/adr/0015-the-core-is-the-silicon.md) (2026-11-21). #84–#94 fill the
sections marked *to be filled*; this file is the operational view of the ADR — which block lives in which
file, in which order they may call each other, and what each latch is called.

**The grouping is the owner's.** A file is a block of the die, and the die's own bands order the files. The
floorplan's summary is this map's table of contents:

> · top — clocks, bus control, opcode decode
> · middle — the two control stores
> · bottom — the execution unit

plus the pads at the edge, and one file that is not the part at all: the emulator's interface.

Sources, by sheet (`research/68000-silicon/schematics/`):

| sheet | what it is | what it settles here |
|---|---|---|
| `00-floorplan.svg` | where everything is on the die | **the block list and the file split** — every block named below is that sheet's own label |
| `01-datapath.svg` | three sections, two buses, six lanes | `Registers`, `Address`, `Data` |
| `02-control.svg` | opcode → ~200 control lines | `InstructionRegisters`, `Decode`, `Sequencer`, `Exception`, `Bus`, `ControlStores` |
| `03-timing.svg` | clock, microcycle, bus cycle, wait state | `Clock`, `Bus` |
| `04-word-formats.svg` | a 17-bit microword, a 68-bit nanoword | `Sequencer`, `ControlStores` |

The colour rule is the README's: blue address, green data, amber control, violet clocking and exception
entry, grey storage.

## 1. The partial-file map — the floorplan, block by block

Fifteen files — the twelve the bands name plus the chip, the seam and the emulator — and **twelve of them
exist today**: `Pins`, `Clock` (#94), `Bus` (#88), `Registers`, `ControlStores`, `Scripts`, `Decode`,
`Sequencer`, `Exception`, and the three that are not the part (`M68000.cs`, `SingleStep`, `Emulator`). The
three still empty are `Address`, `Data` and `InstructionRegisters`; their blocks live in `M68000.cs` today.
`M68000.Bus.cs`'s members came out of `M68000.cs` in #88 — the two cycle methods, the access class, the
sentence and the answer's sampling — and `M68000.cs` kept the chip's loop and the boundary. One
file exists that this map does not name: `M68000.Arbitration.cs` (#162–#163, the bus arbitration unit,
ADR 0019 — a chip-level block, not the CPU's). `M68000.Instructions.cs`, which #89 was to dissolve and
which still held the line dispatchers when this section was written, is **gone** (#201: the entry and the
dispatch are `M68000.cs`'s over `Decode.EntryOf`, and the line handlers and the address machine are
`Scripts`'). Every row is a block `00-floorplan.svg` names (or two the die draws as one region), and the
file *is* that block.

### The edge — pads and buffers (sheet 00, grey)

| file | die block(s) | what it owns | ticket |
|---|---|---|---|
| `M68000.Pins.cs` | `ADDRESS BUFFERS → A1–A23`, `DATA BUFFER → D0–D15`, `BUF INPUTS` | the nested type `Pins` (one `bool` per §8.1 signal), reached as `cpu.Pads.*`: **the chip's face to the world**, so it reads the bus wire's record group rather than the core's latches — those (`AOB`/`DOB`/`DBIN`) are the layer below and serve it | #85, #88 |
| `M68000.Clock.cs` | `CLOCK GENERATORS`, `DECODE DRIVERS` | the microcycle's names (φ1/φ2; two clocks a microword, four an access) and the phase fan-out — **landed by #94**: `Microcycle.Phase`/`PhaseAt`, read by `Pins.CLK`; it holds no state and no duration (ADR 0015 §5.1) | #90, #94 |

**`E` and the 6800 group are a level and nothing else** (the owner's ruling): no divider, no ten-state
counter, no "TIMER & E" block. The ST does not use them (tutorial §8.1), so `Pins.E`/`VPA`/`VMA` exist
because §8.1's list does, read false, and nothing drives them.

### The bottom band — the execution unit (sheet 01)

| file | die block(s) | what it owns | ticket |
|---|---|---|---|
| `M68000.Registers.cs` | the register file, drawn across `HIGH` / `LOW` / `DATA` | `D0–D7`, `A0–A6`, `USP`, `SSP`, `PC` (`AU`), `AT`, `DT`, `AOB`, `DBIN`, `DOB`, `ALUO`, `ALUB`, `ALUE`, `ISR`, `ALUWidth`, `IRC`/`IR`/`IRD`, `PSW`, `SSW`, `INL`, `TPEND`, `PREN`, `FTU` — **one file, storage only**, one 32-bit field per register with `Set16H`/`Set16L` as the section accessors (ADR 0015 §3) | #86, #87 |
| `M68000.Address.cs` | `ADDRESS HIGH` (high words + `AUH`), `ADDRESS LOW` (low words + `AUL`), the address bus `AB(h)`/`AB(l)`/`AB(d)` and its couplers | the address arithmetic as whole-`uint` statements — **the die's two 16-bit cells and their carry are not modelled** (#208's ruling, ADR 0015 §3) — the constants ROM's arms (0, ±1, ±2, +4, the size arms, the register arm; `+8` is not an arm), the lanes of `AT`/`AOB`, the named transfers (`AuEqualsAt`, `AuPlus(AuConstant)`, `CopyAuToPc`, `LatchAob`) | #87, #91, #208 |
| `M68000.Data.cs` | `DATA` (low words + the ALU), the data bus `DB(h)`/`DB(l)`/`DB(d)` | the ALU's 15 × 5 matrix (row from the `IRD` PLA, column from three nanocode bits, the initiate/finish bit, `INHCC`), `ALUB`, `ALUE`, `DCR`'s one-hot line, `PREN`'s walk, `FTU`'s fields, `DBIN`/`DOB` | #91, #92 |

### The middle band — the two control stores (sheets 02 and 04)

| file | die block(s) | what it owns | ticket |
|---|---|---|---|
| `M68000.ControlStores.cs` | `µROM 544 × 17`, `NROM 336 × 68` (66 driven) | **two classes, elementary methods only, no data**: `MicroStore` — the 17-bit word's fields as operations (`NextByNma`, `NextByA1/A2/A3/A0/A0S`, `LoadIr`, `LoadIrd`, the access class's `i`/`f`/`n`/`t` × mode × type) and the two word formats (`FormatI`, `FormatII`); `NanoStore` — the 68 bits as operations (the transfers and destinations, the `AU` constant select, the mid-state field, the ALU mode, the flag masks — today's `M68000.Micro.cs`) | #90, #91 |
| `M68000.Scripts.cs` | `µROM` — its words, unrolled | one `async` method per microword state, one method per shape, the dispatcher that turns a microcode address into a state (`Decode.IsScripted<Family>` — the scripted terms in `M68000.Decode.cs` — is the ledger), and **the comments**: every microcode line's section prefixed by its ROM address and state with the running clock total (`// 0da morw1   2 clocks`), every group of statements prefixed by the nanoword line it decodes | — |

`MicroStore` and `NanoStore` are the two stores' *vocabularies* — the methods the scripts are written in. The
content of the ROMs is the code itself (ADR 0015 §10): a `ushort[]` of control words, a `switch` over 544 arm
numbers or any data-driven dispatch is the interpreter returning, and #78 refused it.

### The top band — clocks, bus control, opcode decode (sheet 02)

| file | die block(s) | what it owns | ticket |
|---|---|---|---|
| `M68000.InstructionRegisters.cs` | `IRC` / `IR` / `IRD`, with the `load IR` / `load IRD` strobes | the three-deep pipeline: the next word, the word being decoded, the word being executed, and the two strobes that shift it | #87 |
| `M68000.Decode.cs` | `A1 DECODE` (PLA, 149 terms), `A2 / A3 DECODE` (shared AND plane), `ILLEGAL · PRIV`, `IRD REG`, `IRD BUS` (the decode PLA bank) | an entry point per `A1` term, the 20 EA-keyed terms, `IOC`/`PRIV`, the `IRD`-keyed bank (~130 of the ~200 control lines) — **its vector output is named** (`ExceptionVector`/`Vector`, one answer per class, read at all 24 entry sites), **its register file** (`RegisterFile`/`DestinationFile`, read at the eight ALU-destination tails) and **its size** (`OperandSize`) — **and the public face**: `Decode`'s one function per instruction family and the `Family` enum (ADR 0015 §1) | #89 |
| `M68000.Sequencer.cs` | `MICROCODE ADDRESS SELECTOR` (`NMA · A1 · A2 · A3 · A0 · A0S`), `BRANCH PLA` / `BRANCH UNIT` | the address selection among the sources, the four-way branch (`C1`/`C0` replacing bits 7:6), the two word formats, and the charge that lives in a state (ADR 0015 §5). **No address register**: the ROM's words are the code (§10), so a transition names the source it came from and never an address (#90) | #90 |
| `M68000.Exception.cs` | `A0 MUX CONTROL` / `EXCEPTION LOGIC`, `TRAP & ILL. PLA` | the two override addresses (`A0` at a boundary, `A0S` now), the vector selection, `SSW`'s two lives, the two frame orders, `INL`/`TPEND`'s latching, and `Instruments.EntryStep`/`Interrupt` | #93 |
| `M68000.Bus.cs` | `µP CONTROL LOGIC`, `BUS CONTROL` (bus state machine `S0–S7`, `DTACK · BERR · arbitration`), `INT LOGIC`, `FC LOGIC` | the eight states and the wait rule, the strobes and the byte lane, the access class, `DTACK`/`BERR` sampling, `FC0–FC2` from the class, the `IPL` sampling, and `Instruments.BusState` | #88 |

### The chip, the seam, and the emulator's own face

| file | what it owns | ticket |
|---|---|---|
| `M68000.cs` | the chip: the constructor, `Launch`, the drive loop, reset, and the boundary (interrupt sampling, trace, the decode step) | #85 |
| `M68000.SingleStep.cs` | the corpus seam: `Load`/`Capture`/`StepAsync`, `SingleStepState`/`SingleStepResult` | #34, unchanged |
| `M68000.Emulator.cs` | **the emulator interface — not the part**: the nested `Instruments` (the five counters, `TicksPerCpuClock`, `Halted`/`HaltReason`, `Observer`, and the `#if DEBUG` `CycleObserver`/`ClockObserver`/`LastFrame*` columns) and the chip time the simulation advances. ADR 0015 §6's file, and the **only** place a time field may live (§5.1) | #85 |

**Occupied, then empty** — what the map does not keep, and why:

| file | today | end state |
|---|---|---|
| `M68000.Micro.cs` | the elementary operations, `IdleAsync`, the queue helpers, six latches | becomes `NanoStore` in `M68000.ControlStores.cs` (the atoms); its latches go to `Registers`, its charge to a script's local (#91) |
| `M68000.Timing.cs` | the shape table's `_own` charges | **deleted by #90**: its last live rows (the status immediates) are states in their script now, and every other row was already dead behind a script |
| `M68000.Instructions.cs` | — | **dissolved by #89 and #201**: the terms are `Decode`'s, the bodies, the line entries and the address machine are `Scripts`'. `#89` closed with the file whole; `#201` finished it, deleted it, and the four arms whose families were already scripted in another method went with it |
| `M68000.Datapath.cs`, `M68000.Counters.cs` (draft 1) | — | do not exist: the datapath *is* the three sections, and the four things that count are die blocks — `AU` in `Address`, `DCR`/`PREN`/`FTU` in `Data` |

## 2. The dependency direction

**A file may use only files at a *lower* band, never its own band or above, with one ordered chain inside the
top band. No cycles, ever.** The bands and their order are the die's: control flows down from the decode to
the stores to the execution unit; the pads are the edge.

```
4  M68000.cs            the chip: the loop, reset, the boundary
3  SingleStep.cs        the seam (enters at the boundary)
2  the top band         InstructionRegisters -> Decode -> Sequencer -> Exception
                        Bus    the bus state machine: driven by the class, reports DTACK/BERR
                        Clock  nobody calls it: it names the phases and fans them out
1  the middle band      Scripts (the µROM's words) -> ControlStores (MicroStore / NanoStore)
0  the bottom band      Data / Address -> Registers
-  the edge             Pins (the buffers and the pads; nothing below them)
*  M68000.Emulator.cs   nothing in the core calls it: it reads the core, and it owns time
```

Four edges worth stating, because each looks like a cycle and is not:

- **The sequencer never calls a script.** It *computes an address* — from `NMA`, or `A1`/`A2`/`A3`, or the
  overrides `A0`/`A0S` — and the dispatcher in `Scripts` turns that address into a state. That is the
  hardware's shape (`m68000-silicon-implementation.md` §7), and it is why the top band sits *above* the
  stores: an address is a value that travels down, not a call that travels up.
- **The decode produces an address, not a call.** A term's arm names the microcode address it selects
  (`EnterMoveByte` → `0x0d8`); the body it reaches is a script state, reached through the dispatcher.
- **The bus never calls upward.** A cycle starts, waits, is answered, returns; the fault it reports is `SSW`
  and `AOB`, both latches in `Registers`. `BERR`'s rerun and the double fault stay out of scope.
- **`Clock` is a leaf nobody calls**, exactly as `DECODE DRIVERS` fans phases out without knowing what they
  drive; and `M68000.Emulator.cs` is called by nothing in the core — the harness reads it, and it is the one
  file allowed to hold time and report.

## 3. The state table — latch → patent name → section → field → file

The inventory is ADR 0015 §4 (adopt / derive / delete / time / plumbing); this is the same inventory keyed by
**where it lives**. Section numbers are `m68000-silicon-implementation.md`; the name column is
`research/68000-silicon/nomenclature.md` §3's "recommended" one.

| field | name | section | file | note |
|---|---|---|---|---|
| `_d[8]` | `D0–D7` (High + Data halves) | §5.2 | Registers | one 32-bit cell; `Set16H`/`Set16L` are the manual's §1.1 rule |
| `_a[7]` | `A0–A6` (High + Low) | §5.2 | Registers | `A7` is the live `USP`/`SSP`, never an entry |
| `_usp`, `_ssp` | `USP`, `SSP` | §5.2 | Registers | the hidden one is reached by `MOVE USP` and by an exception entry |
| `_au` | `AU`, `AUH`, `AUL` | §5.2, §10.1 | Registers (`AU`) — **one cell**; the halves are ADR 0015 §3's accessor rule, and the two cells are deliberately not modelled (#208) | **the hardware's program counter**; `PC` is a view |
| `_at` | `AT` | §5.2 | Registers (`AT`) / Address (its lane) | the address of the word in `IR`; a jump's target |
| `_dt` | `DT` | §5.2 | Registers | the last accessed address/operand |
| `_aob` | `AOB` | §5.2 | Registers (`AOB`) / Address (its lane) / Pins (`A1–A23`) | the address the adder produced, 32 bits (a fault's frame saves it); the pads carry its low 24 — `Cycle` masks at the pin (#150) |
| `_dbin`, `_dob` | `DBIN`, `DOB` | §5.2 | Registers / Data (their lanes) / Pins (`D0–D15`) | the read's latch, the write's buffer |
| `_aluo`, `_alub`, `_alue` | `ALUO`, `ALUB`, `ALUE` | §5.2, §10.1 | Registers (`ALUO`/`ALUB`/`ALUE`) / Data (the ALU and the shift pair) | 16 bits each; the shift pair is `ALUO`:`ALUE` |
| `_isr` | `ISR` (the ALU's flag latch) | §5.2, §5.3 | Registers / Data (the matrix writes it) | a *stage* of `PSW`'s flags, not `PSW` |
| `_aluWidth` | the nanocode's `i=` field | §9, §10.2 | Registers (`ALUWidth`) / Data (the mode field) | the ALU's width select, held across states |
| `_irc`, `_ir`, `_ird` | `IRC` → `IR` → `IRD` | §5.3 | Registers (the cells) / InstructionRegisters (the pipeline and its strobes) | `IRD` is the word being executed |
| `_sr` | `PSW` (`SR` architecturally) | §5.3 | Registers | the status word |
| `_ssw` | `SSW` | §5.3 | Registers / Exception (its composition) | the bus-status word a fault frames — **not** `PSW` |
| `_inl`, `_tpend` | `INL`, `TPEND` | §5.2, §5.3 | Registers / Exception (their latching) | pending interrupt level; trace pending |
| `_pren` | `PREN` | §5.2, §6.2 | Registers / Data (the walk) | the `MOVEM` mask's position |
| `_ftu` | `FTU` | §5.2 | Registers / Data (the fields) | the instruction field being translated |

**Why a latch can appear in two columns**: the *cell* is the register file's (one 32-bit or 16-bit field), and
the *unit that drives it* is its section's (`Address`, `Data`) or its block's (`Pins`, `Exception`). That is
the die's own split — `AOB` is drawn in the register file, in the address lane *and* at the pads — and it is
why "one file per block" does not mean "one file per latch".

**Derived, and therefore not in that table**: the effective address, `CCR` over `PSW`, `A7` over
`USP`/`SSP`, `DCR`'s one-hot line, the frame's saved counter (whichever latch the script left), and every
`_frame*` memo field (ADR 0015 §4's derive column lists each one's replacement).

**Instruments, and therefore not in that table**: the seven `LastFrame*` columns are `#if DEBUG` readings of
`AU`/`AT`/`IRD`/`SSW`, living in `M68000.Emulator.cs`, and they back no latch of their own. *To be filled by
#86*: the exact write sites, one per column.

**Time, and therefore not in that table either**: a duration is not storage, its name carries its unit
(`…Clocks`, `…Ticks`), and it may live **only in `M68000.Emulator.cs`** (ADR 0015 §5.1). A script's charge is
a local in the script's own frame, so the common case has no field at all; if #90 finds one that must cross a
helper it is a `…Clocks` parameter first and a field in the emulator interface only if threading is worse.
`_eaCharged` is not time: it is a "has happened" bit, and the states' own position replaces it.

**The manual's concepts as display** (ADR 0015 §1.1), all reads, none stored, all on `Instruments`:

| member | values | produced by |
|---|---|---|
| `Instruments.Instruction` | the manual's syntax, e.g. `"MOVE.W D0,(A1)+"`; `"—"` at a boundary | composed **on read** from `IRD` and `Decode` — never per instruction (G8) |
| `Instruments.Family` | a `Family` member, or `null` at a boundary | `Decode`'s answer at the boundary |
| `Instruments.BusState` | `"S0"` … `"S7"` | `Bus` |
| `Instruments.EntryStep` | `"1 vector"` … `"5 load PC"`, empty outside an entry | `Exception` |
| `Instruments.Interrupt` | `"masked"`, `"taken"`, `"edge-triggered"`, `"autovector"`, `"spurious"`, `"none"` | `Bus` and `Exception` at the boundary |

## 4. The seam's vocabulary

| the seam says | the silicon says | why they differ |
|---|---|---|
| `SingleStepState.D[8]`, `A[8]` | `D0–D7`, `A0–A6`, `USP`/`SSP` | the corpus's records are the manual's shape |
| `SingleStepState.Pc` | `AU` at the boundary | the corpus's `pc` is where the next word is fetched (§1.4) |
| `SingleStepState.Sr` | `PSW` | the corpus compares the architectural word |
| `SingleStepState.Prefetch0/1` | `IRD`, `IR` | the corpus hands over the two words the hardware has already fetched |
| `Capture()` | `D`, `A`, `USP`, `SSP`, `SR`, `PC` — no latches | a record has no place for `AU`'s halves |
| `Load`/`StepAsync` | reset is *not* run; the boundary is entered with the pipeline full | one instruction in isolation |

**Who may see what.** `CpuTestsCommand.cs` (state, clocks, the frame columns), `BootCommand.cs` (the
programmer's model, the counters, `Halted`), `tools/cpu-dissection/Program.cs` (by reflection:
`Instructions`, `BusCycles`, `PC`, `SR`, `PeekD`→`D0`, `PeekA`→`A7`, from all four generated variants) and
`gen.py`'s two variants (which link `src/TheST.Machine/Cpu/*.cs` unchanged). A restructure that breaks the
dissection tool has broken the sources of record.

**The freeze test (#85, in progress)** — `tools/validation-harness/SurfaceCommand.cs`, run as
`validation-harness cpu-surface`. ADR 0015 §1 is transcribed into it as the allow-list (the 31 register
views, §8.1's 60 signal levels with no `A0`, `Instruments`' 23 members, the manual's 78 families, the seam's
three verbs), and it checks **both directions**: a member the ADR names and the type lacks is *missing*, a
public member the type declares and the ADR does not name is *extra* — the second is how a surface fails.
It also asserts `Decode`'s functions and `Family`'s members are the same list.

Two modes, because the test must exist before the surface it freezes. The default is the **freeze**: any
divergence exits non-zero, and that is the row `scripts/validate.sh` gets when #85 lands. `--audit` prints
the same report and exits 0, and `scripts/cpu-shape-check.sh` runs the freeze first, falls back to the audit
while its `SURFACE_MODE` constant reads `audit`, and reports the count in its row. Measured on 2026-11-21,
before any conversion: **62 divergences** — 29 register views missing, `PC`/`SR` read-only, `Pins`/
`Instruments`/`Decode`/`SingleStep` absent, and **27 public members the ADR does not name** (`PeekD`,
`PeekA`, `Supervisor`, `InterruptMask`, `Usp`, `Ssp`, the five counters, the nine per-record instruments,
`TicksPerCpuClock`, and the seam's `Load`/`Capture`/`StepAsync`, which belong inside `SingleStep`). The
commit that converts the surface flips `SURFACE_MODE` to `freeze`, so a later rename can never pass as
"mid-conversion".

What it cannot see: that a member is a *view* rather than a copy (the `grep`s of §3's state table), and what
a member computes (the corpus, the boot's probes, `--trace`).

## 5. What the corpus cannot see

| what | why the corpus is blind | the witness |
|---|---|---|
| the public surface's names | it grades registers, status, memory, clocks — never members | #85's freeze test; the boot's probes (a rename breaks them as an exception, not a red record) |
| a pin's level | nothing grades `Pins` | #88's byte-lane test, the boot's screen, and `M1` (the owner's eyes) |
| where a charge is flushed | a record's `length` is a total; the transactions carry the bus accesses only | `--trace N` against a record's `transactions`; `--clocks` grouped by shape. The local counter's **flush point** is exactly this: the corpus sees the total, so the flush is witnessed by the order of the reads, not by a number |
| whether `AU` or `AT` wrote the frame's saved `pc` | the corpus sees the *value*, not the primitive | #87's sub-steps, one field at a time, corpus after each |
| a decode term's inhibit order | no record is illegal-and-executed | #89's 65 536-opcode golden |
| the display strings | nothing grades a string | each producer's ticket asserts one worked case (#88 the byte lane's `S0`…`S7`, #89 a `MOVE.W`'s text, #93 a `TRAP`'s five steps); the boot's `--trace` is the second witness |
| a comment matching its ROM line | no instrument reads a comment | #94's comments pass compares each script's comments against `microcode-walk.py`'s output for its opcode |
| which block drives a latch (`AOB`'s three homes) | the corpus sees values, not the wiring | the block a file belongs to, and #94's comments pass |

*Filled by #86–#94*, one row per divergence found — mechanical (a rename) versus a finding (a
bookkeeping field that turned out to be a latch). The list is closed by #94.

### The divergences the campaign found, mechanical against findings

Every row below is a place where the tree and the die's own reading disagreed, and what kind of
disagreement it turned out to be. The distinction is the point: a **rename** costs a comment, a
**finding** is a rule the corpus cannot grade, and a **defect in the instrument** is neither.

| divergence | kind | where it stands |
|---|---|---|
| `BusStatusWord` set `0x08` for a fetch fault | **a finding**: `SSW_N` is MAME's nested-fault marker, composed on the frame's own writes and never on a fetch's — a by-hand rule where the field's name says something else | FINDINGS 62; `M68000.Exception.cs` names the bit and never composes it |
| the interrupt level was re-read off the wire, with a 16-tick tolerance on a suspected settle time | **a finding**: the part samples `IPL` into `INL` and holds it **four CPU clocks** — that is the input filter, not a tolerance. Five candidate rules were booted; only the held-four one reproduces the parent's `run.digest`/`run.stream` (3 976 interrupts, 280 115 426 bytes) | FINDINGS 95; `SampleIpl`/`_iplStable` |
| the exception entry spends `n 2` between the handler's two fetches; this core issues them back to back | **a finding the corpus cannot see**: both clock columns agree, the trace's tail differs | FINDINGS 91's third item |
| `SR_SR` written as the defined-SR mask (`0xA71F`) instead of `SR_I\|SR_S\|SR_T` (`0xA700`) | **a finding**: `RTR` keeps the old condition codes when the popped word clears them — 1 923 records, `sr` the only differing field | `references/comments-pass.md` §1c; the `RTR` file |
| the short frame's write order — this core PCL, PCH, SR; the oracle PCL, SR, PCH | **a difference by design**, ruled: visible on the `TRAPV` record `trpv3` matched, invisible to the corpus | #138; the fold pair, not a record |
| a handler read through a vector goes to `86f6b54c` where the reference reads `f6b54c` | **a difference by design**: the 24-bit mask is at the pin (`Cycle`), so the counter a jump stores is the whole value | FINDINGS 53; no corpus record grades a bus address |
| `microcode-walk.py` printed the *word* form's listing for every byte-form branch (`bbcw1`/`bbcw3` for `Bcc.b`) | **a defect in the instrument**: the vendored generator's `i` entry passes the instruction's operand list where the mask belongs, so the rel8 branch never fires — and `BSR.b`'s `bsri1`–`bsri3` had never been asked for | `scripts/microcode-walk.py`'s source patches; `references/comments-pass.md` §1c |
| `o#w1` was cited at `00f`, which is `pinl1`'s address, and named no charge | **mechanical**: a comment's address and format, repaired by this ticket (18 findings to 0) | `scripts/comment-states.py --check` |
| the immediate/SR masks of `STOP` and `RTE`/`RTR` (`m_sr = …` in a return's listing) | **mechanical** where the mask is the whole business of the state: a wrong mask passes `--check` (charge and name are what it reads) and only the corpus's `sr` column sees it | `references/comments-pass.md` §1c |

## 6. The bar every landing holds

- `--corpus mame`: **317 500 / 317 500** state **and** exact-clock `317 500` — one oracle, both columns.
- `boot --frames 1400` from the repo root: `run.digest` `c637ed7a…` / `run.stream` `bfff33b1…`, the
  **desktop text first executed at frame 1123**, 40 486.2 pops a frame (re-blessed ten times by the owner —
  `#92`'s `RESET` placements, FINDINGS row 82, `#94`'s bit operations, row 83, its shifts and rotates,
  row 84, its `MOVEM`, row 85, its `LEA`/`PEA`, row 86, `#125`'s drive detection, 2026-11-30, which is
  a *machine* that changed rather than a placement, `#134`'s refresh payload the same day, which is a
  *record* that changed rather than either, `#135`'s sound registers, 2026-12-01, which is the fourth
  shape: a **load** whose answer changed, with every count but one — 466 instructions of 4 152 459 — and one
  divergent instant, SR 2708 → 2704 inside `_check_read_byte`, `#138`'s short-frame order the same day, an
  **ordering** that moved and nothing else, `#130`'s video and controllers, 2026-12-02, a *record* movement
  whose pair never reached these constants (main's fold row was red until #150's landing), and `#150`'s
  24-bit bus address, 2026-12-02, a **record** whose only mover is the boot ROM's five `$FFFF80xx` address
  records, and `#147`'s port block, 2026-12-02, the fifth shape again — a **load's** answer, the pulled-up
  idle `$FF` where Sound's flat `$00` used to tell EmuTOS's `detect_dip_switches` that DIP bit 7 was off:
  8 751 322 → **8 751 319** instructions, desktop 1123, every other count unchanged). The desktop figure is
  the frame the guest **executes**
  the desktop's text, read from the instruction observer — the old `frames_to_desktop` was a once-a-frame
  PC sample and measured the sample grid (#141). The run ends 150 frames after that frame, so two trees of
  one machine run the same number of frames and G8's `frame_n` comparison compares something.
- `scripts/validate.sh` **PASS**; `G8` from 3 interleaved Release pairs against the parent commit, the
  **median** delta `parent + 0.3 ms` and never above 10 ms (8.94 ms at n 751 is the number to return to, not
  to beat).
- `python3 tools/cpu-dissection/gen.py` still generates variants that build.

All four are **one command**: `scripts/cpu-shape-check.sh <parent-commit>`, §7.

## 7. The verdict — one command

Every landing of this campaign is graded with one command and no hand runs:

```sh
scripts/cpu-shape-check.sh <parent-commit>
```

It prints one table and exits 0 only if all four rows hold. The run of 2026-11-21
(`bash scripts/cpu-shape-check.sh 82b5580`, `runs/20261121T153030Z/shape`, 1 m 40 s) reads:

```
| verdict     | measured
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files                       PASS
| folds       | digest f8d39bf1… / stream 9e362791…, desktop 602 (596), 34 122.2 pops        PASS
| G8          | parent 9.27 / 9.05 / 8.70 vs child 9.33 / 9.06 / 8.68 ms at n 751,
|             |   deltas −0.02 / +0.01 / +0.06, median +0.01 ms                              PASS
| interface   | cpu-surface absent (#85, documented skip); gen.py Sync+Folded, build ok      PASS
```

**What each row is.**

1. **corpus mame** — the gate, both columns: `--corpus mame` state 317 500 of 317 500 *and* exact-clock
   317 500. A ticket that cannot hold both does not land.
2. **folds** — a Debug `boot --frames 1400` **from the repo root**: `run.digest` `c637ed7a…` /
   `run.stream` `bfff33b1…` with the frame the guest first **executes** the desktop's text (1123, read from
   the instruction observer) and the pops a frame (40 486.2) quoted; the once-a-frame PC sample
   (`desktop_frames_sampled`: 640 on the parent, 1126 here) is printed beside them and never gated (#141).
   `1400` frames because `#140` made the device probing honest: the desktop arrives after EmuTOS has waited
   out its floppy and ACSI probes, at frame 1123 instead of 602. This campaign is a re-expression, so a moved
   pair is a bug it introduced, not a re-bless to ask for — with one exception, and it is the owner's: a
   placement *found* to differ from the die's is reported with its measured pair and taken only on his
   answer (row 82 and `#92`, rows 83–86).
3. **G8** — two Release builds (the parent's in a `git worktree`) and **three interleaved pairs** of
   `boot --frames 800`, each read from its own `run.state`, compared only at equal `frame_n`, and never
   above 10 ms. A failed Release build fails this row rather than reporting the previous binary's number,
   which is the trap the row exists for.
4. **interface** — `validation-harness cpu-surface` (the freeze test of §4) if it exists, else a documented
   skip until #85 lands; and always `python3 tools/cpu-dissection/gen.py` plus a Release build of the two
   generated variants. The row is not decorative: at the time of writing the dissection bench still linked
   **two of the core's six files** (the split of #78) and its `Folded` variant still replaced a bus block
   the fold of #62 had already landed in the sources of record, so the bench priced another core and did
   not build at all. It links `src/TheST.Machine/Cpu/*.cs` as a glob now, and `Folded` is the sources
   unchanged in its own namespace (A − D is spent; the README says so). A restructure that breaks the tool
   has broken the sources of record — that is the row.

**Why G8's datum is the median, and not every pair.** Three pairs exist so that one noisy pair cannot
decide. Measured on this host on **byte-identical cores** (`src/` identical to the parent): one run's three
deltas were +0.42 / +0.28 / +0.20 ms (run `20261121T152653Z`) — a single-pair rule would have failed a
tree with no change in it at all. A real regression moves all three. So the rule is the median of the
three deltas ≤ `parent + 0.3 ms`, every delta is printed beside it, and a `frame_n` mismatch fails the row
with "not a comparison" rather than a delta.

**CLK is not a row** (retired 2026-11-21, the owner's ruling). MAME is the source of truth for state *and*
clocks, its 127 files carry every instruction form CLK's 124 do plus three (`ILLEGAL_LINEA`, `ILLEGAL_LINEF`,
`STOP`), and a gate at 100 % turns any behavioural change red; CLK's 136 795 red records are the two
corpora's conventions — measured, at their ceiling, and never a work queue. The corpus and the analyses that
read it (`FINDINGS`/`LENGTH`/`PLACEMENT`/`CONFORMANCE`, the ceiling table, `scripts/clk-residue-by-shape.py`)
stay in the tree; what went is the grading row, its per-file baseline and the parent Debug build only it
needed. **What the campaign gives up with it:** vector density — CLK carries 8 065 operands a form against
MAME's 2 500 — so a regression only a rare operand value exposes now shows in the folds or not at all.

**What it is not.** It is not the gate: `scripts/validate.sh` stays the gate, and the corpus stays out of it
(138 MB, ~10 s). This script is the campaign's instrument, run by hand, beside validate.sh's stamps and
never instead of them. Its G8 numbers are comparable only to another run of *this* script at the same
`frame_n` — a `validate.sh` G8 row sits ~0.9 ms above a standalone boot on this host.

**Where it writes.** `runs/<stamp>/shape/` — builds, the corpus with its `--out` table and `--failures`
dump, the fold's `run.state`, six G8 states and their logs, and `gen.log`/`build-dissection.log`. The parent
worktree is removed at the end; every number in the table is a file read in that run.

**Where the bar lives.** The constants at the top of the script (`EXPECT_MAME_*`, `EXPECT_DIGEST`,
`EXPECT_STREAM`, `EXPECT_DESKTOP`, `G8_SLACK`, `G8_BUDGET`) are §6 in code: a re-bless edits them there and
nowhere else.
