# the-st — `#89` after A2/A3: the plane exists, nothing moved, and the golden found 9 796 illegal words

**Repo**: branch `89-decode-golden` at `309a7e5`, **rebased on `main`** (`e42e822`; the golden is
`168e72a`, A1 `66372ef`), pushed.
**Next ticket**: still **`#89`** — *the decode: A1/A2/A3 as named C#, the IRD PLA bank, and a 65 536-opcode
golden*. Three slices are in: **the golden**, **A1**, **A2/A3 + IOC/PRIV**. What is left is the **IRD bank**
and retiring `IsScripted*` / `M68000.Timing.cs`, per the ticket's §3 — plus the ticket the golden found
(§5).

## 1. What is in

`Decode` now carries the die's other three PLAs — "A2 is used after an immediate operand; A3 after an
effective-address calculation … A2/A3 share one AND matrix which also produces the invalid-opcode (IOC)
and privileged (PRIV) signals" (`m68000-silicon-implementation.md` §7):

- **`A2(op)` → `(AluLong Operation, ImmediateFeed Feed)`.** After `o#w1`/`o#l1`: the ALU operation the
  value feeds (the nano store's own name) and the register file it lands in — `DataRegister`, `Memory`,
  `CompareDataRegister`, `CompareMemory`, `StatusRegister`, `ConditionCodes`. `ImmediateWordAsync` and
  `ImmediateLongAsync` consume it: the operation switch was written twice and the compare/status tests
  four times, and none of them re-derives bits 11-9 now.
- **`A3(op)` → `EaUse`** (`None`, `Read`, `ReadModifyWrite`, `Write`, `Stack`, `Address`). The
  single-operand block's "does the operand get written back" is the plane's answer, not a `TST` test at
  each of its four sites. **A3 answers `None` for a family with two addresses** (`OR.l <ea>,Dn` has a
  source and a destination): the hardware asks A3 once per address and the phase is the script's own
  state, so a single answer would be a guess — the IRD bank's slice names the phase.
- **`Priv(op)`**, with `PrivilegeCheckAsync(op)` as `Priv && !S` — the one place the part takes vector 8.
  It replaced six hand-spelled conditions (`MOVE` to `SR`, `ORI`/`ANDI`/`EORI` to `SR`, `STOP`, `RESET`,
  `RTE`, `MOVE USP`), each with its own mask (`(op & 0xFFC0) == 0x46C0`, `(op >> 6) & 1`, `op == 0x4E73` …).
- **`Ioc(op)`** — the word no `A1` term claims.
- **The golden's trap column is the decode's own answer**: it prints `Decode.Ioc` / `Decode.Priv` instead
  of re-deriving both from the family and the fields (a second derivation of a decode answer — the shape
  this ticket exists to remove).

All four are `internal`: the plane's vocabulary is the die's, not the manual's, so ADR 0015 §1's surface
does not grow; `cpu-surface` reads 0 divergences. `AluLong` had to become `internal` too — a private enum
cannot be an `internal` method's return type (CS0050), and the nano store's name is the right name.

## 2. What did not move, and why the handler column stayed

`decode-golden` is **byte-identical on all four columns** (65 536 / 65 536, 0 differing lines), and that
includes the trap column that now comes from the plane. So A2/A3 add **no `Claim`**: the scripts still
claim (`immediate-word`, `script:immediate-long`, `script:single-operand-long` …) and the plane answers a
*lookup*, not a path. `Claim("a2:…")` was tried and dropped — it replaced `script:immediate-long` with
`a2:Memory`, losing the word/long size and the script name to gain a class the script already implies. The
plane is witnessed by the corpus (a wrong `A3` writes where it should read; a wrong `Priv` lets a user-mode
`STOP` through) and by the trap column; the numbers are §3.

## 3. The bar for every further step

`decode-golden` **byte-identical** for any change that does not move the dispatch; the **handler** column
moves only when the dispatch itself moves, which is a re-bless the owner words.

**This slice's measurements** (stamp `runs/20261202T232657Z/shape`):

| row | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| CLK full (`--dir tests/680x0/full`) | 863 265 / 1 000 060, exact-clock 819 372 | the documented figures |
| folds | `c637ed7a… / bfff33b1…`, desktop executed 1123, 40 486.2 pops | PASS (main's blessed pair) |
| G8 | parent 11.34 / 11.12 / 11.61 vs child 11.39 / 11.46 / 11.91 ms, deltas +0.05 / +0.30 / +0.34, median **+0.30** | A/B red at the bar, absolute red on both trees |
| interface | `cpu-surface` frozen; `gen.py` Sync+Folded Release builds | PASS |

**`scripts/validate.sh` (`runs/20261202T233806Z`)** is PASS on every row but that one: boot reached the
desktop at 1123, G1/G2 identical (7 849 054 digest words), G3 silent through the boot, G5/G6, the witness
pair, `decode-golden` 65 536 / 65 536, `cpu-surface` — and **G8 11.94 ms**, red on the absolute budget
while a sibling session's 1 400-frame boot held a core at 100 % (load 1.7).

**G8 is noise, and the re-runs say so.** The same three-pair protocol on the same binaries, twice more:
`+0.16 / −0.52 / +0.01` (median **+0.01**) and `−0.27 / −0.07 / +0.02` (median **−0.07**). Nine pairs
in all: deltas −0.52 … +0.34, **median +0.02 ms**; the parent's own absolute figure moves 11.12 → 11.89
across the three runs and the child's 10.92 → 11.91. The absolute row is red on the **parent** too
(11.57 vs 11.0 on the re-run) — host-bound, not re-blessed, nothing tuned for it.

## 4. Next, in order

1. **The IRD bank** — one named switch per decision the nanocode does not carry: which register file
   (`RX`/`RY` data or address, `AT`, `USP`, a `MOVEM` list entry), which size, which vector, which
   exception. `Decode.A3` is where its "which use" half lives; the "which file" and "which phase" halves are
   what the scripts still spell (`FtuMode`/`FtuRegister`, `AluIntoAddressRegisterAsync` vs
   `…DataRegisterAsync`, the opmode tests).
2. **`IsScripted*` retires into the decode** one family at a time, the golden diff at each step.
3. `Instruments.Instruction`/`Family` keep composing **on read** from `IRD` and the decode
   (`M68000.Emulator.cs:32`); a string in the Release loop is a G8 cost with no owner.
4. **The illegal words** (§5) — the honest fill of `Decode.Ioc`, and its own ticket.

## 5. The finding: 9 796 words the part traps on and this core executes

Two sources, and they agree: against `tests/680x0/68000.official.json` (upstream's decode map, vendored
by `scripts/fetch-680x0-tests.sh`) **9 796** words it calls `None` and the decode names a family for, and
**0** the other way round; against **MAME's own listing** (`research/vendor/m68000/m68000.lst`, 1 528
terms, masks applied) **9 795** words no term claims and the decode names a family for, and **0** the
reverse. The one word between the two counts is `0x4AFC` — the canonical ILLEGAL, for which the listing has
an explicit term and this decode answers `Tas` (`script:tas` in the golden's handler column).

`None`/no term ⇒ vector 4 is MAME's own convention, not something either file says per word: the
generator's state table carries `[0x1c0, "illegal", 4, False]`, and the manual makes an illegal instruction
take vector 4. Nothing here measures the machine — no record of these words exists in either corpus. Classes: 2 960 mode 111 register
2-7, 2 336 mode 001, 2 048 `MOVEQ` bit 8 set, 464 line E's memory form on a register, 300 line 0's
reserved size field, 1 688 the rest (`MOVE.b`'s `An` source 900, `MOVE.b <ea>,An` 400, `MOVEM` 148 …).
`0x8180` (`OR.l D0,A0`) returns from `AluLongShapeAsync` with nothing on the wire, `0x7100` moves a value,
`0x1040` reads through an address register as if it were a pointer.

The cause is the die's: `A1` claims the line, and the *destination class per operation* is an `A3` term
whose absence is IOC — a class this decode does not carry. **Neither corpus can grade it** (both
generators emit only encodings MAME decodes), so the golden is the witness. FINDINGS row 92, ticket
**#154**; `Decode.Ioc`'s doc comment says the gap out loud rather than pretending the plane is whole.

## 6. Traps

1. **Do not claim `A2`/`A3`** (§2). The handler column is the dispatch's path, not the decode's answer.
2. **`A3` is per address, not per word** (§1). A family with two EAs answers `None` until the phase is
   named; guessing one answer for two questions is worse than saying "not here yet".
3. **The status forms' size bit is the CCR/SR switch, and `Priv` already encodes it**: `0x007C`/`0x027C`/
   `0x0A7C` and nothing else. `toStatusRegister = Decode.Priv(op)` is exact; the old `(op >> 6) & 1` said
   the same thing in a second place.
4. **The trap column is a decode answer now, so it moves with the decode** — that is the point, and it
   means the harness can no longer absorb a decode change silently.
5. **`AluLong` is `internal`** — CS0050 if it stays private behind an `internal` return type.
6. **Rebase before you measure.** The branch was 15 commits behind `main` and the fold pair had been
   re-blessed twice since (`c637ed7a / bfff33b1`, desktop 1123); a fold figure quoted from a pre-rebase
   tree is a figure for another machine.
7. **G8's absolute row is host-bound on this box** — quote the A/B median at equal `frame_n`, quote the
   spread, and never re-bless or tune for it. One 3-pair median at this spread is not a datum: this
   session's first run read +0.30 and the next two read +0.01 and −0.07.
8. **`scripts/cpu-shape-check.sh` deletes its parent worktree when it exits**, so a re-measure needs its
   own: `git worktree add --detach <dir> main` + a Release build (~1 min).

## 7. Reading list

`#89` and its four comments; `docs/handoffs/the-st-89-after-a1.md` (the A1 slice — still accurate about
the golden and the terms); ADR 0015 §1, §1.1, §10; `research/m68000-silicon-implementation.md` §7 (the
three PLAs and the plane's four outputs) and §9 (the IRD bank); `design/cpu-silicon-todo.md`'s §7/§9 rows;
`design/cpu-silicon.md` §4 and §6; the skill `the-st-68000-core` §2, §7 and
`references/decode-golden.md`; `tests/680x0/FINDINGS.md` row 92.
