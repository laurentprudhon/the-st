# The comments pass — one method per commit, and what a listing costs

The format (the state line's syntax, column 104, the `ours:` rule, the checker) is
`design/cpu-scripts.md`'s last section and the skill's own entry. This file is what a converter needs
before starting: which methods can be converted, how to grade one, and the tables that were measured
rather than guessed.

## 1. A candidate must be a script method

Naming a listing's states is only honest where the code expands them. `EXG`, `LINK`, `SWAP`, `TAS`'s
register form and `NBCD` have listings of two to five states and **no script**: the core expands them as
short handlers in `M68000.Instructions.cs`, with a `M68000.Timing.cs` row for their clocks, so there is no
C# for their address latches or their restore states. Candidates live in `M68000.Scripts.cs`; the pair's
own helper in `M68000.cs` is the only exception.

**`IsScripted*` in `M68000.Timing.cs` is the predicate that decides it, and it splits the work in two.** A
family that predicate does not name is table-charged: its listing's states cannot be named at all, because
nothing in the C# expands them. So a red shape list is two queues, not one — the script families (MOVE,
the ALU long/word, the immediates, the quicks, the single operand, CMP/CMPM, MUL/DIV, JSR/JMP, CHK, MOVE to
SR) are comment work; the handler families (bit operations, shifts and rotates, `MOVEM`'s walk, the BCD
group, `Scc`/`TAS`/MOVE-from-SR, the returns, `LINK`/`EXG`/`SWAP`/`STOP`/`TRAPV`/`MOVEQ`/`MOVEP`/`PEA`/`LEA`/
`Bcc`/USP) are a port first — a behaviour change that moves clocks and frames. Never "close" a handler
family by naming states its code does not expand. The owner's ruling is the port: those families become
script methods first, and their state lines land with the port — never before it. The line would be fiction,
and the port is where the clock placement gets graded anyway.

Paste a state's **name**, address, statements and charge from `microcode-walk.py --op` only. MAME's data-flow
rendering (`m68000gen.py sdf`) renames the same states — `bsri1`–`bsri3` for a byte form's prologue where the
listing says `bsrw1`–`bsrw3` — and a label taken from it fails the checker's ROM index; the generated C++ is
the reference for the *order* of statements, never for labels. Hand-eliding every state is the slow part of
the pass: a throwaway script that prints `name (addr): stmt; stmt; read at m_aob` with the engine's
boilerplate already stripped (`m_base_ssw`, the suspension block and `m_inst_substate`, every `m_icount`, the
odd-address branch, `set_ftu_const()`, `m_inst_state`/`m_next_state`, `m_irc = m_edb`, `m_dbin = m_edb`, the
`// alu r=…` line) turns each state into one line to copy and pad to column 104.

Cheapest first, by measured shape:

| method | opcodes | states |
|---|---|---|
| `BranchSubroutineAsync` | `6100`, `61ec` | `bsrw1`–`bsrw3`, `malw3` + the pair |
| `CompareMemoryAsync` | `b108`, `b148`, `b188` | `cmmw1`–`cmmw4`; `cmml1`–`cmml7` |
| `JumpSubroutineAsync` | `4e90`… | `jsra1`, `jsaw2`, `jsaw3` (`jsal1`/`jsal2` for the long) + the pair |
| `JumpAsync` | `4ed0`… | `jmpa1`/`jmpd1`/`jmaw1`/`jmal1`+`jmal2`/`jmpx0`–`jmpx3`, then `bbci3` + the pair |
| `CheckAsync` | `4180` | `chkr1`, `chkr2`, `trap1`–`trap9`, the pair, `chkr3`, `mmrw3`, `chkr4` |

Converted already: the pair's helper, `BranchSubroutineAsync`, `CompareMemoryAsync`, the operand pair with
the memory tail (`adrl1`/`adrl2`, `adsl2`/`adsl3`, `morl1`/`morl2`/`morw2`; `--complete --op 8190` reads 0),
the word/byte EA class (`ReadSmallEaAsync`), the immediates (`e#l1`/`e#w1` in
`ReadLongStreamOrImmediateAsync` and `ReadWordSourceAsync`; line 0's `o#l1`/`o#w1` in
`ReadLongImmediateAsync`), and `MoveStoreAsync`'s destination cases — the register destination (`3000`,
`303c`, `1000`, `1033`, `103c`), `(An)`, `(An)+`, `-(An)` (`3080`, `3090`, `2080`, `2090`, `30c0`, `30d0`,
`20c0`, `20d0`, `3100`, `3110`, `2100`, `2110`), `(d16,An)` (`3140`, `3150`, `2140`), `(xxx).w` (`31c0`,
`21c0`) and MOVEA (`2240`, `3240`) — with every class's store states in `WriteMoveAsync` (§1b),
EOR's two forms (`roal1`–`roal4` for the long, `roaw1`/`roaw2` for the word and byte, each a *third* listing
on the ALU-into-Dn helpers), and CMP's five classes in `CompareLongTailAsync` (`cpmm1`/`cprm2`,
`cpml1`/`cpml2`, `cprl1`/`cprl2`, `rcal1`/`rcal2` for CMPI, `cpdl1`/`cpdl2` for a memory destination, all
closing on `rcal3`). Work several methods in one session, one commit each; the handoff is written when the
context is full, not once per instruction.

`MOVE`/`MOVEA` is **closed** — every destination class, both sizes, every source class, 0 findings on
all 243 destination × source × size shapes: the indexed class (`rmxw0`–`3`, `mmxw0`–`3` and the long
forms), the absolutes' address reads (`ralw1`/`ralw2`, `rall1`/`rall2`, `malw1`/`mall1`, `maww1`/`mawl1`),
the queue-short stores (`malw2`, `malw3`, `mall2`/`mall3`), `mmdl1`, MOVEA's `mrgm1`, and the memory
operand's own block (`ablw3`, `pinl1`–`3`, `pdcl1`/`pdcl2`, `abww1`, `ablw1`/`ablw2`). The single-operand
family (`CLR`/`NEG`/`NEGX`/`NOT`/`TST`, 96 shapes) and the quicks (`ADDQ`/`SUBQ`, 26) are closed the same
way: their heads are extra names on the ALU helpers' shared calls — `raql1`/`raqw1` and `maql1`/`maqw1` —
not blocks of their own; CMP's classes closed the same way, on `rcaw1`/`rcaw2`, `cprw1`, `cpmw1`, `cpdw1`
(the word tail's four heads) and `cprm1` beside `cprm2`. The script families are now named through
`MUL`/`DIV` (`mulr1`…`mulm6`, `dvur1`…`dvum0`, `dvs01`…`dvs1c`), which leaves the inventory's table
(`scripts/comments-inventory.py`) as the work order: after that batch it reads **329 of 1 331 shapes
red — 294 with states missing, 35 red only on the order test**, and of the 294 the script-side
remainder is small and easy to mistake for closed: `ADDA.w`/`SUBA.w`'s `romm1`/`rorm1`…`rorm3` in
`AluIntoRegisterAsync`'s address branch (24 shapes) and `ADDX`/`SUBX`'s `asxw1`…`asxw5`/`asx*b`/`asxl1`…`asxl8`
(6) — both closed, and the pass then read 299 red with the script side empty. **The first port (the bit
operations, 69 shapes) took it to 230: 195 with states missing, 35 order-test only.** Everything left on
the 195 is a handler family, so it waits on its port (`references/port-progress.md` is the ledger).

`AluIntoRegisterAsync`'s data branch is one helper over **two** listings: `roml1`–`roml3` for a memory source and
`rorl1`–`rorl3` for a register source, both ending on the **same** tail `roml3` (2 clocks — the old
"the last state's charge differs (4 against 2)" was the index's `#` label bug, not the ROM). Name both sets
in the one block, each in the file's order — `--complete` filters to the listing it was asked for, so both
read 0.

**One statement pair can be two states.** Where the listing picks the state by a class the C# does not
branch on, both state lines sit above the pair, in the listing's order, and the `ours:` paragraph says which
class selects which: `rrgw1`/`mrgw1` (a source that cost no bus cycle against one that did) and
`roml1`/`rorl1` (memory against register). The read they share keeps a line of its own (`rrgw2`, `roml3`),
so each state is named once and both listings read green. A register destination also needs the **long**
pair (`rrgl1`/`mrgl1` + `rrgl2`) in the same case of the same method, or `--complete --op 2000` names it
missing — the block handles both sizes, so both sizes' states belong to it.

**One call can spend four or five states, and they must be written in the listing's order, not the code's.**
An ALU helper's head takes `roml1`, `rorl1`, `raql1` (the quick) and EOR's `roal1`; the word tail takes the
same four at the word width. When a listing's two states land on statements that the code runs in the other
order — `tsml1` is TST's ALU and `tsml2` its closing read, which this core issues first — name both above
the line they qualify, in listing order, and let the `ours:` paragraph say which half is where. Written in
execution order instead, the order test reports an inversion on a tree that is right.

`JumpSubroutineAsync`'s indexed case is the one to read twice: `--op 4eb0` prints `jsrx2` **and** `jsrx3`
because `jsrx1` tests the extension word's long-index bit, so the two are alternatives and the code takes one
— write the branch into the comment before naming either.

Last are `MUL`/`DIV`'s loop states: a state named twice inside one method is a finding, and a loop repeats
its block within a single listing, so the loop body is named once, in the method that expands it. `MOVEM` is
not in that queue at all — its walk is `step_movem`'s hand-written loop in `M68000.Instructions.cs`, a
handler, so its `push*`/`popm*` states have no C# to sit above (§1).
`JumpAsync` writes the pair **inline** (`_flowTransferred`, `_ird`, `_ir`) instead of calling
`RefillAsync`, so it becomes the second site naming `b`/`mmrw3` — allowed, since the duplicate rule is per
method.

## 1b. A shared tail is one method, and the method owns its states

The die reuses tails between scripts the way a program reuses functions, so the C# must too — two
inline copies of the same tail is where the two scripts drift apart, and the comment pass is what
makes the copies visible. Before converting a method, ask which of its statements *are* another
method's states; the answer is usually yes at the end:

| helper | states it expands |
|---|---|
| `CloseInstructionAsync` / `TrailingFetchAsync` | the pair `b`+`mmrw3` of every fall-through |
| `RefillAsync` | `malw3` + the pair, for a transfer that must refill two words |
| `RefillFromAsync(target, first)` | the pair alone, when the script's own last state *is* the target's read (`bbci3`, `jsrd3`) |
| `PushReturnAddressAsync` | `bsrw2`/`bsrw3` and `jsaw2`/`jsaw3` — one helper, two listings |
| `AluIntoRegisterAsync` (data branch) | `roml1`/`roml2` + `rorl1`–`rorl3`, both on the shared `roml3` tail |

A script that ends on a shared part *calls* it and names it in prose; the helper carries the state
lines, and `--complete` reads across files so the script's listing is still satisfied. **The order test
runs one method at a time** (`fc33348`): a listing whose states live in three helpers — `adsl1` in
`ReadLongEaAsync`, `adsl2`/`adsl3` in `ReadLongOperandFromStreamAsync`, `roml1`..`roml3` in
`AluIntoRegisterAsync` — cannot be compared as one file-order sequence, but each method's own
sequence must respect the listing's execution order (below), which is the check that catches a block
pasted one state too high.
States named **once** only, still: a helper's state shared with another method says nothing by position, so
do not name a helper's state again at a call site *to make a listing complete* — the helper's line already
satisfies `--complete`. The one exception is a state that genuinely is two things in two methods (below).

**A family of classes in one `switch` needs its store states in the writer, not in the cases.** A single
method expanding nine destination classes — `MoveStoreAsync` — cannot satisfy the order test from its cases
alone: several classes store through the *same* states (`rmdw2`, `maww2`, `rmdl2`/`rmdl3`) and the long
register source closes on a shared `rmrl3`, while each class's listing puts those states after address states
that live in an earlier `case`. Named in the cases, the file order matches no listing's and `--complete`
reports 'not in listing order' — the same finding a block pasted one state too high produces. The layout that
works, and the one to reach for first:

- **A store state belongs to the helper that writes.** Name the word path's stores once in `WriteMoveAsync`
  for every class that reaches it (`rmrw1`/`mmrw1`/`rmiw1`/`mmiw1`/`rmdw2`/`maww2`) and each
  `MoveLongFlags` branch's pair once there too (`AfterFirstWord`: `rmrl1`–`rmrl3`, `rmil1`/`rmil2`;
  `HighBeforeFirstWord`: `rmdl2`/`rmdl3`; `BetweenWords`: `mmrl1`/`mmrl2`, `mmil1`/`mmil2`). The cases keep
  their address states (`rmdw1`, `rmdl1`, `mmdw1`, `rmxw0`–`rmxw3`), the class-private step/read states
  (`mmiw2`, `rmil3`, `mmmw2`) and the closing latch (`mmrw2`), and each `ours:` note says which parts are the
  caller's — the ALU and flags, `m_pc = m_au`, the closing read.
- **A state that is genuinely two things in two methods may be named in both** — its flags in the writer, its
  read in `TrailingFetchAsync` — and then it is named twice, so the order test excludes it. Use it only where
  the second home is true, and say why in prose.

Re-home before proposing a checker change: it is the same 'a shared tail is one method' ruling, and it keeps
the order test able to catch a misplacement.

The collision reappears one level down, at a *register* destination: `rrgl2` — the register's write and the
instruction's read — is shared by `2000`, `2240` and `3240` and is named in `MoveStoreAsync`'s case 0, so
naming `rrgm1` in case 1 reads `[1, 0]` for `--op 3240`: the head lands after its own tail. The same escape
applies — `TrailingFetchAsync` is the honest second home, because that call *is* where the state's read
happens: name `rrgl2` there as well as in case 0, and the order test excludes it, so `rrgm1` can sit in case 1
and `3240` reads 0. Reach for the closing-fetch helper first when a destination tail has no writer to live
in; never name a head in two `case`s to force a listing complete.

## 1c. Traps the pass paid for

- **A state whose name carries `#` must be matched by the index's label pattern**, or the state *before* it
  absorbs the whole block's charge — `chkr4`, `roml3`, `dvs1c`, `mulm3`, `mulm6`, `roal4`, `bcsr5`, `btsr3`
  and `rcal3` read 4 where the ROM charges 0 or 2, and `e#w1`/`e#l1`/`o#w1`/`o#l1` could not be named at all.
  The pattern takes `#` since `5f2f41f`; the immediate family is nameable now.
- **A state that ends `goto mmrw3` charges nothing itself** — `chkr4` is CHK's own `b` (four statements, no
  `m_icount`), and the read is `mmrw3`'s. Write the 0, not the 4 the old index reported.
- **An inlined trap path is the exception entry's code.** `--op 4180` lists `chkr1`, `chkr2`, `trap1`…`trap9`,
  the pair, `chkr3`, `mmrw3`, `chkr4`: the nine `trap` states are `EnterExceptionAsync(6, 0)`'s, entered from
  `chkr2`'s branch *and* `chkr3`'s sign test, so they are pasted once above the two calls and the paragraph
  says so. The pair in the middle is why `--complete --op 4180` needs it named somewhere that counts as
  "named more than once" or the order test fails on a listing whose states span two files.
- **Two scripts in one method can have incompatible listing orders, and then one family carries a
  finding.** MAME's ROM emits `mulm3` before `mulm6` for `MULU Dn,Dn` (`c0c0`) and *after* it for
  `MULS Dn,Dn` (`c1c0`), while one loop expands both — so `--complete --op c1c0` reports an inversion
  whatever the line's position (moving it after the exit flips the finding onto `c0c0`). Put the line
  where the code runs the state and run `--complete` for **both** opcodes: since the order test reads
  execution (`#94`) both read 0, and a method split is no longer needed to please the text. Do not move
  the line off its statement either way.
- **A printed listing is a layout, not an execution order — the order test reads the `goto`s.**
  The ROM prints a loop's states as its chains interleaved, one call site per operation is all a
  structured loop has, and `divide` is the proof: `dvum5`/`dvum6` are the same shifter call
  (17th/22nd in the text), `dvum8`/`dvum7` the same subtract (18th/19th), `dvumc` (21st) sits inside
  the last-bit `if` that `dvumb`'s test (20th) follows. No placement is ascending, and a `while` with
  its exit inside the body is no rotation of the text — so `--complete` asks only what execution
  forces: **no state may be named before a state that must execute before it on every path** (its
  dominator). A block pasted one state too high is still a finding, an alternative arm is unordered,
  and a loop is legal in any rotation. This is the rule that closed `DIVU`/`DIVS`/`MULS`'s and `DBcc`'s
  inversions (`#94`); the old text-order test called all 36 of the inventory's remaining shapes
  findings for a campaign. Name each block where its statement runs and keep saying in the `ours:`
  paragraph which positional facts put it there — a reader still needs to know why `dvumc` is above
  `dvumb`.
- **A state the ROM keeps in both listings of a family may be named in both methods** — `dvur2`/
  `dvur3` (the divide's own copies of `trap1`/`trap2`) and `dvum4`/`dvuma` (its copies of the closing
  pair) sit at the same addresses in `--op 80c0` and `--op 81c0`, so `DivideUnsignedAsync` and
  `DivideSignedAsync` each name them. That is honest (the ROM has them in both) and it also keeps
  `--complete` clean: a pair named twice is excluded from the order test, which is what stops
  `dvur2`/`dvur3` — 4th/5th in the listing, but after `dvum2` in the code — from reading as an
  inversion.
- **A family's memory forms need one more state than its `Dn` form, one line per source class.**
  `dvur1`/`dvum1` and `dvs02`/`dvs01` are the same latch with the operand arriving in `m_da[ry]` or in
  `m_dbin`; `--complete` on the register form alone never names them. Sweep every legal EA class
  (`80c0`, `80d0`, `80e8`, `80f0`, `80f8`, `80f9`; `81c0`…`81f9`), as `mulr1`/`mulm1` taught.
- **Derive the opcode you check from its mask, not from a neighbour.** CHK's operation field is bits
  8-6 = 110, so its memory classes are `4190`/`41a0`/`41a8`/`41b0`/`41b8`/`41b9` — `41f0` is `LEA`
  and `41e0` (the predecrement source) has no `.lst` entry at all (`--complete` exits with "no states
  in the listing", which reads like a missing state and is not).
- **`state-line.py` can lose the first line's indent when a state's statements wrap** (a long `mulm4`
  render came back at column 0 with its continuation correctly indented). Re-render and re-pad by
  hand, then let `--check`'s column test have the last word.
- **`state-line.py` glues the charge on when the statements fill the line exactly** — `dvs0c`
  rendered as `… sr_nzvc()2`, which passes the checker (the charge is still the last token) but reads
  as a typo. Wrap the last statement onto a continuation line by hand when the first line lands on
  `width - len(charge)`.
- **A replacement anchor must never include a method signature or a brace.** Patch anchors are literal: an
  `old_string` that ran `async ValueTask X(…)` into its `{` re-emitted the signature unless the new text
  mirrored it, leaving two signatures and one brace pair too few. Keep anchors inside the comment block or
  on a single statement line, and read the comments-only guard before the build — it showed the two added
  code lines that the compiler then failed on.
- **`state-line.py --indent` must be the indent of the statement the block sits above.** The generator knows
  nothing about nesting: a block rendered at 12 and pasted inside a nested `if (…) { }` at 16 comes out 4
  columns wider per line and the checker reports `line is 108 wide, the format's column is 104`. Render at
  the block's real indent — `case` body 16, inside its `{ }` 24, method body 8 — and re-render rather than
  re-padding by hand.
- **Use `scripts/state-blocks.py` (this skill) instead of hand-eliding a listing.** Its label pattern takes
  `#`, so `o#l1`/`o#w1`/`e#l1`/`e#w1` print like any other state; point `THE_ST_ROOT` at the worktree you are
  converting in, or it reads the primary checkout's microcode. For the finished block, `scripts/state-line.py`
  (this skill) prints the state lines themselves: `--op 3180 --indent 16 rmxw0 rmxw1 …` wraps at statement
  boundaries with the charge right-aligned at column 104 — hand-padding is where a 105-wide line and a charge
  jammed against `m_aob` come from.
- **An `ours:` paragraph goes above the state lines it qualifies, with a bare `//` between.** Placed after
  one, it is read as that block's continuation and its last token becomes the 'charge', so the finding lands
  on the line *before* it ('carries no charge', or a wrong charge) and points at the wrong line. Worth
  repeating because the failure looks like a padding problem: five state lines in a `MOVEM` method each read
  'carries no charge' and every one of them was a well-padded line whose block ended in prose — hoist the
  paragraph, add the bare `//`, and all five clear at once.
- **A prose line that opens with a state's name and address is read as a state.** Three `mulm*`
  headings ("`mulm4 (0e0)` — the branch is decided before the rotate") parsed as state lines: no
  charge, a duplicate in the same method, and the width finding landing on the paragraph. Either
  start the sentence with a word and let the state line stand where its statement runs, or put a bare
  `//` between the block and the paragraph — #94 took that file's 18 findings to 0 without touching a
  code line, and none of the 18 was a drifted state.
- **Find a line with `grep -n` on a unique state line, then read a 30-line window.** A loose range like
  `sed -n '/case 2: /,/case 3:/p'` over a 3 800-line file matches every `case 2` in it and dumps tens of
  kilobytes into the transcript — the anchors worth having are the state lines themselves.
- **A rebase after a gate run invalidates the stamp, and `git rev-parse origin/main` is not a rebase.** The
  stamp quotes `child HEAD / parent <ref>`, and other sessions land docs hourly: `git fetch && git rebase
  origin/main` immediately before the gate, or a PASSing grade is followed by a refused push
  (non-fast-forward) that has to be graded again. Two runs are cheaper than a stamp describing a commit
  that never existed.
- **An opcode in a comment's prose is unchecked.** `103c` is `MOVE.b #,Dn` and `113c` is `MOVE.b #,-(An)`
  (destination mode is bits 8-6); they share `e#w1` and then diverge, `rrgw1`/`rrgw2` against
  `rmmw1`/`mmmw2`. The checker validates a state name against the ROM but not that it is the *right shape*,
  so run `--complete --op <the one you cited>` before quoting an opcode: it named `rmmw1`/`mmmw2` as missing
  and exposed the wrong reference.
- **Never "improve" a trailing comment on a code line, and never add a bare blank line.** The guard is
  line-shaped: editing `MoveLongLowFlags(value);   // mmrl1 / mall2` down to `MoveLongLowFlags(value);`
  reads as a code change, and an added blank line is a `+` line, so the guard can never read empty
  again. Restore the trailing text byte for byte (the state line goes *above* the statement) and attach
  each added block to the statement it explains.
- **A commit message written with `-F <path>` takes whatever is at that path**, and the scratch directory is
  shared between sessions (`/opt/data/cache/scratch/msg.txt` held another session's handoff). Write it to a
  batch-unique name and read `git log -1` after committing — one commit landed with the wrong subject and had
  to be amended. And never pass the message with `-m "…"` inside a chained shell command: state names are
  written in backticks, bash command-substitutes them, and the body lands as `'s MOVEA case names ;` with the
  identifiers gone while the subject looks fine. `-F` keeps the text inert.

- **A family's four mnemonics can share every state name and differ in the ALU's text, and then they
  are four methods.** `bcsr2` is `alu_eor` under `BCHG` and `alu_or` under `BSET`; one method cannot
  name it twice, so the text's owner is the method's owner. A fifth listing with the same names and the
  byte ALU goes to a fifth method (`BTST Dn,#data`'s `btsi1`/`btsr2` on `m_dt`).
- **Two listings of one method can want opposite orders for two *alternative* states.** `--op 0100`
  prints `btsr3` before `bcsr4`, `--op 0800` prints `bcsr4` before `btsr3` — the ROM lays the same
  branch out twice. No placement satisfies both; the honest escape is the pair's **second home** (name
  it again in the method whose listing it also serves, each in its own listing's order), because a pair
  named twice is excluded from the order test. Same shape as `dvur2`/`dvur3`.
- **`--indent` is the block's real indent, and a method body is 8.** Rendering a method-level block at
  12 (the indent it has inside an `if`) leaves 12-space lines in an 8-space body: the checker passes, a
  reader sees a ragged method. And a statement that cannot fit the column at that indent
  (`m_program.write_interruptible(...)` at 8) comes back 106 wide with the charge glued on — re-wrap by
  hand and let the checker's column test have the last word.
- **Replacing a `default:` with a `case` costs the compiler's definite assignment.** Extending
  `ReadSmallEaAsync` to `case 7:` for the PC-relative pair left no `default` and `address` read
  unassigned at the shared read (`CS0165`); add `default: return null;` and say why it is unreachable.
  A shared helper may serve a new class with **no new state line** when the class reuses its states
  (`adsw1`/`adsw2` with `m_pc` for the base) — say so in the branch's prose, never name them again.

- **A family whose mnemonics share every state and differ only in the ALU's text is one method *per
  mnemonic*, even when the bodies are then identical but for two constants.** The shifts and rotates are
  eight — `srrw3` is `alu_asr` for `ASR` and `alu_lsr` for `LSR`, and the long form's four rotates all
  render `alu_asl32`/`alu_asr32`, which is the generator's text and is copied as it stands. `ShiftKind`
  exists so the eight bodies differ in exactly the two arguments the listing's ALU text names: the ROM
  duplicates the script per ALU op, so the C# duplicates, which is `bcsr2`'s ruling one alphabet over.
- **`ClocksAsync(_own, prefetch: true)` issues the prefetch *before* the charge**, so a handler whose row
  says "the family's own work, before its closing fetch" in fact reads and *then* charges. A port that
  moves the read to the top of the script therefore changes nothing on the bus: the shifts' register form
  is byte-identical in `--reads` before and after. Read `ClocksAsync` before writing a placement claim
  from a timing row — the only mover that session was the memory form's read-before-write.
- **A loop that is one state repeated reads `--complete` 0.** The shifts' `srrw3`/`srrl3` are a single
  state per turn, not `MUL`/`DIV`'s interleaved chains, so the loop finding does not appear: all 432
  legal opcodes of the family read 0 first try. Do not expect the `MUL`/`DIV` inversion by reflex.
- **A state a new port names can half-close a family nobody ported, and the neighbour's opcode is the
  check.** `nbcr3` is both the shifts' exit and `NBCD`'s, so naming it in the eight shift methods leaves
  `--complete --op 4800` still red on `nbcr1`/`nbcr2` (NBCD stays counted) but *excludes* `nbcr3` from
  that listing's order test. Run the neighbour before and after (`4800`, `4810`) and say so in the port.
- **A listing can be the tool's, and the clock column is what says so.** `microcode-walk.py` printed the
  *word* form's script (`bbcw1`/`bbcw3`/`malw3`) for every byte-form branch opcode, so `Bcc.b` and
  `BSR.b` were checked against the wrong listing and `bsri1`–`bsri3` had never been asked for. The cause
  is in the vendored generator's `i` entry point — it passes the instruction's operand list where the
  mask belongs, so the `# Avoid the rel16 case when looking for rel8` branch (`irmask == 0xff00`) never
  fires — and the repair belongs in `scripts/microcode-walk.py`'s source patches, not in the pinned
  tree. The corpus decides which listing is real: a `Bcc.b` that falls through is 8 clocks and **one**
  read, where the rel16 listing says 12 and two. **When a listing's state count does not match the
  record's**, believe the record (and the generated `_df` function) and check the tool before writing
  the comment.
- **A trailing comment is a code line.** Restoring a state name by editing the trailing comment of the
  statement (`// bsrw1 — …` → `// bsrw1/bsri1 — …`) makes the comments-only guard non-empty — correctly,
  since the guard is line-shaped. The second state's name goes on its own line *above* the statement.
- **The corpus cannot sample a path its generator never drew, and a green file is not a witness for
  one.** `DBcc`'s counter-expired arm (`dbcc5`'s useless read, 14 clocks) had no record at all — the
  file's 2 500 counters start at 40 — while the handler charged it 12; the boot's `dbra` exits are that
  path and the folds were the only instrument that moved. Before writing a path off as unreachable, ask
  what draws the operands (here: random 16-bit data registers) and check the second implementation
  in-tree (`steemsse-V4.2.0_R10/steem/cpu_op.cpp` carries the M68000UM's per-path cycle table with its
  bus-cycle count, e.g. `counter exp 14(3/0)`).
- **`SR_SR` is `SR_I|SR_S|SR_T` (`0xA700`), not the defined-SR mask `0xA71F`.** `RTR` keeps those three
  bits of the old status and takes X/N/Z/V/C from the word it popped (`(m_ftu & SR_CCR) | (m_sr &
  SR_SR)`); writing it as `(_sr & DefinedSr)` keeps the *old* condition codes whenever the popped word
  clears them — 1 923 records of `RTR`, `sr` the only differing field. `RTE` is the other mask
  (`m_ftu & (SR_CCR|SR_SR)` = `0xA71F`).
- **An arm the ROM prints between another arm's states is legal to name where it runs.** `DBcc` prints
  `dbcc6`/`bbci3` (the true-condition arm) *between* `dbcc3` and `dbcc4`; the code tests the condition
  first, so the satisfied arm's lines sit before the decrement path's. The execution order the checker
  reads leaves alternative arms unordered, so this is 0 (`#94`); say which facts put the block there in
  the `ours:` paragraph, and never reorder the code to please the printed text. The one thing to watch
  is a **shared tail**: `dbcc4`'s statements serve both the decrement that branches and the expired
  path, so the expired state `dbcc5` is named *after* a state it precedes on its own path — a helper
  (`RefillFromAsync`) is the honest home when that tail grows a second caller.
- **A state named `m_sr`/`m_isr` is a status register, and a `m_sr = ...` line in a return's listing is
  the whole state's business.** `STOP`'s `aaa01` and `rtr4` both mask what they load; pasting the word
  without the mask (or with the wrong one) passes `--check` — the charge and the name are what it reads
  — and only the corpus's `sr` column sees it.
- **A stale doc sentence survives its fix, and only the body is graded.** `Shift`'s summary said `ASR`'s
  `C` and `X` come out zero past the width while its body — and the `ASR` session's finding — says the
  sign keeps propagating. When a verified helper moves, re-read its prose against its body: the corpus
  grades the body, and the summary ships with it.

## 1d. The inventory: one opcode per instruction shape
`python3 scripts/comments-inventory.py --jobs 10 --out /tmp/comments-inventory.txt` (in the repo, ~6 min)
answers "how much of the pass is left" — and hand-picked opcode lists do not. The corpus carries **41 766
distinct opcode words**, one per *record*, because the register fields and the absolute/displacement
values live inside them, so a red opcode list is not a red shape list. The script groups the records by
operand text with registers and literals normalised (`MOVE.l (A3), D5` → `MOVE.l (An), Dn`) — 1 331
instruction shapes — and `--complete`s the first opcode of each against all ten `Cpu/*.cs`, printing the
missing states aggregated by state. Take its table as the work order, not as a claim about the core: a
family the corpus lacks cannot be inventaried, and the same state often serves eight mnemonics (the
shifts' `sftm1` appears in all eight).

## 1e. A source class renames the operand block's states

One `ReadLongOperandAsync` call expands `adrl1`/`adrl2` for a plain shape, `ablw3` for an absolute
source and `pinl1`/`pinl2`/`pinl3` for a post-increment — one statement pair, three listings, the class
picking which. Name them together where the reads are, in listing order per class; naming them at the
call site instead breaks the order test. The same holds one level up: `pdcl2`'s read *is* `adrl1`'s, so
the state is named where its register commit is (`ReadLongEaAsync`'s `SetA`), once, with the `ours:`
paragraph saying which read it spends.

## 2. Which listings end on the closing pair

Measure the tail (`microcode-walk.py --op <op> | grep -E '^\s*// [0-9a-f]{3} '`); do not assume a family
falls through to it:

| opcode | tail |
|---|---|
| `4e71` NOP | `b` `mmrw3` — the whole listing |
| `4e40` TRAP | `trap1`–`trap9` `b` `mmrw3` |
| `4e90` JSR (An), `4eb9` JSR (xxx).l | `jsra1` `jsaw2` `jsaw3` (`jsal1` `jsal2`) `b` `mmrw3` |
| `33c0` MOVE.w Dn,(xxx).w | `ralw1` `ralw2` `maww2` `b` `mmrw3` |
| `4180` CHK | `chkr1` `chkr2` `trap1`–`trap9` `b` `chkr3` `mmrw3` `chkr4` |
| `3080` MOVE.w Dn,(An) | … `mmrw3` — **alone, no `b`** |
| `48a7` MOVEM store | `push1` `push2` `push5` `push3` `mmrw3` — alone (a handler today: the tail a port must reproduce) |
| `303c` MOVE.w #,D0 | `e#w1` `rrgw1` `rrgw2` — no pair at all |

A script whose own last state *is* `mmrw3` (MOVE's `(An)`/`(An)+` store shapes)
names it again in its own block; the checker's order test reading only states named once is what keeps that
from looking like a misordering.

## 3. Grading one method, in the order that has worked

1. Rebase onto `origin/main` **before** grading: the gate quotes `child HEAD / parent <ref>`, and a rebase
   after the run makes the stamp describe a commit that never existed. Other sessions land docs hourly.
2. `python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs` → 0 findings (the count is the
   files passed: 12 on the parent, 13 once #94's `M68000.Clock.cs` joined them).
   Since #94 this is also a **row of `scripts/cpu-shape-check.sh`**: the interface verdict runs the checker
   on the tree it grades and fails on any finding, so a later port that drifts a state line takes the gate
   down instead of a reviewer noticing. A red row is a comment, not a machine — the pass's commits are
   code-line-free by construction.
3. `python3 scripts/comment-states.py --complete --op <op> <files in reading order>` → 0. The script's
   file comes first and `M68000.cs` second, because the pair's block is there. Run it for **every** opcode
   the method serves, not the one the ticket names: each size (word against long) and each source class (a
   register or immediate against a memory operand) is a different listing with different state names, and
   the variant left unchecked is the one that reports a gap (`mrgw1`/`rrgw1`, `rmrw1`/`mmrw1`).
4. The comments-only guard with the metadata lines and `//` lines dropped → empty:
   `git diff -U0 -- 'src/TheST.Machine/Cpu/*.cs' | grep -E '^[+-]' | grep -vE '^(\+\+\+|---) ' | grep -vE '^[+-][[:space:]]*//'`
5. Commit, then grade **and push in one command** on the clean tree:
   `scripts/cpu-shape-check.sh <the commit you rebased onto> > /tmp/gate.log 2>&1 && git push origin <branch>:main`
   The `&&` is a rule, not style: other sessions land docs every few minutes, a rebase after the run makes the
   stamp describe a commit that never existed, and a push refused for a moved `origin/main` costs another full
   grade.   Chained, a red gate short-circuits the push, so `EXIT-0` means the verdicts held *and* the branch
   moved. When the push is refused anyway, rebase and grade again — never push an ungraded rebase. On a
   tree other sessions are pushing to, wrap the whole chain in a three-attempt retry that repeats only on
   a refused push, because the push can move under a gate that takes minutes to run:

   ```bash
   for i in 1 2 3; do git fetch -q origin; git rebase -q origin/main
     p=$(git rev-parse --short=7 origin/main)
     scripts/cpu-shape-check.sh "$p" > /tmp/gate.log 2>&1 || { echo GATE-RED; break; }
     git push origin <branch>:main > /tmp/push.log 2>&1 && { echo PUSHED-$i; break; }
     echo rejected-$i
   done
   ```

   `break` on a red gate, retry only on a refused push: the loop exists to absorb another session's
   pushes, not to paper over a failing verdict.

The guard is line-shaped, so it cannot see a trailing comment edited in place: a conversion **adds whole
comment lines** and leaves every code line, trailing comments included, exactly as it stands. Where a
statement already carries a trailing state name, the state line goes above the group of statements.

## 4. Proving a comments-only tree costs nothing

A comment edit still moves the assembly's identity bytes, so "identical DLL" is the wrong test and a plain
byte diff will always show something. Build both sources **in the same tree** and diff them:

```bash
f=src/TheST.Machine/Cpu/<file>.cs
cp "$f" /tmp/child.cs
dotnet build TheST.sln -c Release && cp src/TheST.Machine/bin/Release/net11.0/TheST.Machine.dll /tmp/child.dll
git show <parent>:"$f" > "$f"
dotnet build TheST.sln -c Release && cp src/TheST.Machine/bin/Release/net11.0/TheST.Machine.dll /tmp/parent.dll
cp /tmp/child.cs "$f"     # restore, and rebuild before you grade anything
```

A comment-only diff leaves a handful of short differing runs and nothing else: the PE timestamp (8 bytes
into the COFF header, at `e_lfanew + 8`), the MVID (16 bytes, the first entry of the metadata `#GUID`
stream) and the debug directory's CodeView/PDB stamps. Roslyn derives the MVID and the PDB checksum from
the compilation *inputs*, comments included, which is why they move. Any differing byte inside `.text`
outside those runs is a code change. Stdlib Python names the runs: read `e_lfanew` at `0x3c`, the optional
header's data-directory entry 14 (the CLI header), the metadata root's stream headers, then the `#GUID`
stream's first 16 bytes.

A build that returns in a fraction of a second usually recompiled nothing — check that the two DLL hashes
differ before concluding the sources differ.

## 5. A failing G8 on a loaded host is the host

A comments-only change cannot move frame time, so a failing G8 row on such a tree is measurement noise.
Read `/proc/loadavg` before believing a figure, run `dotnet build-server shutdown` first, and judge by the
parent's own spread: a parent reading 9.54 / 10.44 / 9.80 ms across three pairs cannot resolve a 0.3 ms
delta. The frame budget is **absolute** as well as relative (median at or under the script's `G8_BUDGET`,
7.00 ms since the owner re-cut it — read the constant, never a remembered figure), so a red *parent* is not
the tree either: check `ps aux | grep -c 'MSBuild\|VBCSCompiler'` for another session's build, wait until the
load is under half the core count, and quote the rerun's stamp — not the first one.

**When the absolute sub-row reds on every run, the record's bar is the series, not a verdict.** Three runs on
the same tree, each with its stamp, the *rem round* and the *desktop window* quoted parent against child, the
median delta, and `pops a frame` identical between the sides (that is what says the workload did not change
under the number). The sentence the record needs is "the parent is equally above the budget in all three",
with the parent's own desktop figures beside the child's — that, not the delta, is what makes the row the
host's. A run after `dotnet build-server shutdown` on a load near 0.1 that still reads the parent high says
the box itself (a cloud guest shared with other tenants), not a sibling session's harness; say so, and hand
the branch back rather than land it: a re-cut budget, a quieter box and an accepted reading are three
different owner decisions.

**On a host shared with other sessions the culprit is usually their `validation-harness`, not a build — and
the load average does not show it.** A concurrent `boot --frames 800` out of another worktree holds 100 % of
one core for a minute; `/proc/loadavg` reads about 1.1 throughout, and the move is not always the half a
millisecond a single boot suggests — a sibling session *looping* its boots took one comments tree from
6.4–6.7 ms to 8–10 ms (three gate runs red on the absolute row with the **parent** equally high), and the
quiet-box re-run of the same commit read 6.70 / 6.74 / 7.07 ms against the parent's 6.92 / 6.78 / 6.92. Measured
on comments-only trees: medians +0.41 and +0.30 against the +0.3 slack, then an *absolute* failure (median
frame 10.23 ms) with the **parent** at 10.57 — three red G8 rows in five gate runs on trees that cannot move
a frame. The instrument is `ps -eo pid,pcpu,args --sort=-pcpu | grep validation-harness`: poll until no
foreign harness is running (and the load is under 1.0), then re-run; the two runs that followed read −0.22
and −0.08 ms. `pgrep -fc validation-harness` counts the polling shell itself, so a bare count never reaches
zero.

## 6. A port is graded by the folds as well as the corpus

**The corpus cannot see a placement.** `cpu-tests` grades `length` and the final state, so a port whose
only change is *where* an access or an idle sits reads 2 500 / 2 500 **and** 2 500 exact-clock on its
file, and the whole corpus stays 317 500 — while the machine's `run.stream` and `run.digest` move,
because EmuTOS executes the family and the trace is the instrument for placement.

That makes the folds row the port's second verdict, and a red one is **not** a bug by itself:

1. Re-run it against the parent **in a detached worktree** (`git worktree add --detach <dir> <parent>`,
   `dotnet build -c Debug`, `boot --frames 800 --out …`). If the parent reproduces the blessed pair
   exactly, the pair is the parent's and the port moved it.
2. Compare the two runs: `validation-harness diff --a <parent-fold> --b <child-fold>` names the first
   differing batch and says whether the *instant* window moved too. **Same desktop frame and same
   pop count with a different stream is an ordering change** (a re-bless); a different desktop frame or
   pop count is a machine that changed, and that is a bug to chase.
3. Confirm the order on one record: `cpu-tests --corpus mame --file <mnemonic> --limit 1 --trace <n>`
   on both trees prints the reference's cycle list beside ours, and the two orders side by side are the
   evidence the handoff quotes (a memory bit op is `r operand, r prefetch, w write` in the reference
   and was `r, w, r` before its port).

Then stop: a moved pair is the owner's re-bless (`the-st-94-port-next.md` §2), the commit stays local,
and the re-bless edits `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP` in `scripts/cpu-shape-check.sh`
and nothing else in that file.

**A port whose whole content is an idle's position has no witness but the fold.** `cpu-tests --trace`
prints the core's **bus cycles only** — the `n` rows are the *corpus's*, and the `cycles:` line counts
non-`n` rows on both sides (`CpuTestsCommand.cs`) — so a state that spends clocks and touches nothing
(`leax0`/`leax4`, `peax0`/`peax4`) cannot be placed from a trace, and "first difference at row 0" on a
record with internal clocks is the instrument, not a placement. Read the side from the listing and let
the boot grade it: the `LEA`/`PEA` port was 2 500 / 2 500 and exact-clock on both files before and after,
and moved the bar's desktop figure 603 → 640.
**Prove "timing, not a value" with a trace diff, not with the counters**, and read the divergence by
kind: single-instruction differences at an interrupt's preemption point are *phase* (the 4-clock IPL
rule — 3 393 of them here from frame 11), while a divergence longer than two instructions is a real
path change, i.e. a device answered differently (here the first is at frame 302, the FDC status poll at
`e02fda`/`e02fe2`). And **check the desktop figure before believing it moved the machine**: the harness
detects the desktop from a **once-per-frame PC sample** (`BootCommand.cs:319`), so a tree can *execute*
the desktop text at the same frame as its parent and still be reported 37 frames later — replaying the
sampling over the two `boot --trace` streams (the last instruction before each `k × 640 000` ticks)
reproduces the reported 603 and 640 exactly, and both trees enter `e2b394` at frame 601.

**A third:** measure *which* placement moved before writing it down. The instruments separate cleanly —
`--trace <record>` on both trees for the bus order (a memory shift is `r operand, r prefetch, w write` in
the reference and was `r, w, r`), `--reads` over a whole file for the fetch addresses (identical on both
trees means no fetch moved, whatever the code reads like), and `diff --a/--b` on the two folds for the
first differing batch and instant. A port can move the pair with its memory form alone while its register
form is unchanged; a sentence claiming the register form moved is a sentence no instrument here supports.

A second trap of the same batch: **the surest sign a port is clock-neutral is that its own file is
exact-clock before and after.** The bit operations were; what moved was the placement of the register
form's 2/4 clocks (the listing charges them *after* the read, `_own` charged them before it) and the
memory form's fetch-before-write. Expect the same of every family whose handler carried an `_own`.

**A red folds row can be `main`'s and not yours.** The bar in `scripts/cpu-shape-check.sh` is a constant,
and another session's landing can move the pair before its re-bless lands — `#125`'s drive detection did
(`01dd3918…`, desktop 603, on a tree whose gate still wanted `b78fe7c2…` at 602). Run the **parent's own
boot** in the detached worktree first: when the parent reads the same digest and stream as your child, the
port moved nothing, the bar is stale, and the re-bless is asked for once with the commit that moved it
named — never as your port's. Charging a session with someone else's placement re-litigates a ruled datum.

And the mirror of it: **a bless names a tree, so never quote a pair measured before a rebase.** A
concurrent session can move the bar *and* bless its own movement while your port is in flight — `#135`'s
SCU payload did, the same day `#94`'s twelve-family batch was being graded on the tip before it. The rebase is clean,
the corpus is closed and every `--complete` still reads 0, so nothing looks wrong; the only symptom is
that the digest you were about to bless belongs to a tree that no longer exists. Re-run the parent's boot
on the **new** tip (it must reproduce the new bar), then the child's, and bless what the rebased branch
actually prints — and say in the commit that the pair was measured twice, so the next reader does not
diff two blesses and see a ghost.

- **A latch's hold is a measurement, not a guess.** `INL`'s window was written as "stable for 16 ticks"
on a suspected settle time; the boot said the part's input filter is **four CPU clocks** and that
every other candidate moves the machine (five `boot --frames 800` series, one reproduces the
parent's pair: no hold `f608f98c…`, a STOP-immediate sample 99 interrupts of 3 976, the held-four
`ab733cbd…` = the parent). When a ticket asks for a latch where the code has a tolerance, boot the
candidate rules in one series and quote the one that reproduces the pair — the corpus grades a clock
total and cannot see a hold, so the folds are the only instrument. Say in the commit which rule was
*not* witnessed (here: level 7's edge, which no board source drives).

## 7. The quotation rule outside the scripts — the census and its traps

The second comment rule, separate from the state lines above: **every member opens with a quotation from
the tutorial (with its §) or from `research/m68000-silicon-implementation.md`, and its second sentence
says what the code does about it** — where the code does not do what the page says, the second sentence
says so and the difference is a FINDINGS row. The scripts and the instruction file carry it; the rest of
`src/TheST.Machine/Cpu/*.cs` is the residue, and it is not a comment pass like the state lines: each
member needs a sentence written for what it does. **The residue is now zero across the directory** — every
method in all fourteen files carries one, and a landing that adds a partial adds to that count with its own
members — so the census's job is to stay at "0 unquoted" when a member is
added, renamed or dissolved into another file.

The converted shape:

```csharp
/// <summary>
/// "the page's sentence, verbatim" (§n).
/// What this code does — the mechanism, and the states or the reading it names.
/// </summary>
```

Census it with a parser, never by hand, and fix the definitions before trusting a row:

- **A quotation wraps.** Two `"` characters anywhere in the member's contiguous `///` block plus a `§` is
the test; a one-line `"…"` regex misses every sentence that runs onto the second `///` line, and the miss
looks like an unquoted member.
- **The block is the contiguous `///` run immediately above the declaration.** A blank line between them
means the parser sees no doc block — and that is the shape a careless "expand the one-line summary" leaves.
- **Count methods** (constructors included), which is how the rule's first application counted; properties
are members too (`M68000.Pins.cs`'s sixty pin levels are properties) — decide their status explicitly and
write the sentence in the after-record, or the totals quietly exclude them.
- **The totals are a work order, not a contract.** The count depends on the declaration shapes the parser
recognises; re-derive it on the tree you work, and let the after-record's table be the record.

Work one file per commit — the comments-only guard is per commit, so a lost context costs one file —
cheapest first (the small top-band files, then the chip's own file, then the control stores, then the
decode), with the guard empty and `comment-states.py --check` at 0 after each.

- **A member with no doc block gets a summary *and* a reading.** The parser's "documented" column is the
  list of those, and they are the expensive ones.
- **A member about to be dissolved is not prose to write.** Where the design's own *occupied, then empty*
table dissolves a file into two others, its undocumented members wait on that ticket: a quotation written
for a member that moves is written twice, and the pass's Done excludes it by name.
- **A § must be the page's**, and the page is what a quotation is checked against — strip the manual's
markdown markers when comparing, and treat a label neither the ROM nor the page carries as a finding, the
same rule as §1c's.

**The census's parser needs these definitions beyond "a declaration at class-body indent", and each one is
a false row if it is missing:**

- **Step over attribute lines.** A `[Conditional("DEBUG")]` (or any `[…]`) line sits *between* a member's
doc block and its declaration, because that is where an attribute belongs; a walk that stops at the first
non-`///` line reports a fully quoted member as unquoted.
- **A `(` preceded by an `=` is a call, not a declaration** (`_exception = new ExceptionRequest(…)` reads as
a member named `ExceptionRequest`). So is a line that begins `await` (a call site of a shared writer), and a
base-constructor clause (`: base(engine, id, "CPU")` reads as a member named `base`). Filter on the token
before the name, not on "an identifier before a parenthesis" — that rule is the brief's own trap 2.
- **A one-line `<summary>x</summary>` must be expanded before the quotation goes in.** Inserted after it, the
quotation lands past `</summary>` and renders as remarks: the census then reads the member unquoted while
the text sits right there, which is the most confusing shape of the whole pass.
- **A block carrying `<param>`/`<remarks>` is not four summary lines.** The quotation goes in as the
summary's *first line* and the rest of the block stands untouched; re-emitting such a block as one
paragraph swallows the tags. And a **blank line inside a block splits it**, so the block the census reads is
the paragraph *below* the blank — put the quotation at the head of that paragraph; closing the blank line
instead is a removed `+`-shaped line to the comments-only guard.
- **A call statement inside a body is not a member, and a nested type's members are not the outer class's.**
  A walk that takes any `name(` for a declaration counts `PinsToUnit();` and four `Write(…)` calls as
  undeclared methods — the tell is no modifier *and* no doc block — and a walk that pushes a type depth
  without popping it at that type's closing brace (a nested `record struct` is enough) attributes those body
  lines to the inner type: a file of eleven members counts nineteen. Require a modifier or a block
  (`block or re.match(MODS, stripped)`), and pop the depth on the brace that closed the type.
- **A block inserted after an expression body's `=>` is stranded inside the expression, and nothing grades
  it.** `static uint F(int i) =>` followed by `/// <summary>` … compiles — those lines are comments — so the
  build, the checker and the census all pass while every reader sees a member with no reading, and the
  member the text was written for is quoted nowhere. Scan for it: a `///` line whose predecessor is code and
  does not end in `;`, `,`, `{` or `}` is a block outside its member. The inserter must refuse a name found
  on a line that is not a declaration (an `=` or an `=>` before it).

**Properties: decide once, by shape, and write the sentence down.** A property that differs from its
neighbour only in its number (a pin level, a register index, a frame column) reads by *one* sentence above
the group's first member — repeating the page's row sixty times is noise, not a reading. A property that is
a mechanism of its own (a strobe, a size bit, a composed status word, a measured view) takes its own block.
State the rule in the pass's first commit and in the after-record, so the next census's property column
means the same thing.

**Check the quotations mechanically before writing the record — a splice passes the eye.** Normalise the
quotation and the two pages to lowercase words (markdown markers, dashes, ellipses and box drawing all
become separators) and ask whether the quotation is a substring of the page: a dropped "therefore", an "of
level" for "at or below", a clause cut out of the middle, two codes skipped from a list — all of them read
as quotations and none of them survives the search. `scripts/check-quotations.py` (this skill) runs it over
a directory and prints the misses; the pass that first ran it found five of its own. Its one blind spot: a
sentence the page prints **inside an ASCII diagram**, wrapped across rows with arrows between them, cannot
match, so verify those by eye and say in the record that they were verified by eye.

`scripts/apply-readings.py` (this skill) applies a readings file — `{member: {q, reading}}` — to one file:
it expands a one-line summary, steps over attributes, keeps `<param>`/`<remarks>` blocks whole, and inserts a
full block for a member that has none, so the mechanics above are not re-derived per session.

### A pass that meets a landing ticket: the code is theirs, the reading is mine

A comments pass can be in flight when a code ticket lands and moves the members it quoted — a block out of
one file into a new one, six summaries rewritten under the same names. Merge `origin/main` into the pass's
branch (it keeps the branch's history and the per-commit guard intact; a rebase replays fourteen commits
through the same conflicts) and resolve by one rule, stated before the first conflict: **the inbound code
stands, the branch's quotation goes back on top of it**, and a member that moved is quoted in its new file
rather than re-planted on the old one. Three things follow:

- **The pass's own commits stay comments-only; the merge commit is not one.** Prove the property once,
  against the tree the branch lands on: `git diff <inbound-sha> HEAD -- src/ | grep -E '^[+-][^+-]' |
  grep -vE '^[+-][[:space:]]*//'` empty, with the numstat quoted (+N / −M, every line a `//`), instead of
  re-running the guard per commit across a history that now carries the other ticket's code.
- **The new file's members are the pass's too.** A file the landing created has every member unquoted and no
  brief ever saw it: count it in the census, quote it in one commit after the merge, and say in the record
  which landing added it and how many members it brought.
- **The merge is the first tree where both sides exist, so the gate runs on it.** A green gate on either
  parent carries nothing: run `scripts/cpu-shape-check.sh <the inbound sha>` on the merged tip and quote that
  stamp, then land.
