# #560 — naming pass N4: player, score, lives, high scores

> **Brief written 2026-12-27 on #559's merge (base `the-st` `1d056b97`; `the-st-software` `863f2fd`;
> host `7aecd6e9d21c`).** Ticket **#560** (map #549), assigned. Design:
> `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note; the records
> `docs/handoffs/the-st-557-after-naming-pass-n1.md`, `the-st-558-after-naming-pass-n2.md`,
> `the-st-559-after-naming-pass-n3.md` (the traps N1–N3 paid for). Every number below was
> re-taken on `863f2fd`; re-take them on the tip before quoting.

## Next ticket

**#560 — naming pass N4: player, score, lives, high scores**: the last of the four passes
**N1–N4 (#557–#560)** the structs of #556 unblocked; N1 → N2 → N3 → N4 and N3 has landed. Its
parallel alternatives are **#616** (the store's second-label row limit, a tooling slice touching
no project) and **#595** (register-alias locals in the v2 emitter). #559 landed the cast — the
entity array, the generic object and its motion scripts, the patrol families, the pickups, the
500-point items, the projectile and the dynamite, the box tests and the two tile tests — and §1
below is the measured state it leaves.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-560; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 560-naming-pass-n4 \
    /opt/data/the-st-wt/560-naming-pass-n4 origin/main
cd /opt/data/the-st-wt/560-naming-pass-n4
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
git checkout -- roms/emutos-1.4/etos256uk-reversec/   # the shared clone can be behind main
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 560-naming-pass-n4 \
    /opt/data/the-st-wt/560-naming-pass-n4-software origin/main
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"
  ANALYSIS_CLI=$CLI /opt/data/the-st-wt/560-naming-pass-n4-software/revivals/rick-dangerous/project/$p/verify \
    | python3 -c 'import json,sys; d=json.load(sys.stdin); print(d["ok"], d.get("equal"))'
done
#   all four True True (body 226 120 B image; unpacked 227 246 + 4; rickdat 99 730 + 4; rickprg 162 + 8)
rm -rf "$TMPDIR/store" && mkdir -p "$TMPDIR/store/analyses"
cp /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json "$TMPDIR/store/analyses/"
$CLI session --store "$TMPDIR/store" --lint
#   {"ok":true,"verb":"session","action":"store-lint","documents":1,"names":647,"accepted":647,"clean":true,"flagged":[]}
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | tail -1            # check-reversec PASS (147 ok)
$H check-lowering-table | tail -1      # check-lowering-table PASS (17 ok)
$H check-citations | tail -1           # check-citations PASS (15 ok)
$H check-emutos-reversible | tail -1   # emutos-reversible PASS (18 ok)
$H check-emutos-step | tail -1         # emutos-step PASS (18 ok)
bash scripts/check-layers.sh | tail -1 # layers PASS
```

`scripts/validate.sh` is not run for this ticket either (analysis-only; `src/TheST.Machine`
untouched). `--store` resolves the spool document through its `derived` rows (#606): no
`<projectId>.json`, no hand merge — if a run writes `e4afba321531abe0.json` the claim is gone.
`check-citations` (the harness row) grades the EmuTOS fixtures; the revival guide is graded by
`analysis-cli check-citations revivals/rick-dangerous/guide --project … --store …`, which #559
left clean (**219 address tokens, 0 pairs, 332 mentions, unresolved 0**).

## 1. What the tree hands you (on `the-st-software` `863f2fd`, `the-st` `1d056b97`)

The body is a v2 project whose shared records are typed and placed (#556), whose boot, screen,
input and sound names are landed (#557), whose level, exit, collision and scroll names are
landed (#558) and whose cast names are landed (#559): `./verify` is `equal: true` on all four
projects; `decl/declarations.c` is 525 lines, 301 placed declarations, **21 struct types**, 3
enums; `src/statements.c` is 4 563 statements, 132 functions, 5 491 lines; the store
`05a43357dff2f9ab.json` is **647 names**, sha256 `83666a59…`, lint clean, with its four `derived`
rows.

| bullet | the tree today |
|---|---|
| the remaining `d_` of the body | **none**: `d_00038C7E` became `motion_scripts` (1422 B, the 35 packed motion scripts) in #559; no `d_` name is left in `declarations.c` or `statements.c` |
| the 49 animation-list views | named and rowed since #559 (`player_anim_idle` at 0x38782, `anim_list_3878A` … `anim_list_38C76`), each with its evidence; the old `entity_anim_lists` row was corrected in place to `player_anim_idle` |
| the N4 function set (21) | `score_init` (13 stmts), `score_draw` (9), `score_add_bcd` (29), `highscore_name0_draw` (12), `highscore_name1_draw` (12), `highscore_name2_draw` (12), `score_panel_reset_draw` (12), `bonus_timer_stop` (2), `bonus_timer_tick` (15), `bonus_timer_handler` (4), `bonus_timer_start` (7), `bonus_timer_collect_handler` (4), `bonus_timer_finish` (10), `entity_touch_callback` (14), `player_state_reset` (20), `level_complete` (2), `player_state_save` (7), `player_state_restore` (9), `player_update_handler` (397), `player_die` (141), `player_hit_test` (36): **767 statements, 141 casts, 4 literal `lea`s, no `d_` reference** |
| `Entity` placeholders N4 reads | `field_08` (+0x08, u16) and `field_0a` (+0x0A, u16) — the 8.8 vertical-velocity / fractional-accumulator pair #559 read in `patrol_update` (init sets 0x0100/0; `player_state_reset` 0x3DB46 clears them; `player_update_handler` 0x3DCAC..0x3DFC0 uses them for the jump and the fall) |
| the literal `lea`s in the N4 set (4) | all four in `player_die`: `0x000387D2`, `0x000387C6`, `0x0003878A`, `0x000387AE` — four of the 49 animation-list views (`anim_list_387D2`, `anim_list_387C6`, `anim_list_3878A`, `anim_list_387AE`) |
| the rest of the body's literal `lea`s (19) | the screen pages `0x00078000`/`0x00070000` (5+4), the palette register `0x00FF8240` (3), the workspace buffers `0x00066010` (4), `0x00063810`, `0x0006D810`, `0x00063800`, `0x00065B00` (2), `0x00079440`, `0x00071440` — **outside TEXT+DATA** (`0x0000CB04..0x00043E4C`), refused as declarations; the two 0x65B00 uses are the saved page of `entity_update_all` and `level_briefing` |
| the stale store row that is N4's | `player_type_word` @ 0x3C33A (kind `variable`): the C spells the place `entity_array[1].type` (slot 1 of the entity array = `0x3C2EE + 0x4C`); the row is either dropped — the field row `Entity.type` at 0x3C2EE (scope `Entity`, offset 0) carries the name — or corrected in place with the slot-1 evidence; say which in the record |
| the `Entity` fields the N4 set also reads | `x`, `y`, `state` (facing), `home_x`, `home_y`, `width`, `height`, `sprite_rows`, frame/clip fields, `frame`, `frame_index`, `script_index`, `entry_frames`, `flags`, `dying`, `deadly` — named and rowed by #556/#559 |
| the spelling model already in the file | see #558/#559: `u8* masks @ a0` with `masks[d4w]`, a named parameter may be mixed with the raw register where the register is reused as scratch, `test()` takes a sized operand (`test(active)` on a named parameter fails), `lea(array[k], aN)` names an element of an `[until …]` view |
| the residue N3 left, not yours | `entities_clear`, `entity_deactivate` and `entity_update_all` are named (the last is really the sprite erase — the store row's evidence says so now); the `a2`/`a3` copy loops of `entity_update_all` (440 casts) are memory-to-memory copies and stay raw; `#612` (a data symbol as an operand value) keeps `level_setup`'s pointer stores and `spawn_object`'s pool bounds literal; `#616` (a function's second label has no row) is a store limit |

## 2. The asks, in order

### A1 — the function set this pass owns

The 21 functions above, plus the `player_type_word` store row (§1). The boundary: N1 (#557)
landed boot, screens, input, sound; N2 (#558) the level, exit, collision and scroll; N3 (#559)
the cast (entities, dispatch, objects, patrols, items, box tests). A function one of the other
passes owns is theirs; `player_hit_test` (0x3F596) is player-side and belongs here.

### A2 — the declarations and the statements

1. **`Entity.field_08` / `field_0a`**: name the 8.8 vertical velocity and its fractional
   accumulator from the body facts (`player_update_handler`'s jump/fall, `player_state_reset`,
   the same pair `patrol_update` reads), rewrite the reads as `entity_array[1].field` where a
   binding stands, add the store rows (kind `field`, scope `Entity`, offsets 0x08 / 0x0A).
   Check the struct comments against the code that writes the fields — #558 found `ExitSide`
   swapped and `SpawnRecord.type` inverted, #559 found `entity_update_all`'s name and evidence
   described a different routine.
2. **The literal `lea`s of the set (4)**: `player_die`'s four animation-list addresses become
   the views they name (`lea(anim_list_387D2, a0)` …); the other 19 stay literal and are listed
   in the record with the reason (outside TEXT+DATA).
3. **Parameters and locals**: the player's handler carries 397 statements and 37 casts —
   the bindings (`struct Entity* player @ a0` / `entity_array[1]`, the input bytes
   `ikbd_byte_after_fe`/`key_code`, the facing word, the velocity pair, the shot latches), the
   box tests' inputs (`player_hit_test`'s entity @ a0), the score routines' `a0`/`d0..d2`
   (BCD add's three bytes, `draw_padded_name`'s text/offset/count/glyph are already named in
   #557), and `bonus_timer_tick`'s BCD pair. With the v2 limits #557–#559 measured: a named
   local is not an address, a byte read of a word parameter stays raw, `test()` wants a sized
   operand, a flag name is not a parameter name.
4. **The score tables**: `highscore_table[8]` (`HighScoreEntry` 30 B), `score_digits[6]`,
   `score_bcd_hi/mid/lo`, `highscore_name0..2`, the `*_dirty` flags, `saved_x..saved_walking`,
   `bonus_timer_*` — they have placed declarations and rows; check the field comments' claims
   against `score_add_bcd`, `draw_padded_name`, `enter_high_score` and the high-score row
   draws (the guide's chapter 11 describes the bubble shift and the name entry).
5. Keep every listing comment: a function rewritten by script loses its `// 0xADDR mnemonic`
   comments and `./verify` still says equal (the statement count witness is the comment count:
   4 563 before, 4 563 after).

Every rename and retype is written through the CLI (which proves `compile --verify` equal before
writing) and lands a store row with its evidence. After **every** edit: `./verify` on `body` (and
the other three, whose diff must stay empty).

### A3 — the store and the lint

`session --store <copy> --lint` clean after each store edit; quote the name count before (647)
and after and the sha256 change. A row the pass renames is a new row — except at a place that
already carries a name, where the lint refuses a second name: correct the row in place and say
so in the record. Rows for the new parameters and locals too (kind `parameter` / `variable`,
`location` + `scope`; a flag output has no lint location form — its evidence goes in the record).
The drift check keys on the place `(address, location, scope)` per function body, never a bare
name set.

### A4 — the witness and the record, and the pass's closing state

- `./verify` equal on **all four** projects after the last edit; the body's counts before/after.
- **No unnamed literal (`d_…`) left in this pass's function set** — there is none left in the
  body; quote that.
- The gates of §0 unmoved (`check-reversec` 147, `check-lowering-table` 17, `check-citations` 15,
  `check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS);
  `git diff --stat <base> HEAD -- src/TheST.Machine` empty; the docs-only proof hash
  (`git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` before and after the docs
  commit).
- Sweep the guide (chapter 10 and 11 name the player's and the score's routines): `analysis-cli
  check-citations revivals/rick-dangerous/guide --project … --store …` resolves 0. The guide's
  HTML edition has no builder in the tree — do not claim it moved.
- Commit the migrated project in `the-st-software` (rebased over the hourly SNAPSHOT commits) and
  push; in `the-st` the record (`docs/handoffs/the-st-560-after-naming-pass-n4.md`), **the
  campaign's closing state** for #549 (the four passes' names landed, the residue that stays:
  `#612`, `#616`, the workspace literals, the raw copy loops), and the mirrored skills. File any
  compiler/CLI gap as its own ticket in the same turn; mirror the skills you edit into
  `.hermes/skills`.

## 3. The bar to reproduce

- On the #559 tip: four RD projects `./verify` equal; store 647 names, sha256 `83666a59…`, lint
  clean; `check-reversec` 147 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
  `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-layers.sh` PASS;
  `src/TheST.Machine` diff empty; the guide's `check-citations` 0 unresolved.
- After N4: the same, with the pass's names in the store and in the C and no `field_` placeholder
  left in `Entity` (the two of #560 are the only ones left in the body).

## 4. Traps

1. **A flag name is not a parameter name** (#558): `x`, `z`, `v`, `c`, `n` are the condition
   flags — `u16 x @ d6` fails "'x' is a flag, not an operand"; use `point_x`.
2. **A byte read of a word parameter stays raw** (#558): `d5 = d6b;` is `move.b d6,d5`;
   `d5 = point_x` lowers to `move.w` and moves the statement's words.
3. **`lea` takes a raw address register, not a bound pointer** (#558): a pointer copy
   `a3 = screen_row;` works, and `lea(tilemap_buffer[256], a0)` / `lea(anim_list_38826[1], a1)`
   name an array element; a store-only name (`spawn_pool_a`) is refused — spell the C view
   (`entity_array[4]`).
4. **A data symbol in `cmpa` encodes differently** (#558, #612): keep the literal bound.
5. **A stale binding after a register is reloaded still encodes** (#558): spell the raw register.
6. **An element folds by `sizeof(struct)`, not the placement stride** (#557, #606): `Entity` is
   76 = 0x4C and its stride is 76, so `entity_array[N].field` folds correctly.
7. **Offset 0 has two encodings** (#556): `e->field` at offset 0 lowers to `(An)`; an original
   `tst.w 0(a0)` is `*(u16*)(e + 0)`; a `moveq`-encoded `d0 = 0x0F;` cannot become a typed
   assignment.
8. **`test()` has no width for a named parameter** (#559): `sr = test(active)` fails "test's
   operand has no width" — keep `sr = test(d0w)`; a named parameter may be mixed with the raw
   register where the register is reused as scratch later.
9. **An `--store` rename that fails has already rewritten the C** (#559): the CLI writes the
   project then refuses the store row; check the file. A second label of one function cannot
   carry a row (#616) — the place key is `(address, location, scope)`. Both fixed by #616: the CLI
   records the row before writing the C and a local-label row anchors at the label's own address.
10. **The live store dir's stale `.show.json`** breaks `session --store <dir> --lint` — lint a
    copy; and the CLI's `--store` resolves the spool document through its `derived` rows (#606)
    — a stray `<projectId>.json` means the claim is gone.
11. **`cp -a /opt/data/the-st/roms/. roms/`** can overwrite the tracked v2 EmuTOS artifact from a
    stale shared clone (`git checkout -- roms/emutos-1.4/etos256uk-reversec/`).
12. **The curator edits the installed skills mid-session**: reconcile `diff -rq
    .hermes/skills/<name> /opt/data/skills/<name>` both ways before touching a skill and copy
    back; mirror all the `the-st-*` skills in the same docs commit. A `git reset --hard
    origin/main` in the worktree reverts the edits to tracked skill files — re-apply them after
    the reset.

## 5. Reading list

- Tickets **#557–#560** (N1–N4), **#595**, **#612**, **#616**, **#549** (map); the records
  `the-st-557-after-naming-pass-n1.md`, `the-st-558-after-naming-pass-n2.md`,
  `the-st-559-after-naming-pass-n3.md`, `the-st-556-after-shared-structs-and-tables.md`.
- `design/analysis-toolchain.md` §5.5.8–§5.5.12 and §5.5.14's **Landed (#556)** note;
  `design/reverse-c-notation.md`.
- The body project (`.../project/body`): `decl/declarations.c`, `src/statements.c`,
  `analysis/seeds.sym`; the store `05a43357dff2f9ab.json` (647 names with evidence); the guide
  `revivals/rick-dangerous/guide` (chapter 10 — the player, chapter 11 — the score, chapter 9 —
  the cast).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md` and its
  `references/naming-passes.md` (the N1–N3 traps, the CLI facts and the guide sweep),
  `the-st-game-revival/`, `the-st-disk-analysis/references/naming-with-evidence.md`.
