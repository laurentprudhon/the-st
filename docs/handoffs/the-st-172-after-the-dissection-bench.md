# the-st — `#172` after the dissection bench: three layers, one contract, and a row that turned green

**Repo**: branch `172-dissection`, worktree `/opt/data/the-st-wt/172-dissection` (deleted after the merge; the
evidence stamps were copied to `/opt/data/the-st/runs/`). **Merged** as `8a9c5b4`, PR #175, on the owner's
word of 2026-12-06.

**Tree**: `main` at the merge, `#81` and `#172` both in it. **Next ticket**: `#90` — the brief re-based on
this tree is `docs/handoffs/the-st-90-the-sequencer.md`; the small alternative is `#176`.

## 1. What landed, by slice

| commit | slice | what moved |
|---|---|---|
| `01945ee` | the code of record | the line dispatch, `MoveAsync`, `Line6Async` and `LineEAsync` choose their task in **statements**; `Claimed(path, task)` deleted at 21 sites |
| `7da0e3b` | the bench | `Chip` awaiters on `ISimAwaiter`/`ISimContinuation`, `Engine.WaitForOne`/`WaitForEither`(four)/`WaitUntil`/`InlineEither`/`InlineUntil`, `SimTask.cs`+`BusGrant.cs` linked, `gen.py` knows `SimTask` and adds `void_returns` |
| `b290f22` | the record | `tests/performance/FINDINGS.md` §15: `#47`'s table named to `29a849d`, the ported bench's numbers beside it |

## 2. Each witness, before and after

| witness | before | after |
|---|---|---|
| bench build (`-c Release`) | **306 × `CS0246`** | **0 errors, 0 warnings** |
| the generated variants | **1 678 errors** in `Gen/Sync` | 0 — `gen.py` strips `SimTask`, `void_returns` closes the void-method returns |
| `check` (four variants, one trace) | unanswerable — the capture was gone | **`same_work yes`**: 2 064 384 cycles, 942 885 instructions, pc `e03c20`, sr `2300`, d0 `000ff748`, a7 `00000df2` |
| `decode-golden` | 65 536 / 65 536 (`Illegal` 19 721) | unmoved — the claim order survived the dispatch's rewrite |
| `decode-vectors` | 60 167 / 60 167 | unmoved |
| `cpu-tests --corpus mame` | 317 500 / 317 500, exact-clock 317 500 | unmoved, both columns |
| folds | `abaa6970…` / `781ad6cc…`, desktop 787, 39 077.2 pops | **byte-identical** |
| shape check, **interface** row | **FAIL** (pre-existing, this ticket) | **PASS** — `cpu-surface` frozen, gen.py + Release build ok |
| shape check, G8 row | red on `#172`'s account | **red on the host** — see §4 |

**The sharpest witness is the corpus's exact-clock column, not the bench.** `#172` changed the machine's
*source shape* in four places, and the column that would move if a claim moved — the dispatch path the
golden records, and the 317 500 exact-clock records — did not. The bench's `check` then proved the
instrument still replays a real boot rather than merely compiling.

## 3. What the session found beside the ticket

1. **The ticket's census was another tree's.** It said 918 (and 441 / 149 elsewhere) × `CS0246`; on
   `a7291f0` it is **306**, and the real break is **1 752** errors once the links are in. Filed as the
   ticket comment.
2. **`gen.py` had a third failure mode nobody had seen**: it stripped `ValueTask`, so after `#168` the C
   variant could not be generated at all — 1 678 of the 1 752 errors. The generator is now part of the
   bench's contract, not a build step beside it.
3. **A task may not be an expression.** `Claimed`, a `switch` expression and two ternaries were the only
   shapes variant C could not express; they are statements now. Recorded in the bench's README, and in the
   `#90` brief as a rule for the sequencer's own restructure.
4. **The bench's numbers were four months stale** — A−B 421 → **104.5 ns** a bus cycle. `FINDINGS` §15 now
   carries both, with the tree each belongs to.
5. **`design/cpu-scripts.md` points at `M68000.Micro.cs`**, which no longer exists (the vocabulary lives in
   `M68000.ControlStores.cs`). Reported, not fixed: a docs ticket of its own.
6. **The scratch TMPDIR is not a home for a capture.** A 66 MB trace written under
   `cache/scratch/…` was pruned between two calls; the re-take went to `/opt/data/cache/dissect-172`, which
   is what the `#90` brief names.

## 4. The traps that turned out to be real

1. **The seam is the awaiters, not the csproj.** A bench that suspends on an `Action` prices a coroutine
   the machine no longer runs — linking `SimTask.cs` without porting `Chip` makes variant A a historical
   artefact that still prints a number.
2. **The gate's G8 row is a host reading.** Two runs of one tree, minutes apart: **−1.06** and **+0.91 ms**
   medians, with parent *and* child at 7.0–7.4 ms against the 6.66 ms budget, while a sibling session
   booted on the host. Filed as **#176**; the rule (sample `ps`, quote the parent's absolute) is in
   `the-st-perf-measurement` and in the `#90` brief.
3. **A stamp taken on a dirty tree is not a commit's.** Both shape checks stamped the child `7da0e3b`
   *plus working tree dirty* — the FINDINGS edit was uncommitted. The tables are in PR #175 with that
   caveat; do not quote them as `b290f22`'s.

## 5. The bar as it now stands (`8a9c5b4`, 2026-12-06)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` 60 167/60 167 (5 369 runtime) · census
0 / 0 · MAME 317 500/317 500 state **and** exact-clock, 127 files · CLK 863 265/1 000 060 · `cpu-surface`
0 / 303 606 · folds `abaa6970…` / `781ad6cc…`, desktop 787, 39 077.2 pops · shape check
`runs/20261206T130908Z` — corpus, folds, **interface** green; G8 red on the host (#176) · bench
`/opt/data/cache/dissect-172`, `check` green, `bench 2` A−B 104.5 / B−C 19.6 / A−C 124.2 ns a cycle.
