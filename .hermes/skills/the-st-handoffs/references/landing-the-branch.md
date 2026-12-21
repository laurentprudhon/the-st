# Landing a session's branch: the record, the commit, the merge, the bar

Depth for the afternoon half of a handoff — the ticket is executed and green, and what is left is landing it so
that the next session can start from a tree that carries the work and a record that explains it. The always-on
rules (a brief is a program, a record ends a session) are in SKILL.md.

## 1. The brief may not be in the working tree at all

The clone is shared and its `main` lags. `git fetch -q origin main`, then read the brief with
`git show origin/main:docs/handoffs/<brief>.md` when the file is not on disk — and create the ticket's worktree
from `**origin/main**`, never from the local `main`, or the branch starts behind the merge that landed the brief
and every number in it was taken on a tree you do not have.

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

## 2. Write every commit message to a file, then `-F`

Backticks and `$(...)` inside `git commit -m "…"` belong to the shell: a message that names a verb in backticks
silently loses it ("one failure is counted, and  on the same socket asks the seam…"), and nothing fails — the
commit lands, wrong, and it is already in the history you are about to push. `write_file` the message to a scratch
path, `git commit -F <file>`, then read it back with `git log -1 --format=%B` before pushing.

Two repairs worth knowing: `--amend -F <file> --no-edit` is contradictory (the amend silently does not happen),
and a `||` chain that falls through to a `rebase` makes a **second** commit with the same subject instead of
amending the first. When the history is already wrong, `git reset --soft <base>` and re-commit each file group
from its own message file — a clean two-commit landing takes a minute and leaves nothing to explain.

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
refuses to overwrite a file this task has not read (`stale_write_blocked`), so a generic `pr-body.md` left by a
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
- **what the session found beside the ticket, each with its disposition: fixed in `<sha>` or filed as a
  ticket.** A claim found in a `book/part-*` chapter is filed, not edited beside a machine change: the book's
  sections carry `*Sources:*` lines graded by `scripts/verify-book.sh` and mirror `design/`, so its ticket
  quotes the sites (`file:line`), the corrected authority sentence and what must not move (every count, the
  gate). A clock residue the brief told you to leave alone is resolved by the brief's own instrument and the
  design's handshake law (request armed N clocks after a write, grant at the end of the CPU's current cycle):
  a residue that reproduces the law is *recorded* in the record with the tick arithmetic, not fixed;
- the bar: the rows, the folds **from the branch's own run**, and G8 quoted with `loadavg` beside the parent;
- "traps this sitting added to the skill" — and then patch the skill in the same sitting, before the record is
  committed. A trap written only in the record is read by nobody.
- when the owner asks for one handoff per ticket, write `the-st-<n>-after-<slug>.md` for each completed
  ticket in `/opt/data/handoffs/` and commit the identical copy under `docs/handoffs/`; each record names the
  code commit the gate measured on, the gate stamp(s) (pre-merge and merged-tree if the base moved), the
  follow-up tickets filed instead of folding them in, and the next free tickets.

## 5. Proving the bar on two trees

- **Folds**: `boot --frames 1400` in **Debug** — a Release build carries no digest at all (ADR 0008 §6), so the
  fold row must run the Debug harness while the timing row runs `-c Release`.
- **A detached parent worktree is not bootable as it stands**: link `roms` and `research/vendor/m68000` (and
  `tests/680x0/mame`, `tests/680x0/full`) in from the main clone, or the boot rows fail on a missing image or
  microcode and read exactly like a regression you caused. **And a scratch probe built outside the tree
  defaults its `--rom` cwd-relative** (`roms/emutos-1.4/etos256uk.img`): run it from the worktree root or pass
  `--rom`; run from the probe's own directory it dies in `File.ReadAllBytes` before frame 1, which reads like
  a missing image rather than a cwd.
- **G8 on the box**: interleave parent and branch runs in one sitting, print `cut -d' ' -f1-3 /proc/loadavg`
  beside each run, and require `pops_per_frame` identical across every one — that is the proof the workload did
  not move. A branch that reads 8 ms against a 7 ms budget while the untouched parent reads 8 ms too is the box's
  number; say so with both series and leave the verdict to the owner.
- Kill any live shell before the timing run (a serving shell costs ~25 % of a core) and name it in the record.
  Run the whole gate with `tee` to a file and grade from that file: the stamp directory is not durable evidence.

## 6. After the merge

`gh pr view <n> --json state,mergeCommit` — a merge command that prints nothing may not have merged, and the
state read-back is one call. Then comment on the ticket with the record's path, the numbers, and, when a bar is
the owner's, one sentence naming it as his: a ticket whose remaining bar is implied instead of written is one the
next session reopens the same way. **A PR body carrying `Fixes #<n>` closes the issue at the merge** — post
the graded-table comment first (it lands either way), and a `gh issue close` that answers `already closed` is the expected no-op, not a failure; read `.state` back to confirm.

- **Merge through the API with a message file, and put the record in the merge commit.** `gh api --method PUT
  repos/<owner>/<repo>/pulls/<n>/merge --input merge.json` with `{merge_method, commit_title, commit_message}`
  written to a scratch file (the token from the clone's origin URL, as for every `gh api`). **When the payload
  carries `sha`, it must be the full 40-character tip (`git rev-parse HEAD`): an abbreviated sha is refused
  with 422 (`The sha parameter must be exactly 40 characters`).** Build every JSON payload (merge, issue
  close/title PATCH, comment) in a scratch file with `write_file`/python — a `/bin/sh` process substitution
  `<(printf …)` is dash syntax that dies before git/gh runs. Closing an issue after the merge is
  `gh api --method PATCH repos/<owner>/<repo>/issues/<n> --input close.json` with `{state:'closed',
  state_reason:'completed'}`; when the session's naming correction also touches the tracker, rename the issue
  title in that same payload, then read `.state, .title` back in one call. The PR body is a web
  artefact; the merge commit is what `git log` shows forever — so the message carries the blessed pairs, the
  budget ruling and the gate stamps the PR body carries, not just the title. A `Fixes #<n>` line in the message
  closes the ticket at the merge, and a residue ticket named by number alone stays open: read both `.state`
  back rather than assuming either.
- **After the merge, prove the landing and catch the shared clone up.** `git fetch origin`, then
  `git diff --stat <your-tip> origin/main -- <the paths you landed>` must print nothing — a merge that swept
  one of your files out, or a resolution that chose the other side, is invisible in the merge's own output —
  and `git log --oneline -2 origin/main` shows the merge on the tip. Then fast-forward `/opt/data/the-st` with
  `git merge --ff-only origin/main` (never a commit in that tree), delete the run directories' bulk files
  (`run.digest`, `run.stream`, `run.batches`, `run.tail`) and leave the logs, and post the graded-table
  comment on the closed ticket in the same pass so the issue carries the numbers the record's table does.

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

## 7. A rebased parking branch, a background gate, and the merge turn

- **After a rebase of an already-pushed branch the remote branch has diverged.** Push it with
  `git push --force-with-lease origin <branch>` (a plain push is refused non-fast-forward) and push
  `HEAD:main` without force — every commit of the rebased history sits on `origin/main`'s tip, so it is a
  fast-forward. Re-read `git fetch && git log --oneline -1 origin/main` right after; when `main` moved again,
  rebase and re-measure the tree-specific numbers before re-pushing.
- **Do not rewrite the tip after the gate has graded it.** `validate.sh` and `cpu-shape-check.sh` stamp the
  commit they ran on; an amend or a docs commit on top makes every quoted gate reading refer to a sha that no
  longer exists and forces a full re-run. Fold the doc/record corrections in *before* the gate or put them in
  the ticket comment; the validated sha is the one pushed with `HEAD:main`.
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
  message is a present turn, where smart approval admits the same commands. A handoff that ends in "merge and
  close" therefore normally takes one extra short exchange after the gate — plan the reply around it instead
  of retrying the push by another route.
- **The re-bless procedure for a branch rebased over another re-bless** (golden conflicts, duplicate
  `EXPECT_*` blocks in `scripts/cpu-shape-check.sh`, Debug harness rebuild, each fold measured twice) is
  `the-st-perf-measurement`'s `references/re-bless-and-merge.md`.
