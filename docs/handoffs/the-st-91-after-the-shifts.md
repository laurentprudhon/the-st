# `the-st` — `#91` the datapath, remainder: the shifts and BCD ask the cells, and the matrix is whole

**Numbers** taken 2026-12-08 on branch `91-datapath`, tip `074f1a9` (`src/` is that commit's: the two
`SetD` calls of §1's last row; the commits after it are these records), off `main`'s `a9eadfa`. Debug,
from the tree root.
**The gate graded** `1302cfb` — the two behavioural slices, a clean tree: `scripts/validate.sh` on the
closing tip (`runs/20261208T005006Z`) and the shape check's nine runs (`…003719Z`, `…004003Z`, `…004242Z` on
a busy host; `…055047Z` … `…060148Z` on a quiet one). Corpus, folds and interface PASS everywhere; **G8's
delta is inside the bar on both pools** (eighteen pairs on the quiet host, median **+0.15 ms**) and its
**absolute passes there** (5.82 ms of 20.00, 6.42 on the desktop) — it reads red only when a sibling
session's harness held a core (§3).
**Read with**: `the-st-91-the-datapath.md` (the program this session executed, now the ticket's closing
state), and `the-st-91-after-the-cells.md` (the session that wired the five families).
**Ticket state**: **`#91`'s `Done` is met** for the families that are scripts. Every operation the matrix
names has a body (26 of them), the eight shift families and the three packed-decimal instructions ask their
cells, and no script in `M68000.Scripts.cs` writes a register field or a status bit by hand. What is left
in the tree is outside the ticket and named in §3.

## 1. What landed, by slice

| commit | the words it was allowed | what moved |
|---|---|---|
| `f8cd546` | the eight shifts ask the matrix, one place a microcycle | `Shift`/`ShiftKind` deleted with their 24 call sites. Eight methods, each three shapes of the listing: memory form `sftm1` (column 1) then `stmw2` (column 4); word/byte `srrw2` (column 1, the width pass) then the `srrw3` run; long `srrl2` (column 1, into the latch pair) then the `srrl3` run, `srrl4`'s merge and `srrl5`'s closing cell. Rows: ASR R2, ASL R3, LSL R4, LSR R5, ROXR R8, ROL R9, ROR R10, ROXL R11. `ShiftCell(op, a)` is the eight cells as one body at the `i=` field's width (the `*8`/plain/`*32` triples are one operation), and `AluOp.AndX` — `alu_andx`, the generator's 26th name — is in the table at R8/R11 column 1 |
| `1302cfb` | BCD asks two cells, and the flags say where they came from | `Abcd` (R3/2) and `Sbcd` (R9/2) transcribed from `m68000.h`, asked with `finish: true` for the dump's `arx` clear-only Z. `BcdCore` + `SetBcdFlags` deleted from `M68000.Instructions.cs` with their six call sites. FINDINGS row 94 |
| `074f1a9` | EXG's two writes name the register file's port | `m_da[rx] = …` at `ExchangeAsync`'s two writes → `SetD`, so the census's "no script writes a register field directly" is true of the whole file (it was 2) |
| (this record) | the after-record, the brief closed, two skill references extended | §4's seven findings, and `references/datapath-tables.md` / `references/alu-matrix.md` |

## 2. The witnesses

| witness | before (this session's own run on `b0d2c42`) | after (`074f1a9`) |
|---|---|---|
| MAME state | 317 500 / 317 500, 127 files | **317 500 / 317 500**, 127 files |
| MAME exact-clock | 317 500 (100.0 %) | **317 500 (100.0 %)** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | **60 167 / 60 167 (5 369 runtime)** |
| census (`decode-illegal-census.py`) | 0 / 0 | **0 / 0** |
| `boot --frames 800` | `92d362bc…` / `524c2002…`, desktop 787 | **`92d362bc…` / `524c2002…`, desktop 787** (sampled 789) |
| the gate's own folds (`--frames 1400`) | — | **`abaa6970…` / `781ad6cc…`, desktop executed 787 (778, sampled 789), 39 077.2 pops a frame** |
| interface | — | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok |

**What carried the ticket**: the corpus's `sr` column, and the *size* of the population it graded. The two
slices own **67 500 of the 317 500 records** — the eight shift families are 24 files of 2 500 (60 000:
every size of every family, `ASL.b` … `ROXR.w`) and the three packed-decimal files 7 500 — and not one
record changed value or clock. A whole-count helper and a per-microcycle cell agree on a run's last bit
whenever the derivation was right; the corpus is what says it was. The port's real witness is therefore the
reading against the listing, and the corpus only proves the reading is not wrong — which is the opposite of
this ticket's earlier slices, where a cell swap could be caught by a red file.

## 3. The bar, and the G8 row

**G8 was re-measured on a quiet host, and that is what the row was asking for.** The ticket's protocol is
three runs of three interleaved pairs, judged on the desktop window (149 frames a side) against `a9eadfa`;
the first series was taken with sibling sessions' `boot --frames 1400` harnesses on a core, so it was
re-taken at 05:50–06:01 with the host at load 0.99–2.23 and no harness running, and the gate was re-run
there too.

| series | runs | the pair deltas, median per run | pool |
|---|---|---|---|
| busy host (`00:37`, `00:40`, `00:42`, load ~1.9 with a harness) | 3 | −0.50 / −0.40 / +0.26 | nine pairs, median **+0.13**, range −2.29…+1.01 |
| **quiet host** (`05:50`–`06:01`) | **6** | **+0.23 / +0.32 / +0.10 / −0.09 / +0.23 / −0.07** | **eighteen pairs, median +0.15 ms, mean +0.17, range −0.31…+0.88** |

| run | stamp | deltas (desktop window) | median | child's frame median | parent's |
|---|---|---|---|---|---|
| A | `20261208T055047Z` | +0.41 / +0.16 / +0.23 | +0.23 | 6.15 ms | 5.88 ms |
| B | `20261208T055259Z` | +0.88 / −0.16 / +0.32 | +0.32 | 6.95 ms | 6.48 ms |
| C | `20261208T055509Z` | +0.46 / +0.09 / +0.10 | +0.10 | 6.43 ms | 5.88 ms |
| D | `20261208T055729Z` | −0.11 / +0.74 / −0.09 | −0.09 | 6.68 ms | 6.29 ms |
| E | `20261208T055940Z` | +0.26 / +0.23 / −0.28 | +0.23 | 6.32 ms | 6.12 ms |
| F | `20261208T060148Z` | +0.14 / −0.07 / −0.31 | −0.07 | 6.15 ms | 6.10 ms |

**The delta row is inside the bar** (parent + 0.3 ms) on both pools: +0.15 ms over eighteen pairs on the
quiet host, five of the eighteen above +0.3, two runs' medians negative, and the per-pair spread (±0.7 ms)
four times the median. What the series supports is **"no cost this instrument can resolve", not "a cost of
a fifth of a millisecond"** — the over-run medians do lean the child's way in five of the six runs (+0.05 to
+0.55 ms), and that bias is the size of the bar's own slack, which is exactly why the bar is a bar and this
row is a question for the owner rather than a verdict to file.

**The absolute row is the host's, and it flips.** On the busy host both trees read 7.18–8.26 ms over the run
and 7.48–10.11 on the desktop window against 6.66; on the quiet host, with the same binaries, 5.78–6.95 and
6.08–7.90 — and the **gate's own row passes there**: `scripts/validate.sh` on this tip
(`runs/20261208T005006Z`) reads **G8 5.82 ms a frame of 20.00, 6.42 on the desktop, budget 6.66 → PASS**
(`n` 936, 39 077.2 pops a frame, 2.49 a bus cycle), with every other row green — `cpu-surface` 0
divergences, G1/G2 (synthetic and the boot's own 4 844 864 words), G3, ADR 0008 §6, decode-golden and
decode-vectors, boot 787, G5's six rates, G6's 150 frames, G9's two images. On this host the parent alone
reads 5.78–6.61, so a red absolute here is a reading taken within a millisecond of the budget, not a tree's:
`#176`'s question, and it is why the run's loadavg is quoted beside every stamp.

**The gate's verdict on a quiet host is PASS, and the branch still stays local** — no PR was opened, `main`
is the owner's to move.

## 4. What the session found beside the ticket, and where each was filed

(a) **`alu_andx` is a 26th operation name, and `ROXL`/`ROXR`'s zero count needs it.** `m68000gen.py`
    selects it by `ALUInfo.is_rox_and` for column 1 of rows 8 and 11, and it is not a rename of `and`: it
    puts `X` into `C`. That is the whole of the manual's "at a count of zero, `C` takes `X`'s value", and
    with a plain `and` those records read red. Filed in `f8cd546`'s message, in the `AluOp` doc and in
    `references/datapath-tables.md`.
(b) **The `i=` field names a width, but its long *variant* exists for the eight shifts only.**
    `aluname()` appends `32` when `is_long` and the op is one of the eight (`m68000gen.py`:2054); every
    other function named on a long state is the word form. `srrl5`'s `alu_and(m_alub, 0xffff)` prints
    `i=.l....f` and is still 16 bits — N is bit 15 of the high word, not bit 31 of anything.
(c) **The long shift's closing cell was missing from the tree and is now wired.** `srrl5` is `sr_nz_u` on
    the high word; the old helper got the same flags out of the 32-bit result, so no record moves. The
    count-0 path is where the two shapes visibly coincide: with no turn run, `Z` is the *conjunction* of
    the width pass's low word and this pass's high word, which is the whole value.
(d) **BCD's second cell is one MAME drops**, and that is a FINDINGS row (94), not a cell: `asbb6`/`nbcr2`
    print `c=3`, `m=xnzvc`, `finish`, `a=aluo d=?`, and the unresolved `d` operand means the generator
    emits no call. The `_u` in the three instructions' flag write comes from `ALUInfo.arx`
    (`m68000gen.py`:1213), not from the state's `finish` bit — which is why `Abcd`/`Sbcd` are asked with
    `finish: true` and why the row says the flags are the corpus's and not the manual's.
(e) **The brief's per-family count for the shift files was wrong.** It said "426 each"; the corpus has
    **24** files (8 families × 3 sizes) of 2 500 each, so the slice's population is 60 000 and not 3 408.
    Re-derived on the tip from the gate's own `corpus-mame.txt`.
(f) **The census that said 42 latch copies in `Scripts.cs` now reads 34.** The eight memory shifts'
    `AluAnd16` + `SrNzvc` pair is the width pass's cell, and its `SrNzvc` went with it: 28 `SrNzvc` +
    6 `SrNzvcU`, all inside the MUL/DIV loops. Call sites rose 27 → 90 (`Alu` 17 → 80, `AluWide` 10).
(g) **"Zero raw `_d[…] =`" was 2, not 0.** `ExchangeAsync`'s two writes are the listing's `m_da[rx]` /
    `m_da[ry]` — a whole-register write to the file, the destination field choosing the file at runtime —
    and they now say `SetD`/`SetA` (`074f1a9`). The ticket's `Done` sentence is literally true now.

## 5. Traps that turned out real

1. **A whole-count derivation that is right is invisible.** All 24 shift files were green before the port
   and after it. A shift-family landing cannot be graded by the corpus alone; the grading is the reading
   against the listing, and the corpus only proves the reading is not wrong.
2. **The pair's order is per family.** `AluWide` merges `Merge16_32(_aluo, low)` (the ALU's high word
   first), the shifts merge `Merge16_32(_alue, _aluo)` — `alue` high, `aluo` low, the listing's own
   `merge_16_32(m_alue, m_aluo)` — and `AluPair()` is the multiply's `(aluo << 16) | alue`. Three
   spellings of one idea, and the wrong one is a plausible value.
3. **A cell's flags are not the operation's flags.** `rol`/`ror` set `X|C` in the cell and their mask has
   no X; `asl` keeps V from the status word and sets it on this turn's sign change; `Abcd`/`Sbcd` get
   clear-only Z from the `arx` bit. A body written from the manual's flag table instead of from the mask
   gets all three wrong, and §2's records are the only thing that says so.
4. **The G8 absolute is a host reading, and the parent can carry it.** Quoted, not re-rolled: §3.

## 6. The bar as it now stands

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state and exact-clock**, 127 files · `boot --frames 800` **`92d362bc…`/`524c2002…`**,
desktop executed 787 (sampled 789) · the gate's folds `abaa6970…`/`781ad6cc…` (its own `--frames 1400`
boot), desktop executed 787, 39 077.2 pops a frame · `cpu-surface` PASS (frozen) · G8 **delta inside the
bar** on both pools (quiet host: eighteen pairs, median **+0.15 ms**, range −0.31…+0.88; busy host: nine
pairs, median +0.13, range −2.29…+1.01) and **absolute PASS on a quiet host** — `scripts/validate.sh`
`runs/20261208T005006Z`: **5.82 ms a frame of 20.00, 6.42 on the desktop, budget 6.66** (`n` 936), every
other row green — and 7.2–8.3 ms for **both** trees when a sibling harness shared the box (`#176`).
