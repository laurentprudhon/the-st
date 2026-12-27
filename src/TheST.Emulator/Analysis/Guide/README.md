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
   (`directive-unexpanded`).

**No browser is on the host**, so the check decodes the data URIs structurally and says so in its
`decode` row; it takes no network log and runs no `decodeAudioData`. One manual open of the page in
a browser is the witness the check cannot take.
