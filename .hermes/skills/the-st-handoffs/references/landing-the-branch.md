# Landing a session's branch: the record, the commit, the merge, the bar

Depth for the afternoon half of a handoff — the ticket is executed and green, and what is left is landing it so
that the next session can start from a tree that carries the work and a record that explains it. The always-on
rules (a brief is a program, a record ends a session) are in SKILL.md.

## 1. The brief may not be in the working tree at all

The clone is shared and its `main` lags. `git fetch -q origin main`, then read the brief with
`git show origin/main:docs/handoffs/<brief>.md` when the file is not on disk — and create the ticket's worktree
from `**origin/main**`, never from the local `main`, or the branch starts behind the merge that landed the brief
and every number in it was taken on a tree you do not have.

- **A sibling landing that moves the files your uncommitted work sits on is repaired by patch, reset,
  re-apply — never by merging your dirt into the new tip.** When `origin/main` advances over your base
  while the worktree still has unstaged edits (a sibling's ticket moved the derived artifact,
  generator, harness and docs the same brief shares), save only the code hunks that do not touch the
  moved files (`git diff -- <paths> > <scratch>/code.patch`), `git checkout -- .`, `git merge --ff-only
  origin/main`, `git apply <scratch>/code.patch`, then redo the generator/harness/doc edits on the new
  base and regenerate the derived artifact before re-taking any count. The brief's numbers belong to
  the superseded tree: re-run the readings on the merged tip.

- **Cut every branch inside your own worktree, and read the branch name before the first `git checkout -b`.** A
  `checkout -b … origin/main` typed with the shared clone's cwd moves the clone's HEAD and rewrites thousands of
  its tracked files while another session may be standing in it; the commit then lands on a branch in the clone
  instead of in the ticket's worktree. `git status -sb` names your branch — if it does not name the ticket's,
  you are in the wrong directory. If it has already happened, `git reflog -3` names the branch the clone's HEAD
  was on: check it back out there, and move the work into the worktree.
- **The brief's own worktree path and branch name can already be occupied by another sitting.** Run `git worktree
  list` and `git branch --show-current` before cutting; when the branch named in the brief is checked out
  elsewhere, cut a fresh worktree on a new branch from the same `origin/main` commit and name the deviation in
  the record — never check out or disturb another session's branch.
- **`main` cannot be checked out in a worktree while the shared clone holds it.** `git checkout -B main
  origin/main` in a ticket worktree dies with `fatal: 'main' is already used by worktree at
  '/opt/data/the-st'`, and the failed checkout leaves the worktree on the branch it was on — the rows you
  run next grade that branch, not the landed tip. Read the tip's objects directly (`git log --oneline
  origin/main`, `git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum`) or `git checkout
  --detach origin/main`, and leave the fast-forward to the shared clone
  (`git -C /opt/data/the-st merge --ff-only origin/main`).

## 2. Write every commit message to a file, then `-F`

Backticks and `$(...)` inside `git commit -m "…"` belong to the shell: a message that names a verb in backticks
silently loses it ("one failure is counted, and  on the same socket asks the seam…"), and nothing fails — the
commit lands, wrong, and it is already in the history you are about to push. `write_file` the message to a scratch
path, `git commit -F <file>`, then read it back with `git log -1 --format=%B` before pushing. **Grep
the message file before committing** for drafting leftovers (`? no`, an angle-bracket placeholder,
another ticket's number): the message is public once pushed and the only repair is a reword. **Never batch the
message write and the `git commit -F` that consumes it in one parallel turn:** the write can be refused (the
stale-write guard) while the commit still runs and lands the *previous* message, and the commit reads green —
write or patch the message file in one call, check it, then commit in the next. **Never pair `-m` with
`-F`** (nor `-F -` with a heredoc): git refuses with `fatal: options '-m' and '-F' cannot be used
together` and nothing is committed — a `git show --stat HEAD` chained after it prints the *previous*
commit and reads like success. Commit with `-F <file>` alone and confirm `git log --oneline -1`.

Two repairs worth knowing: `--amend -F <file> --no-edit` is contradictory (the amend silently does not happen),
and a `||` chain that falls through to a `rebase` makes a **second** commit with the same subject instead of
amending the first. When the history is already wrong, `git reset --soft <base>` and re-commit each file group
from its own message file — a clean two-commit landing takes a minute and leaves nothing to explain.

- **Rewording several commits in one rebase: the editor runs once per stop with the same environment**, so
  `GIT_EDITOR='cp <msgfile>'` gives every commit that text. Point `GIT_EDITOR` at a script that dispatches
  by a counter file (`[ -f /tmp/cnt ] || { touch /tmp/cnt; cp m1 "$1"; exit; }; cp m2 "$1"`); a content grep
  as the switch matches the wrong pair when both messages share a phrase. Read back `git log --oneline -3`
  and `git log -1 --format=%s`.
- **Never `git reset --hard origin/main` on a ticket branch to "clean up" a rebase.** The branch tip may
  be ahead of origin with unpushed commits and the reset silently drops them (the working tree goes back
  too); `git reflog` lists the lost sha one entry above the reset and `git reset --hard <that sha>` restores
  branch and tree. Read `git log --oneline -1` before any reset that names a remote ref.

- **A message that quotes a content-address hash takes the hash the command printed, never a typed one.** A
docs-only landing's proof is `git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum`; write the
message after that command prints, read `git log -1 --format=%B` back, and when a guessed hash slipped in,
`git commit --amend -F <msgfile>` while the commit is unpushed — pushed, it is a proof nobody can check.

- **Once the branch is pushed, append; never amend what is already public.** A pushed record or gate addendum
  lands as a fast-forward follow-up commit (`git reset --hard origin/<branch>` if a local amend already replaced
  the pushed commit, copy the corrected file back, commit and push normally). A force-push rewrites public
  history and is refused in a turn started by a background completion where no user is present to approve it;
  amend only before the first push, and update the PR body/comment for the addendum instead of rewriting the
  earlier commit.

## 3. Two commits, in this order

One for the code (`page: …`, `FDC: …` — the area, then the rule in one clause) and one `docs(handoffs): …` for the
record. The record commits **after** the code, so the numbers it quotes are the numbers the run produced, not the
ones you expected.

- **The docs you are drafting sit dirty in the worktree while the code commits land** — the record, the
closing brief, the design paragraphs — so `git add -A` on a code commit sweeps them in. Stage the named
paths, read `git show --stat HEAD`, and after a sweep on an unpushed tip: `git reset --soft HEAD~1`, `git reset`
(unstage all), `git add <code paths>`, commit with the same `-F` message file, then the docs as their own commit.
- **When a ticket's mechanisms share methods and hunks, split the slices by copying the finished files to
scratch, not by hunk:** copy the final edited files to scratch, `git checkout --` them, re-apply only the
first slice's edits, build and run the checks, commit, copy the scratch copies back and commit the rest —
`git apply --cached` needs separable hunks, which interleaved edits in one method are not. (For the
`git apply --cached` route itself see SKILL.md's "`git commit` commits the whole index" bullet.)

**A scratch filename is shared between sessions, and a refused write is silent to the next command.** `write_file`
refuses to overwrite a file this task has not read (`stale_write_blocked`) — and a read done with `offset`/`limit`
counts as a partial view, so rewriting a whole brief or record needs `read_file` with no limit (or `patch` the
sections) — so a generic `pr-body.md` left by a
sibling stays on disk and a chained `python3` building the PR payload from that same path opens the PR with the
wrong body. Use a ticket-qualified scratch filename, consume the file only after its write reported verified, and
read the PR back (`head`, `body_start`, `files`) after creating or patching it.

## 4. The record's shape that gets accepted

- a table of what landed per ask, and the **one rule that is new** stated in the design's own words (and landed
  in `design/*.md` in the same commit as the code);
- the witnesses: each instrument proved before it was believed — a red proof first (delete the line the row
  depends on, quote the failure), and a *forced* fault for a repair (patch the constructor that throws), because
  a class of defect that does not reproduce on demand reproduces never. **For new rows in a check, the red
  proof is the parent library:** `git stash push -- src/<the library>` (leave the harness and its new rows in
  place), rebuild `tools/validation-harness` alone (`dotnet build tools/validation-harness -c Debug` — the
  solution build does not rebuild it), run the check, count the new `FAIL` lines, `git stash pop`, rebuild,
  re-run green. Say in the record how many of the new rows the parent fails (13 of 16 in one run) — a row
  green on both trees grades a path that already worked. Never stash the whole tree: the harness then loses
  the rows and both sides print the same count;
- a section that says what was **not** found. A negative result is a result: it stops the next session
  re-running the same afternoon, and it is what turns "the ticket's premise" into a correction with numbers;
- **A comparison artefact a ticket names is opened and measured before the bar rests on it.** A recording,
  a dump or a golden the body offers as the witness can be empty or vacuous — a capture made while the
  guest is idle is silence, a region no routine writes is zeros — and a session that compares against it
  reports agreement with nothing. Measure it first (its length, its peak, its first non-zero byte); when
  it is void, say so in the record as a finding and make the comparison against the nearest real capture
  the project already holds (the book's own clips, an earlier sitting's recording), naming which artefact
  carried the check and quoting the agreement beside the machine's own numbers (durations, note onsets,
  an envelope correlation) rather than sample-exact identity across two grids;
- **what the session found beside the ticket, each with its disposition: fixed in `<sha>` or filed as a
  ticket.** A claim found in a `book/part-*` chapter is filed, not edited beside a machine change: the book's
  sections carry `*Sources:*` lines graded by `scripts/verify-book.sh` and mirror `design/`, so its ticket
  quotes the sites (`file:line`), the corrected authority sentence and what must not move (every count, the
  gate). A clock residue the brief told you to leave alone is resolved by the brief's own instrument and the
  design's handshake law (request armed N clocks after a write, grant at the end of the CPU's current cycle):
  a residue that reproduces the law is *recorded* in the record with the tick arithmetic, not fixed;
- **A correction ticket's sweep greps the claim's synonyms, and its witness must be written so it can
  hold.** The same retired sentence is worded differently in each file (a slot-grid wait, "loses its
  slot", "slot phase"), so grep the synonyms over `book/ design/ docs/`, not only the phrase the ticket
  quotes. **A witness reading "the phrase greps to nothing" is false by construction when the fix is an
  ADR blockquote** — the blockquote quotes the retired wording and the decision text stays as written;
  grade the *unquoted* sentences instead and name each surviving class (a deadline name, the chip's own
  timetable, a same-instant arbitration notion, quoted decision text). Count the hits per file
  (`grep -c`) before editing rather than repeating a drafted number in the brief or the record.
- **An `open` register row sits in three tables, and the rendered appendix reads the register's closing
  list, not its sections.** A new open row joins the register's section table, `design/emulator-limitations.md`
  §10's closing-list table, and `book/part-4/4.7`'s copy: the register-copy check builds its expected set
  from the section tables (so 4.7 alone still fails on the appendix), while `book/tools/render-appendices.py`
  builds its open set from §10 alone (so the appendix misses a row §10 never gained). Move §10's own count
  sentence and 4.7's counts and classification buckets by the row, say whose pass the surviving numbers are,
  and re-render with `python3 book/tools/render-appendices.py` — a green `verify-book.sh` needs all three
  tables and the render. The re-render also picks up appendix text stale beyond the ticket (it is a file
  diff, say so in the record).
- the bar: the rows, the folds **from the branch's own run**, and G8 quoted with `loadavg` beside the parent;
- **A sitting that both files and lands its tickets records inside the ticket, not in a brief.** When the
  owner asks for the findings to be handled in the session, file each ticket with his sentence verbatim,
  the measurement, the scope, the witness and the "not it" line, then take it straight to a branch and a
  PR: the PR body carries the red→green table and the gate stamp, the close comment names the merge sha
  and the graded tree, and no `docs/handoffs/` brief or after-record is owed for a ticket closed in the
  same sitting. The bar does not shrink — the row red on the parent's model via a stash, both tubes'
  folds, the gate — and an investigation ticket that lands no code carries its findings as a comment and
  stays open;
- "traps this sitting added to the skill" — and then patch the skill in the same sitting, before the record is
  committed. A trap written only in the record is read by nobody.
- when the owner asks for one handoff per ticket, write `the-st-<n>-after-<slug>.md` for each completed
  ticket in `/opt/data/handoffs/` and commit the identical copy under `docs/handoffs/`; each record names the
  code commit the gate measured on, the gate stamp(s) (pre-merge and merged-tree if the base moved), the
  follow-up tickets filed instead of folding them in, and the next free tickets.

- **When a figure or a claim you are updating lives in a comment beside the artefact, grep the artefact's name and path, not only the figures the ticket lists.** A csproj `<!-- -->` comment naming the shipped file carried a *still earlier* generation's sizes — a pair matching none of the numbers the brief enumerated — so a sweep keyed on the current hashes missed it and the next sitting would quote the stale pair as current. Grep the file name and its directory over `src/ tools/ design/ docs/` as well, and fix those hits in the same commit.

## 5. Proving the bar on two trees

- **Folds**: `boot --frames 1400` in **Debug** — a Release build carries no digest at all (ADR 0008 §6), so the
  fold row must run the Debug harness while the timing row runs `-c Release`.
- **A fold pair is the sha256 of the Debug boot's `run.digest` / `run.stream`.** `sha256sum <dir>/run.digest`
  prints `EXPECT_DIGEST`'s hex and the stream's prints `EXPECT_STREAM`'s, so a merged-tree-vs-inbound-tip proof
  is one Debug `boot --frames 1400 --out <dir>` per tree and `cmp` of the two files: byte-identical means
  every fold constant holds without the shape check's corpus run. The Release binary writes
  `digest=absent (release build)` and cannot give a pair; quote the desktop frame and `pops_per_frame` beside
  the pair and keep both output directories for the record.
- **A detached parent worktree is not bootable as it stands**: link `roms` and `research/vendor/m68000` (and
  `tests/680x0/mame`, `tests/680x0/full`) in from the main clone, or the boot rows fail on a missing image or
  microcode and read exactly like a regression you caused. **And a scratch probe built outside the tree
  defaults its `--rom` cwd-relative** (`roms/emutos-1.4/etos256uk.img`): run it from the worktree root or pass
  `--rom`; run from the probe's own directory it dies in `File.ReadAllBytes` before frame 1, which reads like
  a missing image rather than a cwd.
- **G8 on the box**: interleave parent and branch runs in one sitting, print `cut -d' ' -f1-3 /proc/loadavg`
  beside each run, and require `pops_per_frame` identical across every one — that is the proof the workload did
  did not move. A branch that reads 8 ms against a 7 ms budget while the untouched parent reads 8 ms too is the box's
  number; say so with both series and leave the verdict to the owner. **When four or five sibling `validate.sh`
  gates hold the box for the whole session and no quiet window arrives**, a cheap `boot --frames 1400` (~20 s in
  Release) still allows two or three alternating pairs (child, parent, child, parent) under the same load: quote
  every run's `loadavg`, `frame_mean_ms` and `pops_per_frame`, and read identical pops with no systematic delta as
  the parent over the budget too. That is the host proof: open the PR with the red row and both series quoted,
  leave it mergeable, and do not re-roll until green. **The brief is still rewritten in place as the closing
  state while the PR is open** — its header naming the PR, the code commit and the one blocking row, the record's
  "what is left" naming the merge as the single condition; never leave the old program behind and never write
  "CLOSED / merged" before the merge (patch the PR number and merge sha in the same docs pass afterwards).
  `scripts/cpu-shape-check.sh` compares the child's median frame mean over the whole run with `G8_BUDGET`,
  while the delta compares the two trees on the desktop window:** a host slower than the day the budget was
  set reds the absolute with the desktop delta inside slack — quote the run medians, the desktop series,
  `pops_per_frame` and the parent-alone `Release boot --frames 1400` on a quiet box (its `frame_mean_ms` is
  the proof the unchanged tree is over the budget), and name the sub-row the FAIL text reports ("median
  frame X ms above the budget" is the absolute, not the delta). **The shape script's own `parent-tree`
  does not outlive the run** — cut a detached worktree at the base (`git worktree add --detach <dir>
  <base>`, symlink `research/vendor` and `tests/680x0/mame` + `full`, copy `roms/`, build
  `tools/validation-harness` Release) and run the boot from its root.
- Kill any live shell before the timing run (a serving shell costs ~25 % of a core) and name it in the record.
  Run the whole gate with `tee` to a file and grade from that file: the stamp directory is not durable evidence.
- **A corrected device answer moves every row that encoded the old answer — grep the whole harness
  before the commit.** The rows that red are surprises only because nobody grepped: a chip's rows live
  in two checks (`check-controllers` and `check-controllers-cpu`, `check-<chip>` beside its CPU-side
  namesake), and the second is not the file the ticket edited, while a device fix only its own check
  greps reads green for twenty-five minutes and then reds the gate. `git grep -n '<the old byte, or
  the formula the model wrote>' tools/validation-harness research design` before committing a
  `$xx`-level fix: each hit is either an expectation to move onto the ROM's own reading — its
  description text too, not only the literal — or a divergence note to keep. The gate that catches the
  miss costs a whole re-run.

- **A `git diff --stat origin/main HEAD` that reports deletions of files your branch never touched means
  `origin/main` moved above your cut.** Fetch, read `git log --oneline <cut>..origin/main`, and re-read the
  diff against the tip (or merge the inbound range first) before writing any delta: those deletions are a
  sibling's landed files your branch does not carry yet, not your change.

### Resolving a shared-file conflict

- **A conflicting table takes the tip's row first, then your addition.** `design/` verb tables and the
game-revival register are markdown, so both sides land on the same lines: a row upstream *extended* (a
verb's option list, a state cell) and a row you added sit inside one hunk, and keeping your HEAD copy of
the block silently reverts the sibling's update. Read the two sides row by row — the tip's edited row with
your change re-applied on top of it, then the rows each side added. Same for `tooling-gaps.md`: your
landed-row rewrite and the sibling's landed-row rewrite are different rows in one block, so take theirs
for theirs — and when a row describes work the sibling is still carrying (a follow-up ticket), keep their
wording rather than your older one.
- **Two `validate.sh` steps inserted in one place share one trailing `fi`.** Each side's hunk carries its
own `if harness …; then … else bad …` and neither carries the `fi` that closed the block, so a resolution
that pastes both hunks leaves an unterminated `if`: close your block with `fi`, paste theirs bare, and let
the existing trailing `fi` close the last one — then `bash -n scripts/validate.sh` on the result. In
`Program.cs` each `case …: return …;` is self-contained, so keep both clauses as written.
- **Before starting the merge, ask git what it will conflict on:** `git merge-tree --write-tree origin/main
HEAD` exits 1 and prints the conflicted paths (three stages per path) without touching the branch or the
index — cheap enough to run every time `origin/main` has moved under a graded branch, and it tells you
whether the inbound range is docs rows (merge in place) or code that needs a fresh grade.

## 6. After the merge

- **A build that failed does not stop the checks:** they execute whatever binary is already in
  `bin/`, so a green gate after a failed build is the previous tree's verdict. Read the build's own
  success line (not only a grep of `error CS`), shut the build server down and rebuild on any
  `MSB4014`/`MSB4223` (an absent or stale `TMPDIR`), and re-run every reading you intend to quote —
  never quote a gate whose preceding build did not succeed. **A scripted revert is the likeliest way
  to meet that stale binary:** read the build's own success line before reading the reverted check's
  count (a revert that breaks the build leaves the old binary answering with the old green count,
  which reads as "the row does not go red"), and anchor the revert on the unique switched block with
  `assert text.count(anchor) == 1` — a `case <Enum>:` label repeats in one file (a rewrite predicate
  helper and the outcome switch) and the first occurrence is the wrong one.

`gh pr view <n> --json state,mergeCommit` — a merge command that prints nothing may not have merged, and the
state read-back is one call. Then comment on the ticket with the record's path, the numbers, and, when a bar is
the owner's, one sentence naming it as his: a ticket whose remaining bar is implied instead of written is one the
next session reopens the same way. **A PR body carrying `Fixes #<n>` closes the issue at the merge** — post
the graded-table comment first (it lands either way), and a `gh issue close` that answers `already closed` is the expected no-op, not a failure; read `.state` back to confirm.

- **When the brief names a `Merge #<ticket>: …` landing, push the branch and merge through the PR — never `HEAD:main` first.** A direct push to `main` leaves a plain `… (#<n>)` commit with no merge commit, and GitHub then refuses a PR from that branch (`No commits between main and …`), so the landing record has no `Merge #<n>` subject to cite. Push `HEAD:<ticket-branch>`, open the PR, and merge it with the REST payload (`merge_method: "merge"`, `commit_title: "Merge #<ticket>: …"`); the merged tree equals the branch head, so the graded commit stays the tree you measured. If the direct push already happened seconds ago and nothing has landed on top, the repair is `git fetch`, `git push --force-with-lease=refs/heads/main:<your-sha> origin <base>:main`, then push the branch and merge the PR — only while `origin/main` still points at your commit; once anything landed on top, leave the history alone and land the next ticket through a PR.
- **Merge through the API with a message file, and put the record in the merge commit.** `gh api --method PUT
  repos/<owner>/<repo>/pulls/<n>/merge --input merge.json` with `{merge_method, commit_title, commit_message}`
  written to a scratch file (the token from the clone's origin URL, as for every `gh api`). **`gh pr merge` is not that call:** it takes no `commit_title` and lands GitHub's default `Merge pull
  request #<pr> from <owner>/<branch>` subject instead of the user's `Merge #<ticket>: …`, and it runs
  through GraphQL, where a race on the base answers `Base branch was modified. Review and try the merge
  again.` on a base that never moved (fetch, confirm `origin/main` is still the base, retry once). **The
  record's PR number exists only once the PR does:** open the PR, read its number, amend the record to
  name it, force-push the unmerged branch where the turn admits it (a background-completion turn refuses
  the force-push — then add the number as a trailing docs commit instead), then merge and read the landed
  subject back with `git log --oneline origin/main -2`. **When the payload
  carries `sha`, it must be the full 40-character tip (`git rev-parse HEAD`): an abbreviated sha is refused
  with 422 (`The sha parameter must be exactly 40 characters`).** Right after pushing an updated branch tip,
  the PR read can still report the previous head for a few seconds (`gh api repos/<o>/<r>/pulls/<n> --jq
  .head.sha`); re-read it after a short wait before building the merge payload rather than merging against a
  stale head. Build every JSON payload (merge, issue
  close/title PATCH, comment, PR create) in a scratch file with `write_file`/python — `jq` is not installed on
  these hosts, so a `jq -n --rawfile …` builder fails and leaves no payload for the `--input` call; write the
  JSON with a scratch `python3` script doing `json.dump` — a `/bin/sh` process substitution
  `<(printf …)` is dash syntax that dies before git/gh runs. Closing an issue after the merge is
  `gh api --method PATCH repos/<owner>/<repo>/issues/<n> --input close.json` with `{state:'closed',
  state_reason:'completed'}`; when the session's naming correction also touches the tracker, rename the issue
  title in that same payload, then read `.state, .title` back in one call. The PR body is a web
  artefact; the merge commit is what `git log` shows forever — so the message carries the blessed pairs, the
  budget ruling and the gate stamps the PR body carries, not just the title. A `Fixes #<n>` line in the message
  closes the ticket at the merge, and a residue ticket named by number alone stays open: read both `.state`
  back rather than assuming either.
- **A ticket a closing brief names as next can be closed by a sibling's landing while the docs PR
  is in flight.** Re-check `gh api repos/<owner>/<repo>/issues/<n> --jq .state` for every ticket the
  closing brief names immediately before the docs commit lands and again after the merge: when a
  concurrent landing fixed one (a "newly filed, no brief yet" candidate closed by another ticket's
  merge), rewrite the next-ticket and residue sentences and name that landing's commit in a
  follow-up docs commit instead of leaving a closing state that points at closed work.
- **After the merge, prove the landing and catch the shared clone up.** `git fetch origin`, then
  `git diff --stat <your-tip> origin/main -- <the paths you landed>` must print nothing — a merge that swept
  one of your files out, or a resolution that chose the other side, is invisible in the merge's own output —
  and `git log --oneline -2 origin/main` shows the merge on the tip. Then fast-forward `/opt/data/the-st` with
  `git merge --ff-only origin/main` (never a commit in that tree), delete the run directories' bulk files
  (`run.digest`, `run.stream`, `run.batches`, `run.tail`) and leave the logs, and post the graded-table
  comment on the closed ticket in the same pass so the issue carries the numbers the record's table does.
- **A generated artefact is the one file a clean merge can get wrong, and the proof is a fresh regeneration.**
  When two landings both regenerate the same artefact — a built HTML page, a generated golden, a derived JSON —
  git merges the two copies textually and the result can satisfy neither generator while the PR still reads
  MERGEABLE; a rebase over a sibling's landing conflicts on it every time. Regenerate it from the merged inputs
  after every merge of `origin/main` into the branch (`git add` the regenerated file, then
  `GIT_EDITOR=true git rebase --continue`; never `checkout --ours/--theirs` on a generated file), and after
  the landing compare the merged artefact's sha with a fresh regeneration from the merged sources: equal is
  the sentence the record quotes, and the record says the size/sha were taken after the last rebuild, not
  after the last text edit. The same holds for a count derived from the artefact's inputs (a line total two
  READMEs quote): it moves with every sibling landing, so re-take it at the merge and name the tree it was
  measured on.
- **An open PR merged through the API lands on `main`'s tip at merge time, not on the tip your branch last
  merged.** The merge commit's first parent is whatever `main` was when the API call ran; a sibling's machine
  landing can sit in `<your-branch>..<merge-sha>` even though your branch merged an older `origin/main`.
  Read `git show --pretty='%h %p' -1 <merge-sha>` and `git log --oneline <your-branch>..<merge-sha>` right
  after; when the first parent's range carries a machine change, the merged tree is a third machine — prove
  it against the inbound tip (same `boot --frames 1400` on each, `git diff --stat <graded-sha> <merge-sha> --
  <paths your ticket owns>` empty), put that pair and the merged tree's source hash in the record's header
  and close comment, and say the sources differ from the graded hash by the inbound ticket's files alone.

- **A record-edit push to `main` can be refused because an unrelated landing moved `origin/main` — that is a
  rebase, not the same-file collision.** `git log --oneline <your-merge>..origin/main` tells the two apart: a
  sibling's copy of the *same* brief is dropped (`git reset --hard origin/main`), an unrelated landing (another
  ticket's merge, a new brief) keeps your commit — `git rebase origin/main`, rebuild, and re-take on the new tip
  the witness, the fold and every check whose count the landing moved (a sibling's fix adds rows to a check:
  quote its new count in the record, not the merged tree's), add one sentence to the merged-tree proof naming
  the moved tip and those numbers, amend the unpushed record commit and push `HEAD:main`. The proof taken on
  the merge commit is then a number about a tree that is no longer the tip.

- **The post-merge docs follow-up is rebased onto the merged tip, never committed on the branch's own
  merge.** After the landing local HEAD is the branch (its `--no-ff origin/main` merge, or the pre-merge
  tip if you pushed `HEAD:main` with nothing inbound), not the merged `origin/main` — a follow-up
  committed there pushes non-fast-forward (`hint: Updates were rejected`). `git fetch && git rebase
  origin/main`, then `git push origin HEAD:main` and the ticket branch at that same sha. Quote the
  merged tip's `git ls-tree -r <tip> -- src tools tests '*.sln' | sha256sum` beside main-before-merge's:
  equal means the landing moved no source even when the merge brought a sibling's source commits in;
  the docs commit's own hash belongs to its base, not to the merged tree.
- **An owner's ruling on a question a landed ticket left open is a follow-up landing, not an edit of the merged
  history.** Cut a new branch from `origin/main`, land the default/behaviour change with its witness (the default
  and its off-switch exercised both ways: API parameter and CLI flag), update the docs the ruling touches (design
  row marked settled, closing brief revised in place, after-record addendum), merge through a new PR, then
  comment the ruling on the closed issue. Never amend the merged branch to carry the ruling, and never post a
  comment containing a placeholder for the merge sha — merge first, read the `sha` the merge call returned, then
  `gh api --method PATCH repos/<owner>/<repo>/issues/comments/<id> -f body=...` to correct one already posted.

- **A PR stacked on a feature branch must be retargeted once its base branch merges into `main`.** Check
  `baseRefName`; `gh pr edit <n> --base main` can fail on the clone-derived token's missing `read:org` scope,
  while `gh api --method PATCH repos/<owner>/<repo>/pulls/<n> -f base=main` succeeds and the PR then reads
  `MERGEABLE` against `main`. A PR left aimed at the merged feature branch is not a landing on `main`; retarget
  it before calling it ready, and read `baseRefName` back.

- **A sibling ticket's arrival can redden a row your landing is not the subject of.** After merging
  `origin/main` mid-session, run the inbound ticket's *own* new checks on the merged tree (for #472:
  `check-probe`, `check-trace-diff`) before calling the merge clean. A fixture whose guest loop writes
  into the displayed bitmap is only accidentally static: `check-probe`'s loop counter lived at `$000506`,
  the plane-3 word of the 16-pixel group at `$0500` (video base 0), and the faster loop of #467 turned
  six pixels of the "static" picture — its tail-static digest row passed on the base and read red on the
  merged tree with `digests 3`. Fix the fixture (counter outside `$000000–$007CFF`, e.g. `$0E0000`) so it
  is static at any speed; never re-bless that row, and reconcile any design paragraph the inbound ticket
  wrote about your in-flight number (folds, constants) in the same commit.

- **No placeholder token ever lands in a committed record, brief or PR body — the values that only exist
  later go in a post-merge follow-up docs commit.** `<DOCS_SHA>`, `<STAMP>`, `GATE_PLACEHOLDER`: the token
  commits as literal text, rides onto `main` with the merge, and a PR body keeps it until PATCHed. Write the
  sentence that stands without the value ("this record and the brief are the docs commit above the graded
  tree", naming the last *code* commit), and grep the text for `<[A-Z_]+>` and `PLACEHOLDER` before
  `git add`. The merge sha and the merged-tree proof (`ls-tree -r <tip> -- src tools tests '*.sln' | sha256sum`
  equal to the graded commit's) land as `docs(#N): the after-record for the merge sha and the merged-tree
  proof`: detach a worktree at the new `origin/main`, edit the header(s), commit. **A direct
  `git push origin HEAD:main` for that one docs commit can be refused by an approval timeout while the API
  merge and the issue comments went through:** leave the commit in its scratch worktree and hand back the
  single push command instead of retrying or routing around it; a refused call aborts the whole command
  string, so the local commit goes in its own call. **A PR body is still editable after the merge**
  (`gh api --method PATCH repos/<o>/<r>/pulls/<n> --input` a `{"body": …}` JSON from scratch) — PATCH a
  placeholder or a stale count out of it in the same session, read the body back and grep for the token;
  `state` stays `closed` and that is the merge working.
- **A prerequisite that is a sibling's unlanded commit is proved by a cherry-pick in a scratch worktree,
  never by merging its branch.** When the option or layout your verb consumes lives on a sibling session's
  worktree branch not yet on `main` (`git -C <worktree> log --oneline origin/main..HEAD`), do not wait for
  the landing and do not merge its branch into yours: `git worktree add --detach <scratch>/integ <your-tip>`,
  `git cherry-pick -n <that one commit>`, build 0/0, run the acceptance there, `git worktree remove --force`
  the scratch tree. Because your code reads through the shared decoder (no second codec), the integration
  is one commit and no change is owed when it lands; the closing brief says the option waits on the
  sibling's landing and names its branch and commits, and the record says which tree the acceptance ran on
  (the graded commit's source hash does not cover the scratch tree).

## 7. A rebased parking branch, a background gate, and the merge turn

- **After a rebase of an already-pushed branch the remote branch has diverged.** Push it with
  `git push --force-with-lease origin <branch>` (a plain push is refused non-fast-forward) and push
  `HEAD:main` without force — every commit of the rebased history sits on `origin/main`'s tip, so it is a
  fast-forward. Re-read `git fetch && git log --oneline -1 origin/main` right after; when `main` moved again,
  rebase and re-measure the tree-specific numbers before re-pushing.
- **Do not rewrite the tip after the gate has graded it.** `validate.sh` and `cpu-shape-check.sh` stamp the
  commit they ran on; an amend or a docs commit on top makes every quoted gate reading refer to a sha that no
  longer exists and forces a full re-run. Fold the doc/record corrections in *before* the gate or put them in
  the ticket comment; the validated sha is the one pushed with `HEAD:main`. **If the rebase over a docs-only
  inbound (or a message reword of the tip) already happened after the gate, do not re-run the gate:** take
  `git ls-tree -r <graded-sha> -- src tools tests '*.sln' | sha256sum` on the graded commit and on the new
  tip — the same hash means the same compiled sources — name the graded sha, the tip sha and the hash in the
  record and the PR, and re-run only the cheap rows on the tip.
- **An inbound range that touches the harness or `scripts/validate.sh` but not `src/TheST.Machine` keeps
  the fold pair and every work count identical and still retires the gate stamps.** Merge it with
  `git merge --no-ff`, rebuild both configurations, prove the pair with one `boot --frames 1400` on the
  merge commit, and re-run both gates on it: `validate.sh`'s `ok` count moves with the inbound's new rows
  and `cpu-shape-check.sh <inbound-tip>` grades the merged tree — a stamp from before the merge names a
  tree whose validate rows differ. A docs-only inbound landing after that merges with no re-run; the
  compiled-source proof compares against the commit that last produced the stamp — after a bless commit
  that edited `scripts/cpu-shape-check.sh`, that commit is the bless commit, not the merge, so a hash
  that includes `scripts` reads as different when only the constant block moved.
- **A long gate runs with `background=true`, so its completion arrives as a turn with no user present, and
  that turn's remote writes are refused** (`BLOCKED: Command writes to a remote repository` / `git force
  push`). **In that turn `execute_code` and heredoc shell commands (`python3 - <<'PY'`) are refused by the
  same guard** (`not a user present to approve it`), so a payload built that way never exists: write the
  builder as a scratch `.py` with `write_file` and run `python3 <file>`, and the JSON waits for the present
  turn, where `gh api --method POST … --input <file>` is admitted — retrying the write in that turn is not.
  **`find … -delete` (the `runs/` bulk prune) is refused by the same guard in that turn** — skip the prune,
  check free disk instead, and leave the prune for the present turn.
  Do the local half in that turn (the commit already exists, write the issue close comment to a
  scratch file), report the gate result and the exact pending commands (`git push --force-with-lease origin
  <branch>`, `git push origin HEAD:main`, `gh issue close <n> -c "$(cat <file>)"`), and wait: the owner's next
  message is a present turn, where smart approval admits the same commands. Write the pending remote
  sequence as one scratch `land-<ticket>.sh` (PR create from the body file, merge payload, close comment
  with the sha substituted, issue close) and hand back that single command: the next turn's `continue`
  runs it end to end in one call. A handoff that ends in "merge and
  close" therefore normally takes one extra short exchange after the gate — plan the reply around it instead
  of retrying the push by another route.
- **The re-bless procedure for a branch rebased over another re-bless** (golden conflicts, duplicate
  `EXPECT_*` blocks in `scripts/cpu-shape-check.sh`, Debug harness rebuild, each fold measured twice) is
  `the-st-perf-measurement`'s `references/re-bless-and-merge.md`.

## 8. Skills: mirror every `the-st-*` skill, and file tickets the way `gh` accepts

- **Every `the-st-*` skill is mirrored into the repo's `.hermes/skills/` in the same session, and a
  mirror is a full replacement.** The profile's skills directory is the live copy agents load
  (`/opt/data/skills` on this host; its category subdirs flatten into `.hermes/skills/<name>/`), the
  repo copy is what a reader of the repo gets, and the README's table and refresh loop there must
  list every skill. A session that creates or edits *any* `the-st-*` skill mirrors **all** of them —
  copying only its new one leaves the stale copies diverging silently — and lands them with the work
  that taught it (the docs-only landing rules apply: source tree hash unchanged, no gate owed). Mirror
  one by `rm -rf .hermes/skills/<name> && cp -a "$P/<src>" .hermes/skills/<name>` — removing the target
  first keeps the two trees identical where `cp -a` over an existing directory leaves files the profile
  no longer carries — and never write the `rm` flags with the directory in the middle
  (`rm -f "$R" -rf` deletes the whole skills directory; git restores it before a commit, but it stops
  the copy). Prove it: `diff -rq` empty between each profile source and its repo target. **A brief that
  names a path under `.hermes/skills/` means the profile copy too** — the session edits the repo file,
  the merge lands it on `main`, and the live copy at `/opt/data/skills/<name>/` still carries the old
  text until someone re-mirrors it: the next session reads the profile copy, so the mirror runs in the
  same sitting as the edit (both files, one docs commit), not after the merge.
- **The profile copy of a skill can be AHEAD of the repo's `.hermes/skills/` — and the ahead text may be a sibling's unlanded work.** Run `diff -rq` both ways
  before a mirror: a curator edit or a sibling session patching the profile copy in place for its own
  ticket can leave `/opt/data/skills/<name>` holding text the repo never got, and a repo→profile copy
  alone does not bring it back — the mirror then commits the stale repo copy and the newer rules are
  lost from the tree. **Copy the newer profile files back into `.hermes/skills` only when that text is
  yours or already landed;** when a sibling's profile-only paragraphs sit in the diff, patch only your
  own hunk into both copies and leave the sibling's text to their ticket — never commit profile-only
  text you did not author, and say in the record which files came back when you did copy any.
- **A `git reset --hard origin/main` in the ticket worktree reverts the mirrored `.hermes/skills` edits.**
  Only the *untracked* mirror files survive (a new `references/*.md`), while the edits to tracked
  `SKILL.md` and reference files go back to the old tip — so when `origin/main` moved mid-sitting and
  the worktree was reset to it, re-run the mirror loop after the reset and before the docs commit.
  `git show --stat HEAD` is the tell: a commit of "the mirrored skills" whose stat lists only the new
  reference file is the reset showing, and the tracked skill files it names are the check that they
  landed.
- **`gh issue create` prints the new issue's URL and takes no `--json` flag.** Passing `--json` fails
  with `unknown flag: --json` before anything is created; take the number from the printed URL's last
  segment or read the issue back with `gh api repos/<owner>/<repo>/issues/<n>`, and claim it in the
  same call with `--assignee @me`.

## 9. Answering "what is next" right after a landing

- **A finished sitting can leave its branch local-only.** Its worktree branch is ahead of `origin/main`,
  never pushed, has no PR and no `origin/<n>-…` ref — so `git branch -r` shows nothing and the ticket reads
  untouched. Enumerate the worktrees instead and test ancestry per head:
  `for w in /opt/data/the-st-wt/*; do h=$(git -C $w rev-parse HEAD 2>/dev/null) && git -C $w merge-base
  --is-ancestor $h origin/main && echo "IN $(basename $w)" || echo "NOT-IN $(basename $w) $h"; done`,
  with `git -C $w log -1 --format='%h %cr %s'` for whether it is finished and `git -C $w status --short |
  wc -l` for whether it is still moving.
- **A branch cut from your own merge commit cannot land before yours.** Its history shows your merge sha as
  an ancestor: report the order — yours lands, then push theirs and open its PR — instead of calling that
  ticket unstarted.
- **Read the open PR list beside the branches** (`gh pr list --state open`): a pushed branch with no PR is
  parked work the hand-back should name, and a PR carrying a bless or a red gate row is a decision the
  owner still owes — say which, so the queue separates "waiting on you" from "waiting on a sitting".

## 10. A data ticket that lands in `the-st-software`

A ticket whose deliverable is a generator and the data file it writes (a catalogue, an extracted table, a scene
layout) lives in the other repository while its record and brief live in `the-st`.

- **The second repository moves under the session too.** A sibling's ticket can land on `the-st-software` `main`
  while you work, and its landing can reword the guide markdown the generator parses as its census.
  `git -C /opt/data/the-st-software fetch -q origin` before the commit and again before the push; when
  `origin/main` moved, reset or merge the branch onto it and re-run the generator's check (and its doc-parsing
  assertion) on the new tip, then push `HEAD:main` and the ticket branch at the same sha. The committed files
  there are the deliverable; the after-record and the closing brief land in `the-st` `docs/handoffs/`, and the
  close comment cites the `the-st-software` sha beside the record's witness table (the `ls-tree` source hash
  still proves `the-st` did not move).
- **A committed generator is witnessed by re-running it, and its `--check` must be shown able to go red.** The
  witness set is four readings: the committed artefact equals a fresh extraction (`--check` writes a temporary
  file and compares byte-for-byte); the extraction is reproducible from **every** input path the script accepts
  (the project manifest *and* a bare image plus `--base` — with no declared names in the input, names derived by
  rule must give byte-identical output); flipping one byte of the committed file turns the check red; and a
  detached worktree at the pushed tip re-runs it green, because the committed artefact is what a reader gets.
  Quote the artefact's sha256 in the record, name the input's sha256 and base in the README row, and never a
  host path in the data.
- **A generator that parses the guide's prose as its census must normalise the prose's plurals.** The census
  lines say `object 25s`, `500-point items`, `bullet refills`: match each parsed name against the canonical name
  set (exact, else strip one trailing `s` and retry) instead of a bare `rstrip("s")`; assert equality per
  screen so a pluralisation change is a named failure, not a silent zero.
