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

**An older prose page in the tree is the previous edition of the chapter, not a source.** A tutorial or a hardware
note written for the core's author carries no `*Sources:*` line, so it can be quoted for neither a fact nor a
structure: re-source every claim from the manual, the study or the corpus, and where the chapter's value moves a
claim on that page, correct the page in place with a date — it is the page an ADR sends a reader to, and a chapter
that cites it is a chapter that has not read its own sources. **Its numbers are the first thing to distrust**: an
epoch-1 page files calls under the wrong trap and the wrong number (`Malloc` as "GEMDOS function 72 / TRAP #14", where
72 is `$48` and goes through trap 1), so take the *promise* from the page and the number, the dispatch and the
implementation from the tree. The plan's splits section names that page explicitly,
otherwise the chapter silently becomes a second copy of the page it was meant to replace. **The plan's row is where
that page's wording enters first**: a row is written faster than a chapter and the page is the nearest prose, so a row
copied from it carries the error into the plan, the chapter inherits it, and the second read then has to repair the
plan's `As written` block as well as the sentence. Write each row from the primary source at the moment you write the
row, not from the page you read last.

**An approved plan's wording does not license a sentence the record does not carry.** When a planned claim outruns the
evidence — the plan says a register behaves one way while the register row marks that case `open` — the chapter prints
the register's state and the dependency, and the audit records that the plan was applied at its evidence's strength.
The owner approves the subject, the order and the sources; he does not vouch for the truth of a claim the sources have
not settled, and a plan summarised before the reading is exactly where an overstatement enters. **Its section numbers
are as unchecked as its claims**: a plan citing `design/system-control-unit.md` §11 for the sound slot budget is
pointing at the refresh period — the budget is in §4 — so open every cited § while reading, and fix the chapter's
source line without ceremony. **And a section's heading can lag its own content**: a section titled "three queue entry
kinds" can carry a two-row table and an invariant whose dated note says two — so cite the row, the invariant or the
dated note that states the claim, never the heading that once summarised it.

**A plan row that restates a mechanism can invert it, and the chapter inherits the inversion.** Who owns a counter,
which way a direction runs, what order an equation resolves in: a row written from memory of the mechanism is where
the *plan itself* is wrong, and the second read then repairs the chapter for the plan's error — two of them in one
plan (the DMA controller "owning" the address bytes, the owner equation resolving refresh before sound). When a row
restates a mechanism, open the design section and copy its owner, its order and its direction into the row; when a
reader finds one inverted, fix the plan comment's "As written" block as well as the chapter, because the plan is
what the next session quotes.

**The ticket's definition of done lists artefacts, and a draft can be missing one outright.** A table at the top of
every chapter, a column the checker validates, a section the map names: enumerate the DoD's items and tick each
against the draft before dispatching the second read. No gate check sees a *missing* table — the chapter is green
without it, and only the reader's "the text says the table above and there is no table above" finds it. **The same
walk at a phase's scale finds artefacts nobody ever built**: a definition of done can name a section of the entry point
(a "map of the machine in one page") that no chapter and no README ever carried, and a closing sweep is the last place
it can be built or the DoD corrected with a date — so check each item against the tree before planning that sweep, and
say in the plan which items are work and which are corrections.

## 0b. The plan comment — the shape that gets approved

The plan is a file posted as **one** comment on the ticket that owns the chapters and answered there
(`gh api -X POST repos/<owner>/<repo>/issues/<n>/comments -F body=@plan.md`; read the thread with
`gh api repos/<owner>/<repo>/issues/<n>/comments -q '.[].body'` — `gh issue view --comments` can fail on the
project-card fields).

**Verify the posted body as text, not by digest.** `gh api` hands the body back as characters where the file is
bytes, so a plan carrying `—`, `÷`, `µ` or `→` returns a different `|length` and a different sha256 for identical
text. Fetch it in the shell (`gh api repos/<owner>/<repo>/issues/comments/<id> -q .body > posted.md`) and compare the
two files in Python (`body == plan.read_text()`), expecting at most a trailing newline; a digest mismatch is a
measurement artefact, not a lost post — and a real truncation shows up in the text comparison anyway. Keep `gh` in
the shell: a tool's own Python kernel may not have it on `PATH`.

Its sections, in this order, are what the owner reads:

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

**Every `file:line` a plan carries is re-read with `grep -n` immediately before it is posted.** A row's anchor is
usually written from a window read earlier in the session, and a plan here went up with four anchors one line off —
the file and the member right, the number wrong, which is precisely the defect the chapter then inherits and the
gate cannot see. Grep the symbol per row, print the numbers, correct the row; the same pass catches a symbol renamed
since the study quoted it. An anchor that cannot be located this way is an anchor that chapter cannot be written from.

**A row whose mechanism no source in hand states names an open witness rather than asserting the mechanism.** Sources
imply mechanisms they never state — a ROM header laid out as a two-byte branch followed by a reset pointer implies
how the machine's first fetch reads it, and no document in the tree says so. Write the row as what the bytes imply,
name the witness that would close it (an emulator's reset path, the hardware notes, a sheet), and say that a chapter
without that witness states the implication and names the gap. An asserted mechanism is the one defect the second
read cannot repair, because there is nothing to check it against.

**A plan for apparatus says what each artefact is, in one line, before its §-table.** The owner holds the book's map,
not the ticket's letters: a plan whose rows are `A`, `B`, `C`, `D` and whose questions are numbered invites "what are A
B C D" before he can answer anything, and a ticket named by number gets "remind me what that ticket is about". Give
each artefact a line — what it is, who reads it, what it renders or cites — and treat the plan as also the place where
a reader who joined the project after the chart was drawn learns the cast. The §-tables come after that, because they
assume it.

**A plan that found the record wrong says so at its head, before the splits.** Reading for the plan recounts the
numbers the ticket and brief assert — how many files a move touches, how many rows the register holds, how many ids
the ledger carries, how many checks the gate runs — and a stale one is a dated correction the plan lands with the
work, not a figure carried into a row. State each as "says X, holds Y (recounted)", because the next session quotes
the plan. **Where the record has its own parser, use it** — `design/emulator-limitations.md`'s counts come from
`register_states()` in `scripts/check-book-sources.py` (loaded with `importlib` after `os.chdir` to the repo root),
which applies §10's closing list and expands span rows, and a hand regex over the state cells disagrees with it.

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
| a project record — the phase brief's row for the chapter, the map's scope bullet | that document and its row, never dressed as a design file's sentence |
| an external source | its ledger id, the same id the studies use |
| a drawing | the sheet, and the crop's path when a crop was read |
| the code | `path:line` |
| the book's own arithmetic or analogy | `arithmetic over §x's table (no external source)` — a source for this purpose, and it tells the reader how much to trust the paragraph |

A decision recorded only in a brief or a map is cited as *that row*, and the chapter says the decision is the
project's: dressing a scope ruling in a design file's authority is how "we are not building this" starts reading as
a hardware fact.

**The label travels.** A paragraph derived from an `inferred` claim says so ("`inferred` from the RTL's comment"); an
`unknown` names its register row (`B9`); a decision says "by ruling" and cites the ADR, phrased as a decision about the
model, never as a property of the hardware.

## 1b. The record outranks the code — and one chip is known to lag

**The book's evidence for what the machine does is the research and the design records; code is evidence only where
the subject is the engine** (the queue, the five verbs, a record, a log). The System Control Unit is the case that
forced the rule: its implementation is not synchronized with the latest silicon research, so a chapter that read
behaviour out of `Chips/SystemControlUnit.cs` would print last month's understanding as the machine's. State the
rule once, where the chip first appears (4.3 §5), and never quote a chip's code as proof of a hardware fact — the
same chapter may quote `Engine.cs` or `Chip.cs` freely, because nothing about the machine decides those.

**The corollary bites in both directions.** The code can be behind the record *and* a doc comment inside the code can
be behind the code: `Record.Seq`'s comment still said it was "the same counter the queue stamps entries with" long
after #39 split the two. When an excerpt is pasted into a chapter, check its comment against the behaviour the ADR
records, not against the neighbouring lines.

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
| **paths** | a cited repository path, or a `](figures/…)` link, does not resolve | open the file and find the right section; a renumbered § is the usual cause. Paths in the `tos1x` tree are external — listed, never resolved — while EmuTOS's are vendored (`roms/emutos-1.4/src/`) and so are resolved like ours. **The check resolves files and figure links only — a `§` number is never validated**, so a chapter can be green with a citation whose section does not exist or does not say the thing: open every cited § yourself, and expect the second read's `wrong source` rows to be exactly that. **The same holds for a cross-reference *inside* the chapter or to a list in another document** ("§7 of the scheduler's assertions", "§6 of this chapter's own subject"): one pointed at nothing and the other at a table of eight, and no check looks at either |
| **citations** | a `[n]` has no entry, an entry is never cited, a chapter half-uses numbering, **or the body carries any bracketed digit that is not a citation** — an array subscript like `contrl[0]` or `intin[3]` is read as an id and fails with `[0] is not in Where this comes from` | cite by path **or** by number, never a mixture: drop the numbering or complete it, and write a subscript in words ("the control array's first word") — backticks do not protect it |
| **model-table** | a table whose header carries `state` plus `register row` or `declared` has a state outside the four words, a `declared` outside the five values, a `code` file that does not resolve, or a register id the register does not carry | fix the cell. A bare name in `code` is a file in `src/TheST.Machine/Chips/`; `—` is legal in both pointer columns. The check is header-triggered, so a new state chapter is covered by writing its table |
| **manifest** | the file is not listed, or its `status` disagrees with the tree | `python3 scripts/generate-book-manifest.py` — one run rewrites `manifest.json` and the README's TOC and flips a new chapter's row from `planned` to `written`; run it before the gate, not after |
| **appendix-render** | a generated appendix differs from what `book/tools/render-appendices.py` renders from the tree | run the generator; never hand-edit a generated appendix. The check is keyed on the appendix's path, and the stage in `verify-book.sh` runs the same comparison for the whole book |

**`src/` is on the external list, so this project's own code is never path-checked.** That entry was written for the
EmuTOS tree, which is now vendored and cited from its own base — but our code sits under the same prefix: a chapter's
`src/TheST.Machine/Chip.cs` is *listed, never resolved*, and a typo, a renamed type or a file that moved all pass green.
Before trusting the gate on a chapter that cites code, extract every backticked path from it and test existence
yourself — a `re.finditer` over `\.(cs|md|json|py|sh)` plus `Path.exists()`, skipping the `tos1x`, EmuTOS and
vendored trees — and fix what fails.

**Whether a citation is checked at all is decided by the prefix it starts with, so read the checker's tuples before
promising what the gate will catch.** `EXTERNAL` is tested first and `INTERNAL` second: a target starting one of the
external prefixes (`bios/`, `bdos/`, `vdi/`, `aes/`, `common/`, `desk/`, `system/`, `glue/`, `listings/`, `src/`,
`include/`, `lib/`, `tools/`, `toslib/`) is counted as external and skipped, and one matching no internal prefix is
skipped too — so **vendoring a tree into the repository does not make its citations checked** until its prefix leaves
`EXTERNAL`. A plan that tells the owner "the gate will catch that" owes the tuple edit in the same commit and a probe
in both directions on a copy — a real member passes, a member that does not exist fails naming its line — because the
owner reads that sentence as a fact about the gate, and a promise the checker does not keep is the plan's own defect.

**A chapter cross-refers to its neighbours by number, not by path.** `6.2 §3` is a claim a reader can follow and no
check resolves; a backticked `book/part-6/6.6-gemdos.md` is an internal path, so a part written out of order goes red
on its own forward references the moment the chapter before the neighbour lands. Write the number while the file does
not exist and leave it a number once it does — the part's chapters read that way already — and treat a link into a
sibling as a claim about a file that must exist in the same commit.

**A path split across a line is not a path to the checker.** The path expression sees one backticked token on one
line, so a `*Sources:*` line wrapped as `research/gst-shifter-` / `implementation.md` ships broken while every check
passes: rewrap so each path sits whole on one line, and grep the file for lines ending in a hyphen before trusting a
green run. **And a `path:line` is two claims**: the file must exist *and* the line must be the member the chapter
names — a correct file with a line one member off (`:84` for the `StatusWord` at `:92`) is invisible to every check,
so open each line, not each file. The same discipline applies to the document *names* a chapter cites: take an ADR,
design file or tool script from a directory listing, never from memory, because a guessed slug
(`0016-the-three-projects.md` for `0016-three-projects-three-namespaces.md`) is a dead citation the prose hides.
**A ticket body's or a handoff's source list is as unchecked as a plan's `§` numbers** — a brief named a corpora
page that does not exist, and a plan built on that name spends its rows pointing at nothing: list the directory the
file should live in before planning from it, and correct the ticket and the handoff with a dated parenthetical in
the chapters' own commit. **A check a ticket names is a claim of the same kind**: a brief can promise a checker's
warning — a reserved-word heuristic over label-less extrapolations — that was never implemented, and a sweep plan that
carries that warning as a deliverable is measuring a thing that does not exist, which is green by construction. Grep
the checker for the warning before a plan makes it a deliverable; if it is missing, the plan says so at its head and
asks whether to build it (with the definition that is checkable, and how many paragraphs it would flag) or to correct
the brief and read those paragraphs by hand.

**A chapter cites in one of two ways and does not mix them.** By path (house style): the `*Sources:*` line names the
document and its section, and `Where this comes from` is the bibliography. Or by number: `[2]` is item 2 of that list,
and then every number and every entry must be cited both ways, which the gate enforces.

**A chapter that prints a record's rows inherits the record's citation form.** The register's cells quote ledger ids as
`[48]`, and copying them verbatim turns a path-cited appendix into a half-numbered chapter: the gate reports an id with
no entry *and* entries never cited, and both quick repairs are worse than the third — dropping the brackets silently,
or numbering fifty bibliography entries nobody reads. Render the id in the chapter's own form (`ledger 48`), say once in
the section that needs it that those numbers are the sources appendix's table, and leave the register's own text alone.

**A `*Sources:*` block may be at most seven lines.** The checker looks for the closing italics only six lines past the
opener, so an eight-line block reads as *no provenance line at all* and the section fails a check it satisfies — the
one failure whose message is misleading. Wrap at seven lines and merge the citations if a rewrite runs long.

**A provenance block's continuation lines carry no `>`.** The marker belongs to the box and to a deep dive; put it on a
`*Sources:*` continuation and the paragraph renders as a blockquote of its own while the line still looks right in the
source — the citation then reads as commentary, and the gate's window counts lines that no longer form one block. Write
the continuation flush left, with the opening `*` closed only at the end.

**Never run a bulk re-wrap over a finished chapter.** A mechanical pass that joins and rewraps long prose lines also
rewraps every `*Sources:*` continuation line; a block that grows to eight lines then fails a check the section
satisfies, so a cosmetic tidy-up reads as a provenance failure — or, if nobody re-runs the gate, ships one. Rewrap only
the paragraph you edited, and re-run the gate straight after it.

**The gate is proven by fixtures, not by passing it.** The wrapper runs one fixture per check, each of which must fail
for its own reason — including `bad-model-table.md`, whose four wrong cells the `model-table` check must name — and a
new check gets negative-tested on a real document: copy the chapter, break one cell (a retired register id is enough)
and confirm the check fires. **A check keyed on the file's name makes that copy pass silently**: the copy is called
something else, the check returns early, and the green run proves nothing. Trigger on the content shape instead — the
`_Avoid_:` line, a `row` column whose cells are register ids — or keep the file name and put the copy in a directory
of its own. The defects worth catching are the ones a green run cannot see.

**A vendor manual that covers several parts has its numbers twice, and the wrong copy reads plausibly.** Read the
section's own scope sentence before quoting a table: one manual's "8-bit instruction timing" section belongs to the
8-bit-bus part and its "16-bit" section to this machine, the same instruction differs by nearly two to one between
them, and a design file written from memory of "chapter 7" can carry the 8-bit figures for a 16-bit board. The
corpus is the tie-breaker — it reproduces the right section to the clock, table by table — which is what makes the
correction landable in the older document with a date instead of arguable in prose. **A table's footnotes are part of
its numbers**: a long ALU form printed `6 (1/0)` is 8 "if the effective address mode is register direct or
immediate", and a multiply or divide printed as one total (`70`, `140`, `158`) is a maximum whose footnote gives the
formula — so a register form measuring 8 against the manual's 6 is the footnote, not a disagreement, and a chapter
that prints both without it invents a conflict.

**Read a vendor PDF page by page, never by dumping it.** The text layer extracts with `pypdf`, but the reader writes
a font-dictionary warning per page to stderr and a whole-document dump spills past the tool's output budget: redirect
stderr around the reader, find the section from the manual's own table-of-contents pages, and print only the matched
window. That TOC is also how a plan's `§` numbers become real before they are posted — a plan citing a chapter by
guess is a plan whose rows nobody can open.

**A vendor's privilege list can disagree with the die, and the die wins.** A manual marks an instruction "(68010
only)" inside its privileged-instructions list, and a chapter reads that as "unprivileged on this part"; the
microcode's own script tests the status register's `S` bit before the instruction's first write, and the corpus traps
it in user mode — 1 290 of its 2 500 records taking the privilege vector. Walk the opcode (`scripts/microcode-walk.py
--op 46c0` against `--op 40c0`) and count the corpus's user-mode records before printing a privilege claim: the
manual's mark points at the question and is not its answer, and the same rule prints the other direction (`MOVE from
SR`, unprivileged here and privileged from the 68010) correctly.

**A walk tool's footer counts source lines, not executed cycles.** A listing prints one charge per state *and* an
abort charge on the state's odd-address path, so counting the footer's `m_icount -= 4` occurrences gives a NOP eight
clocks where the record has four. Strip the `if(m_aob & 1)` blocks, add `4 × bus + 2 × idle`, and check the sum
against the record before either number reaches the chapter: a listing whose total already equals the record is the
only evidence that the strip was done right.

**An order — a frame's push order, a sequence of writes — is read out of a corpus record's `transactions`, not out of
the microcode listing by hand.** The listing's address arithmetic (`m_au`, `m_da[16]`, `- 4`, `+ 2`) is easy to
misread and a hand derivation came out inverted; the record gives the writes in the order they happened, with their
addresses *and* their data, so the saved `SR`, `PCH` and `PCL` are identified by value. Cite the record's numbers in
the chapter and the manual's figure beside them.

**A record that took an exception carries the entry's clocks, so it is never an instruction's cost.** Classify before
computing any per-instruction total, minimum or maximum: detect the entry by the supervisor-data read inside the
vector table. Roughly a quarter of the 68000 corpus's records fault, and a raw min–max column prints a frame's cost
as an instruction's (`ADD.w` reads 70 where the plain range ends at 22).

**Compute a table's measured columns with a script, and classify the records before the first number.** A clock or
flag column is arithmetic over the corpus, not prose: detect the record that took an exception by the supervisor-data
read inside the vector table (`fc == 5` and an address below `0x100` catches every vector this part uses), then take
the clock only from the records that did not; take a family's register form by parsing the record's **name** — every
operand matching `[DA][0-7]` — because an immediate appears as a bare number (`ADD.b 3, D7`) and a test for `#`
misses it; and take the flags as the union of `initial.sr ^ final.sr` over the same records, which is a measured
column and is printed as one. Two cautions: a corpus file is a **family**, not a mnemonic (one file holds `ADD`,
`ADDI` and `ADDQ`), so the row's syntax names the forms its file actually carries; and a family whose every record
takes the entry has no plain clock at all — print the entry's total and say why.

**A bit-field's positions are decided by a constant the hardware's own transcription carries, never by an older prose
page's table.** The status register's interrupt mask is bits 10–8, and a page that called it 12–10 read as plausible
for a whole draft: the checks are `MOVE.W #$2700,SR` meaning S plus mask 7, and the microcode dump's own
`SR_I = 0x0700`. Grep the vendored generator or the corpus for the constant before writing a bit number, and treat
the older page as a source of phrasing only.

**A microcode listing is one path through a ROM, not one execution, and the tool's footer is not its access count.**
`scripts/microcode-walk.py` counts every `m_icount -= 4;` in the text, including the odd-address abort charge inside
`if (m_aob & 1)` — strip those blocks before summing, or a four-clock instruction reads as eight. And the listing
prints the script's states in address order: a loop (shifts, MUL/DIV, `MOVEM`, `RESET`) appears as one pass, and a
conditional next address selects one of four neighbouring words, so the states after it may be alternatives rather
than successors. A walk therefore agrees exactly with its record on the straight-line families and parts on the loops
and the arms — print that split as the finding it is, never as a defect of the chapter.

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
a chapter directory holds chapters and nothing else, with the chapter's **own file name** including its number
(`6.1-tos-as-a-product.md`, not `tos-as-a-product.md`): a path built from the title loses the prefix and the audit
lands beside the chapter it audits under a name nothing links. A chapter with a `not found` row is not done, whatever
the gate says.

- **Brief the delegated reader like a checker, not a reviewer.** Give it the chapter path, the source list, the known
  trap (a *reading* quoted against a study's adjudication, and a stale study against a design file's correction), and
  demand exactly three things: one row per paragraph, the source's **exact words** in the note of every row that is not
  `found`, and the table plus the short lists and nothing else. A reader allowed to summarise summarises. **One row
  per prose paragraph, and a paragraph here is five to seven lines**: a 250–300-line chapter with seven sections and
  its deep dives is 30–45 rows, so a table of twenty for that size means it read the section headings, and a table
  that matches the paragraph count is the audit you wanted. `templates/second-reader-brief.md` is the brief this
  project reuses — copy it and fill the chapter path and the source list. **Give it the corpus's absolute path**
  (`tests/680x0/mame/`, and the vendored microcode under `research/vendor/`): a fresh worktree does not carry the
  git-ignored corpora, and a reader that cannot open them cannot verify a measured column or a walk — it will mark
  them `not found` and cost you the pass.
- **Have each reader write its table to a scratch path and return only the counts and the non-`found` rows.** Three
  readers over a part return eighty-odd rows of prose; asking them to answer in a file (`cache/scratch/audit-<chapter>.md`)
  and to reply with row count, verdict counts and the non-`found` list keeps the parent's context for the work of applying
  the findings, and it survives the child's transcript being truncated. Then copy each file to its `book/.audit/` path
  with the `## What this audit changed` section appended — the reader cannot write there while the chapter is frozen.
- **Every note is a finding, including the ones under `found`.** A reader puts its caveats where it noticed them: the
  row reads `found` and the note says the chapter's phrase is loose ("48 bytes of pointers" over fields that are not
  pointers), that a citation's range is one line off (the descriptor at `:164-167`, not `:167-172`), or that the claim is
  true but not the path the machine takes. Read all the notes before declaring a chapter clean, and open the ranges the
  notes name — those repairs cost one edit each and no check sees them.
- **One reader per chapter, dispatched together, every file frozen.** A three-chapter part is three readers in one
  call, each with its own source list and trap list and the same output bound: they finish in minutes, they cannot
  see each other's findings, and one reader over three chapters returns a shallow pass on two of them. **A table is
  one row**, so a lookup chapter of 200 lines with seven tables legitimately returns 25–35 rows — a low count is not
  a shallow read when the prose paragraphs are few; a 250-line chapter of continuous prose is where 30–45 is the
  test.
- **A generated appendix is read for its prose, not its rows.** Its tables are already proven: the render check
  compares them to the document they came from, byte for byte, and no reader improves on that. So the delegated
  reader gets the box and each section's written paragraphs, one row per paragraph, and the brief says the tables are
  out of scope. Handing a reader 326 pin rows spends the pass on a spot check and returns less than the renderer
  already knows; the written prose — the box's counts, a section's why, a split against a neighbouring chapter — is
  the only part no script reads. **Say which was which in the audit**: "the tables are compared by the render check;
  the box and eleven paragraphs were read" is a coverage claim that can be checked, while a table of one row per
  paragraph over a 326-row appendix is a fabricated one.
- **A reader misattributes row ids and sections as readily as it misreads a claim.** It will name a register row
  that belongs to a neighbouring question, and a design § one section off; the id exists and the § exists, so neither
  the gate nor a grep catches it. Check the row's *subject* against the claim and open every § the reader names. Its
  "should be labelled `implemented`" is a judgement, not a verdict: settle it against the claim's warrant — where the
  machine's behaviour is documented by a probe the record already carries, `modelled` stands and the prose names the
  warrant instead of the cell changing.
- **Do not edit the chapter while its reader is running.** A reader that sees the file change mid-pass returns rows
  judged against two versions of the same paragraph; one reported the edit and re-read the current text, the next will
  not. Post the finished file, let the reader answer, then apply its findings — the fixes belong to a later step than
  the read, and the audit records both. If a read has to be re-dispatched, **freeze the file until it returns**: an
  audit that has to admit "the paragraph was reworded mid-read" is honest, but it is a sentence you should not have
  had to write.
- **A read that never reports is re-dispatched, never reconstructed.** A child's live transcript keeps only a
  truncated tail of its table, so the audit cannot be rebuilt from it: run the reader again with the same brief. And
  **two reads of one chapter are worth having** — they find different defects (one caught a figure's arithmetic, the
  other the same figure's lane), so merge their tables into one audit, keep a single reader's row when it checks out
  against the source, and say in the audit where the two disagreed. **Bound the brief's output** ("one short line a
  note, under 3 000 words"): a checker told to return "the table and the short lists" will still write paragraphs, and
  a bounded brief is the one that comes back whole.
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
  not settle, and where it is recorded`. **Past about forty rows, keep every non-`found` row verbatim and list the
  `found` rows by number** under one line saying so: a three-chapter part returns 113 rows, and three full tables are
  a page nobody re-reads, while the rows that were wrong are the file's whole value — say which rows were clean so the
  coverage claim stays checkable. A corrected row's verdict is written **`overstated → fixed`** (or
  `wrong source → fixed`, `not found → fixed`) rather than overwritten with `found`: the file's value is the record of
  what the second read caught, and a clean table from a visibly repaired chapter reads as a fabrication.
- **The verdict vocabulary is closed, and an ad-hoc brief is how it opens.** Seven readers dispatched with a
  hand-written brief instead of the template's output block returned seven vocabularies — `partial`, `count-off`,
  `bad-source`, `overreach`, `imprecise`, `weak`, `unsupported` — and 219 rows whose tallies could not be summed or
  compared across chapters. Dispatch each reader with `templates/second-reader-brief.md`'s output section **verbatim**,
  and when the tables come back mixed anyway, recompute the tally yourself by mapping each reader's word onto the five
  (`partial`/`imprecise` → `overstated`; `bad-source` → `wrong source`; `count-off`/`overreach`/`unsupported` →
  `wrong`), keep the reader's own word in the note, and quote only the recomputed numbers in the commit message and the
  ticket — a tally copied from seven self-reports is several vocabularies pretending to be one. **A count is also a
  claim: a reader's `count-off` row is `wrong` even when every sentence around it is true.**
- **A chapter whose deliverable is a table is audited by coverage, not only by claim.** The bridge chapter that names,
  slot by slot, the register a service ends on is checked in both directions before the reader sees it: every slot
  number appears exactly once (a `Counter` over the rows against the image's count word) and every row names a section
  that exists. A reader finds a wrong row; only that pass finds a slot nobody named — and the slot that goes missing is
  usually a live one, because the holes are the rows everyone remembers.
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
  **The wrong denominator is the recurring shape** — a word rate per line against per window, a frame rate at
  20.032 ms against 20.000, five milliseconds called "a twentieth of a second" — so write the interval into the
  sentence. **And never let an adjective stand in for a division**: "twice as long", "an order of magnitude
  smaller", "a third of the blanking", "sixteen windows for eight word cycles" are claims with a number inside;
  compute both sides and print them, because the adjective is the one thing no citation check, no gate and no
  proofread will validate.
- **A sentence that quantifies over a table is a claim of its own.** "Every write lands in one chip or the other",
  "each register has its own latch", "all three are word registers": one row that breaks the quantifier falsifies it.
  Check each such sentence against the table beside it, and put the exception in the sentence rather than in a
  footnote.
- **A list restated from the source's own table loses a row or a term.** Eight assertions became seven, and the one
  dropped — the count of suspended chips — was the chapter's own thesis: the obligation equals held dates plus queued
  resumes plus subscriptions plus awaited writes, so a chapter arguing that a date is not a queue entry cannot restate
  the assertion without the date. Copy the row out of the table, do not paraphrase a list; and when the list's length
  is printed ("eight assertions", "three deadline chips"), count the rows in the source.
- **When the source prints two figures for one thing, print the one the machine has.** A fitted clock and an idealised
  one, a documented rate and a convenience one: `20.032 ms / 49.92 Hz` is the 8 MHz idealisation, `20.005 ms /
  49.99 Hz` is the board's processor, and a chapter that prints the idealised value twice while documenting the
  fitted board is overstated in the one direction a reader cannot check. Say which is which once, then use the real
  one everywhere.
- **Two numbers from two different censuses do not go in one sentence.** A per-frame count from the steady-state
  census beside a whole-boot total from an earlier one read as a subtraction that does not come out (44 021.8
  removed a frame × 300 frames is 13.2 M, not the 8.2 M the ADR recorded). Quote each with its own scope, or drop
  the one the sentence does not need.
- **A claim two chapters share is corrected in both, in one commit.** The second read of one chapter is where a
  sentence copied from an earlier chapter is caught — "left and right are one sample apart" was in 2.1 §4 and in the
  new 2.6 §4, and it was wrong in both, because the byte clock runs at twice the sample rate. Before finishing, grep
  `book/` for the sentence you have just written, fix every copy, and record the correction in the *earlier*
  chapter's audit as well as the new one's: the book must not hold two answers, and a dated note in one audit is
  what says the older chapter was revisited. **A source line is copied as readily as a sentence**: when a row reads
  `wrong source`, grep `book/` for the citation string before repairing one file — the same path and § are usually
  named in an earlier chapter for the same claim, and neither gate can see it, because a path check tests that the
  file exists and never that the section says it.
- **A glossary is audited entry by entry, and its defects are the numbers and the enumerations, not the prose.**
  Sixty short definitions read clean and still reverse a group's pixel count (four words of sixty-four bits are
  16/32/64 pixels across the three modes, not 16/8/4), print a palette three bits wide where the register is twelve
  bits four per channel, attribute a manual's fourteen addressing modes to the wrong two, and give a frame "seven,
  six or three" words where the table says none, seven and three. Open the chapter's **number** for each entry, not
  its sentence: those four were the whole substantive yield of a 59-entry read, and no gate sees any of them.
- **An emulator is a witness, not a document.** A claim whose only support is a working emulator's behaviour is
  `implemented`, and the chapter must say so; it may not be promoted to a hardware reading by dropping the label.
  Two shapes recur: a **range** copied from the model (`$FF8A00–$FF8A3F`, the walking skeleton's decode span, against
  the part's last register at `$FF8A3D`), and a **mechanism** spelled out from a dispatch table ("the chip is decoded
  on the address lines above them") that no drawing states. Both become `inferred` with the witness named, or go.
  This is also the trap to hand the delegated reader by name, since it cannot know which of the chapter's sources is a
  document and which is a program.

## 3c. The phase's sweep — boxes and first sections, not a third full read

A phase's closing audit does not re-read every chapter: it counts the reads already made, re-reads each chapter's
`In one page` box and §1, and walks the phase's DoD. Five rules make that pass worth its readers.

- **One reader per part, not per chapter.** A box plus §1 is about fifteen units a chapter, so a nine-chapter part is
  one reader's pass rather than nine: nine readers — one per part, one over the appendices, and one whole-chapter
  reader for any chapter whose first read was by its writer — returned ~550 units in ten minutes. Dispatch them
  frozen, as §3 says, and land each chapter's findings in its own audit as a dated `## Sweep — <date>` section.
- **The box is where the finds are, and a box about the model goes stale when code lands.** Most substantive finds in
  a sweep are box sentences, and the ones no document reader can see are a box describing a model the code has left
  behind — a part still called a stub when its file is added to the machine, a fetch that now exists, a timer that now
  expires. Tell the reader to open `src/` for any claim about what the model does, and re-sweep a state chapter's box
  after every chip ticket lands.
- **Never stamp a per-row disposition you did not check per row.** A generated `applied` column over sixty rows is a
  fabrication even when most rows were in fact applied. The appended section lists what the reader found and says where
  the action is recorded — the chapter for the fixes, the audit file's "what is still thin" section for the rows left
  standing — and those rows are named one by one with their reason.
- **A reader's `not found` can be mis-aimed, and the refusal is a record too.** A row can call a book-structure
  sentence unsourced because the reader opened the ADR and not the design file that defines the partition, which was
  already on the section's sources line; another can call a hardware capture a transcription. Re-open every
  non-`found` row, and write the refusal with its reason beside the rows that were applied.
- **A false sentence in a generated appendix is fixed in the generator.** Revert the rendered file first
  (`git checkout -- book/appendix/…`), grep `book/tools/render-appendices.py` for the sentence — the box and section
  prose are string literals there — edit the string, and re-render. The check-8 failure after a hand edit is the gate
  working, not a bug.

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
- **Every markdown file under `book/` is checked as a chapter, appendices included.** The checker globs the tree, so an
  appendix needs the same skeleton — title, `In one page` box, numbered `## n.` sections, `## Where this comes from`
  last — and a `*Sources:*` line per section: a glossary or a pin index left as one long unnumbered list fails
  structure, and the plan should build it in numbered sections from the start (a glossary keeps its entries' order and
  cuts at the boundaries it already has). Two shapes follow. An appendix that copies the register must put its tables
  under `## 2.`, `## 4.` and `## 5.`, because the register-copy check finds them by those headings. And a generated
  appendix — pins, unknowns, sources — belongs to a script in `book/tools/` with a `--check` mode, wired into
  `verify-book.sh` as its own stage on the manifest's pattern, so the file cannot drift from the document it renders;
  negative-test that stage on a copy with one cell changed before trusting it. **A stage alone is not enough**: the same
  comparison belongs in the checker as a check keyed on the appendix's own path, so a single-file run
  (`verify-book.sh book/appendix/A-….md`) fails too — and the fixture that proves it should be the real appendix with
  one cell broken, so the failure names that cell's line rather than "something differs". **Copy the record's
  markdown; do not re-flow it.** A table cell can escape a pipe inside backticks (`a \| b` is one cell), so split on
  unescaped pipes or the row truncates mid-clause and the copy is silently short; and keep each paragraph, blockquote
  and `####` label as its own block — joining a section's lines into one paragraph buries the dated corrections that
  qualify the table below it and turns a subheading into prose. **An appendix of a record's rows is exempt from the
  150–600-line band** §4 sets for a prose chapter: its length is the record's, and splitting it by part destroys the
  lookup it exists for.
- **The manifest's title is not the H1.** It is derived from the file name (`2.5-subsystem-video.md` →
  `Subsystem video`), so a chapter whose `# ` title reads differently is not a drift the gate sees, and renaming one to
  match the other is not work; the file name is what the generator and the README's TOC follow.
- **The file name comes from the brief's §3 row, not from the plan's prose.** A plan calls the chapter by the subject
  it argues ("the system"); the brief's row carries the slug the manifest, the README and every handoff already cite
  (`6.1-tos-as-a-product.md`). List the part's directory — or read the brief's row — before writing the first file, or
  the chapter lands under a name no other document knows and the rename costs a second commit.
- **A chapter is 150–600 lines.** Longer means it is two chapters; shorter means the deep dives are missing. A
  table-heavy chapter undercounts lines badly — 300-character rows make a 19 KB chapter read as 195 lines — so compare
  its bytes with a chapter you know rather than its `wc -l`.
- **Cross-links point down the book**: a Part 1/2/3 chapter never links into Part 4's code; a Part 4 chapter always
  links back to the machine chapter it models.
- **Say who owns a fact, in the chapter that is not its home.** A chapter adjacent to one sharing its ground opens by
  pointing back at it ("2.1 §2 groups these wires; this chapter names them") instead of re-grouping the same material
  a second way, and a forward reference is phrased as ownership — "2.4 owns that list" — never as though the chapter
  were written. A link to a planned chapter is a promise about the map, and the map is the only place that may make
  it.
- **Code is pasted, and a pasted line is the file's line.** When a chapter's subject is the model's mechanism, the
  owner wants the code *in* the text, not a `path:line` pointer — so the excerpt must be byte-faithful: declarations as
  the file has them, the file's own doc comments (`<summary>`, `<param>`, a `(#50)`-style note included), and no `//`
  comment the file does not carry. Three shapes get flagged by a reader diffing the block against the source: a
  **paraphrase presented as an excerpt**, **`<param>` text reflowed into inline `//` comments**, and **"the whole
  surface" claimed over a block that elides members** — `Anchor` was absent from a class shown as the whole route to
  the machine. If members are elided for length, name them in the prose around the block.
- **Glossary in the same commit, and in the right one of the two.** A chapter that needs a term the project's
  `GLOSSARY.md` lacks adds it there, and the book's glossary (the appendix) gets an entry of its own when the term is
  one a reader meets — the two files serve different readers and neither is a copy of the other, so the book's entry
  carries the reader's wording and the project's `_Avoid_` line, not the design session's phrasing. Without that, a
  later reader meets a synonym and thinks it is a second thing. An entry can also lag a *decision*:
  when a chapter's subject **is** the term, check the entry against the newest ADR revision rather than against
  itself — a glossary still saying "the machine has two clock domains" several revisions after a third was added is a
  contradiction no gate can see, and a chapter built on the term inherits it.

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

- **The `In one page` box and every Deep dive are blockquote lines.** An anchor written from your draft never matches a
  box sentence: the stored line starts with `> `, and an exact replace on the unmarked text misses (the assertion is
  the only reason it is not a silent no-op). Patch the single `> …` line as it is on disk, or let the join pattern
  above absorb the marker.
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
  `edges` fences in  the chapter, layout in the script, geometry audited arithmetically) and `draw-timing.py` for a
  timing diagram (`grid`: clocks, the grid's step in ns, window, slot; `signals`: row, lane, from, to, level, and
  optional `pitch`/`count` for a cadence; `figure`: title, note). The same script draws a `bands` fence as a
  to-scale bar — `start`, `end` in hex, the bar sized to the largest end — which is how a *proportion* becomes a
  picture: an address space, or a trap table's live and dead slots. A bar over anything else a table already lists
  needs a caption that names what to look at, or it reads as decoration. The step is a quarter clock (31.25 ns at 8 MHz),
  which is *not* the manual's phase — a phase is the high or low half of a clock — so the fences and the captions say
  "step". The timing tool fills every gap a lane's table leaves with
  level 0 — *a lane is low unless the table says otherwise* — and its audit is fatal on an edge off the phase grid,
  two lanes on one row, a repeat past the line, and a label on a lane. Recipe and the audit's failure modes:
  `references/schematic-figures.md`.
- **Two figures in one chapter are paired by order, not by name.** `draw-blocks.py` reads *every* fenced table in the
  file and pairs the nth `blocks` fence with the nth `edges` fence, so a chapter may carry a mapping and a plate; a
  bare-word `layout` fence picks each one's layout (`mapping`: two columns of rows with a wire-gap and a span, for
  "which part went where"; `chips`: one box per chip with its members in `detail`, for the plate with no wires). An
  `edges` fence with no rows is legal and draws nothing — that is how a plate withholds the wire audit. Adding a
  layout means adding its `rows` heights; `vgap` is separate from `gap` or the drawing is spaced by the column gap, and
  the height formula has to use it too.
- **A `sequence` chain's cells are per figure, and its stages are added to the tool.** `draw-blocks.py`'s `sequence`
  layout keys its `cells` by stage id, so a new chain adds its own ids to `GEOMETRY` with a comment naming the
  chapter; an edge's `group` must be one of the nine `GROUPS` keys (`bus`, `memory`, `video`, `sound`, `interrupt`,
  `select`, `input`, `grant`, `storage`) or the run dies with `KeyError`; and a fence's `detail` text is printed
  literally, so markdown emphasis ships as asterisks and a backticked name ships with its backticks. **The canvas is
  sized by the layout's `rows` list, not by the cells a figure uses**, so a new chain reuses the existing row indices —
  appending rows to `rows` lengthens every figure that shares that layout, the shipped ones included. To look at a finished SVG, serve its directory
  (`python3 -m http.server <port>`, backgrounded) and screenshot a small HTML wrapper at the SVG's own width — a
  viewer at another width crops the right-hand third and reads as a missing box.
- **A `bands` fence is an address-space chart until its `figure` fence says otherwise.** The bar's title and its 2 MB
  ruler are hard-coded, so a proportional bar over something else — a trap table's live and dead slots — carries a
  `figure` fence giving `title` and a `ruler` step in the same hex units as the fence, and the default path is left
  byte-identical for the chapters that already draw the address space. The two tools' `figure` fences are **not the
  same shape**: `draw-blocks.py` reads `key | value` rows, `draw-timing.py` reads one row `| title | note |`, and a
  two-row fence under the timing tool prints its `note` as the picture's title.
- **A mapping's wire count is arithmetic the caption has to agree with.** A two-column mapping of N parts onto M
  boxes with W wires says something exact: each extra wire is a part cut in half, and a converging pair is a merge.
  A caption saying "two are cut in half" over ten parts and twelve wires was wrong by one, and the chapter's own §2
  had split three — the fence knew before the prose did, so read the fence as a table of counts.
- **A figure draws only what has a number.** A lane whose instant the record marks `derived` or `unknown` does not go
  into the picture: 3.2's `HBL` was dropped because the only figure was "on cycle 512", and its word strobes carry a
  caption saying their start is a drawing convention. An instant invented to complete a waveform reads as a claim.
- **Read the picture against the prose, not only against itself.** 3.2 shipped a `BLANK` lane drawn on `DE`'s edges
  while the paragraph above it had blanking released at 28 — the table, the script and the writer agreed with each
  other and with neither the source nor the chapter. The script's arithmetic cannot catch it and neither can a
  proofread of either one alone: open the rendered figure beside the paragraph it illustrates.
- **Render it and look at it before it ships**, at the SVG's own width — a screenshot taken in a narrower viewport
  crops the right-hand third and reads as a missing waveform. Read the render for **layout, labels and clipping**,
  never for signal levels: a vision pass reported a two-pulse lane as one continuous high line and a release at clock
  20 as clock 24, both wrong. Confirm the shape from the SVG's own path data (or the table's expansion arithmetic)
  before believing what the picture "shows", and fix a lane that draws a gap as a continuous level by filling the
  gaps with the idle level in the tool, not by adjusting the prose.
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
   any correction landed in an earlier chapter. That message is the only place the audits are summed. **Count the
   verdicts by parsing the audit tables** (a `Counter` over the rows), never from memory: a remembered tally is wrong
   by a dozen, and this message is what a later session quotes as the part's record. **Two things make that count
   harder than a regex, and a sweep over every audit meets both.** The audits are not shaped alike: past about forty
   rows one records its `found` rows as a numbered prose list ("Rows `found`: 1–6, 8–12, …") instead of as table rows,
   and another counts fences and captions as units while a third counts one row per table — so a table-row tally
   undercounts a part and no single number describes the set. Take **each audit's own declared unit count as the
   assertion**, reconcile it against the rows and the prose list the script can see, and print per row which number it
   prints; where the parse and the audit's sentence disagree, that file is read by hand rather than the total typed.
   **And the row numbers are not a count**: one reader numbers continuously across a set of files (an appendix pair's
   prose ran 20–26 and then 27–31), so `max(row number)` overstates a file and a gap in the numbering is not a missing
   unit — count units, and where a file's shape defeats the parse keep an explicit override table whose every entry
   names its reason ("header says 23, 17 `found`: the `found` rows are not listed") rather than printing a total that
   is wrong by an unknown amount. The table itself is **generated into a marked block** of the phase's audit handoff
   (`<!-- census:begin -->` … `<!-- census:end -->`) by a `scripts/audit-census.py`-style tool with `--write` and
   `--check`, so the counts cannot drift from the dated audits the way a typed table drifts from its source. **Give the parser
every heading an append introduces**: a sweep appends `## Sweep — <date>` to every audit, and a table with a numeric
first cell inside it reads as verdict rows and moves the total — stop the body at that heading, and re-run `--check`
after appending or the number a plan quotes is one append stale.
   And a `not found` row is resolved by the chapter's text, not by its verdict cell: audits written in different
   sessions left either `not found → fixed` in the row, or a bare `not found` with the fix recorded by section in
   `## What this audit changed`, or a sentence that no longer exists in the chapter. Re-open every unmarked one and
   write down the line that satisfies it — that is the column that must be zero, and it is an `unresolved` count, not
   a count of the word. The same pass reads each audit's header for **who** did the read: an audit that says "by the
   session that wrote it" is a re-read owed, whatever its verdicts say.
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
   because the durable traps live here in this file. **Write it after the session's last code commit**, or re-point its
   head line in whatever commit lands next: the brief's first line names a sha, and one commit after it makes that
   line false while the rest of the file reads as current.

## 8. A chapter that states what the model does (Part 4's state chapters)

These chapters are a lookup: for each part, what the model does exactly, approximately, not at all. They are written
from three sources in one order, and the order is the whole procedure.

1. **The claims come from the neighbours, not the code.** Read every Part 2/3 chapter's own model section first —
   "Where the model stops", "Where the arithmetic stops", "Where the walk stops" — and make one row per sentence.
   Only then open the code to see what it does with each row. A row list built from the code indexes the model's
   implementation instead of the book's claims, and it silently omits the claim whose code is missing altogether —
   which is the one the chapter exists to catch.
2. **Classify each row, then verify each register.** The state is the model's, the register id is the question's.
3. **Publish the differences the mining found before writing prose** — a table of *the claim (Part 2/3 §) → where the
   model stands (`file:line`)*, in the plan. The owner falsifies that table; he cannot falsify a paragraph he has not
   seen.

**Two vocabularies, and they never share a column.** The model's states are a small closed set — `modelled`,
`approximated`, `stubbed`, `not modelled` — and they answer "what does the emulator do with this?". The register's
states (`documented`, `measured-elsewhere`, `read`, `ours`, `open`, `unmeasurable`) answer "what would settle the
question?". A table row often needs both and a merged column is wrong for half its rows. **A code-versus-record
difference has no register row**: the register holds only questions a board or a drawing would settle, so its cell is
`—` and a ticket carries the work — a chapter that invents a row for a bug puts a hardware question in the register
that nobody can ever close.

**A state describes its row's subject, not its part.** The top table states each part at its headline; each section's
table states each claim. A part is `modelled` and carries three `not modelled` registers, and the reader is meant to
see exactly that — a single state per part forces the table to say "modelled" for something half absent, and the
lookup a reader came for ("is this register modelled?") fails at the table.

**One claim a row, so a claim with two halves in two states is two rows — split it, never flip it.** A row reading
"the two scroll registers shift the line 0–15 px **and** the offset alone starts the line sixteen pixels late"
carries a value (still `by ruling (payload)`) beside a counter consequence (built): flipping the cell to `modelled`
claims the shift, and leaving it `not modelled` hides a behaviour a check proves. Split at the `and`, give each half
its own state and `declared`, and re-read the section's prose, which argues one of them and must be edited with the
table.

**A row that flips because another ticket's work landed names the check row that proves it, not that ticket.**
Re-open the claim against the design or study sentence, read the check's own output line for it (the measured value
in the detail, the control's beside it), and record the flip in the chapter's audit as a dated `## Sweep — <date>`
section with its unit count and verdicts like any other read. A printing pass over rows other tickets earned is its
own `docs:` commit, never folded into the code commit, and a chapter whose opening or box argued the old state is
edited in the same pass — a table saying `modelled` under a paragraph saying "is absent" is the chapter arguing
with itself, which is the defect the pass exists to prevent.

**The claim in a row is the machine's; the state is the model's share of it.** That is the owner's ruling and it
decides the prose as much as the table: a section states what the part does (the Part 2/3 sentence, re-cited through
the studies), then how much of it the model has. The code is never the paragraph's subject — a paragraph that narrates
what `RegisterShifter` does where `$FF8265` is the claim is a rewrite.

**`declared` says why a row is not `modelled`, and most of its values are placeholders rather than defects.**
`declared` ∈ `scope` / `code to follow` / `by ruling` / `record open (row id)` / `—`. A settled claim whose code has
not been written is `not modelled` with `code to follow` and the ticket that owns it: that is the normal cell in a
model still being built, and it is what lets a later revision fill the row without rewriting the section. A claim the
code does differently is `approximated` with the difference named. A row whose *record* is silent stays `modelled`
with `record open (row id)`, and the model's choice is named in prose — an open question does not make the model
approximate, and turning it into one would print `approximated` for every register nobody has measured. An absence
with a reversal condition is never printed as an exclusion; "declared stub, not an exclusion" is that column's purpose.
**The cell is the bare token and nothing else.** The check compares it against the five values exactly, so a cell
carrying the token plus your reason (`` `record open` — G5's law is open, so the conversion is declared ``) fails with
`declared … is not one of — / scope / code to follow / by ruling / record open`, and the reason you wrote belongs in
the section's prose or the `register row` column. When a row's reason is worth printing, say it once above the table
rather than per cell.

**When a `code` cell names a file that no longer exists, the state beside it is stale too — re-read the row, do not
swap the filename.** A model table written while a part was a stub keeps saying `stubbed` long after the part was
built, because nothing fails on a state word: the gate only complains about the dead path. So a `model-table: code
`Stubs.cs` does not exist` row means two edits — the real file *and* the state, checked by opening that file for the
behaviour the claim names (the divider, the status byte, the register window) — and the section's own prose above the
table usually says "one stub object" and needs the same pass. A table of rows flipped one by one while its paragraph
still narrates stubs is the chapter arguing with itself, which §3 lists as a defect no citation check sees.

**Check that a register is actually modelled — three tests, and the decode hides the failure.** A register that looks
handled can be dead three ways, and reading the switch alone misses two of them:

- **an arm in the decode** — with the catch-all arm read in full. A decode whose fall-through *stores writes and
  answers `$FF` on reads* makes every unnamed register look half-implemented, and one that never tests the byte lane
  answers an even address the part refuses.
- **a store inside the file's bounds.** A byte array sized for the registers it was written for and indexed by
  `offset & 0x3F` drops every address past its end **silently** — no error, no anchor, a write that vanishes. Compute
  the index range against the array's length before believing a register is stored.
- **a consumer that reads the value.** A computed accessor with no caller (an offset nobody applies) is a register
  that is stored and unused: the chapter prints `not modelled`, and the getter's existence is the trap.

**Recompute every count from the register's own tables before printing it.** The index's prose drifts: its per-chip
sentence can disagree with the tables beneath it and with a chapter that already printed a count for one path. Parse
`design/emulator-limitations.md`'s tables, count `open` and `unmeasurable` separately, and write the number the tables
hold — then land the corrected sentence in the register, dated, in the same commit. **Count with the gate's own
parser, not a fresh regex**: `register_states()` in `scripts/check-book-sources.py` takes the `open` set from §10's
closing list (span rows expanded) and reads a cell's first state word, so a hand scan of the state cells came out
four rows short of what the copy check would enforce, and a plan built on the hand count would have printed a wrong
total.

**The book's own `unknown`s are the register's completeness test.** The chapter that indexes the record is written
last, which makes it the one place every `unknown` the book already prints can be checked at once: `grep -rn
'\bunknown\b' book/` and resolve each hit to a register id. A printed `unknown` with no row behind it is a defect
with two possible owners — a missing row, or a paragraph to re-source — and it is never repaired by writing the new
chapter around it. Put the finding in the plan with its recommendation and its cost, because a row added at this
point moves §10's counting sentence, the `read` list and Appendix B, and that is the owner's ruling rather than the
chapter's convenience.

**The copy is a check, not a promise.** A chapter that restates the register is the one place the register can drift
from itself, so its tables are compared to the register mechanically, in both directions: every non-settled row
printed once, in the table whose *section* names its state (`open`, `unmeasurable`, and the `read`/`ours`/`derived`
tasks), and no settled row printed as a question. Two implementation traps are worth the five minutes. The trigger is
a table whose first column is `row` **and whose cells are register ids**, in a chapter that cites the register —
header-triggered, so a future appendix that writes its tables the same way is covered with no registration list, and
narrow enough **not to fire on another chapter's timing figure**, whose first column is also `row` and holds
drawing-row numbers: a header-only trigger turns the whole book red the first time the wrapper runs `--all`, on a
chapter that has nothing to do with the register. And the `open` set comes from the index's
closing list, **not** from the state cells: a cell can carry two words (one row is `measured-elsewhere` for its
published pairs and `open` for its rule; another reads `measured-elsewhere, coverage open`), so a word-scan of the
cells classifies both wrongly. Negative-test the check on a copy of the chapter four ways — drop a row, move a row
to the other table, print a settled row, and **prove it stays silent on a `row` column of drawing rows** — before
trusting a green run: a header-triggered check is exactly the kind that passes its own chapter and reddens a
neighbour. **A generated copy has two silent-drop modes the count never shows, because the count and the printed set
come from different code.** Its *state scan* compares a cell against a vocabulary, and a vocabulary scanned in its own
order rather than left to right classifies `` `documented` + `derived` `` as *derived* — a task — and prints a settled
row as a question; classify by the cell's **first** word. Its *group list* keys the printed blocks by id prefix, so a
new prefix (`P6`, `P7`) lands in the count and in no table until a group for it exists: assert the printed row set
against the count (the row ids the file carries versus the number its box prints) and add the group, because a row
counted and not printed keeps every number right and the reader blind to the row. **The trigger is also a trap for a chapter that wants to show a selection**: print three register rows
under a `row` header and the check reads the chapter as the copy and demands all thirty-two open ones — name the
column `id`, print the three, and send the reader to the register's own copy for the rest.

**An index chapter's prose classifies every row, and its counts sum to the table.** "Most of these are bounds" is an
adjective standing in for a partition, and the list under it never covers the table: name the groups, name the rows
in each, and let the counts add up to the table's size, because the one row the adjective overstates is the row the
reader came for. The groups are also what the box restates — a box that says "two change a behaviour a program can
see" over a section that names twelve is the same defect one level up.

**A `state` cell holds one of the register's own words, and the prose enumerates them from the table.** A study label
that leaked into a state cell (`derived` in a row of arithmetic, say) means either the vocabulary is missing a word
or the cell is wrong; a chapter that lists the words from memory while the table carries one more prints the defect.
When such a word is adopted, the same commit carries the register's entry table, the chapter that defines the
vocabulary, and the glossary entry — the three artefacts a ruled vocabulary needs, never one of them alone.

**A documentation ticket states; it does not fix.** The code work a state chapter uncovers is a ticket (one for the
chip-level differences, and the existing build tickets for a chip not yet wired), and the plan offers the owner the
choice — state them now, or fix first — with the consequence of each. Fixing inside the book ticket makes the chapter
and the code move together, which is exactly what a lookup chapter must not do: a reader has to be able to trust the
page at the sha they have.

**No code excerpts while the parts are moving.** These chapters name the file and the type in the `code` column and
paste nothing: the chips are still changing, and an excerpt is a second copy the next chip change invalidates. Say so
once in the chapter — a reader should not wonder where the code went — and add the excerpts as a later revision when
the parts settle, with the rest of the chapter unchanged.

## Figures — fetch, crop, or place a request

A picture is sourced like a claim, and there are only three ways for one to enter the book:

- **`book/tools/fetch-figure.py <target> "<Commons title>" --note "<what it shows>"`** for a photograph or
  screenshot: it fetches the rendition the API names — Commons serves only the widths on its own list, so a request for
  1600 can come back as 1920 — and writes the provenance entry itself (Commons title and page, licence, author,
  retrieval date, the size measured from the saved bytes, sha256). A picture cannot arrive without a record. Commons rate-limits hard — the script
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

**When no available picture meets the request's own acceptance criterion**, do not keep the placeholder alive and do
not invent a caption that claims the criterion: use the best picture there is, caption it as what it actually shows,
say in the commit message which part of the request it does not satisfy and why nothing better exists (the whole
licence-cleared set held two of that machine, by one photographer, with the same blown-out badge), and offer the
owner's own camera as the replacement. A pending request that no source can fill is a decision for him, and the
figure plus its stated limitation is what lets him make it.