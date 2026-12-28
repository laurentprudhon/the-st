# #549 after — the book's last gap: the three static-only screens, measured

**Verdict: done.** Chapter 15's three static-only items — the level-select screen, the high-score
name entry, the epilogue — are now measured in a live run of the game, and the run corrected two
lines of the book (the winning award's count; the name entry's `←` cell).

- **Trees:** the-st `origin/main` `fda57f5f` (docs: `design/game-revival.md`, this file); the
  book in `the-st-software`, branch `book-last-gap` off `38f4d8d` (commit `3641f91`).
- **Brief:** none — the gap was named in the closing sweep (#577, `the-st-567-577-closing-the-map.md`
  §A3) and the owner asked for it after the map closed (2026-12-28).
- **Instrument:** a scratch driver outside `the-st` (`work/last-gap/`, `lastgap.csproj` +
  `Program.cs`): the tree's own `Machine`, `Controllers`, `MachineDebugger` and `VideoView` —
  the `keys` loop (raw IKBD scancode and stick records at frame instants), plus a host poke of
  machine RAM at a frame boundary (`Machine.PokeBytes`) and a screen save
  (`VideoView.DecodePlanar` of the game's own `screen_base` page and its flip, `$44E` is TOS's
  page and is blank). 3 000–6 250 frames a run, ~45 s each.

## The run

The schedule was the S6 one to the title and play (Cracktro key `T`, a Space, two stick
triggers, one stick right), then four pokes at frame 2450: `current_level` (`0x3D172`) = 3, the
player's x (`0x3C33E`) = 0, y (`0x3C340`) = 139, `scroll_x` (`0x3B1B6`) = 8 — the level 1 start row,
whose left exit is the level's `end` entry, so `check_level_exit` takes the level-complete path
with `current_level` 3 → 4: the winning branch. From there the game's own code does the rest:

| frame | what happens (measured) |
|---|---|
| 2460 | `current_level` 4; score `0x700000` = 700 000 (7 × 100 000 for `lives_left` = 6: the `dbf` runs `lives_left + 1` times) |
| 2550 | the epilogue's briefing — fifth level record: `LONDON, MUCH, MUCH LATER`, the figure, the text, `WHAT WILL RICK DO NEXT … ?`; fire at 2700 leaves it after the tune ends |
| 3300 | the end screen: 700000, the two words `GAME OVER`; 61 frames then `psg_reset` → `enter_high_score` |
| 3700 | the name entry: `CONGRATULATIONS!`, `PLEASE ENTER YOUR NAME`, the grid (`A`–`F`, `G`–`L`, `M`–`R`, `S`–`X`, `Y Z . ← END`), the field of `9` markers; grid cursor on `END` (row 4, col 5), field marker on cell 0 |
| 3900–4720 | typed `P O O K Y` with stick left/right/up/down + fire (4-frame holds; each pick appears in `name_entry_field_0…`, `0x3ABAC`–`0x3AB4`: `P9…` → `PO…` → `POO…` → `POOK…` → `POOKY…`); the `←` cell at 4240 left the field bytes unchanged and the next pick wrote cell 1 — the pointer had stepped back one (the byte in the cell stayed `4F`, the next pick the same letter) |
| 4860 | fire on `END`: `level_select_flag` (`0x3B4B0`) = `0x00FF`; `highscore_table[0]` = the score's six glyph bytes `07 00 00 00 00 00` and the name `POOKY` padded with blanks (`5E`); attract screen `HALL OF FAME` shows `700000 POOKY` at the top, the other rows one down |
| 5060 | `level_unlock_count` poked 4 → 3 (the value a real win carries: the game's own check `== 3` stops it there; the poke from level 1 had made 4) |
| 5200 | fire on the attract → new game → `level_intro_screen` opens `SELECT LEVEL` with 4 rows (`1 SOUTH AMERICA`, `2 EGYPT`, `3 SCHWARZENDUMPF CASTLE`, `4 MISSILE BASE`), the marker on row 1 |
| 5500–5800 | down → row 2, down → row 3, up → row 2, fire → `selected_level` (`0x3B4AC`) = 1, `current_level` = 1 → the EGYPT, SOMETIME LATER briefing |

## What the book now says (the-st-software `3641f91`)

- `guide/15-open-questions.md`: "Rests on the code alone" → **Seen in a live run** (the epilogue;
  the end screen and the name entry; the level select — with the staging note); the evidence
  paragraph names the staged entry.
- `guide/11-score-lives-highscores.md`: the entry measured; the `←` cell's rule corrected; the
  award row **corrected** — 100 000 for every life left *and one more* (700 000 with six lives).
- `guide/06-boot-and-screens.md`: the level select (row 2 → the Egypt briefing), the epilogue
  briefing and the end screen measured; the award corrected at both places.
- `guide/02-how-to-play.md`, `guide/00-manual.md`: the award wording corrected.
- `guide/img/measured_{epilogue,game_over,name_entry,hall_of_fame,select_level}.png`: five
  screens captured from the run (`VideoView.DecodePlanar`, 320 × 200, the game's palette);
  `guide/README.md` names them as live screens.
- Page rebuilt, READMEs re-quoted: 18 md / 4 194 lines; page 10 330 012 B, sha256 `5e705b17…`;
  `guide check` clean (134 hrefs, 133 anchors, 209 ids, 115 srcs / 116 data URIs, 86 image slots,
  25 svgs, 0 external, 22 banned rules / 0 tokens); `check-citations` 18 files, 203 address
  tokens, 0 pairs, 480 mentions, 0 unresolved, 14 blocks; `anim_gifs.py --check` 12;
  `extract_scenes.py --check` identical.

## Beside the gap — findings and their disposition

- **A sibling's `#39` landed on `the-st-software` `main` while this session ran** (`38f4d8d`, the
  book on the latest reverse-C notation): the branch was cut after it; its counts (4 131 lines,
  page `ba45d256…`, 481 mentions) are superseded here and the root README's `4 122` was stale
  already — fixed to 4 194 with the rest.
- **The book's own gate (`scripts/verify-book.sh`) is red on `the-st` `main`** for a cause outside
  this gap: `book/part-4/4.7-what-we-do-not-know.md` misses register row `C7`
  (`design/emulator-limitations.md`: added by `93491d7f`) and the two appendices
  (`B-the-unknowns.md`, `D-sources.md`) are stale. Left for the #475 brief, which names it.
- **`design/emulator-limitations.md`, the book's chapters: not touched** (no code, no fold).

## Traps (numbered, for the next session)

1. **`$44E` is TOS's screen, not the game's.** The title double-buffers at its own `screen_base`
   (`0x3AED6`) and flips bit 15 (`bchg`). `VideoView.DecodePlanar()` with no argument read TOS's
   page and gave a blank frame every time; decode `PeekLong(0x3AED6)` and `^ 0x8000`, and pick
   the page the game is showing.
2. **The poke must land on the *start row* of an exit, not just the edge.** `check_level_exit`
   matches `(y >> 3) + scroll_x` to the exit's `x` within `0..2`; the no-match branch puts Rick at the
   opposite edge (`0xE6`/`2`). The level 1 start values (`y` = 139, `scroll_x` = 8 → row 25, exit row
   24, d = 1) are the cheapest match.
3. **The end screen waits for the tune, not the fire button** — up to 61 frames after the sound
   channel empties, then `enter_high_score` runs whether or not fire was pressed; a fire pressed
   earlier is consumed by the briefing, so time it after the tune or don't bother.
4. **The name-entry stick is read once per 4-vblank iteration.** A 4-frame hold is seen at most
   once (the loop period is slightly over 4 frames); verify every pick by peeking
   `name_entry_field_0` (`0x3ABAC`, 9 bytes) rather than trusting the schedule.
5. **The unlock counter's clamp is `== 3`, so a poke that jumps `current_level` leaves 4 or 5.**
   `check_level_exit` sets `level_unlock_count = current_level + 1` unless it is already 3; a real
   win always reads 3. Restore 3 before the select screen is drawn or the list shows a fifth row
   (the epilogue's name string, drawn as `00040`).
6. **`dbf` counts `lives_left + 1`.** The book's "per remaining life" read the loop wrong; 6 lives
   measured 700 000, not 600 000 — the same off-by-one is why the HUD shows six faces for
   `lives_left` = 6.

## Bar as it stands (the-st `fda57f5f`, the-st-software `3641f91`)

- `check-guide` 63, `check-guide-figures` 31, `check-assets` 120, `check-citations` 22,
  `check-sound-render` 24 — 0 FAIL; `scripts/check-layers.sh` PASS; `src/TheST.Machine` ls-tree
  `1cfd9ee2f836…` unchanged (no code touched).
- Guide: `guide build` == the committed page (`5e705b17…`, 10 330 012 B); `guide check` clean;
  `check-citations` clean; `anim_gifs.py --check` 12; `extract_scenes.py --check` equal.

## Residue

- Nothing open: the gap is closed in the book; the three host-bug tickets and the beam-raster
  issues are the owner's next pass (their study is in the session's hand-back, not here).
