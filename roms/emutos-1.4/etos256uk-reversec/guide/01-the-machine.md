# 1 — The machine and its memory

EmuTOS runs on an Atari ST or STE: a 68000 processor, memory, and a handful of custom chips that
do the video, the sound, the interrupts, the keyboard and the disks. This chapter is the map: what
the processor sees, where the operating system lives, and how the chips are reached.

## The processor and its address space

The 68000 has a 24-bit address bus — 16 megabytes of addresses — and a 16-bit data bus. Every
address is a byte; a word is two bytes, high byte first (big-endian), and must start on an even
address.

On the ST the addresses decode in broad bands **(static)**:

| addresses | what answers |
|---|---|
| `$000000`–`$3FFFFF` | RAM (512 KB or 1 MB on the ST, up to 4 MB on the STE) |
| `$8000`–`$FFFF` (in RAM) | the system variables the operating system and programs share |
| `$00E00000`–`$00E3FFFF` | EmuTOS 1.4's 256 KB ROM image |
| `$00FF8000`–`$00FFFFFF` | the hardware registers: the Shifter, the MFP, the PSG, the disk controller, the ACIAs |
| `$000000`–`$0003FF` | the exception vector table, in RAM |

The bands overlap in the arithmetic because the 68000 masks addresses to 24 bits: the ROM at
`0x00E00000` answers wherever an address's low 24 bits are `E0xxxx`. That is why an access to
`$FF8606` (the hardware) is the same cell as `$00FF8606` and `$FFFF8606` **(static)**: the
reversible C writes the sign-extended form `$FFFF8606`, and the machine's decode sees the 24-bit
`$00FF8606`.

## Where EmuTOS lives

The 256 KB ROM image starts with its own header at `0x00E00000`, called `_os_header` in the
symbol table, and after it the start-up code and every module of the operating system: the
BIOS, the XBIOS, GEMDOS, the VDI and the AES/desktop. The image is a flat block: there is no
loader and no relocation table, because the ROM was linked at the address it runs at.

After decompiling, the image holds **1 282 recovered functions and 54 169 statements** **(static)**.
The first function, at `0x00E00000`, is two bytes — a short branch — and `_main` at `0x00E00030`
branches straight into the boot code **(static)**:

```c
void __text() uses(_main) @ 0x00E00000 {
  goto.s _main;  // 0x00E00000  bra.s $00E00030  ; _main (bios/startup.S:116 bra.w   _realmain   // MUST be 4 bytes long)
}

void _main() uses(_main_cont) @ 0x00E00030 {
  goto _main_cont;  // 0x00E00030  bra.w $00E0004E
}
```


![The ST address map](schemas/01-memory-map.svg)

*Figure 1.1 — the 68000's address space: vectors at 0, low variables, the TPA, the ROM at 0x00E00000, and the hardware registers at $FF8000.*

## The chips, by the names the code uses

The reversible C does not write hardware addresses as numbers. The machine block at the top of its
declarations names every hardware register and every interrupt vector once, generated from the
emulator's own catalogue of the machine **(static)**:

- `MachineRegister` — every register at its address: the Shifter (`HW_SHIFTER_VIDEO_RESOLUTION_MODE`,
  the sixteen palette words `HW_SHIFTER_PALETTE_0`…`HW_SHIFTER_PALETTE_15`, the screen base bytes),
  the MFP 68901 (`HW_MFP_GPIP`, `HW_MFP_IERA`, `HW_MFP_VR`, the timer registers), the PSG
  (`HW_PSG_REGISTER_SELECT`, `HW_PSG_DATA`), the disk/DMA controller
  (`HW_FDC_DMA_MFD_DMA_DATA_SECTOR_COUNT`, `HW_FDC_DMA_MFD_DMA_CONTROL_STATUS`), the ACIAs
  (`HW_ACIA_IKBD_ACIA_CONTROL_STATUS`, `HW_ACIA_IKBD_ACIA_DATA`, the MIDI pair), the STE sound
  block, the blitter and the SCU's memory configuration.
- `MachineVector` — every interrupt vector slot: `VEC_BUS_ERROR_VECTOR`, `VEC_VBL_INTERRUPT_VECTOR`,
  the autovectors, the MFP source vectors, the trap vectors.
- The value sets the machine's programming gives: `MachineShifterMode` (`SHIFTER_MODE_LOW`,
  `SHIFTER_MODE_MEDIUM`, `SHIFTER_MODE_HIGH`, `SHIFTER_MODE_STOPPED`), `MachineVideoSync`
  (`VIDEO_SYNC_50HZ`), `MachineMfpTimer` (the prescalers), `MachinePsgRegister`, `MachineMfpSource`,
  `MachineMfpRegister`, `MachineAciaControl`, `MachineMfpGpip`, `MachineBlitterControl`,
  `MachineDmaRate`, `MachineMfpVr` and `MachineTrapNumber`.

Every register row is declared, whether or not EmuTOS itself touches it **(static)**: the
vocabulary is a reference for any program that writes to the machine directly, not a list of what
one operating system happened to use.


![The chips the CPU talks to](schemas/06-chips-map.svg)

*Figure 1.2 — the three families of memory-mapped silicon: the MFP (interrupts and timers), the PSG (sound) and the two ACIAs (keyboard and MIDI).*

## Why this matters

An operating system is the set of routines that stand between a program and these chips. GEMDOS
reads a file by asking the disk controller for sectors; the BIOS scrolls the screen by writing the
Shifter's screen base; the mouse moves because the keyboard processor sent a three-byte packet
that the MFP turned into an interrupt. The next four chapters walk each of those paths at the
silicon, and then Part II follows the functions.
