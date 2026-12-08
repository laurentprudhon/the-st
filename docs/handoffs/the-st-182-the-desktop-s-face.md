# the-st — next: #182, the desktop's face — why no glyph and no icon reaches the screen

**Repo**: worktree `/opt/data/the-st-wt/182-text` off `origin/main` (`40fa933` at writing), **2026-12-06**,
host `870297b033e658`. Every number below was taken on `9af15cd`–`40fa933`, Debug, on this host.
**Ticket**: [#182](https://github.com/laurentprudhon/the-st/issues/182) — `aes: the VDI's text and bitmap
copies draw nothing`.
**What it blocks**: #165's second criterion ("a boot blits"), and the desktop looking like a desktop.

## 0. Before anything

```bash
git worktree add /opt/data/the-st-wt/182-text -b 182-text origin/main
cd /opt/data/the-st-wt/182-text
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
```

The tree is **at its bar**, and the bar moved after `#178` landed (measure it again before trusting
this line — `#173`'s frame grid did): on `5ff922b`, Debug, this host:

```
pair     6ab0d3ca… / 7e1efb50…      (blessed at cdfcc52, #173's landing)
picture  ccdf5c1b…                  (the same bytes #178's fix produced)
screen   2a63c182… at $0F8000 = VideoBase, 0 of 64 000 window pixels differing
frames_to_desktop 786   instructions 6 207 381   batches 21 803 865
```

`check-picture` PASSes on `5ff922b` (10 `ok`) and the boot's own picture is still the screen, so the
landing changed the guest's frame count (`787 → 786`, `+3 873` instructions) and not the paint. Nothing
in this ticket may move the pair without the owner's word — and a fix *will* move it (see §6).

## 1. What is settled — do not re-open it

- **The paint is the screen.** `check-picture` (`#178`, `df9bf5a`) compares 128 000 pixels of `Video.Frame`
  to the RAM they come from, at two bases; and `boot --frames 1400 --screen-out` decodes to that screen with
  **0 of 64 000** window pixels differing, at frames 800 and 1 400. If a glyph is missing from the screen,
  the guest did not write it. Do not touch `Video.PaintGroup`, `VideoBase` or the group lookup.
- **`boot --screen-out PATH`** writes the 32 000 bytes at `_v_bas_ad` plus the sixteen palette words
  (big-endian, the part's order) and reports both bases beside the hash.
- **`boot --click X Y`** pins the pointer at the origin, walks it to `X,Y` and holds the left button
  (release at `clickFrame + 40`, where `clickFrame` is the desktop + 20 frames).
- **Low-res layout for any decode**: group-interleaved — `base + line*160 + (x/16)*8 + plane*2`, bit
  `15 - (x % 16)`; the palette word's nibbles are rotated (`nibble * 17` to a byte).

## 2. The symptom, measured

`boot --frames 1400 --screen-out screen.bin`, the 320 × 200 screen at `$0F8000`:

| rows | content |
|---|---|
| 0–9 | palette **0 only** — the menu bar's face, **no glyph in it** |
| 10 | colour 15 across the whole width — the bar's rule (`v_bar`) |
| 11–199 | the 1 × 1 checkerboard of colours 0 and 2, row phase alternating — the desktop pattern |
| 92–105, x 152–165 | the pointer's 72 black pixels |

No glyph, no drive icon, no Trash — although `_drvbits` = 3 and the AES's `_app_blddesk` runs.

`boot --frames 800 --trace` on `9af15cd` (5 219 426 lines, 531 MB) — **the totals move with #173's frame
grid, the shape does not**; count with Python (the host's `awk` is mawk, no `strtonum`). Instructions by
`.sym` range:

| symbol | address | instructions |
|---|---|---|
| `_vsf_interior` (fills — the bar and the pattern, which draw) | `$E17B86` | 33 |
| `_v_gtext` | `$E1C566` | **282** |
| `_vro_cpyfm` (the VDI entry) | `$E23438` | 397 |
| `_normal_blit` (the blit core) | `$E1E234` | 6 820 |
| `_linea_blit` | `$E1BD22` | 304 |
| `vdi_raster.o`'s text (hardware-blit area) | `$E1B600` | 69 |

282 instructions for the whole boot is a prologue and an early return, not a glyph walk (four titles ≈ 24
characters). **Fills work; text and bitmap copies do not.**

## 3. The suspects, in the order to test them

1. **`output_text`'s quick out** — `vdi/vdi_text.c`: `if (count <= 0) return;`, where `count` is
   `CONTRL[3]`, the call's "intout" count (the string length for `v_gtext`). If the AES's block arrives
   with `contrl[3] = 0`, nothing is drawn and nothing else is wrong. **Evidence needed**: `_CONTRL` and
   `_INTIN` at the moment of the call (the VDI's own copies — `vdi/vdi_asm.S`'s `_GSX_ENTRY` copies the
   caller's arrays into `_local_pb`/`_CONTRL`, so watch both the caller's block and the copy).
2. **The clip test** — the same file: `(DESTX < xmin) || (DESTX+width > xmax)` / `(DESTY < ymin) ||
   (DESTY+DELY > ymax)` against `vwk->clip`, `xmn_clip…ymx_clip`. A workstation opened with a zero or
   inverted clip box returns here. **Evidence needed**: the `Vwk` fields for `_gl_handle`'s workstation.
3. **The font** — `vwk->cur_font` (address, `form_width`, `first_ade`/`last_ade`). A null or default font
   makes `calc_width` zero and the clip test fail. `_vst_load_fonts` and the built-in font's address are in
   the `.sym`.
4. **The handle** — `_gl_handle` at `$926E`. A zero handle makes the dispatcher no-op the call *before*
   `output_text`. Check it first: it is one peek, and it separates "the VDI never ran" from "the VDI ran and
   refused".
5. **The bitmap path** (`_vro_cpyfm`, icons): a filled clip rectangle, an MFDB with a zero or wrong
   address, or a source format the software path refuses. The **pointer** is drawn through the same core and
   *does* appear, so the core can write the screen — narrows this to the path's inputs (clip, MFDB).

## 4. The instruments

- **Cheapest first: a per-frame probe, not a trace.** The boot already samples RAM once a `--probe-every`
  frames (`probes.log`). Add to that sample: `_gl_handle`, the workstation's `clip` box and `cur_font`, and
  the last `CONTRL[0..3]` the dispatcher saw. One run then says which of the five suspects is live, with the
  instant it happened.
- **Then a trace window.** `--trace` costs 531 MB per 800 frames; if you need the instructions, pipe through
  a Python counter (the host's `awk` is mawk — **no `strtonum`**, and that is not the boot's failure).
- **Guest code in a boot does not exist yet — and the cheapest door is the ROM's own VBL queue.** `_nvbls`
  is 8 (`bios/bios.c:365`) and `_vblqueue` points at an array of eight **long code addresses**, null =
  empty (`bios/vectors.S:437-460`: `jsr (a1)` per non-null entry, in supervisor mode, every VBL). Poking a
  stub's address into a null slot is a guest call of the harness's choosing — no filesystem, no trap. The
  stub calls `trap #2` and `rts`. **Not via `make-disk`**: it writes a formatted disk whose payload is a
  formula, not a FAT12 filesystem, so an AUTO-folder PRG is not one command away — do not plan on it.
  Whatever door is built, build it once: #165's blit row wants the same one.

## 5. Rows to add

- **A gate row that reads the desktop's face** — the only one that would have caught this: the menu band
  (rows 0–9) must hold glyph pixels, i.e. pixels that are neither palette 0 nor the pattern. Today that
  count is **0**; the assertion is red on the current tree and green after the fix. Widen the margin and
  name the run, e.g. "the bar carries ≥ 200 non-pattern pixels in rows 0–9 of `--screen-out`".
- **A row for the icons** beside it: the desktop area holds non-pattern content outside a box around the
  pointer (≥ 500 pixels, the icons' own order of magnitude).
- Keep them out of `check-video` (74 rows, a quoted baseline) and out of `check-picture` (10 rows, the
  paint's). A new `check-desktop` is the natural home — or a V8-style row in `validate.sh` consuming
  `--screen-out`, if the boot is already there.

## 6. The pair, and what a fix costs

Any guest-path fix **moves the book**: the AES will execute more instructions (glyph walks, blits), the
screen will change, and `run.digest`/`run.stream` follow. That is the one thing this ticket cannot avoid.
So: measure the pair before and after, quote the four rows (pair, picture, `instructions`, `batches`), and
stop for the owner's word before landing — this is a bless, unlike #178, which emitted no record.

The performance budget is real: G8 reads 6.00 ms of 6.66. A glyph path that blits 5 000 times a frame at
these prices is the risk; if G8 goes red, that is a finding about *our* VDI, not about the fix.

## 7. Traps that are real here

1. **The screen dump is the run's end, and the desktop is static** — that makes the dump valid. It stops
   being valid the moment the guest animates (a menu that drops and closes): dump *while* the button is
   held, `--frames` short of the release.
2. **`_v_gtext`'s 282 instructions are not evidence the font is missing** — a call that returns at
   `count <= 0` costs the same as one that returns at the clip test. Separate them with the block, not the
   instruction count.
3. **The pointer proves the blit core works.** It does not prove `vro_cpyfm` works; do not generalise.
4. **Do not "fix" the AES.** If the ROM asks for something the machine does not answer (a trap vector, a
   sysvar), the defect is ours; if the ROM draws into a place we do not paint, `check-picture` would have
   said so and it did not.
5. **`boot --click` needs the button held to see a menu**; the release is 40 frames after the press.

## 8. Done when

- `boot --frames 1400 --screen-out` holds the four menu titles' glyphs and the drive icons (and the Trash)
  at `$0F8000` — and the new row is green, with the falsifier (`0` non-pattern pixels in the band) recorded
  from the tree before the fix;
- `boot --click X Y` on a menu title drops a menu into the screen, dumped while held;
- `scripts/validate.sh` PASS, G8 inside 6.66, the CPU corpus 317 500/317 500, the pair quoted and blessed;
- `check-blitter`/`check-video`/`check-picture`/`check-view` unchanged in count.

Then: a comment on #182 with the four rows and the fix's numbers; a comment on **#165** saying whether a
boot can now blit (menu drop = `vro_cpyfm` with `Blitmode(1)`); the after-record; and the brief stamped.
