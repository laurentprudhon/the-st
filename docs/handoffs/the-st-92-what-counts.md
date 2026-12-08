# `the-st` — `#92` what counts: `AU`'s six low bits, `PREN`'s mask walk and `DCR`'s one-hot line

**Numbers** taken 2026-12-08 on `main` after `#91`'s merge, tip `dc3ea1b` (`b6bd8c9` and `3915cad`'s two
`#186` docs), Debug, from the tree root.
**Read first**: `#92`'s body (its scope and the campaign's bar) and **`the-st-91-the-datapath.md`**, the
brief this session closed — its §1 is the matrix `#92` now sits on. Then the skills `the-st-68000-core`
(`references/adder-loops.md`, `references/datapath-tables.md`, `references/internal-clock-placement.md`)
and `the-st-perf-measurement` (G8).
**Branch**: create `92-what-counts` off `dc3ea1b` in its own worktree:

```bash
git worktree add -b 92-what-counts /opt/data/the-st-wt/92-what-counts dc3ea1b
```

**Do not work in `/opt/data/the-st`.** That checkout is shared with another session, and twice today it
pushed to `main` while this one was grading (the merge below had to be re-made on top of `#186`'s docs).

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/92-what-counts
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded, 0 warnings
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H decode-vectors                               # 60,167 / 60,167 (5,369 a runtime decision)
python3 scripts/decode-illegal-census.py        # 0 / 0
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H cpu-tests --corpus clk --dir tests/680x0/full  # 863,265 / 1,000,060, 124 files — see §5
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop executed 786
```

A red one means your reading or the merge is wrong. Export the env inside the same command string as the
run (the SDK is not on `PATH`).

`scripts/validate.sh` is the gate (PASS at `dc3ea1b`; its G8 row is the host's — quote the run's loadavg,
`#176`), and `scripts/cpu-shape-check.sh 3915cad` is the campaign's verdicts: on the merge, corpus, folds,
mono fold and interface PASS and **G8's absolute is red on the parent too** (8.15 vs 6.68 ms, parent
7.64–9.09, delta **−0.61**) because another session's build held the box.

## 1. What the tree already has — half this ticket is done

`#92`'s body was written before `#91` landed. On this tip:

| the body's bullet | the tree today |
|---|---|
| **shifts**: one place per microcycle through `ALU`+`ALUE` | **done by `#91`** — `ShiftCell` (M68000.ControlStores.cs) is the eight cells; each family's run is a per-turn `Alu(row, AluColumn.Four, _aluo)` with the 2 clocks inside the loop |
| **`RESET`'s 132 clocks** as `AU` counting down | **done** — M68000.Instructions.cs:876–889: `while (!Branch(BranchCondition.Auz).Level) { AuPlus(AuConstant.MinusTwo); passes++; }`, then one instant per pass. The counter and the exit test are the die's |
| **`MOVEM`**: `PREN` walks the mask | **done** — `LoadPren`/`StepPren`/`StepPrenReversed`/`PrenEmpty` (M68000.ControlStores.cs:503–572); `MovemLoadWalkAsync` (:6225) walks it, `PrenEmpty` is the exit. The mask **is** the loop state |
| **bit operations**: `DCR`'s one-hot line, `d4` exposing bit 4 | **partly** — `BitOperationAsync` (:1855) models the bit-4 half rule (`m_t = m_dcr & 0x10`), but `m_dcr` is read as a **value**; the 4→16 decode and row 80's per-position charge are not mechanisms in the tree |
| **MULU/MULS, DIVU/DIVS**: the loop is counted by `AU`'s six low bits | **not done** — this is the ticket's real content (§2.1) |

So it is one family, one decoder, and a wording question — not five families.

## 2. What is left, precisely

### 2.1 The multiply's and the divide's loop counter

`MultiplyAsync` (M68000.Scripts.cs:3695), its loop at **:3782**; `DivideUnsignedAsync` (:3885) at **:3995**;
`DivideSignedAsync` (:4144). One `while (true)` each, and **34 `SrNzvc`/`SrNzvcU` copies across the two
loops** (28 + 6) — the largest concentration of by-hand flag writes left in the file.

The die, from `python3 scripts/microcode-walk.py --op 0xc0c0`:

```c
// mulr1   m_au = ext32(m_ftu);                      // the counter loads 15 from the field register
// mulm2   m_t = m_alue & 1;
// mulm4   m_t = !(m_au & 0x3f) ? 0 : m_alue & 2 ? 1 : 2;
//         m_au = m_au - 1;
//         alu_roxr32mu(m_aluo);                      // row 7, column 4
//         if (m_t == 0) goto mulm6; else if (m_t == 1) goto mulm3; else goto mulm4;
```

One statement does two jobs: `m_au & 0x3f` — `AU`'s **six low bits** — is the exit, and the multiplier's
next bit picks the arm. `mulm3` is `alu_add(m_alub, m_aluo)` (row 7 column 3). Our loop reads its arms off
the data (`NextByCondition(Mulm4Row, BranchCondition.M01)`) and never asks the counter; sixteen turns
coincide with sixteen multiplier bits, which is why the corpus has always passed and why the ticket calls
itself "nearly a pure clock change".

The port: exit on `Branch(BranchCondition.Auz)` over `_au`, decrement with `AuPlus(AuConstant.MinusOne)`
(the listing says −1 on `mulm4`; the divide's states say their own — read them), and keep the arm read as
the same turn's `m_t`. Then the 34 copies: decide per state whether it is a **cell** (that row's `Alu` with
the mask the state writes) or the loop's own **latch copy** (`m_alue = m_aluo`), and say which in a comment.
`#91`'s findings (a)–(c) are the precedent: a flag rule that looks like a cell usually is one, and the
corpus's `sr` column is the witness.

### 2.2 `DCR` — the 4→16 decoder and row 80's charge

`DCR` is the die's one-hot line for a bit number (§6.2 of `m68000-silicon-implementation.md`): a static bit
number decodes to one of sixteen lines and `d4` — bit 4 — picks the word. Row 80's measured fact is that the
**charge grows with the bit position**, so the engine's charge should be re-read against that decode rather
than against the number itself. This is the one bullet whose evidence is a *charge*, so measure it
(`--corpus mame --clocks`) before changing anything.

### 2.3 The wording question, and it is the owner's

`Done` says "**no `for`/`while` in the core counts an emulated loop**". Read literally, the shifts' `for
(turn < count)` and `RESET`'s `for (pass < passes)` break it — yet both spend one instant per state and
repeat the *same* state, which is what the ROM's `goto` does, and both take their count from a register the
states read (the instruction field, `AU`). The distinction that matters is **where the count lives**: a C#
local no state can see is a counter the die does not have; a register the states read (`m_t`, `AU`) is the
die's own.

`the-st-91-the-datapath.md` §4.4 argues the first reading; the ticket's wording supports the second. Ask (a
comment on `#92` is enough) and file the answer **before** touching the shifts' loops, because under the
second reading 24 `for`s become latches and the ticket grows a family.

## 3. Order of work

1. **The multiply**: `auz` exit and the counter first, corpus after; then its latch copies.
2. **The divides**: unsigned, then signed (they share states — one commit if the reading allows).
3. **`DCR`**: the one-hot line and row 80's charge, measured.
4. **The wording**, filed, and the brief for whatever is left.

One family per commit; `--corpus mame` both columns after each; `--corpus clk` before landing (§5).

## 4. Traps

1. **`while (true)` in a state machine is not a counted loop.** `MovemLoadWalkAsync`'s is the `PREN` walk;
   the divide's is the counted one. "Fixing" the first breaks MOVEM.
2. **`m_t` is one statement doing two jobs** (`mulm4`): the exit test and the arm selector. Split it into a
   C# `if` plus a counter and you lose the arm the listing picks on the turn the counter runs out.
3. **A turn costs 2 clocks only when the microcycle is idle**; a turn that touches the bus pays 4 (the
   divide's closing read, `mmrw3`). Measure — `#91`'s shift runs needed the same care.
4. **`AU`'s constant is 15 for all five families** and it is MAME's `m_ftu` with an undocumented provenance:
   cite `mul-div.md`, not the manual.
5. **The fold pair may move, and that is information.** The tree's bar is `6ab0d3ca…`/`7e1efb50…` at
   `--frames 1400` (desktop 786), the mono machine's `bc8a5a3e…`/`914d81a2…` (desktop 776), and
   `ab733cbd…`/`4b87d979…` at `--frames 800`. **`#92`'s body still quotes `4eac06dc…`/`1693218a…` with
   desktop 602** — two blessings stale. Re-derive at the opening and amend the ticket body (the owner's
   call, not a re-bless). If your change moves the pair, explain the phase as `#94`'s `LEA`/`PEA` did.
6. **G8's absolute is a host reading** (`#176`): on this host the same binary read 5.82 ms quiet and 8.15 ms
   with a sibling session building. Three interleaved pairs against `dc3ea1b`, the run's loadavg in the
   stamp, and the delta is the row.
7. **`research/vendor` is not git-ignored** (only its `m68000/` contents are): stage explicit paths.
8. **`main` can move under you.** Another session pushed twice during `#91`'s grading. Fetch, merge, and
   check `git diff <graded-sha> HEAD -- src/` is empty before pushing a merge of doc-only commits.

## 5. The bar

`decode-golden` 65 536/65 536 · `decode-vectors` 60 167/60 167 (5 369 runtime) · census 0 / 0 · MAME
**317 500/317 500 state, exact-clock 317 500** (100.0 %), 127 files · CLK **863 265 / 1 000 060, 124 files**, its red set identical record for record to
`3915cad`'s (the per-file table and the failure details diffed line for line on both trees: **0 differing
lines**) · `boot --frames 800` **`ab733cbd…`/`4b87d979…`**,
desktop executed 786 · folds (`--frames 1400`) `6ab0d3ca…`/`7e1efb50…` desktop 786 and
`bc8a5a3e…`/`914d81a2…` desktop 776 · `cpu-surface` PASS (frozen) · G8 delta from three interleaved pairs,
`parent + 0.3 ms` on the desktop window.

## 6. Reading list

- `#92`'s body; `#91`'s closed brief and `the-st-91-after-the-shifts.md` (the matrix, `AluOp.AndX`,
  FINDINGS 94, the census).
- `research/m68000-silicon-implementation.md` §6.2 (the loops counted by the address adder) and the
  `mul-div.md` research file (the counter's constant, the multiply's Booth arms, the divide's exits).
- `research/vendor/m68000/m68000gen.py`: `ALUInfo.is_mul`/`is_div` (1186–1193), `aluname()`'s `32ms`/`32mu`
  (2054–2057), `alu_roxr32mu`/`ms` (`m68000.h`:888–912).
- `scripts/microcode-walk.py --op 0xc0c0` (MULU), `--op 0x80c0` (DIVU), `--op 0x81c0` (DIVS) — the three
  loops' own state lists, which is where this ticket is read from.
