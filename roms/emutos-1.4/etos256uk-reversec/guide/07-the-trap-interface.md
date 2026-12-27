# 7 — The trap interface

A program calls the operating system through the 68000's trap instructions. This chapter follows
one call from the `trap` instruction to the function it reaches, and shows the two halves that
make it work: the register save block and the dispatch table.

## The call, from the program's side

The convention is fixed by the trap family **(static)**:

- `trap #13` (BIOS) and `trap #14` (XBIOS) take a **selector** word on the stack, followed by the
  call's arguments. The caller pushes the arguments right to left, pushes the selector last, and
  executes the trap; it pops the arguments afterwards.
- `trap #1` (GEMDOS) works the same way: the selector word then the arguments.
- `trap #2` (GEM / VDI / AES) is different: the entry opcode goes in `d0` (200 for an AES call, 201
  for the AES trap, 115 for a VDI call) and the function code lives in the `control` block the
  call's pointer argument names.

In the reversible C the stack-selector traps appear as catalogue sugars — one statement for the
whole push-selector-trap-cleanup sequence **(static)**. For example a GEMDOS `Fread` call with
handle 0, count `$100` and buffer `$00012000` is one statement,
`gemdos_fread(clr(), 0x0100, pea(buffer));`, and the compiler lowers it to the five
instructions of the sequence: push the buffer, push the count, clear and push the handle, push the
selector, trap, and adjust the stack.

## The BIOS and XBIOS entry

The two entries are nearly identical. `_biostrap` (at `0x00E00BB2`) takes the selector from
`bios_ent` and the table pointer from `bios_vecs`; `_xbiostrap` (at `0x00E00BC0`) takes its
selector and its table from `xbios_ent` and `xbios_vecs`. Both jump into the same body, which
saves the caller's registers and dispatches **(static)**:

```c
void _xbiostrap() uses(xbios_ent, xbios_vecs) @ 0x00E00BC0 {
  d1 = *(u16*)xbios_ent;  // 0x00E00BC0  move.w $FFE0183A,d1
  lea(xbios_vecs, a0);  // 0x00E00BC6  lea $FFE0183C,a0
L_00E00BCC:
  a1 = *(u32*)SAVPTR;  // 0x00E00BCC  movea.l $000004A2,a1  ; _savptr (~tosvars.ld:75 _savptr         = 0x4a2;        /* pointer to BIOS save register block */)
  pop(d0w);  // 0x00E00BD0  move.w (sp)+,d0
  *(u16*)(--a1) = d0;  // 0x00E00BD2  move.w d0,-(a1)
  pop(*(u32*)(--a1));  // 0x00E00BD4  move.l (sp)+,-(a1)
  sr = test(*(u16*)LONGFRAME);  // 0x00E00BD6  tst.w $0000059E  ; _longframe (~tosvars.ld:105 _longframe      = 0x59e;        /* if not 0, then not 68000 - use long stack frames */)
  if (sr.eq) goto.s L_00E00BDE;  // 0x00E00BDA  beq.s $00E00BDE
  pop(*(u16*)(--a1));  // 0x00E00BDC  move.w (sp)+,-(a1)
L_00E00BDE:
  movem_l_from(0xF8F8, *(u32*)(--a1));  // 0x00E00BDE  movem.l d3/d4/d5/d6/d7/a3/a4/a5/a6/a7,-(a1)
  *(u32*)SAVPTR = a1;  // 0x00E00BE2  move.l a1,$000004A2  ; _savptr (~tosvars.ld:75 _savptr         = 0x4a2;        /* pointer to BIOS save register block */)
  btst(0x0D, d0l);  // 0x00E00BE6  btst.l #13,d0
  if (sr.ne) goto.s L_00E00BEE;  // 0x00E00BEA  bne.s $00E00BEE
  move_from_usp(sp);  // 0x00E00BEC  move.l usp,a7
L_00E00BEE:
  d0 = 0;  // 0x00E00BEE  moveq #$00,d0
  pop(d0w);  // 0x00E00BF0  move.w (sp)+,d0
  sr = d0w == d1w;  // 0x00E00BF2  cmp.w d1,d0
  if (sr.cc) goto.s L_00E00C02;  // 0x00E00BF4  bcc.s $00E00C02
  d1 = d0l;  // 0x00E00BF6  move.l d0,d1
  d1 += d1l;  // 0x00E00BF8  add.l d1,d1
  d1 += d1l;  // 0x00E00BFA  add.l d1,d1
  a0 += d1l;  // 0x00E00BFC  adda.l d1,a0
  a0 = *(u32*)a0;  // 0x00E00BFE  movea.l (a0),a0
  jsr(a0);  // 0x00E00C00  jsr (a0)
L_00E00C02:
  a1 = *(u32*)SAVPTR;  // 0x00E00C02  movea.l $000004A2,a1  ; _savptr (~tosvars.ld:75 _savptr         = 0x4a2;        /* pointer to BIOS save register block */)
  movem_l_to(0xF8F8, *(u32*)(a1++));  // 0x00E00C06  movem.l (a1)+,d3/d4/d5/d6/d7/a3/a4/a5/a6/a7
  sr = test(*(u16*)LONGFRAME);  // 0x00E00C0A  tst.w $0000059E  ; _longframe (~tosvars.ld:105 _longframe      = 0x59e;        /* if not 0, then not 68000 - use long stack frames */)
  if (sr.eq) goto.s L_00E00C12;  // 0x00E00C0E  beq.s $00E00C12
  push(*(u16*)(a1++));  // 0x00E00C10  move.w (a1)+,-(sp)
L_00E00C12:
  push(*(u32*)(a1++));  // 0x00E00C12  move.l (a1)+,-(sp)
  push(*(u16*)(a1++));  // 0x00E00C14  move.w (a1)+,-(sp)
  *(u32*)SAVPTR = a1;  // 0x00E00C16  move.l a1,$000004A2  ; _savptr (~tosvars.ld:75 _savptr         = 0x4a2;        /* pointer to BIOS save register block */)
}
```

The body explains the whole calling convention **(static)**:

- The selector is popped into `d0` and compared with the table's count (`d1`). A selector past the
  table does nothing and returns.
- `_savptr` (`$4A2`) points into a register-save block on the supervisor stack. The frame the trap
  pushed is copied there byte by byte (`--a1` each pop): the selector word, the longword the 68000
  pushed for the program counter, the status word, and — when the machine uses long frames
  (`_longframe` at `$59E` is set) — the extra long frame word. Then `movem.l` saves `d3`–`d7` and
  `a3`–`a7` into the same block and `_savptr` is updated.
- Bit 13 of `d0` is the supervisor bit of the saved status: if the caller was in user mode
  (`move_from_usp`), the handler switches to the supervisor stack before doing any work.
- The selector is scaled by four (`d1 + d1`, twice) and the table is indexed: `a0` is the table
  pointer the entry loaded, `a0 + 4 × selector` is read, and `jsr (a0)` calls the function.
- On the way out the same block is restored, `_savptr` is put back, and the trap frame is
  returned through. That is why a BIOS call can clobber everything: the register file lives
  outside the program's frame.


![How trap #13/#14 reaches a handler](schemas/04-trap-dispatch.svg)

*Figure 7.1 — a trap #13 (BIOS) or #14 (XBIOS) call: the CPU frame, the shared wrapper, the dispatch table lookup and the handler.*


![The BIOS and XBIOS dispatch tables](schemas/05-bios-xbios-tables.svg)

*Figure 7.2 — the two tables beside the boot code: a count word and an array of 32-bit function addresses.*

## GEMDOS and the two tables

`_trap1` (at `0x00E13C34`) is the GEMDOS trap entry: a tiny stub that swaps a longword save slot at
`$7580` and `d2`/`a2` at `$7584` around the `trap #1` instruction **(static)**:

```c
void _trap1() @ 0x00E13C34 {
  pop(*(u32*)abs_l(0x7580));  // 0x00E13C34  move.l (sp)+,$00007580  ; miscasm.o (-)
  movem_l_from(0x0404, *(u32*)abs_l(0x7584));  // 0x00E13C3A  movem.l d2/a2,$00007584
  trap(1);  // 0x00E13C42  trap #1  ; GEMDOS trap
  movem_l_to(0x0404, *(u32*)abs_l(0x7584));  // 0x00E13C44  movem.l $00007584,d2/a2
  push(*(u32*)abs_l(0x7580));  // 0x00E13C4C  move.l $00007580,-(sp)  ; miscasm.o (-)
  rts();  // 0x00E13C52  rts
}
```

The two dispatch tables sit in the ROM image beside the start-up code: `bios_vecs` is the BIOS
table the boot built and `xbios_vecs` the XBIOS table. Their entries are 32-bit function addresses;
the BIOS table begins with the selector word's count in `bios_ent` (and the XBIOS count in
`xbios_ent`) **(static)**. The names are the ones EmuTOS's own `bios/bios.c` and `bios/xbios.c`
use for these arrays (`bios_vecs[]`, `bios_ent`, `xbios_vecs[]`, `xbios_ent`). The tables are also why `_biostrap` and `_xbiostrap` each carry the
table pointer in `a0` and share the rest of their body: the dispatcher does not know which table
it is walking.

## Reading a function's arguments

A function called from the operating system's C code takes its arguments on the stack; EmuTOS
1.4 was compiled without frame pointers, so a function reads them off `sp` — and the reversible C
names them at their **entry-relative** slot: `sp + 4` is the first argument, `sp + 6` the next
long or word, and so on. When the function pushes registers first, the same argument is further
up the stack in the machine code (`12(sp)` after two long pushes) but the declaration keeps the
entry offset (`num @ sp + 4`), and the compiler rebases each use as the stack pointer moves.
A function that writes an argument back lists it `out` or `inout` in its head; a read-only
argument is declared as a local at its first use (chapter 8's `_mfpint` and chapter 9's
`_xmalloc` are the worked cases). Where EmuTOS's source gives the function a signature, the
slot carries the source's own parameter name — `num` and `vector` in `_mfpint`, `amount` in
`_xmalloc`, `tree` and `obj` in `_just_draw` — or a byte view of the parameter's bytes
(`_set_dma_addr(in u32 addr @ sp + 4)` with `u8 addr_b1 @ sp + 5;` …); 1 577 of the 1 909 slot
locals carry such a name, and the remaining 332 keep the positional `arg_XX` form **(static)**.
The head parameters add
174 more slots (105 named at their own width, 50 positional, and the 19 read-only byte-view
parameters of #624) across 94 function heads. The trap entries themselves are the exception: `_biostrap`,
`_xbiostrap` and `_trap1` read the trap frame straight off the stack, because that frame is the
processor's, not the C calling convention's **(static)**.

The VDI and AES entries arrive by `trap #2` and are covered in chapter 10.


![Reading the stack slots](schemas/19-stack-slots.svg)

*Figure 7.3 — entry-relative stack slots, the running sp delta that rebases each use, frame offsets, and the measured reasons 332 slots keep arg_XX.*


