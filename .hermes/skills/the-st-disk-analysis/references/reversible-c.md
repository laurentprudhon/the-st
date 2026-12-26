# The reversible C — the notation the decompiler writes and the compiler reads

The C is a **notation**, not a compiled language: one statement lowers to exactly one 68000
instruction (or to the one fixed pattern a sugar names), and the parser/lowerer is the oracle —
a statement is accepted only when lowering it reproduces the exact words.

## Types and placement (the one extension)

- `u8`, `u16`, `u32`, `s8`, `s16`, `s32`, `bool`; pointers `T*` (an address is `u32`; `p + n` is
  bytes, `p++` on a `u16*` adds 2); `struct Name { ... }` **packed** (alignment 1, offsets in
  declaration order); `const` / `#define` constants. No floating point.
- **The machine's own objects** (generated in `decl/machine.h`, declared by the notation, never
  stored): `u32 d0l … d7l`; `u16 d0w … d7w`; `u8 d0b … d7b`; `u32 a0 … a6, sp` (`sp` = the active
  a7); `u16 sr, ccr`; `u8 n, z, v, c, x` (0 or 1).
- **Placement** `@ expression` on a top-level declaration binds it:
  `void sub_0001C01C(void) @ 0x0001C01C { … }`, `u8 d_0001C066[88] @ 0x0001C066 = { … };`,
  `extern struct Player player @ 0x00123456;`. The compiler checks the layout against what the
  statements use.

## The three tiers of a statement

1. **Operators** — C whose operand types pin the size: `d0l = d1l;` (move.l), `d0l = 5;` (moveq
   when the constant fits s8; `d0w = 0x80;` is move.w #$80,d0), `d0w += d1w;` (add.w), `a0 += d1l;`
   (adda.l), `*(u16*)(a0 + 4) = d0w;` (move.w d0,4(a0)), `*(u16*)(a0++)`, `*(u16*)(--a0)`,
   `*(u16*)(a0 + d1l)` (d8(a0,d1.l)), `d0w &= 0x0F;` (andi.w), `d0l <<= 3;` (lsl.l). The full
   equivalence table — every family, size and addressing mode, with its spelling, lowered
   instruction and bytes — is `design/reverse-c-notation.md`.
2. **Mnemonic intrinsics** — one call per instruction with no unambiguous operator form, typed in
   its operands and parameterised by size, arguments in the decoder's operand order: `cmp_w(a, b)`,
   `tst_w(a)`, `addi_w(4, d0w)`, `bne_s(L_1234)`, `bne_w(L_1234)`, `bra_s(L)`, `bsr_w(L)`,
   `jmp(addr)`, `lea(addr, a0)`, `movem_l_to(mask, ea)`, `seq(d0b)`, `tas(ea)`, `trap(1)` (the
   selector is a pushed word, never a trap argument), `clr_w(*(u16*)(--sp))`, `pea(addr)`,
   `adda_l(0x0C, sp)`, `move_to_usp(a0)` / `move_from_usp(a0)`.
   Every family the decoder produces has a tier-2 spelling — coverage is never at risk.
3. **Sugars** — `if (cc) goto L;` (= bcc.w), `if (cc) { A } else { B }`, `while`, `do`, `for`:
   each has one fixed lowering. The decompiler emits no sugars; you may write one and the gate
   judges it.

Non-code bytes are `u8 name[len] @ 0x… = { … };` byte arrays (the decompiler's `d_XXXXXXXX`).
A longword that is an absolute reference inside the image is a `u32 d_XXXXXXXX @ 0x… = 0x…;`
and the compiler turns it into a relocation entry.

## The lowering contract (what you may and may not change)

- **No constant folding, no dead-code removal, no loop normalisation, no expression merging.**
  One statement per instruction, in both directions.
- The compiler's small-constant rule: `d0w = 5` lowers to `moveq`; therefore `move.w #5,d0` in the
  original is emitted as `move_w(5, d0w)` — an operator form would encode different bytes.
  Absolute addresses that sign-extend from 16 bits encode `abs.w`; anything else `abs.l`.
- A zero displacement is still the displacement mode: render it `a0 + 0`, never `a0` (which parses
  back as `(An)`). A postfix `++` on a memory lvalue needs parentheses: `(*(u16*)(a0))++`.
- `compile --verify` compares TEXT, DATA, the relocation stream and the header fields and names the
  first differing statement at its address and line (`fileOffset` in the report is the PRG file
  offset, i.e. 28 + the text offset).
- A statement's line comment carries its address and the original listing text
  (`// 0x0001C030  trap #1`) — keep it when you rename: it is how a mismatch is found.

## What the decompiler emits, and what it refuses

- Each contiguous run of decoded code is one placed `void sub_XXXXXXXX(void) @ 0x… { … }`; a
  recovered function entry inside a run is a label `sub_XXXXXXXX:`; branch targets are
  `L_XXXXXXXX:`; data pieces are `d_XXXXXXXX`.
- A word whose canonical re-encoding is not the file's words is not an instruction (a byte
  immediate's ignored high byte cannot be spelled) — the run ends there and the bytes become data.
- A relocated pointer (a relocation's own longword value inside the image) is a code address only
  when a bounded trial decode from it reaches `rts`/`rte`/`rtr`/`jmp`/`bra`; otherwise it is data
  (`pea(d_0001C066)`), and a run that falls into such an address ends before it.
- Entry is `base + 28` and code addresses are `base + file offset`, where `base` is the address of
  the PRG's first byte. Text-relative relocation offsets are converted with `+ 28` when applied.
