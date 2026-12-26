# #492 — braindamage ask C: terrain and cloth differ from Hatari by a demo-timeline offset, not a machine rule (record)

Written 2026-12-25 on branch `492-ask-c` off `origin/main` `3241669c` (docs only — no source
change). Sixth sitting of #492. Brief: `docs/handoffs/the-st-492-braindamage-after-3d.md`;
previous record: `docs/handoffs/the-st-492-after-the-vbl-request.md`.

> **Correction — 2026-12-25 (#540).** The dot-sphere render is measured equal on both machines:
> the-st 154 724 clocks, Hatari 154 748 (+24, 0.016 %) — 302.20 vs 302.24 lines of 313, both
> VBL-locked at two fields an iteration (`docs/handoffs/the-st-540-after-contention-render.md` §3).
> **Hatari's render does not cross the boundary either**, so the offset this record attributed to
> the dot-sphere is not made there: at frame 10 000 the section's own loop counter `$922` reads
> 230 (the-st) against 252 (Hatari) on entry — 22 fields made **before** the section. The `$1FFE`
> pair the §3 grid read at those frames is a stale terrain word (the dot-sphere's hook `$828`
> writes only `$864`). **#544** carries the drift. The §2 byte-level agreement (matched on the
> demo's counters) stands.

**Verdict: ask C is not a rendering defect.** The terrain (frames 11 100–11 700) and the cloth
(12 400–13 200) show the same pictures in both machines once the comparison is anchored on the
demo's **own counters** rather than on `frame = hit + 6 216`; at the same counter value the RAM
and the displayed screen bank agree byte for byte. The `frame = hit + 6 216` anchor is off there
by **31 fields** (terrain) and **44 fields** (cloth) because the demo's own timeline slips a few
fields per section: its per-field loops wait on a VBL *flag* (`bsr $818`, hook `$828` sets
`$864 = −1`) — a render that overruns a field silently loses one — and the-st's render in the
section before the terrain (the dot sphere, ~9 800–10 238) measures **302.2 lines of 313**, so
it stays VBL-locked — and Hatari's measures 154 748 clocks = 302.24 lines and stays VBL-locked too
(#540). (Corrected 2026-12-25 with
`analysis-cli trace-spans`, #541: the render is 618 896 ticks = 302.20 lines; the scratch parse
that first quoted 617 456 / 301.49 paired spin iterations one short.)

## 1. The demo's counters, read on both machines

| section | counter | the-st | Hatari | gap |
|---|---|---|---|---|
| terrain | `$1FFE` word, `addq.w #1,$1FFE` in the VBL hook `$810A` (vector `$74`), reset by the section init `move.w #0,$1FFE` | frame 11 100: **`$00A4`** (164) | hit 4 884: **`$0085`** (133) | **31** |
| cloth | `$604F` byte, down 1 a field; `$6032` the base toggle; `$6036`/`$604A` the palette/rotation pair (stepped 8→9→10 and 0→2→4) | frame 12 400: `$604F` **`$66`**, `$6032` 3 | hit 6 184: `$604F` **`$92`**, `$6032` 3 | **44** |

The-st's own VBL-handler hits are one a field with no gaps — `analysis-cli probe` with
`--call-lo c3062 --call-hi c3062` gives hit 1 at clock 3 984 926 536 = frame 6 216.5 and hit
6 000 at 12 215.5, consecutive gaps 641 000–641 056 ticks (the interrupt latency's jitter) — so
the offset is not a miscounted hit on our side: it is the demo's timeline running a different
number of fields for the same amount of work.

## 2. Matched on the counter, the pictures and the RAM agree

- **Terrain** — the-st frame **11 069** (`$1FFE = $0085`) against Hatari hit **4 884**
  (`$1FFE = $0085`, read at handler entry, before that field's increment): 1 MiB RAM diff
  **951 bytes** — 898 inside the bank being drawn (`$0A3E00`'s 200 lines, the next field's
  buffer), 38 screen bytes, 13 stack. The **displayed bank `$0B3E00` is byte-identical** (the
  demo's base alternates `$0A3E00`/`$0B3E00` per field, held by the VBL hook). Both banks decode
  group-interleaved (20 groups × 4 plane words, 160-byte stride) to the same dotted mesh; the
  tube's committed picture at 11 069 has 1 389 ink pixels against the bank's 1 388.
- **Cloth** — the-st frame **12 356** (`$604F = $92`, `$6032 = 3`) against Hatari hit **6 184**
  (`$604F = $92`, `$6032 = 3`): the cloth shape matches (the tall smooth sheet, not the wider
  wave of frame 12 400); diff 5 758 bytes, all inside the two screen banks
  (`$024000…$02C000`, `$034000…$03C000` — the blit in flight), 64 bytes at `$9000`, the rest
  equal. The `$6036`/`$604A` pair sits one field apart in the two dumps because Hatari's
  snapshot is taken at VBL entry (the pair is stepped later in the field): the-st's 12 355 has
  `$6036 = $0A`, `$604A = 4`, exactly Hatari's.
- The residual colour difference in the sheets is the known 3-bit-cube conversion of
  `picture-F.ppm` against Hatari's BMP palette, not a palette defect.

## 3. Where the offset enters — not the dot-sphere render: the offset precedes the section

A grid of RAM pairs (the-st frame `F` against Hatari hit `F − 6 215`, `hatari-shots.py` dumps).
Before the terrain `$1FFE` is a stale word (the terrain's hook is installed later), so the
dot-sphere's own state is its loop counter `$922` (`subq.w #2,$922`) and the installed vector
`$74`; `$1FFE` measures the terrain from 10 500 on:

| the-st frame | Hatari hit | the-st | Hatari | `$74` both | gap |
|---|---|---|---|---|---|
| 8 500 | 2 285 | `$922 = $01F2` | `$922 = $01F2` | `$00FA` | 0 |
| 9 000 | 2 785 | `$922 = $01F2` | `$922 = $01F2` | `$D9CC` | 0 |
| 9 500 | 3 285 | `$922 = $01F2` | `$922 = $01F2` | `$D9CC` | 0 |
| 10 000 | 3 785 | **`$922 = $00E6` (230)** | **`$922 = $00FC` (252)** | `$828` | **+22** |
| 10 500 | 4 285 | `$1FFE = $0106` (262) | `$1FFE = $00EF` (239) | `$810A` | **+23** |
| 10 900 | 4 685 | `$1FFE = $0264` | `$1FFE = $024D` | `$810A` | +23 |
| terrain start | | reset at 10 936 | reset at 10 967 | | +31 |
| 12 356 / 12 400 | 6 184 | `$604F = $92` | `$604F = $92` at 12 400 | | **+44** |

Up to frame 9 500 the two machines' state agrees (only the screen banks being drawn differ); at
10 000, in the dot sphere, the-st is 22 fields (11 iterations) ahead with the same vector `$828`.
The dot-sphere render's duration is the same on both machines (#540), so the offset is made
**before** the section, between frame 9 500 and the loop's entry; the terrain's +23 and the
cloth's +44 are that offset carried forward. **#544** carries the search.

**The mechanism, in the demo's own code** (disassembled from the RAM dumps):

- `$828` (vector `$74`): `move.w #−1,$864; movem; rte` — the section's VBL hook just sets a flag.
- `$818`: `tst.w $864; bpl.s $818; clr.w $864; rts` — `bsr $818` waits for the next field.
- `$792…$7F4`: the section's loop renders a buffer, `bsr $818`, renders the other buffer,
  `bsr $818`, `subq.w #2,$922; beq exit` — two renders, two fields an iteration **only while a
  render ends before the boundary**. A render that overruns leaves the flag set, the next
  `bsr $818` returns at once and the demo free-runs at its own speed — losing fields.
- **the-st's render, measured** (`analysis-cli probe --trace 10200:10202`, then `analysis-cli
  trace-spans --from 7ac --to 7dc`, #541): the loop segment `$7AC` → `$7DC` is **642 760 ticks**;
  the wait's spin at `$818` is 210 passes, **23 552 ticks** (104 a pass); the render `$7B0` →
  `$7DC` is **618 896 ticks = 154 724 CPU clocks = 302.20 lines of 313 = 0.9655 field**, 10.8
  lines to the boundary. So here the render fits with ~10.8 lines to spare and the demo stays
  VBL-locked; Hatari's render measures 154 748 clocks = 302.24 lines and stays VBL-locked too
  (#540) — the offset is not this render's.

## 4. What it is and what it is not

- Not a video, latch, blitter or counter rule: with the demo's own counters equal, the RAM, the
  displayed bank and the picture are equal; no `src/TheST.Machine` line is involved in the
  difference (the tree is untouched by this sitting).
- It is the demo's timing fragility, not a failure: both machines play the whole demo; the
  section boundaries and the animation just land a few fields apart in their own field
  numbering, so `frame = hit + 6 216` — calibrated at hit 2 284 / frame 8 500 — is no longer an
  anchor from ~10 500 on. The rule stands: anchor on the demo's counters (or the bank phase),
  never on hit arithmetic.

## 5. Residue

Settled by #540 (`docs/handoffs/the-st-540-after-contention-render.md`): the-st's **302.2-line**
render is the documented contention model's output — 146 080 instruction-entry clocks + 8 644
clocks of one HOG blit (2 160 words × 4 + 4 grant) + 0 video/sound contention — and Hatari's
render, measured directly, is 154 748 clocks (+24): it does not cross the boundary either. The
demo's 22-field offset at frame 10 000 is made before the dot-sphere (its loop counter `$922`
differs on entry); **#544** carries the search. No machine change was asked for from either
sitting.

## 6. Files and how it was measured (scratch, `/opt/data/cache/scratch-askc/`)

- `run1/` — the-st frames 11 100–13 200 (pictures every 50–100, RAM at 11 100/11 101, 12 400/
  12 401, …); `run2/` — frames 11 067–11 070 (+ pictures); `run4/`, `run5/` — the 10 000–10 900
  RAM grid; `run7/` — 12 355–12 357 (+ picture 12 356); `run6/` — the `--trace 10200:10202`.
- `hatari-cloth/` — `hatari-shots.py --break-pc 0c3062 --hits 4884,6184,6185 --dump-hits
  4884,6184` (ram-h4884 read `$1FFE = $0085` twice on two separate runs: 9 bytes apart, the
  stack); `hatari-grid/`, `hatari-grid2/` — the hit dumps 2 285…4 685.
- `sp7/` — a scratch `ReplayProbe` printing `VideoBase`/`HeldAt($FF8201/03/0F)` a frame:
  terrain base alternates `$0A3E00`/`$0B3E00`, cloth `$031C00`/`$021C00` (stride `$30`).
- `decode_bank` in Python (group-interleaved, 160-byte stride) reproduces the bank pictures.
