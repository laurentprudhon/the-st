# `#262` after — the double view was the blitter's suppressed word

**2026-12-12, on `262-double` off `main` at `92c30f9`.** Three commits: the instrument (`5e05769`),
the row and the correction (`79068c2`), and the fix the ruling asked for (`00406f5`). The owner's word
was "fix the implementation and rewrite blitter.md", so the corner `design/blitter.md` §8 had left to
`#103` is now the model's own reading, graded by a row that did not exist this morning.

## The measurement the brief's §2 asked for — and it is the machine's, not the page's

`boot --screen-out` is the 32 000 bytes at `_v_bas_ad`; `--frame-out` is what the Shifter painted from
them. Both are the machine. **The doubling is in the first one**: at the moment the owner's picture
shows, the guest's own screen RAM already holds two complete copies of the icon and of `DISK A`.

| the pristine desktop (`runs/20261212T114447Z`) | the A: cell, rows 11–50 |
|---|---|
| the icon's ink columns | `x 24…47` |
| the same cell after the press, from `_v_bas_ad` | `x 20…47`, the band `x 20…23` solid in all four planes |

§2's second branch is closed: no rect was painted twice and no `at` cursor slipped. `ui/main.js` is
downstream of a raster that is already wrong, and a page that hid it would fail `check-picture`.
**The offset is 4 GEM pixels, not 8** — his 9–10 px on an 817-px canvas is 3.5–4 px at the browser's
≈2.55 px per GEM pixel, and 4 px is exactly one `SKEW` in a 16-pixel plane word.

## The cause, from the chip's own register file

One press on the A: icon makes the AES redraw the cell through U101: **83 transfers** against the
boot's **5** (the boot's desktop is CPU-drawn, which is why the boot is right and everything the AES
redraws afterwards is not). One painting line, traced from the chip's registers:

```
src $019a56  dst $0f9a58  sx −2  dx −8  dy −144  xc 3  yc 32
EM $f000/$ffff/$0fff   HOP 2   LOP 7 (then 4)   SKEW 4   NFSR 1   reversed
```

Three destination words a line, two source words, `SKEW 4` spilling the third — and `NFSR`
suppressing the line's last source read. The remainder is the only carrier of the window; with the
model's old reading it was not touched at that word, so the third word was written with the window the
second read left: `$0FFF` where the guest's own arithmetic wants `$00FF` — four pixels of solid ink at
the cell's left edge in every plane, and the `AND NOT` pass that follows cannot clear what the `OR`
pass did not paint.

The oracle is the same guest on the CPU path: at `665a6f5^` (`#165`'s parent, the decode shut) the same
click draws the icon **once** — 124 changed pixels against the pristine desktop, all of them the
pointer.

## The witnesses, before and after

changed pixels are against the pristine desktop's `_v_bas_ad`; `face_desktop` is the boot's own count
of ink in the desktop's area (`design` note: a highlight *lowers* it, so the two are quoted together).

| the same boot and the same click | transfers | changed px | `face_desktop` | the A: cell |
|---|---|---|---|---|
| no blitter at all (`665a6f5^`, the CPU path) | 0 | 124 (the pointer) | 1282 | single — the oracle |
| before: the remainder untouched | 83 | 622 | 1345 | doubled, 4-px band |
| after: the shift and the latch | 83 | 480 | 1291 | single, byte-identical to the oracle's cell |
| two presses (the dialog path), before | 96 | — | 1817 | icon and `DISK A` doubled |
| two presses, after | 96 | — | 1789 | single |

The boot's own pair is unmoved by any of it — `frames_to_desktop` 789, `face_bar` 389,
`face_desktop` 1307 — because the desktop's first painting is the CPU's. That is also why this ticket's
sharpest proof is not a fold: it is the icon drawn twice in the machine's own raster, once by each
path.

## What landed

- `5e05769` **the second press.** `--click` pressed once and held; a single press only *selects* an
  icon, and the drive — the owner's `I/O error number 35` dialog — opens on the double click. Two more
  pointer events, 46 and 52 frames after the first, inside the AES's own double-click window. No gate
  row passes `--click`.
- `79068c2` **the corner, graded.** `check-blitter` gains the row the corner never had, and §8's
  paragraph is corrected in place (the leak is the *suppressed word's own* operand, not "the next
  line's first").
- `00406f5` **the fix.** `Blitter` keeps the die's bus latch (`dbusLatch`/`bltOut`) and moves the
  remainder at the suppressed word, before the operand is taken; the row's six words move from
  `$4000 $3444 $3444 …` to `$4000 $3444 $1337 $2000 $1222 $0111`, its arithmetic still written out in
  the row's own comment. §8 is rewritten: the corner is the model's reading, the guest is its
  evidence, and what remains for `#103` is the *second* effect Hatari draws (a repeat of the shift
  after the write) which no guest here can see.

## The finding beside the ticket

The page was never in it (`ui/main.js` draws rects of bytes that are already doubled), so nothing in
the host layer needed touching: the rect diff, the payload and the canvas are all downstream. That is
`#262`'s brief §2 answered in the negative for the second branch, and it is worth one sentence in the
record because an earlier look (#235) had filed the same symptom as a page offset.

## Traps this session paid for

1. **`NFSR` suppresses the read, not the word.** Any row that measures the shifter must prime the
   remainder first: `skewRegs` has no reset but power-up, so the first window of a transfer carries the
   previous transfer's state (it read `$4567` where the arithmetic said `$4000`).
2. **The AES writes the blitter's byte fields as bytes.** `$3A`/`$3B`/`$3C`/`$3D` arrive as size-0
   accesses with the value in both lanes (`0x0707`); a trace that takes the word reads `LOP 7` as
   `$0707` and the whole setup as garbage.
3. **A single press is not an open.** `--click`'s press selects; the two blocks of 39 transfers a click
   produces are the select and the deselect, not a redraw bug.
4. **`face_desktop` is a count, not a picture.** An inverted highlight *lowers* it while the cell's
   changed-pixel count rises; quote the second when the subject is a drawing.
5. **The oracle is a one-command tree.** `git worktree add --detach <dir> 665a6f5^` boots the same ROM
   with the decode shut, which is how a blitter path is graded against the CPU's without a second
   emulator.
6. **A one-line semantics change can be invisible.** Moving the shift *after* the operand (the RTL's
   literal `nfsrCycle` placement) changes nothing at all: the next read shifts again and displaces it.
   The measurement that separates the readings is the *operand's* value, which is why the row pokes the
   destination `$1234` — a zero fill and a repeat of the last read both hide in it otherwise.

## The bar

`scripts/validate.sh` on `00406f5`, clean tree, `TMPDIR=/opt/data/cache/scratch-262` — stamp
`runs/20261212T170219Z` — PASS, 1 569 `ok`, 0 `FAIL`, G8 6.83 ms of the 7.00 budget (n 1 179, i7-12700H
x 20, 37 648.3 pops a frame), and the boot's own rows as they stood before it.

**Two gate runs, and both series are kept.** The first, on the pre-fix tree (`79068c2`,
`runs/20261212T165804Z`), read **FAIL — G8 7.43 ms** (6.72 on the desktop) with every other row green:
it ran while this session was building a parent worktree and two Debug boots beside it. The second, on
the landed tree with the box to itself, read 6.83 (6.37). Both carry `pops_per_frame` 37 648.3 and the
same desktop frame, so they are two readings of one workload and the difference is the host — and
neither can be the change: no boot transfer is `NFSR`, and G8 measures the boot. The landed gate is the
second run; the first is quoted here so the pair is visible rather than the lucky number alone.

The pair this ticket must not
move: `frames_to_desktop` 789, `face_bar` 389, `face_desktop` 1307.
