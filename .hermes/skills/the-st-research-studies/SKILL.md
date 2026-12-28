---
name: the-st-research-studies
description: "Use when writing a the-st study, audit or book chapter."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, research, studies, citations, campaign]
    related_skills: [research-silicon-chip-implementation, grounded-citations, the-st-68000-core]
---

# Studies, corrections and audits in `the-st`

## When to use

- Writing or extending a document under `research/` — a chip study, a standard-parts study, a protocol study, a media
  study, or a software/disk-image method study (the field's method, sources and the tree's existing capability map:
  `references/st-disk-image-analysis.md`).
- Writing a study whose subject must be **drawn** — a drive, a tape, a scanner, an actuator: the study plus a design
  contract and a synthetic view (`references/design-model-view.md`).
- **Writing or revising a chapter of the book under `book/`** — load `references/book-chapter.md` first;
  the rule there (every numbered section names its sources, every chapter is read twice, one figure per claim that
  needs a drawing) is stronger than the study gate. When `scripts/verify-book.sh` is red, `references/book-gate.md`
  maps each message prefix (`paths:`, `model-table:`, `register-copy:`, `stale:`) to its repair and carries the
  three renderer traps that keep a green run honest (the open set has two readers: the register's `## 10`
  closing-list table is what the appendix renderer reads, not only the chapter's copy).
- Correcting one of those studies, or landing its corrections in `design/`, `atari-st-hardware/` or the campaign index.
- Executing a design-only handoff: a dated design revision in `design/` plus an evidence note under `research/`, with the owner's open questions left for ruling (see "Design-only handoffs").
- Running a closing audit of a per-chip (or per-thread) campaign, or asking whether the work is finished.
- Fighting the citation gate: a study under 30 % coverage, an id that resolves to the wrong URL, `verify` refusing a
  Sources block.
- Committing and pushing `the-st` work while another session may be writing to the same remote.

Not for the 68000 core or the corpus (load `the-st-68000-core`) and not for the generic method of a chip study (load
`research-silicon-chip-implementation`).

The repository's research is a **campaign**, not a pile of documents: `docs/handoffs/silicon-research-per-chip.md` is
the index and the question set, `research/*.md` are the studies, and `design/emulator-limitations.md` is the register
of everything only a board could settle. A session that writes a study without those three is writing a fourth thing
nobody will find.

Load `research-silicon-chip-implementation` for the *method* (evidence ladders, claim labels, adjudicating
conflicts); this file is the project's plumbing — paths, gate, register rules, push protocol.

## Where a the-st lesson is stored

- **In the repository, with the code it describes.** `.hermes/skills/` (committed) holds this project's skills and a
  procedure learned while working on `the-st` is committed there in the same push — not left in the agent's profile,
  which does not travel with the clone. A fact about the *machine* is not a skill: if the lesson is "`GPIP4` is
  channel 6", it belongs in `design/` or `research/`; a skill carries procedure, gates and pitfalls.
- **Keep the two copies identical.** The profile's copy is what an agent loads with `skill_view`; the repository's is
  what a reader of the repo gets. Edit both in the same session — `.hermes/skills/README.md` carries the refresh
  recipe — and treat a divergence as a bug rather than as two versions.
- **Reconcile the two copies before editing, and never one-way.** Either side can be ahead: other sessions edit
  the repository copy directly (its skills are committed with the work), while a profile-only session leaves it
  behind — one directory held rules the other lacked, on different files, at the same moment. Run `diff -r` first and
  merge each file as the **union of both sides**; a blind `cp -r` in one direction deletes the other side's lesson and
  is worse than the divergence it was meant to fix. **Decide which side is the superset mechanically, not by reading
  the diff**: a long `diff` is mostly re-wrapping and re-worded clauses, and a deleted clause reads exactly like a
  re-wrap line by line. Count whitespace tokens per file — `Counter(profile_tokens) - Counter(repo_tokens)` over
  `re.findall(r'\S+', text)` — and treat zero leftover tokens (or punctuation-only ones, `push`. against `push`,`) as
  proof that the repo copy is the profile's older wording, so copying loses nothing. **A real word left over is not
  yet a lesson**: find the repo line that holds it and grep the profile for that line's most distinctive token — a
  leftover is usually a clause the profile *rewrote* (an older "two named layouts" where the profile says four, an
  older "rasterises an SVG" where the profile carries the recipe), and only a line with no counterpart at all is a
  repo-only lesson to merge by hand. Expect a residue of ordinary words, a few words per file over a 60 kB
  SKILL.md, as the re-wrapping shape of a rewrite; a lesson shows up as a sentence or a whole section with no
  counterpart. Only then copy one way, and finish with `diff -r` printing
  nothing. A review that can only call skill tools edits the profile and says in its report that `.hermes/skills/`
  still needs the copy — it cannot write into the clone.

## The gate

```sh
scripts/verify-research.sh research/<study>.md      # verify --min-coverage 0.30 against the shared ledger
scripts/verify-research.sh --all                   # every study in the tree
```

- **The ledger is shared and its ids are stable for the whole campaign** (`$HERMES_HOME/cache/citations/ledger.json`;
  one id per URL across every study, and the count grows — never hard-code it, and never renumber to look tidy).
  `sources.py add` returns the id, and a re-added URL returns the **existing** id. A study that renumbers to look tidy
  breaks every other study's citations. When a study adds new URLs, register them with `sources.py add --json <url>…`
  and copy the new ids into the `research/ledger.json` snapshot in the same commit — nothing compares the two (see The book).
- **The verifier has two blind spots that cost a session**: it splits sentences on `[.!?]` + whitespace and skips
  lines beginning with `|`. A citation written *after* a sentence's last period falls into a dropped fragment, and
  table rows never count at all. Put the citation before the closing period or mid-sentence, and keep the sourced
  claim in prose even when it also appears in a table. A study at 25 % is usually one editing pass away from 32 % —
  re-run the gate after every pass, not once at the end. Do not mark that prose `[unverified]` to raise the number:
  the marker is for a claim you could not source, not for a sentence you have not cited yet.
- **One sentence per line, and the heading is literally `## Sources`.** The gate counts line fragments; hard-wrapped prose under-reports and tempts mechanical
  citation appending. A numbered heading (`## 7. Sources`) is refused with "draft cites sources but has no `Sources:` block" — rename it to `## Sources` and rerun.
- **A `derived` sentence is still counted.** The verifier reads the bracket, not the label: cite the source of the
  constants in the same sentence as the arithmetic, or the study's most careful section reads as uncited. A sentence
  with more than three citations trips the verifier's warning; split it at the semicolon or the full stop rather than
  appending a fourth.
- **A table-heavy addition adds no cited sentences.** A study just over 30 % can fall under the threshold when a new
  prose section lands, even with every table sourced: the gate is a share, and tables are skipped. Re-run the gate
  after the addition, then cite the new prose or split a >3-citation sentence. **A generated block's lines are prose to
  the verifier**: every bullet a renderer emits is a sentence, so a study whose blocks grow sinks under the floor
  unless the renderer's own strings end with their citations — put the `[n]` in the generator, never in the study by
  hand, because `--check` rewrites the block and drops the hand edit.
- **When the citations fight back, remap them with a script — never by eye.** A study numbering its own Sources
  (written before the shared ledger, or copied from an older template), an id that resolves to a different URL than
  the block says, a duplicated `## Sources` heading: all are repaired mechanically with assertions on the citation
  count. The recipe, and the traps in it, are `references/study-citation-gate.md`.
- **A citation that resolves is not a citation that supports its sentence.** The verifier reads the bracket, the
  block's URL and the ledger's row — never the meaning — so a `[n]` copied from the neighbouring sentence, or
  borrowed to stand for an in-tree document, runs green and misleads the owner. In-tree facts (an ADR, a design
  file, a source type, a harness command) are named by path in prose and never given a ledger id; the ledger is for
  URLs. Sweep every `[n]` against its sentence before the push, and repair a mis-citation by citing the source where
  it is true or dropping its block line — never by deleting the ledger entry. The sweep recipe is the "id that
  resolves" section of `references/study-citation-gate.md`.
- **A red gate on your tree is not automatically your red.** `main` can carry a gate that has been failing for
  weeks (a model table naming a file that was deleted, a citation to a git-ignored tree, a generated appendix nobody
  re-rendered), and a landing that trips over it wastes the session repairing history. Run the same gate on the
  parent commit — `git worktree add ../the-st-wt/<topic>-parent <parent-sha>` — and compare the failure sets: identical
  files are debt to **file as a ticket** and say so in the commit message ("the parent reproduces these six, byte for
  byte"), and only the difference is yours to fix. The habit pays twice: the same alternating-run comparison is how a
  performance row is judged (parent vs child, median delta), never one absolute number.
- **Prove the gate fires before trusting a green run.** A checker that has only ever printed `ok` has been tested by
  nothing. Both gates ship fixtures that *must* fail, each for its own reason, and the wrapper runs them every time;
  and a check added later gets negative-tested on a real document by copying it where its paths cannot resolve. The
  defects that matter are the ones a green run cannot see — a citation block wrapped across two lines that a
  line-anchored regex cannot match, a figure link the path check never looked at.

## The shape a study takes here

`## 1. Executive summary` (question | answer | §) · `## 2. The evidence, and what each layer can answer` (a table of
layers and what each cannot say) · the chip the record shows · **the chip in operation** (one cycle, one slot, one
sector, one scan, walked with arithmetic) · `## Conflicts adjudicated` (numbered, one per disagreement, with the
falsifier) · `## What the model needs` (one row per question in our core: the claim, its tier, its home file) ·
`## The experiments that would settle the rest` (each with a pass condition) · `## What is still unknown` · licence
position · `## Sources`.

- **Labels**: `documented` / `derived` / `inferred` / `unknown`; tiers T1 (hardware-captured), T2
  (hardware-corrected or vendor prose), T3 (emulator-derived), plus `measured-elsewhere` when someone published a
  hardware number and the study only cites it.
- **The model-comparison table is the deliverable that turns a study into work**: one row per claim, the code's file
  named beside it, "aligned" or "does X instead" — with the design document's section named per row when the brief
  asks for it.
- **When the study's subject must be drawn, the deliverable is a design contract plus a synthetic mock.** The study
  settles the evidence; `design/<subsystem>-model.md` fixes the state, the immutable snapshot, the media map, the write
  path and the host view; a standalone HTML mock fed by generated data is the acceptance test for the view — never the
  emulator. The contract keeps **read and write capabilities separate** — copy protections live on what the machine
  can read but not write — and the write path **writes a sector in place and a raw track to a new file** (the original
  source unmodified; a sector-only source auto-converts), while the **write-protect tab is a user-settable media
  property**, not the file's read-only bit, and persists in a tiny `<image>.wpt` sidecar (a companion file,
  never the image); the track range defaults to the documented drive (81) and auto-raises to an image's declared
  82/83 with a `BeyondDocumentedDrive` flag, never a global 83. The recipe is `references/design-model-view.md`.
- **A scanned databook is not a datasheet, and extracting it whole is a trap.** When the part's datasheet survives only inside a multi-hundred-megabyte databook, find the part's page range from the PDF outline or the archive's own OCR text (`_djvu.txt`) and extract only those pages with `pypdf`; prefer a standalone scan when one exists. Page-selective extraction, never whole-file: a full extraction is slow and often fails, and a research subagent handed the whole book burns its session before reaching the part. Verify the output file, not the subagent's summary — a subagent's self-report can claim success with no file written.
- **The last chip's study is this project's protocol-study template** (`research/ikbd-implementation.md`): turn-taking
  walk first, then the command table with parameter counts, then the packets, the timing budget, and the drop rules.
- **A study whose deliverable is a table is three artefacts, not one.** The study prints the shape, one row per
  image, and the counted differences; the rows themselves live in a **JSON snapshot committed beside the records**
  (the way `research/ledger.json` is), because the consumer is code — a build, a host layer — and a markdown table
  cannot be looked up; and a **deriving script reproduces the JSON from the tree** and `--check`s the study's printed
  counts, so a hand edit is caught the way a figure with no manifest entry is. Never print the full table in the
  study: print the diff against a named reference, and say which counts came from the script. Procedure, the
  parsing traps and the byte-level witness: `references/rom-table-extraction.md`. **A shipped dump can disagree with
  the reconstruction of it**, so rows are per image and never per language: fetch the accepted dumps, verify the
  accept-list hash before reading a byte, and where an image's bytes differ from the tree's block, carry both and name
  the positions that moved.
  **Before proposing the data, check the join.** A table the code consumes must be keyed on something the consumer
  can produce: a per-image table keyed by the image's own 8-bit character codes is unusable by a host that only has
  Unicode until a character-set table exists, and that missing half is worth finding in the plan, not after the
  deliverable lands — a table nothing can look up is not a deliverable. **That charset is per image and read from
  the build's own control file**, never inferred from the language's name: a Latin-2 or Turkish image prints a
  different table of codes from the ones the base set gives, and the language says nothing about which.

## The owner validates the plan first — no exceptions

**Nothing is written before the owner has validated its detailed plan.** A plan is *detailed*: the sections in order,
what each will claim, the sources each will name, the figures it will draw — posted as a comment on the ticket that
owns the work (or in chat when there is no ticket) and answered there. Silence is not approval, and "obviously
right" is not an exemption: the owner's corrections have changed a chapter's order, the project's vocabulary and a
chapter's sources more than once, and a chapter written on an unvalidated plan is a chapter that gets rewritten.

The rule scales down to one study's outline and up to a phase's map — and it covers the things that are expensive to
undo: a move of files, a register of rows, a design document, a renumbering. **Ask first, in writing, with the plan
attached.**

- **A new question with no ticket yet: the plan goes to chat, and "which map owns the ticket" is one of the
  questions.** Enumerate the open maps on the tracker (`gh issue list --state open --json number,title,labels`, read
  the `wayfinder:map` labels) and let the owning ADR settle where the capability belongs before proposing one —
  ADR 0016's layer table puts the disassembler, the debugger and the memory explorer in `TheST.Emulator`, so a
  research or build ticket for them is a child of the emulator design map, not a new map. **Grep `src/` and `tools/`
  for the capability the plan calls missing** (a class name, a magic constant, a harness command) and print what
  exists beside what is absent: the tree often already carries half of it (a disk loader with its BPB and
  root-directory reader, and no FAT walk), and a gap list typed from memory gets corrected before the study is
  written. Deliver the findings and the outlined plan in the message body, numbered questions last; open no ticket,
  write no file until the owner rules.

- **The plan is one document: revise its comment, never append a second one.** A ruling that reshapes a plan is
  applied by PATCHing the same comment
  (`gh api -X PATCH repos/<owner>/<repo>/issues/comments/<id> -F body=@plan.md`) and by editing the file the body came
  from, so a reader always sees one current plan; an addendum comment leaves two, and the stale one is what a later
  session quotes. Open the body with what changed and why, so the ruling is visible without a diff. **An owner's answers
  are recorded the same way and before the prose**: a dated `Rulings — owner` block at the head of the same comment,
  the rows a ruling changed edited (a figure the plan refused, a table it shaped differently), and only then the first
  word of the chapter — a rulings block added afterwards reads as a correction of a plan that was never approved.
- **An owner's answers can arrive before the plan does.** He sometimes replies in chat to the questions the plan
  would have asked, before any comment exists. Record them as a dated `Rulings — owner, given before this plan was
  posted` block at the head of the plan when you post it, shape the rows around them, and let the plan stand for
  validation like any other: his answer to your questions is not approval of a document he has not read. Close by
  saying which defaults a one-word go accepts, so the answer you are asking for is as small as the last one.
- **An owner's answer can be a fact about the build, not a choice between your options.** When he picks the reading you
  argued against, or answers "no" to a two-way question with an explanation, do not build on either reading: ask
  **one** question that puts that reading's consequence on the table, then encode his answer as a rule about the
  document. The recurring case is a chapter about the model reading as a report on the code's current shape when his
  point is that many parts are not built yet — the fix is a **placeholder** (`declared: code to follow`), a claim
  written about the machine, and a later revision that fills the row, not a semantics argument.
- **A clarify that times out is usually the form's fault.** Five questions, each carrying a paragraph of consequence,
  get no answer; the same set as one line each — decision, recommendation, alternative — comes back submitted. Keep
  the recommendation first in every choice, keep the consequence to one sentence above the form, and if the first
  pass times out, re-ask compactly instead of proceeding on silence or splitting it into a chain of single questions.
  **When the plan is otherwise ruled and only one detail timed out, do the ruled work and put that single question as
  one line at the end of the reply** — the rule against building on silence protects the dependent artefact, not the
  whole ticket. **A question that outlives the session goes into the handoff, not into hope**: a short `The owner's
  open decisions` block — the question, its options, your recommendation, and what it gates — is what the next
  session reads, and it stops the same question being asked from scratch a week later.
- **Ask the pending questions in the message body, as a numbered list; keep the form for a blocking choice.** The
  owner answers "1. … 2. …" in prose, inside the turn, and gives a one-word ruling on each line; a form carrying three
  or four options with a sentence of consequence each came back `unanswered` twice in a session, and `unanswered` is
  not a refusal. One line per question — the decision, your recommendation, the cost — with the consequence kept to a
  clause in the body above; use the form only when the work genuinely stops until the choice returns. **An explicit
  "ask the five questions" is still a request for the body list, not for the form**: five binary choices posted as a
  form timed out unanswered, and the same five as one line of numbered prose came back "1. (a) 2. (a) …" in one
  message. Post the numbered list and stop; the form is for a single choice that blocks the work.
- **A plan comment has a shape, and the owner checks the plan against it.** The splits against every neighbouring
  chapter and part, a `§ | claim | sources | figure` row per section, one figure decision per chapter with its reason,
  the register rows listed before the prose, and three to five questions each with the consequence of its options.
  `references/book-chapter.md` §0b is that shape; a plan written without it gets corrected in the thread.
- **A ruling can also arrive between the plan and the finished prose, and then it reaches the sentences too.** Record
  it as a dated `Ruling — owner, given after this plan was posted` block at the head of the plan comment, edit the
  rows it changes, and let the "As written" block name what moved. A ruling that says *part of the record lags* is
  the dangerous kind: it is not a correction of one sentence but a **sourcing rule**, so state it once in the chapter
  that first needs it, sweep the chapters already drafted against it, and check whether a draft took its mechanism
  from the lagging file — a worked example had been read out of the chip's code where the owning ADR says something
  different, and only the sweep found it.
- **Read the newest research before the design documents.** The owner reads a plan against the latest silicon studies
  and says so when the order was wrong, so take them in this order: the ticket's own rows, then the studies — newest
  commit first, since a study's dated blocks are where the record has most recently changed its mind — then `design/`
  for the partition, the names and the registers. A plan built on `design/` alone reads as the model's view of the
  machine and gets corrected in the comment thread; one that quotes the studies' §5/§6 conflicts survives it.
- **An owner's ruling on a chapter's *reader* outranks the brief's description of its content.** When he says what the
  chapter is for ("map my Part 1 understanding onto the internals"), the chapter map's row, the file's name and the
  ticket body are all downstream of it: rewrite the plan around the ruling, and put the rename and the brief edit in
  the same comment as open items to approve rather than applying them silently.
- **An open choice is presented with its consequences, not as a menu.** When the owner must decide something the
  evidence cannot settle, say what each option changes in the read path, the write path and the view, and the
  measurement that would decide it; a bare "0 or ±400 µs?" makes him ask what the implications are, which is the
  explanation you owed first. Give each option its **cost and its failure mode** — what it must build, what it risks
  — and the **fallback** if the recommended one cannot be delivered (a layout that will not fit legibly, an excerpt
  that will not stay true). One line per option is still a menu: be able to expand any row into the mechanism in
  prose, because "explain the three decisions" is the question he will ask next.
- **Rank a host-facing option by what the reader's hands get, not by what the machine does.** When the choice is about
  what the *user* experiences — which host key types which character, how far the pointer moves, where a control sits
  — the recommendation is the option that makes the user's own action come out right, and hardware fidelity is the
  second criterion: name it in the option that loses as a cost, and never present it as the neutral default. A plan
  that recommended the machine's own semantics (send the key's *position*, so the image's layout decides the
  character) was reversed on exactly that ground — the reader would type one character and see another. State which
  criterion each option serves, and once the ruling lands, write the record's consequences in his terms (what the
  reader loses) rather than re-arguing the road not taken.
- **A design contract's owner decisions go in the plan, not in the draft.** The read/write capability split, the
  write-back policy (sector in place vs a new file for a raw write) and the write-protect tab's semantics are the
  owner's to rule; a draft that picks them silently gets rewritten. Present each option with its consequence for the
  read path, the write path and the view, and get the ruling before writing the contract.
- **Name the source of a limit before offering it as a choice.** A number in the drive's or the chip's own
  specification is a hardware guarantee; a number that exists only in a container (an analyzer's 84 cylinders, an
  image's 7-bit track field) or in the protection corpus is a **compatibility capability**. The model may expose the
  larger range, but the profile carries a flag and the view marks the extra positions — never let a compatibility
  range read as a hardware fact. "Is this only an emulator convenience?" is answered by the three sources, not by
  yes or no.

## Decision records — `docs/adr/`

**An `ours` claim has no home until an ADR records it**, and the record is accepted before the prose that cites it: the
ADR lands, then the chapter states the decision and cites the record, then the chapter's audit row moves from `ours` to
`found`. The audit file's own "what this audit did not settle" section is usually where the ADR was already predicted —
read it before planning the chapter, because it names the artefact the chapter is waiting for.

- **The ADR's plan is the draft record, posted as one comment.** The shape that came back ruled, first time:
  (1) what the record already settles, so the draft does not re-rule what another file owns — one row per item, with
  the file and what the ADR does with it (cites, restates, supersedes); (2) the genuinely open decisions, numbered;
  (3) a `§ | the claim | the sources it names` row per section the record will carry; (4) the figure decision,
  usually "none" with the reason; (5) the register rows it touches *and the ones it deliberately leaves open*;
  (6) one question per open decision, the options each with cost and failure mode, the recommendation first;
  (7) the defaults a go accepts — the files the commit will touch, and what changes if a ruling goes against the
  recommendation. Answers are one word per line, and they land as a dated `Rulings — owner` block quoting his words
  verbatim, then `Status: accepted (<date>)`, `Ticket`, `Amends`, `Feeds` — the project's own head for a record.
- **Count the questions against the list that introduces them.** "The N things no record decides" and the numbered
  questions are one list read together; a session that introduced four and asked five had to PATCH its own comment to
  fix the count before the owner read it an hour later. Assert the two numbers equal before posting.
- **While the plan waits, the handoff's item list is the menu.** Take the items no ruling can invalidate — a skills
  union, a register reading, a gate fixture — and leave the dependent artefact alone; report the comment's link and
  what landed. Drafting the document the plan is for is the one move the waiting rule exists to stop, and a session
  that waits well still ships work.
- **The plan's numbers are measured before it is posted, not after.** A plan that says what the tree carries — how
  many images, which tables, how large a difference, which files exist — is checked against the tree first, because
  the owner reads the numbers before he reads the shape and a count typed from memory is corrected in the thread.
  **Measuring is not writing**: the probes stay in the scratch directory (a scratch script that parses and prints),
  and the schema, the file names and the prose wait for the ruling — the session has to be able to say which numbers
  it measured and with what, because that is what makes the plan checkable rather than plausible.
- **A ruling that arrives after the plan rewrites the record, it does not annotate it.** The section the ruling names
  is rewritten, the resolver or table it implies is followed to its last consequence, and everything that assumed the
  old reading gets a dated note **in the same commit**: the ADR it amends, the chapter, the chapter's audit row,
  `GLOSSARY.md` (a ruling usually mints two or three words), and the ticket whose deliverable it changes (a comment on
  the ticket, never a silent body edit). Name all of them in the commit message.
- **A record states one rule and its cases.** Invariants one line each; consequences that say what a *reader* loses;
  **the road not taken written down** — `templates/adr.md` puts it at the end of §2 (what the alternative reading would
  have produced) and has §5 argue it down, and that placement matters most when the ruling went *against* the plan's
  own recommendation: an option stated only implicitly is the one a later session proposes again. Then `What this does
  not decide`, naming the ticket that owns each neighbouring question, and `What would reopen this` as a
  `falsifier | what it reopens` table. **`templates/adr.md` is the skeleton, and where a rule here and the template
  disagree the template is what ships** — a record that omitted a section this file names but the template does not
  carry was read as complete.

## The book: `book/`

**`book/` is the reader's entry point and the only authoritative statement of the machine and the model.** A new study
does not become the truth by existing: it becomes a *source* the book cites. The book's chapter map, its source policy
and the phase's tickets are in `docs/handoffs/documentation-phase.md` (map #104). It is not `docs/`: `docs/` already
carries the project's records (`adr/`, `handoffs/`, `agents/`) and stays that way — the book got its own directory at
the root.

- **A study keeps doing what it did** — evidence, labels, tiers, the register — and it gains a header line naming the
  chapters it feeds, so a reader can follow evidence → book in one hop. **That map can be computed instead of typed**:
  an archive index that derives it from the book's own `*Sources:*` lines cannot drift from the chapters, and it is the
  cheaper route when a batch of studies would each need a hand-written line — the header is for a study that wants to
  say it in its own words.
- **The book's rule is stronger than the gate's**: every numbered section names its sources on its own line
  (`*Sources: `research/<study>.md` §x; ledger [n].*`), the claim's label travels with it, and every chapter is read a
  second time against those sources with a verdict per paragraph in `book/.audit/<the chapter's own path>.md` — a
  parallel tree, so a chapter directory holds chapters and nothing else. One line per *section*, not per paragraph:
  that is the owner's granularity, and the second read is what covers the paragraphs. `scripts/verify-book.sh` is the
  mechanical half; the second read is not optional. **A `*Sources:*` line's sections are claims, not a reading list**:
  the verdict a first draft earns most often is `wrong source` — the claim cited to the section beside the one that
  says it — so each named section is the one whose own scope sentence covers that paragraph, and the scope sentence
  is worth re-reading before citing it (two sections of one manual can describe two different machines, and a design
  file's "chapter 7" can be the wrong one).
- **The book states what is true, not how we found out.** No chapter narrates a correction, a disagreement between two
  documents, or a superseded number: the reader gets the latest confirmed value, once. Where an old value is still in
  circulation and a reader will meet it, name the *consequence* — "`U201` is the keyboard link, whatever a case label
  says" — never the history. The archaeology belongs in `research/` and `design/board-inventory.md` §6, and the audit
  records the cut. This rule retires prose you have already written: a chapter that explains which document got a part
  number wrong is rewritten to state the fact, and the audit's verdict for the removed paragraph is `cut`.
- **The reader decides the voice, and the part decides the reader.** A part written for the person who owns the machine
  is a manual: what it is, what plugs in, how to use it, what it can do — capability level, with a single orienting
  sentence where an internal is unavoidable, and a hand-off to the part that owns that internal. A "product" part that
  opens with chip job lists has been written for the wrong reader, and the owner will say so. Ask who reads the part,
  and in what order they meet it, before planning its sections; end such a part with the emulator's own chapter — how
  the host's keys, mouse and pads become the machine's, how a disk becomes an image, and what the original could do
  that the model does not.
- **A hardware part's chapter is written for one machine in one configuration.** Where the record shows
  populations, revisions or alternative parts, the chapter documents the configuration the project models, states it
  once in a sentence, and says nothing about the others: a reader who owns one machine is not served by a catalogue of
  the ones they do not have, and variant talk silently turns the chapter into a second inventory. Structure it by the
  reader's *jobs*, not by the parts — compute and the part that owns the memory, display, sound, input, storage,
  coordination — give each group what it achieves for the user and what crosses to the next group, group signals and
  buses **by usage and goal** rather than by chip, and close with a table mapping each action of the user-facing part
  onto the group behind it. Designators, part numbers and packages belong to the catalogue chapter; a functional
  chapter that quotes them is a second inventory and gets sent back.
- **A chapter that describes a decision is written after that decision is recorded.** Host input mapping, accepted image
  formats, anything `ours`: if no ADR records it, the chapter's first deliverable *is* the ADR, validated by the owner —
  otherwise the chapter invents the project's contract and publishes it. Documentation must not create policy by
  accident, and a chapter is not the place to discover that a decision was never made.
- **The newest silicon implementation research wins — an owner's ruling, 2026-11-28, and it outranks every other
  precedence rule here.** An ADR, a design file, a handoff, a ticket body and an older study are all older than the
  study that last read the recovered design; when they disagree the newest study is the answer, the older document is
  corrected in place with a date, and the chapter prints one value. *"Be suspicious of anything written prior to
  that"* — so before quoting an ADR or a design file, find the newest study that touches the same fact, and expect to
  find a stale number in the older document (a parenthetical about which crystal clocks the CPU, a slot budget
  computed before the refresh counter was read).
- **A chip's code is not the hardware's witness, and one of them is known to be behind.** What the *machine* does is
  cited from a study or a design record; code is evidence only where the subject is the model or the engine (the
  queue, the verbs, a record, a log) — a chip's file can lag the newest study by a revision, and a chapter that reads
  behaviour out of it prints last month's machine. State the rule once, in the chapter that first needs it, then
  quote the engine freely. Depth and the corollary (a doc comment can lag the code too): `references/book-chapter.md`
  §1b.
- **Read the code that *selects* a table before quoting the table's shape.** An array with an obvious name looks like
  the whole record and is one branch of a selector: EmuTOS's `keytbl_fr_norm[]` reads as "the French layout", while the
  decoder takes a `shifty` word carrying Shift, Caps, Alt and Ctrl and picks among three 128-byte tables, an Alt
  override list and the dead-key lists — a record written from the one array said "both shift states" and needed a
  second commit to correct. When the evidence is a table, grep for its name where it is **indexed** (`a[scancode]`,
  the switch that chose it) as well as where it is defined, and state the state machine before the shape.
- **The selector can hold state the rule forgot.** A layout that reads as three arrays can have a second set chosen
  at run time: EmuTOS's `gr` and `ru` keep their national letters in a second table, start **unswitched**, and flip
  on a keyboard chord (`kb_switched`, `features & DUAL_KEYBOARD`) — so a table or a mapping written against the three
  visible arrays types the Latin layer and calls it the national one. Read the toggle and its initial value before
  saying which layer a rule reaches, and record the state (or the gap in the rule) in the plan rather than in the
  draft.
- **A direction or a topology is the study's or the design correction's, never the inventory's column.**
  `design/board-inventory.md` is a *reading*; where a later study adjudicated a direction (`SCLK` in / `FCLK` out,
  `LD`/`HD` the Shifter's outputs, `COLOR` a colour-clock out — `research/gst-shifter-implementation.md` §5) the chapter
  prints the study's and cites the inventory for the net only. The same rule governs **who drives what**: "bus master",
  "owner" and "driver" are topology claims, and the correction that refutes one usually lives as a **dated block at the
  head of a design file**, not in the study it supersedes — `design/subsystems-spec.md` §3 is the worked case: the DMA
  controller has no address lines, so it cannot master the bus at all, the controller performs its cycles, and the
  blitter is the board's only other master while the study still said "full bus mastership". Before asserting a master,
  a driver or an owner, grep the design file for its own `Correction — ` blocks and the study for `## Conflicts`; a
  chapter that quotes the inventory, or a study a later correction overtook, reproduces a defect the campaign already
  closed — and it is the error a second read is most likely to catch.
- **Two chapters of one part disagreeing is a defect too, and the neighbour is usually where it is fixed.** A chapter
  that restates a fact another chapter owns — a byte's lane, the order of an entry, what a "state" is — can contradict
  it in one clause and still pass its own audit, because the audit reads sources and the neighbour is not one. Sweep
  the part's neighbours for the facts a chapter borrows, and when two disagree do not quietly pick one: fix the one
  that is wrong against the source in the same commit, and **file a unit or vocabulary clash as a ticket** for the
  owner, because which of the two units moves is his ruling, not the chapter's. A part where one chapter's "state" is a
  microword and the next's is half a clock is unreadable even though every sentence is true.
- **When the book and a study disagree, that is a bug in one of them** — fix it in place with a date and land the
  correction in both, per the landing rules above. Never leave the reader with two answers. The fix is *silent in the
  book*: the chapter states the corrected value, the study keeps the evidence and the history, and neither one explains
  to a reader how the other was wrong.
- **`design/` is not the book.** It is the implementation record (ADRs, the partition, the scheduler, the register);
  the book cites it per claim. Do not fold design prose into a chapter without re-sourcing it as a claim.
- **An ADR is a decision record, and its prose about the hardware can be stale.** When an ADR's *context* contradicts a
  pin-level design reading — an ADR deriving the 68000's clock from the master while the inventory routes a separate
  8.010613 MHz oscillator to it — the chapter prints the reading and the ADR gains a dated note, because what the ADR
  records is a decision about the *model* and it usually survives the correction with one sentence changed. The same
  holds for a figure quoted inside a decision and later superseded (a refresh allowance taken from a derivation the
    resolved design overturned): print the current number, date the ADR. A plan's reading is where these turn up, so
    resolve them there rather than discovering them in prose.
  - **When a chapter describes the model's *mechanism*, the code is the record and the ADR is the thing to fix.** A
    design document's dated notes land on its invariants and its decision text; its **title, section headings, entry
    tables and pseudocode listings** are what nobody amends, and a chapter that explains the loop, the queue or a chip's
    surface will quote one of them. Read the code's own types and loop against those passages before citing them
    (`Engine.NextInstant`/`DrainInstant` against a listing that still carries a priority field and no arm for a held
    date; two entry types against a title that says three), print the code's shape, and correct the document in place
    with a dated block — never a chapter that cites a heading the invariant beneath it already overturned.
- **Part 6 (TOS) has one extra rule**: a claim about an implementation says *which* tree — real TOS 1.62 by `file:line`
  in `th-otto/tos1x` (pinned `7c6680d`; its build is byte-identical to the shipped ROM, which is what makes the source
  authoritative), EmuTOS by `file:line` in `roms/emutos-1.4/src/` (the 1.4 archive unpacked in the tree, so the path
  opens and the checker resolves it; `roms/emutos` is not in `EXTERNAL`). The two forms are absolute: a bare
  `bios/startup.S:1471` is TOS 1.62, and EmuTOS is never cited bare — once the archive is unpacked the two trees share
  file names inside one repository, so only the prefix says which system a line belongs to. EmuTOS's routine is never presented as Atari's, and `tos1x` (no licence,
  Atari-derived) is cited, never vendored. **Read that tree outside the clone**: `git clone --depth 1` at the pinned
  commit into the scratch directory, never into the repository, and cite the bare member path (`bios/startup.S:1399`,
  `common/vars.S:53`) — the checker's external list already carries `bios/`, `bdos/`, `aes/`, `vdi/`, `common/`,
  `desk/`, `system/`, `glue/` and `listings/` as trees it lists and never resolves, so the bare path is the citation
  form and `tos1x/…` is not. The chapter names the commit in its sources; the plan's anchors are grepped first.
  **The tree's own map is `references/tos1x-tree.md`** — the header's offsets, the two dispatchers, the trap-2 doors,
  and the labels that are `dbf` loop counters rather than routines (`initauto` fills the auto vectors; the AUTO folder
  is `_auto`). Read it before planning a Part 6 chapter: three of those labels read as one thing and are another.
- **An EmuTOS comparison is made on the machine the book models, never on "EmuTOS" in general.** 1.4 ships *one*
  Atari image for every model and detects the machine at boot (`bios/machine.c`, `has_blitter`), with the STE's arms
  behind `CONF_WITH_STE_SHIFTER` (`include/config.h`) and `CONF_WITH_BLITTER`; TOS 1.62 UK is the STE's own image. So a
  chapter's EmuTOS column prints the arm a **1040 STE** takes — 8 MHz, PAL, 16 colours, blitter present, DMA sound —
  and a TT or Falcon path printed as this machine's is Part 6's fatal error in a new form. Where a routine branches on
  the detected model, name the branch it took.
- **A build's default configuration is not the shipped artefact, and a define that shares a number's name is not that
  number.** The tree's `config.mak` defaults to an older version and one country while the machine ships the newest
  version in the UK language, so a chapter or plan that reads its version off a build switch (`TOSVERSION`) prints a
  release the machine never ran. Take the version, the country and the image's size from the shipped bytes — the
  four-byte header test the provisioning ADR records — or from that ADR's accept-list, and let the header's own
  arithmetic (`bra.s` over the field table to the first code offset) be the check that the field table is complete.
  - **A conditional table slot is settled from the shipped image's own table, never from the source's lines or the
    symbol map.** The trap tables carry conditional arms (`#if TP_64 /* IDE_BOOT */`, `#if ALTRAM_SUPPORT`), and a slot
    whose routine is in `glue/tos162uk.map` is **not** therefore live: the map proves a routine was linked, not that the
    table calls it — `_dmaread` is in the map and XBIOS slot 42 still points at `bios_unimpl`, `_xmxalloc` is in the map
    and GEMDOS `$44` is still `ni`. Read the artefact: the count word at the table's own address, then the vector word at
    each slot, and compare the stub's address (`bios_unimpl`, the `ni` entry) with the routine's. **Never count the
    table's `dc.l` lines either** — one `#if`/`#else` pair is one slot, and counting lines gave 66 where the image holds
    65. Reading the image is what produced 41 live XBIOS slots and 50 live GEMDOS entries; a grep of the map produced the
    wrong answer to both. Recipe and the addresses: `references/tos1x-tree.md`.
  - **A count is a fact with many homes, and every one moves in the commit that corrects it.** The slot totals printed in
    a part's chapter titles, its boxes, its §1 arithmetic, its band figure, its caption, its bridge table and the plan
    comment are one number restated;    correct one and grep the tree for the numeral before the gate is trusted, because
    each copy passes its own chapter green. **A row added to a chapter's audit is one more home of a book-wide
    count**: the phase audit's census table is regenerated (`scripts/audit-census.py --write`), the tally printed in
    that file's own prose is edited beside it with a dated parenthetical, and `--check` is run again.
- **The chapter procedure is `references/book-chapter.md`** — the provenance line's five forms, the gate's real
  checks, the audit table's verdict vocabulary, and the two-pass rule. Load it before writing a chapter; it is the
  difference between a chapter that passes the gate and one that can be trusted. **§3c is the phase's closing sweep** —
  one reader per part over the boxes and first sections, and a census that survives audits written by many sessions.
  **§8 is the Part-4 state chapter** —
  the four model states, the separate register-row vocabulary, the `declared` column, the three tests that catch a
  register the decode makes look modelled when it is dead, and the split rule for a row whose two halves sit in two
  states (never flip such a row, and never flip one on another ticket's word: the check's row proves it). **Figures** have their own recipes:
  `references/schematic-figures.md` — drawings cropped from the service manuals (rotated pages, crop rectangles
  recorded in the tool, the source hashed), the rules for photographs and screenshots, and **diagrams the book draws
  itself**: block diagrams, chains and address maps from `blocks`/`edges`/`bands` fences (`book/tools/draw-blocks.py`
  holds four named layouts — `groups`, `mapping`, `chips`, `sequence` — and the chapter's ```layout fence names one),
  and **timing diagrams** from `grid` + `signals` fences (`book/tools/draw-timing.py`: edges on a quarter-clock grid,
  one row per lane, the picture audited before it is written). Every generator's data lives in the chapter, layout in
  the script, every figure is read back from its render before it ships, and **every figure is embedded** —
  `![…](figures/…svg)` — because a `MANIFEST.json` entry with no reference in the chapter is a picture nobody sees and
  no gate checks for.
- **Each part lands with its own handoff, and the next session executes it as a contract.**
  `docs/handoffs/book-after-<part>.md` carries the state (chapters written, the sha the gate was green at), the ticket
  that comes next, the open tickets that block it, the part's figures and the traps its second readers found. State
  lives **there**, not in memory: memory is small, union-merges across devices and a consolidation batch that must fit a
  budget can be refused outright, and the handoff is the document the next session actually reads.
- **The handoff's name is the part just shipped, so it describes the work after that part.** `book-after-part-5b.md`
  is the contract for what follows 5B, not for 5B: a session told to execute "the handoff for X" reads its
  next-ticket section rather than assuming one file per part exists.
- **A session that ships a record instead of a part names its handoff after the record** (`book-after-adr-0017.md`,
  `book-after-<record>-<n>.md`, and for a data ticket `book-after-<topic>.md`) and keeps the same six sections: the
  next session globs `book-after-*`, so a handoff named `after-<topic>.md` is one nobody opens: a part's file is read first, and a handoff filed under
  neither name reads as unfinished work.
- **The handoff can be ahead of the shared tree.** The tree is typed in by other sessions, so the file may exist only
  on the remote: `git fetch origin` and read `git show origin/main:docs/handoffs/<name>.md` before reporting it
  missing, and take the state, the sha and the next ticket from that copy.
- **A handoff's "next ticket" line is a summary, and it can be wrong: settle the order from the ticket's own
  deliverables.** Three sources give an order — the handoff, the brief's §11 table, and the brief's blocking diagram
  and closing prose — and they can disagree. Test each candidate against the ticket's definition of done: a sweep
  whose deliverable is "one row per chapter" cannot run before the last part is written, whatever a table row says.
  Take the order the deliverables allow and **correct the other sources with a date** — the handoff's next line, the
  brief's table row, and the tracker edge — because the next session reads all three and follows whichever it opens
  first. **Read the ticket's own blocked-by edges too, not only the brief's table**: the edges are what the tracker
  and every later session believe, and an edge is edited rather than argued with (`addBlockedBy`/`removeBlockedBy`
  over `gh api graphql`, both issue ids from one query). Keep the blockers that are genuinely unfinished — a closed
  ticket under a real open blocker is an honest record of work done ahead of it, not a defect to clear. The owner
  re-orders in flight, so an order worth debating gets one question in the plan; an order the deliverables forbid
  gets none.
- **A plan's totals are computed, not typed.** A chapter map that claims a count ("43 chapters") must sum its parts
  wherever the number appears — brief, map body, ticket bodies — because the next session quotes it and a wrong total
  costs a correction commit. Generate the number from the list, or assert it against the list before publishing.
  **And a share borrowed from a neighbouring document's census is not this set's share**: a percentage computed over
  one corpus does not describe a different one, so recount on the set the sentence names and print the denominator
  beside it (the neighbouring page's "19.5 % of the records" was a million-record set; the corpus the chapter quotes
  had 24.2 % of 317 500).
- **A ruled vocabulary is three artefacts, not a paragraph.** When the owner rules on a term or a classification (the
  stub rule, the model's four states, a `declared` column), write it once in the chapter that owns it, add a
  `GLOSSARY.md` entry with an `_Avoid_` line of synonyms, and add a gate check that enforces it — prose and a table
  drift apart within one revision, and a checker that fires on a *header* ("any table whose header carries X and Y")
  covers every future chapter with no registration list. Negative-test it on a fixture and on a copy of a real
  chapter (break one cell) before trusting a green run.
- **A unit ruling is checked against the source's own use of the word, and the source's sentence is quoted once rather
  than renamed.** A manual can use one term in two senses: the 68000's programming manual says *"a bus cycle consists
  of eight states"* for the cycle's eight half-clocks and, in the same passage, *"wait states (full clock cycles)"*.
  Encode the ruling from the manual's own terms table and quote it: **clock period = one complete clock cycle,
  state = half a clock period, clock phase = the high or low portion of the clock, bus cycle = eight states = four
  clock periods.** Then derive the consequences instead of guessing them — with a state defined as half a clock, a
  chapter's eight `S0`–`S7` over four clocks is already the manual's usage and does not move; what moves is the
  chapter whose "state" means a two-clock microword, and a grid counted in 31.25 ns steps needs its clock named (a
  phase of the controller's 16 MHz node, not of the 8 MHz CPU). **The owner can restate a definition from memory and
  correct it in the same session**, so take the wording from the source's table, quote it in the plan, and re-derive
  the site list when the second answer lands: a definition carried into a handoff before that check is a rule the next
  session applies four times too small. Correcting the manual's quotation itself is the one repair that is always
  wrong.
- **The project's `GLOSSARY.md` and the book's glossary are two documents, and neither is the other's stub.** The root
  file is the project's own vocabulary — its writers' words, its `_Avoid_` rulings, its dated corrections — and it
  stays where it is; the book's glossary is written for the reader, names the chapter that owns each term, and may
  share a term's name while giving the reader's wording and keeping the project's `_Avoid_` list verbatim. When a
  chart row or a brief's definition of done says one becomes a stub of the other, **the row is what gets corrected
  with a date**: a stub deletes the project's record, and a copy puts a design-session word in a reader's mouth. What
  is mechanical, and worth checking, is the entry's shape — one heading, one definition, one `_Avoid_` line, no term
  defined twice — and the shared names with their shared `_Avoid_` sets, never equality of text. Trigger that check on
  the `_Avoid_:` line rather than on the file name, so a future appendix that defines terms is covered without a
  registration list, and negative-test it on a copy (a shortened avoid-list, a duplicated entry) because a check
  gated on the file's name passes its copy silently.
- **An appendix that renders a record is generated too, and checked against a fresh render.** A pin table, a
  register's open rows, a source index: the generator lives in `book/tools/`, has a `--check` mode, and the gate runs
  it both as a stage of `verify-book.sh` and as a check keyed on the appendix's own path — a hand edit is otherwise
  invisible, exactly like a figure with no manifest entry.  Prove it fires with a fixture that is the real appendix
  with one cell broken and must fail on that cell's line. **Compute the new file before opening it for write**:
  `open(path, 'w')` truncates at once, so a `--write` that opens its target and then renders it leaves an empty file
  when the render raises, and the next run reports a missing block instead of the real error. Render the record **verbatim, caveats included**: the note
  that says a pin number is unverified belongs beside the row it qualifies, and a generator that has to decide which
  sentences are caveats is a generator nobody can check. **A record that contradicts itself is what a verbatim copy
  exposes**, and the appendix owes the reader one sentence for it instead of a quiet choice: say at the top that the
  record's dated correction outranks a row it disagrees with, and that this is the one place a reading's history
  prints. Then partition the findings — an arithmetic or attribute contradiction (a count that predates the table it
  introduces, a "complete" over a section its own correction qualifies, a pin list that double-counts its own ranges)
  is fixed in the record itself with a date, and a genuine *reading* conflict (the table says `in`, the correction
  says `out`) goes to the record's open-questions section to wait for the owner's eyes, never decided inside the
  appendix. Its explanatory sections draw their examples from the rows they explain: an appendix about the
  `unmeasurable` rows illustrated them with two that were `open`, and its box said "no drawing decides" while the
  record's own list called one of them a reading. **A chapter that prints a record's rows inherits the
  record's citation form** — see `references/book-chapter.md` §2. **And its audit splits the labour rather than
  pretending**: the tables are compared to the record by the renderer check, so the delegated reader's rows are the
  written sections and the box, and the audit file says so — a reader told to audit a 326-row table returns a section
  summary, and an audit that implies it counted the rows is a fabrication in the record's own voice.
- **Two things the render check cannot see, and a later sweep is where both surface.** A count written into an
  appendix's prose must be **computed by the generator**, not typed into its string: a literal ("the `*Sources:*`
  lines of the 34 chapters") sits on both sides of the comparison and stays green for as long as the book grows past
  it — grep the generator for numerals before trusting an appendix's counts. And a path index's coverage is decided by
  the collector's own prefix list, so an entire tree in the repository can be missing while every chapter resolves:
  diff the paths the chapters cite against those prefixes, and have the "what is not listed, and why" section name
  each tree it skips (an index that explains the external tree it cannot resolve and stays silent about the vendored
  one it chose to skip reads as complete and is not).
- **A record the book must print has to exist in the tree.** The citation ledger lives in the agent's cache, outside
  the clone, so an appendix that renders it can be generated and checked nowhere else. Commit a snapshot beside the
  records (`research/ledger.json`, same shape), render from that, and say in the appendix and in the archive index
  that the working copy is the shared one — otherwise the book's own citations depend on a file no reader and no CI
  can open. **An id added to the shared ledger is copied into the snapshot in the same session**: nothing compares the
  two, so a lagging snapshot fails silently and the appendix prints last week's list while every check stays green.
- **The scaffolding is generated, never hand-maintained.** `book/manifest.json` and the README's table of contents
  come from the brief's §3 tables (`scripts/generate-book-manifest.py`), and the wrapper runs the generator with
  `--check`: a chapter cannot exist in the brief and not in the manifest, or the reverse. Unwritten chapters get **no
  stub files** — the manifest says `status: planned`, because forty empty files a reader can open are forty lies.
- **Never re-case a title with `str.capitalize()` or `.title()`.** They lowercase `TOS`, `STE`, `GEMDOS` and every
  other term the book treats as a name ("the operating system: tos as code"). Uppercase the first character only and
  keep a token table for the names the case rules get wrong.
- **A phase this size gets its own map**, not children of the design map: the destination is different, and the
  design map's body must not grow a documentation section. Create the map and all children with one script run from
  inside the clone — sub-issues and native blocking both take the numeric database id, never the issue number — and
  resolve every edge from the numbers the tracker returned. Announce the new map with a comment on the existing one
  rather than by editing its body.
- **A phase can close with one chapter provisional, and the ruling names it in three places.** When a chapter's
  subject is a contract the build has not reached ("no chip boots yet"), it may keep a status box at the phase's
  close: the box is re-dated and its grounds narrowed to what is still true — plus any paragraph that is the project's
  own reading rather than the machine's, which stays `ours` in the audit — the phase's audit file names it as the one
  provisional chapter, and the map's closing comment repeats it. A provisional chapter that only its own box mentions
  reads as an unfinished one, and a box whose grounds were true two revisions ago now overstates the gap.

## When the chart changes after it was charted

The owner will re-shape a plan in flight — rename the book's directory, insert a part, split a ticket. A plan is not
one document: it is the **brief, the map body, every child's body and every child's title**, and the tickets a later
session will quote. Do the whole set in one pass and verify it, or the next session reads two plans.

- **Rename by path shape, never by bare prefix.** `s|docs/|book/|` corrupts every legitimate `docs/adr/`,
  `docs/handoffs/` and `docs/agents/` reference in the same files. Replace the shapes that only the renamed thing has
  (`docs/part-` → `book/part-`, `docs/README.md` → `book/README.md`, the checker script's name), then grep the file
  for the old prefix and justify every surviving hit in one line. The verification is the step that finishes the job.
- **A move is one commit, and its redirect sweep is part of it.** The move's own record is a from → to table, so
  rewrite that table into a pointer at the index that now holds the mapping **before** the sweep runs: a blanket
  replace turns the `from` column into a second copy of the `to`, and every commit afterwards quotes a record that no
  longer says where anything came from. Put the mapping in the archive's own README, mark it as the one place old
  paths are printed on purpose, and let the acceptance grep exclude exactly that file — a sweep is finished when the
  leftovers are counted and explained, not when a narrowly-scoped pattern prints nothing. **Each moved file opens with
  a dated `Superseded —` block naming the chapter that replaced it**, above any caution block it already carries, and
  nothing else in it is edited: the header is the whole of the move's prose.
- **Resolve every hit against the old tree; never rewrite by prefix.** A directory prefix sends `<tree>/sub/file` into
  the flattened destination's root and loses the subdirectory, so resolve each hit in this order — the full old path,
  then a unique basename prefix inside the old subdirectory, then a directory reference — carry any `:line` or
  `:range` suffix through, and assert per rule that it matched. Elided forms (`…`, `...:596-598`) take their own rule,
  not a guess: the file they abbreviate. Print every replacement and every unresolved hit, repair by hand the few
  shapes the script could not place, and name each of them in the commit message — the move's diff is read as the
  proof that only paths changed.
- **A transform script asserts its matches, persists each one, and takes its old strings from the file's own bytes.**
  A `replace()` that finds nothing is a silent no-op: write the (old, new) pairs as a list, count before/after, and
  fail loudly when an expected pair did not match. **Persist per pair** — read, replace, write, next — rather than
  replacing all of them and writing once: one drifted old string then aborts a ten-edit pass whose good edits are
  already thrown away. And the old string is the file's bytes, not your memory of them: a blockquote's `> ` prefixes
  on every line, a wrap point you re-typed, a term an earlier pass renamed — copy the block out of the file, and when
  a pair misses, print the neighbouring lines and rebuild the pair from those.
- **Cite the tracker's numbers, never an invented ordinal.** Invents T1…T13 and a mid-flight insertion renumbers every
  label in the prose while the issues keep their numbers; the labels are then worse than nothing. The tracker hands out
  numbers on the first script run — use them in the brief from the opening draft, and in the ticket table too.
- **Let new tickets take out-of-order numbers and say so once.** A part added after charting gets the next free number
  even though it belongs in the middle of the chain; order the table by reading order, keep the numbers as the tracker
  returned them, and add one sentence explaining the disorder. Never renumber existing tickets to look tidy — every
  quote, handoff and comment already carries the old numbers.
- **A ruling that changes what a chapter *is* renames it, and that is a chart change.** A file called after the old
  subject is a claim the chapter no longer makes, and a brief row still describing the old content is a second chart.
  Grep the tree for the old name first (`grep -rn '<old-name>' --include=*.md --include=*.json --include=*.py`), then
  edit the brief's chapter-map row, the ticket body that lists the chapter, every handoff that names it, and regenerate
  the manifest — one commit. If the brief's row was also wrong about its sources (a section that holds something else
  entirely), fix that in the same pass with a dated parenthetical: the brief is the next session's contract.
- **Titles carry the old name too.** `gh issue edit <n> --title` is part of the rename; a body fixed and a title left
  stale reads as two decisions.

## The register, and what is not a ticket

**Owner's ruling (2026-11-28):** a question only a board, a scope or a meter could settle goes in
`design/emulator-limitations.md` with its state (`documented`, `measured-elsewhere`, `read`, `ours`, `open`,
`unmeasurable`), what the record already gives, what the model does instead, and the one measurement that would close
it — **never a ticket**. A ticket is a promise of work; "nobody can do this yet" is not work.

- **Search before writing `unknown`.** The STE community publishes: a forum thread, Hatari's author and the RTL's
  author have settled more than one row that looked unmeasurable.
- **Separate a reading from a measurement.** A pin name, a net, a pad's direction is a `read` — a 600 dpi crop and the
  owner's eyes — and costs an afternoon, not a session. Measurements live in the register; readings live in
  `design/board-inventory.md` §6 and the component pages.
- **A ruling is not an unknown.** "Not modelled, by decision, on this evidence" is a dated block in the study; a later
  session must not read it as a hole in the evidence.
- **A second-hand summary of a row is a pointer, not the row.** A handoff's one-liner, a ticket body and a previous
  plan's "As written" block all lag the file they summarise — a handoff can call a row an open disagreement while the
  row itself reads `documented`. Open the row before planning around the summary; where they differ the row wins, and
  the plan says which one it followed.
- **A new row lands in two places, and the index's counts are recomputed.** The row goes in its chip's (or the
  machine-level) section with its state, what the record already gives and the one probe that would close it — and it
  is added to `## 10`'s open-row list, whose own prose counts the open rows per chip. Edit that sentence in the same
  pass: an index whose count and table disagree is the failure the index exists to prevent, and the next session
  quotes the number. **Recount from the tables before quoting any count at all** — parse them, count `open` and
  `unmeasurable` separately — because the index's own prose can already disagree with its tables and with a chapter
  that printed a count for one path (recipe: `references/book-chapter.md` §8). That section also carries the three checks
  a chapter that prints the register must pass: **every `unknown` the book already prints resolves to a row**,
  **every `state` cell is one of the register's own words**, and **the chapter's tables are compared to the register
  in both directions** — the first two are invisible to the gate, the third is a gate check the chapter ships with;
  each, when it fails, is a question for the owner rather than a sentence to write around.
- **A row can be amended without being closed, and that is its own landing.** A `read` row whose oracle has been read
  but which no sheet has settled keeps its state and gains a dated amendment **inside its cell** — what was read, what
  it answered, what is left — and then `book/tools/render-appendices.py` runs and the gate is re-run; no index count
  moves, because no state did. Treat the row's own "what settles it" cell as a claim to verify: it routinely names the
  wrong file (the oracle's decode was said to live in its CPU memory file; the answer was in the initialisation file
  that copies the reset vector into RAM), and the same cell is where a half-answer belongs once found.

## Landing a study's corrections

- **Dated, in place, never annotated around.** A page with a wrong frame shape is replaced, not footnoted; the study
  carries the evidence and the addresses.
- **A retired claim lives in several files.** Grep the whole tree for the dead figure, the dead premise's vocabulary
  and the dead designator before declaring the landing complete — the IKBD session found a stale `U900` line in
  `design/partition-audit.md` and an "unresolved" row in `board-inventory.md` §2 after its four named files were done.
- **A dated correction corrects the paragraph it sits in, not the file.** The document that carries the new block
  usually still quotes the retired figure elsewhere: in its own revision history, in a later section that repeats the
  requirement, and inside another document's correction block written before the new reading. A correction that had
  just retired a pace kept the old requirement in its own sentence, and an ADR's §5 held the number its §2 had already
  replaced. After landing one correction, grep the file itself for the old value and for the sentence that states the
  requirement, and date the second occurrence rather than leaving two answers on one page.
- **A brief you execute is a document you may correct.** Tick its acceptance criteria and definition of done, and fix
  its wrong seeds in place with a dated parenthetical — the brief is read as a contract by the next session.

## The design ticket a study hands over

A study that closes on "the next ticket is the design document" hands over a **`wayfinder:grilling` child of the
design map** (for the emulator, map #1), never a build ticket, and nothing is written under `design/` until the owner
has ruled the open questions:

- **Search the tracker first** for an existing design ticket on the topic (`gh issue list --search "debugger OR
  analysis OR toolchain OR decompiler"`) and read the map's `## Not yet specified` for the fog bullet that names the
  subject. That bullet *is* the ticket: the body says it graduates the item, and the bullet is deleted from the map
  body the same session (re-fetch, remove the exact line, diff against the pre-edit fetch, `gh issue edit <map>
  --body-file`, then grep the body for the item's first words and require 0 hits).
- **Claim at creation and link the sub-issue**: `gh issue create --label wayfinder:grilling --assignee
  laurentprudhon`, then `gh api --method POST repos/<o>/<r>/issues/<map>/sub_issues -F sub_issue_id=<db id>`. Quote
  the number the tracker returned — a session that planned one got a different one twenty minutes later.
- **The body is short**: `Part of #<map>`, `## Question` naming the deliverable (`design/<topic>.md`, then the build
  map cut from its slices), `## Context` listing the study's §refs, the owner rulings already on record, the ADRs and
  design files that settle parts of it, and what the tree carries today — grepped in `src/` (`Engine.Run`, the ring
  `ValueLog`, the decoder, the seam's verbs), never typed from memory.
- **The kickoff comment carries the record first, then numbered trades**: a "what this ticket takes as given" list
  quoting the settled ADR lines (and `design/host-layer.md` §11's "Not V1" list where the gap is named), then
  `Q1…Qn`, each `(a) recommended — …`, the alternatives `(b)`, `(c)`, and `What changes if (b): …` naming which
  mechanism breaks or moves. Ask them by number in the chat reply too, one line each. The answer comes back as
  "1a 2a …"; quote it verbatim as a comment on the ticket, then write the document.
- **When the rulings land: cut the build map first, then write the document.** The document's last section is the
  slices table, so create the `wayfinder:map` (label `wayfinder:map` only — a map that also carries
  `wayfinder:task` lists itself among its own slices) with its `wayfinder:task` children (`Part of #<map>`, each
  opening with its `## Question (short — settle it here, then build)` and its own witness), link the sub-issues and
  the `blocked_by` edges from the numbers the tracker returned, and fill the map's ticket table — then write
  `design/<topic>.md` citing the map and slice numbers as the tracker gave them, commit it, post the resolution,
  close the design ticket, add the pointer and the fog removal to the design map, and announce the build map there
  with a comment. Writing the document first leaves it citing placeholder numbers and needing a second pass.
- **The document's house shape**: a status line naming the date, the ticket and that every **Ruled** block is the
  owner's verbatim quote; a `what it is and is not` opener with its taken-as-given list (the ADRs and design files
  it does not re-decide); the rulings quoted; one section per layer whose invariants each name their witness; the
  checks/witness table; `what is still open`; and the slices table last, each slice linked to its ticket with its
  blockers and its witness. Label the rest `derived` or `read` (with the file), as in a study.

## Design-only handoffs — land the docs, leave the ticket open on rulings

- A design brief delivers a **dated section in `design/<subsystem>.md`** (invariants, state table, rejected alternatives, slice order with a witness each) plus an **evidence note in `research/`** that passes the citation gate; no product code, no oracle-table or TSV `ours` edits, no bless. Where the design contradicts a sentence in an existing study, land a dated conflict note on that study in the same commit.
- **A doubly decoded register has two latches.** When one address reaches two chips (the timing latch and the Shifter plane latch of a mode register), a suite scenario that calls the Shifter's own register method directly reaches only its latch; write fixtures through the bus when both must see the store, and say when a test deliberately uses the direct path. Readback belongs to the chip that owns the readable cell — per-address stored bytes, never one latch mirrored at both addresses; a chip with no read net on the register is write-only.
- **Keep the ticket open while rulings are pending, and open no slice tickets until they land.** Post one comment: the design in a paragraph, what was found wrong in the existing tables or oracle columns, and the numbered rulings with a recommendation and an alternative each. The brief's own rule (open tickets only after the ruling) outranks the convenience of closing.
- **Stamp the handoff `DESIGN LANDED — <date> (<sha>), ticket OPEN on the N rulings`**, naming the design section, the evidence note and where the rulings live, and saying the next session needs the owner's answers rather than a second design; `the-st-virtual-chips` carries the build-side `EXECUTED — CLOSED` stamp, which a design ticket never gets while it is open.
- **Check the tracker for a duplicate before executing**: `gh search issues --repo <owner>/<repo>` with several keyword variants (title words, register names, the concept), open and closed, and report that the ticket is the only one plus which neighbouring tickets are not it.

### When the rulings land — the design is reshaped, not patched

- **An answer of "moot" is a ruling for the deeper model, not a gap in the answer.** The owner calls some open
  questions moot once he has chosen the physically faithful machine over the slice's approximations (a field's
  line count captured at line 0 against a live counter whose count is emergent; a readback question against two
  latches in different chips). Do not re-argue the withdrawn options or keep the slice plan: open the new
  design with a rulings table (`question | ruling`, naming why each fell) and say which old design it supersedes.
- **Design the model as the device, and explain it that way first.** He validates a model through the physical
  picture — the beam, its counters and comparators, the pins, what the emitter puts out each tick — and the
  structure follows the diagram, not the reverse. A snapshot frozen per line or per field, or a buffer chosen
  per mode, is the approximation he rejects as soon as the live mechanism is explained; state what the device
  does mechanically, and let each phenomenon (the border that opens, the shift that follows a write) be a
  consequence rather than a special case. Explain the data structure after that, never before.
- **The machine's output is the device's output; the structure behind it is a debug artifact.** For a
  display, the deliverable is coloured pixels on the simulated monitor — a fixed-size face for the tube
  plugged (`Monitor` is a power-on input) — committed at each field; the per-tick beam (lines, spans,
  per-tick RGB) is an opt-in *capture* for whoever wants the "how was this frame generated" explanation,
  never the contract the host or the Emulator depends on. Put the device (tube, face geometry, projection,
  `OutOfRange` flag) in the machine's model and make the Emulator a copier of the committed picture; a
  host-side projection of raw machine state is the shape he replaces. A monitor has no line counter: its
  vertical is time within the field (a field fills the tube height whatever its line count, so 263- and
  313-line fields give the same rectangle), its horizontal is ticks since HSYNC against its own reference
  sweep, and the field's line count is emergent from the live comparators — if "how many lines is this?"
  needs a stored variable, the model is wrong.
- **An attribute that can change inside the unit is a span list, not a scalar.** Before fixing a field per
  line, field or snapshot, ask whether a store can change it mid-line (a mode latch, a window edge, the line
  length). Fixing a `PlaneMode` on a line reads natural and is wrong the first time a mode write lands at
  cycle 376; the line carries coalesced `(start, ticks, value)` spans that tile the unit (one for a normal
  line, two after a mid-line change), and the resolved per-tick cells already show the change as a
  run-width change. The owner reviews data contracts for exactly this question.
- **A replacement design is its own dated file (`design/<topic>.md`).** Mark the superseded section of the
  existing design file with a dated `Superseded — <date>` block at its head and rewrite its pointer block; keep
  the old section as the record rather than deleting history. The new doc's header names what it supersedes and
  what it delivers, its rulings table is §1, and its ticket table is the last section. `the-st-handoffs`
  carries the shape of the single implementation brief that follows.
- **Cut the implementation tickets in two passes.** Create the parent first (`enhancement`), create each child
  referencing the parent (its opening line names the parent and the design section it implements, plus its own
  scope and Done when), then `gh issue edit` the parent to insert the child numbers the tracker returned. Never
  pre-number the children: a sibling session files issues in the same window and the tracker's numbers move.
- **Close what the new design delivers, in the same turn.** Comment and close the superseded design ticket as
  delivered (the rulings comment names the replacement commit and the new parent), and comment and close any
  DEFER ticket the model now implements into that parent — after linking the two sides, so the tracker shows
  the design, the deferral and the implementing ticket as one thread instead of three open items.
- **Restate the tree's own deltas in the design rather than leaving them for the implementer to find**: where
  the tree's constants disagree with the transcribed test table, name the disagreement (which unit, which
  offset), and say the checks that depend on it will move. Those lines are what the implementation brief repeats
  in its "what the tree hands you" section; a design without them ships an implementer who reads a moved picture
  as a regression.

## Commit and push — the remote has other writers

- Work in a **worktree** (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`); the shared tree is typed
  in by other sessions and a `git commit -a` there sweeps whatever is uncommitted into a stranger's commit.
- **A measurement base is not a landing base.** A design or survey session often cherry-picks an unmerged suite/oracle commit onto its worktree off `origin/main` because the rows it needs live only there. Landing the docs then means extracting your own commit: `git checkout -B <docs-branch> origin/main`, `git cherry-pick <docs-sha>`, confirm `git log --oneline -2` shows the docs commit directly on the main tip, then push `HEAD:main` — pushing the original branch would land the other ticket's unmerged suite on main as well. A design doc that cites rows from that unmerged TSV names the suite branch and commit in its text, since the file does not exist on main yet.
- **Stage the files you mean; never `git add <dir>` on a branch that was rebased.** A branch rebased onto an older
  `main` keeps its own, older copies of everything `main` gained afterwards, so `git add src/ tools/ scripts/` records
  those files as **reverted** and files that exist only upstream as **deleted** — and the gate stays green, because
  the check that would have failed is often the step deleted with them (a `check-*` file, its `validate.sh` stage,
  its dispatch arm). Before committing, read `git status` for `D` rows; after every push, run
  `git diff --diff-filter=DA --name-status <previous-tip>` in the worktree — an `A` or `D` row you did not intend is
  another session's work, and the same check on the shared tree's fast-forward output (`delete mode …`) catches it
  late. Repair by a three-way merge of your commit against theirs for the files both touched
  (`git merge-file -p ours base theirs`, base = the old `main`), then restore their untouched files verbatim —
  **never** a `git checkout <tip> -- <file>` sweep over everything that differs, which deletes your own edits to the
  same file. Tell the other ticket what happened in a comment once it is fixed: a closed ticket whose work briefly
  vanished from `main` otherwise reads as a history where its check never ran.
- **A fresh worktree has no gate corpus and no vendored microcode.** `tests/680x0/mame/` and
  `research/vendor/m68000/` are git-ignored — the subdirectories are, while `tests/680x0/` itself also carries a few MB
  of committed JSON, so `rm -rf tests/680x0` in a fresh worktree deletes tracked files and fills `git status` with `D`
  rows (restore with `git checkout -- tests/680x0`); never copy that tree to give a reader a corpus — point the reader
  at the shared tree's path. A worktree that looks complete answers "run
  scripts/fetch-m68000-microcode.sh first" and every corpus-mining script finds nothing: copy the pinned files from
  the shared tree and prove them with `sha256sum -c SHA256SUMS` (or run the fetch scripts) before an empty answer is
  read as a finding, and point a delegated reader at the shared tree's copy, read-only. The gate's own symptom is one
  chapter failing `paths: research/vendor/m68000/m68000.lst does not exist` while it is green at `origin/main` —
  that is the missing copy, not the chapter: copy it before reading a red run as a defect.
- **Write the message to a file** and `git commit -F <path>`; never chain a heredoc into `git push`, and never pass
  one with `-m "…"` — a backticked token inside it is command substitution, so the shell *runs* it and the message
  silently loses the word. If a damaged message is already pushed, amend it (`git commit --amend -F <path>`) and
  `--force-with-lease` the tip, only after `git rev-parse HEAD origin/main` agrees.
- **Expect the push to lose the race, and rebase in a loop.** A concurrent session pushed three times during one
  documentation session; `git push origin HEAD:main` is rejected as non-fast-forward and the fix is
  `git fetch && git rebase origin/main` then retry — not a force push. Force only with `--force-with-lease` after
  `git rev-parse HEAD origin/main` agrees.
- **Test the push's own exit code, not a pipe's.** `if git push … | tail -2; then` always succeeds — the status is
  `tail`'s — so the loop never rebases and the next iteration pushes the same stale branch. Test `git push` directly
  (`if git push … > /tmp/push.log 2>&1; then break; fi`) or grep the log for `rejected`, and assert
  `git rev-parse HEAD origin/main` prints one sha before moving on.
- **A rebase over a concurrent edit conflicts in the shared register** (`design/emulator-limitations.md` is the
  popular file): resolve by keeping *both* sides' new sections and renumbering headings once, then re-check
  `grep -n '^## '` for a duplicated or skipped number. A conflict in the register's **table** follows the same rule:
  keep both sides' rows; a resolve that drops a row silently deletes an open question, and the table's column count is
  the second check.
- **`git rebase --continue` needs an editor environment when the terminal has none** — it fails with
  `Terminal is dumb, but EDITOR unset`; run `GIT_EDITOR=true git rebase --continue` with the prepared message. The
  same applies to an edit during the rebase.
- **A stale shell token is not a dead credential.** When `gh` answers `invalid header field value for "Authorization"`
  (or `gh auth status` calls the token invalid), the exported `GH_TOKEN` is the expired one while the working token is
  the one the clone's remote URL embeds: `export GH_TOKEN=$(git remote get-url origin | sed -E
  's|https://x-access-token:([^@]*)@.*|\1|')`, then confirm with `gh api user -q .login` before any write. The token
  is not in the environment file, and `gh auth setup-git` still applies once per clone.
- **Fast-forward the shared tree afterwards** (`git merge --ff-only origin/main` there) and assert with
  `git rev-parse HEAD origin/main` printing the same sha, plus `git status --short` empty.
- **Re-run the gate after a rebase, before reporting green.** A rebase replays your commit on another session's work,
  which may have touched `book/`, `design/` or the checker itself, so the green run you remember is a different tree's:
  `scripts/verify-book.sh` on the rebased worktree, and once more after the `--ff-only` merge, before the sha is quoted
  as green.
- **If you slip and write into the shared tree, move the file into the worktree — never `rm -rf` there.** A deletion
  inside a tree another session is typing in trips the approval gate and stalls the turn, and a stray file is
  harmless once the same path is tracked; `mv` loses nothing and claims nothing.

## The vendored trees are documentation archives

`hatari/`, `neost/` and `steemsse-V4.2.0_R10/` are checked in, and their `doc/` directories carry the kind of
evidence the web no longer does: Hatari's `ikbd.c` header is a ROM analysis with buffer addresses and drop rules,
Steem's `steem/doc/SSE/` holds a commented disassembly and a RAM map of the IKBD's mask ROM, and
`3rdparty/doc/` holds Atari's own protocol text. `dev-docs.atariforge.org`, the campaign's old document host, no
longer resolves. **Grep the vendored trees for the chip's name and for `doc/` before searching the web**, and cite the
file and the address rather than a summary of it.

**An operating system is readable source if somebody reproduced it byte for byte.** Before writing that something can
only be disassembled, look for a rebuild project whose output hashes equal the shipped image: byte-equality is what
licenses `file:line` citations into code nobody publishes sources for, and it turns a Part of the book from
disassembly addresses into readable module directories. Check the claim before trusting it — the rebuild's ROM hash
against the retail dump we already hashed — and cite the tree by path and **pinned commit**, never vendored when it
carries no licence.

**The project's own licence is Apache-2.0, and a derived artefact is named, not implied.** A transcription of a
chip's mask-ROM program into this project's language — the keyboard controller's firmware, routine by routine,
each routine carrying its ROM address — is the project's file *and* the vendor's logic at once: declare it in
`NOTICE` in the project's own voice, name the disassembly it was read from, say that no ROM image is bundled,
required or redistributed, and never let the record read as a clean-room model — the address in every method is
the evidence it is a transcription, and a method that cannot name its ROM address does not belong in the file.
**Vendored GPL-3 trees stay references**: a core inside one cannot be ported into an Apache-2.0 tree whatever
it would save, and an option that assumed it could is withdrawn rather than argued.

**The STE video timing's community record is web-resident and ledger-worthy.** The GLUE/Shifter state-machine
tables (the horizontal and vertical tests, `PRELOAD`, the line-length table, wakestates) are the AtariForumWiki
`ST_STE_Scanlines` page, cited through its temlib.org mirror; the scene's techniques are the ST Connexion
Overscan Techniques parts I–II (alive.atari.org/alive9 and /alive11), Aldabase's fullscreen history, Delta
Force's fullscreen article and Lockstep's docs. Register a new URL with `sources.py add --json` before citing it,
read a long `web_extract` result from its spillover file with `grep` rather than fetching the page again, and
when a survey serves a question the tree already answers in a vendored emulator's source, cite the vendored
file beside the web source.

## Running the closing audit

The audit's rule is the campaign's stopping rule: **every open question in our core has either a labelled claim or an
explicit `unknown` with the experiment that would settle it.** Walk it in three directions and write all three down:

1. **Study → home.** Every row of every study's "what the model needs" has a claim, a tier and a design file; every
   row of every "what is still unknown" is a register row (or a `read` in the inventory).
2. **Design → study.** Every `unknown`/`unverified`/TODO marker in `design/*.md` is either a claim the studies
   settled or a register row. `grep -niE "unknown|unverified|TODO|TBD|open question" design/*.md` is the whole check,
   and the answer is short when the repository is disciplined.
3. **The seven questions, per chip** (`docs/handoffs/silicon-research-per-chip.md` §2): images, clocking/counting,
   control structure, registers/latches, datapath, documented-vs-real, what the model needs. A chip whose study
   answers six of seven has a gap the audit names.

The deliverable is `docs/handoffs/silicon-closing-audit.md`: the per-chip matrix, the orphans with a disposition (register
row landed / claim landed / ruled not modelled / reading with its route), the register's state afterwards, and the
verdict on the stopping rule. **Land the orphans in the same session** — an audit that only lists them has moved the
debt, not closed it.

- **Expect the oldest studies to carry the most orphans.** A study cannot leak into a file that did not exist when it
  was written, so the register looks complete while the studies that predate it keep their residue in their own "what
  is still unknown" section — that is where the rows to land are, and the register's row count is never evidence of
  completeness.
- **A chip's section of the register can be entirely missing.** Walk the campaign index's chip list against the
  register's headings before auditing any row: a part studied before the register existed can have no section at all.
