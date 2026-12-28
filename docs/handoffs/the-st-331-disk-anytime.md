# #331 — a disk goes in and out of a drive any time: executed and closed

> **Closing state.** Written 2026-12-28 on host `wslc`; numbers re-taken on the branch
> `331-disk-anytime` at **`68ddfa0a`** (base `origin/main` `faadfc2f`), PR
> [**#701**](https://github.com/laurentprudhon/the-st/pull/701), **open — the one blocking row is
> the gate's G8** (the box's reading, quoted in the record: 31.12 ms against the 11.50 budget at
> loadavg 4.8 → 13.9; three interleaved A/B pairs put the unchanged parent at 24.71 / 31.84 /
> 27.49 ms against the branch's 17.66 / 26.11 / 26.66, `pops_per_frame` 68251.5 on all six). The
> after-record is **`docs/handoffs/the-st-331-after-disk-anytime.md`** (the before/after of the four
> places, the seam rows, the browser witness). This file is the closing state for the next reader,
> not a program.

## next

The frontier brief on `main` is **`docs/handoffs/the-st-690-emutos-names-residue.md`** (the residue
after #623, its remainder; branch `690-emutos-names-residue` exists). Beside it:
`the-st-685-seam-key-shift.md` (#685) and `the-st-687-tos162-wordplus-halt.md` (#687), and the two
new tickets **#698** (a `boot` door to launch an app from the desktop) and **#699** (`debug-disasm`
misprinting `move.b #imm,abs.W`), filed without briefs. #331's ruling is landed on its branch —
see below.

## 1. what the tree hands you (branch `331-disk-anytime`, `68ddfa0a`)

- **A disk goes in and out of a drive any time** (#331; the owner's ruling: *"we should be able to
  insert and eject a disk from drive anytime, whatever is the current machine or drive status"*).
  `MachineHost.Insert(int drive, string? sourcePath, Func<string, LoadedImage> load)` does the
  **move** under one hold of `lock (_gate)`: a disk the other drive holds is flushed and ejected
  there first, `sourcePath = held.SourcePath` follows a write-back's rename (#253), the destination's
  own store flushes, then `load(sourcePath)` opens the file. `Insert(int, LoadedImage)` wraps it;
  `Commands.DiskInsert` passes `Spool.Open(path)`; the old `is in drive <n> — eject it there first`
  refusal is gone; `SpoolStore.Open(string)` is the loader.
- **The page** (`ui/main.js`): `showStore` disables no option for `insertedIn` (the `— in A/B` label
  stays; the signature `[handle, name, insertedIn, error]` already carries every field the option
  text renders); the canvas `pointerdown` handler returns unless `mousePlugged() && machineState ===
  'running'`; the `showStatus` release on `state !== 'running'` stands.
- **`insertedIn`** (`Projections.cs` `StoreJson`/`HeldBy` → `MachineHost.StorePathOf`) reads
  `_stores`, which the move updates (leaving removed, receiving set) — it flips A → B and is null
  on eject, the machine off included.
- **`design/host-layer.md` §9** carries the ruling, the move and the page's two rules; H5's row
  names the new rows.
- **Witnesses on `68ddfa0a`**: `check-spool` **74 ok**, 0 FAIL (was 64; `DiskAnytime` adds 9 rows and
  `Verbs` gains the move-back row beside its move row). `check-seam` 23, `check-host-loop` 27,
  `check-stores` 16, `check-frame-rect` 17, `check-seam-debug` 39 — unchanged. `scripts/validate.sh`
  stamp `runs/20261228T141220Z`: 3163 `ok` rows, 1 FAIL — G8 only (the host reading above); every
  other row green, builds `0 Warning(s), 0 Error(s)`. Debug `boot --frames 1400`: digest `82335cea…`
  / stream `8c4f675e…`, desktop 1121, 68251.5 pops — equal to `EXPECT_*`; no bless owed.
  `src/TheST.Machine` ls-tree `1cfd9ee2f836e819…` unchanged on base and branch. Page half witnessed
  in a headless browser (probe shell on 8097): off and paused clicks leave the pointer alone
  (`capturing` false, no lock, cursor `auto`, both selects enabled with every option enabled);
  selecting a disk held by the other drive moves it; running still captures and pausing releases.

## 2. what is left (none of it #331's)

- **Merge PR #701** once the owner reads the G8 row (or on a quiet box): the branch is based on
  `faadfc2f`; `origin/main` has moved to `e4f37d0f` (`#690/#695/#697/#700`, no `src/TheST.Machine`
  change) and `git merge-tree origin/main HEAD` is clean.
- The owner's own look at the page is **#412**'s; the browser witness here is the headless probe,
  not his sitting.
- No residue of #331 survives: S1 (selects reachable in every machine state), S2 (no option disabled
  by `insertedIn`) and S3 (`insertedIn` flipping with the move, dropping on eject) are all landed
  and graded by `check-spool`'s `DiskAnytime` rows.
