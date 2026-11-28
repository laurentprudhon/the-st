# The port, batch by batch — where it stands

Living note; rewrite it in place as each batch lands (the full handoff for the current batch is under
`~/handoffs/`). Tickets **#80** (the campaign) and **#94** (the comments pass and its closure) are the
record.

## 0. Where it stands

- The **corpus is closed**: MAME **317 500 / 317 500 state and exact-clock**, 127 files, and it has
  stayed closed through every port so far (a port moves placements, not totals — see
  `references/comments-pass.md` §6).
- The **comments pass has no script family left**: every red shape is a handler, so it waits on its
  port. `scripts/comments-inventory.py --jobs 10` on the bit-op tree reads **230 of 1 331 shapes red —
  195 with states missing, 35 order-test only**.
- Ported so far: `MOVE`/`MOVEA`, the ALU longs, the operand pair and the memory tail, the word/byte EA
  class, the immediates, the quicks, the single-operand five, `CMP`/`CMPM`, `MUL`/`DIV`, `JSR`/`JMP`,
  `CHK`, `ADDA.w`/`SUBA.w`, `ADDX`/`SUBX`, the status moves, and now the **bit operations** (69 shapes,
  five methods). `IsScripted*` in `M68000.Scripts.cs` is the ledger — one predicate per family, and a
  family's row in `M68000.Timing.cs` goes when its script lands.

## 1. The bit operations — the first port of the campaign, and what it taught

`BTST`/`BCHG`/`BCLR`/`BSET` are **five** methods (`BitOperationAsync` the dispatcher, then one per
mnemonic, plus `BTST Dn,#data`'s own listing `013c`). The ROM shares the state names between the four
and changes the ALU's text (`bcsr2` is `alu_eor` for BCHG, `alu_or` for BSET), and a state may be named
once in a method — so the text's owner is the method's owner.

- **the register form's clocks are states**: the instruction's one read (`btsr2`/`bcsr2`/`bclr2`), then
  one 2-clock state below bit 16 (`btsr3`, `bcsr4`, `bclr4`) or two at and above it (`bcsr3`+`bcsr5`,
  BCLR's three). The old handler's `_own` charged the same total *before* the read.
- **the memory forms' order** is the reference's: `BTST` `btsm1` + `mmrw3`; `BCHG`/`BSET` `bcsm1` (the
  read) **before** `bcsm2` (the write); `BCLR` its own `bclm1`/`bclm2` before that shared write.
- **the PC-relative pair** (`BTST` only, `013a`/`013b`, `083a`/`083b`) is `ReadSmallEaAsync`'s
  `adsw1`/`adsw2`/`aixl*` with `m_pc` for the base — an extension with no new state line.

The port moved the fold pair and nothing else (`ffd348b5…`/`1e6fab7f…`, desktop 602, pops 34 122.2 —
same desktop, same pops): an ordering change, the owner's re-bless.

## 2. The work order left, by measured shape

| family | shapes | | family | shapes |
|---|---|---|---|---|
| shifts and rotates (13 each, eight mnemonics) | 104 | | `MOVEM` (both sizes, both directions) | 28 |
| `Scc` + `TAS` | 16 | | `LEA` / `PEA` | 7 / 7 |
| BCD (`NBCD` 8, `ABCD` 2, `SBCD` 2) | 12 | | `MOVEP` | 4 |
| `EXG` | 3 | | `Bcc` | 2 |
| one each: `DBcc`, `EXT`, `LINK`, `MOVEQ`, MOVE from/to USP, `RTE`, `RTR`, `RTS`, `STOP`, `SWAP`, `TRAPV` | 12 | | | |

The 35 order-test-only shapes are `DIVU`/`DIVS`/`MULS` (11 each — the loop-listing question) and the two
`ILLEGAL_LINE` entries; they are the owner's, not a work queue.

## 3. Next: the shifts and rotates (104)

The inventory already names their states per shape, which is the batch in miniature:

- register forms: `sriw1` (382), `srrw1` (381), `srrw2` (383), `srrw3` (2d3), `nbcr3` (253); the longs
  `sril1` (386), `srrl2` (387), `srrl3` (2d7), `srrl4` (257), `srrl5` (306);
- memory forms: `sftm1` (3c7) + `stmw2` (304).

**`nbcr3` is shared with `NBCD`** — naming it in the shifts' method makes it a second home for
`NBCD`'s listing; check `--complete --op 4800` before and after. The shift's clock is `2 + 2 × count`
and the listing's loop repeats, so expect `--complete` ≠ 0 on the loop (the `MUL`/`DIV` finding,
`comments-pass.md` §1c) — do not move a line to chase it. `ASR`'s flags first: C and X are **not** zero
past the width (SKILL.md's row on `ASR`), which cost a session.

## 4. Verification, unchanged

`--failures` before and after (the failure **set** *and* the first differing field); `--corpus mame`
whole (317 500 both columns); `comment-states --check` on the ten `Cpu/*.cs`; `--complete` at **every**
legal opcode of the family (the sweep is cheap: `xargs -P 10`); `boot --frames 800` from the repo root
for the folds, and `validation-harness diff` + `--trace <record>` when they move; `G8` three
interleaved Release pairs on a quiet host (`ps -eo pid,pcpu,args | grep validation-harness`, load < 1).
Environment in the same command:
`export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
