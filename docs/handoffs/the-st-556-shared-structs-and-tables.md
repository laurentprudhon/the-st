# #556 — the Rick Dangerous shared structures and tables declared with evidence

> **Brief written 2026-12-26 on the #555 docs tip (base `a3cf8880`, host `7aecd6e9d21c`)**, after
> **#555** closed (the four Rick Dangerous projects are v2: `the-st-software` `63ce9e8`). Ticket
> **#556** (map #549), open, unassigned. Design: `design/analysis-toolchain.md` §5.5.8 (structs),
> §5.5.9 (arrays: explicit length and `[until S]`), §5.5.10 (blob split and residue), §5.5.12.

## Next ticket

**#556 — the shared structures and tables declared once in the v2 syntax, with a name, typed
fields and the evidence in the store.** The small alternative: **#595** (register-alias locals in
the v2 emitter — a parallel comments-sized compiler slice). After #556 the four naming passes
**N1–N4 (#557–#560)** are unblocked: they need the structs to name fields against. **#597** is open
for the owner's suffix ruling (no shipped project uses old notation any more).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-556; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 556-shared-structs-and-tables \
    /opt/data/the-st-wt/556-shared-structs-and-tables origin/main
cd /opt/data/the-st-wt/556-shared-structs-and-tables
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/   # the shared clone can be behind main (#555's trap)
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"; ANALYSIS_CLI=$CLI /opt/data/the-st-software/revivals/rick-dangerous/project/$p/verify | head -c 200; echo
done
#   body/unpacked/rickdat/rickprg   equal true (all four; rickprg's #597 red is gone in the v2 text)
# the store document lints clean (181 names); the live dir also holds a stale .show.json, so lint a copy:
rm -rf /opt/data/cache/scratch-556/store && mkdir -p /opt/data/cache/scratch-556/store/analyses
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json /opt/data/cache/scratch-556/store/analyses/
$CLI session --store /opt/data/cache/scratch-556/store --lint
#   {"ok":true,"verb":"session","action":"store-lint","documents":1,"names":181,"accepted":181,"clean":true}
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | tail -1            # check-reversec PASS (137 ok)
$H check-lowering-table | tail -1      # check-lowering-table PASS (17 ok)
$H check-citations | tail -1           # check-citations PASS (15 ok)
$H check-emutos-reversible | tail -1   # emutos-reversible PASS (18 ok, ~37 s of 120 s)
$H check-emutos-step | tail -1         # emutos-step PASS (18 ok)
bash scripts/check-layers.sh | tail -1 # layers PASS
```

`scripts/validate.sh` is not run for this ticket either (analysis-only; `src/TheST.Machine`
untouched). If a `the-st` source change turns out to be needed (a compiler gap the structs hit),
it is a finding to file, or the ticket's own slice with its check — say which in the record.

## 1. What the tree hands you (taken on the migrated projects, `63ce9e8`)

The four projects are v2 with `./verify` equal (`body` 226 120 B, `unpacked` 227 246 + 4,
`rickdat` 99 730 + 4, `rickprg` 162 + 8). The `body`'s `decl/declarations.c` is **246 lines / 237
placed declarations** named from the session store's memory map (169 of its 181 names in the C:
94 functions, 47 data, 27 variables, the `rick_params` struct). Everything below is a **`u8` view**
today; #556 retypes it into typed structs/arrays with the store's evidence, as `design/
analysis-toolchain.md` §5.5.8–5.5.10 works them out.

| structure (ticket's bullet) | address / extent (measured) | declaration today in `body` | store row(s) and evidence |
|---|---|---|---|
| entity record | `0x3C2EE`, 76 B × 13 + 2-byte `0xFFFF` terminator = 990 → `0x3C6CC` | ~40 `d_` pieces; `player_type_word` (0x3C33A) named | `entity_array` 0x3C2EE "0x4C-byte entity records terminated by first word 0xFFFF"; §5.5.8's worked `struct Entity` (44 fields, `entities[until 0xFFFFw]`) |
| spawn pools / scripted slot | `spawn_pool_a` 0x3C41E 380 B (5×76), `spawn_pool_b` 0x3C59A 228 B (3×76), the scripted record 0x3C67E..0x3C6CA + terminator at 0x3C6CA | `u8 spawn_pool_a[380]`, `u8 spawn_pool_b[228]`, `d_0003C3FE[32]`, 14 `d_` pieces to 0x3C6CC | `spawn_pool_a`, `spawn_pool_b` rows (the row says "5-slot" for b over a 228-byte range — the range is what the code scans) |
| entity handler table | 0x3C6CC, 74 longwords = 296 B | `u8 entity_handler_table[296]` | `entity_handler_table` "long pointers indexed by (type-1)*4" |
| spawn record | `0x39DD0`, 523 × 6 B = 3 138 B → 0x3AA12 | `u8 spawn_records[3138]` | `spawn_records` row (fields +0 word, +2 type, +3 flags, +4/+5 position); §5.5.9 `struct SpawnRecord` (6 fields) |
| level record | `0x3D10E`, 5 × 20 B = 100 → 0x3D172 (`current_level` u16 at 0x3D172) | `u8 level_defs[100]` | `level_defs` "20-byte level records"; §5.5.8 `struct LevelDef` (7 fields), `level_defs[5]` |
| sub-screen record | `0x3920C`, 47 × 14 B = 658 → 0x3949E | `u8 level_sub_screens[658]` | `level_sub_screens` row (+0 tileset selector, +2 map ptr, +6 exit ptr, +0xA spawn ptr); §5.5.8 `struct SubScreen` (4 fields) |
| exit entry | 47 tables, contiguous `0x3949E..0x39920` = 1 154 B = 106 records × 10 + 47 × 2-byte `0x00FF` terminators | `u8 d_0003949E[1154]` | `level_sub_screens` evidence (+6 exit-table pointer); §5.5.8 `struct Exit` (4 fields), §5.5.9 `exits_0[until 0x00FFw]` — measured on this tree: `retype … --struct Exit --until 0x00FFw` returned extent 22, `equal: true` and split the residual to `d_000394B4[1132]` |
| object type defs | `0x39920`, 75 × 16 B = 1 200 → 0x39DD0 | `u8 object_type_defs[1200]` | `object_type_defs` row (71 non-empty; +0/+2/+4/+0x0A/+0x0E/+0x0F copied, +6 animation-list pointer) |
| high-score record | `0x3AA12`, 8 × 30 B = 240 → 0x3AB02 | `u8 highscore_table[240]` | `highscore_table` row (stride 0x1E; score word at +2, long at +4 read by `enter_high_score`) |
| sound channel table | `0x36AF4`, 29 × 8 B = 232 → 0x36BDC; then a 12-byte pair table 0x36BDC..0x36BE8 | `u8 sound_channel_table[244]` (the emitter's view covers both) | `sound_channel_table` row (type word at +0, song/effect at +2, stream long at +4) |
| sound instruments / effects / songs | instruments `0x37FB8` 9×10=90 → 0x38012; effects `0x38012` 20×13=260 → 0x38116; song table `0x3851E` 9×6=54 → 0x38554; song streams `0x38554` 408 → 0x386EA; note streams `0x38116` 1 032 → 0x3851E; note offsets `0x386EC` 51 words=102 → 0x38752; volume envelopes `0x38752` 6×8=48 → 0x38782; note periods `0x3730C` 84 words=168 → 0x373B4; timer PSG table `0x373B8` 3×1024 | each a named `u8` view at its extent (the eight sum exactly to `d_000373B8`'s 5 066 B), `psg_channel_0/1/2[34]` at 0x36C84/0x36CA6/0x36CC8, `d_00036C82` u16 (flag word), `d_00036CEA[24]` | one store row each (`sound_instruments`, `sound_effects`, `sound_song_table`, `sound_song_streams`, `sound_note_streams`, `sound_note_offsets`, `sound_volume_envelopes`, `sound_note_periods`, `sound_timer_psg_table`, `psg_channel_0/1/2`) with the field offsets in the evidence |
| animation frame lists | `0x38782..0x38C7E` (40 referenced list starts, `0xFFFFFFFF`-terminated) | `d_00038782` u32, `d_00038786[16]`, `d_00038796`, `d_0003879A[4]`, `d_0003879E`, `d_000387A2[4]`, `d_000387A6`, `d_000387AA[2658]` | `entity_anim_lists` row; §5.5.9 `u32 player_anim_idle[until 0xFFFFFFFFl] @ 0x00038782;` (extent 8) |
| tile sets, macro tiles, masks, palettes, font, frames, maps | `font_8x8` 0xCC0A 8 192; `tiles_level_a/b` 0xEC0A/0x10C0A 8 192 each; `level_maps` 0x12C0A 8 144; `macro_tile_table` 0x14BDA 256×16=4 096; `title_logo_gfx` 0x15BDA 32 768; `entity_sprite_frames` 0x1DBDA 256×336=86 016; the three banners 5 120 each; `tile_collision_masks` 0x3BB0A / `_b` 0x3BC0A 256 each; `tilemap_buffer` 0x3BD6A 1 408; `palettes` 0x3FA8E 64 + `palette_default` 0x3FACE 32 | named `u8` views at those extents (already from the store) | the store rows; a typed element (e.g. `u16 palettes[...]`, `struct Tile tiles_level_a[256]`) needs each element's field evidence before it is declared |

**Not this ticket's** (the naming passes N1–N4 own them; all `d_` today): the sound engine state
words 0x36BE8..0x36BF1 (u32 + 6 bytes) and the flag word `d_00036C82`; the score block 0x3CF12–21
(BCD accumulators, bullet/dynamite counters, digit bytes), the save block 0x3DBA4–0x3DBAD, the
level-select words 0x3B4AC/0x3B4AE/0x3B4B0, the briefing strings 0x3D3A4–0x3D3C6, the player-state
bytes 0x3DAFE–0x3DB02; the 39 `body` functions with no store name; and a distinct name for the
store's word at 0x3DA06 (its row carries the function's name `bonus_timer_tick`).

The store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`: **181 names**, sha256
`65772436…`, lint clean. Its schema already carries `kind` `field`/`array`/`table`/`struct` rows
with `scope`/`offset`/`location` — #556 adds the field rows (with evidence) and does not rename the
181.

## 2. The asks, in order

### A1 — the structs, smallest first, each proved by `./verify` equal

Declare the struct types in `body/decl/declarations.c` (packed, alignment 1; a pointer field is 4
bytes and may name a struct declared later — §5.5.8) and place them with `retype --struct <Name>
(--count N | --until <typed literal>)` (or the text edit when retype refuses — say which in the
record). Order by price:

1. **`struct Exit`** — the worked case, already measured here (`extents 22`, `equal: true`); then
   the remaining 46 tables of the contiguous run 0x3949E..0x39920 (`exits_0`, `exits_1`, …; the
   run is one 1 154-byte `d_` view today — each `exits_N[until 0x00FFw]` splits its 22-ish bytes).
2. **`struct LevelDef`** `level_defs[5] @ 0x0003D10E` (100 B; the 5 × 20 is the exact view), then
   **`struct SubScreen`** `level_sub_screens[47] @ 0x0003920C` (47 × 14 = 658 exact).
3. **`struct SpawnRecord`** `spawn_records[523] @ 0x00039DD0` (523 × 6 = 3 138 exact); the 47
   scripted spawn lists are 6-byte records terminated by a full record (`00 FF 00 00 00 00`) —
   §5.5.9's measured note: an explicit count (records + terminator record), not `[until 0x00FFw]`.
4. **`struct ObjectTypeDef`** `object_type_defs[75] @ 0x00039920` (75 × 16 = 1 200 exact) and
   **`struct HighScoreEntry`** `highscore_table[8] @ 0x0003AA12` (8 × 30 = 240 exact), fields from
   the store rows and the read sites (`init_object_from_type`, `draw_attract_screen`,
   `enter_high_score`).
5. **`struct Entity`** (the big one, §5.5.8's worked 44 fields) with `entities[until 0xFFFFw] @
   0x0003C2EE` (13 × 76 + 2 = 990, terminator word at 0x3C6CA), then the pools
   (`spawn_pool_a[5]`, `spawn_pool_b`, the scripted record) and `u32 entity_handler_table[74]`
   (or a handler-pointer type) at 0x3C6CC.
6. **the sound tables**: `struct SoundChannel` (29 × 8), `SoundInstrument` (9 × 10),
   `SoundEffect` (20 × 13), `struct PsgChannel` ×3 (34 B each, fields from `sound_load_track` and
   `sound_step_channel`), `u16 sound_note_periods[84]`, `u16 sound_note_offsets[51]`,
   `struct SoundSong[9]` (6 B), `u8 sound_volume_envelopes[6][8]`? (no multi-dimensional arrays —
   a struct with an array field, §5.5.9), plus the 12-byte timer-pair table at 0x36BDC (name it).
7. **the animation lists** `u32 …[until 0xFFFFFFFFl]` from 0x38782 (the 40 referenced starts; the
   extent ends at the terminator — §5.5.9's measured 8-byte `player_anim_idle`), and the tile
   sets/masks/palettes/font typed only where the element's fields have evidence (a `struct Tile`
   of 32 plane bytes, `u16 palettes[?]`, `u16 tile_collision_masks[128]` etc.).

After **every** edit: `ANALYSIS_CLI=<cli> ./verify` on `body` (and the other three, which #556
should not touch: their diff empty). `retype` rewrites casts and plain uses; a literal-address
`lea` stays literal — where a statement still reads a field through an offset the struct names,
that is the slice's next statement edit.

### A2 — the statements use the fields

Rewrite the statements that read the named fields through offsets or casts to the field names
(`entity->x`, `sub->map`, `def->player_x`, …) so the four naming passes can reference them with
**no literal offset left for the fields named here** — the ticket's own witness. Count the
remaining `*(T*)(… + 0xNN)` sites at the structs' offsets before and after and quote both.

### A3 — the store rows

Record the field names in the session store (`kind` `field` with `scope` = the struct, `offset`;
`array`/`table`/`struct` as appropriate) with evidence from the code read sites; `session --lint`
on the analysis document clean; quote the store's name count before (181) and after and its sha256
change (the 181 existing names unchanged).

### A4 — witnesses, record, briefs

- `./verify` equal on **all four** projects after the last edit (the other three unchanged); the
  counts before/after for `body` (declarations lines, named declarations, statements, functions).
- The gates of §0 unmoved (`check-reversec` 137, `check-lowering-table` 17, `check-citations` 15,
  `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS).
- `git diff --stat <base> HEAD -- src/TheST.Machine` empty; docs-only proof
  (`git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` before and after) if no
  `the-st` source change lands.
- The projects are **tracked in `the-st-software`** (`/opt/data/the-st-software`, commits rebase
  over hourly SNAPSHOT commits): commit the migrated project there and push; `the-st` gets the
  record, the closing brief and **N1's brief** (`the-st-557-naming-pass-n1.md` or whatever the
  next ticket's number is — file it if absent, use the number the create call returns).

## 3. The bar to reproduce

- On the #555 docs tip (`a3cf8880`, the commit that adds this file follows it): four RD projects
  `./verify` equal (`body` 226 120 B, `unpacked` 227 246 + 4, `rickdat` 99 730 + 4, `rickprg`
  162 + 8); store 181 names, sha256 `65772436…`, lint clean; `check-reversec` 137 ok,
  `check-lowering-table` 17 ok, `check-citations` 15 ok, `check-emutos-reversible` 18 ok (36.7 s),
  `check-emutos-step` 18 ok, `check-layers.sh` PASS; `src/TheST.Machine` diff empty; the guide's
  citation check 17 files / 201 address tokens / 289 mentions / 2 unresolved (`0x077F00` ×2, #569).
- After #556: the structs declared and placed with the store's evidence, the four `./verify`
  equal, the gates unmoved, the store clean with its 181 names intact, `src/TheST.Machine` diff
  empty.

## 4. Traps

1. **#555's measured traps** (record `the-st-555-after-rick-dangerous-v2.md` §traps): a PRG's
   re-decompile input is `header`+`text`+`data`+`relocations`; `cp -a /opt/data/the-st/roms/.
   roms/` can overwrite the tracked v2 EmuTOS artifact from a stale shared clone (restore with
   `git checkout -- roms/emutos-1.4/etos256uk-reversec/`); `retype` needs one covering declaration
   and refuses a region that crosses several; a view referenced by `lea`/`uses` cannot be split at
   its own start without renaming first; a name the C already holds is refused (`bonus_timer_tick`);
   `retype` leaves literal-address `lea` operands literal; the live store dir's stale
   `05a43357dff2f9ab.show.json` breaks `session --store <dir> --lint` (lint a copy).
2. **§5.5.8's worked structs are a reading, re-measure them** — the design's Entity field list is
   the worked case; verify each offset against the image and the read sites before quoting it, and
   the store evidence (`… evidence`) is what each field row must cite.
3. **`retype --struct X --count N | --until S` is the verb** — measured for `Exit` (extent 22,
   equal); it splits the covering view around the new region and keeps the residual as a `d_`
   piece. A struct over part of a bigger named view works the same way.
4. **Explicit count vs `[until S]`**: the terminator form ends right after the terminator (exit
   tables: 10-byte records + 2-byte `0x00FF`); a terminator padded to the stride (spawn lists:
   6-byte records, `00 FF 00 00 00 00`) needs the explicit count (§5.5.9).
5. **The four naming passes are blocked on this**: leave no named field reached only through a
   literal offset — that is the ticket's witness.
6. **A struct field named in the store but not in the C** (or the reverse) drifts the store's lint:
   run `session --lint` over the analysis document copy after each store edit.
7. **The curator edits the installed skills mid-session** (#555's record): reconcile `diff -rq
   .hermes/skills/<name> /opt/data/skills/<name>` both ways before touching a skill and copy back.

## 5. Reading list

- Tickets **#556**, **#557–#560** (N1–N4), **#595**, **#597**, **#549** (map); the record
  `docs/handoffs/the-st-555-after-rick-dangerous-v2.md`.
- `design/analysis-toolchain.md` §5.5.8 (structs, the worked `Entity`/`SubScreen`/`Exit`/`LevelDef`),
  §5.5.9 (arrays: `[until S]`, the worked extents), §5.5.10 (blob split and residue), §5.5.12
  (inference at use sites), §7.1 (`retype`); `design/reverse-c-notation.md`.
- The migrated `body` project (`/opt/data/the-st-software/revivals/rick-dangerous/project/body`):
  `decl/declarations.c` (246 lines), `src/statements.c`; `analysis/seeds.sym`.
- The store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (181 names with
  evidence); the guide `/opt/data/the-st-software/revivals/rick-dangerous/guide` (chapters 5, 8, 9,
  11, 13 give the record prose).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`, `.hermes/skills/the-st-game-revival/`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`.
