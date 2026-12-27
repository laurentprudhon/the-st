# 2 — The 68000 and its traps

This chapter is the part of the processor an operating system lives in: its registers, its two
modes, and the exception vectors that let a program call into the ROM.

## Registers and modes

The 68000 has eight data registers (`d0`–`d7`) and eight address registers (`a0`–`a7`, the last of
which is the stack pointer `sp`), all 32 bits wide; the low halves and low bytes are addressable
too (`d0w`/`d0b` and `a0w` in the reversible C's vocabulary). The status register `sr` carries the
condition flags (`n`, `z`, `v`, `c`, `x`) and the system byte: the supervisor bit `S` and the
interrupt priority mask `IPL`.

The processor runs in one of two modes. In **user** mode a program can compute and call, but not
touch the status register or the low memory the operating system depends on. In **supervisor**
mode — entered by an exception, a `trap`, or `move.w #$2700,sr` — it can do anything. EmuTOS's
first act on the machine is to put the processor into supervisor mode with interrupts masked
**(static)**.

## Exception vectors

An exception does not jump to a fixed address; it reads a 32-bit handler address from a vector
slot. The slots sit at the bottom of RAM, four bytes each: vector *n* is at `$000 + 4n`. The
68000 has a fixed set of vectors — bus error (vector 2), address error (3), illegal instruction
(4), divide by zero (5), `CHK` (6), `TRAPV` (7), privilege violation (8), trace (9), line A (10),
line F (11) — then autovectors for external interrupt levels 1–7 (vectors 25–31), then the
sixteen software traps `TRAP #0`–`TRAP #15` (vectors 32–47, slots `$80`–`$BC`).

Two frames are pushed on the stack when an exception is taken: a **group-0** frame (14 bytes) for
the bus and address errors, carrying the faulting instruction and address; and a **group-1/2**
frame (8 bytes: status register, program counter) for everything else. An interrupt handler
returns with `rte`, which pops the frame back.

Autovectors do not need the peripheral to supply a vector number: the processor itself reads the
slot. Levels 2 and 4 are wired on the ST to the chips that need them — the horizontal blank
(level 2, slot `$68`) and the vertical blank (level 4, slot `$70`) — and EmuTOS's own handlers for
both live in the ROM's vector table **(static)**: `_int_hbl` and `_int_vbl`.

The MFP 68901, which carries the other fifteen interrupts, has its own vector base: it answers the
interrupt acknowledge cycle with a vector byte built from its VR register. EmuTOS sets VR to `$48`
in `_mfp_init` **(static)**: vector base `$40`, software end-of-interrupt. Its sixteen sources
therefore own vector slots `$100`–`$13C` (vectors 64–79), and `_mfpint` writes a handler's
address into the slot computed from the source number **(static)**.

## The four traps an application uses

Most calls into the operating system never see a chip. A program executes `trap #1`, `trap #2`,
`trap #13` or `trap #14`, and the processor pushes its frame and jumps to the ROM handler in that
slot **(static)**:

| trap | vector slot | what it is | who answers |
|---|---|---|---|
| `trap #1` | `$84` | GEMDOS | `_trap1`, the filesystem, memory and processes |
| `trap #2` | `$88` | GEM / VDI / AES | `_GSX_ENTRY` and the desktop's trap |
| `trap #13` | `$B4` | BIOS | `_biostrap`, the low-level devices |
| `trap #14` | `$B8` | XBIOS | `_xbiostrap`, the screen, sound and timers |

The first operand of a BIOS, XBIOS or GEMDOS trap is the **selector**: the function number. EmuTOS's
handlers read it from the stack (the caller pushes it there, right below its arguments) and use it
to index a table of function addresses. Chapter 7 walks that dispatch, and chapter 2's last
excerpt is the BIOS entry itself.


![A trap call and the BIOS save block](schemas/03-trap-frame.svg)

*Figure 2.1 — what a trap #13/#14 call leaves on the supervisor stack, and the _savptr block the BIOS entry uses to save the caller's registers.*

## The register save block

A trap handler must not destroy the caller's registers, but the ROM's own functions need all of
them. The solution is a small save area outside the stack, pointed to by the system variable
`_savptr` (`$4A2`). On entry the handler pushes the caller's frame onto the stack, copies the
callee-saved registers into the save block, and switches to the supervisor stack; on return it
restores everything and pops the frame back **(static)**. The start of the XBIOS entry shows the
two pieces: the selector is read from the stack, and `_savptr` is the pointer to the block.

```c
void _xbiostrap() uses(xbios_ent, xbios_vecs) @ 0x00E00BC0 {
  d1 = *(u16*)xbios_ent;  // 0x00E00BC0  move.w $FFE0183A,d1
  lea(xbios_vecs, a0);  // 0x00E00BC6  lea $FFE0183C,a0
L_00E00BCC:
  a1 = *(u32*)0x04A2;  // 0x00E00BCC  movea.l $000004A2,a1  ; _savptr (~tosvars.ld:75 _savptr         = 0x4a2;        /* pointer to BIOS save register block */)
  pop(d0w);  // 0x00E00BD0  move.w (sp)+,d0
```

`_xbiostrap` and `_biostrap` share the second half of the routine: both end up at the same label,
which pops the selector, saves the registers, looks the selector up in the table the caller
passed in `a0`, and calls the address it finds **(static)**. That is the engine under every
`trap #13` and `trap #14` call.
