# Beam raster — implement and test the accurate screen model (#403; #404–#408)

> **READY — 2026-12-16.** Design landed: **`design/beam-raster.md`** (the spec; owner's rulings recorded in
> its §1). Tickets cut: **#403** parent → **#404** (GSTMCU live raster), **#405** (Shifter plane latch and
> pixel pipeline), **#406** (the simulated tube — the machine's output — and the beam-field debug capture), **#407** (Emulator hosts the tube picture), **#408**
> (witnesses, gate, boot folds, docs). This is the single brief to implement **and test** the whole
> accurate model in one campaign. **The whole ladder is built at once** (the owner's ruling): there is no
> next-line slice, no deferral of the stopped Shifter or the mismatched planes.
>
> The earlier #392 design (`design/video.md` §Raster timing revision — 2026-12-16) is superseded by
> `design/beam-raster.md`; its R6 questions are withdrawn. #301 (overscan) is delivered by this model.
>
> **LANDED (branch `video-raster-design`), 2026-12-18.** T1–T5 implemented: the live raster
> (`SystemControlUnit.Raster.cs`), the Shifter plane latch and IR/RR pipeline (`Video.cs`), the tube
> (`Tube.cs`), the Emulator's frame snapshot and monitor geometry, and the witnesses.
> Commits: `82cae68c` (device seam option B, #410), `92e97e10` (reset/timing latch, sound,
> input-post re-bases), `27c0fbcb` (`check-beam` and the cycle-502 vertical compares), plus the docs
> commit. Green: `check-beam`, `check-view`, `check-picture`, `check-palette`, `check-video`,
> `check-video-oracles` (422 checks, 3 divergences, 22 splits), `check-counters`, `check-reset`,
> `check-input-post`, `check-sound`, `check-geometry`. **Boot folds blessed by the owner 2026-12-18**
> (*"bless the folds"*), re-measured on the #395–#402 merged tree (`origin/main` `9d23adf2`) and the
> constants updated in `scripts/cpu-shape-check.sh`:
> colour digest `a4b32e65…` / stream `3b2f617f…`, desktop executed 939, 38 571.1 pops a frame
> (8 554 339 instructions, 20 681 228 bus cycles, 5 326 945 groups); mono digest `7e165e61…` /
> stream `2f9aa99e…`, desktop executed 930, 41 217.2 pops (8 378 606 instructions, 20 515 866 bus
> cycles, 7 511 510 groups). The pre-merge beam-raster pair was `df54afbe…`/`610ebd34…`, 939 /
> `ebba0230…`/`e8924c2a…`, 930; the disk/FDC bar it replaces was `2fb604f8…`/`b6453e96…`, 864 /
> `7e7f3c05…`/`acf5647a…`, 929. **Wake chains blessed by the owner 2026-12-18** (*"bless the wake
> chains too"*) and re-blessed with `--re-bless` on the merged tree: SCU boot chain 4 044 275 →
> 4 572 816 wakes (`d1bf5572…`, first move at frame 1, the ladder agreeing to 0 frames), MFP
> 125 772 → 126 454 (`4fbf663d…`); the scripted goldens moved with the raster's wake counts —
> `scu-scripted.trace.gz` 15 116 → 29 842 lines (29 842 moved: token count, instant, line, kind,
> reason, start, group, rf), `mfp-scripted.trace.gz` 4 977 → 5 223 lines (5 006 moved).

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b beam-raster /opt/data/the-st-wt/beam-raster origin/main
cd /opt/data/the-st-wt/beam-raster

ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-beam-raster
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline before any edit (quote every number; the suite is on main since #387–#391)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video-oracles | tail -3
#   expect: video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle split(s)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video     | tail -1
tools/validation-harness/bin/Debug/net11.0/validation-harness check-counters  | tail -1
tools/validation-harness/bin/Debug/net11.0/validation-harness check-picture   | tail -1
tools/validation-harness/bin/Debug/net11.0/validation-harness check-palette   | tail -1
tools/validation-harness/bin/Debug/net11.0/validation-harness check-geometry  | tail -1
tools/validation-harness/bin/Debug/net11.0/validation-harness check-view      | tail -1
```

Do not use the shared `/opt/data/the-st` clone (other sessions' territory); use this worktree. Build Debug
**and** Release: the scheduler/harness paths are Debug-only checks, Release must still build and the G8
budget is measured in Release.

## §1 — what the tree hands you (state at `origin/main` 1867752, 2026-12-16)

- **One raster, chosen per call.** `SystemControlUnit.RasterNow` (`SystemControlUnit.cs:74`) picks between two
  constant `Raster` structs (`:102-133`): `Raster.Colour` = 313 lines × 2048 ticks (200 active from line 39,
  `DeAssertOffset = 56` **ticks**, 20 groups of 64 ticks, 160 B/line); `Raster.Mono` = 501 × 896 (400 active
  from line 66, DE 16 ticks, 10 groups, 80 B/line). There is no 60 Hz / 508-clock geometry, and no test
  machine: `BeginLine`/`EndLine` schedule from the struct's numbers (`:697-790`).
- **One mode latch in code.** `Video.Raster`/`Video.Mode` read `_shifter[0x20]` only (`Video.cs:279-312`,
  `ModeRegister = 0x20`); `$FF8261` stores a byte that nothing reads for the mode. The design's plane latch
  is written by either address, and the GSTMCU's timing latch is a second, separate copy in the SCU.
- **One fixed picture per raster.** `Video` keeps `_colour` 840×284, `_mono` 736×501 in flight and
  `_frame`/`_monoFrame` committed copies (`Video.cs:111-137`), a palette journal + pending-group hold
  (`:142-178`), a last-group commit, and `Frame`/`FrameFirstTick`/`FrameCompletions` (`:329-335`). The
  Emulator copies 477 120 words per snapshot and answers `Coherent`-gated `Picture` or `null`
  (`src/TheST.Emulator/View/FrameSnapshot.cs:154-215`), `FrameRaster`/`FrameMonitor` mirrored enums.
- **Window constants to reconcile.** `SystemControlUnit.DeAssertOffset = 3 * CycleTicks + SlotTicks = 56`
  (ticks = 14 CPU clocks = 1.75 µs). The community STE table's H test is cycle **56** (= 224 ticks, 7 µs);
  the window is 1280 ticks long either way. The design flags this as a discrepancy the accurate table
  fixes (§4.2 of the design): expect picture/window deltas and re-base the affected checks.
- **Reset split as read by #388.** `/RESET` clears `$FF820A`'s stored SYNCSEL (readback `$FC`) and the
  timing latch; the Shifter's plane latch survives; `scn.reset.regs` is `ours-right`
  (`820A=FC 8260=02 8265=01`) — must stay. After reset, the register-true state is colour timing + 60 Hz
  sync + mono plane: a mismatch (design §4.4, §1 Q1) — the first post-reset field is 263 lines,
  colour-timed, with mono-plane pixels; the boot fold may move, bless it.
- **The six suite rows on main (`tools/validation-harness/video-oracle-scenarios.tsv:7,8,10,11,12,14`):**

  | row | ours on main | Steem / Hatari |
  |---|---|---|
  | `scn.mode3.raster` | `lines=313 raster=Colour` | `lines=501 raster=Mono` |
  | `scn.mode8261.shifter` | `shifter=low` | `shifter=high` |
  | `scn.reset.timing` | `lines=501` | `lines=313` |
  | `scn.sync.60hz` | `00=313 02=313` | `00=263 02=313` |
  | `scn.mode_switch_midline` | `switch=assertion` | `switch=ok` |
  | `scn.reset.regs` | `820A=FC 8260=02 8265=01` | `ours-right` (stays) |

  `scn.reset.timing`'s oracle column is known wrong (Steem's own reset selects NTSC; Hatari's reset does
  not re-run its machine) — the new model reads **263**; the column is corrected with a dated note in #408.
- **What #387–#391 settled and this model must assume:** video decode faults (#387), masks/lanes and
  `$FF820A` readback (#388), shared 4-bit HSCROLL for `$FF8264/$FF8265` and prefetch (#389), `$FF820F`
  additive word stride (#390), the continuous 500 ns video counter with the 22-bit mask (#391). Do not
  regress them.

## §2 — the model in one screen (read the design for the tables)

1. **GSTMCU (T1):** live horizontal and vertical tests evaluated at their cycle against the live latches
   (design §4.2–§4.3); `DE = H ∧ V`; the STE raises `H` by ending `PRELOAD` (1 word hi-res, 4 words
   otherwise); `LINE` 508/512 at cycle 56; the **vertical counter steps at each line's end and the field
   ends when the matching wrap test fires** (`line == 313 && 50 Hz`, `263 && 60 Hz`, hi-res 501) — no
   `Lines` parameter; vertical tests at cycle 502; `$FF820A`'s FREQ lags RES by one CPU clock; a write is
   seen by every test after its cycle and by none before. `/RESET` clears the timing and sync latches.
   Window opens the video fetch: one word per 4 CPU clocks while `DE` is high (LOAD), one video counter
   increment per word; address arithmetic per #389–#391; `PRELOAD`.
2. **Shifter (T2):** plane latch from `$FF8260`/`$FF8261` (last wins); per-address readback cells stay
   (Q4); pixel clock 8/16/32 MHz (4/2/1 ticks) or stopped for 3 (Q5, no deferral); IR/RR pipeline with the
   4-LOAD + 16-pixel-clock reload, cross-line carry, reload-miss (16-px palette-0 artefact); palette read
   at each emitted pixel's tick; border = palette 0 (black in mono); BLANK cells = 0; mismatch plane/timing
   is the ordinary case (hidden 400-line colour mode renders).
3. **The simulated tube (T3, design §6) — the machine's display output.** A tube device in
   `TheST.Machine`, chosen by the `Monitor` start-up input: colour face 1024×758 (2 ticks/column,
   216×160 mm) or mono face 896×555 (1 tick/column, 210×130 mm). During a field it keeps its sweep buffer
   (per line `Ticks`, `StartTick`, per-tick 0RGB cells, `Window` DE spans, `Modes` plane-mode spans —
   lists, both can change inside a line) and at the VSYNC wrap projects it into the face: vertical by
   time within the field, horizontal by tick within the tube's reference sweep (2048 / 896), cells past a
   line's ticks black; `OutOfRange` flag; it commits a `TubePicture` (Width, Height, 0RGB Pixels,
   FirstTick, Fields, OutOfRange) — always the same rectangle. The **beam field** (`BeamField`/`BeamLine`,
   design §7) is a **debug artifact**: `Video.CaptureBeam` off by default, copies the sealed field out for
   `check-beam`/the teaching instrument; the tube and the host never depend on it. Replaces
   `_colour/_mono/_frame/_monoFrame`, the `Raster` buffer switch, the journal/pending hold and the
   last-group commit. Sound's block origin = the picture's `FirstTick`.
4. **The Emulator hosts the tube picture (T4, design §6.5):** `FrameSnapshot` = the committed tube picture
   (view types: Width, Height, Pixels, FirstTick, OutOfRange, Fields) + the sound block; **no monitor
   model and no projection in the Emulator** — `FrameRaster`/`FrameMonitor`/`Coherent` and the 840×284 /
   736×501 constants go. `FrameSnapshotProjection.Of` just copies the machine's committed picture;
   `ScreenGeometry`, `Seam/Projections`, `PointerScale` (live plane latch as today) and `check-view` /
   `check-geometry` re-based. The Emulator also stores the **monitor geometry table** (design §6.6;
   `Host/MonitorGeometry.cs`), per tube in face cells: the standard `Display` rect, and the
   `Minimum`/`Standard`/`Maximum` border crops — colour Display (112, 152.6, 640, 484.3), Minimum
   (16, 82.3, 920, 663.6), Standard (56, 58.1, 840, 687.8), Maximum (0, 0, 1024, 758); mono Display
   (16, 73.1, 640, 443.2), Minimum (16, 73.1, 640, 443.2), Standard (0, 0, 736, 555), Maximum
   (0, 0, 896, 555). `Display` is the centring key; hosts pick a crop (`Crop(view)`, `CropCentred(w, h)`):
   the host shows more or less border centred on the display.

## §3 — the order, and how to work it

Work **T1 → T2 → T3 → T4 → T5** in this one worktree/branch, a commit per ticket (a ticket may have
several), each ticket's own witnesses green before moving on. The parent #403 tracks the campaign; close
each child when its "Done when" holds, the parent when all five and the gate do. If a ticket turns into a
session of its own, this brief still sequences it.

| order | ticket | touch | its witness |
|---|---|---|---|
| 1 | **#404** T1 | `Chips/SystemControlUnit.cs` (+ its surface partial), raster tests, fetch/address timing | the five oracle rows' CPU-visible sides; `scn.reset.timing` → **263**; 50→60 stay = 263 lines; switch-over-263-and-back = 313 with `DE` high to 308; no assertion |
| 2 | **#405** T2 | `Chips/Video.cs` (plane latch, readback, IR/RR, palette at pixel, mode 3 stop) | `scn.mode8261.shifter`; `$FF8261=2` paints mono in colour timing; hidden 400-line colour; 8-cycle mode-3 stop shifts rows 4 px; readback cells differ; palette write lands on its pixel |
| 3 | **#406** T3 | `Chips/Video.cs` + the tube device and beam types; `Chips/Sound.cs` origin | tube picture always 1024×758 colour / 896×555 mono; 263- and 313-line fields → the same face; a 501-line field the mono face; low-res pixel = 2 columns; `OutOfRange` set/clear; sweep invariants (`Signal.Length == Ticks`, tiling, `Window`/`Modes` spans, mid-line mode write → two spans + run-width change); 313/641 024, 263/534 416, 501/448 896; capture off by default; no per-tick allocation; digest unchanged |
| 4 | **#407** T4 | `TheST.Emulator/View/FrameSnapshot.cs`, `Host/ScreenGeometry.cs`, `Host/MonitorGeometry.cs`, `Seam/Projections.cs`, `check-view` | `FrameSnapshot` = the committed tube picture + block; no monitor model/projection in the Emulator; 313- and 263-line fields → the same 1024×758 picture; 501-line → 896×555; `OutOfRange` carried; the per-monitor geometry table stored (Display/Minimum/Standard/Maximum in face cells) and a crop centred on Display keeps its centre; colour Standard = the old 840×284 raster in face rows; `check-view`, `check-geometry` green |
| 5 | **#408** T5 | all checks, `check-beam`, TSV note, docs | `check-beam` (design §8.2), gate green, boot fold blessed if moved |

**§4 — the witnesses to build and re-base**

- New `check-beam` with the eleven scripted witnesses of design §8.2 (right border, bottom border, 50→60,
  60→50, sync-scroll byte sum, mode-3 stop, STE 16-px left border, hidden 400-line colour, reset, mid-line
  palette, mid-line resolution). Each asserts on the **canvas/metadata** (`Ticks`, `Window`, painted cells,
  line count, `FirstTick`), not on screenshots.
- Re-base the existing checks that the accurate table moves: `check-video`, `check-counters`,
  `check-palette`, `check-picture`, `check-geometry`, `check-view`, `check-scu-trace`, `check-mfp-trace`,
  `check-io-widths`, `check-video-oracles`, G5/G6/G8. Every re-based number names its cause in the check's
  comment (window offset, field count, per-tick sweep, tube picture).
- Boot folds: run them; if the blessed fold moves (likely from reset-mismatch or the window offset), post
  **both** pairs (old/new) for the owner's blessing before landing; do not edit `EXPECT_DIGEST`/`EXPECT_STREAM`
  without the blessing.
- Suite oracle columns: dated note on `scn.reset.timing`'s Steem column and re-quote `ours`; any other row
  whose answer moves gets the same treatment.

## §5 — what must not move

- No new records/anchors/wires; the boot digest stays (N4). The four-at-one-instant group fold stays in the
  log; the **state** advances at the derived per-word instants.
- `scn.reset.regs` stays `ours-right` (`820A=FC 8260=02 8265=01`): `/RESET` clears the GSTMCU's latches,
  the Shifter survives; per-address readback cells for `$FF8260`/`$FF8261` stay (Q4).
- `$FF820A` bit 0 (external sync) stored and ignored; STF wakestates not modelled; genlock not modelled.
- Blitter bus occupancy, sound DMA interrupt surfaces (Timer A event count, GPIP17, SINT), Microwire: out of
  scope (their own tickets). The sound block's stamp moves to the field's `FirstTick`; that is the only
  sound change.
- The machine stays host-free: no Emulator type in `TheST.Machine`, no Machine type in the Emulator's
  public surface (ADR 0016 §2); `check-view`'s reflection row stays green.
- The `design/video.md` §Raster timing revision block stays as the record; do not delete history.

## §6 — landing

One docs commit (design + this brief + the `video.md` supersession note) and the implementation commits
on `main` (owner's convention: push to `main`, no PRs); each commit names its ticket. At the end: comment
#403 with the closing state (checks, tube picture numbers, gate, boot fold pairs, what moved), close #404–#408 and
#403, comment #392 and #301 that the beam raster landed (they are the design and the deferral it
delivers), and run `scripts/validate.sh` once from the tip (Debug) as the final gate.

## Reading list (short)

1. `design/beam-raster.md` — **the spec** (tables §4.2–§4.3, the tube §6, the beam-field debug capture §7, witnesses §8).
2. `research/gst-shifter-implementation.md` §3.3–§3.6, §4.1 — IR/RR, reload, pixel clock, palette, latency.
3. `research/gstmcu-silicon-implementation.md` §5.2–§5.3, §5.7 — slots, line/frame, reset.
4. `design/video.md` §3–§6, §10.4 and `design/system-control-unit.md` §18–§19 — what this replaces.
5. `research/ste-demo-techniques.md` §1–§5 — the techniques the model must make true.
6. `research/raster-midframe-design.md` — the measurements and oracle evidence behind the six rows.
7. The Oracles: `hatari/src/video.c` (`Video_Res_WriteByte` ~5691–5770, `Video_Update_Glue_State`), `steemsse-V4.2.0_R10/steem/glue.cpp:80-98,188-238`.
