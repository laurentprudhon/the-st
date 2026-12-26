# #540 — the dot-sphere render: 146 080 instruction clocks, 8 644 blitter, 0 contention (after-record)

Written 2026-12-25 on branch `540-contention` off `origin/main` `497c8c37`. The measurements were
taken on `11b19fab` (the brief's own tree); #519/#543 above it touches `src/TheST.Emulator/Analysis`
and `tools/validation-harness` only — `git diff 11b19fab 497c8c37 -- src/TheST.Machine
src/TheST.Emulator/Debugger tools/analysis-cli` is empty, and the six quick readings are unchanged
on `497c8c37` (49 / 34 / 22 / 46 / 106 / 83). Ticket **#540**; brief
`docs/handoffs/the-st-540-contention-render.md`, rewritten to its closing state in this commit.

**Verdict: the contention model is the documented one, and the render's 302.2 lines are its output;
no rule moves.** The render's **154 724 clocks** split into **146 080 instruction-entry clocks**
(the core's MAME-gated scripts over 16 169 instructions; 94.41 %) and **8 644 clocks of one HOG
blit** (2 160 word writes × 4 clocks = 8 640, plus a 4-clock grant take; 5.59 %). **Video and
sound contention charge 0 clocks**: the display fetch takes the window's internal slot and the
CPU's bus cycle takes the external one, one each per 16-tick window (`AckStrobe` = assertion + 16
ticks, `SystemControlUnit.Phases.cs:129`). Every term cites a source — the drawings' slot budget,
the manual's read-if-required rule, B2's measured arbitration latencies — so nothing enters
`design/emulator-limitations.md` as a new row.

**The brief's Hatari premise is refuted by measurement.** The brief (and the #492 record it came
from) said Hatari's render is ≈4 % longer and crosses the 313-line boundary. Measured directly —
`e CycleCounter` at the render's own PCs on the same disks — Hatari's render is **154 748 clocks,
24 clocks more than ours (0.016 %): 302.24 lines of 313, 10.76 lines to spare**, and its loop is
locked at two fields an iteration as ours is. The demo's 22-field offset at frame 10 000 (`$922` =
230 the-st, 252 Hatari) is already in the section's own loop counter on entry and is **not** made
in this render; the #492 record's §3 attribution is corrected in place and **#544** carries the
drift's own study.

## 1. The budget, re-taken on the tip

`analysis-cli probe --trace 10200:10202` on the braindamage disks (floppy `9079582d5988370c.msa`,
`e5afa1ae565c150c.msa` at frame 2 300), Release build: 49 746 trace rows, **row-for-row identical**
to the #541 sitting's trace. The render is `$7B0` (entry after the VBL wait) → `$7DC` (the next
`bsr $818`), frame 10 201:

| term | clocks | share | rule and source |
|---|---|---|---|
| instruction-entry — the unrolled block, 16 096 instructions (2 012 × 8) | 144 864 | 93.63 % | 72 clocks a pass: `movea.l (a0)+,a2` 12, `adda.w d1,a2` 8, `movea.l (a2)+,a2` 12, `adda.w d2,a2` 8, `move.w (a2)+,d6` 8, `move.w (a2)+,d7` 8, `movea.l d7,a3` 4, `or.w d6,(a3)` 12 — each trace delta equals its MAME microcode listing's charge (`scripts/microcode-walk.py --op <op>`; 3+1+3+1+2+2+1+3 = 16 bus cycles a pass = 32 192 in the block) |
| instruction-entry — the outer 73 instructions | 1 216 | 0.79 % | call/glue: `bsr $8E2` palette step twice (18 + 236 clocks each: two `movem` 76 + 76), `bsr $1254` + the nine register stores, `bsr $2214` + its stream prologue (three `jsr $A08F0` + one `jmp $A08F0`), the base store `move.l d0,$FF8200` + `lsr.w #8` (22), `bsr $11A8` flip (18 + 104) |
| blitter HOG hold — `$1254`, the store at `$1280` | 8 644 | 5.59 % | 2 160 word writes × 4 clocks = 8 640 (LOP 0 at `$FF8A3B`, HOP 1 at `$FF8A3A`, X COUNT 12 at `$FF8A36`, Y COUNT 180 at `$FF8A38`, dest `$A6CA6` at `$FF8A32`, dst X/Y increments +8/+$48 at `$FF8A2E`/`$FF8A30`, control `$C0` = BUSY|HOG at `$FF8A3C`; end masks `$FFFF`, so neither operand is read) + 4 clocks grant take (`Blitter.cs:506`, `_takeAt = Clock + AccessTicks`) |
| video and sound bus contention | **0** | 0 % | internal slot = video (80 words a line while `DE`, 20 groups of 4 on the 64-tick grid), external slot = the CPU, one each per 16-tick window (`design/system-control-unit.md` §3–§4; study §5.1–§5.2, sheet 23's decode; `Raster.cs:808`, `:855`, `:883`) |
| **total** | **154 724** | 100 % | 618 896 ticks = 154 724 clocks = **302.195 lines** of 512 clocks = 0.96548 field; **10.805 lines** to the 313-line boundary |

The render's span touches 189 display lines (lines 158–262 of the field it starts in and lines
63–146 of the next; the slab boundary of the probe sits ≈157.8 lines into the raster field, so the
render's start is the raster's own wrap, not the slab's line index). In that span the model opens
`DE` for **241 920 ticks = 15 120 video words = 3 780 group deliveries**, and charges **none** of
it to the CPU: the CPU's 32 192 bus cycles still answer 4 clocks each, at any phase of the window
(`AckStrobe` is phase-blind; `SystemControlUnit.Phases.cs:129-130`).

The wait at `$818` after the render is the 10.8 lines to the boundary (`$7DC` → `$7E6` is 5 536
clocks: 193 passes of the `$818` spin, the VBL interrupt and the hook `$828` inside it, the return and the next call's prologue); `$7B0` entry →
`$7E6` entry is 160 260 clocks, and the loop period measured at `$792` is **320 500 clocks = 2
fields − 12** — VBL-locked, as the demo intends.

## 2. The five questions, answered

1. **The budget.** Above: 146 080 instruction clocks + 8 644 blitter = 154 724; the remainder is
   not zero and not thousands of bus waits — it is one HOG blit, and nothing else.
2. **Which contention rule applies.** The model charges the CPU **no** wait during the display:
   every bus cycle is answered 16 ticks (4 clocks) after its assertion (`AckStrobe`,
   `Phases.cs:129`), which is `design/system-control-unit.md` §3's zero-wait cycle and study
   §5.4's dated note (#467: the `DTACK` flip-flop on `ICLK8B`, the answer one full bus cycle past
   an assertion on the 4-tick grid). That is the documented slot rule, not a shortcut: study §5.2's
   timetable gives **one external slot partner per cycle to the CPU** (sheet 23's decode),
   `DTACK` on the next `ICLK8B` edge, and the internal slot to video's 80 fetch words a line
   (48 internal slots left for sound/refresh). A 68000 bus cycle is 4 clocks = one 500 ns window,
   so it never loses a slot to the fetch. `Raster.cs` models the fetch on the SCU's own group grid
   (`StartPreload` sets `_groupNextTick`; `FetchGroup` every 64 ticks; `DE = H & V & !VBLANK` at
   `:808`) and never touches the CPU's wait. No clock in this budget comes from a video or sound
   contention term, and none is missing: the rule is the sheets' and the study's.
3. **Is there a blitter stall?** Yes — one, per render: `$7BA` calls `$1254`, which writes a HOG
   blit (`$C0` at `$FF8A3C`) of 12 words × 180 lines = 2 160 zero writes at `$A6CA6`; LOP 0 reads
   neither source nor destination (end masks `$FFFF`), so each word is one write at 4 clocks =
   8 640 clocks, plus the 4-clock grant take = **8 644 clocks**, the whole of the remainder. It
   cannot be dropped: 8 644 clocks sit in the `$1286 rts → $7BE` interval on the-st (8 660 = RTS 16
   + 8 644). `$2214` is the CPU's drawing routine (the 16 096-instruction unrolled block at
   `$A08F0…$A2860`), `$11A8` the base/scroll advance, `$8E2` the palette step; none of the others
   touches the blitter.
4. **What Hatari does differently.** Measured (below): almost nothing in this render — +24 clocks
   over 154 724 (+0.016 %), all of it CPU-side glue; the blit and the unrolled block are
   clock-identical. Its rule is the same arithmetic as ours (4 clocks a bus access; 4 + 4 clocks
   arbitration around a HOG blit, its `Blitter_BusArbitration`; 4 cycles a word for LOP 0), with
   Hatari's own release latency and instruction-edge differences making the 24. The study sources
   every term of our budget: instruction clocks — the MAME corpus gate (`--corpus mame` 317 500 /
   317 500 exact-clock, the owner's standing ruling); the zero-wait cycle and the external slot —
   `documented` (sheets 8/23, study §5.4 + #467); video fetch on the internal slot —
   `documented` (sheet 20/23, §5.2); 4 clocks a blit access — `derived` (§4.1 from the manual's "a
   read will only be performed if it is required"); grant/acquire/release latencies —
   `measured-elsewhere` (B2 in `design/emulator-limitations.md`, Hatari's own STE measurements);
   HOG halting the CPU — `documented` (manual §4.3). **Do not slow the model to match Hatari.**
5. **The decision.** The budget is the documented one; no rule is wrong against the study. This
   lands docs only.

## 3. Hatari, measured (the oracle's side)

Hatari `v2.6.1-devel` (`/opt/data/cache/hatari-build/src/hatari`), `--machine ste --memsize 1
--cpuclock 8 --sound off --vsync off` (its default cycle-exact 68000 and blitter CE), the same
two disks; disk B swapped on `$F01FE = $C60A`; trace-only breakpoints at `$7b0`, `$1280`, `$1286`,
`$7be`, `$7c8`, `$7dc` conditioned `($74).l = $828` (the dot-sphere's hook), `e CycleCounter` on
each hit; 249 iterations logged.

| interval (clocks) | the-st | Hatari | delta |
|---|---|---|---|
| `$7b0` → `$1280` (palette, `lea`, `bsr`, the stores) | 404 | 408 | +4 |
| `$1280` → `$1286` (`move.b #$C0,(xxx).w`) | 16 | 8 664 | +8 648 |
| `$1286` → `$7be` (`rts`; the-st: RTS + the blit hold) | 8 660 | 16 | −8 644 |
| `$7be` → `$7c8` (`bsr $2214` + the unrolled block + return) | 145 218 | 145 228 | +10 |
| `$7c8` → `$7dc` (base store, flip, palette, `bsr $818`) | 426 | 432 | +6 |
| **`$7b0` → `$7dc` (the render)** | **154 724** | **154 748** | **+24** |
| loop period (`$792→$792` / `$7b0→$7b0`) | 320 500 | 320 524 | +24 |

- Hatari runs a HOG blit **synchronously inside the register write's instruction** (`Blitter_Start`
  → `Blitter_Step` loop → `Blitter_FlushCycles`), so its blit lands between `$1280` and `$1286`:
  8 664 = 16 (`MOVE.B`) + 4 (arbitration in) + 8 640 (2 160 × 4) + 4 (arbitration back). The-st
  puts the store at 16 and the hold after the RTS (8 660): same 8 640-word blit, a 4-clock release
  on Hatari that the-st does not charge. A who-is-slower compare that reads one interval alone
  reads 8 648 the wrong way.
- Both renders are 302.2 lines of 313 (10.8 to spare); both loops take 2 fields an iteration
  (±24 clocks). Hatari's render does **not** cross the boundary.
- The extra 24 clocks are CPU-side glue (10 in the draw interval, 6 in the flip/palette interval,
  4 before the blit, 4 release); the 2 012 × 72 = 144 864 clocks of the unrolled block and the
  2 160 × 4 = 8 640 of the blit are identical to the digit.

## 4. The drift the #492 record attributed to this render

The dot-sphere's own loop counter is `$922` (`subq.w #2,$922; beq exit`), not `$1FFE`:
`$828`'s hook (`move.w #-1,$864; movem; rte`) writes only `$864`; `$1FFE` is the terrain's counter
(hook `$810A`, installed later) and is stale in this section.

| frame | the-st `$922` | Hatari `$922` | `$74` (both) | `$1FFE` (both) |
|---|---|---|---|---|
| 8 500 | `$01F2` | `$01F2` | `$FA` | `$0046` |
| 9 000 | `$01F2` | `$01F2` | `$D9CC` | `$0046` |
| 9 500 | `$01F2` | `$01F2` | `$D9CC` | `$0046` |
| 10 000 | **`$00E6`** (230) | **`$00FC`** (252) | `$828` | `$0046` |

At frame 10 000 both machines are in the dot-sphere (vector `$828`), and then the-st is 22 fields
(11 iterations) ahead: it entered the loop earlier. Since the loop itself runs at the same rate
(§3), the 22 fields are made **before** the loop, between frame 9 500 and the section's entry;
the terrain's 23-field gap at 10 500 (`$1FFE` 262 vs 239) is that same offset, not a new one.
**#544** carries the drift: find which section before the dot sphere runs 22 fields longer on
Hatari, with the `$922`/`$74` grid above and the render exonerated.

## 5. Commits, and the tree-unchanged proof

One docs commit on `540-contention` off `497c8c37`:

- `docs(#540): the contention-render study — the budget, the Hatari measurement, the drift's
  correction` — this record, the brief rewritten to its closing state, the dated correction in
  `docs/handoffs/the-st-492-after-the-anchor-drift.md` §3/§5 (its `$1FFE` grid and its "offset is
  made in the dot-sphere section" reading), and no source line.

`git ls-tree -r 497c8c37 -- src tools tests TheST.sln | sha256sum` and the same for the docs commit
are equal (quoted in the merge comment); `git diff --stat 497c8c37 HEAD -- src tools tests TheST.sln`
is empty.

## 6. Witnesses

| witness | before | this sitting |
|---|---|---|
| render `$7B0`→`$7DC` (`trace-spans`/trace deltas, 11b19fab) | 301.49 lines (#492 scratch) → 302.20 (#541) | **618 896 ticks = 154 724 clocks = 302.195 lines**, 10.805 to the boundary |
| the remainder | "the bus/video contention and the blitter stalls" (unmeasured) | **8 644 clocks = one HOG blit** (2 160 × 4 + 4), 0 from video/sound |
| per-instruction clocks | — | all 8 loop opcodes: trace delta = MAME listing charge, zero spread over 2 012 passes (12/8/12/8/8/8/4/12) |
| video overlap | — | 15 120 video words / 3 780 groups in 189 display lines, 0 clocks charged |
| Hatari's render (direct, 249 iterations) | "≈4 % longer, crosses the boundary" (#492 drift estimate) | **154 748 clocks, +24 (0.016 %), 302.24 lines, 10.76 to spare** |
| drift source | "made in the dot-sphere section" (#492 §3) | `$922` at 10 000 = 230 vs 252; the offset precedes the section; `$1FFE` grid invalid (#544) |
| `scripts/validate.sh` | — | `runs/20261225T235153Z`: **3 108 ok, 0 FAIL, PASS**; G8 10.90 ms of 20.03 (budget 11.50, 9.89 on the desktop), n 1399, 68 251.7 pops |
| `scripts/cpu-shape-check.sh 497c8c37` | — | `runs/20261225T234249Z/shape` **PASS** (corpus 317 500 / 317 500 both columns; colour and mono folds unmoved; G8 median −0.14 ms, 10.94 ms absolute under 11.50; interface PASS) |

The sharpest proof is the **two-sided one on the remaining 8 644 clocks**: the-st's gap is
`$1286 rts → $7BE` = 8 660 (RTS 16 + 8 644), Hatari's blit is `$1280 → $1286` = 8 664 (16 + 4 +
8 640 + 4), and both isolate the same 2 160 × 4 = 8 640 word writes — the blitter term is the
same in two independent models, and the video-contention term is zero in both.

## 7. Traps that turned out real

1. **`$1FFE` is not the dot-sphere's counter.** At frame 10 000 both machines read `$0046` because
   the value is a stale terrain word; the section's own state is `$922` (`subq.w #2,$922` in the
   loop), and it already differed by 22 fields. Any "state matches at frame F" check in this
   section must read `$922`/`$74`, not `$1FFE`.
2. **Hatari's HOG blit runs inside the register-write instruction.** Breakpoints at `$1280` and
   `$1286` span 8 664 clocks on Hatari (16 + 4 + 8 640 + 4) against the-st's 16; the-st's hold
   is the *next* interval (8 660). Compare the sum, and know which model charges the 4-clock
   release (Hatari) and which does not (the-st).
3. **Condition the Hatari breakpoints.** `$7b0`/`$1280`/`$1286` are executed by other code before
   the section; unconditioned, `$1280` fired 44 964 times in 20 s and the log reached 20 MB.
   `pc = $1280 && ($74).l = $828` fires 498 times, all in the section.
4. **The probe's frame boundary is not the raster's line 0.** The slab boundary sits ≈157.8 lines
   into the field; the render starts at the raster's own wrap. Computing its start line from the
   slab index (157.87) and subtracting from 313 invents a 155-line headroom where the true one is
   10.8 lines. Measure the span in ticks, divide by 512, subtract from 313.
5. **A `pkill -f` pattern matches the shell that runs it** — one call lost to killing its own
   shell twice; match the exact process (`pgrep -x hatari`, `kill <pid>`) or bracket a character.

## 8. The bar as it stands, stamped

- `scripts/cpu-shape-check.sh 497c8c37` → `runs/20261225T234249Z/shape`: child Debug and Release 0
  warnings, 0 errors; **corpus 317 500 / 317 500** both columns (127 files); **folds PASS** (colour
  `6c132185…` / `d059c301…`, desktop 1121, 68 251.7 pops a frame; mono `3e21ad1b…` / `7bceed69…`,
  desktop 1191, 17 802 497 instructions, 73 460.1 pops); **G8 PASS** — parent 11.31 / 10.88 / 11.39 vs
  child 11.34 / 10.92 / 10.94 ms, deltas −0.14 / −0.12 / −0.49, median −0.14 ms on the desktop
  (9.95 / 9.82 / 9.92 vs 10.09 / 9.94 / 10.41), 278 frames a side, 68 251.7 pops both; interface
  PASS (cpu-surface frozen, comment-states 0, gen.py Sync+Folded). Host loadavg 0.9–1.1.
- `scripts/validate.sh` → `runs/20261225T235153Z`: **3 108 ok, 0 FAIL, PASS** — Debug and Release 0
  warnings; G8 **10.90 ms** of 20.03 (budget 11.50, 9.89 on the desktop), n 1399, 68 251.7 pops a
  frame; boot desktop 1121; L1 mono desktop 1191, 18 423 079 instructions; G9 typed runs identical;
  the shape-check stamp above is the folds/corpus/G8 row beside it.
- `src/TheST.Machine` diff empty against `497c8c37`; the docs-only proof is the equal
  `git ls-tree -r <tree> -- src tools tests TheST.sln | sha256sum` hash.

## 9. What was found beside the ticket

- **The #492 record's §3 attribution is wrong** — corrected in place in this commit (dated
  blockquote; its numbers are otherwise untouched), and **#544** carries the drift study.
- **`design/emulator-limitations.md`**: no new row. Every term the budget spends is already in
  the record — B2 (`measured-elsewhere`) for the arbitration latencies, the study's §4.1/§4.2 for
  the 4-clock access, the sheets' slot budget for the zero-wait CPU cycle. M5 (the average slot
  share) stays open and is not this ticket's: nothing here depends on the average.
- **`$922` is loaded before the section** (`$01F2` at frame 8 500 onward): the dot-sphere's loop
  count is a demo-image constant; no issue.
