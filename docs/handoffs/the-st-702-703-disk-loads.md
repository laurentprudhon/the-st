# #702, #703 — closing state: the placed `.stx` field's size code, and EmuTOS's cached floppy track

> **Closing state, 2026-12-28** (host wslc). Both tickets are executed on branch `702-703-disk-loads`, pushed at
> `42b32f70`: #702 in `7a41f413`, #703 in `42b32f70`, the merge of inbound `origin/main` (`12a2908a`) as
> `fc26612b`; record `docs/handoffs/the-st-702-after-disk-loads.md`. Readings re-taken on the merged tree
> `fc26612b` (sources `e38975ae…`, `src/TheST.Machine` `833453cb…` = inbound #712/#686's; this branch's own
> commits kept `fd0764ab…`). One file for both tickets as the owner asked. **The PR opens from the prepared
> payload and waits on one condition: the gate's G8 row is red on the busy host** (`25.57 ms` against `11.50 ms` while four sibling
> `validate.sh` gates ran, load average 8.15; alternating child/parent Release boots both read 14–16 ms with
> identical `pops_per_frame` 68251.5, delta +0.23 ms — the host's number, not the branch's).

## Next ticket

**#705** — its brief is already on `main` (`docs/handoffs/the-st-705-bg-cursor-assert.md`, branch
`705-bg-cursor-assert`): Debug ASSERTION 8 in the SCU's BG cursor aborts a TOS 1.62 desktop launch of 1st Word
Plus. One mechanism, one file side (`src/TheST.Machine/Chips/SystemControlUnit.cs`); nothing in #702/#703 blocks
it.

## 1. What the tree hands you

### #702 — `7a41f413`

- `StxReader.ReadImageTrack` passes `descriptor.IdSize & 0x03` as `sizeCode` to both placement calls
  (`DiskFormat.WriteField`, `WriteFieldCircular`); a placed 1024-byte sector's ID reads 3 and its data block
  describes 1 025 bytes.
- `check-stx` 69 → **76 ok** (new `PlacedSizes()` rows: linear + index-crossing placed 1024-byte fields, ID size
  byte 3, `Data.Length` 1025, payload equal, CRC over 1024; the four map rows fail on the base with
  `ID size byte = 2` / `513 bytes`). `check-loader` 120 ok, `check-disk` 64 ok.
- `design/disk-loader.md` §5.4 gained the sentence on the placed field's ID size code.
- Witness — Lemmings `4d0592758edff164.stx`, EmuTOS 1.4 UK, `probe --frames 1500`: before `pc 0711e0`,
  20 492 974 instructions, picture all black; after `pc 003908`, 20 107 060 instructions, Psygnosis logo frame
  1000, title frame 1500 (re-taken on `fc26612b`: same). `boot --frames 1400` Debug pair `82335cea` /
  `8c4f675e`, desktop 1121, byte-identical to inbound `12a2908a`; `cpu-tests --corpus mame` 317,500 / 317,500.

### #703 — `42b32f70` (docs only)

- `design/os-incompatibilities.md` has the `C6` row in §2 and the §3A dossier (the guest's boot-sector loader at
  `$103E`/`$1084`, the two OSes' answers at the Floprd, P3/P1/P2). No source file changed
  (`ls-tree` sources `e38975ae…` on both sides).
- Cross-OS status (P3): the image runs under TOS 1.62; EmuTOS 1.4 panics at frame 513 (`F409` at `$00021000`,
  vector 11) because its `finfo[0].cur_track` cache (0) disagrees with the WD1772 Track register/head (1) left by
  the guest's raw loader. Readings re-taken on `fc26612b`: EmuTOS 1.4 `pc e13ca2` / 5 899 090, TOS 1.62
  `pc 021186` / 20 245 667.
- P1 media patch measured in scratch only (owner's ruling pending under #695 §7): boot-sector plaintext delta at
  `$17C`/`$18A–$1A9` (pass-2 Restore `$03`), stored-sector delta 35 bytes in `$17C–$1FF` (checksum `$7726 →
  $C82B`), both `.stx` copies at file `$16C`/`$1930`; patched copy
  `/opt/data/cache/scratch-702-703/batman-p1.stx`, sha256
  `253d7245256b5180bb3739654446e19f60b507f7a7d32422b21c5b13744a2904`. EmuTOS 1.4 + P1 reaches the BATMAN
  credits/intro screen (frame-1500 picture byte-identical to TOS 1.62's), TOS 1.62 + P1 unchanged. No store file
  written, no machine or OS ROM change.

## 2. Residue that is not this ticket's

- **C6's P1 in the store** — the owner's ruling under `#695` §7 (Q1–Q4); if he wants it, it lands as the §6
  hash-keyed patch record + offline script and a new store file, never a source change.
- **The one condition on the merge** — the owner's word on the red G8 row (host proof in the record) or a
  re-run on a quiet box; no other residue belongs to #702 or #703.
