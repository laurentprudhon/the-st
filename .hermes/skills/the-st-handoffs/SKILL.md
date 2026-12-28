---
name: the-st-handoffs
description: "Write the-st's session briefs and after-records."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, handoff, documentation, workflow]
    related_skills: [handoff, the-st-68000-core, the-st-perf-measurement, wayfinder]
---

# The `the-st` handoffs: the brief that starts a session, the record that ends it

**Depth, the landing:** `references/landing-the-branch.md` — from a green branch to a merged PR: the record's
accepted shape, commit messages written to a file and committed with `-F`, recovering a mangled commit chain, and
proving the bar (folds in Debug, G8 interleaved with the parent and its `loadavg`) on two trees.

**Depth:** `references/fold-blessing.md` — folds move: the quote-and-wait rule, bar files, shape gate.

**Depth, the range brief:** `references/range-brief-and-the-owners-ask.md` — per batch.

The repo keeps its session memory in `docs/handoffs/`: a **brief** for the ticket a session will execute
(`the-st-<n>-<slug>.md`) and, for a long session, an **after-record** of what it landed
(`the-st-<n>-after-<slug>.md`). A fresh session is told "execute the handoff" and follows the file as its
instructions, so a brief is a *program*, not a summary.

**Depth:** `references/brief-lifecycle.md` — a brief can be deleted and replaced by a new one mid-session (re-read
it at the tip before the first edit and before you report done, and answer the new file's asks one by one), and a
physical claim in a brief or a ticket comment is a hypothesis about *this guest's* command stream, refuted only by
its own trace.

## When to Use

- Opening a session on a `the-st` ticket: read the brief **as it stands on `origin/main`** (`git fetch -q origin`,
  not `origin main` (only `FETCH_HEAD` updates); then `git show origin/main:docs/handoffs/<file>`), not the
  copy or the worktree you cut from an older sha. A brief can be **replaced mid-sitting** by a sibling session (`the-st` runs several on one host): the new
  commit deletes the old file and adds one that absorbs it, so the file a session was pointed at can stop existing
  while it works. Re-read it before the first commit and again before the record; if it moved, say in the record which
  file was superseded and answer the present one — a sitting that executes the deleted file lands an answer to a
  question nobody is asking. If none exists, write one.
- Closing a session: revise the brief for the next ticket, or write the after-record.
- The owner asks "what is this ticket about" — answer in the brief's own framing (below), not by
  paraphrasing the ticket body.
- The owner asks what remains open, or what the next sitting should take — answer from the frontier
  file, the limitation register and the tickets' own last comments ("Answering what is left?" below),
  never from the issue list's order.

## The brief, in this order

1. **Header** — date and host, the sha the numbers were taken on (label it that way: the brief lands in the
   commit *after* it, so "`main` is <sha>" is false by the time it is read; verify with `git log --oneline -1`
   after a fetch), and which tickets are already in it.
2. **Next ticket** and the small alternative, and who picks between them.
3. **§0, the one thing first** — the copy-pasteable block: fresh `git worktree add -b <n>-<slug>` off
   `main`, the two corpus symlinks (`tests/680x0/mame` and `tests/680x0/full` are git-ignored),
   `scripts/fetch-m68000-microcode.sh` (the vendor tree is **fetched, not tracked**: a fresh worktree has
   none, and the comments checker, every `microcode-walk.py --op` and half of
   `scripts/decode-illegal-census.py` read it — the checker's own text, "run
   scripts/fetch-m68000-microcode.sh first", is the tell), `roms/` is tracked — never `cp -a /opt/data/the-st/roms/. roms/` over it (overwrites the tracked artifact),
   the env exports **inside the same command string as the run** (a new shell and a `background=true` call
   do not inherit a previous call's `export`, and the harness then fails with "You must install .NET"), the
   build, then the four quick readings **with their expected numbers as trailing comments**. **For a host, page
   or store ticket the readings are the checks' own summary lines**, quoted verbatim in a fenced block
   (`check-spool`, `check-host-loop`, `check-seam`, `check-drive-sound` and their one-line verdicts): they are
   what the session must see green before it changes anything, and a brief that prints a boot's numbers for a
   ticket whose path never boots is four minutes of reading that grades nothing. **When the
   ticket's branch already exists** — a resumed ticket, not a new one — the block replaces the `worktree add`
   line with `cd <worktree>` plus `git log --oneline -1` and the words *do not create a worktree*: a
   resumed brief that still says "create" makes the next session fork a second branch off `main` and lose
   the slices already landed.
4. **What the tree hands you** — the measured state the next session would otherwise spend an hour
   deriving: rows left in a table, sites still reading a field, how much of a mechanism is in place, and
   the one thing that is now green so a red one means "you broke it".
5. **The ticket's asks**, split into separable mechanisms, with the order to take them and the **witness
   for each** (corpus column, folds, golden, frame time).
6. **The bar to reproduce** — one line per witness, counts quoted, every figure naming its stamp and tree. **A
   ticket outside the machine's own path passes by *not* moving it**: when the work is a host, a tool or a document,
   the bar is the pair, the desktop frame and the corpus unchanged against the sha the header names, and that
   sentence belongs in the bar itself — a session that runs only its own new check has proved nothing about the
   tree it edited, and a host ticket that moves a fold has reached into the machine.
7. **Traps** — numbered, each a rule plus its mechanism, attached to the step it affects.
8. **Reading list** — issue numbers plus the specific section or file, never just the issue.

### The study brief — a ticket whose deliverable is answers

Some tickets are investigations before they are builds: a witness that does not witness, a row that is
red for a reason nobody has named. The same sections, with three changes.

- **§0 opens with the precondition that makes every number below valid** — one command or one assertion,
  phrased "run this first; if it fails, the numbers below are void". For a picture ticket that is
  `VideoBase == PeekLong(_v_bas_ad)`; for a bench ticket it is the bench's control run. A study brief
  whose figures rest on an unstated precondition sends the session to re-derive the bug you already found.
- **§2 states the bug as N ordered questions, not one sentence**, each able to invalidate the ones after
  it ("is the painted picture the screen?" before "why does the picture move?"), and §3 gives each
  question one phase with its instrument and its witness — a trace diff resolved through the `.sym`, a
  known-pattern row, a counter read at the door.
- **§3 closes with the landing order and the held ticket's conditions**, listed as things that must be
  true before it lands. A study's output is a decision the next session can take without you; "investigate the desktop" is not a brief.

**Defect brief** (a ticket naming a symptom, not the cause): `references/defect-brief.md` — §2 the
measurement with its window dated, §3 suspects with kill tests, §4 the instruments (the ROM's VBL queue,
make-disk's formula payload, EmuTOS as the oracle), §5 the missing row and the check that grades the
subject, §6 what the fix costs in pair terms.

**Ruling brief:** `references/ruling-brief.md`.

**Workbench brief:** `references/workbench-brief.md`.

### A brief for several tickets — one file, N doors

The owner asks for it in so many words ("write a single handoff file for `<a>` and `<b>`", then for four), and
the file is named `the-st-<first>-<last>-<slug>.md`: the slug names the **class** the tickets share (the doors
between page and machine, one machine seen twice), never the first ticket's own title.

One file only — a set of tickets split into one brief each is the two-authorities defect from the other side,
and the owner schedules from the file he asked for. The header's per-ticket table (`ticket | the door | the state
on <sha>`), the per-ticket §1 tables, the `A1…An` order by price, the "already on `main`" slice, the rule that
the measurement a brief deferred to another ticket is taken *before* the batch is written (its answer decides
whether the batch is one mechanism or three), and the absorption of a sibling's single-ticket brief —
**`references/batch-briefs.md`**.

**Campaign brief:** `references/campaign-brief.md`.

## Rules that keep a brief executable

- **A brief is a program; the skill that governs the ticket is the corrected copy of its traps.** When a
  brief's trap and that skill disagree, the skill wins: briefs are generated from the ticket and are
  confidently wrong about the tree (a "join" that is really a cell index, a member a later refactor
  renamed), while the skill carries the corrections later sessions paid for. **And a `skill_view` that came
  back `[SKILL_PRUNED]` was not read** — reload it before the first step, or the session holds only the
  brief's version of every rule and implements the wrong one with a clear conscience. Two loads, once each,
  cost less than one wrong trap.
- **Execute the brief the tip carries, not the copy the shared clone happens to hold.** The primary
  checkout's `main` lags the remote, and a brief is routinely rewritten at the tip — a measured spike
  inserted ahead of the landing, a decision gate, a second worktree — while the older file is still a
  complete, plausible program with nothing in it that reads as missing. **Reading `docs/handoffs/<file>`
  out of `/opt/data/the-st` is exactly the stale copy**: read `git show origin/main:docs/handoffs/<file>`
  (or the worktree's own copy, after the `worktree add`), and diff it against the shared clone's before
  the first step — the tell is a paragraph the older copy does not have (a sibling ticket's landing, a
  re-taken census, a reshaped §2). A one-part plan where the tip has two parts executes the work in the
  wrong order and in the wrong tree, and the rework is a whole session's.
- **The session's whole task is the brief; a side deliverable is a wrong answer.** A long derivation can
  pull the session sideways, and a file or feature the brief never names — however finished — is read by
  the owner as "you did not do the ticket". Every artefact lands in the worktree or `docs/handoffs/`; when
  a slice needs more thinking, it still lands as a slice, a record and the brief's revision, never as a
  parallel project. If one appears anyway, delete the artefact before you answer: offering a stray project
  as a bonus is the same wrong answer with extra words.
- **The vendor tree is fetched, not tracked, so a tree can be green and vendor-less.** Nothing in the gate
  reads `research/vendor`; the comments checker, every `scripts/microcode-walk.py` --op walk and half of
  `scripts/decode-illegal-census.py` do. Without it the census prints "listing: absent", a walk prints
  nothing and the checker refuses with *"run scripts/fetch-m68000-microcode.sh first"* — while the corpus,
  the folds and the gate stay green — and a worktree made before the vendor link was dropped loses the
  directory the moment a merge brings that deletion in. The repair is one command,
  `scripts/fetch-m68000-microcode.sh` (it fetches at its pin and checks `SHA256SUMS`): run it as §0's step
  in every fresh worktree, and again after any merge that touches the tree's top level. Briefs and records
  that quote a walk's states rest on that directory, so repair it before believing a transcription.
- **Re-take its numbers on the tip it names; never inherit them.** Revisions of a brief carry readings the
  previous tree produced (a census, a table's row count, "this row is red") — run the quick readings again
  and paste what they say, and say in the header that they were  re-taken. A row count especially: quote it from the check's own run (`dotnet $H check-x | grep -c '^   ok'`),
  never from the sibling brief that named the check — counts age in groups while nobody re-reads the line.
- **Run §0's block itself before you commit the brief, in a throwaway worktree.** The block is commands, not
  prose, so one of them is the likeliest thing in the file to be wrong: a verb's name, an argument's order, the
  door to a user-supplied image. That last one bites — `boot --tos <dump> --tos-anchors <map>` takes a dump the
  hash accept-list carries, while `boot --image <same file>` validates against the EmuTOS manifest and refuses
  it by name, and `probe-disk` reads bytes and accepts either. Execute the block end to end (worktree, the two
  symlinks, the vendor fetch, the ROM copy, the env exports inside the same command string, the build, every
  reading), then `git worktree remove --force` it **and its branch**: a §0 that dies at its fourth line costs the next session the
  setup hour the block exists to save, and it is the one defect the file's own prose cannot reveal.
- **Revise in place.** The repo file is the authority ("where the two disagree the repo file wins"), so a
  sentence the new tree falsifies is **edited or deleted**, never superseded by an appended addendum. A
  stale "row X is red" costs the next session a debugging detour. Replace a section's heading **and** its
  body in one patch: a heading-only edit that adds "LANDED" above leaves the falsified paragraph sitting
  under it, which is exactly the addendum the rule forbids — and the duplicated text reads as a second,
  contradicting instruction.
- **A brief rewritten with `write_file` must first be read in full with `read_file`.** The write guard
  refuses a file this session only saw as terminal output or through a paginated read (`offset`/`limit`)
  (`stale_write_blocked`), so a closing-state rewrite costs two round trips unless you load the whole file
  with `read_file` first; for a targeted change use `patch` instead. **The read must be of the path you write:**
  the guard keys on the path, so a read of the shared clone's copy or `git show origin/main:…` does not satisfy
  it for the worktree's file — read the worktree copy, or `patch` it (not a python heredoc).
- **Re-taking a brief is a verification pass, not a re-numbering.** Grep every `file:line`, constant,
  **member name** and table the file cites against the tree — a family of constants cited to a header that
  does not carry them, a number that moved one file, a row count quoted from an older check, a member the
  brief names that a later refactor renamed or deleted (a brief that says "the states that read `X`
  (`A`, `B`)" is complete-looking when `B` no longer exists, and the step then points at nothing; and the
  same list can be **short** — it is the readers its author could see, so re-derive the set with one grep over
  `src/` and `tools/` (a harness driver has a copy in `tools/`), because a brief that names two readers over a
  tree with four plans two thirds of the work, and the sites it missed are the ones that move records) — and check every scope sentence against
  the ticket body's own scope list. A brief written by a previous session can inherit a
  "measured cost" paragraph that assigns work ("the rows this ticket replaces") the ticket never claimed;
  correct it in the same edit, and say in the header what was re-taken and what was corrected, so the
  next session knows the file was read rather than copied. **Every path and section pointer it quotes is
  checked with `ls` or a heading grep:** the abbreviated `name.json(.frames.csv)` names a file that does
  not exist (`name.json.frames.csv` does, and a reader who looks for the abbreviation concludes the
  witness was never saved), and `§1.4` against a file whose headings have no §1.4 is a pointer to
  nothing — `grep -n '^## \|^### ' <file>` before quoting a section number.
- **A new brief is grepped against the tree too, and a design doc's promise is the likeliest stale line in
  it.** Re-taking a brief is the case above; *writing* one out of `design/` is the other, and the design
  docs drift harder because nothing grades them: a route entry reads "`X` is the constants ROM's atom,
  waiting for `B1`" over a tree where `X` was never landed, a todo table's row reads "none" beside a cell
  group that exists, an enumeration repeats a step its own bullet marks closed. `git grep -n '<member>'
  src/` every name and constant the doc gives before quoting it, and put the corrections in the brief's
  first step with their evidence — a brief that inherits the doc's promise sends the next session looking
  for a member that does not exist. **And a doc's rows age in groups, so a brief that names two stale rows
  is a sample, not a census:** the table is re-read only when a session touches it, while five tickets can
  land in the same mechanism in between, so grep every row's claimed mechanism and mark the landed ones the
  way the file already marks its closed rows ("closed by …: the member that exists"). When one of those
  edits touches a summary table, move its counts by exactly the rows that moved and say *whose pass* the
  surviving numbers are — such a summary is a claim-by-claim count that cannot be recomputed from the rows
  beneath it (its `claims checked` column counts claims, not cells), so recomputing it invents an audit the
  file's author never took, while a delta with a provenance note stays checkable.
- **A §0 whose command exits non-zero says so, and why.** A boot on another tube exits 1 because the
  rate rows grade it against the other machine's catalogue; a brief that prints the expected pair beside
  an unexplained non-zero exit sends the next session to debug a tree that is fine. Name the red rows,
  their numbers, and the sentence that they are inherited rather than this ticket's.
- **A brief for a half-landed ticket is rewritten as the program for the remainder, in the same session.**
  The landed slices move into §"what the tree hands you" with their commits; the asks section keeps only
  what is left, re-derived from the tree (a census of the sites still holding the old shape, the cell or
  helper each will take); and the sentences a slice falsified are deleted — the §0 that creates a worktree
  that exists, a "needs an `X`" whose `X` now exists, a row that was reworked. One file per ticket: do not
  leave a second `<ticket>-<other-slug>` brief beside it, because two briefs for one ticket is two
  authorities and the next session reads the stale one.
- **A brief whose ticket is done is rewritten as the closing state, and the next ticket named.** Neither
  delete it nor leave it as a program: the header says which sha the numbers were re-taken on, §1 becomes
  "what the tree hands you" with each mechanism and its re-derived census, §2 becomes only the residue that
  is *not* this ticket's with whose ticket each piece belongs to, and the next-ticket line says what the
  mechanism now answers for it (a downstream ticket that was waiting on a vocabulary the finished one built
  is unblocked by §1, and the brief says so). A session that lands the last slice and leaves "take §2.1
  next" behind hands the next session a program for work that no longer exists. **The same applies to a
  brief a *sibling* session filed for work you closed in the same window** — a residue's brief can reach
  `main` after the residue is already zero, and it reads as a complete, plausible program with nothing in
  it that looks stale. Rewrite it as the closing state (header sha, §1 as what the tree hands you, §2 as
  only the true residue); a "superseded" paragraph inserted at the top is exactly the appended addendum
  this file forbids, and it leaves the stale program intact underneath for the next reader. **And the closing session
  writes the successor's own brief** (`the-st-<next>-<slug>.md`), with its own `bullet | the tree today`
  table: the closing brief only *names* the next ticket, so leaving the file unwritten hands the loop to a
  session that must re-derive what this one already knew — **unless a sibling has already filed it while you
  worked.** **A campaign's own last sitting files no successor:** it closes the campaign ticket with the
  graded table and recites the follow-on tickets that own the residue instead of writing a next brief. A long ticket takes hours in which `origin/main` moves, and the newest handoff can be the
  successor's brief, written minutes after yours and naming a sha you have not fetched: run
  `ls -lt docs/handoffs/*.md | head` and `git log --oneline origin/main -3` before writing one, and name the
  file you found instead. **And look again immediately before you push, not only before you write:** a
  rejected push of a docs commit to `main` is usually that sibling's copy of the *same* file, not a
  credential or a rebase problem — `git fetch`, then
  `git ls-tree --name-only origin/main -- docs/handoffs/ | grep '<n>-'`, and when it is the same ticket (match by `<n>-`) drop it (`git reset --hard origin/main`) and name the authority file; a closed ticket gets no brief. **The assignee is not the signal either:** a sibling can file
  a successor's brief and start building without ever claiming the ticket, so an open, unassigned ticket
  whose brief is already on `main` is taken work — read the directory, not the tracker. **So make the claim
  part of filing one:** `gh issue edit <n> --add-assignee @me` in the same turn the brief lands. The
  assignee proves nothing about a ticket you did not file (a sibling builds unclaimed), but it is the one
  cheap signal that stops two sessions writing the same successor's brief. **And file the ticket before
  you write its number:** the next free issue number is not `last+1` when siblings file in parallel —
  `gh api --method POST repos/<owner>/<repo>/issues --input <payload>` returns the number in the same
  call, so write the brief (and every doc citing it) with the number it returned and name the file
  `the-st-<returned>-<slug>.md`; a brief drafted with a guessed number survives only as a rename sweep
  over every file that cites it. **Then PATCH the ticket's own `body` so the brief filename it names
  is the real file** — a body carrying a `<n>` placeholder or a drafting leftover (a sibling's
  number, a pre-filing slug) sends the next session to a path that does not exist; the brief on
  `main` is the authority for the filename, and the record notes the mismatch when one was found.
  A second slug for the same ticket is two authorities — the same defect as leaving
  a stale program behind, arriving from the other side. Pick the successor as "Answering what is left?"
  says: the gate on `origin/main` outranks the map's next row, and a comments-only ticket is the parallel
  alternative. **And read the successor's own state before naming it:** a next-ticket line can name a ticket
  a sibling executed and closed the same day, whose file is already a closing state — check
  `gh api repos/<owner>/<repo>/issues/<n> --jq .state` and the brief's first paragraph (`Executed and
  closed`, a merge sha) before writing the line, and when it was closed name the residue that survives
  instead. **Take the readings and the header sha in one act:** `origin/main` can move twice inside one
  session, and a docs-only PR above your tip leaves the sources identical while the sha goes stale —
  re-fetch before the commit; a code landing re-takes the readings (`references/brief-in-a-moving-tree.md`), a `docs/` delta does not.
- **Mark what moved, with its commit**, in the header and as "since <ticket>" where it applies.
- **A count derived from a directory glob goes stale the moment your ticket adds or removes a file
  there — patch the *sibling* brief in your own docs commit.** The comments checker prints the number of
  `src/TheST.Machine/Cpu/*.cs` files it read, so "0 in N files" is the directory's size, not the
  checker's verdict: when your landing adds a file (a block gets its own partial) or another's removes
  one (a dissolved file), re-run the check and edit that line in every brief that quotes it, saying
  which landing added and which removed one. A brief is a program another session executes, and a stale
  count in it is a step it will measure as its own change.
- **State the ticket in the campaign's own layers** — fidelity (the corpus), shape (ADR 0015: the code is
  the silicon's blocks), cost (frame time and the bench), guard (the one-command gate). That placement is
  what the owner means by "explain the ticket"; a paraphrase of its body is not an answer, and the layers
  tell the next session which witnesses apply.
- **Quote a gate stamp with the commit and the tree state.** The shape check stamps
  `(working tree dirty — the numbers are not a commit's)` when the tree is not committed: commit first,
  and never record a dirty tree's row as a commit's. Its fold row is the **blessed**
  pair (the script's own `--frames 1400` boot) and its constants are the authority for it — never quote a
  pair from memory, read `EXPECT_DIGEST`/`EXPECT_STREAM` on the tip; a brief's §"bar" may quote a
  `--frames 800` boot instead: same tree, both must be unmoved, but quoting one against the other reads
  as a moved fold — say which command produced each. Leave the tree untouched while the check runs too —
  the stamp is taken at the run's *start*, so a doc edit made during it (or a brief/record written in the
  same turn the gate was launched) reads as a dirty tree as well: draft the record and brief in scratch
  (`/opt/data/cache/scratch-<ticket>/`) while the gate runs and copy them into the worktree only after
  it exits. **And leave the box to it as well:** the
  session's own parent-worktree build and its Debug boots are what reds G8 — 7.43 ms against 6.83 ms for
  the same sources and the same `pops_per_frame`, which is what says the workload did not move and the host
  did. Run the gate when nothing of yours is running; when you could not, keep both series in the record
  with the sentence naming which run is the gate, and never quote the passing one alone.
  The order that keeps both properties is:
  commit the code, `git stash push -u -- docs/handoffs/`, run the gate on the clean code tree, pop the stash,
  fill the record's bar from the stamp, commit the docs. Stashing is cheaper than re-running the gate and
  leaves the record's stamp a commit's. **And read the pop after a rebase:** a stash taken before
  `git rebase origin/main` can pop *your older text over upstream's* in a table a sibling re-cut meanwhile —
  the pop reports no conflict because the hunks differ, and the file then contradicts the tip. Check
  `git diff --cached origin/main -- design/ docs/` before committing; when it reverts upstream, take the tip's
  file (`git checkout --ours <file>` mid-pop) and re-apply your hunk to the merged text. **Keep the gate's own stdout in a file you own as well** —
  `terminal(background=true, persist_on_release=true)` with `| tee /opt/data/cache/scratch/<ticket>-gate.log`
  — because the run outlives several turns, its session buffer is not a place a count can be read from a day
  later, and `runs/<stamp>/` is git-ignored and can be gone by the time the record is written; every `ok`,
  every `FAIL` and the stamp path then come out of that tee'd file, which survives both. **A stamp is a fact about the script that produced it:** editing
  `scripts/cpu-shape-check.sh` mid-ticket (a row added, a constant retuned, the interface verdict widened)
  retires every stamp taken before the edit, because each row is the script's — re-run once and quote the run
  that carries the change, and when an earlier stamp is kept say which run used which script (its interface
  row reads differently, e.g. without the checker the new row grades). **A bar the owner re-cuts is the same
  act, once:** the script's constant, the ruling written in the design doc's own row (`design/validation.md`'s
  G8 cell for the frame budget), and one re-run on the clean tree — and the record quotes the script's
  constant, not a rounded paraphrase of it. **A ruling can be in the design row and not yet in the harness:** the G8
  row reads its figure from `frame_budget_ms`, which `tools/validation-harness/BootCommand.cs` computes
  (a derived third of the frame until the owner's own bar replaced it), so a document carrying the new
  budget while the code still derives the old one reds the gate on a host reading — grep the constant the
  harness actually uses before treating a budget row as the owner's, and when they disagree the document is
  the ruling: spell the constant where it is read, then re-run once on the clean tree. **A stamp is the run's
  own name, never a template:** a record whose bar reads `runs/<STAMP>` or `runs/<stamp>` carries no gate at
  all — nobody can check it and the landing has no graded tree — so write the real directory
  (`runs/20261212T142601Z`) and its row counts, or write plainly that the row was not taken.
- **A red row that is environmental is named with its numbers, and does not license a merge.** Land on a
  branch, open the PR with the tables, and land it once the gate is green; when a row is red, hand back
  with both runs quoted — a red gate is exactly when he wants to read the diff. **A red row is the
  branch's only after it reproduces on the parent:** run the
  failing check alone in a detached worktree at the branch's base (`git worktree add --detach <dir>
  <parent-sha>`, one Debug build, one `check-<thing>`), and the same assertion with the same numbers means
  it is inherited — quote both runs, file the ticket, and do not fix a parent's defect inside a ticket whose
  commits and docs. The gates do not overlap: `scripts/cpu-shape-check.sh` green says nothing
  about `check-blitter`, so a ticket whose bar is `validate.sh` PASS is not done while that row is red.
  **And re-measure that red on the merge commit before the record keeps the word**: a row the parent shares
  can be turned *green* by the parent's own later bless — a golden re-cut for a change your base predates,
  so the branch reads the new chain and its base's file is the stale one — and a record that says "red at
  the base, the parent's fault" is then half right. Re-run the row on the merged tip, quote which tree each
  verdict came from, and rewrite the record's sentence in place; a red the merged tree does not have is the
  record's error, not the ticket's finding.
- **A ticket that was blocked by another shrinks by whatever the blocker landed.** Before sizing the
  session, walk the body's bullets one at a time against the tree — grep the mechanism each names (the
  counter's branch condition, the walk's accessor, the loop's call site) — and put the result in the brief's
  §"what the tree hands you" as a `bullet | the tree today` table. A five-bullet body whose blocker absorbed
  three of them is a one-mechanism ticket, and that table is the brief's most valuable line: a session that
  plans the five finds three already done and re-derives each one to be sure. The leftover wording usually
  needs a **ruling**, not code — say so and put the question in the brief rather than guessing which reading
  the ticket meant.
- **A brief's acceptance count can undercount the rows its own sections describe.** §3 names three rows and
  §4 asks for a fourth, while the count line says "13 `ok` to 16": the tree then prints 17. Land the rows
  the sections describe and record the discrepancy in the same docs commit — a session that deletes a row
  to hit the number has dropped an assertion, and one that hides the delta leaves the next session
  measuring a count it cannot reach. **The same file can also name two different *places* for one row** — a
  §2 that adds the rows to an existing check beside a §3/§2.6 that pins that check's count as unmoved. The
  **bar** wins: land the rows where the count bar allows (its own check, or a new one), keep the pinned
  count, and have the record name the reading taken and quote both sentences.
- **A brief's site count is a file reading, and its bulk can be comments.** A shape ticket that says "1 558
  sites" over a scripts file means 1 558 *references*: on `the-st` 736 of the 852 lines that carry `_au`
  are the microcode listing transcribed above the code, 116 are code and 19 statements write the cell
  (#208). Split a grep's hits into code lines and comment lines before sizing anything, and count twice —
  a pattern like `(?<![\w.])_au` misses `cpu._au = …` in the harness, and 17 against 19 is two different
  tickets.
- **A design doc's reading that a measurement contradicts is a defect, not a ruling to wait for.** Tell the
  two apart before parking a ticket: a *ruling* is his verdict on a question no source settles (a budget, a
  shape he chose, a difference he accepts), while a *reading* is one source being wrong about what the
  machine does. When a shipped guest's own output contradicts a sentence in `design/` and the candidate
  semantics have all been measured, the session's job is to fix the model, rewrite that sentence in place,
  and grade the reading with a row — parking the ticket on a question the measurement already answers reads
  to him as not doing the work, and the standing bar (fidelity) has decided it. Say which sentence moved and
  why; a one-line revert is all he needs if he disagrees, and the fix plus the corrected sentence plus the
  new row land as one commit so the tree never carries a model and a doc that contradict each other.
- **A doc's pointer to a ticket is a claim, and it goes stale silently.** `design/` names tickets as the
  owners of open questions ("the corner is `#N`'s", "the sweep lands there"), and nothing grades those
  names: the ticket closes or is superseded and the sentence survives, so a record, a commit message or a
  reply that repeats it sends the next session to a closed issue. Before quoting a pointer, run
  `gh api repos/<owner>/<repo>/issues/<n> --jq '.state, .title'` and read enough of the body to see it
  covers the mechanism — a closed ticket's own closing comment usually says where the question moved (here:
  into the limitation register, by the owner's ruling that a question only a board can settle lives in a
  document, not an issue). Then fix the pointer in place — the doc sentence *and* every dated blockquote
  that repeats it — and say in the record that the address moved. A pointer to a *row* of the register
  outlives a pointer to an issue, so prefer it.
- **A row that is a decision is his to write, and when he writes it the edit set is wider than one cell.**
  While the ruling is open: land the study and the corrections, write the record with both landing orders
  and their exact price, put the *complete* row's question in the PR body, and leave the row reading "the
  owner's ruling" — a verdict cell invented in his doc is a ruled choice he never made, which the repo's
  convention reserves for him. **When he answers**, the verdict is not one cell, and a session that edits
  one leaves the same fact contradicted in five places: the row's blocker; every other table naming the
  same mechanism (the latch table, the section table); the map's entry for the block that would have owned
  it — both the file map and the state table's row for the cell; the "what matters most" list, which a
  decided difference leaves, because a decision is not a work item (that is why the `PSW` row was never on
  it); the record's ruling section, quoting his words; and the brief's phases. **The difference stays a
  difference** — the cell says *accepted*, not *aligned* — so the design doc's summary counts do not move,
  and only the wording does. One docs commit; when the merge is conditional (a red gate row he read), say in
  the record that he read it and authorised it, so the red row is *kept*, not dropped as fixed.
- **A ticket's own counts are filing-day counts — and so are a previous record's.** Re-derive them on the
  current tip before sizing the work: a body that says "two missing links" can be three layers and an
  order of magnitude more errors, and a record that says "zero sites still write `_d[…]`" was 2 when the
  literal grep was run on the tip that closed the ticket. Quote the grep, not the earlier record. **A
  corpus failure count is a file tally:** the run prints one `FAIL` line per file with that file's own
  tally, so the per-family numbers come from `--file <name>` — `grep -c '^FAIL'` counts files, not records.
- **A brief's prose about the hardware is checkable, and the vendored decode wins.** A sentence like "the
  constants ROM holds 0, ±1, ±2, +4, +8" or "the ALU matrix is 15 × 5" is a claim about a dump the tree
  vendors: transcribe from `research/vendor/m68000/m68000gen.py`, which is the gate's own decode (its
  tables, the row PLA and the constant fields are indexed in `the-st-68000-core`'s
  `references/datapath-tables.md`). Where the brief and the dump disagree, follow the dump and say so in
  the commit, quoting the field and its bits — and never widen an enum or a name to make a brief's number
  true. **The same rule covers a brief's list of what a reference routine clears or defaults:** it is a
  reconstruction, and one word of it can be wrong (a boot state written "the stick off" over a routine that
  sets the *event* mode). Read the reference's own reset/default function, take its names, and say in the
  commit which word moved.
- **A brief's formula is checkable arithmetic, and its own illustration outranks it.** Recompute any rule
  a brief states as a formula against the number it prints beside it before writing the code: a zoom, a
  scale, a tick budget. When the two disagree the formula is the drafting error and the illustration plus
  the ticket's acceptance sentence are the intent — implement the reading they describe, and say in the
  record which reading landed and why. A formula followed blindly still passes its own row (the row was
  written from the formula). **A witness can bundle two mechanisms** — quote the reading your slice
  produces, name the residue that explains the gap, and do not chase the brief's figure.
- **A correction ticket names a claim, not a file — sweep every document that asserts it, and an ADR keeps
  its text.** A docs ticket that lists *n* statements in one file is a sample of a class: `git grep -n
  '<the phrase>'` over `docs/ design/ book/`, because the same sentence is usually in the operational docs
  beside the ADR — the chip's own `design/` section, a **gate row** in `design/validation.md` (a doc that has
  to stay true for the check to mean anything), and sometimes a paragraph contradicting its own table two
  lines above. Fix them in the same commit and name the ones found beside the ticket. **In an ADR a
  correction is a dated blockquote at the head of the file, right after the Status line, pointing at the
  table that carries the authority; the decision text below stays as written** — that is the house shape,
  and rewriting it erases the decision the file exists to record. The exception is the sentence the ticket
  calls a *shape* claim, which is restated in place (its section heading with it, when a count is the
  heading's whole content) and the block says that was the call. The block also names what did **not** move
  — "no count moves: the records, the rate, the idle total" — because the reader's first question is whether
  a rate, a record count or a gate figure changed, and a correction that leaves them alone is one sentence
  to verify instead of a page to hunt through. **And say which gate a docs change does not re-run:**
  `scripts/verify-book.sh` reads `book/`, not `docs/adr`, so an ADR correction has no gate to re-take —
  state that in the PR beside the `git show --stat` (Markdown only, zero `.cs`) instead of implying the
  gate was run or leaving the reader to wonder.
- **A brief's trap can be a hypothesis the tree refutes, and the record says so with the measurement.**
  A trap that reads "the flags have nothing to correct now, delete them" is a prediction about the
  model, not a finding: try the deletion, run the corpus *and the boot*, measure the class it moves,
  revert by path, re-count, and keep the bit — filing the residue as its own ticket. Executing a trap
  because the brief says so is how a green gate hides a behaviour change; the brief is a program for the
  work, not evidence about the machine.
- **A trap that names a member or a "join" is a claim about an API, and the collection behind it is what
  decides.** "`Scancode(position)` is the join" is the shape to distrust: read the callee's signature and
  the dictionary it looks up before writing the translation — a method that takes a matrix *cell* and a
  member keyed by *make code* look interchangeable in prose and are not, and the wrong one lands silently
  on another key. Prove the call with one row that reads the machine's own answer (the byte TOS's ring
  records for a typed character), not with the code compiling.
- **A brief's "the folds move, and that is the bless ask" is a prediction, measured before the ask is
  made.** A ticket whose code never reaches a wake, a record or a count — a read-only accessor on a chip,
  a projection, a page — leaves `run.digest`/`run.stream` at `EXPECT_DIGEST`/`EXPECT_STREAM`, and an ask
  built on the brief's forecast spends the owner's attention on a pair that did not move. Run the blessed
  command on the branch, quote the pair beside the constants (with `pops_per_frame` and the desktop frame),
  and when the two are equal write **no bless is owed** in the record; the brief's forecast is then
  corrected in the same docs commit rather than inherited by the next session. **The inverse forecast is the
  same prediction, and it is the likelier one to be wrong:** a brief that says a fix *cannot* move the pair
  ("that byte is guest-visible only through a read the boot does not take") is reasoning about the boot's
  *visible* behaviour, while the boot's own VBL hooks sample device registers continuously — measure it, and
  when it moved say so in the record with the work-counts beside the pair instead of landing a bless
  silently.
- **A state mismatch of exactly one word at a boundary is a stream-placement bug, and `--trace` names it.**
  A `pc` two low (or high) after a class's own close is one read short or long: run
  `cpu-tests --corpus mame --file <family> --trace <record-index>` and read the reference's transaction list
  beside the core's, because the missing read's address is the answer and a probe print inside the core may
  never reach the console under the harness's record loop. **A/B the suspicion where it stands:**
  `git stash push -u`, build, run the failing `--file`, `git stash pop` — one worktree, and the delta is
  the change, not the tree.
- **"Explain your design first" is a checkpoint, not a gate.** He asks for the design to steer, not to
  approve: answer his questions in order, each grounded in a file or a count, mark each call as a
  default he may overrule, and take the smallest reversible slice in the same session — unless he asked
  the questions first, then stop and wait (`references/range-brief-and-the-owners-ask.md`).
- **Before deleting a merged worktree, save its run stamps.** `runs/<stamp>/` is git-ignored and the tickets
  and PRs cite it by absolute path: copy the stamps into the main checkout's `runs/`, drop only the bulk
  files (`fold/run.stream`, `fold/run.digest` — their shas are in `fold.log`), then
  `git worktree remove --force`, and say in the PR where they moved.

## Landing: the gate, the blessing, the merge

- **Two traps void a graded run: editing the script while it runs, and trusting a clean merge.** Bash reads
  a script incrementally (a mid-run write kills it at a line you never touched), and a sibling's device
  landing can arrive textually clean while moving the machine *and* breaking another OS's boot. Both, with the repair, the other Release-row traps and the never-quiet box's G8 series: `references/gate-merge-traps.md`.

- **Build Release before running the gate.** `scripts/validate.sh` runs the Release apphost and never
  builds it: without `dotnet build TheST.sln -c Release` in the worktree two rows read *"the release
  build did not run"* and G8 then has no state — a red that looks like a machine verdict and is a
  missing binary. Build both configurations before the first run. **And a binary you did not build is stale
  even when it runs:** a freshly pulled tree still executes the previous build, so a check prints an older
  assertion count (`check-bus` read 17 `ok` where the tree's own build reads 24) — a row whose count
  disagrees with the record is the binary, not the tree. Build that clone before quoting it, and say which
  build a count came from when a brief has already quoted the old one. **And read the *harness project's*
  own build, not the solution's summary:** `dotnet build TheST.sln` prints a one-line summary while the
  `validation-harness` project fails with `error CS`, the checks then run the previous binary, and every row
  repeats the last tree's verdicts. The tell is a row whose numbers did not move at all after a change that
  must move them — grep the harness project's build for `error CS` before re-debugging the model. **Some checks exist only in Debug**,
  and the Release binary answers them with a sentence (`the check drives chips through the engine — Debug
  only`) rather than a row: quote which binary produced a count, and read that refusal as the check's
  design, never as a red row.
- **Give a gate its own `TMPDIR` when a sibling session may be running.** Several checks write fixtures under
  `Path.GetTempPath()`, and the loader's store is the one that bites: `check-loader` graded a sibling's
  half-written `.wpt`/`.stx` store and printed two FAILs that read exactly like a regression. Run the gate as
  `TMPDIR=/opt/data/cache/scratch-<ticket> bash scripts/validate.sh`; a red row that appears only while
  someone else is grading the same box is that race, not the branch. **`mkdir -p` that directory first, and
  read the build log's first lines before believing a red build:** a `TMPDIR` that does not exist makes
  MSBuild fail to create its node's temp directory, so both build rows print `Debug build failed` /
  `Release build failed` in `0.00 s` (`MSB4014` / `MSB4223`, "a node of the required type InProc could not
  be created") on a tree that compiles by hand — and the failure outlives the missing directory, because the
  build server still holds the old path: `dotnet build-server shutdown`, then re-run. Two twenty-minute gate
  runs can go by on that alone.
- **An instrument `boot` gains must compile in Release.** `DigestArtifacts`, the assertions and their
  text are `#if DEBUG`; a `boot` path that calls one (`DigestArtifacts.Sha256`) breaks the Release build
  with CS0103 and takes the gate's release row with it. Spell the hash inline instead.
- **A record-stream change moves the pair *and* the boot's wake chain — and there are two of them.**
  `check-scu-trace`'s `boot-scu-wakes` golden moves with any change to what the machine puts on the bus:
  record-shape changes keep the wake count, cycle-per-field changes move it too; quote both. **`check-mfp-trace`'s `boot-mfp-wakes` moves as well whenever the interrupt path is
  touched**: a blitter `INT` reaches the machine through `GPIP3`, so the counter's chain changes its hash
  while its wake count stays *exactly* the same (130 004 before and after), which is why a bless that
  re-cuts only the SCU chain reads green by eye and reds the gate on the other row. Re-bless both
  (`check-scu-trace --re-bless`, `check-mfp-trace --re-bless`), quote both summaries in the bless commit,
  and let the gate — not the eye — say the blessing is complete. **And fetch before you bless:** a sibling can
  re-cut the same golden while your branch is in flight, and then your bless commit is already applied — the
  rebase drops it (`warning: skipped previously applied commit`) and the tip's file is the authority. Run
  `git fetch` and `git log --oneline origin/main -- tests/golden/<file>` first; when the tip's rungs equal
  yours, drop the commit and say in the record that the bless was already landed, instead of claiming one.  The **scripted** leg moves with an answer change, not a fetch address: re-bless it with
  `--scripted-only --re-bless` (`references/fold-blessing.md`).
- **A pair is blessed by the owner's word, never by the branch that moved it.** Ask with both trees'
  boots and the gate's stamp; after the merge, set `EXPECT_DIGEST`/`EXPECT_STREAM` in
  `scripts/cpu-shape-check.sh` in a `bless(#…)` commit that writes the cause and every unchanged count
  into the script's own comment block, and prove the constants on the merged tree with a fresh
  `boot --frames 1400` (`EXPECT_DESKTOP` does not move). The PR that moves the pair never touches them.
  **The folds are per tube, and a machine-side change moves both pairs.** The script carries
  `EXPECT_MONO_DIGEST`/`EXPECT_MONO_STREAM` beside the colour pair, and a device answer the guest reads in
  the colour boot is read in the mono boot too (`boot --frames 1400 --monitor mono`), so a "bless the pair"
  that cuts two constants leaves the shape check red on a row the owner never saw. Measure the parent's mono
  boot in the parent worktree, quote both tubes' work-counts in the same paragraph (identical instructions
  and bus cycles beside a moved pair is one finding measured twice, not two), and cut all four + the trace
  golden in one `bless(#…)` commit. A mono boot also reds G5/G6 against the colour catalogue, on both trees:
  say that is inherited rather than the change, and run the worktree's own already-built harness rather than
  a guessed per-project build path, which fails while the binary answers.
  **Ask for the word in the same turn the PR opens, with the four numbers, and read silence as no** — an
  unanswered question is not a bless: leave the PR open, name the bless as the one thing blocking it, and
  never merge on silence.
  **Re-take the constants after the final rebase, and measure `origin/main` the same day:** a sibling's
  CPU landing between your measurement and your push either moves the fold or does not, and only the
  parent's own boot on the same host says which — when it re-reads the blessed constants, your paragraph
  can state "the movement is this landing's alone", which is the sentence the owner is blessing.
- **A moved pair with the work-counts unmoved is a reorder, and the batch tally is its fingerprint.**
  A bless ask quotes `pops a frame`, the desktop frame, the pair *and* `batches`: identical pops and
  desktop with a moved digest/stream and a small **negative** batch delta (one to twenty) is the record
  stream seeing two events land in one delivery instant — the change moved an access *inside* the
  instruction, not the guest's work — and that sentence is what makes the ask decidable. **The other shape is
  a digest that moved with the stream unmoved:** a guest-invisible movement (a state restarted at the edge, a
  byte offered to a part that drops it, a counter) leaves `run.stream`, the desktop frame and `pops a frame`
  identical and moves only `run.digest` — quote those three beside it and ask for the digest alone. **A third
  shape is a device's *answer*, and it is the one a corrected register produces:** the pair moves while
  `pops a frame`, `batches` and the disk-command count are identical to the digit, because the guest samples
  a level every frame or every eighth VBL (`flopvbl`'s status read is the type case) and its value lands in
  the record stream while the instruction sequence is untouched. Quote those three beside the pair and name
  the register and the bit; that is a corrected reading and the bless is the owner's, whereas a stream that
  moved with any work count moved is a guest behaviour change and is never blessed as bookkeeping. **A landing is a number about
  one tree, and the merge is public the moment it returns:** `git fetch` and run
  `git log --oneline origin/main -3` immediately before the merge call — for any landing, not only a bless —
  because an inbound range that landed since the gate makes the merged tree a third machine (a machine-side
  fix landing mid-flight is the ordinary case). When one did land, re-grade the merged tip against the
  inbound tip with the same command in two detached worktrees (`boot --frames 1400` on each: the folds alone
  are the proof) and post its pair as a follow-up comment instead of assuming the blessing stood; the pair
  reading identical across the merge is the sentence that says the two landings do not interact.
- **A ticket whose fix is someone else's revert is one command, checked before it is believed.** When the
  body says "re-apply the conversion, which was reverted because its bar moved", the diff is the reverse
  of that revert: `git revert -n <sha>` in the worktree, then `git status --short` and
  `git diff --cached --stat` — it must apply cleanly and touch the files the body names (one scripts
  file, not a tree). A conflict there is a landed neighbour having rewritten the same block, not a stale
  ticket. Commit it as the ticket's own slice carrying the body's why, and take the bar's readings
  **fresh**: the ticket's own table was measured on its predecessor's tree, so its pair and its counts are
  filing-day numbers and the ask is made with today's.
- **A green brief ends with the PR merged, not parked.** The owner's default is that the session lands:
  push the branch, open the PR with the graded table, merge it as a `Merge #<ticket>: …` commit, and close
  the ticket with that table in the same session — hand back the link and what is next, never the sentence
  that the merge is his, which makes him repeat the instruction. The merge waits only on a condition he
  can act on: a red gate row, a pair that needs a bless, an explicit hold, or a proof the session has not
  taken yet — name which, and leave the payload ready.
- **A brief's PR body must not spell a closing keyword over a ticket still to execute.** GitHub reads `close #N` / `closes #N` anywhere in a PR body or merge message and closes the issues on the merge: a brief's PR that said "the sweep closes #549" and "close #577 then #549" auto-closed both the sweep ticket and the map at merge (`d7ff4b4a`), and both had to be reopened within the minute. Write the sentence without the keyword ("the sweep runs before the map is closed") and check the body with `grep -inE '\b(clos|fix|resolv)'` before merging a docs PR — and when an issue was closed this way, reopen it with a one-line note naming the merge that did it.
- **A docs-only landing is proved, not asserted: the source tree is a content address.** A path filter is a
  weak proof (`git diff --name-only <base>..<tip> -- '*.cs' '*.csproj' '*.sln' src tools tests` returning
  nothing only says the filter matched nothing, and it cannot see a re-typed file). The strong one is
  `git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` taken before the docs commit and after
  it — **the tree-ish is required and it comes before the `--`**: omit it and git reads `src` as a revision
  (`fatal: Not a valid object name src`) while the pipe prints a hash anyway, `e3b0c442…`, which is the
  empty input's — the comparison then "differs" and proves nothing. The same hash on both sides means the
  compiled sources are byte-identical to the graded commit, it survives the merge
  (`ls-tree` the landed tip too, and the shared clone's `HEAD`), and it answers the owner's actual question
  — "make sure once again that you don't impact the code" — in one line. Pair it with the cheap rows
  re-taken on the ruling tip (`cpu-tests`, `decode-golden`, `check-bus`, the comments checker), quote both
  in the commit message and the merge body, and put the hash in the close comment beside the graded sha:
  the hash says the sources did not move, the rows say the tree still passes.
- **A fact that lives only in a check's comment belongs in the data, and the row that grades it is
  two-sided.** For a data file with a generator (`research/<x>.json` + `scripts/derive-<x>.py` + a
  harness check), a class of exception recorded as a hard-coded count inside the check survives no
  regeneration and carries no reason: put the rows in the generated file (an array per record plus one
  note that states why they are kept), parse them in the model, and have the check assert **derived set ==
  recorded set** *and* a pinned count — a fix that removes a row then fails the count on purpose, and a
  file that forgot one fails the equality. Prove the row can fail before quoting it: delete one recorded
  row from the file, run the check, restore it, and keep both verdicts in the record. A check that cannot
  go red for its own subject is a comment with a green light.
- **A generator and the check that grades its artefact, written in one sitting, share their mistakes.**
  When the fixture writer and the parser are the same session's, a wrong constant in the writer is matched
  by the same wrong constant in the parser: a guest that wrote a device register one address byte off, and
  a check whose pattern matched that wrong byte, agreed perfectly and graded green over a program that
  touched nothing. Two defences, both cheap: derive the parser's pattern from the *writer's own constants*
  where the language allows it, and always keep one row that reads **a counter the machine kept** — a
  transfer count, a read count, a frame number — because zero there is the only signal that the writes
  never landed, and the parse rows structurally cannot see it. When a row goes green on the first run, ask
  which counter would be zero if the artefact were a no-op. **An ambiguous parse is matched by itself in the
  check:** a count read as hex without a prefix (`10` → `16`) passes the check that shares the parser, so the
  build stays green while the rendered picture prints the wrong number — let only the prefix select hex, and
  read one rendered number back against its source row by eye.
- **Docs are written and committed in a worktree, never in the shared clone.** `/opt/data/the-st` is where
  siblings commit: its `HEAD` can move twice inside one session (two merges, one of them docs-only), and a
  handoff edit left uncommitted there is one `git add -A` away from riding into someone else's commit. Edit
  in a `<n>-briefs` worktree off `origin/main`; when the edit already exists in the shared clone, copy the
  files out, `git checkout -- docs/` and delete the untracked ones there, then commit in the worktree.
- **Merge as a merge commit**: titled `Merge #<ticket>: <the ticket's own title>`, its body quoting the
  blessed pair, `batches`, the desktop frame and the gate stamp — **through the
  API, with the title and body in one JSON payload**: `write_file`
  `{"merge_method":"merge","commit_title":"Merge #<ticket>: …","commit_message":"…"}`, then
  `gh api --method PUT repos/<owner>/<repo>/pulls/<n>/merge --input <file> --jq '{merged,sha}'`, which prints
  the merge sha in the same call. `gh pr edit --body-file` goes through GraphQL and fails on the
  clone-derived token (`could not resolve to a Repository`); the REST form
  `gh api --method PATCH repos/<owner>/<repo>/pulls/<n> -F body=@<file>` edits the body with that same token,
  so keep the PR description as a file in scratch and PATCH it whenever the record changes. Do those remote
  writes while the user's turn is live: a turn started by a background completion can be refused a write to
  the remote, and the PR then keeps a number the record has already corrected. **Which calls are refused varies:**
  one unattended turn let `git push` and `gh pr create` through, refusing only `gh pr merge`; another refused
  every push — force-with-lease and `HEAD:main` alike. When a call is refused, never retry by another route:
  keep the comment in a scratch file, hand back the exact commands, and say the push waits for his next
  (present) turn, where it is admitted. Never report the ticket as landed while a refused call is pending. **A refused call aborts the whole command string**, so a `gh api --method PATCH` chained
  with `&&` takes the local `git commit` and `git push` behind it down as well: put the local steps in their
  own call, and re-issue them after the refusal instead of reading the empty output as "nothing to commit". Keep the payload in scratch (`{title, head, base, body}.json`) for the same reason.
  Issue comments take the same route — `gh issue comment <n> -F <file>`: a body composed as a shell heredoc
  is the one the command guard refuses mid-turn, and the one you cannot re-read afterwards. `gh issue
  comment` takes no `--jq` flag — the flag is refused and the comment is never posted; read it back with
  `gh api repos/<owner>/<repo>/issues/<n>/comments --jq '.[-1]'`. **From scratch, pass `-R <owner>/<repo>` to
  `gh`:** it cannot resolve the repo from a scratch cwd (`failed to run git: not a git repository`) even with
  `GH_TOKEN` set, and the comment is never posted. **A PR body carrying `Closes #<n>` closes
  the ticket the instant the merge returns**, so the issue is already closed before the close call: that is
  the keyword working, not an error — post the close comment after the merge (a closed issue still takes
  comments) and verify it landed.
- **When the owner says merge, the landing is three acts in one session: the merge, the branch pushed at the
  same sha, the ticket closed with the graded table.** `git push <merge-sha>:main` is a fast-forward (the
  merge's first parent is the old tip) — but only if nothing landed since the gate ran. **When an inbound
  range has landed, make the merge in the ticket worktree before anything is public**: `git fetch`,
  `git merge --no-ff origin/main` — **message from a file (`-F <file>`), never a heredoc**: `-F - <<'MSG'
  origin/main` swallows the ref into the redirection, git exits 0 with nothing merged, and the tree looks
  resolved because the conflict never happened. `git log --oneline -1` right after must print a merge
  commit whose subject you wrote; then build the merged tree, run the *same* command
  on it and on the inbound tip alone — `boot --frames 800` on both, byte-identical pairs and the same
  desktop frame; the corpus on both; the folds on the merged one — and only then `git push HEAD:main` and
  `git push HEAD:<ticket-branch>`. A `git diff <graded-sha> HEAD -- src/ tools/ tests/` cannot be empty once
  the inbound range is real (the merge brings its files in), so the two boots are the proof, not the diff;
  what must hold is that the only files differing from the graded tree are the inbound ticket's own. Push the ticket branch to that same sha as well: a branch left
  at its pre-merge tip hands a reader two heads for one landing. A push's destination is a branch name, not a
  range: `git push origin HEAD:main`, never `git push origin <sha>..HEAD:main`, which git refuses as a src
  refspec that does not match. The close comment carries the merge sha,
  the row table, and the sentence that says **which tree was graded**. Close rather than leave it for later:
  an open ticket whose `Done` is met invites a second session to execute its brief a second time, and
  reopening is one click. **A PR whose head has landed on `main` already reads MERGED** — the push to `main`
  *is* the merge, so do not merge it a second time through the PR; `gh pr close` takes `--comment <text>`,
  not `--comment-file`, and closing a merged PR is a no-op. Read the state back
  (`gh pr view <n> --json state`) instead of assuming the close worked.
- **An inbound docs-only commit merges into the branch; it never rebases the branch.** When `origin/main`
  moves after the gate with `docs/`-only commits (a sibling's briefs), `git merge --no-ff origin/main -F
  <msgfile>` keeps the graded commit in history, so the gate stamp still names a commit that exists and
  its tree is still the graded one; a `git rebase origin/main` rewrites every sha above it and retires the
  stamp. Quote the inbound's paths and the sentence "sources unchanged above <base>", and take the
  docs-only proof hash on the merge's tree.
- **A merge into `main` can bring a re-cut gate, so re-take the successor's numbers on the merge commit.**
  A sibling's landed ruling can red the blessed corpus column (a correction's residue, a gate re-cut by
  rule) while every fold and pair stays unmoved — the boot is not the witness for a state-only ruling. The
  successor brief's header quotes the merge commit's own counts and names the residue the next session
  lands, or it hands over a tree whose gate the next session measures as its own regression.
- **Prove the merge behaviour-neutral against the tree you merge *into*, with the same command on both.** Two
  live sides merge textually clean and still interact, so the branches' own blessed pairs prove nothing: the
  reading is a boot of the merged tree beside a boot of the inbound tip (the `main` you are merging onto,
  which is not the branch's base) run with the **same** `--frames`. A `--frames 800` pair differs from the
  gate's `--frames 1400` pair, so a merged digest that does not equal `EXPECT_DIGEST` is *not* a moved fold
  until the same command has been run on the inbound tip alone — comparing across frame counts manufactures a
  semantic conflict that is not there, and the temptation to report one is strongest exactly when the merge
  was clean and the CPU work is supposed to be behaviour-neutral. The merge commit quotes it: "`boot
  --frames 800` byte-identical to `<inbound sha>` alone, `<pair>`, desktop `<n>`".
- **Two tickets that landed in the same window conflict exactly where things are shared, and one of them
  conflicts silently.** A harness check's header row list and the register's summary cell are the files two
  sibling receivers both edit, so the merge stops there: keep **both** sides — union the row list, name both
  tickets in the census cell and in the state column — and let the check's own printed count be the proof the
  union is green. Picking one side deletes a landed row and the check still passes, because its header is a
  comment. The silent half is the residue: two tickets that each wrote "the next sitting is the other one"
  merge **clean**, and the file then claims a cycle with no head, because git compares text and not meaning.
  After any merge that brings a sibling, re-read every shared file that names the next sitting or the residue
  (the residue's own brief, the register's state cell, the map's next row, the "what is left" paragraph) and
  rewrite each sentence to the state after both landings; a merge with no conflict markers is not a merge
  with no contradiction, and the contradiction reads as a complete, current program to the next session.
- **Siblings rebuilding one generated page and its line-count READMEs race on those files.** Each sibling landing turns the PR `dirty`: rebase, recount the README lines from the source, rebuild the page with the builder (a clean auto-merge of a generated page can be stale; the rebuild's sha256 is the proof), re-take the witnesses, amend, force-push and merge at once — re-fetching `origin/main` first. The page's sidebar count (titled chapters) and the READMEs' shell count (all markdown) differ. A sibling docs commit landing mid-record makes the header sha and residue stale: re-take on the new tip in a follow-up docs commit.
- **After the merge, prove your own files are still in the tree.** A landing that rebases onto an older
  `main` and stages by directory (`git add src/ tools/`) records that tree's older files as *edits*, so it
  **deletes** whatever a neighbouring landed ticket added — the check file, its `validate.sh` step, its
  `Program.cs` `case`, its lines in a shared method — under a commit whose message describes none of that.
  So land, then `git diff --stat <your-last-sha>..<landed-tip> -- <the paths your ticket owns>`: empty is
  the proof, and a non-empty output is a peer's deletion. The restore is a commit, not a rewrite, and its
  content must be byte-identical to yours (`git diff <your-sha> -- <path>` empty); re-run the cheap rows on
  the restored tip afterwards, because the row that proves it is the one that went missing.
- **The shape check grades four verdicts and one of them reads the host.** `scripts/cpu-shape-check.sh
  <parent>` runs the corpus (317 500 both columns), the folds against `EXPECT_*`, G8 and the interface.
  Its G8 row carries an *absolute* budget beside the delta: when the parent itself reads at the budget,
  quote both sides and say it is a host reading — do not call it a regression while `pops a frame` and
  the folds are unmoved. **And the `validate.sh` G8 row is one Release boot, so a second reading costs
  four minutes rather than the gate's twenty:** run that boot alone on a quiet host (`uptime` under about
  1) and keep *both* series — each with its `loadavg`, and with `pops_per_frame` identical between them,
  which is what says the workload did not change under the number. Quote the pair as two readings of one
  workload, never as the red one quietly replaced. **The two sub-rows fail independently and the
  script's exit code only says "G8":** a delta inside `parent + 0.3 ms` with a red absolute (both trees
  over the budget) is a FAIL whose text must name which sub-row red, quote the *parent's* own absolute and
  a sibling session's harness if `ps -eo pcpu,args | head` caught one (its command line carries the other
  worktree's `runs/<stamp>` path or its own `--out /opt/data/cache/scratch-<ticket>/…` scratch path,
  which is how you name the sibling), and then not be read as a licence
  to merge either. **The cheapest proof that such a red is the host's is the parent *alone*, not the
  child:** one Release worktree at the branch's base, one `boot --frames <G8_FRAMES>` on a quiet box —
  when the unchanged parent reads over the budget with no child in the comparison, no re-run of the gate
  can say anything about the change, and quoting that single number is stronger than two series of a
  contended run. **The script builds the parent tree with the child's harness** (`parent harness: the
  child's, so both sides of G8 are one instrument`), so a change on the harness side cannot produce a
  window mismatch — both sides run the new window. **And when that copied harness does not compile
  against the parent's machine** — a landing that *adds* a harness source file naming a namespace the
  parent lacks — the fallback that is meant to restore the parent's own harness must `git clean -fdq`
  the directory, not only `git checkout --` it: `checkout` restores the tracked files and leaves the
  copied new one untracked in place, so the fallback dies on the same compile error and G8 reads
  *"no Release binary — the build failed, so there is no number to trust"*, which is a script defect
  being quoted as a verdict. Prove the repair in the parent worktree itself: copy the harness, build
  (it fails), clean, build (it passes). Read that line before writing that a G8 red is "the
  desktop window differs": the reason a row is red is a claim about the script, and the script's own
  deciding line is what gets quoted.
- **Fast-forwarding the shared clone can abort on a tracked path the tree has replaced.** When a push
  deletes a tracked path (a stray symlink removed, a file that became a directory), `git merge --ff-only
  origin/main` in `/opt/data/the-st` prints `Aborting` with the deletion pending, because the working tree
  holds an untracked directory where the commit wants the old file gone. Stage the removal in that clone's
  own index first (`git rm --cached <path>`), then re-run the fast-forward; until you do, `git status`
  shows the path as ` D` and the clone sits behind the remote while looking clean-ish.
- **At the 0.3 ms bar one run is not a verdict — the same commit can flip sign.** Two quiet runs of a
  single commit read **+0.33 (FAIL)** and **−0.09 (PASS)** minutes apart, and the six pairs pooled to
  **+0.08 ms**. So quote the *series*, every pair of every run beside the median, and read a sign flip as
  "under this instrument's floor" rather than as a win or a regression. **Alternate the two trees run by run** — branch, parent, branch,
  parent — instead of running one tree three times: a pair cancels the drift between adjacent runs, and a
  delta whose sign is the same in every pair is the change even when each pair's own magnitude sits inside
  the floor. The floor is a *sign* rule, not a
  size rule: a delta of ~1 ms with the same sign in all three pairs is the change, not the host (a wrapper
  per instruction read +1.18 / +1.23 / +2.09 ms), and a sibling session holding a core inflates both sides
  but does not manufacture a consistent direction. A re-run is evidence when the
  owner asked for it or when a named consumer was sampled during the red row (`ps -eo pcpu,args` plus
  `loadavg`); re-rolling until green is not. A marginal row is a question for the owner, not a verdict to
  file.
- **A ruling that overrides a row is written beside the row.** When the owner keeps a form whose G8 row
  reds — the die's two-pass long is the type case — the after-record carries the failing runs, the pooled
  number and his ruling in one paragraph, and the brief says not to re-derive it. Otherwise the next
  session reads a red row as a bug and "fixes" the shape he chose, which is the one thing a record exists
  to prevent.

## The after-record, in this order

- commits by slice, each with the words it was allowed and what moved;
- each witness before/after in one table, and the one that was the ticket's sharpest proof, said so; **a
  `before` the session did not measure is left empty** — never filled from a run whose tree moved while it ran
  (kill the process group, `pgrep` until it is gone, and delete a void stamp's gate artefacts, keeping only
  what was produced after the tree settled). **A `pkill -f <pattern>` whose pattern appears in its own command line kills the shell running it** — bracket one character (`pkill -f 'dump-[w]ork'`) and check `pgrep -af` again before believing the process is gone. The same trap is a **wait loop that never exits**: `while pgrep -f "<x>" >/dev/null; do sleep 10; done` matches the shell that runs it, so it loops until the tool call times out, and a later `pkill -f "<x>"` in the same command terminates that shell mid-call (a bare SIGTERM with no output). Match the process name (`pgrep -x dotnet`) or a bracketed pattern, and stop tracked jobs with the process tool rather than by pattern;
- **`scripts/validate.sh` is not the fold gate, and a brief that names it as "the gate" leaves the folds unmeasured.** The rows, G1/G2, G5/G6/G9 and G8 live in `validate.sh`; the folds (`EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP`), the corpus and the interface row live in `scripts/cpu-shape-check.sh`, which a ticket's brief often does not name. A *machine* ticket's blast radius is visible in neither alone: a corrected device answer moves `check-<bus>-trace`'s chain in `validate.sh` (the chain records what the machine answers, not only which chip woke — wake counts can be identical to the digit while the hash moves) and the folds in the shape check, while `pops_per_frame`, `batches` and `disk_commands` stay put. So run both, quote each in its own line, and treat "same work-counts, moved pair and moved chain" as one finding — a corrected reading awaiting the owner's bless — not as two.
- **A brief's forecast that a fix "may move nothing" is a hypothesis, and `flopvbl` is the counter-example.** A model field reads as unobservable ("no guest takes that read") until the ROM's own VBL hook is read: an FDC status bit sampled every eighth VBL is enough to move the folds and a trace chain while the guest's instruction count does not move at all.

- **Run a gate alone on a clean tree:** check `ps -eo pid,etime,pcpu,args | grep -E 'validation-harness|validate\.sh|cpu-shape'`, run `dotnet build-server shutdown` (a parallel build inflates G8 by ~0.5–0.8 ms), wait a sibling's gate out — a read beside it is void (`references/gate-merge-traps.md` §9). Before grading, delete bulk runs: `find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete` — each boot writes ~100 MB; disk full aborts G9/G2/G8 (exit 134, `Failed to create ... run.digest ... disk was full`) while builds stay green; void and re-run.
- **`git push` after every merge of `origin/main`.** A PR whose remote branch lacks the merge commit reads `CONFLICTING`/`DIRTY` and the merge call refuses; the local HEAD looking right proves nothing — compare `git rev-parse HEAD` with `git ls-remote origin refs/heads/<branch>` before calling GitHub wrong.
- **A check that reads a device byte must say *when* it may read it.** An FDC status read is only the answer the guest latches when the controller is idle and the guest has selected that drive; mid-command it is the command's own status (`$81`), and a row that samples without those two conditions can pass while measuring nothing.
- **A record's verdict is re-taken, not appended, when the owner asks for a re-measure.** A row taken on a
  busy host can red a ticket that is green; re-run it on a quiet one, then rewrite the section that drew the
  conclusion — header, verdict paragraph, bar line — and every other file that quoted it, in the same docs
  commit. Keep **both** series in one table with their stamps and each run's `loadavg`: the busy series *is*
  the evidence for the host question, and deleting it leaves the next session to rediscover that the box
  moves the number. Say in the message that the row was re-measured and why, so the record reads as a
  measurement rather than as an edited message.
- **A look ticket's record is written from a browser, and its verdict goes at the head in one sentence.** M1 is
  the row no probe carries: take it region by region, quote the page's own numbers (the canvas' size, the
  status bar's text, the keyboard's span counts, the frame recorder's `peak`/`pcmCount`) beside the seam's or
  the gate's, and write **Verdict: met / not met** as the file's second paragraph — the ticket closes on that
  sentence, and a record whose verdict is only inferable from its last row gets read as a build log. Two traps:
  **`main` can land a sibling's ticket mid-look** (#233 merged four minutes into #235), so `git fetch`, diff
  your own merge against the landed tip (`git diff <your-merge> <tip> --stat`) and re-take the cheap rows on the
  tip before the record names the tree — a look that quotes a sha nobody can check is a look of a tree that no
  longer exists; and **a region with no witness in the tree is an instrument ticket filed the same turn**, not a
  "not graded" cell (#252: nothing in `the-st` plays a tone, so *a tone in pitch for a minute* was ungradeable
  by everyone including the owner). A region that fails its own numbers (a written disk losing its name after a
  restart, a stopped CPU reading as a live machine) gets its ticket before the record is committed, so the
  record names the number and the ticket carries the fix. **Serve the page over `127.0.0.1`**
  (`python3 -m http.server` in the background): the browser refuses `file://`, and a stylesheet's
  `scroll-behavior:smooth` makes `scrollIntoView` capture the previous viewport — scroll with
  `behavior:'instant'` before the screenshot.
- **The owner's own look report is N tickets, filed before the reply — one per finding, his words quoted.** His
  round arrives as a list of sentences ("the buttons seem to have no effect", "the text is too small", "two
  pointers, a cross and the GEM arrow"); each is its own ticket carrying (a) his sentence verbatim, (b) the
  measurement the session took *before* filing — machine versus page, the numbers, the file and line, (c) the
  scope, (d) the witness, and (e) a "not it" line for the half it must not absorb. One issue for twelve findings
  destroys his ability to schedule them, and an answer in prose loses them. Triage before filing: a report of
  "X has no effect" is nearly always a working verb under a mute page, and a paint artefact a session cannot
  reproduce at device scale 1 is still a ticket — carrying the census that failed to reproduce it plus the one
  question (his zoom, his display scale, one screenshot) that would let a fix be attempted. And his report
  **outranks the record's pass cells**: a row graded pass that he sees broken is a row whose instrument was blind,
  so the record's verdict and the ticket land in the same docs commit.
- **A passing comparison is not proof if it could have passed with the change absent.** Say in the record
  which witness actually carried the ticket and why: when an identity between two images came out of a path
  nothing counted, the sharpest proof is the *other* witness (a guest program's rows, a counter at the door),
  and the record names it in one sentence instead of letting the "identical" stand as the evidence.
- **An instrument that reads a cell the ticket redefined moves, and the gate does not say so.** Dump
  `cpu-tests --corpus mame --clocks` on the parent tree and on the branch, diff it column by column, and
  quote the per-column record counts: name which column is the *behaviour* (the frame's saved counter) and
  which is a *reading* whose meaning moved with the register. Report the movement in the record's own
  section rather than in a footnote, never present a moved reading as unmoved, never re-bless a fold
  because a reading moved, and leave "do we want the old bit back" to the owner — it usually needs the
  very cell the ticket removed, kept for the instrument. The procedure is `the-st-68000-core`'s
  `references/field-retirement.md`.
- what the session found *beside* the ticket, each with its disposition: **fixed in `<sha>`**, or **filed as
  `#<n>`** with the ticket's own sentence of scope. A finding recorded as prose only — "the harness's labels
  name the wrong side" — leaves the owner to ask "and did you fix it?", and a finding whose fix is two
  comments belongs in the same branch as the ticket that found it, not in a promise. **A finding that needs
  another layer's work is filed in the same turn**, never written down as "unfiled": when the gap is the
  other project's (`git grep` answers nothing under `src/TheST.Machine`, a page's bytes are not the machine's),
  the issue is the deliverable and "unfiled" reads to the next session as "nobody owns it". The same
  disposition line goes in the PR body and the hand-back: which findings were fixed, which were filed, which
  are neither (and why);
- the traps that turned out to be real, numbered for the next session;
- the bar as it now stands, stamped;
- **every count the record asserts is recomputed at the last commit**, not where the sentence was drafted:
  the commit tally, the checker's file count (`--check` prints the number of *files passed*, not the directory
  size), the map's filled rows and its total, the members quoted. The branch keeps growing after the record is
  written — the corrections that follow it are commits too — so a "nine commits" or a "ten of the fourteen
  files" goes stale within the hour; recount at the end and fix it in the same docs commit, and prefer
  naming the commits to counting them. **A count that includes the record's own commit cannot be written
  inside it:** name the last *code* commit and its sha, or write "N commits before this one" — no
  placeholder (`<DOCS_SHA>`) in its place, and the merge sha goes in a post-merge docs follow-up
  (`references/landing-the-branch.md` §6);
- **for a ticket whose `Done` is not met in one session**, the record is still written and says so in its
  first paragraph: the slices landed with their witnesses, the slice that was not, what already exists for
  it (the vocabulary, the tables, the sites converted), why half of it is worse than none — two models of
  one mechanism is the state the ticket exists to end — and the first concrete step of the next session.

## Writing the commits a record quotes

- **Instrumentation and diagnostics never ride into a commit, and the session proves it before the merge.**
  An ablation switch, a register or write trace, a temporary print: each is reverted before the commit that
  keeps the finding, and the logs themselves are written **outside the checkout**
  (`/opt/data/cache/scratch/<ticket>`), never into the worktree. Before landing, take three cheap reads and
  quote them in the hand-back: `git log --diff-filter=A --name-only <base>..HEAD` (nothing but sources and
  docs was *added*), `git grep -n '<env var>\|<trace field>'` over the tree (no matches — a name left in a
  comment is a second model with no owner), and `git status --short` in the worktree (clean; a stray
  directory in the *shared* clone is a sibling's — say so instead of adopting it). Then delete the scratch
  directory, and trim any `runs/<stamp>` you copied into the main checkout:
  `find runs -name run.digest -o -name run.stream -delete` keeps the logs and the `run.state` the record
  quotes and drops the gigabytes.
- **`git commit` commits the whole index, not the path you just staged.** After a `cherry-pick -n` of
  four files, `git add one-path && git commit` sweeps all four into a slice whose message describes one —
  and the fix that the feature needs lands inside the feature. **The path variant bites a one-commit-per-file
  pass:** if the file already carried uncommitted edits from an earlier step, `git add <that path>` stages
  the whole file, so a commit whose message names a follow-up lands the main conversion under it. Read
  `git show --stat HEAD` after every commit: a line count far bigger than the message's claim is that
  sweep. To keep a prerequisite fix and its flip as
  separate commits, extract the single hunk and stage it into the index: `git diff -- path > /tmp/all.patch`,
  keep only the hunk you want (`git apply --cached /tmp/fix.patch`), commit, then `git add -A` and commit
  the rest. Check what a commit actually took with `git show --stat HEAD` every time: the two-file commit
  that should have been one is invisible in `git status` and obvious there. **When one harness file carries
  two tickets' rows, split it by hunk into two commits:** `git diff -- <file>`, keep the `diff --git`/`@@`
  header once, write one patch per ticket (`git add <that ticket's other paths>` then
  `git apply --cached <patch>`), and check each `git show --stat`. Two traps: a patch file that ends without
  a trailing newline is refused as `corrupt patch at line N` — append the newline rather than reaching for
  `--recount` — and each commit's message quotes the count as of **that** commit (three rows here, a fourth
  in the next means the first message says 29 → 32, not the branch's final 33): run the check on a detached
  worktree at the base to have the before number instead of subtracting rows in your head. **A type moved
  from one source file to another lands twice unless the deletion is staged with the addition**, and the
  branch then carries a commit that does not compile: `git add` both paths, re-stage the leftover deletion
  with `git commit -m 'fixup! <that commit's subject>'`, then
  `GIT_SEQUENCE_EDITOR=: git rebase -i --autosquash <base>`. Prove it — a commit that must build is checked
  one at a time: `for c in $(git log --format=%h --reverse origin/main..HEAD); do git checkout -q $c &&
  dotnet build TheST.sln -c Debug; done`.
- **A commit message goes through a file, never `-m` with backticks.** `git commit -m "… `cmd` …"` runs the
  backticks as command substitution in the shell (the message lands mangled and the shell reports a command
  not found), and in a `-F` file a line starting with `#` is stripped as a comment — write "the ticket", not
  a leading number sign. Long, backticked, multi-paragraph messages are the norm here, so this bites on the
  first commit of every session: `write_file` the message, then `git commit -F <file>`.
- **Quote a count from the gate's own log.** Count with `^ *ok ` or the check's own summary — never arithmetic on rows: the indent differs (`check-sound` three spaces, the others two), so a brief's `^  ok ` counts 0 and `grep -c` exits 1 for `check-sound`. A `validate.sh` row with the wrong pattern prints "0 assertions" beside a green PASS. Rows per assertion or a neighbouring ticket's row make arithmetic wrong while the log stays right; an invented delta is worse than none. **`grep -c` exits 1 when it counts zero**, so never chain a build and a gate with
  `&&` through it (`dotnet build … | grep -cE "error CS" && bash scripts/validate.sh` skips the gate on a
  clean build and reports a failure that never ran, costing a full re-run): separate them with `;`. **And a
  check's `ok` count is a property of the check's source, not of the last run:** rewriting a check's rows
  mid-session moved its count (10 → 13) while the record, the brief, the PR description and the close
  comment all still carried the old number — four places, and only a grep of the old figure finds them all.
  Run the check after the *last* edit to the check file and treat that run as the only source for every
  document quoting it: a docs commit that repeats a harness count must follow the harness's final edit,
  never the docs' own. **A delta is a subtraction of two logs, not of two behaviours:** a behaviour that a
  session splits into two rows moves the count by two while the thing it asserts stays one, so take both
  sides from their own printed counts and name which rows are new — a delta reasoned from the work you did
  ("six assertions added") is off by the number of rows you split, and it lands in a pushed commit message
  where it can no longer be corrected, only contradicted in the record.
- **Print a harness figure through `ToString`, never through an interpolation's format spec.** In this
  toolchain `$"{value:02X}"` has come back with the value in *decimal* and the specifier's tail appended
  (`$46604X` for `0x1234`, `R0=$282X` for `0x28`), while `value.ToString("X2")` is exact and survives the
  same string. Every number a row or a record quotes is built that way; and when a record you are reading
  cites a formatted hex, read the digits back — a mangled figure looks like a plausible little-endian
  address and nobody asks about it twice.
- **Reword a message that is not the tip without squashing — and do it *before* the gate.**
  `GIT_SEQUENCE_EDITOR='sed -i "1s/^pick/reword/"'
  GIT_EDITOR='cp <msgfile>' git rebase -i <sha>~1` rewrites one message and replays the rest; then
  `grep -rn <old-sha> docs/` and fix every brief, record and PR body that cited it, and `git push -f` the
  ticket branch — nothing depends on a branch pushed minutes ago, but a record citing a sha that no longer
  exists is a broken reference, and a reword is exactly when the counts and the shas drift apart. **A
  reword rewrites every sha after it, so it retires any gate stamp that names the old tip**: reword first
  and grade once, or a graded run's stamp describes a commit that no longer exists and the whole gate is
  re-run (the cheap order is the one that never leaves an unstamped tip).

## Answering "what is left?" — the status report

The owner asks this at every campaign boundary. The tracker's open list is the **index**, never the
answer; four sources have to be read together.

1. **The frontier is a file.** `ls -lt docs/handoffs/*.md | head` names the newest brief, and its
   "the frontier, counted" table lists the takeable ticket and, per row, the blocker. A brief written
   after the last closed ticket is the authority on what is next; the issue list cannot say it, because
   it carries no order and no premise. **The tree's gate outranks the file and the map.** Run the
   campaign's gate on the tree you are answering from (`cpu-tests --corpus mame` on the fetch) before
   naming the next ticket: a landed ruling's residue reds the column after the frontier file was written,
   every campaign ticket's acceptance is that column, and the residue's own ticket is the sitting even
   when the map's next row is free. An independent comments-only ticket is the named parallel
   alternative, because it moves no code line. When the owner proposes a number, answer with those three
   facts rather than adopting it. **Prove the named ticket's premise in one command before handing it over:**
   a next ticket can be a symptom that has moved, and one boot of the tube it names plus one state field
   either confirms it as filed or rewrites it (a freeze's `pc` resolved through the `.sym` turned "it dies
   after its desktop" into "it dies twelve seconds later, inside this routine"). Put that number in the
   answer — it is the difference between a recommendation and a premise inherited from a file.
2. **`design/emulator-limitations.md` is the register of what the model does not do.** One row per
   unknown, each with a state (`documented`, `measured-elsewhere`, `read`, `ours`, `open`,
   `unmeasurable`, `derived`) and a route; its "what is genuinely open" section counts the rows no work
   in this repo can close. Only those are non-work. Never rebuild this list from tickets — the file is
   maintained, dated and corrected, and it wins.
3. **Every candidate ticket gets its last comment read.** Open is not a state of work: a campaign map is
   closed by a comment on itself while the issue stays open, and a ticket whose premise is a percentage,
   a corpus count or a broken harness is stale the moment the campaign that fixed it lands. Read them
   with `gh api repos/<owner>/<repo>/issues/<n>/comments --jq '.[-1].body'` — the REST endpoint answers
   on the clone-derived token where `gh issue view --comments` goes through GraphQL project cards and
   fails.
4. **"Built" is a grep, not a closed ticket.** A part can have its engine, its register file, its
   harness check and green rows while no guest can reach it: the decode branch that still faults is one
   line in the controller, beside the comment that says the block is absent. Before reporting a chip
   present, `git grep` its address range in the decode and distinguish **modelled** from **reachable**
   in the answer.
5. **Open is not "not started": the work may sit on a branch, and the ticket's premise may be its
   predecessor's plan.** Two checks before sizing a ticket or reporting it untouched.
   `git branch -r | grep -E "origin/<n>-"`, then `git log --oneline origin/main..origin/<n>-*` — a
   feature branch can hold the whole slice *plus* an after-record saying why it was not landed (its own
   witness failed), and a session told "nothing is on main" redoes a week of work; `git merge-tree
   --write-tree origin/main origin/<branch>` then says whether what was found is a rebase or a rebuild
   (conflict stages on the files a landed neighbour rewrote mean rebuild from the ticket's own diff).
   And grep the *premise* the body asserts as already true — "the three fields are gone", "the counter
   is retired": a ticket measured against its predecessor's **plan** reads as unblocked while that
   predecessor is still open and its fields are one grep away. Both errors are the same mistake in two
   directions: trusting the ticket's prose about the tree instead of the tree.
6. **A campaign route's numbering is its order, its indented bullets are its status — and only the bullets
   are the tree.** A "still to take" list opens with the sequence (`C3`, then `C2`, then `B1`, then `B2`)
   and carries one `[x]` bullet per item underneath, so an entry can be *next* in the enumeration and
   **closed** two lines later; a status report written from the numbered line names finished work and the
   owner has to correct it. Grep the item's own entry and its word "closed" (`grep -n '\[x\]\|closed'
   design/<the route>.md`) before naming it, the same way every candidate ticket gets its last comment read.
7. **The frontier brief's own blocker line and its §0 counts are dated the day it was cut.** A brief
   written before its blocker landed still opens "still blocked by `<n>`", and the counts its §0
   prints are the cut sha's: check the blocker's state on the tracker
   (`gh api repos/<owner>/<repo>/issues/<n> --jq .state`) and re-take the §0 readings on the tip (the
   file count `git ls-tree -r --name-only origin/main -- <dir> | grep -c '\.md$'`, the line total of
   those files) before relaying the blocker — a blocker that landed the same day leaves the brief
   reading like a blocked ticket, and a report that copies the header sends the owner to unblock work
   that is already takeable. **Sort the open list against the briefs directory in one command:**
   `git ls-tree --name-only origin/main -- docs/handoffs/ | grep -E 'the-st-<n>-'` — an open ticket
   with a brief on `main` is a sitting, one without is a candidate the owner schedules, a ticket whose
   last comment leaves a ruling to him is not a sitting either, and a parent left open after its
   children closed is a closing decision on the map, named with the one bullet of its body that has
   no owner. The sitting order is the handoffs' own commit history, not the issue list's numbering:
   `git log --format='%h %ad %s' --date=format:'%m-%d %H:%M' -30 origin/main -- docs/handoffs` shows
   the day's landings in the order the sittings ran.

Group the report by **who owns the work**, not by issue number: machine build (saying which row unblocks
 a guest path), core purity, prose and hygiene, the other maps (host layer, preservation corpus),
research that needs a board. Name the stale tickets as stale together with the sentence that closes
them, and say which open tickets are not sessions at all — an unqualified list of thirty open issues
reads as thirty sittings and is not one.

## Answering a design question — the design doc's own tables first

`references/design-question-answers.md` — the design doc's own tables before principle, and its four rules
(two layers are normal; a residue no ticket carries is a ticket; a residue ticket's first act is a search; a
table's own row is the smallest true answer).

## House voice the owner reads well

Lower-case headings; numbers in every sentence that could carry one; "the X, not the Y" contrasts; no
adjective doing work a count could do. Every claim attributed: a corpus number names the corpus and the
tree, a perf number names the bench, the host and the pairs. A moved fold or a moved digest is *reported*
as a decision for the owner, never explained away.

- **A question gets the answer, not a status report.** "Give me the link and what's next" is a link and an
  ordered list of next steps; a graded-and-pushed branch has nothing in flight, so never write that a gate is
  pending, blocking or still running unless a process exists, and leave the stamps and the re-run series to
  the record. Answering with a run narrative reads as stalling and buries the two lines he asked for.
- **Name a remaining work item once and keep the name.** A report that compresses its residue into an
  ordinal ("the last two blocks", "the other item") makes him ask what it means, because he tracks the work
  by name against the ticket, not by position in your sentence. Give each item its own label and one line of
  state — what it is, what stops it, the first concrete step — and when the list comes back in a later turn,
  repeat the labels rather than the numbers. The same for a question he asks mid-plan: answer with the named
  item and its step, never with "that one".

## Files

The instrument and the measurement protocol live in the neighbouring skills, not here: the
`dissection-bench` reference inside `the-st-68000-core` (the bench a brief's cost rows rest on),
`the-st-perf-measurement` (the G8 protocol and the host rules a brief's "bar" must respect), and
`the-st-boot-instruments` (the boot's window, its dumps and the VDI/AES doors — read it before writing
a defect brief whose symptom is a picture, a call that does not happen, or anything mid-boot).
