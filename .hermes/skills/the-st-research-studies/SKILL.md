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
  study.
- Writing a study whose subject must be **drawn** — a drive, a tape, a scanner, an actuator: the study plus a design
  contract and a synthetic view (`references/design-model-view.md`).
- **Writing or revising a chapter of the book under `book/`** — load `references/book-chapter.md` first;
  the rule there (every numbered section names its sources, every chapter is read twice, one figure per claim that
  needs a drawing) is stronger than the study gate.
- Correcting one of those studies, or landing its corrections in `design/`, `atari-st-hardware/` or the campaign index.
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
  proof that the repo copy is the profile's older wording, so copying loses nothing; any real word left over is a
  lesson only the repo has and gets merged by hand. Only then copy one way, and finish with `diff -r` printing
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
  breaks every other study's citations.
- **The verifier has two blind spots that cost a session**: it splits sentences on `[.!?]` + whitespace and skips
  lines beginning with `|`. A citation written *after* a sentence's last period falls into a dropped fragment, and
  table rows never count at all. Put the citation before the closing period or mid-sentence, and keep the sourced
  claim in prose even when it also appears in a table. A study at 25 % is usually one editing pass away from 32 % —
  re-run the gate after every pass, not once at the end. Do not mark that prose `[unverified]` to raise the number:
  the marker is for a claim you could not source, not for a sentence you have not cited yet.
- **One sentence per line.** The gate counts line fragments; hard-wrapped prose under-reports and tempts mechanical
  citation appending.
- **A `derived` sentence is still counted.** The verifier reads the bracket, not the label: cite the source of the
  constants in the same sentence as the arithmetic, or the study's most careful section reads as uncited. A sentence
  with more than three citations trips the verifier's warning; split it at the semicolon or the full stop rather than
  appending a fourth.
- **A table-heavy addition adds no cited sentences.** A study just over 30 % can fall under the threshold when a new
  prose section lands, even with every table sourced: the gate is a share, and tables are skipped. Re-run the gate
  after the addition, then cite the new prose or split a >3-citation sentence.
- **When the citations fight back, remap them with a script — never by eye.** A study numbering its own Sources
  (written before the shared ledger, or copied from an older template), an id that resolves to a different URL than
  the block says, a duplicated `## Sources` heading: all are repaired mechanically with assertions on the citation
  count. The recipe, and the traps in it, are `references/study-citation-gate.md`.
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
- **The last chip's study is this project's protocol-study template** (`research/ikbd-implementation.md`): turn-taking
  walk first, then the command table with parameter counts, then the packets, the timing budget, and the drop rules.

## The owner validates the plan first — no exceptions

**Nothing is written before the owner has validated its detailed plan.** A plan is *detailed*: the sections in order,
what each will claim, the sources each will name, the figures it will draw — posted as a comment on the ticket that
owns the work (or in chat when there is no ticket) and answered there. Silence is not approval, and "obviously
right" is not an exemption: the owner's corrections have changed a chapter's order, the project's vocabulary and a
chapter's sources more than once, and a chapter written on an unvalidated plan is a chapter that gets rewritten.

The rule scales down to one study's outline and up to a phase's map — and it covers the things that are expensive to
undo: a move of files, a register of rows, a design document, a renumbering. **Ask first, in writing, with the plan
attached.**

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

## The book: `book/`

**`book/` is the reader's entry point and the only authoritative statement of the machine and the model.** A new study
does not become the truth by existing: it becomes a *source* the book cites. The book's chapter map, its source policy
and the phase's tickets are in `docs/handoffs/documentation-phase.md` (map #104). It is not `docs/`: `docs/` already
carries the project's records (`adr/`, `handoffs/`, `agents/`) and stays that way — the book got its own directory at
the root.

- **A study keeps doing what it did** — evidence, labels, tiers, the register — and it gains a header line naming the
  chapters it feeds, so a reader can follow evidence → book in one hop.
- **The book's rule is stronger than the gate's**: every numbered section names its sources on its own line
  (`*Sources: `research/<study>.md` §x; ledger [n].*`), the claim's label travels with it, and every chapter is read a
  second time against those sources with a verdict per paragraph in `book/.audit/<the chapter's own path>.md` — a
  parallel tree, so a chapter directory holds chapters and nothing else. One line per *section*, not per paragraph:
  that is the owner's granularity, and the second read is what covers the paragraphs. `scripts/verify-book.sh` is the
  mechanical half; the second read is not optional.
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
  opens and the checker resolves it; `roms/emutos` is not in `EXTERNAL`). EmuTOS's routine is never presented as Atari's, and `tos1x` (no licence,
  Atari-derived) is cited, never vendored.
- **An EmuTOS comparison is made on the machine the book models, never on "EmuTOS" in general.** 1.4 ships *one*
  Atari image for every model and detects the machine at boot (`bios/machine.c`, `has_blitter`), with the STE's arms
  behind `CONF_WITH_STE_SHIFTER` (`include/config.h`) and `CONF_WITH_BLITTER`; TOS 1.62 UK is the STE's own image. So a
  chapter's EmuTOS column prints the arm a **1040 STE** takes — 8 MHz, PAL, 16 colours, blitter present, DMA sound —
  and a TT or Falcon path printed as this machine's is Part 6's fatal error in a new form. Where a routine branches on
  the detected model, name the branch it took.
- **The chapter procedure is `references/book-chapter.md`** — the provenance line's five forms, the gate's real
  checks, the audit table's verdict vocabulary, and the two-pass rule. Load it before writing a chapter; it is the
  difference between a chapter that passes the gate and one that can be trusted. **§8 is the Part-4 state chapter** —
  the four model states, the separate register-row vocabulary, the `declared` column, and the three tests that catch a
  register the decode makes look modelled when it is dead. **Figures** have their own recipes:
  `references/schematic-figures.md` — drawings cropped from the service manuals (rotated pages, crop rectangles
  recorded in the tool, the source hashed), the rules for photographs and screenshots, and **diagrams the book draws
  itself** (a block diagram or a chain from `blocks`/`edges` fences, a to-scale address map from a `bands` fence;
  `book/tools/draw-blocks.py` holds two named layouts and the chapter names one, geometry audited arithmetically and
  the rendered picture read back before it ships).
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

## When the chart changes after it was charted

The owner will re-shape a plan in flight — rename the book's directory, insert a part, split a ticket. A plan is not
one document: it is the **brief, the map body, every child's body and every child's title**, and the tickets a later
session will quote. Do the whole set in one pass and verify it, or the next session reads two plans.

- **Rename by path shape, never by bare prefix.** `s|docs/|book/|` corrupts every legitimate `docs/adr/`,
  `docs/handoffs/` and `docs/agents/` reference in the same files. Replace the shapes that only the renamed thing has
  (`docs/part-` → `book/part-`, `docs/README.md` → `book/README.md`, the checker script's name), then grep the file
  for the old prefix and justify every surviving hit in one line. The verification is the step that finishes the job.
- **A transform script asserts its matches.** A `replace()` that finds nothing is a silent no-op: write the
  (old, new) pairs as a list, count before/after, and fail loudly when an expected pair did not match — the leftover
  hits in this session were exactly the pairs whose wording had already drifted.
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

## Commit and push — the remote has other writers

- Work in a **worktree** (`git worktree add ../the-st-wt/<topic> -b <topic> origin/main`); the shared tree is typed
  in by other sessions and a `git commit -a` there sweeps whatever is uncommitted into a stranger's commit.
- **A fresh worktree has no gate corpus and no vendored microcode.** `tests/680x0/mame/` and
  `research/vendor/m68000/` are git-ignored, so a worktree that looks complete answers "run
  scripts/fetch-m68000-microcode.sh first" and every corpus-mining script finds nothing: copy the pinned files from
  the shared tree and prove them with `sha256sum -c SHA256SUMS` (or run the fetch scripts) before an empty answer is
  read as a finding, and point a delegated reader at the shared tree's copy, read-only.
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
