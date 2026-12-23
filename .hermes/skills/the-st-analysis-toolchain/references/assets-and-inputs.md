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
- Decode: word-interleaved (plane words interleaved 16 pixels a group) or contiguous planes, as
  `PlanarGeometry.Layout` data.
- Low-res pixel `(x, y)` -> tube face: column `112 + 2x` (`Video.LeftBorderColumns`),
  row `FaceRow(63 + y) = ceil((63 + y) * 758 / 313 - 0.5)`; `63` is `SystemControlUnit.FirstActiveLine`,
  313 lines x 2 048 ticks a frame, 200 active lines.
- Reference oracle: `VideoView.DecodePlanar` (index for index) and the committed `FrameSnapshot`
  (pixel for pixel).

## Masked sprites and tiles

- Rows of 16-pixel groups; each group is 5 big-endian 16-bit fields: mask, plane 0, plane 1,
  plane 2, plane 3. Set mask bit = transparent (index recorded 0); plane 0 is the LSB.
- Tile set: consecutive planar images of one `PlanarGeometry` (either layout).

## PNG (`Assets/Png.cs`)

- Indexed 8-bit PNG written/read over `System.IO.Compression`: IHDR, PLTE (painted colours), one
  `tEXt` chunk keyword `the-st`, IDAT (zlib, filter 0), IEND; CRC-32 validated on read; filters 0-4
  accepted on read.
- Metadata schema `the-st-asset/1`: first word, palette words, geometry (width, height, planes,
  layout). `binary -> PNG -> binary` must be byte-identical.

## PSG capture (`Assets/PsgCapture.cs`)

- Source of truth is the shared bus wire `Wires.Bus`: `Channels.PsgRegisters` (0x4B) and
  `Channels.PsgEnvelope` (0x4C) are registered but no machine code appends to them; the design's
  table names the bus wire as the record for the PSG registers.
- A captured write is a data-port store (`$FF8802`) to a selected register 0-15; select-port writes
  (`$FF8800`) and ignored writes (odd aliases, select values >= 16, `$FF` read-backs) are counted
  apart.
- Decode the page `$FF8800-$FF88FF` with the chip's own lane rule (byte cycle in the low lane, word
  cycle high byte).
- Frame cut: `Ticks.Frame` = 313 x 2 048 = 641 024 ticks (20.032 ms); frame `f` opens at
  `f * Ticks.Frame`.

## SNDH (`Assets/Sndh.cs`)

- Layout: `bra.w` entry branches at 0 (init), 4 (exit), 8 (play); `'SNDH'` at 12; each tag is 4
  ASCII bytes + big-endian 32-bit length + data padded to even; `'HDNS'` + zero terminator; then the
  unmodified driver. `Read` resolves the entries relative to the code and returns tags + code.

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
- Bus wire record shape: assertion group = mask `0xFF00` (address high), `0xFFFE` (address low),
  data words; cycle end = mask `0x8000`; the slave's store lands at the answer instant (the
  release record), so memory read at the assertion boundary is pre-write.
