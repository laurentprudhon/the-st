# #494 — Xenon II disk 2 — CLOSED: the STX field that crosses the index, placed around the track

> **Closing state written 2026-12-22; merged as `fca2a532` on `main`** (branch `494-xenon2-disk2`:
> `472566a6` fix + `b8b8232a` record/brief; PR #502). The numbers were taken on the graded sources
> `2472dd7b`, byte-identical to the merged tree (`git ls-tree -r <sha> -- src tools tests '*.sln' |
> sha256sum` = `cc747da3…`); the merged tree re-read the same readings, folds and replay witness.
> Ticket #494 is closed; the owner's sentence, verbatim: *"Xenon II runs well until it asks for
> disk 2, then seems to be stuck in a loop between sector 0 and 5 of track 0 of disk 2"*.
> The record is `docs/handoffs/the-st-494-after-xenon2-disk2.md`.

## What the tree hands you (taken on `472566a6`, 2026-12-22)

| fact | value |
|---|---|
| the fix | `DiskFormat.FieldBytes` + `WriteFieldCircular` (`src/TheST.Machine/Chips/DiskFormat.cs`); `StxReader.ReadImageTrack` places a field whose span fits the track circularly when `start + fieldBytes > length`; `DiskLayout.Describe` attributes a data mark to the ID field ahead of it on the circle (`Chips/DiskMedia.cs`) |
| Disk 2 track 0 (`store/635736713dd053fb.stx`) | sector 1 at `bitPosition` 50 152 (byte 6 269) on a 6 295-byte image: IDAM 6 268, data mark 17, payload 18..529; the map now carries **10 Idam + 10 Data** blocks (was 9 + 9); sector 1 Data at offset 17, ReadTicks 524 928 (16 404 µs) |
| Disk 1 track 0 (`store/0658b248609a54fe.stx`) | unchanged, 10 + 10 |
| unit witness | `check-stx` **67 ok** (was 61; the six #494 rows FAIL 6 on the base) |
| replay witness | `probe --floppy 0658… --insert-at 3000:6357… --frames 3600`: digest `82EB132877247005` through 3 168, **title screen at 3 169** (`435726923B6DF50E`), 3 600 `25B83BFBD117B47A` `pc=007f7e`; fdc after the swap: `$80` then `$d0`, no retry (base: `$80` only, 14 commands one per 39.94 frames) |
| oracle | Hatari 2.6.1-devel + Pasti, same images: prompt state `$426E2 = 0006 760e 0000 0040` at 59.4 s, swap, breakpoint `$41454` (after the `X2B ` check) hit at 60.7 s, `$6760E` = `601c58324220` |
| gate | shape check on `2472dd7b` (`runs/20261221T233500Z/shape`): corpus 317 500 / 317 500, folds colour `90dd15a9… / d9c67e7d…` desktop 1 121 and mono `f51dbedf… / fd8dcfd0…` desktop 891 **unmoved**, interface PASS; **G8 red as a host reading** (parent alone on a quiet box 12.46 ms, tightest delta -0.14 ms, pops 68 221.3 both). `validate.sh` stamp `runs/20261221T234434Z`: 3 074 ok, **1 FAIL — G8 only** (12.84 ms beside a #493 sibling boot). **No bless owed.** Merged as `fca2a532` (2026-12-22) on the owner's word; #494 closed |
| design | `design/disk-loader.md` §5.4 amended 2026-12-21 (#494) |

## Residue that is not this ticket's

- **#501** — after #494 a read of an index-crossing STX sector starts its data one revolution early
  when the head is in bytes 0–17 or 6 269–6 294 of the 6 295-byte track (44 of 6 295 phases,
  0.70 %): `Floppy.Search`'s `dataStart = NextByteInstant(dam + 1, at)` drops the revolution the
  found IDAM lies in. Bytes and status right; the completion instant ~1 rev early. Witness: a row
  in `check-stx`'s #494 fixture with the head at byte 0.

## Next

- **#493** (Gods disk 1 hangs on LOADING GAME) and **#492** (braindamage after the 3D part): the
  round-3 siblings' briefs are already on `main` (`the-st-493-gods-loading-again.md`,
  `the-st-492-braindamage-after-3d.md`), so no successor brief is written here; a sibling session
  was executing #493 during this sitting. Parallel alternatives: **#490**, **#485–#487**. This
  sitting's change is the STX reader + `DiskLayout.Describe` (image-load path only, no bus/timing
  change): the boot witnesses are expected unmoved — the folds above were measured on the branch
  and re-read on the merged tree (`90dd15a9… / d9c67e7d…`, desktop 1 121, 68 221.3 pops a frame).
