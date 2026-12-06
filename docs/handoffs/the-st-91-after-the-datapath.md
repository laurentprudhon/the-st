# `the-st` — `#91` the datapath: three slices landed, the matrix still owed

**Numbers** taken 2026-12-06 21:08 UTC on `0b00067` (branch `91-datapath`, off `main`'s `a9eadfa`),
Debug, from the tree root; the shape check's own stamp is `runs/20261206T210854Z/shape`, and it read
`child 0b00067 (working tree clean)` — the figures below are a commit's, not a dirty tree's.
**Read with**: `docs/handoffs/the-st-91-the-datapath.md` (the brief this session executed).
**Ticket state**: #91 is **not** done. §2.1, §2.2 and §2.3's data-file half landed; **§2.4, the ALU
matrix, is untouched** and is the whole of what remains (§3).

## 1. What landed, by slice

| commit | the words it was allowed | what moved |
|---|---|---|
| `248002f` | the constants ROM as a named helper; the FTU's constant not conflated with it | `AuConstant` (the 3-bit `au` field's byte deltas −4/−2/−1/+1/+2/+4), `AuPlus(AuConstant)` replacing `AuPlus(int words)` and its buried ×2, `AuPlusTwo()` delegating, `ConstToFtu(int)` → `FtuConstant(int)` with `const_to_ftu` named as a *different* field, and the four call sites (15 four times, 0 once at `rset1`) |
| `f7c1db0` | no script writes a register field directly — the data file | 36 raw `_d[…] =` in `M68000.Scripts.cs` → **0**; `SetD(rx, v)` (the `d` destination, whole cell), `SetD(rx, v, size)` (sized, `SizeMask` in one place), `SetAbh`/`SetAbl` (the same accessor rule on the address file), `AluPair()` (`merge_16_32(m_aluo, m_alue)` read once) |
| `0b00067` | the sections and the lanes, naming only | the NanoStore banner states the three sections and the six lanes with the transfers that ride each; `Registers.cs` names which section holds which half; `TransferDbhToLatch`/`TransferDblToDbin` (a long source's two data-bus lanes) replace the `_alub = High16(…)` + `_dbin = Low16(…)` pair at both sites; `ConstInstructionSize(index, size)` is the ROM's instruction-size entry with the `A7` byte rule in it |

`_d[…] =` sites over the whole CPU directory, before → after: **60 → 11**, and all 11 are not scripts
(8 public `D0–D7` setters in `M68000.cs`, 1 corpus-seam load in `M68000.SingleStep.cs`, 2 bodies of the
`Set16L`/`Set16H` accessors themselves). `M68000.Instructions.cs`'s 13 are still there: they belong to
`LineBAsync`/`LineCAsync`/`LineDAsync`/`MiscAsync`, which #89/#92 dissolve. `SetA(…)`'s 48 are
unchanged, on purpose — see §4(d).

## 2. The witnesses

| witness | `a9eadfa` (parent) | `0b00067` (this branch) |
|---|---|---|
| MAME state | 317 500 / 317 500, 127 files | **317 500 / 317 500**, 127 files |
| MAME exact-clock | 317 500 (100.0 %) | **317 500 (100.0 %)** |
| `decode-golden` | 65 536 / 65 536 | **65 536 / 65 536** |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | **60 167 / 60 167** |
| `boot --frames 800` folds | `92d362bc…` / `524c2002…`, desktop 787 | **`92d362bc…` / `524c2002…`, desktop 787** |
| shape check, four verdicts | — | **PASS** (`runs/20261206T210854Z/shape`) |
| G8, desktop window, 149 frames a side | median 6.09 ms (6.91 / 6.07 / 6.01) | **median 6.09 ms (6.16 / 6.09 / 5.96), delta −0.01 ms** |
| interface | — | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok |

The sharpest proof is the §2.3 slice's **failure**: the first cut of `AluPair()` read the high half with
`High16(_aluo)` and took **3 047** MULU/MULS records red ("MULS 003 … d3 00004ed0 (corpus 13114ed0)"),
because `_aluo` is sixteen bits and its *low* half is the product's high word. One statement, 3 047
records — the brief's trap 1, measured. `AluPair()` is now the single place that order is written.

## 3. What §2.4 still owes — and why it was not taken

The ticket's `Done` needs one thing more: *the flag rules are produced by the matrix's cells*. Nothing
of that landed, and landing half of it would leave the two models the ticket exists to end. What has to
move **together**, on this tree:

- **The row PLA.** `m68000gen.py:1011–1076` is the 16-line decode over the instruction word (row 0 =
  no row; 1 = DIV; 7 = MUL; 8/11 = the shifts; 12 = ADDX/SUBX; 13 = EOR/BTST; 14 = OR; 15 = OR/ADD).
  `AluWordAsync`'s `line switch` (`Scripts.cs:1494`) is that PLA compressed to five kinds; the matrix
  needs the real 16 answers, keyed on `_ird` and not on a script variable (brief trap 4).
- **The column.** Three nanocode bits → **eight** lines (`nanox(4)<<2 | nanox(3)<<1 | nanox(2)`,
  gen.py:1157; init = `nanox(5,2)==2`, finish = `==1`). Zero hits for `NIF` on this tree: it does not
  exist yet.
- **The cells.** `alu_ops` is 16 × 8 and `alu_masks` **two** 16 × 8 sets (the second is the finish pass),
  mask bits X N Z V C, and the emitted flag routine is the mask's letters plus `_u` when the cell is a
  finish/`arx` pass. That `_u` is `SrNzvcU`/`SrNzU`'s Z-clear-only rule arriving from the table.
- **`FlagWrite(mask)`.** One flag writer over `_isr`, replacing `SetLongFlags`, `SetLogicFlags`,
  `SetAddFlags`, `SetSubFlags`, `SetExchangeFlags`, `SrNzvc`, `SrNzvcU`, `SrNzU` — the rule being *the
  cell produces the five bits, the mask copies them*.
- **The long path as two passes.** `AluLongOp` (5 sites) + `SetLongFlags` (4 sites) becomes initiate
  then finish. **This needs an `AluAddC16` the tree does not have** (only `AluSubC16`); the carry-in
  add is `alu_add` + `alu_addc` in the listing and one of the matrix's column-3 entries.
- Then the six MUL/DIV ops (`AluAnd16` 28 sites, `AluSub16` 15, `AluSubC16` 1, `AluAdd16` 2, `AluSla` 7,
  `AluRoxr32mu/ms` 1/1) become cells of rows 1 and 7 that happen to be written as methods, and
  `alu_over` stays a named method outside the matrix (ticket trap 2, `_isr = N|V` on all 1 459 overflow
  records).

Order to take it, each with the corpus as witness and a FINDINGS row for any cell the corpus cannot
confirm: arithmetic rows (2, 5, 6) → logicals (4, 13, 14, 15) → shifts (3, 8, 9, 10, 11) → BCD (3, 9,
and the `arx` rows) → the long two-pass rewrite. Estimate on this tree: 2 substantive sessions — the
migration is 80-odd call sites and the long rewrite is the only one that changes a computation.

## 4. What the session found beside the ticket, and where each was filed

(a) **§10.1's "+8" is not an answer of the field.** The 3-bit `au` field's eighth answer is `db+ab`,
    not +8. Filed in `248002f`'s message; `research/m68000-silicon-implementation.md`'s §10.1 sentence
    is still wrong and is a one-line edit for the next session (the file was not touched: a research
    doc's correction wants its own commit with the citation).
(b) **`const_to_ftu` is not the adder's ROM.** Two fields: `nanox(49,3)` feeds `AU` (±1/±2/+4/`db+ab`),
    `nanox(39,4)==1` feeds the FTU with a constant the record does not publish (MAME: `m_ftu = 0x0f`).
    The microcode loads two values there — 15 five times, 0 once at `rset1` — and the old doc comment
    ("the constants ROM into the field register") is what made them look like one path. Now stated at
    `FtuConstant`.
(c) **The brief's "`AuPlus(-1)` and `AuMinusOne()` are the same step spelled two ways" is false.** They
    differ by exactly the buried ×2: `AuPlus(-1)` is −2 bytes (the reset's countdown), `AuMinusOne()` is
    −1 byte (the loop's unit step, where the adder is a counter and not an address). The enum removes
    the first; the second stays and says why in its doc.
(d) **35 of the 37 `SetA(…)` sites are not `(An)+`.** They are the listing's `m_da[ry] = m_au` — a
    *destination write* of an address the state already computed, including the staged mid-instruction
    commits (+2 then +4) that a fault's frame sees. Turning them into a `PostIncrement` idiom would
    have computed the *final* value where the listing stages it, so they stay, and `SetA`/`SetD` are
    named in the banner as the two write ports.
(e) **Two of the ticket's seven names have no site**: `TransferAbhToAth` (AT is one 32-bit cell here;
    `AtEqualsAu` is the listing's `m_at = m_au`) and `LatchAluOutput` (`_aluo` *is* the latch, written by
    every cell). Stated in `0b00067` rather than invented as methods with no caller.
(f) **`AuEqualsConsumed()` has zero call sites** and a doc comment that says the multiply's exit uses
    it. Dead helper; left in place (it documents a design the loops do not use) but the next session
    should decide: delete it, or make the loops use it.
(g) **The MOVE-to-memory post-increment had lost the `A7` byte rule** — `SizeBytes(size)` where every
    other site uses the SP rule. `ConstInstructionSize(reg, size)` now applies it there; the corpus is
    green with it (317 500), which is the record of the fix.
(h) **"108" is a grep, not a census.** 60 `_d[…] =` + 48 `SetA(…)` = 108, of which 73 are the ported
    scripts, 22 the legacy line handlers (#89/#92), 11 not scripts at all (public setters, the corpus
    seam, the accessors' own bodies). Quote the four numbers together or the `Done` sentence reads as
    more than it is.

## 5. Traps that turned out real

1. **`_aluo` is sixteen bits and the pair's order is semantics** — 3 047 records for one wrong `High16`
   (§2). The trap the brief numbered 1, paid for again.
2. **`research/vendor` is *not* git-ignored** (only `research/vendor/m68000/` is), so the worktree's
   symlink sweeps into `git add -A` and the first commit carried it. Fixed with `git rm --cached
   research/vendor` + `--amend`; a fresh session should do the `add` selectively or ignore the link.
3. **The shape check's fold pair is not the brief's.** The script judges the *blessed*
   `abaa6970…`/`781ad6cc…` pair (its own `--frames 1400` boot), while the brief's §3 quotes the
   `--frames 800` pair `92d362bc…`/`524c2002…`. Both are the same tree and both are unmoved; comparing
   one with the other reads as a moved fold.

## 6. The bar as it now stands

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · MAME **317 500/317 500
state and exact-clock**, 127 files · CLK `--corpus clk --dir tests/680x0/full` not re-run this session
(no clock moved; the corpus that gates is MAME) · `boot --frames 800` **`92d362bc…`/`524c2002…`**,
desktop 787 · shape check **PASS**, four verdicts, `runs/20261206T210854Z/shape` on `0b00067`, G8 median
**−0.01 ms** against `a9eadfa` on the 149-frame desktop window (parent 6.09, child 6.09), interface
`cpu-surface` PASS.
