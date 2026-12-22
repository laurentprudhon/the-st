# #496 — Rick Dangerous sitting 6 (S6): the guide — closed

> **Executed and landed 2026-12-21.** S6 landed on `origin/main` **`7ba0288c`** (the #478 S5
> landing) as one docs commit on branch `496-rick-dangerous-s6`, merged into main as
> `Merge #496: …` (PR **#499**). Docs-only: sources identical to `7ba0288c`
> (`git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` =
> `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on both sides), so
> `scripts/validate.sh` was **not owed and not run**; `src/TheST.Machine` untouched; no bless
> owed. The record is `docs/handoffs/the-st-496-after-s6-the-guide.md`.
>
> **The product — the guide — lives outside `the-st`:**
> `/opt/data/the-st-analysis/rick-dangerous/guide/` — `README.md` + `01-boot-and-memory-map.md`,
> `02-main-loop-and-screen-flow.md`, `03-level-and-map-formats.md`, `04-entities.md`,
> `05-scoring-timer-lives-highscores.md`, `06-input-and-cheats.md`, `07-sound-and-music.md`,
> `08-graphics.md`, `09-copy-protection.md`, `10-open-questions.md` (**11 files, 1 451 lines**);
> its scratch citation checker `work/guide-citations.py` prints **address tokens 1 659,
> name+address pairs 517, symbol mentions 83, unresolved 0** (`analysis/s6-guide-citations.txt`).
>
> **Do not re-execute S6.** The next sitting is **#498 (S7, the campaign screen)** — brief
> `docs/handoffs/the-st-498-rick-dangerous-s7.md`. Parallel: **#490**, **#479**,
> **#485/#486/#487**.

## What the tree now hands you (S6 landed, above `7ba0288c`)

- **The guide** (outside `the-st`, per the campaign rule): 11 chapters, every claim cited to the
  reversible C — function + address (`statements.c`), declaration + address
  (`decl/declarations.c`), data-vocabulary name + address (the store), or bare address — and
  marked *(static)* or *(measured)* with its run named. Body addresses at base `0x00CB04`
  (file offset in `work/body-015C5A.bin` = address − `0xCB04`); loader addresses (`RICK.DAT`
  loader, base `0x0157D4`) named as such.
- **The citation witness**: `work/guide-citations.py` (scratch, no ticket) — reads the guide,
  resolves every address token against `statements.c` literals / declared blob ranges /
  unpacked or `RICK.PRG` projects / the S4-S6 ledger PCs (from `analysis/s4-keys-title.json`
  and `work/s4-injector/results/*.json`), every `name 0x…` pair against the project/store
  address, every backticked symbol against the C or store vocabulary; the one retracted name
  quoted (`level_complete_flag`) is allow-listed as a retraction. Summary in
  `analysis/s6-guide-citations.txt`.
- **S6's own measurement** (`work/s4-injector/scripts/s6-pause.json` → `results/s6-pause.json`
  + `.frames.csv`, scratch driver from S4, EmuTOS 1.4): the P pause leaves the pending death
  request `0x3DB1A` set (`0x00FF` at frame 2241), the first resumed player update takes it
  (`0x3DB04 = 0xFF` at 2281, death animation `0x3C33C = 3`, x +3/call), so Esc during the
  death animation is never tested (`game_main` 0x03F932 branch) — S4's items 1 and 2 are one
  mechanism.
- **The store** (`/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`, **181
  names**, `--lint` clean, `./verify` `equal: true`): `level_complete_flag` revised to
  `player_type_word` (`0x3C33A`, the player entity's type word), `score_state`'s "name lengths"
  evidence corrected (the three HUD counters `0x3CF16` bullets / `0x3CF18` dynamite /
  `0x3CF1A` lives), `spawn_records` (`0x39DD0`) added.
- **The corrected formats** (in the guide; skill `formats.md` brought in line): the level list
  has a **fifth record** at `0x3D15E` (epilogue `LONDON`); the handler table `0x3C6CC` has
  **74 entries** (24–73 → `0x3ED48`, 74 → `level_script_step 0x3D442`); `POOKY999` at name
  entry sets the level-select enable `0x3B4B0` (and `level_intro_screen` requires `0x3B4B0`
  **and** `0x3B4AE`); the three HUD counters and the three trainer patch sites coincide.
- **Process**: `design/game-revival.md` (§4.7, §5 register, §6 formats, §7 reading list, §2
  row 13), `.hermes/skills/the-st-game-revival/` (SKILL.md + `references/{process,formats,
  witnesses}.md`) and its profile copy `/opt/data/skills/the-st-game-revival/` — `diff -rq`
  clean.
- **Witnesses saved**: `analysis/s6-verify.json` (`equal: true`, 132 functions),
  `analysis/s6-session-lint.json` (181 names, clean), `analysis/s6-guide-citations.txt`.
- **Quick readings re-taken on the fresh `496-rick-dangerous-s6` worktree of `7ba0288c`**:
  `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
  `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok`.

## Residue (not S6's — whose ticket)

| residue | ticket |
|---|---|
| S7 — the campaign screen: re-read `design/game-revival.md` + the skill against what S1–S6 actually did; reconcile the skill copies; write the closing record; rewrite `the-st-477-rick-dangerous.md`; close #477 with the graded table | **#498** — brief `docs/handoffs/the-st-498-rick-dangerous-s7.md` (assigned) |
| raw IKBD injection on a floppy boot + the `keys`-shaped ledger + a check row; and a live run of `enter_high_score`, the level-select screen and the epilogue (S6 static-only) | **#490** (assigned) |
| `analysis-cli depack` (the Medway packer decoder in the tree) + `check-depack` + `validate.sh` row | **#479** (assigned) |
| 8-px row-interleaved plane-byte tiles; unmasked longword sprite frames; PSG tracker + real SNDH player (the sound engine stays static-only until then) | **#485**, **#486**, **#487** (filed by S3, assigned) |
| the guide is static + S4/S6 scratch-driver measurements under EmuTOS 1.4 (no TOS 1.62 image in the tree); no listening test | recorded in the S6 record and `guide/10` §10.6–§10.7 |

## Sources of record

- `docs/handoffs/the-st-496-after-s6-the-guide.md` — the record.
- `/opt/data/the-st-analysis/rick-dangerous/guide/` — the guide (11 files); `analysis/s6-*.json`,
  `analysis/s6-guide-citations.txt`; `work/guide-citations.py`;
  `work/s4-injector/scripts/s6-pause.json` + `results/s6-pause.json(.frames.csv)`.
- `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` — the store (181 names).
- `design/game-revival.md` §4.7; `.hermes/skills/the-st-game-revival/` SKILL.md + references.
