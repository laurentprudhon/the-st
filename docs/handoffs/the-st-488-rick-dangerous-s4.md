# #488 — Rick Dangerous sitting 4 (S4): the inputs — the key map against the live machine

> **Brief for the next sitting of the #477 campaign — slice S4.** Written 2026-12-21 on
> `origin/main` **`0a04619e`** (the S3 landing; sources identical to `dfe5d75a`, compiled-source
> tree sha256 `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`). S3's measurements
> are `docs/handoffs/the-st-483-after-s3-assets.md` and
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md`.
>
> **This sitting takes slice S4 only** (#477 body): the inputs — the key map resolved against the
> live machine and the game's own read sites. Slices S5–S7 are the next tickets. The parallel
> alternatives are **#478** (the rebuild — S5), **#479** (`analysis-cli depack` — S1 residue) and
> the asset-decoder tickets **#485/#486/#487** (S3 filings). The sitting that lands a slice files
> the next ticket and its brief, claims it (`gh issue edit <n> --add-assignee @me`) and writes its
> record.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-488; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 488-rick-dangerous-s4 /opt/data/the-st-wt/488-rick-dangerous-s4 origin/main
cd /opt/data/the-st-wt/488-rick-dangerous-s4
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected readings (re-taken on `0a04619e`):

```
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-assets       54 ok
check-probe        42 ok
check-trace-diff   18 ok
```

`check-input-map` boots EmuTOS and is not a quick reading; `check-probe` ~25 s; the others are
sub-second. **The rules this campaign runs on** (`design/game-revival.md` §1, skill
`the-st-game-revival`): analysis/instrumentation only (`src/TheST.Machine` untouched); owner's
images and derived game code never enter `the-st` (project in
`/opt/data/the-st-analysis/rick-dangerous/`); no circumvention; the process is the deliverable
(update `design/game-revival.md` + the skill, file the missing tooling hit, write the record and
the next ticket + brief).

## 1. What the tree hands you (measured in S3 on `0a04619e`)

| fact | value |
|---|---|
| game body | `work/body-015C5A.bin`, 226 120 B, sha256 `e4afba32…`, base `0x00CB04`, entry `0x00CC04`; project `work/body-project/` (`init --rom … --base 0x00cb04 --symbols work/body-seeds3.sym`, 132 placed functions, `./verify` `equal: true`) |
| IKBD init | `ikbd_init 0x3AE1A`: sends `$12` (mouse off) and `$14` (joystick event reporting) via `ikbd_send 0x3AE3A` (`$FFFC00` status bit 1, data `$FFFC02`); installs vector `$118` → `ikbd_isr 0x3AE4E` (`move.l #$0003AE4E,$00000118`) |
| the handler | `ikbd_isr 0x3AE4E` reads `$FFFC02` at `0x3AE60` (normal), `0x3AE9A` (after `$FE`), `0x3AEB6` (after `$FF`); state bytes `0x3AED2` / `0x3AED4`; `$FE` = joystick port 0 header → next byte into `0x3AE16`; `$FF` = port 1 header → next byte into `0x3AE17`; any other byte (keyboard scancode, make or break bit 7) → `0x3AE18` (`key_code`); acks MFP ISRB bit 6 (`$FFFA11`) |
| record shape | `Controllers.cs`: `Stick0Header = 0xFE`, `Stick1Header = 0xFF`, `Trigger = 0x80`; status byte = `(stick & 0x0F) \| (trigger ? 0x80 : 0)` |
| the player's read site | `player_update_handler 0x3DC32` reads `0x3AE17` (0x3DC80): bits 2/3 = left/right, bits 0/1 = down/up, bit 7 = trigger (`& 0x81 == 0x81` test at 0x3DC8C); it is the **joystick port 1 record**, not a scancode |
| the menu read sites | `level_intro_screen 0x3B4B2`: `0x3AE17` bit 7 (confirm/leave), bits 0/1 (up/down the level list); `enter_high_score 0x3ABB8`: `0x3AE17` bits 7/2/3/0/1 (fire, left/right/up/down the name grid); wait loops test bit 7 of `0x3AE17` at `0x3F86C`, `0x3F9F0`, `0x3FB06`, `0x3FB34`, `0x3D360` |
| the scancode read sites | `game_main 0x3F816`: `0x3AE18 == 0x01` (Esc, at 0x3F968) and `0x19` (P, at 0x3F978), zeroing it after; `palette_cheat_toggle 0x3FA44`: `0x3AE18 == 0x39` (Space) |
| instruments today | `analysis-cli keys <rom>` boots a ROM only (no `--floppy`, no raw injection) — #431's `analysis/keys.json` shows EmuTOS's reads (`readingPc 00E00DC0` etc.), not the title; `probe --rom … --floppy <image> --frames N` runs the title's disk and has `--read-watch`/`--write-watch` (e.g. `$FFFC02`, `0x3AE17`, `0x3AE18`) but **no input injection**; `boot --floppy <image> --type <text> --type-frame F` types host characters through the boot ROM's own layout (EmuTOS image only; refused with `--tos`) — no stick records and no raw scancodes; `Controllers.Press/Release` + `KeyInjection.Post` is the raw path (`Analysis/Inputs/InputMap.cs`, `check-input-map`) |
| the cracktro | TOS console text from `Cconws(0x015864)` (S1), then `Crawcin` (`'t'` trainer flag) — TOS console input, not the game's handler |
| the title's boot path | the owner's target image `05a43357dff2f9ab.st` (in `/opt/data/the-st/store/` and the project's `disks/`) boots TOS → `AUTO/RICK.PRG` → `RICK.DAT` → the stub copies the body to `0x00CB04` → entry `0x00CC04`; S1 probed the unpack at frames 1200/1600 |

**The missing instrument to expect**: a CLI verb (or a `probe`/`boot` option) that boots a floppy
image with injected raw IKBD traffic (keyboard scancodes and/or the `$FF`+record pair) and logs the
guest's ACIA reads with their reading PCs — `keys` takes a ROM only and `probe` has no injection.
If S4 hits it, **file the ticket in the same turn** with the shape you actually needed and the
witness row, and record what you worked around with (e.g. `--read-watch` on `0x3AE17`/`0x3AE18`
plus `boot --type` scancodes, or the probe's peeks).

## 2. This sitting's ask — S4 (#488 body)

1. Resolve the input map against the live machine: run the title (the owner's disk through TOS, or
   the body under `probe`) and observe its ACIA reads and its own read sites (`0x3AE17`,
   `0x3AE18`); attribute every control — player move/trigger, level-select and name-entry navigation,
   Esc restart, P pause, Space palette cheat, trainer `'t'` at the cracktro — to its **reading PC**
   and the byte/bit it reads.
2. Produce the `keys`-shaped evidence on the title: the ACIA byte ledger with reading PCs, and at
   least one injected input (a scancode make/break, and the `$FF` + stick record pair) whose effect
   lands in the state its read site handles (e.g. `0x3C33E`/`0x3C340` moving, or the level list
   selection changing).
3. File any missing instrument in the same turn; record what stays unresolved.
4. Update `design/game-revival.md` and the skill `the-st-game-revival/` (`references/process.md`,
   `formats.md` §5.6, `witnesses.md`, `tooling-gaps.md`); write the record
   `docs/handoffs/the-st-488-after-s4-inputs.md`; file and claim the next ticket + brief.

The witness (from #477's slice table): **`keys` on the rebuilt title; each control attributed to
its reading PC.** The rebuilt image arrives with #478 (S5); today use the owner's target image or
the body under the probe and say which tree/image the reading is taken on.

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty. If only
  docs and the skill land, `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` equals
  `0a04619e`'s `b67dd0fb…`. If code lands (an injection option, a check row): both solution builds
  0/0 and the harness project's own build 0/0, `scripts/check-layers.sh` PASS (16 `   ok`), affected
  checks green with their own printed counts, `scripts/validate.sh` PASS with a stamp on the clean
  committed tree (own `TMPDIR`; no sibling harness; G8 is the box's reading — quote the series and
  the parent alone).
- Machine readings unmoved against `0a04619e`: corpus `317 500 / 317 500`; folds (Debug `boot
  --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…`
  desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858); `G8_BUDGET` 11.50,
  `G8_SLACK` 0.6 — **no bless is owed** (analysis only).
- Project side stays outside `the-st` (`/opt/data/the-st-analysis/rick-dangerous/`: `disks/`,
  `work/`, the project, the analysis JSONs, the store and the report stay out).
- Record: `docs/handoffs/the-st-488-after-s4-inputs.md`, with the witnesses table, the counts from
  the run (controls attributed, reading PCs, injected-input effects, functions/statements verified
  equal, lint clean), what was filed, traps that were real. Commit messages through `-F <file>`,
  never `-m` with backticks; check `git show --stat HEAD` after every commit.

## 4. Traps

1. **`0x3AE17` is the joystick port 1 record, `0x3AE18` is the keyboard scancode** — not two
   keyboard buffers. `ikbd_init` disables the mouse (`$12`) and enables joystick event reporting
   (`$14`), so the IKBD emits `$FE,<port0 record>` and `$FF,<port1 record>` pairs beside bare
   scancodes (make code, or `0x80|code` on break). Reading `0x3AE17` as a scancode attributes the
   player's controls to the wrong byte.
2. **`keys <rom>` boots a ROM image only** and has no `--floppy`/injection; `boot --type` resolves
   characters through the boot ROM's own layout (EmuTOS only; refused with `--tos`) and posts
   make/break scancodes, not stick records; `probe --floppy` can `--read-watch` but not inject.
   Check what the instrument actually did before claiming a control was injected and attributed.
3. **The cracktro is TOS console text** with `Crawcin` (`'t'` → trainer flag in the loader, S1);
   the trainer patches (`0x6606` at `0x03E204`/`0x03E130`/`0x03E3D8`) are applied by the copy stub,
   not by input. The game's handler starts only once the body runs at `0x00CB04`.
4. **The pod's scancode table is the image's own**: if you inject characters through TOS/EmuTOS
   tables, remember the game reads raw scancodes after `ikbd_init` (it never calls a TOS keyboard
   read); resolve the position from `research/keyboard-layouts.json` or the IKBD scan code set, and
   verify the byte that actually lands at `0x3AE18`.
5. **A `boot --floppy` run may not reach the game in a short window**: S1 measured the unpack at
   frames 1200/1600 (and the `.stx` never reached desktop at 800); frame windows for reaching the
   title/game loop must be measured, not assumed.
6. **Every count is from its own run** (`grep -c '^  ok  '`, not arithmetic); re-take the quick
   readings on your fresh worktree. `scripts/validate.sh` only if code lands.
7. **A sibling writes `origin/main` too**: `git fetch` before writing the brief/record and again
   immediately before pushing; a rejected docs push is usually a sibling's copy of the same file.
8. **Keep the measured facts straight**: S3 corrected S2's font size (8 KB), `0x14BDA`
   (macro-tile table, not tile graphics), the title copy (32 768 B) and the song table (6-byte
   records); if S4 re-measures one differently, correct the store/skill in place (revise, no
   addendum).

## 5. Reading list

- **#477** body (the campaign map S1–S7); `docs/handoffs/the-st-483-after-s3-assets.md` (S3
  record); `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` (S3 measurements,
  §5.6 the input storage); `docs/handoffs/the-st-480-after-s2-reversible-c.md` and
  `docs/handoffs/the-st-477-after-s1-the-unpack.md`.
- `design/game-revival.md` §4.1–4.4 (S1–S3 measurements), §5 (missing tooling), §6 (formats).
- `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/process.md`, `formats.md` §5.6,
  `witnesses.md`, `tooling-gaps.md`).
- `design/analysis-toolchain.md` §6 (assets and inputs), §9 (`check-input-map`, `check-assets`);
  skill `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (Inputs, `InputMap`,
  `KeyResolver`, `KeyInjection`).
- `src/TheST.Machine/Chips/Controllers.cs` (the IKBD headers, record shape and command cases);
  `src/TheST.Emulator/Analysis/Inputs/` (`InputMap.cs`, `KeysCli.cs`); `tools/validation-harness/BootCommand.cs`
  (`--type`, `--floppy`, `--insert-at`).
- Project: `/opt/data/the-st-analysis/rick-dangerous/work/body-project/` (`src/statements.c`:
  `ikbd_init` 0x3AE1A, `ikbd_send` 0x3AE3A, `ikbd_isr` 0x3AE4E, `player_update_handler` 0x3DC32,
  `level_intro_screen` 0x3B4B2, `enter_high_score` 0x3ABB8, `game_main` 0x3F816,
  `palette_cheat_toggle` 0x3FA44; `decl/declarations.c`); store
  `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`.
