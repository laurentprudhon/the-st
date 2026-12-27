# #573 — chapters 6–7: boot flow and graphics, with diagrams and timing graphs

> **Brief written 2026-12-27 on `origin/main` `13fda083`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 readings were run end to end; the guide is `the-st-software` `main` `c2f3b8c`
> (after #569 `d8bcdbf` and #563 `463743b`/`c2f3b8c`). Ticket **#573** (map #549, handle D5), open,
> unassigned — one sitting in `the-st-software`, `revivals/rick-dangerous/guide/` only.
>
> **Still blocked by #571 (D3, the figure kit)**, which is blocked by **#565** (C3, the guide
> builder, open and assigned). #569 (D1) landed in `d8bcdbf` and is closed. **§0's precondition
> decides whether this sitting may start**: if the builder's `guide` verb or the figure kit is not
> on `main`, take nothing and say so.
>
> It writes chapters **6 and 7** only. #572 (4–5, 15), #574 (8–9) and #575 (10–12) are parallel
> sessions on the other chapters; #570 (external art), #562 (audio), #566–#568 (maps, overlays,
> GIFs), #576 (the v2 excerpts) and #577 (the closing sweep) come after.

## Next ticket

**#573** — the boot flow and the graphics. The reader who finishes it can follow the game from
power-on to the high-score table as one state machine, and can explain how one Atari ST scanline
becomes sixteen colours and how one map byte becomes a tile on the screen — with the pictures that
carry both.

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-573; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 573-chapters-6-7 /opt/data/the-st-wt/573-chapters origin/main
cd /opt/data/the-st-wt/573-chapters
dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 573-chapters-6-7 \
    /opt/data/the-st-wt/573-chapters-software origin/main
G=/opt/data/the-st-wt/573-chapters-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/573-chapters-software/revivals/rick-dangerous/project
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
| `06-boot-and-screens.md` | 234 | 0 | 2 (`level_load`, the briefing text loop) | 1 (and the convention line at 06:6) | Starting up · The title screen and the attract screen · Starting a game (the level select · `level_load` · the briefing) · The play loop · Leaving a screen, leaving a level · Game over, the end screen, and the high scores · What the flow never does |
| `07-graphics.md` | 219 | 9 + 2 palette swatch placeholders | 3 (`flip_screen`, `palette_fade_in`, `draw_glyph`) | 0 | What a colour is, and how it is stored · Two screens: double buffering · Palettes and fades · Glyphs, tiles and text · Sprites · Pictures and banners · The scenery, scrolling and the screen as the code composes it |

- **Chapter 6 is read before chapters 7–13 and uses, without defining, what they define.** That
  is the progression gap the rewrite closes (one sentence at first use, or a "chapter N" pointer —
  never a moved section). The measured list: `ikbd_init` / `ikbd_send` (lines 24–25, chapter 12) ·
  `sound_timer_install` on the `$134` vector (line 26, chapter 13) · `sound_play` (28, 154, 220,
  chapter 13) · `palette_fade_in` / `palette_fade_out` and the word **fade** (44–45, chapter 7) ·
  the **scripted entity** (149–153, chapter 9) · the **game over flag** and `player_state_restore`
  (170–175, chapter 10) · `scroll_left` / `scroll_right` (177, chapters 7–8) · the **bonus
  countdown** (180, chapter 11) · the **exit table** and the ten-byte exit entry (200–204,
  chapter 8). Chapter 7's own forward uses are fewer: "chapter 8"'s map and macro tile (176,
  207–219) and the HUD (158, chapter 2).
- **Two sentences contradict the code** (measured on `project/body/src/statements.c`; check both
  before rewriting, and fix only this chapter's):
  - `06:202` — "compared with the player's `(y >> 3) + scroll_x`, ±2 rows, i.e. about 16 pixels".
    `check_level_exit` (`@ 0x0003B60C`) accepts a match when **`0 ≤ (y >> 3) + scroll_x − exit->x
    ≤ 2`**: `d1 = player_row; d1 -= exit->x; cmp_w(0, d1w); blt → next; cmp_w(2, d1w); bgt → next`
    — the player's row from the entry's row to two rows **below** it, never above. The same
    phrase stands in `08:90` ("within 2 of his") and in the declaration's own comment
    (`struct Exit`, `+0x02`: "within 2 of it") — **chapter 8 is #574's**; the figure you draw must
    show the code's comparison, and the chapter 8 sentence is filed in the record as the sibling
    ticket's to fix.
  - `06:109` — the excerpt's comment `/* mission text length */` on the word read from `a0 + 0x0E`.
    That word is `LevelDef +0x0E` = `banner_first`: `level_load` passes it in `d0w` and
    `level_briefing` writes it into `briefing_title[0..5]` (six consecutive glyph indices) at six
    rows (`d0w += 0x0500` per iteration) — the six-glyph banner at the top of the briefing screen,
    not a length. The parallel row `08:18` ("the length of the text") is **#574's**; fix this
    chapter's comment word and say so.
- Chapter 6's one `measured` sentence (`06:83`, the fresh boot's zero flags) is true and stays
  labelled (line 6 is the chapter's standing convention, not a measurement). Chapter 7 carries
  **no** `measured` sentence: every timing number in it (the 8-frame fade, the 175-frame waits, the
  eight 8-pixel scroll steps) is read from the code and is *(static)*.
- Chapter 7's own numbers for the figures: 320 × 200, 16 colours, the palette word `$0RGB` at
  `$FFFF8240`, four bitplanes (plane 0 low bit, plane 3 high bit), a scanline 160 B = 40 groups of
  16 pixels (8 bytes each: even offsets 0/2/4/6 the left eight pixels' plane bytes, odd 1/3/5/7 the
  right eight), a byte 8 pixels MSB first, 32 000 B per page, the two pages at `0x070000` and
  `0x078000`, `flip_screen` toggling bit 15 and writing `$FFFF8201`/`$FFFF8203`, the fade's eight
  steps of one frame per colour with thresholds 7 → 0, the two tilesets 256 tiles of 32 B, the
  macro-tile table 256 × 16 B (a 4 × 4 square of tile numbers per 32 × 32 block), the tile buffer
  44 rows × 32 B (`tilemap_buffer`, `0x03BD6A` in the declarations), `draw_tilemap` copying 24
  rows (192 px), the 256 sprite frames of 336 B (32 px × 21 rows, one longword per plane).
- The declarations (`project/body/decl/declarations.c`) are the authority for names and sizes a
  figure shows; `project/body/compile --verify` prints `equal: true` on the image sha256
  `e4afba32…6ae6b`. #563's `revivals/rick-dangerous/tools/levels.json` (sha256 `6e65d07a…7047`)
  carries the map offsets and the palettes if a figure needs one — read it, do not retype a word.
- Forward references in these chapters: 6 → chapters 1, 2, 7 (×2), 10, 11 (×2), 12; 7 → chapters 2,
  8 (×2).

## 2. The asks, in order

### A1 — the prose rewrite for progression (chapter 6, then 7)

Keep every claim, every table row, the *(static)* / *(measured)* labels and the code excerpts
(comments included, save the one correction in §1). What moves is **order and first use**:

1. **Chapter 6** — introduce at first use what the reader has not met (the list in §1): each gets
   one sentence or a "chapter N" pointer, never a promise. The flow reads as one machine: the 11
   startup steps and the play loop's 7 steps are already ordered; make each list say what the step
   is *for* and what would break without it, and name the state the game is in at the end of it
   (that is the state diagram of A2 in words). Fix `06:202`'s tolerance to the code's comparison;
   fix `06:109`'s comment word.
2. **Chapter 7** — open the bitplane section with the picture (A2, 7·1) before any routine; say why
   the interleave was built for speed (eight `move.b` per row, no multiplication, no shift per
   pixel, no colour lookup — already there, keep it); keep the existing nine images and the two
   palette swatches; the pipeline section names macro tile before the map uses it.

### A2 — the figures (the kit's fences, rendered by `guide build`)

Four drawings, each declared in the chapter as the kit's fenced block and rendered to inline SVG
by `guide build` (no hand-drawn SVG, no file in `img/`). Kind names are what each figure *is*;
take the kit's own layout:

| figure | kind | the rows it declares (from the chapter) | read back from |
|---|---|---|---|
| 6·1 the screen flow | state diagram | the states: startup · the 175-frame logo wait · title/attract loop · `level_start` (level select when both flags are set) · `level_load` · briefing · play loop · the pause spin · screen exit (`check_level_exit`) · level complete · the death animation · game over / end screen · name entry · back to title. Each transition labelled with its routine and its trigger (fire button, Esc `0x01`, P `0x19`, the screen edge x ≤ 0 / x ≥ 232, `0xFFFFFFFF` in the exit entry, the 60-frame countdown) | its render + the rows printed beside it |
| 7·1 a pixel, a plane, a colour | drawing | one 16-pixel group of a scanline: bytes 0, 2, 4, 6 = plane 0..3 of the left eight pixels, bytes 1, 3, 5, 7 = plane 0..3 of the right eight; a pixel's four bits (plane 0 low, plane 3 high) → the 4-bit colour index → the palette word `$0RGB` at `$FFFF8240` → 3 + 3 + 3 bits of colour; a byte is 8 pixels MSB first; a scanline is 40 groups = 160 B | same |
| 7·2 map byte → macro tile → tile → screen | chain / pipeline | map byte (one per 32 × 32 block) → `macro_tile_table` (256 × 16 B, a 4 × 4 square of tile numbers) → the tile set (`tiles_level_a` / `tiles_level_b`, 256 × 32 B each) → `render_map_buffer` (44 rows × 32 B, the buffer at `0x03BD6A`) → `draw_tilemap` (24 rows = 192 px) → the hidden screen page → `flip_screen` | same |
| 7·3 a frame, a flip, a fade | timing graph (frame grid) | the VBL interrupt at 50 Hz → the handlers (`vbl_isr`) → the game draws into the hidden page → `flip_screen` spins until `vblank_counter` moves, then writes `$FFFF8201`/`$FFFF8203` → `wait_vblank`; and `palette_fade_in` as eight frames, one step per frame, thresholds 7 → 0 for the red, green and blue field of each of the 16 colours | same |

- **A cyclic machine is a state diagram, not a chain.** The kit's layouts are #571's — read its
  README (and the-st's `book/tools/draw-blocks.py`: `groups`/`mapping`/`chips`/`sequence`). If the
  kit has no layout that draws a cycle, write the transitions as the kit's declared rows (the
  table the kit renders) and draw the diagram only where its edges can express the back-edges;
  say in the record which you did. Do not hand-draw the cycle.
- A frame-timing claim the chapter does not already make is a number to **take**, not to invent:
  the numbers above are read from the code (static). The ticket's witness asks for "a frame
  timing claim quoted from the measured run the chapter names" — the chapter names no run; if you
  take one (a live boot with the harness or a trace instrument, the way chapter 12's and chapter
  6's measured sentences were taken), name the instrument, the run and its numbers beside the
  figure, and label the sentence *(measured)*; if you do not, mark the figure *(static)* and say
  in the record that no measured run was named.
- Every row comes from the chapter, the declarations or `levels.json`; a row you cannot source is
  a row you drop. A malformed figure must fail `guide build`.

### A3 — the witnesses and the landing

- `$CLI guide build` then `$CLI guide check` on the guide (args as #565's README gives them):
  **0 failures**; the rebuilt page carries **0** non-anchor hrefs and every figure's inline SVG;
  quote its new byte count and sha256 once, after the last edit.
- `check-citations` with the **four** projects, the store and the ledger: **0 unresolved**; quote
  its JSON (`guideFiles`, `addressTokens`, `mentions`, `unresolved`).
- the banned-token grep over `guide/*.md`: **0**.
- **every figure read back from its render**: each figure's boxes, wires and labels against its
  declared rows, written into the record.
- `wc -l` before/after per file; `git diff --stat` lists only chapters 6 and 7 (plus a README TOC
  line if one became false).
- The record: `docs/handoffs/the-st-573-after-chapters-6-7.md` and the brief rewritten as the
  closing state, in a `the-st` worktree off `origin/main`, pushed `HEAD:main`; PR in
  `the-st-software` merged as `Merge #573: …`; ticket closed with the table.

## 3. The bar to reproduce

- On `13fda083` / `c2f3b8c`: 17 files, 2 556 lines; `check-citations` 17 / 219 / 0 / 332 / **0
  unresolved**; banned-token grep **0**; page 2 602 212 B, sha256 `63d6e250…`; `img/` 65 files,
  `audio/` 35; `levels.json` sha256 `6e65d07a…7047`; `the-st` sources content-address `5dfcaf98…`.
- After: `guide check` **0 failures** on the rebuilt page; `check-citations` **0 unresolved**;
  banned grep **0**; four figures declared and rendered, each read back; chapters 6 and 7 only;
  `the-st` sources unchanged; the page's size/sha quoted from the run after the last edit.

## 4. Traps

1. **Do not edit the code excerpts** beyond the one comment word of §1. #576 (E1) converts them
   to the v2 notation later.
2. **Labels stay; a new timing claim gets its label.** The code's numbers are *(static)*;
   *(measured)* only for a run taken in this sitting, named with its instrument.
3. **The banned-token list is the gate's input.** Do not edit `banned-tokens.txt`; prefer rewording
   a true hit.
4. **No addresses outside chapter 5 and the excerpts.** Chapter 6 already prints a few in its
   `level_load` excerpt and its text (the `$134` vector, the `0x03B4B0` flags) — those stay as they
   are; a **new** figure or sentence in chapters 6–7 names routines and fields, not addresses. The
   hardware addresses the two chapters already print (`$FFFF8201`, `$FFFF8203`, `$FFFF8240`) stay
   where they are.
5. **Do not add the later tickets' widgets**: no audio players (#562), no stitched or interactive
   maps (#566), no overlays (#567), no GIFs (#568), no external art or credits (#570), no v2
   excerpts (#576).
6. **`the-st-software`'s hourly `SNAPSHOT` `git add -A`**: commit only in
   `/opt/data/the-st-wt/573-chapters-software`, push `HEAD:main`, rebase if a SNAPSHOT landed.
7. **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`).
8. **The kit's fence names are #571's.** Read #571's brief and the builder's README; do not copy
   the-st's `book/tools` names into the guide if the kit named them differently.
9. **Sibling sessions edit chapters 4–5, 8–9 and 10–12.** Do not edit their prose; `08:90`'s
   "within 2" and `08:18`'s "length of the text" are #574's to fix — file them in the record as
   the sibling's, not silently in your branch. Rebase if a sibling changed the same shared file.
10. **The page is stale until rebuilt.** Rebuild with `guide build` after the last edit and quote
    its size and sha once; never rebuild by hand.

## 5. Reading list

- Ticket **#573**; map **#549**; the figure kit **#571** and the builder **#565** (their briefs and
  the builder's README).
- `revivals/rick-dangerous/guide/06-boot-and-screens.md`, `07-graphics.md` — read them whole;
  `project/body/src/statements.c` — `check_level_exit` (`0x0003B60C`), `level_load` (`0x0003D174`),
  `level_briefing` (`0x0003D1E0`), `flip_screen`, `palette_fade_in`, `draw_glyph`.
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the six rules, the second
  pass's rules, the pitfalls, the checklist.
- `the-st/book/tools/draw-blocks.py`, `draw-timing.py` — the precedent the kit mirrors.
- `revivals/rick-dangerous/project/body/decl/declarations.c`, `revivals/rick-dangerous/tools/levels.json`.
