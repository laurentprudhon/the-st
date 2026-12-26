# #557 — naming pass N1: boot, screens, input, sound

> **Brief written 2026-12-26 on the #556 docs tip (base `2158e5d8` once #556 lands; host
> `7aecd6e9d21c`)**, after **#556** closed (the body's shared structures declared: 19 struct types,
> 3 enums, `the-st-software` `b38a32e`). Ticket **#557** (map #549), open, unassigned. Design:
> `design/analysis-toolchain.md` §5.5.8–§5.5.12 and the **Landed (#556)** note in §5.5.14.

## Next ticket

**#557 — naming pass N1 (boot, screens, input, sound)**: the first of the four passes **N1–N4
(#557–#560)** that the structs of #556 unblocked (the merge order is N1 → N2 → N3 → N4). Its
parallel alternative is **#595** (register-alias locals in the v2 emitter, a compiler slice that
touches no project).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-557; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 557-naming-pass-n1 \
    /opt/data/the-st-wt/557-naming-pass-n1 origin/main
cd /opt/data/the-st-wt/557-naming-pass-n1
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/   # the shared clone can be behind main
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"; ANALYSIS_CLI=$CLI /opt/data/the-st-software/revivals/rick-dangerous/project/$p/verify | head -c 200; echo
done
#   all four equal true (body 226 120 B image; unpacked 227 246 + 4; rickdat 99 730 + 4; rickprg 162 + 8)
# the store document lints clean (381 names); the live dir also holds a stale .show.json, so lint a copy:
rm -rf /opt/data/cache/scratch-557/store && mkdir -p /opt/data/cache/scratch-557/store/analyses
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json /opt/data/cache/scratch-557/store/analyses/
$CLI session --store /opt/data/cache/scratch-557/store --lint
#   {"ok":true,"verb":"session","action":"store-lint","documents":1,"names":381,"accepted":381,"clean":true}
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | tail -1            # check-reversec PASS (138 ok)
$H check-lowering-table | tail -1      # check-lowering-table PASS (17 ok)
$H check-citations | tail -1           # check-citations PASS (15 ok)
$H check-emutos-reversible | tail -1   # emutos-reversible PASS (18 ok)
$H check-emutos-step | tail -1         # emutos-step PASS (18 ok)
bash scripts/check-layers.sh | tail -1 # layers PASS
```

`scripts/validate.sh` is not run for this ticket either (analysis-only; `src/TheST.Machine`
untouched). A compiler or CLI gap the pass hits is a finding to file, or the ticket's own slice
with its check — say which in the record.

## 1. What the tree hands you (at `b38a32e`, `the-st-software`)

The body is a v2 project whose shared records are typed and placed (#556); `./verify` is
`equal: true`. What the pass names *against*:

- **`decl/declarations.c`** (486 lines, 284 placed declarations, 19 struct types, 3 enums):
  `struct Entity entity_array[until 0xFFFFw] @ 0x0003C2EE` (76 B: `type, state, x, y, field_08,
  field_0a, home_x, home_y, width, height, sprite_rows, page0_flags/rows/offset,
  page1_flags/rows/offset, frame, spawn, frame_index, field_2c/2e/30, anim_list, handler_arg,
  field_3a, rect_x1..y2, type_word, flags, field_47..4a`), `struct Exit exits_0..46[until 0x00FFw]`,
  `struct SubScreen level_sub_screens[47]`, `struct LevelDef level_defs[5]`,
  `struct LevelScriptEntry level_script_N_steps[2,3,2,4,8]`, `struct SpawnRecord
  spawn_records[523]`, `struct ObjectTypeDef object_type_defs[75]`, `struct HighScoreEntry
  highscore_table[8]`, `struct SoundChannel sound_channel_table[29]` + `struct SoundTimer
  sound_timer_table[6]`, `struct PsgChannel psg_channel_0/1/2`, `struct SoundInstrument
  sound_instruments[9]`, `struct SoundEffect sound_effects[20]`, `struct SoundSong
  sound_song_table[9]`, `struct VolumeEnvelope sound_volume_envelopes[6]`, `u32
  entity_handler_table[74]`, `u16 sound_note_periods[84]`, `u16 sound_note_offsets[51]`, 49
  `u32 anim_list_*[until 0xFFFFFFFFl]` lists (`player_anim_idle` + `anim_list_<addr>`), `struct
  Tile font_8x8/tiles_level_a/tiles_level_b[256]`, `struct MacroTile macro_tile_table[256]`,
  `struct SpriteFrame entity_sprite_frames[256]`, `u16 palettes[32]`, `u16 palette_default[16]`.
  Enums: `ExitSide`, `Tileset`, `SoundCommand` (their enumerators are usable in statements:
  `booking->command == EFFECT`).
- **`src/statements.c`** (4 563 statements, 132 functions): the entity region and the sound/level
  tables are read through field names; the functions that hold a struct pointer declare it
  (`struct Entity* entity @ a0;`, `struct PsgChannel* ch0 @ a1;`, `u16* page @ a1;` in
  `entity_update_all` / `entity_dispatch_draw`; in `check_level_exit` `a0` is re-declared
  `struct SubScreen* sub` then `struct Exit* exit` at the one `a0 = sub->exits;` line).
- **The store** (`05a43357dff2f9ab.json`, 381 names, sha256 `183eb332…`, lint clean): 181 names of
  #555 (94 functions, 53 data, 29 variables, 3 traps, 1 struct `rick_params`, 1 label) + 200 of
  #556 (137 `field` rows with `scope` = the struct and `offset`, 47 `exits_N` tables,
  `sound_timer_table`, 15 `level_script_N_start_x/_start_y/_steps` rows). The field rows' evidence
  is the struct comments' body facts.
- **What is still `d_`** (100 declarations) and **the 39 functions with no store name**:
  `sub_00036F78`, `sub_00037222`, `run_0003727A`, `run_000372BA`, `sub_000372D4`, `fn_03e646`,
  `fn_03e694`, `sub_0003E7DC`, `sub_0003E7FC`, `sub_0003E838`, `sub_0003E87E`, `sub_0003E8E8`,
  `fn_03ebf8`, `fn_03ec0c`, `fn_03ec20`, `fn_03ec32`, `sub_0003EC44`, `fn_03ecce`, `fn_03ecd6`,
  `fn_03ecde`, `fn_03ece6`, `sub_0003ECEE`, `fn_03ed48`, `fn_03ef88`, `fn_03efaa`, `fn_03efcc`,
  `fn_03efde`, `fn_03f000`, `fn_03f022`, `fn_03f034`, `fn_03f056`, `fn_03f078`, `fn_03f08a`,
  `fn_03f0ac`, `fn_03f0ce`, `sub_0003F0E0`, `sub_0003F468`, `sub_0003F49C`, `sub_0003F62C`.
- **The voice state block is untyped and is N1's to name**: the mixer byte `d_00037026` and the
  three 26-byte voices at `0x37028`, `0x37042`, `0x3705C` (its 52 register offsets are the only
  large residue of #556) — a `struct` placed over it (per-voice fields read by `sub_00037222`,
  `sub_000372D4`, `run_000372BA`, `sound_apply_channel`, `sound_mix_update`) is the natural first
  slice, and it must be placed the way #556 placed the others.
- **`Entity` fields still carrying placeholder names** (`field_08`, `field_0a`, `field_2c/2e/30`,
  `field_3a`, `field_47..4a`): the pass that owns the function reading one names it — the field
  is renamed in the struct, every statement reference and the store row (`rename --scope <Struct>`
  for a field) in one commit. The four byte accesses `*(u8*)(a0 + 7)` in `sub_0003F0E0` (bits
  8..10 of `y`) stay as they are (#556's record, §findings).
- **The naming vocabulary**: `analysis-cli rename <project> <old> <new> [--scope function|struct]
  [--store <dir> --evidence <text>]` and `retype <project> --address --name (--type|--struct)
  [--count|--until] [--store --evidence]` — deterministic, refusing an unknown or ambiguous name,
  and each proven by `compile --verify` before it writes. A store row without evidence is refused.

## 2. The asks, in order

### A1 — the function set this pass owns

The pass names **every variable, parameter and table** in the body's functions for the game's
start-up and flow: the entry and main loop (`game_entry`, `game_main`), the title and attract
screens (`title_screen_loop`, `draw_title_logo`, `draw_attract_screen`, `draw_text_at`,
`draw_string_both`, `draw_string_page`, `draw_glyph`, `clear_screens`, `clear_screen_page`,
`flip_screen`, `wait_vblank`, `palette_upload`, `palette_fade_in`, `palette_fade_out`,
`video_init`, `palette_cheat_toggle`, `xbios_setscreen`), the level select and briefing
(`level_intro_screen`, `level_start`, `level_briefing`, `level_script_step`), the game-over and
high-score flow (`enter_high_score`, `draw_highscore_row`, `draw_padded_name`,
`highscore_name0/1/2_draw`, `score_*` where the flow reaches them), the keyboard and joystick
reads (`ikbd_init`, `ikbd_send`, `ikbd_isr`, `vbl_install`, `vbl_isr`, `ikbd_byte_after_fe`,
`ikbd_byte_after_ff`, `key_code`), and the sound driver (`psg_reset`, `sound_play`, `sound_tick`,
`sound_timer_install`, `sound_timer_isr`, `sound_load_track`, `sound_update_channels`,
`sound_step_channel`, `sound_track_command`, `sound_apply_channel`, `psg_mute`,
`sound_mix_update`, and the five unnamed helpers `sub_00036F78`, `sub_00037222`, `run_0003727A`,
`run_000372BA`, `sub_000372D4`). The boundary with N2 (levels, exits, collision, scroll), N3 (the
cast, dispatch, scripts) and N4 (player, score, lives) is the function list above: a function one
of the other passes owns is theirs, and the one name a pass introduces is recorded in the store
with its evidence.

### A2 — the declarations and the statements

1. The voice block typed (`struct PsgVoice` 26 B ×3 + the mixer byte) and its offsets named in the
   sound engine's statements; then the sound state words `0x36BE8..0x36BF1`, the flag word
   `0x36C82`, the instrument-index table at `0x36CE9` (the store's `d_00036CEA[24]` starts one
   byte late — fix the piece and its row), the envelope table pointers `0x3725A`/`0x3727C`, the
   stream-pointer cell `0x373B4`.
2. The score block (`0x3CF12..`), the save block (`0x3DBA4..`), the level-select words
   (`0x3B4AC/AE/B0`), the briefing strings (`0x3D3A4..`), the player-state bytes
   (`0x3DAFE..0x3DB02`, `0x3DB06..0x3DB1A`), the RNG state (`0x3B1AC/B0`), `0x3AED2..0x3AED5`
   (the IKBD packet states), `0x3C2EB`, `0x3C7F4`, `0x3F814/0x3F815`, `0x3FA0E/0x3FA18`,
   `0x3B976`, `0x3BD0A`, `0x418DE`, `0x43E3D`, `0x3AB34..0x3AB4F`, `0x3ABAC..0x3AB6`, `0x3AE19`,
   `0x3AF21`, `0x3B1B5`, `0x3DA06`, `0x3DA0A`, `0x3DB05`, `0x3EBF6` — each in the function set
   that reads it, by `rename --store --evidence` or a `retype` when its width changes.
3. The 39 unnamed functions: each named from its body fact (the sound engine helpers are the
   first five).
4. `Entity`'s placeholder fields the pass reads: rename them in the struct and everywhere at once.

Every rename and retype is written through the CLI (which proves `compile --verify` equal before
writing) and lands a store row with its evidence. After **every** edit: `./verify` on `body` (and
the other three, whose diff must stay empty).

### A3 — the store and the lint

`session --store <copy> --lint` clean after each store edit; quote the name count before (381)
and after and the sha256 change. A row the pass renames is a new row (a name is not deleted), and
a field row's place is `(address, scope, offset)`.

### A4 — the witness and the record

- `./verify` equal on **all four** projects after the last edit; the body's counts before/after.
- The witness the ticket names: **no unnamed literal (`d_…`) left in this pass's function set** —
  quote the remaining `d_` declarations of the body and say which pass owns each (N2, N3, N4, or
  a residue with its reason).
- The gates of §0 unmoved (`check-reversec` 138, `check-lowering-table` 17, `check-citations` 15,
  `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS);
  `git diff --stat <base> HEAD -- src/TheST.Machine` empty; the docs-only proof hash.
- Commit the migrated project in `the-st-software` (rebased over the hourly SNAPSHOT commits) and
  push; in `the-st` the record (`docs/handoffs/the-st-557-after-naming-pass-n1.md`) and **N2's
  brief** (`the-st-558-naming-pass-n2.md`), filed with its ticket number as the file name.

## 3. The bar to reproduce

- On the #556 tip: four RD projects `./verify` equal; store 381 names, sha256 `183eb332…`, lint
  clean; `check-reversec` 138 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
  `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-layers.sh` PASS;
  `src/TheST.Machine` diff empty.
- After N1: the same, with the pass's names in the store and in the C, and no `d_` left in its
  function set.

## 4. Traps

1. **Offset 0 has two encodings** (#556): `p->field` at offset 0 lowers to the 2-byte `(An)`;
   an original `tst.w 0(a0)` / `move.w 0(a0),d2` is `*(u16*)(p + 0)` (the cast keeps the d16
   displacement). Rewriting a `+ 0` to the field name fails as a coverage gap at the end of the
   function, not at the statement.
2. **Nested struct fields are refused** (`ResolveMemoryAccess` checks the inner field's width):
   `a.b.c` fails with "field 'b' … is 6 bytes — not a byte, word or long" — declare flat fields,
   or a `u16* p @ aN;` local indexed `p[0..2]` when a register points at a sub-block.
3. **A rename is `--scope`-aware**: `x` exists in more than one struct, so a field rename needs
   `--scope Entity`; `rename` refuses an ambiguous name and a name already in use.
4. **`retype --struct` refuses a region crossing several declarations** — merge the covering
   view first (a text edit of `declarations.c`) and prove with `./verify`, as #556 did.
5. **The store's lint**: an enum row anchored at an enum-typed field's address collides with the
   field row (`Tileset`/`tileset` collide case-insensitively) — keep the enumerators in the field
   row's evidence; the player-slot evidence in `player_type_word`'s row is two bytes off (slot 1
   starts at 0x3C33A, the type word is its first word) and wants an edit here.
6. **The live store dir's stale `05a43357dff2f9ab.show.json`** breaks `session --store <dir>
   --lint` — lint a copy.
7. **`cp -a /opt/data/the-st/roms/. roms/`** can overwrite the tracked v2 EmuTOS artifact from a
   stale shared clone (`git checkout -- roms/emutos-1.4/etos256uk-reversec/`).
8. **The curator edits the installed skills mid-session**: reconcile `diff -rq
   .hermes/skills/<name> /opt/data/skills/<name>` both ways before touching a skill and copy back.

## 5. Reading list

- Tickets **#557–#560** (N1–N4), **#595**, **#597**, **#549** (map); the records
  `docs/handoffs/the-st-556-after-shared-structs-and-tables.md` and
  `the-st-555-after-rick-dangerous-v2.md`.
- `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note;
  `design/reverse-c-notation.md`.
- The body project (`/opt/data/the-st-software/revivals/rick-dangerous/project/body`):
  `decl/declarations.c` (486 lines), `src/statements.c`, `analysis/seeds.sym`.
- The store `05a43357dff2f9ab.json` (381 names with evidence); the guide
  `revivals/rick-dangerous/guide` (chapters 5, 8, 9, 11, 13 give the record prose).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`, `.hermes/skills/the-st-game-revival/`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`.
