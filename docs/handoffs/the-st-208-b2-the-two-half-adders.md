# `the-st` — `#208` B2: `AUH`/`AUL`, the address adder as two halves — or the difference recorded

**Written 2026-12-11 on `origin/main` `d41f85e`, numbers re-taken there, Debug from the worktree root.**
`#208` is the campaign's last datapath row (`design/cpu-silicon-todo.md` row 6), and `B1` — the AU as the
MUL/DIV counter, which this line of work started with — is **closed** (`#92`'s ruling landed, `#195`, the
adder holding the access, also closed). Nothing here is a redo of either.

**This brief is a decision before it is a build.** The row's own blocker reads *"a design decision, not a
rename"*: the die's adder is two 16-bit cells in two sections, this tree's is one `uint`, and no corpus
record can tell the difference. §2 is therefore three ordered questions with the evidence that answers
each, and §3 ends with the two landing orders — the one if the owner takes the shape, the one if he keeps
the cell.

## 0. The worktree, and the readings that make every number below valid

```bash
git worktree add -b 208-b2-the-two-half-adders /opt/data/the-st-wt/208-b2-the-two-half-adders origin/main
cd /opt/data/the-st-wt/208-b2-the-two-half-adders
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh
git status --short                 # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug    # 0 Warning(s), 0 Error(s)
./tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame --dir tests/680x0/mame --quiet   # 317 500 / 317 500 both columns, exact-clock 317 500
./tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden                                            # 65 536 / 65 536 words match
./tools/validation-harness/bin/Debug/net11.0/validation-harness check-bus                                               # bus PASS, 24 ok
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs                                                   # 0 in 14 files
```

A stale `validation-harness` binary reads 17 `ok` on `check-bus` instead of 24: build before the row, and
if a row disagrees with this file, re-build before believing it.

## 1. What the tree hands you

| the reading's clause | the tree today |
|---|---|
| §5.1: "the **High** section holds the upper 16 bits of every 32-bit register plus a 16-bit arithmetic unit (AUH); the **Low** section holds the lower halves of the address registers, the PC and the address temporary, plus AUL" | **one cell**: `uint _au` (`M68000.ControlStores.cs`). No section owns a half, and **no `AUH`/`AUL` exists** |
| §5.2: the 10 16-bit latches include "the latched AUH output, the latched AUL output"; the naming row `AUH, AUL outputs / register A (high, low) / registered adder result, can be copied to PC` | **no registered adder output**: `_au` is the result and the operand at once. `_at` (the die's `AT`) is the only latch the adder writes besides `_pc` |
| §10.1: two 16-bit AUs and one ALU; "the AUs form a 32-bit address adder split across sections" | one 32-bit `uint` and C# arithmetic; the ALU is `_aluo`/`_alub`/`_alue`, which *is* the silicon's shape |
| §10.1: the constants ROM, "the values 0, ±1, ±2, +4 and the instruction size", `au_cntrl` three bits, **+8 is not an arm** | **present as atoms**: `AuPlus(AuConstant)` = `{-4, -2, -1, +1, +2, +4}`, `ConstInstructionSize` (size arm, with the `A7` byte rule), `AuEqualsFtu` (`m_au = ext32(m_ftu)`), `AuEqualsDataRegister` (the register arm). The dump's eight arms are eight atoms, not a field |
| §10.1: "the AU can write PC without a bus" | `CopyAuToPc`/`AuEqualsAt` write `_pc` directly — **aligned** |
| the six lanes of §5.1 | **absent** — and not this ticket's: lane modelling is out of scope for a functional core (todo row 11) |

Scale, re-taken on `d41f85e` with `grep -roE "_au\b"` and `grep -roE "_au\s*(=[^=]|\\+=|-=|\\+\\+|--)"`:

| measure | count |
|---|---|
| `_au` references, the 14 files | **1 558** |
| lines that carry one | 852 (`M68000.Scripts.cs` 737, `M68000.cs` 58, `M68000.ControlStores.cs` 39, the rest 18) |
| writes: `_au = ` | **560** |
| writes: `+=` / `-=` / `++` / `--` | 6 / 1 / 1 / 1 |
| the loop's zero test | `!(m_au & 0x3f)` **inline** at the MUL/DIV/`SRR`/`SRL` sites — the six low bits (§6.2), not an atom |

Two rows of `design/cpu-silicon-todo.md` are **stale and this ticket corrects them in its first commit**:
the 10 × 16-bit table's constants-ROM row says "none" (the atoms exist), and the §10.1 row repeats "+8" (not
an arm of `au_cntrl`; the reading's own §10.1 says so). `design/cpu-bottom-up.md`'s "`ConstToFtu` is the
constants ROM's atom, waiting for `B1`" is stale too — no such member exists; `B1` landed with
`AuEqualsFtu`.

## 2. The three questions, in order

**Q1 — does anything in this model hold an address whose two halves are written apart?** Read the 569
writes: if every one is a whole-32-bit assignment (`_au = …`), the split has no *behaviour* to express and
the only thing it can change is the shape. Instrument: `grep -rn "_au" src/TheST.Machine/Cpu/` filed by
shape, and the atoms in `M68000.ControlStores.cs` as the only writers. Expect the answer "yes, every write
is whole" — say it with the count, and let it decide whether (a) can be a *rename of the
representation behind the atoms* rather than a rewrite of 1 558 sites.

**Q2 — what would the two cells buy that a row cannot?** No witness moves, so this is the ADR 0015 §1
question: the map says the file is the die's block, and `design/cpu-silicon.md`'s tables say which block
owns which latch. Quote the row for `AUH`/`AUL` and the section it sits in. If the answer is "the shape
claim reads the same whether one cell or two back the atoms", (b) is the honest landing.

**Q3 — if (a), what is the smallest faithful form?** The atoms are already the only writers, so the split
can be: two `ushort` fields behind them (`AuEquals…` composing, the loop's step taking the low half with
the carry into the high), the 569 call sites untouched. That is a `M68000.ControlStores.cs` ticket, not a
1 558-site one — and it is worth measuring how many sites are *not* atoms before claiming so.

## 3. The phases, each with its witness

1. **Correct the two stale rows and the stale sentence** (docs only, one commit, no witness): the todo's
   constants-ROM row, its `+8`, and `design/cpu-bottom-up.md`'s `ConstToFtu`. This is not optional — the
   next reader is sent to a member that does not exist.
2. **Q1**, then **Q2** — a study, no code: the answer is a paragraph in the after-record with the counts.
3. **The owner's ruling**, put as one question with two landing orders (below). Do not take the split on
   the strength of the reading alone: the row's blocker is his.
4. **The landing**, whichever it is:
   - **(a)** two `ushort` fields behind the existing atoms, the carry explicit; the witnesses are
     `--clocks` and `--reads` **`cmp`-identical per record** on both trees (the *only* proof that the
     representation moved and the machine did not), plus the corpus, the two folds and G8.
   - **(b)** the row written as **accepted**: `design/cpu-silicon-todo.md`'s row 6 gets the `PSW`-style
     verdict ("deliberately not modelled — the corpus compares one word"), and
     `design/emulator-limitations.md` gets the row if it has none; the whole ticket is then three docs
     files.

**Conditions before it lands**: `cpu-tests --corpus mame` 317 500 both columns; `--clocks`/`--reads`
`cmp`-identical to the parent's dumps for (a), or untouched for (b); the two folds at
`EXPECT_DIGEST`/`EXPECT_STREAM` and `EXPECT_MONO_*`; `check-bus` 24 `ok`; `comment-states` 0 in 14; and
the gate `scripts/cpu-shape-check.sh <parent>` (commit first — the stamp is taken at the run's start).

## 4. The bar on `d41f85e`

| witness | reading | source |
|---|---|---|
| `cpu-tests --corpus mame` | 317 500 / 317 500 both columns, exact-clock 317 500 (100.0 %), T2 corrections 4 445 | taken on this tree |
| `decode-golden` | 65 536 / 65 536 | taken on this tree |
| `check-bus` | 24 `ok`, PASS | taken on this tree |
| `comment-states --check` | 0 in 14 files | taken on this tree |
| `--corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372 | **inherited** from `#88`'s and `#101`'s records on the same tree; re-take before quoting it as this ticket's |
| folds `--frames 1400` colour / mono | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops; `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops | gate `20261211T054305Z`, parent `36e243a` |
| G8 | median 6.74 ms; desktop 6.23 / 6.22 / 6.63 vs parent 6.48 / 6.09 / 6.65 | same stamp, quiet host |

**Read G8 with `ps` first.** Three runs of this tree redded G8's absolute sub-row with the *parent* equally
over budget while a sibling worktree's harness boots held a core; the quiet box reads 6.4–6.7 ms and
passes. A red absolute row whose parent is over too is the host, and it is not a licence to merge either.

## 5. Traps

1. **1 558 sites is not a task list.** The atoms are the writers; count the sites that are *not* atoms
   before sizing anything, or the session rewrites scripts for a shape that lives in one file.
2. **The corpus cannot see this ticket.** Both outcomes leave 317 500 green, so the corpus is the *floor*,
   not the witness: for (a) the witness is `--clocks`/`--reads` `cmp`-identical, for (b) it is a docs diff.
3. **A doc block can be stranded inside an expression body and no build sees it** (`d41f85e` on `#191`'s
   tree: a summary landed after `=>` and compiled as a comment). Before quoting a member's quotation,
   check that its `///` run is above the declaration — a line whose predecessor is code and does not end
   in `;`, `,` or a brace is a block outside its member.
4. **The reading's `+8` is a rumour in the todo.** `au_cntrl` has eight arms and `+8` is not one of them
   (§10.1, `research/vendor/m68000/m68000gen.py`'s `au_cntrl` block).
5. **`_au` is the adder *and* the counter *and* the access's address** (`#195`'s invert: every access is
   issued at `_au` and moves it by two). Splitting the cell touches all three roles at once — the reason
   the split is a decision and not a rename.

## 6. Reading list

- `design/cpu-silicon-todo.md` row 6, its 10 × 16-bit table, and its §10.1 table.
- `design/cpu-silicon.md` §1's block map — which block owns a latch, and where `High`/`Low` sit.
- `research/m68000-silicon-implementation.md` **§5.1** (three sections, six lanes), **§5.2** (21 + 10
  registers, the naming table), **§10.1** (the two adders, the constants ROM, the `au_cntrl` decode).
- `design/cpu-bottom-up.md`'s "still to take" list, items 3 (`C3`/`B1`, closed) and what it says `B2`
  comes with.
- `#92` (what counts: the six low bits), `#195` (the adder holds the access), `#208`'s own body.
- `research/vendor/m68000/m68000gen.py`'s `au_cntrl` block — the gate's own decode of the constant field.
