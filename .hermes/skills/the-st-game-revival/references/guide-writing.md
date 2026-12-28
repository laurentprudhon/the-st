# The guide, written for a human reader

The owner's rules, measured once on the Rick Dangerous guide (2026-12-22, ticket #505) after the
#477 campaign had produced a mechanics document written for someone who knew the machine.

## The six rules

1. **Outside the memory map, no addresses.** A paragraph names the routine or the variable the
   analysis devised — `player_die`, `level_setup`, `tile_collision_test` — never its address.
   Addresses are written in the memory-map chapter (in full) and in the code excerpts only
   (where the project keeps them in its comments).
2. **A vocabulary for an average reader, and every machine mechanism introduced before use.**
   A reader who never saw an Atari ST must be able to follow: what a bitplane is, what the
   vertical blank is, what the PSG is, what the keyboard processor is — each gets its one-page
   introduction (a paragraph and a small table) before the chapter that uses it.
3. **Explain, don't compress.** The compact style that reads well to the author is hard for a
   human: give context, say what a thing is for, name the consequence. A list of facts becomes a
   paragraph; a paragraph becomes a section with its point.
4. **Sound and music as artefacts, not only images.** Record the game's own output and embed it
   next to the text (`<audio controls preload="metadata" src="audio/<clip>.mp3">`), plus the
   SNDH file as a download.
5. **Real excerpts of the reversible C as fenced code sections** for the critical algorithms,
   taken verbatim from `src/statements.c` (a scratch helper prints a function with its
   `/* 0x… */` entry comment; the comments added around a verbatim block are allowed, the code
   is not retyped).
6. **A player's part beside the technical guide.** Since every map, trap and enemy was reversed,
   the guide opens with the player's chapters: the game (the story, the missions, the briefing
   texts in the game's own words), how to play (controls, HUD, the screen), and a **walkthrough**
   that lists every screen of every level with its exits and its objects — generated from the
   data, never typed by hand.

## The one-page manual (`00-manual.md`)

The book opens with a **one-page manual for the player** — for someone who has never played and
never heard of the machine, and it reveals no solution. Five parts (the owner's list):

1. **the story** — a summary, *sourced*: the original manual's text (Core Design / MicroProse
   1989; the English text is archived on archive.org under `rick-dangerous-en-de-it`), the
   reviews and encyclopaedias (MobyGames, Wikipedia, DOS Days), and the game's own briefing texts
   (quoted in full in chapter 1). Say where it comes from in a *Sources* line, and note where the
   printed manual disagrees with the release's code — its "up = jump", its "duck", its "jab with
   the stick" (the ST release has no jump, and the jab is the flat shot, chapter 2).
2. **the goal** — the four missions and what finishing one means, the six lives, the score.
3. **the controls to start** — boot the disk, the cracktro's one key (and `T` for the trainer),
   the title's fire button, the briefing's fire button, Space / Esc.
4. **the controls during the game** — the joystick-in-port-1 table exactly as measured on this
   release, and the three keyboard keys.
5. **how to make progress** — the mindset, no screen's solution: take your time, the traps are
   the game, the gun as a trigger (the manual's own "use your ammunition wisely"), dynamite
   opens what bullets cannot, the way out is a gap in the side of the room, death is cheap, the
   score (50 / 500 / 100 000 a life / the countdown).

Where it sits: `guide/00-manual.md`, linked from the guide's `README.md` before Part I, and the
first chapter section of the HTML edition (`('manual', 'Manual', '00-manual.md')` first in the
builder's `CHAPTERS` list after `about`). Web sources are named in the text, never as citations of
the C — the manual is prose, not a citation surface.

## The book's shape (17 files; the line count moves — quote `wc -l *.md` on the day)

`README.md` (About: the rules, two parts, where the sources are) then:

- **`00-manual.md`** — the one-page manual for the player;
- **Part I — Playing**: `01-the-game.md`, `02-how-to-play.md`, `03-walkthrough.md`;
- **Part II — Inside the machine**: `04-the-disk-and-the-machine.md` (what an ST is, what is on
  the disk, the boot chain), `05-memory-map.md` (the one chapter of addresses),
  `06-boot-and-screens.md` (the flow: title, select, briefing, play loop, exits, game over),
  `07-graphics.md` (bitplanes, palettes, pages, glyphs, tiles, sprites, scroll),
  `08-the-levels.md`, `09-the-cast.md`, `10-the-player.md`,
  `11-score-lives-highscores.md`, `12-input.md`, `13-sound.md` (with the audio players),
  `14-copy-protection.md`, `15-open-questions.md`.

Each markdown file opens with an `# N — Title` H1 (the HTML builder generates the ids from the
file list). `img/` holds the images the text references (`map_NN.png` for the 47 sub-screen maps,
the `map_spot_*` figures the second pass added, the title screen, the font, the tilesets, the sprite
sheets, the banners, the palettes as text); `audio/` holds the clips, `catalogue.json`, `render.py`
and `rick_dangerous.sndh`.

## How the parts are produced

- **The walkthrough (`03-walkthrough.md`)**: a scratch script reads the sub-screen records (map
  pointer → rows, exit table → side/row/next, spawn list → census by type) and writes the file —
  the intro paragraphs are the script's own text. Census naming: types 4–15 are *guards* (count
  them together), 16/17 *refills*, 18–21 *500-point items*, 22/23 *bonus token / bonus collect*,
  anything else `object N`. Never type a census by hand: 47 screens × 4 lists do not survive
  transcription.
- **The excerpts**: `excerpt.py <function>` prints the function verbatim from
  `work/body-project/src/statements.c` with its `/* 0x… */` comment. Quote a block, mark the
  elisions with `/* ... */`, and add `/* ... */` comments to explain what the code does.
- **The audio**: capture the emulator's own sound output (a scratch dotnet console on
  `Machine.Sound` / `Sound.BlockFirstTick` / `BlockCount` / `Block` / `BlockResampler`, 44.1 kHz,
  printing the sound state per frame); cut the windows on the frame log; ffmpeg `libmp3lame`
  mono 64 kb/s; write the measured facts next to the clips (song lengths in frames, loop or not,
  and what the recordings contradict in the prose).
- **The HTML edition**: `build_html.py` was a scratch script (markdown + `tables`, `fenced_code`,
  `attr_list`, `sane_lists`, `md_in_html`; embeds images, **audio** and the SNDH as data URIs;
  protects `<pre>` blocks from the inline-`code` regex; injects the palette swatches into the
  `<div class="sw-grid" id="pal-default">` placeholders; builds a sidebar TOC from the `h2`s and a
  filter box; a Download button that rebuilds the page from `document.documentElement.outerHTML`) —
  **scratch is pruned, so it is gone: the committed page is the reference** (its `<style>`, `<nav>`,
  `<script>`, `id` and `class` vocabulary), and the port reads the guide's own markdown subsets rather
  than a lost script.

## The second pass: a standalone, illustrated book

The owner's rules for the second reading of the book (a book must stand on its own and teach with
pictures). They govern this guide and should be built into the next title's from the start.

1. **Standalone voice — no trace of the project or the sessions.** The book never mentions
   `the-st`, the analysis workspace, tickets or PR numbers, sittings, campaigns, "the owner", a
   scratch script, or the writing of the book itself; the reader gets the fact, not how it was
   found or what is planned. Sweep the guide for those tokens before shipping (`the-st`,
   `the owner`, `sitting`, `campaign`, `ticket`, `#<digits>`, `analysis workspace`, `scratch`, a
   dated "rendered/rewritten" line) — git history keeps the archaeology. A web source is named
   as a source in the credits, its URL printed as text so the self-contained file makes no
   external request.
2. **Every chapter carries its own pictures.** Beside the images decoded from the game's data:
   crops of the box, manual and disk label and period screenshots (attributed, source URL and
   date in a credits section), and — the part that pays most — drawn schemas that are the visual
   form of the explanation: block diagrams, layout maps, state diagrams, timing and logic graphs.
   A chapter that explains a mechanism gets one figure per claim that needs drawing; the
   generator lives in the tooling, not in a hand-drawn SVG per release.
3. **All the sound, playable where the text mentions it.** Not a sampler: every tune and effect
   the tables hold is rendered and has a player/button at each mention (each row of the sound
   table, each sound id named in the cast/player chapters), with a catalog (id → kind, name,
   loop flag, duration, call sites). Render from the tracker engine over the whole booking table
   rather than recording each clip by hand. The channel table's own decode is the catalogue's
   authority (on the first title: 29 bookings = 9 music + 17 effect bookings + 3 timer lanes over a
   20-record effect table, and song→booking is not in order). **The renderer is a verb since #561**:
   `analysis-cli assets sndh render <driver> --body <project> --wavs <dir> --catalogue <file>`
   renders all 29 through the ported engine — songs, effects (continued by `sound_mix_update`) and
   the timer lanes (the ported Timer A ISR `sound_timer_isr`, which is command 2's, at the MFP rate
   its TACR/TADR bytes name) — and an analysis PSG synth; the title's own naming table and clip
   encode live with the guide (`guide/audio/render.py`). Do not record a clip by hand.
4. **Level maps are assembled, not listed.** Stitch the sub-screen maps per level from the exit
   data. The alignment rule: an exit on side S at row r goes to the destination screen; the
   destination's entry-scroll field (the exit record's `+8`) is the map position where the
   player arrives, so place the destination at `xB = xA ± 256`, `yB = yA + (r − entryScroll)*8`.
   Check the whole level by BFS: a chain level places with 0 conflicts; a maze level's back and
   self exits conflict — place by spanning tree and draw each conflicting edge as a labelled
   connector ("leads back to screen N"), never silently move a screen. Draw the sub-screen
   boundaries, discreet labels (level, sub-screen), and the entry and exit markers. In the text
   show it scaled to one screen width, clickable to a 1:1 scrollable view; later in the text the
   same map gains layers — enemies and items at their initial positions from the spawn records,
   and the collision masks/traps as colour overlays with one checkbox per type — and every
   animation the text mentions becomes a GIF generated from its frame list at the game's timing.
5. **Code excerpts in the typed, named notation.** Quote the reversible C only after its naming
   pass (see `the-st-disk-analysis` → `references/reversible-c.md`): every variable, struct and
   table named; each variable declared with its type and its storage location (a memory address
   or a register), initial value where relevant; operator/assignment forms where the declared
   type infers the instruction; the provenance comment (`// 0x0003B60C  movem.l d0/d1,…`) on
   the line above the statement; trailing explanation removed once the names carry it.
6. **The builders are tooling in the tree.** The HTML edition builder, the walkthrough
   generator, the map stitcher, the audio renderer and the figure generators were scratch
   scripts on the first book; for the next one they are `analysis-cli guide …` verbs (or the
   book's committed tools), with the per-title extractor beside the guide. A scratch builder
   that stays scratch is a cost paid again on the next title.

## The builder's hooks for chapter media (directives, inlining, the check)

A media ticket (a sound clip at every mention, a stitched map opened at 1:1, a GIF, an external picture) is
written against the builder's contract, not against the scratch page. Read
`src/TheST.Emulator/Analysis/Guide/README.md` for the current table, then these measured facts:

- **Directives** (`GuideMarkdown.cs` `RenderDirective`): `::audio{src=audio/x.mp3}` emits
  `<p><audio controls preload="metadata" src="data:audio/mpeg;base64,…"></audio></p>` and counts as a player;
  every other `::name{k=v …}` emits `<div class="guide-name" data-k="v" …></div>` with **only `src`/`href`**
  resolved through the asset cache; a `::` line the builder does not recognise passes `guide check` only after
  it is expanded — a leftover `::` fails `directive-unexpanded`. Raw HTML tags are the second hook: a raw
  `src`/`href` attribute is resolved the same way (and an external URL there is an `external-url` issue).
- **The builder inlines one data URI per asset file; repeats carry `data-asset`** (`GuideBuilder.cs` `DedupeAssets`):
  the first occurrence keeps `src="data:…"` and gains `data-asset="<file name>"`, every repeat is emitted with
  `data-asset` only and the page script fills its `src` from the first — quote the build's own `assets` count
  (distinct files), not placements or an estimated page size. Do not assume the cache deduped on its own: a
  map placed in two chapters paid its base64 twice until the dedupe landed (the stitched maps' eight
  placements were 4.7 M characters on one page). A repeat reuses the bytes only when the file is the same
  file — an overlay or annotated variant is different bytes and must be its own file. `guide check` grades it
  (`data-uri-bad`, `asset-unbound` for a `data-asset` naming nothing earlier).
- **Media types are a closed table** (`.png .jpg .jpeg .gif .mp3 .wav .sndh .st .msa .stx .prg .dat .bin`,
  `.svg`); anything else is `application/octet-stream`, which `guide check` accepts only with a gzip or `SNDH`
  magic — so **a `.json` cannot ride a `src` data URI**. Layout data a viewer needs (a stitched level's
  screens/markers/connectors) goes through a directive the builder reads, or a `data-…` attribute / a
  `<script type="application/json">` the builder emits, never `src=…json`.
- **An SVG that carries an `<image href="data:image/png;…">` (the stitched level maps) must be embedded as
  `<img src="data:image/svg+xml;…">`**: an inline `<svg>` with `<image>`, a non-`#` `href` or a `url(…)`
  fails `svg-external`; `image/svg+xml` is accepted by the data-URI rule (`data-uri-bad`). The page's own CSS
  (`img{max-width:100%;image-rendering:pixelated}`, `.wrap{max-width:960px}`) already scales a 2300–4600 px
  map to one screen width in the text; the click-to-1:1 scrollable pane is the `::map` directive's job.
- **The map viewer is a directive: `::map{level src width height [objects=] [masks=] caption}`** → `<figure class="guide-map">`
  holding one `<img>` (the SVG as a data URI; a second placement is a `data-asset` reference), a Close
  button, a hint line and the `<figcaption>`. The template script sets the figure's `open` class (a fixed
  full-viewport pane, scrollable at 1:1, body scroll locked), Esc/Close return focus, and it scrolls the pane
  on arrows/PageUp/PageDown/Space/Home/End because a focused scroll container did not scroll on PageDown in a
  browser test. The SVG rides as an `<img>` so its `<image href="data:…">` never trips `svg-external`.
- **A map overlay is its own SVG inlined over the `<img>`, never part of the map file (#567).** `::map`'s
  `objects=…` / `masks=…` name a layer `guide maps` wrote; the builder reads the file raw and inlines it as
  `<svg class="guide-map-layer">` inside a `<span class="guide-map-stack">` over the map's `<img>` (CSS
  `inset:0;width:100%;height:100%;pointer-events:none`), so the map keeps its one data URI and the 1:1 pane
  scrolls the image at natural size. The layer carries shapes only — no `<image>` — so `svg-external` (which
  refuses **any** inline `<image>`, data-URI or not) stays green; a layer carrying one fails it. The layer is
  inline only because a page script cannot reach inside an `<img>`: the masks layer's
  `<g id="mask-<type>" data-bit data-label data-count data-rects style="display:none">` groups become one
  checkbox per type inside the figure (`data-map-layer="mask-…"`), and the template script toggles the
  group's `display`. **Suffix every `id` in a layer per placement** with one build-wide counter
  (`mask-deadly-2`): a layer placed twice (chapter 3 and chapter 9) would otherwise repeat its ids and the
  checkbox would name another figure's group. A layer file the guide lacks is a `missing-asset` issue. The
  objects layer has no checkbox — its legend (`<g id="legend">`) is part of the layer, and its family groups
  carry `data-count` equal to the walkthrough's census counts.
- **The page's CSS and JS are two constants in `Analysis/Guide/GuideTemplate.cs`** (`Style`, `Script` — the
  Download button and the sidebar filter): a new widget lives there with `check-guide` fixture rows; a
  `data-`-carrying `div` or an `<img>` data URI needs no new check rule, an inline `<svg>` is graded.
- **The template's counts are element counts, not clip counts**: `{audio}` = `<audio>` players emitted,
  `{files}`/`{lines}` = chapters with `showTitle`; with a player at every mention the badge counts mentions —
  pin a literal count in `guide.json` or reword the badge, and say which. A new chapter (a credits appendix)
  is one `guide.json` `chapters[]` entry and moves `{files}`/`{lines}` but not the literal "N chapters for
  players / inside the machine".
- **The banned-token list is matched against the page's visible text, SVG `<text>` included**: map labels
  (`screen N`, connector rows), captions and credits lines are prose and must pass it. URLs in a credits list
  are printed as plain text (or code spans), never as `[text](http…)` — `guide check` refuses `http` in a
  `href`/`src`.
- **`guide check` decodes data URIs structurally by signature** (PNG/GIF/JPEG/WEBP, MP3, WAV, gzip/SNDH,
  `image/svg+xml` accepted without inspection) and prints its own sentence that no headless browser ran: a
  witness worded "decodes in the browser" is this structural check plus one manual open (and, for a new
  writer, the tree's own codec round-trip rows — the check can grade a signature, not decode the format).
- **The committed page is the build's output**: `guide build <guide-dir> --out <scratch>` on a clean checkout
  reproduces the committed file byte for byte (same sha256) — take that equality as the baseline §0 reading
  before editing markdown or the builder, and once a builder change lands rebuild the page and commit it.

## External credited illustrations — finding, cropping, recording

The book's non-decoded pictures (box scans, the manual, the disk label, period ads and reviews) are
fetched, cropped and credited; the artwork itself stays out of git except under the recorded exception.

- **Where a title's period artwork lives.** Atari Mania's game pages carry the high-resolution box / label /
  leaflet / disk scans (the `hi_res` links) plus the period ads and reviews — every picture is a source entry
  with its page. Atari Legend's game page lists the box scans and screenshots under a CC BY-NC-SA 4.0
  licence: credit the name, the source page and the licence in the credits. archive.org items hold manuals
  and box archives (a GEMDOS-disk item can carry the original archive; check the platform before using a
  `.dsk` item — a CPC or Amiga item is not the ST release). A site that blocks automated fetches
  (MobyGames) is a credit line only, not a picture. Record what was **not** found as a line in the sources
  file ("no 3.5-inch disk label scan found") so the next session does not re-search.
- **Crop from the full-resolution original and record the geometry.** Fetch the largest scan, crop with PIL
  to the panel the chapter needs, keep the file small (a few hundred px), and in
  `guide/img/external/SOURCES.md` give each file: what it shows, the source page URL printed as text, the
  fetch date, the licence where one is stated, and the crop rectangle. The row schema is the media-row
  vocabulary of `media/manifest/README.md`.
- **Place and credit.** The picture sits beside the chapter it illustrates; the credits appendix chapter
  (`16-credits.md`, one `guide.json` `chapters[]` entry — `{files}`/`{lines}` move, the literal chapter
  counts in prose do not) lists every external source with its URL as plain text (a URL never rides a
  markdown link or a `href`/`src` — `guide check` refuses `http` there) and says which pictures are decoded
  from the game's data and which are external.
- **The git exception is written down, not assumed.** The repo READMEs carry the exception sentence
  (`revivals/README.md`, naming the directory `img/external/`, the provenance and the licence) beside the
  root `README.md`'s non-negotiable about the owner's images; keep the two sentences in step when the
  exception changes, and never let artwork land outside the recorded exception.

## Measuring the screens the code alone describes (a live run with a staged entry)

A chapter that says a screen "rests on the code alone" is a gap the book admits. Once an instrument
injects keys into a floppy boot exists (`analysis-cli keys --floppy … --scancode/--stick`, see
`the-st-analysis-toolchain`), measure the screen and move it to "seen in a live run".

- **Reach the screen's own code by staging the state it starts from, and say so.** When no input
  can reach the entry state (a game over, the last level, the cheat flow), a scratch driver
  outside the repo — the `keys` loop plus `Machine.PokeBytes` at a frame boundary and
  `VideoView.DecodePlanar` for a screenshot — puts the game in that state: the level counter and
  the player at an end-of-level exit row for the win and the epilogue, the GAME OVER path for the
  name entry, then the cheat name typed with the stick. The chapter says so in one note ("the
  screens are entered by the game's own code; the state each starts from was set in memory during
  the run") and claims only what the run settles: the drawing, the inputs and the outcomes, never
  the play that would reach them honestly.
- **Decode the game's own screen page, not `$44E`.** A title that double-buffers at its own
  `screen_base` and flips bit 15 is blank at TOS's `$44E`: decode `PeekLong(screen_base)` and
  `^ 0x8000` and take the page the game is showing. A 320 × 200 frame is indices plus the 0RGB
  words' nibbles doubled: a ~40-line PNG writer (IHDR/IDAT/IEND, zlib) suffices for the screenshot.
- **Poke the whole entry state at once.** The exit test is row arithmetic — `(y >> 3) + scroll_x`
  within 0..2 of the exit's row — so set the player's x, y and the scroll to the level's own start
  values (the cheapest match) rather than only the edge; a counter the code raises itself and
  clamps at its own limit (an unlock count `== 3`) reads one high when the poke skipped the raise
  path — restore the limit before the screen that draws it.
- **A polled loop reads the stick once per its own cycle.** Hold each injected direction for the
  loop's period (a 4-vblank loop: 4 frames, seen at most once) and prove every pick by peeking the
  state byte the loop writes, never by trusting the schedule — a 3-frame hold can fall between two
  reads.
- **`dbranch`/`dbf` runs its body count + 1 times.** Every "per X" read out of a `dbf` loop is an
  off-by-one until a measured count confirms it (a six-life win awards 7 × 100 000, not 6): the
  table row and every "per remaining life" phrase move together.
- **An interaction described from code can be wrong in its mechanism.** The "erase" cell steps the
  entry pointer back one cell and the letter stays on screen until the next pick replaces it; the
  grid cursor starts on the commit cell. Only the field bytes before/after and the captured screen
  say so — read them around the cell's effect and correct the bullet.
- **The screenshots go in `img/` as `measured_*.png`**, referenced like any other picture
  (`{: .m }`), captioned measured, and counted in the intro's provenance paragraph ("five pictures
  are screens of the game as it runs in an emulator"); rebuild and re-quote the READMEs — the
  image slots, data URIs, page size/sha and mention count all move.

## Pitfalls measured on the rewrite

- **A self-contained edition's links point at itself.** After building, read every `href` in the
  HTML: anything not starting with `#` or `data:` escapes the file — the usual survivor is the
  chapter TOC's `<n>.md` links copied from the README, which markdown converts as-is. Resolve
  every anchor against the page's `id`s (0 missing was the passing state) and check `src` is
  all data URIs; keep it as a check in the build so it cannot regress. Two readings of the same
  audit are **by design, not defects**: the chapter anchor id sits on both `<section
  class="chapter" id="ch-NN">` and its `<h1 id="ch-NN">` (every chapter id appears twice — a
  naive duplicate-id grep reports 17 of them), and the `id`s of subheadings, figures and map
  layers are linked from nowhere (anchor targets for a reader, not navigation) — judge an audit
  by *dead* anchors and escaped links, never by duplicate or unlinked ids. A standalone audit
  greps too for `@import`, `@font-face`, `<link` and `<script src=` (all absent on a self-contained
  page) and for `http` strings (only the SVG namespace and the credits URLs printed as text are
  allowed). **A headless browser does not animate the guide's `scroll-behavior:smooth`, for a
  fragment click as for `scrollIntoView`:** `location.hash` changes, the target exists and
  `scrollY` stays 0 (a three-line page with the same CSS does the same), so prove an anchor by
  the target's presence (`getElementById`, the check's dead-anchor rule) and take positions with
  `scrollIntoView({behavior:'instant'})`, never by reading a click's `scrollY`.
- **Regenerating the book to hand over.** Build on a clean `origin/main` worktree with the
  `analysis-cli` built from the-st's `origin/main` (`dotnet build tools/analysis-cli/analysis-cli.csproj
  -c Release`), run `guide build <guide-dir>` in place, `cmp` the result with the committed page
  (identical is the passing state — the markdown is the input), run `guide check <guide-dir>`,
  then copy the file out of the worktree to a stable export path and hand it over as a file
  card. The page carries its own Download button (`id="dl"`, saves
  `document.documentElement.outerHTML` as a blob) and the one `data:` `href` is the SNDH download.
- **A sub-list under a numbered item needs 4 spaces** in Python-Markdown (`sane_lists`): 3 spaces
  collapses the bullets into the paragraph, and the page shows `- while … - once …` as one run.
  Fix the markdown, not the CSS.
- **`preload="none"` shows `0:00 / 0:00` in a player**: use `preload="metadata"` so the browser
  reads the duration from the embedded data URI.
- **A headless browser's `<audio>` element does not load** (`readyState 0`, `networkState 2` for
  `data:`, `blob:` and `http:` alike, MP3 or Ogg), while WebAudio `decodeAudioData` on the same
  bytes decodes them fine: check a clip by `ffprobe` and by `decodeAudioData` in the page, not by
  a headless `<audio>` probe — and say which of the two you measured.
- **An exit-table entry is data, not a reachable exit.** The record names an edge and a height;
  whether the player can walk out through it is a terrain question — measure it (hold the
  direction from the position, watch the level word and the player's x). The entrance screen's
  left-edge *end of the level* entry, for instance, stops the player four pixels from the edge
  behind a wall: the walkthrough says "listed, not reachable".
- **When a live run "never reaches play", diff its event list against a working script's prefix
  first** — a missing early press is the usual cause, not the game's timing; the failing run
  looks exactly like the stick being ignored.
- **Freeze the rebuilt HTML before quoting its numbers anywhere.** The edition's byte count and
  sha256 landed in the design doc, the witnesses, the process notes, the skill and both READMEs,
  so each rebuild cost another docs PR. Rebuild last, quote size and sha in one witness row and
  one README line, and give the size in round terms in prose.
- **Data-URI images must not carry `loading="lazy"`** (a headless check reads them as broken).
- **The citation checker reads every `0x…` token**: write ranges as `$000000`–`$0FFFFF`, vectors as
  `$70`/`$118`/`$134`, and use a real symbol (not `like_this`) when the prose illustrates a name.
  Quote the checker's own run, never a pinned count — the totals move with every naming pass and
  every paragraph edited. **Re-take a "0 unresolved" with the tree's own `analysis-cli
  check-citations`** (with `--store`, `--ledger` **and all the title's projects** — `--project …/body
  --project …/unpacked --project …/rickdat --project …/rickprg`): the scratch checker's exceptions are not
  the tool's, and a value outside the image written `0x…` (the top-of-RAM limit) reads as a gap there —
  write it `$…`. The `--project` list is part of the command, not a detail: with the body project alone
  the checker prints the loader's addresses (`0x0FFF8240`, `0x077F00` ×2) and a loader symbol
  (`unpack_read_bits`) as unresolved gaps, which reads as a broken guide on a clean one. A naming pass in
  the C leaves the prose naming the old `fn_…`/`sub_…` and the
  dropped region rows: the guide is a citation surface for the passes, sweep it in the same pass
  (`the-st-analysis-toolchain` → `references/naming-passes.md`, "Sweeping the guide"). **The fenced figure rows are read by the same checker:** a `bands` `start`/`end` (or a `records` offset) past the image's exclusive end, the top of RAM or a page's end comes back as a gap naming the file — write those values `$…` in the fence exactly as in the prose (the fence accepts both spellings), and expect the address-token count to rise with every band added.
- **A chapter that presents a packaged file documents the packer, not only the loader.** A file on
  disk can be a stub plus a compressed stream that expands into a different program in memory
  (`RICK.DAT`: 99 762 B packed → 227 278 B loader): the chapter says so, gives the unpacker's
  algorithm in words (how the stream is read, the token kinds, the stop condition), quotes the
  decompiled unpacker from the packer's own project, and records the proof that unpacking from the
  file alone reproduces the unpacked project's image byte for byte. Without it the reader takes
  the stub's few statements for the program's whole behaviour — the chapter reads complete and
  describes the wrong bytes.
- **`assets sndh decode` takes the raw driver slice, not the SNDH wrapper**: the wrapper adds a
  header and the decoder refuses it (`channel-table entry 0 carries command 34816`) — pass the
  driver extract (`sound_engine.bin`, 8 070 B here).
- **An animation GIF is generated from the animation lists, at the handler's own frame rate, with
  transparency from the blit mask.** `entity_anim_lists` gives the frame pointers (longwords into
  `entity_sprite_frames`, terminated `0xFFFFFFFF`); the step is the handler's, not a guess — read
  the handler's frame-index arithmetic and measure it (one title holds each patrol frame 2 VBLs:
  `frame_index & 7; bclr #0; d1 += d1` → 4 frames, 40 ms each; a GIF delay is in **centiseconds**,
  20 ms = 2 cs). The sprite is blitted only where the four planes are not all zero, so colour index
  **0 is transparent** (GIF transparent index 0, palette word 0); the palette is the game's 16 words
  (4-bit indices, LZW minimum code size 4), loop forever (NETSCAPE block), no timestamp or comment
  blocks so two runs are byte-identical. A 32×21 frame is tiny on the page — follow the book's own
  enlarged-sheet precedent (the 4× sprite frames) or state the scale in the caption. The writer and its CLI
  verb are `Analysis/Assets/Gif.cs` and `analysis-cli assets gif <frames-file> --width W --height H
  --frames i,j,… [--scale n] [--delay cs] [--palette <16 words>] --write <out.gif>` (round-trip rows in
  `check-assets`; the output must also decode in an independent decoder — the tree's reader proves
  self-consistency only). The per-title frame lists live in `revivals/<title>/tools/anim_gifs.py` with
  `--check` re-generating every GIF and comparing byte-for-byte; a GIF is a plain image in `img/` embedded
  like any other and counted by the build's `images`.
- **The banned-token list is a committed file (`guide/banned-tokens.txt`), and its `#` comments are regexes to `grep -f`.** Seed one pattern per line with the classes the census measures (`the-st`, `\bticket\b`, `#\d{3,4}\b`, `\bsittings?\b`, `\bS[1-7]\b`, `\bcampaign\b`, `\bowner\b`, `analysis workspace`, `\bscratch\b`, `Rendered 20`, the project/revival/analysis paraphrases); for the manual proof strip comments first (`grep -v '^[[:space:]]*#' banned-tokens.txt | grep -v '^[[:space:]]*$'` → `grep -nEf`). Prefer rewording a true hit over loosening the regex: the driver's "scratch table" became "the channel's own eight-byte slot in `sound_instrument_table` (`channel->table_base`, 0/8/16, low three bits)", so `\bscratch\b` stays banned. The built HTML is **not** proved by this list while the builder is a separate ticket — quote the stale page's size, sha and its own banned-token hit count (34 on the #569 landing) and say its rebuild follows the builder.
- **A chapter sentence the declaration contradicts is exposed the moment it is drawn.** The second
  pass's schemas and diagrams are generated from the code and `decl/declarations.c`, so read the
  chapter's claims about a structure beside the declaration before the figure goes in: a match window
  the prose calls "within 2" while the code tests `cmp 0; blt` / `cmp 2; bgt`, a word the prose calls
  "the length of the text" while the declaration names it `banner_first` and the routine feeds it to
  six glyph writes. Fix the sentence to the code's comparison or the declaration's name in the same
  commit, and sweep every chapter that repeats the phrase (one wrong sentence stood in two chapters
  and in the declaration's own comment); a diagram drawn from the code beside a sentence that
  disagrees with it is the book contradicting itself.
- **A figure's rows come from the chapter, the declaration or the generated data — never from memory
  or proportion.** A fenced figure whose rows are missing or malformed must fail the build (that is
  the kit's contract); a timing number the chapter does not state is read from the code and labelled
  *(static)*, a measured one needs a run named with its instrument, and a row you cannot source is a
  row you drop rather than guess a plausible axis for. Read every figure back from its render —
  boxes, spans, labels, edges — against its rows before it ships. **A band's end is checked against the image, not against the next region's start:** a to-scale map of the image stops at `0x00CB04 + imageLength` (a brief asking for a band "to the start of the workspace" is drafting, not a source), and when the two lie far apart the stretch between them is drawn as one `hole` band and named in the caption — the to-scale figure exists to make a gap in the map visible, so do not paint a region over it to keep the bar contiguous. **A claim about what a routine does is checked the same way, by decoding the bytes before the figure repeats it:** a stub the prose says "runs in supervisor mode" can be a copy loop, three immediate patches and a `jmp` with no `sr` write at all, the `Super` call belonging to the other stub on the far side of the unpack — read the bytes at the address the chapter names, and fix the sentence *and* every figure row that repeated it; a figure is where a wrong sentence gets cemented.
- **A figure label has about 60 px of width in the gap between two blocks (≈ 8 characters); long labels belong on a horizontal corridor segment or in a row gap.** `guide build` routes wires through the 64 px gaps and pads the label audit by 2 px per side, so a label on an edge between two adjacent blocks — or midway down a vertical corridor flanked by boxes — fails `figure-geometry` (`the label … has no free place in the drawing`, naming the wire and the chapter). Shorten the label (the full routine name goes in the block's `detail`), or arrange the layout so the edge runs along a horizontal corridor in a row gap (full width free) or straight through the gap between two rows. What fits where, by the kit's router: multi-column edges (|Δcol| ≥ 2) and diagonals (|Δcol| = |Δrow| = 1) route through the row gaps and fit any label; a same-row adjacent pair (64 px gap) and a same-column or adjacent-column edge spanning more than one row (its label lands on the middle row's block) are the tight cases — keep those edges between adjacent rows only. A label over 17 characters wraps to two lines (27 px high) and then cannot share the 56 px row gap with a second label, so the two opposite wires between one pair of blocks need one-line labels each (`dying`, `lives left`). Search grid placements for that rule — no same-column span > 1, no adjacent-column |Δrow| > 1 — rather than hand-tuning: a ~2 000-trial random search with the rule as the cost found a legal 14-state layout in seconds.  Do not weaken or edit the audit.
- **`records` and `grid`/`signals` have their own arithmetic.** In `records`, one fence carries
  every record of the figure (`record | total | offset | size | field | note`); each record fills
  the bar to scale and gets its own auto byte ruler and field table, and the fields of a record
  must tile `0..total` with no gap or overlap; unprefixed `total`/`offset`/`size` are **decimal**
  (only `0x…`/`$…` are hex — a `total` of `10` read as `0x10` draws a 16-byte record). Check the
  rows against `decl/declarations.c` with a script that parses the `struct` blocks and compares
  field name, order, offset, size and total, never by eye. The kit's header draws the record name
  at the left and right-aligns the byte total at the bar's right end (`text-anchor="end"`), so no
  width estimate sits beside the name and a long record name is clear of its total. A fixture
  whose record name is short (the first one's `Exit`, four characters) cannot see an overlap or a
  clipping of a long one: when a kit row grades a header or label layout, carry the longest real
  name beside a short one and pin the rendered coordinates from the SVG — and a kit fix lands as a
  pair (the `the-st` PR and the rebuilt page in `the-st-software`). In `grid`/`signals`, the grid row is `length | unit | step | major` with `length` a
  whole number of steps; each signals row is a segment `row | lane | from | to | level | label |
  pitch | count` (lane rows numbered 1..n, one lane per row, `from`/`to` on the step inside
  `0..length`, `to > from`; `to` may equal `length`). A 1-frame pulse at `pitch 1` repeated
  across the whole line (`from 0 | to 1 | pitch 1 | count N`) is contiguous and draws as a
  **solid high lane**, not a comb — use it for "one pass every frame" and let the label or the
  figure note name the loop's steps. Signal labels are not wrapped: one per segment, at the
  midpoint of its first pulse, inside the frame and clear of the others — keep a strobe lane's
  label short, and check a segment ending at the right edge (e.g. `278..326`) keeps its label
  inside the frame.
- **Read each figure back by extracting its inline `<svg>` and screenshotting it over `127.0.0.1`.**
  A standalone wrapper HTML needs `<meta charset="utf-8">` — without it the middle dots and dashes
  render as `Â·` / `â€”` and look like a builder bug; the built page already carries the meta. Set
  the browser viewport to the SVG's own height (e.g. `document.querySelector('svg').getBoundingClientRect().height`)
  before the shot, and read the `<text>` nodes as well as the picture against the fence rows and
  `decl/declarations.c`. **The built page isolates figures best:** serve the guide directory over
  `127.0.0.1` on a free high port (siblings hold the common ones), set the device metrics to about
  960 × 1100 at scale 1 so an 880-wide SVG renders unscaled, stash
  `[...document.querySelectorAll('figure')].map(f => f.outerHTML)` and then set
  `document.body.innerHTML` to one figure at a time — the page's own `<style>` stays in `<head>`,
  so the picture is the reader's. `capture_screenshot()` returns the same temp path on every
  call: copy each shot to a distinct path right after the capture when looping over figures, or
  only the last survives. Scroll with `behavior:'instant'` — the guide CSS sets
  `scroll-behavior: smooth`, and a plain `scrollTo`/`scrollIntoView` captures the previous
  viewport. Print each `<svg>`'s `<text>` nodes from the built page per figure beside the fence
  rows as well: the text diff catches a missing row or an unrendered fence before the eye does.
- **A count over a bulleted list is the pass's cheapest defect to find.** "Two things … Both …" stood over three bullets for weeks; recount every numeral beside a list in a chapter you are editing and fix it in the same commit, listed as a finding beside the ticket.
- **A sentence about what the tools cannot do yet is a dated claim.** "no tool decodes the tracker yet",
  "the open ticket #N", "no player can play the file" — the ticket closes and the verb lands, and the chapter
  keeps telling the reader the work is undone (`15-open-questions.md`'s "the sound engine" section and
  `13-sound.md`'s closing paragraph were both false the day the renderer landed). In the standalone sweep,
  check `gh api repos/<owner>/<repo>/issues/<n> --jq .state` for every ticket number the guide quotes and
  re-read every "not yet" against the verbs the toolchain answers; state what is measured and how, not what
  is planned. The reverse is the same check: an **open** ticket may already be landed — search the
  tree (`git log --oneline --grep '<n>'`, and the commit that added the file or type it names)
  before treating open as work owed, and take a ticket's landing sha from its own closing comment,
  not from GitHub's closing event (it carries no commit id) nor from a merge message that lacks
  the closing keyword. Chapter 13's "what is not yet done" paragraph needs no ticket number to be true — a player that
  plays the SNDH wrapper is a different gap from the tracker decode.
- **The guide's own README and the catalogue's README quote the file/line counts**: update both
  copies (`the-st-software` `revivals/rick-dangerous/README.md` and the root README's state line).

- **Read every code excerpt back against the parent by extracting the fenced C blocks and diffing them**: the only difference allowed is the comment word the brief names. A dropped suffix in a provenance comment (`bchg.b` → `bchg`) reads as harmless prose and is a changed excerpt — diff the blocks in Python (`git show <parent>:<file>`), never by eye.

## A chapter ticket's loop with the figure kit

The book tickets (chapters, figures, closing sweep) all run the same loop; it takes about a minute per pass and every step catches a failure:

1. **Precondition first.** The builder is `analysis-cli guide build <guide-dir>` and the figure kit lives in `src/TheST.Emulator/Analysis/Guide/Figures/`; `analysis-cli` with no verb prints its verb list and `guide` must be in it. Read `src/TheST.Emulator/Analysis/Guide/README.md` § "Figures — the fence vocabulary" before writing a fence — the kit's column names, the closed `group`/`kind` catalogues and the `layout` cell syntax are its own, not the-st's book's (`book/tools/draw-blocks.py`).
2. **Take the bar on the tip, not from the brief.** `guide build`, `guide check <guide-dir>`, `check-citations <guide-dir> --project …/body --project …/unpacked --project …/rickdat --project …/rickprg --store <analysis>.json --ledger keys.json`, and the banned-token grep over `guide/*.md`. Briefs quote page sizes and counts taken before sibling tickets landed; re-take before editing and quote the tools' own JSON after the last edit.
3. **Declare the figure as fences in the chapter** — `blocks` + `edges` + `layout` (+ `figure`), or `bands`/`records`/`bits`, or `grid` + `signals`. A figure is never hand-drawn and never a file in `img/`; a malformed row or a colliding label fails the build naming the chapter, the rule and the line, so iterate with `guide build` (about 0.1 s on the real guide); design a new figure in a one-chapter fixture guide in scratch (`guide.json`, `README.md`, `01-x.md`) first — the build there names only the figure's failure, and the fences paste into the chapter once the layout holds.
4. **Prove the excerpts.** Extract every fenced C block from the parent revision (`git show <rev>:<file>`) and from the working file and diff them: the only allowed difference is the comment word the brief names.
5. **Read every figure back from its render** — parse the inline `<svg>`s for boxes, path endpoints and labels against the declared rows, and open the picture over `127.0.0.1` with a wrapper carrying `<meta charset="utf-8">` (a bare SVG file shows `≤`/`≥` as mojibake; the built page is UTF-8). Use a **named browser session for the sitting** (`session="<ticket>"`): the default session is shared on the host and a sibling's page swap lands in your screenshot — a figure from another chapter appearing mid-look is that, not a builder bug. Put the read-back in the record: boxes, wire pairs, labels, spans, filled cells, lanes, ticks, axis caption.
6. **Rebuild last, then quote once.** `guide build` after the last text edit; record the page's bytes and sha256 once, and update the two READMEs' line count plus the `revivals/` README's page size/sha, mention count and figure count from the same run. `guide build` on a clean `origin/main` checkout must reproduce the committed page byte-for-byte. The same equality is the proof after any landing that touched the markdown: build on the merged tree and compare its sha with the committed page — a rebase or merge of two generated pages can come out textually clean and stale, and only the rebuild says which.
   **A builder or kit change in `the-st` leaves the committed page stale the same way.** The fix
   lands as a pair: the `the-st` PR (the kit code, its row in
   `tools/validation-harness/CheckGuideFigures.cs` that reads the rendered coordinates, the guide
   README and design rows), then a `the-st-software` PR where `guide build` run with the fixed
   `analysis-cli` commits the regenerated page — only the affected lines change, no markdown
   moves, so the README line counts stay. Run the harness checks from a Debug build
   (`tools/validation-harness/bin/Debug/net11.0/validation-harness check-guide-figures` and
   `check-guide`), plus both solution configurations; a tooling-only ticket does not owe the
   machine gate and proves `src/TheST.Machine` untouched.
7. **A sibling chapter ticket can land mid-sitting.** Rebase the guide branch on `origin/main`, re-apply only your chapter files (the page is rebuilt, never merged), re-take every witness on the rebased tree, and re-count the lines for the READMEs. The page conflicts in that rebase or merge every time: rebuild it from the merged markdown with `guide build`, `git add` the rebuilt file and continue (`GIT_EDITOR=true git rebase --continue`), never `checkout --ours/--theirs` on a generated page; and expect the README line count to move again with the sibling's landing — the count belongs to the tree it was measured on, so re-take it at the merge, not at the last text edit.
8. **Measure a timing claim before printing it.** When a chapter's rhythm rests on the code (`flip_screen` waits for one blank, `wait_vblank` for the next), measure it: `analysis-cli keys <rom> --floppy <disk> --frames N` with the known-good start schedule, `--peek F:ADDR:4` on a variable that advances once per pass (`rng_state_0`, `0x03B1AC` on this title) and `--peek-diff <file>` (the diff watches the peeked address at every frame boundary, so intra-frame changes collapse to one diff). Count the gaps between changes — a two-frame pass reads as every gap two frames — and confirm with the pause: pressing P stops the changes at the next frame. Label the sentence *(measured)* in the chapter in the book's own voice and keep the instrument, schedule and numbers in the record.

## The checklist before calling the rewrite done

- [ ] the checker prints **0 unresolved** (its own counts quoted), and the one-page manual has
      no spoiler (no screen named, no exit given);
- [ ] the markdown renders: no collapsed nested list, no `#<digits>` line, every image resolves;
- [ ] the HTML is rebuilt from the markdown **after the last text edit** and carries the audio
      players and the palette swatches (its size/sha quoted once, after that final rebuild) — or,
      when no builder ships in the tree, the `revivals/` README says the edition is stale and
      predates the last markdown edits, and no claim says the two match;
- [ ] the guide contains none of the project/session vocabulary (standalone sweep clean) and
      every credits URL is printed as text;
- [ ] every chapter has its figures (decoded images, attributed external art, drawn schemas)
      and every sound/animation the text names is playable/moving at its mention;
- [ ] every link in the built HTML is an in-file anchor or a data URI — no external request;
- [ ] the guide's `README.md`, the `revivals/` READMEs and the catalogue root README agree on the
      file and line counts;
- [ ] every "rests on the code alone" list is re-read: once the instrument exists, measure the
      items in a live run and move them to "seen in a live run", re-checking the counts they
      carried;
- [ ] the two skill copies (`the-st/.hermes/skills/the-st-game-revival/` and the profile's) are
      `diff -rq` clean;
- [ ] `the-st-software` `revivals/<slug>/guide/` is the copy that was verified.
