# Handoff — the book after the appendices

**State: 34 of 44 chapters and all four appendices written, gate green at `ec20d07`** (38 files: 34 chapters + A–D;
six fixtures failing as they should). Part 5 closed in #115; #116 shipped the appendices, the archive move and the
redirect sweep. Working tree `/opt/data/the-st` is on `main`; if another session is in it, take a worktree
(`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`).

**Next: #118 and #119 — Part 6, TOS — then #117.** Corrected 2026-11-30, the day this was written: the line above
said #117 next, and that is wrong. The brief's blocking order (§11: `#116 → #117 verification (needs #113, #115,
#119)`) and its closing sentence ("#117 is last and is the phase's own audit") both put Part 6 first; only the
ticket table's row for #117 omitted #119. #117's deliverables are what settle it: one row per chapter of the *book*,
the phase's DoD walked item by item, and the map closed — none of which can be true with ten chapters unwritten. So
Part 6 lands first, and #117 re-reads 44 chapters and regenerates D (whose index stops at the 34 written today).

The ticket-level brief for that first session is `docs/handoffs/book-part-6a.md` — what #116 changed under Part 6,
the two-tree rule, and the owner's open decisions.

Every ticket repeats the brief's §0: post the plan as a comment and wait for the owner's go before writing.

## What #116 shipped, in four commits

1. **`4f6f906` the archive move.** 33 epoch-1 documents into `research/archive/` (flattened into `hardware/` and
   `software/`), each with a dated `Superseded` header naming its chapter; `atari-st-hardware/docs/downloads/` stayed,
   indexed by `research/archive/hardware/README.md`; `research/README.md` is new (directories, the move's from→to
   record, and the 31 studies with the chapters that cite each, computed from the chapters' own source lines). The
   sweep: 72 references to 29 old paths in 24 files. **The only old paths left in the tree are the five rows of the
   record in `research/README.md` §2**, which is the stated exception — grep for the three tree names and expect
   exactly those five lines.
2. **`abfbdba` A, B, D and the generator.** `book/tools/render-appendices.py` renders the three mechanical appendices
   from the tree; check 8 `appendix-render` compares a file to a fresh render and is also a stage in
   `verify-book.sh`; the sixth fixture (`scripts/tests/fixtures/appendix/A-pin-tables.md`) proves it fires.
   `research/ledger.json` is the campaign's citation ledger committed as a snapshot — it lived only in the agent's
   cache, which would have made D unrenderable anywhere else.
3. **`586b23b` the citation ids reconciled.** Three studies printed a trailing slash the ledger does not; and
   `research/68000-silicon/nomenclature.md` had numbered its own list 3–31 over URLs the campaign already held, so it
   is renumbered onto the ledger's ids (75–103, 54 body references) and its duplicated `## Sources` heading removed.
   A scan of every `[id] url — title` line in `research/` and `book/` against the ledger returns zero mismatches.
4. **`4420c54` and `ec20d07` the second read, applied.** Two delegated readers: C's 59 entries against the chapters
   they cite, and the written prose of A, B, D (their tables are compared by checks 7 and 8). 32 of 90 rows were not
   `found`; the substantive defects were in C (a group is 16/32/64 pixels, the palette is 12 bits four per channel,
   fourteen addressing modes are twelve plus quick-immediate and implied, an exception frame is none/seven/three), in
   A's tag vocabulary (four tags, `D` had been missing), in B's §3 (it named two `open` rows as examples of
   `unmeasurable`), and in D's scope claims. The audits are `book/.audit/appendix/*.md`.

## The rulings that now decide arguments (owner, 2026-11-30)

1. **`GLOSSARY.md` is the project's document and is not the book's.** The two are different documents for different
   readers; neither is the other's stub. C is written for the reader, 59 entries, each naming the chapter that uses
   the word in full. DoD 5 and the brief's C row carry dated corrections; `GLOSSARY.md` is untouched.
2. **The ids are reconciled in the studies**, the ledger being the authority — and the ledger is now in the tree
   (`research/ledger.json`), so a later session adds entries there and in the shared copy.
3. **C's coverage is "everything a reader meets"** — the machine's terms, the model's, and the book's own.
4. **#116 done before Part 6**; #106 stays open with its two residues (the 1.1 placeholder photograph and the
   host-input ADR behind 1.5's "provisional" stamp).

## Open, in the order it will bite

- **#139** — 5.3's "state" is a microword (two clocks) and 5.5's is half a clock; 5.3's phase is 62.5 ns and 3.1's
  31.25. 5.3 is the chapter that moves; the owner must rule. C's *Micro-state* entry follows 5.3, so it moves too.
- **#138** — the short frame's physical write order (code `PCL`, `PCH`, `SR`; die and 5.4 §3 `PCL`, `SR`, `PCH`). The
  harness does not gate `transactions`.
- **#130** — the eleven chip-level gaps printed as `declared: code to follow` in 4.5/4.6.
- **Two reading questions** now in `design/board-inventory.md` §6 items 17–18: `U401` pin 34 `FCLK` is `in` in the
  table and `out` in the correction; pin 73 is `names illegible` against `LOWP, and unused`. One crop each.
- **`research/68000-silicon/nomenclature.md` is at 24 % coverage** against the research gate's 30 % (it was before
  #116; its ids are now correct). A study edit of its own, not a chapter's.
- **C has been read once.** One second read is the protocol's minimum; a second reader on C would be worth its cost
  if a term is ever disputed.
- **A is 653 lines** — the 150–600 guide is for prose chapters; A is 326 pin rows plus the inventory's notes.

## Gate

```sh
cd /opt/data/the-st && python3 scripts/generate-book-manifest.py && scripts/verify-book.sh
```

must print *the book is green* over 38 files, the six fixtures each failing for their own reason, and
`== appendices ==` printing the three generated files as current. A worktree needs `research/vendor/m68000/` copied
from the shared tree (git-ignored) or 5.3 reads red for a missing listing, and the gate corpus is not needed for the
book's checks.

## Traps

- **The appendices are generated. Edit the source, not the file** — `book/tools/render-appendices.py` rewrites A, B and
  D, and check 8 fails a hand edit. C is the exception: it is written prose.
- **A register cell may escape a pipe inside backticks** (`\|`), and a splitter that ignores the escape truncates the
  row mid-clause. The generator's `cells()` handles it; any new parser of the register must too.
- **The inventory's section notes are older than its tables and its corrections.** A prints all three and §1 states
  that a correction outranks a row it disagrees with. Do not "fix" a row to match a note.
- **`research/ledger.json` is a snapshot.** The working copy is shared across the project's devices; an id added there
  must be copied here, or D's §2 is behind and nothing fails.
- **The move's record is the only place old paths may print.** `research/README.md` §2. Sweeping it "clean" would delete
  the from→to mapping the archive exists to explain.
- **Second readers: one per file, frozen, sources named, non-`found` rows quoting the source's words.** Both readers
  this session found defects in the *pictures of the vocabulary* — a count, a width, an enumeration — not in the new
  prose; expect the same shape in #117's sampling.

## First three moves

1. Read this brief, #116's resolution comment, the four `book/.audit/appendix/*.md` and #117's body.
2. Read `scripts/verify-book.sh` and `book/tools/render-appendices.py`, then run the gate from a fresh worktree with
   the vendored microcode copied in.
3. Post #117's plan (the sampling rule, the re-check of the sweep, the shape of `documentation-audit.md`) as one
   comment and wait.
