# `the-st` — `#90` after the status immediates: the table's last two rows, and the mechanism behind them

**Repo**: branch `90-sequencer`, worktree `/opt/data/the-st-wt/90-sequencer`, off `main` = `f6fdef2`.
**Not merged**: the ticket is half done, so it is PR **#179** (`9 files, +135 −533`) and the owner's word.
**Tickets in this tree**: `#172` (the bench), `#81` (MOVEM), `#89` (the decode) — and `#176` was taken
first, as the brief asked.

**Next session**: the same ticket, its **vocabulary half** — the brief is re-based for it in place.

## 1. What landed, by slice

| commit | what moved | the words it was allowed |
|---|---|---|
| `2b7405b` | `ORI`/`ANDI`/`EORI` → CCR (12) and → SR (8) are `stiw1`…`stiw4` in `ImmediateToCcrOrSrAsync`, with `o#w1`'s 4 for the CCR form; the table's last two live rows deleted | the ticket's "the charge is a local counter in the script, flushed at the bus accesses" |
| `0355ef0` | `M68000.Timing.cs` deleted; `InstructionOwnClocks`, `AluOwnClocks`, `LeadsOwnClocks`, `_own` (field + both resets + the closing charge) and `ExecuteWithLeadingClocksAsync` gone | "`M68000.Timing.cs` is deleted or reduced to a single documented zero"; ADR 0015 §4's **Delete** row |
| `9530b47` | `_eaCharged` gone; `EaAddressAsync` spends the address machinery's idle and `EaAddressAfterIdleAsync` does not; `WriteEaAsync`/`WriteEaAfterIdleAsync` the same split; `MOVE.b` reads the rule off its operand classes | "no `_eaCharged` (a 'has happened' bit), its replacement is the position of the states" |
| `f29dd89` | `design/cpu-scripts.md`'s recipe and the vendored `internal-clock-placement` reference stop pointing at the deleted file, and carry the census and the `-(An)`-destination rule | the campaign's fourth artifact, kept compulsive |

## 2. The census, and why it is the session's first move

The brief said nine charging rows. **The census is a `--clocks` diff with the table forced to 0**:
11 270 of 317 500 records moved, six files, two classes — CCR 7 500 at exactly 12, SR 3 770 at exactly
8. Everything else was already dead, so the file went whole rather than row by row, and the "order is
table-row-by-table-row, each with its own corpus run" trap was answered by *one* corpus run per class.

## 3. Each witness, before and after

| witness | `f6fdef2` | this branch |
|---|---|---|
| MAME corpus, state | 317 500 / 317 500 | **317 500 / 317 500** |
| MAME corpus, exact-clock | 317 500 | **317 500** (306 230 with the table zeroed) |
| CLK corpus (state) | 863 265 | not re-taken — no state witness moved, and the corpus is the gate |
| `decode-golden` | 65 536 / 65 536 | 65 536 / 65 536 |
| `decode-vectors` | 60 167 / 60 167 | 60 167 / 60 167 |
| folds | `abaa6970…` / `781ad6cc…`, desktop 787, 39 077.2 pops | **byte-identical**, 6 203 508 instructions, 14 730 751 bus cycles, 6 799 exceptions |
| `validate.sh` | PASS, G8 6.12 | **PASS**, G8 **5.68** (6.20 desktop) — `runs/20261206T144745Z` |
| shape check (`f6fdef2` as parent), run 1 | PASS | **PASS**, four rows; G8 deltas **−0.17 / −0.54 / +0.25**, median **−0.17** — `runs/20261206T145606Z` |
| shape check, run 2 — same machine code, one hour later, `loadavg` 0.07–0.5 | (the same tree) | **FAIL on G8**: deltas −0.16 / +0.73 / +0.56, median **+0.56**, parent desktop 6.60/5.87/5.84 vs child 6.44/6.60/6.40; corpus, folds and interface green — `runs/20261206T150336Z` |

**The two G8 rows are the same machine and different verdicts**, and that is the session's second sharpest
result: three medians on unchanged code read −0.17, −0.04, +0.34 and +0.56 ms, one absolute crossed 6.66
(6.68) while its row still passed on the delta. Filed on #176 as the datum that decides its three shapes.
It also means the branch's G8 is **not quoted as green**: the row grades the host.

**The sharpest witness is the exact-clock column, used twice**: once to say which records were the
table's, and once to catch the first cut of the `_eaCharged` replacement (317 219 — the 281 `MOVE.b`
records whose destination is `-(An)`). That second use is the campaign's rule in practice: a slice that
"should not move anything" is graded by the counter that counts what it moves.

## 4. What the session found beside the ticket

1. **G8 on a quiet host is green with room** (5.68–5.91 over the run, 5.85–6.53 on the desktop window),
   while **identical code reads deltas of −0.37 … +0.82 ms** over six alternating pairs — so the 0.3 ms
   slack is below the host's own floor, and the red rows in `130908Z`/`131336Z` were a sibling session
   booting. Filed on **#176** with three numbered shapes and a recommendation (keep 6.66; add the
   precondition; grade the median of three and only when all three agree in sign).
2. **The brief's "nine charging rows" is two.** The census above; the brief is corrected in place.
3. **`_eaCharged`'s rule was narrower than its comment**: a `-(An)` *destination* block has no idle state
   at all, not only when the source already spent one. The corpus named the 281 records; the comment in
   `MoveByteAsync` carries it now.
4. **`cpu-shape-check.sh` stamped every campaign worktree "dirty"**: `git status --porcelain` counted the
   untracked `research/vendor` symlink the brief tells every session to make, so runs of an *untouched*
   commit (`runs/20261206T142210Z` over `f6fdef2` itself) read "the numbers are not a commit's". The flag
   asks `--untracked-files=no` now (`a8b661a`): what decides whether a row is a commit's is the tracked
   tree, which is what a build reads.
5. **A charge moved into the script keeps its instant** when it takes the closing read into its wait
   (`ClocksAsync(n, prefetch: true)`): the CCR form's 12 used to be spent by `CloseInstructionAsync` and
   now is spent by the handler, and both folds are byte-identical. That is the shape to copy for any
   future "the closing helper charges it" removal.

## 5. The traps that turned out to be real

1. **A charge written as `ClocksAsync(_own)` in a script is still a table charge** — the number came from
   `M68000.Timing.cs` through the field. `ImmediateToCcrOrSrAsync` looked "already ported" and was not.
   The census, not the grep, is what tells you: `grep _own` counts the field's *readers*, not the rows
   whose value reaches them.
2. **A guard removed from an EA block has to be replaced by a rule about the block, not a weaker guard.**
   `size == 0 && destinationMode == 4 → suppress` became `destinationMode == 4 → the block has no idle`;
   the conditional version read 317 219 and the unconditional one 317 500.
3. **`ps -eo args | grep validation-harness` matches the pipe that issues it.** Two quiet-host watchers
   reported "busy" forever because their own `sed`/`grep` text was in `ps`. Use `ps -eo exe` (the
   executable path) or `comm`; a watcher that cannot see the host go quiet is worse than none, because it
   hides the window it was built to find.

## 6. The bar as it now stands (branch `90-sequencer`, 2026-12-06 15:00 UTC)

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · MAME **317 500/317 500
state and exact-clock**, 127 files · folds `abaa6970…` / `781ad6cc…`, desktop 787, 39 077.2 pops, 6 203 508
instructions · gate `runs/20261206T144745Z` PASS, G8 5.68 of 6.66 · shape check
`runs/20261206T145606Z` PASS and `runs/20261206T150336Z` FAIL on G8 alone — same machine code, one hour
apart, `loadavg` 0.07–0.5; corpus, folds and interface green in both, and the G8 pair is #176's.
