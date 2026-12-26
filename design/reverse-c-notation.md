# The reversible C instruction equivalence table

`ruled` — the owner's ruling of 2026-12-26 (#550, map #549): *"confirm, but create an equivalence table
for all the instruction families and addressing modes first, and ask me to validate before moving on"*.
This file is that table and the rules it encodes. It is the authority for what a reversible C statement
means as machine words; `design/analysis-toolchain.md` §5 is the language around it (types, placement,
the decompiler, the compiler) and `.hermes/skills/the-st-disk-analysis/references/reversible-c.md` is the
short guide written for an agent. Where an older sentence in either disagrees with this file, this file
wins: its table is generated from the tree's own decoder, decompiler, lowerer and encoder, and the
`check-lowering-table` row grades every row of it.

- **written** 2026-12-26, ticket **#550**; rows re-taken on `main` `f87a3a79` (sources unchanged above
  the `445e52e8` the brief names — the merge that added the briefs is docs only).
- **validated and revised** 2026-12-26: the owner validated the table and answered the four questions
  of §7 — 1 and 4 kept, 2 and 3 rule the *surface* of an assignment (the size inferred from the
  expression on its right, constants typed `5b`/`5w`, addresses declared as typed variables, casts
  avoided). The rulings change how a statement is written (#551/#552), not the equivalence: every
  row's lowered instruction, bytes witness and intrinsic fallback stay as the tree produces them.
  The spellings in §5 are today's tree's canonical text; §7 states the ruled surface.
- **the table is derived, never typed**: `src/TheST.Emulator/Analysis/ReverseC/EquivalenceTable.cs`
  samples every one of the 65 536 first words the decoder produces under a fixed set of extension-word
  probes, renders each instruction with `Decompiler.RenderStatement`, lowers the rendered statement back
  through `Lowerer.LowerStatementText` and encodes the instruction through `InstructionEncoder.Encode`,
  and groups the samples by (family, size token, operand modes, spelling template). A sample that does
  not round-trip is reported, never dropped.
- **generated block**: everything between the two markers in §5 is written by
  `scripts/derive-reverse-c-notation.sh` (which runs `validation-harness check-lowering-table --write`).
  Edit the prose and the generator, never the block; `check-lowering-table` fails when the block and the
  generator disagree, and when any documented row does not re-encode and re-lower.

## 1. The rule

**One spelling, one lowering.** A statement is accepted only when lowering it reproduces the exact
instruction words; the decompiler emits a statement only when lowering that statement reproduces the
instruction it decoded. There is no second spelling for the same words and no spelling that lowers to a
different encoding — where a natural C form would encode something else, the mnemonic intrinsic is the
spelling and the natural form is a different instruction (the small-constant rules in §3 are the whole
of that).

**One statement per instruction.** No constant folding, no dead-code removal, no expression merging: a
statement is one instruction (or, in tier 3, one fixed multi-instruction pattern). The types of the
operands pin the size, the address expression in a dereference pins the addressing mode, and the
mnemonic intrinsic names the encoding when no operator form reproduces it. (Which operand *states* the
size is the surface: today the register alias or the cast, by the owner's ruling of 2026-12-26 the
expression on the right of the assignment — §7.)

**Three tiers** (`design/analysis-toolchain.md` §5.2): tier 1 the operator statements (§2), tier 2 the
mnemonic intrinsics (§4) — every instruction family the decoder produces has one, so the notation is
total — and tier 3 the sugars: the branch sugars over `b<cc>_s/_w` and the catalogue sugars of
`SugarRegistry` (fixed call patterns, not instructions of their own). This table is tier 1 and tier 2.

**The counts** (on the sha above): 78 decoder families, 77 decodable (Illegal has no spelling: vector
4); **1 839 rows — 726 operator and 1 113 intrinsic**; the 15 addressing modes are the decoder's own
`OperandKind` members, all 15 used; the zero-extension sweep of the 65 536 first words lands
45 815 instructions on a row (19 721 are Illegal and refused).

## 2. The operator forms

The spelling is an assignment, an op-assignment or an increment/decrement on a register alias or a
dereferenced lvalue; the value side is a register alias, a memory lvalue, a constant or a register
index.

| form | example | lowers to |
|---|---|---|
| assignment | `d0l = d1l;` | `move.l d1,d0` |
| | `*(u16*)(a0 + 4) = d0w;` | `move.w d0,4(a0)` |
| | `a0 = *(u32*)(pc + 0x00010003);` | `movea.l $00010003(pc),a0` |
| op-assignment | `d0w += d1w;` | `add.w d1,d0` |
| | `*(u8*)a0 &= 0x0F;` | `andi.b #$0F,(a0)` |
| | `a0 += *(u32*)(a0++);` | `adda.l (a0)+,a0` |
| increment / decrement | `d0w++;` | `addq.w #1,d0` |
| | `(*(u16*)a0)++;` | `addq.w #1,(a0)` |
| shift | `d0l <<= 3;` | `lsl.l #3,d0` |
| | `*(s16*)a0 >>= 1;` | `asr.w (a0)` |

**The size comes from the alias or the cast, never from a suffix.** (Ruled 2026-12-26, §7: in v2 the
size is inferred from the expression on the right of the assignment — a typed constant `5b`/`5w` or a
declared typed variable; the mode table and every row of §5 below are unchanged by that, only the
surface is.) A data register has one alias per
size — `d0b`/`d0w`/`d0l` (u8/u16/u32) — and a memory operand is a dereference of that width:
`*(u8*)…` (byte), `*(u16*)…` (word), `*(u32*)…` (long). `*(s16*)…` is the signed word cast and is what
picks `asl`/`asr` over `lsl`/`lsr` for the memory shifts; an alias or cast whose width contradicts the
statement's size is a compile error. `a0`…`a6` and `sp` (the active `a7`) are u32: address-register
arithmetic is long.

**The mode comes from the address expression inside the dereference** (and from the register alias or
constant itself for a register or immediate operand):

| C address expression | mode |
|---|---|
| `a0` | `(An)` |
| `a0 + 4`, `a0 - 4`, `a0 + 0` | `(d16,An)` — a signed 16-bit displacement; the zero displacement is written `a0 + 0`, never bare `a0` (which is `(An)`) |
| `a0 + d1w`, `a0 + d1l`, `a0 + a1w`, `a0 + a1l`, optionally `+ d8` | `(d8,An,Xn)` — a signed 8-bit displacement; a zero displacement is omitted (`a0 + d1w`), a non-zero one is a sum (`a0 + d1w + 4`) |
| `a0++` | `(An)+` |
| `--a0` | `-(An)` |
| a constant or a declared symbol | `(xxx).w` when the address sign-extends from 16 bits, `(xxx).l` otherwise |
| `abs_l(v)` | `(xxx).l` always — the wrapper is the only way to pin the long encoding for an address that would otherwise encode short (`$FFFF8800` would be `(xxx).w` bare) |
| `pc + target` | `(d16,PC)` — `target` is the absolute address the mode computes to |
| `pc + d1w + target` | `(d8,PC,Xn)` |
| a constant, a register alias | `#imm`, `Dn` |
| `sr`, `ccr` | `SR`, `CCR` (the status-register immediates and moves only) |

`a0++` and `--a0` are modes inside an operand; as a statement `a0++` is `addq.l #1,a0` (the address
register's own +1). A typed pointer `T*` is the same thing: `p + n` is bytes and `p++` adds
`sizeof(T)` (`p++` on a `u16*` adds 2), as `design/analysis-toolchain.md` §5.2 says.

## 3. The value rules (the small-constant contract)

The machine has a short encoding for a small constant in several places, and the operator form always
means the short encoding. The size of the encoding the statement names is the one the table's row
shows; the intrinsic spells the other. The spellings written below are today's tree's (register alias on
the left, constant on the right); under the ruling of §7 the constant carries its width (`5b`/`5w`) and
the assignment infers the size from it — the instruction each rule names is the same.

- **`dNl = c`** (and `dNw = c`, `dNb = c`; the decompiler writes `dNl = c`) is `moveq #c,dN` whenever `c`
  is a signed byte (-128..127). Assigning a constant outside that range is `move.b/move.w/move.l`
  immediate — `d0w = 0x80;` is `move.w #$0080,d0`, `d0l = 0x00010001;` is `move.l`.
- **`move.w #5,d0` is `move_w(5, d0w)`** (intrinsic). `d0w = 5;` lowers to `moveq #5,d0` — different
  words, so the sized immediate move has no operator form for a signed-byte constant.
- **`*(u16*)a0 = c`** is `move.w #c,(a0)` for every constant: `moveq` does not exist for memory, so
  the memory destination keeps the assignment form. `clr.w (a0)` is `clr_w(*(u16*)a0)` — `x = 0` is a
  move, never a `clr`.
- **`aN = c`** is `movea.l #c,aN`; `aN = src` is `movea.l src,aN`. `movea.w` is `movea_w(src, aN)`
  (intrinsic).
- **`dst += c` / `dst -= c`** (data register or memory): `c` in 1..8 is `addq`/`subq` — `c = 1` is the
  increment/decrement (`d0w++`, `(*(u16*)a0)++;`), 2..8 the op-assignment (`d0w += 3;`); `c` outside
  1..8 is `addi`/`subi` (`d0w += 9;`, `*(u16*)a0 += 0x1234;`). So `addi.w #3,d0` is `addi_w(3, d0w)`
  (intrinsic) and `addq.w #3,d0` is `d0w += 3;`.
- **`aN += c`** (1..8) is `addq.l #c,aN` (`a0++` for 1, `a0 += 8;`); **`aN += src`** is `adda.l src,aN`;
  **`aN -= src`** is `suba.l`. The word forms are intrinsics: `addq_w(3, a0)`, `adda_w(d0w, a0)`,
  `suba_w(*(u16*)a0, a0)`.
- **`dst &= c` / `dst |= c` / `dst ^= c`** on a data register or memory is `andi`/`ori`/`eori` with the
  constant (any value, 0..2ⁿ-1 for the size); on `sr`/`ccr` the spelling is the intrinsic
  `andi_w(c, ccr)` / `ori_w(c, ccr)` / `eori_w(c, sr)` — a status register is not an lvalue.
  `cmpi` has no assignment form: `cmpi_w(3, d0w)` always.
- **Shifts.** `dN <<= c` (1..8) is `lsl` immediate; `dN <<= dM` is `lsl` register; `dN >>= c` / `dN >>= dM`
  is `lsr`. A memory shift is word-sized and count 1: `*(u16*)(ea) <<= 1;` is `lsl.w (ea)`,
  `*(u16*)(ea) >>= 1;` is `lsr.w (ea)`, and the signed cast `*(s16*)…` picks `asl.w` / `asr.w`. The
  arithmetic shifts on a data register have no operator form (`asl_b(8, d0b)`), nor do the rotates
  (`rol_w`, `ror_l`, `roxl_b`, `roxr_w`, each `(count, dN)` or the memory form `rol_w(ea)`).
- **Registers and immediates never mix.** `aN` as an operand is long; `aN += d1w` fails ("the statement
  is long") — write `adda_w(d1w, a0)` for the word encoding, `a0 += d1l` for the long one.

## 4. The intrinsic tier (the fallback and the rest)

The intrinsic is `<family mnemonic>[_<size>](args)`, with the size token `b`/`w`/`l` where the family
has one, and the arguments in the decoder's operand order (the listing's order — source before
destination, `#imm` before its destination, the effective address before the destination register, the
count or bit number before the operand it applies to). The table's `intrinsic fallback` column is the
exact call for the row's witness, and for a tier-2 row the spelling *is* that call. The pinned shapes:

- `move_b/move_w/move_l(src, dst)`, `movea_w/movea_l(src, aN)`, `moveq(c, dNl)`
- `movem_w_to/movem_w_from/movem_l_to/movem_l_from(mask, ea)` — `mask` is the logical register mask
  (bit = register), `_to` is memory → registers
- `movep_w/movep_l(dreg, d16(aN))` / `movep_w/movep_l(d16(aN), dreg)`
- `lea(addr, aN)`, `pea(addr)`, `jmp(addr)`, `jsr(addr)`, `exg(reg, reg)`, `swap(dNl)`, `link(aN, disp)`,
  `unlk(aN)`, `move_from_sr(ea)`, `move_to_sr(ea)`, `move_to_ccr(ea)`, `move_to_usp(aN)`,
  `move_from_usp(aN)`
- `andi/ori/eori/addi/subi/cmpi_b/w/l(c, dst)` (`c, sr` / `c, ccr` for the status immediates)
- `add/sub/and/or/cmp/eor/addx/subx_b/w/l(src, dst)`, `adda/suba/cmpa_w/l(src, aN)`,
  `cmpm_b/w/l(src, dst)`, `mulu/muls/divu/divs/chk_w(ea, dNw)`
- `neg/negx/not/clr/tst_b/w/l(ea)`, `ext_w(dNw)`, `ext_l(dNl)`, `nbcd(ea)`, `tas(ea)`, `abcd(src, dst)`,
  `sbcd(src, dst)`
- `asl/asr/lsl/lsr/rol/ror/roxl/roxr_b/w/l(count, dN)` or `…_w(ea)` (one argument: the memory word)
- `btst/bchg/bclr/bset(bit, ea)` — `bit` a number or a data register alias (`d0l`), `ea` a long alias
  (`dNl`) or a byte memory lvalue
- `b<cc>_s/_w(L)`, `bra_s/_w(L)`, `bsr_s/_w(L)`, `db<cc>(dNw, L)`, `s<cc>(ea)`; `cc` is one of `t f hi
  ls cc cs ne eq vc vs pl mi ge lt gt le`
- `trap(n)`, `stop(imm)`, `rts()`, `rtr()`, `rte()`, `nop()`, `reset()`, `trapv()`

Every family the decoder names has an intrinsic (the sweep proves it: all 45 815 non-illegal first words
render and lower back to their own words), so no instruction is ever unspellable — the intrinsic tier is
the totality guarantee, the operator tier is the readable subset.

## 5. The table

Sizes: `b`, `w`, `l` are the operand size; `s` is the short branch form (`bcc.s`/`bra.s` — the word form
is `w`); `—` is a mnemonic with no size token. Modes: the decoder's operand order, one name per operand
(`—` = no operand); the index token `Xn` in a spelling is any of `dNw`, `dNl`, `aNw`, `aNl`. Tier: `1`
the operator spelling, `2` the mnemonic intrinsic (its fallback column is `—` because the spelling is
the intrinsic). Bytes: the witness instruction's words from `InstructionEncoder`, generated not typed.
The spellings in the block are today's tree's canonical text (register aliases and casts); they are the
rows of the equivalence — the owner's ruling of §7 changes the surface of a tier-1 assignment, not the
instruction any row names.

<!-- BEGIN GENERATED TABLE — check-lowering-table --write -->
rows 1,839 — operator 726, intrinsic 1,113; families 77 of 78 (Illegal refused)

| operand kind (`OperandKind`) | mode |
|---|---|
| DataRegister | Dn |
| AddressRegister | An |
| AddressIndirect | (An) |
| PostIncrement | (An)+ |
| PreDecrement | -(An) |
| Displacement | (d16,An) |
| Indexed | (d8,An,Xn) |
| AbsoluteShort | (xxx).w |
| AbsoluteLong | (xxx).l |
| PcDisplacement | (d16,PC) |
| PcIndexed | (d8,PC,Xn) |
| Immediate | #imm |
| StatusRegister | SR |
| ConditionCodeRegister | CCR |
| UserStackPointer | USP |

| family | rows | operator | intrinsic | sizes | modes |
|---|---:|---:|---:|---|---|
| Move | 377 | 142 | 235 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Movea | 26 | 13 | 13 | w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Moveq | 1 | 1 | 0 | — | #imm, Dn |
| Movem | 32 | 0 | 32 | w, l | (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An) |
| Movep | 4 | 0 | 4 | w, l | (d16,An), Dn |
| Lea | 8 | 0 | 8 | — | (An), (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, An |
| Pea | 8 | 0 | 8 | — | (An), (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w |
| Exg | 3 | 0 | 3 | l | An, Dn |
| Swap | 1 | 0 | 1 | — | Dn |
| Link | 1 | 0 | 1 | — | An |
| Unlk | 1 | 0 | 1 | — | An |
| MoveFromSr | 9 | 0 | 9 | w | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn, SR |
| MoveToSr | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn, SR |
| MoveToCcr | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), CCR, Dn |
| MoveUsp | 2 | 0 | 2 | l | An, USP |
| Andi | 29 | 27 | 2 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), CCR, Dn, SR |
| Ori | 31 | 29 | 2 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), CCR, Dn, SR |
| Eori | 29 | 27 | 2 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), CCR, Dn, SR |
| Add | 62 | 57 | 5 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Adda | 26 | 11 | 15 | w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Addi | 43 | 27 | 16 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Addq | 57 | 56 | 1 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Addx | 6 | 0 | 6 | b, w, l | -(An), Dn |
| Sub | 62 | 57 | 5 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Suba | 26 | 11 | 15 | w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Subi | 43 | 27 | 16 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Subq | 57 | 56 | 1 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Subx | 6 | 0 | 6 | b, w, l | -(An), Dn |
| Cmp | 38 | 0 | 38 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Cmpa | 26 | 0 | 26 | w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), An, Dn |
| Cmpi | 27 | 0 | 27 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Cmpm | 3 | 0 | 3 | b, w, l | (An)+ |
| Neg | 27 | 0 | 27 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Negx | 27 | 0 | 27 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Clr | 27 | 0 | 27 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Ext | 2 | 0 | 2 | w, l | Dn |
| Mulu | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Muls | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Divu | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Divs | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Abcd | 2 | 0 | 2 | b | -(An), Dn |
| Sbcd | 2 | 0 | 2 | b | -(An), Dn |
| Nbcd | 9 | 0 | 9 | b | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| And | 60 | 57 | 3 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Or | 60 | 57 | 3 | b, w, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Eor | 27 | 27 | 0 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Not | 27 | 0 | 27 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Tst | 27 | 0 | 27 | b, w, l | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Tas | 9 | 0 | 9 | b | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Asl | 14 | 8 | 6 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Asr | 14 | 8 | 6 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Lsl | 14 | 14 | 0 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Lsr | 14 | 14 | 0 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Rol | 14 | 0 | 14 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Ror | 14 | 0 | 14 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Roxl | 14 | 0 | 14 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Roxr | 14 | 0 | 14 | b, w, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Btst | 23 | 0 | 23 | b, l | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Bchg | 18 | 0 | 18 | b, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Bclr | 18 | 0 | 18 | b, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Bset | 18 | 0 | 18 | b, l | #imm, (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Bcc | 28 | 0 | 28 | w, s | — |
| Bra | 2 | 0 | 2 | w, s | — |
| Bsr | 2 | 0 | 2 | w, s | — |
| Dbcc | 16 | 0 | 16 | — | Dn |
| Scc | 144 | 0 | 144 | b | (An), (An)+, (d16,An), (d8,An,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Jmp | 8 | 0 | 8 | — | (An), (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w |
| Jsr | 8 | 0 | 8 | — | (An), (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w |
| Rts | 1 | 0 | 1 | — | — |
| Rtr | 1 | 0 | 1 | — | — |
| Rte | 1 | 0 | 1 | — | — |
| Trap | 1 | 0 | 1 | — | — |
| Trapv | 1 | 0 | 1 | — | — |
| Chk | 12 | 0 | 12 | w | #imm, (An), (An)+, (d16,An), (d16,PC), (d8,An,Xn), (d8,PC,Xn), (xxx).l, (xxx).w, -(An), Dn |
| Nop | 1 | 0 | 1 | — | — |
| Stop | 1 | 0 | 1 | — | #imm |
| Reset | 1 | 0 | 1 | — | — |

### Move — 377 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 = 1b;` | 1 | `move.b #$01,(a0)` | 10BC 0001 | `move_b(1, *(u8*)a0);` |
| b | #imm, (An)+ | `*(u8*)(a0++) = 1b;` | 1 | `move.b #$01,(a0)+` | 10FC 0001 | `move_b(1, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) = 1b;` | 1 | `move.b #$01,1(a0)` | 117C 0001 0001 | `move_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = 1b;` | 1 | `move.b #$01,1(a0,d0.w)` | 11BC 0001 0001 | `move_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 = 1b;` | 1 | `move.b #$01,$00010001` | 13FC 0001 0001 0001 | `move_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) = 0b;` | 1 | `move.b #$00,$00000000` | 13FC 0000 0000 0000 | `move_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).w | `*(u8*)1 = 1b;` | 1 | `move.b #$01,$00000001` | 11FC 0001 0001 | `move_b(1, *(u8*)1);` |
| b | #imm, -(An) | `*(u8*)(--a0) = 1b;` | 1 | `move.b #$01,-(a0)` | 113C 0001 | `move_b(1, *(u8*)(--a0));` |
| b | #imm, Dn | `d0 = 1b;` | 1 | `move.b #$01,d0` | 103C 0001 | `move_b(1, d0b);` |
| b | (An)+, (An) | `move_b(*(u8*)(a0++), *(u8*)a0);` | 2 | `move.b (a0)+,(a0)` | 1098 | — |
| b | (An)+, (An)+ | `move_b(*(u8*)(a0++), *(u8*)(a0++));` | 2 | `move.b (a0)+,(a0)+` | 10D8 | — |
| b | (An)+, (d16,An) | `move_b(*(u8*)(a0++), *(u8*)(a0 + 1));` | 2 | `move.b (a0)+,1(a0)` | 1158 0001 | — |
| b | (An)+, (d8,An,Xn) | `move_b(*(u8*)(a0++), *(u8*)(a0 + d0w + 1));` | 2 | `move.b (a0)+,1(a0,d0.w)` | 1198 0001 | — |
| b | (An)+, (xxx).l | `move_b(*(u8*)(a0++), *(u8*)0x00010001);` | 2 | `move.b (a0)+,$00010001` | 13D8 0001 0001 | — |
| b | (An)+, (xxx).l | `move_b(*(u8*)(a0++), *(u8*)abs_l(0xFFFF8800));` | 2 | `move.b (a0)+,$FFFF8800` | 13D8 FFFF 8800 | — |
| b | (An)+, (xxx).w | `move_b(*(u8*)(a0++), *(u8*)1);` | 2 | `move.b (a0)+,$00000001` | 11D8 0001 | — |
| b | (An)+, -(An) | `move_b(*(u8*)(a0++), *(u8*)(--a0));` | 2 | `move.b (a0)+,-(a0)` | 1118 | — |
| b | (An)+, Dn | `d0 = *(u8*)(a0++);` | 1 | `move.b (a0)+,d0` | 1018 | `move_b(*(u8*)(a0++), d0b);` |
| b | (An), (An) | `move_b(*(u8*)a0, *(u8*)a0);` | 2 | `move.b (a0),(a0)` | 1090 | — |
| b | (An), (An)+ | `move_b(*(u8*)a0, *(u8*)(a0++));` | 2 | `move.b (a0),(a0)+` | 10D0 | — |
| b | (An), (d16,An) | `move_b(*(u8*)a0, *(u8*)(a0 + 1));` | 2 | `move.b (a0),1(a0)` | 1150 0001 | — |
| b | (An), (d8,An,Xn) | `move_b(*(u8*)a0, *(u8*)(a0 + d0w + 1));` | 2 | `move.b (a0),1(a0,d0.w)` | 1190 0001 | — |
| b | (An), (xxx).l | `move_b(*(u8*)a0, *(u8*)0x00010001);` | 2 | `move.b (a0),$00010001` | 13D0 0001 0001 | — |
| b | (An), (xxx).l | `move_b(*(u8*)a0, *(u8*)abs_l(0xFFFF8800));` | 2 | `move.b (a0),$FFFF8800` | 13D0 FFFF 8800 | — |
| b | (An), (xxx).w | `move_b(*(u8*)a0, *(u8*)1);` | 2 | `move.b (a0),$00000001` | 11D0 0001 | — |
| b | (An), -(An) | `move_b(*(u8*)a0, *(u8*)(--a0));` | 2 | `move.b (a0),-(a0)` | 1110 | — |
| b | (An), Dn | `d0 = *(u8*)a0;` | 1 | `move.b (a0),d0` | 1010 | `move_b(*(u8*)a0, d0b);` |
| b | (d16,An), (An) | `move_b(*(u8*)(a0 + 1), *(u8*)a0);` | 2 | `move.b 1(a0),(a0)` | 10A8 0001 | — |
| b | (d16,An), (An)+ | `move_b(*(u8*)(a0 + 1), *(u8*)(a0++));` | 2 | `move.b 1(a0),(a0)+` | 10E8 0001 | — |
| b | (d16,An), (d16,An) | `move_b(*(u8*)(a0 + 1), *(u8*)(a0 + 1));` | 2 | `move.b 1(a0),1(a0)` | 1168 0001 0001 | — |
| b | (d16,An), (d8,An,Xn) | `move_b(*(u8*)(a0 + 1), *(u8*)(a0 + d0w + 1));` | 2 | `move.b 1(a0),1(a0,d0.w)` | 11A8 0001 0001 | — |
| b | (d16,An), (xxx).l | `move_b(*(u8*)(a0 + 1), *(u8*)0x00010001);` | 2 | `move.b 1(a0),$00010001` | 13E8 0001 0001 0001 | — |
| b | (d16,An), (xxx).l | `move_b(*(u8*)(a0 + 0), *(u8*)abs_l(0));` | 2 | `move.b 0(a0),$00000000` | 13E8 0000 0000 0000 | — |
| b | (d16,An), (xxx).w | `move_b(*(u8*)(a0 + 1), *(u8*)1);` | 2 | `move.b 1(a0),$00000001` | 11E8 0001 0001 | — |
| b | (d16,An), -(An) | `move_b(*(u8*)(a0 + 1), *(u8*)(--a0));` | 2 | `move.b 1(a0),-(a0)` | 1128 0001 | — |
| b | (d16,An), Dn | `d0 = *(u8*)(a0 + 1);` | 1 | `move.b 1(a0),d0` | 1028 0001 | `move_b(*(u8*)(a0 + 1), d0b);` |
| b | (d16,PC), (An) | `move_b(*(u8*)(pc + 0x00010003), *(u8*)a0);` | 2 | `move.b $00010003(pc),(a0)` | 10BA 0001 | — |
| b | (d16,PC), (An)+ | `move_b(*(u8*)(pc + 0x00010003), *(u8*)(a0++));` | 2 | `move.b $00010003(pc),(a0)+` | 10FA 0001 | — |
| b | (d16,PC), (d16,An) | `move_b(*(u8*)(pc + 0x00010003), *(u8*)(a0 + 1));` | 2 | `move.b $00010003(pc),1(a0)` | 117A 0001 0001 | — |
| b | (d16,PC), (d8,An,Xn) | `move_b(*(u8*)(pc + 0x00010003), *(u8*)(a0 + d0w + 1));` | 2 | `move.b $00010003(pc),1(a0,d0.w)` | 11BA 0001 0001 | — |
| b | (d16,PC), (xxx).l | `move_b(*(u8*)(pc + 0x00010003), *(u8*)0x00010001);` | 2 | `move.b $00010003(pc),$00010001` | 13FA 0001 0001 0001 | — |
| b | (d16,PC), (xxx).l | `move_b(*(u8*)(pc + 0x00010002), *(u8*)abs_l(0));` | 2 | `move.b $00010002(pc),$00000000` | 13FA 0000 0000 0000 | — |
| b | (d16,PC), (xxx).w | `move_b(*(u8*)(pc + 0x00010003), *(u8*)1);` | 2 | `move.b $00010003(pc),$00000001` | 11FA 0001 0001 | — |
| b | (d16,PC), -(An) | `move_b(*(u8*)(pc + 0x00010003), *(u8*)(--a0));` | 2 | `move.b $00010003(pc),-(a0)` | 113A 0001 | — |
| b | (d16,PC), Dn | `d0 = *(u8*)(pc + 0x00010003);` | 1 | `move.b $00010003(pc),d0` | 103A 0001 | `move_b(*(u8*)(pc + 0x00010003), d0b);` |
| b | (d8,An,Xn), (An) | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)a0);` | 2 | `move.b 1(a0,d0.w),(a0)` | 10B0 0001 | — |
| b | (d8,An,Xn), (An)+ | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)(a0++));` | 2 | `move.b 1(a0,d0.w),(a0)+` | 10F0 0001 | — |
| b | (d8,An,Xn), (d16,An) | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)(a0 + 1));` | 2 | `move.b 1(a0,d0.w),1(a0)` | 1170 0001 0001 | — |
| b | (d8,An,Xn), (d8,An,Xn) | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)(a0 + d0w + 1));` | 2 | `move.b 1(a0,d0.w),1(a0,d0.w)` | 11B0 0001 0001 | — |
| b | (d8,An,Xn), (xxx).l | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)0x00010001);` | 2 | `move.b 1(a0,d0.w),$00010001` | 13F0 0001 0001 0001 | — |
| b | (d8,An,Xn), (xxx).l | `move_b(*(u8*)(a0 + d0w), *(u8*)abs_l(0));` | 2 | `move.b 0(a0,d0.w),$00000000` | 13F0 0000 0000 0000 | — |
| b | (d8,An,Xn), (xxx).w | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)1);` | 2 | `move.b 1(a0,d0.w),$00000001` | 11F0 0001 0001 | — |
| b | (d8,An,Xn), -(An) | `move_b(*(u8*)(a0 + d0w + 1), *(u8*)(--a0));` | 2 | `move.b 1(a0,d0.w),-(a0)` | 1130 0001 | — |
| b | (d8,An,Xn), Dn | `d0 = *(u8*)(a0 + d0w + 1);` | 1 | `move.b 1(a0,d0.w),d0` | 1030 0001 | `move_b(*(u8*)(a0 + d0w + 1), d0b);` |
| b | (d8,PC,Xn), (An) | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)a0);` | 2 | `move.b $00010003(pc,d0.w),(a0)` | 10BB 0001 | — |
| b | (d8,PC,Xn), (An)+ | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)(a0++));` | 2 | `move.b $00010003(pc,d0.w),(a0)+` | 10FB 0001 | — |
| b | (d8,PC,Xn), (d16,An) | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)(a0 + 1));` | 2 | `move.b $00010003(pc,d0.w),1(a0)` | 117B 0001 0001 | — |
| b | (d8,PC,Xn), (d8,An,Xn) | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)(a0 + d0w + 1));` | 2 | `move.b $00010003(pc,d0.w),1(a0,d0.w)` | 11BB 0001 0001 | — |
| b | (d8,PC,Xn), (xxx).l | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)0x00010001);` | 2 | `move.b $00010003(pc,d0.w),$00010001` | 13FB 0001 0001 0001 | — |
| b | (d8,PC,Xn), (xxx).l | `move_b(*(u8*)(pc + d0w + 0x00010002), *(u8*)abs_l(0));` | 2 | `move.b $00010002(pc,d0.w),$00000000` | 13FB 0000 0000 0000 | — |
| b | (d8,PC,Xn), (xxx).w | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)1);` | 2 | `move.b $00010003(pc,d0.w),$00000001` | 11FB 0001 0001 | — |
| b | (d8,PC,Xn), -(An) | `move_b(*(u8*)(pc + d0w + 0x00010003), *(u8*)(--a0));` | 2 | `move.b $00010003(pc,d0.w),-(a0)` | 113B 0001 | — |
| b | (d8,PC,Xn), Dn | `d0 = *(u8*)(pc + d0w + 0x00010003);` | 1 | `move.b $00010003(pc,d0.w),d0` | 103B 0001 | `move_b(*(u8*)(pc + d0w + 0x00010003), d0b);` |
| b | (xxx).l, (An) | `move_b(*(u8*)0x00010001, *(u8*)a0);` | 2 | `move.b $00010001,(a0)` | 10B9 0001 0001 | — |
| b | (xxx).l, (An) | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)a0);` | 2 | `move.b $FFFF8800,(a0)` | 10B9 FFFF 8800 | — |
| b | (xxx).l, (An)+ | `move_b(*(u8*)0x00010001, *(u8*)(a0++));` | 2 | `move.b $00010001,(a0)+` | 10F9 0001 0001 | — |
| b | (xxx).l, (An)+ | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)(a0++));` | 2 | `move.b $FFFF8800,(a0)+` | 10F9 FFFF 8800 | — |
| b | (xxx).l, (d16,An) | `move_b(*(u8*)0x00010001, *(u8*)(a0 + 1));` | 2 | `move.b $00010001,1(a0)` | 1179 0001 0001 0001 | — |
| b | (xxx).l, (d16,An) | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)(a0 - 1));` | 2 | `move.b $FFFF8800,-1(a0)` | 1179 FFFF 8800 FFFF | — |
| b | (xxx).l, (d8,An,Xn) | `move_b(*(u8*)0x00010001, *(u8*)(a0 + d0w + 1));` | 2 | `move.b $00010001,1(a0,d0.w)` | 11B9 0001 0001 0001 | — |
| b | (xxx).l, (d8,An,Xn) | `move_b(*(u8*)abs_l(0), *(u8*)(a0 + d0w));` | 2 | `move.b $00000000,0(a0,d0.w)` | 11B9 0000 0000 0000 | — |
| b | (xxx).l, (xxx).l | `move_b(*(u8*)0x00010001, *(u8*)0x00010001);` | 2 | `move.b $00010001,$00010001` | 13F9 0001 0001 0001 0001 | — |
| b | (xxx).l, (xxx).l | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)abs_l(0xFFFF8800));` | 2 | `move.b $FFFF8800,$FFFF8800` | 13F9 FFFF 8800 FFFF 8800 | — |
| b | (xxx).l, (xxx).w | `move_b(*(u8*)0x00010001, *(u8*)1);` | 2 | `move.b $00010001,$00000001` | 11F9 0001 0001 0001 | — |
| b | (xxx).l, (xxx).w | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)0xFFFFFFFF);` | 2 | `move.b $FFFF8800,$00FFFFFF` | 11F9 FFFF 8800 FFFF | — |
| b | (xxx).l, -(An) | `move_b(*(u8*)0x00010001, *(u8*)(--a0));` | 2 | `move.b $00010001,-(a0)` | 1139 0001 0001 | — |
| b | (xxx).l, -(An) | `move_b(*(u8*)abs_l(0xFFFF8800), *(u8*)(--a0));` | 2 | `move.b $FFFF8800,-(a0)` | 1139 FFFF 8800 | — |
| b | (xxx).l, Dn | `d0 = *(u8*)0x00010001;` | 1 | `move.b $00010001,d0` | 1039 0001 0001 | `move_b(*(u8*)0x00010001, d0b);` |
| b | (xxx).l, Dn | `d0 = *(u8*)abs_l(0xFFFF8800);` | 1 | `move.b $FFFF8800,d0` | 1039 FFFF 8800 | `move_b(*(u8*)abs_l(0xFFFF8800), d0b);` |
| b | (xxx).w, (An) | `move_b(*(u8*)1, *(u8*)a0);` | 2 | `move.b $00000001,(a0)` | 10B8 0001 | — |
| b | (xxx).w, (An)+ | `move_b(*(u8*)1, *(u8*)(a0++));` | 2 | `move.b $00000001,(a0)+` | 10F8 0001 | — |
| b | (xxx).w, (d16,An) | `move_b(*(u8*)1, *(u8*)(a0 + 1));` | 2 | `move.b $00000001,1(a0)` | 1178 0001 0001 | — |
| b | (xxx).w, (d8,An,Xn) | `move_b(*(u8*)1, *(u8*)(a0 + d0w + 1));` | 2 | `move.b $00000001,1(a0,d0.w)` | 11B8 0001 0001 | — |
| b | (xxx).w, (xxx).l | `move_b(*(u8*)1, *(u8*)0x00010001);` | 2 | `move.b $00000001,$00010001` | 13F8 0001 0001 0001 | — |
| b | (xxx).w, (xxx).l | `move_b(*(u8*)0, *(u8*)abs_l(0));` | 2 | `move.b $00000000,$00000000` | 13F8 0000 0000 0000 | — |
| b | (xxx).w, (xxx).w | `move_b(*(u8*)1, *(u8*)1);` | 2 | `move.b $00000001,$00000001` | 11F8 0001 0001 | — |
| b | (xxx).w, -(An) | `move_b(*(u8*)1, *(u8*)(--a0));` | 2 | `move.b $00000001,-(a0)` | 1138 0001 | — |
| b | (xxx).w, Dn | `d0 = *(u8*)1;` | 1 | `move.b $00000001,d0` | 1038 0001 | `move_b(*(u8*)1, d0b);` |
| b | -(An), (An) | `move_b(*(u8*)(--a0), *(u8*)a0);` | 2 | `move.b -(a0),(a0)` | 10A0 | — |
| b | -(An), (An)+ | `move_b(*(u8*)(--a0), *(u8*)(a0++));` | 2 | `move.b -(a0),(a0)+` | 10E0 | — |
| b | -(An), (d16,An) | `move_b(*(u8*)(--a0), *(u8*)(a0 + 1));` | 2 | `move.b -(a0),1(a0)` | 1160 0001 | — |
| b | -(An), (d8,An,Xn) | `move_b(*(u8*)(--a0), *(u8*)(a0 + d0w + 1));` | 2 | `move.b -(a0),1(a0,d0.w)` | 11A0 0001 | — |
| b | -(An), (xxx).l | `move_b(*(u8*)(--a0), *(u8*)0x00010001);` | 2 | `move.b -(a0),$00010001` | 13E0 0001 0001 | — |
| b | -(An), (xxx).l | `move_b(*(u8*)(--a0), *(u8*)abs_l(0xFFFF8800));` | 2 | `move.b -(a0),$FFFF8800` | 13E0 FFFF 8800 | — |
| b | -(An), (xxx).w | `move_b(*(u8*)(--a0), *(u8*)1);` | 2 | `move.b -(a0),$00000001` | 11E0 0001 | — |
| b | -(An), -(An) | `move_b(*(u8*)(--a0), *(u8*)(--a0));` | 2 | `move.b -(a0),-(a0)` | 1120 | — |
| b | -(An), Dn | `d0 = *(u8*)(--a0);` | 1 | `move.b -(a0),d0` | 1020 | `move_b(*(u8*)(--a0), d0b);` |
| b | Dn, (An) | `*(u8*)a0 = d0;` | 1 | `move.b d0,(a0)` | 1080 | `move_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) = d0;` | 1 | `move.b d0,(a0)+` | 10C0 | `move_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) = d0;` | 1 | `move.b d0,1(a0)` | 1140 0001 | `move_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = d0;` | 1 | `move.b d0,1(a0,d0.w)` | 1180 0001 | `move_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 = d0;` | 1 | `move.b d0,$00010001` | 13C0 0001 0001 | `move_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) = d0;` | 1 | `move.b d0,$FFFF8800` | 13C0 FFFF 8800 | `move_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 = d0;` | 1 | `move.b d0,$00000001` | 11C0 0001 | `move_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) = d0;` | 1 | `move.b d0,-(a0)` | 1100 | `move_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 = d0b;` | 1 | `move.b d0,d0` | 1000 | `move_b(d0b, d0b);` |
| w | #imm, (An) | `*(u16*)a0 = 1w;` | 1 | `move.w #$0001,(a0)` | 30BC 0001 | `move_w(1, *(u16*)a0);` |
| w | #imm, (An)+ | `*(u16*)(a0++) = 1w;` | 1 | `move.w #$0001,(a0)+` | 30FC 0001 | `move_w(1, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) = 1w;` | 1 | `move.w #$0001,1(a0)` | 317C 0001 0001 | `move_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) = 1w;` | 1 | `move.w #$0001,1(a0,d0.w)` | 31BC 0001 0001 | `move_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 = 1w;` | 1 | `move.w #$0001,$00010001` | 33FC 0001 0001 0001 | `move_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) = 0w;` | 1 | `move.w #$0000,$00000000` | 33FC 0000 0000 0000 | `move_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).w | `*(u16*)1 = 1w;` | 1 | `move.w #$0001,$00000001` | 31FC 0001 0001 | `move_w(1, *(u16*)1);` |
| w | #imm, -(An) | `*(u16*)(--a0) = 1w;` | 1 | `move.w #$0001,-(a0)` | 313C 0001 | `move_w(1, *(u16*)(--a0));` |
| w | #imm, Dn | `d0 = 1w;` | 1 | `move.w #$0001,d0` | 303C 0001 | `move_w(1, d0w);` |
| w | (An)+, (An) | `move_w(*(u16*)(a0++), *(u16*)a0);` | 2 | `move.w (a0)+,(a0)` | 3098 | — |
| w | (An)+, (An) | `pop(*(u16*)a0);` | 1 | `move.w (sp)+,(a0)` | 309F | `move_w(*(u16*)(sp++), *(u16*)a0);` |
| w | (An)+, (An)+ | `move_w(*(u16*)(a0++), *(u16*)(a0++));` | 2 | `move.w (a0)+,(a0)+` | 30D8 | — |
| w | (An)+, (An)+ | `pop(*(u16*)(a0++));` | 1 | `move.w (sp)+,(a0)+` | 30DF | `move_w(*(u16*)(sp++), *(u16*)(a0++));` |
| w | (An)+, (d16,An) | `move_w(*(u16*)(a0++), *(u16*)(a0 + 1));` | 2 | `move.w (a0)+,1(a0)` | 3158 0001 | — |
| w | (An)+, (d16,An) | `pop(*(u16*)(a0 + 1));` | 1 | `move.w (sp)+,1(a0)` | 315F 0001 | `move_w(*(u16*)(sp++), *(u16*)(a0 + 1));` |
| w | (An)+, (d8,An,Xn) | `move_w(*(u16*)(a0++), *(u16*)(a0 + d0w + 1));` | 2 | `move.w (a0)+,1(a0,d0.w)` | 3198 0001 | — |
| w | (An)+, (d8,An,Xn) | `pop(*(u16*)(a0 + d0w + 1));` | 1 | `move.w (sp)+,1(a0,d0.w)` | 319F 0001 | `move_w(*(u16*)(sp++), *(u16*)(a0 + d0w + 1));` |
| w | (An)+, (xxx).l | `move_w(*(u16*)(a0++), *(u16*)0x00010001);` | 2 | `move.w (a0)+,$00010001` | 33D8 0001 0001 | — |
| w | (An)+, (xxx).l | `move_w(*(u16*)(a0++), *(u16*)abs_l(0xFFFF8800));` | 2 | `move.w (a0)+,$FFFF8800` | 33D8 FFFF 8800 | — |
| w | (An)+, (xxx).l | `pop(*(u16*)0x00010001);` | 1 | `move.w (sp)+,$00010001` | 33DF 0001 0001 | `move_w(*(u16*)(sp++), *(u16*)0x00010001);` |
| w | (An)+, (xxx).l | `pop(*(u16*)abs_l(0xFFFF8800));` | 1 | `move.w (sp)+,$FFFF8800` | 33DF FFFF 8800 | `move_w(*(u16*)(sp++), *(u16*)abs_l(0xFFFF8800));` |
| w | (An)+, (xxx).w | `move_w(*(u16*)(a0++), *(u16*)1);` | 2 | `move.w (a0)+,$00000001` | 31D8 0001 | — |
| w | (An)+, (xxx).w | `pop(*(u16*)1);` | 1 | `move.w (sp)+,$00000001` | 31DF 0001 | `move_w(*(u16*)(sp++), *(u16*)1);` |
| w | (An)+, -(An) | `move_w(*(u16*)(a0++), *(u16*)(--a0));` | 2 | `move.w (a0)+,-(a0)` | 3118 | — |
| w | (An)+, -(An) | `pop(*(u16*)(--a0));` | 1 | `move.w (sp)+,-(a0)` | 311F | `move_w(*(u16*)(sp++), *(u16*)(--a0));` |
| w | (An)+, -(An) | `push(*(u16*)(a0++));` | 1 | `move.w (a0)+,-(sp)` | 3F18 | `move_w(*(u16*)(a0++), *(u16*)(--sp));` |
| w | (An)+, Dn | `d0 = *(u16*)(a0++);` | 1 | `move.w (a0)+,d0` | 3018 | `move_w(*(u16*)(a0++), d0w);` |
| w | (An)+, Dn | `pop(d0w);` | 1 | `move.w (sp)+,d0` | 301F | `move_w(*(u16*)(sp++), d0w);` |
| w | (An), (An) | `move_w(*(u16*)a0, *(u16*)a0);` | 2 | `move.w (a0),(a0)` | 3090 | — |
| w | (An), (An)+ | `move_w(*(u16*)a0, *(u16*)(a0++));` | 2 | `move.w (a0),(a0)+` | 30D0 | — |
| w | (An), (d16,An) | `move_w(*(u16*)a0, *(u16*)(a0 + 1));` | 2 | `move.w (a0),1(a0)` | 3150 0001 | — |
| w | (An), (d8,An,Xn) | `move_w(*(u16*)a0, *(u16*)(a0 + d0w + 1));` | 2 | `move.w (a0),1(a0,d0.w)` | 3190 0001 | — |
| w | (An), (xxx).l | `move_w(*(u16*)a0, *(u16*)0x00010001);` | 2 | `move.w (a0),$00010001` | 33D0 0001 0001 | — |
| w | (An), (xxx).l | `move_w(*(u16*)a0, *(u16*)abs_l(0xFFFF8800));` | 2 | `move.w (a0),$FFFF8800` | 33D0 FFFF 8800 | — |
| w | (An), (xxx).w | `move_w(*(u16*)a0, *(u16*)1);` | 2 | `move.w (a0),$00000001` | 31D0 0001 | — |
| w | (An), -(An) | `move_w(*(u16*)a0, *(u16*)(--a0));` | 2 | `move.w (a0),-(a0)` | 3110 | — |
| w | (An), -(An) | `push(*(u16*)a0);` | 1 | `move.w (a0),-(sp)` | 3F10 | `move_w(*(u16*)a0, *(u16*)(--sp));` |
| w | (An), Dn | `d0 = *(u16*)a0;` | 1 | `move.w (a0),d0` | 3010 | `move_w(*(u16*)a0, d0w);` |
| w | (d16,An), (An) | `move_w(*(u16*)(a0 + 1), *(u16*)a0);` | 2 | `move.w 1(a0),(a0)` | 30A8 0001 | — |
| w | (d16,An), (An)+ | `move_w(*(u16*)(a0 + 1), *(u16*)(a0++));` | 2 | `move.w 1(a0),(a0)+` | 30E8 0001 | — |
| w | (d16,An), (d16,An) | `move_w(*(u16*)(a0 + 1), *(u16*)(a0 + 1));` | 2 | `move.w 1(a0),1(a0)` | 3168 0001 0001 | — |
| w | (d16,An), (d8,An,Xn) | `move_w(*(u16*)(a0 + 1), *(u16*)(a0 + d0w + 1));` | 2 | `move.w 1(a0),1(a0,d0.w)` | 31A8 0001 0001 | — |
| w | (d16,An), (xxx).l | `move_w(*(u16*)(a0 + 1), *(u16*)0x00010001);` | 2 | `move.w 1(a0),$00010001` | 33E8 0001 0001 0001 | — |
| w | (d16,An), (xxx).l | `move_w(*(u16*)(a0 + 0), *(u16*)abs_l(0));` | 2 | `move.w 0(a0),$00000000` | 33E8 0000 0000 0000 | — |
| w | (d16,An), (xxx).w | `move_w(*(u16*)(a0 + 1), *(u16*)1);` | 2 | `move.w 1(a0),$00000001` | 31E8 0001 0001 | — |
| w | (d16,An), -(An) | `move_w(*(u16*)(a0 + 1), *(u16*)(--a0));` | 2 | `move.w 1(a0),-(a0)` | 3128 0001 | — |
| w | (d16,An), -(An) | `push(*(u16*)(a0 + 1));` | 1 | `move.w 1(a0),-(sp)` | 3F28 0001 | `move_w(*(u16*)(a0 + 1), *(u16*)(--sp));` |
| w | (d16,An), Dn | `d0 = *(u16*)(a0 + 1);` | 1 | `move.w 1(a0),d0` | 3028 0001 | `move_w(*(u16*)(a0 + 1), d0w);` |
| w | (d16,PC), (An) | `move_w(*(u16*)(pc + 0x00010003), *(u16*)a0);` | 2 | `move.w $00010003(pc),(a0)` | 30BA 0001 | — |
| w | (d16,PC), (An)+ | `move_w(*(u16*)(pc + 0x00010003), *(u16*)(a0++));` | 2 | `move.w $00010003(pc),(a0)+` | 30FA 0001 | — |
| w | (d16,PC), (d16,An) | `move_w(*(u16*)(pc + 0x00010003), *(u16*)(a0 + 1));` | 2 | `move.w $00010003(pc),1(a0)` | 317A 0001 0001 | — |
| w | (d16,PC), (d8,An,Xn) | `move_w(*(u16*)(pc + 0x00010003), *(u16*)(a0 + d0w + 1));` | 2 | `move.w $00010003(pc),1(a0,d0.w)` | 31BA 0001 0001 | — |
| w | (d16,PC), (xxx).l | `move_w(*(u16*)(pc + 0x00010003), *(u16*)0x00010001);` | 2 | `move.w $00010003(pc),$00010001` | 33FA 0001 0001 0001 | — |
| w | (d16,PC), (xxx).l | `move_w(*(u16*)(pc + 0x00010002), *(u16*)abs_l(0));` | 2 | `move.w $00010002(pc),$00000000` | 33FA 0000 0000 0000 | — |
| w | (d16,PC), (xxx).w | `move_w(*(u16*)(pc + 0x00010003), *(u16*)1);` | 2 | `move.w $00010003(pc),$00000001` | 31FA 0001 0001 | — |
| w | (d16,PC), -(An) | `move_w(*(u16*)(pc + 0x00010003), *(u16*)(--a0));` | 2 | `move.w $00010003(pc),-(a0)` | 313A 0001 | — |
| w | (d16,PC), -(An) | `push(*(u16*)(pc + 0x00010003));` | 1 | `move.w $00010003(pc),-(sp)` | 3F3A 0001 | `move_w(*(u16*)(pc + 0x00010003), *(u16*)(--sp));` |
| w | (d16,PC), Dn | `d0 = *(u16*)(pc + 0x00010003);` | 1 | `move.w $00010003(pc),d0` | 303A 0001 | `move_w(*(u16*)(pc + 0x00010003), d0w);` |
| w | (d8,An,Xn), (An) | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)a0);` | 2 | `move.w 1(a0,d0.w),(a0)` | 30B0 0001 | — |
| w | (d8,An,Xn), (An)+ | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)(a0++));` | 2 | `move.w 1(a0,d0.w),(a0)+` | 30F0 0001 | — |
| w | (d8,An,Xn), (d16,An) | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)(a0 + 1));` | 2 | `move.w 1(a0,d0.w),1(a0)` | 3170 0001 0001 | — |
| w | (d8,An,Xn), (d8,An,Xn) | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)(a0 + d0w + 1));` | 2 | `move.w 1(a0,d0.w),1(a0,d0.w)` | 31B0 0001 0001 | — |
| w | (d8,An,Xn), (xxx).l | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)0x00010001);` | 2 | `move.w 1(a0,d0.w),$00010001` | 33F0 0001 0001 0001 | — |
| w | (d8,An,Xn), (xxx).l | `move_w(*(u16*)(a0 + d0w), *(u16*)abs_l(0));` | 2 | `move.w 0(a0,d0.w),$00000000` | 33F0 0000 0000 0000 | — |
| w | (d8,An,Xn), (xxx).w | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)1);` | 2 | `move.w 1(a0,d0.w),$00000001` | 31F0 0001 0001 | — |
| w | (d8,An,Xn), -(An) | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)(--a0));` | 2 | `move.w 1(a0,d0.w),-(a0)` | 3130 0001 | — |
| w | (d8,An,Xn), -(An) | `push(*(u16*)(a0 + d0w + 1));` | 1 | `move.w 1(a0,d0.w),-(sp)` | 3F30 0001 | `move_w(*(u16*)(a0 + d0w + 1), *(u16*)(--sp));` |
| w | (d8,An,Xn), Dn | `d0 = *(u16*)(a0 + d0w + 1);` | 1 | `move.w 1(a0,d0.w),d0` | 3030 0001 | `move_w(*(u16*)(a0 + d0w + 1), d0w);` |
| w | (d8,PC,Xn), (An) | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)a0);` | 2 | `move.w $00010003(pc,d0.w),(a0)` | 30BB 0001 | — |
| w | (d8,PC,Xn), (An)+ | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)(a0++));` | 2 | `move.w $00010003(pc,d0.w),(a0)+` | 30FB 0001 | — |
| w | (d8,PC,Xn), (d16,An) | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)(a0 + 1));` | 2 | `move.w $00010003(pc,d0.w),1(a0)` | 317B 0001 0001 | — |
| w | (d8,PC,Xn), (d8,An,Xn) | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)(a0 + d0w + 1));` | 2 | `move.w $00010003(pc,d0.w),1(a0,d0.w)` | 31BB 0001 0001 | — |
| w | (d8,PC,Xn), (xxx).l | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)0x00010001);` | 2 | `move.w $00010003(pc,d0.w),$00010001` | 33FB 0001 0001 0001 | — |
| w | (d8,PC,Xn), (xxx).l | `move_w(*(u16*)(pc + d0w + 0x00010002), *(u16*)abs_l(0));` | 2 | `move.w $00010002(pc,d0.w),$00000000` | 33FB 0000 0000 0000 | — |
| w | (d8,PC,Xn), (xxx).w | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)1);` | 2 | `move.w $00010003(pc,d0.w),$00000001` | 31FB 0001 0001 | — |
| w | (d8,PC,Xn), -(An) | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)(--a0));` | 2 | `move.w $00010003(pc,d0.w),-(a0)` | 313B 0001 | — |
| w | (d8,PC,Xn), -(An) | `push(*(u16*)(pc + d0w + 0x00010003));` | 1 | `move.w $00010003(pc,d0.w),-(sp)` | 3F3B 0001 | `move_w(*(u16*)(pc + d0w + 0x00010003), *(u16*)(--sp));` |
| w | (d8,PC,Xn), Dn | `d0 = *(u16*)(pc + d0w + 0x00010003);` | 1 | `move.w $00010003(pc,d0.w),d0` | 303B 0001 | `move_w(*(u16*)(pc + d0w + 0x00010003), d0w);` |
| w | (xxx).l, (An) | `move_w(*(u16*)0x00010001, *(u16*)a0);` | 2 | `move.w $00010001,(a0)` | 30B9 0001 0001 | — |
| w | (xxx).l, (An) | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)a0);` | 2 | `move.w $FFFF8800,(a0)` | 30B9 FFFF 8800 | — |
| w | (xxx).l, (An)+ | `move_w(*(u16*)0x00010001, *(u16*)(a0++));` | 2 | `move.w $00010001,(a0)+` | 30F9 0001 0001 | — |
| w | (xxx).l, (An)+ | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)(a0++));` | 2 | `move.w $FFFF8800,(a0)+` | 30F9 FFFF 8800 | — |
| w | (xxx).l, (d16,An) | `move_w(*(u16*)0x00010001, *(u16*)(a0 + 1));` | 2 | `move.w $00010001,1(a0)` | 3179 0001 0001 0001 | — |
| w | (xxx).l, (d16,An) | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)(a0 - 1));` | 2 | `move.w $FFFF8800,-1(a0)` | 3179 FFFF 8800 FFFF | — |
| w | (xxx).l, (d8,An,Xn) | `move_w(*(u16*)0x00010001, *(u16*)(a0 + d0w + 1));` | 2 | `move.w $00010001,1(a0,d0.w)` | 31B9 0001 0001 0001 | — |
| w | (xxx).l, (d8,An,Xn) | `move_w(*(u16*)abs_l(0), *(u16*)(a0 + d0w));` | 2 | `move.w $00000000,0(a0,d0.w)` | 31B9 0000 0000 0000 | — |
| w | (xxx).l, (xxx).l | `move_w(*(u16*)0x00010001, *(u16*)0x00010001);` | 2 | `move.w $00010001,$00010001` | 33F9 0001 0001 0001 0001 | — |
| w | (xxx).l, (xxx).l | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)abs_l(0xFFFF8800));` | 2 | `move.w $FFFF8800,$FFFF8800` | 33F9 FFFF 8800 FFFF 8800 | — |
| w | (xxx).l, (xxx).w | `move_w(*(u16*)0x00010001, *(u16*)1);` | 2 | `move.w $00010001,$00000001` | 31F9 0001 0001 0001 | — |
| w | (xxx).l, (xxx).w | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)0xFFFFFFFF);` | 2 | `move.w $FFFF8800,$00FFFFFF` | 31F9 FFFF 8800 FFFF | — |
| w | (xxx).l, -(An) | `move_w(*(u16*)0x00010001, *(u16*)(--a0));` | 2 | `move.w $00010001,-(a0)` | 3139 0001 0001 | — |
| w | (xxx).l, -(An) | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)(--a0));` | 2 | `move.w $FFFF8800,-(a0)` | 3139 FFFF 8800 | — |
| w | (xxx).l, -(An) | `push(*(u16*)0x00010001);` | 1 | `move.w $00010001,-(sp)` | 3F39 0001 0001 | `move_w(*(u16*)0x00010001, *(u16*)(--sp));` |
| w | (xxx).l, -(An) | `push(*(u16*)abs_l(0xFFFF8800));` | 1 | `move.w $FFFF8800,-(sp)` | 3F39 FFFF 8800 | `move_w(*(u16*)abs_l(0xFFFF8800), *(u16*)(--sp));` |
| w | (xxx).l, Dn | `d0 = *(u16*)0x00010001;` | 1 | `move.w $00010001,d0` | 3039 0001 0001 | `move_w(*(u16*)0x00010001, d0w);` |
| w | (xxx).l, Dn | `d0 = *(u16*)abs_l(0xFFFF8800);` | 1 | `move.w $FFFF8800,d0` | 3039 FFFF 8800 | `move_w(*(u16*)abs_l(0xFFFF8800), d0w);` |
| w | (xxx).w, (An) | `move_w(*(u16*)1, *(u16*)a0);` | 2 | `move.w $00000001,(a0)` | 30B8 0001 | — |
| w | (xxx).w, (An)+ | `move_w(*(u16*)1, *(u16*)(a0++));` | 2 | `move.w $00000001,(a0)+` | 30F8 0001 | — |
| w | (xxx).w, (d16,An) | `move_w(*(u16*)1, *(u16*)(a0 + 1));` | 2 | `move.w $00000001,1(a0)` | 3178 0001 0001 | — |
| w | (xxx).w, (d8,An,Xn) | `move_w(*(u16*)1, *(u16*)(a0 + d0w + 1));` | 2 | `move.w $00000001,1(a0,d0.w)` | 31B8 0001 0001 | — |
| w | (xxx).w, (xxx).l | `move_w(*(u16*)1, *(u16*)0x00010001);` | 2 | `move.w $00000001,$00010001` | 33F8 0001 0001 0001 | — |
| w | (xxx).w, (xxx).l | `move_w(*(u16*)0, *(u16*)abs_l(0));` | 2 | `move.w $00000000,$00000000` | 33F8 0000 0000 0000 | — |
| w | (xxx).w, (xxx).w | `move_w(*(u16*)1, *(u16*)1);` | 2 | `move.w $00000001,$00000001` | 31F8 0001 0001 | — |
| w | (xxx).w, -(An) | `move_w(*(u16*)1, *(u16*)(--a0));` | 2 | `move.w $00000001,-(a0)` | 3138 0001 | — |
| w | (xxx).w, -(An) | `push(*(u16*)1);` | 1 | `move.w $00000001,-(sp)` | 3F38 0001 | `move_w(*(u16*)1, *(u16*)(--sp));` |
| w | (xxx).w, Dn | `d0 = *(u16*)1;` | 1 | `move.w $00000001,d0` | 3038 0001 | `move_w(*(u16*)1, d0w);` |
| w | -(An), (An) | `move_w(*(u16*)(--a0), *(u16*)a0);` | 2 | `move.w -(a0),(a0)` | 30A0 | — |
| w | -(An), (An)+ | `move_w(*(u16*)(--a0), *(u16*)(a0++));` | 2 | `move.w -(a0),(a0)+` | 30E0 | — |
| w | -(An), (d16,An) | `move_w(*(u16*)(--a0), *(u16*)(a0 + 1));` | 2 | `move.w -(a0),1(a0)` | 3160 0001 | — |
| w | -(An), (d8,An,Xn) | `move_w(*(u16*)(--a0), *(u16*)(a0 + d0w + 1));` | 2 | `move.w -(a0),1(a0,d0.w)` | 31A0 0001 | — |
| w | -(An), (xxx).l | `move_w(*(u16*)(--a0), *(u16*)0x00010001);` | 2 | `move.w -(a0),$00010001` | 33E0 0001 0001 | — |
| w | -(An), (xxx).l | `move_w(*(u16*)(--a0), *(u16*)abs_l(0xFFFF8800));` | 2 | `move.w -(a0),$FFFF8800` | 33E0 FFFF 8800 | — |
| w | -(An), (xxx).w | `move_w(*(u16*)(--a0), *(u16*)1);` | 2 | `move.w -(a0),$00000001` | 31E0 0001 | — |
| w | -(An), -(An) | `move_w(*(u16*)(--a0), *(u16*)(--a0));` | 2 | `move.w -(a0),-(a0)` | 3120 | — |
| w | -(An), -(An) | `push(*(u16*)(--a0));` | 1 | `move.w -(a0),-(sp)` | 3F20 | `move_w(*(u16*)(--a0), *(u16*)(--sp));` |
| w | -(An), Dn | `d0 = *(u16*)(--a0);` | 1 | `move.w -(a0),d0` | 3020 | `move_w(*(u16*)(--a0), d0w);` |
| w | An, (An) | `*(u16*)a0 = a0;` | 1 | `move.w a0,(a0)` | 3088 | `move_w(a0, *(u16*)a0);` |
| w | An, (An)+ | `*(u16*)(a0++) = a0;` | 1 | `move.w a0,(a0)+` | 30C8 | `move_w(a0, *(u16*)(a0++));` |
| w | An, (d16,An) | `*(u16*)(a0 + 1) = a0;` | 1 | `move.w a0,1(a0)` | 3148 0001 | `move_w(a0, *(u16*)(a0 + 1));` |
| w | An, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) = a0;` | 1 | `move.w a0,1(a0,d0.w)` | 3188 0001 | `move_w(a0, *(u16*)(a0 + d0w + 1));` |
| w | An, (xxx).l | `*(u16*)0x00010001 = a0;` | 1 | `move.w a0,$00010001` | 33C8 0001 0001 | `move_w(a0, *(u16*)0x00010001);` |
| w | An, (xxx).l | `*(u16*)abs_l(0xFFFF8800) = a0;` | 1 | `move.w a0,$FFFF8800` | 33C8 FFFF 8800 | `move_w(a0, *(u16*)abs_l(0xFFFF8800));` |
| w | An, (xxx).w | `*(u16*)1 = a0;` | 1 | `move.w a0,$00000001` | 31C8 0001 | `move_w(a0, *(u16*)1);` |
| w | An, -(An) | `*(u16*)(--a0) = a0;` | 1 | `move.w a0,-(a0)` | 3108 | `move_w(a0, *(u16*)(--a0));` |
| w | An, Dn | `move_w(a0, d0w);` | 2 | `move.w a0,d0` | 3008 | — |
| w | Dn, (An) | `*(u16*)a0 = d0;` | 1 | `move.w d0,(a0)` | 3080 | `move_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) = d0;` | 1 | `move.w d0,(a0)+` | 30C0 | `move_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) = d0;` | 1 | `move.w d0,1(a0)` | 3140 0001 | `move_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) = d0;` | 1 | `move.w d0,1(a0,d0.w)` | 3180 0001 | `move_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 = d0;` | 1 | `move.w d0,$00010001` | 33C0 0001 0001 | `move_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) = d0;` | 1 | `move.w d0,$FFFF8800` | 33C0 FFFF 8800 | `move_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 = d0;` | 1 | `move.w d0,$00000001` | 31C0 0001 | `move_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) = d0;` | 1 | `move.w d0,-(a0)` | 3100 | `move_w(d0w, *(u16*)(--a0));` |
| w | Dn, -(An) | `push(d0w);` | 1 | `move.w d0,-(sp)` | 3F00 | `move_w(d0w, *(u16*)(--sp));` |
| w | Dn, Dn | `d0 = d0w;` | 1 | `move.w d0,d0` | 3000 | `move_w(d0w, d0w);` |
| l | #imm, (An) | `*(u32*)a0 = 0x00010001l;` | 1 | `move.l #$00010001,(a0)` | 20BC 0001 0001 | `move_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) = 0x00010001l;` | 1 | `move.l #$00010001,(a0)+` | 20FC 0001 0001 | `move_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) = 0x00010001l;` | 1 | `move.l #$00010001,1(a0)` | 217C 0001 0001 0001 | `move_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) = 0x00010001l;` | 1 | `move.l #$00010001,1(a0,d0.w)` | 21BC 0001 0001 0001 | `move_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 = 0x00010001l;` | 1 | `move.l #$00010001,$00010001` | 23FC 0001 0001 0001 0001 | `move_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) = 0xFFFF8800l;` | 1 | `move.l #$FFFF8800,$FFFF8800` | 23FC FFFF 8800 FFFF 8800 | `move_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 = 0x00010001l;` | 1 | `move.l #$00010001,$00000001` | 21FC 0001 0001 0001 | `move_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) = 0x00010001l;` | 1 | `move.l #$00010001,-(a0)` | 213C 0001 0001 | `move_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0 = 0x00010001l;` | 1 | `move.l #$00010001,d0` | 203C 0001 0001 | `move_l(0x00010001, d0l);` |
| l | (An)+, (An) | `move_l(*(u32*)(a0++), *(u32*)a0);` | 2 | `move.l (a0)+,(a0)` | 2098 | — |
| l | (An)+, (An) | `pop(*(u32*)a0);` | 1 | `move.l (sp)+,(a0)` | 209F | `move_l(*(u32*)(sp++), *(u32*)a0);` |
| l | (An)+, (An)+ | `move_l(*(u32*)(a0++), *(u32*)(a0++));` | 2 | `move.l (a0)+,(a0)+` | 20D8 | — |
| l | (An)+, (An)+ | `pop(*(u32*)(a0++));` | 1 | `move.l (sp)+,(a0)+` | 20DF | `move_l(*(u32*)(sp++), *(u32*)(a0++));` |
| l | (An)+, (d16,An) | `move_l(*(u32*)(a0++), *(u32*)(a0 + 1));` | 2 | `move.l (a0)+,1(a0)` | 2158 0001 | — |
| l | (An)+, (d16,An) | `pop(*(u32*)(a0 + 1));` | 1 | `move.l (sp)+,1(a0)` | 215F 0001 | `move_l(*(u32*)(sp++), *(u32*)(a0 + 1));` |
| l | (An)+, (d8,An,Xn) | `move_l(*(u32*)(a0++), *(u32*)(a0 + d0w + 1));` | 2 | `move.l (a0)+,1(a0,d0.w)` | 2198 0001 | — |
| l | (An)+, (d8,An,Xn) | `pop(*(u32*)(a0 + d0w + 1));` | 1 | `move.l (sp)+,1(a0,d0.w)` | 219F 0001 | `move_l(*(u32*)(sp++), *(u32*)(a0 + d0w + 1));` |
| l | (An)+, (xxx).l | `move_l(*(u32*)(a0++), *(u32*)0x00010001);` | 2 | `move.l (a0)+,$00010001` | 23D8 0001 0001 | — |
| l | (An)+, (xxx).l | `move_l(*(u32*)(a0++), *(u32*)abs_l(0xFFFF8800));` | 2 | `move.l (a0)+,$FFFF8800` | 23D8 FFFF 8800 | — |
| l | (An)+, (xxx).l | `pop(*(u32*)0x00010001);` | 1 | `move.l (sp)+,$00010001` | 23DF 0001 0001 | `move_l(*(u32*)(sp++), *(u32*)0x00010001);` |
| l | (An)+, (xxx).l | `pop(*(u32*)abs_l(0xFFFF8800));` | 1 | `move.l (sp)+,$FFFF8800` | 23DF FFFF 8800 | `move_l(*(u32*)(sp++), *(u32*)abs_l(0xFFFF8800));` |
| l | (An)+, (xxx).w | `move_l(*(u32*)(a0++), *(u32*)1);` | 2 | `move.l (a0)+,$00000001` | 21D8 0001 | — |
| l | (An)+, (xxx).w | `pop(*(u32*)1);` | 1 | `move.l (sp)+,$00000001` | 21DF 0001 | `move_l(*(u32*)(sp++), *(u32*)1);` |
| l | (An)+, -(An) | `move_l(*(u32*)(a0++), *(u32*)(--a0));` | 2 | `move.l (a0)+,-(a0)` | 2118 | — |
| l | (An)+, -(An) | `pop(*(u32*)(--a0));` | 1 | `move.l (sp)+,-(a0)` | 211F | `move_l(*(u32*)(sp++), *(u32*)(--a0));` |
| l | (An)+, -(An) | `push(*(u32*)(a0++));` | 1 | `move.l (a0)+,-(sp)` | 2F18 | `move_l(*(u32*)(a0++), *(u32*)(--sp));` |
| l | (An)+, Dn | `d0 = *(u32*)(a0++);` | 1 | `move.l (a0)+,d0` | 2018 | `move_l(*(u32*)(a0++), d0l);` |
| l | (An)+, Dn | `pop(d0l);` | 1 | `move.l (sp)+,d0` | 201F | `move_l(*(u32*)(sp++), d0l);` |
| l | (An), (An) | `move_l(*(u32*)a0, *(u32*)a0);` | 2 | `move.l (a0),(a0)` | 2090 | — |
| l | (An), (An)+ | `move_l(*(u32*)a0, *(u32*)(a0++));` | 2 | `move.l (a0),(a0)+` | 20D0 | — |
| l | (An), (d16,An) | `move_l(*(u32*)a0, *(u32*)(a0 + 1));` | 2 | `move.l (a0),1(a0)` | 2150 0001 | — |
| l | (An), (d8,An,Xn) | `move_l(*(u32*)a0, *(u32*)(a0 + d0w + 1));` | 2 | `move.l (a0),1(a0,d0.w)` | 2190 0001 | — |
| l | (An), (xxx).l | `move_l(*(u32*)a0, *(u32*)0x00010001);` | 2 | `move.l (a0),$00010001` | 23D0 0001 0001 | — |
| l | (An), (xxx).l | `move_l(*(u32*)a0, *(u32*)abs_l(0xFFFF8800));` | 2 | `move.l (a0),$FFFF8800` | 23D0 FFFF 8800 | — |
| l | (An), (xxx).w | `move_l(*(u32*)a0, *(u32*)1);` | 2 | `move.l (a0),$00000001` | 21D0 0001 | — |
| l | (An), -(An) | `move_l(*(u32*)a0, *(u32*)(--a0));` | 2 | `move.l (a0),-(a0)` | 2110 | — |
| l | (An), -(An) | `push(*(u32*)a0);` | 1 | `move.l (a0),-(sp)` | 2F10 | `move_l(*(u32*)a0, *(u32*)(--sp));` |
| l | (An), Dn | `d0 = *(u32*)a0;` | 1 | `move.l (a0),d0` | 2010 | `move_l(*(u32*)a0, d0l);` |
| l | (d16,An), (An) | `move_l(*(u32*)(a0 + 1), *(u32*)a0);` | 2 | `move.l 1(a0),(a0)` | 20A8 0001 | — |
| l | (d16,An), (An)+ | `move_l(*(u32*)(a0 + 1), *(u32*)(a0++));` | 2 | `move.l 1(a0),(a0)+` | 20E8 0001 | — |
| l | (d16,An), (d16,An) | `move_l(*(u32*)(a0 + 1), *(u32*)(a0 + 1));` | 2 | `move.l 1(a0),1(a0)` | 2168 0001 0001 | — |
| l | (d16,An), (d8,An,Xn) | `move_l(*(u32*)(a0 + 1), *(u32*)(a0 + d0w + 1));` | 2 | `move.l 1(a0),1(a0,d0.w)` | 21A8 0001 0001 | — |
| l | (d16,An), (xxx).l | `move_l(*(u32*)(a0 + 1), *(u32*)0x00010001);` | 2 | `move.l 1(a0),$00010001` | 23E8 0001 0001 0001 | — |
| l | (d16,An), (xxx).l | `move_l(*(u32*)(a0 + 0), *(u32*)abs_l(0));` | 2 | `move.l 0(a0),$00000000` | 23E8 0000 0000 0000 | — |
| l | (d16,An), (xxx).w | `move_l(*(u32*)(a0 + 1), *(u32*)1);` | 2 | `move.l 1(a0),$00000001` | 21E8 0001 0001 | — |
| l | (d16,An), -(An) | `move_l(*(u32*)(a0 + 1), *(u32*)(--a0));` | 2 | `move.l 1(a0),-(a0)` | 2128 0001 | — |
| l | (d16,An), -(An) | `push(*(u32*)(a0 + 1));` | 1 | `move.l 1(a0),-(sp)` | 2F28 0001 | `move_l(*(u32*)(a0 + 1), *(u32*)(--sp));` |
| l | (d16,An), Dn | `d0 = *(u32*)(a0 + 1);` | 1 | `move.l 1(a0),d0` | 2028 0001 | `move_l(*(u32*)(a0 + 1), d0l);` |
| l | (d16,PC), (An) | `move_l(*(u32*)(pc + 0x00010003), *(u32*)a0);` | 2 | `move.l $00010003(pc),(a0)` | 20BA 0001 | — |
| l | (d16,PC), (An)+ | `move_l(*(u32*)(pc + 0x00010003), *(u32*)(a0++));` | 2 | `move.l $00010003(pc),(a0)+` | 20FA 0001 | — |
| l | (d16,PC), (d16,An) | `move_l(*(u32*)(pc + 0x00010003), *(u32*)(a0 + 1));` | 2 | `move.l $00010003(pc),1(a0)` | 217A 0001 0001 | — |
| l | (d16,PC), (d8,An,Xn) | `move_l(*(u32*)(pc + 0x00010003), *(u32*)(a0 + d0w + 1));` | 2 | `move.l $00010003(pc),1(a0,d0.w)` | 21BA 0001 0001 | — |
| l | (d16,PC), (xxx).l | `move_l(*(u32*)(pc + 0x00010003), *(u32*)0x00010001);` | 2 | `move.l $00010003(pc),$00010001` | 23FA 0001 0001 0001 | — |
| l | (d16,PC), (xxx).l | `move_l(*(u32*)(pc + 0x00010002), *(u32*)abs_l(0));` | 2 | `move.l $00010002(pc),$00000000` | 23FA 0000 0000 0000 | — |
| l | (d16,PC), (xxx).w | `move_l(*(u32*)(pc + 0x00010003), *(u32*)1);` | 2 | `move.l $00010003(pc),$00000001` | 21FA 0001 0001 | — |
| l | (d16,PC), -(An) | `move_l(*(u32*)(pc + 0x00010003), *(u32*)(--a0));` | 2 | `move.l $00010003(pc),-(a0)` | 213A 0001 | — |
| l | (d16,PC), -(An) | `push(*(u32*)(pc + 0x00010003));` | 1 | `move.l $00010003(pc),-(sp)` | 2F3A 0001 | `move_l(*(u32*)(pc + 0x00010003), *(u32*)(--sp));` |
| l | (d16,PC), Dn | `d0 = *(u32*)(pc + 0x00010003);` | 1 | `move.l $00010003(pc),d0` | 203A 0001 | `move_l(*(u32*)(pc + 0x00010003), d0l);` |
| l | (d8,An,Xn), (An) | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)a0);` | 2 | `move.l 1(a0,d0.w),(a0)` | 20B0 0001 | — |
| l | (d8,An,Xn), (An)+ | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)(a0++));` | 2 | `move.l 1(a0,d0.w),(a0)+` | 20F0 0001 | — |
| l | (d8,An,Xn), (d16,An) | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)(a0 + 1));` | 2 | `move.l 1(a0,d0.w),1(a0)` | 2170 0001 0001 | — |
| l | (d8,An,Xn), (d8,An,Xn) | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)(a0 + d0w + 1));` | 2 | `move.l 1(a0,d0.w),1(a0,d0.w)` | 21B0 0001 0001 | — |
| l | (d8,An,Xn), (xxx).l | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)0x00010001);` | 2 | `move.l 1(a0,d0.w),$00010001` | 23F0 0001 0001 0001 | — |
| l | (d8,An,Xn), (xxx).l | `move_l(*(u32*)(a0 + d0w), *(u32*)abs_l(0));` | 2 | `move.l 0(a0,d0.w),$00000000` | 23F0 0000 0000 0000 | — |
| l | (d8,An,Xn), (xxx).w | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)1);` | 2 | `move.l 1(a0,d0.w),$00000001` | 21F0 0001 0001 | — |
| l | (d8,An,Xn), -(An) | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)(--a0));` | 2 | `move.l 1(a0,d0.w),-(a0)` | 2130 0001 | — |
| l | (d8,An,Xn), -(An) | `push(*(u32*)(a0 + d0w + 1));` | 1 | `move.l 1(a0,d0.w),-(sp)` | 2F30 0001 | `move_l(*(u32*)(a0 + d0w + 1), *(u32*)(--sp));` |
| l | (d8,An,Xn), Dn | `d0 = *(u32*)(a0 + d0w + 1);` | 1 | `move.l 1(a0,d0.w),d0` | 2030 0001 | `move_l(*(u32*)(a0 + d0w + 1), d0l);` |
| l | (d8,PC,Xn), (An) | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)a0);` | 2 | `move.l $00010003(pc,d0.w),(a0)` | 20BB 0001 | — |
| l | (d8,PC,Xn), (An)+ | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)(a0++));` | 2 | `move.l $00010003(pc,d0.w),(a0)+` | 20FB 0001 | — |
| l | (d8,PC,Xn), (d16,An) | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)(a0 + 1));` | 2 | `move.l $00010003(pc,d0.w),1(a0)` | 217B 0001 0001 | — |
| l | (d8,PC,Xn), (d8,An,Xn) | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)(a0 + d0w + 1));` | 2 | `move.l $00010003(pc,d0.w),1(a0,d0.w)` | 21BB 0001 0001 | — |
| l | (d8,PC,Xn), (xxx).l | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)0x00010001);` | 2 | `move.l $00010003(pc,d0.w),$00010001` | 23FB 0001 0001 0001 | — |
| l | (d8,PC,Xn), (xxx).l | `move_l(*(u32*)(pc + d0w + 0x00010002), *(u32*)abs_l(0));` | 2 | `move.l $00010002(pc,d0.w),$00000000` | 23FB 0000 0000 0000 | — |
| l | (d8,PC,Xn), (xxx).w | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)1);` | 2 | `move.l $00010003(pc,d0.w),$00000001` | 21FB 0001 0001 | — |
| l | (d8,PC,Xn), -(An) | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)(--a0));` | 2 | `move.l $00010003(pc,d0.w),-(a0)` | 213B 0001 | — |
| l | (d8,PC,Xn), -(An) | `push(*(u32*)(pc + d0w + 0x00010003));` | 1 | `move.l $00010003(pc,d0.w),-(sp)` | 2F3B 0001 | `move_l(*(u32*)(pc + d0w + 0x00010003), *(u32*)(--sp));` |
| l | (d8,PC,Xn), Dn | `d0 = *(u32*)(pc + d0w + 0x00010003);` | 1 | `move.l $00010003(pc,d0.w),d0` | 203B 0001 | `move_l(*(u32*)(pc + d0w + 0x00010003), d0l);` |
| l | (xxx).l, (An) | `move_l(*(u32*)0x00010001, *(u32*)a0);` | 2 | `move.l $00010001,(a0)` | 20B9 0001 0001 | — |
| l | (xxx).l, (An) | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)a0);` | 2 | `move.l $FFFF8800,(a0)` | 20B9 FFFF 8800 | — |
| l | (xxx).l, (An)+ | `move_l(*(u32*)0x00010001, *(u32*)(a0++));` | 2 | `move.l $00010001,(a0)+` | 20F9 0001 0001 | — |
| l | (xxx).l, (An)+ | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)(a0++));` | 2 | `move.l $FFFF8800,(a0)+` | 20F9 FFFF 8800 | — |
| l | (xxx).l, (d16,An) | `move_l(*(u32*)0x00010001, *(u32*)(a0 + 1));` | 2 | `move.l $00010001,1(a0)` | 2179 0001 0001 0001 | — |
| l | (xxx).l, (d16,An) | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)(a0 - 1));` | 2 | `move.l $FFFF8800,-1(a0)` | 2179 FFFF 8800 FFFF | — |
| l | (xxx).l, (d8,An,Xn) | `move_l(*(u32*)0x00010001, *(u32*)(a0 + d0w + 1));` | 2 | `move.l $00010001,1(a0,d0.w)` | 21B9 0001 0001 0001 | — |
| l | (xxx).l, (d8,An,Xn) | `move_l(*(u32*)abs_l(0), *(u32*)(a0 + d0w));` | 2 | `move.l $00000000,0(a0,d0.w)` | 21B9 0000 0000 0000 | — |
| l | (xxx).l, (xxx).l | `move_l(*(u32*)0x00010001, *(u32*)0x00010001);` | 2 | `move.l $00010001,$00010001` | 23F9 0001 0001 0001 0001 | — |
| l | (xxx).l, (xxx).l | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)abs_l(0xFFFF8800));` | 2 | `move.l $FFFF8800,$FFFF8800` | 23F9 FFFF 8800 FFFF 8800 | — |
| l | (xxx).l, (xxx).w | `move_l(*(u32*)0x00010001, *(u32*)1);` | 2 | `move.l $00010001,$00000001` | 21F9 0001 0001 0001 | — |
| l | (xxx).l, (xxx).w | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)0xFFFFFFFF);` | 2 | `move.l $FFFF8800,$00FFFFFF` | 21F9 FFFF 8800 FFFF | — |
| l | (xxx).l, -(An) | `move_l(*(u32*)0x00010001, *(u32*)(--a0));` | 2 | `move.l $00010001,-(a0)` | 2139 0001 0001 | — |
| l | (xxx).l, -(An) | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)(--a0));` | 2 | `move.l $FFFF8800,-(a0)` | 2139 FFFF 8800 | — |
| l | (xxx).l, -(An) | `push(*(u32*)0x00010001);` | 1 | `move.l $00010001,-(sp)` | 2F39 0001 0001 | `move_l(*(u32*)0x00010001, *(u32*)(--sp));` |
| l | (xxx).l, -(An) | `push(*(u32*)abs_l(0xFFFF8800));` | 1 | `move.l $FFFF8800,-(sp)` | 2F39 FFFF 8800 | `move_l(*(u32*)abs_l(0xFFFF8800), *(u32*)(--sp));` |
| l | (xxx).l, Dn | `d0 = *(u32*)0x00010001;` | 1 | `move.l $00010001,d0` | 2039 0001 0001 | `move_l(*(u32*)0x00010001, d0l);` |
| l | (xxx).l, Dn | `d0 = *(u32*)abs_l(0xFFFF8800);` | 1 | `move.l $FFFF8800,d0` | 2039 FFFF 8800 | `move_l(*(u32*)abs_l(0xFFFF8800), d0l);` |
| l | (xxx).w, (An) | `move_l(*(u32*)1, *(u32*)a0);` | 2 | `move.l $00000001,(a0)` | 20B8 0001 | — |
| l | (xxx).w, (An)+ | `move_l(*(u32*)1, *(u32*)(a0++));` | 2 | `move.l $00000001,(a0)+` | 20F8 0001 | — |
| l | (xxx).w, (d16,An) | `move_l(*(u32*)1, *(u32*)(a0 + 1));` | 2 | `move.l $00000001,1(a0)` | 2178 0001 0001 | — |
| l | (xxx).w, (d8,An,Xn) | `move_l(*(u32*)1, *(u32*)(a0 + d0w + 1));` | 2 | `move.l $00000001,1(a0,d0.w)` | 21B8 0001 0001 | — |
| l | (xxx).w, (xxx).l | `move_l(*(u32*)1, *(u32*)0x00010001);` | 2 | `move.l $00000001,$00010001` | 23F8 0001 0001 0001 | — |
| l | (xxx).w, (xxx).l | `move_l(*(u32*)0, *(u32*)abs_l(0));` | 2 | `move.l $00000000,$00000000` | 23F8 0000 0000 0000 | — |
| l | (xxx).w, (xxx).w | `move_l(*(u32*)1, *(u32*)1);` | 2 | `move.l $00000001,$00000001` | 21F8 0001 0001 | — |
| l | (xxx).w, -(An) | `move_l(*(u32*)1, *(u32*)(--a0));` | 2 | `move.l $00000001,-(a0)` | 2138 0001 | — |
| l | (xxx).w, -(An) | `push(*(u32*)1);` | 1 | `move.l $00000001,-(sp)` | 2F38 0001 | `move_l(*(u32*)1, *(u32*)(--sp));` |
| l | (xxx).w, Dn | `d0 = *(u32*)1;` | 1 | `move.l $00000001,d0` | 2038 0001 | `move_l(*(u32*)1, d0l);` |
| l | -(An), (An) | `move_l(*(u32*)(--a0), *(u32*)a0);` | 2 | `move.l -(a0),(a0)` | 20A0 | — |
| l | -(An), (An)+ | `move_l(*(u32*)(--a0), *(u32*)(a0++));` | 2 | `move.l -(a0),(a0)+` | 20E0 | — |
| l | -(An), (d16,An) | `move_l(*(u32*)(--a0), *(u32*)(a0 + 1));` | 2 | `move.l -(a0),1(a0)` | 2160 0001 | — |
| l | -(An), (d8,An,Xn) | `move_l(*(u32*)(--a0), *(u32*)(a0 + d0w + 1));` | 2 | `move.l -(a0),1(a0,d0.w)` | 21A0 0001 | — |
| l | -(An), (xxx).l | `move_l(*(u32*)(--a0), *(u32*)0x00010001);` | 2 | `move.l -(a0),$00010001` | 23E0 0001 0001 | — |
| l | -(An), (xxx).l | `move_l(*(u32*)(--a0), *(u32*)abs_l(0xFFFF8800));` | 2 | `move.l -(a0),$FFFF8800` | 23E0 FFFF 8800 | — |
| l | -(An), (xxx).w | `move_l(*(u32*)(--a0), *(u32*)1);` | 2 | `move.l -(a0),$00000001` | 21E0 0001 | — |
| l | -(An), -(An) | `move_l(*(u32*)(--a0), *(u32*)(--a0));` | 2 | `move.l -(a0),-(a0)` | 2120 | — |
| l | -(An), -(An) | `push(*(u32*)(--a0));` | 1 | `move.l -(a0),-(sp)` | 2F20 | `move_l(*(u32*)(--a0), *(u32*)(--sp));` |
| l | -(An), Dn | `d0 = *(u32*)(--a0);` | 1 | `move.l -(a0),d0` | 2020 | `move_l(*(u32*)(--a0), d0l);` |
| l | An, (An) | `*(u32*)a0 = a0;` | 1 | `move.l a0,(a0)` | 2088 | `move_l(a0, *(u32*)a0);` |
| l | An, (An)+ | `*(u32*)(a0++) = a0;` | 1 | `move.l a0,(a0)+` | 20C8 | `move_l(a0, *(u32*)(a0++));` |
| l | An, (d16,An) | `*(u32*)(a0 + 1) = a0;` | 1 | `move.l a0,1(a0)` | 2148 0001 | `move_l(a0, *(u32*)(a0 + 1));` |
| l | An, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) = a0;` | 1 | `move.l a0,1(a0,d0.w)` | 2188 0001 | `move_l(a0, *(u32*)(a0 + d0w + 1));` |
| l | An, (xxx).l | `*(u32*)0x00010001 = a0;` | 1 | `move.l a0,$00010001` | 23C8 0001 0001 | `move_l(a0, *(u32*)0x00010001);` |
| l | An, (xxx).l | `*(u32*)abs_l(0xFFFF8800) = a0;` | 1 | `move.l a0,$FFFF8800` | 23C8 FFFF 8800 | `move_l(a0, *(u32*)abs_l(0xFFFF8800));` |
| l | An, (xxx).w | `*(u32*)1 = a0;` | 1 | `move.l a0,$00000001` | 21C8 0001 | `move_l(a0, *(u32*)1);` |
| l | An, -(An) | `*(u32*)(--a0) = a0;` | 1 | `move.l a0,-(a0)` | 2108 | `move_l(a0, *(u32*)(--a0));` |
| l | An, -(An) | `push(a0);` | 1 | `move.l a0,-(sp)` | 2F08 | `move_l(a0, *(u32*)(--sp));` |
| l | An, Dn | `d0 = a0;` | 1 | `move.l a0,d0` | 2008 | `move_l(a0, d0l);` |
| l | Dn, (An) | `*(u32*)a0 = d0;` | 1 | `move.l d0,(a0)` | 2080 | `move_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) = d0;` | 1 | `move.l d0,(a0)+` | 20C0 | `move_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) = d0;` | 1 | `move.l d0,1(a0)` | 2140 0001 | `move_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) = d0;` | 1 | `move.l d0,1(a0,d0.w)` | 2180 0001 | `move_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 = d0;` | 1 | `move.l d0,$00010001` | 23C0 0001 0001 | `move_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) = d0;` | 1 | `move.l d0,$FFFF8800` | 23C0 FFFF 8800 | `move_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 = d0;` | 1 | `move.l d0,$00000001` | 21C0 0001 | `move_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) = d0;` | 1 | `move.l d0,-(a0)` | 2100 | `move_l(d0l, *(u32*)(--a0));` |
| l | Dn, -(An) | `push(d0l);` | 1 | `move.l d0,-(sp)` | 2F00 | `move_l(d0l, *(u32*)(--sp));` |
| l | Dn, Dn | `d0 = d0l;` | 1 | `move.l d0,d0` | 2000 | `move_l(d0l, d0l);` |

### Movea — 26 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, An | `a0 = 1w;` | 1 | `movea.w #$0001,a0` | 307C 0001 | `movea_w(1, a0);` |
| w | (An)+, An | `movea_w(*(u16*)(a0++), a0);` | 2 | `movea.w (a0)+,a0` | 3058 | — |
| w | (An), An | `movea_w(*(u16*)a0, a0);` | 2 | `movea.w (a0),a0` | 3050 | — |
| w | (d16,An), An | `movea_w(*(u16*)(a0 + 1), a0);` | 2 | `movea.w 1(a0),a0` | 3068 0001 | — |
| w | (d16,PC), An | `movea_w(*(u16*)(pc + 0x00010003), a0);` | 2 | `movea.w $00010003(pc),a0` | 307A 0001 | — |
| w | (d8,An,Xn), An | `movea_w(*(u16*)(a0 + d0w + 1), a0);` | 2 | `movea.w 1(a0,d0.w),a0` | 3070 0001 | — |
| w | (d8,PC,Xn), An | `movea_w(*(u16*)(pc + d0w + 0x00010003), a0);` | 2 | `movea.w $00010003(pc,d0.w),a0` | 307B 0001 | — |
| w | (xxx).l, An | `movea_w(*(u16*)0x00010001, a0);` | 2 | `movea.w $00010001,a0` | 3079 0001 0001 | — |
| w | (xxx).l, An | `movea_w(*(u16*)abs_l(0xFFFF8800), a0);` | 2 | `movea.w $FFFF8800,a0` | 3079 FFFF 8800 | — |
| w | (xxx).w, An | `movea_w(*(u16*)1, a0);` | 2 | `movea.w $00000001,a0` | 3078 0001 | — |
| w | -(An), An | `movea_w(*(u16*)(--a0), a0);` | 2 | `movea.w -(a0),a0` | 3060 | — |
| w | An, An | `movea_w(a0, a0);` | 2 | `movea.w a0,a0` | 3048 | — |
| w | Dn, An | `movea_w(d0w, a0);` | 2 | `movea.w d0,a0` | 3040 | — |
| l | #imm, An | `a0 = 0x00010001;` | 1 | `movea.l #$00010001,a0` | 207C 0001 0001 | `movea_l(0x00010001, a0);` |
| l | (An)+, An | `a0 = *(u32*)(a0++);` | 1 | `movea.l (a0)+,a0` | 2058 | `movea_l(*(u32*)(a0++), a0);` |
| l | (An), An | `a0 = *(u32*)a0;` | 1 | `movea.l (a0),a0` | 2050 | `movea_l(*(u32*)a0, a0);` |
| l | (d16,An), An | `a0 = *(u32*)(a0 + 1);` | 1 | `movea.l 1(a0),a0` | 2068 0001 | `movea_l(*(u32*)(a0 + 1), a0);` |
| l | (d16,PC), An | `a0 = *(u32*)(pc + 0x00010003);` | 1 | `movea.l $00010003(pc),a0` | 207A 0001 | `movea_l(*(u32*)(pc + 0x00010003), a0);` |
| l | (d8,An,Xn), An | `a0 = *(u32*)(a0 + d0w + 1);` | 1 | `movea.l 1(a0,d0.w),a0` | 2070 0001 | `movea_l(*(u32*)(a0 + d0w + 1), a0);` |
| l | (d8,PC,Xn), An | `a0 = *(u32*)(pc + d0w + 0x00010003);` | 1 | `movea.l $00010003(pc,d0.w),a0` | 207B 0001 | `movea_l(*(u32*)(pc + d0w + 0x00010003), a0);` |
| l | (xxx).l, An | `a0 = *(u32*)0x00010001;` | 1 | `movea.l $00010001,a0` | 2079 0001 0001 | `movea_l(*(u32*)0x00010001, a0);` |
| l | (xxx).l, An | `a0 = *(u32*)abs_l(0xFFFF8800);` | 1 | `movea.l $FFFF8800,a0` | 2079 FFFF 8800 | `movea_l(*(u32*)abs_l(0xFFFF8800), a0);` |
| l | (xxx).w, An | `a0 = *(u32*)1;` | 1 | `movea.l $00000001,a0` | 2078 0001 | `movea_l(*(u32*)1, a0);` |
| l | -(An), An | `a0 = *(u32*)(--a0);` | 1 | `movea.l -(a0),a0` | 2060 | `movea_l(*(u32*)(--a0), a0);` |
| l | An, An | `movea_l(a0, a0);` | 2 | `movea.l a0,a0` | 2048 | — |
| l | Dn, An | `a0 = d0l;` | 1 | `movea.l d0,a0` | 2040 | `movea_l(d0l, a0);` |

### Moveq — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | #imm, Dn | `d0 = 0;` | 1 | `moveq #$00,d0` | 7000 | `moveq(0, d0l);` |

### Movem — 32 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | (An) | `movem_w_from(1, *(u16*)a0);` | 2 | `movem.w d0,(a0)` | 4890 0001 | — |
| w | (An) | `movem_w_to(1, *(u16*)a0);` | 2 | `movem.w (a0),d0` | 4C90 0001 | — |
| w | (An)+ | `movem_w_to(1, *(u16*)(a0++));` | 2 | `movem.w (a0)+,d0` | 4C98 0001 | — |
| w | (d16,An) | `movem_w_from(1, *(u16*)(a0 + 1));` | 2 | `movem.w d0,1(a0)` | 48A8 0001 0001 | — |
| w | (d16,An) | `movem_w_to(1, *(u16*)(a0 + 1));` | 2 | `movem.w 1(a0),d0` | 4CA8 0001 0001 | — |
| w | (d16,PC) | `movem_w_to(1, *(u16*)(pc + 0x00010005));` | 2 | `movem.w $00010005(pc),d0` | 4CBA 0001 0001 | — |
| w | (d8,An,Xn) | `movem_w_from(1, *(u16*)(a0 + d0w + 1));` | 2 | `movem.w d0,1(a0,d0.w)` | 48B0 0001 0001 | — |
| w | (d8,An,Xn) | `movem_w_to(1, *(u16*)(a0 + d0w + 1));` | 2 | `movem.w 1(a0,d0.w),d0` | 4CB0 0001 0001 | — |
| w | (d8,PC,Xn) | `movem_w_to(1, *(u16*)(pc + d0w + 0x00010005));` | 2 | `movem.w $00010005(pc,d0.w),d0` | 4CBB 0001 0001 | — |
| w | (xxx).l | `movem_w_from(1, *(u16*)0x00010001);` | 2 | `movem.w d0,$00010001` | 48B9 0001 0001 0001 | — |
| w | (xxx).l | `movem_w_from(0, *(u16*)abs_l(0));` | 2 | `movem.w ,$00000000` | 48B9 0000 0000 0000 | — |
| w | (xxx).l | `movem_w_to(1, *(u16*)0x00010001);` | 2 | `movem.w $00010001,d0` | 4CB9 0001 0001 0001 | — |
| w | (xxx).l | `movem_w_to(0, *(u16*)abs_l(0));` | 2 | `movem.w $00000000,` | 4CB9 0000 0000 0000 | — |
| w | (xxx).w | `movem_w_from(1, *(u16*)1);` | 2 | `movem.w d0,$00000001` | 48B8 0001 0001 | — |
| w | (xxx).w | `movem_w_to(1, *(u16*)1);` | 2 | `movem.w $00000001,d0` | 4CB8 0001 0001 | — |
| w | -(An) | `movem_w_from(0x8000, *(u16*)(--a0));` | 2 | `movem.w a7,-(a0)` | 48A0 0001 | — |
| l | (An) | `movem_l_from(1, *(u32*)a0);` | 2 | `movem.l d0,(a0)` | 48D0 0001 | — |
| l | (An) | `movem_l_to(1, *(u32*)a0);` | 2 | `movem.l (a0),d0` | 4CD0 0001 | — |
| l | (An)+ | `movem_l_to(1, *(u32*)(a0++));` | 2 | `movem.l (a0)+,d0` | 4CD8 0001 | — |
| l | (d16,An) | `movem_l_from(1, *(u32*)(a0 + 1));` | 2 | `movem.l d0,1(a0)` | 48E8 0001 0001 | — |
| l | (d16,An) | `movem_l_to(1, *(u32*)(a0 + 1));` | 2 | `movem.l 1(a0),d0` | 4CE8 0001 0001 | — |
| l | (d16,PC) | `movem_l_to(1, *(u32*)(pc + 0x00010005));` | 2 | `movem.l $00010005(pc),d0` | 4CFA 0001 0001 | — |
| l | (d8,An,Xn) | `movem_l_from(1, *(u32*)(a0 + d0w + 1));` | 2 | `movem.l d0,1(a0,d0.w)` | 48F0 0001 0001 | — |
| l | (d8,An,Xn) | `movem_l_to(1, *(u32*)(a0 + d0w + 1));` | 2 | `movem.l 1(a0,d0.w),d0` | 4CF0 0001 0001 | — |
| l | (d8,PC,Xn) | `movem_l_to(1, *(u32*)(pc + d0w + 0x00010005));` | 2 | `movem.l $00010005(pc,d0.w),d0` | 4CFB 0001 0001 | — |
| l | (xxx).l | `movem_l_from(1, *(u32*)0x00010001);` | 2 | `movem.l d0,$00010001` | 48F9 0001 0001 0001 | — |
| l | (xxx).l | `movem_l_from(0, *(u32*)abs_l(0));` | 2 | `movem.l ,$00000000` | 48F9 0000 0000 0000 | — |
| l | (xxx).l | `movem_l_to(1, *(u32*)0x00010001);` | 2 | `movem.l $00010001,d0` | 4CF9 0001 0001 0001 | — |
| l | (xxx).l | `movem_l_to(0, *(u32*)abs_l(0));` | 2 | `movem.l $00000000,` | 4CF9 0000 0000 0000 | — |
| l | (xxx).w | `movem_l_from(1, *(u32*)1);` | 2 | `movem.l d0,$00000001` | 48F8 0001 0001 | — |
| l | (xxx).w | `movem_l_to(1, *(u32*)1);` | 2 | `movem.l $00000001,d0` | 4CF8 0001 0001 | — |
| l | -(An) | `movem_l_from(0x8000, *(u32*)(--a0));` | 2 | `movem.l a7,-(a0)` | 48E0 0001 | — |

### Movep — 4 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | (d16,An), Dn | `movep_w(*(u16*)(a0 + 1), d0w);` | 2 | `movep.w 1(a0),d0` | 0108 0001 | — |
| w | Dn, (d16,An) | `movep_w(d0w, *(u16*)(a0 + 1));` | 2 | `movep.w d0,1(a0)` | 0188 0001 | — |
| l | (d16,An), Dn | `movep_l(*(u32*)(a0 + 1), d0l);` | 2 | `movep.l 1(a0),d0` | 0148 0001 | — |
| l | Dn, (d16,An) | `movep_l(d0l, *(u32*)(a0 + 1));` | 2 | `movep.l d0,1(a0)` | 01C8 0001 | — |

### Lea — 8 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | (An), An | `lea(a0, a0);` | 2 | `lea (a0),a0` | 41D0 | — |
| — | (d16,An), An | `lea(a0 + 1, a0);` | 2 | `lea 1(a0),a0` | 41E8 0001 | — |
| — | (d16,PC), An | `lea(pc + 0x00010003, a0);` | 2 | `lea $00010003(pc),a0` | 41FA 0001 | — |
| — | (d8,An,Xn), An | `lea(a0 + d0w + 1, a0);` | 2 | `lea 1(a0,d0.w),a0` | 41F0 0001 | — |
| — | (d8,PC,Xn), An | `lea(pc + d0w + 0x00010003, a0);` | 2 | `lea $00010003(pc,d0.w),a0` | 41FB 0001 | — |
| — | (xxx).l, An | `lea(0x00010001, a0);` | 2 | `lea $00010001,a0` | 41F9 0001 0001 | — |
| — | (xxx).l, An | `lea(abs_l(0xFFFF8800), a0);` | 2 | `lea $FFFF8800,a0` | 41F9 FFFF 8800 | — |
| — | (xxx).w, An | `lea(1, a0);` | 2 | `lea $00000001,a0` | 41F8 0001 | — |

### Pea — 8 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | (An) | `pea(a0);` | 2 | `pea (a0)` | 4850 | — |
| — | (d16,An) | `pea(a0 + 1);` | 2 | `pea 1(a0)` | 4868 0001 | — |
| — | (d16,PC) | `pea(pc + 0x00010003);` | 2 | `pea $00010003(pc)` | 487A 0001 | — |
| — | (d8,An,Xn) | `pea(a0 + d0w + 1);` | 2 | `pea 1(a0,d0.w)` | 4870 0001 | — |
| — | (d8,PC,Xn) | `pea(pc + d0w + 0x00010003);` | 2 | `pea $00010003(pc,d0.w)` | 487B 0001 | — |
| — | (xxx).l | `pea(0x00010001);` | 2 | `pea $00010001` | 4879 0001 0001 | — |
| — | (xxx).l | `pea(abs_l(0xFFFF8800));` | 2 | `pea $FFFF8800` | 4879 FFFF 8800 | — |
| — | (xxx).w | `pea(1);` | 2 | `pea $00000001` | 4878 0001 | — |

### Exg — 3 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| l | An, An | `exg(a0, a0);` | 2 | `exg.l a0,a0` | C148 | — |
| l | Dn, An | `exg(d0l, a0);` | 2 | `exg.l d0,a0` | C188 | — |
| l | Dn, Dn | `exg(d0l, d0l);` | 2 | `exg.l d0,d0` | C140 | — |

### Swap — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | Dn | `swap(d0l);` | 2 | `swap d0` | 4840 | — |

### Link — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | An | `enter_frame(a0, 1);` | 2 | `link a0,#1` | 4E50 0001 | — |

### Unlk — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | An | `leave_frame(a0);` | 2 | `unlk a0` | 4E58 | — |

### MoveFromSr — 9 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | SR, (An) | `move_from_sr(*(u16*)a0);` | 2 | `move.w sr,(a0)` | 40D0 | — |
| w | SR, (An)+ | `move_from_sr(*(u16*)(a0++));` | 2 | `move.w sr,(a0)+` | 40D8 | — |
| w | SR, (d16,An) | `move_from_sr(*(u16*)(a0 + 1));` | 2 | `move.w sr,1(a0)` | 40E8 0001 | — |
| w | SR, (d8,An,Xn) | `move_from_sr(*(u16*)(a0 + d0w + 1));` | 2 | `move.w sr,1(a0,d0.w)` | 40F0 0001 | — |
| w | SR, (xxx).l | `move_from_sr(*(u16*)0x00010001);` | 2 | `move.w sr,$00010001` | 40F9 0001 0001 | — |
| w | SR, (xxx).l | `move_from_sr(*(u16*)abs_l(0xFFFF8800));` | 2 | `move.w sr,$FFFF8800` | 40F9 FFFF 8800 | — |
| w | SR, (xxx).w | `move_from_sr(*(u16*)1);` | 2 | `move.w sr,$00000001` | 40F8 0001 | — |
| w | SR, -(An) | `move_from_sr(*(u16*)(--a0));` | 2 | `move.w sr,-(a0)` | 40E0 | — |
| w | SR, Dn | `move_from_sr(d0w);` | 2 | `move.w sr,d0` | 40C0 | — |

### MoveToSr — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, SR | `move_to_sr(1);` | 2 | `move.w #$0001,sr` | 46FC 0001 | — |
| w | (An)+, SR | `move_to_sr(*(u16*)(a0++));` | 2 | `move.w (a0)+,sr` | 46D8 | — |
| w | (An), SR | `move_to_sr(*(u16*)a0);` | 2 | `move.w (a0),sr` | 46D0 | — |
| w | (d16,An), SR | `move_to_sr(*(u16*)(a0 + 1));` | 2 | `move.w 1(a0),sr` | 46E8 0001 | — |
| w | (d16,PC), SR | `move_to_sr(*(u16*)(pc + 0x00010003));` | 2 | `move.w $00010003(pc),sr` | 46FA 0001 | — |
| w | (d8,An,Xn), SR | `move_to_sr(*(u16*)(a0 + d0w + 1));` | 2 | `move.w 1(a0,d0.w),sr` | 46F0 0001 | — |
| w | (d8,PC,Xn), SR | `move_to_sr(*(u16*)(pc + d0w + 0x00010003));` | 2 | `move.w $00010003(pc,d0.w),sr` | 46FB 0001 | — |
| w | (xxx).l, SR | `move_to_sr(*(u16*)0x00010001);` | 2 | `move.w $00010001,sr` | 46F9 0001 0001 | — |
| w | (xxx).l, SR | `move_to_sr(*(u16*)abs_l(0xFFFF8800));` | 2 | `move.w $FFFF8800,sr` | 46F9 FFFF 8800 | — |
| w | (xxx).w, SR | `move_to_sr(*(u16*)1);` | 2 | `move.w $00000001,sr` | 46F8 0001 | — |
| w | -(An), SR | `move_to_sr(*(u16*)(--a0));` | 2 | `move.w -(a0),sr` | 46E0 | — |
| w | Dn, SR | `move_to_sr(d0w);` | 2 | `move.w d0,sr` | 46C0 | — |

### MoveToCcr — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, CCR | `move_to_ccr(1);` | 2 | `move.w #$0001,ccr` | 44FC 0001 | — |
| w | (An)+, CCR | `move_to_ccr(*(u16*)(a0++));` | 2 | `move.w (a0)+,ccr` | 44D8 | — |
| w | (An), CCR | `move_to_ccr(*(u16*)a0);` | 2 | `move.w (a0),ccr` | 44D0 | — |
| w | (d16,An), CCR | `move_to_ccr(*(u16*)(a0 + 1));` | 2 | `move.w 1(a0),ccr` | 44E8 0001 | — |
| w | (d16,PC), CCR | `move_to_ccr(*(u16*)(pc + 0x00010003));` | 2 | `move.w $00010003(pc),ccr` | 44FA 0001 | — |
| w | (d8,An,Xn), CCR | `move_to_ccr(*(u16*)(a0 + d0w + 1));` | 2 | `move.w 1(a0,d0.w),ccr` | 44F0 0001 | — |
| w | (d8,PC,Xn), CCR | `move_to_ccr(*(u16*)(pc + d0w + 0x00010003));` | 2 | `move.w $00010003(pc,d0.w),ccr` | 44FB 0001 | — |
| w | (xxx).l, CCR | `move_to_ccr(*(u16*)0x00010001);` | 2 | `move.w $00010001,ccr` | 44F9 0001 0001 | — |
| w | (xxx).l, CCR | `move_to_ccr(*(u16*)abs_l(0xFFFF8800));` | 2 | `move.w $FFFF8800,ccr` | 44F9 FFFF 8800 | — |
| w | (xxx).w, CCR | `move_to_ccr(*(u16*)1);` | 2 | `move.w $00000001,ccr` | 44F8 0001 | — |
| w | -(An), CCR | `move_to_ccr(*(u16*)(--a0));` | 2 | `move.w -(a0),ccr` | 44E0 | — |
| w | Dn, CCR | `move_to_ccr(d0w);` | 2 | `move.w d0,ccr` | 44C0 | — |

### MoveUsp — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| l | An, USP | `move_to_usp(a0);` | 2 | `move.l a0,usp` | 4E60 | — |
| l | USP, An | `move_from_usp(a0);` | 2 | `move.l usp,a0` | 4E68 | — |

### Andi — 29 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 &= 1;` | 1 | `andi.b #$01,(a0)` | 0210 0001 | `andi_b(1, *(u8*)a0);` |
| b | #imm, (An)+ | `*(u8*)(a0++) &= 1;` | 1 | `andi.b #$01,(a0)+` | 0218 0001 | `andi_b(1, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) &= 1;` | 1 | `andi.b #$01,1(a0)` | 0228 0001 0001 | `andi_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) &= 1;` | 1 | `andi.b #$01,1(a0,d0.w)` | 0230 0001 0001 | `andi_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 &= 1;` | 1 | `andi.b #$01,$00010001` | 0239 0001 0001 0001 | `andi_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) &= 0;` | 1 | `andi.b #$00,$00000000` | 0239 0000 0000 0000 | `andi_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).w | `*(u8*)1 &= 1;` | 1 | `andi.b #$01,$00000001` | 0238 0001 0001 | `andi_b(1, *(u8*)1);` |
| b | #imm, -(An) | `*(u8*)(--a0) &= 1;` | 1 | `andi.b #$01,-(a0)` | 0220 0001 | `andi_b(1, *(u8*)(--a0));` |
| b | #imm, Dn | `d0b &= 1;` | 1 | `andi.b #$01,d0` | 0200 0001 | `andi_b(1, d0b);` |
| w | #imm, (An) | `*(u16*)a0 &= 1;` | 1 | `andi.w #$0001,(a0)` | 0250 0001 | `andi_w(1, *(u16*)a0);` |
| w | #imm, (An)+ | `*(u16*)(a0++) &= 1;` | 1 | `andi.w #$0001,(a0)+` | 0258 0001 | `andi_w(1, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) &= 1;` | 1 | `andi.w #$0001,1(a0)` | 0268 0001 0001 | `andi_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) &= 1;` | 1 | `andi.w #$0001,1(a0,d0.w)` | 0270 0001 0001 | `andi_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 &= 1;` | 1 | `andi.w #$0001,$00010001` | 0279 0001 0001 0001 | `andi_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) &= 0;` | 1 | `andi.w #$0000,$00000000` | 0279 0000 0000 0000 | `andi_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).w | `*(u16*)1 &= 1;` | 1 | `andi.w #$0001,$00000001` | 0278 0001 0001 | `andi_w(1, *(u16*)1);` |
| w | #imm, -(An) | `*(u16*)(--a0) &= 1;` | 1 | `andi.w #$0001,-(a0)` | 0260 0001 | `andi_w(1, *(u16*)(--a0));` |
| w | #imm, CCR | `andi_w(1, ccr);` | 2 | `andi.w #$0001,ccr` | 023C 0001 | — |
| w | #imm, Dn | `d0w &= 1;` | 1 | `andi.w #$0001,d0` | 0240 0001 | `andi_w(1, d0w);` |
| w | #imm, SR | `andi_w(1, sr);` | 2 | `andi.w #$0001,sr` | 027C 0001 | — |
| l | #imm, (An) | `*(u32*)a0 &= 0x00010001;` | 1 | `andi.l #$00010001,(a0)` | 0290 0001 0001 | `andi_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) &= 0x00010001;` | 1 | `andi.l #$00010001,(a0)+` | 0298 0001 0001 | `andi_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) &= 0x00010001;` | 1 | `andi.l #$00010001,1(a0)` | 02A8 0001 0001 0001 | `andi_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) &= 0x00010001;` | 1 | `andi.l #$00010001,1(a0,d0.w)` | 02B0 0001 0001 0001 | `andi_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 &= 0x00010001;` | 1 | `andi.l #$00010001,$00010001` | 02B9 0001 0001 0001 0001 | `andi_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) &= 0xFFFF8800;` | 1 | `andi.l #$FFFF8800,$FFFF8800` | 02B9 FFFF 8800 FFFF 8800 | `andi_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 &= 0x00010001;` | 1 | `andi.l #$00010001,$00000001` | 02B8 0001 0001 0001 | `andi_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) &= 0x00010001;` | 1 | `andi.l #$00010001,-(a0)` | 02A0 0001 0001 | `andi_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0l &= 0x00010001;` | 1 | `andi.l #$00010001,d0` | 0280 0001 0001 | `andi_l(0x00010001, d0l);` |

### Ori — 31 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 \|= 1;` | 1 | `ori.b #$01,(a0)` | 0010 0001 | `ori_b(1, *(u8*)a0);` |
| b | #imm, (An)+ | `*(u8*)(a0++) \|= 1;` | 1 | `ori.b #$01,(a0)+` | 0018 0001 | `ori_b(1, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) \|= 1;` | 1 | `ori.b #$01,1(a0)` | 0028 0001 0001 | `ori_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) \|= 1;` | 1 | `ori.b #$01,1(a0,d0.w)` | 0030 0001 0001 | `ori_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 \|= 1;` | 1 | `ori.b #$01,$00010001` | 0039 0001 0001 0001 | `ori_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) \|= 0;` | 1 | `ori.b #$00,$00000000` | 0039 0000 0000 0000 | `ori_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).w | `*(u8*)1 \|= 1;` | 1 | `ori.b #$01,$00000001` | 0038 0001 0001 | `ori_b(1, *(u8*)1);` |
| b | #imm, -(An) | `*(u8*)(--a0) \|= 1;` | 1 | `ori.b #$01,-(a0)` | 0020 0001 | `ori_b(1, *(u8*)(--a0));` |
| b | #imm, Dn | `d0b \|= 1;` | 1 | `ori.b #$01,d0` | 0000 0001 | `ori_b(1, d0b);` |
| w | #imm, (An) | `*(u16*)a0 \|= 1;` | 1 | `ori.w #$0001,(a0)` | 0050 0001 | `ori_w(1, *(u16*)a0);` |
| w | #imm, (An)+ | `*(u16*)(a0++) \|= 1;` | 1 | `ori.w #$0001,(a0)+` | 0058 0001 | `ori_w(1, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) \|= 1;` | 1 | `ori.w #$0001,1(a0)` | 0068 0001 0001 | `ori_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) \|= 1;` | 1 | `ori.w #$0001,1(a0,d0.w)` | 0070 0001 0001 | `ori_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 \|= 1;` | 1 | `ori.w #$0001,$00010001` | 0079 0001 0001 0001 | `ori_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) \|= 0;` | 1 | `ori.w #$0000,$00000000` | 0079 0000 0000 0000 | `ori_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).w | `*(u16*)1 \|= 1;` | 1 | `ori.w #$0001,$00000001` | 0078 0001 0001 | `ori_w(1, *(u16*)1);` |
| w | #imm, -(An) | `*(u16*)(--a0) \|= 1;` | 1 | `ori.w #$0001,-(a0)` | 0060 0001 | `ori_w(1, *(u16*)(--a0));` |
| w | #imm, CCR | `ori_w(9, ccr);` | 2 | `ori.w #$0009,ccr` | 003C 0009 | — |
| w | #imm, CCR | `sr.c = 1;` | 1 | `ori.w #$0001,ccr` | 003C 0001 | `ori_w(1, ccr);` |
| w | #imm, CCR | `sr.n = 1;` | 1 | `ori.w #$0008,ccr` | 003C 0008 | `ori_w(8, ccr);` |
| w | #imm, Dn | `d0w \|= 1;` | 1 | `ori.w #$0001,d0` | 0040 0001 | `ori_w(1, d0w);` |
| w | #imm, SR | `ori_w(1, sr);` | 2 | `ori.w #$0001,sr` | 007C 0001 | — |
| l | #imm, (An) | `*(u32*)a0 \|= 0x00010001;` | 1 | `ori.l #$00010001,(a0)` | 0090 0001 0001 | `ori_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) \|= 0x00010001;` | 1 | `ori.l #$00010001,(a0)+` | 0098 0001 0001 | `ori_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) \|= 0x00010001;` | 1 | `ori.l #$00010001,1(a0)` | 00A8 0001 0001 0001 | `ori_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) \|= 0x00010001;` | 1 | `ori.l #$00010001,1(a0,d0.w)` | 00B0 0001 0001 0001 | `ori_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 \|= 0x00010001;` | 1 | `ori.l #$00010001,$00010001` | 00B9 0001 0001 0001 0001 | `ori_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) \|= 0xFFFF8800;` | 1 | `ori.l #$FFFF8800,$FFFF8800` | 00B9 FFFF 8800 FFFF 8800 | `ori_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 \|= 0x00010001;` | 1 | `ori.l #$00010001,$00000001` | 00B8 0001 0001 0001 | `ori_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) \|= 0x00010001;` | 1 | `ori.l #$00010001,-(a0)` | 00A0 0001 0001 | `ori_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0l \|= 0x00010001;` | 1 | `ori.l #$00010001,d0` | 0080 0001 0001 | `ori_l(0x00010001, d0l);` |

### Eori — 29 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 ^= 1;` | 1 | `eori.b #$01,(a0)` | 0A10 0001 | `eori_b(1, *(u8*)a0);` |
| b | #imm, (An)+ | `*(u8*)(a0++) ^= 1;` | 1 | `eori.b #$01,(a0)+` | 0A18 0001 | `eori_b(1, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) ^= 1;` | 1 | `eori.b #$01,1(a0)` | 0A28 0001 0001 | `eori_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) ^= 1;` | 1 | `eori.b #$01,1(a0,d0.w)` | 0A30 0001 0001 | `eori_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 ^= 1;` | 1 | `eori.b #$01,$00010001` | 0A39 0001 0001 0001 | `eori_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) ^= 0;` | 1 | `eori.b #$00,$00000000` | 0A39 0000 0000 0000 | `eori_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).w | `*(u8*)1 ^= 1;` | 1 | `eori.b #$01,$00000001` | 0A38 0001 0001 | `eori_b(1, *(u8*)1);` |
| b | #imm, -(An) | `*(u8*)(--a0) ^= 1;` | 1 | `eori.b #$01,-(a0)` | 0A20 0001 | `eori_b(1, *(u8*)(--a0));` |
| b | #imm, Dn | `d0b ^= 1;` | 1 | `eori.b #$01,d0` | 0A00 0001 | `eori_b(1, d0b);` |
| w | #imm, (An) | `*(u16*)a0 ^= 1;` | 1 | `eori.w #$0001,(a0)` | 0A50 0001 | `eori_w(1, *(u16*)a0);` |
| w | #imm, (An)+ | `*(u16*)(a0++) ^= 1;` | 1 | `eori.w #$0001,(a0)+` | 0A58 0001 | `eori_w(1, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) ^= 1;` | 1 | `eori.w #$0001,1(a0)` | 0A68 0001 0001 | `eori_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) ^= 1;` | 1 | `eori.w #$0001,1(a0,d0.w)` | 0A70 0001 0001 | `eori_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 ^= 1;` | 1 | `eori.w #$0001,$00010001` | 0A79 0001 0001 0001 | `eori_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) ^= 0;` | 1 | `eori.w #$0000,$00000000` | 0A79 0000 0000 0000 | `eori_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).w | `*(u16*)1 ^= 1;` | 1 | `eori.w #$0001,$00000001` | 0A78 0001 0001 | `eori_w(1, *(u16*)1);` |
| w | #imm, -(An) | `*(u16*)(--a0) ^= 1;` | 1 | `eori.w #$0001,-(a0)` | 0A60 0001 | `eori_w(1, *(u16*)(--a0));` |
| w | #imm, CCR | `eori_w(1, ccr);` | 2 | `eori.w #$0001,ccr` | 0A3C 0001 | — |
| w | #imm, Dn | `d0w ^= 1;` | 1 | `eori.w #$0001,d0` | 0A40 0001 | `eori_w(1, d0w);` |
| w | #imm, SR | `eori_w(1, sr);` | 2 | `eori.w #$0001,sr` | 0A7C 0001 | — |
| l | #imm, (An) | `*(u32*)a0 ^= 0x00010001;` | 1 | `eori.l #$00010001,(a0)` | 0A90 0001 0001 | `eori_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) ^= 0x00010001;` | 1 | `eori.l #$00010001,(a0)+` | 0A98 0001 0001 | `eori_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) ^= 0x00010001;` | 1 | `eori.l #$00010001,1(a0)` | 0AA8 0001 0001 0001 | `eori_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) ^= 0x00010001;` | 1 | `eori.l #$00010001,1(a0,d0.w)` | 0AB0 0001 0001 0001 | `eori_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 ^= 0x00010001;` | 1 | `eori.l #$00010001,$00010001` | 0AB9 0001 0001 0001 0001 | `eori_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) ^= 0xFFFF8800;` | 1 | `eori.l #$FFFF8800,$FFFF8800` | 0AB9 FFFF 8800 FFFF 8800 | `eori_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 ^= 0x00010001;` | 1 | `eori.l #$00010001,$00000001` | 0AB8 0001 0001 0001 | `eori_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) ^= 0x00010001;` | 1 | `eori.l #$00010001,-(a0)` | 0AA0 0001 0001 | `eori_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0l ^= 0x00010001;` | 1 | `eori.l #$00010001,d0` | 0A80 0001 0001 | `eori_l(0x00010001, d0l);` |

### Add — 62 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `add_b(1, d0b);` | 2 | `add.b #$01,d0` | D03C 0001 | — |
| b | (An)+, Dn | `d0 += *(u8*)(a0++);` | 1 | `add.b (a0)+,d0` | D018 | `add_b(*(u8*)(a0++), d0b);` |
| b | (An), Dn | `d0 += *(u8*)a0;` | 1 | `add.b (a0),d0` | D010 | `add_b(*(u8*)a0, d0b);` |
| b | (d16,An), Dn | `d0 += *(u8*)(a0 + 1);` | 1 | `add.b 1(a0),d0` | D028 0001 | `add_b(*(u8*)(a0 + 1), d0b);` |
| b | (d16,PC), Dn | `d0 += *(u8*)(pc + 0x00010003);` | 1 | `add.b $00010003(pc),d0` | D03A 0001 | `add_b(*(u8*)(pc + 0x00010003), d0b);` |
| b | (d8,An,Xn), Dn | `d0 += *(u8*)(a0 + d0w + 1);` | 1 | `add.b 1(a0,d0.w),d0` | D030 0001 | `add_b(*(u8*)(a0 + d0w + 1), d0b);` |
| b | (d8,PC,Xn), Dn | `d0 += *(u8*)(pc + d0w + 0x00010003);` | 1 | `add.b $00010003(pc,d0.w),d0` | D03B 0001 | `add_b(*(u8*)(pc + d0w + 0x00010003), d0b);` |
| b | (xxx).l, Dn | `d0 += *(u8*)0x00010001;` | 1 | `add.b $00010001,d0` | D039 0001 0001 | `add_b(*(u8*)0x00010001, d0b);` |
| b | (xxx).l, Dn | `d0 += *(u8*)abs_l(0xFFFF8800);` | 1 | `add.b $FFFF8800,d0` | D039 FFFF 8800 | `add_b(*(u8*)abs_l(0xFFFF8800), d0b);` |
| b | (xxx).w, Dn | `d0 += *(u8*)1;` | 1 | `add.b $00000001,d0` | D038 0001 | `add_b(*(u8*)1, d0b);` |
| b | -(An), Dn | `d0 += *(u8*)(--a0);` | 1 | `add.b -(a0),d0` | D020 | `add_b(*(u8*)(--a0), d0b);` |
| b | Dn, (An) | `*(u8*)a0 += d0;` | 1 | `add.b d0,(a0)` | D110 | `add_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) += d0;` | 1 | `add.b d0,(a0)+` | D118 | `add_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) += d0;` | 1 | `add.b d0,1(a0)` | D128 0001 | `add_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) += d0;` | 1 | `add.b d0,1(a0,d0.w)` | D130 0001 | `add_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 += d0;` | 1 | `add.b d0,$00010001` | D139 0001 0001 | `add_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) += d0;` | 1 | `add.b d0,$FFFF8800` | D139 FFFF 8800 | `add_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 += d0;` | 1 | `add.b d0,$00000001` | D138 0001 | `add_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) += d0;` | 1 | `add.b d0,-(a0)` | D120 | `add_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 += d0b;` | 1 | `add.b d0,d0` | D000 | `add_b(d0b, d0b);` |
| w | #imm, Dn | `add_w(1, d0w);` | 2 | `add.w #$0001,d0` | D07C 0001 | — |
| w | (An)+, Dn | `d0 += *(u16*)(a0++);` | 1 | `add.w (a0)+,d0` | D058 | `add_w(*(u16*)(a0++), d0w);` |
| w | (An), Dn | `d0 += *(u16*)a0;` | 1 | `add.w (a0),d0` | D050 | `add_w(*(u16*)a0, d0w);` |
| w | (d16,An), Dn | `d0 += *(u16*)(a0 + 1);` | 1 | `add.w 1(a0),d0` | D068 0001 | `add_w(*(u16*)(a0 + 1), d0w);` |
| w | (d16,PC), Dn | `d0 += *(u16*)(pc + 0x00010003);` | 1 | `add.w $00010003(pc),d0` | D07A 0001 | `add_w(*(u16*)(pc + 0x00010003), d0w);` |
| w | (d8,An,Xn), Dn | `d0 += *(u16*)(a0 + d0w + 1);` | 1 | `add.w 1(a0,d0.w),d0` | D070 0001 | `add_w(*(u16*)(a0 + d0w + 1), d0w);` |
| w | (d8,PC,Xn), Dn | `d0 += *(u16*)(pc + d0w + 0x00010003);` | 1 | `add.w $00010003(pc,d0.w),d0` | D07B 0001 | `add_w(*(u16*)(pc + d0w + 0x00010003), d0w);` |
| w | (xxx).l, Dn | `d0 += *(u16*)0x00010001;` | 1 | `add.w $00010001,d0` | D079 0001 0001 | `add_w(*(u16*)0x00010001, d0w);` |
| w | (xxx).l, Dn | `d0 += *(u16*)abs_l(0xFFFF8800);` | 1 | `add.w $FFFF8800,d0` | D079 FFFF 8800 | `add_w(*(u16*)abs_l(0xFFFF8800), d0w);` |
| w | (xxx).w, Dn | `d0 += *(u16*)1;` | 1 | `add.w $00000001,d0` | D078 0001 | `add_w(*(u16*)1, d0w);` |
| w | -(An), Dn | `d0 += *(u16*)(--a0);` | 1 | `add.w -(a0),d0` | D060 | `add_w(*(u16*)(--a0), d0w);` |
| w | An, Dn | `add_w(a0, d0w);` | 2 | `add.w a0,d0` | D048 | — |
| w | Dn, (An) | `*(u16*)a0 += d0;` | 1 | `add.w d0,(a0)` | D150 | `add_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) += d0;` | 1 | `add.w d0,(a0)+` | D158 | `add_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) += d0;` | 1 | `add.w d0,1(a0)` | D168 0001 | `add_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) += d0;` | 1 | `add.w d0,1(a0,d0.w)` | D170 0001 | `add_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 += d0;` | 1 | `add.w d0,$00010001` | D179 0001 0001 | `add_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) += d0;` | 1 | `add.w d0,$FFFF8800` | D179 FFFF 8800 | `add_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 += d0;` | 1 | `add.w d0,$00000001` | D178 0001 | `add_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) += d0;` | 1 | `add.w d0,-(a0)` | D160 | `add_w(d0w, *(u16*)(--a0));` |
| w | Dn, Dn | `d0 += d0w;` | 1 | `add.w d0,d0` | D040 | `add_w(d0w, d0w);` |
| l | #imm, Dn | `add_l(0x00010001, d0l);` | 2 | `add.l #$00010001,d0` | D0BC 0001 0001 | — |
| l | (An)+, Dn | `d0 += *(u32*)(a0++);` | 1 | `add.l (a0)+,d0` | D098 | `add_l(*(u32*)(a0++), d0l);` |
| l | (An), Dn | `d0 += *(u32*)a0;` | 1 | `add.l (a0),d0` | D090 | `add_l(*(u32*)a0, d0l);` |
| l | (d16,An), Dn | `d0 += *(u32*)(a0 + 1);` | 1 | `add.l 1(a0),d0` | D0A8 0001 | `add_l(*(u32*)(a0 + 1), d0l);` |
| l | (d16,PC), Dn | `d0 += *(u32*)(pc + 0x00010003);` | 1 | `add.l $00010003(pc),d0` | D0BA 0001 | `add_l(*(u32*)(pc + 0x00010003), d0l);` |
| l | (d8,An,Xn), Dn | `d0 += *(u32*)(a0 + d0w + 1);` | 1 | `add.l 1(a0,d0.w),d0` | D0B0 0001 | `add_l(*(u32*)(a0 + d0w + 1), d0l);` |
| l | (d8,PC,Xn), Dn | `d0 += *(u32*)(pc + d0w + 0x00010003);` | 1 | `add.l $00010003(pc,d0.w),d0` | D0BB 0001 | `add_l(*(u32*)(pc + d0w + 0x00010003), d0l);` |
| l | (xxx).l, Dn | `d0 += *(u32*)0x00010001;` | 1 | `add.l $00010001,d0` | D0B9 0001 0001 | `add_l(*(u32*)0x00010001, d0l);` |
| l | (xxx).l, Dn | `d0 += *(u32*)abs_l(0xFFFF8800);` | 1 | `add.l $FFFF8800,d0` | D0B9 FFFF 8800 | `add_l(*(u32*)abs_l(0xFFFF8800), d0l);` |
| l | (xxx).w, Dn | `d0 += *(u32*)1;` | 1 | `add.l $00000001,d0` | D0B8 0001 | `add_l(*(u32*)1, d0l);` |
| l | -(An), Dn | `d0 += *(u32*)(--a0);` | 1 | `add.l -(a0),d0` | D0A0 | `add_l(*(u32*)(--a0), d0l);` |
| l | An, Dn | `add_l(a0, d0l);` | 2 | `add.l a0,d0` | D088 | — |
| l | Dn, (An) | `*(u32*)a0 += d0;` | 1 | `add.l d0,(a0)` | D190 | `add_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) += d0;` | 1 | `add.l d0,(a0)+` | D198 | `add_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) += d0;` | 1 | `add.l d0,1(a0)` | D1A8 0001 | `add_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) += d0;` | 1 | `add.l d0,1(a0,d0.w)` | D1B0 0001 | `add_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 += d0;` | 1 | `add.l d0,$00010001` | D1B9 0001 0001 | `add_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) += d0;` | 1 | `add.l d0,$FFFF8800` | D1B9 FFFF 8800 | `add_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 += d0;` | 1 | `add.l d0,$00000001` | D1B8 0001 | `add_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) += d0;` | 1 | `add.l d0,-(a0)` | D1A0 | `add_l(d0l, *(u32*)(--a0));` |
| l | Dn, Dn | `d0 += d0l;` | 1 | `add.l d0,d0` | D080 | `add_l(d0l, d0l);` |

### Adda — 26 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, An | `adda_w(1, a0);` | 2 | `adda.w #$0001,a0` | D0FC 0001 | — |
| w | (An)+, An | `adda_w(*(u16*)(a0++), a0);` | 2 | `adda.w (a0)+,a0` | D0D8 | — |
| w | (An), An | `adda_w(*(u16*)a0, a0);` | 2 | `adda.w (a0),a0` | D0D0 | — |
| w | (d16,An), An | `adda_w(*(u16*)(a0 + 1), a0);` | 2 | `adda.w 1(a0),a0` | D0E8 0001 | — |
| w | (d16,PC), An | `adda_w(*(u16*)(pc + 0x00010003), a0);` | 2 | `adda.w $00010003(pc),a0` | D0FA 0001 | — |
| w | (d8,An,Xn), An | `adda_w(*(u16*)(a0 + d0w + 1), a0);` | 2 | `adda.w 1(a0,d0.w),a0` | D0F0 0001 | — |
| w | (d8,PC,Xn), An | `adda_w(*(u16*)(pc + d0w + 0x00010003), a0);` | 2 | `adda.w $00010003(pc,d0.w),a0` | D0FB 0001 | — |
| w | (xxx).l, An | `adda_w(*(u16*)0x00010001, a0);` | 2 | `adda.w $00010001,a0` | D0F9 0001 0001 | — |
| w | (xxx).l, An | `adda_w(*(u16*)abs_l(0xFFFF8800), a0);` | 2 | `adda.w $FFFF8800,a0` | D0F9 FFFF 8800 | — |
| w | (xxx).w, An | `adda_w(*(u16*)1, a0);` | 2 | `adda.w $00000001,a0` | D0F8 0001 | — |
| w | -(An), An | `adda_w(*(u16*)(--a0), a0);` | 2 | `adda.w -(a0),a0` | D0E0 | — |
| w | An, An | `adda_w(a0, a0);` | 2 | `adda.w a0,a0` | D0C8 | — |
| w | Dn, An | `adda_w(d0w, a0);` | 2 | `adda.w d0,a0` | D0C0 | — |
| l | #imm, An | `adda_l(0x00010001, a0);` | 2 | `adda.l #$00010001,a0` | D1FC 0001 0001 | — |
| l | (An)+, An | `a0 += *(u32*)(a0++);` | 1 | `adda.l (a0)+,a0` | D1D8 | `adda_l(*(u32*)(a0++), a0);` |
| l | (An), An | `a0 += *(u32*)a0;` | 1 | `adda.l (a0),a0` | D1D0 | `adda_l(*(u32*)a0, a0);` |
| l | (d16,An), An | `a0 += *(u32*)(a0 + 1);` | 1 | `adda.l 1(a0),a0` | D1E8 0001 | `adda_l(*(u32*)(a0 + 1), a0);` |
| l | (d16,PC), An | `a0 += *(u32*)(pc + 0x00010003);` | 1 | `adda.l $00010003(pc),a0` | D1FA 0001 | `adda_l(*(u32*)(pc + 0x00010003), a0);` |
| l | (d8,An,Xn), An | `a0 += *(u32*)(a0 + d0w + 1);` | 1 | `adda.l 1(a0,d0.w),a0` | D1F0 0001 | `adda_l(*(u32*)(a0 + d0w + 1), a0);` |
| l | (d8,PC,Xn), An | `a0 += *(u32*)(pc + d0w + 0x00010003);` | 1 | `adda.l $00010003(pc,d0.w),a0` | D1FB 0001 | `adda_l(*(u32*)(pc + d0w + 0x00010003), a0);` |
| l | (xxx).l, An | `a0 += *(u32*)0x00010001;` | 1 | `adda.l $00010001,a0` | D1F9 0001 0001 | `adda_l(*(u32*)0x00010001, a0);` |
| l | (xxx).l, An | `a0 += *(u32*)abs_l(0xFFFF8800);` | 1 | `adda.l $FFFF8800,a0` | D1F9 FFFF 8800 | `adda_l(*(u32*)abs_l(0xFFFF8800), a0);` |
| l | (xxx).w, An | `a0 += *(u32*)1;` | 1 | `adda.l $00000001,a0` | D1F8 0001 | `adda_l(*(u32*)1, a0);` |
| l | -(An), An | `a0 += *(u32*)(--a0);` | 1 | `adda.l -(a0),a0` | D1E0 | `adda_l(*(u32*)(--a0), a0);` |
| l | An, An | `adda_l(a0, a0);` | 2 | `adda.l a0,a0` | D1C8 | — |
| l | Dn, An | `a0 += d0l;` | 1 | `adda.l d0,a0` | D1C0 | `adda_l(d0l, a0);` |

### Addi — 43 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 += 9;` | 1 | `addi.b #$09,(a0)` | 0610 0009 | `addi_b(9, *(u8*)a0);` |
| b | #imm, (An) | `addi_b(1, *(u8*)a0);` | 2 | `addi.b #$01,(a0)` | 0610 0001 | — |
| b | #imm, (An)+ | `*(u8*)(a0++) += 9;` | 1 | `addi.b #$09,(a0)+` | 0618 0009 | `addi_b(9, *(u8*)(a0++));` |
| b | #imm, (An)+ | `addi_b(1, *(u8*)(a0++));` | 2 | `addi.b #$01,(a0)+` | 0618 0001 | — |
| b | #imm, (d16,An) | `*(u8*)(a0 + 9) += 9;` | 1 | `addi.b #$09,9(a0)` | 0628 0009 0009 | `addi_b(9, *(u8*)(a0 + 9));` |
| b | #imm, (d16,An) | `addi_b(1, *(u8*)(a0 + 1));` | 2 | `addi.b #$01,1(a0)` | 0628 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 9) += 9;` | 1 | `addi.b #$09,9(a0,d0.w)` | 0630 0009 0009 | `addi_b(9, *(u8*)(a0 + d0w + 9));` |
| b | #imm, (d8,An,Xn) | `addi_b(1, *(u8*)(a0 + d0w + 1));` | 2 | `addi.b #$01,1(a0,d0.w)` | 0630 0001 0001 | — |
| b | #imm, (xxx).l | `*(u8*)0x00090009 += 9;` | 1 | `addi.b #$09,$00090009` | 0639 0009 0009 0009 | `addi_b(9, *(u8*)0x00090009);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) += 0;` | 1 | `addi.b #$00,$00000000` | 0639 0000 0000 0000 | `addi_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).l | `addi_b(1, *(u8*)0x00010001);` | 2 | `addi.b #$01,$00010001` | 0639 0001 0001 0001 | — |
| b | #imm, (xxx).w | `*(u8*)9 += 9;` | 1 | `addi.b #$09,$00000009` | 0638 0009 0009 | `addi_b(9, *(u8*)9);` |
| b | #imm, (xxx).w | `addi_b(1, *(u8*)1);` | 2 | `addi.b #$01,$00000001` | 0638 0001 0001 | — |
| b | #imm, -(An) | `*(u8*)(--a0) += 9;` | 1 | `addi.b #$09,-(a0)` | 0620 0009 | `addi_b(9, *(u8*)(--a0));` |
| b | #imm, -(An) | `addi_b(1, *(u8*)(--a0));` | 2 | `addi.b #$01,-(a0)` | 0620 0001 | — |
| b | #imm, Dn | `addi_b(1, d0b);` | 2 | `addi.b #$01,d0` | 0600 0001 | — |
| b | #imm, Dn | `d0b += 9;` | 1 | `addi.b #$09,d0` | 0600 0009 | `addi_b(9, d0b);` |
| w | #imm, (An) | `*(u16*)a0 += 9;` | 1 | `addi.w #$0009,(a0)` | 0650 0009 | `addi_w(9, *(u16*)a0);` |
| w | #imm, (An) | `addi_w(1, *(u16*)a0);` | 2 | `addi.w #$0001,(a0)` | 0650 0001 | — |
| w | #imm, (An)+ | `*(u16*)(a0++) += 9;` | 1 | `addi.w #$0009,(a0)+` | 0658 0009 | `addi_w(9, *(u16*)(a0++));` |
| w | #imm, (An)+ | `addi_w(1, *(u16*)(a0++));` | 2 | `addi.w #$0001,(a0)+` | 0658 0001 | — |
| w | #imm, (d16,An) | `*(u16*)(a0 + 9) += 9;` | 1 | `addi.w #$0009,9(a0)` | 0668 0009 0009 | `addi_w(9, *(u16*)(a0 + 9));` |
| w | #imm, (d16,An) | `addi_w(1, *(u16*)(a0 + 1));` | 2 | `addi.w #$0001,1(a0)` | 0668 0001 0001 | — |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 9) += 9;` | 1 | `addi.w #$0009,9(a0,d0.w)` | 0670 0009 0009 | `addi_w(9, *(u16*)(a0 + d0w + 9));` |
| w | #imm, (d8,An,Xn) | `addi_w(1, *(u16*)(a0 + d0w + 1));` | 2 | `addi.w #$0001,1(a0,d0.w)` | 0670 0001 0001 | — |
| w | #imm, (xxx).l | `*(u16*)0x00090009 += 9;` | 1 | `addi.w #$0009,$00090009` | 0679 0009 0009 0009 | `addi_w(9, *(u16*)0x00090009);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) += 0;` | 1 | `addi.w #$0000,$00000000` | 0679 0000 0000 0000 | `addi_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).l | `addi_w(1, *(u16*)0x00010001);` | 2 | `addi.w #$0001,$00010001` | 0679 0001 0001 0001 | — |
| w | #imm, (xxx).w | `*(u16*)9 += 9;` | 1 | `addi.w #$0009,$00000009` | 0678 0009 0009 | `addi_w(9, *(u16*)9);` |
| w | #imm, (xxx).w | `addi_w(1, *(u16*)1);` | 2 | `addi.w #$0001,$00000001` | 0678 0001 0001 | — |
| w | #imm, -(An) | `*(u16*)(--a0) += 9;` | 1 | `addi.w #$0009,-(a0)` | 0660 0009 | `addi_w(9, *(u16*)(--a0));` |
| w | #imm, -(An) | `addi_w(1, *(u16*)(--a0));` | 2 | `addi.w #$0001,-(a0)` | 0660 0001 | — |
| w | #imm, Dn | `addi_w(1, d0w);` | 2 | `addi.w #$0001,d0` | 0640 0001 | — |
| w | #imm, Dn | `d0w += 9;` | 1 | `addi.w #$0009,d0` | 0640 0009 | `addi_w(9, d0w);` |
| l | #imm, (An) | `*(u32*)a0 += 0x00010001;` | 1 | `addi.l #$00010001,(a0)` | 0690 0001 0001 | `addi_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) += 0x00010001;` | 1 | `addi.l #$00010001,(a0)+` | 0698 0001 0001 | `addi_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) += 0x00010001;` | 1 | `addi.l #$00010001,1(a0)` | 06A8 0001 0001 0001 | `addi_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) += 0x00010001;` | 1 | `addi.l #$00010001,1(a0,d0.w)` | 06B0 0001 0001 0001 | `addi_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 += 0x00010001;` | 1 | `addi.l #$00010001,$00010001` | 06B9 0001 0001 0001 0001 | `addi_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) += 0xFFFF8800;` | 1 | `addi.l #$FFFF8800,$FFFF8800` | 06B9 FFFF 8800 FFFF 8800 | `addi_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 += 0x00010001;` | 1 | `addi.l #$00010001,$00000001` | 06B8 0001 0001 0001 | `addi_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) += 0x00010001;` | 1 | `addi.l #$00010001,-(a0)` | 06A0 0001 0001 | `addi_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0l += 0x00010001;` | 1 | `addi.l #$00010001,d0` | 0680 0001 0001 | `addi_l(0x00010001, d0l);` |

### Addq — 57 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `(*(u8*)a0)++;` | 1 | `addq.b #1,(a0)` | 5210 | `addq_b(1, *(u8*)a0);` |
| b | #imm, (An) | `*(u8*)a0 += 8;` | 1 | `addq.b #8,(a0)` | 5010 | `addq_b(8, *(u8*)a0);` |
| b | #imm, (An)+ | `(*(u8*)(a0++))++;` | 1 | `addq.b #1,(a0)+` | 5218 | `addq_b(1, *(u8*)(a0++));` |
| b | #imm, (An)+ | `*(u8*)(a0++) += 8;` | 1 | `addq.b #8,(a0)+` | 5018 | `addq_b(8, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `(*(u8*)(a0 + 1))++;` | 1 | `addq.b #1,1(a0)` | 5228 0001 | `addq_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) += 8;` | 1 | `addq.b #8,1(a0)` | 5028 0001 | `addq_b(8, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `(*(u8*)(a0 + d0w + 1))++;` | 1 | `addq.b #1,1(a0,d0.w)` | 5230 0001 | `addq_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) += 8;` | 1 | `addq.b #8,1(a0,d0.w)` | 5030 0001 | `addq_b(8, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `(*(u8*)0x00010001)++;` | 1 | `addq.b #1,$00010001` | 5239 0001 0001 | `addq_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `(*(u8*)abs_l(0xFFFF8800))++;` | 1 | `addq.b #1,$FFFF8800` | 5239 FFFF 8800 | `addq_b(1, *(u8*)abs_l(0xFFFF8800));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 += 8;` | 1 | `addq.b #8,$00010001` | 5039 0001 0001 | `addq_b(8, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0xFFFF8800) += 8;` | 1 | `addq.b #8,$FFFF8800` | 5039 FFFF 8800 | `addq_b(8, *(u8*)abs_l(0xFFFF8800));` |
| b | #imm, (xxx).w | `(*(u8*)1)++;` | 1 | `addq.b #1,$00000001` | 5238 0001 | `addq_b(1, *(u8*)1);` |
| b | #imm, (xxx).w | `*(u8*)1 += 8;` | 1 | `addq.b #8,$00000001` | 5038 0001 | `addq_b(8, *(u8*)1);` |
| b | #imm, -(An) | `(*(u8*)(--a0))++;` | 1 | `addq.b #1,-(a0)` | 5220 | `addq_b(1, *(u8*)(--a0));` |
| b | #imm, -(An) | `*(u8*)(--a0) += 8;` | 1 | `addq.b #8,-(a0)` | 5020 | `addq_b(8, *(u8*)(--a0));` |
| b | #imm, Dn | `d0b += 8;` | 1 | `addq.b #8,d0` | 5000 | `addq_b(8, d0b);` |
| b | #imm, Dn | `d0b++;` | 1 | `addq.b #1,d0` | 5200 | `addq_b(1, d0b);` |
| w | #imm, (An) | `(*(u16*)a0)++;` | 1 | `addq.w #1,(a0)` | 5250 | `addq_w(1, *(u16*)a0);` |
| w | #imm, (An) | `*(u16*)a0 += 8;` | 1 | `addq.w #8,(a0)` | 5050 | `addq_w(8, *(u16*)a0);` |
| w | #imm, (An)+ | `(*(u16*)(a0++))++;` | 1 | `addq.w #1,(a0)+` | 5258 | `addq_w(1, *(u16*)(a0++));` |
| w | #imm, (An)+ | `*(u16*)(a0++) += 8;` | 1 | `addq.w #8,(a0)+` | 5058 | `addq_w(8, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `(*(u16*)(a0 + 1))++;` | 1 | `addq.w #1,1(a0)` | 5268 0001 | `addq_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) += 8;` | 1 | `addq.w #8,1(a0)` | 5068 0001 | `addq_w(8, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `(*(u16*)(a0 + d0w + 1))++;` | 1 | `addq.w #1,1(a0,d0.w)` | 5270 0001 | `addq_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) += 8;` | 1 | `addq.w #8,1(a0,d0.w)` | 5070 0001 | `addq_w(8, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `(*(u16*)0x00010001)++;` | 1 | `addq.w #1,$00010001` | 5279 0001 0001 | `addq_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `(*(u16*)abs_l(0xFFFF8800))++;` | 1 | `addq.w #1,$FFFF8800` | 5279 FFFF 8800 | `addq_w(1, *(u16*)abs_l(0xFFFF8800));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 += 8;` | 1 | `addq.w #8,$00010001` | 5079 0001 0001 | `addq_w(8, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0xFFFF8800) += 8;` | 1 | `addq.w #8,$FFFF8800` | 5079 FFFF 8800 | `addq_w(8, *(u16*)abs_l(0xFFFF8800));` |
| w | #imm, (xxx).w | `(*(u16*)1)++;` | 1 | `addq.w #1,$00000001` | 5278 0001 | `addq_w(1, *(u16*)1);` |
| w | #imm, (xxx).w | `*(u16*)1 += 8;` | 1 | `addq.w #8,$00000001` | 5078 0001 | `addq_w(8, *(u16*)1);` |
| w | #imm, -(An) | `(*(u16*)(--a0))++;` | 1 | `addq.w #1,-(a0)` | 5260 | `addq_w(1, *(u16*)(--a0));` |
| w | #imm, -(An) | `*(u16*)(--a0) += 8;` | 1 | `addq.w #8,-(a0)` | 5060 | `addq_w(8, *(u16*)(--a0));` |
| w | #imm, An | `addq_w(8, a0);` | 2 | `addq.w #8,a0` | 5048 | — |
| w | #imm, Dn | `d0w += 8;` | 1 | `addq.w #8,d0` | 5040 | `addq_w(8, d0w);` |
| w | #imm, Dn | `d0w++;` | 1 | `addq.w #1,d0` | 5240 | `addq_w(1, d0w);` |
| l | #imm, (An) | `(*(u32*)a0)++;` | 1 | `addq.l #1,(a0)` | 5290 | `addq_l(1, *(u32*)a0);` |
| l | #imm, (An) | `*(u32*)a0 += 8;` | 1 | `addq.l #8,(a0)` | 5090 | `addq_l(8, *(u32*)a0);` |
| l | #imm, (An)+ | `(*(u32*)(a0++))++;` | 1 | `addq.l #1,(a0)+` | 5298 | `addq_l(1, *(u32*)(a0++));` |
| l | #imm, (An)+ | `*(u32*)(a0++) += 8;` | 1 | `addq.l #8,(a0)+` | 5098 | `addq_l(8, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `(*(u32*)(a0 + 1))++;` | 1 | `addq.l #1,1(a0)` | 52A8 0001 | `addq_l(1, *(u32*)(a0 + 1));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) += 8;` | 1 | `addq.l #8,1(a0)` | 50A8 0001 | `addq_l(8, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `(*(u32*)(a0 + d0w + 1))++;` | 1 | `addq.l #1,1(a0,d0.w)` | 52B0 0001 | `addq_l(1, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) += 8;` | 1 | `addq.l #8,1(a0,d0.w)` | 50B0 0001 | `addq_l(8, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `(*(u32*)0x00010001)++;` | 1 | `addq.l #1,$00010001` | 52B9 0001 0001 | `addq_l(1, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `(*(u32*)abs_l(0xFFFF8800))++;` | 1 | `addq.l #1,$FFFF8800` | 52B9 FFFF 8800 | `addq_l(1, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 += 8;` | 1 | `addq.l #8,$00010001` | 50B9 0001 0001 | `addq_l(8, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) += 8;` | 1 | `addq.l #8,$FFFF8800` | 50B9 FFFF 8800 | `addq_l(8, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `(*(u32*)1)++;` | 1 | `addq.l #1,$00000001` | 52B8 0001 | `addq_l(1, *(u32*)1);` |
| l | #imm, (xxx).w | `*(u32*)1 += 8;` | 1 | `addq.l #8,$00000001` | 50B8 0001 | `addq_l(8, *(u32*)1);` |
| l | #imm, -(An) | `(*(u32*)(--a0))++;` | 1 | `addq.l #1,-(a0)` | 52A0 | `addq_l(1, *(u32*)(--a0));` |
| l | #imm, -(An) | `*(u32*)(--a0) += 8;` | 1 | `addq.l #8,-(a0)` | 50A0 | `addq_l(8, *(u32*)(--a0));` |
| l | #imm, An | `a0 += 8;` | 1 | `addq.l #8,a0` | 5088 | `addq_l(8, a0);` |
| l | #imm, An | `a0++;` | 1 | `addq.l #1,a0` | 5288 | `addq_l(1, a0);` |
| l | #imm, Dn | `d0l += 8;` | 1 | `addq.l #8,d0` | 5080 | `addq_l(8, d0l);` |
| l | #imm, Dn | `d0l++;` | 1 | `addq.l #1,d0` | 5280 | `addq_l(1, d0l);` |

### Addx — 6 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | -(An), -(An) | `addx_b(*(u8*)(--a0), *(u8*)(--a0));` | 2 | `addx.b -(a0),-(a0)` | D108 | — |
| b | Dn, Dn | `addx_b(d0b, d0b);` | 2 | `addx.b d0,d0` | D100 | — |
| w | -(An), -(An) | `addx_w(*(u16*)(--a0), *(u16*)(--a0));` | 2 | `addx.w -(a0),-(a0)` | D148 | — |
| w | Dn, Dn | `addx_w(d0w, d0w);` | 2 | `addx.w d0,d0` | D140 | — |
| l | -(An), -(An) | `addx_l(*(u32*)(--a0), *(u32*)(--a0));` | 2 | `addx.l -(a0),-(a0)` | D188 | — |
| l | Dn, Dn | `addx_l(d0l, d0l);` | 2 | `addx.l d0,d0` | D180 | — |

### Sub — 62 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `sub_b(1, d0b);` | 2 | `sub.b #$01,d0` | 903C 0001 | — |
| b | (An)+, Dn | `d0 -= *(u8*)(a0++);` | 1 | `sub.b (a0)+,d0` | 9018 | `sub_b(*(u8*)(a0++), d0b);` |
| b | (An), Dn | `d0 -= *(u8*)a0;` | 1 | `sub.b (a0),d0` | 9010 | `sub_b(*(u8*)a0, d0b);` |
| b | (d16,An), Dn | `d0 -= *(u8*)(a0 + 1);` | 1 | `sub.b 1(a0),d0` | 9028 0001 | `sub_b(*(u8*)(a0 + 1), d0b);` |
| b | (d16,PC), Dn | `d0 -= *(u8*)(pc + 0x00010003);` | 1 | `sub.b $00010003(pc),d0` | 903A 0001 | `sub_b(*(u8*)(pc + 0x00010003), d0b);` |
| b | (d8,An,Xn), Dn | `d0 -= *(u8*)(a0 + d0w + 1);` | 1 | `sub.b 1(a0,d0.w),d0` | 9030 0001 | `sub_b(*(u8*)(a0 + d0w + 1), d0b);` |
| b | (d8,PC,Xn), Dn | `d0 -= *(u8*)(pc + d0w + 0x00010003);` | 1 | `sub.b $00010003(pc,d0.w),d0` | 903B 0001 | `sub_b(*(u8*)(pc + d0w + 0x00010003), d0b);` |
| b | (xxx).l, Dn | `d0 -= *(u8*)0x00010001;` | 1 | `sub.b $00010001,d0` | 9039 0001 0001 | `sub_b(*(u8*)0x00010001, d0b);` |
| b | (xxx).l, Dn | `d0 -= *(u8*)abs_l(0xFFFF8800);` | 1 | `sub.b $FFFF8800,d0` | 9039 FFFF 8800 | `sub_b(*(u8*)abs_l(0xFFFF8800), d0b);` |
| b | (xxx).w, Dn | `d0 -= *(u8*)1;` | 1 | `sub.b $00000001,d0` | 9038 0001 | `sub_b(*(u8*)1, d0b);` |
| b | -(An), Dn | `d0 -= *(u8*)(--a0);` | 1 | `sub.b -(a0),d0` | 9020 | `sub_b(*(u8*)(--a0), d0b);` |
| b | Dn, (An) | `*(u8*)a0 -= d0;` | 1 | `sub.b d0,(a0)` | 9110 | `sub_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) -= d0;` | 1 | `sub.b d0,(a0)+` | 9118 | `sub_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) -= d0;` | 1 | `sub.b d0,1(a0)` | 9128 0001 | `sub_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) -= d0;` | 1 | `sub.b d0,1(a0,d0.w)` | 9130 0001 | `sub_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 -= d0;` | 1 | `sub.b d0,$00010001` | 9139 0001 0001 | `sub_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) -= d0;` | 1 | `sub.b d0,$FFFF8800` | 9139 FFFF 8800 | `sub_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 -= d0;` | 1 | `sub.b d0,$00000001` | 9138 0001 | `sub_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) -= d0;` | 1 | `sub.b d0,-(a0)` | 9120 | `sub_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 -= d0b;` | 1 | `sub.b d0,d0` | 9000 | `sub_b(d0b, d0b);` |
| w | #imm, Dn | `sub_w(1, d0w);` | 2 | `sub.w #$0001,d0` | 907C 0001 | — |
| w | (An)+, Dn | `d0 -= *(u16*)(a0++);` | 1 | `sub.w (a0)+,d0` | 9058 | `sub_w(*(u16*)(a0++), d0w);` |
| w | (An), Dn | `d0 -= *(u16*)a0;` | 1 | `sub.w (a0),d0` | 9050 | `sub_w(*(u16*)a0, d0w);` |
| w | (d16,An), Dn | `d0 -= *(u16*)(a0 + 1);` | 1 | `sub.w 1(a0),d0` | 9068 0001 | `sub_w(*(u16*)(a0 + 1), d0w);` |
| w | (d16,PC), Dn | `d0 -= *(u16*)(pc + 0x00010003);` | 1 | `sub.w $00010003(pc),d0` | 907A 0001 | `sub_w(*(u16*)(pc + 0x00010003), d0w);` |
| w | (d8,An,Xn), Dn | `d0 -= *(u16*)(a0 + d0w + 1);` | 1 | `sub.w 1(a0,d0.w),d0` | 9070 0001 | `sub_w(*(u16*)(a0 + d0w + 1), d0w);` |
| w | (d8,PC,Xn), Dn | `d0 -= *(u16*)(pc + d0w + 0x00010003);` | 1 | `sub.w $00010003(pc,d0.w),d0` | 907B 0001 | `sub_w(*(u16*)(pc + d0w + 0x00010003), d0w);` |
| w | (xxx).l, Dn | `d0 -= *(u16*)0x00010001;` | 1 | `sub.w $00010001,d0` | 9079 0001 0001 | `sub_w(*(u16*)0x00010001, d0w);` |
| w | (xxx).l, Dn | `d0 -= *(u16*)abs_l(0xFFFF8800);` | 1 | `sub.w $FFFF8800,d0` | 9079 FFFF 8800 | `sub_w(*(u16*)abs_l(0xFFFF8800), d0w);` |
| w | (xxx).w, Dn | `d0 -= *(u16*)1;` | 1 | `sub.w $00000001,d0` | 9078 0001 | `sub_w(*(u16*)1, d0w);` |
| w | -(An), Dn | `d0 -= *(u16*)(--a0);` | 1 | `sub.w -(a0),d0` | 9060 | `sub_w(*(u16*)(--a0), d0w);` |
| w | An, Dn | `sub_w(a0, d0w);` | 2 | `sub.w a0,d0` | 9048 | — |
| w | Dn, (An) | `*(u16*)a0 -= d0;` | 1 | `sub.w d0,(a0)` | 9150 | `sub_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) -= d0;` | 1 | `sub.w d0,(a0)+` | 9158 | `sub_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) -= d0;` | 1 | `sub.w d0,1(a0)` | 9168 0001 | `sub_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) -= d0;` | 1 | `sub.w d0,1(a0,d0.w)` | 9170 0001 | `sub_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 -= d0;` | 1 | `sub.w d0,$00010001` | 9179 0001 0001 | `sub_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) -= d0;` | 1 | `sub.w d0,$FFFF8800` | 9179 FFFF 8800 | `sub_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 -= d0;` | 1 | `sub.w d0,$00000001` | 9178 0001 | `sub_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) -= d0;` | 1 | `sub.w d0,-(a0)` | 9160 | `sub_w(d0w, *(u16*)(--a0));` |
| w | Dn, Dn | `d0 -= d0w;` | 1 | `sub.w d0,d0` | 9040 | `sub_w(d0w, d0w);` |
| l | #imm, Dn | `sub_l(0x00010001, d0l);` | 2 | `sub.l #$00010001,d0` | 90BC 0001 0001 | — |
| l | (An)+, Dn | `d0 -= *(u32*)(a0++);` | 1 | `sub.l (a0)+,d0` | 9098 | `sub_l(*(u32*)(a0++), d0l);` |
| l | (An), Dn | `d0 -= *(u32*)a0;` | 1 | `sub.l (a0),d0` | 9090 | `sub_l(*(u32*)a0, d0l);` |
| l | (d16,An), Dn | `d0 -= *(u32*)(a0 + 1);` | 1 | `sub.l 1(a0),d0` | 90A8 0001 | `sub_l(*(u32*)(a0 + 1), d0l);` |
| l | (d16,PC), Dn | `d0 -= *(u32*)(pc + 0x00010003);` | 1 | `sub.l $00010003(pc),d0` | 90BA 0001 | `sub_l(*(u32*)(pc + 0x00010003), d0l);` |
| l | (d8,An,Xn), Dn | `d0 -= *(u32*)(a0 + d0w + 1);` | 1 | `sub.l 1(a0,d0.w),d0` | 90B0 0001 | `sub_l(*(u32*)(a0 + d0w + 1), d0l);` |
| l | (d8,PC,Xn), Dn | `d0 -= *(u32*)(pc + d0w + 0x00010003);` | 1 | `sub.l $00010003(pc,d0.w),d0` | 90BB 0001 | `sub_l(*(u32*)(pc + d0w + 0x00010003), d0l);` |
| l | (xxx).l, Dn | `d0 -= *(u32*)0x00010001;` | 1 | `sub.l $00010001,d0` | 90B9 0001 0001 | `sub_l(*(u32*)0x00010001, d0l);` |
| l | (xxx).l, Dn | `d0 -= *(u32*)abs_l(0xFFFF8800);` | 1 | `sub.l $FFFF8800,d0` | 90B9 FFFF 8800 | `sub_l(*(u32*)abs_l(0xFFFF8800), d0l);` |
| l | (xxx).w, Dn | `d0 -= *(u32*)1;` | 1 | `sub.l $00000001,d0` | 90B8 0001 | `sub_l(*(u32*)1, d0l);` |
| l | -(An), Dn | `d0 -= *(u32*)(--a0);` | 1 | `sub.l -(a0),d0` | 90A0 | `sub_l(*(u32*)(--a0), d0l);` |
| l | An, Dn | `sub_l(a0, d0l);` | 2 | `sub.l a0,d0` | 9088 | — |
| l | Dn, (An) | `*(u32*)a0 -= d0;` | 1 | `sub.l d0,(a0)` | 9190 | `sub_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) -= d0;` | 1 | `sub.l d0,(a0)+` | 9198 | `sub_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) -= d0;` | 1 | `sub.l d0,1(a0)` | 91A8 0001 | `sub_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) -= d0;` | 1 | `sub.l d0,1(a0,d0.w)` | 91B0 0001 | `sub_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 -= d0;` | 1 | `sub.l d0,$00010001` | 91B9 0001 0001 | `sub_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) -= d0;` | 1 | `sub.l d0,$FFFF8800` | 91B9 FFFF 8800 | `sub_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 -= d0;` | 1 | `sub.l d0,$00000001` | 91B8 0001 | `sub_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) -= d0;` | 1 | `sub.l d0,-(a0)` | 91A0 | `sub_l(d0l, *(u32*)(--a0));` |
| l | Dn, Dn | `d0 -= d0l;` | 1 | `sub.l d0,d0` | 9080 | `sub_l(d0l, d0l);` |

### Suba — 26 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, An | `suba_w(1, a0);` | 2 | `suba.w #$0001,a0` | 90FC 0001 | — |
| w | (An)+, An | `suba_w(*(u16*)(a0++), a0);` | 2 | `suba.w (a0)+,a0` | 90D8 | — |
| w | (An), An | `suba_w(*(u16*)a0, a0);` | 2 | `suba.w (a0),a0` | 90D0 | — |
| w | (d16,An), An | `suba_w(*(u16*)(a0 + 1), a0);` | 2 | `suba.w 1(a0),a0` | 90E8 0001 | — |
| w | (d16,PC), An | `suba_w(*(u16*)(pc + 0x00010003), a0);` | 2 | `suba.w $00010003(pc),a0` | 90FA 0001 | — |
| w | (d8,An,Xn), An | `suba_w(*(u16*)(a0 + d0w + 1), a0);` | 2 | `suba.w 1(a0,d0.w),a0` | 90F0 0001 | — |
| w | (d8,PC,Xn), An | `suba_w(*(u16*)(pc + d0w + 0x00010003), a0);` | 2 | `suba.w $00010003(pc,d0.w),a0` | 90FB 0001 | — |
| w | (xxx).l, An | `suba_w(*(u16*)0x00010001, a0);` | 2 | `suba.w $00010001,a0` | 90F9 0001 0001 | — |
| w | (xxx).l, An | `suba_w(*(u16*)abs_l(0xFFFF8800), a0);` | 2 | `suba.w $FFFF8800,a0` | 90F9 FFFF 8800 | — |
| w | (xxx).w, An | `suba_w(*(u16*)1, a0);` | 2 | `suba.w $00000001,a0` | 90F8 0001 | — |
| w | -(An), An | `suba_w(*(u16*)(--a0), a0);` | 2 | `suba.w -(a0),a0` | 90E0 | — |
| w | An, An | `suba_w(a0, a0);` | 2 | `suba.w a0,a0` | 90C8 | — |
| w | Dn, An | `suba_w(d0w, a0);` | 2 | `suba.w d0,a0` | 90C0 | — |
| l | #imm, An | `suba_l(0x00010001, a0);` | 2 | `suba.l #$00010001,a0` | 91FC 0001 0001 | — |
| l | (An)+, An | `a0 -= *(u32*)(a0++);` | 1 | `suba.l (a0)+,a0` | 91D8 | `suba_l(*(u32*)(a0++), a0);` |
| l | (An), An | `a0 -= *(u32*)a0;` | 1 | `suba.l (a0),a0` | 91D0 | `suba_l(*(u32*)a0, a0);` |
| l | (d16,An), An | `a0 -= *(u32*)(a0 + 1);` | 1 | `suba.l 1(a0),a0` | 91E8 0001 | `suba_l(*(u32*)(a0 + 1), a0);` |
| l | (d16,PC), An | `a0 -= *(u32*)(pc + 0x00010003);` | 1 | `suba.l $00010003(pc),a0` | 91FA 0001 | `suba_l(*(u32*)(pc + 0x00010003), a0);` |
| l | (d8,An,Xn), An | `a0 -= *(u32*)(a0 + d0w + 1);` | 1 | `suba.l 1(a0,d0.w),a0` | 91F0 0001 | `suba_l(*(u32*)(a0 + d0w + 1), a0);` |
| l | (d8,PC,Xn), An | `a0 -= *(u32*)(pc + d0w + 0x00010003);` | 1 | `suba.l $00010003(pc,d0.w),a0` | 91FB 0001 | `suba_l(*(u32*)(pc + d0w + 0x00010003), a0);` |
| l | (xxx).l, An | `a0 -= *(u32*)0x00010001;` | 1 | `suba.l $00010001,a0` | 91F9 0001 0001 | `suba_l(*(u32*)0x00010001, a0);` |
| l | (xxx).l, An | `a0 -= *(u32*)abs_l(0xFFFF8800);` | 1 | `suba.l $FFFF8800,a0` | 91F9 FFFF 8800 | `suba_l(*(u32*)abs_l(0xFFFF8800), a0);` |
| l | (xxx).w, An | `a0 -= *(u32*)1;` | 1 | `suba.l $00000001,a0` | 91F8 0001 | `suba_l(*(u32*)1, a0);` |
| l | -(An), An | `a0 -= *(u32*)(--a0);` | 1 | `suba.l -(a0),a0` | 91E0 | `suba_l(*(u32*)(--a0), a0);` |
| l | An, An | `suba_l(a0, a0);` | 2 | `suba.l a0,a0` | 91C8 | — |
| l | Dn, An | `a0 -= d0l;` | 1 | `suba.l d0,a0` | 91C0 | `suba_l(d0l, a0);` |

### Subi — 43 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `*(u8*)a0 -= 9;` | 1 | `subi.b #$09,(a0)` | 0410 0009 | `subi_b(9, *(u8*)a0);` |
| b | #imm, (An) | `subi_b(1, *(u8*)a0);` | 2 | `subi.b #$01,(a0)` | 0410 0001 | — |
| b | #imm, (An)+ | `*(u8*)(a0++) -= 9;` | 1 | `subi.b #$09,(a0)+` | 0418 0009 | `subi_b(9, *(u8*)(a0++));` |
| b | #imm, (An)+ | `subi_b(1, *(u8*)(a0++));` | 2 | `subi.b #$01,(a0)+` | 0418 0001 | — |
| b | #imm, (d16,An) | `*(u8*)(a0 + 9) -= 9;` | 1 | `subi.b #$09,9(a0)` | 0428 0009 0009 | `subi_b(9, *(u8*)(a0 + 9));` |
| b | #imm, (d16,An) | `subi_b(1, *(u8*)(a0 + 1));` | 2 | `subi.b #$01,1(a0)` | 0428 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 9) -= 9;` | 1 | `subi.b #$09,9(a0,d0.w)` | 0430 0009 0009 | `subi_b(9, *(u8*)(a0 + d0w + 9));` |
| b | #imm, (d8,An,Xn) | `subi_b(1, *(u8*)(a0 + d0w + 1));` | 2 | `subi.b #$01,1(a0,d0.w)` | 0430 0001 0001 | — |
| b | #imm, (xxx).l | `*(u8*)0x00090009 -= 9;` | 1 | `subi.b #$09,$00090009` | 0439 0009 0009 0009 | `subi_b(9, *(u8*)0x00090009);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0) -= 0;` | 1 | `subi.b #$00,$00000000` | 0439 0000 0000 0000 | `subi_b(0, *(u8*)abs_l(0));` |
| b | #imm, (xxx).l | `subi_b(1, *(u8*)0x00010001);` | 2 | `subi.b #$01,$00010001` | 0439 0001 0001 0001 | — |
| b | #imm, (xxx).w | `*(u8*)9 -= 9;` | 1 | `subi.b #$09,$00000009` | 0438 0009 0009 | `subi_b(9, *(u8*)9);` |
| b | #imm, (xxx).w | `subi_b(1, *(u8*)1);` | 2 | `subi.b #$01,$00000001` | 0438 0001 0001 | — |
| b | #imm, -(An) | `*(u8*)(--a0) -= 9;` | 1 | `subi.b #$09,-(a0)` | 0420 0009 | `subi_b(9, *(u8*)(--a0));` |
| b | #imm, -(An) | `subi_b(1, *(u8*)(--a0));` | 2 | `subi.b #$01,-(a0)` | 0420 0001 | — |
| b | #imm, Dn | `d0b -= 9;` | 1 | `subi.b #$09,d0` | 0400 0009 | `subi_b(9, d0b);` |
| b | #imm, Dn | `subi_b(1, d0b);` | 2 | `subi.b #$01,d0` | 0400 0001 | — |
| w | #imm, (An) | `*(u16*)a0 -= 9;` | 1 | `subi.w #$0009,(a0)` | 0450 0009 | `subi_w(9, *(u16*)a0);` |
| w | #imm, (An) | `subi_w(1, *(u16*)a0);` | 2 | `subi.w #$0001,(a0)` | 0450 0001 | — |
| w | #imm, (An)+ | `*(u16*)(a0++) -= 9;` | 1 | `subi.w #$0009,(a0)+` | 0458 0009 | `subi_w(9, *(u16*)(a0++));` |
| w | #imm, (An)+ | `subi_w(1, *(u16*)(a0++));` | 2 | `subi.w #$0001,(a0)+` | 0458 0001 | — |
| w | #imm, (d16,An) | `*(u16*)(a0 + 9) -= 9;` | 1 | `subi.w #$0009,9(a0)` | 0468 0009 0009 | `subi_w(9, *(u16*)(a0 + 9));` |
| w | #imm, (d16,An) | `subi_w(1, *(u16*)(a0 + 1));` | 2 | `subi.w #$0001,1(a0)` | 0468 0001 0001 | — |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 9) -= 9;` | 1 | `subi.w #$0009,9(a0,d0.w)` | 0470 0009 0009 | `subi_w(9, *(u16*)(a0 + d0w + 9));` |
| w | #imm, (d8,An,Xn) | `subi_w(1, *(u16*)(a0 + d0w + 1));` | 2 | `subi.w #$0001,1(a0,d0.w)` | 0470 0001 0001 | — |
| w | #imm, (xxx).l | `*(u16*)0x00090009 -= 9;` | 1 | `subi.w #$0009,$00090009` | 0479 0009 0009 0009 | `subi_w(9, *(u16*)0x00090009);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0) -= 0;` | 1 | `subi.w #$0000,$00000000` | 0479 0000 0000 0000 | `subi_w(0, *(u16*)abs_l(0));` |
| w | #imm, (xxx).l | `subi_w(1, *(u16*)0x00010001);` | 2 | `subi.w #$0001,$00010001` | 0479 0001 0001 0001 | — |
| w | #imm, (xxx).w | `*(u16*)9 -= 9;` | 1 | `subi.w #$0009,$00000009` | 0478 0009 0009 | `subi_w(9, *(u16*)9);` |
| w | #imm, (xxx).w | `subi_w(1, *(u16*)1);` | 2 | `subi.w #$0001,$00000001` | 0478 0001 0001 | — |
| w | #imm, -(An) | `*(u16*)(--a0) -= 9;` | 1 | `subi.w #$0009,-(a0)` | 0460 0009 | `subi_w(9, *(u16*)(--a0));` |
| w | #imm, -(An) | `subi_w(1, *(u16*)(--a0));` | 2 | `subi.w #$0001,-(a0)` | 0460 0001 | — |
| w | #imm, Dn | `d0w -= 9;` | 1 | `subi.w #$0009,d0` | 0440 0009 | `subi_w(9, d0w);` |
| w | #imm, Dn | `subi_w(1, d0w);` | 2 | `subi.w #$0001,d0` | 0440 0001 | — |
| l | #imm, (An) | `*(u32*)a0 -= 0x00010001;` | 1 | `subi.l #$00010001,(a0)` | 0490 0001 0001 | `subi_l(0x00010001, *(u32*)a0);` |
| l | #imm, (An)+ | `*(u32*)(a0++) -= 0x00010001;` | 1 | `subi.l #$00010001,(a0)+` | 0498 0001 0001 | `subi_l(0x00010001, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) -= 0x00010001;` | 1 | `subi.l #$00010001,1(a0)` | 04A8 0001 0001 0001 | `subi_l(0x00010001, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) -= 0x00010001;` | 1 | `subi.l #$00010001,1(a0,d0.w)` | 04B0 0001 0001 0001 | `subi_l(0x00010001, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 -= 0x00010001;` | 1 | `subi.l #$00010001,$00010001` | 04B9 0001 0001 0001 0001 | `subi_l(0x00010001, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) -= 0xFFFF8800;` | 1 | `subi.l #$FFFF8800,$FFFF8800` | 04B9 FFFF 8800 FFFF 8800 | `subi_l(0xFFFF8800, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `*(u32*)1 -= 0x00010001;` | 1 | `subi.l #$00010001,$00000001` | 04B8 0001 0001 0001 | `subi_l(0x00010001, *(u32*)1);` |
| l | #imm, -(An) | `*(u32*)(--a0) -= 0x00010001;` | 1 | `subi.l #$00010001,-(a0)` | 04A0 0001 0001 | `subi_l(0x00010001, *(u32*)(--a0));` |
| l | #imm, Dn | `d0l -= 0x00010001;` | 1 | `subi.l #$00010001,d0` | 0480 0001 0001 | `subi_l(0x00010001, d0l);` |

### Subq — 57 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `(*(u8*)a0)--;` | 1 | `subq.b #1,(a0)` | 5310 | `subq_b(1, *(u8*)a0);` |
| b | #imm, (An) | `*(u8*)a0 -= 8;` | 1 | `subq.b #8,(a0)` | 5110 | `subq_b(8, *(u8*)a0);` |
| b | #imm, (An)+ | `(*(u8*)(a0++))--;` | 1 | `subq.b #1,(a0)+` | 5318 | `subq_b(1, *(u8*)(a0++));` |
| b | #imm, (An)+ | `*(u8*)(a0++) -= 8;` | 1 | `subq.b #8,(a0)+` | 5118 | `subq_b(8, *(u8*)(a0++));` |
| b | #imm, (d16,An) | `(*(u8*)(a0 + 1))--;` | 1 | `subq.b #1,1(a0)` | 5328 0001 | `subq_b(1, *(u8*)(a0 + 1));` |
| b | #imm, (d16,An) | `*(u8*)(a0 + 1) -= 8;` | 1 | `subq.b #8,1(a0)` | 5128 0001 | `subq_b(8, *(u8*)(a0 + 1));` |
| b | #imm, (d8,An,Xn) | `(*(u8*)(a0 + d0w + 1))--;` | 1 | `subq.b #1,1(a0,d0.w)` | 5330 0001 | `subq_b(1, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) -= 8;` | 1 | `subq.b #8,1(a0,d0.w)` | 5130 0001 | `subq_b(8, *(u8*)(a0 + d0w + 1));` |
| b | #imm, (xxx).l | `(*(u8*)0x00010001)--;` | 1 | `subq.b #1,$00010001` | 5339 0001 0001 | `subq_b(1, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `(*(u8*)abs_l(0xFFFF8800))--;` | 1 | `subq.b #1,$FFFF8800` | 5339 FFFF 8800 | `subq_b(1, *(u8*)abs_l(0xFFFF8800));` |
| b | #imm, (xxx).l | `*(u8*)0x00010001 -= 8;` | 1 | `subq.b #8,$00010001` | 5139 0001 0001 | `subq_b(8, *(u8*)0x00010001);` |
| b | #imm, (xxx).l | `*(u8*)abs_l(0xFFFF8800) -= 8;` | 1 | `subq.b #8,$FFFF8800` | 5139 FFFF 8800 | `subq_b(8, *(u8*)abs_l(0xFFFF8800));` |
| b | #imm, (xxx).w | `(*(u8*)1)--;` | 1 | `subq.b #1,$00000001` | 5338 0001 | `subq_b(1, *(u8*)1);` |
| b | #imm, (xxx).w | `*(u8*)1 -= 8;` | 1 | `subq.b #8,$00000001` | 5138 0001 | `subq_b(8, *(u8*)1);` |
| b | #imm, -(An) | `(*(u8*)(--a0))--;` | 1 | `subq.b #1,-(a0)` | 5320 | `subq_b(1, *(u8*)(--a0));` |
| b | #imm, -(An) | `*(u8*)(--a0) -= 8;` | 1 | `subq.b #8,-(a0)` | 5120 | `subq_b(8, *(u8*)(--a0));` |
| b | #imm, Dn | `d0b -= 8;` | 1 | `subq.b #8,d0` | 5100 | `subq_b(8, d0b);` |
| b | #imm, Dn | `d0b--;` | 1 | `subq.b #1,d0` | 5300 | `subq_b(1, d0b);` |
| w | #imm, (An) | `(*(u16*)a0)--;` | 1 | `subq.w #1,(a0)` | 5350 | `subq_w(1, *(u16*)a0);` |
| w | #imm, (An) | `*(u16*)a0 -= 8;` | 1 | `subq.w #8,(a0)` | 5150 | `subq_w(8, *(u16*)a0);` |
| w | #imm, (An)+ | `(*(u16*)(a0++))--;` | 1 | `subq.w #1,(a0)+` | 5358 | `subq_w(1, *(u16*)(a0++));` |
| w | #imm, (An)+ | `*(u16*)(a0++) -= 8;` | 1 | `subq.w #8,(a0)+` | 5158 | `subq_w(8, *(u16*)(a0++));` |
| w | #imm, (d16,An) | `(*(u16*)(a0 + 1))--;` | 1 | `subq.w #1,1(a0)` | 5368 0001 | `subq_w(1, *(u16*)(a0 + 1));` |
| w | #imm, (d16,An) | `*(u16*)(a0 + 1) -= 8;` | 1 | `subq.w #8,1(a0)` | 5168 0001 | `subq_w(8, *(u16*)(a0 + 1));` |
| w | #imm, (d8,An,Xn) | `(*(u16*)(a0 + d0w + 1))--;` | 1 | `subq.w #1,1(a0,d0.w)` | 5370 0001 | `subq_w(1, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) -= 8;` | 1 | `subq.w #8,1(a0,d0.w)` | 5170 0001 | `subq_w(8, *(u16*)(a0 + d0w + 1));` |
| w | #imm, (xxx).l | `(*(u16*)0x00010001)--;` | 1 | `subq.w #1,$00010001` | 5379 0001 0001 | `subq_w(1, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `(*(u16*)abs_l(0xFFFF8800))--;` | 1 | `subq.w #1,$FFFF8800` | 5379 FFFF 8800 | `subq_w(1, *(u16*)abs_l(0xFFFF8800));` |
| w | #imm, (xxx).l | `*(u16*)0x00010001 -= 8;` | 1 | `subq.w #8,$00010001` | 5179 0001 0001 | `subq_w(8, *(u16*)0x00010001);` |
| w | #imm, (xxx).l | `*(u16*)abs_l(0xFFFF8800) -= 8;` | 1 | `subq.w #8,$FFFF8800` | 5179 FFFF 8800 | `subq_w(8, *(u16*)abs_l(0xFFFF8800));` |
| w | #imm, (xxx).w | `(*(u16*)1)--;` | 1 | `subq.w #1,$00000001` | 5378 0001 | `subq_w(1, *(u16*)1);` |
| w | #imm, (xxx).w | `*(u16*)1 -= 8;` | 1 | `subq.w #8,$00000001` | 5178 0001 | `subq_w(8, *(u16*)1);` |
| w | #imm, -(An) | `(*(u16*)(--a0))--;` | 1 | `subq.w #1,-(a0)` | 5360 | `subq_w(1, *(u16*)(--a0));` |
| w | #imm, -(An) | `*(u16*)(--a0) -= 8;` | 1 | `subq.w #8,-(a0)` | 5160 | `subq_w(8, *(u16*)(--a0));` |
| w | #imm, An | `subq_w(8, a0);` | 2 | `subq.w #8,a0` | 5148 | — |
| w | #imm, Dn | `d0w -= 8;` | 1 | `subq.w #8,d0` | 5140 | `subq_w(8, d0w);` |
| w | #imm, Dn | `d0w--;` | 1 | `subq.w #1,d0` | 5340 | `subq_w(1, d0w);` |
| l | #imm, (An) | `(*(u32*)a0)--;` | 1 | `subq.l #1,(a0)` | 5390 | `subq_l(1, *(u32*)a0);` |
| l | #imm, (An) | `*(u32*)a0 -= 8;` | 1 | `subq.l #8,(a0)` | 5190 | `subq_l(8, *(u32*)a0);` |
| l | #imm, (An)+ | `(*(u32*)(a0++))--;` | 1 | `subq.l #1,(a0)+` | 5398 | `subq_l(1, *(u32*)(a0++));` |
| l | #imm, (An)+ | `*(u32*)(a0++) -= 8;` | 1 | `subq.l #8,(a0)+` | 5198 | `subq_l(8, *(u32*)(a0++));` |
| l | #imm, (d16,An) | `(*(u32*)(a0 + 1))--;` | 1 | `subq.l #1,1(a0)` | 53A8 0001 | `subq_l(1, *(u32*)(a0 + 1));` |
| l | #imm, (d16,An) | `*(u32*)(a0 + 1) -= 8;` | 1 | `subq.l #8,1(a0)` | 51A8 0001 | `subq_l(8, *(u32*)(a0 + 1));` |
| l | #imm, (d8,An,Xn) | `(*(u32*)(a0 + d0w + 1))--;` | 1 | `subq.l #1,1(a0,d0.w)` | 53B0 0001 | `subq_l(1, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) -= 8;` | 1 | `subq.l #8,1(a0,d0.w)` | 51B0 0001 | `subq_l(8, *(u32*)(a0 + d0w + 1));` |
| l | #imm, (xxx).l | `(*(u32*)0x00010001)--;` | 1 | `subq.l #1,$00010001` | 53B9 0001 0001 | `subq_l(1, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `(*(u32*)abs_l(0xFFFF8800))--;` | 1 | `subq.l #1,$FFFF8800` | 53B9 FFFF 8800 | `subq_l(1, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).l | `*(u32*)0x00010001 -= 8;` | 1 | `subq.l #8,$00010001` | 51B9 0001 0001 | `subq_l(8, *(u32*)0x00010001);` |
| l | #imm, (xxx).l | `*(u32*)abs_l(0xFFFF8800) -= 8;` | 1 | `subq.l #8,$FFFF8800` | 51B9 FFFF 8800 | `subq_l(8, *(u32*)abs_l(0xFFFF8800));` |
| l | #imm, (xxx).w | `(*(u32*)1)--;` | 1 | `subq.l #1,$00000001` | 53B8 0001 | `subq_l(1, *(u32*)1);` |
| l | #imm, (xxx).w | `*(u32*)1 -= 8;` | 1 | `subq.l #8,$00000001` | 51B8 0001 | `subq_l(8, *(u32*)1);` |
| l | #imm, -(An) | `(*(u32*)(--a0))--;` | 1 | `subq.l #1,-(a0)` | 53A0 | `subq_l(1, *(u32*)(--a0));` |
| l | #imm, -(An) | `*(u32*)(--a0) -= 8;` | 1 | `subq.l #8,-(a0)` | 51A0 | `subq_l(8, *(u32*)(--a0));` |
| l | #imm, An | `a0 -= 8;` | 1 | `subq.l #8,a0` | 5188 | `subq_l(8, a0);` |
| l | #imm, An | `a0--;` | 1 | `subq.l #1,a0` | 5388 | `subq_l(1, a0);` |
| l | #imm, Dn | `d0l -= 8;` | 1 | `subq.l #8,d0` | 5180 | `subq_l(8, d0l);` |
| l | #imm, Dn | `d0l--;` | 1 | `subq.l #1,d0` | 5380 | `subq_l(1, d0l);` |

### Subx — 6 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | -(An), -(An) | `subx_b(*(u8*)(--a0), *(u8*)(--a0));` | 2 | `subx.b -(a0),-(a0)` | 9108 | — |
| b | Dn, Dn | `subx_b(d0b, d0b);` | 2 | `subx.b d0,d0` | 9100 | — |
| w | -(An), -(An) | `subx_w(*(u16*)(--a0), *(u16*)(--a0));` | 2 | `subx.w -(a0),-(a0)` | 9148 | — |
| w | Dn, Dn | `subx_w(d0w, d0w);` | 2 | `subx.w d0,d0` | 9140 | — |
| l | -(An), -(An) | `subx_l(*(u32*)(--a0), *(u32*)(--a0));` | 2 | `subx.l -(a0),-(a0)` | 9188 | — |
| l | Dn, Dn | `subx_l(d0l, d0l);` | 2 | `subx.l d0,d0` | 9180 | — |

### Cmp — 38 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `cmp_b(1, d0b);` | 2 | `cmp.b #$01,d0` | B03C 0001 | — |
| b | (An)+, Dn | `sr = d0b == *(u8*)(a0++);` | 2 | `cmp.b (a0)+,d0` | B018 | — |
| b | (An), Dn | `sr = d0b == *(u8*)a0;` | 2 | `cmp.b (a0),d0` | B010 | — |
| b | (d16,An), Dn | `sr = d0b == *(u8*)(a0 + 1);` | 2 | `cmp.b 1(a0),d0` | B028 0001 | — |
| b | (d16,PC), Dn | `sr = d0b == *(u8*)(pc + 0x00010003);` | 2 | `cmp.b $00010003(pc),d0` | B03A 0001 | — |
| b | (d8,An,Xn), Dn | `sr = d0b == *(u8*)(a0 + d0w + 1);` | 2 | `cmp.b 1(a0,d0.w),d0` | B030 0001 | — |
| b | (d8,PC,Xn), Dn | `sr = d0b == *(u8*)(pc + d0w + 0x00010003);` | 2 | `cmp.b $00010003(pc,d0.w),d0` | B03B 0001 | — |
| b | (xxx).l, Dn | `sr = d0b == *(u8*)0x00010001;` | 2 | `cmp.b $00010001,d0` | B039 0001 0001 | — |
| b | (xxx).l, Dn | `sr = d0b == *(u8*)abs_l(0xFFFF8800);` | 2 | `cmp.b $FFFF8800,d0` | B039 FFFF 8800 | — |
| b | (xxx).w, Dn | `sr = d0b == *(u8*)1;` | 2 | `cmp.b $00000001,d0` | B038 0001 | — |
| b | -(An), Dn | `sr = d0b == *(u8*)(--a0);` | 2 | `cmp.b -(a0),d0` | B020 | — |
| b | Dn, Dn | `sr = d0b == d0b;` | 2 | `cmp.b d0,d0` | B000 | — |
| w | #imm, Dn | `cmp_w(1, d0w);` | 2 | `cmp.w #$0001,d0` | B07C 0001 | — |
| w | (An)+, Dn | `sr = d0w == *(u16*)(a0++);` | 2 | `cmp.w (a0)+,d0` | B058 | — |
| w | (An), Dn | `sr = d0w == *(u16*)a0;` | 2 | `cmp.w (a0),d0` | B050 | — |
| w | (d16,An), Dn | `sr = d0w == *(u16*)(a0 + 1);` | 2 | `cmp.w 1(a0),d0` | B068 0001 | — |
| w | (d16,PC), Dn | `sr = d0w == *(u16*)(pc + 0x00010003);` | 2 | `cmp.w $00010003(pc),d0` | B07A 0001 | — |
| w | (d8,An,Xn), Dn | `sr = d0w == *(u16*)(a0 + d0w + 1);` | 2 | `cmp.w 1(a0,d0.w),d0` | B070 0001 | — |
| w | (d8,PC,Xn), Dn | `sr = d0w == *(u16*)(pc + d0w + 0x00010003);` | 2 | `cmp.w $00010003(pc,d0.w),d0` | B07B 0001 | — |
| w | (xxx).l, Dn | `sr = d0w == *(u16*)0x00010001;` | 2 | `cmp.w $00010001,d0` | B079 0001 0001 | — |
| w | (xxx).l, Dn | `sr = d0w == *(u16*)abs_l(0xFFFF8800);` | 2 | `cmp.w $FFFF8800,d0` | B079 FFFF 8800 | — |
| w | (xxx).w, Dn | `sr = d0w == *(u16*)1;` | 2 | `cmp.w $00000001,d0` | B078 0001 | — |
| w | -(An), Dn | `sr = d0w == *(u16*)(--a0);` | 2 | `cmp.w -(a0),d0` | B060 | — |
| w | An, Dn | `cmp_w(a0, d0w);` | 2 | `cmp.w a0,d0` | B048 | — |
| w | Dn, Dn | `sr = d0w == d0w;` | 2 | `cmp.w d0,d0` | B040 | — |
| l | #imm, Dn | `cmp_l(0x00010001, d0l);` | 2 | `cmp.l #$00010001,d0` | B0BC 0001 0001 | — |
| l | (An)+, Dn | `sr = d0l == *(u32*)(a0++);` | 2 | `cmp.l (a0)+,d0` | B098 | — |
| l | (An), Dn | `sr = d0l == *(u32*)a0;` | 2 | `cmp.l (a0),d0` | B090 | — |
| l | (d16,An), Dn | `sr = d0l == *(u32*)(a0 + 1);` | 2 | `cmp.l 1(a0),d0` | B0A8 0001 | — |
| l | (d16,PC), Dn | `sr = d0l == *(u32*)(pc + 0x00010003);` | 2 | `cmp.l $00010003(pc),d0` | B0BA 0001 | — |
| l | (d8,An,Xn), Dn | `sr = d0l == *(u32*)(a0 + d0w + 1);` | 2 | `cmp.l 1(a0,d0.w),d0` | B0B0 0001 | — |
| l | (d8,PC,Xn), Dn | `sr = d0l == *(u32*)(pc + d0w + 0x00010003);` | 2 | `cmp.l $00010003(pc,d0.w),d0` | B0BB 0001 | — |
| l | (xxx).l, Dn | `sr = d0l == *(u32*)0x00010001;` | 2 | `cmp.l $00010001,d0` | B0B9 0001 0001 | — |
| l | (xxx).l, Dn | `sr = d0l == *(u32*)abs_l(0xFFFF8800);` | 2 | `cmp.l $FFFF8800,d0` | B0B9 FFFF 8800 | — |
| l | (xxx).w, Dn | `sr = d0l == *(u32*)1;` | 2 | `cmp.l $00000001,d0` | B0B8 0001 | — |
| l | -(An), Dn | `sr = d0l == *(u32*)(--a0);` | 2 | `cmp.l -(a0),d0` | B0A0 | — |
| l | An, Dn | `cmp_l(a0, d0l);` | 2 | `cmp.l a0,d0` | B088 | — |
| l | Dn, Dn | `sr = d0l == d0l;` | 2 | `cmp.l d0,d0` | B080 | — |

### Cmpa — 26 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, An | `sr = a0 == 1w;` | 2 | `cmpa.w #$0001,a0` | B0FC 0001 | — |
| w | (An)+, An | `sr = a0 == *(u16*)(a0++);` | 2 | `cmpa.w (a0)+,a0` | B0D8 | — |
| w | (An), An | `sr = a0 == *(u16*)a0;` | 2 | `cmpa.w (a0),a0` | B0D0 | — |
| w | (d16,An), An | `sr = a0 == *(u16*)(a0 + 1);` | 2 | `cmpa.w 1(a0),a0` | B0E8 0001 | — |
| w | (d16,PC), An | `sr = a0 == *(u16*)(pc + 0x00010003);` | 2 | `cmpa.w $00010003(pc),a0` | B0FA 0001 | — |
| w | (d8,An,Xn), An | `sr = a0 == *(u16*)(a0 + d0w + 1);` | 2 | `cmpa.w 1(a0,d0.w),a0` | B0F0 0001 | — |
| w | (d8,PC,Xn), An | `sr = a0 == *(u16*)(pc + d0w + 0x00010003);` | 2 | `cmpa.w $00010003(pc,d0.w),a0` | B0FB 0001 | — |
| w | (xxx).l, An | `sr = a0 == *(u16*)0x00010001;` | 2 | `cmpa.w $00010001,a0` | B0F9 0001 0001 | — |
| w | (xxx).l, An | `sr = a0 == *(u16*)abs_l(0xFFFF8800);` | 2 | `cmpa.w $FFFF8800,a0` | B0F9 FFFF 8800 | — |
| w | (xxx).w, An | `sr = a0 == *(u16*)1;` | 2 | `cmpa.w $00000001,a0` | B0F8 0001 | — |
| w | -(An), An | `sr = a0 == *(u16*)(--a0);` | 2 | `cmpa.w -(a0),a0` | B0E0 | — |
| w | An, An | `cmpa_w(a0, a0);` | 2 | `cmpa.w a0,a0` | B0C8 | — |
| w | Dn, An | `sr = a0 == d0w;` | 2 | `cmpa.w d0,a0` | B0C0 | — |
| l | #imm, An | `sr = a0 == 0x00010001l;` | 2 | `cmpa.l #$00010001,a0` | B1FC 0001 0001 | — |
| l | (An)+, An | `sr = a0 == *(u32*)(a0++);` | 2 | `cmpa.l (a0)+,a0` | B1D8 | — |
| l | (An), An | `sr = a0 == *(u32*)a0;` | 2 | `cmpa.l (a0),a0` | B1D0 | — |
| l | (d16,An), An | `sr = a0 == *(u32*)(a0 + 1);` | 2 | `cmpa.l 1(a0),a0` | B1E8 0001 | — |
| l | (d16,PC), An | `sr = a0 == *(u32*)(pc + 0x00010003);` | 2 | `cmpa.l $00010003(pc),a0` | B1FA 0001 | — |
| l | (d8,An,Xn), An | `sr = a0 == *(u32*)(a0 + d0w + 1);` | 2 | `cmpa.l 1(a0,d0.w),a0` | B1F0 0001 | — |
| l | (d8,PC,Xn), An | `sr = a0 == *(u32*)(pc + d0w + 0x00010003);` | 2 | `cmpa.l $00010003(pc,d0.w),a0` | B1FB 0001 | — |
| l | (xxx).l, An | `sr = a0 == *(u32*)0x00010001;` | 2 | `cmpa.l $00010001,a0` | B1F9 0001 0001 | — |
| l | (xxx).l, An | `sr = a0 == *(u32*)abs_l(0xFFFF8800);` | 2 | `cmpa.l $FFFF8800,a0` | B1F9 FFFF 8800 | — |
| l | (xxx).w, An | `sr = a0 == *(u32*)1;` | 2 | `cmpa.l $00000001,a0` | B1F8 0001 | — |
| l | -(An), An | `sr = a0 == *(u32*)(--a0);` | 2 | `cmpa.l -(a0),a0` | B1E0 | — |
| l | An, An | `sr = a0 == a0;` | 2 | `cmpa.l a0,a0` | B1C8 | — |
| l | Dn, An | `sr = a0 == d0l;` | 2 | `cmpa.l d0,a0` | B1C0 | — |

### Cmpi — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `sr = *(u8*)a0 == 1b;` | 2 | `cmpi.b #$01,(a0)` | 0C10 0001 | — |
| b | #imm, (An)+ | `sr = *(u8*)(a0++) == 1b;` | 2 | `cmpi.b #$01,(a0)+` | 0C18 0001 | — |
| b | #imm, (d16,An) | `sr = *(u8*)(a0 + 1) == 1b;` | 2 | `cmpi.b #$01,1(a0)` | 0C28 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `sr = *(u8*)(a0 + d0w + 1) == 1b;` | 2 | `cmpi.b #$01,1(a0,d0.w)` | 0C30 0001 0001 | — |
| b | #imm, (xxx).l | `sr = *(u8*)0x00010001 == 1b;` | 2 | `cmpi.b #$01,$00010001` | 0C39 0001 0001 0001 | — |
| b | #imm, (xxx).l | `sr = *(u8*)abs_l(0) == 0b;` | 2 | `cmpi.b #$00,$00000000` | 0C39 0000 0000 0000 | — |
| b | #imm, (xxx).w | `sr = *(u8*)1 == 1b;` | 2 | `cmpi.b #$01,$00000001` | 0C38 0001 0001 | — |
| b | #imm, -(An) | `sr = *(u8*)(--a0) == 1b;` | 2 | `cmpi.b #$01,-(a0)` | 0C20 0001 | — |
| b | #imm, Dn | `sr = d0b == 1b;` | 2 | `cmpi.b #$01,d0` | 0C00 0001 | — |
| w | #imm, (An) | `sr = *(u16*)a0 == 1w;` | 2 | `cmpi.w #$0001,(a0)` | 0C50 0001 | — |
| w | #imm, (An)+ | `sr = *(u16*)(a0++) == 1w;` | 2 | `cmpi.w #$0001,(a0)+` | 0C58 0001 | — |
| w | #imm, (d16,An) | `sr = *(u16*)(a0 + 1) == 1w;` | 2 | `cmpi.w #$0001,1(a0)` | 0C68 0001 0001 | — |
| w | #imm, (d8,An,Xn) | `sr = *(u16*)(a0 + d0w + 1) == 1w;` | 2 | `cmpi.w #$0001,1(a0,d0.w)` | 0C70 0001 0001 | — |
| w | #imm, (xxx).l | `sr = *(u16*)0x00010001 == 1w;` | 2 | `cmpi.w #$0001,$00010001` | 0C79 0001 0001 0001 | — |
| w | #imm, (xxx).l | `sr = *(u16*)abs_l(0) == 0w;` | 2 | `cmpi.w #$0000,$00000000` | 0C79 0000 0000 0000 | — |
| w | #imm, (xxx).w | `sr = *(u16*)1 == 1w;` | 2 | `cmpi.w #$0001,$00000001` | 0C78 0001 0001 | — |
| w | #imm, -(An) | `sr = *(u16*)(--a0) == 1w;` | 2 | `cmpi.w #$0001,-(a0)` | 0C60 0001 | — |
| w | #imm, Dn | `sr = d0w == 1w;` | 2 | `cmpi.w #$0001,d0` | 0C40 0001 | — |
| l | #imm, (An) | `sr = *(u32*)a0 == 0x00010001l;` | 2 | `cmpi.l #$00010001,(a0)` | 0C90 0001 0001 | — |
| l | #imm, (An)+ | `sr = *(u32*)(a0++) == 0x00010001l;` | 2 | `cmpi.l #$00010001,(a0)+` | 0C98 0001 0001 | — |
| l | #imm, (d16,An) | `sr = *(u32*)(a0 + 1) == 0x00010001l;` | 2 | `cmpi.l #$00010001,1(a0)` | 0CA8 0001 0001 0001 | — |
| l | #imm, (d8,An,Xn) | `sr = *(u32*)(a0 + d0w + 1) == 0x00010001l;` | 2 | `cmpi.l #$00010001,1(a0,d0.w)` | 0CB0 0001 0001 0001 | — |
| l | #imm, (xxx).l | `sr = *(u32*)0x00010001 == 0x00010001l;` | 2 | `cmpi.l #$00010001,$00010001` | 0CB9 0001 0001 0001 0001 | — |
| l | #imm, (xxx).l | `sr = *(u32*)abs_l(0xFFFF8800) == 0xFFFF8800l;` | 2 | `cmpi.l #$FFFF8800,$FFFF8800` | 0CB9 FFFF 8800 FFFF 8800 | — |
| l | #imm, (xxx).w | `sr = *(u32*)1 == 0x00010001l;` | 2 | `cmpi.l #$00010001,$00000001` | 0CB8 0001 0001 0001 | — |
| l | #imm, -(An) | `sr = *(u32*)(--a0) == 0x00010001l;` | 2 | `cmpi.l #$00010001,-(a0)` | 0CA0 0001 0001 | — |
| l | #imm, Dn | `sr = d0l == 0x00010001l;` | 2 | `cmpi.l #$00010001,d0` | 0C80 0001 0001 | — |

### Cmpm — 3 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An)+, (An)+ | `cmpm_b(*(u8*)(a0++), *(u8*)(a0++));` | 2 | `cmpm.b (a0)+,(a0)+` | B108 | — |
| w | (An)+, (An)+ | `cmpm_w(*(u16*)(a0++), *(u16*)(a0++));` | 2 | `cmpm.w (a0)+,(a0)+` | B148 | — |
| l | (An)+, (An)+ | `cmpm_l(*(u32*)(a0++), *(u32*)(a0++));` | 2 | `cmpm.l (a0)+,(a0)+` | B188 | — |

### Neg — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `neg_b(*(u8*)a0);` | 2 | `neg.b (a0)` | 4410 | — |
| b | (An)+ | `neg_b(*(u8*)(a0++));` | 2 | `neg.b (a0)+` | 4418 | — |
| b | (d16,An) | `neg_b(*(u8*)(a0 + 1));` | 2 | `neg.b 1(a0)` | 4428 0001 | — |
| b | (d8,An,Xn) | `neg_b(*(u8*)(a0 + d0w + 1));` | 2 | `neg.b 1(a0,d0.w)` | 4430 0001 | — |
| b | (xxx).l | `neg_b(*(u8*)0x00010001);` | 2 | `neg.b $00010001` | 4439 0001 0001 | — |
| b | (xxx).l | `neg_b(*(u8*)abs_l(0xFFFF8800));` | 2 | `neg.b $FFFF8800` | 4439 FFFF 8800 | — |
| b | (xxx).w | `neg_b(*(u8*)1);` | 2 | `neg.b $00000001` | 4438 0001 | — |
| b | -(An) | `neg_b(*(u8*)(--a0));` | 2 | `neg.b -(a0)` | 4420 | — |
| b | Dn | `neg_b(d0b);` | 2 | `neg.b d0` | 4400 | — |
| w | (An) | `neg_w(*(u16*)a0);` | 2 | `neg.w (a0)` | 4450 | — |
| w | (An)+ | `neg_w(*(u16*)(a0++));` | 2 | `neg.w (a0)+` | 4458 | — |
| w | (d16,An) | `neg_w(*(u16*)(a0 + 1));` | 2 | `neg.w 1(a0)` | 4468 0001 | — |
| w | (d8,An,Xn) | `neg_w(*(u16*)(a0 + d0w + 1));` | 2 | `neg.w 1(a0,d0.w)` | 4470 0001 | — |
| w | (xxx).l | `neg_w(*(u16*)0x00010001);` | 2 | `neg.w $00010001` | 4479 0001 0001 | — |
| w | (xxx).l | `neg_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `neg.w $FFFF8800` | 4479 FFFF 8800 | — |
| w | (xxx).w | `neg_w(*(u16*)1);` | 2 | `neg.w $00000001` | 4478 0001 | — |
| w | -(An) | `neg_w(*(u16*)(--a0));` | 2 | `neg.w -(a0)` | 4460 | — |
| w | Dn | `neg_w(d0w);` | 2 | `neg.w d0` | 4440 | — |
| l | (An) | `neg_l(*(u32*)a0);` | 2 | `neg.l (a0)` | 4490 | — |
| l | (An)+ | `neg_l(*(u32*)(a0++));` | 2 | `neg.l (a0)+` | 4498 | — |
| l | (d16,An) | `neg_l(*(u32*)(a0 + 1));` | 2 | `neg.l 1(a0)` | 44A8 0001 | — |
| l | (d8,An,Xn) | `neg_l(*(u32*)(a0 + d0w + 1));` | 2 | `neg.l 1(a0,d0.w)` | 44B0 0001 | — |
| l | (xxx).l | `neg_l(*(u32*)0x00010001);` | 2 | `neg.l $00010001` | 44B9 0001 0001 | — |
| l | (xxx).l | `neg_l(*(u32*)abs_l(0xFFFF8800));` | 2 | `neg.l $FFFF8800` | 44B9 FFFF 8800 | — |
| l | (xxx).w | `neg_l(*(u32*)1);` | 2 | `neg.l $00000001` | 44B8 0001 | — |
| l | -(An) | `neg_l(*(u32*)(--a0));` | 2 | `neg.l -(a0)` | 44A0 | — |
| l | Dn | `neg_l(d0l);` | 2 | `neg.l d0` | 4480 | — |

### Negx — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `negx_b(*(u8*)a0);` | 2 | `negx.b (a0)` | 4010 | — |
| b | (An)+ | `negx_b(*(u8*)(a0++));` | 2 | `negx.b (a0)+` | 4018 | — |
| b | (d16,An) | `negx_b(*(u8*)(a0 + 1));` | 2 | `negx.b 1(a0)` | 4028 0001 | — |
| b | (d8,An,Xn) | `negx_b(*(u8*)(a0 + d0w + 1));` | 2 | `negx.b 1(a0,d0.w)` | 4030 0001 | — |
| b | (xxx).l | `negx_b(*(u8*)0x00010001);` | 2 | `negx.b $00010001` | 4039 0001 0001 | — |
| b | (xxx).l | `negx_b(*(u8*)abs_l(0xFFFF8800));` | 2 | `negx.b $FFFF8800` | 4039 FFFF 8800 | — |
| b | (xxx).w | `negx_b(*(u8*)1);` | 2 | `negx.b $00000001` | 4038 0001 | — |
| b | -(An) | `negx_b(*(u8*)(--a0));` | 2 | `negx.b -(a0)` | 4020 | — |
| b | Dn | `negx_b(d0b);` | 2 | `negx.b d0` | 4000 | — |
| w | (An) | `negx_w(*(u16*)a0);` | 2 | `negx.w (a0)` | 4050 | — |
| w | (An)+ | `negx_w(*(u16*)(a0++));` | 2 | `negx.w (a0)+` | 4058 | — |
| w | (d16,An) | `negx_w(*(u16*)(a0 + 1));` | 2 | `negx.w 1(a0)` | 4068 0001 | — |
| w | (d8,An,Xn) | `negx_w(*(u16*)(a0 + d0w + 1));` | 2 | `negx.w 1(a0,d0.w)` | 4070 0001 | — |
| w | (xxx).l | `negx_w(*(u16*)0x00010001);` | 2 | `negx.w $00010001` | 4079 0001 0001 | — |
| w | (xxx).l | `negx_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `negx.w $FFFF8800` | 4079 FFFF 8800 | — |
| w | (xxx).w | `negx_w(*(u16*)1);` | 2 | `negx.w $00000001` | 4078 0001 | — |
| w | -(An) | `negx_w(*(u16*)(--a0));` | 2 | `negx.w -(a0)` | 4060 | — |
| w | Dn | `negx_w(d0w);` | 2 | `negx.w d0` | 4040 | — |
| l | (An) | `negx_l(*(u32*)a0);` | 2 | `negx.l (a0)` | 4090 | — |
| l | (An)+ | `negx_l(*(u32*)(a0++));` | 2 | `negx.l (a0)+` | 4098 | — |
| l | (d16,An) | `negx_l(*(u32*)(a0 + 1));` | 2 | `negx.l 1(a0)` | 40A8 0001 | — |
| l | (d8,An,Xn) | `negx_l(*(u32*)(a0 + d0w + 1));` | 2 | `negx.l 1(a0,d0.w)` | 40B0 0001 | — |
| l | (xxx).l | `negx_l(*(u32*)0x00010001);` | 2 | `negx.l $00010001` | 40B9 0001 0001 | — |
| l | (xxx).l | `negx_l(*(u32*)abs_l(0xFFFF8800));` | 2 | `negx.l $FFFF8800` | 40B9 FFFF 8800 | — |
| l | (xxx).w | `negx_l(*(u32*)1);` | 2 | `negx.l $00000001` | 40B8 0001 | — |
| l | -(An) | `negx_l(*(u32*)(--a0));` | 2 | `negx.l -(a0)` | 40A0 | — |
| l | Dn | `negx_l(d0l);` | 2 | `negx.l d0` | 4080 | — |

### Clr — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `clr_b(*(u8*)a0);` | 2 | `clr.b (a0)` | 4210 | — |
| b | (An)+ | `clr_b(*(u8*)(a0++));` | 2 | `clr.b (a0)+` | 4218 | — |
| b | (d16,An) | `clr_b(*(u8*)(a0 + 1));` | 2 | `clr.b 1(a0)` | 4228 0001 | — |
| b | (d8,An,Xn) | `clr_b(*(u8*)(a0 + d0w + 1));` | 2 | `clr.b 1(a0,d0.w)` | 4230 0001 | — |
| b | (xxx).l | `clr_b(*(u8*)0x00010001);` | 2 | `clr.b $00010001` | 4239 0001 0001 | — |
| b | (xxx).l | `clr_b(*(u8*)abs_l(0xFFFF8800));` | 2 | `clr.b $FFFF8800` | 4239 FFFF 8800 | — |
| b | (xxx).w | `clr_b(*(u8*)1);` | 2 | `clr.b $00000001` | 4238 0001 | — |
| b | -(An) | `clr_b(*(u8*)(--a0));` | 2 | `clr.b -(a0)` | 4220 | — |
| b | Dn | `clr_b(d0b);` | 2 | `clr.b d0` | 4200 | — |
| w | (An) | `clr_w(*(u16*)a0);` | 2 | `clr.w (a0)` | 4250 | — |
| w | (An)+ | `clr_w(*(u16*)(a0++));` | 2 | `clr.w (a0)+` | 4258 | — |
| w | (d16,An) | `clr_w(*(u16*)(a0 + 1));` | 2 | `clr.w 1(a0)` | 4268 0001 | — |
| w | (d8,An,Xn) | `clr_w(*(u16*)(a0 + d0w + 1));` | 2 | `clr.w 1(a0,d0.w)` | 4270 0001 | — |
| w | (xxx).l | `clr_w(*(u16*)0x00010001);` | 2 | `clr.w $00010001` | 4279 0001 0001 | — |
| w | (xxx).l | `clr_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `clr.w $FFFF8800` | 4279 FFFF 8800 | — |
| w | (xxx).w | `clr_w(*(u16*)1);` | 2 | `clr.w $00000001` | 4278 0001 | — |
| w | -(An) | `clr_w(*(u16*)(--a0));` | 2 | `clr.w -(a0)` | 4260 | — |
| w | Dn | `clr_w(d0w);` | 2 | `clr.w d0` | 4240 | — |
| l | (An) | `clr_l(*(u32*)a0);` | 2 | `clr.l (a0)` | 4290 | — |
| l | (An)+ | `clr_l(*(u32*)(a0++));` | 2 | `clr.l (a0)+` | 4298 | — |
| l | (d16,An) | `clr_l(*(u32*)(a0 + 1));` | 2 | `clr.l 1(a0)` | 42A8 0001 | — |
| l | (d8,An,Xn) | `clr_l(*(u32*)(a0 + d0w + 1));` | 2 | `clr.l 1(a0,d0.w)` | 42B0 0001 | — |
| l | (xxx).l | `clr_l(*(u32*)0x00010001);` | 2 | `clr.l $00010001` | 42B9 0001 0001 | — |
| l | (xxx).l | `clr_l(*(u32*)abs_l(0xFFFF8800));` | 2 | `clr.l $FFFF8800` | 42B9 FFFF 8800 | — |
| l | (xxx).w | `clr_l(*(u32*)1);` | 2 | `clr.l $00000001` | 42B8 0001 | — |
| l | -(An) | `clr_l(*(u32*)(--a0));` | 2 | `clr.l -(a0)` | 42A0 | — |
| l | Dn | `clr_l(d0l);` | 2 | `clr.l d0` | 4280 | — |

### Ext — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | Dn | `ext_w(d0w);` | 2 | `ext.w d0` | 4880 | — |
| l | Dn | `ext_l(d0l);` | 2 | `ext.l d0` | 48C0 | — |

### Mulu — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, Dn | `mulu_w(1, d0w);` | 2 | `mulu.w #$0001,d0` | C0FC 0001 | — |
| w | (An)+, Dn | `mulu_w(*(u16*)(a0++), d0w);` | 2 | `mulu.w (a0)+,d0` | C0D8 | — |
| w | (An), Dn | `mulu_w(*(u16*)a0, d0w);` | 2 | `mulu.w (a0),d0` | C0D0 | — |
| w | (d16,An), Dn | `mulu_w(*(u16*)(a0 + 1), d0w);` | 2 | `mulu.w 1(a0),d0` | C0E8 0001 | — |
| w | (d16,PC), Dn | `mulu_w(*(u16*)(pc + 0x00010003), d0w);` | 2 | `mulu.w $00010003(pc),d0` | C0FA 0001 | — |
| w | (d8,An,Xn), Dn | `mulu_w(*(u16*)(a0 + d0w + 1), d0w);` | 2 | `mulu.w 1(a0,d0.w),d0` | C0F0 0001 | — |
| w | (d8,PC,Xn), Dn | `mulu_w(*(u16*)(pc + d0w + 0x00010003), d0w);` | 2 | `mulu.w $00010003(pc,d0.w),d0` | C0FB 0001 | — |
| w | (xxx).l, Dn | `mulu_w(*(u16*)0x00010001, d0w);` | 2 | `mulu.w $00010001,d0` | C0F9 0001 0001 | — |
| w | (xxx).l, Dn | `mulu_w(*(u16*)abs_l(0xFFFF8800), d0w);` | 2 | `mulu.w $FFFF8800,d0` | C0F9 FFFF 8800 | — |
| w | (xxx).w, Dn | `mulu_w(*(u16*)1, d0w);` | 2 | `mulu.w $00000001,d0` | C0F8 0001 | — |
| w | -(An), Dn | `mulu_w(*(u16*)(--a0), d0w);` | 2 | `mulu.w -(a0),d0` | C0E0 | — |
| w | Dn, Dn | `mulu_w(d0w, d0w);` | 2 | `mulu.w d0,d0` | C0C0 | — |

### Muls — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, Dn | `muls_w(1, d0w);` | 2 | `muls.w #$0001,d0` | C1FC 0001 | — |
| w | (An)+, Dn | `muls_w(*(u16*)(a0++), d0w);` | 2 | `muls.w (a0)+,d0` | C1D8 | — |
| w | (An), Dn | `muls_w(*(u16*)a0, d0w);` | 2 | `muls.w (a0),d0` | C1D0 | — |
| w | (d16,An), Dn | `muls_w(*(u16*)(a0 + 1), d0w);` | 2 | `muls.w 1(a0),d0` | C1E8 0001 | — |
| w | (d16,PC), Dn | `muls_w(*(u16*)(pc + 0x00010003), d0w);` | 2 | `muls.w $00010003(pc),d0` | C1FA 0001 | — |
| w | (d8,An,Xn), Dn | `muls_w(*(u16*)(a0 + d0w + 1), d0w);` | 2 | `muls.w 1(a0,d0.w),d0` | C1F0 0001 | — |
| w | (d8,PC,Xn), Dn | `muls_w(*(u16*)(pc + d0w + 0x00010003), d0w);` | 2 | `muls.w $00010003(pc,d0.w),d0` | C1FB 0001 | — |
| w | (xxx).l, Dn | `muls_w(*(u16*)0x00010001, d0w);` | 2 | `muls.w $00010001,d0` | C1F9 0001 0001 | — |
| w | (xxx).l, Dn | `muls_w(*(u16*)abs_l(0xFFFF8800), d0w);` | 2 | `muls.w $FFFF8800,d0` | C1F9 FFFF 8800 | — |
| w | (xxx).w, Dn | `muls_w(*(u16*)1, d0w);` | 2 | `muls.w $00000001,d0` | C1F8 0001 | — |
| w | -(An), Dn | `muls_w(*(u16*)(--a0), d0w);` | 2 | `muls.w -(a0),d0` | C1E0 | — |
| w | Dn, Dn | `muls_w(d0w, d0w);` | 2 | `muls.w d0,d0` | C1C0 | — |

### Divu — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, Dn | `divu_w(1, d0w);` | 2 | `divu.w #$0001,d0` | 80FC 0001 | — |
| w | (An)+, Dn | `divu_w(*(u16*)(a0++), d0w);` | 2 | `divu.w (a0)+,d0` | 80D8 | — |
| w | (An), Dn | `divu_w(*(u16*)a0, d0w);` | 2 | `divu.w (a0),d0` | 80D0 | — |
| w | (d16,An), Dn | `divu_w(*(u16*)(a0 + 1), d0w);` | 2 | `divu.w 1(a0),d0` | 80E8 0001 | — |
| w | (d16,PC), Dn | `divu_w(*(u16*)(pc + 0x00010003), d0w);` | 2 | `divu.w $00010003(pc),d0` | 80FA 0001 | — |
| w | (d8,An,Xn), Dn | `divu_w(*(u16*)(a0 + d0w + 1), d0w);` | 2 | `divu.w 1(a0,d0.w),d0` | 80F0 0001 | — |
| w | (d8,PC,Xn), Dn | `divu_w(*(u16*)(pc + d0w + 0x00010003), d0w);` | 2 | `divu.w $00010003(pc,d0.w),d0` | 80FB 0001 | — |
| w | (xxx).l, Dn | `divu_w(*(u16*)0x00010001, d0w);` | 2 | `divu.w $00010001,d0` | 80F9 0001 0001 | — |
| w | (xxx).l, Dn | `divu_w(*(u16*)abs_l(0xFFFF8800), d0w);` | 2 | `divu.w $FFFF8800,d0` | 80F9 FFFF 8800 | — |
| w | (xxx).w, Dn | `divu_w(*(u16*)1, d0w);` | 2 | `divu.w $00000001,d0` | 80F8 0001 | — |
| w | -(An), Dn | `divu_w(*(u16*)(--a0), d0w);` | 2 | `divu.w -(a0),d0` | 80E0 | — |
| w | Dn, Dn | `divu_w(d0w, d0w);` | 2 | `divu.w d0,d0` | 80C0 | — |

### Divs — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, Dn | `divs_w(1, d0w);` | 2 | `divs.w #$0001,d0` | 81FC 0001 | — |
| w | (An)+, Dn | `divs_w(*(u16*)(a0++), d0w);` | 2 | `divs.w (a0)+,d0` | 81D8 | — |
| w | (An), Dn | `divs_w(*(u16*)a0, d0w);` | 2 | `divs.w (a0),d0` | 81D0 | — |
| w | (d16,An), Dn | `divs_w(*(u16*)(a0 + 1), d0w);` | 2 | `divs.w 1(a0),d0` | 81E8 0001 | — |
| w | (d16,PC), Dn | `divs_w(*(u16*)(pc + 0x00010003), d0w);` | 2 | `divs.w $00010003(pc),d0` | 81FA 0001 | — |
| w | (d8,An,Xn), Dn | `divs_w(*(u16*)(a0 + d0w + 1), d0w);` | 2 | `divs.w 1(a0,d0.w),d0` | 81F0 0001 | — |
| w | (d8,PC,Xn), Dn | `divs_w(*(u16*)(pc + d0w + 0x00010003), d0w);` | 2 | `divs.w $00010003(pc,d0.w),d0` | 81FB 0001 | — |
| w | (xxx).l, Dn | `divs_w(*(u16*)0x00010001, d0w);` | 2 | `divs.w $00010001,d0` | 81F9 0001 0001 | — |
| w | (xxx).l, Dn | `divs_w(*(u16*)abs_l(0xFFFF8800), d0w);` | 2 | `divs.w $FFFF8800,d0` | 81F9 FFFF 8800 | — |
| w | (xxx).w, Dn | `divs_w(*(u16*)1, d0w);` | 2 | `divs.w $00000001,d0` | 81F8 0001 | — |
| w | -(An), Dn | `divs_w(*(u16*)(--a0), d0w);` | 2 | `divs.w -(a0),d0` | 81E0 | — |
| w | Dn, Dn | `divs_w(d0w, d0w);` | 2 | `divs.w d0,d0` | 81C0 | — |

### Abcd — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | -(An), -(An) | `abcd(*(u8*)(--a0), *(u8*)(--a0));` | 2 | `abcd.b -(a0),-(a0)` | C108 | — |
| b | Dn, Dn | `abcd(d0b, d0b);` | 2 | `abcd.b d0,d0` | C100 | — |

### Sbcd — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | -(An), -(An) | `sbcd(*(u8*)(--a0), *(u8*)(--a0));` | 2 | `sbcd.b -(a0),-(a0)` | 8108 | — |
| b | Dn, Dn | `sbcd(d0b, d0b);` | 2 | `sbcd.b d0,d0` | 8100 | — |

### Nbcd — 9 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `nbcd(*(u8*)a0);` | 2 | `nbcd.b (a0)` | 4810 | — |
| b | (An)+ | `nbcd(*(u8*)(a0++));` | 2 | `nbcd.b (a0)+` | 4818 | — |
| b | (d16,An) | `nbcd(*(u8*)(a0 + 1));` | 2 | `nbcd.b 1(a0)` | 4828 0001 | — |
| b | (d8,An,Xn) | `nbcd(*(u8*)(a0 + d0w + 1));` | 2 | `nbcd.b 1(a0,d0.w)` | 4830 0001 | — |
| b | (xxx).l | `nbcd(*(u8*)0x00010001);` | 2 | `nbcd.b $00010001` | 4839 0001 0001 | — |
| b | (xxx).l | `nbcd(*(u8*)abs_l(0xFFFF8800));` | 2 | `nbcd.b $FFFF8800` | 4839 FFFF 8800 | — |
| b | (xxx).w | `nbcd(*(u8*)1);` | 2 | `nbcd.b $00000001` | 4838 0001 | — |
| b | -(An) | `nbcd(*(u8*)(--a0));` | 2 | `nbcd.b -(a0)` | 4820 | — |
| b | Dn | `nbcd(d0b);` | 2 | `nbcd.b d0` | 4800 | — |

### And — 60 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `and_b(1, d0b);` | 2 | `and.b #$01,d0` | C03C 0001 | — |
| b | (An)+, Dn | `d0 &= *(u8*)(a0++);` | 1 | `and.b (a0)+,d0` | C018 | `and_b(*(u8*)(a0++), d0b);` |
| b | (An), Dn | `d0 &= *(u8*)a0;` | 1 | `and.b (a0),d0` | C010 | `and_b(*(u8*)a0, d0b);` |
| b | (d16,An), Dn | `d0 &= *(u8*)(a0 + 1);` | 1 | `and.b 1(a0),d0` | C028 0001 | `and_b(*(u8*)(a0 + 1), d0b);` |
| b | (d16,PC), Dn | `d0 &= *(u8*)(pc + 0x00010003);` | 1 | `and.b $00010003(pc),d0` | C03A 0001 | `and_b(*(u8*)(pc + 0x00010003), d0b);` |
| b | (d8,An,Xn), Dn | `d0 &= *(u8*)(a0 + d0w + 1);` | 1 | `and.b 1(a0,d0.w),d0` | C030 0001 | `and_b(*(u8*)(a0 + d0w + 1), d0b);` |
| b | (d8,PC,Xn), Dn | `d0 &= *(u8*)(pc + d0w + 0x00010003);` | 1 | `and.b $00010003(pc,d0.w),d0` | C03B 0001 | `and_b(*(u8*)(pc + d0w + 0x00010003), d0b);` |
| b | (xxx).l, Dn | `d0 &= *(u8*)0x00010001;` | 1 | `and.b $00010001,d0` | C039 0001 0001 | `and_b(*(u8*)0x00010001, d0b);` |
| b | (xxx).l, Dn | `d0 &= *(u8*)abs_l(0xFFFF8800);` | 1 | `and.b $FFFF8800,d0` | C039 FFFF 8800 | `and_b(*(u8*)abs_l(0xFFFF8800), d0b);` |
| b | (xxx).w, Dn | `d0 &= *(u8*)1;` | 1 | `and.b $00000001,d0` | C038 0001 | `and_b(*(u8*)1, d0b);` |
| b | -(An), Dn | `d0 &= *(u8*)(--a0);` | 1 | `and.b -(a0),d0` | C020 | `and_b(*(u8*)(--a0), d0b);` |
| b | Dn, (An) | `*(u8*)a0 &= d0;` | 1 | `and.b d0,(a0)` | C110 | `and_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) &= d0;` | 1 | `and.b d0,(a0)+` | C118 | `and_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) &= d0;` | 1 | `and.b d0,1(a0)` | C128 0001 | `and_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) &= d0;` | 1 | `and.b d0,1(a0,d0.w)` | C130 0001 | `and_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 &= d0;` | 1 | `and.b d0,$00010001` | C139 0001 0001 | `and_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) &= d0;` | 1 | `and.b d0,$FFFF8800` | C139 FFFF 8800 | `and_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 &= d0;` | 1 | `and.b d0,$00000001` | C138 0001 | `and_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) &= d0;` | 1 | `and.b d0,-(a0)` | C120 | `and_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 &= d0b;` | 1 | `and.b d0,d0` | C000 | `and_b(d0b, d0b);` |
| w | #imm, Dn | `and_w(1, d0w);` | 2 | `and.w #$0001,d0` | C07C 0001 | — |
| w | (An)+, Dn | `d0 &= *(u16*)(a0++);` | 1 | `and.w (a0)+,d0` | C058 | `and_w(*(u16*)(a0++), d0w);` |
| w | (An), Dn | `d0 &= *(u16*)a0;` | 1 | `and.w (a0),d0` | C050 | `and_w(*(u16*)a0, d0w);` |
| w | (d16,An), Dn | `d0 &= *(u16*)(a0 + 1);` | 1 | `and.w 1(a0),d0` | C068 0001 | `and_w(*(u16*)(a0 + 1), d0w);` |
| w | (d16,PC), Dn | `d0 &= *(u16*)(pc + 0x00010003);` | 1 | `and.w $00010003(pc),d0` | C07A 0001 | `and_w(*(u16*)(pc + 0x00010003), d0w);` |
| w | (d8,An,Xn), Dn | `d0 &= *(u16*)(a0 + d0w + 1);` | 1 | `and.w 1(a0,d0.w),d0` | C070 0001 | `and_w(*(u16*)(a0 + d0w + 1), d0w);` |
| w | (d8,PC,Xn), Dn | `d0 &= *(u16*)(pc + d0w + 0x00010003);` | 1 | `and.w $00010003(pc,d0.w),d0` | C07B 0001 | `and_w(*(u16*)(pc + d0w + 0x00010003), d0w);` |
| w | (xxx).l, Dn | `d0 &= *(u16*)0x00010001;` | 1 | `and.w $00010001,d0` | C079 0001 0001 | `and_w(*(u16*)0x00010001, d0w);` |
| w | (xxx).l, Dn | `d0 &= *(u16*)abs_l(0xFFFF8800);` | 1 | `and.w $FFFF8800,d0` | C079 FFFF 8800 | `and_w(*(u16*)abs_l(0xFFFF8800), d0w);` |
| w | (xxx).w, Dn | `d0 &= *(u16*)1;` | 1 | `and.w $00000001,d0` | C078 0001 | `and_w(*(u16*)1, d0w);` |
| w | -(An), Dn | `d0 &= *(u16*)(--a0);` | 1 | `and.w -(a0),d0` | C060 | `and_w(*(u16*)(--a0), d0w);` |
| w | Dn, (An) | `*(u16*)a0 &= d0;` | 1 | `and.w d0,(a0)` | C150 | `and_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) &= d0;` | 1 | `and.w d0,(a0)+` | C158 | `and_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) &= d0;` | 1 | `and.w d0,1(a0)` | C168 0001 | `and_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) &= d0;` | 1 | `and.w d0,1(a0,d0.w)` | C170 0001 | `and_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 &= d0;` | 1 | `and.w d0,$00010001` | C179 0001 0001 | `and_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) &= d0;` | 1 | `and.w d0,$FFFF8800` | C179 FFFF 8800 | `and_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 &= d0;` | 1 | `and.w d0,$00000001` | C178 0001 | `and_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) &= d0;` | 1 | `and.w d0,-(a0)` | C160 | `and_w(d0w, *(u16*)(--a0));` |
| w | Dn, Dn | `d0 &= d0w;` | 1 | `and.w d0,d0` | C040 | `and_w(d0w, d0w);` |
| l | #imm, Dn | `and_l(0x00010001, d0l);` | 2 | `and.l #$00010001,d0` | C0BC 0001 0001 | — |
| l | (An)+, Dn | `d0 &= *(u32*)(a0++);` | 1 | `and.l (a0)+,d0` | C098 | `and_l(*(u32*)(a0++), d0l);` |
| l | (An), Dn | `d0 &= *(u32*)a0;` | 1 | `and.l (a0),d0` | C090 | `and_l(*(u32*)a0, d0l);` |
| l | (d16,An), Dn | `d0 &= *(u32*)(a0 + 1);` | 1 | `and.l 1(a0),d0` | C0A8 0001 | `and_l(*(u32*)(a0 + 1), d0l);` |
| l | (d16,PC), Dn | `d0 &= *(u32*)(pc + 0x00010003);` | 1 | `and.l $00010003(pc),d0` | C0BA 0001 | `and_l(*(u32*)(pc + 0x00010003), d0l);` |
| l | (d8,An,Xn), Dn | `d0 &= *(u32*)(a0 + d0w + 1);` | 1 | `and.l 1(a0,d0.w),d0` | C0B0 0001 | `and_l(*(u32*)(a0 + d0w + 1), d0l);` |
| l | (d8,PC,Xn), Dn | `d0 &= *(u32*)(pc + d0w + 0x00010003);` | 1 | `and.l $00010003(pc,d0.w),d0` | C0BB 0001 | `and_l(*(u32*)(pc + d0w + 0x00010003), d0l);` |
| l | (xxx).l, Dn | `d0 &= *(u32*)0x00010001;` | 1 | `and.l $00010001,d0` | C0B9 0001 0001 | `and_l(*(u32*)0x00010001, d0l);` |
| l | (xxx).l, Dn | `d0 &= *(u32*)abs_l(0xFFFF8800);` | 1 | `and.l $FFFF8800,d0` | C0B9 FFFF 8800 | `and_l(*(u32*)abs_l(0xFFFF8800), d0l);` |
| l | (xxx).w, Dn | `d0 &= *(u32*)1;` | 1 | `and.l $00000001,d0` | C0B8 0001 | `and_l(*(u32*)1, d0l);` |
| l | -(An), Dn | `d0 &= *(u32*)(--a0);` | 1 | `and.l -(a0),d0` | C0A0 | `and_l(*(u32*)(--a0), d0l);` |
| l | Dn, (An) | `*(u32*)a0 &= d0;` | 1 | `and.l d0,(a0)` | C190 | `and_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) &= d0;` | 1 | `and.l d0,(a0)+` | C198 | `and_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) &= d0;` | 1 | `and.l d0,1(a0)` | C1A8 0001 | `and_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) &= d0;` | 1 | `and.l d0,1(a0,d0.w)` | C1B0 0001 | `and_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 &= d0;` | 1 | `and.l d0,$00010001` | C1B9 0001 0001 | `and_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) &= d0;` | 1 | `and.l d0,$FFFF8800` | C1B9 FFFF 8800 | `and_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 &= d0;` | 1 | `and.l d0,$00000001` | C1B8 0001 | `and_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) &= d0;` | 1 | `and.l d0,-(a0)` | C1A0 | `and_l(d0l, *(u32*)(--a0));` |
| l | Dn, Dn | `d0 &= d0l;` | 1 | `and.l d0,d0` | C080 | `and_l(d0l, d0l);` |

### Or — 60 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `or_b(1, d0b);` | 2 | `or.b #$01,d0` | 803C 0001 | — |
| b | (An)+, Dn | `d0 \|= *(u8*)(a0++);` | 1 | `or.b (a0)+,d0` | 8018 | `or_b(*(u8*)(a0++), d0b);` |
| b | (An), Dn | `d0 \|= *(u8*)a0;` | 1 | `or.b (a0),d0` | 8010 | `or_b(*(u8*)a0, d0b);` |
| b | (d16,An), Dn | `d0 \|= *(u8*)(a0 + 1);` | 1 | `or.b 1(a0),d0` | 8028 0001 | `or_b(*(u8*)(a0 + 1), d0b);` |
| b | (d16,PC), Dn | `d0 \|= *(u8*)(pc + 0x00010003);` | 1 | `or.b $00010003(pc),d0` | 803A 0001 | `or_b(*(u8*)(pc + 0x00010003), d0b);` |
| b | (d8,An,Xn), Dn | `d0 \|= *(u8*)(a0 + d0w + 1);` | 1 | `or.b 1(a0,d0.w),d0` | 8030 0001 | `or_b(*(u8*)(a0 + d0w + 1), d0b);` |
| b | (d8,PC,Xn), Dn | `d0 \|= *(u8*)(pc + d0w + 0x00010003);` | 1 | `or.b $00010003(pc,d0.w),d0` | 803B 0001 | `or_b(*(u8*)(pc + d0w + 0x00010003), d0b);` |
| b | (xxx).l, Dn | `d0 \|= *(u8*)0x00010001;` | 1 | `or.b $00010001,d0` | 8039 0001 0001 | `or_b(*(u8*)0x00010001, d0b);` |
| b | (xxx).l, Dn | `d0 \|= *(u8*)abs_l(0xFFFF8800);` | 1 | `or.b $FFFF8800,d0` | 8039 FFFF 8800 | `or_b(*(u8*)abs_l(0xFFFF8800), d0b);` |
| b | (xxx).w, Dn | `d0 \|= *(u8*)1;` | 1 | `or.b $00000001,d0` | 8038 0001 | `or_b(*(u8*)1, d0b);` |
| b | -(An), Dn | `d0 \|= *(u8*)(--a0);` | 1 | `or.b -(a0),d0` | 8020 | `or_b(*(u8*)(--a0), d0b);` |
| b | Dn, (An) | `*(u8*)a0 \|= d0;` | 1 | `or.b d0,(a0)` | 8110 | `or_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) \|= d0;` | 1 | `or.b d0,(a0)+` | 8118 | `or_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) \|= d0;` | 1 | `or.b d0,1(a0)` | 8128 0001 | `or_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) \|= d0;` | 1 | `or.b d0,1(a0,d0.w)` | 8130 0001 | `or_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 \|= d0;` | 1 | `or.b d0,$00010001` | 8139 0001 0001 | `or_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) \|= d0;` | 1 | `or.b d0,$FFFF8800` | 8139 FFFF 8800 | `or_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 \|= d0;` | 1 | `or.b d0,$00000001` | 8138 0001 | `or_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) \|= d0;` | 1 | `or.b d0,-(a0)` | 8120 | `or_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 \|= d0b;` | 1 | `or.b d0,d0` | 8000 | `or_b(d0b, d0b);` |
| w | #imm, Dn | `or_w(1, d0w);` | 2 | `or.w #$0001,d0` | 807C 0001 | — |
| w | (An)+, Dn | `d0 \|= *(u16*)(a0++);` | 1 | `or.w (a0)+,d0` | 8058 | `or_w(*(u16*)(a0++), d0w);` |
| w | (An), Dn | `d0 \|= *(u16*)a0;` | 1 | `or.w (a0),d0` | 8050 | `or_w(*(u16*)a0, d0w);` |
| w | (d16,An), Dn | `d0 \|= *(u16*)(a0 + 1);` | 1 | `or.w 1(a0),d0` | 8068 0001 | `or_w(*(u16*)(a0 + 1), d0w);` |
| w | (d16,PC), Dn | `d0 \|= *(u16*)(pc + 0x00010003);` | 1 | `or.w $00010003(pc),d0` | 807A 0001 | `or_w(*(u16*)(pc + 0x00010003), d0w);` |
| w | (d8,An,Xn), Dn | `d0 \|= *(u16*)(a0 + d0w + 1);` | 1 | `or.w 1(a0,d0.w),d0` | 8070 0001 | `or_w(*(u16*)(a0 + d0w + 1), d0w);` |
| w | (d8,PC,Xn), Dn | `d0 \|= *(u16*)(pc + d0w + 0x00010003);` | 1 | `or.w $00010003(pc,d0.w),d0` | 807B 0001 | `or_w(*(u16*)(pc + d0w + 0x00010003), d0w);` |
| w | (xxx).l, Dn | `d0 \|= *(u16*)0x00010001;` | 1 | `or.w $00010001,d0` | 8079 0001 0001 | `or_w(*(u16*)0x00010001, d0w);` |
| w | (xxx).l, Dn | `d0 \|= *(u16*)abs_l(0xFFFF8800);` | 1 | `or.w $FFFF8800,d0` | 8079 FFFF 8800 | `or_w(*(u16*)abs_l(0xFFFF8800), d0w);` |
| w | (xxx).w, Dn | `d0 \|= *(u16*)1;` | 1 | `or.w $00000001,d0` | 8078 0001 | `or_w(*(u16*)1, d0w);` |
| w | -(An), Dn | `d0 \|= *(u16*)(--a0);` | 1 | `or.w -(a0),d0` | 8060 | `or_w(*(u16*)(--a0), d0w);` |
| w | Dn, (An) | `*(u16*)a0 \|= d0;` | 1 | `or.w d0,(a0)` | 8150 | `or_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) \|= d0;` | 1 | `or.w d0,(a0)+` | 8158 | `or_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) \|= d0;` | 1 | `or.w d0,1(a0)` | 8168 0001 | `or_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) \|= d0;` | 1 | `or.w d0,1(a0,d0.w)` | 8170 0001 | `or_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 \|= d0;` | 1 | `or.w d0,$00010001` | 8179 0001 0001 | `or_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) \|= d0;` | 1 | `or.w d0,$FFFF8800` | 8179 FFFF 8800 | `or_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 \|= d0;` | 1 | `or.w d0,$00000001` | 8178 0001 | `or_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) \|= d0;` | 1 | `or.w d0,-(a0)` | 8160 | `or_w(d0w, *(u16*)(--a0));` |
| w | Dn, Dn | `d0 \|= d0w;` | 1 | `or.w d0,d0` | 8040 | `or_w(d0w, d0w);` |
| l | #imm, Dn | `or_l(0x00010001, d0l);` | 2 | `or.l #$00010001,d0` | 80BC 0001 0001 | — |
| l | (An)+, Dn | `d0 \|= *(u32*)(a0++);` | 1 | `or.l (a0)+,d0` | 8098 | `or_l(*(u32*)(a0++), d0l);` |
| l | (An), Dn | `d0 \|= *(u32*)a0;` | 1 | `or.l (a0),d0` | 8090 | `or_l(*(u32*)a0, d0l);` |
| l | (d16,An), Dn | `d0 \|= *(u32*)(a0 + 1);` | 1 | `or.l 1(a0),d0` | 80A8 0001 | `or_l(*(u32*)(a0 + 1), d0l);` |
| l | (d16,PC), Dn | `d0 \|= *(u32*)(pc + 0x00010003);` | 1 | `or.l $00010003(pc),d0` | 80BA 0001 | `or_l(*(u32*)(pc + 0x00010003), d0l);` |
| l | (d8,An,Xn), Dn | `d0 \|= *(u32*)(a0 + d0w + 1);` | 1 | `or.l 1(a0,d0.w),d0` | 80B0 0001 | `or_l(*(u32*)(a0 + d0w + 1), d0l);` |
| l | (d8,PC,Xn), Dn | `d0 \|= *(u32*)(pc + d0w + 0x00010003);` | 1 | `or.l $00010003(pc,d0.w),d0` | 80BB 0001 | `or_l(*(u32*)(pc + d0w + 0x00010003), d0l);` |
| l | (xxx).l, Dn | `d0 \|= *(u32*)0x00010001;` | 1 | `or.l $00010001,d0` | 80B9 0001 0001 | `or_l(*(u32*)0x00010001, d0l);` |
| l | (xxx).l, Dn | `d0 \|= *(u32*)abs_l(0xFFFF8800);` | 1 | `or.l $FFFF8800,d0` | 80B9 FFFF 8800 | `or_l(*(u32*)abs_l(0xFFFF8800), d0l);` |
| l | (xxx).w, Dn | `d0 \|= *(u32*)1;` | 1 | `or.l $00000001,d0` | 80B8 0001 | `or_l(*(u32*)1, d0l);` |
| l | -(An), Dn | `d0 \|= *(u32*)(--a0);` | 1 | `or.l -(a0),d0` | 80A0 | `or_l(*(u32*)(--a0), d0l);` |
| l | Dn, (An) | `*(u32*)a0 \|= d0;` | 1 | `or.l d0,(a0)` | 8190 | `or_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) \|= d0;` | 1 | `or.l d0,(a0)+` | 8198 | `or_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) \|= d0;` | 1 | `or.l d0,1(a0)` | 81A8 0001 | `or_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) \|= d0;` | 1 | `or.l d0,1(a0,d0.w)` | 81B0 0001 | `or_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 \|= d0;` | 1 | `or.l d0,$00010001` | 81B9 0001 0001 | `or_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) \|= d0;` | 1 | `or.l d0,$FFFF8800` | 81B9 FFFF 8800 | `or_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 \|= d0;` | 1 | `or.l d0,$00000001` | 81B8 0001 | `or_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) \|= d0;` | 1 | `or.l d0,-(a0)` | 81A0 | `or_l(d0l, *(u32*)(--a0));` |
| l | Dn, Dn | `d0 \|= d0l;` | 1 | `or.l d0,d0` | 8080 | `or_l(d0l, d0l);` |

### Eor — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | Dn, (An) | `*(u8*)a0 ^= d0;` | 1 | `eor.b d0,(a0)` | B110 | `eor_b(d0b, *(u8*)a0);` |
| b | Dn, (An)+ | `*(u8*)(a0++) ^= d0;` | 1 | `eor.b d0,(a0)+` | B118 | `eor_b(d0b, *(u8*)(a0++));` |
| b | Dn, (d16,An) | `*(u8*)(a0 + 1) ^= d0;` | 1 | `eor.b d0,1(a0)` | B128 0001 | `eor_b(d0b, *(u8*)(a0 + 1));` |
| b | Dn, (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) ^= d0;` | 1 | `eor.b d0,1(a0,d0.w)` | B130 0001 | `eor_b(d0b, *(u8*)(a0 + d0w + 1));` |
| b | Dn, (xxx).l | `*(u8*)0x00010001 ^= d0;` | 1 | `eor.b d0,$00010001` | B139 0001 0001 | `eor_b(d0b, *(u8*)0x00010001);` |
| b | Dn, (xxx).l | `*(u8*)abs_l(0xFFFF8800) ^= d0;` | 1 | `eor.b d0,$FFFF8800` | B139 FFFF 8800 | `eor_b(d0b, *(u8*)abs_l(0xFFFF8800));` |
| b | Dn, (xxx).w | `*(u8*)1 ^= d0;` | 1 | `eor.b d0,$00000001` | B138 0001 | `eor_b(d0b, *(u8*)1);` |
| b | Dn, -(An) | `*(u8*)(--a0) ^= d0;` | 1 | `eor.b d0,-(a0)` | B120 | `eor_b(d0b, *(u8*)(--a0));` |
| b | Dn, Dn | `d0 ^= d0b;` | 1 | `eor.b d0,d0` | B100 | `eor_b(d0b, d0b);` |
| w | Dn, (An) | `*(u16*)a0 ^= d0;` | 1 | `eor.w d0,(a0)` | B150 | `eor_w(d0w, *(u16*)a0);` |
| w | Dn, (An)+ | `*(u16*)(a0++) ^= d0;` | 1 | `eor.w d0,(a0)+` | B158 | `eor_w(d0w, *(u16*)(a0++));` |
| w | Dn, (d16,An) | `*(u16*)(a0 + 1) ^= d0;` | 1 | `eor.w d0,1(a0)` | B168 0001 | `eor_w(d0w, *(u16*)(a0 + 1));` |
| w | Dn, (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) ^= d0;` | 1 | `eor.w d0,1(a0,d0.w)` | B170 0001 | `eor_w(d0w, *(u16*)(a0 + d0w + 1));` |
| w | Dn, (xxx).l | `*(u16*)0x00010001 ^= d0;` | 1 | `eor.w d0,$00010001` | B179 0001 0001 | `eor_w(d0w, *(u16*)0x00010001);` |
| w | Dn, (xxx).l | `*(u16*)abs_l(0xFFFF8800) ^= d0;` | 1 | `eor.w d0,$FFFF8800` | B179 FFFF 8800 | `eor_w(d0w, *(u16*)abs_l(0xFFFF8800));` |
| w | Dn, (xxx).w | `*(u16*)1 ^= d0;` | 1 | `eor.w d0,$00000001` | B178 0001 | `eor_w(d0w, *(u16*)1);` |
| w | Dn, -(An) | `*(u16*)(--a0) ^= d0;` | 1 | `eor.w d0,-(a0)` | B160 | `eor_w(d0w, *(u16*)(--a0));` |
| w | Dn, Dn | `d0 ^= d0w;` | 1 | `eor.w d0,d0` | B140 | `eor_w(d0w, d0w);` |
| l | Dn, (An) | `*(u32*)a0 ^= d0;` | 1 | `eor.l d0,(a0)` | B190 | `eor_l(d0l, *(u32*)a0);` |
| l | Dn, (An)+ | `*(u32*)(a0++) ^= d0;` | 1 | `eor.l d0,(a0)+` | B198 | `eor_l(d0l, *(u32*)(a0++));` |
| l | Dn, (d16,An) | `*(u32*)(a0 + 1) ^= d0;` | 1 | `eor.l d0,1(a0)` | B1A8 0001 | `eor_l(d0l, *(u32*)(a0 + 1));` |
| l | Dn, (d8,An,Xn) | `*(u32*)(a0 + d0w + 1) ^= d0;` | 1 | `eor.l d0,1(a0,d0.w)` | B1B0 0001 | `eor_l(d0l, *(u32*)(a0 + d0w + 1));` |
| l | Dn, (xxx).l | `*(u32*)0x00010001 ^= d0;` | 1 | `eor.l d0,$00010001` | B1B9 0001 0001 | `eor_l(d0l, *(u32*)0x00010001);` |
| l | Dn, (xxx).l | `*(u32*)abs_l(0xFFFF8800) ^= d0;` | 1 | `eor.l d0,$FFFF8800` | B1B9 FFFF 8800 | `eor_l(d0l, *(u32*)abs_l(0xFFFF8800));` |
| l | Dn, (xxx).w | `*(u32*)1 ^= d0;` | 1 | `eor.l d0,$00000001` | B1B8 0001 | `eor_l(d0l, *(u32*)1);` |
| l | Dn, -(An) | `*(u32*)(--a0) ^= d0;` | 1 | `eor.l d0,-(a0)` | B1A0 | `eor_l(d0l, *(u32*)(--a0));` |
| l | Dn, Dn | `d0 ^= d0l;` | 1 | `eor.l d0,d0` | B180 | `eor_l(d0l, d0l);` |

### Not — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `not_b(*(u8*)a0);` | 2 | `not.b (a0)` | 4610 | — |
| b | (An)+ | `not_b(*(u8*)(a0++));` | 2 | `not.b (a0)+` | 4618 | — |
| b | (d16,An) | `not_b(*(u8*)(a0 + 1));` | 2 | `not.b 1(a0)` | 4628 0001 | — |
| b | (d8,An,Xn) | `not_b(*(u8*)(a0 + d0w + 1));` | 2 | `not.b 1(a0,d0.w)` | 4630 0001 | — |
| b | (xxx).l | `not_b(*(u8*)0x00010001);` | 2 | `not.b $00010001` | 4639 0001 0001 | — |
| b | (xxx).l | `not_b(*(u8*)abs_l(0xFFFF8800));` | 2 | `not.b $FFFF8800` | 4639 FFFF 8800 | — |
| b | (xxx).w | `not_b(*(u8*)1);` | 2 | `not.b $00000001` | 4638 0001 | — |
| b | -(An) | `not_b(*(u8*)(--a0));` | 2 | `not.b -(a0)` | 4620 | — |
| b | Dn | `not_b(d0b);` | 2 | `not.b d0` | 4600 | — |
| w | (An) | `not_w(*(u16*)a0);` | 2 | `not.w (a0)` | 4650 | — |
| w | (An)+ | `not_w(*(u16*)(a0++));` | 2 | `not.w (a0)+` | 4658 | — |
| w | (d16,An) | `not_w(*(u16*)(a0 + 1));` | 2 | `not.w 1(a0)` | 4668 0001 | — |
| w | (d8,An,Xn) | `not_w(*(u16*)(a0 + d0w + 1));` | 2 | `not.w 1(a0,d0.w)` | 4670 0001 | — |
| w | (xxx).l | `not_w(*(u16*)0x00010001);` | 2 | `not.w $00010001` | 4679 0001 0001 | — |
| w | (xxx).l | `not_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `not.w $FFFF8800` | 4679 FFFF 8800 | — |
| w | (xxx).w | `not_w(*(u16*)1);` | 2 | `not.w $00000001` | 4678 0001 | — |
| w | -(An) | `not_w(*(u16*)(--a0));` | 2 | `not.w -(a0)` | 4660 | — |
| w | Dn | `not_w(d0w);` | 2 | `not.w d0` | 4640 | — |
| l | (An) | `not_l(*(u32*)a0);` | 2 | `not.l (a0)` | 4690 | — |
| l | (An)+ | `not_l(*(u32*)(a0++));` | 2 | `not.l (a0)+` | 4698 | — |
| l | (d16,An) | `not_l(*(u32*)(a0 + 1));` | 2 | `not.l 1(a0)` | 46A8 0001 | — |
| l | (d8,An,Xn) | `not_l(*(u32*)(a0 + d0w + 1));` | 2 | `not.l 1(a0,d0.w)` | 46B0 0001 | — |
| l | (xxx).l | `not_l(*(u32*)0x00010001);` | 2 | `not.l $00010001` | 46B9 0001 0001 | — |
| l | (xxx).l | `not_l(*(u32*)abs_l(0xFFFF8800));` | 2 | `not.l $FFFF8800` | 46B9 FFFF 8800 | — |
| l | (xxx).w | `not_l(*(u32*)1);` | 2 | `not.l $00000001` | 46B8 0001 | — |
| l | -(An) | `not_l(*(u32*)(--a0));` | 2 | `not.l -(a0)` | 46A0 | — |
| l | Dn | `not_l(d0l);` | 2 | `not.l d0` | 4680 | — |

### Tst — 27 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `sr = test(*(u8*)a0);` | 2 | `tst.b (a0)` | 4A10 | — |
| b | (An)+ | `sr = test(*(u8*)(a0++));` | 2 | `tst.b (a0)+` | 4A18 | — |
| b | (d16,An) | `sr = test(*(u8*)(a0 + 1));` | 2 | `tst.b 1(a0)` | 4A28 0001 | — |
| b | (d8,An,Xn) | `sr = test(*(u8*)(a0 + d0w + 1));` | 2 | `tst.b 1(a0,d0.w)` | 4A30 0001 | — |
| b | (xxx).l | `sr = test(*(u8*)0x00010001);` | 2 | `tst.b $00010001` | 4A39 0001 0001 | — |
| b | (xxx).l | `sr = test(*(u8*)abs_l(0xFFFF8800));` | 2 | `tst.b $FFFF8800` | 4A39 FFFF 8800 | — |
| b | (xxx).w | `sr = test(*(u8*)1);` | 2 | `tst.b $00000001` | 4A38 0001 | — |
| b | -(An) | `sr = test(*(u8*)(--a0));` | 2 | `tst.b -(a0)` | 4A20 | — |
| b | Dn | `sr = test(d0b);` | 2 | `tst.b d0` | 4A00 | — |
| w | (An) | `sr = test(*(u16*)a0);` | 2 | `tst.w (a0)` | 4A50 | — |
| w | (An)+ | `sr = test(*(u16*)(a0++));` | 2 | `tst.w (a0)+` | 4A58 | — |
| w | (d16,An) | `sr = test(*(u16*)(a0 + 1));` | 2 | `tst.w 1(a0)` | 4A68 0001 | — |
| w | (d8,An,Xn) | `sr = test(*(u16*)(a0 + d0w + 1));` | 2 | `tst.w 1(a0,d0.w)` | 4A70 0001 | — |
| w | (xxx).l | `sr = test(*(u16*)0x00010001);` | 2 | `tst.w $00010001` | 4A79 0001 0001 | — |
| w | (xxx).l | `sr = test(*(u16*)abs_l(0xFFFF8800));` | 2 | `tst.w $FFFF8800` | 4A79 FFFF 8800 | — |
| w | (xxx).w | `sr = test(*(u16*)1);` | 2 | `tst.w $00000001` | 4A78 0001 | — |
| w | -(An) | `sr = test(*(u16*)(--a0));` | 2 | `tst.w -(a0)` | 4A60 | — |
| w | Dn | `sr = test(d0w);` | 2 | `tst.w d0` | 4A40 | — |
| l | (An) | `sr = test(*(u32*)a0);` | 2 | `tst.l (a0)` | 4A90 | — |
| l | (An)+ | `sr = test(*(u32*)(a0++));` | 2 | `tst.l (a0)+` | 4A98 | — |
| l | (d16,An) | `sr = test(*(u32*)(a0 + 1));` | 2 | `tst.l 1(a0)` | 4AA8 0001 | — |
| l | (d8,An,Xn) | `sr = test(*(u32*)(a0 + d0w + 1));` | 2 | `tst.l 1(a0,d0.w)` | 4AB0 0001 | — |
| l | (xxx).l | `sr = test(*(u32*)0x00010001);` | 2 | `tst.l $00010001` | 4AB9 0001 0001 | — |
| l | (xxx).l | `sr = test(*(u32*)abs_l(0xFFFF8800));` | 2 | `tst.l $FFFF8800` | 4AB9 FFFF 8800 | — |
| l | (xxx).w | `sr = test(*(u32*)1);` | 2 | `tst.l $00000001` | 4AB8 0001 | — |
| l | -(An) | `sr = test(*(u32*)(--a0));` | 2 | `tst.l -(a0)` | 4AA0 | — |
| l | Dn | `sr = test(d0l);` | 2 | `tst.l d0` | 4A80 | — |

### Tas — 9 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `tas(*(u8*)a0);` | 2 | `tas.b (a0)` | 4AD0 | — |
| b | (An)+ | `tas(*(u8*)(a0++));` | 2 | `tas.b (a0)+` | 4AD8 | — |
| b | (d16,An) | `tas(*(u8*)(a0 + 1));` | 2 | `tas.b 1(a0)` | 4AE8 0001 | — |
| b | (d8,An,Xn) | `tas(*(u8*)(a0 + d0w + 1));` | 2 | `tas.b 1(a0,d0.w)` | 4AF0 0001 | — |
| b | (xxx).l | `tas(*(u8*)0x00010001);` | 2 | `tas.b $00010001` | 4AF9 0001 0001 | — |
| b | (xxx).l | `tas(*(u8*)abs_l(0xFFFF8800));` | 2 | `tas.b $FFFF8800` | 4AF9 FFFF 8800 | — |
| b | (xxx).w | `tas(*(u8*)1);` | 2 | `tas.b $00000001` | 4AF8 0001 | — |
| b | -(An) | `tas(*(u8*)(--a0));` | 2 | `tas.b -(a0)` | 4AE0 | — |
| b | Dn | `tas(d0b);` | 2 | `tas.b d0` | 4AC0 | — |

### Asl — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `asl_b(8, d0b);` | 2 | `asl.b #8,d0` | E100 | — |
| b | Dn, Dn | `asl_b(d0l, d0b);` | 2 | `asl.b d0,d0` | E120 | — |
| w | #imm, Dn | `asl_w(8, d0w);` | 2 | `asl.w #8,d0` | E140 | — |
| w | (An) | `*(s16*)a0 <<= 1;` | 1 | `asl.w (a0)` | E1D0 | `asl_w(*(u16*)a0);` |
| w | (An)+ | `*(s16*)(a0++) <<= 1;` | 1 | `asl.w (a0)+` | E1D8 | `asl_w(*(u16*)(a0++));` |
| w | (d16,An) | `*(s16*)(a0 + 1) <<= 1;` | 1 | `asl.w 1(a0)` | E1E8 0001 | `asl_w(*(u16*)(a0 + 1));` |
| w | (d8,An,Xn) | `*(s16*)(a0 + d0w + 1) <<= 1;` | 1 | `asl.w 1(a0,d0.w)` | E1F0 0001 | `asl_w(*(u16*)(a0 + d0w + 1));` |
| w | (xxx).l | `*(s16*)0x00010001 <<= 1;` | 1 | `asl.w $00010001` | E1F9 0001 0001 | `asl_w(*(u16*)0x00010001);` |
| w | (xxx).l | `*(s16*)abs_l(0xFFFF8800) <<= 1;` | 1 | `asl.w $FFFF8800` | E1F9 FFFF 8800 | `asl_w(*(u16*)abs_l(0xFFFF8800));` |
| w | (xxx).w | `*(s16*)1 <<= 1;` | 1 | `asl.w $00000001` | E1F8 0001 | `asl_w(*(u16*)1);` |
| w | -(An) | `*(s16*)(--a0) <<= 1;` | 1 | `asl.w -(a0)` | E1E0 | `asl_w(*(u16*)(--a0));` |
| w | Dn, Dn | `asl_w(d0l, d0w);` | 2 | `asl.w d0,d0` | E160 | — |
| l | #imm, Dn | `asl_l(8, d0l);` | 2 | `asl.l #8,d0` | E180 | — |
| l | Dn, Dn | `asl_l(d0l, d0l);` | 2 | `asl.l d0,d0` | E1A0 | — |

### Asr — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `asr_b(8, d0b);` | 2 | `asr.b #8,d0` | E000 | — |
| b | Dn, Dn | `asr_b(d0l, d0b);` | 2 | `asr.b d0,d0` | E020 | — |
| w | #imm, Dn | `asr_w(8, d0w);` | 2 | `asr.w #8,d0` | E040 | — |
| w | (An) | `*(s16*)a0 >>= 1;` | 1 | `asr.w (a0)` | E0D0 | `asr_w(*(u16*)a0);` |
| w | (An)+ | `*(s16*)(a0++) >>= 1;` | 1 | `asr.w (a0)+` | E0D8 | `asr_w(*(u16*)(a0++));` |
| w | (d16,An) | `*(s16*)(a0 + 1) >>= 1;` | 1 | `asr.w 1(a0)` | E0E8 0001 | `asr_w(*(u16*)(a0 + 1));` |
| w | (d8,An,Xn) | `*(s16*)(a0 + d0w + 1) >>= 1;` | 1 | `asr.w 1(a0,d0.w)` | E0F0 0001 | `asr_w(*(u16*)(a0 + d0w + 1));` |
| w | (xxx).l | `*(s16*)0x00010001 >>= 1;` | 1 | `asr.w $00010001` | E0F9 0001 0001 | `asr_w(*(u16*)0x00010001);` |
| w | (xxx).l | `*(s16*)abs_l(0xFFFF8800) >>= 1;` | 1 | `asr.w $FFFF8800` | E0F9 FFFF 8800 | `asr_w(*(u16*)abs_l(0xFFFF8800));` |
| w | (xxx).w | `*(s16*)1 >>= 1;` | 1 | `asr.w $00000001` | E0F8 0001 | `asr_w(*(u16*)1);` |
| w | -(An) | `*(s16*)(--a0) >>= 1;` | 1 | `asr.w -(a0)` | E0E0 | `asr_w(*(u16*)(--a0));` |
| w | Dn, Dn | `asr_w(d0l, d0w);` | 2 | `asr.w d0,d0` | E060 | — |
| l | #imm, Dn | `asr_l(8, d0l);` | 2 | `asr.l #8,d0` | E080 | — |
| l | Dn, Dn | `asr_l(d0l, d0l);` | 2 | `asr.l d0,d0` | E0A0 | — |

### Lsl — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `d0b <<= 8;` | 1 | `lsl.b #8,d0` | E108 | `lsl_b(8, d0b);` |
| b | Dn, Dn | `d0b <<= d0l;` | 1 | `lsl.b d0,d0` | E128 | `lsl_b(d0l, d0b);` |
| w | #imm, Dn | `d0w <<= 8;` | 1 | `lsl.w #8,d0` | E148 | `lsl_w(8, d0w);` |
| w | (An) | `*(u16*)a0 <<= 1;` | 1 | `lsl.w (a0)` | E3D0 | `lsl_w(*(u16*)a0);` |
| w | (An)+ | `*(u16*)(a0++) <<= 1;` | 1 | `lsl.w (a0)+` | E3D8 | `lsl_w(*(u16*)(a0++));` |
| w | (d16,An) | `*(u16*)(a0 + 1) <<= 1;` | 1 | `lsl.w 1(a0)` | E3E8 0001 | `lsl_w(*(u16*)(a0 + 1));` |
| w | (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) <<= 1;` | 1 | `lsl.w 1(a0,d0.w)` | E3F0 0001 | `lsl_w(*(u16*)(a0 + d0w + 1));` |
| w | (xxx).l | `*(u16*)0x00010001 <<= 1;` | 1 | `lsl.w $00010001` | E3F9 0001 0001 | `lsl_w(*(u16*)0x00010001);` |
| w | (xxx).l | `*(u16*)abs_l(0xFFFF8800) <<= 1;` | 1 | `lsl.w $FFFF8800` | E3F9 FFFF 8800 | `lsl_w(*(u16*)abs_l(0xFFFF8800));` |
| w | (xxx).w | `*(u16*)1 <<= 1;` | 1 | `lsl.w $00000001` | E3F8 0001 | `lsl_w(*(u16*)1);` |
| w | -(An) | `*(u16*)(--a0) <<= 1;` | 1 | `lsl.w -(a0)` | E3E0 | `lsl_w(*(u16*)(--a0));` |
| w | Dn, Dn | `d0w <<= d0l;` | 1 | `lsl.w d0,d0` | E168 | `lsl_w(d0l, d0w);` |
| l | #imm, Dn | `d0l <<= 8;` | 1 | `lsl.l #8,d0` | E188 | `lsl_l(8, d0l);` |
| l | Dn, Dn | `d0l <<= d0l;` | 1 | `lsl.l d0,d0` | E1A8 | `lsl_l(d0l, d0l);` |

### Lsr — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `d0b >>= 8;` | 1 | `lsr.b #8,d0` | E008 | `lsr_b(8, d0b);` |
| b | Dn, Dn | `d0b >>= d0l;` | 1 | `lsr.b d0,d0` | E028 | `lsr_b(d0l, d0b);` |
| w | #imm, Dn | `d0w >>= 8;` | 1 | `lsr.w #8,d0` | E048 | `lsr_w(8, d0w);` |
| w | (An) | `*(u16*)a0 >>= 1;` | 1 | `lsr.w (a0)` | E2D0 | `lsr_w(*(u16*)a0);` |
| w | (An)+ | `*(u16*)(a0++) >>= 1;` | 1 | `lsr.w (a0)+` | E2D8 | `lsr_w(*(u16*)(a0++));` |
| w | (d16,An) | `*(u16*)(a0 + 1) >>= 1;` | 1 | `lsr.w 1(a0)` | E2E8 0001 | `lsr_w(*(u16*)(a0 + 1));` |
| w | (d8,An,Xn) | `*(u16*)(a0 + d0w + 1) >>= 1;` | 1 | `lsr.w 1(a0,d0.w)` | E2F0 0001 | `lsr_w(*(u16*)(a0 + d0w + 1));` |
| w | (xxx).l | `*(u16*)0x00010001 >>= 1;` | 1 | `lsr.w $00010001` | E2F9 0001 0001 | `lsr_w(*(u16*)0x00010001);` |
| w | (xxx).l | `*(u16*)abs_l(0xFFFF8800) >>= 1;` | 1 | `lsr.w $FFFF8800` | E2F9 FFFF 8800 | `lsr_w(*(u16*)abs_l(0xFFFF8800));` |
| w | (xxx).w | `*(u16*)1 >>= 1;` | 1 | `lsr.w $00000001` | E2F8 0001 | `lsr_w(*(u16*)1);` |
| w | -(An) | `*(u16*)(--a0) >>= 1;` | 1 | `lsr.w -(a0)` | E2E0 | `lsr_w(*(u16*)(--a0));` |
| w | Dn, Dn | `d0w >>= d0l;` | 1 | `lsr.w d0,d0` | E068 | `lsr_w(d0l, d0w);` |
| l | #imm, Dn | `d0l >>= 8;` | 1 | `lsr.l #8,d0` | E088 | `lsr_l(8, d0l);` |
| l | Dn, Dn | `d0l >>= d0l;` | 1 | `lsr.l d0,d0` | E0A8 | `lsr_l(d0l, d0l);` |

### Rol — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `rol_b(8, d0b);` | 2 | `rol.b #8,d0` | E118 | — |
| b | Dn, Dn | `rol_b(d0l, d0b);` | 2 | `rol.b d0,d0` | E138 | — |
| w | #imm, Dn | `rol_w(8, d0w);` | 2 | `rol.w #8,d0` | E158 | — |
| w | (An) | `rol_w(*(u16*)a0);` | 2 | `rol.w (a0)` | E7D0 | — |
| w | (An)+ | `rol_w(*(u16*)(a0++));` | 2 | `rol.w (a0)+` | E7D8 | — |
| w | (d16,An) | `rol_w(*(u16*)(a0 + 1));` | 2 | `rol.w 1(a0)` | E7E8 0001 | — |
| w | (d8,An,Xn) | `rol_w(*(u16*)(a0 + d0w + 1));` | 2 | `rol.w 1(a0,d0.w)` | E7F0 0001 | — |
| w | (xxx).l | `rol_w(*(u16*)0x00010001);` | 2 | `rol.w $00010001` | E7F9 0001 0001 | — |
| w | (xxx).l | `rol_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `rol.w $FFFF8800` | E7F9 FFFF 8800 | — |
| w | (xxx).w | `rol_w(*(u16*)1);` | 2 | `rol.w $00000001` | E7F8 0001 | — |
| w | -(An) | `rol_w(*(u16*)(--a0));` | 2 | `rol.w -(a0)` | E7E0 | — |
| w | Dn, Dn | `rol_w(d0l, d0w);` | 2 | `rol.w d0,d0` | E178 | — |
| l | #imm, Dn | `rol_l(8, d0l);` | 2 | `rol.l #8,d0` | E198 | — |
| l | Dn, Dn | `rol_l(d0l, d0l);` | 2 | `rol.l d0,d0` | E1B8 | — |

### Ror — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `ror_b(8, d0b);` | 2 | `ror.b #8,d0` | E018 | — |
| b | Dn, Dn | `ror_b(d0l, d0b);` | 2 | `ror.b d0,d0` | E038 | — |
| w | #imm, Dn | `ror_w(8, d0w);` | 2 | `ror.w #8,d0` | E058 | — |
| w | (An) | `ror_w(*(u16*)a0);` | 2 | `ror.w (a0)` | E6D0 | — |
| w | (An)+ | `ror_w(*(u16*)(a0++));` | 2 | `ror.w (a0)+` | E6D8 | — |
| w | (d16,An) | `ror_w(*(u16*)(a0 + 1));` | 2 | `ror.w 1(a0)` | E6E8 0001 | — |
| w | (d8,An,Xn) | `ror_w(*(u16*)(a0 + d0w + 1));` | 2 | `ror.w 1(a0,d0.w)` | E6F0 0001 | — |
| w | (xxx).l | `ror_w(*(u16*)0x00010001);` | 2 | `ror.w $00010001` | E6F9 0001 0001 | — |
| w | (xxx).l | `ror_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `ror.w $FFFF8800` | E6F9 FFFF 8800 | — |
| w | (xxx).w | `ror_w(*(u16*)1);` | 2 | `ror.w $00000001` | E6F8 0001 | — |
| w | -(An) | `ror_w(*(u16*)(--a0));` | 2 | `ror.w -(a0)` | E6E0 | — |
| w | Dn, Dn | `ror_w(d0l, d0w);` | 2 | `ror.w d0,d0` | E078 | — |
| l | #imm, Dn | `ror_l(8, d0l);` | 2 | `ror.l #8,d0` | E098 | — |
| l | Dn, Dn | `ror_l(d0l, d0l);` | 2 | `ror.l d0,d0` | E0B8 | — |

### Roxl — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `roxl_b(8, d0b);` | 2 | `roxl.b #8,d0` | E110 | — |
| b | Dn, Dn | `roxl_b(d0l, d0b);` | 2 | `roxl.b d0,d0` | E130 | — |
| w | #imm, Dn | `roxl_w(8, d0w);` | 2 | `roxl.w #8,d0` | E150 | — |
| w | (An) | `roxl_w(*(u16*)a0);` | 2 | `roxl.w (a0)` | E5D0 | — |
| w | (An)+ | `roxl_w(*(u16*)(a0++));` | 2 | `roxl.w (a0)+` | E5D8 | — |
| w | (d16,An) | `roxl_w(*(u16*)(a0 + 1));` | 2 | `roxl.w 1(a0)` | E5E8 0001 | — |
| w | (d8,An,Xn) | `roxl_w(*(u16*)(a0 + d0w + 1));` | 2 | `roxl.w 1(a0,d0.w)` | E5F0 0001 | — |
| w | (xxx).l | `roxl_w(*(u16*)0x00010001);` | 2 | `roxl.w $00010001` | E5F9 0001 0001 | — |
| w | (xxx).l | `roxl_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `roxl.w $FFFF8800` | E5F9 FFFF 8800 | — |
| w | (xxx).w | `roxl_w(*(u16*)1);` | 2 | `roxl.w $00000001` | E5F8 0001 | — |
| w | -(An) | `roxl_w(*(u16*)(--a0));` | 2 | `roxl.w -(a0)` | E5E0 | — |
| w | Dn, Dn | `roxl_w(d0l, d0w);` | 2 | `roxl.w d0,d0` | E170 | — |
| l | #imm, Dn | `roxl_l(8, d0l);` | 2 | `roxl.l #8,d0` | E190 | — |
| l | Dn, Dn | `roxl_l(d0l, d0l);` | 2 | `roxl.l d0,d0` | E1B0 | — |

### Roxr — 14 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, Dn | `roxr_b(8, d0b);` | 2 | `roxr.b #8,d0` | E010 | — |
| b | Dn, Dn | `roxr_b(d0l, d0b);` | 2 | `roxr.b d0,d0` | E030 | — |
| w | #imm, Dn | `roxr_w(8, d0w);` | 2 | `roxr.w #8,d0` | E050 | — |
| w | (An) | `roxr_w(*(u16*)a0);` | 2 | `roxr.w (a0)` | E4D0 | — |
| w | (An)+ | `roxr_w(*(u16*)(a0++));` | 2 | `roxr.w (a0)+` | E4D8 | — |
| w | (d16,An) | `roxr_w(*(u16*)(a0 + 1));` | 2 | `roxr.w 1(a0)` | E4E8 0001 | — |
| w | (d8,An,Xn) | `roxr_w(*(u16*)(a0 + d0w + 1));` | 2 | `roxr.w 1(a0,d0.w)` | E4F0 0001 | — |
| w | (xxx).l | `roxr_w(*(u16*)0x00010001);` | 2 | `roxr.w $00010001` | E4F9 0001 0001 | — |
| w | (xxx).l | `roxr_w(*(u16*)abs_l(0xFFFF8800));` | 2 | `roxr.w $FFFF8800` | E4F9 FFFF 8800 | — |
| w | (xxx).w | `roxr_w(*(u16*)1);` | 2 | `roxr.w $00000001` | E4F8 0001 | — |
| w | -(An) | `roxr_w(*(u16*)(--a0));` | 2 | `roxr.w -(a0)` | E4E0 | — |
| w | Dn, Dn | `roxr_w(d0l, d0w);` | 2 | `roxr.w d0,d0` | E070 | — |
| l | #imm, Dn | `roxr_l(8, d0l);` | 2 | `roxr.l #8,d0` | E090 | — |
| l | Dn, Dn | `roxr_l(d0l, d0l);` | 2 | `roxr.l d0,d0` | E0B0 | — |

### Btst — 23 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `btst(1, *(u8*)a0);` | 2 | `btst.b #1,(a0)` | 0810 0001 | — |
| b | #imm, (An)+ | `btst(1, *(u8*)(a0++));` | 2 | `btst.b #1,(a0)+` | 0818 0001 | — |
| b | #imm, (d16,An) | `btst(1, *(u8*)(a0 + 1));` | 2 | `btst.b #1,1(a0)` | 0828 0001 0001 | — |
| b | #imm, (d16,PC) | `btst(1, *(u8*)(pc + 0x00010005));` | 2 | `btst.b #1,$00010005(pc)` | 083A 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `btst(1, *(u8*)(a0 + d0w + 1));` | 2 | `btst.b #1,1(a0,d0.w)` | 0830 0001 0001 | — |
| b | #imm, (d8,PC,Xn) | `btst(1, *(u8*)(pc + d0w + 0x00010005));` | 2 | `btst.b #1,$00010005(pc,d0.w)` | 083B 0001 0001 | — |
| b | #imm, (xxx).l | `btst(1, *(u8*)0x00010001);` | 2 | `btst.b #1,$00010001` | 0839 0001 0001 0001 | — |
| b | #imm, (xxx).l | `btst(0, *(u8*)abs_l(0));` | 2 | `btst.b #0,$00000000` | 0839 0000 0000 0000 | — |
| b | #imm, (xxx).w | `btst(1, *(u8*)1);` | 2 | `btst.b #1,$00000001` | 0838 0001 0001 | — |
| b | #imm, -(An) | `btst(1, *(u8*)(--a0));` | 2 | `btst.b #1,-(a0)` | 0820 0001 | — |
| b | Dn, #imm | `btst(d0l, 1);` | 2 | `btst.b d0,#$01` | 013C 0001 | — |
| b | Dn, (An) | `btst(d0l, *(u8*)a0);` | 2 | `btst.b d0,(a0)` | 0110 | — |
| b | Dn, (An)+ | `btst(d0l, *(u8*)(a0++));` | 2 | `btst.b d0,(a0)+` | 0118 | — |
| b | Dn, (d16,An) | `btst(d0l, *(u8*)(a0 + 1));` | 2 | `btst.b d0,1(a0)` | 0128 0001 | — |
| b | Dn, (d16,PC) | `btst(d0l, *(u8*)(pc + 0x00010003));` | 2 | `btst.b d0,$00010003(pc)` | 013A 0001 | — |
| b | Dn, (d8,An,Xn) | `btst(d0l, *(u8*)(a0 + d0w + 1));` | 2 | `btst.b d0,1(a0,d0.w)` | 0130 0001 | — |
| b | Dn, (d8,PC,Xn) | `btst(d0l, *(u8*)(pc + d0w + 0x00010003));` | 2 | `btst.b d0,$00010003(pc,d0.w)` | 013B 0001 | — |
| b | Dn, (xxx).l | `btst(d0l, *(u8*)0x00010001);` | 2 | `btst.b d0,$00010001` | 0139 0001 0001 | — |
| b | Dn, (xxx).l | `btst(d0l, *(u8*)abs_l(0xFFFF8800));` | 2 | `btst.b d0,$FFFF8800` | 0139 FFFF 8800 | — |
| b | Dn, (xxx).w | `btst(d0l, *(u8*)1);` | 2 | `btst.b d0,$00000001` | 0138 0001 | — |
| b | Dn, -(An) | `btst(d0l, *(u8*)(--a0));` | 2 | `btst.b d0,-(a0)` | 0120 | — |
| l | #imm, Dn | `btst(1, d0l);` | 2 | `btst.l #1,d0` | 0800 0001 | — |
| l | Dn, Dn | `btst(d0l, d0l);` | 2 | `btst.l d0,d0` | 0100 | — |

### Bchg — 18 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `bchg(1, *(u8*)a0);` | 2 | `bchg.b #1,(a0)` | 0850 0001 | — |
| b | #imm, (An)+ | `bchg(1, *(u8*)(a0++));` | 2 | `bchg.b #1,(a0)+` | 0858 0001 | — |
| b | #imm, (d16,An) | `bchg(1, *(u8*)(a0 + 1));` | 2 | `bchg.b #1,1(a0)` | 0868 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `bchg(1, *(u8*)(a0 + d0w + 1));` | 2 | `bchg.b #1,1(a0,d0.w)` | 0870 0001 0001 | — |
| b | #imm, (xxx).l | `bchg(1, *(u8*)0x00010001);` | 2 | `bchg.b #1,$00010001` | 0879 0001 0001 0001 | — |
| b | #imm, (xxx).l | `bchg(0, *(u8*)abs_l(0));` | 2 | `bchg.b #0,$00000000` | 0879 0000 0000 0000 | — |
| b | #imm, (xxx).w | `bchg(1, *(u8*)1);` | 2 | `bchg.b #1,$00000001` | 0878 0001 0001 | — |
| b | #imm, -(An) | `bchg(1, *(u8*)(--a0));` | 2 | `bchg.b #1,-(a0)` | 0860 0001 | — |
| b | Dn, (An) | `bchg(d0l, *(u8*)a0);` | 2 | `bchg.b d0,(a0)` | 0150 | — |
| b | Dn, (An)+ | `bchg(d0l, *(u8*)(a0++));` | 2 | `bchg.b d0,(a0)+` | 0158 | — |
| b | Dn, (d16,An) | `bchg(d0l, *(u8*)(a0 + 1));` | 2 | `bchg.b d0,1(a0)` | 0168 0001 | — |
| b | Dn, (d8,An,Xn) | `bchg(d0l, *(u8*)(a0 + d0w + 1));` | 2 | `bchg.b d0,1(a0,d0.w)` | 0170 0001 | — |
| b | Dn, (xxx).l | `bchg(d0l, *(u8*)0x00010001);` | 2 | `bchg.b d0,$00010001` | 0179 0001 0001 | — |
| b | Dn, (xxx).l | `bchg(d0l, *(u8*)abs_l(0xFFFF8800));` | 2 | `bchg.b d0,$FFFF8800` | 0179 FFFF 8800 | — |
| b | Dn, (xxx).w | `bchg(d0l, *(u8*)1);` | 2 | `bchg.b d0,$00000001` | 0178 0001 | — |
| b | Dn, -(An) | `bchg(d0l, *(u8*)(--a0));` | 2 | `bchg.b d0,-(a0)` | 0160 | — |
| l | #imm, Dn | `bchg(1, d0l);` | 2 | `bchg.l #1,d0` | 0840 0001 | — |
| l | Dn, Dn | `bchg(d0l, d0l);` | 2 | `bchg.l d0,d0` | 0140 | — |

### Bclr — 18 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `bclr(1, *(u8*)a0);` | 2 | `bclr.b #1,(a0)` | 0890 0001 | — |
| b | #imm, (An)+ | `bclr(1, *(u8*)(a0++));` | 2 | `bclr.b #1,(a0)+` | 0898 0001 | — |
| b | #imm, (d16,An) | `bclr(1, *(u8*)(a0 + 1));` | 2 | `bclr.b #1,1(a0)` | 08A8 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `bclr(1, *(u8*)(a0 + d0w + 1));` | 2 | `bclr.b #1,1(a0,d0.w)` | 08B0 0001 0001 | — |
| b | #imm, (xxx).l | `bclr(1, *(u8*)0x00010001);` | 2 | `bclr.b #1,$00010001` | 08B9 0001 0001 0001 | — |
| b | #imm, (xxx).l | `bclr(0, *(u8*)abs_l(0));` | 2 | `bclr.b #0,$00000000` | 08B9 0000 0000 0000 | — |
| b | #imm, (xxx).w | `bclr(1, *(u8*)1);` | 2 | `bclr.b #1,$00000001` | 08B8 0001 0001 | — |
| b | #imm, -(An) | `bclr(1, *(u8*)(--a0));` | 2 | `bclr.b #1,-(a0)` | 08A0 0001 | — |
| b | Dn, (An) | `bclr(d0l, *(u8*)a0);` | 2 | `bclr.b d0,(a0)` | 0190 | — |
| b | Dn, (An)+ | `bclr(d0l, *(u8*)(a0++));` | 2 | `bclr.b d0,(a0)+` | 0198 | — |
| b | Dn, (d16,An) | `bclr(d0l, *(u8*)(a0 + 1));` | 2 | `bclr.b d0,1(a0)` | 01A8 0001 | — |
| b | Dn, (d8,An,Xn) | `bclr(d0l, *(u8*)(a0 + d0w + 1));` | 2 | `bclr.b d0,1(a0,d0.w)` | 01B0 0001 | — |
| b | Dn, (xxx).l | `bclr(d0l, *(u8*)0x00010001);` | 2 | `bclr.b d0,$00010001` | 01B9 0001 0001 | — |
| b | Dn, (xxx).l | `bclr(d0l, *(u8*)abs_l(0xFFFF8800));` | 2 | `bclr.b d0,$FFFF8800` | 01B9 FFFF 8800 | — |
| b | Dn, (xxx).w | `bclr(d0l, *(u8*)1);` | 2 | `bclr.b d0,$00000001` | 01B8 0001 | — |
| b | Dn, -(An) | `bclr(d0l, *(u8*)(--a0));` | 2 | `bclr.b d0,-(a0)` | 01A0 | — |
| l | #imm, Dn | `bclr(1, d0l);` | 2 | `bclr.l #1,d0` | 0880 0001 | — |
| l | Dn, Dn | `bclr(d0l, d0l);` | 2 | `bclr.l d0,d0` | 0180 | — |

### Bset — 18 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | #imm, (An) | `bset(1, *(u8*)a0);` | 2 | `bset.b #1,(a0)` | 08D0 0001 | — |
| b | #imm, (An)+ | `bset(1, *(u8*)(a0++));` | 2 | `bset.b #1,(a0)+` | 08D8 0001 | — |
| b | #imm, (d16,An) | `bset(1, *(u8*)(a0 + 1));` | 2 | `bset.b #1,1(a0)` | 08E8 0001 0001 | — |
| b | #imm, (d8,An,Xn) | `bset(1, *(u8*)(a0 + d0w + 1));` | 2 | `bset.b #1,1(a0,d0.w)` | 08F0 0001 0001 | — |
| b | #imm, (xxx).l | `bset(1, *(u8*)0x00010001);` | 2 | `bset.b #1,$00010001` | 08F9 0001 0001 0001 | — |
| b | #imm, (xxx).l | `bset(0, *(u8*)abs_l(0));` | 2 | `bset.b #0,$00000000` | 08F9 0000 0000 0000 | — |
| b | #imm, (xxx).w | `bset(1, *(u8*)1);` | 2 | `bset.b #1,$00000001` | 08F8 0001 0001 | — |
| b | #imm, -(An) | `bset(1, *(u8*)(--a0));` | 2 | `bset.b #1,-(a0)` | 08E0 0001 | — |
| b | Dn, (An) | `bset(d0l, *(u8*)a0);` | 2 | `bset.b d0,(a0)` | 01D0 | — |
| b | Dn, (An)+ | `bset(d0l, *(u8*)(a0++));` | 2 | `bset.b d0,(a0)+` | 01D8 | — |
| b | Dn, (d16,An) | `bset(d0l, *(u8*)(a0 + 1));` | 2 | `bset.b d0,1(a0)` | 01E8 0001 | — |
| b | Dn, (d8,An,Xn) | `bset(d0l, *(u8*)(a0 + d0w + 1));` | 2 | `bset.b d0,1(a0,d0.w)` | 01F0 0001 | — |
| b | Dn, (xxx).l | `bset(d0l, *(u8*)0x00010001);` | 2 | `bset.b d0,$00010001` | 01F9 0001 0001 | — |
| b | Dn, (xxx).l | `bset(d0l, *(u8*)abs_l(0xFFFF8800));` | 2 | `bset.b d0,$FFFF8800` | 01F9 FFFF 8800 | — |
| b | Dn, (xxx).w | `bset(d0l, *(u8*)1);` | 2 | `bset.b d0,$00000001` | 01F8 0001 | — |
| b | Dn, -(An) | `bset(d0l, *(u8*)(--a0));` | 2 | `bset.b d0,-(a0)` | 01E0 | — |
| l | #imm, Dn | `bset(1, d0l);` | 2 | `bset.l #1,d0` | 08C0 0001 | — |
| l | Dn, Dn | `bset(d0l, d0l);` | 2 | `bset.l d0,d0` | 01C0 | — |

### Bcc — 28 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | — | `if (sr.cc) goto L_00010003;` | 2 | `bcc.w $00010003` | 6400 0001 | — |
| w | — | `if (sr.cs) goto L_00010003;` | 2 | `bcs.w $00010003` | 6500 0001 | — |
| w | — | `if (sr.eq) goto L_00010003;` | 2 | `beq.w $00010003` | 6700 0001 | — |
| w | — | `if (sr.ge) goto L_00010003;` | 2 | `bge.w $00010003` | 6C00 0001 | — |
| w | — | `if (sr.gt) goto L_00010003;` | 2 | `bgt.w $00010003` | 6E00 0001 | — |
| w | — | `if (sr.hi) goto L_00010003;` | 2 | `bhi.w $00010003` | 6200 0001 | — |
| w | — | `if (sr.le) goto L_00010003;` | 2 | `ble.w $00010003` | 6F00 0001 | — |
| w | — | `if (sr.ls) goto L_00010003;` | 2 | `bls.w $00010003` | 6300 0001 | — |
| w | — | `if (sr.lt) goto L_00010003;` | 2 | `blt.w $00010003` | 6D00 0001 | — |
| w | — | `if (sr.mi) goto L_00010003;` | 2 | `bmi.w $00010003` | 6B00 0001 | — |
| w | — | `if (sr.ne) goto L_00010003;` | 2 | `bne.w $00010003` | 6600 0001 | — |
| w | — | `if (sr.pl) goto L_00010003;` | 2 | `bpl.w $00010003` | 6A00 0001 | — |
| w | — | `if (sr.vc) goto L_00010003;` | 2 | `bvc.w $00010003` | 6800 0001 | — |
| w | — | `if (sr.vs) goto L_00010003;` | 2 | `bvs.w $00010003` | 6900 0001 | — |
| s | — | `if (sr.cc) goto.s L_00010003;` | 2 | `bcc.s $00010003` | 6401 | — |
| s | — | `if (sr.cs) goto.s L_00010003;` | 2 | `bcs.s $00010003` | 6501 | — |
| s | — | `if (sr.eq) goto.s L_00010003;` | 2 | `beq.s $00010003` | 6701 | — |
| s | — | `if (sr.ge) goto.s L_00010003;` | 2 | `bge.s $00010003` | 6C01 | — |
| s | — | `if (sr.gt) goto.s L_00010003;` | 2 | `bgt.s $00010003` | 6E01 | — |
| s | — | `if (sr.hi) goto.s L_00010003;` | 2 | `bhi.s $00010003` | 6201 | — |
| s | — | `if (sr.le) goto.s L_00010003;` | 2 | `ble.s $00010003` | 6F01 | — |
| s | — | `if (sr.ls) goto.s L_00010003;` | 2 | `bls.s $00010003` | 6301 | — |
| s | — | `if (sr.lt) goto.s L_00010003;` | 2 | `blt.s $00010003` | 6D01 | — |
| s | — | `if (sr.mi) goto.s L_00010003;` | 2 | `bmi.s $00010003` | 6B01 | — |
| s | — | `if (sr.ne) goto.s L_00010003;` | 2 | `bne.s $00010003` | 6601 | — |
| s | — | `if (sr.pl) goto.s L_00010003;` | 2 | `bpl.s $00010003` | 6A01 | — |
| s | — | `if (sr.vc) goto.s L_00010003;` | 2 | `bvc.s $00010003` | 6801 | — |
| s | — | `if (sr.vs) goto.s L_00010003;` | 2 | `bvs.s $00010003` | 6901 | — |

### Bra — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | — | `goto L_00010003;` | 2 | `bra.w $00010003` | 6000 0001 | — |
| s | — | `goto.s L_00010003;` | 2 | `bra.s $00010003` | 6001 | — |

### Bsr — 2 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | — | `bsr_w(L_00010003);` | 2 | `bsr.w $00010003` | 6100 0001 | — |
| s | — | `bsr_s(L_00010003);` | 2 | `bsr.s $00010003` | 6101 | — |

### Dbcc — 16 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | Dn | `dbranch(d0w, sr.cc, L_00010003);` | 2 | `dbcc d0,$00010003` | 54C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.cs, L_00010003);` | 2 | `dbcs d0,$00010003` | 55C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.eq, L_00010003);` | 2 | `dbeq d0,$00010003` | 57C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.f, L_00010003);` | 2 | `dbf d0,$00010003` | 51C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.ge, L_00010003);` | 2 | `dbge d0,$00010003` | 5CC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.gt, L_00010003);` | 2 | `dbgt d0,$00010003` | 5EC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.hi, L_00010003);` | 2 | `dbhi d0,$00010003` | 52C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.le, L_00010003);` | 2 | `dble d0,$00010003` | 5FC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.ls, L_00010003);` | 2 | `dbls d0,$00010003` | 53C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.lt, L_00010003);` | 2 | `dblt d0,$00010003` | 5DC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.mi, L_00010003);` | 2 | `dbmi d0,$00010003` | 5BC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.ne, L_00010003);` | 2 | `dbne d0,$00010003` | 56C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.pl, L_00010003);` | 2 | `dbpl d0,$00010003` | 5AC8 0001 | — |
| — | Dn | `dbranch(d0w, sr.t, L_00010003);` | 2 | `dbt d0,$00010003` | 50C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.vc, L_00010003);` | 2 | `dbvc d0,$00010003` | 58C8 0001 | — |
| — | Dn | `dbranch(d0w, sr.vs, L_00010003);` | 2 | `dbvs d0,$00010003` | 59C8 0001 | — |

### Scc — 144 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| b | (An) | `*(u8*)a0 = sr.cc;` | 2 | `scc.b (a0)` | 54D0 | — |
| b | (An) | `*(u8*)a0 = sr.cs;` | 2 | `scs.b (a0)` | 55D0 | — |
| b | (An) | `*(u8*)a0 = sr.eq;` | 2 | `seq.b (a0)` | 57D0 | — |
| b | (An) | `*(u8*)a0 = sr.f;` | 2 | `sf.b (a0)` | 51D0 | — |
| b | (An) | `*(u8*)a0 = sr.ge;` | 2 | `sge.b (a0)` | 5CD0 | — |
| b | (An) | `*(u8*)a0 = sr.gt;` | 2 | `sgt.b (a0)` | 5ED0 | — |
| b | (An) | `*(u8*)a0 = sr.hi;` | 2 | `shi.b (a0)` | 52D0 | — |
| b | (An) | `*(u8*)a0 = sr.le;` | 2 | `sle.b (a0)` | 5FD0 | — |
| b | (An) | `*(u8*)a0 = sr.ls;` | 2 | `sls.b (a0)` | 53D0 | — |
| b | (An) | `*(u8*)a0 = sr.lt;` | 2 | `slt.b (a0)` | 5DD0 | — |
| b | (An) | `*(u8*)a0 = sr.mi;` | 2 | `smi.b (a0)` | 5BD0 | — |
| b | (An) | `*(u8*)a0 = sr.ne;` | 2 | `sne.b (a0)` | 56D0 | — |
| b | (An) | `*(u8*)a0 = sr.pl;` | 2 | `spl.b (a0)` | 5AD0 | — |
| b | (An) | `*(u8*)a0 = sr.t;` | 2 | `st.b (a0)` | 50D0 | — |
| b | (An) | `*(u8*)a0 = sr.vc;` | 2 | `svc.b (a0)` | 58D0 | — |
| b | (An) | `*(u8*)a0 = sr.vs;` | 2 | `svs.b (a0)` | 59D0 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.cc;` | 2 | `scc.b (a0)+` | 54D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.cs;` | 2 | `scs.b (a0)+` | 55D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.eq;` | 2 | `seq.b (a0)+` | 57D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.f;` | 2 | `sf.b (a0)+` | 51D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.ge;` | 2 | `sge.b (a0)+` | 5CD8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.gt;` | 2 | `sgt.b (a0)+` | 5ED8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.hi;` | 2 | `shi.b (a0)+` | 52D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.le;` | 2 | `sle.b (a0)+` | 5FD8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.ls;` | 2 | `sls.b (a0)+` | 53D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.lt;` | 2 | `slt.b (a0)+` | 5DD8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.mi;` | 2 | `smi.b (a0)+` | 5BD8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.ne;` | 2 | `sne.b (a0)+` | 56D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.pl;` | 2 | `spl.b (a0)+` | 5AD8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.t;` | 2 | `st.b (a0)+` | 50D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.vc;` | 2 | `svc.b (a0)+` | 58D8 | — |
| b | (An)+ | `*(u8*)(a0++) = sr.vs;` | 2 | `svs.b (a0)+` | 59D8 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.cc;` | 2 | `scc.b 1(a0)` | 54E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.cs;` | 2 | `scs.b 1(a0)` | 55E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.eq;` | 2 | `seq.b 1(a0)` | 57E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.f;` | 2 | `sf.b 1(a0)` | 51E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.ge;` | 2 | `sge.b 1(a0)` | 5CE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.gt;` | 2 | `sgt.b 1(a0)` | 5EE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.hi;` | 2 | `shi.b 1(a0)` | 52E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.le;` | 2 | `sle.b 1(a0)` | 5FE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.ls;` | 2 | `sls.b 1(a0)` | 53E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.lt;` | 2 | `slt.b 1(a0)` | 5DE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.mi;` | 2 | `smi.b 1(a0)` | 5BE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.ne;` | 2 | `sne.b 1(a0)` | 56E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.pl;` | 2 | `spl.b 1(a0)` | 5AE8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.t;` | 2 | `st.b 1(a0)` | 50E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.vc;` | 2 | `svc.b 1(a0)` | 58E8 0001 | — |
| b | (d16,An) | `*(u8*)(a0 + 1) = sr.vs;` | 2 | `svs.b 1(a0)` | 59E8 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.cc;` | 2 | `scc.b 1(a0,d0.w)` | 54F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.cs;` | 2 | `scs.b 1(a0,d0.w)` | 55F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.eq;` | 2 | `seq.b 1(a0,d0.w)` | 57F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.f;` | 2 | `sf.b 1(a0,d0.w)` | 51F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.ge;` | 2 | `sge.b 1(a0,d0.w)` | 5CF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.gt;` | 2 | `sgt.b 1(a0,d0.w)` | 5EF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.hi;` | 2 | `shi.b 1(a0,d0.w)` | 52F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.le;` | 2 | `sle.b 1(a0,d0.w)` | 5FF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.ls;` | 2 | `sls.b 1(a0,d0.w)` | 53F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.lt;` | 2 | `slt.b 1(a0,d0.w)` | 5DF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.mi;` | 2 | `smi.b 1(a0,d0.w)` | 5BF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.ne;` | 2 | `sne.b 1(a0,d0.w)` | 56F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.pl;` | 2 | `spl.b 1(a0,d0.w)` | 5AF0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.t;` | 2 | `st.b 1(a0,d0.w)` | 50F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.vc;` | 2 | `svc.b 1(a0,d0.w)` | 58F0 0001 | — |
| b | (d8,An,Xn) | `*(u8*)(a0 + d0w + 1) = sr.vs;` | 2 | `svs.b 1(a0,d0.w)` | 59F0 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.cc;` | 2 | `scc.b $00010001` | 54F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.cs;` | 2 | `scs.b $00010001` | 55F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.eq;` | 2 | `seq.b $00010001` | 57F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.f;` | 2 | `sf.b $00010001` | 51F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.ge;` | 2 | `sge.b $00010001` | 5CF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.gt;` | 2 | `sgt.b $00010001` | 5EF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.hi;` | 2 | `shi.b $00010001` | 52F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.le;` | 2 | `sle.b $00010001` | 5FF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.ls;` | 2 | `sls.b $00010001` | 53F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.lt;` | 2 | `slt.b $00010001` | 5DF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.mi;` | 2 | `smi.b $00010001` | 5BF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.ne;` | 2 | `sne.b $00010001` | 56F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.pl;` | 2 | `spl.b $00010001` | 5AF9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.t;` | 2 | `st.b $00010001` | 50F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.vc;` | 2 | `svc.b $00010001` | 58F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)0x00010001 = sr.vs;` | 2 | `svs.b $00010001` | 59F9 0001 0001 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.cc;` | 2 | `scc.b $FFFF8800` | 54F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.cs;` | 2 | `scs.b $FFFF8800` | 55F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.eq;` | 2 | `seq.b $FFFF8800` | 57F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.f;` | 2 | `sf.b $FFFF8800` | 51F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.ge;` | 2 | `sge.b $FFFF8800` | 5CF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.gt;` | 2 | `sgt.b $FFFF8800` | 5EF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.hi;` | 2 | `shi.b $FFFF8800` | 52F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.le;` | 2 | `sle.b $FFFF8800` | 5FF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.ls;` | 2 | `sls.b $FFFF8800` | 53F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.lt;` | 2 | `slt.b $FFFF8800` | 5DF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.mi;` | 2 | `smi.b $FFFF8800` | 5BF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.ne;` | 2 | `sne.b $FFFF8800` | 56F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.pl;` | 2 | `spl.b $FFFF8800` | 5AF9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.t;` | 2 | `st.b $FFFF8800` | 50F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.vc;` | 2 | `svc.b $FFFF8800` | 58F9 FFFF 8800 | — |
| b | (xxx).l | `*(u8*)abs_l(0xFFFF8800) = sr.vs;` | 2 | `svs.b $FFFF8800` | 59F9 FFFF 8800 | — |
| b | (xxx).w | `*(u8*)1 = sr.cc;` | 2 | `scc.b $00000001` | 54F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.cs;` | 2 | `scs.b $00000001` | 55F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.eq;` | 2 | `seq.b $00000001` | 57F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.f;` | 2 | `sf.b $00000001` | 51F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.ge;` | 2 | `sge.b $00000001` | 5CF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.gt;` | 2 | `sgt.b $00000001` | 5EF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.hi;` | 2 | `shi.b $00000001` | 52F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.le;` | 2 | `sle.b $00000001` | 5FF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.ls;` | 2 | `sls.b $00000001` | 53F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.lt;` | 2 | `slt.b $00000001` | 5DF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.mi;` | 2 | `smi.b $00000001` | 5BF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.ne;` | 2 | `sne.b $00000001` | 56F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.pl;` | 2 | `spl.b $00000001` | 5AF8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.t;` | 2 | `st.b $00000001` | 50F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.vc;` | 2 | `svc.b $00000001` | 58F8 0001 | — |
| b | (xxx).w | `*(u8*)1 = sr.vs;` | 2 | `svs.b $00000001` | 59F8 0001 | — |
| b | -(An) | `*(u8*)(--a0) = sr.cc;` | 2 | `scc.b -(a0)` | 54E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.cs;` | 2 | `scs.b -(a0)` | 55E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.eq;` | 2 | `seq.b -(a0)` | 57E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.f;` | 2 | `sf.b -(a0)` | 51E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.ge;` | 2 | `sge.b -(a0)` | 5CE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.gt;` | 2 | `sgt.b -(a0)` | 5EE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.hi;` | 2 | `shi.b -(a0)` | 52E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.le;` | 2 | `sle.b -(a0)` | 5FE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.ls;` | 2 | `sls.b -(a0)` | 53E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.lt;` | 2 | `slt.b -(a0)` | 5DE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.mi;` | 2 | `smi.b -(a0)` | 5BE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.ne;` | 2 | `sne.b -(a0)` | 56E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.pl;` | 2 | `spl.b -(a0)` | 5AE0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.t;` | 2 | `st.b -(a0)` | 50E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.vc;` | 2 | `svc.b -(a0)` | 58E0 | — |
| b | -(An) | `*(u8*)(--a0) = sr.vs;` | 2 | `svs.b -(a0)` | 59E0 | — |
| b | Dn | `d0b = sr.cc;` | 2 | `scc.b d0` | 54C0 | — |
| b | Dn | `d0b = sr.cs;` | 2 | `scs.b d0` | 55C0 | — |
| b | Dn | `d0b = sr.eq;` | 2 | `seq.b d0` | 57C0 | — |
| b | Dn | `d0b = sr.f;` | 2 | `sf.b d0` | 51C0 | — |
| b | Dn | `d0b = sr.ge;` | 2 | `sge.b d0` | 5CC0 | — |
| b | Dn | `d0b = sr.gt;` | 2 | `sgt.b d0` | 5EC0 | — |
| b | Dn | `d0b = sr.hi;` | 2 | `shi.b d0` | 52C0 | — |
| b | Dn | `d0b = sr.le;` | 2 | `sle.b d0` | 5FC0 | — |
| b | Dn | `d0b = sr.ls;` | 2 | `sls.b d0` | 53C0 | — |
| b | Dn | `d0b = sr.lt;` | 2 | `slt.b d0` | 5DC0 | — |
| b | Dn | `d0b = sr.mi;` | 2 | `smi.b d0` | 5BC0 | — |
| b | Dn | `d0b = sr.ne;` | 2 | `sne.b d0` | 56C0 | — |
| b | Dn | `d0b = sr.pl;` | 2 | `spl.b d0` | 5AC0 | — |
| b | Dn | `d0b = sr.t;` | 2 | `st.b d0` | 50C0 | — |
| b | Dn | `d0b = sr.vc;` | 2 | `svc.b d0` | 58C0 | — |
| b | Dn | `d0b = sr.vs;` | 2 | `svs.b d0` | 59C0 | — |

### Jmp — 8 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | (An) | `jmp(a0);` | 2 | `jmp (a0)` | 4ED0 | — |
| — | (d16,An) | `jmp(a0 + 1);` | 2 | `jmp 1(a0)` | 4EE8 0001 | — |
| — | (d16,PC) | `jmp(pc + 0x00010003);` | 2 | `jmp $00010003(pc)` | 4EFA 0001 | — |
| — | (d8,An,Xn) | `jmp(a0 + d0w + 1);` | 2 | `jmp 1(a0,d0.w)` | 4EF0 0001 | — |
| — | (d8,PC,Xn) | `jmp(pc + d0w + 0x00010003);` | 2 | `jmp $00010003(pc,d0.w)` | 4EFB 0001 | — |
| — | (xxx).l | `jmp(0x00010001);` | 2 | `jmp $00010001` | 4EF9 0001 0001 | — |
| — | (xxx).l | `jmp(abs_l(0xFFFF8800));` | 2 | `jmp $FFFF8800` | 4EF9 FFFF 8800 | — |
| — | (xxx).w | `jmp(1);` | 2 | `jmp $00000001` | 4EF8 0001 | — |

### Jsr — 8 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | (An) | `jsr(a0);` | 2 | `jsr (a0)` | 4E90 | — |
| — | (d16,An) | `jsr(a0 + 1);` | 2 | `jsr 1(a0)` | 4EA8 0001 | — |
| — | (d16,PC) | `jsr(pc + 0x00010003);` | 2 | `jsr $00010003(pc)` | 4EBA 0001 | — |
| — | (d8,An,Xn) | `jsr(a0 + d0w + 1);` | 2 | `jsr 1(a0,d0.w)` | 4EB0 0001 | — |
| — | (d8,PC,Xn) | `jsr(pc + d0w + 0x00010003);` | 2 | `jsr $00010003(pc,d0.w)` | 4EBB 0001 | — |
| — | (xxx).l | `jsr(0x00010001);` | 2 | `jsr $00010001` | 4EB9 0001 0001 | — |
| — | (xxx).l | `jsr(abs_l(0xFFFF8800));` | 2 | `jsr $FFFF8800` | 4EB9 FFFF 8800 | — |
| — | (xxx).w | `jsr(1);` | 2 | `jsr $00000001` | 4EB8 0001 | — |

### Rts — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `rts();` | 2 | `rts` | 4E75 | — |

### Rtr — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `rtr();` | 2 | `rtr` | 4E77 | — |

### Rte — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `rte();` | 2 | `rte` | 4E73 | — |

### Trap — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `trap(0);` | 2 | `trap #0` | 4E40 | — |

### Trapv — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `trapv();` | 2 | `trapv` | 4E76 | — |

### Chk — 12 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| w | #imm, Dn | `chk_w(1, d0w);` | 2 | `chk.w #$0001,d0` | 41BC 0001 | — |
| w | (An)+, Dn | `chk_w(*(u16*)(a0++), d0w);` | 2 | `chk.w (a0)+,d0` | 4198 | — |
| w | (An), Dn | `chk_w(*(u16*)a0, d0w);` | 2 | `chk.w (a0),d0` | 4190 | — |
| w | (d16,An), Dn | `chk_w(*(u16*)(a0 + 1), d0w);` | 2 | `chk.w 1(a0),d0` | 41A8 0001 | — |
| w | (d16,PC), Dn | `chk_w(*(u16*)(pc + 0x00010003), d0w);` | 2 | `chk.w $00010003(pc),d0` | 41BA 0001 | — |
| w | (d8,An,Xn), Dn | `chk_w(*(u16*)(a0 + d0w + 1), d0w);` | 2 | `chk.w 1(a0,d0.w),d0` | 41B0 0001 | — |
| w | (d8,PC,Xn), Dn | `chk_w(*(u16*)(pc + d0w + 0x00010003), d0w);` | 2 | `chk.w $00010003(pc,d0.w),d0` | 41BB 0001 | — |
| w | (xxx).l, Dn | `chk_w(*(u16*)0x00010001, d0w);` | 2 | `chk.w $00010001,d0` | 41B9 0001 0001 | — |
| w | (xxx).l, Dn | `chk_w(*(u16*)abs_l(0xFFFF8800), d0w);` | 2 | `chk.w $FFFF8800,d0` | 41B9 FFFF 8800 | — |
| w | (xxx).w, Dn | `chk_w(*(u16*)1, d0w);` | 2 | `chk.w $00000001,d0` | 41B8 0001 | — |
| w | -(An), Dn | `chk_w(*(u16*)(--a0), d0w);` | 2 | `chk.w -(a0),d0` | 41A0 | — |
| w | Dn, Dn | `chk_w(d0w, d0w);` | 2 | `chk.w d0,d0` | 4180 | — |

### Nop — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `nop();` | 2 | `nop` | 4E71 | — |

### Stop — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | #imm | `stop(1);` | 2 | `stop #$0001` | 4E72 0001 | — |

### Reset — 1 rows

| size | modes | C spelling | tier | lowered | bytes | intrinsic fallback |
|---|---|---|---:|---|---|---|
| — | — | `reset();` | 2 | `reset` | 4E70 | — |
<!-- END GENERATED TABLE -->

## 6. How it is derived, and what grades it

- **derivation** (`EquivalenceTable`): 45 815 non-illegal first words × 12 extension-word probes
  (1, 9, 0x80, 0xFFFF8800, 0, 8, 0x7F, 0x0800, 0x8000, 0x8800, 0xFF80, 0xFFFF — each exists for a value
  class the rules branch on: the s8 and 1..8 boundaries, the 1-byte vs longer immediate, the four index
  register classes, a negative displacement, the sign-extending long address). 549 780 samples; 22 323
  of them put a probe value in a don't-care field (a byte immediate's ignored high byte, the index
  word's unused bits 10-8), so their bytes are data and not code by `InstructionReader.EncodesExactly`'s
  rule; the other 527 457 round-trip through reader → spelling → lower → encoder with 0 unresolved.
  Rows are the distinct (family, size token, modes, spelling template) classes: 1 839.
- **the template** abstracts a spelling to its rule: register numbers and `sp` → `aN`/`dNs`, `dNl`/`dNw`/
  `dNb`, index tokens → `Xn`, numbers → `N`, a signed displacement's sign folded into its number
  (`aN + N`). Two spellings with the same template are the same rule; a different template is a
  different spelling (the value classes of §3 and the two absolute-long forms of §2).
- **the check** (`validation-harness check-lowering-table`, a `validate.sh` row): the mode vocabulary is
  total over `OperandKind` and all 15 used; the derivation has 0 unresolved samples; every family has
  rows and Illegal none; each row's witness decodes to the row's family/size/modes, re-encodes through
  `InstructionEncoder` to those words, its spelling is `RenderStatement`'s canonical text and lowers back
  to them, and a tier-1 row's intrinsic fallback lowers to them too; the tier census agrees with
  `LoweringTable` (21 Operator, 54 Intrinsic, 2 Sugar, 1 Refused); the zero-extension sweep of all
  65 536 first words lands on a row; and the block in §5 parses back to the same keys and is
  byte-identical to the generator's output. A hand-edited row, a family without a row, a spelling that
  re-encodes to other words or a witness that disagrees with the encoder each make it fail.
- **regenerate**: `scripts/derive-reverse-c-notation.sh` after any change to the decoder, the reader,
  the decompiler, the lowerer, the encoder or `LoweringTable`; then `git diff --exit-code` is the proof
  the block moved with the tree.

## 7. The owner's rulings, 2026-12-26 (the four questions, answered)

The owner validated the table and ruled on the four contested spellings. 1 and 4 are kept; 2 and 3
change the **surface** of an operator assignment — how the statement is written — not the equivalence:
the instruction each row names, its lowered form, its bytes witness and its intrinsic fallback stay as
the tree produces them. The new surface is syntax for #551 (declarations, types, typed constants) and
#552 (compiler v2); today's spellings stay accepted until then.

1. **`x = 0` is not `clr` — kept.** *"ok"*. `dN = 0` is `moveq #0` (or the sized move for a typed
   constant or a memory destination) and `clr_b/clr_w/clr_l(ea)` stays the intrinsic: CLR is a
   different instruction (1 word, its own flags).
2. **The size is inferred from the expression on the right; constants are typed.** His words:
   *"i feel the data type / length (b,w) should be inferred from the expression on the right of the
   assignment, so a constant should be 5b or 5w (inspired by typed literals in many languages)"*. An
   assignment reads its size from its value side, not from the register alias: the typed constant
   carries the width — `d0 = 5w` is the row `Move | w | #imm, Dn` (`move.w #5,d0`), `d0 = 5b` its byte
   form, and for a memory destination `*(u16*)a0 = 5w` is `move.w #5,(a0)`. Today's spellings
   (`d0w = 5` → moveq, `move_w(5, d0w)`) are the tree's reading of the same rows. #551/#552 must settle
   and the owner confirm there: the literal syntax (decimal and hex, `b`/`w`/`l`, signedness), how a
   small or untyped constant on a register picks `moveq` against `move.w #5,d0` now that `5w` says the
   width, and whether the register side is written bare (`d0`) or keeps its alias.
3. **Addresses are declared as typed variables; the instruction follows the declared type's length.**
   His words: *"same remark as 2. : addresses should be declared as typed variables, constants should
   be typed, and the right instructions should be infered from the length of the data types"*. An
   address register becomes a declared variable placed at the register (a `u32` pointer at `a0`, a `u16`
   variable at `d4w`), and its length chooses the encoding: `u32` gives `adda.l`/`addq.l`/`movea.l`, a
   word-typed variable gives `addq.w`/`movea.w` — the word forms of the Adda, Movea and Addq rows
   become ordinary inferences from the declared width, not intrinsics. The placement and declaration
   syntax (`T name @ register;`) is #551's.
4. **`abs_l(v)` kept; casts avoided as much as possible.** *"ok woth the recommendation, note that we
   want to avoid casts as much as possible"*. The wrapper stays the spelling for a long absolute that
   would encode short (`lea(abs_l(0xFFFF8800), a0)`), and the standing rule is that a cast is a last
   resort: a memory operand comes from a declared typed variable or a typed pointer dereference
   (`player->x`, `p[3]`), the signed memory shift from an `s16` declaration rather than `*(s16*)`, and
   `*(u16*)…` remains only where no declaration exists yet. #551's typed declarations and call-site
   inference are where the casts go away.

The #551 design that settles these four — ruled by the owner on 2026-12-26 — is
**`design/analysis-toolchain.md` §5.5**: typed literals, the width rule, enums, register/stack
placement, frame and push statements, comparisons/conditions/branches over `sr`, named labels,
parameters, locals, structs, arrays, the blob split (`[until S]`) and the comment rule. The table
above is unchanged by it: no row's instruction, bytes witness or intrinsic fallback moves.
