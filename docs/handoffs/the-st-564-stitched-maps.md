# #564 — stitched level maps: alignment, boundaries, labels, entry and exit markers

> **Brief written 2026-12-27 on the-st `origin/main` `624090da` and the-st-software `origin/main`
> `0f103ae`** (host `7aecd6e9d21c`), from readings taken on those tips; the numbers below are that
> run's. Ticket **#564** (map #549, **C2**), open, unassigned — one sitting: a `guide maps` verb in
> `the-st`'s analysis-cli and the twelve rendered files in `the-st-software`. Blocked by **C1**
> (#563), which landed (`the-st-software` `463743b` + `c2f3b8c`; `tools/levels.json` sha256
> `6e65d07a…7047`). It unblocks **C4** (#566, the interactive maps), **C5** (#567, the overlays)
> and **C6** (#568, the GIFs) — which also wait on **C3** (#565), **D1** (#569, landed
> `d8bcdbf`), **D6** (#574, chapters 8–9, brief on `main`) and **D3** (#571, the figure kit).
>
> **#565 (C3, the guide builder) landed while this brief was written** — `Merge #565` on `main`
> (slices `23293913` (the builder and the check), `cd762a2a` (`guide check <page.html>` reads the
> banned list beside it), `0f26d934` (the merge with `origin/main`); `Analysis/Guide/
> {GuideBuildCli,GuideBuilder,GuideCheck,GuideManifest,GuideMarkdown,GuideTemplate}.cs`, its
> `README.md`, `scripts/guide-check.sh`, `check-guide` **34** ok, gate PASS `runs/20261227T132717Z`);
> `the-st-software` `0f103ae` carries the rebuilt page and `guide/guide.json`. The record is
> `the-st-565-after-guide-builder.md`. **The new verb joins #565's family, and every file it extends
> is #565's**; cut this ticket's branch at once (§0 step 0 — a `Merge #565` must be among `git log
> origin/main`'s first lines). The #564 sitting does not rebuild the page and edits no chapter —
> #566 names the maps in chapters 3 and 8 (chapter 8 is #574's, blocked by #571).
>
> **What the C1 JSON does not carry — read this before designing.** `levels.json` has no map
> bytes, no macro-tile table, no tile pixels and no placement. The pixels are the book's own 47
> per-screen maps, `guide/img/map_00..46.png`, every one of them measured **256 × `height_px`**,
> 8-bit RGB (`IHDR` colour type 2, no `PLTE`, no `tEXt`) — so the renderer stitches those images,
> it does not re-render terrain. The placement is this ticket's arithmetic on `exits[]` (the rule
> below; the conflicts come out **0/0/10/0**). The ticket's "levels 1, 2 and 4" are the book's
> one-based numbers: `level_defs[].level` **0, 1, 3** are the conflict-free levels and **2** is the
> castle.

## Next ticket

**#564** — the stitched maps. Takeable the moment `Merge #565` lands (a sibling session is
executing #565: its brief is `the-st-565-guide-builder.md`, its worktree is live — do not start a
second one). #564 and #565 share seven files; **they do not run in parallel** (§4 trap 9). After
#564: #566 waits on #574 (chapter 8, blocked by #571); #567 on #566; #568 on #573/#574/#575.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-564; mkdir -p "$TMPDIR"
# 0 — C3 (#565) must be on main first: its guide verb family is the base of this branch
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st log --oneline -4 origin/main       # a "Merge #565" must be among these lines
git -C /opt/data/the-st worktree add -b 564-stitched-maps /opt/data/the-st-wt/564-stitched-maps origin/main
cd /opt/data/the-st-wt/564-stitched-maps
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo   # TheST.sln hides its errors
dotnet build TheST.sln -c Release -v q -nologo
H=$PWD/tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-guide | grep -cE '^  ok  '                          # 34 ok, 0 FAIL (33 on 23293913, +1 in cd762a2a)
$H check-assets | grep -cE '^  ok  '                         # 113 ok, 0 FAIL
# the guide and the scene JSON the verb reads: a worktree of the-st-software (never the shared clone)
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 564-stitched-maps \
    /opt/data/the-st-wt/564-stitched-maps-software origin/main
R=/opt/data/the-st-wt/564-stitched-maps-software/revivals/rick-dangerous
sha256sum $R/tools/levels.json                               # 6e65d07ad9e2f51506cb3a1945a1cd7e5f262caa7261c16f14add7eccbd17047
python3 $R/tools/extract_scenes.py --check                  # byte-identical to a fresh extraction
ls $R/guide/img/map_*.png | wc -l                           # 51 (47 maps + 4 map_spot_*)
ls $R/guide/img | wc -l                                     # 65
$CLI guide check $R/guide | head -c 120; echo               # {"ok":true,"verb":"guide","command":"check",… "clean":true …; exit 0
```

Expected on the-st-software `0f103ae` (measured 2026-12-27): `levels.json` 236 153 B, sha
`6e65d07a…7047`; `extract_scenes.py --check` byte-identical; 51 `map_*.png`, 65 files in `img/`;
`guide check` exit 0 on `0f103ae`'s page (2 613 772 B, sha `48169b71…b12c`; its payload: hrefs
126, anchors 125, external 0, ids 118, srcs 61, dataUris 62, palettes 2, paletteCells 32,
bannedRules 22, bannedTokens 0, `clean: true`; `guide.json` present).

**What this brief could not run:** the-st's build and `check-guide`/`check-assets` lines — a
sibling's `validate.sh` gate (its G8 frame-time row) was running on this host throughout, and a
build beside it reds its G8. Re-take those three lines yourself at the start of the sitting, on
the merged `main`; the 34 / 113 above are #565's and #561's own recorded counts.

**`TMPDIR` must exist before the first `dotnet` call** — without it MSBuild dies with
`MSB4014`/`MSB4223` and the failure outlives the directory: `dotnet build-server shutdown`.

## 1. What the tree hands you (taken on the-st-software `0f103ae`, the-st `624090da`)

| fact | value |
|---|---|
| the scene JSON (C1) | `revivals/rick-dangerous/tools/levels.json` — 236 153 B, 11 860 lines, sha256 `6e65d07ad9e2f51506cb3a1945a1cd7e5f262caa7261c16f14add7eccbd17047`, schema `the-st/rick-dangerous/levels/1`: `screens[47]` (`index`, `map`, `map_offset`, `rows`, `height_px`, `tileset` A/B, `tileset_selector`, `exits`, `spawns`), `exits[106]` (`screen`, `side` `"left"`/`"right"`, `x` in 8-px rows, `y_px`, `next` screen index or `"end"`, `entry_x`), `spawns[476]`, `collision`, `animations[49]`, `level_defs[5]`, `palettes`; its shape is documented in `tools/extract_scenes.py`'s docstring and `docs/handoffs/the-st-563-after-level-scenes.md` |
| the pixels | `guide/img/map_00..46.png` — **47** per-screen maps, each measured **256 × `height_px`** (the JSON's `rows × 32`), 8-bit RGB (IHDR colour type 2, no `PLTE`, no `tEXt`, chunks IHDR/IDAT/IEND only; `map_00.png` is 256 × 480, 13 905 B); `map_spot_00/09/20/38.png` are four other figures — not screens; `guide/img/` holds 65 files |
| the levels | `level_defs[]`: level 0 `first_screen` 0, `screens` 9; level 1 → 9, 11; level 2 → 20, 18; level 3 → 38, 9; level 4 (the epilogue) → `first_screen` 0, `screens: null` — not a rendered level. Per-level screens 9/11/18/9 |
| the stitch rule | an edge A→B on `side` at row `x` with `entry_x` places B at `x(B) = x(A) ± 256` px (right/left) and `y(B) = y(A) + (x_A − entry_x_A) × 8` px (`check_level_exit` 0x3B60C: the destination opens at scroll `entry_x`, in 8-px rows). The JSON does **not** carry a placement: compute it |
| the conflicts | spanning-tree BFS placement from `first_screen`: **0 / 0 / 10 / 0** conflicts (levels 0/1/2/3); the castle's ten are screen 21 left row 32 → 22 (entry_x 24); 22 right row 24 → 21 (32); 25 right row 24 → 24 (32); 26 right row 80 → 25 (32); 27 right row 24 → 27 (24); 27 left row 24 → 27 (24); 28 left row 24 → 26 (24); 28 right row 80 → 25 (32); 29 right row 24 → 29 (24); 30 right row 24 → 23 (24). Self-edges at screens **27 (left and right) and 29 (right)**. The owner's ruling: spanning-tree placement with **labelled connectors** for the back and self edges |
| the rendered canvases (from the rule) | level 0 `2304 × 2848` (9 columns, 0 connectors); level 1 `2816 × 2208` (y runs −960..1248, 0 connectors); level 2 `4608 × 2176` (10 connectors); level 3 `2304 × 1024` (y runs −512..512, 0 connectors) — normalised so min x = min y = 0; these are readings to reproduce, not constants to hard-code |
| the markers | 106 exit rows → 106 exit markers (98 with a screen target, 8 `"end"`), and 98 entry markers (one per inter-screen edge, on the target's opposite side at row `entry_x`: the destination's map row is `entry_x..entry_x+2`) |
| the guide verb family (#565, `23293913`) | `analysis-cli guide build <guide-dir> [--out <page.html>]` and `guide check <guide-dir|page.html>`; `Analysis/Guide/GuideBuildCli.cs` holds `GuideVerb(arguments)` (the `arguments[0]` switch — a new subcommand goes there) and the build/check verbs; `src/TheST.Emulator/Analysis/Cli.cs` holds the verb list in the usage string and the exit rules (`verb == "guide"` → exit 1 on `clean:false` or a failed check); `Analysis/Guide/README.md` documents the verb family, the `::name{k=v …}` directive set and the check rules; `guide check` accepts `image/svg+xml` data URIs (`true`) beside PNG/GIF/JPEG/WEBP/MP3/WAV/octet-stream (gzip or SNDH magic); the builder inlines `.png`, `.svg` (`image/svg+xml`), `.mp3`, … and refuses a missing asset the markdown names; the guide's manifest is `guide/guide.json` (197 lines) |
| the check & the gate | `tools/validation-harness/CheckGuide.cs` (`GuideChecks.Run()`, literal fixtures under the temp dir, `Check(condition, assertion, measured)`, a failure counter) is the `check-guide` row; `Program.cs` carries the `case "check-guide"`; `scripts/validate.sh` has one "guide" step (`harness Debug check-guide | tee …; grep -c '^  ok  '`, 34 at `cd762a2a`); `scripts/guide-check.sh [<guide-dir>]` runs `guide check` on the real guide (that guide is the-st-software's) |
| PNG in the tree | `src/TheST.Emulator/Analysis/Assets/Png.cs` is an **indexed** 8-bit codec for `PictureAsset` (PLTE + `the-st` tEXt + CRC-validated IDAT); `Png.Read` refuses colour type ≠ 3 and a missing palette — the guide's RGB maps do not parse with it. An RGB reader/writer (8-bit truecolour, filter 0, zlib via `System.IO.Compression`, the tree's CRC-32 table) is new code for this ticket |
| the guide as it stands | `the-st-software` `0f103ae`: 17 markdown files, **2 556** lines; `guide.json` (197 lines); the page **2 613 772 B**, sha256 `48169b710b6cc57ff450db37e0d7b7fd0ab603d8491bfe93834e66c20884b12c`, `guide check` clean (hrefs 126, anchors 125, external 0, ids 118, srcs 61, dataUris 62, palettes 2, paletteCells 32, bannedRules 22, bannedTokens 0; 0 `.md` hrefs, 0 svg data URIs, 3 `<audio>` players); `audio/` 35 files; `guide/banned-tokens.txt` (22 rules) |
| the hot spots shared with #565 | `Cli.cs` (usage list, exit rules), `Analysis/Guide/GuideBuildCli.cs` (`GuideVerb` switch), `Analysis/Guide/README.md`, `tools/validation-harness/CheckGuide.cs` (`Run()`), `tools/validation-harness/Program.cs` (case list), `scripts/validate.sh` (guide step), `design/analysis-toolchain.md` — plus the guide directory of `the-st-software` |

## 2. The asks, in order

### A1 — the verb: `analysis-cli guide maps <levels.json> --images <dir> --out <dir>`

One new `guide` subcommand, generic: it reads only the JSON's fields and the screen images — no
Rick Dangerous address, count, level index, mission name or palette hex in the code. `--images` is
the directory of per-screen images (`map_<index>.png`, index printed at least two digits — the
`map_00..46.png` names); `--out` is the directory the twelve files are written to. It prints one
JSON envelope on stdout (`{"ok":true,"verb":"guide","command":"maps","levels":4,"files":12,
"reports":[{"level":0,"png":"level_0.png","bytes":…,"width":2304,"height":2848,"screens":9,
"markers":…,"connectors":0,"sha256":"…"},…]}`), and refuses by name (`"ok":false`, exit 1):
a missing or unreadable image, an image that is not 8-bit RGB 256 × `height_px`, an exit whose
`next` is a screen outside the level's range, a level whose screens do not all place, a missing
`screens`/`exits`/`level_defs` key, an unknown `--out`/`--images` directory.

Rendered levels are the `level_defs[]` records with `screens != null` (levels 0–3; the epilogue
record points at screen 0 and is skipped). A level's screens are `[first_screen,
first_screen + screens)`.

**Placement.** BFS from `first_screen`; an edge A→B (`next != "end"`, B inside the level) implies
`x(B) = x(A) ± 256` px (side `"right"` → +, `"left"` → −) and `y(B) = y(A) + (x_A − entry_x_A) × 8`
px. If B is already placed and the implied position differs, the edge is a **conflict** (a back
edge or a self-edge — a self-edge always conflicts: `x ± 256 ≠ x`) and becomes a connector; it
never moves a placed screen. Normalise the canvas to min x = 0, min y = 0; bounds are
`max(x + 256) × max(y + height_px)`.

### A2 — the three outputs per rendered level N (in `--out`)

- **`level_<N>.png`** — 8-bit RGB, 1:1, `bounds` in pixels: the screen images pasted at their
  rects, a **1-pixel line** along every sub-screen rectangle edge (one colour, chosen once in the
  code and named in the README — not a game constant; it must stand off both tilesets), and a
  small marker glyph (about 7 × 7 px, one distinct colour) at every **exit point** (on the exit's
  own side edge, at `x × 8` px from the top of the source screen) and every **entry point** (on
  the target screen's opposite side, at `entry_x × 8` px). No text in the PNG: the tree carries no
  glyph font for it, and text belongs to the vector layer.
- **`level_<N>.svg`** — one self-contained SVG of the same canvas: the PNG embedded as
  `data:image/png;base64,…` in an `<image>` (its `width`/`height` = bounds), over it the vector
  drawing: the **labels** as `<text>` — `level N` (the JSON's own index; the book's chapter
  headings number the same levels one-based and that belongs to #566's caption) at the canvas's
  top-left, `screen N` discreetly at each rectangle's corner — the **markers**, and the
  **connectors** (a line between the two screens or the screen's own two sides, labelled `side,
  row → target` in the connector's colour). No external reference, no absolute path.
- **`level_<N>.json`** — the layout for the interactive viewer (#566) and the overlays (#567):
  `schema` (`the-st/rick-dangerous/level-layout/1`), `source` (`levels` sha256, `level`,
  `first_screen`, `screens`), `bounds` `{width, height}`, `screens[]` `{index, x, y, width: 256,
  height, tileset}`, `markers[]` `{screen, kind: "exit"|"entry", side, row, x, y, next, entry_x}`
  (level pixels), `connectors[]` `{from_screen, side, row, to_screen, entry_x, kind:
  "back"|"self", label}` (a self-edge has `to_screen == from_screen`). Deterministic: two runs
  byte-identical, no timestamps, no host paths.

Write the verb's section into `Analysis/Guide/README.md` beside `build` and `check` (the
subcommand, the options, the three files, the colours, the layout schema) and the usage string in
`GuideBuildCli.cs` and `Cli.cs`; add the `guide maps` line to `design/analysis-toolchain.md`.

### A3 — the witness: a `check-guide` section, the real run, and the landing

1. **Extend `CheckGuide.cs`** (its own section in `GuideChecks.Run()`, literal fixtures only in a
   temp dir): a mini scene JSON (two levels: level 0 = three screens in a chain, no conflict;
   level 1 = two screens with a self-edge and one back edge) and tiny RGB PNGs written by the
   fixture (256 × 32 px, a solid colour per screen). Assert:
   - the build writes 3 files per rendered level and the envelope's counts;
   - the layout JSON: the screen rects from the rule (x grows by 256, y shifts by
     `(x − entry_x) × 8`), `markers` count = exit rows + inter-screen edges, **three marker
     positions per level recomputed from the exit table** (side edge × row, the entry marker on
     the target's opposite side × `entry_x`) equal the JSON's; level 0 `connectors: []`, level 1
     one `"self"` connector labelled;
   - the PNG: size = bounds; a pixel inside a rect is the source image's colour; a pixel on a
     rectangle edge is the line colour; the marker glyph's pixel is at the expected point;
   - the SVG: contains `data:image/png;base64,` + the PNG's base64, the `level N` and `screen N`
     text labels, the connector label, no `http`, no temp path;
   - two runs byte-identical and no host path in the envelope; the refusals (missing image,
     wrong-size image, exit to a screen outside the level, a truncated PNG) each `ok:false` exit 1;
     the epilogue record (screens null) is skipped.
   Run it after the last edit: `check-guide` **34 → N** ok; the `validate.sh` guide step's
   printed count follows (the step stays one row, pattern `^  ok  `).
2. **Render the real guide** (Release CLI, in the `the-st-software` worktree):
   `analysis-cli guide maps revivals/rick-dangerous/tools/levels.json --images
   revivals/rick-dangerous/guide/img --out revivals/rick-dangerous/guide/maps` — 4 levels, 12
   files into **`revivals/rick-dangerous/guide/maps/`** (`level_0..3` `.png`/`.svg`/`.json`; the
   guide directory owns the book's figures: `img/` stays the 65 decoded images, `audio/` the
   clips, `maps/` the stitched maps and their layout). Read back: connectors **0/0/10/0** (the
   castle's ten labelled), exit markers **106**, entry markers **98**; record the twelve files'
   sizes/sha256 and the four canvas sizes. Commit the 12 files (and nothing else) in
   `the-st-software` — **do not rebuild the page and do not edit any chapter**: the builder
   inlines only what the markdown names, and #566 names the maps (chapter 3 and chapter 8).
3. **Land**: `the-st` branch `564-stitched-maps` → PR → `Merge #564: …` with the row table (the
   `check-guide` count, `check-assets` 113, `scripts/check-layers.sh`, both builds, `src/TheST.Machine`
   untouched — Analysis tooling only, so the machine gates are not re-run and the record says
   so); the `the-st-software` commit pushed `HEAD:main`; ticket #564 closed with the table; the
   after-record `docs/handoffs/the-st-564-after-stitched-maps.md` and the brief rewritten as
   the closing state.

## 3. The bar to reproduce

- On the-st-software `0f103ae`: `levels.json` 236 153 B sha `6e65d07a…7047`; `extract_scenes.py
  --check` exit 0; 51 `map_*.png`, 65 files in `img/`; guide 17 files / 2 556 lines; page
  2 613 772 B sha `48169b71…b12c`, `guide check` clean (0 external, 0 `.md` hrefs, 62 data URIs).
- On the-st `624090da` with `Merge #565`: `check-guide` **34** ok, `check-assets` **113** ok,
  `guide check <guide-dir>` exit 0 (`clean: true`).
- After this ticket: `check-guide` **N** ok from its own run after the last edit of
  `CheckGuide.cs`; `scripts/validate.sh` guide step PASS; `scripts/check-layers.sh` PASS; Debug
  and Release build clean (harness built explicitly); `src/TheST.Machine` diff empty; the-st-software
  diff = the 12 files under `guide/maps/` only, the page unchanged at 2 613 772 B / `48169b71…b12c`.
- Machine gates not re-run (Analysis + guide data only) — say so in the record.

## 4. Traps

1. **The map PNGs are RGB, not the tree's PNG.** `guide/img/map_NN.png` are colour type 2, 8-bit,
   no `PLTE`, no `tEXt`; `Analysis/Assets/Png.cs` is an indexed `PictureAsset` codec and
   `Png.Read` refuses them (`wants an indexed 8-bit deflate PNG`). Write a small RGB reader/writer
   in `Analysis/Guide/` (zlib through `System.IO.Compression`, filter 0 on write, CRC-32 — copy
   the table's shape from `Png.cs`), and have `check-guide` grade both sides with it.
2. **No pixels and no placement in the JSON.** Do not reopen #563 to add map bytes or a tile
   table: the pixels are the 47 screen images, the placement is the BFS on `exits[]`. The
   `0/0/10/0` conflicts and the per-level screen counts are cross-checks of the rule, not
   inputs.
3. **One-based prose, zero-based JSON.** The ticket's "levels 1, 2 and 4" are the book's
   headings: `level_defs[].level` 0, 1, 3 have 0 conflicts, level 2 (castle) has 10; level 4 is
   the epilogue (`screens: null`, `first_screen` 0) and is not rendered.
4. **A self-edge is a conflict, not a placement.** Screen 27's left and right self-edges and
   29's right self-edge imply `x(A) ± 256 ≠ x(A)`: the BFS must not revisit a placed screen and
   must record the edge as a `"self"` connector. Back edges (an already-placed screen at a
   different position) are `"back"` connectors.
5. **Normalise the canvas.** Levels 1 and 3 place screens at negative y (−960 px and −512 px
   before normalisation): shift so min x = min y = 0 before writing labels, markers and the
   layout JSON.
6. **`exit.x` is in 8-px rows**, `y_px = x × 8`, and `entry_x` is in the same rows: the row shift
   is `(x − entry_x) × 8` px. A marker's y is the screen's `y + row × 8`; an exit marker's x is
   the screen's own left or right edge, an entry marker's x the target's opposite edge.
7. **Text belongs to the SVG.** No glyph font exists for a PNG in the tree (and the game's own
   font is the machine's, not the guide's): the PNG carries terrain + 1-px lines + marker glyphs;
   the SVG carries the `<text>` labels and connector labels over the embedded PNG; the layout
   JSON carries every number. #566 opens the SVG at 1:1, so the labels are vector there.
8. **The builder inlines only what a chapter names.** Committing `guide/maps/` changes no page:
   do not run `guide build`, do not edit `guide.json`, the chapters or the HTML — #566 wires the
   files into chapters 3 and 8 (chapter 8 is #574's). Leave `guide check` exit 0 after the
   commit (the new files sit un-named and are left alone).
9. **#564 and #565 do not run in parallel.** They share `Cli.cs` (usage/exit rules),
   `Analysis/Guide/GuideBuildCli.cs` (`GuideVerb` switch), `Analysis/Guide/README.md`,
   `CheckGuide.cs` (`Run()`), `validation-harness/Program.cs` (case list), `scripts/validate.sh`
   (the guide step), `design/analysis-toolchain.md`, and the-st-software's guide directory — and
   the `guide maps` verb is a third subcommand of the family #565 lands. Cut the branch after
   `Merge #565` is on `main`; #565's branch is done and merged — do not start it again.
10. **The-st-software is swept by the hourly SNAPSHOT** (`git add -A` in the shared clone): commit
    in `/opt/data/the-st-wt/564-stitched-maps-software`, fetch, rebase onto `origin/main` if a
    SNAPSHOT landed, push `HEAD:main`.
11. **`TMPDIR` before any `dotnet` call**; build the harness project explicitly (`dotnet build
    TheST.sln` hides its `error CS` and the checks then run the previous binary).
12. **No gate beside a sibling's gate:** if another session's `validate.sh` is running (it is,
    for #565, at the time of writing), do not build or boot — a build beside G8 reds it.

## 5. Reading list

- Ticket **#564**; map **#549** (the `C2` row and the dependency table); **#566**, **#567**,
  **#568** (what the layout JSON must feed).
- `docs/handoffs/the-st-563-after-level-scenes.md` and `the-st-563-level-scenes.md` — the JSON's
  shape, the stitch rule, the ten castle conflicts, the marker arithmetic.
- `revivals/rick-dangerous/tools/levels.json` + `tools/extract_scenes.py` (the docstring is the
  schema); `revivals/rick-dangerous/guide/img/map_00.png` (the screen image format);
  `guide/08-the-levels.md` ("The maps", "The camera", "Exits"), `guide/03-walkthrough.md`.
- `src/TheST.Emulator/Analysis/Guide/README.md`, `GuideBuildCli.cs`, `GuideBuilder.cs`,
  `GuideCheck.cs` (#565's verb family and check rules); `Analysis/Assets/Png.cs` (the indexed
  codec and its CRC/zlib pattern); `tools/validation-harness/CheckGuide.cs`; `scripts/guide-check.sh`;
  `scripts/validate.sh` (the guide step).
