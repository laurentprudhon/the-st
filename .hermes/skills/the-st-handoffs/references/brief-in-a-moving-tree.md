# Writing and landing a brief while `origin/main` moves under it

A brief takes minutes to write and `the-st` runs sibling sittings on one host: the tip can move
several times between the first reading and the merge call. The drift, and its repairs.

## A code landing inside the window forces a re-take (a docs-only delta does not)

- Take the readings on the sha the header names, then re-fetch immediately before the commit. If
  `git diff --stat <old-sha> HEAD` touches only `docs/`, keep the readings and say "sources
  unchanged above `<old-sha>`".
- A **code** landing is the other case. It can:
  - move a check's `ok` count (rows added by the landing): re-run the readings;
  - shift every line number a brief cites in the file it touched — harness check files grow at the
    tail and at the end of their sections: `grep -n` each cited symbol again, never trust the old line;
  - add a check or a script to the bar: re-run the bar loop and quote the new row.
  - change a *check's acceptance rule* for a file your ticket edits, not only its `ok` count: a new
    citation/guide check can start grading every fenced block in a new form and red fences your work
    never touched. After merging `origin/main`, run the brief's checks *and* any check the sibling
    touched on the merged tree; re-take those files in the new tool form and re-cut a pinned count
    the format change moved (removed listings carried address tokens) by pinning the new structure
    beside the threshold. Counts add across the merge — re-run the check rather than reusing the
    brief's arithmetic.
  Re-run §0's block in a fresh throwaway, rewrite the sha, the counts and the cited lines in the same
  edit, and only then commit. A header that claims a sha the tree has left reports counts that are
  nobody's.
- The same move happens at the merge call: `git fetch` and `git log --oneline -1 origin/main` before
  the merge — if the tip moved with code since the readings were taken, either re-take or say in the
  PR body which sha each number belongs to.

## Sibling briefs and closed tickets

- Check the ticket's state before writing: `gh api repos/<owner>/<repo>/issues/<n> --jq .state`. A
  closed ticket gets no new brief — its file on `main` is a closing state, or its residue names the
  successor.
- Check the briefs directory by ticket number, not by your slug:
  `git ls-tree --name-only origin/main -- docs/handoffs/ | grep 'the-st-<n>-'`. A sibling's brief for
  the same ticket may carry a *different* slug beside yours (`the-st-<n>-<theirs>.md` next to
  `…-<yours>.md`). When one is on `main` before you commit, delete your draft and keep theirs — a
  second file under a second slug is two authorities whatever its header admits.
- A sibling can land its brief *and* its code between your first and second fetch; `gh pr list --state
  open` may be empty while a branch `origin/<n>-…` exists (`git branch -r | grep -E 'origin/<n>-'`) —
  an open ticket with a branch and no brief is a sibling's work in flight, not a candidate.

## The bar starts from the gate's verdict on `origin/main`

- **Run the ticket's own gate on `origin/main` before writing its bar**, and quote any pre-existing
  failure verbatim with its cause and its one-line fix (a register row missing from a generated copy, stale
  rendered appendices → run the regenerate command). A bar that reads green over a tree that is already red
  sends the sitting into someone else's defect and makes its own pass look like it broke the gate.
- **A red gate has its own owner unless the brief names it.** Do not fold an unrelated fix into your
  ticket's commit uninvited: record the cause and the fix in the brief's record (or file it), and say in the
  brief whether the ticket takes it.

## The §0 throwaway: remove the branch too

§0's own first command is `git worktree add -b <branch> <path> origin/main` — the next sitting's first
command. After a verification run, remove the worktree **and** delete its branch
(`git worktree remove --force`; `git branch -D <branch>`): a leftover branch makes §0 fail at line one
for the next session, and a second run in your own session hits the same wall.

## Editing the brief: the `patch` tool, not a python heredoc

Text edits to a brief go through the `patch` tool (or a full `write_file` after a full `read_file`).
A `python3 - <<'EOF'` heredoc in the terminal is script-via-heredoc: the command guard flags it and its
approval prompt can hold the turn for minutes with the replace never run — a bulk edit that was going
to fix a dozen lines leaves all twelve intact. One `patch` per distinct string, several `patch` calls
in one tool batch.
