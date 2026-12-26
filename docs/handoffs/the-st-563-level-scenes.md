# #563 — level scene data for the book: screens, exits, spawns, collision masks, animation lists

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 block was run end to end. Ticket **#563** (map #549), open, unassigned — one
> sitting: one committed extraction script and the JSON it writes, beside the guide in
> `the-st-software`. It unblocks #564 (stitched maps), #566 (interactive maps), #567 (overlays),
> #568 (animations). The other frontier doors are #550, #551, #561, #565, #569.
>
> This ticket does not draw anything and does not edit the book text: it is the data every later
> map/overlay/GIF ticket reads.

## Next ticket

**#563** — the level scene data. Independent of every other door except that its two repositories
differ: the script and JSON land in `laurentprudhon/the-st-software`, the readings use the `the-st`
build (already measured below).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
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
ls "$G"/img/map_*.png | wc -l                                                  # 47
```

Expected on `445e52e8` (2026-12-26): the body verifies `equal: true` over 226 120 image bytes, the
work copy's sha is `e4afba32…6ae6b`, and the guide carries 47 per-screen map PNGs.

## 1. What the tree hands you (taken on `445e52e8`)

| fact | value |
|---|---|
| the image | `/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin` — 226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`, body base **`0x00CB04`** (file offset = address − `0xCB04`); the image itself is not committed (the catalogue's `revivals/` section carries the guide's derived assets by recorded exception) |
| the structures | `level_defs` `0x3D10E` — 5 records of 20 B (4 missions + the epilogue pointing at screen 0); `level_sub_screens` `0x3920C` — **47** records of 14 B: `+0` tile-set selector word, `+2` map pointer, `+6` exit-table pointer, `+0x0A` spawn-list pointer; `level_maps` `0x12C0A..0x14BDA`; `macro_tile_table` `0x14BDA` (256 × 16 B: 4×4 tile indices); `tiles_level_a` `0xEC0A` / `tiles_level_b` `0x10C0A` (256 × 32 B, 8×8 row-interleaved plane bytes) |
| the exit entry | 10 bytes: `+0` side (0 left, 1 right), `+2` row in 8-px units, `+4` long next sub-screen pointer or `0xFFFFFFFF` (end of level), `+8` entry scroll word — sentinel-terminated by the word `0xFF` |
| the spawn record | 6 bytes at the spawn list: word, type byte at `+2` (mask `& 0x7F`), flags byte at `+3`, word; list terminated by `u16 ∈ {0xFF, 0xFFFF}`. `spawn_records` `0x39DD0..0x3AA12` = **523** records |
| the collision masks | `tile_collision_masks` `0x3BB0A` (tileset A) and `tile_collision_masks_b` `0x3BC0A` (tileset B), 256 B each; declared together as the 3 320-byte blob `tile_collision_masks @ 0x3BB0A` |
| the animations | `entity_anim_lists` `0x38782..0x38C7E` (1 276 B): longword frame pointers into `entity_sprite_frames`, terminated `0xFFFFFFFF`; **40 referenced list starts, 118 distinct frames** (S3's measurement); `entity_sprite_frames` `0x1DBDA..0x32BDA` = 256 frames × 336 B (32×21 px, 4 longword planes per row, no mask) |
| the palettes | `palettes` `0x3FA8E` (default; working copy `0x3FACE` identical at reset) and alternate `0x3FAAE`; hex words `0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555` |
| measured counts to assert | 47 screens; **98 exit edges** (levels 9/11/18/9 screens); per-level edge count and the walkthrough's per-screen object census; 40 animation lists / 118 frames; 523 spawn records |
| the scratch parser already exists | `/opt/data/cache/scratch-guide/make_walkthrough.py` parses the sub-screen / exit / spawn records and writes `03-walkthrough.md` — reuse its parsing (including `screen height = (next_map − map) // 8` rows, last screen ends at `0x14BDA`, `sindex(ptr) = (ptr − 0x3920C) // 14`) and its census naming: types 4–15 guards, 16 dynamite refill, 17 bullet refill, 18–21 500-point item, 22 bonus token, 23 bonus collect, else `object N` |
| the book's own map figures | `guide/img/map_00.png` … `map_46.png` (256 px wide, rendered with the tileset and palette), `maps_contact.png` alias; the guide's chapter 8 and the walkthrough tables are derived from the same records |
| the stitching rule (for C2, carried here as data) | for an edge A→B, the destination's entry scroll (`+8`) aligns B's map: `y(B) = y(A) + (exit row − entry scroll) × 8`, `x(B) = x(A) ± 256`. Measured on this image: levels 1, 2, 4 have **0** conflicting edges; the castle has 10 (loops and screen 27's self-exits) — so the JSON must carry both the row and the entry scroll |

## 2. The asks, in order

### A1 — the script

`revivals/rick-dangerous/tools/extract_scenes.py` (plain Python 3, stdlib only), committed in
`the-st-software`, writing `revivals/rick-dangerous/tools/levels.json` (or `guide/tools/…` — pick
one directory under the revival and say which in the README). Input: the body image path and base
as arguments, never hard-coded host paths inside the JSON. It writes:

- `screens[]`: index, map file offset, rows, height px, tile set selector (A/B), exits and spawns summary;
- `exits[]`: screen, side, row (and px), next screen index or `"end"`, entry scroll; the reverse edge
  is a separate row of the target screen;
- `spawns[]`: screen, type, type name, x, y, flags (word + bytes as the record holds them);
- `collision`: the two 256-byte mask tables as hex, and the bit meanings (bit 2 deadly, bit 1 land,
  bit 5 climbable, bit 7 support, bits 4+6+7 = blocked/carry — as the book states and `tile_collision_test` implements);
- `animations[]`: list start address, frame addresses, frame index (into the 256 frames), terminated list;
- `level_defs[]`: the five 20-byte records' decoded fields; `palettes`: default and alternate words.

### A2 — the assertions inside the script

Counts asserted in the script (not in a comment): 47 screens, 98 edges, 523 spawn records, 40 lists /
118 frames, the per-level screen counts 9/11/18/9; the exit row and entry scroll are in the JSON; the
per-screen spawn census equals the walkthrough's census (parse the walkthrough's own bullet lines or
compare with the scratch script's output).

### A3 — the witness

- Run the script once; the JSON validates (counts above); commit the script, the JSON and a short
  README line naming the input sha256 and the base.
- Cross-check three screens' exits and spawn counts by eye against `guide/03-walkthrough.md` and
  chapter 8 (write the three in the after-record).
- Optional but cheap: a `--check` mode that re-extracts into a temp file and compares byte-for-byte
  with the committed JSON.

## 3. The bar to reproduce

- Body project `compile --verify` → `equal: true` (226 120 bytes); work copy sha256 `e4afba32…6ae6b`;
  `guide/img/map_*.png` = 47 (all on `445e52e8`, 2026-12-26).
- This ticket changes only `the-st-software` (plus no `the-st` source at all): the-st `git diff` stays
  empty; `the-st-software` diffs are the script, the JSON and the README line.
- The guide's HTML is not rebuilt here (its byte count/sha stay as they are; #565's builder replaces
  the scratch one).

## 4. Traps

1. **The image lives outside any repo** (`/opt/data/the-st-analysis/rick-dangerous/work/`); the JSON
   is committed in `the-st-software` and must be reproducible from the script + that image (name the
   input sha256 in the README line, not a host path in the JSON).
2. **The-st-software's hourly `SNAPSHOT` commit runs `git add -A` on the shared clone** — editing
   `/opt/data/the-st-software` in place can land your half-written files inside a SNAPSHOT commit.
   Work in the worktree `/opt/data/the-st-wt/563-level-scenes-software`; push `HEAD:main`, rebase if
   a SNAPSHOT landed.
3. **The exit terminator is a word `0xFF`, the spawn terminator a word in `{0xFF, 0xFFFF}`, the
   animation-list terminator a longword `0xFFFFFFFF`** — three different sentinels, each read as the
   record's own width. A byte read for the exit terminator truncates the table.
4. **A spawn type is `u8(e + 2) & 0x7F`** (the high bit is a flag) and the flags byte is at `+3`,
   not the high bit of the type; the 6-byte record's trailing word is its initial x/y pair — keep
   both words and the bytes so #567 can place a marker at the initial position exactly.
5. **The last screen's height comes from the end of the maps region `0x14BDA`**, not from the next
   sub-screen record (there is none); the epilogue's 5th level record points at screen 0 — keep it in
   `level_defs` and do not count it as a level with screens.
6. **`tile_collision_masks` is declared as one 3 320-byte blob at `0x3BB0A`** in the project; the two
   256-byte tables sit at `0x3BB0A` and `0x3BC0A`, then `tilemap_buffer`. Read the two tables at
   those offsets, not the whole blob.
7. **The pixel format matters for overlays** (C5): a screen map row is 8 macro tiles = 32 tiles =
   256 px; a macro tile is 4×4 8×8 tiles; a tile is 8 px. Give the JSON `rows` and tile/macro
   indices (or the derived pixel rects) so the renderer never re-derives the geometry.
8. **Do not edit the book's markdown or the HTML in this ticket** — #569 rewords the chapters, #565
   rebuilds the HTML; a data-only commit keeps the merges trivial.

## 5. Reading list

- Ticket **#563**; map **#549** Notes; the consumers #564, #566, #567, #568.
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` (the asset map: addresses, sizes, layouts, counts).
- `/opt/data/cache/scratch-guide/make_walkthrough.py` (the parsing and census conventions).
- `revivals/rick-dangerous/guide/08-the-levels.md` and `03-walkthrough.md`.
- `revivals/rick-dangerous/project/body/decl/declarations.c` (the placed tables and the blobs) and the store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (the 53 data names).
