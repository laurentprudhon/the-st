# #588 — the next-instruction line formats at the instruction's own address (AT), not at the adder PC — the record

> **Session 2026-12-26** on `origin/main` `d7b1246f` (Merge #585), branch
> `588-debugger-next-instruction`, worktree `/opt/data/the-st-wt/588-debugger-next-instruction`.
> Commits `613b3fb9` (the accessor and the projection), `d1568165` (seam-debug's row) and this
> docs commit; ticket **#588**, filed from #531's record and closed this sitting.
> **`src/TheST.Machine` touched** — one read-only view member (`ICpuView.InstructionAddress`,
> implemented explicitly on `M68000`) — so the full gate was run: folds unmoved on both tubes, no
> bless owed.

## 1. The answers

| the brief's question (§2) | the answer |
|---|---|
| what `next` means | the instruction the CPU is at: its own address `AT` (`_at`, the decode's `AtEqualsConsumed`), whose opcode is `IRD`. At an instruction boundary `_at = PC − 4` (`PC` is the adder, #531); inside an instruction `_at` is the instruction in flight — an exception entry's is the interrupted instruction — except inside the shift, multiply and divide loops, where the part borrows `AT` for the stream position it is about to spend (`AtEqualsAu`), so a pause taken there is a stream position and not an instruction address (the same limit as a `PC` sample, said on the member itself). |
| how the projection reads it | `ICpuView` gains `uint InstructionAddress { get; }` (`CoreView.cs`), implemented explicitly on `M68000` (`uint ICpuView.InstructionAddress => _at;`, `M68000.Debug.cs`) — the frozen public surface of `M68000` is unmoved (`cpu-surface` PASS). `CpuView` exposes `InstructionAddress`; `CpuView.NextInstruction` formats at it (`InstructionText.Format(_view, _view.Cpu.InstructionAddress)`), so `debug-cpu`'s `next` carries the instruction's address, words and text. `debug-cpu`'s `pc` stays the adder beside `next.address`. |
| `debug-emutos` with no argument | stays `Cpu.PC` (the adder) resolved by `EmutosProject.Containing` — the statement whose range contains the adder, not necessarily the executing one; said in the §4.1 paragraph and the seam table row. `check-emutos-step` unchanged. |
| the witness rows | `check-debugger`'s desktop row asserts the projection is the machine's own instruction (`next.Address == view.Cpu.InstructionAddress`, first word `== IRD`) instead of comparing the formatter with itself; a new section 6 boots the #519 counter ROM to frame 2 and asserts the boundary's latches (`at $E03016`, `ird $60FE`, `pc $E0301A`) and the projection (`bra.s $E03016`); `check-seam-debug`'s `debug-cpu` row asserts `next.address == Machine.View.Cpu.InstructionAddress`, `words[0] == Ird` and `pc == PC`. |

The decision the brief put to the owner (the accessor) is taken as §2.1's first option — the
read-only view member; the alternatives (a `PC − 4` boundary formula, or renaming the projection)
stay one-line reverts.

## 2. The commits, and what moved

- **`613b3fb9` fix** — `src/TheST.Machine/CoreView.cs` (`ICpuView.InstructionAddress`, get-only),
  `src/TheST.Machine/Cpu/M68000.Debug.cs` (`uint ICpuView.InstructionAddress => _at;`),
  `src/TheST.Emulator/Debugger/CpuView.cs` (`InstructionAddress`; `NextInstruction` formats there),
  `tools/validation-harness/CheckDebugger.cs` (desktop row grounded on the machine's latches;
  section 6 on the literal ROM), `tools/validation-harness/CheckInputInject.cs` (`BuildCounterRom`
  internal for the shared fixture).
- **`d1568165` test** — `tools/validation-harness/CheckSeamDebug.cs`: the `debug-cpu` row asserted
  `next.address == pc` (the old contract, and the same error the projection made); now against
  `InstructionAddress`, `Ird` and `PC`.
- **this docs commit** — `design/analysis-toolchain.md` §4.1 (view table row, the landed paragraph
  now 38 assertions, the "The PC a view reads" paragraph rewritten), §8 (`debug-cpu`, `debug-emutos`
  rows), §9 (`check-debugger` row); `design/machine-debugging.md` §4.1 and §4.5; the brief
  rewritten as the closing state.

## 3. Witnesses, before and after

The ticket's sharpest proof is the literal-ROM row: the machine's own latches at frame 2's
boundary (`at $E03016`, `ird $60FE`, `pc $E0301A`) beside the projection, which on the old line
was `E0301A: 4E71 nop` — the pad word after the `bra.s *`.

| witness | before (the old line) | after |
|---|---|---|
| `check-debugger` desktop row | as landed it compared the formatter with itself (green over `E2D0FA: 33EF 000C 000C 0000 move.w 12(sp),$0C0000`, ird `$2F0A` = `move.l a2,-(sp)` at `$E2D0F6`); with the new row on the old line: **FAIL**, that line beside `ird $2F0A` | **ok** — `E2D0F6: 2F0A move.l a2,-(sp)` at `$E2D0F6`, ird `$2F0A`, pc `$E2D0FA` |
| `check-debugger` §6 literal ROM (counter guest, frame 2) | **FAIL** — `E0301A: 4E71 nop` | **ok** — `E03016: 60FE bra.s $E03016`, latches `instruction $E03016, ird $60FE, pc $E0301A` |
| `check-debugger` total | 36 ok, 2 FAIL (red proof on the old line) | **38 ok, 0 FAIL** (1m28.7 s) |
| `check-seam-debug` `debug-cpu` | gate run 1: **FAIL** — `pc=$E03C14 next=lea 28(sp),a4` (the `next.address == pc` assertion) | **39 ok, 0 FAIL** (27.4 s) — `pc` the adder, `next.address` the instruction's, `words[0] == Ird` |
| fold, colour (`boot --frames 1400`, Debug) | `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops | **unchanged** |
| fold, mono | `12c25539…` / `7ab87ff8…`, desktop 1191, 17 802 497 instructions, 73 460.0 pops | **unchanged** |
| corpus MAME, both columns | 317 500 / 317 500 | **317 500 / 317 500 state, 317 500 exact-clock, 127 files** |
| `G1` / `G2` | — | ok — 8 397 719 digest words, identical (the trace 96 153); the perturbed stream identical |
| `cpu-surface` (interface row) | PASS (frozen) | **PASS** — the explicit interface member is not a public member of `M68000` |

## 4. The gate

- **Run 1**, `runs/20261226T210222Z` on `613b3fb9`: 3 888 `ok`, 2 FAIL — `check-seam-debug`'s
  `debug-cpu` row (fixed in `d1568165`) and G8 **12.27 ms** of 20.03 (budget 11.50, desktop 10.82,
  68 251.5 pops) while siblings held the box (`loadavg` 6.9, a `586-gods` `check-view` at 100 %).
- **Run 2**, `runs/20261226T220137Z` on `d1568165`: **3 891 `ok`, 0 FAIL** — G8 **11.30 ms** of
  20.03 (budget 11.50, desktop 10.11, n 1399, 68 251.5 pops a frame); G1 8 397 719 digest words
  identical (the trace 96 153), G2 identical to G1's stream; the run started while a sibling's
  gate was live and took its G8 after that sibling's ended (`loadavg` 1.08 at the reading).
- **Shape check** `scripts/cpu-shape-check.sh d7b1246f` on `d1568165` →
  `runs/20261226T214756Z/shape`: corpus **PASS**; folds **PASS**; mono fold **PASS**; interface
  **PASS** (`cpu-surface` PASS (frozen); comment-states 0; gen.py Sync+Folded); G8 **FAIL on the
  absolute only** — parent 12.64 / 12.51 / 12.66 vs child 12.96 / 12.67 / 12.46 ms, deltas
  +0.27 / −0.03 / +0.29, median **+0.27 ms** (inside the parent + 0.6 ms bar), frames median
  12.67 ms, pops 68 251.5 vs 68 251.5 — both trees read ~12.5 ms with siblings at 100 % of a core
  (`loadavg` 3.1), so the delta and the identical work-counts say the change is not the cause.
- The script used its own fallback for the parent build (`parent Release: built with the parent's
  own harness (the child's names a member it lacks)`): the child's harness references
  `ICpuView.InstructionAddress`, which `d7b1246f` lacks.

## 5. Findings beside the ticket

- **`check-seam-debug`'s `debug-cpu` row encoded the old contract** (`next.address == pc`); the
  projection change surfaced it and it was fixed in the same sitting (`d1568165`). One file
  greps `GetProperty("next")` today.
- **A view member added to the machine is the shape-check fallback's own case** (§4, the last
  bullet): a parent without the member still builds with its own harness — noted for the next
  session that touches `ICpuView`.

## 6. Traps that were real

1. **A landed check can encode the bug it never saw.** `check-debugger` compared the projection
   with the call it is built from; `check-seam-debug` asserted the projection's address equals the
   adder `pc`. Grep every consumer of a projection you change (`git grep -n '"next"'`), not only
   the check that names it.
2. **`next.Words[0] == IRD` holds at the check's pauses, and the limit is written on the view
   member**: inside the shift/multiply/divide loops `AT` is borrowed (`AtEqualsAu`) — a stream
   position, not an instruction address (the same family as #531's `PC` sample).
3. **A read-only view member is a `src/TheST.Machine` change** — full gate, `cpu-surface` passes
   because the implementation is explicit, and the folds do not move (the accessor wakes nothing).
4. **Both G8 rows read the absolute budget** — a sibling's check at 100 % of a core lifts both
   trees over 11.50 ms; the paired delta with identical `pops` decides, and the gate's own G8 is
   only meaningful on a quiet box (run 2's G8 landed after the sibling's gate ended).

## 7. The bar as it stands

- `scripts/validate.sh` on `d1568165`: **PASS, 3 891 `ok`, 0 FAIL** (`runs/20261226T220137Z`);
  G8 11.30 ms of 20.03 (budget 11.50, desktop 10.11, 68 251.5 pops).
- `scripts/cpu-shape-check.sh d7b1246f` on `d1568165`: `runs/20261226T214756Z/shape` — corpus,
  folds and mono fold PASS; interface PASS; G8 FAIL absolute-only (delta +0.27 ms, pops identical;
  both trees ~12.5 ms on a loaded box).
- `check-debugger` **38 ok, 0 FAIL**; `check-seam-debug` **39 ok, 0 FAIL**.
- `src/TheST.Machine` touched (one read-only view member); no fold moved; no bless owed.
