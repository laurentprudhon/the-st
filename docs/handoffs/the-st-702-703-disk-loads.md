# #702, #703 — closing state: the placed `.stx` field's size code, and EmuTOS's cached floppy track

> **Closing state, 2026-12-29** (host wslc). Both tickets are on PR #721 (branch `702-703-disk-loads`): #702
> `7a41f413`, #703 `42b32f70`, inbound `origin/main` merged as `fc26612b` then `9e4975d7`; record
> `docs/handoffs/the-st-702-after-disk-loads.md`. Readings re-taken on `9e4975d7` (sources `51458b22…`,
> `src/TheST.Machine` `4da357bb…` = inbound #712/#686/#705's; this branch's own commits kept `fd0764ab…`). One
> file for both tickets as the owner asked. Gate on `9e4975d7`: stamp `runs/20261229T213320Z`, **3201 ok, 1 FAIL
> — G8 only** (`12.30 ms` against the `11.50 ms` budget, pops 68251.5); alternating child/parent Release boots
> read 12.05/12.59 vs 12.54/11.99 ms (loadavg 1.27–1.35, delta +0.05 ms) — the owner ruled 2026-12-29: **accept
> G8 as is**, merge the fixes, store the Batman patch for EmuTOS in the-st-software `patches/` (`798b275`).

## Next ticket

**#705 has landed and closed** (its brief and after-record are on `main`). The next open brief is **#707** —
`docs/handoffs/the-st-707-page-key-positions.md` (issue #707, open): the page still drops every no-character key
but the three modifiers — arrows, F-keys, Help, Undo and Caps Lock have positions the seam now routes. Nothing in
#702/#703 blocks it.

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
  1000, title frame 1500 (re-taken on `9e4975d7`: same). `boot --frames 1400` Debug pair `82335cea` /
  `8c4f675e`, desktop 1121, byte-identical to inbound `02e246ba`; `cpu-tests --corpus mame` 317,500 / 317,500.

### #703 — `42b32f70` (docs only)

- `design/os-incompatibilities.md` has the `C6` row in §2 and the §3A dossier (the guest's boot-sector loader at
  `$103E`/`$1084`, the two OSes' answers at the Floprd, P3/P1/P2). No source file changed
  (`ls-tree` sources `e38975ae…` at the time; `51458b22…` after the inbound merge).
- Cross-OS status (P3): the image runs under TOS 1.62; EmuTOS 1.4 panics at frame 513 (`F409` at `$00021000`,
  vector 11) because its `finfo[0].cur_track` cache (0) disagrees with the WD1772 Track register/head (1) left by
  the guest's raw loader. Readings re-taken on `9e4975d7`: EmuTOS 1.4 `pc e13ca2` / 5 899 090, TOS 1.62
  `pc 021186` / 20 245 667.
- P1 media patch stored in the-st-software under the owner's ruling of 2026-12-29: `patches/batman-a-emutos-1.4/`
  (`patch.json`, offline `apply.py`, `README.md`) at main `798b275`, plus the `patches/` README and root README
  rows; text and structured data only, no image bytes in git. Boot-sector plaintext delta at `$17C`/`$18A–$1A9`
  (pass-2 Restore `$03`), stored-sector delta 35 bytes in `$17C–$1FF` (checksum `$7726 → $C82B`), both `.stx`
  copies at file `$16C`/`$1930`; 14 byte runs / 70 bytes; patched image is a derived copy keyed by sha256
  `253d7245256b5180bb3739654446e19f60b507f7a7d32422b21c5b13744a2904` (handle `253d7245256b5180`). EmuTOS 1.4 +
  P1 reaches the BATMAN credits/intro screen (frame-1500 picture byte-identical to TOS 1.62's), TOS 1.62 + P1
  unchanged. No store image rewritten, no machine or OS ROM change.

## 2. Residue that is not this ticket's

- **The merge of PR #721** — the owner ruled it on 2026-12-29; the merge sha and the merged-main boot pair land in
  the post-merge docs follow-up.
- **C6's P1** — the patch record + offline script now live in the-st-software `patches/batman-a-emutos-1.4/`
  (`798b275`); inserting the derived image into the host store stays the owner's own step.
- Nothing else belongs to #702 or #703.
