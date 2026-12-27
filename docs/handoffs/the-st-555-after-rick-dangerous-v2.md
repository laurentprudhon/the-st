# #555 — after: the four Rick Dangerous projects in the v2 notation

**Verdict: met.** All four Rick Dangerous reversible-C projects are the v2 decompile with the
session store's memory map applied as names: `./verify` is `equal: true` on **all four** (body
image 226 120 B, `unpacked` 227 246 B text + 4 relocation bytes, `rickdat` 99 730 B + 4, `rickprg`
162 B + 8), the store's analysis document is untouched (181 names, sha256 `65772436…`), and every
gate the brief named is green on `a3cf8880`'s docs tip (`src/TheST.Machine` diff empty). The
projects are committed in `the-st-software` (`63ce9e8`).

Host `7aecd6e9d21c`, 2026-12-26. Base `a3cf8880` (the #554 docs tip); worktree
`/opt/data/the-st-wt/555-rick-dangerous-v2`, branch `555-rick-dangerous-v2`. **Landed as
`2908a432`** — the merge of `origin/main` `40eac9ea` into the docs tip `b7e9caa5`, pushed to
`main` and to `555-rick-dangerous-v2`. The inbound range `#586` (Controllers: a joystick's fire
is DR2's mouse-button line — `src/TheST.Machine/Chips/Controllers.cs` and its harness checks)
landed since the base; the merge's source diff is #586's alone (`git diff --stat 40eac9ea HEAD --
src/TheST.Machine` empty) and every gate row below was **re-taken on the merged tree, unmoved**:
`check-reversec` 137 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
`check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `check-layers.sh` PASS.

## The owner's ruling (A1) and how it was executed

The brief's A1 gate was put to the owner as measured (both routes, the counts of each); his words:

> 1.A
> 2. re-analyze the memory map and devise better names enabled by the v2 syntax, don't try to keep
> the old names at all cost

Route **A**: re-decompile each project with the v2 emitter (a function of the bytes, the same route
#554 took) and re-apply the names through `rename`/`retype` — no conversion pass, no CLI verb, no
`the-st` source change. For the data blocks whose old extent spans several typed pieces the memory
map's own finer names were applied at the v2 places (typed scalars per piece, views split at the
store's evidence extents), not the old `u8` block names; the block names that cannot be one
declaration are listed below as residue for #556 / N1–N4.

## Commits by slice

1. **`the-st-software` `63ce9e8`** `revivals: the four Rick Dangerous reversible-C projects migrated
   to the v2 notation (#555)` — the twelve project files (`project.json`, `decl/declarations.c`,
   `src/statements.c` ×4) and that repo's `revivals/rick-dangerous/README.md` (the v2 shape, the
   names from the store). Pushed to `the-st-software` `main` (rebased over the hourly SNAPSHOT
   commits, which touch only `data/catalogue.db.gz`).
2. **`the-st` docs commit 1 `450f8286`** — `design/analysis-toolchain.md` §5, §5.5, §5.5.13, §5.5.14, §7.1
   (both shipped projects are v2; `--notation old` serves no shipped project since #555; the bar);
   `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (the same + #555's route, the relocation
   trap, the emitter-is-a-function-of-the-bytes lesson, **the four Rick Dangerous projects are v2
   since #555**; copied to the installed copy); `.hermes/skills/the-st-game-revival/SKILL.md` (the
   projects live in `the-st-software`; the relocation-stream trap row); the installed copies of
   both reconciled (`diff -rq` clean); `roms/emutos-1.4/etos256uk-reversec/README.md`'s
   `--notation old` sentence.
3. **`the-st` docs commit 2 `b7e9caa5`** — this record, the closing-state `the-st-555-rick-dangerous-v2.md`
   and #556's brief `the-st-556-shared-structs-and-tables.md`; the merge `2908a432`; and this
   follow-up that records the merge sha and the re-taken rows.

Only project text (outside `the-st`) and docs landed: no `analysis-cli` verb was needed for the
migration, and the two `the-st` docs commits (`450f8286`, `b7e9caa5`) sit on a source tree
byte-identical to the base (`git ls-tree -r <commit> -- src tools tests '*.sln' | sha256sum` =
`6e56195e5f54e330cf41ba35f6968eeca29d0fe542e4b6df17091f8d3dfb297d` on `a3cf8880` and on both);
the landed merge `2908a432` carries the inbound #586's source change alone.

## The witnesses

| witness | before (`a3cf8880`, old notation) | after |
|---|---|---|
| `body` `./verify` | equal, image 226 120 B | **equal**, image 226 120 B (sha256 `e4afba32…`) |
| `unpacked` `./verify` | equal, header 28 + text 227 246 + relocations 4 | **equal**, same segments |
| `rickdat` `./verify` | equal, header 28 + text 99 730 + relocations 4 | **equal**, same segments |
| `rickprg` `./verify` | **red** — #597: `text at 0001C071 (line 20): expected 636B, actual 6306` | **equal**, header 28 + text 162 + relocations 8 |
| `body` `decl/declarations.c` | 17 452 lines (28 placed data, 11 named), sha256 `5f6cd241…` | **246 lines** (237 placed declarations, 74 named from the store), sha256 `3bf29e72…` |
| `body` `src/statements.c` | 5 391 lines, 4 563 statements, 132 function heads, sha256 `bcf8059c…` | **5 391 lines, 4 563 statements, 132 heads at the same addresses**, sha256 `6b5be4be…` |
| `unpacked` decl / statements | 18 943 / 25 lines (1 fn, 16 statements), `84fe768f…` / `f03445d1…` | **10 / 25 lines** (1 fn, 16 statements), `4dc97dfd…` / `395545bd…` |
| `rickdat` decl / statements | 8 278 / 198 lines (2 fn, 166 statements), `803ad6e2…` / `4a57a947…` | **11 / 198 lines** (2 fn, 166 statements), `e1d1d3c1…` / `bbe159a1…` |
| `rickprg` decl / statements | 34 / 26 lines (1 fn, 19 statements), `791895a3…` / `13aa5bfa…` | **16 / 12 lines** (1 fn, **5 statements**: the #442/#461 sugar catalogue collapses its 3 GEMDOS calls), `bd1de0fb…` / `352a258b…` |
| `project.json` ×4 | 452 543 B `eb7ad74b…`; 455 016 B `d762fe1b…`; 199 977 B `8b885533…`; 841 B `0dc96b1f…` | 452 567 B `0cb13140…`; 455 065 B `4554de61…`; 200 026 B `07bcd162…`; 906 B `97e392b8…` (the v2 manifest; `rickprg`'s gains `kind: prg`) |
| the store | 181 names, sha256 `65772436…` | **unchanged**; `session --lint` over the document: 1 document, 181 names, 181 accepted, clean |
| the guide's citation check (`--project body --store … --ledger keys.json`) | 17 files, 201 address tokens, 0 pairs, 289 mentions, 2 unresolved (`0x077F00` ×2, #569) | **identical** |
| `check-reversec` | 137 ok | **137 ok** |
| `check-lowering-table` | 17 ok | **17 ok** |
| `check-citations` | 15 ok | **15 ok** |
| `check-emutos-reversible` | 18 ok (40.2 s) | **18 ok** (36.7 s of 120 s) |
| `check-emutos-step` | 18 ok | **18 ok** |
| `scripts/check-layers.sh` | PASS | **PASS** |
| `git diff --stat a3cf8880 -- src/TheST.Machine` | — | **empty** |
| `the-st-software` head | `a9be441` | **`63ce9e8`** |

The sharpest proof is `rickprg`: the project that was **red** at the base (#597) is **equal** in the
v2 text, and the collision is gone because the text declares a view and spells no byte — its four
relocation slots are code operands (`pea 0x0001C078` etc.), and the 88-byte data block is one
`struct RickParams rick_params @ 0x0001C066;` view. The `body` is the other half: 132 function
heads at the same addresses and 4 563 statements on both sides, so the re-decompile is a re-spelling
plus names there, not a rewrite.

## The names — what landed, what did not

The 181 store names: **169 appear in the C** — 94/94 functions (93 `body` + `rick_start`), 47/53
data, 27/29 variables, and the struct instance `rick_params`; 12 do not:

| store name (kind) | why it is not a C identifier | owner |
|---|---|---|
| `gameplay_state` (variable, 0x3B1AC, 32 B block) | its 32 B are 10 typed pieces; 7 carry their own store names (`spawn_flags`, `scroll_x`, `level_map_ptr`, `map_tiles_ptr`, `tile_mask_ptr`, `level_data_ptr`, `object_list_ptr`), the two rng longs 0x3B1AC/0x3B1B0 and the pad byte 0x3B1B5 stay `d_` | N1–N4 / #556 |
| `sound_engine_state` (data, 0x36C82, 128 B) | the flag word 0x36C82 (`d_00036C82`, u16) + the three `psg_channel_0/1/2` (renamed/retyped) + 24 B scratch 0x36CEA (`d_`) | #556 |
| `score_state` (data, 0x3CF12, 50 B) | 21 pieces; `lives_left`, `score_digits`, `highscore_name0/1/2`, the four dirty flags carry names; the BCD accumulators 0x3CF12–15, the bullet/dynamite counters 0x3CF16/0x3CF18 and the pads stay `d_` | #556 / N4 |
| `saved_player_state` (data, 0x3DBA4, 10 B) | five pieces (u16×4 + u8×2), all `d_` | #556 / N4 |
| `entity_array` (data, 0x3C2EE) | the entity records are 40 pieces — the record is #556's `struct Entity` | #556 |
| `entity_anim_lists` (data, 0x38782, to 0x38C7E) | seven small pieces + the head of `d_000387AA[2658]` — lists of pointers, #556's `u32 …[until 0xFFFFFFFFl]` | #556 |
| `highscore_text` (data, 0x3AB34, 132 B block) | its two strings are `name_entry_prompt[23]` and `name_entry_alphabet[31]`; the 4-byte head and the 62-byte gap stay `d_` | #556 |
| `bonus_timer_tick` (variable, 0x3DA06, u16) | **the store gives one name to two objects** — the function 0x3DA14 and the word 0x3DA06; the C has one namespace and the function keeps the name (the guide quotes it); the word stays `d_0003DA06` | N4 (the store's word row wants its own name, e.g. the frame divider) |
| `gemdos_mshrink`, `gemdos_cconws`, `gemdos_pexec` (traps) | the calls are tier-3 sugars (`gemdos_mshrink_addal`, `gemdos_cconws`, `gemdos_pexec_addal`); no trap identifier exists in the v2 text | — |
| `rick_message` (label, 0x1C078) | inside `struct RickParams.text[70]` at +0x12; noted in that field's comment | #556 |

Applied through **168 CLI operations** (all `ok: true, equal: true` before writing): `body` 131
`rename` (93 functions + 38 data/variables) and 36 `retype`; `rickprg` 1 `rename` (`sub_0001C01C`
→ `rick_start`) plus the `struct RickParams` view (88 B, fields env/com/file[10]/text[70], the old
text's own type and comments) with `pea(d_0001C066)` → `pea(rick_params)`. `unpacked` and
`rickdat` carry no old names, so they are the bare v2 re-decompile (16 and 166 statements, the
same counts as before).

The 9 body views whose store extent differs from the emitter's piece extent (retyped where the
region lay in one covering view, renamed otherwise):

| name | old text | v2 declaration | why |
|---|---|---|---|
| `level_names` | `u8[110]` | `u8[104]` | 4 × 26 B strings (stride 0x1A), per the store's evidence |
| `mission_text` | `u8[1314]` | `u8[1306]` | ends where the next block has its own piece |
| `sound_channel_table` | `u8[254]` | `u8[244]` | the piece is referenced by `lea`/`uses`, so the emitter's view stands; it covers the 29×8 records (232 B, to 0x36BDC) **and** the 12-byte pair table at 0x36BDC — #556 declares the 29 records |
| `title_logo_gfx` | — | `u8[32768]` | 32 000 B screen + 768 zero bytes the copy reads (store evidence) |
| `palettes` / `palette_default` | `palettes[96]` | `palettes[64]` + `palette_default[32]` | the two source palettes (default 0x3FA8E, alternate 0x3FAAE) and the working copy 0x3FACE |
| `score_digits` | `score_state[50]` | `u32` at 0x3CF1C | the six BCD bytes 0x3CF1C–21 are a u32 + a u16 piece; the name is on the u32, 0x3CF20 stays `d_` |
| `spawn_pool_b` | — | `u8[228]` | 0x3C59A..0x3C67E (3 × 76 B); the store's row says "5-slot" with that range — the range is what the code scans |

`highscore_table[240]` (8 × 30), `spawn_pool_a[380]` (5 × 76), `entity_handler_table[296]`,
`level_sub_screens[658]`, `object_type_defs[1200]`, `spawn_records[3138]`, `sound_*` (the eight
sound tables sum exactly to `d_000373B8`'s 5 066 B), the ten read-only data regions (exact
partition of `d_0000CC0A`'s 170 960 B), `credits_text[137]`, `name_entry_prompt[23]`,
`name_entry_alphabet[31]` and `sound_effect_stream_0[7532]` landed at the store's evidence extents.

## What the session found beside the ticket

- **The projects are tracked in `the-st-software`, not "outside git".** The brief (and §0's hash
  step) assumed the four project dirs had no history; they are in
  `laurentprudhon/the-st-software` (`revivals/rick-dangerous/project/…`, `a9be441`), so the old text
  is recoverable from that history — the migration is committed there as `63ce9e8` (the-st docs and
  that repo's README updated in the same commit). **Fixed** (brief corrected; record says so).
- **#597 is not fixed and does not need to be for this ticket.** The collision (an old-notation hex
  literal ending in a lowercase `b` read as a v2 typed byte literal) no longer bites any shipped
  project because `rickprg` is now v2 (views spell no bytes; `0x6b`/`0x4b` appear in no text).
  The parser quirk remains inside §5.5.13's acceptance window, and the suffix ruling is the
  owner's: comment left on **#597** with the witness.
- **§0's `cp -a /opt/data/the-st/roms/. roms/` can overwrite the tracked EmuTOS artifact.** The
  shared clone `/opt/data/the-st` was checked out on a sibling's older branch, so the copy
  replaced the worktree's v2 artifact (`project.json` 3 907 561 B, sha256 `b9d35e1b…`) with the
  pre-#554 one (4 382 721 B, `2917bb87…`) and `check-emutos-reversible` read 16 ok / 3 FAIL
  (`project.json sha256 2917bb87…`, regeneration 3 907 561 B ≠ shipped). Repaired with
  `git checkout -- roms/emutos-1.4/etos256uk-reversec/` (nothing committed) → 18 ok (36.7 s).
  **Fixed** in the worktree; trap for the next brief (copy only the untracked TOS image/`.sym`, or
  restore the tracked dir after the copy).
- **`session --store /opt/data/the-st-analysis/store --lint` is refused by a stale payload in the
  store directory**: `05a43357dff2f9ab.show.json` (a `session show` output saved there 2026-12-20,
  schema `show`, not `the-st/analysis/1`) → `{"ok":false,"error":"a session document carries schema
  'the-st/analysis/1'"}`. Lint over the analysis document alone (a copy of the store with only
  `05a43357dff2f9ab.json`): `documents 1, names 181, accepted 181, clean true`. **Neither fixed nor
  filed** — a scratch payload outside the repo, not this ticket's; the store document is untouched
  and clean (remove the `.show.json` to make the directory lint work again).
- **The installed skill copies drift from `main`.** The Hermes skill curator wrote lessons from
  this session into `/opt/data/skills/the-st-analysis-toolchain` and `the-st-game-revival` at
  22:42 (the relocation-stream trap, the emitter-is-a-function-of-the-bytes lesson); they were
  folded into the repo copies in docs commit 1 and both copies are clean. The installed
  `the-st-handoffs/references/` still carries curator notes `main` lacks (four files) —
  **reported, not overwritten** (not this ticket's).
- **The `the-st-software` remote moves hourly** (`SNAPSHOT: catalogue and artefacts…` commits touch
  only `data/catalogue.db.gz`); the push needed a rebase onto `origin/main` (clean).

## The traps that turned out to be real

1. **A PRG's decompile input is `header` + `text` + `data` + `relocations` from
   `manifest.original`** — without the relocation stream the low words of relocated pointers decode
   as plausible instructions (`ori.b #$00,d0`, `moveq #$69`), `manifest.relocations` reads `[]` and
   `compile --verify` fails on the `relocations` segment (`expected , actual 00`). A ROM writes out
   `image`.
2. **`cp -a /opt/data/the-st/roms/. roms/`** — see above; restore the tracked
   `roms/emutos-1.4/etos256uk-reversec/` after it (or copy only the untracked image/`.sym`).
3. **The split pattern for a covering view**: `rename d_XXXX first_name` (the view's first region)
   then `retype --address <later addr> --name <later name> --type u8 --count N` for each later
   region in ascending address order; `retype` splits the residual and keeps the parent name on the
   prefix. `retype` refuses a region that crosses declarations, and a view whose symbol is referenced
   by `lea`/`uses` cannot be split at its own start without renaming first.
4. **A name the C already holds is refused** (`rename: 'bonus_timer_tick' is already a symbol`) —
   the store names a function and a word the same; the function keeps it.
5. **`retype` does not rewrite a literal-address `lea`** into the new name (`lea(0x0003CF24, a0)`
   stays literal); it rewrites casts and plain uses.
6. **The store dir's stale `.show.json`** fails the store-wide lint (above).
7. **The curator edits the installed skills mid-session** — reconcile `diff -rq
   .hermes/skills/<name> /opt/data/skills/<name>` both ways before editing them, and copy back
   after.

## The bar as it now stands (on `a3cf8880`, sources identical)

`check-reversec` 137 ok / 0 FAIL; `check-lowering-table` 17 ok; `check-citations` 15 ok;
`check-emutos-reversible` 18 ok (36.7 s of 120 s); `check-emutos-step` 18 ok;
`scripts/check-layers.sh` PASS; `git diff --stat a3cf8880 -- src/TheST.Machine` empty; the four
Rick Dangerous projects `./verify` equal (`body` 226 120 B, `unpacked` text 227 246 B, `rickdat`
text 99 730 B, `rickprg` text 162 B); the guide's citation check 17 files / 201 address tokens /
289 mentions / 2 unresolved (`0x077F00` ×2, #569); the store 181 names, sha256 `65772436…`.
`scripts/validate.sh` was not run: only project text (in `the-st-software`) and docs moved,
`src/TheST.Machine` untouched — the owner's standing ruling for analysis-only tickets.

## Next

**#556** — the Rick Dangerous shared structures and tables declared with evidence; its brief is
`docs/handoffs/the-st-556-shared-structs-and-tables.md`. The parallel comments-sized alternative is
**#595** (register-alias locals in the v2 emitter); **#597** stays open for the suffix ruling.
