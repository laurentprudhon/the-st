# #559 — after: naming pass N3 (the cast: entities, dispatch, objects, patrols, items, box tests)

**Verdict: met.** The 35 functions of the N3 set read the cast by name: the six `Entity`
placeholders are named (`walk_timer_reload`, `deadly`, `latched`, `on_ladder`, `dying`,
`stun_timer`), `d_00038C7E` is `motion_scripts` with the record shape `struct MotionScriptEntry`,
the 49 animation-list views each carry a store row (and the old `entity_anim_lists` row was
corrected in place to `player_anim_idle`), 10 of the 11 literal `lea`s name the object they
reach (1 stays: the workspace saved page), 7 parameters over 4 functions and 8 locals over 3,
and the N3 set has **no `d_` and 1 literal `lea` left** (casts 628 → 593). The store holds
**647 names** (577 + 70), `--lint` clean, sha256 `83666a59…`; `./verify` is `equal: true` on
**all four** projects; the gates are unmoved at the merged tip (`check-reversec` 147 ok,
`check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18,
`check-emutos-step` 18, `check-layers.sh` PASS) and `src/TheST.Machine` is untouched.

Beside the ticket: the `RICK.DAT` decompression algorithm, which the guide did not mention, is
now documented in chapter 4 with the decompiled unpacker quoted; the rickdat project's depacker
and its two helpers are named for the text; and the guide is swept clean of the old `fn_`/`sub_`
names the naming passes left behind (`analysis-cli check-citations`: 219 address tokens, 0 pairs,
332 mentions, **unresolved 0**).

Host `7aecd6e9d21c`, 2026-12-27. Base: `the-st` `bfacbdc0`, then `1d056b97` when #614 landed (the
worktree was reset to it and the readings below were re-taken there), `the-st-software` `ba41dbb`
→ `863f2fd` (rebased over the `SNAPSHOT` `5e946db`). Worktrees
`/opt/data/the-st-wt/559-naming-pass-n3` and `…-software`, branch `559-naming-pass-n3` in both.

## Commits by slice

1. **`the-st-software` `6bd8c58`** `revivals: Rick Dangerous body's N3 names — the cast (#559)` —
   the six field renames with their comments and store rows, `motion_scripts` +
   `struct MotionScriptEntry`, the 10 named `lea`s, the parameters and locals, the `Entity`
   comments that named the old `fn_`/`sub_` functions swept to the pass's names.
2. **`the-st-software` `863f2fd`** `revivals: the Rick Dangerous guide documents the RICK.DAT
   unpacker (#559)` — the rickdat project's `rick_dat_entry` / `rick_dat_unpack` /
   `unpack_refill_word` / `unpack_read_bits`, chapter 4's two new sections and the unpacker
   excerpt, the guide sweep (chapters 5, 7, 9, 10, 11), the README's counts and the HTML note.
3. the docs commit that adds this record, #560's brief and the mirrored `.hermes/skills`.

## What landed, by ask

| ask | landed | witness |
|---|---|---|
| A2.1 `motion_scripts` | `d_00038C7E` → `motion_scripts` (CLI rename, store row kind `array`): 1422 B = 35 packed motion scripts; each is 6-byte entries `(frames, dx, dy)` ended by a word `0xFFFF`; `ObjectTypeDef.handler_arg` (+0x0A) points at a script start (35 distinct starts among `object_type_defs[24..73]`); the 2-byte terminator breaks one 6-byte stride, so the block stays a `u8` view and the record shape is a new unplaced `struct MotionScriptEntry` (3 field rows, at 0x38C7E + 0/2/4) | `./verify` equal; store rows 4 |
| A2.2 49 animation lists | one store row per view (`anim_list_3878A` … `anim_list_38C76`, and `player_anim_idle` at 0x38782), kind `array`, evidence = length, first frame, extent, terminator address and every pointer that references it (`ObjectTypeDef[i].anim_list` indices, the `level_script_N_steps[k].anim_list` entries, `player_die`'s and the pass's `lea`s). The old `entity_anim_lists` row @ 0x38782 was corrected in place (name `player_anim_idle`, kind `array`, evidence naming the 49-row supersession) — the lint's one-name-per-place rule | `./verify` equal; store rows 48 new + 1 corrected |
| A2.3 literal `lea`s | 11 measured in the set (the brief said 12): 10 named — `entity_handler_table` (entity_dispatch_draw), `anim_list_387DE` and `anim_list_38826[1]` (dynamite_update), `anim_list_38826[1]` (pickup_handler), `anim_list_38856` / `3886A` / `3887E` (patrol_update), `tilemap_buffer` ×2 (projectile_obstacle_test, entity_tile_test), `entity_array[4]` (entity_overlap_test — `spawn_pool_a` is a store-only name and is refused as a symbol). **1 stays**: `lea(0x00065B00, a2)` in entity_update_all — the saved screen page in the workspace, outside TEXT+DATA | `./verify` equal; no literal `lea` left in the set but that one |
| A2.4 parameters and locals | params: `entity_box_test(point_x @ d1, point_y @ d2)`, `projectile_obstacle_test(point_x @ d6, point_y @ d7)`, `patrol_update(phase @ d0)`, `entity_tile_test(point_x @ d6, point_y @ d7)`; locals: `active`/`point_x`/`point_y` @ d0/d1/d2 in `shot_box_test` and `projectile_box_test`, `masks @ a0` / `tiles @ a1` in `entity_tile_test` (74 `*(u8*)(a0 + d4w)` casts → `masks[d4w]`, the `tile_collision_test` model) | `./verify` equal each; 7 `parameter` + 8 `variable` rows |
| A2.5 the six `Entity` placeholders | `field_30` → `walk_timer_reload`, `field_3a` → `deadly`, `field_47` → `latched`, `field_48` → `on_ladder`, `field_49` → `dying`, `field_4a` → `stun_timer` (CLI `rename --scope Entity`, then the six field rows corrected in place; the struct comments rewritten from the code that writes them) | `./verify` equal; 6 field rows |
| A2.6 the comments | every edit was in place (the local declarations are new lines: 5 483 → 5 491 lines); `// 0x…` on all 4 563 statements before and after | the counts below |
| A3 the store | 577 → **647** names (70 new: `motion_scripts` 1, animation lists 48, `MotionScriptEntry` fields 3, parameters 7, locals 8, rickdat 3), 6 field rows + 1 region row corrected in place, `entity_update_all`'s evidence corrected; lint `647 accepted, clean: true` | `--lint` |

`entity_update_all` (0x3C878) was kept under its name (the brief's own list uses it) but its
store evidence was wrong ("running each active entity movement/collision/render"): the body is
the **erase** — it walks the entity array and copies the saved page rows (`0x65B00` + the slot's
page offset, 16 or 20 bytes a row at a 160-byte screen stride) back over the page for every slot
whose page flags bit 0 is set, before `entity_dispatch_draw` draws the new frame. The evidence
now says so and names the misfit; a rename would touch the book's vocabulary and was left to a
follow-on.

## The witnesses

| witness | before (#558 tip, `ba41dbb`) | after (`863f2fd`) |
|---|---|---|
| `body ./verify` | equal, 226 120 B | equal, 226 120 B |
| `unpacked` / `rickdat` / `rickprg` `./verify` | equal | equal |
| `decl/declarations.c` | 520 lines, 301 placed, 20 structs, 3 enums | 525 lines, 301 placed, **21 structs**, 3 enums |
| `src/statements.c` | 5 483 lines, 4 563 statements, 132 functions | 5 491 lines, 4 563 statements, 132 functions |
| casts, N3 set (35 functions) | 628 | **593** (entity_tile_test 73 → 3) |
| literal `lea`s, N3 set | 11 | **1** (0x65B00) |
| `d_` names in the body | 1 (`d_00038C7E`) | **0** |
| casts, whole body | 1 219 | 1 184 |
| store names / sha256 | 577 / `8fb8e49a…` | **647** / `83666a59…`, lint clean |
| store kind histogram | 133 function, 152 field, 118 variable, 53 data, 53 array, 48 table, 3 trap, 15 parameter, 1 struct, 1 label | 135 function, 155 field, 126 variable, 52 data, 103 array, 48 table, 3 trap, 22 parameter, 2 label, 1 struct |
| `check-reversec` / `check-lowering-table` / `check-citations` | 147 / 17 / 15 | 147 / 17 / 15 (re-taken on `1d056b97`) |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |
| guide `analysis-cli check-citations` | 25 unresolved (old `fn_`/`sub_` names, region names, 2 addresses) | **0** (219 tokens, 332 mentions) |
| docs-only proof `git ls-tree -r 1d056b97 -- src tools tests '*.sln' \| sha256sum` | — | `c1b1e1acb744f43179ad7b1d2060569332b358a2a1f143d245de8b3d60712984` (unchanged by this docs commit; `008ceb67…` was the hash on `bfacbdc0`, before #614 moved `src/`) |

The ticket's sharpest proof is the round trip on the six field renames and the 10 `lea`s: every
`entity->field` read of six words across every function, and ten literal addresses, became
named forms and the 226 120 bytes, the 4 563 statements and the 132 function heads did not
move — a wrong offset or width would have named one word at one instruction.

## The `RICK.DAT` question — the decompression algorithm

**There is one, and the guide did not mention it.** `RICK.DAT` (99 762 B, sha256 `f5d3676b…`) is
not the loader: it is a **packed** GEMDOS program (TEXT 99 730 B, no DATA, `absflag` $FFFF), a
packer stub plus a compressed stream. The stub (`rick_dat_entry`, 0x0157F0) prints the Packer's
banner, switches to supervisor mode, calls the unpacker (`rick_dat_unpack`, 0x015956) and then
slides the unpacked program down and jumps into it. The unpacker is the Medway Boys / Zippy
algorithm, decompiled in `project/rickdat` (the project already had it; its functions were
`sub_00015956` and two labels):

- the stream is read **backwards** from the end of TEXT; its last three longwords are the
  unpacked length (227 278), a seed and the first bit word;
- bits are consumed LSB-first (`lsr.l #1` into the carry), the word refilled by
  `unpack_refill_word` (`move.w #$10,ccr; roxr.l #1` — bit 31 becomes a sentinel); the `d5` seed
  is XORed into every word and never read (a decoy);
- four token families: literal run (3-bit count + 1 byte), 2-byte copy (8-bit distance), 2-bit
  selector → 3/4-byte copy with a 9/10-bit distance, a length + 12-bit distance copy, or a
  count + 9 literal run;
- copies walk the destination pointer down a byte at a time from a distance into the already
  written bytes (overlapping copies repeat patterns); stops when the write pointer crosses the
  start it was given.

The claim was verified from the file alone: the analysis workspace's `work/depack-rick.py`
implements the same algorithm and unpacks `RICK.DAT` (extracted from the rickdat project's
manifest) into the 227 278-byte PRG with sha256
`3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7` — byte for byte the image of
`project/unpacked` (the loader the guide was describing all along). The book now says so: chapter
4 has `## The packed game: RICK.DAT`, `## The unpacker: how RICK.DAT becomes the loader` (the
algorithm in words and bullets) and `## The loader` (what used to be the packed-game section),
with the unpacker quoted verbatim from the reversible C.

## What the session found beside the ticket

1. **The guide was stale after the naming passes** — 25 unresolved citations (chapter 9's
   `fn_03e646` … `fn_03ed48`, `sub_0003F0E0`, `sub_0003EC44`, chapter 11's `sub_0003F0E0`,
   chapter 5's five region names `sound_engine_state`, `highscore_text`, `gameplay_state`,
   `score_state`, `saved_player_state`, chapter 10's `saved_player_state`, chapter 7's two
   addresses inside `screen_base`). Fixed in `863f2fd`: the names are the pass's own, the
   chapter 9 `patrol_handler_0` and chapter 7 `flip_screen` excerpts are the current reversible
   C (`analysis-cli excerpt`), the chapter 5 rows name the symbols the C carries. The guide's
   HTML edition (built 2026-12-22) is **not** regenerated — no builder is in the tree — and the
   README says so.
2. **The brief said 12 literal `lea`/casts in the set; the tree has 11 `lea` literals** (10 named,
   1 stays). Recorded rather than padded.
3. **A literal `lea` to a store-only name is refused**: `lea(spawn_pool_a, a1)` → `unknown label
   or symbol 'spawn_pool_a'` (`spawn_pool_a` is a store row, not a C declaration); `lea(entity_array[4], a1)`
   is the C view.
4. **`test()` has no width for a named parameter**: `u16 active @ d0` with `sr = test(active)` →
   `test's operand has no width`; so the box-test locals stop at `point_x`/`point_y` and d0 stays
   raw `test(d0w)`.
5. **Filed #616** (fixed there): a function's second label could not carry a store row — the place
   key is `address|location|scope` and a label row anchored at the function address with no location;
   `unpack_read_bits` is named in the C (rickdat) and rode in `unpack_refill_word`'s row. The
   `--store` rename also rewrote the project before the store refused. #616 anchors a local-label
   row at the label's own address (scope = the function), corrects `unpack_refill_word`'s row to
   `00015A0A`, records `unpack_read_bits` at `00015A16`, and records the row before writing the C.
6. **`entity_update_all`'s name and evidence did not match the body** (the erase, see above); the
   evidence is corrected, the name kept and the misfit recorded.
7. **The #558 mirrored-skill edits never reached `main`**: `.hermes/skills/the-st-analysis-toolchain/references/naming-passes.md`
   at `bfacbdc0` lacked the #558 additions (the installed `/opt/data/skills` copy had them — the
   `git reset --hard` trap of `landing-the-branch.md`). This commit carries them again plus the
   #559 lessons.

## Traps that turned out real

Recorded in `the-st-analysis-toolchain`'s `references/naming-passes.md` (this commit):

1. `rename --scope Entity <field>` works for struct fields (rewrites every `x->field`, reports
   `address 0` → run without `--store`, correct the `field` row in place).
2. An unplaced `struct` (a record shape for a `u8` view) compiles; add its field rows at the
   view's first address + offset.
3. A `lea` destination must be a C symbol (store-only names refused); `lea(view[k], aN)` works on
   an `[until …]` view.
4. `test()` takes a sized operand (`test(active)` fails); a named parameter may be mixed with
   the raw register where it is later reused as scratch; `cmp_b(2, phase)` on a `u8` parameter works.
5. An `--store` rename that fails has already rewritten the C; the second label of one function
   cannot carry a row (both fixed by #616: the row is recorded before the write, and a local-label
   row anchors at the label's own address with the function as scope).
6. After the pass, sweep the guide (`analysis-cli check-citations`) and replace stale excerpts
   with `analysis-cli excerpt`; the guide's HTML has no builder.

## What is still `d_` in the body

None. `motion_scripts` (was `d_00038C7E`) was the last; the body's placed declarations carry
names, and the remaining literal addresses are the 19 `lea`s in the workspace/hardware/pages
(outside TEXT+DATA), the `level_setup` pointer stores and `spawn_object`'s pool bounds (#612),
and the raw copy loops of `entity_update_all` (440 casts over a2/a3).

## The bar as it stands

`the-st-software` `863f2fd` on `the-st` `1d056b97`: four `./verify` equal; store **647** names
`83666a59…`, lint clean; `check-reversec` **147 ok**, `check-lowering-table` 17,
`check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh`
PASS; guide `check-citations` 219 tokens / 332 mentions / 0 unresolved; docs-only proof
`git ls-tree -r 1d056b97 -- src tools tests '*.sln' | sha256sum` =
`c1b1e1acb744f43179ad7b1d2060569332b358a2a1f143d245de8b3d60712984` (the same on this commit's
tree; the tree moved when #614 landed, before the docs commit); `src/TheST.Machine` diff
empty. `scripts/validate.sh` not run: only the analysis project, the revival files and docs
changed.
