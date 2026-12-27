# #558 — after: naming pass N2 (levels, exits, collision, scroll)

**Verdict: met.** The 20 functions of the N2 set read their declared objects by name and carry
their inputs and counters: **15 parameters over 6 functions** and **17 locals over 8**, every one
with a store row; the five level-script terminator words are `level_script_0_end` ..
`level_script_4_end`, each with a row; the N2 set has **no `d_` and no literal `lea`/cast left**;
the store holds **577 names** (the 540 of #557 plus 37: 5 terminators, 15 parameters, 17 locals),
`--lint` clean, sha256 `8fb8e49a…`; `./verify` is `equal: true` on **all four** projects (body
226 120 B image; the other three unchanged); the gates are unmoved at the tip
(`check-reversec` 147 ok, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS) and
`src/TheST.Machine` is untouched. `scripts/validate.sh` was not run (analysis-only).

Host `7aecd6e9d21c`, 2026-12-27. Base: `the-st` `716529ad` (the worktree was cut from
`ff55b721`, reset to `bd2cb6d9` when #606's landing landed and the brief was revised, then to
`716529ad` when #604 landed — every reading below was re-taken on the tip), `the-st-software`
`ca16534` → `ba41dbb`. Worktrees `/opt/data/the-st-wt/558-naming-pass-n2` and
`/opt/data/the-st-wt/558-naming-pass-n2-software`, branch `558-naming-pass-n2` in both.
**Landed as `3c716dc7`** (PR #613): the merge of `9051e17d` into `716529ad`; the merged tree's
`git ls-tree -r 3c716dc7 -- src tools tests '*.sln' | sha256sum` is the same
`008ceb67012b59aa1b3d69b2f4165b0bb86d5c681ff411a67ff8c24bd745126a` (sources unchanged).

## Commits by slice

1. **`the-st-software` `983b201`** `revivals: Rick Dangerous body's N2 names — level scripts, exits,
   collision, scroll (#558)` — the 5 terminator renames with their store rows, the `lea` literal
   names, the `column` view of `render_map_buffer`, the parameters and locals, the `ExitSide`
   enumerators and the `SpawnRecord.type` comment corrected, the `init_object_from_type` cast.
2. **`the-st-software` `ba41dbb`** `revivals: the Rick Dangerous guide says spawn_pool_b holds three
   slots (#558)` — `guide/05-memory-map.md` and `guide/09-the-cast.md` (the-st-analysis copy
   synced).
3. the docs commit that adds this record, #559's brief and the mirrored `.hermes/skills`
   (PR #613); the PR closing #558 merges on top of it, and the merge sha lands in the follow-up
   docs commit.

The sitting's first commit `8081fde` (the `sound_update_channels` cast fix) was dropped in the
rebase: a sibling's `ca16534` had landed the identical two lines on `the-st-software` main.

## What landed, by ask

| ask | landed | witness |
|---|---|---|
| A2.1 the five terminator words | `level_script_0_end` @ 0x388E6 .. `level_script_4_end` @ 0x389A8, `rename --store` rows (kind `variable`) | `./verify` equal; store rows 5 |
| A2.2 literal `lea`s | `tilemap_buffer[256]` (level_render_frame 0x3B74C), `[480]` (scroll_left 0x3B7E8), `[768]` (scroll_right 0x3B88A), `tilemap_buffer` (render_map_buffer 0x3BA14, tile_collision_test 0x3E966), `macro_tile_table` (0x3BA4A), `object_type_defs` (0x3B342), `spawn_records` (0x3B1D0), `entity_array[4]`/`[9]`/`[12]` (spawn_object, 7 sites; `entity_array + 0x390` → `[12]`) | `./verify` equal; no literal `lea` left in the set |
| A2.2 cast blocks | `render_map_buffer`: `u32* column @ a1`, `column[0]/[8]/[16]/[24]` = the four tile rows (0x20/0x40/0x60); `tile_collision_test`: `u8* masks @ a0`, 28 `*(u8*)(a0 + d4w)` → `masks[d4w]`; `draw_tile`: `u8* screen @ a3`, 32 `*(u8*)(a3 + 0/2/4/6)` → `screen[0]/[2]/[4]/[6]` | `./verify` equal; N2 set casts 238 → 174 |
| A2.3 parameters | `draw_tilemap(rows @ d0, map_row @ a0, screen_row @ a1)`, `copy_screen_block(blocks @ d0, src @ a0, dst @ a1)`, `draw_tile(tile @ a2, screen @ a3)`, `tile_collision_test(point_x @ d6, point_y @ d7, out bool blocked @ sr.c)`, `spawn_object(world_base @ d0)`, `init_object_from_type(target @ a1, record @ a0, world_base @ d0)` | `./verify` equal each; 15 rows (kind `parameter`) |
| A2.3 locals | `player_row @ d0`, `side @ d2` (check_level_exit), `column @ a1`, `band @ d1`, `macro_col @ d2` (render_map_buffer), `column @ d1` (draw_tilemap), `records_left @ d0` (clear_level_tile_flags), `masks @ a0`, `tiles @ a1` (tile_collision_test), plus rows for the #556/#557 locals the set reads (`def`, `sub`, `exit`, `record`, `slot`, `other`, `definition`) | `./verify` equal; 17 rows (kind `variable`, location + scope) |
| A2.4 comments | every edit was line in place: the statement count witness `4 563` before and after, 132 functions, `// 0x…` on every statement line | the counts below |
| A3 the store | 540 → 577 names; 5 CLI rows merged, 21 in-place corrections/evidence extensions, 32 new rows | `--lint` 577 accepted, `clean: true` |

`[until 0x0000w]` on the steps tables **was checked**: it compiles `equal: true` in scratch and
folds each sentinel into its table's extent (22/32/22/42/82 bytes), but the pass kept the
explicit counts and the named `level_script_N_end` word — one declaration and one row per
terminator, the convention the skill states for a `d_` word after a table. Recorded in
`references/naming-passes.md` so the next pass need not re-measure it.

## The witnesses

| witness | before (#557 tip, `ca16534`) | after (`ba41dbb`) |
|---|---|---|
| `body ./verify` | equal, 226 120 B | equal, 226 120 B |
| `unpacked` / `rickdat` / `rickprg` `./verify` | equal | equal, unchanged (`git diff` empty) |
| `decl/declarations.c` | 520 lines, 301 placed, 20 structs, 3 enums | 520 lines, 301 placed, 20 structs, 3 enums |
| `src/statements.c` | 5 476 lines, 4 563 statements, 132 functions | 5 483 lines, 4 563 statements, 132 functions |
| `*(u8|u16|u32*)` casts, N2 set (20 functions) | 238 | **174** (−64: draw_tile 66→34, tile_collision_test 73→45, render_map_buffer 9→5) |
| casts, whole body | 1 283 | 1 219 |
| store names / sha256 | 540 / `ba5ecad9…` | **577** / `8fb8e49a…`, lint clean |
| store kind histogram | 133 function, 152 field, 96 variable, 53 data, 53 array, 48 table, 3 trap, 1 struct, 1 label | +15 parameter, variable 96→118, the rest identical |
| `check-reversec` | 142 ok on `bd2cb6d9` (147 on `716529ad`, #604's 5 rows) | **147 ok** on `716529ad` |
| `check-lowering-table` / `check-citations` | 17 / 15 | 17 / 15 |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |
| docs-only proof `git ls-tree -r 716529ad -- src tools tests '*.sln' \| sha256sum` | — | `008ceb67012b59aa1b3d69b2f4165b0bb86d5c681ff411a67ff8c24bd745126a`, re-taken after this docs commit |

The ticket's sharpest proof is the round trip: 64 casts and 10 literal `lea`s became named forms
and 15 parameters / 17 locals were added in 20 functions, and the 226 120 bytes, the 4 563
statements and the 132 function heads did not move — a wrong offset, stride or width would have
named one word at one instruction. Second is the enum correction below: swapping two enumerators
and their two assignments kept the bytes (the round trip is the check that the correction was of
the model, not the program).

## What the session found beside the ticket

1. **`enum ExitSide`'s enumerators were swapped** (from #556), against `check_level_exit` and the
   guide: `EXIT_RIGHT = 0` while `0x3B636` assigns side 1 when `entity_array[1].x > 0`, and the
   re-entry test at `0x3B714` puts side 0 at x = 0xE6 (the right edge). `EXIT_LEFT = 0` /
   `EXIT_RIGHT = 1` and the two assignments swapped in `983b201`; the store's `Exit.side` row
   evidence updated; bytes unchanged.
2. **`SpawnRecord.type`'s comment was inverted** (`< 0x10 goes to spawn_pool_a`): `0x3B2CC`
   branches to pool A (0x3C41E, five slots) when `type >= 0x10`; `< 0x10` falls through to pool B
   (0x3C59A, **three** slots — 0x3C59A..0x3C67E is 0xE4 = 3 × 0x4C). Fixed in `983b201`; the store's
   field row and `spawn_object` row corrected, and the guide's "five slots each" (`ba41dbb`).
3. **`init_object_from_type`'s `*(u32*)definition->type_word` at `0x3B38C` read through a stale
   binding**: `a2` is reloaded with `definition->anim_list` at `0x3B37C`, so `definition @ a2` at
   its offset-0 field encoded `(a2)` while the text claimed the type word. Now `*(u32*)a2`
   (`983b201`, same words).
4. **The baseline `./verify` was red when the sitting opened** — `image at 00036DD6 (line 298):
   expected 8029 0038, actual 8029 0037`, the `channels[1]` stride of #557's closing commit
   `db1c857`. Fixed first as `8081fde`; the sibling's `ca16534` landed the same two lines while
   the sitting worked, so the sitting's commit was dropped in the rebase and the readings above
   are on `ca16534`'s tree.
5. **Compiler/notation gaps met on the way — filed as #612** ("Reverse C v2: a data symbol as an
   operand value — pointer store, cmpa bound, lea destination"): a data symbol is refused as a
   pointer store's value
   (`map_tiles_ptr = tiles_level_al;` → "'tiles_level_al' is not a register, a constant or a
   non-constant expression"; `(u32)tiles_level_a` → "array 'tiles_level_a' needs an index"), as a
   `cmpa` bound (`sr = a1 >= entity_array[9].type;` compiles to `B2F9 0003 C59A` against the
   image's `B3FC 0003 C59A`, caught only by `compile --verify`), and a bound pointer cannot be a
   `lea` destination (`lea(screen_row + 0x500, screen_row)` → "lea needs an address register").
   The four `level_setup` pointer stores and the two `spawn_object` pool bounds therefore keep
   literal addresses; that is the pass's residue, not an omission.
6. **The three workspace `lea`s stay literal** (level_render_frame `0x66010` ×2, refresh_frame
   `0x66010` ×2, scroll_left `0x63810`, scroll_right `0x6D810`): they sit outside TEXT+DATA, and a
   declaration there is refused by name — `declaration 'strip_staging' at 0x00066010 is outside
   TEXT+DATA (0x0000CB04..0x00043E4C)`. The guide's names (the strip and staging buffers) are
   the record's name for them.
7. **The store's own drift, inherited, handed to #559**: 49 placed animation-list views
   (`player_anim_idle` + 48 `anim_list_*`) have no store row, and two rows name places the C
   spells otherwise — `entity_anim_lists` @ 0x38782 (the C has the 49 views) and
   `player_type_word` @ 0x3C33A (the C has `entity_array[1].type`, and #560 owns the player).
   #559's ticket body names the animation lists, so its brief carries both.
8. **#606 landed mid-sitting**: the five `rename --store` ops ran on the CLI built at the old
   worktree sha and wrote `e4afba321531abe0.json`; the document's `derived` claim (four rows,
   body/RICK.PRG/RICK.DAT/unpacked) was already present, so the rows were merged into
   `05a43357dff2f9ab.json` by hand and the stray file removed. Under the current CLI the same
   ops land in the spool document; a re-run is a no-op. `--lint` on the merged document: 577
   names, `clean: true`.

## Traps that turned out real

The eight are now in `the-st-analysis-toolchain`'s `references/naming-passes.md` (this commit):

1. **A flag name is not a parameter name** — `x`, `z`, `v`, `c`, `n`: `u16 x @ d6` fails "'x' is a
   flag, not an operand"; the coordinate is `point_x`.
2. **A byte read of a word parameter stays raw** — `d5 = d6b;` is `move.b d6,d5`; `d5 = point_x`
   lowers to `move.w` and moves the statement's words.
3. **`lea` takes a raw address register** — `lea(screen_row + 0x500, screen_row)` fails; a plain
   pointer copy `a3 = screen_row;` works, and `lea(tilemap_buffer[256], a0)` names an array element.
4. **A data symbol in `cmpa` encodes differently** (`B2F9` against `B3FC`), and only the round trip
   catches it — keep the literal.
5. **A data symbol cannot be a pointer store's value** — the address constant stays literal.
6. **A stale binding after a register is reloaded still encodes** (`definition @ a2` at offset 0
   after `a2 = definition->anim_list`) — spell the raw register.
7. **The drift check keys on the place, not the name** — a `column` in `render_map_buffer` hid
   `draw_tilemap`'s unrowed `column @ d1`; compare `(address, location, scope)` per function body.
8. **`[until 0x0000w]` compiles on an explicit-count table** and folds the sentinel in; the
   named-sentinel convention was kept.

## What is still `d_` in the body

| declaration | what it is | owner |
|---|---|---|
| `u8 d_00038C7E[1422] @ 0x00038C7E` | the motion scripts `ObjectTypeDef.handler_arg` (+0x0A) points into; read by `generic_object_handler` | **#559** (#559's brief) |

## The bar as it stands

`the-st-software` `ba41dbb` on `the-st` `716529ad`: four `./verify` equal; store **577** names
`8fb8e49a…`, lint clean; `check-reversec` **147 ok**, `check-lowering-table` 17,
`check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh`
PASS; docs-only proof `git ls-tree -r 716529ad -- src tools tests '*.sln' | sha256sum` =
`008ceb67012b59aa1b3d69b2f4165b0bb86d5c681ff411a67ff8c24bd745126a`; `src/TheST.Machine` diff
empty. `scripts/validate.sh` not run: only the analysis project and docs changed.
