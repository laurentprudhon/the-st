# #483 — Rick Dangerous sitting 3 (S3): the assets — closing state

> **Executed and landed 2026-12-21.** This file was S3's brief; S3 was executed from it on
> `origin/main` **`0a04619e`** (sources identical to `dfe5d75a`, compiled-source tree sha256
> `b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`; the docs-only landing moved
> no source, tool or test file). Its record is `docs/handoffs/the-st-483-after-s3-assets.md`; its
> measurements and commands are `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md`.
> **The next sitting is #488 (S4, the inputs)** — its brief is
> `docs/handoffs/the-st-488-rick-dangerous-s4.md`. Do not re-execute S3 (below).

## What the tree hands you (S3, landed)

- **Screens (4 PNG round trips identical, `assets screen --png-roundtrip`)** with the default ST
  palette (`0x3FA8E` = `0x3FACE` at reset; alternate `0x3FAAE`): title screen `0x15BDA` (320×200,
  32 000 B — `draw_title_logo 0x3FB46` copies `0x400`×8 longs = 32 768 B including 768 zero pad);
  banners `0x32BDA` "CONGRATULATIONS!" (`enter_high_score 0x3AC36`), `0x33FDA` "HALL OF FAME"
  (`draw_attract_screen 0x3AB06`), `0x353DA` "SELECT LEVEL" (`level_intro_screen 0x3B4DC`), each
  5 120 B = 320×32, copied to both pages by `blit_strip_to_both_pages 0x367DA`. PNGs and JSONs in
  `work/body-project/assets/screens/` and `analysis/s3-screen-*.json`.
- **Sound**: the PSG engine + data `0x367FC..0x38782` (8 070 B, sha256 `a2fec345…`) extracted to
  `assets/sound/sound_engine.bin` and wrapped by `assets sndh` (`init 190 / exit 0 / play 508`,
  `identical: true`, 8 118 B, sha256 `bd5c93dd…`) — a **container** round trip: the timer vector is
  absolute, `sound_play` takes a channel-table index + replay flag, tempo is MFP Timer A. Tables
  documented: channel table `0x36AF4` (29 × 8 B), note periods `0x3730C` (84 words), timer-A PSG
  table `0x373B8` (3 × 1 024 B), instruments `0x37FB8` (9 × 10 B), effects `0x38012` (20 × 13 B),
  note streams `0x38116` (1 032 B), **song table `0x3851E` (9 × 6 B)**, song streams `0x38554`
  (408 B), note offsets `0x386EC` (51 words), envelopes `0x38752` (6 × 8 B), timer-effect streams
  `0x3FB72`/`0x418DE`/`0x42994`.
- **Font/tilesets/entity frames documented, raw-extracted, decoders filed**: every 8×8 tile is
  32 B (8 rows × 4 plane bytes): `font_8x8` `0xCC0A..0xEC0A` **256 glyphs = 8 192 B** (corrected
  from S2's 4 KB), `tiles_level_a` `0xEC0A`, `tiles_level_b` `0x10C0A` (256 tiles each, selector
  in the sub-screen record picks one, 20/27 of 47); `macro_tile_table` `0x14BDA` (256 × 16 B, 4×4
  tile-index blocks; renamed from S2's `tile_gfx_8x8`); `level_maps` `0x12C0A..0x14BDA` (47
  sub-screen maps 8 bytes × 9..73 rows via the 47 records `0x3920C..0x3949E` from `level_defs
  0x3D10E`); entity frames `0x1DBDA..0x32BDA` **256 × 336 B** (32 px × 21 rows, 16 B/row = four
  big-endian plane longs, mask implied) named by animation lists `0x38782..0x38C7E` off the 71
  non-empty type records `0x39920`. Filed **#485** (8-px plane-byte tile layout), **#486**
  (unmasked longword sprite layout), **#487** (PSG tracker decode + real SNDH player).
- **Store corrected in place** (no addendum): 15 evidences fixed, 1 rename, 17 asset names added
  → 180 names, `session --lint` `clean: true`; project `./verify` `equal: true` (132 functions).
- **Quick readings** on the fresh `483-rick-dangerous-s3` worktree: `check-volume 64`,
  `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`,
  `check-trace-diff 18` `ok`; `src/TheST.Machine` untouched, no bless owed.

## Residue not S3's (whose ticket)

| residue | ticket |
|---|---|
| **S4** — the inputs: the key map resolved against the live machine and the game's own read sites | **#488** — brief `docs/handoffs/the-st-488-rick-dangerous-s4.md` (assigned) |
| **S5** — the rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild`, `validate.sh` row | **#478** (assigned) |
| `analysis-cli depack` + `check-depack` | **#479** (assigned) |
| 8-px row-interleaved tile decoder; unmasked longword sprite decoder; PSG tracker decode + real SNDH player | **#485**, **#486**, **#487** (assigned) |
| S6 guide, S7 campaign screen | named in #477 |

## Sources of record

- `docs/handoffs/the-st-483-after-s3-assets.md` (the S3 after-record)
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` (asset map, commands, hashes)
- `design/game-revival.md` §4.4 (S3 measurements), §5 (register), §6 (formats)
- `.hermes/skills/the-st-game-revival/` (`SKILL.md`, `references/{process,formats,witnesses,tooling-gaps}.md`)
