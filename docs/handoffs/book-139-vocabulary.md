# Session brief — #139, one meaning per word: 5.3's microword against the manual's state

Written 2026-11-30, at `1e88ce2` (`origin/main`, tree clean, the book green). Read it with #139's body, the plan
comment on it (posted 2026-11-30, id `7294048063`), and `docs/handoffs/book-part-6a.md` — this brief is #139 only.

## State

- **38 files green** at `1e88ce2`: 34 chapters + the four appendices, six fixtures failing as they should,
  `== appendices ==` current.
- **#139's plan is posted and unruled.** Its three questions are open; a one-word go takes the recommendations in
  §"The three questions" below. Nothing is edited before that answer.
- **#118 (Part 6A) is next in the phase** and has its brief (`book-part-6a.md`); #139 comes before or after it by the
  owner's word — Part 6 uses neither word for its own subject, so it does not block #118.

## The ruling (owner, 2026-11-30, from the programming manual)

| term | meaning |
|---|---|
| **clock period** | one complete clock cycle |
| **state** | **half** a clock period |
| **clock phase** | the high or low portion of the clock |
| **bus cycle** | normally **8 states = 4 clock periods** |

A first reading of this (a state is a whole clock) was written into the handoff and was wrong; `1e88ce2` corrects it.
The consequence is the opposite of what the session had recommended: **5.5 and 3.1 keep their words**, and **5.3
moves**.

## What moves, with the sites

**5.3 — the whole edit.** Its "state" is a microword: two clock periods, **four states**, eight when the word
performs a bus cycle. Under the ruling the word cannot stay.

| site | today | becomes |
|---|---|---|
| the box, line 5–6 | "a **script of micro-states**: one microword per state, **two clocks a state and four if the state performs a bus cycle**" | "a script of **microwords**: one word per row, **two clock periods — four states — and eight when the word performs a bus cycle**" |
| the box, line 10 | "the states, the bus accesses, the idle states, the clocks" | "the microwords, the bus accesses, the idle ones, the clocks" |
| §1, lines 19–22 | "a microword occupies one microcycle… costs 2 clocks… a wait state stretches the current microword… by a full period" | kept — it is already right; add "four states" once beside "2 clocks", and "a full period" → "a whole clock period (two states)" |
| §1, line 25 | "`4 × its bus accesses + 2 × its idle states`" | "`4 × its bus accesses + 2 × its idle microwords`" |
| §2's heading and body | "The word a state is written in" | "The word a **microword** is written in" (and the two sentences that call the word a state) |
| §4's intro | "**States** is the number of micro-states the listing names; **bus** and **idle** are the states that charge 4 and 2… `MOVEM`'s five states" | "**Microwords** is the number of them the listing names; **bus** and **idle** are those that charge 4 and 2… `MOVEM`'s five microwords" |
| §4's table, line 132 | header `\| family \| walked \| states \| bus \| idle \| …` + 77 rows | header column **microwords**; the 77 rows' numbers do not change |
| §5 | "the bus cycle reaches its last state" and any "state" that means the manual's half-clock | **kept** — that is the manual's sense |
| §5, line 261 | "charges the one idle state" | "the one idle microword" |

**5.6 — one count.** §1: "**31.25 ns, sixteen phases to a bus cycle**" → "31.25 ns steps of the controller's 16 MHz
node — sixteen to a bus cycle, which is eight clock phases of the 8 MHz CPU". The four figures' captions change with
it (they are generated), and `book/tools/draw-timing.py`'s audit message says "the grid's 31.25 ns phase (edges land
on quarter-clocks)" — reword to "step" while the grid stays 31.25 ns.

**3.1 — one clause**, in §1's phase-ladder deep dive: after "half a period of the 16 MHz node", add that a phase of
the 8 MHz CPU is 62.5 ns, two to a clock period and eight to a bus cycle. Nothing else in Part 3 changes: 3.2–3.5's
"phase" is the grid's, and 3.1 §5's "the phase between a sound fetch and a video fetch" is a *relative* phase, a
different and correct use.

**5.7 — one parenthetical**: a wait state is one clock period, two states (the manual's own gloss is "(full clock
cycles)").

**C — four entries and two new ones.** *Phase* becomes "the high or low portion of **a** clock: 62.5 ns for the 8 MHz
CPU, 31.25 ns for the controller's 16 MHz node"; *Bus cycle* keeps "eight states in four clock periods" and defines
the state; *Micro-state* becomes **Microword** (two clock periods, four states; eight with a bus cycle); **Clock
period** and **State** gain entries. Every entry needs its `_Avoid_` line, and the ones `GLOSSARY.md` also carries
must keep its list verbatim — *Phase*'s avoids "sub-cycle, tick, state", which is this ruling in the project's own
words.

## The three questions (unruled; a one-word go takes these)

1. **The grid's word** — 31.25 ns is a phase of the 16 MHz node and a *step* of 5.6's grid. Keep "phase, with its
   clock named" (recommended), or never call 31.25 ns a phase.
2. **5.3's word** — **microword** (recommended) or "micro-state".
3. **The walk table** — change the header's `states` to `microwords` in one pass (recommended) or leave it and gloss it.

## Traps

- **The walk table is 77 rows in 78 lines** (header included) and hand-maintained; the numbers in it are counted from
  the corpus and the listing, so a header edit must not touch a cell.
- **5.6's figures are generated**: `book/tools/draw-timing.py` reads the chapter's `grid`/`signals`/`figure` fences,
  so a caption change is a chapter edit plus a tool run plus `figures/MANIFEST.json`; the wrapper's figure check fails
  on an entry whose file or caption drifts.
- **`book/.audit/part-5/5.5-bus-cycles-and-signals.md`'s last paragraph already records this clash** and says it is
  left for 5.3's own pass; after the fix, that paragraph gains the resolution line (and its verdict stays as written).
- **C's checker arm** (`_Avoid_` per entry, shared terms keep `GLOSSARY.md`'s list) was negative-tested in #116; a new
  entry with no `_Avoid_` line fails the gate immediately.
- **Do not rename the manual's quoted "eight states"** in 5.5, and do not change a clock count anywhere: this ticket
  moves words, not numbers.
- 5.3's "state" appears in its box, §1, §2's heading, §4's intro, the table header and §5; `grep -n '\bstate' 5.3` is
  the checklist, and after the edit a grep for "state" across Part 5 must return only the manual's sense.

## First three moves

1. Read #139's plan comment, then 5.3 whole — the box, §1, §2, §4's intro and header, §5 — with `5.5` §1 beside it.
2. Read 5.6 §1 and one of its `grid` fences, and `book/tools/draw-timing.py`'s grid/audit code, to see what a caption
   change costs.
3. Make the edit in one commit, then: `python3 book/tools/draw-timing.py book/part-5/5.6-*.md`,
   `python3 scripts/generate-book-manifest.py`, `scripts/verify-book.sh`, and a grep that proves one meaning.
