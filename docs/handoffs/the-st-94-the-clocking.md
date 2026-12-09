# `the-st` — `#94` the clocking and the closure: the names, the comments pass, the structure doc

**Landed 2026-12-09 as `7e31585` and closed** (`Merge #94: …`, first parent `19f255f`; the eleven branch
commits, `45ce9ae` … `346adf3`), and campaign **#82** closed with it. The numbers the branch was graded on
are the ones on `main`: `decode-golden` 65 536/65 536, `decode-vectors` 60 167/60 167 (5 369 runtime),
census 0/0, `--corpus mame` 317 500/317 500 state and exact-clock, `boot --frames 800`
`ab733cbd…`/`4b87d979…` desktop 786, folds `5d3389ce…`/`05ff0dc3…` desktop 786 and mono
`e0b21e33…`/`dc2c47a1…` desktop 776, `cpu-surface` PASS, `comment-states --check` 0 findings in 13 files.
`git diff 346adf3 7e31585 -- src tools tests scripts` is empty, so the after-record's stamps
(`the-st-94-after-the-clocking.md` §6) describe the landed tree. **The next ticket is `#87`**, whose brief is
`the-st-87-the-address-machine.md`.

**Read first**: `#94`'s body, then `the-st-93-the-exception-logic.md` (the closing state it branches
from) and `the-st-93-after-the-exception-logic.md` (§3, the `INL` measurement; §7, what was found
beside the ticket). Then `the-st-68000-core` (`references/silicon-shape.md`, `references/comments-pass.md`,
`references/landing-hygiene.md`) and `the-st-perf-measurement` (G8).

**Branch**: `94-the-clocking` (which landed as `7e31585`; kept for its stamps), in its own worktree off
`main`'s `93-the-exception-logic` tip, as the session took it:

```bash
git worktree add -b 94-the-clocking /opt/data/the-st-wt/94-the-clocking 93-the-exception-logic
cd /opt/data/the-st-wt/94-the-clocking
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
git status --short                        # empty: roms/ is ignored, research/vendor is a symlink
```

**Do not work in `/opt/data/the-st`** — it is shared with another session.

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/94-the-clocking
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded, 0 warnings
dotnet build TheST.sln -c Release               # validate.sh runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H decode-vectors                               # 60,167 / 60,167 words, 5,369 a runtime decision
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop executed 786
$H cpu-surface                                  # PASS (frozen)
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 18 findings (this ticket's work)
```

The last line exits non-zero by design — it is the work queue, not a red precondition. Everything
above it must be green.

## 1. What the tree hands you

`#94`'s body was written before `#89`–`#93` landed. On this tip:

| the body's bullet | the tree today |
|---|---|
| **the microcycle, named** | `ClocksAsync` charges *CPU clocks* (`M68000.cs:336`), `Cycle` waits out a bus access, and `Instruments.TicksPerCpuClock = 4` is the one duration constant — but no name states the microcycle's two clocks at the charge site, and `M68000.Clock.cs` (the map's file) does not exist. The names are the work, not a timing model |
| **the comments pass, checkable** | the format, the elision rules and `scripts/comment-states.py` **exist** (`#102`, closed `a359a9d`): `--check` on the core reads **18 findings** (17 on `M68000.Scripts.cs`, 1 on the block's other files) — the whole of it: a width overrun, four "commented twice in one method", three "carries no charge", the rest listed by the checker. `--complete --op <opcode>` grades a family against `microcode-walk.py`; `comments-inventory.py --jobs 10` grades the shape table (the skill's last reading: **0 red of 1 331, 2 not scripts** — re-derive, do not quote) |
| **one quoted source sentence per member** | not done: the files' headers state the block and the ticket, and many members carry the reading inline, but no pass has made "first sentence a quotation with its §, second what this code does" a rule. `#94`'s body names it as the "reading in the handler that implements it" |
| **`design/cpu-silicon.md` finished** | the map, the file table and the dependency direction exist and are current through `#163`/`#93`; `M68000.Exception.cs` now exists (the map's row is filled). What is missing: the **state table** (latch → patent name → section → field), the seam's vocabulary table is drafted, and the "what the corpus cannot see" list is scattered through the skill instead of the doc |
| **`FINDINGS.md` rows** | 94 rows, and the campaign's own are rows 87–94 (the port's order-test class, `#154`'s 9 796 words, `#92`'s counts). Two findings from `#93` are in the after-record and not yet rows: the `INL` four-clock filter (§3 there) and — already row 91's third item — the entry's trailing `n 2`. **Write the filter's row**, not a duplicate of the `n 2` |
| **the skill** | `the-st-68000-core`'s `references/silicon-shape.md` §7 still reads "`SSW` latched … `INL` and `TPEND` absent"; `#93` landed `Ssw`, `SampleIpl` and the edge latch. Correct that row, add the `INL` trap (`references/comments-pass.md` §6 or a traps section), and update `references/port-progress.md` §0 with the #93 landing and the current pair |

## 2. The asks, in order, with the witness for each

### 2.1 The microcycle names

The die's microcycle is two clocks and a bus access four (`research/m68000-silicon-implementation.md`
§6.1, §8); `ClocksAsync` and `Cycle` are the two places the duration is spent. Name the microcycle at
those two sites (and in `Pins.CLK` if the waveform's phases are named anywhere), without adding a
field or changing a wait: the design's `M68000.Clock.cs` says "nobody calls it: it names the phases and
fans them out".

**Witness**: the boot pair and `--corpus mame` both columns unmoved; the gate's interface row green.

### 2.2 The comments pass

`python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs` from 18 findings to 0, then
`--complete` on each family the ticket names; `comments-inventory.py` for the shapes. A finding is
either a comment repaired or (if the checker is wrong) a checker row — #89 measured the second case
and changed the checker, so say which each one is.

**Witness**: `--check` 0, `--complete` 0 on the campaigns' families, the inventory's red set no
larger than its reading at `832e4ad`, and no `Cpu/*.cs` *code* line moved by the pass (a comment is
not in the binary: `run.stream` must be byte-identical).

### 2.3 The quotations

Every member the campaign touched gets its two-sentence comment (the manual's or the reading's §, then
what this code does), and one worked example per file. Do not restate the skill's catalogue in the
code: the sentence is the reading, the file's header is the block.

**Witness**: a per-file count in the record (members touched by the campaign, members carrying the
pair), and the same code-line rule as 2.2.

### 2.4 `design/cpu-silicon.md` finished, and FINDINGS

Fill the state table (one row per latch: the patent's name, the section, the field, the file) and the
"what the corpus cannot see" list — the divergences that were mechanical (a rename) versus the ones
that were findings (the `n 2`, the `INL` filter, `SSW_N`, the frame orders that MAME's own listing
gets wrong). Write the `INL` row in `FINDINGS.md`.

**Witness**: `grep -c` of the table's rows against the map's files (every file appears, every latch
has a row), and the doc builds no codes.

### 2.5 The closing measurement

`scripts/cpu-shape-check.sh <the pre-campaign commit>` — the parent is the commit the campaign
branched from, not `#93`'s parent. Quote its table in the ticket.

## 3. Traps

1. **The corpus is closed; this ticket must not move it.** Every change here is a comment or a doc
   except 2.1's names, and the names sit where the charge is spent. If a row moves, it is a bug.
2. **`--check`'s 18 findings include checker-format rules, not only drifted states** (a width, a
   duplicate). Repair the comment; do not relax the rule to make one pass.
3. **A comment pass that edits `Cpu/*.cs` must leave `run.stream` identical** — if it does not, a
   statement moved. Take the pair before and after the pass, not only at the end.
4. **`FINDINGS.md`'s row numbers are the file's, not the tickets'** (rows 92–94 are `#92`'s and
   `#154`'s findings). Append; never renumber.
5. **The skill is synced across devices** — edit it in place, one bullet per lesson, and do not
   restate what a reference already says.
6. **G8's absolute is the host's** (`#176`). Quote the delta's median and the parent's own absolute;
   the five-pair series in the #93 record is the shape to copy (median +0.21 ms, absolute 5.7–6.9 on
   both trees).
7. **The map's frontier is `#94`, but four campaign tickets are still open on the tracker** (`#85`–`#88`)
   whose work is in the tree — read `design/cpu-silicon.md` and the handoffs, not the issue labels, and
   close or re-scope them rather than re-doing them.

## 4. The bar

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state, exact-clock 317 500** (100.0 %), 127 files · CLK **863 265 / 1 000 060, 124
files**, red set identical record for record · `boot --frames 800` **`ab733cbd…`/`4b87d979…`**, desktop
786 · folds (`--frames 1400`) **`5d3389ce…`/`05ff0dc3…`** desktop 786 and **`e0b21e33…`/`dc2c47a1…`**
desktop 776 · `cpu-surface` PASS (frozen) · G8 delta from three interleaved pairs, `parent + 0.3 ms` on
the desktop window · `scripts/comment-states.py --check` **0 findings**.

## 5. Reading list

- `#94`'s body; `the-st-93-the-exception-logic.md` and `the-st-93-after-the-exception-logic.md` §3, §7.
- `research/m68000-silicon-implementation.md` §6 (clocks and microcycles), §8 (the access class), §13
  (what the die says and the names' provenance).
- `design/cpu-silicon.md` (the map to finish), `design/cpu-core.md` §7 (the frame's SSW).
- `the-st-68000-core`: `references/silicon-shape.md` §4/§7, `references/comments-pass.md`,
  `references/internal-clock-placement.md`, `references/landing-hygiene.md`.
- `tests/680x0/FINDINGS.md` rows 87–94 (the campaign's own) and the `INL`/`n 2` notes in the #93
  record.
