# `the-st` — `#91` the datapath: the matrix landed for two families, five families still own their flags

**Numbers** taken 2026-12-06 21:37 UTC on `3acca86` (branch `91-datapath`, off `main`'s `a9eadfa`),
Debug, from the tree root; the shape check's own stamp is `runs/20261206T213713Z/shape`, and it read
`child 3acca86 (working tree clean)` — the figures below are a commit's, not a dirty tree's.
**Read with**: `docs/handoffs/the-st-91-the-datapath.md` (the brief this session executed).
**Ticket state**: #91 is **still not done**. §2.1, §2.2, §2.3's data-file half and **§2.4's word and long
two-operand families** landed; the single-operand families, `ADDX`/`SUBX`, the shifts, BCD and MUL/DIV
still produce their own flags (§3 says exactly where).

## 1. What landed, by slice

| commit | the words it was allowed | what moved |
|---|---|---|
| `248002f` | the constants ROM as a named helper; the FTU's constant not conflated with it | `AuConstant` (the 3-bit `au` field's byte deltas −4/−2/−1/+1/+2/+4), `AuPlus(AuConstant)` replacing `AuPlus(int words)` and its buried ×2, `ConstInstructionSize(index, size)` with the A7 rule, `ConstToFtu(int)` → `FtuConstant(int)` |
| `f7c1db0` | no script writes a register field directly — the data file | 36 raw `_d[…] =` in `M68000.Scripts.cs` → **0**; `SetD(rx, v)`, `SetD(rx, v, size)`, `SetAbh`/`SetAbl`, `AluPair()` |
| `0b00067` | the sections and the lanes, naming only | the three sections and six lanes in the NanoStore banner; `Registers.cs` names each half's section; `TransferDbhToLatch`/`TransferDblToDbin`; `ConstInstructionSize` at its three sites |
| `6314c53` | the record and the brief, re-taken | this file, and the brief's `0b00067` figures |
| `78ef2cb` | the ALU matrix, transcribed | `AluRow`/`AluColumn`/`AluOp`/`AluCell` (**93 cells of 128**, all from `alu_ops`/`alu_masks`), `Alu(row, column, a, b, finish, inhibitCcr)`, `FlagWrite(mask)`, `Decode.AluRowOf(op)`, `Arith`/`Logic`/`Extend`; the word family's tail asks for its cell; `WordAlu` + `SetWordFlags` deleted |
| `b449088` | a long is two cells; INHCC | `AluWide` as **two** passes + `inhibitCcr`; `AluLongOp` + `SetLongFlags` deleted. **Superseded by `3acca86` — history, not the tree's form** |
| `3acca86` | a long runs one pass, because two cost the bar | `AluWide` = one pass at thirty-two bits through the row's primary cell + that cell's mask; `RunCell` holds the dispatch once; the carry out of the top bit moved to a width above the operand's |

Counts on the tip: `AluCell` has **93 arms** with a body (of the dump's 128 cells, the rest are `none`);
`Alu`/`AluWide` have **9 call sites**; raw `_d[…] =` over the CPU directory **60 → 11** (8 public setters,
1 corpus seam, 2 accessor bodies); `M68000.Scripts.cs` has **0**.

## 2. The witnesses

| witness | `a9eadfa` (parent) | tip (`3acca86`) |
|---|---|---|
| MAME state | 317 500 / 317 500, 127 files | **317 500 / 317 500** |
| MAME exact-clock | 317 500 (100.0 %) | **317 500 (100.0 %)** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | **60 167 / 60 167** |
| `boot --frames 800` folds | `92d362bc…` / `524c2002…`, desktop 787 | **`92d362bc…` / `524c2002…`, desktop 787** |
| shape check, four verdicts | — | **PASS** (`runs/20261206T213713Z/shape`) |
| interface | — | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok |

G8, per slice — the campaign's one number that moved, and the reason `b449088` was reworked:

| tree | G8 median (desktop window, 149 frames a side) | verdict |
|---|---|---|
| `0b00067` (naming only) | **−0.01 ms** (`runs/20261206T210854Z/shape`) | PASS |
| `78ef2cb` (word family on the cells) | **+0.07 ms** (`runs/20261206T212351Z/shape`) | PASS |
| `b449088` (long as **two** passes) | **+0.35 ms** (`runs/20261206T213230Z/shape`) | **FAIL** — over `parent + 0.3` |
| `3acca86` (long as **one** pass) | **+0.28 ms**, one pair +1.65 (`runs/20261206T213713Z/shape`) | PASS, at the edge |

The sharpest proof is the one that failed: **+0.35 ms for the two-pass form**. The die runs two word
passes; this core does not, because the corpus measured the one-call form equivalent (FINDINGS 79) and the
bar is what pays for the difference. The two-cell form is transcribed in the table and *run* as one pass —
a decision the next session must not re-open without a new measurement.

## 3. What §2.4 still owes

The ticket's `Done` needs the flag rules of *all* 317 500 records from the cells. On `3acca86`, counting
flag writes that do not go through `FlagWrite`:

| where | sites | which families |
|---|---|---|
| `M68000.Scripts.cs` | 10 | `NEG`/`NEGX` (2), `MOVE`'s own NZ (1), `ADDX`/`SUBX` (2, `SetExchangeFlags`), `TAS` (2), `SWAP`/`EXT` and the byte quicks (3) — all `SetLogicFlags`/`SetAddFlags`/`SetSubFlags`/`SetExchangeFlags` |
| `M68000.Scripts.cs` | 44 | `SrNzvc`/`SrNzvcU`/`SrNzU` — the MUL/DIV loops' per-state latch copies. **Not the matrix's**: the loops write the latch once per microcycle, which is the mechanism those families have |
| `M68000.Instructions.cs` | 28 | the legacy `LineB/C/D` and `Misc` handlers — #89/#92's to dissolve |
| `M68000.cs` | 5 | the chip's own paths (the boundary, the exception), not an instruction's ALU |

Next in the brief's own order: the single-operand rows (`R11` NOT, `R10` NEGX, `R15` CLR/NEG/NOT/Scc — the
INHCC row whose column 2 writes a zero mask), then `ADDX`/`SUBX` (`R12`/`R10`, where `SetExchangeFlags`'
Z-only-cleared is the cell's mask plus `_u` and the helper can be deleted), then `TAS`. The shifts and BCD
are the last rows, and their families compute a whole shift rather than the microcode's one bit per cycle —
a family-sized change, not a cell.

## 4. What the session found beside the ticket, and where each was filed

(a) **§10.1's "+8" is not an answer of the field.** The 3-bit `au` field's eighth answer is `db+ab`.
    Filed in `248002f`'s message; `research/m68000-silicon-implementation.md` §10.1 still needs its
    one-line, cited edit.
(b) **`const_to_ftu` is not the adder's ROM** — two nanocode fields; the microcode loads 15 (five times)
    and 0 (`rset1`), and neither is a ROM entry. Stated at `FtuConstant`.
(c) **`AuPlus(-1)` and `AuMinusOne()` differ by exactly the buried ×2** (−2 bytes vs −1 byte). The brief's
    "the same step spelled two ways" is wrong; the enum removes the first.
(d) **35 of the 37 `SetA(…)` sites are not `(An)+`** — they are the listing's `m_da[ry] = m_au`, staged
    destination writes (including the +2-then-+4 commits a fault's frame sees).
(e) **Two of the ticket's seven names have no site**: `TransferAbhToAth` (AT is one cell; `AtEqualsAu` is
    the listing's `m_at = m_au`) and `LatchAluOutput` (`_aluo` *is* the latch, written by every cell).
(f) **`AuEqualsConsumed()` has no call sites** and a doc that says the multiply's exit uses it.
(g) **The MOVE-to-memory post-increment had lost the A7 byte rule**; `ConstInstructionSize` now applies it,
    corpus green.
(h) **"108" is a grep**: 60 `_d[…] =` + 48 `SetA(…)`, of which 73 ported scripts, 22 legacy handlers,
    11 not scripts.
(i) **The dump's two mask sets differ in column 1 alone** (every row but `R7`), so one table plus the rule
    "column 1's finish pass writes N and Z" replaces two tables — the patent's doubled column 1, as data.
(j) **`R15`'s column 2 writes no flags at all** — `CLR`/`NEG`/`NOT`/`Scc` is `INHCC`'s row inside the
    table, not a separate rule to add.

## 5. Traps that turned out real

1. **`_aluo` is sixteen bits and the pair's order is semantics** — one wrong `High16` in `AluPair` took
   **3 047** MULU/MULS records red. The brief's trap 1, paid for again.
2. **A faithful two-pass long costs the bar.** The matrix's columns 2 and 3 are the die's, and running
   both is +0.35 ms. Faithfulness here is a perf decision, not a correctness one: the corpus cannot tell
   the forms apart (FINDINGS 79), so G8 decides — and it said one pass.
3. **The carry out of the top bit needs a width above the operand's.** `(wide & ~mask)` cannot see the
   carry at thirty-two bits, so the first cut of the one-pass long would have cleared C on every 32-bit
   carry. `(wide >> bits) & 1` in a `ulong` is the form; caught before it shipped.
4. **`research/vendor` is not git-ignored** (only `research/vendor/m68000/` is) — the worktree's symlink
   sweeps into `git add -A`; `git rm --cached research/vendor` + `--amend` is the repair.
5. **The shape check's fold pair is not the brief's**: the script judges the blessed
   `abaa6970…`/`781ad6cc…` pair (its own 1400-frame boot), the brief quotes `--frames 800`'s
   `92d362bc…`/`524c2002…`. Both are the same tree; comparing them reads as a moved fold.

## 6. The bar as it now stands

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · MAME **317 500/317 500
state and exact-clock**, 127 files · CLK `--corpus clk --dir tests/680x0/full` not re-run this session (no
clock moved; the corpus that gates is MAME) · `boot --frames 800` **`92d362bc…`/`524c2002…`**, desktop 787
· shape check **PASS**, four verdicts, `runs/20261206T213713Z/shape` on `3acca86`, G8 median **+0.28 ms**
on the 149-frame desktop window against `a9eadfa` (one pair +1.65 — a spike; the median is what the rule
reads) · interface `cpu-surface` PASS. The margin is thin: a later slice that adds a hop to a hot path
needs its own measurement before it is believed.
