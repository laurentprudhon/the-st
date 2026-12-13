# #302 — medium-resolution paint: the record

**Written 2026-12-13** on this instance (WSL, Linux 6.18, `dotnet` at `/opt/data/.dotnet`). Every number
below was taken on **`abc16fa`** (the tip the brief names — `git log --oneline -1` after the `fetch`
printed it) and the work landed on branch `302-medium-res` as **`400141f`** (the law) and **`7217330`**
(the paint's hot path).

## 1. What landed, in the study's terms

The paint had one law and it was the low-res one. The fix is not a branch on the mode: it is the part's
own structure, taken from `research/gst-shifter-implementation.md` §3.3–§3.5 and §4.1 — ijor's die-level
reading of the ST Shifter family — rather than from a reference emulator's per-line converter.

- **A group is the buffer's depth.** `_ir[4]` is the sixteen-cell × four-row buffer: each `LOAD` pushes a
  word in at the top, the oldest falls out, and every fourth word the whole 64 bits transfer into the
  shift path (`_rr`). Four words a group in every mode, so the model writes one chunk a group — 4 000 a
  frame whatever is on screen.
- **The reload is the AND the study states** (§3.4): four `LOAD`s *and* sixteen pixel clocks since the
  last reload — modelled as `_loadStages` (the four-stage `LOAD` shift register) and `_pixelsSinceReload`
  (the 4-bit counter, saturating at its wrap). A delivered group spans 16, 32 or 64 clocks, so the
  counter has always wrapped by the time the fourth word lands. That is why the same four words buy 16,
  32 or 64 pixels, and it is now written down as the reason instead of as a constant.
- **The mode is the wiring.** `Chains(mode)` — four 16-bit shifts in low res (4-bit index), two 32-bit
  ones in medium (the four words are two plane-pairs: pixels 0–15 from words 0–1, 16–31 from words 2–3),
  one 64-bit one in mono (1-bit index) — and `PixelTicks(mode)` is the clock mux's ladder 4/2/1 (§3.5).
  `PixelsPerGroup = 16 × (4 ÷ chains)`. The index width is the palette stage's mask ("the bits that no
  longer line up are masked away"), so medium reads two planes and never four.
- **The palette journal's cursor follows the same clock**: `held + ticks·p` instead of `held + 4·p` (A2).
- **The mono path keeps its own loop and raster** (the ticket's trap 4) but loads the same buffer and
  reloads by the same control; its index is the one 64-bit chain's low bit.

`design/video.md` §3 gains the mode's numbers and the mechanism; §5's "medium and mono write 16" bullet is
rewritten and the dated correction under it deleted, in the code commit (A4). Three sentences the study
falsified were corrected beside them: §3's "reload is the mode's word grouping (4/2/1 words)" — a chunk's
word count, not the transfer's — and the #185 block's "`instant + 4·p`" and "sixteen pixel instants", and
the #180 block's "a colour line twenty of 16".

## 2. The witnesses

| ask | the row | before → after |
|---|---|---|
| A1 the decode law | `check-picture`'s medium paint: a 640 × 200 two-plane bitmap through the chunk path, all **128 000** pixels against the RAM bits, 640 columns one each | red → **ok** (95 040 of 128 000 differ on the old law) |
| A1 plane order | two rows, one plane each (rows 0–1) | red → **ok** |
| A1 the group count | 4 000 groups and 4 000 chunk writes a frame in medium (8 000 each over two frames) | red → **ok** |
| A2 the palette's pixel grid | two stores inside one medium group: the group splits **8 / 12 / 12** at their own instants, and the next group carries the last colour whole | red → **ok** (a × 4 cursor reads 8 / 2 / 22) |
| A3 the mode reaches the host | `$FF8260` = 01 through the bus → `MachineHost.Mode` = Medium, "640 × 200", Z × 2Z at Z 2 | red (host Low) → **ok** |

Counts: `check-video` **32**, `check-palette` **13** (both unmoved), `check-picture` **14 → 21** — the
seven are the medium paint's four, the palette row's two and the host row's one. The ticket's bar said
"one check file"; the three asks all landed in `CheckPicture.cs`, so `check-palette`'s pinned 13 stays
unmoved and the delta is stated here.

## 3. The falsifiers

`scripts/mutate-and-run.sh` (the skill's copy), one defect at a time, each built, run, restored and proved
by sha256 — logs in `/opt/data/cache/scratch/302/mut-*/`:

| mutation | row that caught it | the reading |
|---|---|---|
| `group-is-always-sixteen` (`PixelsPerGroup` → `16 * (4/4)`) | the medium pixel row + the palette row | 95 040 of 128 000 differ, first at row 2 |
| `column-step` (`columnStep` → `2`) | the same two | 95 040 of 128 000 differ |
| `palette-cursor` (`pixel * 4`) | the in-group palette row | 14 of 32 differ, first at pixel 4: `$00E0` where `$0222` |
| `half-group-stride` (`word = pixel >> 4`) | the pixel, plane, palette and latch rows | 48 160 of 128 000 differ; both plane rows wrong |
| `medium-scale` (`PointerScale` 2Z × 2Z) | the host row | pointer reads 4 × 4 at Z 2 |

## 4. Findings beside the ticket

1. **The ticket's own `Done when` says "sixteen groups a line"** — a medium line carries **20** groups of
   four words (80 words), the same 20 as low res. The row that landed counts 20 × 200 = 4 000 deliveries
   and 128 000 pixels, which is the ticket's intent; the count sentence is corrected here.
2. **The bench writes no `$FF820F`** (LINEWIDTH): a medium screen's line is 160 bytes, which is the
   register's default step; the model's `$FF820F = 1 → 320` is the wide-line reading and would shift the
   fetch. Written down in the bench's comment so the next reader does not "fix" it in.
3. **The first loop shape cost ~0.35 ms a frame and was replaced in `7217330`.** 400141f's paint read the
   index through a loop over the chains and stored through a loop over the columns — the law was right and
   the per-pixel count was not. The G8 pairs below are both shapes; the record keeps both because the
   first one *is* the evidence that the instrument can see this class at all.
4. **The mono path shares the buffer but not the loop** — the study's transfer is always four words, so
   the state is the part's; the raster, the palette bypass and the inverse latch stay mono's own. This is
   the boundary the ticket's trap 4 draws, and it held.

## 5. The bar

- `check-video` **32 `ok`**, `check-palette` **13 `ok`**, `check-picture` **21 `ok`** (from `7217330`'s
  build, the tree the gate ran on).
- `boot --frames 800` on `7217330`: `97a0e6ca…` / `c9f4c5ef…`, desktop **789**, batches **18 271 640**,
  **38 072.2** pops a frame — **identical** to `abc16fa`. The paint writes no record and takes no wake, so
  the pair was the ticket's negative witness and it did not move: **no bless is owed**.
- `scripts/validate.sh`, stamp **`runs/20261213T153229Z`**, run on the committed tree `7217330`:
  **1 685 `ok`, 1 `FAIL`** — the FAIL is G8, and it is the box's:

  > `FAIL  G8: 9.07 ms a frame of 20.03 (budget 7.00, 8.02 on the desktop) — n 1179, 12th Gen Intel(R)
  > Core(TM) i7-12700H × 20, 37 641.0 pops a frame (2.49 a bus cycle)`

  The parent is red on its own, with no child in the comparison: `boot --frames 1400` (Release) in a
  detached worktree at `abc16fa` read **8.17 ms** (7.42 on the desktop), same pops 37 641.0. The box
  carried the page server (`TheST.Host --port 8080`, ~34 % of a core) and `loadavg` 2.8–4.1 throughout.
  G8's absolute half is a host reading by its own comment, so nothing here is a re-run away from green.

  The pairs, alternating, same command, pops identical on both sides:

  | pair | `400141f` | `abc16fa` | delta | desktop |
  |---|---|---|---|---|
  | 1 | 9.14 | 8.74 | +0.40 | +0.73 |
  | 2 | 8.91 | 8.68 | +0.23 | +0.68 |
  | 3 | 8.82 | 8.47 | +0.35 | +0.22 |
  | 4 (`7217330`) | 8.07 | 7.99 | +0.08 | −0.07 |
  | 5 (`7217330`) | 7.83 | 7.95 | −0.12 | −0.17 |
  | 6 (`7217330`) | 8.16 | 7.75 | +0.41 | +0.50 |

  The first three are `400141f`, the last three `7217330`; the sign flips after the change, which is this
  instrument's floor, and it did not before.

  **A stamp is void when the tree moves under it**: the first gate run (`runs/20261213T150850Z`, 8.56 ms)
  was taken on `400141f`, whose paint was then replaced; its stamp was deleted rather than kept, and this
  record quotes only the run on `7217330`.

## 6. What is next

`#302` was taken on the owner's word, off the frontier; it is closed with this landing. The paint now
carries the medium law, and the family's residue is `#301` (overscan — a parked deferral with its own
mechanism and a question to rule before it can be built) and `#283`. The next sitting is the owner's pick
from the tracker, not this record's.
