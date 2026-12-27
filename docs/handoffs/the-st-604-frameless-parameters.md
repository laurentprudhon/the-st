# #604 — Frameless functions name their stack parameters (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**: the sp rule landed in `the-st`; the record is
> `docs/handoffs/the-st-604-after-frameless-parameters.md`. Base `38134c4a` (#602's closing docs
> tip). Worktree `/opt/data/the-st-wt/602-emutos-quality` (reused), branch `604-frameless-parameters`.
> Landed as **`a9cf3e80`** (PR #611).

## What the ticket asked

The v2 emitter's argument/stack-slot inference (`Decompiler.V2.cs` `slotRead`) named a function's
argument slots only when the function builds a frame with `LINK`. EmuTOS 1.4 was compiled
frameless (131 of 1 428 heads have `link`), so its heads carried no named parameters and its
arguments stayed raw `sp + k` reads. Done when the emitter tracks `sp` through the run, the
compiler rebases `@ sp ± k` accordingly, a harness check proves it on fixtures, the EmuTOS census
reports how many functions gained parameters, and `compile --verify` stays equal.

## The rule

**An `@ sp ± k` stack slot is entry-relative.** `k` is the offset from `sp` on the function's
first instruction. The compiler keeps a running `StackDelta` (sp now minus sp at entry) and lowers
a use of the binding to `(k − delta, sp)`. `Lowerer.StackDeltaChange(Instruction)` gives the
statement's sp effect:

| instruction | change |
|---|---:|
| `push`/`move.l …,-(sp)` / `pea` / `link` | −4 (word/byte push −2: stack stays even) |
| `pop`/`move.l (sp)+,…` | +4 (word/byte +2) |
| `addq`/`subq`/`addi`/`subi` on sp (constant) | ± value (word sign-extended) |
| `lea d(sp),sp` | +d |
| `movem` to/from `(sp)` | ± count × 2/4 (`a7` in a `movem …, (sp)+` list: unknown) |
| `jsr`/`bsr`/`trap`/`rts`/`rte`/`jmp`/branches | 0 at a statement boundary |
| `unlk`, a load into sp, a computed adjustment | unknown → the rest of the body refuses sp slots |

`Lowerer.AdvanceStackDelta` advances the compiler's delta over each lowered statement's words
(decoded back through `InstructionReader`); an unknown change turns any later use of an sp slot
into a named refusal at its line. An sp slot must be `sp + 4` or above (below is the return-address
frame), checked in `MakeBinding`. `Lowerer.BindFunctionScope` resets delta to 0 per function.

## The emitter

`BuildProjectV2` simulates `spDeltaBefore[]`/`spDeltaKnown[]` over each run for frameless
functions, maps every `(d16,sp)` operand to its entry-relative offset (`d + delta`, ≥ 4), and
collects width/read/write as before: written slots become `out`/`inout` parameters in the head,
read-only slots become `@ sp + k` locals at first use, and `V2Builder.TryMemoryName` resolves the
operand through `SpSlots` keyed by entry offset (at the statement's own delta). After an unknown
change naming stops and the access stays raw.

## EmuTOS effect

- 72 frameless heads now carry 125 `out`/`inout` parameters (plus the one existing `a6` head);
  1 638 read-only argument slots are declared as `@ sp + k` locals; raw `(sp + 0x…)` accesses
  drop **1 863 → 559** (the residue: after an unknown sp change, or trap-frame words below
  `sp + 4`).
- Example: `_mfpint(inout u16 arg_04 @ sp + 4)` with local `u32 arg_06 @ sp + 6;`, `d3 = arg_06;`
  (14(sp) after two pushes), `arg_04 = d2;` (12(sp) after `addq.l #2,sp`).
- Census: instructions 54 521 / statements 54 171 / functions 1 283 unchanged; tier 1
  25 535 → 25 594, tier 2 28 501 → 28 442 (59 statements moved from an intrinsic to the operator
  form now that their operand is typed through the slot). Artifact `project.json` 3 953 940 B
  sha256 `f5046462…`, gzip 822 222 B sha256 `145e2722…`; `compile --verify` `equal: true`.

## The guide

`guide/` updated to the new verbatim excerpts (`_mfpint` ch8, `_xmalloc` ch9), a new ch7 section
"Reading a function's arguments" on the frameless convention and entry-relative slots, and ch12
replacing the old "no named parameters" open question with the 559 remaining raw sp slots and the
"positions, not meanings" naming pass.

## Witnesses

- `check-reversec` section 11 (new, 5 rows): the delta rule on literal encodings; a compiler
  fixture (`u16 f_sp(u16 arg_04 @ sp + 4, out u16 arg_08 @ sp + 8)`) lowering to hand words
  `2F03 302F 0008 3F40 000C 261F 4E75`; two refusals (`sp + 2` overlaps the return-address frame;
  use after `unlk` is refused at its line); a literal-ROM emitter fixture naming
  `inout u16 arg_04 @ sp + 4` and `u32 arg_06 @ sp + 6;`; the raw fallback after an unknown sp
  change. 138 → **143 `ok`**.
- `check-machine-vocabulary` 10, `check-emutos-reversible` 18, `check-emutos-step` 18,
  `check-lowering-table` 17, `check-citations` 15 — all green; four Rick Dangerous `./verify`
  equal; `scripts/check-layers.sh` PASS; `src/TheST.Machine` diff empty; Debug and Release builds
  succeed. `scripts/validate.sh` not run (analysis-only).
- Pins moved in the same pass: `CheckEmutosReversible.cs` (artifact bytes/sha), README, design
  §5.5.3/§5.5.6/§5.5.14/§8/§9/§10, skill `the-st-analysis-toolchain`.
