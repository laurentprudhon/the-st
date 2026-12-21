# #483 — Rick Dangerous sitting 3 (S3): the assets — screens, sprites/tiles, palettes, sounds and music

> **Brief for the next sitting of the #477 campaign — slice S3.** Written 2026-12-21 on
> `origin/main` **`dfe5d75a`** (the #480 S2 landing merge; sources identical to `c3c413a7` and
> `0d98cd1e`, compiled-source tree sha256 `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`).
> The S2 measurements are the S2 record `docs/handoffs/the-st-480-after-s2-reversible-c.md` and
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md`.
>
> **This sitting takes slice S3 only** (#477 body): the assets — screens, sprites/tiles, palettes,
> sound/music extracted and round-tripped; the format documented. Slices S4–S7 are the next tickets.
> The parallel alternatives are **#478** (the rebuild — S5) and **#479** (`analysis-cli depack` —
> S1 residue). The sitting that lands a slice files the next ticket and its brief, claims it
> (`gh issue edit <n> --add-assignee @me`) and writes its record.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-483; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 483-rick-dangerous-s3 /opt/data/the-st-wt/483-rick-dangerous-s3 origin/main
cd /opt/data/the-st-wt/483-rick-dangerous-s3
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

Expected readings (re-taken on `dfe5d75a`):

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
images and derived game code never enter `the-st` (project stays in
`/opt/data/the-st-analysis/rick-dangerous/`); no circumvention; the process is the deliverable
(update `design/game-revival.md` + the skill, file the missing tooling hit, write the record and
the next ticket + brief).

## 1. What the tree hands you (measured in S2 on `dfe5d75a`)

**The body project** (`/opt/data/the-st-analysis/rick-dangerous/work/body-project/`):

| fact | value |
|---|---|
| source block | `/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin`, 226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`; cut from `work/rick-unpacked.prg` at offset 0x486 (address `0x015C5A`, base 0x157D4) |
| working base / entry | `0x00CB04` / `0x00CC04` (`game_entry` = `jmp $0003F816`); the first 0x100 bytes at `0x00CB04` are the header/pointer table (`0xCB04` self, `0x78000` screen, `0xCC04` entry, `0x38238`, `0x44E3C`), not code |
| project | `init --rom work/body-015C5A.bin --base 0x00cb04 --symbols work/body-seeds3.sym`; manifest kind `rom`, 226 120 B, loadBase `0x00CB04`; 31/31 symbols resolved |
| seed list | `work/body-seeds3.sym` (31 `T`): entry 0x00CC04; 25 unique pointers of the handler table 0x3C6CC; 4 `lea a2`/`jsr (a2)` callbacks (0x3DA68, 0x3DAA2, 0x3EC20, 0x3EC32); 0x3C850 |
| census | 4 565 instructions / 4 563 statements / 129 recovered functions (132 placed in `./verify`); code 17 640 B, data 208 480 B; tiers 1/2/3 = 1 516 / 3 034 / 15; 1 OsCall (Super) + 12 MachineIdiom |
| verify | `ANALYSIS_CLI=<worktree Release analysis-cli> ./verify` → `equal: true`, whole image 226 120 B, rebuilt sha256 = the block's, 132 functions all equal |
| names | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`: 163 names (94 function, 35 data, 29 variable + the loader's), `session --store ... --lint` clean; 93 functions + 11 `d_` blobs renamed in the C |

**Asset anchors named in the store** (body addresses at base 0x00CB04):

| anchor | address | the body fact |
|---|---|---|
| 8x8 font | `0x00CC0A` | `draw_string_both` 0x3B052 indexes glyphs as byte<<5; `draw_glyph` 0x3B0CE copies 32 bytes (8 rows × 4 plane bytes, stride 0xA0) |
| screen pages | `0x070000` back, `0x078000` front | 320×200 low-res planar, 32 000 B each; `screen_base` 0x3AED6 bit 15 selects the displayed page; `flip_screen` 0x3AF22 writes $FF8201/$FF8203 |
| banner gfx (5 120 B, copied to both pages via 0x367DA) | `0x33FDA` attract, `0x32BDA` name entry, `0x353DA` level intro | `draw_attract_screen` 0x3AB06, `enter_high_score` 0x3AC26, `level_intro_screen` 0x3B4DC |
| title logo (4 096 B) | `0x15BDA` | `draw_title_logo` 0x3FB46 copies 0x400 longs to the hidden page |
| 8x8 tile graphics | `0x14BDA` | 16-byte tiles indexed byte<<4 (`render_map_buffer` 0x3BA46); `draw_tile` 0x3BA74 expands to 32 screen bytes |
| tile map/masks | map ptr `0x3B1B8`, mask ptr `0x3B1C0` (tables `0x3BB0A`/`0x3BC0A`), render buffer `0x3BD6A` | `level_setup` 0x3B5AE, `render_map_buffer` 0x3BA14, `tile_collision_test` 0x3E95C |
| object type defs | `0x39920` | 16-byte records indexed byte<<4 in `init_object_from_type` 0x3B32E |
| palettes | `0x3FA8E` (default), `0x3FAAE`, `0x3FACE` (loaded to $FF8240) | `video_init` 0x3FA2C/0x3FA68, `palette_cheat_toggle` 0x3FA44 (keys 9 swaps palettes) |
| level defs / texts | `0x3D10E` (4 × 20 B), `0x3D4EA` mission text, `0x3B444` level names, `0x43DB4` credits | `level_load` 0x3D174, `level_intro_screen` 0x3B4B2, `level_briefing` 0x3D1E0 |
| sound data | channel table `0x36AF4`; PSG channel structs `0x36C84/0x36CA6/0x36CC8` (0x22 B each); song table `0x3851E` (12-byte records); note table `0x3730C`; pattern bytes `0x36CE9`; stream ptr `0x373B4` | `sound_play` 0x368BA, `sound_load_track` 0x36D02, `sound_step_channel` 0x36E18, `sound_timer_isr` 0x36C0E |
| cracktro | `0x015864` string (not body) | TOS console text from `Cconws` (S1) — **not a bitmap asset** |

**What the tooling gives today**: `analysis-cli assets` covers screen/palette decode, masked
sprites/tiles, PNG (with `tEXt` `the-st-asset/1` metadata for byte-identical round trips), PSG/SNDH
and RSC (`design/analysis-toolchain.md` §6, `the-st-analysis-toolchain` →
`references/assets-and-inputs.md`; `check-assets` 54 `ok`). The project has `assets/` empty.
If an asset the title uses cannot be expressed by the existing verbs, file the ticket in the same
turn (the campaign rule) rather than hashing a hand-rolled decode into the record.

## 2. This sitting's ask — S3 (#483 body)

1. Extract and round-trip the title's real assets: screens/palettes, sprites/tiles, sounds/music —
   each PNG/SND round trip identical; record every missing decoder as a ticket in the same turn.
2. Document the decode with its addresses in the project's `analysis/` (and update the record):
   file/RAM address, size/geometry, palette, count, and the drawing routine that reads it (cite the
   reversible-C function/address from the project). Say what is TOS console text vs bitmap (the
   cracktro) and what stays undecoded.
3. Update `design/game-revival.md`, the skill `the-st-game-revival/` (`references/process.md`,
   `witnesses.md`) with what S3 measured; write the record
   `docs/handoffs/the-st-483-after-s3-assets.md`; file and claim the next ticket + brief.

The witness (from #477's slice table): **each asset PNG/SND round trip identical; the decode
documented with its addresses; the naming rules in the skill.**

## 3. The bar to reproduce

- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty. If only
  docs and the skill land, `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` equals
  `dfe5d75a`'s `b67dd0fb…`. If code lands (an asset decoder, a check row): both solution builds
  0/0 and the harness project's own build 0/0, `scripts/check-layers.sh` PASS (16 `   ok`),
  affected checks green with their own printed counts, `scripts/validate.sh` PASS with a stamp on
  the clean committed tree (own `TMPDIR`; no sibling harness; G8 is the box's reading — quote the
  series and the parent alone).
- Machine readings unmoved against `dfe5d75a`: corpus `317 500 / 317 500`; folds (Debug `boot
  --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…`
  desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858); `G8_BUDGET` 11.50,
  `G8_SLACK` 0.6 — **no bless is owed** (analysis only).
- Project side stays outside `the-st` (`/opt/data/the-st-analysis/rick-dangerous/`: `disks/`,
  `work/`, the project, the analysis JSONs, the store and the report stay out).
- Record: `docs/handoffs/the-st-483-after-s3-assets.md`, with the witnesses table, the counts from
  the run (asset round trips, functions/statements verified equal, lint clean), what was filed,
  traps that were real. Commit messages through `-F <file>`, never `-m` with backticks; check
  `git show --stat HEAD` after every commit.

## 4. Traps

1. **The cracktro is TOS console text** from `Cconws(0x015864)` (S1) — not a bitmap; do not decode
   it as one.
2. **Screens are low-res planar 320×200, 32 000 B**, double-buffered at `0x78000`/`0x70000` with
   bit 15 of `screen_base` 0x3AED6; draw into RAM/project with the project's own planar view, not
   by slicing the file sequentially.
3. **Tiles are 16-byte file tiles** at `0x14BDA`, expanded to 32 screen bytes by `0x3BA74` (4 plane
   bytes per 8-pixel row, stride 0xA0); the **font** is 32 bytes/glyph at `0x00CC0A` (index
   byte<<5). Do not confuse the font 4 KB with the 170 960 B data blob that starts at 0xCC0A.
4. **Palettes**: 16-word words at 0x3FA8E/0x3FAAE/0x3FACE; ST `$0RGB` words stored masked $0FFF;
   palette_upload 0x3AF68 writes $FF8240; the `palette_cheat_toggle` swaps two of them.
5. **`assets` verbs are literal-fixture graded**; a real-title format the CLI cannot express is a
   ticket (the campaign's missing-tooling rule), not a magic hash in the record.
6. **`--rom` manifest entry = loadBase 0x00CB04**; real entry `0x00CC04` is the `game_entry` seed —
   reuse `work/body-seeds3.sym`, do not decode the pointer table.
7. **Every count is from its own run** (`grep -c '^  ok  '`, not arithmetic); re-take the quick
   readings on your fresh worktree. `scripts/validate.sh` only if code lands.
8. **A sibling writes `origin/main` too**: `git fetch` before writing the brief/record and again
   immediately before pushing; a rejected docs push is usually a sibling's copy of the same file —
   check, drop, name the authority.
9. **Keep the measured facts straight**: addresses in S2's store and skill are body addresses at
   base 0x00CB04; if S3 re-measures one differently, correct the store/skill in place (revise, no
   addendum).

## 5. Reading list

- **#477** body (the campaign map S1–S7); `docs/handoffs/the-st-480-after-s2-reversible-c.md` (S2
  record); `/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md` (S2 measurements
  and commands); `docs/handoffs/the-st-477-after-s1-the-unpack.md` (S1 record).
- `design/game-revival.md` §4.1–4.3 (S1/S2 measurements), §5 (missing-tooling), §6 (formats).
- `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/process.md`, `formats.md`,
  `witnesses.md`, `tooling-gaps.md`).
- `design/analysis-toolchain.md` §6 (assets and inputs), §9 (`check-assets`); skill
  `the-st-analysis-toolchain` → `references/assets-and-inputs.md`; skill `the-st-disk-analysis`.
- Project: `/opt/data/the-st-analysis/rick-dangerous/work/body-project/` (`src/statements.c`,
  `decl/declarations.c`, `verify`); store
  `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`.
