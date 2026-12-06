# `#90` brief — the sequencer, the campaign's last design ticket

**Revised** 2026-12-06 13:55 UTC on `wslc`, after `#172` merged. **Tree**: `main` is `8a9c5b4` (the `#172`
merge); `#81` and `#172` are both in it, and the readings in §1/§3 below were re-taken on it (not
inherited). Most of this file is the brief written at the end of `#81`'s session (`a7291f0`); what moved
since is marked **since #172** — where the two disagree, this file.

**Next ticket**: **`#90`** — the map's lettered route (`#82`), the campaign's last design ticket. The only
small thing left beside it is **`#176`** (G8's absolute budget is a host reading); take that first if you
need a G8 verdict, because `#90`'s own bar quotes one.

## 0. The one thing first

```bash
cd /opt/data/the-st && git fetch origin && git log --oneline -1        # 8a9c5b4
git worktree add -b 90-sequencer /opt/data/the-st-wt/90-sequencer main
cd /opt/data/the-st-wt/90-sequencer
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
git status --short                                                     # the three links stay uncommitted
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1    # 65 536/65 536
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-vectors | tail -1   # 60 167/60 167
tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame | head -1  # 317 500
python3 scripts/decode-illegal-census.py | head -4                                       # 0 / 0, empty queue
```

`tests/680x0/mame`, `tests/680x0/full` and `research/vendor/` are git-ignored and absent from a fresh
worktree — the symlinks are the whole fix, and they must not be committed.

## 1. What the tree hands you

- **The decode's family column is finished.** The census reads `0 / 0` on both tables with an empty queue
  — the first clean reading since `#89`. `#90` does not touch `A1`.
- **Every `Vector` arm is documentation.** No script raises a vector for a family the decode calls legal
  (`#154` closed 51 families, `#81` closed `MOVEM`); the scripts' `EnterExceptionAsync` arms stay as the
  ROM's refusal. A slice that changes *when* a trap is taken is a frame change.
- **`M68000.Timing.cs` is still the whole timing ledger — and it is nine charging rows.** Measured on
  `8a9c5b4`: `ORI`/`ANDI`/`EORI` to `SR` (8) and to `CCR` (12), `CHK` (6), `MOVE` from/to `SR` (2),
  `ADDQ`/`SUBQ` to `An` (4/2), `ADDX`/`SUBX` on `Dn` (2/4), `ADDA`/`SUBA`/`CMPA` (2/4), and the plain long
  two-operand residue (4 on a register/immediate source, 2 on memory). Everything scripted already
  returns 0. Beside them: **35 sites still read `_own`**, `_eaCharged` still exists, and there are
  **zero `clocks += 2` in the scripts** — the mechanism has not started. `LeadsOwnClocks` (4 returns) and
  `AluOwnClocks` are the only other live code in the file.
- **The dispatch is statements since `#172`**: `Claim(path); return Script(op);` at every arm, `Claimed`
  deleted, and `LineEAsync`/`MoveAsync`/`Line6Async` are blocks rather than task-shaped expressions. Half
  B's transition vocabulary lands there — a statement per case, not an expression (see trap 6 for why).
- **The bench builds and replays again** (`#172`): `tools/cpu-dissection` speaks the machine's
  `ISimAwaiter`/`ISimContinuation` contract, `gen.py` knows `SimTask`, and `check` replays a 120-frame
  capture (2 064 384 cycles) to the same end state in all four variants. Its numbers are re-based in
  `tests/performance/FINDINGS.md` §15 (A−B 104.5 ns a cycle against 421 before `#168`). The working capture
  lives at `/opt/data/cache/dissect-172` and belongs to **`8a9c5b4`**: the first timing slice makes it
  stale, and a stale trace is supposed to throw at the first divergent instant — re-take it with
  `references/dissection-bench.md`'s recipe rather than debugging the bench.

## 2. What the ticket asks, in two halves that want this order

1. **The local clock counter** (ADR 0015 §5, the owner's 2026-11-21 mechanism): a `clocks` counter local
   to the script, `+= 2` at each microcode line boundary the comments already mark, flushed into one
   `await ClocksAsync(clocks)` at the start of the next bus access and once at the end; no `_own`, no
   `_eaCharged`, nothing to reset. The table's surviving rows pass their value in as a parameter.
   **Witness: the exact-clock column** (317 500 on MAME), plus `--clocks` grouped by shape, family by
   family. The trap is that a family whose clocks came from the table and whose script does not yet charge
   them goes short by 2/4/6 — so the order is table-row-by-table-row, each with its own corpus run.
   `RESET`'s 128-clock row is the one entry with no script behind it — keep it until `#93`.
2. **The vocabulary** — `FormatI`/`FormatII` as named types constructed by the transition that chooses
   them, the four-way branch (`NMBA`'s bits 7:6 replaced by the condition unit's C1/C0, one arm per
   condition Galibert names), and `A0`/`A0S`. Its witness is the *absence* of a behaviour change (the
   corpus, the folds, the golden) — do not mix it into a timing commit.

Read before the first line: `research/m68000-silicon-implementation.md` §6–§8 (the microcycle rule and the
two word formats), `design/cpu-scripts.md` (the MAME-name→C# table and the recipe), ADR 0015 §5, and
`#88`/`#86` (the pins and the latches the sequencer names).

## 3. The bar to reproduce (`8a9c5b4`, measured 2026-12-06)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` **60 167 / 60 167** (5 369 runtime,
nothing counted apart) · census **0 / 0**, empty queue · MAME **317 500 / 317 500 state and
exact-clock**, 127 files · CLK 863 265 / 1 000 060, per-file table identical to `3f99554` ·
`cpu-surface` 0 divergences, `--families` 303 606/303 606 · folds `run.digest` `abaa6970…`,
`run.stream` `781ad6cc…`, desktop 787, 39 077.2 pops a frame, 6 203 508 instructions, 6 799 exceptions,
14 730 751 bus cycles · gate `runs/20261206T104846Z` (every row green, G8 6.30 of 6.66 at n 936 — **that
row is `#81`'s and was not re-taken since**) · shape check `runs/20261206T130908Z` (child `7da0e3b` **+ a
dirty tree**, so its numbers are not a commit's; it and `…131336Z` now live in `/opt/data/the-st/runs/`):
corpus, folds and **interface** green, G8 red on the host (`#176`).

## 4. Traps, named before the first line

1. **A timing change moves the folds.** A change in *when* a bus cycle lands moves `run.digest` and
   sometimes `run.stream` while the record counts are identical — quote the counts, and treat a moved fold
   as the owner's re-bless decision, never as a bug to chase.
2. **The exact-clock column is the ticket's only real proof**, and it is all-or-nothing per family: a
   family that goes short by 2 reads as 2 500 red records, not as "nearly done".
3. **Do not delete a table row before its script charges the same clocks**, and do not sweep the
   `(op >> 6) & 3` sites with it: in the scripts they are *form* tests (a shift's memory form, `MOVEM`'s
   size) and in `Timing.cs` a *shape* key — different questions that share one expression.
4. **A script that charges inside the EA's 2 clocks double-charges** the `-(An)`/indexed classes; the
   charge points are enumerated in the skill's `references/internal-clock-placement.md`, and a new one
   must be added there, not in a comment.
5. **Slices are methods and the corpus is 10 s**: commit each verified slice before the next (another
   session's `git commit -a` on a shared tree sweeps uncommitted edits into its own commit).
6. **The interface row is green again — from now on a red one is yours.** `tools/cpu-dissection` links
   `src/TheST.Machine/Cpu/*.cs` by glob, compiles two generated variants and needs a capture for `check`;
   a restructure that makes the bench unbuildable fails the gate for a reason that is not the machine's.
   And **a task may never be an *expression* in the code of record**: `gen.py`'s C variant is a deletion,
   so `return E;` inside a `void` method is rewritten but a `switch`/ternary over tasks is not. The repair
   path, the capture recipe and the numbers are `references/dissection-bench.md`.
7. **G8 cannot be graded while another session boots on this host** (`#176`): two runs of one tree,
   minutes apart, read −1.06 and +0.91 ms medians, while parent *and* child sat at 7.0–7.4 ms against a
   6.66 ms budget. Before the three pairs, `ps -eo pid,args | grep validation-harness`, wait for a quiet
   box, and quote the **parent's absolute** beside the child's.
8. **`#88`/`#86`'s latches are the state the vocabulary names** — do not invent a sequencer object for
   them; ADR 0015 §2's rule is that a nested type is a place, not a name.

## 5. Reading list

`#90`'s body (the scope, the Done clause, the traps) · `#82` (the campaign and the map) · `#88`, `#86`,
`#87`, `#85` (the pins, the latches, the address machine, the frozen surface) · ADR 0015 §5 ·
`research/m68000-silicon-implementation.md` §6–§8 · `design/cpu-scripts.md` (note: it still points at
`M68000.Micro.cs`, which no longer exists — the vocabulary lives in `M68000.ControlStores.cs`) · `#172`
(PR #175) and `docs/handoffs/the-st-81-after-the-movem-classes.md` · `tools/cpu-dissection/README.md` ·
`references/dissection-bench.md` · `#176` (the G8 host).
