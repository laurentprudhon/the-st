# #392 — design the raster model for mid-frame resolution and 50/60 Hz changes

> **DESIGN LANDED — 2026-12-16 (`9c35e37` on `main`), design only.** The design is
> `design/video.md` §Raster timing revision — 2026-12-16 (#392, design) (R1–R8); its evidence is
> `research/raster-midframe-design.md`. No product code, no `Raster`/`RasterNow` edit, no TSV `ours` edit.
> **The ticket stays OPEN on the five rulings in §R6** (also the ticket's comment of 2026-12-16):
> (1) after `/RESET` 263 or 313 lines; (2) the 60 Hz vertical split; (3) the next-line write rule for slice 1;
> (4) `$FF8260`/`$FF8261` readback when they disagree; (5) value-3 stopped Shifter deferred. Slice tickets A–C
> are cut only after the rulings. Two suite oracle-column contradictions were found and are recorded, not
> edited: `scn.reset.timing`'s Steem 313 is false to Steem's reset (`reset.cpp:281-296` sets NTSC), and the
> 60 Hz line is 508 clocks in both oracles (dated note on `research/gstmcu-silicon-implementation.md` §5.3).
> A session picking this brief up again does **not** need to redo the design; it needs the owner's answers.

**Design ticket #392 (`enhancement`). Design only — no product code, no raster generation changes in this session.**
The suite commit is `6871c31` on `origin/video-oracle-suite`, based on `origin/main` `173fd0c`; `origin/main` has
since moved to `054e883`, and `git cherry-pick 6871c31` onto `054e883` is clean (verified 2026-12-16).
**#387–#391 landed (branch `video-cpu-fixes`, commits `4b0ac6d`…`bfb209a`, 2026-12-16):** on that tip the
suite reads `8 divergence(s) vs both oracles, 21 oracle split(s)` — the 30 `oracles-right` rows are fixed,
`$FF820A` now reads `$FC | stored` (#388), and D2/D3 are retired (registry: D6/D8). The suite's five rows this
ticket owns are in `tools/validation-harness/video-oracle-scenarios.tsv`:

| row | ours on `6871c31` | Steem / Hatari |
|---|---|---|
| `scn.mode3.raster` | `lines=313 raster=Colour` | `lines=501 raster=Mono` |
| `scn.mode8261.shifter` | `shifter=low` | `shifter=high` |
| `scn.reset.timing` | `lines=501` | `lines=313` |
| `scn.sync.60hz` | `00=313 02=313` | `00=263 02=313` |
| `scn.mode_switch_midline` | `switch=assertion` | `switch=ok` |

`scn.reset.regs` is `ours-right` (`820A=FC 8260=02 8265=01` after #388; the stored SYNCSEL cell clears to `00`,
whose readback forces bits 2–7 high to `$FC`): the Shifter package has no reset pin, so its plane-mode and scroll
latches survive `/RESET` while the GSTMCU sync selector clears; the design must preserve that readback split.
The other 30 `oracles-right` divergences in the suite are already fixed by tickets #387–#391 (their handoff
`docs/handoffs/the-st-video-cpu-fixes.md` is now closing state, record
`docs/handoffs/the-st-video-cpu-fixes-after.md`); this ticket is **not** their work and must not edit raster code.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b video-raster-design /opt/data/the-st-wt/video-raster-design origin/main
cd /opt/data/the-st-wt/video-raster-design
git cherry-pick 6871c31          # suite commit; clean on 173fd0c (resolve only Program.cs/validate.sh if main moved)

# fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-video-raster-design
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline (expected trailing comments; with #387–#391 landed the suite reads 8 divergences)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video-oracles | tail -3
#   video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle split(s)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-video | tail -1   # video PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-counters | tail -1 # counters PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-picture | tail -1 # picture PASS
```

**Precondition.** The design numbers assume the five rows above are measured on the suite commit (`6871c31`);
re-run `check-video-oracles` and quote those five rows before deriving anything. Do not use the shared
`/opt/data/the-st` clone; it is other sessions' territory. The suite is Debug-only; Release must still build.

## §1 — what the tree hands you (measured state)

- **One raster chosen per call.** `SystemControlUnit.RasterNow` (`SystemControlUnit.cs:74`) chooses between two
  constant `Raster` structs (`SystemControlUnit.cs:102-133`): `Raster.Colour` = 313 lines × 2048 ticks (200 active
  lines from line 39, DE 56, 20 groups of 64 ticks, 160 bytes/line) and `Raster.Mono` = 501 × 896 (400 active from
  line 66, DE 16, 10 groups, 80 bytes/line). There is no 263-line / 508-cycle 60 Hz geometry in the structs.
- **One mode latch in code despite the design table.** `Video.Raster`/`Video.Mode` read `_shifter[0x20]` only
  (`Video.cs:279-305`; `ModeRegister = 0x20`, `:310`). `design/video.md` §4 says `$FF8260` writes **two** latches
  (GSTMCU timing `mde1/mde0` and Video plane `shmode`), and `$FF8261` writes Shifter plane only; `Video` stores
  both bytes (`Video.cs:1011-1039`) but nothing reads `0x21` for the raster/plane. `WriteRegister`/`RegisterShifter`
  masks readback to `& 0x03` (#350 decision 4); `$FF820A` is stored, releases the overlay at first store, and its
  sync selector is ignored by ruling (`design/video.md` §4, §Interlace, `SystemControlUnit.Surface.cs:189-196`).
- **Mid-line re-timing assertion.** A `$FF8260 = 2` write during an active colour line flips `Video.Raster` via the
  single latch; `RasterNow` then returns the 896-tick mono geometry while the line's `lineStart + 896` is already
  behind the chip's clock: `SystemControlUnit` writes at 896 before clock 1032 (assertion; `scn.mode_switch_midline`
  records `switch=assertion`). The constant-raster design cannot represent a timed change inside a line; no line
  plan or transition queue exists.
- **Reset.** `Machine.Reset`/`SystemControlUnit` clears `$FF820A` (SYNCSEL) on the reset edge
  (`design/emulator-limitations.md`; `SystemControlUnit.cs` reset path) but keeps `$FF8260/$FF8265`; readback is
  `820A=FC 8260=02 8265=01` (`scn.reset.regs`, `ours-right`; stored SYNCSEL `00` reads `$FC` after #388), while the raster stays 501-line mono
  (`scn.reset.timing`, both oracles 313). The hardware has two mode latches and only the GLUE timing copy resets.
- **Oracle timing model.** Hatari `Video_Res_WriteByte` (`hatari/src/video.c:5691-5780`) writes the GLUE value first
  (takes effect on GLUE timing; HBL palette-mask resolution event) and the Shifter plane value second; `$FF8261`
  writes only Shifter; value `3` is high res to GLUE (bit 1 set) and a stopped Shifter. `Video_Sync_WriteByte`
  (`video.c:3056`) handles `$FF820A`; `Video_Update_Glue_State` selects `313`/`263` lines and `512`/`508` CPU cycles
  (`includes/video.h:41-48`), `501` lines / `224` cycles for 71 Hz (`Video_Reset_Glue` `video.c:905-922` writes
  `$FF820A=0` and `$FF8260 = ST_HIGH_RES` when `bUseHighRes` else low). Steem `TGlue::SetShiftMode`
  (`steem/glue.cpp:215-310`, `3` mapped to HIRES for GLUE), `SetSyncMode` (`glue.cpp:340-380`),
  `TGlue::Reset` (`glue.cpp:185-205`) and `TShifter` reset/restore (`shifter.cpp:90-105`); both oracles queue timed
  changes (`AddShiftModeChange`, `AddFreqChange`, HBL palette masks) rather than updating the current line
  backwards. Value 3 GLUE/Shifter split and the HBL timing are documented in
  `research/gst-shifter-implementation.md` §3.5 and Hatari's `Video_Res_WriteByte` comment.
- **Hardware/design readings.** `research/gstmcu-silicon-implementation.md` §5.3 (vertical counter and line clock;
  313 lines × 512 clocks; 60 Hz differs in the vertical reload), §5.6 (`INTERLACE` is the genlock sync output, not
  a display mode), §5.7 (reset); `research/archive/ste-hardware-overview.md` 6.5–6.6 (`$FF820A` bit 1 = 60/50 Hz,
  bit 0 = internal/external sync, `$FF8260` bits 00 low/01 med/10 high/11 reserved, `$FF8261` deliberately
  separable, `$FF8264/65` scroll); `design/video.md` §4, §5, §Interlace, §Overscan (#301, deferred); `design/emulator-limitations.md`
  (SYNCSEL reset and deferral register); `research/archive/hardware/02-gst-shifter-c029145.md` (50/60 sync
  config — note one archive sentence calls `$FF8260` the 50/60 config; the board register table and both oracles
  put 50/60 in `$FF820A` bit 1, keep the design's reading, cite the conflict).

## §2 — the questions, in the order they can invalidate each other

1. **What is the unit of raster geometry?** Is a frame a sequence of per-line plans (line start tick, line length,
   active window/DE offsets, group count, timing mode, plane mode) computed at line start and patched by timed
   register writes, or a transition queue on a constant line grid? State how the chosen shape coexists with #301
   (overscan: display window as a counter function, not a raster constant) without two competing raster
   descriptions, and how `SystemControlUnit.RasterNow` / `Video.Raster` / `Video.Mode` / paint see it.
2. **When does a mid-line `$FF8260`/`$FF8261` write take effect?** For a write before DE, during active display,
   during HBL/blanking, and across line/frame boundaries, give the rule for GLUE timing and Shifter plane
   separately. Quote Steem and Hatari behavior (`AddShiftModeChange`/HBL masks) and the hardware reading; decide
   whether a write affects the current line from its own point, the next line, or the next field, and prove a
   write can never backdate an event already emitted on the current line (the current 896-before-1032 assertion is
   the failure mode). Include the 8-pixel/line timing delay if the oracles model one and decide whether it is
   first-slice or a declared deferral.
3. **Two latches and `/RESET`.** Specify the split state: GLUE timing latch (`mde1/mde0`) vs Shifter plane latch
   (`shmode`); `$FF8260` writes both, `$FF8261` writes Shifter only; `/RESET` clears GLUE's copy and the sync
   selector while Shifter plane/scroll latches survive (preserve `scn.reset.regs`). What does `$FF8260`/`$FF8261`
   readback return when they disagree (the archive says readback is Shifter's value; Hatari forces `2` only when
   its host config says mono — decide whether that is host config or silicon)? Is the Shifter "stopped" state for
   value 3 in the first slice or a declared deferral (`design/video.md` §4's reversal facts; Troed 4-px hardscroll)?
4. **50/60 Hz geometry.** From `$FF820A` bit 1 (bit 0 is genlock/internal-external, stored and ignored) define the
   two configurations: 313 lines × 512 CPU cycles (2048 quarter-ticks) vs 263 lines × 508 cycles (2032), active
   lines/DE offsets/group counts, VBlank/VSync positions, frame ticks and `FrameFirstTick`, palette journal and
   picture commit, and every consumer that derives frame/line ticks (SystemControlUnit, Sound, MFP/Timer B/DE,
   Video, `Ticks`, G5/G6 group count 4 000/frame, boot folds). Which constants become per-configuration? What
   happens on a 50/60 write mid-field (same timing rule as question 2)?
5. **Witness and slice order.** Name the suite rows and existing checks that must move (`scn.mode3.raster`,
   `scn.mode8261.shifter`, `scn.reset.timing`, `scn.sync.60hz`, `scn.mode_switch_midline`; `check-video`,
   `check-counters`, `check-palette`, `check-picture`, `check-geometry`, `check-scu-trace`/`check-mfp-trace`, G5/G6,
   boot fold pairs). Propose the smallest implementation slices with a witness each and state which need an owner
   bless if the folds move. Include a refusal test for a mid-line write that must not assertion.
6. **Deferral list.** What stays out of the first implementation slice (overscan/border removal #301, interlacing,
   HBL palette-resolution masks, value-3 stopped Shifter, monitor-config readback forcing) and which ticket owns
   each.

## §3 — evidence to read before proposing (not to re-derive)

- **Hatari**: `hatari/src/video.c` `Video_GetPosition`/`Video_Update_Glue_State` (~3056, 4529-4591), `Video_Res_ReadByte`
  (~5306-5340), `Video_Res_WriteByte` (~5691-5780), `Video_Sync_WriteByte` (~3056), `Video_Reset_Glue` (~905-922),
  `Video_InterruptHandler_HSync`/VBL lines, `hatari/src/includes/video.h:41-48,127-128`.
- **Steem**: `steemsse-V4.2.0_R10/steem/glue.cpp` `TGlue::Reset` (~185-205), `SetShiftMode` (~215-310),
  `SetSyncMode` (~340-380), `AddShiftModeChange`/`AddFreqChange`, `shifter.cpp` `TShifter::Reset/Restore` (~90-105),
  `headers/parameters.h:268-276`.
- **Repo studies**: `research/gst-shifter-implementation.md` §3.3-3.5, §4.1-4.3; `research/gstmcu-silicon-implementation.md`
  §5.2-5.7; `research/archive/ste-study-transcript.md` §2-4 (register tables, `$FF820A` sync-mode table, timing
  section); `research/archive/ste-hardware-overview.md` §6.5-6.7; `docs/handoffs/u401-gst-shifter-study.md`;
  `design/video.md` §4, §5, §10.4, Interlace, Overscan (#301); `design/system-control-unit.md` §3/§4/§9/§12/§19.
- **Suite**: `tools/validation-harness/video-oracle-scenarios.tsv` rows above; `VideoOracleChecks.cs` scenario
  functions `ScenarioMode3Raster`, `ScenarioMode8261Shifter`, `ScenarioResetModeTiming`, `ScenarioSync60HzRaster`,
  `ScenarioModeSwitchMidline`, `ScenarioResetVideoRegisters`; `research/video-oracle-comparison.md`.

## §4 — deliverable and landing

Produce a **design revision** in `design/video.md` (a new dated section or in-place revision with a dated blockquote
where the file already records a ruling; ADR text stays as written if an ADR is touched) plus, if useful, a research
note under `research/` (e.g. `research/raster-midframe-design.md`) carrying:

- the state table (what the tree does today with file:line citations);
- the answer to each of §2's six questions, with the oracle/hardware citation that settles it and the open choices
  marked as questions for the owner;
- the chosen invariants (one sentence per invariant), the rejected alternatives with why;
- a proposed slice order with the witness for each slice and the explicit list of what does not move;
- a statement of what is deferred and which ticket owns it (coordinate #301).

**No product code, no `Video.Raster`/`RasterNow` edits, no scheduler changes, no TSV `ours` edits in this session.**
Land the design docs on main (docs commit), close or comment the design ticket with the decision summary, and hand
the resulting slice tickets to the owner. If the design needs a ruling before a slice lands, leave that question in
the design doc and open tickets only after the ruling.

## §5 — what must not move

- The suite's 30 fixed rows (#387–#391) and the open/split rows stay classified as `docs/handoffs/the-st-video-cpu-fixes.md`
  says; the five rows in this brief change only when their slice lands.
- `design/system-control-unit.md` §15/§18/§19 bus rules and `io-widths-divergences.tsv` D2/D3 removals are #387–#388's
  work; do not re-open them here.
- Readback split `scn.reset.regs` (Shifter latches survive reset) is `ours-right` and must be preserved when the
  GLUE timing latch is given its own reset.
- Do not copy Hatari's mono-monitor readback forcing or Steem's word-addressed scroll lanes as hardware facts; the
  design states the split and picks the register-true behaviour.
- Do not run a bless or edit `EXPECT_DIGEST`/`EXPECT_STREAM`; a design docs commit has no graded code tree and no
  gate re-run beyond the quick checks named in §0.

## Reading list

- Ticket #392; issues #387–#391 and `docs/handoffs/the-st-video-cpu-fixes.md`.
- `tools/validation-harness/video-oracle-scenarios.tsv`; `research/video-oracle-comparison.md` (suite commit `6871c31`).
- `design/video.md` §4/§5/§10.4, Interlace, Overscan; `design/system-control-unit.md` §3/§4/§9/§12/§19.
- `research/gst-shifter-implementation.md`, `research/gstmcu-silicon-implementation.md`, `docs/handoffs/u401-gst-shifter-study.md`.
- `hatari/src/video.c`, `hatari/src/includes/video.h`; `steemsse-V4.2.0_R10/steem/glue.cpp`, `shifter.cpp`.
