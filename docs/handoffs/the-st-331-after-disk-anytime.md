# the-st — #331 after: a disk goes in and out of a drive any time, whatever the machine or drive is doing

**Repo**: branch `331-disk-anytime`, worktree `/opt/data/the-st-wt/331-disk-anytime`; code commit
`68ddfa0a`; base `origin/main` `faadfc2f`; PR **#701**
(`https://github.com/laurentprudhon/the-st/pull/701`), **open, not merged** — the gate's G8 row is
the box's reading, quoted below. `origin/main` moved during the session to `e4f37d0f` (inbound
#690/#695/#697/#700; no `src/TheST.Machine` change); `git merge-tree origin/main HEAD` is clean
(`01db36e1be07ff1b…`). `date -u` = 2026-12-28. Host `wslc` (`hostname`).
**Ticket**: #331 — *A disk cannot be selected in a drive while the machine is off (owner's report 2)*.
The owner's ruling of 2026-12-28, verbatim: *"we should be able to insert and eject a disk from drive
anytime, whatever is the current machine or drive status"* — which settled S2 (the disabled option in
the other drive), S3 (`insertedIn` that never flips) and S1's residual (the selects reachable in every
machine state).
**Session**: host + seam + page; harness rows in `check-spool`; headless-browser witness for the page half.

## 1. The four places, before and after

One rule: a disk is a mechanical action, any time — and a disk sitting in the other drive is **moved**,
never refused, with one file keeping one store.

| place | before (`faadfc2f`) | after (`68ddfa0a`) |
|---|---|---|
| the seam's one-file-one-store check (`Seam/Commands.cs`) | `disk-insert 1:<handle held by 0>` returned `Refused("disk-insert: '<handle>' is in drive 0 — eject it there first")` | the refusal is gone: `Commands.DiskInsert` calls `MachineHost.Insert(drive, entry.Path, path => Spool.Open(path))` |
| the host's insert (`Host/MachineHost.cs`) | `Insert(drive, LoadedImage)` flushed the destination and mounted it; it had no notion of the other socket | `Insert(drive, sourcePath, load)` runs under one hold of `lock (_gate)`: if the other drive's store holds `sourcePath`, `Eject(other)` flushes and empties it, `sourcePath = held.SourcePath` follows a write-back's rename (#253), the destination's own store flushes, and **then** `load(sourcePath)` opens the file; the `LoadedImage` overload wraps it. `SpoolStore.Open(string path)` is that loader |
| the page's option (`ui/main.js` `showStore`) | `option.disabled = elsewhere` for `insertedIn !== null && insertedIn !== index`; label `— in A/B` | no option is disabled; the label `— in A/B` stays (the signature already carries `handle, name, insertedIn, error` — every field the option text renders) |
| the page's pointer (`ui/main.js` canvas `pointerdown`) | armed capture and asked the Pointer Lock with only `mousePlugged()` checked — one click on the picture while off held the pointer until Escape | returns unless `mousePlugged() && machineState === 'running'`; the `showStatus` release on `state !== 'running'` stays |
| `insertedIn` (`Seam/Projections.cs` `StoreJson`/`HeldBy` → `MachineHost.StorePathOf`) | read `_stores`; with the move refused, a value that never flipped left a stale option | unchanged code, now exercised: the move removes the leaving store and sets the receiving one, so `insertedIn` flips A → B and drops to null on eject — machine off included |
| `design/host-layer.md` §9 | said the store flushes on eject, a swap and shutdown; no rule for any-time | the ruling written: any machine state, any drive state; the move keeps one file one store; the page disables nothing and does not capture off/paused; H5's row names the new rows |

## 2. Witnesses before / after

Measured in the worktree: base readings on `faadfc2f` before the edit, after readings on `68ddfa0a`.

| witness | before | after |
|---|---|---|
| `check-spool` | **64 ok**, 0 FAIL | **74 ok**, 0 FAIL (+10 rows) |
| `check-seam` | 23 ok, 0 FAIL | 23 ok, 0 FAIL |
| `check-host-loop` | 27 ok, 0 FAIL | 27 ok, 0 FAIL |
| `check-stores` | 16 ok, 0 FAIL | 16 ok, 0 FAIL |
| `check-frame-rect` | 17 ok, 0 FAIL | 17 ok, 0 FAIL |
| `check-seam-debug` | 39 ok, 0 FAIL | 39 ok, 0 FAIL |
| `src/TheST.Machine` ls-tree (`git ls-tree -r <tree> -- src/TheST.Machine \| sha256sum`) | `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9` | same `1cfd9ee2f836e819…` |
| `scripts/validate.sh` | — | stamp `runs/20261228T141220Z`: **3163 `ok` rows, 1 FAIL — G8** (host reading, see §4) |
| folds (Debug `boot --frames 1400`) | `EXPECT_DIGEST` `82335cea` / `EXPECT_STREAM` `8c4f675e` / `EXPECT_DESKTOP` 1121 | digest `82335cea320b75b5…`, stream `8c4f675eb487d285…`, desktop 1121, 68251.5 pops a frame, batches 58633305 — **equal** |

**The sharpest proof is the move's flush-before-open row** (`check-spool`): a guest's `$A0` Write
Sector through the real FDC into a disk in drive 0, then `disk-insert 1:<handle>` with no eject in
between — the spooled file carries the pattern (the leaving store flushed before the new medium
opened), drive 1's own medium carries it too (the file was opened *after* the flush), and the entry
kept its picked name and its content address (the flush's rename was followed). With the old order
(open first, or no flush at all) the medium would carry the pre-write disk and the store's `SourcePath`
would name a renamed file.

**The rows added in `check-spool`:**
- `DiskAnytime` (9 rows): the move in **off, paused and running** and its eject (3 × 2: `disk-insert
  1:<held by 0>` accepted — drive 0 empty, drive 1 holds it, `insertedIn` 1, `StorePathOf(0)` null
  and `StorePathOf(1)` not null; `disk-eject 1` accepted — socket empty, entry released);
  **`insertedIn` on an off machine** follows insert → move → eject: 0 → 1 → null; **occupied and
  empty drives** (trap 6): an empty drive takes a handle, an occupied drive takes a different disk
  directly (the held one released to null, the new one at 0, the store path is the new file); **the
  flush-before-open** with a written sector;
- `Verbs`: the old refusal row is now the move row (drive 0 empty, drive 1 present, `insertedIn` 1,
  one store path), plus the move back (1 row).

**Red proof** (parent library, branch harness): `git checkout faadfc2f -- src/TheST.Emulator/Host/MachineHost.cs
src/TheST.Emulator/Media/SpoolStore.cs src/TheST.Emulator/Seam/Commands.cs`, rebuild the harness,
run `check-spool`: **9 of the 11 new/changed rows FAIL** (the move row, all six off/paused/running
rows, the `insertedIn` flip row, the flush-before-open row); the two green on the parent are the
occupied/empty-drive row (the old seam already allowed replacing the destination) and the move-back
row (the old refusal left the disk in drive 0, so the insert there was a re-insert). Restored with
`git checkout HEAD -- …`, harness rebuilt, `check-spool` back to 74 ok, 0 FAIL.

The brief's §0 had named four checks as "the ones this ticket changes"; re-taken on `faadfc2f`, the
disk/store rows live only in `check-spool` (`check-seam` is the protocol round trip, `check-stores`
is Ram/Rom, `check-host-loop` is the loop) — those three are unchanged and green.

### The page half, witnessed in a headless browser

Shell built from `68ddfa0a` (`dotnet build src/TheST.Host/TheST.Host.csproj -c Release`), served on
`127.0.0.1:8097` with a scratch store (`/opt/data/cache/scratch/331-probe-store`) and
`--image roms/emutos-1.4/etos256uk.img --tos-dir /opt/data/cache/tos162-owner`; headless Chromium via
CDP at a 1500 × 1150 viewport. Two 720 KiB `.st` fixtures were uploaded through the page's own
`#disk-file` input (`DOM.setFileInputFiles`) — `probe-a.st` (`c4b535331df1cd0b.st`) and `probe-b.st`
(`7ed14031c4a522ae.st`) — and appeared in both selects with every option enabled.

| look | reading |
|---|---|
| select `probe-a.st` in drive A | drive 0 value `c4b535331df1cd0b.st`; drive 1's option reads `probe-a.st — in A`, `disabled: false` |
| select that option in drive B (the move, through the page) | accepted; drive 0 value `''` and its option reads `probe-a.st — in B`; drive 1 value `c4b535331df1cd0b.st`; every option `disabled: false` in both lists |
| machine **off**, a real CDP click at the canvas centre (500, 474) | `body.className` `''` (no `capturing`), `pointerLockElement` null, `#screen-frame` cursor `auto`, both selects enabled with 3 options and 0 disabled |
| machine **paused**, same click | same: not capturing, no lock, cursor `auto`, 3 options, 0 disabled |
| machine **running** control, same click | capturing `true`, cursor `none` (headless Chromium granted no lock: `pointerLockElement` null); clicking `pause` releases capture (`capturing: false`) |

The "before" of the page half is the code path, not a measured run: `pointerdown` called
`setCapture(true)` + `lockPointer()` for any `mousePlugged()`, and `showStore` set
`option.disabled = elsewhere`.

## 3. Traps that were real

1. **The flush must come before the open, and a flush can rename the file** (`#253`). The seam's old
   order opened the entry (`Spool.Open(entry)`) and then called `Insert`; on a move that would have
   given the new medium the pre-write file and a `SourcePath` the flush had just renamed. The host's
   `Insert(drive, sourcePath, load)` now calls `load(pathAfterFlush)` inside the same gate hold, and
   `SpoolStore.Open(string)` takes that path.
2. **The gate has to cover the open as well as the eject and the mount** — trap 1 of the brief — and
   it is the delegate signature that makes that possible without the host knowing the spool.
3. **The pause handler's release was not enough while `pointerdown` re-armed** — trap 4 of the brief
   and the host layer's own rule: `arm()` was gated, the click was not. One `&& machineState ===
   'running'` closes it; the running control still captures, and pausing releases.
4. **The shell serves `bin/Release/net11.0/ui/`** — the `ui/main.js` edit only reached the browser
   after rebuilding `TheST.Host`; a page reload against an unbuilt shell reads the old script.
5. **A sibling session's edit can land in your worktree**: `tests/performance/FINDINGS.md` was
   modified at 15:40:18 with #65's §31 while #65's own worktree was clean; it was not committed here
   (`git checkout -- tests/performance/FINDINGS.md`; a copy kept in scratch).

No finding beside the ticket. Nothing unfiled.

## 4. The bar, stamped

- **`scripts/validate.sh`** on the clean tree `68ddfa0a`, stamp `runs/20261228T141220Z` (TMPDIR
  `/opt/data/cache/scratch/331`; log `/opt/data/cache/scratch/331-gate.log`): **3163 `ok` rows, 1
  FAIL — G8 only**: `31.12 ms a frame of 20.03 (budget 11.50, 30.34 on the desktop) — n 1399,
  12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame`. Box under four concurrent
  sibling gates during the run (the `283-blitter-nfsr-hatari` and `65-measures-refresh` worktrees
  and the #690/#686 sittings' checks); loadavg 4.8 at the start → 13.9 during, 8.68 / 10.00 / 9.36
  at 15:26. Every other row green, including the builds' `0 Warning(s), 0 Error(s)` and `check-spool`
  74.
- **G8 A/B, three interleaved pairs** — Release `boot --frames 1400`, branch `68ddfa0a` vs its base
  `faadfc2f` in a detached worktree with its own Release harness, `frame_n` 1399,
  `frames_to_desktop` 1121 and `pops_per_frame` **68251.5** in all six:

  | pair | loadavg (branch → parent) | branch ms | parent ms | delta |
  |---|---|---|---|---|
  | 1 | 6.55 / 7.96 / 8.75 → 6.16 / 7.76 / 8.66 | 17.66 | 24.71 | −7.05 |
  | 2 | 8.28 / 8.09 / 8.73 → 7.30 / 7.87 / 8.64 | 26.11 | 31.84 | −5.73 |
  | 3 | 7.39 / 7.81 / 8.58 → 7.14 / 7.71 / 8.51 | 26.66 | 27.49 | −0.83 |

  The unchanged parent is far over the 11.50 budget on the same box in every pair, the branch is
  never slower (median delta −5.73 ms), and the identical `pops_per_frame` says the workload did
  not move: **host reading, no regression** — the red row is left for the owner (PR #701 stays
  open).
- **Folds**: Debug `boot --frames 1400 --out /opt/data/cache/scratch/331-fold` on `68ddfa0a` →
  `digest_sha256=82335cea…`, `stream_sha256=8c4f675e…`, `frames_to_desktop=1121`,
  `pops_per_frame=68251.5`, `batches=58633305` — equal to `EXPECT_DIGEST`/`EXPECT_STREAM`/
  `EXPECT_DESKTOP` in `scripts/cpu-shape-check.sh`; **no bless owed**.
- **`src/TheST.Machine`**: unchanged — `ls-tree` `1cfd9ee2f836e819…` on the base and on `68ddfa0a`.
- The brief `docs/handoffs/the-st-331-disk-anytime.md` is rewritten as its closing state.
