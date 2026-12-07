# `the-st` — `#91` the datapath, remainder: the shifts and BCD, the two family-sized halves

**Numbers** taken 2026-12-07 on branch `91-datapath`, tip `b0d2c42`, off `main`'s `a9eadfa`. Debug, from
the tree root.
**Read first**: `the-st-91-after-the-cells.md` — the five families that landed this session, the seven
findings beside them, the G8 table per run and the bar. This file is the *program* for what that one did not
touch: §2.5 of the original brief, the shifts and BCD.
**Next ticket**: `#91`'s remainder, §2 below. `#93` (the exception logic) is the only other unblocked row, and
`#92` waits for the ALU to say what `DCR` has to be.

## 0. The one thing first

The branch exists — **do not create a worktree**, eighteen commits are on it and the matrix plus five
families are landed.

```bash
cd /opt/data/the-st-wt/91-datapath
git log --oneline -1                       # b0d2c42
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug            # Build succeeded, 0 warnings
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                           # 65,536 / 65,536
$H decode-vectors                          # 60,167 / 60,167 (5,369 a runtime decision)
$H cpu-tests --corpus mame                 # 317,500 / 317,500 state; exact-clock 317,500 (100.0 %), 127 files
$H boot --frames 800                       # 92d362bc… / 524c2002…, desktop executed 787
```

Green before you touch it: a red one means you broke it. **Export the env inside the same command string as
the run** — a new shell and a `background=true` call do not inherit a previous call's `export`, and the
harness then dies with "You must install .NET".

The campaign's verdict is `scripts/cpu-shape-check.sh a9eadfa` — four rows. Its G8 row needs the protocol in
§3, not one run, and its folds row judges the script's own `--frames 1400` boot (`abaa6970…`/`781ad6cc…`,
desktop 787), never the `--frames 800` pair §0 quotes.

## 1. What the tree hands you

**The matrix, and now the families that ask it.** `M68000.ControlStores.cs` holds the 16 rows and 8 columns
as `AluRow`/`AluColumn`, the 25-operation set as `AluOp`, `AluCell(row, column)` as one switch (128 cells, 93
with a body), `Alu(row, column, a, b, finish, inhibitCcr)`, `AluWide(row, source, destination, inhibitCcr,
column, chain)` (a long's two cells), `RunCell(op)`, `FlagWrite(mask, clearOnlyZ)`, `Arith`/`Logic`/`Extend`
and `Decode.AluRowOf(op)` for the row PLA.

**No script writes a status bit by hand any more.** The census, re-derived on this tip:

| where | sites | what |
|---|---|---|
| `M68000.Scripts.cs` | **0** | was 10 — the single-operand pair, `MOVE`'s NZ, `ADDX`/`SUBX`, `TAS`, `SWAP`, `EXT`, `MOVEQ` all take their cells now |
| `M68000.Scripts.cs` | 42 | `SrNzvc`/`SrNzvcU` — the MUL/DIV loops' per-state latch copies (36 + 6). **Not the matrix's job**: those loops write the latch once per microcycle, and that is the mechanism those families have. `SWAP`'s `SrNzU` was the last other claimant and is gone |
| `M68000.Instructions.cs` | 28 | the legacy `LineB/C/D` and `Misc` handlers — #89's and #92's to dissolve. `SetExchangeFlags` still lives here (`:669`, `:1318`) and does not die with this ticket |
| `M68000.cs` | 5 | the chip's own paths (the boundary, the exception), not an instruction's ALU |

**What the landed families established, so the next one does not re-derive it:**

- the block's table is `(row, column, second operand, chain?)` in one place — `SingleOperandCell` — not five
  special cases at the call site;
- **the column, not the row, decides whether the flags move**: `TST` and `MOVE` ride column 1, the width
  pass, where the same operation also writes the flags;
- **`AluWide`'s two passes are not symmetric.** The destination is halved only when it is a value and not a
  mask (`TST`'s second pass keeps its `0xffff`); the second pass's column is 3 for rows 2/5/6/10/12 and 2 or
  1 otherwise; `chain` is the `arx` rows' `_u` on the **first** pass too (NEGX.l, ADDX.l, SUBX.l);
- a cell with no body **throws**. That is how an unwired cell says so — keep it, and wire families one at a
  time. Do not add a silent default;
- **`AluLong` (the five-kind enum) is still being retired.** `Decode.A2` answers with it and the legacy
  handlers use it. Do not add to it and do not key anything new on it: the **row** is the cells' key.

**Landed beside the matrix** (do not re-do): the constants ROM (`AuConstant`, `AuPlus(AuConstant)`,
`ConstInstructionSize(index, size)`, `FtuConstant(int)`); the data file's write port (`SetD(rx, v)`,
`SetD(rx, v, size)`, `SetAbh`/`SetAbl`, `AluPair()`, zero raw `_d[…] =` in `Scripts.cs`); the six lanes.

## 2. The asks, in the order to take them

One commit per slice, the corpus both columns as the witness, G8 pooled at the end (§3). Both asks are
**family-sized**: they change *how* the family computes, not just where its flags come from, so neither is a
cell swap with a mechanical diff.

### 2.1 The eight shift families — column 4, one bit per microcycle

`Scripts.cs` computes a whole shift at once in `Shift(value, count, size, ShiftKind, left)` (`~5650`), and
each family calls it once (`asl` at `~4902`/`~4933`/`~4966`, `asr` at `~4794`/`~4825`/`~4858`, `lsl`/`lsr` at
`~5000`–`~5182`, `roxl`/`roxr` at `~5227`–`~5399`, `rol`/`ror` at `~5443`+ — eight methods, each with a
memory form, a `Dn` form and a count-in-a-register loop). The die does **one place per microcycle** through
`ALUO:ALUE`, and the clocks are scripted independently of the value.

Derived from the dump this session (`scripts/microcode-walk.py --op …`), so write it into the commit and the
record, not into a comment nobody checks:

| family | listing | row | column | mask |
|---|---|---|---|---|
| ASL | `0xe320` | R3 | 4 | XNZVC |
| ASR | `0xe020` | R2 | 4 | XNZVC |
| LSL | `0xe128` | R4 | 4 | XNZVC |
| LSR | `0xe028` | R5 | 4 | XNZVC |
| ROL | `0xe138` | R9 | 4 | NZVC |
| ROR | `0xe038` | R10 | 4 | NZVC |
| ROXL | `0xe130` | R11 | 4 | XNZVC |
| ROXR | `0xe030` | R8 | 4 | XNZVC |

Each family's block also opens with the **width pass at column 1** (`m=.nzvc`, the operand's flags before the
first shift). Ten `RunCell` arms still throw — `asl`, `asr`, `lsl`, `lsr`, `rol`, `ror`, `roxl`, `roxr` and
the two BCD ops — so the eight shifts and §2.2's three instructions are exactly the unwired half of the
matrix. The count-in-a-register loop is where the per-microcycle shape shows: its loop state is the column-4
cell, and the flags of the *last* iteration are the instruction's.
**Witness**: the `ASL`/`ASR`/`LSL`/`LSR`/`ROL`/`ROR`/`ROXL`/`ROXR` files (426 each), then the corpus.

### 2.2 BCD — three instructions, two cells each, and a FINDINGS row beside them

`alu_abcd8`/`alu_sbcd8` are two operations the corpus pins: `§10.3` says those flags were **black-box
measured**, so they land as cells only with a FINDINGS row recording that the source is the corpus and not
the manual. Derived this session:

| instruction | listing | cells |
|---|---|---|
| ABCD | `0xc108` | R3 column 2 (`a=alub`, `d=dbin`), then R3 column 3 with `finish` |
| SBCD | `0x8108` | R9 column 2, then R9 column 3 with `finish` |
| NBCD | `0x4800` | R9 column 2 (`a=operand`, `d=0`), then R9 column 3 with `finish` |

The second pass takes the **first pass's `_aluo`** as its `a` — the decimal adjust nibble by nibble lives
between the two, which is why `BcdCore` (`M68000.Instructions.cs`) is one routine for all three and why the
cells alone do not replace it. Wire the flags first (two cells, the result still `BcdCore`'s), then decide
whether the core's body survives as the cell's body.
**Witness**: `ABCD`/`SBCD`/`NBCD` (128/128/50 records), then the corpus.

### 2.3 What is **not** this ticket

- The legacy handlers' 28 sites (`M68000.Instructions.cs`) — #89's and #92's shape. Converting their flag
  calls here would put a third spelling of the same rule inside a file #92 rewrites.
- The MUL/DIV latch copies (42 in `Scripts.cs`) — the loops' own mechanism.
- The chip's 5 sites (`M68000.cs`).

## 3. The bar, and how to read the G8 row

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census
(`python3 scripts/decode-illegal-census.py`) 0/0 · MAME **317 500/317 500 state and exact-clock**, 127 files ·
`boot --frames 800` **`92d362bc…`/`524c2002…`**, desktop executed 787. None of these may move: a moved fold is
a bug in the diff, not a re-bless to ask for. The gate's own folds row is `abaa6970…`/`781ad6cc…` (its
`--frames 1400` boot, desktop 787, 39 077.2 pops a frame) — quote it, never the 800-frame pair, when the
sentence is about the gate.

The shape check's four rows: corpus, folds, G8, interface. `cpu-surface` is frozen (ADR 0015 §1) and
`tools/cpu-dissection/gen.py` + a Release build of both variants is the interface row — a datapath that needs
a new public property has left the manual's surface.

**G8 needs three runs.** It judges the median of three interleaved Release pairs against `parent + 0.3 ms`
on the **desktop window** (149 frames a side), and one run decides nothing below ~0.35 ms on this host: the
shifts' cell may move real work, so a delta the instrument can see is possible — but §3's rule still holds,
because the *host* is the noise floor. On `b0d2c42` the three runs read +0.14, +0.09 and +0.22, and the nine
pairs pooled to **+0.14 ms** with a range of −0.02…+0.58 — the same binary on both ends of it.

So: **three runs, pool the nine pairs, quote the pool with its range.** A single FAIL is a draw, not a
finding; a single PASS is not proof either. **Read the parent's absolute against the budget before the
delta** — a red absolute the parent shares is a host datum (the bar's own question is #176). And check the
box is yours first: `ps -eo pid,pcpu,args --sort=-pcpu | head` — this ticket's first +0.35 was another
worktree's `validation-harness boot --frames 1400` holding a core. **Do not edit the tree while the check
runs**: its stamp reads a dirty tree as "the numbers are not a commit's".

## 4. Traps, as this tree has paid for them

1. **A brief's per-family table is a hypothesis until the *long* form is walked.** `EXT` is one row with two
   different cells — `ext` at column 2 for `.w`, `and` at column 3 for `.l` — and the wrong one is silent on
   the word form (16 corpus records). The shifts have the same shape of trap: the *memory* form's block is
   not the register form's.
2. **The clock column cannot see a flag.** Both of this session's broken cuts ran 317 500/317 500 exact
   clocks and were red on state alone (2 491/2 500, 1 702/2 500). Grade on `sr` first.
3. **`AluWide`'s passes are not symmetric** — mask vs value for the destination, `_u` on the first pass,
   column 3 only for rows 2/5/6/10/12. Read its doc before adding the sixth caller.
4. **`_aluo` and `_alue` are sixteen bits and the pair's order is semantics.** One wrong `High16` in
   `AluPair` took **3 047** MULU/MULS records red; `AluPair()` is the only place that order is written. The
   shift families read the pair in place, so this is their trap too.
5. **The carry out of the top bit needs a width above the operand's.** `(wide & ~mask)` is right at 8 and 16
   bits and silently wrong at 32 — `Arith` sums in a `ulong` and tests `(wide >> bits) & 1`; do not
   "simplify" it back.
6. **A flag rule a cell cannot hold gets a FINDINGS row, not a widened cell.** BCD is the case that will need
   one: its flags are the corpus's, not the manual's.
7. **The two-cell long is the owner's ruling** (2026-12-06): the die's shape stays, and a marginal G8 reading
   is measured rather than traded for. Do not restore a one-pass form to green a row.
8. **The row is the instruction word's PLA** (`Decode.AluRowOf`). A second selector keyed on a script's own
   local is the table #78 refused.
9. **`Set16H`/`Set16L` stay the only accessors for a half**; a coupler names which lane carried a write, never
   a second path to one field.
10. **`research/vendor` is not git-ignored** (only `research/vendor/m68000/` is), so `git add -A` stages the
    worktree's symlink. Stage explicit paths.
11. **Commit each verified slice at once.** This worktree shares `/opt/data/the-st` with other sessions, and a
    sibling's `git commit -a` sweeps uncommitted edits into its own commit.

## 5. Housekeeping, one line each

- The skill `the-st-68000-core`'s **SKILL.md is 101 KB and refuses patches** (100 k limit): it needs
  splitting into `references/` before anything lands there. This ticket's lessons went to
  `references/alu-matrix.md` and `references/datapath-tables.md`, which `skill_view` lists — extend those.
  One sentence in `SKILL.md` (~371, "`M68000.Micro.cs` needed `SrNzU`") is now false and **cannot be
  patched until the split**: `SrNzU` is deleted (`b0d2c42`) and the high word's pass is a cell.
- `research/m68000-silicon-implementation.md` §10.1's "+8" is fixed (`4dddaf9`); nothing else in that file is
  known to be stale, but nothing re-read it either.
- The branch is local, no PR. If the owner wants one, push `91-datapath` and open it with the after-records'
  tables; the campaign's rule is to land on a branch and leave `main` to his word.

## 6. Reading list

- `#91`'s body (scope, `Done`, traps); `#92` (`DCR` and the bit ops) and `#93` (the exception logic) for what
  each will want from the ALU.
- `the-st-91-after-the-cells.md` — the five families, the findings, the G8 per run, the census.
- `the-st-91-after-the-datapath.md` — the matrix's own landing and the G8 protocol's origin.
- `research/m68000-silicon-implementation.md` §10.1 (the AUs and the constants ROM), §10.2 (the matrix),
  §10.3 (the bit and BCD units — the measured-flags note).
- `research/vendor/m68000/m68000gen.py`: `alu_row` 1011–1076, `alu_ops` 723–740, `alu_masks` 742–779,
  `aluname()` ~1990, `inhibit_ccr` 1008/1685.
- `design/cpu-silicon.md` §1 band 1 and §2; `design/cpu-scripts.md` §2 (the vocabulary) and §5;
  ADR 0015 §3, §4, §10.
- Skills: `the-st-68000-core` — **`references/datapath-tables.md` first**, then `references/alu-matrix.md`,
  before touching a cell — and `the-st-perf-measurement` (the G8 protocol; its "one median of three is not
  the datum" rule carries this ticket's case).
