# #331 — a disk goes in and out of a drive any time, whatever the machine or the drive is doing

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `bb719785`; re-grep the line
> numbers on the day — the tree moves. Page + seam + host ticket: a dotnet build and the harness
> rows, plus the owner's look for the page half (no browser in the harness). Ticket body: #331.

## Next ticket

**#331**, re-oriented by the owner's ruling of 2026-12-28 (verbatim):

> *"we should be able to insert and eject a disk from drive anytime, whatever is the current
> machine or drive status"*

That settles the ticket's open S2 (the disabled option in the other drive) and S3 (an
`insertedIn` that never flips), and keeps S1's residual: the selects must be reachable in every
machine state.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 331-disk-anytime /opt/data/the-st-wt/331-disk-anytime origin/main
cd /opt/data/the-st-wt/331-disk-anytime
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-spool      | grep -c '   ok '    # 64 ok, 0 FAIL
$H check-seam       | grep -c '   ok '    # 23 ok, 0 FAIL
$H check-host-loop  | grep -c '   ok '    # 27 ok, 0 FAIL
$H check-stores     | grep -c '   ok '    # 16 ok, 0 FAIL
```

Those four rows are the ones this ticket changes; the counts were taken on `bb719785`.

## 1. What the tree hands you

**The standing rule (#310) is already the host's**: a disk is a mechanical action — `MachineHost.Insert`
and `Eject` work with the machine on or off (`src/TheST.Emulator/Host/MachineHost.cs` ~236, ~275),
`DiskInsert`'s and `DiskEject`'s seam verbs (`src/TheST.Emulator/Seam/Commands.cs` ~236, ~316) carry
the ruling, and `PowerOff()` keeps the media in the sockets on purpose (`#310`: a disk whose last
sector was written is flushed there and re-read at the next `power on`).

**What still blocks "anytime, whatever the status" — four places:**

1. **The seam refuses the same file in the other drive.** `Commands.cs` `DiskInsert`, the
   one-file-one-store check (~283–291): `"disk-insert: '<handle>' is in drive <n> — eject it there
   first"`. The reason is real: two drives over the same file would each flush their own copy, and
   the last to leave wins. Under the ruling, inserting a disk that sits in the other drive is a
   **move**: the host flushes and empties the other drive in the same command, then inserts here.
2. **The page disables the option in the other drive.** `ui/main.js` `showStore` (~1079–1115):
   `elsewhere = entry.insertedIn !== null && entry.insertedIn !== index` → `option.disabled =
   elsewhere`. `insertedIn` comes from the seam's `store` projection (`Projections.cs` ~471 →
   `HeldBy` ~494 → `_host.StorePathOf(drive)`), so it stays set while the machine is off (see 4).
3. **The page can still lock its own pointer while the machine is off (S1's second door).**
   `showStatus` (~923–933) releases capture and Pointer Lock when the state is not `running`, and
   `arm()` (~1629–1633) is gated on `machineState === 'running'` — but
   `canvas.addEventListener('pointerdown', …)` (~1635–1642) still calls `setCapture(true)` +
   `lockPointer()` with only `mousePlugged()` checked. After one click on the picture while off,
   `body.capturing #screen-frame{cursor:none}` and the Pointer Lock hold the pointer: clicks stay on
   the canvas and the drive selects cannot be opened until `Escape` (`keyEvent`, ~1546).
4. **`insertedIn` never flips with the machine off (S3).** `PowerOff()` keeps `_stores`, so
   `StorePathOf(drive)` still answers; a value that cannot change leaves a select holding an option
   not in its list (`showStore`'s signature dedupe, `ui/main.js:1081`, includes `insertedIn` — trap
   4 of `docs/handoffs/the-st-304-310-page-doors.md`).

**Rows and pieces to know:** `ui/index.html:81–93` (the two `select.insert` per drive),
`ui/main.js:1191` (their `change` handler → the seam's `disk-insert`/`disk-eject`), the
`drive-views` and `store` projections, `check-spool` (64), `check-seam` (23), `check-host-loop` (27),
`check-stores` (16), `check-frame-rect` (17).

## 2. The asks, in the order to take them

1. **The rule in the host and the seam: a move, not a refusal.** Inserting a handle held by the
   other drive moves it — flush and empty the other drive, insert here, under the host's own gate —
   and is accepted in every machine state (off, paused, running) and every drive state (empty,
   holding another disk, holding this one). `disk-eject` the same: any state, any drive. Selecting
   a disk the drive already holds is a no-op or a re-insert — decide and keep one behaviour.
   *Witness:* `check-seam` / `check-stores` / `check-spool` rows: `disk-insert 1:<handle held by 0>`
   with the machine off, paused and running → accepted, drive 0 empty, drive 1 holds it, drive 0's
   store flushed; the one-file-one-store assertion kept (never two drives on one path); eject in
   every state.
2. **The page: no option is disabled by `insertedIn`, and the pointer cannot be locked while the
   machine is not running.** `elsewhere` goes; the `pointerdown` handler only arms and asks the
   lock when `machineState === 'running'` (the `showStatus` release stays).
   *Witness:* the harness has no browser — the JS half is proved by a manual browser run recorded
   in the record (machine off, click the picture, the cursor stays, both selects open and list
   every disk; the same with the machine paused), and the owner's look (#412). The store half by
   a harness row on the projection.
3. **`insertedIn` follows a move and clears on eject** (S3): the `store` projection and the page's
   signature must flip with a move (A → B), drop on eject, and a drive's own `insertedIn` must
   never outlive its socket. *Witness:* a harness row over `StoreJson` for insert / move / eject on
   an off machine, and `showStore`'s signature covering every field the option text renders.

## 3. The bar to reproduce

- `check-spool` 64, `check-seam` 23, `check-seam-debug` 39, `check-host-loop` 27, `check-stores` 16,
  `check-frame-rect` 17 — 0 FAIL, with the new rows counted; `scripts/validate.sh` as the tree
  leaves it (G8 is the box's — quote it with the host and `loadavg`).
- `src/TheST.Machine` ls-tree `1cfd9ee2f836…` unchanged (this is the host and the page).
- The record `docs/handoffs/the-st-331-after-disk-anytime.md`: the before/after of the four places,
  the seam rows, the manual browser witness.

## 4. Traps

1. **One file, one store is kept by the move, not by the refusal.** Flush the leaving store
   *before* the insert (`FlushStore`/`Sync` are what make a title's last sector survive), and do
   both under the host's `lock (_gate)` — two seam commands racing (insert in B + eject A) would
   otherwise leave no store or two.
2. **`PowerOff()` keeps the media in the sockets (#310)** — that is why `insertedIn` is a host fact
   (`StorePathOf`) and not a machine fact, and why the page's disable survived the earlier fixes.
   Do not clear the drives on power-off to "fix" it.
3. **`showStore` dedupes by signature** (`ui/main.js:1081`) — a field the option shows that does not
   flip leaves a stale option (trap 4 of `the-st-304-310-page-doors.md`). Add `insertedIn` to what
   is re-rendered or the list will lie.
4. **The capture's two gates are not one.** `arm()` checks `machineState === 'running'`; the
   `pointerdown` handler does not. A `showStatus` release without that guard is what S1 already
   learned once.
5. **`ui/main.js` is a module, no build step**; `TheST.Host` serves `ui/` as it stands. Restart the
   host (or reload the page) after an edit, and remember `window.theStCanvas()` is the page's one
   door for a digest reading.
6. **The ticket's "select in any drive" also covers the empty/occupied case**: a drive holding a
   disk must accept a different disk directly (the current behaviour is replace + flush), and a
   drive empty must accept any handle — check both in the harness row, not only the move.

## 5. Reading list

- **#331** body (S1, S2, S3, the measured row); **#310** (the mechanical-action ruling, media kept
  across power-off); **#234** (disks: store, upload, selectors, write-back); **#412** (the owner's
  look, where the page half is witnessed).
- `docs/handoffs/the-st-304-310-page-doors.md` trap 4 (a `showStore` field that never flips).
- `src/TheST.Emulator/Seam/Commands.cs` (`DiskInsert` ~236, `DiskEject` ~316, the one-store
  refusal ~283); `src/TheST.Emulator/Seam/Projections.cs` (`StoreJson` ~471, `HeldBy` ~494);
  `src/TheST.Emulator/Host/MachineHost.cs` (`Insert` ~236, `Eject` ~275, `PowerOff` ~212,
  `StorePathOf` ~309).
- `ui/main.js` (`showStatus` ~923, `showStore` ~1079, `setCapture` ~1596, `lockPointer` ~1608,
  `arm` ~1629, `pointerdown` ~1635, `keyEvent` ~1537).
- `tools/validation-harness/` — `CheckSpool`, `CheckSeam`, `CheckHostLoop`, `CheckStores`.
