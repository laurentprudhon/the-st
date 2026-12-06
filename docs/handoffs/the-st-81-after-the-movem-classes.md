# the-st — `#81` after the MOVEM classes: one predicate, 212 words, one exclusion retired

**Repo**: branch `81-movem`, worktree `/opt/data/the-st-wt/154-illegal` (the `#154` worktree, re-branched
off `main` `5ffa77f` — the branch `154-illegal` and `main` are the same commit, so the tree is today's).
**Tree**: 65 536 / 65 536 golden, 317 500 / 317 500 MAME, 60 167 / 60 167 vectors, census 0 / 0 —
measured before the first line and after every slice.
**Gate**: `runs/20261206T104846Z` — every row green, **G8 6.30 ms of the 6.66 budget** at n 936.

**Next ticket**: the map's lettered route (`#82`) names **`#90`, the sequencer**, the next season's
work; the only small thing this session leaves is **`#172`** (the dissection bench, below). The owner
picks.

## 1. What landed, by slice, with the diff it was allowed

Two slices, in the order the brief asked for: a pure re-expression first (the machine's behaviour does
not move, so a 28-line diff proves the wiring), then the behaviour change.

| commit | slice | words | what moved |
|---|---|---|---|
| `cf6e688` | 1 — the store direction's class list as a term | **28** | `Movem/script:movem/-` → `Illegal/trap:ioc/IOC` for `0x4898`–`0x489F`, `0x48B8`–`0x48BF`, `0x48D8`–`0x48DF`, `0x48F8`–`0x48FF` — the words row 81 already trapped inside the script |
| `650aa00` | 2 — the load direction's term **with the `1s` bit** | **184** | `0x4C00`–`0x4CFF`: 128 bit-7-clear words (72 of which ran a walk) + 56 class-invalid bit-7-set words |
| `ea27bcb` | the instrument | — | `DecodeVectorsCommand.OwnedElsewhere` and its line's second clause deleted; the row reads **60 167 / 60 167** |
| `09b5589` | the two scripts' arms and `Vector`'s note | — | say they are unreachable now, and why they stay |
| `c614cb8` | the shape check's blessed pair | — | the constants catch up with the owner's 2026-12-06 bless (`abaa6970… / 781ad6cc…`) |
| `4b1540d` | FINDINGS row 93 | — | the two holes, the one predicate, the five numbers |

The fix is **one predicate and two call sites**: `MovemEaEncoded` is now the arm's whole set — the two
directions' class lists (unchanged) **and** the encoding's `1s` bit — and `EnterSinglePurpose`'s `case
0x8` store arm and `case 0xC` load arm both return

```csharp
Make(opcode, MovemEaEncoded(opcode) ? Family.Movem : Family.Illegal, MovemSize(opcode));
```

Nothing else changed. `Decode.Ioc` is `A1`'s family, so the dispatch's own `trap:ioc` branch (#154)
takes vector 4 **at the decode** and the scripts' `EnterExceptionAsync` arms become unreachable; they
stay as the record of what the part refuses (`state_illegal_df`'s terms), and both comments now say so.
`IsScriptedMovem` / `IsScriptedMovemStore` are untouched: the dispatch still claims the block by mask,
a *superset* of the legal words (the illegal ones never arrive). `MovemSize` is passed on both arms, so
an illegal long form still decodes with size 2 (#154's NBCD lesson).

## 2. The split, re-derived (the brief's table had one row wrong)

From the golden + the listing, all 212 named-but-unclaimed words, by direction and by the two
different defects:

| bucket | per size | both | what the machine did before |
|---|---|---|---|
| store, class-invalid: mode 3 (8) + mode 7 regs 2–7 (6) | 14 | **28** | trapped in `MovemStoreAsync`'s class test |
| load, bit 7 clear **and** class-invalid: mode 0, 1, 4 (8 each) + 7:4–7 (4) | 28 | **56** | trapped in `MovemLoadAsync`'s class test |
| load, bit 7 clear, **class legal**: mode 2, 3, 5, 6 (8 each) + 7:0–3 (4) | 36 | **72** | **ran a register-list walk and wrote memory** |
| load, bit 7 set, class-invalid: mode 0, 1, 4 + 7:4–7 | 28 | **56** | trapped in `MovemLoadAsync`'s class test |
| **total** | | **212** | 140 trapped in-script, 72 ran |

So the brief's §1 row *"load .w/.l 184 — the machine today: traps in `MovemLoadAsync`'s class test"* is
an overstatement of 72: the 184 is 112 that trapped (56 + 56) plus the **72 that ran**. §1's prose was
right ("140 of the 212 already raise vector 4 … and 72 do not"), the table's column was not — re-derive
the split, do not retype it.

The legal family that stays `Movem` is **140 words**: store 34 a size (`mode 2, 4, 5, 6` 8 each, mode 7
regs 0–1), load 36 a size (`mode 2, 3, 5, 6`, mode 7 regs 0–3). Those are the words `decode-vectors`
had been skipping as "the family".

## 3. Each witness, before and after

| witness | before | after |
|---|---|---|
| `decode-golden` | 65 536 / 65 536, `Illegal` 19 509 | **65 536 / 65 536, `Illegal` 19 721** (+212), every other line unmoved; slice diffs 28 and 184, exactly the sizes predicted |
| the census (`scripts/decode-illegal-census.py`) | map 212 / listing 212, queue `Movem 212` | **map 0 / listing 0, 0 the reverse, empty queue** — the first clean reading since `#89` |
| `decode-vectors` | 59 815 / 59 815 (352 counted apart) | **60 167 / 60 167** (5 369 a runtime decision) — the exclusion gone |
| `cpu-tests --corpus mame` | 317 500 / 317 500 | **317 500 / 317 500**, state **and** exact-clock, 127 files |
| `cpu-tests --corpus clk --dir tests/680x0/full` | 863 265 / 1 000 060 | **863 265 / 1 000 060**, per-file table **byte-identical** to `3f99554`'s (`--out` both sides, `diff`) |
| `cpu-surface` / `--families` | 0 divergences / 303 606 | **0 / 303 606** |
| the boot pair (`boot --frames 1400`, Debug) | `abaa6970…` / `781ad6cc…` | **byte-identical** — `abaa6970…` / `781ad6cc…`, desktop 787, 6 203 508 instructions, 6 799 exceptions, 14 730 751 bus cycles, 39 077.2 pops a frame |
| `scripts/validate.sh` | PASS | **PASS**, every row, G8 6.30 ms (budget 6.66, 6.57 on the desktop), n 936 |
| `scripts/cpu-shape-check.sh 5ffa77f` | — | corpus ok · folds ok · **G8 median −0.02 ms** (parent 6.45/5.86/5.85 vs child 6.24/6.03/6.31 over the run; desktop window 6.74/6.15/6.18 vs 6.50/6.13/6.82, 149 frames a side, pops 39 077.2 both) · interface **FAIL for a pre-existing reason, `#172`** |

**The boot pair is the ticket's sharpest witness and it was the predicted one.** EmuTOS runs no `MOVEM`
of this class in 1 400 frames, so `run.digest` and `run.stream` do not move — which means the 72
bit-7-clear words are **not** in the boot's instruction stream. If the pair had moved, the finding would
have been "the boot ran one of the 72 and the walk was changing memory"; it did not.

**G8 is parity, not a win**: the change adds no per-instruction work (two comparisons inside a group the
dispatch already reaches), and the median of three alternating pairs is −0.02 ms with the pairs at
−0.24 / −0.02 / +0.64.

## 4. What this session found beside the ticket

1. **`scripts/cpu-shape-check.sh`'s blessed pair was one bless stale** (`0eb8eb6f… / 39b7a60b…`,
   `main`'s pre-merge value, against the owner's 2026-12-06 bless of `abaa6970… / 781ad6cc…`). Its
   header says a re-bless edits those constants and nothing else; the bless had happened and the
   constants had not. Now updated (`c614cb8`), with the movement named in the comment.
2. **`#172` (already on the tracker, and the reason this session's shape check ends FAIL)**: the
   `tools/cpu-dissection` bench has not built since `#168`. Two layers — `SimTask.cs` and `BusGrant.cs`
   are not in its linked file list (918 × `CS0246`), and with them added the CPU's `WaitFor(… 9 args)` /
   `WaitUntil(…)` have no counterpart in the bench's own `Engine.cs` (~450 × `CS1501`/`CS0103`). The
   repair is a seam decision, not a csproj edit. Commented on `#172` with the evidence; the duplicate
   this session filed first (`#174`) is closed pointing there.

## 5. Risks the brief named, and what they measured

- **`MovemSize` on the `Illegal` arm** — passed through on both arms; a `MOVEM.L` class-invalid word
  still decodes size 2. The golden cannot see it (no size column); `decode-vectors` exercises the size
  only through the vector, so this rests on the code review plus #154's NBCD precedent.
- **`IsScriptedMovemStore` stays** — untouched, and the 28 store words it still claims are now claimed
  and answered `Illegal`: the dispatch's `Claim("script:movem")` is unreachable for them because
  `Decode.Ioc` interrupts first. `EXT.W` keeps its own `(op & 0x0038) >= 0x10` guard.
- **`Line4Async`'s `case 0xC` gets no term** — it did not; the class lives in the decode's `A1`, one
  table, as `#89`'s rule requires.
- **A MOVEM fault frame** — the 212 now fault at the decode with `_opcodeAddress` as the saved PC and no
  extension word read, which is what row 81's in-script arms already produced; the boot pair (any
  record of those words) is unmoved, so nothing visible changed.

## 6. The bar to reproduce (this tree, 2026-12-06)

`decode-golden` 65 536/65 536 (`Illegal` 19 721) · `decode-vectors` **60 167 / 60 167** (5 369 runtime,
nothing counted apart) · census **map 0 / listing 0**, empty queue · MAME 317 500 / 317 500 state
**and** exact-clock, 127 files · CLK 863 265 / 1 000 060, per-file table identical to `3f99554` ·
`cpu-surface` 0 divergences, `--families` 303 606/303 606 · folds **byte-identical**: `run.digest`
`abaa6970…`, `run.stream` `781ad6cc…`, desktop 787, 39 077.2 pops a frame, 6 203 508 instructions ·
gate `runs/20261206T104846Z` — every row green (G8 6.30 of 6.66 at n 936) · shape check
`runs/20261206T110402Z` — corpus/folds/G8 green, G8 median −0.02 ms, interface red on `#172`.

## 7. Traps

1. **`Vector`'s arms are now documentation.** Every family `#154`/`#81` closed answers `Illegal` at
   `A1`, so no script raises a vector for a legal family. Do not "fix" the arms by deleting them: they
   are the ROM's own refusal, and a `Vector` that disagreed with `A1` is a defect the golden cannot see.
2. **The `1s` bit is not a class.** Any future `MOVEM`-shaped family (the sequencer's work touches none)
   that tests classes must test the encoding too, or `0x4C00`–`0x4C7F` is legal again.
3. **The census is the instrument and it is now silent** — 0 / 0 on both tables. That is not "nothing
   left in the decode": the two tables agree because the listing is the transcription source. A new
   family's term list must still be derived from `m68000.lst`, never from the manual.
4. **The shape check's interface row is red on `main`** (`#172`, pre-existing). Do not read a `FAIL`
   from `cpu-shape-check.sh` as this tree's; read the four verdict lines, and the third one (G8) is the
   one that grades the machine's speed.
5. **The worktree is shared.** `/opt/data/the-st-wt/154-illegal` now carries branch `81-movem`; the
   `tests/680x0/mame` and `tests/680x0/full` symlinks and `research/vendor/` are still the main
   checkout's, git-ignored — do not commit them.

## 8. Reading list

`#81`'s own body (the machine half, landed 2026-12-05) and this session's closing comment · FINDINGS row
93 (the two holes, the numbers) and row 92 (the class `#154` closed and what it left) · `#154`'s record
`docs/handoffs/the-st-154-after-the-legal-ea.md` §2–§3 (the four class sets, the dispatch branch, the
witness) · the skill's `references/decode-golden.md` ("The illegal-class batch", "the bank's vector
output") · `research/vendor/m68000/m68000.lst`'s 28 `movem` terms · `#90` (the sequencer — the map's
lettered route, the next season) · `#172` (the dissection bench).
