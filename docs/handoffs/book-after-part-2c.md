# Handoff — the book, after Part 2C: Part 2 is complete, and what Part 3 inherits

**Read in this order**: `docs/handoffs/documentation-phase.md` (the phase brief — the chapter map, the source policy,
the tickets) · this file (the state, the rulings, what #110 must not redo) · `book/README.md` (what the reader sees).

**State at `a3590a1`**: **nine of 44 chapters are Part 2 and all of Part 2 is written** — 2.1–2.9, each with its audit
in `book/.audit/part-2/`, the gate green on all fourteen written chapters, and **#109 is closed**. Part 1 (1.1–1.5) is
also complete from earlier sessions. **#110 (Part 3: 3.1–3.5, time on the real machine) is open and unblocked**, with
a note comment carrying the four things that carry into it.

---

## 1. What exists, precisely

| thing | where | state |
|---|---|---|
| the phase brief | `docs/handoffs/documentation-phase.md` | 44 chapters in six parts + 4 appendices; §0 the plan rule, §5 the source rules, §6.3/§6.5 the drawing rules |
| Part 1 | `book/part-1/` | 1.1–1.5, written and audited |
| Part 2 | `book/part-2/` | **2.1–2.9, written and audited** — the functional map, the catalogue, the pins, the map, video, sound, disk, controllers, interrupts |
| the audits | `book/.audit/part-N/<chapter>.md` | one per written chapter: a verdict per paragraph, what the second read changed, what it did not settle |
| the gate | `scripts/verify-book.sh` → `scripts/check-book-sources.py` | green; six checks per chapter, four fixtures that must fail, the figure-manifest check in both directions |
| the manifest | `book/manifest.json` | generated from the brief's §3 tables; asserts 44 / 5+9+5+8+7+10 / 4 |
| figures | `book/part-*/figures/` + `MANIFEST.json` | 2.1's groups diagram, 2.2's schematic crop, 2.4's address map, **2.9's chain (new kind: `sequence` layout)** |
| pending captures | `book/part-1/figures/REQUESTS.json` | 8 requests, each with a placeholder — the owner's |

**What 2.7–2.9 are**: 2.7 the disk path — three parts that cannot do each other's job, the controller behind the DMA
chip's device window, one sector as a timetable (32 µs a byte, 16.4 ms of payload), the 16-byte buffer and the 4 µs
burst (32 a sector, 0.78 %, 39 and 234 a frame), the drives' pins and two drive states, the ACSI handshake. 2.8 the
controllers — one link for keys, mouse and both sticks plus a fourth route for the paddles; nobody arbitrates; the
command set as eight families; the packet space and the `$F6`–`$FF` reservation; 15 × 8 = 120 positions against 94
keys; the link priced (7 812.5 baud, 1.28 ms a character, 3.84 ms a mouse record, 7 usable command bytes, 20 usable
ring bytes). 2.9 the interrupts — one line and no table (sixteen sources, one `IRQ` at level 6, the controller's
`max(6, 4, 2)`), the channel map that is not the port bits, the selector sentence, the 200 Hz proof, one expiry to
`(VR & 0xF0) + n`, `VPA` → 26/28, 313 lines.

---

## 2. The rulings that now decide arguments

1. **The book describes one machine in one configuration** (owner, 2026-11-28, on #107) — no variant talk in Part 2;
   the variant record stays in `design/board-inventory.md` §6.
2. **Part 2 is cut by purpose**, and it is now closed: 2.1 the functional map, 2.2 the catalogue, 2.3 the pins, 2.4 the
   addresses, 2.5–2.6 the two subsystems whose registers 2.4 lists, 2.7–2.9 the rest of the outside world — each taking
   *behaviour*, never a window list or a re-telling of the map.
3. **A figure is drawn from the text**, by `book/tools/draw-blocks.py`, from fenced tables in the chapter; the layout
   lives in the script (two now: `groups` and `sequence`) and the script audits its own geometry.
4. **The plan is one document.** A ruling that reshapes it PATCHes the same comment; #109's now opens with an "As
   written" block naming the four things that changed during writing.
5. **A register row outranks a study, and a study's arithmetic is not evidence either.** 2.9's second read found four
   numbers wrong in the *studies*; each was corrected there with a date. Check a number by recomputing it before
   quoting it.

---

## 3. What is next — #110, and what it must not redo

Five chapters on one plan: 3.1 clocks (the two oscillators — three, now that the MFP's crystal is one — every clock
net and the exact ratios), 3.2 video timing (lines, frames, slots, `DE`/`BLANK`, the fetch cadence), 3.3 bus slots and
arbitration (the slot schedule, who owns the bus, the 4-clock grant, HOG/non-HOG, the blitter's window), 3.4 refresh
and DMA (refresh as filler, the sound and video fetch streams, the disk burst's 16-byte rhythm), 3.5 one frame end to
end.

- **Parts 2 and 1 have already stated the order; 3.2–3.5 own the budget.** 32 bursts of 4 µs, 313 lines, 4 000 group
  deliveries and the 200 Hz tick's four a frame are printed in 2.5–2.9 *as evidence*. A Part 3 chapter that re-derives
  one is written for the wrong reader; one that assembles them is the point.
- **Post the plan on #110 and wait** (brief §0). The owner reads it against the newest study first, then `design/`.
- **`draw-timing.py` does not exist.** §6.3 of the brief wants timing diagrams in 3.2/3.3 and 5.6, generated from a
  table like `draw-blocks.py`. Building it belongs to this ticket's plan, and the plan should say whether 3.2 or 3.3
  gets the first one — `draw-blocks.py`'s new `sequence` layout is not a timing diagram.

---

## 4. The open items, in the order they will bite

1. **Sound's three open rows** — the FIFO's depth (S7, `unknown`), the counter's increment instant (G7, `open`), the
   mid-frame rewrite of `top` (G4, `open`). 2.6 names all three with their probes; 3.4's fetch stream will want S7.
2. **The sample mode register's owner** (`$FF8920`/`$FF8921`) — open in `design/video.md` §10 point 5; 2.4 lists it and
   picks neither.
3. **The clock identity the studies leave open**: `SCLK` is the 8.010613 MHz oscillator's net *or* a buffered copy
   through `U304A`/`U304B` — the frequency is the same either way and 2.7 says so. 3.1 must say it that way.
4. **The horizontal blank's position inside a line** is `derived` from the reference emulator's cycle figure, not
   measured (2.9 §7). 3.2 is where that constant gets its arithmetic, and if it moves, the vertical timing moves.
5. **The analogue order of `TAI`**: `SINT` reaches Timer A through an eight-stage shift register, 128 master ticks —
   `derived`, one measurement away (register P4).
6. **`D1` (`$FF8600`'s alias)** — the record derives an alias, the working emulator faults it; 2.4 §5 names both and
   picks neither, and 2.7 refuses to settle it in passing. Same rule for 3.x.
7. **The RAM window above 1 MB (M8)** and **the eight captures** — as before: the register, and the owner's.
8. **The analogue tail's signal level is unwritten everywhere in our record** (see 2.5 §7 and 2.6 §6 for how the book
   states that).

---

## 5. Commands

```sh
scripts/verify-book.sh                                    # the gate: manifest, six checks, four fixtures
scripts/verify-book.sh book/part-3/3.1-clocks.md          # one chapter, while writing
python3 scripts/generate-book-manifest.py                 # after adding a chapter file (status -> written)
python3 scripts/generate-book-manifest.py --check         # the gate runs this first

book/tools/draw-blocks.py --list book/part-2/2.9-subsystem-interrupts.md
book/tools/draw-blocks.py book/part-3/3.3-bus-slots-and-arbitration.md   # now executable
scripts/verify-research.sh research/<study>.md            # after correcting a study
```

The gate's checks, in order: **structure** (the template's shape), **provenance** (a `*Sources:*` block per numbered
section), **paths** (cited repo paths and figure links resolve), **citations** (by path *or* number, never half),
**manifest** (listed, with the status it claims), **figures** (every entry has a file and every image an entry).

---

## 6. Traps, paid for already

- **A `*Sources:*` block may be at most seven lines.** The checker looks six lines past the opener; an eight-line block
  reads as *no provenance at all*. This is the one failure whose message misleads — and a mechanical re-wrap of a
  chapter can produce it, which is how this session met it.
- **A sentence that quantifies over a table is a claim of its own.** 2.7's box said "none of them an address" while its
  own §1 said "one is an address bit".
- **Recompute every rate a deep dive asserts.** Four study numbers were wrong: 1 024 clocks for a 1.28 ms character
  (ten times out), "a frame and a half" for 23 ms, `FC2–FC0 = 6` for the acknowledge's function codes, and "four times
  the MFP's bus clock" for the ACIAs' `E`.
- **The `In one page` box is audited sentence by sentence.** Every one of the three chapters lost or gained something
  in its box: a pin claim, a corner count, and an absolute ("no open question").
- **The second read finds errors in counts, owners and summaries — and in claims about the *model*.** 2.9 claimed the
  model's MFP has four counters; the code has three, and Timer A is the missing one. That is the third phase in a row
  where the biggest find was a model claim wearing hardware clothes.
- **A rule you apply in one chapter must be applied to the chapters that repeat it.** 2.1 §6 carried 2.7's false pin
  sentence; it was corrected in the same commit and 2.1's audit records it.
- **A green gate can be blind.** Prove a check fires: the wrapper's four fixtures each fail for their own reason.
- **The shared tree has other writers.** Work in the worktree, `git fetch && rebase`, push, then `git merge --ff-only`
  the shared tree and assert both refs print the same sha. During this session #94's six commits landed between the
  branch point and the push, and the rebase was silent.
- **`git push | tail` hides the exit code.** A retry loop written that way never rebases: check the push's own status.

---

## 7. The next session's first three moves

1. Read 2.5–2.9 as written — they are what Part 3 must not contradict — then the studies in #110's rows, newest commit
   first, then `design/video.md`, `design/system-control-unit.md`, `design/crossings.md` §2–§3, ADR 0001 and ADR 0011.
2. Post #110's plan as one comment: five chapters, sections in order, the claims, the sources, and — the decision this
   ticket actually carries — **whether `draw-timing.py` is built now**, by which chapter, from what table.
3. Write 3.1, gate it, delegate its read while 3.2 is written; then 3.3, 3.4, 3.5. Close #110 with a resolution
   comment and put its note on #111's ticket.

*Written 2026-11-28, at the end of the session that finished Part 2: three chapters, 136 audited rows, 33 findings
fixed, four study corrections landed, one figure of a new kind, and Part 2 closed at nine chapters.*
