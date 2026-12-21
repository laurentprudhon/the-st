# Landing hygiene — staging a rebased branch on a moving `main`

`main` moves under a ticket branch constantly (several sessions land in a day). Every trap below produced
a **green gate over a wrecked or stale tree**, so each check is worth doing before every push.

## 1. `git add <dir>` after a rebase deletes what upstream added there

A branch rebased onto an older `main` keeps its own, older copies of files the newer `main` had changed or
added. Stage by directory (`git add src/ tools/ scripts/`) and git records those files as **reverted**, and
files that exist only upstream as **deleted**.

Observed once in full: a landing staged `src/` and `tools/` from a tree rebased onto a `main` two commits
old, and the push deleted a harness check file, its step in `scripts/validate.sh`, its dispatch in
`Program.cs`, and another branch's lines in three files. `validate.sh` went **green** — because the row that
would have failed was the row deleted. Nothing in the gate names the steps it no longer runs.

**Rules**

- After any rebase onto a moved `main`, read `git status` and look for `D` rows before committing.
- Stage the files you mean; avoid whole-directory staging on a branch that has been rebased.
- Check the landing with `git diff --name-status <main-tip>`: an `A` or `D` row you did not intend is
  another session's work.
- After pushing, `git merge --ff-only <sha>` in the shared checkout and read the file list git prints —
  a `delete mode` line means the push removed something.

## 2. Repairing a sweep must not throw your own work away

`git checkout <main-tip> -- <file>` for every file that differs restores the *other* session's version and
**discards your edits** to the same file. Looping that over "every file the other side touched" therefore
undoes the landing you are repairing.

The repair is a three-way merge, per shared file:

```sh
git show <old-main>:$f    > /tmp/base      # their side's ancestor
git show <your-commit>:$f > /tmp/ours
git show <their-tip>:$f   > /tmp/theirs
git merge-file -p /tmp/ours /tmp/base /tmp/theirs > $f    # exit 0 = clean, n>0 = n conflicts
```

Files only the other session touched are restored verbatim by `git checkout`; files you both touched come
out merged. Then rebuild, re-run the gate, and confirm `git diff --name-status <their-tip>` shows **only
modifications** — no `A`, no `D`.

## 3. Record the repair where the other ticket can see it

A closed ticket whose work briefly vanished from `main` must carry that fact, or a later session reads a
history in which its check never ran and trusts it. Comment there with what was removed, what restored it
(the sha), and the re-verification (the check's row and the run stamp).

## 4. A fresh worktree has no corpus, and the gate says so the wrong way round

`git worktree add` gives a clean tree with no `tests/680x0/mame/` and no `tests/680x0/clk/` — both are
git-ignored and live only in the shared checkout. `scripts/cpu-shape-check.sh` then prints
`corpus mame | not run | … | FAIL` and exits 1 while every other verdict is PASS, which reads like a
regression and is not one.

```sh
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
```

Do it *before* the first shape run, not after a red one. The same applies to any check whose row reports
`not run` rather than a count: an absent input is an environment fact, never a verdict, and the ticket's
record must say which of the two it was.

## 5. `main` can move between the gate and the push

The gate grades a **sha**; the push needs a fast-forward onto whatever `main` is when it is issued. When a
sibling session lands docs while you are grading, `git push <sha>:main` is rejected (`! [rejected] … behind
its remote counterpart`) on a tree with nothing wrong with it. Fetch, read the inbound range, merge — never
rebase (a rebase rewrites the shas every stamp, ticket comment and record already cites):

```sh
git fetch origin && git log --oneline HEAD..origin/main
git merge --no-ff origin/main
git diff --stat <the-sha-the-gate-graded> HEAD -- src/ tools/ tests/   # empty ⇒ same tree, same rows
git push origin HEAD:main
```

- **An empty diff over the graded paths is the proof that no re-grade is needed**, and it belongs in the
  merge commit: the gate's rows are facts about `src/`, `tools/` and `tests/`, so a docs-only inbound merge
  cannot change them. Re-running a three-run G8 series "to be safe" buys a fresh host reading and nothing
  else.
- **Anything else in the inbound range — a chip, a harness row, a golden — needs the rows re-run.** The
  merge is a third tree whose folds are neither parent's.
- **Re-check the box before the merge-verification boot.** The session that pushed docs may be running a
  harness too; the fold boot is cheap but not immune, and its pair is the merge's whole proof.

## 6. The CLK row is a diff between two trees, never a count

The campaign's second row reads "`--corpus clk` state N, its red set identical record for record to the
parent's". A matching *count* does not prove that: two trees can pass the same number of records while
failing different ones. Diff both artefacts, on both trees, with the same configuration:

```sh
$H cpu-tests --corpus clk --dir tests/680x0/full --quiet --out /tmp/clk-a.txt --failures /tmp/clk-a.tsv
$H cpu-tests --corpus clk --dir tests/680x0/full --quiet --out /tmp/clk-b.txt --failures /tmp/clk-b.tsv
diff /tmp/clk-a.txt /tmp/clk-b.txt && diff /tmp/clk-a.tsv /tmp/clk-b.tsv && echo IDENTICAL
```

`--out` is the per-file table and `--failures` the per-record detail (20 a file): **diff both** and quote
"0 differing lines" — that is what "record for record" means. The parent side is one `git worktree add
--detach <dir> <parent-sha>` plus a Debug build (~1 min), and the corpus runs about a minute each way. The
CLK corpus is convention-red by design, so its count is not a bar — its red set is the whole witness.

- Point `--dir` at the **shared** checkout's corpus when running from a worktree: it is git-ignored and a
  fresh worktree has none.
- Run both sides in the **same configuration**. A Debug/Release mix changes which assertions fire and can
  move the red set for a reason that has nothing to do with the change under test.
