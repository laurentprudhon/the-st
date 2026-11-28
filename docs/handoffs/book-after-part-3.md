# Handoff — after Part 3: time on the real machine, and what Part 4 inherits

**Read in this order**: this file (the state and the rulings) · #110's plan comment (the plan with its rulings at the
head and the "As written" block at its tail) · `docs/handoffs/book-after-part-2c.md` (Part 2's traps, still live) ·
`docs/handoffs/documentation-phase.md` (the phase brief).

**State at the push that carries this file**: Parts 1, 2 and **3** are written and audited — **19 chapters**, gate
green, #110 closed. Part 3 is five chapters and 1 130 lines: 3.1 clocks, 3.2 video timing, 3.3 bus slots and
arbitration, 3.4 refresh and the two DMA streams, 3.5 one frame end to end. Nineteen of forty-four chapters are now
written.

---

## 1. What exists now that did not

| thing | where | state |
|---|---|---|
| Part 3 | `book/part-3/` | 3.1–3.5, each 6–7 sections, each with its own `*Sources:*` line per section |
| the timing tool | `book/tools/draw-timing.py` | reads a `grid` and a `signals` fence, draws, audits its geometry arithmetically, prints the table it drew, writes the figure's provenance entry |
| its figures | `book/part-3/figures/` | 3.2's colour line (DE, one word strobe per window, BLANK on its own edges), 3.3's blit window (AS, BR, BG, BGACK, DTACK) |
| its fixtures | `book/tools/tests/timing/` | three `.txt` chapters: one clean, one with an edge off the phase grid, one with two lanes on a row — the last two must exit 1, and do |
| the audits | `book/.audit/part-3/` | one per chapter, 179 rows, 69 findings, `not found` at zero after the fixes |
| the corrections | ADR 0001, ADR 0011, `GLOSSARY.md`, `research/memory-bus-slots.md` | four dated blocks and one vocabulary fix, all from the chapters' own evidence (§3) |

**How the tool is used.** A chapter carries three fences: `grid` (clocks, phase width, window, slot), `signals` (one
row per segment: row, lane, from, to, level, and optional `pitch`/`count` for a cadence) and `figure` (title, note).
`book/tools/draw-timing.py <chapter>` draws `figures/<stem>.svg` and appends the entry to that directory's
`MANIFEST.json`. It fills every gap a lane's table does not claim with level 0 — **a lane is low unless the table
says otherwise** — which is what makes a two-pulse signal draw with its de-assertion between the pulses. The audit is
fatal on: an edge off the phase grid, an edge outside the line, a level that is not 0 or 1, two lanes on one row, one
lane on two rows, overlapping segments, a repeat that runs past the line, rows that are not numbered 1…n, and any
label that overlaps another or a lane band.

---

## 2. The rulings that now decide arguments

1. **The latest silicon implementation research always wins** (owner, 2026-11-28) — and it is now exercised four
   times (§3). A chapter cites the study, corrects the older document in place with a date, and prints one value.
2. **`draw-timing.py` exists**, is built in 3.2 as ruled, and is reused by 3.3. 5.6's diagrams still belong to 5.6.
3. **A figure draws only what has a number.** 3.2's `HBL` lane was dropped because the record's only figure is "on
   cycle 512"; the word strobes are labelled as a convention because the phase is `unknown`. This is now the rule for
   any timing figure: if the position is derived or unknown, the picture does not place it.
4. **The book does not narrate corrections**, in a `Where this comes from` item as much as in prose; two audits found
   and cut that.
5. **A plan's row is applied at its evidence's strength.** Two of Part 3's planned claims moved (3.2's strobes, 3.4's
   vertical blank) and one number the plan wanted reprinted (8.2) was not, per the rule above.

---

## 3. The corrections this session landed in the record

| document | what was wrong | what it says now |
|---|---|---|
| ADR 0001 §Divergences | the PSG compared against `SCLK ÷ 4` (2.002653); the CPU at 8.021; the frame at 50.053 Hz | the PSG is on `CLK2` = 2.005312 MHz, **0.265 %** / 4.6 cents; the CPU at 8.010613; the frame at 20.005 ms / 49.99 Hz |
| ADR 0011 §5 and its 2026-11-11 revision | "7.8 µs stays derived (512 rows ÷ 4 ms)" | the requirement is 8 ms, one row every **15.6 µs**; 7.8 µs retires |
| `research/memory-bus-slots.md` §4 | its own correction block still said 4 ms | the same 8 ms / 15.6 µs, dated, with the note that the 2 µs pace is **eight** times inside |
| `GLOSSARY.md` *Clock domain* | "the machine has two" | three: the video/controller tree, the sound-and-floppy path, the MFP's crystal (625/48). Plus a new *Phase* entry |

---

## 4. What Part 4 inherits — and what it must not redo

Part 4 (`#111`, 4.1–4.3) is about the **model**: the eight virtual chips, time and ordering, and how a chip is
modelled. Part 3 has now stated the machine's timetable, so:

- **4.2 must not re-derive a rate.** Every number it wants is in Part 3 with its source: 4 000 deliveries, 16 000
  words, ≤313 refills, 313 + 1 interrupts, four ticks, 39 bursts. §10 of the crossings catalogue is the accounting it
  needs, and 3.5 §2 is the assembled table to point at.
- **4.1's stores and 4.3's recipe** are untouched by Part 3; the only new material is that a slot is arithmetic
  (ADR 0011) and that the model's frame is 640 000 ticks against the machine's 160 256 clocks — the divergence 3.1
  §5 and 3.5 §6 state from both ends.
- **#118 (5.6's diagrams)** may use `draw-timing.py`; it should read §1 above first, because a bus-cycle diagram has
  the same temptation the `HBL` lane had.

**The open items, in the order they will bite:**

1. **M5** — which slot each client actually occupies, and how the STE's internal share compares with the ST's. 3.3 §7.
2. **G8** — how many of a line's 32 refresh opportunities a blanking actually spends. 3.4 §6.
3. **S7** — the sound FIFO's depth. 3.4 §6.
4. **The intra-line phase** — which slot carries a line's first word. 3.2 §6; the figure now says so rather than
   drawing it.
5. **The vertical compare's two candidates** (508/510) and **mono's blank release** — 3.2 §5–§6.
6. **`SCLK`'s buffer** at the Shifter's pin 33 — 3.1 §6.
7. **The mono frame's line count** — not decided (`design/video.md` §10 point 4); 3.2 §1 prints the line, not the
   frame.
8. **The contest between two masters asking on the same instant** — 3.3 §7's last paragraph.

---

## 5. Commands

```sh
scripts/verify-book.sh                                     # the gate: 19 chapters, manifest, four fixtures
scripts/verify-book.sh book/part-3/3.2-video-timing.md      # one chapter
python3 scripts/generate-book-manifest.py                   # flips a new chapter's row to `written`
book/tools/draw-timing.py book/part-3/3.2-video-timing.md    # redraws the figure and its manifest entry
book/tools/draw-timing.py --list book/part-3/3.3-bus-slots-and-arbitration.md   # prints the tables, writes nothing
book/tools/draw-timing.py book/tools/tests/timing/off-grid.chapter.txt           # must exit 1
```

---

## 6. Traps, paid for in Part 3 and still live

- **A figure's two tables can agree with each other and both be wrong.** 3.2's `BLANK` lane was drawn on `DE`'s
  edges while the prose two paragraphs above said blanking is released at 28 — the script's arithmetic passed, the
  writer's eye passed, and a reader comparing the picture with the sentence caught it. **Read the picture against the
  prose, not only against itself.**
- **`*Sources:*` blocks: at most seven lines**, and a bulk re-wrap breaks them (Part 2's trap, still live; Part 3's
  longest block is seven).
- **Recompute every rate** — Part 3 is nothing but rates: a 5 ms period called "a twentieth of a second", a halving
  chain that halved the wrong mode, "two orders of magnitude" where there is one, 40 words in 28 µs quoted as 2/µs.
- **A second-hand open item is a pointer.** The handoff for Part 3 listed the grant chain's order as `unknown`; row
  B3 reads `documented` and the blitter study reads it off the pad ring. 3.3 shipped it wrong once and the audit
  caught it. **Open the row.**
- **A study can be wrong in its own correction block**: memory-bus-slots' 2026-11-21 note kept the 4 ms requirement
  while correcting the pace.
- **The shared tree has other writers**: worktree, `git fetch && rebase`, push with its own exit code, then
  `git merge --ff-only` and assert both refs print one sha.

---

## 7. The next session's first three moves

1. Read #111's body and this file, then Part 3 §2's table (3.5 §2) — it is the accounting 4.2 will want.
2. Post 4.1–4.3's plan on #111, one comment, with the `§ | claim | sources | figure` rows and the three to five
   decisions; wait.
3. Write 4.1, gate it, delegate its read while 4.2 is written — one reader per chapter, briefed as a checker.

*Written 2026-11-28, at the end of the session that wrote Part 3: five chapters, two figures from a new tool, 179
audited rows, 69 findings fixed, four corrections landed in the record, and one stale open item closed.*
