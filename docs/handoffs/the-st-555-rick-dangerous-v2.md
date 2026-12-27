# #555 — the Rick Dangerous reversible-C projects migrated to v2 (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**: the projects are committed in `the-st-software`
> (`63ce9e8`); landed in `the-st` as **`2908a432`** (the merge of `origin/main` `40eac9ea` into the
> docs tip `b7e9caa5`, base `a3cf8880`; sources unchanged above it but for #586).
> Numbers below were re-taken on the migrated projects and on the merged tree. The record is
> `docs/handoffs/the-st-555-after-rick-dangerous-v2.md`. Design: `design/analysis-toolchain.md`
> §5.5 (5.5.1–5.5.14), §7.1.

## Next ticket

**#556 — the Rick Dangerous shared structures and tables declared with evidence**, brief
`docs/handoffs/the-st-556-shared-structs-and-tables.md`. #555 was its blocker (the v2 text and the
memory map's names); both are in place now: the four projects are v2 with `./verify` equal, and the
store's 82 data/variable names and 94 function names sit on the typed declarations §556 retypes into
structs. Then the naming passes N1–N4 (#557–#560). **#595** (register-alias locals in the v2
emitter) is the parallel comments-sized slice; **#597** stays open for the owner's suffix ruling
(its collision no longer bites any shipped project: `rickprg` is v2).

## 1. What the tree hands you (re-taken on the migrated projects)

| mechanism | where | state |
|---|---|---|
| the four projects | `/opt/data/the-st-software/revivals/rick-dangerous/project/{body,unpacked,rickdat,rickprg}` (tracked in that repo, `63ce9e8`) | **v2 notation**; `./verify` **equal on all four** |
| — `body` | `project.json` 452 567 B; `decl/declarations.c` 246 lines / 237 placed declarations (74 named from the store); `src/statements.c` 5 391 lines / 4 563 statements / 132 function heads | equal, image 226 120 B (`e4afba32…`) |
| — `unpacked` | `decl` 10 lines; `statements` 25 lines / 16 statements / 1 fn | equal, header 28 + text 227 246 + relocations 4 |
| — `rickdat` | `decl` 11 lines; `statements` 198 lines / 166 statements / 2 fn | equal, header 28 + text 99 730 + relocations 4 |
| — `rickprg` | `decl` 16 lines (`struct RickParams rick_params @ 0x0001C066;`); `statements` 12 lines / **5 statements** / 1 fn (`rick_start`) | equal, header 28 + text 162 + relocations 8 |
| the names | 169 of the store's 181 names in the C (`body`: 93 functions, 47 data, 27 variables; `rickprg`: `rick_start`, `rick_params`) | the store document untouched, sha256 `65772436…`, 181 names, lint clean |
| the 12 names not in the C | `gameplay_state`, `sound_engine_state`, `score_state`, `saved_player_state`, `entity_array`, `entity_anim_lists`, `highscore_text` (blocks over several typed pieces), `bonus_timer_tick` (the word; the function keeps the name), the 3 traps, `rick_message` | each listed with its owner in the record's names table |
| the residue pieces | the store names no pieces inside those blocks: rng longs 0x3B1AC/0x3B1B0, the sound state bytes 0x36BE8–0x36BF1 and flag word 0x36C82, the score accumulators 0x3CF12–15 / 0x3CF16 / 0x3CF18, the save block 0x3DBA4–0x3DBAD, the entity records 0x3C2EE–, the anim lists 0x38782–, the entity fields, the timer-pair table 0x36BDC | `d_` in the C — #556's structs and N1–N4's passes |
| the guide | `/opt/data/the-st-software/revivals/rick-dangerous/guide` | its citation check unchanged by the migration: 17 files, 201 address tokens, 0 pairs, 289 mentions, 2 unresolved (`0x077F00` ×2, #569) |
| the gates | `check-reversec` 137 ok; `check-lowering-table` 17 ok; `check-citations` 15 ok; `check-emutos-reversible` 18 ok (36.7 s of 120 s); `check-emutos-step` 18 ok; `scripts/check-layers.sh` PASS; `src/TheST.Machine` diff empty | green on `a3cf8880`'s docs tip |
| must not move | `src/TheST.Machine`; the EmuTOS artifact and its checks (#554); the store's 181 names; the disk image | — |

## 2. What is not this ticket's

- **#556** — the shared structures and tables (entity record, spawn record, level/sub-screen/exit
  records, sound tables, tile sets, collision masks, palettes, font) declared with typed fields and
  the evidence recorded in the store. Its brief: `the-st-556-shared-structs-and-tables.md`.
- **N1–N4 (#557–#560)** — the naming passes: the 39 `body` functions without a store name, the
  sound engine state words (0x36BE8–0x36BF1, 0x36C82), the score counters and save-block fields,
  and a distinct name for the store's word at 0x3DA06 (today `d_0003DA06`, its store row shares the
  function's name `bonus_timer_tick`).
- **#595** — register-alias locals (`T name @ dN;`) in the v2 emitter.
- **#597** — the typed-literal suffix collision on old-notation text (still open for the owner's
  ruling on the suffix spelling; no shipped project uses old notation since #555).
- **§5.5.13's contraction** (dropping the old spellings from the parser) — the design rule's step
  after both projects are converted; unticketed.

## 3. Reading list

- Tickets **#556**, **#557–#560**, **#595**, **#597**, **#549** (map); the record
  `the-st-555-after-rick-dangerous-v2.md`.
- `design/analysis-toolchain.md` §5.5 (5.5.8 structs, 5.5.9 arrays, 5.5.10 blob split — the worked
  Entity/SubScreen/Exit/LevelDef/SpawnRecord declarations), §5.5.13, §7.1;
  `the-st-556-shared-structs-and-tables.md`.
- The migrated projects' `decl/declarations.c` (246 lines) as the starting text; the store
  `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`.
