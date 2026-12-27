# `guide build`, `guide check` and `guide maps` — the self-contained book (#565) and its maps (#564)

The book a revival guide becomes is one HTML file with no external request: every image, clip and
download is a data URI, every link is an anchor into the page, the palette placeholders are painted
from the guide's own data. These verbs, in `analysis-cli`, are what build and grade it — no
third-party renderer, no browser — and what stitch its level maps out of a level-scenes JSON and the
per-screen images.

```
analysis-cli guide build <guide-dir> [--out <page.html>]
analysis-cli guide check <guide-dir|page.html>
analysis-cli guide maps <levels.json> --images <dir> --out <dir>
```

`build` writes `<guide-dir>/<guide.json's output>` (or `--out`), prints the page's name, byte count
and sha256 with the counts and any issues, and exits 1 when an issue is not a note. `check` reads the
built page (`guide.json`'s output, or the one `.html` in the directory) and exits 1 when any rule
fails. The real guide is the-st-software's (`revivals/<game>/guide/`), so the check on it is not a
row of `scripts/validate.sh`: run `scripts/guide-check.sh [<guide-dir>]`. The tree's own row,
`check-guide`, is literal fixtures only.

## The guide directory

```
<guide-dir>/
  README.md            the intro: anchor #about, its h1 is the book's title
  00-manual.md         a chapter whose id is the slug (#manual, kicker "Manual")
  NN-slug.md           a chapter: anchor #ch-NN, kicker "Chapter N", label its h1
  guide.json           optional manifest (below)
  img/  audio/ …       the assets the markdown names
  banned-tokens.txt    optional: one regex per line, '#' starts a comment
  <output>.html        the built page
```

Only what the markdown points at is inlined. A file sitting in `img/` or `audio/` that no chapter
names (a catalogue, a render script) is left alone; a file the markdown names and the directory
lacks is an issue (`missing-asset`) and fails the build.

## `guide.json` — the manifest

Optional; without it the chapter list is derived from the file names (above) and the page carries
the title alone. Every field:

| field | meaning |
|---|---|
| `title` | `<title>` and the brand's default name |
| `output` | the built page's file name (also the script's download name) |
| `rendered` | the date line the sidebar prints (`{rendered}`) |
| `brand` | `{mark, name, tag}`: the sidebar badge's two letters, the name, the tag line |
| `kicker` | the hero's small line above the title |
| `titleHtml` | the hero `<h1>`'s inner html (a `<span>` for the second half) |
| `lede` | the hero's lede paragraph (plain text) |
| `badges` | `[{count, text, class?}]` — the hero's badges (`class: "g"` is the green one) |
| `metaHtml` | the hero's closing note (html) |
| `sidebar` | the sidebar footer's lines (html), joined by `<br>` |
| `footerHtml` | the page's footer (html) |
| `palettes` | `{ "<sw-grid id>": ["0RGB word", …] }` — four hex digits each |
| `palettesSource` | where the words came from (the address, the image) |
| `chapters` | `[{file, id, kicker, nav, showTitle?}]` in order; `showTitle: false` hides the h1 |

Placeholders filled by the builder in `badges[].count` and `sidebar[]`: `{files}` and `{lines}` (the
chapters whose title is printed), `{chapters}` (every file), `{audio}` (players built), `{rendered}`.

## The markdown subset

What the book's chapters carry, rendered to the page's own vocabulary: ATX headings (`#` is the
chapter's h1, `##` an `{id}-sN`, `###` an `{id}-sN-M`; the sidebar's TOC lists the h2s), paragraphs,
fenced code (`<pre class="codeblock"><code class="language-c">`), pipe tables (in
`<div class="table-wrap">`), ordered/unordered lists nested four spaces deep, blockquotes, raw HTML
blocks passed through, and inline `**bold**`, `*italic*`, `[text](…)`, `![alt](src){: .cls }` and
`` `code` ``:

- a code span of `0x` and **three or more** hex digits is `code addr`; `0x` and two digits is a plain
  constant `code`; `0xADDR = 0xVAL` is `code cite`;
- a fenced block is never touched by the code-span pass;
- an image's `{: .m }` / `{: .atlas }` / `{: .banner }` becomes its `class` (the page's CSS sizes it);
- a link to a sibling chapter file (`01-the-game.md`) becomes that chapter's anchor (`#ch-01`);
  `#…` is kept; an external `http(s)` URL is printed as text with the url beside it, never a link.

## Directives — the hook set the later book tickets use

A line of its own, `::name{key=value …}` (values may be quoted). Two forms, and they are stable:

| directive | becomes |
|---|---|
| `::audio{src=audio/x.mp3}` | `<p><audio controls preload="metadata" src="data:audio/mpeg;base64,…"></audio></p>` |
| `::name{k=v …}` | `<div class="guide-name" data-k="v" …></div>` — `src=` and `href=` values inlined as data URIs, every other key a `data-` attribute |

So `::map{level=1 src=img/level1.png}` is a `<div class="guide-map" data-level="1" data-src="data:…">`
whose script the map ticket writes, and `::overlay{…}` / `::gif{…}` follow the same shape. Raw HTML
lines stay the other hook: `<audio preload="metadata" src="audio/…mp3">` (never `preload="none"`: a
data URI then shows `0:00/0:00`) and `<a class="dl-file" href="audio/x.sndh" download>` are inlined
too. A `::name{…}` left in the page is a check failure.

## `guide check` — the rules

1. every `href` is `#anchor` or `data:` — a link to a sibling `.md` fails `href-off-page` (the 16
   the README's table of contents used to leave);
2. every `#anchor` matches an `id` in the page (`dead-anchor`);
3. every `src` is a data URI (`src-not-inline`) and every data URI decodes as its media type
   (`data-uri-bad`): PNG/GIF/JPEG/WEBP signature, MP3 `ID3` or frame sync, WAV `RIFF…WAVE`, gzip
   `1f 8b` or an `SNDH` magic in the first 64 bytes for `application/octet-stream`;
4. no `http(s)://` in any `href` or `src` (`external-url`); a url in the text is allowed;
5. `banned-tokens.txt` when present: each regex against the page's visible text (`banned-token`;
   a malformed line is `banned-rule`);
6. no `<ul>`/`<ol>` inside a `<p>` — the collapsed nested list of the 2026-12-22 rewrite
   (`collapsed-list`);
7. every `sw-grid` placeholder is filled (`palette-empty`) and no directive is left unexpanded
   (`directive-unexpanded`).

**No browser is on the host**, so the check decodes the data URIs structurally and says so in its
`decode` row; it takes no network log and runs no `decodeAudioData`. One manual open of the page in
a browser is the witness the check cannot take.

## `guide maps` — the stitched level maps (#564)

`guide maps <levels.json> --images <dir> --out <dir>` reads a level-scenes JSON
(`the-st/<game>/levels/<version>`: `screens[]`, `exits[]`, `level_defs[]` — `Analysis/Guide/
LevelMaps.cs`) and one screen image per screen, `map_NN.png` (the index printed at least two digits),
and writes three files for every rendered level into `--out` (`--images` and `--out` must exist):

| file | what it is |
|---|---|
| `level_<N>.png` | 8-bit RGB, 1:1, the level's bounds in pixels: the screen images pasted at their rects, a 1-px outline on every rect's own outermost pixels, a 7 × 7 marker glyph at every exit and entry point — no text |
| `level_<N>.svg` | the same canvas self-contained: the PNG as `data:image/png;base64,…` in an `<image>`, over it the vector layer — the `<text>` labels (`level N` at the canvas's top-left, `screen N` at each rect's corner), the connector lines and their `side, row → target` labels; the only `http` is the SVG namespace, no external reference, no absolute path |
| `level_<N>.json` | the layout for the interactive viewer and the overlays (schema `the-st/<game>/level-layout/1`, derived from the scene JSON's own `schema`; compact keys, two-space indented): `source` (`levels` sha256, `level`, `first_screen`, `screens`), `bounds` `{width, height}`, `screens[]` `{index, x, y, width: 256, height, tileset}`, `markers[]`, `connectors[]` |

**Rendered levels** are the `level_defs[]` records whose `screens` is a number; a record with
`screens: null` (the epilogue) is skipped. A level's screens are `[first_screen, first_screen +
screens)`. `N` is the JSON's own `level` value.

**Placement — the stitch rule.** Breadth-first from `first_screen` at (0, 0): an edge A→B (`next`
not `"end"`, B inside the level) on `side` at row `x` with `entry_x` implies `x(B) = x(A) ± 256`
(`right` → +, `left` → −) and `y(B) = y(A) + (x − entry_x) × 8` px (`x` is in 8-px rows). A screen
is placed once; an edge whose implied position differs from the placed one is a **conflict** — a
back edge (`kind: "back"`) or a self-edge (`kind: "self"`, `to_screen == from_screen`) — and becomes
a labelled connector, never moving a screen. An edge that implies the placed position is neither
(no connector). The canvas is normalised to min x = min y = 0, bounds `max(x + 256) × max(y +
height_px)`.

**Markers** (`markers[]`, level pixels): one `kind: "exit"` per exit row — `screen` the source,
`side`/`row` the exit's, `x` the screen's own edge column (`x` for left, `x + 255` for right), `y` =
`y + row × 8`, `next` the exit's target or `"end"`, `entry_x` the exit's — and one `kind: "entry"`
per inter-screen edge, on the target's opposite side at row `entry_x`: `screen` the target, `side`
its opposite side, `row` = `entry_x`, `x` that edge column, `y` = `y + entry_x × 8`, and `next` the
**source** screen it comes from (the entry names the edge's other end). In the PNG a glyph is
anchored inward from the edge column and clamped inside its screen; the layout's `x`/`y` is the
edge point and is the glyph's own pixel.

**Connectors** (`connectors[]`): `{from_screen, side, row, to_screen, entry_x, kind, label}` with
`label` `"<side>, <row> → <to_screen>"`; the SVG draws a line from the exit point to the target's
entry point (for a self-edge, across the screen from its exit side to its opposite side) and the
label at the line's midpoint.

**Colours**, chosen once in `LevelMaps.cs` and not game constants — the guide's maps use 16 colours
and none of these three: the rectangle outline `#FF00FF` (magenta), the marker glyphs `#00FFFF`
(cyan), the connector lines and labels in the SVG `#FFFF00` (yellow); the SVG's text labels are
white with a black stroke.

The envelope: `{"ok":true,"verb":"guide","command":"maps","levels":<rendered level count>,"files":
<3 per level>,"reports":[{"level","png","bytes","width","height","screens","markers","connectors",
"sha256"}]}` — `bytes` and `sha256` are the PNG's. Refusals (`ok:false`, exit 1): a levels file, an
`--images` or an `--out` directory that does not exist; a levels JSON missing `schema`, `screens`,
`exits` or `level_defs`; a screen image missing or unreadable, a PNG that is not 8-bit RGB (the
indexed `Assets/Png.cs` codec's format is refused), a screen image whose size is not 256 ×
`height_px`; an exit whose `next` is outside the level's screens; a level whose screens do not all
place; an unknown option or a missing `--images`/`--out`. Nothing is written when any level refuses.
Two runs of the same inputs are byte-identical: no timestamps, no host paths.
