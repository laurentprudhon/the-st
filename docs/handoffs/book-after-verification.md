# After the sweep: the documentation phase is closed, and the input path is unblocked

Written 2026-12-01 UTC, at the end of the session that executed `#117`. The tree the gate was green at is `4f291de`;
this file lands in the commit after it. Every number below was read from the tree at that sha.

## 0. Where the tree is

```bash
cd /opt/data/the-st-wt/sweep117        # this session's worktree, branch `sweep117`
scripts/verify-book.sh                 # 48/48 files, six fixtures, appendices current, 71 warnings
python3 scripts/audit-census.py --check # the audit file's table equals a fresh census
cd /opt/data/the-st && git log --oneline -4
```

`4f291de` carries the sweep's re-read applied, the census script, the gate's ninth check, D's re-render and the
brief's dated corrections. The worktree also holds `docs/handoffs/documentation-audit.md` (the phase's audit) and this
file.

## 1. What exists now, and what each thing owns

| file | owns |
|---|---|
| `docs/handoffs/documentation-audit.md` | the phase's audit: the 48-file census (generated), the 20 `not found` rows without a per-row marker reconciled by line, the 557-unit re-read and the ten finds that changed a chapter, the DoD walked, the seven README routes walked, and what is still thin |
| `scripts/audit-census.py` | the census from the audits themselves: 35 tables of verdicts, 13 numbered `found` lists, six hand-reconciled overrides with their reasons, `--write`/`--check` against the audit file. **1 475 units: 930 found, 303 overstated, 163 wrong source, 75 not found, 4 cut** |
| `scripts/check-book-sources.py` check 9 | a warning, never a failure: a paragraph using `measured`, `exactly`, `always`, `never` or "the hardware does" in a section whose `*Sources:*` names no ledger id and no `research/` path — **71 paragraphs** at `4f291de`, 74 at `10ee938`, printed by `--all` |
| `book/README.md` §"The machine in one page" | ten rows, one per job, from 2.1 §1's own parts table; and the 68000 route now says "then 3.3 for the bus it sits on" |
| every chapter's `book/.audit/…` | a dated `## Sweep — 2026-12-01` section: the reader, the units it read, the tally, and its non-`found` rows |
| `docs/handoffs/documentation-phase.md` | four dated corrections: §5.2's items 4 and 5, §10.2, §10.3, and §10.6's wrong ticket number |

The phase's own two comments are on the tracker: #117's plan (`#issuecomment-7326425509`, with the owner's rulings block
in its head) and the resolution comment that closed it.

## 2. The rulings that now decide arguments

1. **The manifest carries the chapter map and a `status`; the audit's counts are the audit file's.** Nothing generates
   them into `book/manifest.json`, because 13 audits keep their `found` rows as prose and a generator would guess.
2. **The reserved-word check is a warning.** It prints and never fails; the list is the second reader's reading order.
3. **1.5 closes the phase provisional**, its box re-dated, its grounds narrowed: no chip boots yet, and two paragraphs
   that are the project's own reading (the paddles and pen have no host device; nothing is smoothed).
4. **The README's seven routes are the ones the DoD walks**, not the four the brief once counted.
5. **`not found` means "no recorded resolution".** The dated audits are left as their sessions wrote them; the twenty
   unmarked rows are reconciled by line in the audit file's §3.

## 3. What is left, in order

1. ~~**`#25` — the image's keyboard tables.**~~ **Done, 2026-12-01** — the table shipped as
   `research/keyboard-layouts.md` with `research/keyboard-layouts.json` and `scripts/derive-keyboard-layouts.py`; read
   `docs/handoffs/book-after-keyboard-layouts.md` for the state and the next move. The input path's build order is now
   `#21`'s link and ACIA, then `#12`'s window, capture and selector.
2. **`#130` — the model behind Parts 2 and 3**, the eleven chip-level gaps the book now prints. Its chapters are 4.5
   and 4.6; a chip landing there invalidates boxes the sweep just corrected, and 4.8's file census (now 40) goes stale
   first.
3. **Three reader rows stand in the book deliberately**, with their reasons in the audit file's §7: 4.1 §6's
   "every instant belongs to exactly one part" (the partition's own definition, in `subsystems-spec` §1), 5.3 §6's
   "measured on a corpus" (the corpus is a hardware capture), and 6.5 §1's band labels (`Dbmsg`, `Protobt`, `Flopver`).
4. **`#120`'s disk path** is the other open map; `#125` and `#127` are its open children.

## 4. The traps this session added to the method

- **An audit's own header can be older than its table.** Five of the 48 declare a unit count their rows do not reach
  (5.5 says 34 and lists 38; 5.6 says 39 and records 33). The census prints what the table carries and names the
  header's number; the chapter was fixed from the table.
- **Appending a section to an audit breaks a census that reads audits.** A `## Sweep` table with a numeric first cell
  read as verdict rows and moved 1 475 to a larger number; the census now stops at that heading, and any future
  appended section needs the same guard.
- **A generated appendix may not be edited, even to fix a false sentence.** A and B take their prose from the
  generator's strings; `git checkout` them, patch `render-appendices.py`, re-render — the check 8 failure is the gate
  doing its job, not a bug.
- **A `delegated` reader over nine chapters' boxes returns finds the writer cannot see**: the model's own drift
  (Disk is a chip; the sound fetch exists; Timer A expires) was invisible to every chapter's first read because each
  read its own sources, and no chapter read the code.
- **A plan's "one reader per part" is enough for a box-and-§1 sweep, not for a chapter.** 557 units over nine readers
  came back in ten minutes and found ten things a reader would have believed; a third of them were in boxes.

## 5. Commands

```bash
cd /opt/data/the-st-wt/sweep117
scripts/verify-book.sh                                  # 48/48, six fixtures, appendices, warnings
python3 scripts/audit-census.py --check                 # the audit file's census is current
python3 scripts/audit-census.py --table                 # the same, as markdown
python3 book/tools/render-appendices.py                 # after a register, inventory or ledger change
scripts/check-book-sources.py --all | grep 'warn line'  # the reserved-word list
```

The token for `gh` and `git push` comes out of the clone's own origin URL:
`export GH_TOKEN=$(git remote get-url origin | sed -E 's|https://x-access-token:([^@]*)@.*|\1|')`.

## 6. First three moves for the next session

1. Read this file, then `docs/handoffs/documentation-audit.md` §3, §4 and §7 — the reconciliation, the ten finds and
   the three rows left standing.
2. Take `#25`'s body and its comments; its deliverable is one table per image, and ADR 0017 §3.2 states the shape.
3. Before any chapter work, run `scripts/verify-book.sh` at the shared tree's tip: another session may have landed a
   chip, and 4.4–4.6's boxes are the first thing it invalidates.
