# the-st — #331 after: a disk goes in and out of a drive any time — insert and eject any time, the eject explicit

**Repo**: branch `331-disk-anytime`, worktree `/opt/data/the-st-wt/331-disk-anytime`; final code commit
`871dbda6` (the revert of the intermediate move `68ddfa0a`), docs `b7abd5ee`, base `origin/main`
`faadfc2f`; PR **#701** (`https://github.com/laurentprudhon/the-st/pull/701`), **merged as `02e246ba`**
on `main` 2026-12-29 (first parent `9dbb6248`; the owner ignored the gate's G8 row). `date -u` =
2026-12-29. Host `wslc` (`hostname`). The merged tree's proof against the inbound tip is in §5.
**Ticket**: #331 — *A disk cannot be selected in a drive while the machine is off (owner's report 2)*.
The owner's ruling of 2026-12-28, verbatim: *"we should be able to insert and eject a disk from drive
anytime, whatever is the current machine or drive status"*; then, on the first landing: *"we want to
emulate the real experience"* — a disk sitting in drive A is **not** selectable for drive B (eject it
from A first), the eject is an **explicit action of the user** (an Eject button), and insert/eject stay
possible while the machine runs or is off, while the disk is idle, read or written (a partial write
interrupted could damage the disk, as on the real machine).
**Session**: host + seam + page; harness rows in `check-spool`; headless-browser witness for the page half.

## 1. The places, before and after

The compiled source of `871dbda6` is behaviour-identical to the base `faadfc2f` in `src/` (the diff is
doc comments only) — the sitting's behaviour change is the **page** (plus the design rule and the
harness rows that guard it).

| place | before (`faadfc2f`) | after (`871dbda6`) |
|---|---|---|
| the page's pointer (`ui/main.js` canvas `pointerdown`) | armed capture and asked the Pointer Lock with only `mousePlugged()` checked — one click on the picture while off held the pointer until Escape (the report's bug) | returns unless `mousePlugged() && machineState === 'running'`; the `showStatus` release on `state !== 'running'` stays; running still captures, pausing releases |
| the page's disk selector (`ui/main.js` `showStore`, `ui/index.html`) | a disk sitting in the other drive was an **enabled** option labelled `— in A`/`— in B`; choosing it sent `disk-insert` and the seam refused it; choosing `— empty —` sent `disk-eject` | the other drive's disk is **disabled** in the list (label `— in A` / `— in B`); `— empty —` is a **disabled placeholder** that sends nothing; the selector only inserts |
| the page's eject (`ui/index.html`, `ui/main.js`, `ui/style.css`) | no button: the eject was a choice of the `— empty —` row in the drive's selector | each drive has an explicit **eject** button (`.insert-row button.eject`), enabled only while that drive holds a disk; its click sends `disk-eject <drive>` |
| the seam and the host (`Seam/Commands.cs`, `Host/MachineHost.cs`) | `disk-insert` refuses a handle the other drive holds (`is in drive <n> — eject it there first`); `Insert(drive, LoadedImage)` flushes the destination and mounts; insert and eject work in any machine state | unchanged behaviour (comments re-taken to the ruling). *The intermediate landing `68ddfa0a` moved the disk between drives (flushing the leaving socket before opening the file); the owner's revert replaced the move by the refusal and the explicit eject — one file, one store is kept by the refusal* |
| `insertedIn` (`Seam/Projections.cs` `HeldBy` → `MachineHost.StorePathOf`) | read `_stores`; the reject left it at the holding drive | unchanged code, now graded: the row reads 0 on the insert, stays 0 through the other drive's refusal, drops to null on the eject — machine off included |
| `design/host-layer.md` §9 | no rule for any-time | the ruling written: any machine state, any drive state (occupied replaced directly), any disk activity (mid-read/mid-write accepted, the controller fails its command); the other drive's disk disabled and refused; the eject button is the explicit way out; `insertedIn` null on eject; H5's row extended |

## 2. Witnesses before / after

Measured in the worktree: base readings on `faadfc2f` before the edit, after readings on `871dbda6`.

| witness | before | after |
|---|---|---|
| `check-spool` | **64 ok**, 0 FAIL | **74 ok**, 0 FAIL (+10 rows) |
| `check-seam` | 23 ok, 0 FAIL | 23 ok, 0 FAIL |
| `check-host-loop` | 27 ok, 0 FAIL | 27 ok, 0 FAIL |
| `check-stores` | 16 ok, 0 FAIL | 16 ok, 0 FAIL |
| `check-frame-rect` | 17 ok, 0 FAIL | 17 ok, 0 FAIL |
| `check-seam-debug` | 39 ok, 0 FAIL | 39 ok, 0 FAIL |
| `src/TheST.Machine` ls-tree (`git ls-tree -r <tree> -- src/TheST.Machine \| sha256sum`) | `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9` | same `1cfd9ee2f836e819…` |
| `scripts/validate.sh` | — | stamp `runs/20261228T204617Z`: **3163 `ok` rows, 1 FAIL — G8 only** (host reading, see §4) |
| folds (Debug `boot --frames 1400`) | `EXPECT_DIGEST` `82335cea` / `EXPECT_STREAM` `8c4f675e` / `EXPECT_DESKTOP` 1121 | digest `82335cea320b75b5…`, stream `8c4f675eb487d285…`, desktop 1121, 68251.5 pops a frame, batches 58633305 — **equal** |

**The `DiskAnytime` rows (10) in `check-spool`:**
- the disk inserted into A, the other drive's `disk-insert 1:<handle>` refused by name (`is in drive 0
  — eject it there first`) and A keeps it; then `disk-eject 0` accepted (socket empty, `insertedIn`
  null) and B takes the disk next — in **off, paused and running** (2 rows each);
- **`insertedIn` on an off machine**: 0 on the insert, stays 0 through the refusal, null on the eject;
- **occupied and empty drives**: an empty drive takes any handle, an occupied drive takes a different
  disk directly (the held one flushed and released, the new one at 0);
- **eject while the controller is mid-write**: the guest's `$A0` Write Sector is still in its spin-up
  when `disk-eject 0` lands — accepted, socket empty, the in-flight write is refused by the controller
  (`WriteSector` sees no medium) and the spooled file is byte-identical (no half-written sector, the
  entry keeps its handle);
- **eject while the controller is mid-read**: accepted, socket empty, the machine keeps running.

**Red proof / parent check**: with the base `src/TheST.Emulator` files (`faadfc2f`) and this branch's
harness, `check-spool` reads `74 ok, 0 FAIL` — the same as the branch — because the revert returned the seam to the base's own rule
(refusal, any-state verbs): the new rows **guard** the ruling rather than change the seam. The
sitting's behaviour change is the page, and its proof is the browser witness below.

The `Verbs` refusal row (the same-handle-in-both-drives assertion) is worded to the ruling: drive 1
refuses the handle by name, drive 0 keeps it, `StorePathOf(1)` is null.

### The page half, witnessed in a headless browser

Shell built from `871dbda6` (`dotnet build src/TheST.Host/TheST.Host.csproj -c Release`), served on
`127.0.0.1:8097` with a scratch store and `--image roms/emutos-1.4/etos256uk.img --tos-dir
/opt/data/cache/tos162-owner`; headless Chromium via CDP at 1500 × 1150. Two 720 KiB `.st` fixtures
uploaded through the page's own `#disk-file` input (`DOM.setFileInputFiles`) — `probe-a.st`
(`c4b535331df1cd0b.st`) and `probe-b.st` (`7ed14031c4a522ae.st`).

| look | reading |
|---|---|
| both lists before a mount | `— empty —` disabled placeholder, `probe-a.st` and `probe-b.st` enabled; both eject buttons disabled |
| select `probe-a.st` in drive A | drive A value `c4b535331df1cd0b.st`; drive B's option `probe-a.st — in A` **disabled**; eject A enabled, eject B disabled |
| try to insert the same handle in B from the seam (the option is disabled in the page) | refused: `disk-insert: 'c4b535331df1cd0b.st' is in drive 0 — eject it there first`; drive A keeps it |
| click eject on A | drive A becomes `— empty —`, both eject buttons disabled, drive B's option re-enabled |
| select `probe-a.st` in drive B | mounted; drive A's option reads `probe-a.st — in B` and is disabled; eject B enabled |
| choose the `— empty —` row (programmatic change, since the option is disabled) | no-op — nothing ejected, the drive still holds its disk and its eject button is still enabled |
| machine **off**, click eject on B | accepted; drive B empty; clicks on the picture leave `capturing` false, `pointerLockElement` null, `#screen-frame` cursor `auto`, both selects enabled |
| machine **paused**, click the picture | not capturing, no lock, cursor `auto` (the same gate) |
| machine **running** control | click captures (`capturing: true`, cursor `none`); pausing releases |

## 3. Traps that were real

1. **The pause handler's release was not enough while `pointerdown` re-armed** — the report's bug.
   `arm()` was gated on the machine's state, the click was not; one `&& machineState === 'running'`
   closes it. Running still captures, pausing releases.
2. **Moving a disk between drives is not the real experience.** The intermediate landing (`68ddfa0a`)
   made the host flush and eject the other drive inside `disk-insert`, opening the file after the
   flush (a flush can rename a content-addressed file, #253). The owner's revert: the eject must be
   the user's explicit action, so the other drive's disk is disabled in the list and `disk-insert`
   refuses it by name; one file, one store is kept by the refusal. The revert also removes the
   flush-before-open/rename subtlety entirely — the seam is back to the base's own text.
3. **The list's `— empty —` row was a hidden eject.** With a dedicated eject button it must send
   nothing: it is a disabled placeholder, and a programmatic `change` to `''` resets the select.
4. **The shell serves `bin/Release/net11.0/ui/`** — the page edits only reached the browser after
   rebuilding `TheST.Host`.
5. **A sibling session's edit can land in your worktree**: `tests/performance/FINDINGS.md` was
   modified at 15:40:18 with #65's §31 while #65's own worktree was clean; it was not committed here
   (`git checkout -- tests/performance/FINDINGS.md`; a copy kept in scratch).

## 4. The bar, stamped

The gate stamp below is on the pre-merge tree `871dbda6`; the merged tree is the inbound tip's plus
this branch's nine files (§5).

- **`scripts/validate.sh`** on the clean tree `871dbda6`, stamp `runs/20261228T204617Z` (TMPDIR
  `/opt/data/cache/scratch/331`; log `/opt/data/cache/scratch/331-gate2.log`): **3163 `ok` rows, 1 FAIL — G8 only**: `12.58 ms a frame of 20.03 (budget 11.50, 11.36 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame`; builds `0 Warning(s), 0 Error(s)`, every other row green including `check-spool` 74. Box
  during the run: loadavg 8.5 → 2.1 through the run (at 21:47: 2.08 / 2.55 / 3.67), with sibling sessions' gates running in the `283-blitter-nfsr-hatari` and `698-desktop-script` worktrees throughout (and `702-703-disk-loads` / `705-bg-cursor-assert` earlier). The machine's code is the base's: the same sitting's interleaved A/B on this host (three Release `boot --frames 1400` pairs against `faadfc2f`, `pops_per_frame` 68251.5 and desktop 1121 on all six) read branch 17.66 / 26.11 / 26.66 ms against parent 24.71 / 31.84 / 27.49 ms at loadavg 6–8 — the unchanged parent is over the budget on the same box, the branch never slower.
- **Folds** on `871dbda6`: Debug `boot --frames 1400 --out /opt/data/cache/scratch/331-fold2` → `digest_sha256=82335cea…`, `stream_sha256=8c4f675e…`, `frames_to_desktop=1121`, `pops_per_frame=68251.5`, `batches=58633305` — equal to `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP`; **no bless owed**.
- **`src/TheST.Machine`**: unchanged — `ls-tree` `1cfd9ee2f836e819…` on the base, on `68ddfa0a`, on
  `871dbda6`.
- The brief `docs/handoffs/the-st-331-disk-anytime.md` is rewritten as its closing state.

## 5. The landing

- **Merged as `02e246ba`** (Merge #701) on `main` 2026-12-29, first parent `9dbb6248` (#719's tip),
  second `b7abd5ee`. The owner's instruction: *"ignore G8 row and merge"* — the gate's G8 was the
  only red row (12.58 ms against the 11.50 budget at loadavg 8.5 → 2.1, sibling gates on the box).
  PR #701 is closed and its branch `331-disk-anytime` is merged (not deleted).
- **The merged tree is a third machine**: the inbound range since `faadfc2f` carries #283's machine
  change (`Chips/Blitter.cs`, `Chips/SystemControlUnit.cs`), so `src/TheST.Machine` on `02e246ba` is
  `4da357bbcca4dcf3084bb9213d9d0726ab05f174fce95bce03366ea036fde85b` — the inbound tip's, not the
  graded tree's `1cfd9ee2f836e819…`.
- **Proved against the inbound tip** (`9dbb6248` alone in a detached worktree, both trees built
  Debug + Release):
  - Debug `boot --frames 1400` on each: **byte-identical pairs** — digest
    `82335cea320b75b51e784dd63c552ec551994c399f5ecf8fc91b1f1038d2a56f`, stream
    `8c4f675eb487d285952e6c6b0df91a85fa98edb1b071d72d961f433396cd3395`, desktop 1121,
    68251.5 pops a frame, batches 58633305 on both. Folds equal `EXPECT_DIGEST` / `EXPECT_STREAM` /
    `EXPECT_DESKTOP` on the merged tree too — no bless owed after #283.
  - `cpu-tests --corpus mame` on both: **317,500 / 317,500 passed, 0 failed** (15 s each).
  - Release `boot --frames 1400` on the merged tree on a quiet box (loadavg 2.0): 11.50 ms a frame
    (10.58 on the desktop), budget 11.50, 1399 frames, 68251.5 pops — the boot's own `g8` row still
    read `red` at exactly the budget on a box that carried one other session's `validate.sh`; the
    gate's G8 is the owner's reading, not a session's to re-roll.
