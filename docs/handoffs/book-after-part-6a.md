# The book, after Part 6A — the handoff

**State at `b6d4fc8`** (2026-11-30). 37 of 44 chapters written, four appendices, gate green at 41/41 files with six
fixtures failing as they should. Part 6A (`#118`) closed: 6.1, 6.2, 6.3 written and audited.

## What exists now

- `book/part-6/6.1-tos-as-a-product.md` — the image as an artefact: header field by field, five layers, four traps, the
  shared state, the version (`$0162`), EmuTOS.
- `book/part-6/6.2-the-trap-interface.md` — the handler pair, the frame, the walk, the save area, three conventions,
  three worked calls.
- `book/part-6/6.3-the-boot-in-code.md` — the startup module in order, ending at the two `Pexec`s.
- `book/.audit/part-6/*.md` — three second reads, 87 rows, four `not found`, all fixed.

## The next ticket: `#119` — Part 6B (6.4–6.10)

Its brief is `docs/handoffs/book-part-6a.md` (it covers both halves). Its body's source paths are stale — repair them
against the real tree before the plan (`docs/handoffs/documentation-phase.md` §7 did the same pass for Part 5).

What 6.4–6.10 must not redo: the header, the layers, the trap numbers, the frame, the walk, and the boot order are
6.1–6.3's. 6.10 is the part's reason for existing — the bridge table, service → register → Part 2/3 chapter → Part 4
section — and it needs every remaining chapter's facts before it can be written, so it is planned **last** in Part 6B
even if its row sits first in the brief.

## Rulings that decide arguments now

1. **Vocabulary (#139)**: state = half a clock period, phase names its clock, bus cycle = 8 states = 4 clock periods,
   microword = one row of an instruction's script.
2. **Part 6's extra rule**: a claim about an implementation says which tree — TOS 1.62 by `file:line` in `th-otto/tos1x`
   at `7c6680d96642220710bddca825817d29ba86cdab` (cloned read-only to `cache/scratch/tos1x`, never vendored), cited
   **bare** (`bios/startup.S:1399`); EmuTOS by `src/…` or `roms/emutos-1.4/…`, never presented as Atari's.
3. **The four 6A rulings**: 6.1 keeps its version paragraph; 6.2 keeps three worked calls; the AUTO folder stays in 6.3;
   6.2 gives the GEM dispatcher's shape only.

## Open items, in the order they will bite

1. **The reset fetch** — whether the STE presents the ROM at addresses 0 and 4. 6.3 §1 declares the gap; it is a `read`
   candidate for `design/emulator-limitations.md` with one probe (the hardware notes, or an emulator's reset path).
2. **6.2's cleanup asymmetry** — `Pexec` cleans 16→14, `Setexc` 8→8. The chapter prints both and no rule; if a later
   chapter needs a rule, the ROM's own entry code is the place to settle it (`bios/startup.S:1413-1462`).
3. **`#106`'s host-input ADR** — still after Part 6, before `#117`.
4. **`#117`** last: 44 chapters, the register's completeness, the sweep.

## Commands, traps

```sh
scripts/verify-book.sh                         # 41/41, six fixtures must fail
python3 scripts/generate-book-manifest.py      # after adding a chapter
python3 book/tools/render-appendices.py        # after ANY new citation — D indexes files
```

- The three chapters are **hand-wrapped**, so an exact-string edit fails: match on whitespace, read the file first.
- `contrl[0]`-style subscripts in prose are read as citation numbers by the gate — write "the control array's first
  word".
- `fetch-figure.py` records the rendition's real size and fetches the URL the API names (Commons refuses widths off its
  list).

## First three moves for the next session

1. Post `#119`'s plan as one comment (the brief, its own rows, 6.4–6.10 in reading order, 6.10 last), with its questions.
2. Read `book/part-6/6.1`–`6.3` before planning 6.4: the splits depend on what they already say.
3. Clone nothing new — `cache/scratch/tos1x` is at the pinned commit; verify with `git rev-parse HEAD` before citing.
