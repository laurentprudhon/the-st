# Handoff — before Part 3: the plan is approved, the rulings are recorded, nothing is written

**Read in this order**: this file (the state and the approval) · #110's plan comment (the whole plan, with the owner's
rulings at its head) · `docs/handoffs/book-after-part-2c.md` (Part 2's traps, still live) ·
`docs/handoffs/documentation-phase.md` (the phase brief).

**State at the push that carries this file**: Part 1 and **all of Part 2** are written and audited — 14 chapters, gate green, #109 closed. The
**plan for Part 3 (#110, five chapters, 3.1–3.5) was posted and approved on 2026-11-28**, with four rulings, and **no
prose has been written**: this session stopped at the approval, deliberately, so the next one starts from a plan the
owner has read.

---

## 1. What is approved, in four lines

1. **`book/tools/draw-timing.py` is built in 3.2** — its first figure is one low-resolution line; 3.3 reuses it for the
   grant window; 3.5's frame strip is conditional and 5.6's diagrams remain 5.6's.
2. **The inventory wins on the 68000's clock**: `U303` (8.010613 MHz) clocks it, not the 32.084988 MHz master ÷ 4.
   **ADR 0001's Context is corrected, with a date** — landed with this handoff, not deferred to the chapters'
   commit, because a stale ADR is what the next session would quote.
3. **The retired refresh figure is retired everywhere**: a line's blanking offers 48 internal slots and refresh may
   want **≤32** of them (one row per 2 µs). **ADR 0011 §2's "≈8.2" is corrected, with a date** — landed with this
   handoff too.
4. **The standing rule, and it is the owner's**: *the latest silicon implementation research always wins; be suspicious
   of anything written before it.* An ADR, a design file, a handoff and a ticket body are all older than the study that
   last read the recovered design. A chapter cites the study, corrects the older document with a date, and prints one
   value. The rule is in the skill (`the-st-research-studies`, the book section) and in `.hermes/skills/`.

**One thing was not ruled on**: 3.2 states the **mono timeline** (224 clocks a line, 28 µs, 71 Hz, 56 internal slots,
40 to video) beside the colour one, as the plan proposed. The owner may overrule it when he reads the chapter, and the
chapter should say so in one sentence rather than making mono a second chapter.

The plan's shape, for a session that has not opened the comment: five chapters, each with six to seven sections and a
`§ | claim | sources | figure` row per section; the splits are Part 2's behaviour versus Part 3's *when*, Part 4's
scheduler, 5.5's bus cycle, and 2.7's disk cadence (which 3.4 places, never re-derives).

---

## 2. What EXISTS to build on, and what does not

| thing | where | state |
|---|---|---|
| the evidence for clocks | ADR 0001 (+ its 2026-11-11 third-domain revision), `design/board-inventory.md` §2.3, §4.1, `research/standard-parts-implementation.md` §4.2, §6.1, `design/timers-and-events.md` §3 | read, and two conflicts resolved by the rulings above |
| the evidence for slots | `research/memory-bus-slots.md` (406 lines, three dated corrections inside), `research/gstmcu-silicon-implementation.md` §5.1–§5.4, ADR 0011 §1–§2, ADR 0009 | read; the spine of 3.2–3.5 |
| the evidence for the blitter's window | `research/blitter-implementation.md` §4.2–§4.3 (the 63 case settled from a real machine), `design/emulator-limitations.md` B1 | read |
| the evidence for the frame's workload | `research/pin-event-rate.md` §2–§3 (4×10³ crossings a frame idle, 8.5×10³ busy) | read |
| the drawing tools | `book/tools/draw-blocks.py` (two layouts, geometry audited, writes its own manifest entry) | exists; `draw-timing.py` does **not** |

**What `draw-timing.py` must do, because the plan promised it**: read a fenced `signals` table from the chapter (lane,
from, to, level, and the phase grid's step), draw lanes against a stated clock grid, audit its own geometry the way
`draw-blocks.py` does (lanes never touch, labels never overlap, every edge lands on a phase the table names), print the
table it drew, and write the figure's provenance entry into `figures/MANIFEST.json`. **Prove it fires**: a deliberately
bad table (an edge off the grid, two lanes on one row) must fail the script, and 2.1's and 2.4's figures must still
regenerate byte-identically because their layout code is shared.

---

## 3. What the next session does, in order

1. **Open #110's plan comment** and read the five tables — the claims are what the chapters must say, and the plan is the
   contract. Then open the sections it cites, in its order: the studies first, `design/` second.
2. **Write 3.1** (clocks), gate it, and delegate its second read while 3.2 is written — the protocol of #107–#109, one
   delegated reader per chapter briefed as a checker, exact words required for every non-`found` row.
3. **Build `draw-timing.py` while writing 3.2**, draw the line, and read the rendered picture back before it ships.
   Then 3.3 (which reuses the tool), 3.4, 3.5. One commit, one push, #110 closed, its note on #111, and the handoff
   `book-after-part-3.md`.

**The two ADR corrections are already landed** (`docs/adr/0001…` Context, `docs/adr/0011…` §2, both dated
2026-11-28), so 3.1 and 3.4 cite the corrected documents rather than correcting them again. If a chapter's evidence
moves another older document, the same rule applies: correct it in place with a date, in the chapter's own commit.

---

## 4. The open items, in the order they will bite

1. **The intra-line placement of a video group** — `unknown`; every internal slot in the window is video's, no source
   says which slot carries which word. 3.2 and 3.5 must print that, not a guess.
2. **M5** — which slot each client actually occupies. The grid is arithmetic; the assignment is not published.
3. **G8** — how many of a line's blanking slots refresh actually takes; the ceiling is 32 and the count is a scope's.
4. **S7** — the sound FIFO's depth, which 3.4's refill arithmetic will want.
5. **The blitter's and the controller's order in the grant chain** — `unknown`, and it is the one thing 3.3 cannot draw.
6. **VBL/HBL are the controller's, and the VBL's compare constant has two candidates** (508 colour, 510 mono) — the
   drawings carry the nets and not the number.
7. **`SCLK`'s identity** at the Shifter's pin 33 (direct net or buffered copy) — `derived`, same frequency either way.
8. **The eight captures** and the analogue tail remain where they were: the owner's, and out of scope.

---

## 5. Commands

```sh
scripts/verify-book.sh                                     # the gate
scripts/verify-book.sh book/part-3/3.1-clocks.md           # one chapter
python3 scripts/generate-book-manifest.py                  # after adding a chapter file
book/tools/draw-blocks.py book/part-3/3.3-bus-slots-and-arbitration.md   # the `sequence` layout, if wanted
book/tools/draw-timing.py book/part-3/3.2-video-timing.md  # once it exists — this ticket builds it
```

---

## 6. Traps, paid for in Part 2 and still live

- **A `*Sources:*` block is at most seven lines**, and **a bulk re-wrap never preserves that**: it rewraps the block's
  continuation lines and the section then reads as *no provenance at all*. Rewrap only the paragraph you edited.
- **Recompute every rate before printing it.** Four study numbers were wrong in Part 2 (a character's clock count, a
  frame count, two function codes, a bus clock); Part 3's chapters are nothing *but* rates, so this is the chapter's
  own subject, not a caution.
- **A sentence that quantifies over a table is a claim of its own** — and **a claim about the model reads like a claim
  about the machine**: 2.9 shipped "four counters" for a model that has three.
- **Test the push's own exit code**: `if git push … | tail -2` always succeeds, so the loop never rebases.
- **The shared tree has other writers**: worktree, `git fetch && rebase`, push, then `git merge --ff-only` and assert
  both refs print one sha.
- **A figure ships only if it was read back.** `draw-timing.py` will be new; render its first picture, look at it, and
  drop the figure rather than ship an unchecked drawing.

*Written 2026-11-28, at the end of the session that approved Part 3's plan and wrote none of it: five chapters planned
with six or seven sections each, two ADR corrections agreed, one tool specified, and one standing rule recorded.*
