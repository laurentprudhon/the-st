# `the-st` — `#201` dissolve `M68000.Instructions.cs`: the map says `#89` did, the file is 1,682 lines

**The gate is green.** `--corpus mame` **317,500 / 317,500**, exact-clock 317,500 (100.0 %), `T2 corrections
4,445`, on `origin/main` `bc2ad57` (Debug, from the worktree root; `#72`'s residue landed as `04b145b`).
The rest of the bar is §6. **Re-take every number below on the tree you branch from; `main` moves often.**

**Since `#72` closed (`126e334`, 2026-12-10):** the corpus is still 317 500 / 317 500 and `T2 corrections`
4 445, and `T2 frames` is now **1 785** — `MOVEM`'s indexed load saves the extension word. The move this
ticket makes is behaviour-neutral, so **`--clocks` and `--reads` must diff to zero rows and that 1 785 must
not move**; a brief that quotes 1 479 as the standing count is quoting the tree before that slice.

**The map's own sentence, verbatim** (`design/cpu-silicon.md` §1, *occupied, then empty*):

> `M68000.Instructions.cs` | the line handlers | **dissolved by #89** into `Decode` (the terms) and `Scripts` (the bodies)

`#89` closed and the file did not dissolve. This ticket is the dissolution; `#191` waits on it for its last
nine members, and this brief is the *mapping*, not a rewrite: the move is behaviour-neutral and every number
below is a witness of that, not a target.

## 0. The worktree

```bash
git worktree add -b 201-dissolve-the-instructions-file /opt/data/the-st-wt/201-dissolve origin/main
cd /opt/data/the-st-wt/201-dissolve
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh
git status --short                        # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame                # 317,500 / 317,500, exact-clock 100.0 %
```

**Do not work in `/opt/data/the-st`** — shared. **Never `git add -A`**; stage by name.

**The parent's dumps first**, before a single edit — the move's proof is that these do not change:

```bash
$H cpu-tests --corpus mame --clocks /tmp/201-parent.clocks
$H cpu-tests --corpus mame --reads  /tmp/201-parent.reads    # or per file, whichever the harness prints
mkdir -p /tmp/201-parent && $H boot --frames 1400 --out /tmp/201-parent --monitor colour
```

`clocks-column-diff.py` (the skill's `scripts/`) over parent and child is the sharpest witness: a move that
touches no statement must read **zero differing rows**, not merely equal totals.

## 1. What the file is

`src/TheST.Machine/Cpu/M68000.Instructions.cs`, 1,682 lines, **38 methods**, in four clusters:

| cluster | members | what it is |
|---|---|---|
| the entry and the line dispatch | `ExecuteAsync`, `DispatchInstruction`, `Line0Async`, `Line4/5/6/8/9/B/C/DAsync`, `MoveAsync` | the boundary's decode step: the `A0`/`A1` selection, the three word-form tests, the line switch |
| **the second EA machine** | `EaAddressAsync`, `EaAddressAfterIdleAsync`, `ReadEaAsync`, `WriteEaAsync`, `WriteEaAfterIdleAsync`, `WriteEaCoreAsync`, `ReadAtAsync`, `WriteAtAsync`, `PredecrementAsync`, `ReadImmediateAsync`, `SpendsAddressIdle`, `ExtensionDisplacement`, `IndexValue` | the manual's addressing modes, expanded in C# — the same rule the scripts' `ReadSmallEaAsync`/`ReadLongEaAsync` expand |
| the per-line bodies that *are* scripts | `MoveByteAsync` (`MOVE.B` is line 1; `Decode.IsScriptedMove` covers lines 2/3 only), `Line0ImmediateBodyAsync`, `Line4BodyAsync`, `Line5MemoryAsync`, `LineBBodyAsync`, `LineDBodyAsync`, `MiscAsync`, `ExchangeArithmeticAsync`, `ImmediateToCcrOrSrAsync` | a family's listing expanded — with its states named, or not yet |
| arithmetic and size helpers | `AddValue`, `SubtractValue`, `SizeBytes`, `BitLength` | the ALU's one layer up (`AluAdd16`/`AluSub16` sit in `ControlStores.cs`) and the callers |

**Two facts that make the map's sentence right:**

1. **The decode already answers what the dispatch re-derives.** `Decode.A1(opcode)` returns
   `Decoded(Family, Line, Size, Mode, Register, SourceMode, SourceRegister, Condition)`; `DispatchInstruction`
   then re-reads the same word (`FtuSize`/`FtuMode`/`FtuRegister`), re-tests the word-form predicates and
   switches on `op >> 12`. The PLA bank's answer and the runtime's answer are two parses of one word.
2. **The EA machine exists twice.** The handlers' `EaAddressAsync` names no state; the scripts' block
   (`ReadSmallEaAsync`, `ReadLongEaAsync`, `ReadLongOperandAsync`, `ReadLongStreamOrImmediateAsync`, …) names
   the listing's EA states (`adsl1`, `pinl3`, `pdcl2`, `aixw0`). After the bodies move, the second copy has
   no caller, and deleting it is the point — one rule, one implementation.

**The BCD ALU is already home**: `BcdCore`/`SetBcdFlags` became `ControlStores.Bcd` (the nano store's ALU)
when the BCD group was ported. `references/port-progress.md`'s sentence that they stay in the instructions
file is stale and was corrected — do not "move" what has moved.

## 2. The destination, per member

The rule, from the map: **a member that names a listing's states is a script** (→ `M68000.Scripts.cs`); **a
member that answers *which* state or entry runs is the decode's** (→ `M68000.Decode.cs`/`Sequencer.cs`);
**the chip's loop is `M68000.cs`'s**.

| goes to | members |
|---|---|
| `M68000.cs` (the chip: the loop, reset, the boundary) | `ExecuteAsync` (its two callers stay put: `M68000.cs`'s drive loop and `SingleStep.cs`'s seam), `DispatchInstruction` |
| `M68000.Decode.cs` | the entry selection: one member answering "which script" — see §3.1 — and the `IsScripted*` predicates it composes (they already live there) |
| `M68000.Scripts.cs` | the EA machine (13 members) and the nine bodies; the scripts' own EA block is the survivor, so the handlers' copies are deleted rather than moved |
| `M68000.ControlStores.cs` (the nano store's ALU) | `AddValue`/`SubtractValue` if the ALU does not already own them; `SizeBytes`/`BitLength` go to their callers |

**`M68000.Arbitration.cs` and `M68000.Pins.cs` are untouched**; the file's disappearance changes no band.

## 3. The slices

One commit each, in this order — the entry first, because it is what makes the line handlers deletable.

### 3.1 The entry becomes the decode's answer

`DispatchInstruction`'s chain — the `A0` test, the three word-form tests, the line switch — is the decode's
business. Add **one** member to `M68000.Decode.cs` that answers the entry point (the script or the family's
handler) for a word, implemented by the `IsScripted*` predicates that are already there; `DispatchInstruction`
becomes one `switch` over it and keeps its `Claim` strings byte for byte. The `#89` Done sentence — *"no
opcode-mask arithmetic outside the decode (`IsScriptedX(op)`-style predicates retire into it)"* — is met
when the switch's arms name entries, not masks.

**Witness**: `decode-golden` 65,536 / 65,536 unchanged (its columns are `Family` and `line:N`, so a dispatch
restructure that keeps those is invisible to it), the corpus both columns, and the `Claim` strings, which are
the golden's path column — read them from the parent before the move (`Claim` is `[Conditional("DEBUG")]`,
so they cost nothing in Release and are readable in a Debug run).

### 3.2 The chip's loop moves home

`ExecuteAsync`/`DispatchInstruction` → `M68000.cs` (the map's row: "the constructor, `Launch`, the drive
loop, reset, and the boundary (interrupt sampling, trace, the decode step)"). Same partial class: a
cut-paste; the two callers do not change. **Witness**: the build, `cpu-surface` unchanged, the corpus.

### 3.3 The EA machine moves into the scripts' block

The 13 members: delete the handler-side copies (`EaAddressAsync`, `EaAddressAfterIdleAsync`, the
read/write wrappers, `ReadAtAsync`/`WriteAtAsync`, `PredecrementAsync`, `ReadImmediateAsync`, the two
extension helpers) and make the bodies call the scripts' block instead — `ReadSmallEaAsync` for the
byte/word class, `ReadLongEaAsync`/`ReadLongOperandAsync` for the long, `ReadImmediateAsync`'s states
(`e#w1`/`e#l1`) where the immediate is one. **A class the block does not cover is a state the listing has
and the block lacks: name it, do not invent a second call path.** **Witness**: `--reads` per file (0
mismatched), `--clocks` (zero differing rows), the corpus, the inventory's 0 red.

### 3.4 The bodies move, one family per commit

`MOVE.B` first (`MoveByteAsync`, line 1 — the one every reading of the file gets wrong), then
`Line0ImmediateBodyAsync`, `Line4BodyAsync`, `Line5MemoryAsync`, `LineBBodyAsync`, `LineDBodyAsync`,
`MiscAsync`, `ExchangeArithmeticAsync`, `ImmediateToCcrOrSrAsync`. Each is a script family with its states
already named or with a listing to bring: run `comment-states.py --complete --op <op>` for **every** opcode
the body serves (the word/byte/long forms and every EA class), and `--complete` reads 0 before the commit.

**Witness per family**: `--complete` 0; the corpus's file green both columns; the reads/clocks diff still
zero.

### 3.5 Delete the file and close the map's row

`git rm src/TheST.Machine/Cpu/M68000.Instructions.cs`; `design/cpu-silicon.md` §1's *occupied, then empty*
row for the file becomes "dissolved by `#89`, finished by `#201`" (or leaves the table — the row is history
once the file is gone; say which). `comment-states.py --check` now counts **13** files; `CPU_SHAPE`'s row
runs on the glob and needs no edit. **Witness**: the builds, `cpu-surface`, the corpus, the folds, G8.

## 4. The traps

1. **`MOVE.B` is line 1 and `IsScriptedMove` is lines 2/3 only.** `MoveByteAsync` is the live script for
   every `MOVE.B`, not dead code: its states move with it, and `--complete --op 1000` (and `1033`, `103c`,
   …) is the check.
2. **The three word-form tests stand before the line switch for a reason.** A word form's opmode carries the
   size bits and each line handler has neighbours (DIVU, MULU, CMPM, SBCD) sharing that opmode; reordering
   the chain moves the golden's paths and the corpus. Keep the order, keep the comments that say why.
3. **The bodies read `FtuSize`/`FtuMode`/`FtuRegister`** — the decode's register file (the seam `#89` built).
   A move keeps that read; it does not re-split the word from `op`.
4. **`Claim("…")` is an instrument.** The golden reads the dispatch's path through it; a moved entry keeps
   its string, and the Release loop must not grow one.
5. **A move is behaviour-neutral, so every moved reading is a bug in the move.** The corpus totals can hide a
   swap: `--clocks`' zero-differing-rows and `--reads`' 0-mismatched are the witnesses, not the 317 500.
6. **`tools/cpu-dissection/gen.py` links `src/TheST.Machine/Cpu/*.cs`.** A file that vanishes takes its
   members with it or the variants stop building — run its generation and build before the gate.
7. **`#191`'s rule is not this ticket's.** The nine dispatch members have no doc block; write the moved
   versions without inventing a quotation for a member that moved whole (its doc goes with it — and
   `MOVE.B`'s, `MiscAsync`'s etc. already carry theirs).
8. **`port-progress.md`'s BCD sentence was stale** — `BcdCore`/`SetBcdFlags` are `ControlStores.Bcd` now.
   The same class of staleness is why the brief re-takes the member list: measure, do not inherit.
9. **The comments checker's file count changes 14 → 13.** `0 findings in 13 file(s)` is the pass, not a
   finding; `cpu-shape-check.sh` runs on the glob and needs no edit.
10. **G8 is the host's number.** A move cannot move a frame, but the box moves: quote the three interleaved
    Release pairs and the parent's own absolute (`#195` measured the parent at 7.4–7.5 ms on a quiet box
    where `#87`'s record had 6.63–6.71), and sample `ps -eo pcpu,args | grep validation-harness`.

## 5. Where the file's members are, for the reader of the move

The dissolution is also a **reading** test: after it, a reader asking "where does `MOVE.B` live?" must get
one answer (the script), and a reader asking "which script does this word take?" must get one answer (the
decode). If either question has two answers, the move is not finished — say so in the after-record rather
than declaring Done.

## 6. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock**, `T2 corrections 4,445` · `--corpus clk --dir
tests/680x0/full` 863,265 / 1,000,060, exact-clock 819,372, its red-file set identical record for record ·
`decode-golden` 65 536/65 536 · `boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786, 38 071.4 pops ·
folds (`--frames 1400`) `5d3389ce…`/`05ff0dc3…` (786, 37 650.5) and `e0b21e33…`/`dc2c47a1…` (776,
40 302.8) · `--clocks`/`--reads` diffed against the parent: **zero differing rows** · `cpu-surface` PASS ·
`comment-states.py --check` 0 in **13** files · the comments inventory 0 red of 1,331 · `tools/cpu-dissection`
variants build · G8 median `parent + 0.3 ms` and never above **7.00 ms** (`G8_BUDGET`) from three interleaved
Release pairs at the same `frame_n` · `scripts/validate.sh` PASS.

## 7. After it

- `#191` finishes its last file (the nine dispatch members now live in `M68000.cs`/`Decode.cs`, and their
  quotations are written where they landed).
- `#88` (the pins and the bus) — the map's frontier, with a green bar.
- `B2` (`AUH`/`AUL`) — after the pins.

## 8. Reading list

- `design/cpu-silicon.md` §1's two tables (the 15 die blocks; *occupied, then empty*) and §2's dependency
  bands — the move must leave the bands as they are.
- `#89`'s body (its Done sentence: "`IsScriptedX(op)`-style predicates retire into it") and its golden's
  header (`M68000.Decode.cs`'s `TryDecode`/`A1`/`FamilyOf`).
- `M68000.Instructions.cs` — read it whole once, in the four clusters of §1; then the scripts' EA block
  (`ReadSmallEaAsync`, `ReadLongEaAsync`, `ReadLongOperandAsync`, `ReadLongStreamOrImmediateAsync`) and their
  headers' `ours:` paragraphs.
- `M68000.Scripts.cs`'s header (what a script is, the coroutine rule, ADR 0009) and the ported families'
  shapes (`MOVE`, the ALU, the immediates, the quicks, the single-operand five, the BCD group).
- `M68000.cs`'s `Run`/`StepAsync` and the map's row for the chip's file.
- `references/comments-pass.md` §1 (a script names a listing's states) and §6 (the corpus cannot see a
  placement; the folds can) — the same instruments this ticket uses.
- `references/port-progress.md` §4 (the BCD note, corrected) and §0 (the ledger of what is ported).
