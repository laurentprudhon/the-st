# `the-st` — `#93` the exception logic: `A0`/`A0S`, `SSW`, the frame orders, `INL` and `TPEND` — closed

**Numbers** re-taken 2026-12-09 on **`main` = `fb9c032`** (the merge commit; the seven code slices are
`fcd5cc4`, `19d30bc`, `528ecb0`, `d52736e`, `832e4ad`, `6e1fc0e`, `f14ecab`), from the tree root,
Debug: `decode-golden` 65 536/65 536, `decode-vectors` 60 167/60 167 (5 369 runtime), census 0/0,
`--corpus mame` 317 500/317 500 state and exact-clock, `boot --frames 800` `ab733cbd…`/`4b87d979…`
desktop 786, folds `5d3389ce…`/`05ff0dc3…` desktop 786, mono `e0b21e33…`/`dc2c47a1…` desktop 776,
`cpu-surface` PASS. **The ticket is landed as `fb9c032` and closed**; the gate's stamps, the landed rows
and the quiet-host G8 series (median +0.21 ms) are in `the-st-93-after-the-exception-logic.md` §7.

**The next ticket is `#94`** (the clocking and the closure), and its brief is
`the-st-94-the-clocking.md` — written against this tree.

## 1. What the tree hands you

| the body's bullet | the tree today, and where it lives |
|---|---|
| **`A0`/`A0S`** as the two override addresses | **landed.** `RaiseException(vector, level, leadingReadAt)` is the only way an instruction states a request (the `ExceptionRequest` latch, `_exception`); the boundary reads it in `TakePendingExceptionAsync` at the instruction's last state, before the closing steps — `A0`'s selection — and `A1` has nothing to do there. `A0S` keeps its two immediate sites: `TakeFaultAsync` (vectors 2/3) and `ResetSequenceAsync`. **The census is 2 call sites of `EnterExceptionAsync`, both in `M68000.Exception.cs`, 0 elsewhere** (it was 25 calls; the brief's "30" counted lines, corrected in the record) |
| **`SSW` as a named type** | **landed.** `Ssw` (`M68000.Exception.cs`): `Data`/`Program`/`Supervisor`/`Nested`/`Read` after the patent, `Of(instruction, access)` as the one composition, `_ssw` typed `Ssw`, the frame writes `.Word` — the corpus compares that word on every group-0 record and it is unchanged. `SSW_N` is named and never composed (the frame's own writes only; this core halts on a double fault, `#72`) |
| **the frame orders** | **untouched, as the body says.** Group 0's seven words in the hardware's order and group 1's PCL/SR/PCH are `#76`/`#138`'s measured orders; this ticket moved them into two steps of the entry and changed no write |
| **`INL`/`TPEND`** | **landed.** `SampleIpl` writes `INL` (the level at the sampling instant), `_iplStable` (the four-CPU-clock hold — measured, load-bearing: removing it moves `run.stream`) and `_iplEdge` (level 7's transition, taken once, cleared by the acknowledge). `TPEND` is the latch it was, set at the boundary from `T`, cleared by the entry. The mask compare is the die's and unchanged |
| **the displayable entry** | **landed.** The entry is five named states (`EntryState`: vector, status, push PC, push SR, load PC); `Instruments.EntryStep` reads `"1 vector"` … `"5 load PC"` and is empty at a boundary (`finally`); `Instruments.Interrupt` answers `none`/`masked`/`taken`/`edge-triggered`/`autovector`/`spurious` from the pads, the mask and the acknowledge's latched verdict. `--trace` prints the step per row and the five in order |
| **`BERR`'s double fault, the 14-byte frame** | **still a documented gap, `#72`'s.** `_halted` on a frame fault and on a faulting vector read; the frame's non-restartability is the comment's, beside `#72` |

The block lives in `M68000.Exception.cs` — the file `design/cpu-silicon.md`'s row names — and its
header states the block, the sheet and the two instruments.

## 2. The residue that is not this ticket's

- **The entry's trailing `n 2`** (FINDINGS row 91's third item): the corpus places the 2 clocks
  between the handler's two fetches, `RefillAsync` charges them before the pair. #87's refused split;
  the trace now shows it as a `≠` row, and moving it moves the boot's schedule.
- **The die's per-instruction `SSW` write site**: deliberately not taken — 50 752 records, per the
  skill's `silicon-shape.md` §7; the frame is this core's one reader.
- **`BERR`'s double fault**, the 14-byte frame's non-restartability: `#72`.
- **The `INL` filter's `FINDINGS.md` row** and the skill's stale `silicon-shape.md` §7 line ("`INL`
  and `TPEND` absent"): `#94`, which owns the findings, the doc and the skill.

## 3. The bar it landed on

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state, exact-clock 317 500** (100.0 %), 127 files · CLK **863 265 / 1 000 060, 124
files**, red set identical record for record · `boot --frames 800` **`ab733cbd…`/`4b87d979…`**, desktop
786, 3 976 interrupts · folds (`--frames 1400`) **`5d3389ce…`/`05ff0dc3…`** desktop 786 and
**`e0b21e33…`/`dc2c47a1…`** desktop 776 (main's constants after #182/#184) · `cpu-surface` PASS (frozen) ·
G8 median **+0.21 ms** over five interleaved pairs on a quiet host, inside `parent + 0.3 ms`.

## 4. Reading list

- `the-st-93-after-the-exception-logic.md` — the slices, the witnesses, the `INL` measurement, the
  findings and the traps; §3 is the one to read before touching `SampleIpl`.
- `the-st-92-what-counts.md` (the closing state this ticket branched from) and
  `the-st-94-the-clocking.md` (the successor).
- `the-st-68000-core`: `references/silicon-shape.md` §4 (the three decode layers) and §7 (the state
  table's rows), `references/device-oracles.md`.
- `tests/680x0/FINDINGS.md` rows 61, 62, 76, 88, 91 — the hang, `SSW_N`, the saved counter, the
  `TRAPV` read, and the entry's trailing pair.
- `design/cpu-silicon.md` (the block's row), `docs/adr/0015-the-core-is-the-silicon.md` §1.1 (the
  instruments' values).
