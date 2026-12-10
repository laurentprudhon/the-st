# `the-st` — `#72` **closed**: the frame's three rows, the two clock rows declared

**2026-12-10, host `i7-12700H × 20` (WSL).** Every figure below is a run of the command beside it on
`126e334` (this ticket's last code commit, `72-conformance`; the docs commit after it moves no code line;
merged into `main` as `4b6e731`). Debug unless it says Release. `git log --oneline -1` and re-take before
trusting it: `main` moves often.

**Next ticket: `#201`, dissolve `M68000.Instructions.cs`** — brief written and unexecuted
(`the-st-201-dissolve-the-instructions-file.md`); `#191` (the quotation rule outside the scripts) waits on
its last nine members, and this ticket's frame counts are what that move must hold. Independent of the CPU
campaign and equally takeable: `#88`, the pins and the bus state machine
(`the-st-88-the-pins-and-the-bus.md`).

## §1 — what the tree hands you

`#72` closed with five families ruled against the hardware and the two clock rows declared. Each row is a
derivation in `cpu-tests`, not a list of records, so a later slice that changes one reds the corpus and
names itself.

| mechanism | the tree today |
|---|---|
| the `An` class (faulting word `(An)+`) | **done** — `T2 corrections 4 445`; the register does not move on a fault, and the correction is derived from the record (`7a6c129`) |
| the frame's counter, `JSR` | **done** — `instruction + 2` declared at the target's read (`8c43a5d`) |
| the frame's counter, `DBcc` | **done** — `target + 2`, declared beside `target` in `DecrementAndBranchAsync` (`8c43a5d`) |
| the frame's counter, `MOVEM` indexed | **done** — `instruction + 4` for the **read** direction only (`4c80`–`4cff`); the declaration follows `BeginFetchState()` in `MovemLoadAsync`, the state that had been overwriting it (`126e334`; `T2 frames 1 479 → 1 785`) |
| the two clock rows (`MOVE -(An)` write-fault, `CHK`'s overflow trap) | **declared**, `design/emulator-limitations.md` C7 — not implementable as the model stands; reopen only with a *state* in the part |
| the referee (T2's instrument) | **built** — `scripts/build-winuae-referee.py` (18 s), binary at `tools/referee/build/winuae_referee`, answers `exc= pc= sr= r= usp= ssp= cyc= excyc= frame=` |
| the correction machinery | two helpers in `tools/validation-harness/CpuTestsCommand.cs`: `T2CorrectedAddressRegisters` and `T2CorrectedFrameBytes`, both derived from the record and both counted in the summary |
| the boot pair | `5d3389ce…` / `05ff0dc3…`, desktop 786 — unmoved by every slice of this ticket |
| the docs | `FINDINGS.md` rows 97–100, `CONFORMANCE.md` §3's re-run block (the three frame rows with the referee's numbers) |

## §2 — the residue that is *not* this ticket's

- **the two clock rows** — `MOVE` to `-(An)` whose write faults (`n` vs `n + 2`, 228 cited) and `CHK`
  trapping when `bound − Dn` overflows 16 bits (8 vs 10 internal, 199 cited). The referee cannot produce
  the quantity and the model has no state to hang the extra two on; `design/emulator-limitations.md` C7
  carries both, `open` because a state could still be found. What would reopen them: a listing state that
  runs only on a faulting write, or one the `CHK` compare's overflow enters — never a count from an
  emulator. Then it is a normal slice: the state in the core, the class derived from the record, G8 re-read.
- **bus error** — neither corpus models BERR at all; T2 does and disagrees with both. `CONFORMANCE.md` §4
  names it the next frontier *after* the frames; no ticket carries it yet.
- **`#73`** (the hardware-based conformance set and its ledger) is where these rulings are meant to be
  registered; it is open and untouched by this closing.

## §3 — the bar to reproduce

```
cpu-tests --corpus mame --quiet                  # 15 s
  317,500 / 317,500 passed, 0 failed
  exact-clock tests 317,500 (100.0 %)
  T2 frames 1,785        T2 corrections 4,445

boot --frames 1400 --out runs/boot               # 1 min 35 s
  digest 5d3389ce…  stream 05ff0dc3…  frames_to_desktop 786
  instructions 7,332,834   bus_cycles 17,815,297

scripts/validate.sh                              # the campaign's gate, Release, ~13 min
  branch, runs/20261210T220428Z, and the merged tree, runs/20261210T223712Z: every row green
  except G8's absolute budget — branch 7.02 ms of 6.68 (read alone 6.77 and 7.19), merged 7.42,
  and the trees they land on red too: 2c564cf alone 7.07, 30f35fb alone 6.84, each with the same
  pops a frame as the tree it is compared with (37 650.5 / 37 646.5 — #165's blit flip moved the
  guest's count, not this slice's). Inherited host reading (#176): one tree spans 6.77–7.42 across
  five runs, so the sign is not this landing's.
```

A slice that moves the corpus, the frames, the corrections or the boot pair is a finding, not a pass.

## §4 — traps that turned out real

1. **`FrameSavesOnFetch` is only as strong as its position.** `MovemLoadAsync` declares its counter at
   `BeginFetchState()` — after the addressing switch and unconditional — so three declarations inside the
   indexed case were silently overwritten and gave byte-identical results. A declaration that "does
   nothing" is a statement about the call order, not about the value.
2. **The citation's class can be narrower than its family.** `MOVEM`'s indexed row is the *load*
   direction; the store direction (`48f0`–`48f7`) agrees with the corpus. A family-wide test would have
   swapped 145 correct store records for the 306.
3. **The corpus gates the frame's words.** Any change to a group-0 declaration needs its `cpu-tests`
   correction **in the same commit**, or the corpus reds at `ram … (corpus …)`.
4. **A correction must be derived and exception-gated.** For `MOVEM` the guard is the seven-word frame
   (`ssp` moved by exactly 14): a clean load whose register list writes `A7` moves the stack pointer too
   (90 records), and "the stack pointer moved" would have graded four random bytes against a counter.
5. **`Decode.Size` is the raw field, not the operand width** — `Decode.OperandSize` is the family-aware one.
6. **The referee's register file is `d0–d7, a0–a6, a7`** — `a4` is index 12, not 4.
7. **A sibling session moves `main`.** Re-take the readings after every rebase and re-read `docs/handoffs/`
   before planning.

## §5 — reading list

- `FINDINGS.md` rows 97–100 — the three landed rulings, their evidence and their residue.
- `CONFORMANCE.md` §3 — the cited T2 table and this host's re-runs, family by family.
- `design/emulator-limitations.md` C7 — the two clock rows, with the numbers and both reasons.
- `design/validation.md` — the witness tiers (G1–G9) and what each row may claim.
- `the-st-68000-core` skill, `references/decode-golden.md` — the decode's own authority for a family or a size.
- `M68000.Exception.cs:295–400` — the entry, `returnPc` and the frame's write order (do not move the words).
