# #492 — braindamage after the 3D part: the terrain and the cloth flag (brief, sixth sitting)

> **Rewritten 2026-12-23, after the fifth sitting landed the VBL request at the field's wrap** —
> branch `492-terrain-flag`, record `docs/handoffs/the-st-492-after-the-vbl-request.md`
> (`e90b20fc` the rule, `6786204a` the two wake-chain goldens, `5ae8a5f7` the streaming digest
> writer). The owner's sentence (round 3, verbatim): *"on the braindamage demo, several sections
> of the demo don't work properly after the 3D part : the white and blue floating flag is half
> displayed for example, some screens are completely broken, a late 3D part is not displaying
> properly. I think you would compare screens of an hatari execution with this machine execution
> after the last point you compared until now"*
>
> **Executed 2026-12-25 (sixth sitting, branch `492-ask-c`): ask C answered, docs only — no
> machine change, no fold or golden moved.** Record: `docs/handoffs/the-st-492-after-the-anchor-drift.md`.
>
> **Load `the-st-machine-debugging` first** — and its `references/braindamage-map.md`,
> `references/tools.md`, `references/process.md`. `the-st-handoffs` governs the landing.
>
> **Landed so far** (all merged; all folds unmoved by the earlier ones):
> - the ball section 8488–8987 — fix `2188e418`, `check-beam` witness 12;
> - the STE video-counter store rule — `#524`;
> - the video-base rule — `#534` (`ab74ccf8`): `$FF8201`/`$FF8203`/`$FF820D` are latches read
>   only at the `FRAME` pulse;
> - **the VBL request rule** (fifth sitting): `VINTB` (level 4) is raised at the field's wrap,
>   *after* the counter's reload — not at the `VBLANK` window term (line 308/258). The demo's
>   post-3D handlers write `$FF8205`/`$FF8207` from the VBL handler (`$0c3062` → vector `$74` →
>   `$53BA`), walking eleven `$050000…$0A0000` buffers one a field; before the rule the reload
>   five lines later erased the store and the sections displayed the stale base buffer (the
>   "completely broken" mosaic screen, and the credits mis-timed).
>   Witness: `check-counters` `TheVblRequestAtTheWrap` (17 → 19) and `TheSecondReload` (19 → 22),
>   `check-ipl` 60 Hz pair re-based (20 ok); wake-chain goldens re-blessed; fold pair asked (tip
>   `38fe5c5d`: colour `18f00f48…`/`10b8e8ff…` desktop 1121, mono `acac2e84…`/`d3f8bf2f…` desktop
>   1191).

## 0. Setup — the one thing first

The ticket branch has landed and been deleted; **off `origin/main`, a new branch**:

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-492; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 492-terrain-cloth /opt/data/the-st-wt/492-terrain-cloth origin/main
cd /opt/data/the-st-wt/492-terrain-cloth
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset \
         check-host-reset check-counters check-beam check-view check-video check-io-polls \
         check-io-widths check-scu-registers check-ipl; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

The env exports must be in the same command string as the run. Expected readings (re-take them
on the tip; the fifth sitting's numbers): `check-probe` 42, `check-trace-diff` 18, `check-fdc`
83, `check-phases` 14, `check-bus` 24, `check-reset` 25, `check-host-reset` 23, **`check-counters`
22**, `check-beam` 36, `check-view` 96, `check-video` 32, `check-io-polls` 66,
`check-io-widths` 75, `check-scu-registers` 22, **`check-ipl` 20**.

## 1. What the tree hands you

**The demo and the two machines.** Probe floppy `/opt/data/the-st/store/9079582d5988370c.msa`,
insert `/opt/data/the-st/store/e5afa1ae565c150c.msa` at frame 2300. Release replay ~5 min to
20 000 (never replay in Debug). Hatari: `/opt/data/cache/hatari-build/src/hatari`, oracle
`scripts/hatari-oracle.py`; screenshots `.bmp`, control socket via `hatari-shots.py` (scratch-492).

**The sections after the 3D part, as the tree now renders them** (Release `analysis-cli probe`,
`--picture-at`, `--frames-csv`):

| frames | the-st (now) | Hatari at hit = frame−6216 | verdict |
|---|---|---|---|
| 11 100–11 700 | terrain wireframe, dotted mesh | same object, other view/phase | **same at equal `$1FFE`** (the-st 11 069 ↔ h4 884) |
| 12 100 | "Call Necronomicon" | same | match |
| 12 400–13 200 | cloth 4×4 grid / ribbon, wider wave | same object, tighter wave | **same at equal `$604F`** (the-st 12 356 ↔ h6 184) |
| 13 600–14 500 | ring, silhouette, outlines | same shape, palette | agree in shape |
| 14 954–15 734 | icosahedron turning (`$050000…$0A0000` walk) | icosahedron turning | **fixed by the VBL rule** |
| 15 819–16 736 | yellow insect | insect | same shape |
| 16 889–17 752 | credits: EDGE, GRAPHICS, Lancelot Owl, Taque | same cards | **fixed by the VBL rule** (re-compare) |
| 18 167–20 025 | corridor | corridor | fixed in #534 |

**What the fifth sitting measured, to keep:**

- **Hatari at h8 784 / the-st at 15 000**: `m w 0xff8201-0xff8209` → Hatari base `$031C00`,
  counter high/mid `$08 $00` (the `$080000` walk buffer); the-st before the rule base `$021C00`,
  counter `$0236xx` = base + 43 lines of the boundary. A boundary's `VideoAddressAt` is mid-line
  (`base + 43 × 160` on this section's boundary); the screen is the **base latch**.
- **RAM at the same anchor** (`ram-15000.bin` vs Hatari `ram-h8784.bin`): 97 non-screen bytes + 65
  stack, 53 921 graphics — the guest's data agrees, the display address did not. The same diff
  still holds (the non-screen cells are the sound buffer `$401–$437`, `$53B8` the section's
  countdown, `$6350/$6353` the sound/palette script pointers and the `$635C` record ring).
- **The 11 buffers** `$050080 + k·$8000` (`k = 0..10`) hold the icosahedron frames; the section's
  init (`$5286`) copies the `$ED4E` template into them (black + the "LAUNCH" column). `$0A8000`
  holds a striped block and is **not** in the walk (the ring covers `$050000…$0A0000`).
- **The VBL request is at the wrap, after the reload** (fifth sitting); Steem SSE agrees (reload
  at line 310 cycle 70 + again at the trigger, request at line 0 cycle 68; mono line 500 cycle 0,
  request line 0 cycle 0 — record §1b). **The second reload follows Hatari** (`38fe5c5d`):
  line 310 (50 Hz) / 260 (60 Hz) cycle 60, not in hi-res; `check-counters` `TheSecondReload`.
- **#538 landed (`9da1afc3`)**: the STE timings Hatari carries a community-fix history for —
  VSYNC raised at the second reload (310/260 cycle 60) and its fall written at the wrap, VBLANK
  released at line 25 / 16 (it spans the wrap), the hscroll latch held to the next line when
  written after `DE` opened; kept: the 71 Hz mono table, the per-pixel palette, the one-clock
  FREQ lag (record §1c/§1d). Witnesses `check-beam` 36 → 46; goldens re-blessed (scu `ceb186d6…`/
  `47433e34…`, mfp `53565343…`/`3837fd09…`); folds moved: colour `6c132185…`/`d059c301…`, mono
  `3e21ad1b…`/`7bceed69…`.
- **The VBL handler's shape** (this section, `$53BA`): a palette write (8 words from `$97AC`),
  then a 14-byte-record ring at `$635C` (`move.b (a0)+,$FF8205`, `move.b (a0)+,$FF8207`,
  `sf.b $FF820F`), plus the 28-byte `movep` sound buffer into `$401–$437` from the `$6350`
  pointer and a countdown at `$53B8` (`subq.w #1`; `rts` at zero). The sphere section before it
  double-buffers by the **base latch** (`$021C00`/`$031C00` alternating, seen in `sp6`'s log).
- **The terrain and cloth sections do the same base-latch flip** — `sp6` (`ReplayProbe` printing
  `VideoBase`, `HeldAt`, `VideoAddressAt` per frame) is the instrument; `check-ipl`'s old 60 Hz
  row and the `VBLANK` line are not the issue any more.

## 2. Ask C — answered (2026-12-25, `492-ask-c`; no machine change)

Record: `docs/handoffs/the-st-492-after-the-anchor-drift.md`.

**Both differences are a demo-timeline offset, not a rendering defect.** Anchored on the
demo's own counters instead of `frame = hit + 6 216`, the two machines show the same picture and
the same RAM:

- terrain `$1FFE`: the-st frame 11 100 reads `$00A4`, Hatari hit 4 884 reads `$0085` (31 fields
  apart). At the-st frame **11 069** (`$1FFE = $0085`) the displayed bank `$0B3E00` is
  byte-identical to Hatari's at hit 4 884, the diff is 951 bytes (the other bank being drawn);
- cloth `$604F`: the-st frame 12 400 reads `$66`, Hatari hit 6 184 reads `$92` (44 fields
  apart). At the-st frame **12 356** (`$604F = $92`) the cloth shape and the state counters
  match Hatari's h6 184.

The offset is made in the dot-sphere section (~9 800–10 238): its loop (`$792…$7F4`) waits on a
VBL flag (`$828` sets `$864 = −1`, `bsr $818` waits and clears) and renders two buffers an
iteration — one field a render while a render fits the field. the-st's render measures 618 896
ticks = 302.20 lines of 313 (0.9655 field; `trace-spans --from 7ac --to 7dc`, #541); Hatari's overruns first, so
its demo drops 23 fields by 10 500, 31 by the terrain's reset and 44 by the cloth.

Rules that survive: anchor on the demo's counters or the bank phase, never `hit + 6 216` (the
rule the traps already carried); the terrain/cloth callback, the `check-*` rows, the folds and
the goldens do not move.

Residue (not this ticket's): whether the-st's 302.2-line render is what silicon does (bus/video
contention during the effect) is open; Hatari needs ~4 % more to cross the field.

**Ruled out already (do not re-derive)**: the #452 crash at 9 456 / parked halt at `$31A`; the
#467 answer rule up to hit 5; audio (#450/#451); the ball-section base reload (`2188e418`); the
STE counter-store rule (#524); the base-latch rule (#534); the VBL request at the VBLANK line
(fifth sitting); **a terrain/cloth rendering rule (sixth sitting — there is none)**.

## 3. The bar to reproduce

- Replay to 11 000 (Release): `pc=002014`, 155 166 054 instructions, `machineTime=7 051 264 000`,
  `$21634` ring 550 hits (frames 7 569–8 118).
- Replay to 20 001: `pc=026e60`, 281 590 268 instructions, `machineTime=12 821 121 024`;
  `--picture-at 15000/15250/15500` show the icosahedron, `17250` "GRAPHICS", `17500` "Lancelot
  Owl" (the fifth sitting's replay stopped at 18 200: 254 531 074 instructions).
- Folds: the constants are #451's (`ec6d726f…`/`09ac2451…`, mono `7e4061c2…`/`e1657716…`
  desktop 891); the fifth sitting's bless ask on the tip `38fe5c5d` is colour `18f00f48…`/
  `10b8e8ff…` (desktop 1121) and mono `acac2e84…`/`d3f8bf2f…` (desktop 1191) — the streams are
  unchanged by the second reload, the digests moved — if not yet blessed, re-take both boots
  and ask again before relying on them. At `9da1afc3` (#538) both pairs moved and the streams
  with them: colour `6c132185…`/`d059c301…`, mono `3e21ad1b…`/`7bceed69…` (desktop 1121 / 1191) —
  blessed on the owner's word (`scripts/cpu-shape-check.sh`).
- `scripts/cpu-shape-check.sh <parent>` and `scripts/validate.sh` PASS on the clean committed
  tree (quote the stamp with its commit).

## 4. What a machine change costs

A `src/TheST.Machine` change can move a fold (boot `--frames 1400` Debug, both tubes) and the
`check-scu-trace`/`check-mfp-trace` boot chains; measure the pair and both chains before asking,
and never land a moved pair without the owner's word. Harness benches write the base latches
**before** the machine runs (the field's reload reads them); a bench that stores `$FF8201/03/0D`
mid-field sees it only at the next wrap (`CounterChecks.Bench`, `CheckBeam.Bench.Setup`,
`IoPollChecks`, `RegisterChecks`, `IoWidthChecks`, `VideoOracleChecks` were all re-based in
`#534`). A VBL request's instant is now the wrap (after the reload): a bench that reads
`ResolvedLevelAt` inside the `VBLANK` window reads 0 (`CombinerChecks.TwoSimultaneous`).

## 5. Traps

1. **The `$0c3062` hit drifts from the demo frame** (~60 by the late section): anchor on demo
   state (bank phase / the base latch's value at the boundary) and quote both machines' values.
2. **The bank layout is group-interleaved** (20 groups × 4 plane words per 256-byte row).
3. **Hatari `screenshot` collapses a per-scanline palette**; the-st PPM is a 3-bit cube.
4. **The probe's `frame` boundary is the END of the slab**; tick 0 of slab F is field line
   106.12 (display 43.12), so the boundary counter is mid-line.
5. **A 1400-frame boot's digest is ~0.9 GB**; the harness now streams it (`5ae8a5f7`), before
   that the write OOM'd the 15 GB host whenever a sibling boot was in flight — run gates alone
   where you can, and expect a sibling's gate to void G8.
6. **Hatari's `m w 0xff8201-0xff8209`** prints words at odd byte addresses: `8201` high,
   `8203` mid (base), `8205/8207/8209` (counter).
7. The `$0c3062` handler is the demo's VBL handler (one hit a field; resumes the loop at
   `$255C6`), the `$74` vector is its tail; `STOP #$2300` ends the main loop.
8. Hatari is realtime only; `--fast-forward` loops the AMEN starfield; screenshots `.bmp` only.

## 6. Reading list

- `docs/handoffs/the-st-492-after-the-vbl-request.md` — the VBL rule, the rows, the mono/colour
  folds, the harness streaming fix (this sitting's record).
- `docs/handoffs/the-st-492-after-the-base-latches.md`, `...-after-the-counter-store.md`,
  `...-after-the-late-3d.md`, `...-after-the-frame-base.md` — the earlier slices.
- `the-st-machine-debugging` — SKILL.md, `references/braindamage-map.md`, `references/tools.md`,
  `references/process.md`.
- `research/gstmcu-silicon-implementation.md` §5.3, §5.5 (FRAME, the base latches).
- Hatari source: `/opt/data/the-st/hatari/src/video.c` — `Video_ScreenCounter_WriteByte`,
  `Video_ScreenBase_WriteByte`, `Video_RestartVideoCounter`, `Video_ClearOnVBL`.
- `design/beam-raster.md` §4.3, `design/system-control-unit.md` §9, `design/blitter.md` §5–§9,
  `design/emulator-limitations.md`.
