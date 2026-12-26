# #556 — after: the Rick Dangerous shared structures and tables declared

**Verdict: met.** The body's shared records are packed `struct` types with named fields placed
over the measured extents, the statements read the fields through them, and the store carries the
field rows: `./verify` is `equal: true` on **all four** projects (body 226 120 B image, `unpacked`
227 246 + 4, `rickdat` 99 730 + 4, `rickprg` 162 + 8; only the body changed), the store's
analysis document is **381 names** (the 181 of #555 unchanged, 200 added), `--lint` clean, and the
gates are green (`check-reversec` 138 ok — one new row for the compiler slice —,
`check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step`
18, `check-layers.sh` PASS). `src/TheST.Machine` is untouched; `scripts/validate.sh` was not run
(analysis-only).

Host `7aecd6e9d21c`, 2026-12-26. Base `c8d74a19` (#555's closing docs tip); worktree
`/opt/data/the-st-wt/556-shared-structs-and-tables`, branch `556-shared-structs-and-tables`.
**Landed as `8ded6d2e`** (PR #601): the merge of `origin/main` `2158e5d8` (docs-only: #600's
brief) into the docs tip `d4a2ca57`; the merged tree is `bd944be2`'s, every gate row above
re-taken on it.

## What landed

**19 struct types, 3 enums** (`body/decl/declarations.c`, 246 → 486 lines, 237 → 284 placed
declarations), every field named from its read/write sites:

| type | bytes | placed as |
|---|---:|---|
| `Exit` | 10 | 47 `struct Exit exits_N[until 0x00FFw]` at 0x3949E..0x39920 (106 records + 47 terminator words = 1 154 B; `exits_N` is the table `level_sub_screens[N]` +0x06 points at) |
| `SubScreen` | 14 | `struct SubScreen level_sub_screens[47]` @ 0x3920C (658 B) |
| `LevelDef` | 20 | `struct LevelDef level_defs[5]` @ 0x3D10E (100 B) |
| `LevelScriptEntry` | 10 | 5 `level_script_N_steps[2,3,2,4,8]` + the two start words + the terminator word (220 B at 0x388CE..0x389AA, the `level_defs[i].script` blocks) |
| `SpawnRecord` | 6 | `struct SpawnRecord spawn_records[523]` @ 0x39DD0 (3 138 B = the 47 spawn lists, 4..20 records each including the `00 FF 00 00 00 00` terminator record, ending exactly at 0x3AA12; sub-screen N points at list N) |
| `ObjectTypeDef` | 16 | `struct ObjectTypeDef object_type_defs[75]` @ 0x39920 (1 200 B) |
| `HighScoreEntry` | 30 | `struct HighScoreEntry highscore_table[8]` @ 0x3AA12 (240 B) |
| `Entity` | 76 | `struct Entity entity_array[until 0xFFFFw]` @ 0x3C2EE (13 × 76 + 2 = 990 B → 0x3C6CC) |
| `SoundChannel` | 8 | `struct SoundChannel sound_channel_table[29]` @ 0x36AF4 (232 B) |
| `SoundTimer` | 2 | `struct SoundTimer sound_timer_table[6]` @ 0x36BDC (12 B, the MFP timer pairs) |
| `SoundInstrument` | 10 | `struct SoundInstrument sound_instruments[9]` @ 0x37FB8 |
| `SoundEffect` | 13 | `struct SoundEffect sound_effects[20]` @ 0x38012 |
| `PsgChannel` | 34 | `struct PsgChannel psg_channel_0/1/2` @ 0x36C84 / 0x36CA6 / 0x36CC8 |
| `SoundSong` | 6 | `struct SoundSong sound_song_table[9]` @ 0x3851E (`u16 channel_offset[3]`) |
| `VolumeEnvelope` | 8 | `struct VolumeEnvelope sound_volume_envelopes[6]` @ 0x38752 (`u8 row[8]`) |
| `Tile` | 32 | `struct Tile font_8x8[256]`, `tiles_level_a[256]`, `tiles_level_b[256]` (8 rows of 4 plane bytes) |
| `MacroTile` | 16 | `struct MacroTile macro_tile_table[256]` (4 rows of 4 tile indices) |
| `SpriteRow` / `SpriteFrame` | 16 / 336 | `struct SpriteFrame entity_sprite_frames[256]` (21 `SpriteRow`s) |

Plus the typed scalars the brief listed with evidence: `u32 entity_handler_table[74]`, `u16
sound_note_periods[84]`, `u16 sound_note_offsets[51]`, `u16 palettes[32]`, `u16 palette_default[16]`,
and the **49 animation frame lists** `[until 0xFFFFFFFFl]` at 0x38782..0x38C7E (`player_anim_idle`
then `anim_list_<addr>`) with `d_00038C7E[1422]` the residue after them.

Three **enums** replace prose value lists: `ExitSide` (`EXIT_RIGHT`/`EXIT_LEFT`), `Tileset`
(`TILESET_A`/`TILESET_B`), `SoundCommand` (`MUSIC`/`EFFECT`/`TIMER_EFFECT`); the statements name
their values (`booking->command == EFFECT` lowers to `cmpi.w #$0001,(a0)`).

**The statements (A2).** The 369 references to the entity region's 63 `d_` pieces become
`entity_array[i].field`; the register-relative casts in 50 functions become field names through
typed pointer locals (`struct Entity* entity @ a0;`, `struct PsgChannel* ch0 @ a1;`, …), and the
`lea`/`pea` operands become `lea(entity_array, a0)` / `lea(entity_array + 0x4C, a0)`. Census of
`*(T*)(aN + 0xNN)` sites: **497 → 115**. The 115 left:

| sites | what they are |
|---:|---|
| 52 | the sound voice state block (0x37026..0x37075: `a6 + 0x18`, `a6 + 4`, …) — the brief leaves the sound engine state to N1–N4; it has no struct type yet |
| 48 | `draw_glyph` ×24 and `draw_tile` ×24: screen column offsets `a1 + 2/4/6` (the destination page pointer, not a struct) |
| 4 | `enter_high_score`: the bubble shift's negative strides (`*(u32*)(a2 - 0x1E)`), outside any struct |
| 4 | `sub_0003F0E0`: `*(u8*)(a0 + 7)` — see the findings |
| 3 | `render_map_buffer`: macro-tile rows `a1 + 0x20/0x40/0x60` in the map buffer |
| 2 | `sound_timer_isr`: the three 1 024-byte PSG lanes `a1 + 0x400/0x800` |
| 1 | `draw_padded_name`: the name buffer `a0 + 4` |
| 1 | `fn_03ed48`: the `anim_list` pointer `a1 + 4` |

**The compiler slice** (the ticket's own, with its check). The v2 rules §5.5.8/§5.5.12 were not
implemented for a structure larger than a scalar — two paths refused them, both graded now:

1. `ResolveStructBaseOperand` sent an `RIndex` base through `ResolveMemoryAccess`, which demands a
   1/2/4-byte element: `entity_array[1].x` failed with *"element type 'struct Entity' is 76
   bytes"*. The index operand moved into `ResolveIndexedOperand` and the struct base takes it.
2. `ResolveAddress` accepted no member or element expression: `*(u8*)p->page0_flags` (a byte view
   of a word field) and `lea(entity_array[1].type, a0)` failed with *"not an address expression"*.

The other two facts the declarations had to obey: offset 0 of a pointer field is `(An)`
(`p->type`), so an original `tst.w 0(a0)` stays `*(u16*)(p + 0)` — the cast keeps the d16
displacement; and a struct field of struct type is refused by the width check on the inner field
(`a.b.c`, i.e. a `PageSpan` sub-record), so the page draw block is six flat words and a function
holding such a block in a register declares `u16* page @ a1;` and indexes `page[0..2]`.

## Commits by slice

1. **`the-st-software` `b38a32e`** `revivals: Rick Dangerous body's shared structures and tables
   declared (#556)` — `body/decl/declarations.c`, `body/src/statements.c`, and that repo's
   `revivals/rick-dangerous/README.md` (the types, the 381-name store bullet). Pushed to `main`,
   rebased over the hourly SNAPSHOT commit.
2. **`the-st` `bd858ccb`** `reversec: a placed struct array element and a field are address
   expressions (#556)` — `Lowerer.cs` (two paths) and `CheckReverseC.cs` (one new row, 137 → 138).
3. the docs commit that adds this record, the design note and #557's brief.

## The witnesses

| witness | before (#555) | after (#556) |
|---|---|---|
| `body ./verify` | equal, 226 120 B | equal, 226 120 B |
| `unpacked` / `rickdat` / `rickprg` `./verify` | equal | equal, unchanged (diff empty) |
| declarations.c | 246 lines, 237 placed, 0 structs | 486 lines, 284 placed, 19 structs, 3 enums |
| statements.c | 4 563 statements, 132 functions, 497 register-offset casts | 4 563 statements, 132 functions, 115 |
| store names / sha256 | 181 / `65772436…` | 381 / `183eb332…`, lint clean; the 181 rows byte-identical |
| `check-reversec` | 137 ok | 138 ok (the new struct-base row) |
| `check-lowering-table` / `check-citations` | 17 / 15 | 17 / 15 |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |

The ticket's sharpest proof is the census with `./verify` as the oracle: every one of the 497
sites was rewritten and the image rebuilt byte-for-byte; a single wrong field offset, width or
stride would have moved a word and failed `equal`. The store rows are the second: 137 `field` rows
with `scope` = the struct and `offset` = the byte offset, 381 accepted, 0 flagged.

## What the session found beside the ticket

- **The store's evidence for the player slot is two bytes off**: the `player_type_word` row reads
  "slot 1 of the entity array 0x3C2EE, record at 0x3C338; type word at 0x3C33A" — slot 1 starts at
  0x3C33A (0x3C2EE + 0x4C), the type word IS slot 1's first word; 0x3C338 is offset 0x4A of slot
  0. Not edited (the 181 rows stay as they are); fixed in the C (`entity_array[1].type`) and worth
  a row edit in a naming pass.
- **The level script blocks are a sixth record type** (not in the brief's A1): the 220-byte block
  at 0x388CE inside `entity_anim_lists` is the five `level_defs[i].script` blocks — a 4-byte
  header (the scripted entity's start x and y, copied to 0x3C682/0x3C684) then 10-byte
  `LevelScriptEntry` steps (`duration, dx, dy, u32* anim_list`) terminated by a zero word; the
  anim-list pointers all hit list starts. Typed and placed.
- **The instrument-index table starts at 0x36CE9**, one byte inside `psg_channel_2`'s 0x22-byte
  stride (the struct's last byte, `pad_21`): the store's `d_00036CEA[24]` piece starts one byte
  later and ends one byte past the table's last entry — left as it is, recorded in `pad_21`'s
  comment.
- **`tile_collision_masks` is `u8[256]`, not `u16[128]`** (the brief's parenthetical): the read
  site is `*(u8*)(tile_mask_ptr + tile_index)` — one mask byte per tile index.
- **Four byte accesses into `y`'s high byte** (`sub_0003F0E0` `*(u8*)(a0 + 7)`, an
  and-or-set of bits 8..10 of `y`): v2 has no spelling for the byte view of a word field's high
  byte — `*(u8*)entity->y` is the low byte. They stay literal offsets, the only ones left at a
  named field; a candidate notation question for the owner, not filed as a ticket (the field's name
  is not what blocks them).
- The `Entity` page draw state (`+0x16..+0x21`) is two 6-byte blocks `{flags, rows, offset}` written
  through a register (`lea(entity_array + 0x16, a1)` / `+ 0x1C`): flat words in the struct, `u16*
  page @ a1` in `entity_update_all` / `entity_dispatch_draw`.
- The sound **voice** state (0x37026 mixer byte + 3 × 26-byte voices at 0x37028/0x37042/0x3705C) is
  not in this ticket's tables and has no type yet; the 52 remaining voice offsets are its evidence.

## The traps that turned out to be real

1. **`retype` is not the route for a merged region**: the entity array was 63 separate pieces
   (`d_0003C...`, `player_type_word`), and `retype --struct` refuses a region crossing several
   declarations — the declarations file was rewritten in one pass (as the brief allows), and
   `./verify` was the oracle after it. `exits_N` would have been 47 `retype` calls over one
   covering view; the same script emitted them all.
2. **Offset 0 has two encodings**: the emitter writes `*(u16*)(a0 + 0)` exactly where the original
   instruction is `0(a0)` (4 bytes) and `*(u16*)a0` where it is `(a0)` (2 bytes). `p->field` at
   offset 0 always lowers to `(An)`; rewriting `+ 0` to the field name shortened the statement by
   2 bytes and the compiler reported a coverage gap at the end of the function (`spawn_object`
   0x3B326) — the rule is `*(u16*)(p + 0)`, and only that site keeps the cast.
3. **The brief's traps reproduced**: the stale shared clone's EmuTOS artifact (restored with `git
   checkout --`), the stale `.show.json` breaking `session --store --lint` (linted a copy).
4. **`entity_array` vs `entities`**: the store's 181-name row at 0x3C2EE is `entity_array`; naming
   the declaration `entities` (the design's worked spelling) would have given one object two names
   (and a duplicate row would be flagged) — the C uses `entity_array` and the design note says so.
5. **Enums in the store**: an enum row anchored at the enum-typed field's address collides with
   the field row (the same place, and `Tileset`/`tileset` collide case-insensitively) — the
   enumerators live in the field row's evidence (`[EXIT_RIGHT = 0, EXIT_LEFT = 1]`) instead.

## The bar as it now stands

On this branch: four RD projects `./verify` equal; `check-reversec` 138 ok, `check-lowering-table`
17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh`
PASS; `src/TheST.Machine` diff empty; store 381 names `183eb332…` lint clean.

## Next

**#557 — Naming pass N1 (boot, screens, input, sound)**, brief `the-st-557-naming-pass-n1.md`. The
four naming passes are unblocked: the structs they name against exist (`entity_array[i].field`,
`sound_channel_table[i].command` …), the pointer locals are in place, and the residue a pass may
not touch is listed above (the voice block, the four `y` byte accesses, the high-score bubble).
