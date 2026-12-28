# Batch briefs — one file, N doors

The owner asks for it in so many words ("write a single handoff file for `<a>` and `<b>`", then for four), and
the file is named `the-st-<first>-<last>-<slug>.md`: the slug names the **class** the tickets share (the doors
between page and machine, one machine seen twice), never the first ticket's own title. Read the number in his
ask: "write handoff **files** for …" (plural) is the parallel-frontier shape below — one brief per ticket,
landed in one docs PR; "a handoff **file** for #a, #b, #c, #d" (singular) is this one-file shape. The sections are the
single-ticket brief's, with these changes.

- **The header carries a per-ticket table** — `ticket | the door | the state on <sha>` — before §0, so a
  session reads in one screen which of them is a fix, which a search, and which a close.
- **A batch written in one turn shares one §0 verification.** Run the fresh-worktree setup, build and
  readings once on the named tip and quote the same fenced summary block in each file; only each block's
  branch/worktree/`TMPDIR` names and its own extra readings differ. Run it before committing any of the
  files — a §0 defect repeated in four files costs four sessions the setup hour.
- **A named CLI option or channel slot in a ticket is a claim about the verb's own code, not the shared
  parser.** Grep the option inside the verb that should consume it — an option parsed centrally can be
  accepted by every verb and silently ignored by the one the witness names (no error, no file) — and grep
  every channel that claims the slot (`Channel` equality is `Kind + Id` and `Engine.LogInternal` keys by id,
  so two channels can claim one slot and share one `ValueLog`). Put each tree fact in the header or that
  ticket's §1, in the ticket's own comment, and in the ask's traps; if it is a defect beside the ticket, say
  whose ruling or ticket it belongs to.
- **A tool ticket's ask is the general instrument, never one title's shape.** The owner's ruling for
  anything in the missing-tooling register: the verb, its options, its defaults and its output serve any
  boot, any image, any project, any guide — no frame numbers, no one game's state bytes or record layouts in
  the ask or an option's default. Put the worked example's numbers in §1, the traps and the
  external-acceptance line (not committed); a brief whose ask cites one title's addresses bakes that title
  into the emulator. The same wording applies to the tickets it covers — rewrite an ask that carries one
  title's facts before writing the brief around it (companion rule in `the-st-game-revival`: the register
  and the tool tickets are title-agnostic).
- **When the owner's request embeds a design question in the handoff ask, answer it in the brief before §0.**
  Quote the question and give a direct recommendation as its own section — what exists, what not to build,
  and why — so the next session executes the answer rather than re-litigating it. A question about a
  complete oracle-derived test suite, for example, gets a scope decision (small per-mechanism fixture
  matrix plus the existing oracle spine, not a mirror of two disagreeing emulators), not a deferred note.
- **A batch whose tickets themselves carry open rulings (a body that says "decision needed (owner's
  taste)" or "the owner's ruling asked") gets a numbered rulings section before §0.** One `Q<n>` per
  such ticket: its question quoted from the body, a **direct recommendation** with its reason, and what
  each answer means for the tree. The `A<n>` for a ruling ticket is *the ruling* — his sentence lands
  beside the measured numbers in the design doc and the ticket closes, or, when he picks the option that
  carries code, a new ticket is filed naming what he approved and the old number closes pointing at it —
  never an option built on the session's guess. Tell the session to put the questions in its **first**
  message, since the `A<n>`s that depend on them wait; the recommendation is what to propose, not a
  verdict cell (the rulings are the owner's).
- **When the owner says "ask me all questions you need, before writing the handoff", stop and ask them
  before drafting.** Put every ruling question in one numbered list/form, with a recommended choice and its
  reason per question. A timed-out or unanswered form is **not** an answer: do not write the brief; restate
  the questions in chat and wait for his reply. Once answered, add an **Owner's answers** section before §0
  quoting each answer verbatim (the chosen option, including where he overrules the recommendation or an
  audit's verdict), and make every `A<n>` implement that ruling, not the earlier recommendation.
- **An answer that overrules an audit or design sentence updates that document in the same docs commit.**
  Rewrite its recommendation row, any count/marker the ruling contradicts and its reopen condition in place,
  re-take those numbers on the current tip first, and say in the commit what moved; a brief and an audit
  report that disagree on the ruled behaviour are two authorities. Put each ruling in the affected ticket's
  comment too.
- **Take the measurement a brief deferred to another ticket before you write the batch.** A brief that split
  two tickets ends with "one measurement separates them" and names the instrument; that sentence is an
  instruction to *you*, and its answer can invert the plan — two symptoms that read like one boolean turn out to
  be the two halves of one rule (a line that never falls against a line that never rises), or a ticket a blocker
  was said to cause turns out to be independent of it. Read both tickets at the same instant with the same
  instrument and put the two readings side by side in the header's table: that pair is what makes the batch one
  file rather than two briefs stapled together, and it is the strongest thing such a file carries.
- **§1 repeats the `bullet | the tree today` table once per ticket**, under its own heading. A four-ticket
  brief whose §1 is one merged table loses the property that makes it usable: each ticket's claims are
  re-taken against the tree separately, and the merge is where a stale claim survives.
- **§2's asks are numbered `A1`…`An` in the order to take them, each with its own witness and its own cost
  in pair terms**, and the order is by price rather than by ticket number: a host-side one-number fix goes
  before a projection member, which goes before a search, which goes before anything needing an instrument
  that does not exist yet. **An owner's ordering word ("bugs first") outranks the price sort**: take the
  defect tickets first, then the ruled feature tickets by dependency and price, and say in the ordering
  reason which ruling row is pulled forward as a prerequisite.
- **A ticket whose fix is already on `main` is an `A<n>` that reads "the close", not a fix.** Name the sha
  that carries it and the guards it put where (`file:line`), then the residue — usually a row that cannot
  exist because the harness has no door for it, which is its own instrument ticket. A multi-ticket brief
  that plans a landed ticket as work sends the next session to re-implement it under a fresh commit.
- **A ticket another body names as a blocker becomes the first `A<n>` of the ticket that names it.** When
  `#b`'s ask cannot read right until `#a` lands (a projection member the tooltips read, a field a panel
  needs), the brief makes `#a` its own slice with its own commit and its own witness — and comments on `#a`
  as well, or that ticket stays an orphan no file mentions.
- **Prove "already on `main`" with a command, not by reading the body for the word "fixed".**
  `git merge-base --is-ancestor <sha> origin/main` answers the sha you suspect, and
  `git log --oneline -S '<a phrase the fix's own comment carries>' -- <file>` finds the landing when there is
  no sha in hand. Then say whether a row *can* exist: `grep -n 'case "' tools/validation-harness/Program.cs`
  is the harness's verb inventory, so a check with no verb that starts the shell cannot grade the shell's
  behaviour — that is an instrument ticket, not a row to fudge.
- **Every ticket in the file gets its own comment when the brief lands**, each carrying *one* new fact the
  tree contributed (the landed sha and the guards it put where, the arithmetic that is wrong, the check that
  grades a different store, or the owner's ruling) and the pointer to the merged file. A *successor* brief claims
  its ticket in the same turn (`gh issue edit <n> --add-assignee @me`), while a batch written for the owner's
  **frontier stays unassigned** (an assignee takes a ticket off his frontier list) — the comment and the
  `Brief:` body line are still owed for every ticket of the batch. A batch brief that lands silently leaves four
  bodies still asserting premises the tree has left behind, and the next session reads the body first.

## Building the survey suite

- **Probe the CPU-visible contract through real bus cycles, not the chip's methods.** Build a real machine,
  stop its CPU on a tiny program, and issue every register/port/DMA access as the bus cycle the guest would
  make through the address decode and signal crossings. A probe that calls the chip's own register methods
  passes over the decode, alias, fault and handshake bugs the suite exists to find.
- **Generate fixtures from the document, keep the generator and the report separate.** Write one fixture per
  mechanism (including its image header/record wrapper) into a gitignored `fixtures/` directory; the probe
  reads a JSON manifest and returns JSON observations; a report step turns observations plus fixture metadata
  into rows with `PASS / ORACLE-DIFF / BUG / UNSUPPORTED` verdicts and a capability matrix. Generated output,
  fixtures and `bin/obj` stay ignored; the commit carries sources only.
- **Grade against the primary source, and record oracle disagreements.** Where both oracles differ from the
  datasheet, the row is `ORACLE-DIFF` with the primary citation — never copy an oracle's simplification to go
  green. Name the classes the image format cannot represent as `UNSUPPORTED`/deferred rather than faking them.
- **Group the rows into root-cause findings before tickets exist.** Findings `F1..Fn` with severity, row ids,
  source lines and oracle citations in the report are the ticket family map; a finding the report labels BUG
  may still be a recorded model choice (see the next section).

## The defect-fix batch after an oracle survey

A survey that ends with "write tickets for every case the model is wrong, then one handoff to fix them all"
produces a batch brief whose tickets are **root-cause families of suite rows**, not one ticket per row. The
suite has its own commit on a pushed branch when the owner says only "push the test suite" and `main` may
have moved since its base: the brief's header names that branch and commit, and §0 creates the fix worktree
from `origin/main` and **cherry-picks the suite commit** (prove the cherry-pick clean in a throwaway worktree
on `origin/main` before writing the block; if `Program.cs` or `validate.sh` collide, take upstream's file and
re-apply the suite's insertions). Base and land from `origin/main`, not the shared clone's `main`: a sibling's
unpushed merge can leave local `main` ahead of the remote while `origin/main` is the branch the brief names;
`git fetch origin` refreshes the remote-tracking ref (an explicit `git fetch origin main` writes only
`FETCH_HEAD`), and the handoff itself is committed in a separate worktree cut from `origin/main` and landed
with `git push origin HEAD:main` while the suite branch stays unmerged. The brief says the suite is not on
`main` yet and the cherry-pick is the first act, so a fix session cannot miss the table.

- **Rebase before pushing when the survey branch is still local.** Fetch `origin/main`, rebase the one-commit
  suite branch onto it, resolve only the `Program.cs` case/usage insertion and any `validate.sh` block, re-run
  the  baseline summary for the header (the counts can move when the tree moved), and still verify a clean
  `git cherry-pick` onto `origin/main` in a throwaway worktree before writing §0. File the root-cause tickets
  in the brief's fix order as the tracker's next contiguous numbers (read the highest issue before creating
  one); documented simplifications and `ours-right` rows are not tickets — they belong in the brief's
  "Do not change" list as `ok` rows plus `note`s. **Before filing, grep `design/` and the existing harness
  for a recorded model choice covering each finding:** a row your report labels `BUG` can still be a
  documented simplification (`design/*.md` calls it a model choice / recorded divergence / sustained /
  accepted, and an existing check asserts the law). Leave it out of the tickets and put it in "Do not
  change" with the design `file:line` and the check's rows; the owner's "fix all modelling errors" does not
  overturn a recorded choice, and a ticket that quietly reverses it breaks the existing check. **Count the
  non-ticket divergences explicitly in the final bar:** fixed rows plus `ORACLE-DIFF` plus the documented
  model-choice rows, naming which rows stay `BUG` as recorded divergences so a fix session never deletes or
  bends them to reach all-green.
- **An existing green check can encode the same wrong law or bypass the seam the suite probes.** Before
  writing tickets, grep the harness for old constants beside messages that name a different unit, and for
  tests that drive the data register directly instead of the real DMA/FDC signal path. Put each one in the
  ticket's existing-checks edit list; a direct-bench row can pass while the bus path fails, and a check whose
  message says milliseconds while its constant is ticks hides a unit error.
- **The suite's own detail strings are part of the law.** A check that prints its detail text on passing rows
  too keeps the pre-fix narrative ("ours stores …", "ours answers …") after the fix; rewrite every affected
  detail string and delete or rewrite the divergence `note` for each row that flips to agree, or the suite
  passes while still claiming the old bug. Keep notes only for documented simplifications and remaining
  oracle splits.
- **A defect that hangs the harness is a `note` first, its regression row later.** Do not stage a scenario
  that loops forever in the survey suite; record a named note with the root cause, file its ticket from the
  note, and add the regression row only in the fix commit — staging it before the fix makes the baseline
  un-runnable.
- **`ours` is a recorded model law, not a test to stay green.** Each row captured the model's pre-fix
  behaviour; a fix moves the affected `ours` cells and verdicts (`oracles-right`/`steem-right`/`open` →
  `agree` or a narrower named split) in the same commit as the code and its existing harness rows. State in
  the brief that the suite must finish **PASS** with zero FAIL and only documented splits left — never
  "make the suite red", never delete a row, never leave the old law asserting a path the fix moved. Both the
  suite's `ours` cells and every pre-existing check or design sentence that encoded the wrong law belong in
  the slice's edit list; a fix that changes only production code leaves the witness asserting the old bug.
- **Every ticket body carries the row ids, the two oracles' `file:line`, the model sites, the exact fix, and
  the existing checks/docs to update.** Group rows that share one mechanism (a select width and its
  latch/alias/reset; masks and address width; stopped counter and word-cycle decomposition; a page-decode
  window; byte-lane duplication and a mask; shift readback and busy writes; an empty-frame boundary) so the
  ticket is a session, not a row. Label each `bug`; send the API payload from a file rather than a heredoc.
- **The brief says what not to touch.** List the sustained `ours-right`/`hatari-right` rows with the primary
  source that supports the model, the oracle bugs not to copy, and the `open` splits whose value no source
  settles; otherwise a fix session flattens a memo-backed pulse or abort, or invents a high-lane value to
  make a split disappear. Keep the tickets' grouped rows out of those lists.
- **A batch's do-not-change list outranks a slice's sentence about the same register.** A slice's ask can read "reset clears the latch" while the same brief's do-not-change list says the latch has no reset pin and survives; the list, the ticket body and the silicon win — implement the surviving law, keep the reset-time rows as power-on state, and have the record name the contradicting sentence so the brief is corrected in place. Resolving the conflict by clearing the latch passes the slice's own row and breaks the batch's stated boundary.
- **A sibling's design landing that quotes your batch's baseline is stale the moment your batch lands.** A design-only ticket can land on `main` while your branch is in flight, carrying pre-fix readings your slices falsify (the baseline divergence count, a register's stored readback, a row's verdict). After rebasing, refresh those quoted readings and any ruling that assumed them in your own docs commit, leave the sibling's landing text and its stamp otherwise intact, and say in the record which of its sentences your landing moved.
- **Ticket bodies and their corrections are JSON payloads, not shell quoting.** Write each issue body as
  `{title, body, labels}` JSON in scratch, POST with `gh api ... --input`, and PATCH a correction with
  `{"body": ...}`; verify the returned number and body length. The brief's ticket table mirrors the tickets'
  root-cause order and dependency arrows exactly (a mask fix before the decode that reads the masked value),
  with each ticket's row count beside its title and the suite's baseline summary quoted verbatim.

## One file only — and what to do when a sibling filed the other half

A set of tickets split into one brief each is the two-authorities defect from the other side, and the owner
schedules from the file he asked for.

**A sibling may already have filed a single-ticket brief for one of the batch's tickets** — the session that
closed the blocker writes the successor's brief, routinely minutes before you write yours. Then the batch file
**absorbs it**: `git rm` the older file in the commit that adds yours, and have the header say which file it
replaces and on what evidence ("the deleted one planned the ticket as a one-line guard the readings below
half-falsify"). Two briefs on `main` is the two-authorities defect with the stale half on the owner's schedule;
a "superseded" note above an intact stale program is worse, because the next session reads the program and not
the note.

Read the older file before deleting it, and carry forward everything it got right (its traps, its instrument
descriptions, its reading list) — absorbing means the batch file is a superset, not a replacement written from
scratch. Where the older file's *claim* is falsified, the new file says so in one clause and the commit message
names it, so the owner can see which plan the readings overturned.

### When a sibling splits the batch mid-session

The batch file a session read at its start can be **split** while it works: a sibling lands a per-ticket brief
for one ticket (`the-st-<n>-<slug>.md`) and rewrites the batch file into another ticket's closing state that names
the per-ticket file as the whole program for the rest. Re-read the batch file at the tip before the first commit
and again before landing; when it names a per-ticket brief, read that file in full and check the implementation
against its fixed names — the option names and their grammar, the JSON object names, field order and null shapes,
the failure signal and exit code, and which check carries the witness (extend that check and its count; do not
add a sibling check the brief never named). A batch brief leaves those open where a per-ticket brief fixes
them, so code can run green and still be the wrong shape for the per-ticket file, and the rework is the whole
slice. Say in the record which file superseded the batch program and what it changed.

## The implementation-campaign brief — one parent, N children

A design review ends with "write it in a design document, create tickets to implement it, then write a single
handoff file to implement and test this new model". The brief is the campaign's program: one file for the parent
and every child, never one brief per child.

- **Cut the tickets before writing the brief, in two passes.** Create the parent, create each child referencing
  the parent (its opening line names the parent and the design section it implements, plus its own scope and
  its own Done when), then `gh issue edit` the parent to list the numbers the tracker returned — child numbers
  do not exist before creation and an invented ordinal collides with a sibling's filing. The parent names the
  children in order and the brief's table quotes that same order.
- **The header is an `order | ticket | touch | witness` table**, not a per-ticket state table: the order to
  take them in one worktree and branch (a commit per ticket, each ticket's Done when green before the next),
  the files or chip each touches, and the witness that closes it. The parent is closed last.
- **§0 stays the fresh-worktree block plus the baseline readings on the tip the campaign starts from**, with
  the expected trailing numbers as comments — including the rows the campaign is about quoted with their
  current `ours` and oracle cells, so the session measures movement rather than absence. **§1 carries the state
  the design replaces** (the constants, latches and buffers in the tree today) and repeats the design's own
  tree-vs-table deltas: the first commit corrects them, so the brief names them before the work starts.
- **"What must not move" is its own section** — the records and digest, the readback and latch invariants, the
  ownership boundaries (no host type across the machine seam), the mechanisms owned by other tickets — and the
  last section says how the campaign lands and reports: a commit per ticket, one docs commit, the gate once
  from the tip, the parent and children closed with the closing state, and comments on the design and deferral
  tickets the campaign supersedes.
- **Each child's witness appears once**, in the ticket's Done when, not duplicated in the brief with a second
  wording; the brief's table cell points at the ticket and the ticket holds the list.

## Briefs for a parallel frontier — one file per ticket, one landing

The other shape: the map carries several **unblocked** tickets the owner will run in parallel sessions, with
no request to merge them into one file. Write one brief per ticket, in one sitting, and land them together.

- **One throwaway worktree serves the whole batch.** Cut it off `origin/main`, build both configurations
  once, run the shared readings and each ticket's own, and quote the same readings in every brief (each
  header still names the sha they were taken on). Removing the worktree at the end clears the batch.
- **Put the brief's path in the ticket body.** Add `Brief: docs/handoffs/the-st-<n>-<slug>.md` under
  `Part of #<map>` on all of them in one scripted PATCH and read each body back — a session told to open
  the ticket finds the file without globbing. Leave the frontier batch unassigned (an assignee takes the
  ticket off the owner's frontier list; SKILL.md's `--add-assignee @me` claim is for a *successor* brief a
  session files as its next sitting, or for a ticket you are about to execute).
- **One branch, one docs PR, merged at once**: title `docs(#<map>): briefs for the parallel frontier —
  #a, #b, …`, body listing each file and the readings; merge through the REST payload, fast-forward the
  shared clone, delete the branch, `git worktree remove --force` the throwaway. Prove docs-only with the
  content-address hash (`git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum`) equal before and
  after.
- **A filing-day count the measurement refutes is corrected wherever it is printed.** Patch the ticket's
  title **and** body **and** the map's ticket-table row in the turn it is measured (paired replacement,
  then read all three back from the API) — a correction that reaches the ticket alone leaves the map
  quoting the old number to the next session. The brief quotes the measured value with the command that
  produced it, and says the filing-day count was corrected.
- **A §0 that needs a binary from another checkout builds it in its own throwaway worktree**: point
  `CLI=` at that worktree's Release binary, never at the shared clone.
- **A ticket outside the machine's own path passes by not moving it**: its brief's bar names the
  content-address hash unchanged or re-takes the cheap harness rows on the branch.
- **A brief written before its blockers land opens §0 with a precondition that detects them, not a
  hope.** The owner often asks for the briefs while a door's blocker is still in flight (a builder
  assigned to a sibling, a kit behind it). Write the program whole, then under the §0 readings put
  the checks that answer from the tree, not the tracker — the verb's name in the CLI's own
  `no verb given; expected …` list, and `git log --oneline origin/main --grep '#<blocker>'` — each
  with today's reading as a trailing comment, and the stop rule in words: if either is absent the
  ticket is still blocked — comment one line on the blocker naming the tickets that wait, take
  nothing, and never hand-draw the artefact the missing kit exists to generate. The header says the
  same conditionally ("still blocked by #a, which is blocked by #b") so the session knows before §0
  that starting at all depends on it.
- **A brief for the tool the other briefs wait on is sized by their demand tables, not by the ticket's
  one-paragraph scope.** When the ticket builds a vocabulary or instrument the consumer tickets will draw
  with (a figure kit behind four chapter rewrites), read the consumers' briefs' own §2 tables, tabulate
  `figure | kind it is | family`, and say plainly which shapes the precedent lacks — a block layout that
  draws a cycle where the precedent only chains stages, a record layout where it only draws spans — the
  precedent being `the-st`'s own book tools, `book/tools/draw-blocks.py` (`blocks`/`edges`/`layout`,
  `bands`, `figure`, a `GEOMETRY` cell per block, `figures/MANIFEST.json` provenance) and
  `draw-timing.py` (`grid`/`signals`, audits that are fatal, red/green fixtures under
  `book/tools/tests/`) — so the
  kit's layout set is sized by demand rather than invented, and each consumer's "take the kit's own
  layout" has something to point at. For the in-flight blocker's surface, read its brief and its live
  branch (`git log --oneline -1 origin/main..<branch>`, the `README.md` in its worktree) and quote it with
  the commit ("as its branch's README documents at `<sha>`"); the §0 precondition stays the landing check,
  answered from the tree (`$CLI 2>&1 | grep -c guide`, `git log --oneline origin/main --grep '#<blocker>'`).
- **The book and revival tickets live in the `the-st` tracker, not in the work repo's.**
  `gh api repos/<owner>/the-st-software/issues/<n>` answers 404 for a number that exists: the map, its
  chapters and the tooling tickets are issues on `the-st` even when the work lands in `the-st-software`.
  Read the ticket, its state and its comments from the repo its `Part of #<map>` points at, and read the
  work repo's `origin/main` separately (`git log --oneline -3`) — the two move independently, and a branch
  pushed by a sibling can put a ticket's artefact on `the-st-software` `main` while the ticket is still
  open and its builder source not landed at all.
- **Resolve the map's handle names to ticket numbers in the same PATCH that adds the `Brief:` line.**
  A body reading "Blocked by D1 and D3" is a pointer into the map's ticket table, not a fact a
  session can act on: replace it with the real numbers and their state (which landed, at which sha;
  which open, blocked by which) in the same scripted PATCH, and put the same sentence in the brief's
  header — a body still saying "blocked by D1" after the brief lands hides the one thing the
  session's first step depends on.
- **A figure brief reads the declarations' own comments against the chapter's prose.** When the
  ticket asks for a drawing over a data structure, the drawing is generated from the code and the
  declarations, so a prose sentence the declaration contradicts becomes visible: put the
  declaration's field and comment beside the chapter's sentence (a match window the prose calls
  "within 2" against `cmp 0; blt` / `cmp 2; bgt`; a word the prose calls "the length" against a
  declared `banner_first` that feeds six glyph writes). Name each discrepancy in the brief with the
  code's own comparison, and say which chapter's ticket owns the fix — the brief is where it is
  found cheapest and where two parallel sessions are told not to edit each other's chapter.
- **A shared landing above the header sha is re-read, not inherited.** When `origin/main` moves while
  the briefs are being written, diff the old sha against the tip first: a docs-only landing keeps
  the readings (write "sources unchanged above `<old>`"); a landing that touches sources means
  rebuilding the CLI in the new throwaway worktree and re-running every reading, because a
  `check-…` verb's counts and vocabulary are the binary's, not the header's. **With the work in a sibling
  repo** (a revival's guide and assets in `the-st-software`, a catalogue beside it) the header names **both**
  shas — the-st's and the sibling's `origin/main` — and the sibling's readings are taken in a worktree cut at
  its own `origin/main` (never the shared clone's working tree, which an hourly snapshot commit leaves behind
  or ahead); a move above the header sha on either side is then checked with
  `git -C <sibling> diff --stat <old> <new> -- <the ticket's path>`: an empty diff keeps those readings while
  the-st's are re-taken, a non-empty one means both move. The sibling's own worktree's guide-check script takes
  the guide directory as an argument, so its readings need no edit to the sibling's shared clone.

## A ticket already in flight, and "can I execute both in parallel?"

The owner asks for handoff files for a few tickets without saying which are already taken. Read the
live state before writing any of them:

- `git worktree list` in `the-st`, then `git log --oneline origin/main..<branch>` for any `<n>-…`
  worktree — a commit ahead of `main` is a session executing that ticket; `ps -eo pid,etime,args |
  grep 'validate\.sh'` names the worktree whose gate is running; the ticket's assignees and its last
  comment (`gh api …/issues/<n>/comments --jq '.[-1].body'`) confirm it; a fresh commit on the
  sibling repo's `origin/main` naming the ticket shows what it has already pushed.
- **An in-flight ticket gets no new brief and no edit while it runs.** Its brief is the program the
  session is executing, and its closing state and record follow from that sitting; a rewrite now
  lands under its docs rebase as a conflict. Report its state — worktree path, commit, gate, what is
  pushed — and write the brief for the ticket that has none. Never build or run a check beside the
  running gate: the build reds its G8.
- **Answer "can I execute both in parallel?" by the shared-file census, not by the map's
  dependency column.** Two tickets that add verbs or subcommands of one `analysis-cli` family, or
  that both touch `Cli.cs`'s usage list and exit rules, the verb's dispatch switch, the harness
  `Program.cs` case list, a `scripts/validate.sh` step, the design row, or one directory of the
  sibling repo, share those files: they are sequenced — a new subcommand cuts its branch after the
  verb family's merge, and its §0 step 0 greps `git log --oneline -4 origin/main` for that merge.
  Name the partner that is actually free from another subtree of the open list (a reverse-C residue
  ticket, not the next row of the same family), and say in one paragraph why the two collide.
- **A §0 the box forbids: mark the lines you did not run.** When a sibling's gate holds the host,
  run every §0 reading that does not build, and write in the brief one sentence naming the lines
  that were not run and why, attributing each inherited count to the commit or record that produced
  it; the sitting re-takes them at the start on the merged `main`.
- **A body with no `Brief:` line gets one added** above `## What to build` in the same PATCH
  (`gh api …/issues/<n> --jq .body > <file>`, patch the file, `gh api --method PATCH … -F
  body=@<file>`), then read the body back — a frontier ticket that has never carried a brief line
  is the ordinary state when the ticket predates the brief.
