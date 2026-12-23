# #516–#518 — the output instruments (closing state): `sound-record` and `assets map` landed

**Closing state written 2026-12-23; executed and merged as `ed4bab4e` on `main`** (PR #532;
branch `516-518-output-instruments`: `6494db0a` #516, `188711dc` #518, `255087f6` the merge of
`origin/main` `e99e731f`, `99c8996b` the docs commit; the source tree hash `425999fb990c3f70cb9ad3e2`
is equal on the graded `255087f6`, on `99c8996b` and on the merged tip). The readings below were
re-taken on `255087f6`, the graded tree (gate stamp `runs/20261223T075520Z`). The after-record is
`docs/handoffs/the-st-516-518-after-output-instruments.md`. Both tickets are closed; no other brief
exists for them on `main`. Sibling brief: `the-st-517-519-verification-instruments.md` (#517 landed,
#519 open). Neighbouring briefs still open: `the-st-485-487-asset-decoders.md` (#485–#487),
`the-st-490-input-inject.md` (#490), `the-st-450-451-sound-records.md`.

## 1. What the tree hands you (on `255087f6`)

The two instruments exist and are graded; the next session extends or consumes them, it does not
build them again.

| mechanism | where | what it answers |
|---|---|---|
| `sound-record` verb (#516) | `src/TheST.Emulator/Analysis/Sound/{Wav,SoundRecord,SoundRecordCommand}.cs`, `Cli.cs` | `analysis-cli sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F] [--rate Hz] --wav out.wav [--log out.json] [--peek FRAME:ADDR:LEN]…`: boots as `probe` boots, `MachineDebugger.RunTo(frame × Ticks.Frame)`, pushes each new `Sound.Block` (`BlockCompletions`; `Sound.BlockCount` entries) through `BlockResampler(rate)`, writes PCM 16-bit **stereo** (the block's own pair — `channels: 2`, `channelRule: "stereo"`; nothing summed or decimated) to `--wav`; `--log` one JSON object a recorded frame `{frame, blocks, samples, peeks}` with `blocks` = `Sound.BlockCount` and `peeks` = `{address, bytes}` hex; `--from-frame` opens the window; `--out` stays the CLI payload file and the envelope is `{ok, verb, outBytes}`; `Wav.Read` validates the header |
| `assets map` verb (#518) | `src/TheST.Emulator/Analysis/Assets/AssetsCli.cs` (`AssetMap`) | `assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] [--tile-width N --tile-height N] [--planes 4] --map <offset> --cols <n> --rows <n> [--cell 2] [--index-mask M] [--scale 1] [--palette <16 words>] [--png <path>] [--png-roundtrip] [--rows-out <path>]`; tiles through `Tiles.Decode`; tile shape derived from `--tile-bytes` + layout (8 px wide for `plane-byte-rows`, 16 otherwise); cells big-endian, index = `value & --index-mask`; composed `PlanarImage` through `Png`/`PictureAsset`; `--rows-out` one text line a cell row (`2 × --cell` hex digits) — the ask's `--rows` names both the count and the file, so the text path is **`--rows-out`** |
| `check-sound-record` | `tools/validation-harness/CheckSoundRecord.cs`, `Program.cs`; `scripts/validate.sh` | Debug-only, prefix `^  ok  `, **33 `  ok  `**; literal tone ROM (PSG + LMC1992 via the Microwire) and silent control, header/length/channel rule, log vs a plain machine's own `Sound.BlockCount` frame by frame, `--from-frame`, `drops 0`, byte-identical re-run, refusals, mutated header refused |
| `check-assets` `TileMap` | `tools/validation-harness/CheckAssets.cs` | **64 `  ok  `** total (+10); literal two-tile 16 × 16 × 4 word-interleaved tileset behind a 16-byte header and a 3 × 2 cell grid; composed pixel sha256, PNG read back through `Png.Read`, rows text, determinism, `--scale 2`, `--index-mask 1`, refusals |
| docs | `design/analysis-toolchain.md` §6/§7.1/§9; `design/game-revival.md` §5; both registers' #516/#518 rows landed; `.hermes/skills/the-st-analysis-toolchain/references/assets-and-inputs.md` sections *Recording the sound out* and *Tilemap renderer* (also in the profile skill) | options, payload keys, traps |

Quick readings on `255087f6` (all builds `0 Warning(s), 0 Error(s)`; harness project 0/0 in both):

```
check-sound-record 33 ok        check-assets       64 ok
check-volume       64 ok        check-disasm       50 ok
check-reversec     102 ok       check-st-calls     48 ok
check-rebuild      39 ok        check-probe        42 ok
check-trace-diff   18 ok        check-citations    15 ok   (from #517, merged in 255087f6)
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host   (16 ok)
validate.sh PASS — runs/20261223T075520Z; G8 10.99 ms a frame (budget 11.50, 9.98 desktop), 68 221.3 pops a frame
```

## 2. The residue that is not these tickets' — and the next sitting

- **`assets map --layout plane-byte-rows` waits on #485.** `PlaneByteRows` is in the sibling
  session's commits in `/opt/data/the-st-wt/485-487-asset-decoders` (`a414d974` #485, `a083e5e0`
  #486, `84794479` #487 — not on `main` at closing). `AssetMap` already derives the 8-px-wide tile
  shape for that layout and reads through `Tiles.Decode`; cherry-picking `a414d974` in a scratch
  worktree builds clean and renders sub-screen 0 (see the after-record §5) — no change is owed here
  when #485 lands. Nobody needs to reopen #518.
- **`sound-record` with a key/stick schedule is #490's instrument** (`the-st-490-input-inject.md`,
  in execution in a sibling worktree): the verb has no injection option by its ask, so recording a
  title's tune through the verb alone needs that landing; #519 (below) adds the run's conditions on
  top of it.
- **Next sitting: #519** — A2 of `docs/handoffs/the-st-517-519-verification-instruments.md`
  (expect / stop-when, peek-diff, a reached-play report on the injection schedule). Its first slice
  is #490 if that is not yet on `main` (the brief says so). The other frontier being executed by a
  sibling is #485–#487 (`the-st-485-487-asset-decoders.md`); read `origin/main`'s handoffs before
  starting, as always.

## 3. Traps the record keeps

The full list is the after-record §3; the four that cost this session time: the block is stereo and
`Push` wants `entries × 2` shorts (pass `Sound.Block` whole with `entries = Sound.BlockCount`); a
bare fixture must select the 50 Hz field (`$FF820A = 0x02`) or `BlockCount` reads partial counts; a
guest writing only the PSG records silence (the LMC1992 selector/volume must be programmed through
the Microwire); `--out` is the payload file (the recording path is `--wav`) and `--rows` is the
count (the text path is `--rows-out`). G8 reads the box: quote `pops a frame` beside the ms and
name what else was running before calling a red row a regression.
