# Session brief — the book after Part 4C (4.7–4.8), and what Part 5 inherits

Written 2026-11-29, after Part 4C shipped at `b6a5b0d`. Read it with `docs/handoffs/documentation-phase.md` §3 and the
skill `the-st-research-studies` (`references/book-chapter.md`) open; this brief carries only what changed.

## State

- Repo `/opt/data/the-st` (shared tree) at **`b6a5b0d`** = `origin/main`, `git status --short` empty. Work in a
  worktree (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`).
- Book: **27 of 44 chapters written**, gate green (`scripts/verify-book.sh` → "the book is green", 27/27, five
  fixtures still failing for their own reason). **Part 4 is complete** (4.1–4.8).
- Part 4C shipped: `book/part-4/4.7-what-we-do-not-know.md` (304), `4.8-the-code.md` (249); audits in
  `book/.audit/part-4/` (64 rows: 42 found, 15 overstated, 4 wrong source, 3 not found — none outstanding). No figures.
- #113 CLOSED (resolution comment `7253272252`). Notes posted on #116 (Appendix B) and #114 (Part 5A).

## What this part changed outside its two chapters, and must not be undone

- **The register gained two rows and a word.** `design/emulator-limitations.md`: **G10** (`open`, the slot grid's
  phase against `DE`'s edge — `research/memory-bus-slots.md` §2 item 1) and **G11** (`read`, the sync block's compare
  constants, `VSYNC` at 508/510, and the split of the 113 blanked lines — `gstmcu` §5.3). They exist because
  3.2 §5–§6 already printed `unknown` for both and no row carried them. **§10 now counts 32 open (2/7/3/6/2/8/3/1)
  and six `read`**, dated. The state table gained **`derived`** (P4 was using it unwritten); 4.4 §1's sentence and
  `GLOSSARY.md` gained it in the same commit.
- **The gate gained check 7, `register-copy`** (`scripts/check-book-sources.py`): a chapter with a `row` table whose
  cells are register ids must carry exactly the register's non-settled rows, each in the table its state names.
  Negative-tested three ways (a dropped row, a moved row, a settled row) on a copy of 4.7. It skips a `row` column
  of *drawing* rows — 3.3's timing figure — and that skip is the check's one heuristic.
- **`GLOSSARY.md`** gained **Unknown** and **Register row** (with `_Avoid_` lines); `book/README.md`'s reading path
  now names 4.8.

## The rulings that now decide arguments (owner, 2026-11-29, "ok go")

1. **4.7 prints every non-settled row**, id kept: `open` (32) in eight part tables, `unmeasurable` (8) apart, and the
   tasks (6 `read`, 3 `ours`, 1 `derived`) in a third table. The section names the state; **no table in 4.7 carries a
   `state` column**, and the register's words never share one with the model's four (4.4 §1's).
2. **The register is the source.** 4.7 restates it; the gate compares the two in both directions; Appendix B renders
   from the register (#116), not from 4.7's prose.
3. **No chip excerpts in 4.8** — `path:member` coordinates, the file map, and one worked walk (the palette:
   `SystemControlUnit.cs:660` → `Video.cs:173` → `design/video.md` §4 → 2.5 §5).
4. **`unknown` is 4.7's** claim label and is not a model state; every `unknown` the book prints resolves to a row.

## Next ticket — #114, Part 5A: `5.1`–`5.4` (the 68000 as a programming manual)

- Sources: `research/m68000-silicon-implementation.md` §5.2, §6–§11 (its **§12** is the unknowns), the vendor
  user's manual, `design/cpu-core.md`, `design/cpu-silicon.md`, `design/cpu-scripts.md`, `tests/680x0/README.md` (`CONFORMANCE.md` does not exist — corrected 2026-11-29, in the
chapters' own commit).
- 4.8's §2 table already names the ten-file split and the chapter each block belongs to; 5.x cites it rather than
  re-describing `Cpu/*.cs`.
- **The corpus is closed** at 317 500/317 500 and `cpu-tests` is run by hand: `scripts/validate.sh` runs
  `cpu-surface` and never the corpus.

## The open items, in the order they will bite

1. **#116's Appendix B** — the register is its source; the check is ready and header-triggered; B must not carry a
   `state` column of register words (`model-table` would read it as a model table).
2. **#130's eleven chip-level gaps** are still `declared: code to follow` in 4.5/4.6, and #125/#127 own the disk's.
   Nothing in 4.7 moves them: a code gap is not a row.
3. **The register's 32 open rows** cannot be closed in this tree. G10 and G11 have no probe run against them.
4. **4.8's `path:line` coordinates rot**: `src/` is on the gate's external list, so a moved member breaks a
   coordinate silently. Re-extract them (`grep -oE '`[A-Za-z/]+\.cs:[0-9]+`'` over the chapter, then check each line
   names the member) whenever a chip or the core moves.

## Commands

```sh
python3 scripts/generate-book-manifest.py     # before the gate, not after
scripts/verify-book.sh                        # whole book: manifest, seven checks, five fixtures
scripts/verify-book.sh book/part-5/5.1-*.md   # one chapter (does not prove the manifest)
```

Push under the rebase loop (`git push origin HEAD:main`, `git fetch && GIT_EDITOR=true git rebase origin/main`), then
fast-forward the shared tree and assert `git rev-parse HEAD origin/main` prints one sha.

## Traps

- **A chapter copies the register, so it goes red when the register moves** — that is the point of check 7. The fix
  is never to delete the row from the chapter: settle it in the register, or move it to the table its state names.
- **A plan's own row can be the defect.** This session's §3 split (a bound or an observable) could not hold A11 or
  S10; the second read forced a fourth kind. Open the rows, not the plan's taxonomy.
- **The 68000 study's unknowns are §12**, and its code comparison is `design/cpu-silicon-todo.md`; §7 is the
  instruction word to microcode script, which is 5.3's subject.
- **`validate.sh` does not run the corpus.** `cpu-surface` is a gate row (ADR 0015 §1's surface); `cpu-tests` is not.
- **The second read is not optional**: one reader per chapter, one row per paragraph, the file frozen while it runs,
  the source's own words in every non-`found` note. `templates/second-reader-brief.md` is the brief.

## First three moves

1. Read this brief, #113's resolution comment, #114's body and the note on it, then 4.8 §2 (the ten-file split) and
   `design/cpu-silicon.md` §1 (the floorplan, block by block).
2. Read the 68000 study §5.2, §6–§11 and its §12, and the corpus's `README.md`/`LENGTH.md`/`FINDINGS.md`
   (`CONFORMANCE.md` was a wrong name: corrected 2026-11-29); then mine 5.1–5.4's chapter
   rows from the brief's §3 against what those sources carry.
3. Post the plan as **one** comment on #114, with the splits (4.3's code rule, 4.8's map, 5.5's bus cycles, ADR 0015's
   surface) and the three or four questions — and wait. Nothing is written on an unvalidated plan.