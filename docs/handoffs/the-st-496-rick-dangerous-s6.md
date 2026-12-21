# #496 — Rick Dangerous sitting 6 (S6): the guide — the mechanics document cited into the reversible C

> **Brief for the next sitting of the #477 campaign — slice S6.** Written 2026-12-21 on
> `origin/main` at the #478 S5 landing (the S5 code `b169eac5`, cut from `c068f707`; one docs
> commit sits above it). S5's record is `docs/handoffs/the-st-478-after-s5-the-rebuild.md` and
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md`.
>
> **This sitting takes slice S6 only** (#477 body, D5): a full explanation of how the title works —
> mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer,
> controls — in the project's docs, **each claim cited to the reversible C** (a function name with
> its address, from `src/statements.c`), and the review witness that every citation resolves. The
> guide lives outside `the-st` (the owner's images and derived game code never enter the repo);
> the repo side of the sitting is the record, the closing briefs, the process/skill update and
> the next ticket. S7 (the campaign screen: re-read design/skill against what the sessions did,
> close #477) follows. Parallel alternatives are **#490** (raw IKBD injection on a floppy boot),
> **#479** (`depack`), **#485/#486/#487** (the S3 asset decoders).

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-496; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 496-rick-dangerous-s6 /opt/data/the-st-wt/496-rick-dangerous-s6 origin/main
cd /opt/data/the-st-wt/496-rick-dangerous-s6
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff check-rebuild; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (re-taken on `b169eac5`):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
check-rebuild      39 ok
```

`check-probe` ~25 s; the others are sub-second. **If this sitting lands docs only** (the guide
lives outside the-st), `scripts/validate.sh` is not owed: say so in the record and prove the
sources did not move (`git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` on both
sides). **The rules the campaign runs on** (`design/game-revival.md` §1, skill
`the-st-game-revival`): `src/TheST.Machine` untouched; the owner's images and derived game code
never enter `the-st`; no circumvention; the process is the deliverable (update
`design/game-revival.md` + the skill, file what the sitting hits, write the record and the next
ticket + brief).

## 1. What the tree and the project hand you (measured on `b169eac5`)

| fact | value |
|---|---|
| the project (outside the-st) | `/opt/data/the-st-analysis/rick-dangerous/`: `project/` (`RICK.PRG`, base `0x0001C000`, `./verify` `equal: true`), `work/rickdat-project/` (packed `RICK.DAT`, base `0x0157D4`, `equal: true`), `work/unpacked-project/` (`rick-unpacked.prg`, 227 278 B, `equal: true`), `work/body-project/` (the game body, 226 120 B at base `0x00CB04`, 132 placed functions, 4 563 statements, 129 recovered, 17 640 code bytes, 208 480 data bytes, `equal: true`) |
| the body project's C | `work/body-project/decl/declarations.c` + `src/statements.c` — 93 functions and 11 `d_` blobs renamed in S2, 1 516 / 3 034 / 15 statements (tier 1/2/3), 15 sugar sites (`game_main 0x3F816` GEMDOS Super + 12 machine idioms, S2 table) |
| the session store | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` — 180 names (functions/data/variables/traps/structs/labels), `--lint` clean at S3; S4 recorded one misnomer to revise: `level_complete_flag` for `0x3C33A` is the player entity's type word (slot 1 of `0x3C2EE`), set by `level_complete 0x3DB9A`, cleared by `entities_clear 0x3C802` |
| the measurements | `analysis/s1-unpack.md` (unpack, base, stub), `analysis/s2-reversible-c.md` (body project, seeds, naming), `analysis/s3-assets.md` (asset map, raw slices in `work/body-project/assets/raw/`, screens/sound in `work/body-project/assets/`), `analysis/s4-inputs.md` (the live title: ledger, read sites, flow), `analysis/s5-rebuild.md` (the rebuilt image is byte-identical to the owner's, `05a43357…f580`) |
| the asset shapes | skill `formats.md` §5.1–§5.5: screens/palettes (`0x15BDA`, `0x32BDA`/`0x33FDA`/`0x353DA`, palettes `0x3FA8E`/`0x3FAAE`/`0x3FACE`), 8×8 tiles (`font_8x8 0xCC0A`, `tiles_level_a/b 0xEC0A`/`0x10C0A`, 32 B = 8 rows × 4 plane bytes), `macro_tile_table 0x14BDA` (4×4 tile-index blocks, `byte<<4`), 47 sub-screen maps `0x12C0A` via 47 records `0x3920C` chained from `level_defs 0x3D10E`, collision masks `0x3BB0A`/`0x3BC0A`, entity frames `0x1DBDA` (256 × 336 B, 32×21 px, four big-endian plane longs per row), animation lists `0x38782`, type records `0x39920` (75 × 16 B, 71 non-empty), spawn records `0x39DD0` (523 × 6 B), high-score table `0x3AA12` (8 × 0x1E B), sound driver `0x367FC..0x38782` (8 070 B) with its tables (`0x36AF4` channel table 29×8, `0x3730C` 84 note periods, `0x373B8` timer-A PSG table 3×1 024, `0x37FB8` 9×10 instruments, `0x38012` 20×13 effects, `0x3851E` 9×6 songs, `0x38554` 408 B song streams, `0x386EC` 51 note offsets, `0x38752` 6×8 envelopes, timer effect streams `0x3FB72`/`0x418DE`/`0x42994`) |
| the input read sites | `formats.md` §5.6 and `analysis/s4-inputs.md`: `ikbd_init 0x3AE1A`, `ikbd_isr 0x3AE4E` (reads at `0x3AE60`/`0x3AE9A`/`0x3AEB6` → `0x3AE18`/`0x3AE16`/`0x3AE17`), readers `player_update_handler 0x3DC80`, `level_intro_screen 0x3B4B2` (bound `0x3B4AE` skips the select screen on a fresh boot), `level_briefing 0x3D1E0` (`0x3D360`), `enter_high_score 0x3ABB8`, `game_main 0x3F816` (`0x3F968` Esc, `0x3F978`/`0x3F98C` P), `title_screen_loop 0x3FB06`, `palette_cheat_toggle 0x3FA44`; the trainer `'t'` is input-driven (`Crawcin` → `cmp.b #$74` at `0x15804` → the stub patches `0x6606` at `0x3E204`/`0x3E130`/`0x3E3D8`) |
| the flow measured live (S4, scratch driver) | cracktro text (`0x015864`, TOS console) → `'t'` → trainer patches → title loop → attract screen → trigger (`0x80`) → `level_briefing` → trigger → play (`0x3C33A = 1`, `0x3C33E = 8`, `0x3C340 = 0x8B`); right `0x08` → `0x3C33E` +2 per call; P freezes/resumes (`0x3F978`/`0x3F98C`); Esc `0x01` → attract (measured standing) |
| the missing instrument | **#490** — no in-tree CLI verb injects raw IKBD traffic into a floppy boot; S4 measured on the scratch driver `work/s4-injector/` (not a landed instrument) |
| what the tree proves about the image | `analysis-cli rebuild` reproduces the owner's image byte-identically (`05a43357…f580`) from `work/rickdat-project/` + `project/` (`rebuild` verb, `VolumeWriter`, `StWriter`, `check-rebuild` 39 `ok` — S5, #478) |

## 2. This sitting's ask — S6 (#477 body, D5)

1. **The guide** — a mechanics document in the project (`/opt/data/the-st-analysis/rick-dangerous/`:
   e.g. `guide/` or `analysis/s6-guide.md`, your call; multi-file if it stays readable), covering
   the title end to end:
   - **memory map and boot chain**: the volume's 4 files, the loader `RICK.PRG`/`AUTO/RICK.PRG`
     (`0x15804` `Crawcin`, the 100-byte stub at `0x015838` → `0x00077F00`), the body copy
     (`0xDCD2` longs from `0x015C5A` → `0x00CB04`, entry `0x00CC04`), the body's header/pointer
     table (`0xCB04` self, `0x78000` screen, `0xCC04` entry, `0x38238`, `0x44E3C`) and the
     cracktro/trainer path.
   - **main loop and screen flow**: `game_entry`/`game_main 0x3F816`, `title_screen_loop
     0x3FB06`, the attract screen, `level_briefing 0x3D1E0`, `level_intro_screen 0x3B4B2`,
     `level_complete 0x3DB9A`, `enter_high_score 0x3ABB8`, `level_load`, game over / lives, Esc
     and P.
   - **level and map formats**: `level_defs 0x3D10E` (4 × 20 B), the 47 sub-screen records
     `0x3920C`, the 47 maps `0x12C0A`, `macro_tile_table 0x14BDA`, tilesets `0xEC0A`/`0x10C0A`,
     collision masks `0x3BB0A`/`0x3BC0A` (`tile_collision_test 0x3E95C`), tileset selection
     (`level_setup 0x3B5AE`), `draw_tilemap 0x3B978`, `render_map_buffer 0x3BA14`.
   - **entities**: type table `0x39920`, dispatch table `0x3C6CC` (25 handler pointers,
     `0xFFFF` sentinel), `init_object_from_type 0x3B32E`, animation lists `0x38782`,
     `entity_dispatch_draw 0x3CC1E`, spawn records `0x39DD0`, the four `lea a2`/`jsr (a2)`
     callbacks (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32`), the player's
     `player_update_handler 0x3DC32` and the entity array `0x3C2EE` (slot 1 = player, type word
     `0x3C33A`, `+4`/`+6` = `0x3C33E`/`0x3C340`).
   - **scoring, timer, lives, high scores**: the high-score table `0x3AA12` and its text,
     `score_state`, the timer/lives counters the C names.
   - **input and cheat**: `formats.md` §5.6 — the three IKBD reads, `0x3AE16..18`, every reader
     and bit, the Space palette cheat (`0x3FA42`, `0x3FACE`), the trainer `0x6606` patches.
   - **sound and music**: `sound_timer_install 0x36BF2` (`$134` ← `0x36C0E`), `sound_play
     0x368BA`, `sound_tick 0x369F8`, the tracker (`sound_step_channel 0x36E18`,
     `sound_track_command 0x36F2E`), the 29-entry channel table, the 9 songs, instruments,
     effects, envelopes, timer-A PSG table — static from the C and the tables (no in-tree player:
     #487).
   - **graphics**: the two screen pages, `draw_title_logo 0x3FB46`, `blit_strip_to_both_pages
     0x367DA`, `palette_upload 0x3AF68`, fades `0x3AF80`/`0x3AFEA`, `video_init 0x3FA2C`, the
     glyph/string drawers `0x3B0CE`/`0x3B052`/`0x3B032`.
   - **the copy-protection disposition**: the `.stx` is documented as a fact, never bypassed
     (`formats.md` §2) — one paragraph in the guide, citing the S1 record.
2. **Every claim cited to the reversible C**: a function name with its address (from
   `work/body-project/src/statements.c`, or a declaration from `decl/declarations.c`) and, for a
   constant, its address (`0x…`). No unattributed claim: where only the C supports it, say so;
   where a live measurement supports it, cite the S4 measurement and name the scratch driver.
3. **The review witness**: a scratch script outside the-st (e.g. `work/guide-citations.py`) that
   extracts every `0xXXXXXX` / function-name citation in the guide and checks it resolves in
   `work/body-project/src/statements.c` + `decl/declarations.c` (a name or address present, and
   the address the project places it at), and prints a count of citations / unresolved (0).
   Quote its summary in the record; keep the script under `work/` (no ticket: a scratch
   checker).
4. **The record** — `docs/handoffs/the-st-496-after-s6-the-guide.md` (witnesses table with the
   guide's file list and the citation checker's summary, what was corrected or found beside the
   ticket, traps, the bar, the standing of the S4 unresolved items), the closing state of
   `the-st-496-rick-dangerous-s6.md`, the campaign brief `the-st-477-rick-dangerous.md` updated to
   closing state through S6, **S7's ticket filed, claimed and briefed**
   (`docs/handoffs/the-st-<n>-rick-dangerous-s7.md`), `design/game-revival.md` §4.7 + §5/§6/§7,
   and `.hermes/skills/the-st-game-revival/` reconciled with its profile copy
   (`/opt/data/skills/the-st-game-revival/`) and updated (§5's guide bullet, the guide's
   citation rule, `witnesses.md`).
5. **The unresolved S4 items**, each settled by reading the C or explicitly recorded as still
   unresolved in the guide: Esc during a fall (runs 10/11) vs standing (run 06); the movement
   after the second P (run 10); `enter_high_score` and the level-list branches (static-only for
   now, #490 will reach them); the store misnomer `level_complete_flag` → the player entity's
   type word (if revised in the store, `session --lint` clean and `./verify` re-run).
6. **Deliverable shape**: the guide is the sitting's product; nothing derived from the game may
   enter `the-st` (the repo carries the record, briefs, design/skill rows and a pointer to the
   guide's path). If the sitting lands docs only, prove the sources unmoved and say
   `scripts/validate.sh` is not owed.

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.
- Docs-only landing: `git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` equal on
  the base and the docs commit; the quick readings re-taken on the fresh worktree (the eight
  counts above, `check-rebuild 39` included); `scripts/validate.sh` not owed/not run — say so.
- If any source moves: both builds 0/0, harness project build 0/0, `scripts/check-layers.sh` PASS
  (16 `   ok`), affected checks green with their own counts, `scripts/validate.sh` PASS with a
  stamp on the clean committed tree (own `TMPDIR`, no sibling harness; G8 is the box's reading —
  quote the series and the parent alone).
- Machine readings unmoved against the header sha unless a machine change is owned (it is not):
  corpus `317 500 / 317 500`; folds (Debug `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…`
  desktop 1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) /
  `166b6399…` (218 858); `G8_BUDGET` 11.50, `G8_SLACK` 0.6 — **no bless is owed** (no machine
  change).
- Project side stays outside `the-st`; both projects' `./verify` `equal: true` on the tree you
  quote; the guide's citation checker prints 0 unresolved over its own count.
- Commit messages through `-F <file>`, never `-m` with backticks; check `git show --stat HEAD`
  after every commit; the record and briefs in one docs commit; the merge through the REST merge
  payload with `commit_title`; the ticket closed with the graded table.

## 4. Traps

1. **Static-only is not measured.** No live run reached a game over or the level select (S4:
   `0x3B4AE = 0` skips it, #490's driver reached play only). Say in the guide which claims are
   from the reversible C alone and which were measured live; do not dress a static reading as a
   measurement.
2. **The S4 numbers came from a scratch driver outside the-st** (`work/s4-injector/`, #490). Cite
   them as S4's measurements; they are not a landed instrument.
3. **Addresses are body addresses at base `0x00CB04`**; the body file offset = address − `0xCB04`.
   The `RICK.PRG`/`RICK.DAT`/unpacked projects have their own bases (`0x0001C000`, `0x0157D4`) —
   never mix a loader address with a body address.
4. **`0x3C33A` is the player entity's type word**, not a level-complete flag (S4's correction);
   the store still carries the old name.
5. **The cracktro is TOS console text** (`Cconws` of the string at `0x015864`), not a bitmap;
   the trainer `'t'` is input-driven (`Crawcin` `0x15804`), not automatic.
6. **The sound engine has no in-tree player** (#487): music claims are static from the C and
   the tables; the `assets sndh` round trip is a container witness, not playability.
7. **The `.stx` is the protected original, not the target**; protection is recorded as a fact,
   never bypassed.
8. **A rename in the store does not touch the bytes**: edit `decl/declarations.c` +
   `src/statements.c` only when renaming the project; re-run `./verify` (`equal: true`) after
   every edit, and `session --lint` must stay clean.
9. **A sibling writes `origin/main` too**: `git fetch` before writing and again immediately before
   pushing; a rejected docs push is usually a sibling's copy of the same file.
10. **Every count is from its own run**; a check's `ok` count is a property of its own source
    (`check-rebuild 39` from its own run on the fresh worktree).

## 5. Reading list

- **#477** body (campaign, D5 the guide); **#496** body (this ticket); **#477**'s brief
  `docs/handoffs/the-st-477-rick-dangerous.md`; the records
  `the-st-477-after-s1-the-unpack.md`, `the-st-480-after-s2-reversible-c.md`,
  `the-st-483-after-s3-assets.md`, `the-st-488-after-s4-inputs.md`,
  `the-st-478-after-s5-the-rebuild.md`.
- `design/game-revival.md` §2 (the pipeline), §4.1–4.6 (the measurements), §5 (the register), §6
  (formats), §7 (reading list).
- `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/process.md` §4.1–§4.4/§5,
  `formats.md` §1/§3/§4/§5/§7, `witnesses.md`, `tooling-gaps.md`).
- Project: `/opt/data/the-st-analysis/rick-dangerous/`: `work/body-project/src/statements.c`
  and `decl/declarations.c` (the citation source), `analysis/s1-unpack.md` … `analysis/s5-rebuild.md`,
  the session store `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`.
- Skills: `the-st-handoffs`, `the-st-analysis-toolchain`, `the-st-disk-analysis`,
  `the-st-machine-debugging`.
