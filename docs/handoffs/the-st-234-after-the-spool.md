# #234 — after: the spool, the upload, and the two selectors that hold one

The last build slice of V1's host layer (map [#217](https://github.com/laurentprudhon/the-st/issues/217))
landed on branch `234-disks` in the worktree `/opt/data/the-st-wt-234`, off `500ba10` (the ticket's own
brief). The gate's stamp is `runs/20261212T110409Z`: **61 steps, 1 532 `ok`, one red row — G8, the host's
reading** (7.16 ms of a 7.00 budget), with the same tree reading 6.77 / 6.91 / 6.85 / 7.26 ms on a quiet
box and the parent alone reading 7.44 / 6.88 / 6.99. `pops_per_frame` is 37 646.5 everywhere. §"the bar"
below carries every series and every stamp; the bar itself is the owner's (§3 of the brief said so).

## the commits, by slice

| commit | what it landed | what moved |
|---|---|---|
| `098d3f9` | feat — `Media/SpoolStore.cs`, `IMediaStore.Sync` in `MediaStore`, `MachineHost.Insert`/`Eject` and the flush at every boundary, `upload`/`upload-ack` in the seam, `store` as a projection, the two disk verbs, `--store` on the shell | no fold: nothing under `src/TheST.Machine` was touched |
| `f0b2f14` | page — the picker, the two `<select>`s, the progress line, the signature-guarded rebuild | none |
| `1ea69ed` | check — `CheckSpool.cs` (29 assertions), its `Program.cs` case, `validate.sh`'s step | +1 gate step; `check-seam`'s 13 unchanged (the two new message types add no row to that session) |
| `3108828` | docs — `design/host-layer.md` §2/§2.1/§9/§10, `design/disk-drive-model.md` §5.3, `design/validation.md` §5a (H5) | none |
| `1796755` | fix — the harness's port-B comments name the side they select (sixteen in `CheckDisk.cs`, one in `CheckBus.cs`) | none: comments only, `check-bus` 24 / `check-disk` 57 / `check-spool` 29 re-taken |

## the witnesses, before and after

| witness | `500ba10` | this branch |
|---|---|---|
| `check-spool` (H5) | absent | **spool PASS — 29 assertions** |
| `check-seam` (H4) | 13 | 13 |
| `check-view` | 90 | 90 |
| `check-input-post` | 33 | 33 |
| `check-disk` | 57 | 57 |
| `check-drive` | 89 | 89 |
| `check-write` | 70 | 70 |
| `check-loader` | 91 | 91 |
| `check-reset` | 25 | 25 |
| `check-host-reset` | 21 | 21 |
| `check-layers` | 16 ok | 16 ok |
| folds (`boot --frames 1400`, Debug, `runs/20261212-fold234`) | — | **`a61f107a…` / `17fb76c0…`, desktop 786, 37 646.5 pops** — the constants, unmoved |
| G8 (Release, `--frames 1400`) | 7.44 / 6.88 / 6.99 ms (parent worktree, load 2.29–2.32) | 7.16 (gate), 6.77 / 6.91 / 6.85 (load 1.13–1.17), 7.26 (load 2.32) |

**The sharpest proof is `check-spool`'s fourth leg, and it is the machine's, not the seam's**: a guest program
writes sector 1 of track 0 side 0 through the real `$A0` command and the DMA, the eject's flush runs, and the
**spooled file's own bytes** carry the pattern while the sector beside it is the upload's — with the spool
holding the image and `spool.json` and nothing else. The listing then follows the written file's new hash,
which is the "the page never lies about which disk it holds" clause as a file read.

**The page's own witness, in the Release shell with a real browser** (`--store /opt/data/cache/scratch/spool-store`):
a 737 280-byte `.st` picked through the input crossed in fifteen 48 KiB chunks and landed as
`d83541f442f81da8.st` with the picked name `spool-smoke.st`; inserted in drive A the panel read
`disk · track 0` and the GEM desktop came up with its drives' icons; a page reload found the same listing and
the same disk in A; a **server restart on the same directory** printed `store … (1 entry)` and the page listed
it again by name; an eject fell back to `empty` and freed the entry for both drives.

## what the session found beside the ticket

1. **Nothing in the tree called `MediaStore.WriteSector` or `WriteTrack`.** The machine's half was done —
   `DiskDrive.WriteSector` replaces the media's bytes — but no caller carried those bytes to a file, so the
   ticket's own witness ("a guest writes a sector, and it lands in the spool") had no path at all. The bridge
   landed as `IMediaStore.Sync(media)`: the host diffs the medium against the source at the drive's
   boundaries (eject, a swap, the console's shutdown). It is Emulator-only and the Machine still names no
   store, which is the constraint that made a per-write callback the wrong answer.
2. **The FDC's side select is active low and the port-B value is the trap** (`Chips/Disk.cs:436`,
   `(port & 0x01) == 0` is side 1). A write driven with `$BC` lands on **side 1**, which a RAM-to-RAM
   round trip cannot see — `check-write`'s own bench compares two RAM windows and passes either way. The
   spool row is the first one that read *which* side, and it failed on exactly that. `$BD` is side 0.
   The machine was right and `check-disk`'s two polarity rows already asserted both levels; what was wrong
   were the **labels**: sixteen `$BC` writes in `CheckDisk.cs` and one in `CheckBus.cs` said "side 0 (bit 0
   high)". `1796755` corrects them (comments only; `check-bus` 24, `check-disk` 57 and `check-spool` 29
   re-taken after the edit, unmoved).
3. **An upload of the same bytes under a second name is one entry, and the canonical file appears beside the
   picked ones** rather than replacing them: dropping `disk.st` into the spool by hand and uploading it again
   leaves `disk.st`, and one `<hash>.st`. The store never deletes a file it was not handed.

## the traps that were real

- **the path, three times**: the refusal sentences, the ack and the projection were each written to carry the
  handle and never `entry.Path`; the last leg of `check-spool` greps 60 answers for the spool's directory and
  for a `path` member, and it is the assertion that would catch a leak added later in any of them.
- **`.part` under a refusal**: an upload abandoned mid-way left a `upload-<id>.part` behind, which the gate's
  "no `.part` file(s)" row caught on the first run. A refused chunk now *ends* the upload (its `.part` is
  deleted), so a client that is out of step starts again under a new id. Stale `.part` files are also taken
  back at start-up.
- **two drives, one file**: nothing stopped a second `disk-insert` putting the same entry in drive B, and two
  `MediaStore`s over one file would each flush their own copy of it. The verb refuses it by name now
  (`'<handle>' is in drive 0 — eject it there first`), and the page lists that entry disabled.

## the bar, as it stands

- `bash scripts/validate.sh` — stamp `runs/20261212T110409Z`, tree at `3108828` (the run was taken on the
  working tree that the first four commits record; the fifth, `1796755`, is comments in the harness, and the
  three rows that read them were re-taken afterwards): **61 steps, 1 532 `ok`, one `FAIL`** — G8.
- G8, the host's reading, all on this box (`12th Gen Intel(R) Core(TM) i7-12700H × 20`):

  | run | tree | mean | on the desktop | pops | load |
  |---|---|---|---|---|---|
  | gate `runs/20261212T110409Z` | branch | 7.16 | 6.71 | 37 646.5 | (gate, busy) |
  | `runs/20261212-g8-child-1…3` | branch | 6.77 / 6.91 / 6.85 | — | 37 646.5 | 1.13–1.17 |
  | `20261212-g8-child-4` | branch | 7.26 | 6.63 | 37 646.5 | 2.32 |
  | parent worktree `the-st-wt-234-parent` at `500ba10` | parent | 7.44 / 6.88 / 6.99 | 6.54–6.67 | 37 646.5 | 2.29–2.60 |

  The two trees interleave under load and `pops_per_frame` is identical in all seven runs: this row is the
  host's, not the ticket's, and it is the owner's to read. **No bless is owed** — the folds equal
  `EXPECT_DIGEST` / `EXPECT_STREAM` with `EXPECT_DESKTOP` 786.
- `scripts/check-layers.sh` 16 ok; Release builds; the page has no framework and no build step.

## what is not here

- **A raw track write's gap bytes.** `MediaStore.WriteTrack` still creates a new `.stx` and nothing in V1
  drives a Write Track command, so the spool's write-back is sector-level: a title that changes a track's
  *data* lands in the file, a title that rewrites a track's *gaps* would need the copy-on-write path wired
  the same way. It is the same shape of work as this ticket's `Sync` and it belongs to the first ticket that
  has a caller for it.
- Exporting a disk back to the user's own file (§9's explicit export), deleting a spool entry (V2's
  `disk-delete`), the V2 drive panel's face and strip (the same `drive-views` feeds it), and the WASM build —
  which inherits this store's absence of a filesystem and is the reason the upload is the seam's one insert
  path.

## the next ticket

`#235` — M1, the owner's look at the whole page (`design/validation.md` §5: he boots it and looks at the GEM
desktop), the one row with no automatic witness. `#238`'s reset window is its own row and is in PR #246.
**The owner picks.**
