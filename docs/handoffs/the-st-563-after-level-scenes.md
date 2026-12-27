# #563 — level scene data for the book: the after-record

> **Executed and landed 2026-12-27** in `the-st-software`: **`463743b`** (the script, the JSON and
> the README row; base `d8bcdbf`, the #569 merge, which sits on the #561 tip `6e76ec6`) and
> **`c2f3b8c`** (one docstring line), on `main` and on the branch `563-level-scenes` at the same
> sha. Host `7aecd6e9d21c`. Ticket **#563** (map #549), one sitting. `the-st` sources untouched
> (`src/`, `tools/`, `tests/` no diff; the only `the-st` commit is this record and the brief's
> closing state).

**Done is met.** `revivals/rick-dangerous/tools/extract_scenes.py` (plain Python 3, stdlib only)
writes `revivals/rick-dangerous/tools/levels.json` from the body project's manifest (its
`manifest.original.image` hex and `loadBase`), or from a bare image plus `--base`, never a host
path: 47 screens, **106 exit rows = 98 inter-screen + 8 ends**, **476 spawn records in 523
slots** (+47 terminators), the two 256-byte collision-mask tables with `tile_mask_ptr`'s selector
rule and the bit meanings, the **49 animation lists / 132 frame values** (31 lists / 84 frames
referenced by object types), the five level records and the three palettes. Every count is
asserted in the script; `--check` re-extracts into a temporary file and compares byte-for-byte
(byte-identical, JSON sha256 `6e65d07a…7047`).

## The witnesses

| witness | reading |
|---|---|
| body `compile --verify` (Release CLI from `/opt/data/the-st-wt/563-level-scenes`, the-st at `e5dce9c0`) | `{"ok":true,…"equal":true,"segments":[{"segment":"image","equal":true,"originalBytes":226120,…` |
| the image | `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`, 226 120 B, base `0x00CB04` |
| §0 readings at `e5dce9c0` | `guide/img/map_*.png` **51** (47 screen maps + 4 `map_spot_*`), **65** files in `img/`, guide 17 markdown files **2 560** lines (2 556 after #569 at `d8bcdbf`; its walkthrough bullets and chapter 8 unchanged) |
| `python3 revivals/rick-dangerous/tools/extract_scenes.py` | exit 0: `47 screens, 106 exit rows (98 inter-screen + 8 ends), 476 spawns in 523 slots (+47 terminators), 49 animation lists / 132 frames (31 / 84 from object types), stitch conflicts 0/0/10/0` |
| `… --check` on the committed JSON | exit 0, `byte-identical to a fresh extraction (sha256 6e65d07ad9e2f51506cb3a1945a1cd7e5f262caa7261c16f14add7eccbd17047)` |
| `--check` with byte 100 of the JSON flipped | exit 1, `differs from a fresh extraction at byte 100 (236153 bytes committed, 236153 bytes extracted)` |
| bare image + `--base 0xCB04`, run from `/tmp`, no project directory | exit 0, byte-identical to the committed JSON (the rule-derived `anim_list_XXXXXX` names equal the declared ones) |
| bare image without `--base` | exit 1, `a bare image needs --base <addr> (the body's is 0x00CB04)` |
| detached worktree at the pushed tip `463743b` | `--check` exit 0, same sha |
| the-st-software diff `d8bcdbf..c2f3b8c` | 3 files: `extract_scenes.py` **711** lines (35 017 B), `levels.json` **11 860** lines (**236 153** B), `README.md` **+1 row** (the `tools/` row: input sha256, base, `python3 tools/extract_scenes.py`, `--check`) |
| `the-st` sources | unchanged — no code gate owed (no `the-st` file edited) |

**The ticket's sharpest proof is the pair of reproducibility readings on the same JSON:** the
committed bytes equal a fresh extraction from the project manifest *and* a fresh extraction from
the bare image with `--base` (two different input paths, one sha), while the walkthrough-census
assertion holds over all 47 screens on both. The file is derived, not transcribed.

**Stitch conflicts printed by the run** (0/0/10/0; all ten in the castle, level 2): screen 21 left
row 32 → 22 (entry_x 24); 22 right row 24 → 21 (32); 25 right row 24 → 24 (32); 26 right row 80 →
25 (32); 27 right row 24 → 27 (24); 27 left row 24 → 27 (24); 28 left row 24 → 26 (24); 28 right
row 80 → 25 (32); 29 right row 24 → 29 (24); 30 right row 24 → 23 (24) — the self-edges at 27
(left and right) and 29 among them, as the brief said.

## The three screens cross-checked by eye (A3)

- **screen 0** — `03-walkthrough.md`: `(480 px tall). Ways out: left at y=192 → the end of the
  level; right at y=448 → screen 1. Objects: 1 guard, 1 bonus token, 1 bonus collect, 1 object 42.`
  JSON: `rows 15` → `height_px 480`, map `0x12C0A`; exits `left x 24 → y_px 192 → "end"` (entry_x 0)
  and `right x 56 → y_px 448 → 1` (entry_x 24); 4 spawns — bonus token, object 42, guard, bonus
  collect. Chapter 8's table: level 0, screens 0–8, tile set A — JSON `tileset "A"`, selector 0.
- **screen 27** — `03-walkthrough.md`: `(320 px tall). Ways out: right at y=192 → screen 27; left
  at y=192 → screen 27; left at y=256 → screen 26; right at y=256 → screen 28. Objects: 2 object
  37s, 2 object 39s, 1 object 62.` JSON: `rows 10` → 320 px, map `0x13FCA`; 4 exit rows (the two
  row-24 self-edges on screen 27, `left row 32 → 26` entry_x 72, `right row 32 → 28` entry_x 48);
  5 spawns (2 object 37, 2 object 39, 1 object 62). Chapter 8: level 2, screens 20–37, tile set B
  — JSON `tileset "B"`, selector 1.
- **screen 46** — `03-walkthrough.md`: `(480 px tall). Ways out: left at y=256 → screen 45; right
  at y=288 → the end of the level. Objects: 2 guards, 1 object 54, 1 object 55, 2 object 67s, 2
  object 68s.` JSON: map `0x14B62` .. `0x14BDA` (the last screen, `map_offset` 8024), `rows 15` →
  480 px; exits `left x 32 → y_px 256 → 45` (entry_x 96) and `right x 36 → y_px 288 → "end"`
  (entry_x 0); 8 spawns (2 guard, 1 object 54, 1 object 55, 2 object 67, 2 object 68). Chapter 8:
  level 3, screens 38–46, tile set B — JSON `tileset "B"`.

## Findings beside the ticket

- **The animation block is two halves, not one range** — the five level scripts sit at
  `0x388CE..0x389AA` (220 bytes: 26 + 36 + 26 + 46 + 86) between `anim_list_388C2` and
  `anim_list_389AA`. Walking `0x38782..0x38C7E` as one range reads `0x006C0063` at `0x388CE`
  (a script step's count/dx word) as a frame. The script walks `0x38782..0x388CE` and
  `0x389AA..0x38C7E`; **fixed in `463743b`**.
- **`0x00000000` is a frame value: the null frame.** 18 of the 215 frame longwords in the 49
  lists are zero, in 16 lists; `patrol_handler_N` sets `entity->frame = 0` (`0x3EF8C`), so the
  zero is "nothing drawn". It is one of the 132 distinct values (131 real frames + the null) and
  of the 84 referenced (83 + the null); the JSON writes `{"address": "0x0", "index": null}` —
  **fixed in `463743b`**, `#568` must skip the null when it draws GIFs.
- **Screen height in pixels is `rows × 32`, not × 8**: a map row is eight macro tiles of 32 px
  (the brief's A1 gave `rows` as `(next_map − map) // 8`; its "height px" is that times 32 — the
  walkthrough's 480 px for screen 0's 15 rows, 288 for screen 2's 9, 2 336 for screen 8's 73 all
  confirm 32) — **fixed in `463743b`**.
- **`exit.x` is in 8-px rows** (`y_px = x × 8`, the walkthrough's y), bounded by `rows × 4`
  (asserted for all 106 rows); chapter 8's "the row, in 8-pixel units" — quoted by the script
  unchanged.
- **`pos_x` and `pos_y` mix axes** (init_object_from_type `0x3B32E`): `pos_x` high five bits =
  entity x px, its low three bits = 0..7 rows added to the `world_x` band
  (`y_px = (world_x + (pos_x & 7)) × 8`); `pos_y` high five bits = `rect_x1` px, its low three
  bits = the rect's row offset (`rect_y_px` the same formula) and `stun_timer = (pos_y & 7) ×
  0x19`. 14 of 476 objects sit in the bottom band (up to 8–16 px past the map bottom), which is
  the spawn band's own geometry, not a decode error — **named in the JSON and its docstring**.
- **Bit meanings the guide does not name**: the mask tables also carry `0x01`, `0x08` and `0x10`
  (A: 77×0x01, 87×0x08, 8×0x10; B: 55×0x01, 144×0x08, 9×0x10) with no meaning in chapter 8 or
  `tile_collision_test`; the JSON's `collision.note` says so rather than inventing one —
  **recorded, no code change**.
- **#569 landed on `the-st-software` `main` (`d8bcdbf`) mid-session** (guide 2 560 → 2 556 lines,
  `guide/banned-tokens.txt` added): the branch was reset onto it before the commit, the
  extraction and `--check` re-run (identical bytes); the walkthrough bullets and chapter 8 were
  not touched by the reword — **recorded**.
- **The shared `the-st-software` clone sits at `863f2fd` (#559)** behind `origin/main`; the
  extractor was committed in `/opt/data/the-st-wt/563-level-scenes-software` and pushed
  `HEAD:main`, so the hourly `SNAPSHOT` `git add -A` never saw it — **recorded**.

## The traps that turned out to be real

1. The animation block is split by the level scripts (`0x388CE..0x389AA`); one-range walking fails
   at `0x388CE` on `0x006C0063`. Walk the two halves (or the 49 declared starts).
2. `0x00000000` in a frame list is a frame value (null, no sprite), not a terminator and not a
   frame pointer — 18 occurrences, 16 lists; count it in 132 / 84, give it `index: null`.
3. Height px = `rows × 32`: the brief's A1 parenthetical gives `rows`; the walkthrough's heights
   are the cross-check that pins the 32.
4. The spawn lists tile the 523 slots contiguously in screen order from `0x39DD0` with a full
   6-byte `00 FF 00 00 00 00` terminator slot per screen (476 + 47 = 523, the array ends at
   `0x3AA12`); the exit tables do not tile that way (a 2-byte `0x00FF` terminator each) but do
   run back to back from `0x3949E` to `0x39920`.
5. `the-st-software` moved under the session (#569 merge `d8bcdbf`): fetch, reset the branch onto
   it, re-run `--check` before pushing `HEAD:main`.

## The bar as it now stands

- `the-st-software` `main` `c2f3b8c`: `revivals/rick-dangerous/tools/extract_scenes.py` (711
  lines, sha256 `e991ef81…308b`), `revivals/rick-dangerous/tools/levels.json` (236 153 B, 11 860
  lines, sha256 `6e65d07ad9e2f51506cb3a1945a1cd7e5f262caa7261c16f14add7eccbd17047`), the `tools/`
  row in `revivals/rick-dangerous/README.md`.
- `extract_scenes.py --check` exit 0 on the pushed tip; the run prints 47 screens, 106 exit rows
  (98 + 8), 476 spawns in 523 slots (+47), 49 animation lists / 132 frames (31 / 84), stitch
  conflicts 0/0/10/0.
- the guide markdown (17 files, 2 556 lines at `d8bcdbf`) and the HTML edition (2 602 212 B,
  sha256 `63d6e250…`) untouched by this ticket; `the-st` `src/` `tools/` `tests/` unchanged.
