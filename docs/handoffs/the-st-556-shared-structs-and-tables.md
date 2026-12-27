# #556 — the Rick Dangerous shared structures and tables declared (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**: the body's records are typed and placed in
> `the-st-software` (`b38a32e`); the compiler slice and its check landed in `the-st` as
> `bd858ccb`, merged as **`8ded6d2e`** (PR #601, the merge of `origin/main` `2158e5d8` into the
> docs tip `d4a2ca57`). Base `c8d74a19`. The record is
> `docs/handoffs/the-st-556-after-shared-structs-and-tables.md`; the next pass's brief is
> `docs/handoffs/the-st-557-naming-pass-n1.md`. Numbers below were re-taken on `b38a32e`.

## Next ticket

**#557 — naming pass N1 (boot, screens, input, sound)**, brief
`the-st-557-naming-pass-n1.md`. #556 unblocked the four passes N1–N4 (#557–#560, merged N1 → N4
in fixed order); **#595** (register-alias locals in the v2 emitter) is the parallel compiler
slice; **#597** keeps the owner's suffix ruling open.

## 1. What the tree hands you

Four RD projects `./verify` equal (`body` 226 120 B, `unpacked` 227 246 + 4, `rickdat` 99 730 + 4,
`rickprg` 162 + 8). The body (`decl/declarations.c` 486 lines, 284 placed declarations, 19 struct
types, 3 enums; `src/statements.c` 4 563 statements, 132 functions):

- **types**: `Exit` 10, `SubScreen` 14, `LevelDef` 20, `LevelScriptEntry` 10, `SpawnRecord` 6,
  `ObjectTypeDef` 16, `HighScoreEntry` 30, `Entity` 76, `SoundChannel` 8, `SoundTimer` 2,
  `SoundInstrument` 10, `SoundEffect` 13, `PsgChannel` 34, `SoundSong` 6, `VolumeEnvelope` 8,
  `Tile` 32, `MacroTile` 16, `SpriteRow` 16, `SpriteFrame` 336; enums `ExitSide`, `Tileset`,
  `SoundCommand`.
- **placed**: `struct Entity entity_array[until 0xFFFFw]` @ 0x3C2EE (990 B; the pools are slots
  4..12 of the same array, so no separate pool declarations — the coverage check forbids the
  overlap), 47 `exits_N[until 0x00FFw]` @ 0x3949E.. (1 154 B), `level_defs[5]`,
  `level_sub_screens[47]`, `spawn_records[523]`, `object_type_defs[75]`, `highscore_table[8]`,
  `u32 entity_handler_table[74]` @ 0x3C6CC, `sound_channel_table[29]` @ 0x36AF4 +
  `sound_timer_table[6]` @ 0x36BDC, `psg_channel_0/1/2`, `sound_instruments[9]`, `sound_effects[20]`,
  `sound_song_table[9]`, `sound_volume_envelopes[6]`, `u16 sound_note_periods[84]`,
  `u16 sound_note_offsets[51]`, 49 `anim_list_*[until 0xFFFFFFFFl]` (`player_anim_idle` at
  0x38782) + `d_00038C7E[1422]` residue, 5 `level_script_N_steps[2,3,2,4,8]` + 2 start words +
  terminator word (220 B @ 0x388CE..0x389AA), `struct Tile font_8x8/tiles_level_a/tiles_level_b`,
  `struct MacroTile macro_tile_table`, `struct SpriteFrame entity_sprite_frames`,
  `u16 palettes[32]`, `u16 palette_default[16]`. `tile_collision_masks` stays `u8[256]` (the read
  site is `*(u8*)(mask_ptr + tile_index)`).
- **statements**: `entity_array[i].field` everywhere; typed pointer locals in 50 functions
  (`struct Entity* entity @ a0;`, `struct PsgChannel* ch0 @ a1;`, `u16* page @ a1;`);
  `check_level_exit` re-declares `a0` as `struct Exit* exit` at its `a0 = sub->exits;` line.
  Register-offset cast sites 497 → 115: 52 in the untyped sound voice block (0x37026..0x37075),
  48 in `draw_glyph`/`draw_tile` (screen column offsets), 4 the high-score bubble's negative
  strides, 4 the byte accesses into `y`'s high byte (`*(u8*)(a0 + 7)` in `sub_0003F0E0`), 3 map
  buffer strides, 2 PSG timer lanes, 2 single pointer offsets.
- **store**: `05a43357dff2f9ab.json`, **381 names**, sha256 `183eb332…`, lint clean (181 of #555
  unchanged + 200: 137 `field` rows with scope/offset, 47 `exits_N`, `sound_timer_table`, 15
  `level_script_*` rows).
- **the compiler**: `ResolveIndexedOperand` (a struct array element is a field base),
  `ResolveAddress` taking `RMember`/`RArrow`/`RIndex`; design §5.5.14 **Landed (#556)**.

## 2. Residue that is not this ticket's

- The **sound voice state** (mixer byte 0x37026 + 3 × 26-byte voices at 0x37028/0x37042/0x3705C):
  no type yet, N1's (its 52 offsets are the evidence).
- The sound engine state words 0x36BE8..0x36BF1, `d_00036C82`, the instrument-index table at
  0x36CE9 (the store's `d_00036CEA[24]` starts one byte late), `d_0003725A`, `d_0003727C`,
  `d_000373B4`: N1.
- The score block 0x3CF12.., save block 0x3DBA4.., level-select words 0x3B4AC/AE/B0, briefing
  strings 0x3D3A4.., player-state bytes 0x3DAFE..0x3DB02: N1/N4.
- The 100 `d_` declarations and the 39 unnamed functions: N1–N4 (the list is in #557's brief).
- `Entity`'s placeholder fields (`field_08`, `field_0a`, `field_2c/2e/30`, `field_3a`, `field_47..4a`):
  the pass that reads one renames it (`rename --scope Entity`).
- The four `*(u8*)(a0 + 7)` sites (bits 8..10 of `y`): v2 has no spelling for the byte view of a
  word field's high byte — a notation question, not a ticket.
- The store's `player_type_word` evidence is two bytes off (slot 1 starts at 0x3C33A): a row edit
  in a naming pass.

## 3. The bar as it stands (on `b38a32e` / `bd858ccb`, re-taken)

- four RD projects `./verify` equal; store 381 names `183eb332…` lint clean;
- `check-reversec` 138 ok (one new row: the struct-base / member-address forms),
  `check-lowering-table` 17 ok, `check-citations` 15 ok, `check-emutos-reversible` 18 ok,
  `check-emutos-step` 18 ok, `check-layers.sh` PASS; `src/TheST.Machine` diff empty.
- `scripts/validate.sh` was not run (analysis-only: `Lowerer.cs`, the harness check and the
  project files; the machine untouched).

## 4. Traps (the ones that were real — see the record)

1. `p->field` at offset 0 lowers to `(An)`; an original `0(a0)` instruction is
   `*(u16*)(p + 0)` — rewriting it to the field name shortens the statement by 2 bytes and shows
   up as a coverage gap at the end of the function.
2. Nested struct fields (`a.b.c`) are refused by the inner field's width check: flat fields, or
   `u16* p @ aN;` indexed `p[0..2]`.
3. `retype --struct` refuses a region crossing several declarations — merge the covering view
   first and prove with `./verify`.
4. An enum row anchored at its enum-typed field's address collides with the field row in the
   store's lint (`Tileset`/`tileset` collide case-insensitively): enumerators go in the field
   row's evidence.
5. The store's 181-name row at 0x3C2EE is `entity_array`; the C uses that name (the design's
   `entities` is the same array).
