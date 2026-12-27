# #604 — after: frameless functions name their stack parameters

**Verdict: met.** `@ sp + k` is now entry-relative: the compiler tracks the running stack-pointer
offset statement by statement (`Lowerer.StackDeltaChange`, `AdvanceStackDelta`), lowers a use to
`(k − delta, sp)`, refuses slots at `sp + 0..3` and refuses uses after an unknown sp change; the
v2 emitter simulates the offset over each frameless run and names `out`/`inout` parameters in the
head and read-only `@ sp + k` locals at first use. EmuTOS 1.4: 72 frameless heads with 125
parameters, 1 638 read-only argument locals, raw `(sp + 0x…)` accesses 1 863 → 559; instructions
54 521, statements 54 171, functions 1 283 unchanged; tiers 25 535 → 25 594 / 28 501 → 28 442;
artifact 3 953 940 B sha256 `f5046462…`, gzip 822 222 B sha256 `145e2722…`, `compile --verify`
`equal: true`. All gates green: `check-reversec` **143 ok** (section 11 new, 5 rows),
`check-machine-vocabulary` 10, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-lowering-table` 17, `check-citations` 15, four Rick Dangerous `./verify` equal,
`check-layers.sh` PASS, `src/TheST.Machine` diff empty.

Host `7aecd6e9d21c`, 2026-12-26. Base `38134c4a` (#602's closing docs tip); branch
`604-frameless-parameters`, worktree `/opt/data/the-st-wt/602-emutos-quality` (reused).
**Landed as `a9cf3e80`** (PR #611); the branch commit is `1619f61c`.

## What landed

**1. The compiler (`Lowerer.cs`, `Compiler.cs`).** `LowerEnv.StackDelta` (sp now minus sp at
entry) and `StackDeltaKnown`, reset by `BindFunctionScope`, cloned with the env. A binding's
`@ sp + k` slot lowers to `Displacement` `k − StackDelta` in `ResolveBindingLocation` and
`ResolveAddress`; both refuse with a named error when the offset is unknown. `MakeBinding` refuses
a `Register == 7` slot below `sp + 4` ("overlaps the return address frame"). `StackDeltaChange`
is the one rule for one instruction's sp effect:

- `push`/`move.l …,-(sp)`/`pea`/`link`: −4 (word/byte pushes −2, the stack stays even);
- `pop`/`move.l (sp)+,…`: +4 (+2); `addq`/`subq`/`addi`/`subi` on sp (constant): ± value (word
  sign-extended); `lea d(sp),sp`: +d; `movem` at `(sp)`: ± count × 2/4 (a7 in a `movem …, (sp)+`
  register list loads sp: unknown);
- `jsr`/`bsr`/`trap`/`rts`/`rte`/`jmp`/branches/`stop`/`nop`/…: 0 at a statement boundary;
- `unlk`, a load into sp, any other destination-into-sp write: unknown (`null`).

`AdvanceStackDelta` decodes each lowered statement's words through `InstructionReader` and
advances the delta; the block lowering advances its cloned env per inner statement too. Both
compiler passes call it after `LowerInto`.

**2. The emitter (`Decompiler.V2.cs`).** For a frameless run (no `LINK`), `spDeltaBefore[]` and
`spDeltaKnown[]` are simulated once; every `(d16,sp)` operand with known delta maps to entry offset
`d + delta`; offsets ≥ 4 are collected with their width and read/write set as the `LINK` path does.
Written slots become `out`/`inout` parameters in the head, read-only ones become `@ sp + k` locals
at first use. `V2Builder.SpSlots` is keyed by entry offset and `TryMemoryName` looks up
`operand.Displacement + SpDelta`; `SpDelta`/`SpDeltaKnown` are set at each statement (and `env`
keeps them for `LowerMatchesV2`), so candidate statements lower to the exact original words. After
an unknown change no further sp naming happens and the access stays raw.

**3. The harness (`CheckReverseC.cs`, section 11).** Five rows: (a) the delta rule on literal
encodings (2F03 −4, 261F +4, 548F +2, 4FEF FFFC −4, 48E7 7FFF −60, 4EB9 0, 4E75 0, 4E5E null);
(b) compiler fixture `u16 f_sp(u16 arg_04 @ sp + 4, out u16 arg_08 @ sp + 8)` → hand words
`2F03 302F 0008 3F40 000C 261F 4E75`; (c) refusals: `sp + 2` return-address overlap and a use of
`arg_04` after `leave_frame(a6)` ("not known at this line"); (d) literal-ROM emitter fixture
(13 words) naming `inout u16 arg_04 @ sp + 4`, `u32 arg_06 @ sp + 6;`, `d3 = arg_06;`,
`d2 = arg_04;`, `arg_04 = d2;` after `sp += 2;`, round-tripping equal; (e) a ROM with `unlk a6`
between two identical `10(sp)` reads: named before (`d0 = arg_06;`), raw after
(`d0 = *(u16*)(sp + 0x0A);`), round-trip equal. 138 → 143 `ok`.

**4. The book and the docs.** Guide: `_mfpint` (ch8) and `_xmalloc` (ch9) excerpts re-taken
verbatim, new ch7 section *Reading a function's arguments*, ch12 open questions rewritten (the
stack arguments settled; 559 raw sp accesses and "positions, not meanings" left); README artifact
figures, `design/analysis-toolchain.md` §5.5.3/§5.5.6/§5.5.14/§8/§9/§10, the skill
`the-st-analysis-toolchain` and `CheckEmutosReversible.cs` pins all moved in the same pass.

## Witnesses

| witness | before (#602) | after (#604) |
|---|---|---|
| EmuTOS heads with named parameters | 1 (a6) | 73 (72 sp + 1 a6) |
| out/inout parameters (sp) / read-only `@ sp + k` locals | 0 / 0 | 125 / 1 638 |
| raw `(sp + 0x…)` accesses | 1 863 | 559 |
| tier 1 / tier 2 / tier 3 (instructions 54 521, statements 54 171) | 25 535 / 28 501 / 485 | 25 594 / 28 442 / 485 |
| `check-reversec` | 138 ok | 143 ok (section 11) |
| `check-machine-vocabulary` / `check-emutos-reversible` / `check-emutos-step` | 10 / 18 / 18 | 10 / 18 / 18 |
| `check-lowering-table` / `check-citations` | 17 / 15 | 17 / 15 |
| four RD `./verify` / `check-layers.sh` / `src/TheST.Machine` | equal / PASS / empty | equal / PASS / empty |
| artifact `project.json` / gzip | 3 932 114 B / 818 056 B | 3 953 940 B sha `f5046462…` / 822 222 B sha `145e2722…` |
| Debug / Release builds | succeeded | succeeded |

## Traps that were real

1. **Any predecrement/postincrement of sp is a delta, but a write into sp is not always a
   predecrement.** The first `StackDeltaChange` returned `null` whenever sp was touched at all,
   so `move.l d3,-(sp)` (the commonest push) made the offset unknown on the next instruction and
   `_mfpint` named nothing. Split the two: the address-register destination is what needs a
   constant rule; predecrement/postincrement always count.
2. **`move.w` pushes decrement by 2** (the stack stays even): a word `push` between two long
   arguments moves every later displacement by 2, and `addq.l #2,sp` gives it back.
3. **The emitter's sugar statements are built without the slot names** (`TryMatchSugar` builds a
   statement with raw operands and verifies it on a fresh env), so `SpSlots` only has to be right
   for the single-instruction candidates — and the sugar path cannot accidentally emit a name
   that would lower at the wrong delta.
4. **A statement's own push is evaluated at the pre-push delta:** `push(arg_08)` resolves
   `arg_08` at the statement's delta and the compiler advances the delta after the statement;
   `AdvanceStackDelta` must therefore run after `LowerInto`, never before.

## Left, and next

The 559 raw sp accesses are slots after an unknown sp change or trap-frame words below `sp + 4`;
naming the recognisable ones (and giving the arguments meanings rather than positions) is a
reading pass, not a compiler change. `the-st-analysis-toolchain` carries the rule; the guide's
chapter 12 lists the open questions.
