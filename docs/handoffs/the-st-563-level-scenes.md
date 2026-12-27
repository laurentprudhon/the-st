# #563 — level scene data for the book: screens, exits, spawns, collision masks, animation lists

> **Brief written 2026-12-26 on `origin/main` `445e52e8`; re-taken and rewritten 2026-12-27 on
> `origin/main` `291cc929`** (host `7aecd6e9d21c`), from worktrees whose §0 readings were run end to
> end; the numbers below are that run's. Ticket **#563** (map #549), open, unassigned — one
> sitting: one committed extraction script and the JSON it writes, beside the guide in
> `the-st-software`. It unblocks #564 (stitched maps), #566 (interactive maps), #567 (overlays),
> #568 (animations). The other frontier doors are **#565** (the guide builder) and **#569** (the
> standalone book); the compiler residue is #612/#616/#620 and #623.
>
> This ticket does not draw anything and does not edit the book text: it is the data every later
> map/overlay/GIF ticket reads.
>
> **Since the filing (2026-12-26 → 2026-12-27):** the four Rick Dangerous projects moved to **v2**
> (#555), the body got its **shared structs** (#556: `struct Exit`, `SubScreen`, `SpawnRecord`,
> `LevelDef`, `ObjectTypeDef`, `SpriteFrame`, `Tile`, `MacroTile`) and the four **naming passes**
> (#557–#560) — so every table below is named and typed; the animation lists are **49 placed
> `u32 …[until 0xFFFFFFFFl]` arrays** (`player_anim_idle` at `0x38782` + 48 `anim_list_XXXXXX`),
> and the collision masks are **two 256-byte arrays**, no longer one 3 320-byte blob; **#561**
> landed (29 sound clips, `guide/audio/catalogue.json`, `guide/audio/render.py`); the guide is 17
> files, **2 560** lines; `check-assets` is **113** (was 111).
>
> **Corrections to the filing-day numbers (re-measured on `291cc929`):** the exit tables hold
> **106 rows = 98 inter-screen edges + 8 rows that end the level** (`next = 0xFFFFFFFF`); the
> `spawn_records[523]` array is **523 six-byte slots = 476 records + 47 list terminators**
> (`00 FF 00 00 00 00`, one per screen); the animation lists are **49 starts / 132 distinct
> frames** over all of them, **31 starts / 84 frames** referenced by `object_type_defs[].anim_list`;
> the stitch conflicts are 0/0/10/0 with the castle's self-edges at screens **27 and 29**.

## Next ticket

**#563** — the level scene data. Independent of every other door except that its two repositories
differ: the script and JSON land in `laurentprudhon/the-st-software`, the readings use the `the-st`
build (measured below).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-563; mkdir -p "$TMPDIR"
# the-st: build + worktree (only for verification; no source edit is owed here)
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 563-level-scenes /opt/data/the-st-wt/563-level-scenes origin/main
cd /opt/data/the-st-wt/563-level-scenes && dotnet build TheST.sln -c Release -v q -nologo
# the-st-software: the worktree you actually commit in (never the shared clone — SNAPSHOT sweeps it)
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 563-level-scenes \
    /opt/data/the-st-wt/563-level-scenes-software origin/main
cd /opt/data/the-st-wt/563-level-scenes-software
CLI=/opt/data/the-st-wt/563-level-scenes/tools/analysis-cli/bin/Release/net11.0/analysis-cli
G=$PWD/revivals/rick-dangerous/guide
BIN=/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin
$CLI compile --verify revivals/rick-dangerous/project/body | head -c 140      # {"ok":true,…"equal":true,"segments":[{"segment":"image","equal":true,"originalBytes":226120,
sha256sum "$BIN"                                                               # e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b
ls "$G"/img/map_*.png | wc -l                                                  # 51 (47 screen maps + 4 map_spot_*)
```

Expected on `291cc929` (2026-12-27, measured): the body verifies `equal: true` over 226 120 image
bytes, the work copy's sha is `e4afba32…6ae6b`, and `guide/img/` carries 51 `map_*.png`
(`map_00..46.png` — the 47 screen maps — plus `map_spot_00/09/20/38.png`); 65 files in `img/`
altogether.

**`TMPDIR` must exist before the first `dotnet` call** (the 563 filing's block lacked it): without
it MSBuild dies with `MSB4014`/`MSB4223` — "a node of the required type InProc could not be
created" — and the failure outlives the directory: `dotnet build-server shutdown` then re-run.

## 1. What the tree hands you (taken on `291cc929`)

| fact | value |
|---|---|
| the image | `/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin` — 226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`, body base **`0x00CB04`** (file offset = address − `0xCB04`); the project carries the same image as hex in `manifest.original.image` (`project.json`, kind `rom`, `loadBase` 51972, `imageLength` 226120), so the extractor can read the project directory and never a host path |
| the structures (named, v2) | `struct LevelDef level_defs[5] @ 0x3D10E` (20 B: `mission_text` +0, `player_x` +4, `player_y` +6, `scroll_x` +8, `sub_screen` +0xA, `banner_first` +0xE, `script` +0x10); `struct SubScreen level_sub_screens[47] @ 0x3920C` (14 B: `tileset` +0, `map` +2, `exits` +6, `objects` +0xA); `u8 level_maps[8144] @ 0x12C0A` (..`0x14BDA`); `struct MacroTile macro_tile_table[256] @ 0x14BDA` (16 B); `struct Tile tiles_level_a[256] @ 0xEC0A`, `tiles_level_b[256] @ 0x10C0A` (32 B, 8×8 row-interleaved plane bytes); `struct SpriteFrame entity_sprite_frames[256] @ 0x1DBDA` (336 B, ..`0x32BDA`); `struct ObjectTypeDef object_type_defs[75] @ 0x39920` (16 B: `type_word` +0 — the touch sound id — `width` +2, `height` +4, `anim_list` +6, `handler_arg` +0xA, `rect_w` +0xE, `rect_h` +0xF) |
| the exit entry | `struct Exit` 10 bytes: `ExitSide side` +0 (`EXIT_LEFT` 0, `EXIT_RIGHT` 1, **`0x00FF` ends the table**), `u16 x` +2, `SubScreen* next` +4 (**`0xFFFFFFFF` = level complete**), `u16 entry_x` +8. The tables are 47 separate `struct Exit exits_N[until 0x00FFw]` arrays (`0x3949E..`), one per screen (2–4 rows each) |
| the exit rule (from `check_level_exit` 0x3B60C / 0x3B6FE) | trigger: `player_row = (entity_array[1].y >> 3) + scroll_x`, a row matches when the side equals the player's edge and `player_row − exit.x ∈ 0..2`. Transition: `scroll_x ← scroll_x − (exit.x − exit.entry_x)` and the destination's `level_setup` starts at that scroll — i.e. **the destination opens at scroll = `entry_x`**. So for an edge A→B, in 8-px rows: `y(B) = y(A) + x_A − entry_x_A`, `x(B) = x(A) ± 256` (side 1 right, 0 left). `scroll_x` is in rows, not pixels |
| the spawn record | `struct SpawnRecord` 6 bytes: `u16 world_x` +0 (**the word `0x00FF` ends the list**), `u8 type` +2 (bit 7 = already spawned; `≥ 0x10` → `spawn_pool_a` `entity_array[4..8]`, `< 0x10` → `spawn_pool_b` `entity_array[9..11]`), `u8 flags` +3 (bit 1 = the player slot, bit 2 = the entity's deadly flag), `u8 pos_x` +4 (bits 7..3 the bucket, bits 2..0 added), `u8 pos_y` +5 (bits 7..3 << 3 into y, bits 2..0 × `0x19` kept in `stun_timer` +0x4A). `struct SpawnRecord spawn_records[523] @ 0x39DD0` (..`0x3AA12`) = **476 records + 47 terminator slots** (`00 FF 00 00 00 00`) |
| the collision masks | `u8 tile_collision_masks[256] @ 0x3BB0A` (tileset A) and `u8 tile_collision_masks_b[256] @ 0x3BC0A` (tileset B) — **two arrays since #556**, no blob; `tile_mask_ptr @ 0x3B1C0` picks one from the screen's tileset selector (`level_setup`), `tilemap_buffer @ 0x3BD6A`. The bits `tile_collision_test` (0x3E95C) ORs: bit 2 `0x04` deadly, bit 1 `0x02` land, bit 5 `0x20` climbable, bit 7 `0x80` support; **bits 4+6+7 (`0xD0`) together return carry = move blocked**; bit 6 of the merged mask sets the on-ground flag on a support test (guide chapter 8, "Tiles that block, tiles that kill") |
| the animations | 49 placed lists `0x38782..0x38C7E` (1 276 B): `u32 player_anim_idle[until 0xFFFFFFFFl] @ 0x38782` + 48 `u32 anim_list_XXXXXX[until 0xFFFFFFFFl]`; each is longword frame pointers into `entity_sprite_frames`, ended `0xFFFFFFFF`. **49 starts, 132 distinct frames** over all of them; **31 starts, 84 frames** referenced by `object_type_defs[].anim_list` (+6). Then `u8 motion_scripts[1422] @ 0x38C7E` (..`0x3920C`) is the script block, not animation |
| the palettes | `u16 palettes[32] @ 0x3FA8E`: the 16 default words at `0x3FA8E` (`0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555`) and the 16 alternate words at `0x3FAAE` (`0000 0222 0444 0555 0000 0222 0333 0111 0333 0111 0222 0333 0222 0333 0444 0555`); the working copy at `0x3FACE` is the palette the game runs with |
| measured counts to assert | 47 screens; **106 exit rows = 98 inter-screen + 8 ends**; per-level screens 9/11/18/9 (level 0 → screen 0, level 1 → 9, level 2 → 20, level 3 → 38, the epilogue level 4 → screen 0 again); **523 spawn slots = 476 records + 47 terminators**; **49 anim lists / 132 frames** (31 / 84 referenced by object types); stitch conflicts **0/0/10/0** (castle: 10, the self-edges at screens 27 (left and right) and 29) |
| the guide's own maps and prose | `guide/img/`: 65 files — `map_00..46.png` (the 47 per-screen maps, 256 px wide, rendered with the tileset and palette), `map_spot_00/09/20/38.png` (4 spot figures), `maps_contact.png`, banners, tilesets, frames, `objects_types.png`, `font_sheet.png`, `title.png`, `hud_icons.png`; `guide/08-the-levels.md` (§ the records, the exit rule, the collision masks) and `guide/03-walkthrough.md` (the per-screen object census) are derived from the same records |
| no scratch parser left to borrow | the S6 `make_walkthrough.py` is **gone from the host** (only `/opt/data/the-st-analysis/rick-dangerous/work/guide-citations.py` survives in the analysis workspace): the parsing conventions to follow are the named structs above, the guide's chapter 8, and `check_level_exit` / `spawn_visible_objects` / `init_object_from_type` in `src/statements.c`. The census naming of chapter 3: types 4–15 guards, 16 dynamite refill, 17 bullet refill, 18–21 500-point item, 22 bonus token, 23 bonus collect, 24–73 `object N` |
| the precedent for per-title tooling | `guide/audio/render.py` (#561): plain Python 3, stdlib only, committed beside what it generates, run with `ANALYSIS_CLI=<cli> python3 render.py`, writing its output next to itself and naming the input's sha256 |

## 2. The asks, in order

### A1 — the script

`revivals/rick-dangerous/tools/extract_scenes.py` (plain Python 3, stdlib only), committed in
`the-st-software`, writing `revivals/rick-dangerous/tools/levels.json` (pick that directory — the
`guide/audio/` precedent is "beside what it generates"; say which in the README). Input: the body
project directory (its `manifest.original.image` hex + `loadBase`) or a bare image file plus
`--base`, never a hard-coded host path inside the JSON. It writes:

- `screens[]`: index, map offset, `rows` and height px (`(next_map − map) // 8`; the last screen
  ends at `0x14BDA`), tileset (`A`/`B` from the selector), exit and spawn counts;
- `exits[]`: screen, side, `x` (and `x * 8` px), next screen index or `"end"`, `entry_x`; the
  reverse edge is a separate row of the target screen;
- `spawns[]`: screen, `world_x`, `type`, the type's name, `pos_x`/`pos_y` and their decoded pixel
  offsets, `flags` (both the word and the bytes);
- `collision`: the two 256-byte mask tables as hex, `tile_mask_ptr`'s selector rule, and the bit
  meanings above;
- `animations[]`: list start address and name (`player_anim_idle`, `anim_list_XXXXXX`), frame
  addresses, the frame index into the 256 `entity_sprite_frames`, whether an object type
  references it;
- `level_defs[]`: the five 20-byte records' decoded fields (mission text pointer, player_x/y,
  scroll_x, first sub-screen index, banner_first, script pointer); `palettes`: default and
  alternate 16 words.

### A2 — the assertions inside the script

Counts asserted in the script (not in a comment): 47 screens; 106 exit rows = 98 inter-screen + 8
ends; 523 spawn slots = 476 records + 47 terminators; 49 animation lists / 132 frames (31 / 84
from object types); the per-level screen counts 9/11/18/9; the stitch placement 0/0/10/0 conflicts
(with the castle's 10 named); `x` and `entry_x` on every exit row; the per-screen spawn census
equals the walkthrough's census (parse `03-walkthrough.md`'s own bullet lines).

### A3 — the witness

- Run the script once; the JSON validates (counts above); commit the script, the JSON and a short
  README line naming the input sha256 and the base.
- Cross-check three screens' exits and spawn counts by eye against `guide/03-walkthrough.md` and
  chapter 8 (write the three in the after-record).
- `--check` mode: re-extract into a temp file and compare byte-for-byte with the committed JSON.

## 3. The bar to reproduce

- On `291cc929` (2026-12-27): body `compile --verify` → `equal: true` (226 120 bytes); work copy
  sha256 `e4afba32…6ae6b`; `guide/img/map_*.png` = 51 (47 screen maps + 4 `map_spot_*`); the guide
  17 markdown files, 2 560 lines; `check-assets` 113.
- This ticket changes only `the-st-software` (and no `the-st` source): the-st `git diff` stays
  empty; the-st-software diffs are the script, the JSON and the README line.
- The guide's HTML is not rebuilt here (its byte count/sha stay as they are: 2 602 212 B, sha256
  `63d6e250…`; #565's builder replaces the scratch one).

## 4. Traps

1. **The image is not committed** — it lives at `/opt/data/the-st-analysis/rick-dangerous/work/`
   and in the body project's `manifest.original.image`; the JSON is committed in `the-st-software`
   and must be reproducible from the script plus one of those (name the input sha256 in the README
   line, never a host path in the JSON).
2. **`the-st-software`'s hourly `SNAPSHOT` commit runs `git add -A` on the shared clone** — edit in
   the worktree `/opt/data/the-st-wt/563-level-scenes-software`; push `HEAD:main`, rebase if a
   SNAPSHOT landed.
3. **Three sentinels, three widths**: the exit terminator is the word `0x00FF` (in `side`), the
   spawn terminator the word `0x00FF` (in `world_x`), the animation-list terminator the longword
   `0xFFFFFFFF`. Read each at its own width.
4. **The spawn list terminator is a 6-byte slot of its own** (`00 FF 00 00 00 00`): the array's
   523 slots hold 476 records + 47 terminators, one per screen. Walking from each screen's
   `objects` pointer and stopping at `0x00FF` yields 476 records; asserting 523 records against the
   walk fails. Count slots, records and terminators apart. `type` is `u8 & 0x7F` (bit 7 = already
   spawned) and `flags` is at `+3`; the trailing two bytes are `pos_x`/`pos_y` (their low bits are
   the sub-tile offsets: `pos_x & 7` px added, `pos_y & 7` × `0x19` kept in `stun_timer`).
5. **The last screen's height comes from the end of the maps region `0x14BDA`** (there is no next
   sub-screen record). The epilogue's 5th level record points at screen 0 — keep it in `level_defs`
   and do not count it as a level with screens.
6. **The two mask tables are separate 256-byte arrays now** (`tile_collision_masks` `0x3BB0A`,
   `tile_collision_masks_b` `0x3BC0A`); the old 3 320-byte blob is gone. Read those two, and note
   `tilemap_buffer` sits at `0x3BD6A` after them.
7. **`scroll_x` is in 8-px rows**, not pixels: `check_level_exit` compares it with `y >> 3` and
   the transition rewrites it as `scroll_x − (exit.x − exit.entry_x)`. The stitching rule is
   therefore `y(B) = y(A) + x_A − entry_x_A` in rows (`× 8` for pixels); carry `x` and `entry_x` in
   the JSON and let #564 place the screens.
8. **The pixel format matters for overlays** (C5): a screen map row is 8 macro tiles = 32 tiles =
   256 px; a macro tile is 4×4 8×8 tiles; a tile is 8 px. Give the JSON `rows` and the tile/macro
   indices (or the derived pixel rects) so the renderer never re-derives the geometry.
9. **Do not edit the book's markdown or the HTML in this ticket** — #569 rewords the chapters,
   #565 rebuilds the HTML; a data-only commit keeps the merges trivial.
10. **`TMPDIR` must exist before any `dotnet` call in this host** (§0) — the MSBuild node dies with
    `MSB4014`/`MSB4223` and the failure persists until `dotnet build-server shutdown`.

## 5. Reading list

- Ticket **#563**; map **#549** Notes; the consumers #564, #566, #567, #568.
- `revivals/rick-dangerous/project/body/decl/declarations.c` — `struct Exit`, `SubScreen`,
  `SpawnRecord`, `LevelDef`, `ObjectTypeDef` and the placed tables; `src/statements.c` —
  `check_level_exit`, `level_setup`, `tile_collision_test`, `init_object_from_type`,
  `spawn_visible_objects`, `tilemap_buffer`.
- `revivals/rick-dangerous/guide/08-the-levels.md` (the records, the masks, the exit rule) and
  `03-walkthrough.md` (the per-screen object census).
- `guide/audio/render.py` — the shape a committed per-title tool takes.
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` (the S3 asset map: addresses,
  sizes, layouts, counts — its 47 maps and 523 spawn figure are the slots).
- `revivals/rick-dangerous/project/body/project.json` — the manifest (image hex, loadBase 51972).
