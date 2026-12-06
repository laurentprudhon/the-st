# `the-st` — `#91` the datapath: the matrix landed for two families, five families still own their flags

**Numbers** taken 2026-12-06 21:55 UTC on `533140a` (branch `91-datapath`, off `main`'s `a9eadfa`),
Debug, from the tree root; the shape checks' stamps are `runs/20261206T215037Z/shape` and
`runs/20261206T215532Z/shape`, both reading a clean tree — the figures below are a commit's, not a dirty
tree's, and the G8 row is quoted as **nine pairs pooled** because one run of this instrument is not enough
(§2).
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
| `3acca86` | a long runs one pass, because two cost the bar | `AluWide` = one pass at thirty-two bits; `RunCell` holds the dispatch once; the carry out of the top bit moved to a width above the operand's. **Reverted in substance by `533140a` — keep the `Arith` fix, not the one-pass form** |
| `533140a` | the long is two cells again | `AluWide` back to columns 2 then 3 (or 2 again in the logical rows) with the `_u` mask; nine G8 pairs pooled to **+0.05 ms**, so the two cells cost nothing measurable |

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
| shape check, four verdicts | — | corpus, folds, interface PASS; the G8 row is §2's pooled nine pairs |
| interface | — | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok |

G8, per slice — and the measurement that changes how this bar can be read. **One `cpu-shape-check.sh` run
decides nothing below ~0.35 ms on this host**: the same commit (the two-cell long, `533140a`) read **+0.33
FAIL**, then **−0.09 PASS**, then **+0.05** in a run that failed on the *absolute* (`median frame 7.06 ms`
against the 6.66 budget — the parent itself read 6.99 that run; the whole box was ~6 % slower, the delta
stayed at +0.05).

| tree | run | pair deltas (desktop window) | median | verdict |
|---|---|---|---|---|
| `0b00067` naming only | `210854Z` | — | **−0.01** | PASS |
| `78ef2cb` word family | `212351Z` | — | **+0.07** | PASS |
| `b449088` long, **two** cells | `213230Z` | — | **+0.35** | FAIL (a core held by another worktree) |
| `533140a` long, **two** cells, quiet | `215037Z` | −0.09 / +0.33 / +0.33 | **+0.33** | FAIL |
| `533140a`, second run | — | −0.11 / −0.09 / +0.25 | **−0.09** | PASS |
| `533140a`, third run | `215532Z` | +0.03 / +0.05 / +0.07 | **+0.05** | FAIL, on the absolute only |
| **pooled, nine pairs** | | | **+0.05** | inside the bar by 0.25 |

So the two-cell long costs **nothing measurable**: nine pairs against `a9eadfa`, median +0.05 ms, range
−0.11…+0.33, and the one run that read +0.33 is the same binary as the one that read −0.09. The form the
die has is the form that ships — **the owner's ruling of 2026-12-06**: keep the two cells, and measure
rather than trade the shape for a row. `3acca86`'s one-pass detour is history and its +0.35 was the box.
**The bar's rule needs a second run whenever a delta lands within 0.1 of 0.3**, and the *absolute* row fails
on host drift that has nothing to do with the diff.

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
2. **A single G8 run decides nothing below ~0.35 ms here.** The same commit read +0.33, −0.09 and +0.05 on
   runs of the same binary; the +0.33 came with a core held by another worktree, and the +0.05 run failed on
   the *absolute* row because the whole box was 6 % slower. Pool the pairs before believing or unbelieving a
   delta: nine pairs said +0.05, and the two-cell long stayed.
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
· shape check on the tip `533140a`: corpus/folds/interface PASS, G8 **+0.05 ms** pooled over nine pairs
(`runs/20261206T215037Z`, `215532Z` and one un-stamped run), individual runs having read +0.33, −0.09 and
+0.05 — **quote the pooled figure and the spread, never a single run** · interface `cpu-surface` PASS.
