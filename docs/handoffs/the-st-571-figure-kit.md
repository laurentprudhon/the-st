# #571 — a figure kit for the book: diagrams and timing graphs from declarative blocks

> **Brief written 2026-12-27 on `origin/main` `68b71671`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 readings were run; the guide is `the-st-software` `main` `18f3532` (after
> #565's page rebuild `0f103ae`, #569 `d8bcdbf`, #563 `463743b`). Ticket **#571** (map #549,
> handle **D3**), open, unassigned — one sitting in **`the-st`** only (`Analysis/Guide/`, the
> harness rows, `README.md`), plus the docs record.
>
> **Blocked by C3 (#565, the guide builder)**: open, assigned (`laurentprudhon`), its worktree
> `/opt/data/the-st-wt/565-guide-builder` at `cd762a2a` carrying
> `Analysis/Guide/{GuideBuildCli,GuideBuilder,GuideCheck,GuideManifest,GuideMarkdown,GuideTemplate}.cs`,
> a `README.md`, `scripts/guide-check.sh` and the `check-guide` row (**33** ok in flight), while
> **`the-st` `main` still has no `guide` verb** — the CLI's verb list ends `check-citations,
> excerpt, rename or retype`. **§0's precondition decides whether the sitting may start.**
>
> It writes the kit only. The four chapter tickets **#572–#575** (briefs on `main`,
> `the-st-572…575-*.md`) add the sixteen figures that consume it; #564 (the stitched maps),
> #562, #566–#568, #570, #576 and #577 all come after and none of them is touched here.

## Next ticket

**#571** — the kit. After it, the four chapter rewrites add their figures as fenced blocks in the
chapters, rendered by `guide build`, and #566/#567/#568/#562 add their directives on the same page.

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-571; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 571-figure-kit /opt/data/the-st-wt/571-figures origin/main
cd /opt/data/the-st-wt/571-figures
dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
$CLI 2>&1 | head -c 220        # verb list today: ... check-citations, excerpt, rename or retype — NO guide verb
ls src/TheST.Emulator/Analysis/Guide/          # today: GuideCli.cs GuideCitations.cs (+ #565's files once #565 lands)
ls scripts/guide-check.sh 2>&1; grep -n 'check-guide' scripts/validate.sh 2>/dev/null | head -3
# the guide as you grade it: a worktree of the-st-software (never the shared clone)
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 571-figure-kit \
    /opt/data/the-st-wt/571-figures-software origin/main
G=/opt/data/the-st-wt/571-figures-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/571-figures-software/revivals/rick-dangerous/project
$CLI check-citations $G --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 190
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":332,"unresolved":0,"clean":true,"gaps":[] …
ls $G/*.md | wc -l; cat $G/*.md | wc -l; ls $G/guide.json; wc -c $G/rick-dangerous-guide.html
#   17 files, 2556 lines; guide.json present; page 2 613 772 B (sha256 48169b710b6cc57f…)
```

**The precondition — the first command must not fail; if it does, #565 is not on `main` and this
ticket is still blocked:**

```sh
$CLI 2>&1 | grep -c 'guide'                      # 0 today; must be ≥ 1 on main before you start
$CLI guide check $G                              # must exit 0 (0 failures) on the guide as it stands
```

If `guide` is absent: **#565 has not landed** — stop, comment one line on #565 that #571 waits on
it (its branch `565-guide-builder` is a sibling's live worktree: do not start a second one), and
take nothing. Do not write a second builder, do not put figures in a separate script beside the
guide: the ticket says the kit lives **inside the guide builder**.

When `guide` is present, read **`src/TheST.Emulator/Analysis/Guide/README.md`** (as #565 left it:
the verbs, the guide directory layout, `guide.json`'s fields, the markdown subset, the directive
set `::name{k=v …}` and the seven check rules) and **#565's brief**, then the-st book's
`book/tools/` (below) — the kit is "the equivalent of `the-st/book/tools/` for this book".

## 1. What the tree hands you (taken on `68b71671` / `18f3532`)

| fact | value |
|---|---|
| **the builder's surface** (#565, as its branch's README documents at `cd762a2a`) | `analysis-cli guide build <guide-dir> [--out <page.html>]` → `<guide-dir>/<guide.json's output>`, `guide check <guide-dir\|page.html>`; files `Analysis/Guide/{GuideBuildCli,GuideBuilder,GuideCheck,GuideManifest,GuideMarkdown,GuideTemplate}.cs` + `README.md`; a new subcommand goes in `GuideBuildCli.cs`'s `GuideVerb(arguments)` switch and the verb list in `Analysis/Cli.cs` (exit rules: `verb == "guide"` → exit 1 on `clean:false` or a failed check); the tree's own harness row is **`check-guide`** (literal fixtures only), the real guide is graded by `scripts/guide-check.sh [<guide-dir>]` |
| the builder's hooks already stable | a line of its own `::name{key=value …}` → `<div class="guide-name" data-k="v" …>` (an unexpanded directive fails the check); raw HTML lines are passed through and inlined (`<audio preload="metadata" src="audio/…">`, `<a class="dl-file">`); markdown: ATX headings (`##` → `{id}-sN`, `###` → `{id}-sN-M`), pipe tables, fenced blocks as `<pre class="codeblock"><code class="language-c">`, `![alt](src){: .cls }`, sibling `NN-slug.md` links → `#ch-NN`, external URLs as text |
| the builder's seven check rules (today) | hrefs into the page (`href-off-page`), anchors resolve (`dead-anchor`), every `src` a data URI that decodes (`src-not-inline`, `data-uri-bad`), no `http(s)` in `href`/`src` (`external-url`), `banned-tokens.txt` against the page's visible text (`banned-token`, `banned-rule`), no list inside `<p>` (`collapsed-list`), palette placeholders filled and no directive left (`palette-empty`, `directive-unexpanded`) |
| **the guide as it stands** (`18f3532`) | 17 markdown files, **2 556** lines; **14 fenced blocks, all ` ```c `**; **no drawn figure**; `guide.json` 197 lines; `banned-tokens.txt` 22 rules; page **2 613 772 B**, sha256 `48169b710b6cc57ff450db37e0d7b7fd0ab603d8491bfe93834e66c20884b12c`; hrefs 0 `.md` / 125 in-page anchors; `img/` 65 files, `audio/` 35; `check-citations` 17 / 219 / 0 / 332 / **0 unresolved**; `guide check` clean (per #564's brief: hrefs 126, anchors 125, external 0, ids 118, srcs 61, dataUris 62, bannedTokens 0) |
| **the precedent — `book/tools/draw-blocks.py`** | a diagram is never hand-made: ` ```blocks ` (`id \| title \| detail`), ` ```edges ` (`from \| to \| group \| wires \| label`), an optional ` ```layout ` fence (a bare word or a one-cell table: `groups`, `mapping`, `chips`, `sequence`) and an optional ` ```figure ` fence (title, `ruler`); the nth `blocks` fence pairs with the nth `edges` fence; **layout is presentation, not a claim**: the grid cells live in the tool's `GEOMETRY`, and **a block with no cell is an error, not a guess**; output beside the chapter in `figures/` plus a provenance entry in `figures/MANIFEST.json` (`drawn_by`, `note`, `evidence`, counts, groups) |
| the precedent — the **address-space** layout (same tool) | a ` ```bands ` table (`start \| end \| what \| kind \| note`) + optional ` ```figure ` (`title`, `ruler`): the 24-bit space **to scale** (2.4's figure); a chapter without scale carries the table only |
| the precedent — `book/tools/draw-timing.py` | ` ```grid ` (`clocks \| step_ns \| window \| slot`) and ` ```signals ` (`row \| lane \| from \| to \| level \| pitch \| count`) + optional ` ```figure `; **audited, and fatal**: an edge off the grid's phase or outside the line, a segment before it starts, a level not 0/1, two lanes on one row, overlapping segments, a repeat past the line, a lane band touching its neighbour, a label overlapping — any one stops the tool and writes no figure ("a picture nobody audited is worse than no picture") |
| the precedent — the checks and the fixtures | `scripts/check-book-sources.py` checks that a figure's provenance entry and its file agree **in both directions** (`figures:` problems); `book/tools/tests/timing/` holds three fixture chapters that **must fail** (`good-line`, `off-grid`, `two-lanes-one-row`); `book/` today carries **7** `blocks`/`edges` pairs, **6** `layout`, **2** `bands`, **7** `grid`/`signals`, **10** `figure` fences, **16** drawn SVG + **9** PNG figures |
| the tree's rules the kit inherits | stdlib/own code only (no third-party dependency; **no browser on the host** — SVG is assembled as text); every figure read back from its render before it ships; `the-st-software` is swept by an hourly `SNAPSHOT` `git add -A`; **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`) |

### The demand — the sixteen figures the four chapter briefs ask for

The kit's layouts are sized by what the chapters will declare. All four briefs are on `main`
(`the-st-572-chapters-4-5-15.md`, `…573…6-7.md`, `…574…8-9.md`, `…575…10-12.md`); their §2 figure
tables are the demand:

| brief | figure | kind it is | family the ticket names |
|---|---|---|---|
| #572 | 4·1 the machine as this book needs it | block map (blocks + wires) | block diagram |
| #572 | 4·2 the game in memory while it runs | address layout to scale (6 spans) | address/memory layout |
| #572 | 4·3 the boot chain | chain of stages | chain |
| #572 | 5·1 the body image's layout | address layout to scale (image regions) | address/memory layout |
| #573 | 6·1 the screen flow | **state diagram with cycles** (13 states, ~16 edges) | block diagram (edges) |
| #573 | 7·1 a pixel, a plane, a colour | bit/byte layout (8 bytes → 16 pixels → 4 bits → palette) | layout (bits) |
| #573 | 7·2 map byte → macro tile → tile → screen | chain of stages | chain |
| #573 | 7·3 a frame, a flip, a fade | timing graph on a frame grid (2 lanes) | timing graph |
| #574 | 8·1 the records of a level | typed records (LevelDef 20 B, SubScreen 14 B, Exit 10 B, SpawnRecord 6 B) | address/memory layout (records) |
| #574 | 8·2 the exit test | flow diagram with a per-entry loop | block diagram (edges) |
| #574 | 8·3 the collision test | decision diagram over the mask bits | block diagram (edges) |
| #574 | 9·1 the entity record | typed record, 76 B, the offsets + the 13-slot array | address/memory layout (record) |
| #574 | 9·2 one entity, one frame, and a motion script | timeline (a 326-frame axis) | timing graph |
| #575 | 10·1 Rick's states | **state diagram with cycles** (11 states, ~16 edges) | block diagram (edges) |
| #575 | 11·1 the bonus countdown | timing graph (200 steps of 25 frames, 5 000 frames) | timing graph |
| #575 | 12·1 the input path | block diagram / flow (IKBD → ACIA → MFP → handler → 7 readers) | block diagram |

Read that table as the kit's sizing: three families as the ticket names them, and **two shapes
the book's precedent does not yet have** — a block layout that can draw a **cycle** (the book's
`sequence` cannot) and a **record layout** (fields with offsets and sizes drawn to scale, where
the book's `bands` draws arbitrary spans over a numeric axis). 7·1 is either a bit-level layout or
a declared table; the kit decides and the chapter brief defers to it.

## 2. The asks, in order

### A1 — the fence vocabulary, written down in the builder's README

One page in `src/TheST.Emulator/Analysis/Guide/README.md` (or a `figures.md` beside it, linked),
because four chapter tickets will read it and must not guess: the **fence names** (the ticket's
fenced blocks, not the `::name{}` directive namespace — that is #565's and stays stable), each
one's columns, what it renders, how a caption is written (the chapter's own voice: a line under
the fence, banned-tokens.txt governs it), and what fails. Mirror the book's words where they
already exist (`blocks`, `edges`, `layout`, `bands`, `grid`, `signals`, `figure`) so an author who
knows `book/tools/` needs no second vocabulary; say where the guide's names differ and why.

### A2 — the layouts (the kit itself)

Data lives in the chapter, layout in the tool; a figure is read back from its render before it
ships. Inside `Analysis/Guide/`, one file per family or a `Figures/` folder beside them, in the
builder's own markdown pass: a figure fence is found in the chapter text, its rows are parsed,
the SVG is assembled as text, and it is emitted in place as inline `<svg>` (no file in `img/`, no
data URI).

1. **Block diagram** — `blocks` + `edges` + `layout`: a map of blocks with grouped wires (4·1,
   12·1), a **flow/decision diagram with back-edges** (8·2, 8·3), and a **state diagram** (6·1,
   10·1). The book's `GEOMETRY` (cells per layout) is the precedent, but the chapter figures are
   arbitrary graphs the kit has never seen — the layout must be generic enough (a computed grid,
   or columns/rows given in the `layout` fence) and still obey **a block with no cell is an error,
   not a guess**. Edge labels and group colours as the book's (`group` → colour + legend).
2. **Chain** — a one-column sequence of stages, top to bottom (4·3, 7·2); may be the block layout
   with a `sequence` layout, as the book does.
3. **Address / memory layout** — two shapes: **spans to scale** over a numeric axis (4·2, 5·1:
   start, end, label, kind, note — the book's `bands`) and **records** (8·1, 9·1: name, offset,
   size, note, one bar or column per record; drawn to scale or as a declared field table with a
   ruler — say which). This is what "the schema" means for #574.
4. **Timing graph** on a row/column grid (7·3, 11·1; 9·2's timeline is a one-lane case): an axis
   in frames or seconds, lanes with segments (from, to, level, label), optional repeat; the
   book's audits carried over (an edge off the grid, an overlap, two lanes on one row, a label
   over a label — fatal).
5. **Bit plate** (7·1) — decide: the address-layout applied to a byte/word (bits as cells) or a
   declared cell table; the brief defers to the kit.

Geometry, colour and typography: the page's own CSS (`guide check` does not touch styling; the
figure's inline SVG may carry its own `<style>` or classes, but the page must stay one file).
`figure` fence convention for the title and ruler as the book's; keep the kit's output
deterministic (two builds byte-identical).

### A3 — the checks (fatal, and proven red)

The ticket's witness: **a figure whose data is missing or malformed fails the build; the SVG is
embedded with no external reference.** So:

- `guide build` exits non-zero and names the chapter and the line on: an unknown fence layout or
  fence kind, a missing or malformed row (a column missing, a number not a number, an address
  not hex), an edge or signal naming a block/lane that does not exist, a span with end < start, a
  block with no cell, an edge off the timing grid, an overlap, a repeat past the line.
- `guide check` gains the SVG rule: an inline `<svg>` carrying an external reference (`href`,
  `xlink:href`, `url(http…)`, `<image>`, a webfont) fails (`svg-external` or the family's own
  name); a page with a figure fence left unrendered fails as an unexpanded fence.
- the **banned-token rule already reads the page's visible text** — an SVG's `<text>` is visible
  text: the kit's labels are subject to `banned-tokens.txt` (do not edit it; a label that trips it
  is reworded by the chapter, not exempted by the kit).
- **literal fixtures, red and green**, in the tree: a fixture guide (or fixture chapters under
  `tools/validation-harness` beside `check-guide`'s) with **one figure of each kind** built and
  **read back from the render** (quote the reading), plus one tiny fixture per failure class, each
  failing for its own reason. The tree's own row (`check-guide`, or a new `check-guide-figures`)
  counts them; `scripts/guide-check.sh` on the real guide stays the guide's own gate.

### A4 — what does not move, and the landing

- **No chapter edits**: the real guide has no figure fence today, so `guide build` on it must
  still produce the same page (2 613 772 B, sha256 `48169b71…`) — or, if the kit changes a byte of
  the rendering, say what and why in the record. #572–#575 add the fences.
- `src/TheST.Machine` unmoved; `the-st-software` untouched (or only the page if the build
  changed it).
- The record: `docs/handoffs/the-st-571-after-figure-kit.md` and this brief rewritten as the
  closing state (which layouts exist, their fence names, what the chapter tickets then write),
  in a `the-st` worktree off `origin/main`, pushed `HEAD:main`; PR merged as `Merge #571: …`;
  ticket closed with the table; one comment on #572–#575 each naming the fence vocabulary now in
  the builder's README (they are the consumers).

## 3. The bar to reproduce

- On `68b71671` / `18f3532`: no `guide` verb on `the-st` `main` (verb list ends `…, rename or
  retype`); the guide 17 files / 2 556 lines; 14 fenced blocks all ` ```c `; no drawn figure;
  `guide.json` 197 lines; page 2 613 772 B, sha256 `48169b71…`, 0 `.md` hrefs; `img/` 65,
  `audio/` 35; `check-citations` 17 / 219 / 0 / 332 / 0 unresolved; `banned-tokens.txt` 22 rules,
  0 hits; the book's precedent 7 `blocks`/`edges` pairs, 6 `layout`, 2 `bands`, 7 `grid`/`signals`,
  10 `figure`, 16 SVG + 9 PNG.
- After: `guide check` **0 failures** on the real guide; the fixture guide builds with one
  figure of each kind, each **read back from its render**; every failure fixture red for its own
  reason; the harness rows counted from the check's own printed count after the last edit
  (`check-guide` 33 + the kit's); `src/TheST.Machine` unmoved; the page's byte count and sha
  quoted once from a build on the final tree; `the-st-software` diff empty (or the page's one
  line said).

## 4. Traps

1. **Do not start before `Merge #565` is on `main`.** The builder is a sibling's live worktree
   (`565-guide-builder`, at `cd762a2a`: seven files + README + `scripts/guide-check.sh` +
   `check-guide`); every file the kit touches is #565's. `$CLI 2>&1 | grep -c guide` decides.
2. **No third-party dependency and no browser.** The SVG is assembled as text (the book does);
   `node` exists, `playwright`/chromium do not; `python3` is the Hermes venv only for
   `markdown`, which is not the builder's way.
3. **Nothing external in the SVG** — no `<image href>`, no webfont, no `url(http…)`: the page must
   stay one self-contained file with zero external requests. The check must fail on one that is.
4. **Figure labels are visible text.** `guide check`'s banned-token rule reads the page's text;
   `banned-tokens.txt` is 22 patterns and is not the kit's to edit. A label that trips it is a
   chapter's reword.
5. **Do not edit the chapters.** #572–#575 are the chapter tickets and they wait on this one; a
   literal fixture guide in the tree is the witness, not a chapter edit.
6. **The `::name{k=v …}` directive namespace is #565's** and stable — figures are fenced blocks
   (the ticket says so); do not add a directive form and do not change the directive rules.
7. **Layout is presentation, not a claim** (the book's rule): a block with no cell is an error,
   not a guess; a figure's rows are the chapter's numbers, not the tool's invention.
8. **Keep the file layout the builder has**: `Analysis/Guide/Guide*.cs`, the verb list and the
   exit rules in `Analysis/Cli.cs`, a new subcommand in `GuideBuildCli.cs`'s `GuideVerb`
   switch; `src/TheST.Emulator/TheST.Emulator.csproj` already includes the folder.
9. **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`; `dotnet build-server
   shutdown` then re-run).
10. **`src/TheST.Machine` unmoved**; the machine gates are not run (tooling only).
11. **`the-st-software` is swept by an hourly `SNAPSHOT` `git add -A`** — never edit the shared
    clone; the guide worktree is where you read, and this ticket should not even need it beyond
    the readings and the rebuild check.
12. **Sibling sessions**: #564 waits on #565, #566–#568 wait on #566/#574/#571, #572–#575 wait on
    this ticket. Do not touch their chapters, their branches or their worktrees.

## 5. Reading list

- Ticket **#571**; map **#549** (Notes: ruling 8, "One writer per chapter", the working rules);
  **#565**'s brief and its README (`src/TheST.Emulator/Analysis/Guide/README.md`);
  the four chapter briefs' §2 figure tables (`docs/handoffs/the-st-572…575-*.md`); **#564**'s
  brief for how a `guide` verb joins the family.
- `book/tools/draw-blocks.py` (blocks/edges/layout, `GEOMETRY`, `bands`, `figure`, MANIFEST
  provenance), `book/tools/draw-timing.py` (grid/signals, the audits that are fatal),
  `book/tools/tests/timing/`, `scripts/check-book-sources.py` (`figures:`), and the two example
  chapters `book/part-2/2.1-the-machine-as-components.md`, `book/part-2/2.4-memory-map.md`,
  `book/part-3/3.2-video-timing.md`.
- `src/TheST.Emulator/Analysis/Guide/{GuideBuildCli,GuideBuilder,GuideCheck,GuideMarkdown,GuideTemplate}.cs`
  and `Analysis/Cli.cs` once #565 lands.
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the second pass's rule on
  figures ("Every chapter carries its own pictures", "The builders are tooling in the tree"),
  the pitfalls, the checklist.
- `revivals/rick-dangerous/guide/guide.json`, `banned-tokens.txt`, `README.md`, and the page
  `rick-dangerous-guide.html` as #565 built it.
