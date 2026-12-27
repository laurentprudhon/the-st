# #557 — after: naming pass N1 (boot, screens, input, sound)

**Verdict: met.** The N1 function set of the Rick Dangerous `body` project is named: **39 unnamed
functions** and **86 `d_` declarations** carry evidence-backed names, the untyped voice state is
`struct PsgVoice` over the three voices, the store holds **540 names** (the 381 of #556 plus 159
net), `--lint` clean, and `./verify` is `equal: true` on **all four** projects (body 226 120 B
image; `unpacked` 227 246 + 4, `rickdat` 99 730 + 4, `rickprg` 162 + 8; only the body changed).
The gates are unmoved (`check-reversec` 138 ok, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS) and
`src/TheST.Machine` is untouched; `scripts/validate.sh` was not run (analysis-only).

Host `7aecd6e9d21c`, 2026-12-27. Base: `the-st` `38134c4a` (#602's closing docs tip; the worktree
was cut from `cf2bf547` and fast-forwarded to `38134c4a` after #602 landed — the §0 readings and
the five harness checks were re-taken on it), `the-st-software` `b38a32e` → rebased over the
SNAPSHOT `5a24e78`. Worktrees `/opt/data/the-st-wt/557-naming-pass-n1` and
`/opt/data/the-st-wt/557-naming-pass-n1-software`, branch `557-naming-pass-n1` in both.
**Landed as `7cfb6515`** (PR #607): the merge of `c3179c7b` (this record and #558's brief) into
`38134c4a`; the merged tree is the branch's, every gate row above re-taken on `38134c4a` with the
body at `ca16534`. **Corrected at `ca16534`**: the third code commit (`db1c857`, the two channel
reads by element) broke the body's round trip one byte low at 0x00036DD6 and was reverted — see
the trap below and the re-taken rows.

## What landed

### The 39 functions (A2.3)

| old | new | body fact (short) |
|---|---|---|
| `sub_00036F78` | `sound_channel_envelope` | channel volume-envelope row + arpeggio → voice period (`a6+4`) |
| `sub_00037222` | `sound_voice_tick` | per-voice tick: mute bits, duration, vibrato, `jmp(a0)` into the volume routine |
| `run_0003727A` | `sound_volume_return` | the shared bare `rts` at 0x3727A (attack/decay/sustain/release and the gate tail) |
| `run_000372BA` | `sound_voice_mute` | clears volume, ORs `mute_mask` into the mixer, `bclr #7` flags; its gate tail |
| `sub_000372D4` | `sound_voice_vibrato` | vibrato delay/reload, `period_offset += period_step`, sign flip |
| `fn_03e646` | `projectile_update` | type 2: entity_array[2] ±8 px a frame, obstacle test, deactivate |
| `fn_03e694` | `dynamite_update` | type 3: the 17-frame fuse list, then the blast box and the death request |
| `sub_0003E7DC` | `shot_box_test` | the horizontal-shot point against entity `a0` |
| `sub_0003E7FC` | `projectile_box_test` | the projectile point against entity `a0`, latches the shot |
| `sub_0003E838` | `entity_box_test` | carry = flag `d0w` ∧ point `(d1w, d2w)` inside the entity's box |
| `sub_0003E87E` | `blast_box_test` | the blast box ±(0x1F, 0x1C) against entity `a0` |
| `sub_0003E8E8` | `projectile_obstacle_test` | tile mask bit 0x40 or slot 0's box |
| `fn_03ebf8` / `fn_03ec0c` | `dynamite_pickup_handler` / `bullets_pickup_handler` | types 16 / 17, callback through `sub_0003EC44` |
| `fn_03ec20` / `fn_03ec32` | `refill_dynamite` / `refill_bullets` | 6 sticks / 6 bullets + the row's dirty flag |
| `sub_0003EC44` | `pickup_handler` | the shot/up-shot/blast latches, the player callback, the 0x3882A frames |
| `fn_03ecce` / `fn_03ecd6` / `fn_03ecde` / `fn_03ece6` | `item_handler_0..3` | types 18..21: frame phase 0/1/3/2 into `item_update` |
| `sub_0003ECEE` | `item_update` | the 500-point item: 0x212FA + d0·0x150, +500 points, 12-frame rise |
| `fn_03ed48` | `generic_object_handler` | types 24..73: flags 7/6/5/4/2/3 hit tests, the 6-byte motion script |
| `fn_03ef88` … `fn_03f0ce` | `patrol_handler_0..11` | four families × three phases: frame, then `patrol_update` |
| `sub_0003F0E0` | `patrol_update` | the patrol brain: hit tests, `patrol_hit`, the walk, the death request |
| `sub_0003F468` | `patrol_hit` | dying = 0xFF, velocity 0xFD00, +50 points, sound 0x13 |
| `sub_0003F49C` | `entity_overlap_test` | slot 0 or any live spawn-pool entity overlaps |
| `sub_0003F62C` | `entity_tile_test` | the generic entity tile test (mask in 0x3F814, flags out 0x3F815) |

### `struct PsgVoice` and the sound engine (A2.1)

`struct PsgVoice` (26 B) is placed at `voice_0/1/2` @ 0x37028 / 0x37042 / 0x3705C beside
`sound_mixer` @ 0x37026; its 16 field rows carry the offsets' body facts. `PsgChannel` is 33 B
(0x21) — its `pad_21` row became the gap byte `pad_36CA5`, `pad_36CC7` the second gap at the 0x22
stride; `sound_instrument_table[24]` is at **0x36CE9** (the store's `d_00036CEA[24]` piece was one
byte late, as #556's record said) with `pad_36D01`. The sound state words named:
`sound_timer_stream` 0x36BE8, `sound_tacr` 0x36BEC, `sound_tadr` 0x36BED, `sound_engine_mode` 0x36BEE,
`sound_voice_toggle` 0x36BEF, `sound_replay_flag` 0x36BF0, `sound_booking` 0x36BF1,
`sound_channels_active` 0x36C82, `sound_timer_psg_cell` 0x373B4, and the four volume routines the
voice's `volume_routine` cell jumps to: `sound_volume_attack` 0x3725A, `sound_volume_decay` 0x3727C,
`sound_volume_sustain` 0x372A0, `sound_volume_release` 0x372B0.

**The brief's reading of 0x3725A/0x3727C as "envelope table pointers" was superseded by the body
fact**: `sound_apply_channel` stores one of those addresses in `voice->volume_routine` (a6+0x10)
and `sound_voice_tick` does `jmp(a0)`; they are code (attack → decay → sustain → release), which
is why they are named as routines.

### The 86 `d_` declarations (A2.2)

| group | names |
|---|---|
| sound | the eight state bytes above, `sound_mixer`, `pad_37027`, `sound_timer_psg_cell`, `sound_volume_*`, `pad_36CA5`, `pad_36CC7`, `pad_36D01`, `sound_effect_stream_1` 0x418DE / `sound_effect_stream_2` 0x42994 |
| score block 0x3CF12.. | `score_bcd_hi/mid/lo`, `score_bcd_end`, `bullets_left`, `dynamite_left`, `score_digits[6]`, `score_digits_term`, `highscore_name{0,1,2}_term`, `pad_3CF17/19/1B/3D/3F/41/43`; `Entity.field_2c/2e` → `script_index` / `entry_frames` |
| level select | `selected_level` 0x3B4AC, `level_unlock_count` 0x3B4AE, `level_select_flag` 0x3B4B0 |
| briefing | `briefing_char`, `briefing_char_term`, `briefing_title[6]`, `briefing_title_term`, `pad_3D3AD`, `briefing_frame_top_row`/`bottom_row`, `briefing_frame_top_glyph`/`bottom_glyph` |
| player state | `player_airborne`, `player_on_ladder`, `player_walking`, `player_upshot_latch`, `player_collision_allow`, `player_moving`, `blast_exploded`, `player_shot_latch`, `shot_active`/`shot_x`/`shot_y`, `upshot_x`/`upshot_y`, `blast_active`/`blast_x`/`blast_y`, `death_requested`, `saved_x/y/facing/scroll_x/on_ground/walking`, `player_tile_flags`, `entity_collision_allow`/`flags`, `bonus_timer_divider`, `bonus_timer_step_bcd` |
| RNG / ikbd | `rng_state_0`, `rng_state_1`, `ikbd_port0_pending`, `ikbd_port1_pending`, `pad_3AE19/3AED3/3AED5/3AF21/3B1B5/3C2EB/3DB05` |
| screens | `name_entry_cursor`, `name_entry_blank`, `pad_3AB4F`, `name_entry_row_0..4`, `name_entry_field_0/1/2`, `pad_3ABB6`, `game_over_game`, `game_over_over`, `end_screen_flag`, `unused_data_3BD0A`, `dead_clear_drawn_flags`, `scroll_strip_step`, `image_tail_pad` |

`dead_clear_drawn_flags` @ 0x3C7F4 is the one code fragment no call, branch or table reaches
(`bclr #0,22(a0); bclr #0,28(a0); rts` between the handler table and `entities_clear`), kept as a
view with that sentence as its evidence. `unused_data_3BD0A` (96 zero bytes) is kept for the same
reason: the partition is exact and no statement reads it.

### The statements and the store

- 52 register offsets of the sound engine (`a6 + 0x18`, `a6 + 4`, …) read `voice->…` / `patch->…`
  fields; `struct PsgVoice* voice @ a6;` is declared in the six sound functions that hold one.
- Named literals replaced the `lea` addresses in the N1 set: `name_entry_bg_gfx`, `attract_bg_gfx`,
  `level_intro_bg_gfx`, `title_logo_gfx`, `name_entry_prompt`, `name_entry_row_0`,
  `name_entry_alphabet`, `name_entry_blank`, `name_entry_cursor`, `highscore_table[7]`,
  `highscore_table[0].score_high`, `highscore_name0/1/2`, the five briefing strings,
  `palette_default`, `palettes[16]`, `game_over_over`, `sound_instrument_table`,
  `sound_instruments`, `sound_song_table`, `sound_timer_table`, `sound_effects`, `sound_mixer`,
  `voice_0/1/2`, `psg_channel_1/2`, `sound_note_offsets`, `sound_note_streams`,
  `sound_volume_attack`, `sound_volume_envelopes`, `psg_channel_0`; `vector_install_l` takes
  `sound_timer_isr`, `ikbd_isr`, `vbl_isr` by name; `flip_screen` reads `screen_base + 1/+ 2`.
- **Parameters and locals (A2.5).** Before the pass the N1 set had **0 parameters** and 13 local
  lines in 9 functions; now **18 functions carry a parameter list (37 inputs)** and 19 carry typed
  locals (37 lines): `blit_strip_to_both_pages(src @ a0)`, `draw_text_at(x @ d0, y @ d1, text @
  a0)`, `draw_string_both(offset @ d0, text @ a0)`, `draw_string_page(text @ a0, page @ a1)`,
  `draw_highscore_row(cursor_col @ d2, cursor_row @ d3, entry_pos @ d7)`, `draw_padded_name(text @
  a0, offset @ d0, count @ d1, glyph @ d2)`, `ikbd_send(command @ d0)`, `palette_upload(palette @
  a0)`, `clear_screen_page(page @ a0)`, `sound_play(booking_id @ d0, replay @ d1)`,
  `sound_load_track(song @ d0)`, `sound_apply_channel(voice @ a6, patch @ a5, duration @ d6,
  period @ d7)`, `sound_step_channel(voice, channel)`, `sound_channel_envelope(voice, channel)`,
  `sound_track_command(channel @ a4, inout cursor @ a0)`, `sound_voice_tick(voice, mixer)`,
  `sound_voice_mute(voice, mixer)`, `sound_voice_vibrato(voice, patch)`; the locals added are
  `strip_words`, `blocks`, `ticks`, `word_count`, `page`/`page0`/`page1`, `st_palette`, `font`,
  `glyph`, `code`, `saved_page`, `acia_status`, `ikbd_byte`, `logo`, `mixer`. 38 N1 functions keep
  raw registers — scratch and argument setup (`d0 = 0x13w; bsr_w(sound_play)`), `moveq`-encoded
  loads, or no register at all (`vbl_install`, `psg_reset`, `score_init`).
- **Store**: 381 → **540** names, sha256 `183eb332…` → `0de5cb98…`, lint clean; 133 `function`
  rows, 152 `field` rows (16 new for `PsgVoice`), 96 `variable`, 53 `data`, 53 `array`, 48
  `table`, 3 `trap`, 1 `struct`, 1 `label`.

## Commits by slice

1. **`the-st-software` `18c610a`** `revivals: Rick Dangerous body named — boot, screens, input,
   sound (#557)` — the CLI renames (118 `rename --store`, 7 without `--store` for the rows that
   collide: see findings), the 15 `retype` splits, `struct PsgVoice`, the voice-block statements,
   `briefing_title[6]`, `score_digits[6]`.
2. **`the-st-software` `56ec7fb`** `revivals: Rick Dangerous body's N1 functions carry parameter
   and local names (#557)` — the signatures, the locals and the `strip_words` / `blocks` / `ticks`
   assignments.
3. **`the-st-software` `db1c857`** `revivals: sound_update_channels reads channels[1] and
   channels[2] by element (#557)` — **reverted by `ca16534`** (`the two channel reads stay byte
   casts — PsgChannel is 33 B at a 0x22 stride`): the element form folds by `sizeof(PsgChannel)` =
   33 while the records sit at a 0x22 stride, so `channels[1].ended` lowers to 0x37 against the
   original 0x38. The two reads are the casts again (`*(u8*)(a1 + 0x38)`, `*(u8*)(a1 + 0x5A)`).
   Pushed to `the-st-software` `main` over the SNAPSHOT `5a24e78`.
4. the docs commit that adds this record and #558's brief; the PR closing #557 merges on top of it
   and the merge sha lands in the follow-up docs commit, as #556 did.

## The witnesses

| witness | before (#556, `b38a32e`) | after (#557, `db1c857`) |
|---|---|---|
| `body ./verify` | equal, 226 120 B | equal, 226 120 B |
| `unpacked` / `rickdat` / `rickprg` `./verify` | equal | equal, unchanged (diff empty) |
| `decl/declarations.c` | 487 lines, 284 placed, 19 structs, 3 enums | 521 lines, 301 placed, **20 structs**, 3 enums |
| `src/statements.c` | 4 563 statements, 132 functions, 5 455 lines | 4 563 statements, 132 functions, 5 477 lines |
| `*(T*)(aN + …)` casts | 213 (43 with a literal offset) | **163 (10 literal)** (at `ca16534`) |
| store names / sha256 | 381 / `183eb332…` | **540** / `0de5cb98…`, lint clean |
| `check-reversec` | 138 ok | 138 ok (re-taken on `38134c4a`) |
| `check-lowering-table` / `check-citations` | 17 / 15 | 17 / 15 |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |

The ticket's sharpest proof is the round trip: every rename, split and field access is a text
edit that must still compile to the same 226 120 bytes under `./verify` after each slice — a wrong
offset, width or stride moves a word. Second is the 10 literal-offset casts left in the body: each
is named as a known offset of a declared object (`sound_timer_isr` a1+0x400/0x800 = the two later
PSG lanes of `sound_timer_psg_table`, `sound_update_channels` a1+0x38/0x5A = `psg_channel_1` and
`psg_channel_2`'s ended bytes — casts because the 0x22 placement stride is larger than the
33-byte struct, see the trap, `enter_high_score` a2+0x12/0x16/0x1A = the bubble shift's long views
of `HighScoreEntry.name`, `render_map_buffer` a1+0x20/0x40/0x60 = the macro-tile rows of the map
buffer); no `d_` literal remains in the N1 function set.

**What is still `d_` in the body** (6 declarations, none of them N1's):

| declaration | what it is | owner |
|---|---|---|
| `d_000388E6`, `d_0003890A`, `d_00038924`, `d_00038952`, `d_000389A8` | the five 0x0000 terminator words after the `level_script_N_steps` tables; `level_script_step` ends on `cmpi.w #0,0(a1,d0.w)` | **N2** (#558) |
| `d_00038C7E[1422]` | **not a residue**: the motion scripts `ObjectTypeDef.handler_arg` (+0x0A) points into (0x39AAA → 0x38C7E, 0x39ABA → 0x38C98, …), read by `generic_object_handler` | **N3** (#559) |

## What the session found beside the ticket

- **`rename --store` / `retype --store` key their document by the project's own bytes.** For the
  body project the CLI writes `e4afba321531abe0.json` (sha256 of the 226 120-byte image), while the
  session document the brief names is `05a43357dff2f9ab.json` (the spool's `.st` image). The pass
  ran the CLI with `--store`, merged the new rows into `05a43357dff2f9ab.json` and removed the
  stray `e4afba321531abe0.json`. **Not fixed in a compiler/CLI slice**: it needs a rule (does a
  project's naming key off the project or the spool?) — **filed as #606** (CLI: the store document
  a project's renames land in).
- **A3's "a row the pass renames is a new row" cannot hold where the place already carries a
  name**: `SessionStore.Lint` flags two names at one `address|location|scope`. Six rows were
  therefore **corrected in place** (the name changed, the row kept, the old name recorded in the
  new evidence): `sound_engine_state` → `sound_channels_active`, `score_state` → `score_bcd_hi`,
  `highscore_text` → `name_entry_cursor`, `gameplay_state` → `rng_state_0`, `bonus_timer_tick` (the
  0x3DA06 variable row) → `bonus_timer_divider`, `saved_player_state` → `saved_x`; the `pad_21`
  field row became the `pad_36CA5` variable row; `score_digits_tail` (created in this same pass)
  was dropped when `score_digits` became `u8[6]`; `player_type_word`'s two-byte error (#556's ask)
  was fixed in its evidence.
- **`enter_high_score`'s name copy loops on the character, not on the counter** (0x3ADBC): the
  code sets `d2 = 9` and then does `dbrа d3` after loading the glyph into `d3` — the copy runs
  0x36..0x5E bytes from the 10-glyph field into `entry->name` and past it into the following
  table records. It is the original game's own defect, faithfully round-tripped; nothing in
  `the-st` models it, so nothing to fix here. Recorded for the guide.
- **`sound_timer_isr`'s `a1 + 0x400` / `a1 + 0x800`** are the second and third 1 024-byte lanes of
  `sound_timer_psg_table` and **`render_map_buffer`'s `a1 + 0x20/0x40/0x60`** the macro-tile rows:
  left as offsets (the lanes are reached by `a1 += d0` with `d0` a 2-byte index); N2 can name the
  map-buffer offsets when it types that buffer.
- **`draw_glyph` keeps its 24 `*(u8*)(a1 + 2/4/6)` casts** — the screen column offsets of one
  glyph row, not a struct; with `draw_tile`'s 24 they are the largest cast block left (48 of 163).

## Traps that turned out real

1. **A named local is not an address**: `*(u32*)src`, `*(u32*)(page0++)`, `dbranch(strip_words, …)`
   all fail *"not an address expression: expected a register, a sum with a base register or pc, a
   constant, a symbol or abs_l(...)"* — the casts and the branch counter stay on the register; the
   local names the role (and the plain assignments `strip_words = 0x04FFw;` do use the name).
2. **The `move_w` intrinsic cannot take a memory-to-memory pair by assignment**:
   `voice->period = *(u16*)(a0 + d0w)` fails *"a move into memory needs a register source"*; the
   shipped form `move_w(*(u16*)(a0 + d0w), voice->period)` lowers to the same bytes.
3. **Rewriting a whole function by script drops its `// 0xADDR mnemonic` listing comments** and
   `./verify` still says equal: the statement count witness is the comment count (4 563 → 4 374
   silently). Restore them from the base commit in order (the 8 rewritten sound functions, 189
   lines) — the round trip is blind to it.
4. **`d0 = 0x0F;` where the original is `moveq`** cannot become a typed local assignment
   (`word_count = 0x0F;` lowers to `move.w`): 3 words instead of 2 and the next statement overlaps.
5. **A `retype` on a covering view that the code references by name** (`lea(d_0003FA0E, a0)`,
   `lea(d_0003AB34, a0)`) fails compilation after the split because only casts and `uses` lists are
   rewritten: rename the covering first (`game_over_game`, `name_entry_cursor`), then split — the
   prefix keeps the name.
6. **`retry`/`rename` failures on names a split has not created yet**: a rename of the *suffix*
   name (`d_000372A0`, `d_0003FA13`) before its `retype` fails by name with no side effect — order
   the splits first, the suffix renames after; two no-op failures in this pass were exactly that.
7. **The player-slot row**: fixed as asked — slot 1 is at 0x3C33A, 0x3C338 is offset 0x4A of slot 0.
8. **A placed struct array's element folds by `sizeof(struct)`, which is not the placement stride
   when a struct is smaller than its stride.** `PsgChannel` is 33 bytes at a 0x22 (34-byte) stride
   (the gap bytes `pad_36CA5` / `pad_36CC7`), so `channels[1].ended` lowers one byte low
   (`or.b 55(a1),d0` against the original `or.b 56(a1),d0`) and `./verify` names it at 0x00036DD6.
   The element spelling needs the struct to be the stride long (`pad_21` back as a field); until
   then those reads stay casts. The pass's own slip (committed as `db1c857`, caught by the next
   session's re-verify of the body against the merged tip, reverted at `ca16534`) — re-run
   `./verify` on the four projects **after** the merge, not only before the push.

## The bar as it stands

`the-st-software` `ca16534` on `the-st` `38134c4a`: four `./verify` equal; store 540 names
`0de5cb98…` lint clean; `check-reversec` 138 ok, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS; docs-only proof
`git ls-tree -r 38134c4a -- src tools tests '*.sln' | sha256sum` =
`e4d17d10501452b11e50b5f244c4ca41351939b01223917179a7d2cbe298c3f8`, identical after the docs
commit; `src/TheST.Machine` diff empty.
