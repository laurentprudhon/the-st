# #565 — `guide build` and `guide check`: the self-contained book builder in the tree

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 block was run end to end; the readings it printed are quoted below. Ticket
> **#565** (map #549), open, unassigned — one sitting: the builder and its checker, in `the-st`,
> replacing the scratch `build_html.py`. It unblocks #566 (interactive maps), #567 (overlays),
> #568 (GIFs), #562 (audio) and the final rebuild of every later book ticket. The other frontier doors
> are #550, #551, #561, #563, #569.
>
> **It owns the link defect the owner reported:** the built page today leaves **16 `href="…md"` links**
> to sibling markdown files (the guide README's table of contents) — measured on the committed
> `rick-dangerous-guide.html`; every link in the self-contained page must point into the page.

## Next ticket

**#565** — the builder. Independent of every other door; land it first among the book doors so the
others build on a real `guide check`. Its one open question (Q1 below: where the builder lives) goes to
the owner on the ticket as a one-line ask.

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
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
G=/opt/data/the-st-software/revivals/rick-dangerous/guide
$H check-assets | grep -cE '^ *ok '                           # 111 ok, 0 FAIL
wc -c $G/rick-dangerous-guide.html; sha256sum $G/rick-dangerous-guide.html
#   2602212 bytes; 63d6e2509cc8c18fe704fcc8528de83fe05859d486a36de87f2b1c13cc74d859
grep -o 'href="[^"]*\.md"' $G/rick-dangerous-guide.html | wc -l   # 16
python3 -c "import markdown; print(markdown.__version__)"        # 3.11.2 — only in the Hermes venv
/usr/bin/python3 -c "import markdown" 2>&1 | tail -1             # ModuleNotFoundError — host python3 3.13 has none
$CLI check-citations $G --project /opt/data/the-st-software/revivals/rick-dangerous/project/body \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 200
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":201,"pairs":0,"mentions":289,"unresolved":2 …
```

Expected on `445e52e8` (2026-12-26): all as above (the 2 unresolved are `0x077F00` ×2, see #569).

## 1. What the tree hands you (taken on `445e52e8`)

| fact | value |
|---|---|
| the scratch builder to replace | `/opt/data/cache/scratch-guide/build_html.py` (also an older copy in `/opt/data/cache/scratch-html/`): `CHAPTERS` list — `('about','About this guide','README.md')`, `('manual','Manual','00-manual.md')`, `('ch-01'…'ch-15', …)`; Python-Markdown with extensions `tables`, `fenced_code`, `attr_list`, `sane_lists`, `md_in_html`; regex hardening after conversion: `<pre>` blocks stashed so inline-code wrapping cannot touch them, `code.code.addr`/`.cite` classes for `0x…` spans, `src="img/…"`/`src="audio/*.mp3"`/`href="audio/…sndh"` rewritten to data URIs, `<div class="sw-grid" id="pal-default">`/`pal-alt` filled from the palette hex, heading ids (`cid`, `cid-sN`, `cid-sN-M`) + sidebar TOC + search filter, tables wrapped in scroll divs, `{: .m }` / `{: .atlas }` class on images, Download button rebuilt from `outerHTML` |
| the built page today | `guide/rick-dangerous-guide.html` — **2 602 212 B**, sha256 `63d6e2509cc8c18fe704fcc8528de83fe05859d486a36de87f2b1c13cc74d859`; 121 `href`s: 104 in-page anchors (all resolve), **16 `href="NN-slug.md"`** (the README TOC), 1 `data:` (the SNDH); 61 `src`s all data URIs |
| the scratch's other outputs | `guide/img/` 65 files (`map_00..46.png`, `maps_contact.png`, banners, tilesets, frames, `objects_types.png`, `font_sheet.png`, `title.png`, `hud_icons.png`), `guide/audio/` 3 MP3 + `rick_dangerous.sndh` |
| the existing guides/tools in the tree | `book/` is `the-st`'s own book (`scripts/verify-book.sh`, `book/tools/*.py`: `draw-blocks.py`, `draw-timing.py`, `render-appendices.py`; `scripts/generate-book-manifest.py`) — Python + shell, **stdlib only** (no third-party module imported by any `scripts/*.py` or `book/tools/*.py`) |
| the guide verbs already in the toolchain | `analysis-cli check-citations <guide-dir>` (17 files, 201 address tokens, 289 mentions, 2 unresolved with the store + keys ledger) and `analysis-cli excerpt <project> <function>` — `Analysis/Guide/GuideCli.cs`, `GuideCitations.cs` |
| the host's tools | `node`/`npx` exist; **no** `playwright`, **no** chromium/chrome installed (`~/wasm-tools` is absent); `ffmpeg`/`ffprobe` present; `python3` on PATH is the Hermes venv (has `markdown` 3.11.2), `/usr/bin/python3` is 3.13 and its `import markdown` fails |
| the guide's markdown uses | fenced ` ```c ` blocks, pipe tables, `{: .m }`/`{: .atlas }` image attributes, nested bullet lists under numbered items (4-space indentation — 3 collapses them under `sane_lists`), `**bold**`, `*italic*`, inline code, `[text](NN-slug.md)` chapter links, HTML `<audio controls preload="metadata" src="audio/…mp3"></audio>`, `<p class="audio-title">`, `<a class="dl-file" href="audio/rick_dangerous.sndh" download>`, `<div class="sw-grid" id="pal-default"></div>` |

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
  style as `book/tools/` — no C# renderer, but the verb is not in `analysis-cli` and the ticket
  title/body must be corrected.
- (c) Python + `python-markdown` is not an option on this host unless the owner accepts a tool
  dependency: `/usr/bin/python3` has no `markdown` module.

Post the one-line question as the ticket's kickoff comment; take **(a)** unless he overrides.

### A1 — `guide build`

- Input: a guide directory (the 17 markdown files in chapter order defined by the file list — do not
  hard-code Rick Dangerous names; take order from a small `guide.json`/front-matter list if needed,
  or from the existing `CHAPTERS` shape made data).
- Output: one self-contained HTML, **no external request**; every `img/`, `audio/*.mp3`, `.sndh`
  inlined as data URIs; palette placeholders filled; the widgets #566/#567/#568/#562 need exposed as
  a small directive set (e.g. `::audio{src=…}`, `::map{level=…}`, `::overlay{…}`, `::gif{…}` or
  plain HTML hooks the builder recognises — choose, write it in a `README` beside the builder, and
  keep it stable, since three later tickets consume it).
- **Links:** every markdown link to a sibling chapter (`NN-slug.md`, e.g. the 16 in `README.md`)
  becomes an in-page anchor of the built chapter id (`#ch-03`, `#manual`); in-page `#…` anchors keep
  resolving; every external `http(s)` link is refused or printed as text (the owner's ruling: URLs as
  text, zero external requests).
- Keep the design of today's page (sidebar TOC from h2s, search, Download button, the CSS classes),
  unless a defect forces a change; say what changed.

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

- On `445e52e8`: `check-assets` **111** ok, 0 FAIL; `check-reversec` 102 ok; the guide page's byte
  count/sha above; 16 `.md` hrefs; `check-citations` 17 files / 201 / 0 / 289 / 2 unresolved.
- After the change: the new harness rows counted from the check's own printed count (after the last
  edit to the check file); `check-assets` 111 stays; `src/TheST.Machine` unmoved; the rebuilt page
  passes `guide check` with 0 failures and has **0** non-anchor hrefs.
- Nothing else in `the-st-software` moves besides the rebuilt HTML (and the builder's docs if kept
  beside it).

## 4. Traps

1. **Only Hermes's venv has Python-Markdown** (`/opt/hermes/.venv/bin/python3`); `/usr/bin/python3`
   is 3.13 without it. A builder that silently runs only in the agent's venv is not in the tree —
   this is why A0 asks.
2. **The 16 `.md` hrefs come from `README.md`'s own table of contents** (`[The game](01-the-game.md)`):
   map file names to chapter ids (`01-the-game.md` → `#ch-01`, `00-manual.md` → `#manual`,
   `README.md` → `#about`), not to headings. A bare `str.replace('.md','')` leaves `href="01-the-game"`
   which matches no id.
3. **The scratch builder stashes `<pre>` blocks with a `\x00CODEBLOCK{n}\x00` sentinel** before the
   inline-code regex runs — without that the `0x…` inside code blocks get wrapped as `code.addr`.
   A C# port needs the same guard (or an AST/token-aware renderer).
4. **`preload="metadata"`, never `preload="none"`** on the `<audio>` tags: `none` shows `0:00/0:00`
   for data URIs. Keep the inline `<audio>` lines the chapters already carry; the builder must not
   strip raw HTML.
5. **No headless browser on this host** (`playwright` absent, no chromium): a check can verify the
   HTML statically (hrefs, ids, data URIs) but cannot produce a browser network log. Say exactly
   what was measured — structural check + one manual browser open — and do not claim a headless
   run.
6. **`{: .m }`/`{: .atlas }` are `attr_list` syntax on images** and the tables are pipe tables — a
   minimal renderer must handle `attr_list` on images (the class drives the figure width in the
   page's CSS) and `sane_lists` (4-space nested lists). Test the renderer on the real guide, not on
   a toy document.
7. **Don't fork the palette hexes**: the scratch builder holds `DEF_HEX`/`ALT_HEX` for the palette
   swatches (`000006000533…`). The palettes live in the body image (`palettes 0x3FA8E`,
   `0x3FAAE`); keep the builder's input data-driven (or a documented constant with its source
   address) — #563's JSON carries them.
8. **`the-st-software` is swept by an hourly `SNAPSHOT` commit (`git add -A`)** — commit the rebuilt
   HTML in a worktree, rebase on `origin/main`, push `HEAD:main`; never edit the shared clone.
9. **Do not copy the scratch scripts into the repo**: the builder must run from the repo alone
   (given the guide directory), with no `/opt/data/cache` path inside.
10. **Do not edit the guide's markdown here** — #569 rewords it; a builder commit touches code and
    the rebuilt HTML only, so the two land in either order.

## 5. Reading list

- Ticket **#565**; map **#549** Notes; the consumers #566, #567, #568, #562 and the standalone pass #569.
- `/opt/data/cache/scratch-guide/build_html.py` — the behaviour to port (read it whole; it is ~380 lines).
- `src/TheST.Emulator/Analysis/Guide/GuideCli.cs`, `GuideCitations.cs` — the existing guide verbs in the same toolchain.
- `scripts/verify-book.sh`, `book/tools/` — the tree's existing book tooling conventions.
- `revivals/rick-dangerous/guide/README.md` (the TOC links) and a chapter with figures/tables (`07-graphics.md`, `08-the-levels.md`).
