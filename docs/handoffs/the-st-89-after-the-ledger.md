# `#89` after the ledger: the decode owns the dispatch, and what is left of it

**Repo**: branch `89-decode-golden` at `ad4a543` — on `main` `6cbff85`, pushed with `--force-with-lease`
(the branch's 13 commits are `bbb15f2`'s history; this tree's two are their port onto the SimTask engine).
**Next ticket**: **`#89`** still, and its tail: the ~10 dispatch-shaped masks that remain *inside*
handlers with no decode term, then `M68000.Timing.cs`'s shape-row tests. Then **`#154`** (the legal
EA class and size per operation, the 9 796 words).

## 0. What happened to the branch

`89-decode-golden` was rebased three times (`74e5210`), and then `main` moved **39 commits** under it
(`#168`'s SimTask engine, `#169`'s fast paths). A commit-by-commit rebase was 13 commits × 8 conflict
hunks against rewritten files; the branch's **net content** was ported onto `main` instead and landed
as two commits:

| commit | what |
|---|---|
| `f3eebe2` | the five cuts re-landed: A1/A2/A3, `Decode.Vector`, `RegisterFile`/`DestinationFile`, `OperandSize`, and `Claim` at every dispatch site |
| `ad4a543` | the 43 `IsScripted*` predicates move into `Decode` — the ledger retires |

`M68000.Decode.cs` was **untouched** by `main` between `74e5210` and `6cbff85`, so the whole decode came
across with `git checkout bbb15f2 -- …/M68000.Decode.cs`. The rest was `git apply -3` of the branch's
diff plus 10 hand-resolved hunks.

## 1. The port's three decisions (they are what the engine moved under)

1. **`Claimed(path, task)`** — `#168`'s dispatchers *return* a `SimTask` instead of awaiting in place,
   so the golden's `Claim` cannot sit on its own line. One helper, one expression; `Claim` is still
   `[Conditional("DEBUG")]`, so Release carries nothing.
2. **`PrivilegeCheckAsync` answers `SimTask<bool>`**, not `ValueTask<bool>`: only the engine's own
   awaiter is awaitable inside a script (`CS0315` on six sites until it moved).
3. **The ALU destination tail is one entry over two listings.**
   `AluIntoRegisterAsync(Decode.RegisterFile file, …)` branches to the data register's block and the
   address register's; the branch's merge into one body re-indented both `ours:` listing blocks and
   moved every charge off the format's column. Do not "finish" that merge.

## 2. The ledger retirement, as it stands

`Decode.IsScripted*` (43 terms) is now the only place that recognises a script block by mask. The
dispatch asks it (`Decode.IsScriptedAluWord(op)`), `M68000.Timing.cs`'s 31 ledger rows ask it, and
`M68000.Scripts.cs` keeps its scripts and none of the bookkeeping (330 lines gone). `CHK`'s
`(op & 0x01C0) == 0x0180` was the one dispatch mask that already had a term and now reads
`Decode.IsScriptedChk(op)`.

**The section's own rule, worth keeping**: a script block is *not* a family — `AluLong` covers seven
families in two opmodes, `AluWord` adds the word immediates and quicks that share its tails, `MOVEM`
shares line C's opmode 6 with `AND` — so "ask the family instead of the mask" is the wrong shape for
most of these; the terms are the listings' own encodings. The golden's handler column is the witness
that a term still answers what it answered, and it cannot see a *semantic* mistake inside a handler.

**What is left, per the ticket's *Done*:**

| where | what | why it is not here |
|---|---|---|
| `Line4Async` | MOVE-from-CCR `(op & 0xFF00) == 0x4200` + size 3 | no decode term (the 68010 probe) |
| `Line4BodyAsync` | `EXT.W` `(op & 0xFFF8) == 0x4880` | the word block's, not a scripted family |
| `Line4Async`/`Line5Async` | `TRAP #n` `(op & 0xFFF0) == 0x4E40` | a handler, not a script |
| `Line9Async`/`LineDAsync` | `SUBX.w`/`ADDX.w`'s `(op & 0xF130)` pair | only the long form has a term |
| `LineBBodyAsync` | `EOR Dn,<ea>` `(op & 0x0100) != 0` | an opmode read inside the ALU block |
| line C | `MOVEM`'s direction bit `(op & 0x0038) >= 0x10` | the decode names the vector, not the direction |
| `Line0Async` | the `0x0100`/`0x0800` immediate-vs-bit split | three terms answer; this is the residual |
| `M68000.Timing.cs` | 21 shape-row tests (`(op & 0xFF00) is …`, `(op & 0xFFF8) == …`) | they key **clocks rows**, and a row is not a script block |

Take them one at a time with the golden diff at each step: every one is a dispatch test, so a mistake
shows up as a different `script:`/`line:` in the handler column on the same run.

## 3. The bar (`ad4a543`, gate `runs/20261204T234623Z`)

| row | measured | status |
|---|---|---|
| `decode-golden` | 65 536 / 65 536 words, byte-identical | PASS |
| corpus MAME | 317 500 / 317 500 state, 317 500 exact-clock, 127 files, 0 failures (~16 s) | PASS |
| folds | `eae85302…` / `a9a7c837…`, 4 844 280 / 4 844 280 words — **byte-identical to `main`'s** (`#169`'s gate at `20261204T224915Z`) | PASS — unmoved |
| boot | desktop at 787, G3 silent, G5/G6, G9 both images | PASS |
| `cpu-surface` | 0 divergences from ADR 0015 §1 | PASS |
| G1/G2 (synthetic and boot) | identical digests | PASS |
| **G8** | **6.95 ms of a 6.00 ms budget**, n 936, 39 077.2 pops a frame, desktop 7.26 | **RED on the host, not on the commit** |

### 3.1 The G8 row, measured rather than argued

The row was taken at `loadavg` 2.6 with two sibling sessions' harnesses at 100 % CPU (a
`check-scu-trace` and a `boot --frames 1400` from other worktrees). Adjacent alternating pairs, 6 ×
`boot --frames 800 --keep-frames`, parent `6cbff85` against `ad4a543`:

| pair | parent | child | delta (parent − child) |
|---|---|---|---|
| 1 | 7.42 | 8.15 | −0.73 |
| 2 | 6.69 | 7.99 | −1.30 |
| 3 | 6.60 | 6.92 | −0.32 |
| 4 | 7.34 | 6.90 | +0.44 |
| 5 | 6.67 | 6.57 | +0.10 |
| 6 | 6.88 | 6.45 | +0.43 |

**Median −0.11 ms inside a ±1.7 ms spread, and the parent alone reads 6.60–7.42 against the same
6.00 bar** — so the absolute red is the host's, and the slice costs nothing measurable (which is what
the shape predicts: the `Claim` calls are DEBUG-only and `Decode.Vector` replaces a literal).
**Re-take it quiet**: `runs/20261204T234623Z` is a contaminated sample, not a regression.

## 4. Traps this session adds

1. **`git rebase` was the wrong tool, and proving it cost 20 minutes.** 13 commits × rewritten
   `Instructions.cs`/`Scripts.cs`/`M68000.cs` = the same 10 hunks resolved *per conflicting commit*.
   `git apply -3` of the branch's net diff onto `main` produced those 10 hunks **once**. Port the net
   content, keep the old branch as history, and say so in the commit message.
2. **`main`'s dispatchers return `SimTask`; a `Claim` between two statements no longer exists.**
   `Claimed(...)` is the shape; re-introducing `await` there would undo `#168`'s fast paths.
3. **`ValueTask<bool>` inside a script does not compile** — `CS0315`: `ValueTaskAwaiter<bool>` is not an
   `ISimAwaiter`. A helper the branch added that answers a value must answer `SimTask<T>`.
4. **`git diff --quiet <base> main -- <file>` before porting a large self-contained file.** `Decode.cs`
   was untouched for 39 commits; knowing that saved the whole merge.
5. **`gen.py` must run after touching `src/TheST.Machine/Cpu/`** — `Gen/Sync` and `Gen/Folded` are
   generated from the sources of record, git-ignored, and compiled by the build; a stale copy is a
   Release build failure, not a diff.
6. **The ticket's *Done* is about the *dispatch*.** A handler reading `op & 0x7` for a register field is
   an operand read, not a recognition. Say which list is which when the ticket is commented, or the next
   session will chase every mask in the core.

## 5. Reading list

`docs/handoffs/the-st-89-after-the-bank.md` (the previous state — all of it still true except §4's
first item), `the-st-89-register-file.md`, `the-st-89-the-ird-bank.md`;
`research/m68000-silicon-implementation.md` §7 and §9; `design/cpu-silicon.md` §4/§6;
`design/cpu-scripts.md`'s comment format; the skill `the-st-68000-core` §2, §7 and
`references/decode-golden.md`; `tests/680x0/FINDINGS.md` row 92.
