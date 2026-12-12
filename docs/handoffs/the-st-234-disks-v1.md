# #234 — the spool, the upload, and the two selectors that hold one — **landed**

**Executed and closed** on branch `234-disks` (worktree `/opt/data/the-st-wt-234`), off `500ba10` — the sha
the first version of this file named. The session's record is
[`the-st-234-after-the-spool.md`](the-st-234-after-the-spool.md): the commits by slice, the witness table,
the G8 series and the two findings beside the ticket. Read that file for what happened; this one now says
only what the tree holds.

## what the tree hands you

| the ticket's clause | the tree today |
|---|---|
| the store's spool | `Media/SpoolStore.cs`: a directory (`--store DIR`, default `store/` beside the binary and never under `ui/`), enumerated at construction and re-read at each ask, each file identified from its bytes and named `sha256[0..16]` + the loader's extension; the picked name is display, in the spool's own `spool.json`; a file the loader cannot read is a listed row carrying its sentence |
| loading an image | unchanged: `Media/DiskImageLoader.cs` (`Open`, `Identify`, `SizeTable`); `SpoolStore.Open(entry)` is the store's own door to it |
| the upload | `upload` / `upload-ack` (`Seam/Messages.cs`, `SeamSession.Upload`): 48 KiB of base64 a chunk, bounded (`maxBytes` 1 548 288), atomic (`upload-<id>.part` → `<hash>.<ext>`), a refusal is an ack carrying its sentence |
| the view | `Seam/Projections.cs` `StoreJson()` — `the-st/store/1`: `id`, `name`, `bytes`, `format`, `handle`, `insertedIn`, and an unreadable row's `error`; **no row carries a path** |
| the two verbs | `Seam/Commands.cs` `DiskInsert` / `DiskEject`: `"<drive>:<handle>"` and `"<drive>"`, answered with the drive's own `drive-views`; an unknown drive, an unknown entry, and an entry a second drive holds are refused by name |
| the mount | `Host/MachineHost.cs` `Insert(drive, LoadedImage)` / `Eject(drive)`, stamped with `MachineTime`; `IMediaStore.Sync` + `Flush` at an eject, a swap and the shutdown; the sidecar's tab read onto the medium |
| the page | `ui/index.html`'s file input, one `<select>` per drive fed by `store`, a progress line; the listing is rebuilt only when its signature moves |
| the row | H5, `check-spool` — 29 assertions, in `scripts/validate.sh` after `check-input-post` |

The machine's half did not move: `check-disk` 57, `check-drive` 89, `check-write` 70, `check-loader` 91,
`check-view` 90, `check-input-view` 45, `check-controllers` 64, `check-seam` 13, `check-input-post` 33,
`check-reset` 25, `check-host-reset` 21, `check-bus` 24, layers 16 — and the folds `a92b5f47…` / `53ce4ce5…`
with the desktop at 789 and 37 648.3 pops a frame (the pair #238 blessed, which the merged boot reproduces
byte for byte).

## the residue that is not this ticket's

- **A raw track write's gap bytes.** `MediaStore.WriteTrack` still copies on write and nothing in V1 drives a
  Write Track command, so the spool's write-back is sector-level: a title that changes a track's *data* lands
  in the file; one that rewrites its *gaps* needs the same boundary-time wiring `Sync` got. The first ticket
  with such a caller owns it.
- **An export** of a spooled disk back to the user's own file (§9's explicit export) and **`disk-delete`** —
  V2's, and the store's listing is what they would act on.
- **The V2 drive panel's face and strip** — the same `drive-views` projection feeds it.
- **The WASM build** — it inherits this store's absence of a filesystem, which is why the upload is the seam's
  one insert path.

## the next ticket

**`#233` — sound** is the last build slice open on the map (#217), and `the-st-233-sound-v1.md` is its program.
**`#235` — M1, the owner's look** closes the map after it (its brief is `the-st-235-the-look.md`): the map's
"done" includes *plays the machine's sound*, so the look is taken once #233 has landed. **The owner picks.**
