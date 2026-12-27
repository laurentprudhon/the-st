# #565 — `guide build` and `guide check`: the self-contained book builder in the tree

> **Executed, verified and closed 2026-12-27** — PR #642 merged as `1825cc34`, host `7aecd6e9d21c`. The record is
> **`the-st-565-after-guide-builder.md`** (the witnesses, the fidelity proof, the traps, the gate
> stamp `runs/20261227T132717Z`: PASS, `check-guide` 34 `  ok  `, `assets` 113). This file is kept as
> the closing state of the door: what the tree hands you, and what is still open.

## Next ticket

**#564 — the stitched level maps** — its brief is `the-st-564-stitched-maps.md` (filed; cut its branch
once `Merge #565` is on `main`): a `guide maps` verb beside this family and the twelve rendered files
in `the-st-software`. It unblocks **#566** (the interactive maps), which consumes the hook set below.
The chapter rewrites **#572–#575** and the sound chapter **#562** are filed too; #566/#567/#568/#562
wait on the chapters they quote.

## What the tree hands you now

- **`analysis-cli guide build <guide-dir> [--out <page.html>]`** — the page: one self-contained HTML
  file. `Analysis/Guide/GuideMarkdown.cs` (the markdown subset: headings → anchor ids `#<id>`,
  `#<id>-sN`, `#<id>-sN-M`; code spans classified `code addr` / `code cite` / `code`; pipe tables in
  scroll divs; lists nested four spaces deep; raw HTML blocks passed through; `{: .cls }` images;
  chapter links mapped to anchors; external urls printed as text), `GuideManifest.cs` (`guide.json`),
  `GuideBuilder.cs` + `GuideTemplate.cs` (the chrome: the page's stylesheet, sidebar, filter and
  Download script, the palette fills), `GuideBuildCli.cs` (the verbs). Deterministic, no dependency.
- **`analysis-cli guide check <guide-dir|page.html>`** — `Analysis/Guide/GuideCheck.cs`: every href
  an in-page anchor or a `data:` download (`href-off-page`), every anchor an `id` (`dead-anchor`),
  every src a data URI that decodes as its media type (`src-not-inline`, `data-uri-bad`), no
  `http(s)` in any href/src (`external-url`), `banned-tokens.txt` when present (`banned-token`,
  `banned-rule`), no list inside a `<p>` (`collapsed-list`), no empty `sw-grid` (`palette-empty`),
  no unexpanded directive (`directive-unexpanded`). Exit 1 on any rule; `failures[]` names the rule
  and the token. **No headless browser is on the host** — the decode is structural and the payload's
  `decode` row says so.
- **The hook set** the later book tickets write against — **`src/TheST.Emulator/Analysis/Guide/README.md`**:
  - `::audio{src=audio/x.mp3}` → `<p><audio controls preload="metadata" src="data:audio/mpeg;…"></audio></p>`
  - `::name{k=v …}` → `<div class="guide-name" data-k="v" …></div>`, `src=`/`href=` inlined
    (`::map{level=1 src=img/level1.png}` is exercised in the fixtures)
  - raw HTML lines stay the other hook: `<audio … src="audio/…">`,
    `<a class="dl-file" href="…" download>`
  A `::name{…}` left in the page fails the check. The set is stable: three later tickets consume it.
- **The manifest** — `revivals/rick-dangerous/guide/guide.json` in `the-st-software`: the chapter list
  (file, anchor id, kicker, sidebar label), the hero, the sidebar lines, the footer, and the palette
  words (`pal-default`, `pal-alt` — the body image's `palettes[32] @ 0x3FA8E`, 4-digit 9-bit `0RGB`).
- **The rebuilt page** — `revivals/rick-dangerous/guide/rick-dangerous-guide.html`, 2 613 772 bytes,
  sha256 `48169b71…`, `guide check` clean (22 banned rules, 0 tokens, 126 hrefs all in-page or the
  one download, 61 srcs, 62 data URIs, 32 chips).
- **Where the check runs** — `scripts/guide-check.sh [<guide-dir>]` (the real guide is
  `the-st-software`'s; it is not a `validate.sh` row). `check-guide`, 34 `  ok  `, is the
  literal-fixture row of `scripts/validate.sh`.

## Rebuilding the page after a chapter edit

```
analysis-cli guide build <software-worktree>/revivals/rick-dangerous/guide
scripts/guide-check.sh <software-worktree>/revivals/rick-dangerous/guide
```

and commit the page beside its markdown in a `the-st-software` worktree. Never hand-edit the HTML.
Rebuild from the worktree tip, not from the shared clone (which lags).

## Still open beside the ticket

- the book's later tickets above (#564/#566/#567/#568/#562/#572–#575); the banned-token list is
  #569's and travels with the guide;
- a manual open of the page in a browser (58 images decoded, 3 players, 32 chips, no request but the
  browser's own favicon, 2026-12-27) is still the witness the check cannot take;
- the page's classes (`img.m`, `img.atlas`, `img.banner`, `img.heroimg`, `pre.codeblock`,
  `div.table-wrap`, `div.palette-block`, `span.sw`) are the 2026-12-22 design's, kept as they were.
