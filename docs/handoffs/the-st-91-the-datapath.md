# `the-st` — `#91` the datapath, remainder: five families onto the cells

**Numbers** taken 2026-12-06 22:05 UTC on branch `91-datapath`, tip `7b2a130` (its `src/` is `533140a`'s —
the commits after that are docs and one comment), off `main`'s `a9eadfa`. Debug, from the tree root.
**Read first**: `the-st-91-after-the-datapath.md` — the witnesses, the ten findings beside the ticket, and the
G8 table per slice. This file is the *program* for what that one did not finish.
**Next ticket**: `#91`'s remainder, §2 below. `#93` (the exception logic) is the only other unblocked row, and
`#92` waits for the ALU to say what `DCR` has to be.

## 0. The one thing first

The branch exists — **do not create a worktree**, eleven commits are on it and the matrix is landed.

```bash
cd /opt/data/the-st-wt/91-datapath
git log --oneline -1                       # 7b2a130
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

The campaign's verdict is `scripts/cpu-shape-check.sh a9eadfa` — four rows, and its G8 row now needs the
protocol in §3, not one run.

## 1. What the tree hands you

**The matrix is in place** (`78ef2cb`, its long-path half amended by `533140a`). `M68000.ControlStores.cs`
holds `AluRow`/`AluColumn`/`AluOp`/`AluCell` — 93 of the dump's 128 cells, transcribed from `m68000gen.py`'s
`alu_ops`/`alu_masks` — plus `Alu(row, column, a, b, finish, inhibitCcr)`,
`AluWide(row, source, destination, inhibitCcr)` (the two cells of a long), `RunCell(op)`,
`FlagWrite(mask, clearOnlyZ)`, `Arith`/`Logic`/`Extend`, and `Decode.AluRowOf(op)` for the row PLA.
`WordAlu`, `SetWordFlags`, `AluLongOp`, `SetLongFlags` are **deleted**. The word and long two-operand
families ask for their cells.

**A cell with no body throws.** That is how an unwired cell says so — keep it, and wire families one at a
time. Do not add a silent default.

**`AluLong` (the five-kind enum) is being retired.** `Decode.A2` still answers with it and the legacy handlers
use it. Do not add to it and do not key anything new on it: the **row** is the cells' key.

**The census of what still writes flags itself** (re-derive it, it moves):

| where | sites | what |
|---|---|---|
| `M68000.Scripts.cs` | 10 | single-operand — one helper pair (`SingleOperandResult` + `SetSingleOperandFlags`) serving **both** blocks (`SingleOperandLongAsync` and `SingleOperandWordOrByteAsync`), 4 call sites, 2 of them `Set*Flags` — then `MOVE`'s own NZ (1), `ADDX`/`SUBX` (2), `TAS` (2), `SWAP`/`EXT`/MOVEQ (3) |
| `M68000.Scripts.cs` | 44 | `SrNzvc`/`SrNzvcU`/`SrNzU` — the MUL/DIV loops' per-state latch copies. **Not the matrix's job**: those loops write the latch once per microcycle, and that is the mechanism those families have |
| `M68000.Instructions.cs` | 28 | the legacy `LineB/C/D` and `Misc` handlers — #89's and #92's to dissolve |
| `M68000.cs` | 5 | the chip's own paths (the boundary, the exception), not an instruction's ALU |

**Landed beside the matrix** (do not re-do): the constants ROM (`AuConstant` ±4/−2/−1/+1/+2/+4,
`AuPlus(AuConstant)`, `ConstInstructionSize(index, size)` with the `A7` rule, `FtuConstant(int)`); the data
file's write port (`SetD(rx, v)`, `SetD(rx, v, size)`, `SetAbh`/`SetAbl`, `AluPair()`, 36 raw `_d[…] =` in
`Scripts.cs` → 0); the six lanes named in the NanoStore banner and in `Registers.cs`.

## 2. The asks, in the order to take them

One commit per slice, the corpus both columns as the witness, G8 pooled at the end (§3).

### 2.1 The single-operand block — start here; the table is already derived

`Scripts.cs`: `SingleOperandWordOrByteAsync` (and its long twin) compute the result with
`SingleOperandResult(kind, operand)` (a five-arm switch) and the flags with
`SetSingleOperandFlags(kind, operand, result, size)` (three arms: `SetSubFlags`, `SetExchangeFlags`, and an
inline NZVC). **Both methods die into cells.** Verified against the row PLA and the listing
(`python3 scripts/microcode-walk.py --op …`):

| kind | listing | row | column | mask |
|---|---|---|---|---|
| CLR | `alu_and8(r, 0)` · `sr_nzvc` | R4 | 2 | NZVC |
| NEG | `alu_sub8(r, 0)` · `sr_xnzvc` | R5 | 2 | XNZVC |
| NOT | `alu_not8(r)` · `sr_nzvc` | R11 | 2 | NZVC |
| NEGX | `alu_subx8(r, 0)` · `sr_xnzvc_u` | R10 | 2 | XNZVC, finish |
| TST | `alu_and8(r, 0xffff)` · `sr_nzvc` | R15 | **1** | NZVC |

Two reasons this is first: `TST` rides **column 1** (the width pass) while its siblings ride column 2, so the
block is the first place where the *column*, not the row, decides whether flags move — and `R15`'s column 2
writes a zero mask. The operand order flips per kind (`NOT` reads `a`; `AND`/`SUB` take `b − a` with `b` the
register), so write one small `(row, column, a, b)` mapping per kind instead of five special cases at the call
site. The long sizes go through `AluWide` (the two cells), the word/byte through `Alu`.
**Witness**: corpus, one kind at a time; the `SingleOperand` files plus the crawler's whole set.

### 2.2 `ADDX`/`SUBX` — the ticket's own named case

`ExchangeLongAsync` (`Scripts.cs`), two sites, both `SetExchangeFlags`. Rows: ADDX → `R12`, SUBX → `R10`,
column 2, and the `arx` bit gives the finish form (`alu_addx8`/`alu_subx8` · `sr_xnzvc_u`). Z-only-cleared is
**the cell's mask plus `_u`**, so the helper dies here. If a record disagrees it is a FINDINGS row, not a
widened cell (trap 3).
**Witness**: the `ADDX`/`SUBX` files, then the corpus.

### 2.3 The rest of the data ops

- `TestAndSetAsync` — `TAS` is `alu_or8(ftu, r)` then `alu_and8(alub, 0xffff)` · `sr_nzvc`: **R15 column 2
  (mask 0, no flags) then column 1**. Two cells in one state, which is why it reads oddly today.
- `SwapAsync` — `alu_and(high, 0xffff)` · `sr_nzvc`, then `alu_and(alub, 0xffff)` · `sr_nz_u`: **R9 column 1
  twice, the second as a finish pass** (mask NZ, Z clear-only). `SrNzU`'s only caller is here; it goes with
  this slice.
- `ExtendLongAsync` — `alu_ext(r)` · `sr_nzvc`: **R8 column 2**.
- `MoveScriptAsync` — `MOVE`'s NZ write is `alu_and(r, 0xffff)` · `sr_nzvc`, i.e. **R2 column 1** for the word
  form and the width pass twice for the long (`alu_and`, then `sr_nz_u`: `--op 3000`, `--op 203c`).
- `MoveQuickAsync`'s site: derive it the same way; do not copy this line.

### 2.4 The legacy handlers' 28 — with #92, not here

`LineB/C/D` and `Misc` still call `SetAddFlags`/`SetSubFlags` directly, and `Misc` is where `DCR`'s bit ops
live. Their dissolution is #89's and #92's shape; converting their flag calls now would put a third spelling
of the same rule inside a file #92 rewrites.

### 2.5 Shifts and BCD — family-sized, last

`Shift(value, count, size, ShiftKind, left)` computes a whole shift at once, where the die shifts one place
per microcycle through `ALUO:ALUE`; moving the eight shift families onto cells changes *how* they compute, and
the clocks are scripted independently of it. BCD (`alu_abcd8`/`alu_sbcd8`) is two ops the corpus pins —
`§10.3`: those flags were black-box measured — so they land as cells only with a FINDINGS row beside them.

## 3. The bar, and how to read the G8 row now

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census
(`python3 scripts/decode-illegal-census.py`) 0/0 · MAME **317 500/317 500 state and exact-clock**, 127 files ·
`boot --frames 800` **`92d362bc…`/`524c2002…`**, desktop executed 787. None of these may move: a moved fold is
a bug in the diff, not a re-bless to ask for.

The shape check's four rows: corpus, folds, G8, interface. `cpu-surface` is frozen (ADR 0015 §1) and
`tools/cpu-dissection/gen.py` + a Release build of both variants is the interface row — a datapath that needs
a new public property has left the manual's surface.

**G8 needs three runs now.** It judges the median of three interleaved Release pairs against `parent + 0.3 ms`
on the **desktop window** (149 frames a side), and one run decides nothing below ~0.35 ms on this host: the
same commit (`533140a`) read **+0.33**, then **−0.09**, then **+0.05** — and the +0.05 run *failed on the
absolute* (7.06 ms against the 6.66 budget) while the parent itself read 6.99 that run. Nine pairs pooled to
**+0.05**.

So: **three runs, pool the nine pairs, quote the pool with its range.** A single FAIL is a draw, not a
finding; a single PASS is not proof either. **Read the parent's absolute against the budget before the
delta** — a red absolute the parent shares is a host datum (the bar's own question is #176). And check the box
is yours first: `ps -eo pid,pcpu,args --sort=-pcpu | head` — this ticket's first +0.35 was another worktree's
`validation-harness boot --frames 1400` holding a core.

Current pooled row on `533140a`/`7b2a130`: **+0.05 ms**, inside the bar by 0.25.

## 4. Traps, as this tree has paid for them

1. **`_aluo` and `_alue` are sixteen bits and the pair's order is semantics.** One wrong `High16` in
   `AluPair` took **3 047** MULU/MULS records red; `AluPair()` is now the only place that order is written.
2. **The carry out of the top bit needs a width above the operand's.** `(wide & ~mask)` is right at 8 and 16
   bits and silently wrong at 32 — the carry leaves the word. `Arith` sums in a `ulong` and tests
   `(wide >> bits) & 1`; do not "simplify" it back.
3. **A flag rule a cell cannot hold gets a FINDINGS row, not a widened cell.** `ADDX`'s Z-only-cleared turns
   out to be the mask plus `_u`, so it should fall out — if a record disagrees, that is the row to write.
4. **The two-cell long is the owner's ruling** (2026-12-06): the die's shape stays, and a marginal G8 reading
   is measured rather than traded for. `3acca86`'s one-pass form is history; do not restore it to green a row.
5. **The row is the instruction word's PLA** (`Decode.AluRowOf`). A second selector keyed on a script's own
   local is the table #78 refused.
6. **`Set16H`/`Set16L` stay the only accessors for a half**; a coupler names which lane carried a write, never
   a second path to one field.
7. **`research/vendor` is not git-ignored** (only `research/vendor/m68000/` is), so `git add -A` stages the
   worktree's symlink. Stage explicit paths.
8. **Commit each verified slice at once.** This worktree shares `/opt/data/the-st` with other sessions, and a
   sibling's `git commit -a` sweeps uncommitted edits into its own commit.

## 5. Housekeeping, one line each

- `research/m68000-silicon-implementation.md` **§10.1 still says "+8"**; the 3-bit `au` field's eighth answer
  is `db+ab`. One cited sentence, its own commit.
- The skill `the-st-68000-core`'s **SKILL.md is 100.5 KB and refuses patches** (100 k limit): it needs
  splitting into `references/` before the next lesson lands there. This ticket's lesson went to
  `references/alu-matrix.md`, which `skill_view` lists.
- `AuEqualsConsumed()` has **no call sites** and a doc claiming the multiply's exit uses it — delete it or make
  the loops use it, but decide.
- The branch is local, no PR. If the owner wants one, push `91-datapath` and open it with the after-record's
  tables; the campaign's rule is to land on a branch and leave `main` to his word.

## 6. Reading list

- `#91`'s body (scope, `Done`, traps); `#92` (`DCR` and the bit ops) and `#93` (the exception logic) for what
  each will want from the ALU.
- `the-st-91-after-the-datapath.md` — witnesses, the ten findings, the G8 table per slice, the census.
- `research/m68000-silicon-implementation.md` §5.1 (sections and lanes), §9 (the nanocode's fields), §10.2
  (the matrix), §10.3 (the bit and BCD units).
- `research/vendor/m68000/m68000gen.py`: `alu_row` 1011–1076, `alu_ops` 723–740, `alu_masks` 742–779,
  `aluname()` ~1990, `inhibit_ccr` 1008/1685.
- `design/cpu-silicon.md` §1 band 1 and §2; `design/cpu-scripts.md` §2 (the vocabulary) and §5;
  ADR 0015 §3, §4, §10.
- Skills: `the-st-68000-core` — **`references/alu-matrix.md` first**, before touching a cell — and
  `the-st-perf-measurement` (the G8 protocol; its "one median of three is not the datum" rule now carries
  this ticket's case).
