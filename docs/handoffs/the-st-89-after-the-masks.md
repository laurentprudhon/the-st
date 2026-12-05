# `#89` after the masks: the dispatch is the decode's, all of it

**Repo**: branch `89-decode-main` in the worktree `/opt/data/the-st-wt/89-decode`, on `main` `6cbff85`.
`7877f4e` is the port, this file is the `docs:` commit beside it.
**Next ticket**: **`#154`** — the legal EA class and size per operation (the 9 796 words), from
`docs/handoffs/the-st-89-after-the-bank.md` §4. `#89` itself is done (see §5).

## 0. The one thing a fresh session must do first

```bash
cd /opt/data/the-st-wt/89-decode
git log --oneline -3          # the docs commit, 7877f4e cpu, 55005f3 docs
git status --short            # must be empty
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1
```

The dispatch is re-expressed, not changed: the golden, the corpus and the folds must all read what they
read on `main`. If any of them moved, the move was not a move — read §4 before "fixing" the table.

## 1. What landed (`7877f4e`)

Seven recognitions that were masks inside handlers are now terms in `M68000.Decode.cs`'s scripted-terms
section, and every call site asks the term:

| term | the words | asked at |
|---|---|---|
| `IsMoveFromCcr` | `0x42C0`–`0x42FF`, the 68010 probe | `Line4Async` |
| `IsExtendWord` | `0x4880`–`0x4887` | `Line4BodyAsync` |
| `IsTrap` | `0x4E40`–`0x4E4F` | `MiscAsync` (reached through `Line4BodyAsync`) |
| `IsScriptedExchangeArithmetic` | `ADDX`/`SUBX` `.b`/`.w` — the `$D100`/`$9100` term at size 0/1 | `Line9Async`, `LineDAsync` |
| `IsEorToMemory` | line B, bit 8 set below size 3 | `LineBBodyAsync` |
| `IsScriptedMovemStore` | line 4's `0x48xx` **with** a mode (`bits 5-3` non-zero) | `Line4BodyAsync` |
| `IsImmediateToStatus` | `0x003C`/`0x007C`/`0x023C`/`0x0A3C` | `Line0Async` |

Four ledger duplicates retire with them, all with an existing term and the same claim:

- line B's `(op & 0xF138) == 0xB108 && size != 3` → `Decode.IsScriptedCmpm`;
- the three `size == 2 || (size == 3 && opmode == 7)` tests in `Line9Async`, `LineDAsync` (and their
  bodies) and `LineBAsync` → `Decode.IsScriptedAluLong`, which is exactly that shape;
- `Line0Async`'s `(op & 0x0100) != 0 || (op & 0x0F00) == 0x0800` → `Decode.IsScriptedBitOperation`,
  the term that already excluded `MOVEP` (claimed above it).

`EnterImmediateOrBit`, `EnterSinglePurpose` and `Miscellaneous` read the new terms too, so each mask has
one home: `M68000.Decode.cs`. Nothing else changed; the `Claim` strings are the same, which is why the
golden is byte-identical rather than regenerated.

## 2. What is deliberately **not** a term

The masks left in `M68000.Instructions.cs` are operand reads, and the next session should not chase them:

- a register field (`op & 0x7`, `(op >> 9) & 0x7`) — the operand, not a recognition;
- the **sign** of an add: `Line5Async`'s `(op & 0x0100) != 0` picks `ADDQ` from `SUBQ`, and the scripts'
  `AluLong.Sub : AluLong.Add` — two families over one listing block, the bit is the operation's value;
- one family's **direction**: `Line8Async`/`LineCAsync`/`LineDAsync`'s `((op >> 6) & 0x4) != 0` is
  `<ea>,Dn` against `Dn,<ea>` of the same family, and `SUBA`/`ADDA`/`CMPA`'s `(op & 0x0100)` is the
  operand's extent (word sign-extended or long);
- `DIVU`/`DIVS`'s and `MULU`/`MULS`'s bit 8 — inside one scripted block (`IsScriptedDivide`,
  `IsScriptedMultiply` name it), selecting the algorithm, not the word.

`M68000.Timing.cs`'s 21 shape rows are a **timing** ledger, not a dispatch: they key clocks rows for the
families that still measure by shape, and a row dies when the family's script lands. Moving them into the
decode would name a clock charge after a dispatch term, which is the confusion #89 exists to remove.

## 3. The bar

| row | measured | status |
|---|---|---|
| `decode-golden` | 65 536 / 65 536 words, **byte-identical** | PASS |
| corpus MAME | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| `cpu-surface --families tests/680x0/mame` | 303 606 / 303 606 | PASS |
| `cpu-surface` | 0 divergences from ADR 0015 §1 | PASS |
| folds | `78e5823b…` / `040b1316…`, 4 844 280 words — the **blessed** pair (`scripts/cpu-shape-check.sh`'s `EXPECT_*`) | PASS — unmoved |
| boot | desktop at 787, G5/G6/G9, G1/G2 identical | PASS |
| gate `runs/20261205T085941Z` | every row green except **G8 6.47 ms** — and the parent's own gate reads 6.46 | see §3.1 |

### 3.1 G8, measured on the right instrument

The gate row read 6.47 ms of the 6.00 budget at `loadavg` 1.4 with a sibling session's `check-disk` at
100 %. **The standalone Release boot does not**: three interleaved pairs, parent `6cbff85` against
`7877f4e`, each `boot --frames 1400 --out <dir>`, `frame_n` 936 on every run —

| pair | parent | child (`7877f4e`) |
|---|---|---|
| 1 | 6.01 | 5.96 |
| 2 | 5.99 | 5.90 |
| 3 | 6.00 | 5.97 |

**Median delta +0.05 ms (the child is the cheaper one), inside the ±0.3 ms noise floor**, and both trees
sit on the 6.00 bar. **And `validate.sh` on the parent itself, back to back on this host: 6.46 ms** of the
same budget (`runs/20261205T091015Z` in `/opt/data/cache/scratch/89-parent`) — validate-vs-validate the
two trees differ by **0.01 ms**, so the red row is the gate instrument's floor on this host (the standalone
boot reads 5.9–6.0 on both), not this commit. That is the skill's rule: compare `validate.sh` with
`validate.sh`, never a gate row with a standalone boot. **Re-take it on a quiet box before quoting the
absolute number.**

## 4. Traps this session adds

1. **`--out` takes a directory, not a file.** A loop that redirects six boots into `/tmp/pair1.txt` …
   writes six *directories* named `pair1.txt`; `grep` then fails silently under `>/dev/null 2>&1` and the
   A/B looks like "the boots produced nothing". Use `/tmp/abp$i` and read `run.state`.
2. **The dispatcher order in `Line9Async`/`LineDAsync` is load-bearing.**
   `research/async-performance-optimization.md` §180: hoisting `IsScriptedAluLong(op)` above the
   exchange tests routes `ADDX.l`/`SUBX.l` into `AluLongAsync` and moves the Debug boot digest
   (`78e5823b` → `7af9867e`). The exchange-long test must stay first; the new byte/word term goes
   between it and `IsScriptedAluLong`. This batch's digest is `78e5823b`, i.e. the order held.
3. **Renaming a term is not a claim change.** The golden's handler column is written by `Claim`, and a
   term that is asked at the same place with the same claim changes nothing — which is the only reason
   this batch needs no regenerated table. If a slice needs a *new* claim, the golden is regenerated on
   the parent **with the instrument added and nothing else changed**, and the child must reproduce it.
4. **The three `size == 2 || (size == 3 && opmode == 7)` tests were `IsScriptedAluLong` all along.** They
   had drifted because the predicate was extracted after the handlers were written. When a term exists,
   grep for its mask before writing a new one.

## 5. State of the ticket

`#89`'s *Done* is met: the dispatch is one named hierarchy, no recognition by mask outside
`M68000.Decode.cs`, the golden 65 536 / 65 536 byte for byte against the table dumped on the parent (the
row runs only on this branch — `main` has no `decode-golden` command, so the parent's gate cannot repeat
it; the table is the parent's answer by construction), corpus both columns, folds unmoved, G8 within the
noise floor and under 10 ms. The timing rows are the next campaign's (#154's entries),
not this ticket's. Comment with §3 and §3.1 and close it.

## 6. Reading list

`docs/handoffs/the-st-89-after-the-ledger.md` §2–§4 (the list this batch empties),
`references/decode-golden.md` (the instrument and the two traps),
`research/async-performance-optimization.md` §180 (the dispatcher order),
`design/cpu-scripts.md` §4 (the ledger, and the paragraph this batch added).
