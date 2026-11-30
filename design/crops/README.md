# Crops cut for a reading, with the rectangle recorded

These are reading aids for `design/board-inventory.md` section 6 items 17-18, not book figures: each is a
rectangle of one sheet, so that a pin's name and grade can be read without the reader hunting the page.

- **Source**: `atari-st-hardware/docs/downloads/ste_fsm_1991.pdf` (Atari P/N C302481-001 Rev A, August 1991),
  sha256 `5f0169321cd62e783096f3b6d50a737eeb004c9f7f002adcf6568633b72e5781`.
- **Sheet**: 4 (MCU, SHIFTER and VIDEO) — PDF page 67, the same page `book/tools/crop-schematic.py` cuts 2.2's
  figure from.
- **How**: PyMuPDF `get_pixmap(clip=…, dpi=600)`; the clip rectangles are in the page's *rotated* space, which is
  what `get_pixmap` clips in.

| file | clip rect (pt) | what it shows |
|---|---|---|
| `u401-34-fclk.png` | 283, 338, 360, 390 | U401's right edge: `MD0` 56, `COLOR` 51, `MWE` 29, `MWD` 30, `MWK` 31, **`FCLK` 34**, `LD` 19, `HD` 20, `SD7` 21, with the net labels `XMWE`/`MWD`/`MWK`/`FCLK`/`XLD`/`XHD` |
| `u401-73-75.png` | 241, 398, 297, 433 | U401's bottom-left: **`LOWP` 73**, `GND` 74, `GND` 75, all three tied to the ground symbol |

What they settled, 2026-11-30: pin 73 is `LOWP` (the table's "names illegible" is wrong) and pin 74 is `GND` (the
table says `VSS`); pin 34 is `FCLK`, and the sheet draws these signals as plain lines with no direction arrows, so
it fixes the name and cannot decide `in` against `out` — that half stays the section's correction's argument.
