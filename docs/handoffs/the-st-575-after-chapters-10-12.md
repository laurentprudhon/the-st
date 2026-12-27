# #575 — chapters 10–12: the after-record

> **Landed 2026-12-27** on `the-st` `origin/main` `5a800f0f` (the brief's base was `13fda083`;
> the guide builder #565 and the figure kit #571 landed in between, so the precondition passed
> when the sitting started). The guide work is `the-st-software` commit `b767aec` (branch
> `575-chapters-10-12`), PR **#28** merged as `97c41c6` (`Merge #575: Chapters 10–12: the
> player, the score and the input, with figures`), tree identical to `b767aec`. Ticket **#575**
> (map #549, handle D7) is done; the closing brief is `the-st-575-chapters-10-12.md`.

The three chapters were rewritten for progression and given their first figures: 10·1 the
player's state machine, 11·1 the bonus countdown on the frame axis, 12·1 the input path. Each
figure is declared as the figure kit's fenced tables (`blocks`/`edges`/`layout`/`figure`,
`grid`/`signals`/`figure`) and rendered by `analysis-cli guide build` as inline SVG. The five
code excerpts, every claim, every number and every *(static)* / *(measured)* label are kept;
the excerpt blocks are byte-identical to the previous commit. Neither `banned-tokens.txt` nor
the figure kit was edited. The page was rebuilt after the last edit.

## commits

- `the-st-software` `b767aec` — `guide: chapters 10–12 rewritten for progression, with three
  figures (#575)`: the three chapters, the rebuilt `rick-dangerous-guide.html`, and the two
  README lines whose counts became false.
- `the-st-software` PR #28 merged as `97c41c6` (merge commit; tree = `b767aec`'s tree).
- `the-st` docs commit on `origin/main` — this record and the brief rewritten as the closing
  state (docs/ only; the source content address below is unchanged).

## the bar, before and after (on `the-st` `5a800f0f`; guide `b767aec`)

| witness | before (`the-st-software` `752ea77`) | after (`b767aec`) |
|---|---|---|
| guide files / lines (`wc -l *.md`) | 17 / 2 556 | 17 / 2 748 |
| `guide build` | 2 613 772 B, sha256 `48169b71…`, figures 0, lines 2 484 | 2 653 957 B, sha256 `0887f604628f402e7a55614f7e651b93d5e21592c69df7313bfef53c495be857`, figures **3**, lines 2 676, 17 chapters |
| `guide check` | clean, 0 svgs, bannedTokens 0 (22 rules) | clean: 0 failures, 127 hrefs (all in-page anchors or the one SNDH download), 126 anchors, 127 ids, 61 srcs, 62 data URIs, 2 palettes of 32 chips, 0 directives, 0 collapsed lists, 0 banned tokens (22 rules), **3 svgs** |
| `check-citations` (four projects, store, ledger) | 17 / 219 / 0 / **332** / 0 unresolved | 17 / 219 / 0 / **379** / 0 unresolved, clean, `gaps: []` |
| banned-token grep over `guide/*.md` | 0 | **0** |
| code excerpts | 2 + 2 + 1 | 2 + 2 + 1, **byte-identical** |
| `the-st` source content address (`git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum`) | `d0bb9834…` | `d0bb9834…` (unchanged) |

The figures count moved 0 → 3; the mentions count moved 332 → 379 (the new backticked names
of the rewritten prose). `levels.json` was not touched (sha256 `6e65d07a…7047`), `img/` 65
files and `audio/` 35 unchanged.

## the figures, read back from their renders

Each render was opened in a browser at 1.4× and its SVG `<text>` read beside its fence rows.

- **10·1 — `player_update_handler`, nine states, fifteen edges (flow layout, 4 × 3 grid).**
  Rendered boxes: Back at the save point (`player_state_restore · player_state_reset ·
  level_complete`), Standing / walking (`player_walking · velocity 0x0100 ·
  tile_collision_test`), Climbing (`player_on_ladder · tile mask bit 5 0x20`), Hanging (`the
  0x00FE - v bounce · up 0xF800`), Airborne / falling (`player_airborne · gravity 0x80 a
  frame · lands on bit 1 0x02`), Dying (`player_die · game_over_flag · velocity 0xFD00 ·
  death animation`), Horizontal shot (`shot_active · sound 0x0B · costs no bullet`), Up-shot
  (`player_upshot_latch · cooldown 2 · bullets_left · empty click 9`), Dynamite (`one stick ·
  none burning · entity type 3`). Rendered edges: complete; bit 5; 0x00FE-v; 0xF800; bit 1;
  walk off; fire + left/right; fire + up; fire + down; released (three); `bit 2 0x04 ·
  player_die`; `bit 2 0x04`; `lives left · player_state_restore`. Each name is the handler's
  or the declarations' own (N4): the arrows match chapter 10's steps 1–8 and the `flow` layout
  routes the back-edges through the corridors without crossing a block. The figure fence's
  note names the tile-mask bits and points to chapter 8; the caption names
  `player_update_handler`, `entity_update_all`, `scroll_left`/`scroll_right`,
  `tile_collision_test`, `player_die`, `game_over_flag`, `player_state_restore`.
- **11·1 — the bonus countdown, timing graph (`grid` 5000 frames, step 5, major 500).** Lane 1
  `bonus_timer_active` high 0 → 5000, label `bonus_timer_start · sound 0x12`; lane 2
  `bonus_timer_divider` 5-frame pulses every 25 frames, 200 times, label `reloads 0x19`. The
  note reads `2 000 points · 10 every 25 frames · 200 steps × 25 = 5 000 frames = 100 s at
  50 Hz · score adds 50 / 500 / 100 000 a life / the value`; the caption spells out that the
  lower lane is drawn as a five-frame pulse and that the line is 100 s at 50 Hz. The lane
  names are the declarations' (`bonus_timer_divider`, not the brief's informal tick); the
  amounts match the callers table.
- **12·1 — the input path, twelve blocks, eleven edges (flow layout, 4 × 3 grid).** Rendered
  boxes: IKBD (keyboard · joystick ports 0 and 1), ACIA (status and data registers), MFP
  interrupt (keyboard/MIDI interrupt · vector `$118`), `ikbd_isr` (one byte at a time: 0xFE ·
  0xFF · a scancode), `ikbd_byte_after_fe` (port 0 stick byte — stored, never read),
  `ikbd_byte_after_ff` (port 1 stick byte — the game's joystick · bit 0 up · 1 down · 2 left
  · 3 right · 7 fire), `key_code` (the last scancode — Esc 0x01 · T 0x14 · P 0x19 · Space
  0x39), `palette_cheat_toggle` (Space 0x39 toggles the palette), Crawcin (the loader's TOS
  console read, before the game exists), TOS keyboard (its own keyboard handler, not the
  game's), trainer flag (0x74 → the stub patches the three decrements), the readers (stick
  byte: `game_main` · `title_screen_loop` · `level_intro_screen` · `level_briefing` ·
  `player_update_handler` · `enter_high_score`; scancode: `game_main` (Esc, P)). Rendered
  edge labels: reports; one byte; IRQ; 0xFE; 0xFF; scancode; stick byte; Space; Esc · P; T
  key; 0x74. The three byte addresses and the ACIA's registers stay in the chapter's prose
  (where they already were); the new figure names the declaration fields, per trap 4.

## what the session found beside the ticket

- **Fixed in `b767aec`:** chapter 10 said the ladder jump-off impulse comes from "pressing the
  button and the ladder bit". The code tests `btst(7, joy_byte)` (fire) and skips the jump-off
  when fire is held, then `btst(0, joy_byte)` (up) sets `0xF800`: the jump-off is **up held
  with fire released**. The sentence and the hanging block's detail now say so. The up-shot's
  cooldown is named as the shot entity's type word (`entity_array[2].type`), not the latch;
  the latch is `player_upshot_latch`.
- **Fixed in `b767aec`:** both READMEs' line count (`2 556` → `2 748`) and
  `revivals/rick-dangerous/README.md`'s citation mention count (`330` → `379`) and its
  page description (the stale 2026-12-22 build with `63d6e250…` is replaced by the page the
  tree's builder now produces: 2 653 957 bytes, sha256 `0887f604…`, 3 figures).
- **No new ticket:** no defect was found in a sibling chapter; nothing was left unfiled.

## traps that turned out real

1. **A label on an edge between two adjacent blocks has about 60 px of width** (the 64 px gap
   minus the audit's 2 px padding on each side, ≈ 8 characters). `fire released` on
   `upshot → walking` made `guide build` fail `figure-geometry` with "has no free place in
   the drawing"; shorter `released` passed, and labels that need to be long sit on a
   horizontal corridor segment (where the full width is free). Worth knowing for #572–#574.
2. **A same-column vertical edge compacts to a straight line through the row gap** and its
   label sits in the 56 px corridor — wide labels fit there; the failing place is a
   same-row horizontal edge.
3. **The page is stale until `guide build` runs, and `check-citations` counts mentions from
   the prose**: the rewrite moved mentions 332 → 379 while address tokens stayed 219. Quote
   the tool's JSON after the last edit.
4. **The kit lives inside the builder** (`Analysis/Guide/Figures/`); the precondition (`guide`
   verb present, #571 on main) was checked first, then the kit README's fence vocabulary was
   read before writing a fence — the `layout` cells and column names are not the book's.
5. **A direct push to `main` loses the landing's shape:** the branch head was pushed first,
   then the branch was rewound behind a PR (#28) so the landing carries `Merge #575: …`; the
   merged tree equals `b767aec`.

## the bar as it now stands

`the-st-software` `97c41c6` (merged tree = `b767aec`): `guide build` 2 653 957 bytes, sha256
`0887f604628f402e7a55614f7e651b93d5e21592c69df7313bfef53c495be857`, 17 files, 2 748 lines,
3 figures, clean; `guide check` clean (0 failures, 3 svgs, 0 banned tokens, 22 rules, 127
hrefs all in-page or the one SNDH download); `check-citations` 17 files, 219 address tokens,
0 pairs, 379 mentions, 0 unresolved, clean; banned-token grep 0; excerpts byte-identical;
`the-st` sources `d0bb9834…` unchanged.
