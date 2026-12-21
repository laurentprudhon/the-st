# Moving a family's call sites (the bulk refactor)

The campaign does this repeatedly: one ticket retires a vocabulary and N call sites move to the new
primitives (a 32-bit op becomes two cells, a `_d[…] =` becomes a port, a `kind` enum becomes a row). The
shape below is what keeps a 60-site edit reviewable and provable.

## Procedure, in order

1. **Census first, by exact pattern, and write the numbers down.** `search_files` the old spelling and
   record the per-file counts. That census is the acceptance test at the end: it must reach 0, or the
   number you predicted and can explain.
2. **Replace with count-asserted string replacement inside `execute_code`.** One helper per edit:
   `assert src.count(old) == n` before `src.replace(old, new)`, and a single `open(path, "w")` at the end of
   the cell. A failed assertion writes nothing, so the tree is never half-migrated; fix the anchor and
   re-run. **Do not use `sed -i`**: no count check, no atomicity, and a pattern that matches one site too
   many is a silent corruption.
3. **Anchor uniquely, and print which method you are in.** Identical call shapes repeat across families, so
   anchor on the enclosing signature or an adjacent doc line; when the anchor is an index, print
   `path[:i].rindex("async SimTask", 0, i)` (or the C# equivalent) before editing so you know which one it
   took.
4. **Build (0 warnings) → corpus → folds → commit the slice.** The corpus is ~10 s and is the only witness
   that matters; the fold pair proves the boot still reaches the desktop.
5. **Shape check when the slice adds a call or a hop to a hot path** — separately, and quoted as its own
   row. Naming-only slices do not need one.
6. **One family per commit.** A red record 400 sites after the mistake is a search, not a fix.

## Traps, each with its mechanism

- **An index slice takes its neighbours with it.** Deleting "from the doc comment of X to the end of Y" by
  `s.index`/`s[begin:end]` swallowed two enums declared between them (the next build: `CS0246` on both).
  Print the removed text's first line, last line and length, and assert on them, before writing.
- **Collect every span from the original text, then splice backwards.** Applying spans found by
  `re.finditer` in a loop while the string is being truncated between them deletes whatever slid into the
  old offsets: one pass took an `if (...) {` and half a comment with it. Build the `(start, end, indent)`
  list against the untouched `src` first, then apply it in reverse order in one go.
- **A regex for a call site must survive a wrapped call.** `BcdCore\(([^\n]*?)\)` matched 2 of 6 sites
  because four of them wrap after the first argument; use `(?:[^()]|\n)*?` and `assert n == expected`
  before the single `open(path, "w")`. The assert is what keeps a half-matched rewrite off disk — the
  count in the cell's own print is the diagnostic, not a nuisance.
- **Reuse the target line's own leading whitespace when generating replacement lines.** Capturing an
  indent from a *different* line of the match (the call, not the statement it follows) produced 24-space
  indents in a 12-space block: it builds, so only a diff read catches it.
- **When a bulk transform goes wrong, restore and redo — do not repair the wreckage.** `git checkout --
  <file>` to the last commit and run the transformation again with the lesson applied; the slices already
  committed are untouched, and a repaired file is a file nobody can diff against a known-good shape.
- **Deleting a helper is not done at its definition.** Its doc comments and the comments at other sites
  still name it, and a later grep for the retired name then reads as "still alive". Grep the retired name
  across the whole CPU directory after the slice; the only allowed hit is one that explains the history.
- **A new method cannot take an existing type's name** (`CS0102: the type already contains a definition`).
  Check the tree for the name as a type before choosing it; the tree's own vocabulary is usually free
  (a `…Wide` for the 32-bit form, not another `AluLong`).
- **The failure file is the fastest bisector**: `cpu-tests --failures f.txt`, then
  `awk -F'\t' '{print $1}' f.txt | sort | uniq -c | sort -rn` names the opcode file before you read a single
  record. One wrong half of a 16-bit latch read as **3 047** MULU/MULS records and nothing else.
- **A mechanical-looking edit can still change arithmetic.** A rename that re-derives a mask, a width or an
  operand order is a semantic change: keep the computation byte-identical in a rename slice, and put the
  arithmetic change in its own slice with its own witness.
- **Zero warnings is part of the build**, and an unused local is `CS0219` — a migration that orphans a
  `kind` local must delete it in the same slice, or the build is "successful" with a warning that hides
  the next one.
- **Committed is not the same as correct**: commit each verified slice immediately (a sibling session's
  `git commit -a` will sweep uncommitted work into its message), and stage explicit paths — the worktree's
  `research/vendor` symlink is not git-ignored and `git add -A` takes it.
