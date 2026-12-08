# #185 after the palette per pixel: the paint samples at each instant, and nothing else moved

Written 2026-12-08 UTC, at the end of the session that undid fold B in the paint. Every number below is
measured on this host (`870297b033e658`, i7-12700H), and each names the command that produced it.

## 0. Where the tree is

```bash
cd /opt/data/the-st-wt/185-palette        # the worktree; /opt/data/the-st is another session's checkout
git log --oneline -4                      # the three commits, on top of origin/main's 3fe6bf9
git status --short                        # clean but for research/vendor (a symlink, never staged)
```

| commit | what |
|---|---|
| `2dd923c` feat(#185) | `Video`'s journal, the one-delivery lag, the per-pixel replay; the three call sites outside the machine take the write's instant |
| `0ab3354` test(#185) | `check-palette` (four rows), its `validate.sh` step, `scripts/make-spect512.py` |
| `6a7efce` docs(#185) | `design/video.md` §3's correction of 2026-12-08 and §4's table cell; `research/palette-per-scanline.md` §6 |

The pair did **not** move, so this is a main-line landing, not a blessing: no record, no instant, no wake.

## 1. What landed

`Video` journals its own palette writes — one entry a store, `(instant, index, value)`, a ring of 128
(a line's own count of places, `hatari/src/spec512.c`) — and the paint of a chunk replays the entries
that fall inside its sixteen pixel instants, `instant + 4·p`. `RegisterPalette` gained the write's
instant as its first parameter, handed over by `SystemControlUnit` at the bus cycle that performs the
store, exactly as the MFP's counters and the keyboard's registers already get theirs (`Timers.Register`,
`Controllers.Register`).

The three shape decisions, each forced by the physics and each written into `design/video.md` §3:

- **the paint runs one delivery late** — a chunk's pixel instants are in the future when its group is
  delivered; group *k* is painted at group *k+1*'s arrival, a line's last chunk at the next line's first
  delivery, the picture's last chunk before `CommitPicture`;
- **the replay is a cursor** — the common chunk (no write) is one comparison and then the loop the
  per-chunk paint always ran;
- **a row's palette is snapshotted at `DE`** — the latches are copied into the paint's running palette and
  the cursor drops to the head, so a write in the left border is that row's without a special case, and
  writes from the previous row cannot leak into it.

`PaletteWritesReplayed` and `PaletteWritesDropped` are reported counters (not gated): a line that carries
more writes than places loses its oldest unconsumed entry and says so rather than painting an invented
colour.

## 2. The witnesses

| witness | before (main, `3fe6bf9`) | after | the command |
|---|---|---|---|
| boot pair, `--frames 1400` Debug | `6ab0d3ca…` / `7e1efb50…` | the same | `boot --frames 1400 --out …` |
| the picture the boot hands out | `ccdf5c1b…` | the same | the same run's `--frame-out`, `sha256sum` |
| `instructions`, `batches`, desktop | 6 207 381 / 21 803 865 / 786 | the same | that run's `run.state` |
| MAME corpus, exact-clock | 317 500 / 317 500 | 317 500 / 317 500 | `cpu-tests --corpus mame` |
| `check-video` / `check-picture` | — / — | 17 / 10 assertions, PASS | the gate's own log |
| `check-palette` (new) | 5 of its rows red | **13 assertions, PASS** | `check-palette` |
| the encoder's picture (new) | 63 116 of 63 680 pixels different | **0 of 63 680** | `check-palette --spectrum runs/<stamp>/spect512` |
| `validate.sh` | PASS | **PASS** | `bash scripts/validate.sh` |
| G8 | 6.00 ms (the brief, on a quiet host) | **6.67 ms** of a 6.68 budget, desktop 7.28, n 935, 39 142.8 pops a frame (2.49 a bus cycle) | the gate's G8 row |

**The sharpest proof is the bus row, not the inverted ones.** `check-palette`'s second row has a real
68000 program store `$FF824E` after a counted delay and reads the picture: exactly one transition, at
**pixel 20 of row 50 — 4 px inside chunk 1**. On the pre-fix tree the same program splits at **pixel 32,
0 px into chunk 2**, i.e. on a chunk's edge: the write is drawn where the old paint could put it. The
raster row says the same at scale — **80 four-pixel runs a line against the old model's 20** — and the
conformance row says it end to end: a picture encoded by `scripts/make-spect512.py` (4-plane bitmap, 80
palette writes a line, the expected raster from the script's own inverse rotation) is drawn **0 pixels
different in 63 680**; the pre-fix tree draws 63 116 of them wrong.

The falsifier, in full, is `runs/20261208T005649Z/spect512/falsifier.txt`: the same check built against
`git archive main` with only the `RegisterPalette` signature adapted. Row 1 reads 12 of 320 pixels wrong
with 16 of 16 in the chunk (the write moves to the chunk's edge), row 2 splits on a chunk boundary, the
raster reads 20 runs a line and 63 680 of 63 680 pixels differ.

The picture artefacts are `runs/20261208T005649Z/spect512/`: `source.ppm` (the generated picture — a hue
sweep, continuous by construction), `expected.ppm` (the encoder's quantisation), `emulated.ppm` (the
machine's own frame — **0 pixels different from `expected.ppm`**, checked after the copy),
`source-vs-expected.png` and `compare.png` (side by side and stacked, 2× nearest-neighbour for a reader's
eye), and the fixture the check loads. They sit in the worktree and are
**mirrored into `/opt/data/the-st/runs/20261208T005649Z/`** with the gate's log, because a worktree's
`runs/` is git-ignored and goes with it.

## 3. G8: the number, and why it is a host reading

`validate.sh` reads **6.67 ms of a 6.68 budget** (desktop 7.28, n 935, 39 142.8 pops a frame, 0.00 MB a
frame) — green, but ~0.6 ms above the 6.00 the brief quoted, because the host was carrying sibling
sessions' harness boots through the session: the gate's own row was taken between `loadavg` **1.81**
(00:56:49, the run's first `uptime`) and **2.01** (01:06:09, its last), with `procs=2` observed on
almost every poll. The alternating pairs are the instrument for the claim "the paint is free", and they
were taken under the same contention, at `loadavg` 2.1–4.1:

```
bash ab-pair.sh bin-parent parent bin-child child 4 1400 <worktree>
  pair 1 (AB) parent 7.55 desktop 9.27 | child 7.53 desktop 7.78 | delta +0.02  load 2.13
  pair 2 (BA) parent 8.09 desktop 8.31 | child 8.29 desktop 8.66 | delta -0.20  load 4.08
  pair 3 (AB) parent 7.54 desktop 7.81 | child 7.74 desktop 7.82 | delta -0.20  load 3.92
  pair 4 (BA) parent 7.42 desktop 8.04 | child 7.52 desktop 7.84 | delta -0.10  load 3.49
```

Median of the four overall deltas **−0.15 ms**, every one inside the noise floor, and `pops_per_frame`
identical on both sides (39 142.8 the gate; the pairs' `alloc_mb_per_frame` 0.00 both): the paint is at
parity, and the absolute is the host. A quiet re-take was not available in this session; if the owner
wants the 6.0x figure re-quoted, `validate.sh` on a quiet box is one command.

## 4. Found beside the ticket

- **A palette store's instant is now a parameter, and the chip's own clock was never it.** With the paint
  reading per pixel, `Video.Clock` (the chip's last resume) would have stamped a journal entry up to 64
  ticks early; the write's instant has to come from the chip that performs the cycle. The anchors are
  still stamped with `Video.Clock` — a declared consequence of chip-carried clocks, unchanged here.
- **The bus row's delay is calibrated, not derived.** `dbra`'s step on this machine is a whole chunk
  (16 clocks), so the loop's count alone can only land a store on a chunk's first pixel; one `nop` after
  it moved the split 8 px (32 ticks). The row therefore *reports* the pixel and asserts the shape, not a
  tick — a CPU timing change moves the split and the row says where.

## 5. Traps that were real

1. **`RowStart` is not where a row's palette begins.** The paint is one delivery late, so `RowStart` runs
   ~64 ticks into the row — after any write in the left border and after the row's first chunk's own
   writes. Snapshotting there re-applies them. The snapshot is taken in the delivery path, before
   `RowStart`'s border fill, and the journal's cursor is dropped at the same moment.
2. **The last chunk of the picture must be flushed before `CommitPicture`, and the last chunk of a line
   before the next row's snapshot** — in that order, or the picture carries 32 columns of the previous
   row's palette. Both flushes are in `PaintGroup`, one at the line change and one at `lastOfPicture`.
3. **`_palette` is the truth and the journal is only the past.** `_palette` is updated on every store
   regardless of the journal, which is what makes the row snapshot correct even when the journal has
   dropped an entry.
4. **The conformance row writes `emulated.ppm` into the directory it loads.** Running it against the
   *pre-fix* tree with the same fixture therefore overwrites the good frame with the falsifier's — which
   happened here, and an `emulated.ppm` copied from that run differs from `expected.ppm` in 63 116 of
   63 680 pixels. Falsify against a **copy** of the fixture, and check `expected` vs `emulated` is 0 before
   calling an artefact done.
5. **A generated source must be continuous.** The first fixture swept blue as `(x·7 + y·11) mod 256`, a
   sawtooth that jumps 249 → 0 *inside* a four-pixel run: the quantiser is right to average the run and
   the picture is right to show the average, but 5 212 of 63 680 pixels then differ from the source by
   more than 40 in a channel and the preview reads as "wrong". The picture is a hue sweep now (4.5° a
   run, one step of a four-bit channel): worst channel delta 13, 0 pixels past 24, ~67 distinct colours
   a line — same 15 920 writes, same 63 680 pixels, same 0 differing.

## 6. Next

**#186** — the display's view of the four fetch dates: a presentation transform in
`src/TheST.Emulator/View/`, never a machine record (the owner's ruling of 2026-12-06). Its brief is
`docs/handoffs/the-st-186-the-four-fetch-dates.md`.
