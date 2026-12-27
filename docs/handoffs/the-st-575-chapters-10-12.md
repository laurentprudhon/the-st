# #575 — chapters 10–12: the player, the score and the input, with diagrams

> **Brief written 2026-12-27 on `origin/main` `13fda083`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 readings were run end to end; the guide is `the-st-software` `main` `c2f3b8c`
> (after #569 `d8bcdbf` and #563 `463743b`/`c2f3b8c`). Ticket **#575** (map #549, handle D7), open,
> unassigned — one sitting in `the-st-software`, `revivals/rick-dangerous/guide/` only.
>
> **Still blocked by #571 (D3, the figure kit)**, which is blocked by **#565** (C3, the guide
> builder, open and assigned). #569 (D1) landed in `d8bcdbf` and is closed. **§0's precondition
> decides whether this sitting may start**: if the builder's `guide` verb or the figure kit is not
> on `main`, take nothing and say so.
>
> It writes chapters **10, 11 and 12** only. #572 (4–5, 15), #573 (6–7) and #574 (8–9) are parallel
> sessions on the other chapters; #570 (external art), #562 (audio), #566–#568 (maps, overlays,
> GIFs), #576 (the v2 excerpts) and #577 (the closing sweep) come after.

## Next ticket

**#575** — the player, the score and the input. The reader who finishes it sees Rick's handler as
one state machine, the bonus countdown as a curve that falls ten points every twenty-five frames
and dies with him, and the keyboard's three bytes as a path from the keyboard's processor to the
seven places that read them.

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-575; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 575-chapters-10-12 /opt/data/the-st-wt/575-chapters origin/main
cd /opt/data/the-st-wt/575-chapters
dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 575-chapters-10-12 \
    /opt/data/the-st-wt/575-chapters-software origin/main
G=/opt/data/the-st-wt/575-chapters-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/575-chapters-software/revivals/rick-dangerous/project
$CLI check-citations $G --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 200
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":332,"unresolved":0,"clean":true,"gaps":[] …
ls $G/*.md | wc -l; cat $G/*.md | wc -l                  # 17 files, 2556 lines
grep -v '^[[:space:]]*#' $G/banned-tokens.txt | grep -v '^[[:space:]]*$' > "$TMPDIR/tokens.re"
grep -nEf "$TMPDIR/tokens.re" $G/*.md                    # 0 hits
wc -c $G/rick-dangerous-guide.html                       # 2 602 212 B (sha256 63d6e250…) — stale until #565 rebuilds it
$CLI 2>&1 | head -c 200                                  # verb list; today it ends "check-citations, excerpt, rename or retype"
```

**The precondition — run these two before anything else; if either fails the ticket is still
blocked and the numbers above are all this brief has:**

```sh
$CLI 2>&1 | grep -c 'guide'                                         # 0 today: #565 (guide build/check) is not on main
git -C /opt/data/the-st log --oneline origin/main --grep '#571' | head -3   # empty today: the figure kit is not on main
```

If `guide` is absent: **#565 has not landed** — stop, comment one line on #565 saying #572–#575
wait on the builder, and take nothing. If `guide` is present and `#571` is not: **the kit has not
landed** — stop, comment one line on #571 saying #572–#575 wait on it, and take nothing. Do not
hand-draw an SVG and do not rewrite the chapters without their figures.

When both are present, read **#571's brief and the builder's README** for the verb's arguments
and for the kit's fence names and layouts (the-st's own book is the precedent:
`book/tools/draw-blocks.py` reads fenced `blocks`/`edges`/`layout` — `groups`/`mapping`/`chips`/
`sequence` — and `book/tools/draw-timing.py` reads `grid`/`signals`).

## 1. What the tree hands you (taken on `13fda083` / `c2f3b8c`)

| chapter | lines | images | ```c blocks | *(measured)* | sections |
|---|---|---|---|---|---|
| `10-the-player.md` | 181 | 0 | 2 (the up-shot branch of `player_update_handler`; `player_die`) | 1 | The state he carries · One frame of play · Dying · The save point, and coming back · The pause, and why the death waits · The Esc key |
| `11-score-lives-highscores.md` | 146 | 0 | 2 (`bonus_timer_tick`; the `POOKY999` compare) | 0 | The score, in decimal · The three counters · The bonus countdown · The high-score table (Getting into the table · The magic name) |
| `12-input.md` | 130 | 0 | 1 (`ikbd_isr`) | 2 | The keyboard processor and the ACIA · The handler: three bytes in memory · Who reads what · The three keys, in detail · The cracktro's trainer key |

- **The player's handler, read as a machine** (what the state diagram has to draw, all of it in
  chapter 10): the per-frame order is steps 1–8 — game over flag set → death animation · death
  request set → `player_die` · clear the frame's flags, permission `0xFF`, read the stick byte ·
  **airborne**: left/right ±2 and gravity, tile test at candidate x and candidate y, landing on
  mask bit 1 (`0x02`), deadly on bit 2 (`0x04`) · **otherwise walking**: ±2, tile test; free →
  move; blocked → the vertical branch (climbable bit 5 `0x20` and rising → the ladder, hang when
  the velocity passes 1, button + ladder → jump-off impulse; support bit 7 `0x80` + stick down →
  ladder down, x snapped to the 4-pixel grid and falling; else on the ground, velocity `0x0100`) ·
  **fire held**: left/right → the horizontal shot (no bullet, sound `0x0B`); else up → the up-shot
  (edge refusals, two-frame cooldown, the up-shot latch, one of six bullets or the empty click
  `9`); else down → the dynamite (needs a stick and none burning) · frame pick among the 49 frame
  lists. The velocities: gravity `0x80` a frame, standing `0x0100`, jump-off `0xFE00`, the ladder
  jump-off `0xF800` and the hang bounce `0x00FE − v` (declarations, `Entity.y_velocity +0x08`),
  death `0xFD00` (−3 a frame), the patrol's own `0xC4`.
- **The numbers of chapter 11**: BCD three bytes, six digits; the callers 50 (`0x50`), 500
  (`0x500`), 100 000 a life (`0x00100000`), the countdown's value (up to 2 000); the counters 6
  bullets / 6 dynamite / 6 lives; the countdown 2 000, tick divider 25 frames, −10 every 25 frames
  → **200 steps × 25 frames = 5 000 frames = 100 s at 50 Hz** (`bonus_timer_tick` reloads
  `0x19`); started by `bonus_timer_start` (sound `0x12`), banked by `bonus_timer_finish` (sound 7),
  stopped by a death (`player_die` clears the active word); the table 8 × 30 B (`highscore_table`),
  the eight names `SIMES` … `JEZEBEL`, `POOKY999` = `0x504F4F4B` / `0x59393939`.
- **The input's numbers**: ACIA `$FFFFFC00` status, `$FFFFFC02` data; the keyboard/MIDI interrupt
  of the MFP through vector `$118` (chapter 5); the report packets — `0xFE` then port 0's stick
  byte, `0xFF` then port 1's, anything else a scancode (bit 7 = release); the stick byte bit 0 up,
  1 down, 2 left, 3 right, 7 fire; the scancodes Esc `0x01`, T `0x14`, P `0x19`, Space `0x39`; the
  two IKBD commands `$12` and `$14`; the three bytes `0x03AE16` (port 0, never read), `0x03AE17`
  (port 1, the game's stick) and `0x03AE18` (the scancode); the readers: `game_main` (fire during
  the wait; Esc and P in the loop), `title_screen_loop`, `level_intro_screen`, `level_briefing`,
  `player_update_handler`, `enter_high_score` (the stick byte), `palette_cheat_toggle` (Space).
  The two `measured` sentences (`12:103` the ACIA ledger — four reading addresses, 16 scancode
  hits and 8 joystick hits in a 2 380-frame run; `12:125` the T key at the cracktro → TOS `0x74`,
  three patched words) are true and stay labelled.
- **Declarations are the authority for a name or a size a drawing shows**
  (`project/body/decl/declarations.c`; `compile --verify` prints `equal: true` on image sha256
  `e4afba32…6ae6b`): `Entity` `+0x08 y_velocity` (8.8), `+0x0A y_fraction`, the rect `+0x3C..+0x42`,
  `game_over_flag`, `bonus_timer_active` / `bonus_timer_tick` / `bonus_timer_value`,
  `ikbd_byte_after_fe` / `ikbd_byte_after_ff` / `key_code`, `score_bcd_hi/mid/lo`.
- **Forward references** in these chapters: 10 → chapter 6 (×3); 11 → chapters 2, 4, 6 (×2); 12 →
  chapters 4, 5, 10 (×2). Each first use gets a one-line definition or a "chapter N" pointer: the
  tile-mask bits (chapter 8), the play loop (6), the vectors (5), the trainer patch (4), the HUD
  redraw flags (11).
- **No chapter 10–12 has an image today** (0, 0, 0); the three figures below are the first
  pictures these chapters get. Chapter 11's `score` and chapter 10's `save point` are prose-only
  tables — leave them as tables.

## 2. The asks, in order

### A1 — the prose rewrite for progression (chapter 10, then 11, then 12)

Keep every claim, every number above, the code excerpts (comments included) and the
*(static)* / *(measured)* labels. What moves is **order and first use**:

1. **Chapter 10** — the "state he carries" section names the state the handler branches on; make
   the one-frame order read as the machine of A2 (10·1): each branch says which state it leaves
   and enters, and the tile-mask bits it consults are named once with a pointer to chapter 8.
   The dying section, the save point, the pause and the Esc key follow unchanged in substance.
2. **Chapter 11** — decimal (BCD) before the arithmetic; the callers table before the countdown;
   the countdown with its own arithmetic spelled out (10 every 25 frames, 5 000 frames, 100 s)
   beside the timing graph (11·1).
3. **Chapter 12** — the three layers before the handler: the IKBD, the ACIA, the MFP's interrupt
   and its vector; then the handler's state machine; then who reads which byte, with the input
   path drawing (12·1) where the readers table is. The trainer-key section stays the last word.

### A2 — the figures (the kit's fences, rendered by `guide build`)

Three drawings, each declared in the chapter as the kit's fenced block and rendered to inline SVG
by `guide build` (no hand-drawn SVG, no file in `img/`). Kind names are what each figure *is*;
take the kit's own layout:

| figure | kind | the rows it declares (from the chapter) | read back from |
|---|---|---|---|
| 10·1 Rick's states | state diagram | the states the handler takes — standing/walking (`0x0100`), climbing (bit 5 `0x20`), hanging (the `0x00FE − v` bounce), the ladder jump-off (`0xF800`), airborne/falling (gravity `0x80` a frame, landing on bit 1 `0x02`), dead on a tile (bit 2 `0x04`), the horizontal shot, the up-shot (two-frame cooldown, the latch, six bullets, the empty click `9`), the dynamite (a stick, none burning), dying (`0xFD00`, the death animation), back at the save point. Every edge's trigger and the branch label are the handler's own names (`player_update_handler`, `player_die`, `player_state_restore`, `tile_collision_test`, `scroll_left`/`scroll_right`) | its render + the rows printed beside it |
| 11·1 the bonus countdown | timing graph (frame grid) | value 2 000 at the token (`bonus_timer_start`, sound `0x12`) down **10 points every 25 frames** (`bonus_timer_tick` reloads `0x19`) to 0 → 200 steps, 5 000 frames, 100 s at 50 Hz; the stops: `bonus_timer_finish` banks the current value (sound 7), a death clears the active word; the amounts that add to the score beside the axis: 50 / 500 / 100 000 a life / the countdown's value | same |
| 12·1 the input path | block diagram / flow | IKBD (keyboard, joystick ports 0 and 1) → ACIA `$FFFFFC00` / `$FFFFFC02` → the MFP's keyboard/MIDI interrupt, vector `$118` → `ikbd_isr`: `0xFE` → next byte port 0 (`0x03AE16`), `0xFF` → next byte port 1 (`0x03AE17`), else scancode (`0x03AE18`) → the readers: `game_main`, `title_screen_loop`, `level_intro_screen`, `level_briefing`, `player_update_handler`, `enter_high_score` (the stick byte), `palette_cheat_toggle` (Space `0x39`); the stick byte's bits (0 up, 1 down, 2 left, 3 right, 7 fire) and the four scancodes (`0x01`, `0x14`, `0x19`, `0x39`); the trainer key off this path: the loader's `Crawcin` → TOS's keyboard handler → `0x74` | same |

- **A cyclic machine is a state diagram, not a chain.** The kit's layouts are #571's — read its
  README (and the-st's `book/tools/draw-blocks.py`: `groups`/`mapping`/`chips`/`sequence`). If the
  kit has no layout that draws a cycle, write the transitions as the kit's declared rows (the
  table the kit renders) and draw the diagram only where its edges can express the back-edges;
  say in the record which you did. Do not hand-draw the cycle.
- The state diagram's labels are the handler's names (the ticket's own witness: "the state
  diagram's branches match the player handler's names"): a state or an edge is named with the
  routine or the flag the declarations and the chapter use, never a new invented word.
- Every row comes from the chapter or the declarations; a row you cannot source is a row you
  drop. A malformed figure must fail `guide build`.

### A3 — the witnesses and the landing

- `$CLI guide build` then `$CLI guide check` on the guide: **0 failures**; the rebuilt page carries
  **0** non-anchor hrefs and every figure's inline SVG; quote its new byte count and sha256 once.
- `check-citations` with the **four** projects, the store and the ledger: **0 unresolved**; quote
  its JSON.
- the banned-token grep over `guide/*.md`: **0**.
- **every figure read back from its render**: each figure's states/rows/labels against the
  chapter and the declarations, in the record.
- `wc -l` before/after; `git diff --stat` lists only chapters 10, 11 and 12 (plus a README TOC
  line if one became false).
- The record: `docs/handoffs/the-st-575-after-chapters-10-12.md` and the brief rewritten as the
  closing state, in a `the-st` worktree off `origin/main`, pushed `HEAD:main`; PR in
  `the-st-software` merged as `Merge #575: …`; ticket closed with the table.

## 3. The bar to reproduce

- On `13fda083` / `c2f3b8c`: 17 files, 2 556 lines; `check-citations` 17 / 219 / 0 / 332 / **0
  unresolved**; banned-token grep **0**; page 2 602 212 B, sha256 `63d6e250…`; `img/` 65 files,
  `audio/` 35; `levels.json` sha256 `6e65d07a…7047`; `the-st` sources content-address `5dfcaf98…`.
- After: `guide check` **0 failures** on the rebuilt page; `check-citations` **0 unresolved**;
  banned grep **0**; three figures declared and rendered, each read back; chapters 10, 11 and 12
  only; `the-st` sources unchanged; the page's size/sha quoted from the run after the last edit.

## 4. Traps

1. **Do not edit the code excerpts.** #576 (E1) converts them to the v2 notation later.
2. **Labels stay.** Chapters 10 and 12 carry `measured` sentences and chapter 11 none; a new
   number is *(static)* unless a run in this sitting saw it, named with its instrument.
3. **The banned-token list is the gate's input.** Do not edit `banned-tokens.txt`; prefer rewording.
4. **No addresses outside chapter 5 and the excerpts** — chapter 12 already prints `$FFFFFC00`,
   `$FFFFFC02` and the three byte addresses, chapter 10 prints the death request `0x03DB1A` and
   chapter 11 the flag `0x03B4B0`: those stay. A **new** figure or sentence names routines,
   flags and fields; the offsets in a schema are layout, not memory addresses.
5. **Do not add the later tickets' widgets**: no audio player (#562 — chapter 13's), no stitched
   or interactive map (#566), no overlay (#567), no GIF (#568), no external art (#570), no v2
   excerpts (#576).
6. **`the-st-software`'s hourly `SNAPSHOT` `git add -A`**: commit only in
   `/opt/data/the-st-wt/575-chapters-software`, push `HEAD:main`, rebase if a SNAPSHOT landed.
7. **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`).
8. **The kit's fence names are #571's.** Read #571's brief and the builder's README.
9. **Sibling sessions edit chapters 4–5, 6–7 and 8–9.** Do not edit their prose; a defect you find
   in theirs (e.g. the "±2 rows" of `06:202`/`08:90`) is named in the record and filed under its
   ticket, not silently in your branch. Rebase if a sibling changed a shared file.
10. **The page is stale until rebuilt.** Rebuild with `guide build` after the last edit and quote
    its size and sha once; never rebuild by hand.

## 5. Reading list

- Ticket **#575**; map **#549**; the figure kit **#571** and the builder **#565** (their briefs and
  the builder's README).
- `revivals/rick-dangerous/guide/10-the-player.md`, `11-score-lives-highscores.md`,
  `12-input.md` — read them whole.
- `project/body/decl/declarations.c` (`struct Entity`, `game_over_flag`, `bonus_timer_*`,
  `ikbd_*`, `key_code`, `score_bcd_*`), `project/body/src/statements.c`
  (`player_update_handler`, `player_die`, `bonus_timer_tick`, `bonus_timer_finish`, `ikbd_isr`,
  `palette_cheat_toggle`, `enter_high_score`), `project/body/compile --verify`.
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the six rules, the second
  pass's rules, the pitfalls, the checklist.
- `the-st/book/tools/draw-blocks.py`, `draw-timing.py` — the precedent the kit mirrors.
