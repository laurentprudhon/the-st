# #724 — after-record: the stack-pointer offset along a run's own CFG

**2026-12-29, host wslc.** Ticket **#724** closes here (PR #730, merge `21c4f350`). Branch commits
`a4dc5457` (code and pins) and its docs commit; this record is the docs commit above the merge.
Tooling-only: `git diff --stat 871fb2fd..21c4f350 -- src/TheST.Machine` is empty and
`scripts/validate.sh` was not run end to end.

## what landed

- **`SpDeltaFlow.Compute`** (`src/TheST.Emulator/Analysis/ReverseC/SpDeltaFlow.cs`): the
  stack-pointer offset from the run head at every instruction of a frameless run, carried along the
  run's own edges — a branch target inside the run and the fall-through — not linearly, so a block
  reached by a branch after an `rts` starts at the delta that branch carries. A join of two different
  deltas, an instruction whose sp effect is not statically known (`unlk`, a load into sp, a
  computed adjuster), and a block entered only from another run leave the offset unknown.
  `Decompiler.V2` calls it for runs without a `LINK`.
- **The compiler carries the same table** (`Compiler.cs`): pass 1 now measures with a neutral delta
  (`env.StackDelta = 0`, `StackDeltaKnown = true`; a slot displacement changes no instruction
  length), a new pass with every label bound lowers each statement once to get its instructions
  (forward branch targets are `Address + 4` placeholders in pass 1), `SpDeltaFlow` computes the
  per-statement deltas over the function, and the final lowering sets `LowerEnv.StackDelta` /
  `StackDeltaKnown` from that table instead of calling `AdvanceStackDelta`.
- **Fixtures** (`CheckReverseC.cs`): the `unlk`-refusal fixture's manifest was empty and relied on
  pass 1 deciding deltas (it failed on `Place` once pass 1 stopped); its manifest now covers the
  statements (Tsize 0x40). A new fixture: contiguous code with two pops and an `rts`, then the block
  a `beq.s` jumps to — the emitter names the slot at the branch's delta (`u16 arg_04 @ sp + 4` for
  the `12(sp)` access; the linear walk says `arg_0c`) and the ROM round-trips equal.
- **Pins moved**: `CheckEmutosReversible.cs` (3 977 939 B / 842 445 B, both shas), the
  `check-machine-vocabulary` counts (1 778 / 123 / 1 901; `outInout` 137) and a new `#724` row
  (27 `ok`); README, `design/analysis-toolchain.md` (a #724 paragraph beside the fifth sitting's,
  the "On main" state, the row table), guide 7 and 12, schemas 19/20/21/22, the csproj comment, and
  the skill copy `references/emutos-source-names.md`.

## witnesses

| witness | before (`871fb2fd`) | after (`21c4f350`) |
|---|---|---|
| body slot locals | 1 909 = 1 782 named + 127 `arg_XX` | **1 901 = 1 778 named + 123 `arg_XX`**: 59 assembly (42 `.S`-located + 17 libgcc), 45 continuation, 19 beyond/other |
| head `out`/`inout` parameters | 156 in 94 heads, 116 named | **137 in 94 heads, 123 named** (14 positional) |
| head `in` parameters / byte views | 23 heads, 25 `in`, 27 views | unmoved |
| raw `(sp + 0x…)` accesses | 551 | **567** |
| artifact `project.json` | 3 978 449 B `f4884b6e…` | **3 977 939 B `e93947f5f763984257d9626dd02373edb3ab64a33d4c44d7e723f3e6572fc994`** |
| `project.json.gz` | 842 710 B `41a8a0b6…` | **842 445 B `c3e479f4dee756f9742bd010899cc9e49f05be8190f03b0b077f7a7585e0721f`** |
| census | 53 218 / 52 868 / 1 276, tiers 24 515 / 28 218 / 485, 89 372 data B | unmoved |
| placed data | 483 pieces = 55 named + 428 `d_` views | unmoved |
| `check-machine-vocabulary` / `check-reversec` | 26 ok / 185 ok | **27 ok / 186 ok** |

The sharpest proof is the pair of witnesses on `_fm_keybd` (`0x00E2070E`): the emitter names
`pnew_obj @ sp + 14` for `movea.l 30(sp),a0` at `0x00E20792` (delta −16 along the branch at
`0xE20782`/`0xE2079E`; the listing walk had −8 and `arg_16 @ sp + 22`), and `compile --verify`
rebuilds the 262 144-byte image byte-identically because the compiler now lowers a declared slot by
the same table (`14 − (−16) = 30`). A second witness is the new fixture's round trip against the
old walk's offset (`arg_0c`). `compile --verify` alone is not the witness for a name (the view bytes
decide it); the fixture and the source body are.

## the movement, itemised

- **Bugs the linear walk had produced, now corrected**: `_disk_inquire` declared its five output
  slots twice — `out arg_14..arg_22 @ sp + 20..34` for the writes, beside the read locals at
  4/6/10/14/18 — and now carries `inout u16 unit @ sp + 4, inout u32 blocksize @ sp + 6, inout u32
  deviceflags @ sp + 10, inout u32 productname @ sp + 14, inout u16 stringlen @ sp + 18`;
  `_abutton`'s extra `out arg_0c/arg_10` pair is gone (the writes are its own `e`/`p` params);
  `_linea_blit`'s `info` and `_gsx_graphic`'s `tographic` are `inout @ sp + 4` (the `out arg_08`
  was the same slot at a linear offset); `_doprintf_cont`'s `inout arg_c6 @ sp + 198` was the frame
  local at `arg_2e @ sp + 46`.
- **New names**: `_fm_keybd` `pnew_obj @ sp + 14`; `_gr_2box` `flag2 @ sp + 16`; `_mn_do`
  `ptitle @ sp + 4` / `pitem @ sp + 8`; `_sh_draw` `lcmd @ sp + 4`; `_dir_op` `icontype @ sp + 6`.
- **Lost to the unknown blocks (filed as #729)**: `_ide_rw`'s `count @ sp + 10` and
  `need_byteswap @ sp + 18` (`L_00E079A2` entered by `_ide_rw_cont`'s `bne.w $00E079A2` at
  `0xE07BF8`), `_gsx_xline`'s `ptscount @ sp + 4` (block `0xE21960` entered from `0xE21B22`,
  `0xE21C18`, `0xE21D40`), and 19 positional `out`/`inout` head parameters in the same blocks
  (`_ide_rw_cont` `arg_32`/`arg_3e`/`arg_42`, `_ide_ioctl` `arg_0c`, `_bit_blt` `arg_14`,
  `_amutex` `arg_0c`/`arg_10`, `_aqueue` `arg_14`/`arg_18`, `_fs_input_cont` `arg_13e`, …); nine
  positional body slots went raw with them (`_memmove` `arg_30`/`arg_38`, `_memset` `arg_28`,
  `_output_text_cont` `arg_70`, `_ide_rw_cont` `arg_86`, …).
- **The 7 named body locals that became head parameters** (`_disk_inquire`'s five, `_linea_blit`'s
  `info`, `_gsx_graphic`'s `tographic`) leave the body-slot total: 1 909 → 1 901.

## what was found beside the ticket

- **filed as #729**: the deltas stop at a run boundary. A function-group computation (owner run plus
  its `runOwner` continuations, one CFG, per-run base subtracted so continuation offsets stay
  head-relative, the compiler carrying the same grouping) would recover the three named slots and
  the 19 head parameters; blocks entered from outside the group stay unknown.
- **No other finding**: the `unlk`-refusal fixture's empty manifest was a latent defect of the
  fixture (it passed only because pass 1 used to decide the delta) — fixed in this branch.

## traps that turned out real

1. **The compiler is the second consumer of the delta table.** An emitter-only fix cannot
   round-trip: `compile --verify` failed at `_disk_inquire`'s `stringlen = reg_d2` (expected
   `3F42 0022`, actual `3F42 0012`) because the compiler resolved the slot by its linear walk.
   Any change to the offset convention must land in `Compiler.cs` in the same commit.
2. **Pass 1 of the compiler cannot decide the delta**: forward branch targets are
   `Address + 4` placeholders there, so the CFG has to be built after a label-bound lowering pass —
   and that pass may use a neutral delta because a slot displacement changes no instruction length.
3. **A refusal fixture with a zero-length manifest now dies on `Place` first** — the delta refusal
   moved to the final pass; give the fixture a manifest covering its statements.
4. **A block's delta inside a run can be unknown even when the run's head is the function entry**:
   a block reached only from another run (`L_00E079A2`, `L_00E21960`) is unreachable in-run; the
   slot's width set then loses that access's width, so a slot can change type (u16 → u32) and lose
   its name (`_gsx_xline`'s `ptscount` → `arg_04`).
5. **The linear walk's wrong offsets had duplicated slots** (`out arg_14..arg_22 @ sp + 20..34`
   beside `unit..stringlen @ sp + 4..18`); when a count moves oddly, diff the declarations per
   function before suspecting the counts.

## bar as it stands (on `21c4f350`)

`dotnet build TheST.sln -c Debug` and `-c Release`: Build succeeded; harness Debug and Release
`--no-incremental`: 0 errors. `check-reversec` 186 ok, `check-emutos-reversible` 18 ok (artifact
pins moved), `check-emutos-step` 18 ok, `check-machine-vocabulary` **27 ok**, `check-lowering-table`
17 ok, `check-citations` 22 ok, `check-st-calls` 48 ok, `scripts/check-emutos-continuations.py`
PASS (142 / 2), `scripts/census-emutos-unknown.py` PASS (483 pieces), `scripts/check-layers.sh`
PASS, four Rick Dangerous `./verify` `equal: true`, `scripts/build-emutos-reversec.sh` twice
REBUILD-IDENTICAL, `compile --verify` `equal: true`, `scripts/derive-emutos-source.py` unchanged
(1 989 rows).
