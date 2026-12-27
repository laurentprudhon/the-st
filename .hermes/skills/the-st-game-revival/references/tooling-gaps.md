# The missing-tooling register (measured in S1, `#477`; extended in S3, S4, S5, S6 and the S7 screen)

State on `b169eac5` (the S5 code landing) and above `7ba0288c` (S6) / above `73dc7ebd` (S7) /
above `19734c74` (S8), all docs-only; S1's `0d98cd1e`, S2's `dfe5d75a`, S3's `0a04619e`, S4's `179ffb67` rows unchanged unless
marked landed); update the state cell when a ticket lands. **On the #560 tip (2026-12-27) every row
below is landed** (#479, #478, #485, #486, #487, #490, #516, #517, #518, #519) and the open tooling
is the map #549's book set — see "Open in the map #549" after the table.

| tool | state today | what it blocks | ticket / route |
|---|---|---|---|
| FAT12 **volume writer** | **landed S5** — `VolumeWriter.ReplaceFile` (`src/TheST.Emulator/Analysis/VolumeWriter.cs`): a same-size replace in place on the file's own chain, chain order, the rest of the volume byte-for-byte; `Volume` carries `LogicalImage`/`ClusterBytes`/`ClusterOffset` | putting a rebuilt file's bytes back on its cluster chain | #478 (closed) |
| **`.st` raw encoder** | **landed S5** — `StWriter.Encode`/`Write` (`src/TheST.Emulator/Media/StWriter.cs`), `StReader`'s inverse; length validated against `DiskImageLoader.LookupSize` | writing a rebuilt `.st` container | #478 (closed) |
| **`rebuild` verb** | **landed S5** — `analysis-cli rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]` (`Analysis/Rebuild.cs`, `Cli.RebuildVerb`); maps by the project's `project.json` source name or `--path`, reports `image.rebuiltSha256` beside `image.originalSha256` and `equal` | the S5 round trip: rebuilt PRG bytes equal original files, rebuilt image sha256 equals `05a43357…f580` | #478 (closed) |
| **`depack` verb + `check-depack`** | **landed #479** — `MedwayPack.Depack` (`src/TheST.Emulator/Analysis/MedwayPack.cs`, a pure file decoder: the six tokens, the LSB-first bit machine with the refill sentinel, the dead second seed, named `InvalidDataException` refusals) and `analysis-cli depack <file> [--out <prg>]` (`Cli.DepackVerb`; `--out` writes the decoded PRG, stdout keeps the one envelope); `check-depack` (`tools/validation-harness/CheckDepack.cs`, 22 `  ok  ` rows: a literal packed PRG covering every token, the header, the dead seed, the CLI envelope and `--out`, eight named refusals) | re-unpacking a packed title from the tree alone; a literal-fixture witness for the format | #479 (closed) |
| **`check-rebuild` row** in the harness and `validate.sh` | **landed S5** — `tools/validation-harness/CheckRebuild.cs`, `Program.cs` case, `validate.sh` row after `input-map`; 39 `  ok  ` rows | a graded witness for the rebuild | #478 (closed) |
| **8-px row-interleaved tile layout** (`assets tile`/`screen` have `word-interleaved` — width % 16 — and `contiguous-planes` only) | **landed #485** — `PlanarLayout.PlaneByteRows` (token `plane-byte-rows`), `assets tile`/`screen` accept it with an exact re-encode; `assets tile … --png … --png-roundtrip` writes the tile-sheet PNG (up to 16 columns; the `tEXt` metadata carries `sheet=tiles,<w>,<h>,<count>,<layout>`) and `Tiles.FromSheet` rebuilds the 8 192 tile bytes | PNG round trip of the font and both tilesets (witnessed on the owner's body: `font_8x8`/`tiles_level_a`/`tiles_level_b`, `identical: true`) | #485 (closed) |
| **unmasked 4-plane longword sprites** (`assets sprite` is five-field masked 16-px groups) | **landed #486** — `SpriteLayout.LongwordRow` (`assets sprite --layout longword-row`), `LongwordSprites.Decode`/`Encode` (32-px rows of four big-endian plane longs, all planes zero transparent), `--png`/`--png-roundtrip` writes the frame sheet PNG (`sheet=sprites,32,21,256,longword-row`) and `LongwordSprites.FromSheet` rebuilds the 86 016 frame bytes | PNG round trip + sprite-set decode of the frames (witnessed on the owner's body: 256 frames, `roundTrip: true`, `png.identical: true`) | #486 (closed) |
| **PSG tracker decode + real SNDH player** (`assets sndh` only wrapped an unmodified driver) | **landed #487** — `SoundTrackerDriver.Read`/`DecodeSong` (tables, pattern- and note-stream opcodes as the readers dispatch them), `TrackerEngine.Play`/`Tick`/`RenderSong` (the music path's per-tick YM2149 register writes), `SoundTrackerPlayer.Wrap` (the 44 absolute-long sites rebased by an init shim, subtune 0..8 → booking, play `sound_tick`, exit `psg_reset`); `assets sndh <driver> --player` and `assets sndh decode <driver> [--song n] [--frames n]` | a playable SNDH and a decoded song compared with the PSG capture (witnessed on the owner's driver: songs 0..8's 24 ticks render the same 268 register writes as the machine's `PsgCapture`) | #487 (closed) |
| **raw input injection on a floppy boot** (`keys <rom>` boots a ROM only; `probe --floppy` has no injection option; `boot --type` is gated on the desktop — on the title `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0` because the cracktro's `Crawcin` blocks before the desktop) | **landed #490** — `analysis-cli keys <rom> --floppy <image> --frames N [--scancode MAKE:DOWN:UP]… [--stick PORT:LEVELS:DOWN:UP]…` (`Analysis/Inputs/InputSchedule.cs`, `KeysCli.cs`): the disk mounts in drive 0 before `Start`, the raw schedule posts `Controllers.Press`/`Release` and `Controllers.Stick` on `Ticks.Frame`, and `injected[]` rows carry `kind`/`make`/`port`/`levels`/`downFrame`/`upFrame`; `check-input-inject`, 23 `  ok  ` | attributing the title's read sites (`0x3AE17` joystick port 1 record, `0x3AE18` scancode) to injected bytes from the tree alone; the live run of `enter_high_score`, the level-select screen and the epilogue (S6 static-only) | #490 (landed; the acceptance run is in `docs/handoffs/the-st-490-after-input-inject.md`) |
| **guide citation checker** (every citation in a guide resolves against the project's reverse C and the session store) | **landed #517** — `analysis-cli check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…` (`Analysis/Guide/GuideCitations.cs`, `GuideCli.cs`): the three classes kept apart (address token 5+ hex digits, `` `name` 0xADDR `` pair, backticked lowercase symbol mention), the four counts and the unresolved rows, exit 1 on unresolved; `analysis-cli excerpt <project> <function>` quotes a function's block verbatim, fenced; `check-citations` harness row (15 `  ok  `) | re-checking a guide's citations after an edit, for any title | #517 (closed) |
| **PSG audio capture** (the machine's sound block → a WAV, with a per-frame sound-state log) | **landed #516** — `analysis-cli sound-record --rom <file> [--floppy <image>] [--frames N] [--from-frame F] [--rate Hz] --wav out.wav [--log out.json] [--peek F:ADDR:LEN]…` (`Analysis/Sound/SoundRecord.cs`, `Wav.cs`): PCM 16-bit **stereo** (the block's own two channels) resampled through `BlockResampler`, the log one object a frame `{frame, blocks, samples, peeks}` with `blocks` = `Sound.BlockCount`; `check-sound-record` 33 `  ok  ` rows | the audio of any title from the tree alone — a tune's length, a loop, an effect's audibility | #516 (closed) |
| **tilemap renderer** (a tileset + a cell grid → PNG, and rows as text) | **landed #518** — `analysis-cli assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] --map <offset> --cols <n> --rows <n> [--cell 2] [--index-mask M] [--scale 1] --png map.png [--png-roundtrip] [--rows-out rows.txt]` (`Analysis/Assets/AssetsCli.cs` `AssetMap`): tiles read through `Tiles.Decode`, composed into a `PlanarImage` and written through `Png`/`PictureAsset`; the text path is `--rows-out` (the brief names `--rows` for both the count and the file); `check-assets` 64 `  ok  ` rows; the title's 8×8 tilesets read through `--layout plane-byte-rows` once #485 lands | a title's screen previews and generated listings from the tree alone | #518 (closed) |
| **inject run conditions** (expect/stop-when, peek-diff, a reached-play report) | **landed #519** — `keys` gains `--expect ADDR:MASK:VALUE`, `--stop-when ADDR:MASK:VALUE`, `--stop-when-pc LO:HI`, `--peek FRAME:ADDR:LEN`, `--peek-diff <file>` (`Analysis/Inputs/RunConditions.cs`): the run stops at the first frame boundary a condition holds (evaluated after that boundary's injections), the envelope gains `peeks[]` and `stop {reached, frame, kind, condition}` (always present; `kind` `expect`/`stop-when`/`stop-when-pc`), an `--expect` never held → `ok:false`, exit 1; `check-input-inject` sections 4–8, 44 `  ok  ` | a run that proves it was in the game before it measures | #519 (closed) |
| **unpacked-image project kind** | **not needed** — the unpacked image is a standard GEMDOS PRG (`601A`, tlen 227 246, empty relocation stream); `init`/`decompile` take it at base `0x0157D4` as a `prg` | — | none filed |
| the **process** (was one record `analysis/report.md` of #431) | landed in S1: `design/game-revival.md` + this skill | — | #477 |

## Open in the map #549 (the book's tooling, 2026-12-27)

| tool | state | what it blocks | ticket |
|---|---|---|---|
| **all-bookings sound render** (9 songs, 17 effect bookings, 3 timer lanes → clips + a catalogue) | **landed #561** — `TrackerEngine.TimerInterrupt` (the ISR is command 2's; effects continue in `sound_mix_update`), the body window for the timer streams, `PsgSynth`/`YmLevels` (the analysis synth), `TrackerBookings`, `analysis-cli assets sndh render <driver> --body <project> --wavs <dir> --catalogue <file>`; `check-sound-render` 24 `  ok  `; the 29 clips + `catalogue.json` + `render.py` in `the-st-software` `guide/audio/` | placing a player at every sound the book names (#562) | #561 (closed) |
| **level scene data** (screens, exits, spawns, collision masks, animation lists) | open | stitched maps (#564), overlays (#566/#567), the walkthrough's data | #563 |
| **`analysis-cli guide build` / `guide check`** (the self-contained book builder in the tree) | open — the HTML edition is the 2026-12-22 scratch build; `guide-schemas.md` (toolchain skill) is the ruled format | every chapter landing leaving the HTML stale | #565 |
| **the standalone book** (remove the project/session traces, with a gate) | open | the reader-facing artefact | #569 |
| **the compiler residue** | open — #612 (a data symbol as an operand value), #616 (a second label of a function cannot carry a store row), #620 (a field plus a constant is not an address term) | the last literal addresses of the body (6 × `0x3C341`, 2 sprite-frame pointers) | #612, #616, #620 |

## Workarounds available today

- Inputs: the landed `analysis-cli keys <rom> --floppy <image> --frames N [--scancode …]
  [--stick …] [--expect …] [--stop-when …] [--peek …]` (#490, #519) is the instrument; the scratch
  driver `/opt/data/the-st-analysis/rick-dangerous/work/s4-injector/` still holds what the verb does not —
  `sites` (read-site counters), `peeks` and the per-frame log (`scripts/<script>.json` → `results/`).
- Assets: the four screens round-trip with `assets screen`, the sound engine wraps with `assets
  sndh` (`process.md` §4.2), and the font/tilesets/entity frames decode with `assets tile --layout
  plane-byte-rows` (#485) and `assets sprite --layout longword-row` (#486); `assets map` (#518)
  renders a tileset + cell grid. The raw slices are in the projects' `assets/raw/` and their
  layouts are in `formats.md` §5.2/§5.4.
- Unpack: `analysis-cli depack <packed PRG> [--out <out.prg>]` (#479, the tree's own decoder; the
  external witness `RICK.DAT` → sha256 `3401459f…`, header `601A`/tlen 227 246/0 fixups), or the
  S1 reference script `python3 /opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py <RICK.DAT>
  <out.prg>` (pure file, no run-time state; or take the RAM dump with `analysis-cli probe --ram-at F`
  and cut the text at the base).
- Decompile the unpacked image: `analysis-cli init … --prg rick-unpacked.prg --base 0x157d4` (it is
  a PRG; no wrapper).
- Byte-identical `RICK.DAT` rebuild material: the packed file's own project
  (`init --prg RICK.DAT --base 0x157d4`) compiles back to the file's bytes with the 99 178-byte
  payload as opaque data — so a rebuild witness for the files does not need a packer. Re-packing
  the unpacked image back to `RICK.DAT` would (the format is documented; a packer is not built).
- Rebuild the disk (S5): `analysis-cli rebuild work/rickdat-project --image 05a43357dff2f9ab.st
  --write step1.st`, then `analysis-cli rebuild project --image step1.st --write step2.st` — each
  envelope's `image.rebuiltSha256` equals the original's (`05a43357…f580`); `RUN.S` preserved.
  Same-size replaces only, and the encoder writes `.st` (see `process.md` §4.4).
- Audio (S8): `analysis-cli sound-record --rom <rom> --floppy <image> --frames N [--from-frame F]
  --wav out.wav --log out.json [--peek F:ADDR:LEN]…` records the machine's sound block (landed
  #516; stereo 16-bit PCM at `--rate`, the log one object a frame with `blocks` = `Sound.BlockCount`
  and the caller's peeks). Check a clip by `ffprobe` and by the page's own decoder
  (`decodeAudioData`), never by a headless `<audio>` probe — `readyState 0` for `data:`, `blob:`
  and `http:` alike. The game's own sound id and state byte are peeked per frame (this title's two
  words: `process.md` §4.9, `formats.md` §5.6).
- Injection: a schedule must reproduce every press of the title's measured start flow
  (`formats.md` §5.6) before it measures anything — a missing press leaves the machine on the
  title screen and reports no error. The run conditions are `--expect`/`--stop-when`/`--peek-diff`
  (#519, landed).
- Guide: the citation checker is the tree's `analysis-cli check-citations <guide-dir> --project <p>…
  --store <analysis.json>` (#517; the scratch `work/guide-citations.py` was its first version);
  `analysis-cli excerpt <project> <function>` quotes a block verbatim. The guide lives in
  `the-st-software` `revivals/rick-dangerous/guide/` (17 markdown files, `img/`, `audio/`), and its
  self-contained `rick-dangerous-guide.html` is the 2026-12-22 scratch build (`process.md` §4.6)
  until #565 lands the builder. `process.md` §4.5 has the citation rules and the
  driver-with-peeks recipe that settled the P-pause question.

## Notes for the tickets

- A decoder added to `TheST.Emulator.Analysis` must keep `src/TheST.Machine` untouched, no new
  packages, net11.0, CLI references `TheST.Emulator` only (`scripts/check-layers.sh` PASS).
- Harness checks use literal fixtures (no image committed); each check gets its `Program.cs` case
  and a `validate.sh` row with the check's own `ok` prefix and a count taken from the run.
- The owner's image and derived game files stay outside `the-st`
  (`/opt/data/the-st-analysis/rick-dangerous/`).
