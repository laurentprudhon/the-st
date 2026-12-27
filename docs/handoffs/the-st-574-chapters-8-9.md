# #574 — chapters 8–9: closing state (executed and landed)

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `56dcb999` (the brief had been
> written on `13fda083`; #565 the guide builder and #571 the figure kit landed in between, so
> §0's precondition passed; #575, #573 and #572 landed on the guide's `main` mid-sitting and the
> branch was rebased on each — final base `0e3ca5b`). The guide work is `the-st-software`
> commit `9c6a928` (branch `574-chapters-8-9`), PR **#31** merged as **`f539092`**
> (`Merge #574: Chapters 8–9: the levels and the cast, with diagrams and overlay links`); the
> merged `main` is `f539092` and equals `9c6a928`'s tree. Ticket **#574** (map #549, handle D6)
> is done; the record is `the-st-574-after-chapters-8-9.md`.
>
> **#574 is over.** Chapters 8 and 9 have their progression rewrite and five figures: 8·1 the
> records of a level (`records`, four structs), 8·2 the exit test (flow with the next-entry
> back-edge), 8·3 the collision test (decision diagram over the mask bits), 9·1 the entity
> record (`records`, 76 B, 37 fields), 9·2 one frame and a motion script (`grid`/`signals`,
> 326 frames). The two sentences the code contradicted are corrected (the exit window is
> `0 ≤ (y >> 3) + scroll_x − exit->x ≤ 2`; `LevelDef +0x0E` is `banner_first`), and so is
> `declarations.c`'s `Exit +0x02` comment (`compile --verify` `equal: true`). All four chapter
> tickets have now landed on `the-st-software` `main`.

## Next ticket

The chapter layer is finished: **#572** (guide work in `0e3ca5b`; its docs sitting still to
rewrite its brief), **#573** (`772ebce`, follow-up `cfc5b00`), **#575** (`97c41c6`) and
**#574** (`f539092`). The next takeable map row is **#566 (C4, interactive maps)** — it was
blocked by #574 and its anchor is left in chapter 8; then **#567** (C5, overlays), **#568**
(C6, GIFs) and **#570** (D2, external art), then **#562** (B2, the sound players), **#576**
(E1, the v2 excerpts — still blocked by #562) and **#577** (E2, the closing sweep).

What this sitting settles for them:

- **The attach points are commented on their tickets** with heading and line at `f539092`:
  #566 — chapter 8 `## The maps`, lines 104–107 (the paragraph after `img/maps_contact.png`);
  #567 — chapter 8 `## The maps` lines 109–111 (objects layer) and `## Tiles that block, tiles
  that kill` lines 333–334 (mask overlay); #568 — chapter 9 `## The patrol enemies (types
  4–15)` lines 194–195 and `## The scripted entity and the frame lists` lines 311–312. The
  chapter prose states each mechanism in the book's own voice; no `::name{…}` directive was
  invented (the builder's README names the directive shape, not a map/overlay/gif one).
- **What the kit draws cleanly, proven here**: a `records` fence with four records in one
  table (15–37 field rows, each record its own auto byte ruler); a flow with a back-edge in a
  4 × 3 grid (9 blocks, 9 labelled wires); a 12-block fan-out decision diagram in 5 × 3; a
  `grid`/`signals` timeline of 326 frames, step 1, major 50, 5 lanes, with a 1-frame pitch-1
  strobe (draws as a solid high lane — read as "one pass a frame").
- **Two kit traps**: a wire label between adjacent same-row blocks has ~60 px (about 8
  characters), and a label over 17 characters wraps to two lines that need their own room;
  build figures in a one-chapter scratch guide (a `guide.json` + `01-x.md`, under a second)
  before touching the chapter. And #650: the `records` header overlaps a long record name and
  its total (`SpawnRecord6 B`) — cosmetic, a the-st tooling fix, not the guide's; do not
  shorten a declaration's record name for it.
- **The line count and the page move with every sibling landing.** Rebase, recount
  `cat guide/*.md | wc -l` for both README lines, rebuild with `guide build`, and quote the
  page's size/sha from the run after the last edit; the page's sidebar count (titled chapters)
  is not the README count (all 17 markdown files).

## 1. What the tree hands you (re-taken on `f539092`, `the-st-software` `main`)

| chapter | lines | images | figures | ```c blocks | *(measured)* | state |
|---|---|---|---|---|---|---|
| `08-the-levels.md` | 347 | 1 (`maps_contact.png`) | 3 (8·1 `records` 4 structs; 8·2 `blocks`/`edges`/`layout` flow 9 blocks; 8·3 flow 12 blocks) | 1 (`check_level_exit`) | 0 | rewritten by first use: LevelDef → SubScreen → map byte/macro tile → Exit → collision mask; field tables name the declarations' fields/offsets/sizes; exit window corrected; `banner_first` corrected; three attach points (maps ×2, collision) |
| `09-the-cast.md` | 318 | 1 (`objects_types.png`) | 2 (9·1 `records` Entity 76 B; 9·2 `grid`/`signals` 326 frames, 5 lanes) | 2 (`patrol_handler_0`, the motion-script excerpt) | 0 | entity schema first, then the 13-slot array layout (+ `0xFFFF` terminator); handler table and dispatch; the 326-frame script cycle in text and picture; two attach points (walk cycle, frame list) |

- The guide on `f539092`: 17 markdown files, **3 437 lines**; `guide build` **2 810 386 B**,
  sha256 `a44e8d8fc393621761aa5d903e0b9b127c2f0c3fa9c935cef9a31dffa2633e0a`, **16 figures**
  (these 5 plus 11 from #572/#573/#575), 0 issues, clean; `guide check` clean (0 failures, 128
  hrefs — 127 anchors and the one SNDH download — 145 ids, 61 srcs, 62 data URIs, 2 palettes of
  32 chips, 16 svgs, 0 banned tokens over 22 rules); `check-citations` (four projects, store,
  ledger) 17 / 275 / 0 / 449 / **0 unresolved**; banned-token grep 0.
- Both READMEs quote 3 437 lines; `revivals/rick-dangerous/README.md` quotes the page at 2.6 MB
  (no exact bytes).
- `project/body/decl/declarations.c`'s `Exit +0x02` comment is corrected (comment only);
  `analysis-cli compile --verify project/body` prints `"equal":true` (226 120 bytes both
  sides); the other three projects untouched.
- `the-st` sources unchanged (`d0bb9834…`); `banned-tokens.txt` and the figure kit untouched;
  `img/` 65, `audio/` 35, `levels.json` sha256 `6e65d07a…7047`.

## 2. Residue (not #574's)

- **#566** (C4 interactive maps, unblocked), **#567** (C5 overlays, after #566), **#568** (C6
  GIFs), **#570** (D2 external art), **#562** (B2 sound players), **#576** (E1 v2 excerpts,
  blocked by #562), **#577** (E2 closing sweep).
- **#650** — the figure kit's `records` header overlap for record names longer than ~10
  characters (found in 8·1's `SpawnRecord`; the-st tooling, not the guide).
- **#572's docs sitting** — its guide work is on `main` (`0e3ca5b`), its brief still reads as
  a program.
- Chapters 8 and 9 carry no `(measured)` sentence and none was added: no run was taken in this
  sitting.
