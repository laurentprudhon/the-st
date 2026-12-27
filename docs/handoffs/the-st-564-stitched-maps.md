# #564 — stitched level maps: the closing state (executed and landed)

> **Executed and closed 2026-12-27** — PR #648, merged as `d6b6c663` (parents `aab4fbb3` + branch
> `88fdbb14`; host `7aecd6e9d21c`). Branch cut at `341da4e6`; slices `9f82546f` (code), `4115c2b7`
> (`check-guide` 34 → 52 `  ok  `), `1047cffc` (docs), `88fdbb14` (`Merge origin/main` — #571's
> figure kit). Ticket **#564** (map #549, **C2**) closed on that landing. Record:
> `docs/handoffs/the-st-564-after-stitched-maps.md`. The numbers below were re-taken on the
> landed tip `d6b6c663` (and the-st-software `main` `4496b6d`); the gate stamp is
> `runs/20261227T145008Z` on the graded commit `1047cffc` (PASS, guide step 52 assertions, G8
> 10.85 ms of the 11.50 budget). The guide is `the-st-software` `4496b6d`: the twelve files under
> `revivals/rick-dangerous/guide/maps/` only; the page is still 2 613 772 B, sha256
> `48169b71…b12c`, `guide check` clean, `guide build` reproduces it byte for byte.

## Next ticket

The four chapter rewrites **#572** (chapters 4–5 and 15), **#573** (6–7), **#574** (8–9) and
**#575** (10–12) — briefs on `main`, in `the-st-software`, unblocked by #571's figure kit
(`c88518d4`). **#574 names the stitched maps in chapter 8** ("The maps") and rebuilds the page;
**#566** (C4, the interactive maps) follows #574 and consumes `level_<N>.json` / `.svg`; **#567**
(C5, the overlays) follows #566; **#568** waits on #573/#574/#575; #562 and #570 after the
chapters.

## What the tree hands you (re-taken on `d6b6c663` / `the-st-software` `4496b6d`)

| mechanism | reading |
|---|---|
| the verb | `analysis-cli guide maps <levels.json> --images <dir> --out <dir>` — `Analysis/Guide/LevelMaps.cs` (the parse, the BFS placement, the markers, the connectors, the three files, the refusals), `Analysis/Guide/RgbImage.cs` (the 8-bit truecolour PNG reader/writer: colour type 2, filters 0–4 on read, every chunk's CRC, filter 0 on write, zlib via `System.IO.Compression`), `Analysis/Guide/GuideBuildCli.cs` (`GuideMapsVerb`, the `maps` case of `GuideVerb`, the usage string). Usage/README in `Analysis/Guide/README.md` § "`guide maps` — the stitched level maps (#564)"; the verb row and the `check-guide` row in `design/analysis-toolchain.md` |
| generic | no game name, address, count, level index or palette hex in the code; the layout `schema` is derived from the scene's own (`the-st/<game>/levels/<v>` → `the-st/<game>/level-layout/<v>`); colours `#FF00FF` outline, `#00FFFF` marker glyph, `#FFFF00` SVG connectors (none of the 16 the maps use) |
| the placement | BFS from `first_screen`: A→B on `side` at row `x` with `entry_x` implies `x(B) = x(A) ± 256` and `y(B) = y(A) + (x − entry_x) × 8`; a back or self edge that implies another position is a conflict and becomes a connector (never moves a screen); canvas normalised so min x = min y = 0 |
| the real run | 4 levels, 12 files in `revivals/rick-dangerous/guide/maps/`: canvases **2304 × 2848, 2816 × 2208, 4608 × 2176, 2304 × 1024**; screens 9 / 11 / 18 / 9; markers 34 / 42 / 94 / 34 (exit **106**, entry **98**); connectors **0 / 0 / 10 / 0** (the castle's ten: 3 self — screens 27 left, 27 right, 29 right — and 7 back); two runs byte-identical |
| the layout JSON | `schema` `the-st/rick-dangerous/level-layout/1`; `source` `{levels sha256, level, first_screen, screens}`; `bounds` `{width, height}`; `screens[]` `{index, x, y, width, height, tileset}`; `markers[]` `{screen, kind, side, row, x, y, next, entry_x}` — an **entry** marker's `next` is the source screen, its `row` is `entry_x`, its `x` is the target's opposite edge column (`x` left, `x + 255` right); `connectors[]` `{from_screen, side, row, to_screen, entry_x, kind: "back"|"self", label}` with `label` `"<side>, <row> → <to>"` |
| the PNG / the SVG | PNG: the pasted screen images, 1-px outlines, 7 × 7 glyphs anchored inward and clamped inside the screen, no text; SVG: the PNG as `data:image/png;base64,…` in an `<image>`, `<text>` `level N` (top-left) and `screen N` (each rect's corner), connector lines and labels at the midpoint; the SVG namespace is its only `http`, no host path |
| the refusals | a missing levels file, `--images` or `--out` directory; a scene missing `schema`/`screens`/`exits`/`level_defs`; a missing, unreadable, non-RGB or wrong-size screen image; an exit whose `next` is outside the level; a screen that does not place; an unknown option — each `ok:false`, exit 1, and **no file written** (every level composes before the first byte lands) |
| the witness rows | `check-guide` **52** `  ok  `, 0 FAIL (34 before; sections 7–10: the two-level fixture scene, five 256 × 32 RGB images, layout / PNG pixels / SVG / determinism / refusals); `check-guide-figures` **30** (#571); `check-assets` **113**; `scripts/validate.sh` PASS on `1047cffc`, `runs/20261227T145008Z` (guide step 52 assertions); `scripts/check-layers.sh` PASS |

## 2. Residue (not #564's)

- **#574** (D6, chapters 8–9) — names the twelve files (`guide/maps/level_<N>.{png,svg,json}`) in
  chapter 8 and rebuilds the page; the maps sit un-named today, which is why `guide check` stays
  clean and the page byte-identical.
- **#566** (C4, the interactive maps) — the viewer and the hook that opens the SVG at 1:1; it
  consumes the layout JSON's `screens[]`, `markers[]`, `connectors[]` and `bounds`; waits on #574.
- **#567** (C5, the overlays) — enemies/items and collision masks drawn from the same JSON's
  coordinates; waits on #566 and #574.
- **#568** (C6, the GIFs) — waits on #573/#574/#575.
- **#572**, **#573**, **#575** — the other chapter rewrites; their figures are #571's fences.

## Reading list

- Ticket **#564** (closed), record `the-st-564-after-stitched-maps.md`; **#566**, **#567**, **#568**,
  **#574**.
- `src/TheST.Emulator/Analysis/Guide/README.md` § "`guide maps` — the stitched level maps (#564)";
  `Analysis/Guide/LevelMaps.cs`, `Analysis/Guide/RgbImage.cs`; `tools/validation-harness/CheckGuide.cs`
  § 7–10; `revivals/rick-dangerous/guide/maps/level_0..3.{png,svg,json}` (the-st-software `4496b6d`).
