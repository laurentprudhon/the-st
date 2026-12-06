# `#154` — the words the part traps on: the legal EA class and size per operation

**Written** 2026-12-06 07:35 UTC, at the end of the session that executed `#89`. **Tree**:
`/opt/data/the-st-wt/89-decode`, branch `89-decode-main`, pushed as `origin/89-decode-golden`;
`main` is `6cbff85`.
**Next ticket**: **`#154`**. `#81` is the same class for one family and its cheapest first slice. The map's
lettered route (`#82`) points at `#90` (the sequencer) — `#90` is unblocked now too, so the owner picks;
`#89`'s own record names `#154`, and this file is written for that reading.

## 0. The one thing first

```bash
cd /opt/data/the-st-wt/89-decode
git log --oneline -3                     # this brief's docs commit, then #89's two — on 6cbff85
git status --short                       # must be empty
tools/validation-harness/bin/Debug/net11.0/validation-harness decode-golden | head -1   # 65 536/65 536
tools/validation-harness/bin/Debug/net11.0/validation-harness cpu-tests --corpus mame | grep '^cpu-tests'
```

`research/vendor/` is **not** in a fresh worktree — the audit below needs
`/opt/data/the-st/research/vendor/m68000/{m68000.lst,SHA256SUMS,m68000gen.py}` (the main checkout has it;
copy it in, and never commit it).

## 1. What the ticket is, with the count re-derived

`Decode.Ioc(op) => A1(op).Family == Family.Illegal` — so the class *is* "A1 has no term for this word".
`#89`'s golden made it visible: for the words MAME decodes nothing, this decode names a family and the
script runs them as if they were instructions. Re-derived this session, from the golden and the two tables:

| source | words no term claims, decode names a family | the reverse |
|---|---|---|
| `tests/680x0/68000.official.json` (MAME's vendored map) | **9 796** | 0 |
| `research/vendor/m68000/m68000.lst` (the listing the core is transcribed from, masks applied term by term) | **9 795** | 0 |

Re-derive both with `python3 scripts/decode-illegal-census.py [--listing <m68000.lst>]`: it prints the two
totals, the one word, and the queue by family **and** by dispatch site (the numbers in §2 are its output).

The one word between them is **`0x4AFC`**, the canonical ILLEGAL: the listing has an explicit `4afc ffff
illegal` term, the map has `None`, and this decode answers `Tas` with `script:tas` in the golden's handler
column. **Neither corpus can grade any of it** — both generators emit only encodings MAME decodes — so the
golden is the witness and the boot does not care.

**Trap, and it cost this session an hour:** the map's values are the *string* `"None"`, not JSON `null`
(`json.load(...)["8180"] == "None"`). `is None` silently matches nothing and reports 0.

The cause is `A1`'s grain (`m68000-silicon-implementation.md` §7): `A1` claims the line, and the
**destination class per operation** is a term of the `A2`/`A3` plane, whose absence raises `IOC`. This
decode's `A1` is the line's coarse term, so the missing classes are carried by the scripts as silent
`return`s — `0x8180` (`OR.l D0,A0`) comes back from `AluLongShapeAsync` with nothing on the wire,
`0x7100` (`MOVEQ` with bit 8 set) moves a value, `0x1008` (`MOVE.b A0,D0`; `An` is not a byte source)
reads through an address register as if it were a pointer.

## 2. The work queue, by family (verified this session)

9 796 words, 51 families, every one of them with its dispatch site:

| family · words | | | |
|---|---|---|---|
| Moveq · 2048 | Eori · 104 | Bset · 62 | |
| Move · 2002 | Scc · 96 | Suba · 48 | |
| Or · 664 | Chk · 88 | Cmpa · 48 | |
| Movea · 560 | Divu · 88 | Adda · 48 | |
| And · 472 | Divs · 88 | Negx · 42 | |
| Sub · 280 | Mulu · 88 | Clr · 42 | |
| Add · 280 | Muls · 88 | Neg · 42 | |
| Movem · 212 | Asr · 86 | Not · 42 | |
| Addq · 208 | Asl · 86 | Tst · 42 | |
| Subq · 208 | Lsr · 86 | Btst · 36 | |
| Eor · 144 | Lsl · 86 | Jsr · 36 | |
| Cmp · 136 | Roxr · 86 | Jmp · 36 | |
| Subi · 106 | Roxl · 86 | Nbcd · 30 | |
| Addi · 106 | Ror · 86 | MoveFromSr · 14 | |
| Cmpi · 106 | Rol · 86 | Tas · 14 | |
| Ori · 104 | Bchg · 62 | MoveToCcr · 11 | |
| Andi · 104 | Bclr · 62 | MoveToSr · 11 | |

By **dispatch site** — this is the editing order, because a site is a method you touch once:
`script:moveq` 2 048 · `line:1` 1 446 · `script:move` 1 116 · `script:alu-long` 752 · `script:shift` 688 ·
`line:0` 522 · `alu-word` 496 · `line:8` 264 · `line:4` 226 · `line:5` 224 · `script:bit-operation` 222 ·
`script:movem` 212 · `line:c` 200 · `script:mul` 176 · `line:9`/`line:b`/`line:d` 136 each ·
`quick-word`/`script:quick-long`/`script:scc` 96 each · `script:chk`/`script:divu`/`script:divs` 88 each ·
`script:immediate-long` 78 · `script:status-move`/`script:jsr`/`script:jmp` 36 each · `immediate-word` 30 ·
`script:nbcd`/`script:tas` 14 each.

One worked example per family, straight off the golden (word · family · handler):
`0x7100` Moveq `script:moveq` · `0x1008` Move `line:1` · `0x1040` Movea `line:1` · `0x8008` Or `line:8` ·
`0xc008` And `line:c` · `0x9008` Sub `line:9` · `0xd008` Add `line:d` · `0x4898` Movem `script:movem` ·
`0x5008` Addq `line:5` · `0xb13a` Eor `line:b` · `0xb008` Cmp `line:b` · `0xe0c0` Asr `script:shift` ·
`0x0008` Ori `line:0` · `0x4188` Chk `script:chk` · `0x50fa` Scc `script:scc` · `0x013d` Btst
`script:bit-operation` · `0x4e80` Jsr `script:jsr` · `0x4ec0` Jmp `script:jmp` · `0x40c8` MoveFromSr
`script:status-move` · `0x44c8` MoveToCcr `script:status-move` · `0x4808` Nbcd `script:nbcd` ·
`0x80c8` Divu `script:divu` · `0xc0c8` Mulu `script:mul` · `0x4afc` Tas `script:tas`.

## 3. The shape of the fix — one file, and the answers follow

1. **The class list is transcribed, not read off the manual.** `m68000.lst` *already* names every legal
   class per operation (`move.b ds dd`, `move.b ais dd`, … with their masks), which is the term list
   `A1` reads coarsely. For each family, transcribe the listing's classes into its `Enter…` group in
   `M68000.Decode.cs` and answer `Family.Illegal` outside them — the same shape `LeaEncoded`/`PeaEncoded`
   already have (#142 is the precedent for one family).
2. **Nothing else has to change.** The 78 family predicates are all `Only(o, out i, Family.X)` over
   `TryDecode`, so they follow `A1`; `Decode.Ioc` is `A1(...).Family == Illegal`, so it follows too; and
   the golden's **family and trap columns are recomputed from those two**, which is why one diff moves all
   three. That is the whole reason the golden is the right instrument for this ticket.
3. **The dispatch takes the vector at the decode.** One branch, before the three word-form tests and before
   the line switch: `if (Decode.Ioc(op)) return EnterExceptionAsync(4, 0);`. That is `S_ILLEGAL`'s
   position in the microcode — **before the family's first state**, never a `return` inside a script.
4. **The machine half is nearly free, and that is measured, not assumed.** `EnterExceptionAsync` already
   saves the **opcode's own address** for vectors 4/8/10/11 (`SavesInstructionAddress`), charges the entry's
   own 4 clocks and the frame, and the harness already has `Emulator.LastFrameVector` (`#if DEBUG`) — the
   "exception the machine actually took" instrument the ticket asks for, **except that the single-step
   boundary zeroes it at the end of every step** (`M68000.SingleStep.cs`, the boundary sample), so reading it
   after a step always gives 0. Move that zero to `SingleStep.Load`, where `LastDispatch`'s already is, and
   the step's own vector is readable after it — one line, `#if DEBUG`, and it is the same convention.
   `ILLEGAL_LINEA`/`ILLEGAL_LINEF` are in the gate corpus and green, so the frame shape and its clocks are
   pinned; what is new is only *where* the entry is taken.

## 4. The reading that settles the entry's state list (offline)

`python3 research/vendor/m68000/m68000gen.py sdf research/vendor/m68000/m68000.lst out.cpp` generates the
reference core and `state_illegal_df()` is the whole illegal entry:

- `1c0 trac1` — `m_ftu = m_sr; m_au = m_pc − 2;` (2) — **the saved PC is the opcode's own address**;
- `3a3 trac2` — SR gets `S`, `m_pc = m_au` (2);
- `3c2 trap3` / `360 trap4` — the SR word and the PC's high word (4 each), then the low word;
- vector offset `0x0010` in `m_ftu`.

The first two states are the *trace* states, which is why an illegal instruction and a trace share their
prologue. `microcode-walk.py --op 4afc` prints the same list with clocks once
`scripts/fetch-m68000-microcode.sh` has fetched the ROMs (not vendored here); the generator path needs no
ROM and is the cheaper read.

## 5. Slices, in the order that each one is measurable

**Slices are per family, not per class**, because a family's legal set is one term list: the counts below
are disjoint and they add up to the 9 796 exactly, so every slice's `decode-golden` diff has a known size.
(The ticket's class table is a different cut of the same set — its `mode 001` bucket, 2 336, spans eleven
families — so do not use it as a checklist.)

| # | slice | words | what moves |
|---|---|---|---|
| 1 | `0x4AFC` alone | 1 | the whole pipeline on one line: `Tas`/`script:tas`/`-` → `Illegal`/`trap:ioc`/`IOC`; it is the word the two tables disagree about, and `Tas`'s own 14 include it |
| 2 | `MOVEQ` | 2 048 | `EnterMoveQuick`: bit 8 is not part of the encoding — one test, the largest single family |
| 3 | `MOVE` + `MOVEA` | 2 562 | line 1's two groups: `MOVE.b`'s `An` source (900), `MOVE.b <ea>,An` (400, the size is illegal), MOVEA's sources |
| 4 | `OR` 664 · `AND` 472 · `SUB` 280 · `ADD` 280 · `EOR` 144 · `CMP` 136 | 1 976 | lines 8/9/B/C/D's two-operand groups — the listing's `das`/`dais`-style class list per line |
| 5 | the eight shifts | 688 | `EnterShifts`: the memory form (size 3) with a register operand |
| 6 | the six immediates | 630 | `EnterImmediateOrBit`: `An` destinations, and line 0's reserved size field (384 of the 630 carry bits 7-6 = 11) |
| 7 | `ADDQ` 208 · `SUBQ` 208 | 416 | `EnterQuickConditionAndDecrement`: `An` with a byte size |
| 8 | `SCC` 96 · `CHK` 88 · `DIVU`/`DIVS` 176 · `MULU`/`MULS` 176 | 536 | four `Enter…` groups, four small witnesses |
| 9 | `NEGX`/`CLR`/`NEG`/`NOT`/`TST` 210 | 210 | `EnterSinglePurpose`'s five operation fields: `An` is not alterable |
| 10 | `BTST`/`BCHG`/`BCLR`/`BSET` 222 · `JSR`+`JMP` 72 | 294 | the bit block and the two control transfers (`JSR #imm`, `JMP` to a reserved class) |
| 11 | `ADDA`/`SUBA`/`CMPA` 144 | 144 | the size-3 `An` destinations of lines 9/B/D |
| 12 | `TAS` 13 · `NBCD` 30 · `MOVE from SR` 14 · `to CCR`/`to SR` 22 | 79 | the last four groups; `TAS` is 13 after slice 1 |
| — | `MOVEM` 212 | 212 | **`#81`'s ticket**: land it there and link, do not duplicate |

After each slice: `decode-golden` (the diff is the slice's whole claim — regenerate with `--write` **only**
on the owner's word, and say which lines moved), then `cpu-tests --corpus mame` (must stay 317 500/317 500:
it grades the semantics of everything *else*), then `cpu-surface --families tests/680x0/mame`
(303 606/303 606 — a family predicate that now answers `Illegal` where a corpus record still names it is the
one thing this row catches).

## 6. Risks, named before the first line

- **G8.** The dispatch branch costs one `A1` per instruction (the harness already asks `InstructionOwnClocks`
  and `LeadsOwnClocks`, which do not decode). Measured baseline to beat: standalone Release pairs read
  5.90–6.01 ms at n 936, gate row 6.47 (parent's own gate 6.46). Three interleaved pairs, median ≤ parent +
  0.3 ms. If it costs, the honest mitigation is to decode once at `DispatchInstruction` and hand the record
  down (the `Decoded` the handlers would then read instead of re-deriving `FtuMode`/`FtuSize`) — a bigger
  slice, its own measurement, and it may pay back.
- **The golden's re-bless is the owner's.** Every slice changes lines; the table is a regression table, so
  the rule is "generate on the parent with the instrument added, the child reproduces it byte for byte" —
  which holds *only* for a re-expression. This ticket is a behaviour change, so the table changes and the
  diff is the artifact to bring: `decode-golden --write > /tmp/new.txt; diff` per slice, sum at the end.
- **The folds.** EmuTOS almost certainly executes none of these words (they are illegal), so the pair should
  not move; if it does, that is a finding, not a blessing request. Check after the first slice that reaches
  a script the boot runs (slice 3).
- **`Ioc` is not `Vector`.** `Vector(Illegal)` = 4 by construction, but `CHK`/divide are runtime decisions
  and `TRAP #n` has no trap class — do not "unify" the two columns.

## 7. The bar to reproduce (this tree, 2026-12-05)

`decode-golden` 65 536/65 536 byte-identical · corpus MAME 317 500 state **and** exact-clock, 127 files ·
`cpu-surface --families` 303 606/303 606 · `cpu-surface` 0 divergences · folds `78e5823b…`/`040b1316…`,
4 844 280 words, desktop 787 · gate `runs/20261205T085941Z` all rows green but G8 6.47 (parent's gate 6.46 —
the instrument's floor on this host) · standalone Release boot 5.90–6.01 ms at n 936.

## 8. Traps

1. **The map's `"None"` is a string.** (See §1.) A re-derivation that reports 0 is the instrument, not the
   table.
2. **`FamilyOf` is not a second table.** All 78 predicates are `Only` over `TryDecode`, so a slice that
   edits one `Enter…` group moves the predicate, `Ioc` and both golden columns together — never add a
   parallel class test to a predicate.
3. **The listing is the authority on legality, and a divergence is a ticket.** If a word this core executes
   has no term in `m68000.lst`, that is `#154`'s own material; do not "clean up" a green family on the way
   past, and quote which table a count came from (`row 92`).
4. **`--out` of `boot` is a directory**, and the pair script's greps then read nothing (silently, if stderr
   is swallowed).
5. **`research/vendor/` and `tests/680x0/mame` are not in a fresh worktree** — the corpus run needs the
   latter (`scripts/fetch-m68000-tests.sh`), the audit needs the former.
6. **`LastFrameVector` is zeroed at the *end* of the step, not the start.** (§3.4.) As it stands, every
   read after a step sees 0; the fix is the move to `Load`, not a new field.
7. **The new branch needs its own `Claim`.** `SingleStep.Load` nulls `LastDispatch`, and the golden
   *throws* on a word that took no dispatch path — so the branch is
   `Claimed("trap:ioc", EnterExceptionAsync(4, 0))`, not a bare `return EnterExceptionAsync(...)`.
   That string is the handler column for every word the branch claims; the rest of the table keeps its own
   claims untouched, which is what makes the per-slice diff readable.

## 9. Reading list

`#154`'s body and its one comment (the count, its two sources, the one word) · FINDINGS row 92 ·
`docs/handoffs/the-st-89-after-the-bank.md` §4 · `scripts/decode-illegal-census.py` (this census) ·
`references/decode-golden.md` (the instrument, the trap
column, and the slicing rule this batch used) · `m68000-silicon-implementation.md` §7 (the three PLAs and the
`IOC`/`PRIV` plane) · `m68000gen.py`'s `state_illegal_df` (§4 above) · `#142` (the precedent: `LEA`/`PEA`'s
illegal encodings named by the decode) · `#81` (MOVEM's illegal form, the same class for one family).
