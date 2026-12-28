# The guide's page: `guide build` and `guide check`

`analysis-cli guide build <guide-dir> [--out <page.html>]` and `guide check <guide-dir|page.html>`
(`src/TheST.Emulator/Analysis/Guide/`). No third-party renderer, no browser: a markdown subset
renderer (`GuideMarkdown.cs`), a manifest (`GuideManifest.cs`), the page's chrome as constants
(`GuideTemplate.cs`), the rules (`GuideCheck.cs`). `Analysis/Guide/README.md` beside the builder is
the authority the later book tickets read; this file is the working detail.

## The guide directory

```
<guide-dir>/
  README.md            the intro: anchor #about; its h1 is the book's title and is not printed
  00-manual.md         a chapter: anchor #manual (the slug), kicker "Manual"
  NN-slug.md           a chapter: anchor #ch-NN, kicker "Chapter N", sidebar label its h1
  guide.json           optional manifest
  img/  audio/ …       the assets the markdown names
  banned-tokens.txt    optional: one regex per line, '#' starts a comment
  <output>.html        the built page
```

Only what the markdown points at is inlined: a file sitting in `img/`/`audio/` that no chapter names
(a catalogue, a render script) is left alone, and a file the markdown names and the directory lacks
is an issue (`missing-asset`) that fails the build.

## `guide.json`

| field | meaning |
|---|---|
| `title`, `output` | `<title>`, the page's file name (also the script's download name) |
| `rendered` | the date a sidebar line prints (`{rendered}`), if one uses it |
| `brand` | `{mark, name, tag}` |
| `kicker`, `titleHtml`, `lede`, `metaHtml` | the hero: plain kicker, the `<h1>` inner html, plain lede, html note |
| `badges` | `[{count, text, class?}]`; `class: "g"` is the green badge |
| `sidebar` | the sidebar footer's lines (html), joined by `<br>` |
| `footerHtml` | the page's footer (html) |
| `palettes` | `{ "<sw-grid id>": ["0RGB word", …] }` — four hex digits each |
| `palettesSource` | where the words came from (address, image) — a comment for the reader |
| `chapters` | `[{file, id, kicker, nav, showTitle?}]` in order; `showTitle: false` hides the h1 |

Placeholders filled in `badges[].count` and `sidebar[]`: `{files}`, `{lines}` (the chapters whose
title is printed), `{chapters}`, `{audio}` (players built), `{rendered}`. Without a manifest the
chapter list is derived from the file names and the page carries the title alone.

A banned-token list travels with the guide: a word the book must not carry (a trace of the tooling,
the sessions, the author, a dated stamp) is one regex a line, `#` comments; the chrome's own text in
`guide.json` is graded like the chapters, so a line such as `Rendered 20…` in the sidebar or a tool's
name in the footer fails the check on the built page.

## Palette words

The input is an ST 9-bit colour word `0RGB` (red bits 8-6, green 5-3, blue 2-0), four hex digits in
the manifest. The chip's 8-bit component is the 3-bit value doubled into both nibbles (v = 6 →
`cc`, 4 → `88`, 1 → `22`), the label is the three digits as `$rgb` (`0x0600` → `#cc0000`, `$600`).
The `sw-grid` placeholder in the markdown is `<div class="sw-grid" id="pal-default"></div>`; the
built grid keeps the `id` and holds sixteen `<div class="sw">` cells.

## The markdown subset

Headings (`#` → the chapter's anchor id, printed on the section and on the h1; `##` → `{id}-sN`;
`###` → `{id}-sN-M`), paragraphs, fenced code → `<pre class="codeblock"><code
class="language-c">` (HTML-escaped, quotes as `&quot;` — Python-Markdown's escaping, kept so the
fidelity diff is empty), pipe tables → `<div class="table-wrap"><table>` with a newline between
rows, ordered/unordered lists nested four spaces deep (a nested list closes its `<li>` after the
child `</ul>` — never inside a `<p>`), blockquotes, raw HTML blocks passed through (a bare `<code>`
gets `class="code"`), inline `**bold**`, `*italic*`, `[text](…)`, `![alt](src){: .cls }`, `` `code` ``.

- Code spans: `0x` + three or more hex digits → `code addr`; `0xADDR = 0xVAL` → `code cite`; two
digits or anything else → plain `code`. A fenced block is never touched by the code-span pass.
- Links: a sibling chapter file → that chapter's anchor (`README.md` → `#about`, `00-slug.md` →
  `#slug`, `NN-slug.md` → `#ch-NN`); `#…` kept; `http(s)` printed as text with the url beside it
  (`text (url)`); a guide asset inlined as a data URI; anything else recorded as `unresolved-link`.
- Attributes: `{: .m }` / `{: .atlas }` / `{: .banner }` become `class=`; the stylesheet sizes them.
- Raw HTML: `src="…"`/`href="…"` with a local path are inlined as data URIs; `preload="metadata"`
  stays on an `<audio>`; `<code>` → `<code class="code">`.

## The directive set (stable: later book tickets write against it)

| line | becomes |
|---|---|
| `::audio{src=audio/x.mp3}` | `<p><audio controls preload="metadata" src="data:audio/mpeg;base64,…"></audio></p>` |
| `::map{level=N src=… width=W height=H [objects=…] [masks=…] caption=…}` | the `guide-map` figure: one `<img>` (data URI, `data-asset` on a repeat) in a `<span class="guide-map-stack">`, the `objects`/`masks` layers inlined over it as `<svg class="guide-map-layer">`, one checkbox per `mask-…` group |
| `::name{k=v …}` | `<div class="guide-name" data-k="v" …></div>`, `src=`/`href=` inlined |

A value may be quoted (`key="a b"`); keys become `data-<key>`. `::map{level=1 src=img/level1.png}`
is the fixture's case. A `::name{…}` left in the built page fails the check.

## Map overlays — `guide maps`' two layer files, `::map{objects= masks=}` (#567)

`guide maps` writes `level_<N>.objects.svg` and `level_<N>.masks.svg` beside the PNG/SVG/JSON when the
scene carries `spawns`, `collision` and `macro_tiles` and every screen its `macro_rows` and
`tileset_selector` (all or none: `spawns` without `collision` is refused by name; a scene with none
writes the 3 files as before). The one table each reads is named in `LevelMaps.cs`: `ObjectFamilies`
keyed by the walkthrough's census names (guards, pickups, 500-point items, bonus tokens, and the
catch-all `objects` for `object N`), `MaskLayers` (deadly 0x04, land 0x02, climbable 0x20, support
0x80, blocked 0xD0 — `tile_collision_test` masks with 0xD0). The tile numbers come from
`macro_rows` (each row eight macro-tile indices) through the 256 × 16 `macro_tiles` table (a macro
tile is a **4 × 4** block of 8-px tiles, the vendored `struct MacroTile` — not 64 tiles); the mask
byte is the screen's tileset selector's 256-byte table entry. Envelope gains per level `objects`,
`maskTiles`, `written`; `files` counts 5 a level.

The builder inlines a layer raw (`GuideBuilder`'s `Raw`), strips the XML prolog, adds
`class="guide-map-layer"`, and suffixes every `id` with a build-wide counter so a layer placed twice
keeps unique ids; `::map{masks=}` parses the `mask-…` groups for the checkboxes. A layer carrying an
`<image>` fails `svg-external` (the rule refuses any inline `<image>`); a missing layer file is
`missing-asset`. Browser witness that the check cannot take: click each checkbox and assert the
group's display flips and its rect count / summed rect area match `data-rects` / `data-count`, and
that each objects family's children count equals `data-count` and the chapter 3 census sums.

## `guide check` rules

| rule | fails on |
|---|---|
| `href-off-page` | an href that is not `#anchor` or `data:` (a sibling `.md` link) |
| `dead-anchor` | a `#anchor` with no `id` in the page |
| `src-not-inline` | a `src` that is not a data URI |
| `data-uri-bad` | a data URI that does not decode, or whose bytes are not the media type's (PNG/GIF/JPEG/WEBP signature, MP3 `ID3` or frame sync, WAV, gzip `1f 8b` or an `SNDH` magic in the first 64 bytes for `application/octet-stream`) |
| `external-url` | an `http(s)://` in an href or src (a url in the text is allowed) |
| `banned-token`, `banned-rule` | a `banned-tokens.txt` regex matching the page's visible text; a malformed line |
| `collapsed-list` | a `<ul>`/`<ol>` inside a `<p>` |
| `palette-empty` | a `sw-grid` with no chips |
| `directive-unexpanded` | a `::name{` left in the page |

The list is read from the guide directory, and from the page's directory when a page path is
given. The `decode` row of the payload says the decode was structural and no headless browser ran;
one manual open in a browser is the witness the check cannot take.

## Port fidelity: rebuild the input snapshot

When a page or report was produced by a scratch script that is gone and the tree has the new
builder, the sharpest proof of the port is to run it on the *old input*:

```sh
git -C <repo> log --oneline -- <path-of-the-committed-output> | head -3   # the commit it was built from
git -C <repo> archive <sha> <dir> | tar -x -C <scratch>/old --strip-components=<n>
<new tool> <scratch>/old                                                  # build from the old markdown
```

Then normalise the data URIs of both files (a regex replacing everything after the
`data:<type>;base64,` head with a fixed token — a 100 KB base64 run makes any character-level diff
crawl, so use a line diff on the normalised copies) and diff. What may still show: the defects the
ticket fixed, the design choices it states, the date and the counts computed from the files, and a
newline between sections. Anything else is the port. A stale number in the old artefact (a line
count that never matched its own markdown) is the old builder's, not the port's.

## Fixtures in the harness

`tools/validation-harness/CheckGuide.cs`: a three-file guide (`README.md`, `00-manual.md`,
`01-game.md`) with one of everything (chapter link, nested list, pipe table, fenced block, an image
with `{: .m }`, an `::audio` and a `::name{…}` directive, a raw `<audio>`, a `dl-file`, a `sw-grid`,
an unnamed asset that must be left alone), real tiny PNG/ID3-headed MP3/SNDH-headed bytes, and a
manifest; then: the build's counts, the page's shape, two builds byte-identical and no host path,
`--out`, the check clean, and each rule red on a copy of the page with one defect spliced in (the
copy is checked by path — which also exercises the banned list beside the page).
