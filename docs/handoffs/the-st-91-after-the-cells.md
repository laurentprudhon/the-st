# `the-st` — `#91` the datapath: the five families ask the cells, and the scripts stop writing flags

**Numbers** taken 2026-12-07 on branch `91-datapath`, tip `b0d2c42` (its `src/` is that commit's: the
deletion of `SrNzU` and one comment; the commits beside it are a research note and these records), off
`main`'s `a9eadfa`. Debug, from the tree root.
**The gate graded `b0d2c42`**, a clean tree, three runs: `runs/20261207T230309Z/shape`,
`…230524Z/shape`, `…230726Z/shape` — all four verdicts PASS, nine G8 pairs pooled to **+0.14 ms**.
**Read with**: `docs/handoffs/the-st-91-the-datapath.md` (the program this session executed, now rewritten for
what is left), and `the-st-91-after-the-datapath.md` (the session that landed the matrix itself).
**Ticket state**: #91 is **still not done**. The single-operand block, `ADDX`/`SUBX`, `TAS`, `SWAP`, `EXT`,
`MOVE`, `MOVEQ` now take their cells; **no script in `M68000.Scripts.cs` writes a status bit by hand any
more**. What is left is §2.5's family-sized half — the eight shift families and BCD — and the legacy
handlers' 28 sites, which are #89/#92's.

## 1. What landed, by slice

| commit | the words it was allowed | what moved |
|---|---|---|
| `83ef92a` | the single-operand block asks the cells, and the helper pair dies | `SingleOperandCell(kind)` is the block's one table: `CLR` R4/2 · `NEG` R5/2 · `NOT` R11/2 · `NEGX` R10/2 (`chain`) · `TST` R15/**1**. `SingleOperandResult` + `SetSingleOperandFlags` deleted, four call sites converted. `AluWide` grew two facts: `column` (a comparison rides the width pass twice) and `chain` (`arx` rows write `_u` on the first pass too); R10/R12 joined the rows whose high word rides column 3 |
| `c6f7bfc` | ADDX/SUBX ask row 12 and row 10, and SetExchangeFlags leaves the scripts | `ExchangeLongAsync`'s two sites: `AluWide(row, source, destination, chain: true)`, row = `subtract ? R10 : R12` |
| `ff64a1e` | TAS, SWAP, EXT, MOVE and MOVEQ ask their cells | `TAS` R15/2 `or` + R15/1 `and`; `SWAP` R9/1 twice (second a finish pass); `EXT.L` R8/**3**; `MOVEQ` R2/1; `MOVE` word R2/1, long register R2/1 twice, and `MoveLongLowFlags`/`MoveLongHighFlags` one cell each (so a fault between the words still leaves the high half's N/Z) |
| `8b5a9db` | docs: the MOVE comment says width pass | a comment's two words and its indentation |
| `4dddaf9` | research: the constants ROM's eighth answer is the offset register, not +8 | §10.1's one sentence, with the field (`au_cntrl = nanox(nano, 49, 3)`) and the file named |
| `b0d2c42` | the after-record, the brief rewritten, and `SrNzU`'s last caller goes | `SrNzU` deleted (no call site once `MoveLongHighFlags` became a cell) and the fact its doc held — `sr_nz_u` leaves V and C, `_u` clears them, `0x10` vs `0x12` on 252 records — moved to that method's comment; this record and the brief for §2.5 |

The census, re-derived on the tip: `M68000.Scripts.cs` has **0** calls to `SetLogicFlags`/`SetAddFlags`/
`SetSubFlags`/`SetExchangeFlags` (was 10). What is left there is the MUL/DIV loops' latch copies — 36
`SrNzvc` + 6 `SrNzvcU` + 0 `SrNzU` (was 44; the two that went with the slices were `SWAP`'s `SrNzU` and the
`MOVE` long helpers' own `SrNzvc`/`SrNzU`, which are cells now) — and those are the mechanism those families
have, not the matrix's. `M68000.Instructions.cs` still holds 28 sites and
`M68000.cs` 5, both exactly as the brief censused them.

`Alu`/`AluWide` now have **21** call sites in `Scripts.cs` (was 9).

## 2. The witnesses

| witness | before (my own run on `c1b6229`) | after (`8b5a9db`) |
|---|---|---|
| MAME state | 317 500 / 317 500, 127 files | **317 500 / 317 500**, 127 files |
| MAME exact-clock | 317 500 (100.0 %) | **317 500 (100.0 %)** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | **60 167 / 60 167 (5 369 runtime)** |
| `boot --frames 800` | `92d362bc…` / `524c2002…`, desktop 787 | **`92d362bc…` / `524c2002…`, desktop 787** |
| the gate's own folds (`--frames 1400`) | — (not mine to measure) | **`abaa6970…` / `781ad6cc…`, desktop executed 787, 39 077.2 pops a frame** |
| interface | — | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok |

**What carried the ticket**: the corpus's `sr` column, not its clocks. Both cuts I got wrong (the `NEGX.b`
clear-only form and `TST.l`'s un-halved second operand) ran at **317 500 exact clocks — 100.0 %** and were red
on state alone (2 491/2 500 and 1 702/2 500). A flag rule is invisible to the clock column; that is the
argument for the corpus's *state* half in one line.

**G8 — three runs, nine pairs, the desktop window (149 frames a side), against `a9eadfa`:**

| run | stamp | the three pair deltas | median |
|---|---|---|---|
| 1 | `20261207T230309Z` | +0.23 / +0.14 / +0.01 | **+0.14** |
| 2 | `20261207T230524Z` | +0.09 / +0.30 / +0.08 | **+0.09** |
| 3 | `20261207T230726Z` | +0.22 / +0.58 / −0.02 | **+0.22** |
| **pooled** | | nine pairs | **+0.14 ms**, mean +0.18, range −0.02…+0.58 |

Inside the bar (parent + 0.3 ms) by 0.16. The spread is the instrument's own: +0.58 and −0.02 are three
runs apart on one binary, and the run that read +0.58 as one pair read +0.22 as its median. Nothing here is a
cost to trade for a row: the cells replace arithmetic that was there, and the two-cell long was already the
shape. (An earlier three-run series on `8b5a9db` — the same `src/` less `SrNzU`'s deletion — pooled to
+0.12, range −0.30…+0.68; the two series are the same answer.)

## 3. What §2.5 still owes, and where it is written

The eight shift families (ASL/ASR/LSL/LSR/ROL/ROR/ROXL/ROXR) and BCD (ABCD/SBCD/NBCD). Derived this session
and written into the brief: each shift family rides **column 4** of its own row — `0xe320` ASL `r=3 c=4`,
`0xe020` ASR `r=2 c=4`, `0xe128` LSL `r=4 c=4`, `0xe028` LSR `r=5 c=4`, `0xe138` ROL `r=9 c=4`, `0xe038` ROR
`r=10 c=4`, `0xe130` ROXL `r=11 c=4`, `0xe030` ROXR `r=8 c=4` — with XNZVC in all but ROL/ROR (NZVC), and
the width pass at column 1 first. The reason they are family-sized and not a cell swap: `Shift(...)` computes
a whole shift in one call, while the die shifts one place per microcycle through `ALUO:ALUE`, and the clocks
are scripted independently.

## 4. What the session found beside the ticket, and where each was filed

(a) **`EXT.L` rides `R8` column 3, not column 2.** The brief's table said R8/2 with `alu_ext`; the dump's
    `ext_l_ds`/`extr1` is `alu_and(m_da[ry], 0xffff)` at `c=3`, because the sign extension itself is the
    adder's `m_at = ext32(...)` and the ALU only flags the low word. Column 2 is EXT.**W**'s cell, and
    `Extend` sign-extends a *byte* — routed through it, `EXT.l` would have flagged bit 7 of the low byte.
    Filed in `ff64a1e`'s message.
(b) **`NEGX`'s `_u` is at every width and every pass**, including the single pass of `NEGX.b`/`.w`: MAME
    spells it `_u` there through the `arx` bit, and the dump's two mask sets agree at column 2. My first cut
    took it as a plain XNZVC at one pass and the corpus read 2 491/2 500.
(c) **A comparison's second operand is the width mask on both passes** and must not be halved: `TST.l`'s
    second `and` runs `alu_and(high16(d), 0xffff)` with the 0xffff intact, and `High16(0xFFFF)` = 0 made the
    first cut write zero → 1 702/2 500.
(d) **The high word rides column 3 on the `arx` rows too** — `nnrl2` is `subc` at `c=3` for NEGX.l and
    `rorl3` is `addx` at `c=3` for ADDX.l. `AluWide`'s row set was `{R2, R5, R6}`; without R10/R12, NEGX.l's
    high half would have run `subx` a second time and counted X twice.
(e) **`SetExchangeFlags` does not die here**, and the brief's promise that it would was wrong: the legacy
    `NEGX` handler (`M68000.Instructions.cs:669`) and `ExchangeArithmeticAsync` (`:1318`) still call it.
    Those are #89/#92's to dissolve, exactly like the rest of that file's 28.
(f) **The previous record's finding (f) is wrong**: `AuEqualsConsumed()` has exactly one call site —
    the multiply's exit, `M68000.Scripts.cs:3842` — and the doc that says so is right. A grep for the name
    missed a call 25 lines below the comment that describes it.
(g) **`SrNzU` is gone, and it was `MoveLongHighFlags` that owned it** — the brief blamed `SWAP`, which used
    `SetLogicFlags` and never called it. Once the `MOVE` helpers became cells, `SrNzU` had no call site in the
    tree at all, so `b0d2c42` deletes it and keeps the one fact its doc held (V and C standing, `0x10` vs
    `0x12` on 252 records) where the mechanism now lives.

## 5. Traps that turned out real

1. **A brief's per-family table is a hypothesis until the *long* form is walked.** EXT is one row with two
   different cells — `ext` at column 2 for `.w`, `and` at column 3 for `.l` — and the word form passes
   through the wrong one silently: the corpus's `EXT` records are 16 of 317 500.
2. **`AluWide`'s two passes are not symmetric**, and each asymmetry bit once: the destination is halved only
   when it is a value and not a mask; the first pass may need the `_u` form (`chain`); and the second pass's
   column depends on the row, not on the call.
3. **The clock column cannot see a flag.** Both broken cuts ran 317 500/317 500 exact clocks; only the `sr`
   column moved. Grade a flag migration on state first.
4. **`runs/` is git-ignored, the gate stamps the tree mid-run.** Editing a file while `cpu-shape-check.sh`
   runs makes its stamp read a dirty tree; the first attempt at this session's G8 was killed for exactly
   that (one comment edit) and re-run from a committed tree.

## 6. The bar as it now stands

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · MAME **317 500/317 500
state and exact-clock**, 127 files · `boot --frames 800` **`92d362bc…`/`524c2002…`**, desktop 787 · the
gate's folds `abaa6970…`/`781ad6cc…` (its own `--frames 1400` boot), desktop executed 787, 39 077.2 pops a
frame · the gate's four verdicts on `b0d2c42`: corpus, folds, interface PASS and G8 **+0.14 ms pooled over
nine pairs** (`runs/20261207T230309Z`, `…230524Z`, `…230726Z`; individual pairs read −0.02…+0.58) ·
interface `cpu-surface` PASS.
