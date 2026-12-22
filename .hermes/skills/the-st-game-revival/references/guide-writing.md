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

## Pitfalls measured on the rewrite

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
  After the rewrite the checker prints its own counts (201 address tokens, 0 name+address pairs,
  289 symbol mentions, unresolved 0 over 17 files) — quote its run, not the S6 run.
- **The guide's own README and the catalogue's README quote the file/line counts**: update both
  copies (`the-st-software` `revivals/rick-dangerous/README.md` and the root README's state line).

## The checklist before calling the rewrite done

- [ ] the checker prints **0 unresolved** (its own counts quoted), and the one-page manual has
      no spoiler (no screen named, no exit given);
- [ ] the markdown renders: no collapsed nested list, no `#<digits>` line, every image resolves;
- [ ] the HTML is rebuilt from the markdown **after the last text edit** and carries the audio
      players and the palette swatches (its size/sha quoted once, after that final rebuild);
- [ ] the guide's `README.md`, the `revivals/` READMEs and the catalogue root README agree on the
      file and line counts;
- [ ] the two skill copies (`the-st/.hermes/skills/the-st-game-revival/` and the profile's) are
      `diff -rq` clean;
- [ ] `the-st-software` `revivals/<slug>/guide/` is the copy that was verified.
