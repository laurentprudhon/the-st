# #573 — chapters 6–7: the after-record

> **Landed 2026-12-27** on `the-st` `origin/main` `9a5eb94e` (the brief's base was `13fda083`;
> #565 the guide builder and #571 the figure kit had landed, so §0's precondition passed; #575
> landed mid-sitting, PR #28 / `97c41c6`, and the branch was rebased on it). The guide work is
> `the-st-software` commits `542bb0a` (branch `573-chapters-6-7`, PR **#29**, merged as
> `772ebce`, `Merge #573: Chapters 6–7: the boot flow and the screen, with four figures`) and
> `7b2e496` (PR **#32**, merged as `cfc5b00`, `Merge #573: the flip_screen excerpt restored to
> the code's bchg.b`) — the merged `main` is `cfc5b00`. Ticket **#573** (map #549, handle D5) is
> done; the closing brief is `the-st-573-chapters-6-7.md`.

The two chapters were rewritten for progression — every forward use introduced at first use,
every screen the game can sit on named as a state with the routine or trigger that leaves it —
and given four figures declared as the figure kit's fenced tables and rendered by
`analysis-cli guide build` as inline SVG: 6·1 the screen flow (`blocks`/`edges`/`layout` flow,
14 states, 22 edges), 7·1 a pixel, a plane, a colour (`bits`), 7·2 the map byte's pipeline
(`blocks`/`edges`/`layout` map, 7 blocks, 6 edges), 7·3 a frame, a flip, a fade (`grid`/`signals`,
5 lanes over 160 ms). Every claim, number, *(static)*/ *(measured)* label and code excerpt is
kept; the five excerpts are byte-identical to the previous tree except the one comment word
the brief asked for (`level_load`'s `banner_first`). `banned-tokens.txt` and the figure kit
were not edited; `the-st` sources are unchanged.

## commits

- `the-st-software` `542bb0a` — `guide: chapters 6–7 rewritten for progression, with four figures (#573)`: the two chapters, the rebuilt
  `rick-dangerous-guide.html`, and the README lines whose counts became false.
- `the-st-software` PR #32 merged as `cfc5b00` — `7b2e496`: restores the `.b` suffix of one
  instruction in the `flip_screen` excerpt's provenance comment (`bchg.b #7,$0003AED8`), page
  rebuilt, README page numbers updated.
- `the-st` docs commit on `origin/main` — this record and the brief rewritten as the closing
  state (docs/ only; the source content address below is unchanged).

## the bar, before and after (`the-st-software` `main`)

| witness | before (`97c41c6`, #575's merge) | after (`cfc5b00`) |
|---|---|---|
| guide files / lines (`wc -l *.md`) | 17 / 2 748 | 17 / 2 984 |
| chapters 6 / 7 lines | 234 / 219 | 366 / 323 |
| `guide build` | 2 653 957 B, sha256 `0887f604…`, figures 3, lines 2 676 | **2 700 407 B, sha256 `113d9c4fb6e4dab4f02a5efbcada8a807e209da6ac90fd94b87edf57f3cd1a15`**, figures **7**, lines 2 912, 17 chapters, clean |
| `guide check` | clean, 0 failures, 3 svgs, 127 hrefs, 126 anchors, 127 ids, 62 data URIs, 0 banned tokens (22 rules) | **clean**: 0 failures, 127 hrefs (all in-page anchors or the one SNDH download), 126 anchors, 132 ids, 61 srcs, 62 data URIs, 2 palettes of 32 chips, 0 directives, 0 collapsed lists, 0 banned tokens (22 rules), **7 svgs** |
| `check-citations` (four projects, store, ledger) | 17 / 219 / 0 / 379 / 0 unresolved | **17 / 219 / 0 / 403 / 0 unresolved**, clean, `gaps: []` |
| banned-token grep over `guide/*.md` | 0 | **0** |
| code excerpts | 2 + 3 | 2 + 3; chapter 6 differs only in the `banner_first` comment word, chapter 7 **byte-identical** |
| `the-st` source content address (`git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum`) | `d0bb9834…` | `d0bb9834…` (unchanged) |

The figures count moved 3 → 7 (this ticket's four); mentions moved 379 → 403 (the new
backticked names: `level_select_flag`, `level_unlock_count`, `banner_first`, `end_screen_flag`,
`game_over_flag`, `game_entry` already there). `levels.json` sha256 `6e65d07a…7047`, `img/` 65
files, `audio/` 35 unchanged. The page is reproduced byte-for-byte by `guide build` on a clean
`origin/main` checkout.

## the figures, read back from their renders

Each render was opened in a browser over localhost (the guide page is UTF-8; a bare SVG file
without a charset declaration shows `≤`/`≥` as mojibake — check the page) and its SVG parsed
beside its fence rows.

- **6·1 — the screen flow (flow layout, 4 × 4 grid, 14 blocks, 22 wires, 3 legend groups).**
  Boxes read back: startup · the logo wait · title and attract loop · level_start · level_load ·
  briefing · play loop · the pause spin · screen exit · level complete · the death animation ·
  game over / end screen · name entry · back to the title. Wires read back (from → to, group):
  startup→logo (flow, `the 11 steps`); logo→title (flow, `175 frames`); logo→level_start
  (trigger, `fire at once`); title→level_start (trigger, `fire`); title→title (state, `fade, 175
  frames`); level_start→level_load (flow, `read the record`); level_load→briefing (flow,
  `level_briefing`); briefing→play (trigger, `fire`); play→pause (trigger, `P (0x19)`);
  pause→play (trigger, `P again`); play→exit (trigger, `x ≤ 0 or x ≥ 232`); play→title
  (trigger, `Esc (0x01)`); play→death (state, `dying`); exit→play (flow, `a matching entry`);
  exit→complete (flow, `next 0xFFFFFFFF`); complete→level_load (flow, `the next record`);
  complete→gameover (state, `end_screen_flag`); death→play (flow, `lives left`);
  death→gameover (flow, `no lives left`); gameover→name (flow, `60-frame countdown`);
  name→again (flow, `returns`); again→title (flow, `title_screen_loop`). All 14 titles and 22
  wire pairs match the declared rows (checked by parsing the SVG's boxes and path endpoints);
  no wire crosses a block and no label sits over a block or another label (the kit's audit;
  the rendered crop was read as well). Legend: a control step (flow) · a state change (state) ·
  an input event (trigger). The figure note's phrase is the chapter's claim: the play loop's
  flip and wait span two vertical blanks.
- **7·1 — a pixel, a plane, a colour (bit plate, 880 × 341.5, 11 bit columns).** Rows read
  back: `a scanline byte` bits **0..7** kind `bit` (`eight pixels — one bit per pixel; bit 7 is
  the leftmost pixel`); `the pixel` bits **0..3** kind `index` (`the colour index — plane 0 is
  the low bit, plane 3 the high bit`); `palette $0RGB` **0..2** `colour` red, **4..6** green,
  **8..10** blue (`3 bits` each). The rendered cells filled match: cells 7..0 grey, 3..0
  orange, 10..8 / 6..4 / 2..0 magenta with 7 and 3 empty. Note read back: `one group of sixteen
  pixels is eight bytes: bytes 0, 2, 4, 6 carry plane 0 to 3 of the left eight pixels, bytes 1,
  3, 5, 7 the right eight; a scanline is 40 groups = 160 bytes`.
- **7·2 — a map byte becomes a tile on the screen (map layout, 880 × 906, 7 boxes, 6 wires).**
  Boxes: a map byte · macro_tile_table · render_map_buffer · draw_tilemap · the tile set · the
  hidden screen page · flip_screen. Wires: map byte→macro_tile_table (data, `the byte picks
  one`); macro_tile_table→render_map_buffer (data, `16 tile numbers`);
  render_map_buffer→draw_tilemap (data, `the 44 rows of tile numbers`); the tile
  set→draw_tilemap (data, `tile number × 32 = its pixels`); draw_tilemap→hidden page (video,
  `drawn into the hidden page`); hidden page→flip_screen (video, `the flip puts it on the
  display`). Legend: the display fetch (video) · data moving (data). The note says the tile set
  hangs off `draw_tilemap` rather than standing in the chain, which is the code's own order
  (the brief's chain listed the tile set between the macro table and `render_map_buffer`; the
  chapter and the figure follow `draw_tilemap`'s lookup).
- **7·3 — a frame, a flip, a fade (timing graph, 900 × 441.5, 160 ms, step 5 ms, major 20 ms,
  5 lane waveforms).** Lanes: `vbl_isr` pulses 0–5, pitch 20, count 8 (50 Hz); `the game's
  pass` 5–20, pitch 40, count 4; `flip_screen` 20–25, pitch 40, count 4; `wait_vblank` 25–40,
  pitch 40, count 4; `palette_fade_in` 0–5, pitch 20, count 8 (`one step per frame: the
  thresholds go 7 → 0`). Ticks 0 → 160 ms every 20 ms; axis caption `160 ms · one step every
  5 ms · labelled every 20 ms`; note `eight frames of 20 ms; phase widths are the drawing's
  convention, the order and the two-frame pass are the code's; the last lane is the fade on
  its own eight frames`. Waveforms read back in the render: 8 VBL pulses, 4 pass bands, 4 flip
  pulses, 4 wait bands, 8 fade pulses; no label overlaps another or leaves the frame.

## the measured claim (7·3, and chapter 6's pointer to it)

The brief allowed the figure to be labelled *(static)* if no run was taken; a run was taken so
the chapter's rhythm sentence is *(measured)*.

- **Instrument and run**: `analysis-cli keys roms/emutos-1.4/etos256uk.img --floppy
  /opt/data/the-st/store/05a43357dff2f9ab.st --frames 2250` with the S4 start schedule
  (`--scancode 0x14:1300:1301 --scancode 0x39:1600:1601 --stick 1:0x80:1700:2100 --stick
  1:0x08:2200:2225 --scancode 0x19:2240:2241`), `--peek` of `0x03B1AC` (`rng_state_0`, 4 B)
  and `--peek-diff` over it (the watch is per frame boundary over the whole run).
- **Numbers**: the player's x (`0x03C33E`) reads `0008` from frame 1701 (the level loaded);
  `rng_state_0` (seeded at frame 1320) then changes **244 times, at frames 1753, 1755, … 2239 —
  every gap exactly 2 frames** (243 gaps), and not once between the `P` press at frame 2240
  and the run's end at 2250 (the pause spin). `rng_next` is called once per play-loop pass, so
  a pass is two frames.
- **What the chapter says**: *(measured: on a live run of the game's first screen, watched at
  every vertical blank, the random state that each pass advances changed 244 times from frame
  1753 to frame 2239 — every step two frames — and stopped when P was pressed.)* The instrument
  and the schedule live in this record; the chapter carries the run in the book's own measured
  voice, as chapters 10 and 12 do.

## what the session found beside the ticket

- **Fixed in `542bb0a`:** chapter 6 said an exit entry matches `(y >> 3) + scroll_x` "±2 rows,
  i.e. about 16 pixels". `check_level_exit` tests `0 ≤ player row − exit row ≤ 2` (`cmp 0; blt`,
  `cmp 2; bgt`) — from the entry's row to two rows below it, never above. The sentence now
  says so, and figure 6·1's exit arrow carries `next 0xFFFFFFFF` while the prose keeps the
  one-sided comparison.
- **Fixed in `542bb0a`:** the `level_load` excerpt's comment `/* mission text length */` on the
  word read from `a0 + 0x0E` was wrong: that word is `LevelDef.banner_first` (`level_briefing`
  draws six consecutive glyphs from it, one per text row). The comment is now
  `/* banner_first: the six briefing glyphs */` and the prose calls the field the banner.
- **Fixed in `542bb0a` beyond the brief:** chapter 7 said "the game does one pass of its work
  per frame". `flip_screen` waits for one vertical blank and the `wait_vblank` after it for the
  next, so a pass spans two blanks; the measurement above confirms it (frame 7's prose,
  chapter 6's step 4 and figure 7·3's lanes now say two blanks / two frames).
- **Fixed in `542bb0a`:** chapter 6's level-select paragraph printed two addresses
  (`0x03B4B0`, `0x03B4AE`); they are named `level_select_flag` and `level_unlock_count`, as the
  declarations call them (chapter 5 keeps the addresses).
- **Caught after the merge, fixed in `cfc5b00` (PR #32):** the chapter 7 rewrite had typed
  `bchg #7,$0003AED8` where the code's comment is `bchg.b #7,$0003AED8`. Extracting every
  fenced ```c block and diffing it against the parent is what caught it; with the fix, chapter
  7's three excerpts are byte-identical to `97c41c6` and chapter 6's two differ only in the
  `banner_first` comment.
- **READMEs updated in `542bb0a`:** both line counts `2 748` → `2 984`; `revivals/rick-dangerous/
  README.md`'s page size/sha (`2 700 407 bytes`, `113d9c4f…`), mention count (`403`), figure
  count (`7`) and anchor/id counts (`126` anchors, `132` ids).
- **Sibling residue (not this ticket's):** `08-the-levels.md` still says the exit row is
  compared "within 2 of his" (line 90) and calls the level record's word "the length of the
  text" (line 18) — those are **#574**'s (chapters 8–9), as the brief records; the declaration
  comment on `struct Exit` `+0x02` ("within 2 of it") is also worth one word when #574 lands.
  Neither chapter 6 nor 7 repeats the phrases.

- **Skill copies:** the two figure-kit pitfalls below were added to both copies of
  `the-st-game-revival/references/guide-writing.md` (repo and profile). The profile copy is
  otherwise ahead of the repo copy (it carries the builder, banned-token and `--project` lessons
  the repo lacks) — pre-existing drift reported, not reconciled in this docs commit.

## traps that turned out real

1. **A label on a wire between two same-row adjacent blocks has ~60 px of width (≈ 8 characters)
   — the same trap #575 recorded**; a longer label must sit on a vertical corridor or a row
   gap. A label longer than 17 characters wraps to two lines, and a two-line label (27 px high)
   cannot share a 56 px row gap with a second label: `lives left: restore` beside `game over
   flag` on the two opposite wires of one gap failed `figure-geometry` until both were
   shortened to one line (`lives left`, `dying`).
2. **Two opposite wires between the same pair of blocks do not overlap**: the kit spreads the
   terminals on a side to 1/3 and 2/3, so each wire gets its own x (or y) — the labels still
   compete for the single row gap.
3. **The layout is chosen for label placement, not only for looks**: same-column edges spanning
   more than one row and adjacent-column edges spanning more than one row route along a
   corridor whose label lands on a middle row's block; multi-column edges (|Δcol| ≥ 2) and
   diagonals (|Δcol| = |Δrow| = 1) route through the row gaps and fit any label. A ~2 000-trial
   random search over 4 × 4 cells with that rule as the cost found a 14-state layout with all
   22 edges legal in seconds; a hand layout failed eight labels.
4. **Read every code excerpt back against the parent** (extract ```c blocks, diff): the only
   difference allowed is the comment word the brief names. The first landing slipped a `.b` in
   a provenance comment and needed PR #32; the check is ten lines of Python.
5. **`#575` landed mid-sitting**: rebase the guide branch on `origin/main`, reapply only the
   two chapter files, rebuild the page (0.1 s), re-take every witness on the rebased tree, and
   re-count the total lines for the READMEs (they were already 2 748 from #575).
6. **The brief's baseline and one sentence were stale**: the page size/sha it quotes
   (`2 602 212` / `63d6e250…`) predate #565 and #575, and its "one pass per frame" was a code
   reading the measurement overturned. Take the bar on the tip and measure a timing claim before
   printing it.
7. **An inline SVG opened as a bare file shows `≤`/`≥` mojibake**; the guide page declares
   UTF-8 and renders correctly. Read the built page, not a stripped SVG file.

## the bar as it now stands (`the-st-software` `cfc5b00`, `the-st` `main` `9a5eb94e` + this docs commit)

`guide build` 2 700 407 bytes, sha256 `113d9c4fb6e4dab4f02a5efbcada8a807e209da6ac90fd94b87edf57f3cd1a15`,
17 files, 2 912 lines (of 2 984 in the files), 7 figures, clean; `guide check` clean (0
failures, 7 svgs, 0 banned tokens over 22 rules, 127 hrefs all in-page or the one SNDH
download); `check-citations` 17 files, 219 address tokens, 0 pairs, 403 mentions, 0 unresolved,
clean; banned-token grep 0; chapter 7 excerpts byte-identical to `97c41c6`, chapter 6's one
comment word; `the-st` sources `d0bb9834…` unchanged; `img/` 65, `audio/` 35, `levels.json`
`6e65d07a…7047`.
