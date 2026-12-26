# #544 — the dot-sphere entry drift: the per-field loops are locked; the 22 fields are made in two transitions (after-record)

Written 2026-12-26 on branch `544-dotsphere-entry-drift` off `origin/main` `1e98a4d0` (the tip is the
#540 merge; nothing above it). Ticket **#544**, filed by the #540 sitting; brief
`docs/handoffs/the-st-544-dotsphere-entry-drift.md` (rewritten to its closing state in this commit).

**Verdict: no single section runs 22 fields longer on Hatari.** The demo's per-field sections are
locked at the same rate on both machines, and the whole 22-field offset is accumulated in two
**transitions** — the steps between hooks, where the demo's script (running inside the VBL handler
chain while the main thread sits in an infinite `bra.s $213D0`) changes its vector:

| lump | where | the-st | Hatari | offset after |
|---|---|---|---|---|
| 0 | frame 7 500, both agree: `$74 = $29382`, `$D9C4 = $01FE`, `$2742A = $012C` | — | — | 0 |
| +10 | late-3D hook `$29382` ends → `$215E2` installed → `$215E2` ends → ball hook `$2743A` installed | 7 536 → 7 568 → 8 119 → 8 179 | 7 541 → 7 577 → 8 127 → 8 189 | **10** |
| 0 | ball section (countdown `$2742A`, 300 fields, −1 a field on both) | 8 179 → 8 479 | 8 189 → 8 489 | 10 |
| 0 | `$D038` section (loop `$D9C4` 510 iterations, 1 a field on both; install→end 515 / 516 fields) | 8 988 → 9 503 | 8 997 → 9 513 | 10 |
| +12 | dot-sphere entry: 30-field `jsr $100` wait, depacker, init tables, fade wait loop, hook `$828` | 9 514 → 9 732 | 9 525 → 9 752 | **22** |
| 0 | dot-sphere loop (`$922`, 498 fields, 2 fields an iteration on both, #540) | 9 732 → 10 230 | 9 752 → 10 252 | 22 |

Frames are the anchor index `F = hit + 6 215` of the #492 record (§3); the-st's probe samples sit at
raster line 157.8 of a field and Hatari's per-field samples at the wrap (line 0), so a single event's
`F` can differ by one between the columns by sampling phase alone — every difference that carries the
table is 5 fields or more.

**Why.** The demo counts fields, not clocks: its per-frame waits are `jsr $100` (`clr.w $14; tst.w
$14; beq $104; rts` at `$100`, `$C30D6` writing `$14 = $FFFF` at every VBL) or a hook-cleared flag
(`$D9CA` in `$D9CC`; `$864` in `$828`). A locked loop returns on the next VBL tick whatever the work
took; a transition step does not wait, it runs in the VBL chain — so a step whose work sits on the
field edge lands a field later on the machine that is a few clocks slower. Those clocks are small and
measured: Hatari's dot-sphere render is 24 clocks longer than ours over 154 724 (0.016 %, #540) — and
that is enough to flip a step, while no locked loop moves. **The model is right; nothing in
`src/TheST.Machine` moved.**

## 1. The measurements

- **the-st**: `analysis-cli probe` on the braindamage disks (Release), five runs: `run1` frames
  10 001 with `--state-csv` and 30 `--ram-at` dumps; `run2` `--trace 9698:9732` (500 152 rows); `run3`
  80 `--ram-at` dumps 8 450–9 760; `run4` 41 dumps 7 500–8 500; `run5` `--peek` of `$74`, `$2742A`,
  `$D9C4`, `$14` at every frame 7 500–8 209.
- **Hatari**: `scripts/hatari-shots.py` RAM grids (`hgrid` 9 500–10 000 step 25; `hgrid2`
  9 620–9 760 step 5; `hgrid4` 9 565–9 760 step 5; `hgrid5` 7 500–8 500 step 25) — and a **per-field
  word probe**: one breakpoint `b pc = $c3062 :trace :file cmds.txt` (no count, no `:once`, so it
  fires every VBL) with `cmds.txt` running `m w 0x0000d9c4-0x0000d9ca`, `m w 0x14-0x16`,
  `m w 0x74-0x78`, `m w 0x922-0x924` (`/opt/data/cache/scratch-544/hatari_fields.py`, 3 563 fields,
  195.8 s).

The per-field event table (the-st event frames from `run5`/`run3`/state.csv, Hatari from the
probe):

| event | the-st | Hatari | Δ |
|---|---|---|---|
| `$29382` hook ends (`$74 ← $FA`) | 7 536 | 7 541 | 5 |
| `$D9C4` zeroed (data, not the loop) | 7 546 | 7 553 | 7 |
| `$215E2` hook installed (`$74 = $215E2`) | 7 568 | 7 577 | 9 |
| `$215E2` ends (`$74 ← $FA`) | 8 119 | 8 127 | 8 |
| `$D9C4 = $01FE` again (data) | 8 170 | 8 178 | 8 |
| ball hook `$2743A` installed | 8 179 | 8 189 | **10** |
| `$2742A` first decrement | 8 180 | 8 190 | 10 |
| `$2742A = 0` (ball section ends, `$74 ← $FA`) | 8 479 | 8 489 | 10 |
| `$D9CC` installed (the `$D038` section; init starts 8 987 on the-st) | 8 988 | 8 997 | 9 |
| `$D9C4 = 0` (`$D038` loop ends, `$74 ← $FA`) | 9 503 | 9 513 | 10 |
| `jsr $100` wait loop (w14 = 0 in the probe) | 9 514–9 543 | 9 525–9 555 | 11 |
| `$D9C4 = $0041` (data, mid copy) | 9 601–9 605 | 9 619 | 14–18 |
| `$D9C4 = $D71E` (data) | 9 682–9 685 | 9 706 | 21–24 |
| fade wait loop (w14 = 0) | 9 700–9 728 | 9 721–9 751 | 21 |
| hook `$828` installed | 9 732 | 9 752 | 20 |
| `$922` first decrement | 9 733 | 9 756 | 22 |

Locked counts, from the same dumps: `$2742A` runs 300 → 0 at 1 a field on both (300 fields);
`$D9C4` runs 510 → 0 at 1 a field on both (510 iterations inside 515 fields of install-to-end on the-st, 516 on Hatari); `$922`
drops 2 every 2 fields on both (498 fields for 498) and stands 22 apart at frame 10 000 (230 against
252). The 30-field `jsr $100` wait is 30 fields on the-st and 31 sampled on Hatari; the fade wait is
29 and 30 — the two places where the two machines differ by one field while waiting.

**The transition's own code (the-st, state.csv):** 9 504–9 513 the post-`$D038` teardown; 9 514–9 543
the 30-field `jsr $100` palette wait (PC in the `$104` spin); 9 544–9 594 the depacker (`$10xx` and
`$11xx`, the bit-stream decoder); 9 595–9 599 entry; 9 600–9 607 the `$836` copy loop (`move.b
(a1)+,(a2)+`, 21 518 instructions a frame); 9 608–9 683 the init table loops (`$13xx`/`$12xx`);
9 684–9 693 the `$1332` loop (10 679 instructions a frame); 9 694–9 699 the `$16F0` relocator;
9 700–9 728 the `$732` palette fade (`jsr $100` twice an entry); 9 729–9 731 the `$74E` tail; 9 732
the dot-sphere loop. The same code runs in the same order on Hatari 10–20 fields later (the per-field
probe reads `$14 = 0` across 9 525–9 555, `$D9C4 = $0041` at 9 619, `$D9C4 = $D71E` at 9 706,
`$14 = 0` across 9 721–9 751, `$828` at 9 752).

## 2. Why the offset enters there, and nowhere else

- The demo has **no machine clock of its own** — every per-frame boundary is a VBL tick (`jsr $100`
  is the `$14` flag that `$C30D6` sets, a hook-cleared flag is the same idea one level down). What
  the demo measures is **how many fields a step took**.
- The locked loops (`$2742A`, `$D9C4`'s 510, `$922`'s 498) have a scripted count: they take that
  many fields on both machines, whatever the per-field work costs — the work of one dot-sphere
  render is 154 724 clocks on ours and 154 748 on Hatari (24 clocks' difference, 0.016 %, #540)
  and the loop still loses nothing because its wait (`bsr $818`) returns on the next VBL tick.
- The transition steps do not wait: they run in the VBL chain (the main thread is parked in
  `bra.s $213D0`, PC sampled `$213D4` through 7 536–8 118) and chain their work into the next
  field's handler. A step's worth of work that fits in the remaining field on one machine and
  crosses the edge on the other is one field late; the measured step sizes are +4/+2 fields (the
  `$215E2` transition) and the +1-field differences on the two `jsr $100` wait loops.

## 3. Residue

- **Which step inside each transition crosses the edge** is not pinned here (the lumps are
  aggregated over two transitions: 5 + 2 + 2 fields before the ball, and the entry's 1–4 field
  steps). The instrument would be the #540 one — `CycleCounter` on both CPUs around the VBL chain's
  per-field work — and it is the same answer either way: nothing in `src/TheST.Machine` is wrong.
  No ticket is filed: the demo timeline is already consistent (22 fields at 10 000, 23 at 10 500,
  31 at the terrain reset, 44 at the cloth) and no section's display depends on it.
- **`scripts/hatari-shots.py` breaks past ~40 ladder rungs**: the 41st armed breakpoint's command
  line arrives split (`> b pc = $c3062 :3350 ... :file /op` + `ERROR: given file '/op' doesn't
  exist!` at `/opt/data/cache/scratch-544/hgrid3/hatari.log:293`), so rung 3350 onward never fires
  and the run times out at 40 of 80 shots. The 40-rung runs (`hgrid4`, `hgrid5`) are fine. Filed as **#546**
  (one-file fix: pace the arming or send one rung per ack). The per-field probe here
  (`hatari_fields.py`) sidesteps it with one every-hit breakpoint.

## 4. Traps that turned out real

1. **The anchor `F = hit + 6 215` is only right at the anchor.** At frame 7 500 both machines agree
   (`$29382`, `$01FE`, `$012C`); by 8 450 the-st's ball countdown reads 29 against Hatari's 39, and
   the `$2742A` offset (10) equals the `$922` offset at 10 000 (22) minus the entry's 12. Never
   compare across machines by hit arithmetic in this stretch.
2. **`$D9C4` and `$D9CA` are reused as data** after the `$038` section returns: their changes at
   7 546 / 7 553 / 8 170 / 8 178 / 9 619 / 9 706 are the unpack/copy writing a new section's data,
   not counters. Only the `$D038` loop's run (8997 → 9513) is a counter.
3. **The-st's sample sits 157.8 lines into its field; Hatari's per-field sample sits at the wrap.**
   An event inside the first 158 lines of a field shows up one `F` earlier on the-st. Every
   conclusion here rests on differences ≥ 5 fields.
4. **Hatari breakpoints past ~40 rungs silently never arm** (see §3): use ≤ 40 rungs per run or one
   every-hit breakpoint with `:trace :file`.
5. **`analysis-cli` needs the env exports in the same command** (`DOTNET_ROOT`, `PATH`,
   `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`) — a bare call prints nothing and writes an empty
   trace.
6. **A `pkill -f <pattern>` kills its own shell** when the pattern is in its command line (lost a
   probe's shell twice this sitting): use `pgrep -x` or a bracketed pattern.

## 5. The bar, stamped

Docs-only; `git ls-tree -r 1e98a4d0 -- src tools tests TheST.sln | sha256sum` equals the same hash
on the docs commit (quoted in the merge comment); `src/TheST.Machine` hash unchanged. Gates on the
clean tree at `1e98a4d0`:

- `scripts/cpu-shape-check.sh 1e98a4d0` → `runs/20261226T070037Z/shape` **PASS**: corpus
  317 500 / 317 500 both columns (127 files); folds colour `6c132185…`/`d059c301…` desktop 1121,
  68 251.7 pops a frame, mono `3e21ad1b…`/`7bceed69…` desktop 1191; G8 parent 11.47 / 11.27 / 10.96
  vs child 11.55 / 11.17 / 11.12 ms, deltas −0.08 / −0.20 / +0.16, median −0.08 ms on the desktop
  (10.70 / 10.32 / 9.96 vs 10.62 / 10.12 / 10.12), 278 frames a side, 68 251.7 pops both; interface
  PASS (cpu-surface frozen, comment-states 0, gen.py Sync+Folded).
- `scripts/validate.sh` → `runs/20261226T070942Z`: **3 107 ok, 1 FAIL** — the FAIL is G8's host
  reading: 11.51 ms of 20.03 against the 11.50 budget (10.03 on the desktop), n 1399, 68 251.7 pops
  a frame, loadavg 1.07–1.03. The same single Release boot re-run alone on the quiet host
  (loadavg 0.18–0.36) reads **11.39 ms** (10.27 on the desktop), green; the shape check on the
  same tree reads G8 11.47 / 11.27 / 10.96 vs 11.55 / 11.17 / 11.12 ms, median −0.08 ms PASS.
  All other rows PASS (G1/G2 identical digests, G9 typed runs identical, L1 mono desktop 1191,
  the folds unmoved). The tree is docs-only: sources identical to the graded `1e98a4d0`.
- six quick readings re-taken on the worktree at `1e98a4d0`: check-probe 49, check-trace-diff 34,
  check-counters 22, check-beam 46, check-blitter 106, check-fdc 83.

## 6. Next

**#527** — `docs/handoffs/the-st-527-colour60-line-ticks.md` (the successor brief on `main`).
