# Session brief — the book after Part 4B (4.4–4.6), and what 4C inherits

Written 2026-11-29, after Part 4B closed at `3dab91b`. Read it with `docs/handoffs/documentation-phase.md` §3 and the
skill `the-st-research-studies` (`references/book-chapter.md`) open; this brief carries only what changed.

## State

- Repo `/opt/data/the-st` (shared tree) fast-forwarded to **`3dab91b`** = `origin/main`, `git status --short` empty.
- Book: **25 of 44 chapters written**, gate green (`scripts/verify-book.sh` → "the book is green", 25/25, five
  fixtures failing as they should).
- Part 4B shipped: `book/part-4/4.4-what-is-not-modelled.md` (203), `4.5-the-customs-modelled.md` (211),
  `4.6-the-peripherals-modelled.md` (235); audits in `book/.audit/part-4/` (85 rows: 40 found, 36 overstated, 4 wrong
  source, 5 not found — none outstanding). No figures: these are lookup chapters and 4.1's plate already carries the
  map.
- #112 CLOSED, resolution comment `7252867695`. #130 opened for the eleven chip-level gaps the chapters print
  (`wayfinder:task`). A note is on #113 (the next ticket) with what its session must not redo.

## The rulings that now decide arguments (owner, 2026-11-29)

1. **The four model states, defined once in 4.4 §1**: `modelled` / `approximated` / `stubbed` / `not modelled`; a
   state describes its **row's subject** (a part in a chapter's top table, a claim in a section's table). The
   register's vocabulary (`documented`, `measured-elsewhere`, `read`, `ours`, `open`, `unmeasurable`) is a second,
   separate thing and gets its own column.
2. **`declared` has five values**: `scope`, `code to follow` (a placeholder — the record is settled and only the code
   is missing), `by ruling`, `record open (row)` (the record is silent; the model's choice is named and the state stays
   `modelled`), `—`.
3. **The chapters state the machine as the research has it**; the `state` column says how much of that machine the
   model has. A row whose code has not arrived is `not modelled` + `declared: code to follow`, never a report on the
   code's current shape — so finishing a chip edits a cell, not the prose.
4. **No code pasted in 4.4–4.6 yet** (the chips are still moving); the excerpts arrive as a later revision. 4.3 shows
   what a chip *is* in C#; 4.8 is the file map. 4.4 keeps `Stubs.cs`'s contract, because there the subject is the
   model's contract.
5. **The gate has a `model-table` check**: any table whose header carries `state` and either `register row` or
   `declared` — every state cell from the four words, every `code` cell a file that exists (bare names resolve under
   `src/TheST.Machine/Chips/`), every id in `register row` present in `design/emulator-limitations.md`. Fixture
   `scripts/tests/fixtures/bad-model-table.md` must fail.

## What changed outside the chapters, and must not be undone

- `book/README.md`: the "Part 4.4 names the register row" sentence now says a code gap names a ticket; the reading
  path names 4.4–4.6 as the state and 4.7 as the register; "six checks per chapter".
- `design/emulator-limitations.md` §10: the count paragraph now prints **31** open rows (2 blitter, 6 GSTMCU, 3
  Shifter, 6 DMA, 2 machine-level, 8 drive and medium, 3 IKBD, 1 68000) with a dated correction, K4 added to the
  closing list, and **S8 moved under §6** with its id kept. The tables hold the same numbers — if a later edit
  changes one, recompute the sentence.
- `GLOSSARY.md`: **Stub** and **Model state**, each with an `_Avoid_` line.

## The gaps, and where they are

`#130` lists eleven chip-level ones with the row each closes: fine scroll (dropped writes + the 21st group), the mode
and its three screens, the `GPIP` port-to-channel map, Timer A, the MFP's even byte, the video counter's readback, the
palette's byte duplication, the palette's rotation, the 84 blanked border rows, the PSG's select/pull-ups, the pen's
`$FF9220`/`22` (which fault). Rows 12–13 of that ticket are the disk's and already owned by #125/#127.

The three most likely to be met by a user, in order: **the video counter poll** (a beam-sync demo gets `$FF`), **the
palette's byte write** (a one-step fade is a different colour), **the palette's rotation** (`$0777` is not 0/7/7).

## Next ticket — #113, Part 4C: `4.7-what-we-do-not-know.md` and `4.8-the-code.md`

- **4.7** is the register for a reader: the 31 open rows, what each changes, the one experiment that would close it.
  It owns `unknown`. It must not redefine the four states and must not re-argue a claim 4.5/4.6 state — point at the
  row.
- **4.8** is the file map, the instruments, the harness and how to find the code for a behaviour. 4.5/4.6 name a file
  in a `code` cell precisely so 4.8 can explain it.

## Commands and traps

- Work in a worktree (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`); the shared tree is typed in by
  other sessions. Push under the rebase loop; then `git merge --ff-only origin/main` there and assert
  `git rev-parse HEAD origin/main` prints one sha.
- `scripts/verify-book.sh` (whole book) after `python3 scripts/generate-book-manifest.py`; a per-chapter run does not
  prove the manifest or the table check.
- **The gate now resolves `src/`** for the model tables only; a `src/…` path cited anywhere else is still listed and
  never resolved — check it yourself.
- The second read is not optional: one reader per chapter, one row per paragraph, the source's words in every
  non-`found` note, the file **frozen while the reader runs**. `templates/second-reader-brief.md` is the brief.
- Two reader findings of this part are worth carrying: **a plan's own wording can be the defect** (the address bytes,
  the owner equation) — open the design file's section, not the plan's row; and **a chapter can be missing the shape
  its ticket asked for** (both chapters lacked their top table until a reader said so) — count the tables against the
  definition of done before dispatching.

## First three moves

1. Read #113's body, the note comment on it, and this brief; then the register end to end (§1–§10) — 4.7 prints it.
2. Mine Parts 2–4 for every `unknown` already in print (`grep -rn 'unknown' book/`) so 4.7 neither repeats nor
   contradicts; then post the plan as one comment on #113, with the splits (4.4 §1's states, 4.5/4.6's rows, 4.3's
   code rule) and the decision of whether 4.8 pastes code.
3. Only after the plan is validated: 4.7 first (it fixes the `unknown` vocabulary), then 4.8, then the audits and the
   gate exactly as Part 4B did.