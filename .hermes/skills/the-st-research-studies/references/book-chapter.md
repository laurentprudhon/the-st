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
not settled, and a plan summarised before the reading is exactly where an overstatement enters. **Its section numbers
are as unchecked as its claims**: a plan citing `design/system-control-unit.md` §11 for the sound slot budget is
pointing at the refresh period — the budget is in §4 — so open every cited § while reading, and fix the chapter's
source line without ceremony.

## 0b. The plan comment — the shape that gets approved

The plan is a file posted as **one** comment on the ticket that owns the chapters and answered there
(`gh api -X POST repos/<owner>/<repo>/issues/<n>/comments -F body=@plan.md`; read the thread with
`gh api repos/<owner>/<repo>/issues/<n>/comments -q '.[].body'` — `gh issue view --comments` can fail on the
project-card fields). Its sections, in this order, are what the owner reads:

1. **The reading list and the stop.** "Read for this plan: the ticket's rows, then the studies …, then `design/` …, and
   the written neighbours. Nothing is written until you answer." It shows the order he checks in, and that §0 is
   being obeyed.
2. **The splits, one line each.** For every neighbour — the earlier chapter of the same part, the design record, the
   part that owns the timing numbers, the software part — what it owns and what this chapter therefore will *not*
   repeat. This is the section that draws the corrections, because a chapter's real defect is usually that it re-tells
   a neighbour's material.
3. **One table per chapter**: `§ | the claim (the number inside the sentence) | the sources it names (path and §) | figure`.
   A row is a paragraph of plan: specific enough that a later session could write the paragraph from it, and falsifiable
   by the owner against his memory of the record.
4. **A figure decision per chapter with its reason** — "no figure: the drawing this wants is a timing diagram and the
   tool does not exist yet" — never silence, and never a promise dressed as a plan. (Since #110 both tools exist:
   `draw-blocks.py` and `draw-timing.py`.)
5. **The register rows, checked before the prose**: which rows will print `open` (named), which belong to another
   chapter and are pointed at rather than settled, and which a datasheet sentence closes.
6. **"What I need from you"** — three to five decisions, each with the consequence of its options rather than a menu,
   and a recommendation.
7. **"What this plan does not do"** — the exclusions, in the neighbours' vocabulary.
8. **The defaults stated once** ("three chapters on one go, the command table by family, the drive states in §6"), so
   that a one-word go is actionable.

**The answers come back as a numbered list, and they are recorded in the same comment.** PATCH a dated
`Rulings — owner` block to the head of the plan (which of the questions was answered and how, one line each), edit the
rows a ruling changed — a figure the plan refused, a table the plan shaped differently — and only then write the first
word of prose. A ruling block added *after* the chapters is a second document that reads as a correction of one that was
never approved.

**A second-hand summary of a row is a pointer, not the row.** A handoff's line about a register row, a ticket body and
an earlier plan's "As written" block all lag the file they summarise — a handoff called one row a live disagreement
while the row itself read `documented`. Open the row before planning around the summary; where they differ the row
wins, and the plan says which it followed.

**No answer is not approval.** With the plan posted and no reply, do only the work that cannot be invalidated — gate
`book/` at the base commit and confirm the wrapper's fixtures still fail, read the sources the plan promises — then
report the comment's link and stop. Writing the chapters to "save time" is the one move this rule exists to prevent.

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
| **paths** | a cited repository path, or a `](figures/…)` link, does not resolve | open the file and find the right section; a renumbered § is the usual cause. Paths in the `tos1x` and EmuTOS trees are external — listed, never resolved. **The check resolves files and figure links only — a `§` number is never validated**, so a chapter can be green with a citation whose section does not exist or does not say the thing: open every cited § yourself, and expect the second read's `wrong source` rows to be exactly that |
| **citations** | a `[n]` has no entry, an entry is never cited, or a chapter half-uses numbering | cite by path **or** by number, never a mixture: drop the numbering or complete it |
| **manifest** | the file is not listed, or its `status` disagrees with the tree | `python3 scripts/generate-book-manifest.py` — one run rewrites `manifest.json` and the README's TOC and flips a new chapter's row from `planned` to `written`; run it before the gate, not after |

**A chapter cites in one of two ways and does not mix them.** By path (house style): the `*Sources:*` line names the
document and its section, and `Where this comes from` is the bibliography. Or by number: `[2]` is item 2 of that list,
and then every number and every entry must be cited both ways, which the gate enforces.

**A `*Sources:*` block may be at most seven lines.** The checker looks for the closing italics only six lines past the
opener, so an eight-line block reads as *no provenance line at all* and the section fails a check it satisfies — the
one failure whose message is misleading. Wrap at seven lines and merge the citations if a rewrite runs long.

**Never run a bulk re-wrap over a finished chapter.** A mechanical pass that joins and rewraps long prose lines also
rewraps every `*Sources:*` continuation line; a block that grows to eight lines then fails a check the section
satisfies, so a cosmetic tidy-up reads as a provenance failure — or, if nobody re-runs the gate, ships one. Rewrap only
the paragraph you edited, and re-run the gate straight after it.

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
  `found`, and the table plus the short lists and nothing else. A reader allowed to summarise summarises. **One row
  per prose paragraph, and a paragraph here is five to seven lines**: a 250–300-line chapter with seven sections and
  its deep dives is 30–45 rows, so a table of twenty for that size means it read the section headings, and a table
  that matches the paragraph count is the audit you wanted. `templates/second-reader-brief.md` is the brief this
  project reuses — copy it and fill the chapter path and the source list.
- **Do not edit the chapter while its reader is running.** A reader that sees the file change mid-pass returns rows
  judged against two versions of the same paragraph; one reported the edit and re-read the current text, the next will
  not. Post the finished file, let the reader answer, then apply its findings — the fixes belong to a later step than
  the read, and the audit records both.
- **A study's own figure can be the wrong one, so recompute it there too.** The `overstated` rows are the chapter's;
  the arithmetic under them often is not. Check the number the study prints, not only the chapter's copy of it: a bit
  time quoted as a character time, a frame count done by eye, a function code confused with a level, and a clock
  compared against the wrong reference have all been found in finished studies this way. The book then prints the
  corrected value **and the study carries the correction with a date**, because every later chapter quotes the study.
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
  may take the bus" while §7 says one is the defect a paragraph-level read walks past. **Audit the box's counts too**:
  how many rows are open, how many corners a command set has, how many parts own a step — a count written from memory
  contradicts the register while every cited sentence around it is right. Count the rows in the table the box
  summarises, then write the number.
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
  what says the older chapter was revisited. **A source line is copied as readily as a sentence**: when a row reads
  `wrong source`, grep `book/` for the citation string before repairing one file — the same path and § are usually
  named in an earlier chapter for the same claim, and neither gate can see it, because a path check tests that the
  file exists and never that the section says it.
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

## 4b. Editing prose you have already written

A chapter is hand-wrapped and half of it sits inside `>` blockquotes, so an exact-string replace fails on a sentence
you can see on the page: the wraps differ from your draft, and a blockquote's `> ` falls where the search expects a
space. Three failed assertions in one session is what doing it by eye costs. Match on whitespace instead:

```python
import re
JOIN = r"(?:\s+>?\s*|\s*>\s+)"          # a wrap, optionally across a blockquote marker

def norm_replace(text, old, new):
    rx = re.compile(JOIN.join(re.escape(w) for w in old.split()))
    m = rx.search(text)
    assert m, "MISS: " + old[:60]        # never a silent no-op
    return text[:m.start()] + new + text[m.end():]
```

- **Read the file, then edit from the text the read returned.** `read_file` the chapter before writing the pairs: a
  replacement composed from your draft fails on a paragraph you can see on the page, and the copy on disk is the only
  anchor that matches.
- **Apply the pairs in one script that writes after each success and prints `N applied, M failed`.** All-or-nothing is
  right for two or three pairs and wrong for a dozen: one remembered phrase then discards every pair that had already
  matched, and a dozen-pair batch costs four runs to the same miss. A per-pair write never leaves a half-applied
  replacement — each pair is whole — and the printout is the ledger of what landed.
- **Anchor on a short opening and a short closing phrase and let the regex take the middle**: `re.escape(start) + r".*?"
  + re.escape(end)` with the join pattern above for the wraps in between, asserting exactly one match. A
  whole-paragraph anchor inherits every wrap of that paragraph, and two short phrases from it are easier to get right
  than one long quotation.
- **Take the anchor from the file, not from your draft.** The pair that fails is the one whose wording you remembered;
  re-open the paragraph, copy the sentence out of it, and retry once.
- **A `(old, new)` list is not a place to be clever with ordering.** Two pairs whose spans overlap silently cancel each
  other's work; when a fix rewrites a paragraph that a later fix also touches, merge them into one pair.
- **Finish with the gate and a grep for the new sentence.** A replace that matched a different paragraph than the one you
  meant leaves a green chapter still carrying the old claim.

## 5. Drawings

- **Diagrams are generated**, from tables carried in the chapter, by a script in `book/tools/` that prints the table it
  drew, so a diagram cannot drift from its text: `draw-blocks.py` for a block diagram or an address map (`blocks` and
  `edges` fences in the chapter, layout in the script, geometry audited arithmetically) and `draw-timing.py` for a
  timing diagram (`grid`: clocks, phase width, window, slot; `signals`: row, lane, from, to, level, and optional
  `pitch`/`count` for a cadence; `figure`: title, note). The timing tool fills every gap a lane's table leaves with
  level 0 — *a lane is low unless the table says otherwise* — and its audit is fatal on an edge off the phase grid,
  two lanes on one row, a repeat past the line, and a label on a lane. Recipe and the audit's failure modes:
  `references/schematic-figures.md`.
- **A figure draws only what has a number.** A lane whose instant the record marks `derived` or `unknown` does not go
  into the picture: 3.2's `HBL` was dropped because the only figure was "on cycle 512", and its word strobes carry a
  caption saying their start is a drawing convention. An instant invented to complete a waveform reads as a claim.
- **Read the picture against the prose, not only against itself.** 3.2 shipped a `BLANK` lane drawn on `DE`'s edges
  while the paragraph above it had blanking released at 28 — the table, the script and the writer agreed with each
  other and with neither the source nor the chapter. The script's arithmetic cannot catch it and neither can a
  proofread of either one alone: open the rendered figure beside the paragraph it illustrates.
- **Render it and look at it before it ships**, at the SVG's own width — a screenshot taken in a narrower viewport
  crops the right-hand third and reads as a missing waveform.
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

## 7. Closing the ticket, and the brief for the next session

A chapter is finished when its ticket is closed and the next session can start without re-deriving this one.

1. **Regenerate, gate the whole book, then commit.** `python3 scripts/generate-book-manifest.py`, then
   `scripts/verify-book.sh` across every chapter: a per-chapter run proves neither the manifest nor the figure check.
2. **Say in the commit message what the second read caught** — the row and verdict counts, `not found` at zero, and
   any correction landed in an earlier chapter. That message is the only place the audits are summed.
3. **Push under the other-writers rules** (SKILL.md: worktree, rebase, `--ff-only` into the shared tree, both refs
   printing the same sha).
4. **PATCH the plan comment with an "As written" block** when the evidence moved a planned claim — never a second
   comment. It names each claim that changed, what the chapter now says, and why the record won; the plan is what the
   next session quotes, and a stale promise costs more than a corrected one.
5. **Post one resolution comment on the ticket**: the chapters with their section and line counts, what the audits
   found, the open rows by register name, the rulings applied, and one paragraph on what the next ticket must not
   redo. Close it, and put that same note as a comment on the *next* ticket — its session reads its own body first and
   will not open the closed one.
6. **Write the next handoff** (`docs/handoffs/book-after-part-<x>.md`): the state at the pushed sha, what exists, the
   rulings that now decide arguments, the next ticket, the open items in the order they will bite, the commands, the
   traps, and the next session's first three moves. It is a dated record and is never rewritten later; it stays short
   because the durable traps live here in this file.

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
