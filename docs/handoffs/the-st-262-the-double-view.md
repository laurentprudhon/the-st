# `#262` — the double view: what the guest draws after the boot is drawn twice, one cell apart

**Briefed 2026-12-12, from the owner's second look at the live page** (`main` at `cb3385c`, his browser,
2560 × 1600). The look did not confirm §"the rectangles land ~16 px off" as stated: it gave the symptom a much
sharper shape, and this file is that shape, the measurement that separates the two halves of the system, and the
hypotheses worth testing in order.

## 0. The observation, in the owner's words and in his picture

> *"after boot, I get a clean desktop image, then I just clicked on drive A, and I get a double view of the disk A
> icon and of the exclamation mark icon in the modal cancel/retry window"*

The picture, kept with the handoffs: `docs/handoffs/figures/the-st-262-dialog.png` (his canvas, 817 × 532 —
`I/O error number 35 … Cancel | Retry`, the machine's arrow over the A: icon).

## 1. What the picture actually shows — three facts the earlier look did not have

1. **The doubling is a second draw, not a lost erase.** Both copies are complete glyphs; the second is lighter
   (it sits on the desktop's dither and was drawn over it a second time). The text reads as
   `I/O error number 35` with a second `I/O error number 35` a fraction to its right, so the words look smeared
   rather than wrong.
2. **The offset is about one GEM character cell** — the glyph pitch of the dialog's font (8 GEM pixels in the
   low-res cell), not a raster-wide shift and not the 16 px the first look guessed. Two independent ink
   measurements agree: the horizontal autocorrelation of the dialog's ink peaks at **shift 2** (glyph strokes
   overlapping themselves) and again at **9–10 px** in his picture — one cell, no more.
3. **Only what the guest drew after the boot is affected.** The menu bar with its four titles, `DISK A` /
   `DISK B`, `TRASH`, `PRINTER`, the dialog's own frame and its two buttons are all **single**; the doubled
   things are the dialog's **text lines** and its **`!` icon** — and, in the same picture, the **A: icon under
   the pointer** (its disk and its `!` badge each appear twice, the second copy lighter).

So the boot's own painting is right and the *next* drawing is duplicated. That is a different bug from the one
#235's look filed, and it is the one this brief is for.

## 2. The two halves, and the one measurement that separates them

The system is two: **the machine's raster** (32 000 bytes at `_v_bas_ad`, committed by the Emulator into a
`FrameSurface`) and **the page's paint** (a `putImageData` per rect into an offscreen, then one integer-zoom
`drawImage`). The doubling is in one of them, and the wire carries the machine's own pixels: the frame's rect
payload *is* the machine's bytes for the changed region.

**The measurement, in the page, without a new instrument:** the frame recorder the M5 look used
(`the-st-host-layer` skill, `references/page-audio-and-witness.md` §4) already parses every frame and can keep the
payload of the rect that carries the dialog. Take the rect that covers the dialog's text, and count its ink
columns (two copies ⇒ two ink bands, one cell apart):

- **the payload holds both copies** ⇒ the machine's raster holds them, the page's rect path is innocent, and the
  bug is in the guest's drawing or in the chips under it (the blitter first — see §3);
- **the payload holds one copy and the canvas shows two** ⇒ the page painted a rect twice or at a second x, and
  the bug is `ui/main.js`'s `drawFrame`/`present` (its `at` cursor, its header arithmetic, or a rect re-painted
  after a resize).

Two traps in that measurement, both already paid for once:

- **a freshly connected page gets a full-raster rect** (`FrameWireEncoder.Begin`'s `full`): if the doubling is in
  the machine's raster it appears in that full frame too, so *"it survives a reload"* proves nothing about the
  page — and *"it does not survive a reload"* would prove a lot (it would mean the page accumulates it);
- **the rect diff carries only changed pixels**, so a doubled draw is *not* a diff defect by construction: the
  second copy is a change, and the first copy's erase is a change. A "correct" diff can paint both.

## 3. Hypotheses on the machine side, in the order they should be tested

The AES draws a modal dialog with its own VDI calls: `v_gtext` for the sentence, and a **blit** (`vro_cpyfm` or
the AES's own icon copy) for the `!` and for the icon a drag leaves behind. The picture doubles both, which means
the suspicion is not one VDI call but something both go through.

1. **The blitter's destination x, in words where pixels were meant** (or the reverse: a byte count passed as a
   word count). One word in low res is **16 px**, half a word 8 — the exact size of the doubling. This is the
   owner's own lead: *"maybe we have a bug in the blitter implementation"*. It explains the icons and the
   dragged icon; it does **not** explain `v_gtext`'s letters unless EmuTOS's VDI blits its glyphs, which it does
   not — so a blitter-only bug predicts *icons doubled, text single*, and the picture says **both**.
2. **The screen's write path is 8 px wide of the reader's** — the shifter's planar writes (`Video`/`Shifter`
   byte/word offsets) or the Emulator's `RgbaFormat.Expand` starting one long-word out. This explains *everything*
   drawn after the boot identically, and it is the hypothesis that fits the picture best so far: the boot's own
   painting is right because it happened before whatever moved (a register write? a first blit? a `v_bas_ad`
   reload?), and every later write lands half a word off.
3. **The AES draws the dialog twice at two x** — a redraw after a `wind_update`/save-under that our VDI's clip
   rectangle answers differently the second time. Then the picture's two copies are two *draws*, and the second
   one's origin is 8 px off because of a clip/offset register (`v_hilite`? the workstation's `x` origin?).

Each hypothesis has a cheap test:

- (1) a `check-blitter` row that blits a known pattern whose source and destination differ by one word, and the
  same in the other direction — the row's rects must land where the register says, in pixels;
- (2) a harness run that writes a byte pattern through the VDI's text path (`v_gtext` at a known x) and reads the
  screen back at `_v_bas_ad`: the glyph must start at `x`, not `x + 8`;
- (3) a Debug boot with the dialog opened by the *guest* (a disk whose AUTO program raises the same I/O error, or
  a patched boot) and the digest compared before/after a second `wind_update`.

## 4. What the record must carry, and what it must not

- **the picture** (his canvas), **the payload's ink bands** (the measurement of §2) and **the machine's own
  screen** for the same moment — one row a side, and the row that differs names the half;
- **the offset in GEM pixels**, not in his screenshot's: the GEM cell, the low-res word, and the raster's own
  byte order are the units every row in this tree already speaks in;
- **not** a fix that makes the picture look right by hiding the second copy: this is a fidelity question, and a
  page that dropped half the updates would pass the eye and fail `check-picture`.

## 5. The bar

The gate is `scripts/validate.sh` as always; the rows that will move are `check-blitter` (if §3.1 is the answer),
`check-picture` and `check-frame-rgba`/`-rect` (if §3.2), and `check-view` never (no projection moves). The bar
this ticket must not break is the boot's own pair — `frames_to_desktop` 789, `face_bar` 389, `face_desktop` 1307
— because the desktop's painting is *right* today and the fix must leave it right.

**Next: reproduce the dialog with the guest's own drawing (a boot plus one mouse click on an empty drive A), then
the §2 measurement before any code.**
