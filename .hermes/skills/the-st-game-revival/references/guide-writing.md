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

## The book's shape (17 files, 2 387 lines)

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
the title screen, the font, the tilesets, the sprite sheets, the banners, the palettes as text);
`audio/` holds the clips and `rick_dangerous.sndh`.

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
- **The HTML edition**: `build_html.py` in scratch (markdown + `tables`, `fenced_code`,
  `attr_list`, `sane_lists`, `md_in_html`); embeds images, **audio** and the SNDH as data URIs;
  protects `<pre>` blocks from the inline-`code` regex; injects the palette swatches into the
  `<div class="sw-grid" id="pal-default">` placeholders; builds a sidebar TOC from the `h2`s and a
  filter box; a Download button that rebuilds the page from `document.documentElement.outerHTML`.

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

## Pitfalls measured on the rewrite

- **A self-contained edition's links point at itself.** After building, read every `href` in the
  HTML: anything not starting with `#` or `data:` escapes the file — the usual survivor is the
  chapter TOC's `<n>.md` links copied from the README, which markdown converts as-is. Resolve
  every anchor against the page's `id`s (0 missing was the passing state) and check `src` is
  all data URIs; keep it as a check in the build so it cannot regress.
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
  check-citations`** (with `--store` and `--ledger`): the scratch checker's exceptions are not the
  tool's, and a value outside the image written `0x…` (the top-of-RAM limit) reads as a gap there —
  write it `$…`. A naming pass in the C leaves the prose naming the old `fn_…`/`sub_…` and the
  dropped region rows: the guide is a citation surface for the passes, sweep it in the same pass
  (`the-st-analysis-toolchain` → `references/naming-passes.md`, "Sweeping the guide").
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
- **An animation GIF is generated from the animation lists**: `entity_anim_lists` gives the frame
  pointers (longwords into `entity_sprite_frames`, terminated `0xFFFFFFFF`), and the frame rate
  is the game's own per-frame step — not an invented delay.
- **The guide's own README and the catalogue's README quote the file/line counts**: update both
  copies (`the-st-software` `revivals/rick-dangerous/README.md` and the root README's state line).

- **A chapter's figures are written in the builder's fence vocabulary, and the layout is chosen for label placement**: the guide kit (`Analysis/Guide/README.md`) takes `blocks`/`edges`/`layout`/`figure`, `bands`, `records`, `bits`, `grid`/`signals`. A label on a wire between two same-row adjacent blocks has only the 64 px gap (≈ 8 characters); same-column or adjacent-column edges spanning more than one row route a corridor whose label lands on a middle row's block, while multi-column (|Δcol| ≥ 2) and diagonal edges fit any label. A label over 17 characters wraps to two lines and cannot share a 56 px row gap with a second label, so two opposite wires on one gap need one-line labels each. Searching grid placements for that rule (no same-column span > 1, no adjacent-column |Δrow| > 1) finds a legal layout for a 14-state flow in seconds.
- **Read every code excerpt back against the parent by extracting the fenced c blocks and diffing them**: the only difference allowed is the comment word the brief names. A dropped suffix in a provenance comment (`bchg.b` → `bchg`) reads as harmless prose and is a changed excerpt.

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
- [ ] the two skill copies (`the-st/.hermes/skills/the-st-game-revival/` and the profile's) are
      `diff -rq` clean;
- [ ] `the-st-software` `revivals/<slug>/guide/` is the copy that was verified.
