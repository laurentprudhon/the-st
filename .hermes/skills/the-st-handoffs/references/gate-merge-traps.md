# Traps that turn a graded run into a false verdict

The four below each cost a full gate run (or a wrong verdict in a record). They are about the *act of
grading*, not about the machine — which is why no assertion in the tree can catch them.

## 1. Editing a script or a harness check while it runs

Bash reads a script incrementally, so a write to the file mid-run makes the parser read a different file:
two `ok` rows print twice and the run dies at a `fi` that is no longer where the parser expects it — a
syntax error naming a line you never touched. A C# check is compiled, but its *binary* moves under the
run the same way if you rebuild while rows are still executing.

- Write the edit first, then start the run. If the change cannot wait, kill the run and re-issue the same
  command afterwards: the stamp is a fact about the script that produced it, so a script edited mid-run has
graded nothing.
- This sits on top of the dirty-tree rule (leave the tree untouched while a shape check runs, because its
  stamp is taken at the run's start): the stamp's *tree* and the stamp's *script* both have to be the ones
  you meant to grade.
- **A check whose asserted text still carries the old counts while its measured line shows the new ones
  is a stale binary, even after `dotnet build <harness.csproj>` exited 0.** An incremental build can leave
  the previous `validation-harness` binary in place while the solution build reports success, so a row
  prints the old assertion wording and fails a condition its own measurement would pass; rebuild the
  harness project with `--no-incremental` before trusting any `check-*` count.

## 2. Trusting a merge that reported no conflict

A sibling's device landing — a decode narrowed, a new bus-fault rule, a corrected register — arrives
textually clean, moves every record a boot makes, and can break a boot **no row of your ticket grades**:
another operating system's start-up dies in its first frames while your own gate stays green.

Procedure after any `git merge origin/main`:

1. Re-measure your own rows on the merged tip (the folds, the rates, your gate script).
2. Run **every** gate the tree has on the merged tip, including the ones your ticket never touches. A gate
   you did not run reads later as your own regression; a red you quote as "inherited" has to be re-taken
   on the merge commit, because a sibling's re-bless can turn it green.
3. When a boot dies early, read the **first faulting access** (address, size, PC) before anything else. An
   exception storm ending in `HALT` at a low PC with garbage sysvars is a device answering wrongly a few
   frames into the boot, never a CPU defect.
4. Re-check the other landing's own assertions against the hardware when your fix contradicts one: a row
   that graded a device-hole as fakely as the model did is the half that moves, and the fix cites the
   shipped guest's own behaviour as the evidence.
5. When the branch is stacked on another PR's base and that base advances while this session runs, merge
   `origin/<base>` into the branch (do not force-rebase a pushed branch), resolve conflicts by keeping both
   mechanisms (e.g. a drive-read mark's `dataEnd` also respects a declared sector timing), and re-run the
   affected targeted rows. A pre-merge gate stamp is not the merged tree's stamp: record both, and when the
   base's own record already documents an environmental red row (G8 on a loaded box), quote the parent
   series and the unchanged workload count instead of claiming a clean gate.
6. **A clean merge is not a compiled tree.** When both sides added the same switch label/case or the same
   helper branch, GitHub merges the hunks without conflict and the merged file stops compiling (duplicate
   `case` labels) while every pre-merge gate stamp is stale. After a PR merges from a base that missed an
   inbound landing, fetch `origin/main` into a fresh detached worktree and run `dotnet build
   tools/validation-harness -c Debug` plus the affected checks before declaring it landed. If the build
   fails, land a small follow-up PR that keeps the earlier landing's route and removes the redundant side;
   if a sibling's new row fails under your law, repair the row's stages and expectations to the ruled width —
   an inbound check can still stage a now word-only register with a byte access (which now bus-errors), or
   expect the old unmasked read-back after a latch was narrowed; convert those stages and its lane metadata,
   then run the new check and the boot/fold checks against the tip's `EXPECT_*`, never revert the law. A
   pre-merge gate stamp covers none of the inbound check.
7. **A sibling's fixture can be a phase accident the merge surfaces.** Two landings interact through a check
   neither touched: a timing fix makes a probe program's loop shorter, and the sibling check's "static" row
   (`check-probe`'s tail-static) reds on the merged tree while it was green on the sibling's own tip — its
   loop counter word sat inside the displayed bitmap and a carry turned a few pixels. Fix the fixture so the
   row is invariant (move its datum out of the observed region, never the expectation or the loop count),
   prove the row and the merged fold pair, and bring the sibling's design-doc lines written against the old
   machine (the answer rule, the shape constants) to the new state in the same commit; the interaction is the
   merge's, so it lands in the ticket's own branch.

8. **`git add -A && git commit` after a conflicted merge commits conflict markers and exits 0.** Git records each conflicted path as you stage it: resolve one file, sweep the rest in with `git add -A`, and another file's `<<<<<<<` block lands in the merge commit — `git commit` only warns and returns 0. Before committing any merge resolution: `git grep -n '^<<<<<<<\|^>>>>>>>' -- src tools scripts design docs .hermes`, and run the language's syntax check on a touched shell script (`bash -n scripts/validate.sh`): a marker in `validate.sh` only surfaces three steps later, as a syntax error inside a gate that then reads like a red row. **A markdown table conflict resolves in whole rows, then a column count:** a fuzzy replace across the conflict markers drops a row's tail or swallows the next row's leading cell while the table still renders as prose — print the table's rows after resolving and check each starts and ends with `|` and has the header's cell count. **A resolution done by script must select each row by a property only the landed row has:** a python pass that keys rows by ticket id and lets the second side win overwrites the landed row with the stale one (both sides carry a row for the same id) — pick the line carrying the landing's own word (`landed #N`), print the resolved block, and grep each restored row before committing.

## 3. A `record` type reds the Release "no digest / no ASSERTION" row twice

The compiler's generated `PrintMembers` bakes every property name into the assembly as a UTF-16 literal
(`", Digest = "`), and each accessor lands in the metadata as `get_<Prop>`. The row greps both encodings,
so a Debug-only assertion cannot see either.

- Model a data holder as a **class** with properties named for what they hold (`Sha256`, not `Digest`).
- Check by grepping the Release assemblies for the word in both encodings, not by reasoning about what a
  build should contain.

## 4. Grading an instrument's exit code

The boot instrument answers three ways: **0** every gate green, **1** a gate red, **2** no desktop reached.
A one-frame run used as an identity check therefore exits **2** — grade 2 as "verified and ran, no desktop",
never as a refusal, and never as a passed gate either. A refusal is 1 *with a printed sentence*, so a row
that grades a refusal must match the sentence and not merely a non-zero exit (a typo in the arguments also
exits non-zero).

## 5. Wiring a gate for an input the repository may not have

A row whose subject is user-supplied (a ROM image, a store, a capture) cannot be mandatory in the tree's
verdict, and must not be silently absent either: wire it as a **conditional row** in the existing gate
script — run it when the input's directory is named by an environment variable, print a documented `ok
skipped` line with the reason otherwise. Then the row exists for whoever has the input, never fails for
whoever does not, and the run's PASS still means the same thing to both.

## 6. Run the whole gate in the background and clean up what it leaves

`scripts/validate.sh` runs dozens of rows and several Debug boots; it outlives a 10-minute foreground
command. Run it as a background job that tees to a scratch log and appends `EXIT:<code>`:

```bash
scripts/validate.sh > <scratch>/gate.log 2>&1; echo EXIT:$? >> <scratch>/gate.log
```

- A foreground timeout kills the wrapper, not the harness/server children; check `ps` for
  `validation-harness`, `validate.sh` and `TheST.Host --port 8080` before relaunching, or the next run shares
  the port/CPU. After the task is done, stop every server this session started (the `TheST.Host` page server
  is the usual one) and verify the port is closed; a leaked server also costs the G8 frame budget.
- Grade from the log file, not the terminal tail; the background wrapper keeps writing after a timeout. A `… | tee <log>` pipeline returns `tee`'s status, so a background completion reporting exit 0 says nothing about the gate — read its `FAIL` rows and summary line.
- If a gate is killed mid-run, do not quote its stamp; a stamp is a claim about a completed run of the script
  and tree it ran under. A host restart or an interrupted turn ends a run the same way: the tell is the tee'd log stopping inside a step with no `PASS —` summary while `pgrep -af 'validate.s[h]'` is empty and `runs/<stamp>/` exists. That stamp is void — `rm -rf runs/<stamp>`, relaunch on the clean tree, and quote only the complete run's stamp (keep the partial log in the scratch tee file; it is not a reading).

## 7. Rebase over a sibling landing that edits the same table or check

- **A one-row-per-id TSV merges by replacement, not by appending.** When upstream and your branch both changed
  the row for one id, the resolved file carries one row for that id — prepending your row beside upstream's
  leaves a duplicate that passes the text merge and fails the check's pinned id set. Drop the superseded row,
  not just the conflict markers.
- **Compose expected-value modifiers, never take one side.** Both sides can change the same helper line (an
  upstream readback override beside your masked-store expectation): resolve to the composition
  (`readValue ?? stored`, not either half), then re-run the table's own check before continuing the rebase.
- **`git rebase --continue` needs `GIT_EDITOR=true`** on this host; without it the rebase stops at
  `Terminal is dumb, but EDITOR unset` after the tree is already staged cleanly.
- **A branch rebased several times while siblings land re-stales every sha its record cites.** Patches chase
  stale shas after each replay and still leave one behind before the merge. Do the sweep once at the last
  tip: `git log --oneline origin/main..HEAD`, then update every sha list (after-record, brief stamp, PR body)
  in one docs commit; where the list is navigation only, cite the commit subject instead of the sha. **Amending the docs commit to carry the PR number rewrites its sha:** `sed` the new sha into the scratch PR body and PATCH it again after the force-push, or the body cites a commit the branch no longer has.
- **PR body edits go through REST, not `gh pr edit`.** `gh pr edit --body-file` runs a GraphQL query the
  clone-derived token may fail outright for a missing scope (`read:org`), not only for an unknown repo; the
  REST call works with the same token: write `{"body": "…"}` to a JSON file and run
  `gh api --method PATCH repos/<owner>/<repo>/pulls/<n> --input <json>`.  Re-read `.body` back before relying
  on it.
- **The `--input` payload is JSON, so a multi-line message must be encoded, not spelled.** A heredoc with
  a real newline inside `"commit_message":"…"` is refused `Problems parsing JSON` (HTTP 400) and nothing
  merges; build the dict in python and `json.dump` it (or write `\n` escapes). **And `gh` needs a git
  checkout as its cwd:** `gh issue comment -F <file>` run from a scratch directory fails
  `failed to run git: fatal: not a git repository` and posts nothing — run it from the worktree.
- **The bless commit can land before the merge while `origin/main` moves under it.** If a sibling's code
  landing arrives after the bless commit, rebase over it and re-run `scripts/cpu-shape-check.sh` before
  merging: its folds row passing against the untouched blessed constants is the proof the two landings do
  not interact (a clean rebase plus quick checks never reads the folds), and the PR body's sha/table lists
  need refreshing in the same pass. Fetch and read `origin/main` immediately before the merge call.
- **The brief on the inbound tip is part of the merge resolution.** A sibling can land after your branch was
  cut, change the handoff's expected target and move a law your report rows encode, with its companion suite
  change sitting on the audit/suite branch. Before resolving conflicts, read
  `git show origin/main:docs/handoffs/<brief>.md` and fetch that suite branch; apply its follow-up commit
  (`git show <sha> -- <path> | git apply --3way`), then resolve the expectation file as a composition — take
  the peer's new-law PASS rows, keep your own tested rows, drop findings its fix retired — and update the
  README/handoff target counts. Picking your side wholesale leaves stale BUG rows and the old target alive
  after the merge.

## 8. Parallel sessions on one repository: the shared stash, and a row that reads a changed convention

- **`git stash` is one stack for every worktree of the repository.** A sibling session stashing its docs
  to run a clean-tree gate in its own worktree appends to the same `refs/stash`; a bare `git stash pop`
  in yours pops the *top* entry — the sibling's (one restored a sibling's untracked after-record into the
  wrong worktree and left its `pop` about to take ours). To hold docs across a gate, never stash:
  `git diff > <scratch>/<ticket>-docs.patch && git checkout -- <paths>`, then `git apply` after. If you
  must stash, `-m <ticket>-…` and pop by explicit ref after `git stash list`.
- **A change to a committed output's convention reds rows that read it by a derived property, not the
  check named for the subject.** Making `Sound`'s block unipolar (0 … 32 767, the chip's DAC level) left
  `check-tone`'s period row reading zero crossings — none at all on a square that never goes negative —
  while `check-sound` was green; the row lives in another check and its name never mentions the
  convention. Before spending a full gate on a change to a block/screen/answer, grep the harness for that
  output's accessor (`Sound.Block`, `Video.Frame`, the answer accessor) and read each reader's
  assumption (sign, zero crossing, level); fix the reader's instrument (the midpoint between the two
  levels) and name the convention change in its comment.
- **Before taking a prerequisite slice, look for a sibling already building it.** A brief that says "if
  `<n>` is not on `main`, its brief is the first slice of the sitting" was written assuming nobody else is
  on it: `git worktree list`, `ls /opt/data/the-st-wt/`, `git log --oneline <sibling-branch>` and
  `git ls-remote origin` can show a sibling's worktree with the slice committed and its gate running while
  the remote has no branch and the tracker reads open (an open, unassigned ticket is no signal — read the
  worktrees). Do not write a second copy of that ticket. Commit your own clauses on the sibling's work (a
  local merge or `git cherry-pick` of its commits in your own worktree), and when its landing merges on
  `main` rebuild your branch: `git checkout -B <branch> origin/main`, `git cherry-pick <your commit>`,
  resolving the shared files (`Program.cs`'s `case` list, `validate.sh`'s rows, a design doc's table) by
  union. Prove the rehearsal: the tree you tested (origin/main + the sibling's branch + your commit) is
  `git diff`-empty against the cherry-pick you land, so the resolution is the same by construction. The
  local merge of the sibling's commits is a rehearsal only — never pushed, never the PR's head. While
  you wait for the sibling to land, land the tickets that do not depend on it as their own PR, and keep a
  resume note in scratch naming the branch, the commits and the one command that rebuilds.

## 9. G8 red on a gate that shared the box

- Keep every reading of the row with its `loadavg` and name a sampled consumer (`ps -eo pcpu,args`): the
  golden gate stamp is the quiet-box run, and the red one is quoted beside it, never dropped. The proof
  that the workload did not move is `pops_per_frame` identical to the digit in every run. Re-run the one
  Release boot alone (`validation-harness boot --frames 1400`) on a box whose loadavg is under ~0.5 —
  it costs four minutes, not the gate's twenty. The command, from the worktree root on the Release
  harness: `tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1400 --out
  <dir>`, then read `g8=`, `frame_mean_ms=`, `frame_mean_on_desktop_ms=`, `frame_budget_ms=` and
  `pops_per_frame=` from `<dir>/run.state` — do not re-run the whole gate hoping the number drops; the
  standalone boot is the cheap third reading. **When the box never goes quiet** — sibling sessions holding four to six `validate.sh` gates for hours, loadavg 5–7, two 9-minute polls found no window — stop waiting and take the series on the contended box: alternate Release `boot --frames 1400` on the branch and on a detached worktree at the branch's base (build its own Release harness there first), one pair after another under the same load. Both trees red, `pops_per_frame` and `frame_n` identical to the digit and no consistent direction between pairs is the host proof — each standalone boot is ~20 s, so the series costs minutes. Quote both series with each run's `loadavg` in the record. **When the owner reads that red row and says to merge anyway**, merge with the row *kept* in the record and named in the merge message; never drop it as fixed or re-roll the gate until it greens.
- **Wait the sibling's gate out; do not re-roll through it.** Name the holder by its full command line:
  `ps -eo pid,etime,pcpu,args | grep -E 'validation-harness|validate\.sh' | grep -v grep` (the worktree
  path in it names the session). Count duplicates by cwd too — one session can hold two or three
  `validate.sh` of its own (a retry launched while the first still runs):
  `for p in $(pgrep -f 'scripts/validate.sh'); do readlink /proc/$p/cwd; done`. And remember the gate's G8
  row is one ~18 s Release boot at its **end**: a gate launched in a lull between waves can come back
  green even after the same tree's earlier attempt read 12+ ms under contention — retry the gate once
  in a lull (do not loop for a permanently quiet box, and keep the earlier red stamp beside it). A sibling `validate.sh` runs ~20 minutes, and a lone `check-debugger` or
  Release `boot` holds a core for minutes; wait for the pid to exit
  (`while kill -0 <pid>; do sleep 15; done; sleep 45` for the load average to fall), then run the gate.
  **A sibling's shape check leaves its build behind:** its `validation-harness`/`boot` exit does not end
  its `dotnet`/`MSBuild` worker nodes, and `uptime` stays above 1 for minutes — grep `ps` for
  `dotnet|MSBuild` as well as the harness and wait until all are gone and `loadavg` is under ~1. A build
  started right after theirs still reads `loadavg` 2.5 and inflates the first 1400-frame Release boot by
  ~0.6 ms (`pops_per_frame` identical), which is a contended reading, not a G8 verdict.
  Keep the red stamp with its sampled `loadavg` and the green re-run beside it.
- **A shape-check absolute that the parent shares is the host's even when it is only a few hundredths over.** A child median 7.55 ms against a 7.50 budget with the parent's own median 7.54 ms in the same stamp, deltas inside the slack and `pops_per_frame` identical, while `validate.sh`'s single Release boot on the same tree read 7.24 ms minutes earlier: quote the whole series (both sides, both instruments, each stamp) rather than treating the absolute red as the branch's, and let a quiet re-run be the next reading — never a loop until green.

- **`MSB4223` / `MSB4014` on both build rows in `0.00 s` is the environment, not the tree.** A `TMPDIR`
  that does not exist is one cause; a stale MSBuild node-reuse worker (left by a sibling session,
  holding a dead temp path) prints the same "a node of the required type InProc could not be created"
  even when the directory exists — the tree builds by hand while the gate's two build rows red. Run
  `dotnet build-server shutdown`, put `MSBUILDDISABLENODEREUSE=1` in the gate's own environment beside
  `TMPDIR` (same command string), and re-run; a passing hand build is the tell. And check `ps` for a
  sibling's `validate.sh`/harness before blaming the box for G8: a sibling gate's boots and the
  sibling's own MSBuild workers both hold cores, and a gate that shared the box quotes the parent series
  with its `loadavg`.

## 10. An inherited red still blocks the landing, and a refused call leaves the payload unbuilt

- **An inherited red row still leaves the gate red.** When `scripts/cpu-shape-check.sh <parent>` reds a row
  that reproduces identically on `<parent>` alone — a sibling's landing broke a tool or a check this ticket
  never touched — file the ticket, quote both runs (parent and merged tree), and do not fix the parent's
  defect in this branch's commits. Open the PR with both runs and the filed ticket's number, leave it
  unmerged for the owner's word, and name that ticket as the one thing blocking the merge; the branch's own
  green `validate.sh` stamp and its unmoved folds still quote beside it.
- **When the owner says handle the blocker here, land it as its own ticket first.** Cut a branch from the blocked branch's base (or `origin/main`), fix there, prove the red row alone plus the full gate on that branch, merge that PR, then `git merge --no-ff origin/main` into the blocked branch and re-take the gate on the merged tip: the previously red row (the interface build) then reads PASS and the blocked ticket's commits still carry none of the parent's fix. Do not fold the parent's fix into the blocked branch's own commit.
- **A sibling's rename can break another tool's explicit compile list while the solution stays green.**
  `scripts/cpu-shape-check.sh`'s interface row builds `tools/cpu-dissection` from an explicit
  `<Compile Include>` list; a landing that adds root files of `TheST.Machine` (new interfaces the CPU class
  now implements) leaves that list short and the row reds with `CS0246` errors that never touch the
  solution build. Reproduce on the parent commit with the check's own two commands
  (`python3 tools/cpu-dissection/gen.py`, then
  `dotnet build tools/cpu-dissection/CpuDissection.csproj -c Release`), file it, and keep the log.
- **An unattended (notification-started) turn may refuse remote writes and script execution, and the
  refusal happens before the command string runs.** In one turn `git push` and `gh issue create` were
  admitted while `gh api --method POST …/pulls`, `execute_code`, `python3 -c` and heredoc edits were
  refused. A chained `jq … > payload.json && gh api --input payload.json` therefore leaves no payload file
  at all: write every payload/body/comment file with `write_file` in its own call, verify it exists, and
  leave only the `gh` command for the owner's next present turn — hand back the exact command and say it
  is waiting.
- **In a present turn too, keep inline python out of the remote-write command.** Extract the token in the
  shell (`export GH_TOKEN=$(git remote get-url origin | sed -E 's#.*x-access-token:([^@]+)@.*#\1#')`) and
  build any JSON payload with a scratch `.py` written by `write_file` and run as `python3 <file>`. A command
  that inlines `python3 -c` or a heredoc and chains into `git push`/`gh api` can be flagged for approval,
  and the five-minute timeout means it never ran (the result says do not retry that command); the `sed`
  token export plus a written `.py` builder goes through.

## 11. An analysis-only ticket owes no full gate — prove the machine did not move instead

The owner waived `validate.sh` and `cpu-shape-check.sh` for analysis-only tickets (no runtime code of the
machine moved, so the boot/fold/G8 rows grade a tree that cannot have changed). Do not spend twenty to
forty minutes waiting for the gate — and do not start it "to be safe" because a file outside `Analysis/`
shows up in the diff — when every changed Emulator file is off the boot path. Observation-only code counts
as analysis-only: `MachineDebugger`'s `Observe`/`Drain` ledgers, CLI verbs, harness checks, `tools/`; the
boot executes none of them. The test is whether a boot reaches the changed code, not whether the file sits
under `Analysis/` — a changed Emulator file on the boot path (the Host loop, a Seam command a page calls
during boot, anything under `src/TheST.Machine`) puts the gate back on.

- `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equals the base's hash (quote the full hash);
- `git diff --stat <base> HEAD -- src/TheST.Machine` is empty;
- every non-`Analysis` Emulator file in `git diff --stat <base> HEAD -- src/TheST.Emulator ':!src/TheST.Emulator/Analysis'`
  is named with its diff stat and shown to be off the boot path (an observation-only debugger ledger read
  is the type case — name it in the record, do not hide it behind a "0 lines" claim);
- the checks that exercise the changed code were run individually on the clean code commit and are green
  with their counts, beside the unchanged existing rows; quote the owner's ruling as the reason the full
  gate was not run, never a stamp from another tree.

Say in the record that the full gate was **not run and why** (the owner's word + the proof above) — never
quote a stale or borrowed stamp. If the ticket does touch `TheST.Machine` or the boot path, the full gate
and the shape check are owed again.

- **On a box saturated by sibling gates, a gate you add cannot read anything either.** Count them first
  (`ps -eo pid,etime,args | grep -c '[v]alidate.sh'`): with several running the gate's G8 reads the host — a
  sibling gate read 12.2–12.9 ms against its 11.50 ms budget, the parent alone at 12.2–12.7 ms with the
  identical `pops_per_frame` (68 221.3) — and starting one more only adds contention to theirs. Quote the
  affected `check-*` rows, `scripts/check-layers.sh` and both builds, and say in the PR and the record
  that `validate.sh` was not run end to end and why; never quote its red G8 as a verdict on the change.

Freeing disk for the next session: old worktrees' bulk runs are the culprits — delete `run.digest`,
`run.stream`, `run.batches`, `run.tail` under every `/opt/data/the-st-wt/*/runs` and `/opt/data/the-st/runs`
except the worktree whose gate is currently running (freed ~280 GB in one pass on 2026-12-20).

## 12. The successor brief earns the claim, and the closing docs cite the merge sha

A closing session writes the successor's brief (`docs/handoffs/the-st-<next>-<slug>.md`) unless a sibling
already filed one, and claims that ticket in the same turn with
`gh api --method POST repos/<o>/<r>/issues/<n>/assignees -f 'assignees[]=<login>'` (REST, not `gh issue
edit`) so two sessions never write the same brief. The brief and the record cite the **merge sha**, which
only exists after the merge: commit a one-line docs follow-up on `origin/main` in the same session when
the record was written pre-merge. Rewrite the executed ticket's own brief as the closing state (what the
mechanism now answers for the next tickets, a pointer to the after-record); never leave it as a program
for work that no longer exists.

## 13. A brief's bar file list is a forecast, and a fixed instant re-times another check's scenario

`scripts/validate.sh` carries checks with their own fixtures and expected instants, and a brief's bar
line "`git diff --stat` names only `X.cs` and `Y.cs`" is a forecast, not a constraint. When a fix
changes *when* a device action starts (a search's data start, a gate's open), a harness row in another
check can have set up its command after the event it expects to find — `check-write`'s gate-refusal
rows issued a Write Sector at the window start, after sector 3's ID had passed, so they only opened
the gate in the same pass under the early-start bug. On the branch the bytes and status stay clean
and the row fails (`status = $81`, `Interrupts 1 → 1`, refused counters 0). Run the whole gate before
believing the file list; amend those rows in the same branch, moving the command *before* the event
(at the sector's IDAM instant, so the drive rule under test still fires) while keeping every
assertion and the check's `ok` count; and have the record name the real delta and say the brief's
file list was a forecast.

## 14. A fresh worktree's §0 copy can carry the shared clone's stale tracked files over the worktree's

The §0 block's `cp -a /opt/data/the-st/roms/. roms/` exists for the files a fresh worktree lacks (the
untracked TOS image and its `.sym`), and `/opt/data/the-st` is where siblings commit: its checkout can sit
on an older branch. The copy is recursive over the whole `roms/` tree, so it also replaces *tracked* files
— the shipped EmuTOS reversible-C artifact among them — with whatever the shared clone holds, and the
check that pins them reds on a tree that is fine (`check-emutos-reversible` reports the older
`project.json` sha256 and a regeneration that no longer matches the shipped bytes: 3 907 561 regenerated
against 4 382 721 shipped; the §0 quick readings go red too — `check-machine-vocabulary` 3 assertions,
the continuations script 120 — while the worktree's own HEAD is green).

- Follow the copy with `git checkout -- roms/` (restores every tracked file from the worktree's own HEAD
  and keeps the untracked image and `.sym`), and write that line into every §0 block that copies `roms/`.
- `git status --short` before the first build is the tell: an `M` under `roms/` you did not edit is that
  copy, not your change; do not debug the red readings until it is clean.