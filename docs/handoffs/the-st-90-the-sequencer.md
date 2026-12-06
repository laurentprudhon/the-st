# `#90` brief — written at the end of the `#81` session

**Written** 2026-12-06 11:20 UTC on `wslc`. **Tree**: `main` is `5ffa77f`; `#81` landed on
`origin/81-movem` (`bb02972`) and is **not merged** — `git log --oneline main` stops at the `#154`
record. The `#81` session's own record is `docs/handoffs/the-st-81-after-the-movem-classes.md` on that
branch; this file is the session's copy of the brief, and where the two disagree the repo file wins.

**Next ticket**: **`#90`**, the sequencer — the map's lettered route (`#82`), the campaign's last
design ticket and a season's work. The only small alternative this session leaves is **`#172`** (the
`cpu-dissection` bench has not built since `#168`; two missing links, then a seam decision — a day).
The owner picks.

## 0. The one thing first

```bash
cd /opt/data/the-st-wt/154-illegal          # the #154/#81 worktree; branch 81-movem
git checkout -B 90-sequencer main           # or a fresh worktree off main after the merge
git status --short                          # must be empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1   # 65 536/65 536
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-vectors | tail -1  # 60 167/60 167
tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame | grep '^cpu-tests'   # 317 500
python3 scripts/decode-illegal-census.py | head -4                                      # 0 / 0, empty queue
```

`tests/680x0/mame` and `tests/680x0/full` are symlinks to `/opt/data/the-st/tests/680x0/…` and
`research/vendor/` is a copy from the main checkout — all three git-ignored, none in a fresh worktree.

## 1. What `#81` left that `#90` will walk into

- **The decode's family column is finished.** The census reads `0 / 0` on both tables (the listing and
  MAME's map) with an empty queue — the first clean reading since `#89`. `#90` does not touch `A1`.
- **Every `Vector` arm is now documentation.** No script raises a vector for a family the decode calls
  legal (`#154` closed 51 families, `#81` closed `MOVEM`); the scripts' `EnterExceptionAsync` arms stay
  as the ROM's refusal. If a `#90` slice changes *when* a trap is taken, that is a frame change.
- **`M68000.Timing.cs` is still the whole timing ledger** — `InstructionOwnClocks`/`LeadsOwnClocks` and
  the four charge points. `#90` deletes it family by family; the `IsScripted*` ledger in the decode is
  what says which families already carry their own clocks.
- **`#172` is red on `main`**: `scripts/cpu-shape-check.sh` ends FAIL on its *interface* verdict (the
  dissection bench). Read its four verdict lines, not its exit code.

## 2. What the ticket asks, in two halves that want different orders

`#90`'s body is one text with two separable mechanisms, and the house order (design-neutral first,
witness-backed first) says do them in this order:

1. **The local clock counter** (the ticket's own mechanism paragraph, ADR 0015 §5): a `clocks` counter
   local to the script, `+= 2` at each microcode line boundary the comments already mark, flushed into
   one `await ClocksAsync(clocks)` at the start of the next bus access and once at the end; no `_own`,
   no `_eaCharged`, nothing to reset. The table's surviving rows pass their value in as a parameter.
   **Witness: the exact-clock column** (317 500 on MAME today) plus `--clocks` grouped by shape, family
   by family; the trap is that a family whose clocks came from the table and whose script does not yet
   charge them goes short by 2/4/6, so the order is table-row-by-table-row, each with its own corpus run.
   `RESET`'s 128-clock row is the one entry with no script behind it — keep it until `#93`.
2. **The vocabulary** — `FormatI`/`FormatII` as named types constructed by the transition that chooses
   them, the four-way branch (`NMBA`'s bits 7:6 replaced by the condition unit's C1/C0, one arm per
   condition Galibert names), and `A0`/`A0S`. This is a naming/design slice: its witness is the
   *absence* of a behaviour change (the corpus, the folds, and the golden), and it should not be mixed
   into a timing commit.

Read before the first line: `research/m68000-silicon-implementation.md` §6–§8 (the microcycle rule and
the two word formats), `design/cpu-scripts.md` (the MAME-name→C# table and the recipe), ADR 0015 §5,
and `#88`/`#86` (the pins and the latches the sequencer names).

## 3. The bar to reproduce (this tree, 2026-12-06)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` **60 167 / 60 167** (5 369 runtime,
nothing counted apart) · census **0 / 0** · MAME **317 500 / 317 500 state and exact-clock**, 127 files ·
CLK 863 265 / 1 000 060, per-file table identical to `3f99554` · `cpu-surface` 0 divergences,
`--families` 303 606/303 606 · folds `run.digest` `abaa6970…`, `run.stream` `781ad6cc…`, desktop 787,
39 077.2 pops a frame, 6 203 508 instructions · gate `runs/20261206T104846Z` (every row green, G8 6.30 of
6.66 at n 936) · shape check `runs/20261206T110402Z` (G8 median −0.02 ms; interface red on `#172`).

## 4. Traps, named before the first line

1. **A timing change moves the folds.** #74's lesson: a change in *when* a bus cycle lands moves
   `run.digest` and sometimes `run.stream` while the record counts are identical — quote the counts, and
   treat a moved fold as the owner's re-bless decision, never as a bug to chase.
2. **The exact-clock column is the ticket's only real proof** and it is all-or-nothing per family: a
   family that goes short by 2 reads as 2 500 red records, not as "nearly done".
3. **Do not delete a table row before its script charges the same clocks**, and do not sweep the
   `(op >> 6) & 3` sites with it: in the scripts they are *form* tests (a shift's memory form, `MOVEM`'s
   size) and in `M68000.Timing.cs` a *shape* key — three different questions that share one expression.
4. **A script that charges inside the EA's 2 clocks double-charges** the `-(An)`/indexed classes; the
   four charge points are enumerated in the skill's `references/internal-clock-placement.md`, and a new
   one must be added there, not in a comment.
5. **Slices are methods, and the corpus is 10 s**: commit each verified slice before the next (a live
   session's `git commit -a` on this shared tree sweeps uncommitted edits into its own commit).

## 5. Reading list

`#90`'s body (the scope, the Done clause, the traps) · `#82` (the campaign and the map) · `#88`, `#86`,
`#87`, `#85` (the pins, the latches, the address machine, the frozen surface) · ADR 0015 §5 ·
`research/m68000-silicon-implementation.md` §6–§8 · `design/cpu-scripts.md` · `#172` (the small ticket
this session leaves behind).
