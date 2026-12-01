# Brief for a delegated second reader

Copy this into the delegated task's `context`, replace `<repo>`, `<chapter path>` and the source list, and keep the
goal paragraph as the task's `goal`. The reader is a **checker**, not a reviewer: it judges each paragraph against one
named section and returns a table, nothing else.

---

Repo: `<repo>` (read only — do not modify anything).

The chapter is `<chapter path>`, a chapter of a technical book about the Atari 1040STE as this project models it.
House rules:

- It cites by repository path plus section (`research/x.md` §3.4), never by number.
- Labels: `documented` (a primary source says so), `derived` (arithmetic over counted facts), `inferred` (a
  re-implementation or a careful reader implies it), `implemented` (an emulator does it — a witness, never a
  document), `unknown` (nobody knows; the register row is named).
- The chapter must state what is true, not how it was found out: it may not narrate a correction or a disagreement
  between documents, but it must label an `unknown` and name its register row.

Sources it names, to open at the section quoted:

- `<research/study.md>` (§x, §y)
- `<design/file.md>` (§n)
- `<docs/adr/00NN-….md>` (§n)
- `book/part-2/<adjacent chapter>.md` (§n)
- `design/emulator-limitations.md` (rows `<ID>`, `<ID>`)

Known traps, given by name because you cannot otherwise tell the source kinds apart:

1. `design/board-inventory.md` is a *reading*; where a study adjudicated a direction, a pin or a number, the study's
   value is the one to print.
2. Design files carry dated `Correction — ` blocks at the head and `## Corrections` sections at the end; they
   overturn older prose in the same file.
3. A study's `## Conflicts in the record, adjudicated` outranks anything stated earlier in the same study.
4. An emulator (`hatari/src/...`) is a witness: a claim resting only on it must be labelled `implemented`.
5. A section's `*Sources:*` line names several documents; that does not support each paragraph. Each row must name
   the one section that actually says the thing, and say when it does not.
6. Check the chapter against itself: two paragraphs that disagree, a count contradicted by a table, or a summary
   sentence that resolves what another section marks `unknown`, are defects even when each citation looks right.
   Audit the `In one page` box sentence group by sentence group.
7. Where the chapter marks a question `open` or `unknown`, judge whether it says so honestly and whether any other
   paragraph quietly answers it anyway.
8. **If the chapter carries generated figures, the fences are the picture's claims.** Read each ```grid``` /
   ```signals``` / ```figure``` fence pair against the state table the prose cites (a state is half a clock; the
   operation's own width is a rule, not a habit), run the tool on a **copy** of the tree
   (`python3 book/tools/draw-timing.py <chapter>`), and report separately: does the chapter **embed** each figure
   (`![…](figures/…svg)` — a manifest entry with no reference is a figure nobody sees), does each caption match the
   segments it labels, and does any drawn stretch have a visible cause (a wait state is an answer arriving late, not a
   window held long).

Output — nothing else: a markdown table with the header
`| # | § | claim, in one line | source named | verdict | note |`, one row per prose paragraph in reading order (the
box first, then each numbered section, each Deep dive as its own row, and one row per table), then `## Counts`
(paragraphs read, rows, verdict tally) and `## The three you would fix first` (at most three rows, by number, one
line each). Verdicts are exactly `found`, `overstated`, `wrong` (the claim contradicts the source outright),
`wrong source`, `not found`; `not found` means the source does not say it at all and is a finding, not a rounding
error. **Do not invent verdict words** — a claim the source supports more weakly than the chapter prints it is
`overstated`, a count that does not come out is `wrong`, a citation one section off is `wrong source`; a sixth word is
a verdict nobody downstream can add up, and it will have to be mapped back onto these five by hand. In the note of
every row that is not `found`, quote the source's own words (the chapter's, for a wrong-source
row). One or two lines a note. Close with `## Left to other chapters` — a contradiction this chapter surfaces but does
not own (a neighbour's unit, order or label) belongs there and is filed, not fixed. **Compute `## Counts` from your
own table's cells**, one pass over the rows, never from an impression of the read.

---

Goal: perform the second-pass audit of `<chapter path>` and return the verdict table. Do not edit any file. Read the
chapter as written, then for every paragraph open the specific source section it relies on and judge it.
