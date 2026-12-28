# 3 — Clocks, the bus and video

Every routine in the operating system runs against two clocks and a picture. This chapter is about
the clock the processor keeps, the bus it shares with the other chips, and the video hardware that
turns memory into light.

## The clocks and the bus

The 68000 runs at 8 MHz: 8 million clock cycles a second, each 125 nanoseconds long. A **bus
cycle** — one read or write on the address and data lines — nominally takes four clock cycles, so
the bus can carry two million transfers a second. A chip that needs longer holds the processor
with the `DTACK` (data transfer acknowledge) line, stretching the cycle; the video hardware takes
some cycles for itself every line to fetch pixels, and the blitter and the DMA controller take
turns at bus mastership through the bus arbitration lines.

One machine tick in the emulator's records is a quarter of a CPU clock (250 ns): four ticks make
one 8 MHz clock, and a PAL line of 512 CPU cycles is 1 024 ticks **(measured)**. A PAL frame is
313 lines — 160 256 CPU cycles, about 20 milliseconds, fifty frames a second — and a 60 Hz frame
is 263 lines. Everything the operating system times — the vertical blank, the 200 Hz timer, the
keyboard repeat — is counted in these.

## The Shifter: bitplanes, palette and screen base

The ST's video chip, the Shifter, paints the screen from memory without the processor. The screen
is a rectangle of **bitplanes**: each line is stored as one word per 16 pixels per plane, plane 0
first, then plane 1, and so on; the four planes of a low-resolution line give each pixel a 4-bit
colour index. The palette has sixteen registers: each holds an ST colour word, 3 bits each of red,
green and blue (`$0RGB`), and the Shifter converts that word to the signal the monitor expects.
The STE stores the palette at 12 bits and paints each nibble rotated one bit **(static)** — the
machine's own annotation on the palette row spells both forms out.

Four kinds of register drive the picture:

- **Resolution** — `HW_SHIFTER_VIDEO_RESOLUTION_MODE` (`$FF8260`) selects the mode in its low two
  bits: 0 is 320×200 in 16 colours (4 planes, low resolution), 1 is 640×200 in 4 colours (2 planes,
  medium), 2 is 640×400 in 2 colours (1 plane, high), and 3 stops the video. The value set is
  `MachineShifterMode` (`SHIFTER_MODE_LOW` … `SHIFTER_MODE_STOPPED`) **(static)**.
- **Base address** — the address the display fetch starts from is spread over bytes:
  `HW_SHIFTER_VIDEO_BASE_ADDRESS_HIGH` (`$FF8201`, address bits 23–18),
  `HW_SHIFTER_VIDEO_BASE_ADDRESS_MIDDLE` (`$FF8203`, bits 17–10) and, on the STE,
  `HW_SHIFTER_VIDEO_BASE_ADDRESS_LOW_STE` (`$FF820D`, bits 9–2). A write to the high or middle byte
  clears the low byte, so software writes them in order **(static)**.
- **Sync and line** — `HW_SHIFTER_VIDEO_SYNC_MODE` (`$FF820A`) carries the 50/60 Hz bit
  (`VIDEO_SYNC_50HZ` is `$02` in `MachineVideoSync`); `HW_SHIFTER_VIDEO_LINE_WIDTH` (`$FF820F`)
  adds skipped words per line.
- **Horizontal scroll** — `HW_SHIFTER_HORIZONTAL_SCROLL_RAW_CELL` and
  `HW_SHIFTER_HORIZONTAL_SCROLL_EFFECTIVE` (`$FF8264`/`$FF8265`) shift the picture inside its
  window.


![Low-resolution screen memory in bitplanes](schemas/12-screen-bitplanes.svg)

*Figure 3.1 — how 320 × 200 pixels are packed as four bitplanes, 160 bytes per line (32 000 bytes a frame), and where the base and palette live.*

## How the code reads the picture

Two XBIOS calls show the registers from the software side. `_getrez` reads the mode register and
keeps its low two bits **(static)**:

```c
u16 _getrez() @ 0x00E0AC24 {
  d0 = *(u8*)HW_SHIFTER_VIDEO_RESOLUTION_MODE;  // 0x00E0AC24  move.b $00FF8260,d0  ; Video resolution mode (bits 1-0: 00 = 320x200 16 colours (4 planes, low), 01 = 640x200 4 colours (2 planes, medium), 10 = 640x400 2 colours (1 plane, mono), 11 = stopped; one write reaches both the SCU timing latch (mde1/mde0) and the Shifter plane latch (shmode); read-back masked to bits 0-1)
  d0w &= 3;  // 0x00E0AC28  andi.w #$0003,d0
  rts();  // 0x00E0AC2C  rts
}
```

`_physbase` rebuilds the 24-bit screen address from the base registers, reading the low byte only
when the machine is a STE, and taking the Nova card's answer when one is fitted **(static)**:

```c
u8 _physbase() uses(_get_novamembase) @ 0x00E0ABE2 {
  sr = test(*(u16*)abs_l(0x3D38));  // 0x00E0ABE2  tst.w $00003D38  ; _has_nova (~bios/nova.c:34 int has_nova;)  ; nova.o (-)
  if (sr.eq) goto.s L_00E0ABF8;  // 0x00E0ABE8  beq.s $00E0ABF8
  sr = test(*(u8*)abs_l(0x35FC));  // 0x00E0ABEA  tst.b $000035FC  ; screen.o (-)
  if (sr.eq) goto.s L_00E0ABF8;  // 0x00E0ABF0  beq.s $00E0ABF8
  jmp(_get_novamembase);  // 0x00E0ABF2  jmp $FFE0DA8A
L_00E0ABF8:
  d0 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_HIGH;  // 0x00E0ABF8  move.b $00FF8201,d0  ; Video base address high (bits 5-0: A23-A18 of the video base (stored & 0x3F); a write to high or middle resets base low ($FF820D = 0))
  d0l &= 0xFF;  // 0x00E0ABFC  andi.l #$000000FF,d0
  d0l <<= 8;  // 0x00E0AC02  lsl.l #8,d0
  u8 reg_d1 @ d1;
  reg_d1 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_MIDDLE;  // 0x00E0AC04  move.b $00FF8203,d1  ; Video base address middle (bits 7-0: A17-A10 of the video base; a write resets base low ($FF820D = 0))
  d0 |= reg_d1;  // 0x00E0AC08  or.b d1,d0
  d0l <<= 8;  // 0x00E0AC0A  lsl.l #8,d0
  sr = test(*(u16*)abs_l(0x35A8));  // 0x00E0AC0C  tst.w $000035A8  ; _has_ste_shifter (~bios/machine.c:67 int has_ste_shifter;)
  if (sr.eq) goto.s L_00E0AC1A;  // 0x00E0AC12  beq.s $00E0AC1A
  reg_d1 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_LOW_STE;  // 0x00E0AC14  move.b $00FF820D,d1  ; Video base address low (STE) (bits 7-1: A9-A2 of the video base (word aligned); reset to 0 by a write to $FF8201 or $FF8203)
  d0 |= reg_d1;  // 0x00E0AC18  or.b d1,d0
L_00E0AC1A:
  rts();  // 0x00E0AC1A  rts
}
```

When the operating system flips to a new screen it writes those bytes from its own `_logbase`; when
the vertical blank arrives it can load the palette from the pointer in `_colorptr`. Both are
covered in the next two chapters.
