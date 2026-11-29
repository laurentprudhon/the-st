# The port, batch by batch — where it stands

Living note; rewrite it in place as each batch lands (the full handoff for the current batch is under
`~/handoffs/`). Tickets **#80** (the campaign) and **#94** (the comments pass and its closure) are the
record.

## 0. Where it stands

- The **corpus is closed**: MAME **317 500 / 317 500 state and exact-clock**, 127 files, and it has
  stayed closed through every port so far (a port moves placements, not totals — see
  `references/comments-pass.md` §6).
- The **comments pass has no script family left**: every red shape is a handler, so it waits on its
  port. `scripts/comments-inventory.py --jobs 10` on the shifts tree reads **126 of 1 331 shapes
  red — 91 with states missing, 35 order-test only**.
- Ported so far: `MOVE`/`MOVEA`, the ALU longs, the operand pair and the memory tail, the word/byte EA
  class, the immediates, the quicks, the single-operand five, `CMP`/`CMPM`, `MUL`/`DIV`, `JSR`/`JMP`,
  `CHK`, `ADDA.w`/`SUBA.w`, `ADDX`/`SUBX`, the status moves, the **bit operations** (69 shapes, five
  methods) and now the **shifts and rotates** (104 shapes, eight methods). `IsScripted*` in
  `M68000.Scripts.cs` is the ledger — one predicate per family, and a family's row in
  `M68000.Timing.cs` goes when its script lands.

## 1. The shifts and rotates — the second port, and the pair moved again

`ASR`/`ASL`/`LSR`/`LSL`/`ROXR`/`ROXL`/`ROR`/`ROL` are **eight** methods plus a `LineEAsync` dispatcher
and `ShiftKind`. Eight, for the bit operations' reason one alphabet over: the ROM reuses the whole state
set (`srrw1`/`sriw1`, `srrw2`, `srrw3`, `nbcr3` for byte and word; `srrl1`…`srrl5` for long; `sftm1`,
`stmw2`, `morw2` for the memory form) and changes **only the ALU's text** under it. The eight bodies
differ in the `ShiftKind` and the direction they hand `Shift` — and in nothing else.

- **the run's clocks are states**: `srrw3`/`srrl3` is **one state per turn** (the handler had
  `2 + 2 × count` as the table's `_own`), so the family's data-dependent clock is nameable and gradable.
- **the register form's bus order did not move** — `ClocksAsync(_own, prefetch: true)` issues the read
  before its charge, and `--reads` over the 2 500 records of `ASR.w` is identical on both trees.
- **the memory form's read order did**: `stmw2` (the closing read) before `morw2` (the write), where the
  handler read, wrote and fetched last. That is `bcsm1`/`bcsm2` one family over, and it is what moved
  the pair — to `7f146ce6…` / `71ea4c13…`, desktop 602, 34 122.2 pops, the third re-bless of the
  campaign (`2aab2fd`, the owner's).
- **`--complete` reads 0 at all 432 legal opcodes** of the family: the loop is one state repeated, so
  the `MUL`/`DIV` inversion does not appear. `nbcr3` is shared with `NBCD` — `--complete --op 4800`
  still reads red on `nbcr1`/`nbcr2`, so `NBCD` is not half-closed by it.

## 2. The work order left, by measured shape

| family | shapes | | family | shapes |
|---|---|---|---|---|
| `MOVEM` (both sizes, both directions) | 28 | | `Scc` + `TAS` | 16 |
| `LEA` / `PEA` | 7 / 7 | | BCD (`NBCD` 8, `ABCD` 2, `SBCD` 2) | 12 |
| `MOVEP` | 4 | | `EXG` | 3 |
| `Bcc` | 2 | | one each: `DBcc`, `EXT`, `LINK`, `MOVEQ`, MOVE from/to USP, `RTE`, `RTR`, `RTS`, `STOP`, `SWAP`, `TRAPV` | 12 |

The 35 order-test-only shapes are `DIVU`/`DIVS`/`MULS` (11 each — the loop-listing question) and the two
`ILLEGAL_LINE` entries; they are the owner's, not a work queue.

## 3. Next: `MOVEM` (28)

Its walk is `step_movem`'s hand-written loop in `M68000.Instructions.cs`, so `push*`/`popm*` have no C#
to sit above: the port is a rewrite of the walk into states, not a re-order. Read the listing first —
`48a7` is `push1 push2 push5 push3 mmrw3` — then sweep both directions and both sizes, the masks' own
predecrement/postincrement classes, and the illegal forms row 81 traps (`0x48d8`/`0x48f8` storing to
`(An)+`). Then `Scc` + `TAS` (16) — `Scc` on memory **reads the byte it writes** (`adrw2` →
`sccb2`/`sccb3` → `morw2`) and `TAS`'s memory idle is `tasm1` — then the BCD group (12, where `nbcr3`
already has a home in the shifts' methods and `nbcr1`/`nbcr2` do not), then `LEA`/`PEA` (`leax0`/`leax4`,
`peax0`/`peax4`), `MOVEP`, `EXG`, `Bcc` and the twelve one-shape families.

## 4. Verification, unchanged

`--failures` before and after (the failure **set** *and* the first differing field); `--corpus mame`
whole (317 500 both columns); `comment-states --check` on the ten `Cpu/*.cs`; `--complete` at **every**
legal opcode of the family (the sweep is cheap: `xargs -P 10`); `boot --frames 800` from the repo root
for the folds, and `validation-harness diff` + `--trace <record>` + `--reads` when they move; `G8` three
interleaved Release pairs on a quiet host (`ps -eo pid,pcpu,args | grep validation-harness`, load < 1).
Environment in the same command:
`export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
