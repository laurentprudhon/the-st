# Handoff — the book, after Part 2B: eleven chapters, and what Part 2C inherits

**Read in this order**: `docs/handoffs/documentation-phase.md` (the phase brief — the chapter map, the source
policy, the tickets) · this file (the state, the rulings, and what #109 must not redo) · `book/README.md` (what the
reader sees).

**State at `56343a1`**: eleven of 44 chapters are written — 1.1–1.5, 2.1–2.6 — each with its audit in
`book/.audit/part-N/`, the gate is green, and **#108 is closed**. Its closure comment is the record of what was
written and what the second reads caught; the plan comment carries a dated "As written" block for the three
claims that changed while writing. **#109 (Part 2C: 2.7 disk, 2.8 controllers, 2.9 interrupts) is open and
unblocked**, with a note comment carrying the three things that carry into it.

---

## 1. What exists, precisely

| thing | where | state |
|---|---|---|
| the phase brief | `docs/handoffs/documentation-phase.md` | 44 chapters in six parts + 4 appendices; §0 the plan rule, §5 the source rules, §6.3/§6.5 the drawing rules |
| the book | `book/` | `README.md`, `_template.md`, `manifest.json` (generated), `part-1/` 1.1–1.5, `part-2/` 2.1–2.6, `figures/`, `tools/` |
| the audits | `book/.audit/part-N/<chapter>.md` | one per written chapter: a verdict per paragraph, what the second read changed, and what it did not settle |
| the gate | `scripts/verify-book.sh` → `scripts/check-book-sources.py` | green; six checks per chapter, four fixtures that must fail, and the figure-manifest check in both directions |
| the manifest | `book/manifest.json` | generated from the brief's §3 tables; asserts 44 / 5+9+5+8+7+10 / 4 |
| pending captures | `book/part-1/figures/REQUESTS.json` | 8 requests, each with a placeholder in place — the owner's |

**What 2.5 and 2.6 are**: 2.5 the video path's two owners — the controller's counter, its one-word-per-slot
delivery and its four-word buffer, the display chip's 4×16 array and always-four-word transfer, the reload rule
(four loads *and* sixteen pixel clocks), the three modes, the palette's 1-8-4-2 rotation, the three scroll
registers — and 2.6 the two sound sources: the PSG's sixteen formula registers on a 2 MHz net, the sampled path's
base/count/top, `SREQ`/`*SLOAD` and the byte split, the blanking timetable, and the analogue tail at register level.
Neither has a figure, both for the same reason: the drawing each would want is a timing diagram, which belongs to
3.2 and needs `draw-timing.py`.

---

## 2. The rulings that now decide arguments

1. **The book describes one machine in one configuration** (owner, 2026-11-28, on #107) — no variant talk in
   Part 2; the variant record stays in `design/board-inventory.md` §6.
2. **Part 2 is cut by purpose**: 2.1 the functional map, 2.2 the catalogue, 2.3 the pins, 2.4 the addresses, 2.5
   and 2.6 the behaviour of the two subsystems whose registers 2.4 lists, 2.7–2.9 the rest of the outside world.
3. **A figure is drawn from the text**, by `draw-blocks.py`, from a fenced table in the chapter; the layout lives in
   the script and the script audits its own geometry.
4. **The plan is one document.** A ruling that reshapes it PATCHes the same comment; #108's now opens with an "As
   written" block naming the three claims that changed during writing, so a later session does not quote a stale
   promise.
5. **A register row outranks a study, and a plan's wording is not evidence.** #108's plan said a mid-frame `top`
   write takes effect at the next boundary; row **G4** records that as `open` — the memo says when the base and top
   take effect and not what a write inside a frame does — so the chapter prints `open` and the probe. The study's
   §4 reads the memo as settling it; the row was written later and does not.

---

## 3. What is next — #109, and what it must not redo

Three chapters on one plan: 2.7 the disk path (the controller, the DMA controller's sixteen-byte burst, one sector
from command to byte clock), 2.8 the controllers (the IKBD link, the ACIAs, the ports, the paddles and the pen),
2.9 the interrupts (`GPIP`, the event selector, the `IPL` encoder, `IACK`).

- **The window table is 2.4's, the delivery and ownership split is 2.5's and 2.6's, and 2.1 already carries the
  disk-and-DMA summary in one section.** Part 2C takes *behaviour*: a sector, a keypress, an interrupt from source
  to vector. A chapter that re-lists a window or re-tells the map has been written for the wrong reader.
- **Post the plan on #109 and wait** (brief §0). The owner reads it against the newest study first, then `design/`.
- **The trap that cost 2.6**: a sentence copied from an earlier chapter carries the earlier chapter's errors.
  Before finishing a chapter, grep `book/` for any sentence you have written that a previous chapter also makes.

---

## 4. The open items, in the order they will bite

1. **Sound's three open rows**: the FIFO's depth (`unknown`, S7), the counter's increment instant (`open`, G7), and
   the mid-frame rewrite of `top` (`open`, G4). 2.6 names all three with their probes.
2. **The sample mode register's owner** (`$FF8920`/`$FF8921`) is open in `design/video.md` §10 point 5; 2.4 lists it
   in the sound window and picks neither, and 2.6 says the seam is Sound's to close.
3. **The colour ladder's per-bit weights** are `open` (S5) and nothing depends on them: the model stops at the
   digital pin.
4. **`$FF8600` — the record and the witness disagree** (D1). 2.4 names both and picks neither; 2.7 must not settle
   it in passing.
5. **The RAM window above 1 MB is `open`** (M8). Same rule.
6. **The eight captures** are the owner's, and a landed file means deleting the placeholder wording from the
   chapter and re-running the gate.
7. **The analogue tail's signal level is unwritten everywhere in our record.** Describing the filter or the mixer at
   signal level is a reading of the board article's schematic, planned on its own.

---

## 5. Commands

```sh
scripts/verify-book.sh                                    # the gate: manifest, six checks, four fixtures
scripts/verify-book.sh book/part-2/2.7-subsystem-disk.md  # one chapter, while writing
python3 scripts/generate-book-manifest.py                 # after adding a chapter file (status -> written)
python3 scripts/generate-book-manifest.py --check         # the gate runs this first

book/tools/draw-blocks.py --list book/part-2/2.1-the-machine-as-components.md
book/tools/draw-blocks.py book/part-2/2.7-subsystem-disk.md
```

The gate's checks, in order: **structure** (the template's shape), **provenance** (a `*Sources:*` block per
numbered section), **paths** (cited repo paths and figure links resolve), **citations** (by path *or* number, never
half), **manifest** (listed, with the status it claims), **figures** (every entry has a file and every image an
entry — in *every* `*/figures/`, whether or not it already had a manifest).

---

## 6. Traps, paid for already

- **A `*Sources:*` block may be at most seven lines.** The checker looks six lines past the opener for the closing
  italics; an eight-line block reads as *no provenance at all*. This is the one failure whose message misleads.
- **A sentence that quantifies over a table is a claim of its own.** "Every write lands in one chip or the other"
  was false for `$FF8265`, which two chips answer; "every one of the sixteen registers is a division" was false for
  the mixer and the shape field. The table three lines down falsifies it.
- **Recompute every rate a deep dive asserts.** 2.5's first draft claimed one word per four clocks was one word per
  sixteen pixels "and therefore the same rate"; the fetch and the shift path match in average rate only because a
  group is four words. The arithmetic is part of the claim.
- **The `In one page` box is audited sentence by sentence.** Both chapters had a box that under-counted what is
  open, and 2.6's box promised two open questions while the chapter carried four.
- **The second read finds errors in counts, owners and summaries, not in the new prose.** Fifteen overstatements
  across the two chapters: which chip owns the buffer, whether `$FF8261` exists, how many bytes apart the stereo
  pair is, how many things are declared approximate. Delegate it, brief the reader as a checker, and demand the
  source's exact words for every non-`found` row.
- **A rule you apply in one chapter must be applied to the chapters that repeat it.** The byte-clock correction was
  made in 2.6 and had to be made in 2.1 as well, in the same commit, with a dated note in 2.1's audit.
- **A green gate can be blind.** When a check matters, prove it fires: the wrapper's four fixtures each fail for
  their own reason, and a new check gets a negative test on a real chapter.
- **The manifest's title is not the H1.** It is derived from the file name, so a chapter whose `# ` title reads
  differently is not drift the gate sees.
- **The shared tree has other writers.** Work in the worktree, `git fetch && rebase`, push, then `git merge
  --ff-only` the shared tree and assert both refs print the same sha. During this session a concurrent FDC commit
  (`caef8d1`) landed between the branch point and the push, and the rebase was silent.

---

## 7. The next session's first three moves

1. Read 2.1 §6, 2.4 §4 and 2.5/2.6 as written — they are what 2.7–2.9 must not contradict — then the studies in
   #109's rows, studies first and `design/` second.
2. Post #109's plan as one comment: three chapters, sections in order, the claims, the sources, the figures (one
   sector as a timetable is a candidate for `draw-timing.py`, which does not exist yet — say so rather than
   promising a picture).
3. Write 2.7, gate it, delegate its read while 2.8 is written; then 2.9. Close #109 with a resolution comment, and
   patch the plan with an "As written" block if any claim moves under the evidence.

*Written 2026-11-28, at the end of the session that wrote Part 2B: two chapters, 71 audited paragraphs, fifteen
overstatements fixed, one correction landed in an earlier chapter, and no figure, for a reason.*
