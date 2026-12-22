# #496 after-record — Rick Dangerous sitting 6 (S6): the guide

> **Landing.** Docs-only branch `496-rick-dangerous-s6` cut from `origin/main`
> **`7ba0288c`** (the #478 S5 landing; sources identical to `b169eac5`): one docs commit
> (this record, the closing brief `the-st-496-rick-dangerous-s6.md`, the closing campaign
> brief `the-st-477-rick-dangerous.md`, the S7 ticket **#498** and its brief
> `the-st-498-rick-dangerous-s7.md`, `design/game-revival.md`, and
> `.hermes/skills/the-st-game-revival/` with its profile copy). PR **#499**.
> `src/TheST.Machine` untouched; **docs-only: `scripts/validate.sh` is not owed and not run**
> (sources proven unmoved by the `ls-tree` hash below); no bless owed (no machine change).
> The sitting's product is the guide, outside `the-st`:
> `/opt/data/the-st-analysis/rick-dangerous/guide/` — 11 files, cited into the reversible C;
> its scratch checker `work/guide-citations.py` prints **0 unresolved**.
>
> The ticket body names the brief/record `the-st-492-...` — a drafting leftover from before
> the brief was filed as #496; the brief on `main` is `the-st-496-rick-dangerous-s6.md` and
> this record follows it (`496`).

## What the witnesses returned

| witness | reading |
|---|---|
| the guide | `/opt/data/the-st-analysis/rick-dangerous/guide/`: `README.md` (71 lines) + `01-boot-and-memory-map.md` (166), `02-main-loop-and-screen-flow.md` (214), `03-level-and-map-formats.md` (145), `04-entities.md` (272), `05-scoring-timer-lives-highscores.md` (102), `06-input-and-cheats.md` (87), `07-sound-and-music.md` (158), `08-graphics.md` (95), `09-copy-protection.md` (40), `10-open-questions.md` (101) — **11 files, 1 451 lines**; every claim marked *(static)* or *(measured)* |
| the citation checker (`work/guide-citations.py`, scratch, outside the-st; `analysis/s6-guide-citations.txt`) | **address tokens 1 659, name+address pairs 517, symbol mentions 83, unresolved 0** — every `0x…` address resolves to a literal/instruction address or declared blob range in the body project's `statements.c`/`decl/declarations.c` (or the unpacked loader / RICK.PRG project), every `name 0x…` pair to the address the project/store places the name at, every backticked symbol to the C or store vocabulary (the one retracted name quoted, `level_complete_flag`, is allow-listed as such); S4/S6 ledger PCs (`0x03AE68`, `0x03AEA2`, `0x03AEBE`, `0xE00DC0`, `0xE082CA`, `0x03AE36`) resolve in the S4 keys JSON and the scratch-driver results |
| quick readings (fresh `496-rick-dangerous-s6` worktree of `7ba0288c`, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok` — the eight expected counts, re-taken |
| docs-only proof | `git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum` = `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on the base `7ba0288c` **and** on the docs commit (re-taken at the end, same hash) |
| `src/TheST.Machine` | `git diff --stat 7ba0288c HEAD -- src/TheST.Machine` empty |
| four projects' `./verify` (on this tree) | `project/` `equal: true` (1 function), `work/rickdat-project/` `equal: true` (2), `work/unpacked-project/` `equal: true` (1), `work/body-project/` `equal: true` (132 functions, 226 120 / 226 120 bytes; `analysis/s6-verify.json`) |
| the store (`/opt/data/the-st-analysis/store`, `analysis/s6-session-lint.json`) | **181 names, 181 accepted, `clean: true`, flagged []**; `./verify` re-run after the edit: `equal: true` |
| the S6 driver re-run (`work/s4-injector/scripts/s6-pause.json`, results `s6-pause.json` + `.frames.csv`) | frame 2241: `0x3DB1A = 0x00FF`, `0x3DB04 = 0x00`, `0x3EBF6 = 0x01`, `0x3EBF7 = 0x00`; frame 2281: `0x3DB1A = 0x00FF`, `0x3DB04 = 0xFF`; frames 2282–2334: `0x3C33C = 3`, x +3/call 0x22 → 0x70, y 0x8B → 0x80 → 0xDF; Esc make at 2320 (`0x3AE18 = 0x01` at 2322) does not leave the play loop (`0x3DB04 = 0xFF` at 2300/2325) |
| S7 ticket | **#498** filed and assigned (`gh api --method POST …/issues` → 498), brief `docs/handoffs/the-st-498-rick-dangerous-s7.md` written and its §0 block executed in a throwaway worktree (eight counts matched, worktree removed) |

**The sharpest proof** is the citation checker: 1 659 address tokens and 517 name+address pairs
over 11 files with **0 unresolved**, plus the fresh S6 measurement that closed S4's last two
live questions: the P-pause leaves a death request `0x3DB1A` pending (set in the same frame's
entity pass, measured `0x00FF` at frame 2241) and the first resumed player update takes it
(`0x3DB04 = 0xFF` at 2281), so the "movement after the second P" and the "ignored Esc during
a fall" are one mechanism — the death animation branch at `0x3DC4A`/`0x3E432` and the
`game_main` `0x03F932` branch that skips the Esc test while `0x3DB04` is set.

## The record, by section

- **The guide (S6's ask 1–2)** — eleven markdown files under
  `/opt/data/the-st-analysis/rick-dangerous/guide/`, outside `the-st` (the campaign rule: the
  owner's image and derived game code never enter the repo). The chapters: boot chain and
  memory map; main loop and screen flow; level/map formats; entities; scoring/timer/lives/
  high scores; input and cheats; sound and music; graphics; the `.stx` copy-protection
  disposition (recorded as a fact, never bypassed); open questions. Every claim carries its
  function + address, declaration + address, data-vocabulary name + address, or bare address,
  and every paragraph says *(static)* or *(measured)* with its run named.
- **The citation checker (ask 3)** — `work/guide-citations.py`, scratch, no ticket; its
  summary is quoted above and saved in `analysis/s6-guide-citations.txt`.
- **The S4 unresolved items (ask 5)** — settled or recorded in `guide/10-open-questions.md`:
  - *Esc during a fall (runs 10/11) vs standing (run 06)* — **settled** (§10.1): the "fall"
    was the death animation (`0x3DB04` set at 2281 in the S6 run); `game_main` 0x3F816 tests
    `tst.b 0x0003DB04` at 0x03F932 and branches over the Esc test 0x03F968 while it is set;
    an Esc also needs `0 < x < 0xE8` (step 6 before step 7). Run 06 restarted because the
    player was alive there.
  - *Movement after the second P (run 10)* — **settled** (§10.2): a pending death request
    `0x3DB1A` (tested first in `player_update_handler` at 0x03DC56) was raised by the entity
    pass of the pause frame; the pause loop (0x03F98C) was entered before the next player
    update could take it; on resume `player_die` 0x3E3D0 ran and the death animation
    (`0x3C33C = 3`, velocity `0xFD00` + `0x80`/call) produced the observed x+3 and parabolic y.
  - *`enter_high_score` and the level-list branches* — **static-only** (§10.3), owed a live run
    by **#490**: the grid, the `POOKY999` select flag `0x3B4B0`, the `0x3B4C0` skip condition
    and the end-of-level paths are read from the C.
  - *Store misnomer `level_complete_flag` → player entity's type word* — **corrected** (§10.4):
    renamed `player_type_word` 0x03C33A in the store; lint clean (181 names), `./verify` equal.
  - *StopWhen probe / EmuTOS 1.4 witness* — recorded as S4 left them (§10.5–§10.6).

## What was corrected or found beside the ticket

- **The level list has a fifth record** at `0x3D15E` (`LONDON, MUCH MUCH LATER`, text
  `0x03D900`, first sub-screen `0x03920C`, script `0x038954`), loaded by `level_load` 0x3D174
  after level 3 and shown as an epilogue briefing; `check_level_exit` 0x3B60C awards
  `0x00100000` per life before it when the level-select path was not used. (`guide/03` §3.1,
  `guide/02` §2.4.) The earlier records' "4 × 20 B level defs" is corrected in the skill's
  `formats.md`.
- **The dispatch table `0x3C6CC` is 74 longwords**, not a 25-pointer table with a `0xFFFF`
  sentinel: entries 24–73 all point at `fn_03ed48` 0x3ED48 (the generic object handler) and
  entry 74 at `level_script_step` 0x3D442. S2's seed list is 25 unique pointers, which is what
  that sentence had measured; the table is 74. (`guide/04` §4.2.)
- **The three HUD counters** `0x3CF16` / `0x3CF18` / `0x03CF1A` are the bullets, the dynamite
  sticks and the lives — drawn as runs of font glyphs `0x0A` (bullet), `0x0B` (dynamite) and
  `0x0C` (face) by `highscore_name0/1/2_draw` through `draw_padded_name`, and the three
  trainer patch sites are their `subi.b #1` instructions. The store's "name lengths" wording
  in `score_state`'s evidence was corrected. (`guide/05` §5.2.)
- **`POOKY999` is the level-select unlock**: the name-entry commit at 0x03AD92 compares the
  9-byte entry field 0x03ABAC with `0x504F4F4B` / `0x59393939` and sets `0x3B4B0 = 0xFF`;
  `level_intro_screen` 0x3B4B2 returns at 0x03B4C0 unless 0x3B4B0 **and** 0x03B4AE are
  non-zero (so a fresh boot skips the screen for both reasons, S4 measured only 0x3B4AE = 0).
  (`guide/02` §2.3, §5.4.)
- **`spawn_records` `0x39DD0`** had no store name although S3 and `formats.md` used it; added
  to the store as data (180 → **181 names**, evidence: 523 × 6-byte records, fields, readers
  `spawn_object` 0x3B238 / `spawn_visible_objects` 0x3B1EC / `clear_level_tile_flags`
  0x3B1CC / `mark_object_hit` 0x3F61C).
- **The store `level_complete_flag` entry** renamed `player_type_word` (brief ask 5) and the
  `score_state` evidence corrected in the same batch; no source byte changed.
- **The ticket body's drafting leftover** `the-st-492-...` recorded above; the brief and this
  record use `496`.

## Traps that were real

1. **A citation checker must separate three address classes.** Body-address constants
   (`0x1A`, `0x80`, `0xFF`, the `0x0100` velocity) must not be tested as addresses; S4/S6
   ledger reading PCs (`0x03AE68`, `0x03AEA2`, `0x03AEBE`, `0xE082CA`, `0xE00DC0`, the
   install pc `0x03AE36`) are measured PCs that resolve in `analysis/s4-keys-title.json` and
   the scratch-driver results, not in `statements.c`; and a declaration blob's exclusive end
   (`0x043E4C`) and the header's out-of-image parameter longs (`0x44E3C`) are values, not
   addresses — write those as `h` values, not `0x…` tokens.
2. **One name, two kinds.** `bonus_timer_tick` is a function at `0x3DA14` and a store word at
   `0x3DA06` (`bonus_timer_value` at `0x3DA08`): a `name 0x…` pair is ambiguous; the guide
   names the word by its address and the store name in prose.
3. **A store name missing from the store.** `spawn_records` was used by S3's doc and
   `formats.md` but the store had no entry at `0x39DD0`; add it (lint clean) rather than
   citing an unowned name.
4. **The S4 scratch driver takes ~5 minutes for a 2 340-frame run in Debug, not 30 s**; the
   peeks of `0x3DB1A`/`0x3DB04`/`0x3EBF6` at frames 2238–2325 are what settled §10.1–§10.2.
5. **A frame-log address is not an instruction address**: the ledger's reading PCs are the
   CPU's prefetch address at the read boundary; the guide resolves the instruction from
   `statements.c` and cites both.

## The bar as it now stands (docs-only, docs-only proof)

- `git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` =
  `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on `7ba0288c` and on the
  docs commit; `src/TheST.Machine` diff empty; `scripts/validate.sh` **not owed / not run**
  (sources byte-identical).
- Quick readings re-taken on the fresh worktree of `7ba0288c`: the eight counts above
  (`check-rebuild 39` from its own run).
- Four projects' `./verify` `equal: true`; store `--lint` clean (181); citation checker
  `unresolved: 0`; the guide's files and the checker's summary in `analysis/`.
- Machine readings unmoved (no machine change): corpus 317 500 / 317 500, folds colour
  `90dd15a9… / d9c67e7d…` desktop 1121 and mono `f51dbedf… / fd8dcfd0…` desktop 891, wake
  chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858), `G8_BUDGET` 11.50, `G8_SLACK` 0.6 —
  **no bless is owed**.

## State left on (for the next sitting)

- `origin/main` after the merge = the S6 docs merge above `7ba0288c`; sources unchanged.
- Next brief: `docs/handoffs/the-st-498-rick-dangerous-s7.md` (**#498**, the campaign screen,
  assigned). Parallel: **#490**, **#479**, **#485/#486/#487**.
- Project: `/opt/data/the-st-analysis/rick-dangerous/` — the guide under `guide/`,
  `analysis/s6-guide-citations.txt`, `analysis/s6-verify.json`,
  `analysis/s6-session-lint.json`, `work/guide-citations.py`, `work/s4-injector/scripts/
  s6-pause.json` + `results/s6-pause.json(.frames.csv)`; the store `analyses/05a43357dff2f9ab.json`
  (181 names, clean).

## Unresolved (recorded, not papered over)

1. `enter_high_score`'s live flow, the level-select screen's navigation and the epilogue
   (level record 5) are static-only readings; a live run is owed by **#490** (`guide/10` §10.3,
   §10.7).
2. The sound engine is static-only (no in-tree player, **#487**); no listening test exists.
3. The guide is a static reading plus the S4/S6 scratch-driver measurements under EmuTOS 1.4;
   the tree carries no TOS 1.62 image (`guide/10` §10.6).
