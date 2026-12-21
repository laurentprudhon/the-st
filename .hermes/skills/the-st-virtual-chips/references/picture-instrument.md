# Turning the machine's picture into something comparable

The picture is an instrument with its own calibration. A witness that says "the desktop is
identical" is a claim about `Video.Frame`, and until the frame's layout and the screen decode are
both proven, a difference (or an identity) proves nothing. This file is the recipe and the traps;
the assertion that the paint *is* the screen belongs in a check row, not in a session's notes.

## 1. What `Video.Frame` holds

- **840 × 284 words**, 16-bit, PAL with borders (`Video.ColourColumns`/`ColourRows`).
- **0RGB, one 0–15 nibble a channel**, and the nibble is the *rotated* one (`Video.Rotate`): scale a
  channel to a byte with `nibble * 17`, never with `255 / 7` — the latter drops the nibble's top bit
  and turns a desktop into a dithered noise field that still looks "almost right" in a thumbnail.
- **Each logical pixel is written twice**: `_colour[column + pixel*2]` and `+1`. The content is
  320 × 200 in a 640-column window; a comparison that treats the 840 columns as pixels finds
  spurious differences everywhere.
- **Window and border**: rows `39…238` and columns `100…739` carry the picture
  (`SystemControlUnit.FirstActiveLine`/`ActiveLines`, `Video.LeftBorderColumns`/`PictureColumns`);
  everything else is palette colour 0's fill.
- **`FrameFirstTick` is the raster frame's first tick** (`instant − instant % 641 024`), and the copy
  happens at the last active line's last group. A run that ends inside a raster frame hands out the
  *previous* picture — read the stamp and compare it with the run's end before quoting a `sha256`.

A P6 writer is twenty lines: header `P6\n840 284\n255\n`, then per word three bytes
`((w >> 8) & 0x0F) * 17`, `((w >> 4) & 0x0F) * 17`, `(w & 0x0F) * 17`. Keep the file out of the tree
(`runs/<stamp>/`), hash it, and treat the hash as the witness. **Run it twice**: two runs of one
build must give the same bytes, or the picture is not a measurement and no comparison below means
anything.

## 2. What the screen holds

The guest's screen base is `_v_bas_ad` (a sysvar, so peek the long at the symbol's address); the
chip's is `SystemControlUnit.VideoBase` (three latches, A23–A16 / A15–A8 / A7–A0, only `A0` clear).
**Assert they are equal before comparing a picture.** A model that loses `A16` fetches 64 K below the
screen and paints unrelated RAM; the picture is then a plausible pattern that no gate row can catch,
because a check that builds its own screen never reads the boot's.

`boot --screen-out PATH` is the harness's own dump: the 32 000 bytes at `_v_bas_ad` followed by the sixteen
palette words (big-endian, the part's order), both bases and the hash printed beside them
(`screen=32000 bytes+16 palette words  base=$0F8000  videobase=$0F8000  sha256=…`). That file — not the
picture — is what says whether a missing glyph or icon was the guest's or the paint's: the picture is the
paint, the dump is the guest's bytes, and only the pair separates them.

Low res, 4 planes, **group-interleaved**: a line is 160 bytes and a 16-pixel group is eight bytes —
`base + line*160 + (x/16)*8 + plane*2`, word big-endian, pixel `x`'s colour bit `p` is bit
`15 - (x % 16)` of plane `p`'s word. **Plane-sequential (40 bytes a plane) is the wrong layout** and it
is the mistake that made a hand decode disagree with the picture on 23.6 % of the window in #178: the
fetch walks the line with a `+2` step precisely because the four plane words of a group are
consecutive. When a decode's answer is "23 % different at every shift", suspect the layout before the
paint.

## 3. When the two disagree, do not pick a side

A hand decode and the paint disagreed on **23.6 %** of the boot's window, and no shift of
0/1/2/4/8/16 pixels improved it (23.6–23.7 % at every shift). That reading is uninformative: it says
"one of these is wrong" and nothing more. (Settled in #178: **both** were — the hand decode used the
plane-sequential layout of §2, and the paint took the group's words from the shared data bus. A
difference that survives every shift is a *bit assignment*, not a geometry: suspect the layout, then the
plane order, then the record behind each word.) Settle it with a row that has no opinion to defend:

1. a `Bench` writes a known 4-plane pattern into RAM at a base that exercises the grid — one base
   with a low byte in the middle of a group, one with `A16` set (a base bug is caught by the second);
2. write `$FF8201/03/05` and run two raster frames;
3. assert every window column of `Frame` equals the RAM bit it comes from, plane by plane.

That row is red on an unfixed base and green on a faithful paint, and only after it is green does a
boot's picture become evidence.

## 4. What the shape of a difference means

Diff two pictures only after both are the screen. Then the shape names the layer:

| shape | layer |
|---|---|
| a whole column missing or doubled | the end masks (the guest's own registers) |
| the last word of every line | the operation table's index |
| a diagonal edge / a 16-pixel shear | the skew, or a group painted from the wrong four `MD` words |
| a texture whose *phase* differs over a whole area | the guest's fill alignment — not the blitter's arithmetic |
| the menu band or the icons absent, the rest painted | the guest's text/bitmap path, not the paint |

A phase difference with **zero** register writes at the block is the guest drawing differently, not
the chip answering differently — say so, and instrument the guest (`boot --trace`, then diff and
resolve the first divergent PC through the `.sym`) instead of reading the part's code again.

## 5. Determinism is part of the measurement

Two runs of one build, same `sha256`: the picture is reproducible. If two runs differ, the guest is
reading uninitialised memory or a host-timed value, and no pre/post comparison can be attributed to
the change under test — find that first.

**Two frames of *one* run are the sharper test, and they name the culprit.** Dump the screen and the
committed picture at frame *a* and at frame *b*: if the two screens are byte-identical while the two
pictures differ, the paint is the variable and the guest is not — measured as 25 021 of 64 000 window
pixels between two frames of one run, over a screen that did not change a byte. That single reading turns
"the picture moved" from a guest hypothesis into a paint defect (§7), and it costs two runs with
`--screen-out` and `--frame-out`.

## 6. A comparison is vacuous until something counts the path it is meant to witness

An identity between two pictures proves a block's arithmetic only if the block ran. Pair every picture
comparison with a counter at the door (one increment per call the guest makes into the block) and quote
it in the same sentence as the hash: "one access in the whole boot — the detection's read — and no
transfer" is a result that says the witness is void, not that the chip is right. When an idle workload
cannot reach the path, the witness needs an action (an input-driven redraw, or a guest call through its
own VDI), never a longer run.

But **"no register writes, so the guest must have drawn differently" is a false inference** (#178). A
desktop came out 35 % different between two trees that differ only in whether `$FF8A3C` answers, with
zero blitter writes in either — and the cause was the paint, not the guest: the group's four `MD`
records were located by instant, and the flip changed how many *bus reads* shared that instant. Before
blaming the guest, prove the paint first (§7): a picture that is not the screen makes every
diff-between-two-trees a diff between two races.

## 7. The data bus is shared, so a group's four words are a *sequence* question

`MD0–MD15` is the machine's data bus. The System Control Unit writes a record on it for the video
fetch's four words **and** for every CPU read and every interrupt acknowledge
(`SystemControlUnit.PerformBusCycle`), so at the desktop — 38 000 bus cycles a frame — many `MD` records
share a group's instant. `IndexAtOrBefore(instant) - 3` therefore reads whatever was on the bus last,
not the fetch; the paint shifts its planes onto the intruder and no counter shows it.

The four records that belong to a group are the four immediately **before the group record's sequence
number**: the controller writes them and then the group record in one step, so nothing can interleave.
`ValueLog.IndexBefore(seq)` is that read (`Video.PaintGroup(instant, groupSeq)`), and it is exact where
the instant is approximate. This is the same rule the trace's "a trace line carries the answer, not the
address" encodes: when two drivers share a wire, anchor to the record, never to the instant.

A row that catches it: `check-picture` compares 128 000 pixels at two bases. It is green on a faithful
paint and red on a base that loses `A16` **or** on a paint that reads the group's words from the wrong
index — and it is the only row that reads the boot's own bytes if the guest's work is what moves.

## 8. The page's half: the same frame number, twice

When the *page* and the machine disagree (a canvas that loses the menu bar after a burst of input), the two
candidates are the incremental paint and the machine's own frame, and the recorder that separates them needs
no browser: run the pump's own path — `MachineHost.Tick` → `FrameMailbox.TryTake` → `FrameWireEncoder.Begin`
→ apply each `FrameRect`'s bytes to a page-side buffer exactly as `ui/main.js` does (`putImageData` per rect,
1:1) → `Commit` — and compare that buffer with the picture byte for byte on every frame. A disagreement is
the wire's (a rect computed against a frame the page never drew); agreement with a bad-looking picture is the
machine's.

Three facts that make such a probe readable: `Begin` returns **null** for a frame with no changed rect and no
PCM, so a still screen produces gaps in the sequence and "only N lines printed" is not a lost frame; the
diff is against the last **committed** frame, so a mailbox drop costs nothing by design and is never the
explanation; and the ticket's colour histogram (white/green/black word counts over the 840 × 284 raster) is a
cheap fingerprint of the machine's half to quote beside the page's.
