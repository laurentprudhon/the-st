# #563 — level scene data for the book: the closing state

> **Executed and landed 2026-12-27** in `the-st-software`: **`463743b`** (the extractor, the JSON
> and the README row; base `d8bcdbf`, the #569 merge on #561's `6e76ec6`) and **`c2f3b8c`** (one
> docstring line). Record: `docs/handoffs/the-st-563-after-level-scenes.md`. Ticket **#563**
> (map #549) closed on that landing. This file is rewritten as the closing state for the
> consumers #564, #566, #567 and #568. Host `7aecd6e9d21c`.

## The tree now (the-st-software `c2f3b8c`)

| what | reading |
|---|---|
| the data | `revivals/rick-dangerous/tools/levels.json` — 236 153 B, 11 860 lines, sha256 `6e65d07a…7047`, schema `the-st/rick-dangerous/levels/1`; **47 screens**, **106 exit rows = 98 inter-screen + 8 ends**, **476 spawn records in 523 slots** (+47 terminators), the two 256-byte collision-mask tables with the selector rule and bit meanings, **49 animation lists / 132 frame values** (31 / 84 referenced by object types), **5 level records**, **3 palettes** |
| the script | `revivals/rick-dangerous/tools/extract_scenes.py` — 711 lines, plain Python 3, stdlib only; input the body project directory (default `project/body`, its `manifest.original.image` hex + `loadBase`) or a bare image + `--base`; `--check` re-extracts to a temp file and compares byte-for-byte; the JSON shape is documented in its docstring |
| the README row | `revivals/rick-dangerous/README.md`, a `tools/` row naming the input sha256 `e4afba32…6ae6b` and base `0x00CB04` (placed in `tools/`, beside what it generates, outside `guide/`) |
| the input | image sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`, 226 120 B, base `0x00CB04`; body `compile --verify` `equal: true` |
| the assertions in the script | the counts above; per-level screens 9/11/18/9 (starts 0/9/20/38, the epilogue record at screen 0); `x` and `entry_x` on every exit row; the stitch placement **0/0/10/0** conflicts (the castle's 10, self-edges at screens 27 left/right and 29 right among them); the per-screen census equals `guide/03-walkthrough.md`'s bullet lines (height px, ways out, objects) |

**What a consumer can rely on** (all in the JSON, no re-derivation owed):

- `screens[].rows` and `height_px` (**rows × 32**: one map row is eight 32-px macro tiles);
  `map` (body address) and `map_offset` (offset within `level_maps` at `0x12C0A`); `tileset`
  `"A"`/`"B"` and `tileset_selector`; `exits` and `spawns` counts.
- `exits[].side` `"left"`/`"right"`; `x` in 8-px rows and `y_px = x × 8`; `next` a screen index or
  `"end"`; `entry_x` (the scroll the destination opens at). The placement rule is
  `y(B) = y(A) + x_A − entry_x_A` in 8-px rows, `x(B) = x(A) ± 256` px — **the placement itself is
  not in the JSON** (#564 places the screens).
- `spawns[].name` uses chapter 3's census words (guard, dynamite refill, bullet refill,
  500-point item, bonus token, bonus collect, `object N`); `x_px = pos_x & 0xF8`,
  `y_px = (world_x + (pos_x & 7)) × 8`, `rect_x_px = pos_y & 0xF8`,
  `rect_y_px = (world_x + (pos_y & 7)) × 8`, `stun_timer = (pos_y & 7) × 0x19`.
- `animations[].frames[].index` is the index into `entity_sprite_frames[256]`; a zero longword is
  the **null frame** (`address "0x0"`, `index: null`) — 18 entries in 16 lists, counted in the
  132 / 84; `referenced_by_object_types` lists the type indices of the 31 lists an object type
  names (the other 18 lists — the player's and the patrol handler's own — are empty).
- `collision.tables[].masks` is 256 bytes of hex; the selector is `tileset == 0 → A`,
  non-zero → `B`; `bits` names 0x04 deadly, 0x02 land, 0x20 climbable, 0x80 support, 0x40
  on-ground, 0xD0 blocked; `0x01`, `0x08`, `0x10` occur in the tables and are unnamed.
- `palettes.default` (`0x3FA8E`), `alternate` (`0x3FAAE`) and `working` (`0x3FACE`,
  `palette_default`, the palette the game runs with) — 16 words each.

## Residue that is not #563's

| piece | owner | state |
|---|---|---|
| stitched level maps: alignment, boundaries, labels, entry/exit markers (a generic `guide` verb reading `levels.json`) | **#564** | open, takeable — its blocker (the scene data) is on `main` at `c2f3b8c` |
| interactive maps in the book | **#566** | open, blocked by #565 (the builder) and #564 |
| map overlays: enemies/items, collision masks with checkboxes | **#567** | open, blocked by #565 / #564 |
| animations as GIFs | **#568** | open, blocked by #565; skip the null frame |
| the guide builder: `analysis-cli guide build` / `guide check`, HTML rebuild, `banned-tokens.txt` | **#565** | open, assigned (`laurentprudhon`), brief `the-st-565-guide-builder.md` |
| the book standalone | **#569** | closed in `the-st-software` `d8bcdbf`; record `the-st-569-after-book-standalone.md` |
| chapter rewrites #572–#575, audio players at each mention (#562) | #572–#575, #562 | open; #562 blocked by #565 |

## Next ticket

**#565** — the guide builder (brief `the-st-565-guide-builder.md`, already claimed by the owner);
**#564** — the stitched maps, takeable in parallel: the data it reads is on `the-st-software`
`main` at `c2f3b8c` (`revivals/rick-dangerous/tools/levels.json`) and its placement rule and
0/0/10/0 conflicts are in this file above.
