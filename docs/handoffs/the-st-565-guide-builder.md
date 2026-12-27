# #565 — `guide build` and `guide check`: the self-contained book builder in the tree

> **Brief written 2026-12-26 on `origin/main` `445e52e8`; re-taken and rewritten 2026-12-27 on
> `origin/main` `291cc929`** (host `7aecd6e9d21c`), from worktrees whose §0 readings were run; the
> numbers below are that run's. Ticket **#565** (map #549), open, unassigned — one sitting: the
> builder and its checker, in `the-st`, replacing the scratch builder that is no longer on the
> host. It unblocks #566 (interactive maps), #567 (overlays), #568 (GIFs), #562 (audio) and the
> final rebuild of every later book ticket. The other frontier doors are #563 (level scene data)
> and #569 (the standalone book); the compiler residue is #612/#616/#620 and #623.
>
> **It owns the link defect the owner reported:** the built page today leaves **16 `href="…md"` links**
> to sibling markdown files (the guide README's table of contents) — measured on the committed
> `rick-dangerous-guide.html`; every link in the self-contained page must point into the page.
>
> **Since the filing (2026-12-26 → 2026-12-27):** **#561** landed — `guide/audio/` now holds **35
> files** (29 new clips, the 3 earlier clips, `catalogue.json`, `render.py`, `rick_dangerous.sndh`)
> and chapter 13 carries three `<audio>` players; the guide is 17 files, **2 560** lines (was
> 2 387); `check-assets` is **113** (was 111); **the scratch builder `/opt/data/cache/scratch-guide/
> build_html.py` is gone from the host** (no copy anywhere: see A1); and `check-citations` is
> **clean** (0 unresolved) once it is given all four projects — with the body project alone it
> reports 4 gaps (`0x0FFF8240`, `0x077F00` ×2, `unpack_read_bits`), which belong to `unpacked`.

## Next ticket

**#565** — the builder. Independent of every other door; land it first among the book doors so the
others build on a real `guide check`. Its one open question (Q1 below: where the builder lives) goes
to the owner on the ticket as a one-line ask.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-565; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 565-guide-builder \
    /opt/data/the-st-wt/565-guide-builder origin/main
cd /opt/data/the-st-wt/565-guide-builder
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=$PWD/tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
# the guide as you grade it: a worktree of the-st-software (never the shared clone)
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 565-guide-builder \
    /opt/data/the-st-wt/565-guide-builder-software origin/main
G=/opt/data/the-st-wt/565-guide-builder-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/565-guide-builder-software/revivals/rick-dangerous/project
$H check-assets | grep -cE '^ *ok '                           # 113 ok, 0 FAIL
wc -c $G/rick-dangerous-guide.html; sha256sum $G/rick-dangerous-guide.html
#   2602212 bytes; 63d6e2509cc8c18fe704fcc8528de83fe05859d486a36de87f2b1c13cc74d859
grep -o 'href="[^"]*\.md"' $G/rick-dangerous-guide.html | wc -l   # 16
ls $G/*.md | wc -l; cat $G/*.md | wc -l                          # 17 files, 2560 lines
ls $G/audio | wc -l                                              # 35
python3 -c "import markdown; print(markdown.__version__)"       # 3.11.2 — only in the Hermes venv
/usr/bin/python3 -c "import markdown" 2>&1 | tail -1             # ModuleNotFoundError — host python3 has none
$CLI check-citations $G --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 200
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":331,"unresolved":0,"clean":true …
```

Expected on `291cc929` (2026-12-27, measured): all as above; the built page's byte count and sha
are unchanged from 2026-12-22 (the markdown has moved on since: chapter 13's two cells by #561 —
the HTML is stale against the markdown until this ticket's builder rebuilds it); `check-citations`
prints **0 unresolved** with the **four** projects (with `--project body` alone it prints 4 —
the #569 brief's command was the body-only one).

## 1. What the tree hands you (taken on `291cc929`)

| fact | value |
|---|---|
| the scratch builder — **gone** | `/opt/data/cache/scratch-guide/build_html.py` and `/opt/data/cache/scratch-html/` **no longer exist on the host** (searched the whole of `/opt/data` and `/tmp`), and no committed copy exists: the behaviour to port is recorded in the skill's `guide-writing.md` ("The HTML edition": Python-Markdown with `tables`, `fenced_code`, `attr_list`, `sane_lists`, `md_in_html`; `<pre>` stashed so inline-code wrapping cannot touch it; `code.code.addr`/`.cite` classes for `0x…` spans; `src="img/…"`/`src="audio/*.mp3"`/`href="audio/…sndh"` rewritten to data URIs; `<div class="sw-grid" id="pal-default">`/`pal-alt` filled from the palette hex; heading ids `cid`/`cid-sN`/`cid-sN-M` + sidebar TOC + search filter; tables wrapped in scroll divs; `{: .m }`/`{: .atlas }` class on images; Download button rebuilt from `outerHTML`) **and is readable off the committed page itself** (`guide/rick-dangerous-guide.html`: its `<style>`, its `<nav>` sidebar, its `<script>` search, its `id`s and classes). A1 must therefore be written from the page, not from a lost script |
| the built page today | `guide/rick-dangerous-guide.html` — **2 602 212 B**, sha256 `63d6e2509cc8c18fe704fcc8528de83fe05859d486a36de87f2b1c13cc74d859`; 121 `href`s: 104 in-page anchors (all resolve), **16 `href="NN-slug.md"`** (the README TOC), 1 `data:` (the SNDH); 61 `src`s all data URIs; 130 `id=` |
| the guide as it stands | 17 markdown files, **2 560** lines; 17 `#` (one per file), 92 `##`, 5 `###`; 226 table lines; 14 fenced blocks (all ` ```c `); 3 `<audio controls preload="metadata" src="audio/…mp3">` in chapter 13; custom HTML in the chapters: `<p class="audio-title">` ×4, `<p class="palette-title">` ×2, `<div class="sw-grid">` ×2, `<div class="palette-block">` ×1, `<a class="dl-file">` ×1; images by markdown `![]()` with `{: .m }`/`{: .atlas }`; no `<figure>`/`<img>` raw tags |
| the guide's assets | `guide/img/` **65 files**: `map_00..46.png` (47), `map_spot_00/09/20/38.png` (4), `maps_contact.png`, 3 banners, `tiles_a/b.png`, `entity_frames.png`, `entity_frames_head.png`, `frames_0_79.png`, `frames_80_159.png`, `objects_types.png`, `font_sheet.png`, `title.png`, `hud_icons.png`. `guide/audio/` **35 files**: the 29 booking clips (`song-*.mp3`, `effect-*.mp3`, `timer-*.mp3`), the 3 earlier (`title-tune.mp3`, `level-1-tune.mp3`, `sound-effects.mp3`), `rick_dangerous.sndh`, `catalogue.json`, `render.py` — the last two are referenced from **no** markdown: the builder must inline only what the markdown points at and leave the rest alone (not fail on them) |
| the existing guides/tools in the tree | `book/` is `the-st`'s own book (`scripts/verify-book.sh`, `scripts/check-book-sources.py`, `scripts/generate-book-manifest.py`; `book/tools/*.py`: `crop-schematic.py`, `draw-blocks.py`, `draw-timing.py`, `fetch-figure.py`, `make-placeholder.py`, `render-appendices.py`, `tests/`) — Python + shell, **stdlib only** (no third-party import in any `scripts/*.py` or `book/tools/*.py`) |
| the guide verbs already in the toolchain | `analysis-cli check-citations <guide-dir> --project … --store … --ledger …` (17 files, 219 address tokens, 331 mentions, 0 unresolved with the four projects) and `analysis-cli excerpt <project> <function>` — `Analysis/Guide/GuideCli.cs`, `GuideCitations.cs`; the per-title tool precedent is `guide/audio/render.py` (#561, stdlib Python beside what it generates) |
| the host's tools | `node`/`npx` exist; **no** `playwright`, **no** chromium/chrome; `ffmpeg`/`ffprobe` present; `python3` on PATH is the Hermes venv (has `markdown` 3.11.2, Python 3.14), `/usr/bin/python3` has no `markdown` module |
| the guide's markdown uses | fenced ` ```c ` blocks, pipe tables, `{: .m }`/`{: .atlas }` image attributes, nested bullet lists under numbered items (4-space indentation — 3 collapses them under `sane_lists`), `**bold**`, `*italic*`, inline code, `[text](NN-slug.md)` chapter links, HTML `<audio controls preload="metadata" src="audio/…mp3"></audio>`, `<p class="audio-title">`, `<p class="palette-title">`, `<div class="palette-block">`, `<a class="dl-file" href="audio/rick_dangerous.sndh" download>`, `<div class="sw-grid" id="pal-default"></div>` |
| **the build on this host fails without `TMPDIR`** | the §0 block exports it; without it MSBuild dies with `MSB4014`/`MSB4223` and the failure outlives the directory — `dotnet build-server shutdown`, then re-run |

## 2. The asks, in order

### A0 — Q1, the builder's home (ask the owner, one line on the ticket)

The ticket says `analysis-cli guide build|check`, but today's builder needs a markdown renderer and
the tree's rule is no new dependency (only the Hermes venv carries Python-Markdown; `/usr/bin/python3`
has none). Options, with cost:

- **(a) recommended** — `analysis-cli guide build <guide-dir>` and `guide check <guide-dir>` in
  `Analysis/Guide/`, with a **minimal markdown renderer for the subset the guide uses** (headings,
  paragraphs, fenced code, pipe tables, nested/ordered/unordered lists, links, images + `{: .cls }`
  attrs, inline code/emphasis/bold, raw HTML passthrough lines, `md_in_html` blocks), covered by
  `check-reversec`-style harness rows; one binary, no dependency, the ticket title stands.
- **(b)** `scripts/guide-build.py` + `scripts/guide-check.py`, stdlib only, in the same Python
  style as `book/tools/` (and `guide/audio/render.py`) — no C# renderer, but the verb is not in
  `analysis-cli` and the ticket title/body must be corrected.
- (c) Python + `python-markdown` is not an option on this host unless the owner accepts a tool
  dependency: `/usr/bin/python3` has no `markdown` module.

Post the one-line question as the ticket's kickoff comment; take **(a)** unless he overrides.

### A1 — `guide build`

- Input: a guide directory (the 17 markdown files in chapter order defined by the file list — do not
  hard-code Rick Dangerous names; take order from a small `guide.json`/front-matter list if needed,
  or from the existing chapter list made data).
- Output: one self-contained HTML, **no external request**; every `img/`, `audio/*.mp3`, `.sndh`
  the markdown points at inlined as data URIs; palette placeholders filled; the widgets
  #566/#567/#568/#562 need exposed as a small directive set (e.g. `::audio{src=…}`, `::map{level=…}`,
  `::overlay{…}`, `::gif{…}` or plain HTML hooks the builder recognises — choose, write it in a
  `README` beside the builder, and keep it stable, since three later tickets consume it).
- **Links:** every markdown link to a sibling chapter (`NN-slug.md`, e.g. the 16 in `README.md`)
  becomes an in-page anchor of the built chapter id (`#ch-03`, `#manual`); in-page `#…` anchors keep
  resolving; every external `http(s)` link is refused or printed as text (the owner's ruling: URLs as
  text, zero external requests).
- Keep the design of today's page (sidebar TOC from h2s, search, Download button, the CSS classes),
  unless a defect forces a change; say what changed. The committed page is the reference: its
  `<style>`, `<nav>`, `<script>` and `id`/`class` vocabulary are the specification.

### A2 — `guide check`

A structural checker that fails (non-zero exit, prints the file and token) on:

1. any `href` that is not `#anchor` (or `data:` for a download) — the 16 `.md` links must be gone;
2. any `#anchor` with no matching `id` in the page;
3. any `<img src>`/`<audio src>`/`<source src>` that is not a data URI, or whose data URI does not
   decode (PNG signature, MP3 frame, gzip for SNDH — `decodeAudioData` is not available without a
   browser: decode the bytes structurally and say in the record that no headless browser ran);
4. any `http://`/`https://` URL in a link or src;
5. the banned-token list when the guide carries `banned-tokens.txt` (one regex per line, `#`
   comments; #569 writes that file — read it if present, do not require it);
6. a note about whether the markdown rendered without a collapsed nested list (a `<ul>` inside
   `<p>` heuristic) — the measured pitfall of the 2026-12-22 rewrite.
Run it on the rebuilt current guide: **0 failures**; prove each rule red on a tiny broken fixture
(a copied page with one `.md` href, a dead anchor, an http image, a truncated data URI) in the same
commit.

### A3 — the build's own witness and landing

- Harness rows (or `scripts/validate.sh` row if (b)): build the fixture guide and check it; the
  guide check on the real guide stays out of `validate.sh` (it reads the-st-software's files —
  say where the check runs: a `scripts/guide-check.sh` invoking the guide dir if present).
- Rebuild `revivals/rick-dangerous/guide/rick-dangerous-guide.html` with the new tool (in the
  `the-st-software` worktree), quote its new byte count and sha256 once, and verify the 16 `.md`
  hrefs are gone; the guide's markdown is not edited in this ticket (#569 does that).
- PR: `the-st` source + docs; a second commit (or the same PR's note) in `the-st-software` for the
  rebuilt HTML.

## 3. The bar to reproduce

- On `291cc929`: `check-assets` **113** ok, 0 FAIL; the guide page's byte count/sha above; 16 `.md`
  hrefs; the guide 17 files / 2 560 lines; `audio/` 35 files; `check-citations` (four projects) 17
  files / 219 tokens / 0 pairs / 331 mentions / 0 unresolved.
- After the change: the new harness rows counted from the check's own printed count (after the last
  edit to the check file); `check-assets` 113 stays; `src/TheST.Machine` unmoved; the rebuilt page
  passes `guide check` with 0 failures and has **0** non-anchor hrefs.
- Nothing else in `the-st-software` moves besides the rebuilt HTML (and the builder's docs if kept
  beside it).

## 4. Traps

1. **Only Hermes's venv has Python-Markdown** (`/opt/hermes/.venv/bin/python3`); `/usr/bin/python3`
   has none. A builder that silently runs only in the agent's venv is not in the tree — this is why
   A0 asks.
2. **The scratch builder is not there to read**: `/opt/data/cache/scratch-guide/` is gone. Do not
   spend the sitting looking for it; read the committed page (its CSS, sidebar, search script, ids)
   and the skill's `guide-writing.md` "The HTML edition" paragraph, and write the renderer against
   the real guide's markdown subsets (measured above).
3. **The 16 `.md` hrefs come from `README.md`'s own table of contents** (`[The game](01-the-game.md)`):
   map file names to chapter ids (`01-the-game.md` → `#ch-01`, `00-manual.md` → `#manual`,
   `README.md` → `#about`), not to headings. A bare `str.replace('.md','')` leaves `href="01-the-game"`
   which matches no id.
4. **Stash `<pre>` blocks before the inline-code pass** — without that the `0x…` inside code blocks
   get wrapped as `code.addr`. A port needs the same guard (or a token-aware renderer).
5. **`preload="metadata"`, never `preload="none"`** on the `<audio>` tags: `none` shows `0:00/0:00`
   for data URIs. Keep the inline `<audio>` lines the chapters already carry; the builder must not
   strip raw HTML.
6. **No headless browser on this host** (`playwright` absent, no chromium): a check can verify the
   HTML statically (hrefs, ids, data URIs) but cannot produce a browser network log. Say exactly
   what was measured — structural check + one manual browser open — and do not claim a headless
   run.
7. **`{: .m }`/`{: .atlas }` are `attr_list` syntax on images** and the tables are pipe tables — a
   minimal renderer must handle `attr_list` on images (the class drives the figure width in the
   page's CSS) and `sane_lists` (4-space nested lists). Test the renderer on the real guide, not on
   a toy document.
8. **Don't fork the palette hexes**: the palettes live in the body image (`palettes[32] 0x3FA8E`,
   default 16 words + alternate 16); keep the builder's input data-driven (or a documented constant
   with its source address) — #563's JSON carries them.
9. **`the-st-software` is swept by an hourly `SNAPSHOT` commit (`git add -A`)** — commit the rebuilt
   HTML in a worktree, rebase on `origin/main`, push `HEAD:main`; never edit the shared clone. The
   guide directory in the shared clone can move under you.
10. **Do not copy the scratch scripts into the repo**: there are none left anyway — the builder must
    run from the repo alone (given the guide directory), with no `/opt/data/cache` path inside.
11. **Do not edit the guide's markdown here** — #569 rewords it; a builder commit touches code and
    the rebuilt HTML only, so the two land in either order. (The HTML will then be stale against
    the markdown again — say so in the record until #569 rebuilds.)
12. **`TMPDIR` must exist before any `dotnet` call in this host** (§0).

## 5. Reading list

- Ticket **#565**; map **#549** Notes; the consumers #566, #567, #568, #562 and the standalone pass #569.
- The committed `revivals/rick-dangerous/guide/rick-dangerous-guide.html` — the behaviour to port,
  now that the scratch builder is gone (its CSS, sidebar TOC, search script, ids and classes).
- `src/TheST.Emulator/Analysis/Guide/GuideCli.cs`, `GuideCitations.cs` — the existing guide verbs in the same toolchain.
- `scripts/verify-book.sh`, `book/tools/` — the tree's existing book tooling conventions; and
  `revivals/rick-dangerous/guide/audio/render.py` — the per-title tool shape.
- `revivals/rick-dangerous/guide/README.md` (the TOC links) and chapters with figures/tables/audio
  (`07-graphics.md`, `08-the-levels.md`, `13-sound.md`).
