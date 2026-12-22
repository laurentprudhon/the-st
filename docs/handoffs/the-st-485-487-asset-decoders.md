# #485–#487 — the first title's assets: the 8-px tile bitmap, the unmasked longword sprites, and the real SNDH player

**Brief written 2026-12-22 on `origin/main` `31c86a3a`** (sources identical to `df9abb78`, the #501
merge; readings taken on that tree). Three tickets filed by the S3 assets sitting
(`docs/handoffs/the-st-483-after-s3-assets.md`, 2026-12-21): **#485** (8-px row-interleaved tile
layout), **#486** (unmasked 4-plane longword-row sprites), **#487** (PSG tracker tables + real SNDH
player). **The owner asked for one handoff file for #485–#487 on 2026-12-22** — this is that file
and the whole program for the three; no other brief exists for them on `main`. Sibling briefs filed
the same day: `the-st-490-input-inject.md`, `the-st-479-depack.md`,
`the-st-450-451-sound-records.md`.

## Ticket table (state on `df9abb78`)

| ticket | the door | state on `df9abb78` |
|---|---|---|
| **#485** | 8-px row-interleaved 4-plane tiles/font (`assets tile`, `assets screen`) | **missing**: `PlanarLayout` has `word-interleaved` (width % 16) and `contiguous-planes` only (`PlanarScreen.cs:7-22`, `:41-53`); the title's font and tilesets are 8 rows × 4 plane bytes; PNG output exists only in `assets screen` (`PictureAsset`) |
| **#486** | unmasked 4-plane longword-row sprites (`assets sprite`) | **missing**: `MaskedSprites` is five 16-px-group fields with a mask first (`Sprites.cs:106-238`); the title's 256 entity frames are 32 px × 21 rows × 16 B (four big-endian plane longs), no mask; PNG output only in `assets screen` |
| **#487** | tracker decode + a real SNDH player (`assets sndh`) | **partial**: `Sndh.Wrap`/`Read` + `assets sndh --init --exit --play --write` reproduce the container (`identical: true`) but nothing decodes the songs or plays the driver; `PsgRecorder`/`PsgCapture` already read the machine's PSG bus records as the comparison oracle |

Order of work: **A1 #485 → A2 #486 → A3 #487** (price: one layout + a PNG path each, then the
tracker/player). Each is an independent slice with its own commit, witness and docs edit; the
`check-assets` row count moves per slice — quote it from each slice's run.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-485; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 485-487-asset-decoders /opt/data/the-st-wt/485-487-asset-decoders origin/main
cd /opt/data/the-st-wt/485-487-asset-decoders
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-assets check-volume check-disasm check-reversec check-st-calls check-rebuild check-probe check-trace-diff; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings (re-taken on `df9abb78`, 2026-12-22; both builds and the harness project's own
build print `0 Warning(s), 0 Error(s)`):

```
check-assets       PASS — 54 ok
check-volume       PASS — 64 ok
check-disasm       PASS — 50 ok
check-reversec     PASS — 102 ok
check-st-calls     PASS — 48 ok
check-rebuild      PASS — 39 ok
check-probe        PASS — 42 ok
check-trace-diff   PASS — 18 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host — 16 ok
```

The title's body image and raw slices live outside the-st
(`/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin`,
`work/body-project/assets/raw/`); **CLI offsets are body addresses minus `0xCB04`**. Fixtures in
the tree are literals only.

## 1. What the tree hands you, per ticket (on `df9abb78`)

### #485 — the 8-px row-interleaved tile bitmap

- **Shape measured by S3** (ticket + `formats.md` §5.2): a 32-byte, 8×8, 4-plane tile = **8 rows × 4
  plane bytes**, row `y` at `y*4` holding plane 0, 1, 2, 3; bit 7 of each byte is the leftmost of
  its 8 pixels; plane 0 is the colour index's LSB. Instances: `font_8x8` `0xCC0A..0xEC0A` = 8 192 B =
  256 glyphs × 32 B (index `byte<<5`, `0xFF`-terminated strings, `draw_glyph 0x3B0CE`);
  `tiles_level_a` `0xEC0A..0x10C0A` and `tiles_level_b` `0x10C0A..0x12C0A` = 8 192 B each = 256
  tiles (pointer `*(0x3B1BC)` set by `level_setup 0x3B5AE`, drawn by `draw_tilemap 0x3B978` →
  `draw_tile 0x3BA74`). Raw slices and sha256s: `font_8x8.bin` `ebb31686…`, `tiles_level_a.bin`
  `5ff39e6c…`, `tiles_level_b.bin` `a1ef09f1…`.
- **The code today**: `PlanarLayout` has two members, `WordInterleaved` and `ContiguousPlanes`
  (`PlanarScreen.cs:7-22`); `Token` (`:88`) and `ParseLayout` (`:92-98`, error text names the two
  layouts); `PlanarGeometry` refuses a word-interleaved width not a multiple of 16 and any width not
  a multiple of 8 (`:41-53`); `PlanarScreen.Decode`/`Encode` (`:169`/`:240`); `Tiles.Decode`/`Encode`
  (`Sprites.cs:293`/`:319`) take a `PlanarLayout`; `AssetTile` (`AssetsCli.cs:262`) calls
  `ParseLayout`, and `AssetScreen` (`:177`) is the only asset verb that writes a PNG
  (`PictureAsset`, `Png.cs:14`, `:202`). `ParseAssetOptions` (`AssetsCli.cs:33-72`) parses `--png`
  and `--png-roundtrip` for **every** asset kind, but `AssetTile`/`AssetSprite` ignore them silently
  — today they neither error nor write.
- **What the ticket wants**: a third layout (token `plane-byte-rows` in the ticket's witness) accepted
  by `assets tile` and `assets screen` with an exact re-encode; a glyph-set PNG of the 256×32 B font
  with the title's palette (one PNG, e.g. a 16×16 sheet of glyphs — the slice fixes the sheet rule
  and records it, because a round trip must rebuild the 256 tile bytes); `check-assets` literal rows
  (decode, re-encode, PNG round trip identical, one wrong byte observed red).

### #486 — the unmasked 4-plane longword-row sprites

- **Shape measured by S3** (ticket + `formats.md` §5.4): each entity frame is 32 px wide × H rows,
  16 bytes per row = four big-endian 32-bit planes (plane 0 at +0, plane 3 at +12; bit 31 of each
  long is the leftmost pixel; plane 0 LSB). No mask field: transparent where all four planes are
  zero (`~(p0|p1|p2|p3)`, `entity_dispatch_draw 0x3CC1E`). One sheet `0x1DBDA..0x32BDA` = 86 016 B =
  256 frames × 336 B (21 rows × 16 B), sha256 `b1f03c5b99cc6ad8641f25bb875f105d6dd3f2eff1fc5061f97d17fe646ee440`;
  frames named by animation longword lists `0x38782..0x38C7E`, 71 non-empty type records at
  `0x39920`.
- **The code today**: `MaskedSpriteSet` fixes `GroupPixels=16`, `FieldsPerGroup=5`, `BytesPerGroup=10`
  (`Sprites.cs:67-104`); `MaskedSprite` refuses a width not a multiple of 16; `MaskedSprites.Decode`/
  `Encode` (`:114`/`:180`); `AssetSprite` (`AssetsCli.cs:227`) takes width/height/count/offset and
  the masked format only; PNG output only in `AssetScreen`; `ParseAssetOptions` allows `--png`
  globally but sprite ignores it.
- **What the ticket wants**: a second sprite layout (token `longword-row` in the ticket's witness):
  width 32 (or a 32-px multiple), height rows, four big-endian plane longs per row, transparency =
  all planes zero, decode + re-encode byte-identical, and a PNG writer for it with `tEXt` metadata
  (`the-st-asset/1`, `PictureAsset`) so `binary → PNG → binary` is identical; `assets sprite … --layout
  longword-row --png … --png-roundtrip` reporting `identical: true`; `check-assets` rows (row
  layout, a transparent pixel, round trip identical, one mutated byte red).

### #487 — the tracker decode and a real SNDH player

- **What S3 measured** (ticket + `formats.md` §5.5): the sound engine + data is one contiguous
  `lea(pc+…)`-relative region `0x367FC..0x38782` = 8 070 B (sha256 `a2fec345…`): code
  `0x367FC..0x3730C` (17 routines: `psg_reset 0x367FC`, `sound_play 0x368BA`, `sound_tick 0x369F8`,
  `sound_timer_install 0x36BF2`, `sound_timer_isr 0x36C0E`, `sound_load_track 0x36D02`, …), data
  `0x3730C..0x38782` (channel table `0x36AF4` 29 × 8 B, note periods `0x3730C` 84 words, Timer-A PSG
  table `0x373B8` 3 × 1 024 B, instruments `0x37FB8` 9 × 10 B, effects `0x38012` 20 × 13 B, note
  streams `0x38116` 1 032 B, **song table `0x3851E` 9 × 6 B**, song streams `0x38554` 408 B,
  note offsets `0x386EC` 51 words, envelopes `0x38752` 6 × 8 B; three timer-effect streams outside
  the region at `0x3FB72`/`0x418DE`/`0x42994`). Tracker dispatch: `sound_step_channel 0x36E18` /
  `sound_track_command 0x36F2E` — `<0x80` note, `0x7E` raw period, `0x7F` rest, `0xFE` + transpose,
  `0xFF` end, `0x80..0x88` instrument select, `0x89..0xBF` flag nibble, `0xC0..0xC7` scratch write
  (`0x36CE9` 24-byte table). Not a standalone SNDH player: `sound_timer_install 0x36BF2` writes the
  **absolute** vector `0x00036C0E` into `$134`; `sound_play 0x368BA` takes a channel-table index in
  `d0` (0..28; music bookings 0..7 and 27 → songs 0..8) and a replay flag in `d1`; the tempo is MFP
  Timer A (`sound_timer_isr`), and `play` = `sound_tick` is the per-VBL tick called from
  `vbl_isr 0x3AEE6`.
- **The code today**: `Sndh` (`Sndh.cs:35`; `Wrap` `:55`, `Read` `:121`; constants `SignatureOffset
  12`, `TagsOffset 16`, `Terminator "HDNS"`, `BranchWordOpcode 0x6000`); `AssetSndh` (`AssetsCli.cs:295`)
  requires `--init --exit --play`, wraps a raw driver and reports `identical` (container round trip);
  `AssetsVerb` has no `decode` sub-verb (`AssetsCli.cs:16-31`). The comparison oracle exists:
  `PsgRecorder`/`PsgCapture` (`PsgCapture.cs:27`,`:130`) decode the machine's `Wires.Bus` PSG page
  `$FF8800–$FF88FF` and cut video frames at `Ticks.Frame` (641 024); `check-assets` §5 compares a
  literal 68000 write script to it (54 `ok` today).
- **What the ticket wants**: (1) a sound-driver extractor/wrapper in `TheST.Emulator.Analysis.Assets`
  (or a `sndh --driver` option) that, from a body image + region/entry addresses, emits driver bytes
  + SNDH header with **relocatable** init/play/exit — the absolute timer-vector install either
  patched to the wrapped code offset or refused by name — so the container is a real player (init
  subtune 0..8 → the song's channel booking; play = per-VBL tick); (2) a tracker decode of the song
  table, instrument/effect tables and the byte-stream opcode map read from the engine's own reader
  routines, exposed as JSON (`assets sndh decode <driver>`) and a rendered register-write output
  comparable to the machine's capture; (3) witness — the decoded song register-write capture equals
  the machine's PSG bus capture over N frames (`Wires.Bus` / `PsgCapture`) or a committed literal
  fixture, rows in `check-assets` and its count in `scripts/validate.sh`; (4) docs.

## 2. The asks, in the order to take them

**A1 — #485, the plane-byte-rows layout + font PNG.**

1. Add the layout to `PlanarLayout`/`Token`/`ParseLayout` (token `plane-byte-rows`), allow width%8
   for it in `PlanarGeometry`, and teach `PlanarScreen.Decode`/`Encode` and `Tiles` the row-of-plane-
   bytes reading (8×8 tile = 32 B; bit 7 leftmost, plane 0 LSB). Fix the width > 8 generalization in
   the enum's doc comment and pin it with a width-16 literal row (the title's instances are width 8).
2. Implement PNG output for the tile/glyph-set path: a glyph-set/sheet `PlanarImage` through
   `PictureAsset`/`Png.Write`, `--png <path>` writing it and `--png-roundtrip` asserting
   `binary → PNG → binary` identical to the source bytes (the sheet rule is the slice's call,
   recorded in the after-record); same for `assets screen --layout plane-byte-rows`.
3. `check-assets` literal rows: decode, re-encode, PNG round trip identical, a wrong byte observed
   red; update the check's printed count and `validate.sh`'s `assets` row count (it counts
   `'^  ok  '` at `validate.sh:554`).
4. Witness (external, owner's body): `analysis-cli assets tile <body.bin> --width 8 --height 8
   --planes 4 --count 256 --layout plane-byte-rows --offset 0x106 --palette <16 words> --png font.png
   --png-roundtrip` → `identical: true` and glyphs legible; same for `tiles_level_a` at `0x2106` and
   `tiles_level_b` at `0x4106`. Record the runs (not the bytes) in the after-record.
5. Docs in the same commit: `design/analysis-toolchain.md` §6, the-st-analysis-toolchain
   `references/assets-and-inputs.md`, `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`
   (`#485` row open → landed).

**A2 — #486, the longword-row sprite layout + PNG.**

1. Add the second sprite layout (token `longword-row`), width 32 (or 32-px multiple), height rows,
   four big-endian plane longs per row, transparent = all planes zero; decode + re-encode
   byte-identical; keep `MaskedSprites` untouched for its existing rows.
2. PNG writer for the sprite shape with `tEXt` metadata (`the-st-asset/1`) so binary → PNG → binary
   is identical; `--png`/`--png-roundtrip` on `assets sprite` (today they are parsed and ignored);
   the sheet/per-frame rule is the slice's call, recorded.
3. `check-assets` literal rows: the 16-byte row layout, a transparent pixel, round trip identical,
   one mutated byte red; count moved and quoted.
4. Witness (external): `analysis-cli assets sprite <body.bin> --width 32 --height 21 --count 256
   --layout longword-row --offset 0x110D6 --png <file> --png-roundtrip` → 256 frames, `roundTrip:
   true`, PNG round trip identical; frame 26 (script `0x38892`, `0x1FDFA`) legible by eye.
5. Docs: same four docs; `tooling-gaps.md` `#486` row open → landed.

**A3 — #487, the tracker decode and the real SNDH player.**

1. **Wrapper/player**: extend the SNDH path (library + CLI) with an option/verb that emits an image
   whose init/exit/play are relocatable — a shim (or patched driver) whose init takes the SNDH
   subtune in `d0` (0..8 → the channel-table booking 0..7 or 27, `sound_play(booking, 1)`), calls
   `sound_timer_install` where needed and whose play calls `sound_tick` per VBL tick; the driver's
   absolute `$134 ← 0x00036C0E` immediate is patched to the wrapped code address or refused by name,
   and the branch targets in the SNDH header stay code-relative. Check the SNDH image loads and its
   init/play/exit run under the machine's own timing or a literal player fixture.
2. **Tracker decode**: decode the song table (`0x3851E` 9×6 B), instrument (`0x37FB8` 9×10 B) and
   effect (`0x38012` 20×13 B) tables, the note-offset/period/envelope/stream tables and the
   byte-stream opcode map from the engine's reader semantics (`formats.md` §5.5; read the driver's
   own routines, do not guess); expose `assets sndh decode <driver>` (envelope: songs 0..8, their
   channel bookings, tables, and a rendered register-write stream per song/frame) and keep `assets
   sndh` wrap output unchanged.
3. **Witness**: `check-assets` literal fixture rows (a literal table/driver fixture with each opcode
   form, whose rendered PSG register writes equal a hand-computed script; refused inputs named) and
   the count in `validate.sh`. The owner's real driver comparison (decoded song 0..8 register stream
   vs the machine's `PsgCapture` from `Wires.Bus` over N frames) is taken on the external image and
   recorded in the after-record — the title's 8 070 bytes are not committed.
4. Docs: `design/analysis-toolchain.md` §6, the-st-analysis-toolchain `references/assets-and-inputs.md`,
   game-revival `references/tooling-gaps.md` `#487` row and `references/formats.md` §5.5 (the
   verified opcode/tables, if anything is corrected).

## 3. The bar to reproduce

- **Each slice analysis-only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no
  new package; `net11.0`; CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS
  (`16 ok`); `TheST.sln` Debug/Release `0 Warning(s), 0 Error(s)` and the harness project's own
  build `0 Error(s)`.
- `check-assets` green with its own printed count after each slice (54 at the start; quote the new
  count from the run, and the other §0 readings unchanged); the new rows proved red under one
  mutated expected byte and restored.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, own
  `TMPDIR=/opt/data/cache/scratch-485`, no sibling harness; machine readings unmoved, **no bless
  owed** (analysis only).
- Witness on the owner's body is recorded (sha256/identical/legibility), not committed.

## 4. Traps

1. **A layout token is parsed and printed in four places.** Add it to `PlanarLayout`, `Token`,
   `ParseLayout` (and its error message naming the two old tokens), and `PlanarGeometry`'s width
   checks — a new enum member that `ParseLayout` does not know refuses the ticket's own CLI witness;
   a `word-interleaved` width-8 tile is refused before decode (`:41-53`).
2. **`--png` is parsed globally and silently ignored by tile/sprite today.** `ParseAssetOptions`
   accepts `--png`/`--png-roundtrip` for all kinds (`AssetsCli.cs:33-72`) while only `AssetScreen`
   uses them — a slice that only adds the decoder and passes `--png font.png` gets no file and no
   error. Implement the PNG path in `AssetTile`/`AssetSprite` (and assert the round trip in the
   check), or the witness command proves nothing.
3. **The PNG metadata is the proof, not the pixels.** `PictureAsset`/`Png` (`Png.cs:14,202,267`)
   round-trips one `PlanarImage` through `the-st-asset/1` `tEXt` (first word, palette, geometry).
   A tile set is 256 separate pictures and a glyph sheet is a composition: the slice states the
   composition rule and the metadata it needs so `binary → PNG → binary` rebuilds the original
   bytes, and asserts that on a literal fixture (the real 8 192 B slice is a check on the record).
4. **The title's slices stay outside the tree.** `--offset` is the body address minus `0xCB04`
   (`font` `0x106`, tilesets `0x2106`/`0x4106`, entity frames `0x110D6`); fixtures in
   `CheckAssets.cs` are literals built in C#. Never commit `body-015C5A.bin` or the raw slices.
5. **`check-assets`'s row count is asserted in `validate.sh` by `grep -c '^  ok  '` (two spaces)**
   (`validate.sh:553-556`); every new row moves it — quote the count from the check's own final run
   in the record and the docs, never from an earlier slice. Other checks' prefixes differ
   (`check-sound` counts `'   ok '`), so never copy a neighbour's row pattern.
6. **SNDH today is a container proof, not a player.** `Sndh.Wrap`/`Read` prove the branches, tags
   and driver bytes round-trip (`identical: true`, 8 118 B, sha `bd5c93dd…`); the driver's timer
   install is an absolute `0x00036C0E` vector write, `sound_play` takes a channel-table index and
   replay flag rather than an SNDH subtune, and the tempo is MFP Timer A, not VBL. A "playable"
   claim needs the shim/relocation and an actual init/play/exit run — do not report `identical:
   true` as playability.
7. **The tracker decode is read from the engine, not from a guess.** The opcode map and table
   layouts are in `formats.md` §5.5, measured from `sound_step_channel 0x36E18` /
   `sound_track_command 0x36F2E`; the song table is 9 × 6 B (three big-endian word offsets relative
   to `0x3851E`), bookings 0..7 and 27 → songs 0..8, three timer-effect streams live outside the
   8 070-byte region. Pin the decoded output to the documented tables and assert it against
   `PsgRecorder`'s bus-wire capture (frame cut `Ticks.Frame` = 641 024) on the external driver.
8. **A fixture and a parser written together share mistakes.** In every slice, keep one row that
   reads a counter/derived value the fixture cannot fake (e.g. re-encoded byte length and a sha over
   decoded indices, a PNG `tEXt` field read back, a rendered register write's exact instant), and
   mutate one expected byte to see the row go red before restoring it.
9. **Don't absorb the adjacent tickets.** **#518** (`assets map`, filed above `df9abb78`) renders
   sub-screen maps and is a dependent of #485/#486 — not part of this batch; **#516** (audio WAV +
   per-frame sound-state log) is the S4/S8 instrument, not #487's decode.

## 5. Reading list

- Tickets **#485**, **#486**, **#487** (bodies carry the measured shapes, instances, asks and
  witnesses).
- `docs/handoffs/the-st-483-after-s3-assets.md` (S3 record); `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md`;
  raw slices in `.../work/body-project/assets/raw/` and `formats.md` §5.1–§5.5.
- `design/analysis-toolchain.md` §6 (assets and inputs), §7.1 (verbs), §9 (checks);
  `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (palette, planar layouts,
  sprites, PNG, PSG, SNDH).
- `src/TheST.Emulator/Analysis/Assets/{PlanarScreen.cs,Sprites.cs,Png.cs,Sndh.cs,PsgCapture.cs,AssetsCli.cs}`;
  `tools/validation-harness/CheckAssets.cs`; `scripts/validate.sh` (assets/input rows); `scripts/check-layers.sh`.
- `.hermes/skills/the-st-game-revival/references/{formats.md §5,tooling-gaps.md}` and
  `design/game-revival.md` §4.4/§5/§6.
