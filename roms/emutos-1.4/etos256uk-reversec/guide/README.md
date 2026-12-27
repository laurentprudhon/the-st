# EmuTOS — the book of the operating system

EmuTOS is a free operating system for the Atari ST and STE, written from scratch by the EmuTOS
team and standing in for Atari's TOS: when the machine powers on, the first code it runs is the
ROM at `0x00E00000`. This book explains how the machine underneath it works — the 68000, the
clocks and the bus, the video, interrupt, input, sound and storage silicon — and then what the
functions of EmuTOS's own code do.

It is written from the operating system's own code. The 256 KB UK release image (EmuTOS 1.4) was
translated back into readable C, statement by statement, and every function you will meet in these
pages is one of those statements. The translation is not a paraphrase: the C compiles back to the
original bytes, bit for bit.

## Start here

If you have not met the Atari ST before, start with [First steps](00-first-steps.md): the machine
and the operating system in five minutes, the words you will meet, and how to read one line of
the reversible C.

## Two parts

**Part I — the machine.** For the reader who wants to know what the operating system is talking to.

1. [The machine and its memory](01-the-machine.md) — the 68000, the board, where ROM, RAM and the
   chips live, and how EmuTOS sits in that map.
2. [The 68000 and its traps](02-the-cpu-and-its-traps.md) — registers, supervisor mode, exception
   vectors, and the four trap gates EmuTOS answers.
3. [Clocks, the bus and video](03-clocks-video-and-the-bus.md) — the 8 MHz clock, bus cycles, and
   the Shifter's bitplanes, palette and screen base.
4. [Interrupts and timers](04-interrupts-and-timers.md) — the MFP 68901, the vertical blank, and
   how a handler gets called sixty times a second.
5. [Input, sound and storage](05-input-sound-and-storage.md) — the keyboard and MIDI processors,
   the PSG, the STE's DMA sound, and the disk controller behind the DMA.

**Part II — inside the operating system.** For the reader who wants to know how EmuTOS is built.

6. [From reset to the desktop prompt](06-boot.md) — what runs first: memory sizing, machine
   detection, the interrupt setup and the jump to the BIOS main loop.
7. [The trap interface](07-the-trap-interface.md) — how a program's `trap #13` becomes a BIOS call:
   the register save block and the dispatch tables.
8. [BIOS and XBIOS](08-bios-and-xbios.md) — the low-level calls: screen, palette, timers, vectors,
   mouse, blitter and DMA sound.
9. [GEMDOS and the filesystem](09-gemdos-and-the-filesystem.md) — processes, memory, files and
   directories, and the disk drivers under them.
10. [VDI and AES](10-vdi-and-aes.md) — drawing, fonts, windows, menus and the desktop.
11. [The memory map](11-memory-map.md) — where everything lives. The one chapter that quotes
    addresses throughout.
12. [Open questions](12-open-questions.md) — what is settled and what is not.

## The schemas

The book carries 22 diagrams in `schemas/`, one beside the chapter it explains (the figures are
also shown inline):

| schema | chapter |
|---|---|
| `schemas/01-memory-map.svg` | 1 — the ST address map |
| `schemas/06-chips-map.svg` | 1 — MFP, PSG and the two ACIAs |
| `schemas/03-trap-frame.svg` | 2 — a trap call and the BIOS save block |
| `schemas/12-screen-bitplanes.svg` | 3 — low-resolution screen memory in bitplanes |
| `schemas/14-vbl-chain.svg` | 4 — the vertical blank path |
| `schemas/08-keytbl.svg` | 5 — the KeyTbl struct and the UK tables |
| `schemas/02-boot-flow.svg` | 6 — from reset to the desktop |
| `schemas/09-cookie-jar.svg` | 6 — the cookie jar |
| `schemas/04-trap-dispatch.svg` | 7 — how trap #13/#14 reaches a handler |
| `schemas/05-bios-xbios-tables.svg` | 7 — the BIOS and XBIOS dispatch tables |
| `schemas/19-stack-slots.svg` | 7 — reading the stack slots |
| `schemas/07-fonthead.svg` | 8 — struct FontHead |
| `schemas/15-mfpint-flow.svg` | 8 — `_mfpint` flow |
| `schemas/10-pd-md.svg` | 9 — GEMDOS memory: PD and MD |
| `schemas/13-fat12.svg` | 9 — a FAT12 volume and its cluster chain |
| `schemas/17-file-read.svg` | 9 — reading a file through the layers |
| `schemas/16-disk-rw-stack.svg` | 9 — `_disk_rw` stack overlap |
| `schemas/11-aespb-vdipb.svg` | 10 — the trap #2 parameter blocks |
| `schemas/18-vdi-aes-call.svg` | 10 — two worlds behind trap #2 |
| `schemas/21-rom-partition.svg` | 11 — what the 256 KB image is made of |
| `schemas/20-residue-census.svg` | 12 — the residue, measured |
| `schemas/22-source-pipeline.svg` | 0 — where the names come from |

## How we know what we say

Two kinds of statement appear in this book, and each paragraph says which one it is:

- **(static)** — read from the code itself: the reversible C and the tables it points at.
- **(measured)** — read from a live run of the machine or from the emulator's own records.

The code is quoted in short excerpts. In those excerpts the addresses and the statement listings
are shown as the project keeps them, because the excerpt is the real thing; everywhere else the
prose uses the *names* — `_mfp_init`, `_physbase`, `_trap1` — and leaves the numbers to chapter 11.

Names in this font (`_vblqueue`) are the names of EmuTOS's own routines, variables and symbols, or
of the machine's registers and vectors as the reversible C declares them (`HW_FDC_DMA_MFD_DMA_CONTROL_STATUS`,
`VEC_VBL_INTERRUPT_VECTOR`), or the operating system's own constants and data as the source names
them (`COOKIE_MCH`, `MEMVALID_MAGIC`, `bios_vecs`, `_keytbl_uk`). Addresses in this font
(`0x00E0075E`) appear in chapter 11 and in the code excerpts only.

## Where the sources are

The project lives beside the image, in the emulator's repository:
`roms/emutos-1.4/etos256uk-reversec/` — `project.json` (the reversible C: manifest, declarations,
statements, census), `README.md` (the verified facts) and this guide. The image itself is
`roms/emutos-1.4/etos256uk.img` with its `.sym` and `.src`; the EmuTOS 1.4 source tree it was built
from is unpacked beside it under `roms/emutos-1.4/src/`. EmuTOS is **GNU GPL v2**: the reversible C
derived from its image inherits GPL-2 and travels with EmuTOS's own `LICENSE.txt`.

The witness that the code is faithful is the project's own `verify` (`compile --verify`, `equal:
true`, the rebuilt image's SHA-256 equal to the ROM's). The witness that this book matches the code
is `analysis-cli check-citations` over this directory against the project: every name and address
quoted in these pages exists in the project.

The citations were checked from the tree — `analysis-cli check-citations guide --project
roms/emutos-1.4/etos256uk-reversec/project.json` — with zero unresolved rows.

Rendered 2026-12-27 — for the sitting that shipped #618.
