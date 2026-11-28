# The book after Part 4A — what shipped, and what #112 owes

State at `b1528fe` (2026-11-28): **22 of 44 chapters written**, gate green. Part 4A — *the emulator's architecture and
its time* — closed with #111. The session brief for the next part is `/opt/data/handoffs/the-st-112-part4b.md`; this
file is the repository's own record of where the book stands.

## What shipped

| chapter | lines | what it does |
|---|---|---|
| `4.1-architecture.md` | 298 | the model is eight virtual chips and the cut is *not* the hardware's: `U400` splits (System Control Unit / Controllers), `U202` splits (Sound / Controllers), `U401` is Video while `SREQ`, the sound FIFO, the byte split and the Microwire controller on its pins are Sound's, and `U300` + `U301` + the drives' buffers are one Disk. Two figures: the mapping (ten parts, thirteen wires, three parts cut in half) and the plate |
| `4.2-time-and-ordering.md` | 262 | one clock and a chip's run-ahead horizon; the queue's two entry kinds and the date that is deliberately not one; the five verbs and the question that picks between the two writes; one instant drained in arrival order; both worked examples (a bus cycle, an MFP expiry); determinism as a shape, and where the model stops |
| `4.3-how-a-chip-is-modelled.md` | 281 | what a chip *is*, with the engine pasted: the class's clock, armed count and held date, five verbs and `Anchor`, `WaitFor`'s two shapes, `Record`'s six fields, `ValueAt`'s "nothing, never a wrong value", and the five questions a ninth chip answers |

Two new layouts in `book/tools/draw-blocks.py` (`mapping`, `chips`) plus **multi-figure chapters**: every fenced table is
read, the nth `blocks` pairs with the nth `edges`, and a bare-word `layout` fence picks each one's grid. `vgap` is
separate from `gap`, and the height formula has to use it or the drawing is spaced by the column gap (2538 px instead
of 936 the first time). 2.1, 2.4 and 2.9 still regenerate byte-identically.

## The ruling this part turned into a rule

> **The System Control Unit's code is not synchronized with the latest silicon implementation research**, so the
> documentation is written with the research, not the code, as its reference.

Part 4A's working form: *what the machine does* is cited from a study or a design record; code is quoted only where the
subject is the model or the engine. 4.3 §5 states it once. It caught one real error — 4.2 §5's first draft had the CPU
asserting four bus records, read out of the chip's file, where ADR 0009 §1 says one masked control record, one
subscription, two stack samples and one release record — and it produced a fix outside the book: `Record.Seq`'s doc
comment still claimed the queue's counter after #39 split them (`b0a5af1`, comment only, full machine gate PASS).

## What #112 owes, and the three questions its plan must answer

4.4 *what is not modelled*, 4.5 *the customs*, 4.6 *the peripherals*: one section per part, a table at the top of each
chapter (part → state → code → register row), and the acceptance criterion that every claim in Parts 2 and 3 can be
looked up here. The plan must settle, before prose:

1. **the four states' definitions** — `modelled` / `approximated` / `not modelled` / `stubbed`, defined once, and `unknown`
   explicitly *not* a fifth state (it is 4.7's label on a register row);
2. **how much code 4.5 and 4.6 show** — recommendation: none, since 4.3 is the chapter that pastes code;
3. **which record wins when a part's state and the research disagree** — `design/emulator-limitations.md` classifies
   *questions* (`documented`, `measured-elsewhere`, `read`, `ours`, `open`, `unmeasurable`) and the chapters classify
   *parts*; a row may need both, and a state that says `ours` because the code runs may still be behind the studies.

## Definition of done, unchanged

As `docs/handoffs/documentation-phase.md` §10, plus the audits: one second read per chapter, verdicts per paragraph, the
table and the findings in `book/.audit/part-4/`. Part 4A's three reads produced 113 rows and 26 findings — 25 overstated,
2 wrong source, 4 not found — and every one of them was a sentence that had read better than its source.
