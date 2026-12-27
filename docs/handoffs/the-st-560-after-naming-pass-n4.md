# #560 — after: naming pass N4 (the player, the score, the lives, the high scores)

**Verdict: met.** The 21 functions of the N4 set read the player and the score by name: the two
last `Entity` placeholders are `y_velocity` and `y_fraction`, `player_die`'s four literal `lea`s
are the four animation lists they reach, `bonus_timer_tick`'s two misnamed `lea`s name the BCD
pair they walk, one parameter (`score_add_bcd(amount @ d0)`) and 31 locals landed, and the
literal writes to `player_moving` / the word test of `game_over_flag` became the symbols. The
shipped high-score table was read wrong before this sitting: its digits are `008000`..`001000`
(8 000..1 000 points), not 800 000..100 000 — the `HighScoreEntry` comments, the guide's chapters
2 and 11 and the README are corrected. `./verify` is `equal: true` on **all four** projects; the
store holds **678 names** (647 + 32 new − 1 retired), `--lint` clean, sha256 `5a25d38d…` (was
`83666a59…`); the gates are unmoved (147 / 17 / 15 / 18 / 18, `check-layers.sh` PASS),
`src/TheST.Machine` is untouched, and the guide's `check-citations` resolves **0** (219 address
tokens, 0 pairs, 330 mentions). Filed **#620** (a struct field plus a constant is not an address
term).

Host `7aecd6e9d21c`, 2026-12-27. Base: `the-st` `3a03696f` (the merge of #559; the brief's figures
were re-taken on `1d056b97`, its own base), `the-st-software` `863f2fd` → `c7e942b` (fast-forwarded
onto `main`). Worktrees `/opt/data/the-st-wt/560-naming-pass-n4` and `…-software`, branch
`560-naming-pass-n4` in both.
**Landed as `7d13969d`** (PR #621, merged over #618's `7ed16f55`): the branch merge `041f05db`
and the merged tip share the `ls-tree` hash over `src tools tests '*.sln'`
`9d41c4fdc8f1b25a213de4561b9c80cdf26a9b38825877b62ae7c6578fa479a7`, equal to main before the
merge (`7ed16f55`) — the landing moved no source; the docs commit `68c16dbf` left the base's own
`c1b1e1ac…` (above `3a03696f`) unchanged. The gates were re-taken on the merged tree: four
`./verify` equal, `check-reversec` 147, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS, guide `0`
unresolved.

## Commits by slice

1. **`the-st-software` `c7e942b`** `revivals: Rick Dangerous body's N4 names — the player, the
   score, the lives, the high scores (#560)` — the two field renames and their comments (and the
   `SpawnRecord` comments still naming `field_3a`/`field_4a`), the four `lea`s, the two
   `bonus_timer_tick` `lea`s, the parameter and the 31 locals, the `player_moving[0]` /
   `game_over_flag` spellings, the `HighScoreEntry` comment correction, the guide sweep
   (chapters 2, 5, 9, 11) and the README's counts.
2. the docs commit that adds this record, the map's closing-state comment for #549 and the
   mirrored `.hermes/skills` (the N4 lessons in `naming-passes.md`; the installed copies'
   `#614`/`#618`/`#559` skill text carried back into the repo's copies, which were behind).

## What landed, by ask

| ask | landed | witness |
|---|---|---|
| A2.1 the `Entity` placeholders | `field_08` → `y_velocity` (+0x08, 8.8 vertical velocity: 0x0100 standing at init 0x3B434; gravity +0x80 a frame clamped at 0x0800 0x3DD34; impulses 0xFE00/0xFA80/0xF800, the ladder hang bounce 0x00FE − v, death 0xFD00; `patrol_update` adds 0xC4 a frame 0x3F11E) and `field_0a` → `y_fraction` (+0x0A, low word of the 16.16 vertical-position accumulator that the swap dance builds and stores back; its high byte cleared at init 0x3B430 and by `player_state_reset` 0x3DB4E). Both `field` rows corrected in place (same place key); `SpawnRecord`'s `flags`/`pos_y` comments swept from `field_3a`/`field_4a` to `deadly`/`stun_timer` | `./verify` equal; no `field_` placeholder left in the C |
| A2.2 the literal `lea`s of the set (4) | `player_die`: `lea(0x000387D2, a0)` → `anim_list_387D2`, `387C6` → `anim_list_387C6`, `3878A` → `anim_list_3878A`, `387AE` → `anim_list_387AE` (all four `uses` lists extended). `bonus_timer_tick`: `lea(bonus_timer_step_bcd, a0)` → `lea(bonus_timer_value + 2, a0)` and `lea(bonus_timer_stop, a1)` → `lea(bonus_timer_step_bcd + 2, a1)` (the old names pointed the walks at the wrong bases; `bonus_timer_stop` dropped from `uses`). The other **19** literal `lea`s of the body stay (the screen pages `0x78000`/`0x70000` ×5, the palette `0xFF8240` ×3, the workspace buffers `0x66010` ×4, `0x63810`, `0x6D810`, `0x63800`, `0x65B00` ×2, `0x79440`, `0x71440`) — outside TEXT+DATA, refused as declarations | `./verify` equal; 0 literal `lea`s left in the N4 set (4 → 0), 19 in the body |
| A2.3 parameters and locals | parameter: `score_add_bcd(u32 amount @ d0)` (the BCD addend stored to `score_work_area`). locals: `digit @ d1` (`score_add_bcd`, the nibble scratch of all three unpack groups); `text @ a0`, `offset @ d0` (`score_draw`); `text @ a0`, `offset @ d0`, `count @ d1`, `glyph @ d2` (`highscore_name0/1/2_draw`); `value_end @ a0`, `step_end @ a1` (`bonus_timer_tick`); `callback @ a2` (`bonus_timer_handler`, `bonus_timer_collect_handler`); `point_x @ d0`, `point_y @ d1`, `callback @ a2` (`entity_touch_callback`); `joy_byte @ d0`, `next_x @ d2`, `next_y @ d3` (`player_update_handler`); `frames @ a0`, `next_x @ d2`, `frame_index @ d4` (`player_die`); `box_w @ d1`, `box_h @ d2`, `coord @ d0` (`player_hit_test`). The 14 literal `player_moving` writes/bit-ops and the three tests in `player_die` read `player_moving[0]`, `entity_touch_callback`'s word test reads `*(u16*)game_over_flag`; `uses` lists updated to match | `./verify` equal; 1 `parameter` + 31 `variable` rows; casts in the N4 set 82 → 65 |
| A2.4 the score tables | `HighScoreEntry`'s comments checked against `score_add_bcd`, `draw_padded_name`, `enter_high_score`, `draw_attract_screen`, `draw_highscore_row`: the six score glyphs sit at +0x02..+0x07, `score_high` (+0x02 word) is digits 0..1 and `score_low` (+0x04 long) is digits 2..5, `score_text` (+0x08) is fixed decoration (`5E 5E 5E 3C 3C 3C 3C 5E 5E 5E`) the bubble shift does not copy, the name is 9 copied bytes + blank, the 0xFF terminator is where `draw_string_both` stops. **The shipped table holds `008000`..`001000` = 8 000..1 000, not 800 000..100 000**; field rows and guide corrected | `./verify` equal; guide `check-citations` 0 unresolved |
| A2.5 listing comments | every edit in place; `// 0xADDR mnemonic` on all 4 563 statements before and after (statements.c 5 491 → 5 522 lines from the 31 local declarations) | counts below |

`score_add_bcd`'s parameter is the one head change; the brief's other named bindings
(`struct Entity* player @ a0`, `ikbd_byte_after_fe`, `key_code`) are not in this set — the
handler reads `ikbd_byte_after_ff` into `joy_byte @ d0` and uses no `a0` — recorded, not padded.

## The witnesses

| witness | before (#559 tip, `863f2fd`) | after (`c7e942b`) |
|---|---|---|
| `body ./verify` | equal, 226 120 B | equal, 226 120 B |
| `unpacked` / `rickdat` / `rickprg` `./verify` | equal | equal |
| `decl/declarations.c` | 525 lines, 301 placed, 21 structs, 3 enums | 525 lines, 301 placed, 21 structs, 3 enums (comments only) |
| `src/statements.c` | 5 491 lines, 4 563 statements, 132 functions | 5 522 lines, 4 563 statements, 132 functions |
| casts `*(u`, N4 set (21 functions) | 82 | **65** |
| casts `*(u`, whole body | 1 184 | 1 167 |
| literal addresses, N4 set | 4 `lea`s + 14 `player_moving` + 1 `game_over_flag` + 6 `y`-low-byte + 2 frame pointers | **8** (6 × `0x3C341` the low byte of `Entity.y`, 2 sprite-frame pointer stores `0x205DA`/`0x2048A`) |
| literal `lea`s, whole body | 19 | 19 (none in the N4 set) |
| `field_` placeholders in the C | 2 in `Entity` + 2 stale references in `SpawnRecord` comments | **0** |
| `d_` names in the body | 0 | 0 |
| store names / sha256 | 647 / `83666a59…`, lint clean | **678** / `5a25d38d…`, lint clean |
| store kind histogram | 135 function, 155 field, 126 variable, 52 data, 103 array, 48 table, 3 trap, 22 parameter, 2 label, 1 struct | 135 function, 155 field, 156 variable, 52 data, 103 array, 48 table, 3 trap, **23 parameter**, 2 label, 1 struct |
| `check-reversec` / `check-lowering-table` / `check-citations` | 147 / 17 / 15 | 147 / 17 / 15 |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 | 18 / 18 |
| `check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |
| guide `analysis-cli check-citations` | 219 tokens / 0 pairs / 332 mentions / 0 unresolved | 219 / 0 / **330** / 0 |
| docs-only proof `git ls-tree -r 3a03696f -- src tools tests '*.sln' \| sha256sum` | — | `c1b1e1acb744f43179ad7b1d2060569332b358a2a1f143d245de8b3d60712984` (unchanged by this docs commit; sources unchanged above `3a03696f`) |

The sharpest proof is the round trip on the field renames: 47+ uses of the two words across
`init_object_from_type`, `entity_touch_callback`'s neighbours, `player_state_reset`,
`player_update_handler`, `player_die` and `patrol_update` became `y_velocity` / `y_fraction`,
and the 226 120 bytes, 4 563 statements and 132 function heads did not move.

## What the session found beside the ticket

1. **The shipped high-score table is 008000..001000, not 800 000.** `enter_high_score` compares
   the live score's first two digit glyphs (`score_digits[0..1]`, a word) with the entry's
   +0x02 word and its last four (`score_digits[2..5]`, a long) with the +0x04 long; the
   entries' six glyph bytes are `00 00 08 00 00 00` (`008000`, tiles 0..9 of `font_8x8` are the
   digits), so the table reads 8 000 SIMES … 1 000 JEZEBEL, and `draw_attract_screen` draws that
   string from +0x02 to the 0xFF terminator. The field comment, chapter 2 and chapter 11 said
   800 000. Fixed in `c7e942b`; #576 (the guide's excerpts) still owns the fenced blocks.
2. **`bonus_timer_tick`'s two `lea`s named the wrong bases.** `lea(bonus_timer_step_bcd, a0)`
   pre-decrements a0 into `bonus_timer_value` (0x3DA09, 0x3DA08) and `lea(bonus_timer_stop, a1)`
   into `bonus_timer_step_bcd` (0x3DA0B, 0x3DA0A): the sbcd subtracts the step from the value.
   Rewritten to `bonus_timer_value + 2` / `bonus_timer_step_bcd + 2`, `bonus_timer_stop` dropped
   from the `uses` list. Fixed in `c7e942b`.
3. **`player_type_word` @ 0x3C33A is retired.** The field row `Entity.type` (scope `Entity`,
   offset 0x00 at 0x3C2EE) carries the name and the C spells the place `entity_array[1].type`;
   the row was dropped (647 − 1), and the guide's two mentions (chapter 5 memory map, chapter 9
   cast) reworded — dropping it without the sweep left 2 unresolved citations, caught by the
   check. Fixed in `c7e942b`.
4. **Filed #620**: a struct field plus a constant is not an address term — the six low-byte
   accesses to `Entity.y` (`0x3C341`, the ladder `y = (y & 0xF8) | 3`/`| 5` snap) stay literal
   addresses. The flat fallback `*(u8*)((u8*)entity_array + 0x53)` measures equal in scratch but
   is unreadable; recorded in the ticket.
5. **The brief's "141 casts" is not the tree's count**: the 21 functions carry 82 `*(u` casts
   before (65 after), the 767 statements match; the quoted figures are the measured ones.
6. **The repo's `.hermes/skills` copies were behind the installed ones** (missing the #614/#618
   text in `the-st-analysis-toolchain/SKILL.md` and the #559 lessons in `the-st-game-revival`);
   carried back in the docs commit, with the N4 lessons added to `references/naming-passes.md`.
7. **The README's counts were stale** (381 store names, 332 mentions); updated to 678 / 330 with
   the per-pass split and the HTML edition's cut-off now naming #560's chapters.

## The campaign's closing state for #549 (posted as a comment on the map)

The four naming passes **N1–N4 (#557–#560)** have landed: the Rick Dangerous body is a 132-function
v2 project whose 4 563 statements read names, not placeholders — 0 `d_` names, no `field_`
placeholder, 21 structs and 3 enums, 301 placed declarations, the store 678 names with evidence
and lint clean, all four projects `./verify` equal. What stays, and who owns it:

- **#612** — a data symbol as an operand value: `level_setup`'s pointer stores, `spawn_object`'s
  pool bounds, and the two sprite-frame pointer stores `0x205DA`/`0x2048A` in
  `player_update_handler`.
- **#616** — a second label of one function cannot carry a store row (`unpack_read_bits` in
  `rickdat`).
- **#620** (filed by this pass) — a struct field plus a constant is not an address term: the six
  low-byte accesses to `Entity.y` at `0x3C341`.
- **the workspace literals** — 19 literal `lea`s outside TEXT+DATA (screen pages `0x78000`/
  `0x70000`, the palette `0xFF8240`, the workspace buffers `0x66010`, `0x63810`, `0x6D810`,
  `0x63800`, `0x65B00`, `0x79440`, `0x71440`), refused as declarations.
- **the raw copy loops** of `entity_update_all` (440 casts over a2/a3, memory-to-memory copies).

The map itself stays open on its other children (#561–#577: sound, maps, the standalone book,
the excerpts in v2 notation, the closing sweep); #576 owns the guide's v2 excerpts.

## Traps that turned out real (also in `naming-passes.md`)

1. `lea(symbol + N, aN)` works for a scalar symbol and is the right spelling when a previous
   pass named the wrong base; `symbol[2]` past the array's end is refused.
2. `u32 callback @ a2;` binds a routine pointer in an address register; `u16 @ a2` is refused.
3. A typed `x -= 2` lowers to subq and no longer matches `subi.w #$0002`; spell `subi_w(2, x)` /
   `addi_w(5, x)` (the intrinsic takes a named local). `x = 0` (moveq) stays raw.
4. `*(u16*)game_over_flag` and `player_moving[0]` (in `test`, `bset`, `bclr`, `clr_b`, stores)
   round-trip; keep `uses(...)` in step with the symbols named.
5. `*(u8*)(entity_array[1].y + 1)` is refused (a field plus a constant is not an address term) —
   #620.
6. A named local mixed with its raw register round-trips in plain assignments, `btst`,
   `subi_w`/`addi_w`, `bclr`, `d6 = next_x`, `entity_array[1].x = next_x` and `a0 + frame_index`
   inside `move_l`; the 16.16 swap dance stays raw.
7. Dropping a store row turns guide mentions of it into unresolved citations — sweep them in
   the same pass (chapter 5, chapter 9 here).
8. A table's numbers are its bytes and its compare rule; the high-score table read `008000` for
   8 000, not 800 000.

## The bar as it stands

`the-st-software` `c7e942b` on `the-st` `3a03696f`: four `./verify` equal; store **678** names
`5a25d38d…`, lint clean; `check-reversec` 147 ok, `check-lowering-table` 17, `check-citations` 15,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-layers.sh` PASS; guide
`check-citations` 219 tokens / 0 pairs / 330 mentions / 0 unresolved; docs-only proof
`c1b1e1acb744f43179ad7b1d2060569332b358a2a1f143d245de8b3d60712984` (the same on this commit's
tree); `src/TheST.Machine` diff empty. `scripts/validate.sh` was not run: only the analysis
project, the revival files and docs changed (the machine's gates were not executed because only
tooling changed).
