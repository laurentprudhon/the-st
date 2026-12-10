# `the-st` — `#72` what is left: `MOVEM`'s frame row and the two clock rows

**2026-12-10, host `i7-12700H × 20` (WSL).** Numbers re-taken on `04b145b` — the `72-conformance`
branch tip; `origin/main` was `510c47b` (`#201`'s docs merge) when this was written, so `git fetch` and
re-take everything below on the tip before trusting it. Debug unless the row says otherwise. Every figure
here is a run of the command beside it, not an inheritance.

**Next ticket: this one.** `#72` is one row from done — `MOVEM`'s indexed shapes (§2.1). The two clock rows
are **decided and declared** (§2.2, limitations row C7), not work. The parallel alternative is a comments-only
pass (it moves no code line); there is nothing else takeable that this ticket gates.

## §0 — the one thing first

The branch exists; **do not create a worktree**.

```bash
cd /opt/data/the-st-wt/72-conformance
git log --oneline -1                      # 04b145b or later
git fetch origin && git rebase origin/main

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q

# the four readings, with what they must say
./tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame --quiet
#   → 317,500 / 317,500 passed, 0 failed;  T2 frames 1,479;  T2 corrections 4,445
./tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --out runs/boot
#   → digest 5d3389ce…, stream 05ff0dc3…, frames_to_desktop 786
ls tools/referee/build/winuae_referee     # the referee; rebuild with scripts/build-winuae-referee.py if absent
```

If the corpus is not 317 500 / 317 500 on the rebased tip, stop: something landed in between and the
numbers below are void.

## §1 — what the tree hands you

| mechanism | the tree today |
|---|---|
| the `An` class (faulting word `(An)+`) | **done** — core commits after the access, correction derived from the record, `T2 corrections 4,445`, corpus whole (`7a6c129`) |
| the frame's counter, `JSR` | **done** — `instruction + 2`, `FrameSavesOnFetch(_at + 2)` at the target's read (`8c43a5d`) |
| the frame's counter, `DBcc` | **done** — `target + 2`, declared beside `target` in `DecrementAndBranchAsync` (`8c43a5d`) |
| the frame's counter, `MOVEM` indexed | **open** — see §2.1 |
| the two clock rows | **open** — see §2.2 |
| the referee (T2's instrument) | **built** — `scripts/build-winuae-referee.py` (18 s, pins WinUAE + the tester's driver), binary at `tools/referee/build/winuae_referee`, answers `exc= pc= sr= r= usp= ssp= cyc= excyc= frame=` |
| the correction machinery | two helpers in `tools/validation-harness/CpuTestsCommand.cs`: `T2CorrectedAddressRegisters` and `T2CorrectedFrameBytes`, both **derived from the record** and both counted in the summary |
| the boot pair | `5d3389ce` / `05ff0dc3`, desktop 786 — unmoved by every slice of this ticket so far |
| the docs | `FINDINGS.md` rows 97–98, `CONFORMANCE.md` §3's third block (the frame table with the referee's numbers) |

## §2 — the residue

### 2.1 `MOVEM`'s two indexed shapes — the third cited row (§3: 306 cases, `4` more vs `4` less)

Measured here, `MOVEM.l` record `002` (`MOVEM.l (d8, A4, Xn), # 4cf4`, opcode at `e13702`): MAME's trace
saves `e1370a` (`instruction + 8`), the referee saves **`e13706`** (`instruction + 4`). One record — take
five across `(d8,An,Xn)` and `(d8,PC,Xn)`, both directions, before treating `+4` as the rule.

**What is already known, and what is not:**

- the grading side is proven: adding `Family.Movem when ((opcode >> 3) & 7) == 6 => instruction + 4` to
  `T2CorrectedFrameBytes` grades exactly those shapes (ungated, it reddens 1 214 records — that is the
  measure of the "mode 6 only" requirement);
- the core side is **not** `FrameSavesOnFetch`. Three placements in `MovemLoadAsync`'s `case 6` (before
  the address computation, after it, before the `break`) gave **byte-identical** results — 279 records red
  each time, the same single-value mismatch (`ram f90199 0a (corpus 06)`). So the frame's counter for this
  fault is chosen somewhere the declaration does not reach.

Where to start, in order:

1. `M68000.cs:884` — `if (!_frameFetchPcDeclared) FrameSavesOnFetch(_au - 2);` — and
   `M68000.Exception.cs:342-346` — `returnPc = group0 ? (_frameFetchPcDeclared ? _frameFetchPc : _faultIsFetch ? _au : _at + 2) : …`.
   One of these produced `instruction + 8`; find out which, with a temporary print of the branch taken
   (the harness's record loop swallows `Console.Write` — use `Emulator.LastFrame*`'s existing `#if DEBUG`
   pattern instead).
2. `cpu-tests --corpus mame --file MOVEM.l --trace 2`: our core never issues the read MAME does
   (`re fc1 9b4d42`, the operand's own address) and idles in its place — the same shape of finding that
   `--trace` gave for `CMP`'s source. Whether that is a modelling gap or a recorded-transaction gap
   decides whether the fix is one declaration or a small slice.
3. Then the gate: the mode-6 correction above, corpus back to 317 500, `T2 frames` up by ~306, boot pair
   unmoved, `FINDINGS.md` row 100.

### 2.2 the two clock rows — **decided 2026-12-10: not implementable as the model stands**

| cited cases | family | MAME | WinUAE |
|---:|---|---|---|
| 228 | clocks of `MOVE to -(An)` whose write faults | `n` | `n + 2` |
| 199 | clocks of `CHK` trapping with `Dn < 0` when `bound − Dn` overflows 16 bits | 8 internal | 10 internal |

The owner's condition was that they be ruled on the tester's counts **only if** there is a consistent, logical way
to implement them — no per-family table with no explanation. Two measurements say there is not:

1. **The instrument cannot produce the quantity.** The referee built for #72 drives WinUAE's *generator*: its `cyc`
   is "the clocks up to the exception" (a clean `CHK` reports `cyc=4` against a 38-clock instruction) and `excyc` is
   WinUAE's own model of the exception's cost. The Amiga-measured totals live in the tester's data and its `main.c`
   accounting (`getexceptioncycles`, `check_cycles`), which this build does not carry. Measured with
   `/opt/data/cache/scratch/referee/ask-clocks.py` on `MOVE.w` and `CHK`.
2. **The model has no state to hang the extra two on.** `ChargeAbortedReadAsync`'s comment states the asymmetry the
   microcode actually has — *"an odd-address read is 8 clocks in total, while an odd-address write is 4: the abort
   replaces the write's state"* — and `CheckAsync`'s listing has no conditional state on the compare's overflow
   (`chkr2` branches straight to the trap). Either row implemented as it stands is a per-family two-clock exception,
   i.e. exactly the table the condition forbids.

So the rows are **declared, not corrected**: `design/emulator-limitations.md` row **C7** carries both, with the
numbers and both reasons, `open` because a state could still be found. `#72` closes with five families ruled
(the `An` class, JSR's counter, DBcc's counter, plus what T1 settled) and the two clock rows declared.

What would reopen it: a *state* in the part — a listing state that runs only on a faulting write, or one the CHK
compare's overflow enters — not a count from any emulator. If one turns up, the row becomes a slice with the usual
shape: the state in the core, the class derived from the record in `cpu-tests`, `exact-clock` re-cut, G8 re-read.

## §3 — the bar to reproduce

```
cpu-tests --corpus mame --quiet
  317,500 / 317,500 passed, 0 failed
  T2 frames 1,479   T2 corrections 4,445   exact-clock tests 317,500 (100.0 %)
boot --frames 1400
  digest 5d3389ce…  stream 05ff0dc3…  frames_to_desktop 786  instructions 7,332,834  bus_cycles 17,815,297
```

A slice that moves any of these is a finding, not a pass — the boot pair included, because both blocks
landed so far left it byte-identical.

## §4 — traps

1. **`FrameSavesOnFetch` is not universal.** It is honoured on the paths that declare it and ignored on
   `MOVEM`'s transfer fault; a byte-identical result from three placements is the tell, not a wrong offset.
   Do not tune the expression — find the route.
2. **The corpus gates the frame's words.** One changed declaration reddened 847 `JSR` records at
   `ram … (corpus …)`. Every change here needs the correction **in the same commit**, or the corpus reds.
3. **A correction must be derived and exception-gated.** The `An` correction's first predicate ("a write
   happened") let in a clean instruction — `MOVE.b (An)+, (An)+` at an odd address is *served*, not
   faulted (the referee: `exc=0`, register stepped by two, agreeing with MAME). The test is now "the
   supervisor stack pointer moved".
4. **`Decode.Size` is the raw field, not the operand width.** It reads 3 on every shift and 2 on `CHK`;
   `Decode.OperandSize` is the family-aware one.
5. **The referee's register file is `d0–d7, a0–a6, a7`** — `a4` is index 12, not 4. Reading `r=` by the
   register's own number is silently wrong and returns another register's value.
6. **A sibling session moves `main`.** This branch was rebased three times in one evening (`#195` renamed
   `_au` → `ConsumedAddress` and touched the `JSR` declaration; a sibling filed a brief for work already
   done). Re-take the four readings after every rebase, and re-read `docs/handoffs/` before planning.

## §5 — reading list

- `FINDINGS.md` rows 97–98 — the two landed rulings, their evidence and their residue.
- `CONFORMANCE.md` §3 — the cited T2 table, and the two re-runs (the `An` class; the frame's counter).
- `design/validation.md` — the witness tiers (G1–G9) and what each row may claim.
- `the-st-68000-core` skill, `references/decode-golden.md` — the decode's own authority for a family or a size.
- `M68000.Exception.cs:300-380` — the entry, `returnPc`, and the frame's write order (do not move the words).
