# The brief's life: it can be replaced under you, and its claims are hypotheses

Two rules about executing a brief, both learned the expensive way: the file you are following may not be the
file the owner is now reading, and a sentence in it about what the real part does is a hypothesis, not a
measurement.

## The brief can be replaced mid-session — re-read it at the tip, twice

The owner edits `docs/handoffs/` while a session runs. A brief can be **deleted and replaced by a new file for
the same ticket**, naming different asks, in a commit that lands after the session opened its copy. A session
that keeps executing the copy it read at minute one is answering a document that no longer exists, and its
record then contradicts the ticket.

- **Before the first edit**, and again **before you report done**:

  ```bash
  git fetch -q origin main
  git show origin/main:docs/handoffs/<the brief>     # gone? it was superseded
  git log --oneline -5 origin/main -- docs/handoffs/ # a delete + an add in one commit is the tell
  ```

  A `fatal: path … does not exist` on a brief you were told to execute means a replacement is waiting; find it by
  the ticket number, not by the old slug.
- **Re-scope, do not restart.** Keep the slices that still answer an ask in the new file, then check **every ask
  of the new file, one by one, against the tree** — quoting the row, the trace or the gate line that answers it.
  "I fixed the motor" is not an answer to "A1 raises the pin at once; A2 dates the drop by the nominal
  revolution; A3 redefines what the snapshot means; A4 grades it; A5 hears it". Each ask usually needs its own
  slice, and partial coverage is a normal outcome — say so early.
- **A superseded branch is not wasted work, but it is not evidence either.** Merge it only when the new asks are
  met. Otherwise build the corrected branch and let the old PR be closed with one line saying which brief it
  actually answered — do not rewrite the old PR's commit messages to look like the new brief.
- **The superseded brief's own reasoning may be wrong in a way that survives.** Check the *predicate* an ask
  prescribes against the mechanism, not just its shape: a snapshot rule that reads "the pin is up **and a disk is
  in**" makes an empty drive silent forever, which is the opposite of the symptom the ticket reports. Two words
  in a bundle of asks is enough to invert the ticket.

## A brief the owner names can be a closing state of a ticket already done — execute the successor it names

The owner says "execute `docs/handoffs/the-st-<n>-<slug>.md`", and that file can already be the closing state of a
ticket merged the same day: header says `Executed and closed` with a merge sha, §1 is "what the tree hands you",
§2 is residue with owners (never asks). Two reads settle it before any work — `gh api repos/<owner>/<repo>/issues/<n>
--jq .state` (closed) and the merge sha in the body/comment (`git merge-base --is-ancestor <sha> origin/main`) —
and then the closing state's **next-ticket line is the pointer**: read that ticket's brief on `origin/main` and
re-read it as the program (its §0 is the block to run, not the closed file's residue). Say in the record which
file the owner pointed at, that its ticket is closed and merged, and which brief was executed instead; if the
closing state names a successor whose brief is not on `origin/main` yet, write that brief first.

- **The file can still be the program when the ticket is already merged.** A sibling's merge lands before its docs commit, so the brief on `origin/main` can read as a complete, plausible program while the ticket is already merged and closed seconds earlier. Before cutting a worktree, read the tip's history and the tracker — `git log --oneline origin/main -5`, `gh pr list --state all --limit 3`, `gh api repos/<owner>/<repo>/issues/<n> --jq '{state, closed_at}'`; the merge commit and the closed issue are the tell, not the brief file. When it is already done: do not re-execute the file — verify what the merge landed, report the merge sha and its result, and ask the owner which brief to take next (the sibling's closing state names the successor as it lands, and before it lands the issue's last comment and the PR body say what is left). Racing a sibling still in its closing steps (its scratch directory active) is the same mistake.
- **A closing state's residue is not a to-do list for this sitting** — each piece names the ticket that owns it;
  running the closed file's §0 block on a tree where the ticket already landed measures nothing and reads as the
  session's regression.
- **The owner asks for a handoff file under a ticket number: read the ticket before writing the file.**
  `gh api repos/<owner>/<repo>/issues/<n> --jq '{state,title}'` settles it. A 404 means the number is nobody's
  yet — the owner may have misremembered it, so name the subject from the conversation and check the tracker
  rather than minting a file under a number that does not exist. A closed ticket whose brief is already the
  closing state is the residue case: the handoff is its **successor's** — file the successor ticket first
  (`gh api --method POST …/issues` returns the number), assign it, write
  `the-st-<returned>-<slug>.md` naming the closed ticket as the predecessor, and PATCH the new ticket's body
  with the handoff path. A closed ticket never gets a second brief, and its closing state is never rewritten
  into a program.
- **A brief's attribution of a measured thing is a claim about the tree, checked before anything is named after
  it.** "These pieces are <file>'s array" (for a ROM data piece, which source object owns the bytes) is verified
  against the tree's own markers — for EmuTOS data, the nearest preceding `<file>.o` row of the `.sym`,
  re-derived in a script — not against the brief's prose; a brief can attach the right count to the wrong
  object (7 pointer-table views attributed to one file's string arrays that belonged to four other objects).

## A brief's evidence must leave scratch before the session ends

A dump, decoded disk image, trace or field-table excerpt that a brief tells the next session to read is part of
the handoff, not a temporary file. `/opt/data/cache/scratch/` is pruned after a day idle and `runs/<stamp>/` is
git-ignored, so a path under either is a broken reference by the next sitting.

- **Copy it out** to a stable directory under `/opt/data/cache/` (named by topic, not by ticket number), cite
  that absolute path in the brief, and when the issue body or an earlier comment already names a scratch path,
  post the moved path in a comment so the tracker does not point at a pruned file.
- **A tool script under scratch dies with the scratch.** The same pruning takes the *programs* a brief tells
the next session to borrow (`make_walkthrough.py`, `build_html.py` and any extractor the brief names): a
re-take finds the path gone. Rewrite the pointer to what survives — the committed artefact's own behaviour
(the page's CSS, ids and script), the named structs in the C, the check that grades it — and say in the header
that the script is gone, rather than leaving a dead path the session wastes an hour hunting for. A brief that
relies on a scratch tool should copy it into the tree or into a topic-named stable directory the day it is
written.
- **Keep the dump alive only while a question remains open.** Once its field table and RAM reads are recorded and
  no follow-up question needs it, delete it rather than leaving a 300 MB file; if the brief hands an open
  question on (who called this routine, where the flicker starts), the dump and its excerpts are the next
  session's first instrument and move out of scratch with the brief.

## A brief's stated repair for a red gate row is a hypothesis about the checker

A brief names a file to edit for a gate failure and a one-line fix ("one row plus the renderer"); the check
may derive its expectation from a second file the brief never names. Read the checker's own source for where
the expected set is built before editing, and let the gate's own next message (not the brief's) decide what
is left: a book-gate `register-copy` failure lives half in the chapter's printed copy and half in the
register's `## 10` closing-list table that `render-appendices.py` builds the open set from, and a row added
to the chapter and its section alone only moves the FAIL from the chapter to the appendix
(`the-st-research-studies`' `references/book-gate.md`). Then move the prose totals each file keeps beside
its table: a sentence whose own parts already do not sum is stale before your row lands, so recount it from
the table and say in the record the delta and that the previous figure was already off.

## Grep the claim's other spellings when sweeping a correction

A correction brief quotes one sentence and one phrase; the same claim is restated in the words of the
neighbouring chapters, design rows and source lists (an `external slot boundary` also reads `not aligned
to the grid waits for the next window`, `a cycle that loses its slot waits two clocks`, `round up to 4 as
the slot phase`). Write two or three paraphrases of the claim and grep those over the tree, the numbered
"where this comes from" summaries included, and fix every hit in the same commit — the ticket's sites are a
sample, not a census.

## A brief's §0 block carries its own `TMPDIR` and env exports

Every §0 block starts with the two exports the run needs, inside the same command string (a new shell or a
`background=true` call does not inherit a previous call's `export`): the `.NET` ones and
`export TMPDIR=/opt/data/cache/scratch-<n>; mkdir -p "$TMPDIR"`. A `dotnet build` without an existing `TMPDIR`
dies with `MSB4014`/`MSB4223` ("a node of the required type InProc could not be created") on a tree that compiles
by hand, and the failure outlives the missing directory because the build server holds the old path:
`dotnet build-server shutdown`, then re-run. Write the `mkdir -p` in the block and check it by running the block
end to end (§0's own rule); a brief whose block omits it costs the next session the setup hour it exists to save.

## A physical claim about the part is a hypothesis about this guest's command stream

Tickets quote what the real part does — "the drive makes noise when the guest probes an empty drive". That is a
claim about *what the guest will do*, and the guest may not do it: a `Restore` on a drive already at `TR00` moves
no carriage, so there is nothing to hear, however true the sentence is about a real drive.

- **Grade the mechanism where it exists.** A row proving the detector fires on a track change is honest and
  worth having. A row asserting "a boot clicks" is a claim about a guest, and it needs that guest's own trace
  before it is written — sample the state each frame, and read the OS's source for the command it actually
  issues before believing the ticket's version.
- **Prove the new row red first**, even when you are confident: a row written after the fix has already landed
  frequently passes for the wrong reason. (Same discipline as any other check row.)
- **When the measurement refutes a sentence you already posted on the ticket, post a correction**: dated, with
  the command's output quoted, and with the corrected scope spelled out ("the boot's sounds are the two spindle
  edges; the click is graded on the detector's rows, and a boot that clicks needs a guest with a reason to leave
  track 0"). A record that silently disagrees with the ticket's own comment is worse than the wrong comment —
  the next session reads the ticket first.
- **The same goes for a monitor reading the owner reports.** Reproduce it at *his* rate and settings before
  theorising: a defect seen at 10 fps with a Debug build and dropped frames is not the same measurement as the
  same scenario at 50 fps, and a candidate refuted at one rate is not refuted at the other.
- **The witness fixture's guest is a hypothesis too.** A row showing the guest's handler ran (a counter
  advanced) says nothing about what the CPU was doing at the instant a boundary sample was taken — the
  counter can advance from inside an exception-entry storm reached through an unset vector cell (a guest
  that unmasks every level needs a handler or a mask at each level the machine raises every line; the
  horizontal blank is level 2, autovector `$68`). Dump the CPU's own latches (`_au`, `_at`, `IRD`, `SR`,
  the entry state) and hook the exception entries before reading a boundary sample as "the handler's"; a
  fixture whose comment claims a clean guest while it is actually crashing is a finding to fix in the
  same branch, not a detail.

## A brief's count and its byte extent are readings too — re-derive both before quoting them

The brief's §1 table is a measurement like any other, and two of its shapes go wrong without looking wrong:

- **A statement count is not the file's line count.** `wc -l statements.c` counts labels, function heads,
  closing braces, blank lines and the header comment as well; the statements are the lines carrying the
  emitted marker (`grep -c '  // 0x'` while comments are end-of-line). Verify the breakdown sums — statements +
  labels + heads + braces + blanks + header lines = total — and quote the statement count a census/check
  prints as the authority (`census.instructions`), not a line count. A brief that says "5 391 statement
  lines" over a 4 563-statement file has been read as a line count by every session that inherited it.
- **A sentence about a ticket's state is dated, and so is a "not yet" about a tool.** `the open ticket #N`,
  `no tool decodes the tracker yet`, `no builder ships in the tree` — the ticket closes and the tool lands,
  and the brief or the guide keeps telling the reader it is not done. Run
  `gh api repos/<owner>/<repo>/issues/<n> --jq .state` on every ticket number the file quotes and re-read every
  `not yet` / `open ticket` sentence against the verbs the tree prints (`analysis-cli` answers its verb list on
  a bare call), and fix them in the same edit; a re-take that inherits a closed ticket's name has verified the
  numbers and left the instructions false.
- **A declared element count is not a record count.** An array declared `T[N]` can hold per-list terminator
  slots or end rows beside the records: a 523-slot spawn array is 476 records + 47 terminators (one per
  screen), and 106 exit rows are 98 inter-screen edges + 8 level-ends. Walk each list head (stopping at the
  word `0x00FF` / the long `0xFFFFFFFF`) and assert slots, records and terminators apart; an assertion of
  "523 records" against the walk fails, and a "98 edges" quoted over 106 rows silently drops the ends.
- **An extent is arithmetic the image settles.** For a blob declaration, `address + declared length` must
  equal the next declaration's address (or the image end); the named pieces plus the residue must sum to
  the length exactly; and a sentinel array's extent ends at the terminator's own width, not at the element
  boundary. Decode `manifest.original` from the project document in python (PRG: `text` + `data` at
  `ImageStart`; `kind: "rom"`: the whole `image` at `LoadBase`; a decompiled flat body can be that shape)
  and read the actual terminator bytes — `0x00FF` and `0xFFFF` words, `0xFFFFFFFF` longs and `0xFF` bytes
  all occur in the game's data, so a brief's "the 0xFFFFFFFF sentinel" can be one field's abbreviating
  memory. A brief's end address can be off by the code run that follows the blob: locate the next
  declaration/function entry and check it equals the computed end.
- **Correct the figures in the header and the commit when they move**, quote the sum and the boundary
  addresses in the table the design rests on, and say in the commit which of the brief's figures were
  wrong and why — the next session will otherwise re-inherit the brief's number.
- **A source-derived table's row count is not a usage count.** When the generator reads a source
  file and never the emitted project (it cannot: the artifact is what it is about to rewrite), the
  rows it emits are every unambiguous name in the file — a label table carries its unused local
  labels and untouched globals too. A brief's "N enumerators" can be the count the shipped project
  *spells*: read the sibling table in the same generator as the precedent (its rows against its
  used names), land the whole vocabulary, and record the delta (`table rows / names used /
  enumerators`) in the record and the PR. Trimming rows to hit the brief's figure drops source
  vocabulary and breaks the symmetry with the sibling enum; the ambiguous-name rule (raw stays) is
  the only filter a source-only table can take.
- **A sibling brief's pin is a reading of your base tree, not of your landing.** When your landing moves
  a pin a sibling brief quotes — the shipped artifact's size/sha, the generator's function or parameter
  row counts, a check's `ok` count — patch those lines in the sibling brief in your own docs commit and
  name the landing that moved them; a sibling left on the old artifact sha reds its session's first
  check before it changes anything.

## A design ticket's home may have been taken since the brief was written

A design brief offers "a new `design/<x>.md` or a dated section of `<doc>`" based on the tree on filing
day. Before writing into the named file, `ls design/` and check whether it now exists and is **generated or
graded** (a generated block between markers, a `check-*` row, a `scripts/derive-*.sh` that rewrites it): a
hand-written proposal inside a generated block corrupts the generator's authority, and a graded document's
prose is not the place for an open proposal. Pick the other home the brief offers, add a one-line pointer
from the file the brief named (so the two authorities agree), and say in the header, the commit and the
PR which home was chosen and why. Also check the document you extend does not already carry a section
number for the same material from a sibling landing — grep the headings before picking `§5.5`.

## A boot that fails may be the image, not the machine

- **A disk that will not boot may be a broken image, not a guest the machine mishandles.** Before instrumenting
  the loader or the protection, run the image in the reference emulators (Hatari and Steem SSE are vendored in
  the tree) or ask the owner whether it boots there: a random download that fails in both is bad witness data.
  The owner can say so mid-session ("i chose a random 'rick dangerous' disk image and i can confirm it doesn't
  work in hatari or steem either") — stop the chase, put that sentence on the ticket, keep whatever real defect the
  investigation did prove as its own row and ticket, and ask for a known-good image to re-test the report.
- **A protected loader refusing the emulator's OS vector layout is not automatically our bug.** A boot block
  that decrypts under the trace exception and checks the OS's exception vectors can discriminate between ROMs
  (TOS 1.02/1.04 live at `$FC0000`, the 256K TOS 1.62 / EmuTOS at `$E00000`). Read the OS's own vector init
  before calling the refusal a defect; the CPU rule it depends on is in `the-st-68000-core`'s
  `references/emulator-cpu-oracles.md`.

## A recipe in the brief carries a precondition — state it when you write one, check it when you execute one

A brief that hands over a measurement recipe is only true inside its precondition, and the precondition is
usually "the guest is idle". One such sentence looked complete and was wrong: *take the page's digest, reload,
take it again — the two post-reload digests are the witness, the machine's frame is the same at both instants.*
False while the guest is still drawing: the AES paints the desktop's pattern first and its menu bar and icons
hundreds of frames later, so two reloads a few frames apart can be two different pictures and the comparison
proves nothing either way.

- **When you write the brief**, put the precondition in the same sentence as the recipe (`while status.cpu
  reads stopped — the guest's own STOP with the desktop idle`), not in a trap two sections down.
- **When you execute one**, read the state the recipe rests on before quoting a result. A recipe run at the
  wrong moment returns a confident wrong answer, and the sitting then "proves" the page stale or innocent.
- **Check the premise a ticket was filed on before building on it.** A number a report quotes — a colour
  census, a frame time, a dropped count — can be a state of the machine rather than a defect: the same census
  was measured on a clean boot with no fault at all. Reproduce the premise first; when it is a state, correct
  the ticket in its comment with the numbers, because the next session reads the ticket first.
- **A study's precondition is a literal table, and a value that does not reproduce verbatim is not yet "the
  question has moved".** When the ticket's table gives one value per frame and the tip gives a different
  pattern, separate the phenomenon from the literal figure: re-run the fixture at the landing the ticket was
  filed from and at the parent of any timing landing since (detached worktrees, one analysis build each),
  and sweep the sample's phases — a per-line or per-tick sweep of one frame for a boundary reading (the same
  cell rotates through a few small values when a storm or a loop is running). Say which moved and why
  before answering: a timing landing shifts the phase a boundary sample lands in, so the figure moves with
  no defect changing. Rewrite the brief's table to the tip's readings in the same edit.

## The range brief — one file for several tickets, ending at the owner's ask

When a sitting's output is several small tickets rather than one (a look's findings, a page's four defects, a
feature ask filed mid-session), write **one** brief for the range (`the-st-<first>-<last>-<slug>.md`), not one per
ticket: they share the setup block, the bar and the traps, and four files make the next session read four times.

- **Open with a table that decides the order** — one row per ticket and a last column that is the reader's first
  decision: `owner's word needed first?`, `no` for the rows whose shape is settled, `**yes** — the question` for
  the rows whose answer is a taste ruling or a design choice. The session lands the `no` rows in one sitting and
  asks for the rest, instead of stopping at the first undecided ticket.
- **A design question the range cannot decide gets its own full section**, with the numbers that make it
  answerable (a poll's cadence against an event's duration, the field the sample already carries, the two shapes
  and what each costs) — never one cell of the table. A question asked in a table gets a guess for an answer.
- **Give the per-ticket pointers** in "what the tree hands you": the file:line that will be edited for each
  ticket (the CSS rule, the projection line, the cell's builder). A range brief without them sends the session
  hunting in five places.
- **When the range came out of a look, close the file with the owner's ask** — his steps, never "please
  review": the URL and the console hook to start from, the states to visit in order, the two or three questions
  his answers decide (naming which ticket each unblocks and which are merely worth a sitting), and the one
  sentence that closes the look ticket. Keep it the last section so it is the last thing read.
- **Check the brief's own cross-references before the commit**: a header that points at `§9` for a section that
  is `§8` sends the reader hunting, and a table cell naming a section by number does the same. Read the
  headings back once.
- **The landing is a docs-only PR** (branch cut off `origin/main` inside the worktree, PR, merge read-back, one
  line on the tickets that the brief now exists); the range's tickets stay open until their own rows are green.

## A ticket handed over in chat with no brief on main

When the owner says "handle #N here" for a ticket whose sitting has not started, there is nothing to
execute on `main` — the ticket body is the program. Do it in this order:

- **Work the ticket, write the record, then write the brief once as its closing state** (the same
  `docs/handoffs/the-st-<n>-<slug>.md` name the record's header names). The record's header says the
  brief did not exist when the sitting began, so a later reader does not hunt for the program that
  was followed. Both files land in the same docs-only commit.
- **A decision ticket's own scope list is a hypothesis about the tree; measure it before refusing
  anything.** A ticket body that enumerates "old spellings" or "deprecated forms" can conflate the
  legacy emitter with canonical syntax the emitter, rename/retype passes, the equivalence table's
  fallback column or pinned witnesses still use. Before implementing refusals, classify each named
  form by who produces and consumes it (grep the source and harness, render the table, compile the
  shipped projects): refuse only what the tree proves legacy-only, keep the canonical forms, and
  record the corrected scope in the design doc, after-record and closing comment rather than
  stopping to re-ask — unless a genuine owner-only choice remains. A refusal that deletes shipped
  or table-graded syntax is a regression, not a contraction.
- **After the merge, patch the ticket body** to name the brief and the record (`gh api --method
  PATCH .../issues/N` with the JSON `{"body": ...}` built from the body you just read), and post
  the closing comment that carries the answer table, the stamps and the residue pointers — the
  ticket stays the entry point.
- **Never write a ticket number into a doc before the API returns it.** Issues and PRs share one
  counter and interleave: a PR opened in the same sitting takes the next number, so a new issue
  comes out one higher than guessed. Create the issue, read the returned `number`, then fix the
  drafts that cite it before the commit.

## A correction the owner makes to a landed design lands in three places the same turn

The design doc is committed and its design ticket is closed by the time the owner reads it, so a correction he
sends in chat dies with the session unless it is written down. Three edits, one turn:

- **The design's own sentence, replaced in place** — the corrected text with a dated `Ruled` block quoting him
  verbatim beside it ("the owner's correction after reading the first draft"). Never an `UPDATE:` appended
  under the wrong sentence: that sentence is the contract the build session codes against, and the doc must read
  as if it had always been right. Name in the commit message which sections moved, so the diff is one click to
  revert.
- **An addendum comment on the closed design ticket** — comments work on closed issues, so the closure record
  carries the owner's words and the chat message is not their only copy. Name the commit that carries the fix.
- **Trap 1 of the successor's brief** — a session reads T1 before §2, and the draft's wrong shape is exactly
  what it would otherwise implement in good faith. Quote the owner's sentence there too, with the design's
  section as the authority beside it.

A design-driven brief also cites the design's section as the contract and lists the names it fixes
(`BreakCondition`, `ChipRuns`, `MachineView`, `Breaks`, `Paused`, `Resume` — whatever the design fixes), so the
building session does not invent its own vocabulary, and its §1 carries the `file:line` of each site those
members land beside (the engine's loop, its wake paths, the store's write call sites): the design names them in
prose, not in code.

## A witness verb needs an implementation in the tree

- **A witness verb with no implementation in the tree is a work item, not a review.** When a ticket or design
  promises a round trip ("a listing re-encodes to the same bytes", "compile back to the original"), grep for
  the inverse (`Encode(`, `Compile(`, `Assemble(`) as well as the decoder or formatter: a one-way formatter over
  the decoder is not an encoder, and if it takes a live debug view rather than bytes it cannot be reused
  offline. Name the missing inverse in the brief's ask and its witness; otherwise the next session discovers
  mid-build that the round-trip witness requires building the other half of the codec.
- **Read the line a `file:line` names before attributing it to a method.** A line at the edge of a public
  predicate's range can belong to the private helper beside it; cite the method whose body actually holds that
  line, not the name the surrounding prose suggests.

**A correction the owner sends while a session is executing the brief supersedes the brief's draft shape on
the spot.** When he says the draft's separate view object / snapshot record is not what he wants and gives the
vision instead ("the machine, all the chips, signals and buses each implement a public interface aimed for the
debugger… the machine interface only exposes the chips interfaces"), stop coding the brief's class and implement
his shape; do not wait for a rewritten brief. Record the correction as a dated "as landed" block in the design
doc quoting his words and naming which brief types/names were superseded, and say the same in the after-record.
The brief's §2 asks that the correction left intact (the witnesses, the stores, the gate rows) still stand and
land unchanged.

## A ruling that lands after the ticket closed is its own landing

When the owner settles an open default or design question after the brief and the after-record are committed,
do not edit the closed record to pretend the ruling was always the tree's:

- branch from `main` for a small code commit plus its witness — the new default equals its explicit on form,
  the switch/flag yields the previous off state, and the CLI flag is exercised end to end — then a docs commit
  that updates the design doc and closing brief in place;
- append an addendum to the after-record naming the new commit and merge, and leave the first landing's
  readings, shas and default-state sentences as the history for the tree they measured;
- the branch's witness count and bar move by exactly the rows the ruling adds, and the old count stays quoted
  as the previous reading.

## A brief written from a diagnostic sweep quotes failures by address and words

A brief that turns a multi-binary sweep into work items quotes each failing subject as `binary | the verbatim
failure` and anchors on the address and expected/actual words — never on the `statements.c` line number, which
shifts when the emission mode or annotations change. Name the scratch probe that produced the sweep as a
diagnostic, not a gate: its project reference points at the worktree it was run from and needs repointing to
the new worktree, and its output file is a scratch measurement rather than a row. Require a literal C# fixture
of words or PRG bytes for each shape as the committed witness; the real binaries in the tree are the
diagnosis corpus only.

## A briefs branch ages the moment a sibling lands — rebase before the PR and read the PR's own file list

The `<n>-briefs` worktree is cut from `origin/main` when the session starts, and a brief takes hours to
write: a sibling's landing can arrive in between (#456 landed while #467's brief was being written). The
docs commit then sits on the older base, and the PR's diff **shows the sibling's files as yours** — merging
it would revert them while the brief itself looks perfect. The tell is one command:
`gh pr view <n> --json files --jq '.files[].path'` must list the brief alone; `git status -sb` shows
`behind N`. Repair: `git fetch`, `git rebase origin/main`, push `--force-with-lease`, re-read the file list,
then merge. Re-read the readings' sha at the same moment: when the sibling's diff touches only `docs/` and
analysis sources, the machine is unchanged and the brief's header says so ("byte-identical between <old>
and <new>"), with §0 re-run on the new tip.

- **When the sibling's brief covers a different ticket set (a batch on another track), name both.**
  Keep your own successor brief and make the closing brief's Next-ticket section say which file is the
  newest frontier (the sibling's batch, with its merge sha) and which ticket is the next of your own
  track; mirror the two in §2's residue list and the record's Next bullet. When the sibling's file is
  the *same* ticket, drop your commit instead (`git reset --hard origin/main`) and name theirs as the
  authority. Commit your docs on the old base and `git rebase origin/main` over the sibling's merge
  before the PR — leaving the closing brief naming a sha the tip has moved past is the same stale
  header the next sitting re-measures.

## A validation-gate ticket lands the artefact and stays open on the owner's verdict

Some tickets are not done when their rows are green: the ruling asks the owner to validate an artefact
(a table, a notation, a spec) *"before moving on"*, and a sibling ticket is blocked on his word. The
session still lands — push, PR titled `Merge #<ticket>: …` with **no `Closes` keyword**, merge through
the API — and then stops with the ticket **open** and assigned to self:

- **The ask is one comment on the ticket**, written to a file and posted with `gh issue comment <n> -F`
  (read it back through `gh api …/issues/<n>/comments --jq '.[-1]'`): the artefact's link or section,
  the counts its own check printed, and the **three or four contested decisions numbered**, each one
  line of decision / recommendation / cost. Post the same list in the PR body, and put it in the doc's
  own open-questions section so the artefact carries its own questions.
- **No successor work the verdict gates, and no successor brief**, until he answers; the hand-back says
  what awaits his verdict and names the blocked ticket, never that the merge or the next step is his.
- **When he rules**: revise the document in place (never append a second document), regenerate its
  blocks, re-run the check, and close the ticket with the graded table. A ruling that amends the artefact
  rather than accepting it is still a validation: rewrite the ruled section's heading and body as ruled,
  convert the numbered-questions section into a **rulings section** that records each answer in one line
  with the section it changed, and carry every addition into its section with a worked example and its
  lowering. If sections were inserted, renumber and grep every `§` reference inside the section. Then
  close the ticket, file and assign the successor's brief, and make that brief's traps say the **design
  document outranks the downstream ticket bodies**, which were drafted before the rulings and still name
  the superseded rule (comment placement, scope, parameter modes, array syntax). A merge or PR body that
  says `Closes #<n>` auto-closes the ticket the instant it returns — post the closing comment after the
  merge and verify it landed; never retry `gh issue close` as a failure. If a comment had been posted on
  the open ticket earlier in the exchange, one closing comment that maps each answer to its section is
  enough; do not rewrite the earlier thread, the rulings section in the doc is the record.
- **A contested spelling the ticket's own sketch gets wrong is a question, not a silent correction**:
  the table records what the tree does today (`x = 0` being a move rather than `clr` is the type case)
  and the question says which ruling it would take to change that, and what the change costs.

## A new option or output name, and the refiled ticket's brief

- **A new option or output field name is a claim about the verb's existing shape — grep the envelope and its readers before fixing it.** Read the verb's own `Prop("…")` lines and every harness row that reads them before adopting a name the ask uses: a name like `reached` can already be a **number** in the same envelope, asserted as `GetInt64()` by a check, and a second top-level key of that name is a duplicate JSON key. When the collision exists, leave the existing field's shape alone, give the new object its own top-level name (`stop`), and state the ruling in the brief's §1 table and §2 so the implementing session does not "fix" the old field.
- **A flag the ask names twice cannot share one name.** A grid's row count and a text file's path both spelled `--rows` parse into a dictionary keyed by option name, so the later value overwrites the earlier: give the second its own flag (`--rows-out`) and record the ruling in the brief, the design row and the commit.
- **A flag the ask borrows for a data output is the CLI's own payload file.** `--out` is consumed by the generic pre-parse for every verb but `extract`; when the ask writes `--out out.wav`, the data path needs its own option (`--wav`) and the brief's §1 says which flag is which.
- **A batch brief whose first ticket landed and whose second is refiled as its own single-ticket brief (`the-st-<n>-<slug>.md`) is rewritten in place as the landed ticket's closing state pointing at the new file — delete the old A2 program in the same edit.** Two files programming one ticket are two authorities; the new file is the program, the old one keeps only what the tree now hands you and the residue pointer.

## A successor brief runs the successor's own witness before it is written

The ticket body's witness is a claim about the tree like any other, and it can already be red on a row the closing session did not cause. Run it — a project's `./verify`, a check's count — before writing the successor's brief: the green-and-red result goes in the brief's §0 with the exact failure line and the ticket that owns the red (`expected … actual …`, inherited because the owning code is identical on `origin/main`), so the next session does not spend its first hour debugging the tree it was handed or read an inherited red as its own regression. A red that is a ruling question (a notation collision, a budget he sets) is filed as a ticket in the same turn and named as the brief's first trap; a red that is a plain defect in the other tree is named in §2 as not this ticket's own.

## The ticket's own ruling comment outranks the brief's paraphrase, and a filed residue owns its brief

- **When a brief offers a choice, read the ticket's ruling comments before choosing.** A brief is generated
  from the ticket body and can loosen a decision the owner already settled in a comment ("pick one or keep the
  raw address" against a ruling that an ambiguous address keeps the raw number). Read
  `gh api repos/<owner>/<repo>/issues/<n>/comments --jq '.[].body'` and follow the owner's words; picking the
  loosened option is a whole re-do of table, artifact, pins and docs. Where the rule is a precedent from an
  earlier ticket, cite it in the generator comment and the check row so the next session sees which way it went.
  A brief that repeats an old tree reading (a `cp -a` of `roms/` that is now tracked, a count from a previous
  artifact) is the same class: grep the step against the tree before copying it into the new brief.
- **When the closing session files the residue ticket as the successor, write its brief in the same turn.**
  The POST returns the number in the same call, so name `the-st-<returned>-<slug>.md` and commit it with the
  record — filing the ticket and leaving the brief to the owner's next request is the same gap one turn later.
- **A brief requested later re-measures the ticket body's counts.** A filing-day body count can be a regex
  artefact (a per-line cross-product of labels and addresses counted a block's labels as its neighbours'):
  re-derive every count from the project and the `.sym` in the brief itself, say in the header which
  filing-day figure was wrong, and PATCH the ticket body with the brief's path and the re-taken numbers in
  the landing turn. Measure a block's addresses from the source by accumulation (`.ds` sizes from the base
  label) and cross-check the `.sym` B rows; a naive regex over the annotations gives a number the check will
  disagree with.
