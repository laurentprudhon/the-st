# `the-st` — `#208` B2: `AUH`/`AUL`, the address adder as two halves — or the difference recorded

**Written 2026-12-11 on `origin/main` `d41f85e`, numbers re-taken there, Debug from the worktree root.**
`#208` is the campaign's last datapath row (`design/cpu-silicon-todo.md` row 6), and `B1` — the AU as the
MUL/DIV counter, which this line of work started with — is **closed** (`#92`'s ruling landed, `#195`, the
adder holding the access, also closed). Nothing here is a redo of either.

**Executed and closed, 2026-12-11, on branch `208-b2-the-two-half-adders`** (base `2885734`): phase 1 landed
(`6ce9462` — the brief's corrections; `8a2f9ad` — the rows five landed tickets had already overtaken),
**§2's study is taken** (Q1 and Q2 answered, with their counts, in
`the-st-208-b2-after-the-two-half-adders.md` — do not re-derive them), and phase 3 was **ruled (b)**:
`AUH`/`AUL` are recorded as deliberately not modelled, which is phase 4's second order and changes no code
line. The record's §7 has the ruling and what the other order would have cost.

**This brief is a decision before it is a build.** The row's own blocker reads *"a design decision, not a
rename"*: the die's adder is two 16-bit cells in two sections, this tree's is one `uint`, and no corpus
record can tell the difference. §2 is three ordered questions with the evidence that answers each — two
of them now answered — and §3 ends with the two landing orders.

## 0. The worktree, and the readings that make every number below valid

**The worktree exists — do not create one.** `git worktree add` here would fork a second branch off
`main` and lose the two commits already on this one.

```bash
cd /opt/data/the-st-wt/208-b2-the-two-half-adders
git log --oneline -1              # 8a2f9ad (or later)
git status --short                # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
./tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame --dir tests/680x0/mame --quiet   # 317 500 / 317 500 both columns, exact-clock 317 500
./tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden                                            # 65 536 / 65 536 words match
./tools/validation-harness/bin/Debug/net11.0/validation-harness check-bus                                               # bus PASS, 24 ok
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs                                                   # 0 in 14 files
```

The corpus symlinks (`tests/680x0/mame`, `tests/680x0/full`), the TOS image (`roms/`) and the vendor tree
(`scripts/fetch-m68000-microcode.sh`, fetched not tracked) are already in place in this worktree; **re-run
the fetch after any merge that touches the tree's top level**, because the comments checker and every
`microcode-walk.py --op` read it and nothing in the gate does.

A stale `validation-harness` binary reads 17 `ok` on `check-bus` instead of 24: build before the row, and
if a row disagrees with this file, re-build before believing it.

## 1. What the tree hands you

| the reading's clause | the tree today |
|---|---|
| §5.1: "the **High** section holds the upper 16 bits of every 32-bit register plus a 16-bit arithmetic unit (AUH); the **Low** section holds the lower halves of the address registers, the PC and the address temporary, plus AUL" | **one cell**: `uint _au` (`M68000.Registers.cs`), no section owns a half, and **no `AUH`/`AUL` exists** |
| §5.2: the 10 16-bit latches include "the latched AUH output, the latched AUL output"; the naming row `AUH, AUL outputs / register A (high, low) / registered adder result, can be copied to PC` | **no registered adder output**: `_au` is the result and the operand at once. `_at` (the die's `AT`) is the only latch the adder writes besides `_pc` |
| §10.1: two 16-bit AUs and one ALU; "the AUs form a 32-bit address adder split across sections" | one 32-bit `uint` and C# arithmetic; the ALU is `_aluo`/`_alub`/`_alue`, which *is* the silicon's shape |
| §10.1: the constants ROM, "the values 0, ±1, ±2, +4 and the instruction size", `au_cntrl` three bits, **+8 is not an arm** | **present as atoms**: `AuPlus(AuConstant)` = `{-4, -2, -1, +1, +2, +4}`, `ConstInstructionSize` (the size arms, with the `A7` byte rule), `AuEqualsDataRegister` (the register arm), `AuEqualsFtu` (the counter's load, a different nanocode field) |
| §10.1: "the AU can write PC without a bus" | `CopyAuToPc`/`AuEqualsAt` write `_pc` directly — **aligned** |
| the six lanes of §5.1 | **absent** — and not this ticket's: lane modelling is out of scope for a functional core (todo row 11) |

Scale, re-taken on `2885734` in this worktree (`grep -roE "_au\b"` per file, then each hit's line split
into code and the listing it transcribes):

| measure | count |
|---|---|
| `_au` references, the 14 files | **1 558** |
| lines that carry one | 852 — **736 of them the microcode listing transcribed into comments**, 116 code (Scripts 682/55, `M68000.cs` 29/29, ControlStores 21/18, SingleStep 2/7, the rest 2/12) |
| code statements that **write** `_au` | **19** — 6 atom bodies (`AuPlus`, `AuEqualsAt`, `AuEqualsFtu`, `AuEqualsDataRegister`, `AuMinusOne`, `AuPlusOne`), 11 sites in `M68000.cs` (the `PC` setter, the five `_au += 2` the access makes, `pcAdvance`, the two refill targets, the prefetch step, the reset's read, one `+= 4`), 2 in `SingleStep.cs` |
| sites that read or write **one half** | **0** — no `High16(_au)`, `Low16(_au)`, `(_au >> 16)`, `_au & 0xFFFF`, `(ushort)_au` |
| the loop's zero test | `BranchCondition.Auz` (`!(m_au & 0x3f)`, #92's six low bits), asked by `Branch` — not an atom of its own |

Two rows of `design/cpu-silicon-todo.md` were stale and phase 1 corrected them: the §10.1
constants-ROM row (which read "none"), the `+8` in three places, and `design/cpu-bottom-up.md`'s
`ConstToFtu` (no such member; `FtuConstant`, and not that ROM). `8a2f9ad` corrected the rows five landed
tickets had overtaken (`DCR`, `PREN`, `FTU`, `INL`/`TPEND`, the AU-as-counter, half of the access class)
and the summary's counts.

## 2. The three questions — Q1 and Q2 answered, Q3 conditional

**Q1 — does anything in this model hold an address whose two halves are written apart?** **No.** Every
one of the 19 statements that write `_au` writes a whole 32-bit value, and no site anywhere reads a half.
The split has no behaviour to express; it can only change the shape. (The full count, by file and by
role, is `the-st-208-b2-after-the-two-half-adders.md` §2.)

**Q2 — what would the two cells buy that a row cannot?** One row of a map. `design/cpu-silicon.md` §1
gives `M68000.Address.cs` "`ADDRESS HIGH` (high words + `AUH`), `ADDRESS LOW` (low words + `AUL`) … the
32-bit adder as two 16-bit halves", and the file does not exist (§1: "the three still empty are
`Address`, `Data` and `InstructionRegisters`"). But ADR 0015 §3 has already ruled this exact move for
every register that has it — "one field per register (`D0`–`D7`, `A0`–`A6`, `USP`, `SSP`, **`AU`**, `AT`,
`DT`) … Splitting the storage into three arrays would cost G8 for nothing" — and the sections themselves
are todo row 11, out of scope. So the shape claim reads the same whether one cell or two back the atoms.
(`the-st-208-b2-after-the-two-half-adders.md` §3 quotes the rows.)

**Q3 — if (a), what is the smallest faithful form?** Two `ushort` cells behind the existing atoms, the
carry explicit at the six atom bodies and the 13 sites that go through a whole-value accessor, in
`M68000.ControlStores.cs` where the atoms live. That is 19 statements, not 1 558 — measured, not
estimated — and it is a `M68000.ControlStores.cs` ticket.

## 3. The phases, each with its witness

1. ~~**Correct the two stale rows and the stale sentence**~~ — **landed**, `6ce9462` (and `8a2f9ad` for
   the five rows the same file had also overtaken).
2. ~~**Q1**, then **Q2**~~ — **taken**: `the-st-208-b2-after-the-two-half-adders.md` §2 and §3, with the
   counts. Do not re-derive them.
3. ~~**The owner's ruling**~~ — **ruled (b)**, 2026-12-11: recorded as accepted, on ADR 0015 §3 and on
   Q1's measurement. (The other order is kept below, priced, for whoever asks why it was refused.)
4. ~~**The landing**~~ — **(b) landed** (docs only; the gate's rows are §4's, and the owner's merge
   instruction is quoted in this branch's PR):
   - **(a)** two `ushort` fields behind the existing atoms, the carry explicit; the witnesses are
     `--clocks` and `--reads` **`cmp`-identical per record** on both trees (the *only* proof that the
     representation moved and the machine did not), plus the corpus, the two folds and G8 — and G8
     matters here more than usual, because ADR 0015 §3's "costs G8 for nothing" is a prediction this
     landing would put a number on.
   - **(b)** the row written as **accepted**: `design/cpu-silicon-todo.md`'s row 6 gets the `PSW`-style
     verdict (row 10's: "deliberately not modelled — the corpus compares one 32-bit `AU`; ADR 0015 §3"),
     and `design/cpu-silicon.md`'s `M68000.Address.cs` row loses `AUH`/`AUL` from what that file is owed.
     `design/emulator-limitations.md` gets **no** row: its §8 says the code residue lives in the todo and
     that file carries the part's evidence residue (C1–C7). The whole ticket is then three docs files.

**The conditions, as taken**: `cpu-tests --corpus mame` 317 500 both columns ✓; `--clocks`/`--reads`
untouched by construction (no code line) ✓; the two folds at `EXPECT_DIGEST`/`EXPECT_STREAM` and
`EXPECT_MONO_*` ✓; `check-bus` 24 `ok` ✓; `comment-states` 0 in 14 ✓; the gate
`scripts/cpu-shape-check.sh 2885734` — corpus, folds and interface PASS, **G8 red on its absolute row
with the parent equally over** (below), which the owner accepted when he said to merge the doc-only
change.

## 4. The bar on `2885734`

| witness | reading | source |
|---|---|---|
| `cpu-tests --corpus mame` | 317 500 / 317 500 both columns, exact-clock 317 500 (100.0 %), T2 corrections 4 445 | **re-taken on this branch** (`runs/B2/cpu-tests.log`) |
| `decode-golden` | 65 536 / 65 536 | re-taken on this branch |
| `check-bus` | 24 `ok`, PASS | re-taken on this branch |
| `comment-states --check` | 0 in 14 files | re-taken on this branch |
| folds `--frames 1400` colour / mono | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops; `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops | gate `20261211T061632Z`, parent `2885734` |
| G8 | desktop window: parent 7.94 / 7.56 / 7.50, child 8.02 / 8.07 / 7.75 — deltas +0.08 / +0.51 / +0.25, **median +0.25 (inside `G8_SLACK` 0.3)**, pops a frame 37 646.5 on both sides; the red row is the **absolute** 8.52 ms against 7.00, with the parent at 8.40 | gate `20261211T061632Z`, **host under a sibling session's harness boots**; the parent **alone** afterwards reads 7.43 ms — over the budget with no child at all |
| `--corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372 | **inherited** from `#88`'s and `#101`'s records; re-take before quoting it as a ticket's |

**Read G8 with `ps` first.** The gate `20261211T061632Z` redded G8's absolute sub-row with the **parent**
equally over budget while a sibling session's worktree (`/opt/data/the-st-wt/101-the-reset-input`) held a
core through every pair — its command line carries that worktree's path, which is how the sibling is
named. A red absolute row whose parent is over too is the host, and it is not a licence to merge either:
re-run once on a quiet box, or land on the branch and hand the two series to the owner.

## 5. Traps

1. **1 558 sites is not a task list — 736 of them are a comment block.** The `M68000.Scripts.cs` lines
   that carry `m_au = …` are the microcode listing transcribed above the code that implements it. 19
   statements write the cell; count by name before sizing anything.
2. **A count with a pattern in it is only as good as the pattern.** `(?<![\w.])_au` finds 17 of the 19
   writes; the two it misses are `cpu._au = …` in the harness. Two counts, two numbers, two tickets.
3. **The corpus cannot see this ticket.** Both outcomes leave 317 500 green, so the corpus is the *floor*,
   not the witness: for (a) the witness is `--clocks`/`--reads` `cmp`-identical, for (b) it is a docs diff.
4. **A doc block can be stranded inside an expression body and no build sees it** (`d41f85e` on `#191`'s
   tree: a summary landed after `=>` and compiled as a comment). Before quoting a member's quotation,
   check that its `///` run is above the declaration — a line whose predecessor is code and does not end
   in `;`, `,` or a brace is a block outside its member.
5. **The reading's `+8` is a rumour in the todo — three times over.** `au_cntrl` has eight arms and `+8`
   is not one of them (§10.1, `research/vendor/m68000/m68000gen.py`'s `au_cntrl` block).
6. **`_au` is the adder *and* the counter *and* the access's address** (`#195`'s invert: every access is
   issued at `_au` and moves it by two). Splitting the cell touches all three roles at once — the reason
   the split is a decision and not a rename, and the reason (a) is 19 statements in three places rather
   than a file.

## 6. Reading list

- `design/cpu-silicon-todo.md` row 6, its 10 × 16-bit table, and its §10.1 table.
- `design/cpu-silicon.md` §1's block map — which block owns a latch, and where `High`/`Low` sit.
- `docs/adr/0015-…` §3 — one field per register, `AU` named, `Set16H`/`Set16L` as the accessors.
- `research/m68000-silicon-implementation.md` **§5.1** (three sections, six lanes), **§5.2** (21 + 10
  registers, the naming table), **§10.1** (the two adders, the constants ROM, the `au_cntrl` decode).
- `docs/handoffs/the-st-208-b2-after-the-two-half-adders.md` — Q1's census, Q2's quotes, and the bar.
- `design/cpu-bottom-up.md`'s "still to take" list — item 3's bullets, `C2`/`B1` closed, and what it says
  `B2` comes with.
- `#92` (what counts: the six low bits), `#195` (the adder holds the access), `#208`'s own body.
- `research/vendor/m68000/m68000gen.py`'s `au_cntrl` block — the gate's own decode of the constant field.
