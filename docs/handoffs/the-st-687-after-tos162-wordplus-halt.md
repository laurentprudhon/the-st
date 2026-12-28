# #687 — after: 1st Word Plus under TOS 1.62, and what a 1 MB machine answers above its banks

> **Record, 2026-12-28** (host wslc, 12th Gen Intel i7-12700H × 20; probe shell `--port 8083 --store` a copy
> of the store, Release `TheST.Host` built from the worktree, `--tos-dir /opt/data/cache/tos162-owner`,
> `monitor mono`; driver and probe readings in `/opt/data/cache/scratch-687/`). Brief executed as it stands on
> `origin/main` `7ddb7bff`; the fix is `6f589c07`, rebased on `ee2d745a` (#704, after #686, #690, #695); no
> landing since the brief touched `src/TheST.Machine` or `scripts/cpu-shape-check.sh`
> (`git diff --stat 7ddb7bff..ee2d745a -- src/TheST.Machine` empty).
>
> **Verdict: A1 deterministic; A2 the fault is the machine's MMU decode aliasing the window above the two
> fitted banks; A3 fixed (`TranslateRam` returns −1 past the banks' total), 1st Word Plus reaches its editor
> under TOS 1.62, both EmuTOS folds unmoved, `design/emulator-limitations.md` M8 settled (`ours`).**
> The **TOS 1.62 pairs** in `scripts/tos162-check.sh` move with the fix (the guest sees it): quoted in §5
> for the owner's word; the script's own constants were already stale on the parent.

## 1. The witness, before and after

| run | before (parent `ee2d745a`, same as `7ddb7bff` for the machine) | after (`6f589c07`) |
|---|---|---|
| TOS 1.62 UK mono launch, headless driver (`scratch-687/driver`, Release, pointer posts at fixed frames) | first fault at frame **1756**, instant 1 125 376 920 — 873 frames after the `WORDPLUS.PRG` double-click at frame 883 (565 383 168); `pc $00171A`, word `$00E0` (illegal), `sr $2600`, `a7 $1718`; desktop painted at frame 760 | no fault in 2 600 frames; `_v_bas_ad` = `$000F8000`; the loader's zero-fill runs `$0385E6`…`$000F8000`; desktop at frame 678; the app reaches its OPEN FILE dialog |
| TOS 1.62 UK mono, probe shell (port 8083, copy of the store) | the sitting's host read `cpu: "stuck"`, `pc 0x00171A`, `halted: true` | desktop (frames 974) → `DISK A` (33,44) → `WORDPLUS.PRG` (119,214) → OPEN FILE dialog (by frame ~3100; `cpu running` throughout, instructions 13 656 406 at 1744 → 38 701 912 at 5156) → OK (402,305) → "This file does not exist. Do you want to create a new file?" OK (260,252) → **editor `A:\TEST`, ruler drawn, typing works**; `status`: `frames 14503`, `cpu: "running"`, `instructions 103 882 564`, `debug-cpu.halted false`; `stuck` never seen |
| EmuTOS 1.4 colour `boot --frames 1400` | `82335cea…` / `8c4f675e…`, desktop 1121, 17 103 054 instructions, 68 251.5 pops | **identical** (re-measured on the rebased tree) |
| EmuTOS 1.4 mono `boot --frames 1400 --monitor mono` | `12c25539…` / `7ab87ff8…`, desktop 1191, 17 802 497 instructions, 73 460.0 pops | **identical** |

**The fix moves no fold.** EmuTOS's boot never reads the window above `$100000`; both pairs, the desktop
frames, the instructions and the pops are the parent's to the digit, so no re-bless for the EmuTOS pair and
no owner's word for it. The ticket's witness is the editor reached from the probe shell (the harness still
has no desktop-launch door — #698; `--click` is one press-and-hold).

## 2. The fault, read (`A2`)

**Deterministic.** Five runs of the same launch (pointer posts at fixed frames) halted at the same frame and
the same PC: the fault is the `WORDPLUS.PRG` launch plus a fixed 873 frames, never a wall-clock race.

**Nothing jumped to `$00171A`: the 68000 walked zero words up from `$000000`.** The register state at the
first fault (`sr $2600`, `d0 $00002C49`, `a0 $003F7FE6`, `a1 $003F7FFC`, `a2 $002FCE66`, `a7 $1718`) belongs
to the **zero-fill at `$E020B8`** (GEMDOS's loader clear: `a0 = 4(sp)`, `a1 = 8(sp)`, `d1 = 0`, the bulk loop
`movem.l -(a2)` at `$E020F2`–`$E02114`, `rts`). Its caller is the loader's tail at `$E08B1C` (relocation
table processed at `$E08AC8`–`$E08B18`), and its arguments were `a0 = $0385E6`, `a1 = $003F8000` —
`_v_bas_ad` — length `$3BFA00`.

**Why `$3F8000`:** TOS 1.62's memory test (`$E0015C`–`$E0019C`, its own bus-error handler at vector 2)
walks the window in 128 KB steps — writes a 43-word pattern, reads it back, clears it — and stops where
the pattern stops coming back. The decode aliased everything past the two banks' total (`$FF8001` = `$05`,
2 × 512 KB): `address & $FFFFF`. Every step read back what it wrote: TOS wrote `$05` to `$FF8001`, set
`memtop = $400000` and `_v_bas_ad = $3F8000`, and gave 1st Word Plus the TPA below the screen.

**What went corrupt:** the fill's descending pointer crossed `$300000` at frame 1756; `$300000 & $FFFFF =
0`. The block at `$E0210E` with `a2 = $300006` zeroed vector 2 (`$8`); the fill's later pass over `$200000`
zeroed the rest of the table (`$0`–`$3FF` read 0 at the interrupt).

**The instruction that went to `$00171A`:**

- at frame 1756, instant 1 125 329 576, the fill (return PC `$00E02102`) is interrupted at level 6: MFP
  `ISRB = $20` (source 5, Timer B), `VR = $48` → vector `$45`, cell `$114`;
- that cell reads `$00000000` (a clean boot has `$00E04406`), so the entry loads `PC = 0` with
  `SR = $2600` and pushes `$2300` / `$00E02102` at `$1712`;
- from `$000000` every word is `$0000` (`ORI.B #0,D0`); at `$1718` the word is `$2300`
  (`MOVE.L D0,-(A1)`), at `$171A` **`$00E0`** — illegal (vector 4, TOS's panic handler) — and the CPU
  halts: `status.cpu: "stuck"`. The words at `$1700` repeat `2600 0000 171a`, the panic loop's frames on
  the stack, matching the sitting's `debug-mem 1700:64`.

## 3. The fix

`src/TheST.Machine/Chips/SystemControlUnit.cs`, `TranslateRam`: past the banks' logical total the window
returns `-1` instead of aliasing onto the population — `Access` already turns that into a bus fault (its own
comment said so; the alias was #34's fallback for the boot's early stack at `$602E0206`). One statement and
its comment. With it TOS 1.62's test stops at `$100000`: `_v_bas_ad = $000F8000`, the fill ends at the
screen base (`$0385E6`…`$000F8000`, `$0BFA00` bytes), the editor runs, and EmuTOS's folds do not move.

`design/emulator-limitations.md` M8 moves from `open` to `ours`, settled by this witness: the window is
**not** the mirror. Whether the silicon bus-faults (our answer) or floats the data bus (Hatari's void) is
still unpublished — the witness rules out the mirror only.

## 4. The bar

Taken on `687-tos162-wordplus-halt` before the rebase (fix `93c7aa0b`, parent `7ddb7bff`), stamp
`runs/20261228T163158Z`, `TMPDIR=/opt/data/cache/scratch-687`, host wslc, loadavg 4.1–5.0 (sibling gates in
other worktrees and the session's own two probe hosts):

- `check-boot-image` 27, `check-drive` 96, `check-loader` 120, `check-stx` 69, `check-seam-debug` 39,
  `check-host-loop` 27 — 0 FAIL.
- `scripts/validate.sh` — **3 153 ok, 1 FAIL**, the one red being G8 on the loaded box: `12.52 ms a frame of
  20.03 (budget 11.50, 11.44 on the desktop), n 1399, 68 251.5 pops a frame` (the box's — the session's own
  two probe hosts were burning two cores at the time and were killed afterwards).
- **G8 re-taken on the quiet box** (loadavg 1.2–2.8), Release `boot --frames 1400`: branch **11.28 /
  10.92 ms** mean (9.98 / 9.76 ms on the desktop), parent `ee2d745a` **10.79 ms** (9.86 ms on the desktop)
  — both **green** against 11.50, child within the parent + 0.6 ms slack, pops identical at 68 251.5.
- The gate's TOS 1.62 row is its documented skip (the owner's image is not in the tree).

## 5. The TOS 1.62 pairs — moved, and an older staleness beside them

`boot --frames 1400 --tos <image>` (Debug, from the tree root), the values `scripts/tos162-check.sh` gates:

| row | parent `ee2d745a` | branch `6f589c07` |
|---|---|---|
| TOS 1.62 UK | desktop 649, paint 717, digest `e3518555…`, stream `7673b59a…`, 10 592 029 instructions, 81 795.4 pops | desktop **567**, paint **635**, digest `c7ec2895…`, stream `03f09e32…`, 9 367 473 instructions, 81 786.5 pops |
| TOS 1.62 FR | desktop 649, paint 718, digest `2eb89ac1…`, stream `aa59f168…`, 10 605 990 instructions, 81 791.1 pops | desktop **567**, paint **636**, digest `c8b2e6aa…`, stream `02c36f26…`, 9 381 376 instructions, 81 781.8 pops |

The guest sees the fix: TOS stops at `$100000` instead of walking the window to 4 MB, so its desktop
arrives 82 frames sooner and 1.22 M fewer instructions retire; G5/G6 stay green on both images.

**The script's constants are stale on the parent, before this change**: `EXPECT_UK_DIGEST=51808e68` /
`EXPECT_UK_STREAM=344c033b` / desktop 759 / paint 835 and `EXPECT_FR_DIGEST=2c16822c` /
`EXPECT_FR_STREAM=1f7df37a` / 759 / 837 are the 2026-12-13 bless (#294) and no machine landing since re-cut
them; its EmuTOS pair (`EXPECT_EMUTOS_DIGEST=2eb7e7e2` / `EXPECT_EMUTOS_STREAM=5c84df90` / 789) is older
still (the tree reads `82335cea…` / `8c4f675e…` / 1121 since #528 on 2026-12-26). So `scripts/tos162-check.sh`
is red on `main` today whatever this branch does; the re-cut of those constants is the owner's word and is
not in this PR (the EmuTOS fold pair, which the brief names, did not move).

## 6. Beside the ticket

- **A Debug-only assertion the launch trips**: a Debug machine run that double-clicks `WORDPLUS.PRG` from
  the desktop aborts at about frame 900 with `ASSERTION 8 failed — BG: a cursor at seq 175592655 is below
  the window (oldest held 229451967, 3204 overwritten)` at `ValueLog.OnCursor` ← `IndexAfter` ←
  `SystemControlUnit.ConsumeGrantChain`. It fires on the parent's model too (the pre-fix run tripped the
  same assertion), so it is not this fix's; Release runs the same 2 600 frames clean, and the harness's
  boots never launch an app. `ConsumeGrantChain` treats a trimmed window as benign
  (`if (at < 0 && grant.Count > 0) _grantSeq = grant[^1].Seq`) but `IndexAfter` asserts first: either the
  records a long burst may lose must be droppable or the SCU must wake before its cursor leaves the ring.
  Filed as #705; not touched here.
