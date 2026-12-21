# The internal clock: how many clocks, and where they sit

An instruction costs its bus cycles (4 clocks each) **plus** the clocks it spends off the bus. A core that
models only bus cycles is right about every register and every byte and wrong about *when* the next cycle
starts — the one thing emulated software can observe. This file is the how-to for charging that residue
faithfully: the numbers, the four places they are charged, and the two corpora that decide where.

## 1. The count: `length − 4 × bus`

Both corpora state the total in `length` (CPU clocks) and the cycle list in `transactions`, and
`length = 4 × (r/w transactions) + Σ n/t` holds on every record — so the residue is the reference's own
account, not a reconstruction. Over the whole CLK corpus:

- **a function of the instruction's shape** (family, size, operand EA modes) for ~three quarters of the plain
  records — ~85 % if the key is the whole opcode word;
- **a counter, not a table**, for the rest; every counter is a value the core holds when it executes: shifts
  `base + 2 × count` (`base` 2 for `.b`/`.w`, 4 for `.l`; count = `Dn & 63` for the register form, the
  immediate 0→8 for the other), `MULU` 34–64 / `MULS` 36–64 (34 + 2 per magnitude bit is the right shape; the
  reference's loop runs one iteration more for a quarter of the values), `DIVU` 76–130 / `DIVS` 122–150 with
  short exits 6 / 12, `CHK` 6, `Scc Dn` 2, `Bcc` 4 not taken / 2 taken, `DBcc` 4 / 2;
- **~20 % of the corpus is not an instruction's cost at all**: a faulting record's `length` carries the
  exception entry (frame + vector + the handler's first fetches). Split those off before tabulating anything
  — a supervisor read (`fc 5`) below `$40` is the detector — and include `t` transactions in the sum (`TAS`
  has no `n`).

## 2. The placement: skeletons, not totals

Reducing a record to a **skeleton** — the cycle list with each idle run in its place, addresses dropped
(`r n2 r r w`) — turns "where does the delay go" into a string comparison per (mnemonic, operand-mode
tuple). Key on the corpus's own operand text (`(d16, A2)`, `(d8, A3, Xn)`, `-(A\d)`, `Q`, `#`): a hand-rolled
opcode decoder disagrees with the corpus silently, and two of them were wrong in different ways (a shift's
bit 5 selects the count form; a bit-op's bits 7-6 are the operation, not the size).

Compare CLK against MAME's microcoded corpus (`SingleStepTests/m68000`, `v1/*.json.bin` decoded with its own
`decode.py`): **375 of 423 shared shapes are identical on both the total and the skeleton**. The
disagreements are the variable-time families and they disagree in the *count*, never in the shape — so the
placement is settled by two independent models, and **the count follows MAME**, which is the owner's standing
ruling for clocks *and* for state. Where a family is set to MAME's number, quote CLK's beside it: `MUL`/`MULS`
run higher by an EA-dependent amount (identical only for `#imm` and `(d16,An)`), `DIV`/`DIVS` by 2–8 on the long
path with the same 6-clock overflow exit, and `MOVEM` differs in count *and* shape. `TAS` and `TRAPV` are
outside any 100 % claim — MAME's README disowns its TAS RMW timing and its TRAPV tests.

The MAME corpus's conventions differ, and each one costs an hour if assumed: `pc` is `m_au`, the **next
prefetch address** (the opcode is at `pc − 4`); `ram` is 16-bit pieces; a byte sits in the **high** lane;
`re`/`we` are the aborted address-error cycles (AS not asserted) and mean the record faulted; `t` is the TAS
cycle; each transaction carries UDS/LDS as well as the data.

## 3. The four charge points

| where | clocks | the evidence (both corpora) |
|---|---|---|
| **the effective address**, once per instruction, before the access it serves | 2 for `-(An)`, 2 for `(d8,An,Xn)` / `(d8,PC,Xn)` | `CLR.w -(A0)`: `n2 r r w`; `CLR.w (d16,A0)`: `r r r w`, no run |
| **the family's own work**, before the closing fetch | §1's counters and constants | `ASL.b Q,D0`: `r n16`; `CHK`: `r n6`; `DIVU`: `r n82 r` |
| **a control transfer**, before its refill fetches | `Bcc` 4 / 2, `DBcc` 4 / 2, `JMP`/`JSR` 2 (indexed 6, 2 of it the EA's), `BSR` 2 | not taken: `n4 r`; taken: `n2 r r`; `JMP (d16,A0)`: `n2 r r` |
| **an exception entry** | 4 before the frame's writes, 2 between the handler's two fetches | every entry: `n4` … frame … `n2` … |

Two facts a manual reader gets wrong, both in both corpora's traces:

- **a not-taken branch's clocks come first** (`n4 r`), before the fetch — the opposite of the "internal work
  trails" intuition that holds for `CHK`, the shifts and a divide;
- **an EA's 2 clocks are charged once per instruction, not once per operand**: `ADDX -(An),-(An)` and
  `MOVE.w <ea>,-(An)` show a single `n2` for two predecrements, and a per-operand charge double-counts
  exactly those.

## 4. The mechanism
- **No table at all (since `#90`).** `M68000.Timing.cs` is deleted. A microword state charges its own 2
  clocks, so a script keeps `int clocks` in its own frame, adds 2 at each marked µROM line boundary, and
  flushes `await ClocksAsync(clocks); clocks = 0;` at the *beginning* of the next bus access and once at
  the end (ADR 0015 §5). There is no `_own`, no `_eaCharged` and **nothing to reset** at `Run` /
  `SingleStep.Load` / `SingleStep.StepAsync` — a new reset line in a script is the sign the mechanism was
  not used.
- **The census that says whether a row is still live is a `--clocks` diff, not a grep.** `grep _own`
  counts a field's *readers*; it cannot tell you that a charge written `ClocksAsync(_own)` in an otherwise
  ported script is still the table's number. Force `InstructionOwnClocks` to return 0, run the corpus with
  `--clocks` on both trees, diff `our_internal` record by record: the moved records are the live rows and
  their files name the families (on `f6fdef2`: 11 270 of 317 500, six files, two rows).
- **A charge moved from the closing helper into the script keeps its instant** by taking the closing read
  into its wait — `ClocksAsync(n, prefetch: true)` at the end of the handler instead of `_own` spent by
  `CloseInstructionAsync`. Both folds stayed byte-identical when the status immediates moved (`#90`).
- **The address machinery's one idle per instruction is now the position of its blocks**, not a bit:
  `EaAddressAsync` spends it, `EaAddressAfterIdleAsync` does not (and `WriteEaAsync`/`WriteEaAfterIdleAsync`
  the same for a store). A `-(An)` **destination** block has no idle state at all — 281 `MOVE.b` records
  are exactly 2 over when it spends one, and the corpus's `length` carries none for `D2,-(A7)`.
- **The flush *position* is the evidence, not the total.** A prefetch rides inside an idle run, so moving one
  flush a state later changes which access the clocks precede while the total stays right — `--clocks` sees
  that and the gate does not. A fifth charge point belongs in §3's table, never in a comment alone.
- **A trace is rows of cycles *and* idle runs.** The reference's `transactions` interleave `n N` with the
  bus cycles, so an instrument that observes only `Cycle` prints a shorter, shifted list on every record
  that charges a clock and cannot be compared row by row. Collect `ClockObserver` beside `CycleObserver`
  (the harness's `--trace` does), and print the entry's step per row when the record may be an exception:
  the entry's `n 4` is where the vector and status steps happen.

## 3.1 Measuring what is left in the ledger before scoping the deletion

Never estimate the remaining surface from the file's length. Three greps on `M68000.Timing.cs` give the work
list, and they disagree in a way that matters:

- `grep -c "return "` counts every term, and most of them are `return 0` guards for families that are already
  scripts — those are *done*, not pending;
- the **live** set is the returns that can answer non-zero (`return [1-9]` plus the shape-dependent
  `cond ? a : b` ones): only those still owe their clocks to a script, and on a nearly-drained table that is
  about ten sites over eight line cases;
- `grep -rn "_own\b" src/TheST.Machine/Cpu/*.cs | wc -l` beside `grep -c "clocks += 2" M68000.Scripts.cs`
  says whether the conversion has started at all: `_own` reads falling while local counters rise is progress;
  `_own` reads with zero local counters means the mechanism exists only in the ADR.

And the one expression three files share: `(op >> 6) & 3` is a *size* in the table and in a script's size
fields, and a *form* selector in a shift's memory form. Never sweep the two together in either direction.
- **Grade it with a counter, then pay for it with pairs.** `cpu-tests`' `exact-clock tests` says whether the
  table is right; a per-record dump (`--clocks FILE`) says *which* family is wrong and whether the error is a
  constant or a scatter. Expect the frame mean to *fall* and the guest to be slower per instruction
  (`instructions` and `bus_cycles` per frame both drop, `frame_n` rises) — quote all three or the number will
  be read as a workload regression.

## 5. What resists, and why each is a ticket rather than a tuning knob

- **immediate-to-`CCR`/`SR` forms**: the core performs 3 fewer *bus cycles* than the reference (both words come
  out of the queue where CLK fetches them) — a fetch-model difference, not a clock one.
- **faulting records**: the entry's own bus cycles (the frame) are needed for the total, and the frame's cycle
  count is the corpora's contested convention — **MAME decides it now** (`MOVEM` faulting on the store stacks
  `opcode + 6`, not CLK's `+ 2`), so a MAME-true core loses CLK records there and that is a re-derivation, not
  a regression.
- **`TAS`** is outside the target: MAME's own README says its 5-cycle read-modify-write timing is wrong, so the
  family cannot be graded to 100 % against a corpus that disowns it — say so and exclude it, with the quote.
- **`BCHG`/`BCLR`/`BSET` on a data register**: two records of the same shape pay 6 or 8 clocks with nothing in
  the record to separate them (bit index, old bit, operand value, flags, position in the file — all tested).
  Read the reference's source; do not invent a clause.

## 6. Where the numbers live in the repo

`tests/680x0/LENGTH.md` (the census and the ruling), `tests/680x0/PLACEMENT.md` (the two-corpus placement and
the coverage that lets MAME gate), `scripts/corpus-length-census.py` and `scripts/corpus-placement.py` (each
regenerates its page's table), `src/TheST.Machine/Cpu/M68000.Timing.cs` (the table), `cpu-tests --clocks` (the
per-record audit). The script vocabulary itself lives in `M68000.ControlStores.cs` and the decode's A1/A2/A3
terms in `M68000.Decode.cs`; `design/cpu-scripts.md` still points at `M68000.Micro.cs`, which the block split
removed. Grep the symbol, not the doc's path — and when a design doc names a file, check it exists before
quoting it as the place something lives. MAME's corpus is not vendored yet: fetch `v1/<name>.json.bin` from
`raw.githubusercontent.com/SingleStepTests/m68000/main/v1/`, decode with its `decode.py`, 127 files, 138 MB.
Re-derive nothing else: run the scripts.
