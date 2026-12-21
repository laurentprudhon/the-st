# The book gate: what it checks, and the four ways it goes red

`scripts/verify-book.sh` is the mechanical half of the book's rules — provenance lines, resolvable paths,
model tables, the register's copy, generated appendices, and its own fixtures. When it is red, the message
names the class; this file is the class-to-fix map, plus the two generator traps that make a green run lie.

## Read the message's prefix — each is a different repair

| prefix | what it means | the repair |
|---|---|---|
| `paths: <p> does not exist` | a backticked path the chapter cites is absent from the tree | cite what exists: a git-ignored input is cited by **the script that fetches it**, never by its path |
| `model-table: code <f> does not exist` | a Part-4 row's `code` cell names a file that was deleted or renamed | find the file the behaviour now lives in, **then re-read the row's state** — see below |
| `model-table: declared <x> is not one of …` | the `declared` column has a closed vocabulary: `—`, `scope`, `code to follow`, `by ruling`, `record open` | use one word of the five; put the explanation in the prose above the table, not in the cell |
| `register-copy: row <id> is <state> in the register and not in this section` | the chapter that mirrors the register is missing a row, or prints a settled row as a question | add the row to the right table (open / unmeasurable / tasks) and to the register's own `## 10` list if it is open; fix the renderer if the row exists and still does not print |
| `stale: <appendix> — run book/tools/render-appendices.py` | a generated appendix is behind its source | run the renderer, then re-run the gate |

## A row's path and its state age together

A model table written while a part was stubbed says `stubbed` and names `Stubs.cs`; once the part is built the
file is gone **and the state word is a false claim about the machine**. Replacing the path and keeping
`stubbed` produces a table that passes the gate and misdescribes the model. For every row you touch: read the
file the behaviour now lives in, confirm the state from what is there (a `modelled` claim needs the register
file, the counter or the routine to exist), and move the row's register ids and `declared` word with it.

## Two renderer traps, both invisible in a green run

- **A composite state cell is classified by its first word.** A renderer that scans a state list and takes the
  first match in *its own* order turns `` `documented` + `derived` `` into `derived` — that is, a settled row
  printed as a task, and a register copy that disagrees with the record. Take the state word with the smallest
  index **in the cell's text**, not the first in the constant list.
- **A row whose group has no heading is counted and never printed.** Renderers group rows by the first letter
  of the id against a prefix table; add a section to the register with a prefix the table does not carry and the
  totals rise while the section prints nothing. Any new part group is two edits: the rows, and the renderer's
  prefix table. The symptom is the gate's `not in this section` on rows you can see in the register.

## What a generated appendix owes its source

- **Regenerate, never hand-edit.** The gate re-renders and compares; a hand edit vanishes on the next run and
  its "fix" is lost silently.
- **Counts come from the generator.** A literal count typed into an appendix's box sits on both sides of the
  comparison and stays green while the set grows.
- **A citation ledger row follows the chapter's own citation.** Fix the chapter's `*Sources:*` line, not the
  generated row — the row is a copy.
- Run the fixtures after any generator change. Each appendix check ships with a copy of the real file with one
  cell broken, and it must still fail on that cell's line.

## Before calling it the landing's fault

Run the same gate on the parent commit in a scratch worktree. A set of failures identical on both is debt to
file as a ticket, named in the commit message with the parent's evidence; only the difference is yours.
