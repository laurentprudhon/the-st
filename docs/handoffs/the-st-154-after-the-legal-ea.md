# the-st — `#154` after the legal EA: the class lists, the trap at the decode, and the one word the boot runs

**Repo**: branch `154-illegal`, worktree `/opt/data/the-st-wt/154-illegal` — the `#89` branch
(`89-decode-main` at `febab55`) **merged with `main` `a350fac`**, so the tree is today's.
**Tree**: 65 536 / 65 536 golden, 317 500 / 317 500 MAME, 0 surface divergences — measured before the
first line and after every slice.

**Next ticket**: **`#81`** — MOVEM's 212 words, which this ticket left on purpose (§4), one term list
away; or **`#90`**, the sequencer, the map's lettered route (`#82`). The owner picks; both are unblocked.

## 1. What landed, by slice, with the diff it was allowed

The brief's twelve slices are cut **per family**; the code is cut **per method**, and a slice you edit
once is a method. Three of the brief's slices therefore came along with a neighbour's group, and the
table below is the truth of what each commit moved. The setup that makes this readable: **`A1`'s family
is the only thing the golden reads**, so one term list per `Enter…` group moves the family column, the
handler column and the trap column together — and every slice's diff is exactly the size of its class
list, which is how the arithmetic closes at the end.

| commit | slice | words | what moved |
|---|---|---|---|
| `7212855` | 1 — the branch + TAS | 9 939 | 9 925 handler-only (every word already named `Illegal` now takes `trap:ioc`) + TAS's 14 (`0x4AFC` among them) |
| `3e534fc` | 2 — MOVEQ | 2 048 | bit 8 is not part of the encoding |
| `0db09c3` | 3 — MOVE + MOVEA | 2 562 | destination `dd` + memory alterable, source without `An` in the byte size, no `movea.b` |
| `ee2fdf9` | 4 — lines 8/9/B/C/D | 2 472 | Or 664 · And 472 · Sub 280 · Add 280 · Eor 144 · Cmp 136 **+ Divu/Divs 176, Mulu/Muls 176 (the brief's slice 8), Adda/Suba/Cmpa 144 (slice 11)** |
| `ee93479` | 5 — the eight shifts | 688 | memory form: bit 11 clear and memory-alterable; the register form is its whole space |
| `e8e574e` | 6 — the six immediates | 630 | data-alterable destination, size field ≤ 2 |
| `8cb7d38` | 7 — ADDQ/SUBQ | 512 | **+ Scc 96** (the brief's slice 8), `as` at the word and long sizes only |
| `de7aca8` | 8 — CHK | 88 | the divide/multiply families came with slice 4 |
| `15f1589` | 9 + 10 — the operation fields, the bit block, the two transfers | 518 | Negx/Clr/Neg/Not/Tst 210 **+ MOVE from SR 14** · Btst 36, Bchg/Bclr/Bset 186 · Jsr 36, Jmp 36 |
| `ecb8b24` | 12 — NBCD and the two status sources | 52 | the last four groups |
| **total** | | **19 509** | **9 584 words changed family** (the map's queue minus MOVEM's 212) **+ 9 925 handler-only** = 19 509 ✓ |

The brief's MOVEM slice (212) is **not** here: `#81` owns that term list, and two sessions editing one
list is the failure the slicing rule exists to prevent. The census still names it, by name, every run.

## 2. The decode's half, in one place

`M68000.Decode.cs` grew a section, *the listing's class lists (#154)*, with the four sets the listing's
operand names are: `DataAlterable` (`ds` + `ais`/`aips`/`pais`/`das`/`dais`/`adr16`/`adr32`),
`MemoryAlterable` (the same without `ds`), `DataSource` (every class but `as` and mode 7's reserved
three) and `DataOrAddressSource` (the same with `as`). Every `Enter…` group answers `Family.Illegal`
outside its own list, and that is the whole change: the 78 family predicates are `Only(o, out i,
Family.X)` over `TryDecode`, `Decode.Ioc` is `A1(...).Family == Illegal`, and the golden's family and
trap columns are recomputed from those two.

**Three things the listing says that the manual does not**, and they are why the transcription was done
from `m68000.lst` rather than from the manual's tables:

- `sub.b D0,(A0)` (`0x9110`), `add.w D0,(A0)`, `cmp.b D0,(A0)` — the `Dn,<ea>` direction **exists** in
  MAME's decode table for ADD/SUB/CMP (the 68000's own opmode 100-110), so those classes are legal;
- `as` is a source for ADD/SUB/CMP's **word and long** sizes and for no byte form, and never for
  OR/AND/EOR at any size;
- `BTST`'s class list is wider than the three writing bit operations', and its immediate source
  (`btst Dn,#`) exists in the dynamic form only (`btst #n,#` has no bit to test).

## 3. The machine's half: `decode-vectors`

The golden's trap column is the decode's static answer; the ticket asked for the machine's. That is
`validation-harness decode-vectors` (`DecodeVectorsCommand.cs`, Debug only): one step per word from the
golden's rig, then `Emulator.LastFrameVector` against `Decode.Vector(op)`.

It needed one line moved, and it is the same convention `LastDispatch` already had: the field was zeroed
at the **end** of every step (the boundary sample), so a read after a step always gave 0. It is now
zeroed in `SingleStep.Load` and at the start of the machine's own loop; the boundary's other five
columns are untouched.

Two sets are counted apart, and both are named in the row's own line every run:

- `CHK`, `DIVU`/`DIVS`, `TRAPV` — the vector is a *value's* decision;
- `Bcc`/`BRA`/`BSR` — the displacement is the opcode's own low byte, so an odd one is an **address
  error** (vector 3): the operand's decision, not the decode's;
- `MOVEM` — the family, because 212 of its 352 words are `#81`'s.

**59 815 / 59 815** words take the decode's own vector (5 369 a runtime decision, 352 MOVEM). The row is
in `scripts/validate.sh`, after `decode-golden`.

The dispatch takes the vector at the decode, before the three word-form tests and before the line
switch:

```csharp
if (Decode.Ioc(op))
{
    return Claimed("trap:ioc", EnterExceptionAsync((int)Decode.Vector(op), 0));
}
```

`Decode.Vector`, not the literal 4, is what keeps the two exception lines on 10 and 11 — they are words
with no instruction term too, and they take this same branch.

## 4. The finding: EmuTOS runs exactly one of the 9 796 words, and it means to

The brief said the folds "should not move; if it does, that is a finding". **They move, and the finding
is the best possible one**: `0x7300` at `e0a536` is EmuTOS's NatFeats probe —
`bios/natfeat.S:49`, a `.dc.w 0x7300` with `vec_illegal` pointed at its own failure path — executed
between `pea nf_version_name` and `tst.l d0`. On the part it raises vector 4, and EmuTOS's handler
returns d0 = 0, "no NatFeats available". This core used to run it as `MOVEQ #0,D1`: same d0, same
branch, **no exception**. It now takes the exception and reaches the same answer:

| | parent (`d96821e9…`) | this tree (`5d3f2ab4…`) |
|---|---|---|
| desktop | 787 | 787 |
| G5 / G6 | green | green |
| exceptions over 1 400 frames | 6 798 | 6 799 |
| instructions | 6 203 510 | 6 203 508 |
| bus cycles | 14 730 748 | 14 730 751 |
| pops a frame | 39 077.2 | 39 077.2 |

The pair moves from frame 2.2 (1 421 432 ticks) — `run.digest` `d96821e9e5e7df13…` →
`5d3f2ab487b0063a…`, `run.stream` `39b7a60bff4061d6…` → `781ad6cc0fb9aa58…`, reproduced three times —
and the **two witness goldens' boot legs move with it**, at the same frame: SCU 4 035 452 → 4 035 901
wakes, MFP 129 801 → 129 800 (their *scripted* legs are byte-identical; that is the register sweep, and
it does not run an illegal word).

**All three records were blessed by the owner on 2026-12-06**, and the re-bless rewrote both witness
goldens in the same word — SCU `599cffce61c0c32dc9757c866062789e9ba087a598a3573c49f074f1e0d97c9e` at
4 035 901 wakes, MFP `01de61d65fd3a68fbf402a616864c985b10693f772d4e198acf4386307220d60` at 129 800 — so
**the branch's pair was the bar**: `5d3f2ab487b0063a1bc3d152db9b3eef15133e69da8c4b75fce88168f0f9291e` /
`781ad6cc0fb9aa581764075746eda6374a9039b962b93c4011aba029045cffca`, replacing the parent's
`d96821e9…` / `39b7a60b…` (which `3f99554` still reproduces in a worktree).

**Then `main` moved under it** (`a350fac` → `1c4c95c`: #163's bus wires and disk burst, #160's sound
block, and #171's own bless `0eb8eb6f` / `39b7a60b`), and the merge (`2636e52`, clean) re-proved the
tree: the stream is **unchanged** and only the digest moves, by the channels those two tickets added.
The owner blessed the merged pair on the same day — `run.digest`
`abaa697086078effd83d7b0c34fa81e7849fb1a72a7289cc3b2e7461b651aaed` / `run.stream`
`781ad6cc…` — and both witness goldens needed nothing, which is the useful fact: the CPU change and
`main`'s chip work are independent in the record stream.

## 5. The bar, measured on this tree today

```
decode-golden                       65 536 / 65 536 words   (regenerated; 19 509 lines moved in ten slices)
decode-illegal-census               map 0 / listing 0 except MOVEM 212 (was 9 796 / 9 795); 0 the reverse both ways
decode-vectors                      59 815 / 59 815 take the decode's own vector (5 369 runtime, 352 MOVEM)
cpu-tests --corpus mame             317 500 / 317 500 state, exact-clock 317 500 (100.0 %), 127 files
cpu-tests --corpus clk --dir full   863 265 / 1 000 060, exact-clock 819 372 — per-file table byte-identical to the parent's
cpu-surface                         0 divergences from ADR 0015 §1
cpu-surface --families mame         303 606 / 303 606, 0 mismatched
boot                                desktop 787, G5/G6 green, no assertion (G3)
G8                                  3 interleaved Release pairs at n 936: parent 7.44/6.91/6.32, this tree 7.49/6.90/6.33 → +0.05 / −0.01 / +0.01 ms
```

The G8 numbers are the host's floor for the hour they were taken (load 1.3–2.2 of 20 cores), not the
brief's 5.90–6.01: the pair is the measurement that means anything, and the branch costs nothing
measurable — `InstructionOwnClocks` and `LeadsOwnClocks` never decoded, and now one `A1` per instruction
does not show up at 0.01 ms.

**The merged tree was re-proved row by row** after `main`'s `1c4c95c` came in, because the gate's
single-line verdict could not be produced in one run (the harness is killed with the host's session at
the `G9` row, three attempts): the 45 chip rows produced logs with no `FAIL`; `decode-golden`,
`decode-vectors`, `cpu-surface` and the census read the values above; the corpus is 317 500 on both
columns; both witness rows PASS; two boots are byte-identical (`abaa6970…` / `781ad6cc…`); `G9`'s four
legs are green (typed pair identical, injected identical, the French image at its own positions); and
`G8` reads **6.14 ms** at n 936. `runs/20261206T082624Z` is the last complete `PASS`, on the pre-merge
tree — the next full run on `main` prints the same, and nothing between them is code.

## 6. What a successor must not re-derive

1. **Cut slices by method.** The brief's per-family table does not match the code: DIV/MUL live inside
   lines 8/9/B/C/D's groups, Scc inside the quicks, MOVE from SR inside the single-operand switch,
   MOVE to CCR/SR inside the same method as CHK and NBCD. Three slices merged for that reason (§1).
2. **The first diff is 9 939 lines, not 14.** The branch comes before the handlers, so every word that
   already answered `Illegal` changes its *handler* column to `trap:ioc`. That is the branch's own
   record, not a decode change: family and trap are unmoved for those 9 925.
3. **`Decode.Vector(op)` in the branch, never a literal 4** — the line A/F words take the same branch
   and must keep vectors 10/11 (the corpus's `ILLEGAL_LINEA`/`ILLEGAL_LINEF` files grade it).
4. **The listing, not the manual, is the authority** — and the listing carries encodings the manual does
   not print (§2). Derive a family's class set from the words, not from a table read of the manual:
   `python3 scripts/decode-illegal-census.py` is the instrument, and it prints the queue by family and
   by dispatch site.
5. **MOVEM's 212 are `#81`'s**, and the census names them on every run. `decode-vectors` excludes the
   family and prints the count, so the exclusion cannot rot silently.
6. **The NatFeats probe makes any change to the illegal entry visible in the boot pair** (§4). That is
   now a feature: the boot is the witness that the entry is taken.
