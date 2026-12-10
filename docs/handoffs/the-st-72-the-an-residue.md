# `the-st` — `#72` the An residue: six families, 818 records, and the gate's re-cut finished

> **Superseded the same day — `7a6c129`.** This brief's 818 records are zero: `CompareMemoryAsync`'s three
> source commits now land after their access, and the correction's predicate is the record's own shape (an
> exception was taken, and a register moved exactly two onto the odd address that faulted) rather than the
> decode's size field. The corpus reads **317 492 / 317 500** with `T2 corrections 4 445`, and the eight
> that remain are `MOVE.b (An)+, (An)+` — the same register on both operands, whose double step is the
> corpus's and whose hardware value is not yet written down. Keep this file for the six families' shape and
> the gate's mechanism; ignore its "next session" instructions.

**The gate is red on `main` and this is why.** The owner's ruling of 2026-12-09 (`b259b98`, FINDINGS 97):
a faulting word `(An)+` leaves the register where it stood; the corpus records MAME's stepped value, so the
gate is re-cut **by rule** and the residue was named for the next session. It is 818 records in six files.
No ticket of the campaign can land until it is zero — every one of them carries 317 500 / 317 500 as its
acceptance, and `b259b98`'s message says "the next session finishes it".

**Numbers** re-taken 2026-12-10 on `origin/main` `28fcaba` (`#72`'s landing `b259b98` + `#195`'s merge),
Debug, from the worktree root:

```
--corpus mame                    316,682 / 317,500  (818 failed), exact-clock 317,500 (100.0 %)
                                 T2 corrections 3,594 records graded against the hardware's rule
--corpus clk --dir tests/680x0/full  863,265 / 1,000,060 (58 of 124 files green), exact-clock 819,372 (81.9 %)
decode-golden                    65,536 / 65,536 words
boot --frames 800                ab733cbd… / 4b87d979…, desktop 786, 38 071.4 pops a frame
folds --frames 1400 colour       5d3389ce… / 05ff0dc3…, desktop 786, 37 650.5
folds --frames 1400 mono         e0b21e33… / dc2c47a1…, desktop 776, 40 302.8
cpu-surface                      0 divergences (ADR 0015 §1)
comment-states --check           0 findings in 14 files
```

The boot pair and both folds are **unmoved** — the residue is state-only. **Re-take every number below on
the tree you branch from; `main` moves often.**

## 0. The worktree, from `main`

```bash
git worktree add -b 72-the-an-residue /opt/data/the-st-wt/72-the-an-residue origin/main
cd /opt/data/the-st-wt/72-the-an-residue
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh
git status --short                 # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug    # Build succeeded
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame         # 316,682 / 317,500 — the residue
```

Do not work in `/opt/data/the-st` (shared with other sessions). Never `git add -A`; stage by name.

## 1. The residue, measured

| file | failed | the harness's rule's blind spot |
|---|---:|---|
| `MOVEfromSR` | 194 | the decode's raw size field reads 3 (long); the operand is a **word** |
| `MOVEtoCCR` | 190 | the raw size field reads 3 (long); the operand is a **byte** — see §2's question |
| `CHK` | 166 | the raw size field reads 2 (long); the operand is a **word** |
| `CMP.w` | 152 | size 1, so the correction *applies* — the core's word path still steps |
| `MOVEtoSR` | 71 | the raw size field reads 3 (long); the operand is a **word** |
| `MOVE.w` | 45 | size 1, so the correction *applies* — the core's word path still steps |
| **total** | **818** | |

Each file prints one `FAIL` line (its first failing record and its tally); the counts above are
`--file <name>`'s. Example: `FAIL CHK 2334/2500 010 CHK (A5)+, D4 499d a5 3111c4e5 (corpus 3111c4e7)`.

**The rule as it stands** (`tools/validation-harness/CpuTestsCommand.cs`,
`T2CorrectedAddressRegisters`): a MAME record enters the class when

- the decode's own answer says word — `M68000.Decode.OperandSize(opcode) == 1` — **and**
- its `transactions` carry an aborted access, `re`/`we` with size `.w`,

and then every `An` the corpus stepped by exactly **+2** is graded at its pre-instruction value. The count
it touched prints (`T2 corrections 3,594`): a verdict with a number beside it, never a list of names.

Two assumptions fail in the six files: `OperandSize` is `A1(opcode).Size`, the *raw field* in
`EnterSinglePurpose`'s CHK / `MOVEfromSR` / `MOVEtoSR` / `MOVEtoCCR` terms (the file's own header says the
field's purpose is the operand's width, so this is the decode's bug as much as the harness's); and the
correction only recognises a +2 step, so a byte `(An)+` (+1) never enters the class.

## 2. The open question, answer it with evidence

**Is a byte `(An)+` on a faulting access left where it stood too?** The owner's ruling was word-specific,
and so is the referee's family: `CONFORMANCE.md` §3's T2 table names "An after a word `(An)+` operand
address error (32 files)" — 4 330 of the 4 444 judged cases, every one of them a word form. The core now
restores on *any* fault (`SettlePostIncrement`), so the byte forms diverge from the corpus with no ruling
behind them.

Before touching `MOVEtoCCR`'s 190 records: find a byte case in the referee's run (`docs/referees.md`,
WinUAE's tester core) and let the answer decide. If the evidence is silent, ask the owner — a byte
correction guessed from symmetry with the word rule is a new FINDINGS row, not a code change. The other
five families are word forms and are decided; `MOVEtoCCR` is the one slice that may become "the core keeps
stepping the byte, and the gate's class is the word's alone".

## 3. The slices

1. **The decode's answer.** `M68000.Decode.OperandSize` must return the operand's width for the four
   families — CHK 1 (word), MOVEfromSR 1, MOVEtoSR 1, MOVEtoCCR 0 (byte) — in the entry terms, not in the
   harness. The golden is `0x%04X`, family, `line:N`, `-` per opcode (no size column): it will not move,
   but run it — 65 536 / 65 536.
2. **The correction's step width.** In `T2CorrectedAddressRegisters`, take the step from the operand's
   width (`+2` word, `+1` byte) instead of testing `== atStart + 2`, and keep the "aborted access" test.
   The count it prints is the witness: after slice 1 the 818 should move from `failed` to `corrected`
   (3,594 + the word families), *except* `MOVE.w`/`CMP.w`, which stay red until slice 3.
3. **The two word paths that still step.** `MOVE.w` (45) and `CMP.w` (152) pass the class test, so the
   corpus is corrected and the core still commits the post-increment. `ReadSmallEaAsync` and
   `ReadWordSourceAsync` commit after their access today (`b259b98`); find the path these two take (CMP's
   source read, MOVE.w's destination read? the copy that bypasses the guarded helper) and let it commit
   after the access. `--trace` on one record names the read; the guard's comment names the shape it was
   written for.
4. **The gate.** `--corpus mame` 317 500 / 317 500 state **and** exact-clock; `T2 corrections` still
   printed and its count *not below* 3,594; `--corpus clk --dir tests/680x0/full` 863,265 / 1,000,060 and
   exact-clock 819,372 — its red-file set identical record for record (do not chase it, do not subtract
   it); boot pair and both folds unmoved; `cpu-surface`; the comments check.

## 4. Traps

1. **The correction is state-only.** Every record's clock column must stay 100.0 %: a change that moves a
   bus cycle is a different bug (the aborted access's read is already counted; do not "re-add" it).
2. **The corpus is vendored and untracked.** `tests/680x0/mame` is a symlink to a checkout; never edit a
   `.json.gz`. The re-cut is the harness's and the decode's.
3. **`OperandSize` is the decode's answer.** Fixing the harness's class test to read the raw field would
   make `OperandSize` a lie in two places; the enum's doc says which one owns the operand's width.
4. **The class is the word forms until §2 is answered.** The byte `(An)+` is the one family the referee's
   table does not name.
5. **The `transactions`' size is MAME's access, not the operand's width.** They disagree exactly in the
   four families — that is the whole bug, in both directions.
6. **Do not regress the 3 594.** Read the `T2 corrections` line before and after; a correction the harness
   drops silently is a corpus record bought back.
7. **One `FAIL` line per file.** `grep -c '^FAIL'` going to zero is the tally, not a per-record count; the
   per-file `--file` run is where the number is.

## 5. The bar to reproduce

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `--corpus clk --dir tests/680x0/full`
863,265 / 1,000,060 state, exact-clock 819,372, the red-file set unchanged · `decode-golden` 65 536/65 536 ·
`boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786, 38 071.4 pops · folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` (786, 37 650.5) and `e0b21e33…`/`dc2c47a1…` (776, 40 302.8) · `cpu-surface` PASS ·
`comment-states.py --check` 0 in 14 files · G8 median `parent + 0.3 ms` (never above 7.00 ms,
`G8_BUDGET`) from three interleaved Release pairs at the same `frame_n` · `scripts/validate.sh` PASS.

## 6. After it

- **`#88`, the pins and the bus state machine** — the campaign map (`#82`)'s frontier, and it needs this
  gate green before its own Done can hold. Its brief exists at `docs/handoffs/the-st-88-the-pins-and-the-bus.md`
  and was written against `#87`'s tree: re-take its numbers, and read `M68000.Pins.cs`'s header (what it
  does not own yet) — `Instruments.BusState` is still the two-name stub (`AS ? "S2" : "S0"`).
- **`#191`, the comments pass** (the quotation rule outside the scripts) — independent of all of this and
  landable now: it moves no code line, so the red gate does not block it.
- **`B2`, `AUH`/`AUL`** — after the pins.

## 7. Reading list

- FINDINGS 97 and `CONFORMANCE.md` §3 (the T2 ledger and the word-only family); `b259b98`'s diff — the
  re-cut's exact shape and the residue it named.
- `tools/validation-harness/CpuTestsCommand.cs`: `T2CorrectedAddressRegisters`, its call site, and the
  `T2 corrections` line.
- `src/TheST.Machine/Cpu/M68000.Decode.cs`: `OperandSize`, `A1`'s entry terms for `EnterSinglePurpose` and
  `EnterImmediateOrBit` (CHK, the four MOVE-to/from-SR/CCR forms), and the file header's own note on the
  fields whose encoding value is not the operand's.
- `src/TheST.Machine/Cpu/M68000.cs`: `SettlePostIncrement`, `BeginCycle`'s odd-address branch,
  `EndCycle`'s `faulted` argument; `M68000.Scripts.cs`: `ReadSmallEaAsync`, `ReadWordSourceAsync` and the
  MOVE/CMP paths beside them.
- `docs/referees.md` and the WinUAE tester run (§2's evidence, the byte question).
- `tests/680x0/CONFORMANCE.md` §4 — the address-error frame's stacked PC is contested; do not let this
  ticket drift into it.
