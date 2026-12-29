# #698 — after: the scripted pointer, and #686's witness row through it

> **Record, 2026-12-28** (host wslc). Branch `698-desktop-script`, cut at `origin/main` `78b401ed` and merged
> with the inbound #690/#715 range (`82c6cc5d`) and #283 (`c6a2954e`); the graded merge commit is `64cba780`
> (`src/TheST.Machine` identical to `origin/main`; the landing is harness and docs only). Probe: the worktree's Release harness
> (`tools/validation-harness/bin/Release/net11.0/validation-harness`) and the Machine-API driver in
> `/opt/data/cache/scratch-686b/driver`; EmuTOS 1.4 UK, `--monitor mono`, the owner's 1st Word Plus disk 1
> (`718297d3b38e787b.stx` from `/opt/data/the-st/store`, never in the tree).
>
> **Verdict: #698 met — `boot` drives a launch from the desktop as a list of clicks with frames, and the
> double-click timing it measured was wrong for the AES's window (fixed in the same landing). #686's A3
> witness landed as `check-wordplus` + the `validate.sh` row (a documented skip without the disk): it fails
> on the pre-#710 model and passes on the tree. #686 and #698 close.**

## 1. what landed (one code commit, then this record)

**`tools/validation-harness/BootCommand.cs`** — `--click` is now a repeatable list:

| form | meaning |
|---|---|
| `--click X Y` | the old form: one click at the desktop's paint + 20 (`TypeAfterDesktop`), double press — unchanged meaning |
| `--click FRAME:X:Y` | one press pair at the run's absolute frame `FRAME` (`--peek-at`'s clock): origin pin at FRAME, walk to X,Y at +2, down +6, up +10 |
| `--click FRAME:X:Y:d` | the double press: down +6, up +10, down +16, up +20 (select + open) |

`run.state` carries `clicks=`, `click_frames=` and `pointer_events=`; the report prints the script. The
settle window (150 frames of the desktop's own event loop) now counts from the script's **last action** —
the last click's release, the last typed key (`typeFrame + length + 1`), the last `--scancode`/`--stick`
frame — instead of the desktop's paint, so a boot with a script runs until its own actions are drawn
(`frames_run=2451` for the script below). A boot with no script and no late `--type-frame` breaks where it
did before: the EmuTOS folds are unmoved (§4).

**`tools/validation-harness/CheckWordplus.cs`** and the `check-wordplus` case — #686's A3 witness:

```
check-wordplus --floppy PATH        # a documented skip without it (the image is the owner's, ADR 0010 §4)
  --monitor mono --frames 2500 --screen-out … --out …
  --click 470:33:44:d    --click 700:225:237:d
  --click 1650:252:362   --click 1950:271:229
  --type abc --type-frame 2250
  --scancode 0x1C:2300:2301     # Return
```

The frame numbers are the harness's own, measured with the disk in drive A (see §4 trap 2): desktop at
381 (`paint_frame=426`), the `A:\*.*` window opened by 620, the item selector (`OPEN FILE`) up by 1550,
the editor at 2150. What is graded, from the 32 000 bytes at `_v_bas_ad` (`--screen-out`):

| assertion | on the tree | on the pre-#710 model |
|---|---|---|
| the boot reaches the desktop with the disk in drive A | ok (exit 1 — G8/G5/G6 are the box's) | ok |
| `clicks=4` (the script posted) | ok (`pointer_events=20`) | ok |
| the TOS ring carries `abc` and Return (`type_read=1e/61,30/62,2e/63,1c/0d`) | ok | ok |
| the settle counts from the last key (`frames_run` in 2451..2500) | ok (`frames_run=2451`) | ok |
| the three typed cells hold ink (rows 56–71, x 24–47) | ok (119 px) | ok (119 px) |
| right of the cursor on the text line reads `$00` (rows 56–71, x 56–620) | ok (0 px) | **FAIL — 1688 ink px** (band; without Return) |
| Return moved the cursor to line 2: its cell holds ink, the rest of the line reads `$00` | ok (cursor 128 px, line 0) | ok |
| the page below line 2 reads `$00` (rows 88–343, x 24–620) | ok (0 px) | **FAIL — the garbage page** |

`check-wordplus` PASS: 8 ok, 0 FAIL (Release, 44 s). On the pre-#710 `Blitter.cs` (`lastOfLine = extra || …`)
the same command reads **FAIL — 1 failing** (with Return — the page); without Return the line assertion is
the red one (1688 ink pixels). The parent red control was taken by reverting the one line in the worktree's
`Blitter.cs`, building Release, running the check, and restoring the file (`git checkout`).

**`scripts/validate.sh`** — the row after `check-play`, same convention: a documented skip unless
`WORDPLUS_DISK` names the owner's disk image (`WORDPLUS_DISK=/path/to/718297d3b38e787b.stx scripts/validate.sh`);
when set it runs `harness Release check-wordplus --floppy "$WORDPLUS_DISK"` and prints its assertion count.

## 2. the door's own witness

| | before (`--click X Y` only) | after (scripted list) |
|---|---|---|
| a second position | not expressible (one click per boot) | `--click 700:225:237:d` after `--click 470:33:44:d` |
| the disk icon opens? | **no** — `--click 33 44` selected DISK A (54 bytes changed, label inverted) and the double press at +46/+52 was **40 frames** after the first press at +6 | **yes** — the presses are +6 and +16 (10 frames = 200 ms) and the `A:\*.*` window opens (`nz` 30505 → 25702) |
| reach the editor | — | Disk A → `WORDPLUS.PRG` → item selector OK (1650) → alert OK (1950) → editor at 2150 (`nz` 5579 = the driver's own `screen-editor2.bin` count) |

The double-click window, measured: the AES's `gl_dclick` is `gl_dcrates[0]/gl_ticktime` = 450 ms over the
VDI tick (`aes/gemevlib.c:305`), and `b_click`/`b_delay` (`aes/geminput.c:120–180`) count presses that
arrive while `gl_bdely` is open — ≈22 frames at 50 Hz, counted from the press; `mchange` also clears the
window on a move of more than 2 counts. The old timing (+6, +46) was past it: a legacy `--click` was a
single click after the window expired (the #262 record's "opens the drive" did not reproduce in this tree).
The fix is the pair +6/+10 and +16/+20 for both forms.

## 3. the bar

- `scripts/validate.sh` on the merged tree (commit `64cba780`, stamp `runs/20261228T223145Z`, clean committed
  tree), with `WORDPLUS_DISK=/opt/data/the-st/store/718297d3b38e787b.stx` so the new row ran: **3184 ok, 0 FAIL
  — PASS** (G8 10.52 ms of the 11.50 budget, 9.55 on the desktop; loadavg ~1). The two earlier gates on this
  branch (both G8-red on a loaded box) are quoted in §5.
- `check-wordplus` (Release): 8 ok, 0 FAIL with the disk; SKIP without it.
- Seven quick checks and `check-blitter` 114 (after #283's rows) on the merged tree (Debug) — §5.

## 4. traps that were real

1. **The AES's double-click window is ~22 frames from the press, not 40.** `gl_dclick = 450 ms / tick`
   (`aes/gemevlib.c:305`); the old `--click` pair (down +6, up +40, down +46, up +52) had its presses 40
   frames apart, so the second press started a *new* delay and the icon was only selected (verified: nz
   30559 vs 30505 after `--click 33 44` with the disk mounted; the driver's own pair, presses 20 frames
   apart, opened it). The door's presses are +6/+16 now.
2. **The desktop's frame depends on drive A's media.** The same EmuTOS image reaches the desktop at frame
   **381** (`paint_frame=426`) with a disk in drive A and at **1121** (`paint_frame=1385`) with the drive
   empty (the desktop's floppy probes: `design/disk-path.md` §5). A launch script's frames are only
   meaningful with the same disk mounted; measure them on the image+disk pair (`--keep-frames --frames F
   --screen-out` at candidate F).
3. **1st Word Plus redraws line 1 when Return is pressed.** With the model bug, typing `abc` alone leaves
   the band on the line (1688 ink px right of the cursor); adding Return makes the app rewrite the line
   (clean) and its 16 px page scroll then copies garbage onto the page (`nz` 6731, rows 88+). The witness
   asserts both regions, so the row fails with or without the Return.
4. **The cursor is ink: 128 pixels.** After Return the cursor cell is (24,72)–(31,87) — inside what the
   page assertion would otherwise scan. The row asserts the cursor cell holds ink and the rest of that
   line and the page below read `$00`.
5. **`--type` posts one character a frame through the host layout; Return is a scancode.** `type_read`
   shows `1e/61,30/62,2e/63` for `abc` and `1c/0d` for `--scancode 0x1C:2300:2301`.
6. **A Debug boot writes ~1.2 GB of digest stream and runs ~12 frames a second.** Iterate with the
   Release harness (`boot …` and `check-wordplus`, 44 s for 2451 frames); the gate's row runs Release for
   the same reason (as `check-play` does). Delete the bulk `run.digest`/`run.stream` after a Debug boot.
7. **A scripted click's origin pin must not be dropped between clicks**: every click re-pins at the origin
   (−500, −500 clamps) and walks its own counts — the pointer events are absolute deltas from that pin, so
   each entry is independent of where the previous click left the pointer.
8. **The parent red control is one line and one build**: revert `lastOfLine` in `Blitter.cs` (the `!extra
   &&` of #710), build Release, run the check, restore — do not re-derive the parent tree.

## 5. the stamps

- **Merged tree — the graded commit `64cba780`** (the branch `698-desktop-script` merged with `origin/main`
  `c6a2954e`, after #283's landing; `src/TheST.Machine` identical to `origin/main`). Stamp
  `runs/20261228T223145Z`, `WORDPLUS_DISK=/opt/data/the-st/store/718297d3b38e787b.stx` so the new row ran,
  loadavg ~1: **3184 ok, 0 FAIL — PASS.** G8 10.52 ms of 20.03 (budget 11.50, 9.55 on the desktop, n 1399,
  12th Gen Intel i7-12700H × 20, 68 251.5 pops a frame, 2.36 a bus cycle); G5/G6/G1/G2/G9/L1 green; `wordplus:
  8 assertions`; PLAY_DISK and TOS 1.62 rows skipped (user-supplied media). The gate's own Debug boot fold:
  `82335cea320b75b51e784dd63c552ec551994c399f5ecf8fc91b1f1038d2a56f` /
  `8c4f675eb487d285952e6c6b0df91a85fa98edb1b071d72d961f433396cd3395` = `EXPECT_DIGEST`/`EXPECT_STREAM` — the
  harness change moved no fold.
- **The two earlier gates on this branch, quoted for the series** (both on a loaded box):
  - `runs/20261228T214036Z` on `431e8f81` (before #283's inbound): 3177 ok, 1 FAIL — G8 11.57 ms (budget
    11.50, 10.69 on the desktop, pops 68 251.5), loadavg 2–3.
  - `runs/20261228T203416Z` on `fc240549` (before the #690/#715 inbound), four sibling gates running,
    loadavg ~7: 3177 ok, 1 FAIL — G8 12.71 ms (budget 11.50, 11.79 on the desktop).
- **G8 is the box's**: interleaved Release `boot --frames 1400 --out <dir>` on the branch and a detached
  parent worktree at the inbound tip `82c6cc5d` (`/opt/data/the-st-wt/698-parent`), loadavg 1.3–1.7: child
  **10.70 / 10.50 ms**, parent **10.61 / 10.59 ms**, `pops_per_frame` 68 251.5 identical on all four, both
  green against 11.50. On the quiet box the merged tree's own G8 read 10.52 ms (PASS).
- Seven quick checks on the merged tree (Debug): `check-view` 96, `check-picture` 23, `check-frame-rgba` 11,
  `check-frame-rect` 17, `check-boot-image` 27, `check-seam` 23, `check-host-loop` 27, `check-blitter` 114
  (after #283's rows) — 0 FAIL.

## 6. findings beside the ticket

- **The `--click` double-press timing was wrong** (40 frames apart): fixed in this branch's commit — part
  of the door, not a separate ticket.
- **#686's A3 row** landed here: `check-wordplus`, the `validate.sh` row, and the record's §6 updated.
- No new ticket filed.

## 7. reading list

- `tools/validation-harness/BootCommand.cs` (`--click` parse, the script loop, the settle), `CheckWordplus.cs`,
  `Program.cs` (`check-wordplus` case and usage).
- `emutos-src-1.4/aes/gemevlib.c` 35–36, 298–306 (`gl_dclick`), `aes/geminput.c` 114–180 (`b_click`/`b_delay`),
  360–370 (`mchange` clears the window on a move).
- `scripts/validate.sh` (the `PLAY_DISK` / `WORDPLUS_DISK` / `TOS162_DIR` skip convention).
- `/opt/data/cache/scratch-686b/driver/Program.cs` (the Machine-API driver whose launch the harness script
  mirrors), `/opt/data/cache/scratch-698/` (gate log, measurement screens).
