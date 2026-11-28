# Writing a chapter of `book/`

A chapter of the book is not a study: a study argues from evidence, a chapter *states* what is known and points at the
evidence. The two failure modes are opposite — a study that hides its disagreement, a chapter that launders it — and
the procedure below exists to make the second impossible.

## 0. Before prose: the claims list

Write the audit table first, one row per claim, with the source each row will carry and no verdict yet:

| # | paragraph (§) | claim, in one line | source to cite | verdict | note |
|---|---|---|---|---|---|

A claim whose source cannot be found is **not written**. It becomes either a question for the session or, if it is a
hardware question, a row in `design/emulator-limitations.md` — never a guess in prose, and never a ticket.

**An approved plan's wording does not license a sentence the record does not carry.** When a planned claim outruns the
evidence — the plan says a register behaves one way while the register row marks that case `open` — the chapter prints
the register's state and the dependency, and the audit records that the plan was applied at its evidence's strength.
The owner approves the subject, the order and the sources; he does not vouch for the truth of a claim the sources have
not settled, and a plan summarised before the reading is exactly where an overstatement enters.

## 1. The provenance line — five forms, one per kind of claim

**One line per numbered section, not per paragraph.** The line closes the section, in italics, and covers every table
and every deep dive above it; the paragraphs inside the section are the second pass's job, not the gate's. It may wrap
onto a second line — the gate accepts both shapes, provided the italics close.

```markdown
*Sources: `research/gstmcu-silicon-implementation.md` §5.2; ledger [13].*
```

| the claim came from | the line names |
|---|---|
| a chapter of a study or a design doc | the repo path and the section — never "the GSTMCU study" |
| an external source | its ledger id, the same id the studies use |
| a drawing | the sheet, and the crop's path when a crop was read |
| the code | `path:line` |
| the book's own arithmetic or analogy | `arithmetic over §x's table (no external source)` — a source for this purpose, and it tells the reader how much to trust the paragraph |

**The label travels.** A paragraph derived from an `inferred` claim says so ("`inferred` from the RTL's comment"); an
`unknown` names its register row (`B9`); a decision says "by ruling" and cites the ADR, phrased as a decision about the
model, never as a property of the hardware.

## 2. The gate, and what each failure means

```sh
scripts/verify-book.sh                            # manifest, every chapter, then the fixtures
scripts/verify-book.sh book/part-2/2.2-the-chips.md
python3 scripts/generate-book-manifest.py --check  # manifest and the README's TOC are stale
```

| check | fails when | fix |
|---|---|---|
| **structure** | no `# ` title, no `In one page` box, no numbered `## n.` section, or the last `## ` heading is not `Where this comes from` | restore the order — `book/_template.md` is the skeleton, copy it |
| **provenance** | a numbered section carries no `*Sources:` block | cite the section, or fold the claim into one that is cited |
| **paths** | a cited repository path, or a `](figures/…)` link, does not resolve | open the file and find the right section; a renumbered § is the usual cause. Paths in the `tos1x` and EmuTOS trees are external — listed, never resolved |
| **citations** | a `[n]` has no entry, an entry is never cited, or a chapter half-uses numbering | cite by path **or** by number, never a mixture: drop the numbering or complete it |
| **manifest** | the file is not listed, or its `status` disagrees with the tree | `python3 scripts/generate-book-manifest.py` — one run rewrites `manifest.json` and the README's TOC and flips a new chapter's row from `planned` to `written`; run it before the gate, not after |

**A chapter cites in one of two ways and does not mix them.** By path (house style): the `*Sources:*` line names the
document and its section, and `Where this comes from` is the bibliography. Or by number: `[2]` is item 2 of that list,
and then every number and every entry must be cited both ways, which the gate enforces.

**A `*Sources:*` block may be at most seven lines.** The checker looks for the closing italics only six lines past the
opener, so an eight-line block reads as *no provenance line at all* and the section fails a check it satisfies — the
one failure whose message is misleading. Wrap at seven lines and merge the citations if a rewrite runs long.

**The gate is proven by fixtures, not by passing it.** The wrapper runs four fixtures that must each fail for their own
reason, and a new check gets negative-tested on a real chapter by copying the file where its paths cannot resolve. The
defects worth catching are the ones a green run cannot see.

## 3. The second pass — a different reader, a verdict per paragraph

The writer's re-read finds typos, not overstatements. The second pass is a separate read of the finished chapter with
the named source open beside it, by a session that has not committed to the sentences (a delegated reader counts).

Verdicts, and what each one obliges:

- **`found`** — the source says it. Nothing to do.
- **`overstated`** — the source says less (`seldom` became `never`). Soften the sentence to the source's strength.
- **`wrong source`** — true, but not in the place cited. Re-point it; do not drop the citation.
- **`not found`** — the source does not say it. **Cut the paragraph or re-source it.** A `not found` is never softened
  into `overstated` to save the sentence.

Every paragraph gets a row; the table is committed at `book/.audit/<the chapter's own path>.md` — a parallel tree, so
a chapter directory holds chapters and nothing else. A chapter with a `not found` row is not done, whatever the gate
says.

- **Brief the delegated reader like a checker, not a reviewer.** Give it the chapter path, the source list, the known
  trap (a *reading* quoted against a study's adjudication, and a stale study against a design file's correction), and
  demand exactly three things: one row per paragraph, the source's **exact words** in the note of every row that is not
  `found`, and the table plus the short lists and nothing else. A reader allowed to summarise summarises. Expect 60–90
  rows for a 300-line chapter; a table of twenty means it read the section headings.
- **A claim covered by a section's `*Sources:*` line is not thereby supported.** The line names five documents; each row
  must point at the one section that actually says the thing. Check every non-`found` verdict yourself in the file
  before acting on it — the rows are self-reports, and `wrong source` is the one to open first, because fixing it
  changes a citation and a sentence at once. Expect a reader to misread your own figure or a colour-coded table; that is
  a note for you, not a defect in the chapter.
- **The audit file closes with what changed and what it could not settle.** Three parts: the verdict table,
  `## What this audit changed` (one line per fix: the paragraph, and what it now says), and `## What this audit did
  not settle, and where it is recorded`. A corrected row's verdict is written **`overstated → fixed`** (or
  `wrong source → fixed`, `not found → fixed`) rather than overwritten with `found`: the file's value is the record of
  what the second read caught, and a clean table from a visibly repaired chapter reads as a fabrication.
- **Audit the summary box against the body, not the other way round.** The `In one page` box is where an unsourced
  claim survives longest: it restates the chapter at a level where nobody re-checks it, and both a checker and a
  reader meet it first. Every sentence in the box must be a compression of a row below; a box asserting "two devices
  may take the bus" while §7 says one is the defect a paragraph-level read walks past.
- **A claim restated from another chapter, or from a study's older section, is where a topology error hides.** The
  substantive finds are rarely the new prose: they are a summary line copied from a document a later correction
  overtook — a "bus master" whose chip has no address lines, a fetch described from the wrong end. For every
  paragraph that restates somebody else's conclusion, open the design file's `Correction — ` blocks and the study's
  `## Conflicts`, and give those rows a second look even when the citation already looks right.
- **A retired number is never offered as the reader's own arithmetic.** "Not the ~309 a reader might compute from the
  visible lines" keeps the project's superseded figure and attributes it to the reader. State the fact (313) and
  stop; where an old value is genuinely in circulation, name the consequence, never the count you retired.
- **Check the chapter against itself, not only against its sources.** Two paragraphs that disagree is a defect even
  when each citation is right: a summary sentence that resolves what a later section marks `unknown`, a prose count
  that contradicts the table three lines down ("24 address lines" over a table of `A1–A23`), a range whose end is not
  the last register named beside it. Read the `unknown` rows and every stated count twice — once against the source,
  once against the chapter. **Recompute every rate a deep dive asserts** (words per slot, pixels per group, groups per
  line) from the chapter's own counts: a ratio written from intuition rather than division is the error a reader is
  least likely to catch, and a deep dive is exactly where it survives, because nothing in the prose contradicts it.
- **A sentence that quantifies over a table is a claim of its own.** "Every write lands in one chip or the other",
  "each register has its own latch", "all three are word registers": one row that breaks the quantifier falsifies it.
  Check each such sentence against the table beside it, and put the exception in the sentence rather than in a
  footnote.
- **A claim two chapters share is corrected in both, in one commit.** The second read of one chapter is where a
  sentence copied from an earlier chapter is caught — "left and right are one sample apart" was in 2.1 §4 and in the
  new 2.6 §4, and it was wrong in both, because the byte clock runs at twice the sample rate. Before finishing, grep
  `book/` for the sentence you have just written, fix every copy, and record the correction in the *earlier*
  chapter's audit as well as the new one's: the book must not hold two answers, and a dated note in one audit is
  what says the older chapter was revisited.
- **An emulator is a witness, not a document.** A claim whose only support is a working emulator's behaviour is
  `implemented`, and the chapter must say so; it may not be promoted to a hardware reading by dropping the label.
  Two shapes recur: a **range** copied from the model (`$FF8A00–$FF8A3F`, the walking skeleton's decode span, against
  the part's last register at `$FF8A3D`), and a **mechanism** spelled out from a dispatch table ("the chip is decoded
  on the address lines above them") that no drawing states. Both become `inferred` with the witness named, or go.
  This is also the trap to hand the delegated reader by name, since it cannot know which of the chapter's sources is a
  document and which is a program.

## 4. The chapter file

The skeleton is `book/_template.md` — copy it, do not retype it, and keep the headings in its order (the gate checks
the order):

```markdown
# 2.2 — The chips

<one line: the question the chapter answers, in the reader's words>

> **In one page.** Five to eight sentences, true if the reader reads nothing else. No claim may survive only here:
> if it matters it appears again, sourced, below.

## 1. <section>

<prose: the claim in the first sentence, then its evidence.>

> **Deep dive — <topic>.** The pin table, the micro-state listing, the timing arithmetic: what an implementer reads
> and a casual reader skips.

*Sources: `design/<file>.md` §n; `research/<study>.md` §n; ledger [1], [2].*

## Where this comes from

1. `research/<study>.md` §x — what it settles here
2. ledger [n] — title, url
```

- **No stub chapters.** A chapter exists as a file when it has prose; until then it is a `status: planned` row in
  `book/manifest.json`, because an empty file a reader can open is a lie with a filename.
- **The manifest's title is not the H1.** It is derived from the file name (`2.5-subsystem-video.md` →
  `Subsystem video`), so a chapter whose `# ` title reads differently is not a drift the gate sees, and renaming one to
  match the other is not work; the file name is what the generator and the README's TOC follow.
- **A chapter is 150–600 lines.** Longer means it is two chapters; shorter means the deep dives are missing.
- **Cross-links point down the book**: a Part 1/2/3 chapter never links into Part 4's code; a Part 4 chapter always
  links back to the machine chapter it models.
- **Say who owns a fact, in the chapter that is not its home.** A chapter adjacent to one sharing its ground opens by
  pointing back at it ("2.1 §2 groups these wires; this chapter names them") instead of re-grouping the same material
  a second way, and a forward reference is phrased as ownership — "2.4 owns that list" — never as though the chapter
  were written. A link to a planned chapter is a promise about the map, and the map is the only place that may make
  it.
- **Glossary in the same commit**: a chapter that needs a term `GLOSSARY.md` lacks adds it there (and to the
  appendix), or a later reader meets a synonym and thinks it is a second thing.

## 5. Drawings

- **Diagrams are generated**, from tables carried in the chapter, by a script in `book/tools/` that prints the table it
  drew, so a diagram cannot drift from its text: `draw-blocks.py` for a block diagram or an address map (`blocks` and
  `edges` fences in the chapter, layout in the script, geometry audited arithmetically) and `draw-timing.py` for Part
  3's signal diagrams (still to be written). Recipe and the audit's failure modes: `references/schematic-figures.md`.
- **Schematic crops are cut by a script with the rectangle recorded** in `book/tools/crop-schematic.py`, which prints
  the page, the rect, the pixel size and the source's hash. Recipe, and the rotated-page trap that costs an hour:
  `references/schematic-figures.md`.
- **A generated placement sketch is unsourced geometry.** Nothing in the repository records where a package sits on
  the board, so a hand-drawn layout is an invention wearing a diagram's clothes: crop the real sheet, or source a
  position table first.
- **Every diagram declares its evidence**: measured (ledger id), derived (the arithmetic), or a datasheet's figure
  (page).
- **A diagram that only repeats a table is not drawn.** The bar is whether the reader sees an *order* or an *overlap*
  that the table hides. Proportion counts as an order: a to-scale map of an address space shows how much of it a
  window is, which a range table cannot.
- **A figure the plan held as conditional is dropped when it cannot be verified, not shipped.** "Optional, only if the
  crop reads at 300 dpi" makes the check part of the work: with no way to confirm the rectangle's legibility (no
  renderer, or the sheet already carries a figure), there is no figure, the section carries the fact in prose, and the
  commit message says which figure was planned and why it was not drawn. An unchecked crop is worse than none, because
  its caption asserts things about pixels nobody read.

## 6. Definition of done for a chapter

1. `scripts/verify-book.sh <chapter>` green, and the wrapper's fixtures still failing as they should.
2. Every numbered section has a provenance block, and every source named in it resolves.
3. `book/.audit/<the chapter's own path>.md` has one row per paragraph and zero `not found`.
4. `book/manifest.json` regenerates without a further change — a new chapter's row is flipped to `written` by that
   same run — and the chapter's `In one page` box is true on its own.
5. The glossary is in sync, and any disagreement with a study has been fixed in both, with a date.

## Figures — fetch, crop, or place a request

A picture is sourced like a claim, and there are only three ways for one to enter the book:

- **`book/tools/fetch-figure.py <target> "<Commons title>" --note "<what it shows>"`** for a photograph or
  screenshot: it pulls a 1600 px rendition and writes the provenance entry itself (Commons title and page, licence,
  author, retrieval date, sha256). A picture cannot arrive without a record. Commons rate-limits hard — the script
  backs off, and a batch of eight figures takes a couple of minutes.
- **A crop of a document in the tree** (Atari's drawings) goes through a script in `book/tools/` that records the
  rectangle and hashes the source, like `crop-schematic.py` does for 2.2.
- **A capture that does not exist yet** is a *request*, not a wish: add an entry to `book/<part>/figures/REQUESTS.json`
  (id, file, title, size, and a spec detailed enough for another machine to produce it) and run
  `book/tools/make-placeholder.py` to generate the placeholder image the chapter links to. The book compiles while the
  figure is pending, the frame states what must be captured, and the request list is the work order.

Check a photograph's *subject* before trusting its caption: Commons titles are unreliable, and a file named for an STE
held a 1040ST with a legible badge. If the picture is not what the chapter needs, caption it as what it is or request the
right one — never narrate the discrepancy in the chapter (§5).
