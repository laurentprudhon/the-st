# #540 — the dot-sphere render: the budget is the documented one — 146 080 instruction clocks, 8 644 blitter, 0 contention (closing state)

**Executed and closed 2026-12-25.** Record:
`docs/handoffs/the-st-540-after-contention-render.md` (landed on `main` the same day; the merge
sha is in #540's close comment). The numbers were taken on `11b19fab` (this file's own tree) and
hold on `497c8c37`:
`git diff 11b19fab 497c8c37 -- src/TheST.Machine src/TheST.Emulator/Debugger tools/analysis-cli`
is empty, and the six quick readings were re-taken on `497c8c37`: `check-probe` **49**,
`check-trace-diff` **34**, `check-counters` **22**, `check-beam` **46**, `check-blitter` **106**,
`check-fdc` **83**. Ticket **#540** closed with the record's table; this file is the closing state.

## Next ticket

**#527** — `docs/handoffs/the-st-527-colour60-line-ticks.md` (a sibling filed it while this ticket
was executed: `Colour60`'s line is 2 032 ticks, one constant and two harness rows plus a bless).
**#528** and **#531** keep their own tickets. The study residue this sitting filed is **#544**
(below).

## What the tree hands you

| fact | value |
|---|---|
| the render, `$7B0`→`$7DC` at frame 10 201 (`probe --trace 10200:10202`, 49 746 rows) | 618 896 ticks = **154 724 clocks** = **302.195 lines** of 512 clocks = 0.96548 field; **10.805 lines** to the 313-line boundary |
| the budget | **146 080** instruction-entry clocks (94.41 %) + **8 644** blitter HOG hold (5.59 %) + **0** video/sound contention |
| instruction-entry | 16 169 instructions: the unrolled block 16 096 = 2 012 × 8 at 72 clocks a pass (12, 8, 12, 8, 8, 8, 4, 12; `movea.l (a0)+,a2` … `or.w d6,(a3)`, `$A08F0…$A2860`) = 144 864, plus the outer 73 = 1 216; every opcode's trace delta equals its MAME microcode listing charge (`scripts/microcode-walk.py --op`) |
| the blit | `$7BA` calls `$1254`: LOP 0, HOP 1, X COUNT 12, Y COUNT 180, dest `$A6CA6`, dst inc +8/+$48, control `$C0` (BUSY\|HOG), end masks `$FFFF` → 2 160 zero writes × 4 clocks = 8 640 + 4 clocks grant take = 8 644; the whole of the remainder (`$1286 rts → $7BE` = 8 660 = RTS 16 + 8 644) |
| contention | 0 clocks: `AckStrobe` = assertion + 16 ticks (`SystemControlUnit.Phases.cs:129`) — the zero-wait cycle, external slot to the CPU every 16-tick window; the display fetch takes the internal slot (80 words a line, 20 groups on the 64-tick grid, `Raster.cs:808/855/883`). The render crosses 189 display lines, 15 120 video words / 3 780 groups, and charges none of it to the CPU |
| Hatari, measured directly | 154 748 clocks = **302.24 lines**, **+24 clocks (+0.016 %)** on ours; its HOG blit runs inline in `$1280`→`$1286` = 8 664 (16 + 4 + 8 640 + 4) against the-st's split 16 then 8 660; both renders fit (10.8 lines to spare) and both loops take 2 fields an iteration (320 500 vs 320 524 clocks) |
| the rules and their sources | instruction clocks — MAME corpus gate (317 500 / 317 500 exact-clock); zero-wait cycle — `documented` (sheets 8/23, study §5.4 + #467 dated note); video internal slot — `documented` (sheets 20/23, §5.2); 4 clocks a blit access — `derived` (§4.1); grant/acquire/release latencies — `measured-elsewhere` (B2, `design/emulator-limitations.md`); HOG halts the CPU — `documented` (manual §4.3) |
| the drift | `$922` at frame 10 000: 230 (the-st) vs 252 (Hatari), both with vector `$74 = $828` — 22 fields = 11 iterations, in the section's own loop counter on entry; the offset is made **before** the dot-sphere, between frame 9 500 (`$922 = $01F2` on both) and the loop's entry; the `$1FFE` pair the #492 grid read there is a stale terrain word |

The contention model **is** the documented one as far as the record reaches. No rule moved, no
`src/TheST.Machine` line was edited, no new row entered `design/emulator-limitations.md` (B2 already
carries the arbitration latencies; M5, the average slot share, is not needed by this budget). The
#492 record's §3 attribution and its `$1FFE` grid are corrected in place.

## Residue that is not this ticket's

- **#544** — which section before the dot sphere runs 22 fields longer on Hatari (study ticket,
  filed 2026-12-25); the `$922`/`$74` grid at frames 8 500–10 000 is the brief's starting table.
- **M5** in `design/emulator-limitations.md` — the average slot share is still open (a scope on
  `BGACK`/`AS`); nothing here depends on the average.
