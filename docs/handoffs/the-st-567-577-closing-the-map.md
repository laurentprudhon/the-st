# #567, #576, #577 — closing the map: the map overlays, the book's excerpts in v2 notation, the closing sweep

> **Brief written 2026-12-28 (06:30 UTC) on `the-st` `c3ea30b0` and `the-st-software` `7092e09`**
> (host `7aecd6e9d21c`), one file, the last three doors of map #549. The §0 block was run end to end
> in throwaway worktrees on those shas and the readings it printed are quoted in it. All three
> tickets are **open and unassigned** — they are the map's only open children besides the map
> itself, and #577 is the door that closes #549. Each body names this file.
>
> One ruling question is open (**Q1**, below): put it in the session's first message. The rest of
> A1 does not wait on it.

| ticket | the door | the state on `c3ea30b0` / `7092e09` |
|---|---|---|
| **#567** | map overlays: the enemies and items over the stitched maps, then the collision masks with one checkbox a type | unblocked. `guide/maps/level_{0..3}.{png,svg,json}` (#564) and the `::map` viewer (#566) exist; `tools/levels.json` carries the 476 spawns (`screen`, `x_px`, `y_px`, `type`, `name`, `flags`) and the two 256-byte collision-mask tables with their bit meanings; **no overlay, legend or checkbox exists**; the per-screen tile-number grid is **not** in `levels.json` — it is `level_maps.bin` + `macro_tiles.bin` in the body's raw assets |
| **#576** | the book's C excerpts in the v2 notation | unblocked, **with Q1**. 14 fenced ```` ```c ```` blocks in 8 chapters (386 lines): 10 whole functions, 4 fragments; 2 blocks (07, 09) still carry trailing `// 0xADDR listing` comments (13 lines) and 11 blocks use the old head form; `analysis-cli excerpt <project> <fn>` copies a block verbatim and finds all 10 whole-function names; the projects are on v2 with the listing comments (§5.5.11); 132 backticked offset tokens in the chapters, 98 of them in chapter 5 |
| **#577** | the closing sweep: skills, process, the next-book checklist, the README counts, the map closed | blocked by #576 and #567. 10 skills in `.hermes/skills/` of `the-st`; today 7 of 10 are byte-identical to the profile copies and 4 differ (analysis-toolchain 4 files, game-revival 3, handoffs 6, host-layer 1; 5 profile-only files); `the-st-software` carries a third copy (`project/*/skills/the-st-disk-analysis/`, 4 copies); `design/game-revival.md` and `design/analysis-toolchain.md` §5 are the docs to update |

## Rulings — Q1 (#576)

**Q1 — does the book's excerpt carry the instruction listing?** The ticket asks for excerpts
with "comments above the lines, **no address comments at the end of a line**", and its witness
says "every excerpt is verbatim from the project's `statements.c`". The ruled v2 notation says
the opposite about the listing: `design/analysis-toolchain.md:1773` (§5.5.11) — *the instruction
listing stays at the end of the statement line* (`statement;  // 0xAAAAAAA  <listing>[ ; annotation]`),
"it documents the original 68000 instruction and is the anchor the round-trip report, the censuses
and the book citations read; it does not move", and "the excerpt itself still copies the block
verbatim, comment lines above included". Both cannot be literal: a verbatim block carries the
listing comments.

**Recommendation:** keep `statements.c` and §5.5.11's rule untouched, and make the book form a
**presentation of `excerpt`**: a new flag (`excerpt <project> <fn> --book`) that copies the block
verbatim and then drops only the trailing `  // 0x…  <listing>[ ; annotation]` comment, leaving
every statement, declaration, label and comment-above-the-line byte-identical. The book's block is
then "verbatim from statements.c" in what it says and clean in what it prints; `check-citations`
keeps reading the raw `statements.c` (the citation vocabulary stays whole), gains a row for the
flag, and `design/analysis-toolchain.md` §5.5.11 gains one sentence recording the book form.
If the answer is **no** (the listing stays in the book too): #576 is prose-only — re-run `excerpt`
for the blocks anyway so heads, declarations and comment-above lines come from the tool, and the
"no address comments" clause is dropped from the ticket.

## 0. Setup — the shared verification (run it once per worktree, as it stands)

Replace `N-something` with the ticket's own branch name. #567 and #577 edit both repos; #576 edits
the guide, and `the-st` only if Q1's answer adds the `--book` flag (or the slice option, A1.1).
Never the shared `the-st-software` clone: its hourly `SNAPSHOT` runs `git add -A`.

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-N; mkdir -p "$TMPDIR"

# the-st: build, corpus links, vendor tree (fetched, not tracked; roms/ is tracked — do not copy over it)
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b N-something /opt/data/the-st-wt/N-something origin/main
cd /opt/data/the-st-wt/N-something
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-guide | grep -cE '^ *ok '            # 54 ok, 0 FAIL
$H check-guide-figures | grep -cE '^ *ok '    # 31 ok, 0 FAIL
$H check-assets | grep -cE '^ *ok '           # 120 ok, 0 FAIL
$H check-citations | grep -cE '^ *ok '        # 15 ok, 0 FAIL
$H check-sound-render | grep -cE '^ *ok '     # 24 ok, 0 FAIL
scripts/check-layers.sh                        # layers PASS — Host → Emulator → Machine, no edge up
git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum   # 2e732a2b… the content address of the sources

# the guide you edit: the-st-software worktree
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b N-something-guide \
    /opt/data/the-st-wt/N-something-guide origin/main
G=/opt/data/the-st-wt/N-something-guide/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/N-something-guide/revivals/rick-dangerous/project
$CLI guide check "$G" | head -c 430
#   {"ok":true,"verb":"guide","command":"check","file":"rick-dangerous-guide.html","bytes":10111692,
#    "sha256":"2d01080c…","hrefs":134,"anchors":133,"external":0,"ids":154,"srcs":110,"dataUris":111,
#    "palettes":2,"paletteCells":32,"directives":0,"collapsedLists":0,"bannedTokens":0,"bannedRules":22,
#    "svgs":16,"clean":true,"failures":[]}
$CLI guide build "$G" --out "$TMPDIR/page.html" | head -c 430
#   {"ok":true,…,"bytes":10111692,"sha256":"2d01080c…","files":17,"lines":3774,"chapters":18,"images":77,
#    "audioPlayers":57,"assets":111,"downloads":1,"directives":65,"figures":16,"addressSpans":145,
#    "citationSpans":1,"clean":true,"issues":[]}
sha256sum "$TMPDIR/page.html" "$G/rick-dangerous-guide.html"    # equal today: the build reproduces the committed page
$CLI check-citations "$G" --project $P/body --project $P/rickdat --project $P/rickprg \
    --project $P/unpacked --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json | head -c 200
#   {"guideFiles":18,"addressTokens":275,"pairs":0,"mentions":477,"unresolved":0,"clean":true,…}
python3 revivals/rick-dangerous/tools/anim_gifs.py --check | grep -c matches    # 12
```

Expected on `c3ea30b0` / `7092e09` (2026-12-28): `check-guide` **54**, `check-guide-figures`
**31**, `check-assets` **120**, `check-citations` **15**, `check-sound-render` **24**; layers
PASS; the guide check `clean: true`, 18 files, 275 address tokens, 0 pairs, 477 mentions, 0
unresolved; the build equal to the committed page (`2d01080c…`, 10 111 692 B); 12 GIFs match.
`check-citations` needs **all four** `--project` dirs and the store **file** (`--store <dir>` is
refused; a bare guide dir reports 13 unresolved disk-chapter addresses).

## 1. What the tree hands you — per ticket

### #567 — the overlays

| fact | where |
|---|---|
| the stitched maps: `guide maps <levels.json> --images <dir> --out <dir>` writes per level a stitched PNG (screen images + 1-px outlines + 7×7 exit/entry markers), a self-contained SVG (the PNG as a data URI, a `<g>` of `<text>` labels, connectors), and a layout JSON `the-st/rick-dangerous/level-layout/1`: `source`, `bounds {width,height}` (level 0 2304 × 2848, 1 2816 × 2208, 2 4608 × 2176, 3 2304 × 1024), `screens[] {index,x,y,width,height,tileset}`, `markers` and `connectors` (0 / 0 / 10 / 0) | `src/TheST.Emulator/Analysis/Guide/LevelMaps.cs`, `GuideBuildCli.cs` (`GuideMapsVerb`); `revivals/rick-dangerous/guide/maps/level_{0..3}.json` |
| the viewer: `::map{level src width height caption}` (#566) → `<figure class="guide-map">` with **one** `<img>` (the SVG inlined as a data URI; the second placement is a `data-asset` reference — the builder writes each repeated asset's data URI once, `GuideBuilder.DedupeAssets`), a Close button, a hint line, a `<figcaption>`; the template's script sets the figure's `open` class (fixed full-viewport pane, scrollable at 1:1, Esc/Close, arrow/Page/Space/Home/End). The map figure appears 4 × ch 3 (head of each level) and 4 × ch 8 (lines ~104–107) | `src/TheST.Emulator/Analysis/Guide/{GuideMarkdown,GuideTemplate,GuideCheck}.cs`; `guide/03-walkthrough.md`, `guide/08-the-levels.md` |
| the objects data: `tools/levels.json` `spawns` = 476 records `{screen, slot, record, world_x, type, name, flags, flags_hex, player_slot, deadly, pos_x, pos_y, x_px, y_px, rect_x_px, rect_y_px, stun_timer}`; `name` is the walkthrough's census name ("guard", "bullet refill", "500-point item", "bonus token", "bonus collect", "object NN"); `x_px` is screen-local (0..248), `y_px = (world_x + (pos_x & 7)) * 8` screen-local too — the stitched pixel is `screens[i].x + x_px`, `screens[i].y + y_px` | `tools/levels.json`, `tools/extract_scenes.py` docstring (`spawns`) |
| the census to match: chapter 3 lists every screen's objects ("Objects: 4 guards, 3 500-point items, …") per level; `extract_scenes.py` checks the per-screen census against it | `guide/03-walkthrough.md` (lines ~43–52 for level 1), `tools/extract_scenes.py` |
| the masks data: `levels.json` `collision.tables[2]` — A (selector 0, `masks_address 0x3BB0A`, `tiles_address 0xEC0A`) and B (selector 1, `masks_address 0x3BC0A`, `tiles_address 0x10C0A`) — each with `masks` = 512 hex chars (256 bytes, one per tile number); `collision.bits` = `0x04` deadly · `0x02` land · `0x20` climbable · `0x80` support · `0x40` sets the on-ground flag on a support test · `0xD0` (bits 4,6,7) blocked; the note records that bits 0x01, 0x08, 0x10 occur with no named meaning | `levels.json` `collision`; `guide/08-the-levels.md` lines ~265–296 |
| the tile grid is **not** in `levels.json`: a screen's `map` / `map_offset` addresses its cells in `level_maps.bin` (8 144 B) — `rows` rows of eight 32-px macro-tile indices, each macro tile expanding through `macro_tiles.bin` (4 096 B) to 64 8-px tile numbers; the two raw files are committed in the body's raw assets | `project/body/assets/raw/{level_maps.bin,macro_tiles.bin}`; `extract_scenes.py` line ~403 (`the 47 maps do not add up to the 8144 bytes of level_maps`) |
| the masks prose to attach to: chapter 8 "A tile is not only a picture: it has a **collision mask**, one byte per tile, from one of two 256-byte tables … the merged mask is the OR of the box's tiles" (lines 265–282) and its table at 289–296 | `guide/08-the-levels.md` |
| the cast prose to attach to: chapter 9 "The patrol enemies (types 4–15)" (line 189) and "The generic object (types 24–73)" (line ~236); the static sheet `img/objects_types.png` is at line ~371 | `guide/09-the-cast.md` |
| the book's rules the new markup must respect: `guide/banned-tokens.txt` (22 rules) grades every chapter; the builder's `guide check` rules include `data-uri-bad`, `svg-external`, `asset-unbound` and the directive checks; `check-guide`'s **54** rows include the `::map` markup and caption rows (`CheckGuide.cs` `MapsFixture`) | `revivals/rick-dangerous/guide/banned-tokens.txt`; `src/TheST.Emulator/Analysis/Guide/GuideCheck.cs`, `tools/validation-harness/CheckGuide.cs` |
| the-st's `Machine` is out of scope: nothing in this map touches `src/TheST.Machine` | map #549 "Out of scope" |

### #576 — the excerpts

| fact | where |
|---|---|
| 14 fenced ```` ```c ```` blocks in 8 chapters, 386 lines: 04 ×1 (97), 06 ×2 (21, 14), 07 ×3 (8, 37, 17), 08 ×1 (39), 09 ×2 (11, 19), 10 ×2 (41, 20), 11 ×2 (19, 10), 12 ×1 (33); **10 whole functions**, **4 fragments** (06's `lea(d_0003D3A4, a0);` loop, 09's motion-script branch `a1 = *(u32*)(a0 + 0x36);…`, 10's `L_0003E0BA:` up-shot branch, 11's `L_0003AD92:` score loop) | counted on `7092e09` |
| today's head forms: 3 blocks already match the v2 head (`rick_dat_unpack`, `flip_screen`, `patrol_handler_0`), the other 7 whole functions are the old head (`void level_load(void) /* 0x0003D174 */ {` …); 13 lines (07 ×6, 09 ×7) still carry `  // 0xADDR  listing` comments | the same count |
| `excerpt <project> <function>` copies the block **verbatim** from the project's `statements.c` (head line to the closing brace at column 0), fences it in ```` ```c ````; refuses an unknown name and an ambiguous one by name; JSON `{name, address, lines, fenced}`; `check-citations` grades it (row: the 11-line fixture, verbatim, fenced, and the two refusals) | `src/TheST.Emulator/Analysis/Guide/{GuideCli.cs,GuideCitations.cs}`; `tools/validation-harness/CheckCitations.cs` §4 |
| all 10 whole-function names resolve through `excerpt` today: `rick_dat_unpack` → **rickdat** (100 lines, 0x00015956); `body`: `level_load` 23 (0x0003D174), `flip_screen` 8 (0x0003AF22), `palette_fade_in` 38 (0x0003AF80), `draw_glyph` 44 (0x0003B0CE), `check_level_exit` 97 (0x0003B60C), `patrol_handler_0` 11 (0x0003EF88), `player_die` 169 (0x0003E3D0), `bonus_timer_tick` 21 (0x0003DA14), `ikbd_isr` 34 (0x0003AE4E) | `analysis-cli excerpt …` on `c3ea30b0` |
| the consequence of "verbatim": the chapter blocks are **trimmed** today and grow to the function's own lines — a chapter fence goes 97→100, 21→23, 37→38, 17→44, 39→97, 20→169, 19→21, 33→34, 8→8, 11→11. `player_die` (169 lines in ch 10) and `check_level_exit` (97 in ch 8) are the two big ones; expect the page to grow by ~300 code lines | the two columns above |
| the projects are on v2 and §5.5.11 rules the comments: the listing stays at the end of the statement line, a comment above a statement only explains what it does; `statements.c` today carries `  // 0xADDR  listing[ ; annotation]` on every statement line (some annotations are long: the PSG lines in `psg_reset`) | `revivals/rick-dangerous/project/body/src/statements.c`; `design/analysis-toolchain.md:1773–1830` |
| the citation counts: 18 markdown files (`16-credits.md` added by #570 — the ticket's "17 files" is filing-day), **275** address tokens, 0 pairs, **477** mentions, 0 unresolved; addresses live in chapter 5 by the guide's own rule ("Addresses appear in chapter 5 and in the code excerpts only") | `check-citations` on `7092e09`; `guide/guide.json` `metaHtml` |
| the prose offsets to name instead: 132 backticked offset tokens across the chapters — chapter 5 **98** (the memory map: its subject, leave them), and 34 elsewhere (04: 15, 06: 1, 07: 2, 09: 6, 10: 5, 11: 1, 12: 3, README 1); unbackticked forms like `(flag +0x49)` exist and the grep must catch them (`grep -nE '\+0x[0-9A-Fa-f]'` outside fences) | counted on `7092e09` |
| the guide's README rule on citations: body addresses at `0x00CB04`, loader addresses at `0x0157D4`, never mixed; every paragraph *(static)* or *(measured)* | `revivals/rick-dangerous/guide/README.md`, `guide/README.md` |

### #577 — the sweep

| fact | where |
|---|---|
| the repo copies of the skills: `.hermes/skills/` in `the-st` — 10 skills + a `README.md`: 68000-core (36 files), analysis-toolchain (8), boot-instruments (5), disk-analysis (5), game-revival (6), handoffs (11), host-layer (6), machine-debugging (7), perf-measurement (11), research-studies (11), virtual-chips (25) | `git ls-tree -r origin/main -- .hermes/skills/` |
| the profile copies (`/opt/data/skills/<name>/`), diffed against the repo copies on 2026-12-28: 7 of 10 identical; **4 differ** — analysis-toolchain 4 files differ + 2 profile-only files (one of them the check-citations note written this session), game-revival 3 files differ, handoffs 6 files differ + 3 profile-only, host-layer 1 file differs | `diff -rq` per skill on `c3ea30b0` |
| a third copy: `the-st-software` carries `skills/the-st-disk-analysis/` (5 files) inside each of the four projects (`revivals/rick-dangerous/project/{body,rickdat,rickprg,unpacked}/`) | `git ls-tree -r origin/main -- revivals/rick-dangerous/project/body/skills` |
| the docs to update: `design/game-revival.md`; `design/analysis-toolchain.md` §5 The reversible C (531–1190; §5.5 v2 syntax 711+, §5.5.11 comments 1773) and §7 the agent's kit (2040+) | `the-st` `design/` |
| the READMEs whose counts are re-quoted from the files: `README.md` (root), `revivals/README.md` (the external-artwork exception, landed at `1dd275a`), `revivals/rick-dangerous/README.md` (the guide's own numbers), `revivals/rick-dangerous/guide/README.md` (in the page — it must not quote a page sha, the page would move) | `the-st-software` |
| the numbers at the tip to re-quote: 18 markdown files · 3 853 lines · page 10 111 692 B sha `2d01080c…` · 17 files (titled) / 18 chapters · 77 images (12 GIFs, 7 external) · 111 data URIs · 57 audio players · 65 directives · 16 figures · 134 hrefs · 133 anchors · 154 ids · citations 275 / 0 / 477 / 0 · 29 clips · `anim_gifs.py --check` 12/12 | §0 block on `7092e09` |
| the map #549: its Tickets table holds A0…E2; the closed rows are every row but C5 (#567), E1 (#576), E2 (#577) and the map itself. Its "Not yet specified" bullets are the sweep's own questions: the page's size once everything is embedded — **measured: 10 111 692 B** at `7092e09`; whether chapter 15's open questions shrink; whether the next title's book reuses the builder unchanged — **proved by writing the checklist, not claimed** | map #549 |
| the map's closing rule: the map closes with every child checked off — the sweep closes #577 and then #549 with the graded table | `the-st-handoffs`, "the closing session" |

## 2. The asks, in the order to take them

One worktree pair and one branch per ticket (or one branch for the batch with a commit per ticket);
#576 and #567 both edit chapters 9 and 10 and the generated page, so they are **sequenced, never
parallel**. Order: A1 (#576, text and one option), A2 (#567, the builder and the chapters), A3
(#577, the sweep and the map's close).

### A1 — #576, the book's C excerpts in v2 (the-st-software; the-st if Q1 = yes)

1. **The option (after Q1).** If the owner says yes: `excerpt <project> <fn> --book` — the block
   verbatim with the trailing `  // 0x…  <listing>[ ; annotation]` comment dropped on every
   statement line and nothing else touched (statements, declarations, labels, comment-above lines
   stay byte-identical). If the owner says no: skip this step. In both cases the **4 fragments**
   need a tool path: add `excerpt <project> <fn> --lines <first>..<last>` (1-based within the
   block, printing exactly those lines, fenced) so every fence in the book is tool output and the
   witness "verbatim from statements.c" is a comparison, not a promise. Witness: a `check-citations`
   row per option (the fixture's block with and without its listing, an out-of-range slice refused)
   and the count re-taken after the last edit to `CheckCitations.cs` (today 15); one sentence in
   `design/analysis-toolchain.md` §5.5.11 for the book form; `check-guide` 54 unchanged.
2. **The 14 fences.** For each whole-function fence, replace the block with `excerpt <project>
   <fn> --book` (the project per the table in §1: `rickdat` for `rick_dat_unpack`, `body` for the
   other nine; the fragments take `--lines`). Keep the prose sentence each fence hangs on, and
   keep the head's `@ 0xADDR` — it is part of the block. The blocks grow to the function's lines:
   `player_die` 20 → 169, `check_level_exit` 39 → 97, `draw_glyph` 17 → 44, `bonus_timer_tick`
   19 → 21, `ikbd_isr` 33 → 34, `palette_fade_in` 37 → 38, `level_load` 21 → 23, `rick_dat_unpack`
   97 → 100, `flip_screen` 8, `patrol_handler_0` 11. If a chapter's prose refers to lines the
   longer block now shows, fix the sentence rather than trim the block. Witness: a row (new, in
   `check-citations` — the guide's own check reads the markdown) that every ```` ```c ```` block in
   `guide/*.md` is a byte-for-byte substring of `excerpt`'s output for the project and function its
   head names (after the same `--book` transform); quote the count of blocks checked (14) and the
   files.
3. **The prose.** Where the prose around those blocks names a raw offset for a thing the project
   declares, use the declared name: the 34 backticked offset tokens outside chapter 5 (04: 15,
   06: 1, 07: 2, 09: 6, 10: 5, 11: 1, 12: 3, README 1) plus the unbackticked `(flag +0x49)` forms
   (`grep -nE '\+0x[0-9A-Fa-f]' guide/*.md`, code fences excluded). **Chapter 5 keeps its offsets**
   — the memory map is its subject and the guide's own rule says addresses live there and in the
   code excerpts. For each one keep the address where the *guide's* citation rule needs it (a
   `*(static)*` claim that cites an address keeps its backticked address; the sentence beside it
   names the field). Do not rename what `declarations.c` does not name — a thing with no declared
   name keeps its offset and the record names it.
4. **The rebuild and the counts.** `guide build` after the last edit; `guide check` clean, external
   0, banned tokens 0; `check-citations` 18 files, **0 unresolved** (the address-token count will
   move if the listing comments leave the markdown — re-quote it, never keep 275 by reflex);
   re-quote the guide README and the title README's counts from the rebuilt page (line total, page
   bytes and sha, data URIs, hrefs, anchors, ids), then commit the page built after the last edit.

Cost: the-st untouched unless Q1 = yes or `--lines` is added (then `GuideCli.cs`/`GuideCitations.cs`
+ `CheckCitations.cs` + the §5.5.11 sentence); the-st-software: 8 chapters, the page, 2 READMEs.

### A2 — #567, the map overlays (the-st and the-st-software)

1. **The objects layer.** One SVG per level gains an object layer: a `<g>` per family (guards,
   natives, pickups, 500-point items, bonus tokens, traps, doors — the families the walkthrough's
   census names; `spawns[].name` is the census name and `type` the number) with one symbol per
   spawn at `screen.x + x_px`, `screen.y + y_px` in the stitched map coordinates, and a legend (a
   `<g>` of swatches + names, in the map's own corner). Where the layer is computed: in the tree
   that composes the map (`LevelMaps.cs`, which already reads `levels.json`'s screens and exits —
   give `guide maps` the spawns through the same file, e.g. `--objects` or always-on with a
   `--no-objects`; no title constant, no hard-coded symbol set: the family → symbol table belongs
   in a small named table in `LevelMaps.cs` documented in `Analysis/Guide/README.md`, keyed by
   the census names). The overlay must not obscure the terrain: small markers, the map's own
   outline colour palette extended by named colours.
2. **The masks layer.** A colour overlay of the collision mask over the terrain, one checkbox per
   type (deadly, climbable, support, blocked, landing — the five the ticket names; bits `0x04`,
   `0x20`, `0x80`, `0xD0`, `0x02` in `collision.bits`), each checkbox showing and hiding exactly
   its type. The mask byte is per **tile number** (256 entries per tileset table, picked by the
   screen's `tileset_selector`), and the tile numbers per screen come from `level_maps.bin` +
   `macro_tiles.bin`: a map row is eight macro-tile indices, a macro tile is 64 tile numbers —
   extend `tools/extract_scenes.py` to emit the per-screen macro-tile rows (or read the two raw
   files in the-st and pass them; extraction stays in the-st-software's script, as `levels.json`
   is — the generator is the place to add `macro rows` to the JSON, with its own count assertion).
   The merged-mask rule for the guide's prose is OR of the box's tiles (`08-the-levels.md` lines
   265–296) — the overlay draws the per-tile mask and the checkbox legend names the bits, never
   re-derives the box merge.
3. **The figure.** The `::map` figure gains the controls: the checkboxes sit inside the figure
   (not inside the 1:1 pane) and the template's script toggles the layer groups' visibility
   (`display` on the SVG's `<g>` ids, or a class the SVG's own `<style>` answers). The SVG is
   embedded as an `<img>` — **its script does not run**: either the toggling is done on the
   `<img>`'s data (no), or the map figure carries the layers as separate SVGs/images, or the
   figure is switched to an inline `<svg>` and `guide check`'s `svg-external` rule is kept
   satisfied (the maps' only `<image>` is a local data URI; an inline SVG with a data-URI
   `<image>` does not trip `svg-external` — verify with `guide check`). Pick the shape that keeps
   the viewer's 1:1 pane and the `data-asset` dedupe (a level's map is named twice — ch 3 and ch
   8 — so its bytes are inlined once; a layer that differs per placement must be its own file).
   Witness: a browser check (a real browser on `127.0.0.1`) — clicking each checkbox changes the
   count of visible layer elements by exactly that type's count, and the counts equal the census.
4. **The chapters.** ch 3: the objects layer on each level's `::map` figure (the walkthrough lists
   the same objects per screen — the overlay is the picture of that census; say so in one
   sentence). ch 9: the same layer (or a second figure) where "The patrol enemies (types 4–15)"
   and "The generic object" discuss the cast; the static sheet stays. ch 8: the masks overlay and
   its checkboxes in the masks section (lines 265–296), with the bit names spelled as the prose
   spells them. Captions must pass `banned-tokens.txt` (22 rules — no ticket numbers, no project
   names, no addresses in prose beyond the guide's rule).
5. **The witnesses.** (a) counts: per family per level, from `levels.json`'s spawns, equal to
   chapter 3's census (sum the "Objects:" lines; a check row or a generated assertion — the
   census is text, so a `check-guide-figures`-style row in `CheckGuide.cs`/`CheckGuideFigures.cs`
   that re-counts from `levels.json` and compares with the figure's own data attributes); (b) the
   mask overlay uses the game's own tile numbers and the two 256-byte tables from `levels.json`
   (nothing retyped: a row that the overlay's per-type counts equal the counts computed from the
   JSON); (c) toggling shows and hides exactly one type (browser check quoted in the record);
   (d) `guide check` clean, external 0, bannedTokens 0; (e) `check-guide` and
   `check-guide-figures` re-taken (counts move: add the rows and quote the new numbers);
   (f) `src/TheST.Machine` unmoved (`git ls-tree -r HEAD -- src/TheST.Machine` before/after).

Cost: the-st (`LevelMaps.cs`, `GuideBuildCli.cs`, `GuideMarkdown.cs`/`GuideTemplate.cs`/
`GuideCheck.cs`, `Analysis/Guide/README.md`, `tools/validation-harness/CheckGuide*.cs`, the
`design/analysis-toolchain.md` rows); the-st-software (`tools/extract_scenes.py` + `levels.json`
if the macro rows are emitted, `guide/maps/*`, the page, ch 3/8/9, the READMEs' counts).

### A3 — #577, the closing sweep (both repos)

1. **Reconcile the skills.** Diff the repo copy (`.hermes/skills/` in the-st) against the profile
   copy (`/opt/data/skills/`): today 7 of 10 identical and 4 differing (the §1 table) plus 5
   profile-only files; the repo copy is the tracked authority and the profile copy is installed
   from it, so fold every newer lesson into the repo copy (this session wrote one into
   `the-st-analysis-toolchain`: `--store` is the session **file**, not its directory, and the
   four `--project` dirs the Rick Dangerous guide needs), then make `diff -rq` clean; check the
   four `the-st-software/.../project/*/skills/the-st-disk-analysis/` copies too. Witness:
   `diff -rq` clean between repo and profile copies, quoted per skill with its file count.
2. **The docs.** `design/game-revival.md` — bring it to what landed (#561–#570: the sound
   render, the guide builder, the stitched maps, the viewer, the GIF writer, the external
   pictures, the credits appendix). `design/analysis-toolchain.md` §5 (the v2 notation as it now
   stands, §5.5.11's book form from A1) and §7 (the agent's kit: `.hermes/skills/`, the guide
   verbs `guide build|check|maps`, `excerpt`, `check-citations`, `assets gif`).
3. **The next-book checklist — one page**, in `the-st-software` beside `revivals/README.md`
   (e.g. `revivals/NEXT-BOOK.md`): extraction (`extract_scenes.py`), audio (the tracker render
   and the catalogue script, `tools/anim_gifs.py`'s sibling), maps (`guide maps`), overlays
   (`guide maps`' object/mask layers from A2), animations (`anim_gifs.py`), figures (the figure
   kit's blocks), build (`guide build`), check (`guide check`, `check-citations`, `banned-tokens`;
   the guide READMEs' counts), with each tool named by its command and its input/expected output.
   Witness: every command named exists in `analysis-cli`'s usage or in the-st-software's tools
   (grep each name), and the page is one page.
4. **Re-quote every count in the READMEs from the files** (the four READMEs of §1): the guide's
   md count and line total, the page bytes/sha, images/GIFs/external, data URIs, hrefs, anchors,
   ids, the citation counts, the audio clip count, the animation count. Recompute each from the
   tree after the last edit (never from an earlier record), and rebuild the page if the guide
   README's own text changed.
5. **Close the map.** Comment on #577 with the graded table; close #577; then close #549 with a
   comment that walks its Tickets table row by row (all closed, each with the landing sha) and
   recites the "not yet specified" bullets with their answers (the page size measured; chapter
   15's open questions checked; the next title's book "proved by writing the checklist"), and
   closes the map. Every count in those comments is recomputed at the last commit.

Cost: the-st (`design/game-revival.md`, `design/analysis-toolchain.md` §5/§7, `.hermes/skills/` —
docs and skills only, sources unmoved); the-st-software (`revivals/NEXT-BOOK.md`, the 4 READMEs,
the page if its README moved).

## 3. The bar to reproduce

On the ticket's own merged tip, in one pass:

- `the-st`: `check-guide` **54** (A2 moves it — quote the new number), `check-guide-figures` **31**
  (A2 may move it), `check-assets` **120**, `check-citations` **15** (A1 moves it if the option
  lands), `check-sound-render` **24**; `scripts/check-layers.sh` PASS; `src/TheST.Machine`
  unchanged (every ticket: the map's out-of-scope);
- `the-st-software`: `guide build` clean true (numbers re-quoted), `guide check` clean true with
  `external: 0` and `bannedTokens: 0`, `check-citations` — **4 projects + the store file** — 18
  files and 0 unresolved (the address-token count re-quoted after A1), `anim_gifs.py --check`
  12/12, `guide build` == the committed page (sha256 equal), the README counts equal the files;
- #577 only: `diff -rq` clean between the repo and profile skill copies; the READMEs' counts
  recomputed from the tree; the map closed with every child checked off.

## 4. Traps

1. **A map is named twice (ch 3 and ch 8) and the builder inlines its bytes once** — a repeat
   carries `data-asset` and the page script fills the `src` (`GuideBuilder.DedupeAssets`). An
   overlay variant is different bytes: its own file, its own data URI. Never edit a map's file
   in place and assume the repeat follows.
2. **`::map`'s markup is graded.** `GuideCheck` validates the figure (class, caption, svg, a
   `data-asset` repeat resolves) and `CheckGuide.cs` the harness rows; new controls need rows in
   the check and the count re-taken **after the last edit to the check file**, never before.
3. **The `<img>` does not run scripts.** The viewer's pane is script-driven from the page
   template, the SVG is an image: toggling layers needs the page script to see the layer
   elements — plan for the SVG's structure (per-type `<g id="mask-deadly">`) and how the page
   reaches it; check `svg-external` in `guide check` before choosing an inline `<svg>`.
4. **The spawn's pixel is screen-local.** `x_px` is 0..248 within the screen, `y_px` is
   screen-local too; place at `screen.x + x_px`, `screen.y + y_px` from the layout JSON's
   `screens[]`, and prove one spawn lands on its screen's rectangle for the four levels (the
   stitched bounds are in the layout JSON: 2304 × 2848, 2816 × 2208, 4608 × 2176, 2304 × 1024).
5. **The tile grid is not in `levels.json`.** A screen row is eight macro-tile indices from
   `level_maps.bin` at `map_offset`; a macro tile expands to 64 tile numbers through
   `macro_tiles.bin`; the mask byte is selected by tile number from the 256-byte table of the
   screen's tileset (A selector 0, B anything else). Add the rows in `extract_scenes.py` (with an
   assertion, as every count there is asserted), do not hand-decode them in the-st.
6. **`banned-tokens.txt` grades every chapter** (22 rules: no ticket numbers, no "the project",
   no "revival", no "Hermes", no dates like "Rendered 20", no `PR`, no `github`). Captions are
   prose; the guide's own voice.
7. **Chapter ownership: one writer per chapter at a time.** #576 and #567 both touch ch 9 and ch
   10 and the generated page — sequence them (A1 then A2) in one worktree pair; a second session
   on the same chapters conflicts in the markdown and the page.
8. **`the-st-software`'s shared clone is never edited**: its hourly `SNAPSHOT` runs `git add -A`.
   Worktrees only; push `HEAD:main` and rebase on a SNAPSHOT rejection.
9. **`check-citations` needs the four `--project` dirs and the store FILE.** `--store <dir>` is an
   access error; a bare guide dir reports 13 unresolved disk-chapter addresses; with all four it
   is 275 / 0 / 477 / 0 at the tip. This is also one of the lessons A3 folds into the repo skill.
10. **The page is generated and its README is inside it.** Commit the page rebuilt after the
    last edit; the guide README (`guide/README.md`) must not quote the page's own sha or byte
    count — the edit moves the page (this session cost a rebuild for exactly that); the title
    README (`revivals/rick-dangerous/README.md`) is outside the page and carries the numbers.
11. **#576's "17 files" is filing-day**: `check-citations` reads 18 markdown files since #570's
    credits appendix; quote 18.
12. **#577's direction of reconciliation**: the repo `.hermes/skills/` copy is the tracked
    authority; fold the profile copy's newer lessons into it (not the other way) and say so in
    the record — and check the four `project/*/skills/` copies in the-st-software, a third place
    the same skill lives.
13. **The last edit moves the counts.** Every number quoted in a commit message, a close comment
    or a README is re-taken after the final edit of the file that produces it (check files,
    markdown, the page); the guide's own counts went stale twice in the #562–#570 batch for this
    reason.
14. **Nothing in this map touches `src/TheST.Machine`.** The the-st diff is `Analysis/Guide/`,
    `tools/validation-harness/` and `design/` only; prove the content address
    `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` moves only in `Analysis/Guide`'s
    files (or quote the Machine's own ls-tree before/after).

## 5. Reading list

- the tickets: #567, #576, #577 and the map #549 (its Tickets table and the eight rulings of
  2026-12-26 quoted in the Notes);
- the-st: `src/TheST.Emulator/Analysis/Guide/{LevelMaps,GuideBuildCli,GuideMarkdown,GuideCheck,GuideTemplate,GuideCitations,GuideCli}.cs`
  and `Analysis/Guide/README.md` (the authority for the directive set and the manifest fields);
  `tools/validation-harness/{CheckGuide,CheckGuideFigures,CheckCitations}.cs`;
  `design/analysis-toolchain.md` §5 (531–1190, §5.5 v2 syntax 711+, §5.5.11 comments 1773–1830),
  §7 (2040+); `design/game-revival.md`; `.hermes/skills/` (10 skills + `README.md`);
- the-st-software: `revivals/rick-dangerous/tools/{levels.json,extract_scenes.py,anim_gifs.py}`;
  `revivals/rick-dangerous/guide/{03-walkthrough.md,04-the-disk-and-the-machine.md,05-memory-map.md,06-boot-and-screens.md,07-graphics.md,08-the-levels.md,09-the-cast.md,10-the-player.md,11-score-lives-highscores.md,12-input.md,15-open-questions.md,16-credits.md,guide.json,banned-tokens.txt}`;
  `revivals/rick-dangerous/guide/maps/level_{0..3}.json`; `revivals/rick-dangerous/guide/img/external/SOURCES.md`;
  `revivals/README.md` (the external-artwork exception), `README.md` (non-negotiable 1),
  `revivals/rick-dangerous/README.md`, `revivals/rick-dangerous/guide/README.md`;
- the skills that govern each door: `the-st-game-revival` (`references/guide-writing.md`,
  `references/process.md`), `the-st-disk-analysis` (`references/reversible-c.md`,
  `references/naming-with-evidence.md`, `references/recipes.md`), `the-st-analysis-toolchain`,
  `the-st-software-catalogue`, `the-st-handoffs`.
