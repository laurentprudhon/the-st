# #588 — the next-instruction line formats at the instruction's own address (AT), not at the adder PC — closed

> **Executed and closed 2026-12-26.** Branch `588-debugger-next-instruction`, cut from `origin/main`
> `d7b1246f` (Merge #585). Commits `613b3fb9` (the accessor and the projection), `d1568165`
> (seam-debug's row) and the docs commit; record
> `docs/handoffs/the-st-588-after-debugger-next-instruction.md`. Quick readings: `check-debugger`
> **38 `  ok  `, 0 FAIL**; `check-seam-debug` **39 `   ok  `, 0 FAIL**; `scripts/validate.sh`
> **PASS — 3 891 `ok`, 0 FAIL** (`runs/20261226T220137Z`, G8 11.30 ms of 20.03, budget 11.50);
> `scripts/cpu-shape-check.sh d7b1246f` → `runs/20261226T214756Z/shape`: corpus, folds, mono fold
> and interface PASS, G8 absolute-only on a loaded box (delta +0.27 ms, pops 68 251.5 both sides).
> **`src/TheST.Machine` touched** — one read-only view member (`ICpuView.InstructionAddress`,
> implemented explicitly on `M68000`; `cpu-surface` PASS); no fold moved, no bless owed.
>
> **Do not re-execute #588.** This file is the state; the record carries the readings.

## What the tree now hands you

- **`ICpuView.InstructionAddress`** (`src/TheST.Machine/CoreView.cs`, get-only) — the instruction's
  own address, the decode's `AT` latch (`AtEqualsConsumed`), implemented explicitly on `M68000`
  (`uint ICpuView.InstructionAddress => _at;`, `M68000.Debug.cs`): the frozen public surface is
  unmoved. At an instruction boundary `_at = PC − 4` (`PC` is the adder, #531) and `IRD` is the word
  at this address; inside an instruction it is the instruction in flight (an exception entry's is
  the interrupted instruction); inside the shift/multiply/divide loops the part borrows `AT` for
  the stream position it is about to spend (`AtEqualsAu`) — a sample there is not an instruction
  address (the same limit as the `PC` sample, written on the member).
- **`CpuView.InstructionAddress`** and **`CpuView.NextInstruction`** (`Debugger/CpuView.cs`): the
  next-instruction line formats at `InstructionAddress` — at a boundary the instruction whose word
  is `IRD` (`E03016: 60FE bra.s $E03016`), not the word at the adder (`E0301A: 4E71 nop`).
  The seam's `debug-cpu` `next` carries that address, words and text; its `pc` stays the adder
  beside `next.address`.
- **`debug-emutos` with no argument** still resolves `Cpu.PC` (the adder) through
  `EmutosProject.Containing` — the statement whose range contains it, not necessarily the executing
  one; said in the §4.1 paragraph and the §8 row. `check-emutos-step` unchanged.
- **The witness rows**: `check-debugger`'s desktop row against the machine's own latches
  (`next.Address == view.Cpu.InstructionAddress`, first word `== IRD`); its §6 boots the #519
  counter ROM to frame 2 and asserts the boundary's latches (`at $E03016`, `ird $60FE`,
  `pc $E0301A`) and the projection (`bra.s $E03016`); `check-seam-debug`'s `debug-cpu` row against
  `InstructionAddress`, `Ird` and `PC`. `CheckInputInject.BuildCounterRom` is `internal` for the
  shared fixture.
- **Design**: `design/analysis-toolchain.md` §4.1 (view table row, the landed paragraph — 38
  assertions — and the "The PC a view reads" paragraph), §8 (`debug-cpu`, `debug-emutos`), §9
  (`check-debugger` row); `design/machine-debugging.md` §4.1 and §4.5.
- **Unchanged on purpose**: `Cpu.PC`; `debug-cpu`'s `pc`; `debug-emutos`; `probe`/`keys`/`Breaks`
  (the #531 record's reader table stands).

## Residue that is not this ticket's

- **#555** — the Rick Dangerous reversible-C projects migrated to v2 (map #549), its brief
  `docs/handoffs/the-st-555-rick-dangerous-v2.md` on `main`; then #556 (shared structures and
  tables), #595 (register-alias locals in the v2 emitter), #597 (the collision #554 found).
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs.
- Frontier doors: #561, #563, #565, #569; #586 (Gods: BEGIN QUEST) is a sibling's.

## Next ticket

**#555** — the Rick Dangerous reversible-C projects migrated to v2; brief on `main`. (#552–#554
landed while this sitting ran: the v2 compiler, the emitter, and the shipped EmuTOS v2 artifact.)
