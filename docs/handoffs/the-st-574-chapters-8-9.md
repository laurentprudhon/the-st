# #574 — chapters 8–9: the levels and the cast, with diagrams and overlay links

> **Brief written 2026-12-27 on `origin/main` `13fda083`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 readings were run end to end; the guide is `the-st-software` `main` `c2f3b8c`
> (after #569 `d8bcdbf` and #563 `463743b`/`c2f3b8c`). Ticket **#574** (map #549, handle D6), open,
> unassigned — one sitting in `the-st-software`, `revivals/rick-dangerous/guide/` only.
>
> **Still blocked by #571 (D3, the figure kit)**, which is blocked by **#565** (C3, the guide
> builder, open and assigned). #569 (D1) landed in `d8bcdbf` and is closed. **§0's precondition
> decides whether this sitting may start**: if the builder's `guide` verb or the figure kit is not
> on `main`, take nothing and say so.
>
> It writes chapters **8 and 9** only. #572 (4–5, 15), #573 (6–7) and #575 (10–12) are parallel
> sessions on the other chapters; #564 (stitched maps), #566–#568 (interactive maps, overlays,
> GIFs), #570 (external art), #562 (audio), #576 (the v2 excerpts) and #577 (the closing sweep)
> come after — and this ticket leaves the anchors they attach at.

## Next ticket

**#574** — the levels and the cast: the records drawn as schemas, the exit test and the collision
test as the flow and decision diagrams they really are, the entity record and the motion script
drawn — and the three anchors the map and GIF tickets attach at.

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-574; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 574-chapters-8-9 /opt/data/the-st-wt/574-chapters origin/main
cd /opt/data/the-st-wt/574-chapters
dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 574-chapters-8-9 \
    /opt/data/the-st-wt/574-chapters-software origin/main
G=/opt/data/the-st-wt/574-chapters-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/574-chapters-software/revivals/rick-dangerous/project
$CLI check-citations $G --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 200
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":332,"unresolved":0,"clean":true,"gaps":[] …
ls $G/*.md | wc -l; cat $G/*.md | wc -l                  # 17 files, 2556 lines
grep -v '^[[:space:]]*#' $G/banned-tokens.txt | grep -v '^[[:space:]]*$' > "$TMPDIR/tokens.re"
grep -nEf "$TMPDIR/tokens.re" $G/*.md                    # 0 hits
wc -c $G/rick-dangerous-guide.html                       # 2 602 212 B (sha256 63d6e250…) — stale until #565 rebuilds it
$CLI 2>&1 | head -c 200                                  # verb list; today it ends "check-citations, excerpt, rename or retype"
```

**The precondition — run these two before anything else; if either fails the ticket is still
blocked and the numbers above are all this brief has:**

```sh
$CLI 2>&1 | grep -c 'guide'                                         # 0 today: #565 (guide build/check) is not on main
git -C /opt/data/the-st log --oneline origin/main --grep '#571' | head -3   # empty today: the figure kit is not on main
```

If `guide` is absent: **#565 has not landed** — stop, comment one line on #565 saying #572–#575
wait on the builder, and take nothing. If `guide` is present and `#571` is not: **the kit has not
landed** — stop, comment one line on #571 saying #572–#575 wait on it, and take nothing. Do not
hand-draw an SVG and do not rewrite the chapters without their figures.

When both are present, read **#571's brief and the builder's README** for the verb's arguments
and for the kit's fence names and layouts (the-st's own book is the precedent:
`book/tools/draw-blocks.py` reads fenced `blocks`/`edges`/`layout` — `groups`/`mapping`/`chips`/
`sequence` — and `book/tools/draw-timing.py` reads `grid`/`signals`). Check the builder's README
for the directives #566/#567/#568 will attach at, if #565 named them.

## 1. What the tree hands you (taken on `13fda083` / `c2f3b8c`)

| chapter | lines | images | ```c blocks | *(measured)* | sections |
|---|---|---|---|---|---|
| `08-the-levels.md` | 167 | 1 (`maps_contact.png`) | 1 (`check_level_exit`) | 0 | Five records, 47 screens · The maps · The camera · Exits · Tiles that block, tiles that kill · Why the levels feel the way they do |
| `09-the-cast.md` | 224 | 1 (`objects_types.png`) | 2 (`patrol_handler_0`, the motion-script excerpt) | 0 | One array, one record · The handler table · Type definitions · Spawn records · The patrol enemies (types 4–15) · The generic object (types 24–73) · The pickups, the 500s and the tokens · The scripted entity and the frame lists |

- **Two sentences of chapter 8 contradict the code** (measured on
  `project/body/src/statements.c` and `decl/declarations.c`; fix this chapter's, and record the
  same defect in the sibling's chapter so it is not lost):
  - `08:90` — "an entry matches when its side equals the side he left and its row is within 2 of
    his (a tolerance of 16 pixels)". `check_level_exit` (`@ 0x0003B60C`) matches when
    **`0 ≤ (y >> 3) + scroll_x − exit->x ≤ 2`**: `d1 = player_row; d1 -= exit->x; cmp_w(0, d1w);
    blt → next entry; cmp_w(2, d1w); bgt → next entry` — from the entry's row to two rows **below
    it**, never above. The same "±2 rows" stands in `06:202` (#573's chapter) and the declaration's
    own comment (`struct Exit`, `+0x02`: "within 2 of it") contradicts its own comparison:
    correct the guide's sentence here, and the declaration's comment too if `project/body/compile
    --verify` still prints `equal: true` afterwards (a comment only) — say which in the record.
  - `08:18` — the `LevelDef` field table row "the length of the text | used by the briefing": the
    word at `+0x0E` is `banner_first`, the **first of six glyph indices** `level_briefing` writes
    into `briefing_title[0..5]` at six rows (`d0w += 0x0500` per iteration) — the six-glyph banner
    over the briefing text. `level_load` passes it in `d0w`; nothing is a length. (The same
    wording sits in `06:109`'s excerpt comment — #573's to fix.)
- **The declarations are the authority for every field the drawings name** (`project/body/decl/declarations.c`;
  `compile --verify` `equal: true` on the image sha256 `e4afba32…6ae6b`):
  - `struct SubScreen` 14 B: `+0x00` `Tileset tileset` (0 = A, 1 = B), `+0x02` map pointer,
    `+0x06` `Exit* exits`, `+0x0A` `SpawnRecord* objects`; `level_sub_screens[47]` at `0x03920C`.
  - `struct Exit` 10 B: `+0x00` `ExitSide side` (`EXIT_LEFT` 0, `EXIT_RIGHT` 1, `0x00FF`
    terminator), `+0x02` `u16 x` (the row), `+0x04` `SubScreen* next` (`0xFFFFFFFF` = level
    complete), `+0x08` `u16 entry_x` (the scroll the destination opens at).
  - `struct LevelDef` 20 B: `+0x00` mission text pointer, `+0x04` `player_x`, `+0x06` `player_y`,
    `+0x08` `scroll_x`, `+0x0A` `SubScreen* sub_screen`, `+0x0E` `banner_first`, `+0x10` script.
  - `struct SpawnRecord` 6 B: `+0x00` `world_x`, `+0x02` `type` (≥ 0x10 → pool A, < 0x10 → pool B,
    bit 7 = already spawned), `+0x03` `flags`, `+0x04` `pos_x`, `+0x05` `pos_y`; `spawn_records`
    523 entries.
  - `struct Entity` 76 B — the full offset list is in the declaration (`+0x00` type, `+0x02`
    state, `+0x04` x, `+0x06` y, `+0x08` `y_velocity` 8.8, `+0x0A` `y_fraction`, `+0x0C`/`+0x0E`
    home, `+0x10`/`+0x12` width/height, `+0x14` `sprite_rows`, the two page blocks `+0x16`/`+0x1C`,
    `+0x22` `frame`, `+0x26` `spawn`, `+0x2A`…`+0x30` counters, `+0x32` `anim_list`, `+0x36`
    `handler_arg`, `+0x3A` `deadly`, `+0x3C`…`+0x42` the rect, `+0x44` `type_word`, `+0x46` flags,
    `+0x47` `latched`, `+0x48` `on_ladder`, `+0x49` `dying`, `+0x4A` `stun_timer`).
  - `entity_array`: **13 records** from `0x03C2EE` plus the `0xFFFF` terminator word at `0x03C6CA`;
    slot 0 the single-instance slot, slot 1 the player (`type` word at `0x03C33A`), slots 4–8 pool
    A, 9–11 pool B, slot 12 the scripted slot (`0x03C67E`); `entity_handler_table[74]` at
    `0x03C6CC`; `tile_collision_masks[256]` at `0x03BB0A` and `tile_collision_masks_b[256]` at
    `0x03BC0A`; `tilemap_buffer[1408]` (44 × 32) at `0x03BD6A`.
- **#563's data is the figure's table** where a count is needed: `revivals/rick-dangerous/tools/levels.json`
  (236 153 B, sha256 `6e65d07a…7047`, schema `the-st/rick-dangerous/levels/1`): 47 screens, 106
  exit rows = 98 inter-screen + 8 ends, 476 spawns in 523 slots, the two 256-byte mask tables
  (`bits`: 0x04 deadly, 0x02 land, 0x20 climbable, 0x80 support, 0x40 on-ground, 0xD0 blocked),
  49 animation lists / 132 frame values, 5 level records, 3 palettes. Read it; do not retype a
  number and do not re-extract.
- Chapter 9's own numbers for the drawings: 74 types of entity in `entity_handler_table`
  (`entity_handler_table[74]`, type 1 first); `object_type_defs[75]` × 16 B; the patrol walk cycle
  of four frames within its family; the example motion script `(16, 0, 0) (12, 0, 4) (250, 0, 0)
  (48, 0, -1)` = a **326-frame** cycle (16 + 12 + 250 + 48), 48 px down at 4 px a frame and 48 px
  back up at 1 px a frame.
- **Forward references** in these chapters: 8 → chapters 1, 3, 6, 7, 9, 10; 9 → chapters 6, 7, 10.
  Each first use gets a one-line definition or a "chapter N" pointer in the rewrite.
- **The anchors the later tickets attach at** (this ticket only *leaves* them — no widget, no
  directive invented):
  - **C4 (#566, interactive maps)**: chapter 8, the maps section, where the 47-screen contact
    sheet (`img/maps_contact.png`) stands — the paragraph that opens a stitched map.
  - **C5 (#567, overlays)**: chapter 8, the collision section (the mask bits) for the mask
    overlay, and the maps section for the enemies/items layer.
  - **C6 (#568, GIFs)**: chapter 9, the frame-list paragraph of "The scripted entity and the frame
    lists" and the patrol walk cycle in "The patrol enemies (types 4–15)".

## 2. The asks, in order

### A1 — the prose rewrite for progression (chapter 8, then 9)

Keep every claim, the two images, the code excerpts (comments included, save the one correction
in §1), and the *(static)* / *(measured)* labels. What moves is **order and first use**:

1. **Chapter 8** — introduce a record before any field of it is used: the 20-byte level record,
   then the 14-byte sub-screen, then the map byte and the macro tile, then the 10-byte exit entry
   (before "Exits" tests one), then the collision mask (before the player "dies on the spot" in
   chapter 10's terms). Fix `08:90` to the code's comparison and `08:18` to `banner_first`; each
   record's drawing (A2) sits where its table is, and the table's rows and the drawing's fields
   agree one for one.
2. **Chapter 9** — open with the entity record as the schema (A2, 9·1) before the handler table
   and the type definitions name its fields; say the slot layout the array really has (13 records
   and the terminator, slot 0, slot 1 the player, pools 4–8 and 9–11, slot 12 the scripted slot);
   the update loop as the timeline (9·2) before the motion script; the motion script's example
   read out as frames (326 a cycle) in the text as well as the picture.
3. **The anchors** — where the section named in §1 stands, add the one line that opens it for the
   later ticket (a sentence pointing at the figure/paragraph it will replace, in the chapter's own
   voice — no "to be added", no meta word: banned-tokens.txt governs). Then comment on #566,
   #567 and #568 in the same turn naming the heading (and its line) each attaches at, so the next
   session does not guess. If the builder's README already names the widget directives (#565),
   use the directive the builder knows instead of a sentence; say which in the record.

### A2 — the figures (the kit's fences, rendered by `guide build`)

Five drawings, each declared in the chapter as the kit's fenced block and rendered to inline SVG
by `guide build` (no hand-drawn SVG, no file in `img/`). Kind names are what each figure *is*;
take the kit's own layout:

| figure | kind | the rows it declares (from the declarations and the chapter) | read back from |
|---|---|---|---|
| 8·1 the records of a level | schema (typed fields with offsets) | `LevelDef` 20 B (+0x00 mission text, +0x04 `player_x`, +0x06 `player_y`, +0x08 `scroll_x`, +0x0A `sub_screen`, +0x0E `banner_first`, +0x10 script) · `SubScreen` 14 B (+0x00 `tileset`, +0x02 map, +0x06 exits, +0x0A objects) · `Exit` 10 B (+0x00 `side`, +0x02 `x`, +0x04 `next`, +0x08 `entry_x`) · `SpawnRecord` 6 B (+0x00 `world_x`, +0x02 `type`, +0x03 `flags`, +0x04 `pos_x`, +0x05 `pos_y`) | its render + the rows printed beside it |
| 8·2 the exit test | flow diagram | `player_row = (y >> 3) + scroll_x`; `side = x ≤ 0 ? left : right`; walk the entries: `side == 0xFF` → no match (bounce back); side differs → next entry; `d = player_row − exit->x`; `d < 0` → next; `d > 2` → next; match → `next == 0xFFFFFFFF` → level complete (unlock counter, `current_level++`, epilogue / end screen) else `level_data_ptr = next`, `level_setup`, camera from `entry_x`, Rick at `x = 2` (left) or `x = 0xE6` (right) | same |
| 8·3 the collision test | decision diagram over the mask bits | find the tiles covering the box → OR their mask bytes → 0x04 deadly (`player_die`) · 0x02 land · 0x20 climbable · 0x80 support · 0x40 on-ground · 0xD0 (bits 4, 6, 7) blocked (`carry`); the merged mask and the permission byte stored; the selector `tileset` 0 → `tile_collision_masks`, 1 → `tile_collision_masks_b` | same |
| 9·1 the entity record | schema (76 B, the offsets of `struct Entity`) | the fields of §1 with their offsets, and the array around it: 13 records from `0x03C2EE`, the `0xFFFF` terminator, slot 0, slot 1 the player, pools 4–8 / 9–11, slot 12 | same |
| 9·2 one entity, one frame, and a motion script | timeline | the update loop (`entity_dispatch_draw`: active slot → handler = `entity_handler_table[type − 1]` → handler runs → clip to the screen → blit with mask and the `x & 15` rotation) as the frame's row; and the 6-byte script entry `(count, dx, dy)` stepped per frame, `0xFFFF` ending the script and returning the object home — the example `(16,0,0)(12,0,4)(250,0,0)(48,0,-1)` as a 326-frame axis | same |

- The drawings name the same fields as the declarations (the ticket's own witness): a box's
  label is the declaration's name, its span the declaration's size.
- Every row comes from the chapter, the declarations or `levels.json`; a row you cannot source is
  a row you drop. A malformed figure must fail `guide build`.
- A cyclic test (the exit's per-entry `next entry` loop, the handler table's dispatch) is drawn
  with the kit's edges where the kit supports a back-edge; if it does not, the loop is the kit's
  declared rows/table only, said in the record. Do not hand-draw the cycle.

### A3 — the witnesses and the landing

- `$CLI guide build` then `$CLI guide check` on the guide: **0 failures**; the rebuilt page carries
  **0** non-anchor hrefs and every figure's inline SVG; quote its new byte count and sha256 once.
- `check-citations` with the **four** projects, the store and the ledger: **0 unresolved**; quote
  its JSON.
- the banned-token grep over `guide/*.md`: **0**.
- **every figure read back from its render**: each figure's boxes, spans, labels and edges
  against its declared rows (and the offsets against `declarations.c`), in the record.
- `wc -l` before/after; `git diff --stat` lists only chapters 8 and 9 (plus a README TOC line if
  one became false).
- The record: `docs/handoffs/the-st-574-after-chapters-8-9.md` and the brief rewritten as the
  closing state, in a `the-st` worktree off `origin/main`, pushed `HEAD:main`; PR in
  `the-st-software` merged as `Merge #574: …`; ticket closed with the table; comments on #566,
  #567, #568 with the anchors.

## 3. The bar to reproduce

- On `13fda083` / `c2f3b8c`: 17 files, 2 556 lines; `check-citations` 17 / 219 / 0 / 332 / **0
  unresolved**; banned-token grep **0**; page 2 602 212 B, sha256 `63d6e250…`; `img/` 65 files,
  `audio/` 35; `levels.json` sha256 `6e65d07a…7047`; `the-st` sources content-address `5dfcaf98…`.
- After: `guide check` **0 failures** on the rebuilt page; `check-citations` **0 unresolved**;
  banned grep **0**; five figures declared and rendered, each read back, each naming the
  declarations' fields; chapters 8 and 9 only; `the-st` sources unchanged; the page's size/sha
  quoted from the run after the last edit.

## 4. Traps

1. **Do not edit the code excerpts** beyond the one comment word of §1. #576 (E1) converts them to
   the v2 notation later.
2. **Labels stay.** Chapters 8 and 9 carry no `measured` sentence today; do not add one unless a
   run in this sitting saw it, named with its instrument.
3. **The banned-token list is the gate's input.** Do not edit `banned-tokens.txt`; prefer rewording.
4. **No addresses outside chapter 5 and the excerpts.** The schema drawings of chapter 9 and the
   flow of chapter 8 name **fields and routines**; the offsets of a struct (`+0x0E`) are its
   layout, not a memory address, and belong to the drawing — a body address (`0x03C2EE`) does not
   (chapter 5 is where a reader is sent for it; the one exception is the existing excerpt's own
   addresses, which stay).
5. **Do not add the later tickets' widgets**: no stitched or interactive map (#564, #566), no
   overlay (#567), no GIF (#568), no audio player (#562), no external art (#570) — only the
   anchors of §1.
6. **`the-st-software`'s hourly `SNAPSHOT` `git add -A`**: commit only in
   `/opt/data/the-st-wt/574-chapters-software`, push `HEAD:main`, rebase if a SNAPSHOT landed.
7. **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`).
8. **The kit's fence names are #571's.** Read #571's brief and the builder's README.
9. **Sibling sessions edit chapters 4–5, 6–7 and 10–12.** Do not edit their prose; the same wrong
   "±2 rows" in `06:202` and "mission text length" in `06:109` are #573's to fix — name them in
   your record, not in your branch.
10. **A comment edit in `declarations.c` still owes `compile --verify`.** If you correct the
    `Exit +0x02` comment, run `project/body/compile --verify` on it and quote `equal: true`; a
    red verify means revert the comment, not the compiler.
11. **The page is stale until rebuilt.** Rebuild with `guide build` after the last edit and quote
    its size and sha once; never rebuild by hand.

## 5. Reading list

- Ticket **#574**; map **#549**; the figure kit **#571** and the builder **#565** (their briefs and
  the builder's README); the data ticket **#563** and its record
  (`the-st-563-after-level-scenes.md` — `levels.json`'s shape).
- `revivals/rick-dangerous/guide/08-the-levels.md`, `09-the-cast.md` — read them whole.
- `project/body/decl/declarations.c` (`struct Exit`, `SubScreen`, `LevelDef`, `SpawnRecord`,
  `ObjectTypeDef`, `Entity`, the arrays), `project/body/src/statements.c` (`check_level_exit`,
  `tile_collision_test`, `entity_dispatch_draw`, `generic_object_handler`, `spawn_object`),
  `project/body/compile --verify`.
- `revivals/rick-dangerous/tools/levels.json` and `tools/extract_scenes.py` (its docstring is the
  schema).
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the six rules, the second
  pass's rules (its maps/overlays/GIF rules are #564/#566–#568's), the pitfalls, the checklist.
- `the-st/book/tools/draw-blocks.py`, `draw-timing.py` — the precedent the kit mirrors.
