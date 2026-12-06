# `the-st` — `#91` the datapath: three sections, two lanes, and the ALU's 15×5 matrix

**Numbers** taken 2026-12-06 20:40 UTC on `7a19018` (`main`, the `#90` merge), Debug, from the tree root
(the gate's stamp is `runs/20261206T202711Z`, and it is the merge commit's own row).
**Trees in it**: `#172` (the bench), `#81` (MOVEM), `#89` (the decode), `#90` (the sequencer, whole).
**Next ticket**: this one — `#91`. `#93` (the exception logic) is the only other unblocked row, and `#92`
waits for `#91`'s ALU to say what `DCR` has to be.

## 0. The one thing first

```bash
cd /opt/data/the-st && git fetch origin
git worktree add -b 91-datapath /opt/data/the-st-wt/91-datapath origin/main
cd /opt/data/the-st-wt/91-datapath
ln -s /opt/data/the-st/tests/680x0/mame  tests/680x0/mame      # git-ignored, absent in a new worktree
ln -s /opt/data/the-st/tests/680x0/full  tests/680x0/full
ln -s /opt/data/the-st/research/vendor   research/vendor
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                                 # Build succeeded, 0 warnings
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                     # 65,536 / 65,536 words
$H decode-vectors                    # 60,167 / 60,167 (5,369 a runtime decision)
$H cpu-tests --corpus mame           # 317,500 / 317,500 state; exact-clock 317,500 (100.0 %)
$H boot --frames 800                 # 92d362bc… / 524c2002…, desktop executed 787
```

The gate is `scripts/validate.sh` (PASS on `7a19018`, §3); the campaign's verdict is
`scripts/cpu-shape-check.sh <parent>` — four rows, and on this ticket the **interface row** and G8 are the
ones that bite (§2.3).

## 1. What the tree hands you

**The atoms exist and the lanes do not.** `M68000.ControlStores.cs` (856 lines) holds `NanoStore`'s
sixteen-bit arithmetic and the two stores' vocabulary; `M68000.Registers.cs` (188) holds one 32-bit cell
per register with the section accessors `Set16H`/`Set16L` and nothing else. There is **no `AB`/`DB` lane
name anywhere**, and no coupler: a write to a register half is `_d[rx] = …` or `Set16H(rx, …)` with no
statement of *which section's lane* carried it.

**What the scripts write directly today** (the ticket's "no script writes a register field directly"):

| site | count on `7a19018` |
|---|---|
| `_d[…] =` (a whole-register write in a script) | 60 |
| `SetA(…)` (an address register written in a script) | 48 |
| `_a[…]` (its storage, read or written) | 18 |
| `_d[…]` read or written | 207 |
| `Set16L` / `Set16H` (the section accessors' call sites) | 27 / 9 |

**The ALU today is ten methods and a five-kind enum, not a matrix.**

| name | call sites in `Scripts.cs` | what it is |
|---|---|---|
| `AluLongOp(a, b, AluLong)` | 5 call sites — three pass a `kind` the decode's opmode produced (`Or`/`And`/`Eor`/`Sub`/`Add`), two pass `Sub` literally | one 32-bit operation, width-masked for the word forms |
| `AluAnd16` | 28 | the only 16-bit logical |
| `AluSub16` / `AluSubC16` / `AluAdd16` | 15 / 1 / 2 | the 16-bit arithmetic |
| `AluSla` | 7 | `alu_sla0`/`alu_sla1`, the divide's shift |
| `AluRoxr32mu` / `AluRoxr32ms` | 1 / 1 | the multiply's rotate |
| `AluOver` | 2 | the divide's overflow verdict (not a flag rule — §4's trap 2) |
| `SetLongFlags` | 4 | the 32-bit flag write, `extend: false` for a comparison |
| `SrNzvc` / `SrNzvcU` / `SrNzU` | 37 / 6 / 1 | the flag writes, one per cell's XN Z V C in the listing |

There is **no `AluOr16`, no `AluEor16`, no `AluOr`, no `AluEor`** — grep returns 0 for all four: the 16-bit
OR and EOR are `AluLongOp`'s kinds and `AluAnd16` is the only named 16-bit logical. `AluExt` exists and has
no caller. That asymmetry is the ticket's first finding, not a defect to fix quietly: the matrix's rows are
the die's function *sets*, and today's names group them by C# convenience instead.

**The row selector already exists, in the scripts, as a switch on the line.** `AluWordAsync` (line 1494)
maps the instruction's top nibble to a kind — `0x8 → Or`, `0x9 → Sub`, `0xC → And`, `0xD → Add`, and line
B's opmode to `Eor` or `Sub` (EOR writes, CMP does not) — which is the 15-row PLA's answer compressed to a
five-kind enum chosen in one function. **The column does not exist at all**: there is no `NIF0–NIF2` name in
the tree, so "which cell" is today the method's identity — `AluAdd16` for a word against `AluLongOp(…,
Add)` for a long, with the initiate/finish distinction carried by *which method the script called* rather
than by a bit.

**The constants ROM is not named.** `ConstToFtu(int)` loads the field register and `AuPlus(int words)`,
`AuMinusOne`, `AuPlusOne`, `AuPlusTwo` do the arithmetic — but `AuPlus` multiplies its argument by two
inside the name, so `AuPlus(-1)` and `AuMinusOne()` are the same step spelled two ways, and the die's
0, ±1, ±2, +4, +8 and *the instruction size* are six values with four spellings and no helper that says
which the ROM holds.

**Green before you touch it** (so a red one means you broke it): corpus 317 500 both columns,
`decode-golden` 65 536, `decode-vectors` 60 167, folds `92d362bc…`/`524c2002…` at 800 frames, gate PASS,
shape check PASS at G8 median +0.17 ms against `f6fdef2`.

## 2. The ticket's asks, in the order to take them

The ticket's `Done` is one sentence — *no script writes a register field directly, and the flag rules are
produced by the matrix's cells* — and it is four mechanisms.

### 2.1 The constants ROM (take this first: the smallest slice, and it unblocks the reading)

The die's adder takes 0, ±1, ±2, +4, +8 and the instruction size from a ROM, so address arithmetic needs
no bus traffic (§10.1). Today that is `AuPlus(int words)` — a *multiplication* by 2 buried in a name — plus
`ConstToFtu(int)`, which takes any int. Land a named helper per ROM value (`ConstZero`…, `ConstMinusOne`,
`ConstPlusTwo`, `ConstInstructionSize`) and let `ConstToFtu` take the enum, so a caller cannot pass a value
the ROM does not hold.
**Witness**: corpus both columns and the fold pair. Nothing else moves; if the fold pair moves, the helper
is not the same arithmetic.

### 2.2 The sections and the couplers (naming only, and the trap is G8)

Seven primitives, as the ticket names them: `TransferAbhToAth`, `TransferDbhToLatch`, `CopyAuToPc`,
`LatchAluOutput`, `Set16H`, `Set16L`, `SignExtendByteToWord`. Each is **one statement** on the field it
moves — the shape has to inline, or G8 pays for it (README's #62/#70 rule: two hops cost 0.95 ms of a
frame, measured).
**Witness**: corpus both columns, then the shape check's G8 row — this is the sub-slice most likely to
move it, so it gets its own commit and its own shape check.

### 2.3 The scripts' register writes (60 + 48 sites)

Each `_d[…] =` becomes the primitive the microcode's own field names (`regh↔dbh`, `abh↔ath`, `abl=abh`,
`dbl=dbh`, `set_16h/l`, `au = alu`, the `d`/`a`/`pc` destinations — §9). A write with no field behind it is
a finding: the listing names a destination for every state, and one that does not is the state's own
omission.
**Witness**: corpus both columns, family by family, in the commits' order (the ticket's `--clocks` trick is
not needed here — no clock moves, so a red record is a wrong transfer, not a wrong charge).

### 2.4 The ALU matrix (the substantive half — take it last, and by function set)

15 rows × 5 columns, the row selected by the instruction word's PLA, the column by three nanocode bits,
each cell an operation plus its `X N Z V C`. Land it as **one `switch` on `(row, column)`** whose arms are
named after the die's function sets (`AddWithCarry`, `LogicalAnd`, `ShiftRightOneIntoCarry`, …), with the
three special rules the matrix really has:

- **column 1 doubled by initiate/finish** — the mechanism by which a 32-bit add updates flags only on the
  second pass. Today `AluLongOp` + `SetLongFlags(extend:)` is that rule in one call; the matrix's two
  entries have to keep it, and the corpus's 32-bit ADD/SUB records are the witness (FINDINGS row 79
  measured the one-call form equivalent).
- **column 4+1** — the quotient bit of a division.
- **INHCC** — the line that suppresses flag writes for address-register destinations.

Order inside this slice: the arithmetic rows, then the logicals (the 16-bit `Or`/`Eor` that have no name
today appear here), then the shift/rotate rows (`ASR`'s sign propagation, `ROXR`'s carry), then BCD, and
`alu_over` stays a named method outside the matrix.
**Witness**: the corpus, on the records whose flags the cell owns — and a FINDINGS row for any cell the
corpus cannot confirm (the ABCD/SBCD flags were black-box measured, §10.3; the microcode does not derive
them).

## 3. The bar to reproduce

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census (`python3
scripts/decode-illegal-census.py`) 0/0 · MAME **317 500/317 500 state and exact-clock**, 127 files · CLK
`--corpus clk --dir tests/680x0/full` 863 265/1 000 060 (exact 819 372, the red set unmoved) · folds at
`boot --frames 800` **`92d362bc…` / `524c2002…`**, desktop executed 787 — identical to `7a19018`'s under
the same command (quote the command: the *blessed* pair `abaa6970…`/`781ad6cc…` is the gate's
`--frames 1400` boot's, and both are the same tree) · gate `scripts/validate.sh` **PASS** on `7a19018`
(G8 **6.33** of 6.66, 6.41 on the desktop, `n` 936 — `runs/20261206T202711Z`) · shape check
`scripts/cpu-shape-check.sh <parent>` **PASS**, four rows, G8 median inside `parent + 0.3 ms` at the same
`n` (on `#90`'s tree it read +0.17 ms).

The interface row of the shape check must stay green: `cpu-surface` is frozen (ADR 0015 §1) and
`tools/cpu-dissection/gen.py` + a Release build of both variants is the row — a datapath that needs a new
public property has left the manual's surface.

## 4. Traps, as this tree has paid for them

1. **`m_aluo`/`m_alue` are sixteen bits and that is semantics** (the skill's §5): the pair's rotation is
   what makes MUL's low half the multiplier's residue. Naming them is the ticket's job; widening them is
   not.
2. **`alu_over` is not a cell.** N and V set, Z and C cleared, on a quotient that does not fit — the
   reference's own operation, cited and kept named.
3. **A flag rule the matrix cannot hold gets a FINDINGS row, not a widened cell.** `ADDX`'s Z-only-cleared
   and `ASR`'s sign propagation are the two to watch: §10.3 says the BCD rules were black-box measured,
   and the corpus outranks a derivation (`#82`'s Notes).
4. **The matrix's row is the *instruction word's* PLA answer** — `Decode`'s `AluLong`/opmode, already
   there. A second selector keyed on the script's own variable would be the table `#78` refused.
5. **A transfer primitive is one statement, and a forwarder costs a frame.** Measure with the shape check,
   not by reading IL.
6. **`Set16H`/`Set16L` are the section accessors and stay the only way to write a half.** The couplers
   name *which lane carried it*, not a second write path: two ways to set one field is how a
   transcription stops being checkable.
7. **`AluExt` has no caller and `AluOr16`/`AluEor16` do not exist.** Both are facts to state in the
   matrix's rows, not names to invent in passing.

## 5. Reading list

- `#91`'s body (the scope and the `Done`); `#86` (the latches, landed), `#87` (the address machine,
  landed), `#88` (the pins, landed), `#90` (the sequencer — `M68000.Sequencer.cs` is the vocabulary a
  datapath slice sits beside).
- `research/m68000-silicon-implementation.md` §5.1 (three sections, two lanes, six transfers), §5.2 (the
  register file counted), §9 (the nanocode's fields — the name for every transfer), §10.1–§10.3 (the
  units, the 15×5 matrix, the bit and BCD units).
- `design/cpu-silicon.md` §1's band 1 (`M68000.ControlStores.cs`) and §2's dependency order;
  `design/cpu-scripts.md` §2 (the vocabulary table) and §5 (what the recipe owes).
- ADR 0015 §3 (a register is 32 bits, section accessors), §4 (adopt/derive/delete/plumbing), §10 (the
  stores are functions, the ROM's words are the code).
- Skills: `the-st-68000-core` (the corpus, `references/decode-golden.md`,
  `references/internal-clock-placement.md`, `references/dissection-bench.md` for the interface row) and
  `the-st-perf-measurement` (how the G8 row is taken; `#176` is open on its absolute).
