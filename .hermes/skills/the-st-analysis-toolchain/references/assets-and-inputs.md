# S5 asset and input formats — constants and record shapes

Format facts and fixture constants for `src/TheST.Emulator/Analysis/Assets` and `Analysis/Inputs`.

## Palette

| item | rule |
|---|---|
| ST word | `$0RGB`: R bits 8-10, G bits 4-6, B bits 0-2 (a 3-bit channel) |
| painted word | Shifter rotates the latch: `Rotate(latch) & $0FFF`, 4 bits a channel (STE 12-bit) |
| example | latch `$0777` paints `$0EEE` |
| painted expansion | each 4-bit nibble x 17 (the frame wire's arithmetic) |
| ST expansion | each 3-bit field x 255 / 7 |
| source | `VideoView.Palette(i)` = the 16 latches; `VideoView.Palettes` = the most recent committed frame's set |

## Planar screen

- Geometry from `VideoView.Mode`: low 320 x 200 x 4, medium 640 x 200 x 2, mono 640 x 400 x 1.
- Video base `MemoryView.ScreenBase` (`$44E`); an explicit base may be passed for a fixture.
- Decode: word-interleaved (plane words interleaved 16 pixels a group), contiguous planes, or
  plane-byte-rows (#485: each row carries plane 0's bytes then plane 1's …, `width / 8` bytes a
  plane; bit 7 the leftmost pixel; an 8 × 8 four-plane tile is 32 B, eight rows of four plane
  bytes, width % 8), as `PlanarGeometry.Layout` data. Token `plane-byte-rows` (the layout tokens
  are `word-interleaved`, `contiguous-planes`, `plane-byte-rows`).
- Low-res pixel `(x, y)` -> tube face: column `112 + 2x` (`Video.LeftBorderColumns`),
  row `FaceRow(63 + y) = ceil((63 + y) * 758 / 313 - 0.5)`; `63` is `SystemControlUnit.FirstActiveLine`,
  313 lines x 2 048 ticks a frame, 200 active lines.
- Reference oracle: `VideoView.DecodePlanar` (index for index) and the committed `FrameSnapshot`
  (pixel for pixel).

## Masked sprites and tiles

- Rows of 16-pixel groups; each group is 5 big-endian 16-bit fields: mask, plane 0, plane 1,
  plane 2, plane 3. Set mask bit = transparent (index recorded 0); plane 0 is the LSB.
- Longword-row sprites (#486): 32-pixel groups of four big-endian 32-bit planes (plane 0 at +0,
  plane 3 at +12; bit 31 the leftmost pixel); 16 B a group; no mask field — a pixel with all four
  plane bits clear is transparent (`~(p0|p1|p2|p3)`). Width % 32. `SpriteLayouts.Token`/`Parse`:
  `masked`, `longword-row`. CLI `assets sprite … --layout longword-row [--png … --png-roundtrip]`;
  the sheet rule is `sheet=sprites,<width>,<height>,<count>,longword-row` and `LongwordSprites.FromSheet`
  partitions it back.
- Tile set: consecutive planar images of one `PlanarGeometry` (any of the three layouts).
- Tile sheet PNG (#485): `Tiles.ToSheet` composes a tile set into one `PlanarImage` (up to
  `Tiles.SheetColumns` = 16 tiles a row, unused cells index 0); the PNG's `tEXt` metadata carries
  `;sheet=tiles,<width>,<height>,<count>,<layout>` and `Tiles.FromSheet` partitions the picture back
  from that rule alone. CLI: `assets tile … --layout plane-byte-rows --png <out> --png-roundtrip`
  writes it and asserts the round trip (`png.identical`); `--png-roundtrip` without `--png` still
  runs the round trip in memory. `--offset` and the other integer options accept `0x…`/`$…` hex.

## PNG (`Assets/Png.cs`)

- Indexed 8-bit PNG written/read over `System.IO.Compression`: IHDR, PLTE (painted colours), one
  `tEXt` chunk keyword `the-st`, IDAT (zlib, filter 0), IEND; CRC-32 validated on read; filters 0-4
  accepted on read.
- Metadata schema `the-st-asset/1`: first word, palette words, geometry (width, height, planes,
  layout); an optional `sheet=<kind>,<width>,<height>,<count>,<layout>` field carries a tile or
  sprite sheet's partition rule (#485/#486). `binary -> PNG -> binary` must be byte-identical.

## PSG capture (`Assets/PsgCapture.cs`)

- Source of truth is the shared bus wire `Wires.Bus`. #451 gave `Channels.PsgRegisters` (0x4B) its
  anchor: one record per **accepted data-port write** from `Sound.Register`, `Mask = 0xFFFF`,
  `Value = (register 0-15 << 8) | byte` (the byte as the port received it, before the register's
  mask); a select write and the writes the chip ignores (odd alias, data write with no register
  selected) append nothing. `Channels.PsgEnvelope` (0x4C) stays empty — the counters are arithmetic
  by ADR 0013 §4, a named exception like `TimerD`. The capture itself still reads the bus wire,
  unchanged: its writes equal the anchor in register and value, but the capture cuts at the CPU's
  **assertion** record while the anchor is stamped at the **answer** instant (the release record,
  +16 ticks in the fixtures) — `check-sound` compares anchor to bus cycle instant for instant.
- A captured write is a data-port store (`$FF8802`) to a selected register 0-15; select-port writes
  (`$FF8800`) and ignored writes (odd aliases, select values >= 16, `$FF` read-backs) are counted
  apart.
- Decode the page `$FF8800-$FF88FF` with the chip's own lane rule (byte cycle in the low lane, word
  cycle high byte).
- Frame cut: `Ticks.Frame` = 313 x 2 048 = 641 024 ticks (20.032 ms); frame `f` opens at
  `f * Ticks.Frame`.

## STE DMA sound capture (`Assets/SteDmaCapture.cs`, #450)

- Types: `SteDmaCapture` — `Blocks` (`ImmutableArray<FrameBlock>`, the completed blocks in order),
  `Writes` (`SteDmaWrite(Instant, Block, Register, Value)`), `Loads` (`SteDmaLoad(Instant, Block,
  Word)` — `SLOAD`), `Requests` (`SteDmaRequest(Instant, Block, Level)` — `SREQ`),
  `MicrowireCommands` (`SteDmaMicrowireCommand(Instant, Block, Word)`), `MicrowireTransfers` /
  `MicrowireAborts`, plus `BlockOf(instant)` and `WritesIn`/`LoadsIn`/`RequestsIn`/`MicrowireIn`.
  `SteDmaRecorder(Machine)` — the `PsgRecorder` shape: `RunTo(instant)`, `Capture()`, `Clear()`.
- Three decisions: (1) samples are the chip's committed `FrameBlock` through
  `FrameSnapshotProjection.Of` (never a second oscillator); the programmed writes come from the
  shared bus wire because `Channels.AudioFifo` (0x4D) has no writer; `SREQ`/`SLOAD` are the chip's
  wires and the commands its `MicrowireLog`. (2) The block cut is the completed block's own
  `FirstTick` stamps, not `Ticks.Frame`: the reset 60 Hz field is 263 x 508 x 4 = 534 416 ticks
  (where `Ticks.Frame` = 641 024). (3) The LMC1992's volume is the Microwire command stream, kept
  by block index — the machine's only volume record.
- Canonical register addresses and values (`SteDmaWrite.Register`, `.Value`): `$FF8920` SAMPMOD
  (`low byte & $83`), `$FF8922` Microwire shift word (the word written; a byte write duplicates
  the byte on both halves, `byte * $0101`), `$FF8924` its mask; the SCU channel's odd bytes
  `$FF8901` SCNTL (`& $03`), `$FF8903/05/07` base and `$FF890F/11/13` top (high `& $3F`, mid full,
  low `& $FE`). A word at an even address `$FF8902-$FF8912` stores its low byte into the odd
  register; the count triple `$FF8909/0B/0D` is read only and ignored.
- Slot collision (fixed by #528): `Sound.MicrowireLog` has its own slot `0x55` and
  `Channels.BlitterCommand` keeps `0x44`; the recorder reads by channel and keeps only records
  whose `Driver` is the Sound chip (a defensive filter now). Moving a slot moves both digest and
  stream of both tubes when the boot writes that channel's records — EmuTOS's `lmc1992_init`
  writes one Microwire volume command at boot (frames 6–12), so #528 moved the folds and the
  SCU wake chain (hash only, wakes identical).
- Witness: `check-assets` section 9 (`SteDmaChecks.cs`, 19 rows) — a literal bare-machine 68000
  program (mask `$0FFE`, sample buffer `0x1234 0x5678 0x9ABC 0xDEF0` at `$400` with top `$408`,
  base/top, SAMPMOD 3, one Microwire transfer aborted by a mask write, the four LMC frames,
  SCNTL `$03`) run 3 frames; 15 programmed writes, 3 blocks (5 008 entries at 0/641 024/1 282 048),
  `SLOAD` = `SoundFetches` = 3 003, `SREQ` = `RequestEdges` = 4 740, 5 transfers / 1 abort /
  4 LMC frames, and a 60 Hz run whose block 1 is at 534 416 ticks; plus #527's two rows (the
  60 Hz nominal 2 032 × 263, the block's 4 175 entries) and #528's two (two channels on two
  slots, each log holds only its own driver's records). `check-assets` total: 113 `ok` on the
  #528 tree (92 from #485–#487/#516/#518 + 15 #450 + 2 #451 + 2 #527 + 2 #528).

## Recording the sound out (`Analysis/Sound/SoundRecord.cs`, `Wav.cs`, `sound-record`, #516)

- `analysis-cli sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F]
  [--rate Hz] --wav out.wav [--log out.json] [--peek FRAME:ADDR:LEN]…`. `--wav` is the recording
  and `--log` its per-frame array; `--out` stays the generic payload file (the CLI's pre-parse
  consumes it and prints `{ok, verb, outBytes}`), so the recording path is named apart.
- The source is `Machine.Sound`: `Sound.Block` is the latest **completed** block (16-bit signed
  **stereo interleaved**, `BlockCount` entries = 5 008 on the 50 Hz colour raster, 3 507 on the
  SM124's), stable mid-frame. Push only when `Sound.BlockCompletions` advanced (comparing the
  counter is what stops one block being resampled twice); the block's `Sound.BlockCount` is the
  entry count, and `BlockResampler.Push(firstTick, Sound.Block, entries)` reads `entries × 2` shorts
  — the published buffer is 2 × `BlockEntries` shorts, so slice `Block` by `entries × 2` (or pass
  the whole span with `entries`).
- The resampler is the Emulator's own `BlockResampler(hostRate)`: 250 000 Hz block grid → the WAV's
  rate, phase carried across blocks, linear interpolation. Drain `Take(pcm)` until it answers 0
  after every push and assert `Drops == 0` — a small buffer or a late drain drops samples silently.
- **Channel rule: two channels, the block's own.** The WAV is PCM 16-bit stereo at `--rate`
  (default 44 100), written from the interleaved pairs as they stand — never every other sample
  (that is the left channel alone at half power) and not downmixed. The payload states
  `channels: 2`, `channelRule: "stereo"`.
- The log is a JSON array with one object per recorded frame: `{frame, blocks, samples, peeks}` —
  `blocks` is `Sound.BlockCount` of the block pushed that frame (0 when no completion), `samples`
  the output samples produced that frame, `peeks` the `--peek` answers as `{address, bytes}` hex.
  `--from-frame F` runs frames 1..N but records from F on (fresh resampler at F).
- **A bare fixture must select the 50 Hz field** (write `$02` to `$FF820A`; `SyncLatchWrite(0x02, 0)`
  is the host form): the reset field is the 60 Hz one (534 416 ticks), shorter than `Ticks.Frame`,
  so the block turns over mid-harness-frame and `Sound.BlockCount` reads partial counts (526 in the
  check's first try) instead of 5 008. TOS sets the field early in a real boot.
- **A guest that only writes the PSG records silence**: the LMC1992's selector gates the PSG
  (`LmcPsgPasses` needs `INPUT1`, `$01`) and its volume/faders start at −80 dB. Program the LMC
  through the Microwire (`$FF8924` mask `$0FFE`, then `((command << 1) | 1)` to `$FF8922` with
  `command = (2 << 9) | (function << 6) | value`: function 0 selector 1, 3 volume 40, 4/5 faders 20,
  1/2 tone 6), spacing writes past the 512-tick shift.
- `check-sound-record` is the witness: literal tone ROM + silent control, header/length/channel
  rule, log reading the machine's own `Sound.BlockCount` (compared frame by frame with a plain
  machine run), `--from-frame`, byte-identical re-run, refusals — prefix `^  ok  `, Debug only.

## Rendering every booking to a clip (`assets sndh render`, #561)

- `analysis-cli assets sndh render <driver> [--body <project-dir>] [--booking N] [--replay 0|1]
  [--max-frames N] [--wav <file>] [--wavs <dir>] [--catalogue <file>]`. `<driver>` is the raw
  8 070-byte region (never the SNDH wrapper). `--body` names the **ROM-kind** body project whose
  manifest image holds the timer lanes' streams — they live outside the region at absolute body
  addresses (`0x3FB72`, `0x418DE`, `0x42994` on Rick Dangerous) and are read through the engine's
  body window (`TrackerEngine(driver, body, bodyBase)`); a timer lane with no `--body` is refused by
  name at the pointer. `--wavs <dir>` writes `booking-NN.wav`; `--wav <file>` needs `--booking N`.
- **What ends a booking is the engine's own word** (`TrackerBookings.RenderBooking`): a song with
  replay 0 to the tick whose `sound_tick` calls `psg_reset` (`Mode` 0, writes R7=$FF), a song with
  replay 1 one tick earlier at the loop point (`Finished`, the reload is not rendered), an effect
  when `EffectSounding` goes false (flag bit 7 of the voice Play used: the release's end or
  `sound_voice_mute`), a timer lane when its stream's zero byte stops the timer (`Mode` 0, shadow
  TACR 0) — plus one quiet VBL (the next `sound_tick`'s mix update writes R7 = the muted shadow).
- **The Timer A ISR is ported** (`TrackerEngine.TimerInterrupt`): one byte from the cell, a
  non-zero byte indexes the three 1 024-byte lanes at `0x373B8 + byte×4`, and each lane's longword
  is **one register write — the register in byte 0 and the data in byte 2** (the long at $FF8800
  hits select+data on the even bytes; the odd bytes are the YM's void aliases). A zero byte stops
  the timer with replay 0 or reloads the cell from `sound_timer_stream` with replay set. The rate
  is the MFP's 2.4576 MHz over the TACR prescaler (/4,/10,/16,/50,/64,/100,/200) and TADR (0 = 256):
  the real timer table's entry 0 (TACR 6, TADR 5) is 4 915.2 Hz, so the three lanes on Rick
  Dangerous are 1.58 s / 0.92 s / 1.10 s. Step the ISR with an accumulator in MFP clocks over the
  250 kHz grid — the events do not fall on the step lattice.
- **Effects are continued by the mix update, not the ISR** (measured, #561): `Play` command 1
  writes the record's initial channel into voice 2 (replay≠0) or the toggle, sets mode 0, and each
  following `Tick` runs `sound_mix_update` — the voice's attack/decay/sustain/release ramp and its
  duration countdown (the record's `level` at +12) until the mixer's mute bits return. The guide's
  "the continuation is the Timer A ISR" is wrong for command 1; the ISR belongs to command 2.
- **The synth is the analysis layer's own** (`PsgSynth` + `YmLevels`, `src/TheST.Emulator/Analysis/Sound/`):
  the chip's 250 kHz counter grid (tone dividers, noise LFSR `0x12000`, envelope position/shapes),
  the mixed level through the measured 16×3 table, box-averaged onto 44.1 kHz mono. `YmLevels` is a
  transcription of the machine's internal `Ym2149Volume` (the analysis layer may not edit
  `src/TheST.Machine`); `check-sound-render` asserts all 32 768 triples equal `Ym2149Volume.Sum`
  and the four-to-five map equals `FiveBit`, and compares the synth's levels with a machine block
  for one PSG tone (the block carries the LMC's 0 dB gain, `Sound.ChannelGain`). Unipolar, no DC
  removal — the machine's `Sound.Block` scale.
- **The engine's own end word for an effect is the voice's flag bit 7** (`EffectSounding`: set by
  `Play`'s `bset #7` and cleared by the release's end or `sound_voice_mute`), never the mixer byte —
  the mixer shadow starts as the driver image's own byte (`$FF`, all sources off, at `0x37026`), so a
  fixture driver zeroed at that offset never returns to the muted value under a mixer-based end rule
  and every fixture effect runs to the frame cap (measured: 4 000 frames). Copy that byte into the
  fixture driver and end on `EffectSounding` in the renderer. A fixture body for `--body` is a
  ROM-kind project manifest whose `original.image` is the whole body, and it has to carry each timer
  stream at the exact address its channel-table entry names.
- **Prove the non-silence row is two-sided**: feed the empty-stream clip to the row's own predicate
  and watch it fail, then take it out and watch it pass — a negative proof that only asserts the
  clip is zeros leaves the row itself untested.
- `check-sound-render` is the witness (24 `  ok  `, Debug): the table equality, the synth against the
  chip, a literal 29-booking driver + body (9/17/3, ended, non-silent, negative proof on an empty
  stream, byte-identical second render, loop length, effect end, ISR rate/lanes/stop), and the
  verb's envelope, WAVs, catalogue, re-run and named refusals.

## Tilemap renderer (`assets map`, #518)

- `analysis-cli assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>]
  [--tile-width N] [--tile-height N] [--planes 4] --map <offset> --cols <n> --rows <n>
  [--cell 2] [--index-mask M] [--scale 1] [--palette <16 words>] [--png map.png]
  [--png-roundtrip] [--rows-out rows.txt]`. Offsets and `--index-mask` accept `0x…`/`$…`;
  other numbers are decimal.
- **The brief names `--rows` twice** (the grid's row count and the text file). The count is
  `--rows <n>`; the text output path is **`--rows-out <path>`**.
- Tiles are decoded through `Tiles.Decode` (never a second decoder) in the layout the geometry
  names. Tile shape: default width 8 for `plane-byte-rows` (one byte a plane a row) and 16 for
  `word-interleaved`/`contiguous-planes` (one 16-px group); height = `tile-bytes ÷ (width × planes ÷ 8)`;
  both overridable with `--tile-width`/`--tile-height`, and the geometry must come to exactly
  `--tile-bytes`.
- Tiles available = `(file.Length - tilesetOffset) / tileBytes`. Cells are big-endian `--cell`
  bytes (1..4, default 2); the tile index is `value & --index-mask` (default the cell's full
  width). A cell naming a tile past the tileset is refused with its (col,row) and index.
- `--scale n` replicates every pixel n × n; the composed `PlanarImage` is written through
  `PictureAsset`/`Png` so the PNG's `tEXt` carries its geometry and palette and
  `--png-roundtrip` refuses a failed binary round trip. `--rows-out` writes one line per cell
  row of the masked tile indices as zero-padded hex (`2 × --cell` digits), space-separated.
- Payload keys: `ok, verb, asset("map"), geometry, width, height, planes, layout, tilesetOffset,
  tileBytes, tileWidth, tileHeight, tileCount, maxTile, mapOffset, cols, rows, cell, indexMask,
  scale, firstWord, indicesSha256, palette, png{…}, text{lines,bytes,sha256}`.
- `check-assets` section `TileMap` is the witness (10 rows): literal two-tile 16 × 16 × 4
  word-interleaved tileset, a 3 × 2 map of 2-byte cells, composed pixel sha256 vs the tiles built
  independently, PNG read back through `Png.Read`, rows text, determinism, `--scale 2`,
  `--index-mask 1`, the refusals.

## Animated GIF (`Assets/Gif.cs`, `assets gif`, #568)

- Types: `GifFrame(width, height, indices)` (`IndexAt`, `Scaled(factor)` nearest-neighbour, `SameAs`),
  `AnimatedGif(palette, frames, delayCentiseconds = 4, loop = 0, transparentIndex = 0, scale = 1)`
  (refuses frames of unequal size and any index >= `palette.Count`), `Gif.Write`, `Gif.Read` →
  `GifReadBack` (`Width`, `Height`, `Palette` as `Rgb24`, `Frames`, `Delays`, `Loop`, `LoopBlocks`,
  `TransparentIndex`, `EveryFrameTransparent`).
- Bytes: `GIF89a`; logical screen w/h LE (the scaled size); packed `0x80 | (7 << 4) | (exp - 1)`, the
  global colour table `2^exp >= palette.Count` entries of `Palette.Colour(i)` (the STE 12-bit
  rotation expanded nibble × 17 — the same colour the PNG codec writes); one NETSCAPE2.0 application
  block `21 FF 0B "NETSCAPE2.0" 03 01 lo hi 00` (loop 0 = forever); per frame a graphic control
  extension `21 F9 04 (2 << 2) | 1 delayLo delayHi transparent 00` (disposal 2, restore to
  background — disposal 1 leaves the previous frame showing through transparent pixels), an image
  descriptor `2C` (left 0, top 0, w, h, packed 0), the minimum code size (`max(2, bits)`; 4 for a
  16-entry table), the LZW data in 255-byte sub-blocks + `00`; trailer `3B`. No timestamps, no
  comments: two writes are byte-identical.
- LZW: clear `1 << minCodeSize`, end `clear + 1`, first free `clear + 2`, initial width `min + 1`;
  emit a code, add `(prefix, symbol)` at `nextCode`, bump the width when `nextCode > (1 << width)`
  (encoder; the decoder bumps after adding when `nextCode == (1 << width)`), emit a clear and reset
  the table when `nextCode == 4096`; codes pack LSB-first into bytes, sub-blocks of 255. Reader:
  `code < clear` is a literal, `code == nextCode` the KwKwK case (`prev + prev[0]`), a code naming no
  entry is refused by name. An index equal to the palette count (16) in a 4-bit stream is emitted as
  a literal of 16, which a decoder reads as `clear + 2` and refuses (`an LZW code 18 names no
  entry`) — hence `AnimatedGif`'s index check.
- CLI: `assets gif <frames-file> --width W --height H --frames i,j,… [--count N] [--offset N]
  [--planes 4] [--layout longword-row] [--delay 4] [--loop 0] [--transparent 0] [--scale 1]
  [--palette <16 words>|--palette-file <32 bytes>] [--write <path.gif>]` — frame indices of a
  longword-row sprite file in play order (repeats allowed: `--frames 46,47,46,48`); `--count`
  defaults to `(file.Length - offset) / frameBytes`. Title-agnostic: no game address, no title
  constant. Payload: `width/height/scale`, `sourceFrames`, `frames[]`, `frameCount`,
  `delayCentiseconds`, `loop`, `transparentIndex`, `paletteSource` (`words`|`file`|`machine-default`),
  `paletteEntries`, `bytes`, `sha256`, `signature`, and `roundTrip{width,height,frames,
  delayCentiseconds,loopBlocks,loop,transparentIndex,everyFrameTransparent,paletteEntries,
  paletteEqual,framesEqual,delaysEqual,identical,deterministic}`.
- Witness (`check-assets` `GifWriter`, 7 rows): three literal 8×3 frames round-tripped (canvas,
  16-entry table equal to the palette's colours, every index, delay 4 cs on every frame, one
  NETSCAPE block with loop 0, transparent index 0 on every frame), byte-identical second write,
  2× scale (16 × 6, every pixel a 2 × 2 block), the one-corrupted-byte negative proof (corrupted
  signature refused, a colour-table byte makes the palette unequal, an LZW byte changes the
  picture), the CLI verb with `--palette-file` and `--write`, and the refusal of a frame index the
  file does not carry. `check-assets` 120 ok with it.
- **The writer is proved twice**: the round trip through the tree's own reader is self-consistency
  only. Decode a written GIF with an independent decoder as well (a real browser: `img.complete &&
  img.naturalWidth`, sample one transparent and one opaque pixel), and when a Python generator must
  produce the same pictures, port the same LZW rules and `cmp` the two outputs — with the same
  palette, order, delay and scale they come out byte-identical.

## SNDH (`Assets/Sndh.cs`)

- Layout: `bra.w` entry branches at 0 (init), 4 (exit), 8 (play); `'SNDH'` at 12; each tag is 4
  ASCII bytes + big-endian 32-bit length + data padded to even; `'HDNS'` + zero terminator; then the
  unmodified driver. `Read` resolves the entries relative to the code and returns tags + code.
- Tracker decode (`Assets/SoundTracker.cs`, #487): `TrackerLayout` holds every offset of the driver
  region (8 070 B; body base `0x367FC`; four linear-decodable code spans `0x000..0x2F8`,
  `0x3F6..0x486`, `0x506..0x82A`, `0x87A..0xB10`). `SoundTrackerDriver.Read` validates the length,
  that each span linear-decodes to its exact end with the tree's own reader, and the table ranges;
  `DecodeSong` answers the pattern-stream opcodes (selector `<0x80`, tick count `0x80..0xBF` low
  five bits, scratch write `0xC0..0xFD` + byte, `0xFE` + transpose, `0xFF` end) and the note-stream
  opcodes (`<0x80` note / `0x7E` hi lo raw period / `0x7F` rest, each + duration byte,
  `0x80..0x88` instrument from the scratch slot, `0x89..0xBF` flag nibble, `0xC0..0xFD` effect —
  `0xC2` alone, the others skip 3 bytes — and `0xFF` end). Selector words are read unbounded at
  `0x386EC + selector*2`: selectors 51..54 land on envelope row 0 (`03DE..03F6`, inside the
  1 032-byte blob); a word past the blob is refused by name.
- Tracker engine (`TrackerEngine`): the music path transcribed — `Play(booking, replayFlag)` is
  `sound_play`, `Tick()` is `sound_tick` (mix update, then the channel step), each answering an
  `ImmutableArray<TrackerRegisterWrite>`; `RenderSong(driver, song, ticks)` prefixes the first
  tick with `Play`'s writes.
- SNDH player (`Assets/SoundTrackerPlayer.cs`, #487): `FindRelocations` scans the code spans with
  the disassembly reader for absolute-long operands and long immediates whose value lies in the
  region (the timer install's `move.l #$00036C0E,$134` immediate included); `Wrap` appends the
  relocation table (count word + 4-byte offsets), the 9-word subtune table (booking per song) and
  the init shim (delta from `lea 0(pc)` − `subi.l #self,d0`, `subi.l #$00367FC,d1`, a `dbf`-driven
  rebase loop with `subq.w #1,d2`, subtune bound `cmpi.w #9` → 0, `adda.w` into the table,
  `jsr 1014(a0)` = `sound_timer_install`, `jsr 190(a0)` = `sound_play`). SNDH `init` = the shim,
  `play` = `sound_tick` (`0x1FC`), `exit` = `psg_reset` (0). `assets sndh <driver> --player`
  emits it; `assets sndh decode <driver> [--song n] [--frames n]` answers JSON.
- Testing a wrapped player on a bare machine: put the test program at **`$1000`**, not `$100` —
  `sound_timer_install` writes the Timer A vector at `$134` and a program loaded there loses its
  code to the relocated vector. The shim's `dbf` loop counts from `n-1` (`subq.w #1,d2` is
  `0x5342`; `0x5142` is `subq #8`). The note-stream flag nibble (`0x89..0xBF`) is the envelope **row
  index**: a nibble past 5 indexes past `Envelopes + 0x30` and outside the 8 070-byte region.

## RSC (`Assets/Rsc.cs`)

- Header `RSHDR` = 36 bytes, 18 big-endian words, EmuTOS 1.4 `include/rsdefs.h` order:
  `vrsn, object, tedinfo, iconblk, bitblk, frstr, string, imdata, frimg, trindex, nobs, ntree, nted,
  nib, nbb, nstring, nimages, rssize`.
- `NEW_FORMAT_RSC = 0x0004`: true resource size is a long at offset `rsh_rssize` (see `aes/gemrslib.c`
  `rs_readit`); old format asserts `rssize == file length` (the check `tools/draft.c` makes).
- Object 24 bytes: `ob_next, ob_head, ob_tail, ob_type, ob_flags, ob_state, ob_spec, ob_x, ob_y,
  ob_width, ob_height`; LASTOB flag `0x0002`; string type has `ob_spec` = string offset, G_IMAGE =
  pointer to BITBLK (match against BITBLK struct offsets).
- Bitblock 14 bytes: `bi_pdata, bi_x, bi_y, bi_w, bi_h, bi_wb (words/line), bi_hl (lines), bi_flag`,
  data `bi_wb * bi_hl * 2` bytes.
- Reader scope: trees (trindex), free strings (frstr), object strings, BITBLK bitmaps; TEDINFO /
  ICONBLK are counted from the header, not decoded. Writer emits `draft.c`'s canonical layout
  (header / trindex / objects / bitblks / free strings / object strings / imdata) and old format only.
- Grounding: EmuTOS 1.4 `include/rsdefs.h`, `aes/gemrslib.c`, `tools/draft.c`; probe shipped files
  such as `aes/gem.rsc` and `desk/icon.rsc` from an extracted EmuTOS source tree.

## Inputs (`Analysis/Inputs/InputMap.cs`)

- Map from the live `InputLedger`: bytes with received instant, value, `ReadAt`/`ReadingPc`; unread
  bytes stay unread; reads; vector installs (`VectorInstall`: instant, address, value, pc, width);
  handlers grouped by reading PC (count, first/last instant, values).
- Handler identification = the reading PC of the ACIA byte read. TOS's IKBD handler polls the ACIA
  status and reads the data port; attribute bytes to the PC that read them.
- `KeyInjection` resolves a character through the image's own keyboard table (`KeyResolver`), then
  posts the make code (position `$1E` for `a`) and break code (`$80 | position` = `$9E`) through
  `Controllers.Press`/`Release` (the same path as `boot --type`). A character that resolves to
  several positions is refused by name; uppercase characters carry `NeedsShift`.
- Fixture constants: ACIA control `$96` at `$FFFC00` (RIE | RLTID | DIV64 | D8N1S) before bytes
  arrive; RAM program base `$3000` (clear of the `$118` vector cell); `MOVE.L #imm,(abs).L` opcode
  `0x23FC`; `STOP #$2700` = `0x4E72 0x2700`.
- CLI (`keys`, #490): `keys <rom> [--floppy <image>] [--frames N] [--type …] [--scancode
  MAKE:DOWN:UP]… [--stick PORT:LEVELS:DOWN:UP]…`. `--floppy` mounts the image in drive 0 before
  `Start` (`DiskImageLoader.Open(file).Media` -> `machine.Disk.Drive(0).Insert(media, 0)`, the
  mount `ReplayProbe` makes). A raw schedule row is `RawInjection`
  (`Analysis/Inputs/InputSchedule.cs`): byte fields (MAKE, LEVELS) are hex with `0x`/`$`/bare,
  frames decimal, both frames inside `[0, frames)`, down < up, make <= `$7F`, port 0-1, levels
  bits 0-3 and bit 7 only; `RawInjection.Post` drives `Controllers.Press`/`Release` (scancode) and
  `Controllers.Stick` (levels now, all-false at `upFrame`) — never a resolver. `injected[]` rows:
  `{kind:"scancode",make,downFrame,upFrame}` or `{kind:"stick",port,levels,downFrame,upFrame}`,
  after any `--type` rows; the rest of the envelope is unchanged and the payload stays byte-stable
  with no host path. A port-1 stick record is `$FF` + `(stick & $0F) | (trigger ? $80 : 0)`; port 0
  `$FE` + record and only while the mouse is off; the release posts a record of `$00`. Witness:
  `check-input-inject` (23 `  ok  `) — the parser's refusals, a bare-machine handler through the
  raw path, and a literal ROM loader (FDC sector 1 -> `$080000`, jump) whose disk boot sector
  polls the ACIA; `readingPc` is the read instruction's start + 8 (`0x08005C` for the read at
  `0x080054`).
- Run conditions on `keys` (#519, `Analysis/Inputs/RunConditions.cs`): `--expect ADDR:MASK:VALUE`,
  `--stop-when ADDR:MASK:VALUE`, `--stop-when-pc LO:HI`, `--peek FRAME:ADDR:LEN`, `--peek-diff <file>`.
  A word test is 16 bits, `(word & MASK) == (VALUE & MASK)`, at an even ADDR through the RAM window
  `$000000-$0FFFFF` (`machine.PeekWord`); `LO <= HI`; `--peek` frames are inside `[1, frames]` (frame 0 is
  refused). Every refusal names its field. `keys` advances boundary by boundary (boundary `f` is the
  instant `f x Ticks.Frame`; the schedule's frame-0 events are posted before the first boundary): the
  events due at the boundary are posted first, then the peeks read and the conditions evaluated. The
  envelope adds `peeks[]` (`{frame, address, bytes}`, option order then frame order) and a `stop` object
  always present: `{reached, frame, kind, condition}` — `kind` is `expect`/`stop-when`/`stop-when-pc`,
  the `null`s when the run simply reached `--frames`. The condition's text is the payload's own spelling:
  `expect 0003C33E:FFFF:000A`, `stop-when-pc 0003F968:0003F990`. `reached` stays the reached instant;
  `ok:false` and exit 1 iff an `--expect` was given and no `--expect` held (a `--stop-when` that holds is
  success; an expect cut short is a failure). `--peek-diff` writes `<frame> <addr:x6> -- -> <value>` for
  each watched word's first reading and `<frame> <addr:x6> <old> -> <new>` per change, in frame order, to
  a text file beside the JSON — never into it. Fixture facts: a VBL handler returns with `rte` (`rts`
  leaves SR on the stack and the mask at 4, so it runs once); release the overlay first
  (`move.b #0,$FF820A`) so the vectors answer from RAM; the boundary sample of a VBL-counted counter can
  skip a value, so derive frames from a peek sweep, never a schedule; **the counter guest masks level 2**
  (`move.w #$2200,sr`): with every level unmasked and only `$70` installed, the SCU's level-2 HBL (`$68`,
  every line end) vectors through the unset cell to `$000000` and the guest storms through vector 4 —
  the boundary `pc` then reads `000008` inside that entry (probe's `pc` is the adder `_au`, #531) — and
  with the mask it reads `e0301a` (the `bra.s *` at `$E03016` + 4). Witness:
  `check-input-inject` sections 4–8 (44 `  ok  ` with #490's).
- Bus wire record shape: assertion group = mask `0xFF00` (address high), `0xFFFE` (address low),
  data words; cycle end = mask `0x8000`; the slave's store lands at the answer instant (the
  release record), so memory read at the assertion boundary is pre-write.
