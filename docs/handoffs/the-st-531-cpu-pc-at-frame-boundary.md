# #531 — `Cpu.PC` at a frame boundary is `_au`: what a boundary sample means inside an exception entry — closed

> **Executed and closed 2026-12-26.** Branch `531-cpu-pc-boundary`, cut from `origin/main`
> `9ba46ff1` (#528's closing docs; sources unchanged above it — #551's docs-only `b61d28eb`
> merged while the sitting ran). Harness commit `34f6fcc2` (the #519 counter fixture's mask) and
> the docs commit; merged as `f016e98a` (PR #589). Record
> `docs/handoffs/the-st-531-after-cpu-pc-at-frame-boundary.md`. Quick
> readings: `check-input-inject` **44 `  ok  `, 0 FAIL** (53.5 s of 120 s), `scripts/check-layers.sh`
> PASS (16 `ok`), Debug and Release `0 Warning(s), 0 Error(s)`, `src/TheST.Machine` diff empty;
> `scripts/validate.sh` not run (tooling and docs only — the owner's ruling), no fold moved, no
> bless owed.
>
> **Do not re-execute #531.** The record carries the readings; this file is the state. Residue:
> **#588** (`CpuView.NextInstruction` / `debug-cpu`'s `next` decodes at `Cpu.PC` = `_au`), brief
> `docs/handoffs/the-st-588-debugger-next-instruction.md`; #546 (`scripts/hatari-shots.py`) is
> unrelated.

## What the tree now hands you

- **The design statement** (`design/machine-debugging.md` §4.1, the paragraph "`pc` is the adder
  at the tick sample", and §4.5's #531 law): `Cpu.PC` = `M68000.PC` = `_au` is the 68000's
  address adder, sampled at the tick instant, not an instruction boundary. At an instruction
  boundary it is the next word to fetch (the opcode is at `pc − 4`; `IRD` at `_au − 4`); inside an
  instruction the stream's read position (the shift/multiply/divide loops count in it —
  `AuEqualsDataRegister`, `AuMinusOne`); inside an exception entry the faulting instruction's
  leftover (the frame writes and the vector long use their own addresses; only the closing
  `RefillAsync` sets `_au` to the handler). `--trace`/`trace.txt` is the instruction stream: its
  `pc` is `_at`, the instruction's own address (the corpus's `ir_addr`).
- **The reader sentences** (`design/analysis-toolchain.md`): §3.4 `Breaks.AtPc` compares the
  adder at the engine boundary; §4.1 "The PC a view reads" (`CpuView.PC`, `NextInstruction`,
  `debug-emutos`); §7.1 the `keys` row's `--stop-when-pc LO:HI` holds on `machine.Cpu.PC` at the
  boundary, not on an executing address; §9 `check-input-inject` row (the counter guest masks
  level 2).
- **The fixture** (`tools/validation-harness/CheckInputInject.cs`, `BuildCounterRom`, `34f6fcc2`):
  `move.w #$2200,sr` — mask level 2. `#2000` unmasked every level with only `$70` installed, the
  SCU's level-2 HBL (`$68`, all 313 lines — `design/crossings.md`) went through the unset cell to
  `$000000` and the guest stormed through vector 4; the counter still reached 6 from the storm
  (mask 2 < 4). With the mask the guest spins at `$E03016` (`bra.s *`) and a frame boundary reads
  `e0301a` (the next fetch address); `check-input-inject` 44 ok.
- **The corpus's own answer** (the `#76` columns, `cpu-tests --corpus mame --clocks`): 76 958
  framed records (`vector ≠ 0`) of 317 500; on the clean records `fetch_ptr == pc_counter` on
  239 312 of 240 542 (the 1 230 others are the STOP seam's `+2`); the frame's saved pc is its own
  per-script declaration (`frame_pc == pc_counter` 9 503, `== ir_addr` 16 276, `ir_addr + 2`
  43 002, `+4` 11 876, `+6` 2 782, `+8` 1 034, `+10` 85; `frame_pc − pc_counter` −2 27 225, −4
  16 975, 0 9 503). `_at` is the instruction's address; the `LastFramePc*` fields are the
  `#if DEBUG` exception instrument.
- **Unchanged on purpose**: `Cpu.PC`; `ICpuView` (no `_at`); `probe`'s `pc`, `keys
  --stop-when-pc`, `Breaks.AtPc`, `boot`'s desktop sampling, the ledger PCs, `debug-emutos`.

## Residue that is not this ticket's

- **#588** — `CpuView.NextInstruction` and the seam's `debug-cpu` `next` format at `Cpu.PC` (`_au`),
  so at an instruction boundary they decode the word after the opcode (witness: the counter guest
  at its spin — `IRD = 60FE` at `$E03016`, `Cpu.PC = $E0301A`, the line reads `E0301A: 4E71 nop`).
  `check-debugger`'s row compares the formatter with itself and cannot see it. The fix needs the
  instruction's own address (`_at`), which `ICpuView` does not carry; an explicit interface
  implementation would not alter the frozen public surface — the decision is the owner's. Brief:
  `docs/handoffs/the-st-588-debugger-next-instruction.md`.
- **#546** — `scripts/hatari-shots.py` drops armed breakpoints past ~40 rungs.

## Next ticket

**#588** — the debugger's next-instruction projection; brief on `main`.
