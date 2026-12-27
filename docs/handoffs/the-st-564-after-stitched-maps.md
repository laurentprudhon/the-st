# #564 — stitched level maps: the after-record

> **Executed and landed 2026-12-27** (host `7aecd6e9d21c`). Ticket **#564** (map #549, **C2**), one
> sitting, **PR #648**, merged as `d6b6c663` (parents `aab4fbb3` main + `88fdbb14` branch). Branch
> cut at `341da4e6`; slices `9f82546f` (code: `Analysis/Guide/RgbImage.cs`, `Analysis/Guide/
> LevelMaps.cs`, `Analysis/Guide/GuideBuildCli.cs`, `Analysis/Cli.cs` comment), `4115c2b7`
> (witness: `tools/validation-harness/CheckGuide.cs` sections 7–10, `scripts/validate.sh`'s guide
> comment), `1047cffc` (docs: the Guide README's `guide maps` section, `design/analysis-toolchain.md`'s
> verb row and `check-guide` row), `88fdbb14` (`Merge origin/main` — #571's figure kit landed while
> the gate ran). The docs follow-up above the merge is this record and the closing brief.
> `the-st-software` **`4496b6d`** on `main`: the twelve files under
> `revivals/rick-dangerous/guide/maps/` only, rebased over the SNAPSHOT `36c9842` (the branch was
> cut at `26901c7`, a SNAPSHOT above the brief's `0f103ae`; the content the ticket names —
> `levels.json` sha `6e65d07a…7047`, the page 2 613 772 B / `48169b71…b12c` — is identical).

**Done is met.** `analysis-cli guide maps <levels.json> --images <dir> --out <dir>` is in the tree —
generic (no game name, address, count, level index or palette hex in the code), with its RGB PNG
codec — and renders the guide's four levels into twelve files in `the-st-software`; the castle's
ten conflicts come out as labelled connectors, the exit and entry markers number 106 and 98, the
canvases are the brief's four; `check-guide` grades it on literal fixtures; the-st-software's page
and chapters are untouched.

## Witnesses

| witness | before (`341da4e6` / `26901c7`) | after |
|---|---|---|
| `check-guide` (`tools/validation-harness/CheckGuide.cs`) | 34 `  ok  `, 0 FAIL | **52 `  ok  `**, 0 FAIL — 18 new rows (sections 7–10: the two-level fixture scene, five 256 × 32 RGB images, the layout, the PNG pixels, the SVG, determinism, the refusals) |
| `scripts/validate.sh` | — | **PASS** on the graded commit `1047cffc`, `runs/20261227T145008Z`: 3 152 `   ok ` rows, **0 FAIL**; guide step **52 assertions**; G8 10.85 ms of 20.03 (budget 11.50, 9.90 on the desktop), n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle) |
| `check-assets` | 113 `  ok  ` | 113 `  ok  ` (unchanged) |
| `scripts/check-layers.sh` | PASS | PASS |
| Debug build (solution + harness project explicitly) / Release build | clean | clean (0 warnings, 0 errors) |
| `guide maps` on the real scene | — | 4 levels, 12 files: canvases **2304 × 2848, 2816 × 2208, 4608 × 2176, 2304 × 1024**; screens 9 / 11 / 18 / 9; markers 34 / 42 / 94 / 34; connectors **0 / 0 / 10 / 0** (the castle's ten: 3 self, 7 back); exit markers **106**, entry markers **98**; two runs byte-identical (files and envelope) |
| `the-st-software` | page 2 613 772 B, sha256 `48169b71…b12c` | `4496b6d`: the 12 files under `guide/maps/` only; page unchanged; `guide check` clean (hrefs 126, anchors 125, external 0, ids 118, srcs 61, dataUris 62, bannedTokens 0) |
| `src/TheST.Machine` | — | empty diff (`git diff --stat 341da4e6..d6b6c663 -- src/TheST.Machine` empty) |
| on the merge `d6b6c663` (after #571 landed) | — | `check-guide` **52**, `check-guide-figures` **30** (#571's), `check-assets` **113**, `check-layers.sh` PASS, Debug + Release clean; `guide check` clean; `guide build` reproduces the page byte for byte (`48169b71…b12c`) |

### The twelve files (`the-st-software` `4496b6d`, `revivals/rick-dangerous/guide/maps/`)

| file | bytes | sha256 |
|---|---|---|
| `level_0.png` | 324 015 | `212af55900704d538621115fd7571026f3615061da7e999afc2ee933a0bfac69` |
| `level_0.svg` | 432 870 | `fde59d2185d6a5313fa8a5f30e366ee22afd0055b4267803aa6d7c9f9f15a888` |
| `level_0.json` | 7 068 | `704080e24e84ac7e7a16b04c100890c1094ee09d99246de6cdbcea3f37cf670b` |
| `level_1.png` | 299 025 | `48b629f94b6be7743febf57a3a0445cbf89a0e50498b80a9b076cb959bae4ac9` |
| `level_1.svg` | 399 667 | `29836f3662cf97d759f541087f7300d2e2b3b3cee3ced02d15ff967995afa034` |
| `level_1.json` | 8 720 | `eedce7fdfc0ee4037219a04e448937f4b67dad2bcbfac2125c5192fea7208e80` |
| `level_2.png` | 280 218 | `ac4805c7b0ba0bfe68ca0294512885cdcc8172373d52d65c65fb2cd9af4a0bef` |
| `level_2.svg` | 376 102 | `2ab7f473ea82e9a9c895697ddb921102e4b4caf5f94042f28435fe0e9d555d5d` |
| `level_2.json` | 20 050 | `e6a066aa6ee96b43f07a4eea36dcdc078f2091d029a80be8c42cef02e88bd8b9` |
| `level_3.png` | 114 849 | `0aed05bb88d97318519363c28780d3a585aa93f34b27046d40a6cb3ed8a36903` |
| `level_3.svg` | 153 983 | `b32995d46a1e6c276c8bc4d546e087df8951a3efe0d210547d3adc4e52fec541` |
| `level_3.json` | 7 099 | `460da507cccff8b782fc794ad234b92060d128901d848b50a76a93ba3b661ffd` |

## The sharpest proof: the placement is the brief's arithmetic, and the fixture's numbers are the check's own

The real run reproduces the brief's readings without a constant of them in the code: the
conflicts land on the ten edges it names (21 left 32 → 22 entry 24; 22 right 24 → 21; 25 right 24 →
24; 26 right 80 → 25; 27 right 24 → 27; 27 left 24 → 27; 28 left 24 → 26; 28 right 80 → 25; 29
right 24 → 29; 30 right 24 → 23), the markers 106 + 98, the canvases the four sizes. The witness
does not rest on the renderer's own opinion: in `check-guide` the expected rects, marker positions
and colours are literals in the test (`(256, 8)`, `(512, 24)`, `(511, 32)`, `#FF00FF`, `#00FFFF`)
and the check refuses the tree's indexed RGBA fixture (`PngBase64`) through the same RGB reader,
so a codec echoing its own writer cannot pass.

## What moved beside the ticket, and the reading of the brief

- **A refusal wrote half a set, and was fixed in `9f82546f`.** The first fixture run showed a
  missing `map_03.png` failing level 1 *after* level 0's three files had landed in `--out`. Every
  level now composes in memory and all files are written only when all levels succeed; each of
  the check's six refusals asserts the out directory is still empty.
- **The layout `schema` is derived, not literal** (`9f82546f`, documented in `1047cffc`): the
  generic verb reads the scene's own `schema` (`the-st/<game>/levels/<v>`) and writes
  `the-st/<game>/level-layout/<v>`; the real run gives the brief's exact
  `the-st/rick-dangerous/level-layout/1` and the code carries no game name. A scene schema not of
  that form is refused by name.
- **An entry marker's `next` is the source screen** — the brief's `markers[]` field list does not
  say what a destination's `next` means; it names the edge's other end, and `row` is `entry_x`
  (README § "`guide maps`").
- **Edges and glyphs**: the right-edge marker column is `x + 255` (the rect's outermost pixel
  column), the left `x`; the 7 × 7 glyph is anchored inward and clamped inside its screen, so the
  layout's `x`/`y` is the glyph's own pixel. The three colours are `#FF00FF` outline, `#00FFFF`
  marker, `#FFFF00` SVG connectors — none of the 16 the guide's maps use.
- **The SVG's only `http` is its namespace** (`xmlns="http://www.w3.org/2000/svg"`): any standalone
  SVG needs it; the check subtracts it and asserts nothing else carries `http`, plus no host path.
- **"An unknown `--out`/`--images` directory"** read as a directory that does not exist: both are
  refused by name (as is a missing levels file); the real run creates `guide/maps` first.
- **#571 landed while the gate ran** (`c88518d4`, `aab4fbb3`), and the conflict set was the shared
  guide surface: `GuideBuildCli.cs`'s usage string (the `figures` and `maps` verbs), the README
  sections, `validate.sh`'s comments, the design rows — both sides kept in `88fdbb14`, and the
  merged tree re-checked (52 / 30 / 113 / layers / builds / `guide check` / `guide build`
  byte-identical). `git diff --name-only 341da4e6 aab4fbb3 -- src/TheST.Machine src/TheST.Host
  tools/analysis-cli` is empty: the inbound range is tooling only.
- **Nothing was filed**: no defect found beyond the ticket.

## Traps that turned out to be real

1. **The maps are RGB and the tree's codec is indexed** (the brief's trap 1): `Png.Read` refuses
   colour type 2; `RgbImage.cs` is the new truecolour codec (filters 0–4 on read, every CRC,
   filter 0 on write), and the check's indexed fixture reds its `8-bit RGB` refusal.
2. **A multi-level render that writes as it goes is not atomic.** Compose every level, then write
   — and have the refusals' rows assert the out directory is empty.
3. **The sibling collision was not the one the brief predicted.** #565 had merged before the
   sitting; the inbound range that collided was #571's figure kit — same files, same rows, both
   sides kept. A brief's "do not run in parallel" names the sibling it knew; fetch before the
   merge, and `git merge-tree --write-tree` is the cheap warning.
4. **The `the-st-software` base moves by SNAPSHOT**: `36c9842` landed above the branch's
   `26901c7`; rebase, then push `HEAD:main` (`4496b6d`).
5. **A sibling's gate on the box**: `#634-pointer-scale`'s `validate.sh` was running while this
   gate's G8 was taken; the row read 10.85 ms against the 11.50 budget anyway — the reading is
   quoted with the stamp and the box's state.

## The bar as it now stands, stamped

- `scripts/validate.sh` **PASS**, stamp **`runs/20261227T145008Z`** on the graded commit
  **`1047cffc`** (3 152 `   ok ` rows, 0 FAIL; guide step 52 assertions; G8 10.85 ms of 20.03,
  budget 11.50, n 1399, 68251.5 pops a frame).
- On the merge **`d6b6c663`** (the landed tip), re-taken cheap rows: `check-guide` **52**,
  `check-guide-figures` **30**, `check-assets` **113**, `check-layers.sh` PASS, Debug + Release
  build clean; compiled-source hash `git ls-tree -r d6b6c663 -- src tools tests '*.sln' |
  sha256sum` = `7587ac47d7c9546e7a366be7e963c7e5b0bc5615124ea70b0df756a9fa1d74f0`, which differs from
  the graded commit's `79449014f306643fef092322e6907b69b09b5a5d2568bcc860ad61de38d92c1c` by
  **#571's own files only** (`git diff --name-only 1047cffc d6b6c663 -- src tools tests '*.sln'`:
  the five `Guide/Figures/*.cs`, `GuideBuildCli.cs`, `GuideBuilder.cs`, `GuideCheck.cs`,
  `GuideMarkdown.cs`, `Guide/README.md`, `CheckGuideFigures.cs`, `Program.cs`). The machine gates
  were not re-run for #564 on the merge (Analysis tooling and guide data only; the gate above
  already ran them on the graded tree and passed).
- **No bless is owed**: no machine, host, analysis-cli or non-Analysis emulator file moved; the
  folds, `EXPECT_*` and `pops_per_frame` did not move.

## What remains

- **The residue, with its owners**: **#566** (C4, the interactive maps) reads
  `level_<N>.json` / `.svg`, waits on **#574**; **#567** (C5, the overlays) reads `markers[]` /
  `connectors[]`, waits on #566 and #574; **#568** (C6) waits on #573/#574/#575; **#572–#575**
  (the chapter rewrites, briefs on `main`) are unblocked by #571, and **#574 wires the twelve
  files into chapter 8**.
- **Skill**: the `guide maps` bullet went into the profile's `the-st-analysis-toolchain/SKILL.md`
  (the live copy); the repo mirror `.hermes/skills/` carries text a sibling added in the profile
  only, so it was not swept into this landing.
