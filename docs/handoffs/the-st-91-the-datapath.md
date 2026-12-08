# `the-st` — `#91` the datapath: closed — the matrix is whole, and the residue is #92's and #93's

**Numbers** re-taken 2026-12-08 on branch `91-datapath`, tip `074f1a9`, off `main`'s `a9eadfa`. Debug,
from the tree root.
**Read first**: `the-st-91-after-the-shifts.md` — this session's two slices (the eight shift families and
BCD), the seven findings beside them, the G8 table per run and the census. This file is no longer a
program; it is the ticket's closing state.
**Next ticket**: `#93` (the exception logic) is unblocked and untouched, and **`#92` is unblocked too** —
it waited for the ALU to say what `DCR` has to be, and §1 is that answer.

## 0. What to do in a fresh session

The branch exists with 25 commits and every slice of the ticket is on it. Do not create a worktree.

```bash
cd /opt/data/the-st-wt/91-datapath
git log --oneline -1                       # 074f1a9's src/, plus this closing record
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug            # Build succeeded, 0 warnings
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                           # 65,536 / 65,536
$H decode-vectors                          # 60,167 / 60,167 (5,369 a runtime decision)
$H cpu-tests --corpus mame                 # 317,500 / 317,500 state; exact-clock 317,500 (100.0 %), 127 files
$H boot --frames 800                       # 92d362bc… / 524c2002…, desktop executed 787
```

Green before you touch it: a red one means you broke it. Export the env inside the same command string as
the run.

The branch is pushed as `91-datapath` and there is no PR: open one with the after-record's tables if the
owner wants it reviewed — the campaign's rule is that `main` is his to move. The gate is green on a quiet
host and its G8 absolute is a host reading on a busy one (`#176`).

## 1. What the tree hands you

**The matrix is whole.** `M68000.ControlStores.cs` holds 16 rows × 8 column lines as `AluRow`/`AluColumn`,
`AluCell(row, column)` as one switch, `Alu(row, column, a, b, finish, inhibitCcr)`, `AluWide(…)` (a long's
two cells), `RunCell(op)`, `FlagWrite(mask, clearOnlyZ)`, and the operation bodies `Arith`, `Logic`,
`Extend`, `ShiftCell` and `Bcd`. **Every one of the 26 `AluOp` members has a body**, so `RunCell`'s
`default: throw` is unreachable — it stays as the rule that an unwired cell says so.

The eight shifts are `ShiftCell` (one place a microcycle; the last turn's flags are the instruction's);
BCD is `Bcd` (one cell, the dump's `arx` clear-only Z). `Shift`/`ShiftKind` — the whole-count helper this
ticket twice wrote around — are deleted, and the eight families' blocks now read as three shapes of the
listing each (memory form, word/byte, long).

**The census, re-derived on this tip:**

| where | sites | what |
|---|---|---|
| `M68000.Scripts.cs` | **0** | raw `_d[…] =`, a register half written by hand, `SetLogicFlags`/`SetAddFlags`/`SetSubFlags`/`SetExchangeFlags` |
| `M68000.Scripts.cs` | 34 | `SrNzvc`/`SrNzvcU` (28 + 6), all inside the MUL/DIV loops — those loops' per-state latch copy, not the matrix's job (was 42) |
| `M68000.Scripts.cs` | 90 | `Alu(…)`/`AluWide(…)` call sites (was 27) |
| `M68000.Instructions.cs` | 28 | the legacy `LineB/C/D` and `Misc` handlers — #89's and #92's to dissolve; `SetExchangeFlags` lives there still |
| `M68000.cs` | 5 | the chip's boundary and exception paths |

**What #92 wants from the ALU, which now exists:** `AluRow`/`AluColumn`/`AluCell` and `Decode.AluRowOf(op)`
give `DCR`'s answer as a row/column pair instead of a five-kind enum. `AluLong` still exists and `Decode.A2`
still answers with it — the legacy handlers use it. Nothing new should be keyed on it.

## 2. What is left, and it is not this ticket's

- the legacy handlers' 28 sites (`M68000.Instructions.cs`) — #89's and #92's shape;
- the MUL/DIV loops' 34 latch copies — the loops' own mechanism (the earlier count of 42 included the eight
  memory shifts' `SrNzvc`, which this session's width pass absorbed);
- the chip's 5 sites (`M68000.cs`);
- the G8 **absolute** (6.66 ms), which both trees read above on this host — `#176` is open on it.

## 3. The bar

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state and exact-clock**, 127 files · `boot --frames 800` **`92d362bc…`/`524c2002…`**,
desktop executed 787 (sampled 789) · the gate's own folds `abaa6970…`/`781ad6cc…` (its `--frames 1400`
boot, desktop 787, 39 077.2 pops a frame) · `cpu-surface` PASS (frozen) · G8 **delta inside the bar**
on both pools — eighteen pairs on a quiet host (median **+0.15 ms**, range −0.31…+0.88) and nine on a busy
one (median +0.13, range −2.29…+1.01) — and **absolute PASS on a quiet host**: `scripts/validate.sh`
(`runs/20261208T005006Z`) reads **5.82 ms a frame of 20.00, 6.42 on the desktop, budget 6.66** (`n` 936),
with every other row green (`cpu-surface` 0 divergences, G1/G2/G3, ADR 0008 §6, decode-golden,
decode-vectors, boot 787, G5, G6, G9). On a host whose box a sibling harness shares, the same row reads
7.2–8.3 ms for **both** trees — `#176`, and it is why a run's loadavg is quoted beside its stamp.

## 4. Traps, kept for whoever touches a cell next

1. **A cell's flags are not the operation's flags.** The mask decides: `rol`/`ror` set `X|C` in the cell and
   their mask has no X; `asl` keeps V from the status word; `Abcd`/`Sbcd` are asked with `finish: true` for
   the dump's `arx` clear-only Z. Write the body from `m68000.h` and let the mask filter it.
2. **The `i=` field names a width, but its long *variant* exists for the eight shifts only** — `srrl5`'s
   `alu_and` is the word form on a long state.
3. **Three merges, three orders**: `AluWide`'s (`_aluo` high), the shifts' (`_alue` high), `AluPair`'s
   (`_aluo` high — the multiply's accumulator). Copy the one the listing names.
4. **A shift run is a loop of cells and the clocks are the loop's.** Do not restore a whole-count helper:
   it would be right on the corpus and wrong against the listing, which is what this ticket exists to end.
5. **The clock column cannot see a flag.** This ticket's broken cuts ran 317 500 exact clocks and were red
   on state alone.
6. **`runs/` is git-ignored and the gate stamps the tree mid-run** — commit before running it, and do not
   edit while it runs. Its G8 row reads the host: quote the parent's absolute beside the child's before
   calling anything a regression, and check `ps -eo pcpu,args --sort=-pcpu | head` first.
7. **`research/vendor` is not git-ignored** (only its `m68000/` contents are): stage explicit paths.

## 5. Reading list

- `#91`'s body (scope and `Done`); **`#92`** (`DCR` and the bit ops — it can read §1 now) and **`#93`** (the
  exception logic).
- `the-st-91-after-the-shifts.md` — this session; `the-st-91-after-the-cells.md` — the five families;
  `the-st-91-after-the-datapath.md` — the matrix's own landing and the G8 protocol's origin.
- `research/m68000-silicon-implementation.md` §10.1–§10.3 (the AUs, the constants ROM, the 15×5 matrix, the
  bit and BCD units).
- `research/vendor/m68000/m68000gen.py`: `alu_row` 1011–1076, `alu_ops` 723–740, `alu_masks` 742–779,
  `aluname()` 2052–2077, `inhibit_ccr` 1008/1685, `ALUInfo.is_rox_and` 1195, `arx` for `abcd`/`sbcd` 1213.
- Skills: `the-st-68000-core` — `references/datapath-tables.md` first (the shifts' and BCD's rows are in it
  now), then `references/alu-matrix.md` — and `the-st-perf-measurement` for the G8 protocol.
