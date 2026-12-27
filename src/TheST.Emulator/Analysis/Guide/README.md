# `guide build` and `guide check` — the self-contained book (#565)

The book a revival guide becomes is one HTML file with no external request: every image, clip and
download is a data URI, every link is an anchor into the page, the palette placeholders are painted
from the guide's own data. These two verbs, in `analysis-cli`, are what build and grade it — no
third-party renderer, no browser.

```
analysis-cli guide build <guide-dir> [--out <page.html>]
analysis-cli guide check <guide-dir|page.html>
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
   (`directive-unexpanded`);
8. an inline `<svg>` carries no external reference — an `href` that is not `#…`, a `url(…)` that is
   not an `#id`, an `<image>` element or an `@font-face`/`@import` rule fails `svg-external`
   (the report counts the `svgs`);
9. no figure fence left unrendered — a figure fence emitted as a code block
   (`class="language-blocks"` …) or a bare ```` ```bands ```` line in the page fails
   `figure-unexpanded`.

**No browser is on the host**, so the check decodes the data URIs structurally and says so in its
`decode` row; it takes no network log and runs no `decodeAudioData`. One manual open of the page in
a browser is the witness the check cannot take.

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
| `records` | primary | `record \| total \| offset \| size \| field \| note*` | a typed record: one horizontal bar per record **to scale** (the record fills 600 px: the fields cut it at their offsets and sizes), a byte ruler under it (`+00`, `+08` …), and the **field table** below (offset `+0x…`, size `N B`, field, note). Offsets, sizes and totals are decimal or hex (`0x…` / `$…`). Every row of one record repeats the same `total` |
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

