# The archive's hardware pages, and the documents that stayed where they were

The 17 pages in this directory are the epoch-1 component notes: one page per part (the blitter, the GSTMCU, the
Shifter, the FDC, the MFP, the sound chip, the RTC, the ACIA, the crystals, the TTL support, the VME controller, the
TV/RF modulator, the IKBD), written before the book, each now opening with a header naming `book/part-2` as what
superseded it. They are kept as evidence — a Part 2 chapter that corrected one says so in its own sources — and they
are **not** a source for a pin number: the reading of the board that survives is `design/board-inventory.md` §3, and
the reader's copy of it is `book/appendix/A-pin-tables.md`.

## The primary documents did not move

`atari-st-hardware/docs/downloads/` is still where it was, and it is not prose: it holds the service manuals, the
schematics, the assembly drawings and the vendor datasheets (93 MB of PDFs) that the pin readings, the studies and
the book's figures were made from. They are primary documents, and a chapter cites them at a sheet, never at a
paragraph:

- `ST-4051.pdf` — the STE service manual (sheets 1–6; the pin readings in `design/board-inventory.md` §3 are from it)
- `motorola_m68000_users_manual.pdf` — M68000UM; Section 8 is the 16-bit timings, Section 7 the MC68008's
- `ste_fsm_1991.pdf`, the ST-family hardware books, and the vendor datasheets the standard-parts study names

A file's absence here is deliberate: nothing in `docs/downloads/` carries a superseded header, because nothing in it
was written by this project. The epoch-1 notes that summarised these documents are the ones in this directory, and
their headers say what to read instead.
