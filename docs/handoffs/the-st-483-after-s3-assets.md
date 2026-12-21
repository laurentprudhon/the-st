# #483 after-record — Rick Dangerous sitting 3 (S3): the assets

> **Landing.** Docs-only: one docs commit on branch `483-rick-dangerous-s3` cut from `origin/main`
> **`0a04619e`** (the #480 S2 landing merge), landed by PR #489. It moves `docs/`, `design/` and the
> repo skill `.hermes/skills/the-st-game-revival/` only — no `src/`, `tools/`, `tests/` or `*.sln`
> file, so `scripts/validate.sh` is not owed and the compiled-source tree sha256 equals the base
> (`b67dd0fb64f7f42374e2fa802a321402dd809f453eda73477752bf0e3dd813bc`). The quick readings were
> re-taken on the fresh `483-rick-dangerous-s3` worktree of `0a04619e` and equal the brief's
> expectations: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
> `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok`. No bless owed (analysis only,
> `src/TheST.Machine` untouched).
>
> Measurements, raw-slice sha256s and commands live outside the-st:
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` (with the CLI answers
> `analysis/s3-screen-*.json`, `analysis/s3-sndh.json`, `analysis/s3-verify.json`,
> `analysis/s3-session-lint.json` and the outputs under
> `work/body-project/assets/{screens,sound,raw}/`).

## What the witnesses returned

| witness | reading |
|---|---|
| the four screens (`assets screen --png-roundtrip`, palette `0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555`) | **title screen** `0x15BDA` 320×200: PNG 5 605 B sha256 `b90c58a0…`, `identical: true`; **HALL OF FAME** `0x33FDA` 320×32: PNG 660 B `e4b5666a…`; **CONGRATULATIONS!** `0x32BDA`: PNG 823 B `2573832e…`; **SELECT LEVEL** `0x353DA`: PNG 701 B `a9f4a957…` — each `paletteEntries: 16`, `firstWord 0000`, PNG `binary -> PNG -> binary` identical (checked by eye: the title art and the three banners) |
| the sound (`assets sndh`, driver `0x367FC..0x38782`, 8 070 B, sha256 `a2fec345…`) | SNDH 8 118 B sha256 `bd5c93dd…`, `init 190 / exit 0 / play 508`, `codeOffset 48`, **`identical: true`** — the container round trip preserves all 8 070 driver bytes (a real player is #487) |
| project `./verify` | `equal: true`, image 226 120 / 226 120, `firstDifference: -1`, 132 functions all equal |
| session store (`05a43357dff2f9ab.json`, `session --store … --lint`) | **180 names, 180 accepted, `clean: true`, 0 flagged** (S2's 163 + 17 asset names; 15 evidences corrected in place, one rename `tile_gfx_8x8` → `macro_tile_table`) |
| the asset map documented | `analysis/s3-assets.md`: the 4 screens + palettes `0x3FA8E`/`0x3FAAE`/`0x3FACE`; font `0xCC0A` 8 192 B; tilesets `0xEC0A`/`0x10C0A` 8 192 B each; macro tiles `0x14BDA` 4 096 B; maps `0x12C0A..0x14BDA`; entity frames `0x1DBDA..0x32BDA` 86 016 B; sound engine+tables `0x367FC..0x38782`; the cracktro as TOS console text; what stays undecoded |
| raw slices (`assets/raw/`) | `font_8x8.bin` `ebb31686…`; `tiles_level_a.bin` `5ff39e6c…`; `tiles_level_b.bin` `a1ef09f1…`; `level_maps.bin` `881ed7a3…`; `macro_tiles.bin` `4af8421f…`; `title_screen.bin` `64ad179c…`; `entity_frames.bin` `b1f03c5b…`; banners 5 120 B each; palettes (`24744f60…` = `0x3FA8E` = `0x3FACE`, `dfe913be…` = `0x3FAAE`) |

**What S3 did NOT witness as tooling**: the font/tilesets and the entity frames have no PNG round
trip in the record — the current `assets tile`/`sprite` verbs cannot express their shapes, so they
are documented and raw-extracted, and the decoders are filed (#485/#486). A scratch decode checked
the layout (glyphs legible, tiles coherent), which is documentation, not a witness. The `assets
sndh` round trip is a container proof, not a playability proof (#487).

## The measurements that were new or corrected

- **The title's asset shapes** (pinned in `formats.md` §5 and `design/game-revival.md` §4.4/§6):
  screens 320×200/320×32 word-interleaved; palettes 16 ST `$0RGB` words at `0x3FA8E`/`0x3FAAE`/
  `0x3FACE`; **8×8 tiles = 32 B = 8 rows × 4 plane bytes** (font `0xCC0A` 256 glyphs; tilesets
  `0xEC0A`/`0x10C0A` 256 tiles each, `index<<5`, drawn by `draw_glyph 0x3B0CE` / `draw_tile
  0x3BA74` into the high bytes of 16-px plane groups); macro-tile table `0x14BDA` 256 × 16 B
  (4×4 tile-index blocks, `byte<<4`); 47 sub-screen maps `0x12C0A..0x14BDA` (8 bytes × 9..73 rows)
  through the 47 14-byte records `0x3920C..0x3949E` from `level_defs 0x3D10E`; entity frames
  `0x1DBDA..0x32BDA` 256 × 336 B (32 px × 21 rows, 16 B/row = four big-endian plane longs, no
  mask, transparency `~(p0|p1|p2|p3)`, animation lists `0x38782..0x38C7E` off the 71 non-empty
  type records `0x39920`); sound engine+data `0x367FC..0x38782` (8 070 B, `lea(pc+…)`-relative
  except `sound_timer_install 0x36BF2`'s absolute vector write `0x36C0E`), with the tables
  (channel table `0x36AF4` 29 × 8 B, note periods `0x3730C` 84 words, timer-A PSG table `0x373B8`
  3 × 1 024 B, instruments `0x37FB8` 9 × 10 B, effects `0x38012` 20 × 13 B, note streams `0x38116`
  1 032 B, **song table `0x3851E` 9 × 6 B**, song streams `0x38554` 408 B, note offsets `0x386EC`
  51 words, envelopes `0x38752` 6 × 8 B, timer-effect streams `0x3FB72`/`0x418DE`/`0x42994`).
- **Corrections to S2 (revised in place, no addendum)**: the font is **8 192 B (256 glyphs)**, not
  4 KB; `0x14BDA` is a **macro-tile index table** (renamed `macro_tile_table`), not tile graphics;
  `draw_title_logo 0x3FB46` copies **32 768 B** (`0x400`×8 longs = the 32 000 B screen + 768 zero
  pad), not 4 096; the song table is **6-byte records** (9 songs), not 12-byte; `0x3FA8E` and
  `0x3FACE` hold the same words at reset while `0x3FAAE` is the alternate palette; the music
  bookings are channel-table entries 0..7 and 27 → songs 0..8 (title tune = song 4 via
  `sound_play(5, 1)`).
- **The input storage** (measured for S4): `ikbd_init 0x3AE1A` sends `$12`/`$14`; `ikbd_isr
  0x3AE4E` stores `$FE`+port-0 byte → `0x3AE16`, `$FF`+port-1 byte → `0x3AE17`, scancodes →
  `0x3AE18`; the player reads `0x3AE17` (joystick port 1 record), menus too; `game_main` reads
  `0x3AE18` for Esc (0x01) / P (0x19), `palette_cheat_toggle` for Space (0x39).

## What was filed and where the campaign stands

- **#485** — `assets tile`: decode the 8-px row-interleaved plane-byte bitmap (the font/tilesets).
- **486** — `assets sprite`: decode unmasked 4-plane longword-row sprites (the 256 entity frames).
- **#487** — `assets sndh`: decode the PSG tracker tables and make the wrapped engine a real SNDH
  player.
- **#488** — Rick Dangerous sitting 4 (S4): the inputs — the key map resolved against the live
  machine and the game's own read sites; brief `docs/handoffs/the-st-488-rick-dangerous-s4.md`
  (filed, claimed and assigned with #485–#487).
- `the-st-483-rick-dangerous-s3.md` rewritten as the closing state of S3; `the-st-477-rick-dangerous.md`
  updated to closing state through S3 (next #488, residue table extended); #483 closed by the PR;
  #477, #478, #479, #485–#488 stay open.
- **Skill**: `.hermes/skills/the-st-game-revival/` updated (`SKILL.md` brought up to the S2 text
  and extended with S3: the real-title asset-shape rule, the assets step, four new trap rows;
  `references/process.md` §4.2 the assets + §0/§5/§6; `references/formats.md` §5 asset/input
  shapes; `references/witnesses.md` S3 table; `references/tooling-gaps.md` three rows + the S4
  input-injection note) and mirrored to the profile copy (diff clean).
- **Repository docs**: `design/game-revival.md` — §4.4 the assets, corrected naming list and
  campaign table, §5 register (four new rows), §6 formats (the asset shapes), §7 reading list.

## State left on (for the next sitting)

- `origin/main` after this landing = the S3 docs commit on top of `0a04619e`; the source tree is
  unchanged (compiled-source sha256 `b67dd0fb…`). Next brief: `the-st-488-rick-dangerous-s4.md`.
- Project: `/opt/data/the-st-analysis/rick-dangerous/` — `work/body-project/assets/` now holds
  `screens/*.png`, `sound/{sound_engine.bin,rick_dangerous.sndh}`, `raw/*.bin`; `analysis/s3-*.md`
  and `analysis/s3-*.json` hold the record. Store `05a43357dff2f9ab.json`: 180 names, lint clean.
- No new tooling gaps hit beyond the three filed, plus the S4 input instrument the S4 brief names
  (to file in S4 if hit).
