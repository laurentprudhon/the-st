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
  d0 = *(u8*)HW_SHIFTER_VIDEO_RESOLUTION_MODE;
  d0w &= 3;
  rts();
}
```

`_physbase` rebuilds the 24-bit screen address from the base registers, reading the low byte only
when the machine is a STE, and taking the Nova card's answer when one is fitted **(static)**:

```c
u8 _physbase() uses(_get_novamembase) @ 0x00E0ABE2 {
  sr = test(*(u16*)abs_l(0x3D38));
  if (sr.eq) goto.s L_00E0ABF8;
  sr = test(*(u8*)abs_l(0x35FC));
  if (sr.eq) goto.s L_00E0ABF8;
  jmp(_get_novamembase);
L_00E0ABF8:
  d0 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_HIGH;
  d0l &= 0xFF;
  d0l <<= 8;
  u8 reg_d1 @ d1;
  reg_d1 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_MIDDLE;
  d0 |= reg_d1;
  d0l <<= 8;
  sr = test(*(u16*)abs_l(0x35A8));
  if (sr.eq) goto.s L_00E0AC1A;
  reg_d1 = *(u8*)HW_SHIFTER_VIDEO_BASE_ADDRESS_LOW_STE;
  d0 |= reg_d1;
L_00E0AC1A:
  rts();
}
```

When the operating system flips to a new screen it writes those bytes from its own `_logbase`; when
the vertical blank arrives it can load the palette from the pointer in `_colorptr`. Both are
covered in the next two chapters.
