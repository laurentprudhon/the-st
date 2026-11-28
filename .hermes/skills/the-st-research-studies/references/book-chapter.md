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
| **manifest** | the file is not listed, or its `status` disagrees with the tree | regenerate with `scripts/generate-book-manifest.py` |

**A chapter cites in one of two ways and does not mix them.** By path (house style): the `*Sources:*` line names the
document and its section, and `Where this comes from` is the bibliography. Or by number: `[2]` is item 2 of that list,
and then every number and every entry must be cited both ways, which the gate enforces.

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
- **A chapter is 150–600 lines.** Longer means it is two chapters; shorter means the deep dives are missing.
- **Cross-links point down the book**: a Part 1/2/3 chapter never links into Part 4's code; a Part 4 chapter always
  links back to the machine chapter it models.
- **Glossary in the same commit**: a chapter that needs a term `GLOSSARY.md` lacks adds it there (and to the
  appendix), or a later reader meets a synonym and thinks it is a second thing.

## 5. Drawings

- **Timing diagrams are generated**, from a table of signals and edges carried in the chapter, by
  `book/tools/draw-timing.py` (Part 3's figure family, still to be written); the script prints the table it drew, so a
  diagram cannot drift from its text.
- **Schematic crops are cut by a script with the rectangle recorded** in `book/tools/crop-schematic.py`, which prints
  the page, the rect, the pixel size and the source's hash. Recipe, and the rotated-page trap that costs an hour:
  `references/schematic-figures.md`.
- **A generated placement sketch is unsourced geometry.** Nothing in the repository records where a package sits on
  the board, so a hand-drawn layout is an invention wearing a diagram's clothes: crop the real sheet, or source a
  position table first.
- **Every diagram declares its evidence**: measured (ledger id), derived (the arithmetic), or a datasheet's figure
  (page).
- **A diagram that only repeats a table is not drawn.** The bar is whether the reader sees an *order* or an *overlap*
  that the table hides.

## 6. Definition of done for a chapter

1. `scripts/verify-book.sh <chapter>` green, and the wrapper's fixtures still failing as they should.
2. Every numbered section has a provenance block, and every source named in it resolves.
3. `book/.audit/<the chapter's own path>.md` has one row per paragraph and zero `not found`.
4. `book/manifest.json` regenerates unchanged, and the chapter's `In one page` box is true on its own.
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
