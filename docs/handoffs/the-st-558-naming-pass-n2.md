# #558 — naming pass N2: graphics, levels, exits, collision, scroll

> **Brief written 2026-12-27 on #557's merge (base `38134c4a`, `the-st-software` `ca16534`; host
> `7aecd6e9d21c`).** Ticket **#558** (map #549), open, unassigned. Design:
> `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note; the record
> `docs/handoffs/the-st-557-after-naming-pass-n1.md` (the traps the N1 pass paid for).

## Next ticket

**#558 — naming pass N2 (graphics, levels, exits, collision, scroll)**: the second of the four passes
**N1–N4 (#557–#560)** the structs of #556 unblocked; merge order N1 → N2 → N3 → N4. Its parallel
alternative is **#595** (register-alias locals in the v2 emitter, a compiler slice touching no
project). #557 landed the boot/screen/input/sound names and the `PsgVoice` struct — §1 below is
the measured state it leaves. The ticket's wording also names the screen flip, the palette load and
fades and the glyph and text drawing: those functions (title and attract screens, `palette_upload`,
`palette_fade_in`/`out`, `draw_glyph`, `draw_string_both`/`page`, `draw_text_at`, `flip_screen`)
were named by N1 in #557 and are not in §2's set; what remains of the ticket's list is the tilesets
and macro tiles, the map buffer and renderer, the camera scroll, the sub-screen setup, the exit
test and level transition and the collision test with its flags.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-558; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 558-naming-pass-n2 \
    /opt/data/the-st-wt/558-naming-pass-n2 origin/main
cd /opt/data/the-st-wt/558-naming-pass-n2
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/   # the shared clone can be behind main
# the project worktree: its own branch off the-st-software origin/main (db1c857)
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 558-naming-pass-n2 \
    /opt/data/the-st-wt/558-naming-pass-n2-software origin/main
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"
  ANALYSIS_CLI=$CLI /opt/data/the-st-wt/558-naming-pass-n2-software/revivals/rick-dangerous/project/$p/verify \
    | python3 -c 'import json,sys; d=json.load(sys.stdin); print(d["ok"], d.get("equal"))'
done
#   all four equal true (body 226 120 B image; unpacked 227 246 + 4; rickdat 99 730 + 4; rickprg 162 + 8)
# the store document lints clean (540 names); the live dir also holds a stale .show.json, so lint a copy:
rm -rf "$TMPDIR/store" && mkdir -p "$TMPDIR/store/analyses"
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json "$TMPDIR/store/analyses/"
$CLI session --store "$TMPDIR/store" --lint
#   {"ok":true,"verb":"session","action":"store-lint","documents":1,"names":540,"accepted":540,"clean":true}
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

## 1. What the tree hands you (on `the-st-software` `ca16534`, `the-st` `38134c4a`)

The body is a v2 project whose shared records are typed and placed (#556) and whose boot, screen,
input and sound names are landed (#557): `./verify` is `equal: true` on all four projects;
`decl/declarations.c` is 521 lines, 301 placed declarations, **20 struct types** (`PsgVoice` is
new), 3 enums; `src/statements.c` is 4 563 statements, 132 functions, 5 477 lines; the store
`05a43357dff2f9ab.json` is **540 names**, sha256 `0de5cb98…`, lint clean.

| bullet | the tree today |
|---|---|
| the store's CLI rows | **#606 landed** (`0f62e6e4`): `05a43357dff2f9ab.json` lists the four images derived from the spool (body e4afba32, RICK.PRG ab932481, RICK.DAT f5d3676b, unpacked 3401459f) as `derived` rows, so `rename --store` / `retype --store` on any of the four projects now lands its row in the spool document — no `<projectId>.json`, no hand merge. The store is 540 names, sha256 `ba5ecad9…` |
| a row whose place already carries a name | `05a43357dff2f9ab.json` holds 6 corrected-in-place rows (#557's findings): a `rename --store` on those addresses is refused by the lint's one-name-per-place rule — edit the row in place and say so |
| the 6 remaining `d_` declarations | `d_000388E6`, `d_0003890A`, `d_00038924`, `d_00038952`, `d_000389A8` (the five 0x0000 terminator words after `level_script_N_steps`, read by `level_script_step`: `cmpi.w #0,0(a1,d0.w)` — **yours**) and `d_00038C7E[1422]` (the motion scripts `ObjectTypeDef.handler_arg` points into — N3's) |
| `Entity` placeholders left | N4 reads `field_08`, `field_0a` (player state); N3 reads `field_30`, `field_3a`, `field_47`, `field_48`, `field_49`, `field_4a`; **N2 reads none** (its fields — `home_x`, `home_y`, `rect_*`, `script_index`, `entry_frames` — are named) |
| the N2 function set (20) | `level_load` (20 stmts, 1 local), `level_setup` (16, 1), `level_begin_play` (3), `level_init_draw` (3), `level_render_frame` (30), `scroll_left` (39), `scroll_right` (38), `refresh_frame` (26), `draw_tilemap` (23), `copy_screen_block` (38), `render_map_buffer` (28), `draw_tile` (42), `check_level_exit` (75, 2 locals: `struct SubScreen* sub`, `struct Exit* exit`), `tile_collision_test` (195), `rng_seed` (9), `rng_next` (11), `clear_level_tile_flags` (8, 1), `spawn_visible_objects` (19), `spawn_object` (65, 3), `init_object_from_type` (74, 3) |
| register-offset casts left in the N2 set | 35 in `tile_collision_test`, 24 in `draw_tile`, 3 in `render_map_buffer` (`a1 + 0x20/0x40/0x60`, the macro-tile rows) — the body's total is 163 (10 with a literal offset) |
| what `Entity` / the level tables already say | `struct Exit exits_0..46[until 0x00FFw]`, `struct SubScreen level_sub_screens[47]` @ 0x3920C, `struct LevelDef level_defs[5]` @ 0x3D10E, `level_script_N_steps[2,3,2,4,8]` with `level_script_N_start_x/_start_y`, `struct SpawnRecord spawn_records[523]` @ 0x39DD0, `struct ObjectTypeDef object_type_defs[75]` @ 0x39920, `tile_collision_masks`/`_b[256]`, `tilemap_buffer[1408]` @ 0x3BD6A, `unused_data_3BD0A[96]`, `scroll_x`/`scroll_delta`/`scroll_active_flag`/`scroll_strip_step`, `level_map_ptr`/`map_tiles_ptr`/`tile_mask_ptr`/`level_data_ptr`/`object_list_ptr`, `rng_state_0/1` |

## 2. The asks, in order

### A1 — the function set this pass owns

The 20 functions above (levels, exits, collision, scroll) **plus the level-script terminator words**
`d_000388E6`..`d_000389A8` and every variable, parameter and table they read. The boundary: N1 is
landed (boot, screens, input, sound); **N3 (#559)** owns the cast, dispatch and scripts
(`entities_clear`, `entity_deactivate`, `entities_clear_dirty`, `entity_update_all`,
`entity_dispatch_draw`, `generic_object_handler`, `patrol_*`, `item_*`, `pickup_handler`,
`projectile_update`, `dynamite_update`, the box tests, `entity_tile_test`, `d_00038C7E`);
**N4 (#560)** owns player, score and lives (`player_*`, `score_*`, `highscore_name*`,
`bonus_timer_*`, `level_complete`, `entity_touch_callback`). A function one of the other passes
owns is theirs.

### A2 — the declarations and the statements

1. The five terminator words: each is the 0x0000 word `level_script_step` ends on — name them
   (`level_script_N_end` or the brief's own convention, matching `level_script_N_steps`) with a
   row each, and check whether a `retype --until` on the steps table is the cleaner shape (the
   table is `struct LevelScriptEntry level_script_N_steps[2,3,2,4,8]`; the word after it is the
   sentinel).
2. The N2 set's `d_` literals: `tile_collision_test` and `entity_tile_test` read `tile_mask_ptr`
   and `tilemap_buffer` by address (35 casts each in the two functions), `scroll_left` /
   `scroll_right` / `level_render_frame` read the screen pages 0x70000/0x78000 and `scroll_delta`
   — every `lea`/`cast` that names a declared object should carry its name (the `lea` forms the
   N1 pass left: `palette_default`, `name_entry_row_0`, … are the model).
3. Parameters and locals of the N2 set: give each function its inputs and counters a role
   (`level_load(level @ d0)`, `scroll_left`'s step counter and the strip pointer,
   `draw_tilemap`/`copy_screen_block`/`draw_tile`'s source and destination pointers,
   `check_level_exit`'s exit cursor, `spawn_object`/`init_object_from_type`'s type and record
   pointers) — with the v2 limits #557 measured: a named local is **not** an address (casts and
   `dbranch` stay on the register), and a `moveq`-encoded `d0 = 0x0F;` cannot become a typed
   assignment.
4. Keep every listing comment: a function rewritten by script loses its `// 0xADDR mnemonic`
   comments and `./verify` still says equal (the statement count witness is the comment count:
   4 563 before, 4 563 after).

Every rename and retype is written through the CLI (which proves `compile --verify` equal before
writing) and lands a store row with its evidence. After **every** edit: `./verify` on `body` (and
the other three, whose diff must stay empty). `--store` resolves the spool document through its
`derived` rows (#606, landed `0f62e6e4`): a run that writes `e4afba321531abe0.json` means the claim
is gone — check `session <spool.st> --store <dir> --derive <file>` before merging by hand.

### A3 — the store and the lint

`session --store <copy> --lint` clean after each store edit; quote the name count before (540)
and after and the sha256 change. A row the pass renames is a new row — except at a place that
already carries a name, where the lint refuses a second name: correct the row in place and say so
in the record.

### A4 — the witness and the record

- `./verify` equal on **all four** projects after the last edit; the body's counts before/after.
- **No unnamed literal (`d_…`) left in this pass's function set**; quote the remaining `d_`
  declarations of the body and say which pass owns each (N3, N4, or a residue with its reason).
- The gates of §0 unmoved (`check-reversec` 138, `check-lowering-table` 17, `check-citations` 15,
  `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS);
  `git diff --stat <base> HEAD -- src/TheST.Machine` empty; the docs-only proof hash
  (`git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` before and after the docs
  commit).
- Commit the migrated project in `the-st-software` (rebased over the hourly SNAPSHOT commits) and
  push; in `the-st` the record (`docs/handoffs/the-st-558-after-naming-pass-n2.md`) and **N3's
  brief** (`the-st-559-naming-pass-n3.md`), filed with its ticket number as the file name, and
  claim #559 with `gh issue edit 559 --add-assignee @me` in the same turn.

## 3. The bar to reproduce

- On the #557 tip: four RD projects `./verify` equal; store 540 names, sha256 `0de5cb98…`, lint
  clean; `check-reversec` 138 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
  `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-layers.sh` PASS;
  `src/TheST.Machine` diff empty.
- After N2: the same, with the pass's names in the store and in the C, and no `d_` left in its
  function set.

## 4. Traps

1. **A named local is not an address** (#557): `*(u32*)(page0++)`, `*(u32*)src`,
   `dbranch(counter, …)` fail *"not an address expression"* — casts and branch counters stay on
   the register; the local names the role, and plain assignments (`blocks = 0x03E7w;`) use it.
2. **The `move_w` intrinsic is `(src, dst)`** and a typed assignment `field = *(u16*)(a0 + d0w)`
   fails *"a move into memory needs a register source"*: keep `move_w(*(u16*)(a0 + d0w),
   field)` (#557).
3. **Offset 0 has two encodings** (#556): `p->field` at offset 0 lowers to `(An)`; an original
   `tst.w 0(a0)` is `*(u16*)(p + 0)`.
4. **A `retype` on a covering view the code references by name** fails after the split (only
   casts and `uses` lists are rewritten): rename the covering first, then split — the prefix keeps
   the name (#557).
5. **`retype`/`rename` of a suffix a split has not created yet** fails by name, no side effect;
   order the splits first, the suffix renames after.
6. **`retype --struct` refuses a region crossing several declarations** — merge the covering view
   first (a text edit of `declarations.c`) and prove with `./verify`, as #556 did.
7. **The live store dir's stale `05a43357dff2f9ab.show.json`** breaks `session --store <dir>
   --lint` — lint a copy.
8. **`cp -a /opt/data/the-st/roms/. roms/`** can overwrite the tracked v2 EmuTOS artifact from a
   stale shared clone (`git checkout -- roms/emutos-1.4/etos256uk-reversec/`).
9. **The curator edits the installed skills mid-session**: reconcile `diff -rq
   .hermes/skills/<name> /opt/data/skills/<name>` both ways before touching a skill and copy back.

## 5. Reading list

- Tickets **#557–#560** (N1–N4), **#595**, **#597**, **#606** (landed), **#549**
  (map); the records `docs/handoffs/the-st-557-after-naming-pass-n1.md`,
  `the-st-556-after-shared-structs-and-tables.md`, `the-st-555-after-rick-dangerous-v2.md`.
- `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note;
  `design/reverse-c-notation.md`.
- The body project (`.../project/body`): `decl/declarations.c` (521 lines), `src/statements.c`,
  `analysis/seeds.sym`; the store `05a43357dff2f9ab.json` (540 names with evidence); the guide
  `revivals/rick-dangerous/guide` (chapters 5, 6, 8 give the level, exit and scroll prose).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`, `.hermes/skills/the-st-game-revival/`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`.
