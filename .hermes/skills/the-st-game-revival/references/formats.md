# Formats pinned by sitting 1 (measured on `RICK.DAT`, `05a43357dff2f9ab.st`, `79c2d1d15e908ed2.stx`),
# extended in sitting 3 (asset and input shapes, measured on the game body, `0a04619e`)

## 1. The Medway Boys / Zippy packer (`RICK.DAT`)

Measured from the loader's own code (552 code bytes at `0x0157F0`, true load base `0x0157D4`) and
confirmed by a Python re-implementation that reproduces the machine's RAM text byte-for-byte.
Reference script: `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`.

### 1.1 Where the stream lives

- `RICK.DAT` is a GEMDOS PRG: magic `601A` at file offset 0, tlen `0x18592` (99 730), dlen 0,
  blen 0, slen 0, flags 0, absflag `$FFFF` (so no relocation stream; the file's last 4 bytes are
  `00000000`). Loaded base `0x0157D4`, text at `0x0157F0`; the 28-byte header area at the base is
  zeroed by TOS on load, the file text sits at `base + 28`.
- The 552-byte loader occupies `text+0 .. 0x015A30`; the packed stream starts right after the
  loader's data (`~0x015A52`) and runs to the end of TEXT. The **first `0x377CE` bytes of the output
  are written in place over the loaded program** — the depacker reads from the end of TEXT downwards
  and writes from `p_tbase + 0x300 + outlen` downwards, so the stream and output overlap.
- The depacker's state at entry (`basepage` at `0x0156F0`): `p_tbase = 0x0157F0`,
  `p_dbase = p_tbase + tlen = 0x02DD82` (text end). `a0` (stream pointer) starts at `p_dbase`,
  `a1` (output low bound) = `p_tbase + 0x300 = 0x015AF0`, `a2` = `a1 + outlen`.
- End-of-TEXT layout, from high address down:
  | at | field |
  |---|---|
  | `text_end - 4` | `outlen`, u32 big-endian (`0x000377CE` = 227 278) |
  | `text_end - 8` | seed 1 (`d5`) — loaded, XORed into `d5`; **dead** (never read again) |
  | `text_end - 12` | seed 0 (`d0`) — first 32-bit bit word |
  | below | compressed words, each a 32-bit big-endian word read at `a0 -= 4` |

### 1.2 The bit machine

- Words are consumed **LSB first**. `d0` is shifted right by one (`lsr.l #1,d0`) per bit; C = the
  bit.
- Refill when `d0 == 0` after a shift: read the next word `w` at `a0 -= 4`; `d5 ^= w` (dead);
  `CCR = 0x10` (X=1); `roxr.l #1,d0` → `d0 = 0x80000000 | (w >> 1)`, and the consumed bit is
  `w & 1`. The 1 shifted into bit 31 is a sentinel: 31 further shifts bring it to bit 0, and the
  next shift sets `d0 = 0`, triggering the next refill. So each word contributes 32 bits: bit 0 at
  the refill, bits 1..31 over the next 31 shifts; the sentinel itself is never a data bit.
- Multi-bit fields are read by `roxl.l #1,d2` (n bits, MSB-first value): `sub_00015A16(n)`
  clears `d2.w`, loops n times: take a bit into X, `roxl` into `d2`. The first bit consumed is the
  field's most significant bit.

### 1.3 Tokens

The output is built **backwards**: `a2` starts at `a1 + outlen` and decrements. A copy step is
`a2 -= 1; out[a2] = out[a2 + offset]` (overlap allowed; source is toward higher addresses, already
written). The loop stops when `a2 <= a1`.

| bits read | token |
|---|---|
| `0` then `0` | literal run: 3-bit `n`, then `n+1` bytes, each 8 bits (MSB-first) |
| `0` then `1` | copy 2 bytes with an 8-bit offset |
| `1` then 2-bit `k` = 0 | copy 3 bytes, offset = 9 bits |
| `1` then 2-bit `k` = 1 | copy 4 bytes, offset = 10 bits |
| `1` then 2-bit `k` = 2 | copy `m+1` bytes: 8-bit `m` first, then 12-bit offset (`m` 0..255) |
| `1` then 2-bit `k` = 3 | literal run: 8-bit `v`, then `v+9` bytes, each 8 bits |

(Offsets are word-sized distances `d2.w`; the copy count comes from `dbf d3w`, i.e. `d3+1`
iterations.)

### 1.4 The loader's placement of the output

1. Unpacked output is written at `0x015AF0 .. a1+outlen` (`0x015AF0..0x0004D2BE` for RICK.DAT).
   The output is a **standard GEMDOS PRG file**: 28-byte header + text + (here empty) relocation
   stream. For RICK.DAT: magic `601A`, tlen `0x377AE` (227 246), dlen 0, blen 0, slen 0, flags 0,
   absflag 0, 4-byte relocation stream `00000000`; total 227 278 B; sha256
   `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`.
2. The loader reads the unpacked header at `0x015AF0`: `tlen` at +2, `dlen` at +6, `blen` at +0x0A;
   sets the base page `p_tlen/p_dlen/p_blen` and `p_dbase = p_tbase + tlen + dlen`,
   `p_bbase = p_dbase + dlen`. It then applies the unpacked relocation stream at
   `a3 + 0x1C + tlen + dlen` (addend `p_tbase`; offsets TEXT-relative; `1` = skip 254; 0 ends) —
   empty here. Its `d0 = *(u32*)(basepage + 8)` reads `p_tbase` because the base page is at
   `p_tbase - 0x100` for this loader (the first 0x300 bytes of the program are the loader).
3. `Physbase()` (0x0F8000 on this 1 MiB machine) + `0x7F00` = **`0x0FFF00`** (the last 256 bytes
   of 1 MiB). The loader copies **49 bytes** (`0x31`) from **`0x01593E`** to `0x0FFF00` and sets:
   `a1 = unpacked_text_start = 0x015B0C`, `a3 = p_tbase = 0x0157F0`, `d2 = outlen/8 + 1`, `a4 =
   p_tbase = 0x0157F0`, `a6 = unpacked end = 0x0004D2BE`, then `jmp 0x0FFF00`.
4. The stub at `0x0FFF00`: `move.l (a1)+,(a3)+` twice per `dbf d2` iteration → slides the unpacked
   text down over the loader to `0x0157F0` (`0x0157F0..0x04CF9E`); clears from `p_bbase = 0x04CF9E`
   to `a6 = 0x04D2BE` (800 B); `jmp (a4)` → the unpacked entry at `0x0157F0`.
   (The bytes after the stub's `jmp (a4)` in the 49-byte block are not executed: `jmp (a4)` leaves
   the stub; they are read from the copied block only.)

### 1.5 The unpacked program's two stages

- **Stage 0 — `0x0157F0`** (72 code bytes, 1 function `sub_000157F0`, 19 instructions, 16
  statements, tiers 3/11/5): `Cconws(pc+0x72)` = string at `0x015864` (ESC `f`, ESC `E`, the
  `*`-bordered cracktro text — the "screen" is the TOS console rendering of this text, not a
  bitmap); `Crawcin()` (selector 7); `cmp.b #$74` (`'t'`) → `d7 = -1` (trainer); copies 25 longwords
  (100 bytes) from `0x015838` to `0x00077F00`; `jmp $00077F00`. While it waits in `Crawcin` the
  machine sits at `$E13CA2` (the probe's pc at frames 1200–2600).
- **Stage 1 — the 100-byte stub at `0x015838`, copied to `0x00077F00`**:
  `move.l (a2)+,(a3)+; subq.l #1,d1; bne` with `a2 = 0x015C5A`, `a3 = 0x0000CB04`, `d1 = 0xDCD2`
  (226 120 B copied); `tst.l d7; beq +0x1A`; if trainer: `move.w #$6606` at `0x03E204`,
  `0x03E130`, `0x03E3D8`; `jmp $0000CC04`. The game body's working base is **`0x00CB04`**; the
  block's first bytes at `0x015C5A` are `00 00 CB 04 00 07 80 00 00 00 CC 04 …` (a pointer table:
  `0x0000CB04`, `0x00078000` — the 512 K screen base — `0x0000CC04` = entry, …); the entry is
  `0x00CC04` = block + 0x100. The block spans `0x015C5A..0x04CFA2` (226 120 B).

### 1.6 Strings in the unpacked image (address = file offset + `0x0157D4`)

| string | address |
|---|---|
| `THE MEDWAY BOYS` | `0x0158C8` |
| `Present` | `0x01594A` |
| `RICK DANGEROUS+` | `0x01599A` |
| `Cracked, Packed and Trained by` | `0x015A11` |
| `>>>   ZIPPY   <<<` | `0x015A58` |
| `Press 'T' for Trainer` | `0x015ABD` |
| `Greetings to :` | `0x015B34` |
| entry's `Cconws` string (`1B 66 1B 45 …`) | `0x015864` |

The packed file itself has the loader's own first cracktro line at `0x015A4E` (`ESC Y` cursor
position + `THE MEDWAY BOYS`, `\x00` padded); `Getrez()` != 0 patches the byte at `0x015A51` to
`0x39`.

### 1.7 The loader's variables (true base, `RICK.DAT` as loaded)

`0x15A30` old SSP (Super); `0x15A34` p_dbase (`0x02DD82`); `0x15A38` p_tbase+0x300 (`0x015AF0`);
`0x15A3C` outlen (`0x000377CE`); `0x15A40` p_tbase (`0x0157F0`); `0x15A44` saved palette word;
`0x15A46` output end (`0x0004D2BE`); `0x15A4A` Physbase (`0x000F8000`); `0x15A4E` Cconws message.

## 2. The `.stx` original (`79c2d1d15e908ed2.stx`) — the protection, not a reader defect

- Pasti header 83 track blocks, revision 2; geometry 83 × 10 × 512, track length 6 233.
- All 83 tracks: flags `0x0061` (track image + sector blocks); tracks 0..79 have 10 descriptors
  (IDs 1..10, size code 2 = 512 B); bit positions step 4 832 bits = 604 B; `MFMSize` = image size
  (6 233 on track 0 — the "long track"); tracks 80..82 carry an image, 0 sectors. The 800 fields
  are placed from the descriptors (`bitPosition/8 - 16`), payloads from the descriptors' data offsets.
- Reader maps the file's bytes correctly: survey's boot `bytesHex` = track 0 sector 1's descriptor
  payload byte-for-byte; the root garbage = descriptor payload bytes at logical offset 5632
  (track 1 sector 2). The 800-sector payload concatenation = 409 600 B, sha256
  `2234febff9ceb60e6749dc2054810c7c413afb715e3e735959d2f11da196dcb0`.
- The boot sector (`60 1E …`, checksum `$1234`, "Protection (C)1989 Rob Northen Computing" at
  `0x70`) is a loader stage: `bra.s 0x20`; `48E7 F0F0`; BIOS `Getbpb(dev 0)`; `lea 0xAE(pc)`;
  table `01E2 01E4 01E6 01E8 0000` (sector numbers 482, 484, 486, 488 = track 48 sectors 3..10 at
  10 spt); `Rwabs(read, buf=d3, dev 0, recno=(a3)+, recs=2, lrec=0)` with `d3 = _membot` += 0x400;
  `move.l _membot,-(sp); rts` jumps to the loaded stage. Track 48 sector 3 begins `60 00 00 88`
  (a `bra.w`). The BPB at `0x0B..0x1B` is a valid 10-sector/80-track BPB (512, 2, 1, 2, 112, 800,
  media 0, 5, 10, 1); from `0x20` the boot code overlaps the DOS BPB tail, which is why
  `totalSectors32`/`driveNumber`/`volumeId`/label read as code bytes (`totalSectors32` =
  0xF0F0E748 from `48 E7 F0 F0`).
- No FAT12 signature and no ASCII `RICK` in the whole file; FAT/root bytes are scrambled data. A
  TOS mount is not how this disk runs. `boot --floppy …stx --frames 800`: never reaches the desktop,
  pc `$E13CA2`, 30 disk commands, 28 interrupts, 0 dropouts, fdc track 54, exit 2.
- The `.stx` is **not** the target.

## 3. The FAT12 `.st` target (`05a43357dff2f9ab.st`)

- `.st` 80 tracks × 1 side × 9 sectors × 512 B = **368 640 B**; first track 0, last 79.
- BPB: 512, spc 2, reserved 1, fats 2, root 112, total 720, media `F8`, sectors/FAT 5, spt 9,
  heads 1; `bpbAgrees: true`; FAT copies agree; 102 used / 249 free / 0 bad clusters; root: 4 entries
  of 112 declared; no label; 0 diagnostics; 0 flags.
- Boot sector: checksum `$6EB0` (not `$1234`, **not bootable**: TOS mounts and runs `AUTO/RICK.PRG`),
  entropy track 0 = 0.70, track 1 = 0.17, tracks 2..79 = 7.0–7.5 bits.
- Files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B (same bytes, sha256 `ab932481…`), `RICK.DAT`
  99 762 B (`f5d3676b…`), `RUN.S` 463 B.
- Loading phases (report.md §2): `RICK.DAT` loaded at `0x0157D4`; phase 1 DMA `$0106CC` (512 B) is
  TOS's PRG header buffer holding `RICK.DAT[0:0x200]`; phase 3 DMA `$0159D4` (512 B) is
  `RICK.DAT[0x200:0x400]`; phase 5 DMA `$015BD4` (192 sectors) is `RICK.DAT[0x400:]`; the map
  accounts for 193 of `RICK.DAT`'s 195 sectors (the brief's note) — the two missing are the ones
  read to the low buffers/track 0/23 rows (#431's phase table marks them per-PC/track).

## 4. GEMDOS PRG header (the fragment the game revival touches)

28 bytes: magic `601A` (+0), tlen (+2, u32 BE), dlen (+6), blen (+10), slen (+14), reserved (+18),
flags (+22, u32), absflag (+26, u16). Text starts at `base + 28`. Entry = `base + 28`. A relocation
offset is TEXT-relative; relocated longword = `target − text_base` (`text_base = base + 28`); the
stream is a first 4-byte offset then a byte stream: `0` ends, `1` skips 254, other even values add
to the offset and fix the longword at `text_base + offset`. `absflag != 0` means no relocation stream. `RICK.DAT` is `absflag $FFFF`; the unpacked image is
`absflag 0` with the empty stream `00000000`.

## 5. The title's assets (measured on the game body at base `0x00CB04`, S3)

Every address below is a body address (`work/body-015C5A.bin`); CLI `--offset` = address − `0xCB04`.
The CLI's own asset layouts are in the-st-analysis-toolchain -> `references/assets-and-inputs.md`
(screen = planar word-interleaved/contiguous-planes; sprite = five-field masked 16-px groups; tile =
consecutive planar tiles; sndh = container wrap); the shapes here are the title's.

### 5.1 Screens and palettes

- Low-res planar 320×200 (32 000 B) and 320×32 (5 120 B) word-interleaved, 4 planes, 16 colours:
  title screen `0x15BDA..0x1D8DA` (plus 768 zero bytes to `0x1DBDA`, copied by
  `draw_title_logo 0x3FB46` as `0x400`×8 longs = 32 768 B to the hidden page); banners
  `0x32BDA` "CONGRATULATIONS!", `0x33FDA` "HALL OF FAME", `0x353DA` "SELECT LEVEL" (each copied to
  both pages by `blit_strip_to_both_pages 0x367DA`, 0x500 longs).
- Palettes: 16 big-endian words, ST `$0RGB` masked `$0FFF`, at `0x3FA8E` (default), `0x3FAAE`
  (alternate), `0x3FACE` (working target = the same words as `0x3FA8E` at reset). Default words:
  `0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555`; alternate:
  `0000 0222 0444 0555 0000 0222 0333 0111 0333 0111 0222 0333 0222 0333 0444 0555`. Uploaded by
  `video_init 0x3FA2C` → `palette_upload 0x3AF68` (`$FF8240`); faded by `0x3AF80`/`0x3AFEA`;
  `palette_cheat_toggle 0x3FA44` copies `0x3FA8E` or `0x3FAAE` over `0x3FACE` when key scancode
  `0x39` (Space) is seen (`0x3AE18`).
- The cracktro "screen" is **not** here: it is TOS console text from `Cconws(0x015864)` (S1).

### 5.2 The 8×8 tile shape (font and tilesets)

- **32 bytes per tile = 8 rows × 4 plane bytes**: row `y` at `y*4` holds plane 0, 1, 2, 3; bit 7 of
  each byte is the leftmost of the 8 pixels; plane 0 is the colour index LSB.
- Drawn by `draw_glyph 0x3B0CE` / `draw_tile 0x3BA74`: one row's 4 plane bytes go to byte offsets
  `0, 2, 4, 6` of the 8-byte (four-word) 16-pixel group on the screen (row stride `0xA0`), i.e. the
  **high** byte of each plane word (the left 8 pixels); the low bytes (right 8 pixels) are another
  tile — `draw_string_both 0x3B052` steps `x` 4 bytes per glyph (+1 on odd columns).
- Instances: `font_8x8 0xCC0A..0xEC0A` = **256 glyphs** (index `byte<<5`, strings `0xFF`-ended;
  `draw_string_both 0x3B052` both pages, `draw_string_page 0x3B098` one page, `draw_text_at
  0x3B032` maps character (x, y) to `x*4 + y*1280`); `tiles_level_a 0xEC0A..0x10C0A` and
  `tiles_level_b 0x10C0A..0x12C0A` = 256 tiles each (`level_setup 0x3B5AE` picks one into `0x3B1BC`
  by the sub-screen selector word; `draw_tilemap 0x3B978` draws map bytes as `byte<<5` tiles via
  `draw_tile 0x3BA74`).
- Expressible since **#485**: `assets tile … --width 8 --height 8 --planes 4 --count 256 --layout
  plane-byte-rows --offset <body-0xCB04> --palette <16 words> --png <out> --png-roundtrip` (the
  sheet PNG is a grid of up to 16 columns with the `sheet=` rule in its `tEXt` metadata).

### 5.3 Macro tiles and level maps

- `macro_tile_table 0x14BDA..0x15BDA` = 256 × 16 B, index `byte<<4`: each entry is **4 rows × 4
  bytes of 8×8 tile indices** (a 4×4 tile block). `render_map_buffer 0x3BA14` copies an entry's four
  longs into four rows of the `0x3BD6A` buffer at stride `0x20` (8 entries = 32 B per buffer row,
  11 blocks of 4 rows = 44 rows = 1 408 B to `0x3C2EA`).
- Level maps `0x12C0A..0x14BDA` = 8 144 B: **47 sub-screen maps**, each 8 bytes wide (8 macro tiles =
  256 px) × 9..73 rows of macro-tile indices, stacked back to back in sub-screen order (the last
  ends at `0x14BDA`). **A map row is eight 32-px macro tiles, not eight 8-px tiles**: the screen is
  `rows × 32` px tall (9..73 rows → 288..2 336 px, the heights the walkthrough quotes), while the
  camera's `scroll_x` counts 8-px rows (`rows × 4` of them; `render_map_buffer` advances the map by
  `2 × (scroll_x & ~3)` bytes). Reached from the **five** level records at `0x3D10E`
  (20 B each: long mission text, word start x, word start y, word scroll_x, long sub-screen
  record, word text length, long spawn table; four levels plus the `LONDON` epilogue at
  `0x3D15E`, S6 §5.7) → 47 14-byte sub-screen records `0x3920C..0x3949E` (word tileset
  selector, long map ptr, long exit-table ptr, long spawn-list ptr); levels 0..3 hold 9/11/18/9
  sub-screens (the epilogue reuses sub-screen 0); tileset A covers screens 0..19, B screens
  20..46. Collision masks: two 256-byte tables `0x3BB0A`
  (tileset A) / `0x3BC0A` (tileset B) read by `tile_collision_test 0x3E95C` from the buffer bytes;
  bits `0x04` deadly, `0x02` land, `0x20` climbable, `0x80` support, `0x40` sets the on-ground flag on
  a support test, `0xD0` (4+6+7) together set carry = move blocked (`0x01`/`0x08`/`0x10` occur in the
  tables with no named meaning).
- **Exit tables**: 47 `struct Exit` arrays back to back at `0x3949E..0x39920`, each 10-byte row
  until the word `0x00FF` in `side`: u16 `side` (0 left, 1 right), u16 `x` **in 8-px rows** (the
  walkthrough's y = x × 8, bounded by `rows × 4`), u32 `next` (a sub-screen record address, or
  `0xFFFFFFFF` = end of level), u16 `entry_x` (the scroll the destination opens at). 106 rows = 98
  inter-screen edges + 8 ends; the target's table holds the reverse edge. Placement rule
  (`check_level_exit 0x3B60C` rewrites `scroll_x ← scroll_x − (x − entry_x)` before `level_setup`):
  `y(B) = y(A) + x_A − entry_x_A` in 8-px rows, `x(B) = x(A) ± 256` px — from the level's first
  screen this places 0 conflicting edges in levels 0/1/3 and 10 in the castle (screens 21/22/25/26/
  28/30's loops, 27's left and right self-edges and 29's right self-edge among them).

### 5.4 Entity sprite frames and tables

- `entity_sprite_frames 0x1DBDA..0x32BDA` = **256 frames × 336 B**: 32 px wide × 21 rows, 16 B per
  row = **four big-endian 32-bit planes** (plane 0 at +0 .. plane 3 at +12; bit 31 = leftmost
  pixel). No mask field: transparent = all four planes zero; `entity_dispatch_draw 0x3CC1E`
  computes `~(p0|p1|p2|p3)` and blits with a 16-px shift (`ror.l` by `x & 0xF`).
- Animation lists: **49** until-terminated longword lists (`player_anim_idle 0x38782` + 48
  `anim_list_XXXXXX`, 1 276 B) in **two halves**: the five level scripts sit at `0x388CE..0x389AA`
  (220 B: 26 + 36 + 26 + 46 + 86) between `anim_list_388C2` and `anim_list_389AA`, so walking
  `0x38782..0x38C7E` as one range reads a script word (`0x006C0063`) as a frame. Each element is
  either a frame pointer `0x1DBDA + 336 × index` (0..255) or **zero — the null frame** (no sprite
  drawn: `patrol_handler_N` sets `entity->frame = 0`; 18 entries in 16 lists). Over all 49 lists:
  **132 distinct frame values** (131 real frames + the null); the 31 lists named by
  `object_type_defs[].anim_list` hold **84** (83 + the null) — the other 18 lists (the player's and
  the patrol handler's) have no type-record pointer. 75 16-byte type records at `0x39920..0x39DD0`
  (25 empty incl. 1..3 and 74; `+6` long = animation list — 0 for types 0..23 and 74, 31 distinct
  non-zero lists for types 24..73; first long → entity `+0x22`; `+0xA` long = metadata pointer);
  `init_object_from_type 0x3B32E`.
- Spawn records `0x39DD0..0x3AA12` = **523 six-byte slots = 476 records + 47 list terminators** (one
  per screen, a full 6-byte slot `00 FF 00 00 00 00`; the 47 lists tile the array in screen order):
  word `world_x` (an 8-px row band, low three bits zero; `spawn_object 0x3B238` compares
  `world_x & 0xFFF8` with `world_base + scroll_x`), u8 `type` (bit 7 = spawned mark, never set in
  the image; `≥ 0x10` → pool `entity_array[4..8]`, `< 0x10` → `entity_array[9..11]`), u8 `flags`
  (bit 1 = use slot 0 `0x3C2EE`, bit 2 = deadly, the byte is passed straight into entity `+0x46`),
  u8 `pos_x`, u8 `pos_y`. **Position decode** (`init_object_from_type`): `x = pos_x & 0xF8`,
  `y = (world_x + (pos_x & 7)) × 8`; `pos_y & 0xF8` → `rect_x1`, `(pos_y & 7)` → the rect's row
  offset (`rect_y1 = (world_x + (pos_y & 7)) × 8`) and `stun_timer = (pos_y & 7) × 0x19`. The
  committed extraction of all of this is `revivals/rick-dangerous/tools/extract_scenes.py` →
  `levels.json` (schema `the-st/rick-dangerous/levels/1`; its module docstring is the JSON's
  authority, `--check` compares byte-for-byte). The **handler table
  `0x3C6CC` is 74 longwords** (indexed `(type-1)*4` at `0x3CC5E`; types 24–73 → the generic
  object handler `fn_03ed48 0x3ED48`, type 74 → `level_script_step 0x3D442`; no `0xFFFF`
  sentinel — the S2 seed list's 25 are the unique targets, see §5.7).
- Expressible since **#486**: `assets sprite … --width 32 --height 21 --count 256 --layout
  longword-row --offset <body-0xCB04> --png <out> --png-roundtrip` (the frame sheet PNG is a grid
  of up to 16 columns with `sheet=sprites,32,21,256,longword-row` in its `tEXt` metadata).

### 5.5 Sound engine and music tables

- One contiguous `lea(pc+…)`-relative region `0x367FC..0x38782` (8 070 B) = code
  `0x367FC..0x3730C` + data `0x3730C..0x38782`; wraps as SNDH (`assets sndh`, init 190 / exit 0 /
  play 508 = `sound_play 0x368BA` / `psg_reset 0x367FC` / `sound_tick 0x369F8`). The engine is not
  a standalone SNDH player as it stands: `sound_timer_install 0x36BF2` writes the absolute vector
  `0x36C0E` into `$134`, the tempo is MFP Timer A (`sound_timer_isr 0x36C0E`), `sound_play` takes a
  channel-table index in d0 (0..28) and a replay flag in d1. **Player since #487**: `assets sndh
  <driver> --player` wraps it relocatable — 44 absolute-long sites rebased at load by an init shim
  (the `$134` immediate among them), SNDH subtune 0..8 → channel-table booking 0..7/27, play
  `sound_tick 0x1FC`, exit `psg_reset 0`. `sound_tick` runs the mix update (`0x3715A`) before the
  channel step; the mode cell `0x36BEE` is 0 stopped / 1 music / 2 timer effect / `$FF` muted.
- Tables (all big-endian): channel table `0x36AF4` 29 × 8 B (`+0` command 0 music / 1 effect / 2
  timer effect, `+2` param, `+4` long stream ptr; music bookings 0..7 and 27 → songs 0..8; timer
  effects 8/10/19 → streams `0x3FB72`/`0x418DE`/`0x42994`, 7 532/4 278/5 152 B; 17 effect bookings
  into `0x38012`); note periods `0x3730C` 84 words (`0x0EEE`..`0x0020`, index `note+transpose+12`);
  stream-pointer cell `0x373B4`; timer-A PSG table `0x373B8` 3 lanes × 1 024 B (256 four-byte
  select/data commands each at `+0/+0x400/+0x800`, indexed `byte*4`); instruments `0x37FB8` 9 ×
  10 B; effects `0x38012` 20 × 13 B; per-note streams `0x38116..0x3851E` 1 032 B; **song table
  `0x3851E` 9 × 6 B** (three word offsets per song relative to `0x3851E`; `sound_load_track
  0x36D02` indexes `table + d0*6`); song streams `0x38554..0x386EA` 408 B; note-offset table
  `0x386EC` 51 words into `0x38116`; volume envelopes `0x38752` 6 × 8 B.
- Tracker byte dispatch (verified against the readers and a machine capture, #487;
  `sound_step_channel 0x36E18`, `sound_track_command 0x36F2E`):
  - **pattern (song) stream** (`a4+2`, the channel's slice of `0x38554`): `<0x80` note-stream
    selector — the offset word at `0x386EC + selector*2`, read **unbounded**: selectors 51..54
    name envelope row 0's four words `0x03DE..0x03F6` (still inside the 1 032-byte blob), a word
    past 1 032 names no stream; `0x80..0xBF` tick count (low five bits → `a4+0x12`, the phrase
    repeat counter); `0xC0..0xFD` + one byte scratch write (slot `d0 & 7` at `0x36CE9`); `0xFE` +
    signed byte transpose (`a4+0x13`); `0xFF` channel end (`a4+0x16 = 0`).
  - **note stream** (`a4+6`): `<0x80` note byte (period index `note + transpose + 0x0C` into the
    84 words, stored at `a4+0x17`), `0x7E` + hi + lo a raw period, `0x7F` a rest — each followed by
    its **duration byte** (the tick counter `a4+0x15`); `0x80..0x88` instrument — the scratch slot
    `d0 & 7` read as an offset into the 10-byte instrument records at `0x37FB8` (one byte, no
    parameter); `0x89..0xBF` flag nibble (`a4+0x18`, the envelope row: `a4+0x20 = 0xC0 | nibble`);
    `0xC0..0xFD` an effect command — `0xC2` alone, every other skips 3 bytes; `0xFF` phrase end
    (reload flag `a4+0x14 = 0xFF`; the pattern stream is re-read when the repeat counter runs out).
  - `assets sndh decode <driver>` reproduces the decode and the per-tick register writes.

### 5.6 The input storage and the read sites (measured on the live title, S4)

Measured on `179ffb67` with the owner's `05a43357…st` under EmuTOS 1.4 (`analysis/s4-inputs.md`,
ledger `analysis/s4-keys-title.json`, scratch driver `work/s4-injector/`). The live ledger's
reading PCs are the CPU's **prefetch address at the read boundary**, not the instruction address.

- `ikbd_init 0x3AE1A` sends `$12` (mouse off) and `$14` (joystick event reporting) through
  `ikbd_send 0x3AE3A` (`$FFFC00` status bit 1, data `$FFFC02`) and installs vector `$118` →
  `ikbd_isr 0x3AE4E` (`move.l #$0003AE4E,$00000118` at `0x3AE2A`; the ledger's install row carries
  pc `0x03AE36`). `vbl_install 0x3AEDA` installs `$70` → `0x3AEE6` (ledger pc `0x03AEE6`).
- `ikbd_isr 0x3AE4E` reads `$FFFC02` at three sites, with state flags `0x3AED2` (`$FE` seen) /
  `0x3AED4` (`$FF` seen):
  | instruction | ledger `readingPc` | byte | lands at |
  |---|---|---|---|
  | `0x3AE60` `move.b $FFFFFC02,d0` (6 B) | `0x03AE68` | `$FE` → `0x3AED2 = 1`; `$FF` → `0x3AED4 = 1`; any other → scancode | `0x3AE18` (`0x3AE88`) |
  | `0x3AE9A` `move.b $FFFFFC02,$0003AE16` (10 B) | `0x03AEA2` | port-0 stick record | `0x3AE16`, `0x3AED2 = 0` |
  | `0x3AEB6` `move.b $FFFFFC02,$0003AE17` (10 B) | `0x03AEBE` | port-1 stick record | `0x3AE17`, `0x3AED4 = 0` |
  Each read acks MFP ISRB bit 6 (`bclr.b #6,$FFFFFA11`). Record byte = `(stick & 0x0F) | (trigger ?
  0x80 : 0)` (`Controllers.cs`: `Up 0x01`, `Down 0x02`, `Left 0x04`, `Right 0x08`, `Trigger 0x80`,
  `Stick0Header 0xFE`, `Stick1Header 0xFF`). Port 0 reports only while the mouse is off; a record is
  queued on the next column pass and only on a change.
- The ledger on the title (2 380 frames, 48 bytes): `0xE082CA` ×1 (EmuTOS boot `$F1`), `0xE00DC0` ×23
  (EmuTOS `_int_acia 0xE00D14`: the boot bytes and the cracktro's `'t'` make/break `0x14`/`0x94`),
  `0x03AE68` ×16 (scancodes `0x39`/`0xB9`, `0x19`/`0x99`, `0x01`/`0x81` and the `$FE`/`$FF` headers),
  `0x03AEBE` ×8 (port-1 records `80, 00, 80, 00, 80, 00, 08, 00`); run `07-port0` adds `0x03AEA2` ×2.
- **Readers** (`statements.c`, `./verify` equal to the body):
  | site | byte/bit | effect |
  |---|---|---|
  | `player_update_handler 0x3DC32`: read `0x3DC80` | `0x3AE17`: bit 2 (`0x3DCE2`) left, bit 3 (`0x3DCFE`) right; bits 0/1 (`0x3DE40`, `0x3DF0C`, `0x3DF12`) up/down; bit 7 (`0x3DC88` `& 0x81 == 0x81`, `0x3DE46`, `0x3DEFA`) trigger/jump | `0x3C33E` ±2 (x), `0x3C340` (y), `0x3C33C` direction, `0x3DB03` |
  | `level_intro_screen 0x3B4B2`: `0x3B52A` bit 7 confirm, `0x3B53E` bit 0 up, `0x3B560` bit 1 down | `0x3AE17`; bound `*(u16*)0x3B4AE` | confirm writes `0x3B4AC`; the screen is **skipped** while `0x3B4AE == 0` (`0x3B4C0`) and the bits clamp |
  | `level_briefing 0x3D1E0`: `0x3D360` bit 7 | `0x3AE17` | `level_complete` → play |
  | `enter_high_score 0x3ABB8`: read `0x3ACAC` | bit 7 (`0x3ACB2` commit, `0x3AD1E` release wait), bit 2 (`0x3AD30`) left, bit 3 (`0x3AD42`) right, bit 0 (`0x3AD52`) up, bit 1 (`0x3AD64`) down | name grid, character, commit |
  | `game_main 0x3F816`: `0x3F86C`, `0x3F9F0`; `title_screen_loop 0x3FB06`, `0x3FB34` | `0x3AE17` bit 7 | start the game / skip the game-over wait |
  | `game_main`: `0x3F968` `cmpi.b #1,0x3AE18`; `0x3F978` `cmpi.b #0x19`; `0x3F98C` `cmpi.b #0x19` | `0x3AE18` == 0x01 (Esc) / 0x19 (P) | Esc → `0x3F87C` `sound_play(5,1)` → `title_screen_loop`; P → zero `0x3AE18`, wait at `0x3F98C` for the next `0x19`, zero, `wait_vblank`, back to `0x3F8BA` |
  | `palette_cheat_toggle 0x3FA44` `cmpi.b #$39,0x3AE18` | `0x3AE18` == 0x39 | toggle `0x3FA42` (`eori.w #$FF`), copy `0x3FA8E`/`0x3FAAE` → `0x3FACE` |
  | loader `sub_000157F0 0x15804` `cmp.b #$74,d0` (TOS console read, not the game's handler) | `Crawcin` low byte == 0x74 (`'t'`) | `d7 = -1` → the stub patches `0x6606` at `0x3E204`, `0x3E130`, `0x3E3D8` |
- **The measured flow** (frames on the owner's disk under EmuTOS 1.4): `'t'` scancode at 1300 →
  body starts at ~1301–1314 → title loop (176 frames) → attract screen → trigger at 1700 → the
  briefing (`level_briefing`, no level select while `0x3B4AE = 0`) → trigger at 2100 → play
  (`0x3C33A = 1`, `0x3C33E = 8`, `0x3C340 = 0x8B`) → right → x +2 per call → P freezes →
  P resumes → Esc back to the attract screen (measured while standing).
- **Measured limits**: with no input the title sits at pc `e13ca2` (`_stop_until_interrupt`) and the
  body never starts; `boot --floppy --type` reports `type_frame=never`/`type_bytes=0`; the in-tree
  injection instrument is **#490**.

### 5.7 S6 corrections — what the guide's reading of the C settled (above `7ba0288c`)

The guide `/opt/data/the-st-analysis/rick-dangerous/guide/` (11 markdown files + its
self-contained `rick-dangerous-guide.html`, built per `process.md` §4.6; every claim cited;
`work/guide-citations.py` 0 unresolved over 1 659 address tokens / 517 name+address pairs / 83
symbol mentions, over the 11 markdown files) corrects and adds to the earlier sittings' readings:

- **Five level records, not four**: `0x3D0E8`'s level table at `0x3D10E` holds five 20-byte
  records — four levels (L0 text `0x3D4EA`, L1 `0x3D602`, L2 `0x3D710`, L3 `0x3D814`) **plus the
  epilogue at `0x3D15E`** (`LONDON, MUCH MUCH LATER` text `0x3D900`, len `0xCC`, script `0x38954`,
  first sub-screen `0x3920C`), loaded by `level_load 0x3D174` after level 3. `check_level_exit
  0x3B60C` awards `0x00100000` per life before it when the level-select path was not taken.
- **The dispatch table `0x3C6CC` is 74 entries** (see §5.4); entry 74 is the scripted briefing
  entity (`level_script_step 0x3D442`), the four callbacks `0x3DA68`/`0x3DAA2`/`0x3EC20`/`0x3EC32`
  belong to types 22/23/16/17.
- **The three HUD counters** (`score_state` `0x3CF12`): `0x3CF16` bullets (up/fire),
  `0x3CF18` dynamite sticks (down/fire), `0x3CF1A` lives — set to 6 by `score_init 0x3CF44`
  (charges back to 6 by `level_load 0x3D174`), decremented at `player_update_handler 0x3DC32`
  (`0x3E130`, `0x3E204`) and `player_die 0x3E3D0` (`0x3E3D8`) — the three trainer patch sites —
  and drawn as runs of glyphs `0x0A`/`0x0B`/`0x0C` by `highscore_name0/1/2_draw 0x3D04C/0x3D080/
  0x3D0B4` through `draw_padded_name 0x3D0E8`. The S2 "name lengths" wording is retired.
- **Level select needs two flags**: `level_intro_screen 0x3B4B2` returns at `0x3B4C0` unless both
  `0x3B4B0` and `0x3B4AE` are non-zero; the name-entry cheat `POOKY999` (longs `0x504F4F4B` /
  `0x59393939` in the entry field `0x3ABAC`, compared at `0x3AD9C`) sets `0x3B4B0 = 0xFF`.
- **The pending death request `0x3DB1A`**: raised by the hazard handlers (`fn_03ed48 0x3ED48`,
  `sub_0003EC44`, `sub_0003ECEE`, `sub_0003F0E0`) and the fall-off check (`btst 2` of `0x3EBF6`),
  tested first in `player_update_handler` (`0x03DC56`); the P wait loop `0x03F98C` can be entered
  with it pending (S6 frame peeks: `0x3DB1A = 0x00FF` at frame 2241, `0x3DB04 = 0xFF` at 2281
  after the second P, death animation `0x3C33C = 3`, x +3/call); `game_main` `0x03F932` skips the
  Esc test `0x3F968` while `0x3DB04` is set, and the test also requires `0 < x < 0xE8`.
- **The store** (S6): 181 names, `--lint` clean — `level_complete_flag` revised to
  `player_type_word` at `0x3C33A`, `score_state`'s "name lengths" evidence corrected,
  `spawn_records` `0x39DD0` added.

## 6. The rebuild's shapes (S5, measured on `c068f707` + the S5 code `b169eac5`)

- **The FAT12 writer** (`VolumeWriter.ReplaceFile`, `src/TheST.Emulator/Analysis/VolumeWriter.cs`)
  is a **same-size** in-place replace: the file's bytes are written on its own cluster chain
  (`VolumeFile.Chain`) in chain order — a fragmented chain is written where the FAT says, not
  where the platter lies — for exactly the directory entry's declared `Size` bytes. Left
  byte-for-byte as the volume has them: the last partial cluster's tail (bytes past `Size`), the
  boot sector, both FAT copies, the root and subdirectories, every other file's clusters. A size
  change, a missing path and a directory path are refused by name; the plan (offsets and counts)
  is validated before any byte moves, so a refusal leaves the image unmodified. The volume's
  `LogicalImage` is the same backing array the reader was opened over; re-open the volume over it
  to read the result back. `Volume.ClusterOffset(cluster)` is the reader's own offset formula
  (public since S5): `(dataStartSector + (cluster - 2) * sectorsPerCluster) * bytesPerSector`.
- **The `.st` encoder** (`StWriter.Encode(ReadOnlySpan<byte> logical)` / `Write(logical, path)`,
  `src/TheST.Emulator/Media/StWriter.cs`) is `StReader`'s inverse: a `.st` has no header, no
  geometry, no gaps — the logical sector dump verbatim (track-major, side-minor, 512-byte
  sectors). It validates the length against the reader's own geometry table
  (`DiskImageLoader.LookupSize`): 368 640 B = 80 × 1 × 9 × 512; 368 639 B is refused by name. The
  boot sector is copied as data, never "fixed" (checksum `$6EB0` here).
- **`analysis-cli rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]`**
  (`Analysis/Rebuild.cs`): compiles the project (`Compiler.Compile`), resolves its volume target(s)
  — by default every entry whose 8.3 `Name` equals the project's source name from its
  `project.json` (`prg.name` / `rom.name`, case-insensitive, any directory; `RICK.PRG` matches
  `RICK.PRG` and `AUTO/RICK.PRG`), or exactly one entry from `--path` — replaces it, reads every
  touched and untouched file back through a fresh volume, encodes with `StWriter` and reports the
  rebuilt image's sha256 beside the original's. One JSON object, stable key order, no host paths;
  `ok:true` when it ran, `equal` when the bytes and the image equal the originals; exit 1 on
  `equal:false`; `ok:false` (exit 1) on a refusal before `--write` touches anything. `--write`
  is the image destination; `--out` stays the CLI payload. Writes `.st` only and same-size only
  (recorded limits; `.msa`/`.stx` encoding stays in `MsaWriter`/`StxWriter`).
- **The witness** (owner's `05a43357…f580`): `rebuild work/rickdat-project --write step1.st`, then
  `rebuild project --image step1.st --write step2.st` → both `equal:true`, the written `.st` is
  368 640 B and sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`; `RUN.S`
  (463 B, `74e632a2…`) preserved at both steps. Rebuilt image `probe --frames 1400`: pc `e13ca2`,
  12 410 921 instructions; `boot --floppy --frames 1300`: machine counters identical to the
  original, `frames_to_desktop=never`, exit 2.
