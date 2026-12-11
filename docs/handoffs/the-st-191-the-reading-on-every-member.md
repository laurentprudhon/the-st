# `the-st` — `#191` closed: the reading on every member, comments only

**Closing state, taken 2026-12-11 on `origin/main` `6743549` (`#201`'s merge) from
`/opt/data/the-st-wt/191-the-reading`, branch `191-the-reading-on-every-member` at `9581be6`, Debug.**

The ticket is done: `src/TheST.Machine/Cpu/` has **465 methods, 465 of them opening with a quotation from
`atari-st-hardware/cpu/02-mc68000-tutorial.md` (with its §) or from
`research/m68000-silicon-implementation.md`, and a second sentence saying what the code does.** The
commits, the census, the three gate runs and the host question are in
`the-st-191-after-the-reading.md`; nothing below repeats them.

## 1. What the tree hands you

| thing | where it is now |
|---|---|
| the rule, applied | every method in the twelve files. `#201` dissolved `M68000.Instructions.cs` first, so the residue the old brief left "to the dissolution" is done too — its nine dispatch members were moved with no doc block and were written here (`M68000.cs`'s three, `Scripts.cs`'s eight line bodies) |
| the census | the record's §2 has the table. The parser is methods at the class body's depth, attribute lines stepped over, and assignment / `await` / base-constructor lines skipped — the three false-member shapes the brief's trap 2 predicted |
| the property decision | a group takes the page's sentence once, above its first member: the 45 pin levels (4 readings), `D1`–`D7`/`A1`–`A6` (2), the frame's three candidate columns (1). 81 of 142 properties carry their own |
| the quotation check | every quoted line normalised to words and searched in the two pages: 522 quotations, 519 verbatim; the three it cannot see are §8.4's hand-over line, printed inside a diagram across three rows. Run it after any prose edit — it found five splices no reader would |
| the guard | the comments-only `git diff` filter, empty on all fourteen commits; `comment-states.py --check` 0 in 13 files |

## 2. What is **not** this ticket's

- **`#88` (the pins and the bus)** — its own bar and its own worktree. A sibling session was running its
  `boot --frames 1400` series beside this pass, which is why the gate's G8 row had to be read as the host's.
- **G8's absolute sub-row.** Three gate runs on this tree read the *parent* at 9.75 / 8.55 / 7.09 ms on
  the desktop window against a 7.00 ms budget, with the child's median delta −0.33 / −0.17 / −0.58 ms and
  `pops a frame` identical on both sides. A comments tree cannot move a frame; whether the budget, the
  window or the box is what needs a decision is the owner's.
- **`#94`'s state-line inventory** (`scripts/comments-inventory.py`): a different rule, and its remaining
  red is the handler families' ports, not prose.

## 3. Next

`#88`'s brief is the sitting; the comments-only parallel alternative is the inventory's next red family
once its port lands. The one thing this ticket leaves open for a decision is the G8 absolute row above —
a re-cut of `G8_BUDGET`, a quiet-host re-run, or the note that this box reads high — named before the
next perf ticket takes a baseline from it.
