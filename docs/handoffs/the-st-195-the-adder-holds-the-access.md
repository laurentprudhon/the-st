# `the-st` — `#195` the adder holds the access: `AU` becomes the die's `AU`, and `ConsumedAddress` goes

**Numbers** taken 2026-12-09 on `origin/main` = `88b4792` (#87's landing, #72's conformance set and #193's
`WaitForStop` fix in it). Debug, from a worktree root: `decode-golden` 65 536 / 65 536, `--corpus mame`
317 500 / 317 500 state and exact-clock 100.0 % over 127 files, `boot --frames 800` `ab733cbd…`/`4b87d979…`
desktop 786, folds (`--frames 1400`) `5d3389ce…`/`05ff0dc3…` desktop 786 and mono `e0b21e33…`/`dc2c47a1…`
desktop 776, `cpu-surface` 0 divergences, `comment-states.py --check` 0 findings in **14** files (13 before
#72 added `M68000.Conformance.cs`). **Re-take every number below on the tree you branch from; `main` moves
often.**

**Read first**: #195's body; `design/cpu-bottom-up.md`'s C3 entry (the `4 277` and `604` measurements and
the "what the split still owes" paragraph); `docs/handoffs/the-st-87-after-the-address-machine.md` §1, §3 and
§5 (what the declaration mechanism now is, and the six traps it paid); `M68000.ControlStores.cs`'s
`ConsumedAddress`, `FetchPosition`, `BoundaryPosition` and `CopyAuToPc`.

**Branch**: `195-the-adder-holds-the-access`, in its own worktree off `main`:

```bash
git worktree add -b 195-the-adder-holds-the-access /opt/data/the-st-wt/195-the-adder-holds-the-access origin/main
cd /opt/data/the-st-wt/195-the-adder-holds-the-access
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh          # #190: the vendor tree is fetched, not tracked
git status --short                         # empty
```

**Do not work in `/opt/data/the-st`** — it is shared with another session. **Never `git add -A`**; stage the
files you mean, by name.

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/195-the-adder-holds-the-access
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded
dotnet build TheST.sln -c Release               # the shape check runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop 786
$H cpu-surface                                  # 0 divergences
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 14 files
```

Without the `fetch-m68000-microcode.sh` line the checker prints *"run scripts/fetch-m68000-microcode.sh
first"* and exits non-zero — that is #190's change, not a red row.

## 1. What the tree hands you

#87 retired every *other* name for a position; what is left is the one the plan always said would be last —
the adder itself. Measured on `88b4792`:

| the thing | the tree today |
|---|---|
| `_au` | the **consumption** counter, not the die's `AU`: at a boundary it is the next opcode's address, and inside an instruction it advances by two per decode step and per queue pop (`AuPlusTwo()`, 5 call sites; three direct `_au =` writes — the two refills and the reset). The die's `AU` is the **next fetch address**, two or four past it |
| `FetchPosition` | the die's `AU`, **derived** — `_au + 2`, `_au + 4` once a prefetch filled the slot (`_ircValid`), or `_au` itself after a free pop (`_freePop`) or the absolute-long pair's second word (`_queueShort`). 18 references |
| `BoundaryPosition` | `_au + 4`, `_au + 6` on the one 1 230-record `STOP` class — 7 references |
| `ConsumedAddress` | `_au - 2`, the PC-relative base and the consumed position — **18 uses**: 16 in `M68000.Scripts.cs`, 2 in `M68000.Instructions.cs`, 1 definition |
| the odd-PC test | `_au & 1`, two sites (the machine loop's post-closing check, the seam's) |
| `PC`, as a frame counter | **not a register any more** (#87): a fetch state's `m_pc = m_au` is `FrameSavesOnFetch(position)` — **15 call sites** — and the frame reads the declaration |
| the queue's software bookkeeping | `_ircValid` (20 lines), `_queueShort` (12), `_freePop` (8) — all three exist to *correct* the derived position for an `_au` that does not move when a read happens |

**The one thing that is green and is not this ticket's**: the corpus is already at 317 500 on both columns, so
no slice of this ticket can be witnessed by a corpus number *improving* — the witness is that it does not
move, and `--clocks`' `fetch_ptr`/`pc_counter` columns and the fold pair are the discriminating ones.

## 2. The asks, in order, with the witness for each

The shape the plan states: the adder holds the address the access reads, and the *consumed* position becomes
the derived one. Five slices, each small enough that a red record belongs to it:

1. **One read moves the adder.** Take `FetchAsync` — the pop's read, where the read and the advance already
   sit in one method: the read happens at `_au` and `_au += 2` after it, so `FetchPosition` reads `_au` at
   that state instead of `_au + 2`. **Witness**: corpus both columns, and `--clocks`' `fetch_ptr` column
   identical on the clean records (`pc_counter` may move by the two this slice is *about* — say which, and
   quote the count).
2. **The decode step stops stepping.** `Run`'s and `StepAsync`'s `AuPlusTwo()` (5 sites including the atoms'
   own callers) go, with the consumed position derived where it is read. **Witness**: corpus both columns;
   the 604-record class (`ADD.b`, `AND.b`, `BTST`, `CMP.b`, `LEA`, `MOVE.b`, `MOVEM.l`/`.w`, `MOVEtoCCR`,
   `MOVEtoSR`, `OR.b`, `PEA`, `SUB.b`) is the set that says whether the base is where the die has it.
3. **`ConsumedAddress`'s 18 uses.** Each is re-derived per the shape: the PC-relative base is the *consumed*
   position (the 604 measurement says so), a `-(An)` block's own post-decrement is the adder's arithmetic,
   and `LEA`'s and `PEA`'s bases are the shapes' own. **Witness**: corpus both columns, file by file in the
   604-class's order — a scatter is one wrong expression, a constant offset is one wrong constant.
4. **The corrective flags go.** `_freePop` and `_queueShort` exist because a read did not move `_au`;
   with the adder holding the access's address they have nothing to correct. Deleting them is the *proof* of
   the invert, not cleanup. **Witness**: `grep -rn '_freePop\|_queueShort' src/TheST.Machine/Cpu/` empty,
   `FetchPosition`'s body gone, and the corpus unmoved.
5. **The frame declaration is re-read.** With `AU` holding the access, a fetch state's `m_pc = m_au` is the
   bare adder copy the plan describes ("only then is `CopyAuToPc()` the die's statement rather than a
   convenience") — the 4 277-record measurement is the price of doing it *today*. Where the copy becomes
   exact, the declaration goes with it. **Witness**: the corpus, and `--clocks`' `frame_pc` column identical
   on all records that carry a frame (184 867 at #87's landing).

**And one decision, which is the owner's, not the session's**: `#88` (the pins and the bus) is the
campaign's next ticket and this one is the split's last step; whether to take the invert before `#88` or
after it is his call, and the brief for `#88` exists either way
(`docs/handoffs/the-st-88-the-pins-and-the-bus.md`).

## 3. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `decode-golden` 65 536/65 536 ·
`boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786 · folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` (786) and `e0b21e33…`/`dc2c47a1…` (776) · `cpu-surface` PASS ·
`comment-states.py --check` 0 in 14 files · G8 median `parent + 0.3 ms` on the desktop window and never above
**7.00 ms** (`G8_BUDGET`, the owner's word of 2026-12-09), from three interleaved Release pairs at the same
`frame_n` · `scripts/cpu-shape-check.sh <parent>` PASS.

## 4. Traps

1. **The three numbers that bound this ticket are classes of records, not noise.** `4 277` — the bare
   `m_pc = m_au` copy while the adder is the consumption counter; `604` over 13 files — the PC-relative base
   written as the fetch-state register; `15 552`, each by −2 and each a group-0 *read* fault — writing the
   register at `FetchPosition`'s four read sites. A slice that moves one of them has replaced a rule with an
   expression: stop, read the class with `--clocks`, and fix the primitive.
2. **The flags are the ledger of the gap.** `_queueShort` and `_freePop` exist *only* because a read did not
   move the adder. If a slice deletes them and the corpus stays green, the adder now moves where it should;
   if it deletes them and records move, the slice is wrong, not the flags.
3. **A refill's two reads each move `m_pc`, and #87 paid 45 records to learn it.** A bare copy of the adder
   collapses them into one value; the class is `JMP (xxx).l`, one byte of the pushed PC each, because that
   shape builds its base *after* two queue reads (`jmal1`/`jmal2`).
4. **`STOP`'s rollback is a subtraction on the counter, not a value.** The seam rolls `_au` back to `AT` so
   the record's `pc` is the opcode's own address (1 230 records, `BoundaryPosition` reads +6 there). With the
   fetch address in the adder the rollback is a different arithmetic and those records are its witness.
5. **The seam writes both ends of the pipeline.** `SingleStep.Load` sets `_at = state.Pc` and `_au = state.Pc`,
   and `Capture` returns `_au` as the record's `pc` — a corpus `pc` is where the next word is *fetched*
   (§1.4). If the invert changes which cell the seam puts `Pc` in, every record of every file reads two low,
   and the failure looks like a decode bug in the first instruction of each file.
6. **G8 is a delta, and a campaign-wide one is not measurable** (#140 moved the desktop frame from 602 to
   786): quote the delta's median and the parent's own absolute, poll `pgrep -f
   'bin/.*net11.0/validation-harness'` until no foreign harness is running, and read a sign flip as "under
   the instrument's floor" (#176).
7. **The comments pass is a live obligation.** Every state this ticket rewrites carries its microcode line
   above it (`comment-states.py --check` reads 0 in 14 files today), and a comment transcribed from memory
   lies: paste it from `scripts/microcode-walk.py --op <opcode>`.

## 5. Reading list

- #195's body (the three measurements, in the filing session's own words); #87's after-record §1, §3, §5.
- `design/cpu-bottom-up.md`'s C3 entry — the `4 277` and `604` paragraphs, and "what the split still owes".
- `design/cpu-silicon.md` §1 (`M68000.Address.cs`'s row: the adder as two halves, the constants ROM, the
  named transfers), §3 (`_au`'s and `_at`'s rows), §5 (what the corpus cannot see).
- `M68000.ControlStores.cs`: `ConsumedAddress`, `FetchPosition`, `BoundaryPosition`, `CopyAuToPc`,
  `BeginFetchState`, `FrameSavesOnFetch`, and the 604-record note beside `ConsumedAddress`.
- `M68000.cs`'s `FetchAsync`/`ReadProgramAsync`/`ReadQueueWordAsync`/`TrailingFetchAsync` (the four read
  paths, and now the four places a position is not written), `RefillAsync`/`RefillFromAsync`, `Run`'s decode
  step.
- `the-st-68000-core`'s `references/prefetch-read-placement.md` and `references/silicon-shape.md` §7;
  `references/comments-pass.md` for the format a rewritten state's comment takes.
