# `the-st` — `#191` the reading on every member: the quotation rule outside the scripts

**Comments only — this ticket moves no code line.** The gate is green (317 500 / 317 500, `04b145b`), and a
comment edit cannot move a frame or a corpus record; every check below is there to say so, not to find work.

**Numbers** re-taken 2026-12-10 on `origin/main` `4dae36f` (the two briefs' own merge, on `04b145b`), Debug,
from the worktree root:
`--corpus mame` 317,500 / 317,500, exact-clock 317,500 (100.0 %), `T2 corrections 4,445`;
`decode-golden` 65,536 / 65,536; `boot --frames 800` `ab733cbd…` / `4b87d979…`, desktop 786, 38 071.4 pops;
folds `5d3389ce…` / `05ff0dc3…` (786, 37 650.5) and mono `e0b21e33…` / `dc2c47a1…` (776, 40 302.8);
`cpu-surface` 0 divergences; `comment-states.py --check` 0 in 14 files (**the count is the directory's**:
#201 removed `M68000.Instructions.cs` and #88 added `M68000.Bus.cs` — re-read it, do not inherit it). **Re-take every number below on the
tree you branch from; `main` moves often.**

## 0. The worktree

```bash
git worktree add -b 191-the-reading-on-every-member /opt/data/the-st-wt/191-the-reading origin/main
cd /opt/data/the-st-wt/191-the-reading
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh
git status --short                 # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 in 14 files (#88 added M68000.Bus.cs; #201 removed one)
```

Do not work in `/opt/data/the-st` (shared). There is no builds/ dir to prepare beyond the vendor fetch:
the comments checker's microcode index is what needs it.

## 1. The rule

`#94`'s rule, verbatim from its ticket: **every member opens with a quotation from
`atari-st-hardware/cpu/02-mc68000-tutorial.md` (with its §) or from
`research/m68000-silicon-implementation.md`, and its second sentence says what the code does about it** —
where the code does not do what the page says, the second sentence says that too and the difference is a
FINDINGS row. `#94` applied it to the two files the campaign's ports had rewritten: `M68000.Scripts.cs`
93 of 93 and `M68000.Instructions.cs` 29 of 29 — 122 members. **When `#201` lands those 29 are no
longer in one file** (the chip's and the decode's are `M68000.cs`/`Decode.cs`'s, the rest are
`M68000.Scripts.cs`'s), and `--check` then reads **13** files. **Everything else in `src/TheST.Machine/Cpu/`
is this ticket** (`the-st-94-after-the-clocking.md` §3 named the residue and this ticket was filed beside
it).

The shape of a converted member, copied from `M68000.Scripts.cs` (`ReadLongEaAsync`):

```csharp
/// <summary>
/// "Twelve exist, all encoded in a single 6-bit field (mmm:rrr), so the mode and the register
/// supplying the base form one unit" (§3).
/// The operand's address for the shapes that have one — the same states the source side uses — the two
/// words read, and the post-increment's commit. <c>null</c> when a bus cycle faulted.
/// </summary>
```

The quotation is the page's sentence, not a paraphrase; the second sentence is the code's answer.

## 2. The census, re-taken

Members at class-body indent (4 or 8 spaces) per file, and how many already open with a quotation and its
§ — a `"…"` (one line or two) plus a `§` in the member's contiguous `///` block above it:

| file | members | with quotation + § |
|---|---:|---:|
| `M68000.Decode.cs` | 167 | 0 |
| `M68000.Scripts.cs` | 93 | 92 |
| `M68000.ControlStores.cs` | 63 | 4 |
| `M68000.cs` | 50 | 1 |
| `M68000.Instructions.cs` | 38 | 29 |
| `M68000.Exception.cs` | 13 | 1 |
| `M68000.Arbitration.cs` | 10 | 1 |
| `M68000.Sequencer.cs` | 7 | 2 |
| `M68000.Emulator.cs` | 5 | 0 |
| `M68000.Pins.cs` | 4 | 0 |
| `M68000.SingleStep.cs` | 3 | 0 |
| `M68000.Registers.cs` | 2 | 0 |
| `M68000.Clock.cs` | 1 | 0 |
| `M68000.Conformance.cs` | 0 | 0 |
| **total** | **456** | **130** |

**Re-take it with a parser, not by hand**, and read the two definitions into it before trusting a row:

- **A quotation may wrap.** A one-line `"…"` regex misses `ReadLongEaAsync`'s and
  `ReadLongStreamOrImmediateAsync`'s — their sentences run onto the second `///` line. Count the block's
  `"` characters (two is a quotation) and require a `§`.
- **The block is the contiguous `///` run above the declaration.** A blank line between the summary and
  the member is not a doc block to the parser — and it is the shape the "expand a one-line summary" trap
  leaves behind if it is done carelessly.
- `Decode.cs`'s 167 includes the expression-bodied `Is*` predicates (`IsScriptedMove`, `IsTrap`, …): each
  is a member, and its reading is one sentence (*"`$2`–`$3` — MOVE and MOVEA, the destination's mode field
  saying which"*), not a paragraph. `ControlStores.cs`'s 63 and `M68000.cs`'s 50 are the same: many are
  one-line latch helpers whose quotation is the line of the microcode or the manual that names them.
- `M68000.Instructions.cs` is **under the dissolution ticket** (the map's own table:
  "`M68000.Instructions.cs` | the line handlers | **dissolved by #89** into `Decode` (the terms) and
  `Scripts` (the bodies)", `design/cpu-silicon.md` §1's occupied-then-empty table). Its nine dispatch
  members (`ExecuteAsync`, `DispatchInstruction`, `MoveAsync`, `Line0Async`, `Line4/5/6/B/DAsync`) have no
  doc block today. A comment written for a member about to move is written twice: **take the dissolution
  first**, or leave those nine to it and say so in the after-record — the other 13 files are independent.
- **The table counts methods** (constructors included), which is how `#94` counted its 122. A property is
  a member too and the rule reads on it — `M68000.Pins.cs`'s sixty pin levels are properties and are not
  in the table above. Decide their status in the first commit and write the same sentence in the
  after-record; do not silently skip them, and do not let the "456" become a contract.

## 3. The work, file by file, cheapest first

One commit per file; a lost context then costs one file, not the pass, and the guard is per commit.

1. `Clock` 1, `Registers` 2, `SingleStep` 3, `Pins` 4, `Emulator` 5, `Sequencer` 7, `Arbitration` 10,
   `Exception` 13 — the top band's small files, ~45 members. `Pins.cs`'s header already quotes the floorplan
   and the ADR; the members need their own.
2. `M68000.cs` 50 — the chip's loop and the four read paths; the quotations are tutorial §8.1/§8.2 and the
   sequencer's §. **Read `#195`'s after-record before writing here**: the file's fetch positions moved and
   its comments were rewritten once already.
3. `ControlStores.cs` 63 — the microstore's own functions; the quotation is the microcode line each decodes
   (`microcode-walk.py` names it) or the patent's latch.
4. `Decode.cs` 167 — the big one, and the easiest to write: one sentence per term group, from the tutorial's
   §4 (the encoding) and the silicon doc §7 (the PLA). The file's own header already says the rule.
5. `Instructions.cs` — see §2's dissolution note.

**A member with no doc comment gets a summary *and* a reading** (`#94` wrote nineteen of those); a member
whose summary exists but carries no quotation gets the quotation *first*, then its existing sentence stays
as "what this code does". Do not rewrite a §-cited sentence that is already right — the work is the
quotation's absence, not prose churn.

## 4. Traps

1. **A one-line `<summary>…</summary>` takes the new line after it**, outside the block. Expand it first,
   then insert.
2. **The declaration parser that takes the last identifier before `(` takes a call.**
   `uint AddValue(…) => (left + right) & SizeMask(size)` yields `SizeMask` — #94 wrote a summary for a
   helper that was not the method. Read the inserted sites back; a duplicate summary is the tell.
3. **A new blank line is a code line to the comments-only guard** (it is `+`-shaped). Attach each block to
   the statement it explains; never add a bare blank line "for readability".
4. **A quotation is checked against the page, not paraphrased.** Strip the manual's markdown markers
   (`**`, backticks) when comparing; a label neither the ROM nor the page carries is a finding (the
   comments-pass rule, `references/comments-pass.md` §1).
5. **The § must be the page's.** #94 hit a § that named another document's section; open the page at that
   § before pasting.
6. **`-F` a batch-unique message file, then `git log -1`.** Never `-m "…"` inside a chained shell command:
   state names live in backticks and bash substitutes them.
7. **Rebase before the gate**, not after; other sessions land docs hourly, and a stamp that names a commit
   which never existed is worse than no stamp.
8. **G8 on a comments tree is the host.** The tree cannot move a frame; a red row is another session's
   harness (`ps -eo pid,pcpu,args --sort=-pcpu | grep validation-harness`) — the comments-pass §5 has the
   measured series.

## 5. The method, per commit

```bash
f=src/TheST.Machine/Cpu/<file>.cs
# edit only /// lines
dotnet build TheST.sln -c Debug
git diff -U0 -- "$f" | grep -E '^[+-]' | grep -vE '^(\+\+\+|---) ' | grep -vE '^[+-][[:space:]]*//'   # empty
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs                                   # 0 in 14 files
```

The guard is line-shaped: it **cannot** see a trailing comment edited in place, so a conversion adds whole
`///` lines and leaves every code line, trailing comments included, byte for byte. Commit with the file's
name and the count (`docs(#191): M68000.<file>.cs — N members carry the page and its §`).

## 6. The bar

- the comments-only guard **empty on every commit** (the sharpest proof — §5);
- `comment-states.py --check` **0 in 14 files** after every commit (13 between #201 and #88), and the census table in the after-record
  (**456 → 130 → every member** except the dissolution's nine, if that is the order taken);
- `cpu-surface` **0 divergences**; both Release and Debug builds clean;
- `--corpus mame` 317,500 / 317,500, exact-clock 317,500 (100.0 %), `T2 corrections 4,445` (green on
  `04b145b`; a comments tree cannot move it); `--corpus clk --dir tests/680x0/full` 863,265 / 1,000,060,
  exact-clock 819,372, its red-file set unchanged record for record;
- `decode-golden` 65,536 / 65,536; `boot --frames 800` `ab733cbd…` / `4b87d979…`, desktop 786; folds
  `5d3389ce…` / `05ff0dc3…` (786) and `e0b21e33…` / `dc2c47a1…` (776);
- `scripts/cpu-shape-check.sh <the commit you rebased onto>`: the four behavioural rows PASS, the comments
  row PASS — G8 quoted from three interleaved Release pairs on a quiet host and read as the host's (§4.8).

A comment edit moves the assembly's MVID and PDB stamps, so "identical DLL" is the wrong test; if the
proof is wanted, `references/comments-pass.md` §4 has the same-tree build-and-diff that shows the only
differing runs are the PE timestamp, the MVID and the CodeView stamps.

## 7. After it

- The dissolution ticket for `M68000.Instructions.cs` (file it with this ticket if it is not on the tracker
  yet): the map's table says the file goes, and its nine dispatch members are the last of #191's list.
- `#72`'s residue landed (`04b145b`, 317 500 both columns) — the gate is green; `#88` (the pins and the
  bus) can hold its own bar now, and `B2` (`AUH`/`AUL`) stays after the pins.

## 8. Reading list

- `#94`'s after-record, §3 (the residue and its table) and §5 (the traps this pass paid for);
  `the-st-94-the-clocking.md`'s quotation-rule bullet.
- `references/comments-pass.md` §1 (a candidate must be a script method — and the handler families' rule:
  never name states the code does not expand), §1c (the prose-line trap), §4 (the DLL diff), §5 (G8 on a
  comments tree).
- `atari-st-hardware/cpu/02-mc68000-tutorial.md` — the page every quotation is checked against, by §.
- `research/m68000-silicon-implementation.md` — the second source, with its §.
- `design/cpu-silicon.md` §1's two tables: the 15 die blocks (which file owns which) and the
  occupied-then-empty table that dissolves `M68000.Instructions.cs`.
