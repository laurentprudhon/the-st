# #488 — Rick Dangerous sitting 4 (S4): the inputs — closed

> **Executed and closed.** S4 landed as a docs-only commit on `origin/main` `179ffb67` (the #483
> S3 landing; sources identical to `0a04619e`, compiled-source tree sha256
> `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`): the record is
> `docs/handoffs/the-st-488-after-s4-inputs.md`, the measurements
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md` (ledger
> `analysis/s4-keys-title.json`, scratch driver `work/s4-injector/`). Quick readings re-taken on
> `179ffb67`: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
> `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok`. No bless owed.
>
> **Do not re-execute S4.** Its one missing instrument is filed as **#490**; the next sitting is
> **#478 (S5, the rebuild)** — brief `docs/handoffs/the-st-478-rick-dangerous-s5.md`.

## What the tree now hands you (S4 landed, on `179ffb67`)

- **The title blocks before the game starts**: on the owner's `05a43357…st` under
  `roms/emutos-1.4/etos256uk.img` the cracktro's `Crawcin` sits at pc `e13ca2`
  (`_stop_until_interrupt`) from frame 2 and `0x3AE16..0x3AE18` stay `00`; `boot --floppy --type`
  reports `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0`. A keypress at the
  cracktro is the first injection any instrument must make.
- **The input storage and read sites** (`formats.md` §5.6, `process.md` §4.3): `ikbd_init 0x3AE1A`
  sends `$12`/`$14` and installs `$118` → `ikbd_isr 0x3AE4E`, which reads `$FFFC02` at `0x3AE60`
  (ledger pc `0x3AE68`), `0x3AE9A` (`0x3AEA2`) and `0x3AEB6` (`0x3AEBE`) → `0x3AE18` scancode /
  `0x3AE16` port-0 record / `0x3AE17` port-1 record; readers: `player_update_handler 0x3DC80`,
  `level_intro_screen 0x3B52A/0x3B53E/0x3B560`, `level_briefing 0x3D360`, `enter_high_score 0x3ACAC`,
  `game_main 0x3F86C/0x3F968/0x3F978/0x3F98C/0x3F9F0`, `title_screen_loop 0x3FB06/0x3FB34`,
  `palette_cheat_toggle 0x3FA44`.
- **The measured chain** (scratch driver `work/s4-injector/`, `keys`-shaped ledger
  `analysis/s4-keys-title.json`): `'t'` scancode `0x14`/`0x94` at the cracktro → trainer `0x6606`
  at `0x3E204`/`0x3E130`/`0x3E3D8`; Space `0x39` → `0x3FA42 = 0x00FF` + alternate palette; stick
  port 1 trigger `0x80` → briefing (`0x3B4AE = 0` skips the level select) → play (`0x3C33A = 1`);
  right `0x08` → `0x3C33E` +2 per call; P `0x19` → frozen, P again resumes; Esc `0x01` → attract
  screen (while standing).
- **The in-tree instrument is missing** (**#490**): no CLI verb injects raw IKBD traffic into a
  floppy boot; S4 measured on a scratch driver outside the-st.

## Residue (not S4's — whose ticket)

| residue | ticket |
|---|---|
| raw IKBD injection on a floppy boot + the `keys`-shaped ledger + a check row | **#490** (filed by S4; body carries the witness row) |
| `enter_high_score` and the level-list up/down branches: static-only attribution (no live run reached a game over; the select screen is skipped while `0x3B4AE = 0`) | #490's run will reach them; S6 documents them |
| Esc `0x01` during a fall did not restart (runs 10/11) while standing it did (run 06); after the second P the player moved without input | recorded in the S4 record; S6 (the guide) |
| the store name `level_complete_flag` for `0x3C33A` is a misnomer — it is the player entity's type word (slot 1 of `0x3C2EE`) | revise at the next naming pass (S6) |
| S5 the rebuild (FAT12 writer, `.st` encoder, `rebuild`, `check-rebuild`) | **#478** — brief `docs/handoffs/the-st-478-rick-dangerous-s5.md` |
| `analysis-cli depack` (S1 residue); the S3 decoders #485/#486/#487 | **#479**, **#485**, **#486**, **#487** |
| S6 the guide, S7 the campaign screen | named in #477 |

## Sources of record

- `docs/handoffs/the-st-488-after-s4-inputs.md` — the S4 after-record.
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md` — the measurements, the ledger,
  the read-site table and the unresolved list.
- `design/game-revival.md` §4.5, §5, §6; `.hermes/skills/the-st-game-revival/` (`SKILL.md`,
  `references/{process,formats,witnesses,tooling-gaps}.md`).
