# #234 — disks: the spool, the upload, and the two selectors that finally hold one

The last build slice of V1's host layer (map [#217](https://github.com/laurentprudhon/the-st/issues/217)), after
[#231](https://github.com/laurentprudhon/the-st/issues/231) (the shell), [#232](https://github.com/laurentprudhon/the-st/issues/232)
(the input) and [#233](https://github.com/laurentprudhon/the-st/issues/233) (sound). It gives the machine a disk
the user picked in a browser: the bytes are uploaded and spooled under the server's own directory, the two drive
selectors list the spool and insert into a drive, a write-back lands in the spool beside the spooled copy, and
**no page ever names a host path** (`design/host-layer.md` §9, ADR 0016's "hidden global path" leak closed by
construction).

**Readings in this file were taken on `d513868`** (main after #239's warm reset and #233's brief, 2026-12-12,
this WSL host, Debug in a fresh worktree). Read the sha from `git log --oneline -1` rather than from this line.
**The machine's half is done and is not this ticket's**: the FDC and the drives (`Chips/Disk.cs`,
`DiskDrive.cs`), the formats and their readers (`Media/DiskImageLoader.cs`, `StReader`, `MsaReader`, `DimReader`,
`StxReader`, `SttReader`), the write path with its sidecar (`Media/MediaStore.cs`), the writes'
`check-disk` 57 / `check-drive` 89 / `check-write` 70 / `check-loader` 91, and the `drive-views` projection that
already reads a drive's own sample. What is missing is the **store's directory**, the **upload**, the two verbs,
and the page's picker.

**Next ticket.** `#235` (M1 — the owner's look, recorded) after this and #233; `#238`'s reset window is its own
row and is in PR #246. **The owner picks.**

## §0 — the one thing first

```bash
git -C /opt/data/the-st worktree add -b 234-disks /opt/data/the-st-wt-234 origin/main
cd /opt/data/the-st-wt-234
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                 # the vendor tree is fetched, not tracked
cp -a /opt/data/the-st/roms/. roms/               # the boot image is not in a fresh worktree

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q              # 0 errors (warnings are errors)
dotnet build TheST.sln -c Release -v q            # 0 errors (the gate runs the Release apphost)

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh                      # layers PASS — 16 ok
$H check-view                                     # view PASS — 90 ok        (must not move)
$H check-seam                                     # seam PASS — 13 ok        (the verbs this ticket adds)
$H check-input-post                               # input-post PASS — 33 ok  (#232's row)
$H check-disk                                     # disk PASS — 57 ok        (must not move)
$H check-drive                                    # drive PASS — 89 ok       (must not move)
$H check-write                                    # write PASS — 70 ok       (must not move)
$H check-loader                                   # loader PASS — 91 ok      (must not move)
$H check-reset                                    # reset PASS — 25 ok
$H check-host-reset                               # host-reset PASS — 21 ok
```

If `check-layers` is not 16 ok, or those rows are not 90 / 13 / 33 / 57 / 89 / 70 / 91 / 25 / 21, stop: the
numbers belong to `d513868` and the tree in front of you is a different machine.

## §1 — what the tree hands you (`d513868`)

| the ticket's clause | the tree today |
|---|---|
| the store's spool | **does not exist.** The only store is `Media/MediaStore.cs`: per-image write-back with a host path (`SourcePath`), the `<image>.wpt` sidecar, `Persistent` (a read-only directory falls back to the session), `WriteSector` in place, `Flush` on eject/exit. `IMediaStore` and `WriteBackKind { InPlace, NewFile, Refused }` are its contract (`design/disk-drive-model.md` §5.3) |
| loading an image | `Media/DiskImageLoader.cs`: `Open(string path)` → `LoadedImage(ImageInfo Info, DiskMedia Media, IMediaStore Store)` (it already builds the store), `Identify(bytes, path)` (the format is the **bytes'**, the path is a hint), `SizeTable`, `DecodeBpb`, `Uniform`; `LogicalImage(loaded)` |
| inserting | `Chips/DiskDrive.cs`: `Insert(DiskMedia media, long now)` (head to track 0, `MediaVersion++`, the cache cleared), `Eject(long now)`, `CanWriteAt`, `Present`, `WriteProtected`, `SetWriteProtected`; reached today only by the harness (`BootCommand:345`'s `--floppy`, `CheckDisk:868`) — **`MachineHost` has no insert and no eject** |
| the view | `Seam/Projections.cs:168` `DriveViewsJson()` reads `machine.Disk.Drive(i).View(instant)` and answers `index`, `present`, `writeProtected`, `motorOn`, `track`, `side`, `rpm`, `activity`, `sectors`, `blank`, `mediaVersion` — the V1 two selectors' data, already landed |
| the two verbs | `Seam/Commands.cs:170`: `disk-insert` and `disk-eject` answer `ok:false`, `"#234 owns the spool and the drives"`. The set's names are fixed (`Commands.cs:84`), and a verb's argument is one **string** |
| the page | `ui/index.html` has `<aside id="drives">` with `drive A` / `drive B` and `<p class="disk">empty</p>`; `ui/main.js:351` `showDrives()` prints `present`/`blank`/`track`/`protected`. **No file input, no selector, no upload** |
| the seam's shape | text messages are JSON (`Seam/Messages.cs`); `SeamSession.Receive` answers a **binary** page → server message with `"the seam has no binary page → server message"` (`:53`); the projections are asked by kind and a new kind is the contract's own extension point (§2, "a new panel adds a kind without touching the transport") |
| the boot image's own witness | `boot --floppy PATH` mounts a disk in drive 0 in the harness (`BootCommand`), and `check-write` drives a guest's writes through the FDC to a store — the pattern this ticket's rows copy |
| the bar's numbers | `check-disk` 57, `check-drive` 89, `check-write` 70 and `check-loader` 91 are the machine's and the loader's; this ticket feeds them and must not move them |

## §2 — the asks, in the order to take them, each with its witness

1. **The spool — and its question, settled here: an upload is named by its content.** The store owns a
   directory (a CLI `--store DIR`, default `store/` **beside the binary and never under `ui/`**, which the static
   middleware serves). At start-up the store enumerates it: every file whose **bytes** identify as a known image
   is a candidate entry, and the entry's name is `sha256[0..16] + the format's extension` (`.st`, `.msa`, `.dim`,
   `.stx`, `.stt`) — **a content hash, not the picked name**, because a hash is idempotent (the same file uploaded
   twice is one entry), cannot traverse or collide (`../../etc/passwd` is not a name, it is a hash's absence), and
   makes "is this the image I uploaded" answerable without trusting the client. The picked name is *display*: it
   rides in the `.wpt`'s companion metadata (the sidecar is already the store's own box for what the format does
   not carry) or in a small `spool.json` — the ticket chooses one and says so. A file the bytes cannot identify is
   listed **with the loader's reason**, never dropped silently. *Witness*: `check-spool` writes three files into a
   temporary store — a real `.st`, the same `.st` under another name, and a text file — and asserts one entry, a
   second upload that is a no-op, and one unreadable row carrying the loader's sentence.
2. **The upload, as bytes across the seam.** `design/host-layer.md` §9 is explicit that this is the seam's one
   insert path (the WASM build has no filesystem), so the bytes must cross the socket: a new **text** message
   `upload` — `{id, name, offset, total, data}` with `data` base64 — in chunks (48 KiB of bytes a chunk is 64 KiB
   of base64, one WebSocket text frame), each answered by `upload-ack {id, received, complete}` and the last by the
   entry it produced (`{hash, bytes, format, name}`). **Base64 rather than a new binary client → server message**
   because the seam's own rule is that there is no binary page → server message (`SeamSession.Receive:53`), and
   breaking it to save 25 % of a 720 KiB transfer is the kind of exception a later panel extends into a second
   protocol. Bound it: refuse `total` above the largest image the loader's size table allows, refuse an `offset`
   past `total`, refuse a second upload on the same `id` once it completed. *Witness*: a leg that uploads a real
   `.st` in chunks through `SeamSession.Receive`, asserts the entry id is the file's own sha256 prefix, and a
   second leg that sends a chunk out of order, an over-large `total`, and a duplicate `id` — three refusals with
   their sentences, none of them a dropped message.
3. **The listing and the two verbs.** A new projection kind **`store`** — one row per spooled entry: `id` (the
   hash), `name` (the display name), `bytes`, `format`, `insertedIn` (null, 0 or 1). `disk-insert` takes
   `"<drive>:<entry>"` (the verb's argument is one string; `"0:ab12cd34ef567890.st"`), `disk-eject` takes
   `"<drive>"`, both answer the drive's **new `drive-views` object** so the page needs no second question, and both
   refuse by name an unknown drive or an unknown entry. `MachineHost` gains `Insert(int drive, DiskMedia media,
   IMediaStore store)` and `Eject(int drive)` — the machine is `internal` there, so the seam reaches it the way
   `#232` reaches the controllers, and the instant is `MachineTime` (a record's instant is the machine's, always).
   *Witness*: a leg that lists an empty store (zero entries, no error), inserts, asserts `present` and
   `mediaVersion` moved, ejects and asserts it fell back; and a leg asserting **no projection and no answer
   carries the store's absolute path** — the gate's last clause as a string search over every JSON the seam can
   produce.
4. **Insert is a mount, not a swap.** `DiskDrive.Insert` bumps the media version and recalibrates; a title in the
   middle of a read must see a *change*, not a mixture — so the sequence is: the old store `Flush`es, the new
   `LoadedImage` is built, `Insert(media, MachineTime)`, and the drive's `drive-views` row changes in the same
   frame the sample does. Eject flushes before it drops the media (`design/disk-drive-model.md` §5.3's "`Flush`
   on eject and exit"). The shell must also flush on shutdown: `MachineHost.Dispose` or the program's exit path
   calls every inserted store's `Flush`, or a title's last sector is lost when the console is closed.
   *Witness*: a leg that inserts, has a guest program write a sector through the FDC, ejects, and reads the
   **spooled file's** bytes back — the change is in the spool and nowhere else (the original upload's own bytes,
   as the user's file would be, are the same file, so the assertion is the sector's content plus the `.wpt`
   beside it and no second file anywhere).
5. **The page's picker and the two selectors.** `<input type="file" accept=".st,.msa,.dim,.stx,.stt">` feeds the
   upload loop (a progress line, the entry's name when it lands); each drive becomes a `<select>` fed by the
   `store` projection plus an `eject` row, and the freed-by-a-restart claim is the projection's: reload the page,
   the same entries are there. `store` is asked on `welcome` and after each upload/insert/eject — the page's own
   polling cadence, never the machine's.
   *Witness*: the page in a browser against the release shell — pick a `.st`, watch it appear, insert it in A,
   see TOS see it (the desktop's A: icon), reload the page and find the list intact.

## §3 — the bar

- `scripts/validate.sh` green, with **`check-spool`** added as a row.
- **`check-disk` 57, `check-drive` 89, `check-write` 70 and `check-loader` 91 unmoved**: this ticket wraps the
  machine, it does not change it; `check-seam`'s 13 stay 13 unless the new message type adds a row, and if it
  does, say so in the record with the row named.
- **The folds must not move**: `EXPECT_DIGEST`/`EXPECT_STREAM` are `a61f107a…` / `17fb76c0…` with
  `EXPECT_DESKTOP=786` (`scripts/cpu-shape-check.sh:280`), `pops_per_frame` 37 646.5. One exception, and it is
  the owner's: a boot **with a floppy** is a different boot (`boot --floppy` mounts before the first fetch, so
  the guest's probes change the stream); if your rows boot with a disk, they are their own identity and never
  compared to the canonical pair.
- Release compiles; the page has no framework and no build step (ADR 0020 §2's falsifier) — the picker and the
  selectors are the browser's own elements.
- G8 is the host's reading, not this ticket's verdict (`the-st-host-layer`'s rule): quote both series and the
  parent alone if it reds, and leave the bar to the owner.

## §4 — traps

1. **A page never names a host path** — not in a verb's argument, not in a projection, not in an error string.
   The entry id is the handle; the display name is display. A refusal that echoes the spool's absolute path is the
   ADR 0016 leak with better manners.
2. **The spool must not be inside `ui/`.** The static-file middleware serves that directory whole; a `store/`
   beneath it publishes every disk image to anyone with the token and every disk *name* to anyone without.
3. **The format is the bytes'** (`DiskImageLoader.Identify`): an `.msa` renamed `.st` is an MSA, and a file whose
   extension lies must be identified by the loader's own reading — the hash's extension is written from the
   loader's answer, not from the upload's name.
4. **An upload is bounded and atomic.** A partial upload that fails mid-way leaves no entry (write to
   `<hash>.part`, rename on the last chunk); an interrupted console does not leave a spool the store half-list.
5. **`MediaStore` writes in place, so the spooled copy *is* the user's disk.** The user's own file is never
   touched: it was uploaded, and its bytes live in the spool. "Updating the user's file is an explicit export"
   (§9) is a later ticket; do not grow one here.
6. **The instant is the machine's.** `Insert`/`Eject` take a time and the drive's sample is stamped: use
   `MachineTime`, never a host clock (`#232`'s trap 3 again, and the reason a record moves between runs).
7. **A raw write creates a new file in the spool** (`§5.3`: a `.st`/`.msa` source is auto-converted to `.stx`), and
   the ticket's gate still holds — the new file is in the spool, and the original spooled copy is unmodified. The
   `store` projection must show the new entry the drive is now on (`insertedIn` and a new `id`), or the page lies
   about which disk it holds.
8. **Deleting an entry a drive holds** is a V2 verb (there is no `disk-delete`); but a start-up enumeration that
   finds a file the store cannot identify must be a listed row with its reason, not a silent skip.
9. **The `.wpt` is written atomically** (temp + rename) and read on mount (missing = writable) — the sidecar's
   rules are already `MediaStore`'s; a spool that keeps its tab in memory only loses it at restart, which the
   gate's "listed again after a restart" would catch as a different disk.
10. **Two clients, one machine.** `#231`'s shell shares one `MachineHost` across sockets: an insert by one client
    changes what every client's `drive-views` answers, and the page asks after each verb — do not cache the
    listing in the page's session colour, and do not let a second client's `store` view disagree about
    `insertedIn`.

## §5 — reading list

- `design/host-layer.md` **§9 (disks)** — the paragraph the ticket implements, and §2.1 for the seam's shapes as
  they landed; `design/host-layer.md` §8 for the page's regions.
- `design/disk-drive-model.md` §5.3 (write protect, media change, write-back, the sidecar, `Flush` on eject/exit);
  `design/disk-path.md` (the FDC and the drive); `design/disk-loader.md` (the formats and the loader's rules).
- ADR 0016 (the host's surface: no `TheST.Machine` type, no hidden global path), ADR 0020 §2 (no framework, no
  build step) and §4 (the layer the store lives in: the Emulator, not the Host).
- `src/TheST.Emulator/Media/` — `DiskImageLoader.cs`, `MediaStore.cs`, `ImageFormat.cs`, the readers and writers;
  `src/TheST.Machine/Chips/DiskDrive.cs` (`Insert`, `Eject`, `Present`, `WriteProtected`);
  `src/TheST.Emulator/Host/MachineHost.cs`; `src/TheST.Emulator/Seam/{Messages,SeamSession,Commands,Projections}.cs`;
  `src/TheST.Host/Program.cs` (the token gate, the static files, the client loop).
- `tools/validation-harness/CheckWrite.cs` (a guest write through the FDC to a store), `CheckDisk.cs` (the drive's
  own rows), `BootCommand.cs` (`--floppy`, `--out`), `CheckSeam.cs` (the recorded-session pattern a new message
  type extends).

## §6 — done, and what is not

**Done** is the ticket's own gate: a `.st` image picked in the browser boots; the same image is listed again after
a restart; a title that writes to its disk leaves the change in the spool and nowhere else; no page ever names a
host path — with `check-spool` green, `validate.sh` PASS, and the two selectors holding real disks.

**Not here**: M1 (#235, the owner's look), exporting a disk back to the user's own file (§9's explicit export),
deleting a spool entry, the V2 drive panel's face and strip (the same `drive-views` projection feeds it), V3's
catalogue, and the WASM build — which inherits this store's absence of a filesystem, and is the reason the upload
is the seam's one insert path.
