# #492 — braindamage after the 3D part: the VBL request is raised at the field's wrap (record)

Written 2026-12-23/24 on branch `492-terrain-flag` (off `5d1a3212`, later merged with
`origin/main` `456a4d97` and `f48cdf1d`), commits `e90b20fc` (the rule, its rows and the two
design sentences), `6786204a` / `9e286db5` (the wake-chain goldens), `5ae8a5f7` (the streaming
digest writer), `384930c5` (L1's mono window), `a468ce84` (the merge of #450–#451),
`38fe5c5d` (the second reload, Hatari's instants).
Brief: `docs/handoffs/the-st-492-braindamage-after-3d.md` (rewritten again below).
Previous record: `docs/handoffs/the-st-492-after-the-base-latches.md`.

**This sitting answered ask D and landed the machine rule behind it: the VBL request (`VINTB`,
level 4) is raised at the field's wrap, after the video counter's `FRAME` reload — not at the
`VBLANK` window term (line 308 / 258).** The model raised it at `VBLANK`, five lines *before*
the wrap's reload, so a counter store a VBL handler makes (`$FF8205`/`$FF8207`) was erased by
the reload five lines later. On the demo that is the whole of the "section-timeline" rows: the
post-3D icosahedron section (frames ≈14 954–15 734) and the credits walk the screen by writing
the counter triple from the `$0c3062` VBL handler (vector `$74` → `$53BA`), eleven
`$050000…$0A0000` buffers one per field; the stale base buffer was the "completely broken"
mosaic screen. With the request at the wrap the icosahedron turns and the credits follow.

**Ask C is still open**: the terrain (11 100–11 700) and the cloth flag (12 400–13 200) change
by a few thousand pixels with the rule and still differ from Hatari in shape/phase — a separate
mechanism, not measured here.

## 1. The rule, and why the order matters

`src/TheST.Machine/Chips/SystemControlUnit.Raster.cs`:

- `VerticalBlank(instant)` (line 308 at 50 Hz, 258 at 60 Hz, cycle 502) now only sets
  `_vblank`, `SetBlank(true)` and the `VSYNC` pulse — the window term, as `design/beam-raster.md`
  §4.3's table has it.
- `EndRasterLine`'s wrap block raises the request: `_vbl = true; VblRecords++;
  RecomputeIpl(instant)` after the reload (`_frameVaBase = VideoBase & 0xFFFFFE`,
  `_fieldVaOffset = 0`, `_vaLineStart = _frameVaBase`).

Order per field: reload (the `FRAME` pulse) → `VINTB` level 4 → the handler's stores stand for
the field. Before: request at 308 → handler writes the counter → the wrap reloads from the base
and zeroes `_fieldVaOffset` → the write is gone and the field shows the base buffer.

Reference: Hatari asserts its VBL at HBL 0 and calls `Video_RestartVideoCounter()` there
(`Video_ClearOnVBL`), plus the special reload at HBL 310 cycle 48; its comment names the
real-ST order ("done 3 HBL before starting a new VBL"). The demo works on hardware, so the
reload precedes the interrupt.

## 1b. The Steem cross-check (added after the landing)

Steem SSE 4.2.0 R10 (`/opt/data/the-st/steemsse-V4.2.0_R10/steem`): `TGlue::GetNextVideoEvent`
(glue.cpp), `event_start_vbl` / `event_trigger_vbi` (run.cpp), `VBLInterrupt` (glue.cpp),
constants in `headers/parameters.h`. Steem agrees with the rule: the counter reloads from
`vbase` **before** the VBL request, and the request is raised on **line 0** of the new field:

| machine | counter reload | VBL request |
|---|---|---|
| Steem (50 Hz, STE) | line **310** (nLines−3), cycle 70 (`GLU_RELOADVC_50` 70, `HblShift` 0) and again at the trigger (`Mmu.VideoCounter = vbase`, "we copy at start and stop") | line 0, cycle **68** (`GLU_ENABLEVBI_50` 64 + 4 on STE) — `vbl_pending = true`, `update_ipl` |
| Steem (60 Hz) | line 260, cycle 66 | line 0, cycle 64 |
| Steem (71 Hz mono) | line **500** (nLines−1), cycle 0 (`GLU_RELOADVC_70` 0) | line 0, cycle **0** (`ENABLE_VBI[71] = 0`) |
| Hatari | HBL 310 cycle 48 (special case), and `Video_RestartVideoCounter` at the VBL | HBL 0 |
| the-st (this rule) | the wrap (313 / 263 / 501) **and**, since `38fe5c5d`, line 310 (50 Hz) / 260 (60 Hz) cycle 60 — Hatari's two instants; hi-res the wrap alone | the wrap, after the reload |

Three points from the comparison:

1. **Order**: both oracles reload before the request — the-st now matches. Steem's comment is
   explicit: "Video counter is reloaded 3 lines before the end of the frame (colour); VBLANK is
   already on since a couple of scanlines" — which also confirms `VBLANK` as a separate window
   term (the-st's 308) from the request.
2. **The reload instant — taken from Hatari (`38fe5c5d`)**: the owner's word after this
   comparison was "follow Hatari for the TWO reload instants", so the-st now reloads the counter
   at the wrap **and** at Hatari's intermediate HBL — line 310 (50 Hz) / 260 (60 Hz), cycle 60
   (`RESTART_VIDEO_COUNTER_CYCLE_STE`, "only in low/med res" in Hatari; high res keeps the wrap
   alone). Steem's own second instant (line 310 cycle 70, mono line 500 cycle 0) is not the
   one modelled: the owner named Hatari's. Witness: `check-counters` 19 → 22, `TheSecondReload`
   — line 310 cycle 59 still walks from a VBL handler's store (`$057D40`), cycle 61 reads the
   base (`$067840`), hi-res keeps its store through line 500; red on the parent at cycle 61.
3. **Residue — the request's sub-line instant**: Steem raises the request 68 cycles into line 0
   (mono: 0), Hatari at HBL 0, the-st at the wrap instant (line 0, cycle 0 plus the CPU's
   interrupt latency). The demo's handler only cares that it is after the reload.

## 2. The measurement that named it

- **Hatari at the anchor** (`hatari-shots.py`, `b pc=$0c3062 :8784` + `m w 0xff8201-0xff8209`,
  scratch-492 `r6-hareg`): `$FF8201=$03, $FF8203=$1C` (base `$031C00`), counter high/mid
  `$08 $00` — the counter is in the `$080000` walk buffer.
- **the-st before the rule** (`sp6`, Release `ReplayProbe`, frame 15 000): base `$021C00`,
  counter `$0236xx` = base + 43 lines of the boundary (a boundary's `VideoAddressAt` is
  mid-line; the screen is the base latch). A 1 MiB dump at that boundary decodes at `$021C00`
  to the mosaic (the tube picture's 13 colours map to it at 0.968 purity) and the buffers
  `$050080 + k·$8000` (`k = 0..10`) to the icosahedron frames — the 11 buffers the section's
  init (`$5286`) fills from the `$ED4E` template and the renderer turns.
- **RAM at the same anchor** (`ram-15000.bin` vs `ram-h8784.bin`): 97 non-screen bytes + 65
  stack, 53 921 graphics — the guest computed the same thing; the display address did not.
  The non-screen cells are the sound buffer `$401–$437`, `$53B8` the section's countdown,
  `$6350/$6353` the sound / palette script pointers and the `$635C` record ring.
- **The handler** (`$53BA`, vector `$74`, tail-jumped from `$0c3062`): palette 0–7 from
  `$97AC`, then a 14-byte-record ring at `$635C` (11 slots, step `$0E`, `$050000…$0A0000` step
  `$8000`): `move.b (a0)+,$FF8205`, `move.b (a0)+,$FF8207`, `sf.b $FF820F` — one screen a
  field — plus the 28-byte `movep` sound block into `$401–$437` from `$6350`. The sphere
  section before it double-buffers by the **base latch** (`$021C00`/`$031C00` alternating).

## 3. Witnesses (red on the parent, green here)

| witness | parent | branch |
|---|---|---|
| `check-counters` | 17 ok (new row red: level 4 inside the VBLANK, the store after the wrap erased; `TheSecondReload` red at cycle 61) | **22 ok** |
| `check-ipl` | 17 ok 2 FAIL (60 Hz pair: level 4 inside the VBLANK) | **20 ok** |
| `check-scu-trace` | 9 ok (golden `404ac1b1…`, 7 134 899 wakes) | 9 ok, golden `390c8933…`, 7 134 840 wakes |
| `check-mfp-trace` | 9 ok (golden `166b6399…`, 218 858 wakes) | 9 ok, golden `19b6a583…`, 218 905 wakes |
| demo Release to 18 200 `--picture-at` | 15 000 / 15 250 / 15 500 one static mosaic (707-frame hold) | 15 000 icosahedron, 15 250 turning, 15 500 edge-on; 17 250 "GRAPHICS", 17 500 "Lancelot Owl" |
| folds Debug `boot --frames 1400`, tip `38fe5c5d` | colour `ec6d726f…`/`09ac2451…` desktop 1121 (the #451 bless); mono `7e4061c2…`/`e1657716…` desktop 891 | colour **`18f00f48…`/`10b8e8ff…`** desktop 1121, 68 251.7 pops; mono **`acac2e84…`/`d3f8bf2f…`** desktop **1191**, 17 802 497 instructions, 73 460.7 pops — **bless asked** |

On the pre-#451 base (`5ae8a5f7`, parent `456a4d97`) the same rule read colour
`e2ab604d…`/`7ae065b6…` (desktop 1121, 68 251.7 pops) and mono `2548bc57…`/`de6e312d…`
(desktop 1191, 73 460.7 pops) — the mono desktop moves 891 → 1191 (EmuTOS's empty-drive probe
takes its longer timeout, +300 frames), the colour tube stays 1121.

New rows: `check-counters` `TheVblRequestAtTheWrap` (level 0 1 000 ticks into the 50 Hz
`VBLANK`, 4 1 000 ticks after the wrap; a counter store at line 2 after the wrap reads `$050180`
at line 65) and `TheSecondReload` (line 310 cycle 59 walks `$057D40`, cycle 61 reads the base
`$067840`, hi-res keeps its store through line 500); `check-ipl`'s 60 Hz pair re-based with the
VBLANK assertion. `scripts/validate.sh` L1's mono desktop window 700–1000 → 700–1400. Design:
`design/beam-raster.md` §4.3/§4.5, `design/system-control-unit.md` §9.

**After the Steem comparison (`38fe5c5d`)**: the second reload at Hatari's instants (line 310 /
260 cycle 60, not hi-res) adds one wake a field with no records — the **digest moves, the
stream does not**: colour `fb4c52e9…`→`18f00f48…` (stream `10b8e8ff…` unchanged), mono
`322a4b07…`→`acac2e84…` (stream `d3f8bf2f…` unchanged, the mono boot opens in 60 Hz colour);
`check-scu-trace` wakes 7 134 778 → 7 134 840 (golden re-blessed `390c8933…`); `check-mfp-trace`
unchanged. The bless numbers above are the `38fe5c5d` tip's.

Checks unchanged and green (this sitting's runs): `check-fdc` 83, `check-beam` 36, `check-view`
96, `check-video` 32, `check-phases` 14, `check-bus` 24, `check-reset` 25, `check-host-reset`
23, `check-io-polls` 66, `check-io-widths` 75, `check-scu-registers` 22, `check-palette` 13,
`check-picture` 23, `check-blitter` 106, `check-loader` 120, `check-timers-interrupts` 59,
`check-timer-a` 17, `check-mfp-corners` 15, `check-gpip-channels` 16, `check-gpip-port` 22,
`check-video-oracles` 422, `check-cadence` 46, `check-window` 13, `check-frame-rect` 17,
`check-frame-rgba` 11, `check-geometry` 48, `check-refresh-walk` 11, `check-address-path` 17,
`check-sound-oracles` 302, `check-sound-boundary` 25, `check-sound-record` 33, `check-resolver`
78, `check-ste-identity` 10, `check-controllers-cpu` 89, `check-input-view` 45, `check-write`
71, `check-disk-mediach` 8, `check-audio` 25, `check-sound` 126, `check-probe` 42,
`check-trace-diff` 18.

## 4. Gates

- `scripts/cpu-shape-check.sh origin/main` on the **merged tip** `9e286db5` (parent `f48cdf1d`)
  → `runs/20261224T003611Z/shape`: corpus 317 500 / 317 500 PASS, interface PASS, **G8 PASS**
  (parent 11.65 / 11.14 / 11.34 vs child 10.97 / 10.93 / 10.84 ms, deltas −0.63 / −0.05 /
  −0.24, median −0.24 ms, frames median 10.93 ms, `pops a frame` 68 221.3 vs 68 251.7); the
  two fold rows FAIL = the bless ask (colour bar `ec6d726f…`/`09ac2451…`, mono
  `7e4061c2…`/`e1657716…` desktop 891).
  An earlier run on `5ae8a5f7` (parent `456a4d97`, before #450–#451 landed) read G8 red on the
  absolute with the parent above the budget too (parent 12.16 / 12.42 / 11.40 ms, child
  11.79 / 11.62 / 11.18, median −0.11 ms) — a host reading, siblings grading.
- `scripts/validate.sh` on the **merged tip** `9e286db5` → `runs/20261224T004930Z` **PASS**
  (3 777 ok, 0 FAIL; G5/G6 green on the colour tube, L1's desktop at 1191, G9 green). The
  pre-#451 run on `5ae8a5f7` had one FAIL, L1's mono desktop window (1191 outside 700–1000),
  re-based in `384930c5`.

## 5. What the rule does not fix

Terrain (11 100–11 700) and cloth (12 400–13 200): `exp1` pictures differ from the parent by
3 360 px (terrain) and 25 196 px (cloth) and still do not match Hatari — the cloth is still a
wider wave, the terrain still a different mesh. These sections double-buffer by the base latch
(`$021C00`/`$031C00` alternating per field in `sp6`'s log), not by the counter walk. Their
remaining difference is a shape/phase one with agreeing RAM — the next sitting's subject
(brief §2).

## 6. Beside the ticket

- **Fixed in this branch** (`5ae8a5f7`): `DigestArtifacts.WriteWords` streams — a 1400-frame
  mono boot's `run.digest` is ~850 MB and the old `StringBuilder` + `ToString` spiked 4–6 GB
  and OOM'd three times on this 15 GB host whenever a sibling boot was in flight; the
  200-frame mono boot answers the same shas before and after (`e192bb20…`/`425f0269…`).
- **Fixed** (`384930c5`): `validate.sh` L1's mono desktop window (891 → 1191).
- Nothing filed.

## 7. Traps that turned out real

1. **A boot's digest write is heavy**: the mono 1400-frame `run.digest` is ~850 MB and used to
   spike 4–6 GB; with a sibling boot in flight it OOM'd at `StringBuilder.ToString()`. Streamed
   now; still run folds alone when you can.
2. **Hatari's `m w 0xff8201-0xff8209` prints words at odd byte addresses**: `8201` high, `8203`
   mid (base); `8205/8207/8209` (counter).
3. **A boundary counter reading is mid-line**: `VideoAddressAt` at a probe boundary is
   `base + 43 × 160` (`$021C00 + $1A00 = $023600`) — the screen is the base latch.
4. **An inbound bless moves the folds under you**: #450–#451 blessed `ec6d726f…`/`09ac2451…`
   and `7e4061c2…`/`e1657716…` while this branch was in flight; the merged tip's pair is a third
   pair (quoted above), and the boot-wakes goldens conflict textually — re-cut them on the
   merged tree (`--re-bless`), the counts stay the VBL rule's.
