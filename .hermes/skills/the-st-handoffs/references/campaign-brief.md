# The campaign brief — one campaign ticket, its first sitting; and §0's quick readings

When the owner asks for a ticket and a handoff file for a multi-sitting goal ("reverse-engineer the
whole title … and the goal of the set is a repeatable process"), the ticket is the **campaign**
(deliverables D1…Dn, the measured state table, the campaign rules, the analysis-only gate) and the
brief is the **first sitting's program** plus the campaign map: a slices table
(`slice | the ask | witness each`), the line "this sitting takes S1 only", and the protocol — the
sitting that lands a slice files the next ticket and its brief and claims it
(`gh issue edit <n> --add-assignee @me`).

- **Create the issue first; the brief's filename carries the number.** `gh api --method POST
  repos/<owner>/<repo>/issues --input <payload.json>` with `assignees: [<owner>]`, read `.number`, then
  write `the-st-<n>-<slug>.md`. A body drafted before the number exists keeps a `<n>` placeholder:
  `gh api --method PATCH repos/<owner>/<repo>/issues/<n> -F body=@<file>` replaces it the same turn,
  so the ticket names the real brief file.
- **The brief is the first sitting, not the campaign.** The ticket body holds the full scope; the
  brief's asks are what one session can land, cheap-first, with a witness each; the later slices sit
  in §2 as a map the sitting files as tickets (and the record says what was filed).
- **Remove §0's throwaway worktree and its branch.** After running §0 verbatim,
  `git worktree remove --force <path>` **and** `git branch -D <n>-<slug>`: a leftover branch makes the
  next session's `git worktree add -b <n>-<slug>` fail, and the brief is the one place that names it.
- **Time every check you put in §0's quick readings; a table-shaped name can boot the machine.**
  Analysis checks run in under a second (`check-volume`, `check-disasm`, `check-reversec`,
  `check-st-calls`, `check-assets`, `check-trace-diff`), the probe check is ~25 s, but a row whose
  name reads like a lookup (`check-input-map`) boots EmuTOS and takes minutes — a §0 loop over them
  silently hangs. Run each candidate once, quote its own count (`grep -c '^  ok  '`) and say which
  checks were left out because they boot.
- **Run §0 verbatim in a throwaway worktree, then clean it up** — worktree, its branch, and the
  scratch `TMPDIR` the block creates; a `-b <n>-<slug>` branch left behind is the next session's
  `worktree add` failure.
