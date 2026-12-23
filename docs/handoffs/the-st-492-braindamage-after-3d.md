# #492 — braindamage after the 3D part: the base latches are FRAME-gated (brief, fourth sitting)

> **Rewritten 2026-12-23, after the fourth sitting**, on `origin/main` `ec4ea3c4` plus the
> base-latch fix (record `the-st-492-after-the-base-latches.md`). The owner's sentence
> (round 3, verbatim): *"on the braindamage demo, several sections of the demo don't work
> properly after the 3D part : the white and blue floating flag is half displayed for
> example, some screens are completely broken, a late 3D part is not displaying properly.
> I think you would compare screens of an hatari execution with this machine execution
> after the last point you compared until now"*
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`. `the-st-handoffs` governs the landing.
>
> **Landed so far**: ball section 8488–8987 (fix `2188e418`, `check-beam` witness 12);
> the STE video-counter store rule (`#492` slice 2, `check-counters` counter-store row);
> **the video-base rule (this sitting): `$FF8201`/`$FF8203`/`$FF820D` are latches read
> only at the `FRAME` pulse — the field's wrap — so a base store anywhere in the field
> waits for the wrap; the late 3D corridor (18 500–20 000) now shows its filled walls
> and gradient floor; the terrain/flag frames 11 100–13 200 are byte-identical; folds
> unmoved** (`check-counters` base-latch row, 2 assertions). What is left: the terrain
> and flag sections' own differences (ask C) and the timeline rows (ask D).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-492; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 492-braindamage-after-3d /opt/data/the-st-wt/492-braindamage-after-3d origin/main
cd /opt/data/the-st-wt/492-braindamage-after-3d
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset \
         check-host-reset check-counters check-beam check-view check-video check-io-polls; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on the base-latch tree, 2026-12-23):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          83 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
check-counters     17 ok     (15 before the base-latch row; 14 before the counter-store row)
check-beam         36 ok
check-view         96 ok
check-video        32 ok
check-io-polls     66 ok
```

(A count that is off is a stale harness binary — rebuild
`tools/validation-harness/validation-harness.csproj`, not the model.)

## 1. What the tree hands you

**The rule that was missing (now in `design/system-control-unit.md` §9 and
`design/beam-raster.md` §4.5)**: the base latches have one reader, the video counter's
reload path, gated by `FRAME` (`research/gstmcu-silicon-implementation.md` §5.3, §5.5
step 4 — the value written is invisible until the next frame boundary). The model used
to re-sample the latches at every line outside the active display, so a store at line
5 switched the base *in the same field*; braindamage's late section flips at line 5.8
and draws into the bank it just flipped to, so the beam was scanning the bank the job
was erasing. Now the flip lands on the next field and the beam reads a completed bank.

**Harness convention to keep**: a bench writes the base latches *before* the machine
runs (`CounterChecks.Bench` launches at its first `RunTo`; `CheckBeam.Bench.Setup`
writes before running; `CheckView` always did). A store inside the field is invisible
until the next wrap — `IoPollChecks`' video-poll row sits one 60 Hz field (534 416
ticks) later for that reason.

**Bank layout (cost the third sitting a false lead)**: the low-res bank is
group-interleaved — 20 groups of 4 plane words per 256-byte row (`row + 2*(4*g + plane)`),
palette `$20026`, 200 rows (rows 118–199 the `$FFFF` floor band). A planar decode reads
as grey vertical bars in both machines; do not trust it.

**The late section (18 167–20 025) is still a beam race by design**: flip at model
line 5.8, job 5.9–94, spans to 115.5, wait-loop exit 180.2, palette blocks 180.2–262.9,
XOR blit 262.9–5.0; Hatari HBL 5 / 126 / 180 / 181 / 262 (display line = HBL − 62).
The-st runs ~11 lines ahead of Hatari. With the fix the corridor (walls, floor, sky,
per-line ramp) is what the beam sees from 18 500 on.

**Anchors**: the `$0c3062` hit counts one per field (`hit = frame − 6 216` early,
exact at hit 2 284 ↔ frame 8 500) but drifts by ~60 by the late section (at the `$0A`
bank phase Hatari 11 884, the-st 11 944–11 951). **Anchor on demo state, not hit
arithmetic.**

**The comparison table from the second sitting** (rows > 18 000 are now the fixed late
corridor; re-anchor the rest on state): 11 100–11 700 terrain shape+colour differ;
12 100 match; 12 400–13 200 cloth flag phase and palette differ; 13 600–14 500 same
shape/palette differs; 15 000–15 500 timeline (state agrees at 15 000); 16 000–17 000
same shape, 17 000 match; 17 500 timeline; 18 000 cube same shape; 20 500 "AMEN."
match. Colour-only differences are not evidence (PPM 3-bit cube; Hatari `screenshot`
collapses a per-scanline palette).

## 2. The asks, in order

**C. Terrain (11 100–11 700) and flag (12 400–13 200).** Both untouched by the last
three fixes (pixels byte-identical). Pick the anchor by state: the screen-bank phase
(the demo's `$FF8201` flips), or a RAM cell that advances per frame; read `$FF8205–09`
at the phase in Hatari and match it in a `ReplayProbe` run. Then compare the RAM banks
(decoded with the group-interleaved layout and the section's own palette) rather than
screenshots; and look for the section's own raster writes (a trace hunt for `8240`
palette and `8205/07/09` counter targets) — the flag is "half displayed", which is the
signature of a per-scanline palette split or a stride left half-applied.

**D. Timeline rows (15 000–15 500, 17 500).** Re-anchor on demo state and re-compare.
At 15 000 the RAM state agrees (97 cells) while the screen differs (matrix text vs
outlines) — probably a real picture difference, not drift.

**Ruled out**: the #452 crash at 9 456 / parked halt at `$31A`; the #467 answer rule up
to hit 5; audio (#450/#451); the ball-section base reload (`2188e418`); the counter
store rule (slice 2); the base latch rule (this sitting).

## 3. The bar to reproduce

- Replay to 11 000: `pc=002014`, 155 166 054 instructions, `machineTime=7 051 264 000`,
  `$21634` ring 550 hits (frames 7 569–8 118).
- Replay to 20 001 (Release): `pc=026e60`, 281 590 268 instructions,
  `machineTime=12 821 121 024`; `--picture-at 19000` shows the corridor.
- Replay to 14 001: `pc=00000b`, 194 530 171 instructions, `machineTime=8 974 977 024`.
- Folds: colour `90dd15a9…`/`d9c67e7d…` (desktop 1121), mono `f51dbedf…`/`fd8dcfd0…`
  (desktop 891) — a moved pair is the owner's blessing.
- `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` PASS on the clean
  committed tree.

## 4. What a machine change costs

A `src/TheST.Machine` change moves a fold only if the boot's raster path changes
(`boot --frames 1400` Debug, both tubes); this sitting's change moved nothing, but
quote both pairs before landing anyway. Harness rows that write the base need the
convention of §1 (write before the machine runs).

## 5. Traps

1. **The `$0c3062` hit drifts from the demo frame** (~60 by frame 18 000): anchor on
   demo state and quote both.
2. **The bank layout is group-interleaved** (20 groups × 4 plane words per 256-byte
   row); a planar decode reads as bars in both machines.
3. **Hatari `screenshot` collapses a per-scanline palette**; compare pixel indices
   through the RAM banks, not RGB triples.
4. **The probe's `frame` boundary is the END of the slab** (`Engine.Run(frame ×
   641 024)`): tick 0 of slab `F` is model line **106.12** of the field in flight
   (display line 43.12); `--ram-at F` dumps mid-draw.
5. **The demo's loop ends in `STOP #$2300`** and the `$0c3062` handler resumes it at the
   flip (`$255C6`); the handler entry is HBL 0 / cycle ~136 — it is not the frame job.
6. **A `:once` Hatari breakpoint fires at the first execution after arming** — arm the
   next marker from the flip's file (`hatari-frame-timeline3.py`). Heavy work in a
   marker file (`savebin` 128 KiB) kills the open control socket: send the gate, close
   the socket, let the chain live in Hatari's files (`hatari-b2.py`).
7. **Hatari is realtime only**: `--fast-forward` loops the AMEN starfield; hex needs
   `0x`/`$`; the control socket wants `hatari-debug`/`hatari-option` prefixes;
   `--picture-at` frames beyond `--frames` are silently absent; `--no-digest` leaves
   `sha16` as `-`.
8. **A Debug probe is ~6× slower** than Release — never replay in Debug.

## 6. Reading list

- `docs/handoffs/the-st-492-after-the-base-latches.md` — this sitting's record: the
  base-latch rule, the witness, the benches re-based, the bank layout evidence.
- `docs/handoffs/the-st-492-after-the-counter-store.md` — the counter-store rule and
  the frame timeline of both machines; `the-st-492-after-the-late-3d.md` — the anchored
  comparison and the section table; `the-st-492-after-the-frame-base.md` — the ball
  section.
- `the-st-machine-debugging` — SKILL.md, `references/braindamage-map.md`,
  `references/tools.md`, `references/process.md`.
- `research/gstmcu-silicon-implementation.md` §5.3, §5.5 (FRAME, the base latches).
- Hatari source: `/opt/data/the-st/hatari/src/video.c` —
  `Video_ScreenCounter_WriteByte`/`ReadByte`, `Video_ScreenBase_WriteByte`,
  `Video_RestartVideoCounter`.
- `design/system-control-unit.md` §9, `design/beam-raster.md` §4.5,
  `design/blitter.md` §5–§6, `design/machine-debugging.md`,
  `design/emulator-limitations.md`.
