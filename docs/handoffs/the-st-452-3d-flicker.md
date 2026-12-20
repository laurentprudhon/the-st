# #452 — the braindamage 3D part: about one frame in ten off, and the blank-screen halt at 161 M instructions

> **Brief for a fresh session.** Written 2026-12-20 from the owner's sitting on the live host served at
> `main` **`80c14286`** (after #440 `f06be866` and the #447 merge; numbers below are the live dump's on
> that tree). Ticket **#452**; parent sitting **#412**; the freeze before it is #434/#440's record
> (`docs/handoffs/the-st-440-after-halt-spurious.md`). The server was stopped; the heap dump and its
> excerpts are kept **outside scratch** at **`/opt/data/cache/stuck2-440/`** (`live.dmp`, 293 MB,
> `stacks.txt`, `cpu-engine.txt`, decoded `braindamage_a.st` / `braindamage_b.st`).

## 0. Setup, and the readings that say the tree is whole

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-452; mkdir -p "$TMPDIR"
cd /opt/data/the-st && git fetch -q origin
git worktree add -b 452-3d-flicker /opt/data/the-st-wt/452-3d-flicker origin/main
cd /opt/data/the-st-wt/452-3d-flicker
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-frame-rgba | tail -1   # frame-rgba PASS — rgba8, 17 a channel, alpha 255
$H check-frame-rect  | tail -1   # frame-rect PASS — no change is no rect, a full change is one, a failed send is carried again
$H check-view        | tail -1   # view PASS
$H check-picture     | tail -1   # picture PASS — the painted picture is the screen
$H check-host-loop   | tail -1   # host-loop PASS — one frame a tick at both periods, no snapshot when paused, the newest kept
```

These five summaries and the `80c14286` folds are the untouched-host baseline: any flicker fix that
reaches the machine's records/frames will be measured against this tree, not against a memory of it.

## 1. What the owner saw (his words)

> it was in the middle of a 3D part, no user interaction. this 3D part starts around 100M
> instructions, after we insert disk B. during this 3D part, like i said before, the screen was
> flickering a little bit. something like one frame over 10 seems off. maybe a problem in our our tube
> rendering, or in the host rendering loop.
>
> ok, right now the demo is stalled, nothing on screen anymore

Earlier in the same sitting: *"around 100M instructions, the machine seems to be stuck again. reset is
not working. ... during the 3D part of the demo, the screen seems to be flashing, some screens seem to
be off."* After #440 the demo no longer freezes in the host shell; it runs to **161,108,754
instructions** and then goes blank.

## 2. What the dump says — measured on `80c14286`, Release Host, EmuTOS-UK

Server: `TheST.Host.dll --port 8080 --store /opt/data/the-st/store --tos-dir /opt/data/cache/tos162-owner`
(default boot image `roms/emutos-1.4/etos256uk.img`), store entries `spool.json`:
`9079582d5988370c` = `braindamage_a.msa`, `e5afa1ae565c150c` = `braindamage_b.msa`. The owner booted
from A and inserted B in the page around 100 M instructions. Dump taken while the page was blank, before
any restart (process 1001984; object addresses below are for `live.dmp` only):

- `MachineHost` (`0x75954f0037d8`): `FramesRun=24660`, `TicksRun/_deadline=15,807,652,256`,
  `instructionsAtTickStart=161,108,754`, `LastFrameMs=9.35`, `IsPaused=false`, snapshot exists.
  **The host loop is alive and ticking**.
- `M68000` (`0x75954f0db350`): `_halted=false`, `_stopped=false`, `_busFaulted=false`,
  `_resetPending=false`, `_exception.hasValue=false` (`_acknowledge` residual = spurious, level 6).
  **Not the #440 double-fault halt; no pending exception.** Registers: `_sr=$2700` (supervisor, mask 7),
  `_au=$31E`, `_at=$31A`, `_ird=_opcode=$60FE` (`BRA.S *`), `_irc/_ir=$4E72`, `_ssp=$FEA90`.
- `Engine` (`0x75954f095310`): `MachineTime=15,807,652,256`, `Pops=923,664,699`, `Paused=false`,
  `StaleWakes=12,132,762`.
- **Guest RAM `$300` = code from `braindamage_a`'s boot track, disk offset `$200`** (the `.st` copy
  confirms the match). At `$306`:
  `46 FC 27 00` (`MOVE #$2700,SR`); `41 F8 82 40` (`LEA $FF8240,A0`); `70 0E` (`MOVEQ #14,D0`);
  `314: 30 98` (`MOVE.W (A0)+,(A0)`); `316: 51 C8 FF FC` (`DBRA D0,$314`); `31A: 60 FE` (`BRA.S *`);
  `31C: 4E 72 23 00` (`STOP #$2300`). `$300: 60 1A` (`BRA.S $31C`); `$302: 4E 72 23 00`; `$320+`
  writes `$FF8260` and sets the palette to `$FFFF` (boot-time screen setup).
  - The loop at `$314` copies palette entry 0 over entries 1–15 → the whole palette becomes one colour
    (**blank screen**); then `BRA.S *` at `$31A` burns forever with interrupts masked. That is why the
    page shows nothing while the machine still retires instructions.
  - RAM `$000/$004` still hold the boot vectors `$602E0206` / `$00E00030`; low-RAM vectors 2–25 point
    at `$00000302` (`STOP #$2300`), the rest to EmuTOS ROM (`$E0xxxx`).
- Repro reading in `/opt/data/cache/stuck2-440/cpu-engine.txt` / `stacks.txt`; read them with
  `/opt/data/cache/scratch/tools/dotnet-dump analyze /opt/data/cache/stuck2-440/live.dmp -c "dumpobj <addr>"`.

## 3. The questions, in the order that decides the next one

1. **Is the halt path the demo's own error/end path, or did our machine send it there?** The routine at
   `$306` is in A's boot track (`braindamage_a` offset `$200`). Find its caller: who `jsr`/`jmp`s into
   `$300`/`$306`, and what guest condition branches there. If the demo enters it as a **protection/disk
   check failure or error branch**, the fault is likely machine/disk-side (FDC read of disk B, timing,
   bad sector) — check the disk controller state and the demo's loader variables in a fresh replay. If
   the demo simply terminates its 3D part into a blank screen by design (possible, but the owner says it
   looked mid-part), a reference emulator (Hatari/Steem, vendored sources in `research/vendor` if
   present) settles it. Do not assume the halt is a bug until the branch to `$306` is located.
2. **Where does the "one frame in ten" flicker originate — the machine's beam picture or the host
   path?** Separate the two by reading machine-side frames during the 3D part (a deterministic replay
   capturing consecutive `FrameSnapshot`s/digests) and comparing them with the page's received frames:
   - If **consecutive machine frames already contain the bad frame** (different picture, wrong palette,
     missing scanlines, a mode/scroll split at the wrong beam position) → tube/Shifter raster modelling
     (`design/beam-raster.md`, GSTMCU live raster, `check-picture`/`check-view`).
   - If **machine frames are clean** and only what the page paints is off → host path: the frame
     mailbox one-slot drop under a slow tick (`LastFrameMs=9.35` vs the 7.50 ms G8 budget at the dump),
     `FrameWireEncoder` rect encoding (`check-frame-rect`), the page's decode/canvas/requestAnimationFrame
     loop, or WebSocket send pacing. The owner saw it on a responsive page, so measure before blaming
     load.
3. **Only then** fix. Name which side each row witnesses: a host fix should leave the machine folds
   byte-identical; a machine video change moves the folds and needs the owner's bless (`the-st-handoffs`
   skill; #440's rule: quote both trees and ask).

## 4. Instruments and gaps

- **The reproduction needs a disk swap** (`braindamage_a` booted, `braindamage_b` inserted at the right
  moment around 100 M instructions). `validation-harness boot --floppy` takes one image and cannot
  swap; `the-st-434-after-sound-wait.md` §4.3 records that probing A alone (past 9,000 frames) and B
  alone (past 12,000) does not reproduce the braindamage path. The fresh session needs either:
  - a scripted **Host/seam replay** (start A, drive the seam's floppy-eject/insert to B at the observed
    instruction/frame, capture page-bound frames and machine frames); or
  - a harness-level instrument that swaps the floppy image mid-run (add a test-only path, or drive the
    Host with a small client rather than `boot`).
  Keep the probe outside the tree; commit only the row/check that grades the fix.
- Useful existing checks: `check-host-loop`, `check-frame-rgba`, `check-frame-rect`, `check-geometry`,
  `check-seam`, `check-view`, `check-picture`, `check-resampler`; `scripts/cpu-shape-check.sh` and
  `scripts/validate.sh` for the gate. `the-st-host-layer`, `the-st-boot-instruments` and
  `the-st-perf-measurement` skills hold the host/picture protocols.
- The **live server is stopped** (`proc_bee6e670a9ae`, pid 1001984). To give the owner a replay server
  later: build `src/TheST.Host/TheST.Host.csproj -c Release`, start it with `--port 8080 --store
  /opt/data/the-st/store --tos-dir /opt/data/cache/tos162-owner` and use the printed token URL
  (`docs/handoffs/the-st-440-after-halt-spurious.md` §4).

## 5. Traps and baselines

1. **The blank screen is not a halted CPU.** `_halted=false`, `_stopped=false`, `_busFaulted=false`; the
   guest is in `BRA.S *` at `$31A`. Do not re-open #440, and do not expect reset to be broken — reset
   should reboot (low RAM `$000/$004` still carry the boot vectors), it was not tested after the owner's
   report.
2. **The demo's boot code lives in low RAM `$300`.** Reading ROM won't find it — it matches
   `braindamage_a`'s boot track at offset `$200`; the raw `.st` files are in
   `/opt/data/cache/stuck2-440/`. `braindamage_b`'s matching pattern is absent.
3. **MSA images are RLE tracks**; `braindamage_*.st` in that directory are raw reconstructions made by a
   throwaway script (not in the repo). Check the store file mtimes before trusting an image after a
   sitting; `9079582d5988370c.msa` was last written 09:35 during the sitting (the page/store can
   write back).
4. **The host was marginal at the dump** (`LastFrameMs=9.35`, G8 budget 7.50 ms, `loadavg` was not
   recorded); distinguish a load-induced frame skip from a wrong picture by capturing both sides'
   frames, not by reading `LastFrameMs` alone.
5. **Fold pairs to preserve if the fix is host-only** (read the constants in
   `scripts/cpu-shape-check.sh` on the tip, never memory): colour `6b42ff6e… / 859b4816…` desktop 939,
   mono `bba91c42… / 1bcfebfc…` desktop 929. `#440` left them unmoved; `check-scu-trace` /
   `check-mfp-trace` goldens were also green.

## 6. Reading list

- `docs/handoffs/the-st-440-after-halt-spurious.md` — the three #440 faults (`TimersAndEvents` reset IRQ
  latch, spurious acknowledge, `Run()` waiting on `Wires.Reset`), the host-seam recipe, gate stamps.
- Issue **#452** (this report) and **#412**'s last comments (owner's sitting, rounds 1–2, #413–#417).
- `design/host-layer.md`, `design/beam-raster.md`, `design/validation.md` (G8), `design/cpu-core.md` §5.
- Skills: `the-st-host-layer` (`references/diagnosing-a-stuck-host.md`,
  `references/page-audio-and-witness.md`), `the-st-boot-instruments`, `the-st-perf-measurement`,
  `the-st-handoffs` (landing and gate rules).
- `/opt/data/cache/stuck2-440/`: `live.dmp`, `stacks.txt`, `cpu-engine.txt`, `braindamage_a.st`,
  `braindamage_b.st`, `issue-3d.md` (filed issue body).
