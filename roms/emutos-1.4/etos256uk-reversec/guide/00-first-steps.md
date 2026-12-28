# 0 — First steps: the ST, EmuTOS, and how to read the code

If you have never used an Atari ST, start here. This chapter is the five-minute tour of the
machine and the operating system, and a key to the notation the code is written in. Everything
after it assumes these words.

## The machine in five minutes

The Atari ST is a home computer of 1985: a **68000 processor** running at 8 MHz, a slab of RAM
(512 KB or 1 MB on the ST; up to 4 MB on the STE), a 256 KB **ROM** that holds the operating
system, and a handful of custom chips around the processor **(static)**. It has no memory
management unit: every program sees the same addresses, and the operating system's memory is
the same memory. That is why this book can talk about fixed addresses like `$00000420` at all.

The chips are few and each does one job. The **Shifter** turns a rectangle of memory into the
picture on the screen, reading a **palette** of sixteen colours. The **MFP 68901** collects
sixteen interrupt sources (timers, the keyboard, the disk, the sound) and tells the processor
when one of them needs attention. The **PSG** (a Yamaha sound chip) makes tones, noise and
envelopes; the **STE** adds a DMA channel that plays sampled sound. Two **ACIAs** are serial
ports: one talks to the keyboard and mouse through a small processor called the **IKBD**, the
other to MIDI. The **FDC/DMA** chip moves sectors between memory and the floppy disk (and, on
machines with a hard disk, the ACSI or IDE drive). The STE adds a **blitter** that copies
bitmaps and a **SCU** that configures its larger memory.

When the machine powers on, the processor reads its first two longwords from the bottom of
memory: the stack pointer and the address of the first instruction. Those addresses are
programmed into the ROM, so the first instruction the ST executes is EmuTOS's own start-up code.

## The operating system in five minutes

**TOS** is Atari's operating system for the ST. **EmuTOS** is a free, from-scratch
reimplementation of it (GNU GPL v2), written in C and a little assembly; on an Atari ST it
replaces the ROM and behaves like TOS. This book is about **EmuTOS 1.4**, the UK build, whose
256 KB ROM image is the subject of every page.

TOS is a stack of layers, and the book follows the same order:

- the **BIOS** (the oldest layer, reached through the 68000's `trap #13`) does character input
  and output and raw disk sectors;
- the **XBIOS** (`trap #14`) exposes the ST's own hardware: screen and palette, timers,
  interrupt vectors, the keyboard, the sound chips;
- **GEMDOS** (`trap #1`) is the filesystem, memory allocator and process launcher; a normal
  program calls it to open files, allocate memory and exit;
- the **VDI** (drawing and fonts) and the **AES** (windows, menus, dialogs, events) arrive
  through `trap #2`; EmuTOS's desktop and command shell are programs built on top of them.

A program calls the operating system with the 68000's **trap** instruction. The processor pushes
a frame, looks up the handler's address in the **vector table** at the bottom of RAM, and jumps.
The handler reads a function number (the **selector**) and the arguments from the stack, does the
work, and returns. Chapter 2 explains the processor and chapter 7 follows one call from the
`trap` instruction to the function inside the ROM.

## What the code is, and why you can trust it

The code you will read is not a summary or a rewrite. The 256 KB ROM image was decoded
instruction by instruction into **reversible C**: one C statement per instruction, in a small
notation designed for this machine (`design/reverse-c-notation.md` in the repository). The
project carries two files: the declarations (types, names, placed data, the machine's hardware
names) and the statements (the functions). Compiling them with the project's own compiler
produces the original 256 KB **byte for byte** — that is what `verify` checks, and it is the
reason every name in the book can be checked against the code.

Two kinds of claim appear in the prose, and each paragraph says which it is:

- **(static)** — read from the code, the declarations or the tables they point at;
- **(measured)** — read from a live run of the machine or from the emulator's records.


![Where the names come from](schemas/22-source-pipeline.svg)

*Figure 0 — the names in the reversible C: the image and its tables, the hardware catalogue, and EmuTOS's own source signatures feed the generator and the v2 emitter; every name is checked by a witness before it ships.*

## Reading one line of the reversible C

Here is a real statement from chapter 8, and how to read it:

```c
  reg_d3 = vector;
```

- `reg_d3 = vector;` is the **statement**: store the value of `vector` in data register `d3`.
  `reg_d3` is a register-alias **local**: this function uses `d3` at one width only, so
  `u32 reg_d3 @ d3;` is declared one line before its first use and every mention spells the name.
- The file prints a **listing** at the end of the statement line: `// 0x00E0A1A2  move.l 14(sp),d3`
  is the instruction's address in the ROM image and the instruction it came from (`move.l 14(sp),d3`:
  load a longword from 14 bytes above the stack pointer into `d3`). The book prints the statement
  without that comment (`excerpt --book`), but the two are the same instruction, twice: one
  readable, one exact.
- `vector` is a **name** the reversible C gave to a stack slot: the first thing a reader of the
  original EmuTOS C source would call that parameter (here the handler argument of `mfpint`).
  Before the name, the slot was `arg_06`; its declaration is `u32 vector @ sp + 6;`.
- Names are the point: `d0l`, `d0w`, `d0b` are the low 32, 16, 8 bits of data register `d0` (the
  raw aliases a register keeps when one function uses it at several widths), while a register used
  at one width only is named `reg_dN` by a local declaration; `a0` … `a6` are address registers;
  `sp` is the stack pointer; `sr` is the status register. The
  machine's hardware registers and vectors are `HW_...` and `VEC_...` names from the declarations
  (`HW_MFP_VR`, `VEC_VBL_INTERRUPT_VECTOR`), the operating system's own constants are names too
  (`COOKIE_MCH`, `MEMVALID_MAGIC`, `TRAP2_AES_OPCODE`), and the ROM's data has names from EmuTOS's
  source (`bios_vecs`, `_keytbl_uk`, `_fnt_st_6x6`).

A few more pieces of the notation you will meet before chapter 6 explains them:

- A **function head** is `result name(parameters) uses(names) @ 0xADDR {`. `uses(...)` lists the
  functions, data and constants the body touches beyond its parameters — a table of contents
  for the function. `@ 0x00E0A19E` is its address.
- A **label** (`L_00E0AC86:`) is a branch target; `goto.s label;` is a branch, `if (sr.eq)
  goto.s…` a conditional one. `sr.eq`, `sr.ne`, `sr.lt` are the conditions of the flags set by
  the comparison on the line before.
- `push(x)` and `pop(x)` are `move.l x,-(sp)` / `move.l (sp)+,x`; `sp += n;` and `lea(x, sp)` move
  the stack pointer; `enter_frame(a6, -n)` is the `link` instruction that opens a C frame and
  `leave_frame(a6)` the `unlk` that closes it.
- A **placed declaration** like `u16 bios_ent @ 0x00E0173E;` says "at this address in the ROM there
  is this object"; a `u8 d_00E1677A[2] @ 0x00E1677A;` is a view of bytes no name was found for yet.
- A **local declaration** (`u32 reg_d3 @ d3;`, `u16 drive @ a6 + 8;`) is a binding, not a statement:
  it sits one line before its first use and names a register or a stack slot for the rest of the
  function; the emitter names a data register `reg_dN` when the function uses it at one width only.
- An **enum** is a named set of constants: `HW_MFP_VR = 0xFFFFFA17`, `VEC_VBL_INTERRUPT_VECTOR =
  0x0070`, `MEMVALID_MAGIC = 0x752019F3`. When the code says `*(u8*)HW_MFP_VR = 0x48b;` it is
  writing the MFP's vector register; when it says `*(u32*)0x0420 = MEMVALID_MAGIC;` it is
  stamping the memory-validity word the boot checks.
- A **typed literal** carries its width as a lowercase suffix: `5b`, `0x80b` are 8 bits, `5w`,
  `$1234w` 16, `5l` 32. Hex digits are written uppercase; a trailing lowercase `b` is the width
  suffix — `0x6b` is 0x06, width 1 — and a plain hex byte ending in `b` is written `0x6B`, as a
  decimal, or as a view.

## The words you will meet

| word | what it means in this book |
|---|---|
| 68000 | the processor: 16/32-bit, eight data and eight address registers, supervisor and user modes |
| trap | the processor instruction (`trap #1`, `#2`, `#13`, `#14`) a program uses to call the operating system |
| vector | a 4-byte slot at the bottom of RAM holding an exception or interrupt handler's address |
| BIOS / XBIOS | the low-level trap #13 / trap #14 services (devices, screen, timers, sound) |
| GEMDOS | the trap #1 services: files, directories, memory, processes |
| VDI / AES | the trap #2 drawing layer / window-and-menu layer (in the Atari world, "GEM") |
| TOS / EmuTOS | Atari's operating system / this free reimplementation of it |
| MFP | the 68901 chip: timers and the interrupt controller |
| Shifter | the video chip that reads memory as bitplanes and drives the monitor |
| PSG | the Yamaha sound chip (three tone/noise channels and an envelope) |
| ACIA / IKBD | the serial chips; the keyboard microprocessor that talks to one of them |
| FDC / DMA | the floppy controller and the data-movement chip that fronts it |
| cookie | a (tag, value) pair recorded at boot describing the machine (e.g. `_MCH`, `_VDO`) |
| cookie jar | the zero-terminated list of cookies at the address in `_p_cookies` |
| TPA | the "transient program area": the free memory a program is given |
| supervisor mode | the privileged processor mode the operating system runs in |
| BPB, FAT12 | a disk's geometry record, and the file allocation table format it describes |

## Where to go next

Part I (chapters 1–5) is the machine at the silicon: memory, the 68000 and its traps, clocks and
video, interrupts and timers, input, sound and storage. Part II (chapters 6–12) is the
operating system's functions in the order the machine runs them, from reset to the desktop, with
the trap interface, the filesystem, the graphics layer and a memory map, and closes with what is
still unknown. Chapter 11 is the only chapter that quotes addresses in its prose; everywhere else
the code is quoted by name.
