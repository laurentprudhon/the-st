# The handoff file a build ticket leaves behind (`the-st`)

A build ticket ends with `/opt/data/handoffs/the-st-<n>-<slug>.md`, which the **next** session executes. It is
a contract, not a summary: a fresh session reads it with no memory of the writing one, and every number in it
will end up in code, a check or a ticket comment.

The generic discipline — pick the next ticket from the tracker's frontier, quote the ticket's falsifiers, mark
inherited environment facts as unverified, name the stale premises — is `wayfinder-github`'s *Handing off to a
fresh session* section and `templates/next-ticket-prompt.md`. **Load those; this file is only the `the-st`
shape**, which is what makes the file executable in this repo.

## Before writing it: is the stage already taken?

A brief is written by the session that *finishes* the predecessor, and two sessions run in parallel on this
repo — so the ticket you are about to write for is routinely already written for.

- **The files live in `/opt/data/handoffs/`** (the synced working directory). The repo's `docs/handoffs/` is the
  committed record of *executed* briefs and their stamps; a stage brief copied into both is two documents for one
  stage, carrying two worktree names and two slice lists.
- **Check first**: `ls -t /opt/data/handoffs | grep -E '<ticket>|<predecessor>-after'`, and read the ticket's
  comments for a seam table the predecessor's session posted. A finish sequence routinely writes the successor's
  brief; its name is `<ticket>-after-<predecessor>.md` or `the-st-<ticket>-<topic>.md`, and its first lines name
  the stage that is still free ("#N is the free parallel stage").
- **If one exists, do not rewrite it** — extend it on the ticket (a comment) or point the successor's own file at
  it. Write the *free* stage instead: the map's ladder usually has one that touches no machine code, and the
  existing brief names it.
- **If you already wrote a competing copy**, remove it in a `docs:` commit whose message names the canonical file
  and says which session is executing it. Never leave two briefs for one stage, and never delete one silently.

### The frontier line is not your predecessor's

Re-verify every ticket the previous brief calls free — **a ticket's state is not its work's state**, in both
directions:

- **Delivered and left open.** A ticket whose own last comment reports the files, the commits and the gate was
  finished and never closed; repeating the previous brief's frontier line hands the next session a stage to
  redo. Check `state`, then the **last comment**, then the newest commit on the paths the ticket names.
- **Closed and not executed.** A `not_planned` close usually means the content was folded into a design
  document, not done: read the closing comment's list (which items a source settled, which moved to the
  limitations register) before saying a campaign's measurements exist.

When you find the first kind, close it with the evidence in one comment (the files and their gate, the map that
closed, the caveat if the gate only reads green with a fixture present) and correct the frontier in the same
session — then drop it from the successor's frontier line. A stale frontier that was only *noted* in passing
reads to the next session exactly like a live stage.

## The section list

1. **Title + three header lines.** Repo state (`origin/main` sha, `git status --short` empty, `date -u` at
   verification); the ticket (link, `wayfinder:<type>`, the *verified* blocker count, comment count and assignee, and where
   the spec lives: body, `design/…` §s, `research/…` §s); the session type and the already-settled scope
   question.
2. **The map's frontier now** — one line per sibling: free, or blocked by which ticket.
3. **Suggested skills**, naming the exact `references/` file that is this ticket's contract
   (`wd1772-notes.md` for the FDC's stages, `engine-seams.md` for the scheduler's).
4. **Paste-ready kickoff prompt**, fenced and self-contained: the worktree command with its branch name, the
   `.env` token exports, **claim first**, the read-first list with section numbers, the environment exports,
   the baseline numbers, what to deliver, the done-when, the record order. **The `gh` token line must reach a live token, not merely parse the committed remote**: a clone's embedded `x-access-token` can be stale and answer 401 while the owner's current token is saved by Hermes desktop settings into `/opt/data/.env` (`GITHUB_TOKEN`). Read that value into `GH_TOKEN` without printing it, refresh `git remote set-url origin` with `https://x-access-token:<tok>@github.com/<owner>/<repo>.git`, and remember `gh` lives at `/opt/data/bin/gh` (not on Python's PATH). Verify with `curl -H "Authorization: token $tok" https://api.github.com/user` returning 200 before a push or close; a masked placeholder `***` never matches and makes the token file hold the whole URL.
5. **Environment (verified)** — `date -u`, commits, `/opt/data/.dotnet` SDKs, `gh` path/version, `nproc`, and
   the last green gate's stamp with its **G8 figure**, the boot's **frame and digest**, and each existing
   check's assertion count. Plus the two `the-st` warnings: `main` moves under you, and which other session is
   loading this host (so a red wall-clock row has a known cause).
6. **Facts already established (do not re-derive)** — the seam table, the constants with sources, the
   arithmetic that closes (6 250 × 1 024 = 6 400 000 exactly), the fixtures that exist, and the open defect's
   ticket named rather than inherited.
7. **Stale premises this handoff corrects** — quote the ticket line and the ADR § that supersedes it, then say
   what moves where. On this map the recurring one is the layer split: a ticket's file-level acceptance lines
   are `TheST.Emulator`'s (ADR 0016 §5–§6) and belong to the loader ticket, which the receiving session must
   re-home onto that ticket in its own resolution comment.
   - **Check that what the body names still exists — two stale classes cost the first hour.** The blocker line
   names a ticket that closed long ago (the tracker's `blockedBy` is the truth, the body is not), and the body's
   "reference" artefact — a mock, a derived doc, a fixture — has no file in the tree at all. Search before
   writing (`find`/`grep` over `design/`, `docs/`, `book/`, `research/`), record the corrected dependency, and say
   plainly *no such file — ask, do not invent one*; a handoff that silently substitutes its own mock hands the
   next session a picture nobody specified.
   - **A premise that is not stale but *ruled against* reads the same and is not the same.** When a standing ADR
   excludes the very thing the ticket asks for ("X leaves the map"), quote the line and its file, say the ticket
   produces the measurement and **not** the reversal, and name the owner's ruling as the ticket's own exit
   condition — a session that lands the target without a dated ADR revision has contradicted the ADR, and one
   that treats the ADR as merely stale has invented a decision. Check the ADR's *reasons* one at a time too: a
   rule whose premise died with the old target ("no AOT", justified by a native JIT's inlining) does not
   transfer to the new one, and saying which reasons still bite is the brief's contribution — silence leaves the
   next session either obeying a dead constraint or ignoring a live one.
8. **How to slice it** — one slice per verdict the harness can give. A device-sized ticket attempted whole
   ends reverted.
9. **Pitfalls** — the repo's standing ones (worktree, no `System.IO` in the Machine, no per-byte wake, warnings
   as errors, digest, G8 A/B) plus this ticket's, each as a rule with its mechanism.
10. **Done criteria** — numbered, ending with the record order.

## When the successor is a grilling, not a build

A `wayfinder:grilling` ticket's brief keeps the same sections but changes three of them, because the session it
hands to produces decisions rather than code:

- **"How to slice it" becomes the decision list**, one numbered decision per paragraph, ordered so that each
  answer unblocks the next, and each stating: both mechanisms in a sentence, what each changes in *observable*
  terms, the home the answer lands in (`design/<part>.md` §, the crossing table's rows, an ADR only where a
  standing rule changes), and the falsifier that would show the choice wrong. "Put one decision at a time to
  the owner" is part of the list, not a closing courtesy.
- **"Done criteria" end at the artefact, not at a gate row**: every decision owner-answered with a live home;
  the worked walk (one line, one full-screen copy) with its access and clock counts; the first build slice
  specified so the existing boot stays green; and the **build tickets created and named from the tracker** —
  create, then use the id it returns, never predict one in a document.
- **The facts section carries the ticket's own corrections.** A grilling ticket's body is routinely overturned
  by its comments (a register's address, a mode's window, the bus model); quote each correction with the
  study § that made it and mark which of the body's premises are dead, so the interview does not start on
  them. Fold in the adjacent resolver/method tickets' rows (which wire is multi-driver, which measurement is
  parked in the limitations register) rather than leaving them as separate blockers.

The environment and baseline sections stay: run the gate once anyway, so the brief can say what green looks
like on that tree and the session can tell an inherited red from its own.

## The `the-st` rules for its content

- **Copy every number from the artefact**: the gate stamp and G8 from `runs/<stamp>/`, the digest and frame
  from the boot's `run.state`, the assertion count from the check's log. A retyped figure becomes the next
  session's measured fact.
- **Name the gate's commit separately from `origin/main`, and account for the commits between them.** Peer
  sessions push every few minutes, so the tip has moved by the time the file is read: write `date -u`, the
  current `origin/main`, the last commit that touched `src/`/`tools/`/`design/` (the one the numbers belong
  to), and the intervening range with the one-line evidence that none of it touches the paths this ticket
  works (`git diff --name-only <gate-sha> origin/main`). A single sha that is neither HEAD nor the reader's
  own cannot be told from a wrong one, and the reader either re-runs a whole gate or trusts numbers measured
  on code they cannot see.
- **Never write the sha of the commit that carries the file.** The tip is `HEAD` only after the file is
  committed, so a handoff naming it forces an `--amend`, which changes the sha and leaves the new one wrong
  again — the loop repeats on every edit and each round invalidates the sha the ticket comment and the map line
  just quoted. Write "`origin/main` = **the tip this file lands on**" plus the commits you can name (everything
  below it), and let `git log --oneline -4` name the tip for the reader; the same rule holds for a commit that
  quotes its own sha in its message.
- **A line says what the owner still owes, or says plainly that nothing does.** A campaign block can end with a
  pair and a blessing in flight, so the brief names each open item — the canonical pair with both shas **and the
  commit it was measured on**, a record whose payload the owner has not shaped, a reading an `unknown` was settled
  by — and who moves next. That is what lets the question "is there anything to bless before handoff?" be answered
  from the file rather than by re-reading a session; when the answer is none, write it, because a reader cannot
  tell an empty list from a forgotten one. A blessing that lands after the file was written gets an addendum with
  the re-measured shas, never an edit of the old line.
- **The boot digest and the desktop frame are the "nothing else moved" proof** — state both, and say which
  parent commit they were compared against.
- **Every seam row carries one unit** (a tick, a byte offset, a level) and the one thing it decides; the next
  session implements against that table.
- **Name the contract that is invisible in code** — the state that decides a timeout versus a fabricated
  answer — because a rewrite breaks it silently.
- **Say what must not be touched**: the skeleton's stub, `Machine.cs`, and any defect ticket left open on
  purpose.
- **The kickoff prompt carries no narration** — decisions, paths, numbers, order.

## When the next ticket opens with a ruling an earlier study left open

A research ticket often ends with an `unknown` its own experiments would settle, and the build ticket that
needs the answer is blocked on it. Do not write two handoffs: **make the ruling slice 0 of the build's**, one
file, one branch, two ticket claims. Slice 0 carries the question in the study's own words, the reading to
adopt with its precedent (one register decoded twice elsewhere is the shape of such an answer), the
**falsifier** that would overturn it, the two or three documents the ruling lands in, and its verdict: *the
existing gate, byte-identical* — a slice that moves no code is proved by the rows and the boot pair not moving,
and that is the assertion to state rather than a new instrument. Then the build's slices follow in the same
file, each naming the mechanism the ruling just licensed. One handoff keeps the answer and its first use from
drifting apart; two let the second session implement a reading the first never wrote down.

## When the next unit of work is the ruling, not the build

The successor of a half-landed ticket is not a device ticket; write it as a **one-commit contract around the
question**. What it carries: the two mechanisms in a sentence each; the exact code points (`file:line`) each
one touches and whether the media half already supports one of them (read it — a "real decision" is often ten
lines); the arithmetic that decides it, with both figures; the assertion the ruling needs; and the branch that
keeps it honest — *if the ruling is not in the tracker or in session, do not pick one*: leave the ticket open,
name the next free ticket and its handoff as the fallback, and say which skill that other map uses. A ruling
handoff that grows into a device ticket was not a ruling handoff.

## When the ticket is one block of a refactor campaign, and the instrument already exists

The brief for a campaign block is not the first ticket's brief: the witness exists, its goldens carry
numbers, and the ticket must not move them silently. Four things it owes that a build ticket's brief does
not:

- **Order the evidence as the ticket ranks it: the part's study section first (with its section and line
  ranges), the design document second, the code third — and give the code a table, one row per site, "what
  it does today".** The recurring finding in this repo is that the *design document already states the
  datasheet's rule and the code does something else*; then the action is one dated line saying the model
  now implements the table it printed, not a new table. A brief that promises fresh prose sends the next
  session to rewrite a document that was right.
- **Name which golden each commit is expected to move, and what a movement would mean.** The scripted trace
  moves when the part's own logic does; the boot chain moves when the boot's *inputs* do, and a chain that
  moves with an unchanged wake count is a record's value moving rather than a wake moving. The next session
  then has a prediction it can be held to and a way to tell a defect from a blessing.
- **State the re-bless authority**: the instrument's goldens belong to the session (re-bless, quote the
  summary's lines-moved / fields-moved / first-instant); the canonical boot pair belongs to the owner, with
  both shas, the word counts and `frames_to_desktop` posted before asking. "Re-bless as needed" hands the
  campaign's proof of invariance to whoever is in a hurry.
- **The golden table is the post-peer state, and a peer's bless commit is the model.** A parallel session may
  already have moved the goldens legitimately: quote *its* figures, and point at its commit as the shape of a
  movement record (the deltas in wakes and rungs, and the sentence naming which legs did **not** move). A
  brief quoting the shas its author blessed hands the next session a red check on the first run and no way to
  tell whose movement it is.

## What a block's brief adds that the ticket body cannot

A body written at charting time describes the machine, not the tree. Four findings belong in the brief because
the next session has to act on them before it writes a line:

- **Verify the body's premise about drivers and stubs — grep for the writer *and* the consumer of every wire
  the block touches.** "No driver yet for X" is a claim about a date: a part wired since another ticket may
  already write the wire while nothing reads it, which is the opposite defect (a completion that reaches a log
  and stops) and is invisible to every check. State the count — which wires have a writer, which have a
  consumer, which have neither — and name the pins that are therefore dead today.
- **Name the seam the block's own inputs force, and price it.** A chip's inputs can outgrow the engine's
  awaiter (a date plus two event inputs, with an absent second marked by a channel id of 0): four wires on one
  chip is an engine change, and the brief says so with its falsifier (the existing witnesses do not move) and
  the two alternatives (aggregate into one wire; read one by cursor and say why that is not a silent loss).
- **Flag every comment that contradicts the value beside it.** A reset image, a constant or a default whose
  comment states the datasheet rule and whose value does not (`0xFB` under "the tied lines read inactive-high")
  is a question for the block to answer and write down, not a fact to inherit — and the day it changes, the
  trace moves, which is why the brief names it in advance.
- **Find where "our rows N, M" actually live.** A reference to rows of a ledger is usually a table in an
  **open** ticket, not a closed one and not a design section: quote the rows, mark which the previous block
  already closed and which are the reader's, and note where the fix lands when the row's own *where the model
  stands* column names a different file (a decode in the controller, not the register file the ticket names).

## When the instrument finds a model gap the ticket does not own

Fold it into the ticket whose file and falsifiers already cover the territory, rather than filing a sibling
and letting the campaign start with two half-tickets. Three things make the fold legible:

- **The ticket body belongs to the chart, so the fold is a comment** — posted before the handoff and quoted
  in it, so the brief's header line reads the new comment count and names it. A fold that lives only in the
  brief leaves the next session reading a body that does not contain the work.
- **The gap gets its own commit when it can move behaviour on its own**, because its numbers are the
  ticket's record and mixing them into a block's commit hides which line moved the boot.
- **State both readings and why one loses**: land it, or delete the arithmetic and let the design note say it
  is not built. The second is defensible only when no code path exists; half a path — the value computed,
  the deadline never awaited, the register answering from a sibling's counter — is neither a model nor a
  ruling, and it is the shape the instrument exists to catch.

## When the frontier is parallel: one brief for two tickets

A campaign's first block can leave two free stages that write different faces of the *same file* — a
requester's FIFO, divider and byte split beside a serial link's registers and its datasheet model. Write one
brief for both, not two:

- **A kickoff prompt each**, self-contained (its own worktree name, its own claim, its own read-first list),
  with a header line saying they run in parallel and take no code from each other.
- **One shared seam table** — the surface the block that just landed hands over — because both stages
  implement against it, and a seam table copied into two files drifts the day one of them changes.
- **The collision sentence**: the two land in the harness's `case` list and `scripts/validate.sh`'s step rows
  first; resolve by taking upstream's file whole and re-applying the insertions, then building both
  configurations.
- **The stage that needs all of them gets a paragraph, not a file**, and the successor's frontier line names
  every stage and its dependency in one sentence.

## Landing an executed brief

- **A commit whose patch a peer already landed conflicts or empties during rebase: compare the target file at
  HEAD first and `git rebase --skip` the duplicate** rather than resolving the same change twice.
- **Re-read the handoff on `origin/main` (`git show origin/main:docs/handoffs/<brief>`) after a fetch**: a peer
  landing in the same subsystem may have added a second suite commit and moved the target verdicts (a retired
  documented model choice turns its BUG rows PASS), and the worktree's copy predates it.
- **Finishing includes cleanup:** delete the batch's obsolete suite branch/worktree/remote and stale unmerged
  branches/worktrees, keeping another active session's branches (re-check `git branch --no-merged origin/main`
  and `git branch -r --no-merged origin/main` afterwards); if an old worktree has uncommitted edits, save
  `git diff` to scratch before `git worktree remove --force`.

## After writing it

Tell the user the path and the three or four things in it beyond the ticket body (verified state, corrected
premises, seam facts, pitfalls). Do not paste the file into the chat.

- **A handoff you execute is stamped EXECUTED; a handoff you leave is the successor's.** These files outlive
  their tickets. Prepend to the executed file a `> **EXECUTED — <ticket> is CLOSED**` quote block naming the
  commits that landed it, where its record lives (the resolution comment) and the follow-on defect's ticket, so
  the next session cannot mistake a closed ticket's kickoff prompt for work to do. Then write the next
  frontier ticket's handoff in the same session, while the stamps, the counts and the gate figure are still on
  screen — retyping them from memory the next day is how a handoff becomes a source of invented numbers.
- **A handoff whose ticket lands only half-way is stamped with what landed, never with "CLOSED".** When the code
  is on `main` and the ticket stays open on an owner ruling, the stamp says so in its first line ("the instant
  half landed; the ticket is left OPEN on ONE owner ruling, not closed"), names the commits, the run stamp and
  the record comments, and points at a successor handoff whose own subject *is* the ruling — so the next session
  cannot read a merged kickoff prompt as work to redo, nor a half-landed ticket as finished work.
- **A stamp is a snapshot of the ticket's state, and the state can move under it.** If the owner rules later in
  the same session and the ticket closes, do not rewrite the stamp: append a dated addendum naming the ruling
  (his words), the new commits, the run stamp, the new assertion count and the live successor handoff. A
  rewritten stamp erases the sequence, and the ticket's comments still say it was once half-landed — the reader
  who sees the two disagreeing has no way to tell which claim to trust.
