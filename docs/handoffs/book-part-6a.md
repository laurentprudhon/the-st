# Session brief — #118, Part 6A: TOS, the system, the trap interface and the boot

Written 2026-11-30, at `648433a` (`origin/main`, tree clean, the book green). Read it with #118's body, the brief's
§3 rows for 6.1–6.3, `docs/handoffs/book-after-appendices.md` (the phase's state and traps) and the skill's
`references/book-chapter.md` open. This file carries only what #116 changed under Part 6 and what #118 inherits.

## State

- **38 files green** at `648433a`: 34 chapters + the four appendices, six fixtures failing as they should, the
  generated appendices current. `scripts/verify-book.sh` is the gate; `python3 scripts/generate-book-manifest.py`
  runs before it.
- **Part 6 is the only part unwritten**: 6.1–6.10 are `status: planned` in `book/manifest.json`. #118 owns 6.1–6.3,
  **#119** owns 6.4–6.10 (including 6.10, the bridge table, which is Part 6's reason for existing), and **#117** — the
  phase's verification — comes after both. The brief's §11 row for #117 now carries #119 with a date; the tracker edge
  matches (`648433a`).
- **The appendices are generated**: `book/tools/render-appendices.py` renders A, B and D, check 8
  (`appendix-render`) compares a file to a fresh render, and `verify-book.sh` runs its `--check` as a stage. C is
  written prose.
- **`research/ledger.json` (112 entries) is the ledger's snapshot in the tree.** The working copy lives with the
  agent's state; an id added there must be copied here or D is behind and nothing fails.

## What #116 changed that Part 6 will trip over

1. **`atari-st-software/**` is gone** — it is `research/archive/software/`, flattened, each page carrying a
   `Superseded` header naming Part 6. #118's body still cites `atari-st-software/rom-system/01`,
   `…/rom-system/02`, `…/boot-os/01` and `docs/1.3`; the plan should correct those paths with a date, and the
   chapters should cite the archive paths (the epoch-1 reading) *and* the two readable trees, which outrank it.
2. **D indexes the 34 chapters written today.** A Part 6 commit that cites a new file makes check 8 red until
   `book/tools/render-appendices.py` runs — so **every commit of #118 and #119 regenerates D in the same commit**, and
   that is not optional. (C may grow too: a term the part needs is added by the chapter that needs it.)
3. **The move's record** is `research/README.md` §2 — the one place old paths may print. Do not "clean" it.

## The ticket, in one paragraph

6.1 what TOS is (the ROMs, the five layers, the trap numbers, the cookie jar and `_TOSVERSION`, the system variables,
which TOS this book describes); 6.2 how a call is made (trap 13/14/1/2, the parameter convention **per layer** —
registers for BIOS, the stack frame for GEMDOS, the arrays for VDI/AES — error returns, the dispatcher); 6.3 the reset
vector to the desktop (hardware init, memory detection, screen and palette setup, GEMDOS init, the AUTO folder and
`DESKTOP.APP`).

**The evidence, and the rule that binds it.** `th-otto/tos1x`, pinned `7c6680d96642220710bddca825817d29ba86cdab`,
carries Atari's sources and a build that reproduces the shipped ROM byte for byte (`research/tos-rom-sourcing.md` §2);
that byte-equality is what licenses `file:line` citations, with `glue/tos162uk.map` where an address helps. EmuTOS 1.4
is vendored as source (`roms/emutos-1.4/`, GPLv2) and is what the project ships (ADR 0010). **Every claim says which
tree it is talking about**, and presenting one as the other is this part's fatal error; a divergence between them is a
claim in its own right. `tos1x` has no licence: cite by path and commit, never vendor.

## The rulings that decide arguments here

1. **Plan first.** One comment on #118, the eight sections of `book-chapter.md` §0b, three to five questions, then
   wait. Nothing is written on an unvalidated plan.
2. **The book states what is true, not how we found out** — no chapter narrates a correction or a disagreement; the
   evidence stays in `research/`.
3. **Every chapter is read twice**, by a delegated reader, with `book/.audit/part-6/<chapter>.md`, one row per
   paragraph, zero `not found`.
4. **Cross-links point down**: a Part 6 chapter may cite Parts 1–5; a Part 1–5 chapter may not cite it. 6.10 is
   #119's, so 6.1–6.3 must not promise it.
5. **The parts' vocabulary is 5.1–5.7's**: `TRAP`/`RTE` come from 5.4's exception model; do not re-derive the frame.

## The owner's open decisions, recorded here because they gate later work

- **#139 — ruled, and not yet executed.** The owner's rule (2026-11-30): *one state is one complete clock cycle; a
  phase is one half of a clock period.* That reverses the recommendation the plan carried (it had 5.3 moving) and
  makes **5.5, 5.6, 3.1 §5 and C's *Phase*/*Bus cycle*/*Micro-state* entries** the ones that move: 5.5's eight
  `S0`–`S7` become eight phases in four states; 5.6's grid is 31.25 ns, sixteen to a bus cycle, so its "phase" is a
  half-phase and the label changes; 3.1's ladder drops from four phases a clock to two; and 5.3's "state" (a
  microword, two clocks) is a two-state word. The manual itself says *"A bus cycle consists of eight states"* (§5.1.1)
  while also calling a wait state *"(full clock cycles)"* — so the chapter must gloss the manual's word once. The one
  question left with the owner is how that gloss reads; **#139 is a chapter edit of its own and is not part of
  #118**.
- **Two pin readings on U401** — pin 34 `FCLK` (`in` in the table, `out` in the section's correction) and pin 73
  (`names illegible` against `LOWP, and unused`). In `design/board-inventory.md` §6 items 17–18; one crop each; the
  appendix prints both and follows the correction. Needs the owner's eyes, not a session's.
- **#106's residues — both answered, 2026-11-30.** The host-input ADR is drafted **after Part 6 and before #117**
  (the phase's DoD needs 1.5 to stop saying "provisional"); the 1.1 photograph is closed with **a licensed Commons
  image** via `book/tools/fetch-figure.py`, which records title, licence, author and hash — the request's own text
  allows "a photograph or a museum image". Neither is #118's work.
- **The two U401 pin readings — the crops are cut and committed** (600 dpi, from `ste_fsm_1991.pdf` sheet 4, PDF
  page 67): `design/crops/u401-34-fclk.png` and `design/crops/u401-73-75.png`, with the rectangles and the source's
  hash in `design/crops/README.md`. They read **73 LOWP, 74 GND, 75 GND** with all
  three tied to the ground symbol (so the correction is right and the table's "names illegible" is wrong, and pin 74
  is `GND` where the table says `VSS`), and **34 FCLK** with a plain line to the net label `FCLK` — the sheet draws no
  direction arrows on these signals, so it confirms the name and cannot settle `in` vs `out` by itself. Waiting on the
  owner's confirmation before the inventory's two rows and A are corrected.
- **#138** (the short frame's write order) and **#130** (eleven chip-level gaps) are code, not chapters: Part 6 names
  them; it does not fix them.

## Gate, and the worktree trap

```sh
cd /opt/data/the-st && python3 scripts/generate-book-manifest.py && scripts/verify-book.sh
```

A fresh worktree has no `research/vendor/m68000/` (git-ignored): copy it from the shared tree and check
`sha256sum -c SHA256SUMS`, or 5.3 reads red for a missing listing. The 68000 corpus (`tests/680x0/mame/`) is not
needed for the book's checks and is not in a worktree either.

## Traps this phase has already paid for

- **A vendor manual's numbers come in two copies** (Section 8 is the 16-bit part), and a study's summary of a manual
  is not the manual. Part 6 will meet the same shape in the TOS documents: the 1991 manual's prose against the
  rebuild's source.
- **`src/` is on the gate's external list**: a chapter's `path:line` into `src/` is listed, never resolved. Extract and
  test every backticked path yourself.
- **A `*Sources:*` block of more than seven lines fails the provenance check silently** (the checker looks six lines
  past the opener).
- **A register cell may escape a pipe** (`\|`) — any parser of the register or a table must split on unescaped pipes
  only; #116's generator learned it the hard way.
- **The appendices' tables are compared, not trusted**: a red `appendix-render` after a new citation is the gate
  working, and the fix is one command.

## First three moves

1. Read this brief, #118's body (correct the four stale paths in its text when you post the plan), the brief's §3 rows
   6.1–6.3, and `book-after-appendices.md`'s ruling list.
2. Read `research/tos-rom-sourcing.md` §2 (the byte-equality and the hash), ADR 0010 (§1–§2 and §6), the three
   archive pages 6.1–6.3 will cite (`research/archive/software/01-rom-and-bios-architecture.md`,
   `02-apis-bios-gemdos-xbios.md`, `01-boot-process.md`), EmuTOS's `doc/` and `bios/`, and `book/part-5/5.4` §1–§2
   for the trap model.
3. Post the plan as **one** comment on #118 — sections, claims, sources per section, the figure decision per chapter,
   and three to five questions — and wait.
