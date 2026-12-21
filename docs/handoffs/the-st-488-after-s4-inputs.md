# #488 after-record — Rick Dangerous sitting 4 (S4): the inputs

> **Landing.** Docs-only: one docs commit on branch `488-rick-dangerous-s4` cut from `origin/main`
> **`179ffb67`** (the #483 S3 landing; sources identical to `0a04619e`, compiled-source tree sha256
> `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`). It moves `docs/`, `design/`
> and the repo skill `.hermes/skills/the-st-game-revival/` only — no `src/`, `tools/`, `tests/` or
> `*.sln` file, so `scripts/validate.sh` is not owed. Quick readings re-taken on the fresh
> `488-rick-dangerous-s4` worktree of `179ffb67` and equal the brief's expectations: `check-volume
> 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`,
> `check-probe 42`, `check-trace-diff 18` `ok`. No bless owed (analysis only, `src/TheST.Machine`
> untouched).
>
> Measurements, the ledger and the scratch driver live outside the-st:
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`, `analysis/s4-keys-title.json`,
> `work/s4-injector/` (driver, `scripts/*.json`, `results/*.json` + `.frames.csv`).

## What the witnesses returned

| witness | reading |
|---|---|
| `probe --rom roms/emutos-1.4/etos256uk.img --floppy 05a43357dff2f9ab.st --frames 1400 --no-digest --frames-csv --peek 1399:3AE16:4` | pc `e13ca2` (`_stop_until_interrupt`, EmuTOS) from frame 2 — the cracktro's `Crawcin` (TOS console read); `0x3AE16..0x3AE18` = `00` at frames 200/600/1100/1200/1300/1399: **no input, the body never starts** |
| `boot --floppy 05a43357dff2f9ab.st --frames 1300 --type t --type-frame 1250 --out boot-type` | `frames_to_desktop=never`, **`type_frame=never`, `type_bytes=0`, `g9=red`** — the harness's own state: `--type` is derived only once the desktop is up, and the title never reaches it |
| the title's ACIA ledger (scratch driver, `scripts/10-witness.json`, 2 380 frames) | 48 bytes, 4 reading PCs, 24 vector installs: `0xE082CA` ×1 (`F1`), `0xE00DC0` ×23 (EmuTOS `_int_acia 0xE00D14`; includes `14`/`94`), **`0x03AE68` ×16** (the game's `ikbd_isr` read at `0x3AE60`: `39 B9 FF×8 19 99 19 99 01 81`), **`0x03AEBE` ×8** (the read at `0x3AEB6`: `80 00 80 00 80 00 08 00`); run `07-port0` adds **`0x03AEA2` ×2** (the read at `0x3AE9A`: `08 00`) and `0x3AE16 = 08` |
| vector installs in the same ledger | `$70` ← `0x0003AEE6` (pc `0x03AEE6`, `vbl_install 0x3AEDA`); `$118` ← `0x0003AE4E` (pc `0x03AE36`, `ikbd_init 0x3AE2A`) |
| scancode `0x14` make / `0x94` break at 1300/1302 | read by TOS's handler (`0xE00DC0`) → `Crawcin` returns `0x74` → `d7 = -1` → the stub patches **`0x3E204 = 0x6606`, `0x3E130 = 0x6606`, `0x3E3D8 = 0x6606`** (peek at 1500) → the body runs |
| Space `0x39`/`0xB9` at 1600/1601 | `0x3AE18 = 0x39` → `0x3FA42 = 0x00FF`; `0x3FACE` = the alternate palette `0000 0222 0444 0555 0000 0222 0333 0111 0333 0111 0222 0333 0222 0333 0444 0555` (peek at 1620) |
| stick port 1 trigger `0x80` 1700–1703 | `0x3AE17 = 0x80` → the title loop leaves → `level_complete` (`0x3C33A = 1`) → `level_load` (`0x3D172 = 0`, `0x3C33E = 8`, `0x3C340 = 0x8B`) → **`level_briefing 0x3D1E0`** (the SELECT LEVEL screen is skipped while `*(u16*)0x3B4AE == 0`) |
| stick port 1 trigger `0x80` 2100–2103 | the briefing's `0x3D360` → `level_complete` → play: `0x3C33A = 1` at 2113 |
| stick port 1 right `0x08` 2200–2225 | `player_update_handler`'s read at `0x3DC80` → **`0x3C33E` 0x08 → 0x0A → 0x0C → … → 0x22** (+2 per call, one call every 2 frames); stops at 0x22 on release |
| P `0x19`/`0x99` at 2240, 2280 | `0x3AE18 = 0x19` → `0x3F978` → zero `0x3AE18` → the wait at `0x3F98C` → **`0x3C33E` frozen at 0x22** (2241–2280); the second P resumes |
| Esc `0x01`/`0x81` (run `06`, 2300, player standing) | `0x3AE18 = 0x01` → `0x3F968` → `palette_fade_out` 8 frames → the attract screen (`clear_screen_page`/`blit_strip_to_both_pages`/`draw_glyph` at 2309–2312) |
| level select down `0x02` 1950–1956 (run `03`, no Space) | `0x3B4AC` stayed 0: `0x3B4AE = 0` clamps the list (`level_intro_screen`'s bound) |
| project `./verify` (unchanged) | `equal: true`, 132 functions — the read sites are the body's own |

**The S4 witnessing split, said plainly**: the witnesses are the ACIA ledger's reading PCs and the
state words at frame boundaries, taken on a **scratch driver outside the-st**
(`work/s4-injector/`: the tree's `Machine`, `Controllers.Press/Release`, `Controllers.Stick` and
`MachineDebugger`/`InputView` — the same views the `keys` verb reads, emitting the `keys`-shaped
JSON). It is a measurement, not a landed instrument: the in-tree verb/option is **#490**, filed
this turn. The sharpest proof is the ledger: the game's own `ikbd_isr` reads the injected bytes at
`0x03AE68`/`0x03AEBE`/`0x03AEA2`, and the state moves only while those bytes sit in
`0x3AE16..0x3AE18`.

## The measurements that were new or corrected

- **The title blocks before the game starts.** The cracktro's `Crawcin` (TOS console read) sits at
  pc `e13ca2` from frame 2 and `0x3AE16..0x3AE18` stay `00`: the brief's workaround idea
  (`boot --type` scancodes) does not apply — `--type` is gated on `desktopFrames > 0` and its own
  run state reads `type_frame=never`, `type_bytes=0`. A keypress at the cracktro is the first
  injection any instrument must make.
- **The ledger's `readingPc` is the CPU's prefetch address at the read boundary**, not the
  instruction address: `0x3AE68` is the read at `0x3AE60` (6-byte `move.b abs.l,d0`), `0x3AEA2`
  the read at `0x3AE9A` and `0x3AEBE` the read at `0x3AEB6` (10-byte `move.b abs.l,abs.l`).
  Resolve the instruction from the project's statements, never by subtracting a constant.
- **The trainer `'t'` is input-driven** (corrects the brief's trap 3): the stub patches `0x6606` at
  `0x3E204`/`0x3E130`/`0x3E3D8` *because* `Crawcin` returned `0x74` (`cmp.b #$74,d0` at `0x15804`);
  measured — injecting scancode `0x14`/`0x94` at the cracktro sets the three words.
- **The flow is title → mission briefing → play**, not title → level select: `level_intro_screen
  0x3B4B2` tests `*(u16*)0x3B4AE` at `0x3B4C0` and returns without drawing while it is 0;
  `game_main` clears it (`0x3F826`) and `check_level_exit 0x3B698` raises it (0..3). With 0 the
  up/down bits clamp (`0x3B4AC` stayed 0 at a measured down injection).
- **`0x3C33A` is the player entity's type word**, not a "level complete flag": slot 1 of the entity
  array `0x3C2EE` (`0x3C33E`/`0x3C340` are its +4/+6 x/y); `level_complete 0x3DB9A` sets it to 1
  and `entities_clear 0x3C802` (called by `level_briefing` at `0x3D2A0`) clears it. (The store name
  `level_complete_flag` is a misnomer to revise when the naming pass next runs.)
- **The Space cheat is level-triggered** (`palette_cheat_toggle 0x3FA44` compares `0x3AE18` with
  `0x39` every call): a 1-frame make toggles once (`0x3FA42 = 0x00FF`), a held make would toggle
  per call. `0x3AE18` is zeroed after `P` (`0x3F984`, `0x3F996`) and not after Esc.
- **The read sites** (from `statements.c`, verified equal to the body): `player_update_handler
  0x3DC80` (bit 2 `0x3DCE2` left, bit 3 `0x3DCFE` right, bits 0/1 up/down, bit 7 trigger/jump);
  `level_intro_screen 0x3B52A`/`0x3B53E`/`0x3B560` (7 confirm, 0 up, 1 down, bound `0x3B4AE`);
  `level_briefing 0x3D360` (7); `enter_high_score 0x3ACAC` (7, 2, 3, 0, 1); `game_main 0x3F86C`/
  `0x3F9F0` and `title_screen_loop 0x3FB06`/`0x3FB34` (7); `game_main 0x3F968` (Esc `0x3AE18 == 1`),
  `0x3F978`/`0x3F98C` (P `== 0x19`); `palette_cheat_toggle 0x3FA44` (Space `== 0x39`).

## What was filed and where the campaign stands

- **#490** — `analysis-cli: inject raw IKBD traffic on a floppy boot and log the ACIA ledger (the S4
  input instrument)`: the verb/option shape, the `keys`-shaped output, a harness check row with a
  literal fixture, and the measured witness row (this sitting's table) in the body.
- **#478** (S5, the rebuild) claimed; its brief written beside this record:
  `docs/handoffs/the-st-478-rick-dangerous-s5.md`.
- `the-st-488-rick-dangerous-s4.md` rewritten as the closing state of S4; `the-st-477-rick-dangerous.md`
  updated to closing state through S4 (next #478, residue table extended with #490).
- **Skill** (`.hermes/skills/the-st-game-revival/`, mirrored to the profile copy): `SKILL.md`
  (S4 paragraph, step 9 rewritten, five new trap rows), `references/process.md` §4.3 (the inputs:
  what the tree's instruments do, the scratch driver's recipe, the measured chain), `references/formats.md`
  §5.6 rewritten (the three reads with their ledger PCs, the readers table, the flow, the limits),
  `references/witnesses.md` (the S4 table), `references/tooling-gaps.md` (#490 row + the scratch
  driver as the workaround). The two profile-copy hunks missing from the repo copy (the landing rule
  and the batch-route note) were brought over.
- **Repository docs**: `design/game-revival.md` — header (S4), §3 map (S4 landed, S5 brief named),
  §4.5 the inputs, §5 register (#490), §6 formats (the input storage and read sites), §7 reading
  list.

## State left on (for the next sitting)

- `origin/main` after this landing = the S4 docs commit on top of `179ffb67`; the source tree is
  unchanged (`b67dd0fb…`). Next brief: `docs/handoffs/the-st-478-rick-dangerous-s5.md` (#478).
- Project: `/opt/data/the-st-analysis/rick-dangerous/` — `analysis/s4-inputs.md`,
  `analysis/s4-keys-title.json`, `work/s4-injector/` (driver, scripts, results). The body project
  is unchanged (`./verify` `equal: true`, 132 functions).

## Unresolved (recorded, not papered over)

1. The in-tree instrument (#490) — every live number above came from the scratch driver.
2. `enter_high_score` (name-entry navigation) and the level-list up/down branches are attributed
   from the reversible C only (no live run reached a game over, and the level select is skipped
   while `0x3B4AE = 0`).
3. Esc `0x01` while the player was **falling** did not restart (runs `10`/`11`: make at 2300/2320,
   player at y 0x82–0xAE, x +3/frame) while the same make restarted with the player standing (run
   `06`). The C's path (`0x3F93A` → `0x3F968` needs `0 < x < 0xE8`) is satisfied in both; not
   diagnosed.
4. After the second P (resume) with the stick at `0x00` the player began moving right and falling
   (x +3/frame) — the resume path (`0x3F996` → `0x3F8BA`) entered a state the stick does not
   explain. Recorded for S6.
5. The scratch driver's `StopWhen` read-site probe is **not** a witness: the engine offers the
   condition only at some boundaries (0 hits for a site the game executes every frame); no claim
   above rests on it.
6. The witness is on the owner's `.st` under **EmuTOS 1.4** (the tree has no TOS 1.62 image); the
   rebuilt-image witness is S5 (#478).

## Traps that were real

1. **The title blocks in the cracktro.** `probe` alone never reaches the game (`pc e13ca2` from
   frame 2); `boot --type` reports `type_frame=never` because it waits for the desktop. Check the
   instrument's own state before claiming an injection.
2. **`readingPc` is the prefetch PC**, 2–6 bytes past the reading instruction (`0x3AE68` for
   `0x3AE60`); map it to the instruction through `statements.c`.
3. **The brief's trap 3 was wrong**: the trainer `'t'` is input-driven (the stub applies the
   patches because `Crawcin` returned `0x74`), measured by injecting `0x14`/`0x94`.
4. **The level select is skipped while `0x3B4AE = 0`**; the flow is title → briefing → play.
5. **`0x3C33A` is the player entity's type word** (slot 1 at `0x3C2EE`), set by `level_complete`
   and cleared by `level_briefing`'s `entities_clear`.
6. **A `StopWhen` break condition re-fires at the same boundary** unless the hit is deduplicated per
   (frame, pc), and the engine offers it only at some boundaries — not a witness.
7. **The scratch driver overwrote its own script** when `out` equalled the script path (the first
   runs); scripts and results now live in `scripts/` and `results/` and `out` is a second argument.
