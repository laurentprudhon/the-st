# #559 — naming pass N3: the cast (enemies, objects, dispatch, scripts)

> **Brief written 2026-12-27 on #558's merge (base `716529ad`, `the-st-software` `ba41dbb`; host
> `7aecd6e9d21c`).** Ticket **#559** (map #549), open, unassigned. Design:
> `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note; the record
> `docs/handoffs/the-st-558-after-naming-pass-n2.md` (the traps N2 paid for). Every number below
> was re-taken on `716529ad`; re-take them on the tip before quoting.

## Next ticket

**#559 — naming pass N3: the cast (enemies, objects, dispatch, scripts)**: the third of the four
passes **N1–N4 (#557–#560)** the structs of #556 unblocked; merge order N1 → N2 → N3 → N4. Its
parallel alternative is **#595** (register-alias locals in the v2 emitter, a compiler slice
touching no project). #558 landed the level, exit, collision and scroll names and the script
terminators — §1 below is the measured state it leaves.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-559; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 559-naming-pass-n3 \
    /opt/data/the-st-wt/559-naming-pass-n3 origin/main
cd /opt/data/the-st-wt/559-naming-pass-n3
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/   # the shared clone can be behind main
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 559-naming-pass-n3 \
    /opt/data/the-st-wt/559-naming-pass-n3-software origin/main
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"
  ANALYSIS_CLI=$CLI /opt/data/the-st-wt/559-naming-pass-n3-software/revivals/rick-dangerous/project/$p/verify \
    | python3 -c 'import json,sys; d=json.load(sys.stdin); print(d["ok"], d.get("equal"))'
done
#   all four True True (body 226 120 B image; unpacked 227 246 + 4; rickdat 99 730 + 4; rickprg 162 + 8)
rm -rf "$TMPDIR/store" && mkdir -p "$TMPDIR/store/analyses"
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json "$TMPDIR/store/analyses/"
$CLI session --store "$TMPDIR/store" --lint
#   {"ok":true,"verb":"session","action":"store-lint","documents":1,"names":577,"accepted":577,"clean":true,"flagged":[]}
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | tail -1            # check-reversec PASS (147 ok)
$H check-lowering-table | tail -1      # check-lowering-table PASS (17 ok)
$H check-citations | tail -1           # check-citations PASS (15 ok)
$H check-emutos-reversible | tail -1   # emutos-reversible PASS — coverage, the symbol-named project, both round trips equal to the 262 144-byte image, the init directory, the tampered statement reported
$H check-emutos-step | tail -1         # emutos-step PASS — the project's address/line bijection, the PC projected to its EmuTOS statement, and a step across a trap entry into TOS
bash scripts/check-layers.sh | tail -1 # layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host
```

`scripts/validate.sh` is not run for this ticket either (analysis-only; `src/TheST.Machine`
untouched). `--store` resolves the spool document through its `derived` rows (#606, landed
`0f62e6e4`): no `<projectId>.json`, no hand merge — if a run writes `e4afba321531abe0.json` the
claim is gone; check `session <spool.st> --store <dir> --derive <file>` before merging. A
compiler or CLI gap the pass hits is a finding to file (as #558 filed #612), or the ticket's own
slice with its check — say which in the record.

## 1. What the tree hands you (on `the-st-software` `ba41dbb`, `the-st` `716529ad`)

The body is a v2 project whose shared records are typed and placed (#556), whose boot, screen,
input and sound names are landed (#557) and whose level, exit, collision and scroll names are
landed (#558): `./verify` is `equal: true` on all four projects; `decl/declarations.c` is 520
lines, 301 placed declarations, **20 struct types**, 3 enums; `src/statements.c` is 4 563
statements, 132 functions, 5 483 lines; the store `05a43357dff2f9ab.json` is **577 names**, sha256
`8fb8e49a…`, lint clean, with its four `derived` rows.

| bullet | the tree today |
|---|---|
| the remaining `d_` of the body | `u8 d_00038C7E[1422] @ 0x00038C7E` — **not a residue**: the motion scripts `ObjectTypeDef.handler_arg` (+0x0A) points into (0x39AAA → 0x38C7E, 0x39ABA → 0x38C98, …), read by `generic_object_handler` — **yours** |
| the animation lists | 49 placed views with **no store row**: `u32 player_anim_idle[until 0xFFFFFFFFl]` @ 0x38782 and 48 `u32 anim_list_XXXX[until 0xFFFFFFFFl]` @ 0x3878A .. 0x38C76; the store row **`entity_anim_lists`** @ 0x38782 (kind `data`) names the region the #555/#556 split turned into those 49 views — the ticket body names "the animation lists", so they and that row are this pass's |
| a stale row that is not yours | `player_type_word` @ 0x3C33A (kind `variable`): the C spells the place `entity_array[1].type`; that is the player's slot (#560) — leave it, name it in the record |
| the N3 function set (35) | `entities_clear` (11 stmts), `entity_deactivate` (11), `entities_clear_dirty` (10), `entity_update_all` (347), `entity_dispatch_draw` (290), `generic_object_handler` (152), `patrol_handler_0..11` (7/7/4/7/7/4/7/7/4/7/7/4), `patrol_update` (238), `patrol_hit` (12), `item_handler_0..3` (3 each), `item_update` (22), `pickup_handler` (38), `projectile_update` (18), `dynamite_update` (69), `shot_box_test` (7), `projectile_box_test` (12), `entity_box_test` (22), `blast_box_test` (31), `projectile_obstacle_test` (35), `entity_overlap_test` (58), `entity_tile_test` (148): **1 615 statements, 628 casts, 12 literal `lea`/cast, 0 `d_` references** |
| `Entity` placeholders N3 reads | `field_30` (1 function), `field_3a` (3), `field_47` (1), `field_48` (1), `field_49` (2), `field_4a` (1); `field_08` and `field_0a` are #560's (player state) |
| `Entity` / table shapes already declared | `struct Entity entity_array[until 0xFFFFw] @ 0x3C2EE` (76 B, 13 records + the 0xFFFF terminator word — slots 4..8 `spawn_pool_a`, 9..11 `spawn_pool_b`, 12 the scripted slot), `struct ObjectTypeDef object_type_defs[75] @ 0x39920`, `struct SpawnRecord spawn_records[523] @ 0x39DD0`, `struct LevelScriptEntry level_script_N_steps`, `entity_handler_table[74] @ 0x3C6CC`, `entity_sprite_frames[256] @ 0x1DBDA`, `dead_clear_drawn_flags[14] @ 0x3C7F4` (the unreached `bclr` fragment #557 kept as a view) |
| the N2 spelling model already in the file | `u8* masks @ a0` with `masks[d4w]`, `u32* column @ a1` with `column[0]/[8]/[16]/[24]`, `u8* screen @ a3` with `screen[0]/[2]/[4]/[6]`, `a3 = screen_row;`, `lea(tilemap_buffer[256], a0)`, `lea(entity_array[4], a1)`, `dbranch(rows, …)`; the workspace/page `lea`s 0x63810 / 0x66010 / 0x6D810 stay literal (outside TEXT+DATA: a declaration there is refused, "outside TEXT+DATA (0x0000CB04..0x00043E4C)") |
| the residue N2 left, not yours | `level_setup`'s four pointer stores (`map_tiles_ptr = 0xEC0A` …) and `spawn_object`'s two pool bounds (`a1 >= 0x3C59A`, `a3 == 0x3C67E`) keep literal addresses: a data symbol is refused as a value / in `cmpa` (#612) |

## 2. The asks, in order

### A1 — the function set this pass owns

The 35 functions above (the dispatch and draw of the entity array, the generic object and its
motion script, the patrol families and the shared brain, the pickups and the items, the two
projectile scripts and the blast, the box tests and the two tile tests), **plus**
`d_00038C7E[1422]` and its entries, **plus the 49 animation-list views and the `entity_anim_lists`
row**. The boundary: N1 (#557) landed boot, screens, input, sound; N2 (#558) landed the level,
exit, collision and scroll set (its `tile_collision_test` is the model for `entity_tile_test`);
**N4 (#560)** owns player, score and lives (`player_*`, `score_*`, `highscore_name*`,
`bonus_timer_*`, `level_complete`, `entity_touch_callback`). A function one of the other passes
owns is theirs.

### A2 — the declarations and the statements

1. **The motion scripts `d_00038C7E`**: read `generic_object_handler` and the pointers into the
   block (`ObjectTypeDef.handler_arg` +0x0A, 0x39AAA → 0x38C7E …); name the block and its record
   shape (a typed `struct` if the handler steps it in records, or a named view if not), with
   rows. If it is a list of records, `[until …]` is only right where the terminator is in the
   image — measure the bytes first.
2. **The 49 animation lists**: one store row per view (kind `array`/`data`, the extent's own
   bytes, the pointer table that references it — `ObjectTypeDef.anim_list` +0x06,
   `LevelScriptEntry.anim_list`, `Entity.anim_list`), and correct or supersede the
   `entity_anim_lists` row in place (its evidence names a region the C no longer has). The
   first longword of each list is the frame the entity shows (`init_object_from_type`
   0x3B38C), so a view's address or first frame is evidence — the body fact, not a guess.
3. **The literal `lea`/casts in the set (12)**: map each to the declared object it names (the
   entity slots, `spawn_records`, `entity_handler_table`, the script offsets) or to the
   workspace offset that stays literal; list the ones that stay, where and why.
4. **Parameters and locals**: the box tests' inputs (`d0/d1/d2` point and `entity @ a0`),
   `entity_update_all`'s and `entity_dispatch_draw`'s bindings (`struct Entity* entity @ aN`,
   the handler-table index, the frame cursor) — these two carry 446 and 45 casts and are the
   bulk; `generic_object_handler`'s motion-script cursor and flags; `patrol_update`'s counters
   and the `patrol_handler_N` phase; `pickup_handler`'s latches; `entity_tile_test`'s
   `masks @ a0` / `tiles @ a1` and `masks[d4w]` (the `tile_collision_test` model). With the v2
   limits #557 and #558 measured: a named local is not an address (casts and `dbranch` on the
   register — though `dbranch(rows, …)` on a word binding worked in N2), a byte read of a word
   parameter stays raw (`d5 = d6b;`), a flag name (`x`/`z`/`v`/`c`/`n`) is not a parameter name.
5. **The `Entity` placeholders the set reads** (`field_30`, `field_3a`, `field_47`, `field_48`,
   `field_49`, `field_4a`): name each from its body fact, rewrite the reads as `e->field` where
   a binding stands, and add the store rows; the struct comments' claims are checkable — #558
   found `ExitSide` swapped and `SpawnRecord.type` inverted, so check each comment against the
   code that writes the field.
6. Keep every listing comment: a function rewritten by script loses its `// 0xADDR mnemonic`
   comments and `./verify` still says equal (the statement count witness is the comment count:
   4 563 before, 4 563 after).

Every rename and retype is written through the CLI (which proves `compile --verify` equal before
writing) and lands a store row with its evidence. After **every** edit: `./verify` on `body` (and
the other three, whose diff must stay empty).

### A3 — the store and the lint

`session --store <copy> --lint` clean after each store edit; quote the name count before (577)
and after and the sha256 change. A row the pass renames is a new row — except at a place that
already carries a name, where the lint refuses a second name: correct the row in place and say so
in the record. Rows for the new parameters and locals too (kind `parameter` / `variable`,
`location` + `scope`; a flag output has no lint location form — its evidence goes in the record).
The drift check keys on the place `(address, location, scope)` per function body, never a bare
name set — #558's `column` in `render_map_buffer` hid `draw_tilemap`'s unrowed `column @ d1`.

### A4 — the witness and the record

- `./verify` equal on **all four** projects after the last edit; the body's counts before/after.
- **No unnamed literal (`d_…`) left in this pass's function set**; quote the remaining `d_`
  declarations of the body and say which pass owns each (N4, or a residue with its reason).
- The gates of §0 unmoved (`check-reversec` 147, `check-lowering-table` 17, `check-citations` 15,
  `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS);
  `git diff --stat <base> HEAD -- src/TheST.Machine` empty; the docs-only proof hash
  (`git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` before and after the docs
  commit).
- Commit the migrated project in `the-st-software` (rebased over the hourly SNAPSHOT commits) and
  push; in `the-st` the record (`docs/handoffs/the-st-559-after-naming-pass-n3.md`) and **N4's
  brief** (`the-st-560-naming-pass-n4.md`), filed with its ticket number as the file name, and
  claim #560 with `gh issue edit 560 --add-assignee @me` in the same turn. File any compiler/CLI
  gap as its own ticket in the same turn; mirror the skills you edit into `.hermes/skills`.

## 3. The bar to reproduce

- On the #558 tip: four RD projects `./verify` equal; store 577 names, sha256 `8fb8e49a…`, lint
  clean; `check-reversec` 147 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
  `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-layers.sh` PASS;
  `src/TheST.Machine` diff empty.
- After N3: the same, with the pass's names in the store and in the C, the 49 animation-list
  rows landed, and no `d_` left in its function set (and none left in the body if
  `d_00038C7E` is named).

## 4. Traps

1. **A flag name is not a parameter name** (#558): `x`, `z`, `v`, `c`, `n` are the condition
   flags — `u16 x @ d6` fails "'x' is a flag, not an operand"; use `point_x`.
2. **A byte read of a word parameter stays raw** (#558): `d5 = d6b;` is `move.b d6,d5`;
   `d5 = point_x` lowers to `move.w` and moves the statement's words.
3. **`lea` takes a raw address register, not a bound pointer** (#558): `lea(screen_row + 0x500,
   screen_row)` fails "lea needs an address register"; a pointer copy `a3 = screen_row;` works,
   and `lea(tilemap_buffer[256], a0)` names an array element.
4. **A data symbol in `cmpa` encodes differently** (#558, #612): `sr = a1 >=
   entity_array[9].type;` compiles to `B2F9 0003 C59A` where the image has `B3FC 0003 C59A`;
   `entity_array[9]` alone is refused ("element type 'struct Entity' is 76 bytes"). Keep the
   literal bound. A data symbol is also refused as a pointer store's value.
5. **A stale binding after a register is reloaded still encodes** (#558): after `a2 =
   definition->anim_list;` the cast `*(u32*)definition->type_word` still resolved through
   `definition @ a2` at offset 0 — spell the raw register (`*(u32*)a2`).
6. **An element folds by `sizeof(struct)`, not the placement stride** (#557, #606): `channels[1]`
   on the 33-byte `PsgChannel` at a 0x22 stride landed a byte low; `Entity` is 76 = 0x4C and its
   stride is 76 (13 records to the 0xFFFF word at 0x3C6CA), so `entity_array[N].field` folds
   correctly — a *new* struct with a gap byte is the case that bites.
7. **Offset 0 has two encodings** (#556): `e->field` at offset 0 lowers to `(An)`; an original
   `tst.w 0(a0)` is `*(u16*)(e + 0)`. A `moveq`-encoded `d0 = 0x0F;` cannot become a typed
   assignment.
8. **The live store dir's stale `.show.json`** breaks `session --store <dir> --lint` — lint a
   copy; and the CLI's `--store` resolves the spool document through its `derived` rows (#606)
   — a stray `<projectId>.json` means the claim is gone.
9. **`cp -a /opt/data/the-st/roms/. roms/`** can overwrite the tracked v2 EmuTOS artifact from a
   stale shared clone (`git checkout -- roms/emutos-1.4/etos256uk-reversec/`).
10. **The curator edits the installed skills mid-session**: reconcile `diff -rq
    .hermes/skills/<name> /opt/data/skills/<name>` both ways before touching a skill and copy
    back; mirror all the `the-st-*` skills in the same docs commit.

## 5. Reading list

- Tickets **#557–#560** (N1–N4), **#595**, **#597**, **#604** (frameless stack parameters, landed
  mid-#558), **#606** (landed), **#612** (data symbol as an operand value, filed by #558), **#549**
  (map); the records `docs/handoffs/the-st-557-after-naming-pass-n1.md`,
  `the-st-558-after-naming-pass-n2.md`, `the-st-556-after-shared-structs-and-tables.md`,
  `the-st-555-after-rick-dangerous-v2.md`.
- `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note;
  `design/reverse-c-notation.md`.
- The body project (`.../project/body`): `decl/declarations.c`, `src/statements.c`,
  `analysis/seeds.sym`; the store `05a43357dff2f9ab.json` (577 names with evidence); the guide
  `revivals/rick-dangerous/guide` (chapter 9 — the cast, chapter 3 — the walkthrough's enemy and
  item names, chapter 5's table).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md` and its
  `references/naming-passes.md` (the N1, N2 traps and the `--store` rule), `the-st-game-revival/`,
  `the-st-disk-analysis/references/naming-with-evidence.md`.
