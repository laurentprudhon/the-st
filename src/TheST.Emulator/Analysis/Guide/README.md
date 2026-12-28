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

A line of its own, `::name{key=value …}` (values may be quoted). Three forms:

| directive | becomes |
|---|---|
| `::audio{src=audio/x.mp3}` | `<p><audio controls preload="metadata" src="data:audio/mpeg;base64,…"></audio></p>` |
| `::map{level=N src=maps/level_N.svg width=W height=H [objects=…] [masks=…] caption="…"}` | a `guide-map` figure (below) |
| `::name{k=v …}` | `<div class="guide-name" data-k="v" …></div>` — `src=` and `href=` values inlined as data URIs, every other key a `data-` attribute |

So `::overlay{…}` / `::gif{…}` follow the generic shape. Raw HTML lines stay the other hook:
`<audio preload="metadata" src="audio/…mp3">` (never `preload="none"`: a data URI then shows
`0:00/0:00`) and `<a class="dl-file" href="audio/x.sndh" download>` are inlined too. A `::name{…}`
left in the page is a check failure.

**`::map`** (#566) — the interactive level map:

```
<figure class="guide-map" data-level="N">
<button type="button" class="guide-map-open" aria-label="Open the map at 1:1 — W × H pixels"><img src="data:image/svg+xml;base64,…" alt="caption" width="W" height="H"></button>
<button type="button" class="guide-map-close" aria-label="Close the map">Close the map</button>
<span class="guide-map-hint">click the map to open it at 1:1 — W × H pixels</span>
<figcaption>caption</figcaption>
</figure>
```

The `<img>` is the only copy of the picture: in the text the CSS sizes it to the column
(`max-width:100%`, `image-rendering:auto`); clicking or activating the button adds `open` to the
figure, which becomes a fixed full-viewport dialog (`role="dialog"`, `aria-modal="true"`) whose
button is the scrollable pane (`overflow:auto`, the image at its natural pixels,
`image-rendering:pixelated`), with the Close button shown and body scroll locked. Esc, the Close
button or a click on the closed state shut it and put focus back on the pane's button. The
template script scrolls the focused pane with the arrow keys, Page Up/Down, Space, Home and End
(measured in a browser: a focused scroll container did not scroll on PageDown by itself). No
data URI is repeated for the thumbnail and the pane, and an SVG embedded as `<img>` is not an
inline `<svg>` (so its `<image>` does not fail `svg-external`).

**`::map` overlays** (#567) — `objects=` and `masks=` name two more files that `guide maps` writes
(below). Each is an SVG **source** the builder reads and inlines as a `<svg class="guide-map-layer">`
inside a `<span class="guide-map-stack">` that wraps the map's `<img>` in the open button:

```
<button …><span class="guide-map-stack"><img data-asset="…" src="data:image/svg+xml;base64,…" alt="…" width="W" height="H"><svg class="guide-map-layer" xmlns="…" width="W" height="H" viewBox="0 0 W H">…</svg></span></button>
```

The stylesheet positions the layer absolutely over the image (`inset:0;width:100%;height:100%`,
`pointer-events:none`), so the layer is its own file, the map keeps its one data URI and the 1:1
pane still scrolls the image at natural size. The layer is inline only because a `<img>`'s content
cannot be scripted: the mask layer carries one `<g id="mask-<type>" data-bit data-label data-count
data-rects style="display:none">` per type and the **masks** figure emits one checkbox per group
inside the figure (outside the pane) — `<label class="guide-map-check"><input type="checkbox"
data-map-layer="mask-…"><span>deadly</span><code>0x04</code></label>` — and the template script
shows and hides that group (`box.checked ? '' : 'none'`). The objects layer has no checkbox: its
legend is part of the layer. A layer the guide lacks (or one that is not an SVG document) is a
`missing-asset` issue and fails the build. Every `id` in a layer is suffixed per placement
(`family-guards-1`, `mask-deadly-2`, one counter across the whole build) so the page keeps one
element per id even when a layer is placed twice (chapter 3 and chapter 9).

**One data URI per asset (#566).** A file the guide names twice is inlined once: the first
occurrence in page order keeps its `src`/`href` data URI and gains `data-asset="<relative name>"`;
every later occurrence carries `data-asset="<relative name>"` alone (`<img data-asset="…" alt=…
width=… height=…>`, `<audio … data-asset="…"></audio>`) and the template script's `assets` map
copies the URI from the first occurrence at load. The build report's `assets` count is the number
of distinct referenced files; `guide check`'s `srcs`/`dataUris` count the inline payloads (one per
distinct file). An asset named once is untouched.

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
   (`directive-unexpanded`);
8. an inline `<svg>` carries no external reference — an `href` that is not `#…`, a `url(…)` that is
   not an `#id`, an `<image>` element or an `@font-face`/`@import` rule fails `svg-external`
   (the report counts the `svgs`; the figure kit's drawings and the map layers are such inline
   svgs and carry shapes only — a layer that carried an `<image>` would fail here, which is what
   the harness proves on a broken copy);
9. no figure fence left unrendered — a figure fence emitted as a code block
   (`class="language-blocks"` …) or a bare ```` ```bands ```` line in the page fails
   `figure-unexpanded`;
10. every `data-asset` key is bound — a tag carrying `data-asset` with no data URI of its own must
    have an occurrence in the page carrying the same key and a data URI (`asset-unbound`).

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
| `level_<N>.objects.svg` | the object layer (#567), transparent, the same viewBox: `<g id="objects">` with a `<g id="family-<id>" data-label data-count>` per family of `ObjectFamilies` present in the level — one 8 × 8 symbol per spawn at `screen.x + x_px`, `screen.y + y_px` — and a `<g id="legend">` of swatches, family names and counts in the map's bottom-left corner |
| `level_<N>.masks.svg` | the collision-mask layer (#567), transparent, the same viewBox: one hidden `<g id="mask-<type>" data-bit="0xNN" data-label data-count data-rects>` per `MaskLayers` entry — the merged `<rect>`s of the tiles whose mask byte has the type's bits, the per-tile mask (never the box merge) |

### The overlay inputs and the two named tables (#567)

The two overlay files are written only when the scene JSON carries **all** of `spawns`, `collision`
and `macro_tiles` and every screen carries `macro_rows` (plus `tileset_selector`); a scene carrying
none writes the three files as before, and one carrying some and not the rest is refused by name.
What each part is:

- `spawns[]` `{screen, name, type, x_px, y_px}` — `name` is the walkthrough's census name (what
  the object layer groups by); `x_px`/`y_px` are screen-local pixels, placed at `screen.x + x_px`,
  `screen.y + y_px` on the stitched canvas.
- `collision.tables[]` — the two 256-byte mask tables (`masks`, 512 hex chars; one with
  `selector: 0`, one non-zero): a screen's `tileset_selector` 0 reads table A, any other value
  table B, one byte per tile number.
- `macro_tiles` `{entries: 256, tile_bytes: 16, hex}` — the 256 × 16 macro tile table: each entry
  is a 4 × 4 block of 8 × 8 tile numbers (16 bytes).
- `screens[].macro_rows` — `rows` rows of eight macro-tile indices: the screen's own bytes of the
  level maps (8 macro tiles across = 256 px; each expands to 4 × 4 tiles).

The **one** table each layer reads is named in `LevelMaps.cs` and keyed by the data, no title
constant and no game address:

- `ObjectFamilies` — `(Id, Label, Shape, Colour, CensusNames)`: `guards` (circle, `guard`),
  `pickups` (square, `bullet refill`, `dynamite refill`), `items` (diamond, `500-point item`),
  `tokens` (triangle, `bonus token`, `bonus collect`), `objects` (cross — the catch-all: every
  census name no other family lists, i.e. the generic `object N`, types 24–73).
- `MaskLayers` — `(Id, Label, Bit, Colour, Opacity)`: `deadly` `0x04`, `land` `0x02`,
  `climbable` `0x20`, `support` `0x80`, `blocked` `0xD0` (any of bits 4, 6, 7 — `tile_collision_test`
  masks the merged mask with `0xD0` and returns carry when it is non-zero).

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
<3 per level, + 2 when the overlays are written>,"reports":[{"level","png","bytes","width","height",
"screens","markers","connectors","objects","maskTiles","written","sha256"}]}` — `bytes` and
`sha256` are the PNG's, `objects` the spawns drawn on that level, `maskTiles` the mask tiles
counted over its five types, `written` its files. Refusals (`ok:false`, exit 1): a levels file, an
`--images` or an `--out` directory that does not exist; a levels JSON missing `schema`, `screens`,
`exits` or `level_defs`; a screen image missing or unreadable, a PNG that is not 8-bit RGB (the
indexed `Assets/Png.cs` codec's format is refused), a screen image whose size is not 256 ×
`height_px`; an exit whose `next` is outside the level's screens; a level whose screens do not all
place; an unknown option or a missing `--images`/`--out`. Nothing is written when any level refuses.
Two runs of the same inputs are byte-identical: no timestamps, no host paths.

## Figures — the fence vocabulary (#571)

A figure is a group of **fenced blocks** in a chapter, drawn by the builder as an inline `<svg>`
inside `<figure class="guide-figure">` — no file in `img/`, no data URI, no link, no script. **A
figure is never hand-drawn and never drifts from its text**: the rows are the chapter's own numbers
and the picture is generated from them, or the build fails naming the chapter and the line. The
names mirror the-st's own book (`book/tools/draw-blocks.py`, `draw-timing.py`) so an author who
knows them needs no second vocabulary; where the guide differs it says so below.

Layout is presentation, not a claim: a block with no cell is an **error**, not a guess, and a
drawing whose geometry collides (a label over a block, two labels over each other, a wire crossing
a block, a label off the frame) is refused, the way the book's audits refuse one.

### The fences

Each figure is one **primary** fence (`blocks`, `bands`, `records`, `bits`, `grid`) plus the
**companion** fences that belong to it, in this order: `edges` and `layout` for `blocks`,
`signals` for `grid`, and an optional `figure` for any. A companion attaches to the nearest primary
fence before it; a companion before any primary, a second of one kind, or a companion of the wrong
family is a failure (`figure-fence`). The figures are numbered in reading order and their marker
ids carry the figure's own prefix (`{chapter-id}-f1-a-bus`), so two figures never share an id.

| fence | kind | columns | draws |
|---|---|---|---|
| `blocks` | primary | `id \| title \| detail*` | one box per row: the title in bold, the detail wrapped under it |
| `edges` | companion of `blocks` | `from \| to \| group \| wires* \| label*` | one arrow per row from `from` to `to`, coloured by `group`; the label is `label` (else `wires`); a row with no `from`/`to`/`group` fails. An `edges` fence with no rows is legal: a plate with no wires. `from = to` is a self-loop |
| `layout` | companion of `blocks` | `key \| value` | `kind` = `map` (default) · `flow` · `sequence`; every other row places a block: `block-id \| column row` (0-based, in the grid). **With no `layout` fence the blocks stack top to bottom in declaration order — a chain** |
| `figure` | companion of any | `title* \| note* \| ruler*` | one row: the title and the note drawn at the top-left of the figure; `ruler` is the tick step (`bands`: a hex step such as `0x10000`; `records`: a byte step) |
| `bands` | primary | `start \| end \| what \| kind \| note*` | an address/memory layout **to scale**: one vertical bar over the axis 0…max(end)+1, a band per row coloured by `kind`, the labels (what, note, `$start–$end`) to the right pushed apart so none collides, a hex ruler on the left |
| `records` | primary | `record \| total \| offset \| size \| field \| note*` | a typed record: one horizontal bar per record **to scale** (the record fills 600 px: the fields cut it at their offsets and sizes), a byte ruler under it (`+00`, `+08` …), and the **field table** below (offset `+0x…`, size `N B`, field, note). The record's name is drawn at the left of its bar and its byte total right-aligned at the bar's right end (`text-anchor="end"`) — never placed after a guessed width of the name, so a long record name cannot collide with the total (#650). Offsets, sizes and totals are decimal or hex (`0x…` / `$…`). Every row of one record repeats the same `total` |
| `bits` | primary | `row \| from \| to \| kind \| label \| note*` | a **bit plate**: one strip per `row` (the word), bit `max` at the left down to bit 0 at the right, cells coloured by `kind`, the bit numbers under the cells, and a span table below (`bits 3..0  kind  label — note`). Bits are decimal `0..63` |
| `grid` | primary | `length \| unit \| step \| major*` | exactly one row: the timing axis — its length, what it counts (`frames`, `clocks`, `µs`), the `step` an edge must land on, the label cadence `major` (default: the smallest of 1/2/5×10ⁿ giving at most ten labels) |
| `signals` | companion of `grid` | `row \| lane \| from \| to \| level \| label* \| pitch* \| count*` | one segment per row: the lane, its lane row (numbered 1…n, one lane per row), `from`→`to` on the grid, `level` 0 or 1; `pitch`+`count` repeat the segment `count` times every `pitch` steps and the label is drawn once; a lane is low wherever the table says nothing. Drawn as waveforms with an axis caption (`5000 frames · one step every 25 frames · labelled every 500 frames`) |

`*` marks an optional column. A column the kit does not know is a failure (`figure-row`), so a
typo cannot pass silently.

### The colour words

`edges`' `group` and `bands`/`records`/`bits`' `kind` are a closed catalogue — an unknown word is a
failure (`figure-edge`, `figure-span`), never a silent grey.

- **wire groups** (`edges`): `bus`, `memory`, `video`, `sound`, `interrupt`, `select`, `input`,
  `grant`, `storage`, `flow`, `data`, `state`, `trigger` — the legend at the foot of the figure
  names the ones the wires use, in that order.
- **layout kinds** (bands, bits): `ram`, `rom`, `cartridge`, `io`, `input`, `screen`, `storage`,
  `sound`, `system`, `fault`, `hole`, `free`, `code`, `data`, `workspace`, `image`, `header`,
  `palette`, `index`, `colour`, `plane`, `bit`.

### The caption

The `figure` fence's `title`/`note` live inside the drawing. The sentence a chapter writes under
the fence — its own paragraph, in the book's voice — is the caption the reader reads; leave a blank
line after the last fence of a figure so the caption is its own paragraph. **Figure labels are
visible text**: `banned-tokens.txt` is matched against the page's text, the `<text>` of an SVG
included — a label that trips a rule is reworded by the chapter, never exempted by the kit.

### What fails

`guide build` exits 1 and names the chapter, the rule and the line (the issue's `detail` reads
`line N: …`); the figure with an issue is not drawn:

- `figure-fence` — an unknown `layout` kind; a `blocks` fence with no `edges` fence (or a `grid`
  with no `signals`); a companion before any primary, twice for one figure, or of the wrong family;
- `figure-row` — a fence that is not a pipe table, an unknown or a missing column, a row whose cell
  count disagrees with its header, a number that is not a number, an address that is not hex
  (`0x…` / `$…`), a table with no rows;
- `figure-edge` — an edge naming a block that does not exist, or an unknown group;
- `figure-cell` — a block with no cell, a cell naming no block, two blocks in one cell;
- `figure-span` — a band whose `end` precedes its `start`, an unknown kind, a field running past
  its record's `total`, two fields of one record overlapping, two bit spans overlapping or outside
  0..63;
- `figure-signal` — an edge off the grid's step or outside the line, a segment ending before it
  starts, a level that is not 0 or 1, two lanes on one row, one lane on two rows, two segments of
  one lane overlapping, a repeat running past the line, lane rows not numbered 1…n;
- `figure-geometry` — the drawing's own audit: a wire crossing a block it does not belong to, a
  wire or a label outside the frame, a label over a block or another label (the legend included),
  a lane band touching its neighbour.

`guide check` adds the two page-level rules: `svg-external` (an inline `<svg>` carrying an `href`,
`xlink:href`, `url(http…)`/`url(data:…)`, `<image>` or a webfont) and `figure-unexpanded` (a figure
fence left in the page as a code block or as text).

### Where the guide's names differ from the book's

- **`records` and `bits` are new**: the book draws spans over an address axis (`bands`) and no
  typed record or bit plate; the guide's chapters 8, 9 and 7 declare records (fields at their
  offsets and sizes) and a bit plate (bit spans of a byte or a word).
- **The cells live in the chapter's `layout` fence, not in the tool's `GEOMETRY`**: the book's four
  grids are the tool's own because its four figures are the tool's; a guide chapter is an arbitrary
  graph the kit has never seen (a 13-state screen flow, a 3-block map), so the chapter declares the
  grid and a block with no cell is still an error.
- **`blocks` with no `layout` fence is a chain** (one column, declaration order) — the book spells
  that `sequence` in a `layout` fence; the guide accepts `kind = sequence` too, and adds `flow` for
  a diagram whose wires go backwards (a cycle is routed through the gaps below or beside the grid).
- Everything else — `blocks`, `edges` (with `wires` as the label's fallback), `figure` (`title`,
  `note`, `ruler`), `bands` (`start \| end \| what \| kind \| note`), `grid`/`signals`, the group
  legend, the fatal audits — is the book's, with the book's words.

