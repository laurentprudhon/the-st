# #331 — a disk goes in and out of a drive any time: executed and closed

> **Closing state.** Written 2026-12-28 on host `wslc`; numbers re-taken on the branch
> `331-disk-anytime` at **`871dbda6`** (base `origin/main` `faadfc2f`), docs `b7abd5ee`; PR
> [**#701**](https://github.com/laurentprudhon/the-st/pull/701) **merged as `02e246ba`** on `main`
> 2026-12-29 (first parent `9dbb6248`; the owner ignored the gate's G8 row — 12.58 ms against the
> 11.50 budget at loadavg 8.5 → 2.1 while sibling gates held the box). The after-record is
> **`docs/handoffs/the-st-331-after-disk-anytime.md`** (the before/after of the places, the seam
> rows, the browser witness, and §5 the landing's merged-tree proof). This file is the closing
> state for the next reader, not a program.

## next

The briefs on `main` for open tickets are **`docs/handoffs/the-st-690-emutos-names-residue.md`**
(#690, assigned, the residue's remainder), **`the-st-702-703-disk-loads.md`** (#702/#703) and
**`the-st-705-bg-cursor-assert.md`** (#705, assigned); #699 and #714 are open without a brief.
Check `ls -lt docs/handoffs/*.md` and the tracker before picking — many sittings landed around
this one (#283, #685, #687, #690, #698, #719 merged).

## 1. what the tree hands you (branch `331-disk-anytime`, `871dbda6`)

- **Insert and eject any time, the eject explicit** (#331; the owner's ruling: *"insert and eject a
  disk from drive anytime, whatever the current machine or drive status"*, then *"we want to emulate
  the real experience"*). The seam (`src/`) is behaviour-identical to the base `faadfc2f` (comments
  only): `disk-insert` refuses a handle the other drive holds (`is in drive <n> — eject it there
  first`), `MachineHost.Insert(drive, LoadedImage)` is the plain mount, one file one store is kept
  by the refusal. Insert and eject work with the machine off, paused or running, into an empty or an
  occupied drive, and while the controller is mid-read or mid-write (the in-flight command fails,
  the spooled file stays intact).
- **The page** (`ui/main.js`, `ui/index.html`, `ui/style.css`):
  - the other drive's disk is **disabled** in the list (label `— in A` / `— in B`);
  - each drive has an explicit **eject** button (`button.eject[data-drive]`), enabled only while
    that drive holds a disk, sending `disk-eject <drive>`; the list's `— empty —` row is a disabled
    placeholder that sends nothing (the selector only inserts);
  - the canvas `pointerdown` arms capture / asks the Pointer Lock only when
    `mousePlugged() && machineState === 'running'`; the `showStatus` release stands (the report's bug).
- **`insertedIn`** (`Projections.cs` `HeldBy` → `MachineHost.StorePathOf`) reads `_stores`, which
  eject clears — `check-spool` grades 0 on the insert, 0 through the other drive's refusal, null on
  the eject, machine off included.
- **`design/host-layer.md` §9** carries the ruling, the disabled other-drive option, the eject
  button, the placeholder row and the mid-activity rule; H5's row names the new rows.
- **Witnesses on `871dbda6`**: `check-spool` **74 ok**, 0 FAIL (was 64; `DiskAnytime` adds 10 rows).
  `check-seam` 23, `check-host-loop` 27, `check-stores` 16, `check-frame-rect` 17,
  `check-seam-debug` 39 — unchanged. `scripts/validate.sh` stamp `runs/20261228T204617Z`: 3163 `ok`
  rows, 1 FAIL — G8 only (host reading); every other row green, builds `0 Warning(s), 0 Error(s)`.
  Debug `boot --frames 1400`: digest `82335cea…` / stream `8c4f675e…`, desktop 1121, 68251.5 pops —
  equal to `EXPECT_*`; no bless owed. `src/TheST.Machine` ls-tree `1cfd9ee2f836e819…` unchanged.
  Page half witnessed in a headless browser (probe shell on 8097): off and paused clicks leave the
  pointer alone (`capturing` false, no lock, cursor `auto`); the other drive's option is disabled;
  the eject button empties the drive and frees the option; the `— empty —` row is a no-op; running
  still captures and pausing releases.

## 2. what is left (none of it #331's)

- **Landed**: `02e246ba` on `main` 2026-12-29, proved against the inbound tip `9dbb6248` (identical
  fold pairs, 317,500 / 317,500 corpus on both, machine `4da357bb…` = the inbound's) — see the
  record §5. Nothing about #331 waits on a session.
- The owner's own look at the page is **#412**'s; the browser witness here is the headless probe,
  not his sitting.
- **A disk damaged by an interrupted partial write** is *not* modelled: the controller replaces a
  sector atomically at its write-gate instant (`DiskDrive.WriteSector`), so an eject mid-write
  loses the write (the controller refuses it, the file is untouched) rather than leaving a
  half-written sector. If the owner wants that modelled it is a new ticket (machine-side).
- No residue of #331 survives: the pointer fix, the disabled other-drive option, the explicit eject
  button and the any-time verbs are landed and witnessed.
