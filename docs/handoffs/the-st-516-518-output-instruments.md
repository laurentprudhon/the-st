# #516–#518 — the output instruments: the machine's sound to a WAV, and a tilemap to a PNG

**Brief written 2026-12-22 on `origin/main` `ec4ea3c4`** (readings taken on that tree in a throwaway
worktree; the §0 block was run end to end before this file landed). Two tickets filed 2026-12-22 from
the #505 sittings (the guide for a human reader; the missing-tooling register
`design/game-revival.md` §5 and `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`):
**#516** (the machine's PSG output recorded to a WAV, with a per-frame sound-state log) and **#518**
(a tileset and a cell grid rendered to a PNG and to text rows). Both are **general instruments** —
any boot, any image, any tileset, no one title's addresses or record layouts in the ask (the owner's
ruling: the register is title-agnostic). **The owner asked for one handoff file for #516 and #518 on
2026-12-22** — this is that file and the whole program for both; no other brief exists for them on
`main`. Sibling brief written the same day: `the-st-517-519-verification-instruments.md`. Neighbouring
briefs already on `main`: `the-st-485-487-asset-decoders.md` (**#485 is #518's prerequisite**),
`the-st-490-input-inject.md`, `the-st-479-depack.md`, `the-st-450-451-sound-records.md`.

## Ticket table (state on `ec4ea3c4`)

| ticket | the door | state on `ec4ea3c4` |
|---|---|---|
| **#516** | the sound out: `analysis-cli sound-record` — the sound block to a WAV, a per-frame log | **missing**: `Cli.Run` has no sound verb (`Cli.cs:49-65`); `probe`'s options carry no audio (`ProbeCommand.cs:18-24`, `:40-173`); no WAV writer anywhere (no `RIFF` in `src/TheST.Emulator` or `tools/analysis-cli`); the block exists — `Machine.Sound` (`Machine.cs:164`), `Sound.Block`/`BlockFirstTick`/`BlockCount` (`Chips/Sound.cs:1715,1718,1724`), `BlockResampler` (`Audio/BlockResampler.cs:34`) — and only the Host's page loop reads it (`Host/Program.cs:610-650`) |
| **#518** | the picture out: `analysis-cli assets map` — a tileset and a cell grid to a PNG and text rows | **missing**: `assets` has `screen sprite tile sndh rsc` only (`AssetsCli.cs:26-30`; usage `:18`, error `:31`); a PNG path exists (`Png.cs`, `PictureAsset`, `the-st-asset/1` `tEXt`) and only `assets screen` uses it today (`AssetsCli.cs:177`); its tile prerequisite **#485** (the plane-byte-rows tile layout) is open — `PlanarLayout` has `word-interleaved` and `contiguous-planes` only (`PlanarScreen.cs:7-22`) |

Order of work: **A1 #516 → A2 #518.** A1 is one verb, one writer, one check and nothing blocks it;
A2 reads its tiles through the tile decoder, so take #485 first (its brief `the-st-485-487-asset-decoders.md`, A1) if it is not yet on `main`.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-516; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 516-518-output-instruments /opt/data/the-st-wt/516-518-output-instruments origin/main
cd /opt/data/the-st-wt/516-518-output-instruments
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

Expected readings (re-taken on `ec4ea3c4`, 2026-12-22; the three builds print `0 Warning(s),
0 Error(s)`):

```
check-assets       54 ok      (verdict line: check-assets PASS)
check-volume       64 ok
check-disasm       50 ok
check-reversec     102 ok
check-st-calls     48 ok
check-rebuild      39 ok
check-probe        42 ok
check-trace-diff   18 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host   (16 ok)
```

The checks print counts on their `  ok  ` rows only; `check-assets`'s verdict line is `check-assets
PASS` with no number. The owner's images and scratch tooling live outside the-st
(`/opt/data/the-st-analysis/rick-dangerous/`); fixtures in the tree are literals only.

## 1. What the tree hands you, per ticket (on `ec4ea3c4`)

### #516 — record the sound block to a WAV

| the ticket's claim | the tree today |
|---|---|
| no verb records audio | `Cli.Run` dispatches sixteen verbs (`Cli.cs:49-65`: survey files extract prg disasm cfg decompile compile assets keys run session init library probe trace-diff rebuild) — none writes audio; `probe` (`Analysis/ProbeCommand.cs`) takes `--rom --floppy --frames --dir --insert-at --frames-csv --ram-at --ram-hit --peek --call-* --ring --trace --no-digest --picture-at --fdc-log --read-watch --write-watch --watch-from --watch-to` (`:18-24`), no audio option |
| the sound block is readable | `Machine.Sound` (`src/TheST.Machine/Machine.cs:164`); `Sound.Block` (`Chips/Sound.cs:1715`) — "16-bit signed stereo interleaved, `BlockCount` entries — the latest **completed** frame's, a stable copy" (the block is state; read mid-frame it answers the last published block); `BlockFirstTick` (`:1718`, −1 until the first frame ends); `BlockCount` (`:1724` — **5 008** entries on the colour raster, **3 507** on the SM124's); `BlockCompletions` (`:1727`); `BlockEntriesFilled` (`:1730`); `ChannelGain` (`:1733`) |
| the resampler exists | `BlockResampler` (`src/TheST.Emulator/Audio/BlockResampler.cs:34`): `BlockRate = 250_000` (`:40`), `ChannelCount = 2` (`:90`), ctor `(hostRate, capacity)` (`:75`), `Push(firstTick, block, entries)` (`:150`), `Take(dst)` (`:275`), `Read` (`:225`), `Pending`/`Produced`/`Consumed`/`Drops`/`DroppedSamples`/`LastDrop`/`Gain` (`:106-131`) |
| how the Host drains it | `src/TheST.Host/Program.cs:610-650`: per frame `Take(buffer, block, …)` → `resampler.Push(surface.FirstTick, block.AsSpan(0, surface.BlockSamples), surface.BlockEntries)` → `Take(pcm)`; `block` is sized `8 192 × ChannelCount` shorts, `pcm` `2 048 × ChannelCount` |
| no WAV writer | no `RIFF`/`fmt ` writer in `src/TheST.Emulator` or `tools/analysis-cli` (grep, 0 hits); PNG has one (`Analysis/Assets/Png.cs`), WAV does not |
| a Debug-only check precedent | machine-driving checks are Debug-only and answer a sentence in Release: `check-sound` (`tools/validation-harness/Program.cs:256-260`, "…the check drives the bus and reads the PSG's counters — Debug only…"); `check-sound` rows print `   ok ` (three spaces) and `validate.sh:627-641` counts `'   ok '`; `check-assets` prints `  ok  ` and `validate.sh:553-556` counts `'^  ok  '` |

### #518 — a tileset and a cell grid to PNG and text rows

| the ticket's claim | the tree today |
|---|---|
| the `assets` verb's kinds | `AssetsVerb` (`AssetsCli.cs:14`): `<kind> <file> [options]`, the switch on `arguments[0]` at `:25-31` — `screen`, `sprite`, `tile`, `sndh`, `rsc`; the usage text (`:18`) and the unknown-kind error (`:31`) name those five; `CheckAssets.cs:1246` asserts the error contains "unknown asset kind" |
| options are global and consumed per verb | `ParseAssetOptions(arguments, 2)` (`AssetsCli.cs:35-72`) accepts `--png`/`--png-roundtrip` for **every** kind; only `AssetScreen` (`:177`) writes one — `AssetSprite` (`:227`), `AssetTile` (`:262`), `AssetSndh` (`:295`), `AssetRsc` (`:347`) ignore them silently |
| PNG machinery | `Analysis/Assets/Png.cs` (`PictureAsset` `:14`, `Png.Write`, the `the-st-asset/1` `tEXt` carrying first word, palette and geometry — binary → PNG → binary identical) |
| tiles need #485 | `Tiles.Decode`/`Encode` (`Sprites.cs:293,319`) take a `PlanarLayout`; `PlanarLayout` has `WordInterleaved` and `ContiguousPlanes` only (`PlanarScreen.cs:7-22`); the 8-px row-interleaved layout (`plane-byte-rows`) is #485, open (`the-st-485-487-asset-decoders.md` A1) |
| no map verb | no `map` kind and no tilemap reader in `Analysis/Assets` (single-image screen, sprites, tiles, sndh, rsc only) |

## 2. The asks, in the order to take them

**A1 — #516, `sound-record`.**

1. **Verb** in `Cli.Run` (`Cli.cs:49-65`, next to `probe`):
   `sound-record --rom <tos> --floppy <image> [--frames N] [--from-frame F] [--rate 44100] --out out.wav [--log out.json] [--peek FRAME:ADDR:LEN]…`
   (`--floppy` mounted the way `ProbeCommand`/`ReplayProbe` mounts it; `--out` stays the payload file —
   the generic pre-parse consumes it — and the stdout envelope is the small `{ok, verb, outBytes, …}`
   shape, no host paths, byte-stable across two runs).
2. **Library** in `TheST.Emulator.Analysis` (e.g. `Analysis/Sound/SoundRecord.cs` + `Analysis/Sound/Wav.cs`):
   boot as `probe` boots; step frames with `MachineDebugger.RunTo(frame * Ticks.Frame)`; per frame
   whose `Sound.BlockCompletions` advanced, `resampler.Push(Sound.BlockFirstTick, Sound.Block[..Sound.BlockCount], Sound.BlockCount)`
   and drain `Take(pcm)` into the stream; write a RIFF/WAVE file, PCM 16-bit, `--rate` Hz; the log one
   object per frame `{frame, blocks, samples, peeks}`.
   **The channel rule is yours to state and record**: `Sound.Block` is **stereo interleaved**
   (`BlockResampler.ChannelCount = 2`) while the ask says mono — write two channels, or downmix by
   summing the pair and halving (never take every other sample: that is the left channel alone); say
   which in the record and assert it in the check.
3. **Witness** — literal fixtures only, in a Debug-only check (a new `check-sound-record` with its
   `Program.cs` case, or a clearly named section of an existing sound check; its own `validate.sh`
   row and count from the run):
   - a tiny guest program writing a PSG tone (`$FFFF8800` select / `$FFFF8802` data) — or the machine's
     own register path — run N frames → WAV exists, RIFF/WAVE header, PCM 16-bit, `--rate` Hz, sample
     count `N × rate / 50` within one block, samples non-zero;
   - a silent control run → zero samples, same length;
   - one mutated expectation (wrong rate or wrong length) observed red, restored;
   - the log's `blocks` per frame tracks `Sound.BlockCount` (5 008 colour / 3 507 SM124 — never
     hard-code 5 000).
4. **Docs** in the same commit: `design/analysis-toolchain.md` §7.1 (the verb row) and §9 (the check
   row, count from the run); `the-st-analysis-toolchain` → `references/assets-and-inputs.md` (the PSG
   capture section gains the recording path); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`
   row `#516` open → landed, and `design/game-revival.md` §5's row.
5. **External acceptance (not committed)**: on the owner's image, record a title's looping tune and a
   mission tune and quote the WAV lengths beside `ffprobe` in the after-record; the image and the
   WAVs stay in `/opt/data/the-st-analysis/`.

**A2 — #518, `assets map`.**

1. **Prerequisite #485**: if `plane-byte-rows` is not on `main` when you start, land it first per
   `the-st-485-487-asset-decoders.md` A1 (or wait for it). Do not write a second tile decoder —
   read tiles through `Tiles.Decode`.
2. **Verb**: a sixth `assets` kind `map` in `AssetsCli.cs` (`:25-31` switch; the usage text `:18`, the
   error text `:31` — add the word):
   `assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] --map <offset> --cols <n> --rows <n> [--cell 2] [--scale <n>] [--palette <16 words>] [--png <path>] [--png-roundtrip] [--rows <path>]`.
   Parse the new options in the verb's own handler (the global `ParseAssetOptions` accepts
   `--png`/`--png-roundtrip` for all kinds and silently drops what a verb does not consume) and make
   the check assert the files **appear**.
3. **Render**: cells big-endian in `--cell` bytes (default 2), the tile index the low bits declared by
   the option; compose cols × rows into a `PlanarImage` at `--scale` (default 1) and write through
   `Png`/`PictureAsset` so `--png-roundtrip` (re-reading the PNG's `tEXt` back into cells) holds;
   `--rows` writes one text line per cell row.
4. **Witness**: literal fixture (a two-tile tileset and a small map record written in the check) → a
   deterministic PNG (pixel digest/sha) and the rows text; a wrong cell observed red and restored;
   the count from the check's own final run and `validate.sh`'s assets row (`'^  ok  '`).
5. **Docs**: the same four docs (`tooling-gaps.md` row `#518` → landed; `design/analysis-toolchain.md`
   §6, §7.1, §9).
6. **External acceptance (not committed)**: one of the owner's sub-screen maps rendered from the body
   image and compared by eye with the guide's `img/` preview; record the offsets used.

## 3. The bar to reproduce

- **Analysis only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no new package;
  `net11.0`; the CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (16 ok);
  `TheST.sln` Debug and Release `0 Warning(s), 0 Error(s)`; the harness project's own build `0 Error(s)`.
- Each slice: the new check green with its own printed count, the §0 readings unchanged except the
  row the slice touches (quote both from the run), and the new rows proved red under one mutated
  expectation.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, its own
  `TMPDIR=/opt/data/cache/scratch-516`, no sibling harness; the machine readings and folds unmoved,
  **no bless owed** (analysis only).
- The external acceptance runs recorded in the after-record (not committed).

## 4. Traps

1. **The block is stereo and the ask says mono.** `Sound.Block` is 16-bit signed **stereo**
   interleaved (`BlockResampler.ChannelCount = 2`). Pick the rule (two channels, or a summed
   downmix) and assert it; reading every other entry gives the left channel alone — a half-volume
   mono WAV that looks fine.
2. **`Sound.Block` is the last completed block, and `BlockCompletions` is the counter that says a new
   one exists.** Read mid-frame the block answers the previous frame's; a loop that reads once per
   `RunTo` without checking the counter can push the same block twice. Compare `BlockCompletions` (or
   `BlockFirstTick`) before each `Push`.
3. **The block size follows the raster** (`BlockCount`: 5 008 colour, 3 507 SM124) — never hard-code
   5 000, and never size a buffer from a remembered number: the `Block` span's own length is the truth.
4. **Resampler drops are silent.** `BlockResampler` exposes `Drops`/`DroppedSamples`/`LastDrop`;
   a too-small `pcm` buffer or a `Push` before draining loses samples without an error. Drain every
   frame and assert `Drops == 0` in the check.
5. **`Ticks.Frame` = 641 024, 50 frames a second**; frame `f` opens at `f × Ticks.Frame`. `--rate`
   is the WAV's rate (the resampler's `hostRate`), not the block's 250 000 Hz.
6. **`--png` is parsed globally and ignored by kinds that do not consume it** (`ParseAssetOptions`,
   `AssetsCli.cs:35-72`): a slice that passes `--png` to `map` without wiring it in the handler gets no
   file and no error. Parse `--png`, `--png-roundtrip`, `--rows`, `--scale` in the verb and have the
   check assert the files appeared and round-trip.
7. **Adding a sixth kind moves two strings and one error assertion.** `AssetsCli.cs:18` (usage) and
   `:31` ("expected screen, sprite, tile, sndh or rsc"); `CheckAssets.cs:1246` asserts only
   `Contains("unknown asset kind")` — keep that prefix and add `map` to the list.
8. **Read tiles through `Tiles.Decode` after #485** — a second tile decoder is two authorities for
   one layout; the layout token lives in `PlanarLayout`/`Token`/`ParseLayout` (`PlanarScreen.cs`).
9. **`check-assets` counts `'^  ok  '` (two spaces)** (`validate.sh:553-556`) while `check-sound`
   counts `'   ok '` (three spaces) (`validate.sh:627-641`). A copied row with the wrong pattern
   prints "0 assertions" beside a green PASS.
10. **A check that drives the machine is Debug-only** — the Release branch answers a sentence and the
    `validate.sh` row runs `harness Debug`; follow the `check-sound` case (`Program.cs:256-260`).
11. **No owner data in the tree.** The `.st` image, the body image, the WAVs and the map PNGs of the
    external acceptance stay in `/opt/data/the-st-analysis/`; fixtures are literals built in C#.
12. **The ask is the general instrument.** Addresses, frame numbers and one title's record layouts
    belong in the after-record, never in a verb's signature or an option's default.

## 5. Reading list

- Tickets **#516**, **#518** (bodies carry the asks).
- `design/analysis-toolchain.md` §6 (assets and inputs), §7.1 (verbs), §9 (checks);
  `the-st-analysis-toolchain` → `references/assets-and-inputs.md`.
- `src/TheST.Machine/Chips/Sound.cs` (`Block`/`BlockFirstTick`/`BlockCount`/`BlockCompletions`),
  `src/TheST.Machine/Machine.cs:164`, `src/TheST.Emulator/Audio/BlockResampler.cs`,
  `src/TheST.Host/Program.cs:610-650`.
- `src/TheST.Emulator/Analysis/{Cli.cs,ProbeCommand.cs}`, `Analysis/Assets/{AssetsCli.cs,Png.cs,PlanarScreen.cs,Sprites.cs}`,
  `tools/validation-harness/{CheckAssets.cs,Program.cs}`, `scripts/validate.sh` (assets and sound rows),
  `scripts/check-layers.sh`.
- `docs/handoffs/the-st-485-487-asset-decoders.md` (#485 and the PNG/tile traps),
  `the-st-490-input-inject.md` (the injection schedule `sound-record` can combine with later),
  `the-st-450-451-sound-records.md`.
- `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`; `design/game-revival.md` §4.8/§5;
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s8-audio-check.json` (the S8 audio readings).
