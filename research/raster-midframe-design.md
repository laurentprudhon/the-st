# Raster timing at mid-frame: two mode latches, the 50/60 Hz geometry, and the line plan

*Design ticket [#392](https://github.com/laurentprudhon/the-st/issues/392), 2026-12-16; design only — no product code, no `Raster` edit, no TSV edit.*
*The implementation-facing shape is the dated section at the end of `design/video.md`; this note carries the state table, the answers to the six questions of `docs/handoffs/the-st-392-raster-timing-design.md` §2, the rejected alternatives, the slice order and the owner's open questions.*
*Basis: the suite commit `6871c31` cherry-picked onto `origin/main` `054e883` (worktree `/opt/data/the-st-wt/video-raster-design`, branch `video-raster-design`), the vendored Steem SSE 4.2.0 R10 and Hatari trees, and the studies `research/gst-shifter-implementation.md`, `research/gstmcu-silicon-implementation.md`, `research/memory-bus-slots.md` and `research/video-oracle-comparison.md`.*
*Labels: `documented`, `derived`, `inferred`, `unknown`; tiers T1–T3 as the campaign uses them.*

## 1. Executive summary

| question | answer | § |
|---|---|---|
| Unit of raster geometry | a **line plan** captured at each line's start from a closed three-row `RasterConfig` table; the field's vertical layout is captured at its line 0 | 3.1 |
| When a mid-line write takes effect | at the **next line's** capture, for the timing latch and the plane latch alike; the current line's plan is immutable, so no event is backdated | 3.2 |
| Two latches and `/RESET` | SCU timing latch (`mde1/mde0`) resets to colour; Shifter plane latch survives; `$FF8261` reaches the plane latch only; readback stays #350's cells | 3.3 |
| 50/60 Hz geometry | `Colour50` 313 × 2048 ticks (20.032 ms) and `Colour60` 263 × 2032 (16.7005 ms), selected by `$FF820A` bit 1 when the timing latch's bit 1 is clear | 3.4 |
| Witness and slices | A latches+reset, B config table+sync, C immutable plan+paint, each with a suite row as its witness; a refusal test for the mid-line write | 3.5 |
| Deferrals | within-line timed writes, #301 overscan, interchange, value-3 stopped Shifter, mismatch-plane rendering, monitor readback forcing | 3.6 |

`derived` The one-sentence machine: the GLUE's timing latch and its sync selector pick one of three raster configurations, the Shifter's plane latch picks the pixel wiring, and each scan line's geometry is read once at its start and held to its end [2][16][18].
`derived` A store therefore reaches the beam from the next line and never moves a line that has already begun [16][17].

## 2. The state the tree carries, measured 2026-12-16

Baseline on the suite commit (`check-video-oracles`): 422 checks, 38 divergences against both oracles, 21 oracle splits; `check-video`, `check-counters`, `check-picture` and `check-geometry` PASS; Debug and Release build.

The five rows this ticket owns, quoted from `tools/validation-harness/video-oracle-scenarios.tsv` (`ours` column), with `scn.reset.regs` beside them for the readback the design must preserve:

| row (TSV line) | ours | Steem / Hatari | verdict |
|---|---|---|---|
| `scn.mode3.raster` (7) | `lines=313 raster=Colour` | `lines=501 raster=Mono` | oracles-right |
| `scn.mode8261.shifter` (8) | `shifter=low` | `shifter=high` | oracles-right |
| `scn.reset.regs` (10) | `820A=00 8260=02 8265=01` | `820A=FC 8260=00 8265=00` | ours-right |
| `scn.reset.timing` (11) | `lines=501` | `lines=313` | oracles-right |
| `scn.sync.60hz` (12) | `00=313 02=313` | `00=263 02=313` | oracles-right |
| `scn.mode_switch_midline` (14) | `switch=assertion` | `switch=ok` | oracles-right |

### 2.1 Where the constant geometry lives

| what | where (file:line) | today's law |
|---|---|---|
| raster chosen per call | `SystemControlUnit.cs:74` `RasterNow` | `Video.Raster == Mono ? Raster.Mono : Raster.Colour` — two constant structs |
| the two structs | `SystemControlUnit.cs:102-133` `Raster` | colour 313 × 2048, mono 501 × 896; no 263 × 508 row |
| the SCU's constants | `SystemControlUnit.cs:27-49, 143-174` | `LineTicks` 2048, `LinesPerFrame` 313, `FirstActiveLine` 39, `ActiveLines` 200, `DeAssertOffset` 56, `GroupsPerLine` 20, `VsyncLines` 19, `LineBytes` 160; `Mono*` 896/501/66/400/10/16/80 |
| one mode latch in code | `Video.cs:285` `Raster`, `:298-305` `Mode`, `:310` `ModeRegister` | both read `_shifter[0x20] & 3` only |
| `$FF8261` stored, never read | `Video.cs:1015-1039` `RegisterShifter` | byte stored at 0x21 and masked to `& 3` on readback; no consumer |
| the sync selector | `SystemControlUnit.Surface.cs:186-196` `WriteRegister` (store + overlay release), `:84-90` read net | stored, never read by timing; `/RESET` clears the cell |
| the sync bit's hardware reading | `design/video.md` §4, §Interlace; `research/gstmcu-silicon-implementation.md` §5.6 | `$FF820A` bit 1 = 50/60 Hz, bit 0 = internal/external sync (stored, ignored) |
| `/RESET` | `SystemControlUnit.cs:460-486` `ApplyReset`; `:1817` `Reset` | clears only `$FF820A` at the asserting edge; Shifter registers untouched; `design/emulator-limitations.md` §5.1 |
| line length in the scheduler | `SystemControlUnit.cs:556-560` `NextEvent`, `:690`, `:749` `EndLine` | `lineStart + RasterNow.LineTicks`, recomputed on every call |
| DE edges | `SystemControlUnit.cs:588-595`, `:665-690` | `lineStart + RasterNow.DeAssert` / `+ DisplayTicks` |
| wrap and origin | `SystemControlUnit.cs:777-782`, `:355` | `_line >= RasterNow.Lines` → `_line=0`, `_frameStart=lineEnd` |
| the absolute-grid readers | `SystemControlUnit.cs:337` `LineAt`; `Video.cs:477` `SystemControlUnitLineAt`, `:497` `instant % LineTicks`, `:736` `instant % FrameTicks` | modulo of constants; already valid only while the raster has never changed (`SystemControlUnit.cs:340-354`) |
| paint geometry | `Video.cs:470-520` colour path; `:763` mono path; `:911` mono stamp | colour uses the absolute grid; mono uses `RasterNow` and `LineNow` |
| frame constants | `Clocks.cs:26,36` `Ticks.Line`, `Ticks.Frame = 313*Line`; `Video.cs:82` `MonoFrameTicks`, `:94` `FrameTicks`; `Sound.cs:1100` `RasterTicks` | `Ticks.Frame` is the PAL frame and every consumer that means "the raster's frame" still reaches it |
| the mid-line assertion | `scn.mode_switch_midline`; `SystemControlUnit.cs:559` | a `$FF8260=2` write on an active colour line re-times `NextEvent` to `lineStart + 896`, already behind clock 1032 → the engine's write-before-clock assertion |

### 2.2 What the references say

| source | what it states | cite |
|---|---|---|
| Hatari `Video_Res_WriteByte` | `$FF8260` writes GLUE first (from the CPU bus during the cycle) then the Shifter (from bits 8–9 of the data bus); `$FF8261` writes the Shifter only; value 3 is high res to GLUE and a stopped Shifter | `hatari/src/video.c:5691-5780` [16] |
| Hatari `Video_WriteToGlueRes` / `Video_Update_Glue_State` | a write re-plans the current line's `ShifterLines[HblCounterVideo]` when it lands early enough (before `DE` and before the palette line gate) and otherwise the following lines; per-line arrays are the storage | `hatari/src/video.c:1623, 2215-3060` [17] |
| Hatari `Video_Res_ReadByte` | readback comes from the Shifter's value, masked `& 3` on STE; `bUseHighRes` forces 2 as a host config | `hatari/src/video.c:5306-5327` [6] |
| Hatari `Video_Sync_WriteByte` / `Video_Update_Glue_State` | bit 1 of `$FF820A` selects 50/60 Hz; geometry tables 313/263/501 lines and 512/508/224 clocks | `hatari/src/video.c:3056-3122`; `hatari/src/includes/video.h:41-58` [9] |
| Hatari `Video_Reset_Glue` | writes `$FF820A=0` and `$FF8260 = high/low` into `IoMem` directly — it does not run the resolution or sync handler | `hatari/src/video.c:907-922` [9] |
| Hatari 4-cycle rounding | Shifter resolution changes happen on the next rounding to 4 CPU cycles; stopped-Shifter pixel shifts 4/8/12 px from the stopped span | `hatari/src/video.c:1930-1975, :5781`; `hatari/src/m68000.c:859` [17] |
| Steem `TGlue::SetShiftMode` | ShiftMode = NewRes (GLUE copy), 3 mapped to HIRES; `AddShiftModeChange` (time, mode) and `AddFreqChange` (50/60/71) queued in a ring and applied at the cycle by the renderer | `steemsse-V4.2.0_R10/steem/glue.cpp:215-330, 1866-1881` [17] |
| Steem `TGlue::Reset` / `reset_peripherals` | ShiftMode/SyncMode cleared; `FREQ_IDX_60` (NTSC, 263 lines) set for a colour monitor, `FREQ_IDX_71` for mono | `steem/glue.cpp:188-194`; `steem/reset.cpp:281-296` [17] |
| Steem `TShifter::Reset` | resets `ShiftMode`, `Preload`, `shifter_hscroll` — the oracle resets the Shifter's latches; the real part has no reset pin | `steem/shifter.cpp:89-97`; `research/gst-shifter-implementation.md` §8 [16][2] |
| Steem geometry table | 313/263/501 lines, 508/512/224 cycles, top scanlines 63/34/35, `DE` on 60/64/14, mono 160 bytes, low/med 160 bytes | `steem/headers/parameters.h:268-282`; `steem/glue.cpp:60-99` [9] |
| GSTMCU drawings | `MDE1/MDE0` select timing (`mde1` high res), `SYNCSEL` is `$FF820A` bit 1's storage, the vertical compares sit in sheets 26–30; `INTERLACE` is the genlock output | `research/gstmcu-silicon-implementation.md` §5.2-5.6 [2] |
| GSTMCU frame | 313 lines of 512 clocks = 20.032 ms, 49.92 Hz; 60 Hz differs only in the count the vertical counter is reloaded with | `research/gstmcu-silicon-implementation.md` §5.3 [2] |
| Shifter clock mux | 8/16/32 MHz by mode; mode 3 outputs nothing (clock stopped) | `research/gst-shifter-implementation.md` §3.5 [16] |
| shifter pipeline | "16 cycles plus 2 due to internal delays" from the first `LOAD` to the first RGB value; the two-pixel latency | `research/gst-shifter-implementation.md` §4.1 [17] |
| the register table | `$FF820A` bit 1 = 0:60 Hz / 1:50 Hz, `$FF8260` bits 00 low/01 med/10 high/11 reserved, `$FF8261` deliberately separable | `research/archive/ste-hardware-overview.md` §6.5-6.6 [18] |
| the conflicting archive page | `research/archive/hardware/02-gst-shifter-c029145.md` describes the TT's 64-pin Shifter and one sentence calls `$FF8260` the 50/60 config; the board's register table and both oracles put 50/60 in `$FF820A` bit 1 | `research/gst-shifter-implementation.md` §5.10 [16] |

## 3. The answers

### 3.1 The unit of geometry is the line plan

`derived` A frame is a sequence of **line plans**, each captured at `BeginLine` from the latches in force and immutable until `EndLine` [2][17].
`derived` The constants a plan points at live in one closed table of three `RasterConfig` values [2][9][17].

| field | `Colour50` (PAL) | `Colour60` (NTSC) | `HiRes71` |
|---|---|---|---|
| `LineTicks` (32 MHz ticks) | 2048 | 2032 | 896 |
| `Lines` | 313 | 263 | 501 |
| `FirstActive` | 39 | 10 (open, §5 Q2) | 66 |
| `Active` | 200 | 200 | 400 |
| `DeAssert` (ticks into the line) | 56 | 40 | 16 |
| `Groups` × `GroupTicks` = `DisplayTicks` | 20 × 64 = 1280 | 20 × 64 = 1280 | 10 × 64 = 640 |
| `LineBytes` | 160 | 160 | 80 |
| `FirstBlank` | 239 | 210 | 466 |
| `FrameTicks` | 641 024 | 534 416 | 448 896 |
| frame rate at 32 MHz ideal | 49.92 Hz | 59.88 Hz | 71.29 Hz |

`derived` The 60 Hz row's line figures are the PAL row's with the oracles' common deltas: the line is 4 CPU clocks shorter (512 → 508 clocks, 2048 → 2032 ticks), and `DE` moves 4 clocks earlier while the window and its 20 groups stay [9][17][18].
`documented` Both oracles agree on 263 lines and 508 clocks, and Steem's `GLU_DE_ON_NTSC` 60 against `GLU_DE_ON_PAL` 64 and Hatari's `HDE_On_Low_60` 52 against 56 are the same 4-clock shift [9][17].
`derived` The model's own `DE` edges (56 and 16 ticks) are not the studies' 8 MHz clock numbers, so the 60 Hz shift is applied as the same delta (`-16` ticks) rather than as a fresh constant [18].
`derived` The vertical split at 60 Hz is the one figure neither study prints: the vertical compares are G11 `read`, and the only evidence is the oracles' common 29-line upward shift (`GLU_NTSC_TOPSCANLINES` 34 against `GLU_PAL_TOPSCANLINES` 63; `VIDEO_START_HBL_60HZ` 34 against 63) [2][9][17].
`inferred` So `FirstActive` 10 at 60 Hz is a model choice to be ruled, not a measurement [2].

`documented` Which latch selects what: the **timing latch** (`mde1/mde0`, the GSTMCU's copy of `$FF8260`) and the **sync bit** (`SYNCSEL`, `$FF820A` bit 1) select the `RasterConfig` [2][18].
`documented` The **plane latch** (`shmode`, the Shifter's copy of `$FF8260` or `$FF8261`) selects the pixel law and never the geometry [16][18].
`documented` `mde1` set means high res, so timing value 3 selects `HiRes71` just as 2 does, while the Shifter stops for 3 [16][18].

`derived` The consumers read the plan rather than a constant: `SystemControlUnit.RasterNow` returns the current plan's geometry, `Video.Mode` reads the plane latch, and `Video.Raster` (buffer family, picture family) reads the plan's geometry [17].
`derived` The paint asks `LineNow`/`FrameStart` for a line's and a field's origin, and the scheduler's `NextEvent`, `HandleEvent`, `GroupInstant` and `EndLine` read the plan and the field config (`SystemControlUnit.cs:556-790`).
`derived` **Coexistence with #301** is by construction: #301 turns the display window into a per-line field patched by a timed write, which is an edit to one `LinePlan`'s fields (`DeAssert`, `DisplayTicks`, `Groups`), not a second raster beside this one [17].
`derived` This design fixes those fields per config and freezes them for the line's life.

### 3.2 A mid-line write takes effect on the next line

`derived` **The rule**: a register store is answered as a value at once (readback), and changes the plan of the next line whose plan has not yet been captured; the line in flight keeps its geometry to its end.
`derived` That is the same rule for the GLUE timing latch and the Shifter plane latch, because both are read only at capture [2][16].

`derived` A store before `DE`, during active display, or in HBL changes the next line.
`derived` A store in the tail before a line boundary: the last store before `BeginLine` wins, and the engine's batch order decides a store at the boundary instant itself.
`derived` A store on a field's last line changes the next field's line 0, whose capture also fixes that field's vertical layout (`Lines`, `FirstBlank`, VSYNC).

`documented` Both oracles are finer-grained than this rule: Hatari lets an early write re-plan the current line (`Video_Update_Glue_State`, `ShifterLines[HblCounterVideo]`, `DisplayStartCycle`/`DisplayEndCycle` changed before they are rendered) [17].
`documented` Steem renders from a timestamped ring, applying a shift-mode change at its cycle [17].
`derived` This design declares the same-line effect **deferred** rather than approximated: the line plan has no partial-line state, and a per-cycle queue would be a second description of the line (rejected alternative 2).
`documented` The Shifter's own sampling adds a 4-CPU-clock rounding (`Video_WriteToShifterRes` comments; `M68000_SyncCpuBus_OnWriteAccess`; Steem's "2 cycle resolution as far as the GLU is concerned, 4 for the Shifter") [17].
`documented` The stopped-Shifter scrolls give 4/8/12-pixel shifts from the stopped span [17].
`derived` Under the next-line rule every such rounding is invisible, and the 4-clock rounding (4/8/16 pixels in low/med/mono), the 8-pixel shift and the two-pixel output latency are all declared deferrals [17].
`inferred` No suite row and no boot observes them: the five rows test the raster family, the plane latch, the sync count, the reset split and "does not assert".

`derived` **No backdating, as an invariant**: every event the scheduler computes for a line is computed from the plan captured at its start, so a store cannot move an instant of a line already begun.
`derived` The current assertion exists precisely because `NextEvent` re-read `RasterNow` mid-line (`SystemControlUnit.cs:559`).
`derived` Under the plan, the failing scenario (`$FF8260=2` at tick `100·2048 + 1000`) leaves line 100's 2048 ticks and 20 groups alone and makes line 101 `HiRes71`.

### 3.3 Two latches, the readback, and `/RESET`

| state | owner | written by | cleared by `/RESET` |
|---|---|---|---|
| `_timingMode` (`mde1/mde0`) | System Control Unit | `$FF8260` (through the SCU's bus decode) | **yes → 0** |
| `_sync50` (`$FF820A` bit 1) | System Control Unit | `$FF820A` store | the cell clears; see the ruling question |
| `_planeMode` (`shmode`) | Video | `$FF8260` and `$FF8261` | **no** (the Shifter has no reset pin) |

`documented` The two storage sites behind one address are the board article's own sentence, and the Shifter package has no reset pin at all, its only reset condition being `LOAD` and `CS` together [16][2].
`derived` `$FF8260` therefore writes the timing latch and the plane latch, and `$FF8261` writes the plane latch only [16].
`derived` The bus switch's word write decomposes into the even and odd bytes in order, so its last byte wins the plane latch (`SystemControlUnit.cs:1522-1553`; `design/system-control-unit.md` §18).

`derived` Readback stays #350 decision 4's per-address cells (`& 0x03`, word read composing both lanes) while `Mode` reads the single plane latch.
`documented` The archive says readback is the Shifter's value and Hatari's comment repeats it, which is the open question Q4 below [6][16].
`derived` `/RESET` clears the `$FF820A` cell as today **and** the timing latch, leaves Video untouched, and so preserves `scn.reset.regs` (`820A=00 8260=02 8265=01`) while the raster returns to a colour configuration [2][16].

`derived` **After `/RESET` the register-true raster is `Colour60` (263 lines), not 313**, because the cleared `$FF820A` reads `00`, whose bit 1 is 0 = 60 Hz [18].
`documented` The suite's `scn.reset.timing` records both oracles at 313, and the vendored Steem reset actually sets `FREQ_IDX_60` (NTSC) for a colour monitor while Hatari's `Video_Reset_Glue` pokes `IoMem` without running the resolution or sync handler, so 313 is a host state, not a reset law [9][17].
`derived` This is Q1: the design recommends 263 and correcting that oracle column, because a PAL default would leave `820A=00` reading as 60 Hz while the raster runs 50 Hz — two answers for one state.

`derived` **Value 3**: the timing side is in scope (bit 1 set → `HiRes71`, the 501-line `Mono` raster of `scn.mode3.raster`) [16][18].
`documented` The Shifter's stopped plane state — the clock mux off, Troed's 4-pixel hardscroll — is **deferred** (Q5): the plane latch stores 3, `Mode` answers Low as today, and no stopped pixel state exists [16].
`derived` A plane latch of 2 under a colour timing (`$FF8261=2`) makes `Mode = Mono` while `Raster = Colour` (what `scn.mode8261.shifter` asserts); what that mismatch paints is deferred, since neither the model nor the row needs it yet [16].
`documented` Monitor-config readback forcing (Hatari's `bUseHighRes` → 2) is a host fact, not a latch, and stays unmodelled [6].

### 3.4 The 50/60 Hz configurations and the constants that become per-configuration

`derived` `_sync50` (from `$FF820A` bit 1, bit 0 stored and ignored by the Interlace ruling) selects `Colour50` against `Colour60` whenever the timing latch's bit 1 is clear [2][18].
`derived` On a store to `$FF820A` the next line adopts the new configuration's line length and `DE` position, while the field's line count, `FirstBlank`, VSYNC and active layout stay those captured at line 0.
`derived` The field after that is the new configuration [17].
`derived` So a 50 Hz field is 313 × 2048 = 641 024 ticks (20.032 ms, 49.92 Hz) and a 60 Hz field 263 × 2032 = 534 416 ticks (16.7005 ms, 59.88 Hz at the idealised 32 MHz) [2][9][17].
`documented` The real oscillator is 0.133 % faster [2].
`derived` Both fields still deliver 4 000 groups (200 active lines × 20), so the per-field rate is untouched and the per-second rate moves [2][16].

`derived` Constants that become per-configuration: every `Raster` field, `FirstBlank`, the VSYNC width (declared 19 on every raster, carried over from the colour raster), and `FrameTicks` [2][17].
`derived` In the tree that is `SystemControlUnit.LineTicks`, `LinesPerFrame`, `FirstActiveLine`, `ActiveLines`, `GroupsPerLine`, `DeAssertOffset`, `LineBytes` and the `Mono*` set (`SystemControlUnit.cs:27-49, 143-174`), plus `Video.FrameTicks` and `MonoFrameTicks` (`Video.cs:82-94`), and `Ticks.Frame`/`LinesPerFrameRounded` (`Clocks.cs:36-50`) wherever a consumer meant "the raster's frame".
`derived` `Ticks.Line` and `Ticks.Frame` stay as the ADR 0001 PAL reference for instruments and non-raster arithmetic; no raster path may read them [2].

`derived` Consumers that move with it: the SCU's scheduler and refresh cadence; Video's buffer family, group law and stamps.
`derived` The colour stamp must come from `FrameStart`, not `instant % FrameTicks`, as the mono stamp already does at `Video.cs:911` [17].
`derived` Sound's block already derives from `RasterNow.LineTicks × Lines` (`Sound.cs:1100`), so it follows a config change without an edit [17].
`derived` The harness rows that move are `check-video`, `check-counters`, `check-palette` (per-line journal unchanged), `check-picture`, and `check-geometry` (host scaling reads the pixel geometry, not the field length).
`derived` `check-scu-trace`/`check-mfp-trace` goldens move only if a scripted leg or the boot moves.
`derived` G5/G6's rate catalogue reads the machine frame/field: 4 000 groups per field stays exact while the per-second rate is not [17].
`derived` Boot folds move only if the reset answer lands 263 and EmuTOS's `SYNCSEL` write comes after the next VBL (owner bless if the pair moves) [17].

### 3.5 Slices, witnesses, and the refusal test

| slice | lands | witness | folds |
|---|---|---|---|
| **A — the two latches and the reset split** | SCU `_timingMode` written by `$FF8260` at its bus decode; Video `_planeMode` written by `$FF8260`/`$FF8261`; `Mode` reads the plane latch; `ApplyReset` clears the timing latch; the `reset_mode_timing` scenario stores `$FF8260` through the bus (its direct `Video.RegisterShifter` call reaches one latch only) | `scn.mode8261.shifter` → agree; `scn.reset.timing` → colour lines (313 or 263 per Q1); `scn.reset.regs` unchanged | none expected |
| **B — the configuration table and the sync bit** | `RasterConfig` three rows; `_sync50`; timing value 3 → `HiRes71`; `LinePlan` captured at `BeginLine`; `_field` captured at line 0; `RasterNow` = the plan's geometry | `scn.mode3.raster` → agree (`lines=501 raster=Mono`); `scn.sync.60hz` → agree (`00=263 02=313`); `check-video`/`check-counters` re-based on the table; G5/G6/G8 on the PAL boot unchanged | if Q1 = 263 moves the boot, bless first |
| **C — the plan is immutable; the paint asks the plan** | scheduler and paint read `_plan`/`_field` only; the three absolute-grid sites in `Video.cs:477,497,736` → `LineNow`/`FrameStart`; the frame tick constant leaves the stamp | `scn.mode_switch_midline` → agree (`switch=ok`); the refusal rows below | none expected |

`derived` The refusal test (new `check-video` rows, or a `check-raster-transitions` of its own if `check-video`'s count is quoted): on a colour line, at tick `100·2048 + 1000`, store `$FF8260 = 2` and assert that no assertion fires in Debug, that line 100 still delivers its 20 groups and releases `DE` at `+56+1280`, that line 101's plan is `HiRes71` (896 ticks, 10 groups, `DE` at 16), and that `NextEvent` for the line is the same value before and after the store.
`derived` The same shape at a field's last line for `$FF820A`, and inside a mono line for `$FF8261` (which leaves the timing untouched).

### 3.6 Deferred, and who owns it

- **Within-line timed writes** — a store before `DE` or during display affecting the same line, per-cycle plane changes, the 4-CPU-clock Shifter rounding, the 4/8-pixel stopped-Shifter shifts, the two-pixel pipeline: a follow-up ticket cut after Q3 [17].
- **Overscan, border opening, the window as a counter function**: #301; this design's `LinePlan` is its vehicle [17].
- **Interlacing and `$FF820A` bit 0**: the standing ruling (stored and ignored) [2].
- **Value-3 stopped Shifter and mismatched-plane rendering**: Q5 and a follow-up ticket [16].
- **Monitor-config readback forcing and HBL palette-resolution masks**: not modelled; palette per pixel is #185 [6].

## 4. Conflicts adjudicated

1. **The suite's reset column against Steem's own reset** (`documented`): `scn.reset.timing` records Steem at 313 lines, while `TGlue::Reset` sets `FREQ_IDX_60` and `reset_peripherals` sets `VideoFreqIdx=FREQ_IDX_60` and `VideoFreq=NTSC_HZ` for a colour monitor (`steem/glue.cpp:188-194`, `steem/reset.cpp:281-296`) [17].
   The design takes the register-true 263 for `/RESET` and asks the owner (Q1); the suite column is corrected only after the ruling.
2. **Hatari's reset does not run its state machine** (`documented`): `Video_Reset_Glue` calls `IoMem_WriteByte` directly (`hatari/src/video.c:907-922`), so its raster after a RESET is the host's current 313-line PAL timing, not a consequence of the cleared `$FF820A` [9].
   So neither oracle's 313 is a reset law [9][17].
3. **The GSTMCU study's 60 Hz sentence** (`derived`): §5.3 says the 60 Hz mode "differs only in the count the vertical counter is reloaded with, because the counter and the line clock are the same" [2], while both vendored oracles run 60 Hz at 508 clocks per line, not 512 (`hatari/src/includes/video.h:41-49`; `steem/headers/parameters.h:274-276`) [9][17].
   `research/memory-bus-slots.md` §1 already notes 508 clocks for 60 Hz [9].
   The design takes 2032 ticks per 60 Hz line and records the conflict here; a dated note lands on the GSTMCU study in the same commit as this design.
4. **The archive sentence that calls `$FF8260` the 50/60 configuration** (`documented`): the board register table, the GSTMCU study and both oracles put the 50/60 bit in `$FF820A` bit 1 [2][18].
   The archive page describes the TT's 64-pin Shifter and is not evidence for this part [16].

## 5. The owner's open questions (rulings before any slice ticket)

1. **After `/RESET`: 263 or 313 lines?** Register-true says the cleared `$FF820A` (`00`) selects 60 Hz → 263 lines; the suite records both oracles at 313 [17][18].
   Recommend **263** (and correcting that oracle column); alternative: reset the sync field of the timing selector to PAL (keeps the row, makes `$FF820A=00` read as 60 Hz while the raster runs 50 Hz).
   Gates slice B's fold measurement.
2. **The 60 Hz vertical split**: the oracles' common 29-line upward shift (`FirstActive` 10, `FirstBlank` 210, bottom 53) or the model's own 39-line top border held (`FirstActive` 39, `FirstBlank` 239, bottom 24) [9][17]?
   Recommend the shift; the drawings' compare constants are G11 `read` [2].
3. **Is the next-line write rule acceptable for the first slice**, with all same-line effects deferred?
4. **`$FF8260`/`$FF8261` readback when they disagree**: keep #350's per-address cells (recommended; no row moves) or answer the single Shifter plane latch at both addresses (the archive's sentence) [16]?
5. **Value 3**: confirm the timing side (bit 1 → `HiRes71`) lands in slice B and the stopped-Shifter plane state stays deferred, and that mismatched-plane rendering stays deferred [16].

## 6. What the model needs

| # | claim | tier | home |
|---|---|---|---|
| 1 | a line's geometry is captured at its start and immutable to its end | derived | `design/video.md` §Raster timing revision |
| 2 | three configurations: 313×2048, 263×2032, 501×896 | documented (50/71), derived (60 from both oracles) | `design/video.md`; `SystemControlUnit.cs` |
| 3 | the timing latch (GLUE) and the plane latch (Shifter) are separate; `$FF8260` writes both, `$FF8261` only the plane | documented [2][16] | `design/video.md`; `Video.cs`, `SystemControlUnit.cs` |
| 4 | `/RESET` clears the timing latch and `SYNCSEL`, leaves the Shifter latches | documented [2][16] | `design/emulator-limitations.md` §5.1; `design/video.md` |
| 5 | the 60 Hz top border is a model choice; 29-line shift proposed | inferred (both oracles) [9][17] | Q2 |
| 6 | a store reaches the beam from the next line | ours (model ruling) | `design/video.md`; refusal test |

## Sources

[2] https://www.chzsoft.de/asic-web/ASICs-new.zip — ASICs-new.zip — recovered Atari CAD archive (Zietz + fpgaarcade)
[6] http://info-coach.fr/atari/hardware/STE-HW.php — Info-Coach — Atari STE hardware (GST MCU chapter)
[9] https://github.com/gyurco/gstmcu — gyurco/gstmcu — simulation model of the Atari STE GSTMCU
[16] https://www.atari-forum.com/viewtopic.php?t=29658 — Atari-Forum — "ST Chipset decap" (ijor's reverse engineering thread)
[17] https://temlib.org/AtariForumWiki/index.php/ST_STE_Scanlines — AtariForumWiki — ST STE Scanlines (GLUE/Shifter state machines, Troed et al.)
[18] https://temlib.org/AtariForumWiki/index.php/Atari_STE_FAQ_compiled_by_The_Paranoid_/_Paradox — Atari STE FAQ (The Paranoid/Paradox) — register tables and STE pitfalls
