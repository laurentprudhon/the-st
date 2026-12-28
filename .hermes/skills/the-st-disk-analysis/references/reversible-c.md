# The reversible C — v2 (the notation `decompile` and `init` emit since #554/#555)

The C is a **notation**, not a compiled language: one statement lowers to exactly one 68000
instruction (or to the one fixed pattern a sugar names), and the parser/lowerer is the oracle — a
statement is accepted only when lowering it reproduces the exact words. The authority is
`design/analysis-toolchain.md` §5.5 (the ruled syntax) and `design/reverse-c-notation.md` (the
instruction equivalence table: every operator and intrinsic row). Every shipped project is v2; the
legacy emitter and `--notation old` were deleted by the #669 contraction, and the old spellings
are refused with named compile errors. `project.json` says which notation a project is.

## The file shape

    project.json          kind prg|rom, base, segments, symbols, disks, notation
    decl/declarations.c   the machine's own objects (d0l…d7l, d0w…, d0b…, a0–a6, sp, sr, ccr),
                          enums, structs, placed declarations (scalars, arrays, tables, traps)
    src/statements.c      the functions: heads, labels, statements, the `// 0xADDR mnemonic` listing
    analysis/seeds.sym    the code seeds (entry, pointers, callbacks) and why
    assets/               raw slices and PNG round trips
    verify                `compile --verify` with `${ANALYSIS_CLI:-analysis-cli}`

**A declaration never lowers to an instruction.** Declarations supply the widths, the addressing
modes and the names that pick the row. The header comment of statements.c is generated: do not edit
it.

## Types, typed literals, the width rule

`u8 u16 u32 s8 s16 s32 bool void`, `T*` (a pointer is an address, 4 bytes; `p + n` is bytes, `p++`
on a `u16*` adds 2), `struct Name`, `enum Name`, `const`/`#define`. Packed structs: alignment 1,
offsets in declaration order, `sizeof` = sum of fields. No floating point.

**Typed literal** `<number><b|w|l>`: `5w`, `0x80b`, `-1l` — the suffix is the **width**, not the
sign; a value that does not fit is a compile error (`0x1FFb does not fit 8 bits`); no suffix =
untyped (adopts the other side's width). A hex byte literal carries its high nibble: write `0x06`,
not `0x6`.

**The width rule** (one rule for `=`, op-assignments and comparisons):
1. a declared variable or field, a register alias (`d0b`/`d0w`/`d0l`; `aN`, `sp`, a pointer = 4), a
   typed literal, a dereference `*(T*)…` and an array element carry a width; untyped constants and
   bare registers (`d0`, `a0`) carry none;
2. both sides carry widths → they must be equal (a mismatch is an error naming both sides);
3. exactly one side carries a width → that width is the operation's size;
4. neither side carries one → an untyped constant on a bare data register is long, and `-128..127`
   is `moveq` (`d1 = 1;` is `moveq #1,d1`); two bare registers with no width is an error;
5. a typed literal is always the sized immediate move (`d0 = 5w;` → `move.w #$0005,d0`); `moveq` is
   the untyped small constant or the intrinsic `moveq(5, d0)`; a width-1/2 variable with a constant
   lowers to the sized move (`u16 frame @ d4; frame = 5;` → `move.w #$0005,d4`);
6. `x = 0` is not `clr` (owner's ruling): `0` on a long target is `moveq #0`, on a byte/word target
   the sized move; `clr_b/clr_w/clr_l(ea)` stays the intrinsic.

## Placement, scope, parameters, locals

- `@ <expr>` places a declaration: an address (`@ 0x3C2EE`), a symbol/label/table, a register alias,
  a struct field (`struct Entity { type; u16 x; … }` — fields are offsets in declaration order, a
  field comment carries `+0xNN` and the body fact).
- Arrays: `u8 name[16];`, `struct Entity entity_array[until 0xFFFFw];` (the terminator is the first
  element's first word = S). An element index past a `[until]` end is refused: write `symbol + N`.
- **Function heads**: `<ret> name(<params>) uses(<symbols>) @ 0xADDR {`. A parameter is a register
  (or stack) slot the body reads and/or writes: `u8 booking_id @ d0, out u16 result @ d4` — `out`
  written only, `inout` read and written; a written stack slot is a parameter, not a local.
- **Locals**: `type name @ <register-alias|sp>;`, one line before first use; the width must match
  the alias (`u8 count @ d1` with `d1b`); a local may also stand for a sub-expression the code has
  named (a view, not a new register); `u32 callback @ a2;` binds a routine pointer in an address
  register (`u16 @ a2` is refused).
- `uses(...)` names the declared symbols the body reads; it is checked (an unknown name is an error)
  and it is the drift check's evidence — keep it in step with the names in the body.
- A label is a column-0 line `L_000368BA:`; the branch forms are `if (sr.eq) goto L_…;`,
  `goto L_…;`, `dbranch(d0w, sr.f, L_…);`, `if (cc) { A } else { B }`, `while`, `do`, `for` (each
  has one fixed lowering).
- Frame: `enter_frame(a6, -4)`, `leave_frame(a6)`, `push(x)`, `pop(x)` for `link`/`unlk`/`-(sp)` moves.
- Operators lower to the exact bytes only in the table's rows: `x -= 2` on a typed local is `subq`
  — when the file's words say `subi.w #$0002`, write `subi_w(2, x)`; `d0 = 0` is `moveq`, not `clr`.
- Intrinsics are the mnemonic in lower case with underscores, arguments in the decoder's operand
  order: `move_l`, `move_w`, `lea(addr, aN)`, `add_w`, `addi_w`, `subi_w`, `btst(bit, x)`, `bclr`,
  `bset`, `dbranch`, `rts()`, `movem_l_from(mask, ea)`,
  `movem_l_to(mask, ea)`, `abs_l(addr)`, `abs_w`, `jmp(f)`, `jsr(f)`, `asl_w(3, d2w)`,
  `tas(ea)`, `trap(1)` (the selector is a pushed word, never a trap argument). Comparisons and Scc
  are the statements `sr = a <op> b;`, `sr = test(x);`, `target = sr.eq;`; the old comparator,
  loop and Scc intrinsics (`cmp_w` against a register/memory, `cmpa_l`, `dbra`, `seq`) are refused.
- Casts: `*(u16*)addr`, `*(u8*)(p + i)` (cast the pointer, then add a byte index). `entity_array[1].y`
  is an address term; a struct field **plus a constant** is not (#620) — `(u8*)entity_array + 0x53`
  round-trips flat but is opaque. A data symbol as an operand value is limited (#612); a second
  label of one function cannot carry a store row (#616).
- **The machine's own objects** live in `decl/declarations.c` under "the machine's own objects —
  declared by the notation, never stored": `u32 d0l … d7l; u16 d0w …`; `u32 a0 … a6, sp`; `u16 sr,
  ccr`. The flag bits are spelled `sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x` (a flag output is
  `out bool name @ sr.c`); the bare letters `x`, `n`, `c`, `v`, `z` are ordinary identifiers, and
  a byte inside a stack parameter is a view `<param>_b<k>` at its own offset and width.
- Comments: the `// 0xADDR mnemonic` listing stays at the end of the line — keep it when you rename;
  a comment goes above only when it explains what the statement does. Keep the listing's spelling.

## The three tiers and the sugars

1. **tier 1 — operators**: `x = y + 2;`, `d0 += d1w;` (add.w), `*(u16*)(a0 + 4) = d0;`,
   `*(u16*)(a0++)`, `*(u16*)(--a0)`, `*(u16*)(a0 + d1l)` (d8(a0,d1.l)), `if (sr.ne) goto L_…;`.
2. **tier 2 — mnemonic intrinsics**: one call per instruction with no unambiguous operator form;
   every family the decoder produces has a tier-2 spelling — coverage is never at risk.
3. **tier 3 — catalogue sugars**: an OS trap call (`OsCall`), a machine idiom (`MachineIdiom`), a
   named pattern whose bytes match exactly (e.g. `psg_select_l32(7)` for a PSG register select).
   **Emitted by default** since #554 (`--no-sugars` turns them off; the gate judges any sugar you
   write).

## The lowering contract (what you may and may not change)

- **No constant folding, no dead-code removal, no loop normalisation, no expression merging.** One
  statement per instruction, in both directions.
- The compiler's small-constant rule: `d0 = 5;` (untyped, bare register) lowers to `moveq`;
  therefore `move.w #5,d0` in the original is `d0 = 5w;` (or the intrinsic `move_w(5, d0w)`), not
  `d0 = 5;` — an operator form that reaches `moveq` encodes different bytes. Absolute addresses
  that sign-extend from 16 bits encode `abs.w`; anything else `abs.l`.
- A zero displacement is still the displacement mode: render it `a0 + 0`, never `a0` (which parses
  back as `(An)`). A postfix `++` on a memory lvalue needs parentheses: `(*(u16*)(a0))++`.
- `compile --verify` compares the header words, TEXT, DATA and the relocation stream byte for byte
  and names the first differing statement at its address and line (`fileOffset` in the report is
  the PRG file offset, i.e. 28 + the text offset).
- A relocation offset counts from the start of TEXT; the relocated longword holds `target −
  textBase`. `--base` is the address of the PRG's first byte (`$601A`): the entry is `base + 28`
  and a code address is `base + file offset`.
- A name is free: renaming or retyping a declaration does not change a byte as long as the widths
  and places stay; a wrong width fails at the first statement whose bytes moved.

## Tightening the notation: legacy emitter vs the v2 surface

When a contraction or refusal change lands, classify every named form by who produces and consumes it
before writing a refusal:

- **Refuse only what the legacy emitter uniquely produced.** The v2 emitter, `rename`/`retype`, the
  equivalence table's canonical spellings and its graded fallback column (`move_w`, `add_b`, `ori_w`,
  `movea_w`, `adda_w`, `bsr_*`, the `cmp_*` #imm/address rows, `cmpa_w(aN, aM)`) are accepted surface;
  deleting them breaks the shipped projects, the table check and pinned witnesses (the #597 typed
  initialiser). Register aliases, cast derefs, `struct`, `const`/`#define` and spelled initialisers
  are v2 syntax, not legacy spellings. `extern` overlays, the `(void)` head, alias-target moves,
  raw-cast untyped/alias moves, address-register operator moves and the old `link`/`cmpi`/`tst`/`cmp`/
  `cmpa_l`/`bra`/`bcc`/`dbcc`/`scc` intrinsics are the legacy set.
- **Two canonical exceptions to keep in mind while implementing refusals:** `dN = sr.cc` is the Scc
  spelling and must dispatch before an alias-target refusal; and an alias source is canonical when
  the target is a declared variable, field or array element (`reg_d1 = d0w;`, `player.x = d1;`) —
  refuse it only on a raw cast lvalue (`*(u16*)a0 = d0w;`).
- **When migrating harness fixtures en masse, never global-replace a token across the source file:**
  `(void)` also occurs in C signatures inside expected strings (`long Cconos(void)`). Restrict the
  rewrite to function heads and statements, rebuild, run `check-reversec` and
  `check-lowering-table`, and compile `--verify` every shipped project; move `check-emutos-reversible`'s
  plain/symbol/init census pins with the emitter.

## What the decompiler emits, and what it refuses

- One head per recovered function; code seeds are the entry, the pointer table's code words, the
  `lea a2`/`jsr (a2)` callbacks; a label `L_XXXXXXXX:` per branch target; data pieces are
  `d_XXXXXXXX` (`[until 0xFFFFFFFFl]` views where a terminator ends a table). Casts appear wherever
  the width is not yet declared; naming a field or a local replaces the cast with a name.
- The statement listing as the line comment, then one line per instruction. Non-code bytes are
  `u8 name[len] @ 0x… = { … };`; a longword that is an absolute reference inside the image is a
  placed `u32 d_XXXXXXXX @ 0x… = 0x…;` and the compiler turns it into a relocation entry.
- A word whose canonical re-encoding is not the file's words is not an instruction (a byte
  immediate's ignored high byte cannot be spelled) — the run ends there and the bytes become data.
- A relocated pointer is a code address only when a bounded trial decode from it reaches
  `rts`/`rte`/`rtr`/`jmp`/`bra`; otherwise it is data (`pea(d_0001C066)`), and a run that falls into
  such an address ends before it.
